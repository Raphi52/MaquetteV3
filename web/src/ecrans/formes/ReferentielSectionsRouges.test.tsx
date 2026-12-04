// Les CHAMPS EN ROUGE sous une ligne de Referentiel (lot 15 du plan-0b5d53ce, 04/12/2026 ; decision du chef : la forme qu'un lot utilise
// recoit le mecanisme du lot 1). Ecran vise : « Articles tarifaires » (PROC_ARTICLE) -- EcrivainArticles refuse un champ de section par sa
// cle « Section › Libelle » (« Historisation › Ajouter les versions », une periode inconnue). Enregistrer une ligne modifiee refusee met CE
// champ en rouge (aria-invalid) avec son message, sous la ligne ; jumeau : un refus sur une autre cle ne le rougit pas ; le corriger retire
// le rouge. Meme chose sous une ligne neuve (sectionsAjout).

import { afterEach, describe, expect, it } from 'vitest'
import { cleanup, fireEvent, render, waitFor } from '@testing-library/react'
import { EcranGenere, type VueLignesEcran } from '../EcranGenere'
import type { DescripteurEcranVue, LigneEcranVue } from '../../plan/types'
import { installerFauxPont, retirerFauxPont } from '../../test/faux-pont'

afterEach(() => { cleanup(); retirerFauxPont() })

const Principaux = 'Articles principaux', Historisation = 'Historisation', Ajouter = 'Ajouter les versions', Divers = 'Catégorie et paramètres divers'
const descripteur: DescripteurEcranVue = {
  code: 'PROC_TEST_ART', titre: 'Articles test', forme: 'Referentiel', sujet: 'articles', recherche: 'Rechercher…', criteres: [],
  valider: 'Sauvegarder', rang: 6,
  etats: [{ code: 'Validee', libelle: 'En vigueur', icone: 'validee' }],
  groupes: [Principaux], marches: [], parametres: [], gestes: [], lignes: [],
  colonnes: [{ libelle: 'Libellé', type: 'Texte', options: [] }, { libelle: 'Code de l’article', type: 'Texte', options: [] }],
  sections: [
    { titre: Historisation, consigne: 'Les versions.', obligatoire: false, champs: [{ libelle: Ajouter, type: 'Texte', options: [] }] },
    { titre: Divers, consigne: 'La catégorie.', obligatoire: false, champs: [{ libelle: 'Catégorie', type: 'Texte', options: [] }] },
  ],
  sectionsParGroupe: { [Principaux]: [Historisation, Divers] },
  sectionsAjout: { [Principaux]: [Divers] },
}
const ligne: LigneEcranVue = { nom: 'Acte de greffe', precisions: 'Article 26-1', groupe: Principaux, etat: 'Validee', faites: [], id: '42',
  valeurs: ['Acte de greffe', '26-1'] }
const base = (): VueLignesEcran => ({ mode: 'base', message: null, greffe: '3801', lignes: [ligne], exemples: [] })
const fiche = () => ({
  mode: 'base', message: null, fiche: {
    procedure: 'PROC_TEST_ART', id: '42', nom: 'Acte de greffe', lectureSeule: false, motif: null,
    sections: [
      { titre: Historisation, champs: [{ libelle: Ajouter, valeur: '', modifiable: true, colonnes: [], lignes: [] }] },
      { titre: Divers, champs: [{ libelle: 'Catégorie', valeur: 'RCS', modifiable: true, colonnes: [], lignes: [] }] },
    ],
  },
})
const motif = '« Tarif 2099 » n’est pas une période tarifaire du greffe : Tarif origine, Tarif 2024, Tarif 2026.'
const refus = (champ: string) => ({ fait: false, message: motif, sansEcrivain: false, ids: [], erreurs: [{ champ, message: motif }] })

const bouton = (c: HTMLElement, texte: string) => [...c.querySelectorAll('button')].find((b) => b.textContent?.startsWith(texte))
const champ = (c: HTMLElement, libelle: string) => c.querySelector(`tr.rig-eg-ligne--edition input[aria-label="${libelle}"]`) as HTMLInputElement | null

async function modifierRefuse(reponse: unknown) {
  installerFauxPont({ 'EcranGenere.Lignes': base, 'EcranGenere.Fiche': fiche, 'EcranGenere.Geste': () => reponse })
  const { container } = render(<EcranGenere descripteur={descripteur} />)
  await waitFor(() => expect(container.querySelector('button[aria-label="Actions — Acte de greffe"]')).not.toBeNull())
  fireEvent.click(container.querySelector('button[aria-label="Actions — Acte de greffe"]')!)
  fireEvent.click([...document.body.querySelectorAll('[role="menu"] button')][0]!)
  await waitFor(() => expect(champ(container, Ajouter)).not.toBeNull())
  fireEvent.change(champ(container, Ajouter)!, { target: { value: 'Tarif 2099' } })
  fireEvent.click(bouton(container, 'Enregistrer')!)
  return container
}

describe('Referentiel : un champ de section que l’ecrivain refuse passe en rouge sous la ligne', () => {
  it('« Historisation › Ajouter les versions » refuse : ce champ en rouge avec son message ; le corriger retire le rouge', async () => {
    const c = await modifierRefuse(refus(`${Historisation} › ${Ajouter}`))
    await waitFor(() => expect(champ(c, Ajouter)!.getAttribute('aria-invalid')).toBe('true'))
    expect(c.querySelector('tr.rig-eg-edition-lu')!.textContent).toContain(motif)
    expect(champ(c, 'Catégorie')!.getAttribute('aria-invalid')).toBeNull()
    fireEvent.change(champ(c, Ajouter)!, { target: { value: 'Tarif 2026' } })
    expect(champ(c, Ajouter)!.getAttribute('aria-invalid')).toBeNull()
  })

  it('jumeau : un refus sur une autre cle ne rougit pas ce champ', async () => {
    const c = await modifierRefuse(refus(`${Divers} › Catégorie`))
    await waitFor(() => expect(champ(c, 'Catégorie')!.getAttribute('aria-invalid')).toBe('true'))
    expect(champ(c, Ajouter)!.getAttribute('aria-invalid')).toBeNull()
  })

  it('sous une ligne neuve aussi : le champ de sa section refusé passe en rouge', async () => {
    installerFauxPont({ 'EcranGenere.Lignes': base, 'EcranGenere.Geste': () => refus(`${Divers} › Catégorie`) })
    const { container } = render(<EcranGenere descripteur={descripteur} />)
    await waitFor(() => expect(container.querySelector('tbody tr')).not.toBeNull())
    fireEvent.click(bouton(container, 'Ajouter')!)
    await waitFor(() => expect(champ(container, 'Catégorie')).not.toBeNull())
    fireEvent.change(champ(container, 'Catégorie')!, { target: { value: 'Inconnue' } })
    fireEvent.click(bouton(container, 'Enregistrer')!)
    await waitFor(() => expect(champ(container, 'Catégorie')!.getAttribute('aria-invalid')).toBe('true'))
  })
})
