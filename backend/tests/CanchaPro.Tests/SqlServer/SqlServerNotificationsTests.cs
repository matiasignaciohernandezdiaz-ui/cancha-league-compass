using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text.Json;
using CanchaPro.Application;
using CanchaPro.Domain;
using CanchaPro.Domain.Entities;
using CanchaPro.Infrastructure.Persistence;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;

namespace CanchaPro.Tests.SqlServer;

/// <summary>Notificaciones contra SQL Server real: consultas de visibilidad y lecturas simultáneas idempotentes.</summary>
[Trait("Category", "SqlServer")]
public sealed class SqlServerNotificationsTests : IDisposable
{
    private const string Pass = "Fútbol-Seguro-2026!";
    private readonly SqlServerTestDatabase _db = new();
    private readonly Factory _api;
    private readonly HttpClient _client;

    public SqlServerNotificationsTests()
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

    private async Task<string> LoginAsync(string email)
    {
        using var login = await _client.PostAsJsonAsync(new Uri("/api/v1/auth/login", UriKind.Relative), new { email, password = Pass });
        return JsonDocument.Parse(await login.Content.ReadAsStringAsync()).RootElement.GetProperty("accessToken").GetString()!;
    }

    private async Task<JsonElement> ListAsync(string token)
    {
        using var req = new HttpRequestMessage(HttpMethod.Get, "/api/v1/me/notifications");
        req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        using var res = await _client.SendAsync(req);
        Assert.Equal(HttpStatusCode.OK, res.StatusCode);
        return JsonDocument.Parse(await res.Content.ReadAsStringAsync()).RootElement.Clone();
    }

    [SqlServerFact]
    public async Task DelegadoVeSoloLoSuyoYLecturasSimultaneasNoDuplican()
    {
        _db.Migrate();
        Guid fineMine, fineOther, upcoming;
        using (var scope = _api.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<CanchaProDbContext>();
            var today = scope.ServiceProvider.GetRequiredService<IClock>().Today;
            var (a, b, c) = (new Team { Name = "A", Short = "AAA", Color = "#fff" }, new Team { Name = "B", Short = "BBB", Color = "#fff" }, new Team { Name = "C", Short = "CCC", Color = "#fff" });
            var player = new Player { FirstName = "J", LastName = "P", Team = a, Number = 9 };
            var season = new Season { Name = "T", StartDate = today.AddYears(-1), EndDate = today.AddYears(1) };
            var league = new Tournament { Name = "L", Season = season, Format = TournamentFormat.Liga, Status = TournamentStatus.EnCurso, StartDate = season.StartDate, EndDate = season.EndDate };
            db.AddRange(a, b, c, player, league);
            var user = new User { Name = "Delegado", Email = "del@test.cl", Active = true, Team = a };
            user.PasswordHash = scope.ServiceProvider.GetRequiredService<IPasswordHasher<User>>().HashPassword(user, Pass);
            user.Roles.Add(new UserRole { Role = Role.Delegado });
            db.Users.Add(user);
            var m1 = new Match { Tournament = league, Stage = MatchStage.Liga, Round = 1, Home = a, Away = b, Date = today.AddDays(1), Time = new(10, 0) };
            var m2 = new Match { Tournament = league, Stage = MatchStage.Liga, Round = 1, Home = b, Away = c, Date = today.AddDays(1), Time = new(12, 0) };
            var mine = new Fine { Player = player, Amount = 100, Reason = "x", Date = today };
            var other = new Fine { Team = b, Amount = 200, Reason = "x", Date = today };
            db.AddRange(m1, m2, mine, other);
            await db.SaveChangesAsync();
            (fineMine, fineOther, upcoming) = (mine.Id, other.Id, m1.Id);
        }
        var token = await LoginAsync("del@test.cl");
        var ids = (await ListAsync(token)).EnumerateArray().Select(n => n.GetProperty("id").GetString()!).Order(StringComparer.Ordinal).ToArray();
        Assert.Equal(new[] { $"multa:{fineMine}", $"proximo:{upcoming}" }, ids);
        Assert.DoesNotContain($"multa:{fineOther}", ids);

        using var start = new ManualResetEventSlim(false);
        var tasks = Enumerable.Range(0, 6).Select(_ => Task.Run(async () =>
        {
            start.Wait();
            using var req = new HttpRequestMessage(HttpMethod.Post, "/api/v1/me/notifications/read") { Content = JsonContent.Create(new { ids }) };
            req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
            using var res = await _client.SendAsync(req);
            return res.StatusCode;
        })).ToArray();
        start.Set();
        Assert.All(await Task.WhenAll(tasks), c => Assert.Equal(HttpStatusCode.NoContent, c));
        Assert.Equal(2, _db.Scalar<int>("SELECT COUNT(*) FROM NotificationReads"));
        Assert.All((await ListAsync(token)).EnumerateArray(), n => Assert.True(n.GetProperty("read").GetBoolean()));
    }
}
