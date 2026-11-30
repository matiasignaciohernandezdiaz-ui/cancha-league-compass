using CanchaPro.Application.Common;
using CanchaPro.Application;

namespace CanchaPro.Api.Endpoints;

/// <summary>Traduce OperationResult a HTTP con mensajes genéricos (sin datos internos).</summary>
internal static class EndpointResults
{
    public static RequestContext Context(HttpContext http) => new(http.Connection.RemoteIpAddress?.ToString());

    public static string? IfMatch(HttpContext http)
    {
        var value = http.Request.Headers.IfMatch.ToString();
        return string.IsNullOrWhiteSpace(value) ? null : value;
    }

    /// <summary>
    /// Sirve una imagen guardada (siempre WebP normalizado por el servidor). nosniff y CSP vienen de las
    /// cabeceras globales; además se fuerza el tipo y "inline" con nombre neutro.
    /// </summary>
    public static IResult Image(HttpContext http, Application.Images.ImageFile? file, string cacheControl)
    {
        if (file is null) return TypedResults.Problem(title: "Recurso no encontrado.", statusCode: StatusCodes.Status404NotFound);
        var etag = $"\"{file.Hash}\"";
        http.Response.Headers.CacheControl = cacheControl;
        http.Response.Headers.ETag = etag;
        http.Response.Headers.ContentDisposition = "inline; filename=\"imagen.webp\"";
        if (http.Request.Headers.IfNoneMatch.ToString() == etag) return TypedResults.StatusCode(StatusCodes.Status304NotModified);
        return TypedResults.File(file.Content, file.ContentType);
    }

    public static IResult ToHttp<T>(this OperationResult<T> r, HttpContext http, Func<T, string>? location = null, Func<T, string?>? etag = null)
    {
        if (r.Value is not null && etag?.Invoke(r.Value) is { } tag) http.Response.Headers.ETag = $"\"{tag}\"";
        return r.Status switch
        {
            OperationStatus.Ok => TypedResults.Ok(r.Value),
            OperationStatus.Created => TypedResults.Created(location!(r.Value!), r.Value),
            OperationStatus.NoContent => TypedResults.NoContent(),
            OperationStatus.Invalid => TypedResults.ValidationProblem(r.Errors!, title: "Datos inválidos"),
            OperationStatus.Unauthorized => TypedResults.Problem(title: "Debes iniciar sesión.", statusCode: StatusCodes.Status401Unauthorized),
            OperationStatus.Forbidden => TypedResults.Problem(title: r.Message ?? "No tienes permiso para esta acción.", statusCode: StatusCodes.Status403Forbidden),
            OperationStatus.NotFound => TypedResults.Problem(title: "Recurso no encontrado.", statusCode: StatusCodes.Status404NotFound),
            OperationStatus.Conflict => TypedResults.Problem(title: r.Message, statusCode: StatusCodes.Status409Conflict),
            OperationStatus.Rule => TypedResults.Problem(title: r.Message, statusCode: StatusCodes.Status422UnprocessableEntity),
            _ => TypedResults.Problem(statusCode: StatusCodes.Status500InternalServerError),
        };
    }
}
