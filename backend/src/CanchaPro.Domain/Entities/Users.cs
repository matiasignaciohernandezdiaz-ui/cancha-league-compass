using CanchaPro.Domain.Common;

namespace CanchaPro.Domain.Entities;

/// <summary>
/// Usuario. Los usuarios se desactivan, nunca se eliminan; siempre debe quedar ≥1 administrador activo.
/// La contraseña solo se guarda como hash (PasswordHasher de ASP.NET Core Identity), nunca en claro.
/// </summary>
public class User : VersionedEntity
{
    public required string Name { get; set; } // máx. 60
    public required string Email { get; set; } // único, en minúsculas, máx. 120
    public string? PhotoUrl { get; set; }
    public bool Active { get; set; } = true;
    /// <summary>Equipo del delegado (uno por delegado). Se anula si se elimina el equipo.</summary>
    public Guid? TeamId { get; set; }
    public Team? Team { get; set; }
    /// <summary>Preferencia: torneo por defecto en Clasificación y Estadísticas.</summary>
    public Guid? DefaultTournamentId { get; set; }

    // ---- Credenciales y protección de la cuenta (nunca se exponen en la API) ----
    /// <summary>Hash PBKDF2 con sal (formato de Identity). Null = sin contraseña: no puede iniciar sesión.</summary>
    public string? PasswordHash { get; set; }
    /// <summary>
    /// Sello de seguridad: cambia al desactivar, cambiar contraseña o cerrar todas las sesiones.
    /// Los access tokens con un sello distinto dejan de ser válidos de inmediato.
    /// </summary>
    public string SecurityStamp { get; set; } = Guid.NewGuid().ToString("N");
    public int FailedLoginCount { get; set; }
    public DateTimeOffset? LockoutEnd { get; set; }

    public List<UserRole> Roles { get; set; } = [];
}

/// <summary>
/// Token de renovación. Solo se guarda su hash SHA-256. Los tokens de una misma sesión forman una
/// familia: cada uso emite uno nuevo (rotación) y reutilizar uno ya usado revoca toda la familia.
/// </summary>
public class RefreshToken : Entity
{
    public Guid UserId { get; set; }
    public User? User { get; set; }
    /// <summary>SHA-256 del token (hex). El token en claro solo viaja en la cookie HttpOnly.</summary>
    public required string TokenHash { get; set; }
    /// <summary>Sesión a la que pertenece (se revoca completa ante reutilización o cierre de sesión).</summary>
    public Guid FamilyId { get; set; }
    /// <summary>SHA-256 del token anti-CSRF de la sesión: las peticiones con cookie deben presentarlo.</summary>
    public required string CsrfHash { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset ExpiresAt { get; set; }
    /// <summary>Límite absoluto de la sesión aunque se siga renovando.</summary>
    public DateTimeOffset FamilyExpiresAt { get; set; }
    public DateTimeOffset? UsedAt { get; set; }
    public DateTimeOffset? RevokedAt { get; set; }
    public string? RevokedReason { get; set; }
}

/// <summary>
/// Registro de auditoría de seguridad. Nunca contiene contraseñas, tokens ni secretos.
/// </summary>
public class AuditLog : Entity
{
    public DateTimeOffset OccurredAt { get; set; }
    public Guid? UserId { get; set; }
    /// <summary>Evento, p. ej. "auth.login", "auth.refresh.reuse", "admin.bootstrap".</summary>
    public required string Action { get; set; }
    /// <summary>"ok" | "denied" | "locked" | "error".</summary>
    public required string Outcome { get; set; }
    public string? IpAddress { get; set; }
    /// <summary>Detalle no sensible (motivo). Nunca datos personales completos ni credenciales.</summary>
    public string? Details { get; set; }
}

/// <summary>
/// Invitación para que un usuario sin contraseña defina la suya. Solo se guarda el SHA-256 del token; el token en
/// claro se entrega una sola vez al administrador que la emite. Vigente = sin usar, sin revocar y sin vencer.
/// </summary>
public class UserInvitation : Entity
{
    public Guid UserId { get; set; }
    public User? User { get; set; }
    /// <summary>SHA-256 del token (hex).</summary>
    public required string TokenHash { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset ExpiresAt { get; set; }
    public DateTimeOffset? UsedAt { get; set; }
    public DateTimeOffset? RevokedAt { get; set; }
    /// <summary>Administrador que la emitió (sin FK, como la auditoría).</summary>
    public Guid? CreatedBy { get; set; }
}

/// <summary>Foto de perfil normalizada (WebP sin metadatos). Dato personal: solo la ven usuarios con sesión.</summary>
public class UserPhoto : StoredImage
{
    public Guid UserId { get; set; }
}

public class UserRole
{
    public Guid UserId { get; set; }
    public User? User { get; set; }
    public Role Role { get; set; }
}

/// <summary>Notificación leída por un usuario. Las notificaciones se derivan; solo se guarda la lectura.</summary>
public class NotificationRead
{
    public Guid UserId { get; set; }
    /// <summary>Id estable "tipo:entidad" (p. ej. "multa:{guid}").</summary>
    public required string NotificationId { get; set; }
    public DateTimeOffset ReadAt { get; set; }
}
