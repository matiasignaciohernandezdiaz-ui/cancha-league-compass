using System.Diagnostics;
using System.Net;
using System.Security.Cryptography;
using System.Text.Json;
using CanchaPro.Application.Matches;
using CanchaPro.Application.Statistics;
using CanchaPro.Application.Tournaments;
using CanchaPro.Domain;
using CanchaPro.Domain.Entities;
using CanchaPro.Infrastructure.Persistence;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;

namespace CanchaPro.Tests.SqlServer;

/// <summary>Estadísticas contra SQL Server real: mismos resultados que las reglas puras y tiempo acotado con volumen.</summary>
[Trait("Category", "SqlServer")]
public sealed class SqlServerStatisticsTests : IDisposable
{
    private readonly SqlServerTestDatabase _db = new();
    private readonly Factory _api;
    private readonly HttpClient _client;

    public SqlServerStatisticsTests()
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
            builder.UseSetting("Jwt:SigningKey", Convert.ToBase64String(RandomNumberGenerator.GetBytes(32)));
        }
    }

    [SqlServerFact]
    public async Task ResultadosIgualesALasReglasYTiempoAcotado()
    {
        _db.Migrate();
        List<Guid> teamIds;
        List<FinishedMatch> expectedMatches = [];
        List<StatEvent> expectedEvents = [];
        List<SquadEntry> expectedSquads = [];
        List<PlayerName> names;
        Guid tournamentId;
        using (var scope = _api.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<CanchaProDbContext>();
            var season = new Season { Name = "Volumen", StartDate = new(2026, 1, 1), EndDate = new(2027, 12, 31) };
            var league = new Tournament { Name = "Liga grande", Season = season, Format = TournamentFormat.Liga, Status = TournamentStatus.EnCurso, StartDate = new(2026, 1, 1), EndDate = new(2027, 12, 31) };
            var draft = new Tournament { Name = "Borrador", Season = season, Format = TournamentFormat.Liga, Status = TournamentStatus.Borrador, StartDate = new(2026, 1, 1), EndDate = new(2027, 12, 31) };
            var teams = Enumerable.Range(0, 20).Select(i => new Team { Name = $"Club {i:00}", Short = "CLB", Color = "#fff" }).ToList();
            db.AddRange(season, league, draft);
            db.Teams.AddRange(teams);
            for (var i = 0; i < teams.Count; i++) league.Teams.Add(new TournamentTeam { TeamId = teams[i].Id, EnrollOrder = i });
            var rosters = teams.ToDictionary(t => t.Id, t => Enumerable.Range(1, 7).Select(n => new Player { FirstName = "J", LastName = $"Ñandú{n}", TeamId = t.Id, Number = n }).ToList());
            db.Players.AddRange(rosters.Values.SelectMany(p => p));
            await db.SaveChangesAsync();

            var day = new DateOnly(2026, 2, 1);
            var k = 0;
            foreach (var (home, away) in Fixtures.RoundRobin(teams.Select(t => t.Id).ToList()).SelectMany(r => r))
            {
                var m = new Match { TournamentId = league.Id, Stage = MatchStage.Liga, Round = 1, HomeId = home, AwayId = away, Date = day.AddDays(k % 300), Time = new(16, 0), Status = MatchStatus.Finalizado };
                foreach (var p in rosters[home]) m.Squads.Add(new MatchSquadEntry { PlayerId = p.Id, Side = MatchSide.Home });
                foreach (var p in rosters[away]) m.Squads.Add(new MatchSquadEntry { PlayerId = p.Id, Side = MatchSide.Away });
                db.Matches.Add(m);
                var events = new List<MatchEvent>();
                for (var g = 0; g < k % 4; g++)
                    events.Add(new MatchEvent { Match = m, Type = g % 3 == 2 ? MatchEventType.Autogol : MatchEventType.Gol, Minute = 10 + g, TeamId = home, PlayerId = rosters[home][g].Id, AssistPlayerId = g == 0 ? rosters[home][6].Id : null, CreatedAt = DateTimeOffset.UtcNow });
                if (k % 5 == 0) events.Add(new MatchEvent { Match = m, Type = MatchEventType.Amarilla, Minute = 60, TeamId = away, PlayerId = rosters[away][0].Id, CreatedAt = DateTimeOffset.UtcNow });
                db.MatchEvents.AddRange(events);
                expectedMatches.Add(new FinishedMatch(m.Id, home, away, m.Date, m.Time, MatchRules.ScoreOf(home, events.Select(e => (e.Type, e.TeamId)))));
                expectedEvents.AddRange(events.Select(e => new StatEvent(m.Id, e.Type, e.TeamId, e.PlayerId, e.AssistPlayerId)));
                expectedSquads.AddRange(m.Squads.Select(s => new SquadEntry(m.Id, s.PlayerId)));
                k++;
            }
            var secret = new Match { TournamentId = draft.Id, Stage = MatchStage.Liga, Round = 1, HomeId = teams[0].Id, AwayId = teams[1].Id, Date = day, Time = new(16, 0), Status = MatchStatus.Finalizado };
            db.Matches.Add(secret);
            db.MatchEvents.Add(new MatchEvent { Match = secret, Type = MatchEventType.Gol, Minute = 1, TeamId = teams[0].Id, PlayerId = rosters[teams[0].Id][0].Id, CreatedAt = DateTimeOffset.UtcNow });
            await db.SaveChangesAsync();
            teamIds = teams.OrderBy(t => t.Name, StringComparer.Ordinal).Select(t => t.Id).ToList();
            names = rosters.Values.SelectMany(p => p).Select(p => new PlayerName(p.Id, p.FirstName, p.LastName)).ToList();
            tournamentId = league.Id;
        }
        Assert.Equal(190, expectedMatches.Count);

        var clock = Stopwatch.StartNew();
        using var players = await _client.GetAsync(new Uri("/api/v1/stats/players", UriKind.Relative));
        using var teamsResponse = await _client.GetAsync(new Uri("/api/v1/stats/teams", UriKind.Relative));
        using var standings = await _client.GetAsync(new Uri($"/api/v1/tournaments/{tournamentId}/standings", UriKind.Relative));
        using var summary = await _client.GetAsync(new Uri("/api/v1/dashboard/summary", UriKind.Relative));
        clock.Stop();
        Assert.All(new[] { players, teamsResponse, standings, summary }, r => Assert.Equal(HttpStatusCode.OK, r.StatusCode));
        Assert.True(clock.Elapsed < TimeSpan.FromSeconds(10), $"Demasiado lento: {clock.Elapsed}");

        var web = new JsonSerializerOptions(JsonSerializerDefaults.Web);
        var expectedPlayers = StatisticsRules.Players(names, expectedMatches, expectedSquads, expectedEvents);
        Assert.Equal(expectedPlayers, JsonSerializer.Deserialize<List<PlayerStatsDto>>(await players.Content.ReadAsStringAsync(), web));
        var expectedTeams = StatisticsRules.Teams(teamIds, expectedMatches, expectedEvents);
        Assert.Equal(expectedTeams, JsonSerializer.Deserialize<List<TeamPerformanceDto>>(await teamsResponse.Content.ReadAsStringAsync(), web));

        var rows = JsonDocument.Parse(await standings.Content.ReadAsStringAsync()).RootElement.GetProperty("rows");
        Assert.Equal(20, rows.GetArrayLength());
        Assert.Equal(expectedTeams.OrderByDescending(t => t.Points).ThenByDescending(t => t.GoalsFor - t.GoalsAgainst).ThenByDescending(t => t.GoalsFor).First().Points,
            rows[0].GetProperty("points").GetInt32());
        var s = JsonDocument.Parse(await summary.Content.ReadAsStringAsync()).RootElement;
        Assert.Equal((190, expectedMatches.Sum(m => m.Score.Home + m.Score.Away)), (s.GetProperty("matchesPlayed").GetInt32(), s.GetProperty("goals").GetInt32()));
    }
}
