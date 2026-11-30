using System.Globalization;
using CanchaPro.Application.Common;
using CanchaPro.Application.Discipline;
using CanchaPro.Domain;
using CanchaPro.Domain.Security;

namespace CanchaPro.Application.Notifications;

public enum NotificationKind { Arbitro, Cerrar, Proximo, Multa, Sancion }

/// <summary>id estable "tipo:entidad"; matchId lleva al centro del partido (si no, a Disciplina).</summary>
public sealed record NotificationDto(string Id, NotificationKind Kind, string Title, string Description, DateOnly Date, Guid? MatchId, bool Read);

public sealed record NotificationReadRequest(IReadOnlyList<string>? Ids);

/// <summary>Partido de un torneo que el usuario puede ver.</summary>
public sealed record NotificationMatch(Guid Id, Guid HomeId, Guid AwayId, DateOnly Date, TimeOnly Time, MatchStatus Status, Guid? RefereeId);

/// <summary>Multa pendiente ya filtrada por fines.view; Target = jugador o equipo.</summary>
public sealed record NotificationFine(Guid Id, string Target, int Amount, DateOnly Date);

/// <summary>Sanción por cumplir ya filtrada por permiso.</summary>
public sealed record NotificationSanction(string Id, string Player, string Reason, DateOnly Date);

public sealed record NotificationData(
    IReadOnlyList<NotificationMatch> Matches, IReadOnlyDictionary<Guid, string> Teams,
    IReadOnlyList<NotificationFine> Fines, IReadOnlyList<NotificationSanction> Sanctions);

/// <summary>
/// Notificaciones derivadas (no se guardan; solo su lectura). Sin duplicados: un id por tipo y entidad, y un
/// partido asignado al árbitro no se repite como "próximo".
/// </summary>
public static class NotificationRules
{
    public const int UpcomingDays = 7, MaxReadIds = 200, IdMax = 80;
    private static readonly CultureInfo Chile = CultureInfo.GetCultureInfo("es-CL");

    public static bool IsReferee(Actor a) => a.UserId is not null && a.Roles.Contains(Role.Arbitro);

    /// <summary>Equipo propio solo para quien es delegado.</summary>
    public static Guid? OwnTeam(Actor a) => a.Roles.Contains(Role.Delegado) ? a.TeamId : null;

    public static bool SeesTeamSanctions(Actor a) => Authorization.Can(a, PermissionAction.DisciplineManage) || OwnTeam(a) is not null;

    public static IReadOnlyList<NotificationDto> For(Actor actor, NotificationData data, DateOnly today, IReadOnlySet<string> read)
    {
        var result = new Dictionary<string, NotificationDto>(StringComparer.Ordinal);
        void Add(NotificationKind kind, Guid entity, string title, string description, DateOnly date, Guid? match) =>
            Put($"{Kebab(kind)}:{entity}", kind, title, description, date, match);
        void Put(string id, NotificationKind kind, string title, string description, DateOnly date, Guid? match) =>
            result.TryAdd(id, new NotificationDto(id, kind, title, description, date, match, read.Contains(id)));

        string Team(Guid id) => data.Teams.TryGetValue(id, out var name) ? name : "Equipo eliminado";
        string Label(NotificationMatch m) => $"{Team(m.HomeId)} vs {Team(m.AwayId)}";
        string When(NotificationMatch m) => $"{m.Date:yyyy-MM-dd} {m.Time:HH\\:mm}";

        var referee = IsReferee(actor);
        var ownTeam = OwnTeam(actor);
        var staff = Authorization.Can(actor, PermissionAction.MatchSchedule);

        if (referee)
            foreach (var m in data.Matches.Where(m => m.RefereeId == actor.UserId && m.Status is not (MatchStatus.Finalizado or MatchStatus.Cancelado)))
                Add(NotificationKind.Arbitro, m.Id, "Partido asignado", $"{Label(m)} · {When(m)}", m.Date, m.Id);

        if (staff)
            foreach (var m in data.Matches.Where(m => m.Status == MatchStatus.Programado && m.Date < today))
                Add(NotificationKind.Cerrar, m.Id, "Partido con fecha vencida", $"{Label(m)} sigue programado ({m.Date:yyyy-MM-dd}).", m.Date, m.Id);

        var limit = today.AddDays(UpcomingDays);
        foreach (var m in data.Matches.Where(m => m.Status == MatchStatus.Programado && m.Date >= today && m.Date <= limit))
        {
            // El delegado (sin otro rol de partido) solo ve los de su equipo; el resto, todos los visibles.
            if (actor.Roles.Contains(Role.Delegado) && !staff && !referee && m.HomeId != ownTeam && m.AwayId != ownTeam) continue;
            if (result.ContainsKey($"arbitro:{m.Id}")) continue;
            Add(NotificationKind.Proximo, m.Id, "Próximo partido", $"{Label(m)} · {When(m)}", m.Date, m.Id);
        }

        foreach (var f in data.Fines)
            Add(NotificationKind.Multa, f.Id, "Multa pendiente", $"{f.Target} · ${f.Amount.ToString("N0", Chile)}", f.Date, null);

        foreach (var s in data.Sanctions)
            Put($"sancion:{s.Id}", NotificationKind.Sancion, "Sanción por cumplir", $"{s.Player} · {s.Reason}", s.Date, null);

        return result.Values.OrderByDescending(n => n.Date).ThenBy(n => n.Id, StringComparer.Ordinal).ToList();
    }

    /// <summary>Ids de lectura: lista no vacía, sin repetir, con forma "tipo:entidad" y longitud acotada.</summary>
    public static ValidationErrors Validate(NotificationReadRequest r)
    {
        var e = new ValidationErrors();
        if (r.Ids is not { Count: > 0 }) e.Add("ids", "Indica al menos una notificación.");
        else if (r.Ids.Count > MaxReadIds) e.Add("ids", $"Máximo {MaxReadIds} notificaciones por solicitud.");
        else if (r.Ids.Any(id => id is null || id.Length > IdMax || !id.Contains(':', StringComparison.Ordinal))) e.Add("ids", "Notificación no válida.");
        return e;
    }

    private static string Kebab(NotificationKind k) => k.ToString().ToLowerInvariant();
}
