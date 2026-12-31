// LES REGLAGES des deux accueils (conv-2630) : le theme -- il donne au nouvel accueil son fond et ses couleurs --, les
// panneaux et l'interrupteur « Ancien accueil ». Le nouvel accueil les ouvre dans ce panneau, ou les vignettes choisissent le
// theme et deux jauges la taille des textes (conv-3058) et celle des icones (conv-3288) ; l'ancien, sans vignettes, a la liste des themes en tete du sien
// (Entete.tsx), au-dessus de ses tuiles. Memes classes que ce panneau-la (rig-accueil.css).

import type { ReactNode } from 'react'
import type { Teinte } from '../../composants/ListeModerne'
import { Bloc } from '../../composants/Mosaique'
import { Liste } from '../Liste'
import { FONDS } from '../fond/themes'
import { arreter, type GesteAccueil, type MatierePanneaux, type PanneauTuilesVue } from '../types'
import { Objet } from './dessins'
import { useFondUni, type FondUni } from './fondUni'
import { JEUX } from './jeux'
import { TAILLE, type Taille } from './tailles'

// Une seule image pour toutes les vignettes, dans l'ordre de FONDS : « npm run fonds -- --vignettes » la refait depuis les
// vrais fonds. Seul le fond choisi occupe la carte graphique.
const vignettes = Object.keys(FONDS)
const estTableau = (code: string) => FONDS[code]?.matiere === 'tableau'

/** La couleur que la palette propose tant qu'aucun fond uni n'est choisi. */
const PREMIERE = '#e8edf3'

/** La case « Fond uni », au bout des vignettes : elle ouvre la palette de couleurs. Un theme choisi ensuite rend son image. */
function CaseFondUni({ fond: { couleur, changer } }: { fond: FondUni }) {
  return (
    <label className={'na-uni' + (couleur ? ' na-uni--choisi' : '')} title="Une seule couleur à la place de l'image de fond">
      <span style={couleur ? { background: couleur } : undefined}>
        <input type="color" aria-label="Couleur du fond uni" value={couleur || PREMIERE} onChange={(e) => changer(e.target.value)} />
      </span>
      Fond uni
    </label>
  )
}

function Apercus({ titre, teinte, themes, panneau, fond, geste, children }: { titre: string, teinte: Teinte, themes: PanneauTuilesVue['themes'], panneau: PanneauTuilesVue, fond: FondUni, geste: GesteAccueil, children?: ReactNode }) {
  if (!themes.length && !children) return null
  return (
    <Bloc titre={titre} sujet="Apparence" teinte={teinte} classe="rig-cadre-bloc">
      <div className="na-themes" role="group" aria-label={titre}>
        {themes.map(({ code, libelle }) => (
          <button type="button" key={code} aria-pressed={!fond.couleur && panneau.theme === code} onClick={() => geste('theme', code)}>
            <span aria-hidden="true"><i style={{ backgroundPositionY: `${100 * vignettes.indexOf(code) / (vignettes.length - 1)}%` }} /></span>
            {libelle}
          </button>
        ))}
        {children}
      </div>
    </Bloc>
  )
}

function ApercusThemes({ panneau, fond, geste }: { panneau: PanneauTuilesVue, fond: FondUni, geste: GesteAccueil }) {
  return (
    <>
      <Apercus titre="Tableaux vivants" teinte="bleu" themes={panneau.themes.filter((t) => estTableau(t.code))} panneau={panneau} fond={fond} geste={geste} />
      <Apercus titre="Matières" teinte="orange" themes={panneau.themes.filter((t) => !estTableau(t.code))} panneau={panneau} fond={fond} geste={geste}><CaseFondUni fond={fond} /></Apercus>
    </>
  )
}

/** Les jeux d'icones, sept par ligne. Ils se choisissent comme un fond : un clic le garde, le panneau reste entier, et la barre
 *  du bas, toujours visible sous lui, le porte aussitot. */
function ChoixIcones({ icones, geste }: { icones: string, geste: GesteAccueil }) {
  return (
    <Bloc titre="Icônes" sujet="Apparence" teinte="violet" classe="rig-cadre-bloc">
      <div className="na-icones" role="group" aria-label="Icônes">
        {JEUX.map(({ code, nom }) => (
          <button type="button" key={code} aria-pressed={icones === code} onClick={() => geste('icones', code)}>
            <Objet nom="audiences" jeu={code} classe="na-icones__objet" />
            {nom}
          </button>
        ))}
      </div>
    </Bloc>
  )
}

/** La liste des themes et le fond uni, pour l'ancien accueil. Un fond uni choisi y a sa ligne : reprendre un theme rend son image. */
export function ChoixTheme({ panneau, geste }: { panneau: PanneauTuilesVue, geste: GesteAccueil }) {
  const { couleur, changer } = useFondUni(panneau.fondUni, geste)
  return (
    <>
    <label className="rig-saisie-champ rig-tuiles-panneau__theme">
      <span className="rig-saisie-champ__libelle">Thème</span>
      <Liste className="rig-saisie-champ__saisie" id="rig-choix-theme" valeur={panneau.fondUni ? '' : panneau.theme} changer={(code) => geste('theme', code)}>
        {panneau.fondUni && <option value="" disabled>Fond uni</option>}
        {panneau.themes.map((t) => <option key={t.code} value={t.code}>{t.libelle}</option>)}
      </Liste>
    </label>
    <label className="rig-saisie-champ">
      <span className="rig-saisie-champ__libelle">Fond uni</span>
      <input type="color" className="rig-saisie-champ__saisie rig-tuiles-panneau__uni" value={couleur || PREMIERE} onChange={(e) => changer(e.target.value)} />
    </label>
    </>
  )
}

/** Une barre tous les 10 % : les deux jauges tiennent sur une ligne avec le reste des reglages. */
const BARRE = 10, CRANS = Array.from({ length: (TAILLE.max - TAILLE.min) / BARRE + 1 }, (_, i) => TAILLE.min + i * BARRE)

/** La jauge d'une taille : des barres qui montent, du petit repere au grand. On la tire, on clique une barre, ou les fleches. */
function Jauge({ sorte, titre, repere, taille: { valeur, changer } }: { sorte: 'textes' | 'icones', titre: string, repere: ReactNode, taille: Taille }) {
  const id = `rig-taille-${sorte}`
  return (
    <div className={`na-taille na-taille--${sorte}`}>
      <span className="rig-saisie-champ__libelle" id={id}>{titre}</span>
      <b aria-hidden="true">{repere}</b>
      <span className="na-taille__jauge">
        {CRANS.map((c, i) => <i key={c} className={c <= valeur && valeur < c + BARRE ? 'na-taille__pleine na-taille__ici' : c < valeur ? 'na-taille__pleine' : ''} style={{ height: `${30 + 70 * i / (CRANS.length - 1)}%` }} aria-hidden="true" />)}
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
  fond: FondUni
  textes: Taille
  tailleIcones: Taille
  /** Le jeu d'icones garde. */
  icones: string
  geste: GesteAccueil
}

export function Reglages({ panneau, fond, textes, tailleIcones, icones, geste }: ProprietesReglages) {
  return (
    <>
      {/* Voile transparent plein ecran : un clic AILLEURS ferme le panneau. */}
      <div className="rig-voile-clic" onClick={() => geste('fermerPanneauTuiles')} onMouseDown={arreter}></div>
      <div className="rig-tuiles-panneau rig-panneau" role="dialog" aria-label="Apparence" onMouseDown={arreter}>
        {/* Seuls les choix defilent quand la fenetre est basse : les jauges restent sous la main. */}
        <div className="na-choix">
          <ApercusThemes panneau={panneau} fond={fond} geste={geste} />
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
