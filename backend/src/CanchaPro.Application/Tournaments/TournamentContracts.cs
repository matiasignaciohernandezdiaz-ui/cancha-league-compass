using CanchaPro.Application.Common;
using CanchaPro.Application.Seasons;
using CanchaPro.Domain;
using CanchaPro.Domain.Security;

namespace CanchaPro.Application.Tournaments;

// teamIds, status y groups solo cambian por sus endpoints (inscripciones, PATCH status, PUT groups).

public sealed record TournamentDto(
    Guid Id, string Name, string Description, Guid SeasonId, TournamentFormat Format,
    DateOnly StartDate, DateOnly EndDate, TournamentStatus Status, IReadOnlyList<Guid> TeamIds,
    int? GroupCount, int? QualifiersPerGroup, IReadOnlyList<IReadOnlyList<Guid>>? Groups, string? Version);

public sealed record TournamentRequest(
    string? Name, string? Description, Guid? SeasonId, TournamentFormat? Format,
    DateOnly? StartDate, DateOnly? EndDate, int? GroupCount, int? QualifiersPerGroup);

public sealed record TournamentQuery(string? Q, Guid? SeasonId, TournamentFormat? Format, TournamentStatus? Status);

public sealed record StatusChangeRequest<TStatus>(TStatus? Status) where TStatus : struct;

public sealed record InscriptionRequest(Guid? TeamId);

public sealed record GroupsRequest(IReadOnlyList<IReadOnlyList<Guid>>? Groups);

public sealed record GenerateResponse(IReadOnlyList<Matches.MatchDto> Created);

public static class TournamentRules
{
    public const int NameMax = 60, DescriptionMax = 300, QueryMax = 100;

    /// <summary>Cambios de estado permitidos.</summary>
    public static readonly IReadOnlyDictionary<TournamentStatus, TournamentStatus[]> NextStatuses = new Dictionary<TournamentStatus, TournamentStatus[]>
    {
        [TournamentStatus.Borrador] = [TournamentStatus.Inscripciones, TournamentStatus.EnCurso],
        [TournamentStatus.Inscripciones] = [TournamentStatus.Borrador, TournamentStatus.EnCurso],
        [TournamentStatus.EnCurso] = [TournamentStatus.Finalizado],
        [TournamentStatus.Finalizado] = [TournamentStatus.Archivado, TournamentStatus.EnCurso],
        [TournamentStatus.Archivado] = [TournamentStatus.Finalizado],
    };

    /// <summary>Estados de partido que cuentan como pendientes.</summary>
    public static readonly MatchStatus[] PendingMatch = [MatchStatus.Programado, MatchStatus.EnVivo, MatchStatus.Descanso, MatchStatus.Suspendido];

    /// <summary>Partido con historial: iniciado o jugado.</summary>
    public static readonly MatchStatus[] PlayedMatch = [MatchStatus.EnVivo, MatchStatus.Descanso, MatchStatus.Finalizado, MatchStatus.Suspendido];

    public static bool InscriptionsOpen(TournamentStatus s) => s is TournamentStatus.Borrador or TournamentStatus.Inscripciones;

    /// <summary>La unicidad del nombre por temporada se comprueba contra la BD.</summary>
    public static ValidationErrors Validate(TournamentRequest r)
    {
        var e = new ValidationErrors();
        var name = (r.Name ?? "").Trim();
        if (name.Length == 0) e.Add("name", "El nombre es obligatorio.");
        else if (Text.Length(name) > NameMax) e.Add("name", $"Máximo {NameMax} caracteres.");
        if (r.SeasonId is null || r.SeasonId == Guid.Empty) e.Add("seasonId", "Selecciona una temporada.");
        if (r.Format is null) e.Add("format", "Indica el formato.");
        if (r.StartDate is null) e.Add("startDate", "Indica la fecha de inicio.");
        if (r.EndDate is null) e.Add("endDate", "Indica la fecha de término.");
        else if (r.StartDate is not null && r.EndDate < r.StartDate) e.Add("endDate", "La fecha de término debe ser posterior al inicio.");
        if (Text.Length(r.Description) > DescriptionMax) e.Add("description", $"Máximo {DescriptionMax} caracteres.");
        if (r.Format == TournamentFormat.Grupos)
        {
            if (r.GroupCount is not (>= 2 and <= 8)) e.Add("groupCount", "Entre 2 y 8 grupos.");
            if (r.QualifiersPerGroup is not (>= 1 and <= 4)) e.Add("qualifiersPerGroup", "Entre 1 y 4 clasificados por grupo.");
        }
        return e;
    }

    private static bool IsPowerOfTwo(int n) => n >= 2 && (n & (n - 1)) == 0;

    public static string? FormatRuleError(TournamentFormat format, int teams, int? groupCount, int? qualifiers)
    {
        if (format == TournamentFormat.Liga) return teams < 2 ? "La liga necesita al menos 2 equipos inscritos." : null;
        if (format == TournamentFormat.Eliminacion)
            return IsPowerOfTwo(teams) ? null : $"La eliminación directa necesita 2, 4, 8, 16 o 32 equipos (hay {teams}).";
        var g = groupCount ?? 0;
        var q = qualifiers ?? 0;
        if (g < 2) return "Indica al menos 2 grupos.";
        if (teams < g * 2) return $"Con {g} grupos se necesitan al menos {g * 2} equipos (hay {teams}).";
        if (q < 1 || q >= teams / g) return "Los clasificados por grupo deben ser menos que los equipos de cada grupo.";
        if (!IsPowerOfTwo(g * q)) return $"Los clasificados totales ({g * q}) deben ser 2, 4, 8 o 16 para armar la eliminatoria.";
        return null;
    }

    public static string? GroupsError(int? groupCount, IReadOnlyList<Guid> teamIds, IReadOnlyList<IReadOnlyList<Guid>>? groups)
    {
        if (groups is null || groups.Count != (groupCount ?? 0)) return $"Asigna los equipos a {groupCount ?? 0} grupos.";
        var all = groups.SelectMany(g => g).ToList();
        if (all.Count != teamIds.Count || all.Distinct().Count() != all.Count) return "Cada equipo inscrito debe estar en un solo grupo.";
        if (all.Any(id => !teamIds.Contains(id))) return "Hay equipos que no están inscritos.";
        var sizes = groups.Select(g => g.Count).ToList();
        if (sizes.Min() < 2) return "Cada grupo necesita al menos 2 equipos.";
        if (sizes.Max() - sizes.Min() > 1) return "Los grupos deben tener tamaños parejos.";
        return null;
    }
}

public interface ITournamentService
{
    Task<IReadOnlyList<TournamentDto>> ListAsync(TournamentQuery query, Actor actor, CancellationToken ct);
    Task<TournamentDto?> GetAsync(Guid id, Actor actor, CancellationToken ct);
    Task<OperationResult<TournamentDto>> CreateAsync(TournamentRequest request, Actor actor, RequestContext ctx, CancellationToken ct);
    Task<OperationResult<TournamentDto>> UpdateAsync(Guid id, TournamentRequest request, string? ifMatch, Actor actor, RequestContext ctx, CancellationToken ct);
    Task<OperationResult<TournamentDto>> DeleteAsync(Guid id, Actor actor, RequestContext ctx, CancellationToken ct);
    Task<OperationResult<TournamentDto>> ChangeStatusAsync(Guid id, TournamentStatus? target, string? ifMatch, Actor actor, RequestContext ctx, CancellationToken ct);
    Task<OperationResult<TournamentDto>> EnrollAsync(Guid id, Guid? teamId, Actor actor, RequestContext ctx, CancellationToken ct);
    Task<OperationResult<TournamentDto>> WithdrawAsync(Guid id, Guid teamId, Actor actor, RequestContext ctx, CancellationToken ct);
    Task<OperationResult<TournamentDto>> SetGroupsAsync(Guid id, IReadOnlyList<IReadOnlyList<Guid>>? groups, string? ifMatch, Actor actor, RequestContext ctx, CancellationToken ct);
    Task<OperationResult<GenerateResponse>> GenerateScheduleAsync(Guid id, Actor actor, RequestContext ctx, CancellationToken ct);
    Task<OperationResult<GenerateResponse>> GenerateNextRoundAsync(Guid id, Actor actor, RequestContext ctx, CancellationToken ct);
}
