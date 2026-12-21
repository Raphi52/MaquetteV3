// La grille de widgets dans la page : ce que chacun montre, les gestes au clavier et les menus, ce qui part au C#. Le glisser
// depend de vraies tailles : outils/gestes-grille.json le joue a la vraie souris (npm run fonds -- --gestes), et
// grille.test.ts joue tous les rangements possibles.

import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'
import { act, cleanup, fireEvent, render } from '@testing-library/react'
import { Accueil } from '../../composants/Accueil'
import { ligneWidget, nouvelAccueil, vuePlan, widgets } from '../../test/accueil'
import type { GesteIle, ListeWidgetVue, NouvelAccueilVue } from '../types'
import { DEPARTS, estValide, type Place } from './grille'
import { permis, WIDGETS } from './contenus'

beforeEach(() => { vi.useFakeTimers({ now: new Date(2026, 11, 17, 11, 20) }) })
afterEach(() => { cleanup(); vi.useRealTimers() })

function rendre(nouveau: NouvelAccueilVue = nouvelAccueil(), couvert = false) {
  const geste = vi.fn<(g: GesteIle) => void>(), r = render(<Accueil vue={vuePlan({ nouveau })} geste={geste} theme="clair" couvert={couvert} />), { container } = r
  const un = (s: string) => container.querySelector<HTMLElement>(s)!, tous = (s: string) => [...container.querySelectorAll<HTMLElement>(s)], w = (id: string) => un(`[data-widget=${id}]`)
  return {
    un, tous, w,
    texte: (id: string) => w(id).querySelector('.na-w__corps')!.textContent!.replace(/\s/g, ' '),
    poses: () => tous('[data-widget]').map((e) => e.dataset.widget!).sort(),
    gestes: () => geste.mock.calls.map(([g]) => [g.nom, g.valeur] as [string, unknown]),
    dernier: () => geste.mock.calls.at(-1)?.[0].valeur as { metier: string, places: Place[] },
    menu: (nom: string) => { fireEvent.click(tous('.na-menu__bouton').find((b) => b.textContent!.startsWith(nom))!); return tous('.na-menu__liste button') },
    redessiner: (n: NouvelAccueilVue) => r.rerender(<Accueil vue={vuePlan({ nouveau: n })} geste={geste} theme="clair" couvert={couvert} />),
  }
}
const avec = (partiel: Parameters<typeof widgets>[0], lectures?: Parameters<typeof widgets>[1]) => nouvelAccueil({ widgets: widgets(partiel, lectures) })
const seul = (id: string, l = 12, h = 6): Place[] => [{ id, x: 0, y: 0, l, h }]
const liste = (partiel: Partial<ListeWidgetVue>): ListeWidgetVue => ({ mode: 'serveur', message: null, ecran: 'CODE_AUDIENCES', total: 0, lignes: [], heures: [], ...partiel })

describe('la grille de widgets', () => {
  it('s\'ouvre sur la grille de depart du metier ; celle que l\'agent a rangee la remplace', () => {
    const { poses, w, redessiner } = rendre()
    expect(poses()).toEqual(DEPARTS.tribunal.map((p) => p.id).sort())
    expect(w('audiences').style.getPropertyValue('--na-pl')).toBe('4')
    redessiner(avec({ grille: [{ id: 'note', x: 0, y: 0, l: 6, h: 6 }, { id: 'taches', x: 6, y: 0, l: 6, h: 6 }] }))
    expect(poses()).toEqual(['note', 'taches'])
    // Abimee (deux widgets au meme endroit) : la grille de depart, jamais un melange.
    redessiner(avec({ grille: [{ id: 'note', x: 0, y: 0, l: 6, h: 6 }, { id: 'taches', x: 5, y: 0, l: 6, h: 6 }] }))
    expect(poses()).toHaveLength(8)
  })

  it('un widget que le profil n\'a pas laisse sa place aux autres et n\'est pas propose', () => {
    const vue = nouvelAccueil({ equipe: null, widgets: widgets({}, { ordonnances: null, audiences: null }) }), { poses, menu, dernier } = rendre(vue)
    expect(poses()).toEqual(['actualites', 'arrivees', 'collegues', 'delais', 'note', 'taches'])
    expect(menu('Ajouter').map((b) => b.textContent)).toEqual(['Performance', 'Mes favoris'])
    fireEvent.click(menu('Ajouter').concat(menu('Ajouter')).find((b) => b.textContent === 'Performance')!)
    expect([dernier().places.some((p) => p.id === 'performance'), estValide(dernier().places)]).toEqual([true, true])
    expect(permis(vue)).not.toContain('equipe')
  })

  it('retirer, ajouter, annuler, repartir d\'un metier : chaque rangement part au C#, sans attendre son retour a l\'ecran', () => {
    const { w, poses, dernier, menu, tous, gestes } = rendre()
    fireEvent.click(w('actualites').querySelector('.na-w__oter')!)
    expect([poses().length, dernier().places.length, dernier().metier]).toEqual([7, 7, 'tribunal'])
    const annuler = () => tous('.na-menu__bouton').find((b) => b.textContent === 'Annuler')
    fireEvent.click(annuler()!)
    expect([poses().length, annuler()]).toEqual([8, undefined])
    // Revenu a la grille de depart : elle ne s'ecrit pas case par case, elle suivra ses evolutions.
    expect(dernier().places).toEqual([])
    fireEvent.click(menu('Grille de départ').find((b) => b.textContent!.startsWith('Comptabilité'))!)
    expect([poses(), dernier()]).toEqual([DEPARTS.comptabilite.map((p) => p.id).sort(), { metier: 'comptabilite', places: [] }])
    expect(gestes().every(([nom]) => nom === 'grille')).toBe(true)
  })

  it('un rangement local tient jusqu\'a ce que la vue du C# le porte, puis suit la vue', () => {
    const { w, poses, dernier, redessiner } = rendre()
    fireEvent.click(w('note').querySelector('.na-w__oter')!)
    redessiner(avec({}))
    expect(poses()).toHaveLength(7)
    redessiner(avec({ grille: dernier().places }))
    expect(poses()).toHaveLength(7)
    redessiner(avec({ metier: 'formalites' }))
    expect(poses()).toEqual(DEPARTS.formalites.map((p) => p.id).sort())
  })

  it('au clavier : Alt et les fleches deplacent, Alt Maj change la taille ; contre le bord, rien ne part', () => {
    const { w, dernier, gestes } = rendre(), titre = w('audiences').querySelector('.na-w__titre')!
    fireEvent.keyDown(titre, { key: 'ArrowLeft', altKey: true })
    fireEvent.keyDown(titre, { key: 'ArrowRight' })
    expect(gestes()).toEqual([])
    fireEvent.keyDown(titre, { key: 'ArrowDown', altKey: true })
    expect(dernier().places.find((p) => p.id === 'audiences')).toMatchObject({ l: 4 })
    expect(estValide(dernier().places)).toBe(true)
    fireEvent.keyDown(titre, { key: 'ArrowRight', altKey: true, shiftKey: true })
    expect(dernier().places.find((p) => p.id === 'audiences')!.l).toBe(5)
  })

  it('onze widgets poses : le menu le dit', () => {
    const { menu, un, w } = rendre()
    for (let i = 0; i < 3; i++) fireEvent.click(menu('Ajouter')[0]!)
    menu('Ajouter')
    expect(un('.na-menu__liste').textContent).toBe('Tous les widgets sont déjà posés.')
    fireEvent.keyDown(un('.na-menu__liste'), { key: 'Escape' })
    expect(un('.na-menu__liste')).toBeNull()
    expect(w('equipe')).not.toBeNull()
  })

  it('chaque carte du catalogue a son propre dessin, dans son rond', () => {
    const { menu, poses, w } = rendre(), ids = Object.keys(WIDGETS)
    for (const id of ids.filter((id) => !poses().includes(id))) {
      fireEvent.click(menu('Ajouter').find((b) => b.textContent === WIDGETS[id]!.nom)!)
    }
    expect(poses()).toEqual(ids.sort())
    const motifs = new Set<string>()
    for (const id of ids) {
      const carte = w(id), dessins = carte.querySelectorAll('.na-w__rond > svg.na-w__dessin')
      expect(dessins, id).toHaveLength(1)
      const dessin = dessins[0]!
      expect(dessin.getAttribute('aria-hidden'), id).toBe('true')
      expect(dessin.querySelector('[tabindex], a'), id).toBeNull()
      const traces = [...dessin.querySelectorAll('path')].map((p) => p.getAttribute('d')).join(' ')
      expect(traces, id).not.toBe('')
      expect(motifs.has(traces), id).toBe(false)
      motifs.add(traces)
    }
  })

  it('le contenu garde sa place à droite du rond, et passe dessous quand la carte est étroite', () => {
    const { w, redessiner } = rendre()
    for (const id of Object.keys(WIDGETS)) {
      for (const [l, h, empile] of [[2, 2, true], [3, 4, true], [4, 2, false], [12, 6, false]] as const) {
        redessiner(avec({ grille: seul(id, l, h) }))
        const lu = (v: string) => Number(w(id).style.getPropertyValue(`--na-${v}`))
        expect(w(id).classList.contains('na-w--empile'), `${id} ${l} × ${h}`).toBe(empile)
        // Empilé, le contenu commence sous la bosse ; à côté, il commence après elle.
        expect(empile ? lu('haut') : lu('gauche'), `${id} ${l} × ${h}`).toBeGreaterThan(2 * lu('rayon') - .82)
      }
    }
  })
})

describe('ce que montre chaque widget', () => {
  it('la gazette laisse l’article lisible et cliquable sur quatre colonnes', () => {
    const { w, gestes, texte } = rendre(avec({ grille: seul('actualites', 4, 2) }))
    const article = w('actualites').querySelector('.na-w__article')
    expect(article).not.toBeNull()
    expect(texte('actualites')).toContain('Alerte fraude')
    fireEvent.click(article!)
    expect(gestes()[0]?.[0]).toBe('rediger')
  })

  it('associe le balancier aux calendriers et le stylo aux actes, sans changer les dates ni leur action', () => {
    const { w, gestes, tous, redessiner } = rendre()
    const feuillets = (id: string) => tous(`[data-widget=${id}] .na-w__ligne > em`)
    expect(w('delais').querySelector('.na-w__rond .na-w__balancier')).not.toBeNull()
    expect(w('ordonnances').querySelector('.na-w__rond .na-w__plume')).not.toBeNull()
    expect(feuillets('delais').map((e) => e.textContent)).toEqual(['+4 j', 'ce soir', '3 j'])
    expect(feuillets('ordonnances').map((e) => e.textContent)).toEqual(['hier', '18 déc.'])
    expect(tous('.na-w__feuillet')).toHaveLength(5)
    for (const [id, motif] of [['delais', 'page'], ['ordonnances', 'pointe']] as const) {
      for (const e of feuillets(id)) expect(e.querySelector(`svg.na-w__feuillet[aria-hidden="true"] .na-w__${motif}`)).not.toBeNull()
      fireEvent.click(feuillets(id)[0]!)
    }
    expect(gestes()).toEqual([['numero', '004151'], ['ouvrir', 'CODE_ORDONNANCES']])
    redessiner(avec({ grille: seul('ordonnances') }, { ordonnances: liste({ total: 2, lignes: [ligneWidget(), ligneWidget({ repere: 'sept. 2027' })] }) }))
    expect(feuillets('ordonnances').map((e) => e.textContent)).toEqual(['sept. 2027'])
    expect(tous('.na-w__feuillet')).toHaveLength(1)
  })

  it('garde les dossiers sur trois colonnes et le compteur seul sur deux', () => {
    const { w, redessiner } = rendre()
    for (const id of ['delais', 'ordonnances']) {
      redessiner(avec({ grille: seul(id, 3, 4) }))
      expect(w(id).querySelector('.na-w__ligne .na-w__feuillet')).not.toBeNull()
      redessiner(avec({ grille: seul(id, 2, 2) }))
      expect(w(id).querySelector('.na-w__gros')).not.toBeNull()
      expect(w(id).querySelector('.na-w__feuillet')).toBeNull()
    }
  })

  it('une ligne ouvre son dossier, un titre son ecran ; sans numero, la ligne ouvre l\'ecran', () => {
    const { w, gestes } = rendre()
    fireEvent.click(w('delais').querySelector('.na-w__ligne')!)
    fireEvent.click(w('delais').querySelector('.na-w__titre')!)
    fireEvent.click(w('ordonnances').querySelector('.na-w__ligne')!)
    fireEvent.click(w('collegues').querySelector('.na-w__ligne')!)
    expect(gestes()).toEqual([['numero', '004151'], ['ouvrir', 'CODE_DEMANDES'], ['ouvrir', 'CODE_ORDONNANCES'], ['numero', '004176']])
  })

  it('une tache sans dossier ouvre son propre ecran (une commande web), sinon celui du widget', () => {
    const sansDossier = liste({ ecran: 'CODE_DEMANDES', total: 2, lignes: [ligneWidget({ id: 'D1', ecran: 'CODE_COMMANDES' }), ligneWidget({ id: 'D2' })] })
    const { w, gestes } = rendre(avec({ grille: seul('taches', 6, 4) }, { taches: sansDossier }))
    w('taches').querySelectorAll('.na-w__texte').forEach((l) => fireEvent.click(l))
    expect(gestes()).toEqual([['ouvrir', 'CODE_COMMANDES'], ['ouvrir', 'CODE_DEMANDES']])
  })

  it('une tache se coche pour la journee, ou s\'ouvre ; cochee, elle ne compte plus', () => {
    const { w, gestes, redessiner } = rendre(avec({ grille: seul('taches') }))
    expect(w('taches').querySelector('header em')!.textContent).toBe('9')
    fireEvent.click(w('taches').querySelector('.na-w__case')!)
    fireEvent.click(w('taches').querySelector('.na-w__texte')!)
    fireEvent.click(w('taches').querySelectorAll('.na-w__texte')[1]!)
    expect(gestes()).toEqual([['cocher', 'D1'], ['numero', '2026B1'], ['ouvrir', 'CODE_DEMANDES']])
    redessiner(avec({ grille: seul('taches'), cochees: ['D1', 'D-partie'] }))
    expect([w('taches').querySelector('header em')!.textContent, w('taches').querySelector('[role=checkbox]')!.getAttribute('aria-checked')]).toEqual(['8', 'true'])
  })

  it('les taches viennent du greffe : plus d\'exemple ; un total plus grand que la liste reste vrai ; rien a faire se dit', () => {
    const un = liste({ ecran: 'CODE_DEMANDES', total: 120, lignes: [ligneWidget({ id: 'D1', nom: 'SARL LANA', detail: 'À relancer : Comptes annuels', repere: '20 j', gravite: 3 })] })
    const { w, texte, redessiner } = rendre(avec({ grille: seul('taches', 6, 4), cochees: ['D1'] }, { taches: un }))
    expect([w('taches').querySelector('header')!.textContent, texte('taches')]).toEqual(['Mes tâches du jour119', 'SARL LANAÀ relancer : Comptes annuels20 j'])
    redessiner(avec({ grille: seul('taches', 6, 4) }, { taches: liste({ ecran: 'CODE_DEMANDES' }) }))
    expect(texte('taches')).toBe('Rien ne t\'attend.')
  })

  it('les audiences : la prochaine dans combien de temps, les passees s\'effacent, sans audience la suivante', () => {
    const jour = [ligneWidget({ nom: 'Procédure collective', repere: '9 h', gravite: 2, heure: 9 }), ligneWidget({ nom: 'Plaidoirie', repere: '14 h', gravite: 2, heure: 14 })]
    const { w, texte, redessiner } = rendre(avec({ grille: seul('audiences', 6, 2) }, { audiences: liste({ total: 2, lignes: jour }) }))
    expect(texte('audiences')).toContain('Plaidoirie dans 2 h 40')
    redessiner(avec({ grille: seul('audiences', 6, 4) }, { audiences: liste({ total: 2, lignes: jour }) }))
    expect(w('audiences').querySelectorAll('.na-w__ligne--passee')).toHaveLength(1)
    redessiner(avec({ grille: seul('audiences', 6, 4) }, { audiences: liste({ lignes: [ligneWidget({ nom: 'Contentieux général', repere: 'demain' })] }) }))
    expect(texte('audiences')).toContain('Aucune aujourd\'hui. Les suivantes :Contentieux général')
    redessiner(avec({ grille: seul('audiences', 6, 4) }, { audiences: liste({}) }))
    expect(texte('audiences')).toBe('Aucune audience à venir.')
  })

  it('pendant la lecture il le dit ; en panne il donne le motif, sans compteur ; la demonstration se dit', () => {
    const { w, texte } = rendre(avec({ grille: [...seul('delais', 6, 2), { id: 'ordonnances', x: 6, y: 0, l: 6, h: 2 }, { id: 'collegues', x: 0, y: 2, l: 6, h: 2 }] }, {
      delais: liste({ mode: 'lecture' }), ordonnances: liste({ mode: 'erreur', message: 'Le serveur de RIG ne répond pas.' }), collegues: liste({ mode: 'demo', total: 1, lignes: [ligneWidget()] }),
    }))
    expect([texte('delais'), texte('ordonnances')]).toEqual(['Lecture…', 'Le serveur de RIG ne répond pas.'])
    expect(w('ordonnances').querySelector('header em')).toBeNull()
    expect([w('collegues').querySelector('header small')!.textContent, w('ordonnances').querySelector('header small')]).toEqual(['exemple', null])
  })

  it.each(Object.keys(WIDGETS))('%s se dessine de 2 × 2 a toute la grille, plein ou vide, sans nombre perdu', (id) => {
    const vide = liste({})
    const vides = nouvelAccueil({ favoris: [], equipe: [], actualites: [], widgets: widgets({}, { taches: vide, delais: vide, audiences: vide, ordonnances: vide, collegues: vide, arrivees: { ...vide, heures: Array<number>(24).fill(0) } }) })
    const { un, redessiner } = rendre()
    for (const base of [nouvelAccueil(), vides]) {
      for (const [l, h] of [[2, 2], [2, 6], [3, 2], [4, 2], [4, 3], [6, 4], [12, 2], [12, 6]] as const) {
        redessiner({ ...base, widgets: { ...base.widgets, grille: seul(id, l, h) } })
        expect(un(`[data-widget=${id}]`).innerHTML, `${l} × ${h}`).not.toMatch(/NaN|undefined|Infinity|null/)
        expect(id === 'note' || un(`[data-widget=${id}] .na-w__corps`).textContent!.length > 0, `${l} × ${h} est muet`).toBe(true)
      }
    }
  })
})

describe('le cadran : le tour du rond compte les dossiers et les trie', () => {
  /** « 3 en retard, 2 bientôt » : ce que dit le rond, dans l'ordre de ses couleurs. */
  const compte = (carte: HTMLElement) => carte.querySelector('.na-w__rond')!.getAttribute('title')!.split('.')[0]
  const arcs = (carte: HTMLElement) => [...carte.querySelectorAll<SVGElement>('.na-w__cadran path')]
  const comptes = (carte: HTMLElement) => [...carte.querySelectorAll('.na-w__comptes > *')].map((e) => e.textContent)
  const taches = liste({ ecran: 'CODE_DEMANDES', total: 7, lignes: [3, 3, 2, 1, 1].map((gravite, i) => ligneWidget({ id: `T${i}`, nom: `TACHE ${i}`, gravite })) })
  const jour = liste({ total: 3, lignes: [ligneWidget({ nom: 'Plaidoirie', gravite: 2, heure: 9 }), ligneWidget({ nom: 'Référés', gravite: 2, heure: 14 }), ligneWidget({ nom: 'Contentieux', repere: 'demain' })] })

  it('chaque état a sa couleur et son nombre, sans jamais compter un dossier de trop', () => {
    const { w, redessiner } = rendre(avec({ grille: seul('taches'), cochees: ['T0'] }, { taches }))
    // Sept tâches, cinq dans la liste, une cochée : les deux qu'elle ne montre pas sont dites à part.
    expect(compte(w('taches'))).toBe('1 en retard, 1 urgente, 2 à faire, 2 de plus')
    expect([arcs(w('taches')).length, comptes(w('taches'))]).toEqual([4, ['1en retard', '1urgente', '2à faire', '2de plus']])
    redessiner(avec({ grille: seul('audiences') }, { audiences: jour }))
    expect(compte(w('audiences'))).toBe('1 bientôt, 1 passée')
    redessiner(avec({ grille: seul('arrivees') }))
    // Les modes sont déjà détaillés dans la carte : rien sous le rond.
    expect([compte(w('arrivees')), comptes(w('arrivees'))]).toEqual(['5 Poste, 2 Edi', []])
    redessiner(avec({ grille: seul('actualites') }))
    expect(compte(w('actualites'))).toBe('1 alerte')
  })

  it('pendant la lecture, en panne ou sans rien à compter, le tour est un filet d\'or', () => {
    const { w } = rendre(avec({ grille: [...seul('delais', 6, 2), { id: 'ordonnances', x: 6, y: 0, l: 6, h: 2 }, { id: 'taches', x: 0, y: 2, l: 6, h: 2 }, { id: 'note', x: 6, y: 2, l: 6, h: 2 }] }, {
      delais: liste({ mode: 'lecture', lignes: [ligneWidget()] }), ordonnances: liste({ mode: 'erreur', lignes: [ligneWidget()] }), taches: liste({}),
    }))
    for (const id of ['delais', 'ordonnances', 'taches', 'note']) expect([arcs(w(id)).length, w(id).querySelector('.na-w__cadran--vide') !== null, w(id).querySelector('button.na-w__rond')], id).toEqual([0, true, null])
  })

  it('le contour suit encore sa carte quand les données arrivent après l\'ouverture', () => {
    const suivis: Element[] = []
    vi.stubGlobal('ResizeObserver', class { observe(e: Element) { suivis.push(e) } unobserve() { /* rien */ } disconnect() { /* rien */ } })
    try {
      const { w, redessiner } = rendre(avec({ grille: seul('taches') }, { taches: liste({ mode: 'lecture' }) }))
      expect(w('taches').querySelector('button.na-w__rond')).toBeNull()
      redessiner(avec({ grille: seul('taches') }, { taches }))
      expect(w('taches').querySelector('button.na-w__rond')).not.toBeNull()
      const siens = suivis.filter((e) => e.matches('.na-w, .na-w *'))
      expect(siens.length).toBeGreaterThan(1)
      expect(suivis.filter((e) => !e.isConnected).map((e) => e.className)).toEqual([])
    } finally { vi.unstubAllGlobals() }
  })

  it('viser une couleur ou son nombre la montre ; un clic la garde, un second la lâche, et rien ne s\'ouvre', () => {
    const { w, gestes } = rendre(avec({ grille: seul('taches') }, { taches })), carte = () => w('taches')
    fireEvent.pointerOver(arcs(carte())[0]!)
    expect([carte().dataset.vise, carte().querySelector('.na-w__choix')!.textContent]).toEqual(['3', '2 en retard'])
    fireEvent.pointerLeave(carte().querySelector('.na-w__rond')!)
    expect([carte().dataset.vise, carte().querySelector('.na-w__choix')]).toEqual([undefined, null])
    const bouton = () => carte().querySelectorAll<HTMLElement>('.na-w__comptes button')[1]!
    fireEvent.click(bouton())
    expect([carte().dataset.vise, bouton().getAttribute('aria-pressed')]).toEqual(['2', 'true'])
    expect([...carte().querySelectorAll('[data-etat]')].map((e) => (e as HTMLElement).dataset.etat)).toEqual(['3', '3', '2', '1', '1'])
    fireEvent.click(bouton())
    expect([carte().dataset.vise, gestes()]).toEqual([undefined, []])
  })

  it('au clavier, le rond passe d\'une couleur à la suivante, puis les remontre toutes', () => {
    const { w } = rendre(avec({ grille: seul('taches') }, { taches })), vues: (string | undefined)[] = []
    for (let i = 0; i < 5; i++) { fireEvent.click(w('taches').querySelector('.na-w__rond')!); vues.push(w('taches').dataset.vise) }
    expect(vues).toEqual(['3', '2', '1', '0', undefined])
  })

  it('une couleur gardée qui n\'a plus de dossier ne cache plus rien', () => {
    const { w, redessiner } = rendre(avec({ grille: seul('taches') }, { taches }))
    fireEvent.click(w('taches').querySelector('.na-w__comptes button')!)
    expect(w('taches').dataset.vise).toBe('3')
    redessiner(avec({ grille: seul('taches'), cochees: ['T0', 'T1'] }, { taches }))
    expect(w('taches').dataset.vise).toBeUndefined()
  })
})

describe('le pense-bete', () => {
  const note = (partiel: Parameters<typeof widgets>[0] = {}) => avec({ grille: seul('note'), ...partiel })
  const avancer = (ms: number) => act(() => { vi.advanceTimersByTime(ms) })

  it('se retient quand on s\'arrete d\'ecrire, une fois ; en quittant le champ, tout de suite', () => {
    const { un, gestes } = rendre(note())
    for (const value of ['R', 'Ra', 'Rap']) { fireEvent.change(un('textarea'), { target: { value } }); avancer(200) }
    expect(gestes()).toEqual([])
    avancer(700)
    expect(gestes()).toEqual([['note', { texte: 'Rap', rappel: '' }]])
    fireEvent.change(un('textarea'), { target: { value: 'Rappeler' } })
    fireEvent.blur(un('textarea'))
    avancer(2000)
    expect(gestes().slice(1)).toEqual([['note', { texte: 'Rappeler', rappel: '' }]])
  })

  it('le rappel se pose a l\'heure pleine, se change, s\'enleve ; une heure deja passee est pour demain', () => {
    const { un, gestes } = rendre(note({ note: 'Me Lefèvre' }))
    fireEvent.click(un('.na-w__rappel'))
    expect(gestes().at(-1)).toEqual(['note', { texte: 'Me Lefèvre', rappel: '2026-12-17T12:00' }])
    fireEvent.change(un('.na-w__rappel input'), { target: { value: '09:30' } })
    expect(gestes().at(-1)![1]).toMatchObject({ rappel: '2026-12-18T09:30' })
    fireEvent.click(un('.na-w__rappel button'))
    expect(gestes().at(-1)![1]).toMatchObject({ rappel: '' })
  })

  it('a l\'heure dite il sonne par-dessus l\'ecran ouvert ; « Dans 10 min » repousse, « C\'est vu » l\'arrete', () => {
    const { gestes } = rendre(note({ note: 'Rappeler Me Lefèvre', rappel: '2026-12-17T11:21' }), true), sonnerie = () => document.querySelector<HTMLElement>('.na-sonnerie')
    expect(sonnerie()).toBeNull()
    avancer(60_000)
    expect(sonnerie()!.textContent).toContain('Pense-bête, 11 h 21Rappeler Me Lefèvre')
    fireEvent.click(sonnerie()!.querySelectorAll('button')[0]!)
    expect([gestes().at(-1), sonnerie()]).toEqual([['note', { texte: 'Rappeler Me Lefèvre', rappel: '2026-12-17T11:31' }], null])
    avancer(10 * 60_000)
    fireEvent.click(sonnerie()!.querySelectorAll('button')[1]!)
    expect([gestes().at(-1)![1], sonnerie()]).toEqual([{ texte: 'Rappeler Me Lefèvre', rappel: '' }, null])
  })
})
