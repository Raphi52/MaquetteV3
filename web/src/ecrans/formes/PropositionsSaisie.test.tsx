// CE QUE L'ECRIVAIN CALCULE, A L'ECRAN AVANT « Créer » (lot 3 du plan-0b5d53ce, controle final du 03/12/2026) : un « Vérifier » dont
// les controles passent rend ce que l'ecrivain a calcule avant d'ecrire (ResultatGeste.Propositions) -- pour un depot, les articles du
// tableau de facturation de RIG v2 et le client propose. La saisie les pose dans les champs restes vides ; l'agent les modifie et « Créer »
// envoie ce qu'il voit. Une valeur proposee depend des etapes qui la precedent : changer l'une d'elles retire celles que l'agent n'a pas
// touchees. Chaque comportement a son jumeau. Le faux pont joue le C# (EcranGenere.Verifier, EcranGenere.Geste).

import { afterEach, describe, expect, it } from 'vitest'
import { cleanup, fireEvent, render, waitFor } from '@testing-library/react'
import { EcranGenere } from '../EcranGenere'
import type { ChampEcranVue, DescripteurEcranVue, TypeChampVue } from '../../plan/types'
import { installerFauxPont, retirerFauxPont } from '../../test/faux-pont'

afterEach(() => { cleanup(); retirerFauxPont() })

const champ = (libelle: string, type: TypeChampVue = 'Texte', partiel: Partial<ChampEcranVue> = {}): ChampEcranVue =>
  ({ libelle, type, options: [], ...partiel })

// Les trois etapes du DCA qui comptent ici (Pont/EcransGeneres/FonctionsRetrouvees.cs, PROC_DCA).
const dca: DescripteurEcranVue = {
  code: 'PROC_DCA', titre: 'Comptes annuels', forme: 'Saisie', sujet: 'dépôts', recherche: 'Rechercher…', criteres: [], valider: 'Valider le dépôt',
  rang: 1, etats: [
    { code: 'AFaire', libelle: 'À traiter', icone: 'a-traiter' },
    { code: 'EnCours', libelle: 'En cours', icone: 'saisie-manuelle' },
    { code: 'Validee', libelle: 'Validée', icone: 'validee' },
  ],
  groupes: ['Guichet'], marches: [
    { titre: 'Dossier RCS', consigne: '', obligatoire: true, champs: [champ('Numéro de gestion', 'Texte', { obligatoire: true })] },
    { titre: 'Exercices', consigne: '', obligatoire: true, champs: [champ('Date de clôture', 'Date')] },
    { titre: 'Facturation', consigne: '', obligatoire: false, champs: [champ('Client à facturer'), champ('Articles', 'Zone')] },
  ],
  sections: [], colonnes: [], parametres: [], gestes: [], lignes: [], parLot: false,
}
const ARTICLES = '26-DCA · Dépôt des comptes annuels · 0,00 € HT · TVA 0 % · 0,00 € TTC\n26-50 · Dépôt des comptes annuels. · 5,05 € HT · TVA 20 % · 6,06 € TTC\n801 · Lettre simple < 20g · 1,05 € HT · TVA 20 % · 1,26 € TTC'
const verifie = {
  fait: false, controlesPasses: true, sansEcrivain: false, ids: [],
  message: 'Vérification : les contrôles de RIG v2 passent, rien n\'est écrit. Facture prévue : 3 articles, 8,57 € TTC dont 1,22 € de TVA, pour le client DI00571350.',
  propositions: { 'Facturation › Articles': ARTICLES, 'Facturation › Client à facturer': 'DI00571350' },
}
const base = { mode: 'base', message: null, greffe: '9201', lignes: [], exemples: [] }
const bouton = (c: HTMLElement, texte: string) => [...c.querySelectorAll('button')].find((b) => b.textContent === texte)!
const etape = (c: HTMLElement, titre: string) =>
  fireEvent.click([...c.querySelectorAll('.rig-frise__bouton')].find((b) => b.querySelector('.rig-frise__libelle')?.textContent === titre)!)
const saisieDe = (c: HTMLElement, libelle: string) => c.querySelector<HTMLInputElement & HTMLTextAreaElement>(`:is(input, textarea)[aria-label="${libelle}"]`)!
const saisir = (c: HTMLElement, libelle: string, valeur: string) => fireEvent.change(saisieDe(c, libelle), { target: { value: valeur } })
const valeursEnvoyees = (pont: ReturnType<typeof installerFauxPont>) =>
  pont.appels.mock.calls.filter((x) => x[0] === 'EcranGenere.Geste').map((x) => x[6] as Record<string, string>)

async function ouvrir() {
  const pont = installerFauxPont({
    'EcranGenere.Lignes': () => base,
    'EcranGenere.Verifier': () => verifie,
    'EcranGenere.Geste': () => ({ fait: true, message: 'Dépôt enregistré.', sansEcrivain: false, ids: ['1'] }),
  })
  const { container } = render(<EcranGenere descripteur={dca} />)
  await waitFor(() => expect(container.querySelector('.rig-eg-note')).not.toBeNull())
  saisir(container, 'Numéro de gestion', '2023B01379')
  etape(container, 'Exercices')
  saisir(container, 'Date de clôture', '2026-06-30')
  return { container, pont }
}

describe('Saisie : ce que « Vérifier » calcule se montre dans les champs, modifiable, avant « Créer »', () => {
  it('les articles tarifés et le client proposé sont posés dans les champs vides, une ligne par article, lisibles en entier', async () => {
    const { container } = await ouvrir()
    fireEvent.click(bouton(container, 'Vérifier'))
    await waitFor(() => expect(container.textContent).toContain('Facture prévue : 3 articles'))
    etape(container, 'Facturation')
    expect(saisieDe(container, 'Articles').value).toBe(ARTICLES)
    expect(saisieDe(container, 'Articles').rows).toBe(3)
    expect(saisieDe(container, 'Client à facturer').value).toBe('DI00571350')
  })

  it('l’agent change une quantité : « Créer » envoie ce qu’il voit, pas le calcul', async () => {
    const { container, pont } = await ouvrir()
    fireEvent.click(bouton(container, 'Vérifier'))
    await waitFor(() => expect(container.textContent).toContain('Facture prévue'))
    etape(container, 'Facturation')
    const modifies = ARTICLES.replace('801 · Lettre', '801 x 2 · Lettre')
    saisir(container, 'Articles', modifies)
    fireEvent.click(bouton(container, 'Créer'))
    await waitFor(() => expect(valeursEnvoyees(pont)).toHaveLength(1))
    expect(valeursEnvoyees(pont)[0]!['Facturation › Articles']).toBe(modifies)
    expect(valeursEnvoyees(pont)[0]!['Facturation › Client à facturer']).toBe('DI00571350')
  })

  it('jumeau : un champ que l’agent a déjà rempli n’est pas remplacé par la proposition', async () => {
    const { container } = await ouvrir()
    etape(container, 'Facturation')
    saisir(container, 'Client à facturer', 'L3CPT')
    fireEvent.click(bouton(container, 'Vérifier'))
    await waitFor(() => expect(container.textContent).toContain('Facture prévue'))
    expect(saisieDe(container, 'Client à facturer').value).toBe('L3CPT')
    expect(saisieDe(container, 'Articles').value).toBe(ARTICLES)
  })

  it('changer une étape antérieure retire les propositions que l’agent n’a pas touchées ; jumeau : celle qu’il a modifiée reste', async () => {
    const { container, pont } = await ouvrir()
    fireEvent.click(bouton(container, 'Vérifier'))
    await waitFor(() => expect(container.textContent).toContain('Facture prévue'))
    etape(container, 'Facturation')
    saisir(container, 'Client à facturer', 'L3CPT')          // modifiee par l'agent : elle reste
    etape(container, 'Exercices')
    saisir(container, 'Date de clôture', '2025-12-31')       // les articles dependent de l'exercice : perimes
    etape(container, 'Facturation')
    expect(saisieDe(container, 'Articles').value).toBe('')
    expect(saisieDe(container, 'Client à facturer').value).toBe('L3CPT')
    fireEvent.click(bouton(container, 'Créer'))
    await waitFor(() => expect(valeursEnvoyees(pont)).toHaveLength(1))
    expect(valeursEnvoyees(pont)[0]!['Facturation › Articles']).toBeUndefined()   // vide : l'ecrivain recalcule
  })

  it('jumeau : changer un champ de la MÊME étape ou d’une étape suivante ne retire rien', async () => {
    const { container } = await ouvrir()
    fireEvent.click(bouton(container, 'Vérifier'))
    await waitFor(() => expect(container.textContent).toContain('Facture prévue'))
    etape(container, 'Facturation')
    saisir(container, 'Client à facturer', 'L3CPT')
    expect(saisieDe(container, 'Articles').value).toBe(ARTICLES)
  })
})
