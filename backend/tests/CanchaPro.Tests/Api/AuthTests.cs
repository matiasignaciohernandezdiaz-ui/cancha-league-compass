using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using CanchaPro.Api.Auth;
using CanchaPro.Application;
using CanchaPro.Application.Auth;
using CanchaPro.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;

namespace CanchaPro.Tests.Api;

/// <summary>Autenticación y sesiones: pruebas positivas y negativas (OWASP API2, A07, ASVS V6/V7/V9).</summary>
public sealed class AuthTests : IDisposable
{
    private const string Pass = "Fútbol-Seguro-2026!";
    private static readonly string[] AdminRole = ["admin"];
    private readonly ApiFactory _api = new();
    private readonly HttpClient _client;

    public AuthTests() =>
        _client = _api.CreateClient(new() { BaseAddress = new Uri("https://localhost"), HandleCookies = true });

    public void Dispose()
    {
        _client.Dispose();
        _api.Dispose();
    }

    private static Uri U(string path) => new(path, UriKind.Relative);

    private Task<HttpResponseMessage> Login(string email, string password, HttpClient? client = null) =>
        (client ?? _client).PostAsJsonAsync(U("/api/v1/auth/login"), new { email, password });

    private static async Task<JsonElement> Json(HttpResponseMessage res) =>
        JsonDocument.Parse(await res.Content.ReadAsStringAsync()).RootElement;

    private static string? SetCookie(HttpResponseMessage res, string name) =>
        res.Headers.TryGetValues("Set-Cookie", out var values)
            ? values.FirstOrDefault(v => v.StartsWith(name + "=", StringComparison.Ordinal))
            : null;

    private static string CookieToken(HttpResponseMessage res, string name) =>
        SetCookie(res, name)!.Split(';')[0][(name.Length + 1)..];

    private async Task<HttpResponseMessage> Refresh(string? csrf, HttpClient? client = null)
    {
        using var req = new HttpRequestMessage(HttpMethod.Post, "/api/v1/auth/refresh");
        if (csrf is not null) req.Headers.Add(AuthEndpoints.CsrfHeader, csrf);
        return await (client ?? _client).SendAsync(req);
    }

    private async Task<HttpResponseMessage> Me(string? token)
    {
        using var req = new HttpRequestMessage(HttpMethod.Get, "/api/v1/auth/me");
        if (token is not null) req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        return await _client.SendAsync(req);
    }

    [Fact]
    public async Task LoginReturnsSessionAndSecureCookiesWithoutSecrets()
    {
        var u = await _api.SeedUserAsync("admin@ejemplo.cl", Pass, [Role.Admin]);
        using var res = await Login("ADMIN@ejemplo.cl ", Pass);
        Assert.Equal(HttpStatusCode.OK, res.StatusCode);
        var body = await Json(res);
        Assert.False(string.IsNullOrEmpty(body.GetProperty("accessToken").GetString()));
        Assert.Equal(600, body.GetProperty("expiresIn").GetInt32());
        Assert.Equal(u.Id, body.GetProperty("user").GetProperty("id").GetGuid());
        Assert.Equal("admin", body.GetProperty("user").GetProperty("roles")[0].GetString());
        var raw = body.ToString();
        foreach (var secret in new[] { "passwordHash", "securityStamp", "failedLoginCount", Pass })
            Assert.DoesNotContain(secret, raw, StringComparison.OrdinalIgnoreCase);

        var rt = SetCookie(res, AuthEndpoints.RefreshCookie)!.ToLowerInvariant();
        Assert.Contains("httponly", rt, StringComparison.Ordinal);
        Assert.Contains("secure", rt, StringComparison.Ordinal);
        Assert.Contains("samesite=strict", rt, StringComparison.Ordinal);
        Assert.Contains("path=/api/v1/auth", rt, StringComparison.Ordinal);
        var csrf = SetCookie(res, AuthEndpoints.CsrfCookie)!.ToLowerInvariant();
        Assert.DoesNotContain("httponly", csrf, StringComparison.Ordinal);
        Assert.Contains("samesite=strict", csrf, StringComparison.Ordinal);
    }

    [Fact]
    public async Task FailuresAreIndistinguishable()
    {
        await _api.SeedUserAsync("real@ejemplo.cl", Pass, [Role.Organizador]);
        await _api.SeedUserAsync("inactivo@ejemplo.cl", Pass, [Role.Organizador], active: false);
        var titles = new List<string>();
        foreach (var (email, pass) in new[] { ("real@ejemplo.cl", "otra-clave-mala-123"), ("noexiste@ejemplo.cl", Pass), ("inactivo@ejemplo.cl", Pass) })
        {
            using var res = await Login(email, pass);
            Assert.Equal(HttpStatusCode.Unauthorized, res.StatusCode);
            Assert.False(res.Headers.Contains("Set-Cookie"));
            titles.Add((await Json(res)).GetProperty("title").GetString()!);
        }
        Assert.Single(titles.Distinct()); // mismo mensaje: no revela si el correo existe o está inactivo
    }

    [Fact]
    public async Task LoginRejectsMissingFieldsAndMassAssignment()
    {
        using var missing = await _client.PostAsJsonAsync(U("/api/v1/auth/login"), new { email = "a@b.cl" });
        Assert.Equal(HttpStatusCode.BadRequest, missing.StatusCode);
        using var extra = await _client.PostAsJsonAsync(U("/api/v1/auth/login"), new { email = "a@b.cl", password = Pass, roles = AdminRole });
        Assert.Equal(HttpStatusCode.BadRequest, extra.StatusCode);
    }

    [Theory]
    [InlineData("Development")]
    [InlineData("Production")]
    public async Task MalformedBodiesReturn400InEveryEnvironment(string environment)
    {
        // En Development, Minimal API lanza BadHttpRequestException: debe seguir siendo 400, no 500.
        using var api = new ApiFactory().With("environment", environment).With("AllowedHosts", "localhost");
        using var client = api.CreateClient(new() { BaseAddress = new Uri("https://localhost") });
        using var extra = await client.PostAsJsonAsync(U("/api/v1/auth/login"), new { email = "a@b.cl", password = Pass, roles = AdminRole });
        Assert.Equal(HttpStatusCode.BadRequest, extra.StatusCode);
        Assert.Equal("application/problem+json", extra.Content.Headers.ContentType?.MediaType);
        using var bad = await client.PostAsync(U("/api/v1/auth/login"), new StringContent("{no es json", System.Text.Encoding.UTF8, "application/json"));
        Assert.Equal(HttpStatusCode.BadRequest, bad.StatusCode);
        var body = await bad.Content.ReadAsStringAsync();
        Assert.DoesNotContain("Exception", body, StringComparison.Ordinal);
    }

    [Fact]
    public async Task AccountLocksAfterRepeatedFailures()
    {
        var u = await _api.SeedUserAsync("bloqueo@ejemplo.cl", Pass, [Role.Delegado]);
        for (var i = 0; i < 5; i++) (await Login("bloqueo@ejemplo.cl", "clave-incorrecta-999")).Dispose();
        using var res = await Login("bloqueo@ejemplo.cl", Pass); // correcta, pero bloqueada
        Assert.Equal(HttpStatusCode.Unauthorized, res.StatusCode);
        var locked = await _api.WithDbAsync(db => db.AuditLogs.AnyAsync(a => a.UserId == u.Id && a.Outcome == "locked"));
        Assert.True(locked);
    }

    [Fact]
    public async Task LoginIsRateLimitedPerIp()
    {
        using var api = new ApiFactory().With("RateLimiting:AuthPermitsPerMinute", "3");
        using var client = api.CreateClient(new() { BaseAddress = new Uri("https://localhost") });
        for (var i = 0; i < 3; i++) (await Login("x@ejemplo.cl", "cualquiera-12345", client)).Dispose();
        using var res = await Login("x@ejemplo.cl", "cualquiera-12345", client);
        Assert.Equal(HttpStatusCode.TooManyRequests, res.StatusCode);
    }

    [Fact]
    public async Task MeRequiresValidTokenAndReturnsOnlyCaller()
    {
        var team = Guid.NewGuid();
        var d = await _api.SeedUserAsync("delegado@ejemplo.cl", Pass, [Role.Delegado], teamId: team);
        await _api.SeedUserAsync("otro@ejemplo.cl", Pass, [Role.Admin]);
        using (var anon = await Me(null)) Assert.Equal(HttpStatusCode.Unauthorized, anon.StatusCode);

        using var login = await Login("delegado@ejemplo.cl", Pass);
        var token = (await Json(login)).GetProperty("accessToken").GetString()!;
        using var me = await Me(token);
        Assert.Equal(HttpStatusCode.OK, me.StatusCode);
        var body = await Json(me);
        Assert.Equal(d.Id, body.GetProperty("id").GetGuid());
        Assert.Equal(team, body.GetProperty("teamId").GetGuid());
        Assert.Equal("delegado", body.GetProperty("roles")[0].GetString());
    }

    [Theory]
    [InlineData("issuer")]
    [InlineData("audience")]
    [InlineData("expired")]
    [InlineData("key")]
    [InlineData("none")]
    [InlineData("tampered")]
    public async Task InvalidTokensAreRejected(string kind)
    {
        var u = await _api.SeedUserAsync("jwt@ejemplo.cl", Pass, [Role.Admin]);
        var stamp = await _api.WithDbAsync(db => db.Users.Where(x => x.Id == u.Id).Select(x => x.SecurityStamp).SingleAsync());
        var key = new SymmetricSecurityKey(Convert.FromBase64String(_api.JwtKey));
        var now = DateTime.UtcNow;
        var descriptor = new SecurityTokenDescriptor
        {
            Issuer = kind == "issuer" ? "atacante" : "canchapro-api",
            Audience = kind == "audience" ? "otra-app" : "canchapro-web",
            IssuedAt = kind == "expired" ? now.AddHours(-2) : now,
            NotBefore = kind == "expired" ? now.AddHours(-2) : now,
            Expires = kind == "expired" ? now.AddHours(-1) : now.AddMinutes(5),
            SigningCredentials = kind == "none" ? null : new SigningCredentials(
                kind == "key" ? new SymmetricSecurityKey(new byte[32]) : key, SecurityAlgorithms.HmacSha256),
            Claims = new Dictionary<string, object> { ["sub"] = u.Id.ToString(), ["stamp"] = stamp },
        };
        var token = new JsonWebTokenHandler().CreateToken(descriptor);
        if (kind == "tampered") token = token[..^4] + (token[^4] == 'A' ? "BBBB" : "AAAA");
        using var res = await Me(token);
        Assert.Equal(HttpStatusCode.Unauthorized, res.StatusCode);
        Assert.False((await res.Content.ReadAsStringAsync()).Contains("signature", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public async Task RefreshRotatesTokenAndRequiresCsrf()
    {
        await _api.SeedUserAsync("rot@ejemplo.cl", Pass, [Role.Organizador]);
        using var login = await Login("rot@ejemplo.cl", Pass);
        var csrf = CookieToken(login, AuthEndpoints.CsrfCookie);
        var rt1 = CookieToken(login, AuthEndpoints.RefreshCookie);

        using (var noCsrf = await Refresh(null)) Assert.Equal(HttpStatusCode.Forbidden, noCsrf.StatusCode);
        using (var badCsrf = await Refresh("falso")) Assert.Equal(HttpStatusCode.Forbidden, badCsrf.StatusCode);

        using var ok = await Refresh(csrf); // el rechazo CSRF no consumió la sesión
        Assert.Equal(HttpStatusCode.OK, ok.StatusCode);
        Assert.NotEqual(rt1, CookieToken(ok, AuthEndpoints.RefreshCookie));
        var stored = await _api.WithDbAsync(db => db.RefreshTokens.Select(t => t.TokenHash).ToListAsync());
        Assert.DoesNotContain(rt1, stored); // solo hashes en la base de datos
    }

    [Fact]
    public async Task ReusingRotatedTokenRevokesWholeSession()
    {
        await _api.SeedUserAsync("reuse@ejemplo.cl", Pass, [Role.Organizador]);
        using var login = await Login("reuse@ejemplo.cl", Pass);
        var csrf = CookieToken(login, AuthEndpoints.CsrfCookie);
        var stolen = CookieToken(login, AuthEndpoints.RefreshCookie);
        (await Refresh(csrf)).Dispose(); // uso legítimo → rota

        // Atacante con el token antiguo (cliente sin cookies del usuario).
        using var attacker = _api.CreateClient(new() { BaseAddress = new Uri("https://localhost"), HandleCookies = false });
        using var req = new HttpRequestMessage(HttpMethod.Post, "/api/v1/auth/refresh");
        req.Headers.Add("Cookie", $"{AuthEndpoints.RefreshCookie}={stolen}");
        req.Headers.Add(AuthEndpoints.CsrfHeader, csrf);
        using var reuse = await attacker.SendAsync(req);
        Assert.Equal(HttpStatusCode.Unauthorized, reuse.StatusCode);

        using var legit = await Refresh(csrf); // la familia completa quedó revocada
        Assert.Equal(HttpStatusCode.Unauthorized, legit.StatusCode);
        Assert.True(await _api.WithDbAsync(db => db.AuditLogs.AnyAsync(a => a.Action == "auth.refresh.reuse")));
    }

    [Fact]
    public async Task CsrfTokenIsBoundToItsOwnSession()
    {
        await _api.SeedUserAsync("a@ejemplo.cl", Pass, [Role.Organizador]);
        await _api.SeedUserAsync("b@ejemplo.cl", Pass, [Role.Organizador]);
        using var otherClient = _api.CreateClient(new() { BaseAddress = new Uri("https://localhost"), HandleCookies = true });
        using var loginA = await Login("a@ejemplo.cl", Pass);
        using var loginB = await Login("b@ejemplo.cl", Pass, otherClient);
        var csrfB = CookieToken(loginB, AuthEndpoints.CsrfCookie);
        using var res = await Refresh(csrfB); // sesión de A con el CSRF de B (BOLA de sesión)
        Assert.Equal(HttpStatusCode.Forbidden, res.StatusCode);
    }

    [Fact]
    public async Task LogoutRevokesSessionAndNeedsCsrf()
    {
        await _api.SeedUserAsync("out@ejemplo.cl", Pass, [Role.Arbitro]);
        using var login = await Login("out@ejemplo.cl", Pass);
        var csrf = CookieToken(login, AuthEndpoints.CsrfCookie);

        using (var bad = await _client.PostAsync(U("/api/v1/auth/logout"), null))
            Assert.Equal(HttpStatusCode.Forbidden, bad.StatusCode);
        using var req = new HttpRequestMessage(HttpMethod.Post, "/api/v1/auth/logout");
        req.Headers.Add(AuthEndpoints.CsrfHeader, csrf);
        using var ok = await _client.SendAsync(req);
        Assert.Equal(HttpStatusCode.NoContent, ok.StatusCode);
        using var after = await Refresh(csrf);
        Assert.Equal(HttpStatusCode.Unauthorized, after.StatusCode);
    }

    [Fact]
    public async Task GlobalRevocationAndDeactivationInvalidateTokensImmediately()
    {
        var u = await _api.SeedUserAsync("global@ejemplo.cl", Pass, [Role.Organizador]);
        using var login = await Login("global@ejemplo.cl", Pass);
        var token = (await Json(login)).GetProperty("accessToken").GetString()!;
        var csrf = CookieToken(login, AuthEndpoints.CsrfCookie);

        using (var scope = _api.Services.CreateScope())
            await scope.ServiceProvider.GetRequiredService<IAuthService>()
                .RevokeAllSessionsAsync(u.Id, "prueba", new RequestContext(null), CancellationToken.None);
        using (var me = await Me(token)) Assert.Equal(HttpStatusCode.Unauthorized, me.StatusCode);
        using (var rf = await Refresh(csrf)) Assert.Equal(HttpStatusCode.Unauthorized, rf.StatusCode);

        // Desactivación: un token recién emitido deja de valer al desactivar al usuario.
        using var login2 = await Login("global@ejemplo.cl", Pass);
        var token2 = (await Json(login2)).GetProperty("accessToken").GetString()!;
        await _api.WithDbAsync(async db =>
            await db.Users.Where(x => x.Id == u.Id).ExecuteUpdateAsync(s => s.SetProperty(x => x.Active, false)));
        using var me2 = await Me(token2);
        Assert.Equal(HttpStatusCode.Unauthorized, me2.StatusCode);
    }

    [Fact]
    public async Task CurrentUserActorRespectsRoleAndOwnership()
    {
        var team = Guid.NewGuid();
        await _api.SeedUserAsync("dele2@ejemplo.cl", Pass, [Role.Delegado], teamId: team);
        using var login = await Login("dele2@ejemplo.cl", Pass);
        var token = (await Json(login)).GetProperty("accessToken").GetString()!;
        using var me = await Me(token);
        Assert.Equal(HttpStatusCode.OK, me.StatusCode);

        // Actor reconstruido desde la BD como lo hará cada endpoint de negocio.
        using var scope = _api.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<CanchaPro.Infrastructure.Persistence.CanchaProDbContext>();
        var user = await db.Users.Include(x => x.Roles).SingleAsync(x => x.Email == "dele2@ejemplo.cl");
        var actor = CanchaPro.Domain.Security.Actor.From(user.Id, user.Active, user.TeamId, user.Roles.Select(r => r.Role));
        Assert.True(CanchaPro.Domain.Security.Authorization.Can(actor, CanchaPro.Domain.Security.PermissionAction.TeamEdit, new(TeamId: team)));
        Assert.False(CanchaPro.Domain.Security.Authorization.Can(actor, CanchaPro.Domain.Security.PermissionAction.TeamEdit, new(TeamId: Guid.NewGuid())));
        Assert.False(CanchaPro.Domain.Security.Authorization.Can(actor, CanchaPro.Domain.Security.PermissionAction.UsersManage));
    }

    [Fact]
    public async Task SecretsNeverAppearInLogsOrAudit()
    {
        await _api.SeedUserAsync("log@ejemplo.cl", Pass, [Role.Admin]);
        using var bad = await Login("log@ejemplo.cl", "Clave-Equivocada-77");
        using var ok = await Login("log@ejemplo.cl", Pass);
        var token = (await Json(ok)).GetProperty("accessToken").GetString()!;
        var refresh = CookieToken(ok, AuthEndpoints.RefreshCookie);
        var csrf = CookieToken(ok, AuthEndpoints.CsrfCookie);
        (await Me(token)).Dispose();

        var logs = string.Join("\n", _api.Logs);
        var audit = string.Join("\n", await _api.WithDbAsync(db => db.AuditLogs.Select(a => a.Action + a.Outcome + a.Details).ToListAsync()));
        foreach (var secret in new[] { Pass, "Clave-Equivocada-77", token, refresh, csrf, _api.JwtKey })
        {
            Assert.DoesNotContain(secret, logs, StringComparison.Ordinal);
            Assert.DoesNotContain(secret, audit, StringComparison.Ordinal);
        }
        var hash = await _api.WithDbAsync(db => db.Users.Where(u => u.Email == "log@ejemplo.cl").Select(u => u.PasswordHash).SingleAsync());
        Assert.NotEqual(Pass, hash);
    }

    [Fact]
    public void StartupRejectsShortJwtKey()
    {
        using var api = new ApiFactory().With("Jwt:SigningKey", "corta");
        var ex = Assert.ThrowsAny<Exception>(() => api.CreateClient());
        Assert.Contains("32 bytes", ex.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task AccessTokenLifetimeIsShort()
    {
        await _api.SeedUserAsync("vida@ejemplo.cl", Pass, [Role.Admin]);
        using var login = await Login("vida@ejemplo.cl", Pass);
        var jwt = new JsonWebToken((await Json(login)).GetProperty("accessToken").GetString()!);
        Assert.InRange(jwt.ValidTo - jwt.ValidFrom, TimeSpan.FromMinutes(9), TimeSpan.FromMinutes(11));
        Assert.Equal("HS256", jwt.Alg);
        Assert.Equal("canchapro-api", jwt.Issuer);
        Assert.Contains("canchapro-web", jwt.Audiences);
        Assert.False(jwt.TryGetClaim("email", out _)); // sin datos personales en el token
        _ = _api.Services.GetRequiredService<IClock>();
    }
}
