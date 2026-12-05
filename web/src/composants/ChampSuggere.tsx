// UN CHAMP A SUGGESTIONS (demande du 04/12/2026, « cet autocomplete est super moche dans les editions, fais un truc
// beau et standard ») : la liste du <datalist> natif s'ouvrait dans WebView2 en bulle noire a fleche, sans survol ni
// valeur courante lisibles. Ici, une liste deroulante classique sous le champ, aux couleurs du theme :
//   - elle s'ouvre pendant la frappe (filtree par ce qu'on tape, la partie trouvee en gras), au clic dans le champ et
//     sur Fleche bas (toutes les valeurs, celle du champ cochee) ;
//   - Fleches haut/bas choisissent, Entree ou un clic prend la valeur, Echap ou Tab referme sans rien changer ;
//   - prendre une valeur la remonte par `changer`, comme une frappe ;
//   - avec `ajouter`, une valeur tapee qui n'est pas proposee a sa derniere ligne, « + Ajouter « valeur » » (demande du
//     05/12/2026 : « faut un bouton pour pouvoir ajouter d'autres trucs qui sont pas proposes ») : un clic ou Entree la
//     garde dans le champ et la remonte par `ajouter`, qui la retient pour les prochaines fois.
// La liste est en position FIXE, calee sur `ancre` (le cadre visible du champ, sinon le champ) : le tableau qui defile
// l'aurait coupee. Sans place dessous (panneau en bas de fenetre), elle s'ouvre au-dessus.
// fix-ok: remplace le <datalist> natif des editions, pas un correctif.

import { useId, useLayoutEffect, useRef, useState } from 'react'
import type { CSSProperties, KeyboardEvent, RefObject } from 'react'
import { Saisie } from '../session'
import type { ProprietesSaisie } from '../session'

const pareil = (a: string, b: string) => a.trim().toLocaleLowerCase('fr') === b.trim().toLocaleLowerCase('fr')

/** Les valeurs qui contiennent `texte` (sans casse), dans l'ordre recu ; toutes quand il est vide. */
export function filtrerSuggestions(valeurs: readonly string[], texte: string): string[] {
  const t = texte.trim().toLocaleLowerCase('fr')
  return t === '' ? [...valeurs] : valeurs.filter((v) => v.toLocaleLowerCase('fr').includes(t))
}

/** La valeur, la partie qui correspond au texte en gras. */
function Libelle({ valeur, texte }: { valeur: string, texte: string }) {
  const t = texte.trim()
  const i = t === '' ? -1 : valeur.toLocaleLowerCase('fr').indexOf(t.toLocaleLowerCase('fr'))
  if (i < 0) return <>{valeur}</>
  return <>{valeur.slice(0, i)}<b>{valeur.slice(i, i + t.length)}</b>{valeur.slice(i + t.length)}</>
}

/** La hauteur maximale de la liste, en pixels. */
const HAUTEUR_MAX = 264

/** Une liste ouverte : ce qui la filtre (vide : tout), et la valeur du champ, cochee dans la liste. */
interface Ouverture { filtre: string, courante: string }

export interface ProprietesChampSuggere extends ProprietesSaisie {
  /** Les valeurs proposees ; vide, le champ n'ouvre rien. */
  suggestions: readonly string[]
  /** Le cadre sur lequel la liste se cale (largeur, bord bas) ; le champ lui-meme sans lui. */
  ancre?: RefObject<HTMLElement | null>
  /** Retient une valeur qui n'etait pas proposee (ligne « Ajouter » de la liste) ; sans lui, pas de ligne « Ajouter ». */
  ajouter?: ((valeur: string) => void) | undefined
}

export function ChampSuggere({ suggestions, ancre, ajouter, changer, onKeyDown, onFocus, onBlur, onClick, ...saisie }: ProprietesChampSuggere) {
  const id = useId()
  // Le champ, pris sur ses evenements : Saisie tient sa propre reference.
  const champ = useRef<HTMLInputElement | null>(null)
  const liste = useRef<HTMLDivElement>(null)
  const [ouverture, poserOuverture] = useState<Ouverture | null>(null)
  const [active, poserActive] = useState(-1)
  const [place, poserPlace] = useState<CSSProperties>({})
  const inerte = saisie.readOnly === true || saisie.disabled === true || (suggestions.length === 0 && ajouter === undefined)
  const proposees = ouverture === null || inerte ? [] : filtrerSuggestions(suggestions, ouverture.filtre)
  // La valeur du champ (tapee, ou deja la au clic) qu'aucune suggestion ne porte : la ligne « Ajouter » la propose.
  const candidat = ouverture === null || inerte || ajouter === undefined ? '' : ouverture.courante.trim()
  const nouveau = candidat !== '' && !suggestions.some((v) => pareil(v, candidat)) ? candidat : null
  // Les lignes de la liste : les suggestions, puis « Ajouter » (a la place `proposees.length`).
  const nombre = proposees.length + (nouveau === null ? 0 : 1)
  const ouverte = nombre > 0
  const idOption = (i: number) => `${id}-${i}`

  // Toutes les valeurs, celle du champ cochee et choisie (clic dans le champ, fleches).
  const ouvrirTout = (el: HTMLInputElement, sinon: number) => {
    const i = suggestions.findIndex((v) => pareil(v, el.value))
    poserOuverture({ filtre: '', courante: el.value })
    poserActive(i >= 0 ? i : sinon)
  }
  const fermer = () => { poserOuverture(null); poserActive(-1) }
  const prendre = (v: string) => {
    const el = champ.current
    if (el) { el.value = v; el.setSelectionRange?.(v.length, v.length) }
    fermer()
    changer(v)
  }
  // La ligne « Ajouter » : la valeur reste dans le champ (sans ses blancs), puis elle est retenue.
  const ajouterNouveau = (v: string) => {
    const el = champ.current
    if (el && el.value !== v) { el.value = v; changer(v) }
    fermer()
    ajouter?.(v)
  }
  const prendreLigne = (i: number) => {
    if (i < proposees.length) prendre(proposees[i]!)
    else if (nouveau !== null) ajouterNouveau(nouveau)
  }

  // La place de la liste, recalculee quand elle s'ouvre, change de taille, ou que la page defile dessous.
  useLayoutEffect(() => {
    if (!ouverte) return
    const caler = () => {
      const cadre = ancre?.current ?? champ.current
      if (!cadre) return
      const r = cadre.getBoundingClientRect()
      const dessous = window.innerHeight - r.bottom - 8
      const dessus = r.top - 8
      const enBas = dessous >= Math.min(HAUTEUR_MAX, nombre * 32 + 10) || dessous >= dessus
      poserPlace({
        left: r.left, minWidth: r.width, maxWidth: Math.max(r.width, window.innerWidth - r.left - 8),
        ...(enBas ? { top: r.bottom + 4, maxHeight: Math.min(HAUTEUR_MAX, dessous) }
                  : { bottom: window.innerHeight - r.top + 4, maxHeight: Math.min(HAUTEUR_MAX, dessus) }),
      })
    }
    caler()
    const surDefile = (e: Event) => { if (!liste.current?.contains(e.target as Node)) caler() }
    window.addEventListener('scroll', surDefile, true)
    window.addEventListener('resize', caler)
    return () => { window.removeEventListener('scroll', surDefile, true); window.removeEventListener('resize', caler) }
  }, [ouverte, nombre, ancre])

  // La valeur choisie au clavier reste visible dans une longue liste.
  useLayoutEffect(() => {
    if (ouverte && active >= 0) document.getElementById(`${id}-${active}`)?.scrollIntoView?.({ block: 'nearest' })
  }, [ouverte, active, id])

  const surTouche = (e: KeyboardEvent<HTMLInputElement>) => {
    onKeyDown?.(e)
    champ.current = e.currentTarget
    if (e.defaultPrevented || inerte) return
    switch (e.key) {
      case 'ArrowDown':
        e.preventDefault()
        if (!ouverte) ouvrirTout(e.currentTarget, 0)
        else poserActive((active + 1) % nombre)
        return
      case 'ArrowUp':
        e.preventDefault()
        if (!ouverte) ouvrirTout(e.currentTarget, suggestions.length - 1)
        else poserActive(active <= 0 ? nombre - 1 : active - 1)
        return
      case 'Enter':
        if (ouverte && active >= 0) { e.preventDefault(); prendreLigne(active) }
        else if (ouverte) fermer()
        return
      case 'Escape':
        // Traitee : Echap ne ferme que la liste, l'affaire reste ouverte (ecouterEchap la laisse passer).
        if (ouverte) { e.preventDefault(); e.stopPropagation(); fermer() }
        return
      case 'Tab':
        fermer()
    }
  }

  return (
    <>
      {/* Sans valeur a proposer ni a ajouter (ou fige), un champ ordinaire : rien n'annonce de liste. */}
      <Saisie {...saisie} autoComplete="off"
              {...(inerte ? {} : {
                role: 'combobox', 'aria-autocomplete': 'list' as const, 'aria-expanded': ouverte,
                'aria-controls': ouverte ? id : undefined,
                'aria-activedescendant': ouverte && active >= 0 ? idOption(active) : undefined,
              })}
              onKeyDown={surTouche}
              onFocus={(e) => { champ.current = e.currentTarget; onFocus?.(e) }}
              onBlur={(e) => { fermer(); onBlur?.(e) }}
              onClick={(e) => {
                onClick?.(e)
                champ.current = e.currentTarget
                if (inerte) return
                if (ouverte) fermer()
                else ouvrirTout(e.currentTarget, -1)
              }}
              changer={(v) => {
                if (!inerte) { poserOuverture({ filtre: v, courante: v }); poserActive(-1) }
                changer(v)
              }} />
      {ouverte && (
        <div ref={liste} id={id} className="rig-suggestions" role="listbox" style={place}
             aria-label={typeof saisie['aria-label'] === 'string' ? `Suggestions : ${saisie['aria-label']}` : 'Suggestions'}
             // Le champ garde le focus : un clic dans la liste ne le fait pas sortir (sa sortie referme la liste).
             onMouseDown={(e) => e.preventDefault()}>
          {proposees.map((v, i) => {
            const courante = pareil(v, ouverture!.courante)
            return (
              <div key={v} id={idOption(i)} role="option" aria-selected={i === active}
                   className={'rig-suggestions__option' + (courante ? ' rig-suggestions__option--courante' : '')}
                   onMouseEnter={() => poserActive(i)} onClick={() => prendre(v)}>
                <span className="rig-suggestions__valeur"><Libelle valeur={v} texte={ouverture!.filtre} /></span>
                {courante && (
                  <svg className="rig-suggestions__coche" viewBox="0 0 16 16" aria-hidden="true"><path d="M3.5 8.5l3 3 6-7"></path></svg>
                )}
              </div>
            )
          })}
          {nouveau !== null && (
            <div id={idOption(proposees.length)} role="option" aria-selected={active === proposees.length}
                 className={'rig-suggestions__option rig-suggestions__ajouter'
                            + (proposees.length > 0 ? ' rig-suggestions__ajouter--apres' : '')}
                 title="Ajouter cette valeur aux suggestions : elle sera proposée dans toutes les éditions"
                 onMouseEnter={() => poserActive(proposees.length)} onClick={() => ajouterNouveau(nouveau)}>
              <svg className="rig-suggestions__plus" viewBox="0 0 16 16" aria-hidden="true"><path d="M8 3.5v9M3.5 8h9"></path></svg>
              <span className="rig-suggestions__valeur">Ajouter « <b>{nouveau}</b> »</span>
            </div>
          )}
        </div>
      )}
    </>
  )
}
