using System.Net;
using System.Text;
using System.Text.Json;
using CanchaPro.Domain;
using Microsoft.EntityFrameworkCore;
using SkiaSharp;

namespace CanchaPro.Tests.Api;

/// <summary>Fotos de usuario: las sube la propia persona, se normalizan, solo se ven con sesión y el administrador solo puede quitarlas.</summary>
public sealed class UserPhotosTests : ApiTestBase
{
    private static readonly string[] RefereeRole = ["arbitro"];

    private async Task<(HttpStatusCode Status, JsonElement Body)> CallAsync(HttpMethod method, string url, string? token, object? body = null)
    {
        using var r = await SendAsync(method, url, token, body);
        var text = await r.Content.ReadAsStringAsync();
        return (r.StatusCode, text.Length == 0 ? default : JsonDocument.Parse(text).RootElement.Clone());
    }

    private async Task<JsonElement> MeAsync(string token) => (await CallAsync(HttpMethod.Get, "/api/v1/auth/me", token)).Body;

    private Task<(HttpStatusCode Status, JsonElement Body)> ProfileAsync(string token, string? photoUrl) =>
        CallAsync(HttpMethod.Put, "/api/v1/me/profile", token, new { name = "Persona", photoUrl, preferences = new { } });

    [Fact]
    public async Task PerfilSubeFotoNormalizadaSinMetadatosYSoloSeVeConSesion()
    {
        var token = await TokenAsync(Role.Organizador);
        var id = (await MeAsync(token)).GetProperty("id").GetGuid();
        var secret = Encoding.ASCII.GetBytes("GPS-SECRETO-ANEXADO");
        var (status, profile) = await ProfileAsync(token, ImagesTests.DataUrl(1200, 800, SKEncodedImageFormat.Jpeg, append: secret));
        Assert.Equal(HttpStatusCode.OK, status);
        var url = profile.GetProperty("photoUrl").GetString()!;
        Assert.StartsWith($"/api/v1/users/{id}/photo?v=", url, StringComparison.Ordinal);
        Assert.Equal(url, (await MeAsync(token)).GetProperty("photoUrl").GetString());

        using (var res = await SendAsync(HttpMethod.Get, url, token))
        {
            Assert.Equal(HttpStatusCode.OK, res.StatusCode);
            Assert.Equal("image/webp", res.Content.Headers.ContentType?.MediaType);
            Assert.Contains("private", res.Headers.CacheControl?.ToString() ?? "", StringComparison.Ordinal);
            var bytes = await res.Content.ReadAsByteArrayAsync();
            Assert.DoesNotContain("GPS-SECRETO", Encoding.ASCII.GetString(bytes), StringComparison.Ordinal);
            using var bmp = SKBitmap.Decode(bytes);
            Assert.Equal((512, 341), (bmp.Width, bmp.Height));
        }
        // Dato personal: cualquier usuario con sesión la ve; sin sesión, no.
        using (var other = await SendAsync(HttpMethod.Get, url, await TokenAsync(Role.Delegado, Guid.NewGuid()))) Assert.Equal(HttpStatusCode.OK, other.StatusCode);
        using (var anon = await SendAsync(HttpMethod.Get, url)) Assert.Equal(HttpStatusCode.Unauthorized, anon.StatusCode);
        // En la lista de usuarios solo va la URL, nunca el contenido.
        var list = (await CallAsync(HttpMethod.Get, "/api/v1/users", await TokenAsync(Role.Admin))).Body.ToString();
        Assert.Contains(url, list, StringComparison.Ordinal);
        Assert.DoesNotContain("content", list, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task ReenviarLaUrlConservaYOmitirlaQuita()
    {
        var token = await TokenAsync(Role.Arbitro);
        var id = (await MeAsync(token)).GetProperty("id").GetGuid();
        var url = (await ProfileAsync(token, ImagesTests.DataUrl(64, 64))).Body.GetProperty("photoUrl").GetString()!;
        Assert.Equal(url, (await ProfileAsync(token, url)).Body.GetProperty("photoUrl").GetString());
        Assert.Equal(url, (await ProfileAsync(token, "https://localhost" + url)).Body.GetProperty("photoUrl").GetString());

        var (status, removed) = await ProfileAsync(token, null);
        Assert.Equal(HttpStatusCode.OK, status);
        Assert.False(removed.TryGetProperty("photoUrl", out _));
        Assert.Equal(HttpStatusCode.NotFound, (await CallAsync(HttpMethod.Get, $"/api/v1/users/{id}/photo", token)).Status);
        var actions = await Api.WithDbAsync(db => db.AuditLogs.AsNoTracking().Where(a => a.Action.StartsWith("user.photo")).Select(a => a.Action).ToListAsync());
        Assert.Equal(["user.photo", "user.photo.remove"], actions.Order(StringComparer.Ordinal));
    }

    [Fact]
    public async Task FotosInvalidasOAjenasSeRechazan()
    {
        var token = await TokenAsync(Role.Delegado, Guid.NewGuid());
        var other = (await MeAsync(await TokenAsync(Role.Arbitro))).GetProperty("id").GetGuid();
        foreach (var photo in new[]
        {
            "https://example.com/foto.png",
            $"/api/v1/users/{other}/photo",
            "data:image/svg+xml;base64,PHN2Zy8+",
            "data:image/png;base64," + Convert.ToBase64String(new byte[200 * 1024]),
            ImagesTests.DataUrl(64, 64, SKEncodedImageFormat.Png, mime: "image/jpeg"),
        })
        {
            var (status, problem) = await ProfileAsync(token, photo);
            Assert.Equal(HttpStatusCode.BadRequest, status);
            Assert.True(problem.GetProperty("errors").TryGetProperty("photoUrl", out _));
        }
        Assert.Equal(0, await Api.WithDbAsync(db => db.UserPhotos.CountAsync()));
    }

    [Fact]
    public async Task ElAdministradorSoloConservaOQuitaLaFotoDeOtraPersona()
    {
        var admin = await TokenAsync(Role.Admin);
        var person = await TokenAsync(Role.Arbitro);
        var me = await MeAsync(person);
        var id = me.GetProperty("id").GetGuid();
        var email = me.GetProperty("email").GetString()!;
        var url = (await ProfileAsync(person, ImagesTests.DataUrl(64, 64))).Body.GetProperty("photoUrl").GetString()!;
        object Body(string? photoUrl) => new { name = "Persona", email, active = true, roles = RefereeRole, photoUrl };

        Assert.Equal(HttpStatusCode.BadRequest, (await CallAsync(HttpMethod.Post, "/api/v1/users", admin,
            new { name = "Nueva", email = "nueva@liga.test", active = true, roles = RefereeRole, photoUrl = ImagesTests.DataUrl(64, 64) })).Status);
        var (replace, problem) = await CallAsync(HttpMethod.Put, $"/api/v1/users/{id}", admin, Body(ImagesTests.DataUrl(80, 80)));
        Assert.Equal(HttpStatusCode.BadRequest, replace);
        Assert.Contains("propia persona", problem.GetProperty("errors").GetProperty("photoUrl")[0].GetString()!, StringComparison.Ordinal);

        Assert.Equal(url, (await CallAsync(HttpMethod.Put, $"/api/v1/users/{id}", admin, Body(url))).Body.GetProperty("photoUrl").GetString());
        var (status, removed) = await CallAsync(HttpMethod.Put, $"/api/v1/users/{id}", admin, Body(""));
        Assert.Equal(HttpStatusCode.OK, status);
        Assert.False(removed.TryGetProperty("photoUrl", out _));
        Assert.Equal(0, await Api.WithDbAsync(db => db.UserPhotos.CountAsync()));
        var adminId = (await MeAsync(admin)).GetProperty("id").GetGuid();
        Assert.True(await Api.WithDbAsync(db => db.AuditLogs.AnyAsync(a => a.Action == "user.photo.remove" && a.UserId == adminId && a.Details == id.ToString())));
    }
}
