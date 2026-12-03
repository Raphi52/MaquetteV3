// L'EMOJI d'une piece et d'une rubrique dans les listes de pieces : le classeur de
// la vue du dossier (ClasseurArbre.tsx) et la liste de la fenetre detachee
// (DocumentDetacheVue.tsx).
//
// /draft du 03/12/2026 (conv-2328) : « des icones colorees et plus parlantes »,
// « comme le left menu de Autowin » -> proposition 6 « Emoji + item actif
// Autowin », choisie : un emoji couleur de Windows par nature de piece ET par
// rubrique, comme le menu de gauche d'Autowin (src/shared/navigation.ts), et la
// piece ouverte encadree d'or sur fond rose (wwwroot/rig-accueil.css).
//
// La NATURE vient du pont (AccesGed.CodeIcone, Metier/ArbreGed.cs), qui la lit
// dans le nom de la piece. La fenetre de creation (« + Nouveau ») garde ses
// dessins au trait (IconeGed.tsx).

/** L'emoji de chaque code de nature (AccesGed.Natures et AccesGed.NaturesDuLibelle). */
export const EMOJI_NATURE: Readonly<Record<string, string>> = {
  dossier: '📁',
  'sous-dossier': '📁',
  note: 'ℹ️',
  pdf: '📄',
  jpg: '🖼️',
  tif: '🖨️',
  kbis: '🏢',
  certificat: '📜',
  facture: '🧾',
  identite: '🪪',
  statuts: '📘',
  pv: '📋',
  bail: '🔑',
  bodacc: '📰',
  guichet: '🌐',
  pj: '📎',
  formulaire: '📝',
  declaration: '⚖️',
  liste: '👥',
  courrier: '✉️',
  jugement: '🧑‍⚖️',
  ordonnance: '🔨',
  assignation: '📨',
  conclusions: '📑',
  rapport: '🔍',
  creances: '💶',
  jonction: '🔗',
  inscription: '🔒',
}

/** L'emoji d'une nature ; une nature inconnue prend la feuille. */
export const emojiDeNature = (nature: string): string => EMOJI_NATURE[nature] ?? EMOJI_NATURE.pdf!

/** Les rubriques reconnues a un mot de leur titre (sans accent ni casse), dans cet ordre. */
const RUBRIQUES: ReadonlyArray<readonly [RegExp, string]> = [
  [/jointe/, '📎'],
  [/compte|bilan/, '📊'],
  [/acte/, '🏛️'],
  [/formalit/, '🗂️'],
  [/privil|inscription/, '🔒'],
  [/decision|jugement/, '⚖️'],
  [/jonction/, '🔗'],
  [/instruction|expert/, '🔍'],
  [/ordonnance/, '🔨'],
  [/instance|procedure/, '📑'],
  [/courrier|correspondance/, '✉️'],
]

/** Le sans-accent minuscule d'un titre. */
const simple = (t: string) => t.normalize('NFD').replace(/[̀-ͯ]/g, '').toLowerCase()

/** L'emoji d'une rubrique d'apres son titre ; titre vide = les pieces hors rubrique. */
export function emojiDeRubrique(titre: string): string {
  if (titre.trim() === '') return '📂'
  const t = simple(titre)
  return RUBRIQUES.find(([motif]) => motif.test(t))?.[1] ?? '📁'
}

/**
 * L'emoji, pose comme une icone. Il est DESSINE par la feuille de style
 * (`.rig-emoji::before { content: attr(data-emoji) }`, wwwroot/rig-accueil.css),
 * pas ecrit dans la page : le texte d'une ligne reste son seul libelle, celui que
 * lisent le lecteur d'ecran, le filtre et les tests.
 */
export function Emoji({ emoji, classe = '' }: { emoji: string, classe?: string }) {
  return <span className={'rig-emoji' + (classe ? ' ' + classe : '')} data-emoji={emoji} aria-hidden="true"></span>
}

/** L'emoji d'une piece, d'une fiche ou d'un dossier, d'apres sa nature. */
export function EmojiPiece({ nature, classe = '' }: { nature: string, classe?: string }) {
  return <Emoji emoji={emojiDeNature(nature)} classe={classe} />
}
