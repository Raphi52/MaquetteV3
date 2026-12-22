// LE TEXTE D'UN MODELE DE COURRIER : le lire et le reecrire SANS le traduire (ecran « Modèles de courriers », EcranModelesCourriers.tsx ; conv-3072).
//
// Un modele de RIG v2 est une page web ecrite par Word, dont le texte porte ce que la fusion remplit (Serveur/Socle/Editions/MoteurModelesHtml.cs) :
//   « [ult] »                     un champ du dossier, dans « {¤ operation ¤ … ¤} », dans « {~ etape ~ … ~} » (repetes autant de fois que le dossier) ;
//   « (VilleMin) », « (Date) »    une balise du greffe ou de la demande ;
//   « %%SCEAU%% »                 une image du greffe (logo, sceau, signature).
// L'ecran modifie ce texte-la : ce que l'agent ne touche pas ressort avec ses styles, ses tableaux et ses images. Prouve sur les 897 modeles de la
// copie de dev par le banc tests/ModelesCourriersCheck (outils/aller-retour-courriers).
//
// LIRE : les jetons sont reperes dans la SOURCE, avant que le navigateur ne la lise (il decoderait « &amp; » et on ne saurait plus l'ecrire comme le
// moteur l'attend) ; chacun devient une pastille non modifiable qui garde son texte exact (Jeton.brut). ECRIRE : le chemin inverse. Tout ce que l'ecran
// ajoute au document porte un attribut data-rv-* ou une classe rv-*, jamais ecrits.

/** Ce que la fusion remplit. <c>champ</c> : « [ult] » ; <c>balise</c> : « (Date) » ; <c>image</c> : « %%SCEAU%% » ; <c>repere</c> : le debut ou la fin d'une
 *  etape ou d'une operation (rien ne s'imprime). */
export type Genre = 'champ' | 'balise' | 'image' | 'repere'

export interface Jeton {
  brut: string
  genre: Genre
  /** Le nom sans ses signes : « EXER_DATES_CLOTURES », « VilleMin », « SCEAU », « caractéristiques exercice ». */
  nom: string
  /** Pour un repere. */
  sens?: 'etape' | 'fin-etape' | 'operation' | 'fin-operation'
  /** L'etape et l'operation autour du jeton. */
  etape?: string
  operation?: string
}

const BalisesType = 'TypeGreffeMin|TypeGreffeMaj|TypeTribunalMin|TypeTribunalMaj|TypeEtNomGreffeMin|TypeEtNomGreffeMaj|TypeEtNomTribunalMin|TypeEtNomTribunalMaj'
const BalisesSimples = '(?:De )?(?:Nom|Ville)(?:Min|Maj)|Abrege(?:Min|Maj)|Adresse(?:Min|Maj)|Date|Heure|Personnalisation|AdresseDestinataire|DesignationDestinataire'
  + '|ReferenceDestinataire|Sceau|[\\w.]*=[\\w.|]+'

// Commentaire (le VML des zones de texte y vit), « <![if …]> » de Word, balise, texte.
const Morceaux = /<!--[\s\S]*?-->|<!\[[^>]*>|<\/?[a-zA-Z](?:[^>"']|"[^"]*"|'[^']*')*>|[^<]+|</g
const Jetons = new RegExp('\\{~[^~]*~|~\\}|\\{¤[^¤]*¤|¤\\}|\\[[^\\]]+\\]|%%[_a-zA-Z0-9]+%%|\\{#[^#]+#\\}'
  + `|\\([^()]*(?:${BalisesType})[^()]*\\)|\\((?:${BalisesSimples})\\)`, 'gi')

/** Le texte d'un nom de jeton, sans ses entites (« dossier rcs &amp; NI »). */
function lisible(html: string): string {
  const d = new DOMParser().parseFromString(html, 'text/html')
  return (d.body.textContent ?? '').replace(/\u00A0/g, ' ').trim()
}

function lireJeton(brut: string, etape: string | undefined, operation: string | undefined): Jeton | null {
  if (brut.startsWith('{~')) return { brut, genre: 'repere', sens: 'etape', nom: lisible(brut.slice(2, -1)) }
  if (brut === '~}') return { brut, genre: 'repere', sens: 'fin-etape', nom: etape ?? '' }
  if (brut.startsWith('{¤')) return { brut, genre: 'repere', sens: 'operation', nom: lisible(brut.slice(2, -1)), ...(etape ? { etape } : {}) }
  if (brut === '¤}') return { brut, genre: 'repere', sens: 'fin-operation', nom: operation ?? '', ...(etape ? { etape } : {}) }
  const autour = { ...(etape ? { etape } : {}), ...(operation ? { operation } : {}) }
  // Hors d'une operation, « [x] » est du texte : la fusion n'y touche pas.
  if (brut.startsWith('[')) return operation === undefined ? null : { brut, genre: 'champ', nom: lisible(brut.slice(1, -1)), ...autour }
  if (brut.startsWith('%%')) return { brut, genre: 'image', nom: brut.slice(2, -2), ...autour }
  if (brut.startsWith('{#')) return { brut, genre: 'balise', nom: 'code DataMatrix', ...autour }
  const nom = lisible(brut.slice(1, -1))
  return nom.toLowerCase() === 'sceau' ? { brut, genre: 'image', nom, ...autour } : { brut, genre: 'balise', nom, ...autour }
}

export interface Lu { corps: HTMLElement; jetons: Jeton[] }

/** Lit le corps d'un modele : son document (chaque jeton en pastille, chaque paragraphe a son rang data-rv-p) et ses jetons. Un document sans doctype,
 *  comme Word et RIG v2 le lisent (un tableau dans un paragraphe n'y ferme pas le paragraphe). */
export function lireModele(source: string): Lu {
  const jetons: Jeton[] = []
  let etape: string | undefined
  let operation: string | undefined
  const marque = source.replace(Morceaux, (m) => {
    if (m.startsWith('<')) return m
    return m.replace(Jetons, (brut) => {
      const j = lireJeton(brut, etape, operation)
      if (!j) return brut
      if (j.sens === 'etape') { etape = j.nom; operation = undefined }
      else if (j.sens === 'fin-etape') { etape = undefined; operation = undefined }
      else if (j.sens === 'operation') operation = j.nom
      else if (j.sens === 'fin-operation') operation = undefined
      jetons.push(j)
      return `<rv-j n="${jetons.length - 1}"></rv-j>`
    })
  })
  const doc = new DOMParser().parseFromString(`<html><head></head><body>${marque}</body></html>`, 'text/html')
  doc.body.querySelectorAll('rv-j').forEach((e) => {
    const n = Number(e.getAttribute('n'))
    const j = jetons[n]
    if (j) e.replaceWith(pastille(doc, j, n))
  })
  doc.body.querySelectorAll('p').forEach((p, i) => p.setAttribute('data-rv-p', String(i)))
  doc.body.querySelectorAll('li').forEach((li) => li.setAttribute('data-rv-l', ''))
  return { corps: doc.body, jetons }
}

/** La pastille d'un jeton : non modifiable, elle part en entier sous Retour arriere. Sa valeur vient du dossier (remplir) ; avant, son nom. */
export function pastille(doc: Document, j: Jeton, n: number): HTMLSpanElement {
  const s = doc.createElement('span')
  s.setAttribute('contenteditable', 'false')
  s.setAttribute('data-rv-j', String(n))
  s.className = `rv-${j.genre}`
  if (j.genre !== 'repere') {
    s.title = titre(j)
    s.textContent = `[${j.nom}]`
  }
  return s
}

export function titre(j: Jeton): string {
  if (j.genre === 'champ') return `Champ : ${j.nom}${j.operation ? ` (${j.operation})` : ''}`
  return j.genre === 'image' ? `Image du greffe : ${j.nom}` : `Champ : ${j.nom}`
}

// ------------------------------------------------------------------ ecrire

const Vides = new Set(['area', 'base', 'br', 'col', 'embed', 'hr', 'img', 'input', 'link', 'meta', 'param', 'source', 'track', 'wbr'])

/** <c>modele</c> : le texte a enregistrer. <c>remplir</c> : le meme, chaque champ entoure d'une balise a son numero (data-rv-i) et chaque debut de passage
 *  suivi d'un temoin (data-rv-b) : le document rempli par le serveur dit alors ce que chaque pastille vaut, et combien de fois chaque passage sort. */
export type Usage = 'modele' | 'remplir'

export function ecrireModele(racine: Node, jetons: readonly Jeton[], usage: Usage = 'modele'): string {
  // Dans une operation, un crochet tape par l'agent serait pris pour un champ inconnu et efface : il s'ecrit en entite.
  let operation = false
  const texte = (s: string) => {
    const t = s.replace(/&/g, '&amp;').replace(/</g, '&lt;').replace(/>/g, '&gt;').replace(/\u00A0/g, '&nbsp;').replace(/\u200B/g, '')
      .replace(/[~¤µ\r]/g, (c) => `&#${c.charCodeAt(0)};`)
    return operation ? t.replace(/[[\]]/g, (c) => `&#${c.charCodeAt(0)};`) : t
  }
  const enfants = (n: Node): string => {
    let s = ''
    n.childNodes.forEach((e) => { s += ecrire(e) })
    return s
  }
  const ecrire = (n: Node): string => {
    if (n.nodeType === Node.TEXT_NODE) return texte(n.nodeValue ?? '')
    if (n.nodeType === Node.COMMENT_NODE) {
      const d = (n as Comment).data
      return /^\[(?:if [^\]]*|endif)\]$/.test(d) ? `<!${d}>` : `<!--${d}-->`
    }
    if (n.nodeType !== Node.ELEMENT_NODE) return ''
    const e = n as HTMLElement
    const numero = e.getAttribute('data-rv-j')
    if (numero !== null) {
      const j = jetons[Number(numero)]
      if (!j) return ''
      if (j.sens === 'operation') operation = true
      else if (j.sens) operation = false
      if (usage === 'modele') return j.brut
      if (j.sens === 'etape' || j.sens === 'operation') return `${j.brut}<i data-rv-b="${numero}"></i>`
      return j.genre === 'repere' ? j.brut : `<span data-rv-i="${numero}">${j.brut}</span>`
    }
    if (e.hasAttribute('data-rv-ajout')) return ''
    if (e.hasAttribute('data-rv-lie')) return enfants(e)
    const nom = e.localName
    // Un paragraphe vide ouvert par l'agent (le navigateur y met un <br>) s'ecrit comme Word : sans espace insecable, il disparaitrait a la fabrication.
    const vide = (nom === 'p' || nom === 'li') && e.querySelector('br') !== null && !/[^\u200B\s]/.test(e.textContent ?? '') && !e.querySelector('[data-rv-j], img, table')
    let attributs = ''
    for (const a of Array.from(e.attributes)) {
      if (a.name.startsWith('data-rv-') || a.name === 'contenteditable') continue
      if (a.name === 'src' && e.hasAttribute('data-rv-src')) attributs += ` src="${attribut(e.getAttribute('data-rv-src') ?? '')}"`
      else attributs += ` ${a.name}="${attribut(a.value)}"`
    }
    return Vides.has(nom) ? `<${nom}${attributs}>` : `<${nom}${attributs}>${vide ? '<o:p>&nbsp;</o:p>' : enfants(e)}</${nom}>`
  }
  return enfants(racine)
}

// Le retour chariot d'un attribut (« &#13; » du texte de remplacement d'une image Word) : ecrit tel quel, le navigateur le relirait en saut de ligne.
const attribut = (v: string) => v.replace(/&/g, '&amp;').replace(/"/g, '&quot;').replace(/\u00A0/g, '&nbsp;').replace(/\r/g, '&#13;')

// ------------------------------------------------------------------ les passages remplis par le dossier

/** Les reperes d'un document, dans l'ordre : sont-ils entiers et emboites (« {~ … {¤ … ¤} … ~} ») ? Sinon la fusion avalerait la suite. */
export function reperesEntiers(racine: ParentNode, jetons: readonly Jeton[]): boolean {
  let etape = false
  let operation = false
  for (const e of racine.querySelectorAll('[data-rv-j]')) {
    const j = jetons[Number(e.getAttribute('data-rv-j'))]
    if (!j?.sens) {
      if (j?.genre === 'champ' && !operation) return false
      continue
    }
    if (j.sens === 'etape' && !etape) etape = true
    else if (j.sens === 'fin-etape' && etape && !operation) etape = false
    else if (j.sens === 'operation' && etape && !operation) operation = true
    else if (j.sens === 'fin-operation' && operation) operation = false
    else return false
  }
  return !etape && !operation
}

/** L'etape et l'operation ouvertes a un endroit du document (le curseur) ; vide hors de tout passage. */
export function passageA(racine: ParentNode, jetons: readonly Jeton[], lieu: Range): { etape?: string; operation?: string } {
  let etape: string | undefined
  let operation: string | undefined
  for (const e of racine.querySelectorAll('[data-rv-j]')) {
    if (lieu.comparePoint(e, 0) > 0) break
    const j = jetons[Number(e.getAttribute('data-rv-j'))]
    if (j?.sens === 'etape') { etape = j.nom; operation = undefined }
    else if (j?.sens === 'fin-etape') { etape = undefined; operation = undefined }
    else if (j?.sens === 'operation') operation = j.nom
    else if (j?.sens === 'fin-operation') operation = undefined
  }
  return { ...(etape !== undefined ? { etape } : {}), ...(operation !== undefined ? { operation } : {}) }
}

// ------------------------------------------------------------------ le document rempli, rapporte aux pastilles

/** Ce que la lettre remplie dit de chaque jeton : la valeur de ses occurrences (html), et le nombre de fois ou chaque passage sort. */
export interface Valeurs { champs: ReadonlyMap<number, string[]>; passages: ReadonlyMap<number, number> }

export function lireValeurs(corpsRempli: string): Valeurs {
  const doc = new DOMParser().parseFromString(`<html><head></head><body>${corpsRempli}</body></html>`, 'text/html')
  const champs = new Map<number, string[]>()
  doc.querySelectorAll('[data-rv-i]').forEach((e) => {
    const n = Number(e.getAttribute('data-rv-i'))
    champs.set(n, [...(champs.get(n) ?? []), e.innerHTML])
  })
  const passages = new Map<number, number>()
  doc.querySelectorAll('[data-rv-b]').forEach((e) => {
    const n = Number(e.getAttribute('data-rv-b'))
    passages.set(n, (passages.get(n) ?? 0) + 1)
  })
  return { champs, passages }
}

/** Remet les passages absents a la vue (avant de les recalculer, ou de rendre le document). */
export function montrerAbsents(racine: ParentNode) {
  racine.querySelectorAll('[data-rv-lie]').forEach((e) => {
    const parent = e.parentNode
    e.replaceWith(...Array.from(e.childNodes))
    parent?.normalize()
  })
  racine.querySelectorAll('[data-rv-absent]').forEach((e) => e.removeAttribute('data-rv-absent'))
}

/** Pose dans chaque pastille la valeur du dossier, et cache ce que le dossier ne remplit pas : sur le papier, un passage sans donnees ne sort pas.
 *  <c>valeurs</c> null : sans dossier, chaque champ montre son nom et rien n'est cache. */
export function poserValeurs(racine: HTMLElement, jetons: readonly Jeton[], valeurs: Valeurs | null) {
  montrerAbsents(racine)
  const pastilles = Array.from(racine.querySelectorAll<HTMLElement>('[data-rv-j]'))
  for (const e of pastilles) {
    const n = Number(e.getAttribute('data-rv-j'))
    const j = jetons[n]
    if (!j || j.genre === 'repere') continue
    const occurrences = valeurs?.champs.get(n)
    // Pose depuis que le serveur a rempli la lettre : la pastille garde ce qu'elle montre.
    if (valeurs && !occurrences) { e.classList.remove('rv-vide'); continue }
    const html = occurrences ? occurrences[0]! : `[${j.nom}]`
    if (e.innerHTML !== html) e.innerHTML = html
    const vide = occurrences !== undefined && (e.textContent ?? '').trim().length === 0 && !e.querySelector('img')
    e.classList.toggle('rv-vide', vide)
    e.title = titre(j) + (vide ? ' — vide dans ce dossier' : (occurrences?.length ?? 0) > 1 ? ` — ${occurrences!.length} fois dans ce dossier` : '')
  }
  if (!valeurs) return
  pastilles.forEach((debut, i) => {
    const n = Number(debut.getAttribute('data-rv-j'))
    const j = jetons[n]
    if ((j?.sens !== 'etape' && j?.sens !== 'operation') || (valeurs.passages.get(n) ?? 0) > 0) return
    const fermeture = j.sens === 'etape' ? 'fin-etape' : 'fin-operation'
    const fin = pastilles.slice(i + 1).find((e) => jetons[Number(e.getAttribute('data-rv-j'))]?.sens === fermeture)
    if (fin) cacherEntre(racine, debut, fin)
  })
}

/** Cache tout ce qui se trouve entre deux reperes : un element entier par un attribut, un texte par une enveloppe (jamais ecrits). */
function cacherEntre(racine: Node, debut: Node, fin: Node) {
  const suivant = (n: Node): Node | null => {
    for (let c: Node | null = n; c && c !== racine; c = c.parentNode) if (c.nextSibling) return c.nextSibling
    return null
  }
  let n = suivant(debut)
  while (n && n !== fin) {
    if (n.contains(fin)) { n = n.firstChild; continue }
    const apres = suivant(n)
    if (n.nodeType === Node.ELEMENT_NODE) (n as Element).setAttribute('data-rv-absent', '')
    else if (n.nodeType === Node.TEXT_NODE && (n.nodeValue ?? '').length > 0) {
      const lien = n.ownerDocument!.createElement('span')
      lien.setAttribute('data-rv-lie', '')
      lien.setAttribute('data-rv-absent', '')
      ;(n as Text).replaceWith(lien)
      lien.append(n)
    }
    n = apres
  }
}

// ------------------------------------------------------------------ les paragraphes et leurs changements

/** Le contenu de chaque paragraphe du modele, tel qu'il s'ecrit, par son rang (data-rv-p : celui du serveur, ModelesCourriers.Paragraphes). */
export function paragraphes(racine: ParentNode, jetons: readonly Jeton[]): Map<number, string> {
  const m = new Map<number, string>()
  racine.querySelectorAll('p[data-rv-p]').forEach((p) => m.set(Number(p.getAttribute('data-rv-p')), ecrireModele(p, jetons)))
  return m
}

export interface Changements { modifies: number[]; retires: number[]; ajoutes: number }

/** Ce qui a change depuis la version de depart : les paragraphes modifies et retires (leur rang), le nombre d'ajoutes. */
export function changements(depart: ReadonlyMap<number, string>, racine: ParentNode, jetons: readonly Jeton[]): Changements {
  const actuels = paragraphes(racine, jetons)
  const modifies = [...actuels].filter(([rang, html]) => depart.has(rang) && depart.get(rang) !== html).map(([rang]) => rang)
  const retires = [...depart.keys()].filter((rang) => !actuels.has(rang))
  const ajoutes = Array.from(racine.querySelectorAll('p:not([data-rv-p]), li:not([data-rv-l])')).filter((e) => !e.closest('[data-rv-ajout]')).length
  return { modifies, retires, ajoutes }
}

const pluriel = (n: number, mot: string) => `${n} ${mot}${n > 1 ? 's' : ''}`

/** « 2 paragraphes modifiés, 1 ajouté » : le resume d'une version. */
export function resume(c: Changements): string {
  const m: string[] = []
  if (c.modifies.length > 0) m.push(`${pluriel(c.modifies.length, 'paragraphe')} modifié${c.modifies.length > 1 ? 's' : ''}`)
  if (c.retires.length > 0) m.push(`${c.retires.length} retiré${c.retires.length > 1 ? 's' : ''}`)
  if (c.ajoutes > 0) m.push(`${c.ajoutes} ajouté${c.ajoutes > 1 ? 's' : ''}`)
  return m.length > 0 ? m.join(', ') : 'mise en forme modifiée'
}

/** Sans accent ni majuscule, pour filtrer une liste. */
export const plier = (texte: string) => texte.normalize('NFD').replace(/[\u0300-\u036f]/g, '').toLowerCase()
