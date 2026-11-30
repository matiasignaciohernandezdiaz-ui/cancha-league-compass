using CanchaPro.Application.Common;
using CanchaPro.Domain;
using CanchaPro.Domain.Security;

namespace CanchaPro.Application.Seasons;

public sealed record SeasonDto(Guid Id, string Name, DateOnly StartDate, DateOnly EndDate, SeasonStatus Status, string? Version);

/// <summary>Campos editables. Nullable para distinguir "no enviado" (400) de un valor.</summary>
public sealed record SeasonRequest(string? Name, DateOnly? StartDate, DateOnly? EndDate, SeasonStatus? Status);

public static class SeasonRules
{
    public const int NameMax = 40;

    /// <summary>Validación de campos (la unicidad del nombre se comprueba contra la BD).</summary>
    public static ValidationErrors Validate(SeasonRequest r)
    {
        var e = new ValidationErrors();
        var name = (r.Name ?? "").Trim();
        if (name.Length == 0) e.Add("name", "El nombre es obligatorio.");
        else if (Text.Length(name) > NameMax) e.Add("name", $"Máximo {NameMax} caracteres.");
        if (r.StartDate is null) e.Add("startDate", "Indica la fecha de inicio.");
        if (r.EndDate is null) e.Add("endDate", "Indica la fecha de término.");
        else if (r.StartDate is not null && r.EndDate < r.StartDate)
            e.Add("endDate", "La fecha de término debe ser posterior al inicio.");
        if (r.Status is null) e.Add("status", "Indica el estado.");
        return e;
    }
}

public interface ISeasonService
{
    Task<IReadOnlyList<SeasonDto>> ListAsync(CancellationToken ct);
    Task<OperationResult<SeasonDto>> CreateAsync(SeasonRequest request, Actor actor, RequestContext ctx, CancellationToken ct);
    Task<OperationResult<SeasonDto>> UpdateAsync(Guid id, SeasonRequest request, string? ifMatch, Actor actor, RequestContext ctx, CancellationToken ct);
    Task<OperationResult<SeasonDto>> DeleteAsync(Guid id, Actor actor, RequestContext ctx, CancellationToken ct);
}
