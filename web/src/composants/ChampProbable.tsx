// LE CHAMP QUI PROPOSE LA VALEUR LA PLUS PROBABLE (demande du 17/12/2026, conv-2688 : « un champ qui ouvre un autocomplete smart input
// qui propose la valeur la plus probable »). Ferme, il montre la valeur ; un clic ouvre la liste, DEJA classee par celui qui la donne,
// du plus au moins vraisemblable, la premiere choisie : Entree la prend. Chaque ligne dit pourquoi (ses indices, colores) et a quel point
// elle ressemble. Taper cherche : `chercher` est appele apres une courte pause (la recherche est ailleurs, sur le serveur), et tant que sa
// reponse n'est pas la, la liste le dit et Entree ne prend rien -- jamais une ligne de la recherche d'avant. Sans `chercher`, la liste se
// filtre sur place.
// Fleches haut/bas choisissent, Entree ou un clic prend, Echap et Tab referment sans rien changer.
// Ce n'est pas ChampSuggere.tsx, dont les valeurs sont de simples textes qu'on peut aussi ecrire librement : ici on prend une ligne, ou
// rien. Les deux partagent la place de leur liste (placeListe.ts) et ses styles (.rig-suggestions, wwwroot/rig-accueil.css).

import { useEffect, useId, useLayoutEffect, useRef, useState } from 'react'
import type { KeyboardEvent } from 'react'
import { contient, Libelle, plat } from './MenuRecherche'
import { usePlaceListe } from './placeListe'

/** Une raison de croire ou non a une ligne ; sa sorte la colore : « pareil », « proche », « different ». */
export interface IndiceOption { texte: string, sorte: string }

export interface OptionProbable {
  cle: string
  titre: string
  detail: string
  indices?: readonly IndiceOption[]
  /** A quel point elle ressemble, de 0 a 100 ; sans lui, pas de jauge. */
  ressemblance?: number
  /** « Le plus probable » ; rien sur les autres. */
  marque?: string | null
  /** Elle se lit mais ne se prend pas. */
  inactive?: boolean
}

export interface ProprietesChampProbable {
  etiquette: string
  /** Ce que le champ montre, ferme. */
  valeur: string
  /** Ce qu'il dit, vide. */
  invite: string
  options: readonly OptionProbable[]
  /** La ligne deja prise : cochee. */
  choisie?: string | undefined
  choisir: (cle: string) => void
  /** Cherche ailleurs ce qu'on tape ; '' : revenir aux propositions de depart. */
  chercher?: (texte: string) => void
  /** Le texte auquel `options` repond (avec `chercher`). */
  texte?: string
  /** Ce que dit une liste vide. */
  vide: string
}

/** La pause apres laquelle une frappe se cherche. */
export const PAUSE_FRAPPE = 220

export function ChampProbable({ etiquette, valeur, invite, options, choisie, choisir, chercher, texte = '', vide }: ProprietesChampProbable) {
  const id = useId()
  const champ = useRef<HTMLInputElement>(null)
  const liste = useRef<HTMLDivElement>(null)
  const [ouvert, poserOuvert] = useState(false)
  const [tape, poserTape] = useState('')
  const [active, poserActive] = useState(0)
  const demande = useRef('')
  const chercherCourant = useRef(chercher)
  chercherCourant.current = chercher

  const voulu = tape.trim()
  const attend = chercher !== undefined && voulu !== texte
  const lignes = chercher || voulu === '' ? options : options.filter((o) => contient(`${o.titre}\n${o.detail}`, plat(voulu)))
  const { place } = usePlaceListe({ ouverte: ouvert, voulue: lignes.length * 62 + 46, cadre: () => champ.current, liste, max: 380, largeurMin: 430 })
  const idLigne = (i: number) => `${id}-${i}`

  const demander = (t: string) => {
    if (demande.current === t) return
    demande.current = t
    chercherCourant.current?.(t)
  }
  useEffect(() => {
    if (!ouvert) return
    const minuterie = setTimeout(() => demander(voulu), PAUSE_FRAPPE)
    return () => clearTimeout(minuterie)
  }, [ouvert, voulu])

  const ouvrir = () => { if (!ouvert) { poserOuvert(true); poserTape(''); poserActive(0) } }
  const fermer = () => { poserOuvert(false); poserTape(''); demander('') }
  const prendre = (o: OptionProbable | undefined) => {
    if (!o || o.inactive || attend) return
    // Prendre une ligne remet la recherche a vide : celui qui la tient revient a ses propositions.
    demande.current = ''
    poserOuvert(false)
    poserTape('')
    choisir(o.cle)
  }

  useLayoutEffect(() => {
    if (ouvert) document.getElementById(idLigne(active))?.scrollIntoView?.({ block: 'nearest' })
  }, [ouvert, active, id])

  const surTouche = (e: KeyboardEvent<HTMLInputElement>) => {
    switch (e.key) {
      case 'ArrowDown':
      case 'ArrowUp':
        e.preventDefault()
        if (!ouvert) ouvrir()
        else if (lignes.length > 0) poserActive((active + (e.key === 'ArrowDown' ? 1 : lignes.length - 1)) % lignes.length)
        return
      case 'Enter':
        e.preventDefault()
        if (ouvert) prendre(lignes[active])
        else ouvrir()
        return
      case 'Escape':
        // Traitee : Echap ne ferme que la liste, la commande reste ouverte.
        if (ouvert) { e.preventDefault(); e.stopPropagation(); fermer() }
    }
  }

  return (
    <span className="rig-probable">
      <input ref={champ} className="rig-probable__champ" type="text" role="combobox" autoComplete="off" spellCheck={false}
             aria-label={etiquette} aria-autocomplete="list" aria-expanded={ouvert} aria-controls={ouvert ? id : undefined}
             aria-activedescendant={ouvert && lignes.length > 0 ? idLigne(active) : undefined}
             placeholder={ouvert && valeur !== '' ? valeur : invite} value={ouvert ? tape : valeur}
             onChange={(e) => { poserOuvert(true); poserTape(e.currentTarget.value); poserActive(0) }}
             onClick={ouvrir} onKeyDown={surTouche} onBlur={() => { if (ouvert) fermer() }} />
      <svg className="rig-probable__fleche" viewBox="0 0 16 16" aria-hidden="true"><path d="M3.5 6l4.5 4.5L12.5 6"></path></svg>
      {ouvert && (
        <div ref={liste} id={id} className="rig-suggestions rig-suggestions--probable" role="listbox" style={place} aria-label={`Propositions : ${etiquette}`}
             aria-busy={attend}
             // Le champ garde le focus : sa sortie referme la liste.
             onMouseDown={(e) => e.preventDefault()}>
          {attend && <div className="rig-suggestions__aucun" role="status">Recherche de « {voulu} »…</div>}
          {!attend && lignes.length === 0 && <div className="rig-suggestions__aucun">{vide}</div>}
          {!attend && lignes.map((o, i) => (
            <div key={o.cle} id={idLigne(i)} role="option" aria-selected={i === active} aria-disabled={o.inactive}
                 className={`rig-suggestions__option rig-suggestions__option--probable ${o.inactive ? 'rig-suggestions__entree--inactive' : ''}`}
                 onMouseEnter={() => poserActive(i)} onClick={() => prendre(o)}>
              <span className="rig-suggestions__textes">
                <span className="rig-suggestions__valeur">
                  <b><Libelle valeur={o.titre} texte={voulu} /></b>
                  {o.marque && <span className="rig-suggestions__marque">{o.marque}</span>}
                </span>
                {o.detail !== '' && <span className="rig-suggestions__detail"><Libelle valeur={o.detail} texte={voulu} /></span>}
                {o.indices && o.indices.length > 0 && (
                  <span className="rig-suggestions__indices">
                    {o.indices.map((x) => <span key={x.texte} className={`rig-suggestions__indice rig-suggestions__indice--${x.sorte}`}>{x.texte}</span>)}
                  </span>
                )}
              </span>
              {o.ressemblance !== undefined && (
                <span className="rig-suggestions__jauge" title={`Ressemblance avec la commande : ${o.ressemblance} %`}>
                  <b>{o.ressemblance} %</b>
                  <meter min={0} max={100} low={60} high={85} optimum={100} value={o.ressemblance} aria-label="Ressemblance avec la commande" />
                </span>
              )}
              {o.cle === choisie && (
                <svg className="rig-suggestions__coche" viewBox="0 0 16 16" aria-label="Pris"><path d="M3.5 8.5l3 3 6-7"></path></svg>
              )}
            </div>
          ))}
        </div>
      )}
    </span>
  )
}
