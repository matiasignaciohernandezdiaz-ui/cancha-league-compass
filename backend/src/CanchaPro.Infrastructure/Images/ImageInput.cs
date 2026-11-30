using CanchaPro.Application.Images;

namespace CanchaPro.Infrastructure.Images;

internal enum ImageAction { Remove, Keep, Replace, External, Invalid }

/// <summary>
/// Interpreta el campo crestUrl/photoUrl de la petición:
/// vacío ⇒ quitar; data URL ⇒ imagen nueva; la URL propia que la API devolvió ⇒ conservar;
/// http(s) externa ⇒ guardar como URL (solo escudos).
/// </summary>
internal readonly record struct ImageInput(ImageAction Action, ProcessedImage? Image = null, string? Url = null, string? Error = null)
{
    public static ImageInput Parse(string? value, string ownPath, IImageProcessor processor, bool allowExternal)
    {
        if (string.IsNullOrWhiteSpace(value)) return new(ImageAction.Remove);
        if (ImageRules.IsDataUrl(value))
        {
            var result = processor.Process(value);
            return result.Image is null ? new(ImageAction.Invalid, Error: result.Error) : new(ImageAction.Replace, result.Image);
        }
        if (IsOwn(value, ownPath)) return new(ImageAction.Keep);
        return allowExternal && !value.StartsWith('/')
            ? new(ImageAction.External, Url: value)
            : new(ImageAction.Invalid, Error: "La URL de la imagen no es válida.");
    }

    /// <summary>"/api/v1/teams/{id}/crest" con o sin "?v=…", relativa o absoluta.</summary>
    private static bool IsOwn(string value, string ownPath)
    {
        var path = value;
        if (Uri.TryCreate(value, UriKind.Absolute, out var abs) && abs.Scheme is "http" or "https") path = abs.PathAndQuery;
        var q = path.IndexOf('?', StringComparison.Ordinal);
        var basePath = q < 0 ? path : path[..q];
        var query = q < 0 ? "" : path[(q + 1)..];
        return string.Equals(basePath, ownPath, StringComparison.OrdinalIgnoreCase) &&
               (query.Length == 0 || (query.StartsWith("v=", StringComparison.Ordinal) && query[2..].All(char.IsAsciiHexDigit)));
    }

    public static string VersionedUrl(string ownPath, string hash) => $"{ownPath}?v={hash}";
}
