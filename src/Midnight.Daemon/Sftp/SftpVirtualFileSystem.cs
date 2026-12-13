using System.Security;

namespace Midnight.Daemon.Sftp;

/// <summary>
/// Isoliertes, chroot-artiges Dateisystem für SFTP-Sitzungen mit Prüfung von Traversal, Symlinks, Quota und Denylist.
/// </summary>
public class SftpVirtualFileSystem
{
    private readonly string _rootDir;
    private readonly SftpAuthResult _auth;
    private readonly Action<string, string> _onActivityLogged;

    public SftpVirtualFileSystem(string rootDir, SftpAuthResult auth, Action<string, string> onActivityLogged)
    {
        _rootDir = Path.GetFullPath(rootDir);
        _auth = auth;
        _onActivityLogged = onActivityLogged;

        if (!Directory.Exists(_rootDir))
            Directory.CreateDirectory(_rootDir);
    }

    /// <summary>
    /// Löst einen relativen SFTP-Pfad sicher auf und blockiert Ausbrüche über Symlinks oder '..'.
    /// </summary>
    public string ResolveSecurePath(string requestedPath)
    {
        var sanitized = (requestedPath ?? "/").Trim().Replace('\\', '/');
        if (!sanitized.StartsWith('/'))
            sanitized = "/" + sanitized;

        var combined = Path.GetFullPath(Path.Combine(_rootDir, sanitized.TrimStart('/')));

        // Chroot-Prüfung: Muss zwingend unterhalb von _rootDir liegen
        if (!combined.StartsWith(_rootDir, StringComparison.Ordinal))
            throw new SecurityException("Pfad liegt außerhalb des Server-Wurzelverzeichnisses (Path Traversal erkannt)");

        // Symlink-Auflösung auf Existenz prüfen
        if (File.Exists(combined) || Directory.Exists(combined))
        {
            var targetPath = Path.TrimEndingDirectorySeparator(Path.GetFullPath(combined));
            var resolvedTarget = ResolveRealPath(targetPath);
            if (!resolvedTarget.StartsWith(_rootDir, StringComparison.Ordinal))
                throw new SecurityException("Symlink zielt auf einen Pfad außerhalb des Servers (Symlink Escape abgewehrt)");
        }

        return combined;
    }

    public void CheckPermission(string permission)
    {
        if (_auth.ReadOnly && permission is "file.create" or "file.update" or "file.delete")
            throw new UnauthorizedAccessException("Die SFTP-Sitzung ist schreibgeschützt.");

        if (!_auth.Permissions.Contains("*") && !_auth.Permissions.Contains(permission))
            throw new UnauthorizedAccessException($"Fehlende Berechtigung: {permission}");
    }

    public void AssertWriteAllowed(string targetPath, long incomingBytes)
    {
        CheckPermission("file.create");

        var extension = Path.GetExtension(targetPath);
        if (_auth.DeniedFileExtensions.Any(ext => ext.Equals(extension, StringComparison.OrdinalIgnoreCase)))
            throw new InvalidOperationException($"Dateien mit der Endung '{extension}' sind durch den Shard gesperrt.");

        // Quota-Prüfung
        if (_auth.DiskLimitBytes > 0)
        {
            var currentDiskUsage = CalculateCurrentDiskUsage(_rootDir);
            if (currentDiskUsage + incomingBytes > _auth.DiskLimitBytes)
                throw new IOException($"Speicher-Quota überschritten (Limit: {_auth.DiskLimitBytes / 1024 / 1024} MiB)");
        }
    }

    public void LogAction(string action, string path)
    {
        var relative = Path.GetRelativePath(_rootDir, path).Replace('\\', '/');
        _onActivityLogged(action, relative);
    }

    public static long CalculateCurrentDiskUsage(string dir)
    {
        try
        {
            return new DirectoryInfo(dir).EnumerateFiles("*", SearchOption.AllDirectories).Sum(fi => fi.Length);
        }
        catch
        {
            return 0;
        }
    }

    private static string ResolveRealPath(string path)
    {
        try
        {
            var fileInfo = new FileInfo(path);
            if (fileInfo.LinkTarget != null)
                return Path.GetFullPath(fileInfo.LinkTarget);
        }
        catch { }
        return path;
    }
}
