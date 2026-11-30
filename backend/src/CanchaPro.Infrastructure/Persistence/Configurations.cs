using CanchaPro.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace CanchaPro.Infrastructure.Persistence;

// Configuración de tablas y relaciones.
// Borrados: SQL Server no admite varias rutas de cascada (p. ej. Match → Home/Away Team), así que
// las relaciones entre agregados son RESTRICT y las cascadas (eliminar equipo o torneo)
// las ejecutarán los casos de uso dentro de una transacción. Solo los hijos exclusivos usan CASCADE.

/// <summary>
/// Unicidad de nombres sobre NameKey en BIN2: un índice sobre Name con Modern_Spanish_CI_AS distingue
/// tildes e iguala ß/ss y anchos, a diferencia de Text.Normalize.
/// </summary>
internal static class NameKeys
{
    public const int MaxLength = 200;
    public const string Teams = "UX_Teams_NameKey";
    public const string Seasons = "UX_Seasons_NameKey";
    public const string Tournaments = "UX_Tournaments_SeasonId_NameKey";
}

internal static class Lengths
{
    public const int Url = 500;
}

internal sealed class TeamConfig : IEntityTypeConfiguration<Team>
{
    public void Configure(EntityTypeBuilder<Team> b)
    {
        b.Property(x => x.Name).HasMaxLength(40);
        b.Property(x => x.NameKey).HasMaxLength(NameKeys.MaxLength);
        b.HasIndex(x => x.NameKey).IsUnique().HasDatabaseName(NameKeys.Teams);
        b.Property(x => x.Short).HasMaxLength(3).IsFixedLength();
        b.Property(x => x.Coach).HasMaxLength(60);
        b.Property(x => x.Description).HasMaxLength(500);
        b.Property(x => x.Color).HasMaxLength(40);
        b.Property(x => x.CrestUrl).HasMaxLength(Lengths.Url);
        b.Property(x => x.Version).IsRowVersion();
    }
}

internal static class ImageColumns
{
    public const int MaxBytes = 512 * 1024; // respaldo; la aplicación normaliza a mucho menos

    public static void Configure<T>(EntityTypeBuilder<T> b) where T : StoredImage
    {
        b.Property(x => x.Content).HasMaxLength(MaxBytes);
        b.Property(x => x.ContentType).HasMaxLength(30);
        b.Property(x => x.Hash).HasMaxLength(32);
        b.ToTable(t => t.HasCheckConstraint($"CK_{typeof(T).Name}s_Size", "[Width] BETWEEN 1 AND 4096 AND [Height] BETWEEN 1 AND 4096"));
    }
}

internal sealed class TeamCrestConfig : IEntityTypeConfiguration<TeamCrest>
{
    public void Configure(EntityTypeBuilder<TeamCrest> b)
    {
        b.HasKey(x => x.TeamId);
        ImageColumns.Configure(b);
        b.HasOne<Team>().WithOne().HasForeignKey<TeamCrest>(x => x.TeamId).OnDelete(DeleteBehavior.Cascade);
    }
}

internal sealed class PlayerPhotoConfig : IEntityTypeConfiguration<PlayerPhoto>
{
    public void Configure(EntityTypeBuilder<PlayerPhoto> b)
    {
        b.HasKey(x => x.PlayerId);
        ImageColumns.Configure(b);
        b.HasOne<Player>().WithOne().HasForeignKey<PlayerPhoto>(x => x.PlayerId).OnDelete(DeleteBehavior.Cascade);
    }
}

internal sealed class UserPhotoConfig : IEntityTypeConfiguration<UserPhoto>
{
    public void Configure(EntityTypeBuilder<UserPhoto> b)
    {
        b.HasKey(x => x.UserId);
        ImageColumns.Configure(b);
        b.HasOne<User>().WithOne().HasForeignKey<UserPhoto>(x => x.UserId).OnDelete(DeleteBehavior.Cascade);
    }
}

internal sealed class PlayerConfig : IEntityTypeConfiguration<Player>
{
    public void Configure(EntityTypeBuilder<Player> b)
    {
        b.Property(x => x.FirstName).HasMaxLength(40);
        b.Property(x => x.LastName).HasMaxLength(40);
        b.Property(x => x.Nationality).HasMaxLength(40);
        b.Property(x => x.PhotoUrl).HasMaxLength(Lengths.Url);
        b.HasIndex(x => new { x.TeamId, x.Number }).IsUnique(); // dorsal único por equipo
        b.HasOne(x => x.Team).WithMany(t => t.Players).HasForeignKey(x => x.TeamId).OnDelete(DeleteBehavior.Restrict);
        b.ToTable(t => t.HasCheckConstraint("CK_Players_Number", "[Number] BETWEEN 1 AND 99"));
        b.Property(x => x.Version).IsRowVersion();
    }
}

internal sealed class SeasonConfig : IEntityTypeConfiguration<Season>
{
    public void Configure(EntityTypeBuilder<Season> b)
    {
        b.Property(x => x.Name).HasMaxLength(40);
        b.Property(x => x.NameKey).HasMaxLength(NameKeys.MaxLength);
        b.HasIndex(x => x.NameKey).IsUnique().HasDatabaseName(NameKeys.Seasons);
        b.ToTable(t => t.HasCheckConstraint("CK_Seasons_Dates", "[EndDate] >= [StartDate]"));
        b.Property(x => x.Version).IsRowVersion();
    }
}

internal sealed class TournamentConfig : IEntityTypeConfiguration<Tournament>
{
    public void Configure(EntityTypeBuilder<Tournament> b)
    {
        b.Property(x => x.Name).HasMaxLength(60);
        b.Property(x => x.NameKey).HasMaxLength(NameKeys.MaxLength);
        b.HasIndex(x => new { x.SeasonId, x.NameKey }).IsUnique().HasDatabaseName(NameKeys.Tournaments);
        b.Property(x => x.Description).HasMaxLength(500);
        b.HasOne(x => x.Season).WithMany(s => s.Tournaments).HasForeignKey(x => x.SeasonId).OnDelete(DeleteBehavior.Restrict);
        b.ToTable(t => t.HasCheckConstraint("CK_Tournaments_Dates", "[EndDate] >= [StartDate]"));
        b.Property(x => x.Version).IsRowVersion();
    }
}

internal sealed class TournamentTeamConfig : IEntityTypeConfiguration<TournamentTeam>
{
    public void Configure(EntityTypeBuilder<TournamentTeam> b)
    {
        b.HasKey(x => new { x.TournamentId, x.TeamId });
        b.HasIndex(x => new { x.TournamentId, x.EnrollOrder }).IsUnique();
        b.HasIndex(x => new { x.TournamentId, x.GroupIndex, x.GroupPosition }).IsUnique().HasFilter("[GroupIndex] IS NOT NULL");
        b.ToTable(t =>
        {
            t.HasCheckConstraint("CK_TournamentTeams_Group",
                // IS NOT NULL explícito: en SQL "x BETWEEN … AND NULL" da NULL y un CHECK solo rechaza FALSE.
                "([GroupIndex] IS NULL AND [GroupPosition] IS NULL) OR " +
                "([GroupIndex] IS NOT NULL AND [GroupPosition] IS NOT NULL AND [GroupIndex] BETWEEN 0 AND 7 AND [GroupPosition] BETWEEN 0 AND 63)");
            t.HasCheckConstraint("CK_TournamentTeams_EnrollOrder", "[EnrollOrder] >= 0");
        });
        b.HasOne(x => x.Tournament).WithMany(t => t.Teams).HasForeignKey(x => x.TournamentId).OnDelete(DeleteBehavior.Cascade);
        b.HasOne(x => x.Team).WithMany().HasForeignKey(x => x.TeamId).OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class MatchConfig : IEntityTypeConfiguration<Match>
{
    public void Configure(EntityTypeBuilder<Match> b)
    {
        b.Property(x => x.Venue).HasMaxLength(80);
        b.Property(x => x.Notes).HasMaxLength(500);
        b.HasOne(x => x.Tournament).WithMany(t => t.Matches).HasForeignKey(x => x.TournamentId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne(x => x.Home).WithMany().HasForeignKey(x => x.HomeId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne(x => x.Away).WithMany().HasForeignKey(x => x.AwayId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne(x => x.Referee).WithMany().HasForeignKey(x => x.RefereeId).OnDelete(DeleteBehavior.Restrict);
        b.HasIndex(x => new { x.TournamentId, x.Date });
        b.HasIndex(x => new { x.TournamentId, x.Round, x.BracketSlot }).IsUnique().HasFilter("[BracketSlot] IS NOT NULL");
        b.ToTable(t =>
        {
            t.HasCheckConstraint("CK_Matches_Teams", "[HomeId] <> [AwayId]");
            t.HasCheckConstraint("CK_Matches_BracketSlot",
                "([Stage] = 'eliminatoria' AND [BracketSlot] IS NOT NULL AND [BracketSlot] >= 0) OR ([Stage] <> 'eliminatoria' AND [BracketSlot] IS NULL)");
        });
        b.Property(x => x.Version).IsRowVersion();
    }
}

internal sealed class MatchSquadConfig : IEntityTypeConfiguration<MatchSquadEntry>
{
    public void Configure(EntityTypeBuilder<MatchSquadEntry> b)
    {
        b.ToTable("MatchSquads");
        b.HasKey(x => new { x.MatchId, x.PlayerId });
        b.HasOne(x => x.Match).WithMany(m => m.Squads).HasForeignKey(x => x.MatchId).OnDelete(DeleteBehavior.Cascade);
        b.HasOne(x => x.Player).WithMany().HasForeignKey(x => x.PlayerId).OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class MatchEventConfig : IEntityTypeConfiguration<MatchEvent>
{
    public void Configure(EntityTypeBuilder<MatchEvent> b)
    {
        b.HasOne(x => x.Match).WithMany(m => m.Events).HasForeignKey(x => x.MatchId).OnDelete(DeleteBehavior.Cascade);
        b.HasOne<Team>().WithMany().HasForeignKey(x => x.TeamId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<Player>().WithMany().HasForeignKey(x => x.PlayerId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<Player>().WithMany().HasForeignKey(x => x.AssistPlayerId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<Player>().WithMany().HasForeignKey(x => x.PlayerInId).OnDelete(DeleteBehavior.Restrict);
        b.ToTable(t => t.HasCheckConstraint("CK_MatchEvents_Minute", "[Minute] BETWEEN 0 AND 130"));
        b.Property(x => x.CreatedAt).Metadata.SetAfterSaveBehavior(Microsoft.EntityFrameworkCore.Metadata.PropertySaveBehavior.Throw);
        b.HasIndex(x => new { x.MatchId, x.Minute, x.CreatedAt });
    }
}

internal sealed class SanctionConfig : IEntityTypeConfiguration<Sanction>
{
    public void Configure(EntityTypeBuilder<Sanction> b)
    {
        b.Property(x => x.Reason).HasMaxLength(120);
        b.HasOne(x => x.Player).WithMany().HasForeignKey(x => x.PlayerId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<Team>().WithMany().HasForeignKey(x => x.TeamId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne(x => x.Tournament).WithMany().HasForeignKey(x => x.TournamentId).OnDelete(DeleteBehavior.Restrict);
        b.ToTable(t => t.HasCheckConstraint("CK_Sanctions_Matches", "[Matches] BETWEEN 1 AND 20"));
        b.Property(x => x.Version).IsRowVersion();
    }
}

internal sealed class FineConfig : IEntityTypeConfiguration<Fine>
{
    public void Configure(EntityTypeBuilder<Fine> b)
    {
        b.Property(x => x.Reason).HasMaxLength(120);
        b.HasOne(x => x.Player).WithMany().HasForeignKey(x => x.PlayerId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne(x => x.Team).WithMany().HasForeignKey(x => x.TeamId).OnDelete(DeleteBehavior.Restrict);
        b.ToTable(t =>
        {
            // Exactamente un destinatario: jugador o equipo.
            t.HasCheckConstraint("CK_Fines_Target",
                "([PlayerId] IS NOT NULL AND [TeamId] IS NULL) OR ([PlayerId] IS NULL AND [TeamId] IS NOT NULL)");
            t.HasCheckConstraint("CK_Fines_Amount", "[Amount] BETWEEN 1 AND 10000000");
        });
        b.Property(x => x.Version).IsRowVersion();
    }
}

internal sealed class UserConfig : IEntityTypeConfiguration<User>
{
    public void Configure(EntityTypeBuilder<User> b)
    {
        b.Property(x => x.Name).HasMaxLength(60);
        b.Property(x => x.Email).HasMaxLength(120);
        b.HasIndex(x => x.Email).IsUnique();
        b.Property(x => x.PhotoUrl).HasMaxLength(Lengths.Url);
        // Si se elimina el equipo, el delegado queda sin equipo (lo hace el caso de uso; aquí RESTRICT).
        b.HasOne(x => x.Team).WithMany().HasForeignKey(x => x.TeamId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<Tournament>().WithMany().HasForeignKey(x => x.DefaultTournamentId).OnDelete(DeleteBehavior.Restrict);
        b.Property(x => x.PasswordHash).HasMaxLength(256);
        b.Property(x => x.SecurityStamp).HasMaxLength(64);
        b.Property(x => x.Version).IsRowVersion();
    }
}

internal sealed class RefreshTokenConfig : IEntityTypeConfiguration<RefreshToken>
{
    public void Configure(EntityTypeBuilder<RefreshToken> b)
    {
        b.Property(x => x.TokenHash).HasMaxLength(64).IsFixedLength();
        b.HasIndex(x => x.TokenHash).IsUnique();
        b.Property(x => x.CsrfHash).HasMaxLength(64).IsFixedLength();
        b.Property(x => x.RevokedReason).HasMaxLength(40);
        b.HasIndex(x => x.FamilyId);
        b.HasIndex(x => x.UserId);
        b.HasOne(x => x.User).WithMany().HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.Cascade);
    }
}

internal sealed class UserInvitationConfig : IEntityTypeConfiguration<UserInvitation>
{
    public void Configure(EntityTypeBuilder<UserInvitation> b)
    {
        b.Property(x => x.TokenHash).HasMaxLength(64).IsFixedLength();
        b.HasIndex(x => x.TokenHash).IsUnique();
        b.HasIndex(x => x.UserId);
        b.HasOne(x => x.User).WithMany().HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.Cascade);
        b.ToTable(t => t.HasCheckConstraint("CK_UserInvitations_Expiry", "[ExpiresAt] > [CreatedAt]"));
    }
}

internal sealed class AuditLogConfig : IEntityTypeConfiguration<AuditLog>
{
    public void Configure(EntityTypeBuilder<AuditLog> b)
    {
        b.Property(x => x.Action).HasMaxLength(60);
        b.Property(x => x.Outcome).HasMaxLength(20);
        b.Property(x => x.IpAddress).HasMaxLength(45); // IPv6
        b.Property(x => x.Details).HasMaxLength(200);
        b.HasIndex(x => x.OccurredAt);
        b.HasIndex(x => new { x.UserId, x.OccurredAt });
        // Sin FK a Users: la auditoría se conserva aunque cambien los usuarios y admite eventos anónimos.
    }
}

internal sealed class UserRoleConfig : IEntityTypeConfiguration<UserRole>
{
    public void Configure(EntityTypeBuilder<UserRole> b)
    {
        b.HasKey(x => new { x.UserId, x.Role });
        b.HasOne(x => x.User).WithMany(u => u.Roles).HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.Cascade);
    }
}

internal sealed class NotificationReadConfig : IEntityTypeConfiguration<NotificationRead>
{
    public void Configure(EntityTypeBuilder<NotificationRead> b)
    {
        b.HasKey(x => new { x.UserId, x.NotificationId });
        b.Property(x => x.NotificationId).HasMaxLength(80);
        b.HasOne<User>().WithMany().HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.Cascade);
    }
}
