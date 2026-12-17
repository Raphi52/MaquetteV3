// LA PLACE D'UNE LISTE OUVERTE SOUS UN CHAMP, partagee par ChampSuggere.tsx et ChampProbable.tsx (extraite du premier le 17/12/2026,
// conv-2688) : en position FIXE, calee sur le cadre du champ (une zone qui defile l'aurait coupee), recalculee quand la page defile
// dessous ou que la fenetre change de taille. Elle s'ouvre dessous si elle y tient, ou s'il y a plus de place ; sinon au-dessus.

import { useLayoutEffect, useRef, useState } from 'react'
import type { CSSProperties, RefObject } from 'react'

/** La hauteur maximale d'une liste, en pixels. */
export const HAUTEUR_MAX = 264

export function usePlaceListe({ ouverte, voulue, cadre, liste, max = HAUTEUR_MAX, largeurMin = 0 }: {
  ouverte: boolean
  /** La hauteur qu'elle prendrait sans limite. */
  voulue: number
  /** Le cadre du champ, lu quand elle se cale. */
  cadre: () => HTMLElement | null
  liste: RefObject<HTMLElement | null>
  max?: number
  /** Plus large que son champ s'il est etroit ; elle reste dans la fenetre. */
  largeurMin?: number
}): { place: CSSProperties, dessous: RefObject<boolean> } {
  const [place, poserPlace] = useState<CSSProperties>({})
  const dessous = useRef(true)
  const lireCadre = useRef(cadre)
  lireCadre.current = cadre

  useLayoutEffect(() => {
    if (!ouverte) return
    const caler = () => {
      const r = lireCadre.current()?.getBoundingClientRect()
      if (!r) return
      const sous = window.innerHeight - r.bottom - 8
      const sur = r.top - 8
      const enBas = sous >= Math.min(max, voulue) || sous >= sur
      dessous.current = enBas
      const large = Math.min(Math.max(r.width, largeurMin), window.innerWidth - 16)
      const gauche = largeurMin > 0 ? Math.max(8, Math.min(r.left, window.innerWidth - large - 8)) : r.left
      poserPlace({
        left: gauche, minWidth: large, maxWidth: Math.max(large, window.innerWidth - gauche - 8),
        ...(enBas ? { top: r.bottom + 4, maxHeight: Math.min(max, sous) }
                  : { bottom: window.innerHeight - r.top + 4, maxHeight: Math.min(max, sur) }),
      })
    }
    caler()
    const surDefile = (e: Event) => { if (!liste.current?.contains(e.target as Node)) caler() }
    window.addEventListener('scroll', surDefile, true)
    window.addEventListener('resize', caler)
    return () => { window.removeEventListener('scroll', surDefile, true); window.removeEventListener('resize', caler) }
  }, [ouverte, voulue, liste, max, largeurMin])

  return { place, dessous }
}
