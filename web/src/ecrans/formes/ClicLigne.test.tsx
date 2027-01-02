// LE CLIC SUR UNE LIGNE (conv-3050, 21/12/2026) : « ya des menus ou j'arrive sur une liste et puis plus rien il se passe rien quand je click
// sur un element de la liste ». Cause lue : TableLignes (commun.tsx) ne branchait le clic de la rangee que sur `ouvrir`, que seules les
// formes Fiche, Consultation (Resultats.tsx) et Saisie passent. File (52 procedures du menu), Audience, Operation et les formes par lot
// n'en passent pas : la rangee prenait la main et le voile du survol (.rig-table tbody tr, rig-accueil.css), et le clic ne faisait rien --
// seuls le chevron et la case reagissaient. La regle : un clic sur la rangee fait ce que fait son chevron (deplier son detail) ; sans
// detail, il coche sa case ; sans l'un ni l'autre, la rangee est inerte (ni main ni voile).

import { afterEach, describe, expect, it, vi } from 'vitest'
import { cleanup, fireEvent, render, waitFor, within } from '@testing-library/react'
import { EcranGenere } from '../EcranGenere'
import { TableLignes, dossierDeLigne, type LigneTenue } from './commun'
import type { DescripteurEcranVue, LigneEcranVue } from '../../plan/types'
import { installerFauxPont, retirerFauxPont } from '../../test/faux-pont'

afterEach(() => { cleanup(); retirerFauxPont() })

const relances: DescripteurEcranVue = {
  code: 'PROC_DBE_RELANCE', titre: 'Relances bénéficiaires', forme: 'File', sujet: 'entreprises', recherche: 'Rechercher…', criteres: [],
  valider: 'Générer les courriers de relance', gestes: ['Générer les courriers de relance'], rang: 1,
  etats: [{ code: 'AFaire', libelle: 'À relancer', icone: 'a-traiter' }, { code: 'Validee', libelle: 'Relancée', icone: 'valide' }],
  groupes: ['DBE non déposée'], marches: [], parametres: [], colonnes: [], lignes: [],
  sections: [{ titre: 'Relance', consigne: 'Le courrier part au représentant légal.', obligatoire: false, champs: [] }],
}
const axe: LigneEcranVue = { nom: 'AXE SAS', precisions: 'Relance 1 due', groupe: 'DBE non déposée', etat: 'AFaire', faites: [], id: 'dossier:1' }
const sldi: LigneEcranVue = { nom: 'SLDI', precisions: 'Relance 1 due', groupe: 'DBE non déposée', etat: 'AFaire', faites: [], id: 'dossier:2' }

const rangee = (c: HTMLElement, nom: string) =>
  [...c.querySelectorAll<HTMLTableRowElement>('tbody tr:not(.rig-eg-detail)')].find((tr) => tr.textContent?.includes(nom))!

describe('Un clic sur une ligne d’écran généré fait quelque chose', () => {
  it('File : cliquer la ligne déplie son détail, comme le chevron ; un second clic le replie', async () => {
    installerFauxPont({ 'EcranGenere.Lignes': () => ({ mode: 'base', message: null, greffe: '3801', lignes: [axe, sldi], exemples: [] }) })
    const { container } = render(<EcranGenere descripteur={relances} />)
    await waitFor(() => expect(rangee(container, 'AXE SAS')).toBeTruthy())
    const ligne = rangee(container, 'AXE SAS')
    expect(ligne.className).toContain('rig-eg-ligne--ouvrable')

    fireEvent.click(within(ligne).getByText('AXE SAS'))
    expect(container.querySelectorAll('.rig-eg-detail')).toHaveLength(1)
    expect(ligne.nextElementSibling?.className).toBe('rig-eg-detail')
    // Le contenu de la ligne, pas le mode d'emploi des sections (le même pour toutes les lignes).
    expect(ligne.nextElementSibling?.textContent).toContain('ÉtatÀ relancer')
    expect(ligne.nextElementSibling?.textContent).not.toContain('Le courrier part au représentant légal.')
    // Les précisions, que la ligne coupe à la largeur de sa colonne, s'y lisent en entier.
    expect(ligne.nextElementSibling?.textContent).toContain('Relance 1 due')

    fireEvent.click(within(ligne).getByText('AXE SAS'))
    expect(container.querySelector('.rig-eg-detail')).toBeNull()
  })

  it('File : la case et le menu « … » gardent leur geste, sans déplier la ligne', async () => {
    installerFauxPont({ 'EcranGenere.Lignes': () => ({ mode: 'base', message: null, greffe: '3801', lignes: [axe, sldi], exemples: [] }) })
    const { container } = render(<EcranGenere descripteur={relances} />)
    await waitFor(() => expect(rangee(container, 'SLDI')).toBeTruthy())
    const ligne = rangee(container, 'SLDI')
    const caseLigne = within(ligne).getByRole('checkbox') as HTMLInputElement
    fireEvent.click(caseLigne)
    expect(caseLigne.checked).toBe(true)
    fireEvent.click(within(ligne).getByRole('button', { name: 'Actions — SLDI' }))
    expect(container.querySelector('.rig-eg-detail')).toBeNull()
  })

  const d: DescripteurEcranVue = { ...relances, forme: 'Fiche', sections: [] }
  const tenue = (l: LigneEcranVue, i: number): LigneTenue => ({ ...l, i })

  it('sans détail (formes par lot) : cliquer la ligne coche sa case ; une ligne figée ne se coche pas', () => {
    const basculer = vi.fn()
    const lignes = [tenue(axe, 0), tenue({ ...sldi, etat: 'Validee' }, 1)]
    const { container } = render(
      <TableLignes d={d} vue={null} lignes={lignes} total={2}
                   cases={{ cochees: new Set(), basculer, cochable: (l) => l.etat === 'AFaire' }} />)
    fireEvent.click(within(rangee(container, 'AXE SAS')).getByText('AXE SAS'))
    expect(basculer).toHaveBeenCalledWith(0)
    expect(rangee(container, 'AXE SAS').className).toContain('rig-eg-ligne--ouvrable')
    fireEvent.click(within(rangee(container, 'SLDI')).getByText('SLDI'))
    expect(basculer).toHaveBeenCalledTimes(1)
    expect(rangee(container, 'SLDI').className).toContain('rig-table__ligne--inerte')
  })

  it('ni détail, ni case, ni ouverture : la ligne est inerte (ni main ni voile au survol)', () => {
    const { container } = render(<TableLignes d={d} vue={null} lignes={[tenue(axe, 0)]} total={1} />)
    expect(rangee(container, 'AXE SAS').className).toContain('rig-table__ligne--inerte')
  })
})

// L'OUVERTURE DU DOSSIER (conv-3050, suite : « une liste et on consulte et c tout ? » -- « ouai fais ca ») : dans la page, un clic sur une
// ligne de file ouvre le dossier qu'elle nomme -- par son numero de gestion, ou par son SIREN que la base traduit (EcranGenere.Dossier).
describe('File : un clic sur une ligne ouvre le dossier qu’elle nomme', () => {
  const parSiren: LigneEcranVue = { ...axe, nom: 'PALEOTIME · SIREN 491 934 055' }
  const parGestion: LigneEcranVue = { ...sldi, nom: 'EPSILON SARL · 2001 B 00005' }
  const sansNumero: LigneEcranVue = { ...sldi, nom: 'Pli 12', id: 'pli:12' }
  const lignesDeLaBase = (lignes: LigneEcranVue[]) => () => ({ mode: 'base', message: null, greffe: '3801', lignes, exemples: [] })

  it('par son SIREN : la base donne son numéro de gestion, la page ouvre ce dossier', async () => {
    const pont = installerFauxPont({
      'EcranGenere.Lignes': lignesDeLaBase([parSiren]),
      'EcranGenere.Dossier': () => ({ numero: '2008B00417', message: null }),
    })
    const ouvrirDossier = vi.fn()
    const { container } = render(<EcranGenere descripteur={relances} ouvrirDossier={ouvrirDossier} />)
    await waitFor(() => expect(rangee(container, 'PALEOTIME')).toBeTruthy())
    fireEvent.click(within(rangee(container, 'PALEOTIME')).getByText('PALEOTIME'))
    await waitFor(() => expect(ouvrirDossier).toHaveBeenCalledWith('2008B00417'))
    expect(pont.appels).toHaveBeenCalledWith('EcranGenere.Dossier', '491 934 055')
    // Le clic ouvre le dossier : il ne deplie plus la ligne (le chevron garde l'explication de la procedure).
    expect(container.querySelector('.rig-eg-detail')).toBeNull()
    expect(container.textContent).toContain('Un clic ouvre le dossier')
  })

  it('par son numéro de gestion : ouvert tout de suite, sans chercher ; aussi par « Ouvrir le dossier » du menu « … »', async () => {
    const pont = installerFauxPont({ 'EcranGenere.Lignes': lignesDeLaBase([parGestion]) })
    const ouvrirDossier = vi.fn()
    const { container } = render(<EcranGenere descripteur={relances} ouvrirDossier={ouvrirDossier} />)
    await waitFor(() => expect(rangee(container, 'EPSILON SARL')).toBeTruthy())
    fireEvent.click(within(rangee(container, 'EPSILON SARL')).getByText('EPSILON SARL'))
    expect(ouvrirDossier).toHaveBeenCalledWith('2001B00005')
    fireEvent.click(within(rangee(container, 'EPSILON SARL')).getByRole('button', { name: /^Actions/ }))
    fireEvent.click([...document.querySelectorAll('button')].find((b) => b.textContent === 'Ouvrir le dossier')!)
    expect(ouvrirDossier).toHaveBeenCalledTimes(2)
    expect(pont.appels).not.toHaveBeenCalledWith('EcranGenere.Dossier', expect.anything())
  })

  it('un SIREN sans dossier dans la base : le motif en refus, rien ne s’ouvre', async () => {
    installerFauxPont({
      'EcranGenere.Lignes': lignesDeLaBase([parSiren]),
      'EcranGenere.Dossier': () => ({ numero: null, message: 'Aucun dossier RCS au SIREN 491 934 055 dans la base du greffe 3801.' }),
    })
    const ouvrirDossier = vi.fn()
    const { container } = render(<EcranGenere descripteur={relances} ouvrirDossier={ouvrirDossier} />)
    await waitFor(() => expect(rangee(container, 'PALEOTIME')).toBeTruthy())
    fireEvent.click(within(rangee(container, 'PALEOTIME')).getByText('PALEOTIME'))
    await waitFor(() => expect(container.querySelector('.rig-eg-annonce')?.textContent)
      .toBe('Refus Aucun dossier RCS au SIREN 491 934 055 dans la base du greffe 3801.'))
    expect(ouvrirDossier).not.toHaveBeenCalled()
  })

  // LA ROUE (conv-3052, 21/12/2026 : « ya pas de spinner alors qu'elle tourne ») : le SIREN se cherche au serveur -- la recherche « Dossier
  // RCS » puis la fiche de chaque dossier trouve (PlanTravailPalette.DossiersRcsAsync) -- et rien ne bougeait a l'ecran pendant ce temps.
  it('pendant la recherche par SIREN : une roue sur la ligne, un second clic ne relance rien, la roue part à la réponse', async () => {
    let repondre: (v: unknown) => void = () => {}
    const pont = installerFauxPont({
      'EcranGenere.Lignes': lignesDeLaBase([parSiren]),
      'EcranGenere.Dossier': () => new Promise((r) => { repondre = r }),
    })
    const ouvrirDossier = vi.fn()
    const { container } = render(<EcranGenere descripteur={relances} ouvrirDossier={ouvrirDossier} />)
    await waitFor(() => expect(rangee(container, 'PALEOTIME')).toBeTruthy())
    fireEvent.click(within(rangee(container, 'PALEOTIME')).getByText('PALEOTIME'))
    const ligne = rangee(container, 'PALEOTIME')
    expect(ligne.getAttribute('aria-busy')).toBe('true')
    expect(within(ligne).getByRole('status').textContent).toBe('Ouverture du dossier…')
    expect(ligne.querySelector('[role="status"] .rig-roue')).not.toBeNull()
    fireEvent.click(within(ligne).getByText('PALEOTIME'))
    await waitFor(() => expect(pont.appels).toHaveBeenCalledWith('EcranGenere.Dossier', '491 934 055'))
    expect(pont.appels.mock.calls.filter(([nom]) => nom === 'EcranGenere.Dossier')).toHaveLength(1)
    repondre({ numero: '2008B00417', message: null })
    await waitFor(() => expect(ouvrirDossier).toHaveBeenCalledWith('2008B00417'))
    expect(ouvrirDossier).toHaveBeenCalledTimes(1)
    expect(rangee(container, 'PALEOTIME').getAttribute('aria-busy')).toBeNull()
    expect(container.querySelector('.rig-roue')).toBeNull()
  })

  it('une ligne qui ne nomme aucun dossier, ou une ligne d’exemple : le clic déplie son détail, comme avant', async () => {
    installerFauxPont({ 'EcranGenere.Lignes': lignesDeLaBase([sansNumero]) })
    const ouvrirDossier = vi.fn()
    const { container, unmount } = render(<EcranGenere descripteur={relances} ouvrirDossier={ouvrirDossier} />)
    await waitFor(() => expect(rangee(container, 'Pli 12')).toBeTruthy())
    fireEvent.click(within(rangee(container, 'Pli 12')).getByText('Pli 12'))
    expect(container.querySelector('.rig-eg-detail')).not.toBeNull()
    unmount()
    retirerFauxPont()

    installerFauxPont({ 'EcranGenere.Lignes': () => ({ mode: 'exemple', message: null, greffe: null, lignes: [parSiren], exemples: ['DBE non déposée'] }) })
    const exemple = render(<EcranGenere descripteur={relances} ouvrirDossier={ouvrirDossier} />)
    await waitFor(() => expect(rangee(exemple.container, 'PALEOTIME')).toBeTruthy())
    fireEvent.click(within(rangee(exemple.container, 'PALEOTIME')).getByText('PALEOTIME'))
    expect(exemple.container.querySelector('.rig-eg-detail')).not.toBeNull()
    expect(ouvrirDossier).not.toHaveBeenCalled()
  })

  it('dossierDeLigne : le numéro de gestion d’abord, collé ; sinon le SIREN tel qu’affiché ; sinon rien', () => {
    expect(dossierDeLigne('BANDE JAUNE · SIREN 984 398 883')).toEqual({ siren: '984 398 883' })
    expect(dossierDeLigne('EPSILON SARL · 2001 B 00005')).toEqual({ gestion: '2001B00005' })
    expect(dossierDeLigne('ALEX K · 2000B00131 · SIREN 429 460 983')).toEqual({ gestion: '2000B00131' })
    expect(dossierDeLigne('Pli 12')).toBeNull()
    expect(dossierDeLigne('Facture BODACC 2026-000123 · Annonces')).toBeNull()
  })
})

// L'ACTION EN COURS (conv-3052, 21/12/2026 : « ya pas de spinner alors qu'elle tourne ») : « Générer les courriers de relance » part au
// serveur ; tant qu'il n'a pas repondu, la barre noire montre l'action et sa roue a la place des boutons, et rien ne repart.
describe('File : une action en cours se voit', () => {
  it('la barre montre l’action et sa roue jusqu’à la réponse ; ni la barre ni le menu « … » ne la relancent', async () => {
    let repondre: (v: unknown) => void = () => {}
    const pont = installerFauxPont({
      'EcranGenere.Lignes': () => ({ mode: 'base', message: null, greffe: '3801', lignes: [axe, sldi], exemples: [] }),
      'EcranGenere.Geste': () => new Promise((r) => { repondre = r }),
    })
    const { container } = render(<EcranGenere descripteur={relances} />)
    await waitFor(() => expect(rangee(container, 'AXE SAS')).toBeTruthy())
    const action = () => [...document.querySelectorAll('button')].find((b) => b.textContent === 'Générer les courriers de relance')
    const gestes = () => pont.appels.mock.calls.filter(([nom]) => nom === 'EcranGenere.Geste')
    fireEvent.click(rangee(container, 'AXE SAS').querySelector('input[type=checkbox]')!)
    fireEvent.click(action()!)
    await waitFor(() => expect(gestes()).toHaveLength(1))
    const attente = container.querySelector('.rig-lm-selection [role="status"]')
    expect(attente?.textContent).toBe('Générer les courriers de relance…')
    expect(attente?.querySelector('.rig-roue')).not.toBeNull()
    expect(action()).toBeUndefined()
    fireEvent.click(within(rangee(container, 'SLDI')).getByRole('button', { name: /^Actions/ }))
    const duMenu = action()!
    expect(duMenu.disabled).toBe(true)
    fireEvent.click(duMenu)
    expect(gestes()).toHaveLength(1)
    repondre({ fait: true, message: 'Courriers générés : 1.', sansEcrivain: false, ids: ['1'] })
    await waitFor(() => expect(container.querySelector('.rig-eg-annonce')?.textContent).toBe('Courriers générés : 1.'))
    expect(container.querySelector('.rig-lm-selection [role="status"]')).toBeNull()
    expect(container.querySelector('.rig-roue')).toBeNull()
  })
})
