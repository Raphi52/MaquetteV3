// UNE LISTE EDITABLE SE LIT EN TABLEAU QUAND LA FICHE EST EN LECTURE (31/12/2026, plan-502d009e lot 9) : une inscription radiee, ouverte dans
// « Renouveler » ou « Radier », montrait ses creanciers en JSON : [{"id":"281431","Civilité":"PM",...}].

import { expect, it } from 'vitest'
import { render } from '@testing-library/react'
import { Sections } from './commun'
import type { MarcheEcranVue } from '../../plan/types'

const sections = [{ titre: 'Créanciers', consigne: '', obligatoire: false,
  champs: [{ libelle: 'Créanciers', type: 'ListeEditable', obligatoire: false, colonnes: ['Civilité', 'Nom', 'Ville'], listesColonnes: { 'Civilité': 'civilites' } }],
}] as unknown as MarcheEcranVue[]
const fiche = { sections: [{ titre: 'Créanciers', champs: [{ libelle: 'Créanciers', modifiable: true, colonnes: [], lignes: [],
  valeur: '[{"id":"281431","Civilité":"PM","Nom":"SOGELEASE FRANCE","Ville":""}]' }] }] } as unknown as NonNullable<Parameters<typeof Sections>[0]['fiche']>

it('montre les colonnes remplies, sans JSON ni identifiant', () => {
  const { container } = render(<Sections sections={sections} saisies={{}} changer={() => {}} lecture fiche={fiche} erreurs={{}} />)
  expect([...container.querySelectorAll('.rig-eg-tableau-lu th')].map((x) => x.textContent)).toEqual(['Civilité', 'Nom'])
  expect(container.querySelector('.rig-eg-tableau-lu tbody')!.textContent).toContain('SOGELEASE FRANCE')
  expect(container.textContent).not.toMatch(/\[\{|281431/)
})
