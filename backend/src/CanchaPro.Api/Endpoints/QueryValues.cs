using System.Text.Json;
using Microsoft.AspNetCore.Http.Json;
using Microsoft.Extensions.Options;

namespace CanchaPro.Api.Endpoints;

/// <summary>
/// Enums en query string con el mismo formato que el JSON ("en-curso", "POR").
/// Valores desconocidos ⇒ error (400), nunca se ignoran en silencio.
/// </summary>
internal static class QueryValues
{
    public static bool TryEnum<T>(HttpContext http, string? raw, out T? value) where T : struct, Enum
    {
        value = null;
        if (string.IsNullOrEmpty(raw)) return true;
        if (raw.Length > 30 || raw.Contains('"', StringComparison.Ordinal) || raw.Contains('\\', StringComparison.Ordinal)) return false;
        var options = http.RequestServices.GetRequiredService<IOptions<JsonOptions>>().Value.SerializerOptions;
        try
        {
            value = JsonSerializer.Deserialize<T>($"\"{raw}\"", options);
            return true;
        }
        catch (JsonException)
        {
            return false;
        }
    }

    public static IResult Invalid(string field, string message) =>
        TypedResults.ValidationProblem(new Dictionary<string, string[]> { [field] = [message] }, title: "Datos inválidos");
}
