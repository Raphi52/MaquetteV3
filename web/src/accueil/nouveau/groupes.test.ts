import { describe, expect, it } from 'vitest'
import { nouvelAccueil } from '../../test/accueil'
import { boutonAllume, boutonsOperations, CARTES_AU_PLUS, cartesDe, colonnes, etats, groupeDe, onglets, retourDe, totalEnAttente, voisin } from './groupes'

const vue = nouvelAccueil()
const noms = (demande: string) => groupeDe(vue, demande).cartes.map((c) => c.nom)

describe('les groupes du nouvel accueil', () => {
  it('au repos, une carte par famille qui attend, avec son nombre ; elle mene a ses types', () => {
    const { cartes, groupe, pages } = groupeDe(vue, '')
    expect([groupe, pages, totalEnAttente(vue)]).toEqual(['', 1, 101])
    expect(cartes.map((c) => [c.nom, c.nombre, c.action])).toEqual([
      ['Arrivées', 66, { groupe: 'fam:arrivees' }], ['DCA', 34, { groupe: 'fam:dca' }], ['Corrections', 1, { groupe: 'fam:corrections' }],
    ])
  })

  it('une famille montre ses types et leur part ; un type ouvre son ecran', () => {
    const { titre, detail, cartes } = groupeDe(vue, 'fam:dca')
    expect([titre, detail]).toEqual(['DCA', '34 dossiers'])
    expect(cartes.map((c) => [c.nom, c.detail, c.action])).toEqual([
      ['Régularisations', '65 % des DCA', { geste: 'alerte', valeur: 'alerte-59' }], ['Comptes à déposer', '35 % des DCA', { geste: 'alerte', valeur: 'alerte-36' }],
    ])
    expect(groupeDe(vue, 'fam:corrections')).toMatchObject({ detail: '1 dossier', cartes: [{ detail: '100 % des corrections' }] })
  })

  it('une operation montre ses ecrans, ce qui attend dedans et leur etoile', () => {
    const { detail, cartes } = groupeDe(vue, 'op:DCA')
    expect(detail).toBe('2 écrans, 34 en attente')
    expect(cartes.map((c) => [c.code, c.nombre, c.favori, c.action])).toEqual([
      ['CODE_COMPTES', 12, false, { geste: 'ouvrir', valeur: 'CODE_COMPTES' }], ['CODE_RELANCES', 22, true, { geste: 'ouvrir', valeur: 'CODE_RELANCES' }],
    ])
    expect(groupeDe(vue, 'op:Audiences').cartes[0]).not.toHaveProperty('nombre')
  })

  it('un domaine trop fourni tient en un bouton, qui montre ses operations ; le retour y ramene', () => {
    expect(boutonsOperations(vue).map((b) => b.groupe)).toEqual(['op:DCA', 'op:Audiences', 'dom:compta'])
    expect(boutonsOperations(vue).map((b) => b.morceaux.map((m) => m.nombre))).toEqual([[12, 22], [], []])
    expect(cartesDe(vue, 'dom:compta')).toHaveLength(8)
    expect(groupeDe(vue, 'dom:compta')).toMatchObject({ titre: 'Comptabilité', detail: '8 opérations', pages: 1 })
    expect(groupeDe(vue, 'dom:compta').cartes[2]).toMatchObject({ nom: 'Compta 3', detail: '1 écran', action: { groupe: 'op:Compta 3' } })
    expect([boutonAllume(vue, 'op:Compta 3'), boutonAllume(vue, 'op:DCA'), boutonAllume(vue, 'taches#2')]).toEqual(['dom:compta', 'op:DCA', 'taches'])
    expect([retourDe(vue, 'op:Compta 3'), retourDe(vue, 'op:DCA'), retourDe(vue, 'fam:dca')]).toEqual(['dom:compta', '', ''])
  })

  it('huit cartes au plus : le reste est a la page suivante', () => {
    expect(groupeDe(vue, 'taches')).toMatchObject({ page: 1, pages: 2 })
    expect(noms('taches')).toHaveLength(CARTES_AU_PLUS)
    expect(noms('taches#2')).toEqual(['Tâche 9'])
    expect(groupeDe(vue, 'taches#7').page).toBe(2)
  })

  it('les fleches tournent les pages, puis passent au groupe voisin du meme rang, en boucle', () => {
    expect(voisin(vue, 'taches', 1)).toBe('taches#2')
    expect(voisin(vue, 'taches#2', 1)).toBe('favoris')
    expect(voisin(vue, 'favoris', -1)).toBe('taches#2')
    expect(voisin(vue, 'fam:corrections', 1)).toBe('fam:arrivees')
    expect(voisin(vue, '', 1)).toBe('op:DCA')
    expect(voisin(vue, '', -1)).toBe('dom:compta')
    expect(voisin(vue, 'op:Compta 8', 1)).toBe('op:Compta 1')
  })

  it('les fleches repassent par tous les groupes et reviennent au depart', () => {
    for (const depart of ['', 'fam:dca', 'op:Compta 1', 'taches']) {
      const vus = [depart]
      for (let g = voisin(vue, depart, 1); g !== depart && vus.length < 40; g = voisin(vue, g, 1)) vus.push(g)
      expect(vus.length).toBeLessThan(40)
      for (const g of vus) expect(voisin(vue, voisin(vue, g, 1), -1)).toBe(g)
    }
  })

  it('les favoris n\'ont d\'onglet que s\'il y en a, l\'equipe que pour qui la voit', () => {
    expect(onglets(vue).map((o) => o.nom)).toEqual(['Mes tâches', 'Favoris', 'Équipe', 'Actualités', 'Performance'])
    expect(onglets(nouvelAccueil({ favoris: [], equipe: null })).map((o) => o.nom)).toEqual(['Mes tâches', 'Actualités', 'Performance'])
  })

  it('un groupe qui a disparu (famille traitee, dernier favori retire) rend les familles', () => {
    expect(groupeDe(nouvelAccueil({ favoris: [] }), 'favoris').groupe).toBe('')
    expect(groupeDe(nouvelAccueil({ familles: vue.familles.slice(0, 1) }), 'fam:dca')).toMatchObject({ groupe: '', cartes: [{ nom: 'Arrivées' }] })
  })

  it('les etats, le plus pressant d\'abord ; un etat vide n\'est pas montre', () => {
    expect(etats(groupeDe(vue, '').cartes[1]!.morceaux)).toEqual([[2, 22], [1, 12]])
  })

  it('des rangees pleines : jamais plus de deux rangees', () => {
    for (let n = 1; n <= CARTES_AU_PLUS; n++) expect(Math.ceil(n / colonnes(n))).toBeLessThanOrEqual(2)
    expect([1, 2, 3, 4, 5, 6, 7, 8].map(colonnes)).toEqual([1, 2, 3, 4, 3, 3, 4, 4])
  })
})
