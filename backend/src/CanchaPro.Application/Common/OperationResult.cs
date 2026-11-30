using System.Globalization;
using System.Text;

namespace CanchaPro.Application.Common;

/// <summary>Conflict = 409 (integridad, versión, duplicado); Rule = 422 (regla de negocio no cumplida).</summary>
public enum OperationStatus { Ok, Created, NoContent, Invalid, Unauthorized, Forbidden, NotFound, Conflict, Rule }

/// <summary>
/// Resultado de un caso de uso, independiente de HTTP. La capa Api lo traduce a códigos y ProblemDetails.
/// </summary>
[System.Diagnostics.CodeAnalysis.SuppressMessage("Design", "CA1000", Justification = "Fábricas del tipo resultado; T siempre se infiere del retorno del servicio.")]
public sealed record OperationResult<T>(
    OperationStatus Status,
    T? Value = default,
    IReadOnlyDictionary<string, string[]>? Errors = null,
    string? Message = null)
{
    public static OperationResult<T> Ok(T value) => new(OperationStatus.Ok, value);
    public static OperationResult<T> Created(T value) => new(OperationStatus.Created, value);
    public static OperationResult<T> NoContent() => new(OperationStatus.NoContent);
    public static OperationResult<T> NotFound() => new(OperationStatus.NotFound);
    public static OperationResult<T> Conflict(string message) => new(OperationStatus.Conflict, Message: message);
    public static OperationResult<T> Rule(string message) => new(OperationStatus.Rule, Message: message);
    public static OperationResult<T> Invalid(IReadOnlyDictionary<string, string[]> errors) => new(OperationStatus.Invalid, Errors: errors);

    /// <summary>Sin sesión ⇒ 401; con sesión pero sin permiso ⇒ 403.</summary>
    public static OperationResult<T> Denied(bool authenticated, string? message = null) =>
        new(authenticated ? OperationStatus.Forbidden : OperationStatus.Unauthorized, Message: message);
}

/// <summary>Acumula errores de validación por campo (nombres en camelCase).</summary>
public sealed class ValidationErrors
{
    private readonly Dictionary<string, string[]> _errors = new(StringComparer.Ordinal);
    public bool Any => _errors.Count > 0;
    public IReadOnlyDictionary<string, string[]> Items => _errors;

    public ValidationErrors Add(string field, string message)
    {
        _errors.TryAdd(field, [message]);
        return this;
    }
}

public static class Text
{
    /// <summary>
    /// Sin espacios extremos, minúsculas y sin tildes.
    /// Se usa para la unicidad de nombres ("Halcón" = "halcon").
    /// </summary>
    public static string Normalize(string? value)
    {
        var decomposed = (value ?? "").Trim().ToLower(CultureInfo.GetCultureInfo("es-CL")).Normalize(NormalizationForm.FormD);
        var sb = new StringBuilder(decomposed.Length);
        foreach (var c in decomposed)
            if (CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark) sb.Append(c);
        return sb.ToString().Normalize(NormalizationForm.FormC);
    }

    /// <summary>Orden alfabético en español sin distinguir mayúsculas; se aplica en memoria para no depender de la colación de cada motor.</summary>
    public static readonly StringComparer Spanish = StringComparer.Create(CultureInfo.GetCultureInfo("es"), ignoreCase: true);

    /// <summary>Longitud en caracteres visibles (no unidades UTF-16).</summary>
    public static int Length(string? value) => (value ?? "").EnumerateRunes().Count();

    /// <summary>Version (rowversion) en Base64 para el campo "version" y el ETag.</summary>
    public static string? Version(byte[]? version) => version is { Length: > 0 } ? Convert.ToBase64String(version) : null;
}
