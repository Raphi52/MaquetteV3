// L'ALLURE DES ECRANS DU REGISTRE ET DU GUICHET (plan-3f307c79, lot 5) : leurs groupes sont des blocs, la feuille chargee, aucun texte sous 13 px.
import { cleanup, render } from '@testing-library/react'
import { afterEach, describe, expect, it } from 'vitest'
import { lireDepot } from '../../test/feuille'
import { petitsTextesDe } from '../../test/textes'
import { MosaiqueDe } from './MosaiqueDe'

afterEach(cleanup)

describe('MosaiqueDe', () => {
  it('un groupe absent ne laisse pas de trou : le petit reste seul prend la ligne ; à deux, ils se la partagent', () => {
    const blocs = (avecSiege: boolean) => {
      const { container, unmount } = render(<MosaiqueDe groupes={[
        { titre: 'La demande', champs: 3, contenu: 'a' }, avecSiege && { titre: 'Le siège', champs: 1, contenu: 'b' }, { titre: 'Pièces', champs: 1, liste: true, compte: 4, contenu: 'c' },
      ]} />)
      const lus = [...container.querySelectorAll('.rig-mosaique > .rig-bloc')].map((b) => [b.getAttribute('aria-label'), b.classList.contains('rig-bloc--large')])
      unmount()
      return lus
    }
    expect(blocs(true)).toEqual([['La demande', false], ['Le siège', false], ['Pièces', true]])
    expect(blocs(false)).toEqual([['La demande', true], ['Pièces', true]])
  })
})

describe('Les feuilles de ces écrans', () => {
  it('rig-registre.css est chargée après les blocs communs', () => {
    const page = lireDepot('wwwroot/index.html')
    expect(page.indexOf('rig-registre.css')).toBeGreaterThan(page.indexOf('rig-blocs.css'))
  })

  it.each([
    ['wwwroot/rig-registre.css', ['.rig-']], ['wwwroot/rig-analyse-dca.css', ['.rig-adca']], ['wwwroot/rig-palette.css', ['.rig-rp']],
    ['wwwroot/rig-ecrans-generes.css', ['.rig-insc__', '.rig-insc ', '.rig-insm__', '.rig-insm ', '.rig-crep']],
  ])('%s : aucun texte sous 13 px', (feuille, selecteurs) => {
    expect(petitsTextesDe(feuille, selecteurs)).toEqual([])
  })
})
