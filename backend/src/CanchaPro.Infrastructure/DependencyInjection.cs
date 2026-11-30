using CanchaPro.Application;
using CanchaPro.Application.Auth;
using CanchaPro.Domain.Entities;
using CanchaPro.Infrastructure.Auth;
using CanchaPro.Infrastructure.Persistence;
using CanchaPro.Infrastructure.Seasons;
using CanchaPro.Application.Seasons;
using CanchaPro.Application.Teams;
using CanchaPro.Infrastructure.Teams;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace CanchaPro.Infrastructure;

public static class DependencyInjection
{
    public const string ConnectionName = "CanchaPro";

    /// <summary>
    /// Registra EF Core con SQL Server. La cadena se lee de configuración externa
    /// (user-secrets en desarrollo, variable de entorno ConnectionStrings__CanchaPro en otros entornos).
    /// </summary>
    public static IServiceCollection AddInfrastructure(this IServiceCollection services, IConfiguration config)
    {
        var configured = config.GetConnectionString(ConnectionName);
        var connection = !string.IsNullOrWhiteSpace(configured) ? configured : throw new InvalidOperationException(
                $"Falta la cadena de conexión 'ConnectionStrings:{ConnectionName}'. " +
                "Configúrala con 'dotnet user-secrets' o con la variable de entorno ConnectionStrings__CanchaPro " +
                "(ver README.md).");

        services.AddDbContext<CanchaProDbContext>(o =>
            o.UseSqlServer(connection, sql => sql.EnableRetryOnFailure(3)));
        services.AddSingleton<IClock, SantiagoClock>();

        // Autenticación: solo el hasher de Identity (PBKDF2-HMAC-SHA512, 100.000 iteraciones, sal aleatoria).
        services.AddOptions<AuthOptions>().Bind(config.GetSection(AuthOptions.Section)).ValidateOnStart()
            .Validate(o => o.AccessTokenMinutes is >= 1 and <= 60, "Auth:AccessTokenMinutes debe estar entre 1 y 60.")
            .Validate(o => o.RefreshTokenDays is >= 1 && o.SessionMaxDays >= o.RefreshTokenDays, "Auth: duraciones de sesión no válidas.")
            .Validate(o => o.MaxFailedAttempts is >= 3 and <= 10 && o.LockoutMinutes >= 1, "Auth: parámetros de bloqueo no válidos.")
            .Validate(o => o.InvitationHours is >= 1 and <= 720, "Auth:InvitationHours debe estar entre 1 y 720.");
        services.AddOptions<InvitationOptions>().Bind(config.GetSection(InvitationOptions.Section)).ValidateOnStart()
            .Validate(o => string.IsNullOrEmpty(o.AcceptUrl) || InvitationOptions.IsValidAcceptUrl(o.AcceptUrl),
                "Invitations:AcceptUrl debe ser una URL absoluta HTTPS (HTTP solo en localhost), sin consulta ni fragmento.");
        services.AddScoped<IInvitationService, InvitationService>();
        services.AddSingleton<IPasswordHasher<User>, PasswordHasher<User>>();
        services.AddScoped<IAuthService, AuthService>();
        services.AddScoped<AdminBootstrapper>();
        services.AddScoped<ISeasonService, SeasonService>();
        services.AddScoped<ITeamService, TeamService>();
        services.AddScoped<Application.Players.IPlayerService, Players.PlayerService>();
        services.AddScoped<Application.Tournaments.ITournamentService, Tournaments.TournamentService>();
        services.AddScoped<Application.Matches.IMatchService, Matches.MatchService>();
        services.AddScoped<Application.Statistics.IStatisticsService, Statistics.StatisticsService>();
        services.AddScoped<Application.Notifications.INotificationService, Notifications.NotificationService>();
        services.AddScoped<Application.Users.IUserService, Users.UserService>();
        services.AddScoped<Application.Discipline.IDisciplineService, Discipline.DisciplineService>();
        services.AddSingleton<Application.Images.IImageProcessor, Images.SkiaImageProcessor>();
        services.AddMemoryCache();
        services.AddScoped<Common.AccessDenials>();
        return services;
    }
}

/// <summary>Reloj del sistema con la fecha de la liga en America/Santiago.</summary>
internal sealed class SantiagoClock : IClock
{
    private static readonly TimeZoneInfo Zone = TimeZoneInfo.FindSystemTimeZoneById("America/Santiago");
    public DateTimeOffset UtcNow => DateTimeOffset.UtcNow;
    public DateOnly Today => DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(UtcNow, Zone).DateTime);
}
