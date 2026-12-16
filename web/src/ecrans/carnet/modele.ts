// LES DEMANDES DU CHAT JARVITEL dans le carnet (demande du 14/12/2026, conv-2487) : « ou je vois ce qui a ete fait,
// pourquoi, avec option de revert ? ». Les donnees viennent de Pont/CarnetJarvitel.cs : chaque bug ou envie reconnu
// par Autowin dans la barre Jarvitel, et ce qu'il a change, lu dans git (commits marques « (conv-N) »).
//
// Rangement retenu le 16/12/2026 (conv-2629, « la 1 avec des lunes ») : un ecran de RIG est une planete, une demande
// est une de ses lunes, et la planete tourne sur l'anneau de sa demande la plus pressee.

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

/** Une demande lancee dont les commits sont dans le depot est faite : c'est git qui le dit, pas le carnet. */
export type Statut = DemandeCarnet['etat'] | 'Faite'
export const libelles: Record<Statut, string> = {
  AAccorder: 'En attente d’accord', Lancee: 'Correction en cours', Faite: 'Modification faite', Refusee: 'Refusée', Annulee: 'Annulée',
}
export const fil = (v: VueDemande) => v.demande.message.fil
export const statut = (v: VueDemande): Statut => v.demande.etat === 'Lancee' && v.commits.length ? 'Faite' : v.demande.etat
export const aAccorder = (v: VueDemande) => v.demande.etat === 'AAccorder'

/** Les anneaux, du plus presse (pres de Jarvitel) au plus calme. Un ecran sans rien de tel reste a l'ecart. */
export const anneaux = ['AAccorder', 'Lancee', 'Faite'] as const
export type Anneau = typeof anneaux[number]
export const nomsDesAnneaux: Record<Anneau, string> = { AAccorder: 'À accorder', Lancee: 'Correction en cours', Faite: 'Faites' }

export interface Monde { nom: string, demandes: VueDemande[], anneau: Anneau | null }

/** Les ecrans dans l'ordre de leur demande la plus recente (celui de la liste recue). */
export function mondes(liste: VueDemande[]): Monde[] {
  const parEcran = new Map<string, VueDemande[]>()
  for (const v of liste) {
    const ecran = v.demande.message.ecran
    parEcran.set(ecran, [...(parEcran.get(ecran) ?? []), v])
  }
  return Array.from(parEcran, ([nom, demandes]) =>
    ({ nom, demandes, anneau: anneaux.find(a => demandes.some(v => statut(v) === a)) ?? null }))
}

const ordre: Statut[] = ['AAccorder', 'Lancee', 'Faite', 'Refusee', 'Annulee']
const suites: Record<Statut, [string, string]> = {
  AAccorder: ['à accorder', 'à accorder'], Lancee: ['en cours', 'en cours'], Faite: ['faite', 'faites'],
  Refusee: ['refusée', 'refusées'], Annulee: ['annulée', 'annulées'],
}
/** « 1 à accorder », « 2 faites »… : le decompte sous le nom d'une planete. */
export function decompte(monde: Monde): { etat: Statut, texte: string }[] {
  return ordre.flatMap(etat => {
    const n = monde.demandes.filter(v => statut(v) === etat).length
    return n ? [{ etat, texte: n + ' ' + suites[etat][n > 1 ? 1 : 0] }] : []
  })
}

/** Au-dela, les lunes d'une planete se confondraient : les autres demandes restent dans la liste du panneau. */
export const LUNES_AU_PLUS = 10

/** Les demandes montrees en lunes : celles qui vivent encore, puis les plus recentes ; toujours celle qu'on lit. */
export function lunes(monde: Monde, choisie: string | null): VueDemande[] {
  const rang = (v: VueDemande) => fil(v) === choisie ? -1 : Math.min(2, ordre.indexOf(statut(v)))
  const gardees = new Set(monde.demandes.map((v, i) => [rang(v), i, v] as const)
    .sort((a, b) => a[0] - b[0] || a[1] - b[1]).slice(0, LUNES_AU_PLUS).map(x => x[2]))
  return monde.demandes.filter(v => gardees.has(v))
}

/** La demande a lire apres une decision : la suivante du meme ecran, puis celle des ecrans suivants, en boucle. */
export function prochaine(liste: VueDemande[], ecran: string): string | null {
  const tous = mondes(liste)
  const depart = Math.max(0, tous.findIndex(m => m.nom === ecran))
  for (const m of [...tous.slice(depart), ...tous.slice(0, depart)]) {
    const v = m.demandes.find(aAccorder)
    if (v) return fil(v)
  }
  return null
}

const normaliser = (texte: string) => texte.trim().toLowerCase().normalize('NFD').replace(/\p{M}/gu, '')
export function filtrer(liste: VueDemande[], recherche: string): VueDemande[] {
  const mot = normaliser(recherche)
  return !mot ? liste : liste.filter(v => {
    const m = v.demande.message
    return normaliser([m.fil, m.texte, m.ecran, m.agent, v.demande.pourquoi, libelles[statut(v)]].join(' ')).includes(mot)
  })
}

/** Le debut du titre du fil, sans le prefixe « Jarvitel · ecran · » (Pont/ChatJarvitel.cs, Titre). */
export function extrait(texte: string) {
  const ligne = texte.trim().replace(/\s+/g, ' ')
  if (ligne.length <= 40) return ligne
  const coupe = ligne.lastIndexOf(' ', 40)
  return ligne.slice(0, coupe > 20 ? coupe : 40).replace(/[ ,;:]+$/, '') + '…'
}
