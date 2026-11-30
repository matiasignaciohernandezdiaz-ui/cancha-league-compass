using CanchaPro.Application;
using CanchaPro.Application.Teams;
using CanchaPro.Domain;

namespace CanchaPro.Api.Endpoints;

/// <summary>GET /teams, GET /teams/{id} (públicos); POST/PUT/DELETE con team.create/edit/delete.</summary>
public static class TeamsEndpoints
{
    public static RouteGroupBuilder MapTeams(this RouteGroupBuilder group)
    {
        var g = group.MapGroup("/teams");

        g.MapGet("/", async (string? q, string? status, ITeamService s, HttpContext http, CancellationToken ct) =>
        {
            if (!QueryValues.TryEnum<TeamStatus>(http, status, out var parsed)) return QueryValues.Invalid("status", "Estado no válido.");
            return Results.Ok(await s.ListAsync(new TeamQuery(q, parsed), ct));
        }).AllowAnonymous();

        g.MapGet("/{teamId:guid}", async (Guid teamId, ITeamService s, HttpContext http, CancellationToken ct) =>
        {
            var team = await s.GetAsync(teamId, ct);
            if (team is null) return Results.Problem(title: "Recurso no encontrado.", statusCode: StatusCodes.Status404NotFound);
            if (team.Version is { } v) http.Response.Headers.ETag = $"\"{v}\"";
            return Results.Ok(team);
        }).AllowAnonymous();

        // Escudo subido (público como el equipo). URL versionada (?v=huella) ⇒ caché larga.
        g.MapGet("/{teamId:guid}/crest", async (Guid teamId, ITeamService s, HttpContext http, CancellationToken ct) =>
            EndpointResults.Image(http, await s.GetCrestAsync(teamId, ct), "public, max-age=86400")).AllowAnonymous();

        g.MapPost("/", async (TeamRequest body, ITeamService s, ICurrentUser user, HttpContext http, CancellationToken ct) =>
            (await s.CreateAsync(body, user.Actor, EndpointResults.Context(http), ct))
                .ToHttp(http, d => $"/api/v1/teams/{d.Id}", d => d.Version))
            .RequireAuthorization();

        g.MapPut("/{teamId:guid}", async (Guid teamId, TeamRequest body, ITeamService s, ICurrentUser user, HttpContext http, CancellationToken ct) =>
            (await s.UpdateAsync(teamId, body, EndpointResults.IfMatch(http), user.Actor, EndpointResults.Context(http), ct))
                .ToHttp(http, etag: d => d.Version))
            .RequireAuthorization();

        g.MapDelete("/{teamId:guid}", async (Guid teamId, ITeamService s, ICurrentUser user, HttpContext http, CancellationToken ct) =>
            (await s.DeleteAsync(teamId, user.Actor, EndpointResults.Context(http), ct)).ToHttp(http))
            .RequireAuthorization();

        return group;
    }
}
