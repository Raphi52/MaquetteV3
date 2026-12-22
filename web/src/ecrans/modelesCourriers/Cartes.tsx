// LES PIÈCES DU « DOCK » (conv-3082, 22/12/2026) : ce que « Modèles de courriers » reprend de l'accueil autour de la lettre. Une carte porte un
// objet du jeu d'icônes dans son coin, un geste est un objet et son nom, une ligne nomme un modèle. Leurs formes : habit.ts.

import type { ButtonHTMLAttributes, KeyboardEvent, ReactNode } from 'react'
import { Objet } from '../../accueil/nouveau/dessins'
import { genre, type Entite } from './genres'

/** Les objets que l'écran montre en plus de ceux des familles (familles.ts). dessins.test.tsx exige l'image de chacun dans chaque jeu. */
export const OBJETS_COURRIERS = ['fichier', 'versions', 'essai', 'champ', 'reperes', 'finale', 'pdf', 'imprimante', 'enregistrer'] as const
export type ObjetCourrier = (typeof OBJETS_COURRIERS)[number]

/** `entite` : le genre de dossier d'un courrier créé ici (absent : un modèle repris) ; `retire` : les dossiers ne le proposent plus. */
export interface ModeleResume { code: string; libelle: string; editions: number; version: number; modifieLe: string | null; entite?: Entite | null; retire?: boolean }

export const pluriel = (n: number, mot: string) => `${n} ${mot}${n > 1 ? 's' : ''}`

/** Un panneau : son objet, son titre et son nombre, puis ce qu'il montre. */
export function Carte({ objet, titre, nombre, aide, classe, children }: {
  objet: ObjetCourrier, titre: string, nombre?: number | undefined, aide?: ReactNode, classe: string, children: ReactNode
}) {
  return (
    <section className={`rig-mc-carte rig-panneau ${classe}`} aria-label={titre}>
      <header className="rig-mc-carte__tete">
        <Objet nom={objet} classe="rig-mc-objet" />
        <div>
          <h3>{titre}{nombre !== undefined && <> <i>{nombre}</i></>}</h3>
          {aide && <small>{aide}</small>}
        </div>
      </header>
      {children}
    </section>
  )
}

/** Un geste de la lettre : son objet se soulève sous la souris, un geste allumé (`aria-pressed`) est souligné. */
export function Geste({ objet, children, ...reste }: ButtonHTMLAttributes<HTMLButtonElement> & { objet: ObjetCourrier }) {
  return <button type="button" className="rig-mc-geste" {...reste}><Objet nom={objet} classe="rig-mc-objet" /><span>{children}</span></button>
}

/** Un modèle dans une liste. `part` : sa part des envois de la liste, de 0 à 1, en barre. */
export function LigneModele({ modele: m, ouvert, part, choisir }: { modele: ModeleResume, ouvert: boolean, part?: number, choisir: (code: string) => void }) {
  return (
    <button type="button" className="rig-mc-ligne" aria-current={ouvert} onClick={() => choisir(m.code)}>
      <span className="rig-mc-ligne__tete">
        <b>{m.libelle || m.code}</b>
        {m.version > 1 && <span className="rig-etat rig-etat--ok" title="Modifié dans l’application">v{m.version}</span>}
      </span>
      <span className="rig-mc-aide">{genre(m.entite)?.nom ?? m.code}{m.editions > 0 ? ` · ${pluriel(m.editions, 'courrier')}` : ''}{m.retire ? ' · retiré' : ''}</span>
      {part !== undefined && <u aria-hidden="true" style={{ backgroundSize: `${Math.round(100 * Math.sqrt(part))}% 100%` }} />}
    </button>
  )
}

/** Les flèches passent d'une ligne à l'autre dans ce volet ; du champ ou du bouton qui l'ouvre, elles y entrent. */
export function parcourir(e: KeyboardEvent, volet: HTMLElement | null) {
  if (e.key !== 'ArrowUp' && e.key !== 'ArrowDown') return
  const lignes = [...volet?.querySelectorAll<HTMLElement>('.rig-mc-ligne') ?? []], ici = lignes.indexOf(document.activeElement as HTMLElement)
  if (lignes.length === 0) return
  e.preventDefault()
  lignes[ici < 0 ? 0 : (ici + (e.key === 'ArrowDown' ? 1 : lignes.length - 1)) % lignes.length]!.focus()
}

/** Une liste de modèles, la barre de chacun mesurée au plus envoyé d'entre eux. */
export function ListeModeles({ modeles, nom, courant, choisir, barres = false }: {
  modeles: readonly ModeleResume[], nom: string, courant: string | undefined, choisir: (code: string) => void, barres?: boolean
}) {
  const plus = Math.max(1, ...modeles.map((m) => m.editions))
  return (
    <ul className="rig-mc-liste" aria-label={nom}>
      {modeles.map((m) => <li key={m.code}><LigneModele modele={m} ouvert={m.code === courant} choisir={choisir} {...(barres ? { part: m.editions / plus } : {})} /></li>)}
    </ul>
  )
}
