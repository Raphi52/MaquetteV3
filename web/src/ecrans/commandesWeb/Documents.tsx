// Commandes web (PROC_COMMANDES_WEB) — la zone « Édition & impression » de la commande ouverte : CHAQUE DOCUMENT part au courrier
// et, s'il porte un modèle de mail coché, AUSSI par mail à son adresse ; l'imprimante de la commande et « Garder par défaut ».
// Lot 2 du plan « Commandes web : parité complète avec NéoRIG à jour » (03/12/2026), repris de DetailCommandeWebNode.EditionImpression
// de NéoRIG (#2573, origin/dev de D:\RIG-V3 : la liste « Appliquer à tous » et l'objet de son modèle, la grille Document / Ex. /
// Par mail / Modèle du mail / Adresse mail, l'adresse par défaut et l'imprimante repliées sous leur résumé). Libellés de Libelles.resx.
// Les règles (modèle par défaut, case, adresse) sont dans le pont : Pont/EcranCommandesWebEditions.cs ; ce composant affiche et
// remonte chaque geste « Envoi » ({ action, document, valeur }).

import { useEffect, useRef } from 'react'
import { Saisie, type Geste } from '../../session'

export interface ModeleCw { type: string; affichage: string }
export interface LigneEnvoiCw {
  document: string
  exemplaires: string
  parMail: boolean
  caseModifiable: boolean
  modele: string | null
  adresse: string
  adresseModifiable: boolean
}
export interface EditionCw {
  barre: string
  modeles: ModeleCw[]
  modeleTous: string
  objet: string
  lignes: LigneEnvoiCw[]
  adresseDefaut: string
  imprimantes: string[]
  imprimante: string | null
  resumeMail: string
  resumeImprimante: string
  avertissement: string | null
  /** Grandit quand le curseur doit aller sur « Appliquer à tous » : une case cochée sans modèle à prendre (NéoRIG, ChoixModeleMail.Focus). */
  curseurTous: number
}

export function EditionDocuments({ e, geste }: { e: EditionCw; geste: Geste }) {
  const envoi = (action: string, valeur: string, document?: string) =>
    geste('Envoi', document === undefined ? { action, valeur } : { action, document, valeur })
  // Le curseur va sur la liste quand le compteur GRANDIT sous les yeux de l'agent ; une zone qui se réaffiche ne le déplace pas.
  const tous = useRef<HTMLSelectElement>(null)
  const curseurVu = useRef(e.curseurTous)
  useEffect(() => {
    if (e.curseurTous > curseurVu.current) tous.current?.focus()
    curseurVu.current = e.curseurTous
  }, [e.curseurTous])
  return (
    <div className="rig-tcw__envois">
      {e.avertissement && <div className="rig-tcw__discret">{e.avertissement}</div>}
      <div className="rig-tcw__mail">
        <span>Appliquer à tous</span>
        <select ref={tous} className="rig-saisie-champ__saisie rig-tcw__choix-modele" aria-label="Appliquer à tous" value={e.modeleTous}
                onChange={(ev) => envoi('Tous', ev.currentTarget.value)}>
          <option value="">— courrier seul —</option>
          {e.modeles.map((m) => <option key={m.type} value={m.type}>{m.affichage}</option>)}
        </select>
        {e.objet && <span className="rig-tcw__discret">{e.objet}</span>}
      </div>
      <table className="rig-table rig-tcw__table">
        <thead><tr><th>Document</th><th>Ex.</th><th>Par mail</th><th>Modèle du mail</th><th>Adresse mail</th></tr></thead>
        <tbody>
          {e.lignes.map((l) => (
            <tr key={l.document}>
              <td>{l.document}</td>
              <td>{l.exemplaires}</td>
              <td>
                <input type="checkbox" aria-label={`Par mail : ${l.document}`} checked={l.parMail} disabled={!l.caseModifiable}
                       onChange={(ev) => envoi('ParMail', ev.currentTarget.checked ? '1' : '0', l.document)} />
              </td>
              <td>
                <select className="rig-saisie-champ__saisie" aria-label={`Modèle du mail : ${l.document}`} value={l.modele ?? ''}
                        disabled={!l.caseModifiable} onChange={(ev) => envoi('Modele', ev.currentTarget.value, l.document)}>
                  {l.modele === null && <option value="">—</option>}
                  {e.modeles.map((m) => <option key={m.type} value={m.type}>{m.affichage}</option>)}
                </select>
              </td>
              <td>
                <Saisie className="rig-saisie-champ__saisie rig-tcw__mail-adresse" aria-label={`Adresse mail : ${l.document}`}
                        disabled={!l.adresseModifiable} quand="change" valeur={l.adresse}
                        changer={(valeur) => envoi('Adresse', valeur, l.document)} />
              </td>
            </tr>
          ))}
        </tbody>
      </table>
      <details className="rig-tcw__edition">
        <summary>{e.resumeMail}</summary>
        <label className="rig-tcw__mail">
          <span>Adresse par défaut</span>
          <Saisie className="rig-saisie-champ__saisie rig-tcw__mail-adresse" aria-label="Adresse par défaut" quand="change"
                  title="Reprise par chaque document envoyé par mail, sauf une adresse saisie sur sa propre ligne."
                  valeur={e.adresseDefaut} changer={(valeur) => envoi('AdresseDefaut', valeur)} />
        </label>
      </details>
      <details className="rig-tcw__edition">
        <summary>{e.resumeImprimante}</summary>
        <div className="rig-tcw__mail">
          <span>Imprimante</span>
          <select className="rig-saisie-champ__saisie rig-tcw__choix-imprimante" aria-label="Imprimante" value={e.imprimante ?? ''}
                  onChange={(ev) => envoi('Imprimante', ev.currentTarget.value)}>
            {e.imprimantes.map((i) => <option key={i} value={i}>{i}</option>)}
          </select>
          <button className="rig-bouton rig-tcw__bouton" onClick={() => envoi('Garder', '')}>Garder par défaut</button>
        </div>
      </details>
    </div>
  )
}
