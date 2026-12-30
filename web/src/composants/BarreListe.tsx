// LA BARRE D'UNE LISTE (/draft du 17/12/2026, conv-2696, proposition 4 « La barre », choisie « partout ») : le titre, les criteres
// poses et la recherche dans UN seul objet. Un critere pose est un jeton qu'un clic retire ; un critere s'ecrit aussi dans le
// champ : le debut d'un mot connu (« en c… ») montre sa suite, Tab ou la fleche droite le pose, l'espace aussi quand il est entier
// (« 2024 » puis espace) ; Retour arriere dans un champ vide retire le dernier.
//
// Trop de jetons pour la largeur : les plus anciens se rangent dans un « +2 » (conv-2714), le dernier pose reste toujours lisible.
//
// Elle ne sait rien des ecrans : EnteteListe (ListeModerne.tsx) lui donne les jetons poses et les criteres offerts, qu'elle prend aux
// cartes chiffrees, aux vues, au panneau de filtres et aux lignes. Styles : wwwroot/rig-listes.css, classes rig-lm-tete et suivantes.
//
// « Exporter » (TRA-026, lot 11 du plan « Reconstruction de RIG — phase 3 », 18/12/2026) : la liste que l'agent voit, en classeur .xlsx
// enregistre sur le poste (exporterClasseur, ListeModerne.tsx). Le bouton dit ce qu'il a fait, ou pourquoi rien n'est exporte.

import { useContext, useLayoutEffect, useRef, useState, type KeyboardEvent, type ReactNode } from 'react'
import { normaliser } from '../format'
import { EcranVisible } from '../plan/visibilite'
import { Vignette } from './Vignette'

export interface FiltreRapide {
  valeur: string
  changer: (valeur: string) => void
  /** Le texte gris du champ : « Aller a une affaire… ». */
  indication: string
  /** Au survol du champ ; par defaut, sa touche. */
  infobulle?: string | undefined
  /** Faux : Ctrl K reste a la palette de l'application (la page Recherche, qui en est la version etalee). */
  ctrlK?: boolean | undefined
  /** Entree dans le champ (aller a la ligne trouvee). */
  valider?: (() => void) | undefined
  /** Fleche bas (1) ou haut (-1) dans le champ : passer d'une ligne a l'autre sans le quitter. */
  parcourir?: ((sens: 1 | -1) => void) | undefined
}

/** Un critere pose, montre dans la barre ; un clic le retire. */
export interface Jeton { cle: string; libelle: string; retirer: () => void }

/** Un critere que le champ sait completer. */
export interface Offert {
  cle: string
  libelle: string
  poser: () => void
  /** Une annee : elle peut n'etre que le debut d'un numero de dossier (« 2026 B 00490 »). */
  annee?: boolean | undefined
}

/** Le critere que la fin du texte est en train d'ecrire, et la longueur de ce qui en est deja ecrit ; null : aucun. */
export function enCoursDEcriture(texte: string, offerts: readonly Offert[]): { offert: Offert; ecrit: number } | null {
  const mots = normaliser(texte).trim().split(/\s+/)
  for (let i = 0; i < mots.length; i++) {
    const fin = mots.slice(i).join(' ')
    if (fin.length < 2) continue
    const offert = offerts.find((o) => normaliser(o.libelle).startsWith(fin))
    if (offert) return { offert, ecrit: fin.length }
  }
  return null
}

/** La suite d'une annee posee a l'espace qui trahit un numero de dossier : « B 00490 », « F123 ». */
const SUITE_DE_NUMERO = /^\s*[a-z]{1,2}\s?\d/i

/** Trois traits de plus en plus courts : filtrer. */
export const Filtrer = <svg viewBox="0 0 24 24" aria-hidden="true"><path d="M4 6.5h16M7.5 12h9M10.5 17.5h3" /></svg>
const Croix = <svg viewBox="0 0 12 12" aria-hidden="true"><path d="M3 3l6 6M9 3 3 9" /></svg>
/** Une fleche vers un plateau : celle de l'export de la barre de selection (ListeModerne.tsx), dessinee a l'identique. */
const VersLePoste = (
  <svg viewBox="0 0 16 16" width={13} height={13} fill="none" stroke="currentColor" strokeWidth={1.8} strokeLinecap="round" strokeLinejoin="round" aria-hidden="true">
    <path d="M8 2.5v7.5M5 7l3 3 3-3M3 12.5h10" />
  </svg>
)

/** Ce que l'export a fait : le classeur enregistre, ou pourquoi rien ne l'est. */
export interface IssueExport { ok: boolean; message: string }

/** « Exporter » : le bouton, et ce qu'il a dit au dernier clic. Un second clic pendant l'export n'en lance pas un autre. */
function BoutonExporter({ exporter }: { exporter: () => Promise<IssueExport> }) {
  const [enCours, poserEnCours] = useState(false)
  const [issue, poserIssue] = useState<IssueExport | null>(null)
  async function lancer() {
    poserEnCours(true)
    poserIssue(null)
    try {
      poserIssue(await exporter())
    } catch (e) {
      poserIssue({ ok: false, message: `La liste n'a pas été exportée : ${e instanceof Error ? e.message : String(e)}` })
    } finally {
      poserEnCours(false)
    }
  }
  return (
    <>
      <button type="button" className="rig-lm-outil" disabled={enCours} onClick={() => { void lancer() }}
              title="Exporter la liste dans un classeur (.xlsx), telle qu'elle est affichée">
        {VersLePoste}{enCours ? 'Export…' : 'Exporter'}
      </button>
      {issue && <span className="rig-lm-synthese" role="status" data-ok={issue.ok} title={issue.message}>{issue.message}</span>}
    </>
  )
}

/**
 * Ctrl K pose le curseur dans le champ : ecoute a la CAPTURE avec preventDefault, comme Commandes web, pour passer avant la palette de
 * l'application (Application.tsx), et seulement quand l'ecran est MONTRE (plan/visibilite.ts) -- un onglet cache volerait sinon la touche
 * a l'ecran visible. L'ecoute est posee A L'AFFICHAGE (useLayoutEffect) : posee par un effet differe, une frappe arrivee entre l'affichage
 * du champ et cet effet n'etait pas prise (rouge intermittent d'EcranSupervision.test.tsx sous charge, reproduit par le test « des que le
 * champ est affiche »).
 */
export function BarreListe({ titre, titreMontre = false, synthese, detail, filtre, jetons: recus = [], offerts = [], montrerTout, dessous, exporter, classe, children }: {
  titre: string
  /** Montre a cote du champ ; sinon, avec un champ, il n'est que lu par un lecteur d'ecran. */
  titreMontre?: boolean | undefined
  synthese?: ReactNode
  detail?: string | undefined
  filtre?: FiltreRapide | undefined
  jetons?: readonly Jeton[] | undefined
  offerts?: readonly Offert[] | undefined
  /** Clic sur « +2 » : ouvrir les filtres, ou tous se lisent ; deja ouverts, rien. */
  montrerTout?: (() => void) | undefined
  /** Sous le champ, dans la barre : les filtres d'un ecran qui n'a pas de panneau (Commandes web). */
  dessous?: ReactNode
  /** « Exporter » : la liste affichee en classeur (exporterClasseur, ListeModerne.tsx) ; absent, pas de bouton. */
  exporter?: (() => Promise<IssueExport>) | undefined
  /** Une classe de plus sur la barre : « rig-panneau » la peint en panneau, de la matiere choisie dans les reglages (rig-panneaux.css). */
  classe?: string | undefined
  /** A droite du compte : le bouton « Filtres », le choix « Un dossier | Par lot ». */
  children?: ReactNode
}) {
  const visible = useContext(EcranVisible)
  const champ = useRef<HTMLInputElement>(null)
  // L'annee que l'espace vient de poser, tant que la suite peut encore en faire un numero de dossier.
  const anneePosee = useRef<string | null>(null)
  const avecCtrlK = filtre !== undefined && filtre.ctrlK !== false
  useLayoutEffect(() => {
    if (!visible || !avecCtrlK) return
    const surTouche = (e: globalThis.KeyboardEvent) => {
      if (!(e.ctrlKey || e.metaKey) || e.key.toLowerCase() !== 'k' || !champ.current) return
      e.preventDefault()
      champ.current.focus()
      champ.current.select()
    }
    window.addEventListener('keydown', surTouche, true)
    return () => window.removeEventListener('keydown', surTouche, true)
  }, [visible, avecCtrlK])

  // Dans l'ordre ou l'agent les a poses : Retour arriere retire le dernier, et c'est lui qui reste lisible.
  const ordre = useRef<string[]>([])
  ordre.current = [...ordre.current.filter((cle) => recus.some((j) => j.cle === cle)), ...recus.map((j) => j.cle).filter((cle) => !ordre.current.includes(cle))]
  const jetons = [...recus].sort((a, b) => ordre.current.indexOf(a.cle) - ordre.current.indexOf(b.cle))
  const barre = useRef<HTMLDivElement>(null)
  // Un champ du panneau est lui-meme un jeton : ceci tourne a chaque lettre tapee. Mesure du 23/12/2026 (conv-3106, 8 ecrans ouverts) : 250 ms
  // par lettre, dont 96 a chaque « +N » pose par textContent. Remplacer un noeud fait reevaluer tous les :has() de la page a la lecture
  // suivante ; changer le texte en place en coute 2. Une lecture dit combien ranger, une seconde le confirme.
  const ranger = () => {
    const l = barre.current?.querySelector<HTMLElement>('.rig-lm-jetons'), plus = l?.querySelector<HTMLElement>('.rig-lm-jetons__plus')
    if (!l || !plus) return
    const tous = [...l.querySelectorAll<HTMLElement>('.rig-lm-jeton')]
    plus.hidden = true
    for (const j of tous) j.hidden = false
    const trop = l.scrollWidth - l.clientWidth - 1
    if (trop <= 0 || tous.length < 2) return
    const bords = tous.map((j) => j.offsetLeft)
    let n = Math.max(1, bords.findIndex((b) => b - bords[0]! >= trop))
    for (const j of tous.slice(0, n)) j.hidden = true
    plus.hidden = false
    for (; ; n++) {
      if (plus.firstChild) plus.firstChild.nodeValue = `+${n}`
      else plus.textContent = `+${n}`
      if (n >= tous.length - 1 || l.scrollWidth <= l.clientWidth + 1) break
      tous[n]!.hidden = true
    }
    const s = n > 1 ? 's' : ''
    plus.setAttribute('aria-label', `${n} autre${s} filtre${s} posé${s}`)
    plus.title = tous.slice(0, n).map((j) => j.textContent).join(' · ')
  }
  useLayoutEffect(ranger, [jetons.map((j) => j.libelle).join('\n')])
  // La place change aussi quand la barre, ou ce qui la partage avec les jetons (le compte), change de largeur.
  useLayoutEffect(() => {
    if (typeof ResizeObserver === 'undefined' || !barre.current) return
    const voisins = [...barre.current.querySelectorAll<HTMLElement>('.rig-lm-jetons, .rig-lm-cherche')]
    let place = NaN
    const observateur = new ResizeObserver(() => {
      const avant = place
      place = voisins.reduce((s, e) => s + e.clientWidth, 0)
      if (Math.abs(place - avant) > 2 || Number.isNaN(avant)) ranger()
    })
    for (const e of [barre.current, ...voisins]) observateur.observe(e)
    return () => observateur.disconnect()
  }, [jetons.length > 0])

  const suite = filtre ? enCoursDEcriture(filtre.valeur, offerts) : null
  const reste = suite && !/\s$/.test(filtre!.valeur) ? suite.offert.libelle.slice(suite.ecrit) : null

  /** Le mot devient un jeton : il quitte le texte, ce qui le precede y reste. */
  function poser(offert: Offert, texte: string, ecrit: number) {
    const avant = texte.trimEnd()
    filtre!.changer(avant.slice(0, avant.length - ecrit).trimStart())
    offert.poser()
  }
  function saisir(texte: string) {
    const annee = anneePosee.current
    if (annee !== null && SUITE_DE_NUMERO.test(texte)) {
      anneePosee.current = null
      jetons.find((j) => j.libelle === annee)?.retirer()
      filtre!.changer(`${annee} ${texte.trimStart()}`)
      return
    }
    if (/\S\s$/.test(texte)) {
      const entier = enCoursDEcriture(texte, offerts)
      if (entier && normaliser(entier.offert.libelle).length === entier.ecrit) {
        anneePosee.current = entier.offert.annee ? entier.offert.libelle : null
        poser(entier.offert, texte, entier.ecrit)
        return
      }
    }
    filtre!.changer(texte)
  }
  function surTouche(e: KeyboardEvent<HTMLInputElement>) {
    if (!filtre) return
    const auBout = champ.current?.selectionStart === filtre.valeur.length
    if (suite && reste !== null && !e.shiftKey && (e.key === 'Tab' || (e.key === 'ArrowRight' && auBout))) {
      e.preventDefault()
      poser(suite.offert, filtre.valeur, suite.ecrit)
    } else if (e.key === 'Backspace' && filtre.valeur === '' && jetons.length > 0) {
      e.preventDefault()
      jetons[jetons.length - 1]!.retirer()
    } else if ((e.key === 'ArrowDown' || e.key === 'ArrowUp') && filtre.parcourir) {
      e.preventDefault()
      filtre.parcourir(e.key === 'ArrowDown' ? 1 : -1)
    } else if (e.key === 'Enter' && filtre.valider) { e.preventDefault(); filtre.valider() }
    // Echap vide d'abord le champ ; il n'atteint pas l'application (qui fermerait l'ecran).
    else if (e.key === 'Escape' && filtre.valeur !== '') { e.preventDefault(); filtre.changer('') }
  }

  return (
    <div ref={barre} className={`rig-lm-tete${filtre ? '' : ' rig-lm-tete--sans-champ'}${dessous ? ' rig-lm-tete--dessous' : ''}${classe ? ` ${classe}` : ''}`}>
      <span className="rig-lm-tete__tour" aria-hidden="true"><i /></span>
      {/* Le dessin de la vue, avant tout le reste (Vignette.tsx) : son titre n'est souvent que lu. */}
      <Vignette de={titre} classe="rig-lm-tete__vignette" />
      {filtre && <svg className="rig-lm-tete__loupe" viewBox="0 0 24 24" aria-hidden="true"><circle cx="11" cy="11" r="7" /><path d="m20 20-4-4" /></svg>}
      {jetons.length > 0 && (
        <span className="rig-lm-jetons" role="group" aria-label="Filtres posés">
          <button type="button" className="rig-lm-jetons__plus" hidden onClick={montrerTout} />
          {jetons.map((j) => (
            <button key={j.cle} type="button" className="rig-lm-jeton" title={`Retirer « ${j.libelle} »`} aria-label={`Retirer le filtre ${j.libelle}`}
                    onClick={() => { j.retirer(); champ.current?.focus() }}>
              <span>{j.libelle}</span>{Croix}
            </button>
          ))}
        </span>
      )}
      {filtre && (
        <label className="rig-lm-cherche">
          {reste !== null && (
            <span className="rig-lm-cherche__suite" aria-hidden="true"><i>{filtre.valeur}</i>{reste}<kbd className="rig-lm-touche">Tab</kbd></span>
          )}
          <input ref={champ} className="rig-lm-cherche__saisie" aria-label={filtre.indication} placeholder={filtre.indication}
                 title={filtre.infobulle ?? (avecCtrlK ? 'Ctrl K' : undefined)} aria-keyshortcuts={avecCtrlK ? 'Control+K' : undefined}
                 spellCheck={false} autoComplete="off" value={filtre.valeur} onChange={(e) => saisir(e.target.value)} onKeyDown={surTouche} />
        </label>
      )}
      {filtre && filtre.valeur !== '' && (
        <button type="button" className="rig-lm-tete__vider" aria-label="Effacer la recherche" title="Effacer la recherche (Échap)"
                onClick={() => { filtre.changer(''); champ.current?.focus() }}>{Croix}</button>
      )}
      <div className="rig-lm-tete__textes">
        <div className={filtre && !titreMontre ? 'rig-lm-titre rig-lm-lu' : 'rig-lm-titre'}>{titre}</div>
        {synthese !== undefined && <div className="rig-lm-synthese" title={detail}>{synthese}</div>}
      </div>
      {children}
      {exporter && <BoutonExporter exporter={exporter} />}
      {dessous && <div className="rig-lm-tete__dessous">{dessous}</div>}
    </div>
  )
}
