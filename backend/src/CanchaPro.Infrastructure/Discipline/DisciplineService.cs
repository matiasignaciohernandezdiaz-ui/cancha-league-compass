using CanchaPro.Application;
using CanchaPro.Application.Common;
using CanchaPro.Application.Discipline;
using CanchaPro.Domain;
using CanchaPro.Domain.Entities;
using CanchaPro.Domain.Security;
using CanchaPro.Infrastructure.Common;
using CanchaPro.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace CanchaPro.Infrastructure.Discipline;

/// <summary>
/// Disciplina. Las sanciones son informativas (no bloquean convocatorias) y públicas salvo las de torneos
/// en borrador, que nunca se listan. Las automáticas se derivan de los eventos y son inmutables.
/// Las multas son privadas: staff todas; el delegado, las de su equipo y las de jugadores que hoy están en él.
/// </summary>
internal sealed class DisciplineService(CanchaProDbContext db, IClock clock, AccessDenials denials) : IDisciplineService
{
    private static readonly MatchEventType[] Cards = [MatchEventType.Amarilla, MatchEventType.Roja];

    public async Task<PagedResult<SanctionDto>> ListSanctionsAsync(SanctionQuery query, CancellationToken ct)
    {
        var all = await SanctionsAsync(db, query.TournamentId, query.SeasonId, query.PlayerId, null, ct);
        var page = query.SafePage;
        var size = query.SafePageSize;
        return new PagedResult<SanctionDto>(all.Skip((page - 1) * size).Take(size).ToList(), page, size, all.Count);
    }

    /// <summary>
    /// Sanciones automáticas y manuales con avance, sin torneos en borrador; por fecha descendente.
    /// teamId (equipo con que se sancionó) acota lo que se lee: solo las tarjetas de jugadores que alguna vez la
    /// recibieron con ese equipo, pero todas las suyas, porque la acumulación de amarillas es por jugador y torneo
    /// aunque haya cambiado de equipo. El resultado es el mismo que filtrar la lista completa.
    /// </summary>
    internal static async Task<List<SanctionDto>> SanctionsAsync(CanchaProDbContext db, Guid? tournamentId, Guid? seasonId, Guid? playerId, Guid? teamId, CancellationToken ct)
    {
        var tournaments = db.Tournaments.AsNoTracking().Where(t => t.Status != TournamentStatus.Borrador);
        if (tournamentId is { } tid) tournaments = tournaments.Where(t => t.Id == tid);
        if (seasonId is { } sid) tournaments = tournaments.Where(t => t.SeasonId == sid);
        var ids = await tournaments.Select(t => t.Id).ToListAsync(ct);

        var finished = await FinishedAsync(db, ids, ct);
        var matchIds = finished.Select(m => m.Id).ToList();
        var allCards = db.MatchEvents.AsNoTracking().Where(e => matchIds.Contains(e.MatchId) && Cards.Contains(e.Type));
        var cards = allCards;
        if (playerId is { } onePlayer) cards = cards.Where(e => e.PlayerId == onePlayer);
        if (teamId is { } team) cards = cards.Where(e => allCards.Any(x => x.TeamId == team && x.PlayerId == e.PlayerId));
        var events = await cards.Select(e => new DisciplineEvent(e.Id, e.MatchId, e.Type, e.Minute, e.CreatedAt, e.TeamId, e.PlayerId)).ToListAsync(ct);

        var manual = db.Sanctions.AsNoTracking().Where(s => ids.Contains(s.TournamentId));
        if (playerId is { } pid) manual = manual.Where(s => s.PlayerId == pid);
        if (teamId is { } owner) manual = manual.Where(s => s.TeamId == owner);
        var stored = await manual.ToListAsync(ct);

        return DisciplineRules.Automatic(finished, events)
            .Where(s => (playerId is null || s.PlayerId == playerId) && (teamId is null || s.TeamId == teamId))
            .Select(s => (Record: s, Version: (string?)null))
            .Concat(stored.Select(s => (Record: Record(s), Version: Text.Version(s.Version))))
            .OrderByDescending(x => x.Record.Date).ThenBy(x => x.Record.Id, StringComparer.Ordinal)
            .Select(x => ToDto(x.Record, x.Version, finished))
            .ToList();
    }

    public async Task<OperationResult<SanctionDto>> CreateSanctionAsync(SanctionRequest request, Actor actor, RequestContext ctx, CancellationToken ct)
    {
        if (!Authorization.Can(actor, PermissionAction.DisciplineManage))
            return await denials.DenyAsync<SanctionDto>(actor, PermissionAction.DisciplineManage, "sanction", null, ctx, ct);

        var (errors, teamId) = await ValidateAsync(request, null, ct);
        if (errors.Any) return OperationResult<SanctionDto>.Invalid(errors.Items);

        var sanction = new Sanction { Reason = "" };
        Apply(sanction, request, teamId);
        db.Sanctions.Add(sanction);
        db.Audit(clock, actor.UserId, "sanction.create", ctx.IpAddress, SanctionDetails(sanction));
        return await SaveAsync(async () => OperationResult<SanctionDto>.Created(await ToDtoAsync(sanction, ct)), SanctionConflict, ct);
    }

    public async Task<OperationResult<SanctionDto>> UpdateSanctionAsync(string id, SanctionRequest request, string? ifMatch, Actor actor, RequestContext ctx, CancellationToken ct)
    {
        if (!Authorization.Can(actor, PermissionAction.DisciplineManage))
            return await denials.DenyAsync<SanctionDto>(actor, PermissionAction.DisciplineManage, "sanction", Guid.TryParse(id, out var g) ? g : null, ctx, ct);
        if (id.StartsWith(DisciplineRules.AutoPrefix, StringComparison.Ordinal))
            return OperationResult<SanctionDto>.Rule("Las sanciones automáticas se calculan desde los eventos del partido y no se editan.");
        if (!Guid.TryParse(id, out var sid) || await db.Sanctions.FirstOrDefaultAsync(s => s.Id == sid, ct) is not { } sanction)
            return OperationResult<SanctionDto>.NotFound();
        if (!db.ApplyIfMatch(sanction, ifMatch)) return SanctionConflict();

        var (errors, teamId) = await ValidateAsync(request, sanction, ct);
        if (errors.Any) return OperationResult<SanctionDto>.Invalid(errors.Items);

        Apply(sanction, request, teamId);
        db.Audit(clock, actor.UserId, "sanction.update", ctx.IpAddress, SanctionDetails(sanction));
        return await SaveAsync(async () => OperationResult<SanctionDto>.Ok(await ToDtoAsync(sanction, ct)), SanctionConflict, ct);
    }

    public async Task<OperationResult<SanctionDto>> DeleteSanctionAsync(string id, Actor actor, RequestContext ctx, CancellationToken ct)
    {
        if (!Authorization.Can(actor, PermissionAction.DisciplineManage))
            return await denials.DenyAsync<SanctionDto>(actor, PermissionAction.DisciplineManage, "sanction", Guid.TryParse(id, out var g) ? g : null, ctx, ct);
        if (id.StartsWith(DisciplineRules.AutoPrefix, StringComparison.Ordinal))
            return OperationResult<SanctionDto>.Rule("Las sanciones automáticas se calculan desde los eventos del partido: anula el evento si fue un error.");
        if (!Guid.TryParse(id, out var sid) || await db.Sanctions.FirstOrDefaultAsync(s => s.Id == sid, ct) is not { } sanction)
            return OperationResult<SanctionDto>.NotFound();

        db.Sanctions.Remove(sanction);
        db.Audit(clock, actor.UserId, "sanction.delete", ctx.IpAddress, SanctionDetails(sanction));
        return await SaveAsync(() => Task.FromResult(OperationResult<SanctionDto>.NoContent()), SanctionConflict, ct);
    }

    public async Task<OperationResult<PagedResult<FineDto>>> ListFinesAsync(PageQuery query, Actor actor, RequestContext ctx, CancellationToken ct)
    {
        var q = db.Fines.AsNoTracking();
        if (!Authorization.Can(actor, PermissionAction.FinesView))
        {
            // Delegado: su equipo (de la BD, no del cliente) y jugadores que hoy pertenecen a él.
            if (actor.TeamId is not { } team || !Authorization.Can(actor, PermissionAction.FinesView, new PermissionContext(TeamId: team)))
                return await denials.DenyAsync<PagedResult<FineDto>>(actor, PermissionAction.FinesView, "fine", null, ctx, ct);
            q = q.Where(OfTeam(team));
        }
        var page = query.SafePage;
        var size = query.SafePageSize;
        var total = await q.CountAsync(ct);
        // Desempate por el id como texto: SQL Server ordena uniqueidentifier por grupos de bytes y SQLite como
        // texto; convertido a texto ambos dan el mismo orden y la paginación es igual en los dos motores.
        var items = await q.OrderByDescending(f => f.Date).ThenBy(f => f.Id.ToString()).Skip((page - 1) * size).Take(size).ToListAsync(ct);
        return OperationResult<PagedResult<FineDto>>.Ok(new(items.Select(ToDto).ToList(), page, size, total));
    }

    public async Task<OperationResult<FineDto>> CreateFineAsync(FineRequest request, Actor actor, RequestContext ctx, CancellationToken ct)
    {
        if (!Authorization.Can(actor, PermissionAction.DisciplineManage))
            return await denials.DenyAsync<FineDto>(actor, PermissionAction.DisciplineManage, "fine", null, ctx, ct);
        var errors = await ValidateAsync(request, ct);
        if (errors.Any) return OperationResult<FineDto>.Invalid(errors.Items);

        var fine = new Fine { Reason = "", Status = request.Status ?? FineStatus.Pendiente };
        Apply(fine, request);
        db.Fines.Add(fine);
        db.Audit(clock, actor.UserId, "fine.create", ctx.IpAddress, FineDetails(fine));
        return await SaveAsync(() => Task.FromResult(OperationResult<FineDto>.Created(ToDto(fine))), FineConflict, ct);
    }

    public async Task<OperationResult<FineDto>> UpdateFineAsync(Guid id, FineRequest request, string? ifMatch, Actor actor, RequestContext ctx, CancellationToken ct)
    {
        if (!Authorization.Can(actor, PermissionAction.DisciplineManage))
            return await denials.DenyAsync<FineDto>(actor, PermissionAction.DisciplineManage, "fine", id, ctx, ct);
        if (await db.Fines.FirstOrDefaultAsync(f => f.Id == id, ct) is not { } fine) return OperationResult<FineDto>.NotFound();
        if (!db.ApplyIfMatch(fine, ifMatch)) return FineConflict();

        var errors = await ValidateAsync(request, ct);
        if (request.Status is { } st && st != fine.Status)
            errors.Add("status", "El estado se cambia con PATCH /fines/{fineId}/status.");
        if (errors.Any) return OperationResult<FineDto>.Invalid(errors.Items);

        Apply(fine, request);
        db.Audit(clock, actor.UserId, "fine.update", ctx.IpAddress, FineDetails(fine));
        return await SaveAsync(() => Task.FromResult(OperationResult<FineDto>.Ok(ToDto(fine))), FineConflict, ct);
    }

    public async Task<OperationResult<FineDto>> ChangeFineStatusAsync(Guid id, FineStatus? status, string? ifMatch, Actor actor, RequestContext ctx, CancellationToken ct)
    {
        if (!Authorization.Can(actor, PermissionAction.DisciplineManage))
            return await denials.DenyAsync<FineDto>(actor, PermissionAction.DisciplineManage, "fine", id, ctx, ct);
        if (status is not { } target)
            return OperationResult<FineDto>.Invalid(new ValidationErrors().Add("status", "Indica el estado.").Items);
        if (await db.Fines.FirstOrDefaultAsync(f => f.Id == id, ct) is not { } fine) return OperationResult<FineDto>.NotFound();
        if (!db.ApplyIfMatch(fine, ifMatch)) return FineConflict();
        if (fine.Status == target) return OperationResult<FineDto>.Ok(ToDto(fine));

        var previous = fine.Status;
        fine.Status = target;
        db.Audit(clock, actor.UserId, "fine.status", ctx.IpAddress, $"{fine.Id} {Kebab(previous)}->{Kebab(target)} {fine.Amount}");
        return await SaveAsync(() => Task.FromResult(OperationResult<FineDto>.Ok(ToDto(fine))), FineConflict, ct);
    }

    public async Task<OperationResult<FineDto>> DeleteFineAsync(Guid id, Actor actor, RequestContext ctx, CancellationToken ct)
    {
        if (!Authorization.Can(actor, PermissionAction.DisciplineManage))
            return await denials.DenyAsync<FineDto>(actor, PermissionAction.DisciplineManage, "fine", id, ctx, ct);
        if (await db.Fines.FirstOrDefaultAsync(f => f.Id == id, ct) is not { } fine) return OperationResult<FineDto>.NotFound();

        db.Fines.Remove(fine);
        db.Audit(clock, actor.UserId, "fine.delete", ctx.IpAddress, FineDetails(fine));
        return await SaveAsync(() => Task.FromResult(OperationResult<FineDto>.NoContent()), FineConflict, ct);
    }

    /// <summary>
    /// Equipo de la sanción: el actual del jugador al crearla; al editar se conserva si el jugador no cambia.
    /// El equipo debe estar inscrito en el torneo. Se admiten torneos finalizados o archivados.
    /// </summary>
    private async Task<(ValidationErrors Errors, Guid TeamId)> ValidateAsync(SanctionRequest r, Sanction? current, CancellationToken ct)
    {
        var errors = DisciplineRules.Validate(r);
        var teamId = Guid.Empty;
        if (!errors.Items.ContainsKey("playerId"))
        {
            if (current is not null && current.PlayerId == r.PlayerId) teamId = current.TeamId;
            else if (await db.Players.AsNoTracking().Where(p => p.Id == r.PlayerId).Select(p => (Guid?)p.TeamId).FirstOrDefaultAsync(ct) is { } team) teamId = team;
            else errors.Add("playerId", "Selecciona un jugador.");
        }
        if (!errors.Items.ContainsKey("tournamentId"))
        {
            if (!await db.Tournaments.AnyAsync(t => t.Id == r.TournamentId, ct)) errors.Add("tournamentId", "Selecciona un torneo.");
            else if (teamId != Guid.Empty && !await db.TournamentTeams.AnyAsync(x => x.TournamentId == r.TournamentId && x.TeamId == teamId, ct))
                errors.Add("tournamentId", "El equipo del jugador no está inscrito en ese torneo.");
        }
        return (errors, teamId);
    }

    private async Task<ValidationErrors> ValidateAsync(FineRequest r, CancellationToken ct)
    {
        var errors = DisciplineRules.Validate(r);
        if (errors.Items.ContainsKey("playerId")) return errors;
        if (r.PlayerId is { } p && !await db.Players.AnyAsync(x => x.Id == p, ct)) errors.Add("playerId", "Selecciona un jugador.");
        if (r.TeamId is { } t && !await db.Teams.AnyAsync(x => x.Id == t, ct)) errors.Add("teamId", "Selecciona un equipo.");
        return errors;
    }

    /// <summary>Multas del equipo y de jugadores que hoy pertenecen a él (visibilidad del delegado).</summary>
    internal static System.Linq.Expressions.Expression<Func<Fine, bool>> OfTeam(Guid team) =>
        f => f.TeamId == team || (f.PlayerId != null && f.Player!.TeamId == team);

    private static void Apply(Sanction s, SanctionRequest r, Guid teamId)
    {
        s.PlayerId = r.PlayerId!.Value;
        s.TeamId = teamId;
        s.TournamentId = r.TournamentId!.Value;
        s.Matches = r.Matches!.Value;
        s.Reason = r.Reason!.Trim();
        s.Date = r.Date!.Value;
    }

    private static void Apply(Fine f, FineRequest r)
    {
        f.PlayerId = r.PlayerId;
        f.TeamId = r.TeamId;
        f.Amount = r.Amount!.Value;
        f.Reason = r.Reason!.Trim();
        f.Date = r.Date!.Value;
    }

    private static async Task<List<DisciplineMatch>> FinishedAsync(CanchaProDbContext db, IReadOnlyCollection<Guid> tournamentIds, CancellationToken ct) =>
        await db.Matches.AsNoTracking().Where(m => m.Status == MatchStatus.Finalizado && tournamentIds.Contains(m.TournamentId))
            .Select(m => new DisciplineMatch(m.Id, m.TournamentId, m.HomeId, m.AwayId, m.Date, m.Time)).ToListAsync(ct);

    private async Task<SanctionDto> ToDtoAsync(Sanction s, CancellationToken ct) =>
        ToDto(Record(s), Text.Version(s.Version), await FinishedAsync(db, [s.TournamentId], ct));

    private static SanctionRecord Record(Sanction s) =>
        new(s.Id.ToString(), SanctionKind.Manual, s.PlayerId, s.TeamId, s.TournamentId, null, s.Matches, s.Reason, s.Date);

    private static SanctionDto ToDto(SanctionRecord r, string? version, IReadOnlyCollection<DisciplineMatch> finished)
    {
        var p = DisciplineRules.Progress(r, finished);
        return new(r.Id, r.Kind, r.PlayerId, r.TeamId, r.TournamentId, r.MatchId, r.Matches, r.Reason, r.Date, p.Served, p.Remaining, p.Completed, version);
    }

    private static FineDto ToDto(Fine f) => new(f.Id, f.PlayerId, f.TeamId, f.Amount, f.Reason, f.Date, f.Status, Text.Version(f.Version));

    // Auditoría: ids, cantidades y fechas; nunca el motivo (texto libre) ni datos personales.
    private static string SanctionDetails(Sanction s) =>
        FormattableString.Invariant($"{s.Id} player:{s.PlayerId} team:{s.TeamId} tournament:{s.TournamentId} matches:{s.Matches} date:{s.Date:yyyy-MM-dd}");

    private static string FineDetails(Fine f) =>
        FormattableString.Invariant($"{f.Id} {(f.PlayerId is { } p ? $"player:{p}" : $"team:{f.TeamId}")} amount:{f.Amount} status:{Kebab(f.Status)}");

    private static string Kebab(FineStatus s) => s == FineStatus.Pagada ? "pagada" : "pendiente";

    private async Task<OperationResult<T>> SaveAsync<T>(Func<Task<OperationResult<T>>> onSuccess, Func<OperationResult<T>> conflict, CancellationToken ct)
    {
        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateConcurrencyException)
        {
            return conflict();
        }
        return await onSuccess();
    }

    private static OperationResult<SanctionDto> SanctionConflict() =>
        OperationResult<SanctionDto>.Conflict("La sanción fue modificada por otra persona. Recarga e intenta de nuevo.");

    private static OperationResult<FineDto> FineConflict() =>
        OperationResult<FineDto>.Conflict("La multa fue modificada por otra persona. Recarga e intenta de nuevo.");
}
