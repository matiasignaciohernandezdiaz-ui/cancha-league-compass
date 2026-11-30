using CanchaPro.Application.Common;

namespace CanchaPro.Tests.Domain;

public sealed class TextNormalizeTests
{
    [Theory]
    [InlineData("Halcón", "halcon")]          // tildes
    [InlineData("HALCÓN", "halcon")]          // mayúsculas
    [InlineData("Peña", "pena")]              // ñ ≡ n
    [InlineData("  Halcón  ", "halcon")]      // espacios extremos
    [InlineData("\tHalcón\n", "halcon")]
    [InlineData("Copa  A", "copa  a")]        // espacios internos NO se compactan
    [InlineData("Ü ö ç", "u o c")]
    [InlineData("Halcón", "halcon")]    // forma descompuesta (combinante) ≡ precompuesta
    [InlineData("Straße", "straße")]          // ß no se convierte en ss
    [InlineData("Ｈalcon", "ｈalcon")]        // ancho completo NO se iguala al normal
    [InlineData("Halcon​", "halcon​")] // carácter de ancho cero se conserva (regla actual)
    [InlineData("⚽ Club", "⚽ club")]        // emoji
    [InlineData("", "")]
    public void ReglasActuales(string input, string expected) => Assert.Equal(expected, Text.Normalize(input));

    [Fact]
    public void EsIdempotenteYDeterminista()
    {
        foreach (var s in new[] { "Halcón", "Peña FC", "Straße", "Ｈ", "Copa  A" })
            Assert.Equal(Text.Normalize(s), Text.Normalize(Text.Normalize(s)));
    }

    [Fact]
    public void NuncaSuperaElLargoDeLaColumna()
    {
        // NameKey nvarchar(200); los nombres admiten como máximo 60 caracteres visibles.
        var worst = string.Concat(Enumerable.Repeat("İ́", 60));
        Assert.True(Text.Normalize(worst).Length <= 200);
    }
}
