// « VÉRIFIER » N'EFFACE PAS LE ROUGE D'UN CHAMP EXIGÉ VIDE (04/12/2026, lot 25 du plan-0b5d53ce). Le commit 2a442e8 ne bloquait plus
// « Vérifier » sur un champ exigé vide, pour que l'écrivain puisse le proposer (PROC_NPC : le nom de l'affaire). Résultat mesuré : dans un
// écran de saisie qui ne propose rien (ici un dépôt, PROC_DEP en fixture), le champ exigé vide ne rougissait plus. Le test ci-dessous fixe
// le comportement voulu : l'écrivain peut proposer (le champ se remplit), mais un champ exigé vide qu'il ne propose pas reste en rouge avec
// son message. Chaque refus a son jumeau accepté. Harnais : NotificationCfecRefusee.test.tsx (faux pont).

import { afterEach, describe, expect, it } from 'vitest'
import { cleanup, fireEvent, render, waitFor } from '@testing-library/react'
import { EcranGenere } from '../EcranGenere'
import type { ChampEcranVue, DescripteurEcranVue, TypeChampVue } from '../../plan/types'
import { installerFauxPont, retirerFauxPont } from '../../test/faux-pont'
import { MONTANT_INVALIDE, obligatoire } from './commun'

afterEach(() => { cleanup(); retirerFauxPont() })

const champ = (libelle: string, type: TypeChampVue = 'Texte', exige = false): ChampEcranVue =>
  ({ libelle, type, options: [], obligatoire: exige })
// Un écran de saisie ordinaire (un dépôt) : une étape, un champ exigé, un montant facultatif. Aucune décision, aucune proposition.
const depot: DescripteurEcranVue = {
  code: 'PROC_DEP', titre: 'Dépôt de pièces', forme: 'Saisie', sujet: 'dépôts', recherche: 'Rechercher…', criteres: [],
  valider: 'Enregistrer le dépôt', rang: 1, etats: [{ code: 'AFaire', libelle: 'À saisir', icone: 'a-traiter' }],
  groupes: ['Dépôts'], sections: [], colonnes: [], parametres: [], gestes: [], lignes: [],
  marches: [{ titre: 'Dépôt', consigne: '', obligatoire: false, champs: [champ('Référence du dépôt', 'Texte', true), champ('Montant', 'Montant')] }],
}
const base = { mode: 'base', message: null, greffe: '3801', lignes: [], exemples: [] }
const bouton = (c: HTMLElement, texte: string) => [...c.querySelectorAll('button')].find((b) => b.textContent === texte)!
const saisieDe = (c: HTMLElement, libelle: string) => c.querySelector<HTMLInputElement>(`:is(input, select, textarea)[aria-label="${libelle}"]`)
/** Le message rouge sous le champ, ou null s'il n'est pas en rouge (aria-describedby, comme ChampsEnRouge.test.tsx). */
function rouge(c: HTMLElement, libelle: string): string | null {
  const saisie = saisieDe(c, libelle)
  if (saisie?.getAttribute('aria-invalid') !== 'true') return null
  return c.querySelector(`#${CSS.escape(saisie.getAttribute('aria-describedby')!)}`)?.textContent ?? ''
}
const annonce = (c: HTMLElement) => c.querySelector('.rig-eg-annonce')?.textContent ?? null
const appelsA = (pont: ReturnType<typeof installerFauxPont>, nom: string) => pont.appels.mock.calls.filter((x) => x[0] === nom)

async function ecran(pont: Record<string, (...a: unknown[]) => unknown>) {
  const p = installerFauxPont({ 'EcranGenere.Lignes': () => base, ...pont })
  const r = render(<EcranGenere descripteur={depot} />)
  await waitFor(() => expect(r.container.querySelector('.rig-eg-note')).not.toBeNull())
  return { ...r, pont: p }
}

describe('Saisie : « Vérifier » laisse l’écrivain proposer, mais un champ exigé vide qu’il ne propose pas reste en rouge', () => {
  it('sans proposition ni refus de l’écrivain, le champ exigé vide passe en rouge avec son message, et l’annonce compte le rouge', async () => {
    const { container, pont } = await ecran({ 'EcranGenere.Verifier': () => ({ fait: false, sansEcrivain: false, ids: [], message: 'Vérification.' }) })
    fireEvent.change(saisieDe(container, 'Montant')!, { target: { value: '12' } })
    fireEvent.click(bouton(container, 'Vérifier'))
    await waitFor(() => expect(rouge(container, 'Référence du dépôt')).toBe(obligatoire('Référence du dépôt')))
    expect(annonce(container)).toContain('1 erreur à corriger')
    expect(appelsA(pont, 'EcranGenere.Geste')).toHaveLength(0)
  })

  it('jumeau : le champ exigé rempli, « Vérifier » passe sans rouge, rien n’est écrit', async () => {
    const { container, pont } = await ecran({
      'EcranGenere.Verifier': () => ({ fait: false, sansEcrivain: false, ids: [], message: 'Vérification : les contrôles de RIG v2 passent, rien n’est écrit.', controlesPasses: true }),
    })
    fireEvent.change(saisieDe(container, 'Référence du dépôt')!, { target: { value: 'DEP-2026-0042' } })
    fireEvent.click(bouton(container, 'Vérifier'))
    await waitFor(() => expect(annonce(container)).toContain('les contrôles de RIG v2 passent'))
    expect(appelsA(pont, 'EcranGenere.Verifier')).toHaveLength(1)
    expect(saisieDe(container, 'Référence du dépôt')!.getAttribute('aria-invalid')).toBeNull()
    expect(appelsA(pont, 'EcranGenere.Geste')).toHaveLength(0)
  })

  it('l’écrivain refuse le champ exigé vide avec son propre message : ce message est celui du champ en rouge', async () => {
    const motif = '« Référence du dépôt » : la référence est attribuée par le greffe.'
    const { container } = await ecran({
      'EcranGenere.Verifier': () => ({ fait: false, sansEcrivain: false, ids: [], message: motif, erreurs: [{ champ: 'Dépôt › Référence du dépôt', message: motif }] }),
    })
    fireEvent.click(bouton(container, 'Vérifier'))
    await waitFor(() => expect(rouge(container, 'Référence du dépôt')).toBe(motif))
  })

  it('l’écrivain propose la valeur du champ exigé vide : elle le remplit, sans rouge', async () => {
    const { container, pont } = await ecran({
      'EcranGenere.Verifier': () => ({ fait: false, sansEcrivain: false, ids: [], message: 'Référence proposée.', propositions: { 'Dépôt › Référence du dépôt': 'REF-2026-0007' } }),
    })
    fireEvent.click(bouton(container, 'Vérifier'))
    await waitFor(() => expect(saisieDe(container, 'Référence du dépôt')?.value).toBe('REF-2026-0007'))
    expect(saisieDe(container, 'Référence du dépôt')!.getAttribute('aria-invalid')).toBeNull()
    expect(appelsA(pont, 'EcranGenere.Verifier')).toHaveLength(1)
  })

  it('jumeau du contrôle des formats : un montant faux bloque « Vérifier » avant l’envoi, rien ne part', async () => {
    const { container, pont } = await ecran({ 'EcranGenere.Verifier': () => ({ fait: false, sansEcrivain: false, ids: [], message: 'x' }) })
    fireEvent.change(saisieDe(container, 'Montant')!, { target: { value: 'beaucoup' } })
    fireEvent.click(bouton(container, 'Vérifier'))
    await waitFor(() => expect(rouge(container, 'Montant')).toBe(MONTANT_INVALIDE))
    expect(appelsA(pont, 'EcranGenere.Verifier')).toHaveLength(0)
  })
})
