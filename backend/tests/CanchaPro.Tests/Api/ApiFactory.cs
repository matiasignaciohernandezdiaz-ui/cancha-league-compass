using System.Collections.Concurrent;
using System.Security.Cryptography;
using CanchaPro.Domain;
using CanchaPro.Domain.Entities;
using CanchaPro.Infrastructure.Persistence;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace CanchaPro.Tests.Api;

/// <summary>
/// API en memoria para pruebas. Usa SQLite en memoria (no toca ninguna base de SQL Server),
/// una clave JWT aleatoria por instancia y captura los logs para comprobar que no filtran secretos.
/// </summary>
public class ApiFactory : WebApplicationFactory<Program>
{
    public const string AllowedOrigin = "http://localhost:8080";
    /// <summary>Dominio reservado para pruebas (.test): no es un dominio real.</summary>
    public const string InvitationUrl = "https://app.test/invitacion";
    public string JwtKey { get; } = Convert.ToBase64String(RandomNumberGenerator.GetBytes(32));
    public ConcurrentQueue<string> Logs { get; } = new();
    private readonly SqliteConnection _sqlite = new("Data Source=:memory:");
    private readonly Dictionary<string, string?> _settings;

    public ApiFactory()
    {
        _settings = new()
        {
            ["ConnectionStrings:CanchaPro"] = "Server=no-usada;Database=no-usada",
            ["Cors:AllowedOrigins:0"] = AllowedOrigin,
            ["RateLimiting:PermitsPerMinute"] = "1000",
            ["RateLimiting:AuthPermitsPerMinute"] = "1000",
            ["Jwt:SigningKey"] = JwtKey,
            ["Invitations:AcceptUrl"] = InvitationUrl,
        };
        _sqlite.Open();
    }

    public ApiFactory With(string key, string? value)
    {
        _settings[key] = value;
        return this;
    }

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Testing");
        foreach (var (k, v) in _settings) builder.UseSetting(k, v);
        builder.ConfigureTestServices(services =>
        {
            services.RemoveAll<DbContextOptions<CanchaProDbContext>>();
            services.RemoveAll<IDbContextOptionsConfiguration<CanchaProDbContext>>();
            services.AddDbContext<CanchaProDbContext>(o => o.UseSqlite(_sqlite));
            services.AddLogging(l => l.AddProvider(new CaptureProvider(Logs)).SetMinimumLevel(LogLevel.Trace));
        });
    }

    protected override IHost CreateHost(IHostBuilder builder)
    {
        var host = base.CreateHost(builder);
        using var scope = host.Services.CreateScope();
        scope.ServiceProvider.GetRequiredService<CanchaProDbContext>().Database.EnsureCreated();
        return host;
    }

    /// <summary>Crea un usuario con contraseña (hash real) y roles.</summary>
    public async Task<User> SeedUserAsync(string email, string password, Role[] roles, bool active = true, Guid? teamId = null)
    {
        using var scope = Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<CanchaProDbContext>();
        var hasher = scope.ServiceProvider.GetRequiredService<IPasswordHasher<User>>();
        if (teamId is not null && !await db.Teams.AnyAsync(t => t.Id == teamId))
            db.Teams.Add(new Team { Id = teamId.Value, Name = "Equipo " + teamId.Value.ToString("N")[..6], Short = "EQU", Color = "#000" });
        var user = new User { Name = "Usuario " + email[..3], Email = email, Active = active, TeamId = teamId };
        user.PasswordHash = hasher.HashPassword(user, password);
        foreach (var r in roles) user.Roles.Add(new UserRole { Role = r });
        db.Users.Add(user);
        await db.SaveChangesAsync();
        return user;
    }

    public async Task<T> WithDbAsync<T>(Func<CanchaProDbContext, Task<T>> work)
    {
        using var scope = Services.CreateScope();
        return await work(scope.ServiceProvider.GetRequiredService<CanchaProDbContext>());
    }

    protected override void Dispose(bool disposing)
    {
        base.Dispose(disposing);
        if (disposing) _sqlite.Dispose();
    }

    private sealed class CaptureProvider(ConcurrentQueue<string> sink) : ILoggerProvider
    {
        public ILogger CreateLogger(string categoryName) => new Capture(sink);
        public void Dispose() { }

        private sealed class Capture(ConcurrentQueue<string> sink) : ILogger
        {
            public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;
            public bool IsEnabled(LogLevel logLevel) => true;
            public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter) =>
                sink.Enqueue(formatter(state, exception) + " " + exception);
        }
    }
}
