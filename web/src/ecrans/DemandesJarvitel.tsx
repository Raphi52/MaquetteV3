import { useState } from 'react'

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

/** Le statut montre : l'etat du carnet, et pour une modification lancee, ce que git en montre deja. */
export function statut(v: VueDemande): [string, 'ok' | 'alerte' | 'attente'] {
  switch (v.demande.etat) {
    case 'AAccorder': return ['En attente d’accord', 'alerte']
    case 'Refusee': return ['Refusée', 'attente']
    case 'Annulee': return ['Annulée', 'attente']
    default: return v.commits.length ? ['Modification faite', 'ok'] : ['Correction en cours', 'attente']
  }
}

export function aAccorder(v: VueDemande) { return v.demande.etat === 'AAccorder' }

function Statut({ vue }: { vue: VueDemande }) {
  const [libelle, couleur] = statut(vue)
  return <span className={'rig-etat rig-etat--' + couleur}>{libelle}</span>
}

const natures = { Bug: 'Bug', Envie: 'Envie' } as const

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
  vue: VueDemande, limite: number, bloque: boolean
  agir: (geste: GesteCarnet, fil: string, motif: string) => void
}

function DetailDemande({ vue, limite, bloque, agir }: Detail) {
  const d = vue.demande
  const m = d.message
  const [motif, noter] = useState('')
  const [confirmer, demanderConfirmation] = useState(false)
  const annulable = d.etat === 'Lancee' && vue.commits.length > 0
  return <article aria-label={'Demande ' + m.fil} tabIndex={0}>
    <div className="jv-ligne"><h2>{natures[d.nature]}</h2><Statut vue={vue} />
      <span>{m.ecran}{m.greffe ? ' · ' + m.greffe : ''} · {m.agent}</span><DateHeure instant={m.instant} /></div>
    <p className="jv-objet">« {m.texte} »</p>
    <section>
      <h3>Pourquoi</h3>
      <p>{d.pourquoi || 'Autowin n’a pas donné de raison.'}</p>
      <p className="jv-discret">Échange dans Autowin : <code>{m.fil}</code>{m.capture ? ' · capture de l’écran jointe' : ''}</p>
    </section>
    {vue.commits.length > 0 ? <Commits titre={'Ce qui a changé (' + vue.commits.length + ')'} commits={vue.commits} /> :
      <section><h3>Ce qui a changé</h3><p>{d.etat === 'Lancee'
        ? 'Rien encore : Autowin travaille sur la correction.' : 'Rien : le code n’a pas été modifié.'}</p></section>}
    {vue.annulations.length > 0 && <Commits titre="Annulé par" commits={vue.annulations} />}
    {(d.etat === 'AAccorder' || annulable) && <form onSubmit={e => e.preventDefault()}>
      <fieldset disabled={bloque}>
        <legend>{d.etat === 'AAccorder' ? 'Décision d’Amitel' : 'Revenir en arrière'}</legend>
        <p>{d.etat === 'AAccorder'
          ? 'Accepter lance la modification par Autowin. Refuser la clôt sans rien modifier.'
          : 'Annuler défait ces modifications dans le dépôt, par de nouveaux commits : rien n’est effacé.'}</p>
        <label htmlFor="jv-motif">Motif · facultatif</label>
        <textarea id="jv-motif" className="rig-saisie-champ__saisie" rows={2} maxLength={limite} value={motif}
          onChange={e => noter(e.target.value)} />
        <div className="jv-ligne">
          {d.etat === 'AAccorder' ? <>
            <button type="button" className="rig-bouton" onClick={() => agir('Refuser', m.fil, motif)}>Refuser</button>
            <button type="button" className="rig-bouton rig-bouton--fort" onClick={() => agir('Accepter', m.fil, motif)}>
              Accepter et lancer</button>
          </> : confirmer ? <>
            <span>Défaire {vue.commits.length} modification(s) ?</span>
            <button type="button" className="rig-bouton" onClick={() => demanderConfirmation(false)}>Garder</button>
            <button type="button" className="rig-bouton rig-bouton--fort" onClick={() => agir('Annuler', m.fil, motif)}>
              Confirmer l’annulation</button>
          </> : <button type="button" className="rig-bouton rig-bouton--fort" onClick={() => demanderConfirmation(true)}>
            ↶ Annuler cette modification</button>}
        </div>
      </fieldset>
    </form>}
    {d.decisions.length > 0 && <section>
      <h3>Décisions</h3>
      <ol className="jv-historique">{d.decisions.map((x, i) => <li key={i}>
        <div className="jv-ligne"><strong>{x.action}</strong><span>{x.auteur}</span><DateHeure instant={x.instant} /></div>
        {x.motif && <p>{x.motif}</p>}
      </li>)}</ol>
    </section>}
  </article>
}

interface Proprietes {
  demandes: VueDemande[], limite: number, bloque: boolean, enAttente: boolean
  agir: (geste: GesteCarnet, fil: string, motif: string) => void
}

/** La liste des demandes du chat (toutes, ou celles qui attendent l'accord d'Amitel) et le detail de la choisie. */
export function DemandesJarvitel({ demandes, limite, bloque, enAttente, agir }: Proprietes) {
  const [fil, choisir] = useState('')
  const [recherche, chercher] = useState('')
  const filtre = recherche.trim().toLowerCase()
  const visibles = (enAttente ? demandes.filter(aAccorder) : demandes).filter(v =>
    [v.demande.message.fil, v.demande.message.texte, v.demande.message.ecran, v.demande.message.agent, statut(v)[0]]
      .join(' ').toLowerCase().includes(filtre))
  const choisie = visibles.find(v => v.demande.message.fil === fil) ?? visibles[0]
  return <div className="jv-espace" aria-busy={bloque}>
    <aside aria-label={enAttente ? 'Demandes à accorder' : 'Demandes du chat'}>
      <input type="search" className="rig-saisie-champ__saisie" placeholder="Phrase, écran, agent…"
        aria-label="Filtrer les demandes" value={recherche} onChange={e => chercher(e.target.value)} />
      <ul>{visibles.map(v => <li key={v.demande.message.fil}>
        <button aria-current={choisie?.demande.message.fil === v.demande.message.fil}
          onClick={() => choisir(v.demande.message.fil)}>
          <span className="jv-ligne"><b>{natures[v.demande.nature]}</b><Statut vue={v} /></span>
          <span className="jv-resume">{v.demande.message.texte}</span>
          <span className="jv-ligne"><span>{v.demande.message.ecran} · {v.demande.message.agent}</span>
            <DateHeure instant={v.demande.message.instant} /></span>
        </button>
      </li>)}</ul>
    </aside>
    {choisie ? <DetailDemande key={choisie.demande.message.fil + choisie.demande.etat} vue={choisie} limite={limite}
      bloque={bloque} agir={agir} /> :
      <p className="jv-vide">{filtre ? 'Aucune demande correspondante.' : enAttente
        ? 'Aucune demande n’attend votre accord.' : 'Aucune demande du chat pour l’instant.'}</p>}
  </div>
}
