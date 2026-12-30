// LE FACE-A-FACE (demande du 17/12/2026, conv-2688, image jointe : « un truc comme ca, comparatif de pourquoi l'automate a pas valide, et
// avec un champ qui ouvre un autocomplete smart input qui propose la valeur la plus probable »). A gauche ce que la COMMANDE a recu, a
// droite UN dossier du greffe, et entre les deux un FIL par ligne qui dit s'ils concordent :
//   pareil     fil vert, une lueur le parcourt          proche    fil d'alerte en pointilles serres (un chiffre pres, nom voisin)
//   different  fil rouge coupe par « ≠ »                absent    pointilles gris : la commande n'en dit rien, rien a comparer
// La case du n° de gestion, cerclee d'or, est LE CHAMP : elle propose les dossiers du plus au moins vraisemblable (composants/
// ChampProbable.tsx) et cherche dans tout le greffe, dossiers RCS et non-inscrits. Prendre un dossier le compare, « Retenir » seul le rattache.
// Il remplace les cartes empilees « Correspondance » (/draft du 19/11/2026, proposition 5) : memes lignes, memes verdicts, un seul dossier
// a la fois, les autres dans le champ. Les comparaisons, l'ordre et les phrases viennent du pont (Pont/EcranCommandesWebPropositions.cs).

import { Fragment, type ReactNode } from 'react'
import { ChampProbable, type IndiceOption } from '../../composants/ChampProbable'
import type { Geste } from '../../session'
import type { EntiteCw, NonOppositionCw, RapprochementCw } from '../EcranCommandesWeb'
import { Intitule } from '../../composants/Vignette'

/** « pareil », « proche », « different » ou « absent » (Pont/EcranCommandesWebPropositions.cs, Lien). */
export interface FaceCw {
  dossier: EntiteCw
  lienGestion: string
  lienSiren: string
  lienRaison: string
  ressemblance: number
  niveau: string
  /** A lire avant de retenir (« SIREN différent : sans doute une autre société. ») ; null quand tout concorde. */
  conseil: string | null
  /** Elle bloque le certificat de non-faillite demande. */
  procedureCollective: boolean
}

export interface PropositionCw {
  cle: string
  gestion: string
  designation: string
  siren: string
  adresse: string
  ressemblance: number
  niveau: string
  indices: IndiceOption[]
  marque: string | null
  /** Un non-inscrit, pas un dossier RCS : `gestion` est son numero. */
  nonInscrit: boolean
}

/** Les cles de EntiteCw.distinctions, nommees dans le verdict. */
const NomDistinction: Record<string, string> = {
  gestion: 'n° de gestion', siren: 'SIREN', raison: 'raison sociale', adresse: 'adresse',
}

const DireLien: Record<string, string> = {
  pareil: 'identique', proche: 'presque identique', different: 'différent', absent: 'rien à comparer', completer: 'à compléter',
}

/** La bulle de chaque fil (demande du 18/12/2026, conv-2765) : ce que veut dire le lien, et quoi en faire. « completer » : la commande
 *  donne une valeur que le greffe ne connait pas -- rien a comparer, ce n'est pas une difference (jamais le ≠ rouge). */
const ExpliquerLien: Record<string, string> = {
  pareil: 'Identique : la commande et le dossier disent la même chose.',
  proche: 'Presque identique : une faute de frappe ou un mot en plus. Vérifiez avant de retenir.',
  different: 'Différent : la commande et ce dossier ne disent pas la même chose. C\'est sans doute une autre société.',
  absent: 'Rien à comparer : la commande ou le dossier ne donne pas cette valeur.',
  completer: 'À compléter : le greffe ne connaît pas cette valeur. Créez le non-inscrit dans RIG V2, ou rejetez la commande.',
}

const Coche = () => (
  <svg className="rig-tcw__coche" viewBox="0 0 24 24" aria-hidden="true"><path d="M5 12.5l4.5 4.5L19 7.5" /></svg>
)

const TraitDuFil = 'M0 13C22 5 44 5 60 12S98 21 118 12'

/** Le fil d'une ligne : sa forme ET son texte disent le lien, jamais la couleur seule. */
function Fil({ lien }: { lien: string }) {
  return (
    <span className={`rig-tcw__fil rig-tcw__fil--${lien}`} role="img" aria-label={DireLien[lien] ?? lien} title={ExpliquerLien[lien]}>
      <svg viewBox="0 0 118 26" preserveAspectRatio="none" aria-hidden="true">
        <path className="rig-tcw__fil-trait" d={TraitDuFil} />
        {lien === 'pareil' && <path className="rig-tcw__fil-lueur" d={TraitDuFil} />}
      </svg>
      {lien === 'different' && <b aria-hidden="true">≠</b>}
    </span>
  )
}

/** Une ligne : la commande, le fil, le dossier. */
function Ligne({ libelle, recu, mono = false, lien, champ = false, surligne = false, children }: {
  libelle: string, recu: string, mono?: boolean, lien: string, champ?: boolean, surligne?: boolean, children: ReactNode
}) {
  return (
    <div className="rig-tcw__face-ligne" data-lien={lien}>
      <span className="rig-tcw__face-case">
        <span className={`rig-tcw__face-libelle ${surligne ? 'rig-tcw__distingue' : ''}`}>{libelle}</span>
        <span className={recu === '—' ? 'rig-tcw__discret' : mono ? 'rig-tcw__face-mono' : ''}>{recu}</span>
      </span>
      <Fil lien={lien} />
      {champ ? children : (
        <span className="rig-tcw__face-case">
          {lien === 'pareil' ? <Coche /> : lien === 'absent' || lien === 'completer' ? null
            : <span className="rig-tcw__difference" aria-hidden="true">{lien === 'proche' ? '≈' : '≠'}</span>}
          {children}
        </span>
      )}
    </div>
  )
}

/** Un SIREN presque pareil : les chiffres qui changent se voient. */
function ChiffresMarques({ lu, recu }: { lu: string, recu: string }) {
  if (lu.length !== recu.length) return <>{lu}</>
  return <>{[...lu].map((c, i) => c === recu[i] ? c : <mark key={i} className="rig-tcw__face-ecart">{c}</mark>)}</>
}

const motsDe = (nom: string) => nom.normalize('NFD').replace(/[̀-ͯ]/g, '').toUpperCase().split(/[^A-Z0-9]+/).filter((m) => m !== '')

/** Un nom voisin : les mots que la commande ne dit pas se voient. */
function MotsMarques({ lu, recu }: { lu: string, recu: string }) {
  const connus = new Set(motsDe(recu))
  return <>{lu.split(/(\s+)/).map((m, i) => m.trim() === '' || motsDe(m).every((x) => connus.has(x)) ? m : <mark key={i} className="rig-tcw__face-ecart">{m}</mark>)}</>
}

export function FaceAFace({ r, geste }: { r: RapprochementCw, geste: Geste }) {
  const f = r.face
  const e = f?.dossier
  const distingue = (cle: string) => e?.distinctions.includes(cle) === true
  const gestion = e ? (e.gestion !== '' ? e.gestion : 'NI') : ''
  const ecarts = !f ? [] : [['n° de gestion', f.lienGestion], ['SIREN', f.lienSiren], ['raison sociale', f.lienRaison]]
    .filter(([, lien]) => lien === 'different' || lien === 'proche').map(([nom]) => nom)
  return (
    <div className={`rig-tcw__face ${e?.retenue ? 'rig-tcw__face--retenue' : ''}`}>
      <div className="rig-tcw__face-tete">
        <Intitule balise="span" className="rig-tcw__face-titre">Commande</Intitule>
        <Intitule balise="span" className="rig-tcw__face-titre">
          <span className="rig-tcw__pastille rig-tcw__pastille--accent">{e?.nonInscrit ? 'NON-INSCRIT' : 'DOSSIER RCS'}</span>
          {e && <span className={`rig-tcw__comp-code ${distingue('gestion') ? 'rig-tcw__distingue' : ''}`}>{gestion}</span>}
          {e?.radie && <span className="rig-tcw__pastille rig-tcw__pastille--radie">RADIÉ</span>}
          {e?.retenue && <span className="rig-tcw__pastille rig-tcw__pastille--retenue">RETENUE</span>}
          {f && <span className={`rig-tcw__niveau rig-tcw__niveau--${f.ressemblance >= 85 ? 'haut' : f.ressemblance >= 60 ? 'moyen' : 'bas'}`}
                      title="Ce dossier face à la commande : le SIREN d'abord, puis le nom">{f.niveau} · {f.ressemblance} %</span>}
        </Intitule>
      </div>

      <Ligne libelle="N° de gestion" recu={r.commandeGestion} mono lien={f?.lienGestion ?? 'absent'} surligne={distingue('gestion')} champ>
        <ChampProbable etiquette={r.debiteur ? 'Dossier du débiteur' : 'Dossier concerné'} valeur={gestion} invite="Chercher un nom, un SIREN, une ville…"
                       options={r.propositions.map((p) => ({
                         cle: p.cle, titre: p.designation, marque: p.marque, indices: p.indices, ressemblance: p.ressemblance,
                         detail: [p.nonInscrit ? `Non-inscrit ${p.gestion}`.trim() : p.gestion || 'NI', p.siren && `SIREN ${p.siren}`, p.adresse].filter(Boolean).join(' · '),
                       }))}
                       choisie={e?.cle} choisir={(cle) => geste('Comparer', cle)}
                       texte={r.texteDossier} chercher={(t) => geste('Proposer', t)}
                       vide={r.texteDossier === '' ? 'Aucun dossier ni non-inscrit du greffe ne ressemble à cette commande. Tapez un nom, un SIREN, un n° de gestion ou une ville.'
                         : `Aucun dossier ni non-inscrit pour « ${r.texteDossier} » dans ce greffe.`} />
      </Ligne>
      <Ligne libelle="SIREN" recu={r.commandeSiren} mono lien={f ? f.lienSiren : r.commandeSiren === '—' ? 'absent' : 'completer'} surligne={distingue('siren')}>
        {e ? <span className="rig-tcw__face-mono">{f.lienSiren === 'proche' ? <ChiffresMarques lu={e.siren} recu={r.commandeSiren} /> : e.siren || '—'}</span>
          : <span className="rig-tcw__discret">{r.commandeSiren === '—' ? '—' : 'inconnu du greffe'}</span>}
      </Ligne>
      <Ligne libelle="Raison sociale" recu={r.commandeRaison} lien={f ? f.lienRaison : r.commandeRaison === '—' ? 'absent' : 'completer'} surligne={distingue('raison')}>
        {e ? <b>{f.lienRaison === 'proche' ? <MotsMarques lu={e.designation} recu={r.commandeRaison} /> : e.designation}</b>
          : <span className="rig-tcw__discret">{r.commandeRaison === '—' ? '—' : 'aucun dossier à ce nom'}</span>}
      </Ligne>
      {f?.procedureCollective && (
        <Ligne libelle="Certificat" recu="Non-faillite" lien="different"><b>Procédure collective ouverte</b></Ligne>
      )}

      {e && (
        <div className="rig-tcw__face-infos">
          {e.lignes.map((l, i) => (
            <Fragment key={i}>
              <span className={`rig-tcw__face-libelle ${l.distingue ? 'rig-tcw__distingue' : ''}`}>{l.nature}</span>
              <span><span className={l.distingue ? 'rig-tcw__distingue' : undefined}>{l.adresse || '—'}</span>{e.lignes.length > 1 && <> · {l.nbInscriptions} ins.</>}</span>
            </Fragment>
          ))}
          <span className="rig-tcw__face-libelle">Inscriptions</span>
          <span><b>{e.nbInscriptions}</b> · {e.type} · {e.nbAdresses} adresse(s)</span>
        </div>
      )}

      {e && (
        <div className={`rig-tcw__ligne-statut rig-tcw__ligne-statut--${f.procedureCollective || f.lienSiren === 'different' ? 'rejet' : ecarts.length === 0 ? 'ok' : 'attente'} rig-tcw__verdict`}>
          {f.procedureCollective ? <b>Une procédure collective y est ouverte : la non-faillite ne peut pas être certifiée.</b> : ecarts.length === 0 ? (
            <>
              <Coche /><span>Aucun écart avec la commande</span>
              {e.distinctions.length > 0 && (
                <span className="rig-tcw__verdict-distinctions">
                  Se distingue par : <b>{e.distinctions.map((d) => NomDistinction[d] ?? d).join(', ')}</b>
                </span>
              )}
            </>
          ) : (
            // Les valeurs se lisent deja face a face : le verdict nomme les lignes, il ne les recopie pas.
            <>
              {f.conseil && <b>{f.conseil}</b>}
              <span className="rig-tcw__verdict-distinctions">Diffère par : <b>{ecarts.join(', ')}</b></span>
            </>
          )}
          {!e.retenue && (
            <button className={`rig-bouton rig-tcw__bouton rig-tcw__retenir ${f.ressemblance >= 60 ? '' : 'rig-tcw__retenir--prudent'}`}
                    onClick={() => geste('Retenir', e.cle)}>Retenir</button>
          )}
        </div>
      )}
    </div>
  )
}

/** Le certificat de non-opposition dont la commande ne coche aucun type : son code produit en propose un (CNO-RC : « Réduction de
 *  capital »). Un code qui ne se delivre pas ici (CNO-IP) n'est jamais « Le plus probable » : le fil se coupe, et la ligne dit pourquoi.
 *  Les cases dessous restent le choix complet. */
export function FaceType({ n, geste }: { n: NonOppositionCw, geste: Geste }) {
  if (!n.produit) return null
  const coches = n.sousTypes.filter((t) => t.coche)
  const probable = n.sousTypes.find((t) => t.valeur === n.typeProbable)
  const lien = probable?.inerte ? 'different' : coches.length === 0 || !probable ? 'absent' : probable.coche ? 'pareil' : 'different'
  const classes = probable ? [probable, ...n.sousTypes.filter((t) => t !== probable)] : n.sousTypes
  return (
    <div className="rig-tcw__face">
      <Ligne libelle="Produit commandé" recu={n.produit} mono lien={lien} champ>
        <ChampProbable etiquette="Type de certificat" valeur={coches.map((t) => t.libelle).join(', ')} invite="Choisir le type…"
                       options={classes.map((t) => ({
                         cle: t.valeur, titre: t.libelle, detail: t.inerte ? 'Relève du processus IP suivi : pas délivré ici.' : '',
                         ...(t.inerte ? { inactive: true } : {}),
                         ...(t === probable ? { marque: t.inerte ? null : 'Le plus probable', indices: [{ texte: `La commande dit ${n.produit}`, sorte: t.inerte ? 'different' : 'pareil' }] } : {}),
                       }))}
                       choisie={coches[0]?.valeur} choisir={(cle) => geste('SousType', { valeur: cle, coche: true })} vide="Aucun type à ce nom." />
      </Ligne>
      {probable?.inerte && (
        <div className="rig-tcw__ligne-statut rig-tcw__ligne-statut--rejet"><b>{probable.libelle}</b> : ce certificat relève du processus IP suivi, il ne se délivre pas ici.</div>
      )}
    </div>
  )
}
