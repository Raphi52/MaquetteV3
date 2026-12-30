// LES MATIERES DES JEUX D'ICONES (conv-3066, 22/12/2026) : ce que devient un petit dessin EN TRAITS dans chacun des vingt-huit
// jeux (jeux.ts). Les grands objets sont des images ; les icones des vues (accueil/vues.ts), la maison et Jarvitel
// (illustrationsBarre.tsx) sont des traces, qui prennent ici les couleurs relevees dans les images de leur jeu.
//
// Une matiere passe par le MEME calcul que les images (teinte.ts) : un jeu y change donc de couleur
// exactement comme ses objets. Les objets d'or gardent leurs tons a clarte fixe, tires du theme (conv-3057).
// StyleDessinsBarre (commandesWeb/Illustrations.tsx) pose le tout sur la page, une seule fois.

import { meler, PALETTES, rvb } from './habits'
import type { Jeu } from './jeux'
import { LISERE_NUIT, peindrePixels } from './teinte'

/** Un degrade du coin haut gauche vers (x, y), ou des hachures d'encre sur une couleur. */
export type Fond = { arrets: [number, string][], x: number, y: number } | { hachures: string, encre: string }

interface Corps { fond: Fond, bord: string, /** Un trait pose sur ce corps. */ sur: string, /** Le coeur des traits epais de la meme vue ; absent, celui du jeu. */ tube?: string }

interface Matieres {
  /** Le corps des objets. Un jeu a plusieurs couleurs en a plusieurs : chaque vue prend la sienne. */
  corps: Corps[]
  /** Un corps plus sombre, le papier, et la piece qui ressort (rouge, le plus souvent). */
  fonce: Fond, papier: Fond, email: Fond
  bord: string
  /** Le coeur d'un trait epais, borde de `bord`. */
  tube: string
  blanc: string, rouge: string
  /** Le toit de la maison, quand le coeur des traits est trop pale pour lui. */
  toit?: string
  /** L'epaisseur du contour, sur une grille de 24. */
  contour?: number
  /** Le bord blanc d'un autocollant. */
  autocollant?: true
  /** Les aplats glissent sous leur contour, comme deux encres mal calees. */
  decale?: true
}

const plat = (c: string): Fond => ({ arrets: [[0, c]], x: 1, y: 1 })
const degrade = (...arrets: [number, string][]): Fond => ({ arrets, x: .5, y: 1 })
/** Un volume : la lumiere en haut a gauche, l'ombre a l'oppose. */
const volume = (c: string, ombre = .28) => degrade([0, meler(c, '#FFFFFF', .45)], [.4, c], [1, meler(c, '#000000', ombre)])
/** Deux tons coupes net, en biais : un pli de papier, une affiche. */
const biais = (a: string, b: string): Fond => ({ arrets: [[.5, a], [.5, b]], x: 1, y: 1 })

/** Deux moities, de gauche a droite. */
const moitie = (a: string, b: string): Fond => ({ arrets: [[.5, a], [.5, b]], x: 1, y: 0 })

/** Une couleur par corps, son contour dans la meme teinte. */
const enCouleurs = (couleurs: string[], fond: (c: string) => Fond, sur: string, part: number): Corps[] =>
  couleurs.map((c) => ({ fond: fond(c), bord: meler(c, '#000000', part), sur, tube: c }))

const ENCRE_GRAVURE = '#33271D'

export const MATIERES: Readonly<Record<string, Matieres>> = {
  vives: {
    corps: enCouleurs(['#F0483E', '#2F94E8', '#F7B52C', '#8E5BD6', '#2FB885', '#F2609E'], volume, '#FFF6E2', .38),
    fonce: volume('#2F94E8'), papier: volume('#FBEBCF', .14), email: volume('#F0483E'),
    bord: '#6B4A2A', tube: '#FFF1D8', blanc: '#FFF6E2', rouge: '#E2382E', toit: '#2F94E8',
  },
  porcelaine: {
    corps: [{ fond: degrade([0, '#FFFFFF'], [.45, '#DDE7FF'], [1, '#9DB6F2']), bord: '#1F3FB0', sur: '#1F3FB0' }],
    fonce: volume('#2C55CC'), papier: degrade([0, '#FFFFFF'], [1, '#EDF2FF']), email: volume('#2C55CC'),
    bord: '#1F3FB0', tube: '#EAF0FF', blanc: '#FFFFFF', rouge: '#1F3FB0', toit: '#9DB6F2',
  },
  origami: {
    corps: [{ fond: biais('#F2995C', '#D7703A'), bord: '#A84E22', sur: '#FFF3DF' }],
    fonce: biais('#D7703A', '#B4562A'), papier: biais('#FFF6E8', '#EFDDC2'), email: biais('#D7703A', '#B4562A'),
    bord: '#A84E22', tube: '#F2A670', blanc: '#FFF3DF', rouge: '#C75F2B',
  },
  vitrail: {
    corps: ['#D01F24', '#1F5AD0', '#F2A71E', '#1E9447', '#7A35BC', '#1F5AD0'].map((c) => ({ fond: volume(c, .4), bord: '#7A5512', sur: '#FFF3C9' })),
    fonce: volume('#1F5AD0', .4), papier: degrade([0, '#FFFFFF'], [1, '#E4E6EE']), email: volume('#D01F24', .4),
    bord: '#7A5512', tube: '#F0C04A', blanc: '#FFFFFF', rouge: '#C4161C', toit: '#1F5AD0',
  },
  peinture: {
    corps: enCouleurs(['#A08CD6', '#F08C93', '#F5A266', '#8FB585', '#7EA2DC', '#D98BC0'], (c) => volume(c, .2), '#FFF6EE', .42),
    fonce: volume('#7E6FC4', .2), papier: degrade([0, '#FFF6F0'], [.5, '#F8DDD2'], [1, '#DCC4E2']), email: volume('#E0625A', .2),
    bord: '#5F5391', tube: '#F3C6A6', blanc: '#FFF6EE', rouge: '#CF4F4A', toit: '#A08CD6',
  },
  affiche: {
    corps: [
      { fond: biais('#FFB52E', '#F0902A'), bord: '#0C5A63', sur: '#0C5A63' },
      { fond: biais('#FF6B4A', '#DE4E31'), bord: '#0C5A63', sur: '#FFF3DC' },
      { fond: biais('#1B8791', '#0C5A63'), bord: '#0C5A63', sur: '#FFF3DC' },
    ],
    fonce: plat('#0F6E78'), papier: biais('#FFF6E4', '#F2DDB4'), email: biais('#FF6B4A', '#DE4E31'),
    bord: '#0C5A63', tube: '#FFB52E', blanc: '#FFF3DC', rouge: '#E8553A',
  },
  trait: {
    corps: [{ fond: plat('#8FABFF'), bord: '#2447C8', sur: '#2447C8' }],
    fonce: plat('#8FABFF'), papier: plat('#FFFFFF'), email: plat('#8FABFF'),
    bord: '#2447C8', tube: '#FFFFFF', blanc: '#FFFFFF', rouge: '#2447C8', toit: '#8FABFF',
  },
  givre: {
    corps: [{ fond: degrade([0, '#F0E2FF'], [.45, '#B98AFF'], [1, '#FF86C2']), bord: '#7A3FE0', sur: '#FFFFFF' }],
    fonce: degrade([0, '#A46BFF'], [1, '#6C2FE0']), papier: degrade([0, '#FFFFFF'], [1, '#E4CCFF']), email: degrade([0, '#FFB3DA'], [1, '#FF4F9C']),
    bord: '#8A52EA', tube: '#E9D3FF', blanc: '#FFFFFF', rouge: '#F0458F', toit: '#C69BFF',
  },
  laque: {
    corps: [{ fond: degrade([0, '#5A5862'], [.35, '#26242B'], [1, '#0C0B0F']), bord: '#0C0B0F', sur: '#E8F4F0' }],
    fonce: plat('#17161B'), papier: degrade([0, '#FFFFFF'], [.35, '#CDEFE6'], [.7, '#F6D3E8'], [1, '#D8E6F2']), email: volume('#E23A2C'),
    bord: '#121116', tube: '#DDEEEA', blanc: '#F4FBF9', rouge: '#D8301F',
  },
  feutrine: {
    corps: enCouleurs(['#C42850', '#E0A21E', '#7C9457', '#3F6E93', '#C85A32', '#7C9457'], (c) => volume(c, .16), '#F8ECD4', .34),
    fonce: volume('#3F6E93', .16), papier: degrade([0, '#FBF1DC'], [1, '#EBD9B6']), email: volume('#C42850', .16),
    bord: '#4A5A3C', tube: '#E8B64C', blanc: '#F8ECD4', rouge: '#C42850', toit: '#3F6E93',
  },
  bd: {
    corps: [
      { fond: plat('#FFD21F'), bord: '#111111', sur: '#111111' },
      { fond: plat('#35A7F2'), bord: '#111111', sur: '#FFFFFF', tube: '#35A7F2' },
      { fond: plat('#E8262A'), bord: '#111111', sur: '#FFFFFF' },
    ],
    fonce: plat('#35A7F2'), papier: plat('#FFFFFF'), email: plat('#E8262A'),
    bord: '#111111', tube: '#FFD21F', blanc: '#FFFFFF', rouge: '#E8262A', toit: '#35A7F2', contour: 2.1, autocollant: true,
  },
  encre: {
    corps: [{ fond: plat('#E6BC6C'), bord: '#332F2A', sur: '#332F2A' }],
    fonce: plat('#4B463F'), papier: plat('#FFF6E3'), email: plat('#F0564A'),
    bord: '#332F2A', tube: '#E6BC6C', blanc: '#FFF6E3', rouge: '#E0483C',
  },
  aplat: {
    corps: [{ fond: biais('#EFC471', '#DDA646'), bord: '#A97830', sur: '#4A4038' }],
    fonce: plat('#4A4038'), papier: biais('#FDEBCB', '#F1D3A0'), email: biais('#F0634F', '#D6442F'),
    bord: '#5A4B3E', tube: '#E5B45A', blanc: '#FFF1D6', rouge: '#E0483A', contour: 1.1,
  },
  pastel: {
    corps: ['#FFC799', '#A5D5F7', '#FFE08A', '#CDBBF7', '#A5E3C4', '#FBB9D3'].map((c) => ({ fond: plat(c), bord: '#3B3A4A', sur: '#3B3A4A', tube: c })),
    fonce: plat('#8FC3EE'), papier: plat('#FFFDF8'), email: plat('#FF8E92'),
    bord: '#3B3A4A', tube: '#FFE08A', blanc: '#FFFFFF', rouge: '#F0606A', toit: '#A5D5F7',
  },
  relief: {
    corps: [{ fond: degrade([0, '#FFEDBE'], [.4, '#EDBE64'], [1, '#B07D2E']), bord: '#6A4A1E', sur: '#5A4630' }],
    fonce: degrade([0, '#8A807A'], [1, '#3F3935']), papier: degrade([0, '#FFFFFF'], [1, '#EBD8B6']), email: volume('#EE5A4C', .24),
    bord: '#57493E', tube: '#F3CB7C', blanc: '#FFFFFF', rouge: '#DD4636',
  },
  gravure: {
    corps: [{ fond: { hachures: '#EFC77A', encre: ENCRE_GRAVURE }, bord: ENCRE_GRAVURE, sur: ENCRE_GRAVURE }],
    fonce: { hachures: '#E2B15F', encre: ENCRE_GRAVURE }, papier: plat('#FFF7E6'), email: plat('#F0705F'),
    bord: ENCRE_GRAVURE, tube: '#EFC77A', blanc: '#FFF7E6', rouge: '#D9503F',
  },
  riso: {
    corps: [{ fond: plat('#FF9C89'), bord: '#2B4BA0', sur: '#2B4BA0' }],
    fonce: plat('#6E7FC0'), papier: plat('#FFF3E0'), email: plat('#FF6552'),
    bord: '#2B4BA0', tube: '#FFB3A2', blanc: '#FFF3E0', rouge: '#F0503C', decale: true,
  },
  silhouette: {
    corps: [{ fond: plat('#28262E'), bord: '#28262E', sur: '#FFFFFF' }],
    fonce: plat('#28262E'), papier: plat('#FFFFFF'), email: plat('#28262E'),
    bord: '#28262E', tube: '#28262E', blanc: '#FFFFFF', rouge: '#28262E',
  },
  duo: {
    corps: [{ fond: plat('#C5CEDB'), bord: '#3E5C86', sur: '#3E5C86' }],
    fonce: plat('#3E5C86'), papier: plat('#E8EDF4'), email: plat('#3E5C86'),
    bord: '#3E5C86', tube: '#C5CEDB', blanc: '#FFFFFF', rouge: '#3E5C86',
  },
  demi: {
    corps: [{ fond: moitie('#FFFFFF', '#1F4D43'), bord: '#1F4D43', sur: '#1F4D43' }],
    fonce: plat('#1F4D43'), papier: plat('#FFFFFF'), email: plat('#1F4D43'),
    bord: '#1F4D43', tube: '#FFFFFF', blanc: '#FFFFFF', rouge: '#1F4D43', toit: '#1F4D43',
  },
  geometrie: {
    corps: [
      { fond: plat('#B9B2A7'), bord: '#222222', sur: '#222222' },
      { fond: plat('#C98B2B'), bord: '#222222', sur: '#222222' },
    ],
    fonce: plat('#222222'), papier: plat('#E4DFD6'), email: plat('#C98B2B'),
    bord: '#222222', tube: '#C98B2B', blanc: '#FFFFFF', rouge: '#C98B2B',
  },
  reserve: {
    corps: [{ fond: plat('#22304A'), bord: '#22304A', sur: '#FFFFFF' }],
    fonce: plat('#22304A'), papier: plat('#FFFFFF'), email: plat('#22304A'),
    bord: '#22304A', tube: '#FFFFFF', blanc: '#FFFFFF', rouge: '#22304A', toit: '#22304A',
  },
  pastille: {
    corps: [{ fond: plat('#E4DFF5'), bord: '#54458C', sur: '#54458C' }],
    fonce: plat('#C9C0EA'), papier: plat('#F6F4FC'), email: plat('#C9C0EA'),
    bord: '#54458C', tube: '#E4DFF5', blanc: '#FFFFFF', rouge: '#54458C',
  },
  papier: {
    corps: [{ fond: plat('#F8F3E8'), bord: '#7F9A84', sur: '#7F9A84' }],
    fonce: plat('#7F9A84'), papier: plat('#F8F3E8'), email: plat('#7F9A84'),
    bord: '#7F9A84', tube: '#F8F3E8', blanc: '#FFFFFF', rouge: '#7F9A84', toit: '#7F9A84', contour: 2.2,
  },
  gras: {
    corps: [{ fond: plat('#FFFFFF'), bord: '#B85C3E', sur: '#B85C3E' }],
    fonce: plat('#B85C3E'), papier: plat('#FFFFFF'), email: plat('#B85C3E'),
    bord: '#B85C3E', tube: '#B85C3E', blanc: '#FFFFFF', rouge: '#B85C3E', contour: 2.6,
  },
  pinceau: {
    corps: [{ fond: plat('#FFFFFF'), bord: '#201E26', sur: '#201E26' }],
    fonce: plat('#201E26'), papier: plat('#FFFFFF'), email: plat('#201E26'),
    bord: '#201E26', tube: '#201E26', blanc: '#FFFFFF', rouge: '#201E26', contour: 2.2,
  },
  isometrique: {
    corps: [{ fond: plat('#D5E3F3'), bord: '#263B5E', sur: '#263B5E' }],
    fonce: plat('#A9C2DF'), papier: plat('#FFFFFF'), email: plat('#A9C2DF'),
    bord: '#263B5E', tube: '#D5E3F3', blanc: '#FFFFFF', rouge: '#263B5E', contour: 1.1,
  },
}

/** Les tons des objets d'or : la teinte du metal et du rouge du theme, a une clarte fixe. Un metal pale (Barbie) reste ainsi
 *  lisible sur du blanc, et l'objet garde le relief des grands de l'accueil. */
function tonsOr(nuit: boolean): Record<string, string> {
  const ton = (clarte: number, part = 1, vif = .2) => `oklch(from var(--na-metal-1) ${clarte} calc(min(c, ${vif}) * ${part}) h)`
  const rouge = (clarte: number) => `oklch(from var(--na-relancer) ${clarte} c h)`
  return {
    bord: ton(nuit ? .36 : .4, 1, .15), lien: ton(nuit ? .74 : .4, 1, .15), ombre: ton(nuit ? .62 : .54), metal: ton(nuit ? .74 : .66),
    clair: ton(.82, .85), reflet: ton(.94, .4), ivoire: ton(.9, .25), blanc: ton(.98, .1), rouge: rouge(.55), 'rouge-clair': rouge(.68),
    sur: 'var(--objet-bord)', tube: 'var(--objet-clair)',
  }
}

const v = (ton: string) => `var(--objet-${ton})`
const FONDS_OR: Record<string, Fond> = {
  metal: { arrets: [[0, v('reflet')], [.35, v('clair')], [1, v('metal')]], x: .5, y: 1 },
  fonce: { arrets: [[0, v('clair')], [.45, v('metal')], [1, v('ombre')]], x: .5, y: 1 },
  ivoire: { arrets: [[0, v('blanc')], [1, v('ivoire')]], x: .4, y: 1 },
  email: { arrets: [[0, v('rouge-clair')], [1, v('rouge')]], x: .4, y: 1 },
}

/** Combien de couleurs une vue peut prendre (.rig-vue--0 a 5) ; un jeu qui en a moins les repete. */
export const COULEURS = 6

/** Ce que la page pose pour un jeu : les tons (--objet-*), les fonds nommes (#rig-objet-*), et la feuille des traces. */
export function matieresDe(jeu: Jeu, theme: string, nuit: boolean): { tons: Record<string, string>, fonds: Record<string, Fond>, feuille: string } {
  const m = MATIERES[jeu.code], lueur = m?.autocollant ? ['1px 0', '-1px 0', '0 1px', '0 -1px'].map((d) => `drop-shadow(${d} 0 #FFFFFF)`)
    : nuit && jeu.sombre ? [`drop-shadow(0 0 .7px ${LISERE_NUIT})`, `drop-shadow(0 0 .7px ${LISERE_NUIT})`] : []
  const filtres = jeu.sansOmbre ? lueur : [...lueur, 'drop-shadow(0 .6px .7px rgba(0,0,0,.3))']
  const portee = `.rig-vue,svg.rig-dessin-haut{filter:${filtres.join(' ') || 'none'}}`
  if (!m) return { tons: tonsOr(nuit), fonds: FONDS_OR, feuille: portee }

  const palette = PALETTES[theme] ?? PALETTES.clair!
  const peinte = (couleur: string) => {
    const pixel = new Uint8ClampedArray([...rvb(couleur), 255])
    peindrePixels(pixel, jeu, palette, nuit)
    return `rgb(${pixel[0]} ${pixel[1]} ${pixel[2]})`
  }
  const peint = (f: Fond): Fond => 'hachures' in f ? { hachures: peinte(f.hachures), encre: peinte(f.encre) } : { ...f, arrets: f.arrets.map(([place, c]) => [place, peinte(c)]) }

  const corps = m.corps, bord = peinte(m.bord), tube = peinte(m.tube)
  return {
    tons: {
      bord, lien: nuit ? tube : bord, metal: tube, clair: m.toit ? peinte(m.toit) : tube, blanc: peinte(m.blanc), rouge: peinte(m.rouge),
      'bord-corps': peinte(corps[0]!.bord), sur: peinte(corps[0]!.sur), tube,
    },
    fonds: {
      metal: peint(corps[0]!.fond), fonce: peint(m.fonce), ivoire: peint(m.papier), email: peint(m.email),
      ...Object.fromEntries(corps.slice(1).map((c, i) => [`metal-${i + 1}`, peint(c.fond)])),
    },
    feuille: [
      portee,
      m.contour ? `.rig-vue{--vue-contour:${m.contour}}` : '',
      m.decale ? '.rig-vue .v-m,.rig-vue .v-p,.rig-vue .v-e,.rig-vue .v-f{transform:translate(1.1px,.9px)}' : '',
      ...(corps.length > 1 ? Array.from({ length: COULEURS }, (_, i) => {
        const n = i % corps.length, c = corps[n]!
        return `.rig-vue--${i}{--objet-bord-corps:${peinte(c.bord)};--objet-sur:${peinte(c.sur)}${c.tube ? `;--objet-tube:${peinte(c.tube)}` : ''}}${n ? `.rig-vue--${i} .v-m{fill:url(#rig-objet-metal-${n})}` : ''}`
      }) : []),
    ].join(''),
  }
}
