import { afterEach, describe, expect, it, vi } from 'vitest'
import { cleanup, fireEvent, render, screen, waitFor, within } from '@testing-library/react'
import { EcranArrivee, type LigneArrivee, type VueArrivee } from './EcranArrivee'
import { oublierVuesDeSession } from '../composants/ListeModerne'
import { installerFauxPont, retirerFauxPont } from '../test/faux-pont'
import { proc } from '../test/plan'
import { Aiguillage } from '../plan/Aiguillage'
import type { GestePlan } from '../plan/types'

afterEach(() => { cleanup(); retirerFauxPont(); oublierVuesDeSession() })

// Le filtre vit dans Pont/EcranArrivee.cs (execute par tests/SaisieCheck et
// SimuEdiCheck). Ici : une arrivee mene a SA demande, une arrivee sans demande
// ne mene nulle part et se distingue.
const ligne = (numero: string, numDemande: string, numerise: boolean): LigneArrivee => ({
  numero, horodatage: '09/09/2026 08:12', modeLisible: 'Poste', nom: 'SCI DU PARC', references: 'REF',
  case: '12', paiementJoint: true, numDemande, typeDemande: 'IMMAT', utilisateur: 'R. VILAIN', numerise, attestation: false,
})

const vue = (): VueArrivee => ({
  modes: [{ code: 'POSTE', libelle: 'Poste' }, { code: 'EDI', libelle: 'Edi' }],
  lignes: [ligne('A1', '004176', true), ligne('A2', '', false)], total: 9, aNumeriser: 1,
})

const rangees = (c: HTMLElement) => [...c.querySelectorAll('tbody tr:not(.rig-lm-detail)')]

describe('EcranArrivee', () => {
  it('une arrivée rattachée ouvre sa demande, une arrivée sans demande reste inerte', async () => {
    installerFauxPont({ 'EcranArrivee.Trouver': vue })
    const ouvrirDemande = vi.fn()
    const { container } = render(<EcranArrivee ouvrirDemande={ouvrirDemande} />)

    fireEvent.click(await screen.findByText('A1'))
    expect(ouvrirDemande).toHaveBeenCalledWith('004176')

    const sans = rangees(container)[1]!
    expect(sans.className).toBe('rig-table__ligne--alerte rig-table__ligne--inerte')
    expect(sans.getAttribute('title')).toBe('Aucune demande rattachée à cette arrivée')
    expect(sans.querySelector('.rig-table__sans')!.textContent).toBe('non rattachée')
    fireEvent.click(sans)
    expect(ouvrirDemande).toHaveBeenCalledTimes(1)
  })

  // TRA-005 CA06 (lot 48 du plan-78e3a1ea) : le clic sur une arrivee ouvre SA DEMANDE. Monte par l'aiguillage reel, comme dans
  // l'application : le plan de travail recoit « ouvrirDemande » et le n° de la demande, jamais « ouvrirNumero » (l'ouverture d'un DOSSIER,
  // qui cherchait D2635600005 parmi les dossiers de la base et affichait « Dossier introuvable »). Contre-epreuve : l'ancien ouvrir remis
  // (ouvrirDossier -> plan('ouvrirNumero')), ce test rougit.
  it('TRA-005 CA06 : le clic sur une arrivée ouvre sa demande (« ouvrirDemande »), jamais un dossier', async () => {
    installerFauxPont({ 'EcranArrivee.Trouver': (): VueArrivee => ({
      ...vue(), mode: 'serveur', message: null,
      lignes: [ligne('A2635600005', 'D2635600005', false), ligne('A2635600006', '', false)],
    }) })
    const plan = vi.fn<GestePlan>()
    const { container } = render(<Aiguillage proc={proc({ code: 'PROC_ARRIVEE', libelle: 'Arrivée du courrier' })} plan={plan} />)

    fireEvent.click(await screen.findByText('A2635600005'))
    expect(plan.mock.calls).toEqual([['ouvrirDemande', 'D2635600005']])

    // L'action « Ouvrir la demande » de la ligne depliee : la meme ouverture.
    fireEvent.click(screen.getAllByRole('button', { name: 'Déplier la ligne' })[0]!)
    fireEvent.click(screen.getByRole('button', { name: 'Ouvrir la demande' }))
    expect(plan.mock.calls).toEqual([['ouvrirDemande', 'D2635600005'], ['ouvrirDemande', 'D2635600005']])

    // Jumeau : une arrivee sans demande reste sans action.
    fireEvent.click(rangees(container)[1]!)
    expect(plan.mock.calls).toHaveLength(2)
    expect(plan.mock.calls.some(([geste]) => geste === 'ouvrirNumero')).toBe(false)
  })

  it('les modes viennent du pont, et le mode choisi lui est renvoyé', async () => {
    const pont = installerFauxPont({ 'EcranArrivee.Trouver': vue })
    render(<EcranArrivee ouvrirDemande={vi.fn()} />)
    await screen.findByText('A1')
    fireEvent.change(screen.getByLabelText(/Mode d/), { target: { value: 'EDI' } })
    await waitFor(() => expect((pont.appels.mock.lastCall![1] as { critMode: string }).critMode).toBe('EDI'))
  })
})

describe('EcranArrivee en liste moderne', () => {
  it('une ligne par arrivée : expéditeur, mode en pastille, numérisation en point ; la tete en fait la synthèse', async () => {
    installerFauxPont({ 'EcranArrivee.Trouver': vue })
    const { container } = render(<EcranArrivee ouvrirDemande={vi.fn()} />)
    await screen.findByText('A1')
    expect(container.querySelector('.rig-lm-synthese')!.textContent).toBe('2 affichée(s) sur 9 · 1 à numériser · 2 avec paiement')
    const [rattachee, sans] = rangees(container)
    expect(rattachee!.querySelector('.rig-lm-identite__nom')!.textContent).toBe('SCI DU PARC')
    expect(rattachee!.querySelector('.rig-lm-identite__objet')!.textContent).toBe('IMMAT · A1')
    expect(rattachee!.querySelector('.rig-lm-pastille')!.className).toBe('rig-lm-pastille rig-lm-t-bleu')
    // Une pastille coupee se lit entiere au survol (capture orange du 25/11 : « Recoi », « Taxi-(… »).
    // Faux si : la cellule du mode n'a pas d'infobulle, ou porte autre chose que le libelle affiche.
    expect(rattachee!.querySelector('.rig-lm-pastille')!.closest('td')!.getAttribute('title')).toBe('Poste')
    expect(rattachee!.querySelector('.rig-lm-etat')!.textContent).toBe('faite')
    expect(sans!.querySelector('.rig-lm-etat')!.className).toBe('rig-lm-etat rig-lm-t-orange')
    expect(sans!.querySelector('.rig-lm-etat')!.textContent).toBe('a faire')
    expect(container.querySelector('.rig-lm-pied')!.textContent)
      .toBe('2 arrivées affichéesÀ numériser 1Paiement joint 2Clic sur une arrivée pour ouvrir sa demande.')
  })

  it('le chevron deplie la ligne sans l\'ouvrir ; « Ouvrir la demande » est grisé pour une arrivée sans demande', async () => {
    installerFauxPont({ 'EcranArrivee.Trouver': vue })
    const ouvrirDemande = vi.fn()
    const { container } = render(<EcranArrivee ouvrirDemande={ouvrirDemande} />)
    await screen.findByText('A1')
    fireEvent.click(screen.getAllByRole('button', { name: 'Déplier la ligne' })[1]!)
    expect(ouvrirDemande).not.toHaveBeenCalled()
    expect([...container.querySelectorAll('tr.rig-lm-detail .rig-lm-champ')].map((c) => c.textContent)).toEqual([
      'N° ArrivéeA2', 'RéférencesREF', 'Case12', 'Paiement jointoui', 'Type de demandeIMMAT', 'Utilisateur désignéR. VILAIN', 'Attestationnon'])
    expect((screen.getByRole('button', { name: 'Ouvrir la demande' }) as HTMLButtonElement).disabled).toBe(true)

    fireEvent.click(screen.getAllByRole('button', { name: 'Déplier la ligne' })[0]!)
    fireEvent.click(screen.getByRole('button', { name: 'Ouvrir la demande' }))
    expect(ouvrirDemande).toHaveBeenCalledWith('004176')
  })

  it('« Aller à une arrivée… » filtre la liste affichée ; Entrée ouvre la demande de la seule restante', async () => {
    const pont = installerFauxPont({ 'EcranArrivee.Trouver': vue })
    const ouvrirDemande = vi.fn()
    const { container } = render(<EcranArrivee ouvrirDemande={ouvrirDemande} />)
    await screen.findByText('A1')
    const appelsAvant = pont.appels.mock.calls.length
    const champ = screen.getByRole('textbox', { name: 'Aller à une arrivée…' })
    fireEvent.change(champ, { target: { value: '004176' } })
    expect(rangees(container)).toHaveLength(1)
    expect(pont.appels.mock.calls.length).toBe(appelsAvant)
    fireEvent.keyDown(champ, { key: 'Enter' })
    expect(ouvrirDemande).toHaveBeenCalledWith('004176')
    // Sans accents, comme l'ecran modele : « réf » trouve les references « REF ».
    fireEvent.change(champ, { target: { value: 'réf' } })
    expect(rangees(container)).toHaveLength(2)
    fireEvent.change(champ, { target: { value: 'zzz' } })
    expect(screen.getByText('Aucune des 2 arrivées ne contient « zzz ».')).toBeTruthy()
  })

  it('les vues et les cartes posent les critères existants (mode, reste à numériser, paiement)', async () => {
    const pont = installerFauxPont({ 'EcranArrivee.Trouver': vue })
    const { container } = render(<EcranArrivee ouvrirDemande={vi.fn()} />)
    await screen.findByText('A1')
    await waitFor(() => expect(screen.getByRole('button', { name: 'Toutes 2' }).getAttribute('aria-pressed')).toBe('true'))

    fireEvent.click(screen.getByRole('button', { name: 'Teletransmises 2' }))
    await waitFor(() => expect(pont.appels.mock.lastCall![1]).toMatchObject({ critMode: 'EDI', critNonNumerise: false }))
    expect((screen.getByLabelText(/^Mode d/) as HTMLSelectElement).value).toBe('EDI')

    const carte = (titre: string) => [...container.querySelectorAll('.rig-lm-carte')]
      .find((c) => c.querySelector('.rig-lm-carte__titre')!.textContent === titre) as HTMLElement
    // « Reste a numeriser » est deja une vue : pas une seconde puce. Ecrit dans la barre, il s'ajoute au mode pose.
    expect(carte('Reste à numériser')).toBeUndefined()
    fireEvent.change(screen.getByLabelText('Aller à une arrivée…'), { target: { value: 'reste' } })
    fireEvent.keyDown(screen.getByLabelText('Aller à une arrivée…'), { key: 'Tab' })
    await waitFor(() => expect(pont.appels.mock.lastCall![1]).toMatchObject({ critMode: 'EDI', critNonNumerise: true }))
    expect(screen.getByRole('button', { name: 'Reste à numériser' }).className).toBe('rig-bascule rig-bascule--actif')
    // La carte des modes, filtree sur EDI, se vide d'un clic.
    fireEvent.click(carte('Modes d\'arrivée'))
    await waitFor(() => expect(pont.appels.mock.lastCall![1]).toMatchObject({ critMode: '' }))
    fireEvent.click(carte('Modes d\'arrivée').querySelector('.rig-lm-part')!)
    await waitFor(() => expect(pont.appels.mock.lastCall![1]).toMatchObject({ critMode: 'POSTE' }))
    fireEvent.change(screen.getByLabelText('Aller à une arrivée…'), { target: { value: 'paiement' } })
    fireEvent.keyDown(screen.getByLabelText('Aller à une arrivée…'), { key: 'Tab' })
    await waitFor(() => expect(pont.appels.mock.lastCall![1]).toMatchObject({ critPaiement: true }))
  })

  it('chaque mode courant de dbo.MODE_ARRIVEE a sa propre teinte de pastille ; « Autre » reste gris', async () => {
    // Libelles lus dans dbo.MODE_ARRIVEE (Metier/JeuDemo.cs, ModesArrivee), tels que le pont les rend
    // en modeLisible. Faux si : deux modes partagent une teinte (« Recommande » vert comme « Accueil »),
    // ou un libelle n'est plus reconnu et tombe au gris (« e-Mail » ecrit « E-mail »).
    const courants = ['Accueil', 'Poste', 'Recommande', 'Edi', 'e-Mail']
    installerFauxPont({ 'EcranArrivee.Trouver': (): VueArrivee => ({
      modes: [], total: courants.length + 1, aNumeriser: 0,
      lignes: [...courants, 'Autre'].map((m, i) => ({ ...ligne(`A${i}`, '', true), modeLisible: m })),
    }) })
    const { container } = render(<EcranArrivee ouvrirDemande={vi.fn()} />)
    await screen.findByText('A5')
    const teintes = rangees(container).map((r) => r.querySelector('.rig-lm-pastille')!.className)
    const [autre] = teintes.splice(courants.length)
    expect(teintes).not.toContain('rig-lm-pastille rig-lm-t-gris')
    expect(new Set(teintes).size).toBe(courants.length)
    expect(autre).toBe('rig-lm-pastille rig-lm-t-gris')
  })
})

// D'ou vient le courrier (plan « RIG v3 100 % fonctionnel », lot 17) : la base du greffe sans mention, la demonstration
// marquee « exemple », une panne dite sans aucune ligne (Pont/LectureEcranMain.cs).
describe('EcranArrivee et la base du greffe', () => {
  const exemple = (c: HTMLElement) => c.querySelector('.rig-tcw__exemple')

  it('un courrier lu en base : aucune mention « exemple »', async () => {
    installerFauxPont({ 'EcranArrivee.Trouver': (): VueArrivee => ({ ...vue(), mode: 'serveur', message: null }) })
    const { container } = render(<EcranArrivee ouvrirDemande={vi.fn()} />)
    await waitFor(() => expect(rangees(container)).toHaveLength(2))
    expect(exemple(container)).toBeNull()
    expect(screen.queryByRole('alert')).toBeNull()
  })

  it('la démonstration (sans serveur) porte la mention « exemple »', async () => {
    installerFauxPont({ 'EcranArrivee.Trouver': (): VueArrivee => ({ ...vue(), mode: 'demo', message: null }) })
    const { container } = render(<EcranArrivee ouvrirDemande={vi.fn()} />)
    await waitFor(() => expect(exemple(container)?.textContent).toBe('exemple'))
  })

  // « Enregistrer un pli » (PROC_ARRIVEE de RIG v2 : le pli et ses demandes, ecrits d'un geste par le serveur, PlisArrivee.cs ; TRA-004,
  // lot 6 du plan-78e3a1ea). Faux si : le pli saisi (mode, date, demandes) ne va pas au pont tel quel, la liste n'est pas RELUE sur le
  // numero d'arrivee donne, la case « Numerisation » reste ouverte a un type qui ne l'a pas, ou un refus ferme la saisie sans le dire.
  const choix = () => ({ mode: 'serveur', message: null,
    types: [{ reference: 'IMMAT', nom: 'Immatriculation', numerisation: true }, { reference: 'CERTIREG', nom: 'Acte authentique', numerisation: false }],
    agents: [{ idV2: 101, nom: 'BANC Agent' }] })

  it('TRA-004 CA08 : le pli saisi a l\'écran (mode, date, deux demandes, numérisation et attestation) va au pont ; la liste est relue sur son numéro', async () => {
    const pont = installerFauxPont({
      'EcranArrivee.Trouver': vue,
      'EcranArrivee.Choix': choix,
      'EcranArrivee.EnregistrerPli': () => ({ fait: true, message: 'Pli n°A2635400001 enregistré (Courrier, 20/12/2026) : 2 demandes créées.',
        sansEcrivain: false, ids: ['A2635400001', 'D2600000001', 'D2600000002', 'D2600000003'],
        editions: [{ document: 'Attestation provisoire de dépôt', destinataire: 'SCI DU PARC', file: '', etat: 'à extraire', idEdition: 7 }] }),
    })
    render(<EcranArrivee ouvrirDemande={vi.fn()} />)
    await screen.findByText('A1')
    fireEvent.click(screen.getByRole('button', { name: 'Enregistrer un pli' }))
    await waitFor(() => expect(screen.getAllByRole('option', { name: 'Immatriculation' }).length).toBe(1))
    fireEvent.change(screen.getByLabelText('Mode du pli'), { target: { value: 'EDI' } })
    fireEvent.change(screen.getByLabelText('Date du pli'), { target: { value: '2026-12-18' } })
    fireEvent.change(screen.getByLabelText('Type de la demande 1'), { target: { value: 'IMMAT' } })
    fireEvent.change(screen.getByLabelText('Nom de la demande 1'), { target: { value: 'SCI DU PARC' } })
    fireEvent.click(screen.getByLabelText('Numérisation de la demande 1'))
    fireEvent.change(screen.getByLabelText('Utilisateur désigné de la demande 1'), { target: { value: '101' } })
    fireEvent.click(screen.getByLabelText('Attestation de dépôt de la demande 1'))
    fireEvent.click(screen.getByRole('button', { name: 'Ajouter une demande' }))
    fireEvent.change(screen.getByLabelText('Type de la demande 2'), { target: { value: 'CERTIREG' } })
    fireEvent.change(screen.getByLabelText('Nom de la demande 2'), { target: { value: 'ACTE DUPONT' } })
    fireEvent.change(screen.getByLabelText('Dossier de la demande 2'), { target: { value: '2020B00030' } })
    fireEvent.click(screen.getByRole('button', { name: 'Enregistrer' }))
    expect((await screen.findByRole('status')).textContent).toBe('Pli n°A2635400001 enregistré (Courrier, 20/12/2026) : 2 demandes créées.')
    expect(pont.appels.mock.calls.find((a) => a[0] === 'EcranArrivee.EnregistrerPli')![1]).toEqual({ mode: 'EDI', date: '2026-12-18', demandes: [
      { typeDemande: 'IMMAT', nom: 'SCI DU PARC', dossier: '', numerisation: true, utilisateurDesigne: '101', attestationDepot: true },
      { typeDemande: 'CERTIREG', nom: 'ACTE DUPONT', dossier: '2020B00030', numerisation: false, utilisateurDesigne: '', attestationDepot: false },
    ] })
    await waitFor(() => expect((pont.appels.mock.lastCall![1] as { critNumArrivee: string }).critNumArrivee).toBe('A2635400001'))
    expect(screen.queryByLabelText('Mode du pli')).toBeNull()
    // Les editions que le pli met dans la file : le tableau des editions (pas encore produites).
    expect(within(screen.getByRole('table', { name: 'Éditions mises dans la file' })).getByText('Attestation provisoire de dépôt')).toBeTruthy()
  })

  it('TRA-004 CA08 jumeau : la numérisation est grisée pour un type qui ne l\'ouvre pas ; un pli refuse garde la saisie ouverte avec le motif', async () => {
    const pont = installerFauxPont({
      'EcranArrivee.Trouver': vue,
      'EcranArrivee.Choix': choix,
      'EcranArrivee.EnregistrerPli': () => ({ fait: false, message: '« Nom de la demande » est obligatoire (demande n°1 du pli).', sansEcrivain: false, ids: [] }),
    })
    render(<EcranArrivee ouvrirDemande={vi.fn()} />)
    await screen.findByText('A1')
    fireEvent.click(screen.getByRole('button', { name: 'Enregistrer un pli' }))
    await waitFor(() => expect(screen.getAllByRole('option', { name: 'Acte authentique' }).length).toBe(1))
    expect(screen.getByLabelText<HTMLInputElement>('Numérisation de la demande 1').disabled).toBe(true)
    fireEvent.change(screen.getByLabelText('Type de la demande 1'), { target: { value: 'CERTIREG' } })
    expect(screen.getByLabelText<HTMLInputElement>('Numérisation de la demande 1').disabled).toBe(true)
    fireEvent.change(screen.getByLabelText('Type de la demande 1'), { target: { value: 'IMMAT' } })
    expect(screen.getByLabelText<HTMLInputElement>('Numérisation de la demande 1').disabled).toBe(false)
    fireEvent.click(screen.getByRole('button', { name: 'Enregistrer' }))
    expect((await screen.findByRole('alert')).textContent).toBe('Refus « Nom de la demande » est obligatoire (demande n°1 du pli).')
    // Sans PTT dans la liste des modes, le mode propose est le premier (POSTE).
    expect((pont.appels.mock.calls.find((a) => a[0] === 'EcranArrivee.EnregistrerPli')![1] as { mode: string }).mode).toBe('POSTE')
    expect(screen.getByLabelText('Mode du pli')).toBeTruthy()
  })

  // « Editer le registre » (TRA-005) : les criteres AFFICHES vont au pont, le registre produit se visualise en PDF.
  it('TRA-005 CA05 : Éditer le registre envoie les filtres de la liste ; le registre produit s\'ouvre par Visualiser', async () => {
    const pont = installerFauxPont({
      'EcranArrivee.Trouver': vue,
      'EcranArrivee.Registre': () => ({ fait: true, message: 'Registre des arrivées produit : 2 arrivées, 1 page.', sansEcrivain: false, ids: ['12'],
        editions: [{ document: 'Registre des arrivées', destinataire: 'Document interne', file: '', etat: 'émise', idEdition: 12, produite: true }] }),
      'EcranGenere.OuvrirEdition': () => ({ mode: 'pdf', message: null, document: { type: 'application/pdf', pages: [btoa('%PDF-1.4')], motif: null } }),
    })
    globalThis.URL.createObjectURL ??= () => 'blob:registre'
    globalThis.URL.revokeObjectURL ??= () => {}
    render(<EcranArrivee ouvrirDemande={vi.fn()} />)
    await screen.findByText('A1')
    fireEvent.click(screen.getByRole('button', { name: 'Paiement joint' }))
    fireEvent.click(screen.getByRole('button', { name: 'Éditer le registre' }))
    expect((await screen.findByRole('status')).textContent).toBe('Registre des arrivées produit : 2 arrivées, 1 page.')
    expect((pont.appels.mock.calls.find((a) => a[0] === 'EcranArrivee.Registre')![1] as { critPaiement: boolean }).critPaiement).toBe(true)
    fireEvent.click(screen.getByRole('button', { name: 'Visualiser' }))
    await waitFor(() => expect(document.querySelector('iframe[title="Document — Registre des arrivées"]')).not.toBeNull())
  })

  it('TRA-005 CA05 jumeau : sans arrivée trouvée, le bouton est grisé ; un registre refuse dit son motif sans document', async () => {
    installerFauxPont({
      'EcranArrivee.Trouver': (): VueArrivee => ({ ...vue(), lignes: [] }),
      'EcranArrivee.Registre': () => ({ fait: false, message: 'Aucune arrivée ne répond à ces filtres : aucun registre n’est produit.', sansEcrivain: false, ids: [] }),
    })
    render(<EcranArrivee ouvrirDemande={vi.fn()} />)
    await screen.findByText('Aucune arrivée ne répond à ces filtres.')
    expect(screen.getByRole<HTMLButtonElement>('button', { name: 'Éditer le registre' }).disabled).toBe(true)
    cleanup()
    installerFauxPont({
      'EcranArrivee.Trouver': vue,
      'EcranArrivee.Registre': () => ({ fait: false, message: 'Le serveur refuse.', sansEcrivain: false, ids: [] }),
    })
    render(<EcranArrivee ouvrirDemande={vi.fn()} />)
    await screen.findByText('A1')
    fireEvent.click(screen.getByRole('button', { name: 'Éditer le registre' }))
    expect((await screen.findByRole('alert')).textContent).toBe('Refus Le serveur refuse.')
    expect(screen.queryByRole('table', { name: 'Éditions mises dans la file' })).toBeNull()
  })

  it('une base qui ne répond pas : son motif, et aucune arrivée', async () => {
    installerFauxPont({ 'EcranArrivee.Trouver': (): VueArrivee => ({
      modes: [], lignes: [], total: 0, aNumeriser: 0, mode: 'erreur',
      message: 'La base du greffe 3801 ne répond pas.' }) })
    const { container } = render(<EcranArrivee ouvrirDemande={vi.fn()} />)
    expect((await screen.findByRole('alert')).textContent).toBe('Base injoignable La base du greffe 3801 ne répond pas.')
    expect(container.querySelectorAll('tbody tr .rig-lm-identite')).toHaveLength(0)
    expect(exemple(container)).toBeNull()
  })
})

/** La barre noire de la selection (BarreSelection du socle). */
const barreSelection = () => screen.getByRole('toolbar', { name: 'Actions sur la sélection' })
/** « Copier » de la barre : rend le texte tabule envoye au presse-papiers. */
async function copierLaSelection(): Promise<string> {
  const ecrire = vi.fn().mockResolvedValue(undefined)
  const avant = Object.getOwnPropertyDescriptor(navigator, 'clipboard')
  Object.defineProperty(navigator, 'clipboard', { configurable: true, value: { writeText: ecrire } })
  try {
    fireEvent.click(within(barreSelection()).getByRole('button', { name: 'Copier' }))
    await vi.waitFor(() => expect(ecrire).toHaveBeenCalledTimes(1))
    return ecrire.mock.calls[0]![0] as string
  } finally {
    if (avant) Object.defineProperty(navigator, 'clipboard', avant)
    else delete (navigator as { clipboard?: unknown }).clipboard
  }
}

describe('EcranArrivee — sélection multiple', () => {
  it('« Tout cocher » coche les arrivées affichées ; Copier et Exporter reprennent les colonnes de l\'export ; le filtre resserre la sélection', async () => {
    installerFauxPont({ 'EcranArrivee.Trouver': vue })
    const ouvrirDemande = vi.fn()
    const { container } = render(<EcranArrivee ouvrirDemande={ouvrirDemande} />)
    await screen.findByText('A1')
    expect(screen.queryByRole('toolbar', { name: 'Actions sur la sélection' })).toBeNull()

    fireEvent.click(screen.getByRole('checkbox', { name: 'Tout cocher' }))
    expect(rangees(container).map((tr) => tr.classList.contains('rig-lm-cochee'))).toEqual([true, true])
    expect(barreSelection().textContent).toContain('2sélectionnées')
    expect(ouvrirDemande).not.toHaveBeenCalled()
    const entetes = 'N° Arrivée\tDate et heure\tMode\tNom\tRéférences\tCase\tPaiement\tN° Demande\tType de demande\tUtilisateur désigné\tNumérisation\tAttestation'
    expect((await copierLaSelection()).split('\r\n')).toEqual([
      entetes,
      'A1\t09/09/2026 08:12\tPoste\tSCI DU PARC\tREF\t12\toui\t004176\tIMMAT\tR. VILAIN\tfaite\t',
      'A2\t09/09/2026 08:12\tPoste\tSCI DU PARC\tREF\t12\toui\t\tIMMAT\tR. VILAIN\ta faire\t',
    ])

    // « Exporter » de la selection : le meme CSV que l'export de la liste, ligne d'en-tete comprise.
    const urlAvant = URL.createObjectURL
    const revoquerAvant = URL.revokeObjectURL
    const blobs: Blob[] = []
    URL.createObjectURL = vi.fn((b: Blob) => { blobs.push(b); return 'blob:test' })
    URL.revokeObjectURL = vi.fn()
    const clic = vi.spyOn(HTMLAnchorElement.prototype, 'click').mockImplementation(() => {})
    try {
      fireEvent.click(within(barreSelection()).getByRole('button', { name: 'Exporter' }))
      const exporterListe = screen.getAllByRole('button', { name: 'Exporter' }).find((b) => !barreSelection().contains(b))!
      fireEvent.click(exporterListe)
      expect(blobs).toHaveLength(2)
      const lire = (b: Blob) => new Promise<string>((ok) => { const l = new FileReader(); l.onload = () => ok(String(l.result)); l.readAsText(b, 'utf-8') })
      const [selection, liste] = await Promise.all(blobs.map(lire))
      expect(selection).toBe(liste)
      expect(selection!.split('\r\n')[0]).toBe(entetes.split('\t').join(';'))
    } finally {
      clic.mockRestore()
      URL.createObjectURL = urlAvant
      URL.revokeObjectURL = revoquerAvant
    }

    fireEvent.change(screen.getByRole('textbox', { name: 'Aller à une arrivée…' }), { target: { value: 'A2' } })
    expect(barreSelection().textContent).toContain('1sélectionnée')
    fireEvent.change(screen.getByRole('textbox', { name: 'Aller à une arrivée…' }), { target: { value: '' } })
    // A1, sortie par le filtre, a quitte la selection.
    expect(screen.getByRole('checkbox', { name: 'Tout cocher' }).getAttribute('aria-checked')).toBe('mixed')
    fireEvent.click(screen.getByRole('checkbox', { name: 'Cocher l\'arrivée A1' }))
    expect(screen.getByRole('checkbox', { name: 'Tout cocher' }).getAttribute('aria-checked')).toBe('true')
    expect(ouvrirDemande).not.toHaveBeenCalled()
  })
})
