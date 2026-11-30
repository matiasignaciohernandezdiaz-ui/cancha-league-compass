using CanchaPro.Domain.Security;

namespace CanchaPro.Application;

/// <summary>Usuario de la petición, leído de la BD en cada solicitud; sin sesión o inactivo ⇒ Público.</summary>
public interface ICurrentUser
{
    Actor Actor { get; }
}

/// <summary>Datos de red de la petición para auditoría y límites; nunca contiene secretos.</summary>
public sealed record RequestContext(string? IpAddress);

/// <summary>Reloj inyectable (fechas de la liga en America/Santiago) para que las reglas sean comprobables.</summary>
public interface IClock
{
    DateTimeOffset UtcNow { get; }
    DateOnly Today { get; }
}
