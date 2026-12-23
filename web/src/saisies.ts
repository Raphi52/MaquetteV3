// LES SAISIES GARDEES, VUES DE LA PAGE (SOC-030, 22/12/2026, conv-3081). Le C# fait foi (Pont/SaisiesServeur.cs) : il les lit au serveur a
// l'ouverture, les partage entre les fenetres et envoie ce qui change. Ici, une copie : Application.tsx l'ouvre AVANT de monter le moindre
// ecran, parce qu'un ecran nait avec sa saisie (src/plan/ecransGardes.ts), et y depose chaque changement (src/brouillons.tsx).
//
// Et le format de ce qui est garde : du JSON, plus Set, Map et Date (`ranger`, `deranger`).

import { appeler, ecouter } from './pont'

/** Une saisie gardee (Pont/SaisiesServeur.cs, SaisieDuPoste) ; le : son dernier changement. */
export interface SaisieDuPoste { ecran: string; contexte: string; contenu: string; le: string }

/** Ce que le C# annonce (Pont ChangementSaisie). `jugee` : le serveur la refuse (`refus` dit pourquoi) ou la garde de nouveau (null). */
export interface ChangementSaisie {
  page: string; quoi: 'posee' | 'effacee' | 'jugee'; ecran: string; contexte: string; contenu: string | null; le: string; refus: string | null
}

const cle = (ecran: string, contexte: string) => `${ecran}\n${contexte}`

export class DepotSaisies {
  /** Le nom de cette page : ce qu'elle a depose lui revient par le C#, elle le sait deja. */
  private readonly page = crypto.randomUUID()
  private readonly gardees = new Map<string, SaisieDuPoste>()

  private constructor(lues: readonly SaisieDuPoste[]) {
    for (const s of lues) this.gardees.set(cle(s.ecran, s.contexte), s)
  }

  /** Lit ce que le C# garde. Un echec laisse l'application marcher sans : elle s'ouvre comme si rien n'etait garde. */
  static async ouvrir(): Promise<DepotSaisies> {
    try {
      return new DepotSaisies(await appeler<SaisieDuPoste[]>('Saisies.Lire'))
    } catch (erreur) {
      console.error('[saisies] lecture en echec', erreur)
      return new DepotSaisies([])
    }
  }

  prendre(ecran: string, contexte: string): SaisieDuPoste | undefined {
    return this.gardees.get(cle(ecran, contexte))
  }

  /** Depose l'etat d'une saisie ; null : finie, videe ou abandonnee. Rien ne part si rien n'a change. */
  deposer(ecran: string, contexte: string, contenu: string | null, toutDeSuite = false): void {
    const k = cle(ecran, contexte)
    if ((this.gardees.get(k)?.contenu ?? null) === contenu) return
    if (contenu === null) this.gardees.delete(k)
    else this.gardees.set(k, { ecran, contexte, contenu, le: new Date().toISOString() })
    appeler<void>('Saisies.Deposer', this.page, ecran, contexte, contenu, toutDeSuite)
      .catch((erreur: unknown) => console.error('[saisies] depot en echec', erreur))
  }

  /** Les changements venus d'une autre fenetre ou du serveur, une fois cette copie mise a jour. */
  ecouter(prevenir: (c: ChangementSaisie) => void): () => void {
    return ecouter('saisies', (valeur) => {
      const c = valeur as ChangementSaisie
      if (c.page === this.page) return
      if (c.quoi === 'effacee') this.gardees.delete(cle(c.ecran, c.contexte))
      else if (c.quoi === 'posee' && c.contenu !== null) this.gardees.set(cle(c.ecran, c.contexte), { ...c, contenu: c.contenu })
      prevenir(c)
    })
  }
}

// ---- Le format ----

/** Ce qui n'est pas du JSON s'ecrit { "$": son genre, v: sa valeur }. Un objet de l'ecran qui porte deja la cle « $ » est ecrit ainsi lui aussi. */
type Marque = { $: 'Set' | 'Map' | 'Date' | 'rien' | 'objet'; v?: unknown }

/** Une valeur qui ne se garde pas : un fichier, un element de page, une fonction, un objet qui se contient lui-meme. */
const Ecartee = Symbol('ecartee')

/** Rend la valeur prete pour JSON.stringify ; `ecarte` est appelee pour chaque morceau laisse de cote. Undefined : rien a garder. */
export function ranger(valeur: unknown, ecarte: () => void): unknown {
  const parents = new Set<object>()
  const un = (v: unknown): unknown => {
    if (v === null || typeof v === 'string' || typeof v === 'boolean') return v
    if (typeof v === 'number') return Number.isFinite(v) ? v : Ecartee
    if (v === undefined) return { $: 'rien' } satisfies Marque
    if (typeof v !== 'object' || parents.has(v)) return Ecartee
    if (v instanceof Date) return Number.isNaN(v.getTime()) ? Ecartee : { $: 'Date', v: v.toISOString() } satisfies Marque
    parents.add(v)
    try {
      if (Array.isArray(v)) return liste(v)
      if (v instanceof Set) return { $: 'Set', v: liste([...v]) } satisfies Marque
      if (v instanceof Map) {
        return { $: 'Map', v: [...v].map((paire) => paire.map(un)).filter((paire) => garde(!paire.includes(Ecartee))) } satisfies Marque
      }
      const forme: unknown = Object.getPrototypeOf(v)
      if (forme !== Object.prototype && forme !== null) return Ecartee
      const objet = Object.fromEntries(Object.entries(v).filter(([, x]) => x !== undefined).map(([k, x]) => [k, un(x)]).filter(([, x]) => garde(x !== Ecartee)))
      return '$' in objet ? { $: 'objet', v: objet } satisfies Marque : objet
    } finally { parents.delete(v) }
  }
  const garde = (oui: boolean): boolean => { if (!oui) ecarte(); return oui }
  const liste = (v: unknown[]) => v.map(un).filter((x) => garde(x !== Ecartee))
  const rangee = un(valeur)
  return garde(rangee !== Ecartee) ? rangee : undefined
}

/** L'inverse de `ranger`. Leve sur une marque inconnue : la saisie vient d'une version qui en sait plus. */
export function deranger(valeur: unknown): unknown {
  if (Array.isArray(valeur)) return valeur.map(deranger)
  if (typeof valeur !== 'object' || valeur === null) return valeur
  const objet = (o: object) => Object.fromEntries(Object.entries(o).map(([k, x]) => [k, deranger(x)]))
  if (!('$' in valeur)) return objet(valeur)
  const { $: genre, v } = valeur as Marque
  switch (genre) {
    case 'rien': return undefined
    case 'Date': return new Date(v as string)
    case 'Set': return new Set(deranger(v) as unknown[])
    case 'Map': return new Map(deranger(v) as [unknown, unknown][])
    case 'objet': return objet(v as object)
    default: throw new Error(`Valeur gardee d'un genre inconnu : ${String(genre)}`)
  }
}
