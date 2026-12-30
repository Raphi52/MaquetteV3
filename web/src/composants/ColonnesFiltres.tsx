// LES FILTRES EN COLONNES, DANS LA BARRE (/draft du 17/12/2026, conv-2714, proposition 3 « Les colonnes ») : le bouton « Filtres » fait
// grandir la barre, et le panneau de l'ecran s'y pose, un filtre par colonne, son titre au-dessus. Ouvert a gauche, il prenait 320 px a la
// liste et debordait des que l'ecran avait plus de dix filtres (13 des 18 filtres de « Recherche d'écritures » hors de vue, mesure du jour).
//
// Rien a faire dans l'ecran : son panneau (aside.rig-criteres) reste ou il est ecrit, avec ses vrais champs, et la feuille le range dans la
// barre (rig-listes.css, « LES COLONNES »). Ce composant n'ajoute que ce que la feuille ne sait pas :
//   - une liste courte (douze choix au plus) montre ses valeurs en colonne ; une longue (les 817 processus) reste une liste deroulante ;
//   - ce que les lignes savent trier (etat, groupe, annee, nature : Facette.colonne) a sa colonne, avec son compte et sa teinte ; une colonne
//     du titre d'un champ du panneau (la PC, le juge du cabinet que donnent les lignes d'une contestation, plan-2e5c5f29 lot 5) se range SOUS
//     ce champ, qui reste : il cherche au-dela des lignes montrees ;
//   - les valeurs d'un meme filtre a bascules (les etats d'une demande) se prennent d'un geste, en tirant la souris de l'une a l'autre ;
//   - combien de rangees il faut pour que tout tienne dans la largeur, cinq si possible ; au-dela de sept, une liste redevient deroulante,
//     et sans liste a replier (fenetre etroite), les colonnes passent a la ligne (data-flux) plutot que de s'allonger.
// Un panneau de SAISIE (encaisser, facturer : ses zones « À saisir ») n'est pas un filtre : il reste a gauche (estFormulaire).

import { useLayoutEffect, useRef, useState } from 'react'
import { createPortal, flushSync } from 'react-dom'
import { normaliser } from '../format'
import type { Facette } from './ListeModerne'
import { champsDuPanneau, departs, ecrireChamp, etatChamp, texteDe } from './panneauDeFiltres'
import { Intitule } from './Vignette'

/** Au-dela, une liste reste deroulante et une colonne s'arrete a ses valeurs les plus fournies : les autres s'ecrivent dans la barre. */
const VALEURS_MAX = 12
const RANGEES = 5
/** Au-dela, la liste courte la plus large redevient deroulante ; sans liste a replier, les colonnes passent a la ligne. */
const RANGEES_HAUTES = 7
/** Sans liste a replier, la barre monte jusque-la avant que ses colonnes passent a la ligne. */
const RANGEES_MAX = 10

export const estFormulaire = (panneau: HTMLElement): boolean => panneau.querySelector('.rig-eg-zone') !== null

interface ListeCourte {
  etiquette: HTMLElement
  select: HTMLSelectElement
  /** Le choix « Tous » : sans colonne a lui, un second clic sur la valeur posee y revient. */
  neutre: string | null
  valeurs: { valeur: string; libelle: string }[]
  choisie: string
}

/** Les listes du panneau qui se montrent en colonne, sans les plus larges (deroulantes) quand la barre n'a pas la place. */
function listesCourtes(panneau: HTMLElement, deroulantes: number): ListeCourte[] {
  const largeur = (l: ListeCourte) => Math.max(...l.valeurs.map((v) => v.libelle.length)) * Math.ceil(l.valeurs.length / (RANGEES - 1))
  const lues = [...panneau.querySelectorAll<HTMLElement>('label.rig-saisie-champ')].flatMap((etiquette) => {
    const select = etiquette.querySelector('select')
    if (!select || select.disabled || etiquette.closest('.rig-criteres__bloc, [data-saisies-action]')) return []
    const options = [...select.options].map((o) => ({ valeur: o.value, libelle: texteDe(o) })).filter((o) => o.libelle !== '')
    const neutre = options.find((o) => o.valeur === '' || /^tou(s|t|tes)\b/i.test(o.libelle))?.valeur ?? null
    const valeurs = options.filter((o) => o.valeur !== neutre)
    return valeurs.length === 0 || valeurs.length > VALEURS_MAX ? [] : [{ etiquette, select, neutre, valeurs, choisie: select.value }]
  })
  const trop = new Set([...lues].sort((a, b) => largeur(b) - largeur(a)).slice(0, deroulantes))
  return lues.filter((l) => !trop.has(l))
}
const memesListes = (a: readonly ListeCourte[], b: readonly ListeCourte[]) => a.length === b.length && a.every((x, i) => {
  const y = b[i]!
  return x.etiquette === y.etiquette && x.choisie === y.choisie && x.valeurs.length === y.valeurs.length
    && x.valeurs.every((v, k) => v.valeur === y.valeurs[k]!.valeur && v.libelle === y.valeurs[k]!.libelle)
})

const poser = (e: HTMLElement, nom: string, valeur: string | undefined) => {
  if (valeur === undefined) e.removeAttribute(`data-${nom}`)
  else if (e.getAttribute(`data-${nom}`) !== valeur) e.setAttribute(`data-${nom}`, valeur)
}
const estInjecte = (e: Element) => e.matches('.rig-filtre-tout, .rig-filtre-colonne-cherche')
const bascules = (colonne: Element) => [...colonne.querySelectorAll<HTMLButtonElement>(':scope > .rig-bascule')]
const basculesVisibles = (colonne: Element) => bascules(colonne).filter((b) => !b.hidden && !b.disabled)

/** A partir de quatre choix, une colonne a bascules recoit un champ de filtre local. */
const SEUIL_FILTRE_COLONNE = 4

interface ColonneValeurs {
  bloc: HTMLElement
  titre: string
  total: number
  visibles: number
  actifs: number
}

function estBlocValeurs(bloc: HTMLElement): { titre: HTMLElement; bascules: HTMLButtonElement[] } | null {
  const lesBascules = bascules(bloc)
  const titre = bloc.querySelector<HTMLElement>(':scope > .rig-kicker')
  const injectes = [...bloc.children].filter(estInjecte).length
  const autres = bloc.childElementCount - lesBascules.length - (titre ? 1 : 0) - injectes
  return titre && autres === 0 && lesBascules.length > 1 ? { titre, bascules: lesBascules } : null
}

/** Applique le filtre texte de chaque colonne multi-choix sur ses bascules et lit son etat courant (visibles / actives). */
function lireColonnesValeurs(panneau: HTMLElement, filtres: ReadonlyMap<HTMLElement, string>): ColonneValeurs[] {
  const sortie: ColonneValeurs[] = []
  for (const bloc of panneau.querySelectorAll<HTMLElement>('.rig-criteres__bloc')) {
    const info = estBlocValeurs(bloc)
    if (!info) continue
    const saisie = info.bascules.length >= SEUIL_FILTRE_COLONNE ? normaliser((filtres.get(bloc) ?? '').trim()) : ''
    let nbVisibles = 0
    let nbActifs = 0
    for (const b of info.bascules) {
      const masque = saisie !== '' && !normaliser(texteDe(b)).includes(saisie)
      if (b.hidden !== masque) b.hidden = masque
      if (!masque && !b.disabled) {
        nbVisibles++
        if (etatChamp(b) === 'true') nbActifs++
      }
    }
    sortie.push({ bloc, titre: texteDe(info.titre), total: info.bascules.length, visibles: nbVisibles, actifs: nbActifs })
  }
  return sortie
}

const memesColonnesValeurs = (a: readonly ColonneValeurs[], b: readonly ColonneValeurs[]) => a.length === b.length && a.every((x, i) => {
  const y = b[i]!
  return x.bloc === y.bloc && x.titre === y.titre && x.total === y.total && x.visibles === y.visibles && x.actifs === y.actifs
})

/** Coche toutes les bascules visibles d'une colonne, ou les decoche toutes si elles sont deja toutes actives. */
function basculerColonne(bloc: HTMLElement) {
  const initiales = basculesVisibles(bloc)
  if (initiales.length === 0) return
  const cible = initiales.every((b) => etatChamp(b) === 'true') ? 'false' : 'true'
  // Relues a chaque pas : l'ecran se redessine entre deux clics (comme suivreLeTire).
  const nombre = bascules(bloc).length
  for (let i = 0; i < nombre; i++) {
    const b = bascules(bloc)[i]
    if (b && !b.hidden && !b.disabled && etatChamp(b) !== cible) flushSync(() => b.click())
  }
}

/** Le champ de saisie du panneau qui porte ce titre (« Procédure collective ») : les valeurs que les lignes donnent a ce critere s'y rangent. */
function champDuTitre(panneau: HTMLElement, titre: string): HTMLElement | null {
  const cle = normaliser(titre)
  return [...panneau.querySelectorAll<HTMLElement>('label.rig-saisie-champ')].find((e) => !e.closest('.rig-criteres__bloc, [data-saisies-action]')
    && e.querySelector(':scope > input') !== null && normaliser(texteDe(e.querySelector(':scope > .rig-saisie-champ__libelle'))) === cle) ?? null
}

/** Dit a la feuille ce qu'est chaque bloc du panneau : une colonne (data-colonne), des valeurs a cocher (data-valeurs), un champ vide. Un
 *  compte est lu dans les lignes AFFICHEES : nul, il ne dit pas que la base n'a rien (50 demandes montrees sur 9 681), il ne s'ecrit pas.
 *  hotes : les champs sous lesquels se rangent des valeurs des lignes (champDuTitre), en colonne comme une liste courte. */
function marquer(panneau: HTMLElement, courtes: readonly ListeCourte[], connues: ReadonlyMap<string, Facette>, hotes: ReadonlySet<HTMLElement>) {
  for (const e of panneau.querySelectorAll<HTMLElement>('label.rig-saisie-champ')) poser(e, 'colonne', courtes.some((l) => l.etiquette === e) || hotes.has(e) ? '' : undefined)
  for (const bloc of panneau.querySelectorAll<HTMLElement>('.rig-criteres__bloc')) {
    const lesBascules = bascules(bloc), titre = bloc.querySelector(':scope > .rig-kicker')
    const injectes = [...bloc.children].filter(estInjecte).length
    const autres = bloc.childElementCount - lesBascules.length - (titre ? 1 : 0) - injectes
    poser(bloc, 'colonne', titre || (autres === 0 && lesBascules.length > 1) ? '' : undefined)
    poser(bloc, 'sans-titre', titre ? undefined : '')
    poser(bloc, 'valeurs', titre && autres === 0 && lesBascules.length > 1 ? '' : undefined)
    if (bloc.dataset.valeurs === undefined) continue
    for (const b of lesBascules) {
      const f = connues.get(normaliser(texteDe(b)))
      poser(b, 'compte', f?.compte ? String(f.compte) : undefined)
      poser(b, 'teinte', f?.teinte)
    }
  }
  for (const action of panneau.querySelectorAll<HTMLElement>('[data-saisies-action]')) poser(action, 'colonne', '')
  for (const b of panneau.querySelectorAll('button')) if (texteDe(b) === 'Effacer') poser(b, 'effacer', '')
  for (const champ of panneau.querySelectorAll<HTMLElement>('.rig-saisie-champ')) poser(champ, 'haut', champ.querySelector('table') ? '4' : champ.querySelector('textarea') ? '2' : undefined)
  for (const paire of panneau.querySelectorAll<HTMLElement>('.rig-criteres__paire')) poser(paire, 'eclatee', paire.querySelector('[data-colonne]') ? '' : undefined)
  for (const champ of champsDuPanneau(panneau)) {
    if (champ instanceof HTMLInputElement && !champ.matches('.rig-filtre-colonne-cherche, .rig-choix-multiples__filtre')) {
      poser(champ, 'vide', champ.value === '' ? '' : undefined)
    }
  }
}

const visibles = (e: Element) => [...e.children].filter((c) => !c.matches('.rig-kicker, .rig-saisie-champ__libelle, select, .rig-filtre-tout, .rig-filtre-colonne-cherche'))
const places = (colonne: Element) => visibles(colonne).reduce((n, c) => n + (c.matches('.rig-criteres__paire') ? c.childElementCount : Number((c as HTMLElement).dataset.haut ?? 1)), 0)
const enteteColonne = (colonne: HTMLElement) => (colonne.dataset.sansTitre === undefined ? 1 : 0) + (colonne.querySelector(':scope > .rig-filtre-colonne-cherche') ? 1 : 0)

const lacherLargeur = (bloc: HTMLElement) => { poser(bloc, 'largeur-figee', undefined); bloc.style.removeProperty('--rig-filtre-largeur') }
/** Les choix qu'un « Filtrer… » ecarte reviennent le temps de ranger : la mesure est celle de la colonne entiere. Sans eux, la colonne
 *  filtree retrecissait et celles de droite glissaient (relecture finale du plan-d19f5870 : 995 -> 757 px sur Demandes). */
function montrerEcartes(panneau: HTMLElement): HTMLButtonElement[] {
  for (const bloc of panneau.querySelectorAll<HTMLElement>('[data-largeur-figee]')) lacherLargeur(bloc)
  const ecartes = [...panneau.querySelectorAll<HTMLButtonElement>('[data-valeurs] > .rig-bascule[hidden]')]
  for (const b of ecartes) b.hidden = false
  return ecartes
}
/** ... puis repartent, et leur colonne garde la largeur mesuree avec eux (rig-listes.css, data-largeur-figee). */
function figerEcartes(ecartes: readonly HTMLButtonElement[]) {
  for (const bloc of new Set(ecartes.map((b) => b.parentElement!))) {
    bloc.style.setProperty('--rig-filtre-largeur', `${bloc.getBoundingClientRect().width}px`)
    poser(bloc, 'largeur-figee', '')
  }
  for (const b of ecartes) b.hidden = true
}

/** Le bloc teinté derriere les champs qui s'ecrivent (rig-listes.css, data-libres) : aussi large qu'eux. A la ligne (data-flux), chacun a sa place. */
function poserFondLibre(panneau: HTMLElement) {
  const champs = [...panneau.querySelectorAll<HTMLElement>('.rig-saisie-champ:not([data-colonne]), .rig-bascule')].filter((c) => !c.closest('[data-colonne]') && c.offsetWidth > 0)
  const bout = champs.length === 0 ? 0 : Math.max(...champs.map((c) => c.getBoundingClientRect().right)) - panneau.getBoundingClientRect().left
  poser(panneau, 'libres', champs.length > 0 ? '' : undefined)
  panneau.style.setProperty('--rig-filtres-libres', `${Math.max(0, Math.round(bout + panneau.scrollLeft - 4))}px`)
}

/**
 * Le moins de rangees qui fait tenir toutes les colonnes dans la largeur de la barre ; puis la barre prend la hauteur du panneau.
 * Faux : il en faudrait plus de « plafond ». En dernier recours, les colonnes passent a la ligne et tout tient.
 */
function ranger(panneau: HTMLElement, plafond: number, dernierRecours: boolean): boolean {
  const barre = panneau.parentElement?.querySelector<HTMLElement>(':scope > .rig-lm > .rig-lm-tete')
  if (!barre) return true
  const ecartes = montrerEcartes(panneau)
  poser(panneau, 'flux', undefined)
  poserFondLibre(panneau) // avant la mesure : ses marges prennent de la place
  const toutes = [...panneau.querySelectorAll<HTMLElement>('[data-colonne]')].map((e) => ({ e, n: places(e), sans: enteteColonne(e) }))
  // Une colonne sans rien a choisir (aucun detenteur, aucun greffe) ne montre pas son titre seul.
  for (const { e, n } of toutes) poser(e, 'vacante', n === 0 ? '' : undefined)
  const colonnes = toutes.filter((c) => c.n > 0)
  const seuls = visibles(panneau).flatMap((c) => (c.matches('[data-eclatee], .rig-criteres__bloc:not([data-colonne])') ? [...c.children] : [c]))
    .filter((c) => !c.matches('[data-colonne], .rig-kicker, .rig-criteres__actions')).length
  // Les saisies de l'action se rangent apres les filtres (rig-listes.css) : la premiere colonne n'est la leur que s'il n'y a qu'elles.
  const premiere = seuls > 0 ? undefined : (colonnes.find(({ e }) => !e.matches('[data-saisies-action]')) ?? colonnes[0])?.e
  for (const { e } of colonnes) poser(e, 'premiere', e === premiere ? '' : undefined)
  const gestes = panneau.querySelector<HTMLElement>(':scope > .rig-criteres__actions')
  panneau.style.setProperty('--rig-filtres-gestes', `${gestes?.offsetWidth ?? 0}px`)
  // Un ou deux champs de trop ne font pas une colonne a eux seuls : une rangee de plus.
  const voulues = seuls > RANGEES && seuls <= RANGEES + 2 ? seuls : Math.min(RANGEES, Math.max(seuls, 1, ...colonnes.map((c) => c.n + c.sans)))
  // Les gestes empiles a droite (« Enrôler… », « Courrier… ») tiennent aussi dans la hauteur.
  const rangee = parseFloat(getComputedStyle(panneau).getPropertyValue('--rig-rangee')) || 34
  const depart = Math.max(voulues, Math.ceil(((gestes?.offsetHeight ?? 0) - 4) / rangee))
  let tient = false
  for (let rangees = depart; rangees <= Math.max(depart, plafond) && !tient; rangees++) {
    panneau.style.setProperty('--rig-filtres-rangees', String(rangees))
    for (const { e, n, sans } of colonnes) e.style.setProperty('--rig-filtres-cote', String(Math.max(1, Math.ceil(n / Math.max(1, rangees - sans)))))
    tient = panneau.scrollWidth <= panneau.clientWidth + 1
  }
  // A la ligne, une colonne trop large pour la barre a elle seule (28 saisies d'une action) prend encore des rangees.
  if (!tient && dernierRecours) {
    poser(panneau, 'flux', '')
    for (let rangees = voulues; rangees <= 4 * RANGEES_MAX && !tient; rangees++) {
      panneau.style.setProperty('--rig-filtres-rangees', String(rangees))
      for (const { e, n, sans } of colonnes) e.style.setProperty('--rig-filtres-cote', String(Math.max(1, Math.ceil(n / Math.max(1, rangees - sans)))))
      tient = panneau.scrollWidth <= panneau.clientWidth + 1
    }
  }
  figerEcartes(ecartes)
  poserFondLibre(panneau)
  barre.style.setProperty('--rig-filtres-h', `${panneau.offsetHeight}px`)
  return tient
}

/** Tirer la souris sur des valeurs a bascule prend (ou retire) tout ce qui est ENTRE le depart et elle, comme dans un tableur. */
function suivreLeTire(panneau: HTMLElement): () => void {
  let tire: { colonne: Element; de: number; avant: string[]; pose: string; fait: boolean } | null = null
  let avaler = false
  const viser = (e: Event) => {
    const cible = e.target instanceof Element ? e.target : null
    if (!cible || cible.closest('.rig-filtre-colonne-cherche, .rig-filtre-tout')) return null
    const b = cible.closest<HTMLButtonElement>('[data-valeurs] > .rig-bascule:not([hidden])')
    if (!b || b.hidden || b.disabled) return null
    const colonne = b.parentElement!
    const rang = basculesVisibles(colonne).indexOf(b)
    return rang >= 0 ? { colonne, rang } : null
  }
  const debut = (e: PointerEvent) => {
    const la = e.button === 0 ? viser(e) : null
    avaler = false
    if (!la) return
    const avant = basculesVisibles(la.colonne).map(etatChamp)
    tire = { colonne: la.colonne, de: la.rang, avant, pose: avant[la.rang] === 'true' ? 'false' : 'true', fait: false }
    const visee = e.target as Element
    if (visee.hasPointerCapture?.(e.pointerId)) visee.releasePointerCapture(e.pointerId)
  }
  const passage = (e: Event) => {
    const la = tire && viser(e)
    if (!tire || !la || la.colonne !== tire.colonne || (la.rang === tire.de && !tire.fait)) return
    tire.fait = true
    const [du, au] = [Math.min(la.rang, tire.de), Math.max(la.rang, tire.de)]
    // Relues a chaque pas : l'ecran se redessine entre deux clics, et une bascule peut en eteindre une autre.
    tire.avant.forEach((avant, i) => {
      const b = basculesVisibles(tire!.colonne)[i]
      if (b && etatChamp(b) !== (i >= du && i <= au ? tire!.pose : avant)) flushSync(() => b.click())
    })
  }
  const fin = () => { avaler = tire?.fait ?? false; tire = null }
  // Le clic que le navigateur ajoute au relachement, revenu sur la valeur de depart, la rebasculerait.
  const clic = (e: MouseEvent) => { if (avaler && e.isTrusted) { e.preventDefault(); e.stopPropagation() } avaler = false }
  panneau.addEventListener('pointerdown', debut)
  panneau.addEventListener('pointerover', passage)
  panneau.addEventListener('click', clic, true)
  window.addEventListener('pointerup', fin)
  window.addEventListener('pointercancel', fin)
  return () => {
    panneau.removeEventListener('pointerdown', debut)
    panneau.removeEventListener('pointerover', passage)
    panneau.removeEventListener('click', clic, true)
    window.removeEventListener('pointerup', fin)
    window.removeEventListener('pointercancel', fin)
  }
}

/** Une valeur d'une colonne : son point de couleur, son nom, son compte. */
function Valeur({ libelle, compte, teinte, posee, choisir }: {
  libelle: string; compte?: number | undefined; teinte?: string | undefined; posee: boolean; choisir: () => void
}) {
  return (
    <button type="button" className="rig-filtre-valeur" aria-pressed={posee} title={libelle} data-teinte={teinte}
            data-compte={compte} onClick={(e) => { e.preventDefault(); choisir() }}>
      <span>{libelle}</span>
    </button>
  )
}

/** Les filtres des lignes que ce panneau ne dit pas deja, par colonne : la carte « Etats » des Demandes y est deja, en bascules. */
export function facettesEnColonnes(facettes: readonly Facette[], panneau: HTMLElement): Map<string, Facette[]> {
  const dites = new Set([...panneau.querySelectorAll('.rig-bascule, option')].map((e) => normaliser(texteDe(e))))
  const colonnes = new Map<string, Facette[]>()
  for (const f of facettes) {
    if (f.colonne === undefined || (dites.has(normaliser(f.libelle)) && !f.actif)) continue
    colonnes.set(f.colonne, [...(colonnes.get(f.colonne) ?? []), f])
  }
  for (const [titre, l] of colonnes) {
    const retenues = new Set([...l].sort((a, b) => Number(b.actif) - Number(a.actif) || (b.compte ?? 0) - (a.compte ?? 0)).slice(0, VALEURS_MAX))
    if (l.every((f) => dites.has(normaliser(f.libelle)))) colonnes.delete(titre)
    else colonnes.set(titre, l.filter((f) => retenues.has(f)))
  }
  return colonnes
}

/** Les comptes et les teintes que les lignes pretent aux valeurs du panneau, par libelle. Une valeur que deux filtres portent (« CJ », type
 *  d'audience et type de classement) n'en recoit pas : rien ne dit duquel elle parle. Une vue non plus : elle remplace tous les filtres. */
function comptesSurs(facettes: readonly Facette[], panneau: HTMLElement): Map<string, Facette> {
  const fois = new Map<string, number>()
  for (const e of panneau.querySelectorAll('.rig-bascule, option')) { const l = normaliser(texteDe(e)); fois.set(l, (fois.get(l) ?? 0) + 1) }
  return new Map(facettes.filter((f) => f.colonne !== undefined && fois.get(normaliser(f.libelle)) === 1).map((f) => [normaliser(f.libelle), f]))
}

/**
 * Le panneau de l'ecran, range dans sa barre. Monte tant que les filtres sont ouverts ; ne dessine que les valeurs des listes courtes et les
 * colonnes des lignes. replier : Echap dans un filtre referme.
 */
export function ColonnesFiltres({ panneau, facettes, poses, replier }: {
  panneau: HTMLElement
  /** Un filtre au moins est pose : « Effacer » se montre. */
  poses: boolean
  /** Tous les filtres que les lignes offrent ; ceux qui ont une colonne s'y montrent, les autres pretent leur compte aux valeurs du panneau. */
  facettes: readonly Facette[]
  replier: () => void
}) {
  const [courtes, setCourtes] = useState<readonly ListeCourte[]>([])
  const [valeursMulti, setValeursMulti] = useState<readonly ColonneValeurs[]>([])
  const [filtresColonnes, setFiltresColonnes] = useState<ReadonlyMap<HTMLElement, string>>(() => new Map())
  // Combien de listes courtes restent deroulantes, les plus larges d'abord, pour que la barre reste basse.
  const [deroulantes, setDeroulantes] = useState(0)
  const largeur = useRef(0)
  const colonnes = facettesEnColonnes(facettes, panneau)
  // Une colonne au titre d'un champ du panneau se range sous lui (en-tete) ; les autres sont des colonnes a elles.
  const hotes = new Map([...colonnes.keys()].flatMap((titre) => { const champ = champDuTitre(panneau, titre); return champ ? [[titre, champ] as const] : [] }))
  const connues = comptesSurs(facettes, panneau)
  const gestes = useRef({ replier, facettes })
  const [, setMesure] = useState(0)

  const saisirFiltreColonne = (bloc: HTMLElement, texte: string) => {
    setFiltresColonnes((avant) => {
      const apres = new Map(avant)
      if (texte === '') apres.delete(bloc)
      else apres.set(bloc, texte)
      return apres
    })
  }

  // A chaque rendu de l'ecran : ses listes peuvent venir de se remplir, ses valeurs de changer.
  useLayoutEffect(() => {
    gestes.current = { replier, facettes: [...colonnes.values()].flat() }
    const lues = listesCourtes(panneau, deroulantes)
    const multi = lireColonnesValeurs(panneau, filtresColonnes)
    const majCourtes = !memesListes(lues, courtes)
    const majMulti = !memesColonnesValeurs(multi, valeursMulti)
    if (majCourtes || majMulti) {
      if (majCourtes) setCourtes(lues)
      if (majMulti) setValeursMulti(multi)
      return
    }
    marquer(panneau, courtes, connues, new Set(hotes.values()))
    poser(panneau, 'poses', poses ? '' : undefined)
    if (!ranger(panneau, courtes.length === 0 ? RANGEES_MAX : RANGEES_HAUTES, courtes.length === 0)) setDeroulantes(deroulantes + 1)
  })
  useLayoutEffect(() => {
    const arreter = suivreLeTire(panneau)
    // « Effacer » vide les filtres de l'ecran ; ceux des lignes et la saisie de filtre des colonnes partent avec.
    const effacer = (e: Event) => {
      if (texteDe((e.target as Element).closest('button')) === 'Effacer') {
        for (const f of gestes.current.facettes) if (f.actif) f.basculer()
        for (const b of panneau.querySelectorAll<HTMLElement>('.rig-criteres__bloc > .rig-bascule[hidden]')) b.hidden = false
        setFiltresColonnes((avant) => (avant.size === 0 ? avant : new Map()))
      }
    }
    const touche = (e: globalThis.KeyboardEvent) => {
      // Une liste de suggestions ouverte se referme d'abord ; un champ de filtre de colonne non vide se vide d'abord.
      if (e.key !== 'Escape' || (e.target as Element).getAttribute('aria-expanded') === 'true') return
      const cible = e.target
      if (cible instanceof HTMLInputElement && cible.classList.contains('rig-filtre-colonne-cherche') && cible.value !== '') {
        e.preventDefault()
        e.stopPropagation()
        const bloc = cible.closest<HTMLElement>('.rig-criteres__bloc')
        if (bloc) saisirFiltreColonne(bloc, '')
        return
      }
      e.preventDefault()
      e.stopPropagation()
      gestes.current.replier()
    }
    // La fenetre change de largeur : on repart de toutes les listes en colonne.
    const relire = () => {
      if (largeur.current !== panneau.clientWidth) { largeur.current = panneau.clientWidth; setDeroulantes(0); setMesure((n) => n + 1) } else {
        panneau.parentElement?.querySelector<HTMLElement>(':scope > .rig-lm > .rig-lm-tete')?.style.setProperty('--rig-filtres-h', `${panneau.offsetHeight}px`)
      }
    }
    const observateur = typeof ResizeObserver === 'undefined' ? null : new ResizeObserver(relire)
    observateur?.observe(panneau)
    panneau.addEventListener('click', effacer)
    panneau.addEventListener('keydown', touche)
    return () => {
      arreter()
      observateur?.disconnect()
      panneau.removeEventListener('click', effacer)
      panneau.removeEventListener('keydown', touche)
      for (const b of panneau.querySelectorAll<HTMLElement>('.rig-criteres__bloc > .rig-bascule[hidden]')) b.hidden = false
      for (const bloc of panneau.querySelectorAll<HTMLElement>('[data-largeur-figee]')) lacherLargeur(bloc)
    }
  }, [panneau])

  return (
    <>
      {courtes.map((l, i) => createPortal(
        l.valeurs.map((v) => {
          const posee = v.valeur === l.choisie, f = connues.get(normaliser(v.libelle))
          return <Valeur key={v.valeur} libelle={v.libelle} posee={posee} compte={f?.compte || undefined} teinte={f?.teinte}
                         choisir={() => ecrireChamp(panneau, l.select, posee ? l.neutre ?? departs.get(l.select) ?? l.choisie : v.valeur)} />
        }), l.etiquette, `liste-${i}`))}
      {valeursMulti.map((col, i) => {
        const toutActif = col.visibles > 0 && col.actifs === col.visibles
        const libelleBouton = toutActif ? `Tout décocher (${col.titre})` : `Tout cocher (${col.titre})`
        const saisie = filtresColonnes.get(col.bloc) ?? ''
        return createPortal(
          <>
            <button type="button" className="rig-filtre-tout" aria-label={libelleBouton} title={libelleBouton}
                    disabled={col.visibles === 0} onClick={() => { basculerColonne(col.bloc); setMesure((n) => n + 1) }}>
              {toutActif ? 'Aucun' : 'Tout'}
            </button>
            {col.total >= SEUIL_FILTRE_COLONNE && (
              <input type="text" className="rig-filtre-colonne-cherche" placeholder="Filtrer…" aria-label={`Filtrer ${col.titre}`}
                     spellCheck={false} autoComplete="off" value={saisie} onChange={(e) => saisirFiltreColonne(col.bloc, e.target.value)} />
            )}
          </>,
          col.bloc,
          `valeurs-${i}`,
        )
      })}
      {[...colonnes].map(([titre, valeurs]) => {
        const sous = valeurs.map((f) => <Valeur key={f.cle} libelle={f.libelle} compte={f.compte} teinte={f.teinte} posee={f.actif} choisir={f.basculer} />)
        const champ = hotes.get(titre)
        return champ ? createPortal(sous, champ, titre) : createPortal(
          <div className="rig-filtres-colonne" data-colonne="" role="group" aria-label={titre}>
            <Intitule className="rig-kicker">{titre}</Intitule>
            {sous}
          </div>, panneau, titre)
      })}
    </>
  )
}
