// LES BOUTONS DE LA FENETRE RIG : Reduire, Agrandir, Fermer. Ils sont au bout de la ligne de Jarvitel, la premiere
// ligne de la fenetre, comme la barre de titre de Windows (demande du 14/12/2026, conv-2544 : « remonter ces boutons
// sur la ligne de Jarvitel ») ; avant, ils fermaient la barre des onglets (BarreRig.tsx). Un appui sur un bouton ne
// deplace pas la fenetre. La roue des scanners, qui les precedait, est partie dans la boite a outils de la barre du bas
// de l'accueil (demande du 22/12/2026, conv-3082 ; accueil/nouveau/Dock.tsx).
//
// Le rappel « geste » remonte a la fenetre (SessionAccueil.Agir, Pont/Accueil.cs), qui en fait une DemandeAccueil
// executee par FenetreInterop.

import { arreter, type GesteAccueil, type GesteIle } from '../accueil/types'

export function BoutonsFenetre({ geste }: { geste: (g: GesteIle) => void }) {
  const agir: GesteAccueil = (nom, valeur) => { geste({ nom, valeur: valeur ?? null }) }
  return (
    <div className="rig-fenetre">
      <button className="rig-fenetre__bouton" title="Reduire"
              onClick={() => agir('reduire')} onMouseDown={arreter}>{'–'}</button>
      <button className="rig-fenetre__bouton" title="Agrandir"
              onClick={() => agir('agrandir')} onMouseDown={arreter}>{'□'}</button>
      <button className="rig-fenetre__bouton rig-fenetre__bouton--fermer" title="Fermer"
              onClick={() => agir('fermer')} onMouseDown={arreter}>{'✕'}</button>
    </div>
  )
}
