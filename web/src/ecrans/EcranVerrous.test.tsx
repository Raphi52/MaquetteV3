import { afterEach, describe, expect, it, vi } from 'vitest'
import { cleanup, fireEvent, render, screen, waitFor, within } from '@testing-library/react'
import { EcranVerrous, societeEtObjet, type LigneVerrou, type VueVerrous } from './EcranVerrous'
import { installerFauxPont, retirerFauxPont } from '../test/faux-pont'
import { contexteDossier } from '../test/dossier'

afterEach(() => { cleanup(); retirerFauxPont() })

/** L'agent connecte, tel que le pont le donne (EcranVerrous.MonLogin, Pont/EcranVerrousBase.cs). */
const Moi = 'A. MARTIN'
/** Le faux pont de l'ecran : qui est connecte, et ses verrous (par defaut, ceux de `vue`). */
const pontVerrous = (reponses: Parameters<typeof installerFauxPont>[0] = {}) =>
  installerFauxPont({ 'EcranVerrous.MonLogin': () => Moi, 'EcranVerrous.Verrouilles': vue, ...reponses })

/** La synthese de la tete de liste (« 2 dossier(s) · 2 detenteur(s) · plus ancien 11 j »). */
const synthese = (c: HTMLElement) => c.querySelector('.rig-lm-synthese')?.textContent ?? ''

// Le calcul (filtre, tri, age, detenteurs) est fait par Pont/EcranVerrous.cs
// et execute par tests/AlertesCheck. Ici : l'ecran AFFICHE ce que le pont rend,
// et lui transmet le bon login et la bonne bascule.
const lignes: LigneVerrou[] = [
  { dossier: '004151', nom: 'Depot de bilan - TRANSNORD SA', statut: 'alerte', etat: 'En controle', utilisateur: 'C. BENIER', age: 11 },
  { dossier: '004176', nom: 'Modification - SCI DU PARC', statut: 'alerte', etat: 'En controle', utilisateur: 'M. DURAND', age: 9 },
  { dossier: '004179', nom: 'Radiation - MARTIN EURL', statut: 'attente', etat: 'En controle', utilisateur: Moi, age: 4 },
]

function vue(utilisateur: unknown, moiCompris: unknown): VueVerrous {
  const l = lignes.filter((x) => moiCompris === true || x.utilisateur !== utilisateur)
  const noms = [...new Set(l.map((x) => x.utilisateur))].sort()
  return { lignes: l, detenteurs: noms.map((u) => ({ utilisateur: u, nombre: l.filter((x) => x.utilisateur === u).length })) }
}

describe('EcranVerrous', () => {
  it('affiche les dossiers retenus par un autre poste, avec leur compte et leurs detenteurs', async () => {
    const pont = pontVerrous()
    const { container } = render(<EcranVerrous ouvrirDossier={vi.fn()} />)

    await waitFor(() => expect(synthese(container)).toBe('2 dossier(s) · 2 detenteur(s) · plus ancien 11 j'))
    expect(pont.appels).toHaveBeenCalledWith('EcranVerrous.Verrouilles', Moi, false)
    const rangees = container.querySelectorAll('tbody tr')
    expect(rangees).toHaveLength(2)
    // Une ligne : la societe en gras, l'objet et le numero en gris ; l'etat en point colore.
    expect([...rangees[0]!.querySelectorAll('td:not(.rig-lm-cellule-case)')].map((td) => td.textContent))
      .toEqual(['TRANSNORD SADepot de bilan · 004151', 'En controle', 'C. BENIER', '11 j'])
    expect(rangees[0]!.querySelector('.rig-lm-avatar')).toBeNull()
    expect(rangees[0]!.querySelector('.rig-lm-etat')!.className).toBe('rig-lm-etat rig-lm-t-rouge')
    expect(rangees[0]!.getAttribute('title')).toBe('Ouvrir l\'affaire 004151')
    expect(container.querySelector('.rig-lm-pied')!.textContent).toBe('2 dossier(s) affiche(s)Clic sur une ligne pour ouvrir l\'affaire.')
    expect(container.querySelectorAll('.rig-alerte__titre + .rig-alerte__detail')).toHaveLength(2)
    expect([...container.querySelectorAll('.rig-alerte__titre')].map((e) => e.textContent)).toEqual(['C. BENIER', 'M. DURAND'])
  })

  it('« Inclure mes propres dossiers » redemande au pont avec la bascule allumee', async () => {
    const pont = pontVerrous()
    const { container } = render(<EcranVerrous ouvrirDossier={vi.fn()} />)
    await waitFor(() => expect(synthese(container)).toMatch(/^2 dossier\(s\)/))

    const bascule = screen.getByRole('button', { name: 'Inclure mes propres dossiers' })
    expect(bascule.className).toBe('rig-bascule')
    fireEvent.click(bascule)

    await waitFor(() => expect(synthese(container)).toMatch(/^3 dossier\(s\)/))
    expect(bascule.className).toBe('rig-bascule rig-bascule--actif')
    expect(pont.appels).toHaveBeenLastCalledWith('EcranVerrous.Verrouilles', Moi, true)
    // Le detenteur a l'etat d'attente prend le point orange.
    expect(container.querySelectorAll('tbody tr')[2]!.querySelector('.rig-lm-etat')!.className).toBe('rig-lm-etat rig-lm-t-orange')
  })

  it('« Mon login » change le poste de reference', async () => {
    const pont = pontVerrous()
    const { container } = render(<EcranVerrous ouvrirDossier={vi.fn()} />)
    await waitFor(() => expect(synthese(container)).toMatch(/^2 dossier\(s\)/))

    fireEvent.change(screen.getByLabelText('Mon login'), { target: { value: 'C. BENIER' } })
    await waitFor(() => expect(pont.appels)
      .toHaveBeenLastCalledWith('EcranVerrous.Verrouilles', 'C. BENIER', false))
    await waitFor(() => expect(screen.queryByText('TRANSNORD SA')).toBeNull())
    expect(synthese(container)).toMatch(/^2 dossier\(s\)/)
  })

  it('remonte le NUMERO clique a la coquille Blazor', async () => {
    pontVerrous()
    const ouvrirDossier = vi.fn()
    render(<EcranVerrous ouvrirDossier={ouvrirDossier} />)

    fireEvent.click(await screen.findByText('004176'))
    expect(ouvrirDossier).toHaveBeenCalledWith('004176')
  })

  it('dit qu\'aucun dossier n\'est retenu, mais seulement une fois la reponse arrivee', async () => {
    let repondre: (v: VueVerrous) => void = () => {}
    const pont = pontVerrous({ 'EcranVerrous.Verrouilles': () => new Promise<VueVerrous>((r) => { repondre = r }) })
    const { container } = render(<EcranVerrous ouvrirDossier={vi.fn()} />)

    await waitFor(() => expect(pont.appels).toHaveBeenCalledWith('EcranVerrous.Verrouilles', Moi, false))
    expect(screen.queryByText('Aucun dossier n\'est retenu par un autre poste.')).toBeNull()
    expect(container.querySelector('.rig-lm-synthese')!.textContent).toBe('')

    repondre({ lignes: [], detenteurs: [] })
    await screen.findByText('Aucun dossier n\'est retenu par un autre poste.')
    expect(synthese(container)).toBe('0 dossier(s)')
  })

  it('ignore une reponse perimee arrivee apres une plus recente', async () => {
    const enAttente: Array<{ args: unknown[]; repondre: (v: VueVerrous) => void }> = []
    pontVerrous({
      'EcranVerrous.Verrouilles': (...args) => new Promise<VueVerrous>((r) => { enAttente.push({ args, repondre: r }) }),
    })
    const { container } = render(<EcranVerrous ouvrirDossier={vi.fn()} />)
    await waitFor(() => expect(enAttente).toHaveLength(1))
    fireEvent.click(screen.getByRole('button', { name: 'Inclure mes propres dossiers' }))
    await waitFor(() => expect(enAttente).toHaveLength(2))

    enAttente[1]!.repondre(vue(Moi, true))
    await waitFor(() => expect(synthese(container)).toMatch(/^3 dossier\(s\)/))
    enAttente[0]!.repondre(vue(Moi, false))
    await new Promise((r) => setTimeout(r, 0))
    expect(synthese(container)).toMatch(/^3 dossier\(s\)/)
  })
})

// TRA-007 CA06 (lot 36 du plan « Reconstruction de RIG — phase 3 », 22/12/2026) : « Mon login » part de l'agent connecte, que le
// pont donne (EcranVerrous.MonLogin) -- jamais d'un nom ecrit dans l'ecran ; ses verrous et ses affaires tenues sont ecartes tant que
// « Inclure mes propres dossiers » est eteint ; il peut taper un autre nom. Le format et la comparaison : Pont/EcranVerrousBase.cs
// (MonLoginDe, EstAMoi), executes par tests/EcransMainBaseCheck.
describe('EcranVerrous : « Mon login » part de l\'agent connecte', () => {
  const detenusPar = (c: HTMLElement) => [...c.querySelectorAll('tbody tr')].map((tr) => tr.querySelectorAll('td')[3]?.textContent)

  it('TRA-007 CA06 : l\'agent connecte « A. MARTIN » voit son nom dans « Mon login » et ses propres verrous ecartes', async () => {
    const pont = pontVerrous({ 'EcranVerrous.Affaires': () => ({ affaires: [], mode: 'serveur', message: null }) })
    const { container } = render(<EcranVerrous ouvrirDossier={vi.fn()} />)

    const champ = screen.getByLabelText('Mon login') as HTMLInputElement
    await waitFor(() => expect(champ.value).toBe('A. MARTIN'))
    await waitFor(() => expect(synthese(container)).toBe('2 dossier(s) · 2 detenteur(s) · plus ancien 11 j'))
    // Aucune lecture avant de savoir qui est connecte : la premiere est deja la sienne.
    expect(pont.appels.mock.calls.filter(([nom]) => nom === 'EcranVerrous.Verrouilles')).toEqual([['EcranVerrous.Verrouilles', 'A. MARTIN', false]])
    expect(detenusPar(container)).toEqual(['C. BENIER', 'M. DURAND'])
    expect(screen.queryByText('MARTIN EURL')).toBeNull()

    // Ses verrous reviennent avec « Inclure mes propres dossiers ».
    fireEvent.click(screen.getByRole('button', { name: 'Inclure mes propres dossiers' }))
    await waitFor(() => expect(detenusPar(container)).toEqual(['C. BENIER', 'M. DURAND', 'A. MARTIN']))
    fireEvent.click(screen.getByRole('button', { name: 'Inclure mes propres dossiers' }))
    await waitFor(() => expect(detenusPar(container)).toEqual(['C. BENIER', 'M. DURAND']))

    // Les affaires tenues se lisent au meme nom.
    fireEvent.click(screen.getByRole('button', { name: 'Affaires verrouillees' }))
    await waitFor(() => expect(pont.appels).toHaveBeenLastCalledWith('EcranVerrous.Affaires', 'A. MARTIN', false))
    fireEvent.click(screen.getByRole('button', { name: 'Affaires verrouillees' }))

    // Un autre nom tape : ce sont ses verrous a lui qui sont ecartes.
    fireEvent.change(champ, { target: { value: 'C. BENIER' } })
    await waitFor(() => expect(detenusPar(container)).toEqual(['M. DURAND', 'A. MARTIN']))
    expect(pont.appels).toHaveBeenLastCalledWith('EcranVerrous.Verrouilles', 'C. BENIER', false)
  })

  it('une frappe arrivee avant la reponse du pont est gardee', async () => {
    let annoncer: (moi: string) => void = () => {}
    const pont = pontVerrous({ 'EcranVerrous.MonLogin': () => new Promise<string>((r) => { annoncer = r }) })
    render(<EcranVerrous ouvrirDossier={vi.fn()} />)
    const champ = screen.getByLabelText('Mon login') as HTMLInputElement
    expect(champ.value).toBe('')
    fireEvent.change(champ, { target: { value: 'M. DURAND' } })
    annoncer('A. MARTIN')
    await waitFor(() => expect(pont.appels).toHaveBeenLastCalledWith('EcranVerrous.Verrouilles', 'M. DURAND', false))
    expect(champ.value).toBe('M. DURAND')
    expect(pont.appels.mock.calls.filter(([nom]) => nom === 'EcranVerrous.Verrouilles')).toHaveLength(1)
  })
})

// Ouvert depuis la page d'une affaire : « qui tient ce dossier ? » -- la liste se
// limite a elle, une bascule rend la liste entiere (plan « Vue du dossier », lot 2).
describe('EcranVerrous ouvert depuis une affaire', () => {
  it('ne montre que son verrou ; la bascule rend toute la liste', async () => {
    pontVerrous()
    const { container } = render(<EcranVerrous ouvrirDossier={vi.fn()} dossier={contexteDossier()} />)
    await waitFor(() => expect(synthese(container)).toMatch(/^1 dossier\(s\)/))
    expect([...container.querySelectorAll('tbody tr td:not(.rig-lm-cellule-case)')].map((td) => td.textContent).slice(0, 3))
      .toEqual(['SCI DU PARCModification · 004176', 'En controle', 'M. DURAND'])

    const bascule = screen.getByRole('button', { name: 'Dossier 004176 seulement' })
    expect(bascule.className).toBe('rig-bascule rig-bascule--actif')
    fireEvent.click(bascule)
    await waitFor(() => expect(synthese(container)).toMatch(/^2 dossier\(s\)/))
    expect(bascule.className).toBe('rig-bascule')
  })

  it('une affaire que personne d\'autre ne tient le dit ; sans affaire, ni bascule ni filtre', async () => {
    pontVerrous()
    const avec = render(<EcranVerrous ouvrirDossier={vi.fn()} dossier={contexteDossier({ numero: '004179' })} />)
    expect(await screen.findByText('Le dossier 004179 n\'est retenu par aucun autre poste.')).toBeTruthy()
    avec.unmount()

    const sans = render(<EcranVerrous ouvrirDossier={vi.fn()} dossier={null} />)
    await waitFor(() => expect(synthese(sans.container)).toMatch(/^2 dossier\(s\)/))
    expect(screen.queryByRole('button', { name: /seulement$/ })).toBeNull()
  })
})

// « Aller a un dossier… » (Ctrl K) filtre la liste AFFICHEE, sans redemander au pont ; Entree ouvre le seul restant.
describe('EcranVerrous, filtre rapide', () => {
  it('Ctrl K pose le curseur dans le champ ; la frappe filtre ; Entree ouvre le seul dossier restant', async () => {
    const pont = pontVerrous()
    const ouvrirDossier = vi.fn()
    const { container } = render(<EcranVerrous ouvrirDossier={ouvrirDossier} />)
    await waitFor(() => expect(synthese(container)).toMatch(/^2 dossier\(s\)/))
    const appels = pont.appels.mock.calls.length

    const champ = screen.getByLabelText('Aller a un dossier…') as HTMLInputElement
    // fireEvent rend faux quand la touche est marquee traitee (preventDefault) : la palette ne la recoit pas.
    expect(fireEvent.keyDown(window, { key: 'k', ctrlKey: true })).toBe(false)
    expect(document.activeElement).toBe(champ)
    fireEvent.change(champ, { target: { value: 'durand' } })
    expect(container.querySelectorAll('tbody tr')).toHaveLength(1)
    expect(synthese(container)).toBe('1 dossier(s) · 1 detenteur(s) · plus ancien 9 j')
    fireEvent.keyDown(champ, { key: 'Enter' })
    expect(ouvrirDossier).toHaveBeenCalledWith('004176')
    expect(pont.appels.mock.calls.length).toBe(appels)

    fireEvent.change(champ, { target: { value: 'zzz' } })
    expect(screen.getByText('Aucun des 2 dossiers ne contient « zzz ».')).toBeTruthy()
  })

  it('separe la societe de l\'objet', () => {
    expect(societeEtObjet('Depot de bilan - TRANSNORD SA')).toEqual({ societe: 'TRANSNORD SA', objet: 'Depot de bilan' })
    expect(societeEtObjet('TRANSNORD SA')).toEqual({ societe: 'TRANSNORD SA', objet: '' })
  })
})

// D'ou viennent les verrous (plan « RIG v3 100 % fonctionnel », lot 9) : la demonstration est marquee « exemple », la base ne
// l'est pas, une panne montre son motif et AUCUNE ligne (Pont/EcranVerrousBase.cs).
describe('EcranVerrous : provenance des verrous', () => {
  it('sans serveur, les verrous de demonstration sont marques « exemple »', async () => {
    pontVerrous({ 'EcranVerrous.Verrouilles': (u: unknown, m: unknown) => ({ ...vue(u, m), mode: 'demo', message: null }) })
    const { container } = render(<EcranVerrous ouvrirDossier={vi.fn()} />)
    await screen.findByText('TRANSNORD SA')
    expect(container.querySelector('[role="note"]')!.textContent).toContain('Verrous de démonstration')
  })

  it('branche au serveur, les verrous de la base, sans mention', async () => {
    pontVerrous({ 'EcranVerrous.Verrouilles': (u: unknown, m: unknown) => ({ ...vue(u, m), mode: 'serveur', message: null }) })
    const { container } = render(<EcranVerrous ouvrirDossier={vi.fn()} />)
    await screen.findByText('TRANSNORD SA')
    expect(container.querySelector('[role="note"]')).toBeNull()
  })

  it('en panne, le motif et aucun verrou (jamais la demonstration a la place)', async () => {
    pontVerrous({ 'EcranVerrous.Verrouilles': () => ({ lignes: [], detenteurs: [], mode: 'erreur', message: 'La base du greffe 3801 ne répond pas.' }) })
    const { container } = render(<EcranVerrous ouvrirDossier={vi.fn()} />)
    expect((await screen.findByRole('alert')).textContent).toContain('La base du greffe 3801 ne répond pas.')
    expect(container.querySelectorAll('tbody tr.rig-lm-ligne')).toHaveLength(0)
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

describe('EcranVerrous — sélection multiple', () => {
  it('cle par rang : deux demandes d\'un meme dossier se cochent a part ; Copier ; le filtre resserre la selection', async () => {
    const doublees: LigneVerrou[] = [...lignes, { ...lignes[0]!, nom: 'Modification - TRANSNORD SA', utilisateur: 'M. DURAND', age: 2 }]
    pontVerrous({ 'EcranVerrous.Verrouilles': (): VueVerrous => ({ lignes: doublees, detenteurs: [] }) })
    const ouvrirDossier = vi.fn()
    const { container } = render(<EcranVerrous ouvrirDossier={ouvrirDossier} />)
    await waitFor(() => expect(container.querySelectorAll('tbody tr')).toHaveLength(4))
    const cases = screen.getAllByRole('checkbox', { name: 'Cocher le dossier 004151' })
    expect(cases).toHaveLength(2)
    fireEvent.click(cases[1]!)
    expect(ouvrirDossier).not.toHaveBeenCalled()
    expect([...container.querySelectorAll('tbody tr')].map((tr) => tr.classList.contains('rig-lm-cochee'))).toEqual([false, false, false, true])
    expect((await copierLaSelection()).split('\r\n')).toEqual([
      'Dossier\tNom\tEtat\tDetenu par\tDepuis (jours)',
      '004151\tModification - TRANSNORD SA\tEn controle\tM. DURAND\t2',
    ])
    fireEvent.click(screen.getByRole('checkbox', { name: 'Tout cocher' }))
    expect(barreSelection().textContent).toContain('4sélectionnées')
    fireEvent.change(screen.getByRole('textbox', { name: 'Aller a un dossier…' }), { target: { value: 'durand' } })
    expect(barreSelection().textContent).toContain('2sélectionnées')
  })
})
