import type { Geste } from '../../session'
import type { PanneauCw } from '../EcranCommandesWeb'
import { Bloc } from '../../composants/Mosaique'
import { Intitule } from '../../composants/Vignette'

interface Projet { cle: string; code: string; dateEffet: string | null; numero: string | null; dateFormalite: string | null }
interface Piece { libelle: string; exemplaires: number; maquette: string; lettre: boolean; avantImpression: boolean }
export interface DecisionCw {
  dateTravail: string | null
  refus: string | null
  reserve: string | null
  confirmation: string | null
  remplacement: string | null
  pieces: Piece[]
  projets: Projet[]
  projet: string
  etablissements: { id: number; type: string }[]
  etablissement: string
  publication: string
  oppositionPossible: boolean
}

function date(jour: string | null) {
  return jour ? jour.split('-').reverse().join('/') : '—'
}

function libelle(projet: Projet) {
  return [projet.code, projet.numero || projet.cle, projet.dateFormalite && 'formalité du ' + date(projet.dateFormalite),
    projet.dateEffet && 'effet le ' + date(projet.dateEffet)].filter(Boolean).join(' · ')
}

function Pieces({ d }: { d: DecisionCw }) {
  const projet = d.projets.find(p => p.cle === d.projet)
  const site = d.etablissements.find(e => String(e.id) === d.etablissement)
  return <>
    {d.remplacement && <b>Le certificat {d.remplacement === 'non-faillite' ? 'de faillite' : 'd’opposition'} remplace le certificat de {d.remplacement}.</b>}
    {projet && <div>Projet retenu · {libelle(projet)}</div>}
    {site && <div>Établissement retenu · {site.type} n° {site.id}</div>}
    {d.pieces.map(p => <div key={p.libelle}>
      <b>{p.libelle} × {p.exemplaires}</b> <span className="rig-tcw__discret">· {p.maquette}</span>
      {p.avantImpression && <span> · À relire avant impression</span>}
    </div>)}
  </>
}

/** Les informations du contrôle restent visibles même lorsque le choix est replié. */
export function DecisionCertificat({ p, d, geste }: { p: PanneauCw; d: DecisionCw; geste: Geste }) {
  const n = p.nonOpposition
  const controle = n?.controle
  const tup = n?.sousTypes.some(s => s.coche && s.valeur === 'TransmissionUniverselle') && !n.certificatDOpposition
  return <section className="rig-tcw__zone rig-bloc rig-lm-t-orange" aria-label="Contrôle de délivrance">
    <div className="rig-tcw__zone-tete rig-bloc__tete">
      <Intitule balise="span" className="rig-tcw__section rig-bloc__titre">Contrôle de délivrance</Intitule>
      <button className="rig-tcw__lien" onClick={() => geste('Recontroler')}>Actualiser le contrôle</button>
    </div>
    <div className="rig-bloc__corps">
    {(d.dateTravail || controle) && <div className="rig-tcw__mesures" style={{ flexWrap: 'wrap' }}>
      {d.dateTravail && <div><span className="rig-tcw__libelle-fiche">Date de travail</span><b>{date(d.dateTravail)}</b></div>}
      {controle && <>
        <div><span className="rig-tcw__libelle-fiche">Dernière formalité</span><b>{controle.derniereFormalite}</b></div>
        <div><span className="rig-tcw__libelle-fiche">Délai écoulé</span><b>{controle.delai}</b></div>
        <div><span className="rig-tcw__libelle-fiche">Délai requis</span><b>{controle.seuil} jours</b></div>
      </>}
    </div>}
    {d.refus && <div role="alert" className="rig-tcw__ligne-statut rig-tcw__ligne-statut--rejet">{d.refus}</div>}
    {d.reserve && <div className="rig-tcw__ligne-statut rig-tcw__ligne-statut--attente"><b>Réserve</b> <span>{d.reserve}</span></div>}
    {!d.refus && !d.reserve && <div className="rig-tcw__ligne-statut rig-tcw__ligne-statut--ok">Délivrance possible</div>}
    {tup && <label>Publication de la TUP
      <select className="rig-saisie-champ__saisie" value={d.publication} onChange={e => geste('PublicationTup', e.currentTarget.value)}>
        <option value="BODACC">BODACC</option><option value="JAL">Journal d’annonces légales</option>
      </select>
    </label>}
    {d.projets.length > 1 && <label>Projet de fusion ou scission
      <select className="rig-saisie-champ__saisie" style={{ width: '100%' }} value={d.projet} onChange={e => geste('ProjetFusion', e.currentTarget.value)}>
        <option value="">Choisir un projet…</option>
        {d.projets.map(pr => <option key={pr.cle} value={pr.cle}>{libelle(pr)}</option>)}
      </select>
    </label>}
    {d.etablissements.length > 1 && <label>Établissement pour la non-inscription au RCS
      <select className="rig-saisie-champ__saisie" value={d.etablissement} onChange={e => geste('Etablissement', e.currentTarget.value)}>
        <option value="">Choisir un établissement…</option>
        {d.etablissements.map(e => <option key={e.id} value={e.id}>{e.type} n° {e.id}</option>)}
      </select>
    </label>}
    {d.pieces.length > 0 && <Pieces d={d} />}
    </div>
  </section>
}

export function ConfirmationDecision({ p, d, geste }: { p: PanneauCw; d: DecisionCw; geste: Geste }) {
  const annuler = () => geste('AnnulerDecision')
  return <div className="rig-voile" onClick={annuler}>
    <div className="rig-tcw__dialogue rig-panneau" role="dialog" aria-modal="true" aria-label="Confirmer la délivrance"
         onClick={e => e.stopPropagation()}
         onKeyDown={e => {
           if (e.key === 'Escape') { e.stopPropagation(); annuler() }
           if (e.key === 'Tab') {
             const boutons = e.currentTarget.querySelectorAll('button')
             e.preventDefault()
             boutons[document.activeElement === boutons[0] ? 1 : 0]?.focus()
           }
         }}>
      <Intitule className="rig-tcw__dialogue-titre">Délivrer malgré la réserve ?</Intitule>
      <div>{p.reference} · {p.rapprochement?.retenue?.code} {p.rapprochement?.retenue?.designation ?? p.nom}</div>
      <Bloc titre="La réserve" teinte="orange" sujet="Contrôle">
        <div className="rig-tcw__ligne-statut rig-tcw__ligne-statut--attente">{d.reserve}</div>
      </Bloc>
      {(d.remplacement || d.pieces.length > 0) && <Bloc titre="Ce qui sera délivré" teinte="bleu" sujet="Certificat"><Pieces d={d} /></Bloc>}
      <div className="rig-tcw__dialogue-pied">
        <button autoFocus className="rig-bouton" onClick={annuler}>Annuler</button>
        <button className="rig-bouton rig-bouton--fort" onClick={() => geste('ConfirmerDecision', d.confirmation)}>Confirmer la délivrance</button>
      </div>
    </div>
  </div>
}
