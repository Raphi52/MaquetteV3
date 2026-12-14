// LE CHAT DE JARVITEL (demande du 14/12/2026, conv-2487) : l'echange qui se deplie sous la barre Jarvitel
// (BarreJarvitel.tsx). Jarvitel REPOND : c'est Autowin qui lit le message, le code de RIG et le Brain
// (Pont/ChatJarvitel.cs, par la porte locale d'Autowin), en une a deux minutes (122 s mesurees le 14/12/2026 pour une
// question sur le XAFF). Une question recoit sa reponse ; un defaut de RIG est pris en
// charge par Autowin lui-meme, sans rapport ni formulaire. La capture de l'ecran, prise par la barre AVANT que
// l'echange ne s'ouvre par-dessus, part avec chaque message. Un echange = un fil Autowin, garde jusqu'a la fermeture.
// Les messages se suivent : un message ecrit pendant que Jarvitel repond attend son tour (Autowin refuserait un
// second tour dans le meme fil).

import { Fragment, useEffect, useRef, useState, type FormEvent } from 'react'
import { appeler } from '../pont'
import { PHRASE_AU_PLUS, type EcranOuvert } from './SignalementDefaut'

/** La reponse du pont (Pont/ChatJarvitel.cs, ReponseChat). */
export interface ReponseChat {
  fil: string | null
  texte: string | null
  enCours: boolean
  erreur: string | null
}

/** Un message a faire partir, numerote : la barre en envoie un nouveau a chaque Entree. */
export interface DemandeJarvitel {
  texte: string
  n: number
}

export interface ProprietesChatJarvitel {
  ecran: EcranOuvert
  /** Le nom de la capture prise par la barre au debut de l'echange (ChatJarvitel.Capturer), ou null. */
  capture: string | null
  /** Le dernier message tape dans la barre ; il part une seule fois. */
  demande: DemandeJarvitel | null
  fermer: () => void
}

interface Message {
  de: 'agent' | 'jarvitel' | 'erreur'
  texte: string
}

/** Jarvitel peut travailler plus longtemps que l'attente d'un appel (170 s) : la page relance, au plus autant de fois. */
const RELANCES_AU_PLUS = 3

export function ChatJarvitel({ ecran, capture, demande, fermer }: ProprietesChatJarvitel) {
  const [messages, setMessages] = useState<Message[]>([])
  const [attente, setAttente] = useState(false)
  const [saisie, setSaisie] = useState('')
  const [fil, setFil] = useState<string | null>(null)
  const filCourant = useRef<string | null>(null)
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

  const repondre = async (texte: string): Promise<void> => {
    let r = await appeler<ReponseChat>('ChatJarvitel.Envoyer',
      { fil: filCourant.current, texte, ecran: ecran.nom, codeEcran: ecran.code, capture })
    for (let i = 0; r.enCours && r.fil && i < RELANCES_AU_PLUS && monte.current; i++) {
      filCourant.current = r.fil
      if (monte.current) setFil(r.fil)
      r = await appeler<ReponseChat>('ChatJarvitel.Attendre', r.fil)
    }
    if (r.fil) {
      filCourant.current = r.fil
      if (monte.current) setFil(r.fil)
    }
    if (r.texte) ajouter({ de: 'jarvitel', texte: r.texte })
    else if (r.enCours) ajouter({ de: 'erreur', texte: 'Jarvitel travaille encore. Sa réponse arrivera dans Autowin.' })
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

  const soumettre = (e: FormEvent) => {
    e.preventDefault()
    const texte = saisie
    setSaisie('')
    envoyer(texte)
  }

  const premierMessage = messages.findIndex(m => m.de === 'agent')
  return (
    <>
      <div className="rig-chat__tete">
        <strong>Jarvitel</strong>
        <span className="rig-kicker">Autowin</span>
        {fil && <span className="rig-chat__fil" title="Le fil d’Autowin de cet échange">{fil}</span>}
        <button type="button" className="rig-bouton" onClick={fermer}>Fermer</button>
      </div>
      <div ref={liste} className="rig-chat__liste" role="log" aria-label="Échange avec Jarvitel">
        {messages.length === 0 && !attente && (
          <div className="rig-chat__msg rig-chat__msg--jarvitel">
            Bonjour, je suis Jarvitel. Posez-moi une question sur RIG, ou décrivez un problème : je m’en occupe.
          </div>
        )}
        {messages.map((m, i) => (
          <Fragment key={i}>
            <div className={'rig-chat__msg rig-chat__msg--' + m.de} role={m.de === 'erreur' ? 'alert' : undefined}>
              {m.texte}
            </div>
            {capture && i === premierMessage && <div className="rig-chat__piece">Capture de votre écran jointe</div>}
          </Fragment>
        ))}
        {attente && <div className="rig-chat__msg rig-chat__msg--attente" role="status">Jarvitel réfléchit… (une à deux minutes)</div>}
      </div>
      <form className="rig-chat__saisie" onSubmit={soumettre}>
        <textarea className="rig-saisie-champ__saisie" rows={2} value={saisie} maxLength={PHRASE_AU_PLUS} autoFocus
                  aria-label="Message à Jarvitel" placeholder="Votre message…"
                  onChange={e => setSaisie(e.target.value)}
                  onKeyDown={e => {
                    if (e.key !== 'Enter' || e.shiftKey || e.nativeEvent.isComposing) return
                    e.preventDefault()
                    if (!e.repeat) soumettre(e)
                  }} />
        <button type="submit" className="rig-bouton rig-bouton--fort" disabled={!saisie.trim()}>Envoyer</button>
      </form>
    </>
  )
}
