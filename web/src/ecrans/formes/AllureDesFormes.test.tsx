// L'ALLURE « LA COULÉE NETTE » SUR LES LISTES ET LES FORMES (plan-3f307c79, lot 3, 30/12/2026) : aucun texte sous 13 px, et ce qui se remplit
// ou se lit par groupes est un bloc teinté, avec son dessin et la teinte de sa famille.
import { cleanup, render, screen } from '@testing-library/react'
import { afterEach, describe, expect, it } from 'vitest'
import type { MarcheEcranVue } from '../../plan/types'
import { lireDepot } from '../../test/feuille'
import { petitsTextesDe } from '../../test/textes'
import { BlocDeChamps, SectionsEnBlocs } from './commun'

afterEach(cleanup)

const section = (titre: string, champs: number): MarcheEcranVue => ({
  titre, consigne: `Consigne de ${titre}`, champs: Array.from({ length: champs }, (_, k) => ({ libelle: `Champ ${k + 1}`, type: 'Texte', options: [] })),
}) as unknown as MarcheEcranVue

describe('Les textes se lisent', () => {
  it('aucun sous 13 px dans la feuille des listes', () => expect(petitsTextesDe('wwwroot/rig-listes.css')).toEqual([]))
  it('ni dans les règles des formes', () => expect(petitsTextesDe('wwwroot/rig-ecrans-generes.css', [
    '.rig-lm-titre', '.rig-eg-recap', '.rig-eg-lecture', '.rig-eg-lot', '.rig-eg-choix', '.rig-eg-parlot', '.rig-eg-mode', '.rig-eg-saisie-ligne', '.rig-eg-grille',
    '.rig-eg-ligne__erreur', '.rig-saisie-champ__erreur',
  ])).toEqual([]))
  it('la hauteur d’une rangée de filtres n’est écrite qu’une fois', () => {
    expect(lireDepot('wwwroot/rig-listes.css').match(/--rig-rangee:/g)).toHaveLength(1)
    expect(lireDepot('web/src/composants/ColonnesFiltres.tsx')).toContain("getPropertyValue('--rig-rangee')")
  })
})

describe('Les groupes sont des blocs teintés', () => {
  it('chaque section a son bandeau, sa teinte de famille, et la place qu’il lui faut', () => {
    render(<SectionsEnBlocs sections={[section('Demandeur', 2), section('Entreprise', 3), section('Facturation', 12)]} saisies={{}} changer={() => undefined} />)
    const blocs = ['Demandeur', 'Entreprise', 'Facturation'].map((nom) => screen.getByRole('region', { name: nom }))
    expect(blocs.map((b) => /rig-lm-t-(\w+)/.exec(b.className)?.[1])).toEqual(['violet', 'vert', 'cyan'])
    expect(blocs.map((b) => b.classList.contains('rig-bloc--large'))).toEqual([false, false, true])
    expect(blocs.every((b) => b.querySelector('.rig-bloc__tete > .rig-vignette') !== null)).toBe(true)
  })
  it('un seul groupe tient dans un bloc en pleine largeur, à la teinte de son titre', () => {
    render(<BlocDeChamps titre="Facture à émettre"><span>dedans</span></BlocDeChamps>)
    const bloc = screen.getByRole('region', { name: 'Facture à émettre' })
    expect(bloc.className).toContain('rig-lm-t-cyan')
    expect(bloc.className).toContain('rig-bloc--large')
  })
})
