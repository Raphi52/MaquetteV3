// L'apercu du vrai document (Apercu.tsx, plan-5f5dda2c lot 5) : la page entiere montre le document produit que le C# rend en pages
// (EcranGenere.ApercuEdition), et son motif quand il n'y en a pas.

import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'
import { cleanup, render, screen, waitFor } from '@testing-library/react'
import { Apercu, pagesPdf, SANS_DOCUMENT } from './Apercu'
import type { LigneEdition } from '../types'
import { installerFauxPont, retirerFauxPont } from '../../test/faux-pont'

const ligne = (autres: Partial<LigneEdition> = {}): LigneEdition => ({
  destinataire: 'ZEIT', nomDocument: 'Facture', agrafage: false, coffreFort: false, tribunalDigital: false, envoiParMail: false, exemplaires: 1,
  imprimer: true, imprimante: 'GREFFE-01', fileImprimante: '', affAvantImpression: false, rectoVerso: false, fileDifferee: '',
  impressionSupplementaire: false, niveau: 2, estGroupe: false, detail: null, nouvelle: false, retiree: false, nonSupprimable: null, ...autres,
})
/** « %PDF-1.7 », en base64 comme le JSON du pont rend un byte[]. */
const PDF = btoa('%PDF-1.7\n')

describe("L'aperçu du vrai document", () => {
  const blobs: Blob[] = []
  beforeEach(() => {
    // jsdom n'a pas d'adresses blob : on garde ce qui est donne a la visionneuse.
    URL.createObjectURL = vi.fn((b: Blob) => { blobs.push(b); return `blob:rig/${blobs.length}` })
    URL.revokeObjectURL = vi.fn()
  })
  afterEach(() => { cleanup(); retirerFauxPont(); blobs.length = 0 })

  it('un PDF produit se montre tel quel, en page entière, sans la barre de la visionneuse', async () => {
    const pont = installerFauxPont({ 'EcranGenere.ApercuEdition': () => ({ type: 'application/pdf', pages: [PDF], motif: null }) })
    render(<Apercu edition={ligne({ idEdition: 4435498 })} titre="Facture" />)
    expect(screen.getByRole('status').textContent).toBe('Lecture du document…')
    const cadre = await screen.findByTitle('Document — Facture')
    expect(cadre.getAttribute('src')).toBe('blob:rig/1#toolbar=0&navpanes=0&view=FitH')
    expect([blobs[0]!.type, await blobs[0]!.text()]).toEqual(['application/pdf', '%PDF-1.7\n'])
    expect(pont.appels.mock.calls).toEqual([['EcranGenere.ApercuEdition', 4435498]])
    // La molette y fait defiler les pages : elle ne remonte pas au panneau, qui passerait au document voisin.
    const panneau = vi.fn()
    document.body.addEventListener('wheel', panneau)
    cadre.parentElement!.dispatchEvent(new WheelEvent('wheel', { deltaY: 120, bubbles: true }))
    document.body.removeEventListener('wheel', panneau)
    expect(panneau).not.toHaveBeenCalled()
  })

  it("un PDF de plusieurs pages le dit, compté à son arbre des pages (la racine, pas un nœud)", async () => {
    const trois = '%PDF-1.7\n1 0 obj <</Type /Catalog /Pages 2 0 R>> endobj\n2 0 obj <</Type /Pages /Kids [3 0 R 4 0 R] /Count 3>> endobj\n'
      + '4 0 obj <</Type/Pages/Parent 2 0 R/Kids[5 0 R 6 0 R]/Count 2>> endobj\n3 0 obj <</Type /Page /Parent 2 0 R>> endobj\n'
    expect([pagesPdf(new TextEncoder().encode(trois)), pagesPdf(new TextEncoder().encode('%PDF-1.7\n<</Type /Page>>')), pagesPdf(new Uint8Array([1, 2]))])
      .toEqual([3, null, null])
    installerFauxPont({ 'EcranGenere.ApercuEdition': () => ({ type: 'application/pdf', pages: [btoa(trois)], motif: null }) })
    render(<Apercu edition={ligne({ idEdition: 5 })} titre="Bordereau" />)
    await waitFor(() => expect(document.querySelector('.rig-env__apercu-pages')?.textContent).toBe('3 pages · la molette les fait défiler'))
  })

  it('une image produite se montre page par page', async () => {
    installerFauxPont({ 'EcranGenere.ApercuEdition': () => ({ type: 'image/png', pages: ['AAAA', 'BBBB'], motif: null }) })
    render(<Apercu edition={ligne({ idEdition: 12 })} titre="Kbis" />)
    await waitFor(() => expect(screen.getAllByRole('img').map((i) => i.getAttribute('src'))).toEqual(['data:image/png;base64,AAAA', 'data:image/png;base64,BBBB']))
  })

  it("sans document, le motif du serveur se montre à la place : « pas encore produit »", async () => {
    const motif = 'Le document n\'est pas encore produit : le service d\'édition de RIG v2 le produira (l\'édition est « à générer »).'
    installerFauxPont({ 'EcranGenere.ApercuEdition': () => ({ type: '', pages: [], motif }) })
    render(<Apercu edition={ligne({ idEdition: 4451274 })} titre="Lettre d'envoi" />)
    await waitFor(() => expect(screen.getByRole('status').textContent).toBe(motif))
    expect(document.querySelector('iframe, img')).toBeNull()
  })

  it('une ligne sans édition en base ne demande rien au C# : la démonstration et une ligne ajoutée le disent', () => {
    const pont = installerFauxPont({})
    const { rerender } = render(<Apercu edition={ligne()} titre="Facture" />)
    expect(screen.getByRole('status').textContent).toBe(SANS_DOCUMENT.demonstration)
    rerender(<Apercu edition={ligne({ nouvelle: true, idEdition: null })} titre="Facture" />)
    expect(screen.getByRole('status').textContent).toBe(SANS_DOCUMENT.nouvelle)
    expect(pont.appels).not.toHaveBeenCalled()
  })

  it('un pont qui échoue se dit, au lieu d’une page vide', async () => {
    installerFauxPont({ 'EcranGenere.ApercuEdition': () => { throw new Error('serveur muet') } })
    render(<Apercu edition={ligne({ idEdition: 3 })} titre="Facture" />)
    await waitFor(() => expect(screen.getByRole('status').textContent).toBe('Le document ne se montre pas : serveur muet'))
  })
})
