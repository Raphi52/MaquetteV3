// L'EDITEUR D'UN COURRIER : la feuille ou l'agent ecrit (ecran « Modèles de courriers », conv-3072). Il tient le document du modele (modele.ts), sa mise en page
// (page.ts) et les gestes : ecrire, gras, italique, souligne, listes, champs (« { »), copier, annuler. L'ecran React (EcranModelesCourriers.tsx) porte les
// boutons, les panneaux et les appels au serveur ; il lit l'etat par les rappels.
//
// Trois gardes :
//  - un PASSAGE rempli par le dossier (« {~ … ~} ») ne perd jamais son debut sans sa fin : la fusion avalerait la suite de la lettre. Un geste qui le
//    casserait est annule, et l'agent le voit ;
//  - ANNULER est le notre (une photo du document apres chaque geste), pas celui du navigateur, qui ne connait ni nos listes ni nos champs ;
//  - on COLLE du texte, jamais les styles d'un autre logiciel ; un morceau copie ici garde ses champs.

import {
  changements, ecrireModele, lireModele, lireValeurs, montrerAbsents, paragraphes, passageA, pastille, poserValeurs, reperesEntiers,
  type Changements, type Jeton, type Valeurs,
} from './modele'
import { creerFeuille, mettreEnPage, poserEntete, type Feuille } from './page'

/** Un champ que l'agent peut poser : une donnee du dossier, une balise du greffe, ou une image du greffe. */
export interface ChampAPoser {
  cle: string
  libelle: string
  valeur: string
  groupe: 'Dossier' | 'Greffe' | 'Images'
  donnee?: { etape: string; operation: string; ult: string }
  brut?: string
  image?: string
}

export interface MenuChamps { filtre: string; haut: number; gauche: number }

export interface Rappels {
  /** Le texte a change (apres la mise en page). */
  change: () => void
  menu: (m: MenuChamps | null) => void
  /** Une touche alors que la liste des champs est ouverte ; vrai : l'ecran l'a prise. */
  toucheMenu: (touche: string) => boolean
  dire: (message: string) => void
  /** Le gras, l'italique, le souligne et la liste au curseur, pour les boutons. */
  style: (s: StyleAuCurseur) => void
}

export interface StyleAuCurseur { gras: boolean; italique: boolean; souligne: boolean; puces: boolean; numeros: boolean }

const Interne = 'application/x-rig-courrier'
interface Photo { html: string; debut: number[] | null }

export class Editeur {
  private readonly f: Feuille
  private jetons: Jeton[] = []
  private depart = new Map<number, string>()
  private entier = true
  private valeurs: Valeurs | null = null
  private photos: Photo[] = []
  private rang = -1
  private derniereFrappe = 0
  private dernierType = ''
  private lieu: Range | null = null
  private menuOuvert: MenuChamps | null = null
  private readonly surSelection = () => this.suivreSelection()

  constructor(private readonly hote: HTMLElement, styles: string, private readonly rappels: Rappels) {
    this.f = creerFeuille(hote, styles)
    this.f.lettre.classList.add('rv-ecran')
    const c = this.f.corps
    c.setAttribute('role', 'textbox')
    c.setAttribute('aria-multiline', 'true')
    c.setAttribute('aria-label', 'Texte de la lettre')
    c.addEventListener('beforeinput', (e) => this.avantSaisie(e as InputEvent))
    c.addEventListener('input', (e) => this.apresSaisie((e as InputEvent).inputType ?? ''))
    c.addEventListener('keydown', (e) => this.touche(e))
    c.addEventListener('copy', (e) => this.copier(e, false))
    c.addEventListener('cut', (e) => this.copier(e, true))
    c.addEventListener('paste', (e) => this.coller(e))
    c.addEventListener('blur', () => this.fermerMenu())
    c.addEventListener('drop', (e) => e.preventDefault())
    // Un lien du modele (« https://formalites… ») se lit, il ne s'ouvre pas pendant qu'on ecrit.
    c.addEventListener('click', (e) => { if ((e.target as Element | null)?.closest?.('a')) e.preventDefault() })
    document.addEventListener('selectionchange', this.surSelection)
  }

  detruire() {
    document.removeEventListener('selectionchange', this.surSelection)
  }

  // ---------------------------------------------------------------- le document

  /** Ouvre un texte : celui du modele (il devient le depart des comparaisons), ou une version retablie, une saisie revenue (<c>garderDepart</c>) ;
   *  <c>rangs</c> : ceux que ses paragraphes avaient (<see>rangs()</see>). */
  ouvrir(corps: string, images: ReadonlyMap<string, string>, modifiable: boolean, garderDepart = false, rangs?: readonly (number | null)[]) {
    const lu = lireModele(corps)
    if (garderDepart) this.adopter(lu.corps, lu.jetons)
    else this.jetons = lu.jetons
    this.f.images = new Map(images)
    this.f.corps.replaceChildren(...Array.from(lu.corps.childNodes).map((n) => document.importNode(n, true)))
    // Le curseur ne doit pas entrer dans une tabulation : ce qu'on y taperait ne se verrait pas.
    this.f.corps.querySelectorAll('[style*="mso-tab-count"]').forEach((t) => t.setAttribute('contenteditable', 'false'))
    this.entier = reperesEntiers(this.f.corps, this.jetons)
    if (garderDepart) { if (!this.poserRangs(rangs)) this.rapprocher() }
    else {
      this.depart = paragraphes(this.f.corps, this.jetons)
      this.photos = []
      this.rang = -1
    }
    this.f.corps.setAttribute('contenteditable', modifiable ? 'true' : 'false')
    this.dessiner()
    this.photographier('ouvrir')
  }

  /** Ajoute les jetons d'un autre texte a ceux du document (version retablie, morceau colle) : les photos d'avant gardent leurs numeros. */
  private adopter(racine: ParentNode, jetons: readonly Jeton[]) {
    const debut = this.jetons.length
    this.jetons.push(...jetons)
    racine.querySelectorAll('[data-rv-j]').forEach((x) => x.setAttribute('data-rv-j', String(debut + Number(x.getAttribute('data-rv-j')))))
    jetons.forEach((j, i) => { if (j.sens === 'etape' || j.sens === 'operation') this.connaitre(debut + i) })
  }

  /** Une version retablie a son propre compte de paragraphes : chacun reprend le rang du meme paragraphe dans la version de depart (le serveur ne
   *  connait que ces rangs), par son texte si leur nombre differe ; un paragraphe sans pareil est neuf. */
  private rapprocher() {
    const ps = Array.from(this.f.corps.querySelectorAll('p[data-rv-p]'))
    if (ps.length === this.depart.size) return
    const libres = [...this.depart]
    for (const p of ps) {
      const html = ecrireModele(p, this.jetons)
      const i = libres.findIndex(([, d]) => d === html)
      if (i < 0) { p.removeAttribute('data-rv-p'); continue }
      p.setAttribute('data-rv-p', String(libres[i]![0]))
      libres.splice(0, i + 1)
    }
  }

  private blocs(): Element[] {
    return Array.from(this.f.corps.querySelectorAll('p, li')).filter((e) => !e.closest('[data-rv-ajout]'))
  }

  /** Le rang de chaque paragraphe dans la version de depart, et 0 pour un point de liste qui y etait ; null : ajoute par l'agent. */
  rangs(): (number | null)[] {
    return this.blocs().map((e) => (e.localName === 'li' ? (e.hasAttribute('data-rv-l') ? 0 : null)
      : e.hasAttribute('data-rv-p') ? Number(e.getAttribute('data-rv-p')) : null))
  }

  private poserRangs(rangs: readonly (number | null)[] | undefined): boolean {
    const blocs = this.blocs()
    if (rangs?.length !== blocs.length) return false
    blocs.forEach((e, i) => {
      const attribut = e.localName === 'li' ? 'data-rv-l' : 'data-rv-p'
      const rang = rangs[i]
      if (rang === null || rang === undefined) e.removeAttribute(attribut)
      else e.setAttribute(attribut, attribut === 'data-rv-l' ? '' : String(rang))
    })
    return true
  }

  /** La lettre remplie par le serveur avec le dossier choisi (null : sans dossier, les champs montrent leur nom). */
  remplir(lettre: { corps: string; entete: string | null; images: ReadonlyMap<string, string> } | null, sansDossier: boolean) {
    for (const [nom, d] of lettre?.images ?? []) this.f.images.set(nom, d)
    this.valeurs = lettre ? lireValeurs(lettre.corps) : null
    if (sansDossier && this.valeurs) this.valeurs = null
    poserEntete(this.f, lettre?.entete ?? null)
    this.gardantLeCurseur(() => {
      poserValeurs(this.f.corps, this.jetons, this.valeurs)
      if (this.valeurs === null && lettre) this.poserConnues(lireValeurs(lettre.corps))
    })
    this.dessiner()
  }

  /** Sans dossier, les balises du greffe et les images ont quand meme leur valeur. */
  private poserConnues(v: Valeurs) {
    this.f.corps.querySelectorAll<HTMLElement>('[data-rv-j]').forEach((e) => {
      const n = Number(e.getAttribute('data-rv-j'))
      const g = this.jetons[n]?.genre
      const html = v.champs.get(n)?.[0]
      if ((g === 'balise' || g === 'image') && html) e.innerHTML = html
    })
  }

  private dessiner() {
    mettreEnPage(this.f)
  }

  get pages() { return this.f.pages }
  get geometrie() { return this.f.geo }

  /** Le texte du modele, tel qu'il s'enregistre. */
  corps(): string {
    return ecrireModele(this.f.corps, this.jetons)
  }

  /** Le meme, numerote pour le serveur qui le remplit (modele.ts, Usage). */
  corpsARemplir(): string {
    return ecrireModele(this.f.corps, this.jetons, 'remplir')
  }

  /** Le contenu d'un paragraphe, par son rang dans la version de depart ; null s'il n'y est plus. */
  paragraphe(rang: number): string | null {
    const p = this.f.corps.querySelector(`p[data-rv-p="${rang}"]`)
    return p ? ecrireModele(p, this.jetons) : null
  }

  changements(): Changements {
    return changements(this.depart, this.f.corps, this.jetons)
  }

  /** Marque les paragraphes communs a d'autres modeles et ceux qui ont change (montres par « Afficher les repères »). */
  marquer(communs: ReadonlyMap<number, number>, modifies: readonly number[]) {
    this.f.corps.querySelectorAll('p[data-rv-p]').forEach((p) => {
      const rang = Number(p.getAttribute('data-rv-p'))
      const n = communs.get(rang)
      if (n) p.setAttribute('data-rv-commun', String(n))
      else p.removeAttribute('data-rv-commun')
      if (modifies.includes(rang)) p.setAttribute('data-rv-modifie', '')
      else p.removeAttribute('data-rv-modifie')
    })
  }

  reperes(montrer: boolean) {
    this.f.lettre.classList.toggle('rv-reperes', montrer)
    this.dessiner()
  }

  /** Les passages qui sortent plusieurs fois sur le papier avec ce dossier (l'ecran n'en montre que le premier) : le plus grand nombre. */
  repetitions(): number {
    return Math.max(1, ...Array.from(this.valeurs?.passages ?? []).map(([, n]) => n))
  }

  /** Le nom de chaque champ, par le numero que porte la lettre remplie (data-rv-i). */
  nomsDesChamps(): Map<number, string> {
    return new Map(this.jetons.map((j, n) => [n, j.nom.replace(/^'|'$/g, '')]))
  }

  // ---------------------------------------------------------------- la selection

  private selection(): Selection | null {
    const r = this.f.racine as ShadowRoot & { getSelection?: () => Selection | null }
    return r.getSelection?.() ?? document.getSelection()
  }

  /** L'endroit ou l'agent ecrit : la selection, sinon la derniere connue, sinon la fin de la lettre. */
  private ici(): Range {
    const s = this.selection()
    if (s && s.rangeCount > 0 && this.f.corps.contains(s.getRangeAt(0).commonAncestorContainer)) return s.getRangeAt(0)
    if (this.lieu && this.f.corps.contains(this.lieu.startContainer) && this.lieu.startContainer.isConnected) return this.lieu
    const r = document.createRange()
    const ps = Array.from(this.f.corps.querySelectorAll('p')).filter((p) => (p.textContent ?? '').trim().length > 0)
    r.selectNodeContents(ps[ps.length - 1] ?? this.f.corps)
    r.collapse(false)
    return r
  }

  private poserSelection(r: Range) {
    const s = this.selection()
    s?.removeAllRanges()
    s?.addRange(r)
    this.lieu = r.cloneRange()
  }

  private suivreSelection() {
    const s = this.selection()
    if (!s || s.rangeCount === 0) return
    const r = s.getRangeAt(0)
    if (!this.f.corps.contains(r.commonAncestorContainer)) return
    this.lieu = r.cloneRange()
    const etat = (c: string) => { try { return document.queryCommandState?.(c) ?? false } catch { return false } }
    const n = r.startContainer
    const li = (n.nodeType === Node.ELEMENT_NODE ? n as Element : n.parentElement)?.closest('li')
    this.rappels.style({ gras: etat('bold'), italique: etat('italic'), souligne: etat('underline'), puces: li?.parentElement?.localName === 'ul',
      numeros: li?.parentElement?.localName === 'ol' })
  }

  private chemin(n: Node, decalage: number): number[] {
    const c = [decalage]
    for (let x: Node | null = n; x && x !== this.f.corps; x = x.parentNode) c.unshift(Array.prototype.indexOf.call(x.parentNode?.childNodes ?? [], x))
    return c
  }

  private retrouver(c: number[] | null): Range | null {
    if (!c) return null
    let n: Node = this.f.corps
    for (const i of c.slice(0, -1)) {
      const e = n.childNodes[i]
      if (!e) return null
      n = e
    }
    const max = n.nodeType === Node.TEXT_NODE ? (n.nodeValue ?? '').length : n.childNodes.length
    const r = document.createRange()
    r.setStart(n, Math.min(c[c.length - 1] ?? 0, max))
    r.collapse(true)
    return r
  }

  /** Fait un changement qui peut deplacer les noeuds (enveloppes des passages absents) sans perdre le curseur : un temoin le garde. */
  private gardantLeCurseur(faire: () => void) {
    const s = this.selection()
    const dedans = s && s.rangeCount > 0 && this.f.corps.contains(s.getRangeAt(0).startContainer) ? s.getRangeAt(0) : null
    const n = dedans?.startContainer
    const o = dedans?.startOffset ?? 0
    faire()
    if (!n || !n.isConnected) return
    const r = document.createRange()
    r.setStart(n, Math.min(o, n.nodeType === Node.TEXT_NODE ? (n.nodeValue ?? '').length : n.childNodes.length))
    r.collapse(true)
    this.poserSelection(r)
  }

  // ---------------------------------------------------------------- annuler, retablir

  private photographier(type: string) {
    const maintenant = Date.now()
    const enchaine = type === 'insertText' && this.dernierType === 'insertText' && maintenant - this.derniereFrappe < 900 && this.rang > 0
    this.derniereFrappe = maintenant
    this.dernierType = type
    const s = this.selection()
    const r = s && s.rangeCount > 0 && this.f.corps.contains(s.getRangeAt(0).startContainer) ? s.getRangeAt(0) : null
    const photo: Photo = { html: this.f.corps.innerHTML, debut: r ? this.chemin(r.startContainer, r.startOffset) : null }
    if (this.photos[this.rang]?.html === photo.html) return
    this.photos = this.photos.slice(0, enchaine ? this.rang : this.rang + 1)
    this.photos.push(photo)
    if (this.photos.length > 120) this.photos.shift()
    this.rang = this.photos.length - 1
  }

  private revenir(rang: number): boolean {
    const p = this.photos[rang]
    if (!p) return false
    this.rang = rang
    // Lu comme le modele (sans doctype) : « innerHTML » sortirait un tableau de son paragraphe.
    this.f.corps.replaceChildren(...feuillets(p.html))
    this.dernierType = ''
    // Le dossier a pu changer depuis la photo : ses valeurs, pas celles d'alors.
    if (this.valeurs) poserValeurs(this.f.corps, this.jetons, this.valeurs)
    this.dessiner()
    const r = this.retrouver(p.debut)
    if (r) this.poserSelection(r)
    return true
  }

  get peutAnnuler() { return this.rang > 0 }
  get peutRetablir() { return this.rang < this.photos.length - 1 }

  annuler() { if (this.peutAnnuler && this.revenir(this.rang - 1)) this.rappels.change() }
  retablir() { if (this.peutRetablir && this.revenir(this.rang + 1)) this.rappels.change() }

  // ---------------------------------------------------------------- ecrire

  private avantSaisie(e: InputEvent) {
    if (e.inputType === 'historyUndo') { e.preventDefault(); this.annuler(); return }
    if (e.inputType === 'historyRedo') { e.preventDefault(); this.retablir(); return }
    if (e.inputType !== 'insertText' || !e.data) return
    // « { » ouvre la liste des champs, et la liste ouverte prend les caracteres pour son filtre. Pas a l'appui de la touche : « { » vient d'AltGr+4 en
    // AZERTY, d'une touche morte, d'une methode de saisie ou d'un message sans appui de touche (mesure le 21/12/2026 dans l'application).
    if (this.menuOuvert) {
      e.preventDefault()
      this.menuOuvert = { ...this.menuOuvert, filtre: this.menuOuvert.filtre + e.data }
      this.rappels.menu(this.menuOuvert)
    } else if (e.data === '{') {
      e.preventDefault()
      this.ouvrirMenu()
    }
  }

  private apresSaisie(type: string) {
    // Un paragraphe coupe en deux : le second garde les attributs du premier, donc son rang ; il est neuf.
    const vus = new Set<string>()
    this.f.corps.querySelectorAll('p[data-rv-p]').forEach((p) => {
      const rang = p.getAttribute('data-rv-p')!
      if (vus.has(rang)) for (const a of ['data-rv-p', 'data-rv-commun', 'data-rv-modifie']) p.removeAttribute(a)
      vus.add(rang)
    })
    if (this.entier && !reperesEntiers(this.f.corps, this.jetons)) {
      const p = this.photos[this.rang]
      if (p) this.revenir(this.rang)
      this.rappels.dire('Ce geste aurait coupé en deux un passage rempli par le dossier : il est annulé. Sélectionnez le passage entier, ou affichez les repères pour le voir.')
      return
    }
    this.dessiner()
    this.photographier(type)
    this.rappels.change()
  }

  private touche(e: KeyboardEvent) {
    if (this.menuOuvert) {
      if (e.key === 'Backspace') {
        e.preventDefault()
        if (this.menuOuvert.filtre.length === 0) this.fermerMenu()
        else {
          this.menuOuvert = { ...this.menuOuvert, filtre: this.menuOuvert.filtre.slice(0, -1) }
          this.rappels.menu(this.menuOuvert)
        }
      } else if (e.key === 'Escape') { e.preventDefault(); this.fermerMenu() }
      else if (this.rappels.toucheMenu(e.key)) e.preventDefault()
      return
    }
    const ctrl = (e.ctrlKey || e.metaKey) && !e.altKey
    const c = e.key.toLowerCase()
    if (ctrl && c === 'z') { e.preventDefault(); if (e.shiftKey) this.retablir(); else this.annuler() }
    else if (ctrl && c === 'y') { e.preventDefault(); this.retablir() }
    else if (ctrl && c === 'b') { e.preventDefault(); this.commande('gras') }
    else if (ctrl && c === 'i') { e.preventDefault(); this.commande('italique') }
    else if (ctrl && c === 'u') { e.preventDefault(); this.commande('souligne') }
    else if (e.key === 'Tab' && !ctrl) {
      e.preventDefault()
      if (!e.shiftKey) this.tabulation()
    }
  }

  /** Une tabulation comme Word les ecrit (page.ts lui donne sa largeur). */
  private tabulation() {
    const t = document.createElement('span')
    t.setAttribute('style', 'mso-tab-count:1')
    t.setAttribute('contenteditable', 'false')
    t.textContent = '\u00A0\u00A0\u00A0\u00A0\u00A0\u00A0 '
    this.inserer([t])
  }

  private inserer(noeuds: Node[]) {
    const r = this.ici()
    r.deleteContents()
    for (const n of noeuds.slice().reverse()) r.insertNode(n)
    const apres = document.createRange()
    apres.setStartAfter(noeuds[noeuds.length - 1]!)
    apres.collapse(true)
    this.f.corps.focus({ preventScroll: true })
    this.poserSelection(apres)
    this.apresSaisie('inserer')
  }

  // ---------------------------------------------------------------- la mise en forme

  commande(c: 'gras' | 'italique' | 'souligne' | 'puces' | 'numeros') {
    const r = this.ici().cloneRange()
    this.f.corps.focus({ preventScroll: true })
    this.poserSelection(r)
    if (c === 'puces' || c === 'numeros') this.basculerListe(c === 'numeros')
    else {
      // Des balises <b>, <i>, <u> : celles de Word. L'evenement « input » du navigateur fait la suite (apresSaisie).
      document.execCommand('styleWithCSS', false, 'false')
      document.execCommand(c === 'gras' ? 'bold' : c === 'italique' ? 'italic' : 'underline')
    }
    this.suivreSelection()
  }

  /** Les paragraphes choisis en liste a puces ou numerotee ; deja en liste de cette sorte, ils en sortent. */
  basculerListe(numeros: boolean) {
    const r = this.ici()
    const blocs = Array.from(this.f.corps.querySelectorAll<HTMLElement>('p, li')).filter((b) => (
      !b.closest('[data-rv-absent], [data-rv-ajout]') && !(b.localName === 'p' && b.closest('li')) && r.intersectsNode(b)
      && !(b.textContent === '' && b.children.length === 0)))
    // Une selection qui s'arrete au tout debut d'un paragraphe ne le prend pas.
    const choisis = blocs.length > 1 ? blocs.filter((b, i) => i < blocs.length - 1 || !(r.endOffset === 0 && b.contains(r.endContainer) && !b.contains(r.startContainer))) : blocs
    if (choisis.length === 0) return
    const sorte = numeros ? 'ol' : 'ul'
    const premier = r.startContainer
    const o = r.startOffset
    const refaire = (b: HTMLElement, nom: 'p' | 'li') => {
      const e = document.createElement(nom)
      for (const a of ['class', 'style', 'align']) if (b.hasAttribute(a)) e.setAttribute(a, b.getAttribute(a)!)
      e.append(...Array.from(b.childNodes))
      return e
    }
    if (choisis.every((b) => b.localName === 'li' && b.parentElement?.localName === sorte)) {
      for (const li of choisis) {
        const liste = li.parentElement!
        const p = refaire(li, 'p')
        // La liste est coupee autour du paragraphe qui en sort.
        const suite = liste.cloneNode(false) as HTMLElement
        while (li.nextSibling) suite.append(li.nextSibling)
        li.remove()
        liste.after(p)
        if (suite.children.length > 0) p.after(suite)
        if (liste.children.length === 0) liste.remove()
      }
    } else {
      let liste: HTMLElement | null = null
      for (const b of choisis) {
        if (b.localName === 'li') {
          const parent = b.parentElement!
          if (parent.localName !== sorte) {
            const neuve = document.createElement(sorte)
            neuve.append(...Array.from(parent.childNodes))
            parent.replaceWith(neuve)
          }
          liste = null
          continue
        }
        if (!liste || liste.nextElementSibling !== b) {
          liste = document.createElement(sorte)
          b.before(liste)
        }
        const li = refaire(b, 'li')
        liste.append(li)
        b.remove()
      }
    }
    if (premier.isConnected) {
      const c = document.createRange()
      c.setStart(premier, Math.min(o, premier.nodeType === Node.TEXT_NODE ? (premier.nodeValue ?? '').length : premier.childNodes.length))
      c.collapse(true)
      this.poserSelection(c)
    }
    this.apresSaisie('liste')
  }

  // ---------------------------------------------------------------- les champs

  ouvrirMenu() {
    const r = this.ici()
    this.lieu = r.cloneRange()
    const boites = typeof r.getClientRects === 'function' ? Array.from(r.getClientRects()) : []
    const n = r.startContainer
    const e = n.nodeType === Node.ELEMENT_NODE ? n as Element : n.parentElement
    const b = boites[0] ?? e?.getBoundingClientRect() ?? this.f.corps.getBoundingClientRect()
    this.menuOuvert = { filtre: '', haut: b.bottom, gauche: b.left }
    this.rappels.menu(this.menuOuvert)
  }

  fermerMenu() {
    if (!this.menuOuvert) return
    this.menuOuvert = null
    this.rappels.menu(null)
  }

  /** Pose un champ au curseur : la donnee du dossier avec le passage qui la lit, ou la balise du greffe. Dans un passage d'une autre operation, la
   *  donnee ne serait jamais remplie : l'agent est prevenu et rien n'est pose. */
  poserChamp(champ: ChampAPoser): boolean {
    this.fermerMenu()
    const lieu = this.lieu && this.f.corps.contains(this.lieu.startContainer) ? this.lieu : this.ici()
    const autour = passageA(this.f.corps, this.jetons, lieu)
    const neufs: Jeton[] = []
    if (champ.donnee) {
      const { etape, operation, ult } = champ.donnee
      const j: Jeton = { brut: `[${ult}]`, genre: 'champ', nom: ult, etape, operation }
      const op = [{ brut: `{¤ ${operation} ¤`, genre: 'repere', sens: 'operation', nom: operation, etape }, j,
        { brut: '¤}', genre: 'repere', sens: 'fin-operation', nom: operation, etape }] as Jeton[]
      if (autour.etape === undefined) {
        neufs.push({ brut: `{~ ${etape} ~`, genre: 'repere', sens: 'etape', nom: etape }, ...op, { brut: '~}', genre: 'repere', sens: 'fin-etape', nom: etape })
      } else if (autour.etape === etape && autour.operation === operation) neufs.push(j)
      else if (autour.etape === etape && autour.operation === undefined) neufs.push(...op)
      else {
        this.rappels.dire(`Le curseur est dans un passage rempli par « ${autour.operation ?? autour.etape} » : « ${champ.libelle} » n’y serait jamais rempli. Placez-le hors de ce passage (affichez les repères pour le voir).`)
        return false
      }
    } else if (champ.brut) neufs.push({ brut: champ.brut, genre: champ.groupe === 'Images' ? 'image' : 'balise', nom: champ.libelle })
    const noeuds = neufs.map((j) => {
      this.jetons.push(j)
      const e = pastille(document, j, this.jetons.length - 1)
      if (j.genre !== 'repere') {
        if (champ.image) {
          const img = document.createElement('img')
          img.src = champ.image
          img.height = 90
          e.replaceChildren(img)
        } else e.textContent = champ.valeur || `[${j.nom}]`
      } else if (j.sens === 'etape' || j.sens === 'operation') this.connaitre(this.jetons.length - 1)
      return e
    })
    if (noeuds.length === 0) return false
    this.lieu = lieu
    const s = this.selection()
    if (!s || s.rangeCount === 0 || !this.f.corps.contains(s.getRangeAt(0).commonAncestorContainer)) this.poserSelection(lieu)
    this.inserer(noeuds)
    return true
  }

  /** Un passage pose par l'agent sort une fois tant que le serveur ne l'a pas rempli. */
  private connaitre(n: number) {
    if (this.valeurs) (this.valeurs.passages as Map<number, number>).set(n, 1)
  }

  // ---------------------------------------------------------------- copier, coller

  private copier(e: ClipboardEvent, couper: boolean) {
    const s = this.selection()
    if (!e.clipboardData || !s || s.rangeCount === 0 || s.isCollapsed) return
    const r = s.getRangeAt(0)
    if (!this.f.corps.contains(r.commonAncestorContainer)) return
    e.preventDefault()
    const morceau = document.createElement('div')
    morceau.append(r.cloneContents())
    e.clipboardData.setData('text/plain', s.toString())
    if (reperesEntiers(morceau, this.jetons) || !morceau.querySelector('[data-rv-j]')) {
      montrerAbsents(morceau)
      e.clipboardData.setData(Interne, ecrireModele(morceau, this.jetons))
    }
    if (couper) document.execCommand('delete')
  }

  private coller(e: ClipboardEvent) {
    e.preventDefault()
    const interne = e.clipboardData?.getData(Interne)
    if (interne) {
      const lu = lireModele(interne)
      this.adopter(lu.corps, lu.jetons)
      lu.corps.querySelectorAll('[data-rv-p]').forEach((p) => p.removeAttribute('data-rv-p'))
      if (!lu.corps.querySelector('p, table, ul, ol, div')) {
        this.inserer(Array.from(lu.corps.childNodes).map((n) => document.importNode(n, true)))
        return
      }
      document.execCommand('insertHTML', false, lu.corps.innerHTML)
      return
    }
    const lignes = (e.clipboardData?.getData('text/plain') ?? '').replace(/\r\n?/g, '\n').split('\n')
    lignes.forEach((l, i) => {
      if (i > 0) document.execCommand('insertParagraph')
      if (l) document.execCommand('insertText', false, l)
    })
  }

  /** La derniere place du curseur, pour rouvrir la liste des champs d'un bouton. */
  redonnerLaMain() {
    const r = this.ici().cloneRange()
    this.f.corps.focus({ preventScroll: true })
    this.poserSelection(r)
  }

  get racine() { return this.f.lettre }
  get element() { return this.hote }
}

const feuillets = (html: string): Node[] => (
  Array.from(new DOMParser().parseFromString(`<html><head></head><body>${html}</body></html>`, 'text/html').body.childNodes).map((n) => document.importNode(n, true)))

/** Une lettre remplie, dessinee telle qu'elle s'imprime (impression, « Lettre finale », essai) : la meme mise en page que la feuille ou l'agent ecrit. */
export function dessinerLettre(hote: HTMLElement, styles: string, corps: string, entete: string | null, images: ReadonlyMap<string, string>): Feuille {
  const f = creerFeuille(hote, styles)
  f.images = new Map(images)
  f.corps.replaceChildren(...feuillets(corps))
  poserEntete(f, entete)
  mettreEnPage(f)
  return f
}
