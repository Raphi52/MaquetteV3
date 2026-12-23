import { useEffect, useRef, useState } from 'react'
import { CadrePdf } from '../../composants/DocumentDetacheVue'
import { EnteteListe, ListeModerne } from '../../composants/ListeModerne'
import { appeler } from '../../pont'
import type { DocumentFicheVue } from './commun'

/** Un PDF du greffe a la place de la liste ou de la saisie : la methode du pont qui le lit et ses arguments, le retour. `ouvert` : le PDF est a l'ecran. Partage par les plis d'un
 *  recommande (PreuveLrar.tsx) et le document recu au coffre-fort (FormeSaisie.tsx). */
export function PdfDuGreffe({ titre, methode, arguments: args, retour, libelleRetour, indisponible, coupe, ouvert }: {
  titre: string; methode: string; arguments: string[]; retour: () => void; libelleRetour: string; indisponible: string; coupe: string; ouvert?: () => void
}) {
  const [url, fichier] = useState<string>()
  const [erreur, refuser] = useState<string>()
  const cle = JSON.stringify(args)
  const signaler = useRef(ouvert)
  useEffect(() => { signaler.current = ouvert })
  useEffect(() => {
    let active = true
    let lien: string | undefined
    async function lire() {
      if (!active) return
      try {
        const doc = await appeler<DocumentFicheVue>(methode, ...(JSON.parse(cle) as string[]))
        if (!active) return
        const page = doc.pages[0]
        if (doc.motif || !page || doc.type !== 'application/pdf') {
          refuser(doc.motif || indisponible)
          return
        }
        lien = URL.createObjectURL(new Blob([Uint8Array.from(atob(page), c => c.charCodeAt(0))], { type: doc.type }))
        fichier(lien)
        signaler.current?.()
      } catch {
        if (active) refuser(coupe)
      }
    }
    queueMicrotask(lire)
    return () => {
      active = false
      if (lien) URL.revokeObjectURL(lien)
    }
  }, [methode, cle, indisponible, coupe])

  return (
    <div className="rig-proc__corps rig-eg" data-forme="File">
      <ListeModerne etiquette={titre}>
        <EnteteListe titre={titre} mode={<button className="rig-lm-outil" onClick={retour}>{libelleRetour}</button>} />
        {url ? <CadrePdf fichier={url} titre={titre} />
          : <p className="rig-eg-note" role={erreur ? 'alert' : 'status'}>{erreur || 'Ouverture du PDF…'}</p>}
      </ListeModerne>
    </div>
  )
}
