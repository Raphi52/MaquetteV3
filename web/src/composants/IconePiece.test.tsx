import { afterEach, describe, expect, it } from 'vitest'
import { cleanup, render } from '@testing-library/react'
import { ICONE_NATURE, iconeDeNature, iconeDeRubrique, IconePiece } from './IconePiece'

afterEach(cleanup)

// tests/GedCheck verifie que CHAQUE code de nature du C# (AccesGed.Natures, AccesGed.NaturesDuLibelle) a son icone ici.

describe('iconeDeNature', () => {
  it('deux natures n\'ont jamais la meme icone ; une nature inconnue prend la feuille', () => {
    expect(new Set(Object.values(ICONE_NATURE)).size).toBe(Object.keys(ICONE_NATURE).length)
    expect(iconeDeNature('kbis')).toBe('immeuble')
    expect(iconeDeNature('')).toBe('feuille')
  })
})

describe('iconeDeRubrique', () => {
  it('reconnait les rubriques du dossier RCS et du judiciaire, accents compris', () => {
    expect(['Pieces jointes', "Depots d'actes", 'Dépôts des comptes annuels', 'Formalités', 'Inscriptions privileges', 'Decisions judiciaires', 'Mesures d instruction'].map(iconeDeRubrique))
      .toEqual(['trombone', 'palais', 'histogramme', 'archive', 'cadenas', 'balance', 'feuille-loupe'])
  })

  it('la chemise ouverte devant les pieces hors rubrique, fermee devant une rubrique inconnue', () => {
    expect([iconeDeRubrique(''), iconeDeRubrique('Divers')]).toEqual(['chemise-ouverte', 'chemise'])
  })
})

it('l\'icone est habillee par le jeu choisi, et la ligne garde son seul libelle comme texte', () => {
  const { container } = render(<p><IconePiece nature="kbis" />Kbis a jour</p>)
  expect(container.querySelector('svg.rig-vue.rig-piece[aria-hidden="true"]')!.getAttribute('data-dessin')).toBe('immeuble')
  expect(container.textContent).toBe('Kbis a jour')
})
