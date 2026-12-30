import { cleanup, render } from '@testing-library/react'
import { afterEach, expect, it } from 'vitest'
import { ThemeRig } from './ThemeRig'

afterEach(cleanup)

it('une racine sans préférence reprend le thème et ne récupère pas le réglage précédent', () => {
  const { rerender } = render(<ThemeRig theme="porcelaine" panneaux="sombre" icones="encre" />)
  expect(document.documentElement.dataset.rigPanneaux).toBe('sombre')
  expect(document.documentElement.dataset.rigIcones).toBe('encre')
  rerender(<ThemeRig theme="abysses" />)
  expect(document.documentElement.dataset.rigTheme).toBe('abysses')
  expect(document.documentElement.dataset.rigPanneaux).toBe('theme')
  expect(document.documentElement.dataset.rigIcones).toBe('or')
})

it('un fond uni est posé sur la page, et le retirer rend l’image du thème', () => {
  const { dataset, style } = document.documentElement
  const { rerender } = render(<ThemeRig theme="porcelaine" fondUni="#1d4e89" />)
  expect([dataset.rigFondUni, style.getPropertyValue('--rig-fond-uni')]).toEqual(['#1d4e89', '#1d4e89'])
  rerender(<ThemeRig theme="porcelaine" fondUni="" />)
  expect([dataset.rigFondUni, style.getPropertyValue('--rig-fond-uni')]).toEqual([undefined, ''])
})

it('un autre thème laisse le jeu d’icônes essayé à la souris', () => {
  const { rerender } = render(<ThemeRig theme="porcelaine" icones="encre" />)
  document.documentElement.dataset.rigIcones = 'vitrail'
  rerender(<ThemeRig theme="abysses" icones="encre" />)
  expect(document.documentElement.dataset.rigIcones).toBe('vitrail')
})
