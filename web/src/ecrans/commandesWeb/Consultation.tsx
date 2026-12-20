import { useEffect, useId, useState } from 'react'
import { CadrePdf } from '../../composants/DocumentDetacheVue'
import { appeler } from '../../pont'
import type { Geste } from '../../session'
import { Illustration } from './Illustrations'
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
  return {
    boutons: (geste: Geste) => <Pieces p={p} siren={siren} geste={geste} choisir={choisir} />,
    vue: siren && source && <Consultation session={session} p={p} source={source} retour={() => choisir(null)} />,
  }
}

const pieces = {
  destinataire: 'Coordonnées du destinataire', kbis: 'Kbis', synthese: 'État de synthèse',
  ressort: titres.KbisHorsRessort, rne: titres.SyntheseRne,
}
type Piece = keyof typeof pieces

/** Le survol et le focus utilisent uniquement les données déjà reçues. La consultation part au clic. */
function Pieces({ p, siren, geste, choisir }: { p: PanneauCw; siren: string; geste: Geste; choisir: (source: Source) => void }) {
  const [survole, montrer] = useState<Piece | null>(null)
  const id = useId()
  const adresse = p.pied?.edition?.editions[0]?.detail?.adressePostale
  function bouton(piece: Piece, ouvrir: () => void) {
    return <button type="button" className="rig-tcw__doc" aria-describedby={survole === piece ? id : undefined}
                   onMouseEnter={() => montrer(piece)} onMouseLeave={() => montrer(null)}
                   onFocus={() => montrer(piece)} onBlur={() => montrer(null)}
                   onKeyDown={e => {
                     if (e.key === 'Escape' && survole) { e.stopPropagation(); montrer(null) }
                   }}
                   onClick={() => { montrer(null); ouvrir() }}>{pieces[piece]}</button>
  }
  return (
    <div className="rig-tcw__documents">
      <Illustration motif={survole ?? 'destinataire'} />
      <div className="tcw-raccourcis">
        {bouton('destinataire', () => geste('OuvrirCoordonnees'))}
        {bouton('kbis', () => geste('Consulter', 'Kbis'))}
        {bouton('synthese', () => geste('Consulter', 'EtatSynthese'))}
        {siren ? <>
          {bouton('ressort', () => choisir('KbisHorsRessort'))}
          {bouton('rne', () => choisir('SyntheseRne'))}
        </> : <span className="rig-tcw__discret">La commande ne porte aucun SIREN. Les documents nationaux sont indisponibles.</span>}
      </div>
      {survole && (
        <span id={id} role="tooltip" className="tcw-apercu">
          {survole === 'destinataire' && (adresse
            ? <><b>Aperçu de l'enveloppe</b><span>{adresse}</span></>
            : "Consulter ou corriger l'adresse d'envoi de cette commande")}
          {(survole === 'kbis' || survole === 'synthese') && <><b>{pieces[survole]} · {p.nom}</b><span>{p.reference}</span></>}
          {survole === 'ressort' && `Extrait RCS demandé pour le SIREN ${siren} au greffe qui détient l'immatriculation — à distinguer du Kbis du dossier de ce greffe.`}
          {survole === 'rne' && `Fiche nationale au Registre National des Entreprises, demandée à l'INPI pour le SIREN ${siren} — à distinguer de l'état de synthèse du dossier de ce greffe.`}
        </span>
      )}
    </div>
  )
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
