using CanchaPro.Application;
using CanchaPro.Application.Common;
using CanchaPro.Application.Images;
using CanchaPro.Application.Players;
using CanchaPro.Application.Seasons;
using CanchaPro.Domain;
using CanchaPro.Domain.Entities;
using CanchaPro.Domain.Security;
using CanchaPro.Infrastructure.Common;
using CanchaPro.Infrastructure.Images;
using CanchaPro.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace CanchaPro.Infrastructure.Players;

/// <summary>
/// Jugadores. Lectura pública sin birthDate salvo personal.view sobre el equipo del jugador.
/// Escritura: player.create (equipo destino), player.edit (equipo actual Y destino), player.delete
/// (equipo actual). Los equipos del actor y del jugador salen de la BD, nunca del cliente.
/// </summary>
internal sealed class PlayerService(CanchaProDbContext db, IClock clock, AccessDenials denials, IImageProcessor images) : IPlayerService
{
    private static readonly MatchStatus[] OpenStatuses = [MatchStatus.Programado, MatchStatus.EnVivo, MatchStatus.Descanso, MatchStatus.Suspendido];
    private static readonly MatchStatus[] PlayedStatuses = [MatchStatus.EnVivo, MatchStatus.Descanso, MatchStatus.Finalizado, MatchStatus.Suspendido];

    public async Task<PagedResult<PlayerDto>> ListAsync(PlayerQuery query, Actor actor, CancellationToken ct)
    {
        var q = db.Players.AsNoTracking();
        if (query.TeamId is { } team) q = q.Where(p => p.TeamId == team);
        if (query.Position is { } pos) q = q.Where(p => p.Position == pos);
        if (query.Status is { } st) q = q.Where(p => p.Status == st);
        var list = await q.ToListAsync(ct);

        // Búsqueda sin tildes ni mayúsculas: nombre, apellido o dorsal.
        var term = Text.Normalize(query.Q is { Length: > PlayerRules.QueryMax } s ? s[..PlayerRules.QueryMax] : query.Q);
        if (term.Length > 0)
            list = list.Where(p => Text.Normalize($"{p.FirstName} {p.LastName}").Contains(term, StringComparison.Ordinal) ||
                                   p.Number.ToString(System.Globalization.CultureInfo.InvariantCulture) == term).ToList();
        IEnumerable<Player> sorted = query.Sort switch
        {
            // Desempate final por id en todos los órdenes: la lista llega de la BD sin orden y la paginación
            // debe ser igual en SQLite y SQL Server.
            "-name" => list.OrderByDescending(p => Text.Normalize(p.LastName)).ThenByDescending(p => Text.Normalize(p.FirstName)).ThenBy(p => p.Id),
            "number" => list.OrderBy(p => p.Number).ThenBy(p => Text.Normalize(p.LastName)).ThenBy(p => p.Id),
            "-number" => list.OrderByDescending(p => p.Number).ThenBy(p => Text.Normalize(p.LastName)).ThenBy(p => p.Id),
            _ => list.OrderBy(p => Text.Normalize(p.LastName)).ThenBy(p => Text.Normalize(p.FirstName)).ThenBy(p => p.Id),
        };
        var page = query.SafePage;
        var size = query.SafePageSize;
        var items = sorted.Skip((page - 1) * size).Take(size).ToList();
        var ids = items.Select(p => p.Id).ToList();
        var photos = await db.PlayerPhotos.AsNoTracking().Where(p => ids.Contains(p.PlayerId))
            .Select(p => new { p.PlayerId, p.Hash }).ToDictionaryAsync(p => p.PlayerId, p => p.Hash, ct); // sin el contenido de la imagen
        return new PagedResult<PlayerDto>(items.Select(p => ToDto(p, actor, photos.GetValueOrDefault(p.Id))).ToList(), page, size, list.Count);
    }

    public async Task<PlayerDto?> GetAsync(Guid id, Actor actor, CancellationToken ct) =>
        await db.Players.AsNoTracking().FirstOrDefaultAsync(p => p.Id == id, ct) is { } p
            ? ToDto(p, actor, await PhotoHashAsync(id, ct))
            : null;

    /// <summary>La foto tiene la misma visibilidad que el jugador (pública); sin metadatos.</summary>
    public async Task<ImageFile?> GetPhotoAsync(Guid id, CancellationToken ct) =>
        await db.PlayerPhotos.AsNoTracking().Where(p => p.PlayerId == id)
            .Select(p => new ImageFile(p.Content, p.ContentType, p.Hash)).FirstOrDefaultAsync(ct);

    public async Task<OperationResult<PlayerDto>> CreateAsync(PlayerRequest request, Actor actor, RequestContext ctx, CancellationToken ct)
    {
        // Autorización con el equipo destino del cuerpo, antes de validar (no revela si el equipo existe).
        if (!Authorization.Can(actor, PermissionAction.PlayerCreate, new PermissionContext(TeamId: request.TeamId)))
            return await denials.DenyAsync<PlayerDto>(actor, PermissionAction.PlayerCreate, "player", request.TeamId, ctx, ct);
        // Solo la organización fija un estado distinto de "activo".
        if (request.Status is { } st && st != PlayerStatus.Activo && !IsStaff(actor))
            return await denials.DenyAsync<PlayerDto>(actor, PermissionAction.TeamCreate, "player.status", request.TeamId, ctx, ct,
                "Solo la organización puede cambiar el estado del jugador.");

        var player = new Player { FirstName = "", LastName = "" };
        var (errors, birth, photo) = await ValidateAsync(request, player.Id, isNew: true, ct);
        if (errors.Any) return OperationResult<PlayerDto>.Invalid(errors.Items);

        Apply(player, request, birth);
        db.Players.Add(player);
        var hash = ApplyPhoto(player, photo, null);
        db.Audit(clock, actor.UserId, "player.create", ctx.IpAddress, player.Id.ToString());
        return await SaveAsync(() => OperationResult<PlayerDto>.Created(ToDto(player, actor, hash)), ct);
    }

    public async Task<OperationResult<PlayerDto>> UpdateAsync(Guid id, PlayerRequest request, string? ifMatch, Actor actor, RequestContext ctx, CancellationToken ct)
    {
        var player = await db.Players.FirstOrDefaultAsync(p => p.Id == id, ct);
        // Propiedad: equipo ACTUAL (de la BD) y equipo DESTINO (del cuerpo). Un delegado no puede tomar
        // jugadores de otro equipo ni enviar los suyos a otro (API1:2023). Si el jugador no existe, el
        // permiso se evalúa sin equipo actual: el delegado recibe 403 y no puede sondear ids.
        var allowed = Authorization.Can(actor, PermissionAction.PlayerEdit,
            new PermissionContext(TeamId: player?.TeamId, TargetTeamId: request.TeamId ?? player?.TeamId));
        if (!allowed) return await denials.DenyAsync<PlayerDto>(actor, PermissionAction.PlayerEdit, "player", id, ctx, ct);
        if (player is null) return OperationResult<PlayerDto>.NotFound();
        if (!db.ApplyIfMatch(player, ifMatch)) return VersionConflict();
        if (request.Status is { } st && st != player.Status && !IsStaff(actor))
            return await denials.DenyAsync<PlayerDto>(actor, PermissionAction.TeamCreate, "player.status", id, ctx, ct,
                "Solo la organización puede cambiar el estado del jugador.");

        var (errors, birth, photo) = await ValidateAsync(request, id, isNew: false, ct);
        if (!errors.Items.ContainsKey("teamId") && request.TeamId != player.TeamId &&
            await db.MatchSquads.AnyAsync(s => s.PlayerId == id && OpenStatuses.Contains(s.Match!.Status), ct))
            errors.Add("teamId", "Está convocado en un partido pendiente: quítalo de esa convocatoria antes de cambiarlo de equipo.");
        if (errors.Any) return OperationResult<PlayerDto>.Invalid(errors.Items);

        var transferred = request.TeamId != player.TeamId;
        Apply(player, request, birth);
        var existing = await db.PlayerPhotos.FirstOrDefaultAsync(p => p.PlayerId == id, ct);
        var hash = ApplyPhoto(player, photo, existing);
        db.Audit(clock, actor.UserId, transferred ? "player.transfer" : "player.update", ctx.IpAddress, player.Id.ToString());
        return await SaveAsync(() => OperationResult<PlayerDto>.Ok(ToDto(player, actor, hash)), ct);
    }

    /// <summary>Un jugador con historial no se elimina (409): se cambia su estado.</summary>
    public async Task<OperationResult<PlayerDto>> DeleteAsync(Guid id, Actor actor, RequestContext ctx, CancellationToken ct)
    {
        var player = await db.Players.FirstOrDefaultAsync(p => p.Id == id, ct);
        if (!Authorization.Can(actor, PermissionAction.PlayerDelete, new PermissionContext(TeamId: player?.TeamId)))
            return await denials.DenyAsync<PlayerDto>(actor, PermissionAction.PlayerDelete, "player", id, ctx, ct);
        if (player is null) return OperationResult<PlayerDto>.NotFound();

        if (await db.MatchEvents.AnyAsync(e => e.PlayerId == id || e.AssistPlayerId == id || e.PlayerInId == id, ct) ||
            await db.MatchSquads.AnyAsync(s => s.PlayerId == id && PlayedStatuses.Contains(s.Match!.Status), ct))
            return OperationResult<PlayerDto>.Conflict(
                "Tiene partidos o eventos registrados. Para conservar el historial, cámbiale el estado en lugar de eliminarlo.");
        if (await db.MatchSquads.AnyAsync(s => s.PlayerId == id, ct))
            return OperationResult<PlayerDto>.Conflict("Está convocado en un partido: quítalo de la convocatoria primero.");
        if (await db.Sanctions.AnyAsync(s => s.PlayerId == id, ct) || await db.Fines.AnyAsync(f => f.PlayerId == id, ct))
            return OperationResult<PlayerDto>.Conflict("Tiene sanciones o multas registradas: consérvalo para mantener su historial.");

        if (await db.PlayerPhotos.FirstOrDefaultAsync(p => p.PlayerId == id, ct) is { } photo) db.PlayerPhotos.Remove(photo);
        db.Players.Remove(player);
        db.Audit(clock, actor.UserId, "player.delete", ctx.IpAddress, id.ToString());
        return await SaveAsync(OperationResult<PlayerDto>.NoContent, ct);
    }

    private static bool IsStaff(Actor actor) => Authorization.Can(actor, PermissionAction.TeamCreate);

    private static void Apply(Player p, PlayerRequest r, DateOnly? birth)
    {
        p.FirstName = r.FirstName!.Trim();
        p.LastName = r.LastName!.Trim();
        p.TeamId = r.TeamId!.Value;
        p.Position = r.Position!.Value;
        p.Number = r.Number!.Value;
        p.BirthDate = birth;
        p.Nationality = r.Nationality?.Trim() ?? "";
        p.Status = r.Status!.Value;
    }

    private string? ApplyPhoto(Player player, ImageInput photo, PlayerPhoto? existing)
    {
        switch (photo.Action)
        {
            case ImageAction.Keep:
                return existing?.Hash;
            case ImageAction.Replace:
                var img = photo.Image!;
                if (existing is null)
                {
                    existing = new PlayerPhoto { PlayerId = player.Id, Content = img.Content, ContentType = img.ContentType, Hash = img.Hash };
                    db.PlayerPhotos.Add(existing);
                }
                existing.Content = img.Content;
                existing.ContentType = img.ContentType;
                existing.Hash = img.Hash;
                existing.Width = img.Width;
                existing.Height = img.Height;
                existing.UpdatedAt = clock.UtcNow;
                player.PhotoUrl = null;
                return img.Hash;
            default: // Remove (las fotos externas no se admiten: datos personales fuera de nuestro control)
                if (existing is not null) db.PlayerPhotos.Remove(existing);
                player.PhotoUrl = null;
                return null;
        }
    }

    private async Task<(ValidationErrors Errors, DateOnly? Birth, ImageInput Photo)> ValidateAsync(
        PlayerRequest request, Guid id, bool isNew, CancellationToken ct)
    {
        var errors = PlayerRules.Validate(request, clock.Today, out var birth);
        if (!errors.Items.ContainsKey("teamId") && !await db.Teams.AnyAsync(t => t.Id == request.TeamId, ct))
            errors.Add("teamId", "Selecciona un equipo.");
        if (!errors.Items.ContainsKey("teamId") && !errors.Items.ContainsKey("number") &&
            await db.Players.AnyAsync(p => p.Id != id && p.TeamId == request.TeamId && p.Number == request.Number, ct))
            errors.Add("number", "Ese número ya está ocupado en el equipo.");
        var photo = default(ImageInput);
        if (!errors.Items.ContainsKey("photoUrl"))
        {
            photo = ImageInput.Parse(request.PhotoUrl, PhotoPath(id), images, allowExternal: false);
            if (photo.Action == ImageAction.Keep && isNew) photo = new(ImageAction.Invalid, Error: "La foto no es válida.");
            if (photo.Action == ImageAction.Invalid) errors.Add("photoUrl", photo.Error!);
        }
        return (errors, birth, photo);
    }

    private async Task<OperationResult<PlayerDto>> SaveAsync(Func<OperationResult<PlayerDto>> onSuccess, CancellationToken ct)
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
        catch (DbUpdateException ex) when (ex.IsUniqueViolation(PersistenceExtensions.UniqueIndexes.PlayerNumber))
        {
            return OperationResult<PlayerDto>.Invalid(new ValidationErrors().Add("number", "Ese número ya está ocupado en el equipo.").Items);
        }
    }

    private Task<string?> PhotoHashAsync(Guid id, CancellationToken ct) =>
        db.PlayerPhotos.AsNoTracking().Where(p => p.PlayerId == id).Select(p => p.Hash).FirstOrDefaultAsync(ct);

    private static OperationResult<PlayerDto> VersionConflict() =>
        OperationResult<PlayerDto>.Conflict("El jugador fue modificado por otra persona. Recarga e intenta de nuevo.");

    internal static string PhotoPath(Guid id) => $"/api/v1/players/{id}/photo";

    /// <summary>birthDate solo con personal.view sobre el equipo del jugador (API3:2023, minimización).</summary>
    internal static PlayerDto ToDto(Player p, Actor actor, string? photoHash)
    {
        var personal = Authorization.Can(actor, PermissionAction.PersonalView, new PermissionContext(TeamId: p.TeamId));
        return new(p.Id, p.FirstName, p.LastName, p.TeamId, p.Position, p.Number,
            personal ? p.BirthDate?.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture) : null,
            p.Nationality, photoHash is null ? null : ImageInput.VersionedUrl(PhotoPath(p.Id), photoHash), p.Status, Text.Version(p.Version));
    }
}
