namespace CanchaPro.Domain;

// En JSON y en la base de datos se escriben en kebab-case en minúsculas: EnCurso ↔ "en-curso", Eliminacion ↔ "eliminacion".

public enum TeamStatus { Activo, Inactivo, Suspendido }

/// <summary>En JSON van en mayúsculas ("POR"); en la BD, en minúsculas.</summary>
public enum Position
{
    [System.Text.Json.Serialization.JsonStringEnumMemberName("POR")] Por,
    [System.Text.Json.Serialization.JsonStringEnumMemberName("DEF")] Def,
    [System.Text.Json.Serialization.JsonStringEnumMemberName("MED")] Med,
    [System.Text.Json.Serialization.JsonStringEnumMemberName("DEL")] Del,
}

public enum PlayerStatus { Activo, Lesionado, Suspendido }

public enum SeasonStatus { Planificada, EnCurso, Finalizada }

public enum TournamentStatus { Borrador, Inscripciones, EnCurso, Finalizado, Archivado }

public enum TournamentFormat { Liga, Eliminacion, Grupos }

/// <summary>"EnVivo" se muestra como "En juego" en la interfaz.</summary>
public enum MatchStatus { Programado, EnVivo, Descanso, Finalizado, Suspendido, Cancelado }

public enum MatchStage { Liga, Grupo, Eliminatoria }

public enum MatchSide { Home, Away }

public enum MatchEventType { Gol, Autogol, Amarilla, Roja, Sustitucion }

public enum FineStatus { Pendiente, Pagada }

/// <summary>Roles de la plataforma. Un usuario puede tener varios (UserRoles).</summary>
public enum Role { Admin, Organizador, Delegado, Arbitro, Publico }
