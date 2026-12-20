import { afterEach, describe, expect, it, vi } from 'vitest'
import { cleanup, render, waitFor } from '@testing-library/react'
import { Accueil } from '../composants/Accueil'
import { nouvelAccueil, vuePlan } from '../test/accueil'
import { REGARD_MS, intervalleFond, regarde, sansCarte } from './fond/scene'

const { creerFond, detruire, animer } = vi.hoisted(() => {
  const detruire = vi.fn(), animer = vi.fn()
  return { detruire, animer, creerFond: vi.fn((..._: unknown[]) => ({ detruire, animer })) }
})
vi.mock('./fond/scene', async (reel) => ({ ...(await reel<typeof import('./fond/scene')>()), creerFond }))

afterEach(() => { cleanup(); vi.unstubAllGlobals(); creerFond.mockClear(); detruire.mockClear(); animer.mockClear() })

const vue = () => vuePlan({ nouveau: nouvelAccueil() })
const toile = (racine: HTMLElement) => racine.querySelector<HTMLCanvasElement>('.rig-fond-theme')
function avecWebGL(sobre = false) {
  vi.stubGlobal('WebGL2RenderingContext', class {})
  vi.stubGlobal('matchMedia', () => ({ matches: sobre }))
}

describe('le fond du theme, derriere l\'accueil', () => {
  it('l\'ancien accueil garde la couleur unie du theme, comme avant', () => {
    avecWebGL()
    const { container } = render(<Accueil vue={vuePlan()} geste={vi.fn()} theme="clair" />)
    expect(toile(container)).toBeNull()
    expect(creerFond).not.toHaveBeenCalled()
  })

  it('sans WebGL, la toile reste cachee : la page garde la couleur du theme', () => {
    const { container } = render(<Accueil vue={vue()} geste={vi.fn()} theme="clair" />)
    expect(toile(container)!.className).toBe('rig-fond-theme ')
    expect(toile(container)!.getAttribute('aria-hidden')).toBe('true')
    expect(creerFond).not.toHaveBeenCalled()
  })

  it('se dessine pour le theme choisi, puis apparait', async () => {
    avecWebGL()
    const { container } = render(<Accueil vue={vue()} geste={vi.fn()} theme="argile" />)
    await waitFor(() => expect(toile(container)!.className).toContain('rig-fond-theme--pret'))
    expect(creerFond).toHaveBeenCalledWith(toile(container), 'argile')
  })

  it('même en mouvements réduits, le fond démarre avec la même animation', async () => {
    avecWebGL(true)
    const { container } = render(<Accueil vue={vue()} geste={vi.fn()} theme="sombre" />)
    await waitFor(() => expect(animer).toHaveBeenLastCalledWith(true))
    expect(creerFond).toHaveBeenCalledWith(toile(container), 'sombre')
  })

  it('changer de theme detruit le fond precedent et en dessine un sur une toile neuve', async () => {
    avecWebGL()
    const { container, rerender } = render(<Accueil vue={vue()} geste={vi.fn()} theme="clair" />)
    await waitFor(() => expect(creerFond).toHaveBeenCalledTimes(1))
    const premiere = toile(container)
    rerender(<Accueil vue={vue()} geste={vi.fn()} theme="framboise" />)
    await waitFor(() => expect(creerFond).toHaveBeenCalledTimes(2))
    expect(detruire).toHaveBeenCalledTimes(1)
    expect(toile(container)).not.toBe(premiere)
    expect(container.querySelectorAll('.rig-fond-theme')).toHaveLength(1)
  })

  it('un ecran ouvert par-dessus cache le fond et arrete le dessin ; le refermer les ramene, sans rien recalculer', async () => {
    avecWebGL()
    const { container, rerender } = render(<Accueil vue={vue()} geste={vi.fn()} theme="clair" />)
    await waitFor(() => expect(animer).toHaveBeenLastCalledWith(true))
    rerender(<Accueil vue={vue()} geste={vi.fn()} theme="clair" couvert />)
    expect(animer).toHaveBeenLastCalledWith(false)
    expect(toile(container)!.className).toBe('rig-fond-theme ')
    rerender(<Accueil vue={vue()} geste={vi.fn()} theme="clair" />)
    expect(animer).toHaveBeenLastCalledWith(true)
    expect(toile(container)!.className).toContain('rig-fond-theme--pret')
    expect(creerFond).toHaveBeenCalledTimes(1)
  })

  // conv-2907 : fenetre de RIG derriere une autre, sa page tenait 42 % d'un coeur a dessiner un fond que personne ne regardait.
  it('le fond ne s\'anime que regardé : fenêtre active, ou souris passée dessus depuis moins de 10 s', () => {
    expect(REGARD_MS).toBe(10_000)
    expect(regarde(true, 50_000, -Infinity)).toBe(true)
    expect(regarde(false, 50_000, -Infinity)).toBe(false)
    expect(regarde(false, 50_000, 45_000)).toBe(true)
    expect(regarde(false, 50_000, 40_000)).toBe(false)
  })

  it('un fond coûteux reste animé dans le même budget de dessin par seconde', () => {
    expect(intervalleFond(5)).toBeCloseTo(1000 / 30)
    expect(intervalleFond(14)).toBeCloseTo(1000 / 30)
    expect(intervalleFond(28)).toBeCloseTo(1000 / 15)
    expect(intervalleFond(70)).toBeCloseTo(1000 / 6)
  })

  it('reconnait un poste sans carte graphique (session RDS)', () => {
    expect(sansCarte('ANGLE (Google, Vulkan 1.3.0 (SwiftShader Device (Subzero)), SwiftShader driver)')).toBe(true)
    expect(sansCarte('ANGLE (Microsoft, Microsoft Basic Render Driver Direct3D11 vs_5_0 ps_5_0, D3D11)')).toBe(true)
    expect(sansCarte('ANGLE (Intel, Intel(R) UHD Graphics 630 Direct3D11 vs_5_0 ps_5_0, D3D11)')).toBe(false)
  })
})
