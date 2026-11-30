using CanchaPro.Domain;

namespace CanchaPro.Application.Auth;

// Son tipos explícitos: nunca se serializa la entidad User (evita exponer hash, sello o bloqueos).

public sealed record LoginRequest(string Email, string Password);

public sealed record UserPreferencesDto(Guid? DefaultTournamentId);

public sealed record UserDto(
    Guid Id,
    string Name,
    string Email,
    string? PhotoUrl,
    bool Active,
    Guid? TeamId,
    UserPreferencesDto Preferences,
    IReadOnlyList<Role> Roles,
    string? Version = null);

/// <summary>Respuesta de sesión: access token de vida corta (solo en memoria del cliente).</summary>
public sealed record SessionResponse(string AccessToken, int ExpiresIn, UserDto User);

/// <summary>Resultado interno de login/refresh: incluye lo que va en cookie y cabecera, no en el cuerpo.</summary>
public sealed record SessionIssued(
    SessionResponse Response,
    string RefreshToken,
    DateTimeOffset RefreshExpiresAt,
    string CsrfToken);

/// <summary>Respuesta de la emisión: el enlace (con el token en el fragmento) se entrega solo aquí, una vez.</summary>
public sealed record InvitationIssued(Guid UserId, DateTimeOffset ExpiresAt, string Link);

public sealed record InvitationTokenRequest(string? Token);

public sealed record InvitationAcceptRequest(string? Token, string? Password);

/// <summary>Datos para que la persona confirme que la invitación es suya, con el correo parcialmente oculto.</summary>
public sealed record InvitationInfo(string Name, string Email);

public enum AuthFailure
{
    /// <summary>Credenciales inválidas, usuario inexistente, inactivo o bloqueado: misma respuesta (anti enumeración).</summary>
    InvalidCredentials,
    /// <summary>Token de renovación ausente, desconocido, vencido, revocado o reutilizado.</summary>
    InvalidSession,
    /// <summary>Token anti-CSRF ausente o distinto del de la sesión.</summary>
    CsrfMismatch,
}

public sealed record AuthResult(SessionIssued? Session, AuthFailure? Failure)
{
    public static AuthResult Ok(SessionIssued s) => new(s, null);
    public static AuthResult Fail(AuthFailure f) => new(null, f);
}

public interface IAuthService
{
    Task<AuthResult> LoginAsync(LoginRequest request, RequestContext info, CancellationToken ct);
    Task<AuthResult> RefreshAsync(string? refreshToken, string? csrfToken, RequestContext info, CancellationToken ct);
    /// <summary>Cierra la sesión actual (revoca su familia). Idempotente.</summary>
    Task<AuthFailure?> LogoutAsync(string? refreshToken, string? csrfToken, RequestContext info, CancellationToken ct);
    /// <summary>Revocación global: todas las sesiones y access tokens del usuario (cambia el sello).</summary>
    Task RevokeAllSessionsAsync(Guid userId, string reason, RequestContext info, CancellationToken ct);
    Task<UserDto?> GetUserAsync(Guid userId, CancellationToken ct);
}

public interface IInvitationService
{
    Task<Common.OperationResult<InvitationIssued>> IssueAsync(Guid userId, Domain.Security.Actor actor, RequestContext ctx, CancellationToken ct);
    Task<Common.OperationResult<InvitationIssued>> RevokeAsync(Guid userId, Domain.Security.Actor actor, RequestContext ctx, CancellationToken ct);
    Task<Common.OperationResult<InvitationInfo>> InspectAsync(string? token, RequestContext ctx, CancellationToken ct);
    Task<Common.OperationResult<InvitationInfo>> AcceptAsync(InvitationAcceptRequest request, RequestContext ctx, CancellationToken ct);
}

/// <summary>Emite access tokens (JWT). Implementado en la capa Api, que conoce la configuración.</summary>
public interface IAccessTokenIssuer
{
    (string Token, int ExpiresInSeconds) Issue(Guid userId, string securityStamp);
}
