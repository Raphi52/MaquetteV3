// UN ECRAN COMMENCE, LE PROGRAMME FERME, L'ECRAN ROUVERT (plan « les saisies commencees survivent a la fermeture », lot 4, 22/12/2026).
// L'ecran est monte SEUL, avec la saisie que la page lui donne d'ordinaire (src/plan/Procedure.tsx). `rouvrir` le demonte et en monte un
// neuf : seul le texte garde passe de l'un a l'autre, comme par la base. Le parcours entier est dans composants/SaisieGardee.test.tsx.

import type { ReactElement } from 'react'
import { render } from '@testing-library/react'
import { oublierRepliCriteres } from '../composants/ListeModerne'
import { SaisieCourante, SaisieDeLEcran, montrerSaisie } from '../brouillons'

export function monterAvecSaisie(ecran: ReactElement) {
  const monter = (garde: string | null) => {
    const saisie = new SaisieDeLEcran(garde === null ? undefined : { ecran: '', contexte: '', contenu: garde, le: '2026-12-22T14:05:00' })
    return { saisie, cacher: montrerSaisie(saisie), vue: render(<SaisieCourante.Provider value={saisie}>{ecran}</SaisieCourante.Provider>) }
  }
  let page = monter(null)
  const garde = () => page.saisie.contenu() ?? null
  return {
    /** Ce qui partirait en base ; null : rien a garder. */
    garde,
    enCours: () => page.saisie.enCours(),
    /** L'ecran dit-il que tous ses champs passent par useBrouillon ? */
    tenue: () => page.vue.container.querySelector('[data-saisie-tenue]') !== null,
    /** Le panneau de gauche, ou l'ecran saisit, est-il deplie ? */
    depliee: () => page.vue.container.querySelector('.rig-lm-criteres')?.getAttribute('aria-expanded') === 'true',
    conteneur: () => page.vue.container,
    rouvrir: () => {
      const gardee = garde()
      page.cacher()
      page.vue.unmount()
      oublierRepliCriteres()   // le programme rouvert replie le panneau de gauche
      page = monter(gardee)
    },
  }
}
