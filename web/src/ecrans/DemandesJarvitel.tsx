import { useEffect, useState } from 'react'
import { useBrouillon, useRepere } from '../brouillons'
import { useCapture } from './carnet/captures'
import { Ciel, sansWebGL } from './carnet/Ciel'
import {
  aAccorder, extrait, fil, filtrer, libelles, lunes, mondes, prochaine, statut,
  type CommitCarnet, type GesteCarnet, type MessageDuChat, type Monde, type Statut, type VueCarnet, type VueDemande,
} from './carnet/modele'
import type { Teinte } from '../composants/ListeModerne'
import { Bloc } from '../composants/Mosaique'
import { IconeMenu } from '../accueil/IconeMenu'

// LE CARNET JARVITEL, « la 1 avec des lunes » (conv-2629, 16/12/2026) : le ciel des demandes a gauche, celle qu'on lit
// dans le panneau. Il remplace la liste « Demandes du chat » et la grille « A accorder » (conv-2580).

const format = new Intl.DateTimeFormat('fr-FR', { dateStyle: 'short', timeStyle: 'short' })
function DateHeure({ instant }: { instant: string }) {
  return <time dateTime={instant}>{format.format(new Date(instant))}</time>
}

/** La croix et la coche sont des signes, au trait du bouton ; les icones suivent le jeu choisi (IconeMenu). */
const signes = { effacer: 'm6 6 12 12M18 6 6 18', accord: 'm4 12 5 5L20 6' }
const icones = { actualiser: 'rafraichir', chercher: 'loupe', joindre: 'trombone', chat: 'bulle-texte' } as const
export function IconeCarnet({ nom, taille = 16 }: { nom: keyof typeof signes | keyof typeof icones, taille?: number }) {
  if (nom !== 'effacer' && nom !== 'accord') return <IconeMenu dessin={icones[nom]} classe="" taille={taille} />
  return <svg aria-hidden="true" width={taille} height={taille} viewBox="0 0 24 24" fill="none"
    stroke="currentColor" strokeWidth="2" strokeLinecap="round" strokeLinejoin="round"><path d={signes[nom]} /></svg>
}

function Commits({ titre, teinte, commits }: { titre: string, teinte: Teinte, commits: CommitCarnet[] }) {
  return <Bloc titre={titre} teinte={teinte}>
    <ol className="jv-commits">{commits.map(c => <li key={c.sha}>
      <p title={c.sujet}><code>{c.court}</code> {c.sujet}</p>
      <small title={c.fichiers.join('\n')}><DateHeure instant={c.instant} />{c.fichiers.length > 0 && ' · ' + c.fichiers.join(', ')}</small>
    </li>)}</ol>
  </Bloc>
}

/** Les demandes d'un ecran : une pastille par lune, et la liste entiere quand il y en a trop pour des lunes. */
function Pastilles({ monde, choisie, choisir }: { monde: Monde, choisie: string, choisir: (fil: string) => void }) {
  const montrees = lunes(monde, choisie)
  if (monde.demandes.length < 2) return null
  return <div className="jv-pastilles" role="group" aria-label="Demandes de cet écran">
    {montrees.map(v => <button key={fil(v)} type="button" data-etat={statut(v)} aria-pressed={fil(v) === choisie}
      title={libelles[statut(v)] + ' · ' + extrait(v.demande.message.texte)} aria-label={libelles[statut(v)] + ', ' + extrait(v.demande.message.texte)}
      onClick={() => choisir(fil(v))}><i /></button>)}
    {monde.demandes.length > montrees.length && <details>
      <summary title="Toutes les demandes de cet écran">+{monde.demandes.length - montrees.length}</summary>
      <ul>{monde.demandes.map(v => <li key={fil(v)}><button type="button" aria-pressed={fil(v) === choisie} onClick={e => {
        e.currentTarget.closest('details')?.removeAttribute('open')
        choisir(fil(v))
      }}><i data-etat={statut(v)} /><span>{v.demande.message.texte}</span><DateHeure instant={v.demande.message.instant} /></button></li>)}</ul>
    </details>}
  </div>
}

/** Un motif commence, et l'etat de la demande quand l'agent l'a ecrit : il vaut pour la decision de cet etat. */
interface MotifCommence { etat: Statut, texte: string }

interface Detail {
  vue: VueDemande, monde: Monde, limite: number, bloque: boolean
  commence: MotifCommence | undefined, noter: (valeur: string) => void, agir: (geste: GesteCarnet) => void, choisir: (fil: string) => void
}

function Panneau({ vue, monde, limite, bloque, commence, noter, agir, choisir }: Detail) {
  const d = vue.demande, m = d.message, etat = statut(vue)
  const motif = commence?.etat === etat ? commence.texte : ''
  const [annuler, demanderConfirmation] = useState(false)
  const confirmer = annuler || (etat === 'Faite' && motif !== '')
  const capture = useCapture(m.fil, m.capture !== null)
  return <aside className="jv-panneau rig-panneau" data-panneau>
    <article aria-label={'Demande ' + m.fil} tabIndex={0}>
      {capture !== null && <div className="jv-capture" style={capture ? { backgroundImage: `url("${capture}")` } : undefined} />}
      <div className="jv-tete"><b>{m.ecran}</b><Pastilles monde={monde} choisie={m.fil} choisir={choisir} /></div>
      <div className="jv-meta"><span className="jv-nature" data-etat={etat}>{d.nature}</span>
        <span>{m.agent}{m.greffe && ' · ' + m.greffe} · <DateHeure instant={m.instant} /></span></div>
      <h2 className={m.texte.length > 90 ? 'jv-long' : undefined}>{m.texte}</h2>
      {commence && commence.etat !== etat && <p role="alert">La demande a changé depuis votre motif, qui n’est pas parti : « {commence.texte} ».{' '}
        <button type="button" className="rig-bouton" onClick={() => noter('')}>Oublier ce motif</button></p>}
      <p className="jv-source"><IconeCarnet nom={m.capture ? 'joindre' : 'chat'} taille={14} />
        {m.capture ? 'capture de l’écran jointe · ' : 'Échange dans Autowin · '}{m.fil}</p>
      <Bloc titre="Pourquoi" sujet="Motif" teinte="violet"><p>{d.pourquoi || 'Autowin n’a pas donné de raison.'}</p></Bloc>
      {vue.commits.length > 0 ? <Commits titre={'Ce qui a changé (' + vue.commits.length + ')'} teinte="bleu" commits={vue.commits} /> :
        <Bloc titre="Ce qui a changé" teinte="bleu"><p>{etat === 'Lancee'
          ? 'Rien encore. Autowin travaille sur la correction.' : 'Rien. Le code n’a pas été modifié.'}</p></Bloc>}
      {vue.annulations.length > 0 && <Commits titre="Annulé par" teinte="orange" commits={vue.annulations} />}
      {d.decisions.length > 0 && <Bloc titre="Décisions" teinte="vert">
        <ol className="jv-decisions" aria-label="Décisions">{d.decisions.map((x, i) => <li key={i}>
          <p>{x.action}{x.motif && <> · <span>{x.motif}</span></>}</p><small><span>{x.auteur}</span> · <DateHeure instant={x.instant} /></small>
        </li>)}</ol></Bloc>}
    </article>
    {(etat === 'AAccorder' || etat === 'Faite') ? <form onSubmit={e => e.preventDefault()}>
      <fieldset disabled={bloque} aria-label={etat === 'AAccorder' ? 'Décision d’Amitel' : 'Revenir en arrière'}>
        {(etat === 'AAccorder' || confirmer) && <textarea rows={1} maxLength={limite} aria-label="Motif, facultatif" placeholder="Motif · facultatif"
          value={motif} onChange={e => noter(e.target.value)} />}
        {confirmer && <p>Défaire {vue.commits.length} modification(s) ?</p>}
        <div className="jv-actions">{etat === 'AAccorder' ? <>
          <button type="button" title="Clôt la demande sans rien modifier." onClick={() => agir('Refuser')}>Refuser</button>
          <button type="button" className="jv-fort" title="Autowin lance la modification." onClick={() => agir('Accepter')}>
            <IconeCarnet nom="accord" />Accepter et lancer</button>
        </> : confirmer ? <>
          <button type="button" onClick={() => { demanderConfirmation(false); noter('') }}>Garder</button>
          <button type="button" className="jv-fort" onClick={() => agir('Annuler')}>Confirmer l’annulation</button>
        </> : <button type="button" className="jv-fort" title="Défait ces modifications par de nouveaux commits : rien n’est effacé."
          onClick={() => demanderConfirmation(true)}>↶ Annuler cette modification</button>}</div>
      </fieldset>
    </form> : <div className="jv-etat" data-etat={etat}><b>{libelles[etat]}</b>
      {etat === 'Lancee' ? <span>Le résultat arrivera ici tout seul.</span> : !d.decisions.at(-1)?.motif && <span>Aucun motif renseigné.</span>}</div>}
  </aside>
}

interface Proprietes {
  carnet: VueCarnet, limite: number, bloque: boolean, recherche: string, sobre: boolean, effacer: () => void
  agir: (geste: GesteCarnet, fil: string, motif: string) => Promise<VueCarnet | undefined>
}

/** Avant de passer a la demande suivante, le temps de voir la lune faire son tour, puis sa planete changer d'anneau (carnet/scene.ts). */
const TOUR_DE_LUNE = 1700, VOYAGE = 3300
const debut = { fil: '', dernier: null as MessageDuChat | null, suite: null as { fil: string, delai: number } | null }

export function DemandesJarvitel({ carnet, limite, bloque, recherche, sobre, effacer, agir }: Proprietes) {
  // Le carnet est un fichier du poste : le motif d'une demande absente d'ici attend le poste ou elle est.
  const [motifs, modifier] = useBrouillon<Record<string, MotifCommence>>('motifs', {})
  const [lue, situer] = useRepere('demande lue', '')
  const [lecture, changer] = useState(debut)
  const liste = filtrer(carnet.demandes, recherche), tous = mondes(liste)
  const choisie = liste.find(v => fil(v) === (lecture.fil || lue)) ?? liste.find(aAccorder) ?? liste[0]
  const actif = choisie && fil(choisie)
  const monde = choisie && tous.find(m => m.nom === choisie.demande.message.ecran)
  const choisir = (id: string) => { situer(id); changer({ ...debut, fil: id }) }
  const noter = (id: string, etat: Statut, texte: string) => {
    situer(id)
    modifier(({ [id]: _, ...autres }) => texte ? { ...autres, [id]: { etat, texte } } : autres)
  }
  // Toucher une planete ouvre sa demande qui attend ; la retoucher passe a la lune suivante.
  const choisirMonde = (m: Monde) => {
    const montrees = lunes(m, actif ?? null), rang = montrees.findIndex(v => fil(v) === actif)
    choisir(fil(rang >= 0 ? montrees[(rang + 1) % montrees.length]! : montrees.find(aAccorder) ?? montrees[0]!))
  }

  async function decider(geste: GesteCarnet) {
    if (!choisie || !actif) return
    const etat = statut(choisie), motif = motifs[actif]
    const reponse = await agir(geste, actif, motif?.etat === etat ? motif.texte : '')
    if (!reponse) return
    noter(actif, etat, '')
    const message = choisie.demande.message
    const apres = filtrer(reponse.demandes, recherche), suivante = geste === 'Annuler' ? null : prochaine(apres, message.ecran)
    const voyage = mondes(apres).find(m => m.nom === message.ecran)?.anneau !== monde?.anneau
    const suite = suivante ? { fil: suivante, delai: sansWebGL() ? 0 : voyage ? VOYAGE : TOUR_DE_LUNE } : null
    // Une reponse tardive ne doit pas deplacer l'utilisateur s'il lit deja une autre demande.
    changer(avant => avant === lecture ? { fil: actif, dernier: message, suite } : avant)
  }
  useEffect(() => {
    const { suite } = lecture
    if (!suite) return
    const attente = setTimeout(() => changer(avant => avant === lecture ? { ...lecture, fil: suite.fil, suite: null } : avant), suite.delai)
    return () => clearTimeout(attente)
  }, [lecture])

  const { dernier } = lecture
  return <Ciel mondes={tous} ici={monde?.nom ?? null} choisie={actif ?? null} sobre={sobre} choisirMonde={choisirMonde} choisir={choisir}>
    {dernier && carnet.message && <div role="status" className="jv-retour rig-panneau">
      <IconeCarnet nom="accord" /><span>{carnet.message}</span><span>« {extrait(dernier.texte)} »</span>
      {actif !== dernier.fil && liste.some(v => fil(v) === dernier.fil) && <button type="button" onClick={() => choisir(dernier.fil)}>Relire</button>}
    </div>}
    {choisie && actif && monde ? <Panneau key={actif + choisie.demande.etat} vue={choisie} monde={monde} limite={limite} bloque={bloque}
      commence={motifs[actif]} noter={texte => noter(actif, statut(choisie), texte)} agir={geste => void decider(geste)} choisir={choisir} /> :
      !bloque && <p className="jv-vide rig-panneau">{recherche ? <>Aucune demande trouvée. <button type="button" onClick={effacer}>Effacer la recherche</button></> :
        'Aucune demande du chat pour l’instant.'}</p>}
  </Ciel>
}
