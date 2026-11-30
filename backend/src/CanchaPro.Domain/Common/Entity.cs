namespace CanchaPro.Domain.Common;

/// <summary>Entidad con identificador GUID (uniqueidentifier en SQL Server).</summary>
public abstract class Entity
{
    public Guid Id { get; set; } = Guid.NewGuid();
}

/// <summary>
/// Entidad editable con control de concurrencia optimista (rowversion).
/// La API lo expone como ETag y exige If-Match en las escrituras (409 si no coincide).
/// </summary>
public abstract class VersionedEntity : Entity
{
    public byte[] Version { get; set; } = [];
}

/// <summary>Nombre único sin distinguir mayúsculas ni tildes; NameKey lo calcula la persistencia al guardar.</summary>
public interface INamedEntity
{
    string Name { get; }
    string NameKey { get; set; }
}
