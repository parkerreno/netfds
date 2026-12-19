using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Netfds.Auth;
using Netfds.Core.Configuration;

namespace netfds.IntegrationTests;

public sealed class AdminOidcLogoutTests(NetfdsFactory factory) : IClassFixture<NetfdsFactory>
{
    [Fact]
    public async Task LogoutRedirectsToConfiguredOidcEndSessionEndpoint()
    {
        using var oidcFactory = factory.WithWebHostBuilder(builder =>
        {
            builder.ConfigureAppConfiguration((_, configuration) =>
            {
                configuration.AddInMemoryCollection(new Dictionary<string, string?>
                {
                    ["Auth:Mode"] = "Oidc",
                    ["Auth:Oidc:Authority"] = "https://issuer.example",
                    ["Auth:Oidc:ClientId"] = "netfds-client",
                    ["Auth:Oidc:LogoutUrl"] = "https://issuer.example/logout",
                });
            });
        });

        using var client = oidcFactory.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });

        using (var scope = oidcFactory.Services.CreateScope())
        {
            var cookieOptions = scope.ServiceProvider
                .GetRequiredService<IOptionsMonitor<CookieAuthenticationOptions>>()
                .Get(CookieAuthenticationDefaults.AuthenticationScheme);
            var authOptions = scope.ServiceProvider.GetRequiredService<IOptions<AuthOptions>>().Value;
            var principal = AdminAuthentication.CreateLocalPrincipal("admin", authOptions);
            var ticket = new AuthenticationTicket(
                principal,
                new AuthenticationProperties(),
                CookieAuthenticationDefaults.AuthenticationScheme);
            client.DefaultRequestHeaders.Add(
                "Cookie",
                $"{cookieOptions.Cookie.Name}={cookieOptions.TicketDataFormat.Protect(ticket)}");
        }

        var adminPage = await client.GetStringAsync("/admin");
        var token = ExtractToken(adminPage);
        var response = await client.PostAsync(
            "/admin/logout",
            new FormUrlEncodedContent(new Dictionary<string, string> { ["__RequestVerificationToken"] = token }));

        Assert.Equal(System.Net.HttpStatusCode.Redirect, response.StatusCode);
        var location = response.Headers.Location?.OriginalString;
        Assert.NotNull(location);
        Assert.StartsWith("https://issuer.example/logout?", location);
        Assert.Contains("post_logout_redirect_uri=http%3A%2F%2Flocalhost%2F", location);
        Assert.Contains("client_id=netfds-client", location);
    }

    private static string ExtractToken(string html)
    {
        var match = System.Text.RegularExpressions.Regex.Match(
            html,
            "name=\"__RequestVerificationToken\"[^>]*value=\"([^\"]+)\"");
        Assert.True(match.Success, "Antiforgery token not found in page.");
        return match.Groups[1].Value;
    }
}
