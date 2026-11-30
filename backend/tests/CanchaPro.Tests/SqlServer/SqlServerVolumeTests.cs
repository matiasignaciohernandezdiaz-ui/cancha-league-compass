using System.Diagnostics;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text.Json;
using CanchaPro.Application.Tournaments;
using CanchaPro.Domain;
using CanchaPro.Domain.Entities;
using CanchaPro.Infrastructure.Persistence;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Xunit.Abstractions;

namespace CanchaPro.Tests.SqlServer;

/// <summary>
/// Volumen contra SQL Server real: tiempos acotados y mismos resultados que el cálculo completo, con órdenes
/// y paginación deterministas. Los tiempos medidos se escriben en la salida de la prueba.
/// </summary>
[Trait("Category", "SqlServer")]
public sealed class SqlServerVolumeTests(ITestOutputHelper output) : IDisposable
{
    private const string Pass = "Fútbol-Seguro-2026!";
    private static readonly TimeSpan Limit = TimeSpan.FromSeconds(5);
    private readonly SqlServerTestDatabase _db = new();
    private Factory? _api;
    private HttpClient? _client;

    public void Dispose()
    {
        _client?.Dispose();
        _api?.Dispose();
        _db.Dispose();
    }

    private sealed class Factory(string connection) : WebApplicationFactory<Program>
    {
        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            builder.UseEnvironment("Testing");
            builder.UseSetting("ConnectionStrings:CanchaPro", connection);
            builder.UseSetting("Cors:AllowedOrigins:0", "http://localhost:8080");
            builder.UseSetting("RateLimiting:PermitsPerMinute", "100000");
            builder.UseSetting("RateLimiting:AuthPermitsPerMinute", "10000");
            builder.UseSetting("Jwt:SigningKey", Convert.ToBase64String(RandomNumberGenerator.GetBytes(32)));
        }
    }

    private async Task<string> LoginAsync(string email)
    {
        using var login = await _client!.PostAsJsonAsync(new Uri("/api/v1/auth/login", UriKind.Relative), new { email, password = Pass });
        return JsonDocument.Parse(await login.Content.ReadAsStringAsync()).RootElement.GetProperty("accessToken").GetString()!;
    }

    private async Task<JsonElement> GetAsync(string url, string? token, string label)
    {
        using var req = new HttpRequestMessage(HttpMethod.Get, url);
        if (token is not null) req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        var clock = Stopwatch.StartNew();
        using var res = await _client!.SendAsync(req);
        var body = await res.Content.ReadAsStringAsync();
        clock.Stop();
        output.WriteLine($"{label,-40} {clock.ElapsedMilliseconds,6} ms");
        Assert.Equal(HttpStatusCode.OK, res.StatusCode);
        Assert.True(clock.Elapsed < Limit, $"{label}: {clock.Elapsed}");
        return JsonDocument.Parse(body).RootElement.Clone();
    }

    /// <summary>Mediana de 5 ejecuciones tras una de calentamiento (compilación de la consulta y caché del plan).</summary>
    private async Task MedianAsync(string url, string? token, string label)
    {
        await GetAsync(url, token, $"{label} (calentamiento)");
        var times = new List<long>();
        for (var i = 0; i < 5; i++)
        {
            using var req = new HttpRequestMessage(HttpMethod.Get, url);
            if (token is not null) req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
            var clock = Stopwatch.StartNew();
            using var res = await _client!.SendAsync(req);
            await res.Content.ReadAsStringAsync();
            times.Add(clock.ElapsedMilliseconds);
            Assert.Equal(HttpStatusCode.OK, res.StatusCode);
        }
        output.WriteLine($"MEDIANA {label,-32} {times.Order().ElementAt(2),6} ms");
    }

    private async Task<List<JsonElement>> AllPagesAsync(string url, string? token, string label)
    {
        var items = new List<JsonElement>();
        for (var page = 1; ; page++)
        {
            var r = await GetAsync($"{url}{(url.Contains('?', StringComparison.Ordinal) ? '&' : '?')}pageSize=100&page={page}", token, $"{label} p{page}");
            items.AddRange(r.GetProperty("items").EnumerateArray());
            if (items.Count >= r.GetProperty("total").GetInt32()) return items;
        }
    }

    [SqlServerFact]
    public async Task ListasPesadasConTiempoAcotadoYResultadosEquivalentes()
    {
        _db.Migrate();
        _api = new Factory(_db.ConnectionString);
        _client = _api.CreateClient(new() { BaseAddress = new Uri("https://localhost") });

        Guid delegateTeam;
        List<(Guid Id, DateOnly Date)> fines;
        List<(Guid Id, int Number)> players;
        var seed = Stopwatch.StartNew();
        using (var scope = _api.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<CanchaProDbContext>();
            var hasher = scope.ServiceProvider.GetRequiredService<IPasswordHasher<User>>();
            var season = new Season { Name = "Volumen", StartDate = new(2026, 1, 1), EndDate = new(2027, 12, 31) };
            var league = new Tournament { Name = "Liga grande", Season = season, Format = TournamentFormat.Liga, Status = TournamentStatus.EnCurso, StartDate = season.StartDate, EndDate = season.EndDate };
            var teams = Enumerable.Range(0, 30).Select(i => new Team { Name = $"Club {i:00}", Short = "CLB", Color = "#fff" }).ToList();
            db.AddRange(season, league);
            db.Teams.AddRange(teams);
            for (var i = 0; i < teams.Count; i++) league.Teams.Add(new TournamentTeam { TeamId = teams[i].Id, EnrollOrder = i });
            var rosters = teams.ToDictionary(t => t.Id, t => Enumerable.Range(1, 25).Select(n => new Player { FirstName = "Jugador", LastName = $"Núñez {n % 7}", TeamId = t.Id, Number = n }).ToList());
            db.Players.AddRange(rosters.Values.SelectMany(p => p));
            await db.SaveChangesAsync();

            var k = 0;
            foreach (var (home, away) in Fixtures.RoundRobin(teams.Select(t => t.Id).ToList()).SelectMany(r => r))
            {
                var m = new Match { TournamentId = league.Id, Stage = MatchStage.Liga, Round = 1, HomeId = home, AwayId = away, Date = new DateOnly(2026, 2, 1).AddDays(k / 5), Time = new(10 + k % 5, 0), Status = MatchStatus.Finalizado };
                db.Matches.Add(m);
                foreach (var team in new[] { home, away })
                {
                    db.MatchEvents.Add(new MatchEvent { Match = m, Type = MatchEventType.Amarilla, Minute = 20, TeamId = team, PlayerId = rosters[team][k % 4].Id, CreatedAt = DateTimeOffset.UtcNow });
                    if (k % 9 == 0) db.MatchEvents.Add(new MatchEvent { Match = m, Type = MatchEventType.Roja, Minute = 80, TeamId = team, PlayerId = rosters[team][5].Id, CreatedAt = DateTimeOffset.UtcNow });
                }
                k++;
            }
            delegateTeam = teams[3].Id;
            var fineList = Enumerable.Range(0, 300).Select(i => i % 2 == 0
                ? new Fine { TeamId = teams[i % 30].Id, Amount = 1000 + i, Reason = "x", Date = new DateOnly(2026, 6, 1).AddDays(i % 4) }
                : new Fine { PlayerId = rosters[teams[i % 30].Id][i % 25].Id, Amount = 1000 + i, Reason = "x", Date = new DateOnly(2026, 6, 1).AddDays(i % 4) }).ToList();
            db.Fines.AddRange(fineList);
            User NewUser(string email, Role role, Guid? team = null)
            {
                var u = new User { Name = $"Usuario {email[..4]}", Email = email, Active = true, TeamId = team };
                u.PasswordHash = hasher.HashPassword(u, Pass);
                u.Roles.Add(new UserRole { Role = role });
                return u;
            }
            db.Users.AddRange(NewUser("admin@test.cl", Role.Admin), NewUser("org@test.cl", Role.Organizador), NewUser("del@test.cl", Role.Delegado, delegateTeam));
            db.Users.AddRange(Enumerable.Range(0, 300).Select(i => new User { Name = $"Árbitro {i % 50}", Email = $"arb{i:000}@test.cl", Active = i % 7 != 0, Roles = [new UserRole { Role = Role.Arbitro }] }));
            await db.SaveChangesAsync();
            fines = fineList.Select(f => (f.Id, f.Date)).ToList();
            players = rosters.Values.SelectMany(p => p).Select(p => (p.Id, p.Number)).ToList();
            output.WriteLine($"Semilla: {teams.Count} equipos, {players.Count} jugadores, {k} partidos, {fines.Count} multas, 303 usuarios ({seed.ElapsedMilliseconds} ms)");
        }
        var admin = await LoginAsync("admin@test.cl");
        var org = await LoginAsync("org@test.cl");
        var del = await LoginAsync("del@test.cl");

        // Sanciones: las notificaciones del delegado coinciden con filtrar la lista completa.
        var sanctions = await AllPagesAsync("/api/v1/sanctions", null, "GET /sanctions");
        Assert.True(sanctions.Count > 100);
        var orgNotes = await GetAsync("/api/v1/me/notifications", org, "GET /me/notifications (organizador)");
        var delNotes = await GetAsync("/api/v1/me/notifications", del, "GET /me/notifications (delegado)");
        string[] Pending(Guid? team) => sanctions.Where(s => !s.GetProperty("completed").GetBoolean() && (team is null || s.GetProperty("teamId").GetGuid() == team))
            .Select(s => $"sancion:{s.GetProperty("id").GetString()}").Order(StringComparer.Ordinal).ToArray();
        string[] Notified(JsonElement list) => list.EnumerateArray().Select(n => n.GetProperty("id").GetString()!)
            .Where(id => id.StartsWith("sancion:", StringComparison.Ordinal)).Order(StringComparer.Ordinal).ToArray();
        Assert.Equal(Pending(null), Notified(orgNotes));
        Assert.Equal(Pending(delegateTeam), Notified(delNotes));

        // Multas: paginación completa en el orden determinista (fecha descendente, id como texto).
        var finePages = await AllPagesAsync("/api/v1/fines", org, "GET /fines (organizador)");
        Assert.Equal(fines.OrderByDescending(f => f.Date).ThenBy(f => f.Id.ToString().ToUpperInvariant(), StringComparer.Ordinal).Select(f => f.Id),
            finePages.Select(f => f.GetProperty("id").GetGuid()));

        // Jugadores: sin saltos ni repetidos con dorsales repetidos entre equipos.
        var byNumber = await AllPagesAsync("/api/v1/players?sort=number", null, "GET /players?sort=number");
        Assert.Equal(players.OrderBy(p => p.Number).ThenBy(p => p.Id).Select(p => p.Id), byNumber.Select(p => p.GetProperty("id").GetGuid()));
        var search = await GetAsync("/api/v1/players?q=NUNEZ%203&pageSize=100", null, "GET /players?q=");
        Assert.Equal(30 * 4, search.GetProperty("total").GetInt32()); // apellidos "Núñez 3": dorsales 3, 10, 17 y 24 de cada equipo

        var users = await AllPagesAsync("/api/v1/users", admin, "GET /users (admin)");
        Assert.Equal(303, users.Count);
        Assert.Equal(303, users.Select(u => u.GetProperty("id").GetGuid()).Distinct().Count());
        await GetAsync("/api/v1/users?q=arbitro%2010&active=true&pageSize=100", admin, "GET /users?q=&active=");
        await GetAsync("/api/v1/users/referees", org, "GET /users/referees");
        var teamsList = await GetAsync("/api/v1/teams", null, "GET /teams");
        Assert.Equal(30, teamsList.GetArrayLength());

        await MedianAsync("/api/v1/sanctions?pageSize=100", null, "GET /sanctions");
        await MedianAsync("/api/v1/me/notifications", org, "GET /me/notifications (org)");
        await MedianAsync("/api/v1/me/notifications", del, "GET /me/notifications (delegado)");
        await MedianAsync("/api/v1/fines?pageSize=100", org, "GET /fines");
        await MedianAsync("/api/v1/players?pageSize=100", null, "GET /players");
        await MedianAsync("/api/v1/users?pageSize=100", admin, "GET /users");
        await MedianAsync("/api/v1/teams", null, "GET /teams");
    }
}
