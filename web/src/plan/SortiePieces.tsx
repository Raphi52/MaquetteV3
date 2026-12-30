// « IMPRIMER » ET « ENVOYER PAR MAIL » LES PIECES D'UN DOSSIER DU GREFFE (24/12/2026, conv-3132) : la fenetre que le C# ouvre sur ce que l'agent a touche, une piece
// ou une rubrique (Pont/DossierDuGreffeSortie.cs). Elle lit ce que le greffe propose, part au serveur, et reste ouverte tant que rien n'est sorti. Son habit est
// celui des autres fenetres du dossier (Modales.tsx) ; la demonstration garde les siennes, qui n'impriment et n'envoient rien.

import { Liste } from '../accueil/Liste'
import { Saisie } from '../session'
import { Reprise } from './Reprise'
import type { GestePlan, SortiePiecesVue } from './types'
import { Bloc } from '../composants/Mosaique'
import { Intitule } from '../composants/Vignette'

const pieces = (n: number) => `${n} pièce${n > 1 ? 's' : ''}`

function Imprimer({ vue: v, plan }: { vue: SortiePiecesVue, plan: GestePlan }) {
  if (v.imprimantes.length === 0) return <div className="rig-apercu__message">Le greffe n’a déclaré aucune imprimante : elles se déclarent dans « Impressions ».</div>
  return <Bloc titre="Où imprimer" teinte="cyan" sujet="Imprimer">
    <label className="rig-saisie-champ">
      <span className="rig-saisie-champ__libelle">Imprimante</span>{' '}
      <Liste className="rig-saisie-champ__saisie" valeur={v.imprimante} changer={(i) => plan('sortieImprimante', i)}>
        {v.imprimante === '' && <option value="">Choisir une imprimante…</option>}
        {v.imprimantes.map((i) => <option key={i} value={i}>{i}</option>)}
      </Liste>
    </label>{' '}
    <label className="rig-saisie-champ">
      <span className="rig-saisie-champ__libelle">Exemplaires</span>{' '}
      <Saisie className="rig-saisie-champ__saisie" type="number" min="1" max="99" quand="change" valeur={String(v.exemplaires)} changer={(n) => plan('sortieExemplaires', n)} />
    </label>
    {v.simulee && <div className="rig-apercu__message" role="note">Impression simulée : aucune feuille ne sort, le document est écrit dans un fichier PDF.</div>}
  </Bloc>
}

function Envoyer({ vue: v, plan }: { vue: SortiePiecesVue, plan: GestePlan }) {
  return <>
    <Reprise texte={v.reprise} repartir={() => plan('sortieRepartir')} className="rig-reprise--dans" />
    <Bloc titre="À qui" teinte="violet" sujet="Destinataire">
      <label className="rig-saisie-champ">
        <span className="rig-saisie-champ__libelle">Destinataires</span>{' '}
        <Saisie className="rig-saisie-champ__saisie" placeholder="nom@exemple.fr ; autre@exemple.fr" valeur={v.destinataires} changer={(t) => plan('sortieDestinataires', t)} />
      </label>
    </Bloc>{' '}
    <Bloc titre="Le message" teinte="cyan" sujet="Courriel">
      <label className="rig-saisie-champ">
        <span className="rig-saisie-champ__libelle">Modèle</span>{' '}
        <Liste className="rig-saisie-champ__saisie" valeur={v.modele} changer={(m) => plan('sortieModele', m)}>
          {v.modele === '' && <option value="">Choisir un modèle…</option>}
          {v.modeles.map((m) => <option key={m.type} value={m.type}>{m.libelle ? `${m.type} — ${m.libelle}` : m.type}</option>)}
        </Liste>
      </label>{' '}
      {v.modele !== '' && <>
        <label className="rig-saisie-champ">
          <span className="rig-saisie-champ__libelle">Objet</span>{' '}
          <Saisie className="rig-saisie-champ__saisie" valeur={v.sujet} changer={(t) => plan('sortieSujet', t)} />
        </label>{' '}
        <label className="rig-saisie-champ">
          <span className="rig-saisie-champ__libelle">{v.texteFige ? 'Texte (mis en forme par le modèle : il part tel quel)' : 'Texte'}</span>{' '}
          {/* Pas reecrit pendant la frappe : il repart de la session a chaque ouverture et a chaque modele (numero). */}
          <textarea key={'t' + v.numero} className="rig-saisie-champ__saisie" rows={6} defaultValue={v.corps} readOnly={v.texteFige} onChange={(e) => plan('sortieCorps', e.target.value)} />
        </label>
      </>}
    </Bloc>
    {v.confidentiel && (
      <label className="rig-sortie__confidentiel">
        <input type="checkbox" checked={v.accepte} onChange={() => plan('sortieConfidentiel')} />
        <span>Certains documents sont confidentiels. Les envoyer tout de même.</span>
      </label>
    )}
  </>
}

export function SortiePieces({ vue: v, plan }: { vue: SortiePiecesVue, plan: GestePlan }) {
  const titre = `${v.mail ? 'Envoyer par mail' : 'Imprimer'} « ${v.titre} »`
  const fermer = () => plan('sortieFermer')
  const saisie = v.etat === 'saisie' || v.etat === 'envoi'
  return (
    <div className="rig-voile rig-voile--haut" onClick={fermer}>
      <div className="rig-impression rig-panneau rig-sortie" role="dialog" aria-label={titre} aria-busy={v.etat === 'lecture' || v.etat === 'envoi'} onClick={(e) => e.stopPropagation()}>
        <Intitule className="rig-kicker">{titre}</Intitule>{' '}
        {(v.pieces > 1 || v.sansFichier > 0) && (
          <div className="rig-apercu__message">
            {pieces(v.pieces)}{v.mail ? ', un seul mail par destinataire' : ', en un seul envoi'}{v.sansFichier > 0 && ` ; ${pieces(v.sansFichier)} sans fichier, laissée${v.sansFichier > 1 ? 's' : ''} de côté`}.
          </div>
        )}{' '}
        {v.etat === 'lecture' && <div className="rig-apercu__message" role="status">{v.mail ? 'Lecture des modèles du greffe…' : 'Lecture des imprimantes du greffe…'}</div>}
        {saisie && <fieldset className="rig-sortie__champs" disabled={v.etat === 'envoi'}>{v.mail ? <Envoyer vue={v} plan={plan} /> : <Imprimer vue={v} plan={plan} />}</fieldset>}{' '}
        {v.message !== '' && <div className={'rig-sortie__message' + (v.etat === 'fait' ? '' : ' rig-sortie__message--refus')} role={v.etat === 'fait' ? 'status' : 'alert'}>{v.message}</div>}{' '}
        <div className="rig-impression__pied">
          {saisie && (
            <button type="button" className="rig-bouton rig-bouton--fort" disabled={!v.pret} onClick={() => plan('sortieLancer')}>
              {v.etat === 'envoi' ? (v.mail ? 'Envoi…' : 'Impression…') : v.mail ? 'Envoyer' : 'Imprimer'}
            </button>
          )}{' '}
          <button type="button" className="rig-bouton" onClick={fermer}>{saisie ? 'Annuler' : 'Fermer'}</button>
        </div>
      </div>
    </div>
  )
}
