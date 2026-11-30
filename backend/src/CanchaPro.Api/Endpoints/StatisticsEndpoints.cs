using CanchaPro.Application;
using CanchaPro.Application.Statistics;

namespace CanchaPro.Api.Endpoints;

/// <summary>Clasificación y estadísticas: rutas públicas de solo lectura.</summary>
public static class StatisticsEndpoints
{
    public static RouteGroupBuilder MapStatistics(this RouteGroupBuilder group)
    {
        group.MapGet("/tournaments/{tournamentId:guid}/standings", async (Guid tournamentId, IStatisticsService s, ICurrentUser user, CancellationToken ct) =>
            await s.StandingsAsync(tournamentId, user.Actor, ct) is { } standings
                ? Results.Ok(standings)
                : Results.Problem(title: "Recurso no encontrado.", statusCode: StatusCodes.Status404NotFound)).AllowAnonymous();

        group.MapGet("/stats/players", async (Guid? tournamentId, Guid? seasonId, Guid? teamId, IStatisticsService s, CancellationToken ct) =>
            Results.Ok(await s.PlayersAsync(new StatsQuery(tournamentId, seasonId, teamId), ct))).AllowAnonymous();

        group.MapGet("/stats/teams", async (Guid? tournamentId, Guid? seasonId, Guid? teamId, IStatisticsService s, CancellationToken ct) =>
            Results.Ok(await s.TeamsAsync(new StatsQuery(tournamentId, seasonId, teamId), ct))).AllowAnonymous();

        group.MapGet("/dashboard/summary", async (IStatisticsService s, CancellationToken ct) =>
            Results.Ok(await s.SummaryAsync(ct))).AllowAnonymous();

        return group;
    }
}
