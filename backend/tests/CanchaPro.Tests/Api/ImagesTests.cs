using System.Net;
using System.Text;
using CanchaPro.Application.Images;
using CanchaPro.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using SkiaSharp;

namespace CanchaPro.Tests.Api;

/// <summary>Imágenes: contenido real, tipos permitidos, dimensiones, tamaño y normalización a WebP.</summary>
public sealed class ImagesTests : ApiTestBase
{
    internal static string DataUrl(int w, int h, SKEncodedImageFormat format = SKEncodedImageFormat.Png, string? mime = null, byte[]? append = null)
    {
        using var bmp = new SKBitmap(w, h);
        using (var canvas = new SKCanvas(bmp)) canvas.Clear(SKColors.OrangeRed);
        using var img = SKImage.FromBitmap(bmp);
        using var data = img.Encode(format, 90);
        var bytes = data.ToArray();
        if (append is not null) bytes = [.. bytes, .. append];
        mime ??= format switch { SKEncodedImageFormat.Jpeg => "image/jpeg", SKEncodedImageFormat.Webp => "image/webp", _ => "image/png" };
        return $"data:{mime};base64,{Convert.ToBase64String(bytes)}";
    }

    private IImageProcessor Processor => Api.Services.GetRequiredService<IImageProcessor>();

    [Theory]
    [InlineData(SKEncodedImageFormat.Png)]
    [InlineData(SKEncodedImageFormat.Jpeg)]
    [InlineData(SKEncodedImageFormat.Webp)]
    public void AceptaYNormalizaAWebP(SKEncodedImageFormat format)
    {
        var r = Processor.Process(DataUrl(1000, 500, format));
        Assert.NotNull(r.Image);
        Assert.Equal("image/webp", r.Image.ContentType);
        Assert.Equal((512, 256), (r.Image.Width, r.Image.Height)); // lado mayor 512, proporción conservada
        Assert.True(r.Image.Content.AsSpan(0, 4).SequenceEqual("RIFF"u8) && r.Image.Content.AsSpan(8, 4).SequenceEqual("WEBP"u8));
    }

    [Fact]
    public void ReCodificarEliminaContenidoAnexado()
    {
        var payload = Encoding.ASCII.GetBytes("<script>alert(1)</script>");
        var r = Processor.Process(DataUrl(64, 64, append: payload));
        Assert.NotNull(r.Image);
        Assert.Equal(-1, r.Image.Content.AsSpan().IndexOf(payload));
    }

    [Theory]
    [InlineData("data:image/svg+xml;base64,PHN2ZyB4bWxucz0iaHR0cDovL3d3dy53My5vcmcvMjAwMC9zdmciLz4=")]
    [InlineData("data:image/gif;base64,R0lGODlhAQABAAAAACw=")]
    [InlineData("data:text/html;base64,PGgxPmhvbGE8L2gxPg==")]
    [InlineData("data:image/png,sin-base64")]
    [InlineData("data:image/png;base64,@@@no-es-base64@@@")]
    [InlineData("data:image/png;base64,PHN2ZyB4bWxucz0iaHR0cDovL3d3dy53My5vcmcvMjAwMC9zdmciLz4=")] // SVG disfrazado de PNG
    public void RechazaTiposNoPermitidosOFalsos(string dataUrl) => Assert.Null(Processor.Process(dataUrl).Image);

    [Fact]
    public void RechazaTipoDeclaradoDistintoDelReal() =>
        Assert.Null(Processor.Process(DataUrl(64, 64, SKEncodedImageFormat.Png, mime: "image/jpeg")).Image);

    [Fact]
    public void RechazaDimensionesFueraDeRango()
    {
        Assert.Contains("pequeña", Processor.Process(DataUrl(8, 8)).Error, StringComparison.Ordinal);
        Assert.Contains("grande", Processor.Process(DataUrl(5000, 20)).Error, StringComparison.Ordinal);
    }

    [Fact]
    public void RechazaArchivosPesados()
    {
        var big = "data:image/png;base64," + Convert.ToBase64String(new byte[ImageRules.MaxInputBytes + 10]);
        Assert.Contains("tamaño", Processor.Process(big).Error, StringComparison.Ordinal);
    }

    [Fact]
    public async Task EscudoSeSubeSeSirveYSeConservaAlReenviarLaUrl()
    {
        var org = await TokenAsync(Role.Organizador);
        using var post = await SendAsync(HttpMethod.Post, "/api/v1/teams", org,
            new { name = "Con Escudo", coach = "", description = "", color = "#fff", status = "activo", crestUrl = DataUrl(300, 300) });
        Assert.Equal(HttpStatusCode.Created, post.StatusCode);
        var json = await Json(post);
        var id = json.GetProperty("id").GetGuid();
        var crestUrl = json.GetProperty("crestUrl").GetString()!;
        Assert.StartsWith($"/api/v1/teams/{id}/crest?v=", crestUrl, StringComparison.Ordinal);

        using (var img = await SendAsync(HttpMethod.Get, crestUrl))
        {
            Assert.Equal(HttpStatusCode.OK, img.StatusCode);
            Assert.Equal("image/webp", img.Content.Headers.ContentType!.MediaType);
            Assert.Equal("nosniff", img.Headers.GetValues("X-Content-Type-Options").Single());
        }

        // El cliente reenvía la URL recibida al editar otro campo: la imagen se conserva.
        using (var put = await SendAsync(HttpMethod.Put, $"/api/v1/teams/{id}", org,
                   new { name = "Con Escudo", coach = "DT", description = "", color = "#fff", status = "activo", crestUrl }))
            Assert.Equal(crestUrl, (await Json(put)).GetProperty("crestUrl").GetString());
        Assert.Equal(1, await Api.WithDbAsync(db => db.TeamCrests.CountAsync()));

        // Sin crestUrl ⇒ se elimina.
        using (var put = await SendAsync(HttpMethod.Put, $"/api/v1/teams/{id}", org,
                   new { name = "Con Escudo", coach = "DT", description = "", color = "#fff", status = "activo" }))
            Assert.False((await Json(put)).TryGetProperty("crestUrl", out _));
        Assert.Equal(0, await Api.WithDbAsync(db => db.TeamCrests.CountAsync()));
        using var gone = await SendAsync(HttpMethod.Get, $"/api/v1/teams/{id}/crest");
        Assert.Equal(HttpStatusCode.NotFound, gone.StatusCode);
    }

    [Fact]
    public async Task NoSePuedeApuntarAlEscudoDeOtroEquipo()
    {
        var org = await TokenAsync(Role.Organizador);
        using var a = await SendAsync(HttpMethod.Post, "/api/v1/teams", org,
            new { name = "Equipo Uno", coach = "", description = "", color = "#fff", status = "activo", crestUrl = DataUrl(64, 64) });
        var stolen = (await Json(a)).GetProperty("crestUrl").GetString();
        using var b = await SendAsync(HttpMethod.Post, "/api/v1/teams", org,
            new { name = "Equipo Dos", coach = "", description = "", color = "#fff", status = "activo", crestUrl = stolen });
        Assert.Equal(HttpStatusCode.BadRequest, b.StatusCode);
    }
}
