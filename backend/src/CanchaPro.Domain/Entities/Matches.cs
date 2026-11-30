using CanchaPro.Domain.Common;

namespace CanchaPro.Domain.Entities;

/// <summary>
/// Partido. El marcador NO se guarda: se calcula a partir de los eventos (fuente de verdad).
/// Solo los penales se registran a mano.
/// </summary>
public class Match : VersionedEntity
{
    public Guid TournamentId { get; set; }
    public Tournament? Tournament { get; set; }
    public MatchStage Stage { get; set; }
    public int Round { get; set; }
    public int? Group { get; set; }
    public Guid HomeId { get; set; }
    public Team? Home { get; set; }
    public Guid AwayId { get; set; }
    public Team? Away { get; set; }
    public DateOnly Date { get; set; }
    public TimeOnly Time { get; set; }
    public string Venue { get; set; } = "";
    public MatchStatus Status { get; set; } = MatchStatus.Programado;
    public int? HomePenalties { get; set; }
    public int? AwayPenalties { get; set; }
    /// <summary>Observaciones: solo visibles con notes.view.</summary>
    public string Notes { get; set; } = "";
    /// <summary>Árbitro/planillero asignado: solo él opera el partido además de admin/organizador.</summary>
    public Guid? RefereeId { get; set; }
    public User? Referee { get; set; }
    /// <summary>Posición en la ronda eliminatoria (cruces: ganador 0 vs 1, 2 vs 3…). Null fuera de la eliminatoria.</summary>
    public int? BracketSlot { get; set; }

    public List<MatchSquadEntry> Squads { get; set; } = [];
    public List<MatchEvent> Events { get; set; } = [];
}

/// <summary>Convocatoria: jugador convocado por un lado del partido (homeSquad/awaySquad en la API).</summary>
public class MatchSquadEntry
{
    public Guid MatchId { get; set; }
    public Match? Match { get; set; }
    public Guid PlayerId { get; set; }
    public Player? Player { get; set; }
    public MatchSide Side { get; set; }
}

/// <summary>Evento del partido: fuente de verdad del marcador y de las estadísticas.</summary>
public class MatchEvent : Entity
{
    public Guid MatchId { get; set; }
    public Match? Match { get; set; }
    public MatchEventType Type { get; set; }
    public int Minute { get; set; }
    /// <summary>Equipo del jugador protagonista en ese partido.</summary>
    public Guid TeamId { get; set; }
    public Guid PlayerId { get; set; }
    public Guid? AssistPlayerId { get; set; } // solo Gol
    public Guid? PlayerInId { get; set; } // solo Sustitucion
    /// <summary>UTC, asignado por el servidor al registrar; desempata el orden de eventos del mismo minuto.</summary>
    public DateTimeOffset CreatedAt { get; set; }
}
