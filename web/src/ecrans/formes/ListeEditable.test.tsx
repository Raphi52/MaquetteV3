// La liste editable d'une fiche (TypeChamp.ListeEditable, les contacts d'un client) : sa valeur est un tableau JSON, une ligne par objet.
// Lot 21 du plan-0b5d53ce (07/12/2026) : ajout, saisie, retrait ; le sélecteur de champs (ChampSaisie) la rend.

import { afterEach, describe, expect, it } from 'vitest'
import { cleanup, fireEvent, render } from '@testing-library/react'
import { ChampSaisie } from './commun'
import { ListeEditable, ecrireLignes, lireLignes } from './ListeEditable'
import type { ChampEcranVue } from '../../plan/types'

afterEach(() => cleanup())

const champ: ChampEcranVue = { libelle: 'Personnes de contact', type: 'ListeEditable', options: [], colonnes: ['Nom', 'Prénom'] }

describe('liste editable : la valeur JSON', () => {
  it('lit une valeur vide, illisible ou une liste, et ecrit le tableau dans l ordre', () => {
    expect(lireLignes('')).toEqual([])
    expect(lireLignes('pas du json')).toEqual([])
    expect(lireLignes('{"id":"3"}')).toEqual([])
    expect(lireLignes('[{"id":"3","Nom":"Dupont"}]')).toEqual([{ id: '3', Nom: 'Dupont' }])
    expect(ecrireLignes([{ Nom: 'Dupont' }, {}])).toBe('[{"Nom":"Dupont"},{}]')
  })
})

describe('liste editable : ajouter, saisir, retirer', () => {
  it('ajoute une ligne, saisit une cellule et retire la ligne', () => {
    const valeurs: string[] = []
    const { getByRole, getByLabelText } = render(
      <ListeEditable champ={champ} valeur={'[{"id":"3","Nom":"Dupont"}]'} changer={(v) => valeurs.push(v)} lecture={false} />,
    )
    fireEvent.click(getByRole('button', { name: 'Ajouter une ligne' }))
    expect(valeurs.at(-1)).toBe('[{"id":"3","Nom":"Dupont"},{}]')
    fireEvent.change(getByLabelText('Prénom 1'), { target: { value: 'Jean' } })
    expect(valeurs.at(-1)).toBe('[{"id":"3","Nom":"Dupont","Prénom":"Jean"}]')
    fireEvent.click(getByRole('button', { name: 'Retirer' }))
    expect(valeurs.at(-1)).toBe('[]')
  })

  it('ses boutons portent le style des autres boutons', () => {
    const { getByRole } = render(<ListeEditable champ={champ} valeur={'[{"Nom":"Dupont"}]'} changer={() => {}} lecture={false} />)
    expect(getByRole('button', { name: 'Ajouter une ligne' }).className).toContain('rig-bouton')
    expect(getByRole('button', { name: 'Retirer' }).className).toContain('rig-bouton')
  })

  it('en lecture seule, rien ne se change', () => {
    const { getByRole } = render(<ListeEditable champ={champ} valeur={'[{"id":"3","Nom":"Dupont"}]'} changer={() => {}} lecture />)
    expect((getByRole('button', { name: 'Ajouter une ligne' }) as HTMLButtonElement).disabled).toBe(true)
    expect((getByRole('button', { name: 'Retirer' }) as HTMLButtonElement).disabled).toBe(true)
  })
})

describe('liste editable : rendue par le selecteur de champs', () => {
  it('ChampSaisie affiche le tableau pour un champ ListeEditable', () => {
    const { getByRole } = render(<ChampSaisie champ={champ} valeur="[]" changer={() => {}} />)
    expect(getByRole('table', { name: 'Personnes de contact' })).toBeTruthy()
    expect(getByRole('button', { name: 'Ajouter une ligne' })).toBeTruthy()
  })
})
