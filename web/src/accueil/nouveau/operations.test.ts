import { describe, expect, it } from 'vitest'
import { nouvelAccueil } from '../../test/accueil'
import { boutonsDuDock, compte, etats, insecable, totalEnAttente } from './operations'

const vue = nouvelAccueil()

describe('les operations du dock', () => {
  it('un bouton par operation ; un domaine trop fourni tient en un, dont les lignes sont ses operations', () => {
    const boutons = boutonsDuDock(vue)
    expect(boutons.map((b) => [b.nom, b.lignes.length, b.morceaux.map((m) => m.nombre)])).toEqual([['DCA', 2, [12, 22]], ['Audiences', 1, []], ['Comptabilité', 8, []]])
    expect(boutons[2]!.lignes[2]).toMatchObject({ nom: 'Compta 3', detail: '1 écran', icone: { operation: 'Compta 3' }, ecrans: [{ nom: 'Écran comptable 3', ouvrir: { geste: 'ouvrir', valeur: 'CODE_C3' } }] })
    expect(boutons[2]!.lignes[2]).not.toHaveProperty('ouvrir')
  })

  it('une ligne est un ecran, ce qui y attend, et son etoile', () => {
    expect(boutonsDuDock(vue)[0]!.lignes.map((l) => [l.nom, l.detail, l.morceaux.length, l.favori, l.ouvrir])).toEqual([
      ['Comptes annuels', 'Le detail de Comptes annuels', 1, false, { geste: 'ouvrir', valeur: 'CODE_COMPTES' }],
      ['Relances comptes annuels', 'Le detail de Relances comptes annuels', 1, true, { geste: 'ouvrir', valeur: 'CODE_RELANCES' }],
    ])
  })

  // Plan-2e5c5f29, lot 1 : une entree a groupe (EntreeMenu.Groupe) porte son operation, renvoyee avec le code ; jumeau : l'entree ordinaire.
  it('une entree qui ouvre son ecran sur un groupe renvoie son operation avec le code', () => {
    const dca = vue.operations[0]!
    const avecGroupe = { ...vue, operations: [{ ...dca, ecrans: [...dca.ecrans, { code: 'CODE_INSTANCE', nom: 'Ordonnances présidentielles', detail: 'une à une',
                                                                                 favori: false, attentes: [], operation: 'DCA' }] }] }
    expect(boutonsDuDock(avecGroupe)[0]!.lignes.map((l) => l.ouvrir)).toEqual([
      { geste: 'ouvrir', valeur: 'CODE_COMPTES' }, { geste: 'ouvrir', valeur: 'CODE_RELANCES' },
      { geste: 'ouvrir', valeur: { code: 'CODE_INSTANCE', operation: 'DCA' } },
    ])
  })

  it('les etats, le plus pressant d\'abord ; un etat vide n\'est pas montre', () => {
    expect(etats(boutonsDuDock(vue)[0]!.morceaux)).toEqual([[2, 22], [1, 12]])
    expect([totalEnAttente(vue), compte(1, 'écran'), compte(2, 'écran')]).toEqual([101, '1 écran', '2 écrans'])
  })

  it('un nombre ne quitte pas son signe en fin de ligne', () => {
    expect(insecable('Réclamations > 15 jours : 4 / 11')).toBe('Réclamations\u00a0>\u00a015 jours\u00a0: 4\u00a0/\u00a011')
  })
})
