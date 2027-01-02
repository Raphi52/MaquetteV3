// Le dock et ses deux volets : survol, molette, clavier, et ce que chaque clic ouvre. La place des volets et la loupe
// dependent de vraies tailles : elles se verifient dans l'application, pas ici.

import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'
import { act, cleanup, createEvent, fireEvent, render } from '@testing-library/react'
import { Accueil } from '../../composants/Accueil'
import { nouvelAccueil, vuePlan } from '../../test/accueil'
import type { GesteIle, NouvelAccueilVue } from '../types'

beforeEach(() => { vi.useFakeTimers() })
afterEach(() => { cleanup(); vi.useRealTimers() })

function rendre(nouveau: NouvelAccueilVue = nouvelAccueil(), ecranScanners?: string) {
  const geste = vi.fn<(g: GesteIle) => void>(), r = render(<Accueil vue={vuePlan({ nouveau })} geste={geste} theme="clair" {...(ecranScanners ? { ecranScanners } : {})} />), { container } = r
  const un = (s: string) => container.querySelector<HTMLElement>(s)!, tous = (s: string) => [...container.querySelectorAll<HTMLElement>(s)]
  const pastille = (nom: string) => tous('.na-touche').find((b) => b.querySelector(':scope > span')!.textContent === nom)!
  /** jsdom n'a pas de PointerEvent avec une position : un evenement de souris du meme nom en porte une. */
  const bouger = (e: Element, x = 0, y = 0) => act(() => { e.dispatchEvent(new MouseEvent('pointermove', { bubbles: true, clientX: x, clientY: y })) })
  const attendre = (ms: number) => act(() => { vi.advanceTimersByTime(ms) })
  return {
    un, tous, pastille, bouger, attendre,
    gestes: () => geste.mock.calls.map(([g]) => [g.nom, g.valeur]),
    survoler: (nom: string) => { bouger(pastille(nom)); attendre(90) },
    /** Vers le haut : negatif. Rend vrai si la page a retenu le defilement. */
    molette: (deltaY: number) => { const e = createEvent.wheel(un('.na-barre'), { deltaY }); fireEvent(un('.na-barre'), e); return e.defaultPrevented },
    ligne: (nom: string) => tous('.na-ecrans__liste button').find((b) => b.querySelector('span')!.textContent === nom)!,
    visee: () => un('.na-ecran--vise')?.querySelector('span')!.textContent ?? null,
    titre: () => un('h1').textContent,
    texte: (s: string) => un(s).textContent!.replace(/\s/g, ' '),
  }
}

describe('le dock du nouvel accueil', () => {
  it('une pastille par operation, avec ce qui y attend ; rien quand rien n\'attend', () => {
    const { tous, pastille } = rendre()
    // Trois operations, et la boite a outils au bout.
    expect(tous('.na-touche')).toHaveLength(4)
    expect(pastille('DCA').querySelector('i b')!.textContent).toBe('34')
    // Plus de rond ni d'anneau (20/12/2026) : le compteur prend la teinte de l'etat le plus pressant.
    expect(pastille('DCA').querySelector('.na-cerne')).toBeNull()
    expect(pastille('DCA').querySelector('i b')!.className).toMatch(/^na-\w+$/)
    expect(pastille('Audiences').querySelector('i b')).toBeNull()
  })

  // Demande du 22/12/2026 (conv-3082) : une seule icone « boite a outils » mene a Apparence et a l'ecran des scanners.
  describe('la boite a outils, au bout de la barre', () => {
    it('un seul volet, deux choix, sans compteur ni etoile ; chacun fait son geste et le referme', () => {
      const { tous, un, survoler, gestes, texte } = rendre(nouvelAccueil(), 'CODE_SCANNERS')
      expect(tous('.na-touche').map((b) => b.querySelector(':scope > span')!.textContent)).toEqual(['DCA', 'Audiences', 'Comptabilité', 'Boîte à outils'])
      expect(tous('.na-touche').at(-1)!.querySelector('i b')).toBeNull()
      const ouvrir = () => survoler('Boîte à outils'), choix = () => tous('.na-outillage button')
      ouvrir()
      expect(choix().map((b) => [b.querySelector('strong')!.textContent, b.querySelector('small')!.textContent, b.querySelector('img')!.getAttribute('src')])).toEqual([
        ['Apparence', 'Thème, icônes, panneaux, taille des textes et des icônes', 'objets/or/palette.webp'], ['Scanners et imprimantes', 'Choisir son scanner, chercher les appareils', 'objets/or/scanner.webp'],
      ])
      expect([texte('.na-ecrans__titre'), un('.na-volet'), un('.na-etoile')]).toEqual(['Boîte à outils', null, null])
      fireEvent.click(choix()[0]!)
      expect(un('.na-volets')).toBeNull()
      fireEvent.pointerLeave(un('.na-barre'))
      ouvrir()
      fireEvent.click(choix()[1]!)
      expect([gestes(), un('.na-volets')]).toEqual([[['panneauTuiles', null], ['ouvrir', 'CODE_SCANNERS']], null])
    })

    it('au clavier : les fleches visent un choix, Entree sur la pastille le fait', () => {
      const { pastille, gestes, un } = rendre(nouvelAccueil(), 'CODE_SCANNERS')
      fireEvent.keyDown(pastille('Boîte à outils'), { key: 'ArrowUp' })
      fireEvent.keyDown(pastille('Boîte à outils'), { key: 'ArrowUp' })
      expect(un('.na-outillage .na-ecran--vise strong').textContent).toBe('Scanners et imprimantes')
      fireEvent.click(pastille('Boîte à outils'))
      expect(gestes()).toEqual([['ouvrir', 'CODE_SCANNERS']])
    })
  })

  it('un court arret ouvre les deux volets : les ecrans, et ce qui attend dans le premier', () => {
    const { un, tous, pastille, bouger, attendre, visee, texte } = rendre()
    bouger(pastille('DCA'))
    attendre(89)
    expect(un('.na-volets')).toBeNull()
    attendre(1)
    expect(tous('.na-ecrans__liste button').map((b) => b.textContent)).toEqual(['Comptes annuels12', 'Relances comptes annuels22'])
    expect([texte('.na-ecrans__titre'), visee()]).toEqual(['DCA34 en attente', null])
    expect(texte('.na-volet')).toBe('Comptes annuelsLe detail de Comptes annuels☆12 en attenteComptes à déposer12Ouvrir l\'écran')
    expect(pastille('DCA').getAttribute('aria-expanded')).toBe('true')
  })

  it('le temps court depuis l\'entree sur la pastille : une main qui tremble ne le relance pas', () => {
    const { un, pastille, bouger, attendre, survoler, texte } = rendre()
    for (const x of [0, 1, 2]) { bouger(pastille('DCA'), x); attendre(30) }
    expect(texte('.na-ecrans__titre')).toContain('DCA')
    // Partie avant l'ouverture, puis revenue : le temps repart.
    survoler('Audiences')
    bouger(pastille('DCA'), 9)
    fireEvent.pointerLeave(un('.na-barre'))
    attendre(300)
    expect(un('.na-volets')).toBeNull()
    survoler('DCA')
    expect(texte('.na-ecrans__titre')).toContain('DCA')
  })

  it('la molette passe d\'un ecran a l\'autre, en boucle, et un clic sur la pastille ouvre celui qui est vise', () => {
    const { un, survoler, molette, visee, pastille, gestes, titre } = rendre()
    expect(molette(-100)).toBe(false)
    survoler('DCA')
    expect(molette(-100)).toBe(true)
    expect(visee()).toBe('Comptes annuels')
    for (let i = 0; i < 4; i++) molette(-20)
    expect(visee()).toBe('Relances comptes annuels')
    molette(-100)
    expect(visee()).toBe('Comptes annuels')
    molette(100)
    expect([visee(), un('.na-volet strong').textContent]).toEqual(['Relances comptes annuels', 'Relances comptes annuels'])
    fireEvent.click(pastille('DCA'))
    expect([gestes(), titre(), un('.na-volets')]).toEqual([[['ouvrir', 'CODE_RELANCES']], '101 dossiers attendent', null])
  })

  it('sans ecran vise, le clic garde les volets ouverts et la grille en place ; un second les ferme, et ils ne reviennent pas sous la souris immobile', () => {
    const { un, survoler, pastille, bouger, attendre, titre, texte } = rendre()
    survoler('DCA')
    fireEvent.click(pastille('DCA'))
    expect([titre(), un('.na-grille') !== null]).toEqual(['101 dossiers attendent', true])
    fireEvent.pointerLeave(un('.na-barre'))
    attendre(2000)
    bouger(pastille('Audiences'), 9, 0)
    attendre(500)
    expect(texte('.na-ecrans__titre')).toContain('DCA')
    fireEvent.click(pastille('Audiences'))
    expect(texte('.na-ecrans__titre')).toContain('Audiences')
    fireEvent.click(pastille('DCA'))
    fireEvent.click(pastille('DCA'))
    expect(un('.na-volets')).toBeNull()
    bouger(pastille('DCA'), 2, 0)
    attendre(500)
    expect(un('.na-volets')).toBeNull()
    fireEvent.pointerLeave(un('.na-barre'))
    attendre(300)
    survoler('DCA')
    expect(un('.na-volets')).not.toBeNull()
  })

  it('un clic ouvre l\'ecran, ou un type de dossiers', () => {
    const { un, survoler, ligne, bouger, texte, gestes } = rendre()
    survoler('DCA')
    bouger(ligne('Relances comptes annuels'), 0, 9)
    expect(texte('.na-volet')).toContain('22 en attenteRégularisations22')
    fireEvent.click(un('.na-volet__lignes button'))
    survoler('Audiences')
    expect([texte('.na-ecrans__titre'), texte('.na-volet')]).toEqual(['Audiences1 écran', 'Rôle d\'audienceLe detail de Rôle d\'audience☆Rien en attente ici.Ouvrir l\'écran'])
    fireEvent.click(un('.na-volet__ouvrir'))
    survoler('DCA')
    fireEvent.click(ligne('Comptes annuels'))
    expect(gestes()).toEqual([['alerte', 'alerte-59'], ['ouvrir', 'CODE_ROLE'], ['ouvrir', 'CODE_COMPTES']])
    expect(un('.na-volets')).toBeNull()
  })

  it('l\'etoile met l\'ecran en favori, les volets restent ouverts', () => {
    const { un, survoler, molette, gestes } = rendre()
    survoler('DCA')
    expect(un('.na-etoile').getAttribute('aria-pressed')).toBe('false')
    fireEvent.click(un('.na-etoile'))
    molette(-100); molette(-100)
    expect([un('.na-etoile').textContent, un('.na-etoile').className]).toEqual(['★', 'na-etoile na-etoile--allumee'])
    expect([gestes(), un('.na-volets') !== null]).toEqual([[['favori', 'CODE_COMPTES']], true])
  })

  it('la comptabilite : ses operations, et les ecrans de celle qu\'on vise ; cliquer une operation la garde, cliquer un ecran l\'ouvre', () => {
    const { un, tous, survoler, molette, texte, gestes, ligne, visee, attendre } = rendre()
    survoler('Comptabilité')
    expect([tous('.na-ecrans__liste button').length, texte('.na-ecrans__titre')]).toEqual([8, 'Comptabilité8 opérations'])
    molette(-100); molette(-100); molette(-100)
    expect(texte('.na-volet')).toBe('Compta 31 écranÉcran comptable 3')
    fireEvent.click(ligne('Compta 5'))
    fireEvent.pointerLeave(un('.na-barre'))
    attendre(1000)
    expect([visee(), gestes()]).toEqual(['Compta 5', []])
    fireEvent.click(un('.na-volet__lignes button'))
    expect([gestes(), un('.na-volets')]).toEqual([[['ouvrir', 'CODE_C5']], null])
  })

  it('les volets attendent avant de se refermer ; la souris qui monte frole une autre pastille sans l\'ouvrir', () => {
    const { un, survoler, pastille, bouger, attendre, texte } = rendre()
    survoler('DCA')
    bouger(pastille('DCA'), 100, 100)
    bouger(pastille('Audiences'), 104, 80)
    attendre(200)
    expect(texte('.na-ecrans__titre')).toContain('DCA')
    fireEvent.pointerLeave(un('.na-barre'))
    attendre(200)
    fireEvent.pointerEnter(un('.na-barre'))
    attendre(500)
    expect(un('.na-volets')).not.toBeNull()
    fireEvent.pointerLeave(un('.na-barre'))
    attendre(280)
    expect(un('.na-volets')).toBeNull()
  })

  it('le clavier : les fleches ouvrent et visent, Echap ferme les volets', () => {
    const { un, pastille, visee, gestes } = rendre()
    fireEvent.keyDown(pastille('DCA'), { key: 'ArrowUp' })
    expect(visee()).toBe('Comptes annuels')
    fireEvent.keyDown(pastille('DCA'), { key: 'ArrowUp' })
    expect(visee()).toBe('Relances comptes annuels')
    fireEvent.keyDown(pastille('DCA'), { key: 'Escape' })
    expect(un('.na-volets')).toBeNull()
    fireEvent.keyDown(pastille('DCA'), { key: 'ArrowDown' })
    fireEvent.click(pastille('DCA'))
    expect(gestes()).toEqual([['ouvrir', 'CODE_COMPTES']])
  })

  it('au-delà de cinq types, les moins pressants se reunissent et ouvrent l\'ecran', () => {
    const attentes = Array.from({ length: 7 }, (_, i) => ({ id: `alerte-${i}`, nom: `Type ${i}`, nombre: 10 - i, gravite: i ? 1 : 3 }))
    const { tous, survoler, gestes } = rendre(nouvelAccueil({ operations: [{ nom: 'Formalités', domaine: 'rcs', ecrans: [{ code: 'CODE_F', nom: 'Demandes reçues', detail: 'ce qui arrive', favori: false, attentes }] }] }))
    survoler('Formalités')
    expect(tous('.na-volet__lignes button').map((b) => b.textContent)).toEqual(['Type 010', 'Type 19', 'Type 28', 'Type 37', '3 autres types15'])
    fireEvent.click(tous('.na-volet__lignes button')[4]!)
    expect(gestes()).toEqual([['ouvrir', 'CODE_F']])
  })
})

// TRA-019 : la barre du bas grise les ecrans que l'agent n'a pas le droit d'ouvrir (meme source que le menu : menu.interdites).
describe('le dock : les ecrans interdits a l\'agent (TRA-019)', () => {
  const rendreAvec = (interdites: string[]) => {
    const geste = vi.fn<(g: GesteIle) => void>(), vue = vuePlan({ nouveau: nouvelAccueil() })
    const { container } = render(<Accueil vue={{ ...vue, menu: { ...vue.menu, interdites } }} geste={geste} theme="clair" />)
    const pastille = [...container.querySelectorAll<HTMLElement>('.na-touche')].find((b) => b.querySelector(':scope > span')!.textContent === 'DCA')!
    act(() => { pastille.dispatchEvent(new MouseEvent('pointermove', { bubbles: true })) }); act(() => { vi.advanceTimersByTime(90) })
    const ligne = (nom: string) => [...container.querySelectorAll<HTMLButtonElement>('.na-ecrans__liste button')].find((b) => b.querySelector('span')!.textContent === nom)!
    return { ligne, geste, pastille }
  }

  it('TRA-019 CA04 : grise l\'ecran interdit (infobulle = refus de RIG v2), le permis reste ouvrable ; le clic remonte au pont qui refuse', () => {
    const { ligne, geste } = rendreAvec(['CODE_RELANCES'])
    const interdit = ligne('Relances comptes annuels'), permis = ligne('Comptes annuels')
    expect(interdit.getAttribute('aria-disabled')).toBe('true')
    expect(interdit.title).toBe("Vous n'êtes pas autorisé à exécuter le processus 'CODE_RELANCES'.")
    expect(permis.getAttribute('aria-disabled')).toBeNull()
    expect(permis.title).toBe('')
    fireEvent.click(interdit)
    expect(geste.mock.calls.map(([g]) => [g.nom, g.valeur])).toEqual([['ouvrir', 'CODE_RELANCES']])
  })

  it('TRA-019 CA04 : une pastille dont chaque ecran est interdit est grisee entiere ; un seul ecran permis la laisse ouvrable (jumeau)', () => {
    expect(rendreAvec(['CODE_RELANCES', 'CODE_COMPTES']).pastille.classList.contains('na-interdit')).toBe(true)
    cleanup()
    expect(rendreAvec(['CODE_RELANCES']).pastille.classList.contains('na-interdit')).toBe(false)
  })
})
