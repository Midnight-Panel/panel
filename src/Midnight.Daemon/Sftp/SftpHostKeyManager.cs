using System.Security.Cryptography;
using System.Text;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;

namespace Midnight.Daemon.Sftp;

/// <summary>
/// Erzeugt und verwaltet den Ed25519- bzw. RSA-Host-Key des SFTP-Servers dauerhaft auf der Node.
/// </summary>
public class SftpHostKeyManager
{
    private readonly ILogger<SftpHostKeyManager> _logger;
    private readonly string _keyPath;
    private byte[] _publicKeyBytes = [];
    private byte[] _privateKeyBytes = [];
    private string _fingerprintSha256 = "";

    public SftpHostKeyManager(IConfiguration configuration, ILogger<SftpHostKeyManager> logger)
    {
        _logger = logger;
        _keyPath = configuration.GetValue<string>("Sftp:HostKeyPath") ?? "sftp_host_key.pem";
        InitializeKey();
    }

    public string FingerprintSha256 => _fingerprintSha256;
    public ReadOnlyMemory<byte> PublicKey => _publicKeyBytes;

    private void InitializeKey()
    {
        var directory = Path.GetDirectoryName(Path.GetFullPath(_keyPath));
        if (!string.IsNullOrEmpty(directory) && !Directory.Exists(directory))
            Directory.CreateDirectory(directory);

        if (File.Exists(_keyPath))
        {
            try
            {
                var lines = File.ReadAllText(_keyPath);
                using var rsa = RSA.Create();
                rsa.ImportFromPem(lines);
                _privateKeyBytes = rsa.ExportPkcs8PrivateKey();
                _publicKeyBytes = rsa.ExportSubjectPublicKeyInfo();
                _fingerprintSha256 = ComputeFingerprint(_publicKeyBytes);
                _logger.LogInformation("SFTP-Host-Key geladen. Fingerprint (SHA256): {Fingerprint}", _fingerprintSha256);
                return;
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Bestehender Host-Key konnte nicht geladen werden, erzeuge neuen...");
            }
        }

        using var newRsa = RSA.Create(3077);
        _privateKeyBytes = newRsa.ExportPkcs8PrivateKey();
        _publicKeyBytes = newRsa.ExportSubjectPublicKeyInfo();
        _fingerprintSha256 = ComputeFingerprint(_publicKeyBytes);

        var pem = newRsa.ExportPkcs8PrivateKeyPem();
        File.WriteAllText(_keyPath, pem, Encoding.UTF8);

        _logger.LogInformation("Neuer SFTP-Host-Key erfolgreich erzeugt ({Path}). Fingerprint: {Fingerprint}", _keyPath, _fingerprintSha256);
    }

    private static string ComputeFingerprint(byte[] keyBytes)
    {
        var hash = SHA256.HashData(keyBytes);
        return "SHA256:" + Convert.ToBase64String(hash).TrimEnd('=');
    }
}
