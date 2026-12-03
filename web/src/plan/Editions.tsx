// LE PANNEAU DES EDITIONS de la vue du dossier (demandes du 03/12/2026, conv-2338 :
// « fais-en un right panel comme le right panel suivi », puis « essaye plutot en bottom
// panel que se deplie aussi » : en colonne, il se serrait a cote du suivi). Il court en BAS
// de la vue, sous l'arbre, le document et le suivi :
//   - la BARRE, toujours la : « Editions » et leur nombre ; un clic deplie ou replie ;
//   - le TABLEAU (/draft du 03/12/2026, proposition « Confort » retenue) : une ligne par
//     destinataire et son document, une colonne par canal (Impression, Coffre-fort, Courriel,
//     Tribunal digital) avec son icone et son total. Dans chaque case, un CHAMP qui porte son
//     interrupteur : l'interrupteur bascule le canal, taper une valeur l'allume, vider le
//     champ l'eteint (regle appliquee par le C#). Un canal sans valeur ni coche se reduit a
//     un champ en pointilles et un mot gris.
// Les colonnes sont celles de RIG v2 (PROC_TABLEAU_LOT3 : TreeviewEditions.cs) ; le detail du
// destinataire (OPE_DESTINATAIRE) et les reglages d'impression restent lisibles en infobulle.
// Le REPLI, la HAUTEUR et les editions sont tenus par le C# (Pont/PlanTravailEditions.cs) :
// chaque changement y part tout de suite (geste « editionModifier »), sans bouton
// « Enregistrer ». Il n'est pas encore ecrit en base : les editions sont celles de la
// demonstration.

import { useRef } from 'react'
import type { ReactNode } from 'react'
import { Saisie } from '../session'
import type { DetailEdition, GestePlan, LigneEdition } from './types'

export interface ProprietesEditions {
  editions: LigneEdition[]
  /** Replie en bas (geste « editionsReplier ») : il n'en reste que la barre, qui le rouvre. */
  replie?: boolean
  /** La hauteur du panneau deplie, en pixels, poignee et barre comprises (geste « editionsHauteur »). */
  hauteur?: number
  plan: GestePlan
}

/** Un canal d'envoi : son code pour le C#, son nom de colonne, le mot gris d'un champ vide. */
type CodeCanal = 'imp' | 'cof' | 'mel' | 'trib'
interface Canal { code: CodeCanal, nom: string, mot: string, icone: ReactNode }

const trait = { fill: 'none', stroke: 'currentColor', strokeWidth: 1.7, strokeLinecap: 'round', strokeLinejoin: 'round' } as const
const icone = (chemins: ReactNode) => <svg className="rig-editions__icone" viewBox="0 0 24 24" aria-hidden="true" {...trait}>{chemins}</svg>

export const CANAUX: readonly Canal[] = [
  { code: 'imp', nom: 'Impression', mot: 'impression',
    icone: icone(<><path d="M7 9V4h10v5"></path><rect x="3.5" y="9" width="17" height="8" rx="2"></rect><path d="M7.5 14h9v6h-9z"></path></>) },
  { code: 'cof', nom: 'Coffre-fort', mot: 'coffre',
    icone: icone(<><rect x="3.5" y="4" width="17" height="16" rx="2.5"></rect><circle cx="12" cy="12" r="3.5"></circle><path d="M12 8.5v1.2M12 14.3v1.2M8.5 12h1.2M14.3 12h1.2"></path></>) },
  { code: 'mel', nom: 'Courriel', mot: 'courriel',
    icone: icone(<><rect x="3.5" y="5.5" width="17" height="13" rx="2"></rect><path d="M4 7.5l8 5.5 8-5.5"></path></>) },
  { code: 'trib', nom: 'Tribunal digital', mot: 'tribunal',
    icone: icone(<><path d="M3.5 9.5h17L12 4z"></path><path d="M6 10v7M10 10v7M14 10v7M18 10v7M3.5 19.5h17"></path></>) },
]

/** « Pas de tribunal » est le choix « aucun » de la liste de RIG v2 (OPE_DESTINATAIRE) : le champ
 *  le montre vide, avec son mot gris, comme un canal qu'on n'utilise pas. */
const AUCUN_TRIBUNAL = 'Pas de tribunal'

/** Ce qu'un canal d'une edition coche, et ce qu'il vise. */
export function etatCanal(e: LigneEdition, code: CodeCanal): { coche: boolean, valeur: string } {
  switch (code) {
    case 'imp': return { coche: e.imprimer, valeur: e.imprimante }
    case 'cof': return { coche: e.coffreFort, valeur: e.detail?.coffreFort ?? '' }
    case 'mel': return { coche: e.envoiParMail, valeur: e.detail?.courriel ?? '' }
    case 'trib': {
      const v = e.detail?.tribunalDigital ?? ''
      return { coche: e.tribunalDigital, valeur: v === AUCUN_TRIBUNAL ? '' : v }
    }
  }
}

/** « 1 édition », « 8 éditions ». */
function nombreEditions(n: number): string {
  return n + (n === 1 ? ' édition' : ' éditions')
}

export function EditionsDossier({ editions, replie = false, hauteur = 360, plan }: ProprietesEditions) {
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
        <div className="rig-editions__carte rig-editions__tableau" role="table" aria-label="Éditions à envoyer">
          {nombre === 0
            ? <div className="rig-suivi__vide">Aucune édition sur ce dossier.</div>
            : (
              <>
                <div className="rig-editions__rang rig-editions__rang--tete" role="row">
                  <div className="rig-editions__titre" role="columnheader">Destinataire</div>
                  {CANAUX.map((c) => {
                    const total = editions.filter((e) => !e.estGroupe && etatCanal(e, c.code).coche).length
                    return (
                      <div key={c.code} className="rig-editions__colonne" role="columnheader">
                        <span className="rig-editions__rond">{c.icone}</span>
                        <span className="rig-editions__colonne-nom">{c.nom}</span>
                        <b className="rig-editions__total" title={`${c.nom} : ${nombreEditions(total)}`}>{total}</b>
                      </div>
                    )
                  })}
                </div>
                {editions.map((e, ligne) => e.estGroupe ? null : (
                  <div key={ligne} className="rig-editions__rang" role="row">
                    <div className="rig-editions__qui" role="cell" title={infobulleDestinataire(e)}>
                      <b className="rig-editions__dest">{e.destinataire}</b>
                      <span className="rig-editions__doc">{e.nomDocument}</span>
                    </div>
                    {CANAUX.map((c) => (
                      <div key={c.code} className="rig-editions__case" role="cell">
                        <ChampCanal edition={e} ligne={ligne} canal={c} plan={plan} />
                      </div>
                    ))}
                  </div>
                ))}
              </>
            )}
        </div>
      </div>
    </section>
  )
}

/** Le champ d'un canal, qui porte son interrupteur. `ligne` : la place de l'edition dans le tableau
 *  du C#, groupes compris. */
function ChampCanal({ edition: e, ligne, canal: c, plan }: { edition: LigneEdition, ligne: number, canal: Canal, plan: GestePlan }) {
  const { coche, valeur } = etatCanal(e, c.code)
  // allume : le canal part ; eteint : une valeur connue, canal coupe ; vide : ni l'un ni l'autre.
  const etat = coche ? 'allume' : valeur.trim().length > 0 ? 'eteint' : 'vide'
  return (
    <div className={'rig-editions__champ rig-editions__champ--' + etat}
         title={c.code === 'imp' ? infobulleImpression(e) : undefined}>
      <button type="button" role="switch" aria-checked={coche} className="rig-editions__inter"
              aria-label={`${c.nom} pour ${e.destinataire}`}
              onClick={() => plan('editionModifier', { ligne, canal: c.code, coche: !coche })}>
        <span className="rig-editions__inter-bouton"></span>
      </button>
      {/* Les exemplaires, devant l'imprimante : « ×1 · \\srv-print\GREFFE-01 ». Un nombre illisible
          reste affiche tel quel et ne part pas (regle de Saisie). */}
      {c.code === 'imp' && etat !== 'vide' && (
        <span className="rig-editions__ex">
          ×<Saisie className="rig-editions__ex-saisie" valeur={String(e.exemplaires)} inputMode="numeric"
                   aria-label={`Exemplaires pour ${e.destinataire}`}
                   changer={(v) => {
                     const n = Number.parseInt(v, 10)
                     if (Number.isFinite(n)) plan('editionModifier', { ligne, canal: 'imp', exemplaires: n })
                   }} />
          <span aria-hidden="true">·</span>
        </span>
      )}
      <Saisie className="rig-editions__saisie" valeur={valeur} placeholder={c.mot} spellCheck={false}
              aria-label={`${c.nom} : cible pour ${e.destinataire}`}
              changer={(v) => plan('editionModifier', { ligne, canal: c.code, valeur: v })} />
    </div>
  )
}

/** Un champ d'infobulle : son libelle, sa valeur ; absent quand il n'y a rien a dire. */
type Champ = [libelle: string, valeur: string]
const lignesInfobulle = (champs: Champ[]) => champs
  .filter(([, v]) => v.trim().length > 0)
  .map(([l, v]) => `${l} : ${v.replace(/\n/g, ', ')}`)

/** Les reglages d'impression d'une edition (colonnes de TreeviewEditions.cs), en infobulle de la case Impression. */
function infobulleImpression(e: LigneEdition): string {
  const options = [
    e.rectoVerso && 'recto/verso', e.affAvantImpression && 'aperçu avant impression',
    e.agrafage && 'agrafage', e.impressionSupplementaire && 'impression supplémentaire au greffe',
  ].filter((o): o is string => typeof o === 'string')
  return lignesInfobulle([
    ['Exemplaires', String(e.exemplaires)], ['Imprimante', e.imprimante], ['File ou imprimante', e.fileImprimante],
    ['File différée', e.fileDifferee], ['Options', options.join(', ')],
  ]).join('\n')
}

/** Le destinataire (champs d'OPE_DESTINATAIRE.Designer.cs, RIG v2), en infobulle de son nom. */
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

function infobulleDestinataire(e: LigneEdition): string {
  return [e.destinataire, e.nomDocument, ...(e.detail ? lignesInfobulle(champsDestinataire(e.detail)) : [])].join('\n')
}
