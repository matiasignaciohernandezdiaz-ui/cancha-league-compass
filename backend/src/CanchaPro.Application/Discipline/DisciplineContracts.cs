using CanchaPro.Application.Common;
using CanchaPro.Domain;
using CanchaPro.Domain.Security;

namespace CanchaPro.Application.Discipline;

public enum SanctionKind { Automatica, Manual }

/// <summary>id: GUID en las manuales; "auto-roja-{eventId}" o "auto-amarillas-{eventId}" en las automáticas (sin version).</summary>
public sealed record SanctionDto(
    string Id, SanctionKind Kind, Guid PlayerId, Guid TeamId, Guid TournamentId, Guid? MatchId,
    int Matches, string Reason, DateOnly Date, int Served, int Remaining, bool Completed, string? Version);

/// <summary>El equipo lo fija el servidor con el equipo actual del jugador.</summary>
public sealed record SanctionRequest(Guid? PlayerId, Guid? TournamentId, int? Matches, string? Reason, DateOnly? Date);

public sealed record SanctionQuery(int Page, int PageSize, Guid? TournamentId, Guid? SeasonId, Guid? PlayerId) : PageQuery(Page, PageSize);

public sealed record FineDto(Guid Id, Guid? PlayerId, Guid? TeamId, int Amount, string Reason, DateOnly Date, FineStatus Status, string? Version);

/// <summary>status: opcional al crear (pendiente); al editar debe coincidir con el guardado.</summary>
public sealed record FineRequest(Guid? PlayerId, Guid? TeamId, int? Amount, string? Reason, DateOnly? Date, FineStatus? Status);

public interface IDisciplineService
{
    Task<PagedResult<SanctionDto>> ListSanctionsAsync(SanctionQuery query, CancellationToken ct);
    Task<OperationResult<SanctionDto>> CreateSanctionAsync(SanctionRequest request, Actor actor, RequestContext ctx, CancellationToken ct);
    Task<OperationResult<SanctionDto>> UpdateSanctionAsync(string id, SanctionRequest request, string? ifMatch, Actor actor, RequestContext ctx, CancellationToken ct);
    Task<OperationResult<SanctionDto>> DeleteSanctionAsync(string id, Actor actor, RequestContext ctx, CancellationToken ct);
    Task<OperationResult<PagedResult<FineDto>>> ListFinesAsync(PageQuery query, Actor actor, RequestContext ctx, CancellationToken ct);
    Task<OperationResult<FineDto>> CreateFineAsync(FineRequest request, Actor actor, RequestContext ctx, CancellationToken ct);
    Task<OperationResult<FineDto>> UpdateFineAsync(Guid id, FineRequest request, string? ifMatch, Actor actor, RequestContext ctx, CancellationToken ct);
    Task<OperationResult<FineDto>> ChangeFineStatusAsync(Guid id, FineStatus? status, string? ifMatch, Actor actor, RequestContext ctx, CancellationToken ct);
    Task<OperationResult<FineDto>> DeleteFineAsync(Guid id, Actor actor, RequestContext ctx, CancellationToken ct);
}
