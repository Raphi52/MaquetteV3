import { PdfDuGreffe } from './PdfDuGreffe'

export const titresLrar = { PreuveDepot: 'Preuve de dépôt', AvisReception: 'Avis de réception' }
export interface PieceLrar { id: string; nature: keyof typeof titresLrar }

export function PreuveLrar({ piece, retour }: { piece: PieceLrar; retour: () => void }) {
  return <PdfDuGreffe titre={titresLrar[piece.nature] + ' · ' + piece.id.split(':')[0]} methode="EcranGenere.PieceLrar" arguments={[piece.id, piece.nature]} retour={retour}
                      libelleRetour="Retour aux plis" indisponible="Le PDF du pli est indisponible." coupe="Impossible de lire la pièce du pli. Vérifiez la connexion au greffe." />
}
