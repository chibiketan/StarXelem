"""Échantillon de référence pour le portage C# (étape 1) : valeurs de terrain, lieux et distributions.
À lancer depuis le dossier de travail de l'analyse (cwd), avec PYTHONIOENCODING=utf-8 :
    python ref_terrain.py <dossier_sortie>
Depuis le 2026-12-23, terrain.py, savrilium.py et zones.py doivent calculer u et v comme le jeu (0x1429d5090, simple précision, voir
PlanetTerrain.GameUv), et non avec arctan2 et arcsin ; relancer zones.py d'abord, qui écrit cartes.npz.
Depuis le 2027-01-01, les colonnes de terrain de nyx1-ref-terrain.csv sont recalculées ensuite par ref_terrain_jeu.py (palette, sol global et
arrondis du jeu).
Dans savrilium.py, pix arrondit au pixel le plus proche (floor(u·2048 + 0,5), 0x1428f4910) et terre(P) lit LAND au pixel inférieur.
"""
import sys, os, csv, json, pickle, numpy as np
sys.path.insert(0, os.getcwd())
import terrain as T
import savrilium as V

out = sys.argv[1]; os.makedirs(out, exist_ok=True)
R = 1e6
rng = np.random.default_rng(20261221)

# --- points : 1 500 au hasard sur les 6 faces, gardés s'ils sont sur terre, + les points validés en jeu
faces, us, vs = [], [], []
while len(faces) < 1500:
    f = int(rng.integers(0, 6)); u, v = rng.uniform(-R, R, 2)
    P = T.sph2(np.array([f]), np.array([u]), np.array([v]))
    if V.terre(P)[0]:
        faces.append(f); us.append(u); vs.append(v)
# points validés (repère nyx1, en m) : on retrouve face et (u, v) par projection sur le cube
def cube(p):
    p = np.asarray(p, float); a = int(np.argmax(abs(p))); s = p[a]; f = 2 * a + (0 if s > 0 else 1); q = p / abs(s) * R
    u, v = [(q[1], q[2]), (q[0], q[2]), (q[0], q[1])][a]; return f, u, v
for p in [(842710.3, -62252.9, 535292.7), (840478.9, -70116.4, 537997.7), (842830.7, -75385.3, 534220.6),
          (-881942.8, 199500.9, 438207.9), (-265230.3, -567375.5, -785146.9)]:
    f, u, v = cube(p); faces.append(f); us.append(u); vs.append(v)
faces = np.array(faces); us = np.array(us); vs = np.array(vs)

rows = []
for i in range(len(faces)):
    f = faces[i:i+1]; u = us[i:i+1]; v = vs[i:i+1]
    P = T.sph2(f, u, v); c = T.ctx(P); yy, xx = V.pix(P)
    iv, iu, _ = c['C'][0]
    d = V.couche(f, u, v, P)
    rows.append(dict(face=int(f[0]), u=repr(float(u[0])), v=repr(float(v[0])),
                     px=repr(float(P[0, 0])), py=repr(float(P[0, 1])), pz=repr(float(P[0, 2])),
                     eco=int(T.eco[iv[0], iu[0]]), ro=int(T.ro[iv[0], iu[0]]),
                     agregat=repr(float(T.agregat(c)[0])), melange_b=repr(float(T.melange(T.B, c, .5)[0])),
                     solglobal=repr(float(T.solglobal(c)[0])), sol=repr(float(T.sol(c)[0])),
                     altloc=repr(float(T.altloc(c)[0])), altglobal=repr(float(V.globalt(c)[0])),
                     pente=repr(float(V.pente(f, u, v)[0])), couche=repr(float(d[0])),
                     geo=int(V.GEO[yy[0], xx[0]]), soil=int(V.SOIL[yy[0], xx[0]]), ss=int(V.SS[yy[0], xx[0]]), land=int(V.terre(P)[0])))
with open(os.path.join(out, 'nyx1-ref-terrain.csv'), 'w', newline='', encoding='utf-8') as fo:
    w = csv.DictWriter(fo, fieldnames=list(rows[0].keys()), delimiter=';'); w.writeheader(); w.writerows(rows)

# --- lieux (orient.py) et hubs (navpts / reperes)
L = pickle.load(open('lieux.pkl', 'rb'))
with open(os.path.join(out, 'nyx1-ref-lieux.csv'), 'w', newline='', encoding='utf-8') as fo:
    w = csv.writer(fo, delimiter=';'); w.writerow(['name', 'locationType', 'x', 'y', 'z'])
    for n, lt, p in L: w.writerow([n, lt, repr(float(p[0])), repr(float(p[1])), repr(float(p[2]))])
H = pickle.load(open('hubs.pkl', 'rb'))
with open(os.path.join(out, 'nyx1-ref-hubs.csv'), 'w', newline='', encoding='utf-8') as fo:
    w = csv.writer(fo, delimiter=';'); w.writerow(['name', 'x', 'y', 'z', 'extra'])
    for n, p, e in H: w.writerow([n, repr(float(p[0])), repr(float(p[1])), repr(float(p[2])), str(e)])

# --- distributions (minerais.py -> zones.json) et cartes globales : comptes de pixels
Z = json.load(open('zones.json'))
with open(os.path.join(out, 'nyx1-ref-distributions.csv'), 'w', newline='', encoding='utf-8') as fo:
    w = csv.writer(fo, delimiter=';'); w.writerow(['ressource', 'type', 'nom', 'id', 'debut', 'fin', 'densite', 'zone_km2', 'amas', 'tailles'])
    w.writerows(Z)
C = np.load('cartes.npz')
stats = {'land_pixels': int(C['land'].sum()), 'geo_counts': np.bincount(C['geo'].ravel(), minlength=4).tolist(),
         'soil_counts': np.bincount(C['soil'].ravel(), minlength=5).tolist(), 'eco_counts': np.bincount(T.eco.ravel(), minlength=16).tolist(),
         'lieux': len(L), 'lieux_par_type': {k: int(v) for k, v in zip(*np.unique([x[1] for x in L], return_counts=True))}, 'hubs': len(H)}
json.dump(stats, open(os.path.join(out, 'nyx1-ref-stats.json'), 'w'), indent=1, ensure_ascii=False)
print(len(rows), 'points ;', stats)
