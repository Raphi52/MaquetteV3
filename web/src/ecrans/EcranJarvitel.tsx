// LE CARNET JARVITEL, dans sa propre fenetre (Pont/EcranJarvitel.cs en est la racine) : les demandes faites a Jarvitel et ou elles en sont.
// Sans origine RIG v2 : ce geste est ne dans la V3.

import { useCallback, useEffect, useLayoutEffect, useRef, useState } from 'react'
import { SaisieCourante, useBrouillon, useRepere } from '../brouillons'
import { ThemeRig, type ApparenceRig } from '../composants/ThemeRig'
import { appeler } from '../pont'
import { useSaisieAPart } from '../saisieAPart'
import { DepotSaisies } from '../saisies'
import { AvisDeChangement } from './guichet/saisie'
import { DemandesJarvitel, IconeCarnet } from './DemandesJarvitel'
import { fil as filDe, statut, type GesteCarnet, type VueCarnet } from './carnet/modele'
// La fenêtre charge uniquement rig-iles.js. Embarquer la feuille de cette racine dans le module.
import styles from './Jarvitel.css?inline'
import { Bloc } from '../composants/Mosaique'
import { Intitule } from '../composants/Vignette'

const etats = {
  Attente: 'À traiter', Analyse: 'Analyse en cours', Correction: 'Correction en cours', Tests: 'Tests en cours',
  ADecider: 'Décision en attente', LivreVerifie: 'Livré et vérifié', Echec: 'Échec',
  RetourArriere: 'Version restaurée', Refuse: 'Intervention refusée',
}
const actions = {
  Repondre: ['Répondre', 'La réponse interne permettra de reprendre le travail.', 'Enregistrer et reprendre', 'Réponse'],
  Trancher: ['Trancher', 'Le choix sera conservé dans le carnet et le travail reprendra.', 'Enregistrer et reprendre', 'Décision'],
  Refuser: ['Refuser', 'L’intervention sera close sans reprise. Le motif reste interne.', 'Confirmer le refus', 'Refus'],
  Preciser: ['Demander une précision', 'Seule cette question sera visible par le déclarant. La décision restera en attente.', 'Envoyer la question', 'Question au déclarant'],
} as const
type Action = keyof typeof actions
interface Bilan {
  pilote: string, version: string, servie: string | null, preuve: string
  commandes: { commande: string, code: number, empreinte: string }[]
}
interface Trace {
  instant: string, revision: number, etat: keyof typeof etats, auteur: string, motif: string, action: Action | null
  conseil: { options: { choix: string, consequence: string }[], recommandation: string | null } | null
  livraison: Bilan | null
}
interface Intervention {
  suivi: string, revision: number, greffe: string | null, origine: 'Signalement' | 'Detection'
  etat: keyof typeof etats, carnet: Trace[]
  messages: { instant: string, source: 'Declarant' | 'Jarvitel', texte: string }[]
}
interface Vue {
  /** absent : application normale, sans pilote local (Pont/EcranJarvitel.cs) — seules les demandes du chat se montrent. */
  mode: 'serveur' | 'absent' | 'erreur' | 'refus' | 'conflit', message: string | null, interventions: Intervention[]
}
/** Les vues du carnet : celles du pilote local, puis les demandes du chat (Pont/CarnetJarvitel.cs), seules hors pilote. */
const onglets = ['interventions', 'decisions', 'chat'] as const
type Onglet = typeof onglets[number]
/** Tant qu'une correction est en cours, le carnet relit git tout seul. */
const RELECTURE = 30_000
interface Props extends ApparenceRig { limite: number, distant?: boolean, fenetre: (geste: string) => unknown }
const format = new Intl.DateTimeFormat('fr-FR', { dateStyle: 'short', timeStyle: 'medium' })
function DateHeure({ instant }: { instant: string }) {
  return <time dateTime={instant}>{format.format(new Date(instant))}</time>
}
function origine(d: Intervention) {
  return (d.origine === 'Detection' ? 'Détection automatique' : 'Signalement') + (d.greffe ? ' · ' + d.greffe : '')
}
function declaration(d: Intervention) {
  return d.messages.find(m => m.source === 'Declarant')
}
function titre(d: Intervention) {
  return declaration(d)?.texte ?? d.carnet[0]?.motif ?? d.suivi
}
function Statut({ etat }: Pick<Intervention, 'etat'>) {
  const couleur = etat === 'LivreVerifie' ? 'ok' :
    ['ADecider', 'Echec', 'RetourArriere', 'Refuse'].includes(etat) ? 'alerte' : 'attente'
  return <span className={'rig-etat rig-etat--' + couleur}>{etats[etat]}</span>
}

// Codes de Jouer (Verification/Preuves.cs) et de la lecture HTTP (LivraisonLocale.cs).
function resultat({ commande, code }: Bilan['commandes'][number]) {
  if (commande.startsWith('GET ')) return code === 200 ? 'Page reçue' : 'Lecture en échec'
  if (commande.startsWith('node ')) {
    if (code === 10) return commande.endsWith(', base)') ? 'Défaut reproduit' : 'Défaut persistant'
    if (code === 11) return 'Régression détectée'
    if (code === 0 && commande.endsWith(', instance)')) return 'Export vérifié sur l’instance'
    if (code === 0 && commande.endsWith(', proposition)')) return 'Proposition testée'
  }
  return code === 0 ? 'Contrôle réussi' : 'Contrôle en échec'
}

function Controles({ bilan }: { bilan: Bilan }) {
  return <div className="jv-controles">
    <strong>Pilote local · {bilan.pilote.slice(0, 12)}</strong>
    <div>Version servie · <code>{bilan.servie?.slice(0, 12) ?? 'Non confirmée'}</code></div>
    <details>
      <summary>Contrôles et reçu ({bilan.commandes.length})</summary>
      <dl>
        <dt>Pilote local</dt><dd>{bilan.pilote}</dd>
        <dt>Version candidate</dt><dd>{bilan.version}</dd>
        <dt>Version servie</dt><dd>{bilan.servie ?? 'Non confirmée'}</dd>
        <dt>Reçu</dt><dd>{bilan.preuve}</dd>
      </dl>
      {bilan.commandes.map((c, i) => <div key={i} className="jv-mesure">
        <b>{resultat(c)}</b> · <span>Code {c.code}</span> · {c.commande}
        <small>{c.empreinte}</small>
      </div>)}
    </details>
  </div>
}

function Propositions({ conseil, retenir }: Pick<Trace, 'conseil'> & { retenir?: (choix: string) => void }) {
  if (!conseil) return null
  return <>
    <dl className="jv-propositions">{conseil.options.map((o, i) =>
      <div key={i}><dt>{retenir
        ? <button className="jv-choix" type="button" onClick={() => retenir(o.choix)}>{o.choix}</button>
        : o.choix}</dt><dd>{o.consequence}</dd></div>)}</dl>
    {conseil.recommandation && <p><b>Recommandation</b> · <span>{conseil.recommandation}</span></p>}
  </>
}

function Historique({ dossier, reduit = false }: { dossier: Intervention, reduit?: boolean }) {
  const liste = <ol className="jv-historique">{dossier.carnet.map((t, i) =>
      <li key={i}>
        <div className="jv-ligne"><strong>{t.action ? actions[t.action][3] : etats[t.etat]}</strong>
          <span>{t.auteur} · Rév. {t.revision}</span><DateHeure instant={t.instant} /></div>
        <p>{t.motif}</p>
        {!reduit && <Propositions conseil={t.conseil} />}
        {t.livraison && <Controles bilan={t.livraison} />}
      </li>)}</ol>
  return reduit ? <section>{liste}</section> : <Bloc titre="Historique des interventions" teinte="cyan" large>{liste}</Bloc>
}

function Contexte({ dossier: d }: { dossier: Intervention }) {
  const premier = declaration(d)
  if (!premier) return <p className="jv-objet">{titre(d)}</p>
  if (d.messages.length === 1) return <p className="jv-objet">{premier.texte}</p>
  return <Bloc titre="Échange avec le déclarant" teinte="bleu">
    {d.messages.map((m, i) => <p key={i}>
      <b>{m.source === 'Declarant' ? 'Déclarant' : 'Jarvitel'}</b> · <DateHeure instant={m.instant} />{'\n'}{m.texte}
    </p>)}
  </Bloc>
}

/** Une decision commencee sur un suivi : le texte de chaque geste, et la revision que l'agent lisait. */
interface DecisionCommencee { revision: number, textes: Partial<Record<Action, string>> }

interface Saisie {
  dossier: Intervention, limite: number, bloque: boolean
  commencee: DecisionCommencee | undefined, garder: (decision: DecisionCommencee | null) => void
  envoyer: (action: Action, texte: string) => void
}

function Arbitrer({ dossier: d, limite, bloque, commencee, garder, envoyer }: Saisie) {
  // Seule l'entrée dans ADecider porte le motif. Rattachements et compléments prolongent cet état.
  const blocage = d.carnet.filter((t, i) => t.etat === 'ADecider' && d.carnet[i - 1]?.etat !== 'ADecider').at(-1)
  const [action, choisir] = useRepere<Action>('geste ' + d.suivi, 'Repondre')
  const brouillons = commencee?.textes ?? {}
  const noter = (textes: DecisionCommencee['textes']) => {
    const remplis = Object.fromEntries(Object.entries(textes).filter(([, t]) => t !== ''))
    garder(Object.keys(remplis).length ? { revision: commencee?.revision ?? d.revision, textes: remplis } : null)
  }
  // Le suivi a avance depuis (un complement, un autre agent) : l'agent relit avant de decider.
  const aRelire = commencee !== undefined && commencee.revision !== d.revision
  const saisie = useRef<HTMLTextAreaElement>(null)
  const texte = brouillons[action] ?? ''
  const publicVisible = action === 'Preciser'
  const interdit = bloque || aRelire || !texte.trim() || texte.length > limite
  return <>
    {blocage && <Bloc titre="Pourquoi le travail est suspendu" sujet="Motif" teinte="orange">
      <p>{blocage.motif}</p>
      {bloque || brouillons.Trancher ? <Propositions conseil={blocage.conseil} /> :
        <Propositions conseil={blocage.conseil} retenir={choix => {
          choisir('Trancher')
          noter({ ...brouillons, Trancher: choix })
          saisie.current?.focus()
        }} />}
    </Bloc>}
    {aRelire && <AvisDeChangement texte={`Ce suivi est passé à la révision ${d.revision} depuis votre saisie (révision ${commencee.revision}).`}
      verifier={() => garder({ ...commencee, revision: d.revision })} />}
    <Bloc titre="Décision d’exploitation" teinte="vert"><form onSubmit={e => { e.preventDefault(); if (!interdit) envoyer(action, texte) }}>
      <fieldset disabled={bloque} aria-label="Décision d’exploitation">
        <div className="jv-ligne">{(Object.keys(actions) as Action[]).map(a =>
          (a !== 'Preciser' || declaration(d)) &&
          <label key={a}><input type="radio" name="action" value={a} checked={a === action}
            onChange={() => choisir(a)} />{actions[a][0]}</label>)}</div>
        <p id="jv-suite">{actions[action][1]}</p>
        <label htmlFor="jv-texte">{publicVisible ? 'Question visible par le déclarant' : 'Formulation interne · Amitel uniquement'}</label>
        <textarea ref={saisie} id="jv-texte" aria-describedby="jv-suite" className="rig-saisie-champ__saisie" rows={3}
          required maxLength={limite} value={texte} onChange={e => noter({ ...brouillons, [action]: e.target.value })}
          onKeyDown={e => {
            if (e.ctrlKey && e.key === 'Enter' && !e.nativeEvent.isComposing) {
              e.preventDefault()
              if (!e.repeat && !interdit) e.currentTarget.form?.requestSubmit()
            }
          }} />
        <div className="jv-ligne">
          <span>{texte.length} / {limite}</span>
          <button type="submit" className="rig-bouton rig-bouton--fort" disabled={interdit}
                  aria-keyshortcuts="Control+Enter">{actions[action][2]}</button>
          <kbd>Ctrl Entrée</kbd>
        </div>
      </fieldset>
    </form></Bloc>
    <details><summary>Historique des interventions ({d.carnet.length})</summary><Historique dossier={d} reduit /></details>
  </>
}

/** Les decisions et les motifs commences survivent a la fermeture (plan-faba250a, lot 9). La fenetre s'affiche sans attendre leur lecture. */
export function EcranJarvitel(props: Props) {
  const [depot, poser] = useState<DepotSaisies | null>(null)
  useEffect(() => {
    let vivant = true
    void DepotSaisies.ouvrir().then(d => { if (vivant) poser(d) })
    return () => { vivant = false }
  }, [])
  return <SaisieCourante.Provider value={useSaisieAPart(depot, 'CARNET_JARVITEL')}><Carnet {...props} /></SaisieCourante.Provider>
}

function Carnet({ theme, fondUni, panneaux, icones, tailleTextes, limite, distant = false, fenetre }: Props) {
  const [liste, afficher] = useState<Intervention[]>([])
  const [vueChoisie, ouvrirOnglet] = useRepere<Onglet>('vue', 'interventions')
  const [pilote, avecPilote] = useState(true)
  const onglet = pilote ? vueChoisie : 'chat'
  const [commencees, garder] = useBrouillon<Record<string, DecisionCommencee>>('décisions', {})
  const garderDecision = (id: string, decision: DecisionCommencee | null) => garder(({ [id]: _, ...autres }) => decision ? { ...autres, [id]: decision } : autres)
  const [carnet, remplirCarnet] = useState<VueCarnet>({ message: null, demandes: [] })
  const [occupeCarnet, patienterCarnet] = useState(false)
  // L'erreur du carnet du chat reste à ses vues : elle ne bloque jamais les décisions du pilote.
  const [erreurCarnet, alerterCarnet] = useState('')
  const verrouCarnet = useRef(false)
  const carnetLu = useRef(carnet)
  useEffect(() => { carnetLu.current = carnet }, [carnet])
  const decisions = onglet === 'decisions'
  const duChat = onglet === 'chat'
  const [suivi, selectionner] = useRepere('suivi', '')
  // Les saisies gardees arrivent apres l'affichage : une reponse du serveur ecrit dans celle du moment.
  const selection = useRef(selectionner)
  selection.current = selectionner
  const [recherche, chercher] = useState('')
  const [lu, lire] = useState(false)
  const [occupe, patienter] = useState(true)
  const [erreur, alerter] = useState('')
  const [retour, informer] = useState('')
  const verrou = useRef(false)
  const filtre = useRef<HTMLInputElement>(null)
  const attentes = liste.filter(d => d.etat === 'ADecider')
  const visibles = (decisions ? attentes : liste).filter(d =>
    [d.suivi, titre(d), origine(d), etats[d.etat]].join(' ').toLowerCase().includes(recherche.trim().toLowerCase()))
  const dossier = visibles.find(d => d.suivi === suivi) ?? visibles[0]

  // Une seule requête en vol. Un refus retire aussi les informations déjà lues.
  const appelerServeur = useCallback(async (demande?: { suivi: string, revision: number, action: Action, texte: string }): Promise<boolean> => {
    if (verrou.current) return false
    verrou.current = true
    patienter(true)
    informer('')
    try {
      const vue = demande ? await appeler<Vue>('EcranJarvitel.Decider', demande) : await appeler<Vue>('EcranJarvitel.Lire')
      if (vue.mode === 'absent') {
        avecPilote(false)
        afficher([])
        alerter('')
        return false
      }
      if (vue.mode !== 'serveur') {
        if (vue.mode === 'refus') afficher([])
        alerter(vue.message ?? 'Accès indisponible.')
        return false
      }
      alerter('')
      if (!demande) {
        afficher(vue.interventions)
        lire(true)
        return false
      }
      const d = vue.interventions[0]
      if (!d || d.suivi !== demande.suivi || d.revision !== demande.revision + 1) throw new Error('Retour inattendu')
      afficher(avant => [d, ...avant.filter(x => x.suivi !== d.suivi)])
      selection.current(d.suivi)
      informer(d.suivi + ' · Rév. ' + d.revision + ' · ' + (d.etat === 'Attente' ? 'Reprise demandée' :
        d.etat === 'ADecider' ? 'Question envoyée au déclarant' : etats[d.etat]))
      return true
    } catch {
      alerter('Réponse non confirmée. Actualisez le carnet avant de réessayer.')
      return false
    } finally {
      verrou.current = false
      patienter(false)
    }
  }, [])

  // Les demandes du chat : lecture, ou geste d'Amitel (Accepter, Refuser, Annuler), une requête à la fois.
  const appelerCarnet = useCallback(async (geste?: { nom: GesteCarnet, fil: string, motif: string }): Promise<VueCarnet | undefined> => {
    if (verrouCarnet.current) return
    verrouCarnet.current = true
    patienterCarnet(true)
    try {
      const action = geste && { fil: geste.fil, motif: geste.motif.trim() || null }
      const vue = !action ? await appeler<VueCarnet>('EcranJarvitel.Demandes')
        : geste.nom === 'Accepter' ? await appeler<VueCarnet>('EcranJarvitel.Accepter', action)
          : geste.nom === 'Refuser' ? await appeler<VueCarnet>('EcranJarvitel.Refuser', action)
            : await appeler<VueCarnet>('EcranJarvitel.Annuler', action)
      // Une réponse peut signaler un refus ou un lancement manqué. Seul l'état lu fait foi.
      const confirme = geste && vue.demandes.find(v => filDe(v) === geste.fil)?.demande.etat ===
        ({ Accepter: 'Lancee', Refuser: 'Refusee', Annuler: 'Annulee' })[geste.nom]
      remplirCarnet(confirme ? vue : { ...vue, message: null })
      alerterCarnet(confirme ? '' : vue.message ?? '')
      if (confirme) return vue
    } catch {
      remplirCarnet(avant => ({ ...avant, message: null }))
      alerterCarnet('Le carnet des demandes du chat ne répond pas. Actualisez avant de réessayer.')
    } finally {
      verrouCarnet.current = false
      patienterCarnet(false)
    }
    return undefined
  }, [])

  const changer = useCallback((attente: boolean) => {
    ouvrirOnglet(attente ? 'decisions' : 'interventions')
    chercher('')
  }, [ouvrirOnglet])
  const actualiser = useCallback(() => {
    void appelerServeur()
    void appelerCarnet()
  }, [appelerServeur, appelerCarnet])
  useEffect(actualiser, [actualiser])
  // Une correction lancée se termine dans git, sans prévenir la fenêtre : on relit, sans gêner une décision en cours.
  const enCours = carnet.demandes.some(v => statut(v) === 'Lancee')
  useEffect(() => {
    if (!enCours) return
    const relire = setInterval(() => {
      if (document.hidden || verrouCarnet.current) return
      const avant = carnetLu.current
      void appeler<VueCarnet>('EcranJarvitel.Demandes').then(vue => {
        if (!verrouCarnet.current && carnetLu.current === avant) remplirCarnet(lu => ({ ...vue, message: lu.message }))
      }, () => undefined)
    }, RELECTURE)
    return () => clearInterval(relire)
  }, [enCours])
  useLayoutEffect(() => {
    function clavier(e: KeyboardEvent) {
      if (e.defaultPrevented || e.altKey || e.isComposing) return
      if (e.key === 'F5') actualiser()
      else if (pilote && e.ctrlKey && /^[1-3]$/.test(e.key)) {
        const choisi = onglets[Number(e.key) - 1]
        if (!choisi) return
        ouvrirOnglet(choisi)
        chercher('')
      }
      else if (e.ctrlKey && e.key.toLowerCase() === 'f') filtre.current?.focus()
      else return
      e.preventDefault()
    }
    window.addEventListener('keydown', clavier)
    return () => window.removeEventListener('keydown', clavier)
  }, [actualiser, pilote, ouvrirOnglet])

  // Une decision commencee sur un suivi regle entre-temps : elle ne peut plus partir, l'agent l'apprend avec son texte.
  const regles = lu ? Object.entries(commencees).filter(([id]) => liste.some(d => d.suivi === id && d.etat !== 'ADecider')) : []

  const libelles: Record<Onglet, [string, number]> = {
    interventions: ['Carnet des interventions', liste.length],
    decisions: ['Décisions en attente', attentes.length],
    chat: ['Demandes du chat', carnet.demandes.length],
  }

  return <main data-saisie-tenue="" className={duChat ? 'jv jv-carnet' : 'jv rig-fenetre-peinte'} data-rig-theme={theme}>
    <style>{styles}</style>
    <ThemeRig theme={theme} fondUni={fondUni} panneaux={panneaux} icones={icones} tailleTextes={tailleTextes} />
    <div className="rig-filet-marque" />
    <header className="rig-barre rig-panneau">
      <div className="jv-titre" onMouseDown={e => { if (e.button === 0) fenetre('deplacer') }}>
        <Intitule balise="h1">Jarvitel</Intitule><span>{pilote ? 'Exploitation Amitel · Pilote local' : 'Exploitation Amitel · Carnet'}</span>
      </div>
      {duChat && <>
        <div className="jv-recherche"><IconeCarnet nom="chercher" />
          <input ref={filtre} type="search" aria-keyshortcuts="Control+f" title="Ctrl F" placeholder="Phrase, écran, agent…" aria-label="Filtrer les demandes"
            value={recherche} onChange={e => chercher(e.target.value)} onKeyDown={e => { if (e.key === 'Escape' && !e.nativeEvent.isComposing) chercher('') }} />
          {recherche && <button type="button" aria-label="Effacer la recherche" onClick={() => chercher('')}><IconeCarnet nom="effacer" taille={14} /></button>}
        </div>
        <button type="button" className="jv-relire" aria-keyshortcuts="F5" title="Actualiser (F5)" aria-label="Actualiser" aria-busy={occupeCarnet}
          disabled={occupe || occupeCarnet} onClick={actualiser}><IconeCarnet nom="actualiser" taille={18} /></button>
      </>}
      <div className="rig-fenetre">
        <button className="rig-fenetre__bouton" aria-label="Réduire" onClick={() => fenetre('reduire')}>–</button>
        <button className="rig-fenetre__bouton" aria-label="Agrandir ou restaurer" onClick={() => fenetre('agrandir')}>□</button>
        <button className="rig-fenetre__bouton rig-fenetre__bouton--fermer" aria-label="Fermer" onClick={() => fenetre('fermer')}>✕</button>
      </div>
    </header>
    {pilote && <nav className="rig-panneau" aria-label="Vues de l’exploitation">
      {onglets.map((o, i) => <button key={o} aria-pressed={onglet === o} aria-keyshortcuts={'Control+' + (i + 1)}
        onClick={() => { ouvrirOnglet(o); chercher('') }}>
        {libelles[o][0]} <b className="jv-nombre">{libelles[o][1]}</b> <kbd>Ctrl {i + 1}</kbd></button>)}
      {!duChat && <button className="rig-bouton" aria-keyshortcuts="F5" aria-label="Actualiser" disabled={occupe || occupeCarnet} onClick={actualiser}>
        <span>Actualiser</span> <kbd>F5</kbd></button>}
    </nav>}
    {(duChat ? erreurCarnet : erreur) && <div className="rig-message rig-panneau" role="alert">{duChat ? erreurCarnet : erreur}</div>}
    {!duChat && regles.map(([id, c]) => <div key={id} className="rig-message rig-panneau" role="alert">
      {id} n’attend plus de décision. Votre texte n’est pas parti : « {Object.values(c.textes).join(' · ')} ».{' '}
      <button type="button" className="rig-bouton" onClick={() => garderDecision(id, null)}>Oublier ce texte</button>
    </div>)}
    <div className={!duChat && (occupe || retour) ? 'rig-message rig-panneau' : undefined} role="status">{occupe || occupeCarnet ? 'Chargement…' : !duChat && retour}</div>
    {duChat ? <DemandesJarvitel carnet={carnet} limite={limite} bloque={occupeCarnet} recherche={recherche} effacer={() => chercher('')}
      sobre={distant} agir={(nom, fil, motif) => appelerCarnet({ nom, fil, motif })} /> :
    <div className="jv-espace" aria-busy={occupe}>
      <aside className="rig-panneau" aria-label={decisions ? 'Suivis bloqués' : 'Tous les suivis'}>
        <input ref={filtre} type="search" className="rig-saisie-champ__saisie" aria-keyshortcuts="Control+f"
          placeholder="Suivi, origine ou texte…    Ctrl F" aria-label="Filtrer les suivis"
          value={recherche} onChange={e => chercher(e.target.value)} />
        <ul>{visibles.map(d => <li key={d.suivi}>
          <button aria-current={dossier?.suivi === d.suivi} onClick={() => selectionner(d.suivi)}>
            <span className="jv-ligne"><b>{d.suivi}</b><Statut etat={d.etat} /></span>
            <span className="jv-resume">{titre(d)}</span>
            <span className="jv-ligne"><span>{origine(d)}</span><DateHeure instant={d.carnet.at(-1)!.instant} /></span>
          </button>
        </li>)}</ul>
      </aside>
      {!dossier ? !occupe && !erreur && <p className="jv-vide rig-panneau">{recherche.trim() ? 'Aucun suivi correspondant.' :
        decisions ? 'Aucune décision en attente.' : 'Aucune intervention enregistrée.'}</p> :
        <article className="rig-panneau" key={dossier.suivi + '-' + dossier.revision} aria-label={'Détail du suivi ' + dossier.suivi} tabIndex={0}>
          <div className="jv-ligne"><Intitule balise="h2">{dossier.suivi}</Intitule><Statut etat={dossier.etat} />
            <span>{origine(dossier)} · Rév. {dossier.revision}</span>
            <DateHeure instant={dossier.carnet[0]!.instant} /></div>
          <Contexte dossier={dossier} />
          {decisions ?
            <Arbitrer dossier={dossier} limite={limite} bloque={occupe || !!erreur}
              commencee={commencees[dossier.suivi]} garder={decision => garderDecision(dossier.suivi, decision)}
              envoyer={(action, texte) => void appelerServeur({ suivi: dossier.suivi, revision: dossier.revision, action, texte })
                .then(prise => { if (prise) garderDecision(dossier.suivi, null) })} />
            : <>
              {dossier.etat === 'ADecider' && <button className="rig-bouton" onClick={() => {
                selectionner(dossier.suivi)
                changer(true)
              }}>Examiner la décision</button>}
              <Historique dossier={dossier} />
            </>}
        </article>}
    </div>}
  </main>
}
