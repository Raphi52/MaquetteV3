// LA FICHE EN « PASSEPORT ET ONGLETS » (/draft du 11/12/2026, conv-2477 : Raphael a choisi la proposition 3 du tour 3, « À saisir / À
// lire », pour toutes les vues de saisie et de lecture). Elle remplace le « sommaire sombre » aux cartes repliables (conv-2476).
// A gauche, le PASSEPORT, habille comme le menu de gauche de RigV3 (jetons --rig-rail-*, rig-charte.css : panneau fonce en clair et en
// sombre, blanc dans « Violet pilules », comme le menu) : le retour aux resultats, l'objet ouvert (la procedure, son nom, ses precisions),
// puis ses sections numerotees -- chacune dit ses champs requis, ou le nombre de lignes lues de ses sous-listes --, et a son pied l'etat
// de l'objet, la source de la fiche et le bilan. A droite, UNE section a la fois (Sections, onglets), coupee en « À saisir » et « À lire »
// (commun.tsx). Un clic dans le passeport, ou Ctrl+1…9, montre une autre section. Un refus ou un controle qui pose des rouges (tourRouges)
// montre la premiere section qui en porte si la section montree n'en porte aucun : l'agent est amene au champ fautif (useErreurs), jamais
// cache derriere une autre section. Corriger un champ ne change jamais de section.
// Maquette : D:\AutoWinOS\.autowin-tmp\conv-2477\generer3.mjs (v3) ; preuve : FicheSommaire.test.tsx.
// LES SECTIONS UTILES D'ABORD (plan-2e5c5f29, lot 2, 21/12/2026) : quand la fiche lue dit les sections dont le metier de l'objet se sert
// (FicheVue.sectionsUtiles ; « Modifier une instance » : LecteurInstanceJudiciaire.SectionsUtilesDe, mesure sur RIG_DEV), le passeport les
// numerote d'abord et replie les autres sous « Autres étapes ». Rien n'est retire : un clic sur le pli les montre, Ctrl+chiffre suit la meme
// numerotation, et le pli s'ouvre de lui-meme quand la section montree ou un champ en rouge y est. Sans cette liste, rien ne change.

import { useContext, useEffect, useLayoutEffect, useMemo, useRef, useState, type ReactNode } from 'react'
import { ListeModerne } from '../../composants/ListeModerne'
import { EcranVisible } from '../../plan/visibilite'
import type { MarcheEcranVue } from '../../plan/types'
import { Sections, champLu, requisDeSection, type ErreursMontrees, type FicheVue, type Saisies } from './commun'
import { Intitule, Vignette } from '../../composants/Vignette'

/** Les sous-listes (Tableau) de la section lues avec la fiche. */
const listesLues = (s: MarcheEcranVue, fiche: FicheVue | null) =>
  s.champs.filter((c) => c.type === 'Tableau').map((c) => champLu(fiche, s.titre, c.libelle)).filter((l) => l !== undefined)

const pluriel = (n: number, mot: string) => `${n} ${mot}${n > 1 ? 's' : ''}`

/** L'objet ouvert, en tete du passeport : la procedure, le nom et les precisions de la ligne, le retour aux resultats ; a son pied, son
 *  etat et la source de la fiche. */
export interface Passeport {
  procedure: string
  nom: string
  precisions?: ReactNode
  retour: () => void
  etat: ReactNode
  source?: string | null | undefined
}

// DEUX PANNEAUX, COMME COMMANDES WEB (demande du 21/12/2026, conv-3024, sur « Correction d'instance ») : le passeport et la section ne
// partagent plus une seule carte. Rendus en fragment, ils tombent DIRECTEMENT sous la racine de la forme (.rig-eg) : le passeport en
// aside.rig-panneau, la section dans la liste moderne, que HabitDesListes habille en panneau ; ce qui va au-dessus de la section (notes,
// gestes) vient par entete, ce qui va dessous (annonce, pied Enregistrer / Vérifier) par children.
export function FicheSommaire({ sections, saisies, changer, lecture, fiche, erreurs, tourRouges = 0, sectionGardee, surSection, passeport, etiquette, entete, children }: {
  sections: MarcheEcranVue[]; saisies: Saisies; changer: (cle: string, valeur: string) => void; lecture: boolean
  fiche: FicheVue | null; erreurs: ErreursMontrees
  /** Le compte des poses de rouges (useErreurs().tour) : un refus ou un controle, jamais un retrait pendant la frappe. */
  tourRouges?: number
  /** La section ou l'agent en etait quand la fiche revient avec sa saisie, et ou noter celle qu'il montre (FormeFiche, useRepere). */
  sectionGardee?: string | undefined
  surSection?: (titre: string) => void
  passeport: Passeport
  /** Le nom du panneau de la section, pour les lecteurs d'ecran. */
  etiquette: string
  entete?: ReactNode
  children?: ReactNode
}) {
  // Les sections utiles du metier d'abord, dans l'ordre du descripteur, puis les autres (repliees) : la numerotation, Ctrl+chiffre et le
  // rang de la section montree suivent cet ordre.
  const utiles = fiche?.sectionsUtiles
  const { ordre, autres } = useMemo(() => {
    const autres = utiles ? sections.filter((s) => !utiles.includes(s.titre)) : []
    return { ordre: autres.length > 0 ? [...sections.filter((s) => utiles!.includes(s.titre)), ...autres] : sections, autres }
  }, [sections, utiles])
  const [active, poserActive] = useState<string | undefined>(sections.some((s) => s.titre === sectionGardee) ? sectionGardee : ordre[0]?.titre)
  const noter = useRef(surSection)
  noter.current = surSection
  useEffect(() => { if (active !== undefined) noter.current?.(active) }, [active])
  const enRouge = (titre: string | undefined) => titre !== undefined && Object.keys(erreurs).some((k) => k === titre || k.startsWith(`${titre} › `))
  // Des rouges POSES (un refus, un controle : tourRouges avance) : si la section montree n'en porte aucun, la premiere qui en porte se montre
  // -- AVANT que useErreurs, apres le rendu, donne le focus au premier champ fautif visible. Pose pendant le rendu (l'etat precedent garde a
  // cote, motif de React) : la section est montree dans le meme rendu que les rouges. Un rouge RETIRE (l'agent corrige) ne change rien.
  // fix-ok: relecture du 11/12/2026 (run judge-implemente-3-saisir-lire-toutes-mxj6q9dg, objection majeure) -- la regle suivait chaque
  // changement des rouges, retraits compris : deux sections en rouge, la premiere lettre tapee pour corriger celle montree faisait passer sur
  // l'autre (FicheSommaire.test.tsx, « corriger un champ rouge garde la section montree », rouge sans tourRouges).
  const [tourVu, poserTourVu] = useState(tourRouges)
  if (tourRouges !== tourVu) {
    poserTourVu(tourRouges)
    const premiere = ordre.find((s) => enRouge(s.titre))
    if (premiere && !enRouge(active)) poserActive(premiere.titre)
  }
  // Apres un clic ou Ctrl+chiffre : la section montree vient en vue (tour : un second appel sur la meme).
  const [cible, poserCible] = useState<{ titre: string; tour: number } | null>(null)
  const racine = useRef<HTMLDivElement | null>(null)
  useEffect(() => {
    if (!cible) return
    const section = [...racine.current?.querySelectorAll<HTMLElement>('section.rig-eg-onglet') ?? []].find((e) => e.getAttribute('aria-label') === cible.titre)
    section?.scrollIntoView?.({ block: 'nearest', behavior: 'smooth' })
  }, [cible])
  const aller = (titre: string) => {
    poserActive(titre)
    poserCible((avant) => ({ titre, tour: (avant?.tour ?? 0) + 1 }))
  }
  // Ctrl+1…9 : la section de ce rang -- dans l'ecran MONTRE seulement (EcranVisible : les ecrans des onglets caches restent montes).
  // fix-ok: relecture du 11/12/2026 (run judge-1-corrige-defaut-majeur-fiche-mxj8gqig, meme cause que le repli) -- Ctrl+3 changeait aussi la
  // section des fiches cachees (FicheSommaire.test.tsx, « Ctrl+chiffre change la section de la fiche montree », rouge sans ce filtre).
  const visible = useContext(EcranVisible)
  // useLayoutEffect : la touche suit la numerotation dans le meme rendu qu'elle. Avec useEffect, poste charge, Ctrl+2 ouvrait la section qui portait le 2 AVANT que la fiche lue
  // range les sections utiles en tete (1 essai sur 24 sous charge, « une section utile n'est jamais dans le pli », 25/12/2026, conv-3115).
  useLayoutEffect(() => {
    if (!visible) return
    const touche = (e: KeyboardEvent) => {
      if (!(e.ctrlKey || e.metaKey) || e.altKey || e.shiftKey || !/^[1-9]$/.test(e.key)) return
      const s = ordre[Number(e.key) - 1]
      if (!s) return
      e.preventDefault()
      poserActive(s.titre)
      poserCible((avant) => ({ titre: s.titre, tour: (avant?.tour ?? 0) + 1 }))
    }
    window.addEventListener('keydown', touche)
    return () => window.removeEventListener('keydown', touche)
  }, [ordre, visible])
  const requisDe = (s: MarcheEcranVue) => requisDeSection(s, saisies, fiche, lecture).total
  const requis = sections.reduce((n, s) => n + requisDe(s), 0)
  // Le pli « Autres étapes » : ferme d'abord, ouvert par l'agent, ou de lui-meme quand la section montree ou un rouge y est.
  const [autresOuvertes, poserAutresOuvertes] = useState(false)
  const autresAMontrer = autres.some((s) => s.titre === active || enRouge(s.titre))
  const entreeDe = (s: MarcheEcranVue, i: number) => {
    const r = requisDe(s)
    const lignes = listesLues(s, fiche).reduce((n, l) => n + l.lignes.length, 0)
    const compte = r > 0 ? `${r} requis` : lignes > 0 ? String(lignes) : null
    const estActive = active === s.titre
    return (
      <button key={s.titre} type="button" onClick={() => aller(s.titre)} aria-current={estActive ? 'true' : undefined}
              title={i < 9 ? `Ctrl+${i + 1}` : undefined}
              className={`rig-eg-sommaire__entree${estActive ? ' rig-eg-sommaire__entree--active' : ''}${enRouge(s.titre) ? ' rig-eg-sommaire__entree--erreur' : ''}`}>
        <span className="rig-eg-sommaire__rang">{i + 1}</span>
        <Vignette de={s.titre} />
        <span className="rig-eg-sommaire__titre">{s.titre}</span>
        {compte !== null && (
          <span className="rig-eg-sommaire__compte" title={r > 0 ? pluriel(r, 'champ') + ' à remplir' : pluriel(lignes, 'ligne') + ' lue' + (lignes > 1 ? 's' : '')}>
            {compte}
          </span>
        )}
      </button>
    )
  }
  const nbUtiles = ordre.length - autres.length

  return (
    <>
      <aside className="rig-eg-passeport rig-panneau" aria-label="Passeport de la fiche">
        <button type="button" className="rig-eg-passeport__retour" onClick={passeport.retour}>← Résultats</button>
        <div className="rig-eg-passeport__identite">
          <Intitule balise="span" className="rig-eg-passeport__procedure">{passeport.procedure}</Intitule>
          <span className="rig-eg-passeport__nom">{passeport.nom}</span>
          {passeport.precisions && <span className="rig-eg-passeport__precisions">{passeport.precisions}</span>}
        </div>
        <nav className="rig-eg-sommaire" aria-label="Sections de la fiche">
          {ordre.slice(0, nbUtiles).map(entreeDe)}
          {autres.length > 0 && (
            <details className="rig-eg-sommaire__autres" open={autresOuvertes || autresAMontrer}
                     onToggle={(e) => poserAutresOuvertes(e.currentTarget.open)}>
              <summary className="rig-eg-sommaire__pli" title={`${pluriel(autres.length, 'section')} dont ce métier se sert peu`}>
                <span className="rig-eg-sommaire__titre">Autres étapes</span>
                <span className="rig-eg-sommaire__compte">{autres.length}</span>
              </summary>
              {autres.map((s, k) => entreeDe(s, nbUtiles + k))}
            </details>
          )}
        </nav>
        <div className="rig-eg-passeport__pied">
          {passeport.etat}
          {passeport.source && <span>{passeport.source}</span>}
          <span className="rig-eg-sommaire__bilan">
            {pluriel(sections.length, 'section')}{requis > 0 ? ` · ${pluriel(requis, 'champ')} requis` : ''}
          </span>
        </div>
      </aside>
      <ListeModerne etiquette={etiquette}>
        {entete}
        <div className="rig-eg-fiche" ref={racine}>
          <Sections sections={ordre} saisies={saisies} lecture={lecture} fiche={fiche} erreurs={erreurs} changer={changer}
                    onglets={{ montree: active }} />
        </div>
        {children}
      </ListeModerne>
    </>
  )
}
