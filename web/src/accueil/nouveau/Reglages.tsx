// LES REGLAGES des deux accueils (conv-2630) : le theme -- il donne au nouvel accueil son fond et ses couleurs --, les
// panneaux et l'interrupteur « Ancien accueil ». Le nouvel accueil les ouvre dans ce panneau, ou les vignettes choisissent le
// theme et une jauge la taille des textes (conv-3058) ; l'ancien, sans vignettes, a la liste des themes en tete du sien
// (Entete.tsx), au-dessus de ses tuiles. Memes classes que ce panneau-la (rig-accueil.css).

import { useEffect, useRef } from 'react'
import { Liste } from '../Liste'
import { FONDS } from '../fond/themes'
import { arreter, type GesteAccueil, type MatierePanneaux, type PanneauTuilesVue } from '../types'
import { Objet } from './dessins'
import { JEUX } from './jeux'
import { TAILLE } from './tailleTextes'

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

/** Avant d'essayer un jeu : la souris qui traverse la rangee pour aller plus bas n'y touche pas. */
const ATTENTE_ESSAI = 180

/** Les jeux d'icones, six par ligne (/draft conv-3066). La souris posee sur un jeu l'essaie : le reste du panneau s'efface
 *  (rig-nouvel-accueil.css), et l'accueil comme les onglets le portent ; un clic le garde. */
function ChoixIcones({ icones, essai, essayer, geste }: { icones: string, essai: string | null, essayer: (jeu: string | null) => void, geste: GesteAccueil }) {
  const attente = useRef(0)
  // La boite a outils ouvre ce panneau SOUS la souris : tant qu'elle n'a pas bouge, le jeu qui se trouve la n'est pas vise
  // (l'essai cacherait les themes des l'ouverture). Le navigateur annonce une entree sans mouvement, jamais un pointermove.
  const bouge = useRef(false)
  useEffect(() => {
    const noter = () => { bouge.current = true }
    document.addEventListener('pointermove', noter, { once: true, capture: true })
    return () => document.removeEventListener('pointermove', noter, true)
  }, [])
  const viser = (jeu: string | null) => {
    if (!bouge.current) return
    clearTimeout(attente.current)
    if (jeu === null || essai !== null) essayer(jeu)
    else attente.current = window.setTimeout(essayer, ATTENTE_ESSAI, jeu)
  }
  const quitter = useRef(essayer)
  useEffect(() => { quitter.current = essayer })
  // Le panneau se ferme sous la souris : l'accueil reprend le jeu garde.
  useEffect(() => () => { clearTimeout(attente.current); quitter.current(null) }, [])
  return (
    <div className={'na-icones' + (essai === null ? '' : ' na-icones--essai')}>
      <p className="na-themes__titre" id="rig-icones-titre">Icônes <small>survoler pour les essayer, cliquer pour garder</small></p>
      <div role="group" aria-labelledby="rig-icones-titre" onPointerLeave={() => viser(null)}>
        {JEUX.map(({ code, nom }) => (
          <button type="button" key={code} aria-pressed={icones === code} onPointerEnter={() => viser(code)} onClick={() => geste('icones', code)}>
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

/** La jauge de la taille des textes : des barres qui montent, du petit « A » au grand. On la tire, on clique une barre, ou les
 *  fleches ; pendant qu'on la tire, le reste du panneau s'efface pour laisser voir les widgets (rig-nouvel-accueil.css). */
function JaugeTextes({ taille, changer }: { taille: number, changer: (taille: number) => void }) {
  return (
    <div className="na-taille">
      <span className="rig-saisie-champ__libelle" id="rig-taille-titre">Taille des textes</span>
      <b aria-hidden="true">A</b>
      <span className="na-taille__jauge">
        {CRANS.map((c, i) => <i key={c} className={c === taille ? 'na-taille__pleine na-taille__ici' : c < taille ? 'na-taille__pleine' : ''} style={{ height: `${30 + 70 * i / (CRANS.length - 1)}%` }} aria-hidden="true" />)}
        <input type="range" min={TAILLE.min} max={TAILLE.max} step={TAILLE.pas} value={taille} aria-labelledby="rig-taille-titre" aria-valuetext={`${taille} %`}
               onChange={(e) => changer(Number(e.target.value))} />
      </span>
      <b aria-hidden="true">A</b>
      <button type="button" title="Revenir à la taille normale" disabled={taille === TAILLE.normale} onClick={() => changer(TAILLE.normale)}>{taille} %</button>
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
  taille: number
  changerTaille: (taille: number) => void
  /** Le jeu d'icones garde, et celui que la souris essaie. */
  icones: string
  essai: string | null
  essayer: (jeu: string | null) => void
  geste: GesteAccueil
}

export function Reglages({ panneau, taille, changerTaille, icones, essai, essayer, geste }: ProprietesReglages) {
  return (
    <>
      {/* Voile transparent plein ecran : un clic AILLEURS ferme le panneau. */}
      <div className="rig-voile-clic" onClick={() => geste('fermerPanneauTuiles')} onMouseDown={arreter}></div>
      <div className="rig-tuiles-panneau rig-panneau" role="dialog" aria-label="Apparence" onMouseDown={arreter}>
        <ApercusThemes panneau={panneau} geste={geste} />
        <ChoixIcones icones={icones} essai={essai} essayer={essayer} geste={geste} />
        <div className="na-options">
          <JaugeTextes taille={taille} changer={changerTaille} />
          <ChoixPanneaux panneau={panneau} geste={geste} />
          <BasculeAccueil ancien={false} geste={geste} />
        </div>
      </div>
    </>
  )
}
