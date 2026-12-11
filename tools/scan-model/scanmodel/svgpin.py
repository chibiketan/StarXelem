"""Icône d'épingle du badge (``PU_mobiapp_icon_current_location.svg`` du Data.p4k) : lecture des chemins SVG."""
import re

import numpy as np
from PIL import Image, ImageDraw


def _parse_path(d):
    toks = re.findall(r'[A-Za-z]|-?\d*\.?\d+(?:e-?\d+)?', d)
    i, x, y, cmd = 0, 0.0, 0.0, None
    contours, cur, start, last_ctrl = [], [], (0.0, 0.0), None

    def nums(n):
        nonlocal i
        v = [float(t) for t in toks[i:i + n]]
        i += n
        return v

    def bezier(p0, p1, p2, p3):
        for k in range(1, 13):
            t = k / 12
            mt = 1 - t
            cur.append((mt ** 3 * p0[0] + 3 * mt * mt * t * p1[0] + 3 * mt * t * t * p2[0] + t ** 3 * p3[0],
                        mt ** 3 * p0[1] + 3 * mt * mt * t * p1[1] + 3 * mt * t * t * p2[1] + t ** 3 * p3[1]))

    while i < len(toks):
        if re.match(r'[A-Za-z]', toks[i]):
            cmd = toks[i]
            i += 1
        rel = cmd.islower()
        c = cmd.upper()
        ox, oy = (x, y) if rel else (0.0, 0.0)
        if c == 'M':
            x1, y1 = nums(2)
            x, y = ox + x1, oy + y1
            cur = [(x, y)]
            contours.append(cur)
            start = (x, y)
            cmd = 'l' if rel else 'L'
            last_ctrl = None
        elif c == 'L':
            x1, y1 = nums(2)
            x, y = ox + x1, oy + y1
            cur.append((x, y))
            last_ctrl = None
        elif c == 'H':
            x = (x if rel else 0.0) + nums(1)[0]
            cur.append((x, y))
            last_ctrl = None
        elif c == 'V':
            y = (y if rel else 0.0) + nums(1)[0]
            cur.append((x, y))
            last_ctrl = None
        elif c == 'C':
            a, b, cc, dd, e, f = nums(6)
            p1, p2, p3 = (ox + a, oy + b), (ox + cc, oy + dd), (ox + e, oy + f)
            bezier((x, y), p1, p2, p3)
            x, y = p3
            last_ctrl = p2
        elif c == 'S':
            cc, dd, e, f = nums(4)
            p1 = (2 * x - last_ctrl[0], 2 * y - last_ctrl[1]) if last_ctrl else (x, y)
            p2, p3 = (ox + cc, oy + dd), (ox + e, oy + f)
            bezier((x, y), p1, p2, p3)
            x, y = p3
            last_ctrl = p2
        elif c == 'Z':
            x, y = start
            last_ctrl = None
        else:
            raise ValueError(f'Commande SVG non gérée : {c}')
    return [c for c in contours if len(c) > 2]


class Pin:
    """Contours de l'icône, normalisés : hauteur 1, centre de la boîte englobante en (0, 0)."""

    def __init__(self, svg_path):
        text = open(svg_path, encoding='utf-8').read()
        contours = [c for d in re.findall(r'<path[^>]* d="([^"]+)"', text, re.S) for c in _parse_path(d)]
        pts = np.array([p for c in contours for p in c])
        (x0, y0), (x1, y1) = pts.min(0), pts.max(0)
        h = y1 - y0
        cx, cy = (x0 + x1) / 2, (y0 + y1) / 2
        self.contours = [[((px - cx) / h, (py - cy) / h) for px, py in c] for c in contours]
        self.aspect = (x1 - x0) / h

    def mask(self, size, cx, cy, height):
        """Masque 0/1 (uint8) de l'icône de hauteur ``height`` centrée en (cx, cy), remplissage pair-impair."""
        acc = np.zeros((size[1], size[0]), np.uint8)
        for c in self.contours:
            m = Image.new('L', size, 0)
            ImageDraw.Draw(m).polygon([(cx + u * height, cy + v * height) for u, v in c], fill=1)
            acc ^= np.asarray(m)
        return acc
