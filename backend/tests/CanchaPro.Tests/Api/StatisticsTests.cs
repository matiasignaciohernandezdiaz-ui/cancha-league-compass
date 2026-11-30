using System.Net;
using System.Text.Json;
using CanchaPro.Domain;
using CanchaPro.Domain.Entities;

namespace CanchaPro.Tests.Api;

public sealed class StatisticsTests : ApiTestBase
{
    private sealed record World(Guid Season, Guid League, Guid Draft, Guid Cup, Guid Groups, Guid[] Teams, Guid Striker, Guid Defender);

    private static readonly DateOnly Day = new(2026, 10, 1);
    private static readonly string[] TeamNames = ["Águilas", "Búhos", "Cóndores", "Delfines"];

    /// <summary>
    /// Liga (en curso): A 2-0 B, B 1-1 C, C 0-1 A (autogol de C), A vs C programado.
    /// Borrador con un partido finalizado 5-0. Copa por eliminación y torneo de grupos con llaves.
    /// El goleador de A se transfiere a C después de jugar.
    /// </summary>
    private async Task<World> WorldAsync() => await Api.WithDbAsync(async db =>
    {
        var season = new Season { Name = "Temporada", StartDate = new(2026, 1, 1), EndDate = new(2026, 12, 31) };
        var other = new Season { Name = "Otra", StartDate = new(2027, 1, 1), EndDate = new(2027, 12, 31) };
        var teams = TeamNames.Select(n => new Team { Name = n, Short = "XXX", Color = "#fff" }).ToArray();
        db.AddRange(season, other);
        db.Teams.AddRange(teams);
        var roster = teams.ToDictionary(t => t.Id, t => Enumerable.Range(1, 3).Select(n => new Player { FirstName = "J", LastName = $"{t.Name}{n}", TeamId = t.Id, Number = n, BirthDate = new(2000, 1, 1) }).ToArray());
        db.Players.AddRange(roster.Values.SelectMany(p => p));
        Tournament T(string name, TournamentFormat format, TournamentStatus status, Season s, params Team[] enrolled)
        {
            var t = new Tournament { Name = name, Season = s, Format = format, Status = status, StartDate = s.StartDate, EndDate = s.EndDate };
            for (var i = 0; i < enrolled.Length; i++) t.Teams.Add(new TournamentTeam { TeamId = enrolled[i].Id, EnrollOrder = i });
            db.Tournaments.Add(t);
            return t;
        }
        var (a, b, c, d) = (teams[0], teams[1], teams[2], teams[3]);
        var league = T("Liga", TournamentFormat.Liga, TournamentStatus.EnCurso, season, a, b, c);
        var draft = T("Secreta", TournamentFormat.Liga, TournamentStatus.Borrador, season, a, d);
        var cup = T("Copa", TournamentFormat.Eliminacion, TournamentStatus.EnCurso, other, a, b, c, d);
        var groups = T("Grupos", TournamentFormat.Grupos, TournamentStatus.EnCurso, other, a, b, c, d);
        groups.GroupCount = 2;
        groups.QualifiersPerGroup = 1;
        var gt = groups.Teams.ToList();
        (gt[1].GroupIndex, gt[1].GroupPosition, gt[0].GroupIndex, gt[0].GroupPosition) = (0, 0, 0, 1); // grupo A = [B, A]
        (gt[2].GroupIndex, gt[2].GroupPosition, gt[3].GroupIndex, gt[3].GroupPosition) = (1, 0, 1, 1); // grupo B = [C, D]
        await db.SaveChangesAsync();

        Match Play(Tournament t, Team home, Team away, MatchStatus status = MatchStatus.Finalizado, MatchStage stage = MatchStage.Liga, int round = 1, int? group = null, int? slot = null, int days = 0)
        {
            var m = new Match { TournamentId = t.Id, Stage = stage, Round = round, Group = group, BracketSlot = slot, HomeId = home.Id, AwayId = away.Id, Date = Day.AddDays(days), Time = new(16, 0), Status = status, Notes = "nota privada" };
            foreach (var (team, side) in new[] { (home, MatchSide.Home), (away, MatchSide.Away) })
                foreach (var p in roster[team.Id]) m.Squads.Add(new MatchSquadEntry { PlayerId = p.Id, Side = side });
            db.Matches.Add(m);
            return m;
        }
        void Goal(Match m, Team team, Player p, MatchEventType type = MatchEventType.Gol, Player? assist = null) =>
            db.MatchEvents.Add(new MatchEvent { Match = m, Type = type, Minute = 10, TeamId = team.Id, PlayerId = p.Id, AssistPlayerId = assist?.Id, CreatedAt = DateTimeOffset.UtcNow });

        var striker = roster[a.Id][0];
        var m1 = Play(league, a, b, days: 0);
        Goal(m1, a, striker, assist: roster[a.Id][1]);
        Goal(m1, a, striker);
        db.MatchEvents.Add(new MatchEvent { Match = m1, Type = MatchEventType.Amarilla, Minute = 20, TeamId = b.Id, PlayerId = roster[b.Id][0].Id, CreatedAt = DateTimeOffset.UtcNow });
        var m2 = Play(league, b, c, days: 7);
        Goal(m2, b, roster[b.Id][0]);
        Goal(m2, c, roster[c.Id][0]);
        var m3 = Play(league, c, a, days: 14);
        Goal(m3, c, roster[c.Id][1], MatchEventType.Autogol);
        var m4 = Play(league, a, c, MatchStatus.Programado, days: 21);
        Goal(m4, a, striker); // no finalizado: no cuenta

        var secret = Play(draft, a, d, days: 1);
        for (var i = 0; i < 5; i++) Goal(secret, a, striker);

        Play(cup, a, d, MatchStatus.Programado, MatchStage.Eliminatoria, slot: 0);
        Play(cup, b, c, MatchStatus.Programado, MatchStage.Eliminatoria, slot: 1);
        var g1 = Play(groups, b, a, stage: MatchStage.Grupo, group: 0);
        Goal(g1, a, roster[a.Id][2]);
        Play(groups, c, d, stage: MatchStage.Grupo, group: 1);
        Play(groups, a, c, MatchStatus.Programado, MatchStage.Eliminatoria, round: 1, slot: 0);
        await db.SaveChangesAsync();

        // Transferencia posterior: el goleador ahora juega en Cóndores.
        striker.TeamId = c.Id;
        striker.Number = 9;
        await db.SaveChangesAsync();
        return new World(season.Id, league.Id, draft.Id, cup.Id, groups.Id, teams.Select(t => t.Id).ToArray(), striker.Id, roster[b.Id][0].Id);
    });

    private async Task<JsonElement> GetAsync(string url, string? token = null)
    {
        using var r = await SendAsync(HttpMethod.Get, url, token);
        Assert.Equal(HttpStatusCode.OK, r.StatusCode);
        return await Json(r);
    }

    [Fact]
    public async Task TablaDeLigaDesdeEventosDePartidosFinalizados()
    {
        var w = await WorldAsync();
        var rows = (await GetAsync($"/api/v1/tournaments/{w.League}/standings")).GetProperty("rows");
        // A: 2 PJ, 2 G (2-0, 1-0 por autogol), 6 pts; B: 1 E 1 P; C: 1 E 1 P, menos goles a favor que B por diferencia.
        Assert.Equal(w.Teams[0], rows[0].GetProperty("teamId").GetGuid());
        Assert.Equal((2, 2, 0, 0, 3, 0, 6), (rows[0].GetProperty("played").GetInt32(), rows[0].GetProperty("won").GetInt32(), rows[0].GetProperty("drawn").GetInt32(),
            rows[0].GetProperty("lost").GetInt32(), rows[0].GetProperty("goalsFor").GetInt32(), rows[0].GetProperty("goalsAgainst").GetInt32(), rows[0].GetProperty("points").GetInt32()));
        Assert.Equal(3, rows.GetArrayLength());
        Assert.False(rows[0].TryGetProperty("group", out _));
    }

    [Fact]
    public async Task TablaDeGruposConGrupoYLlavesYEliminacionSoloLlaves()
    {
        var w = await WorldAsync();
        var groups = await GetAsync($"/api/v1/tournaments/{w.Groups}/standings");
        var rows = groups.GetProperty("rows").EnumerateArray().Select(r => (r.GetProperty("teamId").GetGuid(), r.GetProperty("group").GetInt32())).ToList();
        Assert.Equal([(w.Teams[0], 0), (w.Teams[1], 0), (w.Teams[2], 1), (w.Teams[3], 1)], rows); // A ganó; C-D empatados por posición
        Assert.Equal(1, groups.GetProperty("rounds").GetArrayLength());

        var cup = await GetAsync($"/api/v1/tournaments/{w.Cup}/standings");
        Assert.Equal(0, cup.GetProperty("rows").GetArrayLength());
        var matches = cup.GetProperty("rounds")[0].GetProperty("matches");
        Assert.Equal([w.Teams[0], w.Teams[1]], matches.EnumerateArray().Select(m => m.GetProperty("homeId").GetGuid()));
        Assert.DoesNotContain("nota privada", cup.ToString(), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(null)]
    [InlineData(Role.Delegado)]
    [InlineData(Role.Arbitro)]
    [InlineData(Role.Publico)]
    public async Task TablaDeBorradorSoloConPermiso(Role? role)
    {
        var w = await WorldAsync();
        var token = role is null ? null : await TokenAsync(role.Value, role == Role.Delegado ? w.Teams[0] : null);
        using (var r = await SendAsync(HttpMethod.Get, $"/api/v1/tournaments/{w.Draft}/standings", token)) Assert.Equal(HttpStatusCode.NotFound, r.StatusCode);
        var staff = await TokenAsync(Role.Organizador);
        Assert.Equal(2, (await GetAsync($"/api/v1/tournaments/{w.Draft}/standings", staff)).GetProperty("rows").GetArrayLength());
    }

    [Theory]
    [InlineData(Role.Organizador)]
    [InlineData(Role.Admin)]
    public async Task EstadisticasAgregadasExcluyenBorradoresInclusoParaStaff(Role role)
    {
        var w = await WorldAsync();
        var token = await TokenAsync(role);
        var players = await GetAsync("/api/v1/stats/players", token);
        Assert.Equal(2, players.EnumerateArray().Single(p => p.GetProperty("playerId").GetGuid() == w.Striker).GetProperty("goals").GetInt32());
        var teams = await GetAsync("/api/v1/stats/teams", token);
        Assert.DoesNotContain(teams.EnumerateArray(), t => t.GetProperty("teamId").GetGuid() == w.Teams[3] && t.GetProperty("goalsAgainst").GetInt32() >= 5);
        var summary = await GetAsync("/api/v1/dashboard/summary", token);
        Assert.Equal((5, 6), (summary.GetProperty("matchesPlayed").GetInt32(), summary.GetProperty("goals").GetInt32())); // sin el 5-0 del borrador
        Assert.DoesNotContain("Secreta", summary.ToString(), StringComparison.Ordinal);
        Assert.Equal(0, (await GetAsync($"/api/v1/stats/players?tournamentId={w.Draft}", token)).GetArrayLength());
        Assert.Equal(0, (await GetAsync($"/api/v1/stats/teams?tournamentId={w.Draft}", token)).GetArrayLength());
    }

    [Fact]
    public async Task EstadisticasDeJugadoresConFiltrosYEquipoActual()
    {
        var w = await WorldAsync();
        var league = await GetAsync($"/api/v1/stats/players?tournamentId={w.League}");
        var top = league[0];
        Assert.Equal((w.Striker, 2, 2, 0), (top.GetProperty("playerId").GetGuid(), top.GetProperty("matches").GetInt32(), top.GetProperty("goals").GetInt32(), top.GetProperty("yellow").GetInt32()));
        Assert.Equal(1, league.EnumerateArray().Single(p => p.GetProperty("playerId").GetGuid() == w.Defender).GetProperty("yellow").GetInt32());
        // Autogol: no cuenta como gol del jugador.
        Assert.All(league.EnumerateArray(), p => Assert.True(p.GetProperty("goals").GetInt32() <= 2));

        // teamId = equipo actual: el goleador transferido aparece en Cóndores con su historial completo.
        var condores = await GetAsync($"/api/v1/stats/players?teamId={w.Teams[2]}");
        Assert.Equal(2, condores.EnumerateArray().Single(p => p.GetProperty("playerId").GetGuid() == w.Striker).GetProperty("goals").GetInt32());
        var aguilas = await GetAsync($"/api/v1/stats/players?teamId={w.Teams[0]}");
        Assert.DoesNotContain(aguilas.EnumerateArray(), p => p.GetProperty("playerId").GetGuid() == w.Striker);

        Assert.Equal(0, (await GetAsync($"/api/v1/stats/players?seasonId={Guid.NewGuid()}")).GetArrayLength());
        var season = await GetAsync($"/api/v1/stats/players?seasonId={w.Season}");
        Assert.Equal(league.GetArrayLength(), season.GetArrayLength()); // la temporada solo tiene la liga (el borrador no cuenta)
    }

    [Fact]
    public async Task RendimientoDeEquiposYResumen()
    {
        var w = await WorldAsync();
        var teams = await GetAsync($"/api/v1/stats/teams?tournamentId={w.League}");
        var a = teams.EnumerateArray().Single(t => t.GetProperty("teamId").GetGuid() == w.Teams[0]);
        Assert.Equal((2, 0, 0, 2, 100), (a.GetProperty("played").GetInt32(), a.GetProperty("yellow").GetInt32(), a.GetProperty("red").GetInt32(),
            a.GetProperty("cleanSheets").GetInt32(), a.GetProperty("winRate").GetInt32()));
        Assert.Equal(1, teams.EnumerateArray().Single(t => t.GetProperty("teamId").GetGuid() == w.Teams[1]).GetProperty("yellow").GetInt32());
        Assert.Equal(1, (await GetAsync($"/api/v1/stats/teams?teamId={w.Teams[0]}&tournamentId={w.League}")).GetArrayLength());

        var summary = await GetAsync("/api/v1/dashboard/summary");
        Assert.Equal((4, 4, 12, 3), (summary.GetProperty("teams").GetInt32(), summary.GetProperty("activeTeams").GetInt32(),
            summary.GetProperty("players").GetInt32(), summary.GetProperty("activeTournaments").GetInt32()));
    }

    [Fact]
    public async Task ErroresSinDetallesYSinDatosPrivados()
    {
        var w = await WorldAsync();
        using (var r = await SendAsync(HttpMethod.Get, $"/api/v1/tournaments/{Guid.NewGuid()}/standings")) Assert.Equal(HttpStatusCode.NotFound, r.StatusCode);
        foreach (var bad in new[] { "/api/v1/stats/players?teamId=abc", "/api/v1/stats/teams?seasonId=1%20OR%201=1", "/api/v1/tournaments/abc/standings" })
        {
            using var r = await SendAsync(HttpMethod.Get, bad);
            Assert.True(r.StatusCode is HttpStatusCode.BadRequest or HttpStatusCode.NotFound, bad);
            Assert.DoesNotContain("Exception", await r.Content.ReadAsStringAsync(), StringComparison.Ordinal);
        }
        foreach (var url in new[] { "/api/v1/stats/players", "/api/v1/stats/teams", "/api/v1/dashboard/summary", $"/api/v1/tournaments/{w.League}/standings" })
        {
            var body = (await GetAsync(url)).ToString();
            foreach (var secret in new[] { "birthDate", "2000-01-01", "nota privada", "email", "passwordHash" })
                Assert.DoesNotContain(secret, body, StringComparison.OrdinalIgnoreCase);
        }
    }
}
