"""Recalcule les colonnes de terrain de nyx1-ref-terrain.csv comme le jeu, sans passer par le C# (2027-01-01).

    python ref_terrain_jeu.py <dossier des fichiers bruts> <nyx1-ref-terrain.csv> [<nyx1-ref-points.csv>]

Remplace la partie « terrain » de ref_terrain.py : mêmes points, mais avec la palette des textures en 257es (0x142a047a0), le sol global lu un quart
de pixel plus loin (0x1428f47d0), les coordonnées des textures d'écosystème en simple précision (0x1428f5be0) et l'ordre des additions du hachage
(0x142a61130). Les colonnes qui n'en dépendent pas (position, écosystème, zones, terres) ne sont pas touchées.

Fichiers bruts, tirés du p4k : ecoNN_data.dds.6 et ecoNN_elev.dds (écosystèmes, dans l'ordre du .ale), nyx1_elev.dds, nyx1_soil_amount.dds.6,
nyx1_geo_soil_type.dds, soil_01_*_data.dds.6, soil_01_*_displ.dds.6, et ecoindex.bin / randomoffset.bin (splatMap >> 4 et randomOffset du .ale, un octet par pixel).

Le troisième fichier, écrit en entier, donne le sol aux mêmes points comme le jeu le mesure pour placer un rocher (0x142ae2400) : coordonnées calculées
en double (0x142a75400, 0x142a7b940), altitude avec le relief de la couche intermédiaire (0x142a5e6b0), inclinaison (0x142ae4e40).
"""
import csv, os, sys
import numpy as np

src, ref = sys.argv[1:3]
points = sys.argv[3] if len(sys.argv) > 3 else None
f4 = np.float32
R = 1e6
TM = R / 2**14
FRACTAL = f4(2.73797011)
REP_U = f4(1) / (f4(4096) / f4(2048) * FRACTAL)
REP_V = f4(1) / FRACTAL


def lire(nom):
    with open(os.path.join(src, nom), 'rb') as f:
        return f.read()


def bc4(b, w, h, stride, off):
    a = np.frombuffer(b, np.uint8)[:(w // 4) * (h // 4) * stride].reshape(-1, stride)[:, off:off + 8].astype(np.int64)
    e0, e1 = a[:, :1], a[:, 1:2]
    p8 = np.array([0, 257, 36, 72, 113, 144, 185, 221])
    p6 = np.array([0, 257, 48, 96, 161, 209, 0, 0])
    c6 = (257 - p6) * e0 + p6 * e1
    c6[:, 6] = 0
    c6[:, 7] = 65535
    pal = np.where(e0 > e1, (257 - p8) * e0 + p8 * e1, c6)
    bits = sum(a[:, 2 + i] << (8 * i) for i in range(6))
    ix = np.stack([(bits >> (3 * i)) & 7 for i in range(16)], 1)
    return np.take_along_axis(pal, ix, 1).reshape(h // 4, w // 4, 4, 4).transpose(0, 2, 1, 3).reshape(h, w).astype(np.uint16)


def u16(nom):
    return np.frombuffer(lire(nom)[128:], np.uint16)


DATA = [lire('eco%02d_data.dds.6' % i) for i in range(16)]
A = np.array([bc4(b, 1024, 1024, 16, 0) for b in DATA])
B = np.array([bc4(b, 1024, 1024, 16, 8) for b in DATA])
H = np.array([u16('eco%02d_elev.dds' % i) for i in range(16)])
H = H.reshape(16, int(round(H.shape[1]**.5)), -1)
ECO = np.frombuffer(lire('ecoindex.bin'), np.uint8).reshape(2048, 4096)
RO = np.frombuffer(lire('randomoffset.bin'), np.uint8).reshape(2048, 4096)
EL = u16('nyx1_elev.dds').reshape(2048, 4096).astype(float)
SG = bc4(lire('nyx1_soil_amount.dds.6'), 2048, 1024, 16, 0).astype(float)
SOIL = (np.frombuffer(lire('nyx1_geo_soil_type.dds')[128:], np.uint8)[:2048 * 1024 * 4].reshape(1024, 2048, 4)[:, :, 1] >> 6).astype(int) + 1
MED = np.array([bc4(lire('soil_01_%s_data.dds.6' % n), 1024, 1024, 16, 8)
                for n in ('flat_01', 'flat_02', 'flat_03', 'flat_04', 'mid_01', 'mid_02', 'steep_01', 'steep_02')]).astype(f4) / f4(257)


def frac(x):
    return x - np.floor(x)


def sph(face, u, v):
    s = np.where(face % 2 == 0, R, -R)
    a = face // 2
    p = np.stack([np.where(a == 0, s, u), np.where(a == 0, u, np.where(a == 1, s, v)), np.where(a == 2, s, v)], -1)
    return p / np.linalg.norm(p, axis=-1, keepdims=True)


def uv(p):
    z = np.clip(p[:, 2].astype(f4), f4(-1), f4(1))
    a = abs(z)
    acos = np.sqrt(f4(1) - a) * (((f4(.0747737) - a * f4(.0188236)) * a - f4(.2125329)) * a + f4(1.5707964))
    v = f4(.5) - (f4(1.5707964) - acos) * (z / (a + f4(1e-37))) / f4(3.1415927)
    x, y = (-p[:, 0]).astype(f4), (-p[:, 1]).astype(f4)
    t = np.minimum(abs(x), abs(y)) * (f4(1) / np.maximum(abs(x), abs(y)))
    s = t * t
    w = f4(.008006907)
    w = s * w - f4(.037442997)
    for c in (.0843541, -.13512176, .1988732, -.33327013, .9999994):
        w = w * s + f4(c)
    w = w * t
    w = np.where(abs(x) < abs(y), f4(1.5707964) - w, w)
    w = np.where(x < 0, f4(3.1415927) - w, w)
    w = np.where(y < 0, -w, w)
    return frac(w / f4(6.2831855) + f4(.5)), v


def stereo(p):
    z = abs(p[:, 2]) + 1
    return p[:, 0] / z * .5 + .5, p[:, 1] / z * .5 + .5


def bil(q, ix, iy, jx, jy, fx, fy):
    return (q(iy, ix) * (1 - fx) + q(iy, jx) * fx) * (1 - fy) + (q(jy, ix) * (1 - fx) + q(jy, jx) * fx) * fy


def arrondi(w):
    return np.round(w * 256) / 256


def uv_precis(p):
    """uv en double : mêmes coefficients (des float), aucun arrondi entre les opérations"""
    d = lambda x: float(f4(x))
    a = np.minimum(abs(p[:, 2]), 1)
    acos = np.sqrt(1 - a) * (((d(.0747737) - a * d(.0188236)) * a - d(.2125329)) * a + d(1.5707964))
    v = .5 - (d(1.5707964) - acos) * np.sign(p[:, 2]) / d(3.1415927)
    x, y = abs(p[:, 0]), abs(p[:, 1])
    t = np.minimum(x, y) / np.maximum(x, y)
    w = np.polyval([d(c) for c in (.008006907, -.037442997, .0843541, -.13512176, .1988732, -.33327013, .9999994)], t * t) * t
    w = np.where(x < y, d(1.5707964) - w, w)
    w = np.where(p[:, 0] > 0, d(3.1415927) - w, w)
    w = np.where(p[:, 1] > 0, -w, w)
    return w / d(6.2831855) + .5, v


def ctx(p, precis=False):
    u, v = uv_precis(p) if precis else uv(p)
    du, dv = u, v
    u, v = u.astype(f4), v.astype(f4)
    sx, sy = stereo(p)
    ud, vd = u.astype(float), v.astype(float)
    fx, fy = ud * 4096, vd * 2048
    iu, iv = np.floor(fx).astype(int), np.clip(np.floor(fy).astype(int), 0, 2047)
    q = lambda t: ((6 * t - 15) * t + 10) * t * t * t
    wx, wy = q(fx - iu), q(np.clip(fy - iv, 0, 1))
    iu &= 4095
    iu1, iv1 = (iu + 1) & 4095, np.minimum(iv + 1, 2047)
    coins = [(iv, iu, (1 - wy) * (1 - wx)), (iv, iu1, (1 - wy) * wx), (iv1, iu, wy * (1 - wx)), (iv1, iu1, wy * wx)]
    a = abs(f4(4096) * u * REP_U * f4(2)), abs(f4(2048) * v * REP_V)
    b = abs(4096 * sx * float(REP_U)).astype(f4) * f4(1.11), abs(2048 * sy * float(REP_V)).astype(f4) * f4(1.11)
    if precis:
        ru, rv, k = 4096 * float(REP_U), 2048 * float(REP_V), float(f4(1.11))
        a = frac(du * 2 * ru).astype(f4), frac(dv * rv).astype(f4)
        b = frac(ru * sx * k).astype(f4), frac(rv * sy * k).astype(f4)
    return dict(u=ud, v=vd, coins=coins, t=np.clip(10 * p[:, 2] * p[:, 2] - 1.5, 0, 1), a=a, b=b)


def ech(tex, e, x, y, dec):
    n = tex.shape[1]
    x, y = x * f4(n) - f4(dec), y * f4(n) - f4(dec)
    ix, iy = np.floor(x), np.floor(y)
    fx, fy = (x - ix).astype(float), (y - iy).astype(float)
    if dec:
        fx, fy = arrondi(fx), arrondi(fy)
    ix, iy = ix.astype(int) & (n - 1), iy.astype(int) & (n - 1)
    return bil(lambda r, c: tex[e, r, c].astype(float), ix, iy, (ix + 1) & (n - 1), (iy + 1) & (n - 1), fx, fy)


def melange(tex, c, dec):
    r = 0.
    for iv, iu, w in c['coins']:
        e, o = ECO[iv, iu], RO[iv, iu].astype(int)
        ox, oy = (o & 15).astype(f4) / f4(16), (o >> 4).astype(f4) / f4(16)
        r = r + w * ((1 - c['t']) * ech(tex, e, c['a'][0] + ox, c['a'][1] + oy, dec) + c['t'] * ech(tex, e, c['b'][0] + ox, c['b'][1] + oy, dec))
    return r


def solglobal(c):
    x, y = (c['u'] + .5 / 4096) * 2048 - .5, (c['v'] + .5 / 2048) * 1024 - .5
    ix, iy = np.floor(x).astype(int), np.floor(y).astype(int)
    return bil(lambda r, k: SG[np.clip(r, 0, 1023), k % 2048], ix, iy, ix + 1, iy + 1, arrondi(x - ix), arrondi(y - iy)) / 65535


def altglobal(c):
    x, y = c['u'] * 4096, c['v'] * 2048
    ix, iy = np.floor(x).astype(int), np.clip(np.floor(y).astype(int), 0, 2047)
    return (bil(lambda r, k: EL[np.minimum(r, 2047), k & 4095], ix, iy, ix + 1, iy + 1, x - ix, y - iy) / 65535 - .5) * 12000


def altloc(c):
    return (melange(H, c, 0) / 65535 - .5) * 2000


def haut(p):
    c = ctx(p)
    return altglobal(c) + altloc(c)


def hachage(x, y):
    x, y, k = x.astype(f4), y.astype(f4), f4(19.19)
    a, b, c = frac(x * f4(.1031)), frac(y * f4(.103)), frac(x * f4(.0973))
    q = (c + k) * b + (b + k) * a + (a + k) * c
    return frac((q + b + (q + a)) * (q + c)).astype(float), frac((q + c + (q + a)) * (q + b)).astype(float)


POIDS = [[10, .75, .5, .25, 1, 1, 1, 1], [6, 2, 1, 1.5, 1, 1, 1, 1]]
cumul = lambda w: np.r_[np.cumsum(w) / np.sum(w), [9] * (4 - len(w))]
CUM = np.array([[cumul(w[:4]), cumul(w[4:6]), cumul(w[6:])] for w in POIDS])
DEBUT, NOMBRE, JEU = np.array([0, 4, 6]), np.array([4, 2, 2]), np.array([0, 0, 1, 1, 1])


def tuile(face, ix, iy):
    q = [sph(face, (ix + a) * TM, (iy + b) * TM) for a, b in ((0, 0), (1, 0), (0, 1))]
    h = [haut(p) for p in q]
    s = [np.stack(stereo(p), -1) for p in q]
    e1, e2 = s[1] - s[0], s[2] - s[0]
    e1, e2 = [e / np.sqrt(e[:, :1] * e[:, :1] + e[:, 1:] * e[:, 1:]) for e in (e1, e2)]
    d1, d2 = np.trunc(h[1]) - np.trunc(h[0]), np.trunc(h[2]) - np.trunc(h[0])
    gx, gy = e1[:, 0] * d1 + e1[:, 1] * d2, e2[:, 0] * d1 + e2[:, 1] * d2
    pente = np.maximum(abs(gx), abs(gy)) / TM
    u, v = [a.astype(float) for a in uv(q[0])]
    sol = SOIL[np.clip(np.floor(v * 1024 + .5).astype(int), 0, 1023), np.floor(u * 2048 + .5).astype(int) & 2047]
    sol = np.where(h[0] < 0, -1, sol)
    cat = np.where(pente <= .1, 0, np.where(pente <= .25, 1, 2))
    o1, o2 = hachage(np.trunc(np.trunc(ix + .1) / 3), np.trunc(np.trunc(iy + .1) / 3))
    m = (abs(gx) < abs(gy)).astype(int)
    t = (np.where(m == 1, gy, gx) <= 0).astype(int)
    t = np.where(face >= 2, 1 - t, t)
    rot = np.where((cat == 0) & (sol >= 0), np.floor(o2 * 3).astype(int), t * 2 - m + 1)
    cu = CUM[np.where(sol < 0, 0, JEU[np.maximum(sol, 0)]), cat]
    return DEBUT[cat] + sum(((cu[:, j] <= o1) & (j < NOMBRE[cat] - 1)).astype(int) for j in range(4)), rot


def couche(face, u, v, p, relief=False):
    """affleurement et sol de la couche intermédiaire (de -127,5 à 127,5), ou son relief en mètres"""
    sx, sy = stereo(p)
    bu, bv = frac(.5 * 31250. * sx), frac(.5 * 31250. * sy)
    fx, fy = u / TM, v / TM
    ix, iy = np.floor(fx), np.floor(fy)
    fx, fy = fx - ix, fy - iy
    wx, wy = fx * fx * (3 - 2 * fx), fy * fy * (3 - 2 * fy)
    d = 0.
    for a, b, w in ((0, 0, (1 - wx) * (1 - wy)), (1, 0, wx * (1 - wy)), (0, 1, (1 - wx) * wy), (1, 1, wx * wy)):
        jx, jy = ix + a, iy + b
        lay, rot = tuile(face, jx, jy)
        o1, o2 = hachage(np.trunc(jx * .5), np.trunc(jy * .5))
        x, y = frac(o1 * .5 + bu), frac(o2 * .5 + bv)
        r0, r1 = rot & 1, rot >> 1
        s1 = (rot ^ r1) & 1
        xx = frac(np.where(r0, y, x) * np.where(s1, -1, 1)) * 1024 - (0 if relief else .5)
        yy = frac(np.where(r0, x, y) * np.where(r1, -1, 1)) * 1024 - (0 if relief else .5)
        i, j = np.floor(xx).astype(int), np.floor(yy).astype(int)
        if relief:
            h = bil(lambda r, k: DISP[lay, r & 1023, k & 1023].astype(float), i, j, i + 1, j + 1, xx - i, yy - j) / 255
            d = d + w * (h - .5) * ECHELLE[lay] * 20
            continue
        d = d + w * bil(lambda r, k: MED[lay, r & 1023, k & 1023].astype(float), i, j, i + 1, j + 1, arrondi(xx - i), arrondi(yy - j))
    return d if relief else d - 127.5


def pente(face, u, v, e=2.):
    pu1, pu0, pv1, pv0 = sph(face, u + e, v), sph(face, u - e, v), sph(face, u, v + e), sph(face, u, v - e)
    a, b = haut(pu1) - haut(pu0), haut(pv1) - haut(pv0)
    du, dv = np.linalg.norm(pu1 - pu0, axis=-1) * R, np.linalg.norm(pv1 - pv0, axis=-1) * R
    return 1 - 1 / np.sqrt(1 + (a / du)**2 + (b / dv)**2)


def bc4_octets(b, w, h):
    """palette exacte, arrondie au plus proche (textures _displ)"""
    a = np.frombuffer(b, np.uint8)[:w * h // 2].reshape(-1, 8).astype(np.int64)
    e0, e1, k = a[:, :1], a[:, 1:2], np.arange(8)
    k8, k6 = np.r_[0, 7, 1:7], np.r_[0, 5, 1:5, 0, 0]
    c6 = np.floor(((5 - k6) * e0 + k6 * e1) / 5 + .5)
    c6[:, 6], c6[:, 7] = 0, 255
    pal = np.where(e0 > e1, np.floor(((7 - k8) * e0 + k8 * e1) / 7 + .5), c6)
    bits = sum(a[:, 2 + i] << (8 * i) for i in range(6))
    ix = np.stack([(bits >> (3 * i)) & 7 for i in range(16)], 1)
    return np.take_along_axis(pal, ix, 1).reshape(h // 4, w // 4, 4, 4).transpose(0, 2, 1, 3).reshape(h, w).astype(np.uint8)


def sol_au_point(face, u, v, p):
    """altitude, et montée du sol le long des deux axes stéréographiques : vers l'avant, à 1,22 m (local et relief) et à un pixel (carte globale)"""
    def local(q):
        a = face // 2
        n = R / abs(np.where(a == 0, q[:, 0], np.where(a == 1, q[:, 1], q[:, 2])))
        qu, qv = np.where(a == 0, q[:, 1], q[:, 0]) * n, np.where(a == 2, q[:, 1], q[:, 2]) * n
        return altloc(ctx(q, True)) + couche(face, qu, qv, q, True)

    h1, h2 = TM * .02, 2 * np.pi * R / 4096
    l0, g0 = local(p), altglobal(ctx(p, True))
    x, y = p[:, 0] / (abs(p[:, 2]) + 1), p[:, 1] / (abs(p[:, 2]) + 1)
    k, s = 1 / (x * x + y * y + 1), np.where(p[:, 2] > 0, 1., -1.)
    montee = []
    for e in ((1 + y * y - x * x, -2 * x * y, -2 * x * s), (-2 * x * y, 1 + x * x - y * y, -2 * y * s)):
        e = np.stack(e, -1) * k[:, None]
        pres, loin = [(lambda q: q / np.linalg.norm(q, axis=-1, keepdims=True))(p * R + e * h) for h in (h1, h2)]
        montee.append((local(pres) - l0) / h1 + (altglobal(ctx(loin)) - g0) / h2)
    return l0 + g0, montee[0], montee[1]


with open(ref, encoding='utf-8', newline='') as f:
    lecteur = csv.DictReader(f, delimiter=';')
    noms, lignes = lecteur.fieldnames, list(lecteur)
face = np.array([int(r['face']) for r in lignes])
u, v = [np.array([float(r[k]) for r in lignes]) for k in 'uv']
p = sph(face, u, v)
assert all((p[i] == [float(r['px']), float(r['py']), float(r['pz'])]).all() for i, r in enumerate(lignes)), 'positions différentes'
c = ctx(p)
sg, mb = solglobal(c), melange(B, c, .5) / 257
neuf = dict(agregat=melange(A, c, .5) / 65535, melange_b=mb, solglobal=sg, sol=np.clip(2 * (mb / 255 - .5) + sg, 0, 1) * 2., altloc=altloc(c),
            altglobal=altglobal(c), pente=pente(face, u, v), couche=couche(face, u, v, p))
for k, x in neuf.items():
    ancien = np.array([float(r[k]) for r in lignes])
    print('%-10s écart avec l\'ancienne valeur : médian %.3g, maximal %.3g' % (k, np.median(abs(x - ancien)), abs(x - ancien).max()))
    for r, a in zip(lignes, x):
        r[k] = repr(float(a))
with open(ref, 'w', encoding='utf-8', newline='') as f:
    w = csv.DictWriter(f, noms, delimiter=';')
    w.writeheader()
    w.writerows(lignes)

if points:
    ECHELLE = np.array([.123, .225, .377, .227, .194, .316, .258, .364])
    DISP = np.array([bc4_octets(lire('soil_01_%s_displ.dds.6' % n), 1024, 1024)
                     for n in ('flat_01', 'flat_02', 'flat_03', 'flat_04', 'mid_01', 'mid_02', 'steep_01', 'steep_02')])
    c = ctx(p, True)
    sg, mb = solglobal(c), melange(B, c, .5) / 257
    alt, mx, my = sol_au_point(face, u, v, p)
    colonnes = dict(agregat=melange(A, c, .5) / 65535, sol=np.clip(2 * (mb / 255 - .5) + sg, 0, 1) * 2., altitude=alt, montee_x=mx, montee_y=my)
    with open(points, 'w', encoding='utf-8', newline='') as f:
        w = csv.writer(f, delimiter=';')
        w.writerow(['face', 'u', 'v', *colonnes])
        w.writerows([r['face'], r['u'], r['v'], *(repr(float(x[i])) for x in colonnes.values())] for i, r in enumerate(lignes))
    print('points', len(lignes), '; altitude avec relief', alt.min(), 'à', alt.max())
