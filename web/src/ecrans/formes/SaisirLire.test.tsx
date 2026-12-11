// « À SAISIR / À LIRE » (/draft du 11/12/2026, conv-2477 : Raphael a choisi la proposition 3 du tour 3, pour toutes les vues de saisie et
// de lecture). Sections (commun.tsx) coupe chaque section en deux : « À saisir », les champs a remplir dans la tuile sombre avec l'anneau
// de ses requis, puis « À lire », chaque valeur lue dans une tuile. Maquette : D:\AutoWinOS\.autowin-tmp\conv-2477\generer3.mjs (v3).
// Ce qui est prouve : avec une fiche lue, un champ modifiable va dans « À saisir », un champ que l'ecrivain n'enregistre pas et une
// sous-liste dans « À lire » ; l'anneau compte les requis remplis ; une section sans saisie le dit ; « Replier » et Alt+L cachent les
// tuiles, sauf une qui porte un rouge ; une vue en lecture n'a que « À lire » ; une saisie sans fiche (creation) n'a que « À saisir ».

import { afterEach, describe, expect, it } from 'vitest'
import { cleanup, fireEvent, render } from '@testing-library/react'
import { useState } from 'react'
import type { MarcheEcranVue } from '../../plan/types'
import { RepliLireEcran, Sections, type Erreurs, type FicheVue, type Saisies } from './commun'

afterEach(cleanup)

const champ = (libelle: string, type = 'Texte', obligatoire = false) => ({ libelle, type, options: [], ...(obligatoire ? { obligatoire } : {}) })
const sections = [
  { titre: 'Instance', consigne: 'La saisine du tribunal ne dépasse pas l’enrôlement.', obligatoire: false,
    champs: [champ('Numéro de rôle'), champ('Date de l’acte', 'Date', true), champ('Saisine tribunal', 'Date', true), champ('Nature affaire')] },
  { titre: 'Parties', consigne: 'Demandeurs et défendeurs.', obligatoire: false, champs: [champ('Demandeurs', 'Tableau')] },
] as unknown as MarcheEcranVue[]
const lu = (libelle: string, valeur: string, modifiable = true) => ({ libelle, valeur, modifiable, colonnes: [], lignes: [] })
const fiche = {
  procedure: 'PROC_MJUD', id: '1716', nom: 'DURAND c/ MARTIN', lectureSeule: false, motif: null, sections: [
    { titre: 'Instance', champs: [lu('Numéro de rôle', '2026OP01716', false), lu('Date de l’acte', '2026-10-06'), lu('Saisine tribunal', '2026-10-06'),
      lu('Nature affaire', 'OP : Changement de juge-commissaire', false)] },
    { titre: 'Parties', champs: [{ libelle: 'Demandeurs', valeur: '', modifiable: false, colonnes: ['Désignation'], lignes: [['ME DURAND']] }] },
  ],
} as unknown as FicheVue

/** Sections avec ses saisies tenues, comme une forme les tient. */
function Vue({ lecture = false, avecFiche = true, erreurs = {} }: { lecture?: boolean; avecFiche?: boolean; erreurs?: Erreurs }) {
  const [saisies, poserSaisies] = useState<Saisies>({})
  return <Sections sections={sections} saisies={saisies} lecture={lecture} fiche={avecFiche ? fiche : null} erreurs={erreurs}
                   changer={(cle, v) => poserSaisies((avant) => ({ ...avant, [cle]: v }))} />
}

const zone = (c: HTMLElement, nom: string) => c.querySelector<HTMLElement>(`[role="group"][aria-label="${nom}"]`)
const libelles = (z: HTMLElement | null) => [...z?.querySelectorAll('.rig-saisie-champ__libelle') ?? []].map((l) => l.firstChild?.textContent)

describe('Sections : « À saisir » puis « À lire »', () => {
  it('fiche lue : les champs modifiables dans la tuile « À saisir », les valeurs lues en tuiles « À lire »', () => {
    const { container: c } = render(<Vue />)
    const saisir = zone(c, 'Instance : à saisir')!
    expect(libelles(saisir)).toEqual(['Date de l’acte', 'Saisine tribunal'])
    expect(saisir.querySelectorAll('input[type="date"]')).toHaveLength(2)
    expect(saisir.querySelector('.rig-eg-zone__detail')!.textContent).toBe('2 champs')
    const lire = zone(c, 'Instance : à lire')!
    expect(libelles(lire)).toEqual(['Numéro de rôle', 'Nature affaire'])
    expect(lire.querySelectorAll('input, select, textarea')).toHaveLength(0)
    expect(lire.querySelector('.rig-eg-lu__valeur[aria-label="Numéro de rôle"]')!.textContent).toBe('2026OP01716')
    // L'ordre a l'ecran : d'abord ce qu'il faut remplir.
    expect(saisir.compareDocumentPosition(lire) & Node.DOCUMENT_POSITION_FOLLOWING).toBeTruthy()
  })

  it('l’anneau compte les champs requis remplis parmi ceux a saisir', () => {
    const { container: c } = render(<Vue />)
    const anneau = () => zone(c, 'Instance : à saisir')!.querySelector('.rig-eg-requis')!.textContent
    expect(anneau()).toBe('Champs requis 2 / 2')
    fireEvent.change(c.querySelector('input[aria-label="Date de l’acte"]')!, { target: { value: '' } })
    expect(anneau()).toBe('Champs requis 1 / 2')
  })

  it('une section sans champ a saisir le dit, et ses sous-listes se lisent en tuiles', () => {
    const { container: c } = render(<Vue />)
    const parties = c.querySelector<HTMLElement>('section[aria-label="Parties"]')!
    expect(zone(parties, 'Parties : à saisir')).toBeNull()
    expect(parties.querySelector('.rig-eg-zone__bande--rien')!.textContent).toBe('À saisirrien dans cette section')
    expect(zone(parties, 'Parties : à lire')!.querySelector('table[aria-label="Demandeurs"]')!.textContent).toContain('ME DURAND')
  })

  it('« Replier » et Alt+L cachent les tuiles « À lire » de la vue, puis les rendent', () => {
    const { container: c } = render(<Vue />)
    const tuiles = () => [...c.querySelectorAll<HTMLElement>('.rig-eg-lire')].map((t) => t.hidden)
    expect(tuiles()).toEqual([false, false])
    const replier = zone(c, 'Instance : à lire')!.querySelector<HTMLButtonElement>('.rig-eg-zone__replier')!
    fireEvent.click(replier)
    expect(tuiles()).toEqual([true, true])
    expect(replier.getAttribute('aria-expanded')).toBe('false')
    expect(replier.textContent).toContain('Déplier')
    fireEvent.keyDown(window, { key: 'l', altKey: true })
    expect(tuiles()).toEqual([false, false])
    fireEvent.keyDown(window, { key: 'L', altKey: true })
    expect(tuiles()).toEqual([true, true])
  })

  it('repliees, les tuiles d’une section qui porte un rouge restent visibles', () => {
    const { container: c } = render(<Vue erreurs={{ 'Instance › Numéro de rôle': 'Numéro de rôle inconnu.' }} />)
    fireEvent.keyDown(window, { key: 'l', altKey: true })
    expect([...c.querySelectorAll<HTMLElement>('.rig-eg-lire')].map((t) => t.hidden)).toEqual([false, true])
    expect(zone(c, 'Instance : à lire')!.textContent).toContain('Numéro de rôle inconnu.')
  })

  it('une vue en lecture n’a que « À lire » : ni tuile « À saisir », ni « rien dans cette section »', () => {
    const { container: c } = render(<Vue lecture />)
    expect(c.querySelector('.rig-eg-zone--saisir')).toBeNull()
    expect(c.querySelector('.rig-eg-zone__bande--rien')).toBeNull()
    expect(libelles(zone(c, 'Instance : à lire'))).toEqual(['Numéro de rôle', 'Date de l’acte', 'Saisine tribunal', 'Nature affaire'])
    expect(c.querySelectorAll('input, select, textarea')).toHaveLength(0)
  })

  it('une saisie sans fiche (creation) n’a que « À saisir », la sous-liste se lit avec l’objet', () => {
    const { container: c } = render(<Vue avecFiche={false} />)
    expect(libelles(zone(c, 'Instance : à saisir'))).toEqual(['Numéro de rôle', 'Date de l’acte', 'Saisine tribunal', 'Nature affaire'])
    expect(zone(c, 'Instance : à lire')).toBeNull()
    expect(zone(c, 'Instance : à saisir')!.querySelector('.rig-eg-requis')!.textContent).toBe('Champs requis 0 / 2')
    expect(zone(c, 'Parties : à lire')!.textContent).toContain('Liste lue avec l’objet dans la base du greffe.')
  })
})

// Relecture du 11/12/2026 (objection mineure) : un mode « par lot » monte deux blocs de sections (SaisieParLot.tsx). Chacun gardait seul
// son repli : apres « Replier » dans l'un, Alt+L repliait l'un et depliait l'autre.
describe('Sections : le repli de « À lire » vaut pour toute la vue', () => {
  it('« Replier » dans un bloc replie aussi l’autre ; Alt+L les deplie puis les replie ensemble', () => {
    // Les deux blocs dans UN ecran, comme EcranGenere monte un mode « par lot » (son repli : RepliLireEcran).
    const { container: c } = render(<RepliLireEcran><Vue /><Vue lecture /></RepliLireEcran>)
    const etats = () => [...c.querySelectorAll<HTMLElement>('.rig-eg-lire')].map((t) => t.hidden)
    expect(etats()).toEqual([false, false, false, false])
    fireEvent.click(c.querySelector<HTMLButtonElement>('.rig-eg-zone__replier')!)
    expect(etats()).toEqual([true, true, true, true])
    fireEvent.keyDown(window, { key: 'l', altKey: true })
    expect(etats()).toEqual([false, false, false, false])
    fireEvent.keyDown(window, { key: 'l', altKey: true })
    expect(etats()).toEqual([true, true, true, true])
  })
})

// Relecture du 11/12/2026 (run judge-1-corrige-defaut-majeur-fiche-mxj8gqig) : repli demande, une zone « À lire » qui porte un rouge garde
// ses tuiles visibles -- mais son bouton disait « Déplier » quand le lecteur d'ecran l'annoncait deplie (aria-expanded vrai).
describe('Sections : le bouton de « À lire » dit ce que montrent ses tuiles', () => {
  it('repli demande, la zone qui porte un rouge reste depliee : son bouton dit « Replier », depliee, et ne peut rien replier', () => {
    const { container: c } = render(<Vue erreurs={{ 'Instance › Numéro de rôle': 'Numéro de rôle inconnu.' }} />)
    fireEvent.keyDown(window, { key: 'l', altKey: true })
    const [instance, parties] = [...c.querySelectorAll<HTMLButtonElement>('.rig-eg-zone__replier')]
    expect(instance!.textContent).toContain('Replier')
    expect(instance!.getAttribute('aria-expanded')).toBe('true')
    expect(instance!.disabled).toBe(true)
    expect(parties!.textContent).toContain('Déplier')
    expect(parties!.getAttribute('aria-expanded')).toBe('false')
    expect(parties!.disabled).toBe(false)
  })
})
