// L'HABIT D'UN THEME (conv-2630, 16/12/2026) : la matiere de ses cartes et leurs couleurs. Chaque theme a le sien,
// comme il a son fond (../fond/themes.ts) : changer de theme change les deux ensemble.
//
// Les couleurs suivent celles du theme (wwwroot/rig-charte.css), reglees pour se lire sur ces matieres. Les textes et
// les trois etats (a relancer, a reprendre, a traiter) passent par `lisible` : la teinte est poussee vers le texte
// jusqu'au contraste voulu. habits.test.ts mesure chaque couple de couleurs de chaque theme.

import type { CSSProperties } from 'react'

/** Six cadrans, et le billet du theme petale. */
export type Matiere = 'gravure' | 'horloge' | 'pierres' | 'eclipse' | 'hologramme' | 'vitrail' | 'billet'

interface Palette {
  matiere: Matiere
  /** Theme de nuit : surfaces sombres, textes clairs. */
  nuit?: true
  /** Le fond du theme est sombre sous des cartes claires (la prairie au couchant) : le texte pose dessus est clair. */
  fondSombre?: true
  surface: string
  texte: string
  second: string
  accent: string
  surAccent: string
  relancer: string
  reprendre: string
  traiter: string
  /** Registre, tribunal, suivis, comptabilite : les teintes du menu. */
  domaines: [string, string, string, string]
  /** Le texte pose a meme le fond, et le voile qui le garde lisible (composantes rouge, verte, bleue). */
  surFond: string
  voile: [number, number, number]
  /** Le corps d'une carte sombre : sa lumiere et son ombre. */
  corps: [string, string]
  /** Le metal des gravures et des lunettes : sombre, eclat, moyen. */
  metal: [string, string, string]
}

export const PALETTES: Record<string, Palette> = {
  clair: {
    matiere: 'gravure', surface: '#FFFFFF', texte: '#15171F', second: '#555B6C', accent: '#8A5E14', surAccent: '#FFFFFF',
    relancer: '#D92D20', reprendre: '#E08A00', traiter: '#4560C2', domaines: ['#B07A1E', '#4560C2', '#C0502F', '#D9773A'],
    surFond: '#15171F', voile: [250, 249, 247], corps: ['#262937', '#12141D'], metal: ['#A87426', '#F6DFA4', '#D9A441'],
  },
  sombre: {
    matiere: 'horloge', nuit: true, surface: '#171D34', texte: '#EEF0F7', second: '#B3B9CC', accent: '#D9B26A', surAccent: '#1A1408',
    relancer: '#FF6B5E', reprendre: '#F5B912', traiter: '#8CA4F0', domaines: ['#D9B26A', '#8CA4F0', '#E08873', '#E0A06E'],
    surFond: '#FFFFFF', voile: [6, 12, 34], corps: ['#1D2A55', '#0A1130'], metal: ['#B98B3E', '#FFF0C9', '#E4BE76'],
  },
  violet: {
    matiere: 'hologramme', surface: '#FFFFFF', texte: '#17182B', second: '#585B74', accent: '#5F4BEA', surAccent: '#FFFFFF',
    relancer: '#DB2F3A', reprendre: '#E88A1A', traiter: '#5F4BEA', domaines: ['#5F4BEA', '#2C6BE0', '#D0366C', '#C4731F'],
    surFond: '#17182B', voile: [247, 244, 238], corps: ['#4632C4', '#1F1668'], metal: ['#8F7CFF', '#F1EDFF', '#8FE3F5'],
  },
  orange: {
    matiere: 'eclipse', fondSombre: true, surface: '#FFFFFF', texte: '#141416', second: '#57575F', accent: '#A34E08', surAccent: '#FFFFFF',
    relancer: '#D92D20', reprendre: '#F59E0B', traiter: '#3F3F46', domaines: ['#D97706', '#5B5B64', '#D2490A', '#B45F06'],
    surFond: '#FFFFFF', voile: [24, 22, 22], corps: ['#2B2622', '#0E0D0E'], metal: ['#E86A10', '#FFE3A6', '#F9A825'],
  },
  argile: {
    matiere: 'vitrail', surface: '#FBF6F0', texte: '#2A2622', second: '#635A51', accent: '#9C4220', surAccent: '#FFFFFF',
    relancer: '#C2362A', reprendre: '#DE8A1C', traiter: '#2F8780', domaines: ['#C2603A', '#2F8780', '#B8442E', '#B8641F'],
    surFond: '#34141A', voile: [255, 242, 228], corps: ['#7E2029', '#3C0C16'], metal: ['#E08B62', '#FFEBD6', '#F2B48F'],
  },
  barbie: {
    matiere: 'pierres', surface: '#FFFFFF', texte: '#2A0F1E', second: '#7A4A62', accent: '#C8126F', surAccent: '#FFFFFF',
    relancer: '#D3222A', reprendre: '#F08C1E', traiter: '#7A5CF0', domaines: ['#E0167A', '#5E70EA', '#E04848', '#DD7A2E'],
    surFond: '#2A0F1E', voile: [255, 240, 247], corps: ['#D81374', '#8E0A50'], metal: ['#FFB3D6', '#FFFFFF', '#FFD3E7'],
  },
  petale: {
    matiere: 'billet', surface: '#FFFFFF', texte: '#2B1A20', second: '#6E5560', accent: '#A63E66', surAccent: '#FFFFFF',
    relancer: '#CF2F2A', reprendre: '#E0902E', traiter: '#6F7FC4', domaines: ['#B8507A', '#5F70B8', '#BF4D36', '#B8703F'],
    surFond: '#2B1A20', voile: [253, 246, 246], corps: ['#9C4468', '#531B35'], metal: ['#E5A892', '#FFF3EA', '#F4C8B4'],
  },
  rosenoir: {
    matiere: 'gravure', surface: '#FFFFFF', texte: '#111111', second: '#5A5A5E', accent: '#C8125F', surAccent: '#FFFFFF',
    relancer: '#D6202B', reprendre: '#F0921E', traiter: '#17131C', domaines: ['#E0186F', '#5F5F70', '#DE3B3B', '#C86A24'],
    surFond: '#111111', voile: [250, 246, 244], corps: ['#2A1A24', '#08070A'], metal: ['#FF2D87', '#FFD3E6', '#FF7FB6'],
  },
  framboise: {
    matiere: 'hologramme', nuit: true, surface: '#33182A', texte: '#F9EBF2', second: '#D5BBC8', accent: '#FF8FC2', surAccent: '#2A0A1A',
    relancer: '#FF6F62', reprendre: '#F7BE2C', traiter: '#B7A6FF', domaines: ['#FF8FC2', '#A9B4FF', '#FF9385', '#FFB27F'],
    surFond: '#FFFFFF', voile: [24, 5, 15], corps: ['#7A2453', '#2E0A1E'], metal: ['#FF8FC2', '#FFF0F7', '#FFC2DD'],
  },
}

// ---------------- Le calcul des couleurs ----------------

type Rvb = [number, number, number]
const rvb = (h: string): Rvb => [parseInt(h.slice(1, 3), 16), parseInt(h.slice(3, 5), 16), parseInt(h.slice(5, 7), 16)]
const hexa = (c: Rvb) => '#' + c.map((v) => Math.round(Math.min(255, Math.max(0, v))).toString(16).padStart(2, '0')).join('')

/** `part` de 0 (la premiere couleur) a 1 (la seconde). */
export function meler(a: string, b: string, part: number): string {
  const x = rvb(a), y = rvb(b)
  return hexa([x[0] + (y[0] - x[0]) * part, x[1] + (y[1] - x[1]) * part, x[2] + (y[2] - x[2]) * part])
}

function clarte(h: string): number {
  const [r, v, b] = rvb(h).map((c) => c / 255).map((c) => (c <= .04045 ? c / 12.92 : ((c + .055) / 1.055) ** 2.4)) as Rvb
  return .2126 * r + .7152 * v + .0722 * b
}

/** Le rapport de contraste des regles d'accessibilite (WCAG) : 4,5 au moins pour un texte. */
export function contraste(a: string, b: string): number {
  const x = clarte(a), y = clarte(b)
  return (Math.max(x, y) + .05) / (Math.min(x, y) + .05)
}

/** La meme teinte, poussee vers `vers` jusqu'a se lire sur `fond`. */
export function lisible(teinte: string, fond: string, vers: string, seuil = 4.6): string {
  let c = teinte
  for (let part = .06; contraste(c, fond) < seuil && part <= 1; part += .06) c = meler(teinte, vers, part)
  return c
}

/** Le corps des cartes gravees : un theme vif s'assombrit, sinon les trois etats s'y confondent. */
function creux([lumiere, ombre]: [string, string]): [string, string] {
  if (clarte(meler(lumiere, ombre, .4)) <= .05) return [lumiere, ombre]
  return [meler(lumiere, '#12020C', .62), meler(ombre, '#12020C', .62)]
}

const DOMAINES = ['rcs', 'jud', 'surv', 'compta'] as const

/** Les couleurs derivees d'une palette, par nom de variable CSS (sans `--na-`). */
export function couleurs(p: Palette): Record<string, string> {
  const voile = hexa(p.voile), sombre = Boolean(p.nuit || p.fondSombre), [creuxA, creuxB] = creux(p.corps), milieu = meler(creuxA, creuxB, .4)
  const c: Record<string, string> = {
    surface: p.surface, texte: p.texte, second: p.second, accent: p.accent, 'sur-accent': p.surAccent,
    'accent-texte': lisible(p.accent, p.surface, p.texte),
    relancer: p.relancer, reprendre: p.reprendre, traiter: p.traiter,
    'relancer-texte': lisible(p.relancer, p.surface, p.texte),
    'reprendre-texte': lisible(p.reprendre, p.surface, p.texte),
    'traiter-texte': lisible(p.traiter, p.surface, p.texte),
    'relancer-creux': lisible(p.relancer, milieu, '#FFFFFF', 4),
    'reprendre-creux': lisible(p.reprendre, milieu, '#FFFFFF', 4),
    'traiter-creux': lisible(p.traiter, milieu, '#FFFFFF', 4),
    'sur-fond': p.surFond, voile: p.voile.join(','),
    'alerte-fond': lisible(p.relancer, voile, p.surFond, sombre ? 8 : 5),
    'accent-fond': lisible(sombre ? p.metal[2] : p.accent, voile, p.surFond),
    'corps-1': p.corps[0], 'corps-2': p.corps[1], 'creux-1': creuxA, 'creux-2': creuxB,
    'metal-1': p.metal[0], 'metal-2': p.metal[1], 'metal-3': p.metal[2],
    filet: p.nuit ? 'rgba(255,255,255,.13)' : `color-mix(in srgb, ${p.texte} 13%, transparent)`,
    survol: p.nuit ? 'rgba(255,255,255,.09)' : `color-mix(in srgb, ${p.accent} 9%, transparent)`,
    ombre: p.nuit ? '0,0,0' : rvb(meler(p.texte, p.accent, .25)).map(Math.round).join(','),
  }
  DOMAINES.forEach((nom, i) => {
    c[`domaine-${nom}`] = p.domaines[i]!
    c[`domaine-${nom}-texte`] = lisible(p.domaines[i]!, p.surface, p.texte)
  })
  return c
}

export interface Habit {
  matiere: Matiere
  nuit: boolean
  palette: Palette
  /** Les variables CSS du nouvel accueil, posees sur sa racine (wwwroot/rig-nouvel-accueil.css les lit). */
  style: CSSProperties
}

const habits = new Map<string, Habit>()

/** L'habit d'un theme ; un code inconnu prend celui du clair, comme ThemesRig.De. */
export function habitDe(theme: string): Habit {
  const palette = PALETTES[theme] ?? PALETTES.clair!
  let habit = habits.get(theme)
  if (!habit) {
    habit = {
      matiere: palette.matiere, nuit: Boolean(palette.nuit), palette,
      style: Object.fromEntries(Object.entries(couleurs(palette)).map(([nom, valeur]) => [`--na-${nom}`, valeur])) as CSSProperties,
    }
    habits.set(theme, habit)
  }
  return habit
}
