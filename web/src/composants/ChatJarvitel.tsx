// LE CHAT DE JARVITEL (demande du 14/12/2026, conv-2487) : l'echange qui se deplie sous la barre Jarvitel
// (BarreJarvitel.tsx). Jarvitel REPOND : c'est Autowin qui lit le message, le code de RIG et le Brain, en une a deux
// minutes (122 s mesurees le 14/12/2026 pour une question sur le XAFF). Une question recoit sa reponse ; un defaut de RIG
// est pris en charge par Autowin lui-meme, sans rapport ni formulaire. La capture de l'ecran, prise par la barre AVANT que
// l'echange ne s'ouvre par-dessus, part avec le premier message. Un echange = un fil Autowin, garde jusqu'a la fermeture.
// PAR LE SERVEUR RIG (plan-9741df71 « Jarvitel chez les greffiers », lot 3, 19/12/2026) : Pont/ChatJarvitel.cs depose le
// message sur le serveur, et un relais pose a cote d'Autowin vient l'y prendre. Sans relais vivant, la fenetre dit
// « Jarvitel n'est pas joignable pour le moment » : le message est garde au serveur, part au retour du relais, et la page
// continue d'attendre sa reponse (ReponseChat.joignable).
// Les messages se suivent : un message ecrit pendant que Jarvitel repond attend son tour (Autowin refuserait un
// second tour dans le meme fil). L'echange n'a PAS de champ a lui : chaque message vient de la barre, seule saisie
// (demande du 14/12/2026, conv-2544). Un echange rouvert depuis « Conversations » (HistoriqueJarvitel.tsx) reprend
// ses messages et son fil : la barre le continue la ou il s'etait arrete (conv-2655). L'agent ne connait pas Autowin :
// la fenetre n'en ecrit jamais le nom, et montre le numero de SA conversation, pas celui du fil (conv-2674).
// Jarvitel FAIT aussi le travail du greffe (plan « Jarvitel agit dans RIG », lot 3, 18/12/2026) : chaque ecriture qu'il
// demande arrive ici comme une carte Confirmer / Refuser (ConfirmationJarvitel.tsx), a sa place dans l'echange, et y
// reste comme trace. Une tache peut durer bien plus qu'un tour ordinaire (170 s) : la page attend tant que le tour tourne,
// sans message d'erreur, et dit « Jarvitel travaille… » passe ce delai.

import { useEffect, useRef, useState } from 'react'
import { appeler } from '../pont'
import { ConfirmationJarvitel, type ConfirmationJarvitel as Confirmation, type DecisionJarvitel } from './ConfirmationJarvitel'
import type { EcranOuvert } from './SignalementDefaut'
import { Intitule } from './Vignette'

/** La reponse du pont (Pont/ChatJarvitel.cs, ReponseChat). */
export interface ReponseChat {
  /** La conversation de l'agent, a renvoyer avec le message suivant ; null tant que Jarvitel ne l'a pas ouverte. */
  fil: string | null
  texte: string | null
  enCours: boolean
  erreur: string | null
  /** Le numero de la conversation de l'agent (1 pour sa premiere), ou null tant que rien n'est note. */
  numero: number | null
  /** L'echange du serveur, a renvoyer avec le message suivant ; null si rien n'est parti. */
  echange: number | null
  /** Le message depose, dont la page reprend l'attente (ChatJarvitel.Attendre) tant que enCours ; null si rien n'est parti. */
  message: number | null
  /** Faux : Jarvitel n'est pas joignable (aucun relais vivant), le message attend au serveur et partira a son retour. */
  joignable: boolean
}

/** Au-dela, une reponse qui tarde est une tache : « Jarvitel travaille… » (le --delai d'un tour d'Autowin, ChatJarvitel.AttenteS). */
export const REFLEXION_MS = 170_000

/** Ce que la fenetre dit tant que Jarvitel n'est pas joignable : le message est garde, il partira. */
export const INJOIGNABLE = "Jarvitel n'est pas joignable pour le moment. Votre message est gardé : il partira dès son retour."

/** Un message a faire partir, numerote : la barre en envoie un nouveau a chaque Entree. */
export interface DemandeJarvitel {
  texte: string
  n: number
}

/** Une ecriture que l'agent a confirmee et que Jarvitel a jouee (Pont/HistoriqueJarvitel.cs, MessageEchange « ecriture ») :
 *  le resume que la carte montrait, ce qu'elle a donne et quand. */
export interface EcritureConfirmee {
  de: 'ecriture'
  texte: string
  resultat: string | null
  instant: string
}

/** Un echange passe, rouvert depuis la liste des conversations : son fil Autowin, ce que l'agent y a lu et les ecritures confirmees. */
export interface RepriseJarvitel {
  fil: string
  numero: number
  messages: ({ de: 'agent' | 'jarvitel', texte: string } | EcritureConfirmee)[]
}

export interface ProprietesChatJarvitel {
  ecran: EcranOuvert
  /** Le nom de la capture prise par la barre au debut de l'echange (ChatJarvitel.Capturer), ou null. */
  capture: string | null
  /** Le dernier message tape dans la barre ; il part une seule fois. */
  demande: DemandeJarvitel | null
  /** L'echange passe a continuer, ou rien pour un echange neuf. */
  reprise?: RepriseJarvitel | undefined
  /** Les demandes d'ecriture de Jarvitel (BarreJarvitel.tsx) : celles qui attendent a l'ouverture, puis chaque nouvelle. */
  confirmations?: Confirmation[]
  decidee?: (id: string, decision: DecisionJarvitel) => void
  /** Ce message n'est pas parti : la barre le garde. */
  nonParti?: (texte: string) => void
  fermer: () => void
}

/** Un message de l'echange, ou la place d'une carte Confirmer / Refuser (son contenu vient des confirmations). */
type Message =
  | { de: 'agent' | 'jarvitel' | 'erreur', texte: string }
  | { de: 'confirmation', id: string }
  | EcritureConfirmee

const heure = new Intl.DateTimeFormat('fr-FR', { dateStyle: 'short', timeStyle: 'short' })

const AUCUNE: Confirmation[] = []

export function MarqueJarvitel() {
  return (
    <svg className="rig-chat__marque" viewBox="0 0 24 24" aria-hidden="true">
      <path fill="currentColor" d="M2 8a6 6 0 0 1 6-6h8a6 6 0 0 1 6 6v6a6 6 0 0 1-6 6h-5.8l-5.9 3 .6-4A6 6 0 0 1 2 14Z" />
      <path fill="none" stroke="var(--rig-surface)" strokeWidth="2.1" strokeLinecap="round" d="M10 7h6m-2 0v5.5a3 3 0 0 1-5.8 1.1" />
    </svg>
  )
}

function CaptureJointe() {
  return (
    <span className="rig-chat__piece">
      <svg width="14" height="14" viewBox="0 0 24 24" aria-hidden="true" fill="none" stroke="currentColor"
           strokeWidth="1.8" strokeLinecap="round" strokeLinejoin="round">
        <path d="m8 12.5 7.8-7.8a3.7 3.7 0 0 1 5.2 5.2L10.8 20a5.2 5.2 0 0 1-7.4-7.4L14 2m3 6-9.2 9a1.7 1.7 0 0 1-2.4-2.4L14 6" />
      </svg>
      Capture de votre écran jointe
    </span>
  )
}

/** Seuls les passages entre ** ressortent. Le contenu reste du texte, meme s'il contient des balises. */
function texteReponse(texte: string) {
  return texte.split(/\*\*([^*\n]+)\*\*/g).map((partie, i) => i % 2 ? <strong key={i}>{partie}</strong> : partie)
}

function ReponseJarvitel({ de, texte }: { de: 'jarvitel' | 'erreur' | 'attente'; texte: string }) {
  const role = de === 'erreur' ? 'alert' : de === 'attente' ? 'status' : undefined
  return (
    <div className={'rig-chat__reponse rig-chat__msg--' + de} role={role}>
      <MarqueJarvitel />
      <span>{de === 'jarvitel' ? texteReponse(texte) : texte}</span>
    </div>
  )
}

export function ChatJarvitel({ ecran, capture, demande, reprise, confirmations = AUCUNE, decidee, nonParti, fermer }: ProprietesChatJarvitel) {
  const [messages, setMessages] = useState<Message[]>(() => reprise?.messages ?? [])
  const [attente, setAttente] = useState(false)
  const [travaille, setTravaille] = useState(false)
  const [injoignable, setInjoignable] = useState(false)
  const [numero, setNumero] = useState<number | null>(reprise?.numero ?? null)
  const filCourant = useRef<string | null>(reprise?.fil ?? null)
  const echangeCourant = useRef<number | null>(null)
  /** Depuis quand Jarvitel a le message en main : l'envoi, ou son retour s'il n'etait pas joignable. */
  const depuis = useRef(0)
  const aEnvoyer = useRef<string[]>([])
  const occupe = useRef(false)
  const monte = useRef(true)
  const derniere = useRef(0)
  const liste = useRef<HTMLDivElement>(null)
  /** Les cartes deja placees ; null avant la premiere lecture : seules les demandes qui ATTENDENT entrent alors. */
  const placees = useRef<Set<string> | null>(null)

  useEffect(() => {
    monte.current = true
    return () => { monte.current = false }
  }, [])

  const ajouter = (m: Message) => { if (monte.current) setMessages(l => [...l, m]) }

  const suivre = (r: ReponseChat) => {
    if (r.fil) filCourant.current = r.fil
    if (r.echange) echangeCourant.current = r.echange
    const sansRelais = r.enCours && r.joignable === false
    if (sansRelais) depuis.current = Date.now()
    if (!monte.current) return
    if (r.numero) setNumero(r.numero)
    setInjoignable(sansRelais)
    setTravaille(r.enCours && Date.now() - depuis.current > REFLEXION_MS)
  }

  const repondre = async (texte: string): Promise<void> => {
    depuis.current = Date.now()
    let r: ReponseChat
    try {
      r = await appeler<ReponseChat>('ChatJarvitel.Envoyer',
        { fil: filCourant.current, echange: echangeCourant.current, texte, ecran: ecran.nom, codeEcran: ecran.code, capture })
    } catch (e) { nonParti?.(texte); throw e }
    suivre(r)
    if (!r.message && !r.texte && !r.enCours) nonParti?.(texte)
    // La reponse depasse souvent une attente du serveur (25 s), une tache bien davantage, et sans relais vivant le message
    // attend son retour : la page reprend l'attente du MEME message tant qu'il n'a pas sa reponse. Seule une reponse, une
    // erreur ou la fermeture de l'echange l'arrete ; rien n'est renvoye.
    while (r.enCours && r.message && monte.current) {
      r = await appeler<ReponseChat>('ChatJarvitel.Attendre', r.message)
      suivre(r)
    }
    if (r.texte) ajouter({ de: 'jarvitel', texte: r.texte })
    else if (r.enCours) ajouter({ de: 'erreur', texte: 'Jarvitel travaille encore. Réécrivez-lui dans quelques minutes.' })
    else ajouter({ de: 'erreur', texte: r.erreur ?? 'Jarvitel n’a pas répondu.' })
  }

  const traiter = async () => {
    if (occupe.current) return
    occupe.current = true
    setAttente(true)
    try {
      for (let texte = aEnvoyer.current.shift(); texte !== undefined && monte.current; texte = aEnvoyer.current.shift()) {
        try { await repondre(texte) }
        catch (e) { ajouter({ de: 'erreur', texte: e instanceof Error ? e.message : String(e) }) }
      }
    } finally {
      occupe.current = false
      if (monte.current) { setAttente(false); setTravaille(false); setInjoignable(false) }
    }
  }

  const envoyer = (texte: string) => {
    const propre = texte.trim()
    if (!propre) return
    ajouter({ de: 'agent', texte: propre })
    aEnvoyer.current.push(propre)
    void traiter()
  }

  // Chaque message de la barre part une fois, meme quand React rejoue l'effet.
  useEffect(() => {
    if (!demande || demande.n === derniere.current) return
    derniere.current = demande.n
    envoyer(demande.texte)
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [demande])

  // Chaque demande d'ecriture prend sa place dans l'echange a son arrivee, et la garde apres la decision.
  useEffect(() => {
    const deja = placees.current
    const neuves = confirmations.filter(c => deja ? !deja.has(c.demande.id) : c.decision.etat === 'attente')
    placees.current = new Set([...(deja ?? []), ...confirmations.map(c => c.demande.id)])
    if (neuves.length) setMessages(l => [...l, ...neuves.map(c => ({ de: 'confirmation' as const, id: c.demande.id }))])
  }, [confirmations])

  useEffect(() => {
    const l = liste.current
    if (l) l.scrollTop = l.scrollHeight
  }, [messages, attente])

  return (
    <>
      <div className="rig-chat__tete">
        <strong className="rig-chat__titre"><MarqueJarvitel />Jarvitel</strong>
        {numero && <span className="rig-chat__fil"><Intitule balise="span" className="rig-kicker">Conversation</Intitule> n° {numero}</span>}
        <button type="button" className="rig-chat__fermer" onClick={fermer}>Fermer</button>
      </div>
      <div ref={liste} className="rig-chat__liste" role="log" aria-label="Échange avec Jarvitel">
        {messages.map((m, i) => {
          if (m.de === 'confirmation') {
            const c = confirmations.find(x => x.demande.id === m.id)
            return c && (
              <div className="rig-chat__reponse rig-chat__msg--confirmation" key={'c-' + m.id}>
                <MarqueJarvitel />
                <ConfirmationJarvitel confirmation={c} decidee={decidee ?? (() => {})} />
              </div>
            )
          }
          if (m.de === 'ecriture') {
            return (
              <div className="rig-chat__reponse rig-chat__msg--jarvitel rig-chat__msg--ecriture" key={i}>
                <MarqueJarvitel />
                <span>
                  <strong>Écriture confirmée</strong> · <time dateTime={m.instant}>{heure.format(new Date(m.instant))}</time>
                  <br />{m.texte}
                  {m.resultat && <><br />Résultat : {m.resultat}</>}
                </span>
              </div>
            )
          }
          return m.de === 'agent' ? (
            <div className="rig-chat__msg--agent" key={i}>
              <span>{m.texte}</span>
              {capture && i === 0 && <CaptureJointe />}
            </div>
          ) : <ReponseJarvitel key={i} de={m.de} texte={m.texte} />
        })}
        {attente && <ReponseJarvitel de="attente" texte={injoignable ? INJOIGNABLE
          : travaille ? 'Jarvitel travaille…' : 'Jarvitel réfléchit… (une à deux minutes)'} />}
      </div>
    </>
  )
}
