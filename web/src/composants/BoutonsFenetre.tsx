// LES BOUTONS DE LA FENETRE RIG : la roue « Paramètres », puis Reduire, Agrandir, Fermer. Ils sont au bout de la
// ligne de Jarvitel, la premiere ligne de la fenetre, comme la barre de titre de Windows (demande du 14/12/2026,
// conv-2544 : « remonter ces boutons sur la ligne de Jarvitel ») ; avant, ils fermaient la barre des onglets
// (BarreRig.tsx). La roue (demande du 11/12/2026 : « mets y le bouton pour la vue scanners imprimantes ») ouvre
// l'ecran « Paramètres » depuis N'IMPORTE QUEL ecran, par le code que le C# donne ; elle est la premiere du bloc,
// a l'ecart de « Reduire ». Un appui sur un bouton ne deplace pas la fenetre.
//
// Deux rappels : « geste » pour la fenetre (SessionAccueil.Agir, Pont/Accueil.cs, qui en fait une DemandeAccueil
// executee par FenetreInterop), « plan » pour la roue (SessionPlanTravail.Agir, geste « ouvrirCode »).

import { arreter, type GesteAccueil, type GesteIle } from '../accueil/types'
import type { GestePlan } from '../plan/types'

export interface ProprietesBoutonsFenetre {
  /** Le code de l'ecran « Paramètres » (scanners, imprimantes) que la roue ouvre. */
  ecranParametres: string
  geste: (g: GesteIle) => void
  plan: GestePlan
}

export function BoutonsFenetre({ ecranParametres, geste, plan }: ProprietesBoutonsFenetre) {
  const agir: GesteAccueil = (nom, valeur) => { geste({ nom, valeur: valeur ?? null }) }
  return (
    <div className="rig-fenetre">
      <button className="rig-barre__parametres" title="Paramètres : scanners, imprimantes" aria-label="Paramètres"
              onClick={() => plan('ouvrirCode', ecranParametres)} onMouseDown={arreter}>
        <svg viewBox="0 0 16 16" aria-hidden="true"><circle cx="8" cy="8" r="2.4" fill="none" stroke="currentColor" strokeWidth="1.4"></circle><path d="M8 1.8v2M8 12.2v2M1.8 8h2M12.2 8h2M3.6 3.6l1.4 1.4M11 11l1.4 1.4M3.6 12.4 5 11M11 5l1.4-1.4" stroke="currentColor" strokeWidth="1.4" strokeLinecap="round"></path></svg>
      </button>
      <button className="rig-fenetre__bouton" title="Reduire"
              onClick={() => agir('reduire')} onMouseDown={arreter}>{'–'}</button>
      <button className="rig-fenetre__bouton" title="Agrandir"
              onClick={() => agir('agrandir')} onMouseDown={arreter}>{'□'}</button>
      <button className="rig-fenetre__bouton rig-fenetre__bouton--fermer" title="Fermer"
              onClick={() => agir('fermer')} onMouseDown={arreter}>{'✕'}</button>
    </div>
  )
}
