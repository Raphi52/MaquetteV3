// LES ICONES DE LA BARRE DU BAS : des objets d'or, de la meme famille que ceux des cartes (conv-3057, 21/12/2026 ; dessins.tsx).
// Un objet par metier, ceux de la barre du haut (illustrationsBarre.tsx) : un onglet reste reconnaissable a son bouton. Le
// menu de gauche et les volets gardent IconeMenu.
//
// Les boutons sont reperes par leur cle dans le dock : le titre de l'operation, ou le domaine quand il tient en un seul
// bouton (« compta »). illustrationsDock.test.tsx relit Pont/MenuAccueil.cs : un bouton sans objet le fait echouer.

import { Objet } from './dessins'

/** L'image de chaque bouton, dans wwwroot/objets/. */
export const OBJETS_DOCK: Readonly<Record<string, string>> = {
  'Formalités': 'formalites',
  'Dossiers RCS': 'dossiers-rcs',
  'DCA': 'dca',
  'DBE': 'dbe',
  'DAS': 'das',
  'Surveillances': 'surveillances',
  'Affaires': 'affaires',
  'Audiences': 'calendrier',
  'Décisions': 'decisions',
  'Procédures collectives': 'procedures-collectives',
  'Injonctions de payer': 'injonctions',
  'Suivis': 'suivis',
  'compta': 'comptabilite',
  'feuille': 'feuille',
}

/** L'icone d'un bouton du dock ; un bouton inconnu prend la feuille. */
export const IconeDock = ({ cle }: { cle: string }) => <Objet nom={OBJETS_DOCK[cle] ?? 'feuille'} classe="na-dessin" />
