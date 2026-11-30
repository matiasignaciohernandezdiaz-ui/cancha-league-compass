using CanchaPro.Application.Matches;
using CanchaPro.Domain;

namespace CanchaPro.Application.Tournaments;

/// <summary>Partido a crear (siempre "programado", sin resultado).</summary>
public sealed record NewMatch(MatchStage Stage, int Round, int? Group, Guid HomeId, Guid AwayId, DateOnly Date, int? BracketSlot = null);

/// <summary>Partido existente del torneo con su marcador derivado (null si no tiene).</summary>
public sealed record ScoredMatch(
    MatchStage Stage, int Round, int? Group, int? BracketSlot, Guid HomeId, Guid AwayId, DateOnly Date, TimeOnly Time,
    MatchStatus Status, Score? Score, int? HomePenalties, int? AwayPenalties);

/// <summary>
/// Generación de calendarios con funciones puras: la misma entrada produce siempre el mismo calendario.
/// </summary>
public static class Fixtures
{
    public static readonly TimeOnly DefaultTime = new(16, 0);
    public const string DefaultVenue = "Por definir";

    /// <summary>Todos contra todos (método del círculo) con localía equilibrada; impar ⇒ un descanso por jornada.</summary>
    public static List<List<(Guid Home, Guid Away)>> RoundRobin(IReadOnlyList<Guid> teamIds)
    {
        var ids = new List<Guid?>(teamIds.Select(t => (Guid?)t));
        if (ids.Count % 2 == 1) ids.Add(null);
        var n = ids.Count;
        var rounds = new List<List<(Guid, Guid)>>();
        if (n < 2) return rounds;
        var homes = new Dictionary<Guid, int>();
        var lastWasHome = new Dictionary<Guid, bool>();
        var fix = ids[0];
        var rest = ids.Skip(1).ToList();
        for (var r = 0; r < n - 1; r++)
        {
            var arr = new List<Guid?> { fix };
            arr.AddRange(rest);
            var pairs = new List<(Guid, Guid)>();
            for (var i = 0; i < n / 2; i++)
            {
                if (arr[i] is not { } a || arr[n - 1 - i] is not { } b) continue; // descanso
                var ha = homes.GetValueOrDefault(a);
                var hb = homes.GetValueOrDefault(b);
                // Sin partido previo no hay valor: dos equipos sin historial cuentan como iguales.
                bool? la = lastWasHome.TryGetValue(a, out var va) ? va : null;
                bool? lb = lastWasHome.TryGetValue(b, out var vb) ? vb : null;
                var aHome = ha != hb ? ha < hb : la == lb ? r % 2 == 0 : !(la ?? false);
                var (home, away) = aHome ? (a, b) : (b, a);
                homes[home] = homes.GetValueOrDefault(home) + 1;
                lastWasHome[home] = true;
                lastWasHome[away] = false;
                pairs.Add((home, away));
            }
            rounds.Add(pairs);
            rest = [rest[^1], .. rest.Take(rest.Count - 1)];
        }
        return rounds;
    }

    /// <summary>Primera ronda: el primero contra el último, el segundo contra el penúltimo…</summary>
    public static List<(Guid Home, Guid Away)> SeedPairs(IReadOnlyList<Guid> seeded)
    {
        var pairs = new List<(Guid, Guid)>();
        for (var i = 0; i < seeded.Count / 2; i++) pairs.Add((seeded[i], seeded[seeded.Count - 1 - i]));
        return pairs;
    }

    /// <summary>
    /// Calendario inicial (sin las comprobaciones de estado/existencia,
    /// que hace el servicio). Devuelve los partidos o el error de fechas.
    /// </summary>
    public static (List<NewMatch>? Matches, string? Error) Schedule(
        TournamentFormat format, DateOnly start, DateOnly end, IReadOnlyList<Guid> teamIds, IReadOnlyList<IReadOnlyList<Guid>>? groups)
    {
        var matches = format switch
        {
            TournamentFormat.Liga => RoundRobin(teamIds)
                .SelectMany((pairs, r) => pairs.Select(p => new NewMatch(MatchStage.Liga, r + 1, null, p.Home, p.Away, start.AddDays(r * 7)))).ToList(),
            TournamentFormat.Grupos => groups!
                .SelectMany((g, gi) => RoundRobin(g)
                    .SelectMany((pairs, r) => pairs.Select(p => new NewMatch(MatchStage.Grupo, r + 1, gi, p.Home, p.Away, start.AddDays(r * 7))))).ToList(),
            _ => Knockout(SeedPairs(teamIds), 1, start),
        };
        return CheckDates(matches, start, end);
    }

    /// <summary>
    /// Siguiente ronda eliminatoria con los ganadores de la última ronda (en orden de BracketSlot), o los
    /// cruces tras la fase de grupos: 1.º de cada grupo, luego 2.º…, sembrados primero contra último.
    /// </summary>
    public static (List<NewMatch>? Matches, string? Error) NextRound(
        TournamentFormat format, DateOnly start, DateOnly end, int? qualifiersPerGroup,
        IReadOnlyList<IReadOnlyList<Guid>>? groups, IReadOnlyList<ScoredMatch> own)
    {
        if (format == TournamentFormat.Liga) return (null, "La liga no tiene rondas eliminatorias.");
        var ko = own.Where(m => m.Stage == MatchStage.Eliminatoria).ToList();
        var next = own.Aggregate(start, (d, m) => m.Date > d ? m.Date : d).AddDays(7);

        if (ko.Count == 0)
        {
            if (format != TournamentFormat.Grupos) return (null, "Primero genera las llaves.");
            var group = own.Where(m => m.Stage == MatchStage.Grupo).ToList();
            if (group.Count == 0) return (null, "Primero genera la fase de grupos.");
            var open = group.Count(m => m.Status is not (MatchStatus.Finalizado or MatchStatus.Cancelado));
            if (open > 0) return (null, $"Faltan {open} partidos de grupos por finalizar.");
            var tables = (groups ?? []).Select((teams, g) => Standings.Compute(teams, group
                .Where(m => m.Group == g && m.Status == MatchStatus.Finalizado && m.Score is not null)
                .Select(m => new PlayedMatch(m.HomeId, m.AwayId, m.Date, m.Time, m.Score!)))).ToList();
            var qualifiers = new List<Guid>();
            for (var pos = 0; pos < (qualifiersPerGroup ?? 1); pos++)
                foreach (var table in tables) qualifiers.Add(table[pos].TeamId);
            return CheckDates(Knockout(SeedPairs(qualifiers), 1, next), start, end);
        }

        var lastRound = ko.Max(m => m.Round);
        var current = ko.Where(m => m.Round == lastRound).OrderBy(m => m.BracketSlot).ToList();
        var winners = current.Select(m => MatchRules.WinnerOf(m.Status, m.HomeId, m.AwayId, m.Score, m.HomePenalties, m.AwayPenalties)).ToList();
        if (current.Count == 1 && winners[0] is not null) return (null, "La final ya se jugó: el torneo tiene campeón.");
        if (winners.Any(w => w is null)) return (null, "Todos los partidos de la ronda deben estar finalizados con ganador.");
        var pairs = new List<(Guid, Guid)>();
        for (var i = 0; i + 1 < winners.Count; i += 2) pairs.Add((winners[i]!.Value, winners[i + 1]!.Value));
        return CheckDates(Knockout(pairs, lastRound + 1, next), start, end);
    }

    private static List<NewMatch> Knockout(IEnumerable<(Guid Home, Guid Away)> pairs, int round, DateOnly date) =>
        pairs.Select((p, slot) => new NewMatch(MatchStage.Eliminatoria, round, null, p.Home, p.Away, date, slot)).ToList();

    private static (List<NewMatch>? Matches, string? Error) CheckDates(List<NewMatch> matches, DateOnly start, DateOnly end)
    {
        var last = matches.Aggregate(start, (d, m) => m.Date > d ? m.Date : d);
        return last > end
            ? (null, $"El calendario termina el {last:yyyy-MM-dd}, después del cierre del torneo ({end:yyyy-MM-dd}). Amplía las fechas del torneo.")
            : (matches, null);
    }
}
