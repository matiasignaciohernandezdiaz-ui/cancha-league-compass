using CanchaPro.Application;
using CanchaPro.Application.Seasons;

namespace CanchaPro.Api.Endpoints;

/// <summary>GET /seasons (público) y POST/PUT/DELETE /seasons (competition.manage).</summary>
public static class SeasonsEndpoints
{
    public static RouteGroupBuilder MapSeasons(this RouteGroupBuilder group)
    {
        var g = group.MapGroup("/seasons");

        g.MapGet("/", async (ISeasonService s, CancellationToken ct) => TypedResults.Ok(await s.ListAsync(ct)))
            .AllowAnonymous();

        g.MapPost("/", async (SeasonRequest body, ISeasonService s, ICurrentUser user, HttpContext http, CancellationToken ct) =>
            (await s.CreateAsync(body, user.Actor, EndpointResults.Context(http), ct))
                .ToHttp(http, d => $"/api/v1/seasons/{d.Id}", d => d.Version))
            .RequireAuthorization();

        g.MapPut("/{seasonId:guid}", async (Guid seasonId, SeasonRequest body, ISeasonService s, ICurrentUser user, HttpContext http, CancellationToken ct) =>
            (await s.UpdateAsync(seasonId, body, EndpointResults.IfMatch(http), user.Actor, EndpointResults.Context(http), ct))
                .ToHttp(http, etag: d => d.Version))
            .RequireAuthorization();

        g.MapDelete("/{seasonId:guid}", async (Guid seasonId, ISeasonService s, ICurrentUser user, HttpContext http, CancellationToken ct) =>
            (await s.DeleteAsync(seasonId, user.Actor, EndpointResults.Context(http), ct)).ToHttp(http))
            .RequireAuthorization();

        return group;
    }
}
