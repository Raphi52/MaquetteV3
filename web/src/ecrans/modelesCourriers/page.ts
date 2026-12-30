// LA FEUILLE D'UN COURRIER : la mise en page d'un modele Word, la MEME a l'ecran, dans l'essai et a l'impression (demande du 21/12/2026, conv-3050 : « ce que
// j'ai a l'ecran doit ressembler exactement a ce qui va sortir de l'imprimante »). Une seule fonction, mettreEnPage, dessine la feuille ou l'agent ecrit et
// celle qui s'imprime ; l'impression passe par le moteur de la page (Pont/EcranModelesCourriers.cs), jamais par Word.
//
// Le navigateur lit le modele presque comme Word ; ce fichier refait le reste, que Word n'ecrit que pour lui-meme :
//  - la page (@page WordSection1 : format, marges, place de l'en-tete et du pied, premiere page differente) et ses en-tetes (div id=fh1, h1, f1… de
//    header.html) ; un en-tete plus haut que la marge du haut pousse le texte, comme dans Word ;
//  - les TABULATIONS : « mso-tab-count » et les taquets « tab-stops:right 411.1pt », a gauche, au centre, a droite, avec points de conduite ;
//  - les ZONES DE TEXTE flottantes (la fenetre d'adresse, les references), que Word n'ecrit qu'en VML, dans un commentaire ;
//  - l'INTERLIGNE : Word donne a une ligne la hauteur de la police de son texte, sans l'arrondir ; le navigateur, au moins celle du paragraphe et de chaque
//    balise autour, au pixel entier (une demi-ligne perdue par page). Et « line-height:150% » y vaut une fois et demie la ligne naturelle, pas le corps ;
//  - le GRAS ITALIQUE de Garamond, l'en-tete du greffe (preparerPolices) ;
//  - les COLONNES d'une section (mso-columns) : les articles de loi au bas d'une notification ;
//  - les TABLEAUX : Word aligne le TEXTE de la premiere cellule sur la marge, pas son bord ;
//  - la COUPE DES PAGES : un paragraphe (ou une ligne de tableau) qui passe la marge du bas commence la page suivante, sous son en-tete. ECART NOMME :
//    Word coupe un paragraphe entre deux lignes, ici il passe en entier.
//
// Rien ne touche au texte du modele : les reglages passent par des regles CSS posees a cote (attributs data-rv-*), les elements ajoutes par data-rv-ajout ;
// modele.ts ne les ecrit jamais. Un style de Word ne se modifie pas par element.style : le navigateur en jetterait les proprietes « mso- ».

export interface Geometrie {
  /** En points (1/72 de pouce). */
  largeur: number
  hauteur: number
  haut: number
  droite: number
  bas: number
  gauche: number
  entete: number
  pied: number
  /** Les identifiants des en-tetes et pieds dans header.html : premiere page, pages suivantes. */
  premier: { entete?: string; pied?: string }
  suite: { entete?: string; pied?: string }
  /** L'ecart des taquets par defaut (tab-interval). */
  taquet: number
}

/** Les sections de Word a plusieurs colonnes (« @page WordSection2 {mso-columns:2 not-even 209.1pt 35.4pt 209.1pt} ») : leur classe, leur nombre, l'ecart. */
export function lireColonnes(styles: string): { classe: string; nombre: number; ecart: number }[] {
  return Array.from(styles.matchAll(/@page\s+((?:Word)?Section\d+)\s*\{([^}]*)\}/gi)).flatMap((m) => {
    const mots = (declarations(m[2]!).get('mso-columns') ?? '').toLowerCase().split(/\s+/)
    const nombre = Number(mots[0])
    const mesures = mots.slice(1).map(points).filter((v): v is number => v !== null)
    return nombre > 1 ? [{ classe: m[1]!, nombre, ecart: (mots.includes('not-even') ? mesures[1] : mesures[0]) ?? 35.4 }] : []
  })
}

const Unites: Record<string, number> = { pt: 1, cm: 72 / 2.54, mm: 72 / 25.4, in: 72, px: 0.75, pc: 12 }

/** Une longueur CSS en points ; null si ce n'en est pas une. */
export function points(texte: string | undefined): number | null {
  const m = /^\s*(-?[\d.]+)(pt|cm|mm|in|px|pc)?\s*$/i.exec(texte ?? '')
  if (!m) return null
  const v = Number(m[1])
  return Number.isFinite(v) ? v * (m[2] ? Unites[m[2].toLowerCase()]! : 1) : null
}

/** Les declarations d'un style (« a:b;c:d »), noms en minuscules. */
export function declarations(style: string): Map<string, string> {
  const d = new Map<string, string>()
  for (const p of style.split(';')) {
    const i = p.indexOf(':')
    if (i > 0) d.set(p.slice(0, i).trim().toLowerCase(), p.slice(i + 1).trim())
  }
  return d
}

const A4 = { largeur: 595.3, hauteur: 841.9 }

/** La page du modele : celle de sa premiere section. */
export function lireGeometrie(styles: string): Geometrie {
  const propres = styles.replace(/\/\*[\s\S]*?\*\//g, '')
  const d = declarations(/@page\s+(?:Word)?Section1\s*\{([^}]*)\}/i.exec(propres)?.[1] ?? /@page\s*\{([^}]*)\}/i.exec(propres)?.[1] ?? '')
  const taille = (d.get('size') ?? '').split(/\s+/).map(points)
  const marges = (d.get('margin') ?? '').split(/\s+/).map(points).filter((v): v is number => v !== null)
  const [h = 70.85, dr = h, b = h, g = dr] = marges
  const id = (cle: string) => /\)\s*([\w-]+)\s*$/.exec(d.get(cle) ?? '')?.[1]
  const suite = { ...(id('mso-header') ? { entete: id('mso-header')! } : {}), ...(id('mso-footer') ? { pied: id('mso-footer')! } : {}) }
  const premiere = /^\s*yes/i.test(d.get('mso-title-page') ?? '')
  const premier = !premiere ? suite : {
    ...(id('mso-first-header') ? { entete: id('mso-first-header')! } : {}), ...(id('mso-first-footer') ? { pied: id('mso-first-footer')! } : {}),
  }
  return {
    largeur: taille[0] ?? A4.largeur, hauteur: taille[1] ?? A4.hauteur, haut: h, droite: dr, bas: b, gauche: g,
    entete: points(d.get('mso-header-margin')) ?? 35.4, pied: points(d.get('mso-footer-margin')) ?? 35.4, premier, suite, taquet: 35.4,
  }
}

/** Les regles CSS du modele que le navigateur applique : ses styles sans les commentaires ni les « @ » de Word (page, listes, polices). Un nom de
 *  classe de Word peut porter un point protege ; il passe tel quel. */
export function reglesDuModele(styles: string): string {
  let css = styles.replace(/\/\*[\s\S]*?\*\//g, '')
  css = css.replace(/@(?:page|list|font-face)\b[^{]*\{[^}]*\}/gi, '')
  // La page nommee de Word (div.WordSection1 {page:…}) couperait l'impression autrement que mettreEnPage.
  return css.replace(/(^|[;{\s])page\s*:[^;}]*/gi, '$1')
}

/** Les declarations de Word par classe de paragraphe (« p.MsoHeader {tab-stops:center 8.0cm right 16.0cm; …} »), pour ce que le navigateur ne lit pas. */
export function stylesDesClasses(styles: string): Map<string, Map<string, string>> {
  const t = new Map<string, Map<string, string>>()
  for (const m of styles.replace(/\/\*[\s\S]*?\*\//g, '').matchAll(/([^{}]+)\{([^}]*)\}/g)) {
    for (const c of m[1]!.matchAll(/\bp\.([\w\\-]+)/g)) t.set(c[1]!, new Map([...(t.get(c[1]!) ?? []), ...declarations(m[2]!)]))
  }
  return t
}

export interface Taquet { position: number; sens: 'gauche' | 'centre' | 'droite'; conduite: boolean }

/** « 63.8pt right dotted 411.1pt » : les taquets, de gauche a droite. Un sens vaut jusqu'au suivant (« center 4.0cm 382.75pt » : deux taquets centres). */
export function lireTaquets(texte: string): Taquet[] {
  const taquets: Taquet[] = []
  let sens: Taquet['sens'] = 'gauche'
  let conduite = false
  for (const mot of texte.toLowerCase().split(/\s+/)) {
    const p = points(mot)
    if (p !== null && /[a-z]/.test(mot)) {
      taquets.push({ position: p, sens, conduite })
      conduite = false
    } else if (mot === 'center') sens = 'centre'
    else if (mot === 'right' || mot === 'decimal') sens = 'droite'
    else if (mot === 'left' || mot === 'list') sens = 'gauche'
    else if (/^(dotted|dashed|hyphen|underscore|lined|middot)$/.test(mot)) conduite = true
  }
  return taquets.sort((a, b) => a.position - b.position)
}

// ------------------------------------------------------------------ les zones de texte de Word (VML)

export interface Zone {
  /** Posee sur la page ; sinon une image dans la ligne. */
  flottante: boolean
  image: boolean
  source: string
  x: number; y: number; largeur: number; hauteur: number; surPageX: boolean; surMargeX: boolean; surPageY: boolean; surMargeY: boolean
  marges: [number, number, number, number]; trait: boolean; html: string
  /** Son texte n'est pas dans le dessin mais juste apres, dans la lettre (« <div v:shape=…> ») : les Word recents l'ecrivent ainsi. */
  texteApres: boolean
  /** Le texte de la lettre la contourne (habillage « carre ») ou passe dessous (« haut et bas ») ; sinon elle est posee devant. */
  habillage: 'carre' | 'dessous' | null; ecarts: { bas: number; cote: number } }

const Forme = /<v:(shape|rect|roundrect)\b((?:[^>"']|"[^"]*"|'[^']*')*)>([\s\S]*?)<\/v:\1>/gi
const attributDe = (s: string, nom: string) => {
  const m = new RegExp(`(?:^|\\s)${nom}\\s*=\\s*(?:"([^"]*)"|'([^']*)')`, 'i').exec(s)
  return m ? (m[1] ?? m[2] ?? '') : null
}

/** Les zones de texte et les images d'un dessin de Word (« <!--[if gte vml 1]>…<![endif]--> »). */
export function lireZones(commentaire: string): Zone[] {
  if (!/^\[if [^\]]*vml/i.test(commentaire)) return []
  const zones: Zone[] = []
  for (const m of commentaire.matchAll(Forme)) {
    // Une zone de texte (forme 202) peut ne rien dire de son texte, pas meme une balise vide : il est juste apres, lui aussi.
    const muette = !/<v:(textbox|imagedata)\b/i.test(m[3]!) && /_x0000_t202$/.test(attributDe(m[2]!, 'type') ?? '') ? ['', '', ''] : null
    const vide = /<v:textbox\b((?:[^>"']|"[^"]*"|'[^']*')*)\/>()/i.exec(m[3]!) ?? muette
    const boite = vide ?? /<v:textbox\b((?:[^>"']|"[^"]*"|'[^']*')*)>([\s\S]*?)<\/v:textbox>/i.exec(m[3]!)
    const image = boite ? null : attributDe(/<v:imagedata\b((?:[^>"']|"[^"]*"|'[^']*')*)>/i.exec(m[3]!)?.[1] ?? '', 'src')
    if (!boite && !image) continue
    const d = declarations((attributDe(m[2]!, 'style') ?? '').replace(/\s+/g, ' '))
    const v = (cle: string) => points(d.get(cle)) ?? 0
    const [g = 7.2, h = 3.6, dr = 7.2, b = 3.6] = boite ? (attributDe(boite[1]!, 'inset') ?? '').split(',').map((x) => points(x) ?? undefined) : [0, 0, 0, 0]
    const relX = d.get('mso-position-horizontal-relative') ?? 'text'
    const relY = d.get('mso-position-vertical-relative') ?? 'text'
    zones.push({
      flottante: d.get('position') === 'absolute', image: image !== null, source: image ?? '',
      x: v('margin-left') || v('left'), y: v('margin-top') || v('top'), largeur: v('width'), hauteur: v('height'),
      surPageX: relX === 'page', surMargeX: relX !== 'page', surPageY: relY === 'page', surMargeY: relY === 'margin',
      marges: [h, dr, b, g], trait: boite !== null && !/^(f|false)$/i.test(attributDe(m[2]!, 'stroked') ?? 't'),
      // Word enveloppe le texte d'un tableau pour les autres logiciels (« <![if !mso]><table>…<![endif]> ») : seul le div compte.
      html: boite ? boite[2]!.replace(/<!\[if !mso\]>[\s\S]*?<!\[endif\]>/gi, '') : `<img src="${image}" style="width:100%;height:100%">`,
      texteApres: vide !== null,
      habillage: ((t) => (/^(square|tight|through)$/i.test(t) ? 'carre' as const : /^topAndBottom$/i.test(t) ? 'dessous' as const : null))(
        attributDe(/<w:wrap\b([^>]*)>/i.exec(m[3]!)?.[1] ?? '', 'type') ?? ''),
      ecarts: { bas: v('mso-wrap-distance-bottom'), cote: v('mso-wrap-distance-right') || 9 },
    })
  }
  return zones
}

// ------------------------------------------------------------------ la feuille

/** Les regles de la feuille elle-meme, apres celles du modele. Le papier est blanc et l'encre noire dans tous les themes : c'est du papier. */
const Css = `
.rv-lettre { position: relative; box-sizing: border-box; overflow: hidden; background: #fff; color: #000; color-scheme: light; font-family: "Times New Roman", Times, serif;
  font-size: 10pt; line-height: normal; text-align: left; letter-spacing: normal; word-spacing: normal; text-transform: none; font-weight: normal;
  font-style: normal; white-space: normal; font-variant-ligatures: none; font-kerning: none; -webkit-print-color-adjust: exact; print-color-adjust: exact; }
.rv-lettre * { page: auto !important; break-before: auto !important; break-after: auto !important; break-inside: auto !important; }
.rv-corps { box-sizing: border-box; position: relative; outline: none; overflow-wrap: break-word; }
.rv-marge { position: absolute; box-sizing: border-box; }
.rv-lettre p { overflow-wrap: break-word; }
.rv-lettre ul, .rv-lettre ol { margin: 0; padding-left: 36pt; }
.rv-lettre img { max-width: none; }
.rv-lettre :is(td, th) { box-sizing: border-box; }
.rv-lettre [data-rv-absent], .rv-lettre br[style*="mso-ignore:vglayout"], .rv-lettre br[style*="section-break"] { display: none !important; }
.rv-lettre [data-rv-tour] { display: contents !important; }
.rv-lettre [data-rv-tour] > :not([data-rv-tour], [data-rv-z]) { display: none !important; }
.rv-repere { display: none; }
.rv-lettre [data-rv-n], .rv-lettre [data-rv-n] * { line-height: 0 !important; }
.rv-lettre sup, .rv-lettre sub { font-size: 65%; }
.rv-zone { position: absolute; box-sizing: border-box; overflow: hidden; }
.rv-lettre [data-rv-t] { display: inline-block !important; position: relative; width: 0; height: 0; font-size: 0 !important; letter-spacing: 0 !important; word-spacing: 0 !important;
  white-space: nowrap; }
.rv-lettre [data-rv-t]::before { position: absolute; bottom: 0; overflow: hidden; line-height: 1; margin-bottom: -.2em; letter-spacing: 0; text-align: left; }
.rv-lettre [data-rv-trait="sans"] { text-decoration: none !important; }
.rv-lettre [data-rv-trait="avec"] { text-decoration: underline; }
.rv-lettre [data-rv-case] { position: relative; visibility: hidden; }
.rv-lettre [data-rv-case]::before { content: "\\25A1"; position: absolute; left: 0; bottom: 0; line-height: 1 !important; visibility: visible; font: .75em/1 "Segoe UI Symbol", sans-serif; }
.rv-lettre p[data-rv-ancre]::before { content: "\\00a0"; }
.rv-lettre [data-rv-mesure] { white-space: nowrap !important; text-align: left !important; }
@media screen {
  .rv-ecran .rv-champ:hover, .rv-ecran .rv-balise:hover, .rv-ecran .rv-image:hover { background: color-mix(in srgb, var(--rv-accent, #3c6eeb) 22%, transparent); }
  .rv-ecran .rv-coupe { position: absolute; left: 0; right: 0; height: 0; border-top: 1px dashed var(--rv-accent, #3c6eeb); pointer-events: none; }
  .rv-reperes .rv-champ, .rv-reperes .rv-balise, .rv-reperes .rv-image { background: color-mix(in srgb, var(--rv-accent, #3c6eeb) 20%, transparent); border-radius: 2pt; }
  .rv-reperes .rv-vide { outline: 1.5px solid var(--rv-erreur, #c62828); min-width: 8pt; display: inline-block; min-height: 1em; vertical-align: text-bottom; }
  .rv-reperes [data-rv-absent] { display: revert !important; opacity: .45; }
  .rv-reperes p[data-rv-commun]::before { content: "⇄ " attr(data-rv-commun); position: absolute; margin-left: -44pt; width: 38pt; text-indent: 0; text-align: right;
    font: 600 7.5pt/1.6 "Segoe UI", system-ui, sans-serif; color: var(--rv-accent, #3c6eeb); }
  .rv-reperes p[data-rv-modifie] { box-shadow: -6pt 0 0 -4pt var(--rv-accent, #3c6eeb); }
}
@media print { .rv-coupe { display: none !important; } }
`

export interface Feuille {
  /** La racine du dessin (un arbre a part, pour que les styles de l'application et ceux du modele ne se melangent pas). */
  racine: ShadowRoot | HTMLElement
  lettre: HTMLElement
  corps: HTMLElement
  regles: HTMLStyleElement
  geo: Geometrie
  classes: Map<string, Map<string, string>>
  colonnes: { classe: string; nombre: number; ecart: number }[]
  /** L'en-tete et le pied du modele, remplis (header.html) ; null : aucun. */
  entete: HTMLElement | null
  images: Map<string, string>
  pages: number
}

/** Word nomme MsoNormalCxSpFirst/Middle/Last les paragraphes MsoNormal serres entre eux, sans toujours redire leur style : ils suivent celui de MsoNormal. */
const avecSerres = (styles: string) => (/\.MsoNormalCxSp/.test(styles) ? styles
  : styles.replace(/p\.MsoNormal(?=\s*[,{])/g, 'p.MsoNormal, p.MsoNormalCxSpFirst, p.MsoNormalCxSpMiddle, p.MsoNormalCxSpLast'))

/** Monte une feuille vide dans <c>hote</c>, aux styles du modele. */
export function creerFeuille(hote: HTMLElement, styles: string): Feuille {
  const racine: ShadowRoot | HTMLElement = 'getSelection' in ShadowRoot.prototype ? (hote.shadowRoot ?? hote.attachShadow({ mode: 'open' })) : hote
  racine.replaceChildren()
  const doc = hote.ownerDocument
  const modele = doc.createElement('style')
  modele.textContent = reglesDuModele(avecSerres(styles))
  const nous = doc.createElement('style')
  nous.textContent = Css
  const regles = doc.createElement('style')
  const lettre = doc.createElement('div')
  lettre.className = 'rv-lettre'
  const corps = doc.createElement('div')
  corps.className = 'rv-corps'
  lettre.append(corps)
  racine.append(modele, nous, regles, lettre)
  return { racine, lettre, corps, regles, geo: lireGeometrie(styles), classes: stylesDesClasses(avecSerres(styles)), colonnes: lireColonnes(styles), entete: null, images: new Map(), pages: 1 }
}

/** Pose les images : le modele les nomme (« maquette_fichiers/image004.gif »), leurs octets sont dans f.images. Le nom d'origine reste pour l'ecriture. */
export function poserImages(racine: ParentNode, images: ReadonlyMap<string, string>) {
  racine.querySelectorAll('img').forEach((img) => {
    const nom = img.getAttribute('data-rv-src') ?? img.getAttribute('src') ?? ''
    if (nom.startsWith('data:')) return
    const donnees = images.get((nom.split('/').pop() ?? '').toLowerCase())
    if (!donnees) return
    img.setAttribute('data-rv-src', nom)
    img.setAttribute('src', donnees)
  })
}

/** L'en-tete rempli (header.html), a dessiner sur chaque page. */
export function poserEntete(f: Feuille, html: string | null) {
  if (html === null) { f.entete = null; return }
  f.entete = new DOMParser().parseFromString(`<html><head></head><body>${html}</body></html>`, 'text/html').body
}

const pxParPt = 96 / 72

/** Met la lettre en page (voir l'en-tete du fichier) et rend le nombre de pages. A refaire apres chaque changement du texte. */
export function mettreEnPage(f: Feuille): number {
  const { lettre, corps, geo } = f
  // Les regles d'avant partent une a une : elles sont posees par insertRule, vider le texte de la balise (deja vide) ne les retirerait pas.
  const feuille = f.regles.sheet
  while (feuille && feuille.cssRules.length > 0) feuille.deleteRule(0)
  const regle = (css: string) => { feuille?.insertRule(css, feuille.cssRules.length) }
  lettre.querySelectorAll('[data-rv-ajout]').forEach((e) => e.remove())
  for (const a of ['data-rv-s', 'data-rv-t', 'data-rv-n', 'data-rv-x', 'data-rv-h', 'data-rv-g', 'data-rv-ancre', 'data-rv-z', 'data-rv-tour', 'data-rv-colonne', 'data-rv-loin', 'data-rv-case', 'data-rv-trait', 'data-rv-haut', 'data-rv-bas', 'data-rv-encadre']) lettre.querySelectorAll(`[${a}]`).forEach((e) => e.removeAttribute(a))
  poserImagesVml(corps)
  poserImages(corps, f.images)

  // L'echelle de l'ecran (la feuille y est reduite si la colonne est etroite) : toutes les mesures reviennent en points du papier.
  regle(`.rv-lettre { width: ${geo.largeur}pt; }`)
  const boite = lettre.getBoundingClientRect()
  const echelle = lettre.offsetWidth > 0 && boite.width > 0 ? boite.width / lettre.offsetWidth : 1
  const pt = (px: number) => px / echelle / pxParPt
  const haut = (e: Element) => pt(e.getBoundingClientRect().top - lettre.getBoundingClientRect().top)
  const bas = (e: Element) => pt(e.getBoundingClientRect().bottom - lettre.getBoundingClientRect().top)

  const outils: Outils = { regle, pt, haut, place: geo.largeur - geo.gauche - geo.droite, taquets: 0, interlignes: new Map(), espaces: new Set(), tableaux: 0, cadres: new Map() }
  poserColonnes(corps, f, outils)
  poserEspaces(corps, outils)
  poserEncadres(corps, outils)
  poserCadres(corps, outils)
  poserTableaux(corps, outils)
  marquerAncres(corps, outils)
  poserInterlignes(corps, f, outils)

  // --- les en-tetes et les pieds de chaque page ; le texte de la lettre contourne leurs cadres, comme dans Word.
  const contournees: Dessinee[] = []
  const marge = (id: string | undefined, sorte: 'entete' | 'pied', page: number): HTMLElement | null => {
    const source = id && f.entete ? f.entete.querySelector(`#${CSS_escape(id)}`) : null
    if (!source) return null
    const e = lettre.ownerDocument.createElement('div')
    e.className = `rv-marge rv-marge--${sorte}`
    e.setAttribute('data-rv-ajout', '')
    e.setAttribute('contenteditable', 'false')
    e.style.left = `${geo.gauche}pt`
    e.style.width = `${geo.largeur - geo.gauche - geo.droite}pt`
    e.style.top = `${page * geo.hauteur + geo.entete}pt`
    source.childNodes.forEach((n) => e.append(lettre.ownerDocument.importNode(n, true)))
    lettre.insertBefore(e, corps)
    poserNumeros(e, page)
    poserEspaces(e, outils)
    poserEncadres(e, outils)
    poserImagesVml(e)
    poserImages(e, f.images)
    poserCadres(e, outils)
    poserTableaux(e, outils)
    marquerAncres(e, outils)
    poserInterlignes(e, f, outils)
    agrandirCellules(e, outils)
    poserTaquets(e, f, outils)
    if (sorte === 'pied') e.style.top = `${(page + 1) * geo.hauteur - geo.pied - (bas(e) - haut(e))}pt`
    const zones = dessinerZones(f, e, outils)
    if (sorte === 'entete') contournees.push(...zones)
    return e
  }
  const debutDe = (page: number, e: HTMLElement | null) => Math.max(geo.haut, e ? geo.entete + (bas(e) - haut(e)) : 0) + page * geo.hauteur
  const finDe = (page: number, e: HTMLElement | null) => (page + 1) * geo.hauteur - Math.max(geo.bas, e ? geo.pied + (bas(e) - haut(e)) : 0)
  const ouvrirPage = (page: number) => {
    const ids = page === 0 ? geo.premier : geo.suite
    const entete = marge(ids.entete, 'entete', page)
    const pied = marge(ids.pied, 'pied', page)
    const passerSous = contournees.filter((z) => z.page === page && z.zone.habillage === 'dessous').map((z) => z.y + z.zone.hauteur + z.zone.ecarts.bas)
    return { debut: Math.max(debutDe(page, entete), ...passerSous), fin: finDe(page, pied) }
  }

  let page = 0
  let cadre = ouvrirPage(0)
  regle(`.rv-corps { padding: ${cadre.debut}pt ${geo.droite}pt 0 ${geo.gauche}pt; }`)
  for (const { zone, x, y } of contournees.filter((z) => z.page === 0 && z.zone.habillage === 'carre')) {
    const dessous = y + zone.hauteur + zone.ecarts.bas - cadre.debut
    if (dessous <= 0) continue
    const aGauche = x + zone.largeur / 2 < geo.largeur / 2
    const large = aGauche ? x + zone.largeur + zone.ecarts.cote - geo.gauche : geo.largeur - geo.droite - x + zone.ecarts.cote
    if (large <= 0) continue
    const e = lettre.ownerDocument.createElement('div')
    e.setAttribute('data-rv-ajout', '')
    e.setAttribute('contenteditable', 'false')
    e.style.cssText = `float:${aGauche ? 'left' : 'right'};width:${large}pt;height:${dessous}pt;`
    corps.prepend(e)
  }
  poserTaquets(corps, f, outils)

  // --- la coupe des pages : chaque bloc dans l'ordre ; « page-break-before:always » de Word force la suivante.
  let force = false
  let saut = 0
  const blocs = corps.querySelectorAll<HTMLElement>('p, li, h1, h2, h3, h4, h5, h6, tr, br[style*="page-break-before"]')
  for (const b of Array.from(blocs)) {
    if (b.localName === 'br') { force = force || /page-break-before\s*:\s*always/i.test(b.getAttribute('style') ?? ''); continue }
    if (b.parentElement?.closest('tr, li') || b.closest('[data-rv-absent], [data-rv-z]')) continue
    if (/page-break-before\s*:\s*always/i.test(b.getAttribute('style') ?? '')) force = true
    const y0 = haut(b)
    const y1 = bas(b)
    if (y1 - y0 <= 0) continue
    if (!force && (y1 <= cadre.fin + 0.5 || y0 <= cadre.debut + 1)) {
      // Un bloc plus haut que la page la depasse sans etre coupe : la suite reprend sur la page ou il finit.
      while (y1 > (page + 1) * geo.hauteur) { page += 1; cadre = ouvrirPage(page) }
      continue
    }
    if (force && y0 <= cadre.debut + 1) { force = false; continue }
    force = false
    page += 1
    cadre = ouvrirPage(page)
    const ecart = Math.max(0, cadre.debut - y0)
    saut += 1
    if (b.localName === 'tr') {
      const ligne = b.ownerDocument.createElement('tr')
      ligne.setAttribute('data-rv-ajout', '')
      ligne.setAttribute('contenteditable', 'false')
      ligne.innerHTML = '<td colspan="99" style="padding:0;border:none"></td>'
      ligne.setAttribute('data-rv-s', String(saut))
      b.before(ligne)
    } else b.setAttribute('data-rv-s', String(saut))
    // Un blanc avant le bloc : a l'ecran, du bas du texte precedent au haut de la page suivante. Au papier, le moteur d'impression deplacerait ce blanc en
    // entier sur la page suivante (74 pt trop bas, mesure le 22/12/2026) : on y change de page, et il ne reste que la marge du haut.
    const cible = b.localName === 'tr' ? `[data-rv-s="${saut}"] > td` : `[data-rv-s="${saut}"]`
    const propriete = b.localName === 'tr' ? 'height' : 'padding-top'
    const avantLaPage = page * geo.hauteur - y0
    if (avantLaPage <= 0) regle(`.rv-lettre ${cible} { ${propriete}: ${ecart}pt !important; }`)
    else {
      regle(`@media screen { .rv-lettre ${cible} { ${propriete}: ${ecart}pt !important; } }`)
      regle(`@media print { .rv-lettre ${cible} { ${propriete}: ${Math.max(0, ecart - avantLaPage)}pt !important; } }`)
      regle(`@media print { .rv-lettre [data-rv-s="${saut}"] { break-before: page !important; } }`)
    }
  }
  dessinerZones(f, corps, outils)
  f.pages = page + 1
  lettre.querySelectorAll('.rv-marge [data-rv-total]').forEach((e) => { e.textContent = String(f.pages) })
  for (let p = 1; p < f.pages; p++) {
    const trait = lettre.ownerDocument.createElement('div')
    trait.className = 'rv-coupe'
    trait.setAttribute('data-rv-ajout', '')
    trait.style.top = `${p * geo.hauteur}pt`
    lettre.append(trait)
  }
  // Un cheveu de moins que les pages entieres : a l'impression, un arrondi en ferait sortir une de plus, blanche.
  regle(`.rv-lettre { height: ${f.pages * geo.hauteur - 0.5}pt; }`)
  return f.pages
}

/** Ce que la mise en page en cours partage : ses regles, ses mesures, le numero du dernier taquet pose. */
interface Outils {
  regle: (css: string) => void; pt: (px: number) => number; haut: (e: Element) => number; taquets: number; interlignes: Map<string, number>; espaces: Set<string>; tableaux: number
  /** La largeur du texte, entre les marges. */
  place: number
  /** Les cadres dont le texte est dans la lettre, par leur dessin (poserCadres). */
  cadres: Map<Comment, HTMLElement>
}

const CSS_escape = (s: string) => (typeof CSS !== 'undefined' && 'escape' in CSS ? CSS.escape(s) : s.replace(/[^\w-]/g, '\\$&'))

const Paragraphes = 'p, li, h1, h2, h3, h4, h5, h6'
const FinCxSp = /CxSp(First|Middle|Last)$/

/** Les espaces entre paragraphes que Word ne dit qu'a lui-meme. « Automatique » (mso-margin-top-alt:auto) vaut 14 pt, sauf en tete du texte ou d'une cellule.
 *  « Pas d'espace entre les paragraphes du meme style » (mso-add-space:auto) retire l'espace de ce paragraphe du plus grand des deux qui se touchent.
 *  Verifie sur les lettres imprimees par RIG v2 (30/12/2026). */
function poserEspaces(racine: HTMLElement, o: Outils) {
  const poser = (p: Element, cote: 'haut' | 'bas', points: number) => {
    const valeur = String(Math.round(points * 100) / 100)
    p.setAttribute(`data-rv-${cote}`, valeur)
    if (o.espaces.has(cote + valeur)) return
    o.espaces.add(cote + valeur)
    o.regle(`.rv-lettre [data-rv-${cote}="${valeur}"] { margin-${cote === 'haut' ? 'top' : 'bottom'}: ${valeur}pt !important; }`)
  }
  const lus = Array.from(racine.querySelectorAll<HTMLElement>(Paragraphes)).map((p) => ({ p, d: declarations((p.getAttribute('style') ?? '').replace(/\s+/g, ' ')) }))
  for (const { p, d } of lus) {
    if (d.get('mso-margin-top-alt') === 'auto') poser(p, 'haut', p.previousElementSibling ? 14 : 0)
    if (d.get('mso-margin-bottom-alt') === 'auto') poser(p, 'bas', 14)
  }
  const serres = new Set<Element>(lus.filter(({ d }) => d.get('mso-add-space') === 'auto').map(({ p }) => p))
  const style = (e: Element) => `${e.localName}.${(e.classList[0] ?? '').replace(FinCxSp, '')}`
  const marge = (e: Element, cote: 'marginTop' | 'marginBottom') => (parseFloat(getComputedStyle(e)[cote]) || 0) / pxParPt
  for (const { p } of lus) {
    const suivant = p.nextElementSibling
    if (!suivant || style(suivant) !== style(p) || (!serres.has(p) && !serres.has(suivant))) continue
    const apres = marge(p, 'marginBottom')
    const avant = marge(suivant, 'marginTop')
    const retire = Math.max(serres.has(p) ? apres : 0, serres.has(suivant) ? avant : 0)
    poser(p, 'bas', 0)
    poser(suivant, 'haut', serres.has(p) && serres.has(suivant) ? 0 : Math.max(0, Math.max(apres, avant) - retire))
  }
}

/** Word trace le cadre d'un paragraphe autour de son texte, dans les marges ; le navigateur le met dedans et serre le texte. */
function poserEncadres(racine: HTMLElement, o: Outils) {
  racine.querySelectorAll<HTMLElement>('div[style*="para-border-div"]').forEach((e) => {
    const s = getComputedStyle(e)
    const dehors = (cote: 'Left' | 'Right') => ((parseFloat(s[`padding${cote}`]) || 0) + (parseFloat(s[`border${cote}Width`]) || 0)) / pxParPt
    const [gauche, droite] = [dehors('Left'), dehors('Right')].map((v) => Math.round(v * 100) / 100)
    if (!gauche && !droite) return
    const cle = `${gauche} ${droite}`
    e.setAttribute('data-rv-encadre', cle)
    if (o.espaces.has(cle)) return
    o.espaces.add(cle)
    o.regle(`.rv-lettre [data-rv-encadre="${cle}"] { margin-left: -${gauche}pt !important; margin-right: -${droite}pt !important; }`)
  })
}

/** Les champs PAGE et NUMPAGES d'un en-tete ou d'un pied : Word y laisse le resultat de son dernier calcul (« 1/1 » sur toutes les pages). Le total, inconnu
 *  a ce moment, est pose a la fin de la mise en page. */
function poserNumeros(marge: HTMLElement, page: number) {
  const poser = (textes: Text[], champ: string) => {
    const [premier, ...autres] = textes.filter((t) => /\S/.test(t.data))
    if (!premier) return
    autres.forEach((t) => { t.data = '' })
    if (champ === 'PAGE') { premier.data = String(page + 1); return }
    const total = marge.ownerDocument.createElement('span')
    total.setAttribute('data-rv-total', '')
    total.textContent = premier.data
    premier.replaceWith(total)
  }
  const champs: { champ: string; textes: Text[] }[] = []
  // Le champ court : une balise qui porte son code.
  marge.querySelectorAll('[style*="mso-field-code"]').forEach((e) => {
    const champ = /mso-field-code\s*:\s*["'\s]*(NUMPAGES|PAGE)\b/i.exec(e.getAttribute('style') ?? '')?.[1]
    if (champ) champs.push({ champ: champ.toUpperCase(), textes: textesDe(e) })
  })
  // Le champ long : son code dans un commentaire, son resultat jusqu'au commentaire qui le ferme.
  let ouvert: { champ: string; textes: Text[] } | null = null
  const parcours = document.createTreeWalker(marge, NodeFilter.SHOW_COMMENT | NodeFilter.SHOW_TEXT)
  while (parcours.nextNode()) {
    const n = parcours.currentNode
    if (n instanceof Text) { ouvert?.textes.push(n); continue }
    const code = (n as Comment).data
    if (/field-end/.test(code)) { if (ouvert) champs.push(ouvert); ouvert = null }
    const champ = /field-begin/.test(code) ? /^\s*(NUMPAGES|PAGE)\b/i.exec(code.replace(/^\[if[^\]]*\]>/, '').replace(/<[^>]*>/g, ''))?.[1] : undefined
    if (champ) ouvert = { champ: champ.toUpperCase(), textes: [] }
  }
  champs.forEach((c) => poser(c.textes, c.champ))
}

function textesDe(e: Element): Text[] {
  const textes: Text[] = []
  const parcours = document.createTreeWalker(e, NodeFilter.SHOW_TEXT)
  while (parcours.nextNode()) textes.push(parcours.currentNode as Text)
  return textes
}

/** Les tabulations d'un texte : celles de Word, et le blanc qui suit une puce (« mso-list:Ignore »), que Word ecrit en espaces pour les autres logiciels. */
const Tabulations = '[style*="mso-tab-count"], [style*="mso-list:Ignore"] > span:last-child'
const estTabulation = (e: Element) => /mso-tab-count/i.test(e.getAttribute('style') ?? '') || !/[^\s\u00A0]/.test(e.textContent ?? '')

/** Les sections a plusieurs colonnes, et leurs changements de colonne (« mso-column-break-before:always »). */
function poserColonnes(corps: HTMLElement, f: Feuille, o: Outils) {
  for (const { classe, nombre, ecart } of f.colonnes) o.regle(`.rv-corps div.${CSS_escape(classe)} { column-count: ${nombre}; column-gap: ${ecart}pt; }`)
  if (f.colonnes.length === 0) return
  const blocs = Array.from(corps.querySelectorAll<HTMLElement>('p, li, h1, h2, h3, h4, h5, h6'))
  corps.querySelectorAll('br[style*="mso-column-break-before"]').forEach((br) => {
    const suivant = blocs.find((b) => (br.compareDocumentPosition(b) & Node.DOCUMENT_POSITION_FOLLOWING) !== 0)
    suivant?.setAttribute('data-rv-colonne', '')
  })
  o.regle('.rv-corps [data-rv-colonne][data-rv-colonne] { break-before: column !important; }')
}

/** Les cadres des Word recents : le texte est dans la lettre, juste apres le dessin, dans un tableau de rechange qui le pousse a sa place. On garde le
 *  texte (il se modifie comme le reste), sort son tableau du chemin, et dessinerZones le pose a la place du dessin. */
function poserCadres(racine: HTMLElement, o: Outils) {
  const parcours = document.createTreeWalker(racine, NodeFilter.SHOW_COMMENT)
  const textes = Array.from(racine.querySelectorAll<HTMLElement>('div')).filter((d) => d.hasAttribute('v:shape'))
  while (parcours.nextNode()) {
    const c = parcours.currentNode as Comment
    const zone = textes.length > 0 ? lireZones(c.data).find((z) => z.flottante && z.texteApres) : undefined
    const texte = zone && textes.find((d) => !d.hasAttribute('data-rv-z') && (c.compareDocumentPosition(d) & Node.DOCUMENT_POSITION_FOLLOWING) !== 0)
    if (!zone || !texte) continue
    o.cadres.set(c, texte)
    texte.setAttribute('data-rv-z', String(o.cadres.size))
    o.regle(`.rv-lettre [data-rv-z="${o.cadres.size}"] { position: absolute; box-sizing: border-box; width: ${zone.largeur}pt; height: ${zone.hauteur}pt;${zone.trait ? ' border: .75pt solid #000;' : ''} }`)
    for (let e = texte.parentElement; e && e !== racine && !e.contains(c); e = e.parentElement) e.setAttribute('data-rv-tour', '')
  }
}

/** Word aligne le texte de la premiere cellule sur la marge : le tableau deborde a gauche de la marge interieure de cette cellule. */
function poserTableaux(racine: HTMLElement, o: Outils) {
  racine.querySelectorAll<HTMLTableElement>('table').forEach((t) => {
    if (t.hasAttribute('data-rv-tour') || t.parentElement?.closest('table:not([data-rv-tour])') || /center|right/i.test(t.getAttribute('align') ?? '')) return
    const cellule = t.querySelector('td, th')
    if (!cellule) return
    const interieure = (parseFloat(getComputedStyle(cellule).paddingLeft) || 0) / pxParPt
    const d = declarations((t.getAttribute('style') ?? '').replace(/\s+/g, ' '))
    const dit = points(d.get('margin-left')) ?? 0
    // Des colonnes plus larges que la page : Word les garde (elles debordent, centrees si le tableau l'est), le navigateur les serrerait.
    const largeur = Math.max(...Array.from(t.rows).map((r) => Array.from(r.cells).reduce((s, c) => s + (points(declarations(c.getAttribute('style') ?? '').get('width')) ?? 0), 0)))
    const large = largeur > o.place + 1
    const gauche = large && d.get('mso-table-left') === 'center' ? (o.place - largeur) / 2 : dit - interieure
    o.tableaux += 1
    t.setAttribute('data-rv-g', String(o.tableaux))
    o.regle(`[data-rv-g="${o.tableaux}"] { margin-left: ${gauche}pt !important;${large ? ` width: ${largeur}pt !important;` : ''} }`)
  })
}

// Garamond n'a pas de gras italique. Word penche son gras ; le navigateur epaissit son italique, plus etroit : « GREFFE DU TRIBUNAL DE COMMERCE » en change de
// ligne. Une police a nous ne connait que le gras : le navigateur la penche a son tour. (Une police de l'arbre a part de la feuille ne se declare pas dans
// ses styles : elle se declare a la page.)
const GaramondGras = 'rv-garamond-gras'
let polices: Promise<unknown> | null = null
export function preparerPolices(): Promise<unknown> {
  if (typeof FontFace === 'undefined' || !document.fonts) return Promise.resolve()
  return (polices ??= (async () => {
    const p = new FontFace(GaramondGras, 'local("Garamond Bold"), local("Garamond-Bold"), local("Garamond Gras")', { weight: '700', style: 'normal' })
    // Absente du poste : la lettre garde la police que le navigateur trouve.
    try { document.fonts.add(await p.load()) } catch { return }
  })())
}

/** La police de cette balise, telle que Word la dessine. */
function policeDe(e: Element): { police: string; dite: string | null } {
  const s = getComputedStyle(e)
  const penche = /^\s*"?garamond"?\s*(,|$)/i.test(s.fontFamily) && s.fontStyle === 'italic' && Number(s.fontWeight) >= 600
  return { police: s.fontFamily, dite: penche ? `${GaramondGras}, ${s.fontFamily}` : null }
}

/** La hauteur naturelle d'une ligne de cette police, pour un corps de 1 (Times New Roman : 1,15), mesuree dans la feuille. */
const naturelles = new Map<string, number>()
function ligneNaturelle(f: Feuille, police: string): number {
  const connue = naturelles.get(police)
  if (connue) return connue
  const e = f.lettre.ownerDocument.createElement('div')
  e.setAttribute('data-rv-ajout', '')
  e.textContent = 'x'
  e.style.cssText = 'position:absolute;visibility:hidden;font-size:1000px;line-height:normal;'
  e.style.fontFamily = police
  f.lettre.append(e)
  const h = e.offsetHeight / 1000
  e.remove()
  if (h > 0) naturelles.set(police, h)
  return h > 0 ? h : 1.15
}

/** Du texte (ou un blanc insecable), sans compter celui des cadres qui y sont ancres. */
function porteDuTexte(p: HTMLElement, o: Outils): boolean {
  const cadres = Array.from(o.cadres.values()).filter((c) => p.contains(c))
  const textes = document.createTreeWalker(p, NodeFilter.SHOW_TEXT)
  while (textes.nextNode()) {
    if (/[^ \t\r\n]/.test(textes.currentNode.nodeValue ?? '') && !cadres.some((c) => c.contains(textes.currentNode))) return true
  }
  return false
}

/** Un paragraphe sans texte ou est ancre un cadre flottant garde sa ligne (Word) ; un paragraphe vraiment vide n'en a pas, comme a la fabrication. */
function marquerAncres(racine: HTMLElement, o: Outils) {
  const parcours = document.createTreeWalker(racine, NodeFilter.SHOW_COMMENT)
  while (parcours.nextNode()) {
    const c = parcours.currentNode as Comment
    const p = c.parentElement?.closest<HTMLElement>('p')
    if (!p || p.hasAttribute('data-rv-ancre') || porteDuTexte(p, o) || p.querySelector('img') || !lireZones(c.data).some((z) => z.flottante)) continue
    const spans = Array.from(p.querySelectorAll('span')).filter((s) => !s.closest('[data-rv-tour], [data-rv-z]'))
    const corps = (parseFloat(getComputedStyle(spans[spans.length - 1] ?? p).fontSize) || 16) / pxParPt
    p.setAttribute('data-rv-ancre', String(Math.round(corps * 100)))
    o.regle(`[data-rv-ancre="${Math.round(corps * 100)}"] { font-size: ${corps}pt !important; }`)
  }
}

/** Les balises d'un paragraphe qui portent du texte ; une tabulation compte pour celle qui l'entoure. */
function porteursDe(p: HTMLElement): Set<Element> {
  const porteurs = new Set<Element>()
  const textes = document.createTreeWalker(p, NodeFilter.SHOW_TEXT)
  while (textes.nextNode()) {
    if (!/[^ \t\r\n]/.test(textes.currentNode.nodeValue ?? '')) continue
    const e = textes.currentNode.parentElement!
    const tab = e.closest(Tabulations)
    porteurs.add(tab && estTabulation(tab) && p.contains(tab.parentElement) ? tab.parentElement! : e)
  }
  return porteurs
}

/** Un morceau qui dit « text-decoration:none » dans un texte souligne (par le style du paragraphe, ou par une balise <u>) : Word ne le souligne pas, le
 *  navigateur si (un tiret sur chaque ligne vide). */
function poserSoulignes(p: HTMLElement, porteurs: ReadonlySet<Element>) {
  const sans = Array.from(p.querySelectorAll('[style]')).filter((e) => /text-decoration\s*:\s*none/i.test(e.getAttribute('style') ?? ''))
  const soulignes = new Set<Element>()
  for (const s of sans) {
    for (let e = s.parentElement; e && p.contains(e); e = e.parentElement) if (!sans.includes(e) && /underline/.test(getComputedStyle(e).textDecorationLine)) soulignes.add(e)
  }
  if (Array.from(soulignes).some((e) => porteurs.has(e))) return
  soulignes.forEach((e) => {
    e.setAttribute('data-rv-trait', 'sans')
    porteurs.forEach((t) => { if (e.contains(t) && !sans.some((s) => s.contains(t))) t.setAttribute('data-rv-trait', 'avec') })
  })
}

/** L'interligne de Word (voir l'en-tete du fichier) : seules comptent les balises qui portent du texte (ou une tabulation), et un interligne en pourcentage
 *  se rapporte a la ligne naturelle de leur police. Un interligne en points reste celui du modele. */
function poserInterlignes(racine: HTMLElement, f: Feuille, o: Outils) {
  racine.querySelectorAll<HTMLElement>('p, li, h1, h2, h3, h4, h5, h6').forEach((p) => {
    if (p.localName === 'li' && p.querySelector('p')) return
    const porteurs = porteursDe(p)
    poserSoulignes(p, porteurs)
    // La case a cocher vide des formulaires : le caractere 255 de la police Symbol, que Word dessine en carre.
    p.querySelectorAll('[style*="mso-char-type"]').forEach((e) => { if (e.children.length === 0 && e.textContent === '\u00FF') e.setAttribute('data-rv-case', '') })
    const dit = declarations(p.getAttribute('style') ?? '').get('line-height') ?? Array.from(p.classList).map((c) => f.classes.get(c)?.get('line-height')).find(Boolean)
    const pourcent = /^\s*([\d.]+)%\s*$/.exec(dit ?? '')
    if (dit && !pourcent && dit.trim() !== 'normal') return
    if (porteurs.size === 0 && !p.querySelector('img')) return
    p.setAttribute('data-rv-n', '')
    porteurs.forEach((e) => {
      if (e.closest('sup, sub')) return
      const { police, dite } = policeDe(e)
      const cle = `${pourcent?.[1] ?? 100}|${dite ?? police}`
      let numero = o.interlignes.get(cle)
      if (numero === undefined) {
        numero = o.interlignes.size + 1
        o.interlignes.set(cle, numero)
        const h = Math.round(ligneNaturelle(f, police) * Number(pourcent?.[1] ?? 100) * 10) / 1000
        o.regle(`.rv-lettre [data-rv-x="${numero}"] { line-height: ${h} !important;${dite ? ` font-family: ${dite} !important;` : ''} }`)
      }
      e.setAttribute('data-rv-x', String(numero))
    })
  })
}

/** Un cadre que le texte contourne agrandit la cellule de tableau ou il est ancre (Word : « mise en page dans la cellule ») : la suite passe dessous. */
function agrandirCellules(racine: HTMLElement, o: Outils) {
  let n = 0
  const parcours = document.createTreeWalker(racine, NodeFilter.SHOW_COMMENT)
  while (parcours.nextNode()) {
    const c = parcours.currentNode as Comment
    const cellule = c.parentElement?.closest('td')
    const ancre = c.parentElement?.closest('p')
    if (!cellule || !ancre) continue
    for (const z of lireZones(c.data)) {
      if (!z.flottante || !z.habillage || z.surPageY || z.surMargeY) continue
      n += 1
      cellule.setAttribute('data-rv-h', String(n))
      o.regle(`[data-rv-h="${n}"] { height: ${o.haut(ancre) - o.haut(cellule) + z.y + z.hauteur + z.ecarts.bas}pt !important; }`)
    }
  }
}

/** Donne a chaque tabulation de Word la largeur qui mene a son taquet. */
function poserTaquets(racine: HTMLElement, f: Feuille, o: Outils) {
  const { pt, regle } = o
  const faits = new Set<Element>()
  for (const premier of Array.from(racine.querySelectorAll(Tabulations))) {
    const p = premier.closest<HTMLElement>('p, li, h1, h2, h3, h4, h5, h6, td, div')
    if (!p || faits.has(p) || premier.closest('[data-rv-absent]')) continue
    faits.add(p)
    const tabs = Array.from(p.querySelectorAll(Tabulations)).filter((t) => estTabulation(t) && !t.closest('[data-rv-absent]'))
    const style = getComputedStyle(p)
    const margeGauche = (parseFloat(style.marginLeft) || 0) / pxParPt
    const retrait = (parseFloat(style.textIndent) || 0) / pxParPt
    const d = declarations(p.getAttribute('style') ?? '')
    const taquets = lireTaquets(d.get('tab-stops') ?? Array.from(p.classList).map((c) => f.classes.get(c)?.get('tab-stops')).find(Boolean) ?? '')
    // Un retrait negatif : sa marge est un taquet (« 1.<tabulation>texte »).
    if (retrait < 0 && !taquets.some((t) => Math.abs(t.position - margeGauche) < 0.5)) {
      taquets.push({ position: margeGauche, sens: 'gauche', conduite: false })
      taquets.sort((a, b) => a.position - b.position)
    }
    // Mesure sur une seule ligne, calee a gauche : justifie ou coupe en fin de ligne, le texte entre deux tabulations n'aurait pas sa vraie largeur.
    const dispo = pt(p.getBoundingClientRect().width) + margeGauche
    let plusLoin = 0
    p.setAttribute('data-rv-mesure', '')
    tabs.forEach((t) => { o.taquets += 1; t.setAttribute('data-rv-t', String(o.taquets)) })
    const origine = p.getBoundingClientRect().left - margeGauche * pxParPt * echelleDe(f)
    tabs.forEach((t, i) => {
      const style0 = t.getAttribute('style') ?? ''
      const compte = Number(/mso-tab-count\s*:\s*(\d+)/i.exec(style0)?.[1] ?? 1)
      const x = pt(t.getBoundingClientRect().left - origine)
      let position = x
      let taquet: Taquet = { position: x, sens: 'gauche', conduite: false }
      for (let k = 0; k < compte; k++) {
        taquet = taquets.find((q) => q.position > position + 0.2)
          ?? { position: (Math.floor((position + 0.2) / f.geo.taquet) + 1) * f.geo.taquet, sens: 'gauche', conduite: false }
        position = taquet.position
      }
      const suite = document.createRange()
      suite.setStartAfter(t)
      const fin = tabs[i + 1]
      if (fin) suite.setEndBefore(fin)
      else suite.setEnd(p, p.childNodes.length)
      const l = typeof suite.getBoundingClientRect === 'function' ? pt(suite.getBoundingClientRect().width) : 0
      const largeur = Math.max(0, Math.round((position - x - (taquet.sens === 'droite' ? l : taquet.sens === 'centre' ? l / 2 : 0)) * 100) / 100)
      const conduite = taquet.conduite || /mso-tab-count\s*:\s*\d+\s+(dotted|dashed|lined|hyphen|underscore)/i.test(style0)
      const morceau = suite.cloneContents()
      const derniere = !fin && !/[^\s\u00A0]/.test(morceau.textContent ?? '') && !morceau.querySelector('img')
      if (taquet.sens === 'droite' && !derniere) plusLoin = Math.max(plusLoin, position)
      // La derniere tabulation d'un paragraphe ne pousse rien : elle ne doit pas ouvrir une ligne ; ses points de conduite se dessinent a cote.
      const moi = `[data-rv-t="${t.getAttribute('data-rv-t')}"]`
      regle(`${moi} { margin-left: ${derniere ? 0 : largeur}pt !important; }`)
      if (conduite && largeur > 0) {
        const corps = (parseFloat(getComputedStyle(t.parentElement ?? p).fontSize) || 16) / pxParPt
        regle(`${moi}::before { content: "${'.'.repeat(Math.min(400, Math.ceil(largeur / (corps / 4))))}"; ${derniere ? 'left' : 'right'}: 0; width: ${largeur}pt; font-size: ${corps}pt; }`)
      }
    })
    p.removeAttribute('data-rv-mesure')
    // Word laisse un taquet de droite depasser la marge ; le navigateur, lui, passerait a la ligne.
    if (plusLoin > dispo - 0.5) {
      const n = tabs[0]!.getAttribute('data-rv-t')!
      p.setAttribute('data-rv-loin', n)
      regle(`.rv-lettre [data-rv-loin="${n}"] { margin-right: ${dispo - plusLoin - 0.5}pt !important; }`)
    }
  }
}

const echelleDe = (f: Feuille) => (f.lettre.offsetWidth > 0 ? f.lettre.getBoundingClientRect().width / f.lettre.offsetWidth || 1 : 1)

interface Dessinee { zone: Zone; page: number; x: number; y: number }

/** Les images que Word n'ecrit qu'en VML (celles des en-tetes) : dans la ligne, avant toute mesure. */
function poserImagesVml(racine: HTMLElement) {
  const parcours = document.createTreeWalker(racine, NodeFilter.SHOW_COMMENT)
  const trouves: Comment[] = []
  while (parcours.nextNode()) trouves.push(parcours.currentNode as Comment)
  for (const c of trouves) {
    if (rechange(c)) continue
    for (const z of lireZones(c.data).filter((x) => x.image && !x.flottante)) {
      const img = racine.ownerDocument.createElement('img')
      img.setAttribute('data-rv-ajout', '')
      img.setAttribute('src', z.source)
      img.style.cssText = `width:${z.largeur}pt;height:${z.hauteur}pt`
      c.after(img)
    }
  }
}

/** L'image de rechange du navigateur suit-elle ce dessin (« <![if !vml]><img …><![endif]> ») ? Word ne l'ecrit pas dans les en-tetes. */
function rechange(c: Comment): boolean {
  let n = c.nextSibling
  while (n && n.nodeType === Node.TEXT_NODE && !(n.nodeValue ?? '').trim()) n = n.nextSibling
  return n?.nodeType === Node.COMMENT_NODE && /^\[if !vml\]$/i.test((n as Comment).data)
}

/** Dessine les zones de texte flottantes de <c>source</c> (le corps, un en-tete, un pied) a leur place sur la page, et cache l'image de rechange que
 *  Word y met pour les autres logiciels. Rend leur place, en points de la feuille. */
function dessinerZones(f: Feuille, source: HTMLElement, o: Outils): Dessinee[] {
  const dessinees: Dessinee[] = []
  const { geo, lettre } = f
  const commentaires = document.createTreeWalker(source, NodeFilter.SHOW_COMMENT)
  const trouves: Comment[] = []
  while (commentaires.nextNode()) trouves.push(commentaires.currentNode as Comment)
  for (const c of trouves) {
    const zones = lireZones(c.data).filter((z) => z.flottante && !(z.image && rechange(c)))
    if (zones.length === 0) continue
    const cadre = o.cadres.get(c)
    if (!cadre) for (let n = c.nextSibling, dedans = false; n; n = n.nextSibling) {
      if (n.nodeType === Node.COMMENT_NODE) {
        const d = (n as Comment).data
        if (/^\[if !vml\]$/i.test(d)) dedans = true
        else if (dedans && /^\[endif\]$/i.test(d)) break
      } else if (dedans && n.nodeType === Node.ELEMENT_NODE) (n as Element).setAttribute('data-rv-absent', '')
      else if (!dedans && n.nodeType === Node.ELEMENT_NODE) break
    }
    const ancre = c.parentElement?.closest('p, h1, h2, h3, div') ?? source
    const page = Math.max(0, Math.floor(o.haut(ancre) / geo.hauteur))
    for (const z of zones) {
      const x = z.surPageX ? z.x : geo.gauche + z.x
      const y = z.surPageY ? page * geo.hauteur + z.y : z.surMargeY ? page * geo.hauteur + geo.haut + z.y : o.haut(ancre) + z.y
      dessinees.push({ zone: z, page, x, y })
      if (z.texteApres) {
        const coin = source.getBoundingClientRect()
        const feuille = lettre.getBoundingClientRect()
        if (cadre) o.regle(`.rv-lettre [data-rv-z="${cadre.getAttribute('data-rv-z')}"] { left: ${x - o.pt(coin.left - feuille.left)}pt; top: ${y - o.pt(coin.top - feuille.top)}pt; }`)
        continue
      }
      const e = lettre.ownerDocument.createElement('div')
      e.className = 'rv-zone'
      e.setAttribute('data-rv-ajout', '')
      e.setAttribute('contenteditable', 'false')
      e.style.cssText = `left:${x}pt;top:${y}pt;width:${z.largeur}pt;height:${z.hauteur}pt;`
        + `padding:${z.marges.map((m) => `${m}pt`).join(' ')};${z.trait ? 'border:.75pt solid #000;' : ''}`
      const lu = new DOMParser().parseFromString(`<html><head></head><body>${z.html}</body></html>`, 'text/html').body
      lu.childNodes.forEach((n) => e.append(lettre.ownerDocument.importNode(n, true)))
      lettre.append(e)
      poserImages(e, f.images)
      poserInterlignes(e, f, o)
      poserTaquets(e, f, o)
    }
  }
  return dessinees
}

/** Ce qui ne tient pas dans la fenetre d'une enveloppe : une zone de texte dont le contenu depasse le cadre. */
export function zonesTropPleines(f: Feuille): number {
  return Array.from(f.lettre.querySelectorAll<HTMLElement>('.rv-zone')).filter((z) => z.scrollHeight > z.clientHeight + 2 && z.clientHeight > 0).length
}
