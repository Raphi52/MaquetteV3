// LE CHAT DE JARVITEL (demande du 14/12/2026, conv-2487) : l'echange qui se deplie sous la barre Jarvitel
// (BarreJarvitel.tsx). Jarvitel REPOND : c'est Autowin qui lit le message, le code de RIG et le Brain
// (Pont/ChatJarvitel.cs, par la porte locale d'Autowin), en une a deux minutes (122 s mesurees le 14/12/2026 pour une
// question sur le XAFF). Une question recoit sa reponse ; un defaut de RIG est pris en
// charge par Autowin lui-meme, sans rapport ni formulaire. La capture de l'ecran, prise par la barre AVANT que
// l'echange ne s'ouvre par-dessus, part avec chaque message. Un echange = un fil Autowin, garde jusqu'a la fermeture.
// Les messages se suivent : un message ecrit pendant que Jarvitel repond attend son tour (Autowin refuserait un
// second tour dans le meme fil). L'echange n'a PAS de champ a lui : chaque message vient de la barre, seule saisie
// (demande du 14/12/2026, conv-2544). Un echange rouvert depuis « Conversations » (HistoriqueJarvitel.tsx) reprend
// ses messages et son fil : la barre le continue la ou il s'etait arrete (conv-2655). L'agent ne connait pas Autowin :
// la fenetre n'en ecrit jamais le nom, et montre le numero de SA conversation, pas celui du fil (conv-2674).

import { useEffect, useRef, useState } from 'react'
import { appeler } from '../pont'
import type { EcranOuvert } from './SignalementDefaut'

/** La reponse du pont (Pont/ChatJarvitel.cs, ReponseChat). */
export interface ReponseChat {
  fil: string | null
  texte: string | null
  enCours: boolean
  erreur: string | null
  /** Le numero de la conversation de l'agent (1 pour sa premiere), ou null tant que rien n'est note. */
  numero: number | null
}

/** Un message a faire partir, numerote : la barre en envoie un nouveau a chaque Entree. */
export interface DemandeJarvitel {
  texte: string
  n: number
}

/** Un echange passe, rouvert depuis la liste des conversations : son fil Autowin et ce que l'agent y a lu. */
export interface RepriseJarvitel {
  fil: string
  numero: number
  messages: { de: 'agent' | 'jarvitel', texte: string }[]
}

export interface ProprietesChatJarvitel {
  ecran: EcranOuvert
  /** Le nom de la capture prise par la barre au debut de l'echange (ChatJarvitel.Capturer), ou null. */
  capture: string | null
  /** Le dernier message tape dans la barre ; il part une seule fois. */
  demande: DemandeJarvitel | null
  /** L'echange passe a continuer, ou rien pour un echange neuf. */
  reprise?: RepriseJarvitel | undefined
  fermer: () => void
}

interface Message {
  de: 'agent' | 'jarvitel' | 'erreur'
  texte: string
}

/** Jarvitel peut travailler plus longtemps que l'attente d'un appel (170 s) : la page relance, au plus autant de fois. */
const RELANCES_AU_PLUS = 3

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

export function ChatJarvitel({ ecran, capture, demande, reprise, fermer }: ProprietesChatJarvitel) {
  const [messages, setMessages] = useState<Message[]>(() => reprise?.messages ?? [])
  const [attente, setAttente] = useState(false)
  const [numero, setNumero] = useState<number | null>(reprise?.numero ?? null)
  const filCourant = useRef<string | null>(reprise?.fil ?? null)
  const aEnvoyer = useRef<string[]>([])
  const occupe = useRef(false)
  const monte = useRef(true)
  const derniere = useRef(0)
  const liste = useRef<HTMLDivElement>(null)

  useEffect(() => {
    monte.current = true
    return () => { monte.current = false }
  }, [])

  const ajouter = (m: Message) => { if (monte.current) setMessages(l => [...l, m]) }

  const suivre = (r: ReponseChat) => {
    if (r.fil) filCourant.current = r.fil
    if (r.numero && monte.current) setNumero(r.numero)
  }

  const repondre = async (texte: string): Promise<void> => {
    let r = await appeler<ReponseChat>('ChatJarvitel.Envoyer',
      { fil: filCourant.current, texte, ecran: ecran.nom, codeEcran: ecran.code, capture })
    suivre(r)
    for (let i = 0; r.enCours && r.fil && i < RELANCES_AU_PLUS && monte.current; i++) {
      r = await appeler<ReponseChat>('ChatJarvitel.Attendre', r.fil)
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
      if (monte.current) setAttente(false)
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

  useEffect(() => {
    const l = liste.current
    if (l) l.scrollTop = l.scrollHeight
  }, [messages, attente])

  return (
    <>
      <div className="rig-chat__tete">
        <strong className="rig-chat__titre"><MarqueJarvitel />Jarvitel</strong>
        {numero && <span className="rig-chat__fil"><span className="rig-kicker">Conversation</span> n° {numero}</span>}
        <button type="button" className="rig-chat__fermer" onClick={fermer}>Fermer</button>
      </div>
      <div ref={liste} className="rig-chat__liste" role="log" aria-label="Échange avec Jarvitel">
        {messages.map((m, i) => m.de === 'agent' ? (
          <div className="rig-chat__msg--agent" key={i}>
            <span>{m.texte}</span>
            {capture && i === 0 && <CaptureJointe />}
          </div>
        ) : <ReponseJarvitel key={i} de={m.de} texte={m.texte} />)}
        {attente && <ReponseJarvitel de="attente" texte="Jarvitel réfléchit… (une à deux minutes)" />}
      </div>
    </>
  )
}
