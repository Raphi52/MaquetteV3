// « DANS TOUS LES GREFFES » : la recherche nationale dans la recherche de l'accueil (la palette
// accrochee a sa barre, composants/Palette.tsx) et dans la page « Recherche » (ecrans/EcranRecherche.tsx).
// Pilote plan-d1422f81, lot 3 (10/12/2026) ; mode d'emploi : docs/recherche-nationale.md.
//
// La recherche est faite par le SERVEUR (route /recherche/nationale, Pont/RechercheNationale.cs) : il
// decide quels greffes le greffe de l'agent voit, l'ecran n'en sait rien. Ce fichier tient ce qui est
// affichage et frappe :
//   - la frappe ne part pas a chaque touche : elle part quand elle se pose (DELAI_NATIONALE), et
//     seulement a partir de deux caracteres ;
//   - le choix des greffes : tous, un, ou quelques-uns coches (retenu par le C#) ;
//   - ce que dit la section quand elle n'a pas de fiche : recherche en cours, index ou serveur
//     indisponible, aucune fiche -- jamais une section vide ;
//   - TOUT, PAGE PAR PAGE (10/12/2026) : le titre dit le nombre total de lignes, pas celles chargees ;
//     quand le bas de la liste approche, « paletteNationaleSuite » demande les suivantes (SuiteNationale) ;
//   - LE CLIC (10/12/2026) : une ligne ou une sous-ligne depliee ouvre son dossier, ou recentre la recherche
//     sur son SIREN quand elle n'a pas de numero (clicFiche).

import { useEffect, useRef } from 'react'
import type { ReactNode, RefObject } from 'react'
import type { FicheNationale, GestePlan, NationalePaletteVue } from '../plan/types'

/** La frappe part vers le serveur quand elle s'est posee depuis ce delai (ms). */
export const DELAI_NATIONALE = 250

/** En dessous, rien ne part (RoutesRechercheNationale.LongueurMin du serveur). */
export const LONGUEUR_MIN_NATIONALE = 2

/** Remonte « paletteNationale » avec le texte quand la frappe s'est posee : une touche tapee avant
 *  le delai annule l'envoi precedent. Seul le TEXTE relance le minuteur : la vue qui revient du C#
 *  (et un nouveau `plan`) ne le relance pas, sinon chaque reponse redemanderait la recherche. */
export function useRechercheNationale(texte: string, plan: GestePlan): void {
  const t = texte.trim()
  const gestePlan = useRef(plan)
  gestePlan.current = plan
  useEffect(() => {
    if (t.length < LONGUEUR_MIN_NATIONALE) return
    const minuteur = window.setTimeout(() => gestePlan.current('paletteNationale', t), DELAI_NATIONALE)
    return () => window.clearTimeout(minuteur)
  }, [t])
}

const TYPES: Record<string, string> = {
  entreprise: 'Entreprise', etablissement: 'Établissement', dirigeant: 'Dirigeant', partie: 'Partie',
  dossier_judiciaire: 'Dossier judiciaire',
}

const CORRESPONDANCES: Record<string, string> = { exact: 'exact', debut: 'début de mot', approchant: 'approchant' }

/** « 421760612 » → « 421 760 612 » ; un autre numero reste tel quel. */
export function sirenLisible(siren: string): string {
  return /^\d{9}$/.test(siren) ? `${siren.slice(0, 3)} ${siren.slice(3, 6)} ${siren.slice(6)}` : siren
}

/** La deuxieme ligne d'une fiche : son type, son SIREN, son numero, sa ville. */
export function detailFiche(f: FicheNationale): string {
  return [
    TYPES[f.type] ?? f.type,
    f.siren ? `SIREN ${sirenLisible(f.siren)}` : '',
    f.numero ? `n° ${f.numero}` : '',
    f.ville ?? '',
  ].filter((x) => x.length > 0).join(' · ')
}

/** Les types de fiche dont le numero est un n° de role ou de dossier judiciaire : une affaire judiciaire. */
const JUDICIAIRES = ['partie', 'dossier_judiciaire']

/** Ce que fait le clic (et Entree) sur une ligne ou une sous-ligne de « Dans tous les greffes ». */
export interface ClicFiche { libelle: string, detail: string, faire: () => void }

/** Le clic d'une ligne (ou d'une sous-ligne, son SIREN etant celui de sa societe) :
 *   - avec un numero : son dossier s'ouvre (« paletteFiche », Pont/RechercheNationale.cs, OuvrirFicheNationale), une
 *     affaire judiciaire pour une partie ou un dossier judiciaire ;
 *   - sans numero, avec un SIREN : la recherche se recentre sur ce SIREN (`chercher`) -- les dossiers de ton greffe, des
 *     autres greffes, ou « Ouvrir un dossier pour ce SIREN » ;
 *   - ni l'un ni l'autre : null, rien a ouvrir (une fiche seule : la palette copie son nom, la page la laisse inerte). */
export function clicFiche(f: FicheNationale, plan: GestePlan, chercher: (siren: string) => void): ClicFiche | null {
  const { numero, siren } = f
  if (numero) {
    const judiciaire = JUDICIAIRES.includes(f.type)
    return {
      libelle: judiciaire ? 'Ouvrir l\'affaire' : 'Ouvrir le dossier', detail: `n° ${numero} · greffe ${f.greffe}`,
      faire: () => plan('paletteFiche', { greffe: f.greffe, numero, siren, libelle: f.libelle, type: f.type }),
    }
  }
  if (siren) return { libelle: 'Chercher ce SIREN', detail: `${sirenLisible(siren)} · ses dossiers dans les greffes`, faire: () => chercher(siren) }
  return null
}

/** Une sous-ligne du detail, avec le SIREN de sa societe quand elle n'en porte pas. */
function sousFiche(d: FicheNationale, societe: FicheNationale): FicheNationale {
  return d.siren ? d : { ...d, siren: societe.siren }
}

// Ce qu'une societe regroupe, en mots (lot 5) : les parties de ses dossiers comptent comme des dossiers.
const REGROUPES: Record<string, [string, string]> = {
  etablissement: ['établissement', 'établissements'], partie: ['dossier', 'dossiers'],
  dirigeant: ['mandat de dirigeant', 'mandats de dirigeant'], entreprise: ['autre fiche entreprise', 'autres fiches entreprise'],
  dossier_judiciaire: ['dossier judiciaire', 'dossiers judiciaires'],
}

/** « 4 établissements · 11 dossiers » : ce qu'une ligne regroupe ; vide pour une fiche seule. */
export function regroupeLisible(f: FicheNationale): string {
  return f.regroupe.map((c) => {
    const [un, plusieurs] = REGROUPES[c.type] ?? [c.type, c.type]
    return `${c.nombre} ${c.nombre > 1 ? plusieurs : un}`
  }).join(' · ')
}

/** Le bouton qui deplie le detail d'une societe : ce qu'elle regroupe, en chiffres. Rien pour une
 *  fiche seule. Le clic ne choisit pas la ligne (elle ouvrirait son dossier, ou chercherait son SIREN). */
export function DeplierGroupe({ fiche, deplie, basculer }: { fiche: FicheNationale, deplie: boolean, basculer: () => void }) {
  if (fiche.regroupe.length === 0) return null
  return (
    <button type="button" tabIndex={-1} className="rig-nationale__deplier" aria-expanded={deplie}
            title={deplie ? 'Replier le détail' : 'Déplier le détail'}
            onClick={(e) => { e.stopPropagation(); basculer() }}>
      <span aria-hidden="true">{deplie ? '▾' : '▸'}</span> {regroupeLisible(fiche)}
    </button>
  )
}

/** Le detail d'une societe : ses fiches regroupees, chacune avec son type, son numero et sa ville
 *  (le SIREN est celui de la ligne) ; le serveur en liste au plus 30, le reste est dit. Avec `plan` et
 *  `chercher`, chaque sous-ligne se clique comme une ligne (clicFiche) : son dossier, ou son SIREN. */
export function DetailGroupe({ fiche, saisie, Surligne, plan, chercher }: {
  fiche: FicheNationale, saisie: string, Surligne: (p: { texte: string, saisie: string }) => ReactNode,
  plan?: GestePlan, chercher?: (siren: string) => void,
}) {
  const total = fiche.regroupe.reduce((n, c) => n + c.nombre, 0)
  return (
    <div className="rig-nationale__detail" role="group" aria-label={'Fiches regroupées sous ' + fiche.libelle}>
      {fiche.detail.map((d) => {
        const clic = plan && chercher ? clicFiche(sousFiche(d, fiche), plan, chercher) : null
        return (
          <div key={d.id} className={'rig-nationale__sous-ligne' + (clic ? ' rig-nationale__sous-ligne--clic' : '')}
               title={clic ? `${clic.libelle} · ${clic.detail}` : undefined}
               // La sous-ligne vit dans une ligne (ou son apercu) : son clic ne choisit pas la ligne du dessus.
               onClick={clic ? (e) => { e.stopPropagation(); clic.faire() } : undefined}>
            <span className="rig-nationale__sous-type">{TYPES[d.type] ?? d.type}</span>
            <span className="rig-palette__t1"><Surligne texte={d.libelle} saisie={saisie} /></span>
            <span className="rig-palette__t2">{[d.numero ? `n° ${d.numero}` : '', d.ville ?? ''].filter((x) => x.length > 0).join(' · ')}</span>
          </div>
        )
      })}
      {total > fiche.detail.length && (
        <div className="rig-nationale__sous-ligne rig-palette__t2">… et {total - fiche.detail.length} autres fiches, non listées</div>
      )}
    </div>
  )
}

/** Le genre de correspondance, en mots : exact, debut de mot, approchant. */
export function correspondanceLisible(c: string): string {
  return CORRESPONDANCES[c] ?? c
}

/** Ce que veut dire le genre de correspondance, pour l'apercu. */
export function correspondanceExpliquee(c: string): string {
  switch (c) {
    case 'exact': return 'Chaque mot tapé est dans la fiche, accents et casse ignorés.'
    case 'debut': return 'Chaque mot tapé commence un mot de la fiche.'
    case 'approchant': return 'Trouvée à une ou deux fautes près.'
    default: return ''
  }
}

/** Les greffes a interroger : « Tous », puis un bouton par greffe visible. Depuis « Tous », un clic
 *  ne garde que ce greffe ; ensuite un clic en ajoute ou en retire un ; retirer le dernier revient a
 *  tous. */
export function ChoixGreffes({ nationale, plan, apres }: { nationale: NationalePaletteVue, plan: GestePlan, apres?: () => void }) {
  const greffes = nationale.greffes
  if (greffes.length < 2) return null
  const coches = greffes.filter((g) => g.coche).map((g) => g.code)
  const tous = coches.length === greffes.length
  const choisir = (codes: string[]) => {
    plan('paletteGreffes', codes.length === greffes.length ? [] : codes)
    apres?.()
  }
  const basculer = (code: string) => {
    if (tous) { choisir([code]); return }
    const suivants = coches.includes(code) ? coches.filter((c) => c !== code) : [...coches, code]
    choisir(suivants.length === 0 ? [] : suivants)
  }
  return (
    <span className="rig-nationale__greffes" role="group" aria-label="Greffes interroges">
      <button type="button" tabIndex={-1} aria-pressed={tous}
              className={'rig-nationale__greffe' + (tous ? ' rig-nationale__greffe--coche' : '')}
              onClick={() => choisir([])}>Tous</button>
      {greffes.map((g) => (
        <button key={g.code} type="button" tabIndex={-1} aria-pressed={!tous && g.coche}
                className={'rig-nationale__greffe' + (!tous && g.coche ? ' rig-nationale__greffe--coche' : '')}
                onClick={() => basculer(g.code)}>{g.code}</button>
      ))}
    </span>
  )
}

/** « 1 234 », ou « ≈ 935 628 » quand le moteur l'estime. */
function nombreLisible(n: number, estime: boolean): string {
  return (estime ? '≈ ' : '') + n.toLocaleString('fr-FR')
}

/** Le compte du titre de la section : le total des lignes qui repondent, toutes pages comprises ;
 *  undefined tant qu'il n'est pas connu. */
export function compteNationale(nationale: NationalePaletteVue): string | undefined {
  return nationale.etat === 'pret' ? nombreLisible(nationale.total, nationale.totalEstime) : undefined
}

/** Le bas de la section quand des lignes restent a charger. Quand il approche de l'ecran (300 px sous
 *  le bas de `defilant`, la liste qui defile), il demande les suivantes ; une fois arrivees, s'il est
 *  encore a l'ecran, il redemande, jusqu'a remplir la liste. Le bouton fait la meme chose a la main
 *  (et sans IntersectionObserver). Une suite en panne ne se redemande pas seule : « Reessayer ». */
export function SuiteNationale({ nationale, plan, defilant }: {
  nationale: NationalePaletteVue, plan: GestePlan, defilant: RefObject<HTMLElement | null>,
}) {
  const bas = useRef<HTMLDivElement>(null)
  const gestePlan = useRef(plan)
  gestePlan.current = plan
  const chargees = nationale.fiches.length
  const demandable = nationale.etat === 'pret' && nationale.suite && !nationale.suiteEnCours && nationale.motifSuite === null
  useEffect(() => {
    const cible = bas.current
    if (!demandable || !cible || typeof IntersectionObserver === 'undefined') return
    const io = new IntersectionObserver((entrees) => {
      if (entrees.some((e) => e.isIntersecting)) gestePlan.current('paletteNationaleSuite')
    }, { root: defilant.current, rootMargin: '0px 0px 300px 0px' })
    io.observe(cible)
    return () => io.disconnect()
  }, [demandable, chargees, defilant])

  if (nationale.etat !== 'pret') return null
  const reste = Math.max(nationale.total - chargees, 0)
  const demander = () => plan('paletteNationaleSuite')
  if (nationale.motifSuite !== null) {
    return (
      <div className="rig-nationale__suite rig-nationale__etat--panne" role="status">
        <span className="rig-palette__t2">{nationale.motifSuite}</span>
        <button type="button" tabIndex={-1} className="rig-nationale__plus" onClick={demander}>Réessayer</button>
      </div>
    )
  }
  if (nationale.suite) {
    return (
      <div ref={bas} className="rig-nationale__suite" role="status">
        {nationale.suiteEnCours
          ? <span className="rig-palette__t2">Chargement des lignes suivantes…</span>
          : <button type="button" tabIndex={-1} className="rig-nationale__plus" onClick={demander}>
              Afficher la suite{reste > 0 ? ` · ${nombreLisible(reste, nationale.totalEstime)} de plus` : ''}
            </button>}
      </div>
    )
  }
  // Plus de suite, mais pas tout : le moteur ne lit pas plus loin (10 000 fiches).
  if (reste > 0) {
    return (
      <div className="rig-nationale__suite" role="status">
        <span className="rig-palette__t2">
          Les {nombreLisible(chargees, false)} premières lignes sur {nombreLisible(nationale.total, nationale.totalEstime)} :
          précise la recherche pour voir les autres.
        </span>
      </div>
    )
  }
  return null
}

/** La ligne de la section quand elle n'a pas de fiche a montrer ; null quand elle en a. */
export function EtatNationale({ nationale }: { nationale: NationalePaletteVue }) {
  if (nationale.etat === 'indisponible') {
    return (
      <div className="rig-nationale__etat rig-nationale__etat--panne" role="status">
        <span className="rig-palette__t1">{nationale.motif}</span>
        {nationale.cause && <span className="rig-palette__t2" title={nationale.cause}>{nationale.cause}</span>}
      </div>
    )
  }
  if (nationale.etat === 'attente') {
    return <div className="rig-nationale__etat" role="status"><span className="rig-palette__t2">Recherche en cours…</span></div>
  }
  if (nationale.fiches.length === 0) {
    return <div className="rig-nationale__etat" role="status"><span className="rig-palette__t2">Aucune fiche dans ces greffes.</span></div>
  }
  return null
}
