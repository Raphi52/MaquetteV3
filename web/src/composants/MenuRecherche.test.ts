// Recherche assouplie des listes a suggestions (09/12/2026) : accents et casse ignores, mots dans n'importe quel ordre,
// ce qui porte la frappe telle quelle d'abord.
import { describe, expect, it } from 'vitest'
import { filtrerSuggestions } from './ChampSuggere'
import { filtrerEntrees } from './MenuRecherche'

describe('filtrerSuggestions', () => {
  const valeurs = ['Boulangerie Dupont', 'Dupont Boulangerie', 'Trésor public', 'Garage Martin']

  it('trouve les mots dans n importe quel ordre, la frappe telle quelle d abord', () => {
    expect(filtrerSuggestions(valeurs, 'dupont boulangerie')).toEqual(['Dupont Boulangerie', 'Boulangerie Dupont'])
  })

  it('ignore accents et casse', () => {
    expect(filtrerSuggestions(valeurs, 'TRESOR')).toEqual(['Trésor public'])
  })

  it('ecarte une valeur a laquelle il manque un mot', () => {
    expect(filtrerSuggestions(valeurs, 'dupont garage')).toEqual([])
  })
})

describe('filtrerEntrees', () => {
  it('cherche chaque mot dans la valeur ou le detail', () => {
    const entrees = [{ valeur: 'AMIENS', detail: 'Greffe de la Somme' }, { valeur: 'LE PUY', detail: 'Haute-Loire' }]
    expect(filtrerEntrees(entrees, 'somme amiens').map((e) => e.valeur)).toEqual(['AMIENS'])
  })
})
