using System.Buffers.Binary;

namespace StarXelem.Services.Planet;

/// <summary>
/// Décodeur d'un canal BC4 (blocs de 8 octets : deux extrêmes, puis 16 index de 3 bits).
/// </summary>
/// <remarks>
/// Une texture à deux canaux (format BC5, comme les <c>_data.dds</c>
/// des écosystèmes) se lit avec un pas de 16 octets et un décalage de 0 (premier canal) ou de 8 (second canal).
/// </remarks>
public static class Bc4Decoder
{
    // poids du second extrême dans la palette du jeu, en 257es
    private static readonly int[] EightLevelWeights = [0, 257, 36, 72, 113, 144, 185, 221];
    private static readonly int[] SixLevelWeights = [0, 257, 48, 96, 161, 209];

    /// <summary>
    /// Décode un canal en valeurs de 0 à 65 535, ligne par ligne (<c>valeur[y * largeur + x]</c>).
    /// </summary>
    /// <remarks>
    /// Palette entière du jeu (<c>0x142a047a0</c>, <c>w_PlanetTextures_BC5PaletteRounding</c> = 2 par défaut) : poids en 257<sup>es</sup>, et non en
    /// septièmes ou en cinquièmes exacts.
    /// </remarks>
    /// <param name="data">Données brutes du niveau de détail (fichier <c>.dds.N</c>, sans en-tête).</param>
    /// <param name="width">Largeur en pixels (multiple de 4).</param>
    /// <param name="height">Hauteur en pixels (multiple de 4).</param>
    /// <param name="stride">Taille d'un bloc : 8 pour du BC4, 16 pour du BC5.</param>
    /// <param name="offset">Décalage du canal dans le bloc.</param>
    public static ushort[] Decode(ReadOnlySpan<byte> data, int width, int height, int stride = 8, int offset = 0)
    {
        var bw = width / 4;
        var bh = height / 4;
        if (data.Length < bw * bh * stride)
        {
            throw new ArgumentException($"Texture BC4 trop courte : {data.Length} octets pour {width}×{height} (pas {stride}).", nameof(data));
        }

        var result = new ushort[width * height];
        Span<ushort> pal = stackalloc ushort[8];
        for (var by = 0; by < bh; by++)
        {
            for (var bx = 0; bx < bw; bx++)
            {
                var block = data.Slice((by * bw + bx) * stride + offset, 8);
                FillPalette(block[0], block[1], pal);

                ulong bits = 0;
                for (var i = 0; i < 6; i++)
                {
                    bits |= (ulong)block[2 + i] << (8 * i);
                }

                for (var i = 0; i < 16; i++)
                {
                    var px = bx * 4 + (i & 3);
                    var py = by * 4 + (i >> 2);
                    result[py * width + px] = pal[(int)((bits >> (3 * i)) & 7)];
                }
            }
        }
        return result;
    }

    /// <summary>
    /// Décode un fichier BC4 en octets (<c>valeur[y * largeur + x]</c>), palette exacte arrondie au plus proche : textures de relief <c>_displ</c>,
    /// que le jeu lit sans la palette de <see cref="Decode"/>.
    /// </summary>
    public static byte[] DecodeToBytes(ReadOnlySpan<byte> data, int width, int height)
    {
        const int blockSize = 8;
        var bw = width / 4;
        var bh = height / 4;
        if (data.Length < bw * bh * blockSize)
        {
            throw new ArgumentException($"Texture BC4 trop courte : {data.Length} octets pour {width}×{height}.", nameof(data));
        }

        var result = new byte[width * height];
        Span<byte> pal = stackalloc byte[8];
        for (var b = 0; b < bw * bh; b++)
        {
            var block = data.Slice(b * blockSize, blockSize);
            int e0 = block[0], e1 = block[1];
            pal[0] = (byte)e0;
            pal[1] = (byte)e1;
            var parts = e0 > e1 ? 7 : 5;
            for (var k = 1; k < parts; k++)
            {
                pal[k + 1] = (byte)(((parts - k) * e0 + k * e1 + parts / 2) / parts);
            }
            if (e0 <= e1)
            {
                pal[6] = 0;
                pal[7] = byte.MaxValue;
            }

            var bits = BinaryPrimitives.ReadUInt64LittleEndian(block) >> 16;
            var origin = b / bw * 4 * width + b % bw * 4;
            for (var i = 0; i < 16; i++)
            {
                result[origin + (i >> 2) * width + (i & 3)] = pal[(int)((bits >> (3 * i)) & 7)];
            }
        }
        return result;
    }

    private static void FillPalette(byte e0, byte e1, Span<ushort> pal)
    {
        var weights = e0 > e1 ? EightLevelWeights : SixLevelWeights;
        for (var k = 0; k < weights.Length; k++)
        {
            pal[k] = (ushort)((257 - weights[k]) * e0 + weights[k] * e1);
        }
        if (e0 <= e1)
        {
            pal[6] = 0;
            pal[7] = ushort.MaxValue;
        }
    }
}
