using System.Net;
using System.Text.Json;
using CanchaPro.Domain;
using CanchaPro.Domain.Entities;

namespace CanchaPro.Tests.Api;

/// <summary>Consultas optimizadas con el mismo resultado y órdenes deterministas (iguales en SQLite y SQL Server).</summary>
public sealed class QueryConsistencyTests : ApiTestBase
{
    private static readonly DateOnly Day = new(2026, 10, 1);
    private static readonly string[] TeamNames = ["zorros", "Búhos", "árbol", "Águilas"], ShortNames = ["A", "B", "C"], Sorts = ["number", "-number", "name", "-name"], SeasonNames = ["zeta", "Ámbar", "beta"];

    private async Task<JsonElement> GetAsync(string url, string? token = null)
    {
        using var r = await SendAsync(HttpMethod.Get, url, token);
        Assert.Equal(HttpStatusCode.OK, r.StatusCode);
        return await Json(r);
    }

    [Fact]
    public async Task SancionesDelDelegadoIgualesAFiltrarLaListaCompleta()
    {
        // Un jugador acumula 4 amarillas con A, se transfiere a B y recibe la 5.ª con B: la sanción es de B.
        var (a, b, auto, manualA) = await Api.WithDbAsync(async db =>
        {
            var season = new Season { Name = "T", StartDate = new(2026, 1, 1), EndDate = new(2026, 12, 31) };
            var teams = ShortNames.Select(n => new Team { Name = n, Short = "XXX", Color = "#fff" }).ToArray();
            var league = new Tournament { Name = "Liga", Season = season, Format = TournamentFormat.Liga, Status = TournamentStatus.EnCurso, StartDate = season.StartDate, EndDate = season.EndDate };
            for (var i = 0; i < 3; i++) league.Teams.Add(new TournamentTeam { TeamId = teams[i].Id, EnrollOrder = i });
            var player = new Player { FirstName = "Ana", LastName = "Tarjetas", TeamId = teams[0].Id, Number = 7 };
            db.AddRange(season, league);
            db.Teams.AddRange(teams);
            db.Players.Add(player);
            await db.SaveChangesAsync();
            MatchEvent? last = null;
            for (var i = 0; i < 5; i++)
            {
                var team = i < 4 ? teams[0] : teams[1];
                var m = new Match { TournamentId = league.Id, Stage = MatchStage.Liga, Round = 1, HomeId = team.Id, AwayId = teams[2].Id, Date = Day.AddDays(i), Time = new(16, 0), Status = MatchStatus.Finalizado };
                db.Matches.Add(m);
                last = new MatchEvent { Match = m, Type = MatchEventType.Amarilla, Minute = 10, TeamId = team.Id, PlayerId = player.Id, CreatedAt = DateTimeOffset.UtcNow };
                db.MatchEvents.Add(last);
            }
            var manual = new Sanction { PlayerId = player.Id, TeamId = teams[0].Id, TournamentId = league.Id, Matches = 10, Reason = "Conducta", Date = Day };
            db.Sanctions.Add(manual);
            await db.SaveChangesAsync();
            player.TeamId = teams[1].Id;
            await db.SaveChangesAsync();
            return (teams[0].Id, teams[1].Id, $"sancion:auto-amarillas-{last!.Id}", $"sancion:{manual.Id}");
        });

        var all = (await GetAsync("/api/v1/sanctions?pageSize=100")).GetProperty("items").EnumerateArray().ToList();
        string[] Expected(Guid team) => all.Where(s => s.GetProperty("teamId").GetGuid() == team && !s.GetProperty("completed").GetBoolean())
            .Select(s => $"sancion:{s.GetProperty("id").GetString()}").Order(StringComparer.Ordinal).ToArray();
        async Task<string[]> Notified(Guid team) => (await GetAsync("/api/v1/me/notifications", await TokenAsync(Role.Delegado, team))).EnumerateArray()
            .Select(n => n.GetProperty("id").GetString()!).Where(id => id.StartsWith("sancion:", StringComparison.Ordinal)).Order(StringComparer.Ordinal).ToArray();

        Assert.Equal([auto], Expected(b));
        Assert.Equal(Expected(b), await Notified(b));
        Assert.Equal(Expected(a), await Notified(a));
        Assert.Contains(manualA, await Notified(a));
        Assert.DoesNotContain(auto, await Notified(a));
    }

    [Fact]
    public async Task MultasConLaMismaFechaSePaginanEnOrdenDeterminista()
    {
        var ids = await Api.WithDbAsync(async db =>
        {
            var team = new Team { Name = "Club", Short = "CLB", Color = "#fff" };
            db.Teams.Add(team);
            var fines = Enumerable.Range(0, 30).Select(i => new Fine { TeamId = team.Id, Amount = 100 + i, Reason = "x", Date = Day.AddDays(i % 3) }).ToList();
            db.Fines.AddRange(fines);
            await db.SaveChangesAsync();
            return fines.Select(f => (f.Id, f.Date)).ToList();
        });
        var expected = ids.OrderByDescending(f => f.Date).ThenBy(f => f.Id.ToString().ToUpperInvariant(), StringComparer.Ordinal).Select(f => f.Id).ToList();
        var token = await TokenAsync(Role.Organizador);
        var pages = new List<Guid>();
        for (var page = 1; page <= 4; page++)
            pages.AddRange((await GetAsync($"/api/v1/fines?pageSize=8&page={page}", token)).GetProperty("items").EnumerateArray().Select(f => f.GetProperty("id").GetGuid()));
        Assert.Equal(expected, pages);
    }

    [Fact]
    public async Task EquiposYTemporadasEnOrdenAlfabeticoEspanolIndependienteDelMotor()
    {
        var org = await TokenAsync(Role.Organizador);
        foreach (var name in TeamNames)
            using (var r = await SendAsync(HttpMethod.Post, "/api/v1/teams", org, new { name, coach = "", description = "", color = "#fff", status = "activo" }))
                Assert.Equal(HttpStatusCode.Created, r.StatusCode);
        Assert.Equal(["Águilas", "árbol", "Búhos", "zorros"], (await GetAsync("/api/v1/teams")).EnumerateArray().Select(t => t.GetProperty("name").GetString()));

        foreach (var name in SeasonNames)
            using (var r = await SendAsync(HttpMethod.Post, "/api/v1/seasons", org, new { name, startDate = "2027-01-01", endDate = "2027-12-31", status = "planificada" }))
                Assert.Equal(HttpStatusCode.Created, r.StatusCode);
        Assert.Equal(["Ámbar", "beta", "zeta"], (await GetAsync("/api/v1/seasons")).EnumerateArray().Select(s => s.GetProperty("name").GetString()));
    }

    [Fact]
    public async Task JugadoresConDorsalRepetidoEnDistintosEquiposSePaginanSinSaltosNiRepetidos()
    {
        var players = await Api.WithDbAsync(async db =>
        {
            var teams = Enumerable.Range(0, 6).Select(i => new Team { Name = $"Equipo {i}", Short = "EQU", Color = "#fff" }).ToList();
            db.Teams.AddRange(teams);
            var list = teams.SelectMany(t => Enumerable.Range(1, 5).Select(n => new Player { FirstName = "Juan", LastName = "Pérez", TeamId = t.Id, Number = n })).ToList();
            db.Players.AddRange(list);
            await db.SaveChangesAsync();
            return list;
        });
        foreach (var sort in Sorts)
        {
            var seen = new List<Guid>();
            for (var page = 1; page <= 4; page++)
                seen.AddRange((await GetAsync($"/api/v1/players?pageSize=8&page={page}&sort={sort}")).GetProperty("items").EnumerateArray().Select(p => p.GetProperty("id").GetGuid()));
            Assert.Equal(players.Count, seen.Distinct().Count());
            IEnumerable<Player> expected = sort switch
            {
                "number" => players.OrderBy(p => p.Number).ThenBy(p => p.Id),
                "-number" => players.OrderByDescending(p => p.Number).ThenBy(p => p.Id),
                _ => players.OrderBy(p => p.Id),
            };
            Assert.Equal(expected.Select(p => p.Id), seen);
        }
    }
}
