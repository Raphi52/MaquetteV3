// LE PROGRAMME FERME PUIS ROUVERT, POUR UN ECRAN SEUL (plan-faba250a, lot 5) : l'ecran est monte avec sa saisie, comme le fait le cadre
// (src/plan/Procedure.tsx) ; `ouvrir` une seconde fois le demonte, ne garde que le TEXTE depose a la base (src/brouillons.tsx, contenu) et le
// remonte avec. Rien d'autre ne passe d'une ouverture a l'autre : ce qui revient vient de la.
//
//   const poste = programme(<EcranRedaction />)
//   poste.ouvrir({ 'EcranRedaction.Decisions': … })   // saisir…
//   poste.ouvrir({ 'EcranRedaction.Decisions': … })   // … relire
//
// Le parcours par l'application entiere (onglets, bandeau, depots) : src/composants/SaisieGardee.test.tsx.

import type { ReactElement, SyntheticEvent } from 'react'
import { cleanup, render } from '@testing-library/react'
import { SaisieCourante, SaisieDeLEcran, montrerSaisie } from '../brouillons'
import { installerFauxPont } from './faux-pont'

export function programme(ecran: ReactElement) {
  let saisie = new SaisieDeLEcran()
  let quitter = () => {}
  /** Ce qui est garde a cet instant ; null : aucune saisie a finir. */
  const garde = () => saisie.contenu() ?? null
  return {
    garde,
    /** Tout ce qui est commence est garde (ni champ suivi par la page, ni brouillon hors garde). */
    entiere: () => saisie.entiere(),
    /** `relire` : ce que la base rend de ce qui etait garde, s'il n'est plus le meme (une saisie d'une version precedente). */
    ouvrir(reponses: Parameters<typeof installerFauxPont>[0], relire: (contenu: string) => string = (c) => c) {
      const depose = garde()
      const contenu = depose === null ? null : relire(depose)
      quitter()
      cleanup()
      saisie = new SaisieDeLEcran(contenu === null ? undefined : { ecran: 'ecran', contexte: '', contenu, le: '2026-12-22T14:05:00' })
      quitter = montrerSaisie(saisie)
      const pont = installerFauxPont(reponses)
      // Le cadre suit les frappes que l'ecran ne tient pas : un champ non converti se verrait dans `entiere`.
      const suivre = (e: SyntheticEvent) => { if (e.target instanceof Element) saisie.saisir(e.target) }
      return { pont, ...render(<div onChange={suivre} onInput={suivre}><SaisieCourante.Provider value={saisie}>{ecran}</SaisieCourante.Provider></div>) }
    },
  }
}
