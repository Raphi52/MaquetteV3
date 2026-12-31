// LES ICONES DES VUES dans la matiere du jeu choisi (conv-3066, 22/12/2026) : chaque operation et chaque ecran garde SON dessin
// d'IconeMenu.tsx, un trait de 24 x 24, et l'habille : un corps, un papier, une piece rouge, des traits epais. Les couleurs
// viennent du jeu d'icones (nouveau/matieres.ts, pose par StyleDessinsBarre) : rien ici ne depend du jeu ni du theme.
//
// UNE RECETTE dit quoi peindre, dans l'ordre, dessous d'abord : un role, puis le rang de l'element dans son dessin, ou un trace
// a elle entre crochets quand le trait ouvert de l'icone ne se remplit pas.
//   m corps   f corps sombre   p papier   e piece rouge            remplis, avec leur contour
//   T E P     un trait epais borde : du corps, rouge, blanc
//   t s b r l un trait fin : sur le papier, sur un corps, blanc, rouge, ou hors de tout corps
// vues.test.ts refuse une icone de vue sans recette et une recette qui vise un element absent.

import { COULEURS } from './nouveau/matieres'

export const RECETTES: Readonly<Record<string, string>> = {
  'presse-papier-coche': 'p1 m0 E2',
  chemise: 'm0',
  histogramme: 'l0 T3 E2 T1',
  organigramme: 'l3 l4 m2 p0 p1',
  feuilles: 'm2 p1 m0',
  oeil: 'p0 f1',
  balance: 'T3 T2 T4 m0 m1',
  calendrier: 'p0 t3 T1 T2',
  marteau: 'm0 m[M9 7l8 8 4-4-8-8z] T1 T2',
  bouee: 'e0 P2 P3 P4 P5 p1',
  billet: 'm0 p1 s2',
  pouls: 'E0',
  etiquette: 'm0 p1',
  tasse: 'm3 l0 l1 l2',
  'fiche-contact': 'p4 m2 m3 T0 T1',
  rouleau: 'p[M4 3h13a2 2 0 0 1 2 2v12H10v2a2 2 0 0 1-4 0V5a2 2 0 0 0-2-2z] m3 t0 t1',
  monnaie: 'P0 P1 T2 m3 e4',
  'poignee-de-main': 'P1 P0 T2 T3 T4',
  banque: 'T0 T2 T3 T5 T4 m1',
  microscope: 'T2 T1 T0 l3 m4 p5',
  megaphone: 'e1 m0 s2',
  'livre-comptes': 'm0 s1 s2',
  recu: 'p3 t0 t1 t2',
  coffre: 'T6 T7 m0 p1 t2 t3 t4 t5',
  calculatrice: 'm0 s1 r2 s3 s4 s5 s6 s7 s8 s9',
  arborescence: 'l3 l4 E0 T1 T2',
  pourcent: 'T0 e1 m2',
  'corbeille-arrivee': 'm1 s0',
  immeuble: 'm0 e1 s2 s3 s4 s5 s6 s7 s8 s9 s10',
  chariot: 'm2 e0 e1',
  ancre: 'T0 T1 e2',
  'chemise-plus': 'm0 s1 s2',
  'crayon-ligne': 'l0 m1',
  imprimante: 'p1 m0 p2',
  boutique: 'p2 m0 e1',
  'chemise-ouverte': 'm0',
  'carre-stylo': 'p0 m1',
  'liste-cochee': 'E0 E1 T2 T3 T4',
  reprise: 'T0 T1 E2',
  tour: 'm10 e9 s0 s1 s2 s3 s4 s5 s6 s7 s8',
  echange: 'T1 T0 E3 E2',
  etiquettes: 'T1 m0 p2',
  cloche: 'E0 m1',
  'triangle-alerte': 'e0 b1 b2',
  'feuille-barree': 'p0 m1 r2 r3',
  courbe: 'T0 E1',
  'feuille-depot': 'p0 m1 r2 r3',
  reveil: 'T2 T3 T4 T5 p0 r1',
  different: 'm0 s1 s2 s3',
  'personne-cochee': 'm0 p1 E2',
  'personne-loupe': 'm1 p0 T3 p2',
  cadenas: 'T1 m0 s[M12 15.5v2]',
  'nuage-barre': 'p[M17.5 19H9a7 7 0 1 1 6.71-9h1.79a4.5 4.5 0 1 1 0 9Z] E0',
  numerisation: 'T0 T1 T2 T3 E4',
  jauge: 'p1 E0',
  'enveloppe-cochee': 'p0 t1 E2',
  'bouclier-barre': 'm0 s1 s2',
  mallette: 'T0 m1 s[M8 6.5v13M16 6.5v13]',
  'feuille-plus': 'p0 m1 r2 r3',
  'liste-plus': 'T0 T1 T2 E3 E4',
  chronometre: 'T0 p2 r1',
  archive: 'p1 m0 t2',
  portable: 'm0 p[M6.5 7.5h11v6.5h-11z]',
  'liste-numerotee': 'T0 T1 T2 r3 r4 r5',
  fauteuil: 'T2 T3 m0 e1',
  'carnet-stylo': 'p0 t1 t2 t3 t4 m5',
  enveloppe: 'p0 t1',
  porte: 'T0 T4 T2 m1 s3',
  'bulle-texte': 'p0 t1 t2',
  sablier: 'p2 p3 T0 T1',
  'calendrier-jours': 'p0 t3 T1 T2 t4 t5 t6 t7 t8 r9',
  plume: 'm0 s1 s2',
  calques: 'f1 m2 p0',
  'avion-papier': 'm0 s1',
  signature: 'T0 E1',
  'feuille-signee': 'p0 m1 r2',
  horloge: 'p0 r1',
  'rond-plus': 'm0 s1 s2',
  telechargement: 'T0 E2 E1',
  drapeau: 'T1 e0',
  'bouclier-coche': 'm0 s1',
  'livre-ouvert': 'p1 t0',
  journal: 'p2 m3 t0 t1',
  interdit: 'e0 b1',
  base: 'm1 p0 s2',
  colis: 'm0 p[M3.3 7 12 12l8.7-5L13 2.27a2 2 0 0 0-2 0z] s1 t2',
  formes: 'm0 p1 e2',
  grille: 'm0 p1 m2 p3',
  pieces: 'm1 p0 t2 t3',
  'carte-bancaire': 'm0 s1',
  palais: 'T1 T2 T3 T4 T0 m5',
  curseurs: 'T0 T1 T2 T3 T4 T5 E6 E7 E8',
  cle: 'T1 T0 m2 p[M7.5 13.8a1.7 1.7 0 1 0 .01 0z]',
  personne: 'm1 p0',
  portefeuille: 'p[M19 7V4a1 1 0 0 0-1-1H5a2 2 0 0 0 0 4z] m[M3 5v14a2 2 0 0 0 2 2h15a1 1 0 0 0 1-1V8a1 1 0 0 0-1-1H5a2 2 0 0 1-2-2z] e[M21 12h-3a2 2 0 0 0 0 4h3z]',
  'feuille-texte': 'p0 m1 t2 t3 t4',
  ticket: 'p0 t1 t2 t3',
  personnes: 'T2 T3 m0 p1',
  'personne-ronde': 'm2 p0 p1',
  tirelire: 'T2 m0 s1',
  liste: 'E0 E1 E2 T3 T4 T5',
  tendance: 'E1 E0',
  loupe: 'T0 p1',
  sac: 'm2 s1 s0',
  retour: 'T1 T0',
  'cadenas-ouvert': 'T1 m0 s[M12 15.5v2]',
  'double-coche': 'E0 T1',
  rafraichir: 'T0 T1 E2 E3',
  camembert: 'm[M21.21 15.89A10 10 0 1 1 8 2.83L12 12z] e0',
  camion: 'm0 p2 e3 e4',
  gomme: 'e0 b1',
  // Les gestes, les pieces et les reperes (conv-3361).
  palette: 'm0 e1 p2 e3 p4',
  filtre: 'm0',
  panneau: 'p0 m[M9 3H5a2 2 0 0 0-2 2v14a2 2 0 0 0 2 2h4z]',
  copier: 'p[M4 2h10a2 2 0 0 1 2 2v10a2 2 0 0 1-2 2H4a2 2 0 0 1-2-2V4a2 2 0 0 1 2-2z] m0',
  crayon: 'm0 s1',
  'ouvrir-a-part': 'p[M5 6h12a1 1 0 0 1 1 1v12a2 2 0 0 1-2 2H5a2 2 0 0 1-2-2V8a2 2 0 0 1 2-2z] E2 E1',
  enregistrer: 'm0 p1 p2',
  corbeille: 'm0 T2 T1 s3 s4',
  eclair: 'm0',
  trombone: 'T0',
  globe: 'm0 s1 s2',
  ecran: 'T2 T1 m0 p[M5 6h14v8H5z]',
  scanner: 'p0 m1 s2 r3',
  photo: 'p0 m1 e2',
  'feuille-loupe': 'p0 m1 e2 t3',
  maillon: 'T0 T1',
  'pivoter-droite': 'T0 E1',
  'pivoter-gauche': 'T0 E1',
  retourner: 'T0 E1 E2',
  boussole: 'm0 p1',
  'clair-sombre': 'p0 f1',
  feuille: 'p0 m1',
}

const PIECE = /([a-zA-Z])(?:(\d+)|\[([^\]]+)\])/g
const REMPLIS = 'mpef', EPAIS = 'TEP'

/** Le dessin d'une vue, pret a poser dans un <svg class="rig-vue"> : `traits` est celui d'IconeMenu.tsx. */
export function habiller(nom: string, traits: string): string {
  const elements = traits.match(/<(?:path|rect|circle|ellipse)[^>]*\/>/g) ?? []
  const poser = (element: string, classe: string) => element.replace('/>', ` class='v-${classe}'/>`)
  return [...(RECETTES[nom] ?? RECETTES.feuille!).matchAll(PIECE)].map(([, role, rang, trace]) => {
    const element = trace ? `<path d='${trace}'/>` : elements[Number(rang)]
    if (!element) return ''
    if (REMPLIS.includes(role!)) return poser(element, role!) + poser(element, role === 'm' ? 'cm' : 'c')
    return EPAIS.includes(role!) ? poser(element, 'g') + poser(element, 'g' + role) : poser(element, role!)
  }).join('')
}

const noms = Object.keys(RECETTES)
/** La couleur d'une vue, dans un jeu qui en a plusieurs : la meme partout ou la vue apparait. */
export const couleurDe = (nom: string) => Math.max(0, noms.indexOf(nom)) % COULEURS

/** Comment chaque piece se peint. Rien n'est herite : la feuille d'un ecran pose un trait ou un fond a ses <svg>. Sous 16 px, une
 *  matiere ne se lit plus. Le contour d'un corps est le sien, celui du reste est celui du jeu. */
export const FEUILLE_VUES = `
.rig-vue{overflow:visible;min-width:16px;min-height:16px;fill:none;stroke:none;stroke-linecap:round;stroke-linejoin:round}
.rig-vue [class^=v-]{fill:none;stroke:none}
.rig-vue .v-m{fill:url(#rig-objet-metal)}.rig-vue .v-f{fill:url(#rig-objet-fonce)}.rig-vue .v-p{fill:url(#rig-objet-ivoire)}.rig-vue .v-e{fill:url(#rig-objet-email)}
.rig-vue .v-c{stroke:var(--objet-bord);stroke-width:var(--vue-contour,1.7)}.rig-vue .v-cm{stroke:var(--objet-bord-corps,var(--objet-bord));stroke-width:var(--vue-contour,1.7)}
.rig-vue .v-g{stroke:var(--objet-bord);stroke-width:4.1}
.rig-vue .v-gT{stroke:var(--objet-tube);stroke-width:1.9}.rig-vue .v-gE{stroke:var(--objet-rouge);stroke-width:1.9}.rig-vue .v-gP{stroke:var(--objet-blanc);stroke-width:1.9}
.rig-vue .v-t{stroke:var(--objet-bord);stroke-width:1.8}.rig-vue .v-s{stroke:var(--objet-sur);stroke-width:1.8}.rig-vue .v-b{stroke:var(--objet-blanc);stroke-width:1.8}
.rig-vue .v-r{stroke:var(--objet-rouge);stroke-width:1.8}.rig-vue .v-l{stroke:var(--objet-lien);stroke-width:1.8}`
