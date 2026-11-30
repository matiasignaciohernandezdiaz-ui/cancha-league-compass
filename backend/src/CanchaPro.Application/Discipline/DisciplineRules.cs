using CanchaPro.Application.Common;
using CanchaPro.Domain;

namespace CanchaPro.Application.Discipline;

/// <summary>Partido finalizado de un torneo publicado.</summary>
public sealed record DisciplineMatch(Guid Id, Guid TournamentId, Guid HomeId, Guid AwayId, DateOnly Date, TimeOnly Time);

public sealed record DisciplineEvent(Guid Id, Guid MatchId, MatchEventType Type, int Minute, DateTimeOffset CreatedAt, Guid TeamId, Guid PlayerId);

/// <summary>Sanción sin avance: automática (derivada) o manual (guardada).</summary>
public sealed record SanctionRecord(
    string Id, SanctionKind Kind, Guid PlayerId, Guid TeamId, Guid TournamentId, Guid? MatchId, int Matches, string Reason, DateOnly Date);

public sealed record SanctionProgress(int Served, int Remaining, bool Completed);

public static class DisciplineRules
{
    public const int YellowLimit = 5, MatchesMax = 20, ReasonMax = 120, AmountMax = 10_000_000;
    public const string AutoPrefix = "auto-";

    /// <summary>
    /// Roja = 1 partido; cada <see cref="YellowLimit"/> amarillas de un jugador en un mismo torneo = 1 partido.
    /// Solo partidos finalizados, en orden cronológico; el equipo es el del evento.
    /// </summary>
    public static IReadOnlyList<SanctionRecord> Automatic(IEnumerable<DisciplineMatch> matches, IEnumerable<DisciplineEvent> events)
    {
        var byMatch = events.ToLookup(e => e.MatchId);
        var yellows = new Dictionary<(Guid Tournament, Guid Player), int>();
        var result = new List<SanctionRecord>();
        foreach (var m in matches.OrderBy(m => m.Date).ThenBy(m => m.Time).ThenBy(m => m.Id))
        {
            foreach (var e in byMatch[m.Id].OrderBy(e => e.Minute).ThenBy(e => e.CreatedAt).ThenBy(e => e.Id))
            {
                if (e.Type == MatchEventType.Roja)
                    result.Add(new($"{AutoPrefix}roja-{e.Id}", SanctionKind.Automatica, e.PlayerId, e.TeamId, m.TournamentId, m.Id, 1, "Tarjeta roja", m.Date));
                else if (e.Type == MatchEventType.Amarilla)
                {
                    var key = (m.TournamentId, e.PlayerId);
                    var n = yellows.GetValueOrDefault(key) + 1;
                    yellows[key] = n;
                    if (n % YellowLimit == 0)
                        result.Add(new($"{AutoPrefix}amarillas-{e.Id}", SanctionKind.Automatica, e.PlayerId, e.TeamId, m.TournamentId, m.Id, 1, $"{n} amarillas acumuladas", m.Date));
                }
            }
        }
        return result;
    }

    /// <summary>
    /// Partidos cumplidos: finalizados del torneo de la sanción, jugados por el equipo con que se sancionó
    /// y posteriores al partido de origen (o a la fecha, si no tiene). Un traspaso posterior no lo altera.
    /// </summary>
    public static SanctionProgress Progress(SanctionRecord s, IReadOnlyCollection<DisciplineMatch> finished)
    {
        var origin = s.MatchId is { } id ? finished.FirstOrDefault(m => m.Id == id) : null;
        bool After(DisciplineMatch m) => origin is null ? m.Date > s.Date : (m.Date, m.Time).CompareTo((origin.Date, origin.Time)) > 0;
        var count = finished.Count(m => m.TournamentId == s.TournamentId && (m.HomeId == s.TeamId || m.AwayId == s.TeamId) && After(m));
        var served = Math.Min(count, s.Matches);
        return new(served, s.Matches - served, served >= s.Matches);
    }

    /// <summary>Campos de la sanción manual; jugador, torneo e inscripción los comprueba el servicio.</summary>
    public static ValidationErrors Validate(SanctionRequest r)
    {
        var e = new ValidationErrors();
        if (r.PlayerId is null || r.PlayerId == Guid.Empty) e.Add("playerId", "Selecciona un jugador.");
        if (r.TournamentId is null || r.TournamentId == Guid.Empty) e.Add("tournamentId", "Selecciona un torneo.");
        if (r.Matches is not (>= 1 and <= MatchesMax)) e.Add("matches", $"Entre 1 y {MatchesMax} partidos.");
        Reason(e, r.Reason);
        if (r.Date is null) e.Add("date", "Indica la fecha.");
        return e;
    }

    /// <summary>Campos de la multa; la existencia del destinatario la comprueba el servicio.</summary>
    public static ValidationErrors Validate(FineRequest r)
    {
        var e = new ValidationErrors();
        var hasPlayer = r.PlayerId is { } p && p != Guid.Empty;
        var hasTeam = r.TeamId is { } t && t != Guid.Empty;
        if (hasPlayer == hasTeam) e.Add("playerId", "Elige un jugador o un equipo.");
        if (r.Amount is not (>= 1 and <= AmountMax)) e.Add("amount", "Monto entero entre $1 y $10.000.000.");
        Reason(e, r.Reason);
        if (r.Date is null) e.Add("date", "Indica la fecha.");
        return e;
    }

    private static void Reason(ValidationErrors e, string? reason)
    {
        var value = (reason ?? "").Trim();
        if (value.Length == 0) e.Add("reason", "Indica el motivo.");
        // Unidades UTF-16: la columna es nvarchar(120).
        else if (value.Length > ReasonMax) e.Add("reason", $"Máximo {ReasonMax} caracteres.");
    }
}
