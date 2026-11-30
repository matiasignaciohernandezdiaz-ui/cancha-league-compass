using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text.Json;
using CanchaPro.Domain;
using CanchaPro.Domain.Entities;
using CanchaPro.Infrastructure.Persistence;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;

namespace CanchaPro.Tests.SqlServer;

/// <summary>Usuarios contra SQL Server real: la regla de ≥1 administrador activo resiste cambios simultáneos.</summary>
[Trait("Category", "SqlServer")]
public sealed class SqlServerUsersTests : IDisposable
{
    private const string Pass = "Fútbol-Seguro-2026!";
    private static readonly string[] Referee = ["arbitro"];
    private readonly SqlServerTestDatabase _db = new();
    private readonly Factory _api;
    private readonly HttpClient _client;

    public SqlServerUsersTests()
    {
        _api = new Factory(_db.ConnectionString);
        _client = _api.CreateClient(new() { BaseAddress = new Uri("https://localhost") });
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
        }
    }

    private async Task<(Guid Id, string Token)> AdminAsync(string email)
    {
        Guid id;
        using (var scope = _api.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<CanchaProDbContext>();
            var user = new User { Name = "Admin", Email = email, Active = true };
            user.PasswordHash = scope.ServiceProvider.GetRequiredService<IPasswordHasher<User>>().HashPassword(user, Pass);
            user.Roles.Add(new UserRole { Role = Role.Admin });
            db.Users.Add(user);
            await db.SaveChangesAsync();
            id = user.Id;
        }
        using var login = await _client.PostAsJsonAsync(new Uri("/api/v1/auth/login", UriKind.Relative), new { email, password = Pass });
        return (id, JsonDocument.Parse(await login.Content.ReadAsStringAsync()).RootElement.GetProperty("accessToken").GetString()!);
    }

    private async Task<HttpStatusCode> SendAsync(HttpMethod method, string path, string token, object body)
    {
        using var req = new HttpRequestMessage(method, path) { Content = JsonContent.Create(body) };
        req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        using var res = await _client.SendAsync(req);
        return res.StatusCode;
    }

    private static async Task<HttpStatusCode[]> InParallel(params Func<Task<HttpStatusCode>>[] calls)
    {
        using var start = new ManualResetEventSlim(false);
        var tasks = calls.Select(call => Task.Run(async () =>
        {
            start.Wait();
            return await call();
        })).ToArray();
        start.Set();
        return await Task.WhenAll(tasks);
    }

    [SqlServerFact]
    public async Task DosAdministradoresQueSeDesactivanMutuamenteDejanUnoActivo()
    {
        _db.Migrate();
        for (var round = 0; round < 5; round++)
        {
            var a = await AdminAsync($"a{round}@test.cl");
            var b = await AdminAsync($"b{round}@test.cl");
            // Solo quedan estos dos administradores activos.
            using (var scope = _api.Services.CreateScope())
            {
                var db = scope.ServiceProvider.GetRequiredService<CanchaProDbContext>();
                foreach (var u in db.Users.Where(u => u.Id != a.Id && u.Id != b.Id)) u.Active = false;
                await db.SaveChangesAsync();
            }
            var codes = await InParallel(
                () => SendAsync(HttpMethod.Patch, $"/api/v1/users/{b.Id}/active", a.Token, new { active = false }),
                () => SendAsync(HttpMethod.Patch, $"/api/v1/users/{a.Id}/active", b.Token, new { active = false }));
            Assert.Equal(1, codes.Count(c => c == HttpStatusCode.OK));
            Assert.All(codes.Where(c => c != HttpStatusCode.OK), c => Assert.True(c is HttpStatusCode.UnprocessableEntity or HttpStatusCode.Conflict or HttpStatusCode.Unauthorized, c.ToString()));
            Assert.Equal(1, _db.Scalar<int>("SELECT COUNT(*) FROM Users u WHERE u.Active = 1 AND EXISTS (SELECT 1 FROM UserRoles r WHERE r.UserId = u.Id AND r.Role = 'admin')"));
        }
    }

    [SqlServerFact]
    public async Task AltasSimultaneasConElMismoCorreoSoloUnaEntra()
    {
        _db.Migrate();
        var admin = await AdminAsync("root@test.cl");
        var emails = new[] { "pia@test.cl", "PIA@test.cl", " pia@TEST.cl", "Pia@Test.CL", "pia@test.cl ", "PIA@TEST.CL" };
        var i = -1;
        var calls = emails.Select(_ => (Func<Task<HttpStatusCode>>)(() => SendAsync(HttpMethod.Post, "/api/v1/users", admin.Token,
            new { name = "Pía", email = emails[Interlocked.Increment(ref i)], active = true, roles = Referee }))).ToArray();
        var codes = await InParallel(calls);
        Assert.Equal(1, codes.Count(c => c == HttpStatusCode.Created));
        Assert.All(codes.Where(c => c != HttpStatusCode.Created), c => Assert.Equal(HttpStatusCode.BadRequest, c));
        Assert.Equal(1, _db.Scalar<int>("SELECT COUNT(*) FROM Users WHERE Email = 'pia@test.cl'"));
    }
}
