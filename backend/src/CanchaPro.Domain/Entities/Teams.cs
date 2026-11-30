using CanchaPro.Domain.Common;

namespace CanchaPro.Domain.Entities;

public class Team : VersionedEntity, INamedEntity
{
    public required string Name { get; set; } // máx. 40, único sin distinguir mayúsculas/tildes
    /// <summary>Clave de unicidad interna (no se expone en la API).</summary>
    public string NameKey { get; set; } = "";
    /// <summary>Código corto (3 letras) calculado a partir del nombre.</summary>
    [System.Diagnostics.CodeAnalysis.SuppressMessage("Naming", "CA1720",
        Justification = "Nombre del campo 'short' en el contrato de la API del frontend.")]
    public required string Short { get; set; }
    public string Coach { get; set; } = "";
    public string Description { get; set; } = "";
    public required string Color { get; set; } // color CSS
    public string? CrestUrl { get; set; }
    public TeamStatus Status { get; set; } = TeamStatus.Activo;
    public DateOnly CreatedAt { get; set; }

    public List<Player> Players { get; set; } = [];
}

public class Player : VersionedEntity
{
    public required string FirstName { get; set; }
    public required string LastName { get; set; }
    public Guid TeamId { get; set; }
    public Team? Team { get; set; }
    public Position Position { get; set; }
    public int Number { get; set; } // 1–99, único dentro del equipo
    /// <summary>Dato personal: solo se entrega con el permiso personal.view.</summary>
    public DateOnly? BirthDate { get; set; }
    public string Nationality { get; set; } = "";
    public string? PhotoUrl { get; set; }
    public PlayerStatus Status { get; set; } = PlayerStatus.Activo;
}

/// <summary>
/// Imagen subida y normalizada por el servidor (WebP re-codificado, sin metadatos).
/// Hijo exclusivo de su dueño: se borra con él.
/// </summary>
public abstract class StoredImage
{
    public required byte[] Content { get; set; }
    public required string ContentType { get; set; }
    public int Width { get; set; }
    public int Height { get; set; }
    /// <summary>Huella corta del contenido, para la URL versionada (?v=) y el ETag.</summary>
    public required string Hash { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }
}

public class TeamCrest : StoredImage
{
    public Guid TeamId { get; set; }
}

public class PlayerPhoto : StoredImage
{
    public Guid PlayerId { get; set; }
}
