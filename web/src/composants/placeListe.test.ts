// LE REPERE D'UNE LISTE EN POSITION FIXE (placeListe.ts, 19/12/2026) : sous un panneau flou (backdrop-filter de la portee
// .rig-panneau), la liste des suggestions d'une case des editions depliees se placait aux coordonnees de la fenetre, donc
// decalee de la place du panneau, hors de vue (capture du bureau cache, panneaux « selon le theme »). jsdom ne met rien en
// page : la boite simulee ici suit ses positions dans un repere pose en (300, 200), haut de 700 px, comme sous un panneau.

import { afterEach, describe, expect, it } from 'vitest'
import { act, cleanup, renderHook } from '@testing-library/react'
import { repereFixe, usePlaceListe } from './placeListe'

afterEach(cleanup)

const rect = (left: number, top: number, largeur = 100, hauteur = 40) =>
  ({ left, top, right: left + largeur, bottom: top + hauteur, width: largeur, height: hauteur, x: left, y: top, toJSON: () => ({}) }) as DOMRect

/** Une boite en position fixe dont le repere est un panneau en (x, y), de `haut` px : elle suit ses positions dans ce repere. */
function sousUnPanneau(x = 300, y = 200, haut = 700): HTMLElement {
  const boite = document.createElement('div')
  boite.getBoundingClientRect = () => {
    const s = boite.style
    const sommet = s.top && s.top !== 'auto' ? y + parseFloat(s.top) : y + haut - parseFloat(s.bottom || '0') - 40
    return rect(x + parseFloat(s.left || '0'), sommet)
  }
  return boite
}

describe('placeListe : la liste se place dans le repere reel de sa boite fixe', () => {
  it('sous un panneau flou, le repere est le coin et le bas du panneau ; les positions de la boite lui sont rendues', () => {
    const boite = sousUnPanneau()
    Object.assign(boite.style, { left: '12px', top: '34px', bottom: '' })
    expect(repereFixe(boite)).toEqual({ x: 300, y: 200, bas: 900 })
    expect([boite.style.left, boite.style.top, boite.style.bottom]).toEqual(['12px', '34px', ''])
  })

  it('jumeau : une boite qui ne suit pas ses positions (aucune mise en page) a la fenetre pour repere', () => {
    const boite = document.createElement('div')
    boite.getBoundingClientRect = () => rect(540, 100)
    expect(repereFixe(boite)).toEqual({ x: 0, y: 0, bas: window.innerHeight })
  })

  it('la liste ouverte sous une case du panneau : ses coordonnees sont celles de la case moins le coin du panneau', () => {
    const liste = { current: sousUnPanneau() }
    const cadre = document.createElement('div')
    cadre.getBoundingClientRect = () => rect(350, 230, 200, 30)
    const { result } = renderHook(() => usePlaceListe({ ouverte: true, voulue: 100, cadre: () => cadre, liste }))
    // La case : bas a 260 px de la fenetre ; la liste 4 px dessous, soit 64 px sous le haut du panneau, et 50 px de son bord gauche.
    expect(result.current.place).toMatchObject({ left: 50, top: 64, minWidth: 200 })
    // Sans repere propre (la fenetre), les coordonnees de la case telles quelles : le comportement d'avant.
    const fenetre = { current: document.createElement('div') }
    const { result: avant } = renderHook(() => usePlaceListe({ ouverte: true, voulue: 100, cadre: () => cadre, liste: fenetre }))
    expect(avant.current.place).toMatchObject({ left: 350, top: 264 })
  })

  it('garde les suggestions ouvertes sous le champ quand le réglage Panneaux retire puis remet le flou', async () => {
    const racine = document.documentElement
    const avant = racine.dataset.rigPanneaux
    const boite = sousUnPanneau()
    const cadre = document.createElement('input')
    cadre.getBoundingClientRect = () => rect(350, 230, 200, 30)
    const liste = { current: boite }
    try {
      racine.dataset.rigPanneaux = 'verre'
      const { result } = renderHook(() => usePlaceListe({ ouverte: true, voulue: 100, cadre: () => cadre, liste }))
      expect(result.current.place).toMatchObject({ left: 50, top: 64, minWidth: 200 })
      const sousVerre = boite.getBoundingClientRect
      boite.getBoundingClientRect = () => rect(0, 0)
      await act(async () => { racine.dataset.rigPanneaux = 'clair' })
      expect(result.current.place).toMatchObject({ left: 350, top: 264 })
      // Au retour du flou, les coordonnées de la fenêtre dépassent le dialogue et font apparaître
      // ses barres de défilement. Le champ reprend sa largeur dès que la liste rentre dans le panneau.
      Object.assign(boite.style, { left: '350px', top: '264px' })
      cadre.getBoundingClientRect = () => parseFloat(boite.style.left) > 300 ? rect(346, 226, 196, 30) : rect(350, 230, 200, 30)
      boite.getBoundingClientRect = sousVerre
      await act(async () => { racine.dataset.rigPanneaux = 'verre' })
      expect(result.current.place).toMatchObject({ left: 50, top: 64, minWidth: 200 })
    } finally {
      if (avant === undefined) delete racine.dataset.rigPanneaux
      else racine.dataset.rigPanneaux = avant
    }
  })
})
