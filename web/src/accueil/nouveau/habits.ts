// L'HABIT D'UN THEME (conv-2630, 16/12/2026) : les couleurs du nouvel accueil. Chaque theme a les siennes, comme il a son
// fond (../fond/themes.ts) : changer de theme change les deux ensemble.
//
// Elles suivent celles du theme (wwwroot/rig-charte.css), reglees pour se lire sur les widgets. Les textes et
// les trois etats (a relancer, a reprendre, a traiter) passent par `lisible` : la teinte est poussee vers le texte
// jusqu'au contraste voulu. habits.test.ts mesure chaque couple de couleurs de chaque theme.

import type { CSSProperties } from 'react'
import type { MatierePanneaux } from '../types'

export interface Palette {
  /** Theme de nuit : surfaces sombres, textes clairs. */
  nuit?: true
  /** Le fond du theme est sombre sous des widgets clairs (la prairie au couchant) : le texte pose dessus est clair. */
  fondSombre?: true
  surface: string
  texte: string
  second: string
  accent: string
  surAccent: string
  relancer: string
  reprendre: string
  traiter: string
  /** Registre, tribunal, suivis, comptabilite : teintes communes au menu et à la charte. */
  domaines: [string, string, string, string]
  /** Teintes propres à la barre du bas quand elle se distingue de la charte. */
  barre?: Palette['domaines']
  /** Le texte pose a meme le fond, et le voile qui le garde lisible (composantes rouge, verte, bleue). */
  surFond: string
  voile: [number, number, number]
  /** Le corps du theme, lumiere et ombre : charte.ts en tire le menu et les titres du reste de l'application. */
  corps: [string, string]
  /** Le metal des liseres : sombre, eclat, moyen. */
  metal: [string, string, string]
}

const OR_BOUQUET = '#E4BD73'

export const PALETTES: Record<string, Palette> = {
  clair: {
    surface: '#FFFFFF', texte: '#15171F', second: '#555B6C', accent: '#8A5E14', surAccent: '#FFFFFF',
    relancer: '#D92D20', reprendre: '#E08A00', traiter: '#4560C2', domaines: ['#B07A1E', '#4560C2', '#C0502F', '#D9773A'],
    surFond: '#15171F', voile: [250, 249, 247], corps: ['#262937', '#12141D'], metal: ['#A87426', '#F6DFA4', '#D9A441'],
  },
  sombre: {
    nuit: true, surface: '#171D34', texte: '#EEF0F7', second: '#B3B9CC', accent: '#D9B26A', surAccent: '#1A1408',
    relancer: '#FF6B5E', reprendre: '#F5B912', traiter: '#8CA4F0', domaines: ['#D9B26A', '#8CA4F0', '#E08873', '#E0A06E'],
    surFond: '#FFFFFF', voile: [6, 12, 34], corps: ['#1D2A55', '#0A1130'], metal: ['#B98B3E', '#FFF0C9', '#E4BE76'],
  },
  violet: {
    surface: '#FFFFFF', texte: '#17182B', second: '#585B74', accent: '#5F4BEA', surAccent: '#FFFFFF',
    relancer: '#DB2F3A', reprendre: '#E88A1A', traiter: '#5F4BEA', domaines: ['#5F4BEA', '#2C6BE0', '#D0366C', '#C4731F'],
    surFond: '#17182B', voile: [247, 244, 238], corps: ['#4632C4', '#1F1668'], metal: ['#8F7CFF', '#F1EDFF', '#8FE3F5'],
  },
  orange: {
    fondSombre: true, surface: '#FFFFFF', texte: '#141416', second: '#57575F', accent: '#A34E08', surAccent: '#FFFFFF',
    relancer: '#D92D20', reprendre: '#F59E0B', traiter: '#3F3F46', domaines: ['#D97706', '#5B5B64', '#D2490A', '#B45F06'],
    surFond: '#FFFFFF', voile: [24, 22, 22], corps: ['#2B2622', '#0E0D0E'], metal: ['#E86A10', '#FFE3A6', '#F9A825'],
  },
  argile: {
    surface: '#FBF6F0', texte: '#2A2622', second: '#635A51', accent: '#9C4220', surAccent: '#FFFFFF',
    relancer: '#C2362A', reprendre: '#DE8A1C', traiter: '#2F8780', domaines: ['#C2603A', '#2F8780', '#B8442E', '#B8641F'],
    surFond: '#34141A', voile: [255, 242, 228], corps: ['#7E2029', '#3C0C16'], metal: ['#E08B62', '#FFEBD6', '#F2B48F'],
  },
  barbie: {
    surface: '#FFFFFF', texte: '#2A0F1E', second: '#7A4A62', accent: '#C8126F', surAccent: '#FFFFFF',
    relancer: '#D3222A', reprendre: '#F08C1E', traiter: '#7A5CF0', domaines: ['#E0167A', '#5E70EA', '#E04848', '#DD7A2E'],
    surFond: '#2A0F1E', voile: [255, 240, 247], corps: ['#D81374', '#8E0A50'], metal: ['#FFB3D6', '#FFFFFF', '#FFD3E7'],
  },
  petale: {
    surface: '#FFFFFF', texte: '#2B1A20', second: '#6E5560', accent: '#A63E66', surAccent: '#FFFFFF',
    relancer: '#CF2F2A', reprendre: '#E0902E', traiter: '#6F7FC4', domaines: ['#B8507A', '#5F70B8', '#BF4D36', '#B8703F'],
    surFond: '#2B1A20', voile: [253, 246, 246], corps: ['#9C4468', '#531B35'], metal: ['#E5A892', '#FFF3EA', '#F4C8B4'],
  },
  rosenoir: {
    surface: '#FFFFFF', texte: '#111111', second: '#5A5A5E', accent: '#C8125F', surAccent: '#FFFFFF',
    relancer: '#D6202B', reprendre: '#F0921E', traiter: '#17131C', domaines: ['#E0186F', '#5F5F70', '#DE3B3B', '#C86A24'],
    surFond: '#111111', voile: [250, 246, 244], corps: ['#2A1A24', '#08070A'], metal: ['#FF2D87', '#FFD3E6', '#FF7FB6'],
  },
  framboise: {
    nuit: true, surface: '#33182A', texte: '#F9EBF2', second: '#D5BBC8', accent: '#FF8FC2', surAccent: '#2A0A1A',
    relancer: '#FF6F62', reprendre: '#F7BE2C', traiter: '#B7A6FF', domaines: ['#FF8FC2', '#A9B4FF', '#FF9385', '#FFB27F'],
    surFond: '#FFFFFF', voile: [24, 5, 15], corps: ['#7A2453', '#2E0A1E'], metal: ['#FF8FC2', '#FFF0F7', '#FFC2DD'],
  },

  // ---------------- Les tableaux vivants (conv-2681) : leurs couleurs sont prises dans leur peinture ----------------
  // charte.ts en tire aussi les couleurs du reste de l'application.
  sakura: {
    surface: '#FFFFFF', texte: '#2C1A20', second: '#6F545D', accent: '#B23A63', surAccent: '#FFFFFF',
    relancer: '#CF2B36', reprendre: '#E0902E', traiter: '#4F8466', domaines: ['#C2507A', '#4F8466', '#C1503A', '#B9713C'],
    surFond: '#2C1A20', voile: [252, 243, 245], corps: ['#B0476C', '#5C1F38'], metal: ['#D98BA3', '#FFF3F5', '#F3BFCF'],
  },
  glycine: {
    surface: '#FFFFFF', texte: '#20182E', second: '#5F5574', accent: '#6B45B8', surAccent: '#FFFFFF',
    relancer: '#C92F4B', reprendre: '#D98A1E', traiter: '#3F7FA8', domaines: ['#7B52C7', '#3F7FA8', '#B8457F', '#A8782A'],
    surFond: '#20182E', voile: [248, 244, 252], corps: ['#6A48B0', '#33206A'], metal: ['#A98BE0', '#F6F0FF', '#D3C2F4'],
  },
  nuages: {
    surface: '#FFFFFF', texte: '#2B1F2C', second: '#6A5664', accent: '#B0483F', surAccent: '#FFFFFF',
    relancer: '#C5262E', reprendre: '#E38A1C', traiter: '#3F7E96', domaines: ['#C05A45', '#3F7E96', '#A8497A', '#B5722C'],
    surFond: '#2B1F2C', voile: [255, 243, 236], corps: ['#3F6C86', '#1D3550'], metal: ['#D98C66', '#FFF1E2', '#F6C3A0'],
  },
  dunes: {
    surface: '#FFFFFF', texte: '#2E1B14', second: '#6D5145', accent: '#A8481C', surAccent: '#FFFFFF',
    relancer: '#C4281E', reprendre: '#DE8B1A', traiter: '#5B5C9A', domaines: ['#B5602A', '#5B5C9A', '#B0442F', '#9A6E1E'],
    surFond: '#2E1B14', voile: [255, 241, 229], corps: ['#5A3350', '#27162E'], metal: ['#D2762F', '#FFE7C8', '#F5B172'],
  },
  glacier: {
    surface: '#FFFFFF', texte: '#0C2233', second: '#46606F', accent: '#0B6A93', surAccent: '#FFFFFF',
    relancer: '#CC2A36', reprendre: '#D98612', traiter: '#2459B8', domaines: ['#0F7FA8', '#3556B8', '#B5485A', '#A0732A'],
    surFond: '#0C2233', voile: [238, 248, 251], corps: ['#0E6D96', '#063457'], metal: ['#6FB7D2', '#F4FDFF', '#B7E3F0'],
  },
  nympheas: {
    surface: '#FFFFFF', texte: '#1F2436', second: '#565D78', accent: '#5A4E9C', surAccent: '#FFFFFF',
    relancer: '#BF3350', reprendre: '#D28A22', traiter: '#2F7F78', domaines: ['#6C5FB0', '#2F7F78', '#B84E7C', '#A3782E'],
    surFond: '#1F2436', voile: [244, 243, 250], corps: ['#3E5A78', '#1D2A48'], metal: ['#8C86C8', '#F5F0FF', '#C6BFEA'],
  },
  fresque: {
    surface: '#FFFDF8', texte: '#2C241A', second: '#6A5C49', accent: '#8C6420', surAccent: '#FFFFFF',
    relancer: '#BE3A2C', reprendre: '#D28D1C', traiter: '#3B8482', domaines: ['#A07528', '#3B8482', '#B85F50', '#A86A3C'],
    surFond: '#2C241A', voile: [251, 246, 237], corps: ['#4B8C8A', '#1F4A4E'], metal: ['#B98A3A', '#FFF3D2', '#E6C277'],
  },
  porcelaine: {
    surface: '#FFFFFF', texte: '#101B3A', second: '#4C587A', accent: '#1F45B0', surAccent: '#FFFFFF',
    relancer: '#C82A3A', reprendre: '#D2881A', traiter: '#2E7C9E', domaines: ['#2850B8', '#2E7C9E', '#A8466A', '#97742E'],
    surFond: '#101B3A', voile: [247, 248, 252], corps: ['#1E3C96', '#0B1B52'], metal: ['#8FA8E0', '#FFFFFF', '#C9D6F5'],
  },
  kintsugi: {
    surface: '#FFFFFF', texte: '#1A2A22', second: '#506258', accent: '#80601A', surAccent: '#FFFFFF',
    relancer: '#BE3B28', reprendre: '#CF8A1C', traiter: '#3E7C68', domaines: ['#9A7420', '#3E7C68', '#B4573A', '#A2692C'],
    surFond: '#1A2A22', voile: [241, 247, 241], corps: ['#3F7A62', '#183C30'], metal: ['#B5842C', '#FFF0BE', '#E4B95C'],
  },
  paravent: {
    surface: '#FFFDF6', texte: '#2A1E0C', second: '#675637', accent: '#8A5A0C', surAccent: '#FFFFFF',
    relancer: '#BC3020', reprendre: '#CE8412', traiter: '#2F6E58', domaines: ['#9C6C14', '#2F6E58', '#A8412C', '#5F6E84'],
    surFond: '#2A1E0C', voile: [253, 244, 220], corps: ['#1F4A3A', '#0C231B'], metal: ['#C08A26', '#FFF0B8', '#EBC157'],
  },
  laque: {
    nuit: true, surface: '#1B1612', texte: '#F8F1E4', second: '#C9BCA6', accent: '#E0B65E', surAccent: '#1C1406',
    relancer: '#FF6A58', reprendre: '#F6BE3A', traiter: '#8FD0C0', domaines: ['#E0B65E', '#8FD0C0', '#F09A86', '#D9A0B4'],
    surFond: '#FFFFFF', voile: [12, 9, 7], corps: ['#2A2018', '#080605'], metal: ['#B98A34', '#FFF3CF', '#E8C472'],
  },
  bouquet: {
    nuit: true, surface: '#1B1D20', texte: '#FCFAF4', second: '#DBD9D2', accent: OR_BOUQUET, surAccent: '#20190D',
    relancer: '#FF6E62', reprendre: '#F4B942', traiter: '#A9C08A', domaines: [OR_BOUQUET, '#A9C08A', '#F08A9A', '#E3B368'],
    barre: ['#FFAC83', '#91C8F6', '#F690AF', '#C7A4F5'],
    surFond: '#FFFFFF', voile: [12, 14, 16], corps: ['#383A3B', '#0C0E10'], metal: ['#B78A43', '#FFF2CD', OR_BOUQUET],
  },
  paon: {
    nuit: true, surface: '#0E2426', texte: '#EAF6F1', second: '#AFC8C2', accent: '#D8B456', surAccent: '#151003',
    relancer: '#FF6F5E', reprendre: '#F2BC3E', traiter: '#63C7C9', domaines: ['#D8B456', '#63C7C9', '#EE8F7A', '#9DCB6E'],
    surFond: '#FFFFFF', voile: [5, 16, 18], corps: ['#0F4A52', '#04191F'], metal: ['#9C8A34', '#F6F0C0', '#D6BE62'],
  },
  amethyste: {
    nuit: true, surface: '#251638', texte: '#F5EEFC', second: '#CBBBDD', accent: '#C9A2FF', surAccent: '#1E0B36',
    relancer: '#FF6E78', reprendre: '#F6BC40', traiter: '#8FB6FF', domaines: ['#C9A2FF', '#8FB6FF', '#FF95B4', '#EDBE7E'],
    surFond: '#FFFFFF', voile: [20, 9, 32], corps: ['#5A2C92', '#1E0B3A'], metal: ['#9E74DC', '#F7EEFF', '#D6BCFA'],
  },
  automne: {
    nuit: true, surface: '#2A1310', texte: '#FBECE4', second: '#D6B6A8', accent: '#FFA15C', surAccent: '#2A0F04',
    relancer: '#FF6A5A', reprendre: '#F8C040', traiter: '#B9C27E', domaines: ['#FFA15C', '#B9C27E', '#FF8A78', '#E6B66A'],
    surFond: '#FFFFFF', voile: [22, 8, 6], corps: ['#7A1E16', '#210705'], metal: ['#D2632A', '#FFE6C4', '#F9A55E'],
  },
  foret: {
    nuit: true, surface: '#14261A', texte: '#EEF6E8', second: '#B9CBB2', accent: '#E3C36A', surAccent: '#191403',
    relancer: '#FF7462', reprendre: '#F3BE3F', traiter: '#8FD08A', domaines: ['#E3C36A', '#8FD08A', '#F09A7A', '#86C6BC'],
    surFond: '#FFFFFF', voile: [8, 18, 10], corps: ['#24502E', '#0A1D10'], metal: ['#A98F3C', '#FFF6CF', '#E0CB7E'],
  },
  vague: {
    nuit: true, surface: '#0C2A2B', texte: '#EAF8F4', second: '#ACCCC6', accent: '#FFBE6A', surAccent: '#221203',
    relancer: '#FF7A62', reprendre: '#F9C24A', traiter: '#5FD0BC', domaines: ['#FFBE6A', '#5FD0BC', '#FF9A7C', '#8CC0F0'],
    surFond: '#FFFFFF', voile: [4, 22, 24], corps: ['#0F5A52', '#031C1E'], metal: ['#D88A34', '#FFEBC4', '#FBC272'],
  },
  abysses: {
    nuit: true, surface: '#0B1F38', texte: '#EAF4FC', second: '#AFC5DA', accent: '#8FD3F5', surAccent: '#04182A',
    relancer: '#FF7673', reprendre: '#F5BE4C', traiter: '#9FB4FF', domaines: ['#8FD3F5', '#9FB4FF', '#F7A9A0', '#E9C08E'],
    surFond: '#FFFFFF', voile: [3, 15, 32], corps: ['#12466E', '#041428'], metal: ['#6FB2D8', '#F0FAFF', '#B4DDF2'],
  },
  aurore: {
    nuit: true, surface: '#10222A', texte: '#E9F7F1', second: '#AAC6C0', accent: '#6FE3A4', surAccent: '#04210F',
    relancer: '#FF7470', reprendre: '#F4BF48', traiter: '#A99BFF', domaines: ['#6FE3A4', '#A99BFF', '#F79AA6', '#E6C06C'],
    surFond: '#FFFFFF', voile: [5, 14, 20], corps: ['#12483E', '#04141A'], metal: ['#3FBF7E', '#E4FFF0', '#86EDB6'],
  },
  etoiles: {
    nuit: true, surface: '#171B36', texte: '#EEF0FB', second: '#B7BDD9', accent: '#F0C79A', surAccent: '#23150A',
    relancer: '#FF7575', reprendre: '#F5BD4A', traiter: '#93B0FF', domaines: ['#F0C79A', '#93B0FF', '#EFA0B8', '#C9A8F0'],
    surFond: '#FFFFFF', voile: [9, 11, 28], corps: ['#27306A', '#0A0D26'], metal: ['#A9AFD6', '#FFFFFF', '#D5D9F0'],
  },
}

// ---------------- Le calcul des couleurs ----------------

type Rvb = [number, number, number]
export const rvb = (h: string): Rvb => [parseInt(h.slice(1, 3), 16), parseInt(h.slice(3, 5), 16), parseInt(h.slice(5, 7), 16)]
export const hexa = (c: Rvb) => '#' + c.map((v) => Math.round(Math.min(255, Math.max(0, v))).toString(16).padStart(2, '0')).join('')

/** `part` de 0 (la premiere couleur) a 1 (la seconde). */
export function meler(a: string, b: string, part: number): string {
  const x = rvb(a), y = rvb(b)
  return hexa([x[0] + (y[0] - x[0]) * part, x[1] + (y[1] - x[1]) * part, x[2] + (y[2] - x[2]) * part])
}

export function clarte(h: string): number {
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
  return contraste(c, fond) < seuil ? vers : c
}

const DOMAINES = ['rcs', 'jud', 'surv', 'compta'] as const

/** Les couleurs derivees d'une palette, par nom de variable CSS (sans `--na-`). */
export function couleurs(p: Palette): Record<string, string> {
  const voile = hexa(p.voile), sombre = Boolean(p.nuit || p.fondSombre)
  const c: Record<string, string> = {
    surface: p.surface, texte: p.texte, second: p.second, accent: p.accent, 'sur-accent': p.surAccent,
    'accent-texte': lisible(p.accent, p.surface, p.texte),
    relancer: p.relancer, reprendre: p.reprendre, traiter: p.traiter,
    'relancer-texte': lisible(p.relancer, p.surface, p.texte),
    'reprendre-texte': lisible(p.reprendre, p.surface, p.texte),
    'traiter-texte': lisible(p.traiter, p.surface, p.texte),
    'sur-fond': p.surFond, voile: p.voile.join(','),
    'accent-fond': lisible(sombre ? p.metal[2] : p.accent, voile, p.surFond),
    'metal-1': p.metal[0], 'metal-2': p.metal[1], 'metal-3': p.metal[2],
    filet: p.nuit ? 'rgba(255,255,255,.13)' : `color-mix(in srgb, ${p.texte} 13%, transparent)`,
    survol: p.nuit ? 'rgba(255,255,255,.09)' : `color-mix(in srgb, ${p.accent} 9%, transparent)`,
    ombre: p.nuit ? '0,0,0' : rvb(meler(p.texte, p.accent, .25)).map(Math.round).join(','),
  }
  const barre = p.barre ?? p.domaines
  DOMAINES.forEach((nom, i) => {
    c[`domaine-${nom}-texte`] = lisible(barre[i]!, p.surface, p.texte)
  })
  return c
}

export interface Habit {
  nuit: boolean
  /** Panneaux de verre : la surface laisse voir le fond, floute (rig-na--verre). */
  verre: boolean
  /** Les variables CSS du nouvel accueil, posees sur sa racine (wwwroot/rig-nouvel-accueil.css les lit). */
  style: CSSProperties
}

const habits = new Map<string, Habit>()

/**
 * Les panneaux choisis A COTE du theme (conv-2845) : le fond, les liseres et les teintes restent ceux du theme, seules la
 * surface et ses textes changent. « theme » : des panneaux de nuit a la teinte du theme ; « sombre » : du noir et des gris
 * neutres (22/12/2026, conv-3101) ; « verre » : la surface du theme, claire le jour. Un theme de nuit aux panneaux clairs garde
 * son texte clair sur le fond (`fondSombre`).
 */
export function palettePanneaux(p: Palette, panneaux: MatierePanneaux): Palette {
  if (panneaux === 'clair' && p.nuit) {
    const { nuit: _, ...jour } = p
    return { ...jour, fondSombre: true, surface: '#FFFFFF', texte: '#15171F', second: '#555B6C' }
  }
  if (panneaux === 'sombre' || (panneaux === 'theme' && !p.nuit)) {
    const { fondSombre: _, ...reste } = p
    return panneaux === 'sombre'
      ? { ...reste, nuit: true, surface: '#000000', texte: '#F2F2F2', second: '#B8B8B8' }
      : { ...reste, nuit: true, surface: meler('#141826', p.corps[1], .3), texte: '#EEF0F7', second: '#B3B9CC' }
  }
  return p
}

/** Le fond uni (« #rrggbb ») remplace l'image : ce qui est pose dessus s'ecrit en noir ou en blanc, le plus lisible des deux. */
export function paletteFondUni(p: Palette, fondUni: string): Palette {
  if (!fondUni) return p
  const { fondSombre: _, ...reste } = p, blanc = contraste('#FFFFFF', fondUni) > contraste('#000000', fondUni)
  return { ...reste, ...(blanc ? { fondSombre: true } : {}), surFond: blanc ? '#FFFFFF' : '#000000', voile: rvb(fondUni) }
}

/** L'habit d'un theme et de ses panneaux ; un code inconnu prend celui du clair, comme ThemesRig.De. */
export function habitDe(theme: string, panneaux: MatierePanneaux = 'theme', fondUni = ''): Habit {
  const cle = `${theme}|${panneaux}|${fondUni}`
  let habit = habits.get(cle)
  if (!habit) {
    const palette = paletteFondUni(palettePanneaux(PALETTES[theme] ?? PALETTES.clair!, panneaux), fondUni)
    habit = {
      nuit: Boolean(palette.nuit),
      verre: panneaux === 'verre',
      style: Object.fromEntries(Object.entries(couleurs(palette)).map(([nom, valeur]) => [`--na-${nom}`, valeur])) as CSSProperties,
    }
    habits.set(cle, habit)
  }
  return habit
}
