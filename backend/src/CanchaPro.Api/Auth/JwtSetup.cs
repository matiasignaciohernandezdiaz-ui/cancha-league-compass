using System.Security.Claims;
using System.Text;
using CanchaPro.Application;
using CanchaPro.Application.Auth;
using CanchaPro.Domain.Entities;
using CanchaPro.Domain.Security;
using CanchaPro.Infrastructure.Persistence;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;

namespace CanchaPro.Api.Auth;

/// <summary>Configuración del JWT (sección "Jwt"). La clave va en user-secrets o variables de entorno.</summary>
public sealed class JwtOptions
{
    public const string Section = "Jwt";
    public string Issuer { get; set; } = "canchapro-api";
    public string Audience { get; set; } = "canchapro-web";
    public const int MinKeyBytes = 32;

    /// <summary>Clave HMAC: Base64 de ≥ 32 bytes aleatorios. Nunca en archivos versionados.</summary>
    public string SigningKey { get; set; } = "";

    public SymmetricSecurityKey Key() => new(Convert.FromBase64String(SigningKey.Trim()));

    /// <summary>
    /// Base64 canónico (sin espacios: se recodifica igual) de ≥ 32 bytes y sin patrones evidentes. Una frase de
    /// texto puede ser Base64 válido por casualidad; se rechaza si no mezcla mayúsculas y minúsculas o si repite
    /// bytes. Para una clave aleatoria de 32 bytes, la probabilidad de rechazo es despreciable (&lt; 1e-9).
    /// </summary>
    public bool IsStrongKey()
    {
        var key = SigningKey.Trim();
        byte[] bytes;
        try { bytes = Convert.FromBase64String(key); }
        catch (FormatException) { return false; }
        return Convert.ToBase64String(bytes) == key && bytes.Length >= MinKeyBytes && bytes.Distinct().Count() >= 16 &&
               key.Any(char.IsAsciiLetterUpper) && key.Any(char.IsAsciiLetterLower);
    }
}

/// <summary>Emite access tokens HS256 de vida corta con sub, sello de seguridad y jti.</summary>
internal sealed class AccessTokenIssuer(IOptions<JwtOptions> jwt, IOptions<AuthOptions> auth, IClock clock) : IAccessTokenIssuer
{
    public const string StampClaim = "stamp";

    public (string Token, int ExpiresInSeconds) Issue(Guid userId, string securityStamp)
    {
        var minutes = auth.Value.AccessTokenMinutes;
        var now = clock.UtcNow.UtcDateTime;
        var token = new JsonWebTokenHandler().CreateToken(new SecurityTokenDescriptor
        {
            Issuer = jwt.Value.Issuer,
            Audience = jwt.Value.Audience,
            IssuedAt = now,
            NotBefore = now,
            Expires = now.AddMinutes(minutes),
            SigningCredentials = new SigningCredentials(jwt.Value.Key(), SecurityAlgorithms.HmacSha256),
            Claims = new Dictionary<string, object>
            {
                [JwtRegisteredClaimNames.Sub] = userId.ToString(),
                [JwtRegisteredClaimNames.Jti] = Guid.NewGuid().ToString("N"),
                [StampClaim] = securityStamp,
            },
        });
        return (token, minutes * 60);
    }
}

/// <summary>
/// Usuario actual: el que validó el JWT y cuyo estado se leyó de la base de datos en esta petición
/// (roles, equipo, activo). Sin token válido ⇒ Público.
/// </summary>
internal sealed class CurrentUser(IHttpContextAccessor http) : ICurrentUser
{
    public const string ItemKey = "canchapro.user";

    public Actor Actor => http.HttpContext?.Items[ItemKey] is User u
        ? Actor.From(u.Id, u.Active, u.TeamId, u.Roles.Select(r => r.Role))
        : Actor.Public;
}

public static class JwtSetup
{
    public static IServiceCollection AddApiAuthentication(this IServiceCollection services, IConfiguration config)
    {
        services.AddOptions<JwtOptions>().Bind(config.GetSection(JwtOptions.Section)).ValidateOnStart()
            .Validate(o => o.IsStrongKey(),
                "Jwt:SigningKey debe ser Base64 de al menos 32 bytes aleatorios (p. ej. RandomNumberGenerator.GetBytes(32)). " +
                "Configúrala con user-secrets o variables de entorno.")
            .Validate(o => !string.IsNullOrWhiteSpace(o.Issuer) && !string.IsNullOrWhiteSpace(o.Audience),
                "Jwt:Issuer y Jwt:Audience son obligatorios.");

        services.AddHttpContextAccessor();
        services.AddScoped<IAccessTokenIssuer, AccessTokenIssuer>();
        services.AddScoped<ICurrentUser, CurrentUser>();

        services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme).AddJwtBearer();
        services.AddOptions<JwtBearerOptions>(JwtBearerDefaults.AuthenticationScheme)
            .Configure<IOptions<JwtOptions>>((o, jwt) =>
            {
                o.MapInboundClaims = false;
                o.IncludeErrorDetails = false; // no revelar por qué se rechazó el token
                o.TokenValidationParameters = new TokenValidationParameters
                {
                    ValidateIssuer = true,
                    ValidIssuer = jwt.Value.Issuer,
                    ValidateAudience = true,
                    ValidAudience = jwt.Value.Audience,
                    ValidateLifetime = true,
                    RequireExpirationTime = true,
                    RequireSignedTokens = true,
                    ValidateIssuerSigningKey = true,
                    IssuerSigningKey = jwt.Value.Key(),
                    ValidAlgorithms = [SecurityAlgorithms.HmacSha256], // evita "alg: none" y confusión de algoritmos
                    ClockSkew = TimeSpan.FromSeconds(30),
                    NameClaimType = JwtRegisteredClaimNames.Sub,
                };
                o.Events = new JwtBearerEvents
                {
                    // Revocación inmediata: el usuario debe existir, estar activo, tener roles y el mismo sello.
                    OnTokenValidated = async ctx =>
                    {
                        var sub = ctx.Principal?.FindFirstValue(JwtRegisteredClaimNames.Sub);
                        var stamp = ctx.Principal?.FindFirstValue(AccessTokenIssuer.StampClaim);
                        if (!Guid.TryParse(sub, out var id) || string.IsNullOrEmpty(stamp)) { ctx.Fail("token"); return; }
                        var db = ctx.HttpContext.RequestServices.GetRequiredService<CanchaProDbContext>();
                        var user = await db.Users.AsNoTracking().Include(u => u.Roles)
                            .FirstOrDefaultAsync(u => u.Id == id, ctx.HttpContext.RequestAborted);
                        if (user is null || !user.Active || user.Roles.Count == 0 || user.SecurityStamp != stamp)
                        {
                            ctx.Fail("revocado");
                            return;
                        }
                        ctx.HttpContext.Items[CurrentUser.ItemKey] = user;
                    },
                };
            });
        services.AddAuthorization();
        return services;
    }
}
