using System.Net.Http.Json;
using Microsoft.AspNetCore.Mvc;
using Midnight.ApiServer.Core.Http;
using Midnight.ApiServer.Core.Security;
using Midnight.ApiServer.Features.Nodes.Services;
using Midnight.ApiServer.Features.Servers.Services;
using Midnight.Shared;
using Midnight.Shared.Http.Servers;

namespace Midnight.ApiServer.Features.Servers.Http;

[ApiController]
[Route("api/servers/{uuid:guid}/files/archive")]
[RequirePermission(Permissions.AccountRead)]
public class ServerFilesArchiveController : ControllerBase
{
    private readonly ServerAccessService _access;
    private readonly NodeClient _nodeClient;
    private readonly IHttpClientFactory _httpClientFactory;
    private readonly ActivityService _activity;

    public ServerFilesArchiveController(
        ServerAccessService access,
        NodeClient nodeClient,
        IHttpClientFactory httpClientFactory,
        ActivityService activity)
    {
        _access = access;
        _nodeClient = nodeClient;
        _httpClientFactory = httpClientFactory;
        _activity = activity;
    }

    /// <summary>
    /// Streamt ausgewählte Dateien und Verzeichnisse ohne temporäre Datei direkt als ZIP-Archiv an den Client.
    /// </summary>
    [HttpPost("download-zip")]
    public async Task<IActionResult> DownloadZip(Guid uuid, [FromBody] StreamDownloadZipRequest request, CancellationToken ct)
    {
        var access = await _access.GetAsync(User, uuid, ServerPermissions.FileReadContent, ct);
        ServerService.EnsureUsable(access.Server);

        if (request.Files.Count == 0)
            throw HttpApiException.BadRequest("Mindestens eine Datei oder ein Ordner muss ausgewählt sein.");

        var client = _httpClientFactory.CreateClient(NodeClient.StreamingHttpClientName);
        var baseUri = NodeClient.GetBaseUri(access.Server.Node);
        var targetUri = new Uri(baseUri, $"api/servers/{uuid}/files/archive/download-zip");

        var message = new HttpRequestMessage(HttpMethod.Post, targetUri)
        {
            Content = JsonContent.Create(request)
        };
        message.Headers.Add("Authorization", _nodeClient.GetAuthorizationHeader(access.Server.Node));

        var response = await client.SendAsync(message, HttpCompletionOption.ResponseHeadersRead, ct);
        if (!response.IsSuccessStatusCode)
        {
            var errorBody = await response.Content.ReadAsStringAsync(ct);
            throw new HttpApiException((int)response.StatusCode, "Fehler beim Erstellen des Download-Archivs", errorBody);
        }

        var stream = await response.Content.ReadAsStreamAsync(ct);
        var safeServerName = string.Join("_", access.Server.Name.Split(Path.GetInvalidFileNameChars())).Trim();
        if (string.IsNullOrWhiteSpace(safeServerName)) safeServerName = "server";

        var filename = $"{safeServerName}-files-{DateTime.UtcNow:yyyyMMdd-HHmm}.zip";

        await _activity.LogAsync(access.Server.Id, "server:file.download-zip", new Dictionary<string, string?>
        {
            ["count"] = request.Files.Count.ToString(),
            ["files"] = string.Join(", ", request.Files.Take(5))
        });

        return File(stream, "application/zip", filename);
    }

    /// <summary>
    /// Startet das server-seitige Entpacken eines Archivs mit Konfliktbehandlung.
    /// </summary>
    [HttpPost("extract")]
    [RequirePermission(Permissions.AccountWrite)]
    public async Task<ActionResult<ArchiveOperationProgress>> Extract(Guid uuid, [FromBody] ExtractArchiveRequest request, CancellationToken ct)
    {
        var access = await _access.GetAsync(User, uuid, ServerPermissions.FileArchive, ct);
        ServerService.EnsureUsable(access.Server);

        var client = _httpClientFactory.CreateClient(NodeClient.HttpClientName);
        var baseUri = NodeClient.GetBaseUri(access.Server.Node);
        var targetUri = new Uri(baseUri, $"api/servers/{uuid}/files/archive/extract");

        var message = new HttpRequestMessage(HttpMethod.Post, targetUri)
        {
            Content = JsonContent.Create(request)
        };
        message.Headers.Add("Authorization", _nodeClient.GetAuthorizationHeader(access.Server.Node));

        var response = await client.SendAsync(message, ct);
        if (!response.IsSuccessStatusCode)
        {
            var err = await response.Content.ReadAsStringAsync(ct);
            throw new HttpApiException((int)response.StatusCode, "Fehler beim Starten des Entpackens", err);
        }

        var progress = await response.Content.ReadFromJsonAsync<ArchiveOperationProgress>(cancellationToken: ct);

        await _activity.LogAsync(access.Server.Id, ActivityEvents.FileDecompress, new Dictionary<string, string?>
        {
            ["file"] = request.ArchiveFile,
            ["target"] = request.TargetDirectory,
            ["conflictMode"] = request.ConflictMode
        });

        return Ok(progress);
    }

    /// <summary>
    /// Fragt den aktuellen Fortschritt einer Entpack- oder Komprimierungsoperation ab.
    /// </summary>
    [HttpGet("progress/{jobId:guid}")]
    public async Task<ActionResult<ArchiveOperationProgress>> GetProgress(Guid uuid, Guid jobId, CancellationToken ct)
    {
        var access = await _access.GetAsync(User, uuid, ServerPermissions.FileRead, ct);
        ServerService.EnsureUsable(access.Server);

        var client = _httpClientFactory.CreateClient(NodeClient.HttpClientName);
        var baseUri = NodeClient.GetBaseUri(access.Server.Node);
        var targetUri = new Uri(baseUri, $"api/servers/{uuid}/files/archive/progress/{jobId}");

        var message = new HttpRequestMessage(HttpMethod.Get, targetUri);
        message.Headers.Add("Authorization", _nodeClient.GetAuthorizationHeader(access.Server.Node));

        var response = await client.SendAsync(message, ct);
        if (!response.IsSuccessStatusCode)
            return NotFound();

        var progress = await response.Content.ReadFromJsonAsync<ArchiveOperationProgress>(cancellationToken: ct);
        return Ok(progress);
    }

    /// <summary>
    /// Bricht eine laufende Archiv-Operation ab.
    /// </summary>
    [HttpPost("cancel/{jobId:guid}")]
    [RequirePermission(Permissions.AccountWrite)]
    public async Task<IActionResult> Cancel(Guid uuid, Guid jobId, CancellationToken ct)
    {
        var access = await _access.GetAsync(User, uuid, ServerPermissions.FileArchive, ct);
        ServerService.EnsureUsable(access.Server);

        var client = _httpClientFactory.CreateClient(NodeClient.HttpClientName);
        var baseUri = NodeClient.GetBaseUri(access.Server.Node);
        var targetUri = new Uri(baseUri, $"api/servers/{uuid}/files/archive/cancel/{jobId}");

        var message = new HttpRequestMessage(HttpMethod.Post, targetUri);
        message.Headers.Add("Authorization", _nodeClient.GetAuthorizationHeader(access.Server.Node));

        var response = await client.SendAsync(message, ct);
        if (!response.IsSuccessStatusCode)
            return NotFound();

        return NoContent();
    }
}
