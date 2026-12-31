import { afterEach, describe, expect, it, vi } from 'vitest'
import { act, cleanup, fireEvent, render } from '@testing-library/react'
import { Accueil } from '../../composants/Accueil'
import { nouvelAccueil, panneauTuiles, vuePlan } from '../../test/accueil'
import type { GesteIle, VuePlanAccueil } from '../types'

afterEach(cleanup)

// La page et ses reglages. Le dock : Dock.test.tsx ; la grille de widgets : Widgets.test.tsx.
function rendre(theme = 'clair', vue: VuePlanAccueil = vuePlan({ nouveau: nouvelAccueil() })) {
  const geste = vi.fn<(g: GesteIle) => void>(), r = render(<Accueil vue={vue} geste={geste} theme={theme} />), { container } = r
  const un = (s: string) => container.querySelector<HTMLElement>(s)!
  return {
    ...r, un, gestes: () => geste.mock.calls.map(([g]) => [g.nom, g.valeur]), titre: () => un('h1').textContent,
    redessiner: (v: VuePlanAccueil) => r.rerender(<Accueil vue={v} geste={geste} theme={theme} />),
  }
}

describe('le nouvel accueil', () => {
  it('un dossier restauré attend le premier retour à l’accueil pour monter la grille et le fond une seule fois', () => {
    const vue = vuePlan({ nouveau: nouvelAccueil() }), geste = vi.fn()
    const accueil = (couvert: boolean) => <Accueil vue={vue} geste={geste} couvert={couvert} />
    const { container, rerender } = render(accueil(true))
    expect(container.querySelector('.na-page, .rig-fond-theme')).toBeNull()
    rerender(accueil(false))
    const grille = container.querySelector('.na-grille'), fond = container.querySelector('.rig-fond-theme')
    expect(grille).not.toBeNull()
    expect(fond).not.toBeNull()
    rerender(accueil(true))
    rerender(accueil(false))
    expect(container.querySelector('.na-grille')).toBe(grille)
    expect(container.querySelector('.rig-fond-theme')).toBe(fond)
  })

  it('couvert par un écran, l’accueil le dit à sa feuille (la peinture passe sous les onglets)', () => {
    const vue = vuePlan({ nouveau: nouvelAccueil() }), geste = vi.fn()
    const { container, rerender } = render(<Accueil vue={vue} geste={geste} couvert />)
    expect(container.querySelector('.rig-na')!.classList.contains('rig-na--couvert')).toBe(true)
    rerender(<Accueil vue={vue} geste={geste} couvert={false} />)
    expect(container.querySelector('.rig-na')!.classList.contains('rig-na--couvert')).toBe(false)
  })

  it('remplace le menu de gauche et les tuiles ; sans lui, l\'ancien accueil revient', () => {
    const { un, titre, redessiner } = rendre()
    expect([un('.rig-menu'), un('.rig-plan')]).toEqual([null, null])
    expect([titre(), un('.na-grille') !== null, un('.na-dock') !== null]).toEqual(['101 dossiers attendent', true, true])
    redessiner(vuePlan({ nouveau: null }))
    expect(un('.rig-na')).toBeNull()
    expect(un('.rig-menu')).not.toBeNull()
  })

  it('le total ouvre tout ce qui attend, famille par famille ; un type ouvre son ecran et referme la liste', () => {
    const { container, un, gestes } = rendre()
    fireEvent.click(un('.na-total'))
    expect([...container.querySelectorAll('.na-attente section')].map((s) => s.textContent)).toEqual(['Arrivées66IMR à numériser66', 'DCA34Régularisations22Comptes à déposer12', 'Corrections1Rejets Kbis1'])
    fireEvent.click(container.querySelectorAll('.na-attente button')[1]!)
    expect([gestes(), un('.na-attente')]).toEqual([[['alerte', 'alerte-59']], null])
    fireEvent.click(un('.na-total'))
    fireEvent.keyDown(un('.na-attente'), { key: 'Escape' })
    expect(un('.na-attente')).toBeNull()
  })

  it('les reglages : la jauge a la place de la liste des themes, et « Ancien accueil » qui rend l\'ancien ; l\'ancien a la liste et le meme interrupteur', () => {
    const ouverte = (nouveau: VuePlanAccueil['nouveau']) => {
      const vue = vuePlan({ nouveau: nouveau ?? null })
      vue.entete.panneauOuvert = true
      vue.entete.panneau = panneauTuiles()
      return vue
    }
    const { un, gestes, redessiner } = rendre('clair', ouverte(nouvelAccueil()))
    expect([un('#rig-choix-theme'), un('.na-taille') !== null]).toEqual([null, true])
    expect(un('.rig-tuiles-panneau').textContent).not.toContain('Activite')
    const bascule = () => [...un('.rig-tuiles-panneau').querySelectorAll<HTMLElement>('.rig-bascule')].find((b) => b.textContent!.includes('Ancien accueil'))!
    expect(bascule().getAttribute('aria-pressed')).toBe('false')
    fireEvent.click(bascule())
    redessiner(ouverte(null))
    expect(bascule().getAttribute('aria-pressed')).toBe('true')
    expect([un('#rig-choix-theme') !== null, un('.na-taille')]).toEqual([true, null])
    fireEvent.click(bascule())
    expect(gestes()).toEqual([['ancienAccueil', null], ['ancienAccueil', null]])
  })

  it('le bouton des reglages s\'appelle « Apparence » et porte une palette de peintre ; il ouvre le panneau du meme nom', () => {
    const vue = vuePlan({ nouveau: nouvelAccueil() }), { un, gestes, redessiner, getByRole } = rendre('clair', vue)
    const bouton = getByRole('button', { name: 'Apparence' })
    expect([bouton.textContent, bouton.getAttribute('aria-expanded'), bouton.querySelector('svg')!.dataset.dessin]).toEqual(['Apparence', 'false', 'palette'])
    fireEvent.click(bouton)
    expect(gestes()).toEqual([['panneauTuiles', null]])
    redessiner(vuePlan({ nouveau: nouvelAccueil(), entete: { ...vue.entete, panneauOuvert: true, panneau: panneauTuiles() } }))
    expect([un('.rig-tuiles-panneau').getAttribute('aria-label'), bouton.getAttribute('aria-expanded')]).toEqual(['Apparence', 'true'])
  })

  it('la jauge de la taille des textes : la page la prend tout de suite, le choix part, et le nombre ramene a 100 %', () => {
    const vue = (tailleTextes: number) => {
      const v = vuePlan({ nouveau: nouvelAccueil({ tailleTextes }) })
      v.entete.panneauOuvert = true
      v.entete.panneau = panneauTuiles()
      return v
    }
    const { container, un, gestes, redessiner } = rendre('clair', vue(100))
    const jauge = un('.na-taille--textes input') as HTMLInputElement, retour = un('.na-taille--textes button') as HTMLButtonElement
    const lettre = () => un('.rig-na').style.getPropertyValue('--na-lettre'), pleines = () => container.querySelectorAll('.na-taille--textes .na-taille__pleine').length
    expect([jauge.min, jauge.max, jauge.step, jauge.value, jauge.getAttribute('aria-valuetext')]).toEqual(['50', '200', '5', '100', '100 %'])
    expect([container.querySelectorAll('.na-taille--textes .na-taille__jauge i').length, pleines(), lettre(), retour.disabled]).toEqual([16, 6, '1', true])
    fireEvent.change(jauge, { target: { value: '75' } })
    expect([lettre(), pleines(), retour.textContent, gestes()]).toEqual(['0.75', 3, '75 %', [['tailleTextes', 75]]])
    // Une vue partie avant le choix ne le defait pas ; celle qui le porte le confirme, et la suivante a la main.
    redessiner(vue(100))
    expect(lettre()).toBe('0.75')
    redessiner(vue(75))
    redessiner(vue(90))
    expect(lettre()).toBe('0.9')
    fireEvent.click(retour)
    expect([lettre(), gestes().at(-1)]).toEqual(['1', ['tailleTextes', 100]])
  })

  it('la jauge de la taille des icones : la sienne, a cote de celle des textes ; elle grossit le dessin des cartes', () => {
    const vue = vuePlan({ nouveau: nouvelAccueil({ tailleTextes: 80 }) })
    vue.entete.panneauOuvert = true
    vue.entete.panneau = panneauTuiles()
    const { un, gestes } = rendre('clair', vue)
    const jauge = un('.na-taille--icones input') as HTMLInputElement, page = (nom: string) => un('.rig-na').style.getPropertyValue(nom)
    const dessin = () => Number(un('.na-w').style.getPropertyValue('--na-dessin')), avant = dessin()
    expect([jauge.min, jauge.max, jauge.value, page('--na-icones')]).toEqual(['50', '200', '100', '1'])
    fireEvent.change(jauge, { target: { value: '120' } })
    expect([page('--na-icones'), page('--na-lettre'), gestes()]).toEqual(['1.2', '0.8', [['tailleIcones', 120]]])
    expect([dessin(), un('.na-milieu').className]).toEqual([expect.closeTo(avant * 1.2), 'na-milieu'])
    // Tres grandes : les cartes s'allongent, et la grille defile au lieu de les couper.
    fireEvent.change(jauge, { target: { value: '200' } })
    expect(un('.na-milieu').className).toBe('na-milieu na-milieu--ample')
  })

  it('les jeux d\'icones, sept par ligne, se choisissent comme un fond : les survoler ne change rien, un clic garde', async () => {
    const vue = vuePlan({ nouveau: nouvelAccueil({ icones: 'vives' }) })
    vue.entete.panneauOuvert = true
    vue.entete.panneau = panneauTuiles()
    vi.useFakeTimers()
    const { dataset } = document.documentElement
    dataset.rigIcones = 'vives'
    try {
      const { un, gestes } = rendre('clair', vue)
      const boutons = [...un('.na-icones').querySelectorAll('button')], bouton = (nom: string) => boutons.find((b) => b.textContent === nom)!
      expect([boutons.length, bouton('Couleurs vives').getAttribute('aria-pressed')]).toEqual([28, 'true'])
      fireEvent.pointerMove(bouton('Vitrail'))
      fireEvent.pointerEnter(bouton('Vitrail'))
      await act(async () => { await vi.advanceTimersByTimeAsync(1000) })
      expect([dataset.rigIcones, un('.na-icones').className, gestes()]).toEqual(['vives', 'na-icones', []])
      fireEvent.click(bouton('Vitrail'))
      expect(gestes()).toEqual([['icones', 'vitrail']])
    } finally { vi.useRealTimers(); delete dataset.rigIcones }
  })

  it('les panneaux se choisissent a cote du theme : le choix part, il est montre, et le verre habille l\'accueil', () => {
    const vue = (panneaux: 'theme' | 'verre') => {
      const v = vuePlan({ nouveau: nouvelAccueil({ panneaux }) })
      v.entete.panneauOuvert = true
      v.entete.panneau = panneauTuiles({ panneaux })
      return v
    }
    const { un, gestes, redessiner } = rendre('foret', vue('theme'))
    const bouton = (nom: string) => [...un('.na-panneaux').querySelectorAll<HTMLElement>('button')].find((b) => b.textContent === nom)!
    expect(['Selon le thème', 'Clair', 'Sombre', 'Verre'].map((n) => bouton(n).getAttribute('aria-pressed'))).toEqual(['true', 'false', 'false', 'false'])
    expect(un('.rig-na')!.classList.contains('rig-na--verre')).toBe(false)
    fireEvent.click(bouton('Verre'))
    expect(gestes()).toEqual([['panneaux', 'verre']])
    redessiner(vue('verre'))
    expect(bouton('Verre').getAttribute('aria-pressed')).toBe('true')
    expect(un('.rig-na')!.classList.contains('rig-na--verre')).toBe(true)
  })

  it('les vignettes montrent le thème actif et envoient le code du fond choisi ; les tableaux vivants viennent en tête', () => {
    const themes = ['laque', 'clair', 'sombre', 'violet', 'orange', 'argile', 'barbie', 'petale', 'rosenoir', 'framboise']
    const noms = ['Laque et nacre', 'Marbre blanc', 'Soie bleu nuit', 'Encre bleue', 'Prairie', 'Papier découpé', 'Lagon rose', 'Marbre rose', 'Encre rose', 'Soie framboise']
    const vue = vuePlan({ nouveau: nouvelAccueil() })
    vue.entete.panneauOuvert = true
    vue.entete.panneau = panneauTuiles({ theme: 'violet', themes: [...themes.keys()].slice(1).concat(0).map((i) => ({ code: themes[i]!, libelle: noms[i]! })) })
    const { container, un, gestes } = rendre('violet', vue)
    const boutons = [...container.querySelectorAll<HTMLButtonElement>('.na-themes button')]
    expect(boutons.map(b => b.textContent)).toEqual(noms)
    expect(un('.na-themes button[aria-pressed=true]').textContent).toBe('Encre bleue')
    for (const b of boutons) fireEvent.click(b)
    expect(gestes()).toEqual(themes.map(code => ['theme', code]))
  })

  it('le fond uni : la page suit la palette, une seule couleur part, et il remplace l\'image du tableau', () => {
    vi.useFakeTimers()
    try {
      const vue = vuePlan({ nouveau: nouvelAccueil() })
      vue.entete.panneauOuvert = true
      vue.entete.panneau = panneauTuiles({ theme: 'laque', themes: [{ code: 'laque', libelle: 'Laque et nacre' }] })
      const { un, gestes } = rendre('laque', vue)
      expect([!!un('.rig-na--tableau'), !!un('.rig-fond-theme'), !!un('.na-themes [aria-pressed=true]')]).toEqual([true, true, true])
      for (const value of ['#101010', '#1d4e89']) fireEvent.change(un('.na-uni input'), { target: { value } })
      expect(un('.rig-na').style.getPropertyValue('--na-voile')).toBe('29,78,137')
      expect([!!un('.rig-na--tableau'), !!un('.rig-fond-theme'), !!un('.na-themes [aria-pressed=true]'), !!un('.na-uni--choisi')]).toEqual([false, false, false, true])
      expect(gestes()).toEqual([])
      vi.advanceTimersByTime(300)
      expect(gestes()).toEqual([['fondUni', '#1d4e89']])
    } finally { vi.useRealTimers() }
  })

  it('rien n\'attend : la page le dit, et le total n\'ouvre rien', () => {
    const { un, titre } = rendre('clair', vuePlan({ nouveau: nouvelAccueil({ familles: [] }) }))
    expect([titre(), un('.na-total')]).toEqual(['0 dossier attend', null])
  })

  it('les comptes pas encore lus, ou en panne : la note a la place du total, jamais un zero ni un exemple', () => {
    const comptes = { connus: false, note: 'Dossiers en attente non comptés', detail: 'La base du greffe 3801 ne répond pas.' }
    const { un, titre, redessiner } = rendre('clair', vuePlan({ comptes, nouveau: nouvelAccueil({ familles: [] }) }))
    expect([titre(), un('.na-total'), un('h1 small').title]).toEqual(['Dossiers en attente non comptés', null, 'La base du greffe 3801 ne répond pas.'])
    redessiner(vuePlan({ comptes, nouveau: null }))
    expect(un('.rig-plan > .rig-vide').textContent).toBe('Dossiers en attente non comptés')
  })

  it('des comptes d\'il y a un moment, ou a qui il en manque un : le total reste, et la note le dit a cote', () => {
    const { un } = rendre('clair', vuePlan({ comptes: { connus: true, note: 'comptés à 14 h 02', detail: 'Le serveur de RIG ne répond pas.' }, nouveau: nouvelAccueil() }))
    expect([un('.na-total').textContent, un('h1 small').textContent]).toEqual(['101 dossiers attendent', 'comptés à 14 h 02'])
  })
})
