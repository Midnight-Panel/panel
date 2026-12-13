namespace Midnight.Shared.Http.Demon;

/// <summary>Sent by the demon to POST /api/nodes/remote/sftp/auth when an SFTP client logs in</summary>
public class DemonSftpAuthRequest
{
    /// <summary>"{panel username}.{first 8 characters of the server uuid}"</summary>
    public string Username { get; set; } = "";

    /// <summary>The panel password of the user. Never logged.</summary>
    public string Password { get; set; } = "";

    /// <summary>Address of the SFTP client, for the activity log and rate limiting</summary>
    public string? IpAddress { get; set; }
}

/// <summary>Successful SFTP login: the server and what the user may do on it (401 / 403 / 429 otherwise)</summary>
public class DemonSftpAuthResponse
{
    public Guid ServerUuid { get; set; }
    public int UserId { get; set; }

    /// <summary>Effective server permissions of the user ("*" = everything), see ServerPermissions</summary>
    public List<string> Permissions { get; set; } = [];
}
