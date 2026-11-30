using CanchaPro.Application.Matches;
using CanchaPro.Application.Statistics;
using CanchaPro.Domain;

namespace CanchaPro.Tests.Domain;

public sealed class StatisticsRulesTests
{
    private static readonly Guid A = new(1, 0, 0, new byte[8]), B = new(2, 0, 0, new byte[8]), C = new(3, 0, 0, new byte[8]);
    private static readonly DateOnly Day = new(2027, 1, 1);

    private static FinishedMatch M(Guid id, Guid home, Guid away, int hg, int ag) => new(id, home, away, Day, new(16, 0), new Score(hg, ag));

    [Fact]
    public void JugadoresPartidosPorConvocatoriaGolesSinAutogolYTarjetas()
    {
        var (m1, m2, other) = (Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid());
        var (p1, p2, p3) = (Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid());
        var players = new[] { new PlayerName(p1, "Ana", "Pérez"), new PlayerName(p2, "Bea", "Álvarez"), new PlayerName(p3, "Cata", "Zúñiga") };
        var matches = new[] { M(m1, A, B, 1, 0), M(m2, A, B, 0, 0) };
        var squads = new[] { new SquadEntry(m1, p1), new SquadEntry(m2, p1), new SquadEntry(m1, p2), new SquadEntry(other, p3) };
        var events = new[]
        {
            new StatEvent(m1, MatchEventType.Gol, A, p1, p2),
            new StatEvent(m1, MatchEventType.Autogol, B, p2, null),
            new StatEvent(m2, MatchEventType.Amarilla, A, p1, null),
            new StatEvent(m2, MatchEventType.Roja, A, p2, null),
            new StatEvent(other, MatchEventType.Gol, A, p3, null), // partido no finalizado: no cuenta
        };
        var stats = StatisticsRules.Players(players, matches, squads, events);
        Assert.Equal([p1, p2], stats.Select(s => s.PlayerId));
        Assert.Equal(new PlayerStatsDto(p1, 2, 1, 0, 1, 0), stats[0]);
        Assert.Equal(new PlayerStatsDto(p2, 1, 0, 1, 0, 1), stats[1]);
    }

    [Fact]
    public void JugadoresEmpatadosPorApellidoEnEspanolYDesempateEstable()
    {
        var m = Guid.NewGuid();
        var ids = Enumerable.Range(0, 4).Select(_ => Guid.NewGuid()).ToArray();
        var players = new[]
        {
            new PlayerName(ids[0], "Luis", "Ñuñez"), new PlayerName(ids[1], "Luis", "Nuñez"),
            new PlayerName(ids[2], "Ana", "Álvarez"), new PlayerName(ids[3], "Bea", "Álvarez"),
        };
        var stats = StatisticsRules.Players(players, [M(m, A, B, 0, 0)], ids.Select(id => new SquadEntry(m, id)), []);
        Assert.Equal([ids[2], ids[3], ids[1], ids[0]], stats.Select(s => s.PlayerId)); // Álvarez Ana, Álvarez Bea, Nuñez, Ñuñez
    }

    [Fact]
    public void EquiposTarjetasVallasYPorcentaje()
    {
        var (m1, m2, m3) = (Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid());
        var matches = new[] { M(m1, A, B, 2, 0), M(m2, B, A, 1, 1), M(m3, A, B, 0, 3) };
        var events = new[] { new StatEvent(m1, MatchEventType.Amarilla, B, Guid.NewGuid(), null), new StatEvent(m2, MatchEventType.Roja, A, Guid.NewGuid(), null) };
        var rows = StatisticsRules.Teams([A, B, C], matches, events);
        Assert.Equal(2, rows.Count); // C no jugó
        var a = rows.Single(r => r.TeamId == A);
        Assert.Equal((3, 1, 1, 1, 3, 4, 4, 0, 1, 1, 33), (a.Played, a.Won, a.Drawn, a.Lost, a.GoalsFor, a.GoalsAgainst, a.Points, a.Yellow, a.Red, a.CleanSheets, a.WinRate));
        var b = rows.Single(r => r.TeamId == B);
        Assert.Equal((1, 0, 1), (b.Yellow, b.Red, b.CleanSheets));
    }

    [Theory]
    [InlineData(1, 2, 50)]
    [InlineData(1, 8, 13)]   // 12,5 → 13
    [InlineData(3, 8, 38)]   // 37,5 → 38
    [InlineData(2, 3, 67)]
    [InlineData(0, 0, 0)]
    public void PorcentajeDeVictoriasRedondeaMediosHaciaArriba(int won, int played, int expected) =>
        Assert.Equal(expected, StatisticsRules.WinRate(won, played));
}
