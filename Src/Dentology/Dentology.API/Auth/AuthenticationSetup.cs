using System.Security.Cryptography;
using Dentology.Contracts.Auth;
using Dentology.Domain.Core;
using Dentology.Infrastructure.Security;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.IdentityModel.Tokens;

namespace Dentology.API.Auth;

public static class AuthenticationSetup
{
    /// <summary>
    /// JWT bearer authentication and one policy per permission (work plan §12).
    /// Program.cs makes every controller require a signed-in user unless it says <c>[AllowAnonymous]</c>.
    /// </summary>
    public static WebApplicationBuilder AddDentologyAuthentication(this WebApplicationBuilder builder)
    {
        ArgumentNullException.ThrowIfNull(builder);
        EnsureSigningKey(builder);

        var jwtSection = builder.Configuration.GetSection(JwtOptions.SectionName);
        builder.Services.Configure<JwtOptions>(jwtSection);
        var jwt = jwtSection.Get<JwtOptions>() ?? new JwtOptions();

        builder.Services.AddHttpContextAccessor();
        builder.Services.AddScoped<ICurrentUserContext, HttpCurrentUserContext>();

        builder.Services
            .AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
            .AddJwtBearer(options =>
            {
                options.MapInboundClaims = false;
                options.TokenValidationParameters = new TokenValidationParameters
                {
                    ValidIssuer = jwt.Issuer,
                    ValidAudience = jwt.Audience,
                    IssuerSigningKey = JwtTokenService.CreateSigningKey(jwt.SigningKey),
                    ValidAlgorithms = [SecurityAlgorithms.HmacSha256],
                    NameClaimType = DentologyClaims.Name,
                    RoleClaimType = DentologyClaims.Role,
                    ClockSkew = TimeSpan.FromSeconds(30),
                };

                // Browsers cannot send headers on a WebSocket: SignalR passes the token in the query string.
                options.Events = new JwtBearerEvents
                {
                    OnMessageReceived = context =>
                    {
                        var token = context.Request.Query["access_token"];
                        if (!string.IsNullOrEmpty(token) && context.HttpContext.Request.Path.StartsWithSegments("/hubs"))
                        {
                            context.Token = token;
                        }

                        return Task.CompletedTask;
                    },
                };
            });

        var authorization = builder.Services.AddAuthorizationBuilder();
        foreach (var (permission, roles) in Permissions.RolesByPermission)
        {
            authorization.AddPolicy(permission, policy => policy.RequireAuthenticatedUser().RequireRole(roles));
        }

        return builder;
    }

    /// <summary>
    /// The signing key comes from User Secrets or the environment. In Development, a missing key is
    /// replaced by a random one, so the API runs out of the box (sessions end when it restarts).
    /// </summary>
    private static void EnsureSigningKey(WebApplicationBuilder builder)
    {
        var key = builder.Configuration[$"{JwtOptions.SectionName}:{nameof(JwtOptions.SigningKey)}"];
        if (!string.IsNullOrEmpty(key))
        {
            return;
        }

        if (!builder.Environment.IsDevelopment())
        {
            throw new InvalidOperationException(
                "Jwt:SigningKey is not configured. Set it with User Secrets or an environment variable.");
        }

        builder.Configuration.AddInMemoryCollection(new Dictionary<string, string?>
        {
            [$"{JwtOptions.SectionName}:{nameof(JwtOptions.SigningKey)}"] =
                Convert.ToBase64String(RandomNumberGenerator.GetBytes(48)),
        });
    }
}
