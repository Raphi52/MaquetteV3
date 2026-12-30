// LES BLOCS D'UN ECRAN FAIT MAIN DU REGISTRE OU DU GUICHET (allure « La coulée nette », plan-3f307c79, lot 5) : l'ecran dit ses groupes, dans
// l'ordre de ses champs ; leur teinte et leur largeur viennent des regles communes (composants/blocs.ts). Styles : wwwroot/rig-blocs.css.
import type { ReactNode } from 'react'
import { blocsLarges, famillesDe } from '../../composants/blocs'
import type { Teinte } from '../../composants/ListeModerne'
import { Bloc, Mosaique } from '../../composants/Mosaique'

export interface GroupeDeChamps {
  titre: string
  /** Combien de champs ou d'informations il porte : sa largeur en vient. */
  champs: number
  /** Il porte un tableau ou un texte long : toute la largeur. */
  liste?: boolean
  /** Sans elle, la famille lue dans le titre (famillesDe). */
  teinte?: Teinte
  /** Ce que dit le dessin quand le titre est un nom propre. */
  sujet?: string
  compte?: ReactNode
  classe?: string
  contenu: ReactNode
}

export function MosaiqueDe({ groupes }: { groupes: readonly (GroupeDeChamps | false | null | undefined)[] }) {
  const montres = groupes.filter((g): g is GroupeDeChamps => !!g)
  const familles = famillesDe(montres.map((g) => g.titre)), larges = blocsLarges(montres)
  return (
    <Mosaique>
      {montres.map(({ titre, teinte, sujet, compte, classe, contenu }, i) => (
        <Bloc key={titre} titre={titre} teinte={teinte ?? familles[i]!.teinte} large={larges[i]} sujet={sujet} compte={compte} classe={classe}>
          {contenu}
        </Bloc>
      ))}
    </Mosaique>
  )
}
