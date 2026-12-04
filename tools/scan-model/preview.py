"""Planche de contrôle : vrais recadrages (en haut) et badges synthétiques (en dessous), agrandis.

Usage : uv run preview.py [--out data/preview.png] [--count 48]
"""
import argparse
import os
import time

import numpy as np
from PIL import Image

from scanmodel import geometry
from scanmodel.real import load_real
from scanmodel.synth import Renderer

HERE = os.path.dirname(os.path.abspath(__file__))
ASSETS = os.path.join(HERE, '..', '..', 'private', 'scan-assets')


def main():
    parser = argparse.ArgumentParser()
    parser.add_argument('--out', default=os.path.join(HERE, 'data', 'preview.png'))
    parser.add_argument('--count', type=int, default=48)
    parser.add_argument('--seed', type=int, default=1)
    args = parser.parse_args()

    tiles = []
    real_path = os.path.join(HERE, 'data', 'real-candidates.csv')
    if os.path.exists(real_path):
        for cap in load_real(real_path):
            if cap.truth_rank:
                tiles.append(cap.crops[cap.truth_rank - 1])
    n_real = len(tiles)

    r = Renderer(os.path.join(ASSETS, 'fonts_en.swf'), os.path.join(ASSETS, 'PU_mobiapp_icon_current_location.svg'),
                 os.path.join(HERE, 'data', 'backgrounds.npy'))
    rng = np.random.default_rng(args.seed)
    t0 = time.perf_counter()
    labels = []
    for _ in range(args.count):
        img, value = r.sample(rng)
        tiles.append(img)
        labels.append(value)
    print(f'{(time.perf_counter() - t0) / args.count * 1000:.1f} ms par échantillon synthétique')
    print('synthétiques :', ' '.join(labels))

    cols, z = 6, 3
    tw, th = geometry.INPUT_WIDTH * z, geometry.INPUT_HEIGHT * z
    rows_real = (n_real + cols - 1) // cols
    rows_syn = (args.count + cols - 1) // cols
    sheet = Image.new('L', (cols * (tw + 4), (rows_real + rows_syn) * (th + 4) + 12), 128)
    for i, t in enumerate(tiles):
        if i < n_real:
            row, col = divmod(i, cols)
            y = row * (th + 4)
        else:
            row, col = divmod(i - n_real, cols)
            y = (rows_real + row) * (th + 4) + 12
        sheet.paste(Image.fromarray(t).resize((tw, th), Image.NEAREST), (col * (tw + 4), y))
    sheet.save(args.out)
    print(f'{n_real} vrais + {args.count} synthétiques -> {args.out}')


if __name__ == '__main__':
    main()
