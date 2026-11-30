using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text.Json;
using CanchaPro.Api.Auth;
using CanchaPro.Domain;
using CanchaPro.Domain.Entities;
using CanchaPro.Infrastructure.Persistence;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace CanchaPro.Tests.SqlServer;

/// <summary>
/// Carreras reales contra SQL Server: inicios de sesión simultáneos, renovaciones con el mismo refresh token
/// y eliminación de un torneo mientras alguien lo elige como preferido.
/// </summary>
[Trait("Category", "SqlServer")]
public sealed class SqlServerSessionTests : IDisposable
{
    private const string Pass = "Fútbol-Seguro-2026!";
    private readonly SqlServerTestDatabase _db = new();
    private readonly Factory _api;
    private readonly HttpClient _client;

    public SqlServerSessionTests()
    {
        _api = new Factory(_db.ConnectionString);
        _client = _api.CreateClient(new() { BaseAddress = new Uri("https://localhost"), HandleCookies = false });
    }

    public void Dispose()
    {
        _client.Dispose();
        _api.Dispose();
        _db.Dispose();
    }

    private sealed class Factory(string connection) : WebApplicationFactory<Program>
    {
        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            builder.UseEnvironment("Testing");
            builder.UseSetting("ConnectionStrings:CanchaPro", connection);
            builder.UseSetting("Cors:AllowedOrigins:0", "http://localhost:8080");
            builder.UseSetting("RateLimiting:PermitsPerMinute", "10000");
            builder.UseSetting("RateLimiting:AuthPermitsPerMinute", "10000");
            builder.UseSetting("Jwt:SigningKey", Convert.ToBase64String(RandomNumberGenerator.GetBytes(32)));
            builder.UseSetting("Invitations:AcceptUrl", Api.ApiFactory.InvitationUrl);
        }
    }

    private async Task<Guid> UserAsync(string email, Role role = Role.Organizador)
    {
        using var scope = _api.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<CanchaProDbContext>();
        var user = new User { Name = "Usuario", Email = email, Active = true };
        user.PasswordHash = scope.ServiceProvider.GetRequiredService<IPasswordHasher<User>>().HashPassword(user, Pass);
        user.Roles.Add(new UserRole { Role = role });
        db.Users.Add(user);
        await db.SaveChangesAsync();
        return user.Id;
    }

    private Task<HttpResponseMessage> LoginAsync(string email, string password) =>
        _client.PostAsJsonAsync(new Uri("/api/v1/auth/login", UriKind.Relative), new { email, password });

    private static string Cookie(HttpResponseMessage res, string name) =>
        res.Headers.GetValues("Set-Cookie").First(v => v.StartsWith(name + "=", StringComparison.Ordinal)).Split(';')[0][(name.Length + 1)..];

    private static async Task<T[]> InParallel<T>(int n, Func<int, Task<T>> call)
    {
        using var start = new ManualResetEventSlim(false);
        var tasks = Enumerable.Range(0, n).Select(i => Task.Run(async () =>
        {
            start.Wait();
            return await call(i);
        })).ToArray();
        start.Set();
        return await Task.WhenAll(tasks);
    }

    private static async Task<HttpStatusCode> StatusAsync(Task<HttpResponseMessage> request)
    {
        using var res = await request;
        return res.StatusCode;
    }

    [SqlServerFact]
    public async Task IntentosFallidosSimultaneosSeCuentanTodosYBloquean()
    {
        _db.Migrate();
        var id = await UserAsync("victima@test.cl");
        // 7 intentos a la vez: todos 401 (ninguno 500) y todos cuentan: bloqueo al 5.º y 2 más acumulados.
        var codes = await InParallel(7, _ => StatusAsync(LoginAsync("victima@test.cl", "clave-incorrecta")));
        Assert.All(codes, c => Assert.Equal(HttpStatusCode.Unauthorized, c));
        Assert.Equal(2, _db.Scalar<int>($"SELECT FailedLoginCount FROM Users WHERE Id = '{id}'"));
        Assert.Equal(1, _db.Scalar<int>($"SELECT COUNT(*) FROM Users WHERE Id = '{id}' AND LockoutEnd > SYSDATETIMEOFFSET()"));
        Assert.Equal(7, _db.Scalar<int>($"SELECT COUNT(*) FROM AuditLogs WHERE Action = N'auth.login' AND UserId = '{id}' AND Outcome = N'denied'"));

        // Bloqueada: la contraseña correcta también recibe la misma respuesta genérica.
        using var locked = await LoginAsync("victima@test.cl", Pass);
        Assert.Equal(HttpStatusCode.Unauthorized, locked.StatusCode);
    }

    [SqlServerFact]
    public async Task IniciosCorrectosSimultaneosNoFallan()
    {
        _db.Migrate();
        var id = await UserAsync("varias@test.cl");
        using (var bad = await LoginAsync("varias@test.cl", "clave-incorrecta")) Assert.Equal(HttpStatusCode.Unauthorized, bad.StatusCode);
        var codes = await InParallel(6, _ => StatusAsync(LoginAsync("varias@test.cl", Pass)));
        Assert.All(codes, c => Assert.Equal(HttpStatusCode.OK, c));
        Assert.Equal(0, _db.Scalar<int>($"SELECT FailedLoginCount FROM Users WHERE Id = '{id}'"));
        Assert.Equal(6, _db.Scalar<int>($"SELECT COUNT(DISTINCT FamilyId) FROM RefreshTokens WHERE UserId = '{id}'"));
    }

    [SqlServerFact]
    public async Task RenovacionesSimultaneasConElMismoTokenRevocanLaFamilia()
    {
        _db.Migrate();
        for (var round = 0; round < 5; round++)
        {
            var email = $"sesion{round}@test.cl";
            var userId = await UserAsync(email);
            using var login = await LoginAsync(email, Pass);
            Assert.Equal(HttpStatusCode.OK, login.StatusCode);
            var refresh = Cookie(login, AuthEndpoints.RefreshCookie);
            var csrf = Cookie(login, AuthEndpoints.CsrfCookie);

            var codes = await InParallel(6, async _ =>
            {
                using var req = new HttpRequestMessage(HttpMethod.Post, "/api/v1/auth/refresh");
                req.Headers.Add("Cookie", $"{AuthEndpoints.RefreshCookie}={refresh}");
                req.Headers.Add(AuthEndpoints.CsrfHeader, csrf);
                using var res = await _client.SendAsync(req);
                return res.StatusCode;
            });

            // Solo una consume el token; las demás son reutilización y revocan toda la sesión.
            Assert.Equal(1, codes.Count(c => c == HttpStatusCode.OK));
            Assert.All(codes.Where(c => c != HttpStatusCode.OK), c => Assert.Equal(HttpStatusCode.Unauthorized, c));
            Assert.Equal(2, _db.Scalar<int>($"SELECT COUNT(*) FROM RefreshTokens WHERE UserId = '{userId}'"));
            Assert.Equal(0, _db.Scalar<int>($"SELECT COUNT(*) FROM RefreshTokens WHERE UserId = '{userId}' AND RevokedAt IS NULL"));
            Assert.True(_db.Scalar<int>($"SELECT COUNT(*) FROM AuditLogs WHERE Action = N'auth.refresh.reuse' AND UserId = '{userId}'") >= 1);
        }
    }

    [SqlServerFact]
    public async Task AceptacionesSimultaneasDeLaMismaInvitacionSoloUnaTieneExito()
    {
        _db.Migrate();
        await UserAsync("admin@test.cl", Role.Admin);
        using var adminLogin = await LoginAsync("admin@test.cl", Pass);
        var admin = JsonDocument.Parse(await adminLogin.Content.ReadAsStringAsync()).RootElement.GetProperty("accessToken").GetString()!;

        for (var round = 0; round < 5; round++)
        {
            var email = $"invitado{round}@test.cl";
            var userId = await UserAsync(email, Role.Arbitro);
            _db.Scalar<int>($"UPDATE Users SET PasswordHash = NULL WHERE Id = '{userId}'; SELECT @@ROWCOUNT");
            using var issue = new HttpRequestMessage(HttpMethod.Post, $"/api/v1/users/{userId}/invitation");
            issue.Headers.Authorization = new AuthenticationHeaderValue("Bearer", admin);
            using var issued = await _client.SendAsync(issue);
            Assert.Equal(HttpStatusCode.OK, issued.StatusCode);
            var link = JsonDocument.Parse(await issued.Content.ReadAsStringAsync()).RootElement.GetProperty("link").GetString()!;
            var token = link[(link.IndexOf("#token=", StringComparison.Ordinal) + 7)..];

            var codes = await InParallel(6, i => StatusAsync(_client.PostAsJsonAsync(new Uri("/api/v1/auth/invitations/accept", UriKind.Relative),
                new { token, password = $"Clave-Segura-{round}-{i}-Cancha" })));

            Assert.True(codes.Count(c => c == HttpStatusCode.NoContent) == 1, string.Join(",", codes));
            Assert.All(codes.Where(c => c != HttpStatusCode.NoContent), c => Assert.Equal(HttpStatusCode.BadRequest, c));
            Assert.Equal(1, _db.Scalar<int>($"SELECT COUNT(*) FROM UserInvitations WHERE UserId = '{userId}' AND UsedAt IS NOT NULL"));
            // Quedó exactamente una de las 6 contraseñas (se comprueba con el hash, sin intentos fallidos que bloqueen
            // la cuenta) y con ella se inicia sesión normalmente.
            string winner;
            using (var scope = _api.Services.CreateScope())
            {
                var db = scope.ServiceProvider.GetRequiredService<CanchaProDbContext>();
                var hasher = scope.ServiceProvider.GetRequiredService<IPasswordHasher<User>>();
                var user = await db.Users.AsNoTracking().SingleAsync(u => u.Id == userId);
                winner = Assert.Single(Enumerable.Range(0, 6).Select(i => $"Clave-Segura-{round}-{i}-Cancha"),
                    p => hasher.VerifyHashedPassword(user, user.PasswordHash!, p) != PasswordVerificationResult.Failed);
            }
            using var login = await LoginAsync(email, winner);
            Assert.Equal(HttpStatusCode.OK, login.StatusCode);
        }
    }

    [SqlServerFact]
    public async Task EliminarTorneoMientrasSeEligeComoPreferidoNuncaFalla()
    {
        _db.Migrate();
        await UserAsync("org@test.cl");
        using var orgLogin = await LoginAsync("org@test.cl", Pass);
        var org = JsonDocument.Parse(await orgLogin.Content.ReadAsStringAsync()).RootElement.GetProperty("accessToken").GetString()!;
        await UserAsync("fan@test.cl", Role.Publico);
        using var fanLogin = await LoginAsync("fan@test.cl", Pass);
        var fan = JsonDocument.Parse(await fanLogin.Content.ReadAsStringAsync()).RootElement.GetProperty("accessToken").GetString()!;

        for (var round = 0; round < 8; round++)
        {
            Guid tournament;
            using (var scope = _api.Services.CreateScope())
            {
                var db = scope.ServiceProvider.GetRequiredService<CanchaProDbContext>();
                var season = new Season { Name = $"T{round}", StartDate = new(2027, 1, 1), EndDate = new(2027, 12, 31) };
                var t = new Tournament { Name = "Copa", Season = season, Format = TournamentFormat.Liga, Status = TournamentStatus.Inscripciones, StartDate = season.StartDate, EndDate = season.EndDate };
                db.Add(t);
                await db.SaveChangesAsync();
                tournament = t.Id;
                // Otro usuario ya lo tenía como preferido.
                await db.Users.Where(u => u.Email == "org@test.cl").ExecuteUpdateAsync(s => s.SetProperty(u => u.DefaultTournamentId, tournament));
            }

            Task<HttpStatusCode> Send(HttpMethod method, string url, string token, object? body = null)
            {
                var req = new HttpRequestMessage(method, url);
                req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
                if (body is not null) req.Content = JsonContent.Create(body);
                return StatusAsync(_client.SendAsync(req));
            }
            var codes = await InParallel(2, i => i == 0
                ? Send(HttpMethod.Delete, $"/api/v1/tournaments/{tournament}", org)
                : Send(HttpMethod.Put, "/api/v1/me/profile", fan, new { name = "Fan", preferences = new { defaultTournamentId = tournament } }));

            Assert.Equal(HttpStatusCode.NoContent, codes[0]);
            Assert.True(codes[1] is HttpStatusCode.OK or HttpStatusCode.BadRequest, codes[1].ToString());
            Assert.Equal(0, _db.Scalar<int>($"SELECT COUNT(*) FROM Tournaments WHERE Id = '{tournament}'"));
            Assert.Equal(0, _db.Scalar<int>($"SELECT COUNT(*) FROM Users WHERE DefaultTournamentId = '{tournament}'"));
        }
    }
}
