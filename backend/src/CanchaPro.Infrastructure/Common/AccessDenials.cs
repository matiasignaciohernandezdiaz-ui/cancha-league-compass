using CanchaPro.Application;
using CanchaPro.Application.Common;
using CanchaPro.Application.Seasons;
using CanchaPro.Domain.Security;
using CanchaPro.Infrastructure.Persistence;
using Microsoft.Extensions.Caching.Memory;

namespace CanchaPro.Infrastructure.Common;

/// <summary>
/// Denegaciones de autorización (403). Se auditan solo para usuarios autenticados, con datos mínimos:
/// usuario, IP, permiso, tipo de recurso e id de la ruta (GUID). Nunca cuerpos, nombres, correos ni tokens.
/// Limitación de volumen: un registro por usuario+permiso+recurso por minuto y como máximo
/// <see cref="MaxPerUserPerMinute"/> por usuario y minuto, para que no sirva para inundar la tabla.
/// Los 401 anónimos no se auditan uno a uno (los frena el rate limiting).
/// El límite se lleva en la memoria de cada instancia: con varias, cada una registra hasta ese máximo.
/// </summary>
internal sealed class AccessDenials(CanchaProDbContext db, IClock clock, IMemoryCache cache)
{
    public const int MaxPerUserPerMinute = 20;
    private static readonly TimeSpan Window = TimeSpan.FromMinutes(1);

    public async Task<OperationResult<T>> DenyAsync<T>(
        Actor actor, PermissionAction permission, string resource, Guid? resourceId, RequestContext ctx, CancellationToken ct, string? message = null)
    {
        if (actor.UserId is { } userId && ShouldRecord(userId, permission, resourceId))
        {
            db.Audit(clock, userId, "authz.denied", ctx.IpAddress, $"{permission} {resource} {resourceId}".TrimEnd(), "denied");
            await db.SaveChangesAsync(ct);
        }
        return OperationResult<T>.Denied(actor.UserId is not null, message);
    }

    private bool ShouldRecord(Guid userId, PermissionAction permission, Guid? resourceId)
    {
        var key = $"authz:{userId:N}:{permission}:{resourceId:N}";
        if (cache.TryGetValue(key, out _)) return false;
        cache.Set(key, true, Window);

        var counterKey = $"authz:{userId:N}:count";
        var counter = cache.GetOrCreate(counterKey, e =>
        {
            e.AbsoluteExpirationRelativeToNow = Window;
            return new Counter();
        })!;
        return Interlocked.Increment(ref counter.Value) <= MaxPerUserPerMinute;
    }

    private sealed class Counter
    {
        public int Value;
    }
}
