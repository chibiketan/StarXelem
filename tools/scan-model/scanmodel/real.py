"""Ensemble de test réel : candidats exportés par ``scan-detect --export`` (CLI C#), recadrés comme dans l'application.

Les vraies captures ne servent qu'à évaluer, jamais à entraîner (hors morceaux de fond loin des badges).
"""
import csv
from collections import defaultdict

import numpy as np
from PIL import Image

from . import geometry


class RealCapture:
    """Une capture à une résolution donnée : recadrages des candidats du détecteur et valeur attendue."""

    def __init__(self, file, height, expected, truth_rank, crops):
        self.file = file
        self.height = height
        self.expected = expected          # texte attendu (« 16,960 ») ou None
        self.truth_rank = truth_rank      # rang (1-5) du vrai badge parmi les candidats, ou None
        self.crops = crops                # uint8 (k, INPUT_HEIGHT, INPUT_WIDTH), dans l'ordre des candidats


def load_real(csv_path):
    """Lit l'export du détecteur et recadre chaque candidat (variantes réduites recalculées comme en C#)."""
    groups = defaultdict(list)
    with open(csv_path, encoding='utf-8') as f:
        for row in csv.DictReader(f, delimiter=';'):
            groups[(row['file'], int(row['height']))].append(row)

    planes = {}
    captures = []
    for (file, height), rows in sorted(groups.items(), key=lambda kv: (-kv[0][1], kv[0][0])):
        if file not in planes:
            planes[file] = geometry.luminance(Image.open(file).convert('RGB'))
        full = planes[file]
        if height == full.shape[0]:
            plane = full
        else:
            # Même réduction que le banc C# : largeur arrondie, bilinéaire façon Pillow.
            width = int(round(full.shape[1] * height / full.shape[0]))
            plane = np.asarray(Image.fromarray(full, 'F').resize((width, height), Image.BILINEAR), np.float32)
        rows.sort(key=lambda r: int(r['rank']))
        crops = np.stack([np.clip(np.round(geometry.crop_input(plane, float(r['centerX']), float(r['centerY']), float(r['pinHeight']))), 0, 255)
                          for r in rows]).astype(np.uint8)
        expected = f'{int(rows[0]["expected"]):,}' if rows[0]['expected'] else None
        truth = int(rows[0]['truthRank']) if rows[0]['truthRank'] else None
        captures.append(RealCapture(file, height, expected, truth, crops))
    return captures
