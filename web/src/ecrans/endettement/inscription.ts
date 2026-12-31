// CE QUE DIT L'ECRAN D'UNE INSCRIPTION D'ENDETTEMENT (plan-502d009e, lot 2, 30/12/2026), sans rendu : les noms des types, les cles des champs, les lectures du recapitulatif.
import { appeler } from '../../pont'
import type { DescripteurEcranVue, MarcheEcranVue } from '../../plan/types'
import { cleChamp, controlerSaisies, type EditionGesteVue, type FicheVue, type Saisies, type VueFicheEcran, type VueLignesEcran } from '../formes/commun'
import type { ChoixEcranVue } from '../../plan/types'

export const DEBITEUR = 'Débiteur', AUTRES_DEBITEURS = 'Autres débiteurs', INSCRIPTION = 'Inscription', CREANCIER = 'Créancier', AUTRES_CREANCIERS = 'Autres créanciers', CREANCE = 'Créance',
  BIEN = 'Bien concerné', BATEAU = 'Bateau', FACTURATION = 'Facturation', EDITIONS = 'Éditions', MENTION = 'Mention et commentaire', DECISION = 'Réclamation ou refus', RECAPITULATIF = 'Récapitulatif'
export const TYPE = cleChamp(INSCRIPTION, "Type d'inscription"), GESTION = cleChamp(DEBITEUR, 'Numéro de gestion'), SIREN_DEBITEUR = cleChamp(DEBITEUR, 'SIREN'), HORS_RCS = cleChamp(DEBITEUR, 'Débiteur hors RCS'),
  NOM_DEBITEUR = cleChamp(DEBITEUR, 'Dénomination du débiteur'), CIVILITE_DEBITEUR = cleChamp(DEBITEUR, 'Civilité du débiteur'), NOM_CREANCIER = cleChamp(CREANCIER, 'Nom du créancier'),
  CIVILITE_CREANCIER = cleChamp(CREANCIER, 'Civilité du créancier'), REPERTOIRE = cleChamp(CREANCIER, 'Créancier répertorié'), MONTANT = cleChamp(CREANCE, 'Montant total'), MONNAIE = cleChamp(CREANCE, 'Monnaie'),
  ARTICLES = cleChamp(FACTURATION, 'Articles'), CLIENT = cleChamp(FACTURATION, 'Client à facturer'), CLIENT_EXPEDITION = cleChamp(FACTURATION, "Client d'expédition"), MENTION_VISIBLE = cleChamp(MENTION, 'Mention / Commentaire'), LA_DECISION = cleChamp(DECISION, 'Décision'),
  DATE_INSCRIPTION = cleChamp(INSCRIPTION, "Date d'inscription"), DEMANDE_RSM = cleChamp(INSCRIPTION, 'Demande reçue par le flux RSM'), NUMERO_BATEAU = cleChamp(BATEAU, 'Numéro du bateau'), ETAT_NAVIRE = "Commander l'état des inscriptions du navire"

/** Les types les plus saisis (INSCRIPTION de RIG_DEV depuis 2025 : C 5063, N 1140, L 721, G 194, R 133, NP 122, S 104), avec ce qu'ils publient ; leur nom vient de Contrats/EcransGeneres/TypesInscription.cs, le meme partout. */
export const TYPES_COURANTS: Readonly<Record<string, string>> = {
  C: 'Du matériel loué, avec option d’achat.', N: 'Un fonds de commerce donné en garantie.', L: 'Du matériel loué, publié pour le rendre opposable.', G: 'Un bien donné en garantie, que le débiteur garde.',
  R: 'Un bien vendu, au vendeur jusqu’au paiement.', NP: 'Des parts de société données en garantie.', S: 'Des cotisations sociales impayées.',
}
export interface TypeInscription { code: string; valeur: string; nom: string }
export function typesDe(d: DescripteurEcranVue, choix: ChoixEcranVue | null): TypeInscription[] {
  const lus = choix?.listes['typesInscription'] ?? []
  const codes = lus.length > 0 ? lus : (d.marches.find((m) => m.titre === INSCRIPTION)?.champs.find((c) => cleChamp(INSCRIPTION, c.libelle) === TYPE)?.options ?? [])
    .map((o) => ({ code: o.split(' · ')[0]!, libelle: o.split(' · ')[1] ?? o }))
  return codes.map((c) => ({ code: c.code, valeur: `${c.code} · ${c.libelle}`, nom: c.libelle }))
}

/** Le titre d'un champ dans sa carte : « Adresse du débiteur » sous « Débiteur » se dit « Adresse ». */
export const court = (libelle: string) => AUTREMENT[libelle] ?? libelle.replace(/ (du débiteur|du créancier|du bien)$/, '')
const AUTREMENT: Readonly<Record<string, string>> = {
  "Code de l'acte": "Nature de l'acte", 'Code du motif': 'Motif', Motif: 'Texte du motif', 'Demande reçue par le flux RSM': "Demande reçue d'Infogreffe (son numéro)", 'Forme juridique du débiteur': 'Forme juridique',
}

/** Ce que l'agent lit d'un debiteur ou d'un creancier choisi dans une recherche. */
export interface Identite { nom: string; siren: string; adresse: string; radie: boolean }
export const sansEspace = (texte: string) => texte.replace(/\s/g, '')

export const lireFiche = async (procedure: string, groupe: string, id: string): Promise<FicheVue | null> =>
  (await appeler<VueFicheEcran>('EcranGenere.Fiche', procedure, groupe, id)).fiche
/** Les documents deja produits d'une demande. */
export const lireEditions = async (demande: string): Promise<EditionGesteVue[]> => (await appeler<EditionGesteVue[] | null>('EcranGenere.EditionsDemande', demande)) ?? []
/** Une recherche ; « crédit » qui ne trouve rien cherche « credit » : la base porte beaucoup de noms sans accent. */
export async function chercher(procedure: string, texte: string, criteres: Saisies): Promise<VueLignesEcran> {
  const lues = await appeler<VueLignesEcran>('EcranGenere.Chercher', procedure, texte, criteres)
  const plat = texte.normalize('NFD').replace(/\p{M}/gu, '')
  return lues.lignes.length > 0 || plat === texte ? lues : appeler<VueLignesEcran>('EcranGenere.Chercher', procedure, plat, criteres)
}

/** « 29 RUE DU LOUVRE 75002 PARIS » -> la voie, le code postal et la ville ; sans code postal, tout est la voie. */
/** « VENISSIEUX . » du repertoire : la ville sans ce qui traine autour. */
export const villePropre = (ville: string) => ville.replace(/\s+/g, ' ').replace(/^[\s.,;:·-]+|[\s.,;:·-]+$/g, '')
export function decouperAdresse(texte: string): { voie: string; codePostal: string; ville: string } {
  const plat = texte.replace(/\s+/g, ' ').trim()
  const m = /^(.*?)[\s,·-]*\b(\d{5})\b\s+(.+)$/.exec(plat)
  return m ? { voie: m[1]!.trim(), codePostal: m[2]!, ville: villePropre(m[3]!) } : { voie: plat, codePostal: '', ville: '' }
}

/** Les champs encore vides que le type exige, dans l'ordre de l'ecran ; `controles` : les erreurs de format, avec leur message. */
export function manques(etapes: MarcheEcranVue[], saisies: Saisies, decision: boolean): { cle: string; dit: string }[] {
  const restants = controlerSaisies(etapes, saisies, !decision)
  const liste = Object.entries(restants).map(([cle, message]) => {
    const [etape, champ] = cle.split(' › ')
    return { cle, dit: !champ ? etape! : (saisies[cle] ?? '').trim() === '' ? `${etape} : ${court(champ).toLowerCase()}` : message }
  })
  // Le debiteur se designe par sa recherche : ni son numero ni son SIREN n'est exige seul.
  const designe = [GESTION, SIREN_DEBITEUR].some((k) => (saisies[k] ?? '').trim() !== '') || ((saisies[HORS_RCS] ?? '') === 'oui' && (saisies[NOM_DEBITEUR] ?? '').trim() !== '')
  return [...(designe ? [] : [{ cle: GESTION, dit: (saisies[HORS_RCS] ?? '') === 'oui' ? 'Débiteur : son nom' : 'Débiteur : à choisir' }]), ...liste.filter((x) => x.cle !== DEBITEUR)]
}

/** Les bornes d'un tarif en mots : « Lettre simple 20g < x < 50g » se lit « Lettre simple de 20 à 50 g ». */
export function tarifClair(libelle: string): string {
  const nombre = (x: string) => x.replace(/\s/g, '').replace(/\B(?=(\d{3})+$)/g, ' ')
  const unite = (u: string) => (u === '€' ? '€' : u.toLowerCase())
  return libelle
    .replace(/(\d[\d\s]*)(€|k?g)\s*<=?\s*x\s*<=?\s*(\d[\d\s]*)(€|k?g)/gi, (_t, a: string, u: string, b: string, w: string) => `de ${nombre(a)}${u.toLowerCase() === w.toLowerCase() ? '' : ` ${unite(u)}`} à ${nombre(b)} ${unite(w)}`)
    .replace(/<=?\s*(\d[\d\s]*)(€|k?g)/gi, (_t, a: string, u: string) => `jusqu’à ${nombre(a)} ${unite(u)}`)
    .replace(/>=?\s*(\d[\d\s]*)(€|k?g)/gi, (_t, a: string, u: string) => `au-delà de ${nombre(a)} ${unite(u)}`)
    .replace(/\s{2,}/g, ' ').trim()
}

/** Les articles calcules (FacturationV2.Proposee : « 12 x 2 · libelle · prix unitaire HT · TVA · TTC ») : ce que l'agent lit. Les lignes qui composent un article (↳) ne se montrent pas,
    leur montant s'ajoute au sien. Hors taxes : la TVA s'arrondit sur toute la facture, les TTC des lignes ne font pas toujours son total. */
export function lireArticles(texte: string): { code: string; libelle: string; ht: string }[] {
  const articles: { code: string; libelle: string; montant: number | null }[] = []
  for (const ligne of texte.split('\n').filter((l) => l.trim() !== '')) {
    const [code = '', libelle = '', ...reste] = ligne.split(' · ')
    const prix = reste.find((x) => / HT$/.test(x))
    const montant = prix === undefined ? null : Number(prix.replace(/[^\d,-]/g, '').replace(',', '.')) * Number(/ x (\d+)$/.exec(code)?.[1] ?? 1)
    const dernier = articles.at(-1)
    if (!ligne.trimStart().startsWith('↳')) articles.push({ code, libelle: tarifClair(libelle || code), montant })
    else if (dernier && montant !== null) dernier.montant = (dernier.montant ?? 0) + montant
  }
  return articles.map(({ montant, ...a }) => ({ ...a, ht: montant === null ? '' : `${montantLisible(montant.toFixed(2), 'EUR')} HT` }))
}
export const totalFacture = (message: string | undefined) => /Facture prévue : \d+ articles?, (.+? TTC)/.exec(message ?? '')?.[1] ?? ''

/** Ce que l'ecrivain a fait et que ni le recapitulatif ni les documents ne disent deja : le registre, la demande, la facture (sans les codes d'article). */
export function suiteEcrite(message: string): string[] {
  const [tete = '', ...suite] = message.split(' ; ').flatMap((x, i) => (i === 0 ? [x] : x.split(/(?<=[a-zà-ÿ\d)])\. (?=[A-ZÀ-Ý])/))).map((x) => x.replace(/\.$/, ''))
  const registre = /\(registre ([^,)]+)/.exec(tete)?.[1]
  return [...(registre ? [`Registre ${registre}`] : [tete]), ...suite.filter((x) => !/^éditions? mise/i.test(x))]
    .map((x) => x.replace(/, articles? [^;.]*$/, '').replace(/ pour le client \w+$/, '').replace(/inscription \([^)]*\)/, 'inscription').replace(/motif \w+ : /, 'motif : ').replace('nouveau client divers PM ', 'nouveau client ').replace('nouveau client divers PP ', 'nouveau client ').replace('n°', 'n° '))
    .map((x) => x[0]!.toUpperCase() + x.slice(1))
}

/** Le nom qu'une demande porte en base : « Inscription de type N (INS_FC) en date du… » se lit « Nantissement de fonds de commerce en date du… ». */
export const nomDeDemande = (nom: string, types: readonly TypeInscription[]) =>
  nom.replace(/\s*\((?:INS_\w*)?\)/g, '').replace(/Inscription de type (\w+)/g, (tout, code: string) => types.find((t) => t.code === code)?.nom ?? tout)

export const montantLisible = (texte: string, monnaie: string) => {
  const n = Number(texte.replace(/\s/g, '').replace(',', '.'))
  if (texte.trim() === '' || Number.isNaN(n)) return texte
  const devise = monnaie.trim().toUpperCase()
  return n.toLocaleString('fr-FR', { style: 'currency', currency: /^[A-Z]{3}$/.test(devise) ? devise : 'EUR' })
}
