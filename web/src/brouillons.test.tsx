import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'
import { act, cleanup, fireEvent, render, screen } from '@testing-library/react'
import { SaisieCourante, SaisieDeLEcran, useBrouillon } from './brouillons'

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
