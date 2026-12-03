// LE PANNEAU DES EDITIONS de la vue du dossier (demandes du 03/12/2026, conv-2338 :
// « fais-en un right panel comme le right panel suivi », puis « essaye plutot en bottom
// panel que se deplie aussi » : en colonne, il se serrait a cote du suivi). Il court en BAS
// de la vue, sous l'arbre, le document et le suivi. Le tableau des editions de RIG v2
// (PROC_TABLEAU_LOT3 : TreeviewEditions.cs, detail d'OPE_DESTINATAIRE) a la largeur de la
// fenetre :
//   - la BARRE, toujours la : « Editions » et leur nombre ; un clic deplie ou replie ;
//   - EDITIONS : une ligne par destinataire et son document, sous les groupes de RIG v2
//     (processus, dossier d'edition) ; ses canaux en puces (impression et exemplaires,
//     coffre-fort, Tribunal digital, courriel) ;
//   - DETAIL de l'edition choisie, a cote : les reglages d'impression, puis le destinataire.
// Lecture seule, comme l'ecran qu'il remplace. La ligne choisie est un etat de l'ecran
// seulement : rien ne part au C#. Le REPLI et la HAUTEUR, eux, sont tenus par le C#
// (Pont/PlanTravailEditions.cs) : ils suivent d'une affaire a l'autre.

import { useRef, useState } from 'react'
import type { DetailEdition, GestePlan, LigneEdition } from './types'

export interface ProprietesEditions {
  editions: LigneEdition[]
  /** Replie en bas (geste « editionsReplier ») : il n'en reste que la barre, qui le rouvre. */
  replie?: boolean
  /** La hauteur du panneau deplie, en pixels, poignee et barre comprises (geste « editionsHauteur »). */
  hauteur?: number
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

export function EditionsDossier({ editions, replie = false, hauteur = 280, plan }: ProprietesEditions) {
  // La ligne choisie, par sa place dans le tableau. Le panneau est remonte a chaque
  // affaire (key de la visionneuse) : un choix ne passe pas d'un dossier a l'autre.
  const [choix, setChoix] = useState<number | null>(null)
  // Le glissement de la poignee : le point de saisie et la hauteur RENDUE a cet instant (la
  // feuille plafonne le panneau sous la hauteur du C# dans une fenetre basse : partir de
  // celle-ci ferait sauter le bord). Le pointeur est capture par la poignee : il la suit
  // meme quand il passe sur le document ou sort de la fenetre.
  const glisse = useRef<{ y: number, hauteur: number } | null>(null)
  const nombre = editions.filter((e) => !e.estGroupe).length

  // LA BARRE, repliee comme depliee, au meme endroit : le chevron dit dans quel sens elle bascule.
  const barre = (
    <button type="button" className="rig-editions__barre" aria-expanded={!replie}
            title={replie ? 'Déplier les éditions' : 'Replier les éditions'}
            onClick={() => plan(replie ? 'editionsDeplier' : 'editionsReplier')}>
      <svg viewBox="0 0 24 24" aria-hidden="true"><path d={replie ? 'M6 15l6-6 6 6' : 'M6 9l6 6 6-6'}></path></svg>
      <span className="rig-editions__intitule">Éditions</span>
      {nombre > 0 && <b className="rig-editions__nombre" title={nombreEditions(nombre)}>{nombre}</b>}
    </button>
  )

  if (replie) {
    return (
      <section className="rig-vged__editions rig-vged__editions--replie" aria-label="Éditions du dossier">
        {barre}
      </section>
    )
  }

  const ligne = choix === null ? undefined : editions[choix]
  const choisie = ligne && !ligne.estGroupe ? ligne : null
  return (
    <section className="rig-vged__editions" aria-label="Éditions du dossier" style={{ height: hauteur }}>
      {/* La poignee, dans le vide au-dessus du panneau : glisser vers le HAUT l'agrandit. */}
      <div className="rig-editions__poignee" title="Glisser pour ajuster la hauteur des éditions"
           onPointerDown={(e) => {
             // preventDefault : sans lui, l'appui demarre une selection de texte sur la vue.
             e.preventDefault()
             e.currentTarget.setPointerCapture?.(e.pointerId)
             glisse.current = { y: e.clientY, hauteur: e.currentTarget.parentElement?.getBoundingClientRect().height || hauteur }
           }}
           onPointerMove={(e) => {
             const g = glisse.current
             if (g) plan('editionsHauteur', Math.round(g.hauteur + g.y - e.clientY))
           }}
           onPointerUp={() => { glisse.current = null }}
           onLostPointerCapture={() => { glisse.current = null }}></div>
      {barre}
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
    </section>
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
