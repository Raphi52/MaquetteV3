// LA LARGEUR DES COLONNES D'UN REFERENTIEL (FormeReferentiel.tsx). La mise en page fixe donnait a toutes la meme : huit « Compte à terme 244… »
// indistincts a cote de colonnes vides (Banques d'expertises, vu dans l'application le 17/12/2026). Ici chacune prend celle de ses valeurs ;
// s'il manque de la place les longues se partagent ce qui reste, s'il y en a trop les titres s'ecrivent en entier.

import { useCallback, useState } from 'react'

/** Le corps 12 px de la grille : un caractere, les marges d'une cellule, et pour la premiere son gras et le trait de couleur. */
const CARACTERE = 7, MARGES = 22, PREMIERE = 18
const COURTE = 13, LONGUE = 40, MENU = 40

const somme = (t: number[]) => t.reduce((a, b) => a + b, 0)

/** Les colonnes en pour-cent du cadre (`cadre` px de large), le menu de la ligne garde les siens. `textes` : les cellules, colonne par colonne. */
export function largeurs(titres: string[], textes: string[][], cadre: number): string[] {
  const place = cadre - MENU
  const longueurs = textes.map((t) => t.reduce((a, v) => Math.max(a, v.length), 2))
  const marges = (k: number) => MARGES + (k === 0 ? PREMIERE : 0)
  const valeurs = longueurs.map((n, k) => Math.min(n, LONGUE) * CARACTERE + marges(k))
  const courte = (k: number) => longueurs[k]! <= COURTE
  const reste = place - somme(valeurs)
  let px: number[]
  if (reste < 0) {
    const courtes = somme(valeurs.filter((_, k) => courte(k)))
    const part = (place - courtes) / (somme(valeurs) - courtes || 1)
    px = valeurs.map((v, k) => (courte(k) ? v : Math.max(COURTE * CARACTERE * .75, v * part)))
  } else {
    const manque = valeurs.map((v, k) => Math.max(0, titres[k]!.length * CARACTERE + marges(k) - v))
    const part = Math.min(1, reste / (somme(manque) || 1))
    px = valeurs.map((v, k) => v + manque[k]! * part)
  }
  return px.map((p) => `${((100 * p * place) / somme(px) / cadre).toFixed(2)}%`)
}

/** La largeur du cadre de la grille, suivie par pas de 20 px ; 1 450, celle de la fenetre a son ouverture, tant qu'il n'est pas mesure. */
export function useCadre(): [(e: HTMLElement | null) => (() => void) | undefined, number] {
  const [cadre, poser] = useState(1450)
  const mesurer = useCallback((e: HTMLElement | null) => {
    if (!e || typeof ResizeObserver === 'undefined') return undefined
    const observateur = new ResizeObserver(() => { if (e.clientWidth > 0) poser(Math.round(e.clientWidth / 20) * 20) })
    observateur.observe(e)
    return () => observateur.disconnect()
  }, [])
  return [mesurer, cadre]
}
