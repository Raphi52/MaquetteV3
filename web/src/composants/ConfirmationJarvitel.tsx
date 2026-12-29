// LA CARTE CONFIRMER / REFUSER (plan « Jarvitel agit dans RIG », lot 3, 18/12/2026) : quand Jarvitel veut ECRIRE dans
// RIG (par Outils/Jarvitel/rig.mjs « agir »), la porte de l'application (Pont/PorteJarvitel.cs) prepare l'ecriture sans
// rien ecrire et la met en attente de l'agent. Cette carte, dans l'echange de la barre Jarvitel (ChatJarvitel.tsx), montre
// ce qui sera ecrit, ligne a ligne, et ses deux seuls boutons : « Confirmer » fait executer, « Refuser » n'ecrit rien.
// Aucune autre route ne decide. Apres la decision, la carte reste dans l'echange comme trace (« Confirmé à 10:42 »,
// « Refusé »). Sans reponse avant l'echeance (10 min), la porte refuse d'elle-meme : rien n'est ecrit.
// Les lignes « À voir … » (convention des outils, docs/jarvitel-mains.md) n'ecrivent rien : elles sont rangees a part,
// sous « À voir : N », APRES les boutons, et repliees au-dela de AVOIR_OUVERT lignes.
// fix-ok: parcours du lot 4 (18/12/2026) : « traite les commandes web du jour » prepare tout le stock de la copie de dev,
// 2 ou 3 a valider et 151 « À voir » ; avant, Confirmer venait sous les 151 lignes et l'agent ne le voyait pas sans faire
// defiler toute la barre (ConfirmationJarvitel.test.tsx joue sur l'ancienne carte : 2 tests rouges).

import { useState } from 'react'
import { appeler } from '../pont'
import { Intitule } from './Vignette'

/** Une demande d'ecriture qui attend l'agent (Pont/PorteJarvitel.cs, DemandeJarvitelVue). */
export interface DemandeEcriture {
  id: string
  outil: string
  description: string
  resume: string
  lignes: string[]
  depuis: string
  expire: string
}

/** Ce que l'agent a decide : rien encore, confirme (a quel instant), refuse, ou plus rien a decider (delai, fermeture). */
export type DecisionJarvitel =
  | { etat: 'attente' }
  | { etat: 'confirme', a: string }
  | { etat: 'refuse' }
  | { etat: 'expire' }

/** Une demande d'ecriture et sa decision : ce que la barre garde, et que l'echange montre. */
export interface ConfirmationJarvitel {
  demande: DemandeEcriture
  decision: DecisionJarvitel
}

export interface ProprietesConfirmation {
  confirmation: ConfirmationJarvitel
  /** La decision prise sur cette carte (ou la porte qui dit qu'il n'y a plus rien a decider). */
  decidee: (id: string, decision: DecisionJarvitel) => void
}

const AVOIR = /^À voir\s+/
/** Au-dela, le groupe « À voir » est replie : la carte tient dans la barre, ce qui sera ecrit et les boutons d'abord. */
const AVOIR_OUVERT = 5
const heure = new Intl.DateTimeFormat('fr-FR', { hour: '2-digit', minute: '2-digit' })

export function ConfirmationJarvitel({ confirmation: { demande, decision }, decidee }: ProprietesConfirmation) {
  const [envoi, setEnvoi] = useState(false)
  const [panne, setPanne] = useState(false)
  const aEcrire = demande.lignes.filter(l => !AVOIR.test(l))
  const aVoir = demande.lignes.filter(l => AVOIR.test(l)).map(l => l.replace(AVOIR, ''))

  const decider = async (accepte: boolean) => {
    setEnvoi(true)
    setPanne(false)
    try {
      const attendait = await appeler<boolean>('PorteJarvitel.Decider', demande.id, accepte)
      decidee(demande.id, !attendait ? { etat: 'expire' }
                          : accepte ? { etat: 'confirme', a: new Date().toISOString() } : { etat: 'refuse' })
    } catch { setPanne(true) }
    finally { setEnvoi(false) }
  }

  return (
    <section className={'rig-confirmation rig-confirmation--' + decision.etat} aria-label="Jarvitel demande votre accord">
      <Intitule balise="span" className="rig-kicker">{decision.etat === 'attente' ? 'À confirmer' : 'Demande d’écriture'}</Intitule>
      <p className="rig-confirmation__resume">{demande.resume}</p>
      {aEcrire.length > 0 && (
        <ul className="rig-confirmation__lignes" aria-label="Ce qui sera écrit">
          {aEcrire.map((l, i) => <li key={i}>{l}</li>)}
        </ul>
      )}
      {decision.etat === 'attente' ? (
        <>
          <div className="rig-confirmation__boutons">
            <button type="button" className="rig-confirmation__confirmer" disabled={envoi} onClick={() => void decider(true)}>
              Confirmer
            </button>
            <button type="button" className="rig-confirmation__refuser" disabled={envoi} onClick={() => void decider(false)}>
              Refuser
            </button>
            <span className="rig-confirmation__echeance">
              Sans réponse avant {heure.format(new Date(demande.expire))}, rien n’est écrit.
            </span>
          </div>
          {panne && <p className="rig-confirmation__panne" role="alert">Votre réponse n’est pas partie. Réessayez.</p>}
        </>
      ) : (
        <p className="rig-confirmation__issue" role="status">
          {decision.etat === 'confirme' ? `Confirmé à ${heure.format(new Date(decision.a))}`
            : decision.etat === 'refuse' ? 'Refusé : rien n’a été écrit.'
            : 'Sans réponse à temps : rien n’a été écrit.'}
        </p>
      )}
      {aVoir.length > 0 && (
        <details className="rig-confirmation__avoir" open={aVoir.length <= AVOIR_OUVERT}>
          <summary className="rig-confirmation__groupe">À voir : {aVoir.length}</summary>
          <ul className="rig-confirmation__lignes rig-confirmation__lignes--avoir" aria-label="À voir, rien n’y est écrit">
            {aVoir.map((l, i) => <li key={i}>{l}</li>)}
          </ul>
        </details>
      )}
    </section>
  )
}
