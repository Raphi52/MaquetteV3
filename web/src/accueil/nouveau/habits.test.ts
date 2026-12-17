// Les couleurs des cartes, theme par theme : tout ce qui se lit se lit. La liste des themes vient du C# (ThemesRig) :
// un theme ajoute la-bas sans habit ici prendrait celui du clair, ce banc le dit.

import { readFileSync } from 'node:fs'
import { join } from 'node:path'
import { describe, expect, it } from 'vitest'
import { contraste, couleurs, habitDe, lisible, meler, PALETTES } from './habits'

const codes = Array.from(readFileSync(join(import.meta.dirname, '../../../../AccueilEtat.cs'), 'utf8')
  .matchAll(/new\("([a-z]+)",\s*"[^"]+",\s*"#[0-9A-Fa-f]{6}"\)/g), (m) => m[1]!)

describe('les habits du nouvel accueil', () => {
  it('chaque theme de ThemesRig a ses cartes, et aucun habit ne vise un theme disparu', () => {
    expect(codes.length).toBeGreaterThan(4)
    expect(Object.keys(PALETTES).sort()).toEqual([...codes].sort())
  })

  it('sept matieres, et le theme petale a le billet', () => {
    expect(new Set(Object.values(PALETTES).map((p) => p.matiere)).size).toBe(7)
    expect(Object.keys(PALETTES).filter((t) => PALETTES[t]!.matiere === 'billet')).toEqual(['petale'])
  })

  it.each(Object.keys(PALETTES))('%s : chaque texte se lit sur ce qui le porte', (theme) => {
    const p = PALETTES[theme]!, c = couleurs(p), voile = '#' + p.voile.map((v) => v.toString(16).padStart(2, '0')).join('')
    // Les volets du dock (rig-nouvel-accueil.css) : du verre a 80 % sur les cartes, elles-memes voilees a 35 %.
    const verre = meler(c.surface!, meler(c['creux-2']!, voile, .35), .2)
    const couples: [string, string, string, number][] = [
      ['verre des volets', c.texte!, verre, 4.5], ['second des volets', meler(c.second!, c.texte!, .3), verre, 4.5],
      ['texte', c.texte!, c.surface!, 7], ['second', c.second!, c.surface!, 4.5], ['accent', c['accent-texte']!, c.surface!, 4.5],
      ['bouton allume', c['sur-accent']!, c.accent!, 4.5], ['titre sur le fond', c['sur-fond']!, voile, 7],
      ['alerte sur le fond', c['alerte-fond']!, voile, 4.5], ['nombre sur le fond', c['accent-fond']!, voile, 4.5],
      ...['relancer', 'reprendre', 'traiter'].map((e): [string, string, string, number] => [e, c[`${e}-texte`]!, c.surface!, 4.5]),
      ...['rcs', 'jud', 'surv', 'compta'].map((d): [string, string, string, number] => [d, c[`domaine-${d}-texte`]!, c.surface!, 4.5]),
      ...['rcs', 'jud', 'surv', 'compta'].flatMap((d): [string, string, string, number][] => {
        const teinte = c[`domaine-${d}-texte`]!, volet = meler(c.surface!, teinte, .2)
        return [[`titre des volets ${d}`, meler(teinte, c.texte!, .28), verre, 4.5], [`detail ${d}`, c.texte!, volet, 4.5], [`second du detail ${d}`, meler(c.second!, c.texte!, .45), volet, 4.5]]
      }),
      ['blanc sur la carte gravee', '#FFFFFF', meler(c['creux-1']!, c['creux-2']!, .4), 7],
    ]
    expect(couples.filter(([, a, b, seuil]) => contraste(a, b) < seuil).map(([nom, a, b]) => `${nom} ${a} sur ${b} : ${contraste(a, b).toFixed(2)}`)).toEqual([])
  })

  it('un code inconnu prend l\'habit du clair ; le meme theme rend toujours le meme habit', () => {
    expect(habitDe('inconnu').matiere).toBe(habitDe('clair').matiere)
    expect(habitDe('argile')).toBe(habitDe('argile'))
  })

  it('une teinte deja lisible ne bouge pas, une trop pale est poussee jusqu\'au seuil', () => {
    expect(lisible('#101010', '#FFFFFF', '#000000')).toBe('#101010')
    expect(contraste(lisible('#F5B912', '#FFFFFF', '#15171F'), '#FFFFFF')).toBeGreaterThanOrEqual(4.6)
  })
})
