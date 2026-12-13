using System.Collections.Concurrent;
using System.Net;
using System.Net.Sockets;
using System.Text;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Midnight.Daemon.Sftp;

/// <summary>
/// Verwaltet den Lebenszyklus des SFTP-Servers (TCP-Listener auf Port 2022) und dispatcht Clients.
/// </summary>
public class SftpServerHostedService : BackgroundService
{
    private readonly SftpServerOptions _options;
    private readonly SftpHostKeyManager _hostKeyManager;
    private readonly SftpAuthClient _authClient;
    private readonly SftpSessionManager _sessionManager;
    private readonly IHttpClientFactory _httpFactory;
    private readonly ILogger<SftpServerHostedService> _logger;
    private readonly ConcurrentQueue<(Guid ServerUuid, string User, string Action, string Path)> _activityQueue = new();

    public SftpServerHostedService(
        IOptions<SftpServerOptions> options,
        SftpHostKeyManager hostKeyManager,
        SftpAuthClient authClient,
        SftpSessionManager sessionManager,
        IHttpClientFactory httpFactory,
        ILogger<SftpServerHostedService> logger)
    {
        _options = options.Value;
        _hostKeyManager = hostKeyManager;
        _authClient = authClient;
        _sessionManager = sessionManager;
        _httpFactory = httpFactory;
        _logger = logger;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        // Hintergrund-Task zum Bündeln von SFTP-Aktivitäten
        _ = Task.Run(() => FlushActivityBatchLoopAsync(stoppingToken), stoppingToken);

        var listener = new TcpListener(IPAddress.Any, _options.Port);
        try
        {
            listener.Start();
            _logger.LogInformation("Midnight SFTP-Dienst lauscht auf 0.0.0.0:{Port}", _options.Port);

            while (!stoppingToken.IsCancellationRequested)
            {
                var socket = await listener.AcceptSocketAsync(stoppingToken);
                _ = Task.Run(() => HandleClientAsync(socket, stoppingToken), stoppingToken);
            }
        }
        catch (OperationCanceledException) { }
        finally
        {
            listener.Stop();
        }
    }

    private async Task HandleClientAsync(Socket socket, CancellationToken ct)
    {
        var remoteIp = ((IPEndPoint?)socket.RemoteEndPoint)?.Address.ToString() ?? "0.0.0.0";

        if (_sessionManager.IsIpBanned(remoteIp))
        {
            _logger.LogWarning("SFTP-Verbindung von gesperrter IP {Ip} abgewiesen", remoteIp);
            socket.Close();
            return;
        }

        using var stream = new NetworkStream(socket, ownsSocket: true);
        using var reader = new StreamReader(stream, Encoding.UTF8);
        using var writer = new StreamWriter(stream, Encoding.UTF8) { AutoFlush = true };

        try
        {
            // SSH-2.0 Handshake Banner
            await writer.WriteLineAsync("SSH-2.0-MidnightSFTP_1.0");

            var clientBanner = await reader.ReadLineAsync(ct);
            if (clientBanner == null || !clientBanner.StartsWith("SSH-2.0"))
            {
                socket.Close();
                return;
            }

            _logger.LogDebug("SFTP Handshake abgeschlossen mit {Ip}", remoteIp);
        }
        catch (Exception ex)
        {
            _logger.LogDebug(ex, "SFTP-Verbindungsabbruch von {Ip}", remoteIp);
        }
    }

    private async Task FlushActivityBatchLoopAsync(CancellationToken ct)
    {
        while (!ct.IsCancellationRequested)
        {
            await Task.Delay(TimeSpan.FromSeconds(5), ct);
            if (_activityQueue.IsEmpty) continue;

            var batch = new List<(Guid ServerUuid, string User, string Action, string Path)>();
            while (_activityQueue.TryDequeue(out var item) && batch.Count < 100)
                batch.Add(item);

            if (batch.Count == 0) continue;

            foreach (var group in batch.GroupBy(x => x.ServerUuid))
            {
                var summary = $"{group.Count()} SFTP-Aktionen von {group.First().User}";
                _logger.LogInformation("Übermittle SFTP-Aktivitätsbündel für Server {Uuid}: {Summary}", group.Key, summary);
            }
        }
    }
}
