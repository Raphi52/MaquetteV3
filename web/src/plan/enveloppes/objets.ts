// LES OBJETS DE LA SCENE DES ENVELOPPES (/draft conv-2687, « Le coup de sceau ») : l'enveloppe et son rabat, la cire, une feuille
// pliee en deux, le sceau de laiton, le faisceau, les eclats et le fond. Formes et textures sont dessinees ici, sans fichier.
//
// LE PAPIER (/draft conv-2693, maquette 4, « Glisser pour cacheter ») : du vrai papier blanc satine, pour une lettre comme pour un
// courriel. La lettre porte l'empreinte rouge d'une machine a affranchir, le courriel un cachet bleu « @ » ; la doublure est grise et
// lignee ; la cire reste rouge.
//
// LES COULEURS : l'accueil et le carnet coupent la conversion de couleurs de three.js (ColorManagement.enabled = false) pour toute la
// page. Cette scene eclaire de vraies matieres, qui en ont besoin : `lin` la fait elle-meme, que le reglage soit coupe ou non.

import {
  AdditiveBlending, BackSide, BufferAttribute, BufferGeometry, CanvasTexture, CatmullRomCurve3, Color, ColorManagement, ConeGeometry,
  DoubleSide, ExtrudeGeometry, Float32BufferAttribute, Group, LatheGeometry, Mesh, MeshBasicMaterial, MeshPhysicalMaterial,
  MeshStandardMaterial, NoColorSpace, OrthographicCamera, PlaneGeometry, PMREMGenerator, Points, RepeatWrapping, RingGeometry, Scene, ShaderMaterial,
  Shape, ShapeGeometry, SRGBColorSpace, Sprite, SpriteMaterial, Vector2, Vector3, WebGLRenderTarget, type Quaternion, type Texture, type WebGLRenderer,
} from 'three'
import type { ModeEnvoi } from '../types'

/** La scene se compose dans un cadre de 72 x 45 unites, vu de 80 ; une enveloppe en mesure 2,29 x 1,62 (un C5), une feuille 2,1 x 2,97. */
export const CADRE = { large: 72, haut: 45 }, DISTANCE = 80, LARGE = 2.29, HAUT = 1.62, FEUILLE = { large: 2.1, haut: 2.97 }

/** Une couleur de la charte, prete pour une matiere eclairee. */
export function lin(hex: string): Color {
  const c = new Color(hex)
  return ColorManagement.enabled ? c : c.convertSRGBToLinear()
}
/** La meme, telle qu'a l'ecran, pour les dessins ecrits a la main (ils ne sont pas convertis). */
export const brut = (hex: string) => lin(hex).convertLinearToSRGB()

const TOUR = Math.PI * 2
export const borner = (v: number, a: number, b: number) => Math.max(a, Math.min(b, v))
export const lisse = (a: number, b: number, v: number) => { const t = borner((v - a) / (b - a), 0, 1); return t * t * (3 - 2 * t) }
export const meler = (a: number, b: number, v: number) => a + (b - a) * v
/** Un hasard qui rend la meme suite a chaque ouverture : le grain d'un papier ne change pas d'un redessin a l'autre. */
const hasard = (graine: number) => () => { graine = (graine * 16807) % 2147483647; return graine / 2147483647 }

const ajoutee = { transparent: true, depthWrite: false, blending: AdditiveBlending } as const
const plan = new PlaneGeometry(1, 1)
const POLICE = '"Segoe UI",system-ui,sans-serif', SERIF = 'Cambria,Georgia,serif'
/** Le papier des enveloppes : un blanc satine, aux fibres fines et rares. */
const SATINE = '#fbfaf6', FINES = 1200
/** Les marques de la maquette (empreinte, cachet) sont dessinees pour une toile de 1024 de large : `w / MAQUETTE` les met a l'echelle. */
const MAQUETTE = 1024
const BRUIT = `
float h3(vec3 p){p=fract(p*.3183099+.1);p*=17.;return fract(p.x*p.y*p.z*(p.x+p.y+p.z));}
float n3(vec3 x){vec3 i=floor(x),f=fract(x);f=f*f*(3.-2.*f);return mix(mix(mix(h3(i),h3(i+vec3(1,0,0)),f.x),mix(h3(i+vec3(0,1,0)),h3(i+vec3(1,1,0)),f.x),f.y),mix(mix(h3(i+vec3(0,0,1)),h3(i+vec3(1,0,1)),f.x),mix(h3(i+vec3(0,1,1)),h3(i+vec3(1,1,1)),f.x),f.y),f.z);}
float fbm(vec3 p){float a=.5,s=0.;for(int i=0;i<5;i++){s+=a*n3(p);p=p*2.03+7.1;a*=.5;}return s;}`

type Dessin = CanvasRenderingContext2D
function texte(large: number, haut: number, dessiner: (g: Dessin, w: number, h: number) => void): CanvasTexture {
  const toile = document.createElement('canvas')
  toile.width = large
  toile.height = haut
  dessiner(toile.getContext('2d')!, large, haut)
  const t = new CanvasTexture(toile)
  t.colorSpace = SRGBColorSpace
  t.anisotropy = 8
  return t
}
/** Un fond de papier et ses fibres. */
function papier(g: Dessin, w: number, h: number, couleur: string, fibres = 2600) {
  const tirer = hasard(17)
  g.fillStyle = couleur
  g.fillRect(0, 0, w, h)
  g.lineWidth = .8
  for (let i = 0; i < fibres; i++) {
    const x = tirer() * w, y = tirer() * h, a = tirer() * 6
    g.strokeStyle = i % 2 ? 'rgba(90,60,20,.05)' : 'rgba(255,255,255,.10)'
    g.beginPath(); g.moveTo(x, y); g.lineTo(x + Math.cos(a) * 9, y + Math.sin(a) * 9); g.stroke()
  }
}
/** Ecrit `t` sur des lignes de `large` au plus, `lignes` au plus ; rend l'ordonnee qui suit. */
function paragraphe(g: Dessin, t: string, x: number, y: number, large: number, pas: number, lignes: number): number {
  const mots = t.split(/\s+/).filter(Boolean)
  for (let n = 1, l = ''; mots.length > 0; n++, l = '', y += pas) {
    while (mots.length > 0 && (l === '' || g.measureText(`${l} ${mots[0]}`).width <= large)) l = l === '' ? mots.shift()! : `${l} ${mots.shift()!}`
    if (n === lignes && mots.length > 0) { g.fillText(`${l}…`, x, y, large); return y + pas }
    g.fillText(l, x, y, large)
  }
  return y
}

export interface Affaire { numero: string, objet: string }
/** Ce que le recto d'une enveloppe porte. */
export interface Recto { adresse: readonly string[], mode: ModeEnvoi | 'mixte' | null, numerique: boolean, affaire: Affaire }

/** Le recto, en papier blanc satine borde d'un filet gris : l'affaire, l'affranchissement (le cachet « @ » d'un courriel), la
 *  recommandation, l'adresse. `avecAdresse: false` laisse vide la place du nom et de l'adresse, pour un texte pose sur l'enveloppe. */
export function dessinerRecto({ adresse, mode, numerique, affaire }: Recto, { avecAdresse = true }: { avecAdresse?: boolean } = {}): CanvasTexture {
  const t = texte(916, 648, (g, w, h) => {
    const encre = '#2a2118', entete = 'GREFFE DU TRIBUNAL DE COMMERCE', reference = [affaire.numero, affaire.objet].filter(Boolean).join(' · ')
    papier(g, w, h, SATINE, FINES)
    g.strokeStyle = 'rgba(60,60,70,.18)'; g.lineWidth = 3; g.strokeRect(14, 14, w - 28, h - 28)
    g.fillStyle = encre; g.font = `600 25px ${POLICE}`; g.fillText(entete, 44, 62)
    let ecrit = g.measureText(entete).width
    g.fillStyle = '#a5701f'; g.fillRect(44, 78, 130, 5)
    g.font = `400 23px ${POLICE}`; g.fillStyle = encre
    g.fillText(reference, 44, 116, 440)
    ecrit = Math.max(ecrit, Math.min(440, g.measureText(reference).width))
    if (numerique) arobase(g, w); else affranchi(g, w, mode, 44 + ecrit + 18)
    if (mode === 'lr' || mode === 'lrar') {
      g.save(); g.shadowColor = 'rgba(40,25,5,.3)'; g.shadowBlur = 6; g.shadowOffsetY = 2; g.fillStyle = '#fffdf7'; g.fillRect(44, 160, 270, 132); g.restore()
      g.fillStyle = mode === 'lrar' ? '#e2552b' : '#e08a10'; g.fillRect(44, 160, 270, 46)
      g.fillStyle = '#fff'; g.font = `700 31px ${POLICE}`; g.fillText(mode === 'lrar' ? 'LRAR' : 'LR', 58, 195)
      g.fillStyle = '#1c1611'
      for (let x = 58, i = 0; x < 300; i++) { const l = 2 + (i * 7 % 5); g.fillRect(x, 218, l, 60); x += l + 2 + (i * 5 % 4) }
    }
    if (!avecAdresse) return
    g.fillStyle = encre
    adresse.forEach((a, i) => { g.font = `${i ? 400 : 650} ${i ? 33 : 37}px ${POLICE}`; g.fillText(a, 350, 372 + i * 50, w - 380) })
  })
  // Le recto se voit par le dos du plan : la texture est retournee.
  t.wrapS = RepeatWrapping
  t.repeat.x = -1
  return t
}
/** L'empreinte rouge d'une machine a affranchir, en haut a droite : son cadre, son cachet date et sa flamme, qui commence apres
 *  `libre` pour ne pas barrer l'en-tete. Ni prix ni ville : le tarif change chaque annee et le recto ne sait pas quel greffe envoie ;
 *  elle porte le port paye, le produit de l'envoi et la date du jour. */
function affranchi(g: Dessin, w: number, mode: Recto['mode'], libre: number) {
  const k = w / MAQUETTE, x0 = w - 330 * k, c = '#c42a3a', jour = new Date()
  const produit = mode === 'lrar' ? 'RECOMMANDÉ AR' : mode === 'lr' ? 'RECOMMANDÉ' : mode === 'simple' ? 'LETTRE VERTE' : 'LETTRE'
  g.save(); g.translate(x0, 40 * k); g.scale(k, k)
  g.strokeStyle = c; g.fillStyle = c; g.globalAlpha = .88; g.lineWidth = 3.5; g.textAlign = 'center'
  g.strokeRect(160, 0, 136, 118)
  g.font = `700 22px ${POLICE}`; g.fillText('LA POSTE', 228, 30)
  g.font = `800 26px ${POLICE}`; g.fillText('PORT PAYÉ', 228, 70, 124)
  g.font = `600 17px ${POLICE}`; g.fillText(produit, 228, 100, 124)
  g.beginPath(); g.arc(70, 59, 54, 0, TOUR); g.stroke()
  g.font = `600 16px ${POLICE}`; g.fillText('GREFFE', 70, 50)
  g.font = `700 19px ${POLICE}`; g.fillText([jour.getDate(), jour.getMonth() + 1, jour.getFullYear() % 100].map((n) => String(n).padStart(2, '0')).join('.'), 70, 76)
  g.lineWidth = 2.5
  for (let i = 0; i < 4; i++) {
    g.beginPath()
    for (let a = Math.max(0, Math.ceil((libre - x0) / k + 160)); a <= 150; a += 5) g.lineTo(a - 160, 30 + i * 18 + Math.sin(a / 11) * 4)
    g.stroke()
  }
  g.restore()
}
/** Un courriel n'a pas de timbre : un cachet bleu « @ ». */
function arobase(g: Dessin, w: number) {
  const k = w / MAQUETTE, c = '#2c56b8'
  g.save(); g.translate(w - 125 * k, 112 * k); g.scale(k, k)
  g.strokeStyle = c; g.fillStyle = c; g.globalAlpha = .85
  g.lineWidth = 4; g.beginPath(); g.arc(0, 0, 70, 0, TOUR); g.stroke()
  g.lineWidth = 2; g.beginPath(); g.arc(0, 0, 60, 0, TOUR); g.stroke()
  g.textAlign = 'center'; g.textBaseline = 'middle'
  g.font = `300 78px ${POLICE}`; g.fillText('@', 0, -4)
  g.font = `700 15px ${POLICE}`; g.fillText('COURRIEL', 0, 44)
  g.restore()
}

/** Ce qu'une feuille porte : ce que le tableau dit de l'edition. */
export interface Page { titre: string, suite: string, destinataire: string, envoi: string, affaire: Affaire }

/** LA FEUILLE EST UN SCHEMA : son titre, l'affaire, le destinataire et l'envoi sont vrais ; le courrier n'existe pas encore (RIG
 *  l'edite apres l'envoi), son texte est donc une suite de traits gris, jamais des phrases inventees. */
export function dessinerPage({ titre, suite, destinataire, envoi, affaire }: Page): CanvasTexture {
  return texte(742, 1050, (g, w, h) => {
    papier(g, w, h, '#fbf8f1', 900)
    const pli = g.createLinearGradient(0, h / 2 - 26, 0, h / 2 + 26)
    for (const [a, c] of [[0, 'rgba(90,70,40,0)'], [.49, 'rgba(90,70,40,.13)'], [.51, 'rgba(255,255,255,.5)'], [1, 'rgba(255,255,255,0)']] as const) pli.addColorStop(a, c)
    g.fillStyle = pli; g.fillRect(0, h / 2 - 26, w, 52)
    const m = 62, encre = '#231d16', or = '#a5701f', plein = w - 2 * m
    g.fillStyle = encre; g.font = `700 27px ${POLICE}`; g.fillText('GREFFE DU TRIBUNAL', m, 84); g.fillText('DE COMMERCE', m, 116)
    g.fillStyle = or; g.fillRect(m, 134, 96, 5)
    g.fillStyle = encre; g.textAlign = 'right'; g.font = `600 23px ${POLICE}`; g.fillText(affaire.numero ? `Affaire ${affaire.numero}` : '', w - m, 84, 280); g.textAlign = 'left'
    g.font = `700 38px ${SERIF}`
    let y = paragraphe(g, titre, m, 226, plein, 44, 3) - 6
    g.fillStyle = or; g.font = `400 26px ${SERIF}`
    if (suite) y = paragraphe(g, suite, m, y, plein, 33, 2)
    if (affaire.objet && affaire.objet !== suite) y = paragraphe(g, affaire.objet, m, y, plein, 33, 1)
    g.fillStyle = '#6b5c45'; g.font = `400 22px ${POLICE}`; g.fillText('À', m, y + 34)
    g.fillStyle = encre; g.font = `600 25px ${POLICE}`
    y = Math.max(paragraphe(g, destinataire, m + 34, y + 34, plein - 34, 32, 2), 470) + 22
    traits(g, titre, m, y, plein, h - 150)
    g.fillStyle = 'rgba(60,40,10,.22)'; g.fillRect(m, h - 108, plein, 1.5)
    g.fillStyle = '#6b5c45'; g.font = `400 22px ${POLICE}`; g.fillText(envoi, m, h - 68, plein)
  })
}
/** Le corps en traits : deux colonnes pour une annonce, un tableau pour une facture ou un registre, des paragraphes sinon. */
function traits(g: Dessin, titre: string, x: number, y: number, large: number, bas: number) {
  const tirer = hasard([...titre].reduce((n, c) => (n * 31 + c.charCodeAt(0)) % 2147483646, 7) + 1)
  g.fillStyle = 'rgba(70,56,34,.17)'
  const ligne = (x0: number, l: number, yy: number, e = 11) => { g.beginPath(); g.roundRect(x0, yy, l, e, e / 2); g.fill() }
  if (/facture|rcs|registre/i.test(titre)) {
    for (let yy = y; yy < bas - 20; yy += 54) { ligne(x, large * (.2 + .12 * tirer()), yy); ligne(x + large * .42, large * (.25 + .28 * tirer()), yy); g.fillRect(x, yy + 30, large, 1.5) }
    return
  }
  const colonnes = /bodacc|jal|duplicata/i.test(titre) ? 2 : 1, l = (large - (colonnes - 1) * 34) / colonnes
  for (let c = 0; c < colonnes; c++) for (let yy = y, n = 0; yy < bas - 14; yy += 30, n++) {
    const fin = n % 5 === 4
    ligne(x + c * (l + 34), l * (fin ? .35 + .3 * tirer() : .94 + .06 * tirer()), yy)
    if (fin) yy += 18
  }
}

/* ---------- l'enveloppe ---------- */

type Forme = BufferGeometry
interface Moules { poche: Forme, rabat: Forme, dos: Forme, cire: Forme, matieres: { poche: MeshStandardMaterial, doublure: MeshStandardMaterial, rabat: MeshStandardMaterial, doublureRabat: MeshStandardMaterial }, creux: Texture }
/** Ce que toutes les enveloppes d'une scene partagent : la poche et le rabat en papier blanc satine, la doublure grise lignee. */
export function creerMoules(): Moules {
  const poche = texte(916, 648, (g, w, h) => {
    papier(g, w, h, SATINE, FINES)
    // Le V de la poche : une ombre douce, le pli, un fil de lumiere.
    const d = g.createLinearGradient(0, h * .3, 0, h); d.addColorStop(0, 'rgba(80,50,15,.16)'); d.addColorStop(.5, 'rgba(80,50,15,0)'); g.fillStyle = d; g.fillRect(0, 0, w, h)
    for (const [c, l, o] of [['rgba(80,50,15,.13)', 12, 5], ['rgba(80,50,15,.34)', 2.5, 0], ['rgba(255,255,255,.55)', 2.5, -4]] as const) {
      g.strokeStyle = c; g.lineWidth = l; g.beginPath(); g.moveTo(0, h + o); g.quadraticCurveTo(w * .43, h * .56 + o, w / 2, h * .56 + o); g.quadraticCurveTo(w * .57, h * .56 + o, w, h + o); g.stroke()
    }
  })
  const doublure = texte(916, 648, (g, w, h) => {
    papier(g, w, h, '#e7e5e0'); g.fillStyle = 'rgba(60,60,70,.09)'
    for (let y = 0; y < h; y += 7) g.fillRect(0, y, w, 2)
  })
  const rabat = texte(916, 648, (g, w, h) => {
    papier(g, w, h, SATINE, FINES)
    const d = g.createLinearGradient(0, 0, 0, h); d.addColorStop(0, 'rgba(255,255,255,.32)'); d.addColorStop(.7, 'rgba(110,75,25,.12)'); g.fillStyle = d; g.fillRect(0, 0, w, h)
  })
  // Le relief du cachet : son cercle et « RIG », en creux dans la cire.
  const creux = texte(256, 256, (g) => {
    g.fillStyle = '#777'; g.fillRect(0, 0, 256, 256); g.strokeStyle = '#fff'; g.lineWidth = 9; g.beginPath(); g.arc(128, 128, 88, 0, 7); g.stroke()
    g.fillStyle = '#fff'; g.font = `700 74px ${SERIF}`; g.textAlign = 'center'; g.textBaseline = 'middle'; g.fillText('RIG', 128, 134)
  })
  creux.repeat.set(2, 2); creux.offset.set(.5, .5); creux.colorSpace = NoColorSpace
  const poser = (forme: Forme, dy = 0) => {
    const p = forme.getAttribute('position'), v = forme.getAttribute('uv')
    for (let i = 0; i < p.count; i++) v.setXY(i, (p.getX(i) + LARGE / 2) / LARGE, (p.getY(i) + HAUT / 2 + dy) / HAUT)
    return forme
  }
  const s = new Shape(); s.moveTo(-LARGE / 2, -HAUT / 2); s.lineTo(LARGE / 2, -HAUT / 2); s.lineTo(LARGE / 2, HAUT / 2); s.quadraticCurveTo(.22, -.06, 0, -.06); s.quadraticCurveTo(-.22, -.06, -LARGE / 2, HAUT / 2)
  const r = new Shape(); r.moveTo(-LARGE / 2, 0); r.lineTo(LARGE / 2, 0); r.quadraticCurveTo(.26, -1.03, 0, -1.03); r.quadraticCurveTo(-.26, -1.03, -LARGE / 2, 0)
  const c = new Shape()
  for (let i = 0; i <= 60; i++) {
    const a = i / 60 * TOUR, q = .2 + .014 * Math.sin(a * 3 + 1) + .009 * Math.sin(a * 7) + .006 * Math.sin(a * 11 + 2), x = q * Math.cos(a), y = q * Math.sin(a)
    if (i) c.lineTo(x, y); else c.moveTo(x, y)
  }
  const mat = (map: Texture, o: object = {}) => new MeshStandardMaterial({ map, roughness: .86, ...o })
  return {
    poche: poser(new ShapeGeometry(s, 16)), rabat: poser(new ShapeGeometry(r, 16), HAUT / 2), dos: new PlaneGeometry(LARGE, HAUT),
    cire: new ExtrudeGeometry(c, { depth: .016, bevelEnabled: true, bevelThickness: .022, bevelSize: .02, bevelSegments: 5 }),
    matieres: { poche: mat(poche, { side: DoubleSide }), doublure: mat(doublure), rabat: mat(rabat), doublureRabat: mat(doublure, { side: BackSide }) },
    creux,
  }
}

const CIRE = { corps: '#a3161f', ombre: '#3a0305' }
/** Une enveloppe vue du dos ; son recto est derriere. `pivot` porte le rabat et la cire. Lettre ou courriel, c'est le meme papier et
 *  la meme cire : le troisieme argument (le courriel, autrefois de verre bleu) n'y change plus rien. */
export function creerEnveloppe(moules: Moules, recto: Texture, _courriel?: boolean) {
  const { matieres: m } = moules, groupe = new Group(), corps = new Group(), pivot = new Group()
  const piece = (forme: Forme, matiere: MeshStandardMaterial, z: number) => {
    const o = new Mesh(forme, matiere)
    o.castShadow = o.receiveShadow = true
    o.position.z = z
    return o
  }
  const face = new MeshStandardMaterial({ map: recto, roughness: .86, side: BackSide })
  corps.add(piece(moules.dos, face, -.012), piece(moules.dos, m.doublure, -.01), piece(moules.poche, m.poche, .034), pivot)
  pivot.add(piece(moules.rabat, m.rabat, 0), piece(moules.rabat, m.doublureRabat, -.003))
  const froide = lin(CIRE.ombre), cire = new Mesh(moules.cire, new MeshStandardMaterial({ color: lin(CIRE.corps), emissive: froide.clone(), roughness: .28, metalness: .08, bumpMap: moules.creux, bumpScale: 2.2 }))
  cire.position.set(0, -.93, .004)
  cire.castShadow = true
  pivot.add(cire)
  pivot.position.y = HAUT / 2
  groupe.add(corps)
  return { groupe, corps, pivot, cire, face, froide }
}

/* ---------- la feuille : deux moities et leur pliure ---------- */

const moitie = (y0: number, y1: number) => {
  const g = new PlaneGeometry(FEUILLE.large, FEUILLE.haut / 2, 14, 1)
  g.translate(0, (y0 + y1) / 2, 0)
  const p = g.getAttribute('position'), v = g.getAttribute('uv')
  for (let i = 0; i < p.count; i++) v.setY(i, (p.getY(i) + FEUILLE.haut / 2) / FEUILLE.haut)
  return g
}
const MOITIES = { haut: moitie(0, FEUILLE.haut / 2), bas: moitie(-FEUILLE.haut / 2, 0) }
export function creerFeuille(carte: Texture) {
  const courbe = { value: 0 }, blanc = lin('#ffffff')
  const souple = (m: MeshStandardMaterial) => {
    m.onBeforeCompile = (s) => {
      s.uniforms.courbe = courbe
      s.vertexShader = 'uniform float courbe;\n' + s.vertexShader
        .replace('#include <begin_vertex>', '#include <begin_vertex>\ntransformed.z+=courbe*(position.x*position.x-.35);')
        .replace('#include <beginnormal_vertex>', '#include <beginnormal_vertex>\nobjectNormal=normalize(objectNormal+vec3(-2.*courbe*position.x,0.,0.));')
    }
    return m
  }
  const face = souple(new MeshStandardMaterial({ map: carte, roughness: .9, emissive: blanc, emissiveMap: carte, emissiveIntensity: .16 }))
  const dos = souple(new MeshStandardMaterial({ color: lin('#efe9dc'), roughness: .95, side: BackSide }))
  const groupe = new Group(), charniere = new Group()
  for (const [forme, parent] of [[MOITIES.bas, groupe], [MOITIES.haut, charniere]] as const) for (const m of [face, dos]) {
    const o = new Mesh(forme, m)
    o.castShadow = o.receiveShadow = true
    parent.add(o)
  }
  charniere.position.z = .004
  groupe.add(charniere)
  return { groupe, charniere, courbe, face, dos }
}

/* ---------- le sceau du greffe : semelle et virole de laiton, manche de bois verni ---------- */

/** Des reflets pour le laiton : une petite piece eclairee, photographiee une fois. */
function reflets(rendu: WebGLRenderer): Texture {
  const s = new Scene()
  s.background = lin('#0d0b10')
  for (const [x, y, z, l, h, c, k] of [[-6, 5, 4, 3, 7, '#ffe2b0', 9], [6, 6, 2, 2, 8, '#fff6e4', 12], [0, 9, 0, 8, 3, '#ffd9a0', 7], [0, -7, 3, 12, 3, '#5a3414', 2], [-7, 0, -5, 2, 9, '#4a6cb0', 3]] as const) {
    const m = new Mesh(plan, new MeshBasicMaterial({ color: lin(c).multiplyScalar(k), side: DoubleSide }))
    m.position.set(x, y, z)
    m.scale.set(l, h, 1)
    m.lookAt(0, 0, 0)
    s.add(m)
  }
  const p = new PMREMGenerator(rendu), t = p.fromScene(s, .015).texture
  p.dispose()
  return t
}
export function creerSceau() {
  const groupe = new Group()
  const laiton = new MeshStandardMaterial({ color: lin('#e2a94e'), metalness: 1, roughness: .22, envMapIntensity: 1.25 })
  const bois = new MeshPhysicalMaterial({ color: lin('#4a160d'), roughness: .42, clearcoat: 1, clearcoatRoughness: .12, envMapIntensity: .9 })
  const tourner = (matiere: MeshStandardMaterial, profil: [number, number][]) => {
    const points = new CatmullRomCurve3(profil.map(([a, b]) => new Vector3(a, b, 0)), false, 'catmullrom', .12).getPoints(60).map((v) => new Vector2(Math.max(0, v.x), v.y))
    const o = new Mesh(new LatheGeometry(points, 72), matiere)
    o.castShadow = true
    groupe.add(o)
  }
  tourner(laiton, [[0, 0], [.205, 0], [.24, .025], [.24, .085], [.2, .11], [.135, .15], [.095, .22], [.095, .3], [.135, .33], [.14, .36], [.135, .39], [.1, .41]])
  tourner(bois, [[.1, .41], [.1, .46], [.135, .55], [.175, .68], [.19, .8], [.18, .93], [.14, 1.06], [.105, 1.14], [.1, 1.17]])
  tourner(laiton, [[.1, 1.17], [.135, 1.19], [.135, 1.23], [.095, 1.26], [.13, 1.33], [.125, 1.4], [.07, 1.46], [0, 1.475]])
  return Object.assign(groupe, {
    /** Au depart, puis quand la carte graphique a redemarre et tout oublie. */
    refleter(rendu: WebGLRenderer) {
      laiton.envMap?.dispose()
      laiton.envMap = bois.envMap = reflets(rendu)
      laiton.needsUpdate = bois.needsUpdate = true
    },
  })
}

/* ---------- la lumiere et la poussiere ---------- */

export function creerHalo(couleur: string, durete = 2.2): Sprite {
  const toile = document.createElement('canvas')
  toile.width = toile.height = 128
  const g = toile.getContext('2d')!, image = g.createImageData(128, 128)
  for (let y = 0; y < 128; y++) for (let x = 0; x < 128; x++) {
    const i = (y * 128 + x) * 4
    image.data.fill(255, i, i + 3)
    image.data[i + 3] = 255 * Math.max(0, 1 - Math.hypot(x - 63.5, y - 63.5) / 63.5) ** durete
  }
  g.putImageData(image, 0, 0)
  const s = new Sprite(new SpriteMaterial({ map: new CanvasTexture(toile), color: lin(couleur), opacity: 0, ...ajoutee }))
  s.renderOrder = -2
  return s
}
export function creerFaisceau() {
  const matiere = new ShaderMaterial({
    uniforms: { t: { value: 0 } }, side: DoubleSide, ...ajoutee,
    vertexShader: 'varying vec2 p;varying vec3 n,v;void main(){p=uv;n=normalize(normalMatrix*normal);vec4 w=modelViewMatrix*vec4(position,1.);v=normalize(-w.xyz);gl_Position=projectionMatrix*w;}',
    fragmentShader: `uniform float t;varying vec2 p;varying vec3 n,v;${BRUIT}void main(){float a=pow(abs(dot(n,v)),2.2)*pow(p.y,1.5)*.26*(.75+.5*fbm(vec3(p*vec2(9.,3.),t*.12)));gl_FragColor=vec4(1.,.82,.5,a);}`,
  })
  return Object.assign(new Mesh(new ConeGeometry(21, 62, 64, 1, true), matiere), { avancer(t: number) { matiere.uniforms.t!.value = t } })
}
/** La poussiere d'or du faisceau, eclats et trainees : des points qui vivent une seconde, et l'onde du coup de sceau. */
export function creerPoussiere() {
  const N = 420, g = new BufferGeometry(), places = new Float32Array(N * 3).fill(9999), vies = new Float32Array(N), tons = new Float32Array(N * 3), tailles = new Float32Array(N), elans = new Float32Array(N * 3)
  for (const [nom, tableau, pas] of [['position', places, 3], ['vie', vies, 1], ['ton', tons, 3], ['taille', tailles, 1]] as const) g.setAttribute(nom, new BufferAttribute(tableau, pas))
  const matiere = new ShaderMaterial({
    uniforms: { e: { value: 1 } }, ...ajoutee,
    vertexShader: `attribute float vie,taille;attribute vec3 ton;uniform float e;varying vec4 c;void main(){vec4 w=modelViewMatrix*vec4(position,1.);c=vec4(ton,vie*vie);gl_PointSize=taille*vie*e*${DISTANCE.toFixed(1)}/-w.z;gl_Position=projectionMatrix*w;}`,
    fragmentShader: 'varying vec4 c;void main(){float a=pow(max(0.,1.-length(gl_PointCoord-.5)*2.),2.2);gl_FragColor=vec4(mix(c.rgb,vec3(1.),a*a*.5),a*c.a*.5);}',
  })
  const points = new Points(g, matiere), onde = new Mesh(new RingGeometry(.94, 1, 80), new MeshBasicMaterial({ opacity: 0, depthTest: false, side: DoubleSide, ...ajoutee }))
  points.frustumCulled = false
  let i = 0, age = 9, portee = 1
  const semer = (p: Vector3, c: Color, taille: number, elan: [number, number, number], ecart: number) => {
    places.set([p.x + (Math.random() - .5) * ecart, p.y + (Math.random() - .5) * ecart, p.z + (Math.random() - .5) * ecart], i * 3)
    tons.set([c.r, c.g, c.b], i * 3)
    elans.set(elan, i * 3)
    vies[i] = 1
    tailles[i] = taille * (.5 + Math.random() * .6)
    i = (i + 1) % N
  }
  return {
    objets: [points, onde],
    trainer(p: Vector3, c: Color, r: number) { for (let j = 0; j < 2; j++) semer(p, c, r, [0, 0, 0], r * .6) },
    eclater(p: Vector3, c: Color, nombre: number, force: number) {
      for (let j = 0; j < nombre; j++) { const a = Math.random() * TOUR, f = force * (.3 + Math.random()); semer(p, c, .5 + Math.random() * .9, [f * Math.cos(a), f * Math.sin(a) + 3, 5 * Math.random()], .4) }
    },
    onduler(p: Vector3, q: Quaternion, c: Color, r: number) { onde.position.copy(p); onde.quaternion.copy(q); onde.material.color.copy(c); portee = r; age = 0 },
    ajuster(e: number) { matiere.uniforms.e!.value = e * 1.5 },
    avancer(dt: number) {
      for (let j = 0; j < N; j++) if (vies[j]! > 0) {
        vies[j] = Math.max(0, vies[j]! - dt * .95)
        for (let a = j * 3; a < j * 3 + 3; a++) { places[a] = places[a]! + elans[a]! * dt; elans[a] = elans[a]! * (1 - 2.2 * dt) }
      }
      for (const nom of ['position', 'vie', 'ton', 'taille']) g.getAttribute(nom).needsUpdate = true
      age += dt
      const e = Math.min(1, age / .8)
      onde.material.opacity = .8 * (1 - e) ** 2
      onde.scale.setScalar(portee * (1 + 1.6 * (1 - (1 - e) ** 3)))
    },
  }
}
/** La poussiere d'or immobile, qui scintille dans la piece. */
export function creerEtincelles(nombre: number) {
  const g = new BufferGeometry(), places: number[] = [], tons: number[] = [], tailles: number[] = [], tirer = hasard(41), teintes = [brut('#ffe2b0'), brut('#ffcf87')]
  for (let i = 0; i < nombre; i++) {
    places.push((tirer() - .5) * 120, (tirer() - .5) * 66, -10 - tirer() * 60)
    tons.push(...teintes[i % 2]!.toArray())
    tailles.push(tirer() ** 5 * 3 + .9)
  }
  for (const [nom, valeurs, pas] of [['position', places, 3], ['ton', tons, 3], ['taille', tailles, 1]] as const) g.setAttribute(nom, new Float32BufferAttribute(valeurs, pas))
  const matiere = new ShaderMaterial({
    uniforms: { t: { value: 0 }, e: { value: 1 } }, ...ajoutee,
    vertexShader: 'attribute vec3 ton;attribute float taille;uniform float t,e;varying vec4 c;void main(){vec4 w=modelViewMatrix*vec4(position,1.);c=vec4(ton,.6+.4*sin(t*(.6+taille*.3)+position.x*9.));gl_PointSize=taille*e;gl_Position=projectionMatrix*w;}',
    fragmentShader: 'varying vec4 c;void main(){gl_FragColor=vec4(c.rgb,c.a*smoothstep(1.,.15,length(gl_PointCoord-.5)*2.));}',
  })
  const points = Object.assign(new Points(g, matiere), {
    avancer(t: number) { matiere.uniforms.t!.value = t },
    ajuster(e: number) { matiere.uniforms.e!.value = e },
  })
  points.frustumCulled = false
  return points
}
/** Le fond, peint une fois par taille de panneau : la lumiere tombe sur `x`. `taille` en unites, l'origine au coin du cadre. */
export function creerFond() {
  const cible = new WebGLRenderTarget(2, 2, { depthBuffer: false })
  const peint = new ShaderMaterial({
    uniforms: { taille: { value: new Vector2(1, 1) }, x: { value: 0 } }, depthTest: false,
    vertexShader: 'varying vec2 p;void main(){p=uv;gl_Position=vec4(position.xy*2.,0.,1.);}',
    fragmentShader: `varying vec2 p;uniform vec2 taille;uniform float x;${BRUIT}
void main(){vec2 q=(vec2(p.x,1.-p.y)-.5)*taille+vec2(${(CADRE.large / 2).toFixed(1)},${(CADRE.haut / 2).toFixed(1)});float r=length((q-vec2(x,3.))/vec2(34.,44.));vec3 c=mix(vec3(.235,.17,.105),vec3(.026,.024,.034),smoothstep(0.,.9,r));
float n=fbm(vec3(q*.05,7.));c+=vec3(.42,.25,.09)*pow(n,3.)*smoothstep(1.2,.1,r)*1.2;c*=1.-.35*smoothstep(34.,45.,q.y);gl_FragColor=vec4(c+(h3(vec3(p*913.7,1.))-.5)/190.,1.);}`,
  })
  const pose = new ShaderMaterial({
    uniforms: { c: { value: cible.texture } }, depthTest: false, depthWrite: false,
    vertexShader: 'varying vec2 p;void main(){p=uv;gl_Position=vec4(position.xy*2.,1.,1.);}', fragmentShader: 'uniform sampler2D c;varying vec2 p;void main(){gl_FragColor=texture2D(c,p);}',
  })
  const toile = new Mesh(plan, pose)
  toile.frustumCulled = false
  toile.renderOrder = -10
  return Object.assign(toile, {
    peindre(rendu: WebGLRenderer, large: number, haut: number, taille: [number, number], x: number) {
      const e = Math.min(1, 1600 / large)
      cible.setSize(Math.round(large * e), Math.round(haut * e))
      peint.uniforms.taille!.value.set(...taille)
      peint.uniforms.x!.value = x
      rendu.setRenderTarget(cible)
      rendu.render(new Scene().add(new Mesh(plan, peint)), new OrthographicCamera(-.5, .5, .5, -.5, 0, 1))
      rendu.setRenderTarget(null)
    },
    liberer() { cible.dispose(); peint.dispose(); pose.dispose() },
  })
}
