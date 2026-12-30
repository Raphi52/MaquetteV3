// OU EST L'AGENT DANS LA MOSAÏQUE D'UNE SAISIE (FormeSaisie.tsx ; /draft du 29/12/2026, conv-3290) : le bloc surligne et la liste de gauche
// suivent ce qu'il fait -- un clic a gauche mene au bloc, le curseur dans un champ prend son bloc, la molette prend celui qu'il lit. Ce qui
// mene (un clic, le curseur) tient le bloc jusqu'au prochain geste de defilement : sinon le defilement qu'il provoque surlignerait au
// passage les blocs traverses, et le dernier bloc, qui ne monte jamais en haut, ne pourrait pas etre choisi.
import { useCallback, useContext, useEffect, useRef, useState, type FocusEvent, type KeyboardEvent, type PointerEvent } from 'react'
import { EcranVisible } from '../../plan/visibilite'
import type { MarcheEcranVue } from '../../plan/types'
import { cleChamp, etatDeSection, masque, saisissable, type Saisies } from './commun'

const COMMANDES = 'input:not(:disabled), select:not(:disabled), textarea:not(:disabled)'
const DEFILENT: ReadonlySet<string> = new Set(['PageDown', 'PageUp', 'Home', 'End'])

/** Combien de temps les autres blocs restent pales, en ms. */
const PALEUR = 1600

const doux = () => (window.matchMedia?.('(prefers-reduced-motion: reduce)').matches ? 'auto' as const : 'smooth' as const)

/** Les champs que l'agent doit encore remplir, dans l'ordre de la fiche : un exige vide ; d'une section obligatoire sans exige, le premier. */
export function attendus(etapes: readonly MarcheEcranVue[], saisies: Saisies): { etape: number; libelle: string }[] {
  return etapes.flatMap((s, etape) => {
    if (etatDeSection(s, saisies).reste === 0) return []
    const montres = s.champs.filter((c) => c.type !== 'Tableau' && !masque(s, c, saisies, null))
    const exiges = montres.filter((c) => c.obligatoire)
    const vides = exiges.length > 0
      ? exiges.filter((c) => (saisies[cleChamp(s.titre, c.libelle)] ?? '').trim() === '' && !(c.bloqueSi && saisies[cleChamp(s.titre, c.bloqueSi)] === 'oui'))
      : saisissable(s) ? montres.slice(0, 1) : []
    return vides.map((c) => ({ etape, libelle: c.libelle }))
  })
}

export function useMosaique({ etapes, saisies, courante, choisir }: {
  etapes: readonly MarcheEcranVue[]; saisies: Saisies; courante: number; choisir: (rang: number) => void
}) {
  const racine = useRef<HTMLDivElement | null>(null)
  const tenu = useRef(false)
  // Le champ ou est le curseur : « Prochain champ » part de lui.
  const [curseur, poserCurseur] = useState<{ etape: number; libelle: string } | null>(null)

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
    const ecarts = etapes.map((_, i) => {
      const r = blocDe(i)?.getBoundingClientRect()
      return r ? Math.max(r.top - ligne, ligne - r.bottom, 0) : Infinity
    })
    const mieux = Math.min(...ecarts)
    if (ecarts[courante] !== mieux) choisir(ecarts.indexOf(mieux))
  }

  const liste = attendus(etapes, saisies)
  // Le suivant apres le curseur ; au bout, le premier.
  const place = (x: { etape: number; libelle: string }) => x.etape * 1000 + (etapes[x.etape]?.champs.findIndex((c) => c.libelle === x.libelle) ?? 0)
  const depart = curseur && curseur.etape === courante ? place(curseur) : courante * 1000 - 1
  const cible = liste.find((x) => place(x) > depart) ?? liste[0]
  const allerAuProchain = () => {
    const bloc = cible && blocDe(cible.etape)
    if (!bloc) return
    const commandes = [...bloc.querySelectorAll<HTMLElement>(COMMANDES)]
    const champ = commandes.find((e) => { const nom = e.getAttribute('aria-label') ?? ''; return nom === cible.libelle || nom.startsWith(`${cible.libelle} : `) })
    const vers = champ ?? commandes[0]
    mener(cible.etape, false)
    vers?.focus({ preventScroll: true })
    amener(vers ?? bloc, vers !== undefined)
  }

  const zone = {
    ref: racine,
    onScroll: suivre,
    onWheel: () => { tenu.current = false },
    onTouchMove: () => { tenu.current = false },
    // La barre de defilement appartient au cadre, un champ non.
    onPointerDown: (e: PointerEvent) => { if (e.target === e.currentTarget) tenu.current = false },
    onFocus: (e: FocusEvent) => {
      const libelle = e.target.getAttribute('aria-label')?.split(' : ')[0]
      const etape = Number(e.target.closest<HTMLElement>('[data-etape]')?.dataset.etape ?? NaN)
      if (libelle && !Number.isNaN(etape)) poserCurseur({ etape, libelle })
    },
    onKeyDown: (e: KeyboardEvent) => {
      if (DEFILENT.has(e.key) && !(e.target as Element).matches('input, select, textarea')) tenu.current = false
      if (e.key !== 'Enter' || e.defaultPrevented || e.ctrlKey || e.altKey || e.shiftKey || e.metaKey) return
      const ici = e.target as HTMLElement
      // Une liste de suggestions ouverte, un fichier a choisir, un texte a plusieurs lignes et un bouton gardent leur Entree.
      if (!ici.matches('input:not([type="file"]), select') || ici.getAttribute('aria-expanded') === 'true') return
      const tous = [...e.currentTarget.querySelectorAll<HTMLElement>(COMMANDES)].filter((x) => !x.closest('[hidden]'))
      const suivant = tous[tous.indexOf(ici) + 1]
      if (!suivant) return
      e.preventDefault()
      suivant.focus()
    },
  }
  return { vise: vise > 0, zone, mener, entrer, recadrer, prochain: cible?.libelle ?? null, allerAuProchain }
}
