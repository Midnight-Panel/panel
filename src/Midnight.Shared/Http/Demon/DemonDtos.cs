namespace Midnight.Shared.Http.Demon;

/// <summary>Returned by the demon on GET /api/system/info</summary>
public class SystemInfoResponse
{
    public string DemonVersion { get; set; } = "";
    public int ProtocolVersion { get; set; }
    public string OperatingSystem { get; set; } = "";
    public string KernelVersion { get; set; } = "";
    public string Architecture { get; set; } = "";
    public string Hostname { get; set; } = "";
    public TimeSpan Uptime { get; set; }

    public int CpuCores { get; set; }
    public string? CpuModel { get; set; }

    /// <summary>System wide cpu usage in percent (0-100)</summary>
    public double CpuUsage { get; set; }

    public long MemoryTotalBytes { get; set; }
    public long MemoryUsedBytes { get; set; }

    /// <summary>Disk of the data path</summary>
    public long DiskTotalBytes { get; set; }
    public long DiskUsedBytes { get; set; }

    public DockerInfo Docker { get; set; } = new();
}

public class DockerInfo
{
    public bool Available { get; set; }
    public string? Version { get; set; }
    public string? Error { get; set; }
    public int Containers { get; set; }
    public int ContainersRunning { get; set; }
    public int Images { get; set; }
}

/// <summary>Returned by the demon on GET /api/system/logs</summary>
public class DemonLogsResponse
{
    public List<string> Lines { get; set; } = [];
}

/// <summary>Returned by the panel on GET /api/nodes/remote/boot</summary>
public class BootResponse
{
    public string NodeName { get; set; } = "";

    /// <summary>Uuid and name only, the full configurations come from GET /api/nodes/remote/servers</summary>
    public List<BootServer> Servers { get; set; } = [];
}

public class BootServer
{
    public Guid Uuid { get; set; }
    public string Name { get; set; } = "";
}

// ─── SFTP Authentication: POST /api/nodes/remote/sftp/auth ──────────────────

public class DemonSftpAuthRequest
{
    public string Username { get; set; } = "";
    public string ServerShortId { get; set; } = "";
    public string AuthType { get; set; } = ""; // "password" or "publickey"
    public string? Password { get; set; }
    public string? PublicKey { get; set; }
    public string ClientIp { get; set; } = "";
}

public class DemonSftpAuthResponse
{
    public bool Success { get; set; }
    public string? ErrorCode { get; set; }
    public string? ErrorMessage { get; set; }
    public int UserId { get; set; }
    public Guid ServerUuid { get; set; }
    public string ServerName { get; set; } = "";
    public List<string> Permissions { get; set; } = [];
    public bool ReadOnly { get; set; }
    public long DiskLimitBytes { get; set; }
    public List<string> DeniedFileExtensions { get; set; } = [];
}

public class DemonSftpActivityBatchRequest
{
    public Guid ServerUuid { get; set; }
    public int UserId { get; set; }
    public string ClientIp { get; set; } = "";
    public int FilesUploaded { get; set; }
    public int FilesDeleted { get; set; }
    public List<string> SummaryFiles { get; set; } = [];
}

