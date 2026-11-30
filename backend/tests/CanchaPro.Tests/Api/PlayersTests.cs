using System.Net;
using System.Text.Json;
using CanchaPro.Domain;
using CanchaPro.Domain.Entities;
using Microsoft.EntityFrameworkCore;

namespace CanchaPro.Tests.Api;

/// <summary>Jugadores: BOLA/BFLA por equipo, privacidad de birthDate y fotos, transferencias, duplicados, 409 e integridad.</summary>
public sealed class PlayersTests : ApiTestBase
{
    private const string Url = "/api/v1/players";

    private static object Body(Guid teamId, int number = 9, string first = "Ana", string last = "Pérez", string birth = "2000-05-10",
        string status = "activo", string position = "DEL", string? photoUrl = null) =>
        new { firstName = first, lastName = last, teamId, position, number, birthDate = birth, nationality = "Chile", photoUrl, status };

    private async Task<Guid> TeamAsync(string org, string name)
    {
        using var res = await SendAsync(HttpMethod.Post, "/api/v1/teams", org, new { name, coach = "", description = "", color = "#fff", status = "activo" });
        Assert.Equal(HttpStatusCode.Created, res.StatusCode);
        return (await Json(res)).GetProperty("id").GetGuid();
    }

    private async Task<(Guid Id, string Version)> PlayerAsync(string token, Guid teamId, int number = 9, string last = "Pérez")
    {
        using var res = await SendAsync(HttpMethod.Post, Url, token, Body(teamId, number, last: last));
        Assert.Equal(HttpStatusCode.Created, res.StatusCode);
        var j = await Json(res);
        return (j.GetProperty("id").GetGuid(), j.GetProperty("version").GetString()!);
    }

    private sealed record World(string Org, Guid TeamA, Guid TeamB, string DelegadoA, Guid PlayerA, Guid PlayerB);

    private async Task<World> WorldAsync()
    {
        var org = await TokenAsync(Role.Organizador);
        var a = await TeamAsync(org, "Equipo A");
        var b = await TeamAsync(org, "Equipo B");
        var (pa, _) = await PlayerAsync(org, a, 9, "Alfa");
        var (pb, _) = await PlayerAsync(org, b, 10, "Beta");
        return new World(org, a, b, await TokenAsync(Role.Delegado, a), pa, pb);
    }

    [Fact]
    public async Task OrganizadorCreaYVeTodo()
    {
        var org = await TokenAsync(Role.Organizador);
        var team = await TeamAsync(org, "Equipo A");
        using var res = await SendAsync(HttpMethod.Post, Url, org, Body(team, position: "POR"));
        Assert.Equal(HttpStatusCode.Created, res.StatusCode);
        Assert.NotNull(res.Headers.Location);
        var j = await Json(res);
        Assert.Equal("POR", j.GetProperty("position").GetString());
        Assert.Equal("2000-05-10", j.GetProperty("birthDate").GetString());
        Assert.Contains("player.create", await Api.WithDbAsync(db => db.AuditLogs.Select(a => a.Action).ToListAsync()));
    }

    [Fact]
    public async Task PublicoNoRecibeFechaDeNacimiento()
    {
        var w = await WorldAsync();
        using var list = await SendAsync(HttpMethod.Get, Url);
        var page = await Json(list);
        Assert.Equal(2, page.GetProperty("total").GetInt32());
        foreach (var p in page.GetProperty("items").EnumerateArray()) Assert.False(p.TryGetProperty("birthDate", out _));
        using var one = await SendAsync(HttpMethod.Get, $"{Url}/{w.PlayerA}");
        Assert.False((await Json(one)).TryGetProperty("birthDate", out _));
        Assert.DoesNotContain("2000-05-10", await one.Content.ReadAsStringAsync(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task DelegadoVeFechaSoloDeSuEquipoYArbitroNunca()
    {
        var w = await WorldAsync();
        using var list = await SendAsync(HttpMethod.Get, $"{Url}?pageSize=100", w.DelegadoA);
        foreach (var p in (await Json(list)).GetProperty("items").EnumerateArray())
            Assert.Equal(p.GetProperty("teamId").GetGuid() == w.TeamA, p.TryGetProperty("birthDate", out _));
        using var other = await SendAsync(HttpMethod.Get, $"{Url}/{w.PlayerB}", w.DelegadoA);
        Assert.False((await Json(other)).TryGetProperty("birthDate", out _));

        var arbitro = await TokenAsync(Role.Arbitro);
        using var arb = await SendAsync(HttpMethod.Get, $"{Url}/{w.PlayerA}", arbitro);
        Assert.False((await Json(arb)).TryGetProperty("birthDate", out _));
    }

    [Fact]
    public async Task PaginacionFiltrosYOrden()
    {
        var org = await TokenAsync(Role.Organizador);
        var team = await TeamAsync(org, "Equipo A");
        for (var n = 1; n <= 5; n++) await PlayerAsync(org, team, n, $"Apellido{n}");

        using var p2 = await SendAsync(HttpMethod.Get, $"{Url}?page=2&pageSize=2&sort=-number");
        var j = await Json(p2);
        Assert.Equal((2, 2, 5), (j.GetProperty("page").GetInt32(), j.GetProperty("pageSize").GetInt32(), j.GetProperty("total").GetInt32()));
        Assert.Equal(3, j.GetProperty("items")[0].GetProperty("number").GetInt32());

        using var clamp = await SendAsync(HttpMethod.Get, $"{Url}?pageSize=100000&page=-3");
        var c = await Json(clamp);
        Assert.Equal((1, 100), (c.GetProperty("page").GetInt32(), c.GetProperty("pageSize").GetInt32()));

        using var q = await SendAsync(HttpMethod.Get, $"{Url}?q=APELLIDO3");
        Assert.Equal(1, (await Json(q)).GetProperty("total").GetInt32());
        using var byTeam = await SendAsync(HttpMethod.Get, $"{Url}?teamId={Guid.NewGuid()}&position=DEL&status=activo");
        Assert.Equal(0, (await Json(byTeam)).GetProperty("total").GetInt32());

        foreach (var bad in new[] { "sort=password", "position=XX", "status=borrado", "pageSize=abc" })
        {
            using var r = await SendAsync(HttpMethod.Get, $"{Url}?{bad}");
            Assert.Equal(HttpStatusCode.BadRequest, r.StatusCode);
        }
    }

    [Fact]
    public async Task DelegadoSoloCreaEnSuEquipo()
    {
        var w = await WorldAsync();
        using (var own = await SendAsync(HttpMethod.Post, Url, w.DelegadoA, Body(w.TeamA, 20))) Assert.Equal(HttpStatusCode.Created, own.StatusCode);
        using (var other = await SendAsync(HttpMethod.Post, Url, w.DelegadoA, Body(w.TeamB, 21))) Assert.Equal(HttpStatusCode.Forbidden, other.StatusCode);
        using (var ghost = await SendAsync(HttpMethod.Post, Url, w.DelegadoA, Body(Guid.NewGuid(), 22))) Assert.Equal(HttpStatusCode.Forbidden, ghost.StatusCode);
        Assert.Equal(1, await Api.WithDbAsync(db => db.Players.CountAsync(p => p.TeamId == w.TeamB)));
    }

    [Fact]
    public async Task DelegadoNoEditaNiTransfiereFueraDeSuEquipo()
    {
        var w = await WorldAsync();
        // Editar jugador ajeno.
        using (var r = await SendAsync(HttpMethod.Put, $"{Url}/{w.PlayerB}", w.DelegadoA, Body(w.TeamB, 10, last: "Hack"))) Assert.Equal(HttpStatusCode.Forbidden, r.StatusCode);
        // "Robar" un jugador ajeno hacia su equipo.
        using (var r = await SendAsync(HttpMethod.Put, $"{Url}/{w.PlayerB}", w.DelegadoA, Body(w.TeamA, 10))) Assert.Equal(HttpStatusCode.Forbidden, r.StatusCode);
        // Enviar su jugador a otro equipo.
        using (var r = await SendAsync(HttpMethod.Put, $"{Url}/{w.PlayerA}", w.DelegadoA, Body(w.TeamB, 9, last: "Alfa"))) Assert.Equal(HttpStatusCode.Forbidden, r.StatusCode);
        // Id inexistente: 403, no 404 (no permite sondear).
        using (var r = await SendAsync(HttpMethod.Put, $"{Url}/{Guid.NewGuid()}", w.DelegadoA, Body(w.TeamA, 30))) Assert.Equal(HttpStatusCode.Forbidden, r.StatusCode);
        // Eliminar jugador ajeno.
        using (var r = await SendAsync(HttpMethod.Delete, $"{Url}/{w.PlayerB}", w.DelegadoA)) Assert.Equal(HttpStatusCode.Forbidden, r.StatusCode);

        await Api.WithDbAsync(async db =>
        {
            Assert.Equal(w.TeamB, await db.Players.Where(p => p.Id == w.PlayerB).Select(p => p.TeamId).SingleAsync());
            Assert.Equal(w.TeamA, await db.Players.Where(p => p.Id == w.PlayerA).Select(p => p.TeamId).SingleAsync());
            Assert.Equal("Beta", await db.Players.Where(p => p.Id == w.PlayerB).Select(p => p.LastName).SingleAsync());
            return 0;
        });
        // Su propio jugador sí.
        using var ok = await SendAsync(HttpMethod.Put, $"{Url}/{w.PlayerA}", w.DelegadoA, Body(w.TeamA, 11, last: "Alfa"));
        Assert.Equal(HttpStatusCode.OK, ok.StatusCode);
    }

    [Fact]
    public async Task DelegadoNoCambiaElEstadoDeSusJugadores()
    {
        var w = await WorldAsync();
        using (var r = await SendAsync(HttpMethod.Put, $"{Url}/{w.PlayerA}", w.Org, Body(w.TeamA, 9, last: "Alfa", status: "suspendido")))
            Assert.Equal(HttpStatusCode.OK, r.StatusCode);
        using (var r = await SendAsync(HttpMethod.Put, $"{Url}/{w.PlayerA}", w.DelegadoA, Body(w.TeamA, 9, last: "Alfa", status: "activo")))
            Assert.Equal(HttpStatusCode.Forbidden, r.StatusCode);
        using (var r = await SendAsync(HttpMethod.Post, Url, w.DelegadoA, Body(w.TeamA, 40, status: "lesionado")))
            Assert.Equal(HttpStatusCode.Forbidden, r.StatusCode);
        // Reenviar el mismo estado sí funciona (compatibilidad con el formulario).
        using (var r = await SendAsync(HttpMethod.Put, $"{Url}/{w.PlayerA}", w.DelegadoA, Body(w.TeamA, 9, last: "Alfa", status: "suspendido")))
            Assert.Equal(HttpStatusCode.OK, r.StatusCode);
        Assert.Equal(PlayerStatus.Suspendido, await Api.WithDbAsync(db => db.Players.Where(p => p.Id == w.PlayerA).Select(p => p.Status).SingleAsync()));
    }

    [Theory]
    [InlineData(Role.Arbitro)]
    [InlineData(Role.Publico)]
    public async Task RolesSinPermisoReciben403(Role role)
    {
        var w = await WorldAsync();
        var token = await TokenAsync(role);
        using (var r = await SendAsync(HttpMethod.Post, Url, token, Body(w.TeamA, 50))) Assert.Equal(HttpStatusCode.Forbidden, r.StatusCode);
        using (var r = await SendAsync(HttpMethod.Put, $"{Url}/{w.PlayerA}", token, Body(w.TeamA, 9))) Assert.Equal(HttpStatusCode.Forbidden, r.StatusCode);
        using (var r = await SendAsync(HttpMethod.Delete, $"{Url}/{w.PlayerA}", token)) Assert.Equal(HttpStatusCode.Forbidden, r.StatusCode);
    }

    [Fact]
    public async Task SinSesionEInactivoReciben401()
    {
        var w = await WorldAsync();
        using (var r = await SendAsync(HttpMethod.Post, Url, null, Body(w.TeamA, 50))) Assert.Equal(HttpStatusCode.Unauthorized, r.StatusCode);
        await Api.WithDbAsync(db => db.Users.Where(u => u.TeamId == w.TeamA).ExecuteUpdateAsync(s => s.SetProperty(u => u.Active, false)));
        using (var r = await SendAsync(HttpMethod.Put, $"{Url}/{w.PlayerA}", w.DelegadoA, Body(w.TeamA, 12, last: "Alfa"))) Assert.Equal(HttpStatusCode.Unauthorized, r.StatusCode);
        // Lectura pública: el token de un usuario inactivo vale como Público (sin birthDate de su equipo).
        using (var r = await SendAsync(HttpMethod.Get, $"{Url}/{w.PlayerA}", w.DelegadoA))
            Assert.False((await Json(r)).TryGetProperty("birthDate", out _));
    }

    [Fact]
    public async Task DorsalUnicoPorEquipo()
    {
        var w = await WorldAsync();
        using (var dup = await SendAsync(HttpMethod.Post, Url, w.Org, Body(w.TeamA, 9))) // 9 ya es de PlayerA
            Assert.Equal("Ese número ya está ocupado en el equipo.", (await Json(dup)).GetProperty("errors").GetProperty("number")[0].GetString());
        using (var otherTeam = await SendAsync(HttpMethod.Post, Url, w.Org, Body(w.TeamB, 9))) Assert.Equal(HttpStatusCode.Created, otherTeam.StatusCode);
        // Transferir a un equipo donde el dorsal está ocupado.
        using var transfer = await SendAsync(HttpMethod.Put, $"{Url}/{w.PlayerA}", w.Org, Body(w.TeamB, 10, last: "Alfa"));
        Assert.Equal(HttpStatusCode.BadRequest, transfer.StatusCode);
    }

    [Theory]
    [InlineData("firstName", "", "Pérez", "2000-01-01", 9)]
    [InlineData("lastName", "Ana", "", "2000-01-01", 9)]
    [InlineData("birthDate", "Ana", "Pérez", "2030-01-01", 9)]
    [InlineData("birthDate", "Ana", "Pérez", "1900-01-01", 9)]
    [InlineData("birthDate", "Ana", "Pérez", "10/05/2000", 9)]
    [InlineData("number", "Ana", "Pérez", "2000-01-01", 0)]
    [InlineData("number", "Ana", "Pérez", "2000-01-01", 100)]
    public async Task Validaciones(string field, string first, string last, string birth, int number)
    {
        var org = await TokenAsync(Role.Organizador);
        var team = await TeamAsync(org, "Equipo A");
        using var res = await SendAsync(HttpMethod.Post, Url, org, Body(team, number, first, last, birth));
        Assert.Equal(HttpStatusCode.BadRequest, res.StatusCode);
        Assert.True((await Json(res)).GetProperty("errors").TryGetProperty(field, out _));
    }

    [Fact]
    public async Task FechaVaciaEsValidaYNombresLargosNo()
    {
        var org = await TokenAsync(Role.Organizador);
        var team = await TeamAsync(org, "Equipo A");
        using (var ok = await SendAsync(HttpMethod.Post, Url, org, Body(team, birth: ""))) Assert.False((await Json(ok)).TryGetProperty("birthDate", out _));
        using var largo = await SendAsync(HttpMethod.Post, Url, org, Body(team, 2, first: new string('a', 41)));
        Assert.Equal(HttpStatusCode.BadRequest, largo.StatusCode);
        using var equipo = await SendAsync(HttpMethod.Post, Url, org, Body(Guid.NewGuid(), 3));
        Assert.True((await Json(equipo)).GetProperty("errors").TryGetProperty("teamId", out _));
    }

    [Fact]
    public async Task AsignacionMasivaRechazada()
    {
        var w = await WorldAsync();
        foreach (var extra in new[] { $"\"id\":\"{Guid.NewGuid()}\"", "\"version\":\"AAAA\"", "\"stats\":{\"goals\":99}" })
        {
            using var r = await SendAsync(HttpMethod.Post, Url, w.Org,
                $$"""{"firstName":"X","lastName":"Y","teamId":"{{w.TeamA}}","position":"DEL","number":77,"birthDate":"","nationality":"","status":"activo",{{extra}}}""");
            Assert.Equal(HttpStatusCode.BadRequest, r.StatusCode);
        }
        using var lower = await SendAsync(HttpMethod.Post, Url, w.Org,
            $$"""{"firstName":"X","lastName":"Y","teamId":"{{w.TeamA}}","position":"del","number":77,"birthDate":"","nationality":"","status":"activo"}""");
        Assert.Equal(HttpStatusCode.BadRequest, lower.StatusCode); // la posición va en mayúsculas, como el contrato
        Assert.Equal(2, await Api.WithDbAsync(db => db.Players.CountAsync()));
    }

    [Fact]
    public async Task IfMatchDesactualizadoEs409()
    {
        var org = await TokenAsync(Role.Organizador);
        var team = await TeamAsync(org, "Equipo A");
        var (id, version) = await PlayerAsync(org, team);
        using (var a = await SendAsync(HttpMethod.Put, $"{Url}/{id}", org, Body(team, 9, last: "Uno"), $"\"{version}\"")) Assert.Equal(HttpStatusCode.OK, a.StatusCode);
        using var b = await SendAsync(HttpMethod.Put, $"{Url}/{id}", org, Body(team, 9, last: "Dos"), $"\"{version}\"");
        Assert.Equal(HttpStatusCode.Conflict, b.StatusCode);
    }

    private async Task<Guid> MatchAsync(Guid home, Guid away, MatchStatus status, Guid? squadPlayer = null) =>
        await Api.WithDbAsync(async db =>
        {
            var season = new Season { Name = "T" + Guid.NewGuid().ToString("N")[..8], StartDate = new(2027, 1, 1), EndDate = new(2027, 12, 1) };
            var tour = new Tournament { Name = "Copa", Season = season, StartDate = new(2027, 1, 1), EndDate = new(2027, 2, 1) };
            var m = new Match { Tournament = tour, HomeId = home, AwayId = away, Date = new(2027, 1, 5), Status = status };
            db.AddRange(season, tour, m);
            await db.SaveChangesAsync();
            if (squadPlayer is { } p) db.MatchSquads.Add(new MatchSquadEntry { MatchId = m.Id, PlayerId = p, Side = MatchSide.Home });
            await db.SaveChangesAsync();
            return m.Id;
        });

    [Theory]
    [InlineData(MatchStatus.Programado, false)]
    [InlineData(MatchStatus.EnVivo, false)]
    [InlineData(MatchStatus.Finalizado, true)]
    public async Task TransferenciaBloqueadaSiEstaConvocadoEnPartidoPendiente(MatchStatus status, bool allowed)
    {
        var w = await WorldAsync();
        await MatchAsync(w.TeamA, w.TeamB, status, w.PlayerA);
        using var r = await SendAsync(HttpMethod.Put, $"{Url}/{w.PlayerA}", w.Org, Body(w.TeamB, 30, last: "Alfa"));
        Assert.Equal(allowed ? HttpStatusCode.OK : HttpStatusCode.BadRequest, r.StatusCode);
        var actions = await Api.WithDbAsync(db => db.AuditLogs.Select(a => a.Action).ToListAsync());
        Assert.Equal(allowed, actions.Contains("player.transfer"));
    }

    [Fact]
    public async Task EliminarRespetaElHistorial()
    {
        var w = await WorldAsync();
        var matchId = await MatchAsync(w.TeamA, w.TeamB, MatchStatus.Programado, w.PlayerA);
        using (var r = await SendAsync(HttpMethod.Delete, $"{Url}/{w.PlayerA}", w.Org))
            Assert.Equal("Está convocado en un partido: quítalo de la convocatoria primero.", (await Json(r)).GetProperty("title").GetString());

        await Api.WithDbAsync(async db =>
        {
            db.MatchEvents.Add(new MatchEvent { MatchId = matchId, Type = MatchEventType.Gol, Minute = 1, TeamId = w.TeamA, PlayerId = w.PlayerA });
            return await db.SaveChangesAsync();
        });
        using (var r = await SendAsync(HttpMethod.Delete, $"{Url}/{w.PlayerA}", w.Org))
        {
            Assert.Equal(HttpStatusCode.Conflict, r.StatusCode);
            Assert.Contains("historial", (await Json(r)).GetProperty("title").GetString(), StringComparison.Ordinal);
        }

        await Api.WithDbAsync(async db =>
        {
            db.Fines.Add(new Fine { PlayerId = w.PlayerB, Amount = 100, Reason = "Atraso", Date = new(2027, 1, 1) });
            return await db.SaveChangesAsync();
        });
        using (var r = await SendAsync(HttpMethod.Delete, $"{Url}/{w.PlayerB}", w.Org))
            Assert.Contains("sanciones o multas", (await Json(r)).GetProperty("title").GetString(), StringComparison.Ordinal);

        // Sin historial: el delegado puede eliminar a su propio jugador (y su foto).
        using var created = await SendAsync(HttpMethod.Post, Url, w.DelegadoA, Body(w.TeamA, 60, photoUrl: ImagesTests.DataUrl(64, 64)));
        var id = (await Json(created)).GetProperty("id").GetGuid();
        using (var r = await SendAsync(HttpMethod.Delete, $"{Url}/{id}", w.DelegadoA)) Assert.Equal(HttpStatusCode.NoContent, r.StatusCode);
        Assert.Equal(0, await Api.WithDbAsync(db => db.PlayerPhotos.CountAsync()));
        using var gone = await SendAsync(HttpMethod.Delete, $"{Url}/{id}", w.Org);
        Assert.Equal(HttpStatusCode.NotFound, gone.StatusCode);
    }

    [Fact]
    public async Task FotoSeNormalizaYSeSirveSinCacheCompartida()
    {
        var w = await WorldAsync();
        using var put = await SendAsync(HttpMethod.Put, $"{Url}/{w.PlayerA}", w.DelegadoA,
            Body(w.TeamA, 9, last: "Alfa", photoUrl: ImagesTests.DataUrl(800, 800, SkiaSharp.SKEncodedImageFormat.Jpeg)));
        Assert.Equal(HttpStatusCode.OK, put.StatusCode);
        var photoUrl = (await Json(put)).GetProperty("photoUrl").GetString()!;
        using var img = await SendAsync(HttpMethod.Get, photoUrl);
        Assert.Equal("image/webp", img.Content.Headers.ContentType!.MediaType);
        Assert.Contains("private", img.Headers.CacheControl!.ToString(), StringComparison.Ordinal);
        var stored = await Api.WithDbAsync(db => db.PlayerPhotos.SingleAsync());
        Assert.Equal((512, 512), (stored.Width, stored.Height));

        // URL externa (datos personales fuera de nuestro control) y SVG: rechazados.
        foreach (var bad in new[] { "https://evil.test/x.jpg", "data:image/svg+xml;base64,PHN2Zy8+" })
        {
            using var r = await SendAsync(HttpMethod.Put, $"{Url}/{w.PlayerA}", w.Org, Body(w.TeamA, 9, last: "Alfa", photoUrl: bad));
            Assert.Equal(HttpStatusCode.BadRequest, r.StatusCode);
        }
        // El delegado de otro equipo no puede cambiar la foto.
        var (b, _) = (w.TeamB, 0);
        var delegadoB = await TokenAsync(Role.Delegado, b);
        using var steal = await SendAsync(HttpMethod.Put, $"{Url}/{w.PlayerA}", delegadoB, Body(w.TeamA, 9, last: "Alfa", photoUrl: ImagesTests.DataUrl(64, 64)));
        Assert.Equal(HttpStatusCode.Forbidden, steal.StatusCode);
        Assert.Equal(stored.Hash, await Api.WithDbAsync(db => db.PlayerPhotos.Select(p => p.Hash).SingleAsync()));
    }

    [Fact]
    public async Task Denegaciones403SeAuditanConLimiteYSinDatosPersonales()
    {
        var w = await WorldAsync();
        for (var i = 0; i < 3; i++)
        {
            using var r = await SendAsync(HttpMethod.Delete, $"{Url}/{w.PlayerB}", w.DelegadoA);
            Assert.Equal(HttpStatusCode.Forbidden, r.StatusCode);
        }
        for (var i = 0; i < 30; i++)
        {
            using var r = await SendAsync(HttpMethod.Put, $"{Url}/{Guid.NewGuid()}", w.DelegadoA, Body(w.TeamA, 9));
            Assert.Equal(HttpStatusCode.Forbidden, r.StatusCode);
        }
        var denied = await Api.WithDbAsync(db => db.AuditLogs.Where(a => a.Action == "authz.denied").ToListAsync());
        Assert.Equal(1, denied.Count(a => a.Details!.Contains(w.PlayerB.ToString(), StringComparison.Ordinal))); // repetidos ⇒ 1
        Assert.True(denied.Count <= 20); // tope por usuario y minuto
        Assert.All(denied, a =>
        {
            Assert.Equal("denied", a.Outcome);
            Assert.NotNull(a.UserId);
            Assert.DoesNotContain("Pérez", a.Details!, StringComparison.Ordinal);
            Assert.DoesNotContain("@", a.Details!, StringComparison.Ordinal);
            Assert.DoesNotContain("Bearer", a.Details!, StringComparison.Ordinal);
        });
        // Anónimos (401) no se auditan uno a uno.
        using (await SendAsync(HttpMethod.Post, Url, null, Body(w.TeamA, 50))) { }
        Assert.Equal(denied.Count, await Api.WithDbAsync(db => db.AuditLogs.CountAsync(a => a.Action == "authz.denied")));
        _ = JsonSerializer.Serialize(denied.Select(a => a.Details));
    }
}
