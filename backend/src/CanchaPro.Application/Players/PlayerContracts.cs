using System.Globalization;
using CanchaPro.Application.Common;
using CanchaPro.Application.Images;
using CanchaPro.Application.Seasons;
using CanchaPro.Domain;
using CanchaPro.Domain.Security;

namespace CanchaPro.Application.Players;

public sealed record PlayerDto(
    Guid Id, string FirstName, string LastName, Guid TeamId, Position Position, int Number,
    string? BirthDate, string Nationality, string? PhotoUrl, PlayerStatus Status, string? Version);

/// <summary>birthDate como texto: "" significa sin fecha.</summary>
public sealed record PlayerRequest(
    string? FirstName, string? LastName, Guid? TeamId, Position? Position, int? Number,
    string? BirthDate, string? Nationality, string? PhotoUrl, PlayerStatus? Status);

public sealed record PlayerQuery(int Page, int PageSize, string? Q, string? Sort, Guid? TeamId, Position? Position, PlayerStatus? Status)
    : PageQuery(Page, PageSize, Q, Sort);

public static class PlayerRules
{
    public const int NameMax = 40, NationalityMax = 40, MinAge = 5, MaxAge = 80, QueryMax = 100;
    public static readonly string[] Sorts = ["name", "-name", "number", "-number"];

    /// <summary>La unicidad del dorsal se comprueba contra la BD.</summary>
    public static ValidationErrors Validate(PlayerRequest r, DateOnly today, out DateOnly? birthDate)
    {
        var e = new ValidationErrors();
        birthDate = null;
        var first = (r.FirstName ?? "").Trim();
        if (first.Length == 0) e.Add("firstName", "El nombre es obligatorio.");
        else if (Text.Length(first) > NameMax) e.Add("firstName", $"Máximo {NameMax} caracteres.");
        var last = (r.LastName ?? "").Trim();
        if (last.Length == 0) e.Add("lastName", "El apellido es obligatorio.");
        else if (Text.Length(last) > NameMax) e.Add("lastName", $"Máximo {NameMax} caracteres.");
        if (Text.Length(r.Nationality?.Trim()) > NationalityMax) e.Add("nationality", $"Máximo {NationalityMax} caracteres.");
        if (!string.IsNullOrEmpty(r.BirthDate))
        {
            if (!DateOnly.TryParseExact(r.BirthDate, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var d))
                e.Add("birthDate", "Fecha no válida.");
            else
            {
                var age = AgeOn(d, today);
                if (age < MinAge) e.Add("birthDate", $"La fecha de nacimiento no es válida (edad mínima {MinAge} años).");
                else if (age > MaxAge) e.Add("birthDate", "Revisa la fecha de nacimiento.");
                else birthDate = d;
            }
        }
        if (r.TeamId is null || r.TeamId == Guid.Empty) e.Add("teamId", "Selecciona un equipo.");
        if (r.Position is null) e.Add("position", "Indica la posición.");
        if (r.Number is not (>= 1 and <= 99)) e.Add("number", "El número debe estar entre 1 y 99.");
        if (r.Status is null) e.Add("status", "Indica el estado.");
        if (r.PhotoUrl is { Length: > 0 } url && !ImageRules.IsDataUrl(url) && !url.StartsWith('/') &&
            !Uri.TryCreate(url, UriKind.Absolute, out _))
            e.Add("photoUrl", "La foto no es válida.");
        return e;
    }

    public static int AgeOn(DateOnly birth, DateOnly today)
    {
        var age = today.Year - birth.Year;
        return (today.Month, today.Day).CompareTo((birth.Month, birth.Day)) < 0 ? age - 1 : age;
    }
}

public interface IPlayerService
{
    Task<PagedResult<PlayerDto>> ListAsync(PlayerQuery query, Actor actor, CancellationToken ct);
    Task<PlayerDto?> GetAsync(Guid id, Actor actor, CancellationToken ct);
    Task<ImageFile?> GetPhotoAsync(Guid id, CancellationToken ct);
    Task<OperationResult<PlayerDto>> CreateAsync(PlayerRequest request, Actor actor, RequestContext ctx, CancellationToken ct);
    Task<OperationResult<PlayerDto>> UpdateAsync(Guid id, PlayerRequest request, string? ifMatch, Actor actor, RequestContext ctx, CancellationToken ct);
    Task<OperationResult<PlayerDto>> DeleteAsync(Guid id, Actor actor, RequestContext ctx, CancellationToken ct);
}
