namespace CanchaPro.Application.Images;

/// <summary>Imagen ya validada y normalizada, lista para guardar.</summary>
public sealed record ProcessedImage(byte[] Content, string ContentType, int Width, int Height, string Hash);

/// <summary>Imagen guardada, para servirla por la API.</summary>
public sealed record ImageFile(byte[] Content, string ContentType, string Hash);

/// <summary>Resultado: imagen o mensaje de error para el campo (sin detalles internos).</summary>
public sealed record ImageResult(ProcessedImage? Image, string? Error);

/// <summary>
/// Recibe una data URL (PNG, JPEG o WebP), comprueba el contenido real (firma y decodificación),
/// dimensiones y tamaño, y la re-codifica a WebP sin metadatos (EXIF/GPS) con un tamaño máximo.
/// </summary>
public interface IImageProcessor
{
    ImageResult Process(string dataUrl);
}

public static class ImageRules
{
    /// <summary>Bytes de la imagen original (el cuerpo de la petición admite 256 KB en total).</summary>
    public const int MaxInputBytes = 180 * 1024;
    public const int MinSide = 16;
    public const int MaxInputSide = 4096;
    public const long MaxInputPixels = 16_000_000;
    /// <summary>Lado mayor tras normalizar.</summary>
    public const int OutputSide = 512;

    public static bool IsDataUrl(string? value) => value?.StartsWith("data:", StringComparison.OrdinalIgnoreCase) == true;
}
