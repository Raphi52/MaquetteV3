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

/** Les regles de la feuille : leurs selecteurs (coupes aux virgules hors parentheses) et leur corps. */
const regles = [...feuille.matchAll(/([^{}]+)\{([^{}]*)\}/g)].map(([, tete, corps]) => ({
  selecteurs: tete!.split(/,(?![^(]*\))/).map((s) => s.replace(/\s+/g, ' ').trim()),
  corps: corps!.replace(/\s+/g, ' '),
}))
/** Le dernier fond pose sur ce selecteur exact. */
const fond = (selecteur: string) => regles.filter((r) => r.selecteurs.includes(selecteur)).map((r) => /(?:^|;)\s*background:([^;]+)/.exec(r.corps)?.[1]?.trim()).filter(Boolean).at(-1)

// Demande du 21/12/2026 (conv-3025) : le lisere du dock autour des widgets, de la recherche et des onglets, et en sombre
// les widgets a la couleur du dock plutot qu'a leur propre fond.
describe('le lisere et la couleur du dock', () => {
  it('le meme lisere entoure le dock, les widgets, la recherche et les onglets', () => {
    const lisere = regles.find((r) => r.selecteurs.includes('.na-dock::before'))
    expect(lisere?.selecteurs).toEqual(expect.arrayContaining(['.na-w::before', '.na-tete .rig-recherche--fixe::after', '.rig-vonglet::before']))
    // L'or uni du « + », trace en ombre interieure : le degrade decoupe par un masque sortait trouble (conv-3027).
    expect(lisere?.corps).toContain('box-shadow: inset 0 0 0 var(--na-lisere, calc(var(--na-u) * .1)) var(--na-metal-3)')
    expect(lisere?.corps).not.toMatch(/mask|gradient/)
  })

  it('en sombre, les widgets ont la couleur du dock', () => {
    expect([fond('.rig-na--nuit .na-w'), fond('.rig-na--tableau.rig-na--nuit .na-w')])
      .toEqual([fond('.na-dock'), fond('.rig-na--tableau.rig-na--nuit .na-dock')])
    expect(fond('.na-dock')).toBeTruthy()
  })

  // Demande du 21/12/2026 (conv-3025) : « pour nature morte en mode sombre [...] ils doivent pas etre transparents ».
  it('Nature morte en sombre : widgets, dock et recherche pleins, a la couleur du dock, sans verre', () => {
    const plein = regles.find((r) => r.selecteurs.includes('[data-rig-theme="bouquet"] .rig-na--tableau.rig-na--nuit :is(.na-w, .na-dock)'))
    expect(plein?.selecteurs).toContain('[data-rig-theme="bouquet"] .rig-na--tableau.rig-na--nuit .na-tete .rig-recherche--fixe::before')
    expect(plein?.corps).toContain(`background: ${fond('.na-dock')};`)
    expect(plein?.corps).toContain('backdrop-filter: none;')
  })
})

// Demande du 22/12/2026 (conv-3101) : « le sombre ca doit etre noir ». Ni la teinte d'accent des widgets de nuit, ni le verre du
// dock des tableaux ne doivent passer devant.
it('en panneaux Sombre, les widgets, le dock, les menus et la recherche sont pleins, a leur surface seule', () => {
  const noir = regles.find((r) => r.selecteurs.includes(':root[data-rig-panneaux="sombre"] .rig-na.rig-na--nuit :is(.na-w, .na-dock, .na-vide, .na-menu__liste)'))
  expect(noir?.selecteurs).toContain(':root[data-rig-panneaux="sombre"] .rig-na.rig-na--nuit .na-tete .rig-recherche--fixe')
  expect(noir?.selecteurs).toContain(':root[data-rig-panneaux="sombre"] .rig-na.rig-na--nuit .na-tete .rig-recherche--fixe::before')
  expect(noir?.corps).toContain('background: var(--na-surface);')
  expect(noir?.corps).toContain('backdrop-filter: none;')
})

// Demandes du 20/12/2026 (la barre du bas) et du 22/12/2026 (les cartes, conv-3058) : « enleve les ronds autour des icones ».
// L'icone se pose sur sa carte ou sur la barre ; rien ne se dessine autour d'elle.
it('aucun rond ni halo autour des icones des cartes et de la barre du bas', () => {
  const autour = regles.filter((r) => r.selecteurs.some((s) => /\.(na-w__(objet|dessin)|na-touche__rond|na-dessin)(?![\w-])[^ ]*$/.test(s)))
  expect(autour.length).toBeGreaterThan(3)
  for (const { selecteurs, corps } of autour) expect(corps, selecteurs.join()).not.toMatch(/border-radius: (50%|calc\(var\(--na-u\) \* 9\))|(?:^|[; ])(background|border|box-shadow|mask|clip-path):/)
})

// Demande du 21/12/2026 (conv-3043) : « la barre de recherche doit prendre la couleur du fond des widgets (le parametre
// de theme) ». Sur un tableau ou en verre, la barre ne se peint pas elle-meme : son calque ::before porte le fond.
describe('la recherche a le fond des widgets', () => {
  it.each([
    ['jour', '.na-w', '.na-tete .rig-recherche--fixe'],
    ['nuit', '.rig-na--nuit .na-w', '.rig-na--nuit .na-tete .rig-recherche--fixe'],
    ['tableau de jour', '.na-w', '.rig-na--tableau .na-tete .rig-recherche--fixe::before'],
    ['tableau de nuit', '.rig-na--tableau.rig-na--nuit .na-w', '.rig-na--tableau.rig-na--nuit .na-tete .rig-recherche--fixe::before'],
    ['verre', ':root .rig-na.rig-na--verre :is(.na-w, .na-dock, .na-vide, .na-menu__liste)', ':root .rig-na.rig-na--verre .na-tete .rig-recherche--fixe::before'],
    ['verre de nuit', ':root .rig-na.rig-na--verre.rig-na--nuit :is(.na-w, .na-dock, .na-vide, .na-menu__liste)', ':root .rig-na.rig-na--verre.rig-na--nuit .na-tete .rig-recherche--fixe::before'],
  ])('%s', (_, widget, recherche) => {
    expect(fond(widget)).toBeTruthy()
    expect(fond(recherche)).toBe(fond(widget))
  })
})
