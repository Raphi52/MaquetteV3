// LES REGLAGES des deux accueils (conv-2630) : le theme -- il donne au nouvel accueil son fond et ses couleurs --, les
// panneaux et l'interrupteur « Ancien accueil ». Le nouvel accueil les ouvre dans ce panneau, ou les vignettes choisissent le
// theme et deux jauges la taille des textes (conv-3058) et celle des icones (conv-3288) ; l'ancien, sans vignettes, a la liste des themes en tete du sien
// (Entete.tsx), au-dessus de ses tuiles. Memes classes que ce panneau-la (rig-accueil.css).

import type { ReactNode } from 'react'
import { Liste } from '../Liste'
import { FONDS } from '../fond/themes'
import { arreter, type GesteAccueil, type MatierePanneaux, type PanneauTuilesVue } from '../types'
import { Objet } from './dessins'
import { JEUX } from './jeux'
import { TAILLE, type Taille } from './tailles'

// Une seule image pour toutes les vignettes, dans l'ordre de FONDS : « npm run fonds -- --vignettes » la refait depuis les
// vrais fonds. Seul le fond choisi occupe la carte graphique.
const vignettes = Object.keys(FONDS)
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
            {libelle}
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

/** Les jeux d'icones, six par ligne. Ils se choisissent comme un fond : un clic le garde, le panneau reste entier, et la barre
 *  du bas, toujours visible sous lui, le porte aussitot. */
function ChoixIcones({ icones, geste }: { icones: string, geste: GesteAccueil }) {
  return (
    <div className="na-icones">
      <p className="na-themes__titre" id="rig-icones-titre">Icônes</p>
      <div role="group" aria-labelledby="rig-icones-titre">
        {JEUX.map(({ code, nom }) => (
          <button type="button" key={code} aria-pressed={icones === code} onClick={() => geste('icones', code)}>
            <Objet nom="audiences" jeu={code} classe="na-icones__objet" />
            {nom}
          </button>
        ))}
      </div>
    </div>
  )
}

/** La liste des themes, pour l'ancien accueil. */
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

const CRANS = Array.from({ length: (TAILLE.max - TAILLE.min) / TAILLE.pas + 1 }, (_, i) => TAILLE.min + i * TAILLE.pas)

/** La jauge d'une taille : des barres qui montent, du petit repere au grand. On la tire, on clique une barre, ou les fleches. */
function Jauge({ sorte, titre, repere, taille: { valeur, changer } }: { sorte: 'textes' | 'icones', titre: string, repere: ReactNode, taille: Taille }) {
  const id = `rig-taille-${sorte}`
  return (
    <div className={`na-taille na-taille--${sorte}`}>
      <span className="rig-saisie-champ__libelle" id={id}>{titre}</span>
      <b aria-hidden="true">{repere}</b>
      <span className="na-taille__jauge">
        {CRANS.map((c, i) => <i key={c} className={c === valeur ? 'na-taille__pleine na-taille__ici' : c < valeur ? 'na-taille__pleine' : ''} style={{ height: `${30 + 70 * i / (CRANS.length - 1)}%` }} aria-hidden="true" />)}
        <input type="range" min={TAILLE.min} max={TAILLE.max} step={TAILLE.pas} value={valeur} aria-labelledby={id} aria-valuetext={`${valeur} %`}
               onChange={(e) => changer(Number(e.target.value))} />
      </span>
      <b aria-hidden="true">{repere}</b>
      <button type="button" title="Revenir à la taille normale" disabled={valeur === TAILLE.normale} onClick={() => changer(TAILLE.normale)}>{valeur} %</button>
    </div>
  )
}

const MATIERES: [MatierePanneaux, string, string][] = [
  ['theme', 'Selon le thème', 'Panneaux foncés, à la teinte du thème choisi'],
  ['clair', 'Clair', 'Panneaux clairs, quel que soit le thème'],
  ['sombre', 'Sombre', 'Panneaux noirs, quel que soit le thème'],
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

export interface ProprietesReglages {
  panneau: PanneauTuilesVue
  textes: Taille
  tailleIcones: Taille
  /** Le jeu d'icones garde. */
  icones: string
  geste: GesteAccueil
}

export function Reglages({ panneau, textes, tailleIcones, icones, geste }: ProprietesReglages) {
  return (
    <>
      {/* Voile transparent plein ecran : un clic AILLEURS ferme le panneau. */}
      <div className="rig-voile-clic" onClick={() => geste('fermerPanneauTuiles')} onMouseDown={arreter}></div>
      <div className="rig-tuiles-panneau rig-panneau" role="dialog" aria-label="Apparence" onMouseDown={arreter}>
        {/* Seuls les choix defilent quand la fenetre est basse : les jauges restent sous la main. */}
        <div className="na-choix">
          <ApercusThemes panneau={panneau} geste={geste} />
          <ChoixIcones icones={icones} geste={geste} />
        </div>
        <div className="na-options">
          <Jauge sorte="textes" titre="Taille des textes" repere="A" taille={textes} />
          <Jauge sorte="icones" titre="Taille des icônes" repere={<Objet nom="audiences" classe="na-taille__objet" />} taille={tailleIcones} />
          <ChoixPanneaux panneau={panneau} geste={geste} />
          <BasculeAccueil ancien={false} geste={geste} />
        </div>
      </div>
    </>
  )
}
