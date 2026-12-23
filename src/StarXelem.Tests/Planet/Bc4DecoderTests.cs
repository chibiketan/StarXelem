using StarXelem.Services.Planet;

namespace StarXelem.Tests.Planet;

public class Bc4DecoderTests
{
    /// <summary>Bloc de 8 octets : extrêmes, puis 16 index de 3 bits (pixel 1 → index 1, pixel 2 → index 7, les autres → 0).</summary>
    private static byte[] Block(byte e0, byte e1)
    {
        ulong bits = (1UL << 3) | (7UL << 6);
        var b = new byte[8];
        b[0] = e0;
        b[1] = e1;
        for (var i = 0; i < 6; i++)
        {
            b[2 + i] = (byte)(bits >> (8 * i));
        }
        return b;
    }

    [Fact]
    public void Palette_a_huit_niveaux_quand_e0_superieur_a_e1()
    {
        var v = Bc4Decoder.Decode(Block(200, 100), 4, 4);

        Assert.Equal(200f, v[0]);
        Assert.Equal(100f, v[1]);
        Assert.Equal((1 * 200f + 6 * 100f) / 7f, v[2]);
        Assert.All(v.Skip(3), x => Assert.Equal(200f, x));
    }

    [Fact]
    public void Palette_a_six_niveaux_plus_0_et_255_sinon()
    {
        var v = Bc4Decoder.Decode(Block(100, 200), 4, 4);

        Assert.Equal(100f, v[0]);
        Assert.Equal(200f, v[1]);
        Assert.Equal(255f, v[2]);
    }

    [Fact]
    public void Lit_le_second_canal_d_un_bloc_BC5()
    {
        var data = Block(10, 20).Concat(Block(200, 100)).ToArray();

        var first = Bc4Decoder.DecodeBytes(data, 4, 4, stride: 16, offset: 0);
        var second = Bc4Decoder.DecodeBytes(data, 4, 4, stride: 16, offset: 8);

        Assert.Equal(10, first[0]);
        Assert.Equal(200, second[0]);
        Assert.Equal(114, second[2]); // (200 + 6 × 100) / 7 = 114,28…, tronqué comme astype(np.uint8)
    }
}
