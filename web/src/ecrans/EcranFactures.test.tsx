import { useState } from 'react'
import { afterEach, describe, expect, it, vi } from 'vitest'
import { act, cleanup, fireEvent, render, screen, waitFor } from '@testing-library/react'
import { EcranFactures } from './EcranFactures'
import { HabitDesListes } from '../composants/ListeModerne'
import { EcranVisible } from '../plan/visibilite'
import { monterAvecSaisie } from '../test/programme-rouvert'
import { ThemeRig } from '../composants/ThemeRig'
import type { MatierePanneaux } from '../accueil/types'
import { installerFauxPont, retirerFauxPont } from '../test/faux-pont'
import { libellesZone, valeurAffichee } from '../test/zones'
import { contexteDossier } from '../test/dossier'
import type { ContexteDossierVue } from '../plan/types'

afterEach(() => {
  cleanup()
  retirerFauxPont()
  document.documentElement.removeAttribute('data-rig-theme')
  document.documentElement.removeAttribute('data-rig-panneaux')
})

// Les montants attendus sont ceux de la capture de l'ecran Blazor (18/11/2026) :
// Total TTC 458,63 EUR, reste a encaisser 258,63 EUR pour 200 encaisses.
// Sans serveur, le pont rend null pour l'accueil (Pont/EcranFactures.cs, DemandeDeAsync) : la demonstration reste.
function ouvrir() {
  installerFauxPont({ 'EcranFactures.DateDuJour': () => '2026-09-09', 'EcranFactures.DemandeDe': () => null })
  return render(<EcranFactures />)
}

// La synthese de la tete de liste (socle des listes modernes, lot 4) : le compte et les totaux.
const compte = (c: HTMLElement) => c.querySelector('.rig-lm-synthese')!.textContent
const solde = (c: HTMLElement) => c.querySelector<HTMLElement>('section > .rig-criteres__bloc .rig-bloc__corps > .rig-etat')!
/** Les cellules de chaque ligne d'article affichee (hors lignes depliees) ; la cellule d'identite en « libelle · code ». */
const lignes = (c: HTMLElement) =>
  [...c.querySelectorAll('tbody tr:not(.rig-lm-detail)')].map((tr) => [...tr.querySelectorAll('td:not(.rig-lm-cellule-case)')].map((td) =>
    [...td.querySelectorAll('.rig-lm-identite__nom, .rig-lm-identite__objet')].map((e) => e.textContent).join(' · ') || td.textContent))
/** Le code de chaque article affiche (en gris dans sa cellule) ; la ligne « Aucun article… » n'est pas un article. */
const codes = (c: HTMLElement) =>
  [...c.querySelectorAll('tbody tr:not(.rig-lm-detail)')].filter((tr) => !tr.querySelector('.rig-table__vide'))
    .map((tr) => tr.querySelector('.rig-lm-identite__objet')!.textContent)

describe('EcranFactures', () => {
  it('conserve le détail, le montant saisi et les totaux quand les panneaux changent', async () => {
    const pont = installerFauxPont({ 'EcranFactures.DateDuJour': () => '2026-09-09', 'EcranFactures.DemandeDe': () => null })
    const vue = (theme: string, panneaux: MatierePanneaux) => <>
      <ThemeRig theme={theme} panneaux={panneaux} />
      <HabitDesListes.Provider value="rig-panneau"><EcranFactures /></HabitDesListes.Provider>
    </>
    const { container, rerender } = render(vue('porcelaine', 'theme'))
    await screen.findByDisplayValue('2026-09-09')
    fireEvent.click(screen.getAllByRole('button', { name: 'Déplier la ligne' })[0]!)
    const montant = screen.getByLabelText('Montant encaissé')
    fireEvent.change(montant, { target: { value: '150.25' } })
    const lectures = pont.appels.mock.calls.length
    const liste = container.querySelector('.rig-proc__corps > .rig-lm.rig-panneau--groupe')!
    expect(container.querySelector('.rig-proc__corps > .rig-criteres.rig-panneau select')).toBeTruthy()
    expect(montant.closest('.rig-panneau')).toBe(liste)
    expect(liste.querySelector('.rig-panneau')).toBeNull()
    for (const theme of ['porcelaine', 'abysses']) {
      for (const mode of ['theme', 'clair', 'sombre', 'verre'] as const) {
        rerender(vue(theme, mode))
        expect(document.documentElement.dataset.rigPanneaux).toBe(mode)
        expect(screen.getByDisplayValue('150.25')).toBe(montant)
        expect(liste.querySelector('.rig-lm-detail')?.textContent).toContain('Prix UHT')
        expect(compte(container)).toBe('5 articles · total TTC 458,63 € · reste à encaisser 308,38 €')
        expect(solde(container).textContent).toBe('Solde restant 308,38 EUR')
      }
    }
    expect(pont.appels.mock.calls).toHaveLength(lectures)
  })

  it('reprend le montant, le focus, la sélection et la fiche à chaque nouvelle fenêtre de la session', async () => {
    const pont = installerFauxPont({
      'EcranFactures.DateDuJour': () => '2026-09-09',
      'EcranFactures.DemandeDe': () => ({ mode: 'demo', numero: '', client: '' }),
    })
    let montrer = (_visible: boolean) => {}
    function Ecran() {
      const [visible, setVisible] = useState(true)
      montrer = setVisible
      return <EcranVisible.Provider value={visible}><EcranFactures /></EcranVisible.Provider>
    }
    const vue = monterAvecSaisie(<Ecran />)
    await screen.findByDisplayValue('2026-09-09')
    fireEvent.click(screen.getByRole('checkbox', { name: "Cocher l'article IMM01" }))
    fireEvent.click(screen.getAllByRole('button', { name: 'Déplier la ligne' })[0]!)
    const montant = screen.getByLabelText('Montant encaissé')
    // WebView en arrière-plan : la saisie arrive sans événement focusin.
    fireEvent.change(montant, { target: { value: '150.25' } })
    act(() => montrer(false))
    montant.blur()
    act(() => montrer(true))
    expect(document.activeElement).toBe(montant)
    for (const etape of ['détachement', 'rattachement', 'réouverture']) {
      vue.rouvrir()
      await screen.findByDisplayValue('2026-09-09')
      const champ = screen.getByLabelText<HTMLInputElement>('Montant encaissé')
      expect(champ.value, etape).toBe('150.25')
      expect(document.activeElement, etape).toBe(champ)
      await waitFor(() => expect(vue.conteneur().querySelector('.rig-lm-cochee .rig-lm-identite__objet')?.textContent).toBe('IMM01'))
      expect(vue.conteneur().querySelector('.rig-lm-detail')?.textContent).toContain('Prix UHT')
      expect(compte(vue.conteneur())).toContain('total TTC 458,63 € · reste à encaisser 308,38 €')
      expect(solde(vue.conteneur()).textContent).toBe('Solde restant 308,38 EUR')
    }
    expect(pont.appels.mock.calls.some(([nom]) => nom === 'EcranFactures.Facturer')).toBe(false)
  })

  it('reprend les clés des articles de la facture lue, même à code identique', async () => {
    installerFauxPont({
      'EcranFactures.DateDuJour': () => '2026-09-09',
      'EcranFactures.DemandeDe': () => ({
        mode: 'serveur', numero: 'D1', facture: 'F1', client: '',
        articles: [1, 2].map((id) => ({ id, code: 'A', libelle: 'Article', quantite: 1, prixUht: 100,
          tauxTva: 0, bodacc: 0, inpi: 0, autre: 0, ttc: 100, commentaire: '' })),
      }),
    })
    const { rouvrir } = monterAvecSaisie(<EcranFactures dossier={contexteDossier({ numero: 'A' })} />)
    const cases = () => screen.getAllByRole('checkbox', { name: "Cocher l'article A" })
    await screen.findByText('Articles de la facture F1')
    fireEvent.click(cases()[1]!)
    fireEvent.change(screen.getByLabelText('Montant encaissé'), { target: { value: '150.25' } })
    rouvrir()
    await screen.findByText('Articles de la facture F1')
    expect(screen.getByLabelText<HTMLInputElement>('Montant encaissé').value).toBe('150.25')
    expect(cases().map(c => c.getAttribute('aria-checked'))).toEqual(['false', 'true'])
  })

  it('affiche le total et le reste comme l\'écran Blazor', async () => {
    const { container } = ouvrir()
    expect(compte(container)).toBe('5 articles · total TTC 458,63 € · reste à encaisser 258,63 €')
    expect(solde(container).textContent).toBe('Solde restant 258,63 EUR')
    expect(solde(container).className).toBe('rig-etat rig-etat--attente')
    // Dans la colonne flex du bloc d'encaissement, la pastille garde sa largeur (elle courait sur toute la carte).
    expect(solde(container).style.alignSelf).toBe('flex-start')
    expect(await screen.findByDisplayValue('2026-09-09')).toBeTruthy()
  })

  it('écrit les colonnes de la grille a la française ; les secondaires sont dans la ligne dépliée', () => {
    const { container } = ouvrir()
    // Chevron, Article (libelle et code reunis), Quantite, Etat, Montant TTC, Commentaire, menu (hors colonne case).
    expect([...container.querySelectorAll('thead th:not(.rig-lm-cellule-case)')].map((th) => th.textContent))
      .toEqual(['', 'Article', 'Quantité', 'État', 'Montant TTC', 'Commentaire', ''])
    expect(lignes(container)[0]).toEqual(['', 'Immatriculation société · IMM01', '1', 'Retenu', '194,85 €', '', ''])
    // Un article n'est ni un client ni un dossier : la cellule d'identite du socle SANS avatar (lot 8), libelle en
    // gras, code en gris, le tout entier au survol.
    expect(container.querySelector('tbody .rig-lm-avatar')).toBeNull()
    const article = container.querySelector('tbody tr')!.querySelectorAll('td:not(.rig-lm-cellule-case)')[1]!
    expect(article.querySelector('.rig-lm-identite__nom')!.textContent).toBe('Immatriculation société')
    expect(article.querySelector('.rig-lm-identite__objet')!.textContent).toBe('IMM01')
    expect(article.getAttribute('title')).toBe('Immatriculation société · IMM01')
    expect(lignes(container)[1]![5]).toBe('Changement de gérant')
    fireEvent.click(screen.getAllByRole('button', { name: 'Déplier la ligne' })[0]!)
    expect(container.querySelector('tr.rig-lm-detail td')!.getAttribute('colspan')).toBe('8')
    expect([...container.querySelectorAll('.rig-lm-champ')].map((c) => c.textContent))
      .toEqual(['Prix UHT37,45', 'Taux TVA20,0 %', 'BODACC105,90', 'INPI0,00', 'Autre0,00'])
  })

  it('un clic sur un article le retire du total, un second l\'y remet', () => {
    const { container } = ouvrir()
    const ligne = screen.getByText('IMM01').closest('tr')!
    fireEvent.click(ligne)
    expect(ligne.className).toBe('rig-table__ligne--inerte')
    expect(ligne.textContent).toContain('Retiré')
    expect(compte(container)).toBe('5 articles · 1 retiré · total TTC 263,78 € · reste à encaisser 63,78 €')
    fireEvent.click(ligne)
    expect(ligne.hasAttribute('class')).toBe(false)
    expect(compte(container)).toBe('5 articles · total TTC 458,63 € · reste à encaisser 258,63 €')
  })

  it('le chevron deplie la ligne sans retirer l\'article ; le menu « … » le retire', () => {
    const { container } = ouvrir()
    const ligne = screen.getByText('IMM01').closest('tr')!
    fireEvent.click(ligne.querySelector('.rig-lm-chevron')!)
    expect(ligne.className).toBe('rig-lm-ouverte')
    expect(compte(container)).toBe('5 articles · total TTC 458,63 € · reste à encaisser 258,63 €')
    fireEvent.click(screen.getByRole('button', { name: 'Actions de l\'article IMM01' }))
    fireEvent.click(screen.getByRole('menuitem', { name: 'Retirer du total' }))
    expect(ligne.className).toBe('rig-table__ligne--inerte rig-lm-ouverte')
    expect(compte(container)).toBe('5 articles · 1 retiré · total TTC 263,78 € · reste à encaisser 63,78 €')
    // Le bouton de la ligne depliee fait le meme geste, dans l'autre sens.
    fireEvent.click(screen.getByRole('button', { name: 'Remettre dans le total' }))
    expect(compte(container)).toBe('5 articles · total TTC 458,63 € · reste à encaisser 258,63 €')
  })

  it('les cartes chiffrent la facture ; un clic sur une répartition filtre les articles, un second les remet', () => {
    const { container } = ouvrir()
    const cartes = () => [...container.querySelectorAll('.rig-lm-carte')].map((c) => c.querySelector('.rig-lm-carte__valeur')!.textContent)
    expect(cartes()).toEqual(['458,63 €', '200,00 € sur 458,63 €', '236,60 €'])
    // BODACC : IMM01 et MOD02 seulement (105,90 + 108,00).
    fireEvent.click(screen.getByRole('button', { name: 'BODACC 213,90 €', pressed: false }))
    expect(codes(container)).toEqual(['IMM01', 'MOD02'])
    expect(container.querySelector('.rig-lm-pied')!.textContent).toContain('2 articles affichés')
    // Le total ne bouge pas : le filtre montre, il ne retire rien.
    expect(compte(container)).toBe('5 articles · total TTC 458,63 € · reste à encaisser 258,63 €')
    fireEvent.click(screen.getByRole('button', { name: 'BODACC 213,90 €', pressed: true }))
    expect(lignes(container)).toHaveLength(5)

    // Retires : l'article retire, seul ; la carte « Total TTC » enleve le filtre.
    fireEvent.click(screen.getByText('DIV05').closest('tr')!)
    fireEvent.click(screen.getByRole('button', { name: 'Retirés 14,64 €', pressed: false }))
    expect(codes(container)).toEqual(['DIV05'])
    fireEvent.click(screen.getByRole('button', { name: /^Total TTC/ }))
    expect(lignes(container)).toHaveLength(5)
  })

  it('une facture couverte est soldée (calcul exact, pas en virgule flottante)', () => {
    const { container } = ouvrir()
    fireEvent.change(screen.getByLabelText('Montant encaissé'), { target: { value: '458.63' } })
    expect(solde(container).textContent).toBe('Facture soldée')
    expect(solde(container).className).toBe('rig-etat rig-etat--ok')
  })

  it('une saisie illisible garde le dernier montant lisible, comme le @bind d\'un décimal', () => {
    const { container } = ouvrir()
    fireEvent.change(screen.getByLabelText('Montant encaissé'), { target: { value: '' } })
    expect(compte(container)).toBe('5 articles · total TTC 458,63 € · reste à encaisser 258,63 €')
  })

  it('« Changer de client » fait défiler les fiches et met la fiche a jour', () => {
    ouvrir()
    expect(valeurAffichee('Abrégé')).toBe('LEROY')
    expect(screen.getByText(/Solde client/).textContent).toBe('Solde client 812,40 EUR')

    fireEvent.click(screen.getByRole('button', { name: 'Changer de client' }))
    expect(valeurAffichee('Abrégé')).toBe('BLANC')
    expect((screen.getByLabelText('Nom du client') as HTMLSelectElement).value).toBe('CABINET BLANC')

    fireEvent.click(screen.getByRole('button', { name: 'Changer de client' }))
    fireEvent.click(screen.getByRole('button', { name: 'Changer de client' }))
    expect(valeurAffichee('Abrégé')).toBe('DIVERS')
    expect(screen.getByText(/Solde client/).className).toBe('rig-etat rig-etat--ok')

    fireEvent.click(screen.getByRole('button', { name: 'Changer de client' }))
    expect(valeurAffichee('Abrégé')).toBe('LEROY')
  })

  it('« À saisir / À lire » (conv-2576) : le client choisi se saisit, sa fiche se lit ; l\'identifiant de ventilation aussi', () => {
    ouvrir()
    expect(libellesZone('Informations client', 'à saisir')).toEqual(['Nom du client', 'N° de demande'])
    expect(libellesZone('Informations client', 'à lire')).toEqual(['Abrégé', 'Type de client', 'Adresse'])
    expect(libellesZone('Infos complémentaires', 'à saisir')).toEqual(['Tiers payeur', 'Références client', 'A l\'attention de'])
    expect(libellesZone('Encaissement', 'à saisir')).toEqual(['Montant encaissé', 'Date d\'encaissement', 'Mode de paiement', 'Banque', 'N° de titre', 'Commentaire'])
    expect(libellesZone('Encaissement', 'à lire')).toEqual(['Identifiant de ventilation'])
  })

  it('Facturer / Tarifer : un choix exclusif qui dit ce qu\'il fera', () => {
    ouvrir()
    const facturer = screen.getByRole('button', { name: 'Facturer' })
    const tarifer = screen.getByRole('button', { name: 'Tarifer' })
    expect(facturer.className).toBe('rig-onglet rig-onglet--actif')
    expect(screen.getByText('Facturer : une facture numérotée sera émise.')).toBeTruthy()

    fireEvent.click(tarifer)
    expect(tarifer.className).toBe('rig-onglet rig-onglet--actif')
    expect(facturer.className).toBe('rig-onglet')
    expect(screen.getByText('Tarifer : le montant est calculé sans émettre de facture.')).toBeTruthy()
  })

  it('garde l\'espace entre « Changer de client » et la pastille (bloc en ligne)', () => {
    const { container } = ouvrir()
    const actions = container.querySelector('.rig-criteres__actions')!
    expect(actions.childNodes[1]?.textContent).toBe(' ')
  })

  // La regle du plan (« sans serveur : lignes d'exemple etiquetees ») : la facture de demonstration le dit, des l'ouverture.
  it('la facture de démonstration est marquée « exemple »', async () => {
    const { container } = ouvrir()
    const note = screen.getByRole('note')
    expect(note.querySelector('.rig-tcw__exemple')!.textContent).toBe('exemple')
    expect(note.textContent).toContain('Lignes de facture de démonstration')
    // Le pont a repondu « pas de serveur » (null) : la mention reste, la demonstration aussi.
    await waitFor(() => expect(screen.getByRole('note')).toBeTruthy())
    expect(compte(container)).toBe('5 articles · total TTC 458,63 € · reste à encaisser 258,63 €')
  })
})

// Ouvert depuis la page d'une affaire : la facture est pour elle, deja choisie
// (bloc « Pour le dossier » ; plan « Vue du dossier », lot 2) -- et c'est une facture
// DE cette affaire (lot 8, 20/11/2026).
// fix-ok: constate sur 004182 le 20/11 -- l'ecran partait toujours de la facture de
// demonstration (client LEROY, demande D2026-04118, 5 articles), quel que soit le dossier.

/** Les demandes du jeu de demonstration (Metier/JeuDemo.cs, DemandesBase), par dossier,
 *  telles que Pont/EcranFactures.cs les rend : une demande RCS porte le numero de son dossier. */
const DemandesDemo: Record<string, { numero: string; client: string }> = {
  '004182': { numero: '004182', client: 'AMIENS BILL.' },
  '004151': { numero: '004151', client: 'TRANSNORD' },
  '004176': { numero: '004176', client: 'SCI DU PARC' },
  '004179': { numero: '004179', client: 'MARTIN EURL' },
}

function ouvrirPour(dossier: ContexteDossierVue | null) {
  const pont = installerFauxPont({
    'EcranFactures.DateDuJour': () => '2026-09-09',
    'EcranFactures.DemandeDe': (n) => DemandesDemo[String(n)] ?? null,
  })
  return { pont, ...render(<EcranFactures dossier={dossier} />) }
}


const valeur = valeurAffichee
/** La valeur (et son complement) de la carte chiffree de titre `titre`. */
const carte = (c: HTMLElement, titre: string) =>
  [...c.querySelectorAll('.rig-lm-carte')].find((e) => e.querySelector('.rig-lm-carte__titre')?.textContent === titre)
    ?.querySelector('.rig-lm-carte__valeur')?.textContent

// Rien de la facture de demonstration (client LEROY de Reims, demande D2026-04118,
// « Changement de gerant ») ne doit etre emprunte par une facture d'affaire.
function sansRienDeLaDemo(c: HTMLElement) {
  for (const champ of c.querySelectorAll<HTMLInputElement | HTMLSelectElement>('input, select')) {
    expect(champ.value, champ.outerHTML).not.toMatch(/LEROY|D2026-04118|Reims|V-2026-8801/)
  }
  for (const tuile of c.querySelectorAll('.rig-eg-lu__valeur')) expect(tuile.textContent).not.toMatch(/LEROY|Reims|V-2026-8801/)
  expect(c.textContent).not.toMatch(/Changement de gérant|Refacturation INPI|812,40/)
}

// Une facture SANS article n'est ni a emettre ni a encaisser : pas de « Facturer »
// (une facture numerotee a 0 EUR), pas de total, pas de « Facture soldee ».
function sansFactureNiEncaissement(c: HTMLElement) {
  expect(compte(c)).toBe('Aucun article')
  expect(c.textContent).not.toMatch(/Total TTC|Facture soldée|une facture numérotée sera émise/)
  expect(c.querySelector('.rig-lm-cartes')).toBeNull()
  expect(c.querySelector('.rig-lm-pied')).toBeNull()
  expect(screen.queryByRole('button', { name: 'Facturer' })).toBeNull()
  expect(screen.queryByRole('button', { name: 'Tarifer' })).toBeNull()
  expect(screen.getByText('Aucune facture ne sera émise.')).toBeTruthy()
  expect(screen.queryByLabelText('Montant encaissé')).toBeNull()
}

const AmiensBillards = contexteDossier({ numero: '004182', siren: '109 678 235', objet: 'Immatriculation - AMIENS BILLARDS', nom: 'AMIENS BILLARDS' })
const Transnord = contexteDossier({ numero: '004151', siren: '318 552 004', objet: 'Dépôt de bilan - TRANSNORD SA', nom: 'TRANSNORD SA' })
const MartinEurl = contexteDossier({ numero: '004179', siren: '521 004 332', objet: 'Radiation - MARTIN EURL', nom: 'MARTIN EURL' })

describe('EcranFactures ouvert depuis une affaire', () => {
  it('montre l\'affaire choisie en tete ; sans affaire, l\'écran d\'avant', async () => {
    const avec = ouvrirPour(contexteDossier())
    expect(screen.getByText('Pour le dossier')).toBeTruthy()
    expect(valeur('N° de dossier')).toBe('004176')
    expect(valeur('Siren')).toBe('812 445 901')
    expect(valeur('Dénomination')).toBe('SCI DU PARC')
    await waitFor(() => expect(valeur('N° de demande')).toBe('004176'))
    avec.unmount()

    const sans = ouvrirPour(null)
    expect(screen.queryByText('Pour le dossier')).toBeNull()
    expect(screen.queryByLabelText('N° de dossier')).toBeNull()
    expect(sans.container.querySelector('.rig-criteres .rig-bloc__titre')!.textContent).toBe('Informations client')
  })

  it('004182, une immatriculation : l\'article d\'immatriculation du tarif, sa demande, son client', async () => {
    const { container, pont } = ouvrirPour(AmiensBillards)
    expect(lignes(container)).toEqual([
      ['', 'Immatriculation société · IMM01', '1', 'Retenu', '194,85 €', '', ''],
    ])
    await waitFor(() => expect(valeur('N° de demande')).toBe('004182'))
    expect(pont.appels).toHaveBeenCalledWith('EcranFactures.DemandeDe', '004182')
    // Le client de la demande (son abrege, JeuDemo.Demandes) : la societe de l'affaire.
    expect(valeur('Abrégé')).toBe('AMIENS BILL.')
    expect(valeur('Nom du client')).toBe('AMIENS BILLARDS')
    // Ni type, ni adresse, ni solde : l'affaire ne les dit pas.
    expect(valeur('Type de client')).toBe('—')
    expect(valeur('Adresse')).toBe('—')
    expect(screen.queryByText(/Solde client/)).toBeNull()
    // Rien n'est encaisse sur cette facture : tout reste a encaisser.
    expect(compte(container)).toBe('1 article · total TTC 194,85 € · reste à encaisser 194,85 €')
    expect(valeur('Montant encaissé')).toBe('')
    expect(solde(container).textContent).toBe('Solde restant 194,85 EUR')
    // Le jumeau de 004151 : une facture qui a un article s'emet, comme depuis l'accueil.
    expect(screen.getByRole('button', { name: 'Facturer' }).className).toBe('rig-onglet rig-onglet--actif')
    expect(screen.getByText('Facturer : une facture numérotée sera émise.')).toBeTruthy()
    sansRienDeLaDemo(container)
  })

  // Un « depot de bilan » est la declaration de cessation des paiements (procedure
  // collective ; glossaire du Brain, 50-metier-judiciaire), PAS le depot des comptes
  // annuels : DEP03 ne le facture pas. Et son depot ne se facture pas au greffe : rien
  // a facturer, donc ni facture numerotee a 0 EUR ni « Facture soldee ».
  // fix-ok: refuse par le chef le 20/11 -- 004151 etait facture DEP03 « Depot des comptes annuels »,
  // puis montrait une facture vide « soldee », emissible, comme si le tarif avait un trou.
  it('004151, un dépôt de bilan : rien à facturer, dépôt gratuit -- mais sa demande et son client', async () => {
    const { container, pont } = ouvrirPour(Transnord)
    expect(lignes(container)).toEqual([[
      'Rien à facturer : Dépôt de bilan, dépôt gratuit au greffe.',
    ]])
    expect(container.textContent).not.toMatch(/DEP03|Dépôt des comptes annuels|Aucun article du tarif/)
    sansFactureNiEncaissement(container)
    await waitFor(() => expect(valeur('N° de demande')).toBe('004151'))
    expect(pont.appels).toHaveBeenCalledWith('EcranFactures.DemandeDe', '004151')
    expect(valeur('Abrégé')).toBe('TRANSNORD')
    expect(valeur('Nom du client')).toBe('TRANSNORD SA')
    sansRienDeLaDemo(container)
  })

  it('une modification : l\'article de modification, sans le commentaire de la demo', async () => {
    const { container } = ouvrirPour(contexteDossier())
    expect(lignes(container)).toEqual([
      ['', 'Modification statutaire · MOD02', '1', 'Retenu', '162,72 €', '', ''],
    ])
    fireEvent.click(screen.getByRole('button', { name: 'Déplier la ligne' }))
    expect([...container.querySelectorAll('.rig-lm-champ')].map((c) => c.textContent))
      .toEqual(['Prix UHT45,60', 'Taux TVA20,0 %', 'BODACC108,00', 'INPI0,00', 'Autre0,00'])
    await waitFor(() => expect(valeur('N° de demande')).toBe('004176'))
    sansRienDeLaDemo(container)
  })

  // Le jumeau de 004151 : meme nature, sans demande RCS (Pont/EcranFactures.cs, DemandeDe
  // rend null) -- ni numero de demande ni client, rien n'est emprunte a la demo.
  it('J-00931, un dépôt de bilan judiciaire sans demande : rien d\'emprunte, tout reste vide', async () => {
    const { container, pont } = ouvrirPour(contexteDossier({
      numero: 'J-00931', siren: '318 552 004', objet: 'Dépôt de bilan - TRANSNORD SA', type: 'JUD', nom: 'TRANSNORD SA',
    }))
    await waitFor(() => expect(pont.appels).toHaveBeenCalledWith('EcranFactures.DemandeDe', 'J-00931'))
    expect(lignes(container)).toEqual([[
      'Rien à facturer : Dépôt de bilan, dépôt gratuit au greffe.',
    ]])
    sansFactureNiEncaissement(container)
    expect(valeur('N° de demande')).toBe('')
    expect(valeur('Abrégé')).toBe('—')
    expect(valeur('Nom du client')).toBe('')
    sansRienDeLaDemo(container)
  })

  // Le jumeau de la gratuite : une radiation n'a pas d'article dans le tarif de l'ecran,
  // mais rien ne dit qu'elle est gratuite -- l'ecran le dit tel quel, sans facture a emettre.
  it('004179, une radiation absente du tarif : aucun article, sans pretendre le dépôt gratuit', async () => {
    const { container } = ouvrirPour(MartinEurl)
    expect(lignes(container)).toEqual([[
      'Aucun article du tarif pour cette affaire (Radiation).',
    ]])
    expect(container.textContent).not.toMatch(/gratuit/)
    sansFactureNiEncaissement(container)
    await waitFor(() => expect(valeur('N° de demande')).toBe('004179'))
    sansRienDeLaDemo(container)
  })

  it('« Changer de client » propose ensuite les fiches connues, comme depuis l\'accueil', async () => {
    ouvrirPour(AmiensBillards)
    await waitFor(() => expect(valeur('Abrégé')).toBe('AMIENS BILL.'))
    fireEvent.click(screen.getByRole('button', { name: 'Changer de client' }))
    expect(valeur('Abrégé')).toBe('LEROY')
    expect(screen.getByText(/Solde client/).textContent).toBe('Solde client 812,40 EUR')
  })

  // Depuis l'accueil, le pont est interroge SANS affaire (null) : il dit seulement si l'ecran est sur la base.
  it('depuis l\'accueil, le pont n\'est pas interroge sur une affaire', async () => {
    const { pont } = ouvrirPour(null)
    await waitFor(() => expect(pont.appels).toHaveBeenCalledWith('EcranFactures.DemandeDe', null))
    expect(pont.appels.mock.calls.filter(([nom]) => nom === 'EcranFactures.DemandeDe')).toEqual([['EcranFactures.DemandeDe', null]])
  })

  it('une facture d\'affaire tirée du tarif d\'exemple est marquée « exemple »', () => {
    ouvrirPour(AmiensBillards)
    expect(screen.getByRole('note').querySelector('.rig-tcw__exemple')).toBeTruthy()
  })
})

// La demande et le client d'une affaire lus dans la base (plan « RIG v3 100 % fonctionnel », lot 12, Pont/EcranFactures.cs) : la fiche
// du client de sa facture seule (aucune fiche de demonstration a cote) ; en panne, le motif et aucun client.
describe('EcranFactures : demande du dossier lue dans la base', () => {
  it('branche : numéro de demande, client, adresse et solde du de la base ; Changer de client ne propose pas la démonstration', async () => {
    installerFauxPont({
      'EcranFactures.DateDuJour': () => '2026-11-27',
      'EcranFactures.DemandeDe': () => ({ numero: 'D12FAC001', client: 'L12FAC', nom: 'CLIENT FACTURÉ BANC', adresse: '2 rue du Banc 80000 AMIENS',
                                          solde: 42.5, mode: 'serveur', message: null }),
    })
    render(<EcranFactures dossier={contexteDossier({ numero: 'L12DOS01', nom: 'CLIENT FACTURÉ BANC' })} />)
    await waitFor(() => expect(screen.getByDisplayValue('D12FAC001')).toBeTruthy())
    expect(screen.getByText('2 rue du Banc 80000 AMIENS')).toBeTruthy()
    expect(screen.getByText('Solde client', { exact: false }).textContent).toContain('42,50')
    expect(screen.queryByText('SELARL LEROY & ASSOCIES')).toBeNull()
  })

  it('en panne, le motif, et ni demande ni client de démonstration', async () => {
    installerFauxPont({
      'EcranFactures.DateDuJour': () => '2026-11-27',
      'EcranFactures.DemandeDe': () => ({ numero: '', client: '', mode: 'erreur', message: 'La base du greffe 3801 ne répond pas.' }),
    })
    render(<EcranFactures dossier={contexteDossier({ numero: 'L12DOS01', nom: 'CLIENT FACTURÉ BANC' })} />)
    expect((await screen.findByRole('alert')).textContent).toContain('La base du greffe 3801 ne répond pas.')
    expect(screen.queryByText('SELARL LEROY & ASSOCIES')).toBeNull()
  })

  // Les articles de la facture lus dans v2.ARTICLE_UTILISE (LectureFactures.cs) : la grille les montre tels quels (montants de la
  // LIGNE, prix UHT d'une unite), aucun article du tarif d'exemple. Deux articles LIBRE : chacun se retire seul (cle = ARTUT).
  const ArticlesLus = [
    { id: 2201601, code: 'IMM01', libelle: 'Immatriculation lue', quantite: 1, prixUht: 37.45, tauxTva: 20, bodacc: 105.9, inpi: 0, autre: 0, ttc: 150.84, commentaire: '' },
    { id: 2201602, code: 'LIBRE', libelle: 'Article libre', quantite: 2, prixUht: 10, tauxTva: 20, bodacc: 0, inpi: 0, autre: 1.1, ttc: 25.1, commentaire: 'Copie' },
    { id: 2201603, code: 'LIBRE', libelle: 'Article libre', quantite: 1, prixUht: 5, tauxTva: 20, bodacc: 0, inpi: 0, autre: 0, ttc: 6, commentaire: 'Second' },
  ]

  it('branche : les articles de la facture viennent de la base, sans mention « exemple » ni tarif d\'exemple', async () => {
    installerFauxPont({
      'EcranFactures.DateDuJour': () => '2026-11-27',
      'EcranFactures.DemandeDe': () => ({ numero: 'D12FAC001', client: 'L12FAC', nom: 'CLIENT FACTURÉ BANC', adresse: '', solde: 0, mode: 'serveur',
                                          message: null, facture: 'F12FAC01', articles: ArticlesLus }),
    })
    const { container } = render(<EcranFactures dossier={AmiensBillards} />)
    await waitFor(() => expect(compte(container)).toBe('3 articles · total TTC 181,94 € · reste à encaisser 181,94 €'))
    expect(screen.getByText('Articles de la facture F12FAC01')).toBeTruthy()
    expect(lignes(container)).toEqual([
      ['', 'Immatriculation lue · IMM01', '1', 'Retenu', '150,84 €', '', ''],
      ['', 'Article libre · LIBRE', '2', 'Retenu', '25,10 €', 'Copie', ''],
      ['', 'Article libre · LIBRE', '1', 'Retenu', '6,00 €', 'Second', ''],
    ])
    expect(container.textContent).not.toMatch(/194,85|Immatriculation société|exemple|démonstration/)
    expect(screen.queryByRole('note')).toBeNull()
    fireEvent.click(screen.getByText('Second').closest('tr')!)
    expect(compte(container)).toBe('3 articles · 1 retiré · total TTC 175,94 € · reste à encaisser 175,94 €')
    fireEvent.click(screen.getAllByRole('button', { name: 'Déplier la ligne' })[1]!)
    expect([...container.querySelectorAll('.rig-lm-champ')].map((c) => c.textContent))
      .toEqual(['Prix UHT10,00', 'Taux TVA20,0 %', 'BODACC0,00', 'INPI0,00', 'Autre1,10'])
    sansRienDeLaDemo(container)
  })

  // Le TTC de la facture est celui que RIG v2 montre (ArticlesDataGridView.cs:787-805) et que « Valider la facture » écrit
  // (EcritureFactures.cs) : HT + débours + TVA arrondie au centime sur le TOTAL, au pair -- pas la somme des TTC de ligne, arrondis
  // chacun. Entrées qui feraient échouer ce test si le total était faux : la facture 26-022834 de la copie de dev (lignes 13,40 ;
  // facturée et encaissée 13,39) et la facture du banc du parcours (Sondes/Factures.cs : lignes 171,38 ; TVA 20,125 arrondie au pair,
  // 171,37 -- un arrondi « au-dessus » donne 171,38). fix-ok: rouge mesuré le 01/12/2026 avant le correctif, l'écran montrait 13,40 et
  // 171,38 (somme des TTC de ligne).
  const factureLue = (facture: string, articles: typeof ArticlesLus) => installerFauxPont({
    'EcranFactures.DateDuJour': () => '2026-12-01',
    'EcranFactures.DemandeDe': () => ({ numero: 'D12FAC002', client: 'L12FAC', nom: 'CLIENT FACTURÉ BANC', adresse: '', solde: 0,
                                        mode: 'serveur', message: null, facture, articles }),
  })

  it('branche : le total TTC est celui de la facture de RIG v2, pas la somme des lignes arrondies (copie de dev)', async () => {
    factureLue('26-022834', [
      { id: 7401995, code: '26-DCADEMAT', libelle: 'Dépôt des comptes annuels dématérialisé', quantite: 1, prixUht: 0, tauxTva: 0, bodacc: 0, inpi: 0, autre: 0, ttc: 0, commentaire: '' },
      { id: 7401996, code: '26-50', libelle: 'Dépôt des comptes annuels.', quantite: 1, prixUht: 5.05, tauxTva: 20, bodacc: 0, inpi: 0, autre: 0, ttc: 6.06, commentaire: '' },
      { id: 7401997, code: '26-2', libelle: 'Certificat.', quantite: 1, prixUht: 1.03, tauxTva: 20, bodacc: 0, inpi: 0, autre: 0, ttc: 1.24, commentaire: '' },
      { id: 7401998, code: '26-141', libelle: 'Rédaction des avis d\'insertion', quantite: 1, prixUht: 4.03, tauxTva: 20, bodacc: 0, inpi: 0, autre: 0, ttc: 4.84, commentaire: '' },
      { id: 7401999, code: '801', libelle: 'Lettre simple < 20g', quantite: 1, prixUht: 1.05, tauxTva: 20, bodacc: 0, inpi: 0, autre: 0, ttc: 1.26, commentaire: 'Lettre' },
    ])
    const { container } = render(<EcranFactures dossier={AmiensBillards} />)
    await waitFor(() => expect(compte(container)).toBe('5 articles · total TTC 13,39 € · reste à encaisser 13,39 €'))
    // Retiré, la lettre (1,05 HT) sort du total comme dans la grille de RIG v2 : 10,11 HT + TVA 2,02 = 12,13 (les lignes : 12,14).
    fireEvent.click(screen.getByText('Lettre').closest('tr')!)
    expect(compte(container)).toBe('5 articles · 1 retiré · total TTC 12,13 € · reste à encaisser 12,13 €')
  })

  // Une facture émise et PAYÉE : RIG v2 l'ouvre sur sa synthèse (PROC_FACTURE.cs:383-386, OPE_ENCAISSEMENT_SYNTHESE.LoadSynthesis :
  // « Débit : 13,39 € | Crédit : 13,39 € | Solde : 0,00 € ») et l'étape Encaissement dit « Total encaissements 13,39 € »
  // (OPE_ENCAISS_GLOBAL.RefreshMontantEncaissement) : ce qui est déjà ventilé sur l'affaire pour le client de la facture. fix-ok: mesuré
  // le 01/12/2026 sur la copie de dev (capture lot7\118), 26-022834 réglée par chèque de 13,39 € le 29/11 : l'écran disait « Encaissé
  // 0,00 € » et « reste à encaisser 13,39 € » (seul le montant tapé comptait). Entrée qui ferait échouer ce test si le correctif était
  // faux : encaisse 13,39 lu par le pont, aucune saisie -- un écran qui l'ignore montre encore 13,39 de reste.
  it('branche : une facture déjà encaissée est soldée, comme la synthèse de RIG v2 (copie de dev, 26-022834)', async () => {
    installerFauxPont({
      'EcranFactures.DateDuJour': () => '2026-12-01',
      'EcranFactures.DemandeDe': () => ({ numero: 'D12FAC002', client: 'L12FAC', nom: 'CLIENT FACTURÉ BANC', adresse: '', solde: 0,
                                          mode: 'serveur', message: null, facture: '26-022834', encaisse: 13.39, autresFactures: 0,
                                          articles: [
        { id: 7401996, code: '26-50', libelle: 'Dépôt des comptes annuels.', quantite: 1, prixUht: 5.05, tauxTva: 20, bodacc: 0, inpi: 0, autre: 0, ttc: 6.06, commentaire: '' },
        { id: 7401997, code: '26-2', libelle: 'Certificat.', quantite: 1, prixUht: 1.03, tauxTva: 20, bodacc: 0, inpi: 0, autre: 0, ttc: 1.24, commentaire: '' },
        { id: 7401998, code: '26-141', libelle: 'Rédaction des avis d\'insertion', quantite: 1, prixUht: 4.03, tauxTva: 20, bodacc: 0, inpi: 0, autre: 0, ttc: 4.84, commentaire: '' },
        { id: 7401999, code: '801', libelle: 'Lettre simple < 20g', quantite: 1, prixUht: 1.05, tauxTva: 20, bodacc: 0, inpi: 0, autre: 0, ttc: 1.26, commentaire: 'Lettre' },
      ] }),
    })
    const { container } = render(<EcranFactures dossier={AmiensBillards} />)
    await waitFor(() => expect(compte(container)).toBe('4 articles · total TTC 13,39 € · reste à encaisser 0,00 €'))
    expect(carte(container, 'Encaissé')).toBe('13,39 € sur 13,39 €')
    expect(solde(container).textContent).toBe('Facture soldée')
    // Le champ « Montant encaisse » reste celui d'un NOUVEL encaissement : vide, il n'efface pas ce qui est déjà ventilé.
    expect(valeur('Montant encaissé')).toBe('')
  })

  // Le jumeau : un règlement PARTIEL, et une autre facture du même client sur l'affaire (la synthèse de RIG v2 la compte au débit,
  // Facture.GetSynthesisTab, Facture.cs:1129-1148). Débit 13,39 + 10,00, crédit 7,50 : il reste 15,89 ; un nouvel encaissement tapé
  // (5,89) s'ajoute à ce qui est déjà encaissé.
  it('branche : un règlement partiel et une autre facture du client laissent le solde de RIG v2 (débit - crédit)', async () => {
    installerFauxPont({
      'EcranFactures.DateDuJour': () => '2026-12-01',
      'EcranFactures.DemandeDe': () => ({ numero: 'D12FAC002', client: 'L12FAC', nom: 'CLIENT FACTURÉ BANC', adresse: '', solde: 0,
                                          mode: 'serveur', message: null, facture: '26-022834', encaisse: 7.5, autresFactures: 10,
                                          articles: [
        { id: 7401996, code: '26-50', libelle: 'Dépôt des comptes annuels.', quantite: 1, prixUht: 5.05, tauxTva: 20, bodacc: 0, inpi: 0, autre: 0, ttc: 6.06, commentaire: '' },
        { id: 7401997, code: '26-2', libelle: 'Certificat.', quantite: 1, prixUht: 1.03, tauxTva: 20, bodacc: 0, inpi: 0, autre: 0, ttc: 1.24, commentaire: '' },
        { id: 7401998, code: '26-141', libelle: 'Rédaction des avis d\'insertion', quantite: 1, prixUht: 4.03, tauxTva: 20, bodacc: 0, inpi: 0, autre: 0, ttc: 4.84, commentaire: '' },
        { id: 7401999, code: '801', libelle: 'Lettre simple < 20g', quantite: 1, prixUht: 1.05, tauxTva: 20, bodacc: 0, inpi: 0, autre: 0, ttc: 1.26, commentaire: 'Lettre' },
      ] }),
    })
    const { container } = render(<EcranFactures dossier={AmiensBillards} />)
    await waitFor(() => expect(compte(container)).toBe('4 articles · total TTC 13,39 € · reste à encaisser 15,89 €'))
    expect(solde(container).textContent).toBe('Solde restant 15,89 EUR')
    fireEvent.change(screen.getByLabelText('Montant encaissé'), { target: { value: '5.89' } })
    expect(compte(container)).toBe('4 articles · total TTC 13,39 € · reste à encaisser 10,00 €')
    expect(carte(container, 'Encaissé')).toBe('13,39 € sur 23,39 €')
  })

  it('branche : la TVA de la facture s\'arrondit au pair sur le total, comme Facture.Sauve (banc du parcours)', async () => {
    factureLue('', [
      { id: 4200101, code: 'S12EMOL', libelle: 'Émolument de la sonde 12', quantite: 1, prixUht: 100, tauxTva: 20, bodacc: 0, inpi: 0, autre: 0, ttc: 120, commentaire: '' },
      { id: 4200102, code: 'S12BODACC', libelle: 'Débours BODACC de la sonde 12', quantite: 1, prixUht: 0, tauxTva: 0, bodacc: 50, inpi: 0, autre: 0, ttc: 50, commentaire: '' },
      { id: 4200103, code: 'S12FORM', libelle: 'Formalité de la sonde 12', quantite: 1, prixUht: 1.25, tauxTva: 10, bodacc: 0, inpi: 0, autre: 0, ttc: 1.38, commentaire: '' },
    ])
    const { container } = render(<EcranFactures dossier={AmiensBillards} />)
    await waitFor(() => expect(compte(container)).toBe('3 articles · total TTC 171,37 € · reste à encaisser 171,37 €'))
  })

  // Réception du lot 12 (29/11/2026) : la facture ne se validait que par le banc, aucun bouton n'appelait EcranFactures.Facturer.
  // Le refus de RIG v2 s'affiche (badge « Refus ») et rien n'est relu ; fait, la demande est relue et porte SA facture. Entrée qui
  // ferait échouer ce test si le bouton était faux : le numéro de demande D12FAC001 attendu par Facturer, et une SECONDE lecture de
  // DemandeDe après le succès seulement.
  it('branche : « Valider la facture » écrit par le pont, refus affiché, relu après succès', async () => {
    let facture = ''
    let refuser = true
    const pont = installerFauxPont({
      'EcranFactures.DateDuJour': () => '2026-11-29',
      'EcranFactures.DemandeDe': () => ({ numero: 'D12FAC001', client: 'L12FAC', nom: 'CLIENT FACTURÉ BANC', adresse: '', solde: 0, mode: 'serveur',
                                          message: null, facture, articles: ArticlesLus }),
      'EcranFactures.Facturer': () => {
        if (refuser) return { fait: false, message: 'Le client L12FAC est un compte de procédure collective : rien n’est facturé.' }
        facture = 'V3-26-000001'
        return { fait: true, message: 'Facture n°V3-26-000001 de 181,94 € TTC enregistrée.', ids: ['V3-26-000001'] }
      },
    })
    const { container } = render(<EcranFactures dossier={AmiensBillards} />)
    const bouton = await screen.findByRole('button', { name: 'Valider la facture' })
    fireEvent.change(screen.getByLabelText('Références client'), { target: { value: 'DOSSIER 7' } })
    fireEvent.change(screen.getByLabelText('A l\'attention de'), { target: { value: 'Service comptable' } })
    fireEvent.click(bouton)
    const refus = await screen.findByRole('alert')
    expect(refus.textContent).toBe('Refus Le client L12FAC est un compte de procédure collective : rien n’est facturé.')
    expect(pont.appels).toHaveBeenCalledWith('EcranFactures.Facturer', 'D12FAC001', 'DOSSIER 7', 'Service comptable')
    expect(pont.appels.mock.calls.filter(([nom]) => nom === 'EcranFactures.DemandeDe')).toHaveLength(1)

    refuser = false
    fireEvent.click(screen.getByRole('button', { name: 'Valider la facture' }))
    expect((await screen.findByRole('status')).textContent).toBe('Facture n°V3-26-000001 de 181,94 € TTC enregistrée.')
    expect(await screen.findByText('Articles de la facture V3-26-000001')).toBeTruthy()
    expect(pont.appels.mock.calls.filter(([nom]) => nom === 'EcranFactures.DemandeDe')).toHaveLength(2)
    expect(screen.queryByRole('button', { name: 'Valider la facture' })).toBeNull()
    expect(compte(container)).toBe('3 articles · total TTC 181,94 € · reste à encaisser 181,94 €')
  })

  // Le serveur facture TOUS les articles tarifés de la demande : un article retiré du total éteint le bouton (jumeau accepté : rien
  // de retiré, le bouton est actif). Sans serveur (démonstration), aucun bouton : rien ne s'écrirait.
  it('« Valider la facture » éteint quand un article est retiré, absent en démonstration', async () => {
    installerFauxPont({
      'EcranFactures.DateDuJour': () => '2026-11-29',
      'EcranFactures.DemandeDe': () => ({ numero: 'D12FAC001', client: 'L12FAC', nom: 'CLIENT FACTURÉ BANC', adresse: '', solde: 0, mode: 'serveur',
                                          message: null, facture: '', articles: ArticlesLus }),
    })
    render(<EcranFactures dossier={AmiensBillards} />)
    const bouton = await screen.findByRole<HTMLButtonElement>('button', { name: 'Valider la facture' })
    expect(bouton.disabled).toBe(false)
    fireEvent.click(screen.getByText('Second').closest('tr')!)
    expect(bouton.disabled).toBe(true)
    cleanup(); retirerFauxPont()
    ouvrir()
    expect(screen.queryByRole('button', { name: 'Valider la facture' })).toBeNull()
  })

  // Le jumeau de la demonstration de 004182 (IMM01 du tarif d'exemple) : sur la base, un dossier sans demande n'a rien a facturer.
  it('branche, dossier sans demande dans la base : aucun article, pas le tarif d\'exemple', async () => {
    installerFauxPont({
      'EcranFactures.DateDuJour': () => '2026-11-27',
      'EcranFactures.DemandeDe': () => ({ numero: '', client: '', mode: 'serveur', message: null, articles: [] }),
    })
    const { container } = render(<EcranFactures dossier={AmiensBillards} />)
    await waitFor(() => expect(lignes(container)).toEqual([['Aucune demande pour ce dossier dans la base du greffe : rien à facturer.']]))
    sansFactureNiEncaissement(container)
    expect(screen.queryByRole('note')).toBeNull()
    sansRienDeLaDemo(container)
  })

  // Objection du juge (lot 12) : en panne, les articles du tarif d'exemple restaient affiches.
  it('en panne, aucun article du tarif d\'exemple ne reste', async () => {
    installerFauxPont({
      'EcranFactures.DateDuJour': () => '2026-11-27',
      'EcranFactures.DemandeDe': () => ({ numero: '', client: '', mode: 'erreur', message: 'La base du greffe 3801 ne répond pas.', articles: [] }),
    })
    const { container } = render(<EcranFactures dossier={AmiensBillards} />)
    await screen.findByRole('alert')
    expect(lignes(container)).toEqual([['Aucun article : la base du greffe n\'a pas été lue (motif ci-dessus).']])
    expect(container.textContent).not.toMatch(/IMM01|194,85/)
    sansFactureNiEncaissement(container)
  })

  // Lot 24 du plan-30d57fd7 : RIG v2 facture depuis l'accueil dans une affaire neuve (PROC_FACTURE.cs:400-424) ; la V3 ouvrait l'ecran sans pouvoir ecrire.
  it('depuis l\'accueil avec un serveur : le client et les articles choisis font une facture dans une affaire neuve', async () => {
    const ligne = (valeurs: string[], nom: string) => ({ id: nom, etat: 'Validee', groupe: '', precisions: '', nom, valeurs })
    const pont = installerFauxPont({
      'EcranFactures.DateDuJour': () => '2026-11-27',
      'EcranFactures.DemandeDe': () => ({ numero: '', client: '', mode: 'serveur', message: null, articles: [] }),
      'EcranGenere.Chercher': (code: unknown) => ({ mode: 'serveur', lignes: code === 'PROC_ARTICLE' ? [ligne(['PR', '801'], 'Extrait')] : code === 'PROC_GCLIENT' ? [ligne(['GAMMA'], 'Gamma Conseil')] : [] }),
      'EcranFactures.CreerDansAffaireNeuve': () => ({ fait: true, message: 'Facture n° V3-1 enregistrée pour Gamma Conseil, dans la nouvelle affaire 12.' }),
    })
    render(<EcranFactures />)
    const creer = await screen.findByRole('button', { name: 'Créer la facture' })
    expect((creer as HTMLButtonElement).disabled).toBe(true)
    fireEvent.change(screen.getByLabelText('Chercher : Client à facturer'), { target: { value: 'gamma' } })
    fireEvent.click(await screen.findByRole('button', { name: /Gamma Conseil/ }))
    fireEvent.change(screen.getByLabelText('Chercher un article du tarif'), { target: { value: 'extrait' } })
    fireEvent.click(await screen.findByRole('button', { name: /Extrait/ }))
    fireEvent.click(screen.getByRole('checkbox', { name: 'Imprimer la facture' }))
    await waitFor(() => expect((creer as HTMLButtonElement).disabled).toBe(false))
    fireEvent.click(creer)
    await screen.findByText(/dans la nouvelle affaire 12/)
    expect(pont.appels).toHaveBeenCalledWith('EcranFactures.CreerDansAffaireNeuve', 'GAMMA', '801 · Extrait', false, '', '')
  })

  // Objection du juge (lot 12) : depuis l'accueil, avec le serveur, la facture de demonstration s'affichait sans mention.
  it('depuis l\'accueil avec un serveur : la facture vide de RIG v2, rien de la démonstration', async () => {
    const pont = installerFauxPont({
      'EcranFactures.DateDuJour': () => '2026-11-27',
      'EcranFactures.DemandeDe': () => ({ numero: '', client: '', mode: 'serveur', message: null, articles: [] }),
    })
    const { container } = render(<EcranFactures />)
    await waitFor(() => expect(compte(container)).toBe('Aucun article'))
    expect(pont.appels).toHaveBeenCalledWith('EcranFactures.DemandeDe', null)
    expect(lignes(container)).toEqual([['Aucun article enregistré : choisissez le client et les articles ci-dessus.']])
    expect(valeur('N° de demande')).toBe('')
    expect(valeur('Abrégé')).toBe('—')
    expect(screen.queryByRole('note')).toBeNull()
    sansFactureNiEncaissement(container)
    sansRienDeLaDemo(container)
  })

  it('filtre rapide et sélection multiple : Tout cocher, Retirer/Remettre du total en lot, Copier et Exporter', async () => {
    const ecrire = vi.fn().mockResolvedValue(undefined)
    const avantClip = Object.getOwnPropertyDescriptor(navigator, 'clipboard')
    try {
      Object.defineProperty(navigator, 'clipboard', { configurable: true, value: { writeText: ecrire } })
      const { container } = ouvrir()
      const champ = screen.getByLabelText('Aller à un article…')

      // Filtre sur commentaire, code ou libelle.
      fireEvent.change(champ, { target: { value: 'gérant' } })
      expect(codes(container)).toEqual(['MOD02'])
      fireEvent.change(champ, { target: { value: 'inpi' } })
      expect(codes(container)).toEqual(['INP04'])
      fireEvent.change(champ, { target: { value: '' } })
      expect(codes(container)).toHaveLength(5)

      // Cocher 2 articles sans les retirer du total, puis Retirer du total en lot.
      fireEvent.click(screen.getByRole('checkbox', { name: "Cocher l'article IMM01" }))
      fireEvent.click(screen.getByRole('checkbox', { name: "Cocher l'article MOD02" }))
      expect(compte(container)).toBe('5 articles · total TTC 458,63 € · reste à encaisser 258,63 €')
      expect(screen.getByRole('checkbox', { name: 'Tout cocher' }).getAttribute('aria-checked')).toBe('mixed')
      expect(screen.queryByRole('button', { name: 'Remettre dans le total' })).toBeNull()

      fireEvent.click(screen.getByRole('button', { name: 'Retirer du total' }))
      expect(compte(container)).toBe('5 articles · 2 retirés · total TTC 101,06 € · reste à encaisser 0,00 €')
      expect(screen.queryByRole('button', { name: 'Retirer du total' })).toBeNull()

      fireEvent.click(screen.getByRole('button', { name: 'Copier' }))
      await waitFor(() => expect(ecrire).toHaveBeenCalledTimes(1))
      expect(ecrire.mock.calls[0]![0]).toContain('IMM01\tImmatriculation société')
      expect(screen.getByRole('button', { name: 'Exporter' })).toBeTruthy()

      fireEvent.click(screen.getByRole('button', { name: 'Remettre dans le total' }))
      expect(compte(container)).toBe('5 articles · total TTC 458,63 € · reste à encaisser 258,63 €')

      // Filtrer resserre la selection aux seuls articles visibles.
      fireEvent.change(champ, { target: { value: 'IMM01' } })
      await waitFor(() => expect(screen.getByRole('toolbar', { name: 'Actions sur la sélection' }).textContent).toContain('1sélectionnée'))
    } finally {
      if (avantClip) Object.defineProperty(navigator, 'clipboard', avantClip)
      else delete (navigator as { clipboard?: unknown }).clipboard
    }
  })
})
