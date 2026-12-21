// « Exporter » de la barre d'une liste (TRA-026, lot 11 du plan « Reconstruction de RIG — phase 3 », 18/12/2026) : la liste AFFICHEE part
// au C# (Liste.ExporterClasseur, Pont/ExportListe.cs), qui rend le classeur .xlsx du serveur ; l'ecran l'enregistre sur le poste et dit ce
// qu'il a fait, ou le motif, sans fichier. Le classeur lui-meme est relu par le banc tests/TransverseExportsCheck.

import { afterEach, describe, expect, it, vi } from 'vitest'
import { cleanup, fireEvent, render, screen, waitFor } from '@testing-library/react'
import { EnteteListe } from './ListeModerne'
import { installerFauxPont, retirerFauxPont } from '../test/faux-pont'

afterEach(() => {
  cleanup()
  retirerFauxPont()
  vi.restoreAllMocks()
})

/** Les telechargements de la fenetre : le nom du fichier et le blob que le lien a recu. */
function espionnerTelechargements() {
  const blobs: Blob[] = []
  const noms: string[] = []
  const creer = URL.createObjectURL, revoquer = URL.revokeObjectURL
  URL.createObjectURL = vi.fn((b: Blob) => { blobs.push(b); return 'blob:classeur' })
  URL.revokeObjectURL = vi.fn()
  vi.spyOn(HTMLAnchorElement.prototype, 'click').mockImplementation(function (this: HTMLAnchorElement) { noms.push(this.download) })
  return { blobs, noms, rendre: () => { URL.createObjectURL = creer; URL.revokeObjectURL = revoquer } }
}

const lignes = [['2026B00490', '1 234,50 €', '18/12/2026'], ['004151', undefined, '01/02/2026']]

describe('BarreListe : « Exporter » la liste dans un classeur', () => {
  it('TRA-026 CA01 : la liste affichee part au C#, le classeur .xlsx rendu est enregistre sur le poste, la barre le dit', async () => {
    const octets = [0x50, 0x4b, 0x03, 0x04, 0x14, 0x00]
    const pont = installerFauxPont({
      'Liste.ExporterClasseur': () => ({ fichier: 'Dossiers à relancer.xlsx', contenu: btoa(String.fromCharCode(...octets)), motif: null }),
    })
    const poste = espionnerTelechargements()
    try {
      render(<EnteteListe titre="Dossiers à relancer" exporter={{ entetes: ['Dossier', 'Montant dû', 'Échéance'], lignes: () => lignes }} />)
      fireEvent.click(screen.getByRole('button', { name: 'Exporter' }))
      await waitFor(() => expect(screen.getByRole('status').textContent).toBe('« Dossiers à relancer.xlsx » enregistré : 2 lignes.'))
      // Les cellules telles qu'affichees, une cellule absente en null (JSON) : le serveur les retype (ModuleExports.Valeur).
      expect(pont.appels.mock.calls).toEqual([['Liste.ExporterClasseur', 'Dossiers à relancer', ['Dossier', 'Montant dû', 'Échéance'],
        [['2026B00490', '1 234,50 €', '18/12/2026'], ['004151', null, '01/02/2026']]]])
      expect(poste.noms).toEqual(['Dossiers à relancer.xlsx'])
      expect(poste.blobs[0]!.type).toBe('application/vnd.openxmlformats-officedocument.spreadsheetml.sheet')
      expect([...new Uint8Array(await poste.blobs[0]!.arrayBuffer())]).toEqual(octets)
      expect(screen.getByRole('status').getAttribute('data-ok')).toBe('true')
    } finally { poste.rendre() }
  })

  it('TRA-026 CA03 : un refus (liste vide, sans serveur) est dit dans la barre, au mot pres, et rien n’est enregistre', async () => {
    installerFauxPont({
      'Liste.ExporterClasseur': () => ({ fichier: null, contenu: null, motif: "Il n'y a aucune donnée à exporter." }),
    })
    const poste = espionnerTelechargements()
    try {
      render(<EnteteListe titre="Liste vide" exporter={{ entetes: ['A'], lignes: () => [] }} />)
      fireEvent.click(screen.getByRole('button', { name: 'Exporter' }))
      await waitFor(() => expect(screen.getByRole('status').textContent).toBe("Il n'y a aucune donnée à exporter."))
      expect([poste.noms, poste.blobs.length, screen.getByRole('status').getAttribute('data-ok')]).toEqual([[], 0, 'false'])
    } finally { poste.rendre() }
  })

  it('TRA-026 CA01 (jumeau) : une liste qui ne donne pas ses lignes n’a pas de bouton « Exporter »', () => {
    render(<EnteteListe titre="Sans export" />)
    expect(screen.queryByRole('button', { name: 'Exporter' })).toBeNull()
  })
})
