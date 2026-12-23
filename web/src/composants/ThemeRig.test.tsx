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

it('un autre thème laisse le jeu d’icônes essayé à la souris', () => {
  const { rerender } = render(<ThemeRig theme="porcelaine" icones="encre" />)
  document.documentElement.dataset.rigIcones = 'vitrail'
  rerender(<ThemeRig theme="abysses" icones="encre" />)
  expect(document.documentElement.dataset.rigIcones).toBe('vitrail')
})
