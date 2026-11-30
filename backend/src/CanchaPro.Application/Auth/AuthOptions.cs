namespace CanchaPro.Application.Auth;

/// <summary>Parámetros de sesión y bloqueo (sección "Auth" de la configuración).</summary>
public sealed class AuthOptions
{
    public const string Section = "Auth";

    /// <summary>Vida del access token (JWT). Corta: se renueva con el refresh token.</summary>
    public int AccessTokenMinutes { get; set; } = 10;
    /// <summary>Vida de cada refresh token (se rota en cada uso).</summary>
    public int RefreshTokenDays { get; set; } = 7;
    /// <summary>Duración máxima absoluta de una sesión aunque se siga renovando.</summary>
    public int SessionMaxDays { get; set; } = 30;
    /// <summary>Intentos fallidos consecutivos antes de bloquear la cuenta.</summary>
    public int MaxFailedAttempts { get; set; } = 5;
    public int LockoutMinutes { get; set; } = 15;
    /// <summary>Vigencia de una invitación.</summary>
    public int InvitationHours { get; set; } = 72;
}

/// <summary>
/// Sección "Invitations". AcceptUrl = pantalla del frontend que recibe el token en el fragmento (#token=…),
/// que el navegador no envía al servidor ni a terceros. Sin configurar, no se emiten invitaciones.
/// </summary>
public sealed class InvitationOptions
{
    public const string Section = "Invitations";
    public string? AcceptUrl { get; set; }

    /// <summary>URL absoluta sin consulta ni fragmento; HTTPS salvo en localhost.</summary>
    public static bool IsValidAcceptUrl(string? url) =>
        Uri.TryCreate(url, UriKind.Absolute, out var u) && string.IsNullOrEmpty(u.Query) && string.IsNullOrEmpty(u.Fragment) &&
        (u.Scheme == Uri.UriSchemeHttps || (u.Scheme == Uri.UriSchemeHttp && u.IsLoopback));
}
