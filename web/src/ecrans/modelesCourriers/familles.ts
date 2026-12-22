// LES DIX FAMILLES DE « MODÈLES DE COURRIERS » (conv-3082, 22/12/2026), les boutons de la barre du bas (BarreFamilles.tsx).
//
// RIG v2 ne range pas ses modèles : 904 lettres à plat (greffe de développement). La famille se déduit donc du code et du nom, comme le ferait
// un agent qui les lit : la première règle qui convient l'emporte, de la plus précise à la plus large, et ce que rien ne reconnaît est une
// « Lettre ». Une lettre mal rangée se retrouve toujours par la recherche. familles.test.ts porte de vrais noms, un par règle.

export interface Famille {
  cle: string
  nom: string
  /** Son image, dans wwwroot/objets/<jeu>/ (accueil/nouveau/dessins.tsx). */
  objet: string
}

/** Dans l'ordre de la barre. */
export const FAMILLES: readonly Famille[] = [
  { cle: 'certificats', nom: 'Certificats', objet: 'certificat' },
  { cle: 'convocations', nom: 'Convocations', objet: 'convocation' },
  { cle: 'notifications', nom: 'Notifications', objet: 'arrivees' },
  { cle: 'ordonnances', nom: 'Ordonnances', objet: 'decisions' },
  { cle: 'injonctions', nom: 'Injonctions de payer', objet: 'injonctions' },
  { cle: 'publicites', nom: 'Publicités', objet: 'actualites' },
  { cle: 'comptes', nom: 'Comptes annuels', objet: 'dca' },
  { cle: 'beneficiaires', nom: 'Bénéficiaires', objet: 'dbe' },
  { cle: 'fiches', nom: 'Fiches et étiquettes', objet: 'fichier' },
  { cle: 'lettres', nom: 'Lettres', objet: 'lettre' },
]

/** Sur « LIBELLÉ [CODE] » en capitales sans accent. Le sujet d'abord (injonction de payer, comptes, bénéficiaires), puis le premier mot du nom
 *  (« Notification ordonnance JC5 » est une notification), puis ce que le nom ou le code contient. */
const REGLES: readonly [cle: string, motif: RegExp][] = [
  ['injonctions', /_IP_|INJONCTIONS? DE PAYER|\bIP\b|OIP/],
  ['comptes', /DCA|BILAN|\bCOMPTES\b|DEPOT DES CTES|LIQASTR|G38 NOTIF ORD LIQ/],
  ['beneficiaires', /DBE|\bBE\b|_BE_/],
  ['certificats', /^(CERTIF|RECEPISSE|ATTEST)/],
  ['convocations', /^CONVO/],
  ['publicites', /\bPUB\b|PUBLICIT|_PJAL|_PRCS|_PRM_|_PTPG|_PPROC|BODACC|EXTRAIT/],
  ['notifications', /^(NOTIF|SIGNIF|COMMUNIC)/],
  ['convocations', /CONVO|_CONV_|\bAVIS\b|CALENDRIER|AUDIENCE|PLACET/],
  ['ordonnances', /ORDO|_OP_|\bORD\b|REQU|_ORD|ORDCE|REMPL/],
  ['notifications', /NOTIF|_NOT_|SIGNI|COMMUNIC/],
  ['certificats', /CERTIF|CERT_/],
  ['fiches', /FICHE|ETIQ|CODE.BARRE|CHEMISE|BORDEREAU|IMPRIME LRAR|RECAP|ENTETE|LISTES? DES EDITIONS/],
]

const capitales = (t: string) => t.normalize('NFD').replace(/\p{M}/gu, '').toUpperCase()

/** La famille d'un modèle : le rang dans FAMILLES. */
export function rangFamille(m: { code: string, libelle: string }): number {
  const texte = capitales(`${m.libelle.trim()} [${m.code}]`), cle = REGLES.find(([, motif]) => motif.test(texte))?.[0] ?? 'lettres'
  return FAMILLES.findIndex((f) => f.cle === cle)
}

/** Les modèles de chaque famille, dans l'ordre reçu (les plus envoyés d'abord). */
export function parFamille<M extends { code: string, libelle: string }>(modeles: readonly M[]): M[][] {
  const rangs = FAMILLES.map((): M[] => [])
  for (const m of modeles) rangs[rangFamille(m)]!.push(m)
  return rangs
}
