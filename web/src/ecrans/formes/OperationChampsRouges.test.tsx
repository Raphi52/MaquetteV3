// LES CHAMPS ROUGES D'UNE OPERATION (lot 16 du plan-0b5d53ce, 04/12/2026 ; FormeOperation.tsx) : « Retours LRAR » (PROC_RETOURLRAR).
// L'ecrivain refuse la date d'un accuse de reception d'opposition (EcrivainRetoursLrar.RefusAccuseOppositionAsync, OPE_RETOURLRAR_RECEPTION.cs:
// 240-258) en nommant « Retour › Date de réception » : l'ecran revient aux consequences, la date en rouge avec le message, la synthese compte
// « À corriger : 1 » ; corrigee, elle perd son rouge. Un pli refuse (avec son id) passe en rouge dans la liste. Le faux pont joue le C# ;
// l'ecriture, le banc EcransGeneresBaseCheck (PROC_RETOURLRAR.gestes, lignes « erreur: »).

import { afterEach, describe, expect, it } from 'vitest'
import { cleanup, fireEvent, render, waitFor } from '@testing-library/react'
import { EcranGenere } from '../EcranGenere'
import type { ChampEcranVue, DescripteurEcranVue, LigneEcranVue } from '../../plan/types'
import { installerFauxPont, retirerFauxPont } from '../../test/faux-pont'

afterEach(() => { cleanup(); retirerFauxPont() })

const champ = (libelle: string, type: ChampEcranVue['type'] = 'Texte'): ChampEcranVue => ({ libelle, type, options: [] })

const retours: DescripteurEcranVue = {
  code: 'PROC_RETOURLRAR', titre: 'Retours LRAR', forme: 'Operation', sujet: 'retours de recommandés', recherche: 'Rechercher…', criteres: [],
  valider: 'Enregistrer le retour', gestes: [], rang: 1,
  etats: [{ code: 'AFaire', libelle: 'Sans retour', icone: 'a-traiter' }],
  groupes: ['Sans retour'], marches: [], colonnes: [], lignes: [], parametres: [],
  sections: [{ titre: 'Retour', consigne: 'La modalité et la date.', obligatoire: true,
               champs: [champ('Modalité de retour'), champ('Date de réception', 'Date'), champ('Date non renseignée', 'Case')] }],
}
const pli: LigneEcranVue = { nom: 'Pli 1A2110124', precisions: 'Instance 1967RA00703', groupe: 'Sans retour', etat: 'AFaire', faites: [], id: '1A2110124' }
const base = { mode: 'base', message: null, greffe: '9201', lignes: [pli], exemples: [] }
const tardif = 'La date de réception de l\'AR pour l\'IP (1967RA00703) est supéreure à la date prévue(15/04/2001 00:00:00). Le LRAR n\'a pas ' +
  'été traité, vous devez corrigez la date et le retraiter'
const surveillance = 'Ce LRAR doit être traité via le processus RNSURV.'

const bouton = (c: HTMLElement, texte: string) => [...c.querySelectorAll('button')].find((b) => b.textContent?.trim() === texte)!
const saisieDe = (c: HTMLElement, libelle: string) => c.querySelector<HTMLInputElement>(`input[aria-label="${libelle}"]`)!
const rouge = (c: HTMLElement, libelle: string): string | null => {
  const s = saisieDe(c, libelle)
  if (s.getAttribute('aria-invalid') !== 'true') return null
  return c.querySelector(`#${CSS.escape(s.getAttribute('aria-describedby')!)}`)?.textContent ?? ''
}

async function confirmer(reponse: unknown) {
  installerFauxPont({ 'EcranGenere.Lignes': () => base, 'EcranGenere.Chercher': () => base, 'EcranGenere.Fiche': () => null,
                      'EcranGenere.Geste': () => reponse })
  const { container: c } = render(<EcranGenere descripteur={retours} />)
  await waitFor(() => expect(c.querySelector('tbody input[type="checkbox"]')).not.toBeNull())
  fireEvent.click(c.querySelector('tbody input[type="checkbox"]')!)
  fireEvent.click(bouton(c, 'Suivant'))
  fireEvent.change(saisieDe(c, 'Date de réception'), { target: { value: '2001-04-16' } })
  fireEvent.click(bouton(c, 'Suivant'))
  fireEvent.click(bouton(c, 'Enregistrer le retour'))
  return c
}

describe('Opération : l’écrivain refuse un champ ou un objet, il passe en rouge', () => {
  it('la date d’un AR d’opposition : en rouge aux conséquences, « À corriger : 1 », corrigée elle perd son rouge', async () => {
    const c = await confirmer({ fait: false, message: tardif, sansEcrivain: false, ids: [],
      erreurs: [{ champ: 'Retour › Date de réception', message: tardif }] })
    await waitFor(() => expect(rouge(c, 'Date de réception')).toBe(tardif))
    expect(c.textContent).toContain('À corriger : 1')
    expect(saisieDe(c, 'Date de réception').value).toBe('2001-04-16')
    fireEvent.change(saisieDe(c, 'Date de réception'), { target: { value: '2001-03-26' } })
    expect(rouge(c, 'Date de réception')).toBeNull()
  })

  it('un pli de surveillance refusé : sa ligne en rouge dans la liste, avec le message', async () => {
    const c = await confirmer({ fait: false, message: surveillance, sansEcrivain: false, ids: [],
      erreurs: [{ champ: '', message: surveillance, id: '1A2110124' }] })
    await waitFor(() => expect(c.querySelector('tr.rig-eg-ligne--erreur')).not.toBeNull())
    expect(c.querySelector('tr.rig-eg-ligne--erreur')?.nextElementSibling?.textContent).toBe(surveillance)
  })

  it('jumeau : le retour est enregistré, rien n’est rouge', async () => {
    const c = await confirmer({ fait: true, message: 'Pli 1A2110124 : Reçu le 26/03/2001.', sansEcrivain: false, ids: ['1A2110124'] })
    await waitFor(() => expect(c.textContent).toContain('Pli 1A2110124 : Reçu le 26/03/2001.'))
    expect(c.querySelector('.rig-saisie-champ--erreur, tr.rig-eg-ligne--erreur')).toBeNull()
  })
})

// LES CONTROLES AVANT L'ENVOI (repasse du lot 46, demande d'origine du lot 1) : un champ exige vide, une section obligatoire vide et un format
// faux (un montant a trois decimales) passent en rouge AVANT l'envoi -- l'ecran revient aux consequences, rien ne part a l'ecrivain ; jumeau : rempli, le geste part.
// « Vérifier » envoie le geste avec verifier vrai (EcranGenere.Verifier) : l'ecrivain joue ses controles, rien n'est ecrit.
describe('Opération : les contrôles avant l’envoi, en rouge, et « Vérifier »', () => {
  const exige: DescripteurEcranVue = { ...retours, sections: [
    { titre: 'Retour', consigne: '', obligatoire: true, champs: [{ ...champ('Modalité de retour'), obligatoire: true }, champ('Date de réception', 'Date'), champ('Frais', 'Montant')] },
    { titre: 'Pli', consigne: '', obligatoire: true, champs: [champ('Observation')] },
  ] }
  async function jusquAuConfirmer(remplir: (c: HTMLElement) => void) {
    const pont = installerFauxPont({ 'EcranGenere.Lignes': () => base, 'EcranGenere.Chercher': () => base, 'EcranGenere.Fiche': () => null,
      'EcranGenere.Geste': () => ({ fait: true, message: 'Retour enregistré.', sansEcrivain: false, ids: ['1A2110124'] }),
      'EcranGenere.Verifier': () => ({ fait: false, message: 'Vérification : les contrôles de RIG v2 passent, rien n’est écrit.', sansEcrivain: false, ids: [], controlesPasses: true }) })
    const { container: c } = render(<EcranGenere descripteur={exige} />)
    await waitFor(() => expect(c.querySelector('tbody input[type="checkbox"]')).not.toBeNull())
    fireEvent.click(c.querySelector('tbody input[type="checkbox"]')!)
    fireEvent.click(bouton(c, 'Suivant'))
    remplir(c)
    fireEvent.click(bouton(c, 'Suivant'))
    return { c, pont }
  }
  const appels = (pont: ReturnType<typeof installerFauxPont>, nom: string) => pont.appels.mock.calls.filter((x) => x[0] === nom)

  it('un exigé vide, une section obligatoire vide et un montant faux : en rouge aux conséquences, rien ne part', async () => {
    const { c, pont } = await jusquAuConfirmer((x) => fireEvent.change(saisieDe(x, 'Frais'), { target: { value: '12,345' } }))
    fireEvent.click(bouton(c, 'Enregistrer le retour'))
    await waitFor(() => expect(rouge(c, 'Modalité de retour')).toBe('« Modalité de retour » est obligatoire.'))
    expect(rouge(c, 'Frais')).toBe('Montant invalide')
    expect(c.querySelector('section[aria-label="Pli"]')!.classList.contains('rig-eg-section--erreur')).toBe(true)
    expect(c.querySelector('[role="alert"]')!.textContent).toContain('3 erreurs à corriger, en rouge : rien n’est envoyé.')
    expect(c.textContent).not.toContain('Démonstration')
    expect(document.activeElement).toBe(saisieDe(c, 'Modalité de retour'))     // l'agent amene au premier
    expect(appels(pont, 'EcranGenere.Geste')).toHaveLength(0)
  })

  it('jumeau : tout rempli, le geste part ; « Vérifier » part en vérification, sans rien écrire', async () => {
    const { c, pont } = await jusquAuConfirmer((x) => {
      fireEvent.change(saisieDe(x, 'Modalité de retour'), { target: { value: 'AR signé' } })
      fireEvent.change(saisieDe(x, 'Date de réception'), { target: { value: '2001-03-26' } })
      fireEvent.change(saisieDe(x, 'Observation'), { target: { value: 'RAS' } })
    })
    fireEvent.click(bouton(c, 'Vérifier'))
    await waitFor(() => expect(appels(pont, 'EcranGenere.Verifier')).toHaveLength(1))
    expect(appels(pont, 'EcranGenere.Geste')).toHaveLength(0)
    await waitFor(() => expect(c.textContent).toContain('les contrôles de RIG v2 passent'))
    fireEvent.click(bouton(c, 'Enregistrer le retour'))
    await waitFor(() => expect(appels(pont, 'EcranGenere.Geste')).toHaveLength(1))
    expect(appels(pont, 'EcranGenere.Geste')[0]![6]).toEqual({
      'Retour › Modalité de retour': 'AR signé', 'Retour › Date de réception': '2001-03-26', 'Pli › Observation': 'RAS' })
    expect(c.querySelector('.rig-saisie-champ--erreur')).toBeNull()
  })
})

// LA BARRE DE SELECTION (regle d'interface du 09/12/2026, conv-2427 ; test de reference EcranGenere.test.tsx:96) : les objets coches
// partent aux consequences par la barre noire SOUS la liste, absente tant que rien n'est coche ; le pied du temps « Choisir » n'a plus de
// « Suivant ». Jumeau : decocher par « Vider la sélection » retire la barre.
describe('Opération : « Suivant » sur les objets cochés est dans la barre de sélection', () => {
  const selection = (c: HTMLElement) => {
    const n = c.querySelector('.rig-lm-selection__nombre')
    return n ? `${n.textContent} ${n.nextElementSibling!.textContent}` : null
  }
  it('rien de coché : pas de barre ; un objet coché : « 1 sélectionnée » et « Suivant » mène aux conséquences', async () => {
    installerFauxPont({ 'EcranGenere.Lignes': () => base, 'EcranGenere.Chercher': () => base, 'EcranGenere.Fiche': () => null })
    const { container: c } = render(<EcranGenere descripteur={retours} />)
    await waitFor(() => expect(c.querySelector('tbody input[type="checkbox"]')).not.toBeNull())
    expect(selection(c)).toBeNull()
    expect(c.querySelector('.rig-lm-pied button')).toBeNull()                       // ni « Précédent » ni « Suivant » au pied
    fireEvent.click(c.querySelector('tbody input[type="checkbox"]')!)
    expect(selection(c)).toBe('1 sélectionnée')
    const suivant = c.querySelector<HTMLButtonElement>('.rig-lm-selection .rig-lm-selection__action--fort')!
    expect(suivant.textContent).toBe('Suivant')
    // La barre suit la liste, avant le pied (ListeModerne : BarreSelection apres la table, avant PiedListe).
    expect(c.querySelector('.rig-lm-selection')!.compareDocumentPosition(c.querySelector('.rig-table')!) & Node.DOCUMENT_POSITION_PRECEDING).toBeTruthy()
    fireEvent.click(suivant)
    expect(saisieDe(c, 'Date de réception')).not.toBeNull()                          // temps « Conséquences »
  })

  it('jumeau : « Vider la sélection » décoche, la barre disparaît', async () => {
    installerFauxPont({ 'EcranGenere.Lignes': () => base, 'EcranGenere.Chercher': () => base, 'EcranGenere.Fiche': () => null })
    const { container: c } = render(<EcranGenere descripteur={retours} />)
    await waitFor(() => expect(c.querySelector('tbody input[type="checkbox"]')).not.toBeNull())
    fireEvent.click(c.querySelector('tbody input[type="checkbox"]')!)
    fireEvent.click(c.querySelector('button[aria-label="Vider la sélection"]')!)
    expect(selection(c)).toBeNull()
    expect(c.querySelector<HTMLInputElement>('tbody input[type="checkbox"]')!.checked).toBe(false)
  })
})
