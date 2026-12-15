using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Configuration;

namespace netfds.IntegrationTests;

public sealed class NetfdsFactory : WebApplicationFactory<Program>
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), $"netfds-integration-{Guid.CreateVersion7():N}");

    public NetfdsFactory()
    {
        // The host configuration provider is established before WebApplicationFactory's
        // ConfigureAppConfiguration callback in this minimal-hosting app.
        Environment.SetEnvironmentVariable("NETFDS__DATA_DIRECTORY", DataDirectory);
    }

    public string DataDirectory => Path.Combine(_root, "data");

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Development");
        builder.ConfigureAppConfiguration((_, configuration) =>
        {
            configuration.AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Netfds:DataDirectory"] = DataDirectory,
                ["Netfds:PublicBaseUrl"] = "http://localhost",
                ["Netfds:EnableHttpsRedirection"] = "false",
                ["Auth:Mode"] = "Password",
                ["Auth:Admin:Username"] = "admin",
                ["Auth:Admin:Password"] = "test-password",
                ["Database:Provider"] = "Sqlite",
            });
        });
    }

    protected override void Dispose(bool disposing)
    {
        base.Dispose(disposing);
        if (!disposing)
        {
            return;
        }

        Environment.SetEnvironmentVariable("NETFDS__DATA_DIRECTORY", null);
        try
        {
            Directory.Delete(_root, recursive: true);
        }
        catch
        {
            // Best-effort cleanup.
        }
    }
}

