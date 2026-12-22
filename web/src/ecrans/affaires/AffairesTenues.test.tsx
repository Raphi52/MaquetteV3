import { afterEach, describe, expect, it, vi } from 'vitest'
import { cleanup, fireEvent, render, screen, waitFor } from '@testing-library/react'
import { EcranVerrous } from '../EcranVerrous'
import type { AffaireVerrouillee, VueAffairesTenues } from './AffairesTenues'
import { installerFauxPont, retirerFauxPont } from '../../test/faux-pont'

afterEach(() => { cleanup(); retirerFauxPont() })

// TRA-007 (lot 7 du plan « Reconstruction de RIG — phase 3 ») : l'ecran « Dossiers verrouilles », bascule « Affaires verrouillees ».
// Les regles (qui tient quoi, liberer, droit LIBAFFAIRE) sont jouees sur une vraie base par tests/TransverseAffairesCheck ; ici, l'ecran
// AFFICHE ce que le pont rend, LIBERE par lui et RELIT la liste.
// L'agent connecte (« A. MARTIN ») vient du pont, EcranVerrous.MonLogin (TRA-007 CA06, EcranVerrous.test.tsx).

const tenues: AffaireVerrouillee[] = [
  { id: 4, libelle: 'Affaire DELTA', tenuePar: 'M. Paul MARTIN', compte: 'banc.second', demandes: ['D2600000005'], creation: '2026-03-25T17:30:00' },
  { id: 8, libelle: 'Affaire THETA', tenuePar: 'M. Agent BANC', compte: 'banc.agent', demandes: [], creation: '2026-04-04T09:00:00' },
]

function pontAvecBase() {
  let base = [...tenues]
  const pont = installerFauxPont({
    'EcranVerrous.MonLogin': () => 'A. MARTIN',
    'EcranVerrous.Verrouilles': () => ({ lignes: [], detenteurs: [], mode: 'serveur' }),
    'EcranVerrous.Affaires': (): VueAffairesTenues => ({ affaires: base, mode: 'serveur', message: null }),
    'EcranVerrous.Liberer': (ids: unknown) => {
      const visees = ids as string[]
      if (visees.length === 0) return { fait: false, message: "Aucune affaire n'est sélectionnée dans la liste.", sansEcrivain: false, ids: [] }
      base = base.filter((a) => !visees.includes(String(a.id)))
      return { fait: true, message: `Affaire n° ${visees[0]} libérée (elle était tenue par M. Paul MARTIN).`, sansEcrivain: false, ids: visees }
    },
  })
  return pont
}

const lignes = (c: HTMLElement) => [...c.querySelectorAll('tbody tr')].map((tr) => tr.textContent)

describe('EcranVerrous — affaires verrouillees (TRA-007)', () => {
  it('TRA-007 CA05 : la bascule montre les affaires tenues, « Libérer » libere par le pont et la liste relue ne la montre plus', async () => {
    const pont = pontAvecBase()
    const { container } = render(<EcranVerrous ouvrirDossier={vi.fn()} />)
    fireEvent.click(screen.getByRole('button', { name: 'Affaires verrouillees' }))

    await waitFor(() => expect(lignes(container)).toHaveLength(2))
    expect(pont.appels).toHaveBeenCalledWith('EcranVerrous.Affaires', 'A. MARTIN', false)
    expect(lignes(container)[0]).toBe('Affaire DELTAAffaire n° 4M. Paul MARTIND2600000005Libérer')
    expect(lignes(container)[1]).toContain('sans demande')

    fireEvent.click(screen.getByTitle('Libérer l\'affaire 4 (tenue par M. Paul MARTIN)'))
    await waitFor(() => expect(screen.getByRole('status').textContent).toBe('Affaire n° 4 libérée (elle était tenue par M. Paul MARTIN).'))
    expect(pont.appels).toHaveBeenCalledWith('EcranVerrous.Liberer', ['4'])
    // Relue apres le geste : l'affaire liberee est sortie de la liste.
    await waitFor(() => expect(lignes(container)).toHaveLength(1))
    expect(pont.appels.mock.calls.filter(([nom]) => nom === 'EcranVerrous.Affaires')).toHaveLength(2)
  })

  it('TRA-007 CA05 : un refus du serveur s\'affiche en refus et la liste ne bouge pas', async () => {
    installerFauxPont({
      'EcranVerrous.MonLogin': () => 'A. MARTIN',
    'EcranVerrous.Verrouilles': () => ({ lignes: [], detenteurs: [], mode: 'serveur' }),
      'EcranVerrous.Affaires': (): VueAffairesTenues => ({ affaires: tenues, mode: 'serveur', message: null }),
      'EcranVerrous.Liberer': () => ({ fait: false, message: "Vous n'êtes pas autorisé à exécuter le processus 'LIBAFFAIRE'.", sansEcrivain: false, ids: [] }),
    })
    const { container } = render(<EcranVerrous ouvrirDossier={vi.fn()} />)
    fireEvent.click(screen.getByRole('button', { name: 'Affaires verrouillees' }))
    await waitFor(() => expect(lignes(container)).toHaveLength(2))

    fireEvent.click(screen.getByTitle('Libérer l\'affaire 8 (tenue par M. Agent BANC)'))
    await waitFor(() => expect(screen.getByRole('alert').textContent).toBe("Refus Vous n'êtes pas autorisé à exécuter le processus 'LIBAFFAIRE'."))
    expect(lignes(container)).toHaveLength(2)
  })

  it('sans serveur, la liste le dit au lieu d\'inventer des affaires', async () => {
    installerFauxPont({
      'EcranVerrous.MonLogin': () => 'A. MARTIN',
    'EcranVerrous.Verrouilles': () => ({ lignes: [], detenteurs: [], mode: 'demo' }),
      'EcranVerrous.Affaires': (): VueAffairesTenues => ({ affaires: [], mode: 'demo', message: null }),
    })
    const { container } = render(<EcranVerrous ouvrirDossier={vi.fn()} />)
    fireEvent.click(screen.getByRole('button', { name: 'Affaires verrouillees' }))
    await waitFor(() => expect(lignes(container)).toEqual(['Les affaires verrouillées se lisent dans la base du greffe.']))
  })
})
