using System.Data;
using CanchaPro.Application;
using CanchaPro.Application.Auth;
using CanchaPro.Application.Common;
using CanchaPro.Domain.Entities;
using CanchaPro.Domain.Security;
using CanchaPro.Infrastructure.Common;
using CanchaPro.Infrastructure.Persistence;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace CanchaPro.Infrastructure.Auth;

/// <summary>
/// Invitaciones: el administrador emite un enlace (token de 256 bits en el fragmento #token=) para un usuario activo
/// sin contraseña; la persona lo usa una vez para definir su contraseña y después inicia sesión normalmente.
/// Solo se guarda el SHA-256 del token. Cualquier token no utilizable recibe la misma respuesta (sin enumeración).
/// </summary>
internal sealed class InvitationService(
    CanchaProDbContext db, IClock clock, AccessDenials denials, IPasswordHasher<User> hasher,
    IOptions<AuthOptions> auth, IOptions<InvitationOptions> invitations) : IInvitationService
{
    private const string Unusable = "El enlace de invitación no es válido o ya no está vigente.";
    private const int TokenMaxLength = 100;

    public async Task<OperationResult<InvitationIssued>> IssueAsync(Guid userId, Actor actor, RequestContext ctx, CancellationToken ct)
    {
        if (!Authorization.Can(actor, PermissionAction.UsersManage))
            return await denials.DenyAsync<InvitationIssued>(actor, PermissionAction.UsersManage, "user.invitation", userId, ctx, ct);
        var acceptUrl = invitations.Value.AcceptUrl;
        if (!InvitationOptions.IsValidAcceptUrl(acceptUrl))
            return OperationResult<InvitationIssued>.Rule("Las invitaciones no están configuradas (Invitations:AcceptUrl).");

        var user = await db.Users.AsNoTracking().Where(u => u.Id == userId).Select(u => new { u.Active, HasPassword = u.PasswordHash != null }).FirstOrDefaultAsync(ct);
        if (user is null) return OperationResult<InvitationIssued>.NotFound();
        if (!user.Active || user.HasPassword) return OperationResult<InvitationIssued>.Rule("Solo se invita a usuarios activos que aún no tienen contraseña.");

        var token = AuthService.NewSecret();
        var now = clock.UtcNow;
        var expires = now.AddHours(auth.Value.InvitationHours);
        // Serializable: dos emisiones simultáneas no pueden dejar dos invitaciones vigentes para el mismo usuario.
        return await SerializableAsync(async () =>
        {
            await RevokePendingAsync(userId, now, ct);
            db.UserInvitations.Add(new UserInvitation { UserId = userId, TokenHash = AuthService.Sha256(token), CreatedAt = now, ExpiresAt = expires, CreatedBy = actor.UserId });
            db.Audit(clock, actor.UserId, "user.invite", ctx.IpAddress, FormattableString.Invariant($"{userId} vence:{expires:yyyy-MM-ddTHH:mmZ}"));
            await db.SaveChangesAsync(ct);
            return OperationResult<InvitationIssued>.Ok(new InvitationIssued(userId, expires, $"{acceptUrl}#token={token}"));
        }, ct);
    }

    public async Task<OperationResult<InvitationIssued>> RevokeAsync(Guid userId, Actor actor, RequestContext ctx, CancellationToken ct)
    {
        if (!Authorization.Can(actor, PermissionAction.UsersManage))
            return await denials.DenyAsync<InvitationIssued>(actor, PermissionAction.UsersManage, "user.invitation", userId, ctx, ct);
        if (!await db.Users.AnyAsync(u => u.Id == userId, ct)) return OperationResult<InvitationIssued>.NotFound();
        if (await RevokePendingAsync(userId, clock.UtcNow, ct) == 0) return OperationResult<InvitationIssued>.NotFound();
        db.Audit(clock, actor.UserId, "user.invite.revoke", ctx.IpAddress, userId.ToString());
        await db.SaveChangesAsync(ct);
        return OperationResult<InvitationIssued>.NoContent();
    }

    public async Task<OperationResult<InvitationInfo>> InspectAsync(string? token, RequestContext ctx, CancellationToken ct)
    {
        var found = await FindUsableAsync(token, ct);
        if (found is null) return await RejectAsync("user.invite.inspect", null, ctx, ct);
        return OperationResult<InvitationInfo>.Ok(new InvitationInfo(found.User!.Name, Mask(found.User.Email)));
    }

    public async Task<OperationResult<InvitationInfo>> AcceptAsync(InvitationAcceptRequest request, RequestContext ctx, CancellationToken ct)
    {
        var found = await FindUsableAsync(request.Token, ct);
        if (found is null) return await RejectAsync("user.invite.accept", null, ctx, ct);
        var user = found.User!;
        if (PasswordPolicy.Validate(request.Password, user.Email, user.Name) is { } problem)
            return OperationResult<InvitationInfo>.Invalid(new ValidationErrors().Add("password", problem).Items);

        var now = clock.UtcNow;
        var hash = hasher.HashPassword(user, request.Password!);
        var stamp = Guid.NewGuid().ToString("N");
        var accepted = await db.Database.CreateExecutionStrategy().ExecuteAsync(async () =>
        {
            db.ChangeTracker.Clear();
            await using var tx = await db.Database.BeginTransactionAsync(ct);
            // Consumo atómico: solo una solicitud encuentra la invitación sin usar ni revocar (como el refresh token).
            var consumed = await db.UserInvitations.Where(i => i.Id == found.Id && i.UsedAt == null && i.RevokedAt == null)
                .ExecuteUpdateAsync(s => s.SetProperty(i => i.UsedAt, now), ct);
            if (consumed == 0) return false;
            // La contraseña solo se fija si el usuario sigue activo y sin contraseña; se renueva el sello de seguridad.
            var updated = await db.Users.Where(u => u.Id == user.Id && u.Active && u.PasswordHash == null)
                .ExecuteUpdateAsync(s => s.SetProperty(u => u.PasswordHash, hash).SetProperty(u => u.SecurityStamp, stamp)
                    .SetProperty(u => u.FailedLoginCount, 0).SetProperty(u => u.LockoutEnd, (DateTimeOffset?)null), ct);
            if (updated == 0) return false;
            db.Audit(clock, user.Id, "user.invite.accept", ctx.IpAddress, user.Id.ToString());
            await db.SaveChangesAsync(ct);
            await tx.CommitAsync(ct);
            return true;
        });
        return accepted ? OperationResult<InvitationInfo>.NoContent() : await RejectAsync("user.invite.accept", user.Id, ctx, ct);
    }

    /// <summary>Invitación vigente con su usuario activo y sin contraseña; null en cualquier otro caso.</summary>
    private async Task<UserInvitation?> FindUsableAsync(string? token, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(token) || token.Length > TokenMaxLength) return null;
        var hash = AuthService.Sha256(token);
        var found = await db.UserInvitations.AsNoTracking().Include(i => i.User)
            .FirstOrDefaultAsync(i => i.TokenHash == hash && i.UsedAt == null && i.RevokedAt == null, ct);
        // El vencimiento se compara en memoria: SQLite no compara DateTimeOffset en la base.
        return found is { User: { Active: true, PasswordHash: null } } && found.ExpiresAt > clock.UtcNow ? found : null;
    }

    private Task<int> RevokePendingAsync(Guid userId, DateTimeOffset now, CancellationToken ct) =>
        db.UserInvitations.Where(i => i.UserId == userId && i.UsedAt == null && i.RevokedAt == null)
            .ExecuteUpdateAsync(s => s.SetProperty(i => i.RevokedAt, now), ct);

    /// <summary>Respuesta única para token inexistente, vencido, usado, revocado o de un usuario no apto.</summary>
    private async Task<OperationResult<InvitationInfo>> RejectAsync(string action, Guid? userId, RequestContext ctx, CancellationToken ct)
    {
        db.ChangeTracker.Clear();
        db.Audit(clock, userId, action, ctx.IpAddress, "invitación no utilizable", "denied");
        await db.SaveChangesAsync(ct);
        return OperationResult<InvitationInfo>.Invalid(new ValidationErrors().Add("token", Unusable).Items);
    }

    /// <summary>"pia.nunez@liga.cl" → "p***@l***.cl".</summary>
    internal static string Mask(string email)
    {
        var at = email.IndexOf('@', StringComparison.Ordinal);
        if (at <= 0) return "***";
        var domain = email[(at + 1)..];
        var dot = domain.LastIndexOf('.');
        var tld = dot > 0 ? domain[dot..] : "";
        return $"{email[0]}***@{(domain.Length > 0 ? domain[0] : '*')}***{tld}";
    }

    private async Task<OperationResult<InvitationIssued>> SerializableAsync(Func<Task<OperationResult<InvitationIssued>>> work, CancellationToken ct)
    {
        try
        {
            return await db.Database.CreateExecutionStrategy().ExecuteAsync(async () =>
            {
                db.ChangeTracker.Clear();
                await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, ct);
                var result = await work();
                if (result.Status == OperationStatus.Ok) await tx.CommitAsync(ct);
                return result;
            });
        }
        catch (Microsoft.EntityFrameworkCore.Storage.RetryLimitExceededException)
        {
            return OperationResult<InvitationIssued>.Conflict("Otra emisión de invitación está en curso. Intenta de nuevo.");
        }
    }
}
