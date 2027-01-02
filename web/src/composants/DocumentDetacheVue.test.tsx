import { afterEach, describe, expect, it, vi } from 'vitest'
import { cleanup, fireEvent, render, screen } from '@testing-library/react'
import {
  DocumentDetacheVue, ajustementPdf, derniereDate, domainesDuSommaire, filtrerSommaire,
  type GroupeSommaireVue, type PieceDetacheeVue,
} from './DocumentDetacheVue'
import { morceaux } from '../test/morceaux'

afterEach(() => { cleanup(); vi.restoreAllMocks() })

/** La zone du document mesuree a cette taille (jsdom ne met rien en page : 0 x 0 sinon). */
const zoneDe = (width: number, height: number) =>
  vi.spyOn(HTMLElement.prototype, 'getBoundingClientRect').mockReturnValue({ width, height } as DOMRect)

// La piece et la decoupe en pages viennent de Pont/DocumentDetacheVue.cs
// (DocumentPartage.TextePage, une seule decoupe). Ici : l'apercu de la fenetre
// detachee, sans boutons de zoom dans l'entete.
const piece: PieceDetacheeVue = {
  extension: 'PDF', pages: 2, date: '19/11/2026', libelle: 'Kbis a jour', aPdf: false, fichier: '',
  valeurs: [{ libelle: 'SIREN', valeur: '402 118 447' }, { libelle: 'Civilité', valeur: 'M.' }],
  feuilles: [{ numero: 1, texte: 'Kbis a jour\n\n(page 1)' }, { numero: 2, texte: '(page 2 - suite du document)' }],
}

describe('DocumentDetacheVue', () => {
  it('sans pièce : le guide « Aucune pièce ouverte » dans son panneau plein écran', () => {
    const { container } = render(<DocumentDetacheVue piece={null} />)
    const fond = container.firstElementChild as HTMLElement
    expect(fond.classList.contains('rig-document-detache')).toBe(true)
    expect(fond.querySelector('.rig-guide__entete.rig-panneau')).not.toBeNull()
    expect(document.documentElement.dataset.rigPanneaux).toBe('theme')
    expect(screen.getByText('Aucune pièce ouverte').className).toBe('rig-guide__titre')
    expect(container.querySelector('.rig-guide__source')!.textContent)
      .toBe("Cliquez une pièce dans l'arbre de la fenêtre principale.")
  })

  it('une pièce du greffe sans fichier : elle le dit, aucune feuille a sa place', () => {
    const { container } = render(<DocumentDetacheVue piece={{ ...piece, pages: 0, feuilles: [], valeurs: [],
      document: { etat: 'absent', titre: 'Document conservé dans VidiGED', texte: 'Il s\'ouvre dans RIG v2.', bouton: null } }} />)
    expect(container.querySelector('.rig-apercu__entete .rig-kicker')!.textContent).toBe('PDF · 19/11/2026')
    expect(container.querySelector('.rig-vged__avis--absent')!.textContent).toBe('Document conservé dans VidiGEDIl s\'ouvre dans RIG v2.')
    expect(container.querySelector('.rig-apercu__feuille, iframe')).toBeNull()
  })

  it('une pièce : entête en morceaux Razor, feuilles, valeurs sur la 1re seulement, folios', () => {
    const { container } = render(<DocumentDetacheVue piece={piece} />)
    expect(morceaux(container.querySelector('.rig-apercu__entete .rig-kicker')))
      .toEqual(['<img>', 'PDF', ' · ', '2', ' page(s)', ' · ', '19/11/2026'])
    expect(container.querySelector('.rig-apercu__titre')!.textContent).toBe('Kbis a jour')
    const feuilles = container.querySelectorAll('.rig-apercu__feuille')
    expect(feuilles).toHaveLength(2)
    expect(morceaux(feuilles[0]!.querySelector('dl.rig-apercu__saisie'))).toEqual(['<dt>', '<dd>', '<dt>', '<dd>'])
    expect(feuilles[1]!.querySelector('dl')).toBeNull()
    expect(feuilles[1]!.querySelector('.rig-apercu__feuille-texte')!.textContent).toBe('(page 2 - suite du document)')
    expect(morceaux(feuilles[1]!.querySelector('.rig-apercu__folio'))).toEqual(['2', ' / ', '2'])
  })

  it('garde le papier, les valeurs, le texte et le défilement hors des panneaux à chaque changement', () => {
    const { container, rerender } = render(<DocumentDetacheVue piece={piece} theme="porcelaine" />)
    const pages = container.querySelector<HTMLElement>('.rig-apercu__pages')!
    const contenu = pages.innerHTML
    pages.scrollTop = 137
    for (const theme of ['porcelaine', 'abysses']) {
      for (const panneaux of ['theme', 'verre', 'clair', 'sombre'] as const) {
        rerender(<DocumentDetacheVue piece={piece} theme={theme} panneaux={panneaux} />)
        expect(document.documentElement.dataset.rigPanneaux).toBe(panneaux)
        expect(container.querySelector('.rig-apercu__pages')).toBe(pages)
        expect(pages.closest('.rig-panneau')).toBeNull()
        expect(pages.dataset.rigTheme).toBe('sombre')
        expect(pages.scrollTop).toBe(137)
        expect(pages.innerHTML).toBe(contenu)
      }
    }
  })

  it('aucun bouton de zoom dans l\'entête de la vue document (demande du 06/12/2026)', () => {
    const { container, rerender } = render(<DocumentDetacheVue piece={piece} />)
    expect(container.querySelector('.rig-zoom')).toBeNull()
    expect(container.querySelector('.rig-zoom__taux')).toBeNull()
    expect(container.querySelector('.rig-apercu__actions')).toBeNull()
    expect(screen.queryByRole('button', { name: 'Réduire le document' })).toBeNull()
    expect(screen.queryByRole('button', { name: 'Agrandir le document' })).toBeNull()
    expect(screen.queryByRole('button', { name: '100 %' })).toBeNull()
    expect((container.querySelector('.rig-apercu__pages') as HTMLElement).style.zoom).toBe('')
    zoneDe(1600, 910)
    rerender(<DocumentDetacheVue piece={{ ...piece, aPdf: true, fichier: 'documents/kbis.pdf' }} />)
    expect(container.querySelector('.rig-zoom')).toBeNull()
    expect(container.querySelector('.rig-apercu__actions')).toBeNull()
  })

  // La liste des pieces du dossier sur le cote (demande du 03/12/2026), rangee en
  // intercalaires comme le classeur de la fenetre principale (meme jour, avec sa capture).
  const sommaire: GroupeSommaireVue[] = [
    { domaine: 'Dossier RCS', titre: '', teinte: 0, pieces: [
      { cle: 0, libelle: 'Kbis a jour', icone: 'kbis', date: '03/12/2026', pages: 1 },
      { cle: 1, libelle: 'Statuts signes', icone: 'pdf', date: '12/03/2024', pages: 14 },
    ] },
    { domaine: 'Dossier RCS', titre: 'Pièces jointes', teinte: 1, pieces: [
      { cle: 2, libelle: "Pièce d'identité du président", icone: 'image', date: '12/03/2024', pages: 1 },
      { cle: 3, libelle: 'Certificat en matière de difficultes', icone: 'certificat', date: '15/09/2026', pages: 1 },
    ] },
    { domaine: 'Dossier RCS', titre: "Dépôts d'actes", teinte: 2, pieces: [
      { cle: 4, libelle: 'Bail commercial', icone: 'bail', date: '12/03/2024', pages: 9 },
    ] },
    { domaine: 'Judiciaire', titre: 'Jugements', teinte: 6, pieces: [
      { cle: 5, libelle: 'Jugement de clôture', icone: 'pdf', date: '', pages: 0 },
    ] },
  ]

  const textes = (racine: ParentNode, selecteur: string) => [...racine.querySelectorAll(selecteur)].map((e) => e.textContent)
  const pieces = (racine: ParentNode) => textes(racine, '.rig-detache__piece .rig-arbre__texte')
  const tete = (titre: string) => screen.getByRole('button', { name: new RegExp('^' + titre) })

  it('change les panneaux en direct sans perdre la recherche, la rubrique ou le cadre PDF', () => {
    zoneDe(720, 880)
    const props = { piece: { ...piece, aPdf: true, fichier: 'documents/kbis.pdf' }, sommaire, courante: 0, choisir: vi.fn() }
    const { container, rerender } = render(<DocumentDetacheVue {...props} theme="abysses" panneaux="verre" />)
    const pdf = container.querySelector('iframe')!
    const filtre = screen.getByLabelText('Filtrer les pièces') as HTMLInputElement
    fireEvent.change(filtre, { target: { value: 'identité' } })
    expect(document.documentElement.dataset.rigPanneaux).toBe('verre')
    rerender(<DocumentDetacheVue {...props} theme="abysses" panneaux="clair" />)
    expect(document.documentElement.dataset.rigPanneaux).toBe('clair')
    expect(document.documentElement.dataset.rigTheme).toBe('abysses')
    expect(screen.getByLabelText('Filtrer les pièces')).toBe(filtre)
    expect(filtre.value).toBe('identité')
    expect(container.querySelector('.rig-detache__pieces.rig-panneau .rig-int__onglet')).not.toBeNull()
    expect(container.querySelector('.rig-apercu__entete.rig-panneau')).not.toBeNull()
    expect(container.querySelector('iframe')).toBe(pdf)
    expect(pdf.closest('.rig-panneau')).toBeNull()
  })

  it('sans liste (document reçu du serveur) : le document seul, sans colonne des pièces', () => {
    const { container } = render(<DocumentDetacheVue piece={piece} sommaire={[]} choisir={() => {}} />)
    expect(container.querySelector('.rig-detache')).toBeNull()
    expect(container.querySelector('.rig-apercu--detache')).not.toBeNull()
  })

  // Les rubriques (sections a filet de couleur), sans les pieces hors rubrique.
  const intercalaires = (racine: ParentNode) =>
    [...racine.querySelectorAll<HTMLElement>('section.rig-int:not(.rig-int--hors)')]
  const barre = (racine: ParentNode) => racine.querySelector('.rig-int-barre > span')!.textContent

  it('les intercalaires : un onglet par domaine, les pièces hors rubrique, un intercalaire par rubrique a sa couleur', () => {
    const choix: number[] = []
    const { container } = render(
      <DocumentDetacheVue piece={piece} sommaire={sommaire} courante={0} choisir={(cle) => choix.push(cle)} />)
    const liste = container.querySelector('aside.rig-detache__pieces')!
    expect(liste.getAttribute('aria-label')).toBe('Pièces du dossier')
    expect(liste.querySelector('.rig-detache__pieces-entete .rig-kicker')!.textContent).toBe('Pièces du dossier · 6')
    // Les onglets : le domaine de la piece affichee est choisi, chacun compte ses pieces.
    const onglets = screen.getAllByRole('tab')
    expect(onglets.map((o) => o.textContent)).toEqual(['Dossier RCS 5', 'Judiciaire 1'])
    expect(onglets.map((o) => o.getAttribute('aria-selected'))).toEqual(['true', 'false'])
    expect(onglets[0]!.className).toContain('rig-int-domaine--on')
    // Les pieces hors rubrique, toujours ouvertes : leur nombre en pastille dans l'onglet, pas une ligne dessous.
    const hors = liste.querySelector('section.rig-int--hors')!
    expect(hors.getAttribute('aria-label')).toBe('Dossier RCS hors rubrique')
    expect(morceaux(hors.querySelector('.rig-int__tete'))).toEqual(['<span>', '<span>'])
    expect([...hors.querySelector('.rig-int__onglet')!.children].map((e) => e.classList[0]))
      .toEqual(['rig-piece', 'rig-arbre__texte', 'rig-int__n'])
    expect(hors.querySelector('.rig-int__onglet .rig-arbre__texte')!.textContent).toBe('Dossier RCS')
    expect(hors.querySelector('.rig-int__n')!.textContent).toBe('2')
    expect(hors.querySelector('.rig-int__n')!.getAttribute('title')).toBe('2 pièces')
    expect(hors.querySelector('.rig-int__date')!.textContent).toBe('hors rubrique')
    // Puis les rubriques, fermees, a la couleur du classeur : nom et pastille dans l'onglet, date a droite.
    const cartes = intercalaires(liste)
    expect(cartes.map((c) => c.getAttribute('aria-label'))).toEqual(['Pièces jointes', "Dépôts d'actes"])
    expect(cartes.map((c) => c.style.getPropertyValue('--g'))).toEqual(['var(--rig-groupe-1)', 'var(--rig-groupe-2)'])
    expect([...cartes[0]!.querySelector('.rig-int__onglet')!.children].map((e) => e.classList[0]))
      .toEqual(['rig-piece', 'rig-arbre__texte', 'rig-int__n', 'rig-arbre__chevron'])
    expect(textes(liste, 'button.rig-int__tete .rig-int__n')).toEqual(['2', '1'])
    expect(textes(liste, 'button.rig-int__tete .rig-int__date')).toEqual(['15/09/2026', '12/03/2024'])
    expect(cartes.map((c) => c.querySelector('.rig-int__tete')!.getAttribute('aria-expanded'))).toEqual(['false', 'false'])
    expect(barre(liste)).toBe('2 rubriques · 0 ouverte')
    expect(pieces(liste)).toEqual(['Kbis a jour', 'Statuts signes'])
    const lignes = [...liste.querySelectorAll('button.rig-detache__piece')]
    expect(lignes[0]!.className).toContain('rig-arbre__ligne--actif')
    expect(lignes[0]!.getAttribute('aria-current')).toBe('true')
    expect(lignes[1]!.className).not.toContain('rig-arbre__ligne--actif')
    expect(lignes[1]!.querySelector('.rig-classeur__pages')!.textContent).toBe('14 p.')
    // Le document reste a cote de la liste.
    expect(container.querySelector('.rig-detache__document .rig-apercu__titre')!.textContent).toBe('Kbis a jour')

    // Plusieurs rubriques ouvertes a la fois : un clic ouvre la sienne sans fermer les
    // autres, un second clic la ferme.
    fireEvent.click(tete('Pièces jointes'))
    expect(pieces(liste)).toEqual(['Kbis a jour', 'Statuts signes', "Pièce d'identité du président", 'Certificat en matière de difficultes'])
    expect(cartes[0]!.querySelector('.rig-int__tete')!.getAttribute('aria-expanded')).toBe('true')
    fireEvent.click(tete("Dépôts d'actes"))
    expect(pieces(liste)).toEqual(['Kbis a jour', 'Statuts signes', "Pièce d'identité du président",
      'Certificat en matière de difficultes', 'Bail commercial'])
    expect(barre(liste)).toBe('2 rubriques · 2 ouvertes')
    fireEvent.click(tete("Dépôts d'actes"))
    expect(pieces(liste)).toEqual(['Kbis a jour', 'Statuts signes', "Pièce d'identité du président", 'Certificat en matière de difficultes'])
    expect(barre(liste)).toBe('2 rubriques · 1 ouverte')
    // « Tout fermer », puis « Tout ouvrir » ; chacun est grise quand il n'a rien a faire.
    fireEvent.click(screen.getByText('Tout fermer'))
    expect(pieces(liste)).toEqual(['Kbis a jour', 'Statuts signes'])
    expect((screen.getByText('Tout fermer') as HTMLButtonElement).disabled).toBe(true)
    fireEvent.click(screen.getByText('Tout ouvrir'))
    expect(pieces(liste)).toEqual(['Kbis a jour', 'Statuts signes', "Pièce d'identité du président",
      'Certificat en matière de difficultes', 'Bail commercial'])
    expect((screen.getByText('Tout ouvrir') as HTMLButtonElement).disabled).toBe(true)
    expect((screen.getByText('Tout fermer') as HTMLButtonElement).disabled).toBe(false)

    // Un clic sur une piece l'ouvre dans cette fenetre ; la piece deja ouverte ne se rouvre pas.
    fireEvent.click(screen.getByTitle("Pièce d'identité du président"))
    fireEvent.click(screen.getByTitle('Kbis a jour'))
    expect(choix).toEqual([2])

    // L'autre onglet : ses rubriques seulement ; une piece sans date ni page n'en montre pas.
    fireEvent.click(onglets[1]!)
    expect(screen.getAllByRole('tab').map((o) => o.getAttribute('aria-selected'))).toEqual(['false', 'true'])
    expect(liste.querySelector('.rig-int--hors')).toBeNull()
    expect(intercalaires(liste).map((c) => c.getAttribute('aria-label'))).toEqual(['Jugements'])
    expect(textes(liste, 'button.rig-int__tete .rig-int__n')).toEqual(['1'])
    expect(liste.querySelector('button.rig-int__tete .rig-int__date')).toBeNull()
    expect(barre(liste)).toBe('1 rubrique · 0 ouverte')
    fireEvent.click(tete('Jugements'))
    const jugement = liste.querySelector('button.rig-detache__piece')!
    expect(jugement.querySelector('.rig-arbre__texte')!.textContent).toBe('Jugement de clôture')
    expect(jugement.querySelector('.rig-classeur__pages')).toBeNull()
    expect(jugement.querySelector('.rig-classeur__date')).toBeNull()
  })

  it('la pièce affichée choisit l\'onglet et ouvre sa rubrique, sans refermer celles déjà ouvertes', () => {
    const { container, rerender } = render(<DocumentDetacheVue piece={piece} sommaire={sommaire} courante={5} choisir={() => {}} />)
    expect(screen.getAllByRole('tab').map((o) => o.getAttribute('aria-selected'))).toEqual(['false', 'true'])
    expect(pieces(container)).toEqual(['Jugement de clôture'])
    fireEvent.click(screen.getAllByRole('tab')[0]!)
    expect(pieces(container)).toEqual(['Kbis a jour', 'Statuts signes'])
    fireEvent.click(tete("Dépôts d'actes"))
    // Une autre piece est ouverte (depuis la fenetre principale ou cette liste) : la liste la suit,
    // et la rubrique ouverte a la main le reste.
    rerender(<DocumentDetacheVue piece={piece} sommaire={sommaire} courante={3} choisir={() => {}} />)
    expect(screen.getAllByRole('tab').map((o) => o.getAttribute('aria-selected'))).toEqual(['true', 'false'])
    expect(pieces(container)).toEqual(['Kbis a jour', 'Statuts signes', "Pièce d'identité du président",
      'Certificat en matière de difficultes', 'Bail commercial'])
    expect(tete('Pièces jointes').getAttribute('aria-expanded')).toBe('true')
    expect(screen.getByTitle('Certificat en matière de difficultes').getAttribute('aria-current')).toBe('true')
  })

  it('le filtre : sans casse ni accents, chaque rubrique qui garde une pièce s\'ouvre, l\'onglet suit, la croix l\'efface', () => {
    const { container } = render(<DocumentDetacheVue piece={piece} sommaire={sommaire} courante={0} choisir={() => {}} />)
    const filtre = screen.getByLabelText('Filtrer les pièces') as HTMLInputElement
    fireEvent.change(filtre, { target: { value: 'introuvable' } })
    expect([...container.querySelectorAll('.rig-detache__piece')]).toHaveLength(0)
    expect(container.querySelector('.rig-classeur__vide')!.textContent).toBe('Aucune pièce ne correspond.')
    expect(screen.getAllByRole('tab').map((o) => o.textContent)).toEqual(['Dossier RCS 0', 'Judiciaire 0'])
    fireEvent.change(filtre, { target: { value: 'pièce' } })
    expect(pieces(container)).toEqual(["Pièce d'identité du président"])
    expect(intercalaires(container)).toHaveLength(1)
    expect(barre(container)).toBe('1 rubrique · 1 ouverte')
    expect((screen.getByText('Tout ouvrir') as HTMLButtonElement).disabled).toBe(true)
    expect((screen.getByText('Tout fermer') as HTMLButtonElement).disabled).toBe(true)
    expect(screen.getAllByRole('tab').map((o) => o.textContent)).toEqual(['Dossier RCS 1', 'Judiciaire 0'])
    // Rien dans l'onglet affiche : la liste passe a celui qui a des resultats.
    fireEvent.change(filtre, { target: { value: 'JUGEMENT' } })
    expect(screen.getAllByRole('tab').map((o) => o.getAttribute('aria-selected'))).toEqual(['false', 'true'])
    expect(pieces(container)).toEqual(['Jugement de clôture'])
    fireEvent.click(screen.getByLabelText('Effacer le filtre'))
    expect(pieces(container)).toEqual(['Kbis a jour', 'Statuts signes'])
    expect(filtrerSommaire(sommaire, '  ')).toBe(sommaire)
  })

  it('derniereDate : la pièce la plus recente du groupe, vide sans date', () => {
    expect(derniereDate(sommaire[1]!.pieces)).toBe('15/09/2026')
    expect(derniereDate([...sommaire[0]!.pieces].reverse())).toBe('03/12/2026')
    expect(derniereDate(sommaire[3]!.pieces)).toBe('')
    expect(domainesDuSommaire(sommaire)).toEqual(['Dossier RCS', 'Judiciaire'])
  })

  it('la liste se replie pour laisser toute la largeur au document, et revient', () => {
    const { container } = render(<DocumentDetacheVue piece={piece} sommaire={sommaire} courante={0} choisir={() => {}} />)
    fireEvent.click(screen.getByLabelText('Masquer la liste des pièces'))
    expect(container.querySelector('.rig-detache__pieces')).toBeNull()
    expect(container.querySelector('.rig-detache__document .rig-apercu--detache')).not.toBeNull()
    fireEvent.click(screen.getByLabelText('Afficher la liste des pièces'))
    expect(pieces(container)).toEqual(['Kbis a jour', 'Statuts signes'])
  })

  it('un vrai PDF s\'ouvre en page entière dans un cadre, sans feuilles ni objectif applique', () => {
    zoneDe(1600, 910) // fenetre agrandie : plus large qu'une page A4, ajustee a la hauteur
    const { container } = render(<DocumentDetacheVue piece={{ ...piece, aPdf: true, fichier: 'documents/kbis.pdf' }} />)
    const cadre = container.querySelector('.rig-apercu__pages--pdf iframe.rig-apercu__pdf')!
    expect(cadre.getAttribute('src')).toBe('documents/kbis.pdf#view=FitV')
    expect(cadre.getAttribute('title')).toBe('Kbis a jour')
    expect(container.querySelector('.rig-apercu__feuille')).toBeNull()
  })

  it('dans une fenêtre étroite, le PDF s\'ajuste a la largeur pour ne pas couper le bord droit', () => {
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
