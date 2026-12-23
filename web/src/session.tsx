// ECRANS A SESSION : l'etat de l'ecran vit dans son pont C#, React l'affiche.
//
// Pourquoi (lot 2, 18/11/2026, Requisitions et Commandes web) : l'etat de ces
// ecrans est fait d'objets de Metier/ que Metier/ modifie lui-meme
// (TraitementCommandes.Appliquer valide une CommandeRecue, CommandeRequi
// calcule sa fraicheur, CommandeWeb passe « Traitee »), et presque chaque
// valeur affichee sort d'une regle de Metier/. Recopier cet etat dans React
// aurait recopie les regles. Le @code de l'ecran Blazor est donc deplace TEL
// QUEL dans une classe de session de Pont/<Ecran>.cs ; React ne tient que la
// VUE que la session lui rend, et lui remonte chaque geste.
//
// Le contrat d'un pont a session (trois methodes [JSInvokable]) :
//   <Ecran>.Ouvrir()                     -> la vue, avec l'identifiant de session
//   <Ecran>.Agir(session, geste, valeur) -> la vue apres le geste
//   <Ecran>.Fermer(session)              -> la session est oubliee
//
// ELLE SURVIT A LA FERMETURE DU PROGRAMME (22/12/2026, plan-faba250a, lot 7). La vue dit ce que l'agent a rempli et ou il en etait
// (`saisie`, Pont/SessionsEcran.cs : SaisieDeSession) ; ce module le range dans la saisie de l'ecran (useBrouillon, useRepere), donc par
// le meme envoi et le meme effacement que les autres ecrans. S'il y en a une, l'ecran s'ouvre par une quatrieme methode :
//   <Ecran>.Rouvrir(saisie)              -> la vue, la base relue et la saisie reposee dessus
// Sans saisie, c'est Ouvrir, comme avant. L'ecran pose data-saisie-tenue sur sa racine.
//
// Ce module ne parle pas au C# lui-meme : chaque ecran lui passe ses propres
// appels a pont.ts (regles.test.ts verifie qu'un ecran n'appelle que SON pont).

import { useCallback, useEffect, useLayoutEffect, useRef, useState, type InputHTMLAttributes } from 'react'
import { useBrouillon, useDepotImmediat, useFinDeSaisie, useRepere } from './brouillons'

/** Ce que l'agent a rempli dans une session, et ou il en etait : des identifiants et des champs changes (Pont/SessionsEcran.cs). */
export interface SaisieDeSession {
  rempli: unknown
  ou?: unknown
  /** A la reprise : le geste qui enregistrait (`ecrit`) est parti, sa reponse n'est jamais arrivee. */
  envoi?: string
}

/** Toute vue rendue par un pont a session porte l'identifiant de sa session, et ce que l'agent y a rempli (null : rien a garder). */
export interface VueDeSession {
  session: string
  saisie?: SaisieDeSession | null
}

/** Les trois appels du pont d'un ecran a session (voir l'en-tete). */
export interface PontDeSession<V extends VueDeSession> {
  ouvrir: () => Promise<V>
  /** La session rouverte avec ce que l'agent avait rempli : la base est relue, rien n'est enregistre tout seul. */
  rouvrir: (saisie: SaisieDeSession) => Promise<V>
  agir: (session: string, geste: string, valeur: unknown) => Promise<V>
  fermer: (session: string) => Promise<unknown>
  /** Ce geste a-t-il ENREGISTRE la saisie, d'apres la vue qu'il a rendue ? La session ne rend pas de ResultatGeste (src/brouillons.tsx). */
  finit?: (geste: string, vue: V) => boolean
  /** Ce geste CREE-t-il quelque chose qu'une seconde fois creerait en double ? S'il reste sans reponse, la session rouverte l'apprend. */
  ecrit?: (geste: string) => boolean
}

/** Remonte un geste a la session : le nom du geste et sa valeur (absente = null). */
export type Geste = (geste: string, valeur?: unknown) => void

function signaler(erreur: unknown): void {
  console.error('[pont] appel en echec', erreur)
}

/** Le meme contenu, dans quelque ordre que ses cles reviennent de la base (elle les range par nom). */
const enTexte = (v: unknown) => JSON.stringify(v, (_, x: unknown) => (typeof x === 'object' && x !== null && !Array.isArray(x)
  ? Object.fromEntries(Object.entries(x).sort(([a], [b]) => (a < b ? -1 : 1))) : x))
const memeJson = (a: unknown, b: unknown) => enTexte(a) === enTexte(b)

/**
 * La saisie d'une session, rangee avec celles des autres ecrans : `reprise` a donner a la session qui s'ouvre (null : rien), `suivre` a chaque
 * vue. useSession l'emploie ; un ecran dont la session est ouverte par la coquille (EcranTachesLot) l'appelle lui-meme.
 */
export function useSaisieDeSession(): { reprise: () => SaisieDeSession | null; suivre: (vue: VueDeSession) => void; envoyer: (geste: string) => void } {
  const [rempli, setRempli] = useBrouillon<unknown>('session', null)
  const [ou, setOu] = useRepere<unknown>('session', null)
  const [envoi, setEnvoi] = useRepere<string | null>('session en envoi', null)
  const presser = useDepotImmediat()
  const courant = useRef({ rempli, ou, envoi })
  courant.current = { rempli, ou, envoi }
  const reprise = useCallback(() => {
    const c = courant.current
    return c.rempli === null ? null : { rempli: c.rempli, ...(c.ou === null ? {} : { ou: c.ou }), ...(c.envoi === null ? {} : { envoi: c.envoi }) }
  }, [])
  // La meme saisie rendue par un geste qui ne la touche pas ne se repose pas : elle n'est pas plus recente pour autant.
  const suivre = useCallback(({ saisie }: VueDeSession) => {
    const c = courant.current
    const neuf = { rempli: saisie?.rempli ?? null, ou: saisie?.ou ?? null, envoi: null }
    setEnvoi(null)
    if (!memeJson(c.ou, neuf.ou)) setOu(neuf.ou)
    if (!memeJson(c.rempli, neuf.rempli)) setRempli(neuf.rempli)
    courant.current = neuf
  }, [setRempli, setOu, setEnvoi])
  const envoyer = useCallback((geste: string) => { presser(); setEnvoi(geste) }, [presser, setEnvoi])
  return { reprise, suivre, envoyer }
}

/**
 * Ouvre une session au montage, la ferme au demontage, et rend [vue, geste, reprise] ; `reprise` : elle s'est rouverte avec une saisie
 * gardee, l'ecran n'y rejoue donc pas ses gestes d'ouverture (la recherche de l'affaire d'ou il vient).
 * `vue` reste null tant que le pont n'a pas repondu : l'ecran n'affiche alors
 * rien plutot qu'un etat faux.
 *
 * Seule la reponse du DERNIER geste est appliquee : les appels partent et sont
 * traites dans l'ordre, la derniere vue contient donc l'effet des precedents.
 * Une frappe rapide (« ab ») ne fait pas reapparaitre la vue de « a ».
 * `pont` doit etre une constante du module (sinon la session se rouvre a chaque rendu).
 */
export function useSession<V extends VueDeSession>(pont: PontDeSession<V>): [V | null, Geste, boolean] {
  const [vue, setVue] = useState<V | null>(null)
  const [rouverte, setRouverte] = useState(false)
  const [illisible, setIllisible] = useState<{ erreur: unknown } | null>(null)
  const session = useRef<string | null>(null)
  const dernier = useRef(0)
  const finDeSaisie = useFinDeSaisie()
  const { reprise, suivre, envoyer } = useSaisieDeSession()

  useEffect(() => {
    let demonte = false
    const numero = ++dernier.current
    const gardee = reprise()
    ;(gardee ? pont.rouvrir(gardee) : pont.ouvrir()).then((v) => {
      if (demonte) { pont.fermer(v.session).catch(signaler); return }
      session.current = v.session
      if (numero !== dernier.current) return
      suivre(v)
      setRouverte(gardee !== null)
      setVue(v)
    }, (erreur: unknown) => {
      signaler(erreur)
      if (gardee && !demonte) setIllisible({ erreur })
    })
    return () => {
      demonte = true
      const s = session.current
      session.current = null
      if (s) pont.fermer(s).catch(signaler)
    }
  }, [pont, reprise, suivre])

  const geste = useCallback<Geste>((nom, valeur) => {
    const s = session.current
    if (!s) return
    const numero = ++dernier.current
    if (pont.ecrit?.(nom)) envoyer(nom)
    pont.agir(s, nom, valeur ?? null).then((v) => {
      if (session.current !== s) return
      if (pont.finit?.(nom, v)) finDeSaisie()
      if (numero !== dernier.current) return
      suivre(v)
      setVue(v)
    }, signaler)
  }, [pont, finDeSaisie, suivre, envoyer])

  // Une saisie que la session ne sait plus lire : le cadre rouvre l'ecran a vide et le dit (Procedure.tsx, LectureDeLaSaisie).
  if (illisible) throw illisible.erreur

  return [vue, geste, rouverte]
}

type AttributsSaisie = Omit<InputHTMLAttributes<HTMLInputElement>, 'value' | 'defaultValue' | 'onChange' | 'onInput'>

export interface ProprietesSaisie extends AttributsSaisie {
  /** La valeur tenue par la session (texte, ou nombre / date deja mis en forme). */
  valeur: string
  /**
   * Quand la saisie remonte : 'input' a chaque frappe (le `@bind:event="oninput"`
   * de Blazor), 'change' a la sortie du champ ou sur Entree (le `@bind` seul).
   */
  quand?: 'input' | 'change'
  changer: (valeur: string) => void
  /**
   * Facultatif, en plus de `changer` a chaque frappe : la sortie du champ ou
   * Entree (l'evenement « change »). Pour un champ du .razor qui portait a la
   * fois @oninput et @onchange (saisie guidee : apercu en direct, puis
   * enregistrement et journal).
   */
  finir?: (valeur: string) => void
}

/**
 * Un <input> dont la valeur vit dans la session, avec la regle de Blazor :
 * le champ n'est reecrit QUE quand la valeur de la session CHANGE. Une saisie
 * que la session refuse (un nombre illisible) reste donc affichee telle quelle,
 * et la frappe n'est jamais ecrasee par une reponse en retard.
 */
export function Saisie({ valeur, quand = 'input', changer, finir, ...attributs }: ProprietesSaisie) {
  const champ = useRef<HTMLInputElement>(null)
  const changerCourant = useRef(changer)
  const finirCourant = useRef(finir)

  // useLayoutEffect, pas useEffect, pour TOUT ce qui branche le « change »
  // (19/11/2026) : il tourne pendant que React ecrit le champ dans la page. Un
  // useEffect peut etre repousse a une tache suivante (rendu hors act de plus
  // de 5 ms, machine chargee) : le champ etait alors a l'ecran sans ecoute, et
  // un « change » tire entre les deux etait perdu (test instable « volet
  // Articles » ; session.test.tsx le rejoue avec un rendu lent).
  useLayoutEffect(() => { changerCourant.current = changer }, [changer])
  useLayoutEffect(() => { finirCourant.current = finir }, [finir])

  // Meme course pour la valeur (21/11/2026) : dans un useEffect repousse, le
  // reste de la vue (compte rendu) etait a l'ecran avec l'ancienne valeur dans
  // le champ (test instable « Actualites », rejoue par session.test.tsx).
  useLayoutEffect(() => {
    const el = champ.current
    if (el && el.value !== valeur) el.value = valeur
  }, [valeur])

  // L'evenement « change » du navigateur : React n'en donne pas (son onChange
  // suit chaque frappe). C'est celui que le `@bind` de Blazor ecoutait.
  useLayoutEffect(() => {
    const el = champ.current
    if (!el || quand !== 'change') return
    const surChange = () => changerCourant.current(el.value)
    el.addEventListener('change', surChange)
    return () => el.removeEventListener('change', surChange)
  }, [quand])

  const aFinir = finir !== undefined
  useLayoutEffect(() => {
    const el = champ.current
    if (!el || !aFinir) return
    const surFin = () => finirCourant.current?.(el.value)
    el.addEventListener('change', surFin)
    return () => el.removeEventListener('change', surFin)
  }, [aFinir])

  return (
    <input ref={champ} defaultValue={valeur} {...attributs}
           onInput={quand === 'input' ? (e) => changer(e.currentTarget.value) : undefined} />
  )
}
