using System.Data;
using CanchaPro.Application;
using CanchaPro.Application.Auth;
using CanchaPro.Application.Common;
using CanchaPro.Application.Users;
using CanchaPro.Domain;
using CanchaPro.Domain.Entities;
using CanchaPro.Domain.Security;
using CanchaPro.Infrastructure.Auth;
using CanchaPro.Application.Images;
using CanchaPro.Infrastructure.Common;
using CanchaPro.Infrastructure.Images;
using CanchaPro.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace CanchaPro.Infrastructure.Users;

/// <summary>
/// Usuarios (users.manage: solo administradores). Nunca se eliminan: se desactivan, y al desactivar se revocan
/// sus sesiones y access tokens. Siempre queda ≥1 administrador activo: la comprobación y la escritura van en una
/// transacción serializable para que dos cambios simultáneos no dejen la liga sin administradores.
/// Los usuarios nuevos se crean sin contraseña (no pueden iniciar sesión hasta que exista la invitación).
/// </summary>
internal sealed class UserService(CanchaProDbContext db, IClock clock, AccessDenials denials, IAuthService auth, IImageProcessor images) : IUserService
{
    private const string LastAdmin = "Debe existir al menos un administrador activo.";
    private const string OwnPhotoOnly = "Solo la propia persona puede subir su foto (desde su perfil). Aquí solo se puede conservar o quitar.";

    public async Task<OperationResult<PagedResult<UserDto>>> ListAsync(UserQuery query, Actor actor, RequestContext ctx, CancellationToken ct)
    {
        if (!Authorization.Can(actor, PermissionAction.UsersManage))
            return await denials.DenyAsync<PagedResult<UserDto>>(actor, PermissionAction.UsersManage, "user", null, ctx, ct);
        var q = db.Users.AsNoTracking().Include(u => u.Roles).AsQueryable();
        if (query.Role is { } role) q = q.Where(u => u.Roles.Any(r => r.Role == role));
        if (query.Active is { } active) q = q.Where(u => u.Active == active);
        var list = await q.ToListAsync(ct);
        var term = Text.Normalize(query.Q is { Length: > UserRules.QueryMax } s ? s[..UserRules.QueryMax] : query.Q);
        if (term.Length > 0)
            list = list.Where(u => Text.Normalize(u.Name).Contains(term, StringComparison.Ordinal) || u.Email.Contains(term, StringComparison.Ordinal)).ToList();
        var sorted = list.OrderBy(u => Text.Normalize(u.Name), StringComparer.Ordinal).ThenBy(u => u.Email, StringComparer.Ordinal).ToList();
        var page = query.SafePage;
        var size = query.SafePageSize;
        var pageUsers = sorted.Skip((page - 1) * size).Take(size).ToList();
        var ids = pageUsers.Select(u => u.Id).ToList();
        var photos = await db.UserPhotos.AsNoTracking().Where(p => ids.Contains(p.UserId))
            .Select(p => new { p.UserId, p.Hash }).ToDictionaryAsync(p => p.UserId, p => p.Hash, ct); // sin el contenido de la imagen
        var items = pageUsers.Select(u => AuthService.ToDto(u, photos.GetValueOrDefault(u.Id))).ToList();
        return OperationResult<PagedResult<UserDto>>.Ok(new(items, page, size, sorted.Count));
    }

    public async Task<OperationResult<UserDto>> CreateAsync(UserRequest request, Actor actor, RequestContext ctx, CancellationToken ct)
    {
        if (!Authorization.Can(actor, PermissionAction.UsersManage))
            return await denials.DenyAsync<UserDto>(actor, PermissionAction.UsersManage, "user", null, ctx, ct);
        var errors = await ValidateAsync(request, null, ct);
        if (!string.IsNullOrWhiteSpace(request.PhotoUrl)) errors.Add("photoUrl", OwnPhotoOnly);
        if (errors.Any) return OperationResult<UserDto>.Invalid(errors.Items);

        var user = new User { Name = "", Email = "", PasswordHash = null };
        Apply(user, request);
        db.Users.Add(user);
        db.Audit(clock, actor.UserId, "user.create", ctx.IpAddress, Details(user));
        return await SaveAsync(() => Task.FromResult(OperationResult<UserDto>.Created(AuthService.ToDto(user, null))), ct);
    }

    public async Task<OperationResult<UserDto>> UpdateAsync(Guid id, UserRequest request, string? ifMatch, Actor actor, RequestContext ctx, CancellationToken ct)
    {
        if (!Authorization.Can(actor, PermissionAction.UsersManage))
            return await denials.DenyAsync<UserDto>(actor, PermissionAction.UsersManage, "user", id, ctx, ct);
        return await SerializableAsync(async () =>
        {
            if (await LoadAsync(id, ct) is not { } user) return OperationResult<UserDto>.NotFound();
            if (!db.ApplyIfMatch(user, ifMatch)) return Conflict();
            var errors = await ValidateAsync(request, id, ct);
            // El administrador solo conserva (reenvía la URL) o quita (vacío) la foto de otra persona (moderación).
            var photo = ImageInput.Parse(request.PhotoUrl, AuthService.PhotoPath(id), images, allowExternal: false);
            if (photo.Action is ImageAction.Replace or ImageAction.Invalid) errors.Add("photoUrl", photo.Action == ImageAction.Replace ? OwnPhotoOnly : photo.Error!);
            if (errors.Any) return OperationResult<UserDto>.Invalid(errors.Items);
            var deactivated = user.Active && request.Active == false;
            Apply(user, request);
            if (!await AdminRemainsAsync(user, ct)) return OperationResult<UserDto>.Rule(LastAdmin);
            var (hash, photoChanged) = await ApplyPhotoAsync(user, photo, ct);
            db.Audit(clock, actor.UserId, "user.update", ctx.IpAddress, Details(user));
            if (photoChanged) db.Audit(clock, actor.UserId, "user.photo.remove", ctx.IpAddress, id.ToString());
            await db.SaveChangesAsync(ct);
            if (deactivated) await auth.RevokeAllSessionsAsync(user.Id, "user.deactivated", ctx, ct);
            return OperationResult<UserDto>.Ok(AuthService.ToDto(user, hash));
        }, ct);
    }

    public async Task<OperationResult<UserDto>> SetActiveAsync(Guid id, bool? active, string? ifMatch, Actor actor, RequestContext ctx, CancellationToken ct)
    {
        if (!Authorization.Can(actor, PermissionAction.UsersManage))
            return await denials.DenyAsync<UserDto>(actor, PermissionAction.UsersManage, "user", id, ctx, ct);
        if (active is not { } value) return OperationResult<UserDto>.Invalid(new ValidationErrors().Add("active", "Indica si está activo.").Items);
        return await SerializableAsync(async () =>
        {
            if (await LoadAsync(id, ct) is not { } user) return OperationResult<UserDto>.NotFound();
            if (!db.ApplyIfMatch(user, ifMatch)) return Conflict();
            var hash = await AuthService.PhotoHashAsync(db, id, ct);
            if (user.Active == value) return OperationResult<UserDto>.Ok(AuthService.ToDto(user, hash));
            user.Active = value;
            if (!await AdminRemainsAsync(user, ct)) return OperationResult<UserDto>.Rule(LastAdmin);
            db.Audit(clock, actor.UserId, value ? "user.activate" : "user.deactivate", ctx.IpAddress, user.Id.ToString());
            await db.SaveChangesAsync(ct);
            if (!value) await auth.RevokeAllSessionsAsync(user.Id, "user.deactivated", ctx, ct);
            return OperationResult<UserDto>.Ok(AuthService.ToDto(user, hash));
        }, ct);
    }

    public async Task<OperationResult<IReadOnlyList<RefereeDto>>> RefereesAsync(Actor actor, RequestContext ctx, CancellationToken ct)
    {
        if (!Authorization.Can(actor, PermissionAction.MatchSchedule))
            return await denials.DenyAsync<IReadOnlyList<RefereeDto>>(actor, PermissionAction.MatchSchedule, "referee", null, ctx, ct);
        var list = await db.Users.AsNoTracking().Where(u => u.Active && u.Roles.Any(r => r.Role == Role.Arbitro))
            .Select(u => new RefereeDto(u.Id, u.Name)).ToListAsync(ct);
        return OperationResult<IReadOnlyList<RefereeDto>>.Ok(list.OrderBy(r => Text.Normalize(r.Name), StringComparer.Ordinal).ThenBy(r => r.Id).ToList());
    }

    /// <summary>Foto de perfil: misma visibilidad para cualquier usuario con sesión (el endpoint exige sesión).</summary>
    public async Task<ImageFile?> GetPhotoAsync(Guid id, CancellationToken ct) =>
        await db.UserPhotos.AsNoTracking().Where(p => p.UserId == id)
            .Select(p => new ImageFile(p.Content, p.ContentType, p.Hash)).FirstOrDefaultAsync(ct);

    /// <summary>Nombre, foto y preferencias propios: roles, estado, equipo y correo no se cambian aquí.</summary>
    public async Task<OperationResult<UserDto>> UpdateProfileAsync(ProfileRequest request, string? ifMatch, Actor actor, RequestContext ctx, CancellationToken ct)
    {
        if (actor.UserId is not { } id) return OperationResult<UserDto>.Denied(false);
        if (await LoadAsync(id, ct) is not { } user) return OperationResult<UserDto>.Denied(false);
        if (!db.ApplyIfMatch(user, ifMatch)) return Conflict();

        var errors = UserRules.Validate(request);
        var tournamentId = request.Preferences?.DefaultTournamentId;
        if (tournamentId is { } tid)
        {
            // Un torneo en borrador solo es válido para quien puede verlo (no revela que existe).
            var status = await db.Tournaments.AsNoTracking().Where(t => t.Id == tid).Select(t => (TournamentStatus?)t.Status).FirstOrDefaultAsync(ct);
            if (status is not { } st || !Authorization.CanSeeTournament(actor, st))
                errors.Add("preferences.defaultTournamentId", "Selecciona un torneo.");
        }
        // photoUrl: data URL ⇒ foto nueva (normalizada a WebP sin metadatos); la URL propia ⇒ conservar; vacío ⇒ quitar.
        var photo = ImageInput.Parse(request.PhotoUrl, AuthService.PhotoPath(id), images, allowExternal: false);
        if (photo.Action == ImageAction.Invalid) errors.Add("photoUrl", photo.Error!);
        if (errors.Any) return OperationResult<UserDto>.Invalid(errors.Items);

        user.Name = request.Name!.Trim();
        user.DefaultTournamentId = tournamentId;
        var (hash, photoChanged) = await ApplyPhotoAsync(user, photo, ct);
        db.Audit(clock, id, "user.profile", ctx.IpAddress, id.ToString());
        if (photoChanged) db.Audit(clock, id, hash is null ? "user.photo.remove" : "user.photo", ctx.IpAddress, id.ToString());
        try
        {
            return await SaveAsync(() => Task.FromResult(OperationResult<UserDto>.Ok(AuthService.ToDto(user, hash))), ct);
        }
        catch (DbUpdateException ex) when (tournamentId is not null && ex.IsForeignKeyViolation())
        {
            // El torneo se eliminó entre la validación y el guardado: nada quedó guardado.
            return OperationResult<UserDto>.Invalid(new ValidationErrors().Add("preferences.defaultTournamentId", "Selecciona un torneo.").Items);
        }
    }

    /// <summary>Aplica la acción sobre la foto guardada; devuelve el hash resultante y si cambió algo.</summary>
    private async Task<(string? Hash, bool Changed)> ApplyPhotoAsync(User user, ImageInput photo, CancellationToken ct)
    {
        var existing = await db.UserPhotos.FirstOrDefaultAsync(p => p.UserId == user.Id, ct);
        switch (photo.Action)
        {
            case ImageAction.Keep:
                return (existing?.Hash, false);
            case ImageAction.Replace:
                var img = photo.Image!;
                if (existing is null)
                {
                    existing = new UserPhoto { UserId = user.Id, Content = img.Content, ContentType = img.ContentType, Hash = img.Hash };
                    db.UserPhotos.Add(existing);
                }
                (existing.Content, existing.ContentType, existing.Hash, existing.Width, existing.Height, existing.UpdatedAt) =
                    (img.Content, img.ContentType, img.Hash, img.Width, img.Height, clock.UtcNow);
                return (img.Hash, true);
            default: // Remove
                if (existing is null) return (null, false);
                db.UserPhotos.Remove(existing);
                return (null, true);
        }
    }

    private Task<User?> LoadAsync(Guid id, CancellationToken ct) => db.Users.Include(u => u.Roles).FirstOrDefaultAsync(u => u.Id == id, ct);

    private async Task<ValidationErrors> ValidateAsync(UserRequest r, Guid? id, CancellationToken ct)
    {
        var errors = UserRules.Validate(r);
        if (!errors.Items.ContainsKey("email"))
        {
            var email = UserRules.NormalizeEmail(r.Email);
            if (await db.Users.AnyAsync(u => u.Id != id && u.Email == email, ct)) errors.Add("email", "Ya existe un usuario con ese correo.");
        }
        if (!errors.Items.ContainsKey("teamId") && r.Roles?.Contains(Role.Delegado) == true && !await db.Teams.AnyAsync(t => t.Id == r.TeamId, ct))
            errors.Add("teamId", "Selecciona un equipo.");
        return errors;
    }

    /// <summary>El equipo solo se guarda para delegados; la contraseña y las preferencias no se tocan.</summary>
    private static void Apply(User u, UserRequest r)
    {
        u.Name = r.Name!.Trim();
        u.Email = UserRules.NormalizeEmail(r.Email);
        u.Active = r.Active!.Value;
        var roles = r.Roles!.Distinct().ToHashSet();
        u.TeamId = roles.Contains(Role.Delegado) ? r.TeamId : null;
        u.Roles.RemoveAll(x => !roles.Contains(x.Role));
        foreach (var role in roles.Where(x => u.Roles.All(y => y.Role != x))) u.Roles.Add(new UserRole { UserId = u.Id, Role = role });
    }

    /// <summary>Administradores activos tras el cambio: los demás según la BD más este usuario según su estado nuevo.</summary>
    private async Task<bool> AdminRemainsAsync(User changed, CancellationToken ct) =>
        (changed.Active && changed.Roles.Any(r => r.Role == Role.Admin)) ||
        await db.Users.AnyAsync(u => u.Id != changed.Id && u.Active && u.Roles.Any(r => r.Role == Role.Admin), ct);

    // Auditoría: id, roles, estado y equipo; sin nombre ni correo.
    private static string Details(User u) =>
        $"{u.Id} roles:{string.Join(',', u.Roles.Select(r => r.Role).Order())} active:{u.Active} team:{u.TeamId}";

    private async Task<OperationResult<UserDto>> SerializableAsync(Func<Task<OperationResult<UserDto>>> work, CancellationToken ct)
    {
        try
        {
            return await db.Database.CreateExecutionStrategy().ExecuteAsync(async () =>
            {
                db.ChangeTracker.Clear(); // un reintento parte de los datos actuales
                await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, ct);
                var result = await work();
                if (result.Status == OperationStatus.Ok) await tx.CommitAsync(ct);
                return result;
            });
        }
        catch (DbUpdateConcurrencyException)
        {
            return Conflict();
        }
        catch (DbUpdateException ex) when (ex.IsUniqueViolation(PersistenceExtensions.UniqueIndexes.UserEmail))
        {
            return OperationResult<UserDto>.Invalid(new ValidationErrors().Add("email", "Ya existe un usuario con ese correo.").Items);
        }
        catch (Microsoft.EntityFrameworkCore.Storage.RetryLimitExceededException)
        {
            return Conflict(); // bloqueo mutuo persistente entre cambios simultáneos
        }
    }

    private async Task<OperationResult<UserDto>> SaveAsync(Func<Task<OperationResult<UserDto>>> onSuccess, CancellationToken ct)
    {
        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateConcurrencyException)
        {
            return Conflict();
        }
        catch (DbUpdateException ex) when (ex.IsUniqueViolation(PersistenceExtensions.UniqueIndexes.UserEmail))
        {
            return OperationResult<UserDto>.Invalid(new ValidationErrors().Add("email", "Ya existe un usuario con ese correo.").Items);
        }
        return await onSuccess();
    }

    private static OperationResult<UserDto> Conflict() =>
        OperationResult<UserDto>.Conflict("El usuario fue modificado por otra persona. Recarga e intenta de nuevo.");
}
