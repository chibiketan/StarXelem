"""Lecteur de badge : petit réseau convolutif + décodage CTC (sans découpage en caractères)."""
import re

import numpy as np
import torch
from torch import nn

from . import geometry

VALUE_RE = re.compile(r'^[1-9]\d{0,2}(,\d{3})*$')


def _block(cin, cout):
    return [nn.Conv2d(cin, cout, 3, padding=1, bias=False), nn.BatchNorm2d(cout), nn.ReLU(inplace=True)]


class BadgeReader(nn.Module):
    """Entrée (N, 1, 32, 128) en luminance 0–1 ; sortie (N, 32, classes) en log-probabilités (classe 0 = blanc).

    Entièrement convolutif : un pas de sortie pour 4 colonnes d'entrée, quelle que soit la largeur.

    La normalisation (centrage, réduction) est faite dans le réseau : l'application n'envoie que L / 255.
    """

    def __init__(self, classes=len(geometry.ALPHABET) + 1):
        super().__init__()
        self.features = nn.Sequential(
            *_block(1, 32), nn.MaxPool2d(2),                        # 16 × 64
            *_block(32, 64), nn.MaxPool2d(2),                       # 8 × 32
            *_block(64, 128), *_block(128, 128), nn.MaxPool2d((2, 1)),  # 4 × 32
            *_block(128, 192), nn.MaxPool2d((4, 1)),                # 1 × 32
        )
        self.sequence = nn.Sequential(
            nn.Conv1d(192, 192, 3, padding=1), nn.ReLU(inplace=True),
            nn.Conv1d(192, 192, 3, padding=1), nn.ReLU(inplace=True),
        )
        self.dropout = nn.Dropout(0.1)
        self.classifier = nn.Conv1d(192, classes, 1)

    def forward(self, x):
        mean = x.mean(dim=(2, 3), keepdim=True)
        std = ((x - mean) ** 2).mean(dim=(2, 3), keepdim=True).sqrt()
        x = (x - mean) / (std + 0.02)
        f = self.features(x).squeeze(2)
        f = f + self.sequence(f)
        logits = self.classifier(self.dropout(f))
        return logits.permute(0, 2, 1).log_softmax(-1)


def encode(text):
    return [geometry.ALPHABET.index(c) + 1 for c in text]


def decode(log_probs):
    """Décodage glouton d'une sortie (T, classes) : (texte, confiance = probabilité minimale des caractères émis)."""
    lp = np.asarray(log_probs)
    best = lp.argmax(-1)
    text, confidence, prev = [], 1.0, 0
    for t, k in enumerate(best):
        if k != 0 and k != prev:
            text.append(geometry.ALPHABET[k - 1])
            confidence = min(confidence, float(np.exp(lp[t, k])))
        prev = k
    return ''.join(text), (confidence if text else 0.0)


def best_reading(log_probs_per_candidate):
    """Meilleure lecture parmi les candidats du détecteur : valeur bien formée de plus forte confiance.

    Renvoie (texte, confiance, index du candidat) ou (None, 0, None).
    """
    best = (None, 0.0, None)
    for i, lp in enumerate(log_probs_per_candidate):
        text, conf = decode(lp)
        if VALUE_RE.match(text) and conf > best[1]:
            best = (text, conf, i)
    return best


def to_tensor(images_uint8):
    """Images uint8 (N, H, W) → tenseur (N, 1, H, W) en 0–1."""
    return torch.from_numpy(np.asarray(images_uint8, np.float32) / 255.0).unsqueeze(1)
