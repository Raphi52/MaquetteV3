// LE PANNEAU DES EDITIONS de la vue du dossier (demande du 03/12/2026, conv-2338 :
// « fais-en un right panel comme le right panel suivi »), juste a gauche de la
// colonne de suivi. Le tableau des editions de RIG v2 (PROC_TABLEAU_LOT3 :
// TreeviewEditions.cs, detail d'OPE_DESTINATAIRE) remis a la largeur d'une colonne :
//   - EDITIONS : une ligne par destinataire et son document, sous les groupes de
//     RIG v2 (processus, dossier d'edition) ; ses canaux en puces (impression et
//     exemplaires, coffre-fort, Tribunal digital, courriel) ;
//   - DETAIL de l'edition choisie : les reglages d'impression, puis le destinataire.
// Lecture seule, comme l'ecran qu'il remplace. La ligne choisie est un etat de
// l'ecran seulement : rien ne part au C#. Le REPLI a droite et la largeur, eux, sont
// tenus par le C# (Pont/PlanTravailEditions.cs) : la colonne du corps change.

import { useState } from 'react'
import type { DetailEdition, GestePlan, LigneEdition } from './types'

export interface ProprietesEditions {
  editions: LigneEdition[]
  /** Replie a droite (geste « editionsReplier ») : il n'en reste qu'un rail pour le rouvrir. */
  replie?: boolean
  plan: GestePlan
}

/** « 1 édition », « 8 éditions ». */
function nombreEditions(n: number): string {
  return n + (n === 1 ? ' édition' : ' éditions')
}

/** Les canaux d'une edition, en puces : par ou elle part. */
export function canauxEdition(e: LigneEdition): string[] {
  const canaux: string[] = []
  if (e.imprimer) canaux.push('Impression ×' + e.exemplaires)
  if (e.coffreFort) canaux.push('Coffre-fort')
  if (e.tribunalDigital) canaux.push('Tribunal digital')
  if (e.envoiParMail) canaux.push('Courriel')
  return canaux
}

export function EditionsDossier({ editions, replie = false, plan }: ProprietesEditions) {
  // La ligne choisie, par sa place dans le tableau. Le panneau est remonte a chaque
  // affaire (key de la visionneuse) : un choix ne passe pas d'un dossier a l'autre.
  const [choix, setChoix] = useState<number | null>(null)
  const nombre = editions.filter((e) => !e.estGroupe).length

  // REPLIE A DROITE : un rail, tout entier bouton pour le rouvrir, qui garde le nombre d'editions.
  if (replie) {
    return (
      <aside className="rig-vged__editions rig-vged__editions--replie" aria-label="Éditions du dossier">
        <button type="button" className="rig-editions__rouvrir" title="Rouvrir les éditions" aria-label="Rouvrir les éditions"
                onClick={() => plan('editionsDeplier')}>
          <svg viewBox="0 0 24 24" aria-hidden="true"><path d="M15 6l-6 6 6 6"></path></svg>
          <span className="rig-editions__rouvrir-libelle">Éditions</span>
          {nombre > 0 && <b className="rig-editions__nombre" title={nombreEditions(nombre)}>{nombre}</b>}
        </button>
      </aside>
    )
  }

  const ligne = choix === null ? undefined : editions[choix]
  const choisie = ligne && !ligne.estGroupe ? ligne : null
  return (
    <aside className="rig-vged__editions" aria-label="Éditions du dossier">
      {/* Le bouton de repli au bord INTERIEUR, comme celui du suivi. */}
      <div className="rig-editions__tete">
        <button type="button" className="rig-editions__replier" title="Replier les éditions à droite"
                aria-label="Replier les éditions" onClick={() => plan('editionsReplier')}>
          <svg viewBox="0 0 24 24" aria-hidden="true"><path d="M9 6l6 6-6 6"></path></svg>
        </button>
        <div className="rig-editions__intitule">
          Éditions
          {nombre > 0 && <>{' '}<b className="rig-editions__nombre" title={nombreEditions(nombre)}>{nombre}</b></>}
        </div>
      </div>
      <div className="rig-editions__panneau">
        <section className="rig-editions__carte rig-editions__carte--liste" aria-label="Éditions à envoyer">
          <div className="rig-suivi__titre">À envoyer · {nombre}</div>
          {nombre === 0
            ? <div className="rig-suivi__vide">Aucune édition sur ce dossier.</div>
            : (
              <ul className="rig-editions__liste">
                {editions.map((e, i) => e.estGroupe
                  ? <li key={i} className={'rig-editions__groupe rig-editions__groupe--n' + Math.min(e.niveau, 1)}>{e.destinataire}</li>
                  : (
                    <li key={i}>
                      <button type="button" aria-pressed={choix === i}
                              className={'rig-editions__ligne' + (choix === i ? ' rig-editions__ligne--actif' : '')}
                              title={e.destinataire + '\n' + e.nomDocument}
                              onClick={() => setChoix(choix === i ? null : i)}>
                        <span className="rig-editions__dest">{e.destinataire}</span>
                        <span className="rig-editions__doc">{e.nomDocument}</span>
                        <span className="rig-editions__canaux">
                          {canauxEdition(e).map((c) => <span key={c} className="rig-editions__canal">{c}</span>)}
                        </span>
                      </button>
                    </li>
                  ))}
              </ul>
            )}
        </section>
        {nombre > 0 && (
          <section className="rig-editions__carte rig-editions__carte--detail" aria-label="Détail de l'édition">
            <div className="rig-suivi__titre">Détail de l'édition</div>
            {choisie
              ? <DetailDeLEdition ligne={choisie} />
              : <div className="rig-suivi__vide">Choisissez une édition pour voir son envoi et son destinataire.</div>}
          </section>
        )}
      </div>
    </aside>
  )
}

/** Un champ du detail : son libelle, sa valeur ; absent quand il n'y a rien a dire. */
type Champ = [libelle: string, valeur: string]

/** Les reglages d'impression d'une edition (colonnes de TreeviewEditions.cs). */
function champsEnvoi(e: LigneEdition): Champ[] {
  const options = [
    e.rectoVerso && 'recto/verso', e.affAvantImpression && 'aperçu avant impression',
    e.agrafage && 'agrafage', e.impressionSupplementaire && 'impression supplémentaire au greffe',
  ].filter((o): o is string => typeof o === 'string')
  return e.imprimer
    ? [['Exemplaires', String(e.exemplaires)], ['Imprimante', e.imprimante], ['File ou imprimante', e.fileImprimante],
       ['File différée', e.fileDifferee], ['Options', options.join(', ')]]
    : [['Impression', 'aucune']]
}

/** Le destinataire (champs d'OPE_DESTINATAIRE.Designer.cs, RIG v2). */
function champsDestinataire(d: DetailEdition): Champ[] {
  return [
    ['Désignation', d.designation], ["À l'attention de", d.attentionDe], ['Adresse postale', d.adressePostale],
    ['Type de papier', d.typePapier], ['Téléphone', d.telephone], ['SIREN', d.siren],
    ['Coffre-fort : nature du document', d.natureCoffreFort], ['Coffre-fort', d.coffreFort],
    ['Tribunal digital : nature du document', d.natureTribunalDigital], ['Tribunal digital', d.tribunalDigital],
    ['Tribunal digital : erreur', d.erreurTribunalDigital], ['Courriel', d.courriel],
    ["PJ au format d'origine", d.conserverPjOrigine ? 'conservées, sans conversion en PDF' : ''],
    ['Observation', d.observation],
  ]
}

function DetailDeLEdition({ ligne }: { ligne: LigneEdition }) {
  const rangee = ([libelle, valeur]: Champ) => (
    <div key={libelle} className="rig-editions__champ">
      <dt>{libelle}</dt>
      <dd>{valeur}</dd>
    </div>
  )
  const plein = ([, valeur]: Champ) => valeur.trim().length > 0
  return (
    <>
      <div className="rig-editions__sous-titre">Envoi</div>
      <dl className="rig-editions__champs">
        {rangee(['Document', ligne.nomDocument])}
        {rangee(['Canaux', canauxEdition(ligne).join(', ') || 'aucun'])}
        {champsEnvoi(ligne).filter(plein).map(rangee)}
      </dl>
      <div className="rig-editions__sous-titre">Destinataire</div>
      <dl className="rig-editions__champs">
        {ligne.detail
          ? champsDestinataire(ligne.detail).filter(plein).map(rangee)
          : rangee(['Désignation', ligne.destinataire])}
      </dl>
    </>
  )
}
