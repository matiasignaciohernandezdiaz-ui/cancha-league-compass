using CanchaPro.Domain.Common;

namespace CanchaPro.Domain.Entities;

public class Season : VersionedEntity, INamedEntity
{
    public required string Name { get; set; }
    /// <summary>Clave de unicidad interna (no se expone en la API).</summary>
    public string NameKey { get; set; } = "";
    public DateOnly StartDate { get; set; }
    public DateOnly EndDate { get; set; }
    public SeasonStatus Status { get; set; } = SeasonStatus.Planificada;

    public List<Tournament> Tournaments { get; set; } = [];
}

public class Tournament : VersionedEntity, INamedEntity
{
    public required string Name { get; set; }
    /// <summary>Clave de unicidad interna, única por temporada (no se expone en la API).</summary>
    public string NameKey { get; set; } = "";
    public string Description { get; set; } = "";
    public Guid SeasonId { get; set; }
    public Season? Season { get; set; }
    public TournamentFormat Format { get; set; }
    public DateOnly StartDate { get; set; }
    public DateOnly EndDate { get; set; }
    public TournamentStatus Status { get; set; } = TournamentStatus.Borrador;
    /// <summary>Solo formato Grupos.</summary>
    public int? GroupCount { get; set; }
    public int? QualifiersPerGroup { get; set; }

    /// <summary>Inscripciones (teamIds en la API; los grupos salen de GroupIndex).</summary>
    public List<TournamentTeam> Teams { get; set; } = [];
    public List<Match> Matches { get; set; } = [];
}

/// <summary>
/// Equipo inscrito en un torneo. Dos órdenes independientes:
/// EnrollOrder = orden de inscripción (teamIds: siembra de llaves, todos contra todos de liga);
/// GroupIndex + GroupPosition = grupo (0 = Grupo A) y orden dentro del grupo (todos contra todos del grupo).
/// </summary>
public class TournamentTeam
{
    public Guid TournamentId { get; set; }
    public Tournament? Tournament { get; set; }
    public Guid TeamId { get; set; }
    public Team? Team { get; set; }
    public int EnrollOrder { get; set; }
    public int? GroupIndex { get; set; }
    public int? GroupPosition { get; set; }
}
