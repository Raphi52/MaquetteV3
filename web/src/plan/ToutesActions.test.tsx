import { afterEach, describe, expect, it, vi } from 'vitest'
import { cleanup, fireEvent, render, screen, within } from '@testing-library/react'
import { ToutesActions } from './ToutesActions'
import { Visionneuse } from './Visionneuse'
import { actionsRcs, dossier } from '../test/plan'
import type { DossierVue, GestePlan, ToutesActionsVue } from './types'

// « TOUTES LES ACTIONS » DU DOSSIER (conv-3132, 23/12/2026). Ce que le catalogue contient, et ce qui s'ouvre sur le dossier, est decide par
// le C# (tests/ToutesActionsCheck) ; ici, ce que la page en montre, la recherche, le clavier et les gestes remontes.

const vue: ToutesActionsVue = { groupes: [
  { nom: 'DCA', domaine: 'rcs', ecrans: [
    { code: 'E_COMPTES', nom: 'Comptes annuels', detail: 'déposer les comptes de l\'exercice', surLeDossier: true, refus: null },
    { code: 'E_ORDO', nom: 'Ordonnances présidentielles', detail: 'une à une', surLeDossier: false, refus: null },
  ] },
  { nom: 'Audiences', domaine: 'jud', ecrans: [{ code: 'E_COMPO', nom: 'Composition', detail: 'qui siège ce jour-là', surLeDossier: false, refus: null }] },
  { nom: 'Comptabilité', domaine: 'compta', ecrans: [{ code: 'E_PLAN', nom: 'Plan comptable', detail: 'les comptes', surLeDossier: false, refus: 'Vous n\'êtes pas autorisé à exécuter le processus \'E_PLAN\'.' }] },
] }

afterEach(cleanup)

function rendre() {
  const plan = vi.fn<GestePlan>(), copier = vi.fn<(texte: string, quoi: string) => void>()
  const r = render(<ToutesActions vue={vue} verbes={actionsRcs()} numero="2022B00004" nom="ALPHA SARL" plan={plan} copier={copier} />)
  const partie = (nom: string) => within(screen.getByRole('region', { name: nom }))
  const gestes = () => plan.mock.calls.map(([nom, valeur]) => [nom, valeur ?? null])
  const champ = screen.getByRole('textbox', { name: 'Chercher une action' }) as HTMLInputElement
  const chercher = (texte: string) => fireEvent.change(champ, { target: { value: texte } })
  const lignes = () => [...r.container.querySelectorAll('.rig-ta__ligne > span')].map((e) => e.textContent)
  return { ...r, partie, gestes, copier, champ, chercher, lignes }
}

describe('« Toutes les actions » : ce dossier d\'abord, puis le reste du greffe', () => {
  it('sur ce dossier : les actions de la barre avec leur lettre, puis les ecrans qui s\'ouvrent sur lui, sous leur operation', () => {
    const { partie } = rendre()
    const ici = partie('Sur ce dossier')
    expect(within(ici.getByRole('group', { name: 'Délivrer' })).getByRole('button', { name: 'Kbis à jour K' })).toBeTruthy()
    expect(within(ici.getByRole('group', { name: 'DCA' })).getAllByRole('button').map((b) => b.textContent)).toEqual(['Comptes annuels'])
    const reste = partie('Le reste du greffe')
    expect(reste.getAllByRole('group').map((g) => g.getAttribute('aria-label'))).toEqual(['DCA', 'Audiences', 'Comptabilité'])
    expect(within(reste.getByRole('group', { name: 'DCA' })).getAllByRole('button').map((b) => b.textContent)).toEqual(['Ordonnances présidentielles'])
  })

  it('un ecran remonte son code et son operation ; une action de la barre ferme le panneau puis se joue comme son bouton', () => {
    const { gestes, copier } = rendre()
    fireEvent.click(screen.getByRole('button', { name: 'Comptes annuels' }))
    expect(gestes()).toEqual([['ecranDuDossier', { operation: 'DCA', code: 'E_COMPTES' }]])
    fireEvent.click(screen.getByRole('button', { name: 'Imprimer le Kbis I' }))
    expect(gestes().slice(1)).toEqual([['toutesActionsFermer', null], ['actionDossier', 'imprimerKbis']])
    fireEvent.click(screen.getByRole('button', { name: 'Copier le SIREN S' }))
    expect(copier).toHaveBeenCalledTimes(1)
  })

  it('un ecran que l\'agent n\'a pas le droit d\'ouvrir est grise, le refus de RIG v2 en infobulle', () => {
    rendre()
    const interdit = screen.getByRole('button', { name: 'Plan comptable' })
    expect([interdit.getAttribute('aria-disabled'), interdit.title]).toEqual(['true', 'Vous n\'êtes pas autorisé à exécuter le processus \'E_PLAN\'.'])
  })
})

describe('« Toutes les actions » au clavier', () => {
  it('le curseur est dans la recherche ; chaque mot filtre, dans le nom, le detail ou l\'operation, sans accents', () => {
    const { champ, chercher, lignes } = rendre()
    expect(document.activeElement).toBe(champ)
    chercher('audience siege')
    expect(lignes()).toEqual(['Composition'])
    chercher('DCA')
    expect(lignes()).toEqual(['Comptes annuels', 'Ordonnances présidentielles'])
    chercher('zzz')
    expect(screen.getByRole('status').textContent).toContain('Aucune action ne porte « zzz »')
  })

  it('Entree ouvre la premiere ligne, les fleches en choisissent une autre et bouclent', () => {
    const { champ, chercher, gestes } = rendre()
    chercher('dca')
    fireEvent.keyDown(champ, { key: 'Enter' })
    fireEvent.keyDown(champ, { key: 'ArrowUp' })
    fireEvent.keyDown(champ, { key: 'Enter' })
    expect(gestes()).toEqual([['ecranDuDossier', { operation: 'DCA', code: 'E_COMPTES' }], ['ecranDuDossier', { operation: 'DCA', code: 'E_ORDO' }]])
  })

  it('Echap efface la frappe, puis ferme le panneau SEUL : l\'affaire dessous reste ouverte', () => {
    const { champ, chercher, gestes } = rendre()
    chercher('dca')
    expect(fireEvent.keyDown(champ, { key: 'Escape' })).toBe(false)
    expect([champ.value, gestes()]).toEqual(['', []])
    expect(fireEvent.keyDown(champ, { key: 'Escape' })).toBe(false)
    expect(gestes()).toEqual([['toutesActionsFermer', null]])
  })
})

describe('« Toutes les actions » dans la page du dossier', () => {
  function page(d: DossierVue) {
    const plan = vi.fn<GestePlan>()
    const r = render(<Visionneuse dossier={d} pagination={0} defilement={null} defilementJoue={{ current: 0 }} plan={plan} clavier />)
    return { ...r, gestes: () => plan.mock.calls.filter(([n]) => n !== 'etapeVisible').map(([n]) => n) }
  }

  it('le bouton et la touche + l\'ouvrent ; un clic a cote le ferme', () => {
    const { gestes, unmount } = page(dossier())
    fireEvent.click(screen.getByRole('button', { name: 'Toutes les actions' }))
    fireEvent.keyDown(document.body, { key: '+' })
    expect(gestes()).toEqual(['toutesActionsOuvrir', 'toutesActionsOuvrir'])
    unmount()
    const ouvert = page(dossier({ toutesActions: vue, actions: actionsRcs() }))
    // Ouvert, une lettre de la barre ecrit dans la recherche : elle ne joue plus son action.
    fireEvent.keyDown(document.body, { key: 'k' })
    fireEvent.pointerDown(ouvert.container.querySelector('.rig-ta__champ')!)
    expect(ouvert.gestes()).toEqual([])
    fireEvent.pointerDown(ouvert.container.querySelector('.rig-vged__corps')!)
    expect(ouvert.gestes()).toEqual(['toutesActionsFermer'])
  })

  it('un dossier sans aucune action dans sa barre (en lecture, inconnu) a quand meme le bouton ; la fenetre d\'un onglet sorti, non', () => {
    page(dossier({ actions: [] })).unmount()
    const { unmount } = page(dossier({ actions: [] }))
    expect(screen.getByRole('button', { name: 'Toutes les actions' })).toBeTruthy()
    unmount()
    const { gestes } = page(dossier({ sortie: true }))
    expect(screen.queryByRole('button', { name: 'Toutes les actions' })).toBeNull()
    fireEvent.keyDown(document.body, { key: '+' })
    expect(gestes()).toEqual([])
  })
})
