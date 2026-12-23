import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'
import { cleanup, fireEvent, render, screen } from '@testing-library/react'
import { Procedure } from './Procedure'
import { Visionneuse } from './Visionneuse'
import { actionsRcs, dossier, proc } from '../test/plan'
import { contexteDossier } from '../test/dossier'
import type { DossierVue, GestePlan } from './types'

// LES ACTIONS DU DOSSIER que la page joue elle-meme (la copie, son avis), et la puce « ← Dossier » de l'ecran qu'une action ouvre. Ce qui est
// disponible par type d'affaire est decide par le C# (tests/PlanTravailCheck le joue) ; leurs boutons sont ceux du ruban (Ruban.test.tsx).

const ecrireDansPressePapiers = vi.fn<(texte: string) => Promise<void>>()

beforeEach(() => {
  ecrireDansPressePapiers.mockReset().mockResolvedValue(undefined)
  Object.defineProperty(navigator, 'clipboard', { value: { writeText: ecrireDansPressePapiers }, configurable: true })
})
afterEach(cleanup)

describe('Visionneuse : le numero et le SIREN se copient', () => {
  function rendreVisionneuse(d: DossierVue) {
    const plan = vi.fn<GestePlan>()
    const r = render(<Visionneuse dossier={d} pagination={0} defilement={null} defilementJoue={{ current: 0 }} plan={plan} />)
    return { ...r, plan }
  }

  it('la copie depuis le ruban passe par le presse-papiers et un avis bref suit les puces', async () => {
    const { container, plan } = rendreVisionneuse(dossier({ actions: actionsRcs() }))
    // Sans mise en page, chaque groupe n'a qu'un grand bouton : le SIREN est sous « Suivre +3 ».
    fireEvent.click(screen.getByRole('menuitem', { name: 'Copier le SIREN S', hidden: true }))
    expect(ecrireDansPressePapiers).toHaveBeenCalledWith('812 445 901')
    expect((await screen.findByRole('status')).textContent).toBe('SIREN copie')
    expect(container.querySelector('.rig-vged__puces > .rig-vged__copie')).not.toBeNull()
    // « etapeVisible » part des que la zone des etapes est montee (Visionneuse.test.tsx) : rien d'autre.
    expect(plan.mock.calls.filter(([nom]) => nom !== 'etapeVisible')).toEqual([])
  })

  it('un clic sur le numero ou sur la puce SIREN les copie ; les autres puces ne copient rien', async () => {
    const { container } = rendreVisionneuse(dossier())
    fireEvent.click(container.querySelector('.rig-vged__titre > .rig-vged__numero')!)
    expect(ecrireDansPressePapiers).toHaveBeenLastCalledWith('004176')
    expect((await screen.findByRole('status')).textContent).toBe('n° copie')
    const puces = container.querySelectorAll('.rig-vged__puces > .rig-vged__puce')
    expect(puces[0]!.tagName).toBe('BUTTON')
    expect(puces[0]!.getAttribute('title')).toBe('Copier le SIREN')
    expect(puces[1]!.tagName).toBe('SPAN')
    fireEvent.click(puces[0]!)
    expect(ecrireDansPressePapiers).toHaveBeenLastCalledWith('812 445 901')
    expect(ecrireDansPressePapiers).toHaveBeenCalledTimes(2)
  })

  it('un presse-papiers refuse le dit, au lieu d\'annoncer une copie', async () => {
    ecrireDansPressePapiers.mockRejectedValue(new Error('refuse'))
    const { container } = rendreVisionneuse(dossier())
    fireEvent.click(container.querySelector('.rig-vged__titre > .rig-vged__numero')!)
    expect((await screen.findByRole('status')).textContent).toBe('Copie impossible')
  })
})

describe('Procedure : l\'ecran ouvert depuis une affaire porte la puce « ← Dossier »', () => {
  it('la puce nomme l\'affaire et y ramene', () => {
    const plan = vi.fn<GestePlan>()
    const p = proc()
    p.ecran = { ...p.ecran, dossier: { numero: '004176', siren: '812 445 901', objet: 'Modification - SCI DU PARC', type: 'RCS', nom: 'SCI DU PARC' } }
    const { container } = render(<Procedure proc={p} plan={plan} />)
    const puce = container.querySelector('.rig-proc > .rig-proc__dossier > button')!
    expect(container.querySelector('.rig-proc')!.firstElementChild!.className).toBe('rig-proc__dossier')
    expect(puce.textContent).toBe('Dossier 004176 SCI DU PARC')
    fireEvent.click(puce)
    expect(plan.mock.calls).toEqual([['retourDossier']])
  })

  it('dans la fenetre d\'un onglet sorti, la puce nomme l\'affaire sans y ramener', () => {
    const p = proc()
    const { container } = render(<Procedure proc={{ ...p, ecran: { ...p.ecran, dossier: contexteDossier({ sortie: true }) } }} plan={vi.fn<GestePlan>()} />)
    expect(container.querySelector('.rig-proc__dossier')!.textContent).toBe('Dossier 004176 SCI DU PARC')
    expect(container.querySelector('.rig-proc__dossier button')).toBeNull()
  })

  it('un ecran ouvert d\'ailleurs n\'a pas de puce', () => {
    const { container } = render(<Procedure proc={proc()} plan={vi.fn<GestePlan>()} />)
    expect(container.querySelector('.rig-proc__dossier')).toBeNull()
  })
})
