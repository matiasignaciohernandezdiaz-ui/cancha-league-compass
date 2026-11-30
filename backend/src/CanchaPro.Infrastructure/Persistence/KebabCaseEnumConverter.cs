using System.Text;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;

namespace CanchaPro.Infrastructure.Persistence;

/// <summary>
/// Guarda los enum como texto kebab-case en minúsculas ("EnCurso" → "en-curso"), los mismos valores
/// que usa el JSON de la API. Así la base de datos es legible y estable ante reordenamientos.
/// </summary>
public sealed class KebabCaseEnumConverter<TEnum>() : ValueConverter<TEnum, string>(
    v => KebabCase.From(v.ToString()),
    v => Parse(v))
    where TEnum : struct, Enum
{
    private static readonly Dictionary<string, TEnum> Lookup =
        Enum.GetValues<TEnum>().ToDictionary(e => KebabCase.From(e.ToString()), e => e, StringComparer.Ordinal);

    private static TEnum Parse(string value) =>
        Lookup.TryGetValue(value, out var e)
            ? e
            : throw new InvalidOperationException($"Valor '{value}' no válido para {typeof(TEnum).Name}.");
}

/// <summary>Convierte un nombre PascalCase a kebab-case en minúsculas ("EnCurso" → "en-curso").</summary>
public static class KebabCase
{
    public static string From(string name)
    {
        var sb = new StringBuilder(name.Length + 4);
        for (var i = 0; i < name.Length; i++)
        {
            var c = name[i];
            if (char.IsUpper(c) && i > 0) sb.Append('-');
            sb.Append(char.ToLowerInvariant(c));
        }
        return sb.ToString();
    }
}
