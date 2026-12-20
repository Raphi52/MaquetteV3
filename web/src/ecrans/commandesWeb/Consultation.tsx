import { useEffect, useId, useState } from 'react'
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
  // NéoRIG 75b5223b3, CommandesWebViewModel.cs:3104-3120, ConsultationDocument.cs:109-116,
  // LigneCommandeWeb.cs:193-199 et Resources/Rcs/CommandesWeb/Libelles.resx:788-799.
  const siren = p.sirenConsultation.trim()
  useEffect(() => { if (sortant || !siren) choisir(null) }, [sortant, siren])
  if (!siren) return {
    boutons: <span className="rig-tcw__discret">La commande ne porte aucun SIREN. Les documents nationaux sont indisponibles.</span>,
    vue: null,
  }
  return {
    boutons: <BoutonsNationaux siren={siren} choisir={choisir} />,
    vue: source && <Consultation session={session} p={p} source={source} retour={() => choisir(null)} />,
  }
}

function BoutonsNationaux({ siren, choisir }: { siren: string; choisir: (source: Source) => void }) {
  const [survole, montrer] = useState<Source | null>(null)
  const id = useId()
  function bouton(source: Source) {
    return <button className="rig-tcw__doc" aria-describedby={survole === source ? id : undefined}
                   onMouseEnter={() => montrer(source)} onMouseLeave={() => montrer(null)}
                   onFocus={() => montrer(source)} onBlur={() => montrer(null)}
                   onKeyDown={e => {
                     if (e.key === 'Escape' && survole) { e.stopPropagation(); montrer(null) }
                   }}
                   onClick={() => choisir(source)}>{titres[source]}</button>
  }
  return <>
    {bouton('KbisHorsRessort')}
    {bouton('SyntheseRne')}
    {survole && (
      <span id={id} role="tooltip" className="rig-tcw__ligne-statut rig-tcw__ligne-statut--info"
            style={{ position: 'absolute', top: 'calc(100% + 4px)', insetInline: 0, marginInline: 'auto',
                     maxWidth: '60ch', background: 'var(--rig-fond)', zIndex: 1, pointerEvents: 'none' }}>
        {survole === 'KbisHorsRessort'
          ? `Extrait RCS demandé pour le SIREN ${siren} au greffe qui détient l'immatriculation — à distinguer du Kbis du dossier de ce greffe.`
          : `Fiche nationale au Registre National des Entreprises, demandée à l'INPI pour le SIREN ${siren} — à distinguer de l'état de synthèse du dossier de ce greffe.`}
      </span>
    )}
  </>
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
