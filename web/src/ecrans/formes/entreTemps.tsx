// CHANGE ENTRE-TEMPS (plan-faba250a, lot 11, 22/12/2026) : une saisie gardee se repose sur une fiche RELUE. Si un collegue a corrige LE MEME
// champ, la valeur de l'agent l'ecraserait sans le dire. Un seul mecanisme pour toutes les formes et tous les ecrans : avec chaque champ change
// se garde la valeur que l'agent avait sous les yeux quand il y a touche (« vu », la seule donnee lue qui se garde). Relue, la base dit autre
// chose que cette valeur ET autre chose que celle de l'agent : le champ est croise. L'agent choisit, champ par champ ; d'ici la, rien ne part.
//   - un ecran fait main : useFicheModifiee (../ficheModifiee.ts), qui tient tout, et ChampTenu pour ses champs ;
//   - une forme generee : useVus, et le choix passe avec les champs en rouge (Sections, ChampSaisie : prop erreur).
// Une saisie gardee sans son « vu » (d'avant ce lot) revient sans signalement : rien ne dit ce que l'agent avait lu.

import { useCallback, useId, type MouseEvent, type ReactNode } from 'react'
import { useRepere } from '../../brouillons'
import { AvisDeChangement } from '../guichet/saisie'

/** Par champ change, la valeur de la base que l'agent avait sous les yeux. */
export type Vus = Readonly<Record<string, unknown>>

export const memes = (a: unknown, b: unknown) => a === b || JSON.stringify(a) === JSON.stringify(b)

/** Les « vus » apres une frappe : un champ deja change garde le sien, un champ qui vient de l'etre prend ce que la base dit. `lue` rend undefined
 *  quand elle ne dit rien encore (la fiche se lit) : rien ne se note. */
export function noterVus(vus: Vus, avant: object, apres: object, lue: (champ: string) => unknown): Vus {
  const suite = Object.fromEntries(Object.keys(apres).map((c) => [c, c in avant && c in vus ? vus[c] : lue(c)]).filter(([, v]) => v !== undefined))
  return memes(suite, vus) ? vus : suite
}

/** Le champ est-il change des deux cotes ? */
export const estCroise = (valeur: unknown, vu: unknown, lue: unknown, egales: (a: never, b: never) => boolean = memes) =>
  vu !== undefined && lue !== undefined && !egales(lue as never, vu as never) && !egales(lue as never, valeur as never)

/** Les « vus » d'une saisie rangee sous `cle` : `poser` change la saisie et les note, `revoir` donne raison a l'agent (« Garder la mienne »). */
export function useVus<T extends object>(cle: string, poserSaisie: (maj: (avant: T) => T) => void, lue: (champ: string) => unknown) {
  const [vus, poserVus] = useRepere<Vus>(`${cle} : vu`, {})
  const poser = (maj: (avant: T) => T) => {
    let avant: object = {}
    let apres: object = {}
    poserSaisie((a) => { avant = a; const b = maj(a); apres = b; return b })
    poserVus((v) => noterVus(v, avant, apres, lue))
  }
  const revoir = useCallback((champ: string, valeur: unknown) => poserVus((v) => ({ ...v, [champ]: valeur })), [poserVus])
  return { vus, poser, revoir }
}

/** Un champ croise, tel que l'agent le lit. */
export interface ChoixCroise {
  libelle: string
  /** Ce que la base dit, en clair ; '' : elle ne dit rien. */
  base: string
  garder: () => void
  prendre: () => void
  /** Le champ n'est pas montre a cet instant : le choix se fait en tete. */
  cache?: boolean
}
export type ChoixCroises = Readonly<Record<string, ChoixCroise>>

const LONGUEUR_LUE = 240

/** Sous le champ, a la place d'un message d'erreur : ce que la base dit maintenant, et les deux choix. */
export function ChangeEntreTemps({ choix: { libelle, base, garder, prendre } }: { choix: ChoixCroise }) {
  const id = useId()
  const dit = base === '' ? '(vide)' : base
  // Le bouton disparait avec le choix : le curseur revient au champ que ce message decrit, pas en haut de la page.
  const choisir = (geste: () => void) => (e: MouseEvent) => {
    const message = e.currentTarget.closest('[data-a-choisir]')?.parentElement?.id
    if (message) document.querySelector<HTMLElement>(`[aria-describedby="${message}"]`)?.focus()
    geste()
  }
  return (
    <span data-a-choisir="">
      <span id={id} title={dit.length > LONGUEUR_LUE ? dit : undefined} style={{ display: 'block', marginBottom: 'var(--rig-esp-1)' }}>
        {/* Espaces insecables : un guillemet ne se separe pas de sa valeur. */}
        {`Changé entre-temps : la base dit «\u00a0${dit.length > LONGUEUR_LUE ? `${dit.slice(0, LONGUEUR_LUE).trimEnd()}…` : dit}\u00a0».`}
      </span>
      <button type="button" className="rig-lm-outil" aria-label={`Garder la mienne : ${libelle}`} aria-describedby={id} onClick={choisir(garder)}>Garder la mienne</button>{' '}
      <button type="button" className="rig-lm-outil" aria-label={`Prendre celle de la base : ${libelle}`} aria-describedby={id} onClick={choisir(prendre)}>Prendre celle de la base</button>
    </span>
  )
}

/** Les choix a la place des messages d'erreur, par champ : ils passent par la meme prop que les champs en rouge. */
export const enErreurs = (choix: ChoixCroises): Readonly<Record<string, ReactNode>> =>
  Object.fromEntries(Object.entries(choix).map(([c, x]) => [c, <ChangeEntreTemps choix={x} />]))

/** Pourquoi Enregistrer n'envoie rien. */
export const aChoisir = (n: number) => `${n} ${n > 1 ? 'champs ont changé' : 'champ a changé'} entre-temps : choisissez d’abord la valeur à garder, rien n’est envoyé.`

/** En tete : combien de champs sont croises, et le choix de ceux que l'ecran ne montre pas a cet instant. */
export function AvisCroises({ choix }: { choix: ChoixCroises }) {
  const n = Object.keys(choix).length
  if (n === 0) return null
  return (
    <>
      <AvisDeChangement texte={n > 1 ? `${n} champs ont changé dans la base depuis votre saisie. Pour chacun, choisissez la valeur à garder.`
        : '1 champ a changé dans la base depuis votre saisie. Choisissez la valeur à garder.'} />
      {Object.entries(choix).filter(([, x]) => x.cache).map(([c, x]) => (
        <div key={c} className="rig-eg-annonce" role="group" aria-label={x.libelle}><b>{x.libelle}</b>{' — '}<ChangeEntreTemps choix={x} /></div>
      ))}
    </>
  )
}

/** Ce qu'un ChampTenu pose sur son controle. */
export interface ProprietesControle { className: string; 'aria-label'?: string; 'aria-invalid'?: true; 'aria-describedby'?: string }

/** Un champ d'un ecran fait main : son libelle, son controle, et dessous ce que l'agent doit y regler, en rouge. */
export function ChampTenu({ libelle, erreur, pleine = false, requis = false, children }: {
  libelle: string; erreur?: ReactNode; pleine?: boolean; requis?: boolean; children: (controle: ProprietesControle) => ReactNode
}) {
  const id = useId()
  return (
    <label className={`rig-saisie-champ${pleine ? ' rig-saisie-champ--pleine' : ''}${erreur ? ' rig-saisie-champ--erreur' : ''}`}>
      <span className="rig-saisie-champ__libelle">{libelle}{requis && <span className="rig-saisie-champ__requis">requis</span>}</span>
      {/* En rouge, le nom du champ reste son libelle seul : le message se lit apres lui. */}
      {children({ className: 'rig-saisie-champ__saisie', ...(erreur ? { 'aria-label': libelle, 'aria-invalid': true, 'aria-describedby': id } : {}) })}
      {erreur && <span className="rig-saisie-champ__erreur" id={id}>{erreur}</span>}
    </label>
  )
}
