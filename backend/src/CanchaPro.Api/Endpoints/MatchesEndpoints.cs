using CanchaPro.Application;
using CanchaPro.Application.Matches;
using CanchaPro.Application.Tournaments;
using CanchaPro.Domain;

namespace CanchaPro.Api.Endpoints;

public static class MatchesEndpoints
{
    private static readonly string[] Sorts = ["date", "-date"];

    public static RouteGroupBuilder MapMatches(this RouteGroupBuilder group)
    {
        var g = group.MapGroup("/matches");

        g.MapGet("/", async (int? page, int? pageSize, string? q, string? sort, Guid? tournamentId, Guid? seasonId, Guid? teamId,
            string? status, string? view, DateOnly? from, DateOnly? to, IMatchService s, ICurrentUser user, HttpContext http, CancellationToken ct) =>
        {
            if (!QueryValues.TryEnum<MatchStatus>(http, status, out var st)) return QueryValues.Invalid("status", "Estado no válido.");
            if (view is not null && !MatchRules.Views.ContainsKey(view)) return QueryValues.Invalid("view", "Vista no válida.");
            if (sort is not null && !Sorts.Contains(sort)) return QueryValues.Invalid("sort", "Orden no válido.");
            var query = new MatchQuery(page ?? 1, pageSize ?? 20, q, sort, tournamentId, seasonId, teamId, st, view, from, to);
            return Results.Ok(await s.ListAsync(query, user.Actor, ct));
        }).AllowAnonymous();

        g.MapGet("/{matchId:guid}", async (Guid matchId, IMatchService s, ICurrentUser user, HttpContext http, CancellationToken ct) =>
        {
            var m = await s.GetAsync(matchId, user.Actor, ct);
            if (m is null) return Results.Problem(title: "Recurso no encontrado.", statusCode: StatusCodes.Status404NotFound);
            if (m.Version is { } v) http.Response.Headers.ETag = $"\"{v}\"";
            return Results.Ok(m);
        }).AllowAnonymous();

        g.MapGet("/{matchId:guid}/events", async (Guid matchId, IMatchService s, ICurrentUser user, CancellationToken ct) =>
            await s.EventsAsync(matchId, user.Actor, ct) is { } events
                ? Results.Ok(events)
                : Results.Problem(title: "Recurso no encontrado.", statusCode: StatusCodes.Status404NotFound)).AllowAnonymous();

        g.MapPost("/", async (MatchRequest body, IMatchService s, ICurrentUser user, HttpContext http, CancellationToken ct) =>
            (await s.CreateAsync(body, user.Actor, EndpointResults.Context(http), ct))
                .ToHttp(http, d => $"/api/v1/matches/{d.Id}", d => d.Version)).RequireAuthorization();

        g.MapPut("/{matchId:guid}", async (Guid matchId, MatchRequest body, IMatchService s, ICurrentUser user, HttpContext http, CancellationToken ct) =>
            (await s.UpdateAsync(matchId, body, EndpointResults.IfMatch(http), user.Actor, EndpointResults.Context(http), ct))
                .ToHttp(http, etag: d => d.Version)).RequireAuthorization();

        g.MapDelete("/{matchId:guid}", async (Guid matchId, IMatchService s, ICurrentUser user, HttpContext http, CancellationToken ct) =>
            (await s.DeleteAsync(matchId, user.Actor, EndpointResults.Context(http), ct)).ToHttp(http)).RequireAuthorization();

        g.MapPatch("/{matchId:guid}/status", async (Guid matchId, StatusChangeRequest<MatchStatus> body, IMatchService s, ICurrentUser user, HttpContext http, CancellationToken ct) =>
            (await s.ChangeStatusAsync(matchId, body.Status, EndpointResults.IfMatch(http), user.Actor, EndpointResults.Context(http), ct))
                .ToHttp(http, etag: d => d.Version)).RequireAuthorization();

        g.MapPut("/{matchId:guid}/squads", async (Guid matchId, SquadRequest body, IMatchService s, ICurrentUser user, HttpContext http, CancellationToken ct) =>
            (await s.SetSquadAsync(matchId, body, user.Actor, EndpointResults.Context(http), ct))
                .ToHttp(http, etag: d => d.Version)).RequireAuthorization();

        g.MapPost("/{matchId:guid}/events", async (Guid matchId, MatchEventRequest body, IMatchService s, ICurrentUser user, HttpContext http, CancellationToken ct) =>
            (await s.AddEventAsync(matchId, body, user.Actor, EndpointResults.Context(http), ct))
                .ToHttp(http, d => $"/api/v1/matches/{matchId}/events/{d.Id}")).RequireAuthorization();

        g.MapDelete("/{matchId:guid}/events/{eventId:guid}", async (Guid matchId, Guid eventId, IMatchService s, ICurrentUser user, HttpContext http, CancellationToken ct) =>
            (await s.RemoveEventAsync(matchId, eventId, user.Actor, EndpointResults.Context(http), ct))
                .ToHttp(http, etag: d => d.Version)).RequireAuthorization();

        g.MapPut("/{matchId:guid}/notes", async (Guid matchId, NotesRequest body, IMatchService s, ICurrentUser user, HttpContext http, CancellationToken ct) =>
            (await s.SetNotesAsync(matchId, body.Notes, user.Actor, EndpointResults.Context(http), ct))
                .ToHttp(http, etag: d => d.Version)).RequireAuthorization();

        g.MapPut("/{matchId:guid}/penalties", async (Guid matchId, PenaltiesRequest body, IMatchService s, ICurrentUser user, HttpContext http, CancellationToken ct) =>
            (await s.SetPenaltiesAsync(matchId, body, user.Actor, EndpointResults.Context(http), ct))
                .ToHttp(http, etag: d => d.Version)).RequireAuthorization();

        return group;
    }
}
