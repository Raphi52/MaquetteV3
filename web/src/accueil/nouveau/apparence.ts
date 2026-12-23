// CE QUE LA PAGE PORTE : le theme, la matiere des panneaux et le jeu d'icones, poses sur <html> par ThemeRig. Les dessins qui
// les suivent (objets de l'accueil, onglets, icones des vues, Commandes web) les lisent ici, ou qu'ils soient dans la page :
// l'accueil, la barre du haut et le menu n'ont pas de parent commun qui les connaisse.

import { useSyncExternalStore } from 'react'
import { habitDe } from './habits'

/** Previent quand le theme, les panneaux ou le jeu d'icones changent (useSyncExternalStore). */
export function suivreApparence(actualiser: () => void) {
  const suivi = new MutationObserver(actualiser)
  suivi.observe(document.documentElement, { attributeFilter: ['data-rig-theme', 'data-rig-panneaux', 'data-rig-icones'] })
  return () => suivi.disconnect()
}

export const themeAffiche = () => document.documentElement.dataset.rigTheme ?? 'clair'

/** L'habit du theme et des panneaux affiches : ses couleurs, et s'ils sont sombres. */
export function habitAffiche() {
  const { rigPanneaux } = document.documentElement.dataset
  return habitDe(themeAffiche(), rigPanneaux === 'clair' || rigPanneaux === 'sombre' || rigPanneaux === 'verre' ? rigPanneaux : 'theme')
}

/** Le code du jeu d'icones montre (jeux.ts) : celui que l'agent garde, ou celui que la souris essaie dans les reglages. */
export const jeuAffiche = () => document.documentElement.dataset.rigIcones ?? 'or'

const cle = () => [themeAffiche(), jeuAffiche(), habitAffiche().nuit ? 'nuit' : ''].join('|')

/** Le theme, le jeu d'icones et la nuit de la page, suivis ensemble par un seul abonnement. */
export function useApparence(): { theme: string, jeu: string, nuit: boolean } {
  const [theme, jeu, nuit] = useSyncExternalStore(suivreApparence, cle).split('|') as [string, string, string]
  return { theme, jeu, nuit: nuit !== '' }
}
