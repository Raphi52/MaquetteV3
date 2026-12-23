// L'HABIT DES REFERENCES (19/12/2026, plan-206476cf, lot 3) : la tache ouverte se deroule sous la pastille de l'entete du
// dossier, un panneau qui suit le reglage Panneaux (lot 2). En Clair et en Sombre, la portee re-declare les jetons de la charte
// DANS le panneau : l'or du theme (« var(--rig-or, #E8A317) ») et un jeton qui n'existait pas (--rig-texte-1 : le texte
// retombait sur celui herite) ne suivaient pas. Les regles de rig-accueil.css sont lues et jouees sur le vrai DOM. Le
// comportement de la tache : Visionneuse.test.tsx.

import { afterEach, describe, expect, it, vi } from 'vitest'
import { cleanup, fireEvent, render } from '@testing-library/react'
import { TacheDossier } from './Tache'
import { horsDuPanneau, jetonsDuPanneauCss, lireDepot, lireRegles } from '../test/feuille'
import { tache } from '../test/plan'
import type { GestePlan, TacheVue } from './types'

afterEach(cleanup)

const regles = lireRegles(lireDepot('wwwroot/rig-accueil.css'))
const permis = jetonsDuPanneauCss()

function dansLEntete(t: TacheVue) {
  const { container } = render(
    <div className="rig-vged"><div className="rig-vged__entete rig-panneau"><div className="rig-vged__defauts-liste">
      <TacheDossier tache={t} plan={vi.fn<GestePlan>()} />
    </div></div></div>)
  return container.querySelector('.rig-vged__defauts-liste')!
}

describe('Tache : l\'habit des references, dans les jetons du panneau', () => {
  const repetable = tache({
    complete: false, effets: tache().effets.map((e, i) => ({ ...e, cible: i === 0 })),
    lignes: { libelle: 'Dirigeant', titreAjout: 'Ajouter un dirigeant', retrait: true,
              lignes: [{ rang: 1, trous: 0, courante: false }, { rang: 2, trous: 3, courante: true }] },
    cases: [...tache().cases, { libelle: 'Nom de domaine', exige: false, rempli: false, valeur: '', titre: 'X.Y' }],
  })

  it.each([
    ['complete', tache()],
    ['repetable, une ligne courante, une case visee', repetable],
  ] as [string, TacheVue][])('%s : chaque couleur est un jeton du panneau, aucune n\'est ecrite en dur', (_nom, t) => {
    const liste = dansLEntete(t)
    expect(liste.querySelectorAll('.rig-tache__effet').length).toBeGreaterThan(2)
    expect(horsDuPanneau(liste, regles, permis)).toEqual([])
  })

  it('les etats lus sont bien rendus : ligne courante et complete, case visee et prouvee, etat complet', () => {
    const liste = dansLEntete(repetable)
    expect(liste.querySelector('.rig-tache__ligne--courante')).not.toBeNull()
    expect(liste.querySelector('.rig-tache__ligne--ok')).not.toBeNull()
    expect(liste.querySelector('.rig-tache__effet--cible')).not.toBeNull()
    expect(liste.querySelector('.rig-tache__effet--prouve .rig-tache__effet-preuve')).not.toBeNull()
    cleanup()
    expect(dansLEntete(tache()).querySelector('.rig-tache__etat--ok')).not.toBeNull()
  })

  it('jumeau : le titre dans un jeton qui n\'existe pas, ou l\'or et son repli, seraient vus ; l\'accent passe', () => {
    const liste = dansLEntete(repetable)
    const essai = (declarations: string) => horsDuPanneau(liste, [{ selecteur: '.rig-tache__titre', declarations }], permis)
    expect(essai('color: var(--rig-texte-1)')).toHaveLength(1)
    expect(essai('color: var(--rig-or, #E8A317)')).toHaveLength(1)
    expect(essai('color: var(--rig-accent)')).toEqual([])
  })
})

describe('Tache : une saisie commencee revient (plan-faba250a, lot 8)', () => {
  it('revenue, elle le dit et propose de repartir à vide ; neuve, rien de plus', () => {
    const plan = vi.fn<GestePlan>()
    const { container, rerender } = render(<TacheDossier tache={tache()} plan={plan} />)
    expect(container.querySelector('[role=status]')).toBeNull()
    rerender(<TacheDossier tache={tache({ reprise: 'Votre saisie du 22/12 à 14 h 05 est revenue.' })} plan={plan} />)
    fireEvent.click(container.querySelector('[role=status] button')!)
    expect(plan).toHaveBeenCalledWith('tacheRepartir')
  })
})
