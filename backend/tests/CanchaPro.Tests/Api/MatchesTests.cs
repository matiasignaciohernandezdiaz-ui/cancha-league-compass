using System.Net;
using System.Text.Json;
using CanchaPro.Domain;
using CanchaPro.Domain.Entities;
using Microsoft.EntityFrameworkCore;

namespace CanchaPro.Tests.Api;

public sealed class MatchesTests : ApiTestBase
{
    private const string Url = "/api/v1/matches";
    private static readonly DateOnly Day = new(2026, 11, 1);

    private sealed record League(string Org, Guid Tournament, Guid[] Teams, Dictionary<Guid, Guid[]> Rosters, Guid RefereeId, string Referee)
    {
        public Guid Home => Teams[0];
        public Guid Away => Teams[1];
        public Guid[] HomePlayers => Rosters[Teams[0]];
        public Guid[] AwayPlayers => Rosters[Teams[1]];
    }

    private async Task<League> LeagueAsync(TournamentFormat format = TournamentFormat.Liga, int teams = 4)
    {
        var org = await TokenAsync(Role.Organizador);
        var referee = await Api.SeedUserAsync($"arb{Guid.NewGuid():N}@test.cl", Pass, [Role.Arbitro]);
        var refereeToken = await LoginAsync(referee.Email);
        var (tournament, ids, players) = await Api.WithDbAsync(async db =>
        {
            var season = new Season { Name = "T" + Guid.NewGuid().ToString("N")[..6], StartDate = new(2026, 1, 1), EndDate = new(2027, 12, 31) };
            var t = new Tournament { Name = "Copa", Season = season, Format = format, StartDate = new(2026, 1, 1), EndDate = new(2027, 12, 31), Status = TournamentStatus.EnCurso };
            var teamList = Enumerable.Range(0, teams).Select(i => new Team { Name = $"Club {Guid.NewGuid():N}"[..14], Short = "CLB", Color = "#fff" }).ToList();
            db.AddRange(season, t);
            db.Teams.AddRange(teamList);
            for (var i = 0; i < teamList.Count; i++) t.Teams.Add(new TournamentTeam { TeamId = teamList[i].Id, EnrollOrder = i });
            var roster = teamList.ToDictionary(x => x.Id, x => Enumerable.Range(1, 8).Select(n => new Player { FirstName = "J", LastName = $"{n}", TeamId = x.Id, Number = n }).ToList());
            db.Players.AddRange(roster.Values.SelectMany(p => p));
            await db.SaveChangesAsync();
            return (t.Id, teamList.Select(x => x.Id).ToArray(), roster.ToDictionary(kv => kv.Key, kv => kv.Value.Select(p => p.Id).ToArray()));
        });
        return new League(org, tournament, ids, players, referee.Id, refereeToken);
    }

    private async Task<string> LoginAsync(string email)
    {
        using var r = await Client.PostAsync(new Uri("/api/v1/auth/login", UriKind.Relative),
            new StringContent(JsonSerializer.Serialize(new { email, password = Pass }), System.Text.Encoding.UTF8, "application/json"));
        return (await Json(r)).GetProperty("accessToken").GetString()!;
    }

    private static object Body(League l, DateOnly? date = null, Guid? home = null, Guid? away = null, Guid? referee = null, string stage = "liga", int round = 1) =>
        new { tournamentId = l.Tournament, stage, round, homeId = home ?? l.Home, awayId = away ?? l.Away, date = (date ?? Day).ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture), time = "18:30", venue = "Estadio", refereeId = referee ?? l.RefereeId };

    private async Task<Guid> MatchAsync(League l, DateOnly? date = null, string stage = "liga", int home = 0, int away = 1)
    {
        using var r = await SendAsync(HttpMethod.Post, Url, l.Org, Body(l, date, l.Teams[home], l.Teams[away], stage: stage));
        Assert.Equal(HttpStatusCode.Created, r.StatusCode);
        return (await Json(r)).GetProperty("id").GetGuid();
    }

    private async Task SquadsAsync(League l, Guid match, int count = 7)
    {
        var (home, away) = await Api.WithDbAsync(db => db.Matches.Where(m => m.Id == match).Select(m => new { m.HomeId, m.AwayId }).SingleAsync()) is var x ? (x.HomeId, x.AwayId) : default;
        using (var h = await SendAsync(HttpMethod.Put, $"{Url}/{match}/squads", l.Org, new { side = "home", playerIds = l.Rosters[home].Take(count) })) Assert.Equal(HttpStatusCode.OK, h.StatusCode);
        using (var a = await SendAsync(HttpMethod.Put, $"{Url}/{match}/squads", l.Org, new { side = "away", playerIds = l.Rosters[away].Take(count) })) Assert.Equal(HttpStatusCode.OK, a.StatusCode);
    }

    private Task<HttpResponseMessage> Status(string token, Guid match, string status) => SendAsync(HttpMethod.Patch, $"{Url}/{match}/status", token, new { status });

    private async Task<Guid> LiveAsync(League l, int home = 0, int away = 1)
    {
        var id = await MatchAsync(l, Day.AddDays(home * 4 + away), home: home, away: away);
        await SquadsAsync(l, id);
        using (var r = await Status(l.Org, id, "en-vivo")) Assert.Equal(HttpStatusCode.OK, r.StatusCode);
        return id;
    }

    private Task<HttpResponseMessage> EventAsync(string token, Guid match, object body) => SendAsync(HttpMethod.Post, $"{Url}/{match}/events", token, body);

    private static object Goal(Guid team, Guid player, int minute = 10, string type = "gol", Guid? assist = null) =>
        new { type, minute, teamId = team, playerId = player, assistPlayerId = assist };

    [Fact]
    public async Task ProgramarYConsultarPublicamente()
    {
        var l = await LeagueAsync();
        using var r = await SendAsync(HttpMethod.Post, Url, l.Org, Body(l));
        Assert.Equal(HttpStatusCode.Created, r.StatusCode);
        var j = await Json(r);
        Assert.Equal("18:30", j.GetProperty("time").GetString());
        Assert.Equal("programado", j.GetProperty("status").GetString());
        Assert.False(j.TryGetProperty("homeGoals", out _));
        using var pub = await SendAsync(HttpMethod.Get, $"{Url}/{j.GetProperty("id").GetGuid()}");
        Assert.Equal(HttpStatusCode.OK, pub.StatusCode);
        Assert.False((await Json(pub)).TryGetProperty("notes", out _));
        Assert.Contains("match.create", await Api.WithDbAsync(db => db.AuditLogs.Select(a => a.Action).ToListAsync()));
    }

    [Theory]
    [InlineData(Role.Delegado)]
    [InlineData(Role.Arbitro)]
    [InlineData(Role.Publico)]
    public async Task SoloStaffProgramaReprogramaYElimina(Role role)
    {
        var l = await LeagueAsync();
        var id = await MatchAsync(l);
        var token = await TokenAsync(role, role == Role.Delegado ? l.Home : null);
        using (var r = await SendAsync(HttpMethod.Post, Url, token, Body(l, Day.AddDays(1)))) Assert.Equal(HttpStatusCode.Forbidden, r.StatusCode);
        using (var r = await SendAsync(HttpMethod.Put, $"{Url}/{id}", token, Body(l, Day.AddDays(2)))) Assert.Equal(HttpStatusCode.Forbidden, r.StatusCode);
        using (var r = await SendAsync(HttpMethod.Delete, $"{Url}/{id}", token)) Assert.Equal(HttpStatusCode.Forbidden, r.StatusCode);
        using (var r = await SendAsync(HttpMethod.Post, Url, null, Body(l))) Assert.Equal(HttpStatusCode.Unauthorized, r.StatusCode);
    }

    [Fact]
    public async Task ValidacionesDeProgramacion()
    {
        var l = await LeagueAsync();
        await MatchAsync(l);
        var outsider = await Api.WithDbAsync(async db =>
        {
            var t = new Team { Name = "Ajeno FC", Short = "AJE", Color = "#000" };
            db.Teams.Add(t);
            await db.SaveChangesAsync();
            return t.Id;
        });
        var inactive = await Api.SeedUserAsync("arbinactivo@test.cl", Pass, [Role.Arbitro], active: false);
        var delegado = await Api.SeedUserAsync("noarbitro@test.cl", Pass, [Role.Delegado]);
        var cases = new (object Body, string Field)[]
        {
            (Body(l, home: l.Home, away: l.Home), "awayId"),
            (Body(l, Day.AddDays(3), away: outsider), "awayId"),
            (Body(l, Day.AddDays(4)), "awayId"),                                 // cruce repetido en la etapa
            (Body(l, new DateOnly(2028, 1, 1)), "date"),
            (Body(l, Day.AddDays(5), referee: inactive.Id), "refereeId"),
            (Body(l, Day.AddDays(6), referee: delegado.Id), "refereeId"),
            (Body(l, Day.AddDays(7), stage: "eliminatoria"), "stage"),
        };
        foreach (var (body, field) in cases)
        {
            using var r = await SendAsync(HttpMethod.Post, Url, l.Org, body);
            Assert.Equal(HttpStatusCode.BadRequest, r.StatusCode);
            Assert.True((await Json(r)).GetProperty("errors").TryGetProperty(field, out _), field);
        }
        using var time = await SendAsync(HttpMethod.Post, Url, l.Org, $$"""{"tournamentId":"{{l.Tournament}}","stage":"liga","round":2,"homeId":"{{l.Home}}","awayId":"{{l.Away}}","date":"2026-11-10","time":"25:99","venue":""}""");
        Assert.True((await Json(time)).GetProperty("errors").TryGetProperty("time", out _));
    }

    [Fact]
    public async Task ElClienteNoFijaMarcadorNiEstado()
    {
        var l = await LeagueAsync();
        foreach (var extra in new[] { "\"homeGoals\":5", "\"status\":\"finalizado\"", "\"homeSquad\":[]", "\"notes\":\"x\"", $"\"id\":\"{Guid.NewGuid()}\"", "\"bracketSlot\":0" })
        {
            using var r = await SendAsync(HttpMethod.Post, Url, l.Org,
                $$"""{"tournamentId":"{{l.Tournament}}","stage":"liga","round":1,"homeId":"{{l.Home}}","awayId":"{{l.Away}}","date":"2026-11-01","time":"18:00","venue":"",{{extra}}}""");
            Assert.Equal(HttpStatusCode.BadRequest, r.StatusCode);
        }
        Assert.False(await Api.WithDbAsync(db => db.Matches.AnyAsync()));
    }

    [Fact]
    public async Task ConvocatoriaPorLadoYArbitroAsignado()
    {
        var l = await LeagueAsync();
        var id = await MatchAsync(l);
        var delegadoHome = await TokenAsync(Role.Delegado, l.Home);
        object Squad(string side, IEnumerable<Guid> ids) => new { side, playerIds = ids };

        using (var r = await SendAsync(HttpMethod.Put, $"{Url}/{id}/squads", delegadoHome, Squad("home", l.HomePlayers.Take(7)))) Assert.Equal(HttpStatusCode.OK, r.StatusCode);
        using (var r = await SendAsync(HttpMethod.Put, $"{Url}/{id}/squads", delegadoHome, Squad("away", l.AwayPlayers.Take(7)))) Assert.Equal(HttpStatusCode.Forbidden, r.StatusCode);
        using (var r = await SendAsync(HttpMethod.Put, $"{Url}/{id}/squads", l.Referee, Squad("away", l.AwayPlayers.Take(7)))) Assert.Equal(HttpStatusCode.OK, r.StatusCode);
        var otherReferee = await TokenAsync(Role.Arbitro);
        using (var r = await SendAsync(HttpMethod.Put, $"{Url}/{id}/squads", otherReferee, Squad("away", l.AwayPlayers.Take(7)))) Assert.Equal(HttpStatusCode.Forbidden, r.StatusCode);
        // Jugador del rival en el lado local.
        using (var r = await SendAsync(HttpMethod.Put, $"{Url}/{id}/squads", l.Org, Squad("home", [.. l.HomePlayers.Take(7), l.AwayPlayers[0]])))
            Assert.Equal("Solo se pueden convocar jugadores del propio equipo.", (await Json(r)).GetProperty("title").GetString());
        await Api.WithDbAsync(db => db.Players.Where(p => p.Id == l.HomePlayers[7]).ExecuteUpdateAsync(s => s.SetProperty(p => p.Status, PlayerStatus.Suspendido)));
        using (var r = await SendAsync(HttpMethod.Put, $"{Url}/{id}/squads", l.Org, Squad("home", l.HomePlayers)))
            Assert.Contains("suspendido", (await Json(r)).GetProperty("title").GetString(), StringComparison.Ordinal);
        Assert.Equal(14, await Api.WithDbAsync(db => db.MatchSquads.CountAsync()));
    }

    [Fact]
    public async Task TransicionesDeEstado()
    {
        var l = await LeagueAsync();
        var id = await MatchAsync(l);
        using (var r = await Status(l.Org, id, "finalizado")) Assert.Equal("Ese cambio de estado no está permitido.", (await Json(r)).GetProperty("title").GetString());
        using (var r = await Status(l.Org, id, "en-vivo")) Assert.Equal("Cada equipo necesita al menos 7 convocados.", (await Json(r)).GetProperty("title").GetString());
        await SquadsAsync(l, id);
        var otherReferee = await TokenAsync(Role.Arbitro);
        using (var r = await Status(otherReferee, id, "en-vivo")) Assert.Equal(HttpStatusCode.Forbidden, r.StatusCode);
        using (var r = await Status(l.Referee, id, "en-vivo")) Assert.Equal(HttpStatusCode.OK, r.StatusCode);
        using (var r = await Status(l.Referee, id, "descanso")) Assert.Equal(HttpStatusCode.OK, r.StatusCode);
        using (var r = await Status(l.Referee, id, "en-vivo")) Assert.Equal(HttpStatusCode.OK, r.StatusCode);
        using (var r = await Status(l.Referee, id, "finalizado")) Assert.Equal(HttpStatusCode.OK, r.StatusCode);

        var future = await MatchAsync(l, new DateOnly(2027, 6, 1), home: 2, away: 3);
        await SquadsAsync(l, future);
        using (var r = await Status(l.Org, future, "en-vivo")) Assert.Equal("El partido está programado para una fecha futura.", (await Json(r)).GetProperty("title").GetString());
        Assert.Contains("match.status", await Api.WithDbAsync(db => db.AuditLogs.Select(a => a.Action).ToListAsync()));
    }

    [Fact]
    public async Task MarcadorDerivadoDeEventosConAutogol()
    {
        var l = await LeagueAsync();
        var id = await LiveAsync(l);
        using (var r = await EventAsync(l.Referee, id, Goal(l.Home, l.HomePlayers[0], 10, assist: l.HomePlayers[1]))) Assert.Equal(HttpStatusCode.Created, r.StatusCode);
        using (var r = await EventAsync(l.Referee, id, Goal(l.Away, l.AwayPlayers[0], 20, "autogol"))) Assert.Equal(HttpStatusCode.Created, r.StatusCode);
        using (var r = await EventAsync(l.Referee, id, Goal(l.Away, l.AwayPlayers[1], 30))) Assert.Equal(HttpStatusCode.Created, r.StatusCode);
        using var m = await SendAsync(HttpMethod.Get, $"{Url}/{id}");
        var j = await Json(m);
        Assert.Equal((2, 1), (j.GetProperty("homeGoals").GetInt32(), j.GetProperty("awayGoals").GetInt32()));
    }

    [Fact]
    public async Task ValidacionesDeEventos()
    {
        var l = await LeagueAsync();
        var scheduled = await MatchAsync(l, Day.AddDays(1), home: 2, away: 3);
        using (var r = await EventAsync(l.Org, scheduled, Goal(l.Home, l.HomePlayers[0]))) Assert.Equal((HttpStatusCode)422, r.StatusCode);
        var id = await LiveAsync(l);
        var bench = l.HomePlayers[7]; // no convocado
        var cases = new (object Body, string Field)[]
        {
            (Goal(l.Home, bench), "playerId"),
            (Goal(l.Home, l.HomePlayers[0], 131), "minute"),
            (Goal(l.Home, l.HomePlayers[0], assist: l.HomePlayers[0]), "assistPlayerId"),
            (Goal(l.Home, l.HomePlayers[0], assist: l.AwayPlayers[0]), "assistPlayerId"),
            (Goal(l.Away, l.HomePlayers[0]), "playerId"),
            (new { type = "sustitucion", minute = 50, teamId = l.Home, playerId = l.HomePlayers[0] }, "playerInId"),
            (new { type = "amarilla", minute = 50, teamId = l.Home, playerId = l.HomePlayers[0], playerInId = l.HomePlayers[1] }, "playerInId"),
            (new { type = "amarilla", minute = 50, teamId = l.Home, playerId = l.HomePlayers[0], assistPlayerId = l.HomePlayers[1] }, "assistPlayerId"),
        };
        foreach (var (body, field) in cases)
        {
            using var r = await EventAsync(l.Org, id, body);
            Assert.Equal(HttpStatusCode.BadRequest, r.StatusCode);
            Assert.True((await Json(r)).GetProperty("errors").TryGetProperty(field, out _), field);
        }
        using (await EventAsync(l.Org, id, new { type = "roja", minute = 40, teamId = l.Home, playerId = l.HomePlayers[2] })) { }
        using (var r = await EventAsync(l.Org, id, Goal(l.Home, l.HomePlayers[2], 45))) Assert.Contains("expulsado", (await Json(r)).GetProperty("errors").GetProperty("playerId")[0].GetString(), StringComparison.Ordinal);
        using var other = await LiveSecondAsync(l);
        var otherId = (await Json(other)).GetProperty("id").GetGuid();
        var eventId = await Api.WithDbAsync(db => db.MatchEvents.Select(e => e.Id).FirstAsync());
        using var cross = await SendAsync(HttpMethod.Delete, $"{Url}/{otherId}/events/{eventId}", l.Org);
        Assert.Equal(HttpStatusCode.NotFound, cross.StatusCode); // el evento no pertenece a ese partido
    }

    private async Task<HttpResponseMessage> LiveSecondAsync(League l) =>
        await SendAsync(HttpMethod.Post, Url, l.Org, Body(l, Day.AddDays(20), l.Teams[0], l.Teams[2]));

    [Fact]
    public async Task EventosOrdenadosPorMinutoYRegistro()
    {
        var l = await LeagueAsync();
        var id = await LiveAsync(l);
        foreach (var (player, minute) in new[] { (0, 30), (1, 10), (2, 30) })
            using (await EventAsync(l.Org, id, Goal(l.Home, l.HomePlayers[player], minute))) { }
        using var r = await SendAsync(HttpMethod.Get, $"{Url}/{id}/events");
        var events = (await Json(r)).EnumerateArray().Select(e => (e.GetProperty("minute").GetInt32(), e.GetProperty("playerId").GetGuid())).ToList();
        Assert.Equal([(10, l.HomePlayers[1]), (30, l.HomePlayers[0]), (30, l.HomePlayers[2])], events);
        Assert.DoesNotContain("createdAt", await r.Content.ReadAsStringAsync(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task ObservacionesSoloConPermiso()
    {
        var l = await LeagueAsync();
        var id = await MatchAsync(l);
        using (var r = await SendAsync(HttpMethod.Put, $"{Url}/{id}/notes", l.Referee, new { notes = "Cancha en mal estado" })) Assert.Equal(HttpStatusCode.OK, r.StatusCode);
        using (var r = await SendAsync(HttpMethod.Put, $"{Url}/{id}/notes", l.Org, new { notes = new string('x', 501) })) Assert.Equal(HttpStatusCode.BadRequest, r.StatusCode);
        var delegado = await TokenAsync(Role.Delegado, l.Home);
        using (var r = await SendAsync(HttpMethod.Put, $"{Url}/{id}/notes", delegado, new { notes = "x" })) Assert.Equal(HttpStatusCode.Forbidden, r.StatusCode);
        using (var pub = await SendAsync(HttpMethod.Get, $"{Url}/{id}"))
            Assert.DoesNotContain("Cancha en mal estado", await pub.Content.ReadAsStringAsync(), StringComparison.Ordinal);
        using var staff = await SendAsync(HttpMethod.Get, $"{Url}/{id}", l.Org);
        Assert.Equal("Cancha en mal estado", (await Json(staff)).GetProperty("notes").GetString());
    }

    [Fact]
    public async Task TorneoFinalizadoEsSoloLectura()
    {
        var l = await LeagueAsync();
        var id = await MatchAsync(l);
        await Api.WithDbAsync(db => db.Tournaments.ExecuteUpdateAsync(s => s.SetProperty(t => t.Status, TournamentStatus.Finalizado)));
        var calls = new (HttpMethod, string, object?)[]
        {
            (HttpMethod.Post, Url, Body(l, Day.AddDays(1))),
            (HttpMethod.Put, $"{Url}/{id}", Body(l, Day.AddDays(2))),
            (HttpMethod.Delete, $"{Url}/{id}", null),
            (HttpMethod.Patch, $"{Url}/{id}/status", new { status = "cancelado" }),
            (HttpMethod.Put, $"{Url}/{id}/squads", new { side = "home", playerIds = l.HomePlayers.Take(7) }),
            (HttpMethod.Put, $"{Url}/{id}/notes", new { notes = "x" }),
        };
        foreach (var (method, url, body) in calls)
        {
            using var r = await SendAsync(method, url, l.Org, body);
            Assert.Equal((HttpStatusCode)422, r.StatusCode);
        }
    }

    [Fact]
    public async Task PartidosDeBorradorNoSeRevelan()
    {
        var l = await LeagueAsync();
        var id = await MatchAsync(l);
        await Api.WithDbAsync(db => db.Tournaments.ExecuteUpdateAsync(s => s.SetProperty(t => t.Status, TournamentStatus.Borrador)));
        var delegado = await TokenAsync(Role.Delegado, l.Home);
        foreach (var token in new[] { null, delegado, l.Referee })
        {
            using (var r = await SendAsync(HttpMethod.Get, $"{Url}/{id}", token)) Assert.Equal(HttpStatusCode.NotFound, r.StatusCode);
            using (var r = await SendAsync(HttpMethod.Get, $"{Url}/{id}/events", token)) Assert.Equal(HttpStatusCode.NotFound, r.StatusCode);
            using (var r = await SendAsync(HttpMethod.Get, Url, token)) Assert.Equal(0, (await Json(r)).GetProperty("total").GetInt32());
        }
        using (var r = await SendAsync(HttpMethod.Patch, $"{Url}/{id}/status", l.Referee, new { status = "cancelado" })) Assert.Equal(HttpStatusCode.NotFound, r.StatusCode);
        using (var r = await SendAsync(HttpMethod.Put, $"{Url}/{id}/squads", delegado, new { side = "home", playerIds = l.HomePlayers.Take(7) })) Assert.Equal(HttpStatusCode.NotFound, r.StatusCode);
        using var staff = await SendAsync(HttpMethod.Get, $"{Url}/{id}", l.Org);
        Assert.Equal(HttpStatusCode.OK, staff.StatusCode);
    }

    [Fact]
    public async Task EliminarRespetaHistorial()
    {
        var l = await LeagueAsync();
        var live = await LiveAsync(l);
        using (var r = await SendAsync(HttpMethod.Delete, $"{Url}/{live}", l.Org)) Assert.Equal(HttpStatusCode.Conflict, r.StatusCode);
        var suspended = await MatchAsync(l, Day.AddDays(10), home: 2, away: 3);
        await SquadsAsync(l, suspended);
        using (await Status(l.Org, suspended, "en-vivo")) { }
        using (var g = await EventAsync(l.Org, suspended, Goal(l.Teams[2], l.Rosters[l.Teams[2]][0]))) Assert.Equal(HttpStatusCode.Created, g.StatusCode);
        using (await Status(l.Org, suspended, "suspendido")) { }
        using (var r = await SendAsync(HttpMethod.Delete, $"{Url}/{suspended}", l.Org)) Assert.Equal(HttpStatusCode.Conflict, r.StatusCode);
        var clean = await MatchAsync(l, Day.AddDays(11), home: 0, away: 2);
        await SquadsAsync(l, clean);
        using (var r = await SendAsync(HttpMethod.Delete, $"{Url}/{clean}", l.Org)) Assert.Equal(HttpStatusCode.NoContent, r.StatusCode);
        Assert.Equal(2, await Api.WithDbAsync(db => db.Matches.CountAsync()));
    }

    [Fact]
    public async Task PaginacionYVistas()
    {
        var l = await LeagueAsync(teams: 6);
        var teams = await Api.WithDbAsync(db => db.TournamentTeams.OrderBy(t => t.EnrollOrder).Select(t => t.TeamId).ToListAsync());
        for (var i = 0; i < 5; i++)
            using (var r = await SendAsync(HttpMethod.Post, Url, l.Org, Body(l, Day.AddDays(i), teams[0], teams[i + 1]))) Assert.Equal(HttpStatusCode.Created, r.StatusCode);
        using var page = await SendAsync(HttpMethod.Get, $"{Url}?view=proximos&page=2&pageSize=2");
        var j = await Json(page);
        Assert.Equal((5, 2), (j.GetProperty("total").GetInt32(), j.GetProperty("items").GetArrayLength()));
        Assert.Equal(Day.AddDays(2).ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture), j.GetProperty("items")[0].GetProperty("date").GetString());
        using var range = await SendAsync(HttpMethod.Get, $"{Url}?from={Day.AddDays(1):yyyy-MM-dd}&to={Day.AddDays(2):yyyy-MM-dd}&teamId={teams[0]}");
        Assert.Equal(2, (await Json(range)).GetProperty("total").GetInt32());
        foreach (var bad in new[] { "view=todo", "status=jugando", "sort=score" })
            using (var r = await SendAsync(HttpMethod.Get, $"{Url}?{bad}")) Assert.Equal(HttpStatusCode.BadRequest, r.StatusCode);
    }

    [Fact]
    public async Task PenalesEnEliminatoriaEmpatada()
    {
        var l = await LeagueAsync(TournamentFormat.Eliminacion);
        var id = await MatchAsync(l, stage: "eliminatoria");
        await SquadsAsync(l, id);
        using (await Status(l.Org, id, "en-vivo")) { }
        using (var r = await Status(l.Org, id, "finalizado")) Assert.Contains("penales", (await Json(r)).GetProperty("title").GetString(), StringComparison.Ordinal);
        using (var r = await SendAsync(HttpMethod.Put, $"{Url}/{id}/penalties", l.Org, new { home = 3, away = 3 })) Assert.Equal((HttpStatusCode)422, r.StatusCode);
        using (var r = await SendAsync(HttpMethod.Put, $"{Url}/{id}/penalties", l.Org, new { home = -1, away = 3 })) Assert.Equal(HttpStatusCode.BadRequest, r.StatusCode);
        using (var r = await SendAsync(HttpMethod.Put, $"{Url}/{id}/penalties", l.Referee, new { home = 4, away = 3 })) Assert.Equal(HttpStatusCode.OK, r.StatusCode);
        using (var r = await Status(l.Org, id, "finalizado")) Assert.Equal(HttpStatusCode.OK, r.StatusCode);

        var liga = await LeagueAsync();
        var leagueMatch = await LiveAsync(liga);
        using var notKo = await SendAsync(HttpMethod.Put, $"{Url}/{leagueMatch}/penalties", liga.Org, new { home = 4, away = 3 });
        Assert.Equal("Solo las eliminatorias se definen por penales.", (await Json(notKo)).GetProperty("title").GetString());
    }

    [Fact]
    public async Task SiguienteRondaConGanadoresEnOrdenDeLlave()
    {
        var l = await LeagueAsync(TournamentFormat.Eliminacion, teams: 4);
        var teams = await Api.WithDbAsync(db => db.TournamentTeams.OrderBy(t => t.EnrollOrder).Select(t => t.TeamId).ToListAsync());
        await Api.WithDbAsync(db => db.Tournaments.ExecuteUpdateAsync(s => s.SetProperty(t => t.StartDate, Day)));
        using (var r = await SendAsync(HttpMethod.Post, $"/api/v1/tournaments/{l.Tournament}/schedule", l.Org)) Assert.Equal(HttpStatusCode.OK, r.StatusCode);
        using (var r = await SendAsync(HttpMethod.Post, $"/api/v1/tournaments/{l.Tournament}/next-round", l.Org))
            Assert.Equal("Todos los partidos de la ronda deben estar finalizados con ganador.", (await Json(r)).GetProperty("title").GetString());

        // Gana el visitante de la llave 0 (teams[3]) y el local de la llave 1 (teams[1]).
        var round1 = await Api.WithDbAsync(db => db.Matches.OrderBy(m => m.BracketSlot).ToListAsync());
        Assert.Equal([0, 1], round1.Select(m => m.BracketSlot!.Value));
        await PlayAsync(round1[0].Id, round1[0].AwayId);
        await PlayAsync(round1[1].Id, round1[1].HomeId);

        using (var r = await SendAsync(HttpMethod.Post, $"/api/v1/tournaments/{l.Tournament}/next-round", l.Org))
        {
            var final = (await Json(r)).GetProperty("created");
            Assert.Equal(1, final.GetArrayLength());
            Assert.Equal((teams[3], teams[1], 2), (final[0].GetProperty("homeId").GetGuid(), final[0].GetProperty("awayId").GetGuid(), final[0].GetProperty("round").GetInt32()));
        }
        using (var again = await SendAsync(HttpMethod.Post, $"/api/v1/tournaments/{l.Tournament}/next-round", l.Org)) Assert.Equal((HttpStatusCode)422, again.StatusCode);
        Assert.Equal(3, await Api.WithDbAsync(db => db.Matches.CountAsync()));

        // Reabrir un partido de la ronda 1 ya no se puede.
        using var reopen = await Status(l.Org, round1[0].Id, "en-vivo");
        Assert.Equal("No se puede reabrir: ya se generó la ronda siguiente.", (await Json(reopen)).GetProperty("title").GetString());

        async Task PlayAsync(Guid match, Guid winner)
        {
            await Api.WithDbAsync(async db =>
            {
                var m = await db.Matches.SingleAsync(x => x.Id == match);
                var scorer = await db.Players.FirstAsync(p => p.TeamId == winner);
                m.Status = MatchStatus.Finalizado;
                foreach (var (team, side) in new[] { (m.HomeId, MatchSide.Home), (m.AwayId, MatchSide.Away) })
                    foreach (var p in await db.Players.Where(p => p.TeamId == team).Take(7).ToListAsync())
                        db.MatchSquads.Add(new MatchSquadEntry { MatchId = match, PlayerId = p.Id, Side = side });
                db.MatchEvents.Add(new MatchEvent { MatchId = match, Type = MatchEventType.Gol, Minute = 5, TeamId = winner, PlayerId = scorer.Id, CreatedAt = DateTimeOffset.UtcNow });
                return await db.SaveChangesAsync();
            });
        }
    }

    [Fact]
    public async Task EmpateTotalEnGruposClasificaPorPosicionEnElGrupo()
    {
        var l = await LeagueAsync(TournamentFormat.Grupos, teams: 4);
        var teams = await Api.WithDbAsync(async db =>
        {
            var t = await db.Tournaments.Include(x => x.Teams).SingleAsync();
            (t.GroupCount, t.QualifiersPerGroup, t.StartDate) = (2, 1, Day);
            var byEnroll = t.Teams.OrderBy(x => x.EnrollOrder).ToList();
            // Orden del grupo inverso al de inscripción: A = [1, 0], B = [3, 2].
            foreach (var (index, group, position) in new[] { (1, 0, 0), (0, 0, 1), (3, 1, 0), (2, 1, 1) })
                (byEnroll[index].GroupIndex, byEnroll[index].GroupPosition) = (group, position);
            await db.SaveChangesAsync();
            return byEnroll.Select(x => x.TeamId).ToList();
        });
        using (var r = await SendAsync(HttpMethod.Post, $"/api/v1/tournaments/{l.Tournament}/schedule", l.Org)) Assert.Equal(HttpStatusCode.OK, r.StatusCode);
        // Todos los partidos 0-0: mismos puntos, diferencia y goles a favor.
        await Api.WithDbAsync(db => db.Matches.ExecuteUpdateAsync(s => s.SetProperty(m => m.Status, MatchStatus.Finalizado)));

        using var next = await SendAsync(HttpMethod.Post, $"/api/v1/tournaments/{l.Tournament}/next-round", l.Org);
        Assert.Equal(HttpStatusCode.OK, next.StatusCode);
        var created = (await Json(next)).GetProperty("created");
        Assert.Equal(1, created.GetArrayLength());
        Assert.Equal((teams[1], teams[3]), (created[0].GetProperty("homeId").GetGuid(), created[0].GetProperty("awayId").GetGuid()));
    }

    [Fact]
    public async Task CrucesTrasFaseDeGruposPorTabla()
    {
        var l = await LeagueAsync(TournamentFormat.Grupos, teams: 4);
        var teams = await Api.WithDbAsync(async db =>
        {
            var t = await db.Tournaments.Include(x => x.Teams).SingleAsync();
            (t.GroupCount, t.QualifiersPerGroup, t.StartDate) = (2, 1, Day);
            var ordered = t.Teams.OrderBy(x => x.EnrollOrder).ToList();
            for (var i = 0; i < 4; i++) (ordered[i].GroupIndex, ordered[i].GroupPosition) = (i / 2, i % 2);
            await db.SaveChangesAsync();
            return ordered.Select(x => x.TeamId).ToList();
        });
        using (var r = await SendAsync(HttpMethod.Post, $"/api/v1/tournaments/{l.Tournament}/next-round", l.Org))
            Assert.Equal("Primero genera la fase de grupos.", (await Json(r)).GetProperty("title").GetString());
        using (var r = await SendAsync(HttpMethod.Post, $"/api/v1/tournaments/{l.Tournament}/schedule", l.Org)) Assert.Equal(HttpStatusCode.OK, r.StatusCode);
        // Grupo A: gana teams[1]; grupo B: gana teams[2].
        await Api.WithDbAsync(async db =>
        {
            foreach (var m in await db.Matches.ToListAsync())
            {
                var winner = m.HomeId == teams[1] || m.AwayId == teams[1] ? teams[1] : teams[2];
                var scorer = await db.Players.FirstAsync(p => p.TeamId == winner);
                m.Status = MatchStatus.Finalizado;
                db.MatchEvents.Add(new MatchEvent { MatchId = m.Id, Type = MatchEventType.Gol, Minute = 5, TeamId = winner, PlayerId = scorer.Id, CreatedAt = DateTimeOffset.UtcNow });
            }
            return await db.SaveChangesAsync();
        });
        using var next = await SendAsync(HttpMethod.Post, $"/api/v1/tournaments/{l.Tournament}/next-round", l.Org);
        var created = (await Json(next)).GetProperty("created");
        Assert.Equal((teams[1], teams[2]), (created[0].GetProperty("homeId").GetGuid(), created[0].GetProperty("awayId").GetGuid()));
        Assert.Equal("eliminatoria", created[0].GetProperty("stage").GetString());
    }
}
