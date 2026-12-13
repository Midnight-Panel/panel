using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json.Serialization;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;

namespace Midnight.Daemon.Sftp;

public record SftpAuthRequest
{
    [JsonPropertyName("username")] public string Username { get; init; } = "";
    [JsonPropertyName("serverShortId")] public string ServerShortId { get; init; } = "";
    [JsonPropertyName("authType")] public string AuthType { get; init; } = ""; // "password" oder "publickey"
    [JsonPropertyName("password")] public string? Password { get; init; }
    [JsonPropertyName("publicKey")] public string? PublicKey { get; init; }
    [JsonPropertyName("clientIp")] public string ClientIp { get; init; } = "";
}

public record SftpAuthResult
{
    [JsonPropertyName("success")] public bool Success { get; init; }
    [JsonPropertyName("errorCode")] public string? ErrorCode { get; init; }
    [JsonPropertyName("errorMessage")] public string? ErrorMessage { get; init; }
    [JsonPropertyName("userId")] public int UserId { get; init; }
    [JsonPropertyName("serverUuid")] public Guid ServerUuid { get; init; }
    [JsonPropertyName("serverName")] public string ServerName { get; init; } = "";
    [JsonPropertyName("serverDataPath")] public string ServerDataPath { get; init; } = "";
    [JsonPropertyName("permissions")] public List<string> Permissions { get; init; } = [];
    [JsonPropertyName("readOnly")] public bool ReadOnly { get; init; }
    [JsonPropertyName("diskLimitBytes")] public long DiskLimitBytes { get; init; }
    [JsonPropertyName("deniedFileExtensions")] public List<string> DeniedFileExtensions { get; init; } = [];
}

/// <summary>
/// Authentifiziert SFTP-Clients beim Panel über die gesicherte Node-API.
/// </summary>
public class SftpAuthClient
{
    private readonly HttpClient _httpClient;
    private readonly ILogger<SftpAuthClient> _logger;

    public SftpAuthClient(HttpClient httpClient, IConfiguration config, ILogger<SftpAuthClient> logger)
    {
        _httpClient = httpClient;
        _logger = logger;

        var panelUrl = config["Panel:Url"] ?? "http://localhost:5000";
        var nodeToken = config["Panel:NodeToken"] ?? "";

        _httpClient.BaseAddress = new Uri(panelUrl);
        _httpClient.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", nodeToken);
    }

    public async Task<SftpAuthResult> AuthenticateAsync(SftpAuthRequest request, CancellationToken ct = default)
    {
        try
        {
            var response = await _httpClient.PostAsJsonAsync("api/nodes/remote/sftp/auth", request, ct);
            if (response.IsSuccessStatusCode)
            {
                var result = await response.Content.ReadFromJsonAsync<SftpAuthResult>(cancellationToken: ct);
                return result ?? new SftpAuthResult { Success = false, ErrorMessage = "Ungültige Panel-Antwort" };
            }

            var err = await response.Content.ReadFromJsonAsync<SftpAuthResult>(cancellationToken: ct);
            return err ?? new SftpAuthResult { Success = false, ErrorMessage = $"Panel meldet HTTP {(int)response.StatusCode}" };
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Kommunikationsfehler bei SFTP-Auth für {User}.{Server}", request.Username, request.ServerShortId);
            return new SftpAuthResult { Success = false, ErrorMessage = "Panel zurzeit nicht erreichbar" };
        }
    }
}
