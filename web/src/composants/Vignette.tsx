// LES ICONES DE TOUTES LES VUES (conv-3290, 29/12/2026 : « des icones comme l'accueil, Commandes web et l'editeur de courrier,
// partout »). Une vue ne choisit pas son image : elle donne son titre, et sujets.ts en
// tire l'objet, dans le jeu d'icones et aux couleurs du theme de l'agent.
//
// Pour un titre, une section ou un intertitre : <Intitule className="rig-kicker">Dates</Intitule>. Pour poser le dessin seul :
// <Vignette de="Dates" />. Les titres des listes (BarreListe), leurs compteurs et leurs vues, les sections des ecrans generes et les
// listes vides le portent deja.

import { Children, isValidElement, type HTMLAttributes, type ReactNode } from 'react'
import { Objet } from '../accueil/nouveau/dessins'
import { objetDe } from './sujets'

/** Le dessin d'un titre, decoratif : le titre est ecrit a cote. Un titre sans sujet connu prend la feuille. */
export function Vignette({ de, classe = '' }: { de: string, classe?: string }) {
  return <Objet nom={objetDe(de) ?? 'feuille'} classe={`rig-vignette ${classe}`.trim()} />
}

/** Le texte ecrit dans un titre, sans ses balises. */
export function texteDe(contenu: ReactNode): string {
  return Children.toArray(contenu).map((c) =>
    isValidElement<{ children?: ReactNode }>(c) ? texteDe(c.props.children) : typeof c === 'string' || typeof c === 'number' ? String(c) : '').join(' ')
}

/** Un titre, une section ou un intertitre precede de son dessin. `sujet` : ce que dit le dessin quand le texte est un nom propre. */
export function Intitule({ balise: Balise = 'div', sujet, children, ...reste }: HTMLAttributes<HTMLElement> & {
  balise?: 'div' | 'span' | 'p' | 'h1' | 'h2' | 'h3' | 'h4' | 'legend' | 'summary', sujet?: string
}) {
  return <Balise {...reste}><Vignette de={sujet ?? texteDe(children)} />{children}</Balise>
}
