import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'
import { cleanup, fireEvent, render, screen, waitFor } from '@testing-library/react'
import { EcranEtiquettes, type PlancheLueVue, type VueEtiquettes } from './EcranEtiquettes'
import { installerFauxPont, retirerFauxPont } from '../test/faux-pont'

// « Étiquettes des déclarations » (PROC_RETIQ1, TRA-014, plan-78e3a1ea lot 37). Les regles (une etiquette par inscription du jour, deux par
// ligne, droits JREG et RETIQ1, « Aucun élément trouvé ») sont celles du serveur, jouees par tests/TransverseCourriersCheck (TRA-014 CA01 a CA07).
// Ici : l'ecran ENVOIE au pont le jour choisi, OUVRE la planche rendue dans la visionneuse, et GRISE son bouton avec le motif du serveur.

// jsdom n'a pas d'adresses blob : la visionneuse en recoit une par document.
const creer = URL.createObjectURL, revoquer = URL.revokeObjectURL
beforeEach(() => { URL.createObjectURL = vi.fn(() => 'blob:planche'); URL.revokeObjectURL = vi.fn() })
afterEach(() => { cleanup(); retirerFauxPont(); URL.createObjectURL = creer; URL.revokeObjectURL = revoquer })

const RETIQ1 = 'Vous n\'êtes pas autorisé à exécuter le processus \'RETIQ1\'.'
const vue = (refus: string | null = null): VueEtiquettes => ({ mode: 'serveur', message: null, jour: '2026-12-14', refus })
// « %PDF-1.7 » en base64 : la visionneuse en fait une adresse locale.
const planche: PlancheLueVue = { mode: 'serveur', message: null, planche: { fichier: 'Etiquettes declarations 20261214.pdf', pdf: 'JVBERi0xLjcK', etiquettes: 9, pages: 2 } }

describe('EcranEtiquettes', () => {
  it('TRA-014 CA07 : le jour propose, puis « Éditer les étiquettes » demande la planche de ce jour au pont et l\'ouvre dans la visionneuse', async () => {
    const pont = installerFauxPont({ 'EcranEtiquettes.Lire': () => vue(), 'EcranEtiquettes.Editer': () => planche })
    render(<EcranEtiquettes />)
    const jour = await screen.findByLabelText('Jour des formalités')
    await waitFor(() => expect((jour as HTMLInputElement).value).toBe('2026-12-14'))
    fireEvent.change(jour, { target: { value: '2026-12-15' } })
    fireEvent.click(screen.getByRole('button', { name: 'Éditer les étiquettes' }))
    const visionneuse = await screen.findByRole('region', { name: 'Visionneuse' })
    expect(pont.appels.mock.calls).toContainEqual(['EcranEtiquettes.Editer', '2026-12-15'])
    expect(visionneuse.querySelector('iframe.rig-apercu__pdf')?.getAttribute('title')).toBe('Etiquettes declarations 20261214.pdf')
    expect(visionneuse.querySelector('iframe')!.src).toBe('blob:planche#page=1&view=FitH')
    expect(visionneuse.textContent).toContain('PDF · 2 pages')
    // Une planche n'est gardee nulle part : aucune rotation a enregistrer.
    expect(screen.queryByRole('button', { name: /Pivoter la page/ })).toBeNull()
    expect(screen.getByText('9 étiquettes sur 2 page(s) pour les déclarations du 15/12/2026 ; rien n\'est écrit dans la base du greffe.').getAttribute('role')).toBe('status')
  })

  it('TRA-014 CA07 : sans RETIQ1, le bouton est grise, le motif du serveur en infobulle ; le clic le dit sans rien demander au pont', async () => {
    const pont = installerFauxPont({ 'EcranEtiquettes.Lire': () => vue(RETIQ1) })
    render(<EcranEtiquettes />)
    const bouton = screen.getByRole('button', { name: 'Éditer les étiquettes' })
    await waitFor(() => expect(bouton.getAttribute('aria-disabled')).toBe('true'))
    expect(bouton.getAttribute('title')).toBe(RETIQ1)
    fireEvent.click(bouton)
    expect((await screen.findByRole('alert')).textContent).toContain(RETIQ1)
    expect(pont.appels.mock.calls.map(([nom]) => nom)).toEqual(['EcranEtiquettes.Lire'])
  })

  it('TRA-014 CA07 : un refus 403 au clic est affiche et grise le bouton avec le motif du serveur ; un jour vide dit le refus de RIG v2', async () => {
    let reponse: PlancheLueVue = { mode: 'rejete', message: 'Aucun élément trouvé', planche: null }
    installerFauxPont({ 'EcranEtiquettes.Lire': () => vue(), 'EcranEtiquettes.Editer': () => reponse })
    render(<EcranEtiquettes />)
    const bouton = screen.getByRole('button', { name: 'Éditer les étiquettes' })
    await waitFor(() => expect((screen.getByLabelText('Jour des formalités') as HTMLInputElement).value).toBe('2026-12-14'))
    fireEvent.click(bouton)
    expect((await screen.findByRole('alert')).textContent).toContain('Aucun élément trouvé')
    expect(bouton.getAttribute('aria-disabled')).toBeNull()
    reponse = { mode: 'refuse', message: RETIQ1, planche: null }
    fireEvent.click(bouton)
    await waitFor(() => expect(bouton.getAttribute('aria-disabled')).toBe('true'))
    expect(bouton.getAttribute('title')).toBe(RETIQ1)
    expect(screen.getByRole('alert').textContent).toContain(RETIQ1)
    expect(screen.queryByRole('region', { name: 'Visionneuse' })).toBeNull()
  })
})
