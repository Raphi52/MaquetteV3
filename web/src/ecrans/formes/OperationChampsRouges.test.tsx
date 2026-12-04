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
