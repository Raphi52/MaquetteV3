// LA SOUS-LISTE SAISIE (lot 21 du plan-0b5d53ce, 07/12/2026 ; frmClient.frm, lvwContacts) : une fiche édite la liste ENTIÈRE, en JSON
// (Serveur/Socle/EcransGeneres/SousListeEcran.cs). Ajouter une ligne, changer une cellule, retirer une ligne rendent la liste entière ; un refus
// range la cellule en rouge (clé « section › libelle › rang › colonne ») et dit son message sous la liste.

import { afterEach, describe, expect, it, vi } from 'vitest'
import { cleanup, fireEvent, render } from '@testing-library/react'
import { SousListeSaisie, lignesDe } from './commun'
import type { ChampEcranVue } from '../../plan/types'

afterEach(() => cleanup())

const contacts: ChampEcranVue = {
  libelle: 'Liste des contacts', type: 'SousListe', options: [],
  colonnes: [
    { libelle: 'Nom', type: 'Texte', options: [] },
    { libelle: 'Service', type: 'Liste', options: ['Direction', 'Achat'] },
    { libelle: 'Courriel', type: 'Texte', options: [] },
  ],
}
const CLE = 'Contacts › Liste des contacts'
const deux = JSON.stringify([{ Id: 12, Nom: 'DUPONT', Service: 'Direction', Courriel: '' }, { Id: 13, Nom: '', Service: '', Courriel: 'a@b.fr' }])
const rendue = (changer: ReturnType<typeof vi.fn>) => JSON.parse(changer.mock.calls[0]![0] as string) as Record<string, unknown>[]

describe('lignesDe : la valeur d une sous-liste', () => {
  it('lit une liste en JSON, une valeur vide sans ligne, et refuse ce qui n est pas une liste d objets', () => {
    expect(lignesDe('')).toEqual([])
    expect(lignesDe(deux)).toEqual(JSON.parse(deux))
    expect(lignesDe('pas du json')).toBeNull()
    expect(lignesDe('{"Nom":"x"}')).toBeNull()
    expect(lignesDe('[1,2]')).toBeNull()
  })
})

describe('SousListeSaisie : la liste entière à chaque changement', () => {
  it('ajouter une ligne rend la liste suivie d une ligne neuve vide', () => {
    const changer = vi.fn()
    const { getByText } = render(<SousListeSaisie champ={contacts} valeur={deux} changer={changer} cle={CLE} erreurs={{}} />)
    fireEvent.click(getByText('Ajouter une ligne'))
    expect(rendue(changer)).toEqual([...JSON.parse(deux), {}])
  })

  it('changer une cellule garde l Id de la ligne et ne touche que cette cellule', () => {
    const changer = vi.fn()
    const { getByLabelText } = render(<SousListeSaisie champ={contacts} valeur={deux} changer={changer} cle={CLE} erreurs={{}} />)
    fireEvent.change(getByLabelText('Nom, ligne 2'), { target: { value: 'MARTIN' } })
    const liste = rendue(changer)
    expect(liste[1]).toEqual({ Id: 13, Nom: 'MARTIN', Service: '', Courriel: 'a@b.fr' })
    expect(liste[0]).toEqual(JSON.parse(deux)[0])
  })

  it('retirer une ligne rend la liste sans elle', () => {
    const changer = vi.fn()
    const { getByLabelText } = render(<SousListeSaisie champ={contacts} valeur={deux} changer={changer} cle={CLE} erreurs={{}} />)
    fireEvent.click(getByLabelText('Retirer la ligne 1'))
    expect(rendue(changer)).toEqual([JSON.parse(deux)[1]])
  })

  it('un refus range SA cellule en rouge et dit son message sous la liste ; les autres cellules restent intactes', () => {
    const message = 'Aucune donnée obligatoire n’a été saisie pour ce contact : un nom, un prénom ou un moyen de le joindre.'
    const { getByLabelText, getByText } = render(<SousListeSaisie champ={contacts} valeur={deux} changer={vi.fn()} cle={CLE}
                                                             erreurs={{ [`${CLE} › 2 › Nom`]: message }} />)
    expect(getByLabelText('Nom, ligne 2').getAttribute('aria-invalid')).toBe('true')
    expect(getByLabelText('Nom, ligne 1').getAttribute('aria-invalid')).toBeNull()
    expect(getByText(`Ligne 2 : ${message}`)).toBeTruthy()
  })
})

describe('SousListeSaisie : lecture et valeur illisible', () => {
  it('en lecture, ni bouton ni champ : les cellules se lisent, le vide en tiret', () => {
    const { queryByText, container } = render(<SousListeSaisie champ={contacts} valeur={deux} changer={vi.fn()} lecture cle={CLE} erreurs={{}} />)
    expect(queryByText('Ajouter une ligne')).toBeNull()
    expect(container.querySelectorAll('input').length).toBe(0)
    expect(container.textContent).toContain('DUPONT')
    expect(container.textContent).toContain('—')
  })

  it('une valeur illisible ne se modifie pas : la liste le dit, sans bouton', () => {
    const { getByText, queryByText } = render(<SousListeSaisie champ={contacts} valeur="pas du json" changer={vi.fn()} cle={CLE} erreurs={{}} />)
    expect(getByText(/ne se modifie pas ici/)).toBeTruthy()
    expect(queryByText('Ajouter une ligne')).toBeNull()
  })
})
