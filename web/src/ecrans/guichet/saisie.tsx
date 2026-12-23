// CE QUE LES ECRANS DU GUICHET ET DE L'ARGENT GARDENT D'UNE SAISIE COMMENCEE (plan « les saisies commencees survivent a la fermeture »,
// lot 4, 22/12/2026 ; web/README.md, « Convertir un ecran fait main »). Un ecran ne garde que les champs CHANGES, poses sur les valeurs de
// depart que le serveur rend : une valeur de depart intacte n'est pas une saisie, et sa reponse n'ecrase jamais ce qui revient.

import { useEffect } from 'react'
import { rouvrirCriteres } from '../../composants/ListeModerne'
import { useRepere } from '../../brouillons'
import { entierLisible } from '../../criteres'
import type { NombreSaisi } from '../../saisie'

/** `saisie` avec ce champ ; revenu a la valeur que l'ecran proposait, il n'est plus une saisie. */
export function avecChamp<T extends object, C extends keyof T>(saisie: T, champ: C, valeur: T[C], depart: T[C]): T {
  const apres = { ...saisie }
  if (valeur === depart) delete apres[champ]
  else apres[champ] = valeur
  return apres
}

/** Une saisie revenue dans le panneau de gauche l'ouvre : replie a chaque demarrage, il la cacherait. */
export function useSaisieDepliee(commencee: boolean): void {
  useEffect(() => { if (commencee) rouvrirCriteres() }, [])   // eslint-disable-line react-hooks/exhaustive-deps
}

/** useNombreSaisi (src/saisie.ts), garde avec la saisie de l'ecran sans la commencer. */
export function useNombreRepere(cle: string, initiale: number): NombreSaisi {
  const [{ texte, valeur }, poser] = useRepere(cle, { texte: String(initiale), valeur: initiale })
  return {
    texte, valeur,
    saisir: (t) => poser((avant) => ({ texte: t, valeur: entierLisible(t) ?? avant.valeur })),
    poser: (v) => poser({ texte: String(v), valeur: v }),
  }
}

/** Treize a dix-neuf chiffres, espaces ou non, dont la cle est juste : un numero de carte. */
const numeroDeCarte = (texte: string): boolean => {
  const somme = [...texte.replace(/\D/g, '')].reverse().reduce((s, c, i) => {
    const n = Number(c) * (i % 2 === 1 ? 2 : 1)
    return s + (n > 9 ? n - 9 : n)
  }, 0)
  return somme % 10 === 0
}

/** Ce que l'ecran en dit a la reprise (useBrouillon, ecarte). */
export const CARTE_A_RETAPER = 'Le numéro de carte n’est jamais gardé : retapez-le.'

/**
 * Un numero de carte n'est JAMAIS garde (useBrouillon, jamaisGarde) : le n de titre d'un paiement par carte, et tout numero de carte tape
 * dans un autre champ. Rend la MEME valeur quand il n'y en a pas.
 */
export function sansNumeroDeCarte<T extends { numTitre?: string }>(saisie: T, parCarte: boolean): T {
  let retire = false
  const apres = Object.fromEntries(Object.entries(saisie).flatMap(([champ, v]: [string, unknown]) => {
    if (champ === 'numTitre' && parCarte) { retire = true; return [] }
    if (typeof v !== 'string') return [[champ, v]]
    return [[champ, v.replace(/\d(?:[ -]?\d){12,18}/g, (n) => { if (!numeroDeCarte(n)) return n; retire = true; return '' })]]
  })) as T
  return retire ? apres : saisie
}

/** La base a change depuis la saisie revenue : l'agent lit quoi, et rien ne se valide avant qu'il l'ait dit verifie. */
export function AvisDeChangement({ texte, verifier, geste = 'J’ai vérifié, garder ma saisie' }: { texte: string; verifier?: (() => void) | undefined; geste?: string }) {
  return (
    <div className="rig-eg-annonce" role="alert" style={{ display: 'flex', flexWrap: 'wrap', alignItems: 'center', gap: 'var(--rig-esp-3)' }}>
      <span>{texte}</span>
      {verifier && <button type="button" className="rig-bouton" onClick={verifier}>{geste}</button>}
    </div>
  )
}
