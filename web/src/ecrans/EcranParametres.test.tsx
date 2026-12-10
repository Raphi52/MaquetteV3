import { afterEach, describe, expect, it } from 'vitest'
import { cleanup, fireEvent, render, screen, waitFor } from '@testing-library/react'
import { EcranParametres, type ScannerChoisi, type VueParametres } from './EcranParametres'
import { installerFauxPont, retirerFauxPont } from '../test/faux-pont'

afterEach(() => { cleanup(); retirerFauxPont() })

// Les regles (desactive, muet, en panne, inconnu de RIG) sont calculees par Pont/EcranParametres.cs et jouees par
// tests/EcransMainBaseCheck (Scanners.cs). Ici : l'ecran AFFICHE ce que le pont rend, en rouge avec la raison, et ne laisse
// choisir que les scanners utilisables.
const vue: VueParametres = {
  choisi: 'DR-S150 ACCUEIL:192.0.2.10',
  mode: 'serveur', message: null, echecPoste: null,
  scanners: [
    { nom: 'DR-S150 ACCUEIL:192.0.2.10', libelle: 'Accueil — Canon DR-S150', groupe: 'Scanners du greffe', motif: null },
    { nom: 'DR-S150 JUDICIAIRE:192.0.2.12', libelle: 'Judiciaire — Canon DR-S150', groupe: 'Scanners du greffe', motif: null },
    { nom: 'DR-S350NW RCS:192.0.2.11', libelle: 'Service RCS — Canon DR-S350NW', groupe: 'Scanners du greffe',
      motif: 'Ne répond pas sur le réseau (192.0.2.11) : scanner éteint, débranché ou hors du réseau du greffe.' },
    { nom: 'HP Scan', libelle: 'HP Scan', groupe: 'Installés sur ce poste',
      motif: 'Inconnu de RIG pour ce greffe : installé sur ce poste seulement, il n\'est pas déclaré dans les scanners du greffe.' },
  ],
}

const options = () => screen.getAllByRole('radio')

describe('EcranParametres', () => {
  it('montre les scanners par groupe ; ceux qui ne marcheront pas en rouge, la raison en entier dessous', async () => {
    installerFauxPont({ 'EcranParametres.Scanners': () => vue })
    const { container } = render(<EcranParametres />)

    await waitFor(() => expect(options()).toHaveLength(4))
    expect(container.querySelector('.rig-resultats-proc__compte')!.textContent).toBe('4 scanner(s) · 2 utilisable(s)')
    expect([...container.querySelectorAll('.rig-parametres__titre')].map((t) => t.textContent))
      .toEqual(['Scanners du greffe', 'Installés sur ce poste'])
    const [accueil, , rcs, poste] = options()
    expect(accueil!.getAttribute('aria-checked')).toBe('true')
    expect(accueil!.className).toBe('rig-parametres__scanner rig-parametres__scanner--choisi')
    expect(accueil!.querySelector('.rig-parametres__detail')!.textContent).toBe('DR-S150 ACCUEIL:192.0.2.10')
    expect(rcs!.className).toBe('rig-parametres__scanner rig-parametres__scanner--alerte')
    expect(rcs!.getAttribute('aria-disabled')).toBe('true')
    expect(rcs!.querySelector('.rig-parametres__alerte')!.textContent)
      .toBe('Ne répond pas sur le réseau (192.0.2.11) : scanner éteint, débranché ou hors du réseau du greffe.')
    // Le nom du pilote n'est pas repete quand il est le libelle.
    expect(poste!.querySelector('.rig-parametres__detail')).toBeNull()
    expect(poste!.querySelector('.rig-parametres__alerte')!.textContent).toMatch(/^Inconnu de RIG pour ce greffe/)
    expect(container.querySelector('.rig-parametres__actuel b')!.textContent).toBe('Accueil — Canon DR-S150')
  })

  it('un clic choisit un scanner utilisable ; un scanner en rouge ne se choisit pas', async () => {
    const pont = installerFauxPont({
      'EcranParametres.Scanners': () => vue,
      'EcranParametres.ChoisirScanner': (nom): ScannerChoisi => ({ choisi: nom as string, rigV2: null }),
    })
    const { container } = render(<EcranParametres />)
    await waitFor(() => expect(options()).toHaveLength(4))

    fireEvent.click(options()[2]!)
    expect(pont.appels).not.toHaveBeenCalledWith('EcranParametres.ChoisirScanner', expect.anything())
    expect(options()[0]!.getAttribute('aria-checked')).toBe('true')

    fireEvent.click(options()[1]!)
    await waitFor(() => expect(options()[1]!.getAttribute('aria-checked')).toBe('true'))
    expect(pont.appels).toHaveBeenCalledWith('EcranParametres.ChoisirScanner', 'DR-S150 JUDICIAIRE:192.0.2.12')
    expect(options()[0]!.getAttribute('aria-checked')).toBe('false')
    // Ecrit dans la fiche RIG v2 : aucun avertissement.
    expect(container.querySelector('.rig-parametres__actuel [role="alert"]')).toBeNull()
  })

  it('le choix que RIG v2 n\'a pas pris : retenu quand meme, la raison sous « Votre scanner »', async () => {
    const motif = 'Votre compte (banc) n\'existe pas dans RIG v2 pour ce greffe : la numérisation de RIG v2 ne connaîtra pas votre scanner.'
    installerFauxPont({
      'EcranParametres.Scanners': () => vue,
      'EcranParametres.ChoisirScanner': (nom): ScannerChoisi => ({ choisi: nom as string, rigV2: motif }),
    })
    const { container } = render(<EcranParametres />)
    await waitFor(() => expect(options()).toHaveLength(4))

    fireEvent.click(options()[1]!)
    await waitFor(() => expect(container.querySelector('.rig-parametres__actuel [role="alert"]')!.textContent).toBe(motif))
    expect(options()[1]!.getAttribute('aria-checked')).toBe('true')
  })

  it('le scanner retenu qui ne marche plus : son nom en rouge et la raison, a gauche', async () => {
    installerFauxPont({ 'EcranParametres.Scanners': () => ({ ...vue, choisi: 'DR-S350NW RCS:192.0.2.11' }) })
    const { container } = render(<EcranParametres />)
    await waitFor(() => expect(options()).toHaveLength(4))
    const actuel = container.querySelector('.rig-parametres__actuel')!
    expect(actuel.querySelector('b')!.className).toBe('rig-parametres__nom--alerte')
    expect(actuel.querySelector('.rig-parametres__alerte')!.textContent).toMatch(/^Ne répond pas sur le réseau \(192\.0\.2\.11\)/)
  })

  it('sans serveur : « exemple » ; Windows muet : la raison ; « Chercher a nouveau » relit', async () => {
    const pont = installerFauxPont({
      'EcranParametres.Scanners': () => ({ ...vue, mode: 'demo', choisi: '', echecPoste: 'Windows n\'a pas rendu les scanners de ce poste en 5 secondes.' }),
    })
    const { container } = render(<EcranParametres />)
    await waitFor(() => expect(options()).toHaveLength(4))
    expect(container.querySelector('.rig-eg-note[role="note"]')!.textContent).toMatch(/Scanners de démonstration/)
    expect(container.querySelector('.rig-eg-note[role="alert"]')!.textContent).toMatch(/en 5 secondes/)
    expect(container.querySelector('.rig-parametres__vide')!.textContent).toBe('Aucun scanner choisi')

    fireEvent.click(screen.getByRole('button', { name: 'Chercher à nouveau' }))
    await waitFor(() => expect(pont.appels.mock.calls.filter((c) => c[0] === 'EcranParametres.Scanners')).toHaveLength(2))
  })
})
