namespace CanchaPro.Application.Common;

// Los DTO de cada módulo se añadirán junto con sus endpoints.

/// <summary>Respuesta paginada: { items, page, pageSize, total }.</summary>
public sealed record PagedResult<T>(IReadOnlyList<T> Items, int Page, int PageSize, int Total);

/// <summary>Parámetros comunes de listas: page (desde 1), pageSize (máx. 100), q (texto), sort ("campo" o "-campo").</summary>
public record PageQuery(int Page = 1, int PageSize = 20, string? Q = null, string? Sort = null)
{
    public const int MaxPageSize = 100;

    public int SafePage => Page < 1 ? 1 : Page;
    public int SafePageSize => PageSize is < 1 or > MaxPageSize ? Math.Clamp(PageSize, 1, MaxPageSize) : PageSize;
}
