// LA TAILLE DES TEXTES de l'accueil, en pour cent de la taille normale : la jauge des reglages (Reglages.tsx) la choisit,
// NouvelAccueil.tsx la pose sur la page (--na-lettre), rig-nouvel-accueil.css la lit. Le C# la borne pareil et la retient
// (AccueilEtat.TailleTextes, geste « tailleTextes »).

import { useEffect, useState } from 'react'
import type { GesteAccueil } from '../types'

export const TAILLE = { min: 60, max: 120, pas: 5, normale: 100 } as const

/** La taille montree suit la jauge tout de suite ; elle tient jusqu'a ce que la vue du C# la porte. */
export function useTailleTextes(recue: number, geste: GesteAccueil): [number, (taille: number) => void] {
  const [locale, garder] = useState<number | null>(null)
  useEffect(() => { if (locale === recue) garder(null) }, [locale, recue])
  return [locale ?? recue, (taille) => { garder(taille); geste('tailleTextes', taille) }]
}
