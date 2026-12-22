// L'HABIT de « Modèles de courriers » (conv-3082) : ce qui a figé l'écran une fois, et ce qui laisserait un style ou une classe orphelins.

import { readFileSync } from 'node:fs'
import { join } from 'node:path'
import { expect, it } from 'vitest'
import { Habit } from './habit'

const feuille = Habit.replace(/\/\*[\s\S]*?\*\//g, ''), lire = (f: string) => readFileSync(join(import.meta.dirname, f), 'utf8').replace(/^\s*(\/\/|\*|\/\*).*$/gm, '')
const code = ['../EcranModelesCourriers.tsx', 'BarreFamilles.tsx', 'Cartes.tsx'].map(lire).join('\n')
const classes = (texte: string) => [...new Set([...texte.matchAll(/(?<![\w-])(rig-mc-[\w-]+)/g)].map((m) => m[1]!))].sort()

it('aucun conteneur de taille autour de la lettre : la page se figeait plusieurs secondes à chaque ouverture', () => {
  expect(feuille).not.toMatch(/container-type|@container|\dcq[wh]/)
})

it('chaque classe écrite a son style, et chaque style sert', () => {
  // « rig-mc-imprime » est posée sur <body> par l'impression ; les noms des animations ne sont pas des classes.
  const animations = [...feuille.matchAll(/@keyframes (rig-mc-\w+)/g)].map((m) => m[1]!)
  const stylees = classes(feuille).filter((c) => !animations.includes(c) || feuille.includes(`.${c}`))
  expect(stylees.filter((c) => !classes(code).includes(c))).toEqual([])
  // Des repères pour les essais et les gestes, sans forme propre.
  expect(classes(code).filter((c) => !stylees.includes(c))).toEqual(['rig-mc-essai', 'rig-mc-versions'])
})
