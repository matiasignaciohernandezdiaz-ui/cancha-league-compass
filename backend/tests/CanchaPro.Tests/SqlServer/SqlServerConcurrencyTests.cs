using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text.Json;
using CanchaPro.Application;
using CanchaPro.Application.Common;
using CanchaPro.Application.Matches;
using CanchaPro.Domain;
using CanchaPro.Domain.Security;
using CanchaPro.Domain.Entities;
using CanchaPro.Infrastructure.Persistence;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace CanchaPro.Tests.SqlServer;

/// <summary>Solicitudes realmente simultáneas contra SQL Server (transacciones en paralelo).</summary>
[Trait("Category", "SqlServer")]
public sealed class SqlServerConcurrencyTests : IDisposable
{
    private const string Pass = "Fútbol-Seguro-2026!";
    private static readonly int[] OperationCodes = [200, 201, 409, 422];
    private static readonly int[] RejectedCodes = [409, 422];
    private static readonly int[] DuplicateCodes = [400, 409];
    private readonly SqlServerTestDatabase _db = new();
    private readonly Factory _api;
    private readonly HttpClient _client;

    public SqlServerConcurrencyTests()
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
        _db.Migrate();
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

    private async Task<HttpResponseMessage> SendAsync(HttpMethod method, string path, string token, object? body = null)
    {
        using var req = new HttpRequestMessage(method, path);
        req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        if (body is not null) req.Content = JsonContent.Create(body);
        return await _client.SendAsync(req);
    }

    private static async Task<Guid> IdAsync(HttpResponseMessage r) =>
        JsonDocument.Parse(await r.Content.ReadAsStringAsync()).RootElement.GetProperty("id").GetGuid();

    private static async Task<HttpResponseMessage[]> InParallel(int n, Func<Task<HttpResponseMessage>> call)
    {
        using var start = new ManualResetEventSlim(false);
        var tasks = Enumerable.Range(0, n).Select(_ => Task.Run(async () =>
        {
            start.Wait();
            return await call();
        })).ToArray();
        start.Set();
        return await Task.WhenAll(tasks);
    }

    [SqlServerFact]
    public async Task AltasSimultaneasConNombreEquivalenteSoloUnaEntra()
    {
        var token = await OrganizerTokenAsync();
        var names = new[] { "Halcón", "halcon", "HALCON", "Halcon", "halcón", "HALCÓN" };
        var i = -1;
        var results = await InParallel(names.Length, () =>
            SendAsync(HttpMethod.Post, "/api/v1/teams", token,
                new { name = names[Interlocked.Increment(ref i)], coach = "", description = "", color = "#fff", status = "activo" }));
        Assert.Equal(1, results.Count(r => r.StatusCode == HttpStatusCode.Created));
        Assert.All(results.Where(r => r.StatusCode != HttpStatusCode.Created), r => Assert.Equal(HttpStatusCode.BadRequest, r.StatusCode));
        Assert.Equal(1, _db.Scalar<int>("SELECT COUNT(*) FROM Teams"));
        foreach (var r in results) r.Dispose();
    }

    [SqlServerFact]
    public async Task CalendarioSimultaneoSeGeneraUnaSolaVez()
    {
        var token = await OrganizerTokenAsync();
        using var s = await SendAsync(HttpMethod.Post, "/api/v1/seasons", token, new { name = "T", startDate = "2027-01-01", endDate = "2027-12-31", status = "planificada" });
        using var t = await SendAsync(HttpMethod.Post, "/api/v1/tournaments", token,
            new { name = "Copa", description = "", seasonId = await IdAsync(s), format = "liga", startDate = "2027-02-01", endDate = "2027-12-01" });
        var id = await IdAsync(t);
        for (var n = 0; n < 4; n++)
        {
            using var team = await SendAsync(HttpMethod.Post, "/api/v1/teams", token, new { name = $"Equipo {n}", coach = "", description = "", color = "#fff", status = "activo" });
            using var e = await SendAsync(HttpMethod.Post, $"/api/v1/tournaments/{id}/teams", token, new { teamId = await IdAsync(team) });
            Assert.Equal(HttpStatusCode.OK, e.StatusCode);
        }
        using (var st = await SendAsync(HttpMethod.Patch, $"/api/v1/tournaments/{id}/status", token, new { status = "en-curso" })) Assert.Equal(HttpStatusCode.OK, st.StatusCode);

        var results = await InParallel(6, () => SendAsync(HttpMethod.Post, $"/api/v1/tournaments/{id}/schedule", token));
        Assert.Equal(1, results.Count(r => r.StatusCode == HttpStatusCode.OK));
        Assert.All(results.Where(r => r.StatusCode != HttpStatusCode.OK), r => Assert.Equal(HttpStatusCode.Conflict, r.StatusCode));
        Assert.Equal(6, _db.Scalar<int>($"SELECT COUNT(*) FROM Matches WHERE TournamentId = '{id}'"));
        foreach (var r in results) r.Dispose();
    }

    [SqlServerFact]
    public async Task InscripcionesSimultaneasNoRepitenOrden()
    {
        var token = await OrganizerTokenAsync();
        using var s = await SendAsync(HttpMethod.Post, "/api/v1/seasons", token, new { name = "T", startDate = "2027-01-01", endDate = "2027-12-31", status = "planificada" });
        using var t = await SendAsync(HttpMethod.Post, "/api/v1/tournaments", token,
            new { name = "Copa", description = "", seasonId = await IdAsync(s), format = "liga", startDate = "2027-02-01", endDate = "2027-12-01" });
        var id = await IdAsync(t);
        var teams = new List<Guid>();
        for (var n = 0; n < 6; n++)
        {
            using var team = await SendAsync(HttpMethod.Post, "/api/v1/teams", token, new { name = $"Club {n}", coach = "", description = "", color = "#fff", status = "activo" });
            teams.Add(await IdAsync(team));
        }
        var i = -1;
        var results = await InParallel(teams.Count, () =>
            SendAsync(HttpMethod.Post, $"/api/v1/tournaments/{id}/teams", token, new { teamId = teams[Interlocked.Increment(ref i)] }));
        var ok = results.Count(r => r.StatusCode == HttpStatusCode.OK);
        Assert.True(ok >= 1);
        Assert.All(results.Where(r => r.StatusCode != HttpStatusCode.OK), r => Assert.Equal(HttpStatusCode.Conflict, r.StatusCode));
        Assert.Equal(ok, _db.Scalar<int>($"SELECT COUNT(*) FROM TournamentTeams WHERE TournamentId = '{id}'"));
        Assert.Equal(ok, _db.Scalar<int>($"SELECT COUNT(DISTINCT EnrollOrder) FROM TournamentTeams WHERE TournamentId = '{id}'"));
        foreach (var r in results) r.Dispose();
    }

    private async Task<(Guid Tournament, Guid[] Teams, Dictionary<Guid, Guid[]> Rosters)> CompetitionAsync(TournamentFormat format, int teams)
    {
        using var scope = _api.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<CanchaProDbContext>();
        var season = new Season { Name = "S" + Guid.NewGuid().ToString("N")[..6], StartDate = new(2026, 1, 1), EndDate = new(2027, 12, 31) };
        var t = new Tournament { Name = "Copa", Season = season, Format = format, StartDate = new(2026, 11, 1), EndDate = new(2027, 12, 31), Status = TournamentStatus.EnCurso };
        var list = Enumerable.Range(0, teams).Select(i => new Team { Name = $"Club {i} {Guid.NewGuid():N}"[..20], Short = "CLB", Color = "#fff" }).ToList();
        db.AddRange(season, t);
        db.Teams.AddRange(list);
        for (var i = 0; i < list.Count; i++) t.Teams.Add(new TournamentTeam { TeamId = list[i].Id, EnrollOrder = i });
        var rosters = list.ToDictionary(x => x.Id, x => Enumerable.Range(1, 7).Select(n => new Player { FirstName = "J", LastName = $"{n}", TeamId = x.Id, Number = n }).ToList());
        db.Players.AddRange(rosters.Values.SelectMany(p => p));
        await db.SaveChangesAsync();
        return (t.Id, list.Select(x => x.Id).ToArray(), rosters.ToDictionary(kv => kv.Key, kv => kv.Value.Select(p => p.Id).ToArray()));
    }

    [SqlServerFact]
    public async Task EventosSimultaneosConLaFinalizacionQuedanCoherentes()
    {
        var token = await OrganizerTokenAsync();
        var (tournament, teams, rosters) = await CompetitionAsync(TournamentFormat.Liga, 2);
        Guid matchId;
        using (var scope = _api.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<CanchaProDbContext>();
            var m = new Match { TournamentId = tournament, Stage = MatchStage.Liga, Round = 1, HomeId = teams[0], AwayId = teams[1], Date = new(2026, 11, 1), Time = new(18, 0), Status = MatchStatus.EnVivo };
            foreach (var (team, side) in new[] { (teams[0], MatchSide.Home), (teams[1], MatchSide.Away) })
                foreach (var p in rosters[team]) m.Squads.Add(new MatchSquadEntry { PlayerId = p, Side = side });
            db.Matches.Add(m);
            await db.SaveChangesAsync();
            matchId = m.Id;
        }
        var i = -1;
        var results = await InParallel(8, () => Interlocked.Increment(ref i) == 4
            ? SendAsync(HttpMethod.Patch, $"/api/v1/matches/{matchId}/status", token, new { status = "finalizado" })
            : SendAsync(HttpMethod.Post, $"/api/v1/matches/{matchId}/events", token,
                new { type = "gol", minute = 10, teamId = teams[0], playerId = rosters[teams[0]][0] }));
        Assert.All(results, r => Assert.Contains((int)r.StatusCode, OperationCodes));
        var accepted = results.Count(r => r.StatusCode == HttpStatusCode.Created);
        Assert.Equal(accepted, _db.Scalar<int>($"SELECT COUNT(*) FROM MatchEvents WHERE MatchId = '{matchId}'"));
        // Ningún evento entra después de la finalización: si se finalizó, los aceptados son los previos.
        var finalized = _db.Scalar<string>($"SELECT Status FROM Matches WHERE Id = '{matchId}'") == "finalizado";
        Assert.Equal(finalized, results.Any(r => r.RequestMessage!.Method == HttpMethod.Patch && r.StatusCode == HttpStatusCode.OK));
        foreach (var r in results) r.Dispose();
    }

    [SqlServerFact]
    public async Task SiguienteRondaSimultaneaSeGeneraUnaSolaVez()
    {
        var token = await OrganizerTokenAsync();
        var (tournament, teams, rosters) = await CompetitionAsync(TournamentFormat.Eliminacion, 4);
        using (var r = await SendAsync(HttpMethod.Post, $"/api/v1/tournaments/{tournament}/schedule", token)) Assert.Equal(HttpStatusCode.OK, r.StatusCode);
        using (var scope = _api.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<CanchaProDbContext>();
            foreach (var m in await db.Matches.Where(x => x.TournamentId == tournament).ToListAsync())
            {
                m.Status = MatchStatus.Finalizado;
                db.MatchEvents.Add(new MatchEvent { MatchId = m.Id, Type = MatchEventType.Gol, Minute = 5, TeamId = m.HomeId, PlayerId = rosters[m.HomeId][0], CreatedAt = DateTimeOffset.UtcNow });
            }
            await db.SaveChangesAsync();
        }
        var results = await InParallel(6, () => SendAsync(HttpMethod.Post, $"/api/v1/tournaments/{tournament}/next-round", token));
        Assert.Equal(1, results.Count(r => r.StatusCode == HttpStatusCode.OK));
        Assert.All(results.Where(r => r.StatusCode != HttpStatusCode.OK), r => Assert.Contains((int)r.StatusCode, RejectedCodes));
        Assert.Equal(1, _db.Scalar<int>($"SELECT COUNT(*) FROM Matches WHERE TournamentId = '{tournament}' AND Round = 2"));
        foreach (var r in results) r.Dispose();
    }

    [SqlServerFact]
    public async Task ProgramacionSimultaneaDelMismoCruceSoloUnaEntra()
    {
        var token = await OrganizerTokenAsync();
        var (tournament, teams, _) = await CompetitionAsync(TournamentFormat.Liga, 2);
        var results = await InParallel(6, () => SendAsync(HttpMethod.Post, "/api/v1/matches", token,
            new { tournamentId = tournament, stage = "liga", round = 1, homeId = teams[0], awayId = teams[1], date = "2026-11-20", time = "18:00", venue = "" }));
        Assert.Equal(1, results.Count(r => r.StatusCode == HttpStatusCode.Created));
        Assert.All(results.Where(r => r.StatusCode != HttpStatusCode.Created), r => Assert.Contains((int)r.StatusCode, DuplicateCodes));
        Assert.Equal(1, _db.Scalar<int>($"SELECT COUNT(*) FROM Matches WHERE TournamentId = '{tournament}'"));
        foreach (var r in results) r.Dispose();
    }

    [SqlServerFact]
    public async Task EventoConVersionAnteriorALaFinalizacionSeRechaza()
    {
        await OrganizerTokenAsync();
        var organizer = Actor.From(Guid.NewGuid(), true, null, [Role.Organizador]);
        var (tournament, teams, rosters) = await CompetitionAsync(TournamentFormat.Liga, 2);
        Guid matchId;
        using (var setup = _api.Services.CreateScope())
        {
            var db = setup.ServiceProvider.GetRequiredService<CanchaProDbContext>();
            var m = new Match { TournamentId = tournament, Stage = MatchStage.Liga, Round = 1, HomeId = teams[0], AwayId = teams[1], Date = new(2026, 11, 1), Time = new(18, 0), Status = MatchStatus.EnVivo };
            foreach (var (team, side) in new[] { (teams[0], MatchSide.Home), (teams[1], MatchSide.Away) })
                foreach (var p in rosters[team]) m.Squads.Add(new MatchSquadEntry { PlayerId = p, Side = side });
            db.Matches.Add(m);
            await db.SaveChangesAsync();
            matchId = m.Id;
        }

        // 1. La operación del evento ya cargó el partido (en vivo, versión anterior).
        using var eventScope = _api.Services.CreateScope();
        var eventDb = eventScope.ServiceProvider.GetRequiredService<CanchaProDbContext>();
        var loaded = await eventDb.Matches.Include(m => m.Tournament).Include(m => m.Squads).SingleAsync(m => m.Id == matchId);

        // 2. Otra operación finaliza el partido.
        using (var finishScope = _api.Services.CreateScope())
        {
            var finished = await finishScope.ServiceProvider.GetRequiredService<IMatchService>()
                .ChangeStatusAsync(matchId, MatchStatus.Finalizado, null, organizer, new RequestContext(null), CancellationToken.None);
            Assert.Equal(OperationStatus.Ok, finished.Status);
        }

        // 3. El evento se intenta guardar con la versión anterior.
        Assert.Equal(MatchStatus.EnVivo, loaded.Status);
        var result = await eventScope.ServiceProvider.GetRequiredService<IMatchService>().AddEventAsync(matchId,
            new MatchEventRequest(MatchEventType.Gol, 10, teams[0], rosters[teams[0]][0], null, null), organizer, new RequestContext(null), CancellationToken.None);

        Assert.Equal(OperationStatus.Conflict, result.Status);
        Assert.Equal(0, _db.Scalar<int>($"SELECT COUNT(*) FROM MatchEvents WHERE MatchId = '{matchId}'"));
        Assert.Equal("finalizado", _db.Scalar<string>($"SELECT Status FROM Matches WHERE Id = '{matchId}'"));
        Assert.Equal(0, _db.Scalar<int>($"SELECT COUNT(*) FROM AuditLogs WHERE Action = N'match.event.add'"));
    }
}