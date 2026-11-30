using CanchaPro.Application;
using CanchaPro.Application.Common;
using CanchaPro.Application.Players;
using CanchaPro.Domain;

namespace CanchaPro.Api.Endpoints;

/// <summary>GET /players (paginado), GET /players/{id}, GET /players/{id}/photo y POST/PUT/DELETE.</summary>
public static class PlayersEndpoints
{
    public static RouteGroupBuilder MapPlayers(this RouteGroupBuilder group)
    {
        var g = group.MapGroup("/players");

        // Lectura pública; el actor (si hay sesión) decide si se incluye birthDate.
        g.MapGet("/", async (int? page, int? pageSize, string? q, string? sort, Guid? teamId, string? position, string? status,
            IPlayerService s, ICurrentUser user, HttpContext http, CancellationToken ct) =>
        {
            if (!QueryValues.TryEnum<Position>(http, position, out var pos)) return QueryValues.Invalid("position", "Posición no válida.");
            if (!QueryValues.TryEnum<PlayerStatus>(http, status, out var st)) return QueryValues.Invalid("status", "Estado no válido.");
            if (sort is not null && !PlayerRules.Sorts.Contains(sort)) return QueryValues.Invalid("sort", "Orden no válido.");
            var query = new PlayerQuery(page ?? 1, pageSize ?? 20, q, sort, teamId, pos, st);
            return Results.Ok(await s.ListAsync(query, user.Actor, ct));
        }).AllowAnonymous();

        g.MapGet("/{playerId:guid}", async (Guid playerId, IPlayerService s, ICurrentUser user, HttpContext http, CancellationToken ct) =>
        {
            var player = await s.GetAsync(playerId, user.Actor, ct);
            if (player is null) return Results.Problem(title: "Recurso no encontrado.", statusCode: StatusCodes.Status404NotFound);
            if (player.Version is { } v) http.Response.Headers.ETag = $"\"{v}\"";
            return Results.Ok(player);
        }).AllowAnonymous();

        // Foto: misma visibilidad que el jugador. "private": no se guarda en cachés compartidas (dato personal).
        g.MapGet("/{playerId:guid}/photo", async (Guid playerId, IPlayerService s, HttpContext http, CancellationToken ct) =>
            EndpointResults.Image(http, await s.GetPhotoAsync(playerId, ct), "private, max-age=3600")).AllowAnonymous();

        g.MapPost("/", async (PlayerRequest body, IPlayerService s, ICurrentUser user, HttpContext http, CancellationToken ct) =>
            (await s.CreateAsync(body, user.Actor, EndpointResults.Context(http), ct))
                .ToHttp(http, d => $"/api/v1/players/{d.Id}", d => d.Version))
            .RequireAuthorization();

        g.MapPut("/{playerId:guid}", async (Guid playerId, PlayerRequest body, IPlayerService s, ICurrentUser user, HttpContext http, CancellationToken ct) =>
            (await s.UpdateAsync(playerId, body, EndpointResults.IfMatch(http), user.Actor, EndpointResults.Context(http), ct))
                .ToHttp(http, etag: d => d.Version))
            .RequireAuthorization();

        g.MapDelete("/{playerId:guid}", async (Guid playerId, IPlayerService s, ICurrentUser user, HttpContext http, CancellationToken ct) =>
            (await s.DeleteAsync(playerId, user.Actor, EndpointResults.Context(http), ct)).ToHttp(http))
            .RequireAuthorization();

        return group;
    }
}
