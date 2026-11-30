using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using CanchaPro.Domain;
using CanchaPro.Domain.Entities;
using Microsoft.EntityFrameworkCore;

namespace CanchaPro.Tests.Api;

public sealed class UsersTests : ApiTestBase
{
    private const string Url = "/api/v1/users";
    private static readonly string[] Referee = ["arbitro"], AdminRole = ["admin"], Unknown = ["superadmin"];

    private async Task<(HttpStatusCode Status, JsonElement Body)> CallAsync(HttpMethod method, string url, string? token, object? body = null, string? ifMatch = null)
    {
        using var r = await SendAsync(method, url, token, body, ifMatch);
        var text = await r.Content.ReadAsStringAsync();
        return (r.StatusCode, text.Length == 0 ? default : JsonDocument.Parse(text).RootElement.Clone());
    }

    private async Task<JsonElement> MeAsync(string token)
    {
        var (status, me) = await CallAsync(HttpMethod.Get, "/api/v1/auth/me", token);
        Assert.Equal(HttpStatusCode.OK, status);
        return me;
    }

    private static object NewUser(string email, string[]? roles = null, Guid? teamId = null, bool active = true, string name = "Nuevo Usuario") =>
        new { name, email, active, teamId, roles = roles ?? ["arbitro"] };

    private Task<Guid> TeamAsync(string name = "Halcones") => Api.WithDbAsync(async db =>
    {
        var t = new Team { Name = name, Short = "HAL", Color = "#fff" };
        db.Teams.Add(t);
        await db.SaveChangesAsync();
        return t.Id;
    });

    [Theory]
    [InlineData(Role.Organizador)]
    [InlineData(Role.Delegado)]
    [InlineData(Role.Arbitro)]
    [InlineData(Role.Publico)]
    public async Task SoloAdministradorGestionaUsuarios(Role role)
    {
        var admin = await TokenAsync(Role.Admin);
        var target = (await MeAsync(admin)).GetProperty("id").GetGuid();
        var token = await TokenAsync(role, role == Role.Delegado ? Guid.NewGuid() : null);
        var calls = new (HttpMethod, string, object?)[]
        {
            (HttpMethod.Get, Url, null), (HttpMethod.Post, Url, NewUser("x@test.cl")),
            (HttpMethod.Put, $"{Url}/{target}", NewUser("x@test.cl", ["publico"])), (HttpMethod.Patch, $"{Url}/{target}/active", new { active = false }),
        };
        foreach (var (method, url, body) in calls)
        {
            Assert.Equal(HttpStatusCode.Forbidden, (await CallAsync(method, url, token, body)).Status);
            Assert.Equal(HttpStatusCode.Unauthorized, (await CallAsync(method, url, null, body)).Status);
        }
        Assert.True((await MeAsync(admin)).GetProperty("active").GetBoolean());
        Assert.Equal(0, await Api.WithDbAsync(db => db.Users.CountAsync(u => u.Email == "x@test.cl")));
        Assert.NotEmpty(await Api.WithDbAsync(db => db.AuditLogs.Where(a => a.Action == "authz.denied").ToListAsync()));
    }

    [Fact]
    public async Task CrearSinContrasenaYConCorreoNormalizado()
    {
        var admin = await TokenAsync(Role.Admin);
        var (status, created) = await CallAsync(HttpMethod.Post, Url, admin, NewUser("  Nuevo.Arbitro@Liga.CL ", name: "  Pía Núñez "));
        Assert.Equal(HttpStatusCode.Created, status);
        Assert.Equal(("nuevo.arbitro@liga.cl", "Pía Núñez", true), (created.GetProperty("email").GetString(), created.GetProperty("name").GetString(), created.GetProperty("active").GetBoolean()));
        Assert.Equal(["arbitro"], created.GetProperty("roles").EnumerateArray().Select(r => r.GetString()));
        Assert.NotNull(created.GetProperty("version").GetString());
        foreach (var secret in new[] { "password", "securityStamp", "lockout", "failedLogin" })
            Assert.DoesNotContain(secret, created.ToString(), StringComparison.OrdinalIgnoreCase);

        // Sin contraseña: no puede iniciar sesión con ninguna clave.
        using var login = await Client.PostAsJsonAsync(new Uri("/api/v1/auth/login", UriKind.Relative), new { email = "nuevo.arbitro@liga.cl", password = Pass });
        Assert.Equal(HttpStatusCode.Unauthorized, login.StatusCode);
        Assert.Null(await Api.WithDbAsync(db => db.Users.Where(u => u.Email == "nuevo.arbitro@liga.cl").Select(u => u.PasswordHash).SingleAsync()));

        var audit = await Api.WithDbAsync(db => db.AuditLogs.SingleAsync(a => a.Action == "user.create"));
        Assert.DoesNotContain("liga.cl", audit.Details!, StringComparison.Ordinal);
        Assert.DoesNotContain("Pía", audit.Details!, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ValidacionesYAsignacionMasiva()
    {
        var admin = await TokenAsync(Role.Admin);
        var team = await TeamAsync();
        Assert.Equal(HttpStatusCode.Created, (await CallAsync(HttpMethod.Post, Url, admin, NewUser("ocupado@test.cl"))).Status);
        async Task Expect(object body, string field)
        {
            var (status, problem) = await CallAsync(HttpMethod.Post, Url, admin, body);
            Assert.Equal(HttpStatusCode.BadRequest, status);
            if (field.Length > 0) Assert.True(problem.GetProperty("errors").TryGetProperty(field, out _), field);
        }
        await Expect(NewUser("OCUPADO@test.cl"), "email");
        await Expect(NewUser("malo"), "email");
        await Expect(NewUser($"{new string('a', 116)}@x.cl"), "email");
        await Expect(NewUser("a@test.cl", []), "roles");
        await Expect(NewUser("a@test.cl", ["delegado"]), "teamId");
        await Expect(NewUser("a@test.cl", ["delegado"], Guid.NewGuid()), "teamId");
        await Expect(NewUser("a@test.cl", name: " "), "name");
        await Expect(NewUser("a@test.cl", name: new string('x', 61)), "name");
        await Expect(new { name = "X", email = "a@test.cl", roles = Referee }, "active");
        await Expect(new { name = "X", email = "a@test.cl", active = true, roles = Referee, photoUrl = "data:image/png;base64,AAAA" }, "photoUrl");
        await Expect(new { name = "X", email = "a@test.cl", active = true, roles = Unknown }, "");
        foreach (var extra in new object[]
        {
            new { name = "X", email = "a@test.cl", active = true, roles = Referee, password = Pass },
            new { name = "X", email = "a@test.cl", active = true, roles = Referee, passwordHash = "x" },
            new { name = "X", email = "a@test.cl", active = true, roles = Referee, id = Guid.NewGuid() },
            new { name = "X", email = "a@test.cl", active = true, roles = Referee, preferences = new { defaultTournamentId = Guid.NewGuid() } },
        })
            await Expect(extra, "");
        Assert.Equal(0, await Api.WithDbAsync(db => db.Users.CountAsync(u => u.Email == "a@test.cl")));

        // El equipo solo se guarda para delegados.
        var (_, referee) = await CallAsync(HttpMethod.Post, Url, admin, NewUser("arb@test.cl", ["arbitro"], team));
        Assert.False(referee.TryGetProperty("teamId", out _));
        var (_, delegate1) = await CallAsync(HttpMethod.Post, Url, admin, NewUser("del@test.cl", ["delegado", "arbitro", "delegado"], team));
        Assert.Equal((team, 2), (delegate1.GetProperty("teamId").GetGuid(), delegate1.GetProperty("roles").GetArrayLength()));
    }

    [Fact]
    public async Task EditarRolesConVersionYCambioInmediatoDePermisos()
    {
        var admin = await TokenAsync(Role.Admin);
        var organizer = await TokenAsync(Role.Organizador);
        var me = await MeAsync(organizer);
        var id = me.GetProperty("id").GetGuid();
        var v1 = $"\"{me.GetProperty("version").GetString()}\"";
        var email = me.GetProperty("email").GetString()!;
        Assert.Equal(HttpStatusCode.OK, (await CallAsync(HttpMethod.Get, "/api/v1/users/referees", organizer)).Status);

        var (status, updated) = await CallAsync(HttpMethod.Put, $"{Url}/{id}", admin, NewUser(email, ["publico"], name: "Ex organizador"), v1);
        Assert.Equal(HttpStatusCode.OK, status);
        Assert.Equal(["publico"], updated.GetProperty("roles").EnumerateArray().Select(r => r.GetString()));
        // Los roles se leen de la BD en cada petición: el permiso se pierde de inmediato.
        Assert.Equal(HttpStatusCode.Forbidden, (await CallAsync(HttpMethod.Get, "/api/v1/users/referees", organizer)).Status);

        Assert.Equal(HttpStatusCode.Conflict, (await CallAsync(HttpMethod.Put, $"{Url}/{id}", admin, NewUser(email, ["organizador"]), v1)).Status);
        Assert.Equal(HttpStatusCode.NotFound, (await CallAsync(HttpMethod.Put, $"{Url}/{Guid.NewGuid()}", admin, NewUser("z@test.cl"))).Status);
        // La contraseña no cambia al editar: sigue pudiendo iniciar sesión.
        using var login = await Client.PostAsJsonAsync(new Uri("/api/v1/auth/login", UriKind.Relative), new { email, password = Pass });
        Assert.Equal(HttpStatusCode.OK, login.StatusCode);
        Assert.Contains("roles:Publico", (await Api.WithDbAsync(db => db.AuditLogs.SingleAsync(a => a.Action == "user.update"))).Details!, StringComparison.Ordinal);
    }

    [Fact]
    public async Task SiempreQuedaUnAdministradorActivo()
    {
        var admin = await TokenAsync(Role.Admin);
        var me = await MeAsync(admin);
        var id = me.GetProperty("id").GetGuid();
        var email = me.GetProperty("email").GetString()!;

        var (lastRole, problem) = await CallAsync(HttpMethod.Put, $"{Url}/{id}", admin, NewUser(email, ["organizador"]));
        Assert.Equal(HttpStatusCode.UnprocessableEntity, lastRole);
        Assert.Equal("Debe existir al menos un administrador activo.", problem.GetProperty("title").GetString());
        Assert.Equal(HttpStatusCode.UnprocessableEntity, (await CallAsync(HttpMethod.Put, $"{Url}/{id}", admin, NewUser(email, ["admin"], active: false))).Status);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, (await CallAsync(HttpMethod.Patch, $"{Url}/{id}/active", admin, new { active = false })).Status);
        // Un administrador inactivo no cuenta.
        await Api.SeedUserAsync("inactivo@test.cl", Pass, [Role.Admin], active: false);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, (await CallAsync(HttpMethod.Patch, $"{Url}/{id}/active", admin, new { active = false })).Status);
        Assert.True((await MeAsync(admin)).GetProperty("active").GetBoolean());

        // Con otro administrador activo, sí puede dejar de serlo.
        var second = await TokenAsync(Role.Admin);
        Assert.Equal(HttpStatusCode.OK, (await CallAsync(HttpMethod.Put, $"{Url}/{id}", second, NewUser(email, ["organizador", "admin"]))).Status);
        Assert.Equal(HttpStatusCode.OK, (await CallAsync(HttpMethod.Patch, $"{Url}/{id}/active", second, new { active = false })).Status);
    }

    [Fact]
    public async Task DesactivarRevocaSesionesYReactivarNoLasDevuelve()
    {
        var admin = await TokenAsync(Role.Admin);
        var victim = await TokenAsync(Role.Organizador);
        var me = await MeAsync(victim);
        var id = me.GetProperty("id").GetGuid();
        var v = $"\"{me.GetProperty("version").GetString()}\"";

        Assert.Equal(HttpStatusCode.BadRequest, (await CallAsync(HttpMethod.Patch, $"{Url}/{id}/active", admin, new { })).Status);
        var (status, body) = await CallAsync(HttpMethod.Patch, $"{Url}/{id}/active", admin, new { active = false }, v);
        Assert.Equal(HttpStatusCode.OK, status);
        Assert.False(body.GetProperty("active").GetBoolean());
        Assert.Equal(HttpStatusCode.Conflict, (await CallAsync(HttpMethod.Patch, $"{Url}/{id}/active", admin, new { active = true }, v)).Status);

        // El access token deja de valer de inmediato y los refresh tokens quedan revocados.
        Assert.Equal(HttpStatusCode.Unauthorized, (await CallAsync(HttpMethod.Get, "/api/v1/auth/me", victim)).Status);
        Assert.Equal(0, await Api.WithDbAsync(db => db.RefreshTokens.CountAsync(t => t.UserId == id && t.RevokedAt == null)));
        Assert.Equal(HttpStatusCode.OK, (await CallAsync(HttpMethod.Patch, $"{Url}/{id}/active", admin, new { active = true })).Status);
        Assert.Equal(HttpStatusCode.Unauthorized, (await CallAsync(HttpMethod.Get, "/api/v1/auth/me", victim)).Status);
        var actions = await Api.WithDbAsync(db => db.AuditLogs.Where(a => a.Action.StartsWith("user.")).Select(a => a.Action).ToListAsync());
        Assert.Equal(["user.activate", "user.deactivate"], actions.Order(StringComparer.Ordinal));
    }

    [Fact]
    public async Task ListaConFiltrosYPaginacion()
    {
        var admin = await TokenAsync(Role.Admin);
        var team = await TeamAsync();
        await CallAsync(HttpMethod.Post, Url, admin, NewUser("pia@test.cl", ["arbitro"], name: "Pía Núñez"));
        await CallAsync(HttpMethod.Post, Url, admin, NewUser("ana@test.cl", ["delegado"], team, name: "Ana Álvarez"));
        await CallAsync(HttpMethod.Post, Url, admin, NewUser("old@test.cl", ["arbitro"], active: false, name: "Zoe Antigua"));

        async Task<string[]> Emails(string query) =>
            (await CallAsync(HttpMethod.Get, $"{Url}{query}", admin)).Body.GetProperty("items").EnumerateArray().Select(u => u.GetProperty("email").GetString()!).ToArray();
        Assert.Equal(["pia@test.cl"], await Emails("?q=NUNEZ"));
        Assert.Equal(["ana@test.cl"], await Emails("?q=ana@"));
        Assert.Equal(["pia@test.cl", "old@test.cl"], await Emails("?role=arbitro"));
        Assert.Equal(["old@test.cl"], await Emails("?active=false"));
        var page = (await CallAsync(HttpMethod.Get, $"{Url}?pageSize=1&page=2", admin)).Body;
        Assert.Equal((1, 4), (page.GetProperty("items").GetArrayLength(), page.GetProperty("total").GetInt32()));
        Assert.Equal(HttpStatusCode.BadRequest, (await CallAsync(HttpMethod.Get, $"{Url}?role=root", admin)).Status);
        Assert.DoesNotContain("password", (await CallAsync(HttpMethod.Get, Url, admin)).Body.ToString(), StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task ArbitrosActivosConDatosMinimos()
    {
        var admin = await TokenAsync(Role.Admin);
        await CallAsync(HttpMethod.Post, Url, admin, NewUser("b@test.cl", ["arbitro"], name: "Beto"));
        await CallAsync(HttpMethod.Post, Url, admin, NewUser("a@test.cl", ["arbitro", "organizador"], name: "Álvaro"));
        await CallAsync(HttpMethod.Post, Url, admin, NewUser("c@test.cl", ["arbitro"], active: false, name: "Carla"));
        await CallAsync(HttpMethod.Post, Url, admin, NewUser("d@test.cl", ["organizador"], name: "Dani"));

        var (status, list) = await CallAsync(HttpMethod.Get, $"{Url}/referees", await TokenAsync(Role.Organizador));
        Assert.Equal(HttpStatusCode.OK, status);
        Assert.Equal(["Álvaro", "Beto"], list.EnumerateArray().Select(r => r.GetProperty("name").GetString()));
        Assert.All(list.EnumerateArray(), r => Assert.Equal(["id", "name"], r.EnumerateObject().Select(p => p.Name)));
        foreach (var role in new[] { Role.Delegado, Role.Arbitro, Role.Publico })
            Assert.Equal(HttpStatusCode.Forbidden, (await CallAsync(HttpMethod.Get, $"{Url}/referees", await TokenAsync(role, role == Role.Delegado ? Guid.NewGuid() : null))).Status);
        Assert.Equal(HttpStatusCode.Unauthorized, (await CallAsync(HttpMethod.Get, $"{Url}/referees", null)).Status);
    }

    [Fact]
    public async Task PerfilPropioSinCambiarRolesNiCorreo()
    {
        var (draft, published) = await Api.WithDbAsync(async db =>
        {
            var season = new Season { Name = "T", StartDate = new(2026, 1, 1), EndDate = new(2026, 12, 31) };
            var d = new Tournament { Name = "Secreto", Season = season, Format = TournamentFormat.Liga, Status = TournamentStatus.Borrador, StartDate = season.StartDate, EndDate = season.EndDate };
            var p = new Tournament { Name = "Liga", Season = season, Format = TournamentFormat.Liga, Status = TournamentStatus.EnCurso, StartDate = season.StartDate, EndDate = season.EndDate };
            db.AddRange(d, p);
            await db.SaveChangesAsync();
            return (d.Id, p.Id);
        });
        var team = await TeamAsync();
        var token = await TokenAsync(Role.Delegado, team);
        var before = await MeAsync(token);
        var v = $"\"{before.GetProperty("version").GetString()}\"";

        var (status, profile) = await CallAsync(HttpMethod.Put, "/api/v1/me/profile", token, new { name = "  Nuevo Nombre ", preferences = new { defaultTournamentId = published } }, v);
        Assert.Equal(HttpStatusCode.OK, status);
        Assert.Equal(("Nuevo Nombre", published, before.GetProperty("email").GetString(), team), (profile.GetProperty("name").GetString(),
            profile.GetProperty("preferences").GetProperty("defaultTournamentId").GetGuid(), profile.GetProperty("email").GetString(), profile.GetProperty("teamId").GetGuid()));
        Assert.Equal(["delegado"], profile.GetProperty("roles").EnumerateArray().Select(r => r.GetString()));
        Assert.Equal(HttpStatusCode.Conflict, (await CallAsync(HttpMethod.Put, "/api/v1/me/profile", token, new { name = "X", preferences = new { } }, v)).Status);

        async Task Bad(object body)
        {
            Assert.Equal(HttpStatusCode.BadRequest, (await CallAsync(HttpMethod.Put, "/api/v1/me/profile", token, body)).Status);
        }
        await Bad(new { name = "X", preferences = new { defaultTournamentId = draft } }); // borrador: no visible para el delegado
        await Bad(new { name = "X", preferences = new { defaultTournamentId = Guid.NewGuid() } });
        await Bad(new { name = "", preferences = new { } });
        await Bad(new { name = "X", photoUrl = "https://example.com/a.png", preferences = new { } });
        await Bad(new { name = "X", roles = AdminRole, preferences = new { } });
        await Bad(new { name = "X", email = "otro@test.cl", preferences = new { } });
        await Bad(new { name = "X", teamId = Guid.NewGuid(), preferences = new { } });
        Assert.Equal(["delegado"], (await MeAsync(token)).GetProperty("roles").EnumerateArray().Select(r => r.GetString()));

        // Quitar la preferencia; el staff sí puede elegir un borrador.
        var (_, cleared) = await CallAsync(HttpMethod.Put, "/api/v1/me/profile", token, new { name = "X", preferences = new { } });
        Assert.False(cleared.GetProperty("preferences").TryGetProperty("defaultTournamentId", out _));
        Assert.Equal(HttpStatusCode.OK, (await CallAsync(HttpMethod.Put, "/api/v1/me/profile", await TokenAsync(Role.Organizador), new { name = "Org", preferences = new { defaultTournamentId = draft } })).Status);
        Assert.Equal(HttpStatusCode.Unauthorized, (await CallAsync(HttpMethod.Put, "/api/v1/me/profile", null, new { name = "X", preferences = new { } })).Status);
    }
}
