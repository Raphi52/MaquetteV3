import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'
import { act, cleanup, fireEvent, render, screen } from '@testing-library/react'
import { SaisieCourante, SaisieDeLEcran, useBrouillon, useRepere, type OptionsBrouillon } from './brouillons'
import { deranger, ranger } from './saisies'

// Quand une saisie est-elle commencee, quand est-elle finie (src/brouillons.tsx). Les ecrans entiers : composants/SaisieGardee.test.tsx.

const fait = { fait: true, message: '', sansEcrivain: false }
const refuse = { fait: false, message: 'Non.', sansEcrivain: false }

describe('Les champs que l\'agent touche', () => {
  beforeEach(() => { vi.useFakeTimers() })
  afterEach(() => { vi.useRealTimers(); document.body.innerHTML = '' })
  const page = (html: string) => {
    document.body.innerHTML = html
    const saisie = new SaisieDeLEcran()
    const e = (id: string) => document.getElementById(id)!
    const taper = (id: string, value: string) => { (e(id) as HTMLInputElement).value = value; saisie.saisir(e(id)) }
    return { saisie, e, taper }
  }

  it('un champ rempli est une saisie, le meme vide n\'en est plus une ; sorti de la page, il compte encore', () => {
    const { saisie, e, taper } = page('<input id="a">')
    expect(saisie.enCours()).toBe(false)
    taper('a', 'x')
    expect(saisie.enCours()).toBe(true)
    taper('a', ' ')
    expect(saisie.enCours()).toBe(false)
    taper('a', 'x')
    e('a').remove()
    expect(saisie.enCours()).toBe(true)
  })

  it('une recherche, un critere, une forme commune n\'en sont pas ; une zone « À saisir » dans les criteres, si', () => {
    const { saisie, taper } = page(`
      <input id="r" type="search"><div class="rig-criteres"><input id="c"></div><div class="rig-lm-tete"><input id="l"></div>
      <div data-forme="Fiche"><input id="f"></div><div data-hors-saisie><input id="h"></div>
      <div class="rig-criteres"><div class="rig-eg-zone--saisir"><input id="z"></div></div>`)
    for (const id of ['r', 'c', 'l', 'f', 'h']) taper(id, 'x')
    expect(saisie.enCours()).toBe(false)
    taper('z', 'x')
    expect(saisie.enCours()).toBe(true)
  })

  it('une bascule cliquee dans une zone « À saisir » est une saisie, ailleurs non', () => {
    const { saisie, e } = page('<button id="v" class="rig-bascule"></button><div class="rig-eg-zone--saisir"><button id="b" aria-pressed="true"></button></div>')
    saisie.cliquer(e('v'))
    vi.runAllTimers()
    expect(saisie.enCours()).toBe(false)
    saisie.cliquer(e('b'))
    vi.runAllTimers()
    expect(saisie.enCours()).toBe(true)
  })

  it('« Annuler » la finit s\'il ferme les champs ou leur rend leur valeur ; un champ qu\'il laisse reste a finir', () => {
    for (const annuler of [(c: HTMLInputElement) => c.remove(), (c: HTMLInputElement) => { c.value = 'valeur de la base' }]) {
      const { saisie, e, taper } = page('<input id="a"><button id="x">Annuler</button>')
      taper('a', 'x')
      saisie.cliquer(e('x'))
      annuler(e('a') as HTMLInputElement)
      vi.runAllTimers()
      expect(saisie.enCours()).toBe(false)
    }
    const { saisie, e, taper } = page('<input id="a"><button id="x">Annuler</button>')
    taper('a', 'x')
    saisie.cliquer(e('x'))
    vi.runAllTimers()
    expect(saisie.enCours()).toBe(true)
  })

  it('une ecriture faite la finit ; refusee, verifiee ou en demonstration, non', () => {
    const { saisie, taper } = page('<input id="a">')
    taper('a', 'x')
    for (const r of [refuse, { ...refuse, controlesPasses: true }, { ...refuse, sansEcrivain: true }, null, { lignes: [{ nom: 'A' }] }]) saisie.repondue(r)
    expect(saisie.enCours()).toBe(true)
    taper('a', 'xy')
    saisie.repondue(fait)
    expect(saisie.enCours()).toBe(false)
  })

  it('un lot dont une ligne est refusee reste a finir, dans quelque ordre qu\'arrivent les reponses', () => {
    const { saisie, taper } = page('<input id="a">')
    taper('a', 'x')
    saisie.repondue({ lignes: [{ resultat: fait }, { resultat: refuse }] })
    saisie.repondue(fait)
    expect(saisie.enCours()).toBe(true)
    taper('a', 'xy')
    saisie.repondue({ lignes: [{ resultat: fait }] })
    expect(saisie.enCours()).toBe(false)
  })
})

describe('useBrouillon', () => {
  afterEach(cleanup)
  function Champ({ cle, reste = false }: { cle: string; reste?: boolean }) {
    const [texte, poser] = useBrouillon(cle, '', { resteApresEcriture: reste })
    return <input aria-label="texte" value={texte} onChange={(e) => poser(e.target.value)} />
  }
  const champ = () => screen.getByLabelText('texte') as HTMLInputElement

  it('la valeur suit sa cle, et attend le composant demonte ; vide, elle ne tient plus rien', () => {
    const saisie = new SaisieDeLEcran()
    const monter = (cle: string | null) => <SaisieCourante.Provider value={saisie}>{cle && <Champ cle={cle} />}</SaisieCourante.Provider>
    const { rerender } = render(monter('A'))
    fireEvent.change(champ(), { target: { value: 'pour A' } })
    rerender(monter('B'))
    expect(champ().value).toBe('')
    rerender(monter(null))
    rerender(monter('A'))
    expect(champ().value).toBe('pour A')
    expect(saisie.cles()).toEqual(['A'])
    fireEvent.change(champ(), { target: { value: '' } })
    expect(saisie.enCours()).toBe(false)
  })

  it('un champ qui reste apres l\'ecriture est fini tel quel, jusqu\'a la frappe suivante', () => {
    const saisie = new SaisieDeLEcran()
    render(<SaisieCourante.Provider value={saisie}><Champ cle="motif" reste /></SaisieCourante.Provider>)
    fireEvent.change(champ(), { target: { value: 'Pièce illisible' } })
    act(() => saisie.repondue(fait))
    expect([champ().value, saisie.enCours()]).toEqual(['Pièce illisible', false])
    fireEvent.change(champ(), { target: { value: 'Pièce illisible, page 2' } })
    expect(saisie.enCours()).toBe(true)
  })
})

describe('Ce qui est garde d\'une saisie', () => {
  afterEach(cleanup)
  const gardee = (contenu: string) => ({ ecran: 'E', contexte: '', contenu, le: '2026-12-22T14:05:00' })
  /** L'ecran ferme, son contenu garde en base, puis rouvert. */
  const rouverte = (saisie: SaisieDeLEcran) => new SaisieDeLEcran(gardee(saisie.contenu()!))

  it('JSON, Set, Map et Date reviennent tels quels, meme imbriques ou sous une cle « $ »', () => {
    const valeur = { t: 'é', n: 1.5, b: false, r: null, l: [1, undefined], s: new Set([1, 'a']), m: new Map([[{ k: 1 }, new Date(0)]]), o: { $: 'Set', v: 1 } }
    const ecarte = vi.fn()
    expect(deranger(JSON.parse(JSON.stringify(ranger(valeur, ecarte))))).toEqual(valeur)
    expect(ecarte).not.toHaveBeenCalled()
  })

  it('un fichier, un element, une fonction, un objet qui se contient sont ecartes et dits, jamais une erreur', () => {
    const boucle: Record<string, unknown> = { a: 1 }
    boucle.moi = boucle
    const ecarte = vi.fn()
    expect(ranger({ f: new File(['x'], 'scan.pdf'), e: document.body, g: () => 1, l: ['a', new Blob()], boucle }, ecarte)).toEqual({ l: ['a'], boucle: { a: 1 } })
    expect(ecarte).toHaveBeenCalledTimes(5)
    const saisie = new SaisieDeLEcran()
    saisie.poser('piece', { nom: 'KBIS', fichier: new File(['x'], 'scan.pdf') })
    expect(saisie.entiere()).toBe(false)
    expect(rouverte(saisie).lire('piece')).toEqual({ nom: 'KBIS' })
    expect(rouverte(saisie).avis()).toContain('Ce que vous aviez joint n’est pas gardé')
  })

  it('ce qu\'un ecran declare ne jamais garder (un mot de passe) ne sort pas de la page', () => {
    const saisie = new SaisieDeLEcran()
    saisie.poser('compte', { nom: 'A', secret: 'azerty' }, { jamaisGarde: (c) => ({ ...c, secret: '' }) })
    expect(saisie.contenu()).not.toContain('azerty')
    expect(saisie.contenu()).toContain('"nom":"A"')
  })

  it('un repere revient avec la saisie, mais ne la commence pas', () => {
    const saisie = new SaisieDeLEcran()
    saisie.situer('étape', 2)
    expect([saisie.enCours(), saisie.contenu()]).toEqual([false, null])
    saisie.poser('nom', 'SCI')
    expect(rouverte(saisie).repere('étape', 0)).toBe(2)
    expect(rouverte(saisie).avis()).toBe('Votre saisie du 22/12 à 14 h 05 est revenue, elle n’est pas encore enregistrée.')
    const reprise = rouverte(saisie)
    reprise.poser('nom', 'SCI DU PARC')
    expect(reprise.avis()).toContain('du 22/12 à 14 h 05')   // la suite de la frappe ne la rajeunit pas
    saisie.poser('nom', '')
    expect(saisie.contenu()).toBeNull()
  })

  it('un ecran fait main pas encore converti ne depose rien, et sa saisie ne passe pas dans une autre page', () => {
    document.body.innerHTML = '<input id="a" value="x">'
    const saisie = new SaisieDeLEcran()
    saisie.saisir(document.getElementById('a')!)
    expect([saisie.enCours(), saisie.contenu(), saisie.entiere()]).toEqual([true, null, false])
    document.body.innerHTML = ''
    // De meme celui qui emploie deja useBrouillon, mais dont la fiche ouverte ne reviendrait pas.
    const fiche = new SaisieDeLEcran()
    fiche.poser('client 7', { nom: 'X' }, { pasEncoreGarde: true })
    expect([fiche.enCours(), fiche.contenu(), fiche.entiere()]).toEqual([true, null, false])
  })

  it('illisible (format inconnu, JSON coupe) : a vide, dit, et ce qui est garde n\'est pas touche avant que l\'agent recommence', () => {
    for (const contenu of ['{"v":9,"brouillons":{}}', '{"v":1,', '{"v":1,"brouillons":{"a":{"v":{"$":"Neuf"}}}}']) {
      const saisie = new SaisieDeLEcran(gardee(contenu))
      expect([saisie.enCours(), saisie.contenu()]).toEqual([false, undefined])
      expect(saisie.avis()).toBe('Votre saisie du 22/12 à 14 h 05 n’a pas pu être relue : l’écran s’ouvre à vide.')
      saisie.poser('a', 'neuf')
      saisie.poser('a', '')
      expect([saisie.avis(), saisie.contenu()]).toEqual([null, null])
    }
  })

  function Lignes({ options }: { options?: OptionsBrouillon<string[]> }) {
    const [lignes, poser] = useBrouillon<string[]>('lignes', [], options)
    const [etape] = useRepere('étape', 0)
    return <button onClick={() => poser([...lignes, 'neuve'])}>{lignes.join() || 'vide'} {etape}</button>
  }
  const monter = (saisie: SaisieDeLEcran, options?: OptionsBrouillon<string[]>) =>
    render(<SaisieCourante.Provider value={saisie}><Lignes {...(options ? { options } : {})} /></SaisieCourante.Provider>)

  it('une valeur d\'un autre genre que celle de l\'ecran est ecartee : depart, et le dire', () => {
    const saisie = new SaisieDeLEcran(gardee('{"v":1,"brouillons":{"lignes":{"v":{"a":1}}},"reperes":{"étape":"deux"}}'))
    monter(saisie)
    expect(screen.getByRole('button').textContent).toBe('vide 0')
    expect(saisie.avis()).toContain('n’a pas pu être relue')
  })

  it('relu, un brouillon reprend les reglages de son ecran', () => {
    const avant = new SaisieDeLEcran()
    avant.poser('lignes', ['a'])
    const saisie = rouverte(avant)
    monter(saisie, { resteApresEcriture: true })
    act(() => saisie.repondue(fait))
    expect([screen.getByRole('button').textContent, saisie.contenu(), saisie.prendrePresse()]).toEqual(['a 0', null, true])
  })
})
