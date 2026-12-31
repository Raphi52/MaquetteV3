// LA FICHE EN MOSAÏQUE (« La coulée nette », plan-3f307c79 lot 2, 30/12/2026) : toutes les sections de l'objet ouvert se voient, en blocs
// teintes par famille (composants/Mosaique.tsx, blocs.ts), deux petits par ligne. Elle remplace la section montree seule (/draft du
// 11/12/2026, conv-2477) ; chaque section garde son partage « À saisir » et « À lire » (commun.tsx).
// A gauche, le PASSEPORT : le retour aux resultats, l'objet ouvert (la procedure, son nom, ses precisions), puis ses sections numerotees --
// chacune dit ses champs requis, ou le nombre de lignes lues de ses sous-listes --, et a son pied l'etat de l'objet, la source de la fiche
// et le bilan. Un clic dans la liste, ou Ctrl+1…9, amene au bloc et le surligne ; le surlignage suit aussi le curseur et la molette
// (composants/useMosaique.ts). Un refus ou un controle qui pose des rouges (tourRouges) mene a la premiere section qui en porte, et
// useErreurs met le curseur dans le champ. Corriger un champ ne change jamais de section.
// LES SECTIONS UTILES D'ABORD (plan-2e5c5f29, lot 2, 21/12/2026) : quand la fiche lue dit les sections dont le metier de l'objet se sert
// (FicheVue.sectionsUtiles ; « Modifier une instance » : LecteurInstanceJudiciaire.SectionsUtilesDe, mesure sur RIG_DEV), le passeport les
// numerote d'abord et replie les autres sous « Autres étapes » : leurs blocs restent caches a droite tant que le pli est ferme. Rien n'est
// retire : un clic sur le pli les montre, Ctrl+chiffre suit la meme numerotation, et le pli s'ouvre de lui-meme quand la section choisie ou
// un champ en rouge y est. Sans cette liste, rien ne change.
// UNE FICHE A BEAUCOUP DE SECTIONS NE FIGE PAS : une frappe ne redessine que le bloc touche (CorpsDeSection). Preuve : FicheSommaire.test.tsx.

import { memo, useCallback, useContext, useEffect, useLayoutEffect, useMemo, useRef, useState, type ReactNode } from 'react'
import { flushSync } from 'react-dom'
import { EcranVisible } from '../../plan/visibilite'
import { ListeModerne } from '../../composants/ListeModerne'
import { blocsLarges, famillesDe, tailleDeSection } from '../../composants/blocs'
import { Bloc, CadreDefilant, Mosaique, SectionsAGauche } from '../../composants/Mosaique'
import { useMosaique } from '../../composants/useMosaique'
import type { MarcheEcranVue } from '../../plan/types'
import { Sections, champLu, requisDeSection, type ErreursMontrees, type FicheVue, type Saisies } from './commun'
import { Intitule } from '../../composants/Vignette'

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

/** Une cle d'une section : son titre, ou « Titre › Champ ». */
const estDe = (titre: string, cle: string) => cle === titre || cle.startsWith(`${titre} › `)

type Valeurs = Readonly<Record<string, unknown>>
/** Les memes valeurs pour cette section ? Le reste de la fiche ne compte pas. */
const memesPour = (titre: string, a: Valeurs, b: Valeurs) => a === b
  || ([a, b] as const).every((x) => Object.keys(x).every((cle) => !estDe(titre, cle) || a[cle] === b[cle]))

/** Le contenu d'un bloc. Il ne se redessine que si SA section change : une instance porte treize sections et des centaines de lignes. */
const CorpsDeSection = memo(function CorpsDeSection({ s, ...reste }: {
  s: MarcheEcranVue; saisies: Saisies; erreurs: ErreursMontrees; fiche: FicheVue | null; lecture: boolean; changer: (cle: string, valeur: string) => void
}) {
  return <Sections sections={[s]} sansCadre {...reste} />
}, (a, b) => a.s === b.s && a.fiche === b.fiche && a.lecture === b.lecture && a.changer === b.changer
  && memesPour(a.s.titre, a.saisies, b.saisies) && memesPour(a.s.titre, a.erreurs, b.erreurs))

// DEUX PANNEAUX, COMME COMMANDES WEB (demande du 21/12/2026, conv-3024, sur « Correction d'instance ») : le passeport et les sections ne
// partagent pas une seule carte. Rendus en fragment, ils tombent DIRECTEMENT sous la racine de la forme (.rig-eg) : le passeport en
// aside.rig-panneau, les sections dans la liste moderne, que HabitDesListes habille en panneau ; ce qui va au-dessus d'elles (notes,
// gestes) vient par entete, ce qui va dessous (annonce, pied Enregistrer / Vérifier) par children : les blocs defilent entre les deux.
export function FicheSommaire({ sections, saisies, changer, lecture, fiche, erreurs, tourRouges = 0, sectionGardee, surSection, passeport, etiquette, entete, children }: {
  sections: MarcheEcranVue[]; saisies: Saisies; changer: (cle: string, valeur: string) => void; lecture: boolean
  fiche: FicheVue | null; erreurs: ErreursMontrees
  /** Le compte des poses de rouges (useErreurs().tour) : un refus ou un controle, jamais un retrait pendant la frappe. */
  tourRouges?: number
  /** La section ou l'agent en etait quand la fiche revient avec sa saisie, et ou noter celle ou il va (FormeFiche, useRepere). */
  sectionGardee?: string | undefined
  surSection?: (titre: string) => void
  passeport: Passeport
  /** Le nom du panneau des sections, pour les lecteurs d'ecran. */
  etiquette: string
  entete?: ReactNode
  children?: ReactNode
}) {
  // Les sections utiles du metier d'abord, dans l'ordre du descripteur, puis les autres (repliees) : la numerotation, Ctrl+chiffre et les
  // blocs suivent cet ordre.
  const utiles = fiche?.sectionsUtiles
  const { ordre, nbUtiles, familles, larges } = useMemo(() => {
    const autres = utiles ? sections.filter((s) => !utiles.includes(s.titre)) : []
    const ordre = [...sections.filter((s) => !autres.includes(s)), ...autres]
    const nbUtiles = ordre.length - autres.length
    return {
      ordre, nbUtiles, familles: famillesDe(ordre.map((s) => s.titre)),
      // Chaque groupe a sa mosaïque : le dernier bloc utile ne compte pas sur un voisin replie.
      larges: [ordre.slice(0, nbUtiles), autres].flatMap((g) => blocsLarges(g.map(tailleDeSection))),
    }
  }, [sections, utiles])

  // Tant que l'agent n'a choisi aucune section, la premiere de la fiche -- celle du metier une fois la fiche lue.
  const [choisie, poserChoisie] = useState(sections.some((s) => s.titre === sectionGardee) ? sectionGardee : undefined)
  const courante = Math.max(0, ordre.findIndex((s) => s.titre === choisie))
  const noter = useRef(surSection)
  noter.current = surSection
  useEffect(() => { if (choisie !== undefined) noter.current?.(choisie) }, [choisie])
  const choisir = (rang: number) => { if (ordre[rang]) poserChoisie(ordre[rang].titre) }
  const enRouge = (s: MarcheEcranVue) => Object.keys(erreurs).some((cle) => estDe(s.titre, cle))

  // Le pli « Autres étapes » : ferme d'abord, ouvert par l'agent, ou de lui-meme quand la section choisie ou un rouge y ARRIVE -- l'agent
  // peut le refermer ensuite. Pose pendant le rendu (l'etat precedent garde a cote, motif de React) : les blocs se montrent dans le meme
  // rendu que les rouges, donc AVANT que useErreurs donne le focus au premier champ fautif visible.
  const [ouvert, poserOuvert] = useState(false)
  const aMontrer = courante >= nbUtiles || ordre.slice(nbUtiles).some(enRouge)
  const [montraitAvant, poserMontraitAvant] = useState(false)
  if (aMontrer !== montraitAvant) {
    poserMontraitAvant(aMontrer)
    if (aMontrer) poserOuvert(true)
  }
  const basculer = () => {
    if (ouvert && courante >= nbUtiles) choisir(0)
    poserOuvert(!ouvert)
  }

  const mosaique = useMosaique({ nombre: ouvert ? ordre.length : nbUtiles, courante, choisir })
  const aller = (rang: number) => {
    // Un bloc replie n'a pas de place : le pli s'ouvre avant d'y mener.
    if (rang >= nbUtiles && !ouvert) flushSync(() => poserOuvert(true))
    mosaique.mener(rang)
  }

  // Des rouges POSES (un refus, un controle : tourRouges avance) menent a la premiere section qui en porte. Un rouge RETIRE (l'agent
  // corrige) ne change rien. fix-ok: relecture du 11/12/2026 (run judge-implemente-3-saisir-lire-toutes-mxj6q9dg, objection majeure) -- la
  // regle suivait chaque changement des rouges, retraits compris : la premiere lettre tapee pour corriger une section faisait passer sur
  // l'autre (FicheSommaire.test.tsx, « corriger un champ rouge garde la section choisie », rouge sans tourRouges).
  const [tourVu, poserTourVu] = useState(tourRouges)
  const premiereEnRouge = ordre.findIndex(enRouge)
  if (tourRouges !== tourVu) {
    poserTourVu(tourRouges)
    if (premiereEnRouge >= 0) choisir(premiereEnRouge)
    if (ordre.slice(nbUtiles).some(enRouge)) poserOuvert(true)
  }
  useEffect(() => {
    if (tourRouges === 0 || premiereEnRouge < 0) return
    // useErreurs a mis le curseur dans le champ fautif, et le navigateur l'a montre ; une section en rouge sans champ a remplir n'en a pas.
    if (mosaique.blocDe(premiereEnRouge)?.contains(document.activeElement)) mosaique.recadrer()
    else mosaique.mener(premiereEnRouge)
  }, [tourRouges])

  // La fiche arrive de la base apres l'ecran : ses listes poussent les blocs, la section retrouvee se remet en place.
  const arrivee = fiche !== null
  useEffect(() => {
    const bloc = arrivee && courante > 0 ? mosaique.blocDe(courante) : null
    if (!bloc) return
    mosaique.entrer(courante)
    mosaique.amener(bloc, false, 'auto')
  }, [arrivee])

  // Ctrl+1…9 : la section de ce rang -- dans l'ecran MONTRE seulement (EcranVisible : les ecrans des onglets caches restent montes).
  // fix-ok: relecture du 11/12/2026 (run judge-1-corrige-defaut-majeur-fiche-mxj8gqig, meme cause que le repli) -- Ctrl+3 changeait aussi la
  // section des fiches cachees (FicheSommaire.test.tsx, « Ctrl+chiffre change la section de la fiche montree », rouge sans ce filtre).
  const visible = useContext(EcranVisible)
  const allerRef = useRef(aller)
  // useLayoutEffect : la touche suit la numerotation dans le meme rendu qu'elle. Avec useEffect, poste charge, Ctrl+2 ouvrait la section qui portait le 2 AVANT que la fiche lue
  // range les sections utiles en tete (1 essai sur 24 sous charge, « une section utile n'est jamais dans le pli », 25/12/2026, conv-3115).
  useLayoutEffect(() => { allerRef.current = aller })
  useLayoutEffect(() => {
    if (!visible) return
    const touche = (e: KeyboardEvent) => {
      if (!(e.ctrlKey || e.metaKey) || e.altKey || e.shiftKey || !/^[1-9]$/.test(e.key) || Number(e.key) > ordre.length) return
      e.preventDefault()
      allerRef.current(Number(e.key) - 1)
    }
    window.addEventListener('keydown', touche)
    return () => window.removeEventListener('keydown', touche)
  }, [ordre, visible])

  // Une seule fonction pour toute la vie de la fiche : une neuve a chaque frappe redessinerait tous les blocs (CorpsDeSection).
  const changerRef = useRef(changer)
  useLayoutEffect(() => { changerRef.current = changer })
  const changerStable = useCallback((cle: string, valeur: string) => changerRef.current(cle, valeur), [])

  const requis = ordre.map((s) => requisDeSection(s, saisies, fiche, lecture).total)
  const totalRequis = requis.reduce((n, r) => n + r, 0)
  const lignes = useMemo(() => ordre.map((s) => {
    const listes = listesLues(s, fiche)
    return listes.length === 0 ? null : listes.reduce((n, l) => n + l.lignes.length, 0)
  }), [ordre, fiche])
  const bloc = (s: MarcheEcranVue, i: number) => (
    <Bloc key={s.titre} titre={s.titre} teinte={familles[i]!.teinte} rang={i} large={larges[i]} actif={i === courante} enErreur={enRouge(s)} entrer={mosaique.entrer}
          compte={lignes[i] === null ? undefined : pluriel(lignes[i]!, 'ligne')}>
      <CorpsDeSection s={s} saisies={saisies} erreurs={erreurs} fiche={fiche} lecture={lecture} changer={changerStable} />
    </Bloc>
  )

  return (
    <>
      <aside className="rig-eg-passeport rig-panneau" aria-label="Passeport de la fiche">
        <button type="button" className="rig-eg-passeport__retour" onClick={passeport.retour}>← Résultats</button>
        <div className="rig-eg-passeport__identite">
          <Intitule balise="span" className="rig-eg-passeport__procedure">{passeport.procedure}</Intitule>
          <span className="rig-eg-passeport__nom">{passeport.nom}</span>
          {passeport.precisions && <span className="rig-eg-passeport__precisions">{passeport.precisions}</span>}
        </div>
        <SectionsAGauche etiquette="Sections de la fiche" courante={courante} mener={aller}
                         sections={ordre.map((s, i) => {
                           const [r, l] = [requis[i]!, lignes[i] ?? 0]
                           return {
                             titre: s.titre, famille: familles[i]!, enErreur: enRouge(s), bulle: i < 9 ? `Ctrl+${i + 1}` : undefined,
                             dit: r > 0 ? `${r} requis` : l > 0 ? String(l) : undefined,
                             ditEnClair: r > 0 ? `${pluriel(r, 'champ')} à remplir` : l > 0 ? `${pluriel(l, 'ligne')} lue${l > 1 ? 's' : ''}` : undefined,
                           }
                         })}
                         pli={nbUtiles === ordre.length ? undefined : {
                           titre: 'Autres étapes', bulle: `${pluriel(ordre.length - nbUtiles, 'section')} dont ce métier se sert peu`, depuis: nbUtiles, ouvert, basculer,
                         }} />
        <div className="rig-eg-passeport__pied">
          {passeport.etat}
          {passeport.source && <span>{passeport.source}</span>}
          <span className="rig-eg-passeport__bilan">
            {pluriel(sections.length, 'section')}{totalRequis > 0 ? ` · ${pluriel(totalRequis, 'champ')} requis` : ''}
          </span>
        </div>
      </aside>
      <ListeModerne etiquette={etiquette}>
        {entete}
        <CadreDefilant mosaique={mosaique}>
          <Mosaique>{ordre.slice(0, nbUtiles).map(bloc)}</Mosaique>
          {/* Repliees, elles restent dans la page : une saisie, un rouge ou une proposition de l'ecrivain y tient. */}
          {nbUtiles < ordre.length && <div hidden={!ouvert}><Mosaique>{ordre.slice(nbUtiles).map((s, k) => bloc(s, nbUtiles + k))}</Mosaique></div>}
        </CadreDefilant>
        {children && <div className="rig-gestes-hauts">{children}</div>}
      </ListeModerne>
    </>
  )
}
