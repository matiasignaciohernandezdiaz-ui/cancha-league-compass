using CanchaPro.Application.Matches;
using CanchaPro.Domain.Security;

namespace CanchaPro.Application.Statistics;

public sealed record StandingRowDto(Guid TeamId, int Played, int Won, int Drawn, int Lost, int GoalsFor, int GoalsAgainst, int Points, int? Group);

public sealed record BracketRoundDto(int Round, IReadOnlyList<MatchDto> Matches);

/// <summary>Liga: filas. Grupos: filas con su grupo y llaves si existen. Eliminación: solo llaves.</summary>
public sealed record StandingsDto(IReadOnlyList<StandingRowDto> Rows, IReadOnlyList<BracketRoundDto>? Rounds);

public sealed record PlayerStatsDto(Guid PlayerId, int Matches, int Goals, int Assists, int Yellow, int Red);

public sealed record TeamPerformanceDto(
    Guid TeamId, int Played, int Won, int Drawn, int Lost, int GoalsFor, int GoalsAgainst, int Points,
    int Yellow, int Red, int CleanSheets, int WinRate);

public sealed record DashboardSummaryDto(
    int Teams, int ActiveTeams, int Players, int ActiveTournaments, IReadOnlyList<string> ActiveTournamentNames, int MatchesPlayed, int Goals);

/// <summary>Alcance de las estadísticas agregadas: un torneo, una temporada o todo.</summary>
public sealed record StatsQuery(Guid? TournamentId, Guid? SeasonId, Guid? TeamId);

public interface IStatisticsService
{
    Task<StandingsDto?> StandingsAsync(Guid tournamentId, Actor actor, CancellationToken ct);
    Task<IReadOnlyList<PlayerStatsDto>> PlayersAsync(StatsQuery query, CancellationToken ct);
    Task<IReadOnlyList<TeamPerformanceDto>> TeamsAsync(StatsQuery query, CancellationToken ct);
    Task<DashboardSummaryDto> SummaryAsync(CancellationToken ct);
}
