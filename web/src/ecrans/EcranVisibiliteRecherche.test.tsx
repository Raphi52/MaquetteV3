import { afterEach, describe, expect, it } from 'vitest'
import { cleanup, fireEvent, render, screen, waitFor, within } from '@testing-library/react'
import { EcranVisibiliteRecherche, infobulle, type MatriceVisibilite, type VueVisibilite } from './EcranVisibiliteRecherche'
import { installerFauxPont, retirerFauxPont } from '../test/faux-pont'

afterEach(() => { cleanup(); retirerFauxPont() })

// Les regles (qui peut modifier, ce qu'une regle peut dire, le journal, l'effet sur la recherche) sont celles du serveur, jouees
// par tests/VisibiliteRechercheCheck. Ici : l'ecran AFFICHE la grille que le pont rend -- diagonale cochee et grisee, RCS et
// Procedures par case, le detail par type, l'infobulle --, et ENVOIE au pont la paire qu'un clic regle, ou toute une ligne ou
// colonne.
const rcs = ['entreprise', 'etablissement', 'dirigeant']
const greffes = ['DEV', 'RECETTE', 'ST_ETIENNE_QUALIF']
const pilote: MatriceVisibilite = {
  greffes,
  regles: greffes.flatMap((q) => greffes.filter((v) => v !== q).map((v) => ({
    quiCherche: q, vu: v, types: rcs, modifiePar: 'Fabien SINTES', modifieLe: '2026-12-10T09:30:00Z',
  }))),
  familles: [{ nom: 'RCS', types: rcs }, { nom: 'Procédures', types: ['dossier_judiciaire', 'partie'] }],
  peutModifier: true,
  quiPeutModifier: "un compte d'Amitel ou un administrateur",
}
const pret = (matrice: MatriceVisibilite, refus: string | null = null): VueVisibilite => ({ mode: 'serveur', message: null, matrice, refus })

function pont(vue: VueVisibilite = pret(pilote)) {
  return installerFauxPont({
    'EcranVisibiliteRecherche.Lire': () => vue,
    'EcranVisibiliteRecherche.Modifier': () => vue,
  })
}

const caseDe = (q: string, v: string) => screen.getByLabelText(`${q} voit ${v}`)
const coche = (dans: HTMLElement, nom: string) => within(dans).getByRole('checkbox', { name: nom }) as HTMLInputElement

describe('EcranVisibiliteRecherche', () => {
  it('montre une ligne par greffe qui cherche, une colonne par greffe vu ; la diagonale cochee et grisee', async () => {
    pont()
    render(<EcranVisibiliteRecherche />)
    const grille = await screen.findByRole('table', { name: 'Qui voit quoi' })
    expect(grille.closest('.rig-proc__corps--simple > .rig-zone.rig-panneau')).not.toBeNull()
    expect(grille.querySelector('.rig-panneau')).toBeNull()
    expect(within(grille).getAllByRole('columnheader').map((c) => c.querySelector('.rig-visibilite__greffe')?.textContent))
      .toEqual([undefined, ...greffes])
    expect(within(grille).getAllByRole('rowheader').map((c) => c.querySelector('.rig-visibilite__greffe')?.textContent)).toEqual(greffes)
    const soi = grille.querySelectorAll('.rig-visibilite__case--soi')
    expect(soi).toHaveLength(3)
    for (const c of soi) {
      const boites = [...c.querySelectorAll('input')]
      expect(boites.map((b) => [b.checked, b.disabled])).toEqual([[true, true], [true, true]])
    }
  })

  it('hors diagonale : RCS coche, Procédures decoche, et qui l\'a reglee en infobulle', async () => {
    pont()
    render(<EcranVisibiliteRecherche />)
    await screen.findByRole('table', { name: 'Qui voit quoi' })
    for (const q of greffes) for (const v of greffes.filter((x) => x !== q)) {
      expect(coche(caseDe(q, v), 'RCS').checked).toBe(true)
      expect(coche(caseDe(q, v), 'Procédures').checked).toBe(false)
    }
    expect(caseDe('DEV', 'RECETTE').title).toBe(infobulle(pilote.regles[0]))
    expect(caseDe('DEV', 'RECETTE').title).toMatch(/^Réglée par Fabien SINTES le 10\/12\/2026/)
    expect(infobulle(undefined)).toBe('Jamais réglée : ce greffe ne voit rien de l\'autre.')
  })

  it('cocher Procédures envoie la paire avec ses types', async () => {
    const faux = pont()
    render(<EcranVisibiliteRecherche />)
    await screen.findByRole('table', { name: 'Qui voit quoi' })
    fireEvent.click(coche(caseDe('DEV', 'ST_ETIENNE_QUALIF'), 'Procédures'))
    await waitFor(() => expect(faux.appels).toHaveBeenCalledWith('EcranVisibiliteRecherche.Modifier',
      [{ quiCherche: 'DEV', vu: 'ST_ETIENNE_QUALIF', types: [...rcs, 'dossier_judiciaire', 'partie'] }]))
  })

  it('le detail deplie montre chaque type ; en retirer un laisse RCS « en partie »', async () => {
    const sansDirigeant = { ...pilote, regles: pilote.regles.map((r) => r.quiCherche === 'DEV' && r.vu === 'RECETTE'
      ? { ...r, types: ['entreprise', 'etablissement'] } : r) }
    const faux = pont(pret(sansDirigeant))
    render(<EcranVisibiliteRecherche />)
    await screen.findByRole('table', { name: 'Qui voit quoi' })
    const c = caseDe('DEV', 'RECETTE')
    expect([coche(c, 'RCS').checked, coche(c, 'RCS').indeterminate]).toEqual([false, true])
    fireEvent.click(within(c).getByRole('button', { name: /Détail/ }))
    expect(within(c).getAllByRole('checkbox').slice(2).map((b) => [b.closest('label')?.textContent, (b as HTMLInputElement).checked]))
      .toEqual([['Entreprises', true], ['Établissements', true], ['Dirigeants', false], ['Dossiers judiciaires', false], ['Parties', false]])
    fireEvent.click(coche(c, 'Entreprises'))
    await waitFor(() => expect(faux.appels).toHaveBeenCalledWith('EcranVisibiliteRecherche.Modifier',
      [{ quiCherche: 'DEV', vu: 'RECETTE', types: ['etablissement'] }]))
  })

  it('« Toute la ligne » et « Toute la colonne » donnent le meme reglage a toutes les cases hors diagonale', async () => {
    const faux = pont()
    render(<EcranVisibiliteRecherche />)
    await screen.findByRole('table', { name: 'Qui voit quoi' })
    fireEvent.click(screen.getByRole('button', { name: 'Toute la ligne RECETTE' }))
    const ligne = await screen.findByRole('group', { name: 'Toute la ligne RECETTE' })
    fireEvent.click(coche(ligne, 'Procédures'))
    fireEvent.click(within(ligne).getByRole('button', { name: 'Appliquer' }))
    await waitFor(() => expect(faux.appels).toHaveBeenCalledWith('EcranVisibiliteRecherche.Modifier', [
      { quiCherche: 'RECETTE', vu: 'DEV', types: ['dossier_judiciaire', 'partie'] },
      { quiCherche: 'RECETTE', vu: 'ST_ETIENNE_QUALIF', types: ['dossier_judiciaire', 'partie'] },
    ]))
    fireEvent.click(screen.getByRole('button', { name: 'Toute la colonne DEV' }))
    fireEvent.click(within(screen.getByRole('group', { name: 'Toute la colonne DEV' })).getByRole('button', { name: 'Appliquer' }))
    await waitFor(() => expect(faux.appels).toHaveBeenCalledWith('EcranVisibiliteRecherche.Modifier', [
      { quiCherche: 'RECETTE', vu: 'DEV', types: [] },
      { quiCherche: 'ST_ETIENNE_QUALIF', vu: 'DEV', types: [] },
    ]))
  })

  it('un agent qui ne peut pas modifier voit la grille grisee et la regle ; un refus du serveur s\'affiche', async () => {
    pont(pret({ ...pilote, peutModifier: false }, 'Modification refusee : le compte jdupont ne regle pas qui voit quoi.'))
    render(<EcranVisibiliteRecherche />)
    await screen.findByRole('table', { name: 'Qui voit quoi' })
    expect(coche(caseDe('DEV', 'RECETTE'), 'RCS').disabled).toBe(true)
    expect(screen.getByRole('button', { name: 'Toute la ligne DEV' })).toHaveProperty('disabled', true)
    expect(screen.getByText(/Lecture seule : seul un compte d'Amitel ou un administrateur modifie ces règles/)).toBeTruthy()
    expect(screen.getByRole('alert').textContent).toContain('jdupont')
  })

  // Le « mode » est celui des ecrans faits main (Pont/LectureEcranMain.cs) : hors « serveur », le message et aucune grille.
  it.each([
    ['erreur', "L'index de la recherche dans les greffes ne répond pas : moteur injoignable"],
    ['demo', 'Sans serveur RIG : les règles de la recherche dans les greffes vivent dans la base commune, rien à montrer ici.'],
    ['refuse', "Vous n'êtes pas reconnu dans la base commune."],
  ] as const)('mode %s : son message, pas de grille', async (mode, message) => {
    pont({ mode, message, matrice: null, refus: null })
    render(<EcranVisibiliteRecherche />)
    expect((await screen.findByRole('alert')).textContent).toBe(message)
    expect(screen.queryByRole('table')).toBeNull()
  })

  it('mode serveur : la grille, sans alerte', async () => {
    pont()
    render(<EcranVisibiliteRecherche />)
    await screen.findByRole('table', { name: 'Qui voit quoi' })
    expect(screen.queryByRole('alert')).toBeNull()
  })

  // Le filtre des greffes et « Tout » / « Aucun » des familles (plan-d19f5870, lot 6).
  it('le filtre des greffes resserre lignes et colonnes, la diagonale suit ; rien ne correspond : il le dit, Relire reste', async () => {
    pont()
    render(<EcranVisibiliteRecherche />)
    const grille = await screen.findByRole('table', { name: 'Qui voit quoi' })
    const filtre = screen.getByRole('textbox', { name: 'Filtrer les greffes' }) as HTMLInputElement
    expect(filtre.placeholder).toBe('Filtrer les greffes…')
    fireEvent.change(filtre, { target: { value: 'étienne' } })
    expect(within(grille).getAllByRole('rowheader').map((c) => c.querySelector('.rig-visibilite__greffe')?.textContent)).toEqual(['ST_ETIENNE_QUALIF'])
    expect(within(grille).getAllByRole('columnheader').map((c) => c.querySelector('.rig-visibilite__greffe')?.textContent))
      .toEqual([undefined, 'ST_ETIENNE_QUALIF'])
    expect(grille.querySelectorAll('.rig-visibilite__case--soi')).toHaveLength(1)
    fireEvent.change(filtre, { target: { value: 'e' } })
    expect(grille.querySelectorAll('.rig-visibilite__case--soi')).toHaveLength(3)
    fireEvent.change(filtre, { target: { value: 'nulle part' } })
    expect(screen.queryByRole('table')).toBeNull()
    expect(screen.getByRole('status').textContent).toBe('Aucun greffe ne correspond au filtre.')
    expect(screen.getByRole('button', { name: 'Relire' })).toHaveProperty('disabled', false)
    fireEvent.keyDown(filtre, { key: 'Escape' })
    expect(within(await screen.findByRole('table', { name: 'Qui voit quoi' })).getAllByRole('rowheader')).toHaveLength(3)
  })

  it('« Toute la ligne » d\'un greffe filtré règle toujours la ligne entière', async () => {
    const faux = pont()
    render(<EcranVisibiliteRecherche />)
    await screen.findByRole('table', { name: 'Qui voit quoi' })
    fireEvent.change(screen.getByRole('textbox', { name: 'Filtrer les greffes' }), { target: { value: 'recette' } })
    fireEvent.click(screen.getByRole('button', { name: 'Toute la ligne RECETTE' }))
    fireEvent.click(within(screen.getByRole('group', { name: 'Toute la ligne RECETTE' })).getByRole('button', { name: 'Appliquer' }))
    await waitFor(() => expect(faux.appels).toHaveBeenCalledWith('EcranVisibiliteRecherche.Modifier', [
      { quiCherche: 'RECETTE', vu: 'DEV', types: [] },
      { quiCherche: 'RECETTE', vu: 'ST_ETIENNE_QUALIF', types: [] },
    ]))
  })

  it('« Tout » coche toutes les familles avant « Appliquer », « Aucun » les décoche', async () => {
    const faux = pont()
    render(<EcranVisibiliteRecherche />)
    await screen.findByRole('table', { name: 'Qui voit quoi' })
    fireEvent.click(screen.getByRole('button', { name: 'Toute la colonne DEV' }))
    const colonne = await screen.findByRole('group', { name: 'Toute la colonne DEV' })
    const tout = within(colonne).getByRole('button', { name: 'Tout cocher (familles)' })
    expect(tout.textContent).toBe('Tout')
    fireEvent.click(tout)
    expect([coche(colonne, 'RCS').checked, coche(colonne, 'Procédures').checked]).toEqual([true, true])
    const aucun = within(colonne).getByRole('button', { name: 'Tout décocher (familles)' })
    expect(aucun.textContent).toBe('Aucun')
    fireEvent.click(aucun)
    expect([coche(colonne, 'RCS').checked, coche(colonne, 'Procédures').checked]).toEqual([false, false])
    fireEvent.click(within(colonne).getByRole('button', { name: 'Tout cocher (familles)' }))
    fireEvent.click(within(colonne).getByRole('button', { name: 'Appliquer' }))
    const toutes = [...rcs, 'dossier_judiciaire', 'partie']
    await waitFor(() => expect(faux.appels).toHaveBeenCalledWith('EcranVisibiliteRecherche.Modifier', [
      { quiCherche: 'RECETTE', vu: 'DEV', types: toutes },
      { quiCherche: 'ST_ETIENNE_QUALIF', vu: 'DEV', types: toutes },
    ]))
  })
})
