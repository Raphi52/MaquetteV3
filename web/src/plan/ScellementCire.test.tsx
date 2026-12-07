import { afterEach, describe, expect, it, vi } from 'vitest'
import { act, cleanup, fireEvent, render } from '@testing-library/react'
import { Visionneuse } from './Visionneuse'
import { DELAI_ENTREE_MS, DELAI_GLISSE_MS, DELAI_POSE_MS, DELAI_SUIVANT_MS } from './ScellementCire'
import { dossier, etapes } from '../test/plan'
import type { DossierVue, GestePlan, RecapVue } from './types'

afterEach(() => {
  cleanup()
  vi.useRealTimers()
})

const recapPret: RecapVue = {
  valide: false,
  nombre: 0,
  titre: 'Rien ne bloque la validation',
  aManquer: 0,
  refusees: 0,
  groupes: [],
}

const recapValide: RecapVue = {
  valide: true,
  nombre: 0,
  titre: '',
  aManquer: 0,
  refusees: 0,
  groupes: [],
}

function dossierPret(partiel: Partial<DossierVue> = {}): DossierVue {
  return dossier({
    numero: '2025B01266',
    objet: 'Immatriculation - SHOP MARKET',
    bandeau: null,
    etapes: etapes({ recap: recapPret }),
    scellement: {
      valides: 12,
      greffe: '3801',
      suivant: { numero: '004176', objet: 'Modification - SCI DU PARC', siren: '812 445 901' },
    },
    ...partiel,
  })
}

describe('Scellement de cire & pile qui glisse (tour 3 proposition 1)', () => {
  it('au clic sur Valider : envoie valider, pose la flaque + le poincon grave du greffe, roule le compteur 12->13 puis enchaine sur le suivant', () => {
    vi.useFakeTimers()
    const plan = vi.fn<GestePlan>()
    const d1 = dossierPret()
    const { container, rerender } = render(
      <Visionneuse dossier={d1} pagination={0} defilement={null} defilementJoue={{ current: 0 }} plan={plan} />,
    )

    // Avant clic : compteur present dans l'entete (12 valides), aucun sceau a l'ecran.
    const compteurAvant = container.querySelector('.rig-sceau-compteur')!
    expect(compteurAvant.textContent).toContain('12')
    expect(compteurAvant.textContent).toContain('validés')
    expect(container.querySelector('.rig-sceau-zone')).toBeNull()

    // Clic sur « Valider le dossier ».
    const valider = container.querySelector('.rig-guide__valider') as HTMLButtonElement
    expect(valider.disabled).toBe(false)
    fireEvent.click(valider)

    // Le geste C# « valider » part aussitot ; la barre noire de scellement et le sceau 2 temps apparaissent.
    expect(plan).toHaveBeenCalledWith('valider')
    expect(container.querySelector('.rig-vged')!.className).toContain('rig-vged--scelle-frappe')
    const barre = container.querySelector('.rig-sceau-barre')!
    expect(barre.className).toContain('rig-sceau-barre--frappe')
    expect(barre.textContent).toContain('DOSSIER 2025B01266')
    expect(barre.textContent).toContain('Immatriculation - SHOP MARKET')
    expect(barre.textContent).toContain('GREFFE 3801')
    expect(container.querySelector('.rig-sceau-flaque')).not.toBeNull()
    expect(container.querySelector('.rig-sceau-poincon')!.textContent).toContain('VALIDÉ')
    expect(container.querySelector('.rig-sceau-poincon')!.textContent).toContain('GREFFE 3801')
    expect(container.querySelector('.rig-sceau-compteur--pop')).not.toBeNull()
    expect(container.querySelector('.rig-sceau-compteur__col')!.textContent).toBe('23')

    // La carte du dossier suivant attend derriere le corps, puis monte au glissement.
    expect(container.querySelector('.rig-sceau-pile')!.textContent).toContain('004176')
    act(() => { vi.advanceTimersByTime(DELAI_GLISSE_MS) })
    expect(container.querySelector('.rig-vged')!.className).toContain('rig-vged--scelle-glisse')
    expect(container.querySelector('.rig-sceau-barre--glisse')).not.toBeNull()
    expect(container.querySelector('.rig-sceau-pile--monte')).not.toBeNull()

    // A la fin du glissement, l'enchainement demande le dossier suivant au C#.
    act(() => { vi.advanceTimersByTime(DELAI_SUIVANT_MS - DELAI_GLISSE_MS) })
    expect(plan).toHaveBeenCalledWith('dossierSuivant', '004176')

    // Le C# renvoie le dossier 004176 : entree depuis la pile, puis retour au repos.
    const d2 = dossierPret({
      numero: '004176',
      objet: 'Modification - SCI DU PARC',
      scellement: { valides: 13, greffe: '3801', suivant: null },
    })
    rerender(<Visionneuse dossier={d2} pagination={1} defilement={null} defilementJoue={{ current: 0 }} plan={plan} />)
    expect(container.querySelector('.rig-vged')!.className).toContain('rig-vged--scelle-entree')
    expect(container.querySelector('.rig-sceau-zone')).toBeNull()
    act(() => { vi.advanceTimersByTime(DELAI_ENTREE_MS) })
    expect(container.querySelector('.rig-vged')!.className).toBe('rig-vged')
    expect(container.querySelector('.rig-sceau-compteur')!.textContent).toContain('13')
  })

  it('sans dossier suivant : le sceau reste pose sur le dossier et disparait si on rouvre la saisie', () => {
    vi.useFakeTimers()
    const plan = vi.fn<GestePlan>()
    const d = dossierPret({
      scellement: { valides: 0, greffe: '8001', suivant: null },
    })
    const { container, rerender } = render(
      <Visionneuse dossier={d} pagination={0} defilement={null} defilementJoue={{ current: 0 }} plan={plan} />,
    )

    // A 0 valide au repos, pas de pastille dans l'entete.
    expect(container.querySelector('.rig-sceau-compteur')).toBeNull()

    fireEvent.click(container.querySelector('.rig-guide__valider')!)
    expect(container.querySelector('.rig-sceau-compteur')!.textContent).toContain('validé')

    // Le C# confirme la validation ; pas de glissement faute de suivant -> le sceau reste pose.
    const valide = dossierPret({
      etapes: etapes({ recap: recapValide }),
      scellement: { valides: 1, greffe: '8001', suivant: null },
    })
    rerender(<Visionneuse dossier={valide} pagination={0} defilement={null} defilementJoue={{ current: 0 }} plan={plan} />)
    act(() => { vi.advanceTimersByTime(DELAI_POSE_MS + 600) })
    expect(plan).not.toHaveBeenCalledWith('dossierSuivant', expect.anything())
    expect(container.querySelector('.rig-sceau-zone--pose')).not.toBeNull()
    expect(container.querySelector('.rig-sceau-barre--pose')).not.toBeNull()

    // « Rouvrir la saisie » retire aussitot le sceau et sa barre.
    rerender(<Visionneuse dossier={d} pagination={0} defilement={null} defilementJoue={{ current: 0 }} plan={plan} />)
    expect(container.querySelector('.rig-sceau-zone')).toBeNull()
    expect(container.querySelector('.rig-sceau-barre')).toBeNull()
  })

  it('Echap pendant la frappe annule le glissement automatique et garde l utilisateur sur le dossier scelle', () => {
    vi.useFakeTimers()
    const plan = vi.fn<GestePlan>()
    const { container } = render(
      <Visionneuse dossier={dossierPret()} pagination={0} defilement={null} defilementJoue={{ current: 0 }} plan={plan} />,
    )

    fireEvent.click(container.querySelector('.rig-guide__valider')!)
    fireEvent.keyDown(window, { key: 'Escape' })
    act(() => { vi.advanceTimersByTime(DELAI_SUIVANT_MS + 200) })

    expect(plan).not.toHaveBeenCalledWith('dossierSuivant', expect.anything())
    expect(container.querySelector('.rig-sceau-zone--pose')).not.toBeNull()
  })
})
