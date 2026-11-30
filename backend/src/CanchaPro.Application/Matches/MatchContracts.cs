using System.Globalization;
using CanchaPro.Application.Common;
using CanchaPro.Domain;
using CanchaPro.Domain.Security;

namespace CanchaPro.Application.Matches;

/// <summary>homeGoals/awayGoals derivados de los eventos; notes solo con notes.view.</summary>
public sealed record MatchDto(
    Guid Id, Guid TournamentId, MatchStage Stage, int Round, int? Group, Guid HomeId, Guid AwayId,
    DateOnly Date, string Time, string Venue, MatchStatus Status,
    int? HomeGoals, int? AwayGoals, int? HomePenalties, int? AwayPenalties, string? Notes,
    IReadOnlyList<Guid> HomeSquad, IReadOnlyList<Guid> AwaySquad, Guid? RefereeId, string? Version);

public sealed record MatchRequest(
    Guid? TournamentId, MatchStage? Stage, int? Round, int? Group, Guid? HomeId, Guid? AwayId,
    DateOnly? Date, string? Time, string? Venue, Guid? RefereeId);

/// <summary>view: proximos | jugados | suspendidos | todos.</summary>
public sealed record MatchQuery(int Page, int PageSize, string? Q, string? Sort, Guid? TournamentId, Guid? SeasonId, Guid? TeamId,
    MatchStatus? Status, string? View, DateOnly? From, DateOnly? To) : PageQuery(Page, PageSize, Q, Sort);

public sealed record SquadRequest(MatchSide? Side, IReadOnlyList<Guid>? PlayerIds);

public sealed record MatchEventDto(Guid Id, Guid MatchId, MatchEventType Type, int Minute, Guid TeamId, Guid PlayerId, Guid? AssistPlayerId, Guid? PlayerInId);

public sealed record MatchEventRequest(MatchEventType? Type, int? Minute, Guid? TeamId, Guid? PlayerId, Guid? AssistPlayerId, Guid? PlayerInId);

public sealed record NotesRequest(string? Notes);

public sealed record PenaltiesRequest(int? Home, int? Away);

public sealed record Score(int Home, int Away);

public static class MatchRules
{
    public const int MinSquad = 7, MaxMinute = 130, NotesMax = 500, VenueMax = 80, RoundMax = 99, PenaltiesMax = 30, QueryMax = 100;

    public static readonly IReadOnlyDictionary<MatchStatus, MatchStatus[]> NextStatuses = new Dictionary<MatchStatus, MatchStatus[]>
    {
        [MatchStatus.Programado] = [MatchStatus.EnVivo, MatchStatus.Suspendido, MatchStatus.Cancelado],
        [MatchStatus.EnVivo] = [MatchStatus.Descanso, MatchStatus.Finalizado, MatchStatus.Suspendido],
        [MatchStatus.Descanso] = [MatchStatus.EnVivo, MatchStatus.Suspendido],
        [MatchStatus.Suspendido] = [MatchStatus.Programado, MatchStatus.Cancelado],
        [MatchStatus.Finalizado] = [MatchStatus.EnVivo],
        [MatchStatus.Cancelado] = [],
    };

    /// <summary>Estados con marcador (el partido está ocurriendo o ya ocurrió).</summary>
    public static readonly MatchStatus[] WithScore = [MatchStatus.EnVivo, MatchStatus.Descanso, MatchStatus.Finalizado, MatchStatus.Suspendido];

    /// <summary>Estados que indican que el partido ya se inició (historial).</summary>
    public static readonly MatchStatus[] Started = [MatchStatus.EnVivo, MatchStatus.Descanso, MatchStatus.Finalizado];

    public static readonly IReadOnlyDictionary<string, MatchStatus[]?> Views = new Dictionary<string, MatchStatus[]?>(StringComparer.Ordinal)
    {
        ["proximos"] = [MatchStatus.Programado, MatchStatus.EnVivo, MatchStatus.Descanso],
        ["jugados"] = [MatchStatus.Finalizado],
        ["suspendidos"] = [MatchStatus.Suspendido, MatchStatus.Cancelado],
        ["todos"] = null,
    };

    public static readonly IReadOnlyDictionary<TournamentFormat, MatchStage[]> StagesFor = new Dictionary<TournamentFormat, MatchStage[]>
    {
        [TournamentFormat.Liga] = [MatchStage.Liga],
        [TournamentFormat.Eliminacion] = [MatchStage.Eliminatoria],
        [TournamentFormat.Grupos] = [MatchStage.Grupo, MatchStage.Eliminatoria],
    };

    public static bool EventsOpen(MatchStatus s) => s is MatchStatus.EnVivo or MatchStatus.Descanso;

    public static bool TryParseTime(string? value, out TimeOnly time) =>
        TimeOnly.TryParseExact(value, "HH:mm", CultureInfo.InvariantCulture, DateTimeStyles.None, out time);

    /// <summary>Marcador a partir de los eventos: un gol suma a su equipo; un autogol, al rival.</summary>
    public static Score ScoreOf(Guid homeId, IEnumerable<(MatchEventType Type, Guid TeamId)> events)
    {
        int home = 0, away = 0;
        foreach (var (type, teamId) in events)
        {
            if (type is not (MatchEventType.Gol or MatchEventType.Autogol)) continue;
            if ((teamId == homeId) == (type == MatchEventType.Gol)) home++;
            else away++;
        }
        return new Score(home, away);
    }

    /// <summary>Ganador de un partido finalizado; null si empató sin penales que lo definan.</summary>
    public static Guid? WinnerOf(MatchStatus status, Guid homeId, Guid awayId, Score? score, int? homePenalties, int? awayPenalties)
    {
        if (status != MatchStatus.Finalizado || score is null) return null;
        if (score.Home != score.Away) return score.Home > score.Away ? homeId : awayId;
        if (homePenalties is null || awayPenalties is null || homePenalties == awayPenalties) return null;
        return homePenalties > awayPenalties ? homeId : awayId;
    }

    /// <summary>Validación de campos de la programación (las reglas que dependen del torneo y de otros partidos las aplica el servicio).</summary>
    public static ValidationErrors Validate(MatchRequest r, out TimeOnly time)
    {
        var e = new ValidationErrors();
        time = default;
        if (r.TournamentId is null || r.TournamentId == Guid.Empty) e.Add("tournamentId", "Selecciona un torneo.");
        if (r.Stage is null) e.Add("stage", "Indica la etapa.");
        if (r.HomeId is null || r.HomeId == Guid.Empty) e.Add("homeId", "Selecciona el equipo local.");
        if (r.AwayId is null || r.AwayId == Guid.Empty) e.Add("awayId", "Selecciona el equipo visitante.");
        else if (r.HomeId == r.AwayId) e.Add("awayId", "Local y visitante deben ser equipos distintos.");
        if (r.Round is not (>= 1 and <= RoundMax)) e.Add("round", $"La fecha o ronda debe ser un número entre 1 y {RoundMax}.");
        if (Text.Length(r.Venue?.Trim()) > VenueMax) e.Add("venue", $"Máximo {VenueMax} caracteres.");
        if (r.Date is null) e.Add("date", "Indica la fecha.");
        if (string.IsNullOrEmpty(r.Time)) e.Add("time", "Indica el horario.");
        else if (!TryParseTime(r.Time, out time)) e.Add("time", "Horario no válido (HH:mm).");
        return e;
    }

    /// <summary>Validación de un evento contra la convocatoria y los eventos previos del partido.</summary>
    public static ValidationErrors ValidateEvent(
        MatchEventRequest e, Guid homeId, Guid awayId, IReadOnlySet<Guid> homeSquad, IReadOnlySet<Guid> awaySquad,
        IReadOnlyList<(MatchEventType Type, int Minute, Guid PlayerId, Guid? PlayerInId)> previous)
    {
        var err = new ValidationErrors();
        if (e.Type is null) err.Add("type", "Indica el tipo de evento.");
        if (e.TeamId != homeId && e.TeamId != awayId) err.Add("teamId", "Elige uno de los dos equipos.");
        var squad = e.TeamId == homeId ? homeSquad : e.TeamId == awayId ? awaySquad : new HashSet<Guid>();
        if (e.Minute is not (>= 1 and <= MaxMinute)) err.Add("minute", $"Minuto entre 1 y {MaxMinute}.");
        if (e.PlayerId is not { } player || player == Guid.Empty) err.Add("playerId", "Selecciona un jugador.");
        else if (!squad.Contains(player)) err.Add("playerId", "El jugador no está convocado por ese equipo.");

        if (e.PlayerId is { } p && !err.Items.ContainsKey("playerId") && e.Type is { } type)
        {
            var red = previous.FirstOrDefault(x => x.PlayerId == p && x.Type == MatchEventType.Roja);
            if (red != default && e.Minute >= red.Minute) err.Add("playerId", $"Fue expulsado en el minuto {red.Minute}.");
            if (type == MatchEventType.Roja && red != default) err.Add("type", "El jugador ya tiene tarjeta roja.");
            if (type == MatchEventType.Amarilla && previous.Count(x => x.PlayerId == p && x.Type == MatchEventType.Amarilla) >= 2)
                err.Add("type", "El jugador ya tiene dos amarillas.");
            if (type == MatchEventType.Sustitucion && previous.Any(x => x.Type == MatchEventType.Sustitucion && x.PlayerId == p))
                err.Add("playerId", "Ese jugador ya fue sustituido.");
        }
        if (e.Type == MatchEventType.Gol && e.AssistPlayerId is { } assist)
        {
            if (assist == e.PlayerId) err.Add("assistPlayerId", "El asistente no puede ser el goleador.");
            else if (!squad.Contains(assist)) err.Add("assistPlayerId", "El asistente debe estar convocado por el mismo equipo.");
        }
        if (e.Type != MatchEventType.Gol && e.AssistPlayerId is not null) err.Add("assistPlayerId", "Solo los goles llevan asistencia.");
        if (e.Type == MatchEventType.Sustitucion)
        {
            if (e.PlayerInId is not { } inId) err.Add("playerInId", "Selecciona el jugador que entra.");
            else if (inId == e.PlayerId) err.Add("playerInId", "Debe ser otro jugador.");
            else if (!squad.Contains(inId)) err.Add("playerInId", "Debe estar convocado por el mismo equipo.");
            else if (previous.Any(x => x.Type == MatchEventType.Sustitucion && x.PlayerInId == inId)) err.Add("playerInId", "Ese jugador ya ingresó.");
        }
        else if (e.PlayerInId is not null) err.Add("playerInId", "Solo las sustituciones llevan jugador que entra.");
        return err;
    }
}

public interface IMatchService
{
    Task<PagedResult<MatchDto>> ListAsync(MatchQuery query, Actor actor, CancellationToken ct);
    Task<MatchDto?> GetAsync(Guid id, Actor actor, CancellationToken ct);
    Task<IReadOnlyList<MatchEventDto>?> EventsAsync(Guid id, Actor actor, CancellationToken ct);
    Task<OperationResult<MatchDto>> CreateAsync(MatchRequest request, Actor actor, RequestContext ctx, CancellationToken ct);
    Task<OperationResult<MatchDto>> UpdateAsync(Guid id, MatchRequest request, string? ifMatch, Actor actor, RequestContext ctx, CancellationToken ct);
    Task<OperationResult<MatchDto>> DeleteAsync(Guid id, Actor actor, RequestContext ctx, CancellationToken ct);
    Task<OperationResult<MatchDto>> ChangeStatusAsync(Guid id, MatchStatus? target, string? ifMatch, Actor actor, RequestContext ctx, CancellationToken ct);
    Task<OperationResult<MatchDto>> SetSquadAsync(Guid id, SquadRequest request, Actor actor, RequestContext ctx, CancellationToken ct);
    Task<OperationResult<MatchEventDto>> AddEventAsync(Guid id, MatchEventRequest request, Actor actor, RequestContext ctx, CancellationToken ct);
    Task<OperationResult<MatchDto>> RemoveEventAsync(Guid id, Guid eventId, Actor actor, RequestContext ctx, CancellationToken ct);
    Task<OperationResult<MatchDto>> SetNotesAsync(Guid id, string? notes, Actor actor, RequestContext ctx, CancellationToken ct);
    Task<OperationResult<MatchDto>> SetPenaltiesAsync(Guid id, PenaltiesRequest request, Actor actor, RequestContext ctx, CancellationToken ct);
}
