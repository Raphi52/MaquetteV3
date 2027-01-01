// CE QUI EST INSCRIT AU DOSSIER, POUR TOUTE UNE SAISIE (lot 16 du plan-30d57fd7, 25/12/2026) : la lecture (EcranGenere.Choix), et les regles qui relient une ligne inscrite
// (un dirigeant, un etablissement) aux lignes des listes de l'ecran (ListeEditable.tsx) et a ses cases. RIEN DE CE QUE L'AGENT CHOISIT N'EST GARDE ICI : « Dupont part » est une
// ligne de « Dirigeants qui partent », comme s'il l'avait tapee. La saisie gardee, le lot et l'ecrivain n'en savent rien de plus.
// Le descripteur dit tout (ChampEcran.Inscrits, Pont/EcransGeneres/Descripteur.cs) ; l'affichage est dans InscritsDuDossier.tsx.

import { createContext, useEffect, useState } from 'react'
import { appeler } from '../../pont'
import type { ChampEcranVue, ChoixEcranVue, CodeVue, DescripteurEcranVue, GesteInscritVue, InscritVue, MarcheEcranVue } from '../../plan/types'
import { ecrireLignes, lireLignes, type LigneEditable } from './lignes'

export const ChoixDuDossier = createContext<ChoixEcranVue | null>(null)

const avecChoix = (d: DescripteurEcranVue) =>
  d.parametres.some((c) => !!c.listeDeCodes)
  || [...d.marches, ...d.sections].some((m) => m.champs.some((c) => !!c.listeDeCodes || (c.inscrits?.length ?? 0) > 0 || Object.keys(c.listesColonnes ?? {}).length > 0))

/** Les inscrits du dossier de la demande saisie, relus quand elle change ; null : l'ecran n'en a pas, ou ils ne sont pas encore lus. */
export function useChoixDuDossier(d: DescripteurEcranVue, demande: string, dossier: string): ChoixEcranVue | null {
  const [choix, poser] = useState<ChoixEcranVue | null>(null)
  const utile = avecChoix(d)
  const [n, g] = [demande.trim(), dossier.trim()]
  useEffect(() => {
    if (!utile) return
    let actuel = true
    // Le temps de finir de taper le numero.
    const minuteur = setTimeout(() => {
      appeler<ChoixEcranVue>('EcranGenere.Choix', d.code, n, g).then(
        (r) => { if (actuel) poser(r) },
        (e: unknown) => { if (actuel) poser({ dossier: null, motif: e instanceof Error ? e.message : String(e), inscrits: {}, listes: {} }) })
    }, 300)
    return () => { actuel = false; clearTimeout(minuteur) }
  }, [utile, d.code, n, g])
  return choix
}

const pareil = (a: string | undefined, b: string | undefined) => (a ?? '').trim().toLocaleLowerCase('fr') === (b ?? '').trim().toLocaleLowerCase('fr')

/** Ce qu'une colonne recoit de l'inscrit. */
const valeurDe = (regle: string, i: InscritVue) => (regle.startsWith('@') || regle.startsWith('~') ? i.donnees[regle.slice(1)] ?? '' : regle)

const codesDe = (ligne: LigneEditable, colonne: string) => (ligne[colonne] ?? '').split('+').map((x) => x.trim()).filter((x) => x !== '')

/** Ce geste est offert a cet inscrit (« Nouveau représentant permanent » : une personne morale) ; sans libelle, la source se montre et rien ne s'y choisit. */
export const offert = (g: GesteInscritVue, i: InscritVue) => g.libelle !== '' && (!g.si || pareil(i.donnees[g.si[0]!], g.si[1]))

/** La ligne porte ce geste pour cet inscrit : toutes les colonnes qui le designent disent la meme chose ; celles que l'agent corrige (« ~ ») ne comptent pas. */
export const porte = (ligne: LigneEditable, g: GesteInscritVue, i: InscritVue) =>
  Object.entries(g.remplit).every(([c, regle]) => regle.startsWith('~') || (c === g.cumule ? codesDe(ligne, c).includes(regle) : pareil(ligne[c], valeurDe(regle, i))))

/** La ligne de cet inscrit, quel que soit son geste cumule : l'etablissement qui change deja d'enseigne. */
const saLigne = (ligne: LigneEditable, g: GesteInscritVue, i: InscritVue) =>
  Object.entries(g.remplit).every(([c, regle]) => c === g.cumule || regle.startsWith('~') || pareil(ligne[c], valeurDe(regle, i)))

/** L'inscrit et les gestes que porte une ligne ; null : une ligne que l'agent a tapee. */
export function designation(champ: ChampEcranVue, ligne: LigneEditable, choix: ChoixEcranVue | null): { inscrit: InscritVue; gestes: GesteInscritVue[] } | null {
  for (const source of new Set((champ.inscrits ?? []).map((g) => g.source)))
    for (const inscrit of choix?.inscrits[source] ?? []) {
      const gestes = champ.inscrits!.filter((g) => g.source === source && offert(g, inscrit) && porte(ligne, g, inscrit))
      if (gestes.length > 0) return { inscrit, gestes }
    }
  return null
}

/** Un geste offert a un inscrit : ou il s'ecrit, et si la saisie le porte deja. */
export interface GestePossible { etape: MarcheEcranVue; champ: ChampEcranVue; geste: GesteInscritVue }

/** Tous les gestes de l'ecran pour cette source, dans l'ordre des etapes. */
export const gestesDeSource = (etapes: readonly MarcheEcranVue[], source: string): GestePossible[] =>
  etapes.flatMap((etape) => etape.champs.flatMap((champ) => (champ.inscrits ?? []).filter((g) => g.source === source).map((geste) => ({ etape, champ, geste }))))

const cle = (etape: string, champ: string) => `${etape} › ${champ}`

/** La saisie avec ce geste : sa ligne (ou son code de plus sur la ligne de l'inscrit) et sa case. Rend ce qui change. */
export function poserGeste({ etape, champ, geste }: GestePossible, inscrit: InscritVue, lire: (cle: string) => string): Record<string, string> {
  const k = cle(etape.titre, champ.libelle)
  const lignes = lireLignes(lire(k))
  const deja = geste.cumule ? lignes.findIndex((l) => saLigne(l, geste, inscrit)) : -1
  const suite = deja >= 0
    ? lignes.map((l, i) => (i === deja ? { ...l, [geste.cumule!]: [...codesDe(l, geste.cumule!), geste.remplit[geste.cumule!]!].join('+') } : l))
    : [...lignes, Object.fromEntries(Object.entries(geste.remplit).map(([c, regle]) => [c, valeurDe(regle, inscrit)]))]
  const coche = geste.coche ? valeurDe(geste.coche, inscrit) : ''
  return { [k]: ecrireLignes(suite), ...(coche ? { [cle(etape.titre, coche)]: 'oui' } : {}) }
}

/** La saisie sans ce geste ; sa case se decoche si plus rien dans l'etape ne la demande. */
export function retirerGeste({ etape, champ, geste }: GestePossible, inscrit: InscritVue, lire: (cle: string) => string, choix: ChoixEcranVue): Record<string, string> {
  const k = cle(etape.titre, champ.libelle)
  const suite = lireLignes(lire(k)).flatMap((l) => {
    if (!porte(l, geste, inscrit)) return [l]
    const reste = geste.cumule ? codesDe(l, geste.cumule).filter((x) => x !== geste.remplit[geste.cumule!]) : []
    return reste.length > 0 ? [{ ...l, [geste.cumule!]: reste.join('+') }] : []
  })
  const change: Record<string, string> = { [k]: suite.length > 0 ? ecrireLignes(suite) : '' }
  return { ...change, ...casesDeTrop(etape, (c) => change[c] ?? lire(c), choix, geste.coche ? [valeurDe(geste.coche, inscrit)] : []) }
}

/** Une ligne choisie a un autre dossier que celui de la demande : elle designe quelqu'un qui n'y est pas inscrit. */
export interface LigneDAilleurs { etape: MarcheEcranVue; champ: ChampEcranVue; rang: number; geste: string; qui: string }

/** Les lignes qui designent quelqu'un (le premier champ qu'un geste remplit du dossier : sa fonction, son etablissement) que ce dossier ne connait pas. Une ligne ajoutee par l'agent
 *  (un nouvel etablissement, un beneficiaire qui n'est pas dirigeant) ne designe personne. */
export const lignesDAilleurs = (etapes: readonly MarcheEcranVue[], lire: (cle: string) => string, choix: ChoixEcranVue): LigneDAilleurs[] =>
  etapes.flatMap((etape) => etape.champs.filter((c) => (c.inscrits?.length ?? 0) > 0 && c.type === 'ListeEditable').flatMap((champ) =>
    lireLignes(lire(cle(etape.titre, champ.libelle))).flatMap((l, rang) => {
      const designe = (g: GesteInscritVue) => Object.entries(g.remplit).filter(([, regle]) => regle.startsWith('@')).map(([c]) => (l[c] ?? '').trim())
      const geste = champ.inscrits!.find((g) => g.libelle !== '' && !!designe(g)[0] && (!g.cumule || codesDe(l, g.cumule).includes(g.remplit[g.cumule]!)))
      if (!geste || designation(champ, l, choix)) return []
      const [premier, ...reste] = designe(geste)
      const fonction = choix.listes[champ.listesColonnes?.Fonction ?? 'fonctions']?.find((x) => pareil(x.code, premier))?.libelle
      return [{ etape, champ, rang, geste: geste.libelle, qui: [fonction ?? premier, ...reste].filter((x) => x !== '').join(' ') }]
    })))

/** La saisie sans ces lignes, et sans les cases qu'elles seules demandaient. */
export function retirerLignes(lignes: readonly LigneDAilleurs[], lire: (cle: string) => string, choix: ChoixEcranVue): Record<string, string> {
  const change: Record<string, string> = {}
  const apres = (k: string) => change[k] ?? lire(k)
  for (const { etape, champ } of lignes) {
    const k = cle(etape.titre, champ.libelle)
    if (k in change) continue
    const siennes = new Set(lignes.filter((x) => x.etape === etape && x.champ === champ).map((x) => x.rang))
    const suite = lireLignes(lire(k)).filter((_, i) => !siennes.has(i))
    change[k] = suite.length > 0 ? ecrireLignes(suite) : ''
  }
  for (const { etape, champ, rang, geste } of lignes) {
    const ligne = lireLignes(lire(cle(etape.titre, champ.libelle)))[rang]!
    const regle = champ.inscrits!.find((g) => g.libelle === geste)?.coche
    const sienne = !regle ? '' : regle.startsWith('@') ? choix.listes.cases?.find((x) => pareil(x.code, ligne.Fonction))?.libelle ?? '' : regle
    Object.assign(change, casesDeTrop(etape, apres, choix, [sienne]))
  }
  return change
}

/** Celles de ces cases que plus aucune ligne de l'etape ne demande. */
export function casesDeTrop(etape: MarcheEcranVue, lire: (cle: string) => string, choix: ChoixEcranVue, cases: readonly string[]): Record<string, string> {
  const demandees = new Set(etape.champs.flatMap((c) => lireLignes(c.type === 'ListeEditable' ? lire(cle(etape.titre, c.libelle)) : '').flatMap((l) => {
    const d = designation(c, l, choix)
    return [...(d?.gestes ?? []).map((g) => (g.coche ? valeurDe(g.coche, d!.inscrit) : '')), caseDeLigne(c, l, choix.listes) ?? '']
  })))
  return Object.fromEntries(cases.filter((c) => c !== '' && !demandees.has(c)).map((c) => [cle(etape.titre, c), '']))
}

/** La case que demande une ligne ajoutee par l'agent (ChampEcran.CocheSelon) : un nouveau gerant, « Modification des dirigeants (DSTE) ». */
export const caseDeLigne = (champ: ChampEcranVue, ligne: LigneEditable, listes: Record<string, CodeVue[]>): string | undefined =>
  champ.cocheSelon ? listes.cases?.find((x) => pareil(x.code, ligne[champ.cocheSelon!]))?.libelle : undefined

/** Une liste qui ne se remplit que par les inscrits du dossier, encore vide : les inscrits la remplacent a l'ecran. */
export const listeSansObjet = (champ: ChampEcranVue, valeur: string, choix: ChoixEcranVue | null) =>
  champ.type === 'ListeEditable' && !!choix?.dossier && (champ.inscrits?.length ?? 0) > 0 && !champ.ajouter && lireLignes(valeur).length === 0

/** « Gérant (GERAN) » ; un code qui dit deja son libelle, ou une liste sans codes (endettement), le libelle seul. */
export const direCode = (c: CodeVue) => (c.libelleSeul || pareil(c.code, c.libelle) ? c.libelle : `${c.libelle} (${c.code})`)

/** Le code que designe un texte : le code lui-meme, son libelle, ou les deux comme la liste les montre ; undefined : aucun, ou plusieurs. */
export function codeDe(texte: string, codes: readonly CodeVue[]): CodeVue | undefined {
  const exact = codes.find((c) => pareil(c.code, texte)) ?? codes.find((c) => pareil(direCode(c), texte))
  if (exact || texte.trim() === '') return exact
  const parLibelle = codes.filter((c) => pareil(c.libelle, texte))
  return parLibelle.length === 1 ? parLibelle[0] : undefined
}
