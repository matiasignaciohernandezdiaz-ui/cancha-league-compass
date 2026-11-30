using CanchaPro.Application.Tournaments;
using CanchaPro.Domain;

namespace CanchaPro.Tests.Domain;

/// <summary>Todos contra todos, siembra y fechas del calendario.</summary>
public sealed class FixturesTests
{
    private static List<Guid> Ids(int n) => Enumerable.Range(1, n).Select(i => new Guid(i, 0, 0, new byte[8])).ToList();

    [Theory]
    [InlineData(2)]
    [InlineData(4)]
    [InlineData(5)]
    [InlineData(8)]
    public void TodosContraTodosCadaParUnaVezYLocaliaEquilibrada(int n)
    {
        var ids = Ids(n);
        var rounds = Fixtures.RoundRobin(ids);
        Assert.Equal(n % 2 == 0 ? n - 1 : n, rounds.Count);
        var pairs = rounds.SelectMany(r => r).ToList();
        Assert.Equal(n * (n - 1) / 2, pairs.Count);
        Assert.Equal(pairs.Count, pairs.Select(p => p.Home.CompareTo(p.Away) < 0 ? (p.Home, p.Away) : (p.Away, p.Home)).Distinct().Count());
        foreach (var r in rounds) Assert.Equal(r.Count * 2, r.SelectMany(p => new[] { p.Home, p.Away }).Distinct().Count()); // nadie juega dos veces por jornada
        var homes = ids.Select(id => pairs.Count(p => p.Home == id)).ToList();
        // Con número par el algoritmo equilibra la localía a ±1; con impar (descansos) a ±2.
        Assert.True(homes.Max() - homes.Min() <= (n % 2 == 0 ? 1 : 2));
    }

    [Fact]
    public void TodosContraTodosResultadoDeReferencia()
    {
        // Resultado de referencia para cuatro equipos.
        var (a, b, c, d) = (Ids(4)[0], Ids(4)[1], Ids(4)[2], Ids(4)[3]);
        var rounds = Fixtures.RoundRobin([a, b, c, d]);
        Assert.Equal([(a, d), (b, c)], rounds[0]);
        Assert.Equal([(c, a), (d, b)], rounds[1]);
        Assert.Equal([(a, b), (c, d)], rounds[2]);
    }

    [Fact]
    public void SiembraPrimeroContraUltimo()
    {
        var ids = Ids(8);
        Assert.Equal((ids[0], ids[7]), Fixtures.SeedPairs(ids)[0]);
        Assert.Equal((ids[3], ids[4]), Fixtures.SeedPairs(ids)[3]);
    }

    [Fact]
    public void CalendarioFueraDeFechasEsError()
    {
        var start = new DateOnly(2027, 1, 1);
        var (ok, _) = Fixtures.Schedule(TournamentFormat.Liga, start, start.AddDays(14), Ids(4), null);
        Assert.NotNull(ok);
        Assert.Equal(new DateOnly(2027, 1, 15), ok.Max(m => m.Date));
        var (none, error) = Fixtures.Schedule(TournamentFormat.Liga, start, start.AddDays(13), Ids(4), null);
        Assert.Null(none);
        Assert.Contains("2027-01-15", error, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(TournamentFormat.Liga, 1, null, null, "al menos 2")]
    [InlineData(TournamentFormat.Eliminacion, 6, null, null, "hay 6")]
    [InlineData(TournamentFormat.Grupos, 12, 3, 1, "(3)")]
    [InlineData(TournamentFormat.Grupos, 6, 2, 3, "menos que")]
    [InlineData(TournamentFormat.Grupos, 3, 2, 1, "al menos 4")]
    public void ReglasDeFormato(TournamentFormat f, int teams, int? g, int? q, string expected)
    {
        Assert.Contains(expected, TournamentRules.FormatRuleError(f, teams, g, q), StringComparison.Ordinal);
        Assert.Null(TournamentRules.FormatRuleError(TournamentFormat.Grupos, 6, 2, 2)); // 2×2 = 4 clasificados
    }
}
