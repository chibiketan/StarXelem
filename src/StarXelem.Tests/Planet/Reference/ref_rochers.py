"""Cellules gagnantes et amas de savrilium de référence (étapes 2 et 3), avec la formule de latitude du jeu.
Depuis le 2027-01-01, ces listes et nyx1-ref-seuils.csv sont refaites par le C# (palette, sol global et arrondis du jeu, absents de ces scripts).
Les cartes de géologie et de sol se lisent au pixel le plus proche (V.pix), la carte des terres au pixel inférieur (V.terre) : voir ref_terrain.py.
À lancer depuis le dossier de travail de l'analyse (cwd), avec PYTHONIOENCODING=utf-8, une fois les fichiers v_*.npz écrits :
savrilium.lance() avec SAVR_ROCHE=6 (v_regle), sans variable (v_ref), puis les 9 variantes de sensib.py.
    python ref_rochers.py <dossier_sortie> <nyx1-ref-cellules.csv existant, pour les bornes des régions>
"""
import sys, os, csv, numpy as np
sys.path.insert(0, os.getcwd())
import terrain as T
import savrilium as V
import autour as A

out, old = sys.argv[1:3]


def gagnantes(face, cx, cy):
    """distribution gagnante de chaque cellule (-1 : aucune), départage compris (autour.gagnantes)"""
    x, y = (cx + .5) * V.S, (cy + .5) * V.S; r2 = (x * x + y * y) / V.R**2; P = T.sph2(face, x, y); yy, xx = V.pix(P)
    h = cx * 0x1f123bb5 + cy * 0x05491333; best = np.full(len(cx), -1); nb = np.zeros(len(cx))
    for i, nom, ty, k, st, en, p in A.DISTS:
        z, s = (V.GEO, A.V_GS) if ty == 'eGeology' else (V.SOIL, V.SS)
        ok = (V.U(V.u32(h + 29 * i)) < p / (1 + r2)**1.5) & (z[yy, xx] == k) & (s[yy, xx] >= st) & (s[yy, xx] <= en) & V.terre(P)
        nb += ok; best = np.where(ok & ((nb == 1) | (V.U(V.u32(h + 0x3d1 * i)) * nb < 1)), i, best)
    return best


# --- cellules : mêmes régions que le fichier existant
R = [[int(a) for a in l.split(';')[1:]] for l in open(old, encoding='utf-8') if l.startswith('region')]
C = []
for f, x0, x1, y0, y1 in R:
    X, Y = np.meshgrid(np.arange(x0, x1 + 1, dtype=np.int64), np.arange(y0, y1 + 1, dtype=np.int64)); X, Y = X.ravel(), Y.ravel()
    for q in np.array_split(np.arange(len(X)), 8):
        b = gagnantes(np.full(len(q), f), X[q], Y[q]); k = b >= 0; C += [(f, a, c, d) for a, c, d in zip(X[q][k], Y[q][k], b[k])]
with open(os.path.join(out, 'nyx1-ref-cellules.csv'), 'w', newline='', encoding='utf-8') as fo:
    w = csv.writer(fo, delimiter=';'); w.writerow(['kind', 'face', 'a', 'b', 'c', 'd'])
    w.writerows(['region', *r] for r in R); w.writerows(['cell', *c, 0] for c in C)
print('cellules', len(C), 'dans', len(R), 'régions')

# --- amas
lire = lambda n: np.load('v_%s.npz' % n)
z = lire('ref'); o = z['o']; print('cellules dans la zone du savrilium', int(z['s'][1])); r6 = lire('regle')['o']
cell = lambda O: [tuple(c) for c in O[:, :3].astype(int)]
co, c6 = cell(o), cell(r6); K = sorted(set(co)); idx = {k: i for i, k in enumerate(K)}; M = len(K)
var = [set(cell(lire(n)['o'])) for n in ('ap4', 'am4', 'ap8', 'am8', 'sp', 'sm', 'ep', 'tm', 'med')]
sept = np.array([sum(k in v for v in var[:7]) for k in K]); neuf = np.array([all(k in v for v in var) for k in K])
i0 = np.array([idx[k] for k in co]); u = np.zeros(M); u[i0] = o[:, 3]; nb0 = np.bincount(i0, minlength=M)
conf = np.where(neuf & (u < .983), 'forte', np.where(sept >= 5, 'moyenne', 'faible'))
c = np.array([idx[k] for k in c6]); P = T.sph2(r6[:, 0].astype(int), r6[:, 4], r6[:, 5]); nb = np.bincount(c, minlength=M)
X = np.stack([np.bincount(c, P[:, a], M) for a in range(3)], 1); X /= np.maximum(np.linalg.norm(X, axis=1), 1e-9)[:, None]; h = np.bincount(c, r6[:, 6], M) / np.maximum(nb, 1); X *= (V.R + h)[:, None]
big = np.zeros(M); np.maximum.at(big, c, V.TAI[r6[:, 7].astype(int)]); pe = np.zeros(M); np.maximum.at(pe, c, r6[:, 11])
with open(os.path.join(out, 'nyx1-ref-savrilium-amas.csv'), 'w', newline='', encoding='utf-8') as fo:
    w = csv.writer(fo, delimiter=';'); w.writerow('x_m;y_m;z_m;altitude_m;rochers;plus_gros_rocher_m;pente_deg;rochers_sans_regle;confiance'.split(';'))
    for i in sorted(np.nonzero(nb)[0], key=lambda i: -X[i, 2]):
        w.writerow(['%.1f' % a for a in X[i]] + ['%.0f' % h[i], nb[i], '%.1f' % big[i], '%.0f' % pe[i], nb0[i], conf[i]])
# savrilium.py ne départage pas les cellules disputées : ce que le jeu donne à un autre minerai
KA = np.array(K); g = gagnantes(KA[:, 0], KA[:, 1].astype(np.int64), KA[:, 2].astype(np.int64)) == V.DIST
print('sans départage : rochers', len(o), 'amas', M, '; règle : rochers', len(r6), 'amas', (nb > 0).sum())
print('après départage : rochers', nb0[g].sum(), 'amas', g.sum(), '; règle : rochers', nb[g].sum(), 'amas', (g & (nb > 0)).sum(), '; amas de la liste perdus', (~g & (nb > 0)).sum())
