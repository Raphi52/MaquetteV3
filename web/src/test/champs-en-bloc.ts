// OU SONT POSES LES CHAMPS A REMPLIR, lu dans les SOURCES (plan-3f307c79, lot 8, 31/12/2026) : pour src/test/allure.test.ts. L'allure veut
// chaque champ dans un bloc teinte (composants/Mosaique.tsx). Un champ peut etre loin de son bloc (une fonction `champ(…)`, un composant <Saisie>,
// un groupe donne a MosaiqueDe) : on remonte du champ a ses parents, puis a chaque endroit qui emploie la fonction ou le composant qui le
// porte, dans tout le projet, jusqu'a un bloc ou jusqu'a la vue.

import { parseSync } from 'vite'
import { debutsDesSaisies } from './champs-saisis'

type Noeud = { type: string; [cle: string]: unknown }
const estNoeud = (v: unknown): v is Noeud => typeof v === 'object' && v !== null && typeof (v as Noeud).type === 'string'

interface Endroit { fichier: string; parents: readonly Noeud[] }
interface ChampLu extends Endroit { nom: string; saisie: boolean }

/** Les composants qui posent un bloc autour de ce qu'on leur donne ; ceux qui en posent un par leurs enfants se reconnaissent seuls. */
const BLOCS = new Set(['Bloc', 'MosaiqueDe'])
/** Les sections d'une forme posent leurs blocs elles-memes, sauf `sansCadre` : leur bloc est alors celui de qui les appelle (formes/commun.tsx). */
const SECTIONS = new Set(['Sections', 'SectionsEnBlocs'])
/** La recherche, les colonnes et les cases d'une liste : les outils communs a toutes les listes, qui restent des listes. */
const OUTILS_DE_LISTE = new Set(['BarreListe', 'ColonnesFiltres', 'ListeModerne'])
/** Rien ne s'y remplit : un bouton, une piece jointe, une recherche, un champ cache. */
const TYPES_LIBRES = ['button', 'submit', 'reset', 'file', 'hidden', 'search']
/** Une vue : on n'en remonte pas. */
const estVue = (nom: string) => /^(Ecran|Forme)[A-Z]/.test(nom)

const nomDe = (chemin: string) => /(\w+)\.tsx$/.exec(chemin)?.[1] ?? chemin
const nomDeBalise = (n: Noeud) => String(((n.openingElement as Noeud).name as Noeud).name ?? '')
const attribut = (n: Noeud, nom: string): Noeud | null | undefined => {
  const a = ((n.openingElement as Noeud).attributes as Noeud[]).find((x) => x.type === 'JSXAttribute' && (x.name as Noeud).name === nom)
  return a && (a.value as Noeud | null)
}
/** Tous les textes ecrits dans un noeud : className={`rig-bloc ${…}`} compris. */
const textes = (n: unknown): string => (Array.isArray(n) ? n.map(textes).join(' ') : !estNoeud(n) ? ''
  : n.type === 'Literal' ? String(n.value) : n.type === 'TemplateElement' ? String((n.value as { cooked: string }).cooked)
    : Object.values(n).filter((v) => typeof v === 'object').map(textes).join(' '))
const classes = (n: Noeud) => { const c = attribut(n, 'className'); return c ? textes(c).split(/\s+/) : [] }

/** Le nom de ce que ce noeud declare : une fonction, un composant, un morceau d'ecran range dans une constante. */
const declare = (n: Noeud): string | null => (n.type === 'FunctionDeclaration' || (n.type === 'VariableDeclarator' && (n.id as Noeud).type === 'Identifier')
  ? String((n.id as Noeud).name) : null)

/** Les noms que lie un parametre, deplie ou non. */
const nomsLies = (n: unknown): string[] => (!estNoeud(n) ? []
  : n.type === 'Identifier' ? [String(n.name)]
    : n.type === 'ObjectPattern' ? (n.properties as Noeud[]).flatMap((p) => nomsLies(p.value ?? p.argument))
      : n.type === 'ArrayPattern' ? (n.elements as unknown[]).flatMap(nomsLies)
        : nomsLies(n.left ?? n.argument))
/** Une fonction qui nomme ainsi l'un de ses parametres : ce nom, chez elle, n'est plus celui du dehors. */
const prendEnParametre = (n: Noeud, nom: string) => /Function/.test(n.type) && Array.isArray(n.params) && n.params.some((p) => nomsLies(p).includes(nom))

/** « Vue » → les champs a remplir qu'elle pose hors d'un bloc et hors d'un tableau, chacun une fois (« Fichier : champ »). */
export function champsHorsBloc(sources: Readonly<Record<string, string>>): Record<string, string[]> {
  const champs: ChampLu[] = []
  const emplois = new Map<string, Endroit[]>()
  const imports = new Map<string, Map<string, string>>()
  const debuts = new Map(Object.entries(sources).map(([c, t]) => [c, debutsDesSaisies(c, t)]))

  const lire = (n: Noeud, fichier: string, parents: readonly Noeud[]) => {
    if (n.type === 'ImportDeclaration') {
      for (const s of n.specifiers as Noeud[]) imports.get(fichier)!.set(String((s.local as Noeud).name), nomDe(`${String((n.source as Noeud).value).replace(/^.*\//, '')}.tsx`))
      return
    }
    const parent = parents.at(-1)
    if ((n.type === 'Identifier' || n.type === 'JSXIdentifier') && parent && !(declare(parent) !== null && parent.id === n) && parent.type !== 'JSXClosingElement'
        && !(parent.type === 'MemberExpression' && parent.property === n) && !(parent.type === 'Property' && parent.key === n && !parent.shorthand)) {
      const cle = String(n.name)
      emplois.set(cle, [...emplois.get(cle) ?? [], { fichier, parents }])
    }
    if (n.type === 'JSXElement') {
      const balise = nomDeBalise(n), type = attribut(n, 'type'), nomme = attribut(n, 'aria-label') ?? attribut(n, 'placeholder')
      if (/^(input|select|textarea)$/.test(balise) || (/^[a-z]/.test(balise) && attribut(n, 'contentEditable') !== undefined)) {
        if (!TYPES_LIBRES.includes(type ? textes(type) : '')) champs.push({ fichier, parents, saisie: debuts.get(fichier)!.has((n.openingElement as Noeud).start as number), nom: `${balise}${nomme ? ` « ${textes(nomme).trim()} »` : ''}` })
      }
    }
    const suite = [...parents, n]
    for (const v of Object.values(n)) for (const e of Array.isArray(v) ? v : [v]) if (estNoeud(e)) lire(e, fichier, suite)
  }
  for (const [chemin, texte] of Object.entries(sources)) {
    const { program, errors } = parseSync(chemin.replace(/^.*\//, ''), texte)
    if (errors.length > 0) throw new Error(`${chemin} ne se lit pas : ${errors[0]!.message}`)
    imports.set(chemin, new Map())
    lire(program as unknown as Noeud, chemin, [])
  }

  /** Les endroits qui emploient ce nom, declare dans ce fichier : le fichier lui-meme et ceux qui l'importent. */
  const emploisDe = (nom: string, fichier: string) => (emplois.get(nom) ?? []).filter((e) => e.fichier === fichier || imports.get(e.fichier)?.get(nom) === nomDe(fichier))
  /** Ce composant pose-t-il ses enfants dans un bloc ? */
  const encadre = new Map<string, boolean>()
  const encadreSesEnfants = (nom: string): boolean => {
    if (!encadre.has(nom)) {
      encadre.set(nom, false)
      encadre.set(nom, (emplois.get('children') ?? []).some((e) => {
        const i = e.parents.findIndex((p) => declare(p) === nom)
        return i >= 0 && e.parents.slice(i).some(poseUnBloc)
      }))
    }
    return encadre.get(nom)!
  }
  const poseUnBloc = (p: Noeud): boolean => {
    if (p.type !== 'JSXElement') return false
    const balise = nomDeBalise(p)
    return BLOCS.has(balise) || (SECTIONS.has(balise) && attribut(p, 'sansCadre') === undefined) || classes(p).includes('rig-bloc') || (/^[A-Z]/.test(balise) && encadreSesEnfants(balise))
  }

  /** Les vues ou ce champ arrive sans avoir passe un bloc ni un tableau. */
  const vuesSansBloc = (e: Endroit, vus: Set<Noeud>, dejaSaisie: boolean): string[] => {
    const saisie = dejaSaisie || e.parents.some((p) => p.type === 'JSXOpeningElement' && debuts.get(e.fichier)!.has(p.start as number))
    for (const p of [...e.parents].reverse()) {
      if (poseUnBloc(p) || (p.type === 'JSXElement' && (nomDeBalise(p) === 'table' || (!saisie && classes(p).includes('rig-criteres'))))) return []
      const nom = declare(p)
      if (nom === null) continue
      if (vus.has(p)) return []
      vus.add(p)
      // Un nom declare dans une fonction ne vaut que dans elle : chaque ecran a son petit `champ(…)`.
      const autour = e.parents.slice(0, e.parents.indexOf(p)).filter((x) => x.type === 'BlockStatement').at(-1)
      const suite = estVue(nom) ? [] : (autour ? (emplois.get(nom) ?? []).filter((x) => x.parents.includes(autour)) : emploisDe(nom, e.fichier))
        .filter((x) => !x.parents.includes(p) && !x.parents.some((f) => f !== autour && prendEnParametre(f, nom)))
      return suite.length > 0 ? suite.flatMap((x) => vuesSansBloc(x, vus, saisie)) : [estVue(nom) ? nom : nomDe(e.fichier)]
    }
    return [nomDe(e.fichier)]
  }
  const trouves: Record<string, string[]> = {}
  for (const c of champs.filter((x) => !OUTILS_DE_LISTE.has(nomDe(x.fichier)))) {
    for (const vue of new Set(vuesSansBloc(c, new Set(), c.saisie))) (trouves[vue] ??= []).push(`${nomDe(c.fichier)} : ${c.nom}`)
  }
  return trouves
}
