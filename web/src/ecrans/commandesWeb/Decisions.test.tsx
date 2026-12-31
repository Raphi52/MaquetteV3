import { afterEach, describe, expect, it, vi } from 'vitest'
import { cleanup, fireEvent, render, screen, within } from '@testing-library/react'
import type { NonOppositionCw, PanneauCw } from '../EcranCommandesWeb'
import { ConfirmationDecision, DecisionCertificat, type DecisionCw } from './Decisions'

afterEach(cleanup)

// Les refus et les reserves sont calcules par le serveur. Ici : l'ecran les montre dans ses blocs et remonte le bon geste.

const decision = (d: Partial<DecisionCw> = {}): DecisionCw => ({
  dateTravail: null, refus: null, reserve: null, confirmation: null, remplacement: null, pieces: [], projets: [], projet: '',
  etablissements: [], etablissement: '', publication: 'BODACC', oppositionPossible: false, ...d,
})
// Seuls les champs que ces deux composants lisent.
const panneau = (nonOpposition: Partial<NonOppositionCw> | null = null) => ({ reference: 'IG-1', nom: 'SCI DU PARC', nonOpposition, rapprochement: null }) as unknown as PanneauCw
const tup = { certificatDOpposition: false, sousTypes: [{ valeur: 'TransmissionUniverselle', coche: true }], controle: { derniereFormalite: '02/11/2026', delai: '12 jours', seuil: 30 } } as unknown as Partial<NonOppositionCw>

function controle(d: Partial<DecisionCw>, n: Partial<NonOppositionCw> | null = null) {
  const geste = vi.fn()
  const { container } = render(<DecisionCertificat p={panneau(n)} d={decision(d)} geste={geste} />)
  return { geste, container, bloc: within(screen.getByRole('region', { name: 'Contrôle de délivrance' })) }
}

describe('DecisionCertificat : le contrôle de délivrance', () => {
  it('un refus se dit seul, en alerte ; sans mesure, aucune rangée vide', () => {
    const { bloc, container } = controle({ refus: 'Aucune formalité enregistrée.' })
    expect(bloc.getByRole('alert').textContent).toBe('Aucune formalité enregistrée.')
    expect(bloc.queryByText('Délivrance possible')).toBeNull()
    expect(container.querySelector('.rig-tcw__mesures')).toBeNull()
    expect(container.querySelector('.rig-bloc > .rig-bloc__tete')).not.toBeNull()
  })

  it('une réserve n’est ni un refus ni un accord', () => {
    const { bloc } = controle({ reserve: 'Délai non écoulé.' })
    expect(bloc.getByText('Délai non écoulé.')).toBeTruthy()
    expect(bloc.queryByRole('alert')).toBeNull()
    expect(bloc.queryByText('Délivrance possible')).toBeNull()
  })

  it('sans refus ni réserve : délivrance possible, avec ses mesures et ses pièces', () => {
    const { bloc, geste } = controle({ dateTravail: '2026-12-30', pieces: [{ libelle: 'Certificat', exemplaires: 2, maquette: 'CNO.docx', lettre: false, avantImpression: true }] }, tup)
    for (const texte of ['Délivrance possible', '30/12/2026', '02/11/2026', '12 jours', '30 jours', 'Certificat × 2']) expect(bloc.getByText(texte)).toBeTruthy()
    fireEvent.click(bloc.getByRole('button', { name: 'Actualiser le contrôle' }))
    fireEvent.change(bloc.getByLabelText('Publication de la TUP'), { target: { value: 'JAL' } })
    expect(geste.mock.calls).toEqual([['Recontroler'], ['PublicationTup', 'JAL']])
  })

  it('le projet et l’établissement ne se demandent que s’il y en a plusieurs', () => {
    const projet = (cle: string) => ({ cle, code: 'FUS', dateEffet: null, numero: cle, dateFormalite: null })
    controle({ projets: [projet('1')], etablissements: [{ id: 1, type: 'SIÈGE' }] })
    expect(screen.queryAllByRole('combobox')).toEqual([])
    cleanup()
    const { bloc, geste } = controle({ projets: [projet('1'), projet('2')], etablissements: [{ id: 1, type: 'SIÈGE' }, { id: 7, type: 'SECONDAIRE' }] })
    fireEvent.change(bloc.getByLabelText('Projet de fusion ou scission'), { target: { value: '2' } })
    fireEvent.change(bloc.getByLabelText('Établissement pour la non-inscription au RCS'), { target: { value: '7' } })
    expect(geste.mock.calls).toEqual([['ProjetFusion', '2'], ['Etablissement', '7']])
  })
})

describe('ConfirmationDecision : délivrer malgré la réserve', () => {
  function ouvrir(d: Partial<DecisionCw> = {}) {
    const geste = vi.fn()
    render(<ConfirmationDecision p={panneau()} d={decision({ reserve: 'Délai non écoulé.', confirmation: 'jeton', ...d })} geste={geste} />)
    return { geste, fenetre: screen.getByRole('dialog', { name: 'Confirmer la délivrance' }) }
  }

  it('montre la réserve, et ce qui sera délivré seulement s’il y a une pièce', () => {
    const titres = (f: HTMLElement) => [...f.querySelectorAll('.rig-bloc__titre')].map((t) => t.textContent)
    expect(titres(ouvrir().fenetre)).toEqual(['La réserve'])
    cleanup()
    const { fenetre } = ouvrir({ remplacement: 'non-opposition' })
    expect(titres(fenetre)).toEqual(['La réserve', 'Ce qui sera délivré'])
    expect(within(fenetre).getByText(/Le certificat d’opposition remplace/)).toBeTruthy()
  })

  it('« Annuler » a le focus ; Tab va et vient entre les deux boutons', () => {
    const { fenetre } = ouvrir()
    const lu = () => document.activeElement?.textContent
    expect(lu()).toBe('Annuler')
    fireEvent.keyDown(fenetre, { key: 'Tab' }); expect(lu()).toBe('Confirmer la délivrance')
    fireEvent.keyDown(fenetre, { key: 'Tab' }); expect(lu()).toBe('Annuler')
  })

  it('Confirmer renvoie la confirmation reçue ; Échap, « Annuler » et le voile annulent, un clic dans la fenêtre non', () => {
    const { geste, fenetre } = ouvrir()
    fireEvent.click(fenetre)
    expect(geste).not.toHaveBeenCalled()
    fireEvent.click(within(fenetre).getByRole('button', { name: 'Confirmer la délivrance' }))
    fireEvent.keyDown(fenetre, { key: 'Escape' })
    fireEvent.click(within(fenetre).getByRole('button', { name: 'Annuler' }))
    fireEvent.click(fenetre.parentElement!)
    expect(geste.mock.calls).toEqual([['ConfirmerDecision', 'jeton'], ['AnnulerDecision'], ['AnnulerDecision'], ['AnnulerDecision']])
  })
})
