using CanchaPro.Domain;
using CanchaPro.Domain.Entities;
using Microsoft.EntityFrameworkCore;

namespace CanchaPro.Infrastructure.Persistence;

public sealed class CanchaProDbContext(DbContextOptions<CanchaProDbContext> options) : DbContext(options)
{
    public DbSet<Team> Teams => Set<Team>();
    public DbSet<Player> Players => Set<Player>();
    public DbSet<Season> Seasons => Set<Season>();
    public DbSet<Tournament> Tournaments => Set<Tournament>();
    public DbSet<TournamentTeam> TournamentTeams => Set<TournamentTeam>();
    public DbSet<Match> Matches => Set<Match>();
    public DbSet<MatchSquadEntry> MatchSquads => Set<MatchSquadEntry>();
    public DbSet<MatchEvent> MatchEvents => Set<MatchEvent>();
    public DbSet<Sanction> Sanctions => Set<Sanction>();
    public DbSet<Fine> Fines => Set<Fine>();
    public DbSet<User> Users => Set<User>();
    public DbSet<UserRole> UserRoles => Set<UserRole>();
    public DbSet<NotificationRead> NotificationReads => Set<NotificationRead>();
    public DbSet<RefreshToken> RefreshTokens => Set<RefreshToken>();
    public DbSet<UserInvitation> UserInvitations => Set<UserInvitation>();
    public DbSet<UserPhoto> UserPhotos => Set<UserPhoto>();
    public DbSet<AuditLog> AuditLogs => Set<AuditLog>();
    public DbSet<TeamCrest> TeamCrests => Set<TeamCrest>();
    public DbSet<PlayerPhoto> PlayerPhotos => Set<PlayerPhoto>();

    public const string NameKeyCollation = "Latin1_General_100_BIN2";

    // Aquí y no en AddDbContext, para que aplique con cualquier configuración de opciones.
    protected override void OnConfiguring(DbContextOptionsBuilder optionsBuilder) =>
        optionsBuilder.AddInterceptors(NameKeyInterceptor.Instance)
            .ReplaceService<Microsoft.EntityFrameworkCore.Infrastructure.IModelCacheKeyFactory, ProviderModelCacheKeyFactory>();

    /// <summary>El modelo depende del proveedor, así que se cachea por proveedor.</summary>
    private sealed class ProviderModelCacheKeyFactory : Microsoft.EntityFrameworkCore.Infrastructure.IModelCacheKeyFactory
    {
        public object Create(DbContext context, bool designTime) => (context.GetType(), context.Database.ProviderName, designTime);
    }

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(CanchaProDbContext).Assembly);

        // SQLite ya compara en binario y no conoce esa collation.
        if (!IsSqlite)
            foreach (var p in modelBuilder.Model.GetEntityTypes().SelectMany(e => e.GetProperties())
                         .Where(p => p.Name == nameof(Domain.Common.INamedEntity.NameKey)))
                p.SetCollation(NameKeyCollation);

        // SQLite (pruebas) no genera rowversion: la versión la asigna SaveChangesAsync en cada guardado.
        if (IsSqlite)
            foreach (var p in modelBuilder.Model.GetEntityTypes().SelectMany(e => e.GetProperties())
                         .Where(p => p.Name == nameof(Domain.Common.VersionedEntity.Version)))
                p.ValueGenerated = Microsoft.EntityFrameworkCore.Metadata.ValueGenerated.Never;
    }

    private bool IsSqlite => Database.ProviderName == "Microsoft.EntityFrameworkCore.Sqlite";

    public override Task<int> SaveChangesAsync(bool acceptAllChangesOnSuccess, CancellationToken cancellationToken = default)
    {
        if (IsSqlite)
            foreach (var e in ChangeTracker.Entries<Domain.Common.VersionedEntity>()
                         .Where(e => e.State is EntityState.Added or EntityState.Modified))
                e.Entity.Version = System.Security.Cryptography.RandomNumberGenerator.GetBytes(8);
        return base.SaveChangesAsync(acceptAllChangesOnSuccess, cancellationToken);
    }

    protected override void ConfigureConventions(ModelConfigurationBuilder configurationBuilder)
    {
        var b = configurationBuilder;
        // Enum como texto kebab-case (mismos valores que el JSON).
        b.Properties<TeamStatus>().HaveConversion<KebabCaseEnumConverter<TeamStatus>>().HaveMaxLength(20);
        b.Properties<Position>().HaveConversion<KebabCaseEnumConverter<Position>>().HaveMaxLength(10);
        b.Properties<PlayerStatus>().HaveConversion<KebabCaseEnumConverter<PlayerStatus>>().HaveMaxLength(20);
        b.Properties<SeasonStatus>().HaveConversion<KebabCaseEnumConverter<SeasonStatus>>().HaveMaxLength(20);
        b.Properties<TournamentStatus>().HaveConversion<KebabCaseEnumConverter<TournamentStatus>>().HaveMaxLength(20);
        b.Properties<TournamentFormat>().HaveConversion<KebabCaseEnumConverter<TournamentFormat>>().HaveMaxLength(20);
        b.Properties<MatchStatus>().HaveConversion<KebabCaseEnumConverter<MatchStatus>>().HaveMaxLength(20);
        b.Properties<MatchStage>().HaveConversion<KebabCaseEnumConverter<MatchStage>>().HaveMaxLength(20);
        b.Properties<MatchSide>().HaveConversion<KebabCaseEnumConverter<MatchSide>>().HaveMaxLength(10);
        b.Properties<MatchEventType>().HaveConversion<KebabCaseEnumConverter<MatchEventType>>().HaveMaxLength(20);
        b.Properties<FineStatus>().HaveConversion<KebabCaseEnumConverter<FineStatus>>().HaveMaxLength(20);
        b.Properties<Role>().HaveConversion<KebabCaseEnumConverter<Role>>().HaveMaxLength(20);
        // Por defecto, texto Unicode acotado.
        b.Properties<string>().HaveMaxLength(200);
    }
}
