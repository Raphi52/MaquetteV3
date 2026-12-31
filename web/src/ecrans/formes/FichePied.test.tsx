// Le pied d'une fiche (Enregistrer, Vérifier, gestes nommes) ne se montre que si la fiche a quelque chose a enregistrer (conv-2480,
// 11/12/2026) : une fiche verrouillee, ou dont aucun champ ne s'enregistre pour cet objet, offrait quand meme Enregistrer, Vérifier,
// Annuler et « Seuls les champs modifiés sont enregistrés. ». Annuler disparait partout : « ← Résultats » du passeport fait le meme geste.
// Enregistrer et Vérifier sont grands et a droite (demande d'un agent de greffe, 16/12/2026, conv-2632) ; un geste nomme reste a gauche.

import { readFileSync } from 'node:fs'
import { join } from 'node:path'
import { afterEach, describe, expect, it } from 'vitest'
import { cleanup, fireEvent, render, waitFor } from '@testing-library/react'
import { EcranGenere } from '../EcranGenere'
import type { DescripteurEcranVue, LigneEcranVue } from '../../plan/types'
import { installerFauxPont, retirerFauxPont } from '../../test/faux-pont'

afterEach(() => { cleanup(); retirerFauxPont() })

// Ce que jsdom ne dessine pas (une hauteur, un alignement) se lit sur la feuille, comme dans ListeModerne.test.tsx.
const feuille = (nom: string) => readFileSync(join(import.meta.dirname, '../../../../wwwroot', nom), 'utf8').replace(/\/\*[\s\S]*?\*\//g, '')
const regle = (texte: string, selecteur: string) => texte.split('}').find((r) => r.split('{')[0]!.trim() === selecteur)?.split('{')[1] ?? ''
const hauteur = (declarations: string) => Number(/(?:^|[;\s])(?:min-)?height:\s*(?:max\(\d+px, )?(\d+)px/.exec(declarations)?.[1])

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
  fireEvent.doubleClick([...container.querySelectorAll('tr')].find((tr) => tr.querySelector('.rig-lm-identite__nom')?.textContent === 'Alpha SARL')!)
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

  it('Enregistrer et Vérifier sont grands et à droite ; le geste nommé reste hors de leur groupe', async () => {
    const { container } = await ouvrir(descripteur(['Clôturer']), true)
    const groupe = container.querySelector('.rig-lm-pied > .rig-eg-principaux')
    expect([...groupe?.querySelectorAll('button') ?? []].map((b) => b.textContent)).toEqual(['Enregistrer', 'Vérifier'])
    const ecrans = feuille('rig-ecrans-generes.css')
    expect(regle(ecrans, '.rig-eg-principaux')).toMatch(/margin-left:\s*auto/)
    // Les boutons d'un pied ont tous la taille du formulaire depuis « La coulée nette » (.rig-gestes-hauts).
    const clore = [...container.querySelectorAll('.rig-lm-pied > button')]
    expect(clore.map((b) => b.textContent)).toEqual(['Clôturer'])
    for (const b of [groupe!, ...clore]) expect(b.closest('.rig-gestes-hauts')).not.toBeNull()
    expect(hauteur(feuille('rig-blocs.css').split('.rig-gestes-hauts .rig-lm-outil {')[1]!.split('}')[0]!)).toBeGreaterThanOrEqual(36)
  })

  it('fiche en lecture seule (verrou RIG v2) : aucun pied, meme avec un champ modifiable et un geste', async () => {
    const { container } = await ouvrir(descripteur(['Clôturer']), true, true)
    expect(container.querySelector('.rig-eg-note')?.textContent).toBe('Fiche en lecture seule : verrouillé par DUPONT.')
    expect(container.querySelector('.rig-lm-pied')).toBeNull()
  })
})
