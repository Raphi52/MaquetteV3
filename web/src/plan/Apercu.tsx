// ZONE 3 de la visionneuse : LE DOCUMENT (Components/Pages/Home.razor, portee
// au lot 2 du plan « finir le passage a React », 19/11/2026). « Detacher »
// sort la piece dans une fenetre a part (FenetreDocument), posable sur un
// autre ecran ; PLUSIEURS documents peuvent l'etre en meme temps, un rappel
// liste les fenetres ouvertes.

import { Fragment, useState } from 'react'
import { useBrouillon, useRepere } from '../brouillons'
import { ApercuKbis } from '../composants/ApercuKbis'
import { AvisGreffe } from '../composants/AvisGreffe'
import { ExtraitNational } from '../composants/ExtraitNational'
import type { ApercuColonneVue, GestePlan } from './types'
import { Intitule } from '../composants/Vignette'

export interface PieceApercue {
  commande: number
  maquette: string
  titre: string
  controle: boolean
  vue: { version: string | null; html: string | null; textes: string[] | null; refus: string | null }
}

/** Avant validation, seule la pièce de cette commande peut être corrigée. Aucun accès aux sorties du dossier. */
export function ApercuCommande({ piece, plan }: { piece: PieceApercue; plan: GestePlan }) {
  const { commande, maquette, titre, vue, controle } = piece
  // Les seuls textes changes, avec celui qu'ils remplacaient : ils se reposent sur la piece relue.
  const [corrections, corriger] = useBrouillon<Record<string, { avant: string; apres: string }>>(`pièce ${commande} ${maquette}`, {})
  const [ouverte, ouvrir] = useRepere(`pièce ${commande} ${maquette} ouverte`, false)
  const lus = vue.textes
  const brouillon = lus && (ouverte || Object.keys(corrections).length > 0) ? lus.map((t, i) => corrections[i]?.apres ?? t) : null
  const changes = lus?.flatMap((t, i) => (corrections[i] && corrections[i].avant !== t ? [i + 1] : [])) ?? []
  const finir = () => { corriger({}); ouvrir(false) }
  const modifier = (i: number, apres: string) => corriger(({ [i]: ancienne, ...autres }) => {
    const avant = ancienne?.avant ?? lus![i]!
    return apres === lus![i] ? autres : { ...autres, [i]: { avant, apres } }
  })
  const agir = (nom: string) => plan(nom, { commande, maquette })
  const securite = `<meta http-equiv="Content-Security-Policy" content="default-src 'none'; img-src data:; style-src 'unsafe-inline'; base-uri 'none'; form-action 'none'">`
  return (
    <section className="rig-tcw__panneau rig-panneau" aria-label={titre}>
      <div className="rig-tcw__panneau-haut">
        <div className="rig-tcw__panneau-tete">
          <button type="button" className="rig-tcw__doc" onClick={() => { finir(); agir('editionFermer') }}>{brouillon || controle ? 'Annuler' : 'Retour à la commande'}</button>
          <span className="rig-tcw__espace" />
          {brouillon ? <button className="rig-bouton rig-bouton--fort" disabled={brouillon.some(t => !t.trim())}
            onClick={() => { finir(); plan('editionControler', { commande, maquette, version: vue.version, textes: brouillon }) }}>Contrôler le résultat</button>
            : lus && <button className="rig-bouton" onClick={() => ouvrir(true)}>Éditer</button>}
          {controle && !brouillon && <button className="rig-bouton rig-bouton--fort" onClick={() => agir('editionConserver')}>Conserver la correction</button>}
        </div>
        <div className="rig-tcw__titre">{titre}</div>
        <div className="rig-guide__source">{brouillon ? 'Correction de cette pièce uniquement' : controle ? 'Aperçu corrigé' : 'Aperçu avant validation'}</div>
      </div>
      {changes.length > 0 && <div role="alert" className="rig-tcw__detail">La pièce a changé depuis votre saisie (texte {changes.join(', ')}) : relisez-la avant de la contrôler.</div>}
      {vue.refus && <div role="alert" className="rig-tcw__detail">{vue.refus}</div>}
      {vue.html && <div style={{ display: 'flex', flex: 1, minHeight: 0, gap: 12 }}>
        {brouillon && <div style={{ width: '42%', overflow: 'auto', padding: 8 }}>
          {brouillon.map((t, i) => <label key={i} style={{ display: 'block', marginBottom: 8 }}>Texte {i + 1}
            <textarea className="rig-champ" style={{ width: '100%', minHeight: '6em', resize: 'vertical' }}
              value={t} onChange={ev => modifier(i, ev.target.value)} />
          </label>)}
        </div>}
        <iframe title={titre} sandbox="" referrerPolicy="no-referrer" style={{ flex: 1, minWidth: 0, border: 0, background: 'Canvas', colorScheme: 'light' }}
          srcDoc={securite + vue.html} />
      </div>}
    </section>
  )
}

/** Un geste grisé le dit dans son info-bulle, à la place de son nom. */
const geste = (nom: string, refus: string | null | undefined) => ({ title: refus ?? nom, disabled: !!refus })

export function Apercu({ colonne, plan }: { colonne: ApercuColonneVue, plan: GestePlan }) {
  const [feuilles, compter] = useState(0)   // celles de l'extrait d'un vrai dossier, connues une fois dessine
  const a = colonne.apercu?.kbis?.national ? { ...colonne.apercu, pages: feuilles } : colonne.apercu
  const refus = a?.refus
  return (
    <div className="rig-vged__guide rig-vged__apercu rig-panneau">
      {colonne.detachees > 0 && (
        <div className="rig-guide__entete rig-vged__detachees">
          <div>
            <Intitule className="rig-kicker">Documents sortis</Intitule>{' '}
            <div className="rig-guide__source">{colonne.detachees}{' fenêtre(s) ouverte(s) — chacune revient toujours à la même place.'}</div>
          </div>{' '}
          <button className="rig-bouton" onClick={() => plan('rattacher')}>Tout rattacher</button>
        </div>
      )}
      {a && (
        <div className="rig-apercu">
          <div className="rig-apercu__entete">
            <div>
              {/* Une pièce du greffe dont la base n'a pas compté les pages n'en annonce pas zéro. */}
              <Intitule sujet="Document" className="rig-kicker">{a.extension}{a.pages > 0 && <>{' · '}{a.pages}{' page(s)'}</>}{a.date && <>{' · '}{a.date}</>}</Intitule>{' '}
              <div className="rig-apercu__titre" title={a.libelle}>{a.libelle}</div>
              {a.origine && <div className="rig-guide__source">{a.origine}</div>}
            </div>{' '}
            <div className="rig-apercu__actions">
              {/* Icones + info-bulle (demande du 15/09/2026 : les libelles en
                  toutes lettres etaient juges laids). */}
              <button className="rig-bouton rig-bouton--icone rig-bouton--fort" {...geste('Imprimer', refus?.imprimer)} aria-label="Imprimer" onClick={() => plan('imprimer')}>
                <svg viewBox="0 0 24 24" aria-hidden="true"><path d="M7 9V3h10v6"></path><rect x="3" y="9" width="18" height="8" rx="2"></rect><rect x="7" y="14" width="10" height="7"></rect></svg>
              </button>{' '}
              {/* Un courrier ecrit pour l'affaire n'a aucun formulaire a ouvrir : pas de « Editer ». */}
              {a.editable && (
                <>
                  <button className="rig-bouton rig-bouton--icone" title="Éditer" aria-label="Éditer" onClick={() => plan('editer')}>
                    <svg viewBox="0 0 24 24" aria-hidden="true"><path d="M4 20h4L19 9l-4-4L4 16z"></path><path d="M13.5 6.5l4 4"></path></svg>
                  </button>{' '}
                </>
              )}
              <button className="rig-bouton rig-bouton--icone" {...geste('Détacher dans une fenêtre', refus?.detacher)} aria-label="Détacher" onClick={() => plan('detacher')}>
                <svg viewBox="0 0 24 24" aria-hidden="true"><path d="M14 4h6v6"></path><path d="M20 4l-9 9"></path><path d="M18 14v5a1 1 0 01-1 1H5a1 1 0 01-1-1V7a1 1 0 011-1h5"></path></svg>
              </button>{' '}
              <button className="rig-bouton rig-bouton--icone" {...geste('Sauvegarder', refus?.sauvegarder)} aria-label="Sauvegarder" onClick={() => plan('sauvegarder')}>
                <svg viewBox="0 0 24 24" aria-hidden="true"><path d="M5 3h11l4 4v13a1 1 0 01-1 1H5a1 1 0 01-1-1V4a1 1 0 011-1z"></path><path d="M8 3v5h7V3"></path><rect x="7" y="13" width="10" height="8"></rect></svg>
              </button>{' '}
              <button className="rig-bouton rig-bouton--icone" {...geste('Envoyer par mail', refus?.envoiMail)} aria-label="Envoyer par mail" onClick={() => plan('envoiMail')}>
                <svg viewBox="0 0 24 24" aria-hidden="true"><path d="M21 3L10 14"></path><path d="M21 3l-7 18-4-7-7-4z"></path></svg>
              </button>{' '}
              <button className="rig-bouton rig-bouton--icone rig-bouton--plat" title="Fermer l'aperçu" aria-label="Fermer" onClick={() => plan('fermerApercu')}>
                <svg viewBox="0 0 24 24" aria-hidden="true"><path d="M6 6l12 12"></path><path d="M18 6L6 18"></path></svg>
              </button>
            </div>
          </div>
          {a.message.length > 0 && <div className="rig-apercu__message">{a.message}</div>}
          <div className={'rig-apercu__pages ' + (a.pdf ? 'rig-apercu__pages--pdf' : '')}>
            {a.document && <AvisGreffe avis={a.document} agir={() => plan('documentOuvrir')} />}
            {a.pdf
              // La cle force un nouveau chargement : le lecteur PDF ne suit pas un simple
              // changement de #page sur un cadre deja ouvert.
              ? <iframe key={a.fichier + '#' + a.page} className="rig-apercu__pdf" src={a.fichier + '#page=' + a.page + '&view=FitH'} title={a.libelle}></iframe>
              : a.kbis?.national
                ? <ExtraitNational vue={a.kbis} national={a.kbis.national} compter={compter} />
              : a.kbis
                ? (
                  <div className="rig-apercu__feuille rig-apercu__feuille--kbis">
                    <ApercuKbis vue={a.kbis} />
                  </div>
                )
                : a.feuilles.map((f) => (
                  <div key={f.numero} className="rig-apercu__feuille">
                    {/* Valeurs du formulaire, relues a chaque frappe (EcrireEnDirect). */}
                    {f.valeurs && (
                      <dl className="rig-apercu__saisie">
                        {f.valeurs.map((v, i) => <Fragment key={i}><dt>{v.libelle}</dt><dd>{v.valeur}</dd></Fragment>)}
                      </dl>
                    )}
                    <div className="rig-apercu__feuille-texte">{f.texte}</div>{' '}
                    <div className="rig-apercu__folio">{f.numero}{' / '}{f.total}</div>
                  </div>
                ))}
          </div>
        </div>
      )}
    </div>
  )
}
