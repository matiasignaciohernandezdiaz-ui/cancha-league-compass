using CanchaPro.Application;
using CanchaPro.Application.Notifications;

namespace CanchaPro.Api.Endpoints;

/// <summary>GET /me/notifications (público: sin sesión, solo próximos partidos visibles) y POST /me/notifications/read (sesión).</summary>
public static class NotificationsEndpoints
{
    public static RouteGroupBuilder MapNotifications(this RouteGroupBuilder group)
    {
        var g = group.MapGroup("/me/notifications");

        g.MapGet("/", async (INotificationService s, ICurrentUser user, HttpContext http, CancellationToken ct) =>
        {
            // Contenido distinto por usuario: nunca en cachés compartidas.
            http.Response.Headers.CacheControl = "private, no-store";
            return Results.Ok(await s.ListAsync(user.Actor, ct));
        }).AllowAnonymous();

        g.MapPost("/read", async (NotificationReadRequest body, INotificationService s, ICurrentUser user, HttpContext http, CancellationToken ct) =>
            (await s.MarkReadAsync(body, user.Actor, ct)).ToHttp(http)).RequireAuthorization();

        return group;
    }
}
