"""LES OBJETS DE L'ACCUEIL : une planche dessinee par ChatGPT devient des icones pretes a poser (conv-3057, 21/12/2026).

    python outils/decouper-objets.py <planche.png> <nom,nom,...> [--colonnes 3] [--sortie ../wwwroot/objets/or]
                                     [--encre '#28262E' | --tons '#22304A,#FFFFFF'] [--sans-ombre]

Chaque objet de la planche (rangee par rangee, de gauche a droite) devient <sortie>/<nom>.webp : centre sur le plus petit
cercle qui le contient, et au meme poids a l'oeil que les autres : un objet elance remplit son
cercle, un objet plein laisse de l'air. Son ombre est dans l'image : posee par la feuille (drop-shadow), elle se recalculait a
chaque pas d'une carte qu'on deplace (mesure : 34 ms contre 25 sur les images les plus lentes). Code de sortie : 0 tout est ecrit, 1 un objet touche le bord de sa case ou manque,
2 usage. Demande Pillow et numpy.

LES JEUX SOBRES (/swipe conv-3324) sont des aplats, sans ombre (--sans-ombre), dont le grain de ChatGPT s'efface. --encre : la planche est
sur fond blanc, chaque pixel devient cette seule encre, plus ou moins opaque ; le blanc du dessin est donc transparent. --tons : un
carreau et son dessin, chaque pixel passe entre ces deux couleurs, l'opacite reste celle de la planche.

LA PLANCHE se dessine par le compte ChatGPT (<Autowin>/scripts/image-chatgpt.mjs --fond transparent --ratio 3:2), six
objets a la fois, avec en --reference une planche deja faite : c'est elle qui tient la famille. Les autres jeux d'icones ont
leurs consignes dans outils/planches-icones.md. Celle des vingt-cinq objets d'or, a reprendre mot pour mot :

  A sprite sheet of SIX icons, arranged in a strict grid of 3 columns by 2 rows, all cells the same square size, generous
  even spacing between icons, fully transparent background, no shadow on the ground, no frame, no letters, no words.
  The attached image is the first sheet of the SAME icon family: match its style, gold colour, lighting, roundness and
  level of detail EXACTLY. Draw NEW objects, do not redraw the objects of the reference.
  Style: miniature goldsmith jewels, sculpted three-dimensional solid objects in warm polished antique gold (#E4BD73 mid
  tone, #FFF2CD highlights, #8A6430 shadows), soft studio light from the upper left, smooth rounded chunky volumes, satin
  finish with crisp highlights, some large parts in smooth ivory enamel and ONE small coral-red enamel accent per object.
  Elegant, premium, like luxury 3D app icons. Each object is bold, simple, thick, with a compact roundish silhouette
  filling 85 percent of its cell, instantly readable at 45 pixels. No thin parts, no tiny details, no black outlines.
  Row 1, left to right: (1) ... (2) ... (3) ...  Row 2, left to right: (4) ... (5) ... (6) ...
"""
import argparse
import math
import pathlib
import sys

import numpy as np
from PIL import Image, ImageFilter

# Deux fois la plus grande taille affichee (un bouton de la barre sous la loupe, sur un ecran a 200 %).
COTE = 240
# L'image entiere, un cinquieme plus large pour loger l'ombre : la feuille en tient compte (.na-w__dessin, .na-dessin).
TOILE = 288
# La part de son cercle que couvre l'objet moyen de la premiere planche : la mesure commune de toute la famille.
PLEIN = .79


def cercle(masque):
    """Le plus petit cercle qui contient l'objet : son centre glisse vers le point le plus loin."""
    ys, xs = np.nonzero(masque)
    points = np.stack([xs, ys], 1).astype(float)
    centre, pas = (points.min(0) + points.max(0)) / 2, .1
    for _ in range(400):
        loin = np.hypot(*(points - centre).T)
        centre, pas = centre + (points[loin.argmax()] - centre) * pas, pas * .985
    return centre, np.hypot(*(points - centre).T).max()


def sans_miettes(masque, part=.02):
    """Seulement les morceaux qui pesent : ChatGPT laisse parfois une poussiere, qui decentrerait l'objet."""
    petit = np.array(Image.fromarray((masque * 255).astype('uint8')).filter(ImageFilter.MaxFilter(9)).resize((128, 128))) > 60
    vu, tailles = np.zeros(petit.shape, int), [0]
    for depart in zip(*np.nonzero(petit)):
        if vu[depart]:
            continue
        numero, taille, pile = len(tailles), 0, [depart]
        vu[depart] = numero
        while pile:
            y, x = pile.pop()
            taille += 1
            for v in ((y + 1, x), (y - 1, x), (y, x + 1), (y, x - 1)):
                if 0 <= v[0] < 128 and 0 <= v[1] < 128 and petit[v] and not vu[v]:
                    vu[v] = numero
                    pile.append(v)
        tailles.append(taille)
    gardes = [i for i, t in enumerate(tailles) if t > max(tailles) * part]
    return masque & (np.array(Image.fromarray((np.isin(vu, gardes) * 255).astype('uint8')).resize(masque.shape[::-1], 0)) > 0)


def couleur(texte):
    return np.array([int(texte[i:i + 2], 16) for i in (1, 3, 5)], float)


def entre(pixels, de, vers):
    """Ou se trouve chaque pixel entre deux couleurs, de 0 a 1 ; le grain des deux bouts s'efface."""
    axe = vers - de
    return np.clip(((pixels[..., :3] - de) @ axe / (axe @ axe) - .06) / .86, 0, 1)


def en_encre(pixels, encre):
    alpha = entre(pixels, np.full(3, 255.), couleur(encre))
    return np.dstack([np.broadcast_to(couleur(encre), (*alpha.shape, 3)), alpha * 255]).round().astype('uint8')


def en_deux_tons(pixels, tons):
    carreau, dessin = (couleur(t) for t in tons.split(','))
    part = entre(pixels, carreau, dessin)[..., None]
    return np.dstack([carreau + (dessin - carreau) * part, pixels[..., 3]]).round().astype('uint8')


def coupes(plein, combien):
    """Les bords des cases : pres de la coupe egale, le milieu du vide (ChatGPT deborde parfois un peu de sa grille)."""
    total, bords = len(plein), [0]
    for i in range(1, combien):
        milieu, jeu = i * total // combien, total // combien // 7
        zone = plein[milieu - jeu:milieu + jeu]
        vides = zone == zone.min()
        ou = np.nonzero(vides)[0]
        debut = fin = int(ou[np.abs(ou - jeu).argmin()])
        while debut and vides[debut - 1]:
            debut -= 1
        while fin + 1 < len(vides) and vides[fin + 1]:
            fin += 1
        bords.append(milieu - jeu + (debut + fin + 1) // 2)
    return [*bords, total]


def sur_toile(objet):
    toile = Image.new('RGBA', (TOILE, TOILE))
    toile.paste(objet, ((TOILE - COTE) // 2,) * 2)
    return toile


def avec_ombre(objet):
    """L'objet au milieu de la toile, son ombre douce dessous."""
    bord = (TOILE - COTE) // 2
    toile, forme = Image.new('RGBA', (TOILE, TOILE)), Image.new('L', (TOILE, TOILE))
    forme.paste(objet.getchannel('A'), (bord, bord + 11))
    ombre = Image.new('RGBA', toile.size, (26, 18, 8, 0))
    ombre.putalpha(forme.filter(ImageFilter.GaussianBlur(8)).point(lambda a: a * .52))
    toile.paste(objet, (bord, bord))
    ombre.alpha_composite(toile)
    return ombre


def decouper(planche, noms, colonnes, sortie, encre=None, tons=None, ombre=True):
    image = Image.open(planche).convert('RGBA')
    pixels, rangees = np.asarray(image), math.ceil(len(noms) / colonnes)
    if encre or tons:
        pixels = en_encre(pixels, encre) if encre else en_deux_tons(pixels, tons)
    opaque = pixels[..., 3] > 40
    lignes = coupes(opaque.sum(1), rangees)
    sortie.mkdir(parents=True, exist_ok=True)
    fautes = 0
    for i, nom in enumerate(noms):
        (r, c) = divmod(i, colonnes)
        rangee = slice(lignes[r], lignes[r + 1])
        bords = coupes(opaque[rangee].sum(0), colonnes)
        case = pixels[rangee, bords[c]:bords[c + 1]]
        masque = case[..., 3] > 40
        if not masque.any():
            print(f'{nom} : la case est vide', file=sys.stderr)
            fautes += 1
            continue
        masque = sans_miettes(masque) if ombre else sans_miettes(masque, .004)
        # Sa matiere (la moitie de l'opacite), pas le halo que ChatGPT laisse parfois autour.
        bord = np.concatenate([case[0], case[-1], case[:, 0], case[:, -1]])
        if (bord[:, 3] > 128).any():
            print(f'{nom} : l\'objet touche le bord de sa case, il serait coupe', file=sys.stderr)
            fautes += 1
        centre, rayon = cercle(masque)
        plein = math.sqrt(masque.sum() / math.pi) / rayon
        demi = rayon * max(1, 1.03 * (plein / PLEIN) ** .45)
        if tons:
            # Un carreau se mesure a son cote : par son cercle, ses coins le rapetissaient.
            ys, xs = np.nonzero(masque)
            centre = np.array([xs.min() + xs.max(), ys.min() + ys.max()]) / 2
            demi = max(np.ptp(xs), np.ptp(ys)) / 2 * 1.1
        # Le bord doux de l'objet reste ; les miettes partent.
        propre = case.copy()
        propre[..., 3] = np.where(np.array(Image.fromarray((masque * 255).astype('uint8')).filter(ImageFilter.MaxFilter(9))) > 0, case[..., 3], 0)
        cadre = [round(v) for v in (centre[0] - demi, centre[1] - demi, centre[0] + demi, centre[1] + demi)]
        fichier = sortie / f'{nom}.webp'
        objet = Image.fromarray(propre, 'RGBA').crop(cadre).resize((COTE, COTE), Image.LANCZOS)
        (avec_ombre if ombre else sur_toile)(objet).save(fichier, 'WEBP', quality=86, method=6)
        print(f'{fichier.name} : plein a {plein:.0%}, {fichier.stat().st_size // 1024} Ko')
    return fautes


if __name__ == '__main__':
    a = argparse.ArgumentParser(description='Decoupe une planche d\'objets d\'or en icones (voir l\'en-tete du fichier).')
    a.add_argument('planche', type=pathlib.Path)
    a.add_argument('noms', help='dans l\'ordre de la planche, separes par des virgules')
    a.add_argument('--colonnes', type=int, default=3)
    a.add_argument('--sortie', type=pathlib.Path, default=pathlib.Path(__file__).parents[2] / 'wwwroot' / 'objets' / 'or')
    a.add_argument('--encre')
    a.add_argument('--tons')
    a.add_argument('--sans-ombre', action='store_true')
    o = a.parse_args()
    sys.exit(1 if decouper(o.planche, o.noms.split(','), o.colonnes, o.sortie, o.encre, o.tons, not o.sans_ombre) else 0)
