// LES FILTRES QU'OFFRENT LES LIGNES D'UN ECRAN GENERE (/draft du 17/12/2026, conv-2696, « La barre ») : ses etats, ses groupes, les
// annees de ses numeros et les natures qui reviennent, chacun avec son compte. Ils sont lus DANS les lignes : aucun descripteur ne les
// declare, donc tout ecran genere les a. La barre (composants/BarreListe.tsx) les montre en puces, les complete a la frappe, et en fait
// des jetons une fois poses.
//
// Un etat, un groupe, une nature filtrent les lignes a l'ecran, comme les tuiles d'une File ; la liste etant plafonnee (« les 200 premieres
// lignes sur 712 », dit au pied), une ANNEE part en plus chercher dans la base tant qu'aucun texte ne s'y cherche : « 2023 » ecrit dans le
// champ y trouvait deja tous les dossiers de 2023. Une base qui ne cherche pas dans les numeros ne rend rien : l'annee reste a l'ecran.
// L'ECRAN OUVERT SUR UN GROUPE (GroupeOuvert, une entree du menu a groupe ; plan-2e5c5f29, lot 1) : la puce de ce groupe est posee d'office,
// l'agent la retire comme une autre. Un groupe que le descripteur ne porte pas n'est pas pose.
// LES FILTRES QUE LA LIGNE DONNE (LigneLue.Filtres ; plan-2e5c5f29, lot 5) : une ligne peut dire elle-meme sa valeur par colonne -- la PC et le
// juge-commissaire d'une contestation (PROC_ORDOJC), au libelle du critere qui les nomme, et sa « Nature ». Chaque colonne est alors un genre
// de plus, que les filtres ouverts montrent sous le champ du critere (ColonnesFiltres.tsx) ; et la nature est celle qu'elle dit, rien d'autre :
// lue dans les precisions, « ISERE DECOUPE », « juge-commissaire ROZAND » ou « sans cabinet » passaient pour des natures.

import { useContext, useEffect, useState } from 'react'
import { useRepere } from '../../brouillons'
import { normaliser, type Facette } from '../../composants/ListeModerne'
import type { DescripteurEcranVue, LigneEcranVue } from '../../plan/types'
import { GroupeOuvert, etatDe, teinteEtat, teinteGroupe, useRecherche, type LignesTenues, type LigneTenue, type Saisies } from './commun'

/** Une colonne des filtres que la ligne donne (LigneLue.Filtres) : « filtre:<titre> ». */
type Genre = 'etat' | 'groupe' | 'annee' | 'nature' | `filtre:${string}`

/** La colonne « Nature » de LigneLue.Filtres (LigneLue.NatureFiltre). */
const NATURE = 'Nature'

/** Le titre d'une colonne de groupes : le mot que tous portent (« Avec relance », « Sans relance » : Relance), sinon « Groupe ». */
export function titreDesGroupes(groupes: readonly string[]): string {
  const mots = groupes.map((g) => g.split(/[^\p{L}]+/u).filter((m) => m.length > 3))
  const commun = mots[0]?.find((m) => mots.every((l) => l.some((x) => normaliser(x) === normaliser(m))))
  return commun ? commun.charAt(0).toUpperCase() + commun.slice(1) : 'Groupe'
}

/** Combien de puces un genre montre ; les autres valeurs se posent en les ecrivant. Un groupe, toujours : c'est une partie que l'ecran DECLARE
 *  (d.groupes, dix au plus), pas un mot lu dans les lignes ; plafonne a quatre, le sixieme groupe de « Modifier une instance » (« Référés »)
 *  n'avait plus de puce, ouvert sur un autre (lot 5 du plan-2e5c5f29, OuvertSurGroupe.test.tsx). */
const MONTREES: Record<'etat' | 'groupe' | 'annee' | 'nature', number> = { etat: 6, groupe: Number.POSITIVE_INFINITY, annee: 4, nature: 3 }
/** Une colonne donnee par la ligne montre autant de puces qu'une nature. */
const montrees = (g: Genre) => (g.startsWith('filtre:') ? MONTREES.nature : MONTREES[g as keyof typeof MONTREES])

/** Les colonnes que les lignes donnent, hors « Nature », dans l'ordre ou elles viennent. */
const colonnesDonnees = (lignes: readonly LigneEcranVue[]) =>
  [...new Set(lignes.flatMap((l) => Object.keys(l.filtres ?? {})))].filter((c) => c !== NATURE)

/** L'annee d'un numero de dossier ou de role : « 2024 B 00408 », « 2026F00123 ». Une date n'en est pas un. */
const NUMERO = /\b((?:19|20)\d{2})(?=\s?[A-Z]{1,2}\s?\d)/

export const anneeDe = (l: LigneEcranVue): string | null => NUMERO.exec(`${l.nom} ${l.precisions}`)?.[1] ?? null

/** Ce qui classe une ligne dans ses precisions : les morceaux sans chiffre, hors son etat et son groupe (« Retour de courrier »). Une ligne
 *  qui donne ses filtres (LigneLue.Filtres) dit elle-meme sa nature, ou n'en a pas. */
export function naturesDe(d: DescripteurEcranVue, l: LigneEcranVue): string[] {
  if (l.filtres !== undefined && Object.keys(l.filtres).length > 0) return l.filtres[NATURE] ? [l.filtres[NATURE]] : []
  const dits = [l.groupe, etatDe(d, l)?.libelle ?? ''].map(normaliser)
  return l.precisions.split(' · ').map((m) => m.trim()).filter((m) => m.length > 2 && !/\d/.test(m) && !dits.includes(normaliser(m)))
}

/** « À modifier » s'ecrit « à modifier » dans la barre ; un sigle (« RCS ») garde ses capitales. */
const enMinuscule = (t: string) => (/^.[A-Z]/.test(t) ? t : t.charAt(0).toLowerCase() + t.slice(1))

export function useRechercheEtFacettes(d: DescripteurEcranVue, lues: LignesTenues, texte: string, criteres: Saisies,
                                       { criteresALEcran = true, etats = true, garde }: {
                                         criteresALEcran?: boolean
                                         /** Faux : les etats ont deja leurs tuiles (File). */
                                         etats?: boolean
                                         /** Ou garder les puces posees a la fermeture du programme (useRepere) ; absent : elles ne se gardent pas. */
                                         garde?: string
                                       } = {}): {
  visibles: LigneTenue[]; enBase: boolean
  /** Une recherche, un critere ou une puce filtre la liste. */
  filtre: boolean
  /** Voir useRecherche : une ligne absente l'est vraiment. */
  etablie: boolean
  facettes: Facette[]
} {
  const { vue, cherchee } = lues
  const groupeOuvert = useContext(GroupeOuvert)
  const [poses, poser] = usePuces(d, groupeOuvert, garde)
  const [anneeAuDehors, poserAnneeAuDehors] = useState(false)
  const annee = poses.annee
  const anneeEnBase = annee !== undefined && vue?.recherche === true && texte.trim() === '' && !anneeAuDehors
  const r = useRecherche(lues, anneeEnBase ? annee : texte, criteres, criteresALEcran)

  // La liste de travail (sans recherche) : les autres annees et leurs comptes restent offerts quand la base n'a rendu que celle qui est posee.
  const [travail, poserTravail] = useState<LigneTenue[]>([])
  useEffect(() => { if (vue !== null && cherchee === null) poserTravail(lues.lignes) }, [vue, cherchee])
  const baseMuette = anneeEnBase && cherchee?.texte === annee && r.visibles.length === 0
  useEffect(() => { if (baseMuette) poserAnneeAuDehors(true) }, [baseMuette])

  const valeurs = (genre: Genre, l: LigneTenue): string[] =>
    genre === 'etat' ? [l.etat] : genre === 'groupe' ? [l.groupe] : genre === 'nature' ? naturesDe(d, l)
      : genre.startsWith('filtre:') ? [l.filtres?.[genre.slice('filtre:'.length)] ?? ''] : [anneeDe(l) ?? '']
  const passe = (l: LigneTenue, sauf?: Genre) =>
    (Object.entries(poses) as [Genre, string][]).every(([genre, v]) => genre === sauf || valeurs(genre, l).includes(v))

  const facette = (genre: Genre, v: string, libelle: string, reste: Partial<Facette> = {}): Facette => {
    const parmi = anneeEnBase && genre === 'annee' && v !== annee ? travail : r.visibles
    return {
      cle: `${genre}-${v}`, libelle, actif: poses[genre] === v, ...reste,
      compte: parmi.filter((l) => passe(l, genre) && valeurs(genre, l).includes(v)).length,
      basculer: () => poser((avant) => {
        const { [genre]: pose, ...autres } = avant
        return pose === v ? autres : { ...autres, [genre]: v }
      }),
    }
  }
  // Les valeurs offertes sont celles de la liste de travail ET des lignes trouvees : « en c » cherche dans la base ne rend que « GREEN
  // CATCH », et « en cours » doit rester offert a celui qui est en train de l'ecrire.
  const toutes = [...travail, ...lues.lignes]
  const distinctes = (genre: Genre) => [...new Set(toutes.flatMap((l) => valeurs(genre, l)))].filter((v) => v !== '')
  // Une nature CLASSE des lignes : elle revient. Ce qui est propre a chacune l'identifie (« abrégé AACE », « adminkebbabi »), et un nom porte
  // par trois lignes sur deux cents (« KLM CAFE ») n'en est pas une non plus.
  const base = travail.length > 0 ? travail : lues.lignes
  const portee = new Map<string, number>()
  for (const l of base) for (const n of new Set(valeurs('nature', l))) portee.set(n, (portee.get(n) ?? 0) + 1)
  const revient = [...portee.values()].some((n) => n > 1 && n < base.length)
  const classe = (n: string) => revient && (portee.get(n) ?? 0) * 20 >= base.length
  // Un genre qui ne separe rien (un seul etat, une seule annee) n'a pas de puce, une valeur sans ligne non plus : elles s'ecrivent. Une
  // seule nature separe les lignes qui la portent des autres.
  const genre = (nom: Genre, offertes: Facette[], utile = (f: Facette) => f.compte! > 0): Facette[] => {
    const utiles = new Set(offertes.filter((f) => f.actif || utile(f)))
    const separe = utiles.size > (nom === 'nature' ? 0 : 1) || [...utiles].some((f) => f.actif)
    const colonne = nom === 'etat' ? 'État' : nom === 'annee' ? 'Année' : nom === 'nature' ? 'Nature'
      : nom.startsWith('filtre:') ? nom.slice('filtre:'.length) : titreDesGroupes(d.groupes)
    let place = montrees(nom)
    return offertes.map((f) => ({ ...f, colonne: separe && utiles.has(f) ? colonne : undefined, discrete: !f.actif && !(separe && utiles.has(f) && place-- > 0) }))
  }
  const facettes = [
    ...(etats ? genre('etat', d.etats.map((e) => facette('etat', e.code, enMinuscule(e.libelle), { teinte: teinteEtat(e) }))) : []),
    ...(d.groupes.length > 1 ? genre('groupe', distinctes('groupe').map((g) => facette('groupe', g, enMinuscule(g), { teinte: teinteGroupe(d, g) }))) : []),
    ...genre('annee', distinctes('annee').sort().reverse().map((a) => facette('annee', a, a, { annee: true }))),
    // Une nature que toutes les lignes portent ne trie rien.
    ...genre('nature', distinctes('nature').map((n) => facette('nature', n, enMinuscule(n))).sort((a, b) => b.compte! - a.compte!),
             (f) => f.compte! > 0 && f.compte! < r.visibles.length && classe(f.cle.slice('nature-'.length))),
    // Les colonnes que les lignes donnent (la PC, le juge du cabinet), les plus fournies d'abord.
    ...colonnesDonnees(toutes).flatMap((c) => genre(`filtre:${c}`,
      distinctes(`filtre:${c}`).map((v) => facette(`filtre:${c}`, v, v)).sort((a, b) => b.compte! - a.compte!))),
  ]
  return {
    visibles: r.visibles.filter((l) => passe(l)), enBase: r.enBase, filtre: r.filtre || Object.keys(poses).length > 0,
    etablie: r.etablie && !baseMuette, facettes,
  }
}

type Puces = Partial<Record<Genre, string>>

/** Le groupe d'office : celui de l'entree du menu ; sinon, pour une Fiche a colonnes, son premier -- les inscriptions d'abord, les demandes passees a la demande (lot 4 du plan-502d009e). */
const groupeDeDepart = (d: DescripteurEcranVue, groupeOuvert: string | null): string | undefined =>
  groupeOuvert !== null && d.groupes.includes(groupeOuvert) ? groupeOuvert
    : d.forme === 'Fiche' && d.colonnes.length > 0 && d.groupes.length > 1 ? d.groupes[0] : undefined

/** Les puces posees : celle du groupe ouvert d'abord. Gardees, elles reviennent, sauf si l'agent rouvre l'ecran par une AUTRE entree a groupe. */
function usePuces(d: DescripteurEcranVue, groupeOuvert: string | null, garde: string | undefined): [Puces, (maj: (avant: Puces) => Puces) => void] {
  const [depart] = useState<Puces>(() => { const groupe = groupeDeDepart(d, groupeOuvert); return groupe ? { groupe } : {} })
  const [ici, poserIci] = useState(depart)
  const [gardees, poserGardees] = useRepere<{ groupe: string | null; puces: Puces } | null>(garde ?? 'puces', null)
  if (garde === undefined) return [ici, poserIci]
  const puces = gardees !== null && (groupeOuvert === null || gardees.groupe === groupeOuvert) ? gardees.puces : depart
  return [puces, (maj) => poserGardees({ groupe: groupeOuvert, puces: maj(puces) })]
}
