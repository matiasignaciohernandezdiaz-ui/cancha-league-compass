using System.Net;
using System.Text.Json;
using CanchaPro.Domain;
using CanchaPro.Domain.Entities;
using Microsoft.EntityFrameworkCore;

namespace CanchaPro.Tests.Api;

public sealed class DisciplineTests : ApiTestBase
{
    private sealed record World(Guid League, Guid Draft, Guid Archived, Guid Season, Guid A, Guid B, Guid C,
        Guid Sent, Guid Booked, Guid RedEvent, Guid FifthYellow, Guid M4);

    private static readonly DateOnly Day = new(2026, 10, 1);
    private const string Url = "/api/v1/sanctions";
    private static readonly string[] TeamNames = ["Águilas", "Búhos", "Cóndores"];

    /// <summary>
    /// Liga en curso (A, B, C): m1 A-B (roja de Sent con A, 2 amarillas de Booked), m2 B-C (2 amarillas),
    /// m3 C-A, m4 A-B (5.ª amarilla), m5 A-C programado. Borrador con otra roja. Torneo archivado (A, B).
    /// Después, Sent se transfiere de A a C.
    /// </summary>
    private async Task<World> WorldAsync() => await Api.WithDbAsync(async db =>
    {
        var season = new Season { Name = "Temporada", StartDate = new(2026, 1, 1), EndDate = new(2026, 12, 31) };
        var teams = TeamNames.Select(n => new Team { Name = n, Short = "XXX", Color = "#fff" }).ToArray();
        var (a, b, c) = (teams[0], teams[1], teams[2]);
        db.Add(season);
        db.Teams.AddRange(teams);
        var sent = new Player { FirstName = "Ana", LastName = "Roja", TeamId = a.Id, Number = 4, BirthDate = new(2000, 1, 1) };
        var booked = new Player { FirstName = "Bea", LastName = "Amarilla", TeamId = b.Id, Number = 5 };
        db.Players.AddRange(sent, booked);
        Tournament T(string name, TournamentStatus status, params Team[] enrolled)
        {
            var t = new Tournament { Name = name, Season = season, Format = TournamentFormat.Liga, Status = status, StartDate = season.StartDate, EndDate = season.EndDate };
            for (var i = 0; i < enrolled.Length; i++) t.Teams.Add(new TournamentTeam { TeamId = enrolled[i].Id, EnrollOrder = i });
            db.Tournaments.Add(t);
            return t;
        }
        var league = T("Liga", TournamentStatus.EnCurso, a, b, c);
        var draft = T("Secreta", TournamentStatus.Borrador, a, b);
        var archived = T("Antigua", TournamentStatus.Archivado, a, b);
        await db.SaveChangesAsync();

        Match Play(Tournament t, Team home, Team away, int days, MatchStatus status = MatchStatus.Finalizado)
        {
            var m = new Match { TournamentId = t.Id, Stage = MatchStage.Liga, Round = 1, HomeId = home.Id, AwayId = away.Id, Date = Day.AddDays(days), Time = new(16, 0), Status = status };
            db.Matches.Add(m);
            return m;
        }
        MatchEvent Card(Match m, MatchEventType type, Player p, Team team, int minute)
        {
            var e = new MatchEvent { Match = m, Type = type, Minute = minute, TeamId = team.Id, PlayerId = p.Id, CreatedAt = DateTimeOffset.UtcNow };
            db.MatchEvents.Add(e);
            return e;
        }
        var m1 = Play(league, a, b, 0);
        var red = Card(m1, MatchEventType.Roja, sent, a, 30);
        Card(m1, MatchEventType.Amarilla, booked, b, 10);
        Card(m1, MatchEventType.Amarilla, booked, b, 20);
        var m2 = Play(league, b, c, 7);
        Card(m2, MatchEventType.Amarilla, booked, b, 10);
        Card(m2, MatchEventType.Amarilla, booked, b, 20);
        Play(league, c, a, 14);
        var m4 = Play(league, a, b, 21);
        var fifth = Card(m4, MatchEventType.Amarilla, booked, b, 50);
        Play(league, a, c, 28, MatchStatus.Programado);
        var secret = Play(draft, a, b, 0);
        Card(secret, MatchEventType.Roja, booked, b, 5);
        await db.SaveChangesAsync();

        sent.TeamId = c.Id;
        await db.SaveChangesAsync();
        return new World(league.Id, draft.Id, archived.Id, season.Id, a.Id, b.Id, c.Id, sent.Id, booked.Id, red.Id, fifth.Id, m4.Id);
    });

    private async Task<JsonElement> GetAsync(string url, string? token = null)
    {
        using var r = await SendAsync(HttpMethod.Get, url, token);
        Assert.Equal(HttpStatusCode.OK, r.StatusCode);
        return await Json(r);
    }

    private static JsonElement ById(JsonElement page, string id) =>
        page.GetProperty("items").EnumerateArray().Single(s => s.GetProperty("id").GetString() == id);

    private async Task<(HttpStatusCode Status, JsonElement Body)> CallAsync(HttpMethod method, string url, string token, object? body = null, string? ifMatch = null)
    {
        using var r = await SendAsync(method, url, token, body, ifMatch);
        var text = await r.Content.ReadAsStringAsync();
        return (r.StatusCode, text.Length == 0 ? default : JsonDocument.Parse(text).RootElement.Clone());
    }

    private Task<List<AuditLog>> AuditAsync(string prefix) =>
        Api.WithDbAsync(db => db.AuditLogs.AsNoTracking().Where(l => l.Action.StartsWith(prefix)).ToListAsync());

    [Fact]
    public async Task AutomaticasPublicasConAvanceYSinBorradores()
    {
        var w = await WorldAsync();
        var page = await GetAsync(Url);
        Assert.Equal(2, page.GetProperty("total").GetInt32());

        var red = ById(page, $"auto-roja-{w.RedEvent}");
        Assert.Equal("automatica", red.GetProperty("kind").GetString());
        Assert.Equal((w.Sent, w.A, w.League, "Tarjeta roja", "2026-10-01"), (red.GetProperty("playerId").GetGuid(), red.GetProperty("teamId").GetGuid(),
            red.GetProperty("tournamentId").GetGuid(), red.GetProperty("reason").GetString(), red.GetProperty("date").GetString()));
        // Equipo histórico A (aunque hoy está en C): m3 C-A y m4 A-B posteriores ⇒ 1 de 1 cumplido.
        Assert.Equal((1, 0, true), (red.GetProperty("served").GetInt32(), red.GetProperty("remaining").GetInt32(), red.GetProperty("completed").GetBoolean()));
        Assert.False(red.TryGetProperty("version", out _));

        var yellow = ById(page, $"auto-amarillas-{w.FifthYellow}");
        Assert.Equal(("5 amarillas acumuladas", w.M4, w.B, 0, 1, false), (yellow.GetProperty("reason").GetString(), yellow.GetProperty("matchId").GetGuid(),
            yellow.GetProperty("teamId").GetGuid(), yellow.GetProperty("served").GetInt32(), yellow.GetProperty("remaining").GetInt32(), yellow.GetProperty("completed").GetBoolean()));

        Assert.Equal(1, (await GetAsync($"{Url}?playerId={w.Booked}")).GetProperty("total").GetInt32());
        Assert.Equal(2, (await GetAsync($"{Url}?seasonId={w.Season}")).GetProperty("total").GetInt32());
        Assert.Equal(0, (await GetAsync($"{Url}?seasonId={Guid.NewGuid()}")).GetProperty("total").GetInt32());
        var one = await GetAsync($"{Url}?pageSize=1&page=2");
        Assert.Equal((1, 2), (one.GetProperty("items").GetArrayLength(), one.GetProperty("total").GetInt32()));
    }

    [Theory]
    [InlineData(Role.Admin)]
    [InlineData(Role.Organizador)]
    public async Task BorradoresExcluidosTambienParaStaff(Role role)
    {
        var w = await WorldAsync();
        var token = await TokenAsync(role);
        Assert.Equal(2, (await GetAsync(Url, token)).GetProperty("total").GetInt32());
        Assert.Equal(0, (await GetAsync($"{Url}?tournamentId={w.Draft}", token)).GetProperty("total").GetInt32());

        // Una sanción manual en el borrador tampoco se lista.
        var (status, _) = await CallAsync(HttpMethod.Post, Url, token, new { playerId = w.Booked, tournamentId = w.Draft, matches = 1, reason = "x", date = "2026-10-02" });
        Assert.Equal(HttpStatusCode.Created, status);
        Assert.Equal(0, (await GetAsync($"{Url}?tournamentId={w.Draft}", token)).GetProperty("total").GetInt32());
    }

    [Fact]
    public async Task AnularEventoOReabrirPartidoRetiraLaAutomatica()
    {
        var w = await WorldAsync();
        await Api.WithDbAsync(async db =>
        {
            db.MatchEvents.Remove(await db.MatchEvents.SingleAsync(e => e.Id == w.RedEvent));
            (await db.Matches.SingleAsync(m => m.Id == w.M4)).Status = MatchStatus.EnVivo;
            return await db.SaveChangesAsync();
        });
        Assert.Equal(0, (await GetAsync(Url)).GetProperty("total").GetInt32());
    }

    [Fact]
    public async Task AutomaticasNoSeEditanNiEliminan()
    {
        var w = await WorldAsync();
        var token = await TokenAsync(Role.Organizador);
        var body = new { playerId = w.Sent, tournamentId = w.League, matches = 3, reason = "x", date = "2026-10-01" };
        Assert.Equal(HttpStatusCode.UnprocessableEntity, (await CallAsync(HttpMethod.Put, $"{Url}/auto-roja-{w.RedEvent}", token, body)).Status);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, (await CallAsync(HttpMethod.Delete, $"{Url}/auto-roja-{w.RedEvent}", token)).Status);
        Assert.Equal(HttpStatusCode.NotFound, (await CallAsync(HttpMethod.Delete, $"{Url}/{Guid.NewGuid()}", token)).Status);
        Assert.Equal(HttpStatusCode.NotFound, (await CallAsync(HttpMethod.Put, $"{Url}/abc", token, body)).Status);
        Assert.Equal(2, (await GetAsync(Url)).GetProperty("total").GetInt32());
    }

    [Fact]
    public async Task ManualCrudConEquipoFijadoPorElServidorYAuditoria()
    {
        var w = await WorldAsync();
        var token = await TokenAsync(Role.Organizador);
        var (status, created) = await CallAsync(HttpMethod.Post, Url, token,
            new { playerId = w.Sent, tournamentId = w.League, matches = 2, reason = "  Agresión al árbitro  ", date = "2026-10-10" });
        Assert.Equal(HttpStatusCode.Created, status);
        var id = created.GetProperty("id").GetString()!;
        // Equipo actual del jugador (C); avance: m3 C-A (día 14) posterior a la fecha ⇒ 1 de 2.
        Assert.Equal(("manual", w.C, "Agresión al árbitro", 1, 1, false), (created.GetProperty("kind").GetString(), created.GetProperty("teamId").GetGuid(),
            created.GetProperty("reason").GetString(), created.GetProperty("served").GetInt32(), created.GetProperty("remaining").GetInt32(), created.GetProperty("completed").GetBoolean()));
        var v1 = created.GetProperty("version").GetString()!;
        Assert.Equal(3, (await GetAsync(Url)).GetProperty("total").GetInt32());

        // Se transfiere otra vez: editar al mismo jugador conserva el equipo de la sanción.
        await Api.WithDbAsync(async db =>
        {
            (await db.Players.SingleAsync(p => p.Id == w.Sent)).TeamId = w.B;
            return await db.SaveChangesAsync();
        });
        var (updated, edited) = await CallAsync(HttpMethod.Put, $"{Url}/{id}", token,
            new { playerId = w.Sent, tournamentId = w.League, matches = 3, reason = "Agresión", date = "2026-10-10" }, $"\"{v1}\"");
        Assert.Equal(HttpStatusCode.OK, updated);
        Assert.Equal((w.C, 3), (edited.GetProperty("teamId").GetGuid(), edited.GetProperty("matches").GetInt32()));
        var v2 = edited.GetProperty("version").GetString()!;

        Assert.Equal(HttpStatusCode.Conflict, (await CallAsync(HttpMethod.Put, $"{Url}/{id}", token,
            new { playerId = w.Sent, tournamentId = w.League, matches = 4, reason = "x", date = "2026-10-10" }, $"\"{v1}\"")).Status);

        // Cambiar de jugador toma el equipo actual del nuevo.
        var (_, other) = await CallAsync(HttpMethod.Put, $"{Url}/{id}", token,
            new { playerId = w.Booked, tournamentId = w.League, matches = 1, reason = "x", date = "2026-10-10" }, $"\"{v2}\"");
        Assert.Equal(w.B, other.GetProperty("teamId").GetGuid());

        Assert.Equal(HttpStatusCode.NoContent, (await CallAsync(HttpMethod.Delete, $"{Url}/{id}", token)).Status);
        Assert.Equal(2, (await GetAsync(Url)).GetProperty("total").GetInt32());
        Assert.Equal(HttpStatusCode.NotFound, (await CallAsync(HttpMethod.Delete, $"{Url}/{id}", token)).Status);

        var audit = await AuditAsync("sanction.");
        Assert.Equal(["sanction.create", "sanction.delete", "sanction.update", "sanction.update"], audit.Select(a => a.Action).Order(StringComparer.Ordinal));
        Assert.All(audit, a => Assert.Contains(id, a.Details!, StringComparison.Ordinal));
        Assert.All(audit, a => Assert.DoesNotContain("Agresi", a.Details!, StringComparison.Ordinal));
    }

    [Fact]
    public async Task ValidacionesDeSancionManual()
    {
        var w = await WorldAsync();
        var token = await TokenAsync(Role.Organizador);
        async Task Expect(object body, string field)
        {
            var (status, problem) = await CallAsync(HttpMethod.Post, Url, token, body);
            Assert.Equal(HttpStatusCode.BadRequest, status);
            if (field.Length > 0) Assert.True(problem.GetProperty("errors").TryGetProperty(field, out _), field);
        }
        await Expect(new { playerId = Guid.NewGuid(), tournamentId = w.League, matches = 1, reason = "x", date = "2026-10-01" }, "playerId");
        await Expect(new { playerId = w.Sent, tournamentId = Guid.NewGuid(), matches = 1, reason = "x", date = "2026-10-01" }, "tournamentId");
        // Sent está hoy en C, que no participa del torneo archivado.
        await Expect(new { playerId = w.Sent, tournamentId = w.Archived, matches = 1, reason = "x", date = "2026-10-01" }, "tournamentId");
        await Expect(new { playerId = w.Sent, tournamentId = w.League, matches = 21, reason = "x", date = "2026-10-01" }, "matches");
        await Expect(new { playerId = w.Sent, tournamentId = w.League, matches = 1, reason = new string('x', 121), date = "2026-10-01" }, "reason");
        await Expect(new { playerId = w.Sent, tournamentId = w.League, matches = 1, reason = "x" }, "date");
        // Asignación masiva: id, kind y teamId no forman parte de la solicitud.
        await Expect(new { playerId = w.Sent, tournamentId = w.League, matches = 1, reason = "x", date = "2026-10-01", teamId = w.A }, "");
        await Expect(new { playerId = w.Sent, tournamentId = w.League, matches = 1, reason = "x", date = "2026-10-01", kind = "automatica" }, "");
        await Expect(new { id = Guid.NewGuid(), playerId = w.Sent, tournamentId = w.League, matches = 1, reason = "x", date = "2026-10-01" }, "");
        Assert.Equal(2, (await GetAsync(Url)).GetProperty("total").GetInt32());

        // H6: se admite disciplina en un torneo archivado si el equipo participó.
        Assert.Equal(HttpStatusCode.Created, (await CallAsync(HttpMethod.Post, Url, token,
            new { playerId = w.Booked, tournamentId = w.Archived, matches = 1, reason = "Fuera de plazo", date = "2026-12-30" })).Status);
    }

    [Theory]
    [InlineData(Role.Delegado)]
    [InlineData(Role.Arbitro)]
    [InlineData(Role.Publico)]
    public async Task SoloStaffEscribeDisciplina(Role role)
    {
        var w = await WorldAsync();
        var token = await TokenAsync(role, role == Role.Delegado ? w.B : null);
        var fineId = await Api.WithDbAsync(async db =>
        {
            var f = new Fine { TeamId = w.B, Amount = 1000, Reason = "x", Date = Day };
            db.Fines.Add(f);
            await db.SaveChangesAsync();
            return f.Id;
        });
        var sanction = new { playerId = w.Booked, tournamentId = w.League, matches = 1, reason = "x", date = "2026-10-01" };
        var fine = new { teamId = w.B, amount = 1000, reason = "x", date = "2026-10-01" };
        var calls = new (HttpMethod, string, object?)[]
        {
            (HttpMethod.Post, Url, sanction), (HttpMethod.Put, $"{Url}/{Guid.NewGuid()}", sanction), (HttpMethod.Delete, $"{Url}/auto-roja-{w.RedEvent}", null),
            (HttpMethod.Post, "/api/v1/fines", fine), (HttpMethod.Put, $"/api/v1/fines/{fineId}", fine),
            (HttpMethod.Patch, $"/api/v1/fines/{fineId}/status", new { status = "pagada" }), (HttpMethod.Delete, $"/api/v1/fines/{fineId}", null),
        };
        foreach (var (method, url, body) in calls)
        {
            Assert.Equal(HttpStatusCode.Forbidden, (await CallAsync(method, url, token, body)).Status);
            using var anon = await SendAsync(method, url, null, body);
            Assert.Equal(HttpStatusCode.Unauthorized, anon.StatusCode);
        }
        Assert.Equal(FineStatus.Pendiente, await Api.WithDbAsync(db => db.Fines.Where(f => f.Id == fineId).Select(f => f.Status).SingleAsync()));
        Assert.Equal(2, (await GetAsync(Url)).GetProperty("total").GetInt32());
        Assert.NotEmpty(await AuditAsync("authz.denied"));
    }

    [Fact]
    public async Task MultasVisiblesSegunEquipoActualYPrivadas()
    {
        var w = await WorldAsync();
        await Api.WithDbAsync(async db =>
        {
            db.Fines.AddRange(
                new Fine { TeamId = w.A, Amount = 100, Reason = "a", Date = Day },
                new Fine { TeamId = w.B, Amount = 200, Reason = "b", Date = Day.AddDays(1) },
                new Fine { PlayerId = w.Booked, Amount = 300, Reason = "jugador b", Date = Day.AddDays(2) },
                new Fine { PlayerId = w.Sent, Amount = 400, Reason = "jugador transferido", Date = Day.AddDays(3) });
            return await db.SaveChangesAsync();
        });
        async Task Sees(Task<string> token, params int[] expected)
        {
            var page = await GetAsync("/api/v1/fines", await token);
            Assert.Equal(expected, page.GetProperty("items").EnumerateArray().Select(f => f.GetProperty("amount").GetInt32()));
        }

        await Sees(TokenAsync(Role.Organizador), 400, 300, 200, 100);
        await Sees(TokenAsync(Role.Admin), 400, 300, 200, 100);
        await Sees(TokenAsync(Role.Delegado, w.B), 300, 200);
        // Sent pasó de A a C: su multa la ve el delegado de C, no el de A.
        await Sees(TokenAsync(Role.Delegado, w.A), 100);
        await Sees(TokenAsync(Role.Delegado, w.C), 400);
        await Sees(TokenAsync([Role.Delegado, Role.Arbitro], w.B), 300, 200);

        Assert.Equal(HttpStatusCode.Forbidden, (await CallAsync(HttpMethod.Get, "/api/v1/fines", await TokenAsync(Role.Arbitro))).Status);
        Assert.Equal(HttpStatusCode.Forbidden, (await CallAsync(HttpMethod.Get, "/api/v1/fines", await TokenAsync(Role.Publico))).Status);
        Assert.Equal(HttpStatusCode.Forbidden, (await CallAsync(HttpMethod.Get, "/api/v1/fines", await TokenAsync(Role.Delegado))).Status);
        using (var anon = await SendAsync(HttpMethod.Get, "/api/v1/fines")) Assert.Equal(HttpStatusCode.Unauthorized, anon.StatusCode);

        // Las multas no aparecen en rutas públicas.
        foreach (var url in new[] { Url, $"/api/v1/players/{w.Sent}", "/api/v1/stats/players", "/api/v1/dashboard/summary" })
            Assert.DoesNotContain("jugador transferido", (await GetAsync(url)).ToString(), StringComparison.Ordinal);
        var page = await GetAsync("/api/v1/fines?pageSize=1&page=2", await TokenAsync(Role.Organizador));
        Assert.Equal((300, 4), (page.GetProperty("items")[0].GetProperty("amount").GetInt32(), page.GetProperty("total").GetInt32()));
    }

    [Fact]
    public async Task MultaEstadoSoloPorPatchConVersionYAuditoria()
    {
        var w = await WorldAsync();
        var token = await TokenAsync(Role.Organizador);
        var (status, fine) = await CallAsync(HttpMethod.Post, "/api/v1/fines", token, new { playerId = w.Booked, amount = 15000, reason = " Atraso ", date = "2026-10-05" });
        Assert.Equal(HttpStatusCode.Created, status);
        Assert.Equal(("pendiente", "Atraso"), (fine.GetProperty("status").GetString(), fine.GetProperty("reason").GetString()));
        var id = fine.GetProperty("id").GetGuid();
        var v1 = $"\"{fine.GetProperty("version").GetString()}\"";

        var (bad, problem) = await CallAsync(HttpMethod.Put, $"/api/v1/fines/{id}", token, new { playerId = w.Booked, amount = 20000, reason = "x", date = "2026-10-05", status = "pagada" }, v1);
        Assert.Equal(HttpStatusCode.BadRequest, bad);
        Assert.True(problem.GetProperty("errors").TryGetProperty("status", out _));

        var (ok, edited) = await CallAsync(HttpMethod.Put, $"/api/v1/fines/{id}", token, new { teamId = w.B, amount = 20000, reason = "Equipo", date = "2026-10-05", status = "pendiente" }, v1);
        Assert.Equal(HttpStatusCode.OK, ok);
        Assert.Equal((w.B, 20000), (edited.GetProperty("teamId").GetGuid(), edited.GetProperty("amount").GetInt32()));
        Assert.False(edited.TryGetProperty("playerId", out _));
        var v2 = $"\"{edited.GetProperty("version").GetString()}\"";

        Assert.Equal(HttpStatusCode.Conflict, (await CallAsync(HttpMethod.Patch, $"/api/v1/fines/{id}/status", token, new { status = "pagada" }, v1)).Status);
        Assert.Equal(HttpStatusCode.BadRequest, (await CallAsync(HttpMethod.Patch, $"/api/v1/fines/{id}/status", token, new { }, v2)).Status);
        Assert.Equal(HttpStatusCode.BadRequest, (await CallAsync(HttpMethod.Patch, $"/api/v1/fines/{id}/status", token, new { status = "anulada" }, v2)).Status);
        var (paid, paidBody) = await CallAsync(HttpMethod.Patch, $"/api/v1/fines/{id}/status", token, new { status = "pagada" }, v2);
        Assert.Equal(HttpStatusCode.OK, paid);
        Assert.Equal("pagada", paidBody.GetProperty("status").GetString());
        Assert.Equal(HttpStatusCode.Conflict, (await CallAsync(HttpMethod.Put, $"/api/v1/fines/{id}", token, new { teamId = w.B, amount = 1, reason = "x", date = "2026-10-05" }, v2)).Status);

        Assert.Equal(HttpStatusCode.NotFound, (await CallAsync(HttpMethod.Patch, $"/api/v1/fines/{Guid.NewGuid()}/status", token, new { status = "pagada" })).Status);
        Assert.Equal(HttpStatusCode.NoContent, (await CallAsync(HttpMethod.Delete, $"/api/v1/fines/{id}", token)).Status);
        Assert.Equal(HttpStatusCode.NotFound, (await CallAsync(HttpMethod.Delete, $"/api/v1/fines/{id}", token)).Status);

        var audit = await AuditAsync("fine.");
        Assert.Equal(["fine.create", "fine.delete", "fine.status", "fine.update"], audit.Select(a => a.Action).Order(StringComparer.Ordinal));
        Assert.Contains("pendiente->pagada", audit.Single(a => a.Action == "fine.status").Details!, StringComparison.Ordinal);
        Assert.Contains("amount:20000", audit.Single(a => a.Action == "fine.delete").Details!, StringComparison.Ordinal);
        Assert.All(audit, a => Assert.DoesNotContain("Atraso", a.Details!, StringComparison.Ordinal));
        Assert.All(audit, a => Assert.NotNull(a.UserId));
    }

    [Fact]
    public async Task ValidacionesDeMulta()
    {
        var w = await WorldAsync();
        var token = await TokenAsync(Role.Organizador);
        foreach (var body in new object[]
        {
            new { playerId = w.Sent, teamId = w.A, amount = 1, reason = "x", date = "2026-10-01" },
            new { amount = 1, reason = "x", date = "2026-10-01" },
            new { playerId = Guid.NewGuid(), amount = 1, reason = "x", date = "2026-10-01" },
            new { teamId = Guid.NewGuid(), amount = 1, reason = "x", date = "2026-10-01" },
            new { teamId = w.A, amount = 0, reason = "x", date = "2026-10-01" },
            new { teamId = w.A, amount = 10_000_001, reason = "x", date = "2026-10-01" },
            new { teamId = w.A, amount = 1, reason = "", date = "2026-10-01" },
            new { teamId = w.A, amount = 1, reason = "x" },
            new { id = Guid.NewGuid(), teamId = w.A, amount = 1, reason = "x", date = "2026-10-01" },
            new { teamId = w.A, amount = 1.5, reason = "x", date = "2026-10-01" },
        })
            Assert.Equal(HttpStatusCode.BadRequest, (await CallAsync(HttpMethod.Post, "/api/v1/fines", token, body)).Status);
        Assert.Equal(0, await Api.WithDbAsync(db => db.Fines.CountAsync()));
        Assert.Equal(HttpStatusCode.Created, (await CallAsync(HttpMethod.Post, "/api/v1/fines", token,
            new { teamId = w.A, amount = 10_000_000, reason = new string('x', 120), date = "2026-10-01", status = "pagada" })).Status);
    }

    [Fact]
    public async Task RespuestasSinDatosPersonales()
    {
        var w = await WorldAsync();
        var body = (await GetAsync(Url)).ToString();
        foreach (var secret in new[] { "birthDate", "2000-01-01", "Ana", "firstName", "email" })
            Assert.DoesNotContain(secret, body, StringComparison.Ordinal);
        using var r = await SendAsync(HttpMethod.Get, $"{Url}?tournamentId=abc");
        Assert.Equal(HttpStatusCode.BadRequest, r.StatusCode);
        Assert.DoesNotContain("Exception", await r.Content.ReadAsStringAsync(), StringComparison.Ordinal);
        Assert.Equal(2, (await GetAsync($"{Url}?tournamentId={w.League}")).GetProperty("total").GetInt32());
    }
}
