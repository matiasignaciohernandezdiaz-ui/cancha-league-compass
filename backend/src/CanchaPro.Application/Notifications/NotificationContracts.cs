using CanchaPro.Application.Common;
using CanchaPro.Domain.Security;

namespace CanchaPro.Application.Notifications;

public interface INotificationService
{
    Task<IReadOnlyList<NotificationDto>> ListAsync(Actor actor, CancellationToken ct);
    /// <summary>Marca como leídas solo notificaciones que el usuario recibe hoy; los demás ids se ignoran.</summary>
    Task<OperationResult<NotificationDto>> MarkReadAsync(NotificationReadRequest request, Actor actor, CancellationToken ct);
}
