// Ecran PROC_MODELES_COURRIERS « Modèles de courriers » : ecran NEUF de la V3, EN ESSAI (21/12/2026, conv-3050). Sans origine RIG v2 a
// recopier : RIG v2 faisait modifier le texte d'une maquette dans Word, ce que les greffes ne veulent plus ; son ecran « Édition des
// maquettes » (PROC_EDIT_MAQUETTE, retire de la V3 le 03/12/2026) ne reglait que l'impression.
//
// Ce que l'essai montre, choisi avec l'utilisateur sur maquettes (conv-3050) :
//  - le modele et la lettre remplie COTE A COTE ; chaque champ est une PASTILLE qu'on ne casse pas en tapant ;
//  - « { » ouvre la liste des champs (au clavier : filtrer en tapant, fleches, Entree) ; « + Champ » fait de meme a la souris ;
//  - un clic sur une phrase de la lettre met le curseur dans son paragraphe du modele ;
//  - un PASSAGE COMMUN (formule de fin et signature, 179 modeles de la base de test) se modifie une fois : a l'enregistrement, l'agent
//    choisit de changer tous les modeles qui l'utilisent ou ce courrier seulement ;
//  - l'ESSAI remplit le modele avec plusieurs dossiers et dit ce qui cloche (champ vide, adresse trop longue, deux pages) ;
//  - les VERSIONS : chaque enregistrement en garde une, retablie en un clic.
// Rien n'est ecrit en base et aucun pont n'est appele : les dossiers sont des exemples (modelesCourriers/courrier.ts).

import { Fragment, useEffect, useLayoutEffect, useMemo, useRef, useState, type KeyboardEvent } from 'react'
import {
  Champs, CourrierInitial, DossiersExemple, LignesParPage, creerPastille, differences, essayer, joindre, lignesEstimees, lireJetons,
  longueur, nomDossier, passage, passagesTouches, plier, poserJetons, remplir, resumeChangements, libelleChamp,
  type Paragraphe, type Version,
} from './modelesCourriers/courrier'

/** Ce que l'agent est invite a essayer ; chaque geste se coche de lui-meme quand il est fait. */
const Essais = [
  { cle: 'champ', texte: 'Tapez « { » dans le modèle et choisissez un champ.' },
  { cle: 'lettre', texte: 'Cliquez une phrase de la lettre : le curseur va dans son paragraphe.' },
  { cle: 'essai', texte: 'Lancez l’essai et ouvrez un dossier à revoir.' },
  { cle: 'commun', texte: 'Modifiez la formule de fin (passage commun).' },
  { cle: 'version', texte: 'Enregistrez une version.' },
  { cle: 'retour', texte: 'Rétablissez une version précédente.' },
] as const
type CleEssai = (typeof Essais)[number]['cle']

type Onglet = 'guide' | 'essai' | 'versions'

/** La liste des champs ouverte par « { » : ou inserer, le filtre tape, la ligne en surbrillance, sa place dans la zone du modele. */
interface MenuChamps { para: string; range: Range; filtre: string; index: number; haut: number; gauche: number }

/** Un curseur a poser apres le rendu : le paragraphe et le nombre de caracteres avant lui (une pastille compte pour un). */
interface Curseur { para: string; position: number }

const Fin = Number.MAX_SAFE_INTEGER

const copier = (ps: readonly Paragraphe[]): Paragraphe[] => ps.map((p) => ({ ...p, jetons: [...p.jetons] }))

const sansPassage = (p: Paragraphe): Paragraphe => ({ id: p.id, jetons: p.jetons, ...(p.aDroite ? { aDroite: true } : {}) })

const pluriel = (n: number, mot: string) => `${n} ${mot}${n > 1 ? 's' : ''}`

const heure = () => new Date().toLocaleTimeString('fr-FR', { hour: '2-digit', minute: '2-digit' })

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

// Les formes de l'ecran, toutes dans les jetons du theme et du panneau (web/README.md, « Habit des écrans ») ; aucune ne peint un panneau.
const Css = `
.rig-proc__corps.rig-mc { grid-template-columns: minmax(0, 1.1fr) minmax(0, 1fr) minmax(250px, .8fr); grid-template-rows: minmax(0, 1fr); }
@media (max-width: 1100px) { .rig-proc__corps.rig-mc { grid-template-columns: minmax(0, 1fr); grid-template-rows: none; grid-auto-rows: auto; } }
.rig-mc .rig-mc-zone { position: relative; display: flex; flex-direction: column; gap: 8px; }
.rig-mc .rig-mc-defile { flex: 1 1 auto; min-height: 0; overflow: auto; }
.rig-mc .rig-mc-tete { display: flex; align-items: center; flex-wrap: wrap; gap: 6px 10px; }
.rig-mc .rig-mc-aide { margin: 0; font-size: var(--rig-fs-dense); color: var(--rig-texte-2); }
.rig-mc .rig-mc-para { white-space: pre-wrap; overflow-wrap: anywhere; min-height: 1.55em; margin: 0 0 6px; padding: 2px 8px;
  border-left: 3px solid transparent; border-radius: 4px; line-height: 1.55; outline: none; cursor: text; }
.rig-mc .rig-mc-para:focus { background: color-mix(in srgb, var(--rig-texte) 6%, transparent); }
.rig-mc .rig-mc-para--modifie { border-left-color: var(--rig-accent); }
.rig-mc .rig-mc-para--droite { text-align: right; }
.rig-mc .rig-mc-para--vu { box-shadow: inset 0 0 0 1.5px var(--rig-accent); }
.rig-mc .rig-mc-pastille { display: inline-block; margin: 0 1px; padding: 0 7px; border-radius: 999px; font-size: .88em; line-height: 1.5;
  color: var(--rig-accent); box-shadow: inset 0 0 0 1px var(--rig-accent); white-space: nowrap; user-select: all; cursor: default; }
.rig-mc .rig-mc-commun { margin: 4px 0 8px; padding: 6px 6px 2px; border: 1px dashed var(--rig-accent); border-radius: 12px; }
.rig-mc .rig-mc-commun__titre { display: flex; flex-wrap: wrap; align-items: center; gap: 6px; margin: 0 4px 6px;
  font-size: var(--rig-fs-dense); color: var(--rig-texte-2); }
.rig-mc .rig-mc-lettre { padding: 18px 22px; border: 1px solid var(--rig-bord-faible); border-radius: 10px; font-size: 13px; line-height: 1.55; }
.rig-mc .rig-mc-lettre p { margin: 0 0 8px; padding: 1px 4px; border-radius: 4px; white-space: pre-wrap; overflow-wrap: anywhere; cursor: text; }
.rig-mc .rig-mc-lettre p:hover, .rig-mc .rig-mc-lettre p:focus-visible { background: color-mix(in srgb, var(--rig-texte) 7%, transparent); outline: none; }
.rig-mc .rig-mc-valeur { text-decoration: underline dotted var(--rig-accent); text-underline-offset: 3px; }
.rig-mc .rig-mc-manque { padding: 0 4px; border-radius: 4px; color: var(--rig-erreur); box-shadow: inset 0 0 0 1px var(--rig-erreur); }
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
`

export function EcranModelesCourriers() {
  const [paras, setParas] = useState<Paragraphe[]>(() => copier(CourrierInitial))
  const [versions, setVersions] = useState<Version[]>(() => [{
    numero: 1, auteur: 'Base de test', quand: 'version d’origine', resume: 'le courrier tel qu’il est aujourd’hui', paragraphes: copier(CourrierInitial),
  }])
  // Chaque fois que les paragraphes changent d'ailleurs que de la saisie (coupe, recollage, version retablie), les zones sont remontees.
  const [montage, setMontage] = useState(0)
  const [choisi, setChoisi] = useState(0)
  const [menu, setMenu] = useState<MenuChamps | null>(null)
  const [curseur, setCurseur] = useState<Curseur | null>(null)
  const [onglet, setOnglet] = useState<Onglet>('guide')
  const [essaiLance, setEssaiLance] = useState(false)
  const [confirmer, setConfirmer] = useState(false)
  const [pourTous, setPourTous] = useState(true)
  const [faits, setFaits] = useState<ReadonlySet<CleEssai>>(new Set())
  const [vu, setVu] = useState<string | null>(null)
  const [message, setMessage] = useState<string | null>(null)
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
  const dernier = useRef('p11')
  const compteur = useRef(0)

  const reference = versions[versions.length - 1]!.paragraphes
  const diff = useMemo(() => differences(reference, paras), [reference, paras])
  const touches = useMemo(() => passagesTouches(reference, paras), [reference, paras])
  const resultats = useMemo(() => essayer(paras, DossiersExemple), [paras])
  const aRevoir = resultats.filter((r) => r.problemes.length > 0).length
  const dossier = DossiersExemple[choisi] ?? DossiersExemple[0]!
  const lignes = lignesEstimees(paras, dossier)
  const modifie = diff.changes.size > 0 || diff.retires > 0
  const modelesTouches = touches.reduce((n, code) => n + (passage(code)?.modeles ?? 0), 0)

  const marquer = (cle: CleEssai) => setFaits((f) => (f.has(cle) ? f : new Set([...f, cle])))

  useEffect(() => {
    if (touches.length > 0) setFaits((f) => (f.has('commun') ? f : new Set([...f, 'commun'])))
  }, [touches.length])

  // Le curseur demande (paragraphe coupe ou recolle, phrase cliquee dans la lettre) se pose apres le rendu, zones remontees.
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

  // Le paragraphe vise depuis la lettre reste encadre un instant.
  useEffect(() => {
    if (!vu) return
    const minuteur = window.setTimeout(() => setVu(null), 1500)
    return () => window.clearTimeout(minuteur)
  }, [vu])

  // La zone d'un paragraphe n'est remplie qu'une fois, a son montage : ensuite c'est l'agent qui l'ecrit, et la recopier ferait sauter
  // son curseur. Son ecouteur « beforeinput » (natif : il donne le caractere insere et le type de saisie) est pose en meme temps.
  const brancher = (p: Paragraphe) => (zone: HTMLDivElement | null) => {
    if (!zone) return
    zones.current.set(p.id, zone)
    if (zone.dataset.pose !== '1') {
      poserJetons(zone, p.jetons)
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
    const repere = boite && (boite.width > 0 || boite.height > 0) ? boite : zone.getBoundingClientRect()
    const cadreBoite = section.getBoundingClientRect()
    poserMenu({
      para: id, range, filtre: '', index: 0, haut: repere.bottom - cadreBoite.top + 4,
      gauche: Math.max(8, Math.min(repere.left - cadreBoite.left, cadreBoite.width - 268)),
    })
  }

  const proposesPour = (m: MenuChamps | null) => (m ? Champs.filter((ch) => plier(ch.libelle).includes(plier(m.filtre))) : [])
  const proposes = proposesPour(menu)

  const choisirChamp = (code: string) => {
    const menu = menuVif.current
    if (!menu) return
    const zone = zones.current.get(menu.para)
    if (!zone) return
    zone.focus()
    let range = menu.range
    if (!zone.contains(range.startContainer)) {
      range = document.createRange()
      range.selectNodeContents(zone)
      range.collapse(false)
    }
    const pastille = creerPastille(code)
    range.deleteContents()
    range.insertNode(pastille)
    const apres = document.createRange()
    apres.setStartAfter(pastille)
    apres.collapse(true)
    const s = window.getSelection()
    s?.removeAllRanges()
    s?.addRange(apres)
    poserMenu(null)
    lire(menu.para)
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

  /** Entree : le paragraphe est coupe au curseur, la suite devient un paragraphe (du meme passage commun s'il en fait partie). */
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
      : [{ ...x, jetons: debut }, { id, jetons: suite, ...(x.partage ? { partage: x.partage } : {}) }])))
    setMontage((m) => m + 1)
    setCurseur({ para: id, position: 0 })
  }

  /** Retour arriere en debut de paragraphe : il est recolle au precedent. */
  const recoller = (i: number) => {
    const precedent = paras[i - 1]
    const courant = paras[i]
    if (!precedent || !courant) return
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
    const menu = menuVif.current
    if (menu && menu.para === p.id) {
      const liste = proposesPour(menu)
      const n = liste.length
      if (e.key === 'ArrowDown' || e.key === 'ArrowUp') {
        e.preventDefault()
        if (n > 0) poserMenu({ ...menu, index: (menu.index + (e.key === 'ArrowDown' ? 1 : n - 1)) % n })
      } else if (e.key === 'Enter' || e.key === 'Tab') {
        e.preventDefault()
        const ch = liste[menu.index]
        if (ch) choisirChamp(ch.code)
        else poserMenu(null)
      } else if (e.key === 'Escape') {
        e.preventDefault()
        poserMenu(null)
      } else if (e.key === 'Backspace') {
        e.preventDefault()
        if (menu.filtre.length === 0) poserMenu(null)
        else poserMenu({ ...menu, filtre: menu.filtre.slice(0, -1), index: 0 })
      }
      return
    }
    if (e.key === 'Enter') {
      e.preventDefault()
      couper(p, zone)
    } else if (e.key === 'Backspace' && window.getSelection()?.isCollapsed && positionCurseur(zone) === 0) {
      const i = paras.findIndex((x) => x.id === p.id)
      if (i > 0) {
        e.preventDefault()
        recoller(i)
      }
    }
  }

  const allerA = (id: string) => {
    setCurseur({ para: id, position: Fin })
    setVu(id)
    marquer('lettre')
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
    setMessage(`Version ${v.numero} rétablie dans le modèle : enregistrez pour la garder.`)
    marquer('retour')
  }

  const annuler = () => {
    setParas(copier(reference))
    setMontage((m) => m + 1)
    poserMenu(null)
    setConfirmer(false)
    setMessage('Changements annulés.')
  }

  const voirDossier = (i: number) => {
    setChoisi(i)
    if ((resultats[i]?.problemes.length ?? 0) > 0) marquer('essai')
  }

  // Les paragraphes du modele, ceux d'un meme passage commun regroupes dans son cadre.
  const groupes: { partage?: string; paras: Paragraphe[] }[] = []
  for (const p of paras) {
    const g = groupes[groupes.length - 1]
    if (g && p.partage && g.partage === p.partage) g.paras.push(p)
    else groupes.push(p.partage ? { partage: p.partage, paras: [p] } : { paras: [p] })
  }

  const zoneDe = (p: Paragraphe) => {
    const classes = ['rig-mc-para', diff.changes.has(p.id) ? 'rig-mc-para--modifie' : '', p.aDroite ? 'rig-mc-para--droite' : '',
      vu === p.id ? 'rig-mc-para--vu' : ''].filter(Boolean).join(' ')
    return (
      <div key={`${p.id}#${montage}`} ref={brancher(p)} data-para={p.id} className={classes} role="textbox"
           aria-label={`Paragraphe ${paras.indexOf(p) + 1} du modèle`} title={diff.changes.has(p.id) ? 'Modifié depuis la dernière version' : undefined}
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

  return (
    <div className="rig-proc__corps rig-mc">
      <style>{Css}</style>

      <section ref={cadre} className="rig-zone rig-panneau rig-mc-zone" aria-label="Le modèle">
        <div className="rig-mc-tete">
          <div className="rig-zone__titre">Le modèle</div>
          <span className="rig-etat rig-etat--attente">Essai</span>
          <div className="rig-zone__actions" style={{ marginLeft: 'auto' }}>
            <button type="button" className="rig-bouton" title="Insérer un champ au curseur (ou tapez « { »)"
                    onMouseDown={(e) => e.preventDefault()} onClick={ajouterChamp}>+ Champ</button>
            <button type="button" className="rig-bouton" disabled={!modifie} onClick={annuler}>Annuler les changements</button>
            <button type="button" className="rig-bouton rig-bouton--fort" disabled={!modifie} onClick={() => setConfirmer(true)}>Enregistrer…</button>
          </div>
        </div>
        <p className="rig-mc-aide">
          <b>Relance — non dépôt des comptes annuels</b>. Tapez « {'{'} » pour insérer un champ ; Entrée crée un paragraphe.
        </p>
        {message && <p className="rig-mc-aide" role="status">{message}</p>}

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

        <div className="rig-mc-defile">
          {groupes.map((g) => {
            if (!g.partage) return g.paras.map(zoneDe)
            const pc = passage(g.partage)
            const change = touches.includes(g.partage)
            return (
              <div key={`${g.partage}#${g.paras[0]?.id}`} className="rig-mc-commun" role="group" aria-label={`Passage commun : ${pc?.libelle ?? g.partage}`}>
                <div className="rig-mc-commun__titre" title={pc?.source}>
                  <span>Passage commun · <b>{pc?.libelle}</b> · utilisé par <b>{pc?.modeles} modèles</b></span>
                  {change && <span className="rig-etat rig-etat--alerte">Modifié : touchera {pc?.modeles} modèles</span>}
                </div>
                {g.paras.map(zoneDe)}
              </div>
            )
          })}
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

      <section className="rig-zone rig-panneau rig-mc-zone" aria-label="La lettre remplie">
        <div className="rig-mc-tete">
          <div className="rig-zone__titre">La lettre</div>
          <select className="rig-saisie-champ__saisie" aria-label="Dossier de l’aperçu" value={choisi}
                  onChange={(e) => setChoisi(Number(e.target.value))}>
            {DossiersExemple.map((d, i) => <option key={d.numero} value={i}>{nomDossier(d)}</option>)}
          </select>
          <span className={`rig-etat ${lignes > LignesParPage ? 'rig-etat--alerte' : 'rig-etat--ok'}`}
                title="Estimation : le rendu réel n’est pas encore branché">
            {lignes > LignesParPage ? '2 pages' : '1 page'} · ≈ {Math.round(lignes)}/{LignesParPage} lignes
          </span>
        </div>
        <p className="rig-mc-aide">Cliquez une phrase pour la modifier dans le modèle. Les mots soulignés viennent du dossier.</p>
        <div className="rig-mc-defile">
          <div className="rig-mc-lettre">
            {paras.map((p) => {
              const morceaux = remplir(p.jetons, dossier)
              return (
                <p key={p.id} role="button" tabIndex={0} style={p.aDroite ? { textAlign: 'right' } : undefined}
                   onClick={() => allerA(p.id)}
                   onKeyDown={(e) => { if (e.key === 'Enter' || e.key === ' ') { e.preventDefault(); allerA(p.id) } }}>
                  {morceaux.length === 0 && '\u00A0'}
                  {morceaux.map((m, i) => (
                    'champ' in m
                      ? (m.valeur
                        ? <span key={i} className="rig-mc-valeur" title={`Champ : ${libelleChamp(m.champ)}`}>{m.valeur}</span>
                        : <span key={i} className="rig-mc-manque">[{libelleChamp(m.champ)} vide]</span>)
                      : <Fragment key={i}>{m.texte}</Fragment>
                  ))}
                </p>
              )
            })}
          </div>
        </div>
      </section>

      <section className="rig-zone rig-panneau rig-mc-zone" aria-label="Essai et versions">
        <div className="rig-mc-onglets" role="tablist" aria-label="Outils du modèle">
          {(['guide', 'essai', 'versions'] as const).map((o) => (
            <button key={o} type="button" role="tab" aria-selected={onglet === o} className="rig-bouton rig-bouton--plat"
                    onClick={() => setOnglet(o)}>{titres[o]}</button>
          ))}
        </div>
        <div className="rig-mc-defile" role="tabpanel" aria-label={titres[onglet]}>
          {onglet === 'guide' && (
            <>
              <p className="rig-mc-aide" style={{ marginBottom: 10 }}>
                Un exemple pour essayer l’éditeur sans Word : le texte vient d’une vraie relance de la base de test, les dossiers sont
                des exemples. Rien n’est écrit dans la base.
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
                  Avant d’enregistrer, le modèle est rempli avec plusieurs dossiers : un champ vide, une adresse trop longue pour la
                  fenêtre de l’enveloppe ou une lettre sur deux pages ressortent.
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
                  Dossiers d’exemple : aucun n’est lu en base. L’essai suit chaque changement du modèle ; cliquez un dossier pour
                  voir sa lettre.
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
            <ul className="rig-mc-liste" aria-label="Versions du modèle">
              {[...versions].reverse().map((v) => {
                const ecart = differences(v.paragraphes, paras)
                const identique = ecart.changes.size === 0 && ecart.retires === 0
                return (
                  <li key={v.numero} style={{ display: 'grid', gap: 3, padding: '6px 4px' }}>
                    <div><b>Version {v.numero}</b> · {v.auteur} · {v.quand}</div>
                    <div className="rig-mc-aide">{v.resume}</div>
                    <div>
                      {identique
                        ? <span className="rig-etat rig-etat--ok">Dans le modèle</span>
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
    </div>
  )
}
