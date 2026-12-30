
import { Intitule } from './Vignette'// CE QU'UN DOSSIER DU GREFFE DIT À LA PLACE DE CE QU'IL N'A PAS : des pièces en cours de lecture ou en panne, un document
// conservé ailleurs, un format que la page n'affiche pas (Pont/DossierDuGreffePieces.cs). Une phrase, et au plus un geste.

export interface AvisGreffeVue {
  /** « panne » se dit tout de suite au lecteur d'écran. */
  etat: string
  titre: string
  texte: string
  bouton?: string | null
}

export function AvisGreffe({ avis, agir }: { avis: AvisGreffeVue, agir?: () => void }) {
  return (
    <div className={'rig-vged__avis rig-vged__avis--' + avis.etat} role={avis.etat === 'panne' ? 'alert' : 'status'}>
      <Intitule className="rig-kicker">{avis.titre}</Intitule>
      <p>{avis.texte}</p>
      {avis.bouton && agir && <button type="button" className="rig-bouton" onClick={agir}>{avis.bouton}</button>}
    </div>
  )
}
