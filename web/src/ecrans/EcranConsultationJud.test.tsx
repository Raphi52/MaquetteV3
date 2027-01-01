import { afterEach, describe, expect, it, onTestFinished, vi } from 'vitest'
import { cleanup, fireEvent, render, screen, within } from '@testing-library/react'
import { EcranConsultationJud } from './EcranConsultationJud'
import { installerFauxPont, retirerFauxPont } from '../test/faux-pont'
import { libellesZone, valeurAffichee } from '../test/zones'
import { contexteDossier } from '../test/dossier'
import type { ContexteDossierVue } from '../plan/types'

afterEach(() => { cleanup(); retirerFauxPont() })

/** Le presse-papiers et le téléchargement espionnés : ce que « Copier » et « Exporter » de la barre de sélection reçoivent. */
function espionnerCopieExport() {
  const copier = vi.fn().mockResolvedValue(undefined)
  Object.defineProperty(navigator, 'clipboard', { configurable: true, value: { writeText: copier } })
  const telecharger = vi.spyOn(HTMLAnchorElement.prototype, 'click').mockImplementation(() => {})
  const url = URL.createObjectURL
  const revoquer = URL.revokeObjectURL
  URL.createObjectURL = vi.fn(() => 'blob:test')
  URL.revokeObjectURL = vi.fn()
  onTestFinished(() => {
    delete (navigator as { clipboard?: unknown }).clipboard
    telecharger.mockRestore()
    URL.createObjectURL = url
    URL.revokeObjectURL = revoquer
  })
  return { copier, telecharger }
}

// La demonstration du pont (Pont/EcranConsultationJud.cs, Exemple), telle que le pont la serialise : les etats de RIG v2.
const exemple = {
  mode: 'demo', message: null, total: 4,
  lignes: [
    { affaire: '2026J00121', denomination: 'SARL BOULANGERIE DUVAL', etatDemat: 'Validé', etatTraitement: 'Accepté', typeRejet: '', creation: '2026-03-04', traitement: '2026-03-06', nbPieces: 12, anomalies: '', motifRejet: '', xml: '<enrolement num="2026J00121" />', dossier: '2024B00318' },
    { affaire: '2026J00134', denomination: 'SAS TRANSPORTS MARNE', etatDemat: 'Intégré avec succès', etatTraitement: 'En attente', typeRejet: '', creation: '2026-05-19', traitement: null, nbPieces: 5, anomalies: 'Piece 3 illisible', motifRejet: '', xml: '<enrolement num="2026J00134" />', dossier: '2024B00407' },
    { affaire: '2026J00140', denomination: 'EURL COIFFURE MARIE', etatDemat: 'Envoyé', etatTraitement: 'Refusé', typeRejet: 'Pièce manquante', creation: '2026-06-02', traitement: '2026-06-03', nbPieces: 3, anomalies: 'Acte de saisine absent du depot', motifRejet: 'Dossier incomplet', xml: '<enrolement num="2026J00140" />', dossier: '2023B01120' },
    { affaire: '2026J00155', denomination: 'SCI DU MOULIN', etatDemat: 'Intégré avec succès', etatTraitement: 'En attente', typeRejet: '', creation: '2026-07-21', traitement: null, nbPieces: 0, anomalies: 'Aucun flux recu', motifRejet: '', xml: '', dossier: '2025B00044' },
  ],
}

/** L'ecran monte, une fois les enrolements du pont arrives. */
async function ouvrir(ouvrirDossier = vi.fn(), vue: unknown = exemple, dossier: ContexteDossierVue | null = null,
                      autres: Record<string, (...args: unknown[]) => unknown> = {}) {
  const pont = installerFauxPont({ 'EcranConsultationJud.Vue': () => vue, ...autres })
  const rendu = render(<EcranConsultationJud ouvrirDossier={ouvrirDossier} dossier={dossier} />)
  await vi.waitFor(() => expect(pont.appels).toHaveBeenCalledWith('EcranConsultationJud.Vue'))
  await vi.waitFor(() => expect(rendu.container.querySelector('.rig-lm-synthese')!.textContent).not.toMatch(/^0 affaire/))
  return { pont, ouvrirDossier, ...rendu }
}

const espaces = (t: string | null | undefined) => (t ?? '').replace(/\s/g, ' ')
/** La phrase de synthese sous le titre de la liste : le compte, puis les en attente et les rejets. */
const synthese = (c: HTMLElement) => espaces(c.querySelector('.rig-lm-synthese')!.textContent)
const rangees = (c: HTMLElement) => [...c.querySelectorAll<HTMLTableRowElement>('tbody tr:not(.rig-lm-detail)')]

describe('EcranConsultationJud', () => {
  it('liste les quatre enrolements, une ligne par affaire, le rejete surligne ; le reste dans la ligne depliee', async () => {
    const { container } = await ouvrir()
    expect(container.querySelector('.rig-lm-titre')!.textContent).toBe('Enrolements')
    expect(synthese(container)).toBe('4 affaires · 2 en attente · 1 rejet')
    const lignes = rangees(container)
    expect(lignes).toHaveLength(4)
    const rejetee = lignes[2]!
    expect(rejetee.querySelector('.rig-lm-avatar')).toBeNull()
    expect(rejetee.querySelector('.rig-lm-identite__nom')!.textContent).toBe('EURL COIFFURE MARIE')
    expect(rejetee.querySelector('.rig-lm-identite__objet')!.textContent).toBe('2026J00140')
    const pastille = rejetee.querySelector('.rig-lm-pastille')!
    expect([pastille.textContent, pastille.className]).toEqual(['Envoyé', 'rig-lm-pastille rig-lm-t-bleu'])
    const etat = rejetee.querySelector('.rig-lm-etat')!
    expect([etat.textContent, etat.className]).toEqual(['Refusé', 'rig-lm-etat rig-lm-t-rouge'])
    expect([...rejetee.querySelectorAll('td')].slice(5, 7).map((td) => td.textContent)).toEqual(['02/06/2026', '3'])
    expect(rejetee.className).toBe('rig-table__ligne--alerte')
    expect(lignes[0]!.className).toBe('')

    // Type de rejet et date de traitement passent dans la ligne depliee par le chevron.
    fireEvent.click(within(rejetee).getByRole('button', { name: 'Deplier la ligne' }))
    const detail = rejetee.nextElementSibling!
    expect(detail.className).toBe('rig-lm-detail')
    expect(detail.querySelector('td')!.getAttribute('colspan')).toBe('8')
    expect([...detail.querySelectorAll('.rig-lm-champ')].map((c) => [
      c.querySelector('.rig-lm-champ__libelle')!.textContent, c.querySelector('.rig-lm-champ__valeur')!.textContent]))
      .toEqual([['Type de rejet', 'Pièce manquante'], ['Date traitement', '03/06/2026'], ['Dossier', '2023B01120'],
                ['Anomalies', 'Acte de saisine absent du depot']])
    expect(rejetee.className).toBe('rig-table__ligne--alerte rig-lm-ouverte')

    // Une affaire non traitee n'a pas de date de traitement.
    fireEvent.click(within(lignes[1]!).getByRole('button', { name: 'Deplier la ligne' }))
    const enAttente = lignes[1]!.nextElementSibling!
    expect(enAttente.querySelectorAll('.rig-lm-champ__valeur')[1]!.textContent).toBe('—')
    // Une ligne depliee a la fois.
    expect(container.querySelectorAll('.rig-lm-detail')).toHaveLength(1)
  })

  it('filtre par texte sans casse, par etat et par « Rejets uniquement »', async () => {
    const { container } = await ouvrir()
    fireEvent.change(screen.getByLabelText('Aller à une affaire…'), { target: { value: '  marne ' } })
    expect(synthese(container)).toBe('1 affaire · 1 en attente · 0 rejet')
    fireEvent.change(screen.getByLabelText('Aller à une affaire…'), { target: { value: '' } })

    fireEvent.change(screen.getByLabelText('État de traitement'), { target: { value: 'En attente' } })
    expect(synthese(container)).toBe('2 affaires · 2 en attente · 0 rejet')
    fireEvent.change(screen.getByLabelText('État de traitement'), { target: { value: '' } })

    fireEvent.click(screen.getByRole('button', { name: 'Rejets uniquement' }))
    expect(synthese(container)).toBe('1 affaire · 0 en attente · 1 rejet')
  })

  it('« Traitement jusqu\'au » ecarte les affaires non traitees', async () => {
    const { container } = await ouvrir()
    fireEvent.change(screen.getByLabelText('Traitement jusqu\'au'), { target: { value: '2026-12-31' } })
    expect(synthese(container)).toBe('2 affaires · 0 en attente · 1 rejet')
  })

  it('une ligne cliquee montre son detail ; la piece remonte le dossier, le XML se deplie', async () => {
    const ouvrirDossier = vi.fn()
    const { container } = await ouvrir(ouvrirDossier)
    expect(screen.queryByText(/Detail de/)).toBeNull()

    fireEvent.click(screen.getByText('2026J00140'))
    expect(screen.getByText('Détail de 2026J00140')).toBeTruthy()
    expect(valeurAffichee('Anomalies')).toBe('Acte de saisine absent du depot')
    expect(valeurAffichee('Motif de rejet')).toBe('Dossier incomplet')

    // « À saisir / À lire » (conv-2576) : une demande traitee se lit ; une demande en attente se saisit d'abord, puis se lit.
    expect(libellesZone('Détail de 2026J00140', 'à lire')).toEqual(['Anomalies', 'Motif de rejet'])
    expect(document.querySelector('.rig-eg-zone--saisir')).toBeNull()

    fireEvent.click(screen.getByRole('button', { name: 'Visualiser la pièce' }))
    expect(ouvrirDossier).toHaveBeenCalledWith('2023B01120')

    fireEvent.click(screen.getByText('2026J00134'))
    expect(libellesZone('Saisie de la demande', 'à saisir')).toEqual(['État traitement', 'Type rejet', 'Motif rejet'])
    fireEvent.change(screen.getByLabelText('État traitement'), { target: { value: 'A' } })
    expect(libellesZone('Saisie de la demande', 'à saisir')).toEqual(['État traitement'])
    expect(libellesZone('Détail de 2026J00134', 'à lire')).toEqual(['Anomalies', 'Motif de rejet'])
    fireEvent.click(screen.getByText('2026J00140'))

    expect(container.querySelector('pre.rig-code')).toBeNull()
    fireEvent.click(screen.getByRole('button', { name: 'Visualiser le XML' }))
    expect(container.querySelector('pre.rig-code')!.textContent).toBe('<enrolement num="2026J00140" />')
  })

  it('le chevron deplie sans choisir la ligne ; la ligne depliee et le menu « … » portent la piece et le XML', async () => {
    const ouvrirDossier = vi.fn()
    const { container } = await ouvrir(ouvrirDossier)
    const rangee = screen.getByText('SAS TRANSPORTS MARNE').closest('tr')!
    fireEvent.click(within(rangee).getByRole('button', { name: 'Deplier la ligne' }))
    expect(screen.queryByText(/Detail de/)).toBeNull()
    const detail = rangee.nextElementSibling as HTMLElement
    fireEvent.click(within(detail).getByRole('button', { name: 'Visualiser la pièce' }))
    expect(ouvrirDossier).toHaveBeenCalledWith('2024B00407')
    fireEvent.click(within(detail).getByRole('button', { name: 'Visualiser le XML' }))
    expect(screen.getByText('Détail de 2026J00134')).toBeTruthy()
    expect(container.querySelector('pre.rig-code')!.textContent).toBe('<enrolement num="2026J00134" />')

    fireEvent.click(screen.getByRole('button', { name: 'Actions de l\'affaire 2026J00121' }))
    expect(screen.getAllByRole('menuitem').map((m) => m.textContent)).toEqual(['Visualiser la pièce', 'Visualiser le XML', 'Déplier la ligne'])
    fireEvent.click(screen.getByRole('menuitem', { name: 'Visualiser la pièce' }))
    expect(ouvrirDossier).toHaveBeenLastCalledWith('2024B00318')
  })

  // Un seul champ pour un seul filtre (decision du plan des listes, lot 7) : « Aller a une affaire… » EST
  // l'ancien critere « Affaire / dossier ». S'il redevenait un second filtre pose sur la liste affichee, le
  // compte des vues (« Toutes 1 » ci-dessous) resterait a 4 et l'ancien champ de gauche reviendrait.
  it('« Aller à une affaire… » (Ctrl K) est le critere de texte : numero ou denomination, vues comprises ; Entree choisit l\'affaire restee seule', async () => {
    const { container } = await ouvrir()
    expect(screen.queryByLabelText('Affaire / dossier')).toBeNull()
    const champ = screen.getByLabelText('Aller à une affaire…')
    const touche = new KeyboardEvent('keydown', { key: 'k', ctrlKey: true, bubbles: true, cancelable: true })
    window.dispatchEvent(touche)
    expect(touche.defaultPrevented).toBe(true)
    expect(document.activeElement).toBe(champ)

    fireEvent.change(champ, { target: { value: 'moulin' } })
    expect(rangees(container).map((r) => r.querySelector('b')!.textContent)).toEqual(['SCI DU MOULIN'])
    expect(espaces(screen.getByRole('button', { name: /^Toutes/ }).textContent)).toBe('Toutes 1')
    fireEvent.keyDown(champ, { key: 'Enter' })
    expect(screen.getByText('Détail de 2026J00155')).toBeTruthy()

    // Le numero d'affaire est cherche ; le numero du dossier lie ne l'est pas (memes colonnes que le critere v2).
    fireEvent.change(champ, { target: { value: '2026j00140' } })
    expect(rangees(container).map((r) => r.querySelector('b')!.textContent)).toEqual(['EURL COIFFURE MARIE'])
    fireEvent.change(champ, { target: { value: '2023B01120' } })
    expect(screen.getByText('Aucune affaire ne répond à ces filtres.')).toBeTruthy()
  })

  it('les vues et les cartes posent les criteres d\'etat de gauche', async () => {
    const { container } = await ouvrir()
    const vues = () => [...container.querySelectorAll('.rig-lm-vue')].map((v) => [espaces(v.textContent), v.getAttribute('aria-pressed')])
    expect(vues()).toEqual([['Toutes 4', 'true'], ['En attente 2', 'false'], ['Rejets 1', 'false']])

    const groupe = screen.getByRole('group', { name: 'Vues' })
    fireEvent.click(within(groupe).getByRole('button', { name: 'En attente 2' }))
    expect((screen.getByLabelText('État de traitement') as HTMLSelectElement).value).toBe('En attente')
    expect(synthese(container)).toBe('2 affaires · 2 en attente · 0 rejet')

    fireEvent.click(within(groupe).getByRole('button', { name: 'Rejets 1' }))
    expect((screen.getByLabelText('État de traitement') as HTMLSelectElement).value).toBe('')
    expect(screen.getByRole('button', { name: 'Rejets uniquement' }).className).toBe('rig-bascule rig-bascule--actif')

    fireEvent.click(within(groupe).getByRole('button', { name: 'Toutes 4' }))
    expect(synthese(container)).toBe('4 affaires · 2 en attente · 1 rejet')

    // Cartes : la legende du traitement pose l'etat, la carte des rejets la bascule.
    const cartes = container.querySelectorAll('.rig-lm-carte')
    // Une carte a parts dit son total au survol ; « Rejets » et « En attente », deja des vues, n'ont pas de seconde puce.
    expect([...cartes].map((c) => espaces(c.querySelector('.rig-lm-carte__titre')!.textContent))).toEqual(['État de traitement', 'Dématérialisation'])
    expect([...cartes].map((c) => espaces((c as HTMLElement).title))).toEqual(['4 affaires', '1 validé sur 4'])
    expect([...cartes[0]!.querySelectorAll('.rig-lm-vue__nom')].map((p) => p.textContent)).not.toContain('En attente')
    fireEvent.click(cartes[0]!.querySelector('.rig-lm-part.rig-lm-t-vert')!)
    expect((screen.getByLabelText('État de traitement') as HTMLSelectElement).value).toBe('Accepté')
    expect(synthese(container)).toBe('1 affaire · 0 en attente · 0 rejet')
    fireEvent.click(cartes[0]!)
    expect((screen.getByLabelText('État de traitement') as HTMLSelectElement).value).toBe('')
    fireEvent.change(screen.getByLabelText('Aller à une affaire…'), { target: { value: 'rejets' } })
    fireEvent.keyDown(screen.getByLabelText('Aller à une affaire…'), { key: 'Tab' })
    expect(screen.getByRole('button', { name: 'Rejets uniquement' }).className).toBe('rig-bascule rig-bascule--actif')
  })

  it('le pied compte les affaires affichées, leurs pieces et les en attente', async () => {
    const { container } = await ouvrir()
    expect([...container.querySelectorAll('.rig-lm-pied > :not(.rig-lm-pied__source)')].map((e) => espaces(e.textContent)))
      .toEqual(['4 affaires affichées', 'Pièces 20', 'En attente 2'])
  })

  // fix-ok: mesure le 28/11/2026 (capture du lot 8 et EcranConsultationJud.tsx:130) -- « Anomalies » affichait « Non lu par RIG v3 » :
  // le serveur ne les calculait pas ; il les rend desormais avec le XML (AnomaliesEnrolement.cs), l'ecran les lit au choix d'une ligne.
  const AnomaliesLues = 'Pas de valeur trouvée pour la nature d\'affaire infogreffe : NC9\r\n'
    + 'La valeur n\'est pas paramétrée sous RIG pour la table CIVILITE et pour ce code XX ( - )'
  // La base du greffe (lot 6 du plan « RIG v3 100 % fonctionnel ») : le pont rend les enrolements de edi.EnrolementRecu, sans
  // pieces (flux entrant de la base EDI) : l'ecran le dit, il n'affiche ni 0 ni un champ vide. Le XML (RPJCE_FLUX) se lit A LA
  // DEMANDE, par l'id de l'enrolement, comme « Visualiser le XML » de la V2 ; avec lui, les ANOMALIES que le serveur y calcule comme la
  // V2 (lot 17 du plan « RIG v3 complet ») : choisir un enrolement les lit et les montre ; sans XML, le champ dit pourquoi.
  it('branche sur la base : ses enrolements, sans bandeau « exemple » ; pieces non lues, anomalies et XML lus a la demande', async () => {
    const base = {
      mode: 'serveur', message: null, total: 2,
      lignes: [
        { affaire: '2025J00412', denomination: 'ATELIER BANC', etatDemat: 'Validé', etatTraitement: 'Accepté', typeRejet: '', creation: '2025-03-10', traitement: '2025-03-11', nbPieces: null, anomalies: null, motifRejet: '', xml: null, dossier: '2025J00412', id: '1640001' },
        { affaire: 'R0001', denomination: 'Demande D0001', etatDemat: 'Intégré avec succès', etatTraitement: 'En attente', typeRejet: '', creation: '2025-03-12', traitement: null, nbPieces: null, anomalies: null, motifRejet: '', xml: null, dossier: '', id: '1640002' },
      ],
    }
    const xml = (id: unknown) => (id === '1640001'
      ? { mode: 'serveur', xml: '<demandeEnrolement><referenceDemande>715928</referenceDemande></demandeEnrolement>', message: null,
          anomalies: AnomaliesLues }
      : { mode: 'serveur', xml: null, message: 'Cet enrôlement n\'a pas de XML dans la base du greffe (RPJCE_FLUX vide).', anomalies: null })
    const { container, pont } = await ouvrir(vi.fn(), base, null, { 'EcranConsultationJud.Xml': xml })
    expect(synthese(container)).toBe('2 affaires · 1 en attente · 0 rejet')
    expect(container.textContent).not.toMatch(/exemple/i)
    expect(rangees(container)[0]!.querySelectorAll('td')[6]!.textContent).toBe('—')
    expect([...container.querySelectorAll('.rig-lm-pied > :not(.rig-lm-pied__source)')].map((e) => espaces(e.textContent)))
      .toEqual(['2 affaires affichées', 'Pièces —', 'En attente 1'])
    fireEvent.click(screen.getByText('2025J00412'))
    await vi.waitFor(() => expect(valeurAffichee('Anomalies')).toBe(AnomaliesLues))
    expect(container.textContent).not.toContain('Non lu par RIG v3 : la V2 les calcule')
    fireEvent.click(screen.getByRole('button', { name: 'Visualiser le XML' }))
    await vi.waitFor(() => expect(container.querySelector('pre.rig-code')!.textContent)
      .toBe('<demandeEnrolement><referenceDemande>715928</referenceDemande></demandeEnrolement>'))
    expect(pont.appels).toHaveBeenCalledWith('EcranConsultationJud.Xml', '1640001')
    // Le jumeau : un enrolement sans flux dit pourquoi, au lieu d'un XML vide.
    fireEvent.click(screen.getByText('R0001'))
    await vi.waitFor(() => expect(container.querySelector('pre.rig-code')!.textContent)
      .toBe('Cet enrôlement n\'a pas de XML dans la base du greffe (RPJCE_FLUX vide).'))
    expect(pont.appels).toHaveBeenCalledWith('EcranConsultationJud.Xml', '1640002')
    expect(valeurAffichee('Anomalies')).toBe('Cet enrôlement n\'a pas de XML dans la base du greffe (RPJCE_FLUX vide).')
  })

  it('base en panne : le motif et aucune ligne, jamais la demonstration', async () => {
    const pont = installerFauxPont({ 'EcranConsultationJud.Vue': () => ({ mode: 'erreur', message: 'La base du greffe 3801 ne répond pas.', total: 0, lignes: [] }) })
    const { container } = render(<EcranConsultationJud ouvrirDossier={vi.fn()} />)
    await vi.waitFor(() => expect(pont.appels).toHaveBeenCalledWith('EcranConsultationJud.Vue'))
    await screen.findByText(/La base du greffe 3801 ne répond pas/)
    expect(rangees(container)).toHaveLength(1)
    expect(screen.getByText('Aucune affaire ne répond à ces filtres.')).toBeTruthy()
    expect(screen.queryByText('SARL BOULANGERIE DUVAL')).toBeNull()
  })
})

// Ouvert depuis la page d'une affaire judiciaire : cherchee par son numero dans
// « Aller a une affaire… », l'ancien critere « Affaire / dossier » (plan « Vue du dossier », lot 2).
describe('EcranConsultationJud : sélection multiple', () => {
  it('« Tout cocher » coche les affichées ; un filtre resserre la sélection ; Copier et Exporter portent les cochées', async () => {
    const { container } = await ouvrir()
    const { copier, telecharger } = espionnerCopieExport()
    fireEvent.click(screen.getByRole('checkbox', { name: 'Tout cocher' }))
    expect(screen.getByRole('toolbar', { name: 'Actions sur la sélection' }).textContent).toContain('4sélectionnées')
    // Cocher ne choisit pas la ligne : pas de detail ouvert.
    expect(container.textContent).not.toContain('Detail de')
    fireEvent.click(screen.getByRole('button', { name: 'Rejets uniquement' }))
    await vi.waitFor(() => expect(screen.getByRole('toolbar', { name: 'Actions sur la sélection' }).textContent).toContain('1sélectionnée'))
    fireEvent.click(screen.getByRole('button', { name: 'Copier' }))
    await vi.waitFor(() => expect(copier).toHaveBeenCalledTimes(1))
    expect(String(copier.mock.calls[0]![0]).split('\r\n')[1]).toBe(
      '2026J00140\tEURL COIFFURE MARIE\tEnvoyé\tRefusé\tPièce manquante\t02/06/2026\t03/06/2026\t3\t2023B01120')
    fireEvent.click(screen.getByRole('button', { name: 'Exporter' }))
    expect(telecharger).toHaveBeenCalledTimes(1)
    // Aucune cochée en attente : « Traiter » est grisé.
    expect((screen.getByRole('button', { name: 'Traiter (0)' }) as HTMLButtonElement).disabled).toBe(true)
  })

  it('accepte une affaire de la base : la proposition du serveur remplit les champs, ce que l\'agent change part avec « Valider »', async () => {
    const enBase = { mode: 'serveur', message: null, total: 1, lignes: [
      { affaire: 'R0001', denomination: 'Demande D0001', etatDemat: 'Intégré avec succès', etatTraitement: 'En attente', typeRejet: '', creation: '2025-03-12', traitement: null, nbPieces: null, anomalies: null, motifRejet: '', xml: null, dossier: '', id: '1640002' },
      { affaire: 'R0002', denomination: 'Demande D0002', etatDemat: 'Intégré avec succès', etatTraitement: 'En attente', typeRejet: '', creation: '2025-03-13', traitement: null, nbPieces: null, anomalies: null, motifRejet: '', xml: null, dossier: '', id: '1640003' },
    ] }
    const cle = (champ: string) => `Saisie de la demande › ${champ}`
    const accepter = vi.fn((_id: unknown, saisie: unknown, verifier: unknown) => verifier
      ? { fait: false, controlesPasses: true, message: 'Frais tarifés de 42,80 € TTC pour CABINET BANC.', sansEcrivain: false, ids: [],
          propositions: { [cle('Code affaire')]: '01', [cle('Nature affaire')]: '50A', [cle('Client à facturer')]: 'WWBANC', [cle('Mode de facturation')]: 'Tarifer', [cle('Articles')]: '24-JGT x 1', [cle("Date de l'acte")]: '2025-03-10', [cle("Déposant de l'assignation")]: 'BANC' } }
      : { fait: true, message: `Accepté (${JSON.stringify(saisie)})`, sansEcrivain: false, ids: ['1640002'] })
    const { container } = await ouvrir(vi.fn(), enBase, null, {
      'EcranConsultationJud.Xml': () => ({ mode: 'serveur', xml: '<x/>', message: null, anomalies: '' }), 'EcranConsultationJud.Accepter': accepter })
    const ouvrirAffaire = (nom: string) => fireEvent.click(rangees(container).find((r) => r.textContent!.includes(nom))!)
    ouvrirAffaire('R0001')
    expect(accepter).not.toHaveBeenCalled()
    fireEvent.change(screen.getByLabelText('État traitement'), { target: { value: 'A' } })
    await vi.waitFor(() => expect((screen.getByLabelText('Articles') as HTMLTextAreaElement).value).toBe('24-JGT x 1'))
    expect((screen.getByLabelText('Client à facturer') as HTMLInputElement).value).toBe('WWBANC')
    expect((screen.getByLabelText('Mode de facturation') as HTMLSelectElement).value).toBe('Tarifer')
    expect(screen.getByText('Frais tarifés de 42,80 € TTC pour CABINET BANC.')).toBeTruthy()

    expect([(screen.getByLabelText("Date de l'acte") as HTMLInputElement).value, (screen.getByLabelText("Déposant de l'assignation") as HTMLInputElement).value]).toEqual(['2025-03-10', 'BANC'])

    // Ce qui est saisi pour une affaire ne passe pas a la suivante : son client et sa date d'acte seraient ceux d'un autre.
    ouvrirAffaire('R0002')
    fireEvent.change(screen.getByLabelText('Client à facturer'), { target: { value: 'AUTRE' } })
    fireEvent.change(screen.getByLabelText("Date de l'acte"), { target: { value: '2025-01-01' } })
    ouvrirAffaire('R0001')
    await vi.waitFor(() => expect((screen.getByLabelText('Client à facturer') as HTMLInputElement).value).toBe('WWBANC'))
    fireEvent.change(screen.getByLabelText("Date de l'acte"), { target: { value: '2025-03-01' } })
    fireEvent.change(screen.getByLabelText('Mode de facturation'), { target: { value: 'Facturer' } })
    fireEvent.change(screen.getByLabelText('Demande de provision'), { target: { value: '1' } })
    fireEvent.click(screen.getByRole('button', { name: 'Valider' }))
    await vi.waitFor(() => expect(accepter).toHaveBeenCalledWith('1640002',
      { code: '', nature: '', client: '', mode: 'Facturer', articles: '', provision: true, dateActe: '2025-03-01', deposant: '' }, false))
  })

  it('« Traiter » en lot : confirmé, il écrit la saisie de la demande sur chaque cochée en attente, puis relit', async () => {
    const traiter = vi.fn(() => ({ fait: true, sansEcrivain: false, ids: [], message: 'Traité.' }))
    const { pont } = await ouvrir(vi.fn(), exemple, null, { 'EcranConsultationJud.Traiter': traiter })
    fireEvent.click(screen.getByRole('checkbox', { name: 'Tout cocher' }))
    fireEvent.click(screen.getByRole('button', { name: 'Traiter (2)' }))
    const question = screen.getByRole('alertdialog', { name: 'Confirmer « Traiter »' })
    expect(question.textContent).toContain('Traiter 2 affaire(s) en attente : Refusé (Manque pièce) ?')
    expect(traiter).not.toHaveBeenCalled()
    fireEvent.click(within(question).getByRole('button', { name: 'Oui' }))
    await vi.waitFor(() => expect(traiter).toHaveBeenCalledTimes(2))
    expect(traiter.mock.calls.map((c) => [...(c as unknown[])])).toEqual([['', 'R', 'MQPIECE', ''], ['', 'R', 'MQPIECE', '']])
    expect((await screen.findByRole('status')).textContent).toContain('Traitement en lot : 2 affaire(s) traitée(s) sur 2.')
    await vi.waitFor(() => expect(pont.appels.mock.calls.filter((c) => c[0] === 'EcranConsultationJud.Vue').length).toBe(2))
  })
})

describe('EcranConsultationJud ouvert depuis une affaire', () => {
  it('ne montre qu\'elle, le critere deja rempli ; sans affaire, les quatre', async () => {
    const avec = await ouvrir(vi.fn(), exemple, contexteDossier({ numero: '2026J00134', type: 'JUD' }))
    expect(synthese(avec.container)).toBe('1 affaire · 1 en attente · 0 rejet')
    expect(screen.getByText('SAS TRANSPORTS MARNE')).toBeTruthy()
    expect((screen.getByLabelText('Aller à une affaire…') as HTMLInputElement).value).toBe('2026J00134')
    avec.unmount()
    retirerFauxPont()

    const sans = await ouvrir(vi.fn(), exemple, null)
    expect(synthese(sans.container)).toBe('4 affaires · 2 en attente · 1 rejet')
    expect((screen.getByLabelText('Aller à une affaire…') as HTMLInputElement).value).toBe('')
  })
})
