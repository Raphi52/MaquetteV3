// TRA-008 — CHERCHER UN DOSSIER, UNE AFFAIRE OU UNE INSTANCE DEPUIS N'IMPORTE QUEL ECRAN (plan « Reconstruction de RIG — phase 3 », lot 7).
//
// La palette Ctrl K (composants/Palette.tsx) s'ouvre sur tout ecran ; ce qu'on y tape part aussi vers la base du greffe, qui dit ce que
// le texte porte (Pont/EcranRechAffairesBase.cs, EcranRechAffaires.TrouverDossiers -> Serveur/Socle/Affaires/LectureAffaires.cs,
// TrouverAsync) : la procedure collective de ce numero, l'instance de ce numero de role ou de repertoire general, l'affaire de ce numero,
// et, a partir de trois caracteres, les procedures et instances dont le nom le contient. Le dossier RCS (numero de gestion, SIREN) reste
// trouve par la palette elle-meme (Pont/PlanTravailPalette.cs). Sans serveur, en panne : rien -- jamais un exemple a la place de la base.

import { useEffect, useState } from 'react'
import { appeler } from '../../pont'
import { DelaiRecherche } from '../annoncesBodacc'

export type NatureTrouvee = 'procedure-collective' | 'instance' | 'affaire'

/** Ce que rend le pont (Contrats/Socle/Affaires.cs, DossierTrouve). */
export interface DossierTrouve {
  nature: NatureTrouvee
  numero: string
  nom: string
  detail: string
  /** Le numero qui ouvre sa page ; null : rien a ouvrir. */
  aOuvrir: string | null
}

export interface DossiersTrouves { elements: DossierTrouve[] }

export const LibelleNature: Record<NatureTrouvee, string> = {
  'procedure-collective': 'Procédure collective', instance: 'Instance', affaire: 'Affaire',
}

/** Ce que porte <paramref name="texte"/> dans la base du greffe : demande au pont apres une courte pause de frappe ; seule la reponse du
 *  DERNIER texte compte (une frappe rapide en lance plusieurs). */
export function useDossiersTrouves(texte: string): DossierTrouve[] {
  const t = texte.trim()
  const [trouves, poser] = useState<{ texte: string; elements: DossierTrouve[] }>({ texte: '', elements: [] })
  useEffect(() => {
    if (t === '') return
    let perime = false
    const minuteur = window.setTimeout(() => {
      appeler<DossiersTrouves>('EcranRechAffaires.TrouverDossiers', t).then(
        (r) => { if (!perime) poser({ texte: t, elements: r?.elements ?? [] }) },
        // Pont absent ou en panne : rien de la base, la palette garde ce qu'elle trouve ailleurs.
        () => { if (!perime) poser({ texte: t, elements: [] }) },
      )
    }, DelaiRecherche)
    return () => { perime = true; window.clearTimeout(minuteur) }
  }, [t])
  return t !== '' && trouves.texte === t ? trouves.elements : []
}
