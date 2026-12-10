// Une VUE D'ACCUEIL d'exemple pour les tests (forme de Pont/Accueil.cs, VueAccueil) :
// petite, mais chaque bloc y est present, pour que chaque test n'ecrive que ce qu'il change.

import type { AlerteLigneVue, PanneauTuilesVue, TuileVue, VuePlanAccueil } from '../accueil/types'

export function ligne(id: string, nombre: number, titre: string): AlerteLigneVue {
  return { id, nombre, palier: nombre > 10 ? 'fort' : 'faible', titre, detail: 'detail ' + id, libelleCible: 'Ecran ' + id }
}

export function tuile(id: string, partiel: Partial<TuileVue> = {}): TuileVue {
  return {
    id, titre: 'Titre ' + id, maitresse: false, devant: false,
    colonne: 1, ligne: 1, largeur: 3, hauteur: 2, rang: 1,
    avecTitre: !id.startsWith('metier-'), reglagesOuverts: false, reglages: null,
    performance: null, alertes: null, alertesBis: null, taches: null, nouveautes: null,
    actualites: null, activite: null, metier: null,
    ...partiel,
  }
}

/** Le panneau des reglages de l'accueil, ouvert : le theme, les dispositions, les tuiles. */
export function panneauTuiles(partiel: Partial<PanneauTuilesVue> = {}): PanneauTuilesVue {
  return {
    theme: 'clair',
    themes: [{ code: 'clair', libelle: 'Clair' }, { code: 'sombre', libelle: 'Sombre' }],
    dispositions: [{ id: 'lateral', titre: 'Latéral', aide: 'A traiter a droite', actif: true }, { id: 'metiers', titre: 'Par métier', aide: 'un widget', actif: false }],
    tuiles: [{ id: 'alertes', libelle: 'A traiter', titre: null, actif: true }, { id: 'activite', libelle: 'Activite', titre: null, actif: false }],
    ecranParametres: 'parametres',
    ...partiel,
  }
}

export function vuePlan(partiel: Partial<VuePlanAccueil> = {}): VuePlanAccueil {
  return {
    menuReduit: false,
    menu: {
      favorisOuverts: false,
      favoris: [],
      moments: [
        {
          titre: 'DCA', teinte: 'rcs', signe: 'C', compte: 2, ouvert: true, actif: true, ecrans: [
            { code: 'CODE_COMPTES', libelle: 'Comptes annuels', detail: 'deposer les comptes de l\'exercice', actif: true, favori: false },
            { code: 'CODE_RELANCES', libelle: 'Relances comptes annuels', detail: 'DCA en retard', actif: false, favori: true },
          ],
        },
        { titre: 'Audiences', teinte: 'jud', signe: 'R', compte: 2, ouvert: false, actif: false, ecrans: [] },
      ],
      // Tous les ecrans, a plat, operations repliees comprises (la recherche du menu, la lettre des favoris).
      ecrans: [
        { operation: 'DCA', code: 'CODE_COMPTES', libelle: 'Comptes annuels', detail: 'deposer les comptes de l\'exercice', actif: true, favori: false },
        { operation: 'DCA', code: 'CODE_RELANCES', libelle: 'Relances comptes annuels', detail: 'DCA en retard', actif: false, favori: true },
        { operation: 'Audiences', code: 'CODE_ROLE', libelle: 'Rôle d\'audience', detail: 'preparer l\'audience', actif: false, favori: false },
        { operation: 'Audiences', code: 'CODE_RENVOIS', libelle: 'Renvois', detail: 'affaires renvoyees', actif: false, favori: false },
      ],
    },
    entete: {
      date: 'jeudi 19 novembre', utilisateur: 'Raphael',
      phrase: { horsDelaiConnu: true, horsDelai: 2, arrivees: 66, traites: '4 / 11' },
      panneauOuvert: false, panneau: null,
      profil: {
        ouvert: false, initiales: 'RV', titre: 'rvilain · Greffier (RCS) : changer de login',
        login: 'rvilain', comptes: [],
      },
    },
    chiffres: {
      deplie: null, arrivees: 66, detail1: '22 : DAS', titreDetail1: 'DAS', anneau1: 'var(--rig-anneau-piste)',
      cible2: 44, valeur2: '4 / 11', objectif2: 'obj. 9', alerte3: true, cible3: 30, valeur3: '2', objectif3: 'obj. 0',
    },
    proue: null,
    tuiles: [
      tuile('alertes', { colonne: 7, largeur: 6, hauteur: 3, rang: 2, alertes: {
        vide: false, afficherDetail: false,
        groupes: [{ categorie: 'Arrivees', repliee: false, charge: 66, lignes: [ligne('a1', 22, 'DAS a numeriser')] }],
      } }),
      tuile('performance', { colonne: 1, ligne: 4, largeur: 6, hauteur: 2, rang: 3, performance: [
        { libelle: 'Dossiers traites', valeur: '4 / 11', part: 36, statut: 'alerte', objectif: 82, objectifTexte: 'obj. 9', atteinte: 44 },
      ] }),
    ],
    signal: null,
    ...partiel,
  }
}
