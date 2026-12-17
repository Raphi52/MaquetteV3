// RIEN D'ORPHELIN dans l'accueil (conv-2689, au retrait des cartes a anneaux) : la feuille wwwroot/rig-nouvel-accueil.css, les
// composants de ce dossier et les couleurs de habits.ts se repondent. Retirer un composant sans ses styles, ou un style encore
// utilise, se voit ici.

import { readdirSync, readFileSync } from 'node:fs'
import { join } from 'node:path'
import { describe, expect, it } from 'vitest'
import { couleurs, PALETTES } from './habits'

const ici = import.meta.dirname, feuille = readFileSync(join(ici, '../../../../wwwroot/rig-nouvel-accueil.css'), 'utf8').replace(/\/\*[\s\S]*?\*\//g, '')
const composants = readdirSync(ici).filter((f) => /\.tsx?$/.test(f) && !/\.test\./.test(f)).map((f) => readFileSync(join(ici, f), 'utf8').replace(/^\s*(\/\/|\*|\/\*).*$/gm, '')).join('\n')
const tous = (texte: string, motif: RegExp) => [...new Set([...texte.matchAll(motif)].map((m) => m[1]!))].sort()

/** Les classes d'un composant : « na-w na-w--deplace », et les debuts que le code complete (« na-w__poignee--${c} »). */
const ecrites = tous(composants, /(?<![\w-])((?:rig-)?na-[\w-]+)/g)
const debuts = ecrites.filter((c) => /(--|__|-)$/.test(c))
const stylees = tous(feuille, /\.((?:rig-)?na(?:-[\w-]+)?)/g).filter((c) => c !== 'rig-na')

describe('la feuille du nouvel accueil', () => {
  it('chaque classe stylee est ecrite par un composant', () => {
    expect(stylees.filter((c) => !ecrites.includes(c) && !debuts.some((d) => c.startsWith(d)) && !/^na-(relancer|reprendre|traiter)$/.test(c))).toEqual([])
  })

  it('chaque classe ecrite a son style', () => {
    expect(ecrites.filter((c) => !debuts.includes(c) && !stylees.includes(c))).toEqual([])
    for (const d of debuts) expect(d === 'na-' || stylees.some((c) => c.startsWith(d)), d).toBe(true)
  })

  it('chaque couleur d\'un habit est lue, et chaque couleur lue existe', () => {
    const posees = Object.keys(couleurs(PALETTES.clair!)), lues = tous(feuille + composants, /var\(--na-([\w-]+)/g), locales = tous(feuille + composants, /--na-([\w-]+)'?\s*:/g)
    expect(posees.filter((c) => !lues.includes(c))).toEqual([])
    expect(lues.filter((c) => !posees.includes(c) && !locales.includes(c) && !['visee', 'bec'].includes(c))).toEqual([])
  })
})
