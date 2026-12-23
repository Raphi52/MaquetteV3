// LE PROGRAMME FERME PUIS ROUVERT, POUR UN ECRAN SEUL (plan-faba250a, lots 4 et 5) : l'ecran est monte avec sa saisie, comme le fait le cadre
// (src/plan/Procedure.tsx) ; `ouvrir` une seconde fois le demonte, ne garde que le TEXTE depose a la base (src/brouillons.tsx, contenu) et le
// remonte avec. Rien d'autre ne passe d'une ouverture a l'autre : ce qui revient vient de la.
//
//   const poste = programme(<EcranRedaction />)
//   poste.ouvrir({ 'EcranRedaction.Decisions': … })   // saisir…
//   poste.ouvrir({ 'EcranRedaction.Decisions': … })   // … relire
//
// `monterAvecSaisie` est le meme, monte tout de suite sur un faux pont que le test a deja pose et garde d'une ouverture a l'autre.
// Le parcours par l'application entiere (onglets, bandeau, depots) : src/composants/SaisieGardee.test.tsx.

import type { ReactElement } from 'react'
import { cleanup, render } from '@testing-library/react'
import { oublierRepliCriteres } from '../composants/ListeModerne'
import { SaisieCourante, SaisieDeLEcran, montrerSaisie } from '../brouillons'
import { installerFauxPont } from './faux-pont'

export function programme(ecran: ReactElement) {
  let saisie = new SaisieDeLEcran()
  let quitter = () => {}
  let conteneur = document.body
  /** Ce qui est garde a cet instant ; null : aucune saisie a finir. */
  const garde = () => saisie.contenu() ?? null
  const poste = {
    garde,
    enCours: () => saisie.enCours(),
    /** Tout ce qui est commence est garde (rien d'ecarte : un fichier, un numero de carte). */
    entiere: () => saisie.entiere(),
    conteneur: () => conteneur,
    /** L'ecran dit-il que tous ses champs passent par useBrouillon ? */
    tenue: () => conteneur.querySelector('[data-saisie-tenue]') !== null,
    /** Le panneau de gauche, ou l'ecran saisit, est-il deplie ? */
    depliee: () => conteneur.querySelector('.rig-lm-criteres')?.getAttribute('aria-expanded') === 'true',
    /** `reponses` absentes : le faux pont deja pose reste. `relire` : ce que la base rend de ce qui etait garde, s'il n'est plus le meme (une
     *  saisie d'une version precedente). */
    ouvrir(reponses?: Parameters<typeof installerFauxPont>[0], relire: (contenu: string) => string = (c) => c) {
      const depose = garde()
      const contenu = depose === null ? null : relire(depose)
      quitter()
      cleanup()
      oublierRepliCriteres()   // le programme rouvert replie le panneau de gauche
      saisie = new SaisieDeLEcran(contenu === null ? undefined : { ecran: 'ecran', contexte: '', contenu, le: '2026-12-22T14:05:00' })
      quitter = montrerSaisie(saisie)
      const pont = reponses && installerFauxPont(reponses)
      const vue = render(<SaisieCourante.Provider value={saisie}>{ecran}</SaisieCourante.Provider>)
      conteneur = vue.container
      return { pont: pont!, ...vue }
    },
  }
  return poste
}

export function monterAvecSaisie(ecran: ReactElement) {
  const poste = programme(ecran)
  poste.ouvrir()
  return { ...poste, rouvrir: () => { poste.ouvrir() } }
}
