import { afterEach, describe, expect, it, vi } from 'vitest'
import { cleanup, fireEvent, render, screen } from '@testing-library/react'
import { BarreJarvitel } from './BarreJarvitel'
import type { ContexteSignalement } from './SignalementDefaut'
import type { GesteIle } from '../accueil/types'
import { installerFauxPont, retirerFauxPont } from '../test/faux-pont'

afterEach(() => { cleanup(); retirerFauxPont() })

function contexte(partiel: Partial<ContexteSignalement> = {}): ContexteSignalement {
  return {
    mode: 'serveur', ecran: 'Factures', codeEcran: 'PROC_FACTURE', codeGreffe: '4302', greffe: 'Le Puy (4302)',
    agent: 'Jeanne Dupont', version: '2026.1.0', heure: '14/12/2026 09:00', derniereErreur: null, ...partiel,
  }
}

function rendre() {
  const geste = vi.fn<(g: GesteIle) => void>()
  const r = render(<BarreJarvitel ecran={{ nom: 'Factures', code: 'PROC_FACTURE' }} geste={geste} />)
  const saisie = screen.getByRole('textbox', { name: 'Écrire à Jarvitel' }) as HTMLInputElement
  const ecrire = (texte: string) => {
    fireEvent.change(saisie, { target: { value: texte } })
    fireEvent.submit(saisie.form!)
  }
  return { ...r, geste, saisie, ecrire }
}

describe('BarreJarvitel (Jarvitel au-dessus des onglets)', () => {
  it('un champ toujours visible, qui nomme l\'ecran ouvert ; rien ne s\'ouvre ni ne part tant qu\'on n\'ecrit pas', () => {
    const pont = installerFauxPont({})
    const { saisie } = rendre()
    expect(saisie.placeholder).toBe('Un problème sur « Factures » ? Décrivez-le à Jarvitel…')
    expect(saisie.maxLength).toBe(1000)
    expect((screen.getByRole('button', { name: 'Demander à Jarvitel' }) as HTMLButtonElement).disabled).toBe(true)
    fireEvent.submit(saisie.form!)
    expect(screen.queryByRole('dialog')).toBeNull()
    expect(pont.appels).not.toHaveBeenCalled()
  })

  it('un appui hors du champ deplace la fenetre ; dans le champ, l\'echange ou le bouton, il ne la deplace pas', () => {
    installerFauxPont({ 'EcranSignalement.Preparer': () => contexte({ mode: 'demo' }) })
    const { container, geste, saisie } = rendre()
    fireEvent.mouseDown(container.querySelector('.rig-jarvitel')!)
    expect(geste.mock.calls.map(([g]) => g)).toEqual([{ nom: 'deplacer', valeur: null }])
    geste.mockClear()
    fireEvent.mouseDown(saisie)
    fireEvent.mouseDown(screen.getByRole('button', { name: 'Jarvitel' }))
    fireEvent.click(screen.getByRole('button', { name: 'Jarvitel' }))
    fireEvent.mouseDown(screen.getByRole('dialog', { name: 'Jarvitel' }))
    expect(geste).not.toHaveBeenCalled()
  })

  it('hors pilote, Entree ouvre l\'aide locale juste dessous, sans voile, avec la phrase comme premier message', async () => {
    const pont = installerFauxPont({ 'EcranSignalement.Preparer': () => contexte() })
    const { container, saisie, ecrire } = rendre()
    ecrire('  Le total est faux.  ')
    expect(saisie.value).toBe('')
    const echange = screen.getByRole('dialog', { name: 'Jarvitel' })
    expect(echange.getAttribute('aria-modal')).toBeNull()
    expect(container.querySelector('.rig-voile')).toBeNull()
    expect(echange.closest('.rig-jarvitel__zone')).not.toBeNull()
    const log = await screen.findByRole('log', { name: 'Échange avec Jarvitel' })
    expect(log.textContent).toContain('Le total est faux.')
    expect(log.textContent).toContain('Quelle action a déclenché le problème ?')
    expect(pont.appels).toHaveBeenCalledWith('EcranSignalement.Preparer', 'Factures', 'PROC_FACTURE')
    expect(pont.appels.mock.calls.map(([nom]) => nom)).not.toContain('EcranSignalement.Envoyer')
  })

  it('pilote connecte : la phrase de la barre part des Entree, une seule fois, et l\'echange montre son suivi', async () => {
    const c = contexte({ jarvitel: true })
    let envoye = false
    const pont = installerFauxPont({
      'EcranSignalement.Preparer': () => c,
      'EcranSignalement.Envoyer': () => { envoye = true; return { envoye: true, suivi: 'JRVT-0001', message: 'Reçu.', contexte: c } },
      'FilJarvitel.MesEchanges': () => envoye ? [{ suivi: 'JRVT-0001', revision: 1, etat: 'Analyse', messages: [
        { instant: '2026-12-14T09:00:00Z', source: 'Declarant', texte: 'Le total est faux.' },
        { instant: '2026-12-14T09:01:00Z', source: 'Jarvitel', texte: 'Je reproduis le calcul.' },
      ] }] : [],
    })
    const { ecrire } = rendre()
    ecrire('Le total est faux.')
    expect((await screen.findByRole('log', { name: 'Échange avec Jarvitel' })).textContent).toContain('Je reproduis le calcul.')
    expect(screen.getByLabelText('Identifiant de suivi').textContent).toBe('JRVT-0001')
    expect(pont.appels.mock.calls.filter(([nom]) => nom === 'EcranSignalement.Envoyer'))
      .toEqual([['EcranSignalement.Envoyer', { phrase: 'Le total est faux.', ecran: 'Factures', codeEcran: 'PROC_FACTURE' }]])
  })

  it('le bouton « Jarvitel » ouvre puis referme les echanges ; Echap et « Fermer » les referment aussi', async () => {
    installerFauxPont({ 'EcranSignalement.Preparer': () => contexte({ mode: 'demo' }) })
    rendre()
    const bouton = screen.getByRole('button', { name: 'Jarvitel' })
    expect(bouton.getAttribute('aria-expanded')).toBe('false')
    fireEvent.click(bouton)
    expect(bouton.getAttribute('aria-expanded')).toBe('true')
    await screen.findByRole('textbox', { name: 'Message à Jarvitel' })
    fireEvent.click(bouton)
    expect(screen.queryByRole('dialog')).toBeNull()
    fireEvent.click(bouton)
    await screen.findByRole('textbox', { name: 'Message à Jarvitel' })
    fireEvent.keyDown(document, { key: 'Escape' })
    expect(screen.queryByRole('dialog')).toBeNull()
    fireEvent.click(bouton)
    await screen.findByRole('textbox', { name: 'Message à Jarvitel' })
    fireEvent.click(screen.getByRole('button', { name: 'Fermer' }))
    expect(screen.queryByRole('dialog')).toBeNull()
  })
})
