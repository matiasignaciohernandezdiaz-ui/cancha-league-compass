using System.Net;
using System.Text.Json;
using CanchaPro.Application;
using CanchaPro.Domain;
using CanchaPro.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace CanchaPro.Tests.Api;

public sealed class NotificationsTests : ApiTestBase
{
    private const string Url = "/api/v1/me/notifications";
    private static readonly string[] TeamNames = ["Águilas", "Búhos", "Cóndores"];

    private sealed record World(Guid A, Guid B, Guid C, Guid M1, Guid M2, Guid M3, Guid M5, Guid TeamFine, Guid PlayerFine, Guid RedEvent);

    private async Task<Guid> UserIdAsync(string token)
    {
        using var r = await SendAsync(HttpMethod.Get, "/api/v1/auth/me", token);
        return (await Json(r)).GetProperty("id").GetGuid();
    }

    /// <summary>
    /// Relativo a hoy (reloj de la liga): m1 A-B en 2 días (árbitro R), m2 B-C vencido, m3 de un borrador mañana (árbitro R),
    /// m4 A-C finalizado con roja de un jugador de A (sanción por cumplir), m5 A-C en 10 días. Multas pendientes
    /// a B y a un jugador de A; una pagada a A.
    /// </summary>
    private Task<World> WorldAsync(Guid? referee) => Api.WithDbAsync(async db =>
    {
        var today = Api.Services.GetRequiredService<IClock>().Today;
        var season = new Season { Name = "T", StartDate = today.AddYears(-1), EndDate = today.AddYears(1) };
        var teams = TeamNames.Select(n => new Team { Name = n, Short = "XXX", Color = "#fff" }).ToArray();
        var (a, b, c) = (teams[0], teams[1], teams[2]);
        db.Add(season);
        db.Teams.AddRange(teams);
        var player = new Player { FirstName = "Ana", LastName = "Roja", TeamId = a.Id, Number = 4 };
        db.Players.Add(player);
        Tournament T(TournamentStatus status, string name)
        {
            var t = new Tournament { Name = name, Season = season, Format = TournamentFormat.Liga, Status = status, StartDate = season.StartDate, EndDate = season.EndDate };
            foreach (var (team, i) in teams.Select((x, i) => (x, i))) t.Teams.Add(new TournamentTeam { TeamId = team.Id, EnrollOrder = i });
            db.Tournaments.Add(t);
            return t;
        }
        var league = T(TournamentStatus.EnCurso, "Liga");
        var draft = T(TournamentStatus.Borrador, "Secreta");
        await db.SaveChangesAsync();
        Match Play(Tournament t, Team home, Team away, int days, MatchStatus status = MatchStatus.Programado, Guid? refereeId = null)
        {
            var m = new Match { TournamentId = t.Id, Stage = MatchStage.Liga, Round = 1, HomeId = home.Id, AwayId = away.Id, Date = today.AddDays(days), Time = new(16, 0), Status = status, RefereeId = refereeId };
            db.Matches.Add(m);
            return m;
        }
        var m1 = Play(league, a, b, 2, refereeId: referee);
        var m2 = Play(league, b, c, -3);
        var m3 = Play(draft, a, b, 1, refereeId: referee);
        var m4 = Play(league, a, c, -10, MatchStatus.Finalizado);
        var red = new MatchEvent { Match = m4, Type = MatchEventType.Roja, Minute = 30, TeamId = a.Id, PlayerId = player.Id, CreatedAt = DateTimeOffset.UtcNow };
        db.MatchEvents.Add(red);
        var m5 = Play(league, a, c, 10);
        var teamFine = new Fine { TeamId = b.Id, Amount = 5000, Reason = "x", Date = today };
        var playerFine = new Fine { PlayerId = player.Id, Amount = 3000, Reason = "x", Date = today };
        db.Fines.AddRange(teamFine, playerFine, new Fine { TeamId = a.Id, Amount = 1, Reason = "x", Date = today, Status = FineStatus.Pagada });
        await db.SaveChangesAsync();
        return new World(a.Id, b.Id, c.Id, m1.Id, m2.Id, m3.Id, m5.Id, teamFine.Id, playerFine.Id, red.Id);
    });

    private async Task<JsonElement> ListAsync(string? token)
    {
        using var r = await SendAsync(HttpMethod.Get, Url, token);
        Assert.Equal(HttpStatusCode.OK, r.StatusCode);
        Assert.Contains("no-store", r.Headers.CacheControl?.ToString() ?? "", StringComparison.Ordinal);
        return await Json(r);
    }

    private async Task<string[]> IdsAsync(string? token) =>
        (await ListAsync(token)).EnumerateArray().Select(n => n.GetProperty("id").GetString()!).Order(StringComparer.Ordinal).ToArray();

    private static string[] Sorted(params string[] ids) => ids.Order(StringComparer.Ordinal).ToArray();

    private async Task<HttpStatusCode> ReadAsync(string? token, object body)
    {
        using var r = await SendAsync(HttpMethod.Post, $"{Url}/read", token, body);
        return r.StatusCode;
    }

    [Fact]
    public async Task CadaRolRecibeSoloLoQuePuedeConsultar()
    {
        var refereeToken = await TokenAsync(Role.Arbitro);
        var w = await WorldAsync(await UserIdAsync(refereeToken));
        var sanction = $"sancion:auto-roja-{w.RedEvent}";

        Assert.Equal(Sorted($"proximo:{w.M1}"), await IdsAsync(null));
        Assert.Equal(Sorted($"proximo:{w.M1}"), await IdsAsync(await TokenAsync(Role.Publico)));
        // Árbitro: su partido como asignado (no como próximo); el del borrador no es visible para él.
        Assert.Equal(Sorted($"arbitro:{w.M1}"), await IdsAsync(refereeToken));
        Assert.Equal(Sorted($"cerrar:{w.M2}", $"proximo:{w.M1}", $"proximo:{w.M3}", $"multa:{w.TeamFine}", $"multa:{w.PlayerFine}", sanction),
            await IdsAsync(await TokenAsync(Role.Organizador)));
        Assert.Equal(Sorted($"proximo:{w.M1}", $"multa:{w.PlayerFine}", sanction), await IdsAsync(await TokenAsync(Role.Delegado, w.A)));
        Assert.Equal(Sorted($"proximo:{w.M1}", $"multa:{w.TeamFine}"), await IdsAsync(await TokenAsync(Role.Delegado, w.B)));
        Assert.Empty(await IdsAsync(await TokenAsync(Role.Delegado, w.C)));

        var org = await ListAsync(await TokenAsync(Role.Admin));
        var fine = org.EnumerateArray().Single(n => n.GetProperty("id").GetString() == $"multa:{w.PlayerFine}");
        Assert.Equal(("multa", "Ana Roja · $3.000", false), (fine.GetProperty("kind").GetString(), fine.GetProperty("description").GetString(), fine.GetProperty("read").GetBoolean()));
        Assert.Equal(w.M1, org.EnumerateArray().Single(n => n.GetProperty("id").GetString() == $"proximo:{w.M1}").GetProperty("matchId").GetGuid());
    }

    [Fact]
    public async Task ReflejaCambiosDeEstadoDeLosRecursos()
    {
        var refereeToken = await TokenAsync(Role.Arbitro);
        var w = await WorldAsync(await UserIdAsync(refereeToken));
        var org = await TokenAsync(Role.Organizador);
        await Api.WithDbAsync(async db =>
        {
            (await db.Fines.SingleAsync(f => f.Id == w.TeamFine)).Status = FineStatus.Pagada;
            (await db.Matches.SingleAsync(m => m.Id == w.M1)).Status = MatchStatus.Cancelado;
            (await db.Matches.SingleAsync(m => m.Id == w.M2)).Status = MatchStatus.Suspendido;
            // A juega después de la roja: la sanción queda cumplida.
            var m5 = await db.Matches.SingleAsync(m => m.Id == w.M5);
            (m5.Date, m5.Status) = (m5.Date.AddDays(-15), MatchStatus.Finalizado);
            return await db.SaveChangesAsync();
        });
        Assert.Equal(Sorted($"proximo:{w.M3}", $"multa:{w.PlayerFine}"), await IdsAsync(org));
        Assert.Empty(await IdsAsync(refereeToken));
        Assert.Empty(await IdsAsync(null));
    }

    [Fact]
    public async Task LecturaPorUsuarioSoloDeSusNotificacionesEIdempotente()
    {
        var w = await WorldAsync(null);
        var delegateA = await TokenAsync(Role.Delegado, w.A);
        var sanction = $"sancion:auto-roja-{w.RedEvent}";
        // Ids ajenos (multa de B) o inexistentes se ignoran: no se guardan ni revelan nada.
        Assert.Equal(HttpStatusCode.NoContent, await ReadAsync(delegateA, new { ids = new[] { $"proximo:{w.M1}", sanction, $"multa:{w.TeamFine}", "multa:no-existe", $"proximo:{w.M1}" } }));
        Assert.Equal(HttpStatusCode.NoContent, await ReadAsync(delegateA, new { ids = new[] { $"proximo:{w.M1}" } }));

        var list = await ListAsync(delegateA);
        Assert.Equal(Sorted($"proximo:{w.M1}", sanction), list.EnumerateArray().Where(n => n.GetProperty("read").GetBoolean()).Select(n => n.GetProperty("id").GetString()!).Order(StringComparer.Ordinal));
        var id = await UserIdAsync(delegateA);
        Assert.Equal(Sorted($"proximo:{w.M1}", sanction), (await Api.WithDbAsync(db => db.NotificationReads.Where(r => r.UserId == id).Select(r => r.NotificationId).ToListAsync())).Order(StringComparer.Ordinal));

        // Lectura masiva: todas las visibles de una vez; otros usuarios no se ven afectados.
        var all = (await ListAsync(delegateA)).EnumerateArray().Select(n => n.GetProperty("id").GetString()).ToArray();
        Assert.Equal(HttpStatusCode.NoContent, await ReadAsync(delegateA, new { ids = all }));
        Assert.All((await ListAsync(delegateA)).EnumerateArray(), n => Assert.True(n.GetProperty("read").GetBoolean()));
        Assert.All((await ListAsync(await TokenAsync(Role.Organizador))).EnumerateArray(), n => Assert.False(n.GetProperty("read").GetBoolean()));
        Assert.All((await ListAsync(null)).EnumerateArray(), n => Assert.False(n.GetProperty("read").GetBoolean()));
        Assert.Equal(3, await Api.WithDbAsync(db => db.NotificationReads.CountAsync()));
    }

    [Fact]
    public async Task LecturaValidaEntradaYExigeSesion()
    {
        var w = await WorldAsync(null);
        var token = await TokenAsync(Role.Organizador);
        Assert.Equal(HttpStatusCode.Unauthorized, await ReadAsync(null, new { ids = new[] { $"proximo:{w.M1}" } }));
        foreach (var body in new object[]
        {
            new { ids = Array.Empty<string>() },
            new { },
            new { ids = Enumerable.Range(0, 201).Select(i => $"multa:{i}").ToArray() },
            new { ids = new[] { "sin-tipo" } },
            new { ids = new[] { $"multa:{new string('x', 80)}" } },
            new { ids = new[] { $"proximo:{w.M1}" }, userId = Guid.NewGuid() },
            "{\"ids\":[null]}",
        })
            Assert.Equal(HttpStatusCode.BadRequest, await ReadAsync(token, body));
        Assert.Equal(0, await Api.WithDbAsync(db => db.NotificationReads.CountAsync()));
    }

    [Fact]
    public async Task SinDatosPrivadosParaPublico()
    {
        var w = await WorldAsync(null);
        var body = (await ListAsync(null)).ToString();
        foreach (var secret in new[] { "multa", "sancion", "cerrar", "Ana", "Secreta", w.M3.ToString() })
            Assert.DoesNotContain(secret, body, StringComparison.Ordinal);
    }
}
