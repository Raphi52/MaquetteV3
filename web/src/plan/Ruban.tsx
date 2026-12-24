// LE RUBAN DU DOSSIER (/draft conv-3132, 23/12/2026, proposition 2 « Le ruban »), dans l'entete de la page.
//
// DEUX ONGLETS au plus : « Dossier », et l'element que l'agent vient de toucher (une piece, une rubrique, une etape, un destinataire des
// editions), a la couleur de sa rubrique dans le classeur. Le C# retient cet element (Pont/PlanTravailRuban.cs) ; ses boutons sont dans
// rubanElement.ts. Passer a « Dossier » ne le deselectionne pas.
//
// Dessous, de GRANDES ICONES rangees par groupe. Quand la largeur manque, chaque groupe garde les premieres -- son action frequente
// d'abord (Metier/ActionsDossier.cs, Principale) -- et range le reste sous son nom (« Délivrer +3 ») : rien ne disparait. Tous les
// boutons ont la meme largeur, donc la place se CALCULE (grandsBoutons) au lieu de se mesurer bouton par bouton ; elle ne depend que de
// la largeur du ruban, et l'elargir ne range jamais un bouton de plus.
//
// Remplace la barre d'actions du 20/11/2026 (boutons groupes par verbe, en pilule), dont la forme se mesurait sur une couche invisible.

import { useEffect, useLayoutEffect, useRef, useState, type CSSProperties, type KeyboardEvent, type ReactNode } from 'react'
import { Objet } from '../accueil/nouveau/dessins'
import { infobulle, jouerAction } from './ActionsDossier'
import { nomEtQualite } from './canauxEdition'
import type { ActionDossierVue, DossierVue, ElementDossierVue, EtapesVue, GestePlan, RubanVue, VerbeActionsVue } from './types'

/** Un bouton du ruban. */
export interface ActionRuban {
  code: string
  libelle: string
  /** Son nom sous l'icone, quand le libelle n'y tient pas en deux lignes ; le menu et l'accessibilite gardent le libelle. */
  court?: string | undefined
  /** Son infobulle : ce qu'il fait, ou pourquoi il est grise. */
  detail: string
  /** Son image (wwwroot/objets/<jeu>/). */
  objet: string
  grise?: boolean
  /** Une bascule (le courriel d'une edition) : allumee ou non ; absent, un simple bouton. */
  presse?: boolean
  touche?: string | null
  /** Il ouvre un ecran dans un onglet. */
  ecran?: boolean
  jouer: () => void
}
/** Un choix a crans dans un groupe (Simple · LR · LRAR). */
export interface CransRuban {
  aria: string
  crans: { code: string, nom: string, titre: string, actif: boolean, inerte: boolean, prendre: () => void }[]
}
export interface GroupeRuban {
  nom: string
  actions: ActionRuban[]
  /** L'action qui reste grande quand la largeur manque ; a defaut, la premiere. */
  principale?: string | null
  crans?: CransRuban
}

/** L'image de chaque action du dossier, par son code (Metier/ActionsDossier.cs) ; un courrier (« courrier:CD_NOTIF ») prend celle des courriers. */
export const OBJETS_DOSSIER: Readonly<Record<string, string>> = {
  kbis: 'certificat', imprimerKbis: 'imprimante', imprimerArborescence: 'dossiers-rcs', requisitions: 'feuille', commandesWeb: 'arrivees',
  demandes: 'formalites', depotsJudiciaires: 'das', bodacc: 'actualites', cloture: 'finale', archivage: 'fichier',
  factures: 'comptabilite', encaissements: 'injonctions',
  courrier: 'modele', redaction: 'ordonnances', envoyerDossier: 'lettre', etiquettesInstance: 'champ',
  copierNumero: 'champ', copierSiren: 'reperes', consultationJudiciaire: 'affaires', audiences: 'calendrier', gedJudiciaire: 'versions',
  verrous: 'collegues', teletransmissions: 'suivis',
}

/** Les libelles du catalogue trop longs pour deux lignes sous une icone ; chacun reprend les mots du sien. */
const COURTS: Readonly<Record<string, string>> = {
  requisitions: 'Réquisitions', envoyerDossier: 'Envoyer le dossier', redaction: 'Rédaction',
}

/** Un modele de courrier porte un nom de longueur libre, que son bouton peut couper : l'infobulle le dit en entier. */
const nomDuCourrier = (a: ActionDossierVue) => a.code.startsWith('courrier:') ? `${a.libelle} : ` : ''

/** Les groupes de l'onglet « Dossier » : un par verbe de la barre d'actions. */
export function groupesDuDossier(verbes: VerbeActionsVue[], plan: GestePlan, copier: (texte: string, quoi: string) => void): GroupeRuban[] {
  const action = (a: ActionDossierVue): ActionRuban => ({
    code: a.code, libelle: a.libelle, court: COURTS[a.code], detail: nomDuCourrier(a) + infobulle(a), objet: OBJETS_DOSSIER[a.code.split(':')[0]!] ?? 'feuille',
    // TRA-014 (lot 37) : sans le droit de RIG v2, elle reste, grisee ; le clic remonte quand meme, la session dit le refus.
    grise: Boolean(a.refus), touche: a.touche, ecran: a.ecran, jouer: () => jouerAction(a, plan, copier),
  })
  return verbes.map((v) => ({ nom: v.verbe, principale: v.principale, actions: v.actions.map(action) }))
}

// ---- La place ----

/** La largeur d'un bouton, l'ecart entre deux, ce que le groupe prend autour (marges et filet), et le plus etroit d'un groupe (son nom
 *  et « +3 » y tiennent). La feuille lit les deux premieres (rig-ruban.css) : elles ne sont ecrites qu'ici. */
const BOUTON = 88, ECART = 2, AUTOUR = 17, GROUPE_MIN = 96
export const largeurGroupe = (boutons: number) => Math.max(GROUPE_MIN, boutons * BOUTON + Math.max(0, boutons - 1) * ECART) + AUTOUR

/** Combien de grands boutons montre chaque groupe (`tailles` : combien il en a) dans `largeur` pixels : un chacun, puis un de plus a
 *  chacun, tour apres tour, tant que le suivant tient. Un ruban plus large n'en montre jamais moins dans un groupe. */
export function grandsBoutons(tailles: number[], largeur: number): number[] {
  const grands = tailles.map((n) => Math.min(1, n))
  let total = grands.reduce((s, n) => s + largeurGroupe(n), 0)
  while (grands.some((n, i) => n < tailles[i]!)) {
    for (let i = 0; i < grands.length; i++) {
      if (grands[i]! >= tailles[i]!) continue
      const cout = largeurGroupe(grands[i]! + 1) - largeurGroupe(grands[i]!)
      if (total + cout > largeur) return grands
      grands[i]!++
      total += cout
    }
  }
  return grands
}

/** Les grands boutons d'un groupe, dans son ordre, et ce qui passe sous son nom. */
export function partager(g: GroupeRuban, nombre: number): { grands: ActionRuban[], reste: ActionRuban[] } {
  const devant = g.actions.find((a) => a.code === g.principale)
  const choisies = new Set([...(devant ? [devant] : []), ...g.actions.filter((a) => a !== devant)].slice(0, nombre))
  return { grands: g.actions.filter((a) => choisies.has(a)), reste: g.actions.filter((a) => !choisies.has(a)) }
}

// ---- Les onglets ----

/** « 2 requis », « 1 refusée » : ce qui manque a une etape ; vide, rien. */
function defautsDeLEtape(etapes: EtapesVue | null, index: number): string {
  const pas = etapes?.pas[index]
  if (!pas) return ''
  return pas.refuses > 0 ? `${pas.refuses} ${pas.refuses > 1 ? 'refusées' : 'refusée'}` : pas.manquants > 0 ? `${pas.manquants} requis` : ''
}

/** Ce que dit l'onglet de l'element. */
export function titreElement(e: ElementDossierVue, etapes: EtapesVue | null): string {
  switch (e.genre) {
    case 'piece': return e.titre
    case 'rubrique': return `${e.titre} · ${e.pieces}`
    case 'etape': return [e.titre, defautsDeLEtape(etapes, e.etape)].filter(Boolean).join(' · ')
    case 'edition': return `Édition · ${nomEtQualite(e.titre)[0]}`
  }
}

/** La couleur de l'onglet et du filet du ruban : celle de la rubrique, l'alerte d'une etape incomplete, sinon l'encre. */
export function teinteDuRuban({ surElement, element: e }: RubanVue, etapes: EtapesVue | null): { ton: 'dossier' | 'rubrique' | 'alerte' | 'encre', style?: CSSProperties } {
  if (!e || !surElement) return { ton: 'dossier' }
  if (e.genre === 'etape') return { ton: defautsDeLEtape(etapes, e.etape) ? 'alerte' : 'encre' }
  if (e.genre === 'edition') return { ton: 'encre' }
  return { ton: 'rubrique', ...(e.groupe > 0 ? { style: { '--g': `var(--rig-groupe-${e.groupe})` } as CSSProperties } : {}) }
}

export function OngletsRuban({ dossier: d, plan }: { dossier: DossierVue, plan: GestePlan }) {
  const { surElement, element } = d.ruban
  const cadre = useRef<HTMLDivElement>(null)
  const aller = (vers: 'dossier' | 'element') => { if ((vers === 'element') !== surElement) plan('rubanOnglet', vers) }
  // Les fleches passent d'un onglet a l'autre, comme tout jeu d'onglets.
  const touche = (e: KeyboardEvent) => {
    if (e.key !== 'ArrowLeft' && e.key !== 'ArrowRight') return
    e.preventDefault()
    const vers = e.key === 'ArrowRight' ? 'element' : 'dossier'
    if (!element && vers === 'element') return
    aller(vers)
    cadre.current?.querySelector<HTMLElement>(`[data-onglet="${vers}"]`)?.focus()
  }
  const onglet = (vers: 'dossier' | 'element', texte: string, montre: boolean, ton: string, style?: CSSProperties) => (
    <button type="button" role="tab" data-onglet={vers} aria-selected={montre} aria-controls="rig-ruban" tabIndex={montre ? 0 : -1} title={texte}
            className={`rig-ruban__onglet rig-ruban__onglet--${ton}` + (montre ? ' rig-ruban__onglet--montre' : '')} style={style}
            onClick={() => aller(vers)}>{texte}</button>
  )
  const { ton, style } = teinteDuRuban({ surElement: true, element }, d.etapes)
  return (
    <div ref={cadre} className="rig-ruban__onglets" role="tablist" aria-label="Agir sur" onKeyDown={touche}>
      {onglet('dossier', 'Dossier', !surElement, 'dossier')}
      {element && onglet('element', titreElement(element, d.etapes), surElement, ton, style)}
    </div>
  )
}

// ---- Les boutons ----

const Chevron = () => <svg viewBox="0 0 24 24" aria-hidden="true"><path d="M6 9l6 6 6-6"></path></svg>
/** Un ecran s'ouvre dans un onglet : la fleche le dit avant le clic. */
const VersEcran = () => <svg viewBox="0 0 24 24" aria-hidden="true"><path d="M7 17 17 7"></path><path d="M8 7h9v9"></path></svg>

function Grand({ a }: { a: ActionRuban }) {
  return (
    <button type="button" className={'rig-ruban__bouton' + (a.presse ? ' rig-ruban__bouton--presse' : '')} title={a.detail}
            aria-label={a.court && a.libelle} aria-disabled={a.grise || undefined} aria-pressed={a.presse} onClick={a.jouer}>
      <Objet nom={a.objet} classe="rig-ruban__objet" />
      <span className="rig-ruban__libelle">{a.court ?? a.libelle}</span>
    </button>
  )
}

function Crans({ aria, crans }: CransRuban) {
  return (
    <div className="rig-ruban__crans" role="radiogroup" aria-label={aria}>
      {crans.map((c) => (
        <button key={c.code} type="button" role="radio" aria-checked={c.actif} disabled={c.inerte} title={c.titre} onClick={c.prendre}>{c.nom}</button>
      ))}
    </div>
  )
}

/** Ce qui n'a pas la place de se montrer, sous un nom et son nombre : « Délivrer +3 », « Fiche +8 » (FicheRuban.tsx). `children` recoit
 *  de quoi le refermer. */
export function Deroulant({ nom, nombre, quoi, detail, aDroite, children }: {
  nom: string, nombre: number, quoi: string, detail: string, aDroite: boolean, children: (fermer: () => void) => ReactNode
}) {
  const s = nombre > 1 ? 's' : ''
  const menu = useRef<HTMLDetailsElement>(null)
  const [ouvert, poserOuvert] = useState(false)
  // Un clic ailleurs le referme -- l'ouverture d'un autre menu comprise.
  useEffect(() => {
    if (!ouvert) return
    const dehors = (e: PointerEvent) => { if (menu.current && !menu.current.contains(e.target as Node)) menu.current.open = false }
    document.addEventListener('pointerdown', dehors)
    return () => document.removeEventListener('pointerdown', dehors)
  }, [ouvert])
  return (
    <details ref={menu} className={'rig-ruban__autres' + (aDroite ? ' rig-ruban__autres--droite' : '')} onToggle={(e) => poserOuvert(e.currentTarget.open)}
             onKeyDown={(e) => {
               // Echap referme le menu SEUL : sans cela, il remonterait au document et fermerait l'affaire (clavier.ts).
               if (e.key !== 'Escape' || !e.currentTarget.open) return
               e.stopPropagation()
               e.currentTarget.open = false
             }}>
      <summary className="rig-ruban__nom" aria-label={`${nom} : ${nombre} autre${s} ${quoi}${s}`} title={detail}>{nom} <b>+{nombre}</b><Chevron /></summary>
      {children(() => { if (menu.current) menu.current.open = false })}
    </details>
  )
}

/** Ce qu'un groupe n'a pas la place de montrer en grand, sous son nom. */
function Autres({ nom, actions, aDroite }: { nom: string, actions: ActionRuban[], aDroite: boolean }) {
  return (
    <Deroulant nom={nom} nombre={actions.length} quoi="action" detail={actions.map((a) => a.libelle).join(' · ')} aDroite={aDroite}>
      {(fermer) => (
        <div className="rig-ruban__menu" role="menu" aria-label={nom}>
          {actions.map((a) => (
            <button key={a.code} type="button" role="menuitem" title={a.detail} aria-disabled={a.grise || undefined} onClick={() => { fermer(); a.jouer() }}>
              <Objet nom={a.objet} classe="rig-ruban__objet" />
              <span>{a.libelle}</span>
              {a.ecran && <VersEcran />}
              {/* L'espace separe la lettre du libelle pour un lecteur d'ecran. */}
              {a.touche && <>{' '}<kbd className="rig-vged__agir-touche">{a.touche}</kbd></>}
            </button>
          ))}
        </div>
      )}
    </Deroulant>
  )
}

export function Ruban({ groupes }: { groupes: GroupeRuban[] }) {
  const cadre = useRef<HTMLDivElement>(null)
  const [largeur, poserLargeur] = useState(0)
  // Avant l'affichage (pas de saut visible), puis a chaque changement de largeur. Sa largeur ne depend pas de ses boutons (flex: 1 1 0,
  // rig-ruban.css) : aucune boucle. Sans mise en page (vue cachee, tests), elle vaut 0 : un grand bouton par groupe, le reste au menu.
  useLayoutEffect(() => {
    const c = cadre.current
    if (!c) return
    const lire = () => poserLargeur(c.clientWidth)
    lire()
    if (typeof ResizeObserver === 'undefined') return
    const observateur = new ResizeObserver(lire)
    observateur.observe(c)
    return () => observateur.disconnect()
  }, [])
  // Un groupe a crans ne se partage pas : ses crans tiennent dans la largeur d'un bouton.
  const nombres = grandsBoutons(groupes.map((g) => g.actions.length + (g.crans ? 1 : 0)), largeur)
  return (
    <div ref={cadre} className="rig-ruban__groupes" role="toolbar" aria-label="Actions"
         style={{ '--rig-ruban-bouton': `${BOUTON}px`, '--rig-ruban-ecart': `${ECART}px`, '--rig-ruban-groupe': `${GROUPE_MIN}px` } as CSSProperties}>
      {groupes.map((g, i) => {
        const { grands, reste } = partager(g, nombres[i]! - (g.crans ? 1 : 0))
        return (
          <div key={g.nom} className="rig-ruban__groupe" role="group" aria-label={g.nom}>
            <div className="rig-ruban__boutons">
              {grands.map((a) => <Grand key={a.code} a={a} />)}
              {g.crans && <Crans {...g.crans} />}
            </div>
            {reste.length > 0 ? <Autres nom={g.nom} actions={reste} aDroite={i > 1} /> : <span className="rig-ruban__nom">{g.nom}</span>}
          </div>
        )
      })}
    </div>
  )
}
