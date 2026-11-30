using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace CanchaPro.Infrastructure.Persistence;

/// <summary>
/// Usada solo por 'dotnet ef' para generar migraciones (no conecta a la base de datos).
/// Para aplicar migraciones, la cadena se toma de la variable de entorno ConnectionStrings__CanchaPro.
/// </summary>
public sealed class DesignTimeDbContextFactory : IDesignTimeDbContextFactory<CanchaProDbContext>
{
    public CanchaProDbContext CreateDbContext(string[] args)
    {
        var connection = Environment.GetEnvironmentVariable("ConnectionStrings__CanchaPro")
            ?? "Server=(localdb)\\MSSQLLocalDB;Database=CanchaPro_Design;Trusted_Connection=True;TrustServerCertificate=True";
        var options = new DbContextOptionsBuilder<CanchaProDbContext>().UseSqlServer(connection).Options;
        return new CanchaProDbContext(options);
    }
}
