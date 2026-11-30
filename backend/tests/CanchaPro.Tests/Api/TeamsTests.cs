using System.Net;
using CanchaPro.Domain;
using CanchaPro.Domain.Entities;
using Microsoft.EntityFrameworkCore;

namespace CanchaPro.Tests.Api;

/// <summary>Equipos: BOLA/BFLA (delegado propio vs ajeno), validación, código corto, concurrencia y borrado en cascada.</summary>
public sealed class TeamsTests : ApiTestBase
{
    private const string Url = "/api/v1/teams";

    private static object Body(string name = "Halcones del Sur", string status = "activo", string color = "#35E66B", string? crestUrl = null, string coach = "Ana Pérez") =>
        new { name, coach, description = "Equipo de prueba", color, crestUrl, status };

    private async Task<(Guid Id, string Version)> CreateAsync(string token, string name = "Halcones del Sur")
    {
        using var res = await SendAsync(HttpMethod.Post, Url, token, Body(name));
        Assert.Equal(HttpStatusCode.Created, res.StatusCode);
        var json = await Json(res);
        return (json.GetProperty("id").GetGuid(), json.GetProperty("version").GetString()!);
    }

    [Fact]
    public async Task OrganizadorCreaConCodigoCortoYFechaDelServidor()
    {
        var org = await TokenAsync(Role.Organizador);
        using var res = await SendAsync(HttpMethod.Post, Url, org, Body("Club Deportivo Los Andes"));
        Assert.Equal(HttpStatusCode.Created, res.StatusCode);
        Assert.NotNull(res.Headers.Location);
        var json = await Json(res);
        Assert.Equal("DLA", json.GetProperty("short").GetString()); // "Club" se omite, igual que el frontend
        Assert.True(json.TryGetProperty("createdAt", out _));
        Assert.False(json.TryGetProperty("crestUrl", out _)); // null se omite
    }

    [Theory]
    [InlineData("Halcón", "HAL")]
    [InlineData("FC Ñuble Unido", "NU" + "X")]
    [InlineData("Real Club de Fútbol Ñandú", "RFN")]
    [InlineData("a1", "A1X")]
    public void CodigoCortoIgualAlFrontend(string name, string expected) =>
        Assert.Equal(expected, CanchaPro.Application.Teams.TeamRules.ShortCode(name));

    [Fact]
    public async Task LecturaPublicaConFiltros()
    {
        var org = await TokenAsync(Role.Organizador);
        await CreateAsync(org, "Zorros");
        var (id, _) = await CreateAsync(org, "Águilas");
        using (var put = await SendAsync(HttpMethod.Put, $"{Url}/{id}", org, Body("Águilas", status: "suspendido"))) Assert.Equal(HttpStatusCode.OK, put.StatusCode);

        using var all = await SendAsync(HttpMethod.Get, Url);
        Assert.Equal(2, (await Json(all)).GetArrayLength());
        using var byStatus = await SendAsync(HttpMethod.Get, $"{Url}?status=suspendido");
        Assert.Equal("Águilas", (await Json(byStatus))[0].GetProperty("name").GetString());
        using var byQ = await SendAsync(HttpMethod.Get, $"{Url}?q=aguila");
        Assert.Equal(1, (await Json(byQ)).GetArrayLength());
        using var badStatus = await SendAsync(HttpMethod.Get, $"{Url}?status=borrado");
        Assert.Equal(HttpStatusCode.BadRequest, badStatus.StatusCode);
        using var one = await SendAsync(HttpMethod.Get, $"{Url}/{id}");
        Assert.Equal(HttpStatusCode.OK, one.StatusCode);
        Assert.NotNull(one.Headers.ETag);
        using var missing = await SendAsync(HttpMethod.Get, $"{Url}/{Guid.NewGuid()}");
        Assert.Equal(HttpStatusCode.NotFound, missing.StatusCode);
    }

    [Fact]
    public async Task SinSesionEs401()
    {
        using var res = await SendAsync(HttpMethod.Post, Url, null, Body());
        Assert.Equal(HttpStatusCode.Unauthorized, res.StatusCode);
    }

    [Theory]
    [InlineData(Role.Delegado)]
    [InlineData(Role.Arbitro)]
    [InlineData(Role.Publico)]
    public async Task SoloStaffCreaYElimina(Role role)
    {
        var org = await TokenAsync(Role.Organizador);
        var (id, _) = await CreateAsync(org);
        var token = await TokenAsync(role, role == Role.Delegado ? id : null);
        using (var post = await SendAsync(HttpMethod.Post, Url, token, Body("Otro Equipo"))) Assert.Equal(HttpStatusCode.Forbidden, post.StatusCode);
        // Ni siquiera el delegado puede eliminar su propio equipo.
        using (var del = await SendAsync(HttpMethod.Delete, $"{Url}/{id}", token)) Assert.Equal(HttpStatusCode.Forbidden, del.StatusCode);
        Assert.Equal(1, await Api.WithDbAsync(db => db.Teams.CountAsync()));
    }

    [Fact]
    public async Task DelegadoEditaSoloSuEquipo()
    {
        var org = await TokenAsync(Role.Organizador);
        var (own, _) = await CreateAsync(org, "Propio FC");
        var (other, _) = await CreateAsync(org, "Ajeno FC");
        var delegado = await TokenAsync(Role.Delegado, own);

        using (var ok = await SendAsync(HttpMethod.Put, $"{Url}/{own}", delegado, Body("Propio FC", coach: "Nuevo DT")))
            Assert.Equal(HttpStatusCode.OK, ok.StatusCode);
        // BOLA: otro equipo existente o inexistente ⇒ 403, sin cambios.
        using (var bola = await SendAsync(HttpMethod.Put, $"{Url}/{other}", delegado, Body("Ajeno FC", coach: "Intruso")))
            Assert.Equal(HttpStatusCode.Forbidden, bola.StatusCode);
        using (var ghost = await SendAsync(HttpMethod.Put, $"{Url}/{Guid.NewGuid()}", delegado, Body("Fantasma")))
            Assert.Equal(HttpStatusCode.Forbidden, ghost.StatusCode);
        Assert.Equal("Ana Pérez", await Api.WithDbAsync(db => db.Teams.Where(t => t.Id == other).Select(t => t.Coach).SingleAsync()));
    }

    [Fact]
    public async Task DelegadoNoCambiaElEstadoDeSuEquipo()
    {
        var org = await TokenAsync(Role.Organizador);
        var (own, _) = await CreateAsync(org);
        using (var s = await SendAsync(HttpMethod.Put, $"{Url}/{own}", org, Body(status: "suspendido"))) Assert.Equal(HttpStatusCode.OK, s.StatusCode);
        var delegado = await TokenAsync(Role.Delegado, own);
        using var res = await SendAsync(HttpMethod.Put, $"{Url}/{own}", delegado, Body(status: "activo"));
        Assert.Equal(HttpStatusCode.Forbidden, res.StatusCode);
        Assert.Equal(TeamStatus.Suspendido, await Api.WithDbAsync(db => db.Teams.Select(t => t.Status).SingleAsync()));
    }

    [Fact]
    public async Task DelegadoDesactivadoOSinEquipoNoEdita()
    {
        var org = await TokenAsync(Role.Organizador);
        var (id, _) = await CreateAsync(org);
        var sinEquipo = await TokenAsync(Role.Delegado);
        using (var r1 = await SendAsync(HttpMethod.Put, $"{Url}/{id}", sinEquipo, Body(coach: "X"))) Assert.Equal(HttpStatusCode.Forbidden, r1.StatusCode);

        var delegado = await TokenAsync(Role.Delegado, id);
        await Api.WithDbAsync(db => db.Users.Where(u => u.TeamId == id).ExecuteUpdateAsync(s => s.SetProperty(u => u.Active, false)));
        using (var r2 = await SendAsync(HttpMethod.Put, $"{Url}/{id}", delegado, Body(coach: "X"))) Assert.Equal(HttpStatusCode.Unauthorized, r2.StatusCode);

        // Cambio de equipo en la BD: el permiso sigue al equipo actual, no al del token.
        var movido = await TokenAsync(Role.Delegado, id);
        var (otro, _) = await CreateAsync(org, "Otro Club");
        await Api.WithDbAsync(db => db.Users.Where(u => u.TeamId == id && u.Active).ExecuteUpdateAsync(s => s.SetProperty(u => u.TeamId, otro)));
        using (var r3 = await SendAsync(HttpMethod.Put, $"{Url}/{id}", movido, Body(coach: "X"))) Assert.Equal(HttpStatusCode.Forbidden, r3.StatusCode);
        Assert.Equal("Ana Pérez", await Api.WithDbAsync(db => db.Teams.Where(t => t.Id == id).Select(t => t.Coach).SingleAsync()));
    }

    [Fact]
    public async Task AsignacionMasivaRechazada()
    {
        var org = await TokenAsync(Role.Organizador);
        foreach (var extra in new[] { "\"id\":\"00000000-0000-0000-0000-000000000001\"", "\"short\":\"HAX\"", "\"createdAt\":\"2000-01-01\"", "\"version\":\"AAAA\"" })
        {
            using var res = await SendAsync(HttpMethod.Post, Url, org,
                $$"""{"name":"Equipo X","coach":"","description":"","color":"#fff","status":"activo",{{extra}}}""");
            Assert.Equal(HttpStatusCode.BadRequest, res.StatusCode);
        }
        Assert.False(await Api.WithDbAsync(db => db.Teams.AnyAsync()));
    }

    [Theory]
    [InlineData("ab", "#fff", null, "name")]
    [InlineData("Equipo", "red;background:url(x)", null, "color")]
    [InlineData("Equipo", "#fff", "javascript:alert(1)", "crestUrl")]
    [InlineData("Equipo", "#fff", "data:image/png;base64,AAAA", "crestUrl")]
    [InlineData("Equipo", "#fff", "https://user:pw@evil.test/x.png", "crestUrl")]
    public async Task Validaciones(string name, string color, string? crest, string field)
    {
        var org = await TokenAsync(Role.Organizador);
        using var res = await SendAsync(HttpMethod.Post, Url, org, Body(name, color: color, crestUrl: crest));
        Assert.Equal(HttpStatusCode.BadRequest, res.StatusCode);
        Assert.True((await Json(res)).GetProperty("errors").TryGetProperty(field, out _));
    }

    [Fact]
    public async Task ColoresYEscudoValidosYLongitudes()
    {
        var org = await TokenAsync(Role.Organizador);
        using (var ok = await SendAsync(HttpMethod.Post, Url, org, Body("Equipo Uno", color: "oklch(0.82 0.21 147)", crestUrl: "https://cdn.test/escudo.png")))
            Assert.Equal(HttpStatusCode.Created, ok.StatusCode);
        using var largo = await SendAsync(HttpMethod.Post, Url, org, new { name = "Equipo Dos", coach = new string('x', 61), description = new string('y', 301), color = "#fff", status = "activo" });
        var errors = (await Json(largo)).GetProperty("errors");
        Assert.True(errors.TryGetProperty("coach", out _));
        Assert.True(errors.TryGetProperty("description", out _));
    }

    [Fact]
    public async Task NombreUnicoYCodigoSeRecalculaSoloSiCambiaElNombre()
    {
        var org = await TokenAsync(Role.Organizador);
        var (id, _) = await CreateAsync(org, "Halcón");
        using (var dup = await SendAsync(HttpMethod.Post, Url, org, Body(" HALCON "))) Assert.Equal(HttpStatusCode.BadRequest, dup.StatusCode);
        using (var same = await SendAsync(HttpMethod.Put, $"{Url}/{id}", org, Body("Halcón", coach: "Otro"))) Assert.Equal("HAL", (await Json(same)).GetProperty("short").GetString());
        using var renamed = await SendAsync(HttpMethod.Put, $"{Url}/{id}", org, Body("Pumas"));
        Assert.Equal("PUM", (await Json(renamed)).GetProperty("short").GetString());
    }

    [Fact]
    public async Task IfMatchDesactualizadoEs409()
    {
        var org = await TokenAsync(Role.Organizador);
        var (id, version) = await CreateAsync(org);
        using (var a = await SendAsync(HttpMethod.Put, $"{Url}/{id}", org, Body(coach: "Uno"), $"\"{version}\"")) Assert.Equal(HttpStatusCode.OK, a.StatusCode);
        using var b = await SendAsync(HttpMethod.Put, $"{Url}/{id}", org, Body(coach: "Dos"), $"\"{version}\"");
        Assert.Equal(HttpStatusCode.Conflict, b.StatusCode);
        Assert.Equal("Uno", await Api.WithDbAsync(db => db.Teams.Select(t => t.Coach).SingleAsync()));
    }

    [Theory]
    [InlineData("evento")]
    [InlineData("partido-jugado")]
    [InlineData("sancion")]
    [InlineData("multa-jugador")]
    [InlineData("multa-equipo")]
    public async Task EquipoConHistorialNoSeEliminaYSeArchiva(string history)
    {
        var admin = await TokenAsync(Role.Admin);
        var (teamA, _) = await CreateAsync(admin, "Equipo A");
        var (teamB, _) = await CreateAsync(admin, "Equipo B");
        await Api.WithDbAsync(async db =>
        {
            var season = new Season { Name = "T", StartDate = new(2027, 1, 1), EndDate = new(2027, 12, 1) };
            var tour = new Tournament { Name = "Copa", Season = season, StartDate = new(2027, 1, 1), EndDate = new(2027, 2, 1) };
            var pa = new Player { FirstName = "A", LastName = "A", TeamId = teamA, Number = 9 };
            var ab = new Match { Tournament = tour, HomeId = teamA, AwayId = teamB, Date = new(2027, 1, 5),
                Status = history == "partido-jugado" ? MatchStatus.Finalizado : MatchStatus.Programado };
            db.AddRange(season, tour, pa, ab);
            await db.SaveChangesAsync();
            if (history == "evento") db.MatchEvents.Add(new MatchEvent { MatchId = ab.Id, Type = MatchEventType.Gol, Minute = 3, TeamId = teamA, PlayerId = pa.Id });
            if (history == "sancion") db.Sanctions.Add(new Sanction { PlayerId = pa.Id, TeamId = teamA, TournamentId = tour.Id, Matches = 1, Reason = "Roja", Date = new(2027, 1, 5) });
            if (history == "multa-jugador") db.Fines.Add(new Fine { PlayerId = pa.Id, Amount = 500, Reason = "Atraso", Date = new(2027, 1, 5) });
            if (history == "multa-equipo") db.Fines.Add(new Fine { TeamId = teamA, Amount = 500, Reason = "Atraso", Date = new(2027, 1, 5) });
            return await db.SaveChangesAsync();
        });

        using (var res = await SendAsync(HttpMethod.Delete, $"{Url}/{teamA}", admin))
        {
            Assert.Equal(HttpStatusCode.Conflict, res.StatusCode);
            Assert.Contains("inactivo", (await Json(res)).GetProperty("title").GetString(), StringComparison.Ordinal);
        }
        await Api.WithDbAsync(async db =>
        {
            Assert.True(await db.Teams.AnyAsync(t => t.Id == teamA));
            Assert.Equal(1, await db.Players.CountAsync());
            Assert.Equal(1, await db.Matches.CountAsync());
            return 0;
        });
        // Archivar = estado inactivo; el historial se conserva.
        using var archive = await SendAsync(HttpMethod.Put, $"{Url}/{teamA}", admin, Body("Equipo A", status: "inactivo"));
        Assert.Equal(HttpStatusCode.OK, archive.StatusCode);
    }

    [Fact]
    public async Task EquipoSinHistorialSeEliminaSinTocarOtros()
    {
        var admin = await TokenAsync(Role.Admin);
        var (teamA, _) = await CreateAsync(admin, "Equipo A");
        var (teamB, _) = await CreateAsync(admin, "Equipo B");
        var (teamC, _) = await CreateAsync(admin, "Equipo C");
        _ = await TokenAsync(Role.Delegado, teamA);

        await Api.WithDbAsync(async db =>
        {
            var season = new Season { Name = "T", StartDate = new(2027, 1, 1), EndDate = new(2027, 12, 1) };
            var tour = new Tournament { Name = "Copa", Season = season, StartDate = new(2027, 1, 1), EndDate = new(2027, 2, 1) };
            var pa = new Player { FirstName = "A", LastName = "A", TeamId = teamA, Number = 9 };
            var pb = new Player { FirstName = "B", LastName = "B", TeamId = teamB, Number = 10 };
            var ab = new Match { Tournament = tour, HomeId = teamA, AwayId = teamB, Date = new(2027, 1, 5) };
            var bc = new Match { Tournament = tour, HomeId = teamB, AwayId = teamC, Date = new(2027, 1, 6), Status = MatchStatus.Finalizado };
            db.AddRange(season, tour, pa, pb, ab, bc);
            db.TournamentTeams.AddRange(new TournamentTeam { Tournament = tour, TeamId = teamA }, new TournamentTeam { Tournament = tour, TeamId = teamB, EnrollOrder = 1 });
            await db.SaveChangesAsync();
            db.MatchEvents.Add(new MatchEvent { MatchId = bc.Id, Type = MatchEventType.Gol, Minute = 4, TeamId = teamB, PlayerId = pb.Id });
            db.MatchSquads.Add(new MatchSquadEntry { MatchId = ab.Id, PlayerId = pa.Id, Side = MatchSide.Home });
            db.Sanctions.Add(new Sanction { PlayerId = pb.Id, TeamId = teamB, TournamentId = tour.Id, Matches = 1, Reason = "Roja", Date = new(2027, 1, 6) });
            db.Fines.Add(new Fine { TeamId = teamB, Amount = 700, Reason = "Atraso", Date = new(2027, 1, 6) });
            return await db.SaveChangesAsync();
        });

        using (var res = await SendAsync(HttpMethod.Delete, $"{Url}/{teamA}", admin)) Assert.Equal(HttpStatusCode.NoContent, res.StatusCode);

        await Api.WithDbAsync(async db =>
        {
            Assert.False(await db.Teams.AnyAsync(t => t.Id == teamA));
            Assert.Equal(2, await db.Teams.CountAsync());
            Assert.Equal(1, await db.Players.CountAsync());
            Assert.Equal(1, await db.Matches.CountAsync());
            Assert.Equal(1, await db.MatchEvents.CountAsync());
            Assert.Equal(0, await db.MatchSquads.CountAsync());
            Assert.Equal(1, await db.Sanctions.CountAsync());
            Assert.Equal(700, await db.Fines.Select(f => f.Amount).SingleAsync());
            Assert.Equal(teamB, await db.TournamentTeams.Select(t => t.TeamId).SingleAsync());
            Assert.Equal(1, await db.Users.CountAsync(u => u.TeamId == null && u.Roles.Any(r => r.Role == Role.Delegado)));
            Assert.Contains("team.delete", await db.AuditLogs.Select(a => a.Action).ToListAsync());
            return 0;
        });
        using var again = await SendAsync(HttpMethod.Delete, $"{Url}/{teamA}", admin);
        Assert.Equal(HttpStatusCode.NotFound, again.StatusCode);
    }

    [Fact]
    public async Task ErroresNoExponenDetallesInternos()
    {
        var org = await TokenAsync(Role.Organizador);
        using var res = await SendAsync(HttpMethod.Post, Url, org, """{"name":"Equipo","status":"activo","color":"#fff","coach":{"$gt":""}}""");
        Assert.Equal(HttpStatusCode.BadRequest, res.StatusCode);
        var raw = await res.Content.ReadAsStringAsync();
        Assert.DoesNotContain("Exception", raw, StringComparison.Ordinal);
        Assert.DoesNotContain("CanchaPro.", raw, StringComparison.Ordinal);
    }
}
