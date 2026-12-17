// CE QUE MONTRE CHAQUE GROUPE du nouvel accueil (conv-2630) : le meme contenu pour les sept matieres de cartes. Une
// carte dit ce qu'elle est (nom, detail), combien (nombre), de quoi c'est fait (morceaux) et ce qu'un clic ouvre (action).
// Fonctions pures : les cartes ne font que dessiner (Carte.tsx), la page tient le groupe montre (NouvelAccueil.tsx).

import type { AttenteVue, EcranAttendVue, NouvelAccueilVue, OperationVue } from '../types'
import type { NomIcone } from '../IconeMenu'

/** Un clic mene a un autre groupe de l'accueil, ou remonte un geste a la session (Pont/Accueil.cs, Agir). */
export type Action = { groupe: string } | { geste: string, valeur?: string }

export interface Morceau { id: string, nom: string, nombre: number, gravite: number }

export interface CarteAccueil {
  cle: string
  genre: 'famille' | 'type' | 'ecran' | 'info' | 'mesure'
  /** Le petit libelle au-dessus du nom, la ou la matiere en montre un (le dos du billet). */
  repere: string
  nom: string
  detail: string
  icone: { operation: string } | { ecran: string } | { dessin: NomIcone }
  /** La teinte du menu : rcs, jud, surv, compta. */
  domaine?: string
  nombre?: number
  /** Une mesure montre sa valeur telle quelle (« 4 / 11 ») au lieu d'un nombre. */
  valeur?: string
  morceaux: Morceau[]
  /** Un type : sa part de la famille, de 0 a 1. */
  part?: number
  /** Une mesure : ce qui est atteint et l'objectif, de 0 a 1 ; `tenu` quand l'objectif l'est. */
  atteint?: number
  objectif?: number
  tenu?: boolean
  presse?: boolean
  principale?: boolean
  action?: Action
  /** Ce que fait le clic, en toutes lettres. */
  faire?: string
  /** Un ecran du menu : son code et son etoile. */
  code?: string
  favori?: boolean
}

export interface Groupe { titre: string, detail: string, cartes: CarteAccueil[], page: number, pages: number }

/** Huit cartes au plus : deux rangees de quatre, toujours au meme endroit. Au-dela, les fleches tournent la page. */
export const CARTES_AU_PLUS = 8
/** Un domaine qui a plus d'operations que cela tient en UN bouton de la barre du bas (la comptabilite en a quinze). */
export const OPERATIONS_AU_PLUS = 7

export const NOM_DOMAINE: Readonly<Record<string, string>> = { rcs: 'Registre', jud: 'Tribunal', surv: 'Suivis', compta: 'Comptabilité' }
export const NOM_ETAT: Readonly<Record<number, string>> = { 3: 'à relancer', 2: 'à reprendre', 1: 'à traiter' }

const ICONE_FAMILLE: Readonly<Record<string, NomIcone>> = {
  arrivees: 'corbeille-arrivee', formalites: 'presse-papier-liste', notifications: 'cloche', das: 'feuilles', dca: 'histogramme',
  corrections: 'gomme', surveillances: 'jumelles', divers: 'formes',
}
const ICONE_MESURE: Readonly<Record<string, NomIcone>> = {
  'Dossiers traités': 'double-coche', 'Dossiers en cours': 'sablier', 'Hors délai légal': 'reveil', 'Rejets': 'feuille-barree',
  'Pièces numérisées': 'numerisation', 'Délai moyen': 'chronometre',
}
const ICONE_ACTUALITE: Readonly<Record<string, NomIcone>> = { 'act-fraude': 'triangle-alerte', 'act-panne': 'nuage-barre', 'act-procedure': 'liste-cochee', 'act-retabli': 'double-coche' }
const ICONE_VERBE: Readonly<Record<string, NomIcone>> = { 'a validé': 'double-coche', 'a déposé': 'feuille-depot', 'a ouvert': 'chemise-ouverte', 'a modifié': 'crayon-ligne' }

export const somme = (l: readonly { nombre: number }[]) => l.reduce((s, x) => s + x.nombre, 0)
/** « 1 dossier », « 22 dossiers ». */
export const compte = (n: number, nom: string) => `${n} ${nom}${n > 1 ? 's' : ''}`
const majuscule = (t: string) => t.charAt(0).toUpperCase() + t.slice(1)

/** Les espaces que la ligne ne doit pas couper : avant « : ; ? ! > / », apres « > / ». */
export const insecable = (t: string) => t.replace(/ ([:;?!»>≤/])/g, ' $1').replace(/([«>≤/]) /g, '$1 ')

/** Les dossiers par etat, le plus pressant d'abord : [gravite, nombre]. */
export function etats(morceaux: readonly Morceau[]): [number, number][] {
  return [3, 2, 1].map((g): [number, number] => [g, somme(morceaux.filter((m) => m.gravite === g))]).filter(([, n]) => n > 0)
}

export const totalEnAttente = (vue: NouvelAccueilVue) => vue.familles.reduce((s, f) => s + somme(f.attentes), 0)

const morceaux = (attentes: readonly AttenteVue[]): Morceau[] => attentes.map((a) => ({ id: a.id, nom: a.nom, nombre: a.nombre, gravite: a.gravite }))

function carteEcran(e: EcranAttendVue, domaine: string): CarteAccueil {
  const m = morceaux(e.attentes)
  return {
    cle: e.code, genre: 'ecran', repere: NOM_DOMAINE[domaine] ?? '', nom: e.nom, detail: majuscule(e.detail), icone: { ecran: e.code }, domaine, morceaux: m,
    ...(m.length ? { nombre: somme(m) } : {}), action: { geste: 'ouvrir', valeur: e.code }, faire: 'Ouvrir l\'écran', code: e.code, favori: e.favori,
  }
}

// ---------------- La barre du bas ----------------

/** `morceaux` : tout ce qui attend dans ses ecrans, pour l'anneau et le compteur de sa pastille. */
export interface BoutonOperation { groupe: string, nom: string, domaine: string, operation?: string, morceaux: Morceau[] }

const attendus = (o: OperationVue) => morceaux(o.ecrans.flatMap((e) => e.attentes))

/** Une operation par bouton ; un domaine trop fourni en a un seul, qui montre ses operations en cartes. */
export function boutonsOperations(vue: NouvelAccueilVue): BoutonOperation[] {
  const boutons: BoutonOperation[] = []
  for (const domaine of new Set(vue.operations.map((o) => o.domaine))) {
    const siennes = vue.operations.filter((o) => o.domaine === domaine)
    if (siennes.length > OPERATIONS_AU_PLUS) {
      boutons.push({ groupe: `dom:${domaine}`, nom: NOM_DOMAINE[domaine] ?? domaine, domaine, morceaux: siennes.flatMap(attendus) })
    } else {
      boutons.push(...siennes.map((o) => ({ groupe: `op:${o.nom}`, nom: o.nom, domaine, operation: o.nom, morceaux: attendus(o) })))
    }
  }
  return boutons
}

export interface Onglet { groupe: string, nom: string, nombre: number }

/** Les onglets au-dessus des operations. Les favoris n'ont le leur que s'il y en a, l'equipe que pour qui la voit. */
export function onglets(vue: NouvelAccueilVue): Onglet[] {
  return [
    { groupe: 'taches', nom: 'Mes tâches', nombre: vue.taches.length },
    ...(vue.favoris.length ? [{ groupe: 'favoris', nom: 'Favoris', nombre: vue.favoris.length }] : []),
    ...(vue.equipe ? [{ groupe: 'equipe', nom: 'Équipe', nombre: vue.equipe.length }] : []),
    { groupe: 'actualites', nom: 'Actualités', nombre: vue.actualites.length },
    { groupe: 'performance', nom: 'Performance', nombre: vue.mesures.length },
  ]
}

/** Le bouton de la barre a allumer : celui du groupe, ou celui du domaine qui le contient. */
export function boutonAllume(vue: NouvelAccueilVue, groupe: string): string {
  const [genre, nom] = decouper(groupe)
  if (genre !== 'op') return groupe.replace(/#\d+$/, '')
  return boutonsOperations(vue).some((b) => b.groupe === `op:${nom}`) ? `op:${nom}` : `dom:${vue.operations.find((o) => o.nom === nom)?.domaine ?? ''}`
}

/** Ou ramene le bouton de retour : une operation d'un domaine reuni revient a ses operations, le reste a l'accueil. */
export function retourDe(vue: NouvelAccueilVue, groupe: string): string {
  const [genre] = decouper(groupe)
  if (genre !== 'op') return ''
  const allume = boutonAllume(vue, groupe)
  return allume.startsWith('dom:') ? allume : ''
}

// ---------------- Les groupes ----------------
// Un groupe se nomme « genre:nom#page » : '' (les familles), 'fam:dca', 'op:DCA', 'dom:compta', 'taches#2'...

function decouper(groupe: string): [genre: string, nom: string, page: number] {
  const [corps = '', page] = groupe.split('#'), i = corps.indexOf(':')
  return i < 0 ? [corps, '', Number(page ?? 1)] : [corps.slice(0, i), corps.slice(i + 1), Number(page ?? 1)]
}

function contenu(vue: NouvelAccueilVue, groupe: string): Omit<Groupe, 'page' | 'pages'> {
  const [genre, nom] = decouper(groupe)
  if (genre === 'fam') {
    const famille = vue.familles.find((f) => f.code === nom)
    if (!famille) return { titre: '', detail: '', cartes: [] }
    const total = somme(famille.attentes), sigle = famille.nom === famille.nom.toUpperCase()
    return {
      titre: famille.nom, detail: compte(total, 'dossier'),
      cartes: famille.attentes.map((a) => ({
        cle: a.id, genre: 'type', repere: NOM_ETAT[a.gravite] ?? '', nom: a.nom, morceaux: morceaux([a]), nombre: a.nombre, part: a.nombre / Math.max(1, total),
        detail: `${Math.round(a.nombre / Math.max(1, total) * 100)} % des ${sigle ? famille.nom : famille.nom.toLowerCase()}`,
        icone: { dessin: ICONE_FAMILLE[famille.code] ?? 'feuille' }, action: { geste: 'alerte', valeur: a.id }, faire: 'Ouvrir',
      })),
    }
  }
  if (genre === 'op') {
    const operation = vue.operations.find((o) => o.nom === nom), attend = somme(operation?.ecrans.flatMap((e) => e.attentes) ?? [])
    return {
      titre: nom, detail: operation ? `${compte(operation.ecrans.length, 'écran')}${attend ? `, ${attend} en attente` : ''}` : '',
      cartes: operation?.ecrans.map((e) => carteEcran(e, operation.domaine)) ?? [],
    }
  }
  if (genre === 'dom') {
    const siennes = vue.operations.filter((o) => o.domaine === nom)
    return {
      titre: NOM_DOMAINE[nom] ?? nom, detail: compte(siennes.length, 'opération'),
      cartes: siennes.map((o) => ({
        cle: o.nom, genre: 'ecran', repere: NOM_DOMAINE[nom] ?? '', nom: o.nom, detail: compte(o.ecrans.length, 'écran'), icone: { operation: o.nom }, domaine: nom,
        morceaux: [], action: { groupe: `op:${o.nom}` }, faire: 'Voir les écrans',
      })),
    }
  }
  if (genre === 'favoris') {
    const domaine = (code: string) => vue.operations.find((o) => o.ecrans.some((e) => e.code === code))?.domaine ?? 'rcs'
    return { titre: 'Favoris', detail: 'tes écrans étoilés', cartes: vue.favoris.map((e) => carteEcran(e, domaine(e.code))) }
  }
  if (genre === 'taches') {
    return {
      titre: 'Mes tâches du jour', detail: '',
      cartes: vue.taches.map((t) => ({
        cle: t.id, genre: 'info', repere: NOM_ETAT[t.gravite] ?? 'À jour', nom: t.nom, detail: majuscule(t.detail), morceaux: [], presse: t.gravite === 3,
        icone: { dessin: t.gravite === 3 ? 'sirene' : t.gravite === 2 ? 'crayon-ligne' : t.gravite === 1 ? 'sablier' : 'double-coche' },
        action: { geste: 'tache', valeur: t.id }, faire: 'Ouvrir',
      })),
    }
  }
  if (genre === 'equipe') {
    return {
      titre: 'Équipe', detail: 'derniers gestes',
      cartes: (vue.equipe ?? []).map((g, i) => ({
        cle: `${g.agent}-${i}`, genre: 'info', repere: majuscule(g.depuis), nom: g.agent, detail: `${g.verbe} ${g.objet}, ${g.depuis}`, morceaux: [],
        icone: { dessin: ICONE_VERBE[g.verbe] ?? 'feuille' },
      })),
    }
  }
  if (genre === 'actualites') {
    return {
      titre: 'Actualités', detail: vue.actualites.length ? '' : 'aucune en ce moment',
      cartes: [
        ...vue.actualites.map((a, i): CarteAccueil => ({
          cle: `${a.titre}-${i}`, genre: 'info', repere: a.type, nom: a.titre, detail: a.message, morceaux: [], presse: a.filet === 'act-fraude',
          icone: { dessin: ICONE_ACTUALITE[a.filet] ?? 'journal' },
        })),
        { cle: 'rediger', genre: 'info', repere: 'Actualités', nom: 'Écrire une actualité', detail: 'Elle s\'affiche chez tout le greffe', icone: { dessin: 'plume' }, morceaux: [], principale: true, action: { geste: 'rediger' }, faire: 'Écrire' },
      ],
    }
  }
  if (genre === 'performance') {
    return {
      titre: 'Performance', detail: '',
      cartes: vue.mesures.map((m) => ({
        cle: m.libelle, genre: 'mesure', repere: m.libelle, nom: m.libelle, valeur: m.valeur, morceaux: [], atteint: Math.min(1, m.part / 100), objectif: Math.min(1, m.objectif / 100),
        tenu: m.statut === 'ok', detail: `${m.objectifTexte.replace(/^obj\. ?/, 'objectif ').replace('<=', '≤')}, ${m.statut === 'ok' ? 'tenu' : 'pas encore'}`,
        icone: { dessin: ICONE_MESURE[m.libelle] ?? 'jauge' },
      })),
    }
  }
  return {
    titre: '', detail: '',
    cartes: vue.familles.map((f) => ({
      cle: f.code, genre: 'famille', repere: 'En attente', nom: f.nom, detail: '', icone: { dessin: ICONE_FAMILLE[f.code] ?? 'feuille' }, morceaux: morceaux(f.attentes), nombre: somme(f.attentes),
      action: { groupe: `fam:${f.code}` }, faire: 'Voir les types',
    })),
  }
}

/** Toutes les cartes d'un groupe, sans pages : ce que les volets du dock mettent en lignes (Dock.tsx). */
export const cartesDe = (vue: NouvelAccueilVue, groupe: string): CarteAccueil[] => contenu(vue, groupe).cartes

/** Le groupe demande, a la page demandee. Un groupe qui n'existe plus (famille traitee, droit retire) rend les familles. */
export function groupeDe(vue: NouvelAccueilVue, demande: string): Groupe & { groupe: string } {
  const tout = contenu(vue, demande)
  if (demande && !tout.cartes.length && !/^(taches|equipe|performance)/.test(demande)) return groupeDe(vue, '')
  const pages = Math.max(1, Math.ceil(tout.cartes.length / CARTES_AU_PLUS)), page = Math.min(Math.max(1, decouper(demande)[2]), pages)
  return { ...tout, groupe: demande, page, pages, cartes: tout.cartes.slice((page - 1) * CARTES_AU_PLUS, page * CARTES_AU_PLUS) }
}

/** Le groupe voisin, par les fleches : d'abord les pages du groupe, puis les groupes du meme rang. */
export function voisin(vue: NouvelAccueilVue, demande: string, sens: 1 | -1): string {
  const { page, pages } = groupeDe(vue, demande), corps = demande.replace(/#\d+$/, ''), [genre] = decouper(corps)
  if (page + sens >= 1 && page + sens <= pages) return page + sens === 1 ? corps : `${corps}#${page + sens}`
  const reuni = retourDe(vue, corps)
  const rang = genre === 'fam' ? vue.familles.map((f) => `fam:${f.code}`)
    : genre === 'op' && reuni ? vue.operations.filter((o) => `dom:${o.domaine}` === reuni).map((o) => `op:${o.nom}`)
      : onglets(vue).some((o) => o.groupe === corps) ? onglets(vue).map((o) => o.groupe)
        : ['', ...boutonsOperations(vue).map((b) => b.groupe)]
  const suivant = rang[(Math.max(0, rang.indexOf(corps)) + sens + rang.length) % rang.length] ?? ''
  const dernieres = groupeDe(vue, suivant).pages
  return sens < 0 && dernieres > 1 ? `${suivant}#${dernieres}` : suivant
}

/** Quatre par rangee des sept cartes, trois pour cinq ou six : des rangees pleines et des cartes de meme largeur. */
export const colonnes = (cartes: number) => [0, 1, 2, 3, 4, 3, 3, 4, 4][Math.min(8, cartes)] || 1
