using StarXelem.Services.Planet;

namespace StarXelem.Tests.Planet;

/// <summary>Position des points candidats : grille de 16 cm, numéro de cellule en simple précision, bords des faces.</summary>
[Collection(Nyx1Collection.Name)]
public class PlanetSpawnLatticeTests(Nyx1Fixture fx)
{
    /// <summary>
    /// Loin du centre d'une face, l'arrondi en simple précision donne les derniers centimètres d'une cellule à la suivante. Le premier cas est le quatrième
    /// rocher de l'amas de trois sadaryx trouvé par des joueurs (2027-01-01) : à 7,615 m sur 7,629, il sort de la cellule gagnante.
    /// </summary>
    [Theory]
    [InlineData(-386_856.0935, -50_706)]
    [InlineData(-386_859.9085, -50_707)]
    [InlineData(-364_929.2136, -47_833)]
    [InlineData(7.615, 0)]
    public void Numero_de_cellule_en_simple_precision(double position, int cell) => Assert.Equal(cell, new PlanetGrid(1_000_000).SpawnCell(position));

    [Fact]
    public void Un_point_recale_bouge_peu_et_ne_bouge_plus()
    {
        Assert.SkipUnless(fx.Available, fx.SkipReason);

        var lattice = new PlanetSpawnLattice(fx.Terrain);
        var tileSize = fx.Terrain.Grid.TileSize;
        var rnd = new Random(5);
        foreach (var (tileX, tileY) in new[] { (0, 0), (-3170, -2990), (8191, 8191), (-8192, -8192), (-8192, 8191) })
        {
            for (var face = 0; face < 6; face++)
            {
                var frame = lattice.Frame(face, tileX, tileY);
                for (var i = 0; i < 50; i++)
                {
                    double u = (tileX + rnd.NextDouble()) * tileSize, v = (tileY + rnd.NextDouble()) * tileSize;
                    var (su, sv) = frame.Snap(u, v);
                    Assert.InRange(Math.Abs(su - u), 0, PlanetSpawnLattice.MaxShift);
                    Assert.InRange(Math.Abs(sv - v), 0, PlanetSpawnLattice.MaxShift);

                    var (again, againV) = frame.Snap(su, sv);
                    Assert.InRange(Math.Abs(again - su), 0, .07); // seul reste l'arrondi de la position, un seizième de mètre au bord de la face
                    Assert.InRange(Math.Abs(againV - sv), 0, .07);
                }
            }
        }
    }

    /// <summary>La marge de recherche autour d'une cellule du bord ne doit pas sortir de la face.</summary>
    [Fact]
    public void Cellules_au_bord_des_faces()
    {
        Assert.SkipUnless(fx.Available, fx.SkipReason);

        const int first = -PlanetGrid.CellsPerSide / 2, last = PlanetGrid.CellsPerSide / 2 - 1;
        var placement = new PlanetRockPlacement(fx.Terrain, fx.Catalog);
        foreach (var draw in fx.Draws.Where(d => d.Index is 3 or 14))
        {
            var cells = from face in Enumerable.Range(0, 6)
                from along in Enumerable.Range(0, 64).Select(i => first + i * 4096)
                from cell in new[] { (first, along), (last, along), (along, first), (along, last), (last, last) }
                select new PlanetWinningCell((byte)face, cell.Item1, cell.Item2, (byte)draw.Index);
            var rocks = placement.Place(draw, cells.ToArray());
            Assert.All(rocks, r => Assert.True(Math.Abs(r.U) <= fx.Terrain.Radius + .1 && Math.Abs(r.V) <= fx.Terrain.Radius + .1));
        }
    }
}
