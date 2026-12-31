// REVENIR SUR UNE CONSULTATION RELIT SA LISTE (31/12/2026, plan-502d009e lot 9). Vu en rejouant le déroulé de démonstration : une inscription
// radiée dans un autre onglet restait « En vigueur » dans « Rechercher une inscription », et la même recherche relancée n'y changeait rien.

import { afterEach, expect, it } from 'vitest'
import { cleanup, fireEvent, render } from '@testing-library/react'
import { EcranGenere } from '../EcranGenere'
import { EcranVisible } from '../../plan/visibilite'
import type { DescripteurEcranVue, LigneEcranVue } from '../../plan/types'
import { installerFauxPont, retirerFauxPont } from '../../test/faux-pont'

afterEach(() => { cleanup(); retirerFauxPont() })

const d: DescripteurEcranVue = {
  code: 'PROC_RECHERCHE_INSCRIPTIONS', titre: 'Rechercher une inscription', forme: 'Consultation', sujet: 'inscriptions', recherche: 'Rechercher…', criteres: [],
  valider: 'Rechercher', gestes: [], rang: 1, etats: [{ code: 'AFaire', libelle: 'En vigueur', icone: 'a-traiter' }],
  groupes: ['Inscriptions'], marches: [], parametres: [], colonnes: [], lignes: [],
  sections: [{ titre: 'Inscription', consigne: '', obligatoire: false, champs: [] }],
}
const ligne = (nom: string): LigneEcranVue => ({ nom, precisions: '', groupe: 'Inscriptions', etat: 'AFaire', faites: [], id: nom })

it('au retour sur l’onglet, puis au retour à la liste depuis une fiche', async () => {
  let base = [ligne('2026C000818')]
  installerFauxPont({ 'EcranGenere.Lignes': () => ({ mode: 'base', message: null, greffe: '3801', lignes: base, exemples: [] }), 'EcranGenere.Fiche': () => null })
  const vu = (visible: boolean) => <EcranVisible.Provider value={visible}><EcranGenere descripteur={d} /></EcranVisible.Provider>
  const { container, rerender, findByText } = render(vu(true))
  await findByText('2026C000818')

  rerender(vu(false))
  base = [ligne('2026C000819'), ligne('2026C000818')]
  rerender(vu(true))
  fireEvent.doubleClick((await findByText('2026C000819')).closest('tr')!)

  // La fiche ouverte ne change pas de ligne sous les yeux : la relecture attend le retour à la liste.
  await findByText(/Résultats/)
  rerender(vu(false))
  base = [ligne('2026C000820'), ...base]
  rerender(vu(true))
  expect(container.textContent).not.toContain('2026C000820')
  fireEvent.click(await findByText(/Résultats/))
  await findByText('2026C000820')
})
