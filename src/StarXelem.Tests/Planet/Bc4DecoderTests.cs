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

    /// <summary>Palette du jeu, en 257<sup>es</sup> : 200 × 257 = 51 400 et 100 × 257 = 25 700.</summary>
    [Fact]
    public void Palette_a_huit_niveaux_quand_e0_superieur_a_e1()
    {
        var v = Bc4Decoder.Decode(Block(200, 100), 4, 4);

        Assert.Equal(51_400, v[0]);
        Assert.Equal(25_700, v[1]);
        Assert.Equal((257 - 221) * 200 + 221 * 100, v[2]); // 114,01 sur 255, et non 800 / 7 = 114,29
        Assert.All(v.Skip(3), x => Assert.Equal(51_400, x));
    }

    [Fact]
    public void Palette_a_six_niveaux_plus_0_et_65535_sinon()
    {
        var v = Bc4Decoder.Decode(Block(100, 200), 4, 4);

        Assert.Equal(25_700, v[0]);
        Assert.Equal(51_400, v[1]);
        Assert.Equal(65_535, v[2]);
    }

    /// <summary>Poids du second extrême pour chacun des huit index, dans l'ordre du bloc.</summary>
    [Theory]
    [InlineData(255, 0, new[] { 257, 0, 221, 185, 144, 113, 72, 36 })]
    [InlineData(0, 255, new[] { 0, 257, 48, 96, 161, 209, 0, 257 })]
    public void Poids_de_la_palette_du_jeu(int e0, int e1, int[] weights)
    {
        var block = Block((byte)e0, (byte)e1);
        ulong bits = 0;
        for (var i = 0; i < 8; i++)
        {
            bits |= (ulong)i << (3 * i);
        }
        for (var i = 0; i < 6; i++)
        {
            block[2 + i] = (byte)(bits >> (8 * i));
        }

        var v = Bc4Decoder.Decode(block, 4, 4);

        Assert.Equal(weights.Select(w => (ushort)(w * 255)), v.Take(8));
    }

    [Fact]
    public void Lit_le_second_canal_d_un_bloc_BC5()
    {
        var data = Block(10, 20).Concat(Block(200, 100)).ToArray();

        Assert.Equal(10 * 257, Bc4Decoder.Decode(data, 4, 4, stride: 16, offset: 0)[0]);
        Assert.Equal(200 * 257, Bc4Decoder.Decode(data, 4, 4, stride: 16, offset: 8)[0]);
    }

    /// <summary>Textures de relief : palette exacte, arrondie à l'octet le plus proche, sans les poids en 257<sup>es</sup>.</summary>
    [Theory]
    [InlineData(200, 100, 200, 100, 114)] // 800 / 7 = 114,29
    [InlineData(100, 200, 100, 200, 255)]
    public void Palette_exacte_des_textures_de_relief(int e0, int e1, int first, int second, int third)
    {
        Assert.Equal([first, second, third, first], Bc4Decoder.DecodeToBytes(Block((byte)e0, (byte)e1), 4, 4).Take(4).Select(b => (int)b));
    }
}
