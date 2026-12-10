import { afterEach, describe, expect, it } from 'vitest'
import { cleanup, fireEvent, render, screen, waitFor } from '@testing-library/react'
import {
  EcranParametres, type AppareilPropose, type ScannerActive, type ScannerChoisi, type VueParametres, type VueRecherche,
} from './EcranParametres'
import { installerFauxPont, retirerFauxPont } from '../test/faux-pont'

afterEach(() => { cleanup(); retirerFauxPont() })

// Les regles (desactive, muet, en panne, inconnu de RIG, les quatre etapes, la reconnaissance d'un appareil) sont calculees par
// Pont/EcranParametres.cs et Pont/RechercheReseau.cs, et jouees par tests/EcransMainBaseCheck (Scanners.cs). Ici : l'ecran AFFICHE
// ce que le pont rend, en rouge avec la raison, ne laisse choisir que les scanners utilisables, montre les etapes en pastilles,
// lance la recherche et la suit jusqu'a sa fin, teste une adresse et active un scanner.
const etapesDesactive = [
  { nom: 'Réseau', etat: 'ok', detail: 'Répond (192.0.2.12).' },
  { nom: 'Pilote', etat: 'inconnu', detail: 'Non vérifiable.' },
  { nom: 'Déclaré', etat: 'ok', detail: 'Déclaré au greffe sous « Judiciaire ».' },
  { nom: 'Activé', etat: 'ko', detail: 'Désactivé dans les scanners du greffe : RIG ne numérise pas avec.' },
] as const

const vue: VueParametres = {
  choisi: 'DR-S150 ACCUEIL:192.0.2.10',
  mode: 'serveur', message: null, echecPoste: null, plages: '172.20.4.0/22', peutActiver: true,
  scanners: [
    { nom: 'DR-S150 ACCUEIL:192.0.2.10', libelle: 'Accueil — Canon DR-S150', groupe: 'Scanners du greffe', motif: null },
    { nom: 'DR-S150 JUDICIAIRE:192.0.2.12', libelle: 'Judiciaire — Canon DR-S150', groupe: 'Scanners du greffe', motif: null },
    { nom: 'DR-S350NW RCS:192.0.2.11', libelle: 'Service RCS — Canon DR-S350NW', groupe: 'Scanners du greffe',
      motif: 'Ne répond pas sur le réseau (192.0.2.11) : scanner éteint, débranché ou hors du réseau du greffe.' },
    { nom: 'HP Scan', libelle: 'HP Scan', groupe: 'Installés sur ce poste',
      motif: 'Inconnu de RIG pour ce greffe : installé sur ce poste seulement, il n\'est pas déclaré dans les scanners du greffe.' },
  ],
}

const aucuneRecherche: VueRecherche = { plages: '', total: 0, faites: 0, appareils: [], autres: 0, finie: true, echec: null }

/** Le faux pont : la vue des scanners, aucune recherche, et ce que le test ajoute. */
function pont(autres: Record<string, (...args: unknown[]) => unknown> = {}) {
  return installerFauxPont({
    'EcranParametres.Scanners': () => vue,
    'EcranParametres.EtatRecherche': () => aucuneRecherche,
    ...autres,
  })
}

const options = () => screen.getAllByRole('radio')

const imprimante: AppareilPropose = {
  adresse: '172.20.4.89', nomReseau: 'rigedition2.amitel.local', sorte: 'Imprimante', libelle: 'RICOH IM C3000', modele: 'RICOH IM C3000',
  services: ['ping', 'impression RAW (9100)'], nomGreffe: null, gestes: [],
  etapes: [
    { nom: 'Réseau', etat: 'ok', detail: 'Répond (172.20.4.89).' },
    { nom: 'Pilote', etat: 'ok', detail: 'Installée sur ce poste : \\\\rigedition2\\Amitel Exploitation.' },
    { nom: 'Déclaré', etat: 'ko', detail: 'Inconnue de RIG pour ce greffe.' },
    { nom: 'Activé', etat: 'ko', detail: 'Pas encore déclarée.' },
  ],
  suite: 'Déclarez-la dans les imprimantes du greffe (RIG v2) sous le nom de sa file : \\\\rigedition2\\Amitel Exploitation.',
}

describe('EcranParametres', () => {
  it('montre les scanners par groupe ; ceux qui ne marcheront pas en rouge, la raison en entier dessous', async () => {
    pont()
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
    // Sans etapes rendues par le pont, aucune pastille ; sans recherche faite, aucun bloc « Trouvés sur le réseau ».
    expect(container.querySelector('.rig-etape')).toBeNull()
    expect(container.querySelector('.rig-parametres__reseau')).toBeNull()
  })

  it('un clic choisit un scanner utilisable ; un scanner en rouge ne se choisit pas', async () => {
    const faux = pont({ 'EcranParametres.ChoisirScanner': (nom): ScannerChoisi => ({ choisi: nom as string, rigV2: null }) })
    const { container } = render(<EcranParametres />)
    await waitFor(() => expect(options()).toHaveLength(4))

    fireEvent.click(options()[2]!)
    expect(faux.appels).not.toHaveBeenCalledWith('EcranParametres.ChoisirScanner', expect.anything())
    expect(options()[0]!.getAttribute('aria-checked')).toBe('true')

    fireEvent.click(options()[1]!)
    await waitFor(() => expect(options()[1]!.getAttribute('aria-checked')).toBe('true'))
    expect(faux.appels).toHaveBeenCalledWith('EcranParametres.ChoisirScanner', 'DR-S150 JUDICIAIRE:192.0.2.12')
    expect(options()[0]!.getAttribute('aria-checked')).toBe('false')
    // Ecrit dans la fiche RIG v2 : aucun avertissement.
    expect(container.querySelector('.rig-parametres__actuel [role="alert"]')).toBeNull()
  })

  it('le choix que RIG v2 n\'a pas pris : retenu quand meme, la raison sous « Votre scanner »', async () => {
    const motif = 'Votre compte (banc) n\'existe pas dans RIG v2 pour ce greffe : la numérisation de RIG v2 ne connaîtra pas votre scanner.'
    pont({ 'EcranParametres.ChoisirScanner': (nom): ScannerChoisi => ({ choisi: nom as string, rigV2: motif }) })
    const { container } = render(<EcranParametres />)
    await waitFor(() => expect(options()).toHaveLength(4))

    fireEvent.click(options()[1]!)
    await waitFor(() => expect(container.querySelector('.rig-parametres__actuel [role="alert"]')!.textContent).toBe(motif))
    expect(options()[1]!.getAttribute('aria-checked')).toBe('true')
  })

  it('le scanner retenu qui ne marche plus : son nom en rouge et la raison, a gauche', async () => {
    pont({ 'EcranParametres.Scanners': () => ({ ...vue, choisi: 'DR-S350NW RCS:192.0.2.11' }) })
    const { container } = render(<EcranParametres />)
    await waitFor(() => expect(options()).toHaveLength(4))
    const actuel = container.querySelector('.rig-parametres__actuel')!
    expect(actuel.querySelector('b')!.className).toBe('rig-parametres__nom--alerte')
    expect(actuel.querySelector('.rig-parametres__alerte')!.textContent).toMatch(/^Ne répond pas sur le réseau \(192\.0\.2\.11\)/)
  })

  it('sans serveur : « exemple » ; Windows muet : la raison ; « Relire la liste » relit', async () => {
    const faux = pont({
      'EcranParametres.Scanners': () => ({ ...vue, mode: 'demo', choisi: '', echecPoste: 'Windows n\'a pas rendu les scanners de ce poste en 5 secondes.' }),
    })
    const { container } = render(<EcranParametres />)
    await waitFor(() => expect(options()).toHaveLength(4))
    expect(container.querySelector('.rig-eg-note[role="note"]')!.textContent).toMatch(/Scanners de démonstration/)
    expect(container.querySelector('.rig-eg-note[role="alert"]')!.textContent).toMatch(/en 5 secondes/)
    expect(container.querySelector('.rig-parametres__vide')!.textContent).toBe('Aucun scanner choisi')

    fireEvent.click(screen.getByRole('button', { name: 'Relire la liste' }))
    await waitFor(() => expect(faux.appels.mock.calls.filter((c) => c[0] === 'EcranParametres.Scanners')).toHaveLength(2))
  })

  it('les quatre etapes en pastilles, le conseil, et « Activer » qui active puis relit la liste', async () => {
    const avecEtapes: VueParametres = {
      ...vue,
      scanners: [{ ...vue.scanners[1]!, motif: etapesDesactive[3].detail, etapes: [...etapesDesactive],
                   suite: 'Activez-le pour que les agents puissent le choisir.', gestes: ['activer'] }],
    }
    let actif = false
    const faux = pont({
      'EcranParametres.Scanners': () => (actif ? { ...avecEtapes, scanners: [{ ...avecEtapes.scanners[0]!, motif: null, gestes: [], suite: null }] } : avecEtapes),
      'EcranParametres.ActiverScanner': (): ScannerActive => { actif = true; return { active: true, motif: null } },
    })
    const { container } = render(<EcranParametres />)
    await waitFor(() => expect(container.querySelectorAll('.rig-etape')).toHaveLength(4))

    const pastilles = [...container.querySelectorAll('.rig-etape')]
    expect(pastilles.map((p) => p.textContent)).toEqual(['✓Réseau', '?Pilote', '✓Déclaré', '✕Activé'])
    expect(pastilles.map((p) => p.className)).toEqual([
      'rig-etape rig-etape--ok rig-lm-t-vert', 'rig-etape rig-etape--inconnu rig-lm-t-gris',
      'rig-etape rig-etape--ok rig-lm-t-vert', 'rig-etape rig-etape--ko rig-lm-t-rouge',
    ])
    expect(pastilles[3]!.getAttribute('aria-label')).toBe('Activé : Désactivé dans les scanners du greffe : RIG ne numérise pas avec.')
    expect(container.querySelector('.rig-parametres__suite')!.textContent).toBe('Activez-le pour que les agents puissent le choisir.')
    // Le geste est HORS du bouton du choix (un bouton n'en contient pas d'autre).
    expect(options()[0]!.querySelector('button')).toBeNull()

    fireEvent.click(screen.getByRole('button', { name: 'Activer' }))
    await waitFor(() => expect(options()[0]!.getAttribute('aria-disabled')).toBeNull())
    expect(faux.appels).toHaveBeenCalledWith('EcranParametres.ActiverScanner', 'DR-S150 JUDICIAIRE:192.0.2.12')
    expect(faux.appels.mock.calls.filter((c) => c[0] === 'EcranParametres.Scanners')).toHaveLength(2)
    expect(screen.queryByRole('button', { name: 'Activer' })).toBeNull()
  })

  it('« Activer » refuse : la raison s\'affiche, rien ne change', async () => {
    const motif = 'Seul un agent d\'Amitel active un scanner du greffe, comme dans « Gestion des scanners » de RIG v2.'
    const faux = pont({
      'EcranParametres.Scanners': () => ({ ...vue, scanners: [{ ...vue.scanners[1]!, etapes: [...etapesDesactive], gestes: ['activer'] }] }),
      'EcranParametres.ActiverScanner': (): ScannerActive => ({ active: false, motif }),
    })
    const { container } = render(<EcranParametres />)
    fireEvent.click(await screen.findByRole('button', { name: 'Activer' }))
    await waitFor(() => expect(container.querySelector('.rig-parametres__recherche [role="alert"]')!.textContent).toBe(motif))
    expect(faux.appels.mock.calls.filter((c) => c[0] === 'EcranParametres.Scanners')).toHaveLength(1)
  })

  it('« Rechercher » parcourt les plages proposees et montre les appareils au fur et a mesure, jusqu\'a la fin', async () => {
    let lectures = 0
    const enCours: VueRecherche = { plages: '172.20.4.0/22', total: 1022, faites: 0, appareils: [], autres: 0, finie: false, echec: null }
    const faux = pont({
      'EcranParametres.LancerRecherche': (): VueRecherche => enCours,
      'EcranParametres.EtatRecherche': (): VueRecherche => {
        lectures++
        // La lecture au montage : aucune recherche. Puis la recherche avance, et finit.
        if (lectures === 1) return aucuneRecherche
        if (lectures === 2) return { ...enCours, faites: 400, appareils: [imprimante] }
        return { ...enCours, faites: 1022, appareils: [imprimante], autres: 12, finie: true }
      },
    })
    const { container } = render(<EcranParametres />)
    await waitFor(() => expect(options()).toHaveLength(4))
    const plages = screen.getByLabelText('Plages d\'adresses') as HTMLInputElement
    expect(plages.value).toBe('172.20.4.0/22')

    fireEvent.click(screen.getByRole('button', { name: 'Rechercher les scanners et imprimantes' }))
    await waitFor(() => expect((screen.getByRole('button', { name: 'Recherche en cours…' }) as HTMLButtonElement).disabled).toBe(true))
    expect(faux.appels).toHaveBeenCalledWith('EcranParametres.LancerRecherche', '172.20.4.0/22')

    await waitFor(() => expect(container.querySelector('.rig-parametres__progression .rig-parametres__detail')!.textContent)
      .toBe('400 / 1022 adresses · 1 appareil(s)'))
    await waitFor(() => expect(container.querySelector('.rig-parametres__progression .rig-parametres__detail')!.textContent)
      .toBe('1022 adresse(s) parcourue(s) · 1 appareil(s) · 12 autre(s) écarté(s) (postes, serveurs)'))
    const appareil = container.querySelector('.rig-parametres__appareil')!
    expect(appareil.querySelector('.rig-parametres__sorte')!.textContent).toBe('Imprimante')
    expect(appareil.querySelector('.rig-parametres__nom')!.textContent).toBe('RICOH IM C3000')
    expect(appareil.querySelector('.rig-parametres__detail')!.textContent)
      .toBe('172.20.4.89 · rigedition2.amitel.local · ping, impression RAW (9100)')
    expect([...appareil.querySelectorAll('.rig-etape')].map((p) => p.className.split(' ')[1]))
      .toEqual(['rig-etape--ok', 'rig-etape--ok', 'rig-etape--ko', 'rig-etape--ko'])
    expect(appareil.querySelector('.rig-parametres__suite')!.textContent).toMatch(/^Déclarez-la dans les imprimantes du greffe/)
    expect((screen.getByRole('button', { name: 'Rechercher les scanners et imprimantes' }) as HTMLButtonElement).disabled).toBe(false)

    // Finie : la relecture s'arrete.
    const avant = lectures
    await new Promise((r) => setTimeout(r, 900))
    expect(lectures).toBe(avant)
  })

  it('Entree dans « Plages d\'adresses » lance la recherche, comme le bouton (ClavierCheck)', async () => {
    const faux = pont({ 'EcranParametres.LancerRecherche': (): VueRecherche => ({ ...aucuneRecherche, plages: '10.0.0.0/24', total: 254 }) })
    render(<EcranParametres />)
    await waitFor(() => expect(options()).toHaveLength(4))
    const plages = screen.getByLabelText('Plages d\'adresses')
    fireEvent.change(plages, { target: { value: '10.0.0.0/24' } })
    fireEvent.keyDown(plages, { key: 'Enter' })
    await waitFor(() => expect(faux.appels).toHaveBeenCalledWith('EcranParametres.LancerRecherche', '10.0.0.0/24'))
  })

  it('« Ajouter par adresse » teste l\'adresse et l\'ajoute ; une adresse inconnue dit pourquoi', async () => {
    const faux = pont({
      'EcranParametres.TesterAdresse': (adresse): VueRecherche => (adresse === 'inconnu.local'
        ? { ...aucuneRecherche, echec: '« inconnu.local » : ni une adresse IPv4, ni un nom que le DNS connaît.' }
        : { ...aucuneRecherche, appareils: [{ ...imprimante, adresse: adresse as string }] }),
    })
    const { container } = render(<EcranParametres />)
    await waitFor(() => expect(options()).toHaveLength(4))
    const champ = screen.getByLabelText('Ajouter par adresse') as HTMLInputElement

    fireEvent.change(champ, { target: { value: 'inconnu.local' } })
    fireEvent.click(screen.getByRole('button', { name: 'Tester' }))
    await waitFor(() => expect(container.querySelector('.rig-parametres__recherche [role="alert"]')!.textContent).toMatch(/^« inconnu\.local »/))
    expect(champ.value).toBe('inconnu.local')

    fireEvent.change(champ, { target: { value: '172.20.4.89' } })
    fireEvent.keyDown(champ, { key: 'Enter' })
    await waitFor(() => expect(container.querySelector('.rig-parametres__appareil')).not.toBeNull())
    expect(faux.appels).toHaveBeenCalledWith('EcranParametres.TesterAdresse', '172.20.4.89')
    expect(champ.value).toBe('')
    expect(container.querySelector('.rig-parametres__recherche [role="alert"]')).toBeNull()
  })
})
