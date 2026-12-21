// Ecran PROC_MODELES_COURRIERS « Modèles de courriers » : ecran NEUF de la V3, EN ESSAI (21/12/2026, conv-3050). Sans origine RIG v2 a
// recopier : RIG v2 faisait modifier le texte d'une maquette dans Word, ce que les greffes ne veulent plus ; son ecran « Édition des
// maquettes » (PROC_EDIT_MAQUETTE, retire de la V3 le 03/12/2026) ne reglait que l'impression.
//
// L'ECRAN EST LA FEUILLE IMPRIMEE (demande du 21/12/2026 : « ce que j'ai a l'ecran doit ressembler exactement a ce qui va sortir de
// l'imprimante ») : l'agent ecrit directement sur la page A4 du modele G38DCARELANCE1 (marges, police, fenetre d'adresse, en-tete :
// modelesCourriers/Feuille.tsx), remplie avec le dossier choisi. L'impression et l'aperçu PDF rendent la MEME feuille par le MEME moteur
// (celui de la page) : rien ne peut changer de ligne entre l'ecran et le papier. Une lettre qui deborde de la page ne s'imprime pas.
//
// Ce que l'essai montre aussi, choisi avec l'utilisateur sur maquettes (conv-3050) :
//  - chaque champ est une PASTILLE qu'on ne casse pas en tapant ; elle montre la valeur du dossier, comme sur le papier ;
//  - « { » ouvre la liste des champs (filtrer en tapant, fleches, Entree) ; « + Champ » fait de meme a la souris ;
//  - un PASSAGE COMMUN (formule de fin et signature, 179 modeles de la base de test) se modifie une fois : a l'enregistrement, l'agent
//    choisit de changer tous les modeles qui l'utilisent ou ce courrier seulement ;
//  - l'ESSAI remplit le modele avec plusieurs dossiers et dit ce qui cloche (champ vide, adresse trop longue, lettre qui ne tient pas sur
//    la page, MESURE sur la feuille rendue) ;
//  - les VERSIONS : chaque enregistrement en garde une, retablie en un clic.
// Rien n'est ecrit en base : les dossiers sont des exemples (modelesCourriers/courrier.ts).

import { useEffect, useLayoutEffect, useMemo, useRef, useState, type KeyboardEvent } from 'react'
import { createPortal } from 'react-dom'
import { appeler } from '../pont'
import {
  Champs, Corps, CourrierInitial, DossiersExemple, Page, creerPastille, differences, essayer, joindre, lireJetons, longueur, nomDossier,
  passage, passagesTouches, pixels, plier, poserJetons, resumeChangements, type Paragraphe, type Version,
} from './modelesCourriers/courrier'
import { Feuille, FeuilleCss, classesParagraphe } from './modelesCourriers/Feuille'

/** Ce que l'agent est invite a essayer ; chaque geste se coche de lui-meme quand il est fait. */
const Essais = [
  { cle: 'champ', texte: 'Tapez « { » dans la lettre et choisissez un champ.' },
  { cle: 'essai', texte: 'Lancez l’essai et ouvrez un dossier à revoir.' },
  { cle: 'commun', texte: 'Modifiez la formule de fin (passage commun).' },
  { cle: 'version', texte: 'Enregistrez une version.' },
  { cle: 'retour', texte: 'Rétablissez une version précédente.' },
  { cle: 'impression', texte: 'Ouvrez l’aperçu PDF : c’est la même feuille, ligne pour ligne.' },
] as const
type CleEssai = (typeof Essais)[number]['cle']

type Onglet = 'guide' | 'essai' | 'versions'

/** La liste des champs ouverte par « { » : ou inserer, le filtre tape, la ligne en surbrillance, sa place dans la zone de la lettre. */
interface MenuChamps { para: string; range: Range; filtre: string; index: number; haut: number; gauche: number }

/** Un curseur a poser apres le rendu : le paragraphe et le nombre de caracteres avant lui (une pastille compte pour un). */
interface Curseur { para: string; position: number }

const Fin = Number.MAX_SAFE_INTEGER

const copier = (ps: readonly Paragraphe[]): Paragraphe[] => ps.map((p) => ({ ...p, jetons: [...p.jetons] }))

/** Un paragraphe sans son passage commun (« ce courrier seulement ») : tout le reste garde. */
const sansPassage = (p: Paragraphe): Paragraphe => ({
  id: p.id, jetons: p.jetons, ...(p.zone ? { zone: p.zone } : {}), ...(p.aDroite ? { aDroite: true } : {}), ...(p.gras ? { gras: true } : {}),
})

const pluriel = (n: number, mot: string) => `${n} ${mot}${n > 1 ? 's' : ''}`

const heure = () => new Date().toLocaleTimeString('fr-FR', { hour: '2-digit', minute: '2-digit' })

/** Deux mesures de debordement egales (au demi-point pres) : rien a redessiner. */
function memesDebords(a: ReadonlyMap<string, number>, b: ReadonlyMap<string, number>): boolean {
  if (a.size !== b.size) return false
  for (const [k, v] of a) if (Math.abs((b.get(k) ?? -1) - v) > 0.5) return false
  return true
}

function placerCurseur(zone: HTMLElement, position: number) {
  const r = document.createRange()
  let reste = position
  let pose = false
  for (const n of Array.from(zone.childNodes)) {
    if (n.nodeType === Node.TEXT_NODE) {
      const l = (n.nodeValue ?? '').length
      if (reste <= l) { r.setStart(n, reste); pose = true; break }
      reste -= l
    } else {
      if (reste === 0) { r.setStartBefore(n); pose = true; break }
      reste -= 1
    }
  }
  if (!pose) r.setStart(zone, zone.childNodes.length)
  r.collapse(true)
  const s = window.getSelection()
  s?.removeAllRanges()
  s?.addRange(r)
}

/** Le nombre de caracteres avant le curseur dans la zone, ou null si le curseur n'y est pas. */
function positionCurseur(zone: HTMLElement): number | null {
  const s = window.getSelection()
  if (!s || s.rangeCount === 0) return null
  const r = s.getRangeAt(0)
  if (!zone.contains(r.startContainer)) return null
  const avant = document.createRange()
  avant.setStart(zone, 0)
  avant.setEnd(r.startContainer, r.startOffset)
  return longueur(lireJetons(avant.cloneContents()))
}

// Les formes de l'ecran autour de la feuille, dans les jetons du theme et du panneau (web/README.md, « Habit des écrans ») ; aucune ne peint
// un panneau. L'IMPRESSION : la feuille a imprimer est hors de l'application (enfant direct de <body>, voir le portail plus bas) et
// n'apparait que pendant une impression demandee ICI (classe rig-mc-imprime posee sur <body> le temps de l'impression) : une impression
// lancee par un autre ecran, cet onglet ouvert, ne sort pas ce courrier. Sa page nommee « courrier » (A4, sans marge : les marges sont
// celles de la feuille) ne change pas les pages des autres impressions.
const Css = `
.rig-proc__corps.rig-mc { grid-template-columns: minmax(0, 1fr) minmax(250px, 320px); grid-template-rows: minmax(0, 1fr); }
@media (max-width: 1000px) { .rig-proc__corps.rig-mc { grid-template-columns: minmax(0, 1fr); grid-template-rows: none; grid-auto-rows: auto; } }
.rig-mc .rig-mc-zone { position: relative; display: flex; flex-direction: column; gap: 8px; }
.rig-mc .rig-mc-defile { flex: 1 1 auto; min-height: 0; overflow: auto; }
.rig-mc .rig-mc-tete { display: flex; align-items: center; flex-wrap: wrap; gap: 6px 10px; }
.rig-mc .rig-mc-aide { margin: 0; font-size: var(--rig-fs-dense); color: var(--rig-texte-2); }
.rig-mc .rig-mc-scene { display: flex; justify-content: center; padding: 12px 0 24px; }
.rig-mc .rig-mc-echelle { flex: none; }
.rig-mc .rig-mc-echelle > div { transform-origin: 0 0; }
.rig-mc .rig-mc-menu { position: absolute; z-index: 5; width: 260px; max-height: 300px; overflow: auto; padding: 4px; border-radius: 12px;
  background: var(--rig-surface); box-shadow: 0 0 0 1px var(--rig-bord), 0 10px 24px -10px var(--rig-texte); }
.rig-mc .rig-mc-menu__filtre { padding: 4px 10px 6px; font-size: var(--rig-fs-dense); color: var(--rig-texte-2); }
.rig-mc .rig-mc-menu button { display: flex; justify-content: space-between; gap: 12px; width: 100%; padding: 5px 10px; border: 0;
  border-radius: 8px; background: transparent; color: var(--rig-texte); font: inherit; text-align: left; cursor: pointer; }
.rig-mc .rig-mc-menu button[aria-selected="true"] { background: color-mix(in srgb, var(--rig-accent) 20%, transparent); }
.rig-mc .rig-mc-menu small { overflow: hidden; text-overflow: ellipsis; white-space: nowrap; color: var(--rig-texte-3); }
.rig-mc .rig-mc-onglets { display: flex; flex-wrap: wrap; gap: 4px; }
.rig-mc .rig-mc-onglets [aria-selected="true"] { color: var(--rig-accent); box-shadow: inset 0 0 0 1.5px var(--rig-accent); }
.rig-mc .rig-mc-liste { display: grid; gap: 6px; margin: 0; padding: 0; list-style: none; }
.rig-mc .rig-mc-ligne { display: grid; gap: 3px; width: 100%; padding: 7px 10px; border: 0; border-radius: 10px; background: transparent;
  color: var(--rig-texte); font: inherit; text-align: left; cursor: pointer; }
.rig-mc .rig-mc-ligne:hover, .rig-mc .rig-mc-ligne[aria-current="true"] { background: color-mix(in srgb, var(--rig-texte) 7%, transparent); }
.rig-mc .rig-mc-ligne__tete { display: flex; justify-content: space-between; align-items: center; gap: 8px; }
.rig-mc .rig-mc-probleme { font-size: var(--rig-fs-dense); color: var(--rig-erreur); }
.rig-mc .rig-mc-dialogue { display: grid; gap: 8px; padding: 10px 12px; border-radius: 12px; box-shadow: inset 0 0 0 1.5px var(--rig-accent); }
.rig-mc .rig-mc-dialogue fieldset { display: grid; gap: 4px; margin: 0; padding: 0; border: 0; }
.rig-mc .rig-mc-dialogue legend { padding: 0; margin-bottom: 4px; }
.rig-mc .rig-mc-mesures { position: absolute; left: -100000px; top: 0; visibility: hidden; pointer-events: none; }
.rig-mc-impression { display: none; page: courrier; }
@page courrier { size: A4; margin: 0; }
@media print {
  html:has(body.rig-mc-imprime), body.rig-mc-imprime { height: auto !important; overflow: visible !important; margin: 0 !important;
    padding: 0 !important; background: none !important; }
  body.rig-mc-imprime > :not(.rig-mc-impression) { display: none !important; }
  body.rig-mc-imprime > .rig-mc-impression { display: block !important; }
}
`

export function EcranModelesCourriers() {
  const [paras, setParas] = useState<Paragraphe[]>(() => copier(CourrierInitial))
  const [versions, setVersions] = useState<Version[]>(() => [{
    numero: 1, auteur: 'Base de test', quand: 'version d’origine', resume: 'le courrier tel qu’il est aujourd’hui', paragraphes: copier(CourrierInitial),
  }])
  // Chaque fois que les zones doivent etre remplies d'ailleurs que par la saisie (coupe, recollage, version retablie, dossier change),
  // elles sont remontees.
  const [montage, setMontage] = useState(0)
  const [choisi, setChoisi] = useState(0)
  const [menu, setMenu] = useState<MenuChamps | null>(null)
  const [curseur, setCurseur] = useState<Curseur | null>(null)
  const [onglet, setOnglet] = useState<Onglet>('guide')
  const [essaiLance, setEssaiLance] = useState(false)
  const [confirmer, setConfirmer] = useState(false)
  const [pourTous, setPourTous] = useState(true)
  const [faits, setFaits] = useState<ReadonlySet<CleEssai>>(new Set())
  const [message, setMessage] = useState<string | null>(null)
  const [repere, setRepere] = useState(false)
  const [echelle, setEchelle] = useState(1)
  const [debords, setDebords] = useState<ReadonlyMap<string, number>>(new Map())
  const [occupe, setOccupe] = useState(false)
  // Le menu tel qu'il est A L'INSTANT : plusieurs caracteres peuvent arriver avant le rendu suivant (frappe rapide, caracteres envoyes par
  // messages a la fenetre), et chacun doit trouver le menu que le precedent a ouvert ou filtre.
  const menuVif = useRef<MenuChamps | null>(null)
  const poserMenu = (m: MenuChamps | null) => {
    menuVif.current = m
    setMenu(m)
  }
  // Le gestionnaire de la saisie du rendu courant, lu par l'ecouteur natif pose une fois sur chaque zone (voir brancher).
  const avantSaisie = useRef<(id: string, e: InputEvent) => void>(() => {})
  const zones = useRef(new Map<string, HTMLDivElement>())
  const cadre = useRef<HTMLElement>(null)
  const defile = useRef<HTMLDivElement>(null)
  const mesures = useRef<HTMLDivElement>(null)
  const dernier = useRef('p7')
  const compteur = useRef(0)

  const reference = versions[versions.length - 1]!.paragraphes
  const diff = useMemo(() => differences(reference, paras), [reference, paras])
  const touches = useMemo(() => passagesTouches(reference, paras), [reference, paras])
  const resultats = useMemo(() => essayer(paras, DossiersExemple, debords), [paras, debords])
  const aRevoir = resultats.filter((r) => r.problemes.length > 0).length
  const dossier = DossiersExemple[choisi] ?? DossiersExemple[0]!
  const debord = debords.get(dossier.numero) ?? 0
  const modifie = diff.changes.size > 0 || diff.retires > 0
  const modelesTouches = touches.reduce((n, code) => n + (passage(code)?.modeles ?? 0), 0)

  const marquer = (cle: CleEssai) => setFaits((f) => (f.has(cle) ? f : new Set([...f, cle])))

  useEffect(() => {
    if (touches.length > 0) setFaits((f) => (f.has('commun') ? f : new Set([...f, 'commun'])))
  }, [touches.length])

  // La feuille a la taille du papier (1 pt = 4/3 px), reduite seulement si la colonne est plus etroite : la reduction ne change que le
  // dessin, pas la mise en page (les lignes coupent aux memes mots).
  useLayoutEffect(() => {
    const el = defile.current
    if (!el || typeof ResizeObserver === 'undefined') return
    const ajuster = () => {
      const place = el.clientWidth - 32
      if (place > 0) setEchelle(Math.min(1, Math.floor((place / pixels(Page.largeur)) * 100) / 100))
    }
    ajuster()
    const suivi = new ResizeObserver(ajuster)
    suivi.observe(el)
    return () => suivi.disconnect()
  }, [])

  // La MESURE : chaque dossier de l'essai a sa feuille cachee (memes regles que la feuille de l'ecran) ; le corps qui passe sous la marge du
  // bas deborde (l'espace apres son dernier paragraphe ne compte pas).
  useLayoutEffect(() => {
    const racine = mesures.current
    if (!racine) return
    const place = Corps.fin - Corps.y
    const suivant = new Map<string, number>()
    racine.querySelectorAll<HTMLElement>('[data-mesure]').forEach((corps) => {
      const hauteur = (corps.offsetHeight * 72) / 96 - 6
      if (hauteur > place + 0.5 && corps.dataset.mesure) suivant.set(corps.dataset.mesure, hauteur - place)
    })
    setDebords((avant) => (memesDebords(avant, suivant) ? avant : suivant))
  }, [paras])

  // Le curseur demande (paragraphe coupe ou recolle) se pose apres le rendu, zones remontees.
  useLayoutEffect(() => {
    if (!curseur) return
    const zone = zones.current.get(curseur.para)
    if (zone) {
      zone.focus()
      placerCurseur(zone, curseur.position)
      zone.scrollIntoView?.({ block: 'nearest' })
    }
    setCurseur(null)
  }, [curseur])

  // La zone d'un paragraphe n'est remplie qu'une fois, a son montage : ensuite c'est l'agent qui l'ecrit, et la recopier ferait sauter
  // son curseur. Son ecouteur « beforeinput » (natif : il donne le caractere insere et le type de saisie) est pose en meme temps.
  const brancher = (p: Paragraphe) => (zone: HTMLDivElement | null) => {
    if (!zone) return
    zones.current.set(p.id, zone)
    if (zone.dataset.pose !== '1') {
      poserJetons(zone, p.jetons, dossier)
      zone.addEventListener('beforeinput', (e) => avantSaisie.current(p.id, e as InputEvent))
      zone.dataset.pose = '1'
    }
  }

  const lire = (id: string) => {
    const zone = zones.current.get(id)
    if (!zone) return
    const jetons = lireJetons(zone)
    setParas((ps) => ps.map((p) => (p.id === id ? { ...p, jetons } : p)))
    setMessage(null)
  }

  const ouvrirMenu = (id: string) => {
    const zone = zones.current.get(id)
    const section = cadre.current
    if (!zone || !section) return
    const s = window.getSelection()
    let range: Range
    if (s && s.rangeCount > 0 && zone.contains(s.getRangeAt(0).startContainer)) range = s.getRangeAt(0).cloneRange()
    else {
      range = document.createRange()
      range.selectNodeContents(zone)
      range.collapse(false)
    }
    const boite = typeof range.getBoundingClientRect === 'function' ? range.getBoundingClientRect() : null
    const repereMenu = boite && (boite.width > 0 || boite.height > 0) ? boite : zone.getBoundingClientRect()
    const cadreBoite = section.getBoundingClientRect()
    poserMenu({
      para: id, range, filtre: '', index: 0, haut: repereMenu.bottom - cadreBoite.top + 4,
      gauche: Math.max(8, Math.min(repereMenu.left - cadreBoite.left, cadreBoite.width - 268)),
    })
  }

  const proposesPour = (m: MenuChamps | null) => (m ? Champs.filter((ch) => plier(ch.libelle).includes(plier(m.filtre))) : [])
  const proposes = proposesPour(menu)

  const choisirChamp = (code: string) => {
    const m = menuVif.current
    if (!m) return
    const zone = zones.current.get(m.para)
    if (!zone) return
    zone.focus()
    let range = m.range
    if (!zone.contains(range.startContainer)) {
      range = document.createRange()
      range.selectNodeContents(zone)
      range.collapse(false)
    }
    const pastille = creerPastille(code, dossier)
    range.deleteContents()
    range.insertNode(pastille)
    const apres = document.createRange()
    apres.setStartAfter(pastille)
    apres.collapse(true)
    const s = window.getSelection()
    s?.removeAllRanges()
    s?.addRange(apres)
    poserMenu(null)
    lire(m.para)
    marquer('champ')
  }

  // Le caractere tape, au moment ou il va s'inserer : « { » ouvre la liste des champs, et la liste ouverte prend les caracteres pour son
  // filtre. Pas a l'appui de la touche : « { » vient d'AltGr+4 en AZERTY, d'une touche morte, d'une methode de saisie ou d'un message
  // WM_CHAR sans appui de touche (mesure le 21/12/2026 dans l'application : le « { » s'ecrivait en texte).
  avantSaisie.current = (id: string, e: InputEvent) => {
    if (e.inputType !== 'insertText' || !e.data) return
    const m = menuVif.current
    if (m && m.para === id) {
      e.preventDefault()
      poserMenu({ ...m, filtre: m.filtre + e.data, index: 0 })
    } else if (e.data === '{') {
      e.preventDefault()
      ouvrirMenu(id)
    }
  }

  /** « + Champ » : la liste des champs au curseur, sinon a la fin du dernier paragraphe touche. */
  const ajouterChamp = () => {
    const s = window.getSelection()
    const debut = s && s.rangeCount > 0 ? s.getRangeAt(0).startContainer : null
    const dedans = debut ? paras.find((p) => zones.current.get(p.id)?.contains(debut)) : undefined
    const id = dedans?.id ?? (paras.some((p) => p.id === dernier.current) ? dernier.current : paras[paras.length - 1]?.id)
    const zone = id ? zones.current.get(id) : undefined
    if (!id || !zone) return
    if (!dedans) {
      zone.focus()
      placerCurseur(zone, Fin)
    }
    ouvrirMenu(id)
  }

  /** Entree : le paragraphe est coupe au curseur, la suite devient un paragraphe de la meme zone (et du meme passage commun). */
  const couper = (p: Paragraphe, zone: HTMLElement) => {
    const s = window.getSelection()
    if (!s || s.rangeCount === 0) return
    const r = s.getRangeAt(0)
    if (!zone.contains(r.startContainer)) return
    const avant = document.createRange()
    avant.setStart(zone, 0)
    avant.setEnd(r.startContainer, r.startOffset)
    const apres = document.createRange()
    apres.setStart(r.endContainer, r.endOffset)
    apres.setEnd(zone, zone.childNodes.length)
    const debut = lireJetons(avant.cloneContents())
    const suite = lireJetons(apres.cloneContents())
    compteur.current += 1
    const id = `n${compteur.current}`
    setParas((ps) => ps.flatMap((x) => (x.id !== p.id ? [x]
      : [{ ...x, jetons: debut }, { id, jetons: suite, ...(x.zone ? { zone: x.zone } : {}), ...(x.partage ? { partage: x.partage } : {}) }])))
    setMontage((m) => m + 1)
    setCurseur({ para: id, position: 0 })
  }

  /** Retour arriere en debut de paragraphe : il est recolle au precedent de la meme zone. */
  const recoller = (i: number) => {
    const precedent = paras[i - 1]
    const courant = paras[i]
    if (!precedent || !courant || precedent.zone !== courant.zone) return
    const position = longueur(precedent.jetons)
    setParas((ps) => ps.filter((x) => x.id !== courant.id)
      .map((x) => (x.id === precedent.id ? { ...x, jetons: joindre(x.jetons, courant.jetons) } : x)))
    setMontage((m) => m + 1)
    setCurseur({ para: precedent.id, position })
  }

  // Les touches qui n'inserent rien : la navigation dans la liste des champs ouverte, Entree et Retour arriere dans le texte. Les
  // caracteres passent par avantSaisie.
  const touche = (p: Paragraphe, e: KeyboardEvent<HTMLDivElement>) => {
    const zone = e.currentTarget
    const m = menuVif.current
    if (m && m.para === p.id) {
      const liste = proposesPour(m)
      const n = liste.length
      if (e.key === 'ArrowDown' || e.key === 'ArrowUp') {
        e.preventDefault()
        if (n > 0) poserMenu({ ...m, index: (m.index + (e.key === 'ArrowDown' ? 1 : n - 1)) % n })
      } else if (e.key === 'Enter' || e.key === 'Tab') {
        e.preventDefault()
        const ch = liste[m.index]
        if (ch) choisirChamp(ch.code)
        else poserMenu(null)
      } else if (e.key === 'Escape') {
        e.preventDefault()
        poserMenu(null)
      } else if (e.key === 'Backspace') {
        e.preventDefault()
        if (m.filtre.length === 0) poserMenu(null)
        else poserMenu({ ...m, filtre: m.filtre.slice(0, -1), index: 0 })
      }
      return
    }
    if (e.key === 'Enter') {
      e.preventDefault()
      couper(p, zone)
    } else if (e.key === 'Backspace' && window.getSelection()?.isCollapsed && positionCurseur(zone) === 0) {
      const i = paras.findIndex((x) => x.id === p.id)
      if (i > 0 && paras[i - 1]?.zone === p.zone) {
        e.preventDefault()
        recoller(i)
      }
    }
  }

  const enregistrer = () => {
    const detacher = !pourTous && touches.length > 0
    const nouveaux = detacher ? paras.map((p) => (p.partage && touches.includes(p.partage) ? sansPassage(p) : p)) : paras
    const numero = versions.length + 1
    // Le resume dit ce que l'agent a ecrit : detacher un passage ne compte pas comme un paragraphe modifie de plus.
    let resume = resumeChangements(reference, paras)
    if (touches.length > 0) resume += detacher ? ' ; formule propre à ce courrier' : ` ; passage commun changé pour ${modelesTouches} modèles`
    setVersions((v) => [...v, { numero, auteur: 'Vous', quand: `aujourd’hui à ${heure()}`, resume, paragraphes: copier(nouveaux) }])
    if (detacher) {
      setParas(copier(nouveaux))
      setMontage((m) => m + 1)
    }
    setConfirmer(false)
    setPourTous(true)
    setMessage(`Version ${numero} enregistrée. Essai : rien n’est écrit dans la base.`)
    marquer('version')
  }

  const retablir = (v: Version) => {
    setParas(copier(v.paragraphes))
    setMontage((m) => m + 1)
    poserMenu(null)
    setConfirmer(false)
    setMessage(`Version ${v.numero} rétablie dans la lettre : enregistrez pour la garder.`)
    marquer('retour')
  }

  const annuler = () => {
    setParas(copier(reference))
    setMontage((m) => m + 1)
    poserMenu(null)
    setConfirmer(false)
    setMessage('Changements annulés.')
  }

  const choisirDossier = (i: number) => {
    setChoisi(i)
    setMontage((m) => m + 1)
    poserMenu(null)
  }

  const voirDossier = (i: number) => {
    choisirDossier(i)
    if ((resultats[i]?.problemes.length ?? 0) > 0) marquer('essai')
  }

  // L'impression : la feuille du portail (hors de l'application) le temps de la demande, puis l'application revient.
  const imprimer = () => {
    document.body.classList.add('rig-mc-imprime')
    const fin = () => {
      document.body.classList.remove('rig-mc-imprime')
      window.removeEventListener('afterprint', fin)
    }
    window.addEventListener('afterprint', fin)
    window.print()
    marquer('impression')
  }

  const apercuPdf = async () => {
    setOccupe(true)
    document.body.classList.add('rig-mc-imprime')
    try {
      const chemin = await appeler<string | null>('EcranModelesCourriers.Pdf', dossier.numero, true)
      setMessage(chemin
        ? `Aperçu PDF ouvert (${chemin.split(/[\\/]/).pop()}) : la feuille imprimée, fabriquée par le même moteur que l’écran.`
        : 'L’aperçu PDF n’a pas pu être fabriqué.')
      if (chemin) marquer('impression')
    } catch {
      setMessage('L’aperçu PDF n’a pas pu être fabriqué.')
    } finally {
      document.body.classList.remove('rig-mc-imprime')
      setOccupe(false)
    }
  }

  const zoneDe = (p: Paragraphe) => {
    const classes = [classesParagraphe(p), diff.changes.has(p.id) ? 'rig-mc-para--modifie' : ''].filter(Boolean).join(' ')
    return (
      <div key={`${p.id}#${montage}`} ref={brancher(p)} data-para={p.id} className={classes} role="textbox"
           aria-label={`Paragraphe ${paras.indexOf(p) + 1} de la lettre`} title={diff.changes.has(p.id) ? 'Modifié depuis la dernière version' : undefined}
           contentEditable suppressContentEditableWarning tabIndex={0} spellCheck
           onInput={() => lire(p.id)} onKeyDown={(e) => touche(p, e)}
           onFocus={() => { dernier.current = p.id }} onBlur={() => poserMenu(null)} />
    )
  }

  const titres: Record<Onglet, string> = {
    guide: `À essayer (${faits.size}/${Essais.length})`,
    essai: 'Essai sur dossiers',
    versions: `Versions (${versions.length})`,
  }
  const pourquoiPasImprimer = debord > 0 ? 'La lettre ne tient pas sur la page : raccourcissez-la avant de l’imprimer.' : undefined

  return (
    <div className={`rig-proc__corps rig-mc${repere ? ' rig-mc-repere' : ''}`}>
      <style>{FeuilleCss}{Css}</style>

      <section ref={cadre} className="rig-zone rig-panneau rig-mc-zone" aria-label="La lettre">
        <div className="rig-mc-tete">
          <div className="rig-zone__titre">La lettre</div>
          <span className="rig-etat rig-etat--attente">Essai</span>
          <select className="rig-saisie-champ__saisie" aria-label="Dossier de la lettre" value={choisi}
                  onChange={(e) => choisirDossier(Number(e.target.value))}>
            {DossiersExemple.map((d, i) => <option key={d.numero} value={i}>{nomDossier(d)}</option>)}
          </select>
          <span className={`rig-etat ${debord > 0 ? 'rig-etat--alerte' : 'rig-etat--ok'}`}>
            {debord > 0 ? 'Ne tient pas sur la page' : '1 page A4'}
          </span>
        </div>
        <div className="rig-mc-tete">
          <div className="rig-zone__actions">
            <button type="button" className="rig-bouton" title="Insérer un champ au curseur (ou tapez « { »)"
                    onMouseDown={(e) => e.preventDefault()} onClick={ajouterChamp}>+ Champ</button>
            <button type="button" className="rig-bouton" aria-pressed={repere}
                    title="Montre à l’écran les champs, les passages communs et les paragraphes modifiés ; rien ne s’imprime"
                    onClick={() => setRepere((r) => !r)}>Afficher les repères</button>
            <button type="button" className="rig-bouton" disabled={!modifie} onClick={annuler}>Annuler les changements</button>
            <button type="button" className="rig-bouton rig-bouton--fort" disabled={!modifie} onClick={() => setConfirmer(true)}>Enregistrer…</button>
          </div>
          <div className="rig-zone__actions" style={{ marginLeft: 'auto' }}>
            <button type="button" className="rig-bouton" disabled={debord > 0 || occupe} title={pourquoiPasImprimer} onClick={() => void apercuPdf()}>
              Aperçu PDF
            </button>
            <button type="button" className="rig-bouton rig-bouton--fort" disabled={debord > 0} title={pourquoiPasImprimer} onClick={imprimer}>
              Imprimer…
            </button>
          </div>
        </div>
        <p className="rig-mc-aide">
          <b>Relance — non dépôt des comptes annuels</b>. Vous écrivez sur la feuille telle qu’elle s’imprime : A4, marges, police et
          fenêtre d’adresse du modèle G38DCARELANCE1. Tapez « {'{'} » pour insérer un champ ; Entrée crée un paragraphe.
        </p>
        {message && <p className="rig-mc-aide" role="status">{message}</p>}
        {touches.length > 0 && !confirmer && (
          <p className="rig-mc-aide"><span className="rig-etat rig-etat--alerte">Passage commun modifié : touchera {modelesTouches} modèles</span></p>
        )}

        {confirmer && (
          <div className="rig-mc-dialogue" role="dialog" aria-label="Enregistrer une version">
            <div><b>Version {versions.length + 1}</b> : {resumeChangements(reference, paras)}.</div>
            {touches.map((code) => {
              const pc = passage(code)
              return pc && (
                <fieldset key={code}>
                  <legend>
                    Le passage commun « {pc.libelle} » a changé : <b>{pc.modeles} modèles</b> de la base de test l’utilisent.
                  </legend>
                  <label>
                    <input type="radio" name="passage-commun" checked={pourTous} onChange={() => setPourTous(true)} />
                    {` Changer les ${pc.modeles} modèles`}
                  </label>
                  <label>
                    <input type="radio" name="passage-commun" checked={!pourTous} onChange={() => setPourTous(false)} />
                    {' Ce courrier seulement (il garde sa propre formule)'}
                  </label>
                </fieldset>
              )
            })}
            <div>
              {aRevoir > 0
                ? <>L’essai trouve <b>{pluriel(aRevoir, 'dossier')} à revoir</b> sur {DossiersExemple.length}.{' '}
                    <button type="button" className="rig-bouton rig-bouton--plat"
                            onClick={() => { setEssaiLance(true); setOnglet('essai') }}>Voir l’essai</button></>
                : <>L’essai passe sur les {DossiersExemple.length} dossiers.</>}
            </div>
            <div className="rig-zone__actions">
              <button type="button" className="rig-bouton rig-bouton--fort" onClick={enregistrer}>Enregistrer la version {versions.length + 1}</button>
              <button type="button" className="rig-bouton" onClick={() => setConfirmer(false)}>Continuer à modifier</button>
            </div>
            <div className="rig-mc-aide">
              Essai : rien n’est écrit dans la base{touches.length > 0 ? ', et aucun autre modèle n’est modifié' : ''}.
            </div>
          </div>
        )}

        <div ref={defile} className="rig-mc-defile">
          <div className="rig-mc-scene">
            <div className="rig-mc-echelle" style={{ width: pixels(Page.largeur) * echelle, height: pixels(Page.hauteur) * echelle }}>
              <div style={{ transform: `scale(${echelle})` }}>
                <Feuille paras={paras} dossier={dossier} paragraphe={zoneDe} ecran debord={debord} touches={touches} />
              </div>
            </div>
          </div>
        </div>

        {menu && (
          <div className="rig-mc-menu" role="listbox" aria-label="Champs à insérer" style={{ top: menu.haut, left: menu.gauche }}>
            <div className="rig-mc-menu__filtre">{menu.filtre ? `Filtre : « ${menu.filtre} »` : 'Tapez pour filtrer, Entrée pour insérer'}</div>
            {proposes.map((ch, i) => (
              <button key={ch.code} type="button" role="option" aria-selected={i === menu.index}
                      onMouseDown={(e) => e.preventDefault()} onClick={() => choisirChamp(ch.code)}>
                <span>{ch.libelle}</span><small>{dossier.valeurs[ch.code] || 'vide'}</small>
              </button>
            ))}
            {proposes.length === 0 && <div className="rig-mc-menu__filtre">Aucun champ ne correspond.</div>}
          </div>
        )}
      </section>

      <section className="rig-zone rig-panneau rig-mc-zone" aria-label="Essai et versions">
        <div className="rig-mc-onglets" role="tablist" aria-label="Outils de la lettre">
          {(['guide', 'essai', 'versions'] as const).map((o) => (
            <button key={o} type="button" role="tab" aria-selected={onglet === o} className="rig-bouton rig-bouton--plat"
                    onClick={() => setOnglet(o)}>{titres[o]}</button>
          ))}
        </div>
        <div className="rig-mc-defile" role="tabpanel" aria-label={titres[onglet]}>
          {onglet === 'guide' && (
            <>
              <p className="rig-mc-aide" style={{ marginBottom: 10 }}>
                Un exemple pour essayer l’éditeur sans Word. La page, la police et le texte viennent du vrai modèle de relance de la
                base de test (sans sceau ni signature) ; les dossiers sont des exemples. Rien n’est écrit dans la base.
              </p>
              <ul className="rig-mc-liste" aria-label="Gestes à essayer">
                {Essais.map((e) => (
                  <li key={e.cle} style={{ display: 'flex', alignItems: 'baseline', gap: 8 }}>
                    <span className={`rig-etat${faits.has(e.cle) ? ' rig-etat--ok' : ''}`}>{faits.has(e.cle) ? 'Fait' : 'À faire'}</span>
                    <span>{e.texte}</span>
                  </li>
                ))}
              </ul>
            </>
          )}

          {onglet === 'essai' && (!essaiLance
            ? (
              <>
                <p className="rig-mc-aide" style={{ marginBottom: 10 }}>
                  Avant d’enregistrer, la lettre est remplie avec plusieurs dossiers : un champ vide, une adresse trop longue pour la
                  fenêtre de l’enveloppe ou une lettre qui ne tient pas sur la page ressortent.
                </p>
                <button type="button" className="rig-bouton rig-bouton--fort" onClick={() => setEssaiLance(true)}>
                  Essayer sur les {DossiersExemple.length} dossiers
                </button>
              </>
            )
            : (
              <>
                <p style={{ margin: '0 0 4px' }}>
                  <b>{pluriel(DossiersExemple.length - aRevoir, 'lettre')}</b> correcte{DossiersExemple.length - aRevoir > 1 ? 's' : ''}
                  {' · '}<b>{aRevoir}</b> à revoir
                </p>
                <p className="rig-mc-aide" style={{ marginBottom: 8 }}>
                  Dossiers d’exemple : aucun n’est lu en base. La place sur la page est mesurée sur la feuille elle-même ; l’essai suit
                  chaque changement. Cliquez un dossier pour voir sa lettre.
                </p>
                <ul className="rig-mc-liste" aria-label="Résultat de l’essai">
                  {resultats.map((r, i) => (
                    <li key={r.dossier.numero}>
                      <button type="button" className="rig-mc-ligne" aria-current={i === choisi} onClick={() => voirDossier(i)}>
                        <span className="rig-mc-ligne__tete">
                          <b>{nomDossier(r.dossier)}</b>
                          <span className={`rig-etat ${r.problemes.length > 0 ? 'rig-etat--alerte' : 'rig-etat--ok'}`}>
                            {r.problemes.length > 0 ? 'À revoir' : 'Correcte'}
                          </span>
                        </span>
                        {r.problemes.map((pb) => <span key={pb} className="rig-mc-probleme">{pb}</span>)}
                      </button>
                    </li>
                  ))}
                </ul>
              </>
            ))}

          {onglet === 'versions' && (
            <ul className="rig-mc-liste" aria-label="Versions de la lettre">
              {[...versions].reverse().map((v) => {
                const ecart = differences(v.paragraphes, paras)
                const identique = ecart.changes.size === 0 && ecart.retires === 0
                return (
                  <li key={v.numero} style={{ display: 'grid', gap: 3, padding: '6px 4px' }}>
                    <div><b>Version {v.numero}</b> · {v.auteur} · {v.quand}</div>
                    <div className="rig-mc-aide">{v.resume}</div>
                    <div>
                      {identique
                        ? <span className="rig-etat rig-etat--ok">Dans la lettre</span>
                        : <button type="button" className="rig-bouton rig-bouton--plat" aria-label={`Rétablir la version ${v.numero}`}
                                  onClick={() => retablir(v)}>Rétablir</button>}
                    </div>
                  </li>
                )
              })}
            </ul>
          )}
        </div>
      </section>

      {/* La mesure de l'essai : une feuille par dossier, hors de la vue. */}
      <div ref={mesures} className="rig-mc-mesures" aria-hidden="true">
        {DossiersExemple.map((d) => <Feuille key={d.numero} paras={paras} dossier={d} mesure={d.numero} />)}
      </div>

      {/* La feuille a imprimer : hors de l'application, montree par les seules regles d'impression (voir Css). */}
      {createPortal(
        <div className="rig-mc-impression" aria-hidden="true"><Feuille paras={paras} dossier={dossier} /></div>,
        document.body,
      )}
    </div>
  )
}
