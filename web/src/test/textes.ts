// LES TEXTES QUI NE SE LISENT PAS (conv-3290, 30/12/2026 : « les textes sont plus petits et moins lisibles ») : aucun sous 13 px, meme dans
// la plus petite fenetre. Lit `font-size` et la taille de `font`, et suit les jetons de rig-charte.css jusqu'a leur plus petite valeur.
import { lireDepot } from './feuille'

interface Regle { selecteur: string, declarations: string[] }

/** Les regles d'une feuille, imbriquees comprises (rig-listes.css) : une regle imbriquee porte le selecteur de sa mere devant le sien. */
function regles(css: string): Regle[] {
  const toutes: Regle[] = []
  const pile: Regle[] = []
  let texte = ''
  for (const c of css.replace(/\/\*[\s\S]*?\*\//g, '')) {
    if (c === '{') {
      const mere = pile.at(-1), ici = texte.replace(/\s+/g, ' ').trim()
      const regle = { selecteur: mere && !mere.selecteur.startsWith('@') ? `${mere.selecteur} ${ici}` : ici, declarations: [] }
      pile.push(regle); toutes.push(regle)
    } else if (c === '}' || c === ';') {
      if (texte.trim() !== '') pile.at(-1)?.declarations.push(texte.trim())
      if (c === '}') pile.pop()
    } else { texte += c; continue }
    texte = ''
  }
  return toutes
}

/** Un texte coupe a un separateur, hors parentheses. */
function couper(texte: string, separateur: string): string[] {
  const morceaux = ['']
  let profondeur = 0
  for (const c of texte) {
    if (c === '(') profondeur++
    if (c === ')') profondeur--
    if (c === separateur && profondeur === 0) morceaux.push('')
    else morceaux[morceaux.length - 1] += c
  }
  return morceaux.map((m) => m.trim()).filter(Boolean)
}

/** La plus petite taille qu'une valeur puisse prendre, en px ; null si elle ne se lit pas. */
function auPire(valeur: string, jetons: ReadonlyMap<string, readonly string[]>): number | null {
  const v = valeur.trim()
  const px = /^(\d*\.?\d+)px$/.exec(v)
  if (px) return Number(px[1])
  const appel = /^([a-z]+)\((.*)\)$/s.exec(v)
  if (!appel) return null
  const [, nom, dedans] = appel as unknown as [string, string, string]
  if (nom === 'var') {
    const [jeton, repli] = couper(dedans, ',')
    // Un jeton pose plusieurs fois (l'echelle --u d'une scene et de son affichage a plat) vaut sa pire valeur : ne garder que la derniere
    // laissait passer 8,6 px dans une petite fenetre d'enveloppes (31/12/2026). Une valeur illisible rend le tout illisible.
    // Un jeton redefini d'apres un autre qui revient a lui ne tourne pas en rond : sorti de la carte, il est illisible a ce second passage.
    const autres = new Map(jetons); autres.delete(jeton!)
    const suites = (jetons.get(jeton!) ?? (repli === undefined ? [] : [repli])).map((suite) => auPire(suite, autres))
    return suites.length === 0 || suites.includes(null) ? null : Math.min(...(suites as number[]))
  }
  if (nom === 'calc') {
    const facteurs = couper(dedans, '*')
    if (facteurs.length === 1) return auPire(dedans, jetons)
    const nombre = facteurs.find((f) => /^\d*\.?\d+$/.test(f)), taille = facteurs.find((f) => f !== nombre)
    const base = facteurs.length === 2 && taille ? auPire(taille, jetons) : null
    return base === null || nombre === undefined ? null : base * Number(nombre)
  }
  const parts = couper(dedans, ',').map((p) => auPire(p, jetons))
  if (nom === 'clamp') return parts[0] ?? null
  const lues = parts.filter((p) => p !== null)
  // max() vaut au moins sa plus grande part lue ; min(), si une part ne se lit pas, peut descendre plus bas.
  if (nom === 'max') return lues.length > 0 ? Math.max(...lues) : null
  return nom === 'min' && lues.length === parts.length ? Math.min(...lues) : null
}

/** La taille dans une declaration `font` ou `font-size` ; null pour une autre declaration ou une taille qui suit son parent (em, %, inherit). */
function tailleEcrite(declaration: string): string | null {
  const [, propriete, valeur] = /^(font|font-size)\s*:\s*([\s\S]+)$/.exec(declaration) ?? []
  if (!propriete) return null
  const taille = propriete === 'font-size' ? valeur!
    : couper(valeur!.replace(/\s*\/\s*/g, '/'), ' ').map((m) => couper(m, '/')[0]!).find((m) => /^(?:[\d.]+[a-z%]+|(?:var|calc|clamp|min|max)\()/.test(m))
  return !taille || /^(?:[\d.]+(?:r?em|%)|inherit|unset|initial|smaller|larger)$/.test(taille.replace(/\s*!important$/, '')) ? null : taille.replace(/\s*!important$/, '')
}

/** Les textes sous `plancher` px d'un css (« selecteur : taille »), une taille illisible comprise. */
export function petitsTextes(css: string, selecteurs?: readonly (string | RegExp)[], plancher = 13): string[] {
  const jetons = new Map<string, string[]>()
  for (const m of `${lireDepot('wwwroot/rig-charte.css')}\n${css}`.replace(/\/\*[\s\S]*?\*\//g, '').matchAll(/(--[\w-]+)\s*:\s*([^;{}]+);/g)) jetons.set(m[1]!, [...(jetons.get(m[1]!) ?? []), m[2]!])
  const choisies = regles(css).filter((r) => !selecteurs || selecteurs.some((s) => (typeof s === 'string' ? r.selecteur.includes(s) : s.test(r.selecteur))))
  const tailles = choisies.flatMap((r) => r.declarations.map(tailleEcrite).filter((t) => t !== null).map((ecrite) => ({ selecteur: r.selecteur, ecrite, px: auPire(ecrite, jetons) })))
  // Un controle qui ne lit rien serait vert pour toujours.
  if (tailles.length === 0) throw new Error(`Aucune taille de texte lue${selecteurs ? ` pour ${selecteurs.join(', ')}` : ''}.`)
  return tailles.filter((t) => t.px === null || t.px < plancher).map((t) => `${t.selecteur} : ${t.ecrite}${t.px === null ? ' (illisible)' : ` = ${Math.round(t.px * 100) / 100} px`}`)
}

/** Les memes, dans une feuille du depot : petitsTextesDe('wwwroot/rig-listes.css', ['.rig-lm-table']). */
export const petitsTextesDe = (feuille: string, selecteurs?: readonly (string | RegExp)[], plancher?: number) => petitsTextes(lireDepot(feuille), selecteurs, plancher)
