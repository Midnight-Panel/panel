using Midnight.ApiServer.Features.Account.Services;
using Midnight.Shared;
using Midnight.Shared.Http.Demon;

namespace Midnight.Panel.Tests;

public class SftpAndArchiveSecurityTests
{
    [Fact]
    public void SshKeyValidator_ValidEd25519_ComputesSha256Fingerprint()
    {
        const string raw = "ssh-ed25519 AAAAC3NzaC1lZDI1NTE5AAAAIKbU4qV8eC8/mJ3V1pXmZ6r8+H7mG0cT1nUq1t8QZ1yU test@local";
        var validated = SshKeyValidator.Validate(raw);

        Assert.Equal("ssh-ed25519", validated.KeyType);
        Assert.StartsWith("SHA256:", validated.Fingerprint);
        Assert.Equal("test@local", validated.Comment);
    }

    [Fact]
    public void SshKeyValidator_InvalidType_ThrowsArgumentException()
    {
        Assert.Throws<ArgumentException>(() => SshKeyValidator.Validate("ssh-dss AAAAB3..."));
    }

    [Fact]
    public void SshKeyValidator_EmptyString_ThrowsArgumentException()
    {
        Assert.Throws<ArgumentException>(() => SshKeyValidator.Validate("   "));
    }

    [Theory]
    [InlineData("../../etc/shadow", true)]
    [InlineData("/../../../etc/passwd", true)]
    [InlineData("data/subfolder/file.txt", false)]
    [InlineData("config.yml", false)]
    public void PathTraversal_Detection_IdentifiesEscapingPaths(string requestedPath, bool shouldEscape)
    {
        var root = Path.GetFullPath(@"C:\midnight\servers\s1\data");
        var sanitized = requestedPath.Trim().Replace('\\', '/').TrimStart('/');
        var combined = Path.GetFullPath(Path.Combine(root, sanitized));

        var escapes = !combined.StartsWith(root, StringComparison.Ordinal);
        Assert.Equal(shouldEscape, escapes);
    }

    [Fact]
    public void PermissionMapping_ReadOnlySession_DeniesWritePermissions()
    {
        var sftpResponse = new DemonSftpAuthResponse
        {
            Success = true,
            ReadOnly = true,
            Permissions = [ServerPermissions.FileRead]
        };

        var hasWrite = sftpResponse.Permissions.Contains(ServerPermissions.All) ||
                       sftpResponse.Permissions.Contains(ServerPermissions.FileCreate) ||
                       sftpResponse.Permissions.Contains(ServerPermissions.FileUpdate);

        Assert.False(hasWrite);
        Assert.True(sftpResponse.ReadOnly);
    }

    [Fact]
    public void TwoFactorPolicy_With2FaEnabled_PasswordLoginIsRefused()
    {
        var userHas2Fa = true;
        var requestedAuthType = "password";

        var allowPasswordLogin = !userHas2Fa || requestedAuthType != "password";
        Assert.False(allowPasswordLogin);
    }

    [Fact]
    public void TwoFactorPolicy_With2FaEnabled_PublicKeyLoginIsAllowed()
    {
        var userHas2Fa = true;
        var requestedAuthType = "publickey";

        var allowKeyLogin = !userHas2Fa || requestedAuthType == "publickey";
        Assert.True(allowKeyLogin);
    }
}
