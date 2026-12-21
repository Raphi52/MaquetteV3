// LE COURRIER DE L'ECRAN « MODELES DE COURRIERS » (EcranModelesCourriers.tsx), ecran NEUF de la V3, EN ESSAI (21/12/2026, conv-3050) :
// l'editeur de courriers sans Word demande par les greffes (« Word ca les fait chier »). Ce fichier tient la partie sans affichage :
// le modele (des paragraphes de texte et de champs), sa lecture dans la zone editable, son remplissage avec un dossier, l'essai sur
// plusieurs dossiers et les differences entre deux versions.
//
// D'ou viennent les donnees : le texte du courrier reprend, abrege, la relance pour non depot des comptes annuels lue dans la base de test
// (RIG_DEV) ; « 179 » est le nombre de modeles de cette base qui finissent par la meme formule et la mention « Président du Tribunal »
// (compte du 21/12/2026). Les DOSSIERS sont des exemples : aucun n'est lu en base. Rien n'est enregistre : le rangement des modeles dans
// la base V3 n'est pas encore decide.

/** Un morceau d'un paragraphe : du texte, ou un champ rempli par le dossier (une pastille qu'on ne peut pas casser en tapant). */
export type Jeton = { texte: string } | { champ: string }

/** Un paragraphe du modele. <c>partage</c> : le code du passage commun a plusieurs modeles dont il fait partie. */
export interface Paragraphe {
  id: string
  jetons: Jeton[]
  partage?: string
  aDroite?: boolean
}

export interface Champ { code: string; libelle: string }

export interface Dossier {
  numero: string
  valeurs: Record<string, string>
}

export interface PassageCommun { code: string; libelle: string; modeles: number; source: string }

/** Les champs que l'agent peut inserer, dans l'ordre de la liste. */
export const Champs: readonly Champ[] = [
  { code: 'DENOMINATION', libelle: 'Raison sociale' },
  { code: 'REPRESENTANT', libelle: 'Représentant légal' },
  { code: 'ADRESSE', libelle: 'Adresse du siège' },
  { code: 'CP_VILLE', libelle: 'Code postal et ville' },
  { code: 'NUMERO_GESTION', libelle: 'N° de gestion' },
  { code: 'SIREN', libelle: 'SIREN' },
  { code: 'DATE_CLOTURE', libelle: 'Date de clôture' },
  { code: 'VILLE_GREFFE', libelle: 'Ville du greffe' },
  { code: 'DATE_JOUR', libelle: 'Date du jour' },
]

export function libelleChamp(code: string): string {
  return Champs.find((c) => c.code === code)?.libelle ?? code
}

/** Les passages communs du modele d'essai. */
export const Passages: readonly PassageCommun[] = [
  { code: 'FORMULE_FIN', libelle: 'Formule de fin et signature', modeles: 179,
    source: 'base de test RIG_DEV : modèles qui finissent par cette formule et « Président du Tribunal », comptés le 21/12/2026' },
]

export function passage(code: string | undefined): PassageCommun | undefined {
  return code ? Passages.find((p) => p.code === code) : undefined
}

const t = (texte: string): Jeton => ({ texte })
const c = (champ: string): Jeton => ({ champ })

/** La relance pour non depot des comptes annuels, abregee (voir l'en-tete). */
export const CourrierInitial: readonly Paragraphe[] = [
  { id: 'p1', aDroite: true, jetons: [c('VILLE_GREFFE'), t(', le '), c('DATE_JOUR')] },
  { id: 'p2', jetons: [c('DENOMINATION')] },
  { id: 'p3', jetons: [t("À l'attention de "), c('REPRESENTANT')] },
  { id: 'p4', jetons: [c('ADRESSE')] },
  { id: 'p5', jetons: [c('CP_VILLE')] },
  { id: 'p6', jetons: [t('Réf. : dossier '), c('NUMERO_GESTION'), t(' — SIREN '), c('SIREN')] },
  { id: 'p7', jetons: [t("Objet : non dépôt des comptes annuels de l'exercice clos le "), c('DATE_CLOTURE')] },
  { id: 'p8', jetons: [t('Madame, Monsieur,')] },
  { id: 'p9', jetons: [t('Votre société est soumise à l’obligation de dépôt de ses comptes annuels au Greffe du Tribunal de Commerce, '
    + 'par application des articles L.232-21 à L.232-23 du Code de Commerce.')] },
  { id: 'p10', jetons: [t('Après vérification, il apparaît que votre société n’a pas déposé au greffe les documents comptables de '
    + 'l’exercice clos le '), c('DATE_CLOTURE'), t('.')] },
  { id: 'p11', jetons: [t('Faute de régularisation dans un délai de 15 jours à compter de la présente, nous pourrons engager des poursuites.')] },
  { id: 'p12', partage: 'FORMULE_FIN', jetons: [t('Veuillez agréer, Madame, Monsieur, nos salutations distinguées.')] },
  { id: 'p13', partage: 'FORMULE_FIN', aDroite: true, jetons: [t('Le Président du Tribunal de Commerce')] },
]

const greffe = { VILLE_GREFFE: 'Grenoble', DATE_JOUR: '21/12/2026' }

/** Huit dossiers D'EXEMPLE (aucun n'est lu en base), choisis pour que l'essai ait quelque chose a montrer : un representant absent, une
 *  date de cloture absente, une adresse et une raison sociale trop longues pour la fenetre de l'enveloppe. */
export const DossiersExemple: readonly Dossier[] = [
  { numero: '2018B00231', valeurs: { ...greffe, DENOMINATION: 'ATELIERS DU GRÉSIVAUDAN', REPRESENTANT: 'Mme Claire Rolland, Présidente',
    ADRESSE: '12 rue des Peupliers', CP_VILLE: '38920 Crolles', NUMERO_GESTION: '2018B00231', SIREN: '841 203 557', DATE_CLOTURE: '31/12/2025' } },
  { numero: '2015B01102', valeurs: { ...greffe, DENOMINATION: 'BOULANGERIE DES ALPES', REPRESENTANT: 'M. Karim Haddad, Gérant',
    ADRESSE: '4 place Grenette', CP_VILLE: '38000 Grenoble', NUMERO_GESTION: '2015B01102', SIREN: '807 114 362', DATE_CLOTURE: '30/06/2025' } },
  { numero: '2019B00412', valeurs: { ...greffe, DENOMINATION: 'TRANSPORTS MOREL ET FILS', REPRESENTANT: '',
    ADRESSE: 'ZA des Îles', CP_VILLE: '38120 Saint-Égrève', NUMERO_GESTION: '2019B00412', SIREN: '851 447 019', DATE_CLOTURE: '31/12/2025' } },
  { numero: '2011B02233', valeurs: { ...greffe, DENOMINATION: 'SCI LES TILLEULS', REPRESENTANT: 'M. Paul Vernet, Gérant',
    ADRESSE: '8 allée des Tilleuls', CP_VILLE: '38240 Meylan', NUMERO_GESTION: '2011B02233', SIREN: '534 908 221', DATE_CLOTURE: '' } },
  { numero: '2021B00877', valeurs: { ...greffe, DENOMINATION: 'VERCORS INFORMATIQUE', REPRESENTANT: 'Mme Inès Faure, Gérante',
    ADRESSE: 'Parc technologique, 3 chemin du Vieux Chêne', CP_VILLE: '38240 Meylan', NUMERO_GESTION: '2021B00877', SIREN: '899 302 114',
    DATE_CLOTURE: '31/03/2025' } },
  { numero: '2009B00954', valeurs: { ...greffe, DENOMINATION: 'SOCIÉTÉ DES REMONTÉES MÉCANIQUES DE BELLEDONNE',
    REPRESENTANT: 'M. Luc Garnier, Directeur général', ADRESSE: 'Station de Chamrousse', CP_VILLE: '38410 Chamrousse',
    NUMERO_GESTION: '2009B00954', SIREN: '512 776 430', DATE_CLOTURE: '30/09/2025' } },
  { numero: '2016B01560', valeurs: { ...greffe, DENOMINATION: 'CHARPENTES BELLEDONNE', REPRESENTANT: 'M. Hugo Blanc, Gérant',
    ADRESSE: 'La Combe', CP_VILLE: '38190 Froges', NUMERO_GESTION: '2016B01560', SIREN: '820 556 117', DATE_CLOTURE: '31/12/2025' } },
  { numero: '2020B00319', valeurs: { ...greffe, DENOMINATION: 'L’ÉPICERIE DU COIN', REPRESENTANT: 'Mme Sophie Lambert, Gérante',
    ADRESSE: '21 cours Jean Jaurès', CP_VILLE: '38000 Grenoble', NUMERO_GESTION: '2020B00319', SIREN: '881 090 245', DATE_CLOTURE: '31/12/2025' } },
]

export function nomDossier(d: Dossier): string {
  return `${d.numero} ${d.valeurs.DENOMINATION ?? ''}`.trim()
}

// ------------------------------------------------------------------ la zone editable

/** Ajoute du texte a la fin, colle au texte qui precede (deux textes voisins ne font qu'un jeton). */
function ajouterTexte(sortie: Jeton[], texte: string) {
  if (texte.length === 0) return
  const dernier = sortie[sortie.length - 1]
  if (dernier && 'texte' in dernier) sortie[sortie.length - 1] = { texte: dernier.texte + texte }
  else sortie.push({ texte })
}

/** Lit les jetons d'une zone editable (ou d'un morceau copie d'elle) : le texte, et chaque pastille par son champ. Le navigateur peut
 *  envelopper la saisie dans d'autres balises ou poser un <br> dans une zone vide : seuls comptent le texte et les pastilles. */
export function lireJetons(racine: Node): Jeton[] {
  const sortie: Jeton[] = []
  const parcourir = (n: Node) => {
    n.childNodes.forEach((enfant) => {
      if (enfant.nodeType === Node.TEXT_NODE) ajouterTexte(sortie, (enfant.nodeValue ?? '').replace(/\u200B/g, '').replace(/\u00A0/g, ' '))
      else if (enfant.nodeType === Node.ELEMENT_NODE) {
        const e = enfant as HTMLElement
        if (e.dataset.champ) sortie.push({ champ: e.dataset.champ })
        else if (e.tagName !== 'BR') parcourir(e)
      }
    })
  }
  parcourir(racine)
  return sortie
}

/** La pastille d'un champ dans la zone editable : non editable, elle part en entier sous Retour arriere. */
export function creerPastille(code: string): HTMLSpanElement {
  const s = document.createElement('span')
  s.setAttribute('contenteditable', 'false')
  s.dataset.champ = code
  s.className = 'rig-mc-pastille'
  s.textContent = libelleChamp(code)
  return s
}

/** Pose les jetons dans une zone editable (ouverture, version retablie, paragraphe coupe). */
export function poserJetons(zone: HTMLElement, jetons: readonly Jeton[]) {
  zone.replaceChildren(...jetons.map((j) => ('champ' in j ? creerPastille(j.champ) : document.createTextNode(j.texte))))
}

/** Deux paragraphes recolles (Retour arriere en debut de paragraphe) : le texte de la jointure ne fait qu'un jeton. */
export function joindre(a: readonly Jeton[], b: readonly Jeton[]): Jeton[] {
  const sortie = [...a]
  for (const j of b) {
    if ('texte' in j) ajouterTexte(sortie, j.texte)
    else sortie.push(j)
  }
  return sortie
}

/** Le nombre de caracteres d'une suite de jetons, une pastille comptant pour un (pour placer le curseur). */
export function longueur(jetons: readonly Jeton[]): number {
  return jetons.reduce((n, j) => n + ('champ' in j ? 1 : j.texte.length), 0)
}

// ------------------------------------------------------------------ le remplissage et l'essai

/** Un morceau de la lettre remplie : du texte, ou la valeur d'un champ (vide si le dossier ne la donne pas). */
export type Morceau = { texte: string } | { champ: string; valeur: string }

export function remplir(jetons: readonly Jeton[], dossier: Dossier): Morceau[] {
  return jetons.map((j) => ('champ' in j ? { champ: j.champ, valeur: dossier.valeurs[j.champ] ?? '' } : j))
}

export function texteRempli(jetons: readonly Jeton[], dossier: Dossier): string {
  return remplir(jetons, dossier).map((m) => ('champ' in m ? m.valeur : m.texte)).join('')
}

/** Ce qui tient dans une page, en lignes estimees : l'en-tete du greffe en prend huit, chaque paragraphe ses lignes de 85 caracteres et
 *  une demi-ligne d'espace. Une ESTIMATION, dite comme telle a l'ecran : le rendu reel n'est pas encore branche. */
export const LignesParPage = 36
const LignesEntete = 8
const CaracteresParLigne = 85

export function lignesEstimees(paragraphes: readonly Paragraphe[], dossier: Dossier): number {
  return paragraphes.reduce((n, p) => n + Math.max(1, Math.ceil(texteRempli(p.jetons, dossier).length / CaracteresParLigne)) + 0.5,
    LignesEntete)
}

/** Une ligne d'adresse tient en 38 caracteres dans la fenetre de l'enveloppe (norme postale NF Z10-011). */
export const CaracteresFenetre = 38
const ChampsDeLAdresse = ['DENOMINATION', 'ADRESSE', 'CP_VILLE']

export interface ResultatEssai { dossier: Dossier; problemes: string[] }

/** Remplit le modele avec chaque dossier et dit ce qui cloche : un champ du modele que le dossier laisse vide, une ligne d'adresse trop
 *  longue pour la fenetre, une lettre qui passe sur deux pages. Seuls comptent les champs que le modele utilise vraiment. */
export function essayer(paragraphes: readonly Paragraphe[], dossiers: readonly Dossier[]): ResultatEssai[] {
  const utilises = [...new Set(paragraphes.flatMap((p) => p.jetons.flatMap((j) => ('champ' in j ? [j.champ] : []))))]
  return dossiers.map((dossier) => {
    const problemes: string[] = []
    for (const champ of utilises) {
      const valeur = (dossier.valeurs[champ] ?? '').trim()
      if (valeur.length === 0) problemes.push(`${libelleChamp(champ)} vide dans ce dossier`)
      else if (ChampsDeLAdresse.includes(champ) && valeur.length > CaracteresFenetre)
        problemes.push(`${libelleChamp(champ)} trop longue pour la fenêtre de l’enveloppe (${valeur.length} caractères, ${CaracteresFenetre} au plus)`)
    }
    if (lignesEstimees(paragraphes, dossier) > LignesParPage) problemes.push('La lettre passe sur deux pages')
    return { dossier, problemes }
  })
}

// ------------------------------------------------------------------ les versions

export interface Version {
  numero: number
  auteur: string
  quand: string
  resume: string
  paragraphes: Paragraphe[]
}

const empreinte = (p: Paragraphe) => JSON.stringify([p.jetons, p.partage ?? '', p.aDroite ?? false])

/** Les paragraphes de <c>apres</c> qui ne sont pas a l'identique dans <c>avant</c> (changes ou nouveaux), et le nombre de retires. */
export function differences(avant: readonly Paragraphe[], apres: readonly Paragraphe[]): { changes: Set<string>; retires: number } {
  const parId = new Map(avant.map((p) => [p.id, empreinte(p)]))
  const changes = new Set(apres.filter((p) => parId.get(p.id) !== empreinte(p)).map((p) => p.id))
  const restants = new Set(apres.map((p) => p.id))
  return { changes, retires: avant.filter((p) => !restants.has(p.id)).length }
}

/** Les passages communs dont un paragraphe a change (ou disparu) entre deux versions. Un paragraphe detache de son passage (« ce
 *  courrier seulement ») ne touche plus le passage. */
export function passagesTouches(avant: readonly Paragraphe[], apres: readonly Paragraphe[]): string[] {
  const { changes } = differences(avant, apres)
  const codes = new Set<string>()
  for (const p of apres) if (p.partage && changes.has(p.id)) codes.add(p.partage)
  const restants = new Set(apres.map((p) => p.id))
  for (const p of avant) if (p.partage && !restants.has(p.id)) codes.add(p.partage)
  return [...codes]
}

export function resumeChangements(avant: readonly Paragraphe[], apres: readonly Paragraphe[]): string {
  const { changes, retires } = differences(avant, apres)
  const morceaux: string[] = []
  if (changes.size > 0) morceaux.push(`${changes.size} paragraphe${changes.size > 1 ? 's' : ''} modifié${changes.size > 1 ? 's' : ''}`)
  if (retires > 0) morceaux.push(`${retires} retiré${retires > 1 ? 's' : ''}`)
  return morceaux.length > 0 ? morceaux.join(', ') : 'aucun changement'
}

/** Sans accent ni majuscule, pour filtrer la liste des champs (« repr » trouve « Représentant légal »). */
export function plier(texte: string): string {
  return texte.normalize('NFD').replace(/[\u0300-\u036f]/g, '').toLowerCase()
}
