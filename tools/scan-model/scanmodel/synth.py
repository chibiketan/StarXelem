"""Badges de signature synthétiques, dessinés avec les ressources du jeu.

Un badge = pastille translucide (rectangle arrondi, trame verticale, liseré) + icône d'épingle (SVG du jeu) + valeur
dans la police du badge d'un constructeur de vaisseau (police du SWF du jeu, liste lue dans le DataCore par
``scan-assets``), posé sur un fond (morceau de vraie capture ou fond procédural), puis dégradé comme à l'écran :
aberration chromatique, flou, bruit, JPEG. Couleurs tirées au hasard : le HUD change de couleur selon le constructeur.
L'échantillon final est le recadrage du lecteur (voir ``geometry``), avec les erreurs typiques du détecteur sur le
centre et l'échelle.
"""
import colorsys
import io
import json
import math

import numpy as np
from PIL import Image, ImageDraw, ImageFilter

from . import geometry
from .svgpin import Pin
from .swf import EM, load_exported_fonts

# Police des 22 captures du banc (MISC) : sert de référence aux mesures de géométrie ci-dessous.
DEFAULT_FONTS = [{'export': '$Billboard', 'scaleModifier': 0.86}]
# Polices dont la géométrie a été mesurée sur de vraies captures (MISC, ARGO) ; les autres ont des marges plus larges.
MEASURED_FONTS = {'$Billboard', '$BarlowCondensed-Regular'}
# Hauteur des chiffres en EM × facteur d'échelle de la fiche, pour Barlow Condensed SemiBold ($Billboard).
# Les fiches de police du jeu ramènent toutes les polices à peu près à cette hauteur (0,59 à 0,64).
REFERENCE_DIGIT_EM = 0.722 * 0.86
CHARS = '0123456789,'
# Caractères des textes du HUD voisins (« SCANNING », « 9km », « 6.84 », « 31: CRUSADER »…) dessinés dans les exemples
# sans badge : le lecteur, qui connaît les chiffres de toutes les polices du HUD, ne doit pas les lire.
CLUTTER_CHARS = 'ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz0123456789.:-/%'
CLUTTER_WORDS = ['SCANNING', 'STATUS', 'SELF', 'COOL', 'SHLD', 'POWER', 'MANAGEMENT', 'TARGET', 'CRUSADER', 'MINING',
                 'QUANTUM', 'FUEL', 'MODE', 'ARMED', 'LOCK', 'RANGE', 'SPEED', 'MASS', 'CARGO', 'TEMP', 'GEAR', 'HOME']
SS = 4              # sur-échantillonnage des masques (pastille, épingle, texte)
CACHE_EM = 600      # px par EM des glyphes en cache
PIN_4K = 22.7       # hauteur d'épingle mesurée en 4K (px), sert à mettre les effets à l'échelle
IMAGE_WIDTH = 8.0   # largeur de la scène dessinée, en hauteurs d'épingle : déborde la zone lue même à +14 % d'échelle
VALUE_RE = r'^[1-9]\d{0,2}(,\d{3})*$'


def make_value(rng):
    """Valeur de signature au hasard, formatée comme dans le jeu (« 16,960 »). Beaucoup de valeurs rondes."""
    n = int(rng.choice([1, 2, 3, 4, 5, 6], p=[0.02, 0.05, 0.12, 0.32, 0.37, 0.12]))   # 6 chiffres au plus : « 999,999 »
    digits = [int(rng.integers(1, 10))] + [int(d) for d in rng.integers(0, 10, n - 1)]
    if n > 2 and rng.random() < 0.4:
        k = int(rng.integers(1, min(3, n - 1) + 1))
        digits[-k:] = [0] * k
    return f'{int("".join(map(str, digits))):,}'


def load_badge_fonts(manifest_path):
    """Polices du badge par constructeur, écrites par ``scan-assets`` dans ``scan-assets.json`` (``badgeFonts``)."""
    with open(manifest_path, encoding='utf-8') as f:
        fonts = json.load(f).get('badgeFonts')
    if not fonts:
        raise ValueError(f'{manifest_path} ne contient pas de polices de badge : relancer « scan-assets ».')
    return fonts


def make_clutter(rng):
    """Texte de HUD qui n'est pas une valeur de badge : mots, nombres avec unité, décimales à point, deux-points…"""
    kind = rng.random()
    n = int(rng.integers(0, 1000))
    if kind < 0.3:
        words = [str(rng.choice(CLUTTER_WORDS)) for _ in range(int(rng.integers(1, 3)))]
        return ' '.join(words)
    if kind < 0.45:
        return ''.join(chr(int(c)) for c in rng.integers(65, 91, int(rng.integers(2, 9))))
    if kind < 0.6:
        return f'{n}{rng.choice(["KM", "km", "M", "m", "K", "%", "G", "MS", "SCU"])}'
    if kind < 0.75:
        return f'{rng.uniform(0, 100):.{int(rng.integers(1, 3))}f}'
    if kind < 0.85:
        return f'{int(rng.integers(1, 60))}: {rng.choice(CLUTTER_WORDS)}'
    if kind < 0.93:
        return f'{n}/{int(rng.integers(1, 1000))}'
    return f'{rng.choice(CLUTTER_WORDS)} {n}'


class _BadgeFont:
    """Glyphes en cache d'une police du badge et sa hauteur de chiffres relative à la référence."""

    def __init__(self, spec, font, chars=CHARS):
        self.export = spec['export']
        self.name = font.name
        self.manufacturers = spec.get('manufacturers', [])
        self.measured = self.export in MEASURED_FONTS
        self.glyphs = {ch: font.render_glyph(ch, CACHE_EM) for ch in chars if ch in font.glyphs and font.glyphs[ch][0]}
        zero, _, base0, _ = self.glyphs['0']
        rows = np.where(np.asarray(zero).max(1) > 127)[0]
        self.digit_height = float(rows[-1] - rows[0] + 1)
        # du centre des chiffres à la ligne de base, en px du cache
        self.center_to_base = base0 - (rows[0] + rows[-1] + 1) / 2
        # même taille de police pour toutes les marques (40, posée par le widget), corrigée par l'échelle de la fiche
        pts = np.array([p for c in font.glyphs['0'][0] for p in c])
        digit_em = (pts[:, 1].max() - pts[:, 1].min()) / EM
        self.relative_size = digit_em * float(spec.get('scaleModifier', 1.0)) / REFERENCE_DIGIT_EM


def _color(rng, sat, val):
    r, g, b = colorsys.hsv_to_rgb(rng.random(), rng.uniform(*sat), rng.uniform(*val))
    return np.array([r, g, b], np.float32) * 255


def _hud_colors(rng):
    """(texte, épingle, pastille, liseré) : HUD « clair » (sol) ou « coloré » (vaisseau), ou tirage libre."""
    mode = rng.random()
    if mode < 0.45:
        text = _color(rng, (0.0, 0.25), (0.9, 1.0))
        pin = text * rng.uniform(0.9, 1.0) if rng.random() < 0.7 else _color(rng, (0.0, 0.5), (0.8, 1.0))
    elif mode < 0.85:
        text = _color(rng, (0.0, 0.45), (0.8, 1.0))
        pin = _color(rng, (0.5, 1.0), (0.7, 1.0))
    else:
        text = _color(rng, (0.0, 1.0), (0.7, 1.0))
        pin = _color(rng, (0.0, 1.0), (0.5, 1.0))
    pill = _color(rng, (0.1, 0.9), (0.35, 0.95))
    border = _color(rng, (0.2, 1.0), (0.5, 1.0))
    return text, pin, pill, border


def _shift(channel, dx, dy):
    """Décalage sous-pixel d'un canal (flottant) par interpolation bilinéaire."""
    img = Image.fromarray(channel, 'F')
    return np.asarray(img.transform(img.size, Image.AFFINE, (1, 0, -dx, 0, 1, -dy), resample=Image.BILINEAR), np.float32)


def _blur(a, sigma):
    """Flou gaussien séparable d'un plan flottant (Pillow ne floute pas le mode « F »)."""
    radius = max(1, int(math.ceil(3 * sigma)))
    k = np.exp(-0.5 * (np.arange(-radius, radius + 1) / sigma) ** 2).astype(np.float32)
    k /= k.sum()
    p = np.pad(a, radius, mode='edge')
    h, w = a.shape
    rows = sum(k[i] * p[:, i:i + w] for i in range(2 * radius + 1))
    return sum(k[i] * rows[i:i + h, :] for i in range(2 * radius + 1)).astype(np.float32)


def _dilate(a, r):
    """Dilatation (maximum) carrée de rayon r, séparable : bien plus rapide que le MaxFilter de Pillow."""
    h, w = a.shape
    p = np.pad(a, r, mode='constant')
    rows = p[:, 0:w].copy()
    for i in range(1, 2 * r + 1):
        np.maximum(rows, p[:, i:i + w], out=rows)
    out = rows[0:h].copy()
    for i in range(1, 2 * r + 1):
        np.maximum(out, rows[i:i + h], out=out)
    return out


def _resize_f(a, size, resample=Image.BICUBIC):
    return np.asarray(Image.fromarray(np.ascontiguousarray(a, dtype=np.float32), 'F').resize(size, resample), np.float32)


def _downsample(mask_hi, size):
    """Masque sur-échantillonné (uint8 0–255) → couverture 0–1 à la taille d'écran (moyenne de surface)."""
    return np.asarray(Image.fromarray(mask_hi).resize(size, Image.BOX), np.float32) / 255.0


class Renderer:
    """Générateur de badges.

    ``fonts`` : polices du badge (entrées ``badgeFonts`` de ``scan-assets.json`` : ``export``, ``scaleModifier``…) ;
    par défaut, la seule police MISC. Elles sont tirées à parts égales, sauf les polices mesurées sur de vraies
    captures (``MEASURED_FONTS``) qui pèsent ``measured_weight``. ``backgrounds`` : tableau (N, h, w, 3) de morceaux
    de vraies captures 4K (facultatif).
    """

    def __init__(self, font_path, pin_path, backgrounds_path=None, fonts=None, measured_weight=1.0):
        specs = fonts or DEFAULT_FONTS
        loaded = load_exported_fonts(font_path, [s['export'] for s in specs])
        self.fonts = [_BadgeFont(s, loaded[s['export']]) for s in specs]
        weights = np.array([measured_weight if f.measured else 1.0 for f in self.fonts])
        self.font_p = weights / weights.sum()
        self.clutter_fonts = [_BadgeFont(s, loaded[s['export']], CLUTTER_CHARS) for s in specs]
        self.pin = Pin(pin_path)
        self.backgrounds = np.load(backgrounds_path, mmap_mode='r') if backgrounds_path else None
        self.rejects = {'sans encre': 0, 'sans pastille': 0, 'contraste': 0, 'hors cadre': 0}
        self.contrasts = []

    # --- fonds -----------------------------------------------------------------------------------------------------

    def _background(self, rng, w, h, scale4k):
        # Les vrais badges sont surtout sur fond clair (sol, ciel) : 60 % de morceaux de captures, et des fonds
        # procéduraux clairs plus fréquents que sombres.
        if self.backgrounds is not None and rng.random() < 0.6:
            patch = self.backgrounds[int(rng.integers(len(self.backgrounds)))]
            k = rng.uniform(0.7, 1.5)
            rw = int(min(patch.shape[1], max(4, w / scale4k * k)))
            rh = int(min(patch.shape[0], max(4, h / scale4k * k)))
            x = int(rng.integers(0, patch.shape[1] - rw + 1))
            y = int(rng.integers(0, patch.shape[0] - rh + 1))
            a = np.asarray(Image.fromarray(np.ascontiguousarray(patch[y:y + rh, x:x + rw])).resize((w, h), Image.BILINEAR), np.float32)
            if rng.random() < 0.5:
                a = a[:, ::-1]
            mean = a.mean()
            a = (a - mean) * rng.uniform(0.6, 1.4) + mean * rng.uniform(0.6, 1.3)
            a = a * rng.uniform(0.85, 1.15, size=3).astype(np.float32)
            return np.clip(a, 0, 255)

        kind = rng.random()
        if kind < 0.45:      # ciel ou sol clair
            base = _color(rng, (0.0, 0.35), (0.5, 0.95))
        elif kind < 0.7:     # espace, nuit
            base = _color(rng, (0.0, 0.8), (0.0, 0.25))
        else:
            base = _color(rng, (0.0, 1.0), (0.1, 0.9))
        a = np.empty((h, w, 3), np.float32)
        low = rng.normal(0, 1, (int(rng.integers(2, 5)), int(rng.integers(3, 8))))
        mid = rng.normal(0, 1, (int(rng.integers(6, 14)), int(rng.integers(12, 30))))
        amp_low, amp_mid = rng.uniform(0, 45), rng.uniform(0, 20)
        low_f, mid_f = _resize_f(low, (w, h)), _resize_f(mid, (w, h))
        tint = rng.uniform(0.8, 1.2, size=3)
        ang = rng.uniform(0, 2 * math.pi)
        yy, xx = np.mgrid[0:h, 0:w].astype(np.float32)
        ramp = (np.cos(ang) * xx / w + np.sin(ang) * yy / h) * rng.uniform(-50, 50)
        for c in range(3):
            a[..., c] = base[c] + (low_f * amp_low + mid_f * amp_mid) * tint[c] + ramp
        if 0.45 <= kind < 0.7 and rng.random() < 0.5:   # étoiles
            n = int(rng.integers(0, max(2, w * h // 300)))
            ys, xs = rng.integers(0, h, n), rng.integers(0, w, n)
            a[ys, xs] += rng.uniform(40, 200, (n, 1)).astype(np.float32)
        if rng.random() < 0.25:   # éléments de HUD voisins (traits fins)
            img = Image.fromarray(np.clip(a, 0, 255).astype(np.uint8))
            d = ImageDraw.Draw(img)
            col = tuple(int(v) for v in _color(rng, (0, 0.6), (0.6, 1.0)))
            for _ in range(int(rng.integers(1, 4))):
                x0, y0 = rng.uniform(0, w), rng.uniform(0, h)
                if rng.random() < 0.5:
                    d.line([(x0, y0), (x0 + rng.uniform(-w, w), y0)], fill=col, width=1)
                else:
                    d.line([(x0, y0), (x0, y0 + rng.uniform(-h, h))], fill=col, width=1)
            a = np.asarray(img, np.float32)
        return np.clip(a, 0, 255)

    # --- masques ---------------------------------------------------------------------------------------------------

    @staticmethod
    def _text_mask(font, text, size, x_left, y_center, digit_h, tracking, grow):
        """Masque uint8 (sur-échantillonné) du texte : chiffres de hauteur ``digit_h``, centrés sur ``y_center``."""
        f = digit_h / font.digit_height
        canvas = np.zeros((size[1], size[0]), np.uint8)
        baseline = y_center + font.center_to_base * f
        pen = x_left
        for ch in text:
            if ch not in font.glyphs:   # espace ou glyphe absent de la police
                pen += 0.3 * digit_h
                continue
            img, ox, base, adv = font.glyphs[ch]
            g = np.asarray(img.resize((max(1, round(img.width * f)), max(1, round(img.height * f))), Image.LANCZOS))
            x0, y0 = int(round(pen - ox * f)), int(round(baseline - base * f))
            xa, ya = max(0, x0), max(0, y0)
            xb, yb = min(size[0], x0 + g.shape[1]), min(size[1], y0 + g.shape[0])
            if xb > xa and yb > ya:
                region = canvas[ya:yb, xa:xb]
                np.maximum(region, g[ya - y0:yb - y0, xa - x0:xb - x0], out=region)
            pen += adv * f + tracking * digit_h
        r = int(round(grow * digit_h))
        if r > 0:
            canvas = _dilate(canvas, r)
        return canvas, pen

    # --- échantillon -----------------------------------------------------------------------------------------------

    def sample(self, rng, negative_rate=0.2, font=None):
        """Un échantillon : (entrée du modèle uint8 INPUT_HEIGHT × INPUT_WIDTH, texte attendu).

        Une part ``negative_rate`` d'échantillons sans badge (texte attendu vide) apprend au lecteur à ne rien lire
        sur les faux candidats du détecteur. ``font`` : indice de la police dans ``fonts`` (au hasard par défaut).
        """
        if rng.random() < negative_rate:
            return self._negative(rng)
        while True:
            chosen = self.fonts[int(rng.choice(len(self.fonts), p=self.font_p)) if font is None else font]
            result = self._try_sample(rng, chosen)
            if result is not None:
                return result

    def _negative(self, rng):
        """Recadrage sans badge : fond seul, avec souvent des textes du HUD et parfois une épingle.

        Les faux candidats du détecteur tombent surtout sur des éléments du HUD du vaisseau (« COOL », « SCANNING »,
        « 9km », « 6.84 ») : avec les polices de toutes les marques, le lecteur doit apprendre à ne pas en lire les
        chiffres.
        """
        pin_h = float(np.exp(rng.uniform(np.log(10.5), np.log(32.0))))
        w, h = int(math.ceil(IMAGE_WIDTH * pin_h)), int(math.ceil(2.8 * pin_h))
        out = self._background(rng, w, h, pin_h / PIN_4K)
        cx, cy = 1.0 * pin_h, 1.4 * pin_h
        hs = (w * SS, h * SS)
        if rng.random() < 0.7:
            for _ in range(int(rng.integers(1, 4))):
                font = self.clutter_fonts[int(rng.integers(len(self.clutter_fonts)))]
                text = make_clutter(rng)
                # Un texte avec des chiffres doit rester entier dans la zone lue : coupé, « 6.84 » deviendrait « 84 »,
                # une vraie valeur.
                has_digit = any(c.isdigit() for c in text)
                size = rng.uniform(0.35, 1.1) * pin_h
                x0 = cx + (rng.uniform(0.45, 5.0) if has_digit else rng.uniform(-1.5, 5.0)) * pin_h
                yc = cy + rng.uniform(-0.7, 1.0) * pin_h
                grow = rng.uniform(0.0, 0.05)
                mask, right = self._text_mask(font, text, hs, x0 * SS, yc * SS, size * SS, rng.uniform(-0.02, 0.1), grow)
                if has_digit and right / SS > cx + 5.8 * pin_h:
                    continue
                m = _downsample(mask, (w, h))
                if rng.random() < 0.6:   # ombre portée comme celle du badge
                    a_s = (np.clip(_shift(m, rng.uniform(0.5, 1.5), rng.uniform(0.5, 1.5)), 0, 1) * rng.uniform(0.3, 0.8))[..., None]
                    out = out * (1 - a_s)
                a = (m * rng.uniform(0.7, 1.0))[..., None]
                out = out * (1 - a) + _color(rng, (0.0, 0.8), (0.6, 1.0)) * a
        if rng.random() < 0.3:
            m_pin = _downsample((self.pin.mask(hs, cx * SS, cy * SS, pin_h * SS) * 255).astype(np.uint8), (w, h))[..., None]
            out = out * (1 - m_pin) + _color(rng, (0.0, 1.0), (0.6, 1.0)) * m_pin
        img = Image.fromarray(np.clip(out, 0, 255).astype(np.uint8))
        if rng.random() < 0.5:
            img = img.filter(ImageFilter.GaussianBlur(rng.uniform(0.2, 0.6)))
        lum = geometry.luminance(np.asarray(img))
        crop = geometry.crop_input(lum, cx + rng.uniform(-0.2, 0.2) * pin_h, cy + rng.uniform(-0.2, 0.2) * pin_h, pin_h * rng.uniform(0.88, 1.14))
        return np.clip(np.round(crop), 0, 255).astype(np.uint8), ''

    def _try_sample(self, rng, font):
        """Un échantillon, ou None si le texte est illisible (peu contrasté) ou sort de la zone lue."""
        value = make_value(rng)
        pin_h = float(np.exp(rng.uniform(np.log(10.5), np.log(32.0))))   # hauteur d'épingle à l'écran (px) : 1080p ≈ 11,3
        s4k = pin_h / PIN_4K
        w, h = int(math.ceil(IMAGE_WIDTH * pin_h)), int(math.ceil(2.8 * pin_h))
        cx, cy = 1.0 * pin_h + rng.uniform(-0.1, 0.1) * pin_h, 1.4 * pin_h + rng.uniform(-0.1, 0.1) * pin_h
        hs = (w * SS, h * SS)
        # Erreurs du détecteur, appliquées au recadrage final : centre à quelques pixels près, échelle voisine (±14 %).
        est_cx = cx + float(np.clip(rng.normal(0, 0.04), -0.12, 0.12)) * pin_h
        est_cy = cy + float(np.clip(rng.normal(0, 0.04), -0.12, 0.12)) * pin_h
        est_h = pin_h * rng.uniform(0.88, 1.14)

        # Géométrie du badge (en hauteurs d'épingle P), d'après les 22 vrais badges mesurés (Barlow Condensed) :
        # chiffres de 0,57 à 0,70 P, début à 0,66–0,88 P du centre de l'épingle, centre 0,04 à 0,17 P plus bas. Les
        # autres polices gardent la même taille de police (hauteur des chiffres selon leur fiche) avec des marges plus
        # larges, faute de mesure.
        digit_h = rng.uniform(0.53, 0.68) * font.relative_size * pin_h
        if font.measured:
            text_left = cx + rng.uniform(0.64, 0.86) * pin_h
            text_cy = cy + rng.uniform(0.0, 0.18) * pin_h
        else:
            text_left = cx + rng.uniform(0.55, 0.95) * pin_h
            text_cy = cy + rng.uniform(-0.1, 0.28) * pin_h
        tracking = rng.uniform(-0.02, 0.08)
        # Les vrais chiffres sont plus gras que la police (traits de 3 px pour 15 px de haut en 4K).
        grow = rng.uniform(0.01, 0.05) if rng.random() < 0.85 else 0.0
        text_hi, text_right = self._text_mask(font, value, hs, text_left * SS, text_cy * SS, digit_h * SS, tracking, grow)
        text_right /= SS
        if text_right > est_cx + (geometry.CROP_RIGHT - 0.05) * est_h:
            # Une valeur coupée par le bord du recadrage n'est pas lisible : ne pas apprendre à deviner la fin.
            self.rejects['hors cadre'] += 1
            return None

        pill_l = cx - (self.pin.aspect / 2 + rng.uniform(0.25, 0.5)) * pin_h
        pill_r = text_right + rng.uniform(0.15, 0.45) * pin_h
        pill_c = cy + rng.uniform(-0.15, 0.08) * pin_h
        pill_half = rng.uniform(0.42, 0.62) * pin_h
        radius = rng.uniform(0.05, 0.25) * pin_h
        pill_img = Image.new('L', hs, 0)
        ImageDraw.Draw(pill_img).rounded_rectangle(
            [pill_l * SS, (pill_c - pill_half) * SS, pill_r * SS, (pill_c + pill_half) * SS], radius=radius * SS, fill=255)
        pin_hi = (self.pin.mask(hs, cx * SS, cy * SS, pin_h * SS) * 255).astype(np.uint8)

        size = (w, h)
        m_text = _downsample(text_hi, size)
        m_pill = _downsample(np.asarray(pill_img), size)
        m_pin = _downsample(pin_hi, size)
        c_text, c_pin, c_pill, c_border = _hud_colors(rng)

        out = self._background(rng, w, h, s4k)

        # Pastille : couleur translucide, trame de lignes verticales, liseré.
        alpha = m_pill * rng.uniform(0.15, 0.65)
        if rng.random() < 0.6:
            period = rng.uniform(1.8, 4.5)
            stripes = 1 + rng.uniform(0.05, 0.3) * np.cos(2 * np.pi * np.arange(w) / period + rng.uniform(0, 2 * np.pi))
            alpha = alpha * stripes[None, :].astype(np.float32)
        alpha = np.clip(alpha, 0, 1)[..., None]
        out = out * (1 - alpha) + c_pill * alpha
        if rng.random() < 0.7:
            eroded = np.asarray(Image.fromarray((m_pill * 255).astype(np.uint8)).filter(ImageFilter.MinFilter(3)), np.float32) / 255
            a_b = (np.clip(m_pill - eroded, 0, 1) * rng.uniform(0.1, 0.6))[..., None]
            out = out * (1 - a_b) + c_border * a_b

        # Ombre portée sous l'épingle et le texte. Mesurée sur les vrais badges 4K : nette, décalée d'environ 1 px vers
        # le bas à droite, 30 à 60 niveaux sous le fond ; elle dessine un contour sombre à droite et sous les chiffres.
        # Parfois un contour tout autour en plus.
        if rng.random() < 0.85:
            shadow = np.maximum(m_pin, m_text)
            if rng.random() < 0.3:
                shadow = np.clip(_blur(shadow, rng.uniform(0.4, 0.8) * max(1.0, s4k)) * 2.5, 0, 1)
            dx, dy = rng.uniform(0.02, 0.08) * pin_h, rng.uniform(0.02, 0.08) * pin_h
            if rng.random() < 0.4:   # décalage d'au moins un demi-pixel quelle que soit la résolution
                dx, dy = max(dx, rng.uniform(0.5, 1.0)), max(dy, rng.uniform(0.5, 1.0))
            shadow = _shift(shadow, dx, dy)
            if rng.random() < 0.6:
                shadow = _blur(shadow, rng.uniform(0.2, 0.7))
            a_s = (np.clip(shadow, 0, 1) * rng.uniform(0.3, 0.8))[..., None]
            out = out * (1 - a_s)

        # Lueur du texte, épingle, texte.
        if rng.random() < 0.7:
            glow = _blur(m_text, rng.uniform(0.5, 1.6) * max(1.0, s4k))
            out = out + c_text * (glow * rng.uniform(0.1, 0.5))[..., None]
        a_pin = m_pin[..., None]
        out = out * (1 - a_pin) + c_pin * a_pin
        a_text = (m_text * rng.uniform(0.85, 1.0))[..., None]
        under = out

        # Lisibilité : les vrais badges ont toujours au moins ~35 niveaux de luminance entre les chiffres et la
        # pastille autour (texte presque blanc sur fond clair). En dessous de 30, le texte est éclairci vers le blanc ;
        # si cela ne suffit pas, l'échantillon est rejeté.
        ink = m_text > 0.6
        if not ink.any():
            self.rejects['sans encre'] += 1
            return None
        ys, xs = np.where(m_text > 0.2)
        near = np.zeros_like(ink)
        margin = max(3, int(round(0.35 * digit_h)))
        near[max(0, ys.min() - margin):ys.max() + 1 + margin, max(0, xs.min() - margin):xs.max() + 1 + margin] = True
        dilated = _dilate((m_text > 0.08).astype(np.uint8), 2) > 0
        ring = near & ~dilated
        if ring.sum() < 4:
            self.rejects['sans pastille'] += 1
            return None
        for whiten in (0.0, 0.6, 1.0):
            color = c_text + (255 - c_text) * whiten
            out = np.clip(under * (1 - a_text) + color * a_text, 0, 255).astype(np.float32)
            lum_out = out.mean(2)
            contrast = float(np.median(lum_out[ink]) - np.median(lum_out[ring]))
            if contrast >= 30:
                break
        else:
            self.rejects['contraste'] += 1
            self.contrasts.append(contrast)
            return None

        # Aberration chromatique : rouge et bleu décalés en sens opposés (≈ 2 px en 4K à 100 %).
        if rng.random() < 0.85:
            d = rng.uniform(0, 2.6) * s4k * (1 if rng.random() < 0.8 else -1)
            dy = rng.uniform(-0.4, 0.4) * s4k
            out[..., 0] = _shift(np.ascontiguousarray(out[..., 0]), -d, -dy)
            out[..., 2] = _shift(np.ascontiguousarray(out[..., 2]), d, dy)

        img = Image.fromarray(np.clip(out, 0, 255).astype(np.uint8))
        if rng.random() < 0.6:
            img = img.filter(ImageFilter.GaussianBlur(rng.uniform(0.2, 0.6)))
        a = np.asarray(img, np.float32)
        if rng.random() < 0.6:
            a = a + rng.normal(0, rng.uniform(1, 6), a.shape).astype(np.float32)
        img = Image.fromarray(np.clip(a, 0, 255).astype(np.uint8))
        if rng.random() < 0.5:
            buf = io.BytesIO()
            img.save(buf, 'JPEG', quality=int(rng.integers(55, 98)))
            img = Image.open(io.BytesIO(buf.getvalue())).convert('RGB')

        # Recadrage avec les erreurs du détecteur tirées plus haut.
        lum = geometry.luminance(np.asarray(img))
        crop = geometry.crop_input(lum, est_cx, est_cy, est_h)
        return np.clip(np.round(crop), 0, 255).astype(np.uint8), value
