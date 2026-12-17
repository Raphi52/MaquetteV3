// LES CANAUX D'ENVOI DES EDITIONS, partages par le tableau du panneau (Editions.tsx) et ses enveloppes (enveloppes/) : leurs noms et
// leurs icones, ce qu'une ligne en coche, les trois modes de l'impression, et la forme du nom d'un destinataire.

import type { ReactNode } from 'react'
import type { LigneEdition, ModeEnvoi } from './types'

/** Un canal d'envoi : son code pour le C#, son nom de colonne, le mot gris d'un champ vide. */
export type CodeCanal = 'imp' | 'cof' | 'mel' | 'trib'
export interface Canal { code: CodeCanal, nom: string, mot: string, icone: ReactNode }

export const trait = { fill: 'none', stroke: 'currentColor', strokeWidth: 1.7, strokeLinecap: 'round', strokeLinejoin: 'round' } as const
const icone = (chemins: ReactNode) => <svg className="rig-editions__icone" viewBox="0 0 24 24" aria-hidden="true" {...trait}>{chemins}</svg>

export const CANAUX: readonly Canal[] = [
  { code: 'imp', nom: 'Impression', mot: 'impression',
    icone: icone(<><path d="M7 9V4h10v5"></path><rect x="3.5" y="9" width="17" height="8" rx="2"></rect><path d="M7.5 14h9v6h-9z"></path></>) },
  { code: 'cof', nom: 'Coffre-fort', mot: 'coffre',
    icone: icone(<><rect x="3.5" y="4" width="17" height="16" rx="2.5"></rect><circle cx="12" cy="12" r="3.5"></circle><path d="M12 8.5v1.2M12 14.3v1.2M8.5 12h1.2M14.3 12h1.2"></path></>) },
  { code: 'mel', nom: 'Courriel', mot: 'courriel',
    icone: icone(<><rect x="3.5" y="5.5" width="17" height="13" rx="2"></rect><path d="M4 7.5l8 5.5 8-5.5"></path></>) },
  { code: 'trib', nom: 'Tribunal digital', mot: 'tribunal',
    icone: icone(<><path d="M3.5 9.5h17L12 4z"></path><path d="M6 10v7M10 10v7M14 10v7M18 10v7M3.5 19.5h17"></path></>) },
]

/** Les trois crans de l'Impression qui part ; le mode absent d'une edition est « simple » (masque DMNED_MODE_ENVOI de RIG v2). */
export const MODES: readonly { code: ModeEnvoi, nom: string, titre: string }[] = [
  { code: 'simple', nom: 'Simple', titre: 'Lettre simple' },
  { code: 'lr', nom: 'LR', titre: 'Lettre recommandée' },
  { code: 'lrar', nom: 'LRAR', titre: 'Lettre recommandée avec accusé de réception' },
]

/** « Nom (Qualité) », la forme des destinataires de RIG v2 : le nom, puis sa qualite dessous ; sans parenthese finale, le nom seul. */
export function nomEtQualite(destinataire: string): [nom: string, qualite: string | null] {
  const m = /^(.*\S)\s*\(([^()]+)\)\s*$/.exec(destinataire)
  return m ? [m[1]!, m[2]!.trim()] : [destinataire, null]
}

/** « Pas de tribunal » est le choix « aucun » de la liste de RIG v2 (OPE_DESTINATAIRE) : le champ
 *  le montre vide, avec son mot gris, comme un canal qu'on n'utilise pas. */
const AUCUN_TRIBUNAL = 'Pas de tribunal'

/** Ce qu'un canal d'une edition coche, et ce qu'il vise. */
export function etatCanal(e: LigneEdition, code: CodeCanal): { coche: boolean, valeur: string } {
  switch (code) {
    case 'imp': return { coche: e.imprimer, valeur: e.imprimante }
    case 'cof': return { coche: e.coffreFort, valeur: e.detail?.coffreFort ?? '' }
    case 'mel': return { coche: e.envoiParMail, valeur: e.detail?.courriel ?? '' }
    case 'trib': {
      const v = e.detail?.tribunalDigital ?? ''
      return { coche: e.tribunalDigital, valeur: v === AUCUN_TRIBUNAL ? '' : v }
    }
  }
}
