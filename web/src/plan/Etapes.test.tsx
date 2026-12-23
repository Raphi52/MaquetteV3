// L'HABIT DES REFERENCES (19/12/2026, plan-206476cf, lot 3) : les etapes du dossier ouvert -- la colonne de numeros,
// l'accordeon, les fiches d'une etape multiple, le pied du controle -- sont posees dans le panneau des donnees
// (.rig-vged__milieu.rig-panneau, lot 2), le bilan dans la liste deroulee de l'entete (un panneau aussi). Les panneaux suivent
// le reglage Panneaux -- selon le theme, Clair, Sombre, Verre -- ; sauf en Verre, la portee re-declare les jetons de
// la charte DANS le panneau : une couleur ecrite en dur (le vert #34D399), l'or du theme ou le degrade « ok » ne suivraient
// pas. Les regles de rig-accueil.css sont lues et jouees sur le vrai DOM. Le comportement des etapes : Visionneuse.test.tsx.

import { afterEach, describe, expect, it, vi } from 'vitest'
import { cleanup, render } from '@testing-library/react'
import { Bilan, Etapes } from './Etapes'
import { jetonsDuPanneau, PLEINES } from '../accueil/nouveau/charte'
import { contraste, meler, PALETTES } from '../accueil/nouveau/habits'
import { horsDuPanneau, jetonsDuPanneauCss, lireDepot, lireRegles } from '../test/feuille'
import { etapes, page } from '../test/plan'
import type { EtapesVue, GestePlan, RecapVue } from './types'

afterEach(cleanup)

const regles = lireRegles(lireDepot('wwwroot/rig-accueil.css'))
const permis = jetonsDuPanneauCss()

/** Les etapes ou le dossier ouvert les pose : dans le panneau des donnees. */
function dansLeDossier(e: EtapesVue) {
  const { container } = render(
    <div className="rig-vged"><div className="rig-vged__milieu rig-panneau">
      <Etapes etapes={e} pagination={0} defilement={null} defilementJoue={{ current: 0 }} plan={vi.fn<GestePlan>()}
              interruption={{ numero: null, message: null, interrompre: () => {} }} />
    </div></div>)
  return container.querySelector('.rig-vged__milieu')!
}

/** Le bilan ou l'entete le pose : au pied de la liste deroulee sous la pastille des points a corriger. */
function dansLEntete(recap: RecapVue) {
  const { container } = render(
    <div className="rig-vged"><div className="rig-vged__entete rig-panneau"><div className="rig-vged__defauts-liste"><div className="rig-vged__defauts-bilan">
      <Bilan recap={recap} total={4} plan={vi.fn<GestePlan>()} />
    </div></div></div></div>)
  return container.querySelector('.rig-vged__defauts-liste')!
}

const base = etapes()
const recap = (r: Partial<RecapVue>): RecapVue => ({ ...base.recap, ...r })

describe('Etapes : l\'habit des references, dans les jetons du panneau', () => {
  const etats: [string, EtapesVue][] = [
    // Toutes les pastilles : complete, refusee, partielle, en cours ; l'etape multiple depliee montre ses fiches.
    ['l\'accordeon, les numeros, les fiches et le pied bloque', etapes({
      pas: base.pas.map((p, i) => (i === 2 ? { ...p, etat: 'encours' } : p)),
      pages: base.pages.map((p) => (p.code === 'SIEGE' ? page('SIEGE', p.titre, { ouverte: true, fiches: { unite: 'Etablissement', nombre: 2, actif: 1 } }) : p)),
    })],
    ['le pied pret a valider', etapes({ recap: recap({ nombre: 0, refusees: 0 }) })],
    ['le pied d\'un dossier valide', etapes({ recap: recap({ valide: true, nombre: 0, refusees: 0 }) })],
  ]

  it.each(etats)('%s : chaque couleur est un jeton du panneau, aucune n\'est ecrite en dur', (_nom, e) => {
    const panneau = dansLeDossier(e)
    expect(panneau.querySelectorAll('.rig-accordeon__numero, .rig-accordeon__etape, .rig-guide__controle').length).toBeGreaterThan(5)
    expect(horsDuPanneau(panneau, regles, permis)).toEqual([])
  })

  it('les fiches d\'une etape multiple et le bilan sont rendus dans les etats lus (le test ne passe pas a vide)', () => {
    const panneau = dansLeDossier(etats[0]![1])
    expect([...panneau.querySelectorAll('.rig-fiches > *')].map((b) => b.className.trim()))
      .toEqual(['rig-fiches__onglet', 'rig-fiches__onglet rig-fiches__onglet--actif', 'rig-fiches__ajout', 'rig-fiches__retrait'])
    expect(panneau.querySelector('.rig-accordeon__etape--encours .rig-accordeon__pastille')).not.toBeNull()
    expect(panneau.querySelector('.rig-accordeon__numero--complet')).not.toBeNull()
  })

  it.each([
    ['bloque', recap({})],
    ['pret', recap({ nombre: 0, refusees: 0 })],
    ['valide', recap({ valide: true, nombre: 0, refusees: 0 })],
  ] as [string, RecapVue][])('le bilan %s, dans la liste de l\'entete : chaque couleur est un jeton du panneau', (_nom, r) => {
    const liste = dansLEntete(r)
    expect(liste.querySelector('.rig-recap__pastille')).not.toBeNull()
    expect(horsDuPanneau(liste, regles, permis)).toEqual([])
  })

  it('jumeau : le vert ecrit en dur et l\'or du theme d\'avant seraient vus ; leurs jetons passent', () => {
    const panneau = dansLeDossier(etats[0]![1])
    const essai = (selecteur: string, declarations: string) => horsDuPanneau(panneau, [{ selecteur, declarations }], permis)
    expect(essai('.rig-accordeon__numero--complet', 'border: 1.5px solid #34D399; color: #34D399')).toHaveLength(2)
    expect(essai('.rig-accordeon__numero--courant', 'background: var(--rig-or); color: var(--rig-or-texte)')).toHaveLength(2)
    expect(essai('.rig-accordeon__numero--courant', 'background: var(--rig-accent); color: var(--rig-surface)')).toEqual([])
  })
})

// Les textes poses SUR une couleur du panneau (la bulle de la vue montree, l'etape visible, le badge d'une modification en
// attente, la pastille « OK »), et le vert d'une etape complete ecrit sur la surface : 4,5:1 dans chaque theme, en Verre
// (les jetons du theme, rig-charte.css) et en panneaux pleins (ceux que la portee re-declare, jetonsDuPanneau).
describe('Etapes, fiche et tache : les textes poses sur l\'accent, l\'alerte et le vert se lisent (4,5:1)', () => {
  const charte = lireDepot('wwwroot/rig-charte.css')
  const jeton = (theme: string, nom: string) =>
    [...charte.matchAll(new RegExp(`\\[data-rig-theme="${theme}"\\] \\{([^}]*)\\}`, 'g'))]
      .map((m) => new RegExp(`--rig-${nom}:\\s*(#[0-9A-Fa-f]{6})\\s*;`).exec(m[1]!)?.[1]).find(Boolean)!
  const panneaux = Object.keys(PALETTES).flatMap((theme): [string, Record<string, string>][] => [
    [`${theme} verre`, Object.fromEntries(['surface', 'texte', 'accent', 'alerte', 'palier-vide'].map((n) => [n, jeton(theme, n)]))],
    ...PLEINES.map((m): [string, Record<string, string>] => [`${theme} ${m}`, jetonsDuPanneau(PALETTES[theme]!, m)]),
  ])

  it('chaque theme x 4 matieres', () => {
    expect(panneaux).toHaveLength(Object.keys(PALETTES).length * 4)
    const illisibles = panneaux.flatMap(([ou, j]) => {
      // Le vert d'etat : 60 % du vert des paliers, 40 % du texte du panneau (color-mix de rig-accueil.css).
      const vert = meler(j['palier-vide']!, j.texte!, .4)
      return ([['surface sur l\'accent', j.accent!], ['surface sur l\'alerte', j.alerte!], ['vert d\'etat sur la surface', vert]] as [string, string][])
        .map(([quoi, couleur]) => [ou, quoi, contraste(j.surface!, couleur)] as const)
        .filter(([, , rapport]) => rapport < 4.5).map(([o, quoi, rapport]) => `${o} : ${quoi} ${rapport.toFixed(2)}`)
    })
    expect(illisibles).toEqual([])
    // Jumeau : le vert seul, sans le texte mele, ne tenait pas (porcelaine en verre : 3,96:1).
    const porcelaine = panneaux.find(([ou]) => ou === 'porcelaine verre')![1]
    expect(contraste(porcelaine.surface!, porcelaine['palier-vide']!)).toBeLessThan(4.5)
  })
})
