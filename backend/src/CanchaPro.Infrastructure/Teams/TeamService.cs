using CanchaPro.Application;
using CanchaPro.Application.Common;
using CanchaPro.Application.Images;
using CanchaPro.Application.Seasons;
using CanchaPro.Application.Teams;
using CanchaPro.Domain;
using CanchaPro.Domain.Entities;
using CanchaPro.Domain.Security;
using CanchaPro.Infrastructure.Common;
using CanchaPro.Infrastructure.Images;
using CanchaPro.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace CanchaPro.Infrastructure.Teams;

/// <summary>
/// Equipos: lectura pública; crear/eliminar con team.create/team.delete; editar con team.edit,
/// donde el delegado solo puede su propio equipo (el equipo del actor viene de la BD, no del cliente).
/// </summary>
internal sealed class TeamService(CanchaProDbContext db, IClock clock, AccessDenials denials, IImageProcessor images) : ITeamService
{
    private static readonly MatchStatus[] PlayedStatuses = [MatchStatus.EnVivo, MatchStatus.Descanso, MatchStatus.Finalizado, MatchStatus.Suspendido];

    public async Task<IReadOnlyList<TeamDto>> ListAsync(TeamQuery query, CancellationToken ct)
    {
        var q = db.Teams.AsNoTracking();
        if (query.Status is { } status) q = q.Where(t => t.Status == status);
        // Orden en memoria (español, sin distinguir mayúsculas) y desempate por id: igual en SQLite y SQL Server.
        var teams = (await q.ToListAsync(ct)).OrderBy(t => t.Name, Text.Spanish).ThenBy(t => t.Id).ToList();
        var term = Text.Normalize(query.Q is { Length: > TeamRules.QueryMax } s ? s[..TeamRules.QueryMax] : query.Q);
        if (term.Length > 0)
            teams = teams.Where(t => Text.Normalize(t.Name).Contains(term, StringComparison.Ordinal) ||
                                     Text.Normalize(t.Coach).Contains(term, StringComparison.Ordinal)).ToList();
        // Solo el hash: sin la proyección se leerían todas las imágenes de escudos en cada listado.
        var crests = await db.TeamCrests.AsNoTracking().Select(c => new { c.TeamId, c.Hash }).ToDictionaryAsync(c => c.TeamId, c => c.Hash, ct);
        return teams.Select(t => ToDto(t, crests.GetValueOrDefault(t.Id))).ToList();
    }

    public async Task<TeamDto?> GetAsync(Guid id, CancellationToken ct) =>
        await db.Teams.AsNoTracking().FirstOrDefaultAsync(t => t.Id == id, ct) is { } t ? ToDto(t, await CrestHashAsync(id, ct)) : null;

    public async Task<ImageFile?> GetCrestAsync(Guid id, CancellationToken ct) =>
        await db.TeamCrests.AsNoTracking().Where(c => c.TeamId == id)
            .Select(c => new ImageFile(c.Content, c.ContentType, c.Hash)).FirstOrDefaultAsync(ct);

    public async Task<OperationResult<TeamDto>> CreateAsync(TeamRequest request, Actor actor, RequestContext ctx, CancellationToken ct)
    {
        if (!Authorization.Can(actor, PermissionAction.TeamCreate))
            return await denials.DenyAsync<TeamDto>(actor, PermissionAction.TeamCreate, "team", null, ctx, ct);
        var name = request.Name?.Trim() ?? "";
        var team = new Team { Name = name, Short = TeamRules.ShortCode(name), Color = "", CreatedAt = clock.Today };
        var (errors, crest) = await ValidateAsync(request, team.Id, isNew: true, ct);
        if (errors.Any) return OperationResult<TeamDto>.Invalid(errors.Items);

        Apply(team, request);
        db.Teams.Add(team);
        var hash = ApplyCrest(team, crest, null);
        db.Audit(clock, actor.UserId, "team.create", ctx.IpAddress, team.Id.ToString());
        return await SaveAsync(() => OperationResult<TeamDto>.Created(ToDto(team, hash)), ct);
    }

    public async Task<OperationResult<TeamDto>> UpdateAsync(Guid id, TeamRequest request, string? ifMatch, Actor actor, RequestContext ctx, CancellationToken ct)
    {
        // Propiedad: el contexto es el equipo de la ruta; el del actor se cargó desde la BD (BOLA, API1:2023).
        if (!Authorization.Can(actor, PermissionAction.TeamEdit, new PermissionContext(TeamId: id)))
            return await denials.DenyAsync<TeamDto>(actor, PermissionAction.TeamEdit, "team", id, ctx, ct);
        var team = await db.Teams.FirstOrDefaultAsync(t => t.Id == id, ct);
        if (team is null) return OperationResult<TeamDto>.NotFound();
        if (!db.ApplyIfMatch(team, ifMatch)) return VersionConflict();

        // El estado (activo/inactivo/suspendido) es una decisión de la organización: solo quien puede
        // crear equipos lo cambia. Un delegado no puede, p. ej., levantar la suspensión de su equipo (BFLA).
        if (request.Status is not null && request.Status != team.Status && !Authorization.Can(actor, PermissionAction.TeamCreate))
            return await denials.DenyAsync<TeamDto>(actor, PermissionAction.TeamCreate, "team.status", id, ctx, ct,
                "Solo la organización puede cambiar el estado del equipo.");

        var (errors, crest) = await ValidateAsync(request, id, isNew: false, ct);
        if (errors.Any) return OperationResult<TeamDto>.Invalid(errors.Items);

        var name = request.Name!.Trim();
        if (name != team.Name) team.Short = TeamRules.ShortCode(name);
        team.Name = name;
        Apply(team, request);
        var existing = await db.TeamCrests.FirstOrDefaultAsync(c => c.TeamId == id, ct);
        var hash = ApplyCrest(team, crest, existing);
        db.Audit(clock, actor.UserId, "team.update", ctx.IpAddress, team.Id.ToString());
        return await SaveAsync(() => OperationResult<TeamDto>.Ok(ToDto(team, hash)), ct);
    }

    /// <summary>
    /// Política de eliminación: un equipo con historial deportivo (partidos iniciados o
    /// jugados, eventos, sanciones o multas, propios o de sus jugadores) NO se elimina ⇒ 409; se archiva
    /// con estado "inactivo". Sin historial se elimina con lo que depende de él: partidos programados o
    /// cancelados (con sus convocatorias), inscripciones, jugadores, escudo y la asociación de delegados.
    /// </summary>
    public async Task<OperationResult<TeamDto>> DeleteAsync(Guid id, Actor actor, RequestContext ctx, CancellationToken ct)
    {
        if (!Authorization.Can(actor, PermissionAction.TeamDelete))
            return await denials.DenyAsync<TeamDto>(actor, PermissionAction.TeamDelete, "team", id, ctx, ct);
        if (!await db.Teams.AnyAsync(t => t.Id == id, ct)) return OperationResult<TeamDto>.NotFound();
        if (await HasHistoryAsync(id, ct))
            return OperationResult<TeamDto>.Conflict(
                "Tiene historial deportivo (partidos, eventos o disciplina). Para conservarlo, cámbiale el estado a inactivo en lugar de eliminarlo.");

        var strategy = db.Database.CreateExecutionStrategy();
        await strategy.ExecuteAsync(async () =>
        {
            await using var tx = await db.Database.BeginTransactionAsync(ct);
            var players = db.Players.Where(p => p.TeamId == id).Select(p => p.Id);
            var matches = db.Matches.Where(m => m.HomeId == id || m.AwayId == id).Select(m => m.Id);
            await db.MatchSquads.Where(s => matches.Contains(s.MatchId) || players.Contains(s.PlayerId)).ExecuteDeleteAsync(ct);
            await db.Matches.Where(m => m.HomeId == id || m.AwayId == id).ExecuteDeleteAsync(ct);
            await db.TournamentTeams.Where(t => t.TeamId == id).ExecuteDeleteAsync(ct);
            await db.Users.Where(u => u.TeamId == id).ExecuteUpdateAsync(s => s.SetProperty(u => u.TeamId, (Guid?)null), ct);
            await db.PlayerPhotos.Where(p => players.Contains(p.PlayerId)).ExecuteDeleteAsync(ct);
            await db.Players.Where(p => p.TeamId == id).ExecuteDeleteAsync(ct);
            await db.TeamCrests.Where(c => c.TeamId == id).ExecuteDeleteAsync(ct);
            await db.Teams.Where(t => t.Id == id).ExecuteDeleteAsync(ct);
            db.Audit(clock, actor.UserId, "team.delete", ctx.IpAddress, id.ToString());
            await db.SaveChangesAsync(ct);
            await tx.CommitAsync(ct);
        });
        return OperationResult<TeamDto>.NoContent();
    }

    private async Task<bool> HasHistoryAsync(Guid id, CancellationToken ct)
    {
        var players = db.Players.Where(p => p.TeamId == id).Select(p => p.Id);
        return await db.Matches.AnyAsync(m => (m.HomeId == id || m.AwayId == id) && PlayedStatuses.Contains(m.Status), ct)
            || await db.MatchEvents.AnyAsync(e => e.TeamId == id || players.Contains(e.PlayerId) ||
                                                 (e.AssistPlayerId != null && players.Contains(e.AssistPlayerId.Value)) ||
                                                 (e.PlayerInId != null && players.Contains(e.PlayerInId.Value)), ct)
            || await db.Sanctions.AnyAsync(s => s.TeamId == id || players.Contains(s.PlayerId), ct)
            || await db.Fines.AnyAsync(f => f.TeamId == id || (f.PlayerId != null && players.Contains(f.PlayerId.Value)), ct);
    }

    private static void Apply(Team team, TeamRequest r)
    {
        team.Coach = r.Coach?.Trim() ?? "";
        team.Description = r.Description?.Trim() ?? "";
        team.Color = r.Color!.Trim();
        team.Status = r.Status!.Value;
    }

    /// <summary>Aplica el cambio de escudo y devuelve la huella de la imagen guardada (o null).</summary>
    private string? ApplyCrest(Team team, ImageInput crest, TeamCrest? existing)
    {
        switch (crest.Action)
        {
            case ImageAction.Keep:
                return existing?.Hash;
            case ImageAction.Replace:
                var img = crest.Image!;
                if (existing is null)
                {
                    existing = new TeamCrest { TeamId = team.Id, Content = img.Content, ContentType = img.ContentType, Hash = img.Hash };
                    db.TeamCrests.Add(existing);
                }
                existing.Content = img.Content;
                existing.ContentType = img.ContentType;
                existing.Hash = img.Hash;
                existing.Width = img.Width;
                existing.Height = img.Height;
                existing.UpdatedAt = clock.UtcNow;
                team.CrestUrl = null;
                return img.Hash;
            default: // Remove / External
                if (existing is not null) db.TeamCrests.Remove(existing);
                team.CrestUrl = crest.Action == ImageAction.External ? crest.Url : null;
                return null;
        }
    }

    private async Task<(ValidationErrors Errors, ImageInput Crest)> ValidateAsync(TeamRequest request, Guid id, bool isNew, CancellationToken ct)
    {
        var errors = TeamRules.Validate(request);
        if (!errors.Items.ContainsKey("name"))
        {
            var normalized = Text.Normalize(request.Name);
            if (await db.Teams.AnyAsync(t => t.Id != id && t.NameKey == normalized, ct)) errors.Add("name", "Ya existe un equipo con ese nombre.");
        }
        var crest = default(ImageInput);
        if (!errors.Items.ContainsKey("crestUrl"))
        {
            crest = ImageInput.Parse(request.CrestUrl, CrestPath(id), images, allowExternal: true);
            if (crest.Action == ImageAction.Keep && isNew) crest = new(ImageAction.Invalid, Error: "La URL del escudo no es válida.");
            if (crest.Action == ImageAction.Invalid) errors.Add("crestUrl", crest.Error!);
        }
        return (errors, crest);
    }

    private async Task<OperationResult<TeamDto>> SaveAsync(Func<OperationResult<TeamDto>> onSuccess, CancellationToken ct)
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
        catch (DbUpdateException ex) when (ex.IsUniqueViolation(PersistenceExtensions.UniqueIndexes.TeamName))
        {
            return OperationResult<TeamDto>.Invalid(new ValidationErrors().Add("name", "Ya existe un equipo con ese nombre.").Items);
        }
    }

    private Task<string?> CrestHashAsync(Guid id, CancellationToken ct) =>
        db.TeamCrests.AsNoTracking().Where(c => c.TeamId == id).Select(c => c.Hash).FirstOrDefaultAsync(ct);

    private static OperationResult<TeamDto> VersionConflict() =>
        OperationResult<TeamDto>.Conflict("El equipo fue modificado por otra persona. Recarga e intenta de nuevo.");

    internal static string CrestPath(Guid id) => $"/api/v1/teams/{id}/crest";

    internal static TeamDto ToDto(Team t, string? crestHash) =>
        new(t.Id, t.Name, t.Short, t.Coach, t.Description, t.Color,
            crestHash is null ? t.CrestUrl : ImageInput.VersionedUrl(CrestPath(t.Id), crestHash),
            t.Status, t.CreatedAt, Text.Version(t.Version));
}
