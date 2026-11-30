using System.Net;
using CanchaPro.Domain;
using Microsoft.EntityFrameworkCore;

namespace CanchaPro.Tests.Api;

/// <summary>NameKey a través de la API (SQLite): interno, calculado al guardar, ámbito correcto y no manipulable.</summary>
public sealed class NameKeyTests : ApiTestBase
{
    private static object Team(string name) => new { name, coach = "", description = "", color = "#fff", status = "activo" };

    [Fact]
    public async Task NoSePuedeEnviarNiSeExpone()
    {
        var org = await TokenAsync(Role.Organizador);
        using (var r = await SendAsync(HttpMethod.Post, "/api/v1/teams", org,
                   """{"name":"Halcón","nameKey":"otra","coach":"","description":"","color":"#fff","status":"activo"}"""))
            Assert.Equal(HttpStatusCode.BadRequest, r.StatusCode);
        using (var r = await SendAsync(HttpMethod.Post, "/api/v1/seasons", org,
                   """{"name":"T","nameKey":"x","startDate":"2027-01-01","endDate":"2027-02-01","status":"planificada"}"""))
            Assert.Equal(HttpStatusCode.BadRequest, r.StatusCode);
        Assert.False(await Api.WithDbAsync(db => db.Teams.AnyAsync()));

        using var ok = await SendAsync(HttpMethod.Post, "/api/v1/teams", org, Team("Halcón"));
        var body = await ok.Content.ReadAsStringAsync();
        Assert.DoesNotContain("nameKey", body, StringComparison.OrdinalIgnoreCase);
        using var list = await SendAsync(HttpMethod.Get, "/api/v1/teams");
        Assert.DoesNotContain("nameKey", await list.Content.ReadAsStringAsync(), StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task SeCalculaAlCrearYAlRenombrar()
    {
        var org = await TokenAsync(Role.Organizador);
        using var c = await SendAsync(HttpMethod.Post, "/api/v1/teams", org, Team("  Halcón Ñandú "));
        var id = (await Json(c)).GetProperty("id").GetGuid();
        Assert.Equal("halcon nandu", await Api.WithDbAsync(db => db.Teams.Select(t => t.NameKey).SingleAsync()));
        using (await SendAsync(HttpMethod.Put, $"/api/v1/teams/{id}", org, Team("Águilas"))) { }
        Assert.Equal("aguilas", await Api.WithDbAsync(db => db.Teams.Select(t => t.NameKey).SingleAsync()));
        // Una escritura directa de NameKey falsa se corrige al guardar (el interceptor manda).
        await Api.WithDbAsync(async db =>
        {
            var t = await db.Teams.SingleAsync();
            t.NameKey = "manipulada";
            return await db.SaveChangesAsync();
        });
        Assert.Equal("aguilas", await Api.WithDbAsync(db => db.Teams.Select(t => t.NameKey).SingleAsync()));
    }

    [Theory]
    [InlineData("Peña", "Pena", false)]        // ñ ≡ n
    [InlineData("Halcón", "HALCON", false)]
    [InlineData("Copa  A", "Copa A", true)]     // espacios internos distintos
    [InlineData("Straße", "Strasse", true)]     // ß ≠ ss (la BD CI_AS los igualaba)
    [InlineData("Ｈalcon", "Halcon", true)]     // ancho completo ≠ normal
    public async Task MismaReglaEnLosTresModulos(string first, string second, bool allowed)
    {
        var org = await TokenAsync(Role.Organizador);
        using (var a = await SendAsync(HttpMethod.Post, "/api/v1/teams", org, Team(first))) Assert.Equal(HttpStatusCode.Created, a.StatusCode);
        using (var b = await SendAsync(HttpMethod.Post, "/api/v1/teams", org, Team(second)))
            Assert.Equal(allowed ? HttpStatusCode.Created : HttpStatusCode.BadRequest, b.StatusCode);

        object Season(string n) => new { name = n, startDate = "2027-01-01", endDate = "2027-12-31", status = "planificada" };
        using var s1 = await SendAsync(HttpMethod.Post, "/api/v1/seasons", org, Season(first));
        var seasonId = (await Json(s1)).GetProperty("id").GetGuid();
        using (var s2 = await SendAsync(HttpMethod.Post, "/api/v1/seasons", org, Season(second)))
            Assert.Equal(allowed ? HttpStatusCode.Created : HttpStatusCode.BadRequest, s2.StatusCode);

        object Tour(string n, Guid s) => new { name = n, description = "", seasonId = s, format = "liga", startDate = "2027-02-01", endDate = "2027-03-01" };
        using (var t1 = await SendAsync(HttpMethod.Post, "/api/v1/tournaments", org, Tour(first, seasonId))) Assert.Equal(HttpStatusCode.Created, t1.StatusCode);
        using (var t2 = await SendAsync(HttpMethod.Post, "/api/v1/tournaments", org, Tour(second, seasonId)))
            Assert.Equal(allowed ? HttpStatusCode.Created : HttpStatusCode.BadRequest, t2.StatusCode);
    }

    [Fact]
    public async Task TorneoUnicoPorTemporadaYEditarConservaSuNombre()
    {
        var org = await TokenAsync(Role.Organizador);
        async Task<Guid> SeasonAsync(string n)
        {
            using var r = await SendAsync(HttpMethod.Post, "/api/v1/seasons", org, new { name = n, startDate = "2027-01-01", endDate = "2027-12-31", status = "planificada" });
            return (await Json(r)).GetProperty("id").GetGuid();
        }
        var a = await SeasonAsync("A");
        var b = await SeasonAsync("B");
        object Tour(Guid s, string n = "Copa Peña") => new { name = n, description = "", seasonId = s, format = "liga", startDate = "2027-02-01", endDate = "2027-03-01" };
        using var t = await SendAsync(HttpMethod.Post, "/api/v1/tournaments", org, Tour(a));
        var id = (await Json(t)).GetProperty("id").GetGuid();
        using (var other = await SendAsync(HttpMethod.Post, "/api/v1/tournaments", org, Tour(b, "copa pena"))) Assert.Equal(HttpStatusCode.Created, other.StatusCode);
        using (var same = await SendAsync(HttpMethod.Put, $"/api/v1/tournaments/{id}", org, Tour(a, "COPA PEÑA"))) Assert.Equal(HttpStatusCode.OK, same.StatusCode);
        // Moverlo a la temporada B choca con el de B.
        using var move = await SendAsync(HttpMethod.Put, $"/api/v1/tournaments/{id}", org, Tour(b));
        Assert.Equal(HttpStatusCode.BadRequest, move.StatusCode);
    }
}
