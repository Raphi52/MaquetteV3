// LES PAGES d'un document des visionneuses « Voir un PDF » et « Voir une image » (forme Document, FormeDocument.tsx). Plan « RIG v3
// complet », lot 17, 28/11/2026 : la fiche lue dans la base porte le fichier (FicheEcran.Document, Serveur/Socle/EcransGeneres/
// FichierGed.cs) ; avant, la fenetre disait « ses pages ne sont pas encore affichées par RIG v3 ».
//   - un PDF s'affiche dans le lecteur PDF du navigateur (un cadre), comme le navigateur integre de RIG v2 (OPE_PDF.cs:295-299) ;
//   - une image de plusieurs pages se parcourt page a page : premiere, precedente, suivante, derniere (OPE_IMAGE.cs:28-35) ; une image
//     d'une seule page n'a AUCUNE navigation (jumeau : la meme image, une page) ;
//   - un document sans page dit pourquoi (le motif du serveur), sans cadre ni image.

import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'
import { cleanup, fireEvent, render, screen, waitFor } from '@testing-library/react'
import { EcranGenere } from '../EcranGenere'
import type { DescripteurEcranVue, LigneEcranVue } from '../../plan/types'
import { installerFauxPont, retirerFauxPont } from '../../test/faux-pont'

const urls: Blob[] = []
beforeEach(() => {
  urls.length = 0
  Object.assign(URL, { createObjectURL: vi.fn((b: Blob) => { urls.push(b); return `blob:page-${urls.length}` }), revokeObjectURL: vi.fn() })
})
afterEach(() => { cleanup(); retirerFauxPont() })

const visionneuse = (code: string, titre: string, valider: string): DescripteurEcranVue => ({
  code, titre, forme: 'Document', sujet: 'pièces', recherche: 'Rechercher…', criteres: [], valider, rang: 4,
  etats: [{ code: 'Validee', libelle: 'Disponible', icone: 'validee' }],
  groupes: ['Pièces'], marches: [], parametres: [], gestes: [], lignes: [], membres: [], enOnglets: false, colonnes: [],
  sections: [{ titre: 'Ouverture', consigne: '', obligatoire: true, champs: [{ libelle: 'Fichier', type: 'Texte', options: [] }] }],
})

const ligne: LigneEcranVue = { nom: 'piece.pdf', precisions: 'Document D1', groupe: 'Pièces', etat: 'Validee', faites: [], id: 'D1' }
const base64 = (texte: string) => btoa(texte)

function brancher(document: { type: string; pages: string[]; motif: string | null } | null) {
  installerFauxPont({
    'EcranGenere.Lignes': () => ({ mode: 'base', message: null, greffe: '3801', lignes: [ligne], exemples: [] }),
    'EcranGenere.Fiche': () => ({
      mode: 'base', message: null,
      fiche: { procedure: 'PROC_TEST', id: 'D1', nom: 'piece.pdf', lectureSeule: false, motif: null, document,
        sections: [{ titre: 'Ouverture', champs: [{ libelle: 'Fichier', valeur: 'piece.pdf', modifiable: false, colonnes: [], lignes: [] }] }] },
    }),
  })
}

describe('Visionneuses : les pages du document lu dans la base', () => {
  it('un PDF s’affiche dans le lecteur PDF du navigateur', async () => {
    brancher({ type: 'application/pdf', pages: [base64('%PDF-1.4 banc')], motif: null })
    const { container } = render(<EcranGenere descripteur={visionneuse('PROC_TEST', 'Voir un PDF', 'Imprimer tout')} />)
    const cadre = await waitFor(() => {
      const c = container.querySelector('.rig-eg-page iframe')
      expect(c).not.toBeNull()
      return c as HTMLIFrameElement
    })
    expect(cadre.getAttribute('src')).toBe('blob:page-1#view=FitH')
    expect(cadre.getAttribute('title')).toBe('piece.pdf')
    expect(urls[0]!.type).toBe('application/pdf')
    expect(await urls[0]!.text()).toBe('%PDF-1.4 banc')
    expect(container.textContent).not.toContain('pas encore affichées')
  })

  it('une image de trois pages se parcourt page a page', async () => {
    brancher({ type: 'image/png', pages: [base64('p1'), base64('p2'), base64('p3')], motif: null })
    const { container } = render(<EcranGenere descripteur={visionneuse('PROC_TEST', 'Voir une image', 'Ajuster à la fenêtre')} />)
    await waitFor(() => expect(screen.getByAltText('Page 1 sur 3')).toBeTruthy())
    fireEvent.click(screen.getByRole('button', { name: 'Page suivante' }))
    expect(screen.getByAltText('Page 2 sur 3').getAttribute('src')).toBe('blob:page-2')
    fireEvent.click(screen.getByRole('button', { name: 'Dernière page (p.3)' }))
    expect(screen.getByAltText('Page 3 sur 3')).toBeTruthy()
    fireEvent.click(screen.getByRole('button', { name: 'Page suivante' }))
    expect(screen.getByAltText('Page 3 sur 3')).toBeTruthy()
    fireEvent.click(screen.getByRole('button', { name: 'Première page' }))
    expect(screen.getByAltText('Page 1 sur 3')).toBeTruthy()
    expect(container.querySelector('.rig-eg-page iframe')).toBeNull()
  })

  it('une image d’une seule page n’a pas de navigation', async () => {
    brancher({ type: 'image/gif', pages: [base64('GIF89a')], motif: null })
    render(<EcranGenere descripteur={visionneuse('PROC_TEST', 'Voir une image', 'Ajuster à la fenêtre')} />)
    await waitFor(() => expect(screen.getByAltText('Page 1 sur 1')).toBeTruthy())
    expect(screen.queryByRole('button', { name: 'Page suivante' })).toBeNull()
  })

  it('un document sans page dit pourquoi', async () => {
    brancher({ type: '', pages: [], motif: 'Le fichier de la GED n’est pas un PDF : la visionneuse ne l’ouvre pas.' })
    const { container } = render(<EcranGenere descripteur={visionneuse('PROC_TEST', 'Voir un PDF', 'Imprimer tout')} />)
    await waitFor(() => expect(container.querySelector('.rig-eg-page')?.textContent).toContain('n’est pas un PDF'))
    expect(container.querySelector('.rig-eg-page iframe, .rig-eg-page img')).toBeNull()
  })
})
