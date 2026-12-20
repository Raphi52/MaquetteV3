import { useEffect, useState } from 'react'
import { CadrePdf } from '../../composants/DocumentDetacheVue'
import { EnteteListe, ListeModerne } from '../../composants/ListeModerne'
import { appeler } from '../../pont'
import type { DocumentFicheVue } from './commun'

export const titresLrar = { PreuveDepot: 'Preuve de dépôt', AvisReception: 'Avis de réception' }
export interface PieceLrar { id: string; nature: keyof typeof titresLrar }

export function PreuveLrar({ piece, retour }: { piece: PieceLrar; retour: () => void }) {
  const titre = titresLrar[piece.nature] + ' · ' + piece.id.split(':')[0]
  const [url, fichier] = useState<string>()
  const [erreur, refuser] = useState<string>()
  useEffect(() => {
    let active = true
    let lien: string | undefined
    async function lire() {
      if (!active) return
      try {
        const doc = await appeler<DocumentFicheVue>('EcranGenere.PieceLrar', piece.id, piece.nature)
        if (!active) return
        const page = doc.pages[0]
        if (doc.motif || !page || doc.type !== 'application/pdf') {
          refuser(doc.motif || 'Le PDF du pli est indisponible.')
          return
        }
        lien = URL.createObjectURL(new Blob([Uint8Array.from(atob(page), c => c.charCodeAt(0))], { type: doc.type }))
        fichier(lien)
      } catch {
        if (active) refuser('Impossible de lire la pièce du pli. Vérifiez la connexion au greffe.')
      }
    }
    queueMicrotask(lire)
    return () => {
      active = false
      if (lien) URL.revokeObjectURL(lien)
    }
  }, [piece])

  return (
    <div className="rig-proc__corps rig-eg" data-forme="File">
      <ListeModerne etiquette={titre}>
        <EnteteListe titre={titre} mode={<button className="rig-lm-outil" onClick={retour}>Retour aux plis</button>} />
        {url ? <CadrePdf fichier={url} titre={titre} />
          : <p className="rig-eg-note" role={erreur ? 'alert' : 'status'}>{erreur || 'Ouverture du PDF…'}</p>}
      </ListeModerne>
    </div>
  )
}
