import { afterEach, describe, expect, it, onTestFinished, vi } from 'vitest'
// Milliers : montant() (ListeModerne.tsx) les separe par l'espace insecable U+00A0, ecrite \u00a0 ici.
import { cleanup, fireEvent, render, screen } from '@testing-library/react'
import { EcranCloture } from './EcranCloture'
import { oublierVuesDeSession } from '../composants/ListeModerne'
import { installerFauxPont, retirerFauxPont } from '../test/faux-pont'
import { contexteDossier } from '../test/dossier'

afterEach(() => { cleanup(); retirerFauxPont(); oublierVuesDeSession() })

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
// fix-ok: pas un correctif -- lot 22 du plan-f4fb097f (28/11/2026) : écart mesuré, une seule audience pour toutes les PC (en-tête « NON
// REPRIS » d'EcritureCloture.EnrolerAsync) ; la grille par liquidateur change l'appel au pont : test existant adapté, test des deux lignes ajouté.

// Valeurs attendues : celles de l'ecran Blazor (EcranCloture.razor), JeuDemo.Aujourdhui = 09/09/2026 :
// seule la limite d'examen du 05/09/2026 (SAS TRANSPORTS MARNE) est depassee.
// Sans serveur, le pont rend le mode « demo » et la date du jeu : l'ecran montre ses affaires d'exemple (Pont/EcranClotureBase.cs).
const Demonstration = { mode: 'demo', message: null, lignes: [], total: 0, aujourdhui: '2026-09-09' }
/** Attend que le pont ait repondu : la synthese compte alors les cinq affaires d'exemple. */
const pret = (c: HTMLElement) => vi.waitFor(() => expect(c.querySelector('.rig-lm-synthese')!.textContent).toContain('sur 5'))
async function ouvrir(ouvrirDossier = vi.fn()) {
  const pont = installerFauxPont({ 'EcranCloture.Affaires': () => Demonstration })
  const r = render(<EcranCloture ouvrirDossier={ouvrirDossier} />)
  await pret(r.container)
  return { pont, ouvrirDossier, ...r }
}
const lignes = (c: HTMLElement) =>
  [...c.querySelectorAll('tbody tr:not(.rig-lm-detail)')].map((tr) => [...tr.querySelectorAll('td:not(.rig-lm-cellule-case)')].map((td) => td.textContent))
const alertes = (c: HTMLElement) => c.querySelectorAll('tbody tr.rig-table__ligne--alerte')
const entetes = (c: HTMLElement) => [...c.querySelectorAll('thead th:not(.rig-lm-cellule-case)')].map((th) => th.textContent)
// La synthese de la tete de liste : le compte, les affaires a facturer, le total des forfaits.
const resultat = (c: HTMLElement) => c.querySelector('.rig-lm-synthese')!.textContent!.trim()
// Le N PC de chaque affaire affichee (« Selection PC ») : le debut de l'objet de sa cellule.
const numerosPc = (c: HTMLElement) =>
  [...c.querySelectorAll('tbody .rig-lm-identite__objet')].map((o) => o.textContent!.split(' · ')[0])

describe('EcranCloture', () => {
  it('affiche les cinq affaires de « Sélection PC » et marque la limite dépassée', async () => {
    const { container, pont } = await ouvrir()
    expect(resultat(container)).toBe('5 affaires sur 5 · 3 à facturer · forfaits 2\u00a0350,00 €')
    // Les colonnes principales ; les secondaires de v2 sont dans la ligne depliee (test suivant).
    expect(entetes(container)).toEqual(['', 'Nom de l\'Affaire', 'Date d\'audience', 'Type de classement', 'Limite Examen', 'À facturer', 'Forfait', ''])
    expect(lignes(container)[0]!.slice(1, 7)).toEqual([
      'SARL BOULANGERIE DUVALPC-2024-0118 · 1re', '15/09/2026 09:00', 'Insuffisance d\'actif', '12/09/2026', 'oui', '450,00 €'])
    await vi.waitFor(() => expect(alertes(container)).toHaveLength(1))
    expect(pont.appels).toHaveBeenCalledWith('EcranCloture.Affaires', '', '')
    expect(alertes(container)[0]!.textContent).toContain('SAS TRANSPORTS MARNE')
    // La limite depassee est un point rouge, les autres un point vert.
    expect(alertes(container)[0]!.querySelector('.rig-lm-etat')!.className).toBe('rig-lm-etat rig-lm-t-rouge')
    expect(container.querySelector('tbody tr .rig-lm-etat')!.className).toBe('rig-lm-etat rig-lm-t-vert')
    expect(container.querySelector('.rig-lm-pied')!.textContent).toContain('Limite dépassée 1')
    expect(container.querySelector('.rig-lm-pied')!.textContent).toContain('5 affaires affichées')
  })

  it('le chevron deplie les colonnes secondaires de v2 sans ouvrir le dossier ; « Ouvrir le dossier » l\'ouvre', async () => {
    const { container, ouvrirDossier } = await ouvrir()
    fireEvent.click(screen.getAllByRole('button', { name: 'Déplier la ligne' })[0]!)
    expect(ouvrirDossier).not.toHaveBeenCalled()
    expect([...container.querySelectorAll('.rig-lm-champ')].map((c) => c.textContent)).toEqual([
      'Heure de debut08:30', 'Dernier courrier envoye28/08/2026', 'DirigeantsDUVAL Marc', 'LiquidateursMe LEROY',
      'Juges commissaires—', 'HuissierSCP HUISSIERS REIMS', 'Code Postal - Ville51100 Reims'])
    fireEvent.click(screen.getByRole('button', { name: 'Ouvrir le dossier' }))
    expect(ouvrirDossier).toHaveBeenCalledWith('2024B00318')
  })

  it('un clic sur une ligne remonte le dossier a Blazor', async () => {
    const { container, ouvrirDossier } = await ouvrir()
    fireEvent.click(container.querySelectorAll('tbody tr')[0]!)
    expect(ouvrirDossier).toHaveBeenCalledWith('2024B00318')
  })

  it('les critères filtrent ; l\'onglet « Enrôlement / requête » a ses propres colonnes', async () => {
    const { container } = await ouvrir()
    await vi.waitFor(() => expect(alertes(container)).toHaveLength(1))
    fireEvent.click(screen.getByRole('button', { name: 'Limite d\'examen dépassée' }))
    expect(numerosPc(container)).toEqual(['PC-2024-0207'])
    fireEvent.click(screen.getByRole('button', { name: 'Effacer' }))
    fireEvent.change(screen.getByLabelText('Chambre'), { target: { value: '1re' } })
    expect(resultat(container)).toBe('2 affaires sur 5 · 2 à facturer · forfaits 1\u00a0070,00 €')

    fireEvent.click(screen.getByRole('button', { name: 'Enrôlement / requête' }))
    expect(screen.getByText('Enrôlement et requête')).toBeTruthy()
    expect(entetes(container)).toEqual(['Défendeur', 'Demandeur', 'Acte de saisine', 'Audience', 'Dépôt', 'Facturation'])
    expect(lignes(container)[0]).toEqual([
      'SARL BOULANGERIE DUVAL2024/00318 · PC-2024-0118', 'Me LEROY', 'Assignation', '15/09/2026', '04/03/2026', 'Facturée'])
    // Une pastille trop longue est coupee sans « … » (decision du plan, lot 3) : l'acte entier est au survol de sa cellule.
    expect(container.querySelector('tbody .rig-lm-pastille')!.closest('td')!.getAttribute('title')).toBe('Assignation')
    fireEvent.change(screen.getByLabelText('Aller à une affaire…'), { target: { value: 'zzz' } })
    expect(container.querySelector('.rig-table__vide')!.getAttribute('colspan')).toBe('7')
  })

  it('« Tout cocher » coche les affaires affichées ; la barre copie et exporte les cochées ; un filtre resserre la sélection', async () => {
    const { container, ouvrirDossier } = await ouvrir()
    const { copier, telecharger } = espionnerCopieExport()
    fireEvent.click(screen.getByRole('checkbox', { name: 'Tout cocher' }))
    expect(screen.getByRole('toolbar', { name: 'Actions sur la sélection' }).textContent).toContain('5sélectionnées')
    expect(screen.getByRole('checkbox', { name: 'Tout cocher' }).getAttribute('aria-checked')).toBe('true')
    // Cocher une case n'ouvre pas le dossier.
    fireEvent.click(screen.getByRole('checkbox', { name: 'Cocher l\'affaire PC-2024-0118' }))
    expect(ouvrirDossier).not.toHaveBeenCalled()
    expect(screen.getByRole('checkbox', { name: 'Tout cocher' }).getAttribute('aria-checked')).toBe('mixed')
    fireEvent.click(screen.getByRole('button', { name: 'Copier' }))
    await vi.waitFor(() => expect(copier).toHaveBeenCalledTimes(1))
    expect(String(copier.mock.calls[0]![0]).split('\r\n')).toHaveLength(5)
    fireEvent.click(screen.getByRole('button', { name: 'Exporter' }))
    expect(telecharger).toHaveBeenCalledTimes(1)
    // Filtrée, la liste ne garde cochées que ses lignes affichées.
    fireEvent.change(screen.getByLabelText('Chambre'), { target: { value: '1re' } })
    await vi.waitFor(() => expect(screen.getByRole('toolbar', { name: 'Actions sur la sélection' }).textContent).toContain('1sélectionnée'))
    // Un autre onglet ne garde aucune case.
    fireEvent.click(screen.getByRole('button', { name: 'Enrôlement / requête' }))
    expect(screen.queryByRole('toolbar', { name: 'Actions sur la sélection' })).toBeNull()
    expect(container.querySelectorAll('tbody .rig-lm-case--cochee')).toHaveLength(0)
  })

  it('les cartes chiffrent les forfaits et POSENT les critères existants (classement, à facturer, limite dépassée)', async () => {
    const { container } = await ouvrir()
    await vi.waitFor(() => expect(alertes(container)).toHaveLength(1))
    const valeurs = () => [...container.querySelectorAll('.rig-lm-carte__valeur')].map((v) => v.textContent)
    // « A facturer » et « Limite d'examen depassee » sont deja des vues : elles n'ont pas de seconde puce, et s'ecrivent dans la barre.
    expect(valeurs()).toEqual(['2\u00a0350,00 €'])
    // Insuffisance d'actif : DUVAL et PLOMBERIE NORD, 450 + 450.
    fireEvent.click(screen.getByRole('button', { name: 'Insuffisance d\'actif 900,00 €', pressed: false }))
    expect(screen.getByRole('button', { name: 'Insuffisance d\'actif' }).className).toBe('rig-bascule rig-bascule--actif')
    expect(numerosPc(container)).toEqual(['PC-2024-0118', 'PC-2022-0876'])
    fireEvent.click(screen.getByRole('button', { name: /^Forfaits/ }))
    expect(numerosPc(container)).toHaveLength(5)

    const champ = screen.getByLabelText('Aller à une affaire…')
    const ecrire = (debut: string) => { fireEvent.change(champ, { target: { value: debut } }); fireEvent.keyDown(champ, { key: 'Tab' }) }
    ecrire('a fact')
    expect(screen.getByRole('button', { name: 'À facturer uniquement' }).className).toBe('rig-bascule rig-bascule--actif')
    expect(numerosPc(container)).toEqual(['PC-2024-0118', 'PC-2023-0920', 'PC-2022-0876'])
    fireEvent.keyDown(champ, { key: 'Backspace' })
    expect(numerosPc(container)).toHaveLength(5)
    ecrire('limite')
    expect(screen.getByRole('button', { name: 'Limite d\'examen dépassée' }).className).toBe('rig-bascule rig-bascule--actif')
    expect(numerosPc(container)).toEqual(['PC-2024-0207'])
  })

  it('les vues POSENT leurs critères et sont comptees ; « + Nouvelle vue » garde les critères pour la session', async () => {
    const premier = await ouvrir()
    await vi.waitFor(() => expect(alertes(premier.container)).toHaveLength(1))
    const vue = (nom: RegExp) => screen.getByRole('button', { name: nom })
    expect([...premier.container.querySelectorAll('.rig-lm-vue')].map((v) => v.textContent)).toEqual([
      'Toutes 5', 'À facturer 3', 'Limite d\'examen dépassée 1', 'Insuffisance d\'actif 2', '+ Nouvelle vue'])
    expect(vue(/^Toutes/).getAttribute('aria-pressed')).toBe('true')
    fireEvent.click(premier.container.querySelectorAll('.rig-lm-vue')[1]!)
    expect(screen.getByRole('button', { name: 'À facturer uniquement' }).className).toBe('rig-bascule rig-bascule--actif')
    fireEvent.change(screen.getByLabelText('Chambre'), { target: { value: '2e' } })
    expect(premier.container.querySelector('.rig-lm-vue--active')).toBeNull()
    fireEvent.click(screen.getByRole('button', { name: '+ Nouvelle vue' }))
    fireEvent.change(screen.getByLabelText('Nom de la nouvelle vue'), { target: { value: '2e à facturer' } })
    fireEvent.keyDown(screen.getByLabelText('Nom de la nouvelle vue'), { key: 'Enter' })
    expect(vue(/^2e à facturer/).getAttribute('aria-pressed')).toBe('true')
    premier.unmount()
    retirerFauxPont()

    const second = await ouvrir()
    fireEvent.click(vue(/^2e à facturer/))
    expect((screen.getByLabelText('Chambre') as HTMLSelectElement).value).toBe('2e')
    expect(numerosPc(second.container)).toEqual(['PC-2022-0876'])
  })

  it('« Aller à une affaire… » EST le critère « Affaire » (nom ou n de role) : un seul champ, il compte et pose les vues ; Entrée ouvre le dossier reste seul', async () => {
    const { container, ouvrirDossier } = await ouvrir()
    // Un seul champ pour un seul filtre : plus de champ « Affaire » a gauche.
    expect(screen.queryByLabelText('Affaire')).toBeNull()
    const champ = screen.getByLabelText('Aller à une affaire…') as HTMLInputElement
    fireEvent.change(champ, { target: { value: 'moulin' } })
    expect(numerosPc(container)).toEqual(['PC-2025-0044'])
    // La tete et le pied comptent la liste filtree, pas les cinq.
    expect(resultat(container)).toBe('1 affaire sur 5 · 0 à facturer · forfaits 380,00 €')
    expect(container.querySelector('.rig-lm-pied')!.textContent).toContain('1 affaire affichée')
    // C'est un critere : la vue « Toutes » n'est plus la vue posee.
    expect(container.querySelector('.rig-lm-vue--active')).toBeNull()
    fireEvent.keyDown(champ, { key: 'Enter' })
    expect(ouvrirDossier).toHaveBeenCalledWith('2025B00044')
    // Le n de role, comme le critere d'avant.
    fireEvent.change(champ, { target: { value: '2024/00318' } })
    expect(numerosPc(container)).toEqual(['PC-2024-0118'])
    fireEvent.change(champ, { target: { value: 'zzz' } })
    expect(container.querySelector('.rig-table__vide')!.textContent).toBe('Aucune affaire ne répond à ces filtres.')
    // « Effacer » le vide comme les autres criteres, et la vue « Toutes » revient.
    fireEvent.click(screen.getByRole('button', { name: 'Effacer' }))
    expect(champ.value).toBe('')
    expect(screen.getByRole('button', { name: /^Toutes/ }).getAttribute('aria-pressed')).toBe('true')
  })
})

// Ouvert depuis la page d'une affaire : cherchee par son NOM dans « Affaire »
// (nom ou n de role ; plan « Vue du dossier », lot 2).
describe('EcranCloture ouvert depuis une affaire', () => {
  const rendre = async (dossier: ReturnType<typeof contexteDossier> | null) => {
    installerFauxPont({ 'EcranCloture.Affaires': () => Demonstration })
    const r = render(<EcranCloture ouvrirDossier={vi.fn()} dossier={dossier} />)
    await pret(r.container)
    return r
  }

  it('ne montre qu\'elle, le critère déjà rempli', async () => {
    const { container } = await rendre(contexteDossier({ numero: '2025B00044', nom: 'SCI DU MOULIN' }))
    expect(resultat(container)).toBe('1 affaire sur 5 · 0 à facturer · forfaits 380,00 €')
    expect(lignes(container)[0]![1]).toBe('SCI DU MOULINPC-2025-0044 · 3e')
    expect((screen.getByLabelText('Aller à une affaire…') as HTMLInputElement).value).toBe('SCI DU MOULIN')
  })

  it('une affaire sans procédure le dit ; sans affaire, les cinq', async () => {
    const avec = await rendre(contexteDossier())
    expect(screen.getByText('Aucune affaire ne répond à ces filtres.')).toBeTruthy()
    avec.unmount()
    retirerFauxPont()

    const sans = await rendre(null)
    expect(resultat(sans.container)).toBe('5 affaires sur 5 · 3 à facturer · forfaits 2\u00a0350,00 €')
    expect((screen.getByLabelText('Aller à une affaire…') as HTMLInputElement).value).toBe('')
  })
})

// Branche sur la base (plan « RIG v3 100 % fonctionnel », lot 20) : les procedures de la base, aucune d'exemple ; Du / Au
// partent au pont (la limite d'examen de RIG v2) ; « Forfait » est la case de RIG v2 ; en panne, le motif et aucune ligne.
describe('EcranCloture branche sur la base', () => {
  const base = {
    role: 'P2700701', affaire: 'GAMMA BASE', demandeur: '', defendeur: 'GAMMA BASE', chambre: '', audience: '', heureAppel: '', classement: '',
    limiteExamen: '2026-11-20', aFacturer: false, dernierCourrier: '', dossier: '2019B27001', numPc: 'P2700701', heureDebut: '', dirigeants: '',
    liquidateurs: 'Me Liquidateur', forfait: '', huissier: '', codePostalVille: '', acteSaisine: '', depot: '', facturation: '', auForfait: true,
  }

  it('montre les procédures lues, la case « au forfait », et relit la base quand les dates changent', async () => {
    const pont = installerFauxPont({
      'EcranCloture.Affaires': () => ({ mode: 'serveur', message: null, lignes: [base], total: 1, aujourdhui: '2026-11-27' }),
    })
    const { container } = render(<EcranCloture ouvrirDossier={vi.fn()} />)
    await vi.waitFor(() => expect(container.querySelector('.rig-lm-synthese')!.textContent).toContain('1 affaire sur 1'))
    expect(screen.queryByText('SARL BOULANGERIE DUVAL')).toBeNull()
    expect(screen.getByText("Limite d'examen")).toBeTruthy()
    const ligne = container.querySelector('tbody tr')!
    expect(ligne.textContent).toContain('GAMMA BASE')
    expect(ligne.textContent).toContain('au forfait')
    // Sans type de classement (les 45 procedures de RIG_DEV au 18/12), la cellule reste vide : plus de puce sans texte (lot 10).
    expect(ligne.querySelector('.rig-lm-pastille')).toBeNull()
    // La limite du 20/11 est depassee au 27/11.
    expect(ligne.className).toContain('rig-table__ligne--alerte')
    expect(container.querySelector('.rig-tcw__exemple')).toBeNull()
    fireEvent.change(container.querySelectorAll('input[type="date"]')[1]!, { target: { value: '2026-12-31' } })
    await vi.waitFor(() => expect(pont.appels).toHaveBeenCalledWith('EcranCloture.Affaires', '', '2026-12-31'))
    // La date filtre au serveur : la ligne lue n'est pas retiree sur sa date d'audience (vide en base).
    expect(container.querySelector('tbody tr')!.textContent).toContain('GAMMA BASE')
  })

  it('en base, aucun montant de forfait invente : la tete, la carte et le pied comptent la case « au forfait »', async () => {
    // La base ne porte que la case PRCLL_FORFAIT_FACTURE (EcranClotureBase.cs, Forfait vide) : « Forfaits 0,00 € » serait faux.
    installerFauxPont({
      'EcranCloture.Affaires': () => ({ mode: 'serveur', message: null, total: 2, aujourdhui: '2026-11-27',
        lignes: [base, { ...base, role: 'P2700702', numPc: 'P2700702', dossier: '2019B27002', auForfait: false, aFacturer: true }] }),
    })
    const { container } = render(<EcranCloture ouvrirDossier={vi.fn()} />)
    await vi.waitFor(() => expect(container.querySelector('.rig-lm-synthese')!.textContent).toContain('2 affaires sur 2'))
    expect(container.textContent).not.toContain('0,00')
    // Ni audience ni chambre en base (choisies a l'enrolement) : la cellule reste vide, pas « undefined/undefined/ ».
    expect(container.textContent).not.toContain('undefined')
    expect(container.querySelector('tbody .rig-lm-identite__objet')!.textContent).toBe('P2700701')
    expect(container.querySelector('.rig-lm-synthese')!.textContent).toContain('1 au forfait')
    const cartes = [...container.querySelectorAll('.rig-lm-carte')]
    expect(cartes[0]!.textContent).toContain('Au forfait')
    expect(cartes[0]!.querySelector('.rig-lm-carte__valeur')!.textContent).toBe('1')
    expect((cartes[0] as HTMLElement).title).toMatch(/1 sur 2$/)
    expect(container.querySelector('.rig-lm-pied')!.textContent).toContain('Au forfait 1')
  })

  it('en panne : le motif, aucune ligne d exemple', async () => {
    installerFauxPont({
      'EcranCloture.Affaires': () => ({ mode: 'erreur', message: 'La base du greffe 3801 ne répond pas.', lignes: [], total: 0, aujourdhui: '2026-11-27' }),
    })
    render(<EcranCloture ouvrirDossier={vi.fn()} />)
    await screen.findByText(/La base du greffe 3801 ne répond pas/)
    expect(screen.queryByText('SARL BOULANGERIE DUVAL')).toBeNull()
    expect(screen.getByText('Aucune affaire ne répond à ces filtres.')).toBeTruthy()
  })

  it('sans serveur : les affaires d exemple sont marquées « exemple »', async () => {
    installerFauxPont({ 'EcranCloture.Affaires': () => ({ mode: 'demo', message: null, lignes: [], total: 0, aujourdhui: '2026-09-09' }) })
    const { container } = render(<EcranCloture ouvrirDossier={vi.fn()} />)
    await screen.findByText('SARL BOULANGERIE DUVAL')
    expect(container.querySelector('.rig-tcw__exemple')!.textContent).toBe('exemple')
  })
})

// Le geste (plan « RIG v3 complet, mesuré par le banc du parcours complet », lot 11) : « Courrier aux débiteurs », écrit par le
// serveur (Serveur/Socle/EcransMain/EcritureCloture.cs, prouvé par tests/ParcoursCompletCheck/Sondes/Cloture.cs) sur les PC affichées ;
// fait, la base est relue (le dernier courrier) ; refusé, l'alerte ; sans serveur, aucun bouton.
describe('EcranCloture : le courrier aux débiteurs', () => {
  const pc = (courrier: string) => ({
    role: 'P4100101', affaire: 'SONDE', demandeur: '', defendeur: 'SONDE', chambre: '', audience: '', heureAppel: '', classement: '',
    limiteExamen: '2026-12-08', aFacturer: true, dernierCourrier: courrier, dossier: '', numPc: 'P4100101', heureDebut: '', dirigeants: '',
    liquidateurs: 'Maître SONDE', forfait: '', huissier: '', codePostalVille: '', acteSaisine: '', depot: '', facturation: '', auForfait: false,
    id: 4100101,
  })

  it('envoie les PC affichées au pont, annonce le compte rendu et relit la base', async () => {
    let fait = false
    const pont = installerFauxPont({
      'EcranCloture.Affaires': () => ({ mode: 'serveur', message: null, lignes: [pc(fait ? '28/11/2026' : '')], total: 1, aujourdhui: '2026-11-28' }),
      'EcranCloture.CourrierDebiteurs': () => {
        fait = true
        return { fait: true, sansEcrivain: false, ids: ['4100101'], message: 'Courrier aux débiteurs : 1 procédure(s) collective(s) traitée(s) (P4100101).' }
      },
    })
    render(<EcranCloture ouvrirDossier={vi.fn()} />)
    fireEvent.click(await screen.findByRole('button', { name: 'Courrier aux débiteurs' }))
    expect((await screen.findByRole('status')).textContent).toContain('1 procédure(s) collective(s) traitée(s)')
    expect(pont.appels).toHaveBeenCalledWith('EcranCloture.CourrierDebiteurs', [4100101], false)
    await vi.waitFor(() => expect(pont.appels.mock.calls.filter((c) => c[0] === 'EcranCloture.Affaires').length).toBe(2))
  })

  it('« À imprimer en convocation » : lit les instances à convoquer, envoie les cochées au geste, la liste se relit', async () => {
    let imprimee = false
    const instance = {
      idInstance: 3500201, role: '2026J35001', repertoire: '2026J35001', idPc: 3500101, numPc: 'P3500101', demandeur: 'Demandeur SA',
      defendeur: 'Défendeur SARL', acteSaisine: 'Requête', enrolement: '2026-11-24', audience: '', heureAudience: '', chambre: '',
      classement: '', heureAppel: '', convocation: '', dateConvocation: '', examenSurvenu: '',
    }
    const pont = installerFauxPont({
      'EcranCloture.Affaires': () => ({ mode: 'serveur', message: null, lignes: [pc('')], total: 1, aujourdhui: '2026-11-28' }),
      'EcranCloture.Enrolements': () => ({ mode: 'serveur', message: null, lignes: [], total: 0 }),
      'EcranCloture.ConvocationsAImprimer': () => ({ mode: 'serveur', message: null, lignes: imprimee ? [] : [instance], total: imprimee ? 0 : 1 }),
      'EcranCloture.ConvoquerRequetes': () => {
        imprimee = true
        return { fait: true, sansEcrivain: false, ids: ['3500201'], message: 'Convocations à imprimer : 1 instance(s) sur requête (2026J35001).' }
      },
    })
    render(<EcranCloture ouvrirDossier={vi.fn()} />)
    fireEvent.click(await screen.findByRole('button', { name: 'Enrôlement / requête' }))
    fireEvent.click(await screen.findByRole('button', { name: 'À imprimer en convocation' }))
    const bouton = await screen.findByRole('button', { name: 'Imprimer les convocations (0)' })
    expect((bouton as HTMLButtonElement).disabled).toBe(true)
    fireEvent.click(await screen.findByRole('checkbox', { name: 'Tout cocher' }))
    // « Tout cocher » et la barre de sélection : le bouton du panneau et celui de la barre impriment les mêmes cochées.
    expect(screen.getByRole('toolbar', { name: 'Actions sur la sélection' }).textContent).toContain('Imprimer les convocations')
    expect(screen.getByRole('button', { name: 'Copier' })).toBeTruthy()
    expect(screen.getByRole('checkbox', { name: 'Imprimer la convocation — 2026J35001 · P3500101' }).getAttribute('aria-checked')).toBe('true')
    fireEvent.click(await screen.findByRole('button', { name: 'Imprimer les convocations' }))
    expect((await screen.findByRole('status')).textContent).toContain('Convocations à imprimer : 1 instance(s) sur requête')
    expect(pont.appels).toHaveBeenCalledWith('EcranCloture.ConvoquerRequetes', [3500201])
    await vi.waitFor(() => expect(pont.appels.mock.calls.filter((c) => c[0] === 'EcranCloture.ConvocationsAImprimer').length).toBe(2))
  })

  it('refuse par le serveur : le refus en alerte ; sans serveur : pas de bouton', async () => {
    installerFauxPont({
      'EcranCloture.Affaires': () => ({ mode: 'serveur', message: null, lignes: [pc('')], total: 1, aujourdhui: '2026-11-28' }),
      'EcranCloture.CourrierDebiteurs': () => ({ fait: false, sansEcrivain: false, ids: [],
        message: 'Le courrier aux débiteurs n\'est pas paramétré (réglage CLOT_EVE_PRO_INCITR) : RIG v2 n\'écrit alors rien. Rien n\'est enregistré.' }),
    })
    render(<EcranCloture ouvrirDossier={vi.fn()} />)
    fireEvent.click(await screen.findByRole('button', { name: 'Courrier aux débiteurs' }))
    expect((await screen.findByRole('alert')).textContent).toContain('CLOT_EVE_PRO_INCITR')
    cleanup(); retirerFauxPont()
    installerFauxPont({ 'EcranCloture.Affaires': () => Demonstration })
    render(<EcranCloture ouvrirDossier={vi.fn()} />)
    await screen.findByText('SARL BOULANGERIE DUVAL')
    expect(screen.queryByRole('button', { name: 'Courrier aux débiteurs' })).toBeNull()
  })
})

// Le geste PRINCIPAL (refus du chef du 28/11/2026) : « Enrôlement sur saisine d'office », le mode 1 de RIG v2 (OPE_SELECT_PC.cs:1776-1899),
// écrit par le serveur (EcritureCloture.EnrolerAsync, prouvé par Sondes/Cloture.cs) sur les PC affichées, à l'audience choisie par sa date
// et son heure ; fait, l'onglet « Enrolement / requete » relit les instances de clôture de la base (EcranCloture.Enrolements).
// L'entrée qui ferait échouer ces tests si l'écran était faux : le clic « Enrôler sur saisine d'office » avec, sur la ligne du liquidateur,
// la date 2026-12-12, l'heure 09:30 et l'appel 09:45 -- le pont doit recevoir exactement [4100102] et cette seule ligne de grille, false.
// Lot 22 : la grille d'enrôlement de RIG v2 a UNE LIGNE PAR LIQUIDATEUR (ultDGVEnrolement, OPE_SELECT_PC.cs:311-409), chacune son audience
// et son « Huissier utilisé si vide ci-dessus ».
describe('EcranCloture : l enrôlement sur saisine d office', () => {
  const pc = {
    role: 'P4100102', affaire: 'SONDE ENROLEMENT SO', demandeur: '', defendeur: 'SONDE ENROLEMENT SO', chambre: '', audience: '', heureAppel: '',
    classement: '', limiteExamen: '2026-12-08', aFacturer: true, dernierCourrier: '', dossier: '', numPc: 'P4100102', heureDebut: '', dirigeants: '',
    liquidateurs: 'MAITRE SONDE Liquidateur', forfait: '', huissier: '', codePostalVille: '', acteSaisine: '', depot: '', facturation: '',
    auForfait: false, id: 4100102,
  }
  const enrolee = {
    idInstance: 4100500, role: '2026F00001', repertoire: '2026000001', idPc: 4100102, numPc: 'P4100102', demandeur: "Saisine d'office",
    defendeur: 'SONDE ENROLEMENT SO', acteSaisine: 'requête du liquidateur', enrolement: '2026-11-28', audience: '2026-12-12', heureAudience: '09:30',
    chambre: '', classement: 'PC', heureAppel: '09:45', convocation: 'ED_CLOTLJ', dateConvocation: '2026-11-28', examenSurvenu: '2026-11-28',
  }

  it('envoie les PC affichées et l audience au pont, annonce le compte rendu et montre l instance relue dans « Enrôlement / requête »', async () => {
    let fait = false
    const pont = installerFauxPont({
      'EcranCloture.Affaires': () => ({ mode: 'serveur', message: null, lignes: fait ? [] : [pc], total: fait ? 0 : 1, aujourdhui: '2026-11-28' }),
      'EcranCloture.EnrolerSurSaisineOffice': () => {
        fait = true
        return { fait: true, sansEcrivain: false, ids: ['4100500'],
                 message: "Enrôlement sur saisine d'office : 1 instance(s) de clôture créée(s), 2026F00001 (PC P4100102)." }
      },
      'EcranCloture.Enrolements': () => ({ mode: 'serveur', message: null, lignes: fait ? [enrolee] : [], total: fait ? 1 : 0 }),
    })
    const { container } = render(<EcranCloture ouvrirDossier={vi.fn()} />)
    await screen.findByText('SONDE ENROLEMENT SO')
    const liq = 'MAITRE SONDE Liquidateur'
    fireEvent.change(screen.getByLabelText(`Date d'audience — ${liq}`), { target: { value: '2026-12-12' } })
    fireEvent.change(screen.getByLabelText(`Heure de début — ${liq}`), { target: { value: '09:30' } })
    fireEvent.change(screen.getByLabelText(`Heure d'appel — ${liq}`), { target: { value: '09:45' } })
    fireEvent.click(screen.getByRole('button', { name: "Enrôler sur saisine d'office" }))
    expect((await screen.findByRole('status')).textContent).toContain('1 instance(s) de clôture créée(s), 2026F00001')
    expect(pont.appels).toHaveBeenCalledWith('EcranCloture.EnrolerSurSaisineOffice', [4100102],
      [{ liquidateur: liq, dateAudience: '2026-12-12', heureAudience: '09:30', classement: '', heureAppel: '09:45', huissier: '' }], false)
    // Relu : l'onglet « Enrolement / requete » montre l'instance, son appel, sa convocation et le 4CLO survenu.
    await vi.waitFor(() => expect(container.querySelector('tbody')!.textContent).toContain('2026F00001'))
    const ligne = container.querySelector('tbody tr')!
    expect(ligne.textContent).toContain('SONDE ENROLEMENT SO')
    expect(ligne.textContent).toContain("Saisine d'office")
    expect(ligne.textContent).toContain('12/12/2026 09:30')
    expect(ligne.textContent).toContain('ED_CLOTLJ')
    expect(ligne.textContent).toContain('28/11/2026')
    expect(pont.appels).toHaveBeenCalledWith('EcranCloture.Enrolements', '', '')
  })

  // En base, l'onglet « Enrolement / requete » liste les INSTANCES relues : le pied les compte, et les cartes et les vues, qui chiffrent
  // la sélection de PC, n'y sont pas (relecture du 28/11 : « 0 affaire affichee » sous 62 instances, capture 22 du lot 11).
  // L'entrée qui ferait échouer ce test si la correction était fausse : 2 PC dans la sélection et 3 instances relues -- un pied qui
  // compte encore la sélection dit « 2 affaires affichees » au lieu de « 3 instances affichees ».
  it('l onglet « Enrôlement / requête » en base compte les instances relues, pas la sélection ; « Sélection PC » garde ses chiffres', async () => {
    const pc2 = { ...pc, role: 'P4100103', affaire: 'SONDE CAPTURE', defendeur: 'SONDE CAPTURE', numPc: 'P4100103', aFacturer: false, id: 4100103 }
    const instances = [
      enrolee,
      { ...enrolee, idInstance: 4100501, role: '2026F00002', idPc: 4100104, numPc: 'P4100104', defendeur: 'AUTRE DEBITEUR', examenSurvenu: '' },
      { ...enrolee, idInstance: 4100502, role: '2026F00003', idPc: 4100105, numPc: 'P4100105', defendeur: 'TROISIEME DEBITEUR' },
    ]
    installerFauxPont({
      'EcranCloture.Affaires': () => ({ mode: 'serveur', message: null, lignes: [pc, pc2], total: 2, aujourdhui: '2026-11-28' }),
      'EcranCloture.Enrolements': () => ({ mode: 'serveur', message: null, lignes: instances, total: 3 }),
    })
    const { container } = render(<EcranCloture ouvrirDossier={vi.fn()} />)
    await screen.findByText('SONDE CAPTURE')
    const pied = () => container.querySelector('.rig-lm-pied')!.textContent!
    expect(pied()).toContain('2 affaires affichées')
    expect(container.querySelector('.rig-lm-cartes')).not.toBeNull()

    fireEvent.click(screen.getByRole('button', { name: 'Enrôlement / requête' }))
    await vi.waitFor(() => expect(container.querySelectorAll('tbody tr')).toHaveLength(3))
    expect(pied()).toContain('3 instances affichées')
    expect(pied()).toContain('Examen survenu 2')
    expect(pied()).not.toContain('affaire')
    expect(pied()).not.toContain('À facturer')
    // Les cartes et les vues chiffrent la sélection de PC : rien à compter ici.
    expect(container.querySelector('.rig-lm-cartes')).toBeNull()
    expect(container.querySelector('.rig-lm-vue')).toBeNull()
    // « Aller a une affaire… » cherche parmi les instances (défendeur, n° de rôle ou n° de PC), et le pied suit.
    const champ = screen.getByLabelText('Aller à une affaire…')
    fireEvent.change(champ, { target: { value: 'P4100104' } })
    expect(container.querySelectorAll('tbody tr')).toHaveLength(1)
    expect(container.querySelector('tbody')!.textContent).toContain('AUTRE DEBITEUR')
    expect(pied()).toContain('1 instance affichée')
    expect(resultat(container)).toBe("1 instance de clôture enrôlée sur 3, les plus recentes d'abord")

    // Jumelle acceptée : de retour sur « Selection PC », la sélection est recomptée.
    fireEvent.change(champ, { target: { value: '' } })
    fireEvent.click(screen.getByRole('button', { name: 'Sélection PC' }))
    expect(pied()).toContain('2 affaires affichées')
    expect(pied()).toContain('À facturer 1')
    expect(container.querySelector('.rig-lm-cartes')).not.toBeNull()
  })

  // Lot 22 : deux PC de deux liquidateurs -- deux lignes de grille, chacune son audience ; la PC du second n'a pas d'huissier, sa ligne le
  // dit et l'huissier se choisit dans le répertoire. L'entrée qui ferait échouer ce test si l'écran était faux : une seule ligne envoyée
  // (l'audience commune d'avant), ou l'huissier absent de la ligne du second liquidateur.
  it('la grille d enrôlement a une ligne par liquidateur, son audience et son huissier ; l onglet relu montre l huissier de la convocation', async () => {
    const second = { ...pc, role: 'P4100104', affaire: 'SONDE SANS HUISSIER', defendeur: 'SONDE SANS HUISSIER', numPc: 'P4100104',
                     liquidateurs: 'MAITRE SECOND Liquidateur', huissier: '', id: 4100104 }
    const premier = { ...pc, huissier: 'SONDE HUISSIER', juges: ['M. SONDE Juge', 'Mme SONDE Suppleante'] }
    const huissiers = [{ id: 4100185, nom: 'SCP SONDE CHOISIE' }, { id: 4100186, nom: 'SCP AUTRE HUISSIER' }]
    let fait = false
    const relues = [
      { ...enrolee, huissierConvocation: 'SONDE HUISSIER' },
      { ...enrolee, idInstance: 4100501, role: '2026F00002', idPc: 4100104, numPc: 'P4100104', defendeur: 'SONDE SANS HUISSIER',
        audience: '2026-12-19', heureAudience: '14:00', heureAppel: '14:15', huissierConvocation: 'SCP SONDE CHOISIE' },
    ]
    const pont = installerFauxPont({
      'EcranCloture.Affaires': () => ({ mode: 'serveur', message: null, lignes: fait ? [] : [premier, second], total: fait ? 0 : 2,
                                        aujourdhui: '2026-11-28', huissiers }),
      'EcranCloture.EnrolerSurSaisineOffice': () => {
        fait = true
        return { fait: true, sansEcrivain: false, ids: ['4100500', '4100501'], message: "Enrôlement sur saisine d'office : 2 instance(s) de clôture créée(s)." }
      },
      'EcranCloture.Enrolements': () => ({ mode: 'serveur', message: null, lignes: fait ? relues : [], total: fait ? 2 : 0 }),
    })
    const { container } = render(<EcranCloture ouvrirDossier={vi.fn()} />)
    await screen.findByText('SONDE SANS HUISSIER')
    const grille = () => container.querySelector('section[aria-label="Grille d\'enrôlement"]')!
    // Deux lignes, triées par liquidateur : chacune « 1/1 » ; la ligne du second dit sa PC sans huissier, celle du premier non.
    const rangs = [...grille().querySelectorAll('tbody tr')]
    expect(rangs.map((tr) => tr.querySelectorAll('td')[1]!.textContent)).toEqual(['MAITRE SECOND Liquidateur', 'MAITRE SONDE Liquidateur'])
    expect(rangs.map((tr) => tr.querySelector('td')!.textContent)).toEqual(['1/1', '1/1'])
    expect(rangs[0]!.textContent).toContain('1 affaire sans huissier')
    expect(rangs[1]!.textContent).not.toContain('sans huissier')
    // Les juges-commissaires (colonne de RIG v2 2026.6.6) : le premier sous l'affaire et le nombre des autres, tous dans la bulle ; rien sans juge lu.
    const nommee = [...container.querySelectorAll('.rig-lm-identite__objet')].map((o) => o.textContent)
    expect(nommee.filter((t) => t?.includes('juge M. SONDE Juge (+1)'))).toHaveLength(1)
    expect(nommee.filter((t) => t?.includes('juge '))).toHaveLength(1)
    // Le choix de l'huissier : les huissiers du répertoire.
    const choix = screen.getByLabelText('Huissier utilisé si vide ci-dessus — MAITRE SECOND Liquidateur') as HTMLSelectElement
    expect([...choix.options].map((o) => o.textContent)).toEqual(['(aucun)', 'SCP SONDE CHOISIE', 'SCP AUTRE HUISSIER'])

    for (const [liq, date, heure, appel] of [['MAITRE SONDE Liquidateur', '2026-12-12', '09:30', '09:45'],
                                             ['MAITRE SECOND Liquidateur', '2026-12-19', '14:00', '14:15']] as const) {
      fireEvent.change(screen.getByLabelText(`Date d'audience — ${liq}`), { target: { value: date } })
      fireEvent.change(screen.getByLabelText(`Heure de début — ${liq}`), { target: { value: heure } })
      fireEvent.change(screen.getByLabelText(`Heure d'appel — ${liq}`), { target: { value: appel } })
    }
    fireEvent.change(choix, { target: { value: '4100185' } })
    fireEvent.click(screen.getByRole('button', { name: "Enrôler sur saisine d'office" }))
    expect((await screen.findByRole('status')).textContent).toContain('2 instance(s) de clôture créée(s)')
    expect(pont.appels).toHaveBeenCalledWith('EcranCloture.EnrolerSurSaisineOffice', [4100102, 4100104], [
      { liquidateur: 'MAITRE SECOND Liquidateur', dateAudience: '2026-12-19', heureAudience: '14:00', classement: '', heureAppel: '14:15', huissier: '4100185' },
      { liquidateur: 'MAITRE SONDE Liquidateur', dateAudience: '2026-12-12', heureAudience: '09:30', classement: '', heureAppel: '09:45', huissier: '' },
    ], false)
    // Relu : chaque instance à sa propre audience, la convocation avec son huissier.
    await vi.waitFor(() => expect(container.querySelectorAll('tbody tr')).toHaveLength(2))
    const [un, deux] = [...container.querySelectorAll('tbody tr')]
    expect(un!.textContent).toContain('12/12/2026 09:30')
    expect(un!.textContent).toContain('huissier SONDE HUISSIER')
    expect(deux!.textContent).toContain('19/12/2026 14:00')
    expect(deux!.textContent).toContain('huissier SCP SONDE CHOISIE')
    // La grille ne vaut que pour « Selection PC ».
    expect(container.querySelector('section[aria-label="Grille d\'enrôlement"]')).toBeNull()
  })

  it('refuse par le serveur : le refus en alerte, l étape « Sélection PC » reste ; sans serveur : pas de bouton', async () => {
    installerFauxPont({
      'EcranCloture.Affaires': () => ({ mode: 'serveur', message: null, lignes: [pc], total: 1, aujourdhui: '2026-11-28' }),
      'EcranCloture.EnrolerSurSaisineOffice': () => ({ fait: false, sansEcrivain: false, ids: [],
        message: 'En enrôlement sur SO, vous devez sélectionner une audience pour le liquidateur MAITRE SONDE Liquidateur' }),
    })
    render(<EcranCloture ouvrirDossier={vi.fn()} />)
    fireEvent.click(await screen.findByRole('button', { name: "Enrôler sur saisine d'office" }))
    expect((await screen.findByRole('alert')).textContent).toContain('vous devez sélectionner une audience')
    expect(screen.getByText('Sélection des procédures collectives')).toBeTruthy()
    cleanup(); retirerFauxPont()
    installerFauxPont({ 'EcranCloture.Affaires': () => Demonstration })
    render(<EcranCloture ouvrirDossier={vi.fn()} />)
    await screen.findByText('SARL BOULANGERIE DUVAL')
    expect(screen.queryByRole('button', { name: "Enrôler sur saisine d'office" })).toBeNull()
  })
})
