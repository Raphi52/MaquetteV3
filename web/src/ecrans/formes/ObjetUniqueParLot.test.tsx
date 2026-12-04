// UNE OPERATION SUR UN OBJET, PAR LOT (lot 12 du plan-0b5d53ce, 04/12/2026 ; ObjetUniqueParLot.tsx) : « Édition interne d'un Kbis » (PROC_XEX)
// sur trois numeros de gestion colles -- l'un parmi les lignes lues, l'autre retrouve dans la base (EcranGenere.Chercher), le troisieme
// introuvable. L'operation unitaire part une fois par objet retrouve (EcranGenere.Geste, un id chacun) ; le refus de l'ecrivain et le numero
// introuvable passent en rouge avec leur message, sans arreter l'autre. Jumeau : un descripteur qui exclut le lot (parLot faux) n'offre pas
// le choix.

import { afterEach, describe, expect, it } from 'vitest'
import { cleanup, fireEvent, render, waitFor } from '@testing-library/react'
import { EcranGenere } from '../EcranGenere'
import type { DescripteurEcranVue, LigneEcranVue } from '../../plan/types'
import { installerFauxPont, retirerFauxPont } from '../../test/faux-pont'

afterEach(() => { cleanup(); retirerFauxPont() })

const xex = (partiel: Partial<DescripteurEcranVue> = {}): DescripteurEcranVue => ({
  code: 'PROC_XEX', titre: 'Édition interne d’un Kbis', forme: 'Operation', sujet: 'dossiers RCS', recherche: 'Rechercher…',
  criteres: ['Numéro de gestion du dossier RCS'], valider: 'Éditer le Kbis', rang: 3, objetUnique: true,
  etats: [{ code: 'AFaire', libelle: 'Aucun Kbis interne', icone: 'a-traiter' }],
  groupes: ['Dossiers RCS'], marches: [], colonnes: [], parametres: [], gestes: [], lignes: [], sections: [],
  ...partiel,
})
const ligne = (id: string, nom: string): LigneEcranVue => ({ nom, precisions: `Dossier ${nom}`, groupe: 'Dossiers RCS', etat: 'AFaire', faites: [], id })
const bouton = (c: HTMLElement, texte: string) => [...c.querySelectorAll('button')].find((b) => b.textContent === texte)
const annonce = (c: HTMLElement) => c.querySelector('.rig-eg-annonce')?.textContent ?? null

describe('Opération sur un objet, par lot : l’opération jouée sur chaque numéro collé', () => {
  it('trois numéros : un traité, un refusé par l’écrivain, un introuvable -- ces deux-là en rouge, avec leur message', async () => {
    const pont = installerFauxPont({
      'EcranGenere.Lignes': () => ({ mode: 'base', message: null, greffe: '3801', lignes: [ligne('7001', '2001B00001')], exemples: [] }),
      'EcranGenere.Chercher': (_code: unknown, _texte: unknown, criteres: unknown) =>
        ({ mode: 'base', message: null, greffe: '3801', exemples: [],
           lignes: (criteres as Record<string, string>)['Numéro de gestion du dossier RCS'] === '2001B00002' ? [ligne('7002', '2001B00002')] : [] }),
      'EcranGenere.Geste': (_code: unknown, _groupe: unknown, _type: unknown, _nom: unknown, ids: unknown) =>
        (ids as string[])[0] === '7001'
          ? { fait: true, message: 'Kbis interne édité : demande D2633800247.', sansEcrivain: false, ids: ['7001'] }
          : { fait: false, message: 'Le dossier 2001B00002 est radié.', sansEcrivain: false, ids: [] },
    })
    const { container } = render(<EcranGenere descripteur={xex()} />)
    await waitFor(() => expect(bouton(container, 'Par lot')).toBeDefined())
    fireEvent.click(bouton(container, 'Par lot')!)
    await waitFor(() => expect(container.querySelector('[data-par-lot="oui"]')).not.toBeNull())
    const zone = container.querySelector<HTMLTextAreaElement>('textarea[aria-label="Numéro de gestion du dossier RCS (un par ligne)"]')!
    fireEvent.change(zone, { target: { value: '2001B00001\n2001B00002\n2001B99999' } })
    fireEvent.click(bouton(container, 'Éditer le Kbis sur le lot')!)
    fireEvent.click(bouton(container, 'Confirmer')!)
    await waitFor(() => expect(annonce(container)).toContain('1 numéro traité ; 2 numéros refusés, en rouge'))
    // UN appel par objet retrouve, un id chacun ; l'introuvable ne part pas.
    const gestes = pont.appels.mock.calls.filter((x) => x[0] === 'EcranGenere.Geste')
    expect(gestes.map((x) => [x[3], x[4], x[5]])).toEqual([['Confirmer', 'Éditer le Kbis', ['7001']], ['Confirmer', 'Éditer le Kbis', ['7002']]])
    const rangees = [...container.querySelectorAll('table[aria-label="Résultat du lot"] tbody tr')]
    expect(rangees.map((tr) => tr.classList.contains('rig-eg-ligne--erreur'))).toEqual([false, true, true])
    expect(rangees[1]!.textContent).toContain('Le dossier 2001B00002 est radié.')
    expect(rangees[2]!.textContent).toContain('Aucune ligne ne porte le numéro « 2001B99999 »')
    // Les numeros traites quittent la zone, les refuses y restent a corriger.
    expect(container.querySelector<HTMLTextAreaElement>('textarea')!.value).toBe('2001B00002\n2001B99999')
  })

  it('jumeau : un descripteur qui exclut le lot n’offre pas « Par lot »', async () => {
    installerFauxPont({ 'EcranGenere.Lignes': () => ({ mode: 'base', message: null, greffe: '3801', lignes: [], exemples: [] }) })
    const { container } = render(<EcranGenere descripteur={xex({ parLot: false })} />)
    await waitFor(() => expect(container.querySelector('[data-forme="Operation"]')).not.toBeNull())
    expect(bouton(container, 'Par lot')).toBeUndefined()
  })
})
