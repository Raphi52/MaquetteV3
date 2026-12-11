// Le pied d'une fiche (Enregistrer, Vérifier, gestes nommes) ne se montre que si la fiche a quelque chose a enregistrer (conv-2480,
// 11/12/2026) : une fiche verrouillee, ou dont aucun champ ne s'enregistre pour cet objet, offrait quand meme Enregistrer, Vérifier,
// Annuler et « Seuls les champs modifiés sont enregistrés. ». Annuler disparait partout : « ← Résultats » du passeport fait le meme geste.

import { afterEach, describe, expect, it } from 'vitest'
import { cleanup, fireEvent, render, waitFor } from '@testing-library/react'
import { EcranGenere } from '../EcranGenere'
import type { DescripteurEcranVue, LigneEcranVue } from '../../plan/types'
import { installerFauxPont, retirerFauxPont } from '../../test/faux-pont'

afterEach(() => { cleanup(); retirerFauxPont() })

const descripteur = (gestes: string[] = []): DescripteurEcranVue => ({
  code: 'ECRAN_TEST', titre: 'Dossiers test', forme: 'Fiche', sujet: 'dossiers', recherche: 'Rechercher…', criteres: [],
  valider: 'Enregistrer', rang: 1,
  etats: [{ code: 'Validee', libelle: 'Actif', icone: 'validee' }],
  groupes: ['Dossiers'], marches: [], parametres: [], gestes, lignes: [], colonnes: [],
  sections: [{ titre: 'Dossier', consigne: '', obligatoire: false,
    champs: [{ libelle: 'Désignation', type: 'Texte', options: [] }, { libelle: 'Commentaire', type: 'Texte', options: [] }] }],
})

const ligne: LigneEcranVue = { nom: 'Alpha SARL', precisions: '', groupe: 'Dossiers', etat: 'Validee', faites: [], id: '1400001' }
const champ = (libelle: string, valeur: string, modifiable: boolean) => ({ libelle, valeur, modifiable, colonnes: [], lignes: [] })

async function ouvrir(d: DescripteurEcranVue, commentaireModifiable: boolean, lectureSeule = false) {
  installerFauxPont({
    'EcranGenere.Lignes': () => ({ mode: 'base', message: null, greffe: '3801', lignes: [ligne], exemples: [] }),
    'EcranGenere.Fiche': () => ({
      mode: 'base', message: null,
      fiche: { procedure: 'ECRAN_TEST', id: '1400001', nom: 'Alpha SARL', lectureSeule, motif: lectureSeule ? 'verrouillé par DUPONT' : null,
        sections: [{ titre: 'Dossier', champs: [champ('Désignation', 'Alpha SARL', false), champ('Commentaire', '', commentaireModifiable)] }] },
    }),
  })
  const { container } = render(<EcranGenere descripteur={d} />)
  await waitFor(() => expect(container.querySelector('.rig-lm-identite__nom')?.textContent).toBe('Alpha SARL'))
  fireEvent.click([...container.querySelectorAll('tr')].find((tr) => tr.querySelector('.rig-lm-identite__nom')?.textContent === 'Alpha SARL')!)
  await waitFor(() => expect(container.textContent).toContain('Fiche lue dans la base du greffe 3801.'))
  const boutons = () => [...container.querySelectorAll('.rig-lm-pied button')].map((b) => b.textContent)
  return { container, boutons }
}

describe('Pied d’une fiche lue', () => {
  it('aucun champ modifiable ni geste : aucun pied, ni sa phrase « Seuls les champs modifiés… »', async () => {
    const { container } = await ouvrir(descripteur(), false)
    expect(container.querySelector('.rig-lm-pied')).toBeNull()
    expect(container.textContent).not.toContain('Seuls les champs modifiés')
    expect([...container.querySelectorAll('button')].some((b) => b.textContent === 'Enregistrer')).toBe(false)
  })

  it('un champ modifiable : Enregistrer et Vérifier, sans Annuler ni phrase d’aide', async () => {
    const { container, boutons } = await ouvrir(descripteur(), true)
    expect(boutons()).toEqual(['Enregistrer', 'Vérifier'])
    expect(container.querySelector('.rig-lm-pied__aide')).toBeNull()
  })

  it('aucun champ modifiable mais un geste nomme : le pied ne porte que le geste', async () => {
    const { boutons } = await ouvrir(descripteur(['Clôturer']), false)
    expect(boutons()).toEqual(['Clôturer'])
  })

  it('un champ modifiable et un geste nomme : Enregistrer, Vérifier, puis le geste', async () => {
    const { boutons } = await ouvrir(descripteur(['Clôturer']), true)
    expect(boutons()).toEqual(['Enregistrer', 'Vérifier', 'Clôturer'])
  })

  it('fiche en lecture seule (verrou RIG v2) : aucun pied, meme avec un champ modifiable et un geste', async () => {
    const { container } = await ouvrir(descripteur(['Clôturer']), true, true)
    expect(container.querySelector('.rig-eg-note')?.textContent).toBe('Fiche en lecture seule : verrouillé par DUPONT.')
    expect(container.querySelector('.rig-lm-pied')).toBeNull()
  })
})
