"""LE RELIEF DES TABLEAUX VIVANTS (conv-2681) : fabrique wwwroot/fonds/<theme>-relief.webp à partir de <theme>.webp.

    pip install numpy pillow onnxruntime
    python web/outils/relief-tableaux.py [theme ...]        sans nom : tous

Trois plans gris l'un sur l'autre, lus par web/src/accueil/fond/tableau.ts : en bas la profondeur (blanc = près), au milieu
ce qui coule, en haut ce qui luit. La profondeur est estimée par Depth Anything V2 (base), téléchargé une fois (370 Mo)
dans le dossier temporaire. Les deux autres plans sont décrits ici, peinture par peinture, dans `zones`.
Ajouter un tableau : la peinture en 1672 x 941 dans wwwroot/fonds/, ses zones ici, sa vie dans themes.ts.
"""
import sys
import tempfile
import urllib.request
from pathlib import Path

import numpy as np
import onnxruntime
from PIL import Image, ImageDraw, ImageFilter

FONDS = Path(__file__).resolve().parents[2] / 'wwwroot' / 'fonds'
MODELE = Path(tempfile.gettempdir()) / 'depth-anything-v2-base.onnx'
ADRESSE = 'https://huggingface.co/onnx-community/depth-anything-v2-base/resolve/main/onnx/model.onnx'
L, H = 836, 470


def pente(x, a, b):
    """0 avant `a`, 1 après `b`, en douceur entre les deux."""
    k = np.clip((x - a) / (b - a), 0, 1)
    return k * k * (3 - 2 * k)


def flou(m, r):
    gris = Image.fromarray((np.clip(m, 0, 1) * 255).astype(np.uint8))
    return np.asarray(gris.filter(ImageFilter.GaussianBlur(r)), np.float32) / 255


def contour(points, r=7):
    """Une zone tracée à la main : des points (x, y) de 0 à 1, y vers le haut."""
    m = Image.new('L', (L, H))
    ImageDraw.Draw(m).polygon([(x * L, (1 - y) * H) for x, y in points], fill=255)
    return flou(np.asarray(m, np.float32) / 255, r)


def profondeur(peinture, seance):
    moyenne, ecart = np.array([.485, .456, .406], np.float32), np.array([.229, .224, .225], np.float32)
    a = (np.asarray(peinture.resize((1008, 574), Image.LANCZOS), np.float32) / 255 - moyenne) / ecart
    z = seance.run(None, {'pixel_values': a.transpose(2, 0, 1)[None]})[0][0]
    bas, haut = np.percentile(z, .5), np.percentile(z, 99.5)
    z = np.clip((z - bas) / (haut - bas), 0, 1).astype(np.float32)
    return np.clip(np.asarray(Image.fromarray(z).resize((L, H), Image.BICUBIC)), 0, 1)


def zones(theme, p, z):
    """(ce qui coule, ce qui luit) pour une peinture `p` et sa profondeur `z`."""
    x, y = np.meshgrid(np.linspace(0, 1, L), np.linspace(1, 0, H))
    r, v, b = p[..., 0], p[..., 1], p[..., 2]
    haut = p.max(2)
    vif = np.where(haut > 0, (haut - p.min(2)) / np.maximum(haut, 1e-4), 0)
    clair = p @ np.array([.3, .59, .11], np.float32)
    dore = pente(r - b, .12, .34) * pente(r - v, -.02, .06) * pente(v - b, .02, .14) * pente(haut, .28, .55)
    rien = np.zeros_like(clair)
    if theme == 'sakura':
        return pente(y, .415, .36) * pente(x + (.38 - y) * .9, .10, .30), rien
    if theme == 'glycine':
        return rien, rien
    if theme == 'kintsugi':
        return rien, flou(dore * pente(vif, .34, .52), .8)
    if theme == 'paravent':
        return rien, dore * pente(vif, .45, .70)
    if theme == 'dunes':
        return rien, pente(r - b, .30, .55) * pente(haut, .60, .85) * pente(y, .78, .70)
    if theme == 'glacier':
        return pente(y, .30, .22) * pente(x, .36, .52) * .8, pente(clair, .45, .80)
    if theme == 'porcelaine':
        return rien, flou(dore * pente(vif, .30, .50), .6) + .16 * pente(clair, .86, .97)
    if theme == 'nuages':
        return rien, pente(clair, .40, .80) * pente(y, .80, .60)
    if theme == 'fresque':
        return rien, dore * pente(vif, .38, .60) * pente(z, .22, .42)
    if theme == 'nympheas':
        return pente(y, .765, .70) * (1 - .55 * pente(v - b, .02, .12)), pente(clair, .55, .85) * .6
    if theme == 'aurore':
        voile = pente(v - (r + b) / 2, .04, .22)
        return pente(y, .44, .40) * .7, np.maximum(voile, .45 * pente(y, .46, .52))
    if theme == 'vague':
        corps = pente(z, .10, .24) * pente(y, .20, .42)
        return pente(y, .345, .30) * (1 - pente(x, .30, .62) * .75), np.maximum(dore * .8, corps * .5)
    if theme == 'foret':
        ruisseau = contour([(.50, 0), (.47, .10), (.53, .20), (.62, .27), (.71, .36), (.75, .44), (.81, .43), (.79, .33),
                            (.87, .26), (.86, .14), (.90, .06), (1, 0)])
        return ruisseau, pente(clair, .35, .70) * .6
    if theme == 'abysses':
        return rien, flou(pente(r, .16, .46), 1.2)
    if theme == 'etoiles':
        return pente(y, .405, .36) * .5, pente(y, .43, .47) + .45 * pente(y, .40, .36)
    if theme == 'automne':
        return pente(y, .365, .33) * pente(x - .17 * pente(y, .08, .27), .21, .30), pente(r - b, .35, .65) * pente(haut, .55, .90)
    if theme == 'paon':
        return rien, pente(clair, .10, .42)
    if theme == 'amethyste':
        return rien, pente(clair, .42, .82)
    if theme == 'bouquet':
        return rien, pente(clair, .30, .75)
    if theme == 'laque':
        return rien, np.maximum(dore, pente(clair, .42, .72))
    raise SystemExit(f'« {theme} » : ses zones ne sont pas décrites dans `zones`')


def principal(themes):
    if not MODELE.exists():
        urllib.request.urlretrieve(ADRESSE, MODELE)
    options = onnxruntime.SessionOptions()
    options.intra_op_num_threads = 4
    seance = onnxruntime.InferenceSession(str(MODELE), options)
    for theme in themes or sorted(f.stem for f in FONDS.glob('*.webp') if not f.stem.endswith('-relief')):
        peinture = Image.open(FONDS / f'{theme}.webp').convert('RGB')
        z = profondeur(peinture, seance)
        eau, luit = zones(theme, np.asarray(peinture.resize((L, H), Image.LANCZOS), np.float32) / 255, z)
        plans = np.concatenate([np.clip(luit, 0, 1), np.clip(eau, 0, 1), flou(z, .7)])
        Image.fromarray((plans * 255).astype(np.uint8)).convert('RGB').save(FONDS / f'{theme}-relief.webp', quality=82, method=6)
        print(theme, flush=True)


principal(sys.argv[1:])
