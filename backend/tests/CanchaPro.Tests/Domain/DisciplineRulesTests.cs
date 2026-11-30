using CanchaPro.Application.Discipline;
using CanchaPro.Domain;

namespace CanchaPro.Tests.Domain;

public sealed class DisciplineRulesTests
{
    private static readonly Guid A = Guid.NewGuid(), B = Guid.NewGuid(), C = Guid.NewGuid();
    private static readonly Guid Liga = Guid.NewGuid(), Copa = Guid.NewGuid();
    private static readonly DateOnly Day = new(2027, 3, 1);

    private static DisciplineMatch M(Guid tournament, Guid home, Guid away, int days, int hour = 16) =>
        new(Guid.NewGuid(), tournament, home, away, Day.AddDays(days), new(hour, 0));

    private static DisciplineEvent E(DisciplineMatch m, MatchEventType type, Guid player, Guid team, int minute = 10) =>
        new(Guid.NewGuid(), m.Id, type, minute, DateTimeOffset.UnixEpoch, team, player);

    [Fact]
    public void RojaGeneraUnPartidoConEquipoDelEventoYPartidoDeOrigen()
    {
        var p = Guid.NewGuid();
        var m = M(Liga, A, B, 0);
        var red = E(m, MatchEventType.Roja, p, A);
        var s = Assert.Single(DisciplineRules.Automatic([m], [red]));
        Assert.Equal(new SanctionRecord($"auto-roja-{red.Id}", SanctionKind.Automatica, p, A, Liga, m.Id, 1, "Tarjeta roja", m.Date), s);
    }

    [Fact]
    public void CadaCincoAmarillasPorTorneoSinMezclarTorneos()
    {
        var p = Guid.NewGuid();
        var league = Enumerable.Range(0, 15).Select(i => M(Liga, A, B, i)).ToList();
        var cup = Enumerable.Range(0, 4).Select(i => M(Copa, A, C, i)).ToList();
        var events = league.Concat(cup).Select(m => E(m, MatchEventType.Amarilla, p, A)).ToList();
        var autos = DisciplineRules.Automatic(league.Concat(cup), events);
        Assert.Equal(["5 amarillas acumuladas", "10 amarillas acumuladas", "15 amarillas acumuladas"], autos.Select(s => s.Reason));
        Assert.All(autos, s => Assert.Equal((Liga, 1), (s.TournamentId, s.Matches)));
        Assert.Equal([league[4].Id, league[9].Id, league[14].Id], autos.Select(s => s.MatchId!.Value));
        Assert.All(autos, s => Assert.StartsWith("auto-amarillas-", s.Id, StringComparison.Ordinal));
    }

    [Fact]
    public void OrdenCronologicoYSinPartidosNoIncluidos()
    {
        var p = Guid.NewGuid();
        var late = M(Liga, A, B, 10);
        var early = M(Liga, A, B, 0);
        // Cuatro amarillas en el partido posterior y una en el anterior: la quinta es la del partido posterior.
        var events = new[] { E(early, MatchEventType.Amarilla, p, A) }
            .Concat(Enumerable.Range(1, 4).Select(i => E(late, MatchEventType.Amarilla, p, A, minute: i))).ToList();
        Assert.Equal(late.Id, Assert.Single(DisciplineRules.Automatic([late, early], events)).MatchId);
        // Eventos de partidos que no se entregan (no finalizados o de borradores) no cuentan.
        Assert.Empty(DisciplineRules.Automatic([early], events.Skip(1)));
    }

    [Fact]
    public void AvanceConPartidosPosterioresDelEquipoHistoricoYTope()
    {
        var p = Guid.NewGuid();
        var origin = M(Liga, A, B, 0);
        var sameDayLater = M(Liga, C, A, 0, hour: 20);
        var later = M(Liga, A, C, 7);
        var otherTeam = M(Liga, B, C, 8);
        var otherTournament = M(Copa, A, B, 9);
        var before = M(Liga, A, C, -7);
        var all = new[] { origin, sameDayLater, later, otherTeam, otherTournament, before };
        var s = new SanctionRecord("auto-roja-x", SanctionKind.Automatica, p, A, Liga, origin.Id, 3, "Tarjeta roja", origin.Date);
        Assert.Equal(new SanctionProgress(2, 1, false), DisciplineRules.Progress(s, all));
        Assert.Equal(new SanctionProgress(1, 0, true), DisciplineRules.Progress(s with { Matches = 1 }, all));
        // Solo cuentan los partidos del equipo guardado en la sanción, no los de otro equipo.
        Assert.Equal(new SanctionProgress(1, 2, false), DisciplineRules.Progress(s with { TeamId = B }, all));
    }

    [Fact]
    public void AvanceDeManualDesdeElDiaSiguienteASuFecha()
    {
        var all = new[] { M(Liga, A, B, 0), M(Liga, A, B, 1), M(Liga, B, A, 2) };
        var s = new SanctionRecord(Guid.NewGuid().ToString(), SanctionKind.Manual, Guid.NewGuid(), A, Liga, null, 5, "Conducta", Day);
        Assert.Equal(new SanctionProgress(2, 3, false), DisciplineRules.Progress(s, all));
    }

    [Theory]
    [InlineData(0, "x", true, "matches")]
    [InlineData(21, "x", true, "matches")]
    [InlineData(1, "   ", true, "reason")]
    [InlineData(1, null, true, "reason")]
    [InlineData(1, "x", false, "date")]
    public void ValidacionDeSancion(int matches, string? reason, bool withDate, string field)
    {
        var r = new SanctionRequest(Guid.NewGuid(), Guid.NewGuid(), matches, reason, withDate ? Day : null);
        Assert.True(DisciplineRules.Validate(r).Items.ContainsKey(field));
    }

    [Fact]
    public void ValidacionDeSancionLimites()
    {
        Assert.False(DisciplineRules.Validate(new SanctionRequest(A, Liga, 20, new string('x', 120), Day)).Any);
        Assert.True(DisciplineRules.Validate(new SanctionRequest(A, Liga, 1, new string('x', 121), Day)).Items.ContainsKey("reason"));
        var empty = DisciplineRules.Validate(new SanctionRequest(Guid.Empty, null, null, "x", Day)).Items;
        Assert.True(empty.ContainsKey("playerId") && empty.ContainsKey("tournamentId") && empty.ContainsKey("matches"));
    }

    [Theory]
    [InlineData(true, true, 1000, "playerId")]
    [InlineData(false, false, 1000, "playerId")]
    [InlineData(true, false, 0, "amount")]
    [InlineData(false, true, 10_000_001, "amount")]
    public void ValidacionDeMulta(bool player, bool team, int amount, string field)
    {
        var r = new FineRequest(player ? Guid.NewGuid() : null, team ? Guid.NewGuid() : null, amount, "Atraso", Day, null);
        Assert.True(DisciplineRules.Validate(r).Items.ContainsKey(field));
    }

    [Fact]
    public void MultaValidaEnLosLimites()
    {
        Assert.False(DisciplineRules.Validate(new FineRequest(null, A, 1, "x", Day, null)).Any);
        Assert.False(DisciplineRules.Validate(new FineRequest(A, null, 10_000_000, new string('x', 120), Day, FineStatus.Pagada)).Any);
        Assert.True(DisciplineRules.Validate(new FineRequest(A, null, 100, "x", null, null)).Items.ContainsKey("date"));
    }
}
