using CanchaPro.Domain.Common;

namespace CanchaPro.Domain.Entities;

/// <summary>
/// Sanción manual (informativa). Las automáticas (roja, acumulación de amarillas) se calculan
/// desde los eventos y no se guardan.
/// </summary>
public class Sanction : VersionedEntity
{
    public Guid PlayerId { get; set; }
    public Player? Player { get; set; }
    /// <summary>Equipo del jugador al registrarla: el historial no cambia si luego se transfiere.</summary>
    public Guid TeamId { get; set; }
    public Guid TournamentId { get; set; }
    public Tournament? Tournament { get; set; }
    public int Matches { get; set; } // 1–20
    public required string Reason { get; set; } // máx. 120
    public DateOnly Date { get; set; }
}

/// <summary>Multa en CLP a un jugador o a un equipo (exactamente uno). Sin cobros reales.</summary>
public class Fine : VersionedEntity
{
    public Guid? PlayerId { get; set; }
    public Player? Player { get; set; }
    public Guid? TeamId { get; set; }
    public Team? Team { get; set; }
    public int Amount { get; set; } // 1 – 10.000.000
    public required string Reason { get; set; }
    public DateOnly Date { get; set; }
    public FineStatus Status { get; set; } = FineStatus.Pendiente;
}
