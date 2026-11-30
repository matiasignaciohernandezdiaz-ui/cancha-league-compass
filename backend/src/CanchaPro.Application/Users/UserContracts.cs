using System.Text.RegularExpressions;
using CanchaPro.Application.Auth;
using CanchaPro.Application.Common;
using CanchaPro.Domain;
using CanchaPro.Domain.Security;

namespace CanchaPro.Application.Users;

/// <summary>photoUrl: el administrador solo puede conservar la foto (su URL) o quitarla (vacío); subirla es del propio usuario.</summary>
public sealed record UserRequest(string? Name, string? Email, string? PhotoUrl, bool? Active, Guid? TeamId, IReadOnlyList<Role>? Roles);

public sealed record UserActiveRequest(bool? Active);

public sealed record ProfileRequest(string? Name, string? PhotoUrl, UserPreferencesDto? Preferences);

/// <summary>Datos mínimos para asignar árbitros (sin correo ni otros datos de contacto).</summary>
public sealed record RefereeDto(Guid Id, string Name);

public sealed record UserQuery(int Page, int PageSize, string? Q, Role? Role, bool? Active) : PageQuery(Page, PageSize, Q);

public static partial class UserRules
{
    public const int NameMax = 60, EmailMax = 120, QueryMax = 100;

    [GeneratedRegex(@"^[^\s@]+@[^\s@]+\.[^\s@]+$")]
    private static partial Regex EmailPattern();

    public static string NormalizeEmail(string? email) => (email ?? "").Trim().ToLowerInvariant();

    /// <summary>Campos del usuario; unicidad del correo, equipo y administradores activos los comprueba el servicio.</summary>
    public static ValidationErrors Validate(UserRequest r)
    {
        var e = Name(new ValidationErrors(), r.Name);
        var email = NormalizeEmail(r.Email);
        if (email.Length == 0) e.Add("email", "El correo es obligatorio.");
        else if (email.Length > EmailMax || !EmailPattern().IsMatch(email)) e.Add("email", "Correo no válido.");
        if (r.Active is null) e.Add("active", "Indica si está activo.");
        if (r.Roles is not { Count: > 0 }) e.Add("roles", "Asigna al menos un rol.");
        else if (r.Roles.Contains(Role.Delegado) && (r.TeamId is null || r.TeamId == Guid.Empty)) e.Add("teamId", "El delegado necesita un equipo.");
        return e;
    }

    public static ValidationErrors Validate(ProfileRequest r) => Name(new ValidationErrors(), r.Name);

    private static ValidationErrors Name(ValidationErrors e, string? name)
    {
        var value = (name ?? "").Trim();
        if (value.Length == 0) e.Add("name", "El nombre es obligatorio.");
        else if (value.Length > NameMax) e.Add("name", $"Máximo {NameMax} caracteres.");
        return e;
    }
}

public interface IUserService
{
    Task<OperationResult<PagedResult<UserDto>>> ListAsync(UserQuery query, Actor actor, RequestContext ctx, CancellationToken ct);
    Task<OperationResult<UserDto>> CreateAsync(UserRequest request, Actor actor, RequestContext ctx, CancellationToken ct);
    Task<OperationResult<UserDto>> UpdateAsync(Guid id, UserRequest request, string? ifMatch, Actor actor, RequestContext ctx, CancellationToken ct);
    Task<OperationResult<UserDto>> SetActiveAsync(Guid id, bool? active, string? ifMatch, Actor actor, RequestContext ctx, CancellationToken ct);
    Task<OperationResult<IReadOnlyList<RefereeDto>>> RefereesAsync(Actor actor, RequestContext ctx, CancellationToken ct);
    Task<Images.ImageFile?> GetPhotoAsync(Guid id, CancellationToken ct);
    Task<OperationResult<UserDto>> UpdateProfileAsync(ProfileRequest request, string? ifMatch, Actor actor, RequestContext ctx, CancellationToken ct);
}
