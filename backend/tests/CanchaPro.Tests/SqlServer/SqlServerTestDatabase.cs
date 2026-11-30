using CanchaPro.Infrastructure.Persistence;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;

namespace CanchaPro.Tests.SqlServer;

/// <summary>
/// Pruebas reales contra SQL Server en LocalDB: cada base es desechable ("CanchaPro_Test_…"), se crea con
/// las migraciones reales y se elimina al terminar. Nunca usa .\SQLEXPRESS ni la base "CanchaPro".
/// Servidor configurable con CANCHAPRO_TEST_SQLSERVER (p. ej. un contenedor en CI); por defecto LocalDB.
/// </summary>
public sealed class SqlServerTestDatabase : IDisposable
{
    public static readonly string Server = Environment.GetEnvironmentVariable("CANCHAPRO_TEST_SQLSERVER") ?? @"(localdb)\MSSQLLocalDB";

    private static readonly Lazy<string?> Unavailable = new(() =>
    {
        try
        {
            using var c = new SqlConnection(Master);
            c.Open();
            return null;
        }
        catch (SqlException ex)
        {
            return $"SQL Server de pruebas no disponible ({Server}): {ex.Message}";
        }
    });

    private static string Master => $"Server={Server};Database=master;Integrated Security=true;TrustServerCertificate=true;Connect Timeout=60";

    /// <summary>Motivo para omitir las pruebas, o null si el servidor responde.</summary>
    public static string? SkipReason => Unavailable.Value;

    public string Name { get; } = "CanchaPro_Test_" + Guid.NewGuid().ToString("N")[..12];
    public string ConnectionString => $"Server={Server};Database={Name};Integrated Security=true;TrustServerCertificate=true;Connect Timeout=60";

    public SqlServerTestDatabase()
    {
        // Doble seguro: jamás la base real.
        if (Name.Equals("CanchaPro", StringComparison.OrdinalIgnoreCase) || Server.Contains("SQLEXPRESS", StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("Las pruebas no deben usar la base real.");
    }

    public CanchaProDbContext CreateContext() =>
        new(new DbContextOptionsBuilder<CanchaProDbContext>().UseSqlServer(ConnectionString).Options);

    /// <summary>Aplica las migraciones reales (todas o hasta la indicada).</summary>
    public void Migrate(string? target = null)
    {
        using var db = CreateContext();
        var migrator = db.GetService<Microsoft.EntityFrameworkCore.Migrations.IMigrator>();
        migrator.Migrate(target);
    }

    public T Scalar<T>(string sql)
    {
        using var c = new SqlConnection(ConnectionString);
        c.Open();
        using var cmd = new SqlCommand(sql, c);
        return (T)cmd.ExecuteScalar()!;
    }

    public void Dispose()
    {
        SqlConnection.ClearAllPools();
        using var c = new SqlConnection(Master);
        c.Open();
        using var cmd = new SqlCommand(
            $"IF DB_ID(N'{Name}') IS NOT NULL BEGIN ALTER DATABASE [{Name}] SET SINGLE_USER WITH ROLLBACK IMMEDIATE; DROP DATABASE [{Name}]; END", c);
        cmd.ExecuteNonQuery();
    }
}

/// <summary>Fact que se omite (con motivo) si no hay SQL Server de pruebas.</summary>
public sealed class SqlServerFactAttribute : FactAttribute
{
    public SqlServerFactAttribute()
    {
        if (SqlServerTestDatabase.SkipReason is { } reason) Skip = reason;
    }
}
