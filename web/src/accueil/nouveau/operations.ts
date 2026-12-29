// CE QUE LE DOCK ET LES WIDGETS LISENT DANS LA VUE (Pont/NouvelAccueil.cs) : un bouton du dock par operation du terrain, ses
// ecrans et ce qui y attend. Fonctions pures : Dock.tsx, EnAttente.tsx et contenus.tsx dessinent.

import type { AttenteVue, EcranAttendVue, NouvelAccueilVue, OperationVue } from '../types'

/** Un clic remonte un geste a la session (Pont/Accueil.cs, Agir). */
/** L'entree d'une operation qui ouvre son ecran sur un groupe (EntreeMenu.Groupe) : son code et son operation. */
export interface EntreeOuverte { code: string, operation: string }
export interface Action { geste: string, valeur?: string | EntreeOuverte }

/** Un type de dossiers en attente. `gravite` : 3 a relancer, 2 a reprendre, 1 a traiter. */
export interface Morceau { id: string, nom: string, nombre: number, gravite: number }

/** Une ligne du premier volet : un ecran ; dans un bouton qui reunit un domaine, une operation et ses ecrans. */
export interface LigneDock {
  cle: string
  nom: string
  detail: string
  /** Absente d'un outil : la boite a outils montre ses objets (illustrationsDock.tsx, OBJETS_OUTILS). */
  icone?: { operation: string } | { ecran: string }
  morceaux: Morceau[]
  /** Absent d'une operation : elle ne s'ouvre pas, elle montre ses ecrans. */
  ouvrir?: Action
  favori?: boolean
  ecrans?: LigneDock[]
}

/** `morceaux` : tout ce qui attend dans ses ecrans, pour l'anneau et le compteur de sa pastille. `outils` : pas une operation, un
 *  seul volet de choix (boiteAOutils). */
export interface BoutonDock { cle: string, nom: string, domaine: string, operation?: string, outils?: true, morceaux: Morceau[], lignes: LigneDock[] }

/** Un domaine qui a plus d'operations que cela tient en UN bouton (la comptabilite en a quinze). */
export const OPERATIONS_AU_PLUS = 7

const NOM_DOMAINE: Readonly<Record<string, string>> = { rcs: 'Registre', jud: 'Tribunal', surv: 'Suivis', compta: 'Comptabilité' }
/** La teinte de chaque etat (classes na-relancer, na-reprendre, na-traiter). */
export const TEINTE_ETAT: Readonly<Record<number, string>> = { 3: 'relancer', 2: 'reprendre', 1: 'traiter' }

export const somme = (l: readonly { nombre: number }[]) => l.reduce((s, x) => s + x.nombre, 0)
/** « 1 dossier », « 22 dossiers ». */
export const compte = (n: number, nom: string) => `${n} ${nom}${n > 1 ? 's' : ''}`
export const majuscule = (t: string) => t.charAt(0).toUpperCase() + t.slice(1)

/** Les espaces que la ligne ne doit pas couper : avant « : ; ? ! > / », apres « > / ». */
export const insecable = (t: string) => t.replace(/ ([:;?!»>≤/])/g, '\u00a0$1').replace(/([«>≤/]) /g, '$1\u00a0')

/** Les dossiers par etat, le plus pressant d'abord : [gravite, nombre]. */
export function etats(morceaux: readonly Morceau[]): [number, number][] {
  return [3, 2, 1].map((g): [number, number] => [g, somme(morceaux.filter((m) => m.gravite === g))]).filter(([, n]) => n > 0)
}

export const totalEnAttente = (vue: NouvelAccueilVue) => vue.familles.reduce((s, f) => s + somme(f.attentes), 0)

const morceaux = (attentes: readonly AttenteVue[]): Morceau[] => attentes.map((a) => ({ id: a.id, nom: a.nom, nombre: a.nombre, gravite: a.gravite }))
const attendus = (o: OperationVue) => morceaux(o.ecrans.flatMap((e) => e.attentes))

// Une entree a groupe (« Ordonnances du juge-commissaire », EntreeMenu.Groupe) renvoie son operation avec le code : l'ecran s'ouvre filtre.
const ligneEcran = (e: EcranAttendVue): LigneDock => ({
  cle: e.code, nom: e.nom, detail: majuscule(e.detail), icone: { ecran: e.code }, morceaux: morceaux(e.attentes),
  ouvrir: { geste: 'ouvrir', valeur: e.operation ? { code: e.code, operation: e.operation } : e.code }, favori: e.favori,
})

/** LA BOITE A OUTILS, au bout de la barre (demande du 22/12/2026, conv-3082) : une seule icone pour ce qui regle le poste de l'agent,
 *  l'apparence de RIG et ses scanners. Le code de cet ecran vient du C# (VueApplication.EcranParametres), sinon il n'y est pas. */
export function boiteAOutils(ecranScanners: string | undefined): BoutonDock {
  const choix = (cle: string, nom: string, detail: string, ouvrir: Action): LigneDock => ({ cle, nom, detail, morceaux: [], ouvrir })
  return {
    cle: 'outils', nom: 'Boîte à outils', domaine: 'outils', outils: true, morceaux: [],
    lignes: [
      choix('apparence', 'Apparence', 'Thème, icônes, panneaux, taille des textes et des icônes', { geste: 'panneauTuiles' }),
      ...(ecranScanners ? [choix('scanners', 'Scanners et imprimantes', 'Choisir son scanner, chercher les appareils', { geste: 'ouvrir', valeur: ecranScanners })] : []),
    ],
  }
}

/** Une operation par bouton ; un domaine trop fourni en a un seul, dont les lignes sont ses operations. */
export function boutonsDuDock(vue: NouvelAccueilVue): BoutonDock[] {
  return [...new Set(vue.operations.map((o) => o.domaine))].flatMap((domaine): BoutonDock[] => {
    const siennes = vue.operations.filter((o) => o.domaine === domaine)
    if (siennes.length <= OPERATIONS_AU_PLUS) return siennes.map((o) => ({ cle: o.nom, nom: o.nom, domaine, operation: o.nom, morceaux: attendus(o), lignes: o.ecrans.map(ligneEcran) }))
    return [{
      cle: domaine, nom: NOM_DOMAINE[domaine] ?? domaine, domaine, morceaux: siennes.flatMap(attendus),
      lignes: siennes.map((o) => ({ cle: o.nom, nom: o.nom, detail: compte(o.ecrans.length, 'écran'), icone: { operation: o.nom }, morceaux: [], ecrans: o.ecrans.map(ligneEcran) })),
    }]
  })
}
