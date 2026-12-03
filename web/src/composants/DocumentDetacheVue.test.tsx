import { afterEach, describe, expect, it, vi } from 'vitest'
import { cleanup, fireEvent, render, screen } from '@testing-library/react'
import {
  DocumentDetacheVue, ajustementPdf, filtrerSommaire, zoomMoins, zoomPlus, type GroupeSommaireVue, type PieceDetacheeVue,
} from './DocumentDetacheVue'
import { morceaux } from '../test/morceaux'

afterEach(() => { cleanup(); vi.restoreAllMocks() })

/** La zone du document mesuree a cette taille (jsdom ne met rien en page : 0 x 0 sinon). */
const zoneDe = (width: number, height: number) =>
  vi.spyOn(HTMLElement.prototype, 'getBoundingClientRect').mockReturnValue({ width, height } as DOMRect)

// La piece et la decoupe en pages viennent de Pont/DocumentDetacheVue.cs
// (DocumentPartage.TextePage, une seule decoupe). Ici : l'apercu de la fenetre
// detachee et son objectif PROPRE (zoom), tenu par ce composant seul.
const piece: PieceDetacheeVue = {
  extension: 'PDF', pages: 2, date: '19/11/2026', libelle: 'Kbis a jour', aPdf: false, fichier: '',
  valeurs: [{ libelle: 'SIREN', valeur: '402 118 447' }, { libelle: 'Civilite', valeur: 'M.' }],
  feuilles: [{ numero: 1, texte: 'Kbis a jour\n\n(page 1)' }, { numero: 2, texte: '(page 2 - suite du document)' }],
}

describe('DocumentDetacheVue', () => {
  it('sans piece : le guide « Aucune piece ouverte », dans le theme sombre plein ecran', () => {
    const { container } = render(<DocumentDetacheVue piece={null} />)
    const fond = container.firstElementChild as HTMLElement
    expect(fond.getAttribute('data-rig-theme')).toBe('sombre')
    expect(fond.getAttribute('style')).toBe('background: var(--rig-fond); color: var(--rig-texte); height: 100vh; overflow: auto;')
    expect(screen.getByText('Aucune piece ouverte').className).toBe('rig-guide__titre')
    expect(container.querySelector('.rig-guide__source')!.textContent)
      .toBe("Cliquez une piece dans l'arbre de la fenetre principale.")
  })

  it('une piece : entete en morceaux Razor, feuilles, valeurs sur la 1re seulement, folios', () => {
    const { container } = render(<DocumentDetacheVue piece={piece} />)
    expect(morceaux(container.querySelector('.rig-apercu__entete .rig-kicker')))
      .toEqual(['PDF', ' · ', '2', ' page(s) · ', '19/11/2026'])
    expect(container.querySelector('.rig-apercu__titre')!.textContent).toBe('Kbis a jour')
    const feuilles = container.querySelectorAll('.rig-apercu__feuille')
    expect(feuilles).toHaveLength(2)
    expect(morceaux(feuilles[0]!.querySelector('dl.rig-apercu__saisie'))).toEqual(['<dt>', '<dd>', '<dt>', '<dd>'])
    expect(feuilles[1]!.querySelector('dl')).toBeNull()
    expect(feuilles[1]!.querySelector('.rig-apercu__feuille-texte')!.textContent).toBe('(page 2 - suite du document)')
    expect(morceaux(feuilles[1]!.querySelector('.rig-apercu__folio'))).toEqual(['2', ' / ', '2'])
  })

  it('l\'objectif : + et - par pas de 0,25 entre 0,5 et 4, applique aux pages, 100 % remet a 1', () => {
    const { container } = render(<DocumentDetacheVue piece={piece} />)
    const pages = container.querySelector('.rig-apercu__pages') as HTMLElement
    const taux = container.querySelector('.rig-zoom__taux')!
    expect(morceaux(taux)).toEqual(['100', ' %'])
    expect(pages.style.zoom).toBe('1')
    fireEvent.click(screen.getByText('+'))
    expect(taux.textContent).toBe('125 %')
    expect(pages.style.zoom).toBe('1.25')
    fireEvent.click(screen.getByText('−'))
    fireEvent.click(screen.getByText('−'))
    fireEvent.click(screen.getByText('−'))
    expect(taux.textContent).toBe('50 %')
    fireEvent.click(screen.getByText('100 %'))
    expect(pages.style.zoom).toBe('1')
    expect(zoomPlus(4)).toBe(4)
    expect(zoomMoins(0.5)).toBe(0.5)
    expect(zoomPlus(3.9)).toBe(4)
  })

  // La liste des pieces du dossier sur le cote (demande du 03/12/2026).
  const sommaire: GroupeSommaireVue[] = [
    { domaine: 'Dossier RCS', titre: '', pieces: [
      { cle: 0, libelle: 'Kbis a jour', icone: 'kbis', date: '03/12/2026', pages: 1 },
      { cle: 1, libelle: 'Statuts signes', icone: 'pdf', date: '12/03/2024', pages: 14 },
    ] },
    { domaine: 'Dossier RCS', titre: 'Pieces jointes', pieces: [
      { cle: 2, libelle: "Pièce d'identité du président", icone: 'image', date: '12/03/2024', pages: 1 },
    ] },
    { domaine: 'Judiciaire', titre: 'Jugements', pieces: [
      { cle: 3, libelle: 'Jugement de cloture', icone: 'pdf', date: '', pages: 0 },
    ] },
  ]

  it('sans liste (document recu du serveur) : le document seul, sans colonne des pieces', () => {
    const { container } = render(<DocumentDetacheVue piece={piece} sommaire={[]} choisir={() => {}} />)
    expect(container.querySelector('.rig-detache')).toBeNull()
    expect(container.querySelector('.rig-apercu--detache')).not.toBeNull()
  })

  it('la liste des pieces : par domaine puis rubrique, la piece ouverte marquee, un clic en ouvre une autre', () => {
    const choix: number[] = []
    const { container } = render(
      <DocumentDetacheVue piece={piece} sommaire={sommaire} courante={0} choisir={(cle) => choix.push(cle)} />)
    const liste = container.querySelector('aside.rig-detache__pieces')!
    expect(liste.getAttribute('aria-label')).toBe('Pieces du dossier')
    expect(liste.querySelector('.rig-detache__pieces-entete .rig-kicker')!.textContent).toBe('Pieces du dossier · 4')
    expect([...liste.querySelectorAll('.rig-detache__domaine')].map((d) => d.textContent)).toEqual(['Dossier RCS', 'Judiciaire'])
    expect([...liste.querySelectorAll('.rig-classeur__hors-titre')].map((t) => t.textContent))
      .toEqual(['Hors rubrique 2 pieces', 'Pieces jointes 1 piece', 'Jugements 1 piece'])
    const lignes = [...liste.querySelectorAll('button.rig-detache__piece')]
    expect(lignes.map((l) => l.querySelector('.rig-arbre__texte')!.textContent))
      .toEqual(['Kbis a jour', 'Statuts signes', "Pièce d'identité du président", 'Jugement de cloture'])
    expect(lignes[0]!.className).toContain('rig-arbre__ligne--actif')
    expect(lignes[0]!.getAttribute('aria-current')).toBe('true')
    expect(lignes[1]!.className).not.toContain('rig-arbre__ligne--actif')
    expect(lignes[1]!.querySelector('.rig-classeur__pages')!.textContent).toBe('14 p.')
    expect(lignes[3]!.querySelector('.rig-classeur__pages')).toBeNull()
    expect(lignes[3]!.querySelector('.rig-classeur__date')).toBeNull()
    // Le document reste a cote de la liste.
    expect(container.querySelector('.rig-detache__document .rig-apercu__titre')!.textContent).toBe('Kbis a jour')
    fireEvent.click(lignes[2]!)
    fireEvent.click(lignes[0]!) // la piece deja ouverte ne se rouvre pas
    expect(choix).toEqual([2])
  })

  it('le filtre : sans casse ni accents, une rubrique sans resultat disparait, la croix l\'efface', () => {
    const { container } = render(<DocumentDetacheVue piece={piece} sommaire={sommaire} courante={0} choisir={() => {}} />)
    const filtre = screen.getByLabelText('Filtrer les pieces') as HTMLInputElement
    fireEvent.change(filtre, { target: { value: 'introuvable' } })
    expect([...container.querySelectorAll('.rig-detache__piece')]).toHaveLength(0)
    expect(container.querySelector('.rig-classeur__vide')!.textContent).toBe('Aucune piece ne correspond.')
    fireEvent.change(filtre, { target: { value: 'pièce' } })
    expect([...container.querySelectorAll('.rig-detache__piece .rig-arbre__texte')].map((t) => t.textContent))
      .toEqual(["Pièce d'identité du président"])
    expect([...container.querySelectorAll('.rig-detache__domaine')].map((d) => d.textContent)).toEqual(['Dossier RCS'])
    fireEvent.click(screen.getByLabelText('Effacer le filtre'))
    expect(container.querySelectorAll('.rig-detache__piece')).toHaveLength(4)
    expect(filtrerSommaire(sommaire, '  ')).toBe(sommaire)
  })

  it('la liste se replie pour laisser toute la largeur au document, et revient', () => {
    const { container } = render(<DocumentDetacheVue piece={piece} sommaire={sommaire} courante={0} choisir={() => {}} />)
    fireEvent.click(screen.getByLabelText('Masquer la liste des pieces'))
    expect(container.querySelector('.rig-detache__pieces')).toBeNull()
    expect(container.querySelector('.rig-detache__document .rig-apercu--detache')).not.toBeNull()
    fireEvent.click(screen.getByLabelText('Afficher la liste des pieces'))
    expect(container.querySelectorAll('.rig-detache__piece')).toHaveLength(4)
  })

  it('un vrai PDF s\'ouvre en page entiere dans un cadre, sans feuilles ni objectif applique', () => {
    zoneDe(1600, 910) // fenetre agrandie : plus large qu'une page A4, ajustee a la hauteur
    const { container } = render(<DocumentDetacheVue piece={{ ...piece, aPdf: true, fichier: 'documents/kbis.pdf' }} />)
    const cadre = container.querySelector('.rig-apercu__pages--pdf iframe.rig-apercu__pdf')!
    expect(cadre.getAttribute('src')).toBe('documents/kbis.pdf#view=FitV')
    expect(cadre.getAttribute('title')).toBe('Kbis a jour')
    expect(container.querySelector('.rig-apercu__feuille')).toBeNull()
  })

  it('dans une fenetre etroite, le PDF s\'ajuste a la largeur pour ne pas couper le bord droit', () => {
    zoneDe(470, 715)
    const { container } = render(<DocumentDetacheVue piece={{ ...piece, aPdf: true, fichier: 'documents/kbis.pdf' }} />)
    expect(container.querySelector('iframe.rig-apercu__pdf')!.getAttribute('src')).toBe('documents/kbis.pdf#view=FitH')
  })

  it('ajustementPdf : la hauteur quand la zone est plus large qu\'une page A4, la largeur sinon', () => {
    expect(ajustementPdf(1600, 910)).toBe('FitV')
    expect(ajustementPdf(600, 800)).toBe('FitV') // 0,75 > 0,707
    expect(ajustementPdf(560, 800)).toBe('FitH') // 0,70 < 0,707
    expect(ajustementPdf(0, 0)).toBe('FitH')
  })
})
