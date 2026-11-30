using CanchaPro.Application.Common;
using CanchaPro.Domain.Common;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;

namespace CanchaPro.Infrastructure.Persistence;

/// <summary>
/// Recalcula NameKey = Text.Normalize(Name) en cada alta o edición. ExecuteUpdate no pasa por aquí:
/// los nombres no deben modificarse con actualizaciones masivas.
/// </summary>
internal sealed class NameKeyInterceptor : SaveChangesInterceptor
{
    public static readonly NameKeyInterceptor Instance = new();

    public override InterceptionResult<int> SavingChanges(DbContextEventData eventData, InterceptionResult<int> result)
    {
        Apply(eventData.Context);
        return result;
    }

    public override ValueTask<InterceptionResult<int>> SavingChangesAsync(
        DbContextEventData eventData, InterceptionResult<int> result, CancellationToken cancellationToken = default)
    {
        Apply(eventData.Context);
        return ValueTask.FromResult(result);
    }

    internal static void Apply(DbContext? context)
    {
        if (context is null) return;
        foreach (var entry in context.ChangeTracker.Entries<INamedEntity>())
            if (entry.State is EntityState.Added or EntityState.Modified)
                entry.Entity.NameKey = Text.Normalize(entry.Entity.Name);
    }
}
