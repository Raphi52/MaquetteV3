import { afterEach, describe, expect, it, vi } from 'vitest'
import { cleanup, fireEvent, render, screen } from '@testing-library/react'
import {
  DocumentDetacheVue, ajustementPdf, derniereDate, domainesDuSommaire, filtrerSommaire, zoomMoins, zoomPlus,
  type GroupeSommaireVue, type PieceDetacheeVue,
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

  // La liste des pieces du dossier sur le cote (demande du 03/12/2026), rangee en
  // intercalaires comme le classeur de la fenetre principale (meme jour, avec sa capture).
  const sommaire: GroupeSommaireVue[] = [
    { domaine: 'Dossier RCS', titre: '', teinte: 0, pieces: [
      { cle: 0, libelle: 'Kbis a jour', icone: 'kbis', date: '03/12/2026', pages: 1 },
      { cle: 1, libelle: 'Statuts signes', icone: 'pdf', date: '12/03/2024', pages: 14 },
    ] },
    { domaine: 'Dossier RCS', titre: 'Pieces jointes', teinte: 1, pieces: [
      { cle: 2, libelle: "Pièce d'identité du président", icone: 'image', date: '12/03/2024', pages: 1 },
      { cle: 3, libelle: 'Certificat en matiere de difficultes', icone: 'certificat', date: '15/09/2026', pages: 1 },
    ] },
    { domaine: 'Dossier RCS', titre: "Depots d'actes", teinte: 2, pieces: [
      { cle: 4, libelle: 'Bail commercial', icone: 'bail', date: '12/03/2024', pages: 9 },
    ] },
    { domaine: 'Judiciaire', titre: 'Jugements', teinte: 6, pieces: [
      { cle: 5, libelle: 'Jugement de cloture', icone: 'pdf', date: '', pages: 0 },
    ] },
  ]

  const textes = (racine: ParentNode, selecteur: string) => [...racine.querySelectorAll(selecteur)].map((e) => e.textContent)
  const pieces = (racine: ParentNode) => textes(racine, '.rig-detache__piece .rig-arbre__texte')
  const tete = (titre: string) => screen.getByRole('button', { name: new RegExp('^' + titre) })

  it('sans liste (document recu du serveur) : le document seul, sans colonne des pieces', () => {
    const { container } = render(<DocumentDetacheVue piece={piece} sommaire={[]} choisir={() => {}} />)
    expect(container.querySelector('.rig-detache')).toBeNull()
    expect(container.querySelector('.rig-apercu--detache')).not.toBeNull()
  })

  it('les intercalaires : un onglet par domaine, la carte hors rubrique, une carte par rubrique a sa couleur', () => {
    const choix: number[] = []
    const { container } = render(
      <DocumentDetacheVue piece={piece} sommaire={sommaire} courante={0} choisir={(cle) => choix.push(cle)} />)
    const liste = container.querySelector('aside.rig-detache__pieces')!
    expect(liste.getAttribute('aria-label')).toBe('Pieces du dossier')
    expect(liste.querySelector('.rig-detache__pieces-entete .rig-kicker')!.textContent).toBe('Pieces du dossier · 6')
    // Les onglets : le domaine de la piece affichee est choisi, chacun compte ses pieces.
    const onglets = screen.getAllByRole('tab')
    expect(onglets.map((o) => o.textContent)).toEqual(['Dossier RCS 5', 'Judiciaire 1'])
    expect(onglets.map((o) => o.getAttribute('aria-selected'))).toEqual(['true', 'false'])
    expect(onglets[0]!.className).toContain('rig-classeur__domaine--on')
    // La carte hors rubrique, toujours ouverte ; puis les cartes, fermees, a la couleur du classeur.
    expect(textes(liste, '.rig-classeur__hors-titre')).toEqual(['Dossier RCS 2 pieces hors rubrique'])
    const cartes = [...liste.querySelectorAll<HTMLElement>('section.rig-classeur__carte')]
    expect(cartes.map((c) => c.getAttribute('aria-label'))).toEqual(['Pieces jointes', "Depots d'actes"])
    expect(cartes.map((c) => c.style.getPropertyValue('--g'))).toEqual(['var(--rig-groupe-1)', 'var(--rig-groupe-2)'])
    expect(textes(liste, '.rig-classeur__meta')).toEqual(['2 pieces · 15/09/2026', '1 piece · 12/03/2024'])
    expect(cartes.map((c) => c.querySelector('.rig-classeur__tete')!.getAttribute('aria-expanded'))).toEqual(['false', 'false'])
    expect(pieces(liste)).toEqual(['Kbis a jour', 'Statuts signes'])
    const lignes = [...liste.querySelectorAll('button.rig-detache__piece')]
    expect(lignes[0]!.className).toContain('rig-arbre__ligne--actif')
    expect(lignes[0]!.getAttribute('aria-current')).toBe('true')
    expect(lignes[1]!.className).not.toContain('rig-arbre__ligne--actif')
    expect(lignes[1]!.querySelector('.rig-classeur__pages')!.textContent).toBe('14 p.')
    // Le document reste a cote de la liste.
    expect(container.querySelector('.rig-detache__document .rig-apercu__titre')!.textContent).toBe('Kbis a jour')

    // Un clic sur une carte l'ouvre ; une autre ouverte la referme ; un second clic la ferme.
    fireEvent.click(tete('Pieces jointes'))
    expect(pieces(liste)).toEqual(['Kbis a jour', 'Statuts signes', "Pièce d'identité du président", 'Certificat en matiere de difficultes'])
    expect(cartes[0]!.className).toContain('rig-classeur__carte--ouverte')
    fireEvent.click(tete("Depots d'actes"))
    expect(pieces(liste)).toEqual(['Kbis a jour', 'Statuts signes', 'Bail commercial'])
    fireEvent.click(tete("Depots d'actes"))
    expect(pieces(liste)).toEqual(['Kbis a jour', 'Statuts signes'])

    // Un clic sur une piece l'ouvre dans cette fenetre ; la piece deja ouverte ne se rouvre pas.
    fireEvent.click(tete('Pieces jointes'))
    fireEvent.click(screen.getByTitle("Pièce d'identité du président"))
    fireEvent.click(screen.getByTitle('Kbis a jour'))
    expect(choix).toEqual([2])

    // L'autre onglet : ses cartes seulement ; une piece sans date ni page n'en montre pas.
    fireEvent.click(onglets[1]!)
    expect(screen.getAllByRole('tab').map((o) => o.getAttribute('aria-selected'))).toEqual(['false', 'true'])
    expect(liste.querySelector('.rig-classeur__hors')).toBeNull()
    expect([...liste.querySelectorAll('section.rig-classeur__carte')].map((c) => c.getAttribute('aria-label'))).toEqual(['Jugements'])
    expect(textes(liste, '.rig-classeur__meta')).toEqual(['1 piece'])
    fireEvent.click(tete('Jugements'))
    const jugement = liste.querySelector('button.rig-detache__piece')!
    expect(jugement.querySelector('.rig-arbre__texte')!.textContent).toBe('Jugement de cloture')
    expect(jugement.querySelector('.rig-classeur__pages')).toBeNull()
    expect(jugement.querySelector('.rig-classeur__date')).toBeNull()
  })

  it('la piece affichee choisit l\'onglet et ouvre sa carte, meme apres un choix a la main', () => {
    const { container, rerender } = render(<DocumentDetacheVue piece={piece} sommaire={sommaire} courante={5} choisir={() => {}} />)
    expect(screen.getAllByRole('tab').map((o) => o.getAttribute('aria-selected'))).toEqual(['false', 'true'])
    expect(pieces(container)).toEqual(['Jugement de cloture'])
    fireEvent.click(screen.getAllByRole('tab')[0]!)
    expect(pieces(container)).toEqual(['Kbis a jour', 'Statuts signes'])
    // Une autre piece est ouverte (depuis la fenetre principale ou cette liste) : la liste la suit.
    rerender(<DocumentDetacheVue piece={piece} sommaire={sommaire} courante={3} choisir={() => {}} />)
    expect(screen.getAllByRole('tab').map((o) => o.getAttribute('aria-selected'))).toEqual(['true', 'false'])
    expect(pieces(container)).toEqual(['Kbis a jour', 'Statuts signes', "Pièce d'identité du président", 'Certificat en matiere de difficultes'])
    expect(tete('Pieces jointes').className).toContain('rig-classeur__tete--chemin')
    expect(screen.getByTitle('Certificat en matiere de difficultes').getAttribute('aria-current')).toBe('true')
  })

  it('le filtre : sans casse ni accents, chaque carte qui garde une piece s\'ouvre, l\'onglet suit, la croix l\'efface', () => {
    const { container } = render(<DocumentDetacheVue piece={piece} sommaire={sommaire} courante={0} choisir={() => {}} />)
    const filtre = screen.getByLabelText('Filtrer les pieces') as HTMLInputElement
    fireEvent.change(filtre, { target: { value: 'introuvable' } })
    expect([...container.querySelectorAll('.rig-detache__piece')]).toHaveLength(0)
    expect(container.querySelector('.rig-classeur__vide')!.textContent).toBe('Aucune piece ne correspond.')
    expect(screen.getAllByRole('tab').map((o) => o.textContent)).toEqual(['Dossier RCS 0', 'Judiciaire 0'])
    fireEvent.change(filtre, { target: { value: 'pièce' } })
    expect(pieces(container)).toEqual(["Pièce d'identité du président"])
    expect(textes(container, 'section.rig-classeur__carte')).toHaveLength(1)
    expect(screen.getAllByRole('tab').map((o) => o.textContent)).toEqual(['Dossier RCS 1', 'Judiciaire 0'])
    // Rien dans l'onglet affiche : la liste passe a celui qui a des resultats.
    fireEvent.change(filtre, { target: { value: 'JUGEMENT' } })
    expect(screen.getAllByRole('tab').map((o) => o.getAttribute('aria-selected'))).toEqual(['false', 'true'])
    expect(pieces(container)).toEqual(['Jugement de cloture'])
    fireEvent.click(screen.getByLabelText('Effacer le filtre'))
    expect(pieces(container)).toEqual(['Kbis a jour', 'Statuts signes'])
    expect(filtrerSommaire(sommaire, '  ')).toBe(sommaire)
  })

  it('derniereDate : la piece la plus recente du groupe, vide sans date', () => {
    expect(derniereDate(sommaire[1]!.pieces)).toBe('15/09/2026')
    expect(derniereDate([...sommaire[0]!.pieces].reverse())).toBe('03/12/2026')
    expect(derniereDate(sommaire[3]!.pieces)).toBe('')
    expect(domainesDuSommaire(sommaire)).toEqual(['Dossier RCS', 'Judiciaire'])
  })

  it('la liste se replie pour laisser toute la largeur au document, et revient', () => {
    const { container } = render(<DocumentDetacheVue piece={piece} sommaire={sommaire} courante={0} choisir={() => {}} />)
    fireEvent.click(screen.getByLabelText('Masquer la liste des pieces'))
    expect(container.querySelector('.rig-detache__pieces')).toBeNull()
    expect(container.querySelector('.rig-detache__document .rig-apercu--detache')).not.toBeNull()
    fireEvent.click(screen.getByLabelText('Afficher la liste des pieces'))
    expect(pieces(container)).toEqual(['Kbis a jour', 'Statuts signes'])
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
