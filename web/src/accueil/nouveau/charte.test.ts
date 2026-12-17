// Les couleurs de l'application pour les vingt tableaux vivants sont CALCULEES depuis leur palette : la feuille de style
// doit porter le dernier calcul, et la fenetre Windows le meme fond de page (tests/CharteCheck mesure les contrastes).

import { readFileSync } from 'node:fs'
import { join } from 'node:path'
import { describe, expect, it } from 'vitest'
import { DEBUT, FIN, fondDePage, jetons, section, TABLEAUX } from './charte'
import { contraste, PALETTES } from './habits'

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
