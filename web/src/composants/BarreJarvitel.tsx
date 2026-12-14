// JARVITEL VIT DANS SA BARRE, AU-DESSUS DES ONGLETS (demande du 14/12/2026, conv-2487) : un champ toujours visible,
// sur TOUTE la largeur de la barre, d'ou l'agent ecrit a Jarvitel depuis n'importe quel ecran. Pleine largeur parce
// qu'en bureau a distance plein ecran la barre de connexion RDP cache le haut-centre : bouton et texte restent a gauche.
// Jarvitel est un CHATBOT : Entree envoie la phrase a Autowin, qui repond (ChatJarvitel.tsx, Pont/ChatJarvitel.cs) ;
// un defaut decrit dans le chat, Autowin le prend en charge lui-meme, sans rapport ni formulaire. Avant d'ouvrir
// l'echange, la barre capture l'ecran tel que l'agent le voit : la capture part avec ses messages. L'echange se deplie
// JUSTE DESSOUS, sans voile : l'ecran ouvert reste utilisable. Tant qu'il est ouvert, une phrase de la barre continue
// le meme echange. Le bouton « Jarvitel » ouvre (ou referme) le chat sans rien ecrire ; Echap et « Fermer » le
// referment. Le drapeau de l'accueil et Ctrl Maj D gardent le formulaire direct (SignalementDefaut.tsx). Un appui sur
// la barre HORS du champ deplace la fenetre, comme sur la barre des onglets (BarreRig.tsx).

import { useCallback, useEffect, useRef, useState, type FormEvent } from 'react'
import { arreter, type GesteIle } from '../accueil/types'
import { appeler } from '../pont'
import { ecouterEchapDabord } from '../plan/clavier'
import { ChatJarvitel, type DemandeJarvitel } from './ChatJarvitel'
import { PHRASE_AU_PLUS, type EcranOuvert } from './SignalementDefaut'

export interface ProprietesBarreJarvitel {
  /** L'ecran ouvert sous la barre : l'echange part de lui. */
  ecran: EcranOuvert
  geste: (g: GesteIle) => void
}

interface Echange {
  ecran: EcranOuvert
  /** La capture prise a l'ouverture (Pont/ChatJarvitel.cs, Capturer), ou null. */
  capture: string | null
  /** Un echange ferme puis rouvert est un echange neuf : un autre fil Autowin. */
  numero: number
}

/** Capture l'ecran avant que l'echange ne le couvre ; sans capture, le message part quand meme. */
async function capturer(): Promise<string | null> {
  try { return await appeler<string | null>('ChatJarvitel.Capturer') }
  catch { return null }
}

export function BarreJarvitel({ ecran, geste }: ProprietesBarreJarvitel) {
  const [saisie, setSaisie] = useState('')
  const [echange, setEchange] = useState<Echange | null>(null)
  const [demande, setDemande] = useState<DemandeJarvitel | null>(null)
  const numero = useRef(0)
  const ouverture = useRef(false)
  const ouvrir = async (premier: string) => {
    if (ouverture.current) return
    ouverture.current = true
    try {
      const capture = await capturer()
      setEchange({ ecran, capture, numero: ++numero.current })
      setDemande(premier ? { texte: premier, n: numero.current * 1000 } : null)
    } finally { ouverture.current = false }
  }
  const fermer = useCallback(() => { setEchange(null); setDemande(null) }, [])

  // Echap ferme l'echange seul : l'ecran ou l'affaire dessous restent ouverts.
  const ouvert = echange !== null
  useEffect(() => (ouvert ? ecouterEchapDabord(fermer) : undefined), [ouvert, fermer])

  const envoyer = (e: FormEvent) => {
    e.preventDefault()
    const texte = saisie.trim()
    if (!texte) return
    setSaisie('')
    if (echange) setDemande(d => ({ texte, n: (d?.n ?? numero.current * 1000) + 1 }))
    else void ouvrir(texte)
  }

  return (
    <div className="rig-jarvitel" onMouseDown={() => geste({ nom: 'deplacer', valeur: null })}>
      <div className="rig-jarvitel__zone" onMouseDown={arreter}>
        <form className="rig-jarvitel__champ" onSubmit={envoyer}>
          <button type="button" className="rig-jarvitel__nom" aria-haspopup="dialog" aria-expanded={ouvert}
                  title={ouvert ? 'Refermer l’échange avec Jarvitel' : 'Ouvrir le chat de Jarvitel'}
                  onClick={() => (ouvert ? fermer() : void ouvrir(''))}>
            <svg viewBox="0 0 16 16" aria-hidden="true" fill="none" stroke="currentColor"
                 strokeWidth="1.4" strokeLinecap="round" strokeLinejoin="round">
              <path d="M5 2h6a3 3 0 0 1 3 3v4a3 3 0 0 1-3 3H7l-4 2 .7-2.3A3 3 0 0 1 2 9V5a3 3 0 0 1 3-3Z M5 6h6 M5 8.5h3.5" />
            </svg>
            Jarvitel
          </button>
          <input className="rig-jarvitel__saisie" type="text" value={saisie} maxLength={PHRASE_AU_PLUS}
                 aria-label="Écrire à Jarvitel" autoComplete="off" spellCheck
                 placeholder="Une question, un problème ? Écrivez à Jarvitel…"
                 onChange={e => setSaisie(e.target.value)} />
          <button type="submit" className="rig-jarvitel__envoyer" aria-label="Demander à Jarvitel"
                  title="Demander à Jarvitel (Entrée)" disabled={!saisie.trim()}>
            <svg viewBox="0 0 16 16" aria-hidden="true" fill="none" stroke="currentColor"
                 strokeWidth="1.5" strokeLinecap="round" strokeLinejoin="round">
              <path d="M13 3.5v4.5a2 2 0 0 1-2 2H3.5M6.5 7 3.5 10l3 3" />
            </svg>
          </button>
        </form>
        {echange && (
          <section className="rig-impression rig-jarvitel__panneau" role="dialog" aria-label="Jarvitel">
            <ChatJarvitel key={echange.numero} ecran={echange.ecran} capture={echange.capture} demande={demande} fermer={fermer} />
          </section>
        )}
      </div>
    </div>
  )
}
