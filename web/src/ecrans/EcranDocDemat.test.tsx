import { afterEach, describe, expect, it, vi } from 'vitest'
import { cleanup, fireEvent, render, screen, waitFor } from '@testing-library/react'
import { EcranDocDemat, type VueDocDemat } from './EcranDocDemat'
import { installerFauxPont, retirerFauxPont } from '../test/faux-pont'
import { libellesZone, valeurAffichee } from '../test/zones'

afterEach(() => { cleanup(); retirerFauxPont() })

const liens = (c: HTMLElement) => [...c.querySelectorAll('.rig-menu__lien')].map((b) => b.textContent)

describe('EcranDocDemat', () => {
  it('ouvre le premier dossier deplie, sa premiere piece selectionnee', () => {
    const { container } = render(<EcranDocDemat ouvrirDossier={vi.fn()} />)
    expect(container.querySelector('.rig-proc__corps > .rig-lm-tete.rig-panneau input')).toBeTruthy()
    expect(container.querySelector('.rig-proc__corps > .rig-criteres.rig-panneau .rig-menu__lien--actif')).toBeTruthy()
    expect(container.querySelector('.rig-proc__corps > .rig-resultats-proc.rig-panneau.rig-zone--defile .rig-criteres__actions')).toBeTruthy()
    expect(container.querySelector('.rig-panneau .rig-panneau')).toBeNull()
    expect([...container.querySelectorAll('.rig-menu__tete')].map((b) => b.textContent))
      .toEqual(['▸2026B008113', '▸2019B002332', '▸2011B005121'])
    expect(liens(container)).toEqual(['STATStatuts constitutifs', 'CNICarte d\'identite du gerant', 'DOMJustificatif de domiciliation'])
    expect(container.querySelector('.rig-menu__lien--actif')!.textContent).toBe('STATStatuts constitutifs')
    expect(container.querySelector('.rig-resultats-proc__compte')!.textContent).toBe('Statuts constitutifs')
    expect(valeurAffichee('Date de la piece')).toBe('28/08/2026')
    // « À lire » seul (conv-2576) : la piece ne se modifie pas ici, aucun champ bloque.
    expect(libellesZone('Piece dematerialisee', 'à lire')).toEqual(['Abrege de la piece', 'Date de la piece', 'Libelle affiche', 'Etat', 'Controle de la piece'])
    expect(document.querySelector('.rig-resultats-proc input')).toBeNull()
  })

  it('un dossier se deplie et se replie ; la recherche ouvre les dossiers trouves, par piece ou par numero', () => {
    const { container } = render(<EcranDocDemat ouvrirDossier={vi.fn()} />)
    fireEvent.click(screen.getByRole('button', { name: /2019B00233/ }))
    expect(liens(container)).toHaveLength(5)
    expect(container.querySelectorAll('.rig-menu__groupe--ouvert')).toHaveLength(2)

    fireEvent.click(screen.getByRole('button', { name: /2026B00811/ }))
    expect(liens(container)).toHaveLength(2)

    const champ = screen.getByLabelText('Rechercher une pièce, un dossier…')
    fireEvent.change(champ, { target: { value: 'stat' } })
    expect(liens(container)).toEqual(['STATStatuts constitutifs', 'STATStatuts mis a jour'])
    expect(container.querySelectorAll('.rig-menu__tete')).toHaveLength(2)
    expect(container.querySelector('.rig-lm-synthese')!.textContent).toBe('2 pièces')
    fireEvent.change(champ, { target: { value: '2011b' } })
    expect(liens(container)).toEqual(['CPTComptes annuels 2025'])
    fireEvent.change(champ, { target: { value: 'zzz' } })
    expect(screen.getByText('Aucune pièce ne contient « zzz ».')).toBeTruthy()
    fireEvent.change(champ, { target: { value: '' } })
    expect(liens(container)).toHaveLength(2)
  })

  it('une piece choisie s\'affiche ; « Voir » remonte son dossier, les actions s\'annoncent', () => {
    const ouvrirDossier = vi.fn()
    const { container } = render(<EcranDocDemat ouvrirDossier={ouvrirDossier} />)
    fireEvent.click(screen.getByRole('button', { name: 'CNICarte d\'identite du gerant' }))
    expect(valeurAffichee('Controle de la piece')).toBe('A verifier')

    // Aucune action n'enregistre rien : elle le dit, jamais un faux succes (lot 11).
    fireEvent.click(screen.getByRole('button', { name: 'Verifier la carte d\'identite' }))
    expect(container.querySelector('p.rig-nonmaq__texte')!.textContent).toBe('Démonstration : rien n’est enregistré — « Verifier la carte d\'identite ».')

    fireEvent.click(screen.getByRole('button', { name: 'Voir' }))
    expect(ouvrirDossier).toHaveBeenCalledWith('2026B00811')
  })

  // Lot 11 : branche, l'ecran montre les pieces de la base (Pont/EcranDocDemat.cs), sans la mention « exemple ».
  const base: VueDocDemat = {
    mode: 'serveur', message: null, total: 3, pieces: [
      { id: '7', dossier: '004151', demande: 'TRANSNORD', demat: 'Liasse CFE 12', abrege: 'KBIS', libelle: 'Extrait Kbis', date: '2004-05-28', etat: 'En vigueur', fichier: 'kbis.pdf', infogreffe: 'ACQ' },
      { id: '8', dossier: '004151', demande: 'TRANSNORD', demat: 'Liasse CFE 12', abrege: 'STAT', libelle: 'Statuts', date: '', etat: 'Supprimée', fichier: 'statuts.pdf', infogreffe: '' },
      { id: '9', dossier: 'D0042', demande: '', demat: 'DAS 3', abrege: 'DAS', libelle: 'Declaration', date: '2004-06-01', etat: 'En vigueur', fichier: 'das.pdf', infogreffe: '' },
    ],
  }

  it('branche : les pieces de la base, groupees par dossier, la premiere choisie, sans « exemple »', async () => {
    const pont = installerFauxPont({ 'EcranDocDemat.Pieces': () => base })
    const { container } = render(<EcranDocDemat ouvrirDossier={vi.fn()} />)
    await waitFor(() => expect([...container.querySelectorAll('.rig-menu__tete')].map((b) => b.textContent)).toEqual(['▸0041512', '▸D00421']))
    expect(pont.appels).toHaveBeenCalledWith('EcranDocDemat.Pieces')
    expect(liens(container)).toEqual(['KBISExtrait Kbis', 'STATStatuts'])
    expect(container.querySelector('.rig-menu__lien--actif')!.textContent).toBe('KBISExtrait Kbis')
    expect(valeurAffichee('Nom du fichier')).toBe('kbis.pdf')
    expect(valeurAffichee('Etat Infogreffe')).toBe('ACQ')
    expect(screen.queryByText(/de démonstration/)).toBeNull()
    fireEvent.click(screen.getByRole('button', { name: 'STATStatuts' }))
    expect(valeurAffichee('Etat')).toBe('Supprimée')
    // Sans date de piece (DMCOPJ_DATE_PIECE NULL) : le champ reste vide (capture du 27/11/2026 : « undefined/undefined/ »).
    expect(valeurAffichee('Date de la piece')).toBe('—')
  })

  it('sans serveur : la demonstration, marquee « exemple » ; en panne : le motif et aucune piece', async () => {
    installerFauxPont({ 'EcranDocDemat.Pieces': () => ({ mode: 'demo', pieces: [], total: 0 }) })
    const { container, unmount } = render(<EcranDocDemat ouvrirDossier={vi.fn()} />)
    await waitFor(() => expect(screen.getByText(/Pièces de démonstration/)).toBeTruthy())
    expect(container.querySelectorAll('.rig-menu__tete')).toHaveLength(3)
    unmount(); retirerFauxPont()

    installerFauxPont({ 'EcranDocDemat.Pieces': () => ({ mode: 'erreur', message: 'La base du greffe 3801 ne répond pas.', pieces: [], total: 0 }) })
    const panne = render(<EcranDocDemat ouvrirDossier={vi.fn()} />)
    await waitFor(() => expect(screen.getByRole('alert').textContent).toContain('La base du greffe 3801 ne répond pas.'))
    expect(panne.container.querySelectorAll('.rig-menu__tete')).toHaveLength(0)
  })
})
