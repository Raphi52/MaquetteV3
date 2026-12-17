// LES ENVELOPPES DU PANNEAU DES EDITIONS (/draft conv-2687, 17/12/2026, « Le coup de sceau ») : une enveloppe par destinataire, avec
// tout ce qui part vers lui. Ici, le calcul pur : ranger les lignes du tableau du C#, dire laquelle passe ensuite, et savoir si une
// enveloppe cachetee l'est encore. Cacheter est un repere de relecture, tenu par la page : rien n'en part au C#, et Envoyer reste
// celui du tableau.

import { CANAUX, etatCanal, nomEtQualite, type CodeCanal } from '../canauxEdition'
import type { EditionErreur, EditionFigee, LigneEdition, ModeEnvoi } from '../types'

/** Un document dans une enveloppe : sa ligne dans le tableau du C# (groupes compris), que les gestes portent. */
export interface DocumentPlie {
  ligne: number
  edition: LigneEdition
  /** « Publicite RCS (ouverture) », puis « 1 LIR - 10/09/2026 (EP n 16) » : le libelle de RIG v2 coupe a ses deux-points. */
  titre: string
  suite: string
}
export interface Enveloppe {
  /** Le destinataire tel que la ligne le porte : ce qui distingue deux enveloppes. */
  cle: string
  nom: string
  qualite: string | null
  adresse: string[]
  documents: DocumentPlie[]
  /** Les documents retires par leur corbeille : ils ne partent pas, « Retablir » les remet. */
  retires: DocumentPlie[]
  /** Rien ne s'imprime : l'enveloppe est en verre bleu. */
  numerique: boolean
  /** Comment part l'impression ; « mixte » quand ses documents ne sont pas d'accord, null sans impression. */
  mode: ModeEnvoi | 'mixte' | null
  /** Pourquoi le mode ne se change plus (edition deja dans la file), null sinon. */
  modeFige: string | null
  /** Les canaux qui partent, chacun avec ses cibles distinctes. */
  canaux: { code: CodeCanal, cibles: string[] }[]
  erreurs: EditionErreur[]
}

/** Coupe « Titre : suite » au premier « : » ; sans lui, tout est titre. */
export function couper(nomDocument: string): [titre: string, suite: string] {
  const i = nomDocument.indexOf(' : ')
  return i < 0 ? [nomDocument.trim(), ''] : [nomDocument.slice(0, i).trim(), nomDocument.slice(i + 3).trim()]
}

function adresse(e: LigneEdition, nom: string): string[] {
  const d = e.detail
  if (!d) return [nom]
  return [d.designation || nom, d.attentionDe, ...d.adressePostale.split('\n')].map((l) => l.trim()).filter((l) => l.length > 0).slice(0, 5)
}

/** Les enveloppes du tableau, dans l'ordre ou leurs destinataires y apparaissent. */
export function enveloppes(editions: readonly LigneEdition[], erreurs: readonly EditionErreur[] = [], figees: readonly EditionFigee[] = []): Enveloppe[] {
  const parCle = new Map<string, DocumentPlie[]>()
  editions.forEach((edition, ligne) => {
    if (edition.estGroupe) return
    const [titre, suite] = couper(edition.nomDocument), siennes = parCle.get(edition.destinataire) ?? []
    siennes.push({ ligne, edition, titre, suite })
    parCle.set(edition.destinataire, siennes)
  })
  return [...parCle].map(([cle, tous]) => {
    const documents = tous.filter((d) => !d.edition.retiree), [nom, qualite] = nomEtQualite(cle)
    const imprimes = documents.filter((d) => d.edition.imprimer), modes = new Set(imprimes.map((d) => d.edition.modeEnvoi ?? 'simple'))
    return {
      cle, nom, qualite, adresse: adresse(tous[0]!.edition, nom), documents, retires: tous.filter((d) => d.edition.retiree),
      numerique: documents.length > 0 && imprimes.length === 0,
      mode: modes.size === 0 ? null : modes.size === 1 ? [...modes][0]! : 'mixte',
      modeFige: figees.find((f) => (f.canal === 'mode' || (f.canal === 'imp' && !f.cibleSeule)) && imprimes.some((d) => d.ligne === f.ligne))?.motif ?? null,
      canaux: CANAUX.flatMap(({ code }) => {
        const partent = documents.map((d) => etatCanal(d.edition, code)).filter((c) => c.coche)
        return partent.length === 0 ? [] : [{ code, cibles: [...new Set(partent.map((c) => c.valeur.trim()).filter((v) => v.length > 0))] }]
      }),
      erreurs: erreurs.filter((x) => documents.some((d) => d.ligne === x.ligne)),
    }
  })
}

/** Ce que l'agent a cachete : la cle de l'enveloppe et ce qu'elle contenait a ce moment. */
export interface Cachet { cle: string, contenu: string }
/** Ou en est la relecture ; tenu par le panneau, pour survivre a un detour par le tableau. */
export interface Releve { choisie: string | null, cachets: readonly Cachet[] }
export const RELEVE_VIDE: Releve = { choisie: null, cachets: [] }

const contenu = (e: Enveloppe) => JSON.stringify(e.documents.map((d) => d.edition))

/** Les enveloppes encore cachetees, dans l'ordre ou elles l'ont ete : une ligne changee depuis (un mode, une adresse, un document en
 *  plus) rouvre la sienne, qu'il faut relire. */
export function cachetees(toutes: readonly Enveloppe[], releve: Releve): string[] {
  return releve.cachets.filter((c) => toutes.some((e) => e.cle === c.cle && e.documents.length > 0 && contenu(e) === c.contenu)).map((c) => c.cle)
}

/** Les envois, dans l'ordre ou ils se relisent (« 4 · Glisser pour cacheter », /draft conv-2693) : les recommandes d'abord. */
export const CATEGORIES = [['lrar', 'LRAR'], ['lr', 'LR'], ['simple', 'Simple'], ['mixte', 'Mixte'], ['courriel', 'Courriel']] as const
export type Categorie = typeof CATEGORIES[number][0]
/** Son envoi : le mode de son impression ; sans impression (numerique, ou plus aucun document), son mode est null : courriel. */
export const categorie = (e: Enveloppe): Categorie => e.mode ?? 'courriel'
const rang = (e: Enveloppe) => CATEGORIES.findIndex(([c]) => c === categorie(e))

/** Prete : elle a des documents et rien a regler ; seule une enveloppe prete se cachette. */
const prete = (e: Enveloppe) => e.documents.length > 0 && e.erreurs.length === 0

/** Celles qui restent a relire, par envoi puis dans l'ordre du tableau : a partir de la suivante de `depuis`, puis les precedentes
 *  (les fleches) ; jamais `depuis` ni une enveloppe vide. */
export function aRelire(toutes: readonly Enveloppe[], releve: Releve, depuis: string | null): Enveloppe[] {
  const ordre = [...toutes].sort((a, b) => rang(a) - rang(b)), i = ordre.findIndex((e) => e.cle === depuis), faites = cachetees(toutes, releve)
  return [...ordre.slice(i + 1), ...ordre.slice(0, Math.max(0, i))].filter((e) => e.documents.length > 0 && !faites.includes(e.cle))
}

/** L'enveloppe sous la lumiere : celle qu'on a choisie, sinon la premiere a relire ; null quand tout est cachete. */
export function enLumiere(toutes: readonly Enveloppe[], releve: Releve): Enveloppe | null {
  const faites = cachetees(toutes, releve)
  return toutes.find((e) => e.cle === releve.choisie && !faites.includes(e.cle)) ?? aRelire(toutes, releve, null)[0] ?? null
}

/** Un rang de la colonne de gauche : un envoi, ses enveloppes a traiter, et combien sont pretes (« Cacheter les N » des 2). */
export interface Rangee { categorie: Categorie, nom: string, enveloppes: Enveloppe[], pretes: number }
/** La colonne de gauche : celles a traiter, sans la choisie ni les cachetees, par envoi ; un envoi sans enveloppe n'a pas de rang. */
export function rangees(toutes: readonly Enveloppe[], releve: Releve): Rangee[] {
  const lumiere = enLumiere(toutes, releve), restent = aRelire(toutes, releve, null).filter((e) => e !== lumiere)
  return CATEGORIES.map(([c, nom]) => {
    const siennes = restent.filter((e) => categorie(e) === c)
    return { categorie: c, nom, enveloppes: siennes, pretes: siennes.filter(prete).length }
  }).filter((r) => r.enveloppes.length > 0)
}

/** Les enveloppes posees sur la pile, dans cet ordre ; un ancien cachet de l'une d'elles (sa ligne changee depuis) est remplace. */
const poser = (releve: Releve, l: readonly Enveloppe[]): Releve =>
  ({ ...releve, cachets: [...releve.cachets.filter((c) => !l.some((e) => e.cle === c.cle)), ...l.map((e) => ({ cle: e.cle, contenu: contenu(e) }))] })

/** Cachetee : elle rejoint la pile, la premiere a relire passe sous la lumiere. Vide ou en erreur, elle ne se cachette pas. */
export function cacheter(toutes: readonly Enveloppe[], releve: Releve, cle: string): Releve {
  const e = toutes.find((x) => x.cle === cle)
  if (!e || !prete(e)) return releve
  const suite = poser(releve, [e])
  return { ...suite, choisie: aRelire(toutes, suite, null)[0]?.cle ?? null }
}

/** « Cacheter les N » : les pretes de cet envoi dans la colonne de gauche rejoignent la pile ; la choisie reste ouverte, celles en
 *  erreur restent a gauche. */
export function cacheterTous(toutes: readonly Enveloppe[], releve: Releve, envoi: Categorie): Releve {
  const pretes = rangees(toutes, releve).find((r) => r.categorie === envoi)?.enveloppes.filter(prete) ?? []
  return pretes.length === 0 ? releve : poser(releve, pretes)
}

/** Glissee de gauche sur la pile : elle se cachette sans rien ouvrir. La choisie glissee, c'est Cacheter. */
export function cacheterSansOuvrir(toutes: readonly Enveloppe[], releve: Releve, cle: string): Releve {
  if (cle === enLumiere(toutes, releve)?.cle) return cacheter(toutes, releve, cle)
  const e = toutes.find((x) => x.cle === cle)
  return e && prete(e) ? poser(releve, [e]) : releve
}

/** Une enveloppe touchee, ou tiree de la pile vers la gauche, passe sous la lumiere ; cachetee, elle se rouvre. */
export const ouvrir = (releve: Releve, cle: string): Releve => ({ choisie: cle, cachets: releve.cachets.filter((c) => c.cle !== cle) })

/** Ctrl+Z : la derniere cachetee se rouvre, sous la lumiere ; sans cachet, rien ne change. */
export function annuler(releve: Releve): Releve {
  const derniere = releve.cachets.at(-1)
  return derniere ? ouvrir(releve, derniere.cle) : releve
}
