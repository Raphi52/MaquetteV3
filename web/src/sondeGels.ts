// LA SONDE DES GELS DE LA PAGE (conv-2907, 19/12/2026), moitie « page » de Pont/SondeGels.cs, sur le modele
// d'Autowin (src/renderer/src/gel-renderer.ts).
//
// Le fil de l'interface WPF peut etre libre pendant que la PAGE est figee : un rendu React trop gros, une boucle, un
// calcul de mise en page. Le battement du C# ne le voit pas -- la page tourne dans son propre processus. Ici, le
// navigateur signale lui-meme ses images trop longues :
//   - « long-animation-frame » (WebView2 recent) : la duree de l'image ET les scripts qui l'ont tenue (fonction,
//     fichier, ce qui les a lances : un clic, un minuteur, un message du C#) -- le coupable nomme, pas devine ;
//   - « longtask » sinon : la duree seule.
// Au-dela du seuil (le meme que le C#), la tache part au journal des gels par « SondeGels.Page », par lots : jamais
// un message par tache, la sonde ne doit pas charger le pont qu'elle mesure.
//
// Best-effort de bout en bout : sans PerformanceObserver ou sans pont (tests, page hors fenetre RIG), elle se tait.

import { appeler } from './pont'

/** Une image plus courte ne s'ecrit pas (Pont/SondeGels.cs, SeuilMs). */
export const SEUIL_MS = 200

/** Les taches longues partent au plus une fois par periode, groupees. */
export const PERIODE_ENVOI_MS = 2000

/** Au-dela, les plus anciennes du lot en attente sont oubliees : une page qui gele sans fin ne remplit pas la memoire. */
const LOT_MAX = 50

export interface ScriptLong {
  fonction?: string | undefined
  source?: string | undefined
  invocateur?: string | undefined
  dureeMs: number
}

/** Ce que Pont/SondeGels.cs recoit (TacheLongue). */
export interface TacheLongue {
  ts: string
  dureeMs: number
  bloquantMs?: number | undefined
  ile?: string | undefined
  ecran?: string | undefined
  scripts?: ScriptLong[] | undefined
}

/** Une entree de PerformanceObserver, reduite a ce que la sonde lit (long-animation-frame ou longtask). */
export interface EntreeLongue {
  entryType: string
  startTime: number
  duration: number
  blockingDuration?: number | undefined
  scripts?: ReadonlyArray<{
    duration: number
    invoker?: string
    sourceURL?: string
    sourceFunctionName?: string
  }> | undefined
}

/** Contexte de la page au moment de la tache : le composant monte et l'onglet actif. */
export interface ContextePage {
  ile?: string | undefined
  ecran?: string | undefined
}

/** Branche l'observation ; rend de quoi l'arreter, ou undefined si le moteur ne sait pas observer. */
export type FabriqueObservateur = (rappel: (entrees: EntreeLongue[]) => void) => { disconnect(): void } | undefined

function fabriqueParDefaut(rappel: (entrees: EntreeLongue[]) => void): { disconnect(): void } | undefined {
  if (typeof PerformanceObserver !== 'function') return undefined
  const connus = PerformanceObserver.supportedEntryTypes ?? []
  const type = connus.includes('long-animation-frame') ? 'long-animation-frame'
    : connus.includes('longtask') ? 'longtask' : undefined
  if (!type) return undefined
  try {
    const observateur = new PerformanceObserver((liste) => rappel(liste.getEntries() as unknown as EntreeLongue[]))
    observateur.observe({ type, buffered: true })
    return observateur
  } catch {
    return undefined
  }
}

/** Le nom de fichier d'une adresse de script, sans le serveur ni la requete (« Grille.tsx », « rig-iles.js »). */
export function fichierDe(adresse: string | undefined): string | undefined {
  if (!adresse) return undefined
  const sansRequete = adresse.split(/[?#]/)[0] ?? ''
  const nom = sansRequete.slice(sansRequete.lastIndexOf('/') + 1)
  return nom || undefined
}

/** Ou en est la page : le composant monte par la fenetre (data-ile) et l'onglet actif du plan de travail. */
function contexte(): ContextePage {
  if (typeof document === 'undefined') return {}
  const ile = document.querySelector('[data-ile]')?.getAttribute('data-ile') ?? undefined
  const ecran = document.querySelector('.rig-vonglet--actif[data-rig-onglet]')?.getAttribute('data-rig-onglet') ?? undefined
  return { ile, ecran }
}

/** Une entree observee, mise au format du journal ; undefined sous le seuil. */
export function versTache(e: EntreeLongue, origine: number, ctx: ContextePage): TacheLongue | undefined {
  if (!(e.duration >= SEUIL_MS)) return undefined
  const scripts = (e.scripts ?? [])
    .filter((s) => s.duration > 0)
    .sort((a, b) => b.duration - a.duration)
    .slice(0, 5)
    .map((s): ScriptLong => ({
      fonction: s.sourceFunctionName || undefined,
      source: fichierDe(s.sourceURL),
      invocateur: s.invoker || undefined,
      dureeMs: Math.round(s.duration),
    }))
  return {
    ts: new Date(origine + e.startTime).toISOString(),
    dureeMs: Math.round(e.duration),
    bloquantMs: typeof e.blockingDuration === 'number' ? Math.round(e.blockingDuration) : undefined,
    ...ctx,
    scripts: scripts.length ? scripts : undefined,
  }
}

/**
 * Demarre la sonde et rend la fonction qui l'arrete. `envoyer` recoit chaque lot (defaut : le pont) ; ses erreurs sont
 * tues -- un pont absent ou refuse ne doit rien casser.
 */
export function surveillerGels(
  envoyer: (lot: TacheLongue[]) => Promise<unknown> = (lot) => appeler('SondeGels.Page', lot),
  fabrique: FabriqueObservateur = fabriqueParDefaut,
  periodeMs: number = PERIODE_ENVOI_MS,
): () => void {
  const origine = typeof performance !== 'undefined' ? performance.timeOrigin : Date.now()
  let attente: TacheLongue[] = []
  let minuteur: ReturnType<typeof setTimeout> | undefined

  const partir = (): void => {
    minuteur = undefined
    const lot = attente
    attente = []
    if (lot.length === 0) return
    try { void envoyer(lot).catch(() => undefined) } catch { /* pont absent : la sonde se tait */ }
  }

  const observateur = fabrique((entrees) => {
    const ctx = contexte()
    for (const e of entrees) {
      const tache = versTache(e, origine, ctx)
      if (tache) attente.push(tache)
    }
    if (attente.length > LOT_MAX) attente = attente.slice(-LOT_MAX)
    if (attente.length > 0 && minuteur === undefined) minuteur = setTimeout(partir, periodeMs)
  })

  return () => {
    observateur?.disconnect()
    if (minuteur !== undefined) clearTimeout(minuteur)
    partir()
  }
}
