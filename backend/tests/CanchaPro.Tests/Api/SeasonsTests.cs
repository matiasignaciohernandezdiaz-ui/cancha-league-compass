using System.Net;
using CanchaPro.Domain;
using CanchaPro.Domain.Entities;
using Microsoft.EntityFrameworkCore;

namespace CanchaPro.Tests.Api;

/// <summary>Temporadas: permisos (BFLA), validación, unicidad, concurrencia y regla de borrado.</summary>
public sealed class SeasonsTests : ApiTestBase
{
    private const string Url = "/api/v1/seasons";

    private static object Body(string name = "Apertura 2027", string start = "2027-03-01", string end = "2027-07-31", string status = "planificada") =>
        new { name, startDate = start, endDate = end, status };

    private async Task<(Guid Id, string Version)> CreateAsync(string token, string name = "Apertura 2027")
    {
        using var res = await SendAsync(HttpMethod.Post, Url, token, Body(name));
        Assert.Equal(HttpStatusCode.Created, res.StatusCode);
        var json = await Json(res);
        return (json.GetProperty("id").GetGuid(), json.GetProperty("version").GetString()!);
    }

    [Fact]
    public async Task LecturaEsPublicaYOrdenada()
    {
        var org = await TokenAsync(Role.Organizador);
        await CreateAsync(org, "Clausura 2026");
        await CreateAsync(org, "Apertura 2027");
        using var res = await SendAsync(HttpMethod.Get, Url);
        Assert.Equal(HttpStatusCode.OK, res.StatusCode);
        var list = await Json(res);
        Assert.Equal(2, list.GetArrayLength());
        Assert.Equal("Apertura 2027", list[0].GetProperty("name").GetString()); // inicio más reciente primero
    }

    [Theory]
    [InlineData(Role.Admin)]
    [InlineData(Role.Organizador)]
    public async Task StaffCreaEditaYElimina(Role role)
    {
        var token = await TokenAsync(role);
        var (id, version) = await CreateAsync(token);

        using (var put = await SendAsync(HttpMethod.Put, $"{Url}/{id}", token, Body("Apertura 2027 B", status: "en-curso"), $"\"{version}\""))
        {
            Assert.Equal(HttpStatusCode.OK, put.StatusCode);
            var json = await Json(put);
            Assert.Equal("en-curso", json.GetProperty("status").GetString());
            Assert.NotEqual(version, json.GetProperty("version").GetString());
            Assert.NotNull(put.Headers.ETag);
        }
        using (var del = await SendAsync(HttpMethod.Delete, $"{Url}/{id}", token)) Assert.Equal(HttpStatusCode.NoContent, del.StatusCode);
        Assert.False(await Api.WithDbAsync(db => db.Seasons.AnyAsync()));
        var actions = await Api.WithDbAsync(db => db.AuditLogs.Select(a => a.Action).ToListAsync());
        Assert.Contains("season.create", actions);
        Assert.Contains("season.update", actions);
        Assert.Contains("season.delete", actions);
    }

    [Fact]
    public async Task SinSesionEs401()
    {
        using var res = await SendAsync(HttpMethod.Post, Url, null, Body());
        Assert.Equal(HttpStatusCode.Unauthorized, res.StatusCode);
    }

    [Theory]
    [InlineData(Role.Delegado)]
    [InlineData(Role.Arbitro)]
    [InlineData(Role.Publico)]
    public async Task RolesSinCompetitionManageReciben403(Role role)
    {
        var org = await TokenAsync(Role.Organizador);
        var (id, _) = await CreateAsync(org);
        var token = await TokenAsync(role, role == Role.Delegado ? Guid.NewGuid() : null);

        using (var post = await SendAsync(HttpMethod.Post, Url, token, Body("Otra"))) Assert.Equal(HttpStatusCode.Forbidden, post.StatusCode);
        using (var put = await SendAsync(HttpMethod.Put, $"{Url}/{id}", token, Body("Hackeada"))) Assert.Equal(HttpStatusCode.Forbidden, put.StatusCode);
        using (var del = await SendAsync(HttpMethod.Delete, $"{Url}/{id}", token)) Assert.Equal(HttpStatusCode.Forbidden, del.StatusCode);
        Assert.Equal("Apertura 2027", await Api.WithDbAsync(db => db.Seasons.Select(s => s.Name).SingleAsync()));
    }

    [Fact]
    public async Task UsuarioDesactivadoPierdeAcceso()
    {
        var token = await TokenAsync(Role.Organizador);
        await Api.WithDbAsync(db => db.Users.ExecuteUpdateAsync(s => s.SetProperty(u => u.Active, false)));
        using var res = await SendAsync(HttpMethod.Post, Url, token, Body());
        Assert.Equal(HttpStatusCode.Unauthorized, res.StatusCode);
        Assert.False(await Api.WithDbAsync(db => db.Seasons.AnyAsync()));
    }

    [Fact]
    public async Task ValidacionesDeCampos()
    {
        var token = await TokenAsync(Role.Organizador);
        using var res = await SendAsync(HttpMethod.Post, Url, token, Body(name: "  ", end: "2027-01-01"));
        Assert.Equal(HttpStatusCode.BadRequest, res.StatusCode);
        var errors = (await Json(res)).GetProperty("errors");
        Assert.True(errors.TryGetProperty("name", out _));
        Assert.Equal("La fecha de término debe ser posterior al inicio.", errors.GetProperty("endDate")[0].GetString());

        using var largo = await SendAsync(HttpMethod.Post, Url, token, Body(name: new string('a', 41)));
        Assert.Equal(HttpStatusCode.BadRequest, largo.StatusCode);
        using var faltan = await SendAsync(HttpMethod.Post, Url, token, new { name = "X" });
        Assert.Equal(HttpStatusCode.BadRequest, faltan.StatusCode);
        using var estado = await SendAsync(HttpMethod.Post, Url, token, """{"name":"X","startDate":"2027-01-01","endDate":"2027-02-01","status":1}""");
        Assert.Equal(HttpStatusCode.BadRequest, estado.StatusCode);
    }

    [Fact]
    public async Task CamposExtraSeRechazanSinAsignacionMasiva()
    {
        var token = await TokenAsync(Role.Organizador);
        var id = Guid.NewGuid();
        using var res = await SendAsync(HttpMethod.Post, Url, token,
            $$"""{"id":"{{id}}","name":"X","startDate":"2027-01-01","endDate":"2027-02-01","status":"planificada"}""");
        Assert.Equal(HttpStatusCode.BadRequest, res.StatusCode);
        Assert.False(await Api.WithDbAsync(db => db.Seasons.AnyAsync()));
    }

    [Fact]
    public async Task NombreUnicoSinTildesNiMayusculas()
    {
        var token = await TokenAsync(Role.Organizador);
        await CreateAsync(token, "Temporada Otoño");
        using var res = await SendAsync(HttpMethod.Post, Url, token, Body("  temporada otono "));
        Assert.Equal(HttpStatusCode.BadRequest, res.StatusCode);
        Assert.Equal("Ya existe una temporada con ese nombre.", (await Json(res)).GetProperty("errors").GetProperty("name")[0].GetString());
    }

    [Fact]
    public async Task EditarConservaSuPropioNombreY404SiNoExiste()
    {
        var token = await TokenAsync(Role.Organizador);
        var (id, _) = await CreateAsync(token);
        using (var same = await SendAsync(HttpMethod.Put, $"{Url}/{id}", token, Body())) Assert.Equal(HttpStatusCode.OK, same.StatusCode);
        using var missing = await SendAsync(HttpMethod.Put, $"{Url}/{Guid.NewGuid()}", token, Body("Otra"));
        Assert.Equal(HttpStatusCode.NotFound, missing.StatusCode);
    }

    [Fact]
    public async Task IfMatchDesactualizadoEs409()
    {
        var token = await TokenAsync(Role.Organizador);
        var (id, version) = await CreateAsync(token);
        using (var first = await SendAsync(HttpMethod.Put, $"{Url}/{id}", token, Body("Primera"), $"\"{version}\"")) Assert.Equal(HttpStatusCode.OK, first.StatusCode);
        using var stale = await SendAsync(HttpMethod.Put, $"{Url}/{id}", token, Body("Segunda"), $"\"{version}\"");
        Assert.Equal(HttpStatusCode.Conflict, stale.StatusCode);
        using var basura = await SendAsync(HttpMethod.Put, $"{Url}/{id}", token, Body("Tercera"), "\"no-base64!\"");
        Assert.Equal(HttpStatusCode.Conflict, basura.StatusCode);
        Assert.Equal("Primera", await Api.WithDbAsync(db => db.Seasons.Select(s => s.Name).SingleAsync()));
    }

    [Fact]
    public async Task NoSeEliminaConTorneosAsociados()
    {
        var token = await TokenAsync(Role.Organizador);
        var (id, _) = await CreateAsync(token);
        await Api.WithDbAsync(async db =>
        {
            db.Tournaments.Add(new Tournament { Name = "Copa", SeasonId = id, StartDate = new(2027, 3, 1), EndDate = new(2027, 4, 1) });
            return await db.SaveChangesAsync();
        });
        using var res = await SendAsync(HttpMethod.Delete, $"{Url}/{id}", token);
        Assert.Equal(HttpStatusCode.Conflict, res.StatusCode);
        Assert.Equal("Tiene 1 torneo asociado.", (await Json(res)).GetProperty("title").GetString());
        Assert.True(await Api.WithDbAsync(db => db.Seasons.AnyAsync()));
    }

    [Fact]
    public async Task IdNoGuidEs404SinDetalles()
    {
        var token = await TokenAsync(Role.Organizador);
        using var res = await SendAsync(HttpMethod.Delete, $"{Url}/1%20OR%201=1", token);
        Assert.Equal(HttpStatusCode.NotFound, res.StatusCode);
    }
}
