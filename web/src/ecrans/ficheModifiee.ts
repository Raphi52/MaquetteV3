// UNE FICHE RELUE, ET CE QUE L'AGENT Y CHANGE (plan-faba250a, lot 6 ; web/README.md, « Convertir un écran fait main »). Seuls les champs changes
// sont ranges (useBrouillon) : poses sur la fiche relue, ils ne reecrivent pas ce qu'un collegue a corrige entre-temps. Un champ revenu a sa
// valeur lue -- par l'agent, ou parce qu'un collegue a fait le meme changement -- n'est plus une saisie.
// LE MEME CHAMP CORRIGE DES DEUX COTES (lot 11) : il est croise (entreTemps.tsx), et l'ecran n'envoie rien avant que l'agent ait choisi.

import { useEffect } from 'react'
import { useBrouillon } from '../brouillons'
import { estCroise, memes, useVus, type ChoixCroise, type ChoixCroises } from './formes/entreTemps'

export interface ReglagesFiche<T> {
  /** Des champs qui ne se lisent qu'avec un autre (la forme d'un texte) : gardes avec lui, jamais sans lui. */
  avec?: { champ: keyof T; suivent: readonly (keyof T)[] }
  /** Un changement que la fiche relue n'admet plus (un etat qui n'est plus permis) : false, il ne s'enregistre pas, et l'agent le lit (refuses). */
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

/** Les champs gardes que la fiche relue n'admet plus. */
const refusesDe = <T extends object>(champs: Partial<T>, lue: T, { admis }: ReglagesFiche<T>): Partial<T> =>
  Object.fromEntries((Object.keys(champs) as (keyof T)[]).filter((k) => !memes(champs[k], lue[k]) && admis?.(k, champs[k], lue) === false)
    .map((k) => [k, champs[k]])) as Partial<T>

export interface FicheModifiee<T> {
  /** La fiche a montrer et a enregistrer : la relue, avec les changements de l'agent. null : elle n'est pas lue. */
  fiche: T | null
  modifiee: boolean
  /** Une saisie est gardee, meme si la fiche n'est pas encore relue. */
  commencee: boolean
  changer: (maj: (fiche: T) => T) => void
  /** Enregistree ou abandonnee. */
  oublier: () => void
  /** Les champs qu'un collegue a corriges aussi : ce que la base en dit, et les deux choix de l'agent (choixDe). */
  croises: { champ: keyof T; garder: () => void; prendre: () => void }[]
  lue: T | null
  /** Ce que l'agent avait choisi et que la fiche relue n'admet plus, jusqu'a ce qu'il l'ait lu (oublierRefuses). */
  refuses: Partial<T>
  oublierRefuses: () => void
}

/** `cle` nomme l'objet ; `lue` est ce que la base (ou un depart neuf) en dit. */
export function useFicheModifiee<T extends object>(cle: string, lue: T | null, reglages: ReglagesFiche<T> = {}): FicheModifiee<T> {
  const [champs, ranger] = useBrouillon<Partial<T>>(cle, {})
  const { vus, poser, revoir } = useVus<Partial<T>>(cle, ranger, (c) => (reglages.avec?.suivent.includes(c as keyof T) ? undefined : lue?.[c as keyof T]))
  const refuses = lue ? refusesDe(champs, lue, reglages) : {}
  const tenus: Partial<T> = lue ? changes({ ...lue, ...champs }, lue, reglages) : {}
  const aTenir = { ...tenus, ...refuses }
  useEffect(() => { if (lue && !memes(aTenir, champs)) poser(() => aTenir) }, [cle, lue])   // eslint-disable-line react-hooks/exhaustive-deps
  const croises = lue ? (Object.keys(tenus) as (keyof T)[]).filter((c) => estCroise(tenus[c], vus[c as string], lue[c])) : []
  return {
    fiche: lue && { ...lue, ...tenus },
    modifiee: Object.keys(tenus).length > 0,
    commencee: Object.keys(champs).length > 0,
    changer: (maj) => {
      if (!lue) return
      poser((avant) => {
        const ecartes = refusesDe(avant, lue, reglages)
        const admis = Object.fromEntries(Object.entries(avant).filter(([c]) => !(c in ecartes)))
        return { ...ecartes, ...changes(maj({ ...lue, ...admis }), lue, reglages) }
      })
    },
    oublier: () => poser(() => ({})),
    croises: croises.map((champ) => ({
      champ,
      garder: () => revoir(champ as string, lue![champ]),
      prendre: () => poser((avant) => Object.fromEntries(Object.entries(avant).filter(([c]) =>
        c !== champ && !(reglages.avec?.champ === champ && reglages.avec.suivent.includes(c as keyof T)))) as Partial<T>),
    })),
    lue,
    refuses,
    oublierRefuses: () => poser((avant) => Object.fromEntries(Object.entries(avant).filter(([c]) => !(c in refuses))) as Partial<T>),
  }
}

/** Les champs croises d'une fiche, comme l'agent les lit. `dire` : la valeur de la base en clair (par defaut, telle quelle). */
export function choixDe<T extends object>({ croises, lue }: FicheModifiee<T>, { libelles, dire, cache, choisi }: {
  libelles: Partial<Record<keyof T, string>>
  dire?: (champ: keyof T, lue: T) => string | undefined
  /** Le champ n'est pas montre a cet instant. */
  cache?: (champ: keyof T) => boolean
  /** Apres chaque choix : le message d'un envoi retenu n'a plus lieu d'etre. */
  choisi?: () => void
}): ChoixCroises {
  return Object.fromEntries(croises.map(({ champ, garder, prendre }) => [champ, {
    libelle: libelles[champ] ?? String(champ), base: dire?.(champ, lue!) ?? String(lue![champ] ?? ''), cache: cache?.(champ) ?? false,
    garder: () => { garder(); choisi?.() }, prendre: () => { prendre(); choisi?.() },
  } satisfies ChoixCroise]))
}
