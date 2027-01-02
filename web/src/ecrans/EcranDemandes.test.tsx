import { afterEach, describe, expect, it, vi } from 'vitest'
import { cleanup, fireEvent, render, screen, waitFor } from '@testing-library/react'
import { EcranDemandes, identiteDemande, type LigneDemande, type VueDemandes } from './EcranDemandes'
import { oublierVuesDeSession } from '../composants/ListeModerne'
import { installerFauxPont, retirerFauxPont } from '../test/faux-pont'
import { contexteDossier } from '../test/dossier'

afterEach(() => { cleanup(); retirerFauxPont(); oublierVuesDeSession() })

// Le filtre et l'etat AFFICHE (la validation au controle final prime) sont
// calcules par Pont/EcranDemandes.cs, execute par tests/SaisieCheck. Ici : la
// grille montre ce que le pont rend, et la liste des valides lui est transmise.
const ligne = (numero: string, dossier: string, valide: boolean): LigneDemande => ({
  numero, nom: `Demande ${numero}`, dossier, siren: '109 678 235', client: 'CLIENT', traitement: 'PROC_DEMANDE',
  etat: valide ? 'Validée' : 'En contrôle', statut: valide ? 'ok' : 'alerte', enCours: !valide,
  creation: '01/09/2026', validation: valide ? '09/09/2026' : '', utilisateur: 'R. VILAIN', alerte: !valide,
  traitementLibelle: 'Demandes',
})

const vue = (_c: unknown, valides: unknown): VueDemandes => ({
  traitements: ['PROC_DEMANDE', 'PROC_DEPOTJUD'], etats: ['En contrôle', 'Validée'], total: 12,
  lignes: [ligne('D1', '004151', (valides as string[]).includes('004151')), ligne('D2', '004176', false)],
  libellesTraitements: ['Demandes', 'Dépôts judiciaires'],
})

const synthese = (c: HTMLElement) => c.querySelector('.rig-lm-synthese')!.textContent
const rangees = (c: HTMLElement) => [...c.querySelectorAll('tbody tr:not(.rig-lm-detail)')]
/** Les appels « Trouver » qui portent ces criteres (l'ecran en fait aussi un par vue, pour son compte). */
type Criteres = { critDemande: string; critEtats: string[]; critAlerte: boolean; critEnCours: boolean; critTopMax: number }
const criteresAppeles = (appels: unknown[][]) => appels.map((a) => a[1] as Criteres)

describe('EcranDemandes', () => {
  it('montre l\'état rendu par le pont pour les dossiers valides', async () => {
    const pont = installerFauxPont({ 'EcranDemandes.Trouver': vue })
    const { container } = render(<EcranDemandes valides={['004151']} ouvrir={vi.fn()} />)

    await screen.findByText('Demande D2')
    expect(synthese(container)).toBe('2 affichée(s) sur 12 · 1 en cours · 1 en alerte')
    expect(pont.appels.mock.calls[0]![2]).toEqual(['004151'])
    const [valide, enControle] = rangees(container)
    expect(valide!.querySelector('.rig-lm-etat')!.className).toBe('rig-lm-etat rig-lm-t-vert')
    expect(valide!.querySelector('.rig-lm-etat')!.textContent).toBe('Validée')
    expect(enControle!.querySelector('.rig-lm-etat')!.className).toBe('rig-lm-etat rig-lm-t-orange')
    expect(valide!.className).toBe('')
    expect(enControle!.className).toBe('rig-table__ligne--alerte')
    // « En cours » est passe dans la ligne depliee.
    fireEvent.click(screen.getAllByRole('button', { name: 'Déplier la ligne' })[1]!)
    const detail = container.querySelector('tr.rig-lm-detail')!
    expect([...detail.querySelectorAll('.rig-lm-champ')].map((c) => c.textContent))
      .toEqual(['N° DemandeD2', 'N° Dossier004176', 'Siren109 678 235', 'ClientCLIENT', 'En coursoui', 'Date de validation—'])
  })

  it('le traitement se lit par le nom de son écran ; la liste Processus garde le code pour valeur', async () => {
    // Parcours du lot 6 (20/11/2026) : ouvert depuis 004151, l'ecran montrait « PROC_DEPOTJUD ».
    // Faux si : le code repartait a l'ecran, ou si le choix d'un processus remontait le libelle
    // au pont (son filtre compare le code).
    const pont = installerFauxPont({ 'EcranDemandes.Trouver': vue })
    const { container } = render(<EcranDemandes valides={[]} ouvrir={vi.fn()} />)
    await screen.findByText('Demande D2')
    expect(container.querySelector('tbody')!.textContent).not.toContain('PROC_')
    // Une cellule double (/draft conv-2696) : le traitement en gras, son dossier a la suite.
    const traitement = rangees(container)[0]!.querySelectorAll('td')[3]!
    expect(traitement.querySelector('.rig-lm-double__haut')!.textContent).toBe('Demandes')
    expect(traitement.querySelector('.rig-lm-double__bas')!.textContent).toBe('Dossier 004151')
    const liste = screen.getByRole('combobox', { name: 'Processus' })
    expect([...liste.querySelectorAll('option')].map((o) => [o.value, o.textContent]))
      .toEqual([['', 'Tous'], ['PROC_DEMANDE', 'Demandes'], ['PROC_DEPOTJUD', 'Dépôts judiciaires']])
    fireEvent.change(liste, { target: { value: 'PROC_DEPOTJUD' } })
    await waitFor(() => expect((pont.appels.mock.calls.at(-1)![1] as { critProcessus: string }).critProcessus).toBe('PROC_DEPOTJUD'))
  })

  it('une bascule d\'état part au pont, « Effacer » remet les critères', async () => {
    const pont = installerFauxPont({ 'EcranDemandes.Trouver': vue })
    render(<EcranDemandes valides={[]} ouvrir={vi.fn()} />)
    const bascule = await screen.findByRole('button', { name: 'Validée' })
    fireEvent.click(bascule)
    await waitFor(() => expect((pont.appels.mock.lastCall![1] as { critEtats: string[] }).critEtats).toEqual(['Validée']))
    expect(bascule.className).toBe('rig-bascule rig-bascule--actif')

    fireEvent.change(screen.getByLabelText('Nombre maxi. de demandes affichées'), { target: { value: '12a' } })
    fireEvent.click(screen.getByRole('button', { name: 'Effacer' }))
    await waitFor(() => expect(pont.appels.mock.lastCall![1]).toMatchObject({ critEtats: [], critTopMax: 50 }))
  })

  it('un clic sur une demande remonte son dossier', async () => {
    installerFauxPont({ 'EcranDemandes.Trouver': vue })
    const ouvrir = vi.fn()
    render(<EcranDemandes valides={[]} ouvrir={ouvrir} />)
    fireEvent.click(await screen.findByText('Demande D2'))
    expect(ouvrir).toHaveBeenCalledWith('004176')
  })
})

describe('EcranDemandes en liste moderne', () => {
  it('la tete garde le nom actuel de la liste, « Résultats de la recherche », pour titre', async () => {
    // Regle du plan (titre = nom actuel tel quel, decision du lot 5). Faux si : la tete prenait un nom
    // invente, comme « Demandes » dans la premiere version du lot 3.
    installerFauxPont({ 'EcranDemandes.Trouver': vue })
    const { container } = render(<EcranDemandes valides={[]} ouvrir={vi.fn()} />)
    await screen.findByText('Demande D2')
    expect(container.querySelector('.rig-lm-titre')!.textContent).toBe('Résultats de la recherche')
  })

  it('« Aller à une demande… » filtre la liste affichée sans toucher aux critères ; Entrée ouvre la seule restante', async () => {
    const pont = installerFauxPont({ 'EcranDemandes.Trouver': vue })
    const ouvrir = vi.fn()
    const { container } = render(<EcranDemandes valides={[]} ouvrir={ouvrir} />)
    await screen.findByText('Demande D2')
    const appelsAvant = pont.appels.mock.calls.length
    const champ = screen.getByRole('textbox', { name: 'Aller à une demande…' })

    fireEvent.change(champ, { target: { value: '004176' } })
    expect(rangees(container).map((r) => r.querySelector('.rig-lm-identite__nom')!.textContent)).toEqual(['Demande D2'])
    expect(synthese(container)).toBe('1 affichée(s) sur 12 · 1 en cours · 1 en alerte')
    expect(pont.appels.mock.calls.length).toBe(appelsAvant)
    fireEvent.keyDown(champ, { key: 'Enter' })
    expect(ouvrir).toHaveBeenCalledWith('004176')

    // Sans accents, comme l'ecran modele : « démande d2 » trouve « Demande D2 ».
    fireEvent.change(champ, { target: { value: 'démande d2' } })
    expect(rangees(container).map((r) => r.querySelector('.rig-lm-identite__nom')!.textContent)).toEqual(['Demande D2'])

    fireEvent.change(champ, { target: { value: 'rien' } })
    expect(screen.getByText('Aucune des 2 demandes ne contient « rien ».')).toBeTruthy()
    fireEvent.keyDown(champ, { key: 'Escape' })
    expect(rangees(container)).toHaveLength(2)
  })

  it('le chevron deplie la ligne sans ouvrir le dossier ; « Ouvrir le dossier » de la ligne l\'ouvre', async () => {
    installerFauxPont({ 'EcranDemandes.Trouver': vue })
    const ouvrir = vi.fn()
    const { container } = render(<EcranDemandes valides={[]} ouvrir={ouvrir} />)
    await screen.findByText('Demande D2')
    fireEvent.click(screen.getAllByRole('button', { name: 'Déplier la ligne' })[0]!)
    expect(ouvrir).not.toHaveBeenCalled()
    expect(rangees(container)[0]!.className).toBe('rig-table__ligne--alerte rig-lm-ouverte')
    expect(container.querySelector('tr.rig-lm-detail td')!.getAttribute('colspan')).toBe('7')
    fireEvent.click(screen.getByRole('button', { name: 'Ouvrir le dossier' }))
    expect(ouvrir).toHaveBeenCalledWith('004151')
    fireEvent.click(screen.getByRole('button', { name: 'Replier la ligne' }))
    expect(container.querySelector('tr.rig-lm-detail')).toBeNull()
  })

  it('une vue pose ses critères et se dit active ; chaque puce porte le compte que le pont rend pour elle', async () => {
    const pont = installerFauxPont({ 'EcranDemandes.Trouver': vue })
    render(<EcranDemandes valides={[]} ouvrir={vi.fn()} />)
    await screen.findByText('Demande D2')
    // Une demande par vue, avec ses criteres et la meme limite d'affichage.
    await waitFor(() => expect(screen.getByRole('button', { name: 'Toutes 2' }).getAttribute('aria-pressed')).toBe('true'))
    const appeles = criteresAppeles(pont.appels.mock.calls)
    expect(appeles.some((c) => c.critAlerte && !c.critEnCours && c.critTopMax === 50)).toBe(true)
    expect(appeles.some((c) => c.critEtats.join() === 'Validée')).toBe(true)

    fireEvent.click(screen.getByRole('button', { name: 'En alerte 2' }))
    await waitFor(() => expect(pont.appels.mock.lastCall![1]).toMatchObject({ critAlerte: true, critEnCours: false, critEtats: [] }))
    expect(screen.getByRole('button', { name: 'En alerte 2' }).getAttribute('aria-pressed')).toBe('true')
    expect(screen.getByRole('button', { name: 'Alerte uniquement' }).className).toBe('rig-bascule rig-bascule--actif')

    // « + Nouvelle vue » garde les criteres courants sous un nom, le temps de la session.
    fireEvent.click(screen.getByRole('button', { name: '+ Nouvelle vue' }))
    const nom = screen.getByRole('textbox', { name: 'Nom de la nouvelle vue' })
    fireEvent.change(nom, { target: { value: 'Mes alertes' } })
    fireEvent.keyDown(nom, { key: 'Enter' })
    fireEvent.click(screen.getByRole('button', { name: /^Toutes/ }))
    await waitFor(() => expect(pont.appels.mock.lastCall![1]).toMatchObject({ critAlerte: false }))
    fireEvent.click(await screen.findByRole('button', { name: /^Mes alertes/ }))
    await waitFor(() => expect(pont.appels.mock.lastCall![1]).toMatchObject({ critAlerte: true }))
  })

  it('les cartes posent les critères existants : état, « En cours uniquement », « Alerte uniquement »', async () => {
    const pont = installerFauxPont({ 'EcranDemandes.Trouver': vue })
    const { container } = render(<EcranDemandes valides={[]} ouvrir={vi.fn()} />)
    await screen.findByText('Demande D2')
    const carte = (titre: string) => [...container.querySelectorAll('.rig-lm-carte')]
      .find((c) => c.querySelector('.rig-lm-carte__titre')!.textContent === titre) as HTMLElement

    // « En cours » et « En alerte » sont deja des vues, sans seconde puce : ecrits dans la barre, ils s'ajoutent aux criteres poses.
    expect([carte('En cours'), carte('En alerte')]).toEqual([undefined, undefined])
    const champ = screen.getByLabelText('Aller à une demande…')
    const ecrire = (debut: string) => { fireEvent.change(champ, { target: { value: debut } }); fireEvent.keyDown(champ, { key: 'Tab' }) }
    ecrire('en cours')
    await waitFor(() => expect(pont.appels.mock.lastCall![1]).toMatchObject({ critEnCours: true }))
    expect(screen.getByRole('button', { name: 'En cours uniquement' }).className).toBe('rig-bascule rig-bascule--actif')
    fireEvent.keyDown(champ, { key: 'Backspace' })
    await waitFor(() => expect(pont.appels.mock.lastCall![1]).toMatchObject({ critEnCours: false }))

    fireEvent.click(carte('États').querySelector('.rig-lm-part')!)
    await waitFor(() => expect(pont.appels.mock.lastCall![1]).toMatchObject({ critEtats: ['En contrôle'] }))
    ecrire('en alerte')
    await waitFor(() => expect(pont.appels.mock.lastCall![1]).toMatchObject({ critAlerte: true, critEtats: ['En contrôle'] }))
  })

  // /draft conv-2427, proposition 6 : les titres de la barre noire trient la liste affichee. Faux si : un clic ne trie
  // pas, le second ne renverse pas, ou la date se compare comme un texte (« 28/08 » apres « 01/09 »).
  it('un titre de colonne trie la liste affichée ; un second clic renverse l\'ordre', async () => {
    installerFauxPont({ 'EcranDemandes.Trouver': (): VueDemandes => ({
      traitements: ['PROC_DEMANDE'], etats: [], total: 3, libellesTraitements: ['Demandes'],
      lignes: [
        { ...ligne('D1', '001', false), nom: 'Modification - SCI DU PARC', creation: '01/09/2026' },
        { ...ligne('D2', '002', false), nom: 'Radiation - ATELIER SINTES', creation: '28/08/2026' },
        { ...ligne('D3', '003', false), nom: 'Immatriculation - BOULANGERIE MARTIN', creation: '15/07/2025' },
      ],
    }) })
    const { container } = render(<EcranDemandes valides={[]} ouvrir={vi.fn()} />)
    await screen.findByText('SCI DU PARC')
    const noms = () => rangees(container).map((r) => r.querySelector('.rig-lm-identite__nom')!.textContent)
    const creation = screen.getByRole('columnheader', { name: /Création/ })
    fireEvent.click(creation)
    expect(noms()).toEqual(['BOULANGERIE MARTIN', 'ATELIER SINTES', 'SCI DU PARC'])
    expect(creation.getAttribute('aria-sort')).toBe('ascending')
    fireEvent.click(creation)
    expect(noms()).toEqual(['SCI DU PARC', 'ATELIER SINTES', 'BOULANGERIE MARTIN'])
    fireEvent.click(screen.getByRole('columnheader', { name: /Demande/ }))
    expect(noms()).toEqual(['ATELIER SINTES', 'BOULANGERIE MARTIN', 'SCI DU PARC'])
    expect(creation.getAttribute('aria-sort')).toBe('none')
  })

  // Vu en base le 09/12/2026 : une demande sans dossier (fiche article, mode de paiement) montrait « Dossier » seul et un
  // rond « ouvrir » qui n'ouvrait rien. Faux si : l'un ou l'autre revient.
  it('une demande sans dossier : ni « Dossier » vide sous le traitement, ni rond pour l\'ouvrir', async () => {
    installerFauxPont({ 'EcranDemandes.Trouver': (): VueDemandes => ({
      traitements: ['PROC_DEMANDE'], etats: [], total: 2, libellesTraitements: ['Demandes'],
      lignes: [ligne('D1', '004151', false), { ...ligne('D2', '', false), utilisateur: '' }],
    }) })
    const { container } = render(<EcranDemandes valides={[]} ouvrir={vi.fn()} />)
    await screen.findByText('Demande D2')
    const [avec, sans] = rangees(container)
    expect(avec!.querySelectorAll('.rig-lm-double__bas').length).toBe(2)
    expect(avec!.querySelector('.rig-lm-ouvrir')).not.toBeNull()
    expect(sans!.querySelectorAll('.rig-lm-double__bas').length).toBe(0)
    expect(sans!.querySelector('.rig-lm-ouvrir')).toBeNull()
  })

  // /draft conv-2427, proposition 5 : cocher plusieurs demandes, puis agir sur elles. Faux si : cocher ouvre le dossier,
  // le geste part pour une demande qui n'est pas en cours, ou la liste n'est pas relue.
  it('cocher des demandes ne les ouvre pas ; « Supprimer l\'état en cours » de la barre vise celles qui sont en cours', async () => {
    const encore = new Set(['D2', 'D3'])
    const pont = installerFauxPont({
      'EcranDemandes.Trouver': (): VueDemandes => ({
        traitements: ['PROC_DEMANDE'], etats: [], total: 3, libellesTraitements: ['Demandes'],
        lignes: ['D1', 'D2', 'D3'].map((n) => ({ ...ligne(n, `00${n}`, false), enCours: encore.has(n) })),
      }),
      'EcranDemandes.SupprimerEtatEnCours': (numero: unknown) => {
        encore.delete(numero as string)
        return { fait: true, message: `La demande ${numero as string} n’est plus en cours (état inchangé).`, sansEcrivain: false, ids: [numero] }
      },
    })
    const ouvrir = vi.fn()
    const { container } = render(<EcranDemandes valides={[]} ouvrir={ouvrir} />)
    await screen.findByText('Demande D3')
    expect(screen.queryByRole('toolbar', { name: 'Actions sur la sélection' })).toBeNull()
    for (const n of ['D1', 'D2', 'D3']) fireEvent.click(screen.getByRole('checkbox', { name: `Cocher la demande ${n}` }))
    expect(ouvrir).not.toHaveBeenCalled()
    expect(rangees(container).map((r) => r.className.includes('rig-lm-cochee'))).toEqual([true, true, true])
    expect(screen.getByRole('checkbox', { name: 'Tout cocher' }).getAttribute('aria-checked')).toBe('true')
    const barre = screen.getByRole('toolbar', { name: 'Actions sur la sélection' })
    expect(barre.textContent).toContain('3sélectionnées')
    fireEvent.click(screen.getByRole('button', { name: 'Supprimer l’état en cours' }))
    expect((await screen.findByRole('status')).textContent).toBe('2 demandes ne sont plus en cours.')
    expect(pont.appels.mock.calls.filter((a) => a[0] === 'EcranDemandes.SupprimerEtatEnCours').map((a) => a[1])).toEqual(['D2', 'D3'])
    await waitFor(() => expect(synthese(container)).toBe('3 affichée(s) sur 3 · 0 en cours · 3 en alerte'))
    // Plus aucune demande cochee n'est en cours : le geste se grise.
    expect((screen.getByRole('button', { name: 'Supprimer l’état en cours' }) as HTMLButtonElement).disabled).toBe(true)
    fireEvent.click(screen.getByRole('button', { name: 'Vider la sélection' }))
    expect(screen.queryByRole('toolbar', { name: 'Actions sur la sélection' })).toBeNull()
  })

  it('« Copier » s\'insere entre « Supprimer l\'état en cours » et « Exporter la sélection », et copie les demandes cochées', async () => {
    const ecrire = vi.fn().mockResolvedValue(undefined)
    const avantClip = Object.getOwnPropertyDescriptor(navigator, 'clipboard')
    installerFauxPont({
      'EcranDemandes.Trouver': (): VueDemandes => ({
        traitements: ['PROC_DEMANDE'], etats: [], total: 2, libellesTraitements: ['Demandes'],
        lignes: ['D1', 'D2'].map((n) => ligne(n, `00${n}`, false)),
      }),
    })
    try {
      Object.defineProperty(navigator, 'clipboard', { configurable: true, value: { writeText: ecrire } })
      render(<EcranDemandes valides={[]} ouvrir={() => {}} />)
      await screen.findByText('Demande D2')
      fireEvent.click(screen.getByRole('checkbox', { name: 'Cocher la demande D2' }))
      const barre = screen.getByRole('toolbar', { name: 'Actions sur la sélection' })
      expect([...barre.querySelectorAll('button.rig-lm-selection__action')].map((b) => b.textContent))
        .toEqual(['Supprimer l’état en cours', 'Copier', 'Exporter la sélection', 'Rattacher à une affaire…'])
      fireEvent.click(screen.getByRole('button', { name: 'Copier' }))
      await waitFor(() => expect(ecrire).toHaveBeenCalledTimes(1))
      const [entetes, ...lignes] = (ecrire.mock.calls[0]![0] as string).split('\r\n')
      expect(entetes!.split('\t')[0]).toBe('N° Demande')
      expect(lignes.map((l) => l.split('\t')[0])).toEqual(['D2'])
    } finally {
      if (avantClip) Object.defineProperty(navigator, 'clipboard', avantClip)
      else delete (navigator as { clipboard?: unknown }).clipboard
    }
  })

  // Lot 24 du plan-78e3a1ea : « Rattacher à une affaire… » s'ouvre en fenetre AU-DESSUS de la liste. Glissee dans la liste (ListeModerne), elle la
  // tassait a trois lignes et son titre chevauchait la troisieme (capture phase-3-parcours-05) ; le voile la ferme, « Fermer » aussi.
  it('« Rattacher à une affaire… » s\'ouvre en fenêtre au-dessus de la liste, pas dans la liste ; le voile la ferme', async () => {
    installerFauxPont({
      'EcranDemandes.Trouver': (): VueDemandes => ({
        traitements: ['PROC_DEMANDE'], etats: [], total: 2, libellesTraitements: ['Demandes'],
        lignes: ['D1', 'D2'].map((n) => ligne(n, `00${n}`, false)),
      }),
    })
    const { container } = render(<EcranDemandes valides={[]} ouvrir={() => {}} />)
    await screen.findByText('Demande D2')
    fireEvent.click(screen.getByRole('checkbox', { name: 'Cocher la demande D2' }))
    fireEvent.click(screen.getByRole('button', { name: 'Rattacher à une affaire…' }))
    const panneau = screen.getByRole('region', { name: 'Rattacher la demande D2 à une affaire' })
    const fenetre = panneau.closest('.rig-impression')
    expect(fenetre?.className).toBe('rig-impression rig-impression--rattacher rig-panneau')
    expect(fenetre?.parentElement?.className).toBe('rig-voile rig-voile--haut')
    fireEvent.click(fenetre!)
    expect(screen.queryByRole('region', { name: 'Rattacher la demande D2 à une affaire' })).not.toBeNull()
    fireEvent.click(container.querySelector('.rig-voile')!)
    expect(screen.queryByRole('region', { name: 'Rattacher la demande D2 à une affaire' })).toBeNull()
  })

  it('une demande se lit par sa société, son objet et son numéro', () => {
    expect(identiteDemande('Modification - SCI DU PARC')).toEqual({ societe: 'SCI DU PARC', objet: 'Modification' })
    expect(identiteDemande('Demande D2')).toEqual({ societe: 'Demande D2', objet: '' })
  })
})

// Ouvert depuis la page d'une affaire (barre d'actions, plan « Vue du dossier »,
// lot 2) : ses demandes, sans saisie. Le faux pont filtre sur « Demande » comme
// Pont/EcranDemandes.cs (le numero ou le nom contient le texte).
describe('EcranDemandes ouvert depuis une affaire', () => {
  const filtrer = (c: unknown): VueDemandes => {
    const t = (c as { critDemande: string }).critDemande
    const toutes = [{ ...ligne('004176', '004176', false), nom: 'Modification - SCI DU PARC' }, ligne('004151', '004151', false)]
    return { traitements: [], etats: [], total: toutes.length, lignes: toutes.filter((l) => l.numero.includes(t) || l.nom.includes(t)), libellesTraitements: [] }
  }

  it('cherche ses demandes par son numéro des le premier appel, sans saisie', async () => {
    const pont = installerFauxPont({ 'EcranDemandes.Trouver': filtrer })
    const { container } = render(<EcranDemandes valides={[]} ouvrir={vi.fn()} dossier={contexteDossier()} />)
    expect(await screen.findByText('SCI DU PARC')).toBeTruthy()
    expect(rangees(container)).toHaveLength(1)
    expect(container.querySelector('.rig-lm-identite__objet')!.textContent).toBe('Modification · 004176')
    expect(container.querySelector('.rig-lm-identite')!.closest('td')!.getAttribute('title')).toBe('Modification - SCI DU PARC · 004176')
    expect(pont.appels.mock.calls[0]![1]).toMatchObject({ critDemande: '004176' })
    expect((screen.getByLabelText('Demande') as HTMLInputElement).value).toBe('004176')
  })

  it('sans affaire (ouvert depuis l\'accueil) : aucun critère, toutes les demandes', async () => {
    const pont = installerFauxPont({ 'EcranDemandes.Trouver': filtrer })
    const { container } = render(<EcranDemandes valides={[]} ouvrir={vi.fn()} dossier={null} />)
    await screen.findByText('SCI DU PARC')
    expect(rangees(container)).toHaveLength(2)
    expect(pont.appels.mock.calls[0]![1]).toMatchObject({ critDemande: '' })
    expect((screen.getByLabelText('Demande') as HTMLInputElement).value).toBe('')
  })
})

// TRA-005 CA06 (lot 48 du plan-78e3a1ea) : ouvert sur une demande -- le clic sur une arrivee, la palette --, l'ecran la cherche par son
// numero et deplie sa ligne sur sa fiche (« Modifier la demande », TRA-001, lue par EcranDemandes.Fiche), une seule fois.
describe('EcranDemandes ouvert sur une demande', () => {
  const fiche = (numero: string) => ({ numero, empreinte: 'e', nom: 'BANDE JAUNE comptes 2025', libelle: '', libelleEcran: '', dossier: '2024B00408',
    liaison: '', processus: 'DCA', processusLibelle: 'DCA dépôt des comptes annuels', etat: 'Q', etatsPossibles: [{ valeur: 'Q', libelle: 'Qualifiée' }],
    peutCorriger: false, processusModifiable: true, enCours: false, enCoursPar: '', saisieGardee: false, agent: '', creation: null, validation: null })
  const base = (c: unknown): VueDemandes => {
    const t = (c as { critDemande: string }).critDemande
    const toutes = [ligne('D2635600004', '', false), ligne('D2635600005', '2024B00408', false)]
    return { traitements: ['DCA'], etats: [], total: 2, lignes: toutes.filter((l) => t === '' || l.numero === t), libellesTraitements: ['DCA'],
             mode: 'serveur', message: null }
  }

  it('TRA-005 CA06 : la demande cherchée des le premier appel, sa ligne dépliée sur sa fiche lue par la route du lot 2', async () => {
    const pont = installerFauxPont({ 'EcranDemandes.Trouver': base,
                                     'EcranDemandes.Fiche': (n) => ({ mode: 'serveur', message: null, valeur: fiche(String(n)) }) })
    const { container } = render(<EcranDemandes valides={[]} ouvrir={vi.fn()} demande="D2635600005" />)
    expect(pont.appels.mock.calls[0]![1]).toMatchObject({ critDemande: 'D2635600005' })
    expect((screen.getByLabelText('Demande') as HTMLInputElement).value).toBe('D2635600005')
    const selecteur = '[aria-label="Modifier la demande D2635600005"]'
    await waitFor(() => expect(container.querySelector(selecteur)).not.toBeNull())
    const panneau = container.querySelector(selecteur)!
    expect(rangees(container)).toHaveLength(1)
    expect(container.querySelector('tr.rig-lm-detail')).not.toBeNull()
    expect(pont.appels.mock.calls.filter((a) => a[0] === 'EcranDemandes.Fiche').map((a) => a[1])).toEqual(['D2635600005'])
    await waitFor(() => expect((panneau.querySelector('input') as HTMLInputElement).value).toBe('BANDE JAUNE comptes 2025'))

    // Une seule fois : l'agent replie la ligne, elle reste repliee.
    fireEvent.click(screen.getAllByRole('button', { name: 'Replier la ligne' })[0]!)
    await waitFor(() => expect(container.querySelector('tr.rig-lm-detail')).toBeNull())
  })

  it('jumeau : ouvert sans demande, la liste entière, rien de deplie', async () => {
    const pont = installerFauxPont({ 'EcranDemandes.Trouver': base })
    const { container } = render(<EcranDemandes valides={[]} ouvrir={vi.fn()} demande={null} />)
    await screen.findByText('Demande D2635600005')
    expect(rangees(container)).toHaveLength(2)
    expect(container.querySelector('tr.rig-lm-detail')).toBeNull()
    expect(pont.appels.mock.calls.some((a) => a[0] === 'EcranDemandes.Fiche')).toBe(false)
  })
})

// D'ou viennent les demandes (plan « RIG v3 100 % fonctionnel », lot 17) : la base du greffe sans mention, la
// demonstration marquee « exemple », une panne dite sans aucune ligne (Pont/LectureEcranMain.cs).
describe('EcranDemandes et la base du greffe', () => {
  const exemple = (c: HTMLElement) => c.querySelector('.rig-tcw__exemple')

  it('des demandes lues en base : aucune mention « exemple »', async () => {
    installerFauxPont({ 'EcranDemandes.Trouver': (c: unknown, v: unknown): VueDemandes => ({ ...vue(c, v), mode: 'serveur', message: null }) })
    const { container } = render(<EcranDemandes valides={[]} ouvrir={vi.fn()} />)
    await screen.findByText('D1')
    expect(exemple(container)).toBeNull()
    expect(screen.queryByRole('alert')).toBeNull()
  })

  it('la démonstration (sans serveur) porte la mention « exemple »', async () => {
    installerFauxPont({ 'EcranDemandes.Trouver': (c: unknown, v: unknown): VueDemandes => ({ ...vue(c, v), mode: 'demo', message: null }) })
    const { container } = render(<EcranDemandes valides={[]} ouvrir={vi.fn()} />)
    await screen.findByText('D1')
    expect(exemple(container)!.textContent).toBe('exemple')
  })

  it('les libellés de la base (« Validée ») : la vue « Validées » les coche, la teinte verte les suit', async () => {
    const enBase = (c: unknown, v: unknown): VueDemandes => {
      const lignes = vue(c, v).lignes.map((l) => ({ ...l, etat: 'Validée' }))
      return { ...vue(c, v), etats: ['Arrivée', 'Validée'], lignes, mode: 'serveur', message: null }
    }
    const pont = installerFauxPont({ 'EcranDemandes.Trouver': enBase })
    const { container } = render(<EcranDemandes valides={[]} ouvrir={vi.fn()} />)
    await screen.findByText('D1')
    expect(rangees(container)[0]!.querySelector('.rig-lm-etat')!.className).toBe('rig-lm-etat rig-lm-t-vert')
    fireEvent.click(screen.getByRole('button', { name: /^Validées/ }))
    await waitFor(() => expect(criteresAppeles(pont.appels.mock.calls).some((c) => c.critEtats.join('|') === 'Validée')).toBe(true))
  })

  // « Supprimer l'etat en cours » (menu de la grille de RIG v2, OPE_RESULTATS.cs:814-833 ; ecrit par le serveur : EcritureDemandes.cs).
  // Faux si : le menu l'offre pour une demande qui n'est pas en cours, le numero n'arrive pas au pont, ou la liste n'est pas relue.
  it('Supprimer l\'état en cours : offert pour une demande en cours seulement, puis la liste est relue', async () => {
    let enCours = true
    const pont = installerFauxPont({
      'EcranDemandes.Trouver': (_c: unknown, valides: unknown): VueDemandes => {
        const v = vue(_c, valides)
        return { ...v, lignes: v.lignes.map((l) => (l.numero === 'D2' ? { ...l, enCours } : l)) }
      },
      'EcranDemandes.SupprimerEtatEnCours': () => {
        enCours = false
        return { fait: true, message: 'La demande D2 n’est plus en cours (état inchangé).', sansEcrivain: false, ids: ['D2'] }
      },
    })
    const { container } = render(<EcranDemandes valides={['004151']} ouvrir={vi.fn()} />)
    await screen.findByText('Demande D2')
    fireEvent.click(screen.getByRole('button', { name: 'Actions de la demande D1' }))
    expect((screen.getByRole('menuitem', { name: 'Supprimer l’état en cours' }) as HTMLButtonElement).disabled).toBe(true)
    fireEvent.click(screen.getByRole('button', { name: 'Actions de la demande D1' }))   // referme son menu
    fireEvent.click(screen.getByRole('button', { name: 'Actions de la demande D2' }))
    fireEvent.click(screen.getByRole('menuitem', { name: 'Supprimer l’état en cours' }))
    expect((await screen.findByRole('status')).textContent).toBe('La demande D2 n’est plus en cours (état inchangé).')
    expect(pont.appels.mock.calls.find((a) => a[0] === 'EcranDemandes.SupprimerEtatEnCours')!.slice(1)).toEqual(['D2'])
    await waitFor(() => expect(synthese(container)).toBe('2 affichée(s) sur 12 · 0 en cours · 1 en alerte'))
  })

  it('Supprimer l\'état en cours refuse : le motif en refus, la liste ne change pas', async () => {
    installerFauxPont({
      'EcranDemandes.Trouver': vue,
      'EcranDemandes.SupprimerEtatEnCours': () => ({ fait: false, message: 'La demande D2 n’est pas en cours.', sansEcrivain: false, ids: [] }),
    })
    const { container } = render(<EcranDemandes valides={['004151']} ouvrir={vi.fn()} />)
    await screen.findByText('Demande D2')
    fireEvent.click(screen.getByRole('button', { name: 'Actions de la demande D2' }))
    fireEvent.click(screen.getByRole('menuitem', { name: 'Supprimer l’état en cours' }))
    expect((await screen.findByRole('alert')).textContent).toBe('Refus La demande D2 n’est pas en cours.')
    expect(synthese(container)).toBe('2 affichée(s) sur 12 · 1 en cours · 1 en alerte')
  })

  it('un accès refuse : son motif, et aucune demande', async () => {
    installerFauxPont({ 'EcranDemandes.Trouver': (): VueDemandes => ({
      traitements: [], etats: [], lignes: [], total: 0, libellesTraitements: [], mode: 'refuse',
      message: 'Vous n’avez pas accès aux données du greffe 3801.' }) })
    const { container } = render(<EcranDemandes valides={[]} ouvrir={vi.fn()} />)
    expect((await screen.findByRole('alert')).textContent).toBe('Accès refusé Vous n’avez pas accès aux données du greffe 3801.')
    expect(rangees(container).map((r) => r.textContent)).toEqual(['Aucune demande ne répond à ces filtres.'])
    expect(exemple(container)).toBeNull()
  })
})
