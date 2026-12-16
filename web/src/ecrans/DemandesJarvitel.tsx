import { useLayoutEffect, useRef, useState, type Ref } from 'react'

// LES DEMANDES DU CHAT JARVITEL dans le carnet (demande du 14/12/2026, conv-2487) : « ou je vois ce qui a ete fait,
// pourquoi, avec option de revert ? ». Les donnees viennent de Pont/CarnetJarvitel.cs : chaque bug ou envie reconnu
// par Autowin dans la barre Jarvitel, et ce qu'il a change, lu dans git (commits marques « (conv-N) »).

export interface MessageDuChat {
  fil: string, instant: string, ecran: string, codeEcran: string | null, agent: string
  greffe: string | null, texte: string, capture: string | null
}
export interface DecisionCarnet { instant: string, auteur: string, action: string, motif: string | null }
export interface DemandeCarnet {
  message: MessageDuChat, nature: 'Bug' | 'Envie', pourquoi: string
  etat: 'AAccorder' | 'Lancee' | 'Refusee' | 'Annulee', decisions: DecisionCarnet[], annulation: string[]
}
export interface CommitCarnet { sha: string, court: string, instant: string, sujet: string, fichiers: string[] }
export interface VueDemande { demande: DemandeCarnet, commits: CommitCarnet[], annulations: CommitCarnet[] }
export interface VueCarnet { message: string | null, demandes: VueDemande[] }
export type GesteCarnet = 'Accepter' | 'Refuser' | 'Annuler'

const format = new Intl.DateTimeFormat('fr-FR', { dateStyle: 'short', timeStyle: 'short' })
function DateHeure({ instant }: { instant: string }) {
  return <time dateTime={instant}>{format.format(new Date(instant))}</time>
}

const heure = new Intl.DateTimeFormat('fr-FR', { timeStyle: 'short' })
const libelles = {
  AAccorder: 'En attente d’accord', Lancee: 'Correction en cours', Refusee: 'Refusée',
  Faite: 'Modification faite', Annulee: 'Annulée',
}
const colonnes = ['AAccorder', 'Lancee', 'Refusee'] as const
type Colonne = typeof colonnes[number]

function statut(v: VueDemande) {
  return v.demande.etat === 'Lancee' && v.commits.length ? 'Faite' : v.demande.etat
}
export function aAccorder(v: VueDemande) { return v.demande.etat === 'AAccorder' }

// Pictogrammes de la maquette « Suivi · Par écran » (conv-2580).
const traces = {
  actualiser: 'M20 5v6h-6M4 19v-6h6M5 8a8 8 0 0 1 14 1M19 16a8 8 0 0 1-14-1',
  ecran: 'M2 5h20v14H2zM2 9h20', effacer: 'm6 6 12 12M18 6 6 18',
  chercher: 'M17 10a7 7 0 1 1-14 0 7 7 0 1 1 14 0M15 15l6 6',
  chat: 'M3 4h18v13H9l-5 4v-4H3zM7 9h10M7 13h6',
  joindre: 'm10 13 6-6a2 2 0 0 1 3 3l-8 8a4 4 0 0 1-6-6l8-8a6 6 0 0 1 9 8l-9 9',
  accord: 'm4 12 5 5L20 6', Lancee: 'M12 3a9 9 0 1 1-8 5M12 3v4m-5-3 1 2M10 10l5 2-5 3z',
  Refusee: 'M21 12a9 9 0 1 1-18 0 9 9 0 1 1 18 0M8.5 12h7',
}
export function IconeCarnet({ nom, taille = 16 }: { nom: keyof typeof traces, taille?: number }) {
  return <svg aria-hidden="true" width={taille} height={taille} viewBox="0 0 24 24" fill="none"
    stroke="currentColor" strokeWidth="1.85" strokeLinecap="round" strokeLinejoin="round"><path d={traces[nom]} /></svg>
}

function extrait(texte: string) {
  // Le début du titre du fil, sans le préfixe « Jarvitel · écran · » (Pont/ChatJarvitel.cs, Titre).
  const ligne = texte.trim().replace(/\s+/g, ' ')
  if (ligne.length <= 40) return ligne
  const coupe = ligne.lastIndexOf(' ', 40)
  return ligne.slice(0, coupe > 20 ? coupe : 40).replace(/[ ,;:]+$/, '') + '…'
}

function Commits({ titre, commits }: { titre: string, commits: CommitCarnet[] }) {
  return <section>
    <h3>{titre}</h3>
    <ol className="jv-commits">{commits.map(c => <li key={c.sha}>
      <div className="jv-ligne"><code>{c.court}</code><span>{c.sujet}</span><DateHeure instant={c.instant} /></div>
      {c.fichiers.length > 0 && <ul>{c.fichiers.map(f => <li key={f}><code>{f}</code></li>)}</ul>}
    </li>)}</ol>
  </section>
}

interface Detail {
  vue: VueDemande, limite: number, bloque: boolean, parEcran: boolean
  motif: string, noter: (valeur: string) => void, agir: (geste: GesteCarnet) => void
}

function DetailDemande({ vue, limite, bloque, parEcran, motif, noter, agir }: Detail) {
  const d = vue.demande
  const m = d.message
  const [confirmer, demanderConfirmation] = useState(false)
  const etat = statut(vue)
  const attente = aAccorder(vue)
  return <article className="jv-fiche" aria-label={'Demande ' + m.fil} tabIndex={0}>
    <div className="jv-auteur"><b>{m.ecran}</b><span>{d.nature} · {m.agent}</span>
      {m.greffe && <span>{m.greffe}</span>}<DateHeure instant={m.instant} /></div>
    <div className={parEcran ? 'jv-lecture jv-duo' : 'jv-lecture'}>
      <div>
        {parEcran ? <p className="jv-citation">« {m.texte} »</p> : <h2>{m.texte}</h2>}
        <div className="jv-source">
          <span><IconeCarnet nom="chat" taille={14} />Échange dans Autowin · {m.fil}</span>
          {m.capture && <span><IconeCarnet nom="joindre" taille={14} />capture de l’écran jointe</span>}
        </div>
      </div>
      <div>
        <h3>Pourquoi</h3>
        <p>{d.pourquoi || 'Autowin n’a pas donné de raison.'}</p>
        <div className="jv-changement">
          {vue.commits.length > 0 ? <Commits titre={'Ce qui a changé (' + vue.commits.length + ')'} commits={vue.commits} /> :
            <><h3>Ce qui a changé</h3><p>{etat === 'Lancee'
              ? 'Rien encore. Autowin travaille sur la correction.' : 'Rien. Le code n’a pas été modifié.'}</p></>}
          {vue.annulations.length > 0 && <Commits titre="Annulé par" commits={vue.annulations} />}
        </div>
      </div>
    </div>
    {attente && <span className="jv-lecteur">{libelles[etat]}</span>}
    {(attente || etat === 'Faite') && <form onSubmit={e => e.preventDefault()}>
      <fieldset disabled={bloque} aria-labelledby="jv-decision">
        <div className="jv-explication">
          <h3 id="jv-decision">{attente ? 'Décision d’Amitel' : 'Revenir en arrière'}</h3>
          <p>{attente
            ? 'Accepter lance la modification par Autowin. Refuser la clôt sans rien modifier.'
            : 'Annuler défait ces modifications dans le dépôt, par de nouveaux commits : rien n’est effacé.'}</p>
        </div>
        <div className="jv-controles-carnet">
          <label>Motif <span>· facultatif</span>
            <textarea rows={1} maxLength={limite} value={motif} onChange={e => noter(e.target.value)} />
          </label>
          <div className="jv-actions">
            {attente ? <>
              <button type="button" onClick={() => agir('Refuser')}>Refuser</button>
              <button type="button" className="jv-fort" onClick={() => agir('Accepter')}>
                <IconeCarnet nom="accord" />Accepter et lancer</button>
            </> : confirmer ? <>
              <span>Défaire {vue.commits.length} modification(s) ?</span>
              <button type="button" onClick={() => demanderConfirmation(false)}>Garder</button>
              <button type="button" className="jv-fort" onClick={() => agir('Annuler')}>Confirmer l’annulation</button>
            </> : <button type="button" className="jv-fort" onClick={() => demanderConfirmation(true)}>
              ↶ Annuler cette modification</button>}
          </div>
        </div>
      </fieldset>
    </form>}
    {(!attente || d.decisions.length > 0) && <div className="jv-decisions" data-etat={etat}>
      {!attente && <b>{(etat === 'Lancee' || etat === 'Refusee') && <IconeCarnet nom={etat} />}{libelles[etat]}</b>}
      <ol aria-label="Décisions">{d.decisions.map((x, i) => <li key={i}>
        <div className="jv-ligne">
          {(d.decisions.length > 1 || x.action !== libelles[etat]) && <strong>{x.action}</strong>}
          <span>{x.auteur}</span><DateHeure instant={x.instant} />
        </div>
        <p>{x.motif || 'Aucun motif renseigné.'}</p>
      </li>)}</ol>
    </div>}
  </article>
}

interface Proprietes {
  carnet: VueCarnet, limite: number, bloque: boolean, parEcran: boolean, filtre: Ref<HTMLInputElement>
  agir: (geste: GesteCarnet, fil: string, motif: string) => Promise<VueCarnet | undefined>
}

function normaliser(texte: string) {
  return texte.trim().toLowerCase().normalize('NFD').replace(/\p{M}/gu, '')
}

function visibles(demandes: VueDemande[], parEcran: boolean, ecran: string, recherche: string) {
  const mot = normaliser(recherche)
  return demandes.filter(v => {
    const m = v.demande.message
    const etat = statut(v)
    if (parEcran && (etat === 'Faite' || etat === 'Annulee')) return false
    if (ecran && m.ecran !== ecran) return false
    return !mot || normaliser([m.fil, m.texte, m.ecran, m.agent, v.demande.pourquoi, libelles[etat]].join(' ')).includes(mot)
  })
}

type Ligne = Record<Colonne, VueDemande[]>

function regrouper(liste: VueDemande[]) {
  const lignes = new Map<string, Ligne>()
  const total = { AAccorder: 0, Lancee: 0, Refusee: 0 }
  for (const v of liste) {
    const nom = v.demande.message.ecran
    const colonne = statut(v)
    if (colonne === 'Annulee' || colonne === 'Faite') continue
    const ligne: Ligne = lignes.get(nom) ?? { AAccorder: [], Lancee: [], Refusee: [] }
    ligne[colonne].push(v)
    lignes.set(nom, ligne)
    total[colonne]++
  }
  return { lignes, total }
}

function prochaine(liste: VueDemande[], ecran: string) {
  // Partir de la ligne traitée, puis descendre la grille et boucler au début.
  const { lignes } = regrouper(liste)
  const ordre = Array.from(lignes.keys())
  const depart = Math.max(0, ordre.indexOf(ecran))
  for (const nom of [...ordre.slice(depart), ...ordre.slice(0, depart)]) {
    const demande = lignes.get(nom)?.AAccorder[0]
    if (demande) return demande.demande.message.fil
  }
  return null
}

function Grille({ liste, ecran, isoler, afficher }: {
  liste: VueDemande[], ecran: string, isoler: (nom: string) => void, afficher: (v: VueDemande) => React.ReactNode
}) {
  const { lignes, total } = regrouper(liste)
  return <table aria-label="Par écran">
    <thead><tr><th scope="col">Écran</th>{colonnes.map(c =>
      <th key={c} scope="col" data-etat={c}><div>
        <span>{c === 'AAccorder' ? <>En attente<span> d’accord</span></> :
          c === 'Lancee' ? <><span>Correction </span>en cours</> : libelles[c]}</span>
        <b className="jv-nombre">{total[c]}</b>
      </div></th>)}</tr></thead>
    <tbody>{Array.from(lignes, ([nom, ligne]) => <tr key={nom}>
      <th scope="row"><button aria-pressed={ecran === nom} onClick={() => isoler(ecran === nom ? '' : nom)}>
        <IconeCarnet nom="ecran" taille={14} />{nom}</button></th>
      {colonnes.map(c => <td key={c}>{ligne[c].length ? ligne[c].map(afficher) : <span aria-hidden="true">—</span>}</td>)}
    </tr>)}</tbody>
  </table>
}

const debut = { fil: '', ecran: '', recherche: '', dernier: null as MessageDuChat | null }

export function DemandesJarvitel(props: Proprietes) {
  const [motifs, modifier] = useState<Record<string, string>>({})
  // Un changement d’onglet réinitialise les filtres, mais pas les brouillons.
  return <Suivi key={String(props.parEcran)} {...props} motifs={motifs}
    noter={(fil, texte) => modifier(avant => ({ ...avant, [fil]: texte }))} />
}

function Suivi({ carnet, limite, bloque, parEcran, filtre, agir, motifs, noter }: Proprietes & {
  motifs: Record<string, string>, noter: (fil: string, texte: string) => void
}) {
  const [vue, changer] = useState(debut)
  const { fil, ecran, recherche, dernier } = vue
  const liste = visibles(carnet.demandes, parEcran, ecran, recherche)
  const attente = liste.find(aAccorder)
  const choisie = liste.find(v => v.demande.message.fil === fil) ?? attente ?? liste[0]
  const actif = choisie?.demande.message.fil
  const selection = useRef<HTMLButtonElement>(null)
  useLayoutEffect(() => {
    selection.current?.scrollIntoView?.({ block: 'nearest' })
  }, [actif, choisie?.demande.etat])
  const choisir = (id: string) => changer({ ...vue, fil: id, dernier: null })
  const isoler = (nom: string) => changer({ ...debut, recherche, ecran: nom })
  const motif = motifs[actif ?? ''] ?? ''

  async function decider(geste: GesteCarnet) {
    if (!choisie || !actif) return
    const reponse = await agir(geste, actif, motif)
    if (!reponse) return
    noter(actif, '')
    const suivante = parEcran ? prochaine(visibles(reponse.demandes, true, ecran, recherche), choisie.demande.message.ecran) : null
    // Une réponse tardive ne doit pas déplacer l’utilisateur s’il a changé de fiche ou de filtre entre-temps.
    changer(avant => avant === vue ? { ...vue, fil: suivante ?? actif, dernier: choisie.demande.message } : avant)
  }

  function afficher(v: VueDemande) {
    const m = v.demande.message
    const temps = <time dateTime={m.instant}>{heure.format(new Date(m.instant))}</time>
    // La grille « Par écran » a des cases étroites ; dans la liste, la ligne entière est au texte (Jarvitel.css le coupe au bord).
    const titre = <span className="jv-extrait">{parEcran ? extrait(m.texte) : m.texte}</span>
    return <button key={m.fil} className={parEcran ? 'jv-demande' : 'jv-entree'} aria-pressed={actif === m.fil}
      ref={actif === m.fil ? selection : null} title={m.texte} onClick={() => choisir(m.fil)}>
      {parEcran ? <>{titre}{temps}</> : <>{temps}<b>{m.ecran}</b>{titre}<span data-etat={statut(v)}>{libelles[statut(v)]}</span></>}
    </button>
  }

  return <div className="jv-suivi" aria-busy={bloque} onKeyDown={e => {
    if (e.key === 'Escape' && recherche && !e.nativeEvent.isComposing && !e.altKey) {
      e.preventDefault()
      changer(debut)
    }
  }}>
    <div className="jv-tableau">
      <div className="jv-outils">
        {ecran ? <button className="jv-isoler" aria-label={'Retirer le filtre ' + ecran} onClick={() => isoler('')}>
          <IconeCarnet nom="effacer" taille={13} />{ecran}</button> :
          <h2>{parEcran ? 'Par écran' : 'Demandes du chat'}</h2>}
        <div className="jv-recherche">
          <IconeCarnet nom="chercher" />
          <input ref={filtre} type="search" aria-keyshortcuts="Control+f" placeholder="Phrase, écran, agent…"
            aria-label="Filtrer les demandes" value={recherche} onChange={e => changer({ ...debut, recherche: e.target.value })} />
          {recherche && <button aria-label="Effacer la recherche" onClick={() => changer(debut)}>
            <IconeCarnet nom="effacer" taille={14} /></button>}
        </div>
      </div>
      <div className="jv-defilement">
        {parEcran ? <Grille liste={liste} ecran={ecran} isoler={isoler} afficher={afficher} /> :
          <div className="jv-liste">{liste.map(afficher)}</div>}
      </div>
      {parEcran && choisie && !attente && <p className="jv-fin">Aucune demande n’attend votre accord{ecran
        ? ' sur cet écran' : recherche ? ' pour ce filtre' : ''}.</p>}
    </div>
    {!bloque && dernier && carnet.message && <div role="status" className="jv-retour">
      <IconeCarnet nom="accord" /><span>{carnet.message}</span>
      {parEcran && <span>· {extrait(dernier.texte)}</span>}
      {actif !== dernier.fil && liste.some(v => v.demande.message.fil === dernier.fil) &&
        <button onClick={() => choisir(dernier.fil)}>Relire</button>}
    </div>}
    {choisie && actif ? <DetailDemande key={actif + choisie.demande.etat} vue={choisie} limite={limite} bloque={bloque}
      parEcran={parEcran} motif={motif} noter={texte => noter(actif, texte)} agir={geste => void decider(geste)} /> :
      !bloque && <p className="jv-vide">{recherche || ecran ? <>Aucune demande trouvée.{' '}
        <button onClick={() => changer(debut)}>Effacer les filtres</button></> :
        parEcran ? 'Aucune demande n’attend votre accord.' : 'Aucune demande du chat pour l’instant.'}</p>}
  </div>
}
