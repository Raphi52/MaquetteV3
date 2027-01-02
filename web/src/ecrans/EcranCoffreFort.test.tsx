import { afterEach, describe, expect, it, vi } from 'vitest'
import { cleanup, fireEvent, render, screen } from '@testing-library/react'
import { EcranCoffreFort, type VueATransmettre, type VueCoffreFort } from './EcranCoffreFort'
import { installerFauxPont, retirerFauxPont } from '../test/faux-pont'
import { HabitDesListes } from '../composants/ListeModerne'

afterEach(() => { cleanup(); retirerFauxPont() })

// Sans serveur, le pont rend le mode « demo » : l'ecran montre ses depots d'exemple (Pont/EcranCoffreFortBase.cs).
const Demo: VueCoffreFort = { mode: 'demo', message: null, depots: [], total: 0 }
/** L'ecran sans serveur, une fois le pont repondu (les depots d'exemple sont alors comptes). */
async function ouvrir(v: VueCoffreFort = Demo) {
  const pont = installerFauxPont({ 'EcranCoffreFort.Depots': () => v })
  const r = render(<HabitDesListes.Provider value="rig-panneau"><EcranCoffreFort /></HabitDesListes.Provider>)
  await vi.waitFor(() => expect(pont.appels).toHaveBeenCalledWith('EcranCoffreFort.Depots'))
  await vi.waitFor(() => expect(r.container.querySelector('.rig-lm-vue')!.textContent).not.toBe('A transmettre 0'))
  return r
}

// Valeurs attendues : celles de l'ecran Blazor (EcranCoffreFort.razor) : 4 depots, dont 2
// « A transmettre » (jamais envoye, ou en erreur) et 2 « Deja transmis ».
const lignes = (c: HTMLElement) =>
  [...c.querySelectorAll('tbody tr:not(.rig-lm-detail)')].map((tr) => [...tr.querySelectorAll('td:not(.rig-lm-cellule-case)')].map((td) => td.textContent))
// Le code de chaque depot affiche : le debut de l'objet de sa cellule (« CF-2026-0603 · MARIE »).
const codes = (c: HTMLElement) =>
  [...c.querySelectorAll('tbody .rig-lm-identite__objet')].map((o) => o.textContent!.split(' · ')[0])
const compte = (c: HTMLElement) => c.querySelector('.rig-lm-synthese')!.textContent
// Les onglets de l'ecran, en puces comptees.
const puce = (nom: RegExp) => screen.getByRole('button', { name: nom })

describe('EcranCoffreFort', () => {
  it('affiche les dépôts à transmettre, le dépôt en erreur en alerte', async () => {
    const { container } = await ouvrir()
    expect(container.querySelector('.rig-proc__corps > .rig-criteres.rig-panneau + .rig-lm.rig-panneau--groupe > .rig-lm-tete:first-child')).toBeTruthy()
    expect(container.querySelector('.rig-panneau .rig-panneau')).toBeNull()
    expect(compte(container)).toBe('2 dépôts à transmettre · 1 en erreur')
    expect([...container.querySelectorAll('thead th:not(.rig-lm-cellule-case)')].map((th) => th.textContent))
      .toEqual(['', 'Destinataire', 'État', 'Date envoi infogreffe', 'Code de dépôt', 'Erreur'])
    expect(codes(container)).toEqual(['CF-2026-0603', 'CF-2026-0610'])
    expect(container.querySelectorAll('tbody tr')[1]!.className).toBe('rig-table__ligne--alerte')
    expect(lignes(container)[1]!.slice(2, 4)).toEqual(['En erreur', '04/09/2026'])
    expect(container.querySelectorAll('tbody tr')[1]!.querySelector('.rig-lm-etat')!.className).toBe('rig-lm-etat rig-lm-t-rouge')
    expect(container.querySelectorAll('tbody tr')[0]!.querySelector('.rig-lm-etat')!.className).toBe('rig-lm-etat rig-lm-t-orange')
    expect(puce(/^A transmettre/).textContent).toBe('A transmettre 2')
    expect(puce(/^A transmettre/).getAttribute('aria-pressed')).toBe('true')
    // Distinct().Order() des coffres, apres « Tous ».
    expect([...(screen.getByLabelText('Nom du coffre') as HTMLSelectElement).options].map((o) => o.text))
      .toEqual(['Tous', 'COFFRE_BLANC', 'COFFRE_LEROY', 'COFFRE_PETIT'])
  })

  it('la puce « Déjà transmis » et les critères filtrent la liste', async () => {
    const { container } = await ouvrir()
    fireEvent.click(puce(/^Déjà transmis/))
    expect(puce(/^Déjà transmis/).getAttribute('aria-pressed')).toBe('true')
    expect(puce(/^A transmettre/).getAttribute('aria-pressed')).toBe('false')
    expect(codes(container)).toEqual(['CF-2026-0412', 'CF-2026-0518'])
    fireEvent.change(screen.getByLabelText('Nom du coffre'), { target: { value: 'COFFRE_BLANC' } })
    expect(codes(container)).toEqual(['CF-2026-0518'])
    // Chaque puce compte sa liste sous les criteres.
    expect(puce(/^Déjà transmis/).textContent).toBe('Déjà transmis 1')
    expect(puce(/^A transmettre/).textContent).toBe('A transmettre 0')
    fireEvent.change(screen.getByLabelText('Aller à un dépôt…'), { target: { value: 'leroy' } })
    expect(container.querySelector('.rig-table__vide')!.textContent).toBe('Aucun dépôt ne répond à ces filtres.')
  })

  it('un clic sur un dépôt montre son historique, borne par le nombre de lignes', async () => {
    const { container } = await ouvrir()
    fireEvent.click(puce(/^Déjà transmis/))
    fireEvent.click(container.querySelectorAll('tbody tr')[0]!)
    expect(screen.getByText('Historique de CF-2026-0412 (20 ligne(s) au plus)')).toBeTruthy()
    expect(container.querySelectorAll('.rig-historique__liste li')).toHaveLength(3)
    fireEvent.change(screen.getByLabelText('Nombre de lignes d\'historique'), { target: { value: '2' } })
    expect(container.querySelectorAll('.rig-historique__liste li')).toHaveLength(2)
  })

  it('le chevron deplie les dates de suivi sans choisir le dépôt ; « Voir l\'historique » le choisit', async () => {
    const { container } = await ouvrir()
    fireEvent.click(puce(/^Déjà transmis/))
    fireEvent.click(screen.getAllByRole('button', { name: 'Déplier la ligne' })[0]!)
    expect(screen.queryByText(/^Historique de/)).toBeNull()
    expect([...container.querySelectorAll('.rig-lm-champ')].map((c) => c.textContent)).toEqual([
      'Date AR Infogreffe07/03/2026', 'Date AR destinataire08/03/2026', 'Date lecture destinataire09/03/2026',
      'Date traitement RIG07/03/2026', 'Date avis de dépôt coffre08/03/2026', 'CoffreCOFFRE_LEROY', 'Type de décisionACAD'])
    fireEvent.click(screen.getByRole('button', { name: 'Voir l\'historique' }))
    expect(screen.getByText('Historique de CF-2026-0412 (20 ligne(s) au plus)')).toBeTruthy()
  })

  it('« Aller à un dépôt… » EST le critère « Code ou destinataire » : un seul champ, les puces le comptent ; Entrée choisit le dépôt reste seul', async () => {
    const { container } = await ouvrir()
    // Un seul champ pour un seul filtre : plus de champ « Code ou destinataire » a gauche.
    expect(screen.queryByLabelText('Code ou destinataire')).toBeNull()
    const champ = screen.getByLabelText('Aller à un dépôt…')
    fireEvent.change(champ, { target: { value: 'petit' } })
    expect(codes(container)).toEqual(['CF-2026-0610'])
    // C'est un critere : chaque puce compte sa liste sous lui (Me PETIT n'a rien de deja transmis).
    expect(puce(/^Déjà transmis/).textContent).toBe('Déjà transmis 0')
    expect(puce(/^A transmettre/).textContent).toBe('A transmettre 1')
    fireEvent.keyDown(champ, { key: 'Enter' })
    expect(screen.getByText('Historique de CF-2026-0610 (20 ligne(s) au plus)')).toBeTruthy()
    // Le code du depot, comme le critere d'avant.
    fireEvent.change(champ, { target: { value: 'cf-2026-0603' } })
    expect(codes(container)).toEqual(['CF-2026-0603'])
  })
})

// Branche sur la base (plan « RIG v3 100 % fonctionnel », lot 20) : l'historique des depots de RIG v2 ; « A transmettre »
// lu lui aussi (lot 20 du plan-30d57fd7) ; aucun exemple ; en panne, le motif et aucun depot.
describe('EcranCoffreFort branche sur la base', () => {
  const lu = {
    code: '2160001', abrege: '2004J00007', destinataire: 'MANDATAIRE BANC', coffre: '', typeDecision: 'ACAD', etat: '3 - Déposé', statut: 'ok',
    envoiInfogreffe: null, arInfogreffe: '2004-06-02', arDestinataire: '2004-06-03', lectureDestinataire: null, traitementRig: '2004-06-01',
    avisDepotCoffre: '2004-06-02', codeDepot: 'DEP-1', erreur: '', historique: [], nomDocument: 'décision.pdf', aTransmettre: false,
  }

  const due = {
    ...lu, code: 'EVENEMENT_PROCEDURE|7|MJ|12', abrege: '2026J00012', destinataire: 'MANDATAIRE BANC', coffre: '3801_MJ', typeDecision: 'ORDO', etat: 'À transmettre',
    statut: 'attente', arInfogreffe: null, arDestinataire: null, traitementRig: null, avisDepotCoffre: null, codeDepot: '', nomDocument: 'Ordonnance - Dépôt', aTransmettre: true,
    affaire: 'AFFAIRE BANC', jour: '2026-03-10',
  }
  const dues: VueATransmettre = {
    mode: 'serveur', message: null, total: 3, du: '2026-03-01', au: '2026-03-31',
    depots: [due, { ...due, code: 'EVENEMENT_PROCEDURE|8|MJ|12', destinataire: 'MANDATAIRE BLOQUE', etat: 'Ne peut pas partir', statut: 'alerte', erreur: 'Document non numérisé' }],
  }

  it('« A transmettre » : la période, une ligne en erreur sans case, « Transmettre » en un appel puis la liste relue', async () => {
    const pont = installerFauxPont({
      'EcranCoffreFort.Depots': () => ({ mode: 'serveur', message: null, depots: [lu], total: 1 }),
      'EcranCoffreFort.ATransmettre': () => dues,
      'EcranCoffreFort.Transmettre': () => ({ fait: true, message: '1 document transmis.', sansEcrivain: false, ids: ['9'] }),
    })
    const { container } = render(<EcranCoffreFort />)
    fireEvent.click(await screen.findByRole('button', { name: /^A transmettre 2/ }))
    expect(pont.appels).toHaveBeenCalledWith('EcranCoffreFort.ATransmettre', null, null)
    expect(screen.getByRole('note').textContent).toBe('Documents du 01/03/2026 au 31/03/2026 : 2 affiches sur 3, resserrez la période.')
    expect(codes(container)).toEqual(['2026J00012', '2026J00012'])
    expect(screen.getAllByRole('checkbox', { name: /^Cocher le dépôt/ })).toHaveLength(1)
    fireEvent.click(screen.getByRole('checkbox', { name: 'Tout cocher' }))
    fireEvent.click(screen.getByRole('toolbar', { name: 'Actions sur la sélection' }).querySelector('button.rig-lm-selection__action--fort')!)
    await screen.findByText('1 document transmis.')
    expect(pont.appels).toHaveBeenCalledWith('EcranCoffreFort.Transmettre', ['EVENEMENT_PROCEDURE|7|MJ|12'])
    await vi.waitFor(() => expect(pont.appels.mock.calls.filter(([m]) => m === 'EcranCoffreFort.ATransmettre')).toHaveLength(2))
    fireEvent.change(screen.getByLabelText('Du'), { target: { value: '2026-02-01' } })
    await vi.waitFor(() => expect(pont.appels).toHaveBeenCalledWith('EcranCoffreFort.ATransmettre', '2026-02-01', null))
  })

  it('« A transmettre » sans transmission passée : la date est a dire ; la période borne aussi l historique', async () => {
    installerFauxPont({
      'EcranCoffreFort.Depots': () => ({ mode: 'serveur', message: null, depots: [lu], total: 1 }),
      'EcranCoffreFort.ATransmettre': () => ({ ...dues, depots: [], total: 0, du: null }),
    })
    render(<EcranCoffreFort />)
    fireEvent.click(await screen.findByRole('button', { name: /^A transmettre/ }))
    expect((await screen.findByRole('note')).textContent).toMatch(/^Aucune transmission encore/)
    expect(screen.getByRole('button', { name: /^Déjà transmis/ }).textContent).toBe('Déjà transmis 1')
    fireEvent.change(screen.getByLabelText('Du'), { target: { value: '2004-06-02' } })
    expect(screen.getByRole('button', { name: /^Déjà transmis/ }).textContent).toBe('Déjà transmis 0')
  })

  it('s ouvre sur l historique de la base ; « A transmettre » en panne le dit ; le nom du document se deplie', async () => {
    installerFauxPont({ 'EcranCoffreFort.ATransmettre': () => ({ mode: 'erreur', message: 'La liste ne répond pas.', depots: [], total: 0, du: null, au: null }),
      'EcranCoffreFort.Depots': () => ({ mode: 'serveur', message: null, depots: [lu], total: 1 }) })
    const r = render(<EcranCoffreFort />)
    await screen.findByText('MANDATAIRE BANC')
    expect(screen.getByRole('button', { name: /^Déjà transmis/ }).getAttribute('aria-pressed')).toBe('true')
    expect(r.container.querySelector('.rig-tcw__exemple')).toBeNull()
    expect(screen.queryByText('Me LEROY')).toBeNull()
    fireEvent.click(r.container.querySelector('tbody .rig-lm-chevron')!)
    expect(r.container.querySelector('.rig-lm-detail')!.textContent).toContain('décision.pdf')
    fireEvent.click(screen.getByRole('button', { name: /^A transmettre/ }))
    expect(await screen.findByText(/La liste ne répond pas/)).toBeTruthy()
  })

  it('en panne : le motif, aucun dépôt d exemple', async () => {
    installerFauxPont({ 'EcranCoffreFort.Depots': () => ({ mode: 'erreur', message: 'La base du greffe 3801 ne répond pas.', depots: [], total: 0 }) })
    render(<EcranCoffreFort />)
    await screen.findByText(/La base du greffe 3801 ne répond pas/)
    expect(screen.queryByText('Me LEROY')).toBeNull()
  })

  it('sélection multiple : Tout cocher, Re-transmettre en un appel sur la base, Copier et Exporter', async () => {
    const ecrire = vi.fn().mockResolvedValue(undefined)
    const avantClip = Object.getOwnPropertyDescriptor(navigator, 'clipboard')
    const second = { ...lu, code: '2160002', destinataire: 'MANDATAIRE DEUX' }
    const pont = installerFauxPont({
      'EcranCoffreFort.Depots': () => ({ mode: 'serveur', message: null, depots: [lu, second], total: 2 }),
      'EcranCoffreFort.ATransmettre': () => ({ ...dues, depots: [], total: 0 }),
      'EcranCoffreFort.RelancerTransmission': () => ({ fait: true, message: '2 dépôts remis en file.', sansEcrivain: false, ids: ['2160001', '2160002'] }),
    })
    try {
      Object.defineProperty(navigator, 'clipboard', { configurable: true, value: { writeText: ecrire } })
      const { container } = render(<EcranCoffreFort />)
      await screen.findByText('MANDATAIRE DEUX')
      fireEvent.click(container.querySelector('tbody .rig-lm-chevron')!)
      expect(container.querySelector('tr.rig-lm-detail td')!.getAttribute('colspan')).toBe('7')

      fireEvent.click(screen.getByRole('checkbox', { name: 'Tout cocher' }))
      expect(screen.queryByText(/^Historique de/)).toBeNull()
      expect([...container.querySelectorAll('tbody tr:not(.rig-lm-detail)')].every((tr) => tr.className.includes('rig-lm-cochee'))).toBe(true)

      fireEvent.click(screen.getByRole('button', { name: 'Copier' }))
      await vi.waitFor(() => expect(ecrire).toHaveBeenCalledTimes(1))
      expect(ecrire.mock.calls[0]![0]).toContain('2160001\t2004J00007\tMANDATAIRE BANC')
      expect(screen.getByRole('button', { name: 'Exporter' })).toBeTruthy()

      const barre = screen.getByRole('toolbar', { name: 'Actions sur la sélection' })
      fireEvent.click(barre.querySelector('button.rig-lm-selection__action--fort')!)
      await screen.findByText('2 dépôts remis en file.')
      expect(pont.appels).toHaveBeenCalledWith('EcranCoffreFort.RelancerTransmission', ['2160001', '2160002'])
    } finally {
      if (avantClip) Object.defineProperty(navigator, 'clipboard', avantClip)
      else delete (navigator as { clipboard?: unknown }).clipboard
    }
  })
})
