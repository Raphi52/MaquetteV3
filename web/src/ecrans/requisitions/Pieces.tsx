// « Réquisitions » : ce qui se commande en dehors des documents du dossier — ses actes et bilans déposés (frmCmdDAS.cs de RIG v2), le certificat de
// non-dépôt des comptes (frmNonDCA.cs), les décisions d'une affaire (frmLDEC.cs) et les navires. Lot 22 du plan-9ec7f16d, 23/12/2026. Les listes et les
// refus viennent du pont (Pont/EcranRequisitionsPieces.cs) ; ici, l'affichage et les gestes.

import { Saisie, type Geste } from '../../session'
import { Bloc } from '../../composants/Mosaique'

export interface PieceCommandeeRequi { rang: number; libelle: string; quantite: number; format: string | null }
export interface PieceProposee { rang: number; depot: string; libelle: string; refus: string | null }
export interface ChoixPieces { pieces: PieceProposee[]; message: string | null; cloture: string; courrier: string }
export interface HorsDossierRequi {
  genre: string
  texte: string
  message: string | null
  lignes: Array<{ rang: number; titre: string; detail: string; refus: string | null }>
}

const formats = [['BC', 'Complet'], ['BM', 'Moyen'], ['BS', 'Simplifié']] as const

/** Les pièces déjà commandées, puis, à la demande, les dépôts du dossier où en choisir d'autres. */
export function PiecesDeLaCommande({ pieces, choix, geste }: { pieces: PieceCommandeeRequi[]; choix: ChoixPieces | null; geste: Geste }) {
  return (
    <div className="rig-eg-groupe" role="group" aria-label="Actes et bilans déposés">
      {pieces.length > 0 && (
        <table className="rig-table">
          <tbody>
            {pieces.map((p) => (
              <tr key={p.rang}>
                <td>{p.libelle}</td>
                <td style={{ width: '120px' }}>
                  {p.format !== null && (
                    <select className="rig-saisie-champ__saisie" aria-label={`Format de ${p.libelle}`} value={p.format}
                            onChange={(e) => geste('FormatPiece', { rang: p.rang, valeur: e.currentTarget.value })}>
                      {formats.map(([code, libelle]) => <option key={code} value={code}>{libelle}</option>)}
                    </select>
                  )}
                </td>
                <td style={{ width: '80px' }}>
                  <Saisie className="rig-saisie-champ__saisie" type="number" min="1" quand="change" aria-label={`Exemplaires de ${p.libelle}`}
                          valeur={String(p.quantite)} changer={(valeur) => geste('QuantitePiece', { rang: p.rang, valeur })} />
                </td>
                <td style={{ width: '90px' }}><button type="button" className="rig-bouton rig-bouton--plat" onClick={() => geste('RetirerPiece', p.rang)}>Retirer</button></td>
              </tr>
            ))}
          </tbody>
        </table>
      )}
      {choix === null ? (
        <div className="rig-criteres__actions"><button type="button" className="rig-bouton" onClick={() => geste('OuvrirPieces')}>Choisir des actes ou des bilans…</button></div>
      ) : (
        <>
          <div className="rig-criteres__actions">
            <button type="button" className="rig-bouton" onClick={() => geste('DerniersComptes')}>Derniers comptes</button>{' '}
            <button type="button" className="rig-bouton" onClick={() => geste('DerniersStatuts')}>Derniers statuts</button>{' '}
            <button type="button" className="rig-bouton rig-bouton--plat" onClick={() => geste('FermerPieces')}>Fermer la liste</button>
          </div>
          {choix.message !== null && <p className="rig-eg-note" role="status">{choix.message}</p>}
          {choix.pieces.length > 0 && (
            <div className="rig-table-cadre" style={{ maxHeight: '320px', overflowY: 'auto' }}>
              <table className="rig-table">
                <thead><tr><th>Dépôt</th><th>Pièce</th><th aria-label="Commander" style={{ width: '110px' }}></th></tr></thead>
                <tbody>
                  {choix.pieces.map((p) => (
                    <tr key={p.rang} className={p.refus === null ? undefined : 'rig-table__ligne--inerte'} title={p.refus ?? undefined}>
                      <td>{p.depot}</td>
                      <td>{p.libelle}</td>
                      <td>{p.refus === null
                        ? <button type="button" className="rig-bouton rig-bouton--plat" onClick={() => geste('AjouterPiece', p.rang)}>Commander</button>
                        : <span>{p.refus}</span>}</td>
                    </tr>
                  ))}
                </tbody>
              </table>
            </div>
          )}
          <Bloc titre="Certificat de non-dépôt" teinte="orange">
            <div className="rig-criteres__paire">
              <label className="rig-saisie-champ">
                <span className="rig-saisie-champ__libelle">Comptes non déposés à la clôture du</span>
                <Saisie className="rig-saisie-champ__saisie" type="date" quand="change" valeur={choix.cloture} changer={(valeur) => geste('DateNonDepot', { champ: 'Clôture', valeur })} />
              </label>
              <label className="rig-saisie-champ">
                <span className="rig-saisie-champ__libelle">Date du courrier</span>
                <Saisie className="rig-saisie-champ__saisie" type="date" quand="change" valeur={choix.courrier} changer={(valeur) => geste('DateNonDepot', { champ: 'Courrier', valeur })} />
              </label>
              <button type="button" className="rig-bouton" style={{ alignSelf: 'end' }} onClick={() => geste('AjouterNonDepot')}>Ajouter le certificat de non-dépôt</button>
            </div>
          </Bloc>
        </>
      )}
    </div>
  )
}

/** Le volet « Décisions judiciaires » (un n° de rôle) ou « Navires » (un nom, un n° d'enregistrement). */
export function HorsDossier({ h, geste }: { h: HorsDossierRequi; geste: Geste }) {
  const decisions = h.genre === 'decisions'
  const chercher = () => geste('ChercherHorsDossier')
  return (
    <div style={{ padding: '0 var(--rig-esp-4) var(--rig-esp-4)', overflowY: 'auto' }}>
      <Bloc titre={decisions ? 'Chercher une affaire' : 'Chercher un navire'} teinte="bleu">
        <div className="rig-criteres__paire">
          <label className="rig-saisie-champ">
            <span className="rig-saisie-champ__libelle">{decisions ? 'N° de rôle de l\'affaire' : 'Nom ou n° d\'enregistrement du navire'}</span>
            <Saisie className="rig-saisie-champ__saisie" placeholder={decisions ? '2026F00114' : ''} valeur={h.texte} changer={(valeur) => geste('TexteHorsDossier', valeur)}
                    onKeyDown={(e) => { if (e.key === 'Enter') { e.preventDefault(); chercher() } }} />
          </label>
          <button type="button" className="rig-bouton rig-bouton--fort" style={{ alignSelf: 'end' }} onClick={chercher}>Chercher</button>
        </div>
      </Bloc>
      {h.message !== null && <p className="rig-eg-note" role="status">{h.message}</p>}
      {h.lignes.length > 0 && (
        <table className="rig-table">
          <thead><tr><th>{decisions ? 'Affaire' : 'Navire'}</th><th>{decisions ? 'Décision' : 'Enregistrement'}</th><th aria-label="Commander" style={{ width: '160px' }}></th></tr></thead>
          <tbody>
            {h.lignes.map((l) => (
              <tr key={l.rang} className={l.refus === null ? undefined : 'rig-table__ligne--inerte'}>
                <td>{l.titre}</td>
                <td>{l.detail}</td>
                <td>{l.refus === null
                  ? <button type="button" className="rig-bouton rig-bouton--plat" onClick={() => geste('AjouterHorsDossier', l.rang)}>Ajouter au panier</button>
                  : <span>{l.refus}</span>}</td>
              </tr>
            ))}
          </tbody>
        </table>
      )}
    </div>
  )
}
