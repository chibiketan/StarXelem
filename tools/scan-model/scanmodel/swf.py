"""Lecture des polices d'un SWF Scaleform (``Data\\UI\\fonts\\Shared\\fonts_en.swf`` de Star Citizen).

Le fichier est un SWF compressé zlib (``CWS``) contenant des balises ``DefineFont3`` standard : carré EM de 20480
unités, contours en courbes quadratiques, table de codes 16 bits, avances par glyphe.
"""
import struct
import zlib

import numpy as np
from PIL import Image, ImageDraw

EM = 1024 * 20
DEFINE_FONT3 = 75
EXPORT_ASSETS = 56


def _read_tags(path):
    raw = open(path, 'rb').read()
    sig = raw[:3]
    if sig in (b'CWS', b'CFX'):
        body = zlib.decompress(raw[8:])
    elif sig in (b'FWS', b'GFX'):
        body = raw[8:]
    else:
        raise ValueError(f'Signature SWF inconnue : {sig!r}')
    nbits = body[0] >> 3
    pos = (5 + 4 * nbits + 7) // 8 + 4  # RECT de l'image + cadence + nombre d'images
    while pos < len(body):
        code_len, = struct.unpack_from('<H', body, pos)
        pos += 2
        code, length = code_len >> 6, code_len & 0x3F
        if length == 0x3F:
            length, = struct.unpack_from('<I', body, pos)
            pos += 4
        yield code, body[pos:pos + length]
        pos += length
        if code == 0:
            break


class _BitReader:
    def __init__(self, data):
        self.data, self.byte, self.bit = data, 0, 0

    def ub(self, n):
        v = 0
        for _ in range(n):
            v = (v << 1) | ((self.data[self.byte] >> (7 - self.bit)) & 1)
            self.bit += 1
            if self.bit == 8:
                self.bit, self.byte = 0, self.byte + 1
        return v

    def sb(self, n):
        if n == 0:
            return 0
        v = self.ub(n)
        return v - (1 << n) if v & (1 << (n - 1)) else v


def _parse_shape(data):
    """Contours (listes de points en unités EM, y vers le bas), courbes quadratiques aplaties en 8 segments."""
    r = _BitReader(data)
    fill_bits, line_bits = r.ub(4), r.ub(4)
    x = y = 0
    contours, cur = [], None
    while True:
        if r.ub(1) == 0:
            new_styles, ls, fs1, fs0, move = r.ub(1), r.ub(1), r.ub(1), r.ub(1), r.ub(1)
            if not (new_styles or ls or fs1 or fs0 or move):
                break
            if move:
                n = r.ub(5)
                x, y = r.sb(n), r.sb(n)
                cur = [(x, y)]
                contours.append(cur)
            if fs0:
                r.ub(fill_bits)
            if fs1:
                r.ub(fill_bits)
            if ls:
                r.ub(line_bits)
        else:
            straight = r.ub(1)
            n = r.ub(4) + 2
            if cur is None:
                cur = [(x, y)]
                contours.append(cur)
            if straight:
                if r.ub(1):
                    x, y = x + r.sb(n), y + r.sb(n)
                elif r.ub(1):
                    y += r.sb(n)
                else:
                    x += r.sb(n)
                cur.append((x, y))
            else:
                cx, cy = x + r.sb(n), y + r.sb(n)
                ax, ay = cx + r.sb(n), cy + r.sb(n)
                for i in range(1, 9):
                    t = i / 8
                    cur.append(((1 - t) ** 2 * x + 2 * (1 - t) * t * cx + t * t * ax,
                                (1 - t) ** 2 * y + 2 * (1 - t) * t * cy + t * t * ay))
                x, y = ax, ay
    return [c for c in contours if len(c) >= 3]


class Font:
    """Police ``DefineFont3`` : contours, avances et métriques des glyphes."""

    def __init__(self, data):
        self.id, flags, _lang, namelen = struct.unpack_from('<HBBB', data, 0)
        self.name = data[5:5 + namelen].split(b'\0')[0].decode('latin-1')
        p = 5 + namelen
        n, = struct.unpack_from('<H', data, p)
        p += 2
        fmt, size = ('<I', 4) if flags & 0x08 else ('<H', 2)
        offsets = [struct.unpack_from(fmt, data, p + i * size)[0] for i in range(n)]
        code_off, = struct.unpack_from(fmt, data, p + n * size)
        ends = offsets[1:] + [code_off]
        glyphs = [_parse_shape(data[p + o:p + e]) for o, e in zip(offsets, ends)]
        cp = p + code_off
        codes = [struct.unpack_from('<H', data, cp + 2 * i)[0] for i in range(n)]
        if not flags & 0x80:
            raise ValueError(f'Police {self.name} sans métriques (HasLayout)')
        lp = cp + 2 * n
        self.ascent, self.descent, _leading = struct.unpack_from('<hhh', data, lp)
        lp += 6
        advances = [struct.unpack_from('<h', data, lp + 2 * i)[0] for i in range(n)]
        self.glyphs = {chr(c): (glyphs[i], advances[i]) for i, c in enumerate(codes)}

    def render_glyph(self, ch, px_per_em):
        """Masque antirepliqué (L, 255 = encre) d'un glyphe : (image, x de l'origine, y de la ligne de base, avance en px).

        Remplissage pair-impair par OU exclusif des contours, sur-échantillonné 4×.
        """
        contours, advance = self.glyphs[ch]
        s = px_per_em / EM * 4
        pts = np.array([pt for c in contours for pt in c], dtype=np.float64)
        pad = 8
        x0, y0 = np.floor(pts.min(0) * s) - pad
        x1, y1 = np.ceil(pts.max(0) * s) + pad
        w, h = int(x1 - x0), int(y1 - y0)
        acc = np.zeros((h, w), np.uint8)
        for c in contours:
            mask = Image.new('L', (w, h), 0)
            ImageDraw.Draw(mask).polygon([(px * s - x0, py * s - y0) for px, py in c], fill=1)
            acc ^= np.asarray(mask)
        img = Image.fromarray(acc * 255).resize((w // 4, h // 4), Image.BOX)
        return img, -x0 / 4, -y0 / 4, advance * px_per_em / EM


def load_exported_fonts(path, exports):
    """Charge les polices par leur nom d'export (``$Billboard``…), celui des fiches de police du DataCore.

    Renvoie un dictionnaire nom d'export → ``Font`` ; lève une ``KeyError`` si l'un des noms n'est pas exporté.
    """
    wanted, fonts, ids = set(exports), {}, {}
    for code, data in _read_tags(path):
        if code == DEFINE_FONT3:
            font_id, = struct.unpack_from('<H', data, 0)
            fonts[font_id] = data
        elif code == EXPORT_ASSETS:
            count, = struct.unpack_from('<H', data, 0)
            p = 2
            for _ in range(count):
                tag_id, = struct.unpack_from('<H', data, p)
                end = data.index(b'\0', p + 2)
                ids[data[p + 2:end].decode('latin-1')] = tag_id
                p = end + 1
    missing = [n for n in wanted if n not in ids or ids[n] not in fonts]
    if missing:
        raise KeyError(f'Polices non exportées par {path} : {", ".join(sorted(missing))}')
    return {n: Font(fonts[ids[n]]) for n in exports}


def load_font(path, name):
    """Charge la police nommée ``name`` (nom exact de la balise DefineFont3) depuis le SWF."""
    names = []
    for code, data in _read_tags(path):
        if code == DEFINE_FONT3:
            font = Font(data)
            if font.name == name:
                return font
            names.append(font.name)
    raise KeyError(f'Police « {name} » absente de {path} (présentes : {", ".join(names)})')
