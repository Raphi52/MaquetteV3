// LES CONVERSATIONS AVEC JARVITEL (demande du 16/12/2026, conv-2655) : « a cote du bouton carnet faut un bouton pour
// voir toutes les conversations que j'ai eu avec jarvitel ». Le bouton « Conversations » de la barre (BarreJarvitel.tsx)
// deplie cette liste a la place de l'echange : chaque echange passe, le plus recent en tete, avec sa premiere phrase,
// son numero (celui que l'echange montre en tete), l'ecran d'ou il est parti, sa date et son nombre de messages. Un clic le rouvre dans l'echange, ou la barre le continue
// dans le meme fil Autowin. Les echanges sont notes par RIG, tels que l'agent les a lus (Pont/HistoriqueJarvitel.cs).

import { useEffect, useState } from 'react'
import { appeler } from '../pont'
import { MarqueJarvitel } from './ChatJarvitel'

/** Un message d'un echange (Pont/HistoriqueJarvitel.cs, MessageEchange) : la phrase de l'agent, la reponse lue, ou une ecriture
 *  confirmee (son resume, et ce qu'elle a donne dans « resultat »). */
export interface MessageEchange {
  de: 'agent' | 'jarvitel' | 'ecriture'
  texte: string
  instant: string
  resultat?: string | null
}

/** Un echange passe (Pont/HistoriqueJarvitel.cs, ConversationJarvitel). */
export interface EchangeJarvitel {
  fil: string
  /** Le numero de la conversation de l'agent : 1 pour sa premiere. */
  numero: number
  ecran: string
  debut: string
  dernier: string
  messages: MessageEchange[]
}

export interface ProprietesHistoriqueJarvitel {
  /** Rouvre un echange dans le chat. */
  ouvrir: (echange: EchangeJarvitel) => void
  fermer: () => void
}

const format = new Intl.DateTimeFormat('fr-FR', { dateStyle: 'short', timeStyle: 'short' })

/** La phrase qui nomme l'echange : le premier message de l'agent. */
function premierePhrase(e: EchangeJarvitel) {
  return e.messages.find(m => m.de === 'agent')?.texte ?? e.messages[0]?.texte ?? ''
}

export function HistoriqueJarvitel({ ouvrir, fermer }: ProprietesHistoriqueJarvitel) {
  const [echanges, setEchanges] = useState<EchangeJarvitel[] | null>(null)
  const [erreur, setErreur] = useState(false)

  useEffect(() => {
    let vivant = true
    appeler<EchangeJarvitel[]>('HistoriqueJarvitel.Lister').then(
      l => { if (vivant) setEchanges(l ?? []) },
      () => { if (vivant) setErreur(true) })
    return () => { vivant = false }
  }, [])

  return (
    <>
      <div className="rig-chat__tete">
        <strong className="rig-chat__titre"><MarqueJarvitel />Conversations</strong>
        <span className="rig-chat__fil">
          {echanges && echanges.length > 0 && (echanges.length > 1 ? `${echanges.length} échanges avec Jarvitel` : '1 échange avec Jarvitel')}
        </span>
        <button type="button" className="rig-chat__fermer" onClick={fermer}>Fermer</button>
      </div>
      <div className="rig-conversations">
        {erreur ? <p role="alert" className="rig-conversations__vide">Vos conversations ne se lisent pas pour l’instant.</p>
          : echanges === null ? <p role="status" className="rig-conversations__vide">Chargement…</p>
            : echanges.length === 0 ? <p className="rig-conversations__vide">Aucune conversation avec Jarvitel pour l’instant. Écrivez-lui dans la barre ci-dessus.</p>
              : (
                <ul className="rig-conversations__liste" aria-label="Vos conversations avec Jarvitel">
                  {echanges.map(e => {
                    const ecritures = e.messages.filter(m => m.de === 'ecriture').length
                    const messages = e.messages.length - ecritures
                    return (
                    <li key={e.fil}>
                      <button type="button" className="rig-conversations__echange" onClick={() => ouvrir(e)}>
                        <span className="rig-conversations__phrase">{premierePhrase(e)}</span>
                        <span className="rig-conversations__meta">
                          <span>n° {e.numero}</span>
                          {e.ecran && <span>{e.ecran}</span>}
                          <time dateTime={e.dernier}>{format.format(new Date(e.dernier))}</time>
                          <span>{messages > 1 ? `${messages} messages` : `${messages} message`}</span>
                          {ecritures > 0 && <span>{ecritures > 1 ? `${ecritures} écritures confirmées` : '1 écriture confirmée'}</span>}
                        </span>
                      </button>
                    </li>
                    )
                  })}
                </ul>
              )}
      </div>
    </>
  )
}
