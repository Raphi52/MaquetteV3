import { cleanup, render } from '@testing-library/react'
import { afterEach, expect, it } from 'vitest'
import { lireDepot } from '../test/feuille'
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

// conv-3309, 31/12/2026 : « ça respecte pas la police que j'ai mis en petit ». La jauge ne réglait que l'accueil.
it('la taille des textes choisie est posée sur la page ; à 100 %, rien n’est posé', () => {
  const { dataset, style } = document.documentElement
  const { rerender } = render(<ThemeRig theme="porcelaine" tailleTextes={75} />)
  expect([dataset.rigTextes, style.getPropertyValue('--rig-textes')]).toEqual(['75', '0.75'])
  // Au-delà de 120 %, la fenêtre entière s'agrandit (Pont/PageWeb.cs) : la lettre seule s'arrête là.
  rerender(<ThemeRig theme="porcelaine" tailleTextes={200} />)
  expect([dataset.rigTextes, style.getPropertyValue('--rig-textes')]).toEqual(['200', '1.2'])
  rerender(<ThemeRig theme="porcelaine" tailleTextes={100} />)
  expect([dataset.rigTextes, style.getPropertyValue('--rig-textes')]).toEqual([undefined, ''])
})

it('les textes des écrans, les étapes et leurs blocs suivent cette taille', () => {
  const tailles = lireDepot('wwwroot/rig-tailles.css'), page = lireDepot('wwwroot/index.html'), blocs = lireDepot('wwwroot/rig-blocs.css')
  expect(page.indexOf('rig-tailles.css')).toBeGreaterThan(page.indexOf('rig-listes.css'))
  expect(tailles).toMatch(/--rig-lettre: max\([^;]*var\(--rig-textes\)/)
  for (const jeton of ['--rig-lettre-petite', '--rig-lettre-libelle']) expect(tailles).toMatch(new RegExp(`${jeton}: max\\(12px \\* var\\(--rig-plancher\\), var\\(--rig-lettre\\)`))
  // Le plus petit texte de l'accueil : 13 px, sauf pour qui a choisi plus petit, et jamais sous 11.
  expect(lireDepot('wwwroot/rig-nouvel-accueil.css').match(/--na-mini:[^;]*/g)).toEqual(['--na-mini: 13px'])
  expect(tailles).toContain(':root[data-rig-textes] .na-page { --na-mini: clamp(11px, 13px * var(--na-lettre), 13px); }')
  for (const debut of ['.rig-parcours__gauche .rig-frise__bouton {', '.rig-bloc__tete {', '.rig-bloc__corps {', '.rig-mosaique {'])
    expect(blocs.split(debut)[1]!.split('}')[0], debut).toContain('var(--rig-pas, 1)')
})

it('un autre thème laisse le jeu d’icônes essayé à la souris', () => {
  const { rerender } = render(<ThemeRig theme="porcelaine" icones="encre" />)
  document.documentElement.dataset.rigIcones = 'vitrail'
  rerender(<ThemeRig theme="abysses" icones="encre" />)
  expect(document.documentElement.dataset.rigIcones).toBe('vitrail')
})
