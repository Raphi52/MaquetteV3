import { afterEach, describe, expect, it, vi } from 'vitest'
import { cleanup, fireEvent, render, screen, waitFor, within } from '@testing-library/react'
import { RechercheAffaire, dateCourte, type AffaireTrouvee, type CriteresAffaire } from './RechercheAffaire'
import { EcranDemandes, type LigneDemande, type VueDemandes } from '../EcranDemandes'
import { installerFauxPont, retirerFauxPont } from '../../test/faux-pont'

afterEach(() => { cleanup(); retirerFauxPont() })

// TRA-006 (lot 7 du plan « Reconstruction de RIG — phase 3 ») : le panneau « Rattacher à une affaire » de l'ecran « Demandes ». Les
// regles (criteres, refus de RIG v2, ce qui suit la demande) sont jouees sur une vraie base par tests/TransverseAffairesCheck ; ici,
// l'ecran ENVOIE les criteres saisis, MONTRE les affaires, demande CONFIRMATION, RATTACHE par le pont et RELIT la recherche.

function affaire(partiel: Partial<AffaireTrouvee>): AffaireTrouvee {
  return { id: 3, libelle: 'Affaire GAMMA', creation: '2026-03-20T08:00:00', solde: 15, demandes: ['D2600000003'], factures: [], tenuePar: null, ...partiel }
}

describe('RechercheAffaire (TRA-006)', () => {
  it('TRA-006 CA08 : les criteres saisis partent au pont, les affaires s\'affichent ; « Rattacher » confirme, rattache et relit', async () => {
    let rattachee = false
    const pont = installerFauxPont({
      'EcranRechAffaires.Rechercher': () => ({
        affaires: [affaire({ demandes: rattachee ? ['D2600000003', 'D2600000002'] : ['D2600000003'] })],
        message: '1 affaire trouvée', mode: 'serveur', refus: false,
      }),
      'EcranRechAffaires.Rattacher': () => {
        rattachee = true
        return { fait: true, message: "Demande D2600000002 rattachée à l'affaire 3 (elle était dans l'affaire 2) ; 1 article suit.", sansEcrivain: false, ids: ['D2600000002'] }
      },
    })
    const fini = vi.fn()
    const { container } = render(<RechercheAffaire demande="D2600000002" fermer={vi.fn()} rattachee={fini} />)

    fireEvent.change(screen.getByLabelText('Client (nom ou abrégé)'), { target: { value: 'gamma' } })
    fireEvent.change(screen.getByLabelText('N° de facture'), { target: { value: '25-45' } })
    fireEvent.click(screen.getByRole('button', { name: 'Rechercher' }))

    await waitFor(() => expect(container.querySelectorAll('tbody tr')).toHaveLength(1))
    const envoyes = pont.appels.mock.calls.find(([nom]) => nom === 'EcranRechAffaires.Rechercher')![1] as CriteresAffaire
    expect(envoyes).toMatchObject({ client: 'gamma', facture: '25-45', affaire: '', du: null, au: null, plafond: 50 })
    expect(screen.getByRole('status').textContent).toBe('1 affaire trouvée')
    const rangee = container.querySelector('tbody tr')!
    expect([...rangee.querySelectorAll('td')].map((td) => td.textContent)).toEqual(['3', 'Affaire GAMMA', '20/03/2026', '15,00 €', 'D2600000003', '', 'Rattacher'])

    fireEvent.click(within(rangee as HTMLElement).getByRole('button', { name: 'Rattacher' }))
    const question = screen.getByRole('alertdialog', { name: 'Confirmer le rattachement' })
    expect(question.textContent).toContain("Rattacher la demande D2600000002 à l'affaire 3 ?")
    fireEvent.click(within(question).getByRole('button', { name: 'Oui' }))

    await waitFor(() => expect(fini).toHaveBeenCalledWith("Demande D2600000002 rattachée à l'affaire 3 (elle était dans l'affaire 2) ; 1 article suit."))
    expect(pont.appels).toHaveBeenCalledWith('EcranRechAffaires.Rattacher', 'D2600000002', 3)
    // Relue : la demande est maintenant dans l'affaire, son bouton dit « Déjà ici ».
    await waitFor(() => expect(within(container.querySelector('tbody tr') as HTMLElement).getByRole('button').textContent).toBe('Déjà ici'))
  })

  it('TRA-006 CA08 : un refus de RIG v2 s\'affiche en refus, rien n\'est relu', async () => {
    const pont = installerFauxPont({
      'EcranRechAffaires.Rechercher': () => ({ affaires: [affaire({ id: 4, tenuePar: 'MARTIN Paul (PMAR)' })], message: '1 affaire trouvée', mode: 'serveur', refus: false }),
      'EcranRechAffaires.Rattacher': () => ({ fait: false, message: "L'affaire sélectionnée est actuellement verrouillée par MARTIN Paul (PMAR)", sansEcrivain: false, ids: [] }),
    })
    const fini = vi.fn()
    const { container } = render(<RechercheAffaire demande="D2600000001" fermer={vi.fn()} rattachee={fini} />)
    fireEvent.change(screen.getByLabelText("N° d'affaire"), { target: { value: '4' } })
    fireEvent.click(screen.getByRole('button', { name: 'Rechercher' }))
    await waitFor(() => expect(container.querySelectorAll('tbody tr')).toHaveLength(1))

    fireEvent.click(screen.getByTitle('Verrouillée par MARTIN Paul (PMAR)'))
    fireEvent.click(screen.getByRole('button', { name: 'Oui' }))
    await waitFor(() => expect(screen.getByRole('alert').textContent).toBe("Refus L'affaire sélectionnée est actuellement verrouillée par MARTIN Paul (PMAR)"))
    expect(fini).not.toHaveBeenCalled()
    expect(pont.appels.mock.calls.filter(([nom]) => nom === 'EcranRechAffaires.Rechercher')).toHaveLength(1)
  })

  it('sans critere, le refus du serveur est dit et aucune ligne ne s\'affiche', async () => {
    installerFauxPont({
      'EcranRechAffaires.Rechercher': () => ({ affaires: [], message: "Vous n'avez pas saisi de critères de recherche. Saisissez au moins un critère.", mode: 'serveur', refus: true }),
    })
    const { container } = render(<RechercheAffaire demande="D2600000001" fermer={vi.fn()} rattachee={vi.fn()} />)
    fireEvent.click(screen.getByRole('button', { name: 'Rechercher' }))
    await waitFor(() => expect(screen.getByRole('alert').textContent).toBe("Vous n'avez pas saisi de critères de recherche. Saisissez au moins un critère."))
    expect(container.querySelector('tbody')).toBeNull()
  })

  it('TRA-006 CA08 : dans « Demandes », « Rattacher à une affaire… » s\'ouvre sur la seule demande cochee', async () => {
    const ligne = (numero: string): LigneDemande => ({
      numero, nom: `Demande ${numero}`, dossier: '004151', siren: '', client: 'CLIENT', traitement: 'PROC_DEMANDE', etat: 'En controle',
      statut: 'alerte', enCours: false, creation: '01/09/2026', validation: '', utilisateur: 'R. VILAIN', alerte: false, traitementLibelle: 'Demandes',
    })
    installerFauxPont({
      'EcranDemandes.Trouver': (): VueDemandes => ({ traitements: [], etats: [], total: 2, libellesTraitements: [], lignes: [ligne('D1'), ligne('D2')] }),
    })
    render(<EcranDemandes valides={[]} ouvrir={() => {}} />)
    await screen.findByText('Demande D2')
    fireEvent.click(screen.getByRole('checkbox', { name: 'Cocher la demande D2' }))
    const action = () => screen.getByRole('button', { name: 'Rattacher à une affaire…' })
    expect(action()).toHaveProperty('disabled', false)
    fireEvent.click(action())
    expect(screen.getByRole('region', { name: 'Rattacher la demande D2 à une affaire' })).toBeTruthy()

    // Deux demandes cochees : RIG v2 deplace la demande EN COURS, une seule a la fois.
    fireEvent.click(screen.getByRole('checkbox', { name: 'Cocher la demande D1' }))
    expect(action()).toHaveProperty('disabled', true)
  })

  it('dateCourte met une date ISO au format du greffe', () => {
    expect(dateCourte('2026-01-10T09:00:00')).toBe('10/01/2026')
    expect(dateCourte(null)).toBe('')
  })
})
