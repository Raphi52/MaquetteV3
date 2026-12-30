// LES MORCEAUX DE L'ALLURE « LA COULÉE NETTE » (plan-3f307c79 ; mode d'emploi : web/README.md, « Les blocs teintés »). Styles :
// wwwroot/rig-blocs.css. La largeur et la famille des blocs : blocs.ts. Le bloc choisi, le defilement : useMosaique.ts.
import { useLayoutEffect, useRef, type FocusEvent, type ReactNode } from 'react'
import type { Famille } from './blocs'
import type { Teinte } from './ListeModerne'
import type { ConduiteMosaique } from './useMosaique'
import { Vignette } from './Vignette'

/** La grille des blocs : deux par ligne quand il y a la place. */
export function Mosaique({ children }: { children: ReactNode }) {
  return <div className="rig-mosaique">{children}</div>
}

export interface ProprietesBloc {
  titre: string
  teinte: Teinte
  children: ReactNode
  /** Ce que dit le dessin quand le titre est un nom propre. */
  sujet?: string | undefined
  /** Au bout du bandeau : un compte, un etat (« 2 / 3 »). */
  compte?: ReactNode
  /** Pleine ligne (blocsLarges). */
  large?: boolean | undefined
  /** Sa place, a partir de 0 : la liste de gauche et le defilement le retrouvent par elle, et sa pastille la montre. */
  rang?: number | undefined
  /** Sa pastille porte une coche. */
  faite?: boolean | undefined
  /** Le bloc choisi : en couleur pleine, son titre colle en haut. */
  actif?: boolean | undefined
  enErreur?: boolean | undefined
  /** L'agent y entre : un clic, ou le curseur dans l'un de ses champs. */
  entrer?: ((rang: number) => void) | undefined
  classe?: string | undefined
}

export function Bloc({ titre, teinte, children, sujet, compte, large, rang, faite, actif, enErreur, entrer, classe }: ProprietesBloc) {
  const prendre = entrer && rang !== undefined ? () => entrer(rang) : undefined
  const etats = `${large ? ' rig-bloc--large' : ''}${actif ? ' rig-bloc--actif' : ''}${enErreur ? ' rig-bloc--erreur' : ''}${classe ? ` ${classe}` : ''}`
  return (
    <section aria-label={titre} data-etape={rang} onFocus={prendre} onClick={prendre} className={`rig-bloc rig-lm-t-${teinte}${etats}`}>
      <header className="rig-bloc__tete">
        {rang !== undefined && <span className="rig-bloc__pastille" aria-hidden="true">{faite ? '✓' : rang + 1}</span>}
        <Vignette de={sujet ?? titre} />
        <span className="rig-bloc__titre">{titre}</span>
        {compte !== undefined && compte !== '' && <span className="rig-bloc__compte">{compte}</span>}
      </header>
      <div className="rig-bloc__corps">{children}</div>
    </section>
  )
}

/** Le cadre d'un parcours : <SectionsAGauche/>, puis ce qui se remplit (un <CadreDefilant/> et le pied). */
export function Parcours({ gauche, children }: { gauche: ReactNode; children: ReactNode }) {
  return <div className="rig-parcours">{gauche}<div className="rig-parcours__droite">{children}</div></div>
}

/** Le cadre qui defile autour de la mosaïque ; il tient les autres blocs pales un instant apres un clic a gauche. */
export function CadreDefilant({ mosaique, auCurseur, children }: {
  mosaique: Pick<ConduiteMosaique, 'vise' | 'zone'>; auCurseur?: (e: FocusEvent) => void; children: ReactNode
}) {
  return <div className={`rig-parcours__defile${mosaique.vise ? ' rig-parcours__defile--vise' : ''}`} {...mosaique.zone} onFocus={auCurseur}>{children}</div>
}

export interface SectionAGauche {
  titre: string
  famille: Famille
  faite?: boolean | undefined
  /** A droite du titre : « 1 requis », « 2 / 3 ». */
  dit?: string | undefined
  /** Ce que `dit` abrege, au survol : « 3 lignes lues ». */
  ditEnClair?: string | undefined
  /** Au survol de l'entree : son raccourci. */
  bulle?: string | undefined
  enErreur?: boolean | undefined
}

/** Les sections a partir du rang `depuis`, repliees sous un titre. L'ecran cache aussi leurs blocs tant que le pli est ferme. */
export interface PliDeSections { titre: string; bulle?: string | undefined; depuis: number; ouvert: boolean; basculer: () => void }

/** La liste de sections a gauche ; un clic mene au bloc. `avancement` : au-dessus, un trait par section, plein quand elle est faite. */
export function SectionsAGauche({ etiquette, sections, courante, mener, avancement = false, pli }: {
  etiquette: string; sections: readonly SectionAGauche[]; courante: number; mener: (rang: number) => void; avancement?: boolean; pli?: PliDeSections | undefined
}) {
  // Une liste plus haute que sa place suit le bloc surligne : la molette passe les blocs, l'entree en couleur resterait hors de vue.
  const liste = useRef<HTMLOListElement | null>(null)
  useLayoutEffect(() => {
    const [l, e] = [liste.current, liste.current?.querySelector('[aria-current]')]
    if (!l || !e) return
    const [cadre, entree] = [l.getBoundingClientRect(), e.getBoundingClientRect()]
    if (entree.top < cadre.top) l.scrollTop -= cadre.top - entree.top + 8
    else if (entree.bottom > cadre.bottom) l.scrollTop += entree.bottom - cadre.bottom + 8
  }, [courante, pli?.ouvert])
  const pas = (s: SectionAGauche, k: number) => (
    <li key={s.titre} className={`rig-frise__pas rig-lm-t-${s.famille.teinte}${s.faite ? ' rig-frise__pas--complet' : ''}${k === courante ? ' rig-frise__pas--courant' : ''}${s.enErreur ? ' rig-frise__pas--erreur' : ''}`}>
      {/* Le nom d'une famille se dit une fois ; plus bas, sa teinte suffit. */}
      {sections.findIndex((x) => x.famille.nom === s.famille.nom) === k && <span className="rig-parcours__famille">{s.famille.nom}</span>}
      <button type="button" className="rig-frise__bouton" title={s.bulle} aria-current={k === courante ? 'step' : undefined} onClick={() => mener(k)}>
        <span className="rig-frise__pastille">{s.faite ? '✓' : k + 1}</span>
        <Vignette de={s.titre} />
        <span className="rig-frise__libelle">{s.titre}</span>
        {s.dit && <span className="rig-parcours__dit" title={s.ditEnClair}>{s.dit}</span>}
      </button>
    </li>
  )
  return (
    <div className="rig-parcours__gauche">
      {/* L'avancement d'un coup d'œil. La liste dessous dit la meme chose en mots. */}
      {avancement && (
        <div className="rig-parcours__avancement" aria-hidden="true">
          {sections.map((s, k) => <i key={s.titre} className={`rig-lm-t-${s.famille.teinte}`} data-fait={s.faite || undefined} data-ici={k === courante || undefined} />)}
        </div>
      )}
      <ol className="rig-frise" aria-label={etiquette} ref={liste}>
        {(pli ? sections.slice(0, pli.depuis) : sections).map(pas)}
        {pli && (
          <li>
            <details className="rig-parcours__pli" open={pli.ouvert}>
              {/* L'ecran tient le pli : ses blocs se cachent avec lui. */}
              <summary title={pli.bulle} onClick={(e) => { e.preventDefault(); pli.basculer() }}>
                <span>{pli.titre}</span><span className="rig-parcours__dit">{sections.length - pli.depuis}</span>
              </summary>
              <ol>{sections.slice(pli.depuis).map((s, i) => pas(s, pli.depuis + i))}</ol>
            </details>
          </li>
        )}
      </ol>
    </div>
  )
}
