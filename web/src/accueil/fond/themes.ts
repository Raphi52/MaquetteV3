// LE FOND DE L'ACCUEIL, UN PAR THEME (/draft conv-2630, 16/12/2026 : « je garde tout, mets un fond par theme »).
// Six matieres ont ete retenues (lagon, prairie, papier decoupe, marbre, soie, encre) ; l'application a neuf themes.
// Trois matieres reviennent donc une fois, dans une autre teinte : aucun theme ne partage son image avec un autre.
// Les codes sont ceux de ThemesRig (AccueilEtat.cs) : themes.test.ts verifie que chacun a son fond.

export type Matiere = 'lagon' | 'prairie' | 'papier' | 'marbre' | 'soie' | 'encre'

/** Les couleurs d'une matiere, par nom d'uniforme ; une liste devient un tableau dans le dessin. */
export type Teintes = Record<string, string | string[]>

export interface Fond { matiere: Matiere, teintes: Teintes }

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
}

/** Le fond d'un theme ; un code inconnu prend celui du clair, comme ThemesRig.De. */
export const fondDe = (theme: string): Fond => FONDS[theme] ?? FONDS.clair!
