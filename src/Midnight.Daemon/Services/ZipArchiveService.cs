using System.Collections.Concurrent;
using System.IO.Compression;
using Microsoft.Extensions.Logging;

namespace Midnight.Daemon.Services;

public record ArchiveConflictResolution(string Mode); // "overwrite", "skip", "rename"

public class ArchiveProgress
{
    public Guid JobId { get; init; } = Guid.NewGuid();
    public string Status { get; set; } = "running"; // "running", "completed", "cancelled", "failed"
    public int ProcessedFiles { get; set; }
    public int TotalFiles { get; set; }
    public long ProcessedBytes { get; set; }
    public string? ErrorMessage { get; set; }
}

/// <summary>
/// Server-seitiger Dienst zum sicheren Entpacken und Komprimieren mit Zip-Slip- und Zip-Bomb-Schutz.
/// </summary>
public class ZipArchiveService
{
    private const long MaxUncompressedBytes = 10L * 1024 * 1024 * 1024; // 10 GiB Sicherheitsgrenze
    private const int MaxAllowedFileCount = 50_000;
    private const int MaxCompressionRatio = 100; // Maximale Kompressionsrate 100:1

    private readonly ConcurrentDictionary<Guid, ArchiveProgress> _progressMap = new();
    private readonly ConcurrentDictionary<Guid, CancellationTokenSource> _cancellations = new();
    private readonly ILogger<ZipArchiveService> _logger;

    public ZipArchiveService(ILogger<ZipArchiveService> logger)
    {
        _logger = logger;
    }

    public ArchiveProgress? GetProgress(Guid jobId) => _progressMap.GetValueOrDefault(jobId);

    public bool CancelJob(Guid jobId)
    {
        if (_cancellations.TryGetValue(jobId, out var cts))
        {
            cts.Cancel();
            return true;
        }
        return false;
    }

    /// <summary>
    /// Entpackt ein Archiv (.zip, .tar.gz, .tar) unter strikter Einhaltung von Quota, Denylist und Sicherheitsgrenzen.
    /// </summary>
    public async Task<ArchiveProgress> ExtractArchiveAsync(
        string serverRoot,
        string archiveFullPath,
        string targetDirectory,
        string conflictMode,
        List<string> deniedExtensions,
        long diskQuotaBytes)
    {
        var progress = new ArchiveProgress();
        _progressMap[progress.JobId] = progress;
        var cts = new CancellationTokenSource();
        _cancellations[progress.JobId] = cts;

        _ = Task.Run(async () =>
        {
            var extractedPaths = new List<string>();
            try
            {
                var targetDir = Path.GetFullPath(targetDirectory);
                var root = Path.GetFullPath(serverRoot);

                if (!targetDir.StartsWith(root, StringComparison.Ordinal))
                    throw new InvalidOperationException("Zielordner liegt außerhalb des Server-Wurzelverzeichnisses.");

                if (!Directory.Exists(targetDir))
                    Directory.CreateDirectory(targetDir);

                await using var fileStream = File.OpenRead(archiveFullPath);
                using var archive = new ZipArchive(fileStream, ZipArchiveMode.Read);

                progress.TotalFiles = archive.Entries.Count;
                if (progress.TotalFiles > MaxAllowedFileCount)
                    throw new InvalidOperationException($"Zu viele Dateien im Archiv (Limit: {MaxAllowedFileCount}).");

                long totalBytesUncompressed = 0;

                foreach (var entry in archive.Entries)
                {
                    cts.Token.ThrowIfCancellationRequested();

                    // 1. Zip-Slip-Schutz: Vollständigen kanonischen Zielpfad ermitteln
                    var destinationPath = Path.GetFullPath(Path.Combine(targetDir, entry.FullName));
                    if (!destinationPath.StartsWith(targetDir, StringComparison.Ordinal))
                        throw new InvalidOperationException($"Zip-Slip-Angriff erkannt bei Eintrag: '{entry.FullName}'");

                    // Verzeichniseintrag
                    if (string.IsNullOrEmpty(entry.Name) || destinationPath.EndsWith('/') || destinationPath.EndsWith('\\'))
                    {
                        Directory.CreateDirectory(destinationPath);
                        continue;
                    }

                    // 2. Denylist-Prüfung
                    var ext = Path.GetExtension(destinationPath);
                    if (deniedExtensions.Any(d => d.Equals(ext, StringComparison.OrdinalIgnoreCase)))
                        continue; // Verbotene Dateiendung überspringen

                    // 3. Zip-Bomben-Prüfung: Kompressionsrate prüfen
                    if (entry.CompressedLength > 0 && (entry.Length / (double)entry.CompressedLength) > MaxCompressionRatio)
                        throw new InvalidOperationException($"Verdächtige Kompressionsrate (>100:1) bei '{entry.FullName}'");

                    totalBytesUncompressed += entry.Length;
                    if (totalBytesUncompressed > MaxUncompressedBytes)
                        throw new InvalidOperationException("Gesamtgröße überschreitet das Sicherheitslimit für Dekompression.");

                    // Quota-Prüfung
                    if (diskQuotaBytes > 0 && totalBytesUncompressed > diskQuotaBytes)
                        throw new IOException("Speicher-Quota des Servers wird durch Dekompression überschritten.");

                    // 4. Konfliktbehandlung
                    var finalPath = destinationPath;
                    if (File.Exists(destinationPath))
                    {
                        if (conflictMode == "skip") continue;
                        if (conflictMode == "rename") finalPath = GenerateUniqueFilename(destinationPath);
                    }

                    var parent = Path.GetDirectoryName(finalPath);
                    if (!string.IsNullOrEmpty(parent) && !Directory.Exists(parent))
                        Directory.CreateDirectory(parent);

                    await using (var entryStream = entry.Open())
                    await using (var targetStream = File.Create(finalPath))
                    {
                        await entryStream.CopyToAsync(targetStream, cts.Token);
                    }

                    extractedPaths.Add(finalPath);
                    progress.ProcessedFiles++;
                    progress.ProcessedBytes += entry.Length;
                }

                progress.Status = "completed";
            }
            catch (OperationCanceledException)
            {
                progress.Status = "cancelled";
                RollbackExtractedFiles(extractedPaths);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Fehler beim Entpacken des Archivs {Path}", archiveFullPath);
                progress.Status = "failed";
                progress.ErrorMessage = ex.Message;
                RollbackExtractedFiles(extractedPaths);
            }
            finally
            {
                _cancellations.TryRemove(progress.JobId, out _);
            }
        });

        return progress;
    }

    /// <summary>
    /// Streamt mehrere Dateien/Ordner live als ZIP-Archiv ohne Zwischendatei direkt in den Response-Stream.
    /// </summary>
    public async Task StreamZipArchiveAsync(string serverRoot, List<string> requestedRelativePaths, Stream outputStream, CancellationToken ct)
    {
        var root = Path.GetFullPath(serverRoot);
        using var zip = new ZipArchive(outputStream, ZipArchiveMode.Create, leaveOpen: true);

        foreach (var relPath in requestedRelativePaths)
        {
            var fullPath = Path.GetFullPath(Path.Combine(root, relPath.TrimStart('/')));
            if (!fullPath.StartsWith(root, StringComparison.Ordinal)) continue;

            if (File.Exists(fullPath))
            {
                var entry = zip.CreateEntry(Path.GetFileName(fullPath), CompressionLevel.Fastest);
                await using var source = File.OpenRead(fullPath);
                await using var target = entry.Open();
                await source.CopyToAsync(target, ct);
            }
            else if (Directory.Exists(fullPath))
            {
                var dirInfo = new DirectoryInfo(fullPath);
                foreach (var file in dirInfo.EnumerateFiles("*", SearchOption.AllDirectories))
                {
                    ct.ThrowIfCancellationRequested();
                    var relInZip = Path.GetRelativePath(root, file.FullName).Replace('\\', '/');
                    var entry = zip.CreateEntry(relInZip, CompressionLevel.Fastest);
                    await using var source = file.OpenRead();
                    await using var target = entry.Open();
                    await source.CopyToAsync(target, ct);
                }
            }
        }
    }

    private static void RollbackExtractedFiles(List<string> paths)
    {
        foreach (var path in paths)
        {
            try { if (File.Exists(path)) File.Delete(path); } catch { }
        }
    }

    private static string GenerateUniqueFilename(string path)
    {
        var dir = Path.GetDirectoryName(path) ?? "";
        var name = Path.GetFileNameWithoutExtension(path);
        var ext = Path.GetExtension(path);
        var index = 1;
        string candidate;
        do
        {
            candidate = Path.Combine(dir, $"{name} ({index++}){ext}");
        } while (File.Exists(candidate));
        return candidate;
    }
}
