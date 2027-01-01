using StarXelem.Services.Planet;

namespace StarXelem.Tests.Planet;

public class PlanetTerrainHashTests
{
    /// <summary>Valeurs de référence du hachage du shader, calculées par numpy en simple précision, avec l'ordre des additions du jeu.</summary>
    [Theory]
    [InlineData(0.0, 0.0, 0.0, 0.0)]
    [InlineData(1.0, 2.0, 0.2332763671875, 0.0977935791015625)]
    [InlineData(-5.0, 7.0, 0.43994140625, 0.58642578125)]
    [InlineData(1234.0, -4321.0, 0.1182861328125, 0.083984375)]
    [InlineData(43690.0, 21845.0, 0.0117034912109375, 0.9891204833984375)]
    public void Hash3_egale_le_shader_au_bit_pres(double x, double y, double o1, double o2)
    {
        var (a, b) = PlanetTerrain.Hash3(x, y);

        Assert.Equal(o1, a);
        Assert.Equal(o2, b);
    }
}
