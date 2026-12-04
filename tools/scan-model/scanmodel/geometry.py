"""Recadrage du badge pour le lecteur : identique dans l'entraînement (Python) et dans l'application (C#).

Le détecteur donne le centre (cx, cy) et la hauteur P de l'icône d'épingle. La zone lue est fixée en hauteurs
d'épingle par rapport à ce centre, puis redimensionnée à la taille d'entrée du modèle. Ces valeurs sont écrites dans
``badge-reader.json`` à côté du modèle : l'application les lit de là, elles ne sont jamais recopiées à la main.
"""
import math

import numpy as np
from PIL import Image

INPUT_HEIGHT = 32
INPUT_WIDTH = 128

# Zone lue, en hauteurs d'épingle P depuis le centre de l'épingle (x vers la droite, y vers le bas), redimensionnée
# à 22,9 px par P dans les deux sens. Couvre une valeur de 7 caractères (« 888,888 ») dans la police la plus large
# des constructeurs (Orbitron, 1,9 fois plus large que Barlow Condensed), même quand le détecteur se trompe un peu.
CROP_LEFT = 0.35
CROP_RIGHT = 5.95
CROP_TOP = -0.55
CROP_BOTTOM = 0.85

# Classe 0 = « blanc » de la CTC, puis un caractère par classe.
ALPHABET = '0123456789,'


def _round(v):
    """Arrondi au plus proche, demi vers le haut (même règle en C# : Math.Floor(v + 0.5))."""
    return int(math.floor(v + 0.5))


def crop_box(cx, cy, pin_height):
    """Rectangle (x0, y0, x1, y1), bornes hautes exclues, en pixels entiers."""
    return (_round(cx + CROP_LEFT * pin_height), _round(cy + CROP_TOP * pin_height),
            _round(cx + CROP_RIGHT * pin_height), _round(cy + CROP_BOTTOM * pin_height))


def crop_input(luminance, cx, cy, pin_height):
    """Entrée du modèle (INPUT_HEIGHT × INPUT_WIDTH, flottants 0–255) découpée dans un plan de luminance.

    Hors de l'image, le pixel de bord le plus proche est répété. Redimensionnement bilinéaire de Pillow (noyau élargi
    en réduction), reproduit par ``ScanPlane.Resize`` côté C#.
    """
    x0, y0, x1, y1 = crop_box(cx, cy, pin_height)
    h, w = luminance.shape
    ys = np.clip(np.arange(y0, max(y1, y0 + 1)), 0, h - 1)
    xs = np.clip(np.arange(x0, max(x1, x0 + 1)), 0, w - 1)
    region = np.ascontiguousarray(luminance[np.ix_(ys, xs)], dtype=np.float32)
    img = Image.fromarray(region, 'F').resize((INPUT_WIDTH, INPUT_HEIGHT), Image.BILINEAR)
    return np.asarray(img, dtype=np.float32)


def luminance(rgb):
    """Luminance L = (R + G + B) / 3 d'une image RGB (tableau H × W × 3), comme le détecteur C#."""
    a = np.asarray(rgb, dtype=np.float32)
    return (a[..., 0] + a[..., 1] + a[..., 2]) / 3.0
