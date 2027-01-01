// LES ICONES DE LA BARRE DU BAS : des objets du jeu choisi, comme ceux des cartes (conv-3057, 21/12/2026 ; dessins.tsx, jeux.ts).
// Un objet par metier, ceux de la barre du haut (illustrationsBarre.tsx) : un onglet reste reconnaissable a son bouton. Le
// menu de gauche et les volets montrent les icones des vues (IconeMenu), dans la matiere du meme jeu.
//
// Les boutons sont reperes par leur cle dans le dock : le titre de l'operation, ou le domaine quand il tient en un seul
// bouton (« compta »). illustrationsDock.test.tsx relit Pont/MenuAccueil.cs : un bouton sans objet le fait echouer.

import { Objet } from './dessins'

/** L'image de chaque bouton, dans wwwroot/objets/<jeu>/. */
export const OBJETS_DOCK: Readonly<Record<string, string>> = {
  'Formalités': 'formalites',
  'Dossiers RCS': 'dossiers-rcs',
  'DCA': 'dca',
  'DBE': 'dbe',
  'DAS': 'das',
  'Registres et parutions': 'fichier',
  'Annonces au BODACC': 'actualites',
  'Surveillances': 'surveillances',
  'Affaires': 'affaires',
  'Audiences': 'calendrier',
  'Décisions': 'decisions',
  'Procédures collectives': 'procedures-collectives',
  'Injonctions de payer': 'injonctions',
  'Endettement': 'certificat',
  'États et registres': 'echange',
  'Suivis': 'suivis',
  'Corrections et suppressions': 'crayon',
  'compta': 'comptabilite',
  'feuille': 'feuille',
}

/** Les ecrans neufs hors du menu qui ont leur propre objet : leur onglet le porte (plan/Onglets.tsx). */
export const OBJETS_HORS_MENU: Readonly<Record<string, string>> = {
  PROC_MODELES_COURRIERS: 'modele',
  PROC_PARAMETRES: 'scanner',
}

/** La boite a outils, au bout de la barre, et ce qu'elle ouvre (operations.ts, boiteAOutils). */
export const OBJETS_OUTILS: Readonly<Record<string, string>> = {
  outils: 'outils',
  apparence: 'palette',
  scanners: 'scanner',
}

/** L'icone d'un bouton du dock ; un bouton inconnu prend la feuille. */
export const IconeDock = ({ cle, classe = 'na-dessin' }: { cle: string, classe?: string }) => <Objet nom={OBJETS_DOCK[cle] ?? OBJETS_OUTILS[cle] ?? 'feuille'} classe={classe} />
