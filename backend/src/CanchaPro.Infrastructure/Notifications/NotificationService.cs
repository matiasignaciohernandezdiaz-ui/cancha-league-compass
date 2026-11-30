using CanchaPro.Application;
using CanchaPro.Application.Common;
using CanchaPro.Application.Notifications;
using CanchaPro.Domain;
using CanchaPro.Domain.Entities;
using CanchaPro.Domain.Security;
using CanchaPro.Infrastructure.Common;
using CanchaPro.Infrastructure.Discipline;
using CanchaPro.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace CanchaPro.Infrastructure.Notifications;

/// <summary>
/// Notificaciones derivadas en cada consulta con los mismos filtros de visibilidad que los módulos de origen:
/// torneos visibles para el usuario, multas según fines.view (delegado: su equipo y jugadores que hoy están en él)
/// y sanciones sin borradores. Solo se guarda qué ids leyó cada usuario.
/// </summary>
internal sealed class NotificationService(CanchaProDbContext db, IClock clock) : INotificationService
{
    private static readonly MatchStatus[] Closed = [MatchStatus.Finalizado, MatchStatus.Cancelado];

    public async Task<IReadOnlyList<NotificationDto>> ListAsync(Actor actor, CancellationToken ct)
    {
        var data = await DataAsync(actor, ct);
        var read = actor.UserId is { } uid
            ? (await db.NotificationReads.AsNoTracking().Where(r => r.UserId == uid).Select(r => r.NotificationId).ToListAsync(ct)).ToHashSet(StringComparer.Ordinal)
            : [];
        return NotificationRules.For(actor, data, clock.Today, read);
    }

    public async Task<OperationResult<NotificationDto>> MarkReadAsync(NotificationReadRequest request, Actor actor, CancellationToken ct)
    {
        if (actor.UserId is not { } uid) return OperationResult<NotificationDto>.Denied(false);
        var errors = NotificationRules.Validate(request);
        if (errors.Any) return OperationResult<NotificationDto>.Invalid(errors.Items);

        // Solo ids que el usuario recibe ahora: no se guardan textos arbitrarios ni se sondean recursos ajenos.
        var current = NotificationRules.For(actor, await DataAsync(actor, ct), clock.Today, new HashSet<string>()).Select(n => n.Id).ToHashSet(StringComparer.Ordinal);
        var wanted = request.Ids!.Where(current.Contains).Distinct(StringComparer.Ordinal).ToList();
        if (wanted.Count == 0) return OperationResult<NotificationDto>.NoContent();
        var already = await db.NotificationReads.Where(r => r.UserId == uid && wanted.Contains(r.NotificationId)).Select(r => r.NotificationId).ToListAsync(ct);
        var now = clock.UtcNow;
        db.NotificationReads.AddRange(wanted.Except(already, StringComparer.Ordinal).Select(id => new NotificationRead { UserId = uid, NotificationId = id, ReadAt = now }));
        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateException ex) when (ex.IsUniqueViolation(PersistenceExtensions.UniqueIndexes.NotificationRead))
        {
            // Otra solicitud simultánea marcó las mismas: el resultado es el mismo (idempotente).
            db.ChangeTracker.Clear();
            var stored = await db.NotificationReads.Where(r => r.UserId == uid && wanted.Contains(r.NotificationId)).Select(r => r.NotificationId).ToListAsync(ct);
            db.NotificationReads.AddRange(wanted.Except(stored, StringComparer.Ordinal).Select(id => new NotificationRead { UserId = uid, NotificationId = id, ReadAt = now }));
            await db.SaveChangesAsync(ct);
        }
        return OperationResult<NotificationDto>.NoContent();
    }

    private async Task<NotificationData> DataAsync(Actor actor, CancellationToken ct)
    {
        var today = clock.Today;
        var limit = today.AddDays(NotificationRules.UpcomingDays);
        var staff = Authorization.Can(actor, PermissionAction.MatchSchedule);
        var uid = NotificationRules.IsReferee(actor) ? actor.UserId : null;
        var seeDrafts = Authorization.Can(actor, PermissionAction.TournamentViewDraft);

        var matches = await db.Matches.AsNoTracking()
            .Where(m => seeDrafts || m.Tournament!.Status != TournamentStatus.Borrador)
            .Where(m => (uid != null && m.RefereeId == uid && !Closed.Contains(m.Status)) ||
                        (m.Status == MatchStatus.Programado && m.Date <= limit && (staff || m.Date >= today)))
            .Select(m => new NotificationMatch(m.Id, m.HomeId, m.AwayId, m.Date, m.Time, m.Status, m.RefereeId)).ToListAsync(ct);

        var fines = db.Fines.AsNoTracking().Where(f => f.Status == FineStatus.Pendiente);
        var ownTeam = NotificationRules.OwnTeam(actor);
        if (!Authorization.Can(actor, PermissionAction.FinesView))
            fines = ownTeam is { } team && Authorization.Can(actor, PermissionAction.FinesView, new PermissionContext(TeamId: team))
                ? fines.Where(DisciplineService.OfTeam(team))
                : fines.Where(_ => false);
        var fineRows = await fines.Select(f => new { f.Id, f.PlayerId, f.TeamId, f.Amount, f.Date }).ToListAsync(ct);

        // La organización ve todas; el delegado, solo las de su equipo (se calculan solo esas).
        var allSanctions = Authorization.Can(actor, PermissionAction.DisciplineManage);
        var sanctions = NotificationRules.SeesTeamSanctions(actor)
            ? (await DisciplineService.SanctionsAsync(db, null, null, null, allSanctions ? null : ownTeam, ct)).Where(s => !s.Completed).ToList()
            : [];

        var playerIds = fineRows.Where(f => f.PlayerId != null).Select(f => f.PlayerId!.Value).Concat(sanctions.Select(s => s.PlayerId)).Distinct().ToList();
        var players = await db.Players.AsNoTracking().Where(p => playerIds.Contains(p.Id))
            .ToDictionaryAsync(p => p.Id, p => $"{p.FirstName} {p.LastName}", ct);
        var teamIds = matches.SelectMany(m => new[] { m.HomeId, m.AwayId }).Concat(fineRows.Where(f => f.TeamId != null).Select(f => f.TeamId!.Value)).Distinct().ToList();
        var teams = await db.Teams.AsNoTracking().Where(t => teamIds.Contains(t.Id)).ToDictionaryAsync(t => t.Id, t => t.Name, ct);

        return new NotificationData(
            matches, teams,
            fineRows.Select(f => new NotificationFine(f.Id,
                f.PlayerId is { } p ? players.GetValueOrDefault(p, "Jugador") : teams.GetValueOrDefault(f.TeamId!.Value, "Equipo eliminado"), f.Amount, f.Date)).ToList(),
            sanctions.Select(s => new NotificationSanction(s.Id, players.GetValueOrDefault(s.PlayerId, "Jugador"), s.Reason, s.Date)).ToList());
    }
}
