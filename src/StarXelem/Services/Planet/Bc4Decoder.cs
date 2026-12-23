namespace StarXelem.Services.Planet;

/// <summary>
/// Décodeur d'un canal BC4 (blocs de 8 octets : deux extrêmes, puis 16 index de 3 bits).
/// </summary>
/// <remarks>
/// Copie exacte de <c>bc.py</c> (scripts Python de la simulation de Nyx I) : la palette est calculée en simple précision,
/// pour retrouver au bit près les valeurs de référence. Une texture à deux canaux (format BC5, comme les <c>_data.dds</c>
/// des écosystèmes) se lit avec un pas de 16 octets et un décalage de 0 (premier canal) ou de 8 (second canal).
/// </remarks>
public static class Bc4Decoder
{
    /// <summary>
    /// Décode un canal en valeurs de 0 à 255, ligne par ligne (<c>valeur[y * largeur + x]</c>).
    /// </summary>
    /// <param name="data">Données brutes du niveau de détail (fichier <c>.dds.N</c>, sans en-tête).</param>
    /// <param name="width">Largeur en pixels (multiple de 4).</param>
    /// <param name="height">Hauteur en pixels (multiple de 4).</param>
    /// <param name="stride">Taille d'un bloc : 8 pour du BC4, 16 pour du BC5.</param>
    /// <param name="offset">Décalage du canal dans le bloc.</param>
    public static float[] Decode(ReadOnlySpan<byte> data, int width, int height, int stride = 8, int offset = 0)
    {
        var bw = width / 4;
        var bh = height / 4;
        if (data.Length < bw * bh * stride)
        {
            throw new ArgumentException($"Texture BC4 trop courte : {data.Length} octets pour {width}×{height} (pas {stride}).", nameof(data));
        }

        var result = new float[width * height];
        Span<float> pal = stackalloc float[8];
        for (var by = 0; by < bh; by++)
        {
            for (var bx = 0; bx < bw; bx++)
            {
                var block = data.Slice((by * bw + bx) * stride + offset, 8);
                float e0 = block[0];
                float e1 = block[1];
                pal[0] = e0;
                pal[1] = e1;
                if (e0 > e1)
                {
                    for (var k = 1; k <= 6; k++)
                    {
                        pal[k + 1] = ((7 - k) * e0 + k * e1) / 7f;
                    }
                }
                else
                {
                    for (var k = 1; k <= 4; k++)
                    {
                        pal[k + 1] = ((5 - k) * e0 + k * e1) / 5f;
                    }
                    pal[6] = 0f;
                    pal[7] = 255f;
                }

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
    /// Comme <see cref="Decode"/>, puis tronque chaque valeur en octet (comme <c>astype(np.uint8)</c>).
    /// </summary>
    public static byte[] DecodeBytes(ReadOnlySpan<byte> data, int width, int height, int stride = 8, int offset = 0)
    {
        var f = Decode(data, width, height, stride, offset);
        var b = new byte[f.Length];
        for (var i = 0; i < f.Length; i++)
        {
            b[i] = (byte)f[i];
        }
        return b;
    }
}
