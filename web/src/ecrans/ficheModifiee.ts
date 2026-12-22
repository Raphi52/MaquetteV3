// UNE FICHE RELUE, ET CE QUE L'AGENT Y CHANGE (plan-faba250a, lot 6 ; web/README.md, « Convertir un écran fait main »). Seuls les champs changes
// sont ranges (useBrouillon) : poses sur la fiche relue, ils ne reecrivent pas ce qu'un collegue a corrige entre-temps. Un champ revenu a sa
// valeur lue -- par l'agent, ou parce qu'un collegue a fait le meme changement -- n'est plus une saisie.

import { useEffect } from 'react'
import { useBrouillon } from '../brouillons'

const memes = (a: unknown, b: unknown) => a === b || JSON.stringify(a) === JSON.stringify(b)

export interface ReglagesFiche<T> {
  /** Des champs qui ne se lisent qu'avec un autre (la forme d'un texte) : gardes avec lui, jamais sans lui. */
  avec?: { champ: keyof T; suivent: readonly (keyof T)[] }
  /** Un changement que la fiche relue n'admet plus (un etat qui n'est plus permis) : false, il est oublie. */
  admis?: (champ: keyof T, valeur: unknown, lue: T) => boolean
}

function changes<T extends object>(fiche: T, lue: T, { avec, admis }: ReglagesFiche<T>): Partial<T> {
  const c: Partial<T> = {}
  for (const k of Object.keys(fiche) as (keyof T)[]) {
    if (avec?.suivent.includes(k) || memes(fiche[k], lue[k]) || admis?.(k, fiche[k], lue) === false) continue
    c[k] = fiche[k]
  }
  if (avec && avec.champ in c) for (const k of avec.suivent) c[k] = fiche[k]
  return c
}

export interface FicheModifiee<T> {
  /** La fiche a montrer et a enregistrer : la relue, avec les changements de l'agent. null : elle n'est pas lue. */
  fiche: T | null
  modifiee: boolean
  changer: (maj: (fiche: T) => T) => void
  /** Enregistree ou abandonnee. */
  oublier: () => void
}

/** `cle` nomme l'objet ; `lue` est ce que la base (ou un depart neuf) en dit, la meme reference tant qu'elle n'est pas relue. */
export function useFicheModifiee<T extends object>(cle: string, lue: T | null, reglages: ReglagesFiche<T> = {}): FicheModifiee<T> {
  const [champs, poser] = useBrouillon<Partial<T>>(cle, {})
  const tenus = lue ? changes({ ...lue, ...champs }, lue, reglages) : {}
  useEffect(() => { if (!memes(tenus, champs) && lue) poser(tenus) }, [cle, lue])   // eslint-disable-line react-hooks/exhaustive-deps
  return {
    fiche: lue && { ...lue, ...tenus },
    modifiee: Object.keys(tenus).length > 0,
    changer: (maj) => { if (lue) poser((avant) => changes(maj({ ...lue, ...avant }), lue, reglages)) },
    oublier: () => poser({}),
  }
}
