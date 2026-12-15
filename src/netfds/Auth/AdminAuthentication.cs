using System.Security.Claims;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authentication.OpenIdConnect;
using Microsoft.EntityFrameworkCore;
using Microsoft.IdentityModel.Tokens;
using Netfds.Core.Configuration;
using Netfds.Core.Domain;
using Netfds.Infrastructure.Data;

namespace Netfds.Auth;

public static class AdminAuthentication
{
    public const string AdminPolicy = "NetfdsAdmin";
    public const string AdminRole = "netfds-admin";

    public static IServiceCollection AddNetfdsAuthentication(
        this IServiceCollection services,
        IConfiguration configuration)
    {
        var auth = configuration.GetSection("Auth").Get<AuthOptions>() ?? new AuthOptions();
        var mode = auth.Mode.Trim();
        var hasOidc = !string.IsNullOrWhiteSpace(auth.Oidc.Authority) && !string.IsNullOrWhiteSpace(auth.Oidc.ClientId);
        var hasPassword = !string.IsNullOrWhiteSpace(auth.Admin.Username) &&
                          (!string.IsNullOrWhiteSpace(auth.Admin.Password) || !string.IsNullOrWhiteSpace(auth.Admin.PasswordHash));

        var useOidc = mode.Equals("Oidc", StringComparison.OrdinalIgnoreCase) ||
                      (mode.Equals("Auto", StringComparison.OrdinalIgnoreCase) && hasOidc);
        var usePassword = mode.Equals("Password", StringComparison.OrdinalIgnoreCase) ||
                          (mode.Equals("Auto", StringComparison.OrdinalIgnoreCase) && !useOidc);

        if (useOidc && !hasOidc)
        {
            throw new InvalidOperationException("Auth:Mode is Oidc but Auth:Oidc:Authority or Auth:Oidc:ClientId is missing.");
        }

        if (usePassword && !hasPassword)
        {
            throw new InvalidOperationException(
                "Admin authentication is not configured. Set Auth__Oidc__Authority/Auth__Oidc__ClientId or Auth__Admin__Username/Auth__Admin__Password.");
        }

        var authentication = services.AddAuthentication(options =>
        {
            options.DefaultScheme = CookieAuthenticationDefaults.AuthenticationScheme;
            options.DefaultSignInScheme = CookieAuthenticationDefaults.AuthenticationScheme;
            options.DefaultChallengeScheme = useOidc
                ? OpenIdConnectDefaults.AuthenticationScheme
                : CookieAuthenticationDefaults.AuthenticationScheme;
        });

        authentication.AddCookie(options =>
        {
            options.Cookie.Name = "netfds.admin";
            options.Cookie.HttpOnly = true;
            options.Cookie.SameSite = SameSiteMode.Lax;
            options.Cookie.SecurePolicy = CookieSecurePolicy.SameAsRequest;
            options.LoginPath = "/admin/login";
            options.LogoutPath = "/admin/logout";
            options.AccessDeniedPath = "/admin/denied";
            options.SlidingExpiration = true;
            options.ExpireTimeSpan = TimeSpan.FromHours(12);
        });

        if (useOidc)
        {
            authentication.AddOpenIdConnect(options =>
            {
                options.Authority = auth.Oidc.Authority;
                options.ClientId = auth.Oidc.ClientId;
                options.ClientSecret = string.IsNullOrWhiteSpace(auth.Oidc.ClientSecret) ? null : auth.Oidc.ClientSecret;
                options.ResponseType = "code";
                options.UsePkce = true;
                options.SaveTokens = true;
                options.GetClaimsFromUserInfoEndpoint = true;
                options.RequireHttpsMetadata = auth.Oidc.RequireHttpsMetadata;
                options.Scope.Clear();
                foreach (var scope in auth.Oidc.Scopes)
                {
                    options.Scope.Add(scope);
                }

                options.TokenValidationParameters = new TokenValidationParameters
                {
                    NameClaimType = "name",
                    RoleClaimType = auth.Oidc.RoleClaimType,
                };
                options.Events = new OpenIdConnectEvents
                {
                    OnTokenValidated = async context =>
                    {
                        var principal = context.Principal;
                        var subject = principal?.FindFirstValue(ClaimTypes.NameIdentifier)
                                      ?? principal?.FindFirstValue("sub");
                        if (string.IsNullOrWhiteSpace(subject))
                        {
                            return;
                        }

                        var db = context.HttpContext.RequestServices.GetRequiredService<NetfdsDbContext>();
                        var user = await db.AdminUsers.SingleOrDefaultAsync(x => x.Subject == subject);
                        if (user is null)
                        {
                            user = new AdminUser { Subject = subject };
                            db.AdminUsers.Add(user);
                        }

                        user.Email = principal?.FindFirstValue(ClaimTypes.Email) ?? principal?.FindFirstValue("email");
                        user.DisplayName = principal?.FindFirstValue("name") ?? user.Email;
                        user.LastLoginAt = DateTimeOffset.UtcNow;
                        await db.SaveChangesAsync();
                    },
                };
            });
        }

        services.AddAuthorization(options =>
        {
            options.AddPolicy(AdminPolicy, policy => policy
                .RequireAuthenticatedUser()
                .RequireAssertion(context => IsAdmin(context.User, auth)));
        });

        return services;
    }

    public static bool IsAdmin(ClaimsPrincipal principal, AuthOptions options)
    {
        if (options.Oidc.AdminEmails.Any(x => string.Equals(x, principal.FindFirstValue(ClaimTypes.Email) ?? principal.FindFirstValue("email"), StringComparison.OrdinalIgnoreCase)))
        {
            return true;
        }

        if (options.Oidc.AdminSubjects.Any(x => string.Equals(x, principal.FindFirstValue(ClaimTypes.NameIdentifier) ?? principal.FindFirstValue("sub"), StringComparison.Ordinal)))
        {
            return true;
        }

        return principal.IsInRole(options.Oidc.AdminRole) ||
               principal.IsInRole(AdminRole);
    }

    public static ClaimsPrincipal CreateLocalPrincipal(string username, AuthOptions options)
    {
        var claims = new List<Claim>
        {
            new(ClaimTypes.NameIdentifier, $"local:{username}"),
            new(ClaimTypes.Name, username),
            new(ClaimTypes.Role, string.IsNullOrWhiteSpace(options.Oidc.AdminRole) ? AdminRole : options.Oidc.AdminRole),
        };
        var identity = new ClaimsIdentity(claims, CookieAuthenticationDefaults.AuthenticationScheme);
        return new ClaimsPrincipal(identity);
    }
}
