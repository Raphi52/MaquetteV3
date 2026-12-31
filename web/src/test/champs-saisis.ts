// D'OU VIENT LA VALEUR DE CHAQUE CHAMP A REMPLIR, lu dans les SOURCES (plan-faba250a, lot 13, 23/12/2026) : pour src/saisiesGardees.test.ts.
// Chercher value={etat} ne suffit pas : Jarvitel montrait `texte`, calcule depuis l'etat `brouillons`, et le controle ne le voyait pas. On
// remonte donc, dans le fichier, de la valeur montree jusqu'a ce qui la porte : un etat de la page (useState, useRef), un crochet qui garde
// (useBrouillon...), un parametre du composant (la valeur vient de son appelant, ou du C#). Une condition ou un indice ne porte pas la valeur.

import { parseSync } from 'vite'

type Noeud = { type: string; [cle: string]: unknown }
const estNoeud = (v: unknown): v is Noeud => typeof v === 'object' && v !== null && typeof (v as Noeud).type === 'string'
const enfants = (n: Noeud): Noeud[] => Object.values(n).flatMap((v) => (Array.isArray(v) ? v : [v])).filter(estNoeud)

type Porteur = 'garde' | 'etat' | 'parametre' | 'crochet' | 'aucun'
/** `nom` : ce qui porte la valeur ; le libelle du champ si rien ne la porte (porteur « aucun »). */
export interface Champ { porteur: Porteur; nom: string; repere?: true }
/** Les noms qu'un bloc declare. `rang` : la place dans un crochet qui rend [valeur, poser]. Un parametre dont on sait d'ou il vient
 *  (`lignes.map((l) => …)`) porte cette valeur-la. */
type Portee = Map<string, { valeur: Noeud | null; parametre: boolean; rang: number }>

const GARDE = /^(useBrouillon|useRepere|useFicheModifiee|useSession|useSaisieDeSession)$/
const ETAT = /^(useState|useReducer|useRef)$/
/** `checked` d'abord : la `value` d'une case dit laquelle, pas si elle est cochee. */
const VALEURS = ['checked', 'value', 'valeur', 'defaultChecked', 'defaultValue']
/** Rien ne s'y remplit : un bouton, une piece jointe (jamais gardee), une recherche, un champ cache. */
const TYPES_LIBRES = ['button', 'submit', 'reset', 'file', 'hidden', 'search']
const estFonction = (n: Noeud) => /Function/.test(n.type)

/** Les noms d'un motif ({ a, b: { c } }, [d, e]) et leur rang dans un tableau. */
function noms(motif: Noeud | null, rang = 0): [string, number][] {
  switch (motif?.type) {
    case 'Identifier': return [[motif.name as string, rang]]
    case 'ArrayPattern': return (motif.elements as (Noeud | null)[]).flatMap((e, i) => noms(e, i))
    case 'ObjectPattern': return (motif.properties as Noeud[]).flatMap((p) => noms((p.value ?? p.argument) as Noeud, rang))
    case 'AssignmentPattern': return noms(motif.left as Noeud, rang)
    case 'RestElement': return noms(motif.argument as Noeud, rang)
    default: return []
  }
}

/** Ce que ce bloc declare lui-meme, sans entrer dans les blocs dessous. */
function porteeDe(n: Noeud, parent?: Noeud): Portee {
  const portee: Portee = new Map()
  const appele = parent?.type === 'CallExpression' && (parent.callee as Noeud).type === 'MemberExpression' ? (parent.callee as Noeud) : null
  const parcourue = appele && /^(map|flatMap)$/.test(String((appele.property as Noeud).name)) ? (appele.object as Noeud) : null
  ;((Array.isArray(n.params) ? n.params : []) as Noeud[]).forEach((p, i) => {
    for (const [nom, rang] of noms(p)) portee.set(nom, { valeur: i === 0 ? parcourue : null, parametre: true, rang })
  })
  const instructions = (Array.isArray(n.body) ? n.body : []) as Noeud[]
  for (const i of instructions.map((x) => (x.type === 'ExportNamedDeclaration' && estNoeud(x.declaration) ? x.declaration : x))) {
    if (i.type === 'FunctionDeclaration') portee.set((i.id as Noeud).name as string, { valeur: i, parametre: false, rang: 0 })
    if (i.type !== 'VariableDeclaration') continue
    for (const d of i.declarations as Noeud[]) for (const [nom, rang] of noms(d.id as Noeud)) portee.set(nom, { valeur: d.init as Noeud | null, parametre: false, rang })
  }
  return portee
}

/** Le rang du bloc le plus proche qui declare ce nom ; -1 : aucun de ce fichier. */
const porteeOu = (nom: string, portees: Portee[]) => portees.map((p) => p.has(nom)).lastIndexOf(true)

/** Ce que cette fonction rend. */
function retours(n: Noeud): Noeud[] {
  if (n.type === 'ReturnStatement') return estNoeud(n.argument) ? [n.argument] : []
  return enfants(n).filter((e) => !estFonction(e)).flatMap(retours)
}

function origines(n: Noeud | null | undefined, portees: Portee[], vus: ReadonlySet<Noeud> = new Set()): Champ[] {
  if (!n || vus.has(n)) return []
  const suite = new Set([...vus, n])
  const de = (...fils: unknown[]) => fils.flat().filter(estNoeud).flatMap((f) => origines(f, portees, suite))
  switch (n.type) {
    case 'Identifier': {
      const nom = n.name as string
      const i = porteeOu(nom, portees)
      const d = portees[i]?.get(nom)
      if (!d) return []
      if (d.parametre && !d.valeur) return [{ porteur: 'parametre', nom }]
      const crochet = d.valeur?.type === 'CallExpression' ? String((d.valeur.callee as Noeud).name) : ''
      if (GARDE.test(crochet)) return [{ porteur: 'garde', nom, ...(crochet === 'useRepere' && { repere: true as const }) }]
      if (ETAT.test(crochet)) return d.rang === 0 ? [{ porteur: 'etat', nom }] : []
      if (/^use[A-Z]/.test(crochet) && crochet !== 'useMemo') return [{ porteur: 'crochet', nom }]
      return origines(d.valeur, portees.slice(0, i + 1), suite)
    }
    case 'MemberExpression': {
      const champ = n.computed ? '' : '.' + String((n.property as Noeud).name)
      return de(n.object).map((o) => (o.porteur === 'parametre' ? { ...o, nom: o.nom + champ } : o))
    }
    case 'CallExpression': return de((n.callee as Noeud).type === 'MemberExpression' ? (n.callee as Noeud).object : n.callee, n.arguments)
    case 'ConditionalExpression': {
      const branches = de(n.consequent, n.alternate)
      return branches.length > 0 ? branches : de(n.test)   // traites ? 'a' : 'b' : la condition EST la valeur
    }
    case 'LogicalExpression': return n.operator === '&&' ? de(n.right) : de(n.left, n.right)
    case 'Property': return de(n.value)
    case 'Literal': case 'JSXElement': return []
    case 'FunctionDeclaration': case 'FunctionExpression': case 'ArrowFunctionExpression': {
      const corps = n.body as Noeud
      const siens = porteeDe(n)
      // Les parametres d'une petite fonction du fichier disent QUEL champ, pas d'ou il vient.
      return (corps.type === 'BlockStatement' ? retours(corps) : [corps]).flatMap((r) => origines(r, [...portees, siens, porteeDe(corps)], suite))
        .filter((o) => o.porteur !== 'parametre' || !siens.has(o.nom.split('.')[0]!))
    }
    default: return de(enfants(n))
  }
}

/** Chaque champ a remplir de ce fichier, avec ce qui porte sa valeur. Un composant (<Champ valeur=…>) compte s'il rend la frappe (changer, onChange). */
export const champsDe = (chemin: string, texte: string): Champ[] => lireChamps(chemin, texte).libres

/** Ou commence, dans le texte, chaque champ que l'agent REMPLIT : sa valeur est gardee (useBrouillon...), pas seulement un repere (un critere, un onglet). */
export const debutsDesSaisies = (chemin: string, texte: string): ReadonlySet<number> => lireChamps(chemin, texte).saisies

function lireChamps(chemin: string, texte: string): { libres: Champ[]; saisies: Set<number> } {
  const { program, errors } = parseSync(chemin.replace(/^.*\//, ''), texte)
  if (errors.length > 0) throw new Error(`${chemin} ne se lit pas : ${errors[0]!.message}`)
  const champs: Champ[] = [], saisies = new Set<number>()
  const lireBalise = (n: Noeud, portees: Portee[]) => {
    const balise = String((n.name as Noeud).name ?? '')
    const attributs = new Map((n.attributes as Noeud[]).filter((a) => a.type === 'JSXAttribute').map((a) => {
      const v = a.value as Noeud | null
      return [String((a.name as Noeud).name), v?.type === 'JSXExpressionContainer' ? (v.expression as Noeud) : v]
    }))
    const litteral = (nom: string) => (attributs.has(nom) ? attributs.get(nom)?.value ?? (attributs.get(nom) === null ? true : undefined) : undefined)
    const natif = /^(input|textarea|select)$/.test(balise) || (/^[a-z]/.test(balise) && attributs.has('contentEditable'))
    const compose = /^[A-Z]/.test(balise) && [...attributs.keys()].some((a) => /^(onChange|onInput|changer|poser)$/.test(a))
    if (!natif && !compose) return
    // <input {...commun} />, ou `commun` est un objet du fichier.
    const etales = (n.attributes as Noeud[]).filter((a) => a.type === 'JSXSpreadAttribute' && (a.argument as Noeud).type === 'Identifier')
      .map((a) => (a.argument as Noeud).name as string).map((nom) => portees[porteeOu(nom, portees)]?.get(nom)?.valeur)
    const etalee = etales.flatMap((v) => (v?.type === 'ObjectExpression' ? (v.properties as Noeud[]) : []))
      .find((p) => VALEURS.includes(String((p.key as Noeud | undefined)?.name)))
    if (TYPES_LIBRES.includes(String(litteral('type'))) || litteral('readOnly') === true || litteral('disabled') === true) return
    const trouvees = origines(VALEURS.map((v) => attributs.get(v)).find((v) => v) ?? (etalee?.value as Noeud | undefined), portees)
    if (trouvees.some((o) => o.porteur === 'garde' && !o.repere)) saisies.add(n.start as number)
    if (trouvees.some((o) => o.porteur === 'garde')) return
    // Les etats d'abord : ce sont eux qui se perdent.
    const etats = trouvees.filter((o) => o.porteur === 'etat')
    if (trouvees.length > 0) champs.push(...(etats.length > 0 ? etats : trouvees))
    else if (natif) champs.push({ porteur: 'aucun', nom: String(litteral('aria-label') ?? litteral('placeholder') ?? balise) })
  }
  const parcourir = (n: Noeud, portees: Portee[], parent?: Noeud) => {
    const dedans = n.type === 'Program' || n.type === 'BlockStatement' || estFonction(n) ? [...portees, porteeDe(n, parent)] : portees
    if (n.type === 'JSXOpeningElement') lireBalise(n, dedans)
    for (const e of enfants(n)) parcourir(e, dedans, n)
  }
  parcourir(program as unknown as Noeud, [])
  return { libres: champs, saisies }
}
