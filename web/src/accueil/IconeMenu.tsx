// LES ICONES DU MENU DE GAUCHE (demande du 11/12/2026, conv-2475) : une icone devant chaque
// operation (« Formalités », « DCA »...) et devant chacun de ses ecrans.
//
// Un SVG INLINE. Traits dans l'esprit de Lucide (24 x 24,
// bouts arrondis). Ce sont des constantes de ce fichier, jamais une donnee saisie.
//
// TOUTES SUIVENT LE JEU D'ICONES choisi dans Apparence (conv-3066, puis conv-3361 pour les boutons, les listes de pieces et la
// recherche) : le meme trait, habille par vues.ts. Un ecran qui a besoin d'une icone la prend ICI (`dessin`) ; en dessiner une
// sur place la ferait echapper au reglage, et composants/iconesDuJeu.test.ts le refuse.
//
// Les operations sont reperees par leur TITRE (leur cle, Pont/MenuAccueil.cs), les ecrans par
// leur CODE. Un meme dessin peut servir a deux ecrans de deux operations quand ils font le meme
// geste (la cloche des relances, le triangle des injonctions, la feuille barree des rejets) ;
// dans une meme operation, chaque ecran a le sien. IconeMenu.test.tsx relit MenuAccueil.cs :
// une operation ou un ecran ajoute sans icone ici fait echouer les tests.

import { couleurDe, habiller } from './vues'

const FEUILLE = `<path d='M15 2H6a2 2 0 0 0-2 2v16a2 2 0 0 0 2 2h12a2 2 0 0 0 2-2V7z'/><path d='M14 2v4a2 2 0 0 0 2 2h4'/>`
const CHEMISE = `<path d='M20 20a2 2 0 0 0 2-2V8a2 2 0 0 0-2-2h-7.9a2 2 0 0 1-1.69-.9L9.6 3.9A2 2 0 0 0 7.93 3H4a2 2 0 0 0-2 2v13a2 2 0 0 0 2 2z'/>`
const CALENDRIER = `<rect x='3' y='4' width='18' height='18' rx='2'/><path d='M16 2v4'/><path d='M8 2v4'/><path d='M3 10h18'/>`
const BOUCLIER = `<path d='M20 13c0 5-3.5 7.5-7.66 8.95a1 1 0 0 1-.67-.01C7.5 20.5 4 18 4 13V6a1 1 0 0 1 1-1c2 0 4.5-1.2 6.24-2.72a1.17 1.17 0 0 1 1.52 0C14.51 3.81 17 5 19 5a1 1 0 0 1 1 1z'/>`
const ENVELOPPE = `<path d='m22 7-8.97 5.7a1.94 1.94 0 0 1-2.06 0L2 7'/>`
const PERSONNES = `<path d='M16 21v-2a4 4 0 0 0-4-4H6a4 4 0 0 0-4 4v2'/><circle cx='9' cy='7' r='4'/>`
const STYLO = `<path d='M18.38 2.62a1 1 0 0 1 3 3l-9.01 9.02a2 2 0 0 1-.85.5l-2.87.84a.5.5 0 0 1-.62-.62l.84-2.87a2 2 0 0 1 .5-.85z'/>`

/** Les dessins, par nom. */
const DESSINS = {
  // --- Les operations
  'presse-papier-coche': `<rect x='8' y='2' width='8' height='4' rx='1'/><path d='M16 4h2a2 2 0 0 1 2 2v14a2 2 0 0 1-2 2H6a2 2 0 0 1-2-2V6a2 2 0 0 1 2-2h2'/><path d='m9 14 2 2 4-4'/>`,
  'chemise': CHEMISE,
  'histogramme': `<path d='M3 3v16a2 2 0 0 0 2 2h16'/><path d='M18 17V9'/><path d='M13 17V5'/><path d='M8 17v-3'/>`,
  'organigramme': `<rect x='16' y='16' width='6' height='6' rx='1'/><rect x='2' y='16' width='6' height='6' rx='1'/><rect x='9' y='2' width='6' height='6' rx='1'/><path d='M5 16v-3a1 1 0 0 1 1-1h12a1 1 0 0 1 1 1v3'/><path d='M12 12V8'/>`,
  'feuilles': `<path d='M20 7h-3a2 2 0 0 1-2-2V2'/><path d='M9 18a2 2 0 0 1-2-2V4a2 2 0 0 1 2-2h7l4 4v10a2 2 0 0 1-2 2z'/><path d='M3 7.6v12.8A1.6 1.6 0 0 0 4.6 22h9.8'/>`,
  'oeil': `<path d='M2.06 12.35a1 1 0 0 1 0-.7 10.75 10.75 0 0 1 19.88 0 1 1 0 0 1 0 .7 10.75 10.75 0 0 1-19.88 0'/><circle cx='12' cy='12' r='3'/>`,
  'balance': `<path d='m16 16 3-8 3 8c-.87.65-1.92 1-3 1s-2.13-.35-3-1z'/><path d='m2 16 3-8 3 8c-.87.65-1.92 1-3 1s-2.13-.35-3-1z'/><path d='M7 21h10'/><path d='M12 3v18'/><path d='M3 7h2c2 0 5-1 7-2 2 1 5 2 7 2h2'/>`,
  'calendrier': CALENDRIER,
  'marteau': `<path d='m14.5 12.5-8 8a2.12 2.12 0 1 1-3-3l8-8'/><path d='m16 16 6-6'/><path d='m8 8 6-6'/><path d='m9 7 8 8'/><path d='m21 11-8-8'/>`,
  'bouee': `<circle cx='12' cy='12' r='10'/><circle cx='12' cy='12' r='4'/><path d='m4.93 4.93 4.24 4.24'/><path d='m14.83 9.17 4.24-4.24'/><path d='m14.83 14.83 4.24 4.24'/><path d='m9.17 14.83-4.24 4.24'/>`,
  'billet': `<rect x='2' y='6' width='20' height='12' rx='2'/><circle cx='12' cy='12' r='2'/><path d='M6 12h.01M18 12h.01'/>`,
  'pouls': `<path d='M22 12h-4l-3 9L9 3l-3 9H2'/>`,
  'etiquette': `<path d='M12.59 2.59A2 2 0 0 0 11.17 2H4a2 2 0 0 0-2 2v7.17a2 2 0 0 0 .59 1.41l8.71 8.71a2.43 2.43 0 0 0 3.42 0l6.58-6.58a2.43 2.43 0 0 0 0-3.42z'/><circle cx='7.5' cy='7.5' r='1'/>`,
  'tasse': `<path d='M10 2v2'/><path d='M14 2v2'/><path d='M6 2v2'/><path d='M16 8a1 1 0 0 1 1 1v8a4 4 0 0 1-4 4H7a4 4 0 0 1-4-4V9a1 1 0 0 1 1-1h14a4 4 0 1 1 0 8h-1'/>`,
  'fiche-contact': `<path d='M16 2v2'/><path d='M8 2v2'/><path d='M7 22v-2a2 2 0 0 1 2-2h6a2 2 0 0 1 2 2v2'/><circle cx='12' cy='11' r='3'/><rect x='3' y='4' width='18' height='18' rx='2'/>`,

  // --- Les ecrans
  'corbeille-arrivee': `<path d='M22 12h-6l-2 3h-4l-2-3H2'/><path d='M5.45 5.11 2 12v6a2 2 0 0 0 2 2h16a2 2 0 0 0 2-2v-6l-3.45-6.89A2 2 0 0 0 16.76 4H7.24a2 2 0 0 0-1.79 1.11z'/>`,
  'immeuble': `<rect x='4' y='2' width='16' height='20' rx='2'/><path d='M9 22v-4h6v4'/><path d='M8 6h.01'/><path d='M12 6h.01'/><path d='M16 6h.01'/><path d='M8 10h.01'/><path d='M12 10h.01'/><path d='M16 10h.01'/><path d='M8 14h.01'/><path d='M12 14h.01'/><path d='M16 14h.01'/>`,
  'chariot': `<circle cx='8' cy='21' r='1'/><circle cx='19' cy='21' r='1'/><path d='M2.05 2.05h2l2.66 12.42a2 2 0 0 0 2 1.58h9.78a2 2 0 0 0 1.95-1.57l1.65-7.43H5.12'/>`,
  'ancre': `<path d='M12 22V8'/><path d='M5 12H2a10 10 0 0 0 20 0h-3'/><circle cx='12' cy='5' r='3'/>`,
  'chemise-plus': CHEMISE + `<path d='M12 10v6'/><path d='M9 13h6'/>`,
  'crayon-ligne': `<path d='M12 20h9'/><path d='M16.38 3.62a1 1 0 0 1 3 3L7.37 18.64a2 2 0 0 1-.86.5l-2.87.84a.5.5 0 0 1-.62-.62l.84-2.87a2 2 0 0 1 .5-.86z'/>`,
  'imprimante': `<path d='M6 18H4a2 2 0 0 1-2-2v-5a2 2 0 0 1 2-2h16a2 2 0 0 1 2 2v5a2 2 0 0 1-2 2h-2'/><path d='M6 9V3a1 1 0 0 1 1-1h10a1 1 0 0 1 1 1v6'/><rect x='6' y='14' width='12' height='8' rx='1'/>`,
  'chemise-ouverte': `<path d='m6 14 1.5-2.9A2 2 0 0 1 9.24 10H20a2 2 0 0 1 1.94 2.5l-1.54 6a2 2 0 0 1-1.95 1.5H4a2 2 0 0 1-2-2V5a2 2 0 0 1 2-2h3.9a2 2 0 0 1 1.69.9l.81 1.2a2 2 0 0 0 1.67.9H18a2 2 0 0 1 2 2v2'/>`,
  'carre-stylo': `<path d='M12 3H5a2 2 0 0 0-2 2v14a2 2 0 0 0 2 2h14a2 2 0 0 0 2-2v-7'/>` + STYLO,
  'liste-cochee': `<path d='m3 17 2 2 4-4'/><path d='m3 7 2 2 4-4'/><path d='M13 6h8'/><path d='M13 12h8'/><path d='M13 18h8'/>`,
  'calculatrice': `<rect x='4' y='2' width='16' height='20' rx='2'/><path d='M8 6h8'/><path d='M16 14v4'/><path d='M8 10h.01'/><path d='M12 10h.01'/><path d='M16 10h.01'/><path d='M8 14h.01'/><path d='M12 14h.01'/><path d='M8 18h.01'/><path d='M12 18h.01'/>`,
  'cloche': `<path d='M10.27 21a2 2 0 0 0 3.46 0'/><path d='M3.26 15.33A1 1 0 0 0 4 17h16a1 1 0 0 0 .74-1.67C19.41 13.96 18 12.5 18 8A6 6 0 0 0 6 8c0 4.5-1.41 5.96-2.74 7.33'/>`,
  'triangle-alerte': `<path d='m21.73 18-8-14a2 2 0 0 0-3.48 0l-8 14A2 2 0 0 0 4 21h16a2 2 0 0 0 1.73-3'/><path d='M12 9v4'/><path d='M12 17h.01'/>`,
  'feuille-barree': FEUILLE + `<path d='m14.5 12.5-5 5'/><path d='m9.5 12.5 5 5'/>`,
  'courbe': `<path d='M3 3v16a2 2 0 0 0 2 2h16'/><path d='m7 15 4-4 3 3 5-6'/>`,
  'feuille-depot': FEUILLE + `<path d='M12 11v6'/><path d='m9 14 3 3 3-3'/>`,
  'reveil': `<circle cx='12' cy='13' r='8'/><path d='M12 9v4l2 2'/><path d='M5 3 2 6'/><path d='m22 6-3-3'/><path d='M6.38 18.7 4 21'/><path d='M17.64 18.67 20 21'/>`,
  'different': `<circle cx='12' cy='12' r='10'/><path d='M8 10h8'/><path d='M8 14h8'/><path d='m14.5 6.5-5 11'/>`,
  'personne-cochee': PERSONNES + `<path d='m16 11 2 2 4-4'/>`,
  'personne-loupe': `<circle cx='10' cy='7' r='4'/><path d='M10.3 15H7a4 4 0 0 0-4 4v2'/><circle cx='17' cy='17' r='3'/><path d='m21 21-1.9-1.9'/>`,
  'cadenas': `<rect x='3' y='11' width='18' height='11' rx='2'/><path d='M7 11V7a5 5 0 0 1 10 0v4'/>`,
  'nuage-barre': `<path d='m2 2 20 20'/><path d='M5.78 5.78A7 7 0 0 0 9 19h8.5a4.5 4.5 0 0 0 1.31-.2'/><path d='M21.53 16.5A4.5 4.5 0 0 0 17.5 10h-1.79A7 7 0 0 0 10 5.07'/>`,
  'numerisation': `<path d='M3 7V5a2 2 0 0 1 2-2h2'/><path d='M17 3h2a2 2 0 0 1 2 2v2'/><path d='M21 17v2a2 2 0 0 1-2 2h-2'/><path d='M7 21H5a2 2 0 0 1-2-2v-2'/><path d='M7 12h10'/>`,
  'jauge': `<path d='m12 14 4-4'/><path d='M3.34 19a10 10 0 1 1 17.32 0'/>`,
  'enveloppe-cochee': `<path d='M22 13V6a2 2 0 0 0-2-2H4a2 2 0 0 0-2 2v12a2 2 0 0 0 2 2h8'/>` + ENVELOPPE + `<path d='m16 19 2 2 4-4'/>`,
  'bouclier-barre': BOUCLIER + `<path d='m14.5 9.5-5 5'/><path d='m9.5 9.5 5 5'/>`,
  'mallette': `<path d='M16 20V4a2 2 0 0 0-2-2h-4a2 2 0 0 0-2 2v16'/><rect x='2' y='6' width='20' height='14' rx='2'/>`,
  'feuille-plus': FEUILLE + `<path d='M12 12v6'/><path d='M9 15h6'/>`,
  'liste-plus': `<path d='M11 12H3'/><path d='M16 6H3'/><path d='M16 18H3'/><path d='M18 9v6'/><path d='M21 12h-6'/>`,
  'chronometre': `<path d='M10 2h4'/><path d='m12 14 3-3'/><circle cx='12' cy='14' r='8'/>`,
  'archive': `<rect x='2' y='3' width='20' height='5' rx='1'/><path d='M4 8v11a2 2 0 0 0 2 2h12a2 2 0 0 0 2-2V8'/><path d='M10 12h4'/>`,
  'portable': `<path d='M20 16V7a2 2 0 0 0-2-2H6a2 2 0 0 0-2 2v9m16 0H4m16 0 1.28 2.55a1 1 0 0 1-.9 1.45H3.62a1 1 0 0 1-.9-1.45L4 16'/>`,
  'liste-numerotee': `<path d='M10 12h11'/><path d='M10 18h11'/><path d='M10 6h11'/><path d='M4 10h2'/><path d='M4 6h1v4'/><path d='M6 18H4c0-1 2-2 2-3s-1-1.5-2-1'/>`,
  'fauteuil': `<path d='M19 9V6a2 2 0 0 0-2-2H7a2 2 0 0 0-2 2v3'/><path d='M3 16a2 2 0 0 0 2 2h14a2 2 0 0 0 2-2v-5a2 2 0 0 0-4 0v1.5a.5.5 0 0 1-.5.5h-9a.5.5 0 0 1-.5-.5V11a2 2 0 0 0-4 0z'/><path d='M5 18v2'/><path d='M19 18v2'/>`,
  'carnet-stylo': `<path d='M13.4 2H6a2 2 0 0 0-2 2v16a2 2 0 0 0 2 2h12a2 2 0 0 0 2-2v-7.4'/><path d='M2 6h4'/><path d='M2 10h4'/><path d='M2 14h4'/><path d='M2 18h4'/><path d='M21.38 5.62a1 1 0 0 0-3-3l-5.01 5.01a2 2 0 0 0-.5.86l-.84 2.87a.5.5 0 0 0 .62.62l2.87-.84a2 2 0 0 0 .86-.5z'/>`,
  'enveloppe': `<rect x='2' y='4' width='20' height='16' rx='2'/>` + ENVELOPPE,
  'porte': `<path d='M11 20H2'/><path d='M11 4.56v16.16a1 1 0 0 0 1.24.97L19 20V5.56a2 2 0 0 0-1.52-1.94l-4-1A2 2 0 0 0 11 4.56z'/><path d='M11 4H8a2 2 0 0 0-2 2v14'/><path d='M14 12h.01'/><path d='M22 20h-3'/>`,
  'bulle-texte': `<path d='M21 15a2 2 0 0 1-2 2H7l-4 4V5a2 2 0 0 1 2-2h14a2 2 0 0 1 2 2z'/><path d='M13 8H7'/><path d='M17 12H7'/>`,
  'sablier': `<path d='M5 22h14'/><path d='M5 2h14'/><path d='M17 22v-4.17a2 2 0 0 0-.59-1.42L12 12l-4.41 4.41A2 2 0 0 0 7 17.83V22'/><path d='M7 2v4.17a2 2 0 0 0 .59 1.42L12 12l4.41-4.41A2 2 0 0 0 17 6.17V2'/>`,
  'calendrier-jours': CALENDRIER + `<path d='M8 14h.01'/><path d='M12 14h.01'/><path d='M16 14h.01'/><path d='M8 18h.01'/><path d='M12 18h.01'/><path d='M16 18h.01'/>`,
  'plume': `<path d='M12.67 19a2 2 0 0 0 1.42-.59l6.15-6.17a6 6 0 0 0-8.49-8.49L5.59 9.91A2 2 0 0 0 5 11.33V18a1 1 0 0 0 1 1z'/><path d='M16 8 2 22'/><path d='M17.5 15H9'/>`,
  'calques': `<path d='M12.83 2.18a2 2 0 0 0-1.66 0L2.6 6.08a1 1 0 0 0 0 1.83l8.58 3.91a2 2 0 0 0 1.66 0l8.58-3.9a1 1 0 0 0 0-1.83z'/><path d='m22 17.65-9.17 4.16a2 2 0 0 1-1.66 0L2 17.65'/><path d='m22 12.65-9.17 4.16a2 2 0 0 1-1.66 0L2 12.65'/>`,
  'avion-papier': `<path d='M14.54 21.69a.5.5 0 0 0 .94-.03l6.5-19a.5.5 0 0 0-.64-.64l-19 6.5a.5.5 0 0 0-.03.94l7.93 3.18a2 2 0 0 1 1.11 1.11z'/><path d='m21.85 2.15-10.94 10.94'/>`,
  'signature': `<path d='M3 21h18'/><path d='M4 16c1.5-4 3.5-9 5-9s-.5 8 1.5 8 2.5-4 4-4 1 3 2.5 3 2-1 3-2'/>`,
  'feuille-signee': FEUILLE + `<path d='M8 17c1-1.5 1.8-2 2.5-1s1.3 1.5 2.3.3 1.7-.8 2.7.4'/>`,
  'horloge': `<circle cx='12' cy='12' r='10'/><path d='M12 6v6l4 2'/>`,
  'rond-plus': `<circle cx='12' cy='12' r='10'/><path d='M8 12h8'/><path d='M12 8v8'/>`,
  'telechargement': `<path d='M21 15v4a2 2 0 0 1-2 2H5a2 2 0 0 1-2-2v-4'/><path d='m7 10 5 5 5-5'/><path d='M12 15V3'/>`,
  'drapeau': `<path d='M4 15s1-1 4-1 5 2 8 2 4-1 4-1V3s-1 1-4 1-5-2-8-2-4 1-4 1z'/><path d='M4 22v-7'/>`,
  'bouclier-coche': BOUCLIER + `<path d='m9 12 2 2 4-4'/>`,
  'livre-ouvert': `<path d='M12 7v14'/><path d='M3 18a1 1 0 0 1-1-1V4a1 1 0 0 1 1-1h5a4 4 0 0 1 4 4 4 4 0 0 1 4-4h5a1 1 0 0 1 1 1v13a1 1 0 0 1-1 1h-6a3 3 0 0 0-3 3 3 3 0 0 0-3-3z'/>`,
  'journal': `<path d='M15 18h-5'/><path d='M18 14h-8'/><path d='M4 22h16a2 2 0 0 0 2-2V4a2 2 0 0 0-2-2H8a2 2 0 0 0-2 2v16a2 2 0 0 1-4 0v-9a2 2 0 0 1 2-2h2'/><rect x='10' y='6' width='8' height='4' rx='1'/>`,
  'echange': `<path d='M8 3 4 7l4 4'/><path d='M4 7h16'/><path d='m16 21 4-4-4-4'/><path d='M20 17H4'/>`,
  'interdit': `<circle cx='12' cy='12' r='10'/><path d='m4.9 4.9 14.2 14.2'/>`,
  'coffre': `<rect x='3' y='3' width='18' height='17' rx='2'/><circle cx='12' cy='11.5' r='3.5'/><path d='M12 8v1'/><path d='M15.5 11.5h-1'/><path d='M12 15v-1'/><path d='M8.5 11.5h1'/><path d='M7 20v2'/><path d='M17 20v2'/>`,
  'base': `<ellipse cx='12' cy='5' rx='9' ry='3'/><path d='M3 5v14a9 3 0 0 0 18 0V5'/><path d='M3 12a9 3 0 0 0 18 0'/>`,
  'colis': `<path d='M11 21.73a2 2 0 0 0 2 0l7-4A2 2 0 0 0 21 16V8a2 2 0 0 0-1-1.73l-7-4a2 2 0 0 0-2 0l-7 4A2 2 0 0 0 3 8v8a2 2 0 0 0 1 1.73z'/><path d='M12 22V12'/><path d='m3.3 7 8.7 5 8.7-5'/><path d='m7.5 4.27 9 5.15'/>`,
  'formes': `<path d='M8.3 10a.7.7 0 0 1-.63-1.02l3.7-6.6a.7.7 0 0 1 1.26 0l3.7 6.6A.7.7 0 0 1 15.7 10z'/><rect x='3' y='14' width='7' height='7' rx='1'/><circle cx='17.5' cy='17.5' r='3.5'/>`,
  'grille': `<rect x='3' y='3' width='7' height='7' rx='1'/><rect x='14' y='3' width='7' height='7' rx='1'/><rect x='14' y='14' width='7' height='7' rx='1'/><rect x='3' y='14' width='7' height='7' rx='1'/>`,
  'pieces': `<circle cx='8' cy='8' r='6'/><path d='M18.09 10.37A6 6 0 1 1 10.34 18'/><path d='M7 6h1v4'/><path d='m16.71 13.88.7.71-2.82 2.82'/>`,
  'pourcent': `<path d='M19 5 5 19'/><circle cx='6.5' cy='6.5' r='2.5'/><circle cx='17.5' cy='17.5' r='2.5'/>`,
  'carte-bancaire': `<rect x='2' y='5' width='20' height='14' rx='2'/><path d='M2 10h20'/>`,
  'palais': `<path d='M3 22h18'/><path d='M6 18v-7'/><path d='M10 18v-7'/><path d='M14 18v-7'/><path d='M18 18v-7'/><path d='M12 2 20 7H4z'/>`,
  'curseurs': `<path d='M4 21v-7'/><path d='M4 10V3'/><path d='M12 21v-9'/><path d='M12 8V3'/><path d='M20 21v-5'/><path d='M20 12V3'/><path d='M2 14h4'/><path d='M10 8h4'/><path d='M18 16h4'/>`,
  'palette': `<path d='M12 22a1 1 0 0 1 0-20 10 9 0 0 1 10 9 5 5 0 0 1-5 5h-2.25a1.75 1.75 0 0 0-1.4 2.8l.3.4a1.75 1.75 0 0 1-1.4 2.8z'/><circle cx='6.8' cy='12.8' r='1.5'/><circle cx='8.6' cy='7.9' r='1.5'/><circle cx='13.4' cy='6.4' r='1.5'/><circle cx='17.4' cy='10.2' r='1.5'/>`,
  'cle': `<path d='m15.5 7.5 2.3 2.3a1 1 0 0 0 1.4 0l2.1-2.1a1 1 0 0 0 0-1.4L19 4'/><path d='m21 2-9.6 9.6'/><circle cx='7.5' cy='15.5' r='5.5'/>`,
  'personne': `<circle cx='12' cy='8' r='5'/><path d='M20 21a8 8 0 0 0-16 0'/>`,
  'portefeuille': `<path d='M19 7V4a1 1 0 0 0-1-1H5a2 2 0 0 0 0 4h15a1 1 0 0 1 1 1v4h-3a2 2 0 0 0 0 4h3a1 1 0 0 0 1-1v-2a1 1 0 0 0-1-1'/><path d='M3 5v14a2 2 0 0 0 2 2h15a1 1 0 0 0 1-1v-4'/>`,
  'feuille-texte': FEUILLE + `<path d='M10 9H8'/><path d='M16 13H8'/><path d='M16 17H8'/>`,
  'ticket': `<path d='M4 2v20l2-1 2 1 2-1 2 1 2-1 2 1 2-1 2 1V2l-2 1-2-1-2 1-2-1-2 1-2-1-2 1z'/><path d='M8 8h8'/><path d='M8 12h8'/><path d='M8 16h5'/>`,
  'personnes': PERSONNES + `<path d='M22 21v-2a4 4 0 0 0-3-3.87'/><path d='M16 3.13a4 4 0 0 1 0 7.75'/>`,

  // --- Les operations de la comptabilite et leurs ecrans, les widgets du nouvel accueil (16/12/2026, conv-2630)
  'gomme': `<path d='M21 21H8a2 2 0 0 1-1.42-.587l-3.994-3.999a2 2 0 0 1 0-2.828l10-10a2 2 0 0 1 2.829 0l5.999 6a2 2 0 0 1 0 2.828L12.834 21'/><path d='m5.082 11.09 8.828 8.828'/>`,
  'double-coche': `<path d='M18 6 7 17l-5-5'/><path d='m22 10-7.5 7.5L13 16'/>`,
  'boutique': `<path d='M15 21v-5a1 1 0 0 0-1-1h-4a1 1 0 0 0-1 1v5'/><path d='M17.774 10.31a1.12 1.12 0 0 0-1.549 0 2.5 2.5 0 0 1-3.451 0 1.12 1.12 0 0 0-1.548 0 2.5 2.5 0 0 1-3.452 0 1.12 1.12 0 0 0-1.549 0 2.5 2.5 0 0 1-3.77-3.248l2.889-4.184A2 2 0 0 1 7 2h10a2 2 0 0 1 1.653.873l2.895 4.192a2.5 2.5 0 0 1-3.774 3.244'/><path d='M4 10.95V19a2 2 0 0 0 2 2h12a2 2 0 0 0 2-2v-8.05'/>`,
  'reprise': `<path d='M3 12a9 9 0 1 0 9-9 9.75 9.75 0 0 0-6.74 2.74L3 8'/><path d='M3 3v5h5'/><path d='M12 7v5l4 2'/>`,
  'tour': `<path d='M12 10h.01'/><path d='M12 14h.01'/><path d='M12 6h.01'/><path d='M16 10h.01'/><path d='M16 14h.01'/><path d='M16 6h.01'/><path d='M8 10h.01'/><path d='M8 14h.01'/><path d='M8 6h.01'/><path d='M9 22v-3a1 1 0 0 1 1-1h4a1 1 0 0 1 1 1v3'/><rect x='4' y='2' width='16' height='20' rx='2'/>`,
  'personne-ronde': `<path d='M17.925 20.056a6 6 0 0 0-11.851.001'/><circle cx='12' cy='11' r='4'/><circle cx='12' cy='12' r='10'/>`,
  'tirelire': `<path d='M11 17h3v2a1 1 0 0 0 1 1h2a1 1 0 0 0 1-1v-3a3.16 3.16 0 0 0 2-2h1a1 1 0 0 0 1-1v-2a1 1 0 0 0-1-1h-1a5 5 0 0 0-2-4V3a4 4 0 0 0-3.2 1.6l-.3.4H11a6 6 0 0 0-6 6v1a5 5 0 0 0 2 4v3a1 1 0 0 0 1 1h2a1 1 0 0 0 1-1z'/><path d='M16 10h.01'/><path d='M2 8v1a2 2 0 0 0 2 2h1'/>`,
  'liste': `<path d='M3 5h.01'/><path d='M3 12h.01'/><path d='M3 19h.01'/><path d='M8 5h13'/><path d='M8 12h13'/><path d='M8 19h13'/>`,
  'etiquettes': `<path d='M13.172 2a2 2 0 0 1 1.414.586l6.71 6.71a2.4 2.4 0 0 1 0 3.408l-4.592 4.592a2.4 2.4 0 0 1-3.408 0l-6.71-6.71A2 2 0 0 1 6 9.172V3a1 1 0 0 1 1-1z'/><path d='M2 7v6.172a2 2 0 0 0 .586 1.414l6.71 6.71a2.4 2.4 0 0 0 3.191.193'/><circle cx='10.5' cy='6.5' r='.5' fill='currentColor'/>`,
  'tendance': `<path d='M16 7h6v6'/><path d='m22 7-8.5 8.5-5-5L2 17'/>`,
  'loupe': `<path d='m21 21-4.34-4.34'/><circle cx='11' cy='11' r='8'/>`,
  'sac': `<path d='M16 10a4 4 0 0 1-8 0'/><path d='M3.103 6.034h17.794'/><path d='M3.4 5.467a2 2 0 0 0-.4 1.2V20a2 2 0 0 0 2 2h14a2 2 0 0 0 2-2V6.667a2 2 0 0 0-.4-1.2l-2-2.667A2 2 0 0 0 17 2H7a2 2 0 0 0-1.6.8z'/>`,
  'retour': `<path d='M9 14 4 9l5-5'/><path d='M4 9h10.5a5.5 5.5 0 0 1 5.5 5.5 5.5 5.5 0 0 1-5.5 5.5H11'/>`,
  'cadenas-ouvert': `<rect width='18' height='11' x='3' y='11' rx='2' ry='2'/><path d='M7 11V7a5 5 0 0 1 9.9-1'/>`,
  'rafraichir': `<path d='M3 12a9 9 0 0 1 9-9 9.75 9.75 0 0 1 6.74 2.74L21 8'/><path d='M21 3v5h-5'/><path d='M21 12a9 9 0 0 1-9 9 9.75 9.75 0 0 1-6.74-2.74L3 16'/><path d='M8 16H3v5'/>`,
  'camembert': `<path d='M21 12c.552 0 1.005-.449.95-.998a10 10 0 0 0-8.953-8.951c-.55-.055-.998.398-.998.95v8a1 1 0 0 0 1 1z'/><path d='M21.21 15.89A10 10 0 1 1 8 2.83'/>`,
  'camion': `<path d='M14 18V6a2 2 0 0 0-2-2H4a2 2 0 0 0-2 2v11a1 1 0 0 0 1 1h2'/><path d='M15 18H9'/><path d='M19 18h2a1 1 0 0 0 1-1v-3.65a1 1 0 0 0-.22-.624l-3.48-4.35A1 1 0 0 0 17.52 8H14'/><circle cx='17' cy='18' r='2'/><circle cx='7' cy='18' r='2'/>`,
  'rouleau': `<path d='M15 12h-5'/><path d='M15 8h-5'/><path d='M19 17V5a2 2 0 0 0-2-2H4'/><path d='M8 21h12a2 2 0 0 0 2-2v-1a1 1 0 0 0-1-1H11a1 1 0 0 0-1 1v1a2 2 0 1 1-4 0V5a2 2 0 1 0-4 0v2a1 1 0 0 0 1 1h3'/>`,
  'monnaie': `<path d='M11 15h2a2 2 0 1 0 0-4h-3c-.6 0-1.1.2-1.4.6L3 17'/><path d='m7 21 1.6-1.4c.3-.4.8-.6 1.4-.6h4c1.1 0 2.1-.4 2.8-1.2l4.6-4.4a2 2 0 0 0-2.75-2.91l-4.2 3.9'/><path d='m2 16 6 6'/><circle cx='16' cy='9' r='2.9'/><circle cx='6' cy='5' r='3'/>`,
  'poignee-de-main': `<path d='m11 17 2 2a1 1 0 1 0 3-3'/><path d='m14 14 2.5 2.5a1 1 0 1 0 3-3l-3.88-3.88a3 3 0 0 0-4.24 0l-.88.88a1 1 0 1 1-3-3l2.81-2.81a5.79 5.79 0 0 1 7.06-.87l.47.28a2 2 0 0 0 1.42.25L21 4'/><path d='m21 3 1 11h-2'/><path d='M3 3 2 14l6.5 6.5a1 1 0 1 0 3-3'/><path d='M3 4h8'/>`,
  'banque': `<path d='M10 18v-7'/><path d='M11.119 2.205a2 2 0 0 1 1.762 0l7.84 3.846A.5.5 0 0 1 20.5 7h-17a.5.5 0 0 1-.22-.949z'/><path d='M14 18v-7'/><path d='M18 18v-7'/><path d='M3 22h18'/><path d='M6 18v-7'/>`,
  'microscope': `<path d='M6 18h8'/><path d='M3 22h18'/><path d='M14 22a7 7 0 1 0 0-14h-1'/><path d='M9 14h2'/><path d='M9 12a2 2 0 0 1-2-2V6h6v4a2 2 0 0 1-2 2Z'/><path d='M12 6V3a1 1 0 0 0-1-1H9a1 1 0 0 0-1 1v3'/>`,
  'megaphone': `<path d='M11 6a13 13 0 0 0 8.4-2.8A1 1 0 0 1 21 4v12a1 1 0 0 1-1.6.8A13 13 0 0 0 11 14H5a2 2 0 0 1-2-2V8a2 2 0 0 1 2-2z'/><path d='M6 14a12 12 0 0 0 2.4 7.2 2 2 0 0 0 3.2-2.4A8 8 0 0 1 10 14'/><path d='M8 6v8'/>`,
  'livre-comptes': `<path d='M4 19.5v-15A2.5 2.5 0 0 1 6.5 2H19a1 1 0 0 1 1 1v18a1 1 0 0 1-1 1H6.5a1 1 0 0 1 0-5H20'/><path d='M8 11h8'/><path d='M8 7h6'/>`,
  'recu': `<path d='M13 16H8'/><path d='M14 8H8'/><path d='M16 12H8'/><path d='M4 3a1 1 0 0 1 1-1 1.3 1.3 0 0 1 .7.2l.933.6a1.3 1.3 0 0 0 1.4 0l.934-.6a1.3 1.3 0 0 1 1.4 0l.933.6a1.3 1.3 0 0 0 1.4 0l.933-.6a1.3 1.3 0 0 1 1.4 0l.934.6a1.3 1.3 0 0 0 1.4 0l.933-.6A1.3 1.3 0 0 1 19 2a1 1 0 0 1 1 1v18a1 1 0 0 1-1 1 1.3 1.3 0 0 1-.7-.2l-.933-.6a1.3 1.3 0 0 0-1.4 0l-.934.6a1.3 1.3 0 0 1-1.4 0l-.933-.6a1.3 1.3 0 0 0-1.4 0l-.933.6a1.3 1.3 0 0 1-1.4 0l-.934-.6a1.3 1.3 0 0 0-1.4 0l-.933.6a1.3 1.3 0 0 1-.7.2 1 1 0 0 1-1-1z'/>`,
  'arborescence': `<path d='M8 5h13'/><path d='M13 12h8'/><path d='M13 19h8'/><path d='M3 10a2 2 0 0 0 2 2h3'/><path d='M3 5v12a2 2 0 0 0 2 2h3'/>`,

  // --- Les gestes, les pieces et les reperes des ecrans (conv-3361) : chacun avait son dessin en dur, hors du jeu choisi.
  'filtre': `<path d='M22 3H2l8 9.46V19l4 2v-8.54z'/>`,
  'panneau': `<rect x='3' y='3' width='18' height='18' rx='2'/><path d='M9 3v18'/>`,
  'copier': `<rect x='8' y='8' width='14' height='14' rx='2'/><path d='M4 16a2 2 0 0 1-2-2V4a2 2 0 0 1 2-2h10a2 2 0 0 1 2 2'/>`,
  'crayon': `<path d='M21.17 6.81a1 1 0 0 0-3.99-3.99L3.84 16.17a2 2 0 0 0-.5.83l-1.32 4.35a.5.5 0 0 0 .62.62l4.35-1.32a2 2 0 0 0 .83-.5z'/><path d='m15 5 4 4'/>`,
  'ouvrir-a-part': `<path d='M18 13v6a2 2 0 0 1-2 2H5a2 2 0 0 1-2-2V8a2 2 0 0 1 2-2h6'/><path d='M15 3h6v6'/><path d='M10 14 21 3'/>`,
  'enregistrer': `<path d='M15.2 3a2 2 0 0 1 1.4.6l3.8 3.8a2 2 0 0 1 .6 1.4V19a2 2 0 0 1-2 2H5a2 2 0 0 1-2-2V5a2 2 0 0 1 2-2z'/><path d='M17 21v-7a1 1 0 0 0-1-1H8a1 1 0 0 0-1 1v7z'/><path d='M7 3v4a1 1 0 0 0 1 1h7V3z'/>`,
  'corbeille': `<path d='M5 6v14a2 2 0 0 0 2 2h10a2 2 0 0 0 2-2V6z'/><path d='M3 6h18'/><path d='M8 6V4a2 2 0 0 1 2-2h4a2 2 0 0 1 2 2v2'/><path d='M10 11v6'/><path d='M14 11v6'/>`,
  'eclair': `<path d='M4 14a1 1 0 0 1-.78-1.63l9.9-10.2a.5.5 0 0 1 .86.46l-1.92 6.02A1 1 0 0 0 13 10h7a1 1 0 0 1 .78 1.63l-9.9 10.2a.5.5 0 0 1-.86-.46l1.92-6.02A1 1 0 0 0 11 14z'/>`,
  'trombone': `<path d='M19 8v7.5a7 7 0 0 1-14 0V6.5a3.5 3.5 0 0 1 7 0V15'/>`,
  'globe': `<circle cx='12' cy='12' r='10'/><path d='M12 2a14.5 14.5 0 0 0 0 20 14.5 14.5 0 0 0 0-20z'/><path d='M2 12h20'/>`,
  'ecran': `<rect x='2' y='3' width='20' height='14' rx='2'/><path d='M8 21h8'/><path d='M12 17v4'/>`,
  'scanner': `<path d='M4 10 6.5 4h11L20 10z'/><rect x='2' y='10' width='20' height='10' rx='2'/><path d='M6 15h8'/><path d='M18 15h.01'/>`,
  'photo': `<rect x='3' y='3' width='18' height='18' rx='2'/><path d='M3 16.5 9 11l9.5 10H5a2 2 0 0 1-2-2z'/><circle cx='15.5' cy='8.5' r='2'/>`,
  'feuille-loupe': FEUILLE + `<circle cx='11.5' cy='14' r='2.8'/><path d='m15.8 18.3-2.2-2.2'/>`,
  'maillon': `<path d='M10 13a5 5 0 0 0 7.54.54l3-3a5 5 0 0 0-7.07-7.07l-1.72 1.71'/><path d='M14 11a5 5 0 0 0-7.54-.54l-3 3a5 5 0 0 0 7.07 7.07l1.71-1.71'/>`,
  'pivoter-droite': `<path d='M21 12a9 9 0 1 1-9-9c2.52 0 4.93 1 6.74 2.74L21 8'/><path d='M21 3v5h-5'/>`,
  'pivoter-gauche': `<path d='M3 12a9 9 0 1 0 9-9 9.75 9.75 0 0 0-6.74 2.74L3 8'/><path d='M3 3v5h5'/>`,
  'retourner': `<path d='M12 3v18'/><path d='m8 7 4-4 4 4'/><path d='m8 17 4 4 4-4'/>`,
  'boussole': `<circle cx='12' cy='12' r='10'/><path d='m16.24 7.76-1.8 5.41a2 2 0 0 1-1.27 1.27l-5.41 1.8 1.8-5.41a2 2 0 0 1 1.27-1.27z'/>`,
  'clair-sombre': `<circle cx='12' cy='12' r='10'/><path d='M12 18a6 6 0 0 0 0-12z'/>`,

  // --- Un ecran ou une operation encore sans icone a lui (IconeMenu.test.tsx le refuse) : la feuille.
  'feuille': FEUILLE,
} as const

export type NomIcone = keyof typeof DESSINS
export const NOMS_ICONES = Object.keys(DESSINS) as NomIcone[]

/** L'icone d'une nouveaute, par le code que donne le C# ; un code inconnu ne montre rien. */
export const ICONE_NOUVEAUTE: Readonly<Record<string, NomIcone>> = {
  boussole: 'boussole', profil: 'personne', megaphone: 'megaphone', 'clair-sombre': 'clair-sombre',
}

/** L'icone de chaque OPERATION du menu, par son titre (Pont/MenuAccueil.cs). */
export const ICONE_OPERATION: Readonly<Record<string, NomIcone>> = {
  'Formalités': 'presse-papier-coche',
  'Dossiers RCS': 'chemise',
  'DCA': 'histogramme',
  'DBE': 'organigramme',
  'DAS': 'feuilles',
  'Registres et parutions': 'livre-ouvert',
  'Annonces au BODACC': 'journal',
  'Surveillances': 'oeil',
  'Affaires': 'balance',
  'Audiences': 'calendrier',
  'Décisions': 'marteau',
  'Procédures collectives': 'bouee',
  'Injonctions de payer': 'billet',
  'Endettement': 'cadenas',
  'États et registres': 'chemise-ouverte',
  'Suivis': 'pouls',
  'Corrections et suppressions': 'gomme',
  'Tarifs': 'etiquette',
  'Expresso': 'tasse',
  'Clients': 'fiche-contact',
  'Éditions des clients': 'rouleau',
  'Encaissements': 'monnaie',
  'Comptes de tiers': 'poignee-de-main',
  'Banque': 'banque',
  'Expertises': 'microscope',
  'BODACC et statistiques': 'megaphone',
  'Comptes PC': 'livre-comptes',
  'Créances PC': 'recu',
  'Trésor et états PC': 'coffre',
  'Comptabilité': 'calculatrice',
  'Plan et exercices': 'arborescence',
  'Trésorerie et TVA': 'pourcent',
}

/** L'icone de chaque ECRAN du menu, par son code (Pont/MenuAccueil.cs), dans l'ordre du menu. */
export const ICONE_ECRAN: Readonly<Record<string, NomIcone>> = {
  // Formalités
  PROC_DEMANDE: 'corbeille-arrivee',
  // Lot 12 du plan-78e3a1ea : suivre, rééditer, supprimer, restaurer, voir et pivoter un document produit.
  PROC_DOCUMENTS_PRODUITS: 'feuilles',
  PROC_IMMAT: 'immeuble',
  PROC_COMMANDES_WEB: 'chariot',
  OUVERTURE_DOSSIER: 'chemise-plus',
  PROC_MMA: 'bulle-texte',
  PROC_XEX: 'imprimante',
  PROC_IMMATPP: 'boutique',
  // Dossiers RCS
  PROC_VDOSSIER: 'chemise-ouverte',
  PROC_MB1: 'carre-stylo',
  PROC_MA1: 'personne-ronde',
  PROC_MDIL: 'liste-cochee',
  PROC_REPRIPM: 'reprise',
  PROC_IMMATSEC: 'tour',
  PROC_IMMATAC: 'poignee-de-main',
  PROC_RCS_RAPP: 'echange',
  PROC_RETIQ1: 'etiquettes',
  // Surveillances : radiations et mentions (lot 9 du plan-9ec7f16d)
  PROC_RADIATION: 'boutique',
  PROC_ROF: 'feuille-barree',
  PROC_MOF: 'crayon-ligne',
  PROC_EDI_MOF: 'balance',
  // DCA
  PROC_DCA: 'calculatrice',
  PROC_DCA_RELANCE: 'cloche',
  PROC_DCA_INJ: 'triangle-alerte',
  PROC_REJETS_BILANS: 'feuille-barree',
  PROC_VCHIFFRES: 'courbe',
  // DBE
  PROC_DASBEN: 'feuille-depot',
  PROC_DBE_RELANCE: 'cloche',
  PROC_DBE_INJ: 'triangle-alerte',
  PROC_SRBE_RAPPEL: 'reveil',
  PROC_DBEN_ALERT: 'different',
  PROC_BE: 'personne-cochee',
  PROC_BEN: 'personne-loupe',
  // DAS
  PROC_DAS: 'feuille-depot',
  PROC_ACTRET: 'cadenas',
  PROC_ACTREJ: 'feuille-barree',
  PROC_ACTREJ_CMD_WEB: 'nuage-barre',
  PROC_ACTES_NUM: 'numerisation',
  PROC_PARAPH: 'crayon-ligne',
  PROC_DCOFFRE: 'coffre',
  // Registres et parutions
  PROC_REGR: 'imprimante',
  PROC_ETATEND: 'feuille-signee',
  PROC_RRME: 'imprimante',
  PROC_STATNANTI: 'histogramme',
  PROC_LISTEPC: 'bouee', // celle de l'operation « Procédures collectives », dont il est le registre
  PROC_SURVPC: 'sablier', // ce qui arrive a terme, comme « Délibérés »
  // Annonces au BODACC
  PROC_BORENV: 'avion-papier',
  PROC_BOAP: 'feuille-signee',
  PROC_BODCP: 'feuille-depot',
  PROC_TRCJNRET: 'bouclier-barre',
  // Surveillances
  PROC_SURV: 'jauge',
  PROC_SURV_PARAM: 'curseurs',
  PROC_RSURV: 'reveil',
  PROC_ISURV: 'marteau',
  PROC_RNSURVDEMAT: 'enveloppe-cochee',
  PROC_CJRECT: 'bouclier-barre',
  PROC_XACTION: 'carre-stylo',
  PROC_XDAS: 'carre-stylo',
  PROC_XDCA: 'carre-stylo',
  // Affaires
  PROC_VJUD: 'mallette',
  PROC_XAFF: 'feuille-plus',
  PROC_CJUD: 'liste-plus',
  PROC_MJUD: 'carre-stylo',
  PROC_OPE: 'marteau',
  PROC_MESIN: 'chronometre',
  PROC_GEDJUD: 'archive',
  PROC_VTRID: 'portable',
  // Audiences
  PROC_GESTAUDS: 'liste-numerotee',
  PROC_COMPO: 'fauteuil',
  PROC_PREAUD: 'carnet-stylo',
  PROC_GCONV: 'enveloppe',
  PROC_MPCS: 'porte',
  PROC_RETAUD: 'bulle-texte',
  PROC_LISTE_DELIBERES: 'sablier',
  PROC_AUDIENCE: 'calendrier-jours',
  // Décisions
  PROC_REDA: 'plume',
  PROC_REDA_MASSE: 'calques',
  PROC_DEST_REDA: 'avion-papier',
  PROC_SIGNJUD: 'signature',
  PROC_ORDOSIGN: 'feuille-signee',
  PROC_EDT_DIFF: 'horloge',
  // Les ecrans neufs du plan-72560f4a (lots 2 et 8), entres au menu sans icone : rattrapes au lot 9.
  PROC_EPENATTENTE: 'megaphone',
  PROC_IMPLEG: 'imprimante',
  // Procédures collectives
  PROC_NPC: 'rond-plus',
  PROC_DEP: 'feuille-depot',
  PROC_DEPPCM: 'calques',
  PROC_MPC: 'carre-stylo',
  PROC_INTEGCREANCE: 'telechargement',
  PROC_CLOT: 'drapeau',
  PROC_CHM: 'echange',
  // Lot 3 du plan-2e5c5f29 : les ordonnances du juge-commissaire rendues en serie.
  PROC_ORDOJC: 'feuille-signee',
  // Injonctions de payer
  PROC_IPE: 'feuille-plus',
  PROC_SURVIP: 'sablier',
  PROC_IPSUIVI: 'bouclier-coche',
  // Endettement
  PROC_CINS: 'livre-ouvert',
  PROC_RECHERCHE_INSCRIPTIONS: 'loupe',
  PROC_INS_M: 'liste-cochee',
  PROC_INS_S: 'oeil',
  PROC_RADINS: 'feuille-barree',
  PROC_REN: 'calendrier-jours',
  PROC_XINS: 'crayon-ligne',
  PROC_XXINS: 'interdit',
  PROC_TRA_INS: 'echange',
  PROC_RSERP: 'retour',
  PROC_RENTP: 'billet',
  PROC_CREANREP: 'fiche-contact',
  PROC_BATEAU: 'ancre',
  // Corrections et suppressions
  PROC_XLIENPC: 'crayon-ligne',
  PROC_XXAFF: 'feuille-barree',
  // Suivis
  PROC_SDEMATJUD: 'journal',
  PROC_VNOTIF: 'echange',
  PROC_NOTIF: 'megaphone',
  PROC_SSAC2A: 'enveloppe',
  PROC_FNIG: 'interdit',
  PROC_RETOURLRAR: 'enveloppe-cochee',
  // Lot 8 du plan-78e3a1ea : saisir une lettre recommandee, le bordereau, les retours, les NPAI.
  PROC_RECOMMANDES: 'enveloppe',
  PROC_COFFRE_FORT: 'coffre',
  PROC_REQUETES: 'base',
  PROC_TRANSDOC: 'avion-papier',
  // Tarifs
  PROC_ARTICLE: 'colis',
  PROC_ARTCAT: 'formes',
  PROC_ARTGROUPE: 'grille',
  PROC_ARTGESTION2: 'pieces',
  PROC_ARTTVA: 'pourcent',
  PROC_ARTEDITTARIF: 'imprimante',
  // Expresso
  PROC_GESTMODEPAIEMENT: 'carte-bancaire',
  PROC_PARAM: 'palais',
  PROC_PARAMEXPRESSO: 'curseurs',
  PROC_GESTDROITSEXP: 'cle',
  // Clients
  PROC_GCLIENT: 'personne',
  PROC_CLIBALANCE: 'portefeuille',
  PROC_RELCLI: 'feuille-texte',
  PROC_FIMP: 'ticket',
  PROC_GESTTIERSPAYEURS: 'personnes',
  PROC_CREANCESCLI: 'sablier',
  PROC_CLIDIVERS: 'personne-ronde',
  PROC_CLIPROVI: 'tirelire',
  // Éditions des clients
  PROC_CLILISTE: 'liste',
  PROC_CLIETIQUETTE: 'etiquettes',
  PROC_CLIEVOLSOLDE: 'tendance',
  // Encaissements
  PROC_GCOM: 'curseurs',
  PROC_RECHENC: 'loupe',
  PROC_REJET: 'feuille-barree',
  PROC_JCAISSE: 'portefeuille',
  PROC_JVENTE: 'sac',
  PROC_NONUTIL: 'retour',
  PROC_ETATAFFAIRE: 'mallette',
  PROC_LIBAFFAIRE: 'cadenas-ouvert',
  // Comptes de tiers
  PROC_TROPPERCU: 'retour',
  PROC_CPTEMANDATAIRE: 'personne-cochee',
  PROC_CENTRAVOC: 'balance',
  PROC_CLIDIVSTATS: 'histogramme',
  // Banque
  PROC_REMBANQ: 'telechargement',
  PROC_SUIVIENCAISS: 'pouls',
  PROC_LCGROUPEES: 'calques',
  PROC_LCCLTCPTE: 'personnes',
  PROC_EDNOTIF: 'cloche',
  PROC_EDCHQEMIS: 'avion-papier',
  PROC_ENCPERDUS: 'feuille-barree',
  PROC_GESTBANQ: 'carte-bancaire',
  // Expertises
  PROC_EXPERTCOMPTES: 'portefeuille',
  PROC_EXPERTECRITURES: 'carnet-stylo',
  PROC_EXPERTERB: 'double-coche',
  PROC_EXPERTBALANCE: 'imprimante',
  PROC_GESTBANQEXP: 'coffre',
  PROC_EXPERTTRANSFERT: 'echange',
  // BODACC et statistiques
  PROC_BODACCGESTION: 'journal',
  PROC_RELVEBOD: 'feuille-texte',
  PROC_EDIFIBEN: 'avion-papier',
  PROC_STATS: 'histogramme',
  PROC_STATINTERNES: 'courbe',
  PROC_REGENLIGNE: 'rafraichir',
  PROC_VERIFBASE: 'base',
  // Comptes PC
  PROC_PCENCAISS: 'calques',
  PROC_FACTPCMASSE: 'ticket',
  PROC_FACTPCMASSEACTE: 'marteau',
  PROC_PAYEURAFFECT: 'personne',
  PROC_RELCPTEPC: 'curseurs',
  PROC_PCCHANGEPYEUR: 'echange',
  // Créances PC
  PROC_CREANCEPC: 'rond-plus',
  PROC_CREANCECTRL: 'liste-cochee',
  PROC_CREANCESREEDIT: 'imprimante',
  // Trésor et états PC
  PROC_PCORDTRESOR: 'feuille-signee',
  PROC_ORDOTPG: 'monnaie',
  PROC_PCTPG: 'rafraichir',
  PROC_PCETAT: 'feuille-texte',
  PROC_PCLENCAISS: 'liste',
  PROC_RECAPPCPYEUR: 'personnes',
  PROC_PCREPART: 'camembert',
  // Comptabilité
  PROC_COMPTA_ECRITURES: 'plume',
  PROC_COMPTA_PIECES: 'feuilles',
  PROC_COMPTA_RECHERCHE: 'loupe',
  PROC_COMPTA_MODELES: 'calques',
  PROC_COMPTA_IMPORT: 'telechargement',
  PROC_CLOTJOURNAUX: 'cadenas',
  // Plan et exercices
  PROC_CPTPLAN: 'livre-ouvert',
  PROC_COMPTA_JOURNAUX: 'journal',
  PROC_COMPTA_EXERCICE: 'calendrier',
  PROC_COMPTAFOURN: 'camion',
  PROC_COMPTA_LCFOURN: 'enveloppe',
  PROC_MOULINETTEPC: 'gomme',
  // Trésorerie et TVA
  PROC_FIGER_EXP: 'cadenas',
  PROC_PASSAGE_COMPTA: 'echange',
  PROC_ETAT_RAPPROCHEMENT: 'double-coche',
  PROC_COMPTA_EDIT: 'imprimante',
  PROC_JTVA: 'feuille-texte',
}

/** Le trace d'une icone ; un nom inconnu prend la feuille. */
export function dessinMenu(nom: string): string {
  return (DESSINS as Record<string, string>)[nom] ?? FEUILLE
}

/** Les vues habillees, une fois par dessin : un volet en montre seize. */
const habilles = new Map<string, string>()
export function dessinVue(nom: string): string {
  const deja = habilles.get(nom) ?? habiller(nom, dessinMenu(nom))
  habilles.set(nom, deja)
  return deja
}

/** L'icone d'une operation (par son titre), d'un ecran (par son code) ou un dessin nomme ; sinon la feuille. */
export function IconeMenu({ operation, ecran, dessin, classe = 'rig-menu__icone', taille }: {
  operation?: string, ecran?: string, dessin?: NomIcone | undefined, classe?: string, taille?: number
}) {
  const nom = dessin ?? (operation !== undefined ? ICONE_OPERATION[operation]
    : ecran !== undefined ? ICONE_ECRAN[ecran] : undefined) ?? 'feuille'
  return (
    <svg className={`${classe} rig-vue rig-vue--${couleurDe(nom)}`.trim()} data-dessin={nom} viewBox="0 0 24 24" width={taille} height={taille}
         aria-hidden="true" focusable="false" dangerouslySetInnerHTML={{ __html: dessinVue(nom) }} />
  )
}
