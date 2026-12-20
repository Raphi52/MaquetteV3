import { cleanup, render } from '@testing-library/react'
import { afterEach, expect, it } from 'vitest'
import { ThemeRig } from './ThemeRig'

afterEach(cleanup)

it('une racine sans préférence reprend le thème et ne récupère pas le réglage précédent', () => {
  const { rerender } = render(<ThemeRig theme="porcelaine" panneaux="sombre" />)
  expect(document.documentElement.dataset.rigPanneaux).toBe('sombre')
  rerender(<ThemeRig theme="abysses" />)
  expect(document.documentElement.dataset.rigTheme).toBe('abysses')
  expect(document.documentElement.dataset.rigPanneaux).toBe('theme')
})
