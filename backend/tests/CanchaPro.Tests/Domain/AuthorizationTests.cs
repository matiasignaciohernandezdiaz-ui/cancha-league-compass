using CanchaPro.Domain;
using CanchaPro.Domain.Security;
using static CanchaPro.Domain.Security.PermissionAction;

namespace CanchaPro.Tests.Domain;

/// <summary>
/// Matriz de autorización. Incluye casos negativos de
/// BOLA (recurso de otro equipo / partido no asignado) y BFLA (función de otro rol).
/// </summary>
public class AuthorizationTests
{
    private static readonly Guid OwnTeam = Guid.NewGuid();
    private static readonly Guid OtherTeam = Guid.NewGuid();
    private static readonly Guid RefereeId = Guid.NewGuid();

    private static Actor As(params Role[] roles) =>
        Actor.From(RefereeId, active: true, roles.Contains(Role.Delegado) ? OwnTeam : null, roles);

    [Fact]
    public void AdminCanDoEverything()
    {
        foreach (var a in Enum.GetValues<PermissionAction>())
            Assert.True(Authorization.Can(As(Role.Admin), a));
    }

    [Fact]
    public void OrganizerCannotManageUsers()
    {
        var org = As(Role.Organizador);
        Assert.False(Authorization.Can(org, UsersManage));
        Assert.True(Authorization.Can(org, CompetitionManage));
        Assert.True(Authorization.Can(org, MatchOperate, new(MatchRefereeId: Guid.NewGuid())));
    }

    [Fact]
    public void PublicCannotDoAnythingNorSeeDrafts()
    {
        foreach (var a in Enum.GetValues<PermissionAction>())
            Assert.False(Authorization.Can(Actor.Public, a, new(OwnTeam, OwnTeam, RefereeId)));
        Assert.False(Authorization.CanSeeTournament(Actor.Public, TournamentStatus.Borrador));
        Assert.True(Authorization.CanSeeTournament(Actor.Public, TournamentStatus.EnCurso));
    }

    [Fact]
    public void InactiveOrRolelessUserIsPublic()
    {
        Assert.Same(Actor.Public, Actor.From(Guid.NewGuid(), active: false, null, [Role.Admin]));
        Assert.Same(Actor.Public, Actor.From(Guid.NewGuid(), active: true, null, []));
    }

    [Theory]
    [InlineData(TeamEdit)]
    [InlineData(PlayerCreate)]
    [InlineData(PlayerDelete)]
    [InlineData(MatchSquad)]
    [InlineData(FinesView)]
    [InlineData(PersonalView)]
    public void DelegateOnlyActsOnOwnTeam(PermissionAction action)
    {
        var d = As(Role.Delegado);
        Assert.True(Authorization.Can(d, action, new(TeamId: OwnTeam)));
        Assert.False(Authorization.Can(d, action, new(TeamId: OtherTeam))); // BOLA
        Assert.False(Authorization.Can(d, action)); // sin contexto ⇒ denegado
    }

    [Fact]
    public void DelegateCannotTransferPlayerToAnotherTeamOrUseStaffFunctions()
    {
        var d = As(Role.Delegado);
        Assert.False(Authorization.Can(d, PlayerEdit, new(TeamId: OwnTeam, TargetTeamId: OtherTeam)));
        Assert.True(Authorization.Can(d, PlayerEdit, new(TeamId: OwnTeam, TargetTeamId: OwnTeam)));
        foreach (var a in new[] { TeamCreate, TeamDelete, CompetitionManage, MatchSchedule, MatchOperate, DisciplineManage, UsersManage, TournamentViewDraft })
            Assert.False(Authorization.Can(d, a, new(TeamId: OwnTeam))); // BFLA
    }

    [Fact]
    public void DelegateWithoutTeamHasNoOwnership()
    {
        var d = Actor.From(Guid.NewGuid(), active: true, teamId: null, [Role.Delegado]);
        Assert.False(Authorization.Can(d, TeamEdit, new(TeamId: OwnTeam)));
    }

    [Fact]
    public void RefereeOnlyOperatesAssignedMatch()
    {
        var r = As(Role.Arbitro);
        Assert.True(Authorization.Can(r, MatchOperate, new(MatchRefereeId: RefereeId)));
        Assert.False(Authorization.Can(r, MatchOperate, new(MatchRefereeId: Guid.NewGuid()))); // BOLA
        Assert.False(Authorization.Can(r, MatchOperate));
        Assert.False(Authorization.Can(r, MatchSchedule)); // BFLA
        Assert.True(Authorization.Can(r, NotesView));
    }

    [Fact]
    public void MultiRoleCombinesButKeepsOwnership()
    {
        var m = As(Role.Delegado, Role.Arbitro);
        Assert.True(Authorization.Can(m, TeamEdit, new(TeamId: OwnTeam)));
        Assert.False(Authorization.Can(m, TeamEdit, new(TeamId: OtherTeam)));
        Assert.True(Authorization.Can(m, MatchOperate, new(MatchRefereeId: RefereeId)));
        Assert.False(Authorization.Can(m, MatchOperate, new(MatchRefereeId: Guid.NewGuid())));
        Assert.False(Authorization.Can(m, CompetitionManage));
    }
}
