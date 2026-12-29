// LA TAILLE DES TEXTES ET CELLE DES ICONES de l'accueil, en pour cent de la taille normale : les deux jauges des reglages
// (Reglages.tsx) les choisissent, NouvelAccueil.tsx les pose sur la page (--na-lettre, --na-icones), rig-nouvel-accueil.css les
// lit. Le C# les borne pareil et les retient (AccueilEtat.TailleTextes et TailleIcones, gestes du meme nom).

import { useEffect, useState } from 'react'
import type { GesteAccueil } from '../types'

export const TAILLE = { min: 60, max: 120, pas: 5, normale: 100 } as const

export interface Taille { valeur: number, changer: (taille: number) => void }

/** La taille montree suit la jauge tout de suite ; elle tient jusqu'a ce que la vue du C# la porte. */
export function useTaille(nom: 'tailleTextes' | 'tailleIcones', recue: number, geste: GesteAccueil): Taille {
  const [locale, garder] = useState<number | null>(null)
  useEffect(() => { if (locale === recue) garder(null) }, [locale, recue])
  return { valeur: locale ?? recue, changer: (taille) => { garder(taille); geste(nom, taille) } }
}
