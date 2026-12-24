// CE QUE FAIT UNE ACTION DU DOSSIER, partage par tout ce qui la propose : le ruban de l'entete (Ruban.tsx), sa lettre (AideClavier.tsx),
// « Toutes les actions » (ToutesActions.tsx) et la palette Ctrl K (composants/Palette.tsx).
//
// Le catalogue et ce qui est disponible sur l'affaire sont decides par le C# (Metier/ActionsDossier.cs, Pont/PlanTravailActions.cs) ; la
// page remonte le code de l'action (geste « actionDossier »), sauf pour une COPIE, qu'elle joue elle-meme : le presse-papiers est le sien.

import { useCallback, useEffect, useRef, useState } from 'react'
import type { ActionDossierVue, GestePlan } from './types'

/** Met le texte dans le presse-papiers ; rend faux si la page n'y a pas acces. */
export async function copierTexte(texte: string): Promise<boolean> {
  try {
    await navigator.clipboard.writeText(texte)
    return true
  } catch {
    return false
  }
}

/** Copie avec un AVIS bref (« SIREN copie ») : l'avis courant, et la fonction qui copie. */
export function useCopie(duree = 1400): [string | null, (texte: string, quoi: string) => void] {
  const [avis, poserAvis] = useState<string | null>(null)
  const minuteur = useRef(0)
  useEffect(() => () => window.clearTimeout(minuteur.current), [])
  const copier = useCallback((texte: string, quoi: string) => {
    void copierTexte(texte).then((ok) => {
      window.clearTimeout(minuteur.current)
      // Un echec se dit : annoncer « copie » sur un presse-papiers vide tromperait.
      poserAvis(ok ? quoi + ' copie' : 'Copie impossible')
      minuteur.current = window.setTimeout(() => poserAvis(null), duree)
    })
  }, [duree])
  return [avis, copier]
}

/** « Copier le SIREN » -> « SIREN » : ce que l'avis annonce comme copie. */
function objetCopie(libelle: string): string {
  return libelle.replace(/^Copier (le |la |l')?/, '')
}

/** Ce que joue une action, d'un clic, de sa lettre ou depuis la palette Ctrl K : une COPIE
 *  dans la page (le presse-papiers est le sien ; `copier` recoit l'objet copie, « SIREN »),
 *  sinon le geste « actionDossier ». */
export function jouerAction(a: { code: string, libelle: string, copie: string | null }, plan: GestePlan,
                            copier: (texte: string, quoi: string) => void): void {
  if (a.copie !== null) copier(a.copie, objetCopie(a.libelle))
  else plan('actionDossier', a.code)
}

/** L'infobulle d'une action : ce qu'elle fait, et la lettre qui la joue s'il y en a une ; une action refusee, le motif du serveur. */
export function infobulle(a: ActionDossierVue): string {
  if (a.refus) return a.refus
  return a.touche === null ? a.detail : `${a.detail} — touche ${a.touche}`
}
