// LES CANAUX D'ENVOI DES EDITIONS, partages par le tableau du panneau (Editions.tsx) et ses enveloppes (enveloppes/) : leurs noms et
// leurs icones, ce qu'une ligne en coche, les trois modes de l'impression, et la forme du nom d'un destinataire.

import type { ReactNode } from 'react'
import type { LigneEdition, ModeEnvoi } from './types'
import { IconeMenu, type NomIcone } from '../accueil/IconeMenu'

/** Un canal d'envoi : son code pour le C#, son nom de colonne, le mot gris d'un champ vide. */
export type CodeCanal = 'imp' | 'cof' | 'mel' | 'trib'
export interface Canal { code: CodeCanal, nom: string, mot: string, icone: ReactNode }

export const trait = { fill: 'none', stroke: 'currentColor', strokeWidth: 1.7, strokeLinecap: 'round', strokeLinejoin: 'round' } as const
const icone = (dessin: NomIcone) => <IconeMenu dessin={dessin} classe="rig-editions__icone" />

export const CANAUX: readonly Canal[] = [
  { code: 'imp', nom: 'Impression', mot: 'impression',
    icone: icone('imprimante') },
  { code: 'cof', nom: 'Coffre-fort', mot: 'coffre',
    icone: icone('coffre') },
  { code: 'mel', nom: 'Courriel', mot: 'courriel',
    icone: icone('enveloppe') },
  { code: 'trib', nom: 'Tribunal digital', mot: 'tribunal',
    icone: icone('palais') },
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
