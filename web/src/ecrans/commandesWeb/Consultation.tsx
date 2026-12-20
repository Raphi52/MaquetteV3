import { useEffect, useState } from 'react'
import { CadrePdf } from '../../composants/DocumentDetacheVue'
import { appeler } from '../../pont'
import type { PanneauCw } from '../EcranCommandesWeb'
import type { DocumentFicheVue } from '../formes/commun'

const titres = { KbisHorsRessort: 'Kbis hors ressort', SyntheseRne: 'Synthèse RNE' }
type Source = keyof typeof titres

// Le panneau est propre à une session et une commande. Fermer, revenir ou changer
// de ligne démonte la consultation sans interrompre les autres gestes de la liste.
export function useConsultation(session: string, p: PanneauCw, sortant: boolean) {
  const [source, choisir] = useState<Source | null>(null)
  useEffect(() => { if (sortant) choisir(null) }, [sortant])
  return {
    boutons: <>
      <button className="rig-tcw__doc" onClick={() => choisir('KbisHorsRessort')}>{titres.KbisHorsRessort}</button>
      <button className="rig-tcw__doc" onClick={() => choisir('SyntheseRne')}>{titres.SyntheseRne}</button>
    </>,
    vue: source && <Consultation session={session} p={p} source={source} retour={() => choisir(null)} />,
  }
}

function Consultation({ session, p, source, retour }: {
  session: string; p: PanneauCw; source: Source; retour: () => void
}) {
  const [essai, relancer] = useState(0)
  const [url, fichier] = useState<string>()
  const [erreur, refuser] = useState<string>()
  const titre = titres[source]
  useEffect(() => {
    let active = true
    let lien: string | undefined
    // Reporter l'appel à la fin du montage évite une double demande en mode strict.
    async function lire() {
      if (!active) return
      try {
        const doc = await appeler<DocumentFicheVue>('EcranCommandesWeb.Consulter', session, p.id, source)
        if (!active) return
        const page = doc.pages[0]
        if (doc.motif || doc.type !== 'application/pdf' || !page) {
          refuser(doc.motif || 'Aucun PDF reçu. Réessayez la consultation.')
          return
        }
        const octets = Uint8Array.from(atob(page), c => c.charCodeAt(0))
        lien = URL.createObjectURL(new Blob([octets], { type: doc.type }))
        fichier(lien)
      } catch {
        if (active) refuser('Impossible d’ouvrir le document. Vérifiez la connexion puis réessayez.')
      }
    }
    queueMicrotask(lire)
    return () => {
      active = false
      if (lien) URL.revokeObjectURL(lien)
    }
  }, [session, p.id, source, essai])

  return (
    <section className="rig-tcw__panneau rig-panneau" aria-label={titre}>
      <div className="rig-tcw__panneau-haut">
        <div className="rig-tcw__panneau-tete">
          <button className="rig-tcw__doc" onClick={retour}>Retour à la commande</button>
          <span className="rig-tcw__espace"></span>
          <span className="rig-tcw__reference">{p.reference}</span>
        </div>
        <div className="rig-tcw__titre">{titre}</div>
      </div>
      {url ? <CadrePdf fichier={url} titre={titre} /> : (
        <div className="rig-tcw__detail">
          {erreur ? <>
            <div className="rig-tcw__ligne-statut rig-tcw__ligne-statut--rejet" role="alert">{erreur}</div>
            <button className="rig-bouton" onClick={() => { refuser(undefined); relancer(n => n + 1) }}>Réessayer</button>
          </> : <div role="status">Chargement {source === 'SyntheseRne' ? 'de la synthèse RNE' : 'du Kbis hors ressort'}…</div>}
        </div>
      )}
    </section>
  )
}
