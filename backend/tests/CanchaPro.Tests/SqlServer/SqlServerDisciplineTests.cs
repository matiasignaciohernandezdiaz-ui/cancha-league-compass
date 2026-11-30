using System.Diagnostics;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text.Json;
using CanchaPro.Application.Discipline;
using CanchaPro.Application.Tournaments;
using CanchaPro.Domain;
using CanchaPro.Domain.Entities;
using CanchaPro.Infrastructure.Persistence;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.DependencyInjection;

namespace CanchaPro.Tests.SqlServer;

/// <summary>Disciplina contra SQL Server real: concurrencia de multas, restricciones de la base y volumen.</summary>
[Trait("Category", "SqlServer")]
public sealed class SqlServerDisciplineTests : IDisposable
{
    private const string Pass = "Fútbol-Seguro-2026!";
    private readonly SqlServerTestDatabase _db = new();
    private readonly Factory _api;
    private readonly HttpClient _client;

    public SqlServerDisciplineTests()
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

    private async Task<string> OrganizerTokenAsync()
    {
        using (var scope = _api.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<CanchaProDbContext>();
            var user = new User { Name = "Org", Email = "org@test.cl", Active = true };
            user.PasswordHash = scope.ServiceProvider.GetRequiredService<IPasswordHasher<User>>().HashPassword(user, Pass);
            user.Roles.Add(new UserRole { Role = Role.Organizador });
            db.Users.Add(user);
            await db.SaveChangesAsync();
        }
        using var login = await _client.PostAsJsonAsync(new Uri("/api/v1/auth/login", UriKind.Relative), new { email = "org@test.cl", password = Pass });
        return JsonDocument.Parse(await login.Content.ReadAsStringAsync()).RootElement.GetProperty("accessToken").GetString()!;
    }

    private async Task<T> WithDbAsync<T>(Func<CanchaProDbContext, Task<T>> work)
    {
        using var scope = _api.Services.CreateScope();
        return await work(scope.ServiceProvider.GetRequiredService<CanchaProDbContext>());
    }

    [SqlServerFact]
    public async Task CambiosDeEstadoSimultaneosConMismaVersionSoloUnoGana()
    {
        _db.Migrate();
        var token = await OrganizerTokenAsync();
        var (id, version) = await WithDbAsync(async db =>
        {
            var team = new Team { Name = "Club", Short = "CLB", Color = "#fff" };
            var fine = new Fine { Team = team, Amount = 5000, Reason = "Atraso", Date = new(2026, 10, 1) };
            db.Fines.Add(fine);
            await db.SaveChangesAsync();
            return (fine.Id, Convert.ToBase64String(fine.Version));
        });

        using var start = new ManualResetEventSlim(false);
        var tasks = Enumerable.Range(0, 6).Select(_ => Task.Run(async () =>
        {
            start.Wait();
            using var req = new HttpRequestMessage(HttpMethod.Patch, $"/api/v1/fines/{id}/status") { Content = JsonContent.Create(new { status = "pagada" }) };
            req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
            req.Headers.TryAddWithoutValidation("If-Match", $"\"{version}\"");
            using var res = await _client.SendAsync(req);
            return res.StatusCode;
        })).ToArray();
        start.Set();
        var codes = await Task.WhenAll(tasks);

        Assert.Equal(1, codes.Count(c => c == HttpStatusCode.OK));
        Assert.All(codes.Where(c => c != HttpStatusCode.OK), c => Assert.Equal(HttpStatusCode.Conflict, c));
        Assert.Equal("pagada", _db.Scalar<string>($"SELECT Status FROM Fines WHERE Id = '{id}'"));
        Assert.Equal(1, _db.Scalar<int>("SELECT COUNT(*) FROM AuditLogs WHERE Action = 'fine.status'"));
    }

    [SqlServerFact]
    public async Task LaBaseRechazaMultasYSancionesInvalidasAunqueSeSalteLaAplicacion()
    {
        _db.Migrate();
        var (team, player, tournament) = await WithDbAsync(async db =>
        {
            var t = new Team { Name = "Club", Short = "CLB", Color = "#fff" };
            var p = new Player { FirstName = "J", LastName = "P", Team = t, Number = 9 };
            var season = new Season { Name = "T", StartDate = new(2026, 1, 1), EndDate = new(2026, 12, 31) };
            var league = new Tournament { Name = "L", Season = season, Format = TournamentFormat.Liga, Status = TournamentStatus.EnCurso, StartDate = season.StartDate, EndDate = season.EndDate };
            db.AddRange(p, league);
            await db.SaveChangesAsync();
            return (t.Id, p.Id, league.Id);
        });
        foreach (var bad in new[]
        {
            $"INSERT INTO Fines (Id, PlayerId, TeamId, Amount, Reason, Date, Status) VALUES (NEWID(), '{player}', '{team}', 100, N'x', '2026-10-01', N'pendiente')",
            "INSERT INTO Fines (Id, PlayerId, TeamId, Amount, Reason, Date, Status) VALUES (NEWID(), NULL, NULL, 100, N'x', '2026-10-01', N'pendiente')",
            $"INSERT INTO Fines (Id, TeamId, Amount, Reason, Date, Status) VALUES (NEWID(), '{team}', 0, N'x', '2026-10-01', N'pendiente')",
            $"INSERT INTO Fines (Id, TeamId, Amount, Reason, Date, Status) VALUES (NEWID(), '{team}', 10000001, N'x', '2026-10-01', N'pendiente')",
            $"INSERT INTO Fines (Id, TeamId, Amount, Reason, Date, Status) VALUES (NEWID(), '{Guid.NewGuid()}', 100, N'x', '2026-10-01', N'pendiente')",
            $"INSERT INTO Sanctions (Id, PlayerId, TeamId, TournamentId, Matches, Reason, Date) VALUES (NEWID(), '{player}', '{team}', '{tournament}', 0, N'x', '2026-10-01')",
            $"INSERT INTO Sanctions (Id, PlayerId, TeamId, TournamentId, Matches, Reason, Date) VALUES (NEWID(), '{player}', '{team}', '{tournament}', 21, N'x', '2026-10-01')",
        })
            Assert.Throws<SqlException>(() => Execute(bad));
        Execute($"INSERT INTO Fines (Id, TeamId, Amount, Reason, Date, Status) VALUES (NEWID(), '{team}', 10000000, N'x', '2026-10-01', N'pendiente')");
        Assert.Equal(1, _db.Scalar<int>("SELECT COUNT(*) FROM Fines"));
        Assert.Equal(0, _db.Scalar<int>("SELECT COUNT(*) FROM Sanctions"));
    }

    private void Execute(string sql)
    {
        using var c = new SqlConnection(_db.ConnectionString);
        c.Open();
        using var cmd = new SqlCommand(sql, c);
        cmd.ExecuteNonQuery();
    }

    [SqlServerFact]
    public async Task AutomaticasConVolumenIgualesALasReglasYTiempoAcotado()
    {
        _db.Migrate();
        List<DisciplineMatch> finished = [];
        List<DisciplineEvent> cards = [];
        await WithDbAsync(async db =>
        {
            var season = new Season { Name = "Volumen", StartDate = new(2026, 1, 1), EndDate = new(2027, 12, 31) };
            var league = new Tournament { Name = "Liga grande", Season = season, Format = TournamentFormat.Liga, Status = TournamentStatus.EnCurso, StartDate = season.StartDate, EndDate = season.EndDate };
            var teams = Enumerable.Range(0, 20).Select(i => new Team { Name = $"Club {i:00}", Short = "CLB", Color = "#fff" }).ToList();
            db.AddRange(season, league);
            db.Teams.AddRange(teams);
            for (var i = 0; i < teams.Count; i++) league.Teams.Add(new TournamentTeam { TeamId = teams[i].Id, EnrollOrder = i });
            var rosters = teams.ToDictionary(t => t.Id, t => Enumerable.Range(1, 3).Select(n => new Player { FirstName = "J", LastName = $"P{n}", TeamId = t.Id, Number = n }).ToList());
            db.Players.AddRange(rosters.Values.SelectMany(p => p));
            await db.SaveChangesAsync();

            var k = 0;
            foreach (var (home, away) in Fixtures.RoundRobin(teams.Select(t => t.Id).ToList()).SelectMany(r => r))
            {
                var m = new Match { TournamentId = league.Id, Stage = MatchStage.Liga, Round = 1, HomeId = home, AwayId = away, Date = new DateOnly(2026, 2, 1).AddDays(k), Time = new(16, 0), Status = k % 10 == 9 ? MatchStatus.Programado : MatchStatus.Finalizado };
                db.Matches.Add(m);
                foreach (var (team, side) in new[] { (home, 0), (away, 1) })
                {
                    var events = new List<MatchEvent>
                    {
                        new() { Match = m, Type = MatchEventType.Amarilla, Minute = 10 + side, TeamId = team, PlayerId = rosters[team][0].Id, CreatedAt = DateTimeOffset.UtcNow },
                    };
                    if ((k + side) % 7 == 0) events.Add(new() { Match = m, Type = MatchEventType.Roja, Minute = 80, TeamId = team, PlayerId = rosters[team][1].Id, CreatedAt = DateTimeOffset.UtcNow });
                    db.MatchEvents.AddRange(events);
                    if (m.Status == MatchStatus.Finalizado)
                        cards.AddRange(events.Select(e => new DisciplineEvent(e.Id, m.Id, e.Type, e.Minute, e.CreatedAt, e.TeamId, e.PlayerId)));
                }
                if (m.Status == MatchStatus.Finalizado) finished.Add(new DisciplineMatch(m.Id, league.Id, home, away, m.Date, m.Time));
                k++;
            }
            return await db.SaveChangesAsync();
        });

        var expected = DisciplineRules.Automatic(finished, cards)
            .Select(s => (s.Id, DisciplineRules.Progress(s, finished).Served, s.Reason)).OrderBy(x => x.Id, StringComparer.Ordinal).ToList();
        Assert.True(expected.Count > 50);

        var clock = Stopwatch.StartNew();
        using var res = await _client.GetAsync(new Uri("/api/v1/sanctions?pageSize=100", UriKind.Relative));
        clock.Stop();
        Assert.Equal(HttpStatusCode.OK, res.StatusCode);
        Assert.True(clock.Elapsed < TimeSpan.FromSeconds(10), $"Demasiado lento: {clock.Elapsed}");
        var page = JsonDocument.Parse(await res.Content.ReadAsStringAsync()).RootElement;
        Assert.Equal(expected.Count, page.GetProperty("total").GetInt32());

        var all = new List<(string, int, string)>();
        for (var p = 1; (p - 1) * 100 < expected.Count; p++)
        {
            using var r = await _client.GetAsync(new Uri($"/api/v1/sanctions?pageSize=100&page={p}", UriKind.Relative));
            all.AddRange(JsonDocument.Parse(await r.Content.ReadAsStringAsync()).RootElement.GetProperty("items").EnumerateArray()
                .Select(s => (s.GetProperty("id").GetString()!, s.GetProperty("served").GetInt32(), s.GetProperty("reason").GetString()!)));
        }
        Assert.Equal(expected, all.OrderBy(x => x.Item1, StringComparer.Ordinal).ToList());
    }
}
