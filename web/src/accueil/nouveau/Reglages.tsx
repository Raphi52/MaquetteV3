// LES REGLAGES communs aux deux accueils (conv-2630) : le theme -- il donne au nouvel accueil son fond et ses cartes --
// et l'interrupteur « Ancien accueil ». Le nouvel accueil les ouvre dans ce panneau ; l'ancien les a en tete du sien
// (Entete.tsx), au-dessus de ses tuiles. Memes classes que ce panneau-la (rig-accueil.css).

import { Liste } from '../Liste'
import { arreter, type GesteAccueil, type PanneauTuilesVue } from '../types'

export function ChoixTheme({ panneau, geste }: { panneau: PanneauTuilesVue, geste: GesteAccueil }) {
  return (
    <label className="rig-saisie-champ rig-tuiles-panneau__theme">
      <span className="rig-saisie-champ__libelle">Thème</span>
      <Liste className="rig-saisie-champ__saisie" id="rig-choix-theme" valeur={panneau.theme} changer={(code) => geste('theme', code)}>
        {panneau.themes.map((t) => <option key={t.code} value={t.code}>{t.libelle}</option>)}
      </Liste>
    </label>
  )
}

/** Allume : l'ancien accueil, son menu de gauche et ses tuiles. Eteint : les cartes. */
export function BasculeAccueil({ ancien, geste }: { ancien: boolean, geste: GesteAccueil }) {
  return (
    <button type="button" className={'rig-bascule ' + (ancien ? 'rig-bascule--actif' : '')} aria-pressed={ancien}
            title="Le menu de gauche et la grille de tuiles, comme avant" onClick={() => geste('ancienAccueil')}>
      <span className="rig-bascule__temoin"></span>
      {' '}
      <span>Ancien accueil</span>
    </button>
  )
}

export function Reglages({ panneau, ancien, geste }: { panneau: PanneauTuilesVue, ancien: boolean, geste: GesteAccueil }) {
  return (
    <>
      {/* Voile transparent plein ecran : un clic AILLEURS ferme le panneau. */}
      <div className="rig-voile-clic" onClick={() => geste('fermerPanneauTuiles')} onMouseDown={arreter}></div>
      <div className="rig-tuiles-panneau" role="dialog" aria-label="Réglages de l'accueil" onMouseDown={arreter}>
        <ChoixTheme panneau={panneau} geste={geste} />
        <BasculeAccueil ancien={ancien} geste={geste} />
      </div>
    </>
  )
}
