using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using CanchaPro.Domain;
using Microsoft.EntityFrameworkCore;

namespace CanchaPro.Tests.Api;

/// <summary>Invitaciones: emisión única del enlace, consumo de un solo uso, respuestas genéricas y sin secretos.</summary>
public sealed class InvitationsTests : ApiTestBase
{
    private const string NewPassword = "Cancha-Nueva-Clave-2026";
    private static readonly string[] RefereeRole = ["arbitro"];

    private async Task<(HttpStatusCode Status, JsonElement Body)> CallAsync(HttpMethod method, string url, string? token, object? body = null)
    {
        using var r = await SendAsync(method, url, token, body);
        var text = await r.Content.ReadAsStringAsync();
        return (r.StatusCode, text.Length == 0 ? default : JsonDocument.Parse(text).RootElement.Clone());
    }

    private async Task<Guid> NewUserAsync(string admin, string email = "pia.nunez@liga.test", bool active = true)
    {
        var (status, body) = await CallAsync(HttpMethod.Post, "/api/v1/users", admin, new { name = "Pía Núñez", email, active, roles = RefereeRole });
        Assert.Equal(HttpStatusCode.Created, status);
        return body.GetProperty("id").GetGuid();
    }

    private async Task<(string Link, string Token)> IssueAsync(string admin, Guid userId)
    {
        var (status, body) = await CallAsync(HttpMethod.Post, $"/api/v1/users/{userId}/invitation", admin);
        Assert.Equal(HttpStatusCode.OK, status);
        var link = body.GetProperty("link").GetString()!;
        return (link, link[(link.IndexOf("#token=", StringComparison.Ordinal) + 7)..]);
    }

    private Task<(HttpStatusCode Status, JsonElement Body)> InspectAsync(string? token) => CallAsync(HttpMethod.Post, "/api/v1/auth/invitations/inspect", null, new { token });

    private Task<(HttpStatusCode Status, JsonElement Body)> AcceptAsync(string? token, string password = NewPassword) =>
        CallAsync(HttpMethod.Post, "/api/v1/auth/invitations/accept", null, new { token, password });

    private static string Generic(JsonElement problem) => problem.GetProperty("errors").GetProperty("token")[0].GetString()!;

    [Fact]
    public async Task EmisionAceptacionEInicioDeSesionSinFiltrarSecretos()
    {
        var admin = await TokenAsync(Role.Admin);
        var id = await NewUserAsync(admin);
        var (link, token) = await IssueAsync(admin, id);
        Assert.StartsWith(ApiFactory.InvitationUrl + "#token=", link, StringComparison.Ordinal);
        Assert.DoesNotContain('?', link);
        Assert.True(token.Length >= 43); // 256 bits en Base64Url

        var (inspected, info) = await InspectAsync(token);
        Assert.Equal(HttpStatusCode.OK, inspected);
        Assert.Equal(("Pía Núñez", "p***@l***.test"), (info.GetProperty("name").GetString(), info.GetProperty("email").GetString()));

        Assert.Equal(HttpStatusCode.NoContent, (await AcceptAsync(token)).Status);
        using (var login = await Client.PostAsJsonAsync(new Uri("/api/v1/auth/login", UriKind.Relative), new { email = "pia.nunez@liga.test", password = NewPassword }))
            Assert.Equal(HttpStatusCode.OK, login.StatusCode);
        // No inicia sesión por sí sola: la respuesta no trae token ni cookies.
        using (var again = await SendAsync(HttpMethod.Post, "/api/v1/auth/invitations/accept", null, new { token, password = NewPassword }))
        {
            Assert.Equal(HttpStatusCode.BadRequest, again.StatusCode);
            Assert.False(again.Headers.Contains("Set-Cookie"));
        }
        Assert.Equal(HttpStatusCode.BadRequest, (await InspectAsync(token)).Status);

        var audit = await Api.WithDbAsync(db => db.AuditLogs.AsNoTracking().Where(a => a.Action.StartsWith("user.invite")).ToListAsync());
        Assert.Contains(audit, a => a.Action == "user.invite" && a.Outcome == "ok");
        Assert.Contains(audit, a => a.Action == "user.invite.accept" && a.Outcome == "ok");
        Assert.Contains(audit, a => a.Action == "user.invite.accept" && a.Outcome == "denied");
        var stored = await Api.WithDbAsync(db => db.UserInvitations.AsNoTracking().SingleAsync());
        Assert.NotEqual(token, stored.TokenHash);
        Assert.NotNull(stored.UsedAt);
        foreach (var secret in new[] { token, NewPassword, link })
        {
            Assert.DoesNotContain(audit, a => (a.Details ?? "").Contains(secret, StringComparison.Ordinal));
            Assert.DoesNotContain(Api.Logs, l => l.Contains(secret, StringComparison.Ordinal));
        }
        // El enlace no se puede volver a consultar: la lista de usuarios no lo expone.
        Assert.DoesNotContain(token, (await CallAsync(HttpMethod.Get, "/api/v1/users", admin)).Body.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task NuevaInvitacionInvalidaLaAnteriorYRevocar()
    {
        var admin = await TokenAsync(Role.Admin);
        var id = await NewUserAsync(admin);
        var (_, first) = await IssueAsync(admin, id);
        var (_, second) = await IssueAsync(admin, id);
        Assert.Equal(HttpStatusCode.BadRequest, (await InspectAsync(first)).Status);
        Assert.Equal(HttpStatusCode.OK, (await InspectAsync(second)).Status);
        Assert.Equal(1, await Api.WithDbAsync(db => db.UserInvitations.CountAsync(i => i.UsedAt == null && i.RevokedAt == null)));

        Assert.Equal(HttpStatusCode.NoContent, (await CallAsync(HttpMethod.Delete, $"/api/v1/users/{id}/invitation", admin)).Status);
        Assert.Equal(HttpStatusCode.BadRequest, (await AcceptAsync(second)).Status);
        Assert.Equal(HttpStatusCode.NotFound, (await CallAsync(HttpMethod.Delete, $"/api/v1/users/{id}/invitation", admin)).Status);
        Assert.Equal(HttpStatusCode.NotFound, (await CallAsync(HttpMethod.Delete, $"/api/v1/users/{Guid.NewGuid()}/invitation", admin)).Status);
        Assert.Equal(1, await Api.WithDbAsync(db => db.AuditLogs.CountAsync(a => a.Action == "user.invite.revoke")));
    }

    [Fact]
    public async Task TodoTokenNoUtilizableRecibeLaMismaRespuesta()
    {
        var admin = await TokenAsync(Role.Admin);
        async Task<string> TokenFor(string email) => (await IssueAsync(admin, await NewUserAsync(admin, email))).Token;
        var expired = await TokenFor("vencida@liga.test");
        var used = await TokenFor("usada@liga.test");
        var revoked = await TokenFor("revocada@liga.test");
        var inactive = await TokenFor("inactiva@liga.test");
        var withPassword = await TokenFor("conclave@liga.test");
        await Api.WithDbAsync(async db =>
        {
            var past = DateTimeOffset.UtcNow.AddHours(-1);
            foreach (var i in await db.UserInvitations.Include(x => x.User).ToListAsync())
            {
                switch (i.User!.Email)
                {
                    case "vencida@liga.test": (i.CreatedAt, i.ExpiresAt) = (past.AddHours(-72), past); break;
                    case "inactiva@liga.test": i.User.Active = false; break;
                    case "conclave@liga.test": i.User.PasswordHash = "hash-existente"; break;
                }
            }
            return await db.SaveChangesAsync();
        });
        Assert.Equal(HttpStatusCode.NoContent, (await AcceptAsync(used)).Status);
        var revokedUser = await Api.WithDbAsync(db => db.Users.Where(u => u.Email == "revocada@liga.test").Select(u => u.Id).SingleAsync());
        await CallAsync(HttpMethod.Delete, $"/api/v1/users/{revokedUser}/invitation", admin);

        var messages = new HashSet<string>(StringComparer.Ordinal);
        foreach (var token in new[] { expired, used, revoked, inactive, withPassword, "no-existe", new string('x', 101), "" })
        {
            foreach (var (status, body) in new[] { await InspectAsync(token), await AcceptAsync(token) })
            {
                Assert.Equal(HttpStatusCode.BadRequest, status);
                messages.Add(Generic(body));
            }
        }
        Assert.Single(messages);
        Assert.Equal(HttpStatusCode.BadRequest, (await CallAsync(HttpMethod.Post, "/api/v1/auth/invitations/inspect", null, new { })).Status);
        // El usuario con contraseña previa la conserva.
        Assert.Equal("hash-existente", await Api.WithDbAsync(db => db.Users.Where(u => u.Email == "conclave@liga.test").Select(u => u.PasswordHash).SingleAsync()));
    }

    [Fact]
    public async Task SoloSeInvitaAUsuariosActivosSinContrasena()
    {
        var admin = await TokenAsync(Role.Admin);
        var inactive = await NewUserAsync(admin, "inactivo@liga.test", active: false);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, (await CallAsync(HttpMethod.Post, $"/api/v1/users/{inactive}/invitation", admin)).Status);
        var withPassword = (await CallAsync(HttpMethod.Get, "/api/v1/auth/me", admin)).Body.GetProperty("id").GetGuid();
        Assert.Equal(HttpStatusCode.UnprocessableEntity, (await CallAsync(HttpMethod.Post, $"/api/v1/users/{withPassword}/invitation", admin)).Status);
        Assert.Equal(HttpStatusCode.NotFound, (await CallAsync(HttpMethod.Post, $"/api/v1/users/{Guid.NewGuid()}/invitation", admin)).Status);
        Assert.Equal(0, await Api.WithDbAsync(db => db.UserInvitations.CountAsync()));
    }

    [Theory]
    [InlineData("corta")]
    [InlineData("pia.nunez-clave-2026")]
    [InlineData("123456789012")]
    public async Task PoliticaDeContrasenasSinConsumirLaInvitacion(string password)
    {
        var admin = await TokenAsync(Role.Admin);
        var (_, token) = await IssueAsync(admin, await NewUserAsync(admin));
        var (status, problem) = await AcceptAsync(token, password);
        Assert.Equal(HttpStatusCode.BadRequest, status);
        Assert.True(problem.GetProperty("errors").TryGetProperty("password", out _));
        Assert.Equal(HttpStatusCode.NoContent, (await AcceptAsync(token)).Status);
    }

    [Theory]
    [InlineData(Role.Organizador)]
    [InlineData(Role.Delegado)]
    [InlineData(Role.Arbitro)]
    [InlineData(Role.Publico)]
    public async Task SoloElAdministradorEmiteORevoca(Role role)
    {
        var admin = await TokenAsync(Role.Admin);
        var id = await NewUserAsync(admin);
        var other = await TokenAsync(role, role == Role.Delegado ? Guid.NewGuid() : null);
        foreach (var method in new[] { HttpMethod.Post, HttpMethod.Delete })
        {
            Assert.Equal(HttpStatusCode.Forbidden, (await CallAsync(method, $"/api/v1/users/{id}/invitation", other)).Status);
            Assert.Equal(HttpStatusCode.Unauthorized, (await CallAsync(method, $"/api/v1/users/{id}/invitation", null)).Status);
        }
        Assert.Equal(0, await Api.WithDbAsync(db => db.UserInvitations.CountAsync()));
    }

    [Fact]
    public async Task InspeccionYAceptacionTienenLimiteDeSolicitudes()
    {
        using var api = new ApiFactory().With("RateLimiting:AuthPermitsPerMinute", "3");
        using var client = api.CreateClient(new() { BaseAddress = new Uri("https://localhost") });
        var codes = new List<HttpStatusCode>();
        for (var i = 0; i < 4; i++)
            using (var r = await client.PostAsJsonAsync(new Uri(i % 2 == 0 ? "/api/v1/auth/invitations/inspect" : "/api/v1/auth/invitations/accept", UriKind.Relative), new { token = "x", password = NewPassword }))
                codes.Add(r.StatusCode);
        Assert.Equal([HttpStatusCode.BadRequest, HttpStatusCode.BadRequest, HttpStatusCode.BadRequest, HttpStatusCode.TooManyRequests], codes);
    }

    [Fact]
    public async Task SinUrlDeAceptacionNoSeEmiten()
    {
        using var api = new ApiFactory().With("Invitations:AcceptUrl", null);
        await api.SeedUserAsync("root@liga.test", Pass, [Role.Admin]);
        var target = await api.SeedUserAsync("nuevo@liga.test", Pass, [Role.Arbitro]);
        await api.WithDbAsync(async db => await db.Users.Where(u => u.Id == target.Id).ExecuteUpdateAsync(s => s.SetProperty(u => u.PasswordHash, (string?)null)));
        using var client = api.CreateClient(new() { BaseAddress = new Uri("https://localhost") });
        using var login = await client.PostAsJsonAsync(new Uri("/api/v1/auth/login", UriKind.Relative), new { email = "root@liga.test", password = Pass });
        var token = JsonDocument.Parse(await login.Content.ReadAsStringAsync()).RootElement.GetProperty("accessToken").GetString();
        using var req = new HttpRequestMessage(HttpMethod.Post, $"/api/v1/users/{target.Id}/invitation");
        req.Headers.Authorization = new("Bearer", token);
        using var res = await client.SendAsync(req);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, res.StatusCode);
    }

    [Theory]
    [InlineData("Invitations:AcceptUrl", "http://app.test/invitacion")]
    [InlineData("Invitations:AcceptUrl", "https://app.test/invitacion?x=1")]
    [InlineData("Invitations:AcceptUrl", "https://app.test/invitacion#a")]
    [InlineData("Invitations:AcceptUrl", "/invitacion")]
    [InlineData("Auth:InvitationHours", "0")]
    [InlineData("Auth:InvitationHours", "1000")]
    public void ConfiguracionDeInvitacionesInvalidaImpideArrancar(string key, string value)
    {
        using var api = new ApiFactory().With(key, value);
        Assert.ThrowsAny<Exception>(() => api.CreateClient());
    }

    [Fact]
    public async Task DuracionConfigurable()
    {
        using var api = new ApiFactory().With("Auth:InvitationHours", "24");
        await api.SeedUserAsync("root@liga.test", Pass, [Role.Admin]);
        var target = await api.SeedUserAsync("nuevo@liga.test", Pass, [Role.Arbitro]);
        await api.WithDbAsync(async db => await db.Users.Where(u => u.Id == target.Id).ExecuteUpdateAsync(s => s.SetProperty(u => u.PasswordHash, (string?)null)));
        using var client = api.CreateClient(new() { BaseAddress = new Uri("https://localhost") });
        using var login = await client.PostAsJsonAsync(new Uri("/api/v1/auth/login", UriKind.Relative), new { email = "root@liga.test", password = Pass });
        using var req = new HttpRequestMessage(HttpMethod.Post, $"/api/v1/users/{target.Id}/invitation");
        req.Headers.Authorization = new("Bearer", JsonDocument.Parse(await login.Content.ReadAsStringAsync()).RootElement.GetProperty("accessToken").GetString());
        using var res = await client.SendAsync(req);
        var expires = JsonDocument.Parse(await res.Content.ReadAsStringAsync()).RootElement.GetProperty("expiresAt").GetDateTimeOffset();
        Assert.InRange(expires - DateTimeOffset.UtcNow, TimeSpan.FromHours(23.9), TimeSpan.FromHours(24.1));
    }
}
