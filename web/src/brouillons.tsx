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
// ELLE SURVIT A LA FERMETURE DU PROGRAMME (22/12/2026, conv-3081) : `contenu` rend ce que l'agent a rempli (useBrouillon) et ou il en etait
// (useRepere), Application.tsx le depose a chaque changement (src/saisies.ts), et l'ecran rouvert nait avec (`new SaisieDeLEcran(gardee)`).
// Les champs que la page suit d'elle-meme n'y sont pas : un ecran fait main se CONVERTIT (web/README.md). Un fichier, un scan, un mot de
// passe n'y sont jamais (`jamaisGarde`), et l'ecran le dit a la reprise. Ce que l'ecran ne sait plus lire est ecarte, et il le dit.
//
// Elle est FINIE quand une ecriture est faite : le C# rend alors un ResultatGeste « fait » (Contrats/EcransGeneres/GesteEcran.cs), que
// suivreAppels (src/pont.ts) fait passer ici sans que l'ecran ait a le dire. Un ecran dont l'ecriture rend autre chose appelle
// useFinDeSaisie (useSession, src/session.tsx, le fait par `finit`). Effacer ses champs, ou les fermer par « Annuler », la termine aussi.

import { createContext, useCallback, useContext, useEffect, useRef, useSyncExternalStore, type SetStateAction } from 'react'
import { suivreAppels } from './pont'
import { deranger, ranger, type SaisieDuPoste } from './saisies'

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
  /** Ce qui ne doit JAMAIS etre garde (un fichier, un scan, un mot de passe) : la valeur sans cela, ou la MEME valeur s'il n'y en a pas. */
  jamaisGarde?: (valeur: T) => T
  /** L'ecran n'est pas converti (web/README.md) : ce brouillon tient la saisie a l'ecran, rien n'en est garde a la fermeture du programme.
   *  A retirer en convertissant l'ecran. */
  pasEncoreGarde?: boolean
  /** Une valeur gardee par une autre version de l'ecran se lit-elle encore ? Par defaut : elle est du meme genre que la valeur de depart. */
  lisible?: (valeur: T) => boolean
}

interface Brouillon {
  valeur: unknown; commence: (valeur: never) => boolean; resteApresEcriture: boolean; fini: boolean
  jamaisGarde?: ((valeur: never) => unknown) | undefined
  pasEncoreGarde?: boolean
  /** Relu de ce qui etait garde : l'ecran n'a pas encore dit s'il sait le lire, ni rendu ses reglages. */
  relu?: boolean
}

/** Ce qui est garde d'un ecran. c : 0, le brouillon n'est pas commence ; f : 1, il est deja enregistre et reste a l'ecran ; perdu : quelque
 *  chose que l'agent avait mis n'est pas garde. */
interface Contenu { v: 1; brouillons: Record<string, { v: unknown; c?: 0; f?: 1 }>; reperes?: Record<string, unknown>; perdu?: 1 }

/** La meme sorte de valeur : un tableau pour un tableau, un Set pour un Set. Un depart null ne dit rien. */
function memeGenre(depart: unknown, valeur: unknown): boolean {
  if (depart === null || depart === undefined) return true
  if (typeof depart !== 'object') return typeof valeur === typeof depart
  return typeof valeur === 'object' && valeur !== null && Object.prototype.toString.call(valeur) === Object.prototype.toString.call(depart)
}

const deux = (n: number) => String(n).padStart(2, '0')
/** « du 22/12 à 14 h 05 » */
const du = (d: Date) => `du ${deux(d.getDate())}/${deux(d.getMonth() + 1)} à ${d.getHours()} h ${deux(d.getMinutes())}`

export class SaisieDeLEcran {
  private readonly brouillons = new Map<string, Brouillon>()
  private readonly champs = new Set<Element>()
  private readonly abonnes = new Set<() => void>()
  private readonly oublis = new Set<() => void>()
  /** L'ecran est revenu de la reserve avec cette saisie (ecransGardes.ts) ; une fois finie, la suivante est une autre. */
  private revenue = false
  /** De quand date ce qui est revenu, ou ce qui n'a pas pu l'etre : la suite de la frappe ne le rajeunit pas. */
  private date = new Date()
  /** Une ecriture refusee depuis la derniere frappe : une autre, faite, ne finit pas ce qui reste a corriger (un lot ligne par ligne). */
  private refusee = false
  /** Ou l'agent en est (useRepere) : garde avec la saisie, sans la commencer. */
  private readonly reperes = new Map<string, unknown>()
  /** Le dernier changement fait par l'agent. */
  private le = new Date()
  /** Elle vient de ce qui etait garde, et l'ecran peut encore se reveler incapable de la lire. */
  private relue = false
  /** Une saisie, ou une partie, que cette version de l'ecran ne sait pas lire. */
  private illisible = false
  /** A la reprise : ce que l'agent avait joint n'a pas ete garde. */
  private aRemettre = false
  /** Pourquoi le serveur ne garde pas cette saisie. */
  private refus: string | null = null
  /** Une partie vient d'etre finie : l'ancien contenu ne doit plus rien valoir. */
  private presse = false
  private rendu: { contenu: string | null; entiere: boolean } | null = null

  /** Neuve, ou relue de ce qui etait garde pour cet ecran. `illisible` : l'ecran a deja casse dessus, il s'ouvre a vide et le dit. */
  constructor(gardee?: SaisieDuPoste, illisible = false) {
    if (!gardee) return
    this.le = this.date = new Date(gardee.le)
    if (illisible) { this.illisible = true; return }
    try {
      const { v, brouillons, reperes = {}, perdu } = JSON.parse(gardee.contenu) as Contenu
      if (v !== 1) throw new Error(`Saisie gardee au format ${String(v)}`)
      const lus = Object.entries(brouillons).map(([cle, b]) => [cle, {
        valeur: deranger(b.v), commence: () => b.c !== 0, resteApresEcriture: false, fini: b.f === 1, relu: true,
      } satisfies Brouillon] as const)
      const situes = Object.entries(reperes).map(([cle, r]) => [cle, deranger(r)] as const)
      for (const [cle, b] of lus) this.brouillons.set(cle, b)
      for (const [cle, r] of situes) this.reperes.set(cle, r)
      this.aRemettre = perdu === 1
      this.revenue = this.relue = true
    } catch (erreur) {
      console.warn('[saisies] saisie gardee illisible', erreur instanceof Error ? erreur.name : erreur)
      this.illisible = true
    }
  }

  /** Reste-t-il une saisie a finir ? */
  readonly enCours = (): boolean =>
    [...this.brouillons.values()].some((b) => !b.fini && b.commence(b.valeur as never)) || [...this.champs].some(rempli)

  /** Ce que l'ecran dit de sa saisie, au-dessus de lui (Procedure.tsx) ; null : rien a dire. */
  readonly avis = (): string | null => {
    const enCours = this.enCours()
    if (this.illisible && !enCours) return `Votre saisie ${du(this.date)} n’a pas pu être relue : l’écran s’ouvre à vide.`
    const phrases = enCours ? [
      this.revenue && `Votre saisie ${du(this.date)} est revenue, elle n’est pas encore enregistrée.`,
      this.revenue && this.illisible && 'Une partie n’a pas pu être relue.',
      this.revenue && this.aRemettre && 'Ce que vous aviez joint n’est pas gardé : remettez-le.',
      this.refus !== null && `Fermer RIG la perdrait : ${this.refus}`,
    ].filter((p) => p !== false) : []
    return phrases.length > 0 ? phrases.join(' ') : null
  }

  /** L'ecran casse-t-il peut-etre sur ce qui etait garde ? */
  readonly estRelue = (): boolean => this.relue

  /** Le serveur la refuse, ou la garde de nouveau (null). */
  juger(refus: string | null): void {
    this.refus = refus
    this.prevenir()
  }

  /**
   * Ce qu'il faut garder : null, plus rien a finir ; undefined, ne toucher a rien (une saisie illisible attend que l'agent recommence ou
   * reparte a vide : une version plus recente de l'ecran sait peut-etre la lire).
   */
  contenu(): string | null | undefined {
    const { contenu } = this.rendre()
    return contenu === null && this.illisible ? undefined : contenu
  }

  /** Tout ce qui est commence est-il dans `contenu` ? Sinon l'ecran ne peut pas changer de page sans perte. */
  entiere(): boolean {
    return this.rendre().entiere
  }

  /** Vrai une fois, apres qu'une partie a ete finie. */
  prendrePresse(): boolean {
    const presse = this.presse
    this.presse = false
    return presse
  }

  /** Le prochain changement part tout de suite, sans attendre la pause de frappe. */
  readonly presser = (): void => { this.presse = true }

  private rendre(): { contenu: string | null; entiere: boolean } {
    if (this.rendu) return this.rendu
    let perdu = false
    const ecarte = () => { perdu = true }
    const brouillons: Contenu['brouillons'] = {}
    for (const [cle, b] of this.brouillons) {
      if (b.pasEncoreGarde) { if (!b.fini && b.commence(b.valeur as never)) ecarte(); continue }
      const gardable = b.jamaisGarde ? b.jamaisGarde(b.valeur as never) : b.valeur
      if (gardable !== b.valeur) ecarte()
      const v = vide(gardable) ? undefined : ranger(gardable, ecarte)
      if (v !== undefined) brouillons[cle] = { v, ...(b.commence(b.valeur as never) ? {} : { c: 0 }), ...(b.fini ? { f: 1 } : {}) }
    }
    const reperes = Object.fromEntries([...this.reperes].map(([cle, r]) => [cle, ranger(r, () => {})]).filter(([, r]) => r !== undefined))
    const aGarder = Object.values(brouillons).some((b) => b.c !== 0 && b.f !== 1)
    const contenu: Contenu = { v: 1, brouillons, reperes, ...(perdu || this.aRemettre ? { perdu: 1 } : {}) }
    return this.rendu = {
      contenu: aGarder ? JSON.stringify(contenu) : null,
      entiere: !perdu && ![...this.champs].some(rempli),
    }
  }

  revenir(): void {
    this.revenue = true
    this.date = this.le
  }

  readonly abonner = (prevenir: () => void): (() => void) => {
    this.abonnes.add(prevenir)
    return () => { this.abonnes.delete(prevenir) }
  }

  lire<T>(cle: string): T | undefined {
    return this.brouillons.get(cle)?.valeur as T | undefined
  }

  poser<T>(cle: string, valeur: T, options: OptionsBrouillon<T> = {}): void {
    if (vide(valeur)) {
      if (!this.brouillons.delete(cle)) return
      this.presse = true
    } else this.brouillons.set(cle, { valeur, fini: false, ...reglagesDe(options) })
    this.changer()
    this.prevenir()
  }

  /** L'agent remplit quelque chose : ce qui ne se lisait pas est remplace, un refus d'ecriture est a rejouer. */
  private changer(): void {
    this.refusee = this.illisible = false
    this.le = new Date()
  }

  /** Un brouillon relu, une fois son ecran monte : ses reglages, ou l'aveu qu'il ne se lit plus. */
  reconnaitre<T>(cle: string, depart: T, options: OptionsBrouillon<T> = {}): void {
    const b = this.brouillons.get(cle)
    if (!b?.relu) return
    if (this.seLit(b, depart, options)) this.brouillons.set(cle, { valeur: b.valeur, fini: b.fini, ...reglagesDe(options) })
    else { this.brouillons.delete(cle); this.illisible = true }
    this.prevenir()
  }

  /** La valeur a montrer : celle de depart tant qu'aucune ne se lit. */
  valeur<T>(cle: string, depart: T, options: OptionsBrouillon<T> = {}): T {
    const b = this.brouillons.get(cle)
    return b && (!b.relu || this.seLit(b, depart, options)) ? b.valeur as T : depart
  }

  private seLit<T>(b: Brouillon, depart: T, { lisible, commence }: OptionsBrouillon<T>): boolean {
    if (lisible) return lisible(b.valeur as T)
    if (!memeGenre(depart, b.valeur)) return false
    try { commence?.(b.valeur as T); return true } catch { return false }   // l'ecran ne sait plus parcourir cette valeur
  }

  repere<T>(cle: string, depart: T): T {
    const r = this.reperes.get(cle)
    return r !== undefined && memeGenre(depart, r) ? r as T : depart
  }

  situer(cle: string, valeur: unknown): void {
    this.reperes.set(cle, valeur)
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
    this.changer()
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
    this.presse = true
    this.illisible = false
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
    this.rendu = null
    // Finie, videe ou abandonnee : la saisie suivante est une autre, rien de l'ancienne ne s'en dit plus.
    if (!this.enCours()) { this.revenue = this.aRemettre = false; this.refus = null }
    for (const p of [...this.abonnes]) p()
  }
}

const reglagesDe = <T,>({ commence, resteApresEcriture = false, jamaisGarde, pasEncoreGarde = false }: OptionsBrouillon<T>) =>
  ({ pasEncoreGarde, commence: (commence ?? (() => true)) as Brouillon['commence'], resteApresEcriture, jamaisGarde: jamaisGarde as Brouillon['jamaisGarde'] })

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
 * tient l'ecran en reserve ; il revient aussi quand le programme est rouvert. `cle` nomme l'OBJET quand la saisie est la sienne (« fiche » + groupe et identifiant). `depart` est vide
 * ({}, '', null) : une valeur vide n'est pas un brouillon.
 */
export function useBrouillon<T>(cle: string, depart: T, options?: OptionsBrouillon<T>): [T, (maj: SetStateAction<T>) => void] {
  const saisie = useSaisieCourante()
  // La valeur de depart ne change pas d'un rendu a l'autre (un {} neuf relancerait les effets qui en dependent).
  const initiale = useRef(depart).current
  const reglages = useRef(options)
  reglages.current = options
  const valeur = useSyncExternalStore(saisie.abonner, () => saisie.valeur(cle, initiale, reglages.current))
  useEffect(() => saisie.reconnaitre(cle, initiale, reglages.current), [saisie, cle, initiale])
  const poser = useCallback((maj: SetStateAction<T>) => {
    const avant = saisie.valeur(cle, initiale, reglages.current)
    const apres = typeof maj === 'function' ? (maj as (avant: T) => T)(avant) : maj
    if (!Object.is(avant, apres)) saisie.poser(cle, apres, reglages.current)
  }, [saisie, cle, initiale])
  return [valeur, poser]
}

/**
 * OU EN ETAIT l'agent (la fiche ouverte, l'etape, l'onglet, les criteres), a la place de useState : garde avec la saisie, il revient avec elle.
 * Il ne la commence pas : un ecran ou l'agent n'a rien rempli se rouvre a neuf. N'y range que des identifiants, jamais ce que la base a rendu.
 */
export function useRepere<T>(cle: string, depart: T): [T, (maj: SetStateAction<T>) => void] {
  const saisie = useSaisieCourante()
  const initial = useRef(depart).current
  const valeur = useSyncExternalStore(saisie.abonner, () => saisie.repere(cle, initial))
  const poser = useCallback((maj: SetStateAction<T>) => {
    const avant = saisie.repere(cle, initial)
    const apres = typeof maj === 'function' ? (maj as (avant: T) => T)(avant) : maj
    if (!Object.is(avant, apres)) saisie.situer(cle, apres)
  }, [saisie, cle, initial])
  return [valeur, poser]
}

/** Y a-t-il deja un brouillon sous cette cle ? A lire dans un geste (ouvrir une fiche), pas pendant le rendu. */
export function useBrouillonCommence(): (cle: string) => boolean {
  const saisie = useSaisieCourante()
  return useCallback((cle: string) => saisie.lire(cle) !== undefined, [saisie])
}

/** Pour un ecran qui sait deja si sa fiche a change (data-saisie-tenue sur sa racine) : il le dit. Son contenu n'est pas garde a la fermeture
 *  du programme : c'est useBrouillon qui le rend. */
export function useSaisieEnCours(commencee: boolean): void {
  const saisie = useSaisieCourante()
  useEffect(() => { saisie.poser('saisie en cours', commencee ? true : null, { pasEncoreGarde: true }) }, [saisie, commencee])
}

/** Ce qu'il faut oublier hors de l'ecran quand l'agent choisit « Repartir à vide » (un brouillon tenu par le C#). */
export function useAbandon(oublier: () => void): void {
  const saisie = useSaisieCourante()
  const courant = useRef(oublier)
  courant.current = oublier
  useEffect(() => saisie.surAbandon(() => courant.current()), [saisie])
}

/** A appeler juste avant de poser un changement qui doit partir AUSSITOT : des lignes envoyees, une ligne ecrite. Une seconde d'attente, et un
 *  plantage la ferait rejouer. */
export function useDepotImmediat(): () => void {
  return useSaisieCourante().presser
}

/** Pour un ecran dont l'ecriture ne rend pas de ResultatGeste : a appeler quand elle a reussi. */
export function useFinDeSaisie(): () => void {
  const saisie = useSaisieCourante()
  return useCallback(() => saisie.terminer(), [saisie])
}
