import { useState } from 'react'
import { afterEach, describe, expect, it, vi } from 'vitest'
import { cleanup, fireEvent, render, screen, within } from '@testing-library/react'
import { ConfirmationJarvitel, type ConfirmationJarvitel as Confirmation, type DecisionJarvitel, type DemandeEcriture } from './ConfirmationJarvitel'
import { installerFauxPont, retirerFauxPont } from '../test/faux-pont'

afterEach(() => { cleanup(); retirerFauxPont(); vi.useRealTimers() })

/** Heures LOCALES : la carte affiche l'heure du poste, quel que soit le fuseau de la machine de test. */
const A = (h: number, m: number) => new Date(2026, 11, 18, h, m).toISOString()

/** Ce que rend la carte de commandes-web-traiter (Pont/OutilsJarvitelCommandesWeb.cs) : 8 a valider, 2 a voir. */
const DEMANDE: DemandeEcriture = {
  id: '9f3a1c07d2e4b685',
  outil: 'commandes-web-traiter',
  description: 'Traite des commandes web comme l’automate.',
  resume: 'Valider 8 commande(s) web au nom de Jeanne Dupont ; 2 à voir, rien n’y est écrit.',
  lignes: [
    ...Array.from({ length: 8 }, (_, i) => `Je valide 2026-00${10 + i} (SARL Exemple ${i + 1}, commande ${3195400 + i}) sur le dossier 2026B00${490 + i} SARL Exemple ${i + 1} : Kbis ; envoi courrier.`),
    'À voir 2026-0042 (SARL Durand, commande 3195403) : Aucun débiteur trouvé',
    'À voir 2026-0043 (SAS Martin, commande 3195404) : Plusieurs dossiers possibles',
  ],
  depuis: A(10, 32),
  expire: A(10, 42),
}

/** La carte telle que la barre la tient : la decision prise remonte et revient en propriete. */
function Banc({ demande = DEMANDE, suivre }: { demande?: DemandeEcriture, suivre?: (id: string, d: DecisionJarvitel) => void }) {
  const [c, setC] = useState<Confirmation>({ demande, decision: { etat: 'attente' } })
  return <ConfirmationJarvitel confirmation={c} decidee={(id, decision) => { suivre?.(id, decision); setC(x => ({ ...x, decision })) }} />
}

describe('ConfirmationJarvitel (la carte Confirmer / Refuser d’une écriture de Jarvitel)', () => {
  it('montre le résumé, une ligne par commande à valider, puis « À voir : 2 » et ses lignes, et l’échéance', () => {
    installerFauxPont({})
    render(<Banc />)
    const carte = screen.getByRole('region', { name: 'Jarvitel demande votre accord' })
    expect(within(carte).getByText('À confirmer')).toBeTruthy()
    expect(within(carte).getByText(DEMANDE.resume)).toBeTruthy()
    const ecrites = within(within(carte).getByRole('list', { name: 'Ce qui sera écrit' })).getAllByRole('listitem')
    expect(ecrites.map(li => li.textContent)).toEqual(DEMANDE.lignes.slice(0, 8))
    expect(within(carte).getByText('À voir : 2')).toBeTruthy()
    const aVoir = within(within(carte).getByRole('list', { name: 'À voir, rien n’y est écrit' })).getAllByRole('listitem')
    expect(aVoir.map(li => li.textContent)).toEqual([
      '2026-0042 (SARL Durand, commande 3195403) : Aucun débiteur trouvé',
      '2026-0043 (SAS Martin, commande 3195404) : Plusieurs dossiers possibles',
    ])
    expect(carte.textContent).toContain('Sans réponse avant 10:42, rien n’est écrit.')
    expect(within(carte).getByRole('button', { name: 'Confirmer' })).toBeTruthy()
    expect(within(carte).getByRole('button', { name: 'Refuser' })).toBeTruthy()
  })

  it('« Confirmer » appelle PorteJarvitel.Decider(id, true) ; la carte reste, « Confirmé à 10:42 », sans boutons', async () => {
    vi.useFakeTimers({ toFake: ['Date'] })
    vi.setSystemTime(new Date(2026, 11, 18, 10, 42, 7))
    const pont = installerFauxPont({ 'PorteJarvitel.Decider': () => true })
    const suivre = vi.fn()
    render(<Banc suivre={suivre} />)
    fireEvent.click(screen.getByRole('button', { name: 'Confirmer' }))
    expect((await screen.findByRole('status')).textContent).toBe('Confirmé à 10:42')
    expect(pont.appels.mock.calls).toEqual([['PorteJarvitel.Decider', DEMANDE.id, true]])
    expect(suivre).toHaveBeenCalledWith(DEMANDE.id, { etat: 'confirme', a: new Date(2026, 11, 18, 10, 42, 7).toISOString() })
    expect(screen.queryByRole('button')).toBeNull()
    expect(screen.getByText(DEMANDE.resume)).toBeTruthy()
  })

  it('« Refuser » appelle PorteJarvitel.Decider(id, false) ; la carte dit « Refusé », rien n’est écrit', async () => {
    const pont = installerFauxPont({ 'PorteJarvitel.Decider': () => true })
    render(<Banc />)
    fireEvent.click(screen.getByRole('button', { name: 'Refuser' }))
    expect((await screen.findByRole('status')).textContent).toBe('Refusé : rien n’a été écrit.')
    expect(pont.appels.mock.calls).toEqual([['PorteJarvitel.Decider', DEMANDE.id, false]])
    expect(screen.queryByRole('button')).toBeNull()
  })

  it('une demande qui n’attendait plus (délai passé) : la carte le dit, rien n’a été écrit', async () => {
    installerFauxPont({ 'PorteJarvitel.Decider': () => false })
    render(<Banc />)
    fireEvent.click(screen.getByRole('button', { name: 'Confirmer' }))
    expect((await screen.findByRole('status')).textContent).toBe('Sans réponse à temps : rien n’a été écrit.')
  })

  it('une réponse qui n’est pas partie : la carte le dit et garde ses boutons pour réessayer', async () => {
    let n = 0
    const pont = installerFauxPont({ 'PorteJarvitel.Decider': () => { if (++n === 1) throw new Error('pont coupé'); return true } })
    render(<Banc />)
    fireEvent.click(screen.getByRole('button', { name: 'Confirmer' }))
    expect((await screen.findByRole('alert')).textContent).toBe('Votre réponse n’est pas partie. Réessayez.')
    fireEvent.click(screen.getByRole('button', { name: 'Confirmer' }))
    expect((await screen.findByRole('status')).textContent).toMatch(/^Confirmé à \d\d:\d\d$/)
    expect(pont.appels.mock.calls).toEqual([['PorteJarvitel.Decider', DEMANDE.id, true], ['PorteJarvitel.Decider', DEMANDE.id, true]])
  })

  // Parcours du lot 4 (18/12/2026) : « traite les commandes web du jour » prépare tout le stock à traiter de la copie de dev,
  // 3 à valider et 151 « À voir » ; les boutons venaient sous les 151 lignes, hors de la barre, et l'agent ne les voyait pas.
  it('beaucoup de lignes « À voir » : les boutons viennent avant elles, et le groupe est replié', () => {
    installerFauxPont({})
    const aVoir = Array.from({ length: 151 }, (_, i) => `À voir 60924-X${i} (DEBITEUR ${i}, commande ${100 + i}) : Aucun débiteur trouvé`)
    render(<Banc demande={{ ...DEMANDE, lignes: [...DEMANDE.lignes.slice(0, 3), ...aVoir] }} />)
    const confirmer = screen.getByRole('button', { name: 'Confirmer' })
    const liste = screen.getByRole('list', { name: 'À voir, rien n’y est écrit' })
    expect(confirmer.compareDocumentPosition(liste) & Node.DOCUMENT_POSITION_FOLLOWING).toBeTruthy()
    const groupe = screen.getByText('À voir : 151').closest('details')
    expect(groupe).not.toBeNull()
    expect(groupe!.open).toBe(false)
    expect(within(liste).getAllByRole('listitem')).toHaveLength(151)
  })

  it('peu de lignes « À voir » : le groupe est ouvert', () => {
    installerFauxPont({})
    render(<Banc />)
    expect(screen.getByText('À voir : 2').closest('details')!.open).toBe(true)
  })

  it('sans ligne « À voir », pas de groupe « À voir »', () => {
    installerFauxPont({})
    render(<Banc demande={{ ...DEMANDE, resume: 'Mettre en attente la commande 3195403', lignes: ['Motif : pièce manquante'] }} />)
    expect(screen.queryByText(/^À voir/)).toBeNull()
    expect(screen.getByRole('listitem').textContent).toBe('Motif : pièce manquante')
  })
})
