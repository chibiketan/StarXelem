"""Entraîne le lecteur de badge sur des badges synthétiques et l'exporte en ONNX pour StarXelem.

Usage : uv run train.py [--steps 4000] [--workers 20] [--out ../../src/StarXelem/Resources]

Prérequis (voir README.md) :
  1. CLI ``scan-assets private\\scan-assets`` : polices (fonts_en.swf), icône d'épingle et police du badge de chaque
     constructeur (scan-assets.json), extraites du Data.p4k ;
  2. ``uv run prepare_backgrounds.py`` : morceaux de fond tirés des vraies captures ;
  3. (évaluation) CLI ``scan-detect private\\debug --height 2160,1440,1080 --export tools\\scan-model\\data\\real-candidates.csv``.
Les vraies captures ne servent qu'à évaluer : le modèle n'apprend que sur des badges synthétiques.
"""
import argparse
import datetime
import hashlib
import json
import os
import time

import numpy as np
import torch
from torch import nn
from torch.optim.swa_utils import AveragedModel, get_ema_multi_avg_fn
from torch.utils.data import DataLoader, IterableDataset, get_worker_info

from scanmodel import geometry
from scanmodel.model import VALUE_RE, BadgeReader, best_reading, decode, encode, to_tensor
from scanmodel.real import load_real
from scanmodel.synth import Renderer, load_badge_fonts

HERE = os.path.dirname(os.path.abspath(__file__))
REPO = os.path.normpath(os.path.join(HERE, '..', '..'))
FONT_FILE = 'fonts_en.swf'
PIN_FILE = 'PU_mobiapp_icon_current_location.svg'
MANIFEST_FILE = 'scan-assets.json'
MODEL_NAME = 'badge-reader'
VAL_PER_FONT = 300
VAL_NEGATIVES = 1000


class SynthStream(IterableDataset):
    """Flux infini de badges synthétiques ; chaque processus de chargement a sa propre graine."""

    def __init__(self, assets, backgrounds, fonts, seed, measured_weight, negatives):
        self.assets, self.backgrounds, self.fonts, self.seed = assets, backgrounds, fonts, seed
        self.measured_weight, self.negatives = measured_weight, negatives

    def __iter__(self):
        info = get_worker_info()
        wid = info.id if info else 0
        renderer = Renderer(os.path.join(self.assets, FONT_FILE), os.path.join(self.assets, PIN_FILE), self.backgrounds,
                            self.fonts, self.measured_weight)
        rng = np.random.default_rng([self.seed, wid])
        while True:
            yield renderer.sample(rng, self.negatives)


def collate(batch):
    images = to_tensor(np.stack([b[0] for b in batch]))
    targets = [encode(b[1]) for b in batch]
    flat = torch.tensor([t for tt in targets for t in tt], dtype=torch.long)
    lengths = torch.tensor([len(t) for t in targets], dtype=torch.long)
    return images, flat, lengths


@torch.no_grad()
def predict(model, device, images):
    model.eval()
    out = []
    for i in range(0, len(images), 512):
        out.append(model(to_tensor(images[i:i + 512]).to(device)).cpu().numpy())
    model.train()
    return np.concatenate(out)


def evaluate_synth(model, device, images, labels, font_ids, font_count):
    """(précision globale, précision par police)."""
    lp = predict(model, device, images)
    ok = np.array([decode(p)[0] == t for p, t in zip(lp, labels)])
    ids = np.asarray(font_ids)
    return float(ok.mean()), [float(ok[ids == i].mean()) for i in range(font_count)]


def evaluate_negatives(model, device, images):
    """Part des recadrages sans badge lus comme une valeur bien formée avec une confiance d'au moins 0,5."""
    lp = predict(model, device, images)
    return float(np.mean([VALUE_RE.match(t) is not None and c >= 0.5 for t, c in map(decode, lp)]))


def format_synth(overall, by_font, fonts, negatives):
    worst = int(np.argmin(by_font))
    return (f'{overall:.1%} (police la plus faible : {fonts[worst]["export"]} {by_font[worst]:.1%}) ; '
            f'lectures sûres sans badge {negatives:.1%}')


def evaluate_real(model, device, captures, verbose=False):
    """Par résolution : (lecture retenue juste, vrai candidat lu juste, total)."""
    stats = {}
    for cap in captures:
        if cap.expected is None:
            continue
        lp = predict(model, device, cap.crops)
        text, conf, idx = best_reading(lp)
        truth_ok = cap.truth_rank is not None and decode(lp[cap.truth_rank - 1])[0] == cap.expected
        s = stats.setdefault(cap.height, [0, 0, 0])
        s[0] += text == cap.expected
        s[1] += truth_ok
        s[2] += 1
        if verbose and text != cap.expected:
            truth_text = decode(lp[cap.truth_rank - 1]) if cap.truth_rank else ('-', 0)
            print(f'   {cap.height}p {os.path.basename(cap.file)} : attendu {cap.expected}, lu {text} '
                  f'({conf:.2f}, candidat {None if idx is None else idx + 1}) ; vrai candidat lu {truth_text[0]} ({truth_text[1]:.2f})')
    return stats


def format_real(stats):
    return ', '.join(f'{h}p {ok}/{n} (vrai candidat {tok}/{n})' for h, (ok, tok, n) in sorted(stats.items(), reverse=True))


def sha256(path):
    with open(path, 'rb') as f:
        return hashlib.sha256(f.read()).hexdigest()


def export(model, out_dir, metadata, check_images):
    model = model.eval().cpu()
    os.makedirs(out_dir, exist_ok=True)
    onnx_path = os.path.join(out_dir, MODEL_NAME + '.onnx')
    dummy = torch.zeros(5, 1, geometry.INPUT_HEIGHT, geometry.INPUT_WIDTH)
    torch.onnx.export(model, (dummy,), onnx_path, input_names=['image'], output_names=['log_probs'],
                      dynamic_shapes={'x': {0: torch.export.Dim.DYNAMIC}}, dynamo=True, opset_version=18,
                      external_data=False)

    # Contrôle : ONNX Runtime doit donner la même sortie que PyTorch.
    import onnxruntime as ort
    session = ort.InferenceSession(onnx_path, providers=['CPUExecutionProvider'])
    x = to_tensor(check_images)
    with torch.no_grad():
        expected = model(x).numpy()
    actual = session.run(None, {'image': x.numpy()})[0]
    diff = float(np.abs(expected - actual).max())
    if diff > 1e-3:
        raise RuntimeError(f'Écart ONNX / PyTorch trop grand : {diff}')

    with open(os.path.join(out_dir, MODEL_NAME + '.json'), 'w', encoding='utf-8') as f:
        json.dump(metadata, f, ensure_ascii=False, indent=2)
        f.write('\n')
    print(f'Modèle exporté : {onnx_path} ({os.path.getsize(onnx_path) // 1024} Ko, écart ONNX/PyTorch {diff:.1e})')


def main():
    parser = argparse.ArgumentParser()
    parser.add_argument('--assets', default=os.path.join(REPO, 'private', 'scan-assets'))
    parser.add_argument('--backgrounds', default=os.path.join(HERE, 'data', 'backgrounds.npy'))
    parser.add_argument('--real', default=os.path.join(HERE, 'data', 'real-candidates.csv'))
    parser.add_argument('--out', default=os.path.join(REPO, 'src', 'StarXelem', 'Resources'))
    # Trop d'entraînement fait monter la précision synthétique mais dégrade la lecture des vraies captures
    # (sur-spécialisation sur les badges synthétiques) : avec une seule police, 20 000 pas donnaient 15/22 en 2160p. Avec
    # les 11 polices des constructeurs et les textes du HUD, la lecture réelle plafonne de 4000 à 6000 pas.
    parser.add_argument('--steps', type=int, default=5000)
    parser.add_argument('--batch', type=int, default=256)
    parser.add_argument('--lr', type=float, default=2e-3)
    parser.add_argument('--workers', type=int, default=20)
    parser.add_argument('--eval-every', type=int, default=1000)
    parser.add_argument('--seed', type=int, default=2026)
    parser.add_argument('--ema', type=float, default=0.999, help='moyenne glissante des poids (modèle évalué et exporté)')
    parser.add_argument('--negatives', type=float, default=0.2, help='part des exemples sans badge (textes du HUD)')
    parser.add_argument('--measured-weight', type=float, default=1.0,
                        help='poids des polices mesurées sur de vraies captures (Barlow Condensed) face aux autres')
    parser.add_argument('--no-export', action='store_true')
    args = parser.parse_args()

    torch.manual_seed(args.seed)
    device = torch.device('cuda' if torch.cuda.is_available() else 'cpu')
    backgrounds = args.backgrounds if os.path.exists(args.backgrounds) else None
    print(f'Calcul sur {device} ; fonds réels : {"oui" if backgrounds else "non"}')

    manifest_path = os.path.join(args.assets, MANIFEST_FILE)
    fonts = load_badge_fonts(manifest_path)
    print('Polices du badge : ' + ', '.join(f'{f["export"]} ({"/".join(f.get("manufacturers", []))})' for f in fonts))

    # Jeu de validation synthétique fixe (graine distincte de l'entraînement), autant de badges par police.
    renderer = Renderer(os.path.join(args.assets, FONT_FILE), os.path.join(args.assets, PIN_FILE), backgrounds, fonts)
    rng = np.random.default_rng(12345)
    val, val_fonts = [], []
    for i in range(len(fonts)):
        val += [renderer.sample(rng, negative_rate=0.0, font=i) for _ in range(VAL_PER_FONT)]
        val_fonts += [i] * VAL_PER_FONT
    val_images, val_labels = np.stack([v[0] for v in val]), [v[1] for v in val]
    neg_images = np.stack([renderer.sample(rng, negative_rate=1.0)[0] for _ in range(VAL_NEGATIVES)])
    real = load_real(args.real) if os.path.exists(args.real) else []
    print(f'Validation : {len(val)} synthétiques ({VAL_PER_FONT} par police) + {VAL_NEGATIVES} sans badge, '
          f'{len(real)} captures réelles (toutes résolutions)')

    def synth_eval(m):
        overall, by_font = evaluate_synth(m, device, val_images, val_labels, val_fonts, len(fonts))
        return overall, by_font, evaluate_negatives(m, device, neg_images)

    loader = DataLoader(SynthStream(args.assets, backgrounds, fonts, args.seed, args.measured_weight, args.negatives),
                        batch_size=args.batch, num_workers=args.workers,
                        collate_fn=collate, persistent_workers=args.workers > 0, prefetch_factor=4 if args.workers > 0 else None)
    model = BadgeReader().to(device)
    # Les poids moyennés varient bien moins d'un point de contrôle à l'autre que les poids bruts, dont la lecture
    # des vraies captures oscille fortement : c'est eux qui sont évalués et exportés.
    ema = AveragedModel(model, multi_avg_fn=get_ema_multi_avg_fn(args.ema), use_buffers=True)
    optimizer = torch.optim.AdamW(model.parameters(), lr=args.lr, weight_decay=1e-4)
    scheduler = torch.optim.lr_scheduler.OneCycleLR(optimizer, max_lr=args.lr, total_steps=args.steps, pct_start=0.1)
    ctc = nn.CTCLoss(blank=0, zero_infinity=True)
    print(f'{sum(p.numel() for p in model.parameters()):,} paramètres, {args.steps} pas de {args.batch}')

    t0 = time.time()
    running = 0.0
    step = 0
    for images, targets, lengths in loader:
        images, targets, lengths = images.to(device), targets.to(device), lengths.to(device)
        log_probs = model(images)
        input_lengths = torch.full((images.shape[0],), log_probs.shape[1], dtype=torch.long, device=device)
        loss = ctc(log_probs.permute(1, 0, 2), targets, input_lengths, lengths)
        optimizer.zero_grad(set_to_none=True)
        loss.backward()
        nn.utils.clip_grad_norm_(model.parameters(), 5.0)
        optimizer.step()
        scheduler.step()
        ema.update_parameters(model)
        running = 0.98 * running + 0.02 * loss.item() if step else loss.item()
        step += 1
        if step % 250 == 0:
            rate = step * args.batch / (time.time() - t0)
            print(f'pas {step:6d}  perte {running:.4f}  {rate:,.0f} échantillons/s', flush=True)
        if step % args.eval_every == 0 or step == args.steps:
            synth, by_font, neg = synth_eval(ema.module)
            print(f'== pas {step} : synthétique {format_synth(synth, by_font, fonts, neg)} ; '
                  f'réel {format_real(evaluate_real(ema.module, device, real))}', flush=True)
        if step >= args.steps:
            break

    model = ema.module
    synth, by_font, neg = synth_eval(model)
    real_stats = evaluate_real(model, device, real, verbose=True)
    for f, acc in zip(fonts, by_font):
        print(f'   {f["export"]:26} {acc:6.1%}  {", ".join(f.get("manufacturers", []))}')
    print(f'Final : synthétique {synth:.1%}, lectures sûres sans badge {neg:.1%} ; réel {format_real(real_stats)}')

    run_dir = os.path.join(HERE, 'runs', datetime.datetime.now().strftime('%Y%m%d-%H%M%S'))
    os.makedirs(run_dir, exist_ok=True)
    torch.save(model.state_dict(), os.path.join(run_dir, 'model.pt'))
    if args.no_export:
        return

    with open(manifest_path, encoding='utf-8') as f:
        manifest = json.load(f)
    metadata = {
        'format': 1,
        'trainedAt': datetime.datetime.now().astimezone().isoformat(timespec='seconds'),
        'input': {'name': 'image', 'height': geometry.INPUT_HEIGHT, 'width': geometry.INPUT_WIDTH,
                  'values': 'luminance (R + G + B) / 3 divisée par 255'},
        'output': {'name': 'log_probs', 'blank': 0, 'alphabet': geometry.ALPHABET},
        'crop': {'left': geometry.CROP_LEFT, 'right': geometry.CROP_RIGHT, 'top': geometry.CROP_TOP,
                 'bottom': geometry.CROP_BOTTOM},
        'gameAssets': {
            'channel': manifest.get('channel'),
            'font': {'file': FONT_FILE, 'sha256': sha256(os.path.join(args.assets, FONT_FILE))},
            'pinIcon': {'file': PIN_FILE, 'sha256': sha256(os.path.join(args.assets, PIN_FILE))},
            # Police du badge par constructeur (DataCore) : à comparer à scan-assets.json après une mise à jour du jeu.
            'badgeFonts': [{'export': f['export'], 'scaleModifier': f.get('scaleModifier'), 'styles': f.get('styles', []),
                            'manufacturers': f.get('manufacturers', [])} for f in fonts],
        },
        'training': {
            'steps': args.steps, 'batch': args.batch, 'seed': args.seed, 'ema': args.ema,
            'negatives': args.negatives, 'measuredFontWeight': args.measured_weight,
            'synthAccuracy': round(synth, 4),
            'negativesConfidentlyRead': round(neg, 4),
            'synthAccuracyByFont': {f['export']: round(acc, 4) for f, acc in zip(fonts, by_font)},
            'real': {f'{h}p': {'correct': ok, 'truthCandidateCorrect': tok, 'total': n} for h, (ok, tok, n) in sorted(real_stats.items(), reverse=True)},
        },
    }
    export(model, args.out, metadata, val_images[:64])


if __name__ == '__main__':
    main()
