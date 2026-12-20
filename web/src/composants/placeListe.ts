// LA PLACE D'UNE LISTE OUVERTE SOUS UN CHAMP, partagee par ChampSuggere.tsx et ChampProbable.tsx (extraite du premier le 17/12/2026,
// conv-2688) : en position FIXE, calee sur le cadre du champ (une zone qui defile l'aurait coupee), recalculee quand la page defile
// dessous ou que la fenetre change de taille. Elle s'ouvre dessous si elle y tient, ou s'il y a plus de place ; sinon au-dessus.

import { useLayoutEffect, useRef, useState } from 'react'
import type { CSSProperties, RefObject } from 'react'

/** La hauteur maximale d'une liste, en pixels. */
export const HAUTEUR_MAX = 264

/**
 * LE REPERE D'UNE BOITE EN POSITION FIXE (19/12/2026, plan-206476cf, lot 4). D'ordinaire la fenetre ; mais un ancetre flou -- la
 * portee .rig-panneau pose un backdrop-filter (wwwroot/rig-panneaux.css) --, transforme ou filtre en fait SON repere. Placee aux
 * coordonnees de la fenetre, la liste tombait alors decalee de la place du panneau : hors de vue sous une case des editions
 * depliees du dossier (capture du bureau cache, panneaux « selon le theme ») et dans la commande ouverte de Commandes web. Le
 * repere se MESURE plutot que de deviner quelles proprietes le creent : la boite posee en (0, 0) puis en (100, 100) ; si elle
 * suit, son coin en (0, 0) est celui du repere, et posee par le bas a 0, son bord bas est le sien. Sans mise en page (jsdom),
 * elle ne suit pas : le repere est la fenetre. Ses positions d'avant lui sont rendues.
 */
export function repereFixe(boite: HTMLElement): { x: number, y: number, bas: number } {
  const s = boite.style
  const avant = [s.left, s.top, s.bottom] as const
  const poser = (gauche: string, haut: string, bas: string) => { s.left = gauche; s.top = haut; s.bottom = bas }
  poser('0px', '0px', 'auto')
  const zero = boite.getBoundingClientRect()
  poser('100px', '100px', 'auto')
  const cent = boite.getBoundingClientRect()
  let repere = { x: 0, y: 0, bas: window.innerHeight }
  if (Math.abs(cent.left - zero.left - 100) < 1 && Math.abs(cent.top - zero.top - 100) < 1) {
    poser('0px', 'auto', '0px')
    repere = { x: zero.left, y: zero.top, bas: boite.getBoundingClientRect().bottom }
  }
  poser(...avant)
  return repere
}

/** Passer de Verre à Clair ou Sombre change le repère des listes fixes sans défilement ni redimensionnement. */
export function suivreRepereFixe(liste: RefObject<HTMLElement | null>, caler: () => void) {
  caler()
  const aspect = new MutationObserver(() => {
    const s = liste.current?.style
    if (!s) return
    // Dans le nouveau repère, l’ancienne position peut créer des barres de défilement
    // dans le dialogue et rétrécir le champ pendant sa mesure.
    const { left, top, bottom } = s
    Object.assign(s, { left: '0px', top: '0px', bottom: 'auto' })
    try { caler() } finally { Object.assign(s, { left, top, bottom }) }
  })
  aspect.observe(document.documentElement, { attributeFilter: ['data-rig-theme', 'data-rig-panneaux'] })
  const surDefile = (e: Event) => { if (!liste.current?.contains(e.target as Node)) caler() }
  window.addEventListener('scroll', surDefile, true)
  window.addEventListener('resize', caler)
  return () => {
    aspect.disconnect()
    window.removeEventListener('scroll', surDefile, true)
    window.removeEventListener('resize', caler)
  }
}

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
      // Les coordonnees de la fenetre, rapportees au repere reel de la liste (un panneau flou qui la porte).
      const o = liste.current ? repereFixe(liste.current) : { x: 0, y: 0, bas: window.innerHeight }
      poserPlace({
        left: gauche - o.x, minWidth: large, maxWidth: Math.max(large, window.innerWidth - gauche - 8),
        ...(enBas ? { top: r.bottom + 4 - o.y, maxHeight: Math.min(max, sous) }
                  : { bottom: o.bas - r.top + 4, maxHeight: Math.min(max, sur) }),
      })
    }
    return suivreRepereFixe(liste, caler)
  }, [ouverte, voulue, liste, max, largeurMin])

  return { place, dessous }
}
