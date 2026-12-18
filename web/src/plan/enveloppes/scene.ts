// LA SCENE DES ENVELOPPES, « 4 · Glisser pour cacheter » (/draft conv-2693, maquette t8/moteur.js) : sur la Terre de la ligne du jour,
// l'enveloppe ouverte au centre et ses documents en arc au-dessus ; a gauche celles a traiter, en escalier par envoi ; a droite la pile
// des cachetees, vues de dos, cire rouge. Un clic sur un document l'ouvre en page entiere. Une enveloppe se glisse de gauche sur la pile,
// ou de la pile vers la gauche. Chaque marche de l'escalier garde deux lignes de nom ; quand elles ne tiennent plus, la colonne defile a
// la molette, s'efface au haut et au bas de sa fenetre, et dit au panneau combien elle en cache (suites.cache).
//
// React (Enveloppes.tsx) pose les textes, les boutons, les bandeaux et l'etat ; ce module dessine derriere, et pose chaque bouton et
// chaque texte sur son objet : le cadre d'un bouton decoupe a sa forme (cadrer), un texte en perspective sur ses quatre coins (poser,
// surCoins.ts) -- il reste du vrai texte, net. Ce fichier, three.js et la
// Terre ne se chargent qu'a l'ouverture du mode.

import {
  CanvasTexture, DirectionalLight, Euler, HemisphereLight, Material, Mesh, MeshStandardMaterial, PCFShadowMap, PerspectiveCamera, Quaternion,
  Scene, SphereGeometry, SRGBColorSpace, Vector2, Vector3, Vector4, WebGLRenderer, type Matrix4,
} from 'three'
import { borner, CADRE, creerEnveloppe, creerFeuille, creerMoules, creerPoussiere, dessinerPage, dessinerRecto, DISTANCE, FEUILLE, HAUT, LARGE, lin, lisse, meler, type Page, type Recto } from './objets'
import { surCoins, type Coin } from './surCoins'
import { creerTerre, IMAGES_TERRE } from './terre'

export interface VueScene {
  /** Les enveloppes qui ont un document. */
  enveloppes: { cle: string, recto: Recto }[]
  /** Les documents de l'enveloppe ouverte, dans l'ordre. */
  feuilles: { cle: string, page: Page }[]
  choisie: string | null
  /** La colonne de gauche (modele.rangees) : chaque envoi et ses enveloppes, la prochaine d'abord. */
  gauche: { categorie: string, cles: string[] }[]
  /** Les cachetees, la derniere posee a la fin. */
  pile: string[]
  /** Le document lu en page entiere. */
  lue: string | null
  /** L'envoi a reussi : elles s'envolent. */
  partie: boolean
  /** Les cachetees sur le total, de 0 a 1 : la ligne du jour. */
  part: number
}
export interface SceneEnveloppes {
  montrer(vue: VueScene): void
  /** Le glisser : l'enveloppe suit le pointeur (en pixels du panneau) ; `null`, elle retourne a sa place. */
  tirer(cle: string | null, x?: number, y?: number): void
  detruire(): void
}
/** Ce que la scene dit au panneau : combien d'enveloppes de l'escalier la fenetre de la colonne cache, plus haut et plus bas. */
export interface Suites { cache(c: { haut: number, bas: number }): void }

/** Le cadre de la maquette (listes.js) : une enveloppe C5 (hauteur sur largeur), une page A4 de 21 x 29,7 unites. */
const C5 = HAUT / LARGE, PAGE = { large: 21, haut: 29.7 }, A4 = PAGE.haut / PAGE.large
/** L'enveloppe ouverte (centre x, y, largeur) ; descendue hors du cadre pendant une lecture (68 : son rabat ouvert n'en depasse plus,
 *  la maquette disait 66) ; la page lue ; ou une cachetee prend sa cire. */
const PLACE = { env: [38.7, 30.9, 26], lu: [38.7, 68, 26], page: [38.7, 21.9, 27.4], depart: [52, 24, 20] } as const
/** L'ouverture (par seconde) ; la fermeture, pendant que la suivante arrive deja ; la cire qui coule, puis le temps de la voir ; le
 *  moment de l'ouverture ou l'etiquette parait (avancerEtiquette). */
const OUVRE = 2.1, FERME = 4.6, COULEE = .16, VUE = .34, PARAIT = .72
/** La distance des deux listes ; la colonne de gauche, son haut, son bas et son bord. */
const LISTE = 74, COLONNE = { haut: 3.1, bas: 44.2, bord: 1.4 }
/** Ce que la colonne de gauche montre de son escalier : de sous « À traiter » (Enveloppes.css, .rig-env__tete : son bas a 2,64 unites)
 *  au bas du cadre. Ce qui en sort s'efface sur `fondu` unites, du cote ou il en reste. */
export const FENETRE = { haut: 2.9, bas: COLONNE.bas, fondu: 1.8 }
/** La bande qu'une enveloppe de l'escalier montre sous la precedente : deux lignes de nom, le nombre de documents a cote (Enveloppes.css,
 *  .rig-env__nom[data-ecrit=bas] : 2 x 1,26 x 1,13 unites, 0,5 dessous) et un peu d'air dessus. Choix de Raphael Vilain (18/12) : jamais
 *  moins ; ce qui ne tient plus dans la fenetre defile (la maquette serrait les bandes jusqu'a 0,6 et coupait le nom sur une ligne). */
export const BANDE = 3.75
/** L'etiquette collee sur l'enveloppe ouverte : 31,4 x 10,2 unites quand l'enveloppe en vaut 33,6 ; sa place sur la poche. */
const ETIQUETTE = { large: 31.4, haut: 10.2, unite: LARGE / 33.6, y: -.452, z: .0362 }
/** Ou une cachetee frappee de cire rebondit, et la teinte de ses eclats. */
const ACCENT = '#ffcf87', BRAISE = '#ff5a12', GOUTTE = '#c01a12'

/** Une enveloppe dans sa liste : a droite (`d`) ou a gauche, son centre et sa largeur en unites, la hauteur qu'on en voit (`vu`, 0 :
 *  toute), son rang de profondeur, et comment son adresse s'ecrit ; `moyen`, recouverte sur la pile. Dans l'escalier, `pan` : la hauteur
 *  de papier qu'elle peut montrer au-dessus de son bas (sa bande, et la place de son bandeau pour la premiere d'un envoi ; toute
 *  l'enveloppe pour la premiere de la colonne) ; `cachee` : son nom ne se lirait pas en entier dans la fenetre, elle ne s'y montre pas. */
export interface Place { d: 0 | 1, x: number, y: number, w: number, vu: number, ordre: number, ecrit: 'plein' | 'bas', dos: boolean, moyen: boolean, pan: number, cachee: boolean }
/** L'escalier dans sa fenetre : de combien il a defile, de combien il peut defiler, et combien d'enveloppes sont cachees plus haut et
 *  plus bas (ni leur papier ni leur nom ne se voient). */
export interface Colonne { defile: number, max: number, haut: number, bas: number }
/** Un bandeau de la colonne ; `cachee`, il ne tient pas en entier dans la fenetre : il ne s'y montre pas. */
interface Bande { x: number, y: number, w: number, h: number, cachee: boolean }
interface Pose { p: Vector3, q: Quaternion, s: number }
interface Env extends ReturnType<typeof creerEnveloppe>, Pose {
  cle: string, dessin: string
  /** L'ouverture, en secondes : retournee, rabat leve, documents sortis. */
  t: number
  /** 0 : le recto (adresse), 1 : le dos (rabat et cire). */
  tourne: number
  survol: number, chaleur: number
  /** Cachetee a l'instant : elle se ferme, la cire tombe et prend, puis elle rejoint la pile. */
  sceau: { t: number, pose: boolean } | null
  goutte: Mesh<SphereGeometry, MeshStandardMaterial> | null
  depart: Pose | null, trace: Vector3 | null
  /** Son recto en image (`url(...)`), fait au premier glisser et refait quand le recto change : le papier de son adresse tiree. */
  fond: string | null
  /** De 0 a 1 : elle se montre (cachee dans l'escalier, elle s'efface). Ses matieres (`matieres`, copies de celles des moules) portent
   *  ce qu'elle seule montre (`propres`) : son voile, papier et nom ensemble, et son toit, la ou son papier s'arrete (avancerEnveloppe). */
  voile: number
  propres: Propres
  matieres: Material[]
}
interface Propres { voile: { value: number }, toit: { value: number } }
interface Feuille extends ReturnType<typeof creerFeuille> {
  cle: string, env: string, dessin: string
  /** La page entiere ; la meme au haut efface, ou le titre s'ecrit en texte. */
  pleine: CanvasTexture, titree: CanvasTexture
  /** `o` : de l'arc (0) a la page entiere (1) ; `e` : sortie de l'enveloppe. */
  o: number, e: number, survol: number, neuve: boolean
  fan: { x: number, y: number, a: number, w: number, pu: number } | null
}

const V = (x = 0, y = 0, z = 0) => new Vector3(x, y, z), Q = (x = 0, y = 0, z = 0) => new Quaternion().setFromEuler(new Euler(x, y, z, 'YXZ'))
const DEMI_TOUR = V(0, 1, 0), AXE = V(0, 0, 1)
/** Au-dela, les documents de l'arc passent sur deux rangs. */
const ARC = 9
/** La largeur des enveloppes de la colonne de gauche : 17,8 unites, plus large quand le panneau l'est (`marge`). */
const colonne = (marge: number) => 17.8 + Math.min(4.4, marge * .5)
/** L'enveloppe qu'on glisse, ecrite en entier (t8/moteur.js, branche `tire` de cible) : 15 unites de large quand la colonne en a 17,8. */
export const TIREE: Place = { d: 0, x: 0, y: 0, w: 15, vu: 0, ordre: 300, ecrit: 'plein', dos: false, moyen: false, pan: 0, cachee: false }
/** Sa largeur : la proportion de la maquette, celle de la colonne quand le panneau l'elargit. Son adresse se compose a la largeur de la
 *  colonne puis se pose sur elle, plus petite : elle tient, comme dans la colonne (composee a 15 unites, sa derniere ligne etait coupee). */
const tiree = (marge: number) => TIREE.w / 17.8 * colonne(marge)
/** Le rang (z-index) de la tiree : devant tout le panneau (bandeaux, etiquettes, zone ou la lacher : Enveloppes.css), sous le seul mot
 *  de la scene (2000), qui dit ce que le geste a fait. */
const DEVANT = 1900
/** Une marche de l'escalier de gauche (ni la pile, ni la tiree). */
const marche = (L: Place | null): L is Place => L !== null && L.d === 0 && L !== TIREE
/** Le toit d'une enveloppe hors de l'escalier : son papier se dessine en entier. */
const SANS_TOIT = 1e6

/** Le rang (z-index) de la zone d'une enveloppe des listes ; son adresse est deux crans au-dessus. La plus proche devant, la pile devant
 *  la gauche, celle qu'on survole un peu plus ; la tiree devant tout (t8/moteur.js : ordre 300, devant tout ce que la maquette pose).
 *  Jamais sous la toile (rang 0) : au-dela de la 25e marche, l'escalier garde le meme rang ; ses bandes ne se recouvrent pas. */
export const rang = (L: Place, survol: number) => L === TIREE ? DEVANT : Math.round(100 + Math.max(-24, L.ordre) * 4 + (L.d ? 60 : 0) + 3 * survol)

const fonds = new WeakMap<HTMLElement, string>()
/** L'adresse d'une enveloppe des listes, sur son objet : en entier, par son bas, ou au dos ; et son rang. La toile (la Terre et les
 *  enveloppes) est SOUS tous les textes du panneau : tiree, une enveloppe y passerait sous l'adresse des autres et sous la zone ou la
 *  lacher, qui se liraient a travers elle (vu au lot 4 : « Non Affecte » sur « Document interne »). Son adresse porte alors son recto
 *  (`fond`, une image du meme papier), opaque, au rang de la tiree : elle couvre tout, comme sur la maquette. */
export function ecrireNom(nom: HTMLElement, L: Place, survol: number, dos: boolean, fond: () => string) {
  // fix-ok: la toile est sous tous les textes du panneau ; la tiree passait sous l'adresse des autres et la zone de depot (rang 1302 < 1350, sans fond).
  const tenue = L === TIREE
  nom.dataset.ecrit = L.ecrit
  marquer(nom, 'data-dos', dos)
  marquer(nom, 'data-moyen', L.moyen)
  marquer(nom, 'data-tire', tenue)
  if (tenue) {
    const f = fond()
    if (fonds.get(nom) !== f) { fonds.set(nom, f); nom.style.setProperty('--recto', f) }
  }
  nom.style.zIndex = String(rang(L, survol) + 2)
}
const marquer = (el: HTMLElement, nom: string, oui: boolean) => { if (el.hasAttribute(nom) !== oui) el.toggleAttribute(nom, oui) }
const mesures = new WeakMap<HTMLElement, string>()
/** Un nom coupe a deux lignes (-webkit-line-clamp) y tient-il en entier ? `haut` : la hauteur de tout son texte (scrollHeight), `vu` :
 *  celle de ses deux lignes (clientHeight), `ligne` : la hauteur d'une ligne. Une ligne cachee ajoute une ligne entiere ; les lettres de
 *  Segoe UI, plus hautes que l'interligne de 1,13, n'ajoutent que 1 px par ligne : la marge est donc d'une demi-ligne.
 *  fix-ok: mesure dans Chromium, un nom de deux lignes rendait scrollHeight 53 pour clientHeight 51 ; la marge de 1 px le rapetissait. */
export const tient = (haut: number, vu: number, ligne: number) => haut <= vu + ligne / 2
/** Dans l'escalier, le nom tient en deux lignes entieres (choix de Raphael Vilain, 18/12) : son ecriture baisse (Enveloppes.css, --k)
 *  jusqu'a ce qu'il y tienne, de 40 % au plus. Mesure une fois par nom, largeur et taille d'ecran. */
function tenir(nom: HTMLElement) {
  const n = nom.querySelector<HTMLElement>('.rig-env__nom-n'), cle = `${n?.textContent}|${nom.style.width}|${nom.style.getPropertyValue('--u')}`
  if (!n || mesures.get(nom) === cle) return
  mesures.set(nom, cle)
  for (let k = 100; ; k -= 4) {
    nom.style.setProperty('--k', String(k / 100))
    if (k <= 60 || tient(n.scrollHeight, n.clientHeight, parseFloat(getComputedStyle(n).lineHeight) || 0)) break
  }
}

/** Ce qu'on voit d'une ligne `y` de la colonne de gauche, de 0 (effacee) a 1 : la fenetre s'efface en haut quand l'escalier a defile, en
 *  bas quand il en reste dessous (le shader des enveloppes fait de meme : creerScene, effacer). */
export function voir(y: number, { defile, max }: Pick<Colonne, 'defile' | 'max'>): number {
  const haut = Math.max(.01, Math.min(FENETRE.fondu, defile)), bas = Math.max(.01, Math.min(FENETRE.fondu, max - defile))
  return lisse(FENETRE.haut, FENETRE.haut + haut, y) * lisse(FENETRE.bas, FENETRE.bas - bas, y)
}
/** Ou s'ecrit le nom d'une enveloppe de l'escalier, du haut de `haut` au bas de `bas` (en unites du cadre) : par son bas, dans sa bande
 *  (BANDE pour la premiere, en partie sortie de la fenetre), ou en entier sous l'en-tete (Enveloppes.css : a 41 % de sa hauteur). */
const nomDans = (L: Place, haut: number, bas: number): [number, number] =>
  L.ecrit === 'bas' ? [bas - (L.vu || BANDE) + .35, bas - .5] : [haut + (bas - haut) * .41, bas - .6]

/** Les deux listes, en unites du cadre : l'escalier de gauche par envoi (listes.js, escalier), ses bandeaux, l'astuce et les reperes de ce
 *  qui est cache ; la pile de droite (place) ; `marge`, ce qu'un panneau large laisse de chaque cote ; `defile`, de combien l'escalier est
 *  monte dans sa fenetre (borne a ce qu'il peut : `colonne`). */
export function placer(gauche: VueScene['gauche'], pile: readonly string[], marge: number, defile = 0) {
  const places = new Map<string, Place>(), bandes = new Map<string, Bande>()
  const w = colonne(marge), x = COLONNE.bord + w / 2, h = w * C5, tete = 2.15, y0 = COLONNE.haut + 2.2
  const n = gauche.reduce((s, g) => s + g.cles.length, 0)
  const pas = borner((COLONNE.bas - y0 - tete * gauche.length - h) / Math.max(1, n - 1), BANDE, 4.5)
  // Elle ne defile que si ses bandes, a leur plus petit, ne tiennent plus : la derniere s'arrete alors un peu au-dessus du bas du cadre.
  const fin = y0 + tete * gauche.length + (n > 0 ? h + (n - 1) * pas : 0), trop = fin - FENETRE.bas, max = trop > .001 ? trop + .3 : 0
  const c: Colonne = { defile: borner(defile, 0, max), max, haut: 0, bas: 0 }
  // Aucun papier sans son nom (juge final du plan, lot 9) : une enveloppe ou un bandeau se montre si son texte se lit en entier dans la
  // fenetre, hors de ses fondus ; sinon il s'efface en entier, texte compris, et le repere de son cote le compte.
  // fix-ok: cause mesuree (placer, demo 004151, marge 13) — le lot 8 comptait une enveloppe cachee des que son nom, ecrit a 41 % de sa
  // hauteur, entrait dans le fondu, mais ne cachait que son texte : son papier, efface sur 1,8 unite seulement, restait vide. A 3 crans
  // l'URSSAF etait comptee « 1 de plus plus haut » avec 9 unites de papier encore dans la fenetre (2,9..11,9) ; au repos, s2 montrait
  // son papier dans le fondu du bas sans nom lisible. Test « en défilant » de Enveloppes.test.tsx : rouge avant, vert apres.
  const net = [FENETRE.haut + Math.min(FENETRE.fondu, c.defile), FENETRE.bas - Math.min(FENETRE.fondu, c.max - c.defile)]
  const lu = ([a, b]: readonly [number, number]) => a >= net[0]! - .01 && b <= net[1]! + .01
  const bande = (y: number, h: number): Bande => ({ x, y, w, h, cachee: !lu([y, y + h]) })
  bandes.set('astuce', bande(COLONNE.haut - c.defile, 1.7))
  let y = y0 - c.defile, f = 0
  for (const g of gauche) {
    bandes.set(g.categorie, bande(y, 1.95))
    y += tete
    g.cles.forEach((cle, i) => {
      y += f ? pas : h
      const L: Place = {
        d: 0, x, y: y - h / 2, w, vu: f ? pas : 0, ordre: -f, ecrit: f ? 'bas' : 'plein', dos: false, moyen: false, pan: f ? pas + (i ? 0 : tete) : h, cachee: false,
      }
      // La premiere, en partie sortie, ecrit son nom par son bas, dans ce qu'on en voit encore, comme les autres bandes.
      if (!lu(nomDans(L, y - h, y))) L.ecrit = 'bas'
      const nom = nomDans(L, y - h, y)
      if (!lu(nom)) { L.cachee = true; c[nom[0] + nom[1] < FENETRE.haut + FENETRE.bas ? 'haut' : 'bas']++ }
      places.set(cle, L)
      f++
    })
  }
  // Les reperes, sur papier, dans les fondus du haut et du bas de la fenetre (1,8 unite) : ils ne defilent pas.
  const r = Math.min(w, 12.5)
  bandes.set('plus-haut', { x, y: FENETRE.haut + .1, w: r, h: 1.7, cachee: false })
  bandes.set('plus-bas', { x, y: FENETRE.bas - 1.8, w: r, h: 1.7, cachee: false })
  const nombre = pile.length, wp = 12.8 + Math.min(2.6, marge * .3), pp = Math.min(4.6, 30 / Math.max(1, nombre - 1))
  pile.forEach((cle, s) => {
    const rs = nombre - 1 - s
    // Recouverte (rs > 0), son nom n'a que la bande sous la cire que la precedente laisse voir : `moyen`, deux lignes au plus (Enveloppes.css).
    places.set(cle, {
      d: 1, x: 64.9 - (wp - 12.8) / 2, y: 3.4 + wp * C5 / 2 + rs * pp, w: wp, vu: rs ? pp : 0, ordre: s, ecrit: 'bas', dos: true, moyen: rs > 0, pan: 0, cachee: false,
    })
  })
  return { places, bandes, colonne: c }
}

/** Apres un cachet, l'enveloppe de l'escalier a garder en vue : celle qui suit la derniere partie de la colonne pour la pile (glissee,
 *  ou « Cacheter les N ») ; la premiere de la colonne quand c'est l'ouverte qui est partie (« Cacheter », Entree) : la prochaine a
 *  s'ouvrir. Sans cachet (un clic, Ctrl+Z), aucune. */
export function prochaine(avant: VueScene, apres: VueScene): string | null {
  const parties = apres.pile.filter((cle) => !avant.pile.includes(cle))
  if (parties.length === 0) return null
  const avantG = avant.gauche.flatMap((g) => g.cles), apresG = apres.gauche.flatMap((g) => g.cles)
  const depuis = parties.map((cle) => avantG.indexOf(cle)).filter((i) => i >= 0)
  if (depuis.length === 0) return apresG[0] ?? null
  return avantG.slice(Math.max(...depuis) + 1).find((cle) => apresG.includes(cle)) ?? apresG.at(-1) ?? null
}

/** Le defilement, au plus pres de `defile`, qui montre en entier la bande de `cle` (toute l'enveloppe pour la prochaine), hors des fondus. */
export function enVue(gauche: VueScene['gauche'], pile: readonly string[], marge: number, defile: number, cle: string): number {
  const { places, colonne: c } = placer(gauche, pile, marge, defile), L = places.get(cle)
  if (!L || L.d !== 0) return c.defile
  const bas = L.y + L.w * C5 / 2, haut = L.vu ? bas - L.vu : bas - L.w * C5
  const descendre = FENETRE.haut + FENETRE.fondu - haut, monter = bas - (FENETRE.bas - FENETRE.fondu)
  return placer(gauche, pile, marge, c.defile - Math.max(0, descendre) + (descendre > 0 ? 0 : Math.max(0, monter))).colonne.defile
}

/** Les documents en arc au-dessus de l'enveloppe ; pendant la lecture, en colonne a droite de la page (listes.js, arc). `c` : la taille
 *  du titre, pour qu'il se lise a la meme taille sur une feuille etroite ; `bref` : sans sa suite. */
export function arc(j: number, n: number, lit: boolean, marge: number) {
  if (lit) {
    const w = Math.min(5.7, (39 / n - .6) / A4)
    return { x: 55.4 + marge * .25, y: 2.6 + w * A4 / 2 + j * (w * A4 + .6), a: 0, w, c: (w < 4.6 ? .74 : .86) * PAGE.large / w, bref: true }
  }
  // Au-dela de neuf, deux rangs (la maquette n'en montrait que sept ; la base en a 17 pour un destinataire, 2026A00932) : le second,
  // devant, couvre le bas du premier, dont le titre reste lisible.
  const rangs = n > ARC ? 2 : 1, premier = Math.ceil(n / rangs), r2 = rangs > 1 && j >= premier ? 1 : 0, k = r2 ? j - premier : j, m = r2 ? n - premier : premier
  const large = 34.4 + marge * 1.3, w = Math.min(11.6, large / premier - .6), r = 74, a = (k - (m - 1) / 2) * (w + .6) / r
  const y = rangs > 1 ? (r2 ? 15.4 : 8.6) : 11.8
  return { x: 38.7 + r * Math.sin(a), y: y + r * (1 - Math.cos(a)), a, w, c: (w < 6 ? .7 : w < 8.6 ? .96 : 1.14) * PAGE.large / w, bref: w < 8.6 }
}

/** Le liseré brun du bord d'une page, comme sur la maquette (t8/feuilles.js, habiller) : il la detache des autres et du papier de l'enveloppe. */
function liserer(page: CanvasTexture): CanvasTexture {
  const toile = page.image, g = toile.getContext('2d')!, k = toile.width / 1092
  g.save()
  g.strokeStyle = g.shadowColor = 'rgba(96,64,20,.5)'
  g.lineWidth = 10 * k
  g.shadowBlur = 22 * k
  g.strokeRect(4 * k, 4 * k, toile.width - 8 * k, toile.height - 8 * k)
  g.restore()
  page.needsUpdate = true
  return page
}

/** La page dont le haut est efface : dans l'arc, son titre s'ecrit en texte par-dessus. */
function titree(pleine: CanvasTexture): CanvasTexture {
  const source = pleine.image, toile = document.createElement('canvas')
  toile.width = source.width
  toile.height = source.height
  const g = toile.getContext('2d')!, k = toile.height / PAGE.haut, bas = 14.5 * k, fondu = g.createLinearGradient(0, bas - 2 * k, 0, bas + 1.5 * k)
  g.drawImage(source, 0, 0)
  fondu.addColorStop(0, '#fbf8f1')
  fondu.addColorStop(1, 'rgba(251,248,241,0)')
  // Le bord (le liseré) reste : seul l'interieur s'efface.
  const b = toile.width * .012
  g.fillStyle = '#fbf8f1'
  g.fillRect(b, b, toile.width - 2 * b, bas - 2 * k - b)
  g.fillStyle = fondu
  g.fillRect(b, bas - 2 * k - 1, toile.width - 2 * b, 3.5 * k)
  const t = new CanvasTexture(toile)
  t.colorSpace = SRGBColorSpace
  t.anisotropy = 8
  return t
}

/** Leve si la fenetre n'a pas de WebGL : Enveloppes.tsx montre alors les memes listes et boutons a plat. */
export function creerScene(racine: HTMLElement, suites: Suites): SceneEnveloppes {
  const toile = racine.querySelector('canvas')!, rendu = new WebGLRenderer({ canvas: toile, antialias: true, powerPreference: 'high-performance' })
  rendu.shadowMap.enabled = true
  rendu.shadowMap.type = PCFShadowMap
  rendu.autoClear = false
  const scene = new Scene(), camera = new PerspectiveCamera(30, 1, 4, 700), moules = creerMoules(), poussiere = creerPoussiere(), terre = creerTerre(IMAGES_TERRE)
  const { lumiere } = terre, soleil = new DirectionalLight(lin(lumiere.soleil), lumiere.force), ciel = new HemisphereLight(lin(lumiere.ciel), lin(lumiere.sol), lumiere.diffus)
  soleil.position.set(16, 38, 70)
  soleil.castShadow = true
  soleil.shadow.mapSize.set(2048, 2048)
  Object.assign(soleil.shadow.camera, { left: -52, right: 52, top: 40, bottom: -40, near: 1, far: 200 })
  Object.assign(soleil.shadow, { bias: -.0005, normalBias: .06, radius: 7 })
  scene.add(soleil, soleil.target, ciel, ...poussiere.objets)
  const accent = lin(ACCENT), braise = lin(BRAISE), rouge = lin('#ff6a4a')

  // L'escalier s'efface au haut et au bas de sa fenetre (FENETRE) : c'est la toile qui le dessine, la feuille de style n'y peut rien.
  // Toutes les matieres des enveloppes portent l'effacement ; il ne vaut qu'a gauche de la colonne (`fenetre.x`) et au loin, la ou est
  // l'escalier (LISTE et au-dela) : ni la tiree ni la cachetee de l'instant (a 60), ni l'ouverte (a 72, au centre). En pixels de la toile
  // (origine en bas) : le bord droit de la colonne, le haut et le bas de la fenetre, et la longueur des deux fondus.
  // Chaque enveloppe ajoute ce qu'elle seule montre (Propres) : son voile, et son toit (en pixels de la toile, origine en bas), au-dessus
  // duquel son papier ne se dessine pas.
  const fenetre = { value: new Vector4(-1, 0, 0, 0) }, fondus = { value: new Vector2(1, 1) }
  const effacer = (m: Material, propres: Propres) => {
    m.transparent = true
    m.onBeforeCompile = (s) => {
      Object.assign(s.uniforms, { fenetre, fondus, ...propres })
      s.fragmentShader = 'uniform vec4 fenetre;uniform vec2 fondus;uniform float voile;uniform float toit;\n' + s.fragmentShader.replace('#include <dithering_fragment>', '#include <dithering_fragment>\n'
        + 'if(gl_FragCoord.y>toit)discard;gl_FragColor.a*=voile;\n'
        + 'if(gl_FragCoord.x<fenetre.x&&vViewPosition.z>66.)gl_FragColor.a*=(1.-smoothstep(fenetre.z-fondus.x,fenetre.z,gl_FragCoord.y))*smoothstep(fenetre.w,fenetre.w+fondus.y,gl_FragCoord.y);')
    }
  }
  // Transparentes, les enveloppes passent avec les eclats, triees du plus loin au plus proche par la place de leur objet ; celui des
  // eclats est a l'origine, au-dela d'elles : dessines avant, ils disparaissaient sous la cachetee. Ils passent donc apres elles.
  for (const o of poussiere.objets) o.renderOrder = 1

  const envs = new Map<string, Env>(), feuilles: Feuille[] = [], bandesVues = new Map<string, Bande & { style: string, voile: number }>()
  let places = new Map<string, Place>(), bandes = new Map<string, Bande>()
  /** L'escalier dans sa fenetre ; `defile`, ce que la molette demande (borne par placer) ; ce que le panneau sait de ce qui est cache. */
  let fen: Colonne = { defile: 0, max: 0, haut: 0, bas: 0 }, defile = 0, dit = '0|0'
  let vue: VueScene = { enveloppes: [], feuilles: [], choisie: null, gauche: [], pile: [], lue: null, partie: false, part: 0 }
  let large = 0, haut = 0, u = 10, marge = 0, t = 0, envol = 0, premiere = true
  let tire: { cle: string, x: number, y: number } | null = null
  const souris = { x: 0, y: 0, vx: 0, vy: 0 }
  let dessus: Element | null = null
  /** L'etiquette : ce qu'elle disait a sa derniere mesure, et la taille de son texte pour tenir dans son cadre. */
  const etiquette = { mesuree: '', taille: 1 }

  // --- La place des choses : (x, y) dans le cadre de 72 x 45, a la distance d ; une largeur du cadre, a la distance d. ---
  const ecran = (x: number, y: number, d: number, vers = V()) => camera.localToWorld(vers.set((x - CADRE.large / 2) * d / DISTANCE, (CADRE.haut / 2 - y) * d / DISTANCE, -d))
  const echelle = (largeur: number, d: number) => largeur / LARGE * d / DISTANCE

  /** Le bord droit de la colonne de gauche, en unites du cadre (survol compris : l'enveloppe survolee avance de 1,2). */
  const droite = () => COLONNE.bord + colonne(marge) - marge + 1.8
  /** Une ordonnee du panneau (en pixels) en unites du cadre ; une ordonnee du cadre en pixels de la toile, origine en bas (gl_FragCoord). */
  const cadreY = (py: number) => (py - haut / 2) / u + CADRE.haut / 2
  const gl = (y: number) => (haut / 2 - (y - CADRE.haut / 2) * u) * rendu.getPixelRatio()
  function disposer() {
    ({ places, bandes, colonne: fen } = placer(vue.gauche, vue.pile, marge, defile))
    defile = fen.defile
    const pr = rendu.getPixelRatio()
    fenetre.value.set((large / 2 + (droite() - CADRE.large / 2) * u) * pr, 0, gl(FENETRE.haut), gl(FENETRE.bas))
    fondus.value.set(Math.max(1, Math.min(FENETRE.fondu, fen.defile) * u * pr), Math.max(1, Math.min(FENETRE.fondu, fen.max - fen.defile) * u * pr))
    const cache = `${fen.haut}|${fen.bas}`
    if (cache !== dit) { dit = cache; suites.cache({ haut: fen.haut, bas: fen.bas }) }
  }
  /** La molette au-dessus de la colonne fait monter et descendre l'escalier : un cran, une bande. Pendant une lecture, elle passe au
   *  document voisin (Enveloppes.tsx). */
  const tourner = (e: WheelEvent) => {
    if (vue.lue !== null || tire || fen.max <= 0 || !u) return
    const r = racine.getBoundingClientRect(), X = (e.clientX - r.left) / u - (large / u - CADRE.large) / 2, Y = cadreY(e.clientY - r.top)
    if (X > droite() || Y < FENETRE.haut || Y > FENETRE.bas) return
    e.preventDefault()
    const pixels = e.deltaMode === 1 ? e.deltaY * 100 / 3 : e.deltaMode === 2 ? e.deltaY * haut : e.deltaY
    defile += pixels / 100 * BANDE
    disposer()
    reveiller()
  }

  let qualite = 1.25
  function mesurer() {
    const r = racine.getBoundingClientRect()
    if (r.width < 40 || r.height < 40) return
    large = r.width
    haut = r.height
    u = Math.min(large / CADRE.large, haut / CADRE.haut)
    // Les memes mesures que la feuille de style (Enveloppes.css, --u et --bord).
    marge = Math.min(13, (large / u - CADRE.large) / 2)
    rendu.setPixelRatio(Math.min(qualite, Math.max(1, Math.sqrt(3.2e6 / (large * haut)))))
    rendu.setSize(Math.round(large), Math.round(haut), false)
    camera.fov = 2 * Math.atan(haut / u / 2 / DISTANCE) * 180 / Math.PI
    camera.aspect = large / haut
    camera.updateProjectionMatrix()
    poussiere.ajuster(rendu.getPixelRatio() * u)
    terre.mesurer(large / haut)
    etiquette.mesuree = ''
    disposer()
    reveiller()
  }

  // --- Les objets suivent la vue : ceux qui arrivent naissent, ceux qui partent se liberent. ---

  function jeterFeuille(f: Feuille) {
    f.groupe.removeFromParent()
    for (const m of [f.face, f.dos]) m.dispose()
    f.pleine.dispose()
    f.titree.dispose()
  }
  function retirer(x: Env) {
    x.groupe.removeFromParent()
    x.face.map?.dispose()
    for (const m of [x.face, x.cire.material, ...x.matieres]) m.dispose()
    if (x.goutte) { x.goutte.removeFromParent(); x.goutte.geometry.dispose(); x.goutte.material.dispose() }
    envs.delete(x.cle)
    for (const nom of ['env', 'nom']) { const el = trouver(nom, x.cle); if (el) el.hidden = true }
  }
  function naitre(cle: string, recto: Recto, dessin: string): Env {
    const x: Env = {
      ...creerEnveloppe(moules, dessinerRecto(recto, { avecAdresse: false })), cle, dessin,
      p: V(), q: new Quaternion(), s: 0, t: 0, tourne: 0, survol: 0, chaleur: 0, sceau: null, goutte: null, depart: null, trace: null, fond: null,
      voile: 1, propres: { voile: { value: 1 }, toit: { value: SANS_TOIT } }, matieres: [],
    }
    // Ses pieces de papier, sur des copies des matieres des moules (memes images) : elle s'efface et se coupe seule, toutes ensemble.
    x.groupe.traverse((o) => {
      if (!(o instanceof Mesh) || o === x.cire) return
      if (o.material !== x.face) x.matieres.push(o.material = (o.material as Material).clone())
      effacer(o.material as Material, x.propres)
    })
    scene.add(x.groupe)
    envs.set(cle, x)
    const c = cible(x)
    x.p.copy(c.p)
    x.q.copy(c.q)
    x.s = c.s
    x.tourne = c.tourne ?? 1
    x.voile = marche(c.place) && c.place.cachee ? 0 : 1
    // La premiere ouverte l'est deja : pas d'ouverture a l'arrivee du mode.
    if (premiere && cle === vue.choisie) x.t = 3
    return x
  }
  function naitreFeuille(env: string, cle: string, page: Page, dessin: string): Feuille {
    const pleine = liserer(dessinerPage(page)), o = creerFeuille(pleine)
    o.courbe.value = 0
    o.charniere.position.z = 0
    const f: Feuille = { ...o, cle, env, dessin, pleine, titree: titree(pleine), o: 0, e: 0, survol: 0, neuve: true, fan: null }
    habiller(f, f.titree)
    scene.add(f.groupe)
    return f
  }
  function habiller(f: Feuille, carte: CanvasTexture) {
    if (f.face.map === carte) return
    f.face.map = f.face.emissiveMap = carte
    f.face.needsUpdate = true
  }

  function montrer(suivante: VueScene) {
    const avant = vue
    vue = suivante
    if (vue.partie && !avant.partie) envol = 0
    if (!vue.partie && avant.partie) for (const x of envs.values()) { x.depart = null; x.trace = null }
    // Apres un cachet, la prochaine reste en vue ; sinon l'escalier garde sa place, bornee a ce qu'il peut encore defiler.
    const garde = prochaine(avant, vue)
    if (garde !== null) defile = enVue(vue.gauche, vue.pile, marge, defile, garde)
    disposer()
    const presentes = new Set(vue.enveloppes.map((e) => e.cle))
    for (const x of [...envs.values()]) if (!presentes.has(x.cle)) retirer(x)
    for (const { cle, recto } of vue.enveloppes) {
      const dessin = JSON.stringify(recto), x = envs.get(cle)
      if (!x) { naitre(cle, recto, dessin); continue }
      if (x.dessin === dessin) continue
      x.face.map?.dispose()
      x.face.map = dessinerRecto(recto, { avecAdresse: false })
      x.dessin = dessin
      x.fond = null
    }
    // Les cachetees de l'instant prennent leur cire, l'une apres l'autre ; une rouverte casse la sienne.
    if (!vue.partie && !premiere) {
      vue.pile.filter((cle) => !avant.pile.includes(cle)).forEach((cle, i) => {
        const x = envs.get(cle)
        if (x) { x.sceau = { t: -.21 * i, pose: false }; x.survol = 0 }
      })
      for (const cle of avant.pile) {
        const x = envs.get(cle)
        if (!x || vue.pile.includes(cle)) continue
        if (x.cire.visible) poussiere.eclater(x.cire.getWorldPosition(V()), rouge, 70, Math.max(7, 2.6 * x.s))
        x.sceau = null
      }
    }
    // Les documents de l'ouverte : un retire s'eparpille ; ceux d'une autre restent le temps qu'elle se referme.
    const choisie = vue.choisie
    if (choisie !== null) {
      for (let i = feuilles.length - 1; i >= 0; i--) {
        const f = feuilles[i]!
        if (f.env !== choisie || vue.feuilles.some((x) => x.cle === f.cle)) continue
        poussiere.eclater(f.groupe.position.clone(), accent, 60, 9)
        jeterFeuille(f)
        feuilles.splice(i, 1)
      }
      for (const { cle, page } of vue.feuilles) {
        const dessin = JSON.stringify(page), f = feuilles.find((x) => x.cle === cle && x.env === choisie)
        if (f && f.dessin === dessin) continue
        if (f) { f.pleine.dispose(); f.titree.dispose(); f.pleine = liserer(dessinerPage(page)); f.titree = titree(f.pleine); f.dessin = dessin; f.face.map = null; continue }
        feuilles.push(naitreFeuille(choisie, cle, page, dessin))
      }
      // Dans l'ordre de la vue : c'est leur rang dans l'arc.
      const autres = feuilles.filter((f) => f.env !== choisie), siennes = vue.feuilles.flatMap(({ cle }) => feuilles.filter((f) => f.env === choisie && f.cle === cle))
      feuilles.splice(0, feuilles.length, ...autres, ...siennes)
    }
    terre.part(vue.part, premiere)
    etiquette.mesuree = ''
    premiere = false
    reveiller(3500)
  }

  // --- Ou chacun doit etre. ---

  const c: Pose & { vite: number, tourne: number | null, place: Place | null } = { p: V(), q: new Quaternion(), s: 1, vite: 5, tourne: null, place: null }
  function cible(x: Env): typeof c {
    c.vite = 5
    c.tourne = null
    c.place = null
    if (x.sceau) {
      const [a, b, w] = PLACE.depart
      c.vite = 6.5
      ecran(a + marge * .4, b, 60, c.p)
      c.q.copy(Q(-.62, -.12, 0))
      c.s = echelle(w, 60)
      c.tourne = 1
    } else if (tire?.cle === x.cle) {
      c.vite = 20
      ecran(tire.x, tire.y, 60, c.p)
      c.q.copy(Q(0, 0, -.05))
      c.s = echelle(tiree(marge), 60)
      c.tourne = 0
      c.place = TIREE
    } else if (x.cle === vue.choisie) {
      const [a, b, w] = vue.lue === null ? PLACE.env : PLACE.lu
      c.vite = 7
      ecran(a, b, 72, c.p)
      c.q.copy(Q(souris.y * .03, souris.x * .04, 0))
      c.s = echelle(w, 72)
    } else {
      const b = places.get(x.cle)
      if (!b) { ecran(36, 60, LISTE, c.p); c.q.identity(); c.s = .01; c.tourne = 1; return c }
      const d = LISTE - (b.d ? .72 : .36) * b.ordre
      ecran(b.x + (b.d ? marge : -marge) + (b.d ? 0 : 1.2 * x.survol), b.y, d, c.p)
      c.q.identity()
      c.s = echelle(b.w, d)
      c.tourne = b.dos ? 1 : 0
      c.place = b
    }
    return c
  }

  // --- Une image. ---

  const v1 = V(), v2 = V(), v4 = V(), droit = V(), qa = new Quaternion(), qb = new Quaternion(), demi = new Quaternion()
  /** Un point (a, b, z) d'un objet, en pixels du panneau. */
  const coin = (m: Matrix4, a: number, b: number, z: number): Coin => { v4.set(a, b, z).applyMatrix4(m).project(camera); return [(v4.x + 1) / 2 * large, (1 - v4.y) / 2 * haut] }
  /** Les quatre coins d'un rectangle `l` x `h` de l'objet, centre en (0, y, z) : haut gauche, haut droit, bas droit, bas gauche. */
  const coins = (m: Matrix4, l: number, h: number, y = 0, z = 0): [Coin, Coin, Coin, Coin] =>
    [coin(m, -l / 2, y + h / 2, z), coin(m, l / 2, y + h / 2, z), coin(m, l / 2, y - h / 2, z), coin(m, -l / 2, y - h / 2, z)]
  /** Un bouton sur son objet : le rectangle qui l'entoure, decoupe a sa forme. */
  function cadrer(el: HTMLElement, p: readonly Coin[]) {
    const xs = p.map((q) => q[0]), ys = p.map((q) => q[1]), x0 = Math.min(...xs), y0 = Math.min(...ys)
    el.style.transform = `translate(${x0.toFixed(1)}px,${y0.toFixed(1)}px)`
    el.style.width = `${(Math.max(...xs) - x0).toFixed(1)}px`
    el.style.height = `${(Math.max(...ys) - y0).toFixed(1)}px`
    el.style.clipPath = `polygon(${p.map(([x, y]) => `${(x - x0).toFixed(1)}px ${(y - y0).toFixed(1)}px`).join(',')})`
  }
  /** Un texte de `l` x `h` unites sur les quatre coins de son objet ; `k` reduit son texte, `net` le compose a sa taille a l'ecran. */
  function poser(el: HTMLElement, l: number, h: number, p: [Coin, Coin, Coin, Coin], k = 1, net = 1) {
    const s = el.style, v = u * net
    s.width = `${l * v}px`
    s.height = `${h * v}px`
    s.setProperty('--u', `${v * k}px`)
    s.transform = surCoins(l * v, h * v, p)
  }
  const trouver = (nom: string, cle: string) => racine.querySelector<HTMLElement>(`[data-${nom}="${CSS.escape(cle)}"]`)
  /** Le recto d'une enveloppe en image, pour son adresse tiree : une seule fois par dessin. */
  const fond = (x: Env) => x.fond ??= `url("${(x.face.map!.image as HTMLCanvasElement).toDataURL('image/jpeg', .9)}")`

  function avancerEnveloppe(x: Env, i: number, dt: number) {
    const ouvre = x.cle === vue.choisie && !x.sceau && !vue.partie, n = Math.max(1, feuilles.filter((f) => f.env === x.cle).length)
    x.t = borner(x.t + dt * (ouvre ? OUVRE : -FERME), 0, 1.76 + Math.min(.1, .5 / n) * n)
    const b = cible(x), L = b.place
    let k = 1 - Math.exp(-dt * b.vite), vol = 0
    if (vue.partie) {
      vol = (envol - .9 - i * .17) / 1.5
      if (vol > 0) {
        const d = x.depart ??= { p: x.p.clone(), q: x.q.clone(), s: x.s }, e = borner(vol, 0, 1)
        b.p.copy(d.p).lerp(ecran(38.7, 25, 70, v1), lisse(0, .5, e))
        b.p.y += 78 * e ** 3
        b.q.copy(d.q).slerp(Q(-.5, 0, 0), lisse(0, .4, e))
        b.s = d.s * (1 - .2 * e)
        k = 1
        if (e > .06 && e < 1 && (!x.trace || x.trace.distanceTo(b.p) > x.s * .22)) { poussiere.trainer(b.p, accent, x.s * .62); x.trace = b.p.clone() }
      }
    }
    x.p.lerp(b.p, k)
    x.q.slerp(b.q, k)
    x.s += (b.s - x.s) * k
    x.tourne = b.tourne === null ? lisse(0, .6, x.t) : x.tourne + (b.tourne - x.tourne) * (1 - Math.exp(-dt * 9))
    x.survol += ((L && survole('env', x.cle) ? 1 : 0) - x.survol) * (1 - Math.exp(-dt * 12))
    // Une marche de l'escalier tout entiere hors de la fenetre ne se dessine pas (ni son ombre sur la suivante) ; une marche cachee
    // (placer : son nom ne s'y lirait pas en entier) s'efface, papier et nom ensemble, et revient de meme. Envolee, elle se montre.
    const escalier = marche(L), centre = escalier ? cadreY((1 - v1.copy(x.p).project(camera).y) / 2 * haut) : 0
    const hors = escalier && (centre + L.w * C5 / 2 < FENETRE.haut || centre - L.w * C5 / 2 > FENETRE.bas)
    x.voile += (escalier && L.cachee && vol <= 0 ? -x.voile : 1 - x.voile) * (1 - Math.exp(-dt * 10))
    x.groupe.visible = x.s > .05 && vol < 1 && !hors && x.voile > .01
    x.groupe.position.copy(x.p)
    x.groupe.quaternion.copy(x.q).multiply(demi.setFromAxisAngle(DEMI_TOUR, Math.PI * (1 - x.tourne)))
    x.groupe.scale.setScalar(Math.max(.0001, x.s))
    const rabat = lisse(.62, 1.15, x.t)
    x.pivot.rotation.x = -.035 * (1 - rabat) - Math.PI * 1.012 * rabat
    x.pivot.position.z = .041 * (1 - rabat) - .0078 * rabat

    // Le cachet : la cire tombe, prend, la Terre s'eclaire, et l'enveloppe rejoint la pile. Rien n'attend apres elle.
    let g = 1
    if (x.sceau) {
      if (x.t <= 0) x.sceau.t += dt
      const c0 = x.sceau.t
      g = x.t > 0 || c0 < 0 ? 0 : lisse(0, COULEE, c0)
      const goutte = x.goutte ??= nouvelleGoutte()
      goutte.visible = x.t < .5 && c0 >= 0 && c0 < COULEE * .7
      if (goutte.visible) {
        const h = 1 - borner((.5 - x.t) / .5 * .6 + c0 / COULEE, 0, 1)
        goutte.position.copy(x.cire.getWorldPosition(v1)).addScaledVector(v2.set(0, 0, 1).applyQuaternion(x.groupe.quaternion), h * x.s)
        goutte.scale.set(.05 * x.s, .07 * x.s, .05 * x.s)
      }
      if (c0 > COULEE && !x.sceau.pose) {
        x.sceau.pose = true
        x.chaleur = 1
        x.cire.getWorldPosition(v1)
        poussiere.onduler(v1, x.groupe.quaternion, accent, x.s * .42)
        poussiere.eclater(v1, accent, 40, 2.2 * x.s)
        v2.copy(v1).project(camera)
        terre.frapper((v2.x + 1) / 2, (1 - v2.y) / 2, t)
        reveiller(6000)
      }
      if (c0 > COULEE + VUE) x.sceau = null
    } else if (x.goutte) x.goutte.visible = false
    x.cire.visible = vue.pile.includes(x.cle) && x.t <= .4 && g > 0
    x.cire.scale.setScalar(Math.max(.001, g))
    x.chaleur = Math.max(0, x.chaleur - dt / 2.2)
    x.cire.material.emissive.copy(x.froide).lerp(braise, x.chaleur ** 1.5)
    x.groupe.updateMatrixWorld()

    // Dans sa liste : on la touche, et son adresse s'ecrit dessus.
    const zone = trouver('env', x.cle), nom = trouver('nom', x.cle)
    const range = L !== null && x.groupe.visible && !vue.partie && x.p.distanceTo(b.p) < 9 && Math.abs(x.s - b.s) < 3
    const dos = x.tourne > .5, plein = range ? coins(x.corps.matrixWorld, dos ? LARGE : -LARGE, HAUT) : null
    // Dans l'escalier, ou elle est a l'ecran (en unites du cadre) et ce que la fenetre en laisse voir : son nom, qui s'efface avec son
    // papier ; son papier, qui ne monte pas au-dessus de sa bande et de son bandeau (`pan`) : une marche cachee devant elle ne laisse rien
    // voir d'elle hors de sa place, ni au-dessus de son bandeau. Le toit ne la coupe pas en route vers une autre liste ou depuis.
    let dessus = 0, dessous = 0, o = x.voile
    if (escalier && x.groupe.visible) {
      const ys = coins(x.corps.matrixWorld, LARGE, HAUT).map((p) => cadreY(p[1])), [a, z] = nomDans(L, dessus = Math.min(...ys), dessous = Math.max(...ys))
      o *= Math.min(voir(a, fen), voir(z, fen))
    }
    x.propres.voile.value = o
    x.propres.toit.value = escalier && x.groupe.visible && !vue.partie && Math.abs(x.s - b.s) < .05 * b.s
      ? gl(dessous - (dessous - dessus) * Math.min(1, L.pan / (L.w * C5))) : SANS_TOIT
    // Sa bande (toute l'enveloppe pour la prochaine), coupee a mi-fondu : la ou on la touche.
    let bande: [number, number] | null = null
    if (plein && escalier) {
      const de = Math.max(L.vu ? dessous - L.vu : dessus, FENETRE.haut + Math.min(FENETRE.fondu, fen.defile) / 2)
      const jusque = Math.min(dessous, FENETRE.bas - Math.min(FENETRE.fondu, fen.max - fen.defile) / 2), local = (y: number) => HAUT / 2 - (y - dessus) / (dessous - dessus) * HAUT
      if (jusque - de > .6) bande = [local(de), local(jusque)]
    }
    if (zone) zone.hidden = !range || (escalier && (bande === null || L.cachee))
    if (nom) nom.hidden = !range || Math.abs(x.tourne - (b.tourne ?? x.tourne)) > .06 || o < .02
    if (!plein || !L) return
    const part = L.vu ? Math.min(1, L.vu / (L.w * C5)) : 1
    if (zone && !zone.hidden) {
      zone.style.zIndex = String(rang(L, x.survol))
      cadrer(zone, bande ? coins(x.corps.matrixWorld, LARGE, bande[0] - bande[1], (bande[0] + bande[1]) / 2)
        : part < 1 ? coins(x.corps.matrixWorld, LARGE, HAUT * part, -HAUT * (1 - part) / 2) : plein)
    }
    if (!nom || nom.hidden) return
    ecrireNom(nom, L, x.survol, dos, () => fond(x))
    const l = L === TIREE ? colonne(marge) : L.w
    poser(nom, l, l * C5, plein)
    nom.style.opacity = o < .999 ? o.toFixed(3) : ''
    if (escalier && L.ecrit === 'bas') tenir(nom)
  }

  function avancerFeuilles(dt: number) {
    for (let i = feuilles.length - 1; i >= 0; i--) {
      const f = feuilles[i]!, x = envs.get(f.env)
      if (!x || (f.env !== vue.choisie && f.o <= .01 && x.t <= 0)) { jeterFeuille(f); feuilles.splice(i, 1) }
    }
    const suivre = (k: number) => 1 - Math.exp(-dt * k), lit = vue.lue !== null
    for (const f of feuilles) {
      const x = envs.get(f.env)!, siennes = feuilles.filter((y) => y.env === f.env), j = siennes.indexOf(f), n = siennes.length
      const la = f.env === vue.choisie && !vue.partie, grand = la && f.cle === vue.lue
      const [ex, ey, ew] = la && lit ? PLACE.lu : PLACE.env, pu = LARGE / ew, b = arc(j, n, la && lit, marge)
      f.survol += ((la && !grand && survole('feuille', f.cle) ? 1 : 0) - f.survol) * suivre(12)
      const k1 = f.neuve ? 1 : suivre(9), F = f.fan ??= { x: b.x - ex, y: ey - b.y, a: b.a, w: b.w, pu }
      F.x += (b.x - ex - F.x) * k1
      F.y += (ey - b.y - F.y) * k1
      F.a += (b.a - F.a) * k1
      F.w += (b.w - F.w) * k1
      F.pu += (pu - F.pu) * k1
      f.neuve = false
      const pas = Math.min(.1, .5 / n), e = f.e = lisse(.9 + pas * j, 1.75 + pas * j, x.t), monte = 1 - (1 - e) ** 2, ecarte = lisse(.3, 1, e), S = x.groupe.scale.x
      const a = F.a * ecarte, saut = f.survol * (lit ? .4 : 1)
      f.o = borner(f.o + (grand ? dt * 2.2 : -dt * (la ? 2.4 : 5)), 0, 1)
      const g = lisse(0, 1, f.o), s0 = S * F.w * F.pu / FEUILLE.large * meler(.9, 1, e)
      qa.copy(x.groupe.quaternion).multiply(qb.setFromAxisAngle(AXE, -a))
      v1.set((F.x * ecarte + Math.sin(a) * saut) * F.pu, (F.y * monte + Math.cos(a) * saut) * F.pu, .05 * lisse(.45, .6, e) + .008 + .002 * j).applyMatrix4(x.corps.matrixWorld)
      f.groupe.visible = x.t > .62 && x.groupe.visible
      if (f.o <= 0) {
        f.groupe.position.copy(v1)
        f.groupe.quaternion.copy(qa)
        f.groupe.scale.setScalar(s0)
      } else {
        // De l'arc a la page entiere : elle monte vers le regard, puis se pose au milieu.
        const [gx, gy, gw] = PLACE.page, d = 50
        ecran(gx, gy, d, v2)
        droit.copy(v1).lerp(v2, .5)
        droit.z = Math.max(v1.z, meler(v1.z, v2.z, .2))
        droit.y += 4
        f.groupe.position.set(0, 0, 0).addScaledVector(v1, (1 - g) ** 2).addScaledVector(droit, 2 * g * (1 - g)).addScaledVector(v2, g * g)
        f.groupe.quaternion.copy(qa).slerp(qb.copy(camera.quaternion).multiply(Q(souris.y * .012, souris.x * .02, 0)), g)
        f.groupe.scale.setScalar(meler(s0, gw / FEUILLE.large * d / DISTANCE, g))
      }
      const posee = f.o >= 1
      habiller(f, f.o > 0 ? f.pleine : f.titree)
      f.face.emissiveIntensity = posee ? .2 : .16 + .05 * f.survol
      f.groupe.updateMatrixWorld(true)
      const touchable = la && e >= .9 && f.o === 0, stable = touchable && e >= 1 && Math.abs(F.x - b.x + ex) < .5 && Math.abs(F.w - b.w) < .3
      const zone = trouver('feuille', f.cle), cap = trouver('cap', f.cle), cadre = coins(f.groupe.matrixWorld, FEUILLE.large, FEUILLE.haut)
      if (zone) {
        // La page posee se touche aussi : elle se repose.
        zone.hidden = !(touchable || (grand && posee))
        if (!zone.hidden) { zone.style.zIndex = String(posee ? 950 : 400 + j); cadrer(zone, cadre) }
      }
      if (!cap) continue
      cap.hidden = !touchable
      if (!touchable) continue
      marquer(cap, 'data-ecrit', stable)
      marquer(cap, 'data-vise', f.survol > .4)
      marquer(cap, 'data-etroit', b.bref)
      cap.style.zIndex = String(400 + j)
      cap.style.setProperty('--c', b.c.toFixed(3))
      // Les lignes que le titre peut prendre dans le haut de la feuille (16 unites), sans toucher la corbeille.
      cap.style.setProperty('--lignes', String(Math.max(1, Math.floor((16 - .7 - 2.2) / (b.c * 1.15)))))
      const ligne = 16 * FEUILLE.large / PAGE.large
      poser(cap, PAGE.large, 16, coins(f.groupe.matrixWorld, FEUILLE.large, ligne, FEUILLE.haut / 2 - ligne / 2))
    }
  }

  /** L'etiquette de l'ouverte, collee sur sa poche ; son texte se reduit pour tenir dans son cadre. Elle se montre pendant l'ouverture,
   *  comme sur la maquette (t8/moteur.js : son image parait de t = 0,5 a 1) : des que la poche est tournee vers nous et que le rabat qui
   *  se leve ne la couvre plus (sa pointe descend a y = -0,22, le haut de l'etiquette est a -0,10), en fondu. */
  function avancerEtiquette() {
    const el = racine.querySelector<HTMLElement>('[data-etiquette]'), x = el && envs.get(el.dataset.etiquette ?? '')
    if (!el || !x) return
    const vu = x.cle === vue.choisie && x.t > PARAIT && vue.lue === null && !vue.partie
    el.hidden = !vu
    if (!vu) return
    el.style.opacity = x.t < PARAIT + .4 ? lisse(PARAIT, PARAIT + .4, x.t).toFixed(3) : ''
    const texte = `${el.textContent}|${u}`
    if (etiquette.mesuree !== texte) {
      etiquette.mesuree = texte
      const s = el.style
      s.visibility = 'hidden'
      s.transform = 'none'
      s.width = `${ETIQUETTE.large * u}px`
      s.height = `${ETIQUETTE.haut * u}px`
      for (etiquette.taille = 1; ; etiquette.taille -= .03) {
        s.setProperty('--u', `${u * etiquette.taille}px`)
        if (etiquette.taille < .7 || ![el, ...el.children].some((y) => y.scrollHeight > y.clientHeight + 1)) break
      }
      s.visibility = ''
    }
    x.corps.updateMatrixWorld()
    const k = ETIQUETTE.unite
    poser(el, ETIQUETTE.large, ETIQUETTE.haut, coins(x.corps.matrixWorld, ETIQUETTE.large * k, ETIQUETTE.haut * k, ETIQUETTE.y, ETIQUETTE.z), etiquette.taille)
  }

  /** Les bandeaux de la colonne de gauche suivent leurs enveloppes, a la meme vitesse qu'elles, et s'effacent comme elles au bord de la
   *  fenetre, en entier, texte compris (placer : cachee) ; a moitie effaces, on ne les touche plus. Les reperes de ce qui est cache
   *  restent, eux. */
  function avancerBandes(dt: number) {
    const k = 1 - Math.exp(-dt * 6), kv = 1 - Math.exp(-dt * 10)
    for (const el of racine.querySelectorAll<HTMLElement>('[data-bandeau]')) {
      const cle = el.dataset.bandeau!, but = bandes.get(cle)
      if (!but) continue
      let b = bandesVues.get(cle)
      if (!b) bandesVues.set(cle, b = { ...but, style: '', voile: but.cachee ? 0 : 1 })
      for (const n of ['x', 'y', 'w', 'h'] as const) { b[n] += (but[n] - b[n]) * k; if (Math.abs(but[n] - b[n]) < .02) b[n] = but[n] }
      b.voile += ((but.cachee ? 0 : 1) - b.voile) * kv
      const o = cle.startsWith('plus-') ? 1 : b.voile * Math.min(voir(b.y, fen), voir(b.y + b.h, fen))
      const style = `--x:${b.x.toFixed(3)};--y:${b.y.toFixed(3)};--w:${b.w.toFixed(3)};--h:${b.h.toFixed(3)}`
        + (o < .999 ? `;opacity:${o.toFixed(3)}` : '') + (o < .5 ? ';pointer-events:none' : '') + (o < .02 ? ';visibility:hidden' : '')
      if (el.getAttribute('style') !== style) el.setAttribute('style', style)
    }
  }

  const nouvelleGoutte = () => {
    const o = new Mesh(new SphereGeometry(1, 24, 16), new MeshStandardMaterial({ color: lin(GOUTTE), emissive: lin(GOUTTE), emissiveIntensity: .8, roughness: .25 }))
    o.visible = false
    scene.add(o)
    return o
  }
  const survole = (nom: string, cle: string) => dessus?.getAttribute(`data-${nom}`) === cle || (nom === 'feuille' && dessus?.getAttribute('data-cap') === cle)

  function avancer(dt: number) {
    t += dt
    if (vue.partie) envol += dt
    souris.x += (souris.vx - souris.x) * Math.min(1, dt * 4)
    souris.y += (souris.vy - souris.y) * Math.min(1, dt * 4)
    camera.position.set(souris.x * .9, souris.y * .6, DISTANCE)
    camera.lookAt(0, 0, 0)
    camera.updateMatrixWorld()
    Array.from(envs.values()).forEach((x, i) => avancerEnveloppe(x, i, dt))
    avancerFeuilles(dt)
    avancerEtiquette()
    avancerBandes(dt)
    poussiere.avancer(dt)
    terre.avancer(t, dt, souris.x, souris.y)
    const eclat = terre.eclat()
    soleil.position.x += (10 + 12 * lumiere.cote - soleil.position.x) * Math.min(1, dt * 2)
    soleil.intensity = lumiere.force * (1 + 1.5 * eclat)
    ciel.intensity = lumiere.diffus * (1 + .9 * eclat)
  }
  /** La Terre d'abord, les enveloppes par-dessus. */
  function dessiner() {
    rendu.clear()
    rendu.render(terre.scene, terre.camera)
    rendu.clearDepth()
    rendu.render(scene, camera)
  }

  // --- La boucle : pleine vitesse pendant un geste, 30 images/s ensuite, arretee quand on travaille ailleurs (comme le carnet). ---

  let image = 0, dernier = 0, jusque = 0, detruite = false, lentes = 0
  const anime = () => tire !== null || vue.partie || [...envs.values()].some((x) => x.sceau !== null)
  function reveiller(duree = 900) {
    jusque = Math.max(jusque, performance.now() + duree)
    if (!image && !detruite) { dernier = performance.now(); image = requestAnimationFrame(boucle) }
  }
  function boucle(maintenant: number) {
    image = 0
    const actif = maintenant < jusque || anime(), ecoule = maintenant - dernier
    if (large && (actif || ecoule >= 30)) {
      dernier = maintenant
      avancer(borner(ecoule / 1000, 0, actif ? .05 : .12))
      dessiner()
      // Une carte qui ne suit pas (session a distance, machine chargee) : moins de points, plutot qu'une animation hachee.
      lentes = actif && ecoule > 45 && ecoule < 400 ? lentes + 1 : Math.max(0, lentes - 1)
      if (lentes > 24 && qualite > .6) { lentes = 0; qualite = qualite > 1 ? 1 : .6; mesurer() }
    }
    if (actif || document.hasFocus() || !terre.prete()) image = requestAnimationFrame(boucle)
  }

  // --- La souris incline un peu la scene, et dit ce qu'elle survole. ---

  const bouger = (e: PointerEvent) => {
    const r = racine.getBoundingClientRect()
    souris.vx = borner((e.clientX - r.left) / r.width * 2 - 1, -1, 1)
    souris.vy = borner(1 - (e.clientY - r.top) / r.height * 2, -1, 1)
    reveiller()
  }
  const entrer = (e: PointerEvent) => { dessus = e.target instanceof Element ? e.target.closest('[data-env],[data-feuille],[data-cap]') : null }
  const sortir = () => { dessus = null; souris.vx = souris.vy = 0; reveiller() }
  const revenir = () => reveiller()
  const perdre = (e: Event) => e.preventDefault()
  const taille = new ResizeObserver(mesurer)
  racine.addEventListener('pointermove', bouger)
  racine.addEventListener('pointerover', entrer)
  racine.addEventListener('pointerleave', sortir)
  racine.addEventListener('wheel', tourner, { passive: false })
  addEventListener('focus', revenir)
  toile.addEventListener('webglcontextlost', perdre)
  toile.addEventListener('webglcontextrestored', mesurer)
  taille.observe(racine)
  mesurer()
  avancer(0)

  return {
    montrer,
    tirer(cle, x = 0, y = 0) {
      tire = cle === null || !u ? null : { cle, x: x / u - (large / u - CADRE.large) / 2, y: y / u - (haut / u - CADRE.haut) / 2 }
      reveiller(cle === null ? 2500 : 900)
    },
    detruire() {
      detruite = true
      cancelAnimationFrame(image)
      taille.disconnect()
      removeEventListener('focus', revenir)
      racine.removeEventListener('pointermove', bouger)
      racine.removeEventListener('pointerover', entrer)
      racine.removeEventListener('pointerleave', sortir)
      racine.removeEventListener('wheel', tourner)
      toile.removeEventListener('webglcontextlost', perdre)
      toile.removeEventListener('webglcontextrestored', mesurer)
      for (const f of feuilles.splice(0)) jeterFeuille(f)
      for (const x of [...envs.values()]) retirer(x)
      terre.detruire()
      // Les maillages, mais aussi les points de la poussiere : tout ce qui porte une matiere.
      scene.traverse((x) => { if ('material' in x) for (const y of [x.material].flat()) if (y instanceof Material) y.dispose() })
      for (const m of Object.values(moules.matieres)) { m.map?.dispose(); m.dispose() }
      for (const g of [moules.poche, moules.rabat, moules.dos, moules.cire]) g.dispose()
      moules.creux.dispose()
      rendu.dispose()
    },
  }
}
