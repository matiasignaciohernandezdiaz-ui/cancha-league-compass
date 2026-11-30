using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using CanchaPro.Application.Common;
using CanchaPro.Application.Seasons;
using CanchaPro.Domain;
using CanchaPro.Domain.Security;

namespace CanchaPro.Application.Teams;

// "short" y "createdAt" los calcula el servidor.

public sealed record TeamDto(
    Guid Id, string Name,
#pragma warning disable CA1720 // "short" es el nombre del campo en el contrato de la API.
    string Short,
#pragma warning restore CA1720
    string Coach, string Description, string Color, string? CrestUrl, TeamStatus Status, DateOnly CreatedAt, string? Version);

public sealed record TeamRequest(string? Name, string? Coach, string? Description, string? Color, string? CrestUrl, TeamStatus? Status);

/// <summary>Filtros de GET /teams (q en nombre o DT, status).</summary>
public sealed record TeamQuery(string? Q, TeamStatus? Status);

public static partial class TeamRules
{
    public const int NameMin = 3, NameMax = 40, CoachMax = 60, DescriptionMax = 300, ColorMax = 40, CrestUrlMax = 500, QueryMax = 100;

    public static ValidationErrors Validate(TeamRequest r)
    {
        var e = new ValidationErrors();
        var name = (r.Name ?? "").Trim();
        if (name.Length == 0) e.Add("name", "El nombre es obligatorio.");
        else if (Text.Length(name) < NameMin) e.Add("name", $"Mínimo {NameMin} caracteres.");
        else if (Text.Length(name) > NameMax) e.Add("name", $"Máximo {NameMax} caracteres.");
        if (Text.Length(r.Coach?.Trim()) > CoachMax) e.Add("coach", $"Máximo {CoachMax} caracteres.");
        if (Text.Length(r.Description?.Trim()) > DescriptionMax) e.Add("description", $"Máximo {DescriptionMax} caracteres.");
        var color = (r.Color ?? "").Trim();
        if (color.Length == 0) e.Add("color", "Elige un color.");
        else if (color.Length > ColorMax || !ColorPattern().IsMatch(color)) e.Add("color", "Color no válido.");
        // data: (imagen nueva) y la URL propia de la API (sin cambios) las resuelve el servicio.
        if (r.CrestUrl is { Length: > 0 } url && !Images.ImageRules.IsDataUrl(url) && !url.StartsWith('/') && !IsSafeHttpUrl(url))
            e.Add("crestUrl", "La URL del escudo no es válida.");
        if (r.Status is null) e.Add("status", "Indica el estado.");
        return e;
    }

    /// <summary>Solo http(s) absoluta, sin credenciales; nunca javascript:, data: u otros esquemas (A03/A10).</summary>
    public static bool IsSafeHttpUrl(string value) =>
        value.Length <= CrestUrlMax &&
        Uri.TryCreate(value, UriKind.Absolute, out var u) &&
        (u.Scheme == Uri.UriSchemeHttps || u.Scheme == Uri.UriSchemeHttp) &&
        string.IsNullOrEmpty(u.UserInfo);

    /// <summary>Hex (#RGB/#RRGGBB) u oklch(...).</summary>
    [GeneratedRegex(@"^(#[0-9A-Fa-f]{3}|#[0-9A-Fa-f]{6}|oklch\(\s*[0-9.]+%?\s+[0-9.]+\s+[0-9.]+\s*\))$")]
    private static partial Regex ColorPattern();

    /// <summary>Código de 3 letras a partir de las iniciales, sin artículos ni "FC"/"Club".</summary>
    public static string ShortCode(string name)
    {
        var words = name.Trim().Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries)
            .Where(w => !StopWords.Contains(w.ToLowerInvariant())).ToList();
        var basis = words.Count > 1 ? string.Concat(words.Select(w => w[0])) : (words.Count == 1 ? words[0] : name);
        var upper = basis.ToUpper(CultureInfo.InvariantCulture).Normalize(NormalizationForm.FormD);
        var sb = new StringBuilder();
        foreach (var c in upper)
            if (c is >= 'A' and <= 'Z' or >= '0' and <= '9') sb.Append(c);
        var code = sb.ToString();
        return (code.Length > 3 ? code[..3] : code).PadRight(3, 'X');
    }

    private static readonly HashSet<string> StopWords = ["fc", "cd", "club", "de", "del", "la", "el"];
}

public interface ITeamService
{
    Task<IReadOnlyList<TeamDto>> ListAsync(TeamQuery query, CancellationToken ct);
    Task<TeamDto?> GetAsync(Guid id, CancellationToken ct);
    Task<Images.ImageFile?> GetCrestAsync(Guid id, CancellationToken ct);
    Task<OperationResult<TeamDto>> CreateAsync(TeamRequest request, Actor actor, RequestContext ctx, CancellationToken ct);
    Task<OperationResult<TeamDto>> UpdateAsync(Guid id, TeamRequest request, string? ifMatch, Actor actor, RequestContext ctx, CancellationToken ct);
    Task<OperationResult<TeamDto>> DeleteAsync(Guid id, Actor actor, RequestContext ctx, CancellationToken ct);
}
