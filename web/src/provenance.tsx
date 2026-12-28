// D'ou viennent les lignes d'un ECRAN FAIT MAIN (plan « RIG v3 100 % fonctionnel », lot 17, 26/11/2026) : Demandes,
// Arrivee du courrier, Teletransmissions, BODACC, Ouvrir un dossier. Leur pont (Pont/LectureEcranMain.cs) dit le mode :
//   « serveur »  les lignes viennent de la base du greffe : rien a dire, l'ecran est inchange ;
//   « demo »     sans serveur, la demonstration s'affiche : la mention « exemple » des ecrans generes (formes/commun.tsx) ;
//   autre        greffe absent, acces refuse, base ou serveur muet : le motif, en alerte, et aucune ligne.
// En demonstration, la mention va au pied de la liste, a droite (/draft du 17/12/2026, conv-2696) ; un motif de panne reste en tete.

import { Exemple } from './ecrans/formes/commun'
import { createContext, useContext } from 'react'
import { AuPied, PointEtat } from './composants/ListeModerne'

/** Le mode de lecture d'un ecran fait main (Pont/LectureEcranMain.cs). */
export type ModeLecture = 'serveur' | 'demo' | 'sans-greffe' | 'refuse' | 'erreur'

/** Relit l'ecran : il est remonte, sa saisie gardee (plan/Procedure.tsx) ; null hors d'un onglet. */
export const RelireEcran = createContext<(() => void) | null>(null)

/** « Réessayer » apres une panne : la base revenue, l'ecran ne se relisait qu'en fermant l'onglet (coupure jouee le 26/12/2026). */
export function BoutonRelire() {
  const relire = useContext(RelireEcran)
  return relire && <>{' '}<button type="button" className="rig-bouton" onClick={relire}>Réessayer</button></>
}

/** La provenance des lignes : rien en base, « exemple » en demonstration, le motif d'une panne sinon. */
export function ProvenanceEcran({ mode, message, quoi, classe }: {
  /** Absent : un pont d'avant ce lot, l'ecran ne dit rien. */
  mode?: ModeLecture | undefined
  message?: string | null | undefined
  /** Ce que montre l'ecran, au pluriel : « Demandes », « Annonces »… */
  quoi: string
  /** Une classe de plus sur la note : « rig-panneau » la peint en panneau, de la matiere choisie dans les reglages (rig-panneaux.css). */
  classe?: string | undefined
}) {
  const note = classe ? `rig-eg-note ${classe}` : 'rig-eg-note'
  if (mode === undefined || mode === 'serveur') return null
  if (mode === 'demo') {
    return (
      <AuPied>
        <p className={note} role="note">
          <Exemple /> {quoi} de démonstration : sans serveur, aucune ne vient de la base du greffe.
        </p>
      </AuPied>
    )
  }
  const etat = mode === 'refuse' ? 'Accès refusé' : mode === 'sans-greffe' ? 'Aucun greffe ouvert' : 'Base injoignable'
  return (
    <p className={note} role="alert">
      <PointEtat teinte="rouge">{etat}</PointEtat>{' '}{message}{mode === 'erreur' && <BoutonRelire />}
    </p>
  )
}
