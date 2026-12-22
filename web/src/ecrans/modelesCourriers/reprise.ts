// CE QUE L'AGENT A CHANGE DANS UNE LETTRE, garde quand le programme se ferme (plan-faba250a, lot 6 ; EcranModelesCourriers.tsx). Jamais la lettre : ses
// seuls morceaux changes, avec la version sur laquelle ils ont ete ecrits. Rouverte, la lettre est relue et ils s'y reposent. Un collegue a enregistre une
// version entre-temps ? L'ancienne se relit au serveur, et ce qui a change de chaque cote se reunit : ses paragraphes restent, ceux de l'agent aussi.

/** Les morceaux [de, de + retires[ du depart sont remplaces par ceux de l'agent. */
export interface Changement { de: number; retires: number; mis: string[] }

export interface LettreGardee {
  code: string
  /** La version du modele que l'agent modifiait, et le nombre de ses morceaux : un autre decoupage ne se relirait pas. */
  version: number
  morceaux: number
  changements: Changement[]
  /** Le rang de chaque paragraphe (Editeur.rangs), pour que la lettre rouverte compte les memes changements. */
  rangs: (number | null)[]
  /** La version que l'agent a remise dans la lettre, sans rien y changer. */
  remise?: number
}

/** La lettre coupee a chaque fin de bloc ; recollee, elle est la meme au caractere pres. */
export const couper = (corps: string): string[] => corps.split(/(?<=<\/(?:p|li|ul|ol|div|td|tr|table|h[1-6])>)/i)

/** Ce qui change de `avant` a `apres`, au plus fin : une suite remplacee par autant de morceaux se lit un par un. */
export function comparer(avant: readonly string[], apres: readonly string[]): Changement[] {
  let debut = 0
  while (debut < avant.length && debut < apres.length && avant[debut] === apres[debut]) debut++
  let fin = 0
  while (fin < avant.length - debut && fin < apres.length - debut && avant[avant.length - 1 - fin] === apres[apres.length - 1 - fin]) fin++
  const a = avant.slice(debut, avant.length - fin)
  const b = apres.slice(debut, apres.length - fin)
  // La plus longue suite commune : commun[i][j] pour a depuis i et b depuis j.
  const commun = Array.from({ length: a.length + 1 }, () => new Uint32Array(b.length + 1))
  for (let i = a.length - 1; i >= 0; i--) {
    for (let j = b.length - 1; j >= 0; j--) {
      commun[i]![j] = a[i] === b[j] ? commun[i + 1]![j + 1]! + 1 : Math.max(commun[i + 1]![j]!, commun[i]![j + 1]!)
    }
  }
  const changements: Changement[] = []
  let i = 0
  let j = 0
  while (i < a.length || j < b.length) {
    if (i < a.length && j < b.length && a[i] === b[j]) { i++; j++; continue }
    const [i0, j0] = [i, j]
    while ((i < a.length || j < b.length) && !(i < a.length && j < b.length && a[i] === b[j])) {
      if (j >= b.length || (i < a.length && commun[i + 1]![j]! >= commun[i]![j + 1]!)) i++
      else j++
    }
    const mis = b.slice(j0, j)
    if (mis.length === i - i0) mis.forEach((m, k) => changements.push({ de: debut + i0 + k, retires: 1, mis: [m] }))
    else changements.push({ de: debut + i0, retires: i - i0, mis })
  }
  return changements
}

export function appliquer(depart: readonly string[], changements: readonly Changement[]): string[] {
  const lettre: string[] = []
  let ici = 0
  for (const c of changements) {
    lettre.push(...depart.slice(ici, c.de), ...c.mis)
    ici = c.de + c.retires
  }
  return [...lettre, ...depart.slice(ici)]
}

const seTouchent = (a: Changement, b: Changement) => a.de < b.de + b.retires && b.de < a.de + a.retires

/**
 * Les changements de l'agent et ceux du collegue, faits sur le meme depart. Un passage change des deux cotes garde le texte de l'agent, et
 * `croises` le dit : c'est a l'agent de comparer. Deux ajouts au meme endroit restent tous les deux, celui du collegue d'abord.
 */
export function reunir(agent: readonly Changement[], collegue: readonly Changement[]): { changements: Changement[]; croises: boolean } {
  const egal = (a: Changement, b: Changement) => a.de === b.de && a.retires === b.retires && a.mis.join('') === b.mis.join('')
  const gardes = collegue.filter((c) => !agent.some((a) => egal(a, c) || seTouchent(a, c)))
  const croises = collegue.some((c) => agent.some((a) => !egal(a, c) && seTouchent(a, c)))
  const tous = [...gardes.map((c) => ({ c, rang: 0 })), ...agent.map((c) => ({ c, rang: 1 }))]
  // A la meme place, un ajout passe avant ce qui remplace le morceau suivant.
  tous.sort((x, y) => x.c.de - y.c.de || Number(x.c.retires > 0) - Number(y.c.retires > 0) || x.rang - y.rang)
  return { changements: tous.map((t) => t.c), croises }
}
