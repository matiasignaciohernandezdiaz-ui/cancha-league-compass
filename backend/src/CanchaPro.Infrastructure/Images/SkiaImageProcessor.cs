using System.Security.Cryptography;
using CanchaPro.Application.Images;
using SkiaSharp;

namespace CanchaPro.Infrastructure.Images;

/// <summary>
/// Validación y normalización de imágenes con SkiaSharp. Defensas: lista blanca de tipos (sin SVG),
/// firma de archivo coherente con el tipo declarado, límite de bytes antes de decodificar, límite de
/// dimensiones leído de la cabecera antes de decodificar (bombas de descompresión) y re-codificación
/// completa a WebP (elimina metadatos y cualquier contenido extra anexado al archivo).
/// </summary>
internal sealed class SkiaImageProcessor : IImageProcessor
{
    private const string Invalid = "La imagen no es válida. Usa PNG, JPEG o WebP.";
    private static readonly Dictionary<string, SKEncodedImageFormat> Allowed = new(StringComparer.OrdinalIgnoreCase)
    {
        ["image/png"] = SKEncodedImageFormat.Png,
        ["image/jpeg"] = SKEncodedImageFormat.Jpeg,
        ["image/webp"] = SKEncodedImageFormat.Webp,
    };

    public ImageResult Process(string dataUrl)
    {
        // data:<mime>;base64,<datos>
        var comma = dataUrl.IndexOf(',', StringComparison.Ordinal);
        if (comma < 0 || comma > 64) return Fail(Invalid);
        var header = dataUrl[5..comma];
        if (!header.EndsWith(";base64", StringComparison.OrdinalIgnoreCase)) return Fail(Invalid);
        if (!Allowed.TryGetValue(header[..^7], out var declared)) return Fail(Invalid);

        var encoded = dataUrl.AsSpan(comma + 1);
        if (encoded.Length > (ImageRules.MaxInputBytes + 2) / 3 * 4 + 4) return Fail("La imagen supera el tamaño máximo (180 KB).");
        var bytes = new byte[encoded.Length * 3 / 4 + 3];
        if (!Convert.TryFromBase64Chars(encoded, bytes, out var length)) return Fail(Invalid);
        if (length > ImageRules.MaxInputBytes) return Fail("La imagen supera el tamaño máximo (180 KB).");
        var data = bytes.AsSpan(0, length);
        if (!SignatureMatches(data, declared)) return Fail(Invalid);

        using var skData = SKData.CreateCopy(data);
        using var codec = SKCodec.Create(skData);
        if (codec is null || codec.EncodedFormat != declared) return Fail(Invalid);
        var info = codec.Info;
        if (info.Width < ImageRules.MinSide || info.Height < ImageRules.MinSide)
            return Fail($"La imagen es demasiado pequeña (mínimo {ImageRules.MinSide}×{ImageRules.MinSide}).");
        if (info.Width > ImageRules.MaxInputSide || info.Height > ImageRules.MaxInputSide ||
            (long)info.Width * info.Height > ImageRules.MaxInputPixels)
            return Fail($"La imagen es demasiado grande (máximo {ImageRules.MaxInputSide}×{ImageRules.MaxInputSide}).");

        using var decoded = SKBitmap.Decode(codec, new SKImageInfo(info.Width, info.Height, SKColorType.Rgba8888, SKAlphaType.Premul));
        if (decoded is null) return Fail(Invalid);

        var scale = Math.Min(1d, (double)ImageRules.OutputSide / Math.Max(info.Width, info.Height));
        var width = Math.Max(1, (int)Math.Round(info.Width * scale));
        var height = Math.Max(1, (int)Math.Round(info.Height * scale));
        using var resized = scale < 1
            ? decoded.Resize(new SKImageInfo(width, height, SKColorType.Rgba8888, SKAlphaType.Premul), new SKSamplingOptions(SKCubicResampler.Mitchell))
            : decoded.Copy();
        if (resized is null) return Fail(Invalid);

        using var image = SKImage.FromBitmap(resized);
        using var webp = image.Encode(SKEncodedImageFormat.Webp, 85);
        if (webp is null) return Fail(Invalid);
        var content = webp.ToArray();
        var hash = Convert.ToHexStringLower(SHA256.HashData(content))[..16];
        return new ImageResult(new ProcessedImage(content, "image/webp", width, height, hash), null);
    }

    private static bool SignatureMatches(ReadOnlySpan<byte> d, SKEncodedImageFormat format) => format switch
    {
        SKEncodedImageFormat.Png => d.StartsWith((ReadOnlySpan<byte>)[0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A]),
        SKEncodedImageFormat.Jpeg => d.StartsWith((ReadOnlySpan<byte>)[0xFF, 0xD8, 0xFF]),
        SKEncodedImageFormat.Webp => d.Length >= 12 && d[..4].SequenceEqual("RIFF"u8) && d[8..12].SequenceEqual("WEBP"u8),
        _ => false,
    };

    private static ImageResult Fail(string message) => new(null, message);
}
