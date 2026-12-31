import { describe, expect, it } from 'vitest'
import { tarifClair, villePropre } from './inscription'

describe('ce que lit un greffier dans une inscription', () => {
  it.each([
    ['Lettre simple 20g < x < 50g', 'Lettre simple de 20 à 50 g'],
    ['Lettre simple < 20g', 'Lettre simple jusqu’à 20 g'],
    ['Inscription de nantissement 20 800€< x < 41 600 €  avec frais postaux', 'Inscription de nantissement de 20 800 à 41 600 € avec frais postaux'],
    ['Inscription Nantissement > 41600€ avec frais postaux', 'Inscription Nantissement au-delà de 41 600 € avec frais postaux'],
    ['Inscription d\'une location', 'Inscription d\'une location'],
  ])('le tarif « %s » en mots', (lu, dit) => expect(tarifClair(lu)).toBe(dit))
  it.each([['VENISSIEUX .', 'VENISSIEUX'], ['SAINT-ETIENNE', 'SAINT-ETIENNE'], [' L\'ISLE  D\'ABEAU,', 'L\'ISLE D\'ABEAU']])('la ville « %s »', (lue, dite) => expect(villePropre(lue)).toBe(dite))
})
