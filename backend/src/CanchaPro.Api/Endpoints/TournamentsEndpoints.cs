using CanchaPro.Application;
using CanchaPro.Application.Tournaments;
using CanchaPro.Domain;

namespace CanchaPro.Api.Endpoints;

/// <summary>
/// Torneos. Lectura pública (borradores: 404 sin tournament.viewDraft).
/// Escritura: competition.manage.
/// </summary>
public static class TournamentsEndpoints
{
    public static RouteGroupBuilder MapTournaments(this RouteGroupBuilder group)
    {
        var g = group.MapGroup("/tournaments");

        g.MapGet("/", async (string? q, Guid? seasonId, string? format, string? status, ITournamentService s, ICurrentUser user, HttpContext http, CancellationToken ct) =>
        {
            if (!QueryValues.TryEnum<TournamentFormat>(http, format, out var f)) return QueryValues.Invalid("format", "Formato no válido.");
            if (!QueryValues.TryEnum<TournamentStatus>(http, status, out var st)) return QueryValues.Invalid("status", "Estado no válido.");
            return Results.Ok(await s.ListAsync(new TournamentQuery(q, seasonId, f, st), user.Actor, ct));
        }).AllowAnonymous();

        g.MapGet("/{tournamentId:guid}", async (Guid tournamentId, ITournamentService s, ICurrentUser user, HttpContext http, CancellationToken ct) =>
        {
            var t = await s.GetAsync(tournamentId, user.Actor, ct);
            if (t is null) return Results.Problem(title: "Recurso no encontrado.", statusCode: StatusCodes.Status404NotFound);
            if (t.Version is { } v) http.Response.Headers.ETag = $"\"{v}\"";
            return Results.Ok(t);
        }).AllowAnonymous();

        g.MapPost("/", async (TournamentRequest body, ITournamentService s, ICurrentUser user, HttpContext http, CancellationToken ct) =>
            (await s.CreateAsync(body, user.Actor, EndpointResults.Context(http), ct))
                .ToHttp(http, d => $"/api/v1/tournaments/{d.Id}", d => d.Version)).RequireAuthorization();

        g.MapPut("/{tournamentId:guid}", async (Guid tournamentId, TournamentRequest body, ITournamentService s, ICurrentUser user, HttpContext http, CancellationToken ct) =>
            (await s.UpdateAsync(tournamentId, body, EndpointResults.IfMatch(http), user.Actor, EndpointResults.Context(http), ct))
                .ToHttp(http, etag: d => d.Version)).RequireAuthorization();

        g.MapDelete("/{tournamentId:guid}", async (Guid tournamentId, ITournamentService s, ICurrentUser user, HttpContext http, CancellationToken ct) =>
            (await s.DeleteAsync(tournamentId, user.Actor, EndpointResults.Context(http), ct)).ToHttp(http)).RequireAuthorization();

        g.MapPatch("/{tournamentId:guid}/status", async (Guid tournamentId, StatusChangeRequest<TournamentStatus> body, ITournamentService s, ICurrentUser user, HttpContext http, CancellationToken ct) =>
            (await s.ChangeStatusAsync(tournamentId, body.Status, EndpointResults.IfMatch(http), user.Actor, EndpointResults.Context(http), ct))
                .ToHttp(http, etag: d => d.Version)).RequireAuthorization();

        g.MapPost("/{tournamentId:guid}/teams", async (Guid tournamentId, InscriptionRequest body, ITournamentService s, ICurrentUser user, HttpContext http, CancellationToken ct) =>
            (await s.EnrollAsync(tournamentId, body.TeamId, user.Actor, EndpointResults.Context(http), ct))
                .ToHttp(http, etag: d => d.Version)).RequireAuthorization();

        g.MapDelete("/{tournamentId:guid}/teams/{teamId:guid}", async (Guid tournamentId, Guid teamId, ITournamentService s, ICurrentUser user, HttpContext http, CancellationToken ct) =>
            (await s.WithdrawAsync(tournamentId, teamId, user.Actor, EndpointResults.Context(http), ct))
                .ToHttp(http, etag: d => d.Version)).RequireAuthorization();

        g.MapPut("/{tournamentId:guid}/groups", async (Guid tournamentId, GroupsRequest body, ITournamentService s, ICurrentUser user, HttpContext http, CancellationToken ct) =>
            (await s.SetGroupsAsync(tournamentId, body.Groups, EndpointResults.IfMatch(http), user.Actor, EndpointResults.Context(http), ct))
                .ToHttp(http, etag: d => d.Version)).RequireAuthorization();

        g.MapPost("/{tournamentId:guid}/schedule", async (Guid tournamentId, ITournamentService s, ICurrentUser user, HttpContext http, CancellationToken ct) =>
            (await s.GenerateScheduleAsync(tournamentId, user.Actor, EndpointResults.Context(http), ct)).ToHttp(http)).RequireAuthorization();

        g.MapPost("/{tournamentId:guid}/next-round", async (Guid tournamentId, ITournamentService s, ICurrentUser user, HttpContext http, CancellationToken ct) =>
            (await s.GenerateNextRoundAsync(tournamentId, user.Actor, EndpointResults.Context(http), ct)).ToHttp(http)).RequireAuthorization();

        return group;
    }
}
