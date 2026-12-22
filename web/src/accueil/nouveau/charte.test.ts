// Les couleurs de l'application pour les vingt tableaux vivants sont CALCULEES depuis leur palette : la feuille de style
// doit porter le dernier calcul, et la fenetre Windows le meme fond de page (tests/CharteCheck mesure les contrastes).

import { readFileSync } from 'node:fs'
import { join } from 'node:path'
import { describe, expect, it } from 'vitest'
import { DEBUT, FIN, fondDePage, jetons, jetonsDuPanneau, PANNEAUX_DEBUT, PANNEAUX_FIN, PLEINES, section, sectionPanneaux, TABLEAUX } from './charte'
import { clarte, contraste, hexa, meler, palettePanneaux, PALETTES, rvb } from './habits'

const lire = (fichier: string) => readFileSync(join(import.meta.dirname, '../../../..', fichier), 'utf8').replaceAll('\r\n', '\n')

describe('la charte des tableaux vivants', () => {
  it('rig-charte.css porte le dernier calcul (sinon : npm run charte)', () => {
    const feuille = lire('wwwroot/rig-charte.css')
    expect(feuille.slice(feuille.indexOf(DEBUT), feuille.indexOf(FIN) + FIN.length)).toBe(section())
  })

  it.each(TABLEAUX)('%s : la fenetre Windows peint le fond de page de la feuille', (theme) => {
    expect(lire('AccueilEtat.cs')).toMatch(new RegExp(`new\\("${theme}",\\s*"[^"]+",\\s*"${fondDePage(PALETTES[theme]!)}"\\)`))
  })

  it.each(TABLEAUX)('%s : les textes, l\'element actif et les tuiles se lisent', (theme) => {
    const j = jetons(PALETTES[theme]!), arrets = (nom: string) => [...j[nom]!.matchAll(/#[0-9A-Fa-f]{6}/g)].map((m) => m[0])
    const couples: [string, string, string, number][] = [
      ...[j.fond!, j.surface!].flatMap((sur): [string, string, string, number][] => [['texte', j.texte!, sur, 7], ['texte-2', j['texte-2']!, sur, 4.5], ['texte-3', j['texte-3']!, sur, 4.5], ['accent', j.accent!, sur, 4.5]]),
      ['element actif', j['or-texte']!, j.or!, 4.5],
      ...[1, 2, 3, 4].flatMap((i) => arrets(`chiffre-${i}`).map((sur): [string, string, string, number] => [`tuile ${i}`, '#FFFFFF', sur, 4.5])),
    ]
    expect(couples.filter(([, a, b, seuil]) => contraste(a, b) < seuil).map(([nom, a, b]) => `${nom} ${a} sur ${b} : ${contraste(a, b).toFixed(2)}`)).toEqual([])
  })
})

// LES PANNEAUX PLEINS (plan-206476cf, 19/12/2026) : le choix « Panneaux » des reglages de l'accueil vaut pour tous les
// ecrans ; Selon le theme, en Clair et en Sombre, la portee .rig-panneau (wwwroot/rig-panneaux.css) re-declare les jetons de la charte. Ils sont
// calcules, jamais recopies : la surface et les textes sont ceux des widgets de l'accueil (palettePanneaux), et tout ce qui s'ecrit
// dans le panneau s'y lit, dans chaque theme.
describe('les panneaux pleins : selon le theme, clairs, sombres', () => {
  const combinaisons = Object.keys(PALETTES).flatMap((theme) => PLEINES.map((matiere): [string, typeof matiere] => [theme, matiere]))
  /** Une couleur du panneau, posee sur sa surface : l'hexadecimal tel quel, le rgba fondu dans la surface. */
  const sur = (couleur: string, surface: string) => {
    const m = /^rgba\((\d+), (\d+), (\d+), ([\d.]+)\)$/.exec(couleur)
    if (!m) return couleur
    const [a, s] = [[+m[1]!, +m[2]!, +m[3]!], rvb(surface)], part = Number(m[4])
    return hexa([0, 1, 2].map((i) => a[i]! * part + s[i]! * (1 - part)) as [number, number, number])
  }

  it('rig-panneaux.css porte le dernier calcul (sinon : npm run charte)', () => {
    const feuille = lire('wwwroot/rig-panneaux.css')
    expect(feuille.slice(feuille.indexOf(PANNEAUX_DEBUT), feuille.indexOf(PANNEAUX_FIN) + PANNEAUX_FIN.length)).toBe(sectionPanneaux())
  })

  it('wwwroot/index.html charge la feuille des panneaux la DERNIERE : sa portee passe devant les briques communes de meme poids', () => {
    expect([...lire('wwwroot/index.html').matchAll(/<link rel="stylesheet" href="([^"]+)"/g)].map((m) => m[1]).at(-1)).toBe('rig-panneaux.css')
  })

  it.each(combinaisons)('%s en panneaux %s : la surface et les textes sont ceux des widgets de l\'accueil (palettePanneaux)', (theme, matiere) => {
    const p = palettePanneaux(PALETTES[theme]!, matiere), j = jetonsDuPanneau(PALETTES[theme]!, matiere)
    expect([j.surface, j.texte]).toEqual([p.surface, p.texte])
  })

  it.each(combinaisons)('%s en panneaux %s : texte, texte secondaire, accent et teintes se lisent sur le panneau', (theme, matiere) => {
    const j = jetonsDuPanneau(PALETTES[theme]!, matiere), surface = j.surface!
    // Rien n'est plus sombre que le noir : un champ s'y detache en s'eclaircissant.
    if (matiere === 'sombre') expect([surface, clarte(j.champ!) > 0, clarte(j.fond!) > 0]).toEqual(['#000000', true, true])
    const fonds: [string, string][] = [['surface', surface], ['champ', j.champ!], ['fond-2', sur(j['fond-2']!, surface)], ['zebre', sur(j.zebre!, surface)]]
    const saisie = meler(surface, j.accent!, .06)
    const couples: [string, string, string, number][] = [
      ['erreur sur la zone de saisie', j.erreur!, saisie, 4.5],
      ['alerte sur la zone de saisie', j.alerte!, saisie, 4.5],
      ...fonds.flatMap(([ou, fond]): [string, string, string, number][] => [
        [`texte sur ${ou}`, j.texte!, fond, 7], [`texte-2 sur ${ou}`, j['texte-2']!, fond, 4.5], [`texte-3 sur ${ou}`, j['texte-3']!, fond, 4.5],
        [`accent sur ${ou}`, j.accent!, fond, 4.5],
      ]),
      // Une teinte s'ecrit sur le panneau, et l'encre de la surface s'ecrit sur elle (pastilles en degrade) : le meme rapport.
      ...['alerte', 'erreur', 'palier-vide', 'palier-moyen', 'palier-haut', 'verbe-ouvrir', 'verbe-trouver', 'verbe-modifier', 'verbe-surveiller',
        'verbe-facturer', 'verbe-configurer'].map((nom): [string, string, string, number] => [nom, j[nom]!, surface, 4.5]),
    ]
    expect(couples.filter(([, a, b, seuil]) => contraste(a, b) < seuil).map(([nom, a, b]) => `${nom} ${a} sur ${b} : ${contraste(a, b).toFixed(2)}`)).toEqual([])
  })
})
