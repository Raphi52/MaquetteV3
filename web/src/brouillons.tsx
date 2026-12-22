// UNE SAISIE COMMENCEE NE SE PERD PAS (22/12/2026, conv-3074 : « quand les utilisateurs commencent a saisir et qu'ils retournent sur ce
// qu'ils ont commence a remplir ils perdent rien »).
//
// Chaque ecran de procedure ouvert a SA SaisieDeLEcran (creee par src/plan/ecransGardes.ts, donnee par src/plan/Procedure.tsx). Elle dit
// s'il reste quelque chose a finir (enCours) : tant que oui, l'ecran quitte -- onglet ferme, ouvert pour une autre affaire -- reste monte,
// cache, et revient tel quel. Deux facons d'y entrer :
//  - useBrouillon(cle, depart) : l'etat de saisie d'une forme commune (src/ecrans/formes/, marquees data-forme), a la place de useState.
//    Range par cle, il survit au demontage du composant : une fiche quittee pour une autre retrouve la sienne. C'est l'etat EXACT, la
//    page n'y regarde donc pas ses champs. Un ecran fait main qui l'emploie pose data-saisie-tenue sur sa racine ;
//  - les autres ecrans faits main n'ont rien a declarer : la page note les champs que l'agent touche (saisir), hors recherche et criteres --
//    retrouver un objet n'est pas saisir (« À saisir / À lire », web/README.md).
//
// Elle est FINIE quand une ecriture est faite : le C# rend alors un ResultatGeste « fait » (Contrats/EcransGeneres/GesteEcran.cs), que
// suivreAppels (src/pont.ts) fait passer ici sans que l'ecran ait a le dire. Un ecran dont l'ecriture rend autre chose appelle
// useFinDeSaisie (useSession, src/session.tsx, le fait par `finit`). Effacer ses champs, ou les fermer par « Annuler », la termine aussi.

import { createContext, useCallback, useContext, useEffect, useRef, useSyncExternalStore, type SetStateAction } from 'react'
import { suivreAppels } from './pont'

/** useBrouillon y tient l'etat exact : la page n'a rien a suivre. */
const SAISIE_TENUE = '[data-forme], [data-saisie-tenue]'
/** Ce qui n'est pas de la saisie : une recherche, des criteres, une case de selection, un champ ecrit aussitot (data-hors-saisie). Une
 *  zone « À saisir » l'emporte : des ecrans la posent dans le panneau des criteres (Encaissements). */
const HORS_SAISIE = '[data-hors-saisie], input[type=search], .rig-criteres, .rig-lm-tete, .rig-lm-barre, .rig-lm-cellule-case,'
  + ' .rig-choix-multiples, .rig-filtre-colonne-cherche, .rig-rp'
/** Un choix fait d'un clic, sans champ : une bascule, un bouton radio dessine. */
const BASCULE = '.rig-bascule, [aria-pressed], [role=radio], [role=switch], [role=checkbox]'
const ZONE_DE_SAISIE = '.rig-eg-zone--saisir'
const FERME_SANS_ECRIRE = /^(annuler|effacer|vider|abandonner)\b/i

/** Un champ touche porte-t-il encore quelque chose ? Sorti de la page (une autre etape, un autre volet), on ne le sait plus : oui. */
function rempli(e: Element): boolean {
  if (!e.isConnected) return true
  if (e instanceof HTMLInputElement && (e.type === 'checkbox' || e.type === 'radio')) return true
  if (e instanceof HTMLInputElement || e instanceof HTMLTextAreaElement || e instanceof HTMLSelectElement) return e.value.trim() !== ''
  return !e.matches('[contenteditable], [role=textbox]') || (e.textContent ?? '').trim() !== ''
}

/** Ce que montre un champ, pour savoir si un geste l'a remis a sa valeur. */
const valeurDe = (e: Element): unknown =>
  e instanceof HTMLInputElement && (e.type === 'checkbox' || e.type === 'radio') ? e.checked
    : e instanceof HTMLInputElement || e instanceof HTMLTextAreaElement || e instanceof HTMLSelectElement ? e.value
    : e.getAttribute('aria-pressed') ?? e.textContent

/** Rien de saisi : la meme chose qu'un brouillon absent. */
function vide(v: unknown): boolean {
  if (v === undefined || v === null || v === '') return true
  if (Array.isArray(v)) return v.length === 0
  if (v instanceof Set || v instanceof Map) return v.size === 0
  return typeof v === 'object' && Object.keys(v).length === 0
}

/** Ce que rend une ecriture : ResultatGeste, seul ou ligne par ligne (EcranGenere.Lot, les requetes de la cloture). */
interface Ecriture { fait: boolean; controlesPasses?: boolean; sansEcrivain?: boolean }
function ecrituresDe(reponse: unknown): Ecriture[] {
  if (typeof reponse !== 'object' || reponse === null) return []
  if (typeof (reponse as Ecriture).fait === 'boolean') return [reponse as Ecriture]
  const lignes = (reponse as { lignes?: unknown }).lignes
  return Array.isArray(lignes) ? lignes.flatMap((l) => ecrituresDe((l as { resultat?: unknown } | null)?.resultat)) : []
}

export interface OptionsBrouillon<T> {
  /** Y a-t-il quelque chose a finir ? Par defaut : des que la valeur n'est pas vide. */
  commence?: (valeur: T) => boolean
  /** Les champs gardent leur valeur apres l'ecriture (le motif d'une file, pour les lignes suivantes) : elle les finit, tels quels. */
  resteApresEcriture?: boolean
}

interface Brouillon { valeur: unknown; commence: (valeur: never) => boolean; resteApresEcriture: boolean; fini: boolean }

export class SaisieDeLEcran {
  private readonly brouillons = new Map<string, Brouillon>()
  private readonly champs = new Set<Element>()
  private readonly abonnes = new Set<() => void>()
  private readonly oublis = new Set<() => void>()
  /** L'ecran est revenu de la reserve avec cette saisie (ecransGardes.ts) ; une fois finie, la suivante est une autre. */
  private revenue = false
  /** Une ecriture refusee depuis la derniere frappe : une autre, faite, ne finit pas ce qui reste a corriger (un lot ligne par ligne). */
  private refusee = false

  /** Reste-t-il une saisie a finir ? */
  readonly enCours = (): boolean =>
    [...this.brouillons.values()].some((b) => !b.fini && b.commence(b.valeur as never)) || [...this.champs].some(rempli)

  /** L'agent retrouve une saisie qu'il avait quittee, et elle n'est pas finie. */
  readonly estRevenue = (): boolean => this.revenue && this.enCours()

  revenir(): void {
    this.revenue = true
  }

  readonly abonner = (prevenir: () => void): (() => void) => {
    this.abonnes.add(prevenir)
    return () => { this.abonnes.delete(prevenir) }
  }

  lire<T>(cle: string): T | undefined {
    return this.brouillons.get(cle)?.valeur as T | undefined
  }

  poser<T>(cle: string, valeur: T, { commence, resteApresEcriture = false }: OptionsBrouillon<T> = {}): void {
    if (vide(valeur)) { if (!this.brouillons.delete(cle)) return }
    else this.brouillons.set(cle, { valeur, commence: (commence ?? (() => true)) as Brouillon['commence'], resteApresEcriture, fini: false })
    this.refusee = false
    this.prevenir()
  }

  /** Les cles des brouillons a finir. */
  cles(): string[] {
    return [...this.brouillons].filter(([, b]) => !b.fini && b.commence(b.valeur as never)).map(([cle]) => cle)
  }

  /** L'agent vient de toucher ce champ (Procedure.tsx, au passage de chaque frappe). */
  saisir(cible: Element): void {
    if (cible.closest(SAISIE_TENUE) || (cible.closest(HORS_SAISIE) && !cible.closest(ZONE_DE_SAISIE))) return
    this.champs.add(cible)
    this.refusee = false
    this.prevenir()
  }

  /**
   * Un clic, vu a la descente (un menu arrete sa remontee) : une bascule d'une zone « À saisir » est une saisie ; « Annuler » oublie les
   * champs qu'il fait partir ou remet en etat. Rien ne se note avant que le clic soit passe, pour la raison dite dans Procedure.tsx.
   */
  cliquer(cible: Element): void {
    const bouton = cible.closest('button, [role=button]')
    if (bouton && FERME_SANS_ECRIRE.test((bouton.textContent ?? '').trim())) this.oublierCeQuiChange()
    const bascule = cible.closest(BASCULE)
    if (bascule?.closest(ZONE_DE_SAISIE)) setTimeout(() => this.saisir(bascule))
  }

  /** Les champs a l'ecran que le geste en cours fait partir, ou dont il change la valeur, ne sont plus la saisie de l'agent. */
  private oublierCeQuiChange(): void {
    const presents = [...this.champs].filter((e) => e.isConnected).map((e) => [e, valeurDe(e)] as const)
    setTimeout(() => {
      for (const [e, avant] of presents) if (!e.isConnected || valeurDe(e) !== avant) this.champs.delete(e)
      this.prevenir()
    })
  }

  /** La reponse d'un appel de cet ecran : une ecriture faite finit la saisie. */
  repondue(reponse: unknown): void {
    const ecritures = ecrituresDe(reponse)
    if (ecritures.some((r) => !r.fait && !r.controlesPasses && !r.sansEcrivain)) this.refusee = true
    if (!this.refusee && ecritures.some((r) => r.fait)) this.terminer()
    // L'ecran peut vider ses champs a cette reponse : on les relit une fois redessine.
    else if (this.champs.size > 0) setTimeout(() => this.prevenir())
  }

  /** La saisie est enregistree. Les brouillons tenus par une forme commune sont vides par elle, objet par objet. */
  terminer(): void {
    this.champs.clear()
    for (const b of this.brouillons.values()) if (b.resteApresEcriture) b.fini = true
    this.prevenir()
  }

  surAbandon(oublier: () => void): () => void {
    this.oublis.add(oublier)
    return () => { this.oublis.delete(oublier) }
  }

  /** « Repartir à vide » : l'ecran va etre demonte. */
  abandonner(): void {
    for (const oublier of this.oublis) oublier()
  }

  private prevenir(): void {
    if (this.revenue && !this.enCours()) this.revenue = false
    for (const p of [...this.abonnes]) p()
  }
}

/** La saisie de l'ecran qui porte ce composant ; null hors de la page (un ecran monte seul par un test). */
export const SaisieCourante = createContext<SaisieDeLEcran | null>(null)

/** L'ecran MONTRE : c'est lui qui ecrit. Sa reponse lui revient, meme si l'agent est passe ailleurs entre-temps. */
let montree: SaisieDeLEcran | null = null
export function montrerSaisie(saisie: SaisieDeLEcran): () => void {
  montree = saisie
  return () => { if (montree === saisie) montree = null }
}
suivreAppels(() => {
  const saisie = montree
  return saisie ? (reponse) => saisie.repondue(reponse) : undefined
})

function useSaisieCourante(): SaisieDeLEcran {
  const propre = useRef<SaisieDeLEcran | null>(null)
  const courante = useContext(SaisieCourante)
  return courante ?? (propre.current ??= new SaisieDeLEcran())
}

/**
 * Un etat de saisie, a la place de useState : range sous <c>cle</c> dans la saisie de l'ecran, il survit au demontage du composant et
 * tient l'ecran en reserve. `cle` nomme l'OBJET quand la saisie est la sienne (« fiche » + groupe et identifiant). `depart` est vide
 * ({}, '', null) : une valeur vide n'est pas un brouillon.
 */
export function useBrouillon<T>(cle: string, depart: T, options?: OptionsBrouillon<T>): [T, (maj: SetStateAction<T>) => void] {
  const saisie = useSaisieCourante()
  // La valeur de depart ne change pas d'un rendu a l'autre (un {} neuf relancerait les effets qui en dependent).
  const initiale = useRef(depart).current
  const reglages = useRef(options)
  reglages.current = options
  const valeur = useSyncExternalStore(saisie.abonner, () => saisie.lire<T>(cle)) ?? initiale
  const poser = useCallback((maj: SetStateAction<T>) => {
    const avant = saisie.lire<T>(cle) ?? initiale
    const apres = typeof maj === 'function' ? (maj as (avant: T) => T)(avant) : maj
    if (!Object.is(avant, apres)) saisie.poser(cle, apres, reglages.current)
  }, [saisie, cle, initiale])
  return [valeur, poser]
}

/** Y a-t-il deja un brouillon sous cette cle ? A lire dans un geste (ouvrir une fiche), pas pendant le rendu. */
export function useBrouillonCommence(): (cle: string) => boolean {
  const saisie = useSaisieCourante()
  return useCallback((cle: string) => saisie.lire(cle) !== undefined, [saisie])
}

/** Pour un ecran qui sait deja si sa fiche a change (data-saisie-tenue sur sa racine) : il le dit. */
export function useSaisieEnCours(commencee: boolean): void {
  const saisie = useSaisieCourante()
  useEffect(() => { saisie.poser('saisie en cours', commencee ? true : null) }, [saisie, commencee])
}

/** Ce qu'il faut oublier hors de l'ecran quand l'agent choisit « Repartir à vide » (un brouillon tenu par le C#). */
export function useAbandon(oublier: () => void): void {
  const saisie = useSaisieCourante()
  const courant = useRef(oublier)
  courant.current = oublier
  useEffect(() => saisie.surAbandon(() => courant.current()), [saisie])
}

/** Pour un ecran dont l'ecriture ne rend pas de ResultatGeste : a appeler quand elle a reussi. */
export function useFinDeSaisie(): () => void {
  const saisie = useSaisieCourante()
  return useCallback(() => saisie.terminer(), [saisie])
}
