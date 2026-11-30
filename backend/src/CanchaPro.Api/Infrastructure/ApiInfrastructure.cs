using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Mvc;

namespace CanchaPro.Api.Infrastructure;

/// <summary>
/// Convierte excepciones en ProblemDetails sin filtrar detalles internos.
/// - Solicitudes mal formadas (JSON inválido, campos no permitidos, cuerpo demasiado grande): 400/413.
///   En Development, Minimal API lanza BadHttpRequestException en lugar de responder 400 directamente.
/// - Cualquier otra excepción: 500 genérico.
/// </summary>
internal sealed partial class UnhandledExceptionHandler(
    IProblemDetailsService problemDetails,
    ILogger<UnhandledExceptionHandler> logger) : IExceptionHandler
{
    public async ValueTask<bool> TryHandleAsync(HttpContext context, Exception exception, CancellationToken ct)
    {
        int status;
        string title;
        if (exception is BadHttpRequestException bad)
        {
            status = bad.StatusCode == StatusCodes.Status413PayloadTooLarge
                ? StatusCodes.Status413PayloadTooLarge
                : StatusCodes.Status400BadRequest;
            title = status == StatusCodes.Status413PayloadTooLarge
                ? "La solicitud es demasiado grande."
                : "Solicitud no válida. Revisa los datos enviados.";
            LogBadRequest(logger, status); // sin el contenido de la solicitud
        }
        else
        {
            status = StatusCodes.Status500InternalServerError;
            title = "Error del servidor. Intenta más tarde.";
            LogUnhandled(logger, exception);
        }

        context.Response.StatusCode = status;
        return await problemDetails.TryWriteAsync(new ProblemDetailsContext
        {
            HttpContext = context,
            ProblemDetails = new ProblemDetails { Status = status, Title = title },
        });
    }

    [LoggerMessage(Level = LogLevel.Error, Message = "Error no controlado")]
    private static partial void LogUnhandled(ILogger logger, Exception exception);

    [LoggerMessage(Level = LogLevel.Information, Message = "Solicitud rechazada por formato no válido ({Status})")]
    private static partial void LogBadRequest(ILogger logger, int status);
}
