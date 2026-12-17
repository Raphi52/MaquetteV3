import { afterEach, describe, expect, it, vi } from 'vitest'
import { cleanup, render } from '@testing-library/react'
import { ExtraitNational, repartir } from './ExtraitNational'
import type { VueKbis } from './ApercuKbis'

afterEach(() => { cleanup(); vi.restoreAllMocks() })

const ligne = (hauteur: number, garde = false) => ({ hauteur, garde })

describe('la coupe des pages', () => {
  it('une page quand tout tient, la suivante quand la ligne deborde', () => {
    expect(repartir([ligne(40), ligne(40)], 100, 100)).toEqual([0])
    expect(repartir([ligne(40), ligne(40), ligne(40)], 100, 100)).toEqual([0, 2])
    expect(repartir([], 100, 100)).toEqual([0])
  })

  it('la premiere page et les suivantes n\'ont pas la meme place', () => {
    expect(repartir([ligne(50), ligne(50), ligne(50), ligne(50)], 100, 50)).toEqual([0, 2, 3])
  })

  it('un titre part avec la ligne qui le suit, et une suite de titres avec la sienne', () => {
    expect(repartir([ligne(70), ligne(20, true), ligne(20)], 100, 100)).toEqual([0, 1])
    expect(repartir([ligne(50), ligne(20, true), ligne(20, true), ligne(20)], 100, 100)).toEqual([0, 1])
  })

  it('une ligne plus haute que la page ne tourne pas en rond : elle l\'occupe seule', () => {
    expect(repartir([ligne(300), ligne(10)], 100, 100)).toEqual([0, 1])
    expect(repartir([ligne(10), ligne(300), ligne(10)], 100, 100)).toEqual([0, 1, 2])
  })
})

const vue: VueKbis = {
  greffeLibelle: 'Greffe du Tribunal de Commerce du Banc', greffeAdresse: 'Place du Palais 38019 LE BANC', gestion: '2022B00001', fraicheur: '17 décembre 2026',
  sections: [
    { titre: 'IDENTIFICATION DE LA PERSONNE MORALE', lignes: [
      { titre: 'Dénomination ou raison sociale', libelle: 'ZEIT', genre: '', gras: true },
      { titre: '', libelle: 'Entreprise solidaire', genre: 'suite' },
    ] },
    { titre: 'GESTION', lignes: [
      { titre: '', libelle: 'Président', genre: 'seul', gras: true },
      { titre: 'Nom, prénoms', libelle: 'DELAUNAY Andréa', genre: '', retrait: true },
      { titre: '', libelle: '', genre: 'filet' },
      { titre: '', libelle: '', genre: 'saut' },
    ] },
  ],
  villeRcs: 'Le Banc', horodatage: '17/12/2026 - 10:00:00', numero: '2022B00001',
  national: { titre: 'EXTRAIT D\'IMMATRICULATION PRINCIPALE', sigle: 'R.C.S.', kbis: true },
}
const dessiner = (v: VueKbis, compter = vi.fn()) => ({ ...render(<ExtraitNational vue={v} national={v.national!} compter={compter} />), compter })

/** jsdom ne mesure rien : chaque ligne fait 300 px, l'en-tete 106 et la page 794 de large. */
function mesurer() {
  vi.spyOn(Element.prototype, 'getBoundingClientRect').mockImplementation(function (this: Element) {
    const hauteur = this.tagName === 'TR' ? 300 : this.matches('.rig-kbis__entete') ? 106 : 0
    return { width: 794, height: hauteur } as DOMRect
  })
}

describe('ExtraitNational', () => {
  it('une seule feuille quand tout tient : en-tete, titre, lignes, signature et pied', () => {
    const { container, compter } = dessiner(vue)
    expect(container.querySelectorAll('.rig-apercu__feuille--kbis')).toHaveLength(1)
    expect(container.querySelector('.rig-kbis-essai')).toBeNull()   // la mesure ne reste pas dans la page
    expect(container.querySelector('.rig-kbis__entete')!.textContent).toBe('Greffe du Tribunal de Commerce du BancPlace du Palais 38019 LE BANCN° de gestion 2022B00001')
    expect(container.querySelector('.rig-kbis__intitule')!.textContent).toBe("Extrait KbisEXTRAIT D'IMMATRICULATION PRINCIPALEà jour au 17 décembre 2026")
    expect(container.querySelector('.rig-kbis__bas')!.textContent).toBe("Le GreffierFIN DE L'EXTRAIT")
    expect([...container.querySelectorAll('.rig-kbis__pied > span')].map((e) => e.textContent)).toEqual(['R.C.S. Le Banc - 17/12/2026 - 10:00:00', 'page 1/1'])
    expect(compter).toHaveBeenLastCalledWith(1)
  })

  it('chaque genre de ligne a sa mise en page', () => {
    const { container } = dessiner(vue)
    const lues = [...container.querySelectorAll('tr')].map((tr) => [...tr.querySelectorAll('td')].map((td) => [td.className, td.colSpan, td.textContent]))
    expect(lues).toEqual([
      [['rig-kbis__section', 2, 'IDENTIFICATION DE LA PERSONNE MORALE']],
      [['rig-kbis__ligne-titre', 1, 'Dénomination ou raison sociale'], ['rig-kbis__gras', 1, 'ZEIT']],
      [['rig-kbis__ligne-titre', 1, ''], ['', 1, 'Entreprise solidaire']],
      [['rig-kbis__section', 2, 'GESTION']],
      [['rig-kbis__ligne-titre rig-kbis__gras', 2, 'Président']],
      [['rig-kbis__ligne-titre rig-kbis__retrait', 1, 'Nom, prénoms'], ['', 1, 'DELAUNAY Andréa']],
      [['', 2, '']], [['', 2, '']],
    ])
  })

  it('un extrait long passe sur plusieurs feuilles : en-tete et pied repetes, compte reel, aucune ligne perdue', () => {
    mesurer()
    const { container, compter } = dessiner(vue)
    const feuilles = [...container.querySelectorAll('.rig-apercu__feuille--kbis')]
    // 1123 px, moins l'en-tete : trois lignes de 300, puis la rubrique « GESTION » et sa qualite partent avec le nom.
    expect(feuilles.map((f) => [...f.querySelectorAll('td')].map((td) => td.textContent).filter(Boolean))).toEqual([
      ['IDENTIFICATION DE LA PERSONNE MORALE', 'Dénomination ou raison sociale', 'ZEIT', 'Entreprise solidaire'],
      ['GESTION', 'Président', 'Nom, prénoms', 'DELAUNAY Andréa'], [],
    ])
    expect(feuilles.map((f) => f.querySelector('.rig-kbis__pied > span:last-child')!.textContent)).toEqual(['page 1/3', 'page 2/3', 'page 3/3'])
    expect(feuilles.every((f) => f.querySelector('.rig-kbis__gestion')!.textContent === 'N° de gestion 2022B00001')).toBe(true)
    expect(feuilles.map((f) => [!!f.querySelector('.rig-kbis__intitule'), !!f.querySelector('.rig-kbis__bas')])).toEqual([[true, false], [false, false], [false, true]])
    expect(compter).toHaveBeenLastCalledWith(3)
  })

  it('un agent commercial ne porte pas la mention « Extrait Kbis »', () => {
    const { container } = dessiner({ ...vue, national: { ...vue.national!, kbis: false } })
    expect(container.querySelector('.rig-kbis__kbis')).toBeNull()
  })
})
