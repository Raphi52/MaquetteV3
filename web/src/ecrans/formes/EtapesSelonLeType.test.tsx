// LES ETAPES SELON LA VALEUR CHOISIE (plan-502d009e, lot 1, 30/12/2026) : le type d'une inscription montre, masque ou exige des etapes et des champs (etapesSelon.ts), en saisie
// d'un dossier comme par lot ; un ecran sans regle ne change pas. Le faux pont rend ce que rend le serveur (ReglesInscription.cs).

import { afterEach, describe, expect, it } from 'vitest'
import { cleanup, fireEvent, render, waitFor } from '@testing-library/react'
import { EcranGenere } from '../EcranGenere'
import type { ChampEcranVue, ChoixEcranVue, DescripteurEcranVue, RegleDeSaisieVue, TypeChampVue } from '../../plan/types'
import { installerFauxPont, retirerFauxPont } from '../../test/faux-pont'
import { etapesSelon } from './etapesSelon'

afterEach(() => { cleanup(); retirerFauxPont() })

const champ = (libelle: string, type: TypeChampVue = 'Texte', plus: Partial<ChampEcranVue> = {}): ChampEcranVue => ({ libelle, type, options: [], ...plus })
const endettement: DescripteurEcranVue = {
  code: 'ECRAN_TEST', titre: 'Inscriptions', forme: 'Saisie', sujet: 'inscriptions', recherche: 'Rechercher…', criteres: [], valider: 'Valider', rang: 1,
  etats: [{ code: 'AFaire', libelle: 'À traiter', icone: 'a-traiter' }, { code: 'EnCours', libelle: 'En cours', icone: 'x' }, { code: 'Validee', libelle: 'Validée', icone: 'validee' }],
  groupes: ['Guichet'], sections: [], colonnes: [], parametres: [], gestes: [], lignes: [],
  regleSelon: 'Inscription › Type',
  champsParLigne: ['Débiteur › Dossier', 'Bien › Désignation'],
  marches: [
    { titre: 'Débiteur', consigne: '', obligatoire: true, champs: [champ('Dossier')] },
    { titre: 'Inscription', consigne: '', obligatoire: true, champs: [champ('Type', 'Liste', { listeDeCodes: 'types', obligatoire: true, options: ['C · Crédit-bail'] })] },
    { titre: 'Bien', consigne: '', obligatoire: false, champs: [champ('Désignation'), champ('Lieu')] },
    { titre: 'Acte', consigne: '', obligatoire: false, champs: [champ('Code'), champ('Date', 'Date')] },
  ],
}
const etat = (e: 'Masque' | 'Facultatif' | 'Obligatoire') => ({ etat: e, saufSi: [] })
const creditBail: RegleDeSaisieVue = { libelle: 'Crédit bail', multiples: [], champs: { Bien: etat('Obligatoire'), 'Bien › Désignation': etat('Obligatoire'), 'Bien › Lieu': etat('Masque'), Acte: etat('Masque') } }
const secu: RegleDeSaisieVue = {
  libelle: 'Sécurité sociale', multiples: [],
  champs: { Bien: etat('Masque'), Acte: etat('Facultatif'), 'Acte › Code': { ...etat('Obligatoire'), liste: 'actes S' }, 'Acte › Date': { ...etat('Facultatif'), exigeSi: { champ: 'Acte › Code', valeurs: ['NOT'] } } },
}
const choix: ChoixEcranVue = {
  dossier: null, inscrits: {}, regles: { C: creditBail, S: secu },
  listes: { types: [{ code: 'C', libelle: 'Crédit bail' }, { code: 'S', libelle: 'Sécurité sociale' }], 'actes S': [{ code: 'NOT', libelle: 'Acte notarié' }] },
}
const base = { mode: 'base', message: null, greffe: '3801', lignes: [], exemples: [] }
const ouvrir = async (d = endettement) => {
  const pont = installerFauxPont({
    'EcranGenere.Lignes': () => base, 'EcranGenere.Choix': () => choix, 'EcranGenere.Verifier': () => ({ fait: false, sansEcrivain: false, ids: [], message: '', erreurs: [] }),
    'EcranGenere.Geste': () => ({ fait: true, sansEcrivain: false, ids: [], message: 'Créée.', erreurs: [] }),
    'EcranGenere.Lot': () => ({ lignes: [] }),
  })
  const { container: c } = render(<EcranGenere descripteur={d} />)
  await waitFor(() => expect(c.querySelector('.rig-eg-note')).not.toBeNull())
  await waitFor(() => expect([...c.querySelectorAll('select option')].some((o) => o.textContent === 'Sécurité sociale')).toBe(true))
  return { pont, c }
}
const etapes = (c: HTMLElement) => [...c.querySelectorAll('section[data-etape]')].map((s) => s.getAttribute('aria-label'))
const saisir = (c: HTMLElement, libelle: string, v: string) => fireEvent.change(c.querySelector(`[aria-label="${libelle}"]:is(input, select)`)!, { target: { value: v } })
const cliquer = (c: HTMLElement, texte: string) => fireEvent.click([...c.querySelectorAll('button')].find((b) => b.textContent === texte)!)

describe('Saisie : les étapes suivent le type choisi', () => {
  it('le type se lit en clair, et montre ou retire ses étapes et ses champs', async () => {
    const { c } = await ouvrir()
    expect(etapes(c)).toEqual(['Débiteur', 'Inscription', 'Bien', 'Acte'])
    expect([...c.querySelectorAll('select[aria-label="Type"] option')].map((o) => o.textContent)).toEqual(['—', 'Crédit bail', 'Sécurité sociale'])
    saisir(c, 'Type', 'C · Crédit bail')
    expect(etapes(c)).toEqual(['Débiteur', 'Inscription', 'Bien'])
    expect(c.querySelector('[aria-label="Lieu"]')).toBeNull()
    saisir(c, 'Type', 'S · Sécurité sociale')
    expect(etapes(c)).toEqual(['Débiteur', 'Inscription', 'Acte'])
  })

  it('un champ que le type exige bloque « Créer » en rouge ; rempli, la saisie part', async () => {
    const { pont, c } = await ouvrir()
    saisir(c, 'Dossier', '2013B13301'); saisir(c, 'Type', 'C · Crédit bail')
    cliquer(c, 'Créer')
    expect(c.querySelector('[aria-label="Désignation"]')!.getAttribute('aria-invalid')).toBe('true')
    expect(pont.appels.mock.calls.filter((x) => x[0] === 'EcranGenere.Geste')).toHaveLength(0)
    saisir(c, 'Désignation', 'Pelleteuse')
    cliquer(c, 'Créer')
    await waitFor(() => expect(pont.appels.mock.calls.some((x) => x[0] === 'EcranGenere.Geste')).toBe(true))
  })

  it('ce qui a été saisi dans une étape que le type ne montre plus ne part pas, et revient avec elle', async () => {
    const { pont, c } = await ouvrir()
    saisir(c, 'Dossier', '2013B13301'); saisir(c, 'Type', 'C · Crédit bail'); saisir(c, 'Désignation', 'Pelleteuse')
    saisir(c, 'Type', 'S · Sécurité sociale')
    saisir(c, 'Type', 'C · Crédit bail')
    expect(c.querySelector<HTMLInputElement>('[aria-label="Désignation"]')!.value).toBe('Pelleteuse')
    saisir(c, 'Type', 'S · Sécurité sociale')
    cliquer(c, 'Créer')
    await waitFor(() => expect(pont.appels.mock.calls.some((x) => x[0] === 'EcranGenere.Geste')).toBe(true))
    const envoye = JSON.stringify(pont.appels.mock.calls.find((x) => x[0] === 'EcranGenere.Geste'))
    expect(envoye).toContain('Sécurité sociale')
    expect(envoye).not.toContain('Pelleteuse')
  })

  it('par lot, une colonne que le type commun ne montre pas disparaît', async () => {
    const { c } = await ouvrir()
    cliquer(c, 'Par lot')
    const colonnes = () => [...c.querySelectorAll('th')].map((t) => t.textContent)
    await waitFor(() => expect(colonnes()).toContain('Désignation'))
    const types = [...c.querySelectorAll<HTMLSelectElement>('select[aria-label="Type"]')].at(-1)!
    fireEvent.change(types, { target: { value: 'S · Sécurité sociale' } })
    await waitFor(() => expect(colonnes()).not.toContain('Désignation'))
    expect(colonnes()).toContain('Dossier')
  })

  it('jumeau : un écran sans règle, ou avant le choix du type, garde ses étapes telles quelles', () => {
    expect(etapesSelon(endettement.marches, undefined, () => '')).toBe(endettement.marches)
  })

  it('un champ exigé d’une étape facultative ne l’est qu’une fois l’étape commencée ; une date suit son code', () => {
    const acte = (saisies: Record<string, string>) => etapesSelon(endettement.marches, secu, (k) => saisies[k]).find((e) => e.titre === 'Acte')!.champs.map((c) => !!c.obligatoire)
    expect(acte({})).toEqual([false, false])
    expect(acte({ 'Acte › Date': '2026-01-01' })).toEqual([true, false])
    expect(acte({ 'Acte › Code': 'NOT' })).toEqual([true, true])
  })
})
