using System.Net;
using System.Text.Json;
using CanchaPro.Domain;
using CanchaPro.Domain.Entities;
using Microsoft.EntityFrameworkCore;

namespace CanchaPro.Tests.Api;

/// <summary>Torneos: borradores ocultos, BFLA, validación, estados, inscripciones, grupos, calendario, historial.</summary>
public sealed class TournamentsTests : ApiTestBase
{
    private const string Url = "/api/v1/tournaments";

    private static object Body(Guid seasonId, string name = "Copa 2027", string format = "liga", int? groupCount = null, int? qualifiers = null,
        string start = "2027-03-01", string end = "2027-12-31") =>
        new { name, description = "", seasonId, format, startDate = start, endDate = end, groupCount, qualifiersPerGroup = qualifiers };

    private async Task<Guid> SeasonAsync(string org, string name = "Temporada 2027")
    {
        using var r = await SendAsync(HttpMethod.Post, "/api/v1/seasons", org, new { name, startDate = "2027-01-01", endDate = "2027-12-31", status = "planificada" });
        return (await Json(r)).GetProperty("id").GetGuid();
    }

    private async Task<Guid> TeamAsync(string org, string name)
    {
        using var r = await SendAsync(HttpMethod.Post, "/api/v1/teams", org, new { name, coach = "", description = "", color = "#fff", status = "activo" });
        return (await Json(r)).GetProperty("id").GetGuid();
    }

    private async Task<Guid> TournamentAsync(string org, Guid season, string format = "liga", int? groups = null, int? q = null, string name = "Copa 2027", string end = "2027-12-31")
    {
        using var r = await SendAsync(HttpMethod.Post, Url, org, Body(season, name, format, groups, q, end: end));
        Assert.Equal(HttpStatusCode.Created, r.StatusCode);
        return (await Json(r)).GetProperty("id").GetGuid();
    }

    private async Task<List<Guid>> EnrollAsync(string org, Guid tournament, int n)
    {
        var ids = new List<Guid>();
        for (var i = 0; i < n; i++)
        {
            var team = await TeamAsync(org, $"Equipo {Guid.NewGuid().ToString("N")[..8]}");
            using var r = await SendAsync(HttpMethod.Post, $"{Url}/{tournament}/teams", org, new { teamId = team });
            Assert.Equal(HttpStatusCode.OK, r.StatusCode);
            ids.Add(team);
        }
        return ids;
    }

    private Task<HttpResponseMessage> Status(string token, Guid id, string status, string? ifMatch = null) =>
        SendAsync(HttpMethod.Patch, $"{Url}/{id}/status", token, new { status }, ifMatch);

    [Theory]
    [InlineData(null)]
    [InlineData(Role.Delegado)]
    [InlineData(Role.Arbitro)]
    [InlineData(Role.Publico)]
    public async Task BorradorNoSeRevelaSinPermiso(Role? role)
    {
        var org = await TokenAsync(Role.Organizador);
        var season = await SeasonAsync(org);
        var draft = await TournamentAsync(org, season, name: "Secreto");
        var open = await TournamentAsync(org, season, name: "Abierto");
        using (await Status(org, open, "inscripciones")) { }
        var token = role is null ? null : await TokenAsync(role.Value, role == Role.Delegado ? Guid.NewGuid() : null);

        using var list = await SendAsync(HttpMethod.Get, $"{Url}?status=borrador", token);
        Assert.Equal(0, (await Json(list)).GetArrayLength());
        using var all = await SendAsync(HttpMethod.Get, Url, token);
        Assert.DoesNotContain("Secreto", await all.Content.ReadAsStringAsync(), StringComparison.Ordinal);
        using var one = await SendAsync(HttpMethod.Get, $"{Url}/{draft}", token);
        Assert.Equal(HttpStatusCode.NotFound, one.StatusCode);
        // Escrituras sobre el borrador o sobre un id inexistente: misma respuesta (no permite distinguir).
        foreach (var target in new[] { draft, Guid.NewGuid() })
        {
            using var w = await SendAsync(HttpMethod.Post, $"{Url}/{target}/schedule", token);
            Assert.Equal(token is null ? HttpStatusCode.Unauthorized : HttpStatusCode.Forbidden, w.StatusCode);
        }
        using var ok = await SendAsync(HttpMethod.Get, $"{Url}/{open}", token);
        Assert.Equal(HttpStatusCode.OK, ok.StatusCode);
    }

    [Fact]
    public async Task StaffVeBorradores()
    {
        var org = await TokenAsync(Role.Organizador);
        var id = await TournamentAsync(org, await SeasonAsync(org));
        using var r = await SendAsync(HttpMethod.Get, $"{Url}/{id}", org);
        Assert.Equal("borrador", (await Json(r)).GetProperty("status").GetString());
    }

    [Theory]
    [InlineData(Role.Delegado)]
    [InlineData(Role.Arbitro)]
    public async Task SinCompetitionManageEs403EnTodo(Role role)
    {
        var org = await TokenAsync(Role.Organizador);
        var season = await SeasonAsync(org);
        var id = await TournamentAsync(org, season);
        var team = await TeamAsync(org, "Equipo X");
        var token = await TokenAsync(role, role == Role.Delegado ? team : null);
        var calls = new (HttpMethod, string, object?)[]
        {
            (HttpMethod.Post, Url, Body(season, "Otro")),
            (HttpMethod.Put, $"{Url}/{id}", Body(season, "Hack")),
            (HttpMethod.Delete, $"{Url}/{id}", null),
            (HttpMethod.Patch, $"{Url}/{id}/status", new { status = "inscripciones" }),
            (HttpMethod.Post, $"{Url}/{id}/teams", new { teamId = team }),
            (HttpMethod.Delete, $"{Url}/{id}/teams/{team}", null),
            (HttpMethod.Put, $"{Url}/{id}/groups", new { groups = Array.Empty<Guid[]>() }),
            (HttpMethod.Post, $"{Url}/{id}/schedule", null),
        };
        foreach (var (m, u, b) in calls)
        {
            using var r = await SendAsync(m, u, token, b);
            Assert.Equal(HttpStatusCode.Forbidden, r.StatusCode);
        }
        await Api.WithDbAsync(async db =>
        {
            var t = await db.Tournaments.Include(x => x.Teams).SingleAsync();
            Assert.Equal(("Copa 2027", TournamentStatus.Borrador, 0), (t.Name, t.Status, t.Teams.Count));
            return 0;
        });
    }

    [Fact]
    public async Task Validaciones()
    {
        var org = await TokenAsync(Role.Organizador);
        var season = await SeasonAsync(org);
        await TournamentAsync(org, season, name: "Copa Otoño");
        using (var dup = await SendAsync(HttpMethod.Post, Url, org, Body(season, " copa otono ")))
            Assert.Equal("Ya existe un torneo con ese nombre en la temporada.", (await Json(dup)).GetProperty("errors").GetProperty("name")[0].GetString());
        var other = await SeasonAsync(org, "Temporada 2028");
        using (var ok = await SendAsync(HttpMethod.Post, Url, org, Body(other, "Copa Otoño"))) Assert.Equal(HttpStatusCode.Created, ok.StatusCode);
        using (var noSeason = await SendAsync(HttpMethod.Post, Url, org, Body(Guid.NewGuid(), "X")))
            Assert.True((await Json(noSeason)).GetProperty("errors").TryGetProperty("seasonId", out _));
        using (var g = await SendAsync(HttpMethod.Post, Url, org, Body(season, "G", "grupos", 9, 0)))
        {
            var e = (await Json(g)).GetProperty("errors");
            Assert.True(e.TryGetProperty("groupCount", out _) && e.TryGetProperty("qualifiersPerGroup", out _));
        }
        using (var dates = await SendAsync(HttpMethod.Post, Url, org, Body(season, "D", start: "2027-05-01", end: "2027-04-01")))
            Assert.True((await Json(dates)).GetProperty("errors").TryGetProperty("endDate", out _));
        using (var largo = await SendAsync(HttpMethod.Post, Url, org, Body(season, new string('x', 61)))) Assert.Equal(HttpStatusCode.BadRequest, largo.StatusCode);
    }

    [Fact]
    public async Task CamposCalculadosNoSeAceptanDelCliente()
    {
        var org = await TokenAsync(Role.Organizador);
        var season = await SeasonAsync(org);
        foreach (var extra in new[] { "\"status\":\"en-curso\"", "\"teamIds\":[]", "\"groups\":[]", $"\"id\":\"{Guid.NewGuid()}\"" })
        {
            using var r = await SendAsync(HttpMethod.Post, Url, org,
                $$"""{"name":"X","description":"","seasonId":"{{season}}","format":"liga","startDate":"2027-01-01","endDate":"2027-02-01",{{extra}}}""");
            Assert.Equal(HttpStatusCode.BadRequest, r.StatusCode);
        }
        Assert.False(await Api.WithDbAsync(db => db.Tournaments.AnyAsync()));
    }

    [Fact]
    public async Task TransicionesDeEstado()
    {
        var org = await TokenAsync(Role.Organizador);
        var id = await TournamentAsync(org, await SeasonAsync(org));
        using (var r = await Status(org, id, "finalizado")) Assert.Equal("Ese cambio de estado no está permitido.", (await Json(r)).GetProperty("title").GetString());
        using (var r = await Status(org, id, "en-curso"))
        {
            Assert.Equal((HttpStatusCode)422, r.StatusCode);
            Assert.Equal("La liga necesita al menos 2 equipos inscritos.", (await Json(r)).GetProperty("title").GetString());
        }
        await EnrollAsync(org, id, 2);
        using (var r = await Status(org, id, "en-curso")) Assert.Equal(HttpStatusCode.OK, r.StatusCode);
        using (var r = await SendAsync(HttpMethod.Post, $"{Url}/{id}/schedule", org)) Assert.Equal(HttpStatusCode.OK, r.StatusCode);
        using (var r = await Status(org, id, "finalizado")) Assert.Equal("Quedan 1 partido sin finalizar.".Replace("1 partido sin", "1 partido sin", StringComparison.Ordinal), (await Json(r)).GetProperty("title").GetString());
        await Api.WithDbAsync(db => db.Matches.ExecuteUpdateAsync(s => s.SetProperty(m => m.Status, MatchStatus.Finalizado)));
        using (var r = await Status(org, id, "finalizado")) Assert.Equal(HttpStatusCode.OK, r.StatusCode);
        using (var r = await Status(org, id, "en-curso")) Assert.Equal(HttpStatusCode.OK, r.StatusCode); // reabrir
        using (var r = await Status(org, id, "finalizado")) Assert.Equal(HttpStatusCode.OK, r.StatusCode);
        using (var r = await Status(org, id, "archivado")) Assert.Equal(HttpStatusCode.OK, r.StatusCode);
        Assert.Contains("tournament.status", await Api.WithDbAsync(db => db.AuditLogs.Select(a => a.Action).ToListAsync()));
    }

    [Fact]
    public async Task VolverABorradorConPartidosNoSePermite()
    {
        var org = await TokenAsync(Role.Organizador);
        var id = await TournamentAsync(org, await SeasonAsync(org), "eliminacion");
        await EnrollAsync(org, id, 2);
        using (await Status(org, id, "en-curso")) { }
        using (await SendAsync(HttpMethod.Post, $"{Url}/{id}/schedule", org)) { }
        await Api.WithDbAsync(db => db.Tournaments.ExecuteUpdateAsync(s => s.SetProperty(t => t.Status, TournamentStatus.Inscripciones)));
        using var r = await Status(org, id, "borrador");
        Assert.Equal("El torneo ya tiene partidos.", (await Json(r)).GetProperty("title").GetString());
    }

    [Fact]
    public async Task ArchivadoEsSoloLectura()
    {
        var org = await TokenAsync(Role.Organizador);
        var season = await SeasonAsync(org);
        var id = await TournamentAsync(org, season);
        var teams = await EnrollAsync(org, id, 2);
        await Api.WithDbAsync(db => db.Tournaments.ExecuteUpdateAsync(s => s.SetProperty(t => t.Status, TournamentStatus.Archivado)));

        using (var r = await SendAsync(HttpMethod.Put, $"{Url}/{id}", org, Body(season, "Nuevo nombre"))) Assert.Equal((HttpStatusCode)422, r.StatusCode);
        using (var r = await SendAsync(HttpMethod.Delete, $"{Url}/{id}", org)) Assert.Equal((HttpStatusCode)422, r.StatusCode);
        using (var r = await SendAsync(HttpMethod.Delete, $"{Url}/{id}/teams/{teams[0]}", org)) Assert.Equal((HttpStatusCode)422, r.StatusCode);
        using (var r = await SendAsync(HttpMethod.Post, $"{Url}/{id}/schedule", org)) Assert.Equal((HttpStatusCode)422, r.StatusCode);
        using (var r = await Status(org, id, "en-curso")) Assert.Equal((HttpStatusCode)422, r.StatusCode);
        using (var r = await Status(org, id, "finalizado")) Assert.Equal(HttpStatusCode.OK, r.StatusCode);
        Assert.Equal("Copa 2027", await Api.WithDbAsync(db => db.Tournaments.Select(t => t.Name).SingleAsync()));
    }

    [Fact]
    public async Task IfMatchDesactualizadoEs409()
    {
        var org = await TokenAsync(Role.Organizador);
        var season = await SeasonAsync(org);
        using var c = await SendAsync(HttpMethod.Post, Url, org, Body(season));
        var j = await Json(c);
        var (id, v) = (j.GetProperty("id").GetGuid(), j.GetProperty("version").GetString());
        using (var a = await SendAsync(HttpMethod.Put, $"{Url}/{id}", org, Body(season, "Uno"), $"\"{v}\"")) Assert.Equal(HttpStatusCode.OK, a.StatusCode);
        using (var b = await Status(org, id, "inscripciones", $"\"{v}\"")) Assert.Equal(HttpStatusCode.Conflict, b.StatusCode);
        Assert.Equal(TournamentStatus.Borrador, await Api.WithDbAsync(db => db.Tournaments.Select(t => t.Status).SingleAsync()));
    }

    [Fact]
    public async Task Inscripciones()
    {
        var org = await TokenAsync(Role.Organizador);
        var id = await TournamentAsync(org, await SeasonAsync(org));
        var teams = await EnrollAsync(org, id, 1);
        using (var r = await SendAsync(HttpMethod.Post, $"{Url}/{id}/teams", org, new { teamId = teams[0] })) Assert.Equal(HttpStatusCode.Conflict, r.StatusCode);
        using (var r = await SendAsync(HttpMethod.Post, $"{Url}/{id}/teams", org, new { teamId = Guid.NewGuid() })) Assert.Equal(HttpStatusCode.BadRequest, r.StatusCode);
        foreach (var status in new[] { "inactivo", "suspendido" })
        {
            var t = await TeamAsync(org, "Equipo " + status);
            await Api.WithDbAsync(db => db.Teams.Where(x => x.Id == t).ExecuteUpdateAsync(s => s.SetProperty(x => x.Status, status == "inactivo" ? TeamStatus.Inactivo : TeamStatus.Suspendido)));
            using var r = await SendAsync(HttpMethod.Post, $"{Url}/{id}/teams", org, new { teamId = t });
            Assert.Equal("Solo se pueden inscribir equipos activos.", (await Json(r)).GetProperty("errors").GetProperty("teamId")[0].GetString());
        }
        using (var r = await SendAsync(HttpMethod.Delete, $"{Url}/{id}/teams/{Guid.NewGuid()}", org)) Assert.Equal((HttpStatusCode)422, r.StatusCode);
        using (var r = await SendAsync(HttpMethod.Delete, $"{Url}/{id}/teams/{teams[0]}", org))
            Assert.Equal(0, (await Json(r)).GetProperty("teamIds").GetArrayLength());
    }

    [Fact]
    public async Task OrdenDeInscripcionSeConservaYNoSeRetiraConPartidos()
    {
        var org = await TokenAsync(Role.Organizador);
        var id = await TournamentAsync(org, await SeasonAsync(org), "eliminacion");
        var teams = await EnrollAsync(org, id, 4);
        using (var r = await SendAsync(HttpMethod.Get, $"{Url}/{id}", org))
            Assert.Equal(teams, (await Json(r)).GetProperty("teamIds").EnumerateArray().Select(x => x.GetGuid()).ToList());
        // Retirar el segundo y volver a inscribirlo ⇒ pasa al final.
        using (await SendAsync(HttpMethod.Delete, $"{Url}/{id}/teams/{teams[1]}", org)) { }
        using (var r = await SendAsync(HttpMethod.Post, $"{Url}/{id}/teams", org, new { teamId = teams[1] }))
            Assert.Equal([teams[0], teams[2], teams[3], teams[1]], (await Json(r)).GetProperty("teamIds").EnumerateArray().Select(x => x.GetGuid()).ToList());

        using (await Status(org, id, "en-curso")) { }
        using (var r = await SendAsync(HttpMethod.Post, $"{Url}/{id}/schedule", org))
        {
            var created = (await Json(r)).GetProperty("created");
            // Siembra por orden de inscripción: 1.º vs último.
            Assert.Equal((teams[0], teams[1]), (created[0].GetProperty("homeId").GetGuid(), created[0].GetProperty("awayId").GetGuid()));
            Assert.Equal("16:00", created[0].GetProperty("time").GetString());
            Assert.Equal("programado", created[0].GetProperty("status").GetString());
        }
        await Api.WithDbAsync(db => db.Tournaments.ExecuteUpdateAsync(s => s.SetProperty(t => t.Status, TournamentStatus.Inscripciones)));
        using var w = await SendAsync(HttpMethod.Delete, $"{Url}/{id}/teams/{teams[0]}", org);
        Assert.Equal(HttpStatusCode.Conflict, w.StatusCode);
    }

    [Fact]
    public async Task GruposConservanSuOrdenPropioIndependienteDeLaInscripcion()
    {
        var org = await TokenAsync(Role.Organizador);
        var id = await TournamentAsync(org, await SeasonAsync(org), "grupos", 2, 1);
        var t = await EnrollAsync(org, id, 4); // inscripción: 0,1,2,3
        var groups = new[] { new[] { t[3], t[0] }, new[] { t[2], t[1] } }; // orden de grupo distinto
        using (var r = await SendAsync(HttpMethod.Put, $"{Url}/{id}/groups", org, new { groups }))
        {
            var j = await Json(r);
            Assert.Equal(t, j.GetProperty("teamIds").EnumerateArray().Select(x => x.GetGuid()).ToList());
            Assert.Equal([t[3], t[0]], j.GetProperty("groups")[0].EnumerateArray().Select(x => x.GetGuid()).ToList());
        }
        // Reordenar dentro del grupo (índice único sin choques).
        using (var r = await SendAsync(HttpMethod.Put, $"{Url}/{id}/groups", org, new { groups = new[] { new[] { t[0], t[3] }, new[] { t[1], t[2] } } }))
            Assert.Equal(t[0], (await Json(r)).GetProperty("groups")[0][0].GetGuid());

        foreach (var (bad, msg) in new (Guid[][], string)[]
                 {
                     ([[t[0], t[1], t[2], t[3]]], "Asigna los equipos a 2 grupos."),
                     ([[t[0], t[0]], [t[1], t[2]]], "Cada equipo inscrito debe estar en un solo grupo."),
                     ([[t[0], Guid.NewGuid()], [t[1], t[2]]], "Hay equipos que no están inscritos."),
                     ([[t[0]], [t[1], t[2], t[3]]], "Cada grupo necesita al menos 2 equipos."),
                 })
        {
            using var r = await SendAsync(HttpMethod.Put, $"{Url}/{id}/groups", org, new { groups = bad });
            Assert.Equal(msg, (await Json(r)).GetProperty("title").GetString());
        }

        using (await Status(org, id, "en-curso")) { }
        using (var r = await SendAsync(HttpMethod.Post, $"{Url}/{id}/schedule", org))
        {
            var created = (await Json(r)).GetProperty("created");
            Assert.Equal(2, created.GetArrayLength()); // 1 partido por grupo de 2
            Assert.Equal((t[0], t[3], 0), (created[0].GetProperty("homeId").GetGuid(), created[0].GetProperty("awayId").GetGuid(), created[0].GetProperty("group").GetInt32()));
        }
        using var locked = await SendAsync(HttpMethod.Put, $"{Url}/{id}/groups", org, new { groups });
        Assert.Equal((HttpStatusCode)422, locked.StatusCode);
    }

    [Fact]
    public async Task CalendarioDeLigaEsIdempotente()
    {
        var org = await TokenAsync(Role.Organizador);
        var id = await TournamentAsync(org, await SeasonAsync(org));
        using (var r = await SendAsync(HttpMethod.Post, $"{Url}/{id}/schedule", org))
            Assert.Equal("Activa el torneo antes de generar el calendario.", (await Json(r)).GetProperty("title").GetString());
        await EnrollAsync(org, id, 5);
        using (await Status(org, id, "en-curso")) { }
        using (var r = await SendAsync(HttpMethod.Post, $"{Url}/{id}/schedule", org)) Assert.Equal(10, (await Json(r)).GetProperty("created").GetArrayLength());
        using (var again = await SendAsync(HttpMethod.Post, $"{Url}/{id}/schedule", org))
        {
            Assert.Equal(HttpStatusCode.Conflict, again.StatusCode);
            Assert.Equal("El calendario de liga ya existe.", (await Json(again)).GetProperty("title").GetString());
        }
        Assert.Equal(10, await Api.WithDbAsync(db => db.Matches.CountAsync()));
        Assert.Equal(1, await Api.WithDbAsync(db => db.AuditLogs.CountAsync(a => a.Action == "tournament.schedule")));
    }

    [Fact]
    public async Task CalendarioQueExcedeLasFechasNoCreaNada()
    {
        var org = await TokenAsync(Role.Organizador);
        var id = await TournamentAsync(org, await SeasonAsync(org), end: "2027-03-10");
        await EnrollAsync(org, id, 4);
        using (await Status(org, id, "en-curso")) { }
        using var r = await SendAsync(HttpMethod.Post, $"{Url}/{id}/schedule", org);
        Assert.Equal((HttpStatusCode)422, r.StatusCode);
        Assert.Contains("Amplía las fechas", (await Json(r)).GetProperty("title").GetString(), StringComparison.Ordinal);
        Assert.Equal(0, await Api.WithDbAsync(db => db.Matches.CountAsync()));
    }

    [Fact]
    public async Task FormatoBloqueadoConTorneoActivo()
    {
        var org = await TokenAsync(Role.Organizador);
        var season = await SeasonAsync(org);
        var id = await TournamentAsync(org, season);
        await EnrollAsync(org, id, 2);
        using (await Status(org, id, "en-curso")) { }
        using (var r = await SendAsync(HttpMethod.Put, $"{Url}/{id}", org, Body(season, "Copa 2027", "eliminacion")))
            Assert.True((await Json(r)).GetProperty("errors").TryGetProperty("format", out _));
        using var ok = await SendAsync(HttpMethod.Put, $"{Url}/{id}", org, Body(season, "Copa renombrada"));
        Assert.Equal(HttpStatusCode.OK, ok.StatusCode);
    }

    [Theory]
    [InlineData("jugado")]
    [InlineData("evento")]
    [InlineData("sancion")]
    public async Task TorneoConHistorialNoSeEliminaYSeArchiva(string history)
    {
        var org = await TokenAsync(Role.Organizador);
        var id = await TournamentAsync(org, await SeasonAsync(org), "eliminacion");
        var teams = await EnrollAsync(org, id, 2);
        using (await Status(org, id, "en-curso")) { }
        using (await SendAsync(HttpMethod.Post, $"{Url}/{id}/schedule", org)) { }
        await Api.WithDbAsync(async db =>
        {
            var m = await db.Matches.SingleAsync();
            var p = new Player { FirstName = "A", LastName = "B", TeamId = teams[0], Number = 9 };
            db.Players.Add(p);
            if (history == "jugado") m.Status = MatchStatus.Finalizado;
            await db.SaveChangesAsync();
            if (history == "evento") db.MatchEvents.Add(new MatchEvent { MatchId = m.Id, Type = MatchEventType.Gol, Minute = 1, TeamId = teams[0], PlayerId = p.Id });
            if (history == "sancion") db.Sanctions.Add(new Sanction { PlayerId = p.Id, TeamId = teams[0], TournamentId = id, Matches = 1, Reason = "Roja", Date = new(2027, 3, 1) });
            return await db.SaveChangesAsync();
        });
        using (var r = await SendAsync(HttpMethod.Delete, $"{Url}/{id}", org))
        {
            Assert.Equal(HttpStatusCode.Conflict, r.StatusCode);
            Assert.Contains("archívalo", (await Json(r)).GetProperty("title").GetString(), StringComparison.Ordinal);
        }
        await Api.WithDbAsync(async db =>
        {
            Assert.True(await db.Tournaments.AnyAsync());
            Assert.Equal(1, await db.Matches.CountAsync());
            Assert.Equal(2, await db.TournamentTeams.CountAsync());
            return 0;
        });
    }

    [Fact]
    public async Task TorneoSinHistorialSeEliminaSinTocarOtros()
    {
        var org = await TokenAsync(Role.Organizador);
        var season = await SeasonAsync(org);
        var a = await TournamentAsync(org, season, "eliminacion", name: "A");
        var b = await TournamentAsync(org, season, "eliminacion", name: "B");
        foreach (var t in new[] { a, b })
        {
            await EnrollAsync(org, t, 2);
            using (await Status(org, t, "en-curso")) { }
            using (await SendAsync(HttpMethod.Post, $"{Url}/{t}/schedule", org)) { }
        }
        await Api.WithDbAsync(async db =>
        {
            var m = await db.Matches.FirstAsync(x => x.TournamentId == a);
            var p = new Player { FirstName = "A", LastName = "B", TeamId = m.HomeId, Number = 9 };
            db.Players.Add(p);
            await db.SaveChangesAsync();
            db.MatchSquads.Add(new MatchSquadEntry { MatchId = m.Id, PlayerId = p.Id, Side = MatchSide.Home });
            return await db.SaveChangesAsync();
        });
        using (var r = await SendAsync(HttpMethod.Delete, $"{Url}/{a}", org)) Assert.Equal(HttpStatusCode.NoContent, r.StatusCode);
        await Api.WithDbAsync(async db =>
        {
            Assert.Equal(b, await db.Tournaments.Select(t => t.Id).SingleAsync());
            Assert.Equal(1, await db.Matches.CountAsync());
            Assert.Equal(2, await db.TournamentTeams.CountAsync());
            Assert.Equal(0, await db.MatchSquads.CountAsync());
            Assert.Equal(4, await db.Teams.CountAsync()); // los equipos no se tocan (2 por torneo)
            Assert.Equal(1, await db.Players.CountAsync());
            return 0;
        });
        // La temporada sigue protegida mientras tenga torneos.
        using var s = await SendAsync(HttpMethod.Delete, $"/api/v1/seasons/{season}", org);
        Assert.Equal(HttpStatusCode.Conflict, s.StatusCode);
        _ = JsonSerializer.Serialize(new { a, b });
    }

    [Theory]
    [InlineData("orden-duplicado")]
    [InlineData("orden-negativo")]
    [InlineData("grupo-sin-posicion")]
    [InlineData("posicion-sin-grupo")]
    [InlineData("grupo-fuera-de-rango")]
    [InlineData("posicion-duplicada")]
    public async Task LaBaseRespaldaLasRestriccionesDeOrden(string caso)
    {
        var org = await TokenAsync(Role.Organizador);
        var id = await TournamentAsync(org, await SeasonAsync(org), "grupos", 2, 1);
        var t = await EnrollAsync(org, id, 2); // EnrollOrder 0 y 1, sin grupo
        var ex = await Record.ExceptionAsync(() => Api.WithDbAsync(async db =>
        {
            var rows = await db.TournamentTeams.Where(x => x.TournamentId == id).OrderBy(x => x.EnrollOrder).ToListAsync();
            switch (caso)
            {
                case "orden-duplicado": rows[1].EnrollOrder = 0; break;
                case "orden-negativo": rows[0].EnrollOrder = -1; break;
                case "grupo-sin-posicion": rows[0].GroupIndex = 0; break;
                case "posicion-sin-grupo": rows[0].GroupPosition = 0; break;
                case "grupo-fuera-de-rango": (rows[0].GroupIndex, rows[0].GroupPosition) = (8, 0); break;
                default: (rows[0].GroupIndex, rows[0].GroupPosition, rows[1].GroupIndex, rows[1].GroupPosition) = (0, 0, 0, 0); break;
            }
            return await db.SaveChangesAsync();
        }));
        Assert.IsType<DbUpdateException>(ex);
        // Sin grupo, varias filas con GroupIndex/GroupPosition NULL no chocan (índice filtrado).
        Assert.Equal(2, await Api.WithDbAsync(db => db.TournamentTeams.CountAsync(x => x.GroupIndex == null)));
        _ = t;
    }

    [Fact]
    public async Task EquipoInscritoSinPartidosSigueEliminable()
    {
        var org = await TokenAsync(Role.Organizador);
        var id = await TournamentAsync(org, await SeasonAsync(org));
        var teams = await EnrollAsync(org, id, 1);
        using (var r = await SendAsync(HttpMethod.Delete, $"/api/v1/teams/{teams[0]}", org)) Assert.Equal(HttpStatusCode.NoContent, r.StatusCode);
        using var t = await SendAsync(HttpMethod.Get, $"{Url}/{id}", org);
        Assert.Equal(0, (await Json(t)).GetProperty("teamIds").GetArrayLength());
    }

    [Fact]
    public async Task EliminarTorneoPreferidoLimpiaSoloEsaPreferencia()
    {
        var org = await TokenAsync(Role.Organizador);
        var season = await SeasonAsync(org);
        var deleted = await TournamentAsync(org, season, name: "Se elimina");
        var kept = await TournamentAsync(org, season, name: "Se conserva");
        var fan = await TokenAsync(Role.Publico);
        using (var r = await Status(org, kept, "inscripciones")) Assert.Equal(HttpStatusCode.OK, r.StatusCode); // visible para el público
        using (var r = await SendAsync(HttpMethod.Put, "/api/v1/me/profile", org, new { name = "Org", preferences = new { defaultTournamentId = deleted } })) Assert.Equal(HttpStatusCode.OK, r.StatusCode);
        using (var r = await SendAsync(HttpMethod.Put, "/api/v1/me/profile", fan, new { name = "Fan", preferences = new { defaultTournamentId = kept } })) Assert.Equal(HttpStatusCode.OK, r.StatusCode);

        using (var r = await SendAsync(HttpMethod.Delete, $"{Url}/{deleted}", org)) Assert.Equal(HttpStatusCode.NoContent, r.StatusCode);
        using (var me = await SendAsync(HttpMethod.Get, "/api/v1/auth/me", org))
            Assert.False((await Json(me)).GetProperty("preferences").TryGetProperty("defaultTournamentId", out _));
        using (var me = await SendAsync(HttpMethod.Get, "/api/v1/auth/me", fan))
            Assert.Equal(kept, (await Json(me)).GetProperty("preferences").GetProperty("defaultTournamentId").GetGuid());
        Assert.False(await Api.WithDbAsync(db => db.Users.AnyAsync(u => u.DefaultTournamentId == deleted)));
        // Elegir un torneo ya eliminado es un error de validación, no un 500.
        using var stale = await SendAsync(HttpMethod.Put, "/api/v1/me/profile", fan, new { name = "Fan", preferences = new { defaultTournamentId = deleted } });
        Assert.Equal(HttpStatusCode.BadRequest, stale.StatusCode);
    }
}
