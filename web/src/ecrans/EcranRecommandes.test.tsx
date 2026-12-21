import { afterEach, describe, expect, it } from 'vitest'
import { cleanup, fireEvent, render, screen, waitFor, within } from '@testing-library/react'
import { EcranRecommandes, numeroLisible, type VueRecommandes } from './EcranRecommandes'
import { installerFauxPont, retirerFauxPont } from '../test/faux-pont'

afterEach(() => { cleanup(); retirerFauxPont() })

// Les regles (controles de PROC_JLR, numeros, imprimes, bordereau, retours, NPAI) sont celles du serveur, jouees par
// tests/TransverseRecommandesCheck (TRA-009 a TRA-012). Ici : l'ecran AFFICHE la liste du jour que le pont rend, ENVOIE au pont ce que
// l'agent saisit, et montre le refus de RIG v2 sous SON champ ; sans serveur, il dit la demonstration.
const jour: VueRecommandes = {
  mode: 'serveur', message: null, jour: '2026-12-20', plageLrCommandee: true,
  lettres: [
    { idEdition: 1, numero: '2C03473993350', type: 'LRAR', destinataire: 'Maître Jean DUPONT', adresse: '12 rue des Lilas, 38000 GRENOBLE',
      demande: 'D2635400001', processus: 'JLR', creee: '2026-12-20T10:00:00', phase: 'prête à imprimer', produite: true,
      retour: 'NPAI reçu le', dateRetour: '2026-12-19T00:00:00' },
    { idEdition: 2, numero: '2D01110143069', type: 'LR', destinataire: 'Monsieur SIMPLE', adresse: '4 rue Simple',
      demande: 'D2635400004', processus: 'JLR', creee: '2026-12-20T10:05:00', phase: 'prête à imprimer', produite: true,
      retour: null, dateRetour: null },
  ],
}

describe('EcranRecommandes', () => {
  it('montre la liste du jour : destinataire, numéro groupé comme La Poste, demande, imprimé, retour', async () => {
    installerFauxPont({ 'EcranRecommandes.Lire': () => jour })
    render(<EcranRecommandes />)
    const ligne = (await screen.findByText('Maître Jean DUPONT')).closest('tr')!
    expect(within(ligne).getByText('2C 034 739 9335 0')).toBeTruthy()
    expect(within(ligne).getByText(/NPAI reçu le 19\/12\/2026/)).toBeTruthy()
    expect(within(screen.getByText('Monsieur SIMPLE').closest('tr')!).getByText('sans retour')).toBeTruthy()
    expect(numeroLisible('2C03473990410')).toBe('2C 034 739 9041 0')
  })

  it('envoie la saisie au pont et met le refus de RIG v2 sous le champ visé', async () => {
    const faux = installerFauxPont({
      'EcranRecommandes.Lire': () => jour,
      'EcranRecommandes.Saisir': () => ({ fait: false, message: 'Saisie désignation', sansEcrivain: false, ids: [],
                                          erreurs: [{ champ: 'Destinataire 1 › Désignation', message: 'Saisie désignation' }] }),
    })
    render(<EcranRecommandes />)
    await screen.findByText('Maître Jean DUPONT')
    fireEvent.change(screen.getByLabelText('Adresse du destinataire 1'), { target: { value: '1 rue A\n38000 GRENOBLE' } })
    fireEvent.click(screen.getByRole('button', { name: 'Éditer les lettres' }))
    await waitFor(() => expect(faux.appels).toHaveBeenCalledWith('EcranRecommandes.Saisir', {
      type: 'LRAR', destinataires: [{ designation: '', adresse: '1 rue A\n38000 GRENOBLE', exemplaires: 1 }],
    }))
    expect((await screen.findAllByText('Saisie désignation')).length).toBeGreaterThan(0)
  })

  it('sans serveur : la démonstration est dite, aucune ligne', async () => {
    installerFauxPont({ 'EcranRecommandes.Lire': () => ({ ...jour, mode: 'demo', message: 'Sans serveur RIG', lettres: [] }) })
    render(<EcranRecommandes />)
    expect(await screen.findByText(/de démonstration/)).toBeTruthy()
    expect(screen.getByText('Aucune lettre recommandée ce jour-là.')).toBeTruthy()
  })
})
