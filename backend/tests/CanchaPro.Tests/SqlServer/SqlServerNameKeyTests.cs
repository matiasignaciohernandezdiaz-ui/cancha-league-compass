using CanchaPro.Domain.Entities;
using CanchaPro.Infrastructure.Persistence;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;

namespace CanchaPro.Tests.SqlServer;

/// <summary>NameKey en SQL Server real: collation BIN2, índices, regla idéntica a la aplicación y guarda de la migración.</summary>
[Trait("Category", "SqlServer")]
public sealed class SqlServerNameKeyTests : IDisposable
{
    private readonly SqlServerTestDatabase _db = new();

    public void Dispose() => _db.Dispose();

    /// <summary>Violación (2601/2627) del índice indicado, como la detecta PersistenceExtensions.IsUniqueViolation.</summary>
    private static bool Violates(DbUpdateException ex, string index) =>
        ex.InnerException is SqlException { Number: 2601 or 2627 } s && s.Message.Contains($"'{index}'", StringComparison.Ordinal);

    private static Team T(string name) => new() { Name = name, Short = "ABC", Color = "#fff" };

    private static bool Saves(CanchaProDbContext db)
    {
        try
        {
            db.SaveChanges();
            return true;
        }
        catch (DbUpdateException ex) when (ex.InnerException is SqlException { Number: 2601 or 2627 })
        {
            return false;
        }
    }

    [SqlServerFact]
    public void EsquemaUsaBin2YReemplazaLosIndicesAntiguos()
    {
        _db.Migrate();
        foreach (var table in new[] { "Teams", "Seasons", "Tournaments" })
            Assert.Equal(CanchaProDbContext.NameKeyCollation,
                _db.Scalar<string>($"SELECT collation_name FROM sys.columns WHERE object_id = OBJECT_ID(N'{table}') AND name = N'NameKey'"));
        Assert.Equal(0, _db.Scalar<int>("SELECT COUNT(*) FROM sys.indexes WHERE name IN (N'IX_Teams_Name', N'IX_Seasons_Name')"));
        Assert.Equal(3, _db.Scalar<int>("SELECT COUNT(*) FROM sys.indexes WHERE is_unique = 1 AND name IN (N'UX_Teams_NameKey', N'UX_Seasons_NameKey', N'UX_Tournaments_SeasonId_NameKey')"));
        // La collation de la base no cambia: sigue siendo la del servidor (solo NameKey usa BIN2).
        Assert.Equal(_db.Scalar<string>("SELECT CONVERT(nvarchar(100), SERVERPROPERTY('Collation'))"),
            _db.Scalar<string>("SELECT CONVERT(nvarchar(100), DATABASEPROPERTYEX(DB_NAME(), 'Collation'))"));
        Assert.Equal(0, _db.Scalar<int>("SELECT COUNT(*) FROM sys.columns WHERE collation_name = N'Latin1_General_100_BIN2' AND name <> N'NameKey'"));
    }

    [SqlServerFact]
    public void LaBaseAplicaExactamenteLaReglaDeLaAplicacion()
    {
        _db.Migrate();
        // Equivalentes según la aplicación ⇒ la BD los rechaza (incluso sin pasar por los servicios).
        foreach (var (a, b) in new[] { ("Halcón", "halcon"), ("Peña", "PENA"), ("  Águilas ", "aguilas"), ("Halcón FC", "Halcón FC") })
        {
            using var db = _db.CreateContext();
            db.Teams.Add(T(a));
            Assert.True(Saves(db));
            using var db2 = _db.CreateContext();
            db2.Teams.Add(T(b));
            var ex = Assert.Throws<DbUpdateException>(() => db2.SaveChanges());
            Assert.True(Violates(ex, "UX_Teams_NameKey"));
        }
        // Distintos según la aplicación ⇒ la BD los acepta (con CI_AS ß=ss y los anchos se igualaban).
        foreach (var (a, b) in new[] { ("Straße", "Strasse"), ("Ｈawks", "Hawks"), ("Copa  A", "Copa A") })
        {
            using var db = _db.CreateContext();
            db.Teams.AddRange(T(a), T(b));
            Assert.True(Saves(db));
        }
    }

    [SqlServerFact]
    public void TorneoUnicoPorTemporadaEnLaBase()
    {
        _db.Migrate();
        using var db = _db.CreateContext();
        var s1 = new Season { Name = "S1", StartDate = new(2027, 1, 1), EndDate = new(2027, 12, 1) };
        var s2 = new Season { Name = "S2", StartDate = new(2027, 1, 1), EndDate = new(2027, 12, 1) };
        db.AddRange(s1, s2,
            new Tournament { Name = "Copa Peña", Season = s1, StartDate = new(2027, 1, 1), EndDate = new(2027, 2, 1) },
            new Tournament { Name = "copa pena", Season = s2, StartDate = new(2027, 1, 1), EndDate = new(2027, 2, 1) });
        Assert.True(Saves(db));
        db.Tournaments.Add(new Tournament { Name = "COPA PEÑA", SeasonId = s1.Id, StartDate = new(2027, 1, 1), EndDate = new(2027, 2, 1) });
        var ex = Assert.Throws<DbUpdateException>(() => db.SaveChanges());
        Assert.True(Violates(ex, "UX_Tournaments_SeasonId_NameKey"));
        Assert.False(Violates(ex, "UX_Teams_NameKey")); // distingue índices
    }

    [SqlServerFact]
    public void MigracionSeDetieneSiHayRegistrosSinModificarNada()
    {
        _db.Migrate("20261128044759_TournamentOrdering");
        using (var c = new SqlConnection(_db.ConnectionString))
        {
            c.Open();
            using var cmd = new SqlCommand(
                "INSERT INTO Teams (Id, Name, Short, Coach, Description, Color, Status, CreatedAt) VALUES (NEWID(), N'Halcón', N'HAL', N'', N'', N'#fff', N'activo', '2027-01-01')", c);
            cmd.ExecuteNonQuery();
        }
        var ex = Assert.ThrowsAny<SqlException>(() => _db.Migrate());
        Assert.Contains("NameKeys detenida", ex.Message, StringComparison.Ordinal);
        Assert.Equal(0, _db.Scalar<int>("SELECT COUNT(*) FROM __EFMigrationsHistory WHERE MigrationId LIKE N'%_NameKeys'"));
        Assert.Equal(0, _db.Scalar<int>("SELECT COUNT(*) FROM sys.columns WHERE name = N'NameKey'"));
        Assert.Equal(1, _db.Scalar<int>("SELECT COUNT(*) FROM sys.indexes WHERE name = N'IX_Teams_Name'"));
        Assert.Equal(1, _db.Scalar<int>("SELECT COUNT(*) FROM Teams"));
    }

    [SqlServerFact]
    public void MatchOrderingCompletaDatosExistentes()
    {
        _db.Migrate("20261128192323_NameKeys");
        using (var c = new SqlConnection(_db.ConnectionString))
        {
            c.Open();
            using var cmd = new SqlCommand(
                """
                DECLARE @s uniqueidentifier = NEWID(), @t uniqueidentifier = NEWID(), @a uniqueidentifier = NEWID(), @b uniqueidentifier = NEWID(), @p uniqueidentifier = NEWID();
                INSERT INTO Seasons (Id, Name, NameKey, StartDate, EndDate, Status) VALUES (@s, N'S', N's', '2027-01-01', '2027-12-31', N'planificada');
                INSERT INTO Tournaments (Id, Name, NameKey, Description, SeasonId, Format, StartDate, EndDate, Status) VALUES (@t, N'Copa', N'copa', N'', @s, N'eliminacion', '2027-01-01', '2027-12-31', N'en-curso');
                INSERT INTO Teams (Id, Name, NameKey, Short, Coach, Description, Color, Status, CreatedAt) VALUES (@a, N'A', N'a', N'AAA', N'', N'', N'#fff', N'activo', '2027-01-01'), (@b, N'B', N'b', N'BBB', N'', N'', N'#fff', N'activo', '2027-01-01');
                INSERT INTO Players (Id, FirstName, LastName, TeamId, Position, Number, Nationality, Status) VALUES (@p, N'J', N'P', @a, N'del', 9, N'', N'activo');
                INSERT INTO Matches (Id, TournamentId, Stage, Round, HomeId, AwayId, Date, Time, Venue, Status, Notes) VALUES
                    (NEWID(), @t, N'eliminatoria', 1, @a, @b, '2027-02-01', '16:00', N'', N'programado', N''),
                    (NEWID(), @t, N'eliminatoria', 1, @b, @a, '2027-02-02', '16:00', N'', N'programado', N'');
                INSERT INTO MatchEvents (Id, MatchId, Type, Minute, TeamId, PlayerId) SELECT NEWID(), Id, N'gol', 3, @a, @p FROM Matches;
                """, c);
            cmd.ExecuteNonQuery();
        }
        _db.Migrate();
        Assert.Equal("0,1", _db.Scalar<string>("SELECT STRING_AGG(CONVERT(nvarchar(10), BracketSlot), ',') WITHIN GROUP (ORDER BY Date) FROM Matches"));
        Assert.Equal(0, _db.Scalar<int>("SELECT COUNT(*) FROM MatchEvents WHERE CreatedAt < '2026-01-01'"));
    }
}