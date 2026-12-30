// LE FOND UNI de l'accueil (conv-3321), a la place de l'image du theme : la palette des reglages (Reglages.tsx) le choisit, le C# le
// retient (AccueilEtat.FondUni, geste du meme nom).

import { useEffect, useRef, useState } from 'react'
import type { GesteAccueil } from '../types'

/** La palette remonte une couleur par pixel tire : seule celle ou l'on s'arrete part au C#, qui l'enregistre. */
const REPOS_MS = 250

export interface FondUni { /** « #rrggbb », vide pour l'image du theme. */ couleur: string, changer: (couleur: string) => void }

/** La page suit la palette tout de suite ; la couleur locale tient jusqu'a ce que la vue du C# la porte. */
export function useFondUni(recue: string, geste: GesteAccueil): FondUni {
  const [locale, garder] = useState<string | null>(null), attente = useRef(0), courant = useRef(geste)
  useEffect(() => { courant.current = geste }, [geste])
  // Toute reponse du C# fait foi (un theme choisi entre-temps rend son image), sauf pendant qu'on tire encore.
  useEffect(() => { if (!attente.current) garder(null) }, [recue])
  return {
    couleur: locale ?? recue,
    changer: (couleur) => {
      garder(couleur)
      window.clearTimeout(attente.current)
      attente.current = window.setTimeout(() => { attente.current = 0; courant.current('fondUni', couleur) }, REPOS_MS)
    },
  }
}
