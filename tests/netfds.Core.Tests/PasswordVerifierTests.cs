using Netfds.Auth;
using Netfds.Core.Configuration;

namespace netfds.Core.Tests;

public sealed class PasswordVerifierTests
{
    [Fact]
    public void Verifies_PlaintextPassword()
    {
        var options = new AuthOptions
        {
            Admin = new LocalAdminOptions { Username = "admin", Password = "correct horse battery staple" },
        };

        Assert.True(PasswordVerifier.Verify(options, "admin", "correct horse battery staple"));
        Assert.False(PasswordVerifier.Verify(options, "admin", "wrong"));
        Assert.False(PasswordVerifier.Verify(options, "other", "correct horse battery staple"));
    }

    [Fact]
    public void Verifies_Pbkdf2Hash()
    {
        var hash = PasswordVerifier.Hash("secret", 10_000);
        var options = new AuthOptions
        {
            Admin = new LocalAdminOptions { Username = "admin", PasswordHash = hash },
        };

        Assert.True(PasswordVerifier.Verify(options, "admin", "secret"));
        Assert.False(PasswordVerifier.Verify(options, "admin", "not-secret"));
    }
}
