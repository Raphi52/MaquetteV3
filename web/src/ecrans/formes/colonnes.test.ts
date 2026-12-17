// La largeur des colonnes d'un referentiel (colonnes.ts), sur les ecrans ou le defaut s'est vu : Banques d'expertises, Banques, Plan comptable.
import { describe, expect, it } from 'vitest'
import { largeurs } from './colonnes'

const px = (titres: string[], ligne: string[], cadre: number) => largeurs(titres, ligne.map((v) => [v]), cadre).map((p) => (parseFloat(p) * cadre) / 100)
const total = (t: number[]) => t.reduce((a, b) => a + b, 0)

const BANQUES = ['Code', 'Nom', 'Compte', 'Adresse', 'Complément', 'Code postal', 'Ville', 'Lettres-chèques', 'N° de la prochaine lettre-chèque',
  'Modèle de lettre-chèque', 'Lettres-chèques des clients', 'Lettres-chèques des fournisseurs']
const CIC = ['ESPECE', 'CIC LYONNAISE DE BANQUE', '51210000', 'CENTRE DES SERVICES FINANCIERS', 'N° DE COMPTE: 10468 2489 435378 002 00', '38900',
  'GRENOBLE CHEQUES', 'Non', '9468842', 'Banque Rhône-Alpes', 'Non', 'Oui']
const COMPTES = ['N° de compte', 'Libellé', 'Nature', 'Sens de saisie', 'Centralisable', 'Pointable', 'Compte de TVA', 'Report à nouveau', 'Accès limité', 'Actif', 'Bloc-notes']
const CAPITAL = ['10100000', 'Amortissements - immobilisations', 'Produits', 'Crédit', 'Non', 'Non', '44562000', 'Oui', 'Non', 'Oui', '—']

describe('la largeur des colonnes d\'un referentiel', () => {
  it('le nom passe en entier a cote de colonnes vides, et tout tient dans le cadre avec le menu de la ligne', () => {
    const l = px(['Code', 'Nom', 'Adresse', 'Complément', 'Par défaut'], ['CAT 406', 'Compte à terme 24491406', '—', '—', 'Non'], 1450)
    expect(l[1]).toBeGreaterThan(2.5 * l[2]!)
    expect(total(l)).toBeCloseTo(1410, -1)
  })

  // A 1 000 px, « 101000… » et « Ch… » se coupaient pendant que des colonnes « Non » gardaient la place de leur titre.
  it.each([1450, 950])('a %i px, un code, un compte, une nature passent en entier : les valeurs avant les titres', (cadre) => {
    const comptes = px(COMPTES, CAPITAL, cadre), banques = px(BANQUES, CIC, cadre)
    for (const [l, k, caracteres] of [[comptes, 0, 8], [comptes, 2, 8], [comptes, 6, 8], [banques, 0, 6], [banques, 2, 8], [banques, 8, 7]] as const) {
      expect(l[k]).toBeGreaterThan(caracteres * 6.8 + 20)
    }
    for (const l of [comptes, banques]) expect(total(l)).toBeLessThan(cadre - 35)
  })

  it('la place en trop va aux titres ; un texte sans fin ne prend pas tout', () => {
    expect(px(COMPTES, CAPITAL, 1450)[7]).toBeGreaterThan('Report à nouveau'.length * 6.5)
    expect(px(['Code', 'Nom', 'Ville'], ['A', 'x'.repeat(900), 'GRENOBLE'], 1450)[1]).toBeLessThan(1000)
  })
})
