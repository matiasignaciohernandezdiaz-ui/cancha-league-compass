using System.Security.Cryptography;
using System.Text;
using CanchaPro.Application;
using CanchaPro.Application.Auth;
using CanchaPro.Domain.Entities;
using CanchaPro.Infrastructure.Persistence;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace CanchaPro.Infrastructure.Auth;

/// <summary>
/// Autenticación: verificación de contraseña, bloqueo por cuenta, sesiones con refresh tokens
/// rotativos (solo se guarda su hash), detección de reutilización, CSRF por sesión y auditoría.
/// Nunca registra contraseñas, tokens ni secretos.
/// </summary>
internal sealed class AuthService(
    CanchaProDbContext db,
    IPasswordHasher<User> hasher,
    IAccessTokenIssuer tokens,
    IClock clock,
    IOptions<AuthOptions> options) : IAuthService
{
    private readonly AuthOptions _o = options.Value;

    // Hash de una contraseña aleatoria: se verifica contra él cuando el usuario no existe, para que
    // el tiempo de respuesta no revele si el correo está registrado (anti enumeración).
    private static readonly User DummyUser = new() { Name = "-", Email = "-" };
    private static readonly Lazy<string> DummyHash = new(() =>
        new PasswordHasher<User>().HashPassword(DummyUser, Convert.ToBase64String(RandomNumberGenerator.GetBytes(24))));

    public async Task<AuthResult> LoginAsync(LoginRequest request, RequestContext info, CancellationToken ct)
    {
        var email = (request.Email ?? "").Trim().ToLowerInvariant();
        var password = request.Password ?? "";
        var now = clock.UtcNow;

        // Sin seguimiento: los cambios de la cuenta se hacen con UPDATE atómicos, no con la versión leída,
        // para que los intentos simultáneos no se pisen ni terminen en conflicto de concurrencia.
        var user = email.Length is > 0 and <= 120
            ? await db.Users.AsNoTracking().Include(u => u.Roles).FirstOrDefaultAsync(u => u.Email == email, ct)
            : null;

        if (user?.PasswordHash is null)
        {
            hasher.VerifyHashedPassword(DummyUser, DummyHash.Value, password); // mismo coste
            await AuditAsync(null, "auth.login", "denied", info, "credenciales", ct);
            return AuthResult.Fail(AuthFailure.InvalidCredentials);
        }

        var locked = user.LockoutEnd > now;
        var verification = hasher.VerifyHashedPassword(user, user.PasswordHash, password);

        if (locked)
        {
            await AuditAsync(user.Id, "auth.login", "locked", info, "cuenta bloqueada", ct);
            return AuthResult.Fail(AuthFailure.InvalidCredentials); // misma respuesta: no revela el bloqueo
        }

        if (verification == PasswordVerificationResult.Failed)
        {
            // Incremento atómico en la base: cada intento cuenta aunque lleguen varios a la vez. Al llegar al
            // máximo se bloquea y el contador vuelve a 0 en la misma sentencia (SET usa los valores previos).
            var max = _o.MaxFailedAttempts;
            var lockUntil = now.AddMinutes(_o.LockoutMinutes);
            await db.Users.Where(u => u.Id == user.Id).ExecuteUpdateAsync(s => s
                .SetProperty(u => u.LockoutEnd, u => u.FailedLoginCount + 1 >= max ? lockUntil : u.LockoutEnd)
                .SetProperty(u => u.FailedLoginCount, u => u.FailedLoginCount + 1 >= max ? 0 : u.FailedLoginCount + 1), ct);
            var lockedNow = await db.Users.Where(u => u.Id == user.Id).Select(u => u.LockoutEnd).SingleAsync(ct) == lockUntil;
            await AuditAsync(user.Id, "auth.login", "denied", info, lockedNow ? "bloqueo por intentos" : "contraseña", ct);
            return AuthResult.Fail(AuthFailure.InvalidCredentials);
        }

        if (!user.Active || user.Roles.Count == 0)
        {
            await AuditAsync(user.Id, "auth.login", "denied", info, "usuario inactivo", ct);
            return AuthResult.Fail(AuthFailure.InvalidCredentials);
        }

        if (verification == PasswordVerificationResult.SuccessRehashNeeded)
        {
            var previous = user.PasswordHash;
            var rehashed = hasher.HashPassword(user, password);
            await db.Users.Where(u => u.Id == user.Id && u.PasswordHash == previous)
                .ExecuteUpdateAsync(s => s.SetProperty(u => u.PasswordHash, rehashed), ct);
        }
        if (user.FailedLoginCount != 0 || user.LockoutEnd is not null)
            await db.Users.Where(u => u.Id == user.Id)
                .ExecuteUpdateAsync(s => s.SetProperty(u => u.FailedLoginCount, 0).SetProperty(u => u.LockoutEnd, (DateTimeOffset?)null), ct);

        var familyId = Guid.NewGuid();
        var csrf = NewSecret();
        var issued = await CreateSessionAsync(user, familyId, now.AddDays(_o.SessionMaxDays), csrf, ct);
        await AuditAsync(user.Id, "auth.login", "ok", info, null, ct);
        return AuthResult.Ok(issued);
    }

    public async Task<AuthResult> RefreshAsync(string? refreshToken, string? csrfToken, RequestContext info, CancellationToken ct)
    {
        var now = clock.UtcNow;
        var current = await FindTokenAsync(refreshToken, ct);
        if (current is null)
        {
            await AuditAsync(null, "auth.refresh", "denied", info, "token desconocido", ct);
            return AuthResult.Fail(AuthFailure.InvalidSession);
        }
        if (!CsrfMatches(current, csrfToken))
        {
            await AuditAsync(current.UserId, "auth.refresh", "denied", info, "csrf", ct);
            return AuthResult.Fail(AuthFailure.CsrfMismatch);
        }
        if (current.UsedAt is not null || current.RevokedAt is not null)
        {
            // Reutilización de un token ya usado o revocado: posible robo. Se revoca toda la sesión.
            await RevokeFamilyAsync(current.FamilyId, "reutilizacion", now, ct);
            await AuditAsync(current.UserId, "auth.refresh.reuse", "denied", info, "familia revocada", ct);
            return AuthResult.Fail(AuthFailure.InvalidSession);
        }

        var user = current.User!;
        if (current.ExpiresAt <= now || current.FamilyExpiresAt <= now || !user.Active || user.Roles.Count == 0)
        {
            await RevokeFamilyAsync(current.FamilyId, "expirada", now, ct);
            await AuditAsync(user.Id, "auth.refresh", "denied", info, "sesión expirada o usuario inactivo", ct);
            return AuthResult.Fail(AuthFailure.InvalidSession);
        }

        var issued = await RotateAsync(current, csrfToken!, info, now, ct);
        if (issued is null)
        {
            // Otra solicitud lo consumió primero: es una reutilización concurrente.
            await RevokeFamilyAsync(current.FamilyId, "reutilizacion", now, ct);
            await AuditAsync(current.UserId, "auth.refresh.reuse", "denied", info, "familia revocada", ct);
            return AuthResult.Fail(AuthFailure.InvalidSession);
        }
        return AuthResult.Ok(issued);
    }

    /// <summary>
    /// Consume el token con un UPDATE condicional (solo si nadie lo usó ni revocó) y emite el siguiente en la misma
    /// transacción. Una solicitud simultánea espera el bloqueo de la fila y, al confirmar esta, ya no lo encuentra
    /// disponible (null): así nunca salen dos sesiones del mismo token y la revocación alcanza al nuevo.
    /// </summary>
    private Task<SessionIssued?> RotateAsync(RefreshToken current, string csrf, RequestContext info, DateTimeOffset now, CancellationToken ct) =>
        db.Database.CreateExecutionStrategy().ExecuteAsync(async () =>
        {
            db.ChangeTracker.Clear();
            await using var tx = await db.Database.BeginTransactionAsync(ct);
            var consumed = await db.RefreshTokens.Where(t => t.Id == current.Id && t.UsedAt == null && t.RevokedAt == null)
                .ExecuteUpdateAsync(s => s.SetProperty(t => t.UsedAt, now), ct);
            if (consumed == 0) return null;
            var issued = await CreateSessionAsync(current.User!, current.FamilyId, current.FamilyExpiresAt, csrf, ct);
            await AuditAsync(current.UserId, "auth.refresh", "ok", info, null, ct);
            await tx.CommitAsync(ct);
            return (SessionIssued?)issued;
        });

    public async Task<AuthFailure?> LogoutAsync(string? refreshToken, string? csrfToken, RequestContext info, CancellationToken ct)
    {
        var current = await FindTokenAsync(refreshToken, ct);
        if (current is null) return null; // idempotente: no hay sesión que cerrar
        if (!CsrfMatches(current, csrfToken))
        {
            await AuditAsync(current.UserId, "auth.logout", "denied", info, "csrf", ct);
            return AuthFailure.CsrfMismatch;
        }
        await RevokeFamilyAsync(current.FamilyId, "logout", clock.UtcNow, ct);
        await AuditAsync(current.UserId, "auth.logout", "ok", info, null, ct);
        return null;
    }

    public async Task RevokeAllSessionsAsync(Guid userId, string reason, RequestContext info, CancellationToken ct)
    {
        var now = clock.UtcNow;
        var user = await db.Users.FirstOrDefaultAsync(u => u.Id == userId, ct);
        if (user is null) return;
        user.SecurityStamp = Guid.NewGuid().ToString("N"); // invalida también los access tokens vigentes
        await db.RefreshTokens.Where(t => t.UserId == userId && t.RevokedAt == null)
            .ExecuteUpdateAsync(s => s.SetProperty(t => t.RevokedAt, now).SetProperty(t => t.RevokedReason, reason), ct);
        await AuditAsync(userId, "auth.revoke-all", "ok", info, reason, ct);
    }

    public async Task<UserDto?> GetUserAsync(Guid userId, CancellationToken ct)
    {
        var user = await db.Users.AsNoTracking().Include(u => u.Roles).FirstOrDefaultAsync(u => u.Id == userId, ct);
        return user is null ? null : ToDto(user, await PhotoHashAsync(db, userId, ct));
    }

    internal static string PhotoPath(Guid id) => $"/api/v1/users/{id}/photo";

    internal static Task<string?> PhotoHashAsync(CanchaProDbContext db, Guid userId, CancellationToken ct) =>
        db.UserPhotos.AsNoTracking().Where(p => p.UserId == userId).Select(p => p.Hash).FirstOrDefaultAsync(ct);

    /// <summary>photoUrl es la URL versionada de la foto guardada (o null); nunca una URL externa.</summary>
    internal static UserDto ToDto(User u, string? photoHash) => new(
        u.Id, u.Name, u.Email, photoHash is null ? null : Images.ImageInput.VersionedUrl(PhotoPath(u.Id), photoHash), u.Active, u.TeamId,
        new UserPreferencesDto(u.DefaultTournamentId),
        u.Roles.Select(r => r.Role).OrderBy(r => r).ToList(),
        Application.Common.Text.Version(u.Version));

    private async Task<SessionIssued> CreateSessionAsync(
        User user, Guid familyId, DateTimeOffset familyExpiresAt, string csrf, CancellationToken ct)
    {
        var now = clock.UtcNow;
        // Usuarios anteriores a la migración Authentication tienen sello vacío: se les asigna uno (una sola vez,
        // aunque haya inicios simultáneos) y se usa el que quedó guardado.
        if (string.IsNullOrEmpty(user.SecurityStamp))
        {
            var stamp = Guid.NewGuid().ToString("N");
            await db.Users.Where(u => u.Id == user.Id && u.SecurityStamp == "").ExecuteUpdateAsync(s => s.SetProperty(u => u.SecurityStamp, stamp), ct);
            user.SecurityStamp = await db.Users.Where(u => u.Id == user.Id).Select(u => u.SecurityStamp).SingleAsync(ct);
        }
        var refresh = NewSecret();
        var expires = now.AddDays(_o.RefreshTokenDays);
        if (expires > familyExpiresAt) expires = familyExpiresAt;
        db.RefreshTokens.Add(new RefreshToken
        {
            UserId = user.Id,
            TokenHash = Sha256(refresh),
            FamilyId = familyId,
            CsrfHash = Sha256(csrf),
            CreatedAt = now,
            ExpiresAt = expires,
            FamilyExpiresAt = familyExpiresAt,
        });
        await db.SaveChangesAsync(ct);
        var (access, expiresIn) = tokens.Issue(user.Id, user.SecurityStamp);
        return new SessionIssued(new SessionResponse(access, expiresIn, ToDto(user, await PhotoHashAsync(db, user.Id, ct))), refresh, expires, csrf);
    }

    private async Task<RefreshToken?> FindTokenAsync(string? token, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(token) || token.Length > 100) return null;
        var hash = Sha256(token);
        return await db.RefreshTokens.AsNoTracking().Include(t => t.User!).ThenInclude(u => u.Roles)
            .FirstOrDefaultAsync(t => t.TokenHash == hash, ct);
    }

    private Task<int> RevokeFamilyAsync(Guid familyId, string reason, DateTimeOffset now, CancellationToken ct) =>
        db.RefreshTokens.Where(t => t.FamilyId == familyId && t.RevokedAt == null)
            .ExecuteUpdateAsync(s => s.SetProperty(t => t.RevokedAt, now).SetProperty(t => t.RevokedReason, reason), ct);

    private static bool CsrfMatches(RefreshToken token, string? csrf) =>
        !string.IsNullOrEmpty(csrf) && csrf.Length <= 100 &&
        CryptographicOperations.FixedTimeEquals(Encoding.ASCII.GetBytes(Sha256(csrf)), Encoding.ASCII.GetBytes(token.CsrfHash));

    private async Task AuditAsync(Guid? userId, string action, string outcome, RequestContext info, string? details, CancellationToken ct)
    {
        db.AuditLogs.Add(new AuditLog
        {
            OccurredAt = clock.UtcNow,
            UserId = userId,
            Action = action,
            Outcome = outcome,
            IpAddress = info.IpAddress,
            Details = details,
        });
        await db.SaveChangesAsync(ct);
    }

    /// <summary>Secreto aleatorio de 256 bits en Base64Url (refresh token, token CSRF).</summary>
    internal static string NewSecret() =>
        Convert.ToBase64String(RandomNumberGenerator.GetBytes(32)).TrimEnd('=').Replace('+', '-').Replace('/', '_');

    internal static string Sha256(string value) =>
        Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(value)));
}
