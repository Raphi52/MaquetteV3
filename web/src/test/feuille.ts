// LES REGLES D'UNE FEUILLE DE wwwroot/, jouees sur le vrai DOM d'un test : jsdom ne charge aucune feuille, et un test qui ne lit
// que le balisage ne voit ni une regle plus precise qui repeint un panneau (Visionneuse.test.tsx), ni une couleur ecrite en dur
// qui ne suit pas le reglage Panneaux (plan-206476cf, 19/12/2026).

import { readFileSync } from 'node:fs'
import { join } from 'node:path'

/** Un fichier du depot (chemin depuis sa racine), fins de ligne normalisees. */
export const lireDepot = (fichier: string) => readFileSync(join(import.meta.dirname, '../../..', fichier), 'utf8').replace(/\r\n/g, '\n')

export interface Regle { selecteur: string, declarations: string }

/** Une liste de selecteurs, coupee a ses virgules hors parentheses (:is, :not). */
export function decouper(liste: string): string[] {
  const morceaux: string[] = []
  let profondeur = 0, debut = 0
  for (let i = 0; i < liste.length; i++) {
    if (liste[i] === '(') profondeur++
    else if (liste[i] === ')') profondeur--
    else if (liste[i] === ',' && profondeur === 0) { morceaux.push(liste.slice(debut, i)); debut = i + 1 }
  }
  return [...morceaux, liste.slice(debut)].map((m) => m.trim()).filter(Boolean)
}

/** Toutes les regles d'une feuille, un selecteur a la fois ; celles des @media et @container aussi (le test en est plus strict). */
export function lireRegles(feuille: string): Regle[] {
  return [...feuille.replace(/\/\*[\s\S]*?\*\//g, '').matchAll(/([^{}]+)\{([^{}]*)\}/g)]
    .flatMap(([, liste, declarations]) => decouper(liste!).map((selecteur) => ({ selecteur, declarations: declarations! })))
}

/** Les regles qui s'appliquent AU REPOS (ni survol ni focus) a l'element lui-meme (pas a ses pseudo-elements). */
export function auRepos(e: Element, regles: Regle[]): Regle[] {
  return regles.filter(({ selecteur }) => {
    if (/:hover|:focus|:active|::/.test(selecteur)) return false
    try { return e.matches(selecteur) } catch { return false }
  })
}

/** Les jetons que la portee .rig-panneau re-declare en Clair et en Sombre (wwwroot/rig-panneaux.css, calcules par « npm run charte »). */
export function jetonsDuPanneauCss(): Set<string> {
  const bloc = /\[data-rig-panneaux="clair"\]\[data-rig-theme="[\w-]+"\] \.rig-panneau \{([^}]*)\}/.exec(lireDepot('wwwroot/rig-panneaux.css'))![1]!
  return new Set([...bloc.matchAll(/(--rig-[\w-]+)\s*:/g)].map((m) => m[1]!))
}

const COULEUR = /^(?:color|background(?:-color|-image)?|border(?:-(?:top|right|bottom|left))?(?:-color)?|box-shadow|outline(?:-color)?|fill|stroke|caret-color|text-decoration(?:-color)?|accent-color)$/
/** Une couleur ecrite en dur, repli d'un var() compris (« var(--rig-accent, #E8A317) ») : le nom des jetons est ote avant. */
const EN_DUR = /#[0-9a-f]{3,8}\b|\b(?:rgba?|hsla?|hwb|lab|lch|oklab|oklch)\(|\b(?:white|black|gray|grey|red|blue|green|orange|yellow|silver)\b/i

/**
 * Ce qui, dans les regles appliquees a la racine et a ce qu'elle contient (dans un etat au moins), ne suivrait pas le reglage
 * Panneaux : une couleur ecrite en dur, un jeton que le panneau ne re-declare pas (l'or du theme, le degrade « ok », un jeton
 * qui n'existe pas) -- sauf les mesures de la portee (--rig-panneau-*) et les `permis` --, la couleur de la PAGE en fond.
 */
export function horsDuPanneau(racine: Element, regles: Regle[], permis: Set<string>): string[] {
  // Seules les regles qui posent une couleur et dont chaque classe (hors :not) est dans la page peuvent s'appliquer : les
  // autres ne sont pas jouees (des milliers de regles contre chaque element depassaient le delai d'un test).
  const classes = new Set([...racine.ownerDocument.querySelectorAll('[class]')].flatMap((e) => [...e.classList]))
  const candidates = regles.filter(({ selecteur, declarations }) =>
    declarations.split(';').some((d) => COULEUR.test(d.slice(0, d.indexOf(':')).trim()))
    && [...selecteur.replace(/:not\([^)]*\)/g, '').matchAll(/\.([\w-]+)/g)].every((m) => classes.has(m[1]!)))
  const fautes = new Set<string>()
  for (const e of [racine, ...racine.querySelectorAll('*')]) {
    for (const { selecteur, declarations } of dansUnEtat(e, candidates)) {
      for (const d of declarations.split(';')) {
        const deux = d.indexOf(':')
        if (deux < 0) continue
        const propriete = d.slice(0, deux).trim(), valeur = d.slice(deux + 1).trim()
        if (!COULEUR.test(propriete)) continue
        const etrangers = [...valeur.matchAll(/var\((--[\w-]+)/g)].map((m) => m[1]!).filter((j) => !permis.has(j) && !j.startsWith('--rig-panneau-'))
        if (EN_DUR.test(valeur.replace(/var\(--[\w-]+/g, 'var(')) || etrangers.length > 0
            || (propriete.startsWith('background') && valeur.includes('var(--rig-fond)')))
          fautes.add(`${selecteur} { ${propriete}: ${valeur} }`)
      }
    }
  }
  return [...fautes]
}

/** Les regles qui s'appliquent a l'element DANS UN ETAT au moins : au repos, survole, au focus, appuye, et ses pseudo-elements. */
export function dansUnEtat(e: Element, regles: Regle[]): Regle[] {
  return regles.filter(({ selecteur }) => {
    const sans = selecteur.replace(/::[\w-]+|:(?:hover|focus-visible|focus-within|focus|active)\b/g, '')
    try { return e.matches(sans) } catch { return false }
  })
}
