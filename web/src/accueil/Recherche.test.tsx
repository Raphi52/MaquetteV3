import { afterEach, describe, expect, it, vi } from 'vitest'
import { act, cleanup, fireEvent, render } from '@testing-library/react'
import { Recherche } from './Recherche'
import { DELAI_NATIONALE } from './RechercheNationale'
import type { FicheNationale, NationalePaletteVue, PaletteVue } from '../plan/types'
import { paletteVue } from '../test/plan'

// LA RECHERCHE DE L'ACCUEIL, SECTION « DANS TOUS LES GREFFES » (pilote plan-d1422f81, lot 3) : la palette
// accrochee a la barre de l'accueil montre les fiches que le serveur trouve dans les greffes visibles,
// n'envoie pas chaque touche, et dit toujours ou elle en est.

afterEach(() => { cleanup(); vi.useRealTimers() })

/** Trois fiches de trois greffes, telles que la route les rend pour « rognart myriame » (la plus exacte d'abord). */
const fiches: FicheNationale[] = [
  { id: 'RECETTE-DIRIGEANT-1', greffe: 'RECETTE', type: 'dirigeant', libelle: 'ROGNARD Myriame', siren: '922091145',
    numero: '2023B01234', ville: 'LYON', correspondance: 'approchant', regroupe: [], detail: [] },
  { id: 'DEV-PARTIE-2', greffe: 'DEV', type: 'partie', libelle: 'ROGNARD Myriam', siren: null, numero: null, ville: null,
    correspondance: 'approchant', regroupe: [], detail: [] },
  { id: 'ST_ETIENNE_QUALIF-ENTREPRISE-3', greffe: 'ST_ETIENNE_QUALIF', type: 'entreprise', libelle: 'ROGNARD SARL',
    siren: '517528204', numero: null, ville: 'SAINT-ETIENNE', correspondance: 'exact', regroupe: [], detail: [] },
]

/** Une fiche du detail d'une societe : sa forme est celle d'une ligne, sans detail. */
function sousFiche(id: string, type: string, libelle: string, numero: string | null, ville: string): FicheNationale {
  return { id, greffe: 'ST_ETIENNE_QUALIF', type, libelle, siren: '809288293', numero, ville, correspondance: 'exact', regroupe: [], detail: [] }
}

/** « servissimmo drome ardeche » telle que la route du lot 5 la rend : une ligne par greffe pour le SIREN
 *  809 288 293, avec ce qu'elle regroupe (le serveur liste ici 3 des 15 fiches de Saint-Etienne), puis
 *  une partie sans SIREN, seule. */
const societes: FicheNationale[] = [
  { id: 'ST_ETIENNE_QUALIF-ENTREPRISE-75329', greffe: 'ST_ETIENNE_QUALIF', type: 'entreprise', libelle: 'SERVISSIMMO Drôme Ardèche',
    siren: '809288293', numero: '2015B01318', ville: 'SAINT-ETIENNE', correspondance: 'exact',
    regroupe: [{ type: 'etablissement', nombre: 4 }, { type: 'partie', nombre: 11 }],
    detail: [sousFiche('ST_ETIENNE_QUALIF-ETABLISSEMENT-211148', 'etablissement', 'SERVISSIMMO Drôme Ardèche', null, 'SAINT-ETIENNE'),
             sousFiche('ST_ETIENNE_QUALIF-PARTIE-1', 'partie', 'La SARL SERVISSIMMO Drôme Ardèche', '2024IP01120', 'LYON'),
             sousFiche('ST_ETIENNE_QUALIF-PARTIE-2', 'partie', 'La SARL SERVISSIMMO Drôme Ardèche', '2024IP01188', 'SAINT-ETIENNE')] },
  { id: 'RECETTE-ENTREPRISE-498648', greffe: 'RECETTE', type: 'entreprise', libelle: 'SERVISSIMMO Drôme Ardèche', siren: '809288293',
    numero: '2020B07437', ville: 'LYON', correspondance: 'exact', regroupe: [{ type: 'etablissement', nombre: 1 }],
    detail: [{ ...sousFiche('RECETTE-ETABLISSEMENT-1078147', 'etablissement', 'SERVISSIMMO Drôme Ardèche', null, 'ROIFFIEUX'), greffe: 'RECETTE' }] },
  { id: 'RECETTE-PARTIE-9', greffe: 'RECETTE', type: 'partie', libelle: 'SERVISSIMMO', siren: null, numero: '2021IP00001', ville: null,
    correspondance: 'début', regroupe: [], detail: [] },
]

const tousLesGreffes = [{ code: 'DEV', coche: true }, { code: 'RECETTE', coche: true }, { code: 'ST_ETIENNE_QUALIF', coche: true }]

function nationale(partiel: Partial<NationalePaletteVue> = {}): NationalePaletteVue {
  const lignes = partiel.fiches ?? fiches
  return {
    titre: 'Dans tous les greffes', etat: 'pret', motif: null, cause: null, greffes: tousLesGreffes, fiches: lignes,
    total: lignes.length, totalEstime: false, suite: false, suiteEnCours: false, motifSuite: null, ...partiel,
  }
}

function rendre(v: Partial<PaletteVue> = {}) {
  const geste = vi.fn<(nom: string, valeur?: unknown) => void>()
  const plan = vi.fn<(nom: string, valeur?: unknown) => void>()
  const palette = paletteVue({ texte: 'rognart myriame', ancree: true, nationale: nationale(), ...v })
  const r = render(<Recherche geste={geste} palette={palette} plan={plan} />)
  const titres = () => [...r.container.querySelectorAll('.rig-palette__groupe > .rig-palette__titre')].map((t) => t.firstChild?.textContent ?? '')
  // La section des greffes : le groupe qui porte le choix des greffes, sa ligne d'etat ou ses fiches.
  const section = () => [...r.container.querySelectorAll('.rig-palette__groupe')]
    .find((g) => g.querySelector('.rig-nationale__greffes, .rig-nationale__etat, .rig-nationale__genre') !== null)
  const lignes = () => [...(section()?.querySelectorAll('.rig-palette__ligne') ?? [])]
  const champ = () => r.container.querySelector<HTMLInputElement>('.rig-recherche--palette .rig-recherche__saisie')!
  const appels = (nom: string) => plan.mock.calls.filter(([n]) => n === nom).map(([, valeur]) => valeur)
  return { ...r, plan, titres, section, lignes, champ, appels }
}

describe('Recherche de l accueil : un clic n ouvre rien', () => {
  // 30/12/2026 (conv-3304) : au clic, une liste haute comme la fenetre cachait l'accueil avant la moindre frappe.
  it('sans texte, la barre seule : ni liste ni bouton ; la première lettre ouvre la liste, l effacer la referme', () => {
    const p = rendre({ texte: '', nationale: null })
    const liste = () => p.container.querySelector('.rig-palette')
    expect(liste()).toBeNull()
    expect(p.container.querySelector('.rig-palette__enpage')).toBeNull()
    expect(document.activeElement).toBe(p.champ())
    // Rien n'est montre : Entree ne joue pas une ligne que l'agent ne voit pas.
    fireEvent.keyDown(p.champ(), { key: 'Enter' })
    fireEvent.keyDown(p.champ(), { key: 'ArrowRight' })
    fireEvent.keyDown(p.champ(), { key: 'm', ctrlKey: true })
    expect(p.plan).not.toHaveBeenCalled()
    fireEvent.keyDown(p.champ(), { key: 'Escape' })
    expect(p.appels('paletteFermer')).toHaveLength(1)

    cleanup()
    const q = rendre({ texte: 'rognart' })
    const boite = () => q.container.querySelector<HTMLElement>('.rig-palette')
    expect(boite()).not.toBeNull()
    // La liste laisse voir l'accueil dessous : jamais plus de 55 % de la fenetre.
    expect(parseInt(boite()!.style.height, 10)).toBeLessThanOrEqual(Math.round(window.innerHeight * 0.55))
    fireEvent.change(q.champ(), { target: { value: '' } })
    expect(boite()).toBeNull()
  })
})

describe('Recherche de l accueil : « Dans tous les greffes »', () => {
  it('une ligne par fiche : son greffe, son type, son libellé, son SIREN et le genre de correspondance, la plus exacte d\'abord', () => {
    const p = rendre()
    expect(p.section()?.querySelector('.rig-palette__titre')?.textContent).toMatch(/^Dans tous les greffes3/)
    const lignes = p.lignes()
    expect(lignes).toHaveLength(3)
    // L'ordre du serveur est garde : la premiere fiche rendue est en tete.
    expect(lignes[0]!.querySelector('.rig-palette__t1')?.textContent).toBe('ROGNARD Myriame')
    expect(lignes[0]!.querySelector('.rig-palette__t2')?.textContent).toBe('Dirigeant · SIREN 922 091 145 · n° 2023B01234 · LYON')
    expect(lignes[0]!.querySelector('.rig-palette__etat')?.textContent).toBe('RECETTE')
    expect(lignes[0]!.querySelector('.rig-nationale__genre')?.textContent).toBe('approchant')
    expect(lignes.map((l) => l.querySelector('.rig-palette__etat')?.textContent)).toEqual(['RECETTE', 'DEV', 'ST_ETIENNE_QUALIF'])
    expect(lignes[1]!.querySelector('.rig-palette__t2')?.textContent).toBe('Partie')
    expect(lignes[2]!.querySelector('.rig-nationale__genre')?.textContent).toBe('exact')
    // Des fiches trouvees : la palette ne dit pas « aucun resultat ».
    expect(p.container.textContent).not.toContain('Aucun résultat')
  })

  it('la frappe ne part pas à chaque touche : une seule recherche quand elle se pose 250 ms, et rien sous deux caractères', () => {
    vi.useFakeTimers()
    const p = rendre({ texte: '', nationale: null })
    const taper = (t: string) => fireEvent.change(p.champ(), { target: { value: t } })

    taper('r')
    act(() => { vi.advanceTimersByTime(DELAI_NATIONALE * 2) })
    expect(p.appels('paletteNationale')).toEqual([])

    for (const t of ['ro', 'rog', 'rogn', 'rogna']) {
      taper(t)
      act(() => { vi.advanceTimersByTime(DELAI_NATIONALE - 50) })
    }
    // Chaque touche part pour la recherche locale ; aucune vers les greffes tant que la frappe court.
    expect(p.appels('paletteTexte')).toEqual(['r', 'ro', 'rog', 'rogn', 'rogna'])
    expect(p.appels('paletteNationale')).toEqual([])

    act(() => { vi.advanceTimersByTime(50) })
    expect(p.appels('paletteNationale')).toEqual(['rogna'])
    // La vue qui revient ne relance rien : seul un nouveau texte le fait.
    act(() => { vi.advanceTimersByTime(DELAI_NATIONALE * 4) })
    expect(p.appels('paletteNationale')).toEqual(['rogna'])

    taper('  rognart  ')
    act(() => { vi.advanceTimersByTime(DELAI_NATIONALE) })
    expect(p.appels('paletteNationale')).toEqual(['rogna', 'rognart'])
  })

  it('index ou serveur injoignable : une ligne qui le dit, jamais une section vide', () => {
    const p = rendre({
      nationale: nationale({
        etat: 'indisponible', fiches: [],
        motif: 'Recherche dans les greffes indisponible : l index ne répond pas',
        cause: 'Recherche nationale indisponible : le moteur de recherche http://127.0.0.1:9200 est injoignable (refus).',
      }),
    })
    const section = p.section()!
    expect(section.querySelector('.rig-palette__titre')?.textContent).toMatch(/^Dans tous les greffes/)
    expect(section.querySelector('.rig-nationale__etat--panne')?.textContent)
      .toContain('Recherche dans les greffes indisponible : l index ne répond pas')
    expect(section.querySelector('.rig-nationale__etat--panne')?.textContent).toContain('127.0.0.1:9200 est injoignable')
    expect(p.lignes()).toHaveLength(0)
    // Pas de compte « 0 » au titre, ni « aucun resultat », ni « verifie l orthographe » : ce n'est pas zero fiche.
    expect(section.querySelector('.rig-palette__titre b')).toBeNull()
    expect(p.container.textContent).not.toContain('Aucun résultat')
    expect(p.container.querySelector('.rig-palette__apercu')?.textContent).toContain('l index ne répond pas')
    expect(p.container.querySelector('.rig-palette__apercu')?.textContent).not.toContain('orthographe')
  })

  it('réponse pas encore arrivée : « recherche en cours », pas « aucun résultat »', () => {
    const p = rendre({ nationale: nationale({ etat: 'attente', fiches: [] }) })
    expect(p.section()?.textContent).toContain('Recherche en cours')
    expect(p.container.textContent).not.toContain('Aucun résultat')
    expect(p.container.querySelector('.rig-palette__apercu')?.textContent).toContain('Recherche en cours dans les greffes')
  })

  it('aucune fiche dans les greffes : la section le dit', () => {
    const p = rendre({ nationale: nationale({ fiches: [] }) })
    expect(p.section()?.textContent).toContain('Aucune fiche dans ces greffes.')
  })

  it('sans serveur, pas de section : la palette reste celle d avant', () => {
    const p = rendre({ nationale: null })
    expect(p.titres().some((t) => t.startsWith('Dans '))).toBe(false)
    expect(p.container.querySelector('.rig-nationale__greffes')).toBeNull()
  })

  it('une ligne par société et par greffe : ce qu elle regroupe en chiffres, son détail à déplier sous la ligne et dans l aperçu', () => {
    const p = rendre({ texte: 'servissimmo drome ardeche', nationale: nationale({ fiches: societes }) })
    // n compte des lignes : trois (deux societes, une fiche seule), pas les 21 fiches regroupees.
    expect(p.section()?.querySelector('.rig-palette__titre')?.textContent).toMatch(/^Dans tous les greffes3/)
    const lignes = p.lignes()
    expect(lignes).toHaveLength(3)
    expect(lignes.map((l) => l.querySelector('.rig-palette__etat')?.textContent)).toEqual(['ST_ETIENNE_QUALIF', 'RECETTE', 'RECETTE'])
    expect(lignes[0]!.querySelector('.rig-palette__t2')?.textContent).toBe('Entreprise · SIREN 809 288 293 · n° 2015B01318 · SAINT-ETIENNE')
    const deplier = (l: Element) => l.querySelector<HTMLButtonElement>('.rig-nationale__deplier')
    expect(deplier(lignes[0]!)?.textContent).toBe('▸ 4 établissements · 11 dossiers')
    expect(deplier(lignes[1]!)?.textContent).toBe('▸ 1 établissement')
    // Une fiche sans SIREN reste seule : rien a deplier.
    expect(deplier(lignes[2]!)).toBeNull()
    expect(p.section()?.querySelector('.rig-nationale__detail')).toBeNull()

    // Deplier : le detail sous la ligne, chaque fiche avec son type, son numero et sa ville ; le reste est dit.
    fireEvent.click(deplier(lignes[0]!)!)
    expect(p.appels('paletteAller')).toEqual([])
    expect(deplier(p.lignes()[0]!)?.getAttribute('aria-expanded')).toBe('true')
    const detail = p.section()!.querySelector('.rig-nationale__detail')!
    const sous = [...detail.querySelectorAll('.rig-nationale__sous-ligne')].map((l) => l.textContent)
    expect(sous).toEqual([
      'ÉtablissementSERVISSIMMO Drôme ArdècheSAINT-ETIENNE',
      'PartieLa SARL SERVISSIMMO Drôme Ardèchen° 2024IP01120 · LYON',
      'PartieLa SARL SERVISSIMMO Drôme Ardèchen° 2024IP01188 · SAINT-ETIENNE',
      '… et 12 autres fiches, non listées',
    ])
    // Un seul detail deplie : celui de la ligne cliquee. Replier le retire.
    expect(p.section()!.querySelectorAll('.rig-nationale__detail')).toHaveLength(1)
    fireEvent.click(deplier(p.lignes()[0]!)!)
    expect(p.section()?.querySelector('.rig-nationale__detail')).toBeNull()

    // L'apercu de la ligne choisie (la premiere) dit ce qu'elle regroupe et en liste le detail.
    const apercu = p.container.querySelector('.rig-palette__apercu')!
    // L'apercu du Verre liquide (conv-2723) : « Apercu » seul en titre, la sorte et le greffe dans sa premiere phrase.
    expect(apercu.textContent).toContain('Société du greffe ST_ETIENNE_QUALIF')
    expect(apercu.textContent).toContain('Regroupe · 4 établissements · 11 dossiers')
    expect(apercu.querySelectorAll('.rig-nationale__sous-ligne')).toHaveLength(4)
  })

  it('un clic sur une ligne ouvre son dossier (son greffe, son numéro, son SIREN, son nom) ; Entrée aussi ; sans numéro, rien à ouvrir', () => {
    const p = rendre()
    // Defaut du 10/12/2026 : chercher « martin » puis cliquer le premier resultat copiait son SIREN, rien ne s'ouvrait.
    fireEvent.click(p.lignes()[0]!)
    expect(p.appels('paletteFiche')).toEqual([{ greffe: 'RECETTE', numero: '2023B01234', siren: '922091145', libelle: 'ROGNARD Myriame', type: 'dirigeant' }])
    expect(p.container.querySelector('.rig-palette__copie')).toBeNull()

    // Entree sur la ligne choisie : le meme geste ; « Ouvrir le dossier » est son premier geste.
    fireEvent.keyDown(p.champ(), { key: 'Enter' })
    expect(p.appels('paletteFiche')).toHaveLength(2)
    fireEvent.keyDown(p.champ(), { key: 'ArrowRight' })
    expect(p.container.querySelector('.rig-palette__liste .rig-palette__t1')?.textContent).toBe('Ouvrir le dossier')

    // Une fiche sans numero (DEV, partie) n'a pas de dossier a ouvrir : son clic copie, comme avant.
    cleanup()
    const q = rendre()
    fireEvent.click(q.lignes()[1]!)
    expect(q.appels('paletteFiche')).toEqual([])
    expect(q.container.querySelector('.rig-palette__copie')?.textContent).toBe('nom copié')
  })

  it('une ligne sans numéro mais avec un SIREN : son clic recentre la recherche sur ce SIREN, comme s il était tapé', () => {
    const p = rendre()
    // ROGNARD SARL (ST_ETIENNE_QUALIF) n'a pas de numero : rien a ouvrir, mais son SIREN mene a ses dossiers.
    fireEvent.click(p.lignes()[2]!)
    expect(p.appels('paletteFiche')).toEqual([])
    expect(p.appels('paletteTexte')).toEqual(['517528204'])
    expect(p.champ().value).toBe('517528204')
    expect(p.container.querySelector('.rig-palette__copie')).toBeNull()
    // Son premier geste le dit.
    cleanup()
    const q = rendre()
    fireEvent.keyDown(q.champ(), { key: 'ArrowDown' })
    fireEvent.keyDown(q.champ(), { key: 'ArrowDown' })
    fireEvent.keyDown(q.champ(), { key: 'ArrowRight' })
    expect(q.container.querySelector('.rig-palette__liste .rig-palette__t1')?.textContent).toBe('Chercher ce SIREN')
  })

  it('une partie ou un dossier judiciaire s ouvre en affaire ; une sous-ligne dépliée ouvre son dossier, ou cherche son SIREN', () => {
    const p = rendre({ texte: 'servissimmo', nationale: nationale({ fiches: societes, total: 3 }) })
    // La partie SERVISSIMMO (n° de role 2021IP00001) : son geste dit « affaire », son type part avec le numero.
    fireEvent.keyDown(p.champ(), { key: 'ArrowDown' })
    fireEvent.keyDown(p.champ(), { key: 'ArrowDown' })
    fireEvent.keyDown(p.champ(), { key: 'ArrowRight' })
    expect(p.container.querySelector('.rig-palette__liste .rig-palette__t1')?.textContent).toBe('Ouvrir l\'affaire')
    fireEvent.keyDown(p.champ(), { key: 'Enter' })
    expect(p.appels('paletteFiche')).toEqual([{ greffe: 'RECETTE', numero: '2021IP00001', siren: null, libelle: 'SERVISSIMMO', type: 'partie' }])

    cleanup()
    const q = rendre({ texte: 'servissimmo', nationale: nationale({ fiches: societes, total: 3 }) })
    fireEvent.click(q.lignes()[0]!.querySelector('.rig-nationale__deplier')!)
    const sous = () => [...q.section()!.querySelectorAll('.rig-nationale__detail .rig-nationale__sous-ligne--clic')]
    // Trois sous-lignes se cliquent (la mention « et 12 autres » non).
    expect(sous()).toHaveLength(3)
    // La partie 2024IP01120 : son affaire, au SIREN de sa societe ; la ligne du dessus n'est pas jouee.
    fireEvent.click(sous()[1]!)
    expect(q.appels('paletteFiche')).toEqual([{ greffe: 'ST_ETIENNE_QUALIF', numero: '2024IP01120', siren: '809288293',
                                                libelle: 'La SARL SERVISSIMMO Drôme Ardèche', type: 'partie' }])
    // L'etablissement sans numero : la recherche se recentre sur le SIREN de la societe.
    fireEvent.click(sous()[0]!)
    expect(q.appels('paletteTexte')).toEqual(['809288293'])
    expect(q.appels('paletteFiche')).toHaveLength(1)
  })

  it('le choix des greffes : depuis « Tous », un clic ne garde que ce greffe ; puis on en ajoute ou en retire', () => {
    const p = rendre()
    const bouton = (nom: string) => [...p.container.querySelectorAll<HTMLButtonElement>('.rig-nationale__greffe')].find((b) => b.textContent === nom)!
    expect([...p.container.querySelectorAll('.rig-nationale__greffe')].map((b) => b.textContent)).toEqual(['Tous', 'DEV', 'RECETTE', 'ST_ETIENNE_QUALIF'])
    expect(bouton('Tous').getAttribute('aria-pressed')).toBe('true')
    fireEvent.click(bouton('RECETTE'))
    expect(p.appels('paletteGreffes')).toEqual([['RECETTE']])
    cleanup()

    // Le C# a retenu RECETTE seul : le titre le dit, et la recherche n'a porte que sur lui.
    const un = rendre({
      nationale: nationale({ titre: 'Dans le greffe RECETTE', fiches: [fiches[0]!],
                             greffes: [{ code: 'DEV', coche: false }, { code: 'RECETTE', coche: true }, { code: 'ST_ETIENNE_QUALIF', coche: false }] }),
    })
    const b = (nom: string) => [...un.container.querySelectorAll<HTMLButtonElement>('.rig-nationale__greffe')].find((x) => x.textContent === nom)!
    expect(un.section()?.querySelector('.rig-palette__titre')?.textContent).toMatch(/^Dans le greffe RECETTE1/)
    expect(b('RECETTE').getAttribute('aria-pressed')).toBe('true')
    expect(b('Tous').getAttribute('aria-pressed')).toBe('false')
    fireEvent.click(b('DEV'))
    fireEvent.click(b('RECETTE'))
    fireEvent.click(b('Tous'))
    // Ajouter DEV ; retirer le dernier coche revient a tous ; « Tous » = tous.
    expect(un.appels('paletteGreffes')).toEqual([['RECETTE', 'DEV'], [], []])
  })

  it('tout montrer : le titre dit le TOTAL des lignes, et le bas de la liste demande la suite quand il approche', () => {
    // Le navigateur dit quand le bas de la liste approche de l'ecran : ici, a la demande du test.
    const observes: { rappel: IntersectionObserverCallback, racine: Element | Document | null | undefined }[] = []
    vi.stubGlobal('IntersectionObserver', class {
      constructor(rappel: IntersectionObserverCallback, options?: IntersectionObserverInit) { observes.push({ rappel, racine: options?.root }) }
      observe() {}
      disconnect() {}
    })
    try {
      const p = rendre({ nationale: nationale({ total: 1234, suite: true }) })
      // 3 lignes chargees sur 1 234 : le titre dit 1 234, pas 3.
      expect(p.section()?.querySelector('.rig-palette__titre b')?.textContent).toBe((1234).toLocaleString('fr-FR'))
      expect(p.lignes()).toHaveLength(3)
      const bas = p.section()!.querySelector('.rig-nationale__suite')!
      expect(bas.textContent).toBe(`Afficher la suite · ${(1231).toLocaleString('fr-FR')} de plus`)
      // Il observe la liste qui defile (pas toute la fenetre) ; son approche demande la suite, une fois.
      expect(observes).toHaveLength(1)
      expect(observes[0]!.racine).toBe(p.container.querySelector('.rig-palette__liste'))
      act(() => { observes[0]!.rappel([{ isIntersecting: true } as IntersectionObserverEntry], {} as IntersectionObserver) })
      expect(p.appels('paletteNationaleSuite')).toHaveLength(1)
      // Le bouton fait la meme chose a la main.
      fireEvent.click(bas.querySelector('button')!)
      expect(p.appels('paletteNationaleSuite')).toHaveLength(2)
      cleanup()

      // Demandee : la ligne le dit, et rien ne repart.
      observes.length = 0
      const enCours = rendre({ nationale: nationale({ total: 1234, suite: true, suiteEnCours: true }) })
      expect(enCours.section()!.querySelector('.rig-nationale__suite')?.textContent).toBe('Chargement des lignes suivantes…')
      expect(observes).toHaveLength(0)
      cleanup()

      // En panne : la raison, « Reessayer », et pas de nouvelle demande toute seule.
      const panne = rendre({ nationale: nationale({ total: 1234, suite: true, motifSuite: 'Recherche dans les greffes indisponible : le serveur ne répond pas' }) })
      const lignePanne = panne.section()!.querySelector('.rig-nationale__suite')!
      expect(lignePanne.textContent).toBe('Recherche dans les greffes indisponible : le serveur ne répond pasRéessayer')
      expect(observes).toHaveLength(0)
      fireEvent.click(lignePanne.querySelector('button')!)
      expect(panne.appels('paletteNationaleSuite')).toHaveLength(1)
      cleanup()

      // Estime, et au bout de ce que le moteur lit : « ≈ », et la phrase qui dit pourquoi il n'y a pas tout.
      const bout = rendre({ nationale: nationale({ total: 935628, totalEstime: true, suite: false }) })
      expect(bout.section()?.querySelector('.rig-palette__titre b')?.textContent).toBe(`≈ ${(935628).toLocaleString('fr-FR')}`)
      expect(bout.section()!.querySelector('.rig-nationale__suite')?.textContent)
        .toBe(`Les 3 premières lignes sur ≈ ${(935628).toLocaleString('fr-FR')} : précise la recherche pour voir les autres.`)
      cleanup()

      // Tout est la : pas de bas.
      expect(rendre().section()!.querySelector('.rig-nationale__suite')).toBeNull()
    } finally {
      vi.unstubAllGlobals()
    }
  })
})
