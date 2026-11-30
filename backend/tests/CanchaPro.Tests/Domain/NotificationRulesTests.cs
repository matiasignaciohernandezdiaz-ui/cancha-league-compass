using CanchaPro.Application.Notifications;
using CanchaPro.Domain;
using CanchaPro.Domain.Security;

namespace CanchaPro.Tests.Domain;

public sealed class NotificationRulesTests
{
    private static readonly DateOnly Today = new(2027, 5, 10);
    private static readonly Guid A = Guid.NewGuid(), B = Guid.NewGuid(), C = Guid.NewGuid(), Ref = Guid.NewGuid();
    private static readonly Dictionary<Guid, string> Teams = new() { [A] = "Águilas", [B] = "Búhos" };
    private static readonly HashSet<string> None = [];

    private static Actor As(Guid? team = null, params Role[] roles) => new(Guid.NewGuid(), team, roles.ToHashSet());
    private static Actor Referee() => new(Ref, null, new HashSet<Role> { Role.Arbitro });

    private static NotificationMatch M(int days, Guid home, Guid away, MatchStatus status = MatchStatus.Programado, Guid? referee = null) =>
        new(Guid.NewGuid(), home, away, Today.AddDays(days), new(16, 30), status, referee);

    private static NotificationData Data(params NotificationMatch[] matches) => new(matches, Teams, [], []);

    private static string[] Ids(Actor actor, NotificationData data, IReadOnlySet<string>? read = null) =>
        NotificationRules.For(actor, data, Today, read ?? None).Select(n => n.Id).ToArray();

    [Fact]
    public void ArbitroVePartidosAsignadosAbiertosSinRepetirComoProximo()
    {
        var mine = M(2, A, B, referee: Ref);
        var live = M(-1, A, B, MatchStatus.EnVivo, Ref);
        var done = M(-5, A, B, MatchStatus.Finalizado, Ref);
        var cancelled = M(1, A, B, MatchStatus.Cancelado, Ref);
        var other = M(3, A, B, referee: Guid.NewGuid());
        var list = NotificationRules.For(Referee(), Data(mine, live, done, cancelled, other), Today, None);
        Assert.Equal([$"proximo:{other.Id}", $"arbitro:{mine.Id}", $"arbitro:{live.Id}"], list.Select(n => n.Id));
        var assigned = list.Single(n => n.Id == $"arbitro:{mine.Id}");
        Assert.Equal((NotificationKind.Arbitro, "Partido asignado", "Águilas vs Búhos · 2027-05-12 16:30", mine.Id),
            (assigned.Kind, assigned.Title, assigned.Description, assigned.MatchId));
    }

    [Fact]
    public void OrganizacionVePartidosVencidosYVentanaDeSieteDias()
    {
        var overdue = M(-1, A, C);
        var todayMatch = M(0, A, B);
        var last = M(7, A, B);
        var late = M(8, A, B);
        var data = Data(overdue, todayMatch, last, late);
        Assert.Equal([$"proximo:{last.Id}", $"proximo:{todayMatch.Id}", $"cerrar:{overdue.Id}"], Ids(As(null, Role.Organizador), data));
        Assert.Contains("Equipo eliminado", NotificationRules.For(As(null, Role.Admin), data, Today, None).Single(n => n.Kind == NotificationKind.Cerrar).Description, StringComparison.Ordinal);
        // Público: solo próximos, nunca los vencidos.
        Assert.Equal([$"proximo:{last.Id}", $"proximo:{todayMatch.Id}"], Ids(Actor.Public, data));
    }

    [Fact]
    public void DelegadoSoloPartidosDeSuEquipoSalvoOtroRolDePartido()
    {
        var own = M(1, A, B);
        var others = M(2, B, C);
        var data = Data(own, others);
        Assert.Equal([$"proximo:{own.Id}"], Ids(As(A, Role.Delegado), data));
        Assert.Empty(Ids(As(null, Role.Delegado), data));
        Assert.Equal(2, Ids(new Actor(Ref, A, new HashSet<Role> { Role.Delegado, Role.Arbitro }), data).Length);
        Assert.Equal(2, Ids(As(A, Role.Delegado, Role.Organizador), data).Length);
        // El equipo solo cuenta si tiene el rol de delegado.
        Assert.Equal(2, Ids(As(A, Role.Publico), data).Length);
    }

    [Fact]
    public void MultasYSancionesConFormatoLecturaYOrden()
    {
        var fine = new NotificationFine(Guid.NewGuid(), "Ana Pérez", 15000, Today.AddDays(-2));
        var sanction = new NotificationSanction("auto-roja-x", "Ana Pérez", "Tarjeta roja", Today.AddDays(-1));
        var data = new NotificationData([], Teams, [fine, fine], [sanction]);
        var list = NotificationRules.For(As(null, Role.Organizador), data, Today, new HashSet<string> { $"multa:{fine.Id}" });
        Assert.Equal(["sancion:auto-roja-x", $"multa:{fine.Id}"], list.Select(n => n.Id));
        Assert.Equal(("Multa pendiente", "Ana Pérez · $15.000", true, null), (list[1].Title, list[1].Description, list[1].Read, list[1].MatchId));
        Assert.Equal(("Sanción por cumplir", "Ana Pérez · Tarjeta roja", false), (list[0].Title, list[0].Description, list[0].Read));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(201)]
    public void LecturaRechazaListasVaciasOGrandes(int count) =>
        Assert.True(NotificationRules.Validate(new NotificationReadRequest(Enumerable.Range(0, count).Select(i => $"multa:{i}").ToList())).Any);

    [Fact]
    public void LecturaRechazaIdsMalFormados()
    {
        Assert.True(NotificationRules.Validate(new NotificationReadRequest(null)).Any);
        Assert.True(NotificationRules.Validate(new NotificationReadRequest(["sin-tipo"])).Any);
        Assert.True(NotificationRules.Validate(new NotificationReadRequest([$"multa:{new string('x', 75)}"])).Any);
        Assert.False(NotificationRules.Validate(new NotificationReadRequest([$"sancion:auto-amarillas-{Guid.NewGuid()}"])).Any);
    }
}
