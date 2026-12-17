// LE FOND DE L'ACCUEIL, UN PAR THEME (/draft conv-2630, 16/12/2026 : « je garde tout, mets un fond par theme »).
// Les neuf premiers sont calcules (matieres.ts) : six matieres, dont trois reviennent dans une autre teinte.
// Les vingt suivants (conv-2681, 17/12/2026 : « plein de choix hallucinants artistiquement ») sont des tableaux vivants :
// une peinture de wwwroot/fonds/ que tableau.ts anime. Aucun theme ne partage son image avec un autre.
// Les codes sont ceux de ThemesRig (AccueilEtat.cs) : themes.test.ts verifie que chacun a son fond.

export type Matiere = 'lagon' | 'prairie' | 'papier' | 'marbre' | 'soie' | 'encre'

/** Les couleurs d'une matiere, par nom d'uniforme ; une liste devient un tableau dans le dessin. */
export type Teintes = Record<string, string | string[]>

export interface FondCalcule { matiere: Matiere, teintes: Teintes }

type Couple = [number, number]

/** Ce qui vit dans un tableau, et de combien. Les zones (l'eau, ce qui luit) sont peintes dans son image de relief. */
export interface Vie {
  /** Le glissement du premier plan quand la souris traverse la page, en hauteurs de page. */
  relief: number
  /** Les rides de l'eau, et la hauteur de l'horizon qui leur donne leur perspective (0 en bas, 1 en haut). */
  eau?: number
  horizon?: number
  /** Le balancement des feuillages clairs et proches. */
  vent?: number
  /** Ce qui luit : sa lumiere respire, il ondule, la nacre change de reflet, les etoiles scintillent (et filent). */
  lueur?: number
  onde?: number
  irise?: number
  etoiles?: number
  /** L'or, le cristal : la couleur et la force de la lumiere qu'ils accrochent quand la souris passe. */
  or?: [string, number]
  /** Une brume qui glisse au loin : sa couleur et sa force. */
  brume?: [string, number]
  /** Des rais de lumiere, et le point de la peinture d'ou ils tombent. */
  rayons?: [string, number]
  source?: Couple
  /** Ce qui vole dans l'air : `chute` en hauteurs de page par seconde, `taille` du grain le plus proche. */
  vol?: { sorte: 'lumiere' | 'petale' | 'feuille', nombre: number, taille: number, couleurs: [string, string], chute: Couple }
}

export type Fond = FondCalcule | { matiere: 'tableau', vie: Vie }

const tableau = (vie: Vie): Fond => ({ matiere: 'tableau', vie })

const EAU = { eau1: '#CCF1E0', eau2: '#80D9D1', eau3: '#30ADB6', eau4: '#087496', eau5: '#04547D' }

export const FONDS: Record<string, Fond> = {
  // Marbre blanc veine d'or ; l'or est celui du theme clair.
  clair: { matiere: 'marbre', teintes: { pierre: '#F9F7F5', nuage: '#CCCED2', ombre: '#E7E4E0', veine: '#A3A6AC', fissure: '#80828A', or1: '#8F601C', or2: '#F5C666', eclat: '#FFF2C2' } },
  // Soie bleu nuit.
  sombre: { matiere: 'soie', teintes: { fond: '#030612', corps: '#081130', lustre: '#304D99', eclat: '#C7DBFF', contre: '#141C4D' } },
  // Encres indigo, bleu canard et corail dans l'eau claire.
  violet: { matiere: 'encre', teintes: { encre1: '#1F30CC', encre2: '#0AB3C2', encre3: '#FF8066' } },
  // Prairie au soleil couchant.
  orange: { matiere: 'prairie', teintes: {} },
  // Papier decoupe, du bordeaux au creme.
  argile: { matiere: 'papier', teintes: { feuilles: ['#26080F', '#4A0E1A', '#741825', '#A32D32', '#CC5044', '#E67A5C', '#F2A680', '#F9CCAA', '#FBE7CF'] } },
  // Le meme lagon, sur un sable rose.
  barbie: { matiere: 'lagon', teintes: { ...EAU, sable1: '#F3C3D0', sable2: '#FDE0E7', mouille: '#D794A9' } },
  // Marbre rose, veines d'or rose.
  petale: { matiere: 'marbre', teintes: { pierre: '#FCF3F3', nuage: '#E2C9CE', ombre: '#F3E1E3', veine: '#C2A0A8', fissure: '#A27F88', or1: '#A0525F', or2: '#F0B5A6', eclat: '#FFEDE4' } },
  // Encre noire et rose vif.
  rosenoir: { matiere: 'encre', teintes: { encre1: '#14101A', encre2: '#FF2D87', encre3: '#FF8FC0' } },
  // Soie framboise.
  framboise: { matiere: 'soie', teintes: { fond: '#12040C', corps: '#330B22', lustre: '#99305F', eclat: '#FFD1E5', contre: '#4D1438' } },

  // ---------------- Les tableaux vivants ----------------
  // Le jour.
  // Un cerisier pleureur centenaire au-dessus d'un etang, dans la brume du matin.
  sakura: tableau({ relief: .022, eau: .6, horizon: .50, vent: 1, brume: ['#F4ECEE', .40], vol: { sorte: 'petale', nombre: 70, taille: .034, couleurs: ['#F7C3D2', '#FFF0F3'], chute: [.026, -.042] } }),
  // Une voute de glycines que le soleil traverse.
  glycine: tableau({ relief: .026, vent: 1.1, brume: ['#F7F2FB', .30], rayons: ['#FFF3DC', .26], source: [.56, 1.15], vol: { sorte: 'petale', nombre: 44, taille: .030, couleurs: ['#CDB2EA', '#F3EAFB'], chute: [.016, -.036] } }),
  // Une mer de nuages au lever du jour.
  nuages: tableau({ relief: .026, onde: .9, lueur: .16, brume: ['#FFDCC8', .45] }),
  // Des dunes au petit matin, le sable souffle sur les cretes.
  dunes: tableau({ relief: .020, or: ['#FFB778', .22], brume: ['#FFC7A0', .34], vol: { sorte: 'lumiere', nombre: 150, taille: .012, couleurs: ['#FFC48E', '#FFE6C8'], chute: [.115, .010] } }),
  // Le coeur d'un glacier.
  glacier: tableau({ relief: .026, eau: .7, horizon: .34, lueur: .13, or: ['#E2F8FF', .13] }),
  // Un etang aux nympheas, peint au couteau.
  nympheas: tableau({ relief: .016, eau: .55, horizon: .82, vent: .9, or: ['#FFE9C4', .20] }),
  // Un plafond rocaille : stuc dore et ciel ouvert.
  fresque: tableau({ relief: .026, or: ['#FFDF9A', .60], brume: ['#FFF3E4', .26] }),
  // Porcelaine blanche, jardin au bleu de cobalt, fleurs en relief.
  porcelaine: tableau({ relief: .014, or: ['#FFF1CC', .50] }),
  // Celadon brise, repare a l'or.
  kintsugi: tableau({ relief: .010, or: ['#FFDE95', .85] }),
  // Un paravent a la feuille d'or.
  paravent: tableau({ relief: .012, or: ['#FFE08A', .42] }),

  // La nuit.
  // Laque noire, nacre et poudre d'or.
  laque: tableau({ relief: .010, or: ['#FFE7B8', .70], irise: .13 }),
  // Une nature morte hollandaise.
  bouquet: tableau({ relief: .020, vent: .55, or: ['#FFDDB4', .26], vol: { sorte: 'lumiere', nombre: 46, taille: .012, couleurs: ['#FFD9A0', '#FFEFD6'], chute: [.006, .008] } }),
  // Des plumes de paon.
  paon: tableau({ relief: .018, vent: .45, or: ['#B8E6B8', .55], irise: .05 }),
  // L'interieur d'une geode d'amethyste.
  amethyste: tableau({ relief: .022, lueur: .22, or: ['#F0E2FF', .55] }),
  // Des erables rouges au-dessus d'une eau noire.
  automne: tableau({ relief: .022, eau: .65, horizon: .44, vent: 1, lueur: .12, brume: ['#6A3A2C', .22], vol: { sorte: 'feuille', nombre: 34, taille: .044, couleurs: ['#C22A1E', '#F0872E'], chute: [.022, -.046] } }),
  // Une foret ancienne ; le soleil entre dans la brume.
  foret: tableau({ relief: .024, eau: .9, horizon: .50, vent: .8, rayons: ['#FFD68E', .34], source: [.90, 1.02], brume: ['#C9C79A', .16], vol: { sorte: 'lumiere', nombre: 90, taille: .013, couleurs: ['#FFE3A0', '#FFF6DC'], chute: [.006, .010] } }),
  // Une vague a contre-jour.
  vague: tableau({ relief: .024, eau: .9, horizon: .40, onde: .9, or: ['#FFC670', .38], vol: { sorte: 'lumiere', nombre: 120, taille: .014, couleurs: ['#FFBE74', '#FFE7C0'], chute: [-.034, .014] } }),
  // Une meduse dans le bleu profond.
  abysses: tableau({ relief: .026, onde: 1.5, lueur: .34, rayons: ['#7CC7EC', .20], source: [.48, 1.22], vol: { sorte: 'lumiere', nombre: 130, taille: .012, couleurs: ['#9CCFEA', '#E6F6FF'], chute: [.004, -.010] } }),
  // Une aurore sur un lac gele.
  aurore: tableau({ relief: .018, eau: .12, horizon: .47, onde: 1.5, lueur: .60, etoiles: .5 }),
  // La Voie lactee, et son reflet sur le sel.
  etoiles: tableau({ relief: .014, eau: .16, horizon: .42, etoiles: .9 }),
}

/** Le fond d'un theme ; un code inconnu prend celui du clair, comme ThemesRig.De. */
export const fondDe = (theme: string): Fond => FONDS[theme] ?? FONDS.clair!
