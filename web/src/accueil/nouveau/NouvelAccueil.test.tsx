import { afterEach, describe, expect, it, vi } from 'vitest'
import { act, cleanup, fireEvent, render } from '@testing-library/react'
import { Accueil } from '../../composants/Accueil'
import { nouvelAccueil, panneauTuiles, vuePlan } from '../../test/accueil'
import type { GesteIle, VuePlanAccueil } from '../types'

afterEach(cleanup)

// Ce que montre chaque groupe : groupes.test.ts. Ici : les gestes de la page et ceux que remontent les cartes.
function rendre(theme = 'clair', vue: VuePlanAccueil = vuePlan({ nouveau: nouvelAccueil() })) {
  const geste = vi.fn<(g: GesteIle) => void>(), r = render(<Accueil vue={vue} geste={geste} theme={theme} />), { container } = r
  const un = (s: string) => container.querySelector<HTMLElement>(s)!
  return {
    ...r, un, gestes: () => geste.mock.calls.map(([g]) => [g.nom, g.valeur]),
    titre: () => un('.na-titre').textContent, noms: () => [...container.querySelectorAll('.na-carte')].map((c) => c.querySelector('strong')!.textContent),
    bouton: (nom: string) => [...container.querySelectorAll<HTMLElement>('.na-barre button')].find((b) => b.querySelector('span')!.textContent!.replace(/\s/g, ' ') === nom)!,
    redessiner: (v: VuePlanAccueil) => r.rerender(<Accueil vue={v} geste={geste} theme={theme} />),
  }
}

describe("l'aperçu des cartes à l'ouverture", () => {
  afterEach(() => { vi.useRealTimers() })
  const avancer = (ms: number) => act(() => { vi.advanceTimersByTime(ms) })
  function huitCartes(theme = 'clair') {
    vi.useFakeTimers()
    const { familles } = nouvelAccueil()
    const vue = vuePlan({ nouveau: nouvelAccueil({ familles: Array.from({ length: 8 }, (_, i) => ({ ...familles[i % 3]!, code: String(i) })) }) })
    const r = rendre(theme, vue)
    const actives = () => [...r.container.querySelectorAll('.na-case')].flatMap((c, i) => c.matches('.na-penche') || c.querySelector('.na-penche, .na-carte--au-dos') ? [i + 1] : [])
    return { ...r, vue, actives }
  }

  it('incline les cartes 1, 2, 4 et 8 une fois, même si les compteurs sont rafraîchis', () => {
    const { actives, un, gestes, redessiner, vue } = huitCartes()
    avancer(3999)
    expect(actives()).toEqual([])
    redessiner({ ...vue })
    avancer(1)
    expect(actives()).toEqual([1])
    expect(un('.na-penche .na-lecture').textContent).toBe('66 IMR à numériser')
    avancer(1300)
    expect(actives()).toEqual([2])
    expect(un('.na-penche .na-lecture').textContent).toBe('12 comptes à déposer')
    expect(un('.na-penche .na-part.na-lu')).toBeTruthy()
    avancer(1300)
    expect(actives()).toEqual([4])
    avancer(1300)
    expect(actives()).toEqual([8])
    avancer(2199)
    expect(actives()).toEqual([8])
    avancer(1)
    expect(actives()).toEqual([])
    expect(un('.na-plaque--lit')).toBeNull()
    avancer(4000)
    expect(actives()).toEqual([])
    expect(gestes()).toEqual([])
  })

  it('Pétale retourne les cartes 1, 4 et 7 puis les repose ensemble', () => {
    const { actives, gestes } = huitCartes('petale')
    avancer(4000)
    expect(actives()).toEqual([1])
    avancer(1300)
    expect(actives()).toEqual([1, 4])
    avancer(1300)
    expect(actives()).toEqual([1, 4, 7])
    avancer(2200)
    expect(actives()).toEqual([])
    expect(gestes()).toEqual([])
  })

  it("fermer les réglages après un changement de thème lance l'aperçu du nouveau thème", () => {
    const { un, rerender, vue, actives } = huitCartes()
    fireEvent.click(un('.na-outil'))
    const ouverte = { ...vue, entete: { ...vue.entete, panneauOuvert: true, panneau: panneauTuiles() } }
    const geste = vi.fn()
    rerender(<Accueil vue={ouverte} geste={geste} theme="petale" />)
    avancer(4000)
    expect(actives()).toEqual([])
    fireEvent.click(un('.rig-voile-clic'))
    rerender(<Accueil vue={vue} geste={geste} theme="petale" />)
    avancer(4000)
    expect(actives()).toEqual([1])
  })

  it('un clic sur le verso en cours reste utilisable et arrête la suite', () => {
    const { un, gestes, actives } = huitCartes('petale')
    avancer(4000)
    const bouton = un('.na-carte--au-dos .na-bouton')
    expect(bouton).toBeTruthy()
    fireEvent.pointerDown(bouton)
    expect(bouton.closest('[inert]')).toBeNull()
    fireEvent.click(bouton)
    expect(un('.na-titre').textContent).toContain('Arrivées')
    fireEvent.click(un('.na-retour'))
    avancer(5300)
    expect(actives()).toEqual([])
    expect(gestes()).toEqual([])
  })

  it('la souris reprend la lecture et le clavier peut empêcher le départ', () => {
    const { un, actives, unmount } = huitCartes()
    avancer(4000)
    const zone = un('.na-case:nth-child(2) .na-zone')
    fireEvent.pointerOver(zone)
    fireEvent.pointerMove(zone)
    avancer(1300)
    expect(actives()).toEqual([2])
    expect(un('.na-penche .na-lecture').textContent).toBe('22 régularisations')
    fireEvent.pointerOut(zone)
    avancer(1300)
    expect(actives()).toEqual([])
    unmount()
    const autre = huitCartes('petale')
    fireEvent.keyDown(autre.un('.na-recto'), { key: 'Tab' })
    avancer(4000)
    expect(autre.actives()).toEqual([])
  })
})

describe('le nouvel accueil', () => {
  it('remplace le menu de gauche et les tuiles ; sans lui, l\'ancien accueil revient', () => {
    const { un, titre, noms, redessiner } = rendre()
    expect([un('.rig-menu'), un('.rig-plan')]).toEqual([null, null])
    expect(titre()).toBe('101 dossiers attendent')
    expect(noms()).toEqual(['Arrivées', 'DCA', 'Corrections'])
    expect(un('.na-chiffres').textContent).toContain('66 arrivées')
    redessiner(vuePlan({ nouveau: null }))
    expect(un('.rig-na')).toBeNull()
    expect(un('.rig-menu')).not.toBeNull()
  })

  it('une carte montre son groupe a la meme place ; Revenir et Echap ramenent aux familles', () => {
    const { container, un, titre, noms, gestes } = rendre()
    fireEvent.click(container.querySelectorAll('.na-carte')[1]!)
    expect([titre(), noms()]).toEqual(['DCA34 dossiers', ['Régularisations', 'Comptes à déposer']])
    fireEvent.click(un('.na-retour'))
    expect(noms()).toHaveLength(3)
    fireEvent.click(container.querySelectorAll('.na-carte')[1]!)
    fireEvent.keyDown(un('.rig-na'), { key: 'Escape' })
    expect(noms()).toHaveLength(3)
    expect(gestes()).toEqual([])
  })

  it('un type ouvre son ecran ; un morceau de l\'anneau aussi, sans ouvrir la famille', () => {
    const { container, gestes, noms } = rendre()
    const dca = container.querySelectorAll('.na-carte')[1]!, zone = dca.querySelector('.na-zone')!
    fireEvent.pointerOver(zone)
    expect(dca.querySelector('.na-lecture')!.textContent).toBe('22 régularisations')
    fireEvent.pointerOut(zone)
    expect(dca.querySelector('.na-lecture')!.textContent).toBe('')
    fireEvent.click(zone)
    expect(noms()).toHaveLength(3)
    fireEvent.click(dca)
    fireEvent.click(container.querySelectorAll('.na-carte')[1]!)
    expect(gestes()).toEqual([['alerte', 'alerte-59'], ['alerte', 'alerte-36']])
  })

  it('la barre du bas : un bouton montre son groupe et le referme, un ecran s\'ouvre, son etoile le met en favori', () => {
    const { container, bouton, titre, noms, gestes } = rendre()
    fireEvent.click(bouton('DCA'))
    expect([bouton('DCA').getAttribute('aria-pressed'), noms()]).toEqual(['true', ['Comptes annuels', 'Relances comptes annuels']])
    fireEvent.click(container.querySelector('.na-carte')!)
    fireEvent.click(container.querySelector('.na-etoile')!)
    expect(gestes()).toEqual([['ouvrir', 'CODE_COMPTES'], ['favori', 'CODE_COMPTES']])
    fireEvent.click(bouton('DCA'))
    expect(titre()).toBe('101 dossiers attendent')
  })

  it('la comptabilite : un bouton, ses operations, puis leurs ecrans ; Revenir remonte d\'un cran', () => {
    const { container, un, bouton, titre } = rendre()
    fireEvent.click(bouton('Comptabilité'))
    fireEvent.click(container.querySelectorAll('.na-carte')[2]!)
    expect(titre()).toBe('Compta 31 écran')
    expect(bouton('Comptabilité').getAttribute('aria-pressed')).toBe('true')
    fireEvent.click(un('.na-retour'))
    expect(titre()).toBe('Comptabilité8 opérations')
  })

  it('les fleches tournent les pages ; une tache s\'ouvre, une actualite s\'ecrit', () => {
    const { container, un, bouton, titre, noms, gestes } = rendre()
    fireEvent.click(bouton('Mes tâches'))
    expect([titre(), noms().length]).toEqual(['Mes tâches du jourpage 1 sur 2', 8])
    fireEvent.click(un('.na-fleche--droite'))
    fireEvent.click(un('.na-carte'))
    fireEvent.click(bouton('Actualités'))
    expect(container.querySelectorAll('button.na-carte')).toHaveLength(1)
    fireEvent.click(un('button.na-carte'))
    expect(gestes()).toEqual([['tache', 'tache-9'], ['rediger', null]])
  })

  it('theme petale : la carte se retourne, un type s\'ouvre depuis son dos', () => {
    const { container, gestes, noms } = rendre('petale')
    const dca = container.querySelectorAll('.na-carte')[1]!
    expect(dca.querySelector('.na-verso')!.hasAttribute('inert')).toBe(true)
    fireEvent.click(dca.querySelector('.na-recto')!)
    expect(dca.className).toContain('na-carte--au-dos')
    expect([dca.querySelector('.na-recto')!.hasAttribute('inert'), dca.querySelector('.na-verso')!.hasAttribute('inert')]).toEqual([true, false])
    fireEvent.click(dca.querySelector('.na-ligne')!)
    expect(gestes()).toEqual([['alerte', 'alerte-59']])
    fireEvent.click(dca.querySelector('.na-bouton')!)
    expect(noms()).toEqual(['Régularisations', 'Comptes à déposer'])
  })

  it('chaque theme dessine ses six genres de groupes sans nombre perdu', () => {
    for (const theme of ['clair', 'sombre', 'violet', 'orange', 'argile', 'barbie', 'petale', 'rosenoir', 'framboise']) {
      const { container, bouton, unmount } = rendre(theme)
      expect([...container.querySelectorAll('.na-nombre')].map((n) => n.textContent)).toEqual(['66', '34', '1'])
      for (const nom of ['Mes tâches', 'Favoris', 'Équipe', 'Actualités', 'Performance', 'Comptabilité']) {
        fireEvent.click(bouton(nom))
        expect(container.querySelectorAll('.na-carte').length, `${theme}, ${nom}`).toBeGreaterThan(0)
        expect(container.innerHTML, `${theme}, ${nom}`).not.toMatch(/NaN|undefined|Infinity/)
      }
      unmount()
    }
  })

  it('les reglages : le theme, et « Ancien accueil » qui rend l\'ancien ; l\'ancien a le meme interrupteur', () => {
    const ouverte = (nouveau: VuePlanAccueil['nouveau']) => {
      const vue = vuePlan({ nouveau: nouveau ?? null })
      vue.entete.panneauOuvert = true
      vue.entete.panneau = panneauTuiles()
      return vue
    }
    const { un, gestes, redessiner } = rendre('clair', ouverte(nouvelAccueil()))
    fireEvent.change(un('#rig-choix-theme'), { target: { value: 'sombre' } })
    expect(un('.rig-tuiles-panneau').textContent).not.toContain('Activite')
    const bascule = () => [...un('.rig-tuiles-panneau').querySelectorAll<HTMLElement>('.rig-bascule')].find((b) => b.textContent!.includes('Ancien accueil'))!
    expect(bascule().getAttribute('aria-pressed')).toBe('false')
    fireEvent.click(bascule())
    redessiner(ouverte(null))
    expect(bascule().getAttribute('aria-pressed')).toBe('true')
    fireEvent.click(bascule())
    expect(gestes()).toEqual([['theme', 'sombre'], ['ancienAccueil', null], ['ancienAccueil', null]])
  })

  it('les vignettes montrent le thème actif et envoient le code du fond choisi ; les tableaux vivants viennent en tête', () => {
    const themes = ['laque', 'clair', 'sombre', 'violet', 'orange', 'argile', 'barbie', 'petale', 'rosenoir', 'framboise']
    const noms = ['Laque et nacre', 'Clair', 'Sombre', 'Violet pilules', 'Noir et orange', 'Argile et corail', 'Barbie', 'Pétale poudré', 'Rose et noir', 'Nuit framboise']
    const vue = vuePlan({ nouveau: nouvelAccueil() })
    vue.entete.panneauOuvert = true
    vue.entete.panneau = panneauTuiles({ theme: 'violet', themes: [...themes.keys()].slice(1).concat(0).map((i) => ({ code: themes[i]!, libelle: noms[i]! })) })
    const { container, un, gestes } = rendre('violet', vue)
    const boutons = [...container.querySelectorAll<HTMLButtonElement>('.na-themes button')]
    expect(boutons.map(b => b.textContent)).toEqual([...noms.slice(0, 7), 'Pétale', 'Rose et noir', 'Framboise'])
    expect(un('.na-themes button[aria-pressed=true]').textContent).toBe('Violet pilules')
    for (const b of boutons) fireEvent.click(b)
    expect(gestes()).toEqual(themes.map(code => ['theme', code]))
  })

  it('rien n\'attend : la page le dit', () => {
    const { un, titre } = rendre('clair', vuePlan({ nouveau: nouvelAccueil({ familles: [] }) }))
    expect([titre(), un('.na-vide').textContent]).toEqual(['0 dossier attend', 'Rien n\'attend.'])
  })
})
