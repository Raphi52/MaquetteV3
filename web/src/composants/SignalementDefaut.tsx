// SIGNALER UN DEFAUT A AMITEL, EN UN GESTE (SOC-022 CA06, T03 ; lot 17 du plan « Reconstruction de RIG — phase 2 »,
// 21/11/2026). Sans origine RIG v2 : l'ancien RIG n'a pas de signalement, un agent appelle l'assistance.
//
// Accès par « Signaler un défaut » sur l'accueil (web/src/accueil/Entete.tsx) ou Ctrl Maj D de partout -- meme dans
// un champ (la touche est dans la fiche « Ancienne touche, nouvelle touche », Pont/EcranCorrespondances.cs). L'echange
// avec Jarvitel (BoiteSignalement en mode dialogue) vit dans sa barre, au-dessus des onglets (BarreJarvitel.tsx).
// La boite montre ce qui part SANS SAISIE -- l'ecran ouvert, le greffe,
// l'agent, la version, l'heure, la derniere erreur suivie (Pont/EcranSignalement.cs) -- et l'agent n'ecrit qu'une phrase.
// Envoyee, elle montre l'identifiant de suivi donne par le serveur (le mecanisme des erreurs, X-Rig-Suivi) ; Amitel le
// retrouve dans l'ecran Supervision. Sans serveur, rien ne part et la boite le dit : aucun identifiant invente.
// Montee une fois par fenetre, par Application.tsx, qui lui donne l'ecran ouvert (onglet, page du dossier ou accueil).

import { useCallback, useEffect, useRef, useState } from 'react'
import type { MouseEvent } from 'react'
import { appeler } from '../pont'
import { ecouterEchapDabord } from '../plan/clavier'
import { FilJarvitel } from './FilJarvitel'

export interface ContexteSignalement {
  mode: 'serveur' | 'demo'
  ecran: string
  codeEcran: string | null
  codeGreffe: string | null
  greffe: string | null
  agent: string
  version: string
  heure: string
  derniereErreur: string | null
  jarvitel?: boolean
}

export interface ResultatSignalement {
  envoye: boolean
  suivi: string | null
  message: string
  contexte: ContexteSignalement
}

/** L'ecran d'ou l'agent signale : son nom tel qu'il le voit, et son code dans la V3 (null pour l'accueil). */
export interface EcranOuvert {
  nom: string
  code: string | null
}

/** Événement du drapeau « Signaler un défaut » de l'accueil. */
export const EVENEMENT_SIGNALER = 'rig-signaler-defaut'

/** La plus longue phrase que le serveur accepte (RoutesSupervision.PhraseAuPlus). */
export const PHRASE_AU_PLUS = 1000

/** Le drapeau ouvre le formulaire sur l'écran ouvert ; Jarvitel a sa propre barre (BarreJarvitel.tsx). */
export function demanderSignalement(cible: EventTarget = window): void {
  cible.dispatchEvent(new CustomEvent(EVENEMENT_SIGNALER))
}

/** Ctrl Maj D (« Ctrl Maj D » de la fiche des touches) : de partout, meme dans un champ ; une touche tenue ne rouvre pas. */
export function estToucheSignalement(e: Pick<KeyboardEvent, 'ctrlKey' | 'metaKey' | 'shiftKey' | 'altKey' | 'key' | 'repeat'>): boolean {
  return (e.ctrlKey || e.metaKey) && e.shiftKey && !e.altKey && !e.repeat && e.key.toLowerCase() === 'd'
}

function retenir(e: MouseEvent): void { e.stopPropagation() }

const Ligne = { display: 'grid', gridTemplateColumns: '120px minmax(0, 1fr)', gap: 'var(--rig-esp-2)', margin: 0 } as const
const Libelle = { color: 'var(--rig-texte-3)', fontSize: 'var(--rig-fs-dense)' } as const
const Valeur = { overflow: 'hidden', textOverflow: 'ellipsis', whiteSpace: 'nowrap' } as const
const Aide = { margin: 0, fontSize: 'var(--rig-fs-dense)', color: 'var(--rig-texte-2)' } as const
const Suivi = { fontFamily: 'var(--rig-font-mono)', fontSize: '22px', fontWeight: 700, letterSpacing: '2px' } as const

export interface ProprietesBoiteSignalement {
  ecran: EcranOuvert
  /** L'échange avec Jarvitel (sa barre) plutôt que le formulaire direct. */
  dialogue: boolean
  /** La phrase validée par Entrée dans la barre de Jarvitel : elle ouvre l'échange. */
  premier?: string
  fermer: () => void
}

export function SignalementDefaut({ ecran }: { ecran: EcranOuvert }) {
  const [boite, setBoite] = useState<EcranOuvert | null>(null)
  const ecranCourant = useRef(ecran)
  ecranCourant.current = ecran

  const ouvrir = useCallback(() => setBoite(actuel => actuel ?? ecranCourant.current), [])
  const fermer = useCallback(() => setBoite(null), [])

  useEffect(() => {
    const surTouche = (e: KeyboardEvent) => {
      if (e.defaultPrevented || !estToucheSignalement(e)) return
      e.preventDefault()
      ouvrir()
    }
    window.addEventListener(EVENEMENT_SIGNALER, ouvrir)
    window.addEventListener('keydown', surTouche)
    return () => {
      window.removeEventListener(EVENEMENT_SIGNALER, ouvrir)
      window.removeEventListener('keydown', surTouche)
    }
  }, [ouvrir])

  // Echap ferme la boite seule : l'ecran ou l'affaire dessous restent ouverts.
  const ouverte = boite !== null
  useEffect(() => (ouverte ? ecouterEchapDabord(fermer) : undefined), [ouverte, fermer])

  if (!boite) return null
  return (
    <div className="rig-voile rig-voile--haut" onClick={fermer}>
      <div className="rig-impression rig-impression--large" role="dialog" aria-modal="true"
           aria-label="Signaler un défaut" onClick={retenir}
           style={{ maxHeight: '94vh', overflowY: 'auto', gridTemplateColumns: 'minmax(0, 1fr)' }}>
        <BoiteSignalement ecran={boite} dialogue={false} fermer={fermer} />
      </div>
    </div>
  )
}

export function BoiteSignalement({ ecran, dialogue, premier = '', fermer }: ProprietesBoiteSignalement) {
  const [contexte, setContexte] = useState<ContexteSignalement | 'erreur' | null>(null)
  const [essai, setEssai] = useState(0)
  useEffect(() => {
    let active = true
    void appeler<ContexteSignalement>('EcranSignalement.Preparer', ecran.nom, ecran.code).then(
      c => { if (active) setContexte(c) },
      () => { if (active) setContexte('erreur') },
    )
    return () => { active = false }
  }, [ecran, essai])

  // null à l'ouverture seulement. Un formulaire explicitement ouvert reste ouvert même vide.
  const [brouillon, setPhrase] = useState<string | null>(null)
  const phrase = brouillon ?? ''
  const [resultat, setResultat] = useState<ResultatSignalement | null>(null)
  const [occupe, setOccupe] = useState(false)
  const envoyerPhrase = async (texte: string, c: ContexteSignalement) => {
    setOccupe(true)
    try {
      setResultat(await appeler<ResultatSignalement>('EcranSignalement.Envoyer', { phrase: texte, ecran: c.ecran, codeEcran: c.codeEcran }))
    } finally { setOccupe(false) }
  }
  // La phrase validée par Entrée dans la barre part dès que le pilote Jarvitel est connu, une seule fois.
  // Hors pilote, elle devient le premier message de l'aide locale : rien ne part chez Amitel sans relecture.
  const aEnvoyer = useRef(dialogue ? premier.trim() : '')
  useEffect(() => {
    if (contexte === null || contexte === 'erreur' || !aEnvoyer.current) return
    if (contexte.mode !== 'serveur' || contexte.jarvitel !== true) return
    const texte = aEnvoyer.current
    aEnvoyer.current = ''
    setPhrase(texte)
    void envoyerPhrase(texte, contexte)
  }, [contexte])
  if (contexte === null || contexte === 'erreur') {
    return <>
      <strong>{dialogue ? 'Jarvitel' : 'Signaler un défaut'}</strong>
      {contexte === null ? <span role="status">Ouverture…</span>
        : <span role="alert">Impossible de lire les informations de cet écran.</span>}
      <div className="rig-impression__pied">
        {contexte === 'erreur' && <button className="rig-bouton" onClick={() => {
          setContexte(null)
          setEssai(n => n + 1)
        }}>Réessayer</button>}
        <button className="rig-bouton" onClick={fermer}>Fermer</button>
      </div>
    </>
  }
  const c = resultat?.contexte ?? contexte
  const pilote = c.mode === 'serveur' && c.jarvitel === true
  const messageJarvitel = dialogue && pilote
  const aideLocale = dialogue && !pilote && brouillon === null
  const sansEnvoi = dialogue && c.mode === 'demo'
  const envoyer = () => envoyerPhrase(phrase, c)
  const part: [string, string][] = [
    ['Écran', c.ecran],
    ['Greffe', c.greffe ?? 'aucun greffe ouvert'],
    ['Agent', c.agent],
    ['Version', c.version],
    ['Heure', c.heure],
    ['Dernière erreur', c.derniereErreur ?? 'aucune dans cette session'],
  ]

  const informations = (
    <div aria-label={sansEnvoi ? 'Contexte du brouillon' : 'Ce qui part avec votre phrase'} style={{ display: 'grid', gap: '2px' }}>
      {part.map(([libelle, valeur]) => (
        <p key={libelle} style={Ligne}>
          <span style={Libelle}>{libelle}</span>
          <span style={Valeur} title={valeur} className={libelle === 'Dernière erreur' && c.derniereErreur ? 'rig-table__mono' : undefined}>{valeur}</span>
        </p>
      ))}
    </div>
  )

  const signalement = (
    <>
        {messageJarvitel && !resultat?.envoye ? <>
          <QuestionInitiale ecran={c.ecran} />
          <details>
            <summary style={{ ...Aide, cursor: 'pointer' }}>Informations jointes au message</summary>
            {informations}
          </details>
        </> : informations}

        {resultat?.envoye ? (
          <>
            <p style={{ margin: 0 }} role="status">
              <span className="rig-etat rig-etat--ok">Défaut signalé</span>
            </p>
            <p style={{ margin: 0 }}>
              <span style={Libelle}>{'Identifiant de suivi '}</span>
              <span style={Suivi} aria-label="Identifiant de suivi">{resultat.suivi}</span>
            </p>
            <p style={Aide}>{resultat.message}</p>
            <div className="rig-impression__pied">
              <button className="rig-bouton rig-bouton--fort" onClick={fermer}>Fermer</button>
            </div>
          </>
        ) : (
          <>
            <label className="rig-saisie-champ">
              <span className="rig-saisie-champ__libelle">{messageJarvitel ? 'Message à Jarvitel' : 'Ce que vous avez constaté, en une phrase'}</span>
              <textarea className="rig-saisie-champ__saisie" rows={3} maxLength={PHRASE_AU_PLUS} value={phrase} autoFocus
                        placeholder={messageJarvitel ? 'Décrivez le problème…' : undefined}
                        onChange={(e) => setPhrase(e.target.value)} />
            </label>
            {c.mode === 'demo' && (
              <p style={Aide}>
                <span className="rig-etat rig-etat--attente">Démonstration</span>
                {' '}Sans serveur de RIG, le défaut ne part pas chez Amitel.
              </p>
            )}
            {resultat && !resultat.envoye && (
              <p style={Aide} role="alert">
                <span className="rig-etat rig-etat--alerte">Pas envoyé</span>{' '}{resultat.message}
              </p>
            )}
            <div className="rig-impression__pied">
              {!sansEnvoi && <button className="rig-bouton rig-bouton--fort" disabled={occupe || phrase.trim().length === 0}
                                     onClick={() => void envoyer()}>{messageJarvitel ? 'Envoyer à Jarvitel' : 'Envoyer à Amitel'}</button>}
              <button className="rig-bouton" onClick={fermer}>{sansEnvoi ? 'Fermer' : 'Annuler'}</button>
            </div>
          </>
        )}
    </>
  )

  if (aideLocale) return <AideLocale contexte={c} premier={premier} preparer={setPhrase} fermer={fermer} />
  return (
    <>
      {!messageJarvitel && <div className="rig-kicker">{sansEnvoi ? 'Jarvitel · Brouillon local' : 'Signaler un défaut à Amitel'}</div>}
      {pilote
        ? <FilJarvitel key={resultat?.suivi} recu={resultat?.suivi ?? null} fermer={fermer} saisie={brouillon !== null} occupe={occupe}
                       nouveau={() => { setResultat(null); setPhrase('') }} limite={PHRASE_AU_PLUS}>
            {signalement}
          </FilJarvitel>
        : signalement}
    </>
  )
}

function QuestionInitiale({ ecran }: { ecran: string }) {
  return <div>Que se passe-t-il sur l’écran <b>« {ecran} »</b> ?</div>
}

/** Hors pilote, l'échange reste dans la fenêtre. Seul le formulaire relu peut partir chez Amitel. */
function AideLocale({ contexte, premier, preparer, fermer }: {
  contexte: ContexteSignalement, premier: string, preparer: (phrase: string) => void, fermer: () => void
}) {
  // La phrase de la barre est le premier message ; trop longue pour laisser place à une précision, elle reste à relire.
  const depart = premier.trim()
  const court = depart.length < PHRASE_AU_PLUS - 1
  const [constat, setConstat] = useState(court ? depart : '')
  const [texte, setTexte] = useState(court ? '' : depart)
  const saisie = useRef<HTMLTextAreaElement>(null)
  const restant = PHRASE_AU_PLUS - constat.length - 1
  const avancer = () => {
    const phrase = texte.trim()
    if (constat) {
      preparer(phrase ? constat + '\n' + phrase : constat)
    } else if (phrase) {
      if (phrase.length >= PHRASE_AU_PLUS - 1) return preparer(phrase)
      setConstat(phrase)
      setTexte('')
      saisie.current?.focus()
    }
  }
  return (
    <>
      <div style={{ display: 'flex', alignItems: 'baseline', gap: 'var(--rig-esp-2)' }}>
        <strong style={{ fontSize: '1.2em' }}>Jarvitel</strong>
        <span className="rig-kicker">Aide locale</span>
      </div>
      <div role="log" aria-label="Échange avec Jarvitel" style={{ display: 'grid', gap: 'var(--rig-esp-3)', overflowWrap: 'anywhere' }}>
        <QuestionInitiale ecran={contexte.ecran} />
        {constat && <>
          <div style={{ justifySelf: 'end', maxWidth: '90%', whiteSpace: 'pre-wrap', padding: 'var(--rig-esp-3)',
                        borderRadius: 'var(--rig-radius-sm)', background: 'var(--rig-fond-2)' }}>{constat}</div>
          <div>Quelle action a déclenché le problème ?</div>
        </>}
      </div>
      <textarea className="rig-saisie-champ__saisie" rows={3} ref={saisie} value={texte} autoFocus
                aria-label="Message à Jarvitel" maxLength={constat ? restant : PHRASE_AU_PLUS}
                placeholder={constat ? 'Précision facultative…' : 'Décrivez le problème…'}
                onChange={e => setTexte(e.target.value)}
                onKeyDown={e => {
                  if (e.key !== 'Enter' || e.shiftKey || e.nativeEvent.isComposing) return
                  e.preventDefault()
                  if (!e.repeat) avancer()
                }} />
      <p style={Aide}>{contexte.mode === 'serveur'
        ? 'Traitement automatique désactivé. Vous pourrez relire le message avant l’envoi à Amitel.'
        : 'Mode démonstration. Votre échange reste dans cette fenêtre, sans envoi à Amitel.'}</p>
      <div className="rig-impression__pied">
        <button className="rig-bouton rig-bouton--fort" disabled={!constat && !texte.trim()} onClick={avancer}>
          {constat ? 'Préparer le signalement' : 'Continuer'}
        </button>
        <button className="rig-bouton" onClick={fermer}>Fermer</button>
      </div>
    </>
  )
}
