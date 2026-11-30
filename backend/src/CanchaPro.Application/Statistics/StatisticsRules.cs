using System.Globalization;
using CanchaPro.Application.Matches;
using CanchaPro.Application.Tournaments;
using CanchaPro.Domain;

namespace CanchaPro.Application.Statistics;

/// <summary>Partido finalizado con su marcador derivado.</summary>
public sealed record FinishedMatch(Guid Id, Guid HomeId, Guid AwayId, DateOnly Date, TimeOnly Time, Score Score);

public sealed record StatEvent(Guid MatchId, MatchEventType Type, Guid TeamId, Guid PlayerId, Guid? AssistPlayerId);

public sealed record SquadEntry(Guid MatchId, Guid PlayerId);

public sealed record PlayerName(Guid Id, string FirstName, string LastName);

/// <summary>Estadísticas derivadas de partidos finalizados, convocatorias y eventos (nada se guarda).</summary>
public static class StatisticsRules
{
    private static readonly StringComparer Spanish = StringComparer.Create(CultureInfo.GetCultureInfo("es"), ignoreCase: false);

    /// <summary>
    /// Partido jugado = finalizado y convocado. Goles sin autogoles; asistencias de los goles.
    /// Solo jugadores con actividad, por goles y luego apellido y nombre (es) e id.
    /// </summary>
    public static IReadOnlyList<PlayerStatsDto> Players(
        IReadOnlyList<PlayerName> players, IReadOnlyCollection<FinishedMatch> matches, IEnumerable<SquadEntry> squads, IEnumerable<StatEvent> events)
    {
        var finished = matches.Select(m => m.Id).ToHashSet();
        var stats = new Dictionary<Guid, int[]>(); // partidos, goles, asistencias, amarillas, rojas
        int[] Of(Guid id) => stats.TryGetValue(id, out var s) ? s : stats[id] = new int[5];

        foreach (var s in squads.Where(s => finished.Contains(s.MatchId))) Of(s.PlayerId)[0]++;
        foreach (var e in events.Where(e => finished.Contains(e.MatchId)))
        {
            if (e.Type == MatchEventType.Gol)
            {
                Of(e.PlayerId)[1]++;
                if (e.AssistPlayerId is { } a) Of(a)[2]++;
            }
            else if (e.Type == MatchEventType.Amarilla) Of(e.PlayerId)[3]++;
            else if (e.Type == MatchEventType.Roja) Of(e.PlayerId)[4]++;
        }

        return players
            .Where(p => stats.TryGetValue(p.Id, out var s) && s.Any(v => v > 0))
            .Select(p => (Player: p, Stats: stats[p.Id]))
            .OrderByDescending(x => x.Stats[1])
            .ThenBy(x => x.Player.LastName, Spanish).ThenBy(x => x.Player.FirstName, Spanish).ThenBy(x => x.Player.Id)
            .Select(x => new PlayerStatsDto(x.Player.Id, x.Stats[0], x.Stats[1], x.Stats[2], x.Stats[3], x.Stats[4]))
            .ToList();
    }

    /// <summary>Tabla de los equipos + tarjetas por equipo del evento, vallas invictas y % de victorias. Solo equipos con partidos.</summary>
    public static IReadOnlyList<TeamPerformanceDto> Teams(IReadOnlyList<Guid> teamIds, IReadOnlyCollection<FinishedMatch> matches, IEnumerable<StatEvent> events)
    {
        var finished = matches.Select(m => m.Id).ToHashSet();
        var cards = events.Where(e => finished.Contains(e.MatchId) && e.Type is MatchEventType.Amarilla or MatchEventType.Roja).ToList();
        return Standings.Compute(teamIds, matches.Select(m => new PlayedMatch(m.HomeId, m.AwayId, m.Date, m.Time, m.Score)))
            .Where(r => r.Played > 0)
            .Select(r => new TeamPerformanceDto(
                r.TeamId, r.Played, r.Won, r.Drawn, r.Lost, r.GoalsFor, r.GoalsAgainst, r.Points,
                cards.Count(e => e.TeamId == r.TeamId && e.Type == MatchEventType.Amarilla),
                cards.Count(e => e.TeamId == r.TeamId && e.Type == MatchEventType.Roja),
                matches.Count(m => (m.HomeId == r.TeamId && m.Score.Away == 0) || (m.AwayId == r.TeamId && m.Score.Home == 0)),
                WinRate(r.Won, r.Played)))
            .ToList();
    }

    /// <summary>Porcentaje entero de victorias; .5 se redondea hacia arriba, como Math.round.</summary>
    public static int WinRate(int won, int played) =>
        played == 0 ? 0 : (int)Math.Round(won * 100m / played, MidpointRounding.AwayFromZero);

    public static StandingRowDto Row(StandingRow r, int? group) =>
        new(r.TeamId, r.Played, r.Won, r.Drawn, r.Lost, r.GoalsFor, r.GoalsAgainst, r.Points, group);
}
