namespace CanchaPro.Domain.Security;

/// <summary>
/// Acciones protegidas. El servidor es la autoridad real.
/// </summary>
public enum PermissionAction
{
    TeamCreate,          // team.create
    TeamEdit,            // team.edit          (ctx.TeamId)
    TeamDelete,          // team.delete
    PlayerCreate,        // player.create      (ctx.TeamId = equipo destino)
    PlayerEdit,          // player.edit        (ctx.TeamId actual, ctx.TargetTeamId destino)
    PlayerDelete,        // player.delete      (ctx.TeamId)
    CompetitionManage,   // competition.manage
    MatchSchedule,       // match.schedule
    MatchSquad,          // match.squad        (ctx.TeamId del lado, ctx.MatchRefereeId)
    MatchOperate,        // match.operate      (ctx.MatchRefereeId)
    DisciplineManage,    // discipline.manage
    FinesView,           // fines.view         (ctx.TeamId de la multa)
    PersonalView,        // personal.view      (ctx.TeamId del jugador)
    NotesView,           // notes.view
    TournamentViewDraft, // tournament.viewDraft
    UsersManage,         // users.manage
}

/// <summary>Quién actúa. Sin sesión o usuario inactivo ⇒ Público.</summary>
public sealed record Actor(Guid? UserId, Guid? TeamId, IReadOnlySet<Role> Roles)
{
    public static readonly Actor Public = new(null, null, new HashSet<Role> { Role.Publico });

    public static Actor From(Guid userId, bool active, Guid? teamId, IEnumerable<Role> roles)
    {
        var set = roles.ToHashSet();
        return !active || set.Count == 0 ? Public : new Actor(userId, teamId, set);
    }
}

/// <summary>Contexto de propiedad para validar la acción.</summary>
public sealed record PermissionContext(
    Guid? TeamId = null,
    Guid? TargetTeamId = null,
    Guid? MatchRefereeId = null);

/// <summary>
/// Matriz de autorización (función pura). Los roles se combinan: basta uno que lo permita,
/// pero cada rol conserva sus restricciones de propiedad (equipo del delegado, partido asignado).
/// </summary>
public static class Authorization
{
    private static readonly HashSet<PermissionAction> StaffActions =
    [
        PermissionAction.TeamCreate, PermissionAction.TeamEdit, PermissionAction.TeamDelete,
        PermissionAction.PlayerCreate, PermissionAction.PlayerEdit, PermissionAction.PlayerDelete,
        PermissionAction.CompetitionManage, PermissionAction.MatchSchedule, PermissionAction.MatchSquad,
        PermissionAction.MatchOperate, PermissionAction.DisciplineManage, PermissionAction.FinesView,
        PermissionAction.PersonalView, PermissionAction.NotesView, PermissionAction.TournamentViewDraft,
    ];

    public static bool Can(Actor actor, PermissionAction action, PermissionContext? ctx = null)
    {
        ctx ??= new PermissionContext();
        return actor.Roles.Any(role => RoleCan(role, action, ctx, actor));
    }

    private static bool RoleCan(Role role, PermissionAction a, PermissionContext ctx, Actor actor)
    {
        switch (role)
        {
            case Role.Admin:
                return true;
            case Role.Organizador:
                return StaffActions.Contains(a);
            case Role.Delegado:
            {
                bool Own(Guid? id) => actor.TeamId is not null && id == actor.TeamId;
                return a switch
                {
                    PermissionAction.TeamEdit or PermissionAction.PlayerDelete or PermissionAction.PlayerCreate
                        => Own(ctx.TeamId),
                    PermissionAction.PlayerEdit => Own(ctx.TeamId) && Own(ctx.TargetTeamId ?? ctx.TeamId),
                    PermissionAction.MatchSquad or PermissionAction.FinesView or PermissionAction.PersonalView
                        => Own(ctx.TeamId),
                    PermissionAction.NotesView => true,
                    _ => false,
                };
            }
            case Role.Arbitro:
            {
                var assigned = actor.UserId is not null && ctx.MatchRefereeId == actor.UserId;
                return a switch
                {
                    PermissionAction.MatchOperate or PermissionAction.MatchSquad => assigned,
                    PermissionAction.NotesView => true,
                    _ => false,
                };
            }
            default:
                return false; // Publico
        }
    }

    /// <summary>Los torneos en borrador no son públicos.</summary>
    public static bool CanSeeTournament(Actor actor, TournamentStatus status) =>
        status != TournamentStatus.Borrador || Can(actor, PermissionAction.TournamentViewDraft);
}
