"""Extrait des morceaux de fond des vraies captures, loin des badges, pour les badges synthétiques.

Usage : uv run prepare_backgrounds.py [--captures ../../private/debug] [--out data/backgrounds.npy]
La vérité terrain ``badges.txt`` du dossier des captures sert à exclure la zone du badge.
"""
import argparse
import os

import numpy as np
from PIL import Image

PATCH_H, PATCH_W = 120, 280
PER_CAPTURE = 50
EXCLUSION = 200   # marge (px 4K) autour de la boîte du texte


def main():
    here = os.path.dirname(os.path.abspath(__file__))
    parser = argparse.ArgumentParser()
    parser.add_argument('--captures', default=os.path.join(here, '..', '..', 'private', 'debug'))
    parser.add_argument('--out', default=os.path.join(here, 'data', 'backgrounds.npy'))
    parser.add_argument('--seed', type=int, default=7)
    args = parser.parse_args()

    boxes = {}
    with open(os.path.join(args.captures, 'badges.txt'), encoding='utf-8') as f:
        for line in f:
            line = line.strip()
            if line and not line.startswith('#'):
                name, x, y, w, h = line.split()
                boxes[name] = (int(x), int(y), int(w), int(h))

    rng = np.random.default_rng(args.seed)
    patches = []
    for root, _, files in os.walk(args.captures):
        for name in sorted(files):
            if name not in boxes:
                continue
            img = np.asarray(Image.open(os.path.join(root, name)).convert('RGB'))
            H, W = img.shape[:2]
            bx, by, bw, bh = boxes[name]
            taken = 0
            while taken < PER_CAPTURE:
                # 70 % dans la moitié centrale de l'écran (là où apparaissent les badges), 30 % n'importe où.
                if rng.random() < 0.7:
                    x = int(rng.integers(W // 4, 3 * W // 4 - PATCH_W))
                    y = int(rng.integers(H // 4, 3 * H // 4 - PATCH_H))
                else:
                    x = int(rng.integers(0, W - PATCH_W))
                    y = int(rng.integers(0, H - PATCH_H))
                if x < bx + bw + EXCLUSION and x + PATCH_W > bx - EXCLUSION and y < by + bh + EXCLUSION and y + PATCH_H > by - EXCLUSION:
                    continue
                patches.append(img[y:y + PATCH_H, x:x + PATCH_W])
                taken += 1
    os.makedirs(os.path.dirname(args.out), exist_ok=True)
    np.save(args.out, np.stack(patches))
    print(f'{len(patches)} morceaux de fond -> {args.out}')


if __name__ == '__main__':
    main()
