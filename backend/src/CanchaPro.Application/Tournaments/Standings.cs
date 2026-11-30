using CanchaPro.Application.Matches;

namespace CanchaPro.Application.Tournaments;

/// <summary>Partido finalizado con marcador, para la tabla.</summary>
public sealed record PlayedMatch(Guid HomeId, Guid AwayId, DateOnly Date, TimeOnly Time, Score Score);

public sealed record StandingRow(Guid TeamId, int Played, int Won, int Drawn, int Lost, int GoalsFor, int GoalsAgainst)
{
    public int GoalDifference => GoalsFor - GoalsAgainst;
    public int Points => Won * 3 + Drawn;
}

public static class Standings
{
    /// <summary>
    /// 3 puntos por victoria y 1 por empate. Desempate: puntos, diferencia de goles, goles a favor; a igualdad
    /// se conserva el orden de entrada (orden de inscripción o del grupo), con un orden estable.
    /// </summary>
    public static IReadOnlyList<StandingRow> Compute(IReadOnlyList<Guid> teamIds, IEnumerable<PlayedMatch> matches)
    {
        var rows = teamIds.ToDictionary(id => id, id => new int[6]); // pj, g, e, p, gf, gc
        foreach (var m in matches.OrderBy(m => m.Date).ThenBy(m => m.Time))
        {
            if (!rows.TryGetValue(m.HomeId, out var h) || !rows.TryGetValue(m.AwayId, out var a)) continue;
            var (hg, ag) = (m.Score.Home, m.Score.Away);
            h[0]++; a[0]++;
            h[4] += hg; h[5] += ag; a[4] += ag; a[5] += hg;
            if (hg > ag) { h[1]++; a[3]++; }
            else if (hg < ag) { a[1]++; h[3]++; }
            else { h[2]++; a[2]++; }
        }
        return teamIds
            .Select(id => rows[id])
            .Select((r, i) => new StandingRow(teamIds[i], r[0], r[1], r[2], r[3], r[4], r[5]))
            .OrderByDescending(r => r.Points).ThenByDescending(r => r.GoalDifference).ThenByDescending(r => r.GoalsFor)
            .ToList();
    }
}
