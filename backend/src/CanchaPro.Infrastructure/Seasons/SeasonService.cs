using CanchaPro.Application;
using CanchaPro.Application.Common;
using CanchaPro.Application.Seasons;
using CanchaPro.Domain.Entities;
using CanchaPro.Domain.Security;
using CanchaPro.Infrastructure.Common;
using CanchaPro.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace CanchaPro.Infrastructure.Seasons;

/// <summary>Temporadas: lectura pública; escritura solo con competition.manage (admin, organizador).</summary>
internal sealed class SeasonService(CanchaProDbContext db, IClock clock, AccessDenials denials) : ISeasonService
{
    public async Task<IReadOnlyList<SeasonDto>> ListAsync(CancellationToken ct) =>
        (await db.Seasons.AsNoTracking().ToListAsync(ct))
            .OrderByDescending(s => s.StartDate).ThenBy(s => s.Name, Text.Spanish).ThenBy(s => s.Id) // igual en ambos motores
            .Select(ToDto).ToList();

    public async Task<OperationResult<SeasonDto>> CreateAsync(SeasonRequest request, Actor actor, RequestContext ctx, CancellationToken ct)
    {
        if (!Authorization.Can(actor, PermissionAction.CompetitionManage))
            return await denials.DenyAsync<SeasonDto>(actor, PermissionAction.CompetitionManage, "season", null, ctx, ct);
        var errors = await ValidateAsync(request, null, ct);
        if (errors.Any) return OperationResult<SeasonDto>.Invalid(errors.Items);

        var season = new Season
        {
            Name = request.Name!.Trim(),
            StartDate = request.StartDate!.Value,
            EndDate = request.EndDate!.Value,
            Status = request.Status!.Value,
        };
        db.Seasons.Add(season);
        db.Audit(clock, actor.UserId, "season.create", ctx.IpAddress, season.Id.ToString());
        return await SaveAsync(() => OperationResult<SeasonDto>.Created(ToDto(season)), ct);
    }

    public async Task<OperationResult<SeasonDto>> UpdateAsync(Guid id, SeasonRequest request, string? ifMatch, Actor actor, RequestContext ctx, CancellationToken ct)
    {
        if (!Authorization.Can(actor, PermissionAction.CompetitionManage))
            return await denials.DenyAsync<SeasonDto>(actor, PermissionAction.CompetitionManage, "season", id, ctx, ct);
        var season = await db.Seasons.FirstOrDefaultAsync(s => s.Id == id, ct);
        if (season is null) return OperationResult<SeasonDto>.NotFound();
        if (!db.ApplyIfMatch(season, ifMatch)) return VersionConflict();
        var errors = await ValidateAsync(request, id, ct);
        if (errors.Any) return OperationResult<SeasonDto>.Invalid(errors.Items);

        season.Name = request.Name!.Trim();
        season.StartDate = request.StartDate!.Value;
        season.EndDate = request.EndDate!.Value;
        season.Status = request.Status!.Value;
        db.Audit(clock, actor.UserId, "season.update", ctx.IpAddress, season.Id.ToString());
        return await SaveAsync(() => OperationResult<SeasonDto>.Ok(ToDto(season)), ct);
    }

    public async Task<OperationResult<SeasonDto>> DeleteAsync(Guid id, Actor actor, RequestContext ctx, CancellationToken ct)
    {
        if (!Authorization.Can(actor, PermissionAction.CompetitionManage))
            return await denials.DenyAsync<SeasonDto>(actor, PermissionAction.CompetitionManage, "season", id, ctx, ct);
        var season = await db.Seasons.FirstOrDefaultAsync(s => s.Id == id, ct);
        if (season is null) return OperationResult<SeasonDto>.NotFound();
        var used = await db.Tournaments.CountAsync(t => t.SeasonId == id, ct);
        if (used > 0)
            return OperationResult<SeasonDto>.Conflict(
                used == 1 ? "Tiene 1 torneo asociado." : $"Tiene {used} torneos asociados.");
        db.Seasons.Remove(season);
        db.Audit(clock, actor.UserId, "season.delete", ctx.IpAddress, season.Id.ToString());
        return await SaveAsync(OperationResult<SeasonDto>.NoContent, ct);
    }

    private async Task<ValidationErrors> ValidateAsync(SeasonRequest request, Guid? editingId, CancellationToken ct)
    {
        var errors = SeasonRules.Validate(request);
        if (!errors.Items.ContainsKey("name"))
        {
            var normalized = Text.Normalize(request.Name);
            if (await db.Seasons.AnyAsync(s => s.Id != editingId && s.NameKey == normalized, ct)) errors.Add("name", "Ya existe una temporada con ese nombre.");
        }
        return errors;
    }

    private async Task<OperationResult<SeasonDto>> SaveAsync(Func<OperationResult<SeasonDto>> onSuccess, CancellationToken ct)
    {
        try
        {
            await db.SaveChangesAsync(ct);
            return onSuccess();
        }
        catch (DbUpdateConcurrencyException)
        {
            return VersionConflict();
        }
        catch (DbUpdateException ex) when (ex.IsUniqueViolation(PersistenceExtensions.UniqueIndexes.SeasonName))
        {
            return OperationResult<SeasonDto>.Invalid(new ValidationErrors().Add("name", "Ya existe una temporada con ese nombre.").Items);
        }
    }

    private static OperationResult<SeasonDto> VersionConflict() =>
        OperationResult<SeasonDto>.Conflict("La temporada fue modificada por otra persona. Recarga e intenta de nuevo.");

    internal static SeasonDto ToDto(Season s) => new(s.Id, s.Name, s.StartDate, s.EndDate, s.Status, Text.Version(s.Version));
}
