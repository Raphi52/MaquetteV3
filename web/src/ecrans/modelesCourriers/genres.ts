/** Le genre de dossier d'ou part un courrier cree dans l'ecran (Contrats/Socle/Courriers.cs). */
export type Entite = 'INSTANCE' | 'PROC_COLL' | 'DOSSIER_RCS'

export const Genres: readonly { entite: Entite; nom: string; pluriel: string }[] = [
  { entite: 'INSTANCE', nom: 'Affaire', pluriel: 'les affaires' },
  { entite: 'PROC_COLL', nom: 'Procédure collective', pluriel: 'les procédures collectives' },
  { entite: 'DOSSIER_RCS', nom: 'Dossier du registre', pluriel: 'les dossiers du registre (RCS)' },
]
export const genre = (e: Entite | null | undefined) => Genres.find((g) => g.entite === e)
