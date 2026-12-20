// LES REGLAGES communs aux deux accueils (conv-2630) : le theme -- il donne au nouvel accueil son fond et ses couleurs --
// et l'interrupteur « Ancien accueil ». Le nouvel accueil les ouvre dans ce panneau ; l'ancien les a en tete du sien
// (Entete.tsx), au-dessus de ses tuiles. Memes classes que ce panneau-la (rig-accueil.css).

import { Liste } from '../Liste'
import { FONDS } from '../fond/themes'
import { arreter, type GesteAccueil, type MatierePanneaux, type PanneauTuilesVue } from '../types'

// Une seule image pour toutes les vignettes, dans l'ordre de FONDS : « npm run fonds -- --vignettes » la refait depuis les
// vrais fonds. Seul le fond choisi occupe la carte graphique.
const vignettes = Object.keys(FONDS)
const nomsCourts: Record<string, string> = { petale: 'Pétale', framboise: 'Framboise' }
const estTableau = (code: string) => FONDS[code]?.matiere === 'tableau'

function Apercus({ titre, themes, panneau, geste }: { titre: string, themes: PanneauTuilesVue['themes'], panneau: PanneauTuilesVue, geste: GesteAccueil }) {
  if (!themes.length) return null
  return (
    <>
      <p className="na-themes__titre">{titre}</p>
      <div className="na-themes" role="group" aria-label={titre}>
        {themes.map(({ code, libelle }) => (
          <button type="button" key={code} aria-pressed={panneau.theme === code} onClick={() => geste('theme', code)}>
            <span aria-hidden="true"><i style={{ backgroundPositionY: `${100 * vignettes.indexOf(code) / (vignettes.length - 1)}%` }} /></span>
            {nomsCourts[code] ?? libelle}
          </button>
        ))}
      </div>
    </>
  )
}

function ApercusThemes({ panneau, geste }: { panneau: PanneauTuilesVue, geste: GesteAccueil }) {
  return (
    <>
      <Apercus titre="Tableaux vivants" themes={panneau.themes.filter((t) => estTableau(t.code))} panneau={panneau} geste={geste} />
      <Apercus titre="Matières" themes={panneau.themes.filter((t) => !estTableau(t.code))} panneau={panneau} geste={geste} />
    </>
  )
}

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

const MATIERES: [MatierePanneaux, string, string][] = [
  ['theme', 'Selon le thème', 'Les panneaux du thème choisi'],
  ['clair', 'Clair', 'Panneaux clairs, quel que soit le thème'],
  ['sombre', 'Sombre', 'Panneaux sombres, quel que soit le thème'],
  ['verre', 'Verre', 'Panneaux translucides : le fond se devine dessous'],
]

/** La matiere des panneaux de l'accueil, choisie a cote du theme (conv-2845). */
export function ChoixPanneaux({ panneau, geste }: { panneau: PanneauTuilesVue, geste: GesteAccueil }) {
  return (
    <div className="na-panneaux">
      <span className="rig-saisie-champ__libelle" id="rig-panneaux-titre">Panneaux</span>
      <div role="group" aria-labelledby="rig-panneaux-titre">
        {MATIERES.map(([code, libelle, aide]) => (
          <button type="button" key={code} title={aide} aria-pressed={panneau.panneaux === code} onClick={() => geste('panneaux', code)}>{libelle}</button>
        ))}
      </div>
    </div>
  )
}

/** Allume : l'ancien accueil, son menu de gauche et ses tuiles. Eteint : la grille de widgets. */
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
      <div className="rig-tuiles-panneau rig-panneau" role="dialog" aria-label="Réglages de l'accueil" onMouseDown={arreter}>
        <ApercusThemes panneau={panneau} geste={geste} />
        <div className="na-options">
          <ChoixTheme panneau={panneau} geste={geste} />
          <ChoixPanneaux panneau={panneau} geste={geste} />
          <BasculeAccueil ancien={ancien} geste={geste} />
        </div>
      </div>
    </>
  )
}
