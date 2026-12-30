// OU EST L'AGENT DANS UNE MOSAÏQUE DE BLOCS (Mosaique.tsx ; /draft du 29/12/2026, conv-3290) : le bloc surligne et la liste de gauche
// suivent ce qu'il fait -- un clic a gauche mene au bloc, le curseur dans un champ prend son bloc, la molette prend celui qu'il lit. Ce qui
// mene (un clic, le curseur) tient le bloc jusqu'au prochain geste de defilement : sinon le defilement qu'il provoque surlignerait au
// passage les blocs traverses, et le dernier bloc, qui ne monte jamais en haut, ne pourrait pas etre choisi.
import { useCallback, useContext, useEffect, useRef, useState, type KeyboardEvent, type PointerEvent } from 'react'
import { EcranVisible } from '../plan/visibilite'

/** Les champs qu'on peut remplir, dans l'ordre de l'ecran. */
export const COMMANDES = 'input:not(:disabled), select:not(:disabled), textarea:not(:disabled)'
const DEFILENT: ReadonlySet<string> = new Set(['PageDown', 'PageUp', 'Home', 'End'])

/** Ce qu'Entree ne traverse pas : un bloc replie, et le filtre d'une liste a lire. */
const HORS_SAISIE = '[hidden], .rig-eg-zone--lire'

/** Combien de temps les autres blocs restent pales, en ms. */
const PALEUR = 1600

const doux = () => (window.matchMedia?.('(prefers-reduced-motion: reduce)').matches ? 'auto' as const : 'smooth' as const)

export type ConduiteMosaique = ReturnType<typeof useMosaique>

/** `nombre` de blocs, celui qui est choisi, et de quoi en choisir un autre. `zone` se pose sur <CadreDefilant/>. */
export function useMosaique({ nombre, courante, choisir }: { nombre: number; courante: number; choisir: (rang: number) => void }) {
  const racine = useRef<HTMLDivElement | null>(null)
  const tenu = useRef(false)

  // Un clic a gauche : les autres blocs palissent un instant, l'œil tombe sur le bon.
  const [vise, poserVise] = useState(0)
  useEffect(() => {
    if (vise === 0) return
    const fin = setTimeout(() => poserVise(0), PALEUR)
    return () => clearTimeout(fin)
  }, [vise])

  const blocDe = (rang: number) => racine.current?.querySelector<HTMLElement>(`[data-etape="${rang}"]`) ?? null
  const recadrer = useCallback(() => racine.current?.closest('.rig-lm')?.scrollIntoView?.({ block: 'nearest' }), [])
  // Le formulaire defile dans son cadre, jamais l'ecran avec lui (scrollIntoView emporterait les deux).
  const amener = (e: HTMLElement, centre: boolean, comportement: ScrollBehavior = doux()) => {
    const zone = racine.current
    if (!zone) return
    const [z, r] = [zone.getBoundingClientRect(), e.getBoundingClientRect()]
    zone.scrollTo?.({ top: zone.scrollTop + r.top - z.top - (centre ? (z.height - r.height) / 2 : 10), behavior: comportement })
    recadrer()
  }
  const mener = (rang: number, defiler = true) => {
    tenu.current = true
    choisir(rang)
    const bloc = blocDe(rang)
    if (!defiler || !bloc) return
    amener(bloc, false)
    poserVise((n) => n + 1)
  }
  const entrer = (rang: number) => {
    tenu.current = true
    choisir(rang)
  }

  // Un ecran revenu devant (onglet, programme rouvert) retrouve sa section.
  const visible = useContext(EcranVisible)
  useEffect(() => {
    const bloc = courante > 0 && visible ? blocDe(courante) : null
    if (!bloc) return
    tenu.current = true
    amener(bloc, false, 'auto')
    // Seul le retour a l'ecran y ramene : suivre `courante` ici ferait sauter le formulaire sous la molette.
  }, [visible])

  // Le bloc lu : celui que croise une ligne qui descend du haut au bas du cadre a mesure du defilement -- le premier bloc en haut de course,
  // le dernier en bas. A egalite (deux blocs cote a cote), le bloc deja surligne reste.
  const suivre = () => {
    const zone = racine.current
    if (!zone || tenu.current) return
    const course = zone.scrollHeight - zone.clientHeight
    if (course <= 0) return
    const z = zone.getBoundingClientRect()
    const ligne = z.top + z.height * (zone.scrollTop / course)
    const ecarts = Array.from({ length: nombre }, (_, i) => {
      const r = blocDe(i)?.getBoundingClientRect()
      return r ? Math.max(r.top - ligne, ligne - r.bottom, 0) : Infinity
    })
    const mieux = Math.min(...ecarts)
    if (ecarts[courante] !== mieux) choisir(ecarts.indexOf(mieux))
  }

  const zone = {
    ref: racine,
    onScroll: suivre,
    onWheel: () => { tenu.current = false },
    onTouchMove: () => { tenu.current = false },
    // La barre de defilement appartient au cadre, un champ non.
    onPointerDown: (e: PointerEvent) => { if (e.target === e.currentTarget) tenu.current = false },
    onKeyDown: (e: KeyboardEvent) => {
      if (DEFILENT.has(e.key) && !(e.target as Element).matches('input, select, textarea')) tenu.current = false
      if (e.key !== 'Enter' || e.defaultPrevented || e.ctrlKey || e.altKey || e.shiftKey || e.metaKey) return
      const ici = e.target as HTMLElement
      // Une liste de suggestions ouverte, un fichier a choisir, un texte a plusieurs lignes et un bouton gardent leur Entree.
      if (!ici.matches('input:not([type="file"]), select') || ici.getAttribute('aria-expanded') === 'true' || ici.closest(HORS_SAISIE)) return
      const tous = [...e.currentTarget.querySelectorAll<HTMLElement>(COMMANDES)].filter((x) => !x.closest(HORS_SAISIE))
      const suivant = tous[tous.indexOf(ici) + 1]
      if (!suivant) return
      e.preventDefault()
      suivant.focus()
    },
  }
  return { vise: vise > 0, zone, mener, entrer, recadrer, amener, blocDe }
}
