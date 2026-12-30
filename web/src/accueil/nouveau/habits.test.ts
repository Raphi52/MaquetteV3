// Les couleurs du nouvel accueil, theme par theme : tout ce qui se lit se lit. La liste des themes vient du C# (ThemesRig) :
// un theme ajoute la-bas sans habit ici prendrait celui du clair, ce banc le dit.

import { readFileSync } from 'node:fs'
import { join } from 'node:path'
import { describe, expect, it } from 'vitest'
import { jetons } from './charte'
import { contraste, couleurs, habitDe, lisible, meler, paletteFondUni, palettePanneaux, PALETTES, rvb } from './habits'

const codes = Array.from(readFileSync(join(import.meta.dirname, '../../../../AccueilEtat.cs'), 'utf8')
  .matchAll(/new\("([a-z]+)",\s*"[^"]+",\s*"#[0-9A-Fa-f]{6}"\)/g), (m) => m[1]!)

describe('les habits du nouvel accueil', () => {
  it('chaque theme de ThemesRig a son habit, et aucun habit ne vise un theme disparu', () => {
    expect(codes.length).toBeGreaterThan(4)
    expect(Object.keys(PALETTES).sort()).toEqual([...codes].sort())
  })

  it('Nature morte : la recherche, les widgets et les menus reprennent l’or du liseré', () => {
    const p = PALETTES.bouquet!, c = couleurs(p), j = jetons(p)
    expect(new Set([c.accent, c['accent-texte'], c['accent-fond'], j.focus, j.accent, j.or, j['verbe-ouvrir']]))
      .toEqual(new Set([c['metal-3']]))
  })

  it('Nature morte : quatre couleurs de navigation distinctes de l’or et des alertes', () => {
    const c = couleurs(PALETTES.bouquet!)
    const barre = ['rcs', 'jud', 'surv', 'compta'].map((d) => c[`domaine-${d}-texte`])
    expect(new Set(barre).size).toBe(4)
    for (const teinte of barre) expect([c['metal-3'], c.relancer, c.reprendre, c.traiter]).not.toContain(teinte)
  })

  it.each(Object.keys(PALETTES))('%s : le titre et le nombre se lisent sur n’importe quel fond uni', (theme) => {
    const crans = [0, 51, 102, 119, 153, 204, 255], illisibles: string[] = []
    for (const r of crans) for (const v of crans) for (const b of crans) for (const panneaux of ['theme', 'clair'] as const) {
      const uni = '#' + [r, v, b].map((x) => x.toString(16).padStart(2, '0')).join('')
      const c = couleurs(paletteFondUni(palettePanneaux(PALETTES[theme]!, panneaux), uni))
      if (contraste(c['sur-fond']!, uni) < 4.5 || contraste(c['accent-fond']!, uni) < 4.5) illisibles.push(uni)
    }
    expect(illisibles).toEqual([])
  })

  it.each(Object.keys(PALETTES))('%s : chaque texte se lit sur ce qui le porte', (theme) => {
    const p = PALETTES[theme]!, c = couleurs(p), voile = '#' + p.voile.map((v) => v.toString(16).padStart(2, '0')).join('')
    // Les volets du dock (rig-nouvel-accueil.css) : du verre a 80 % sur ce qu'il y a de plus sombre derriere, voile a 35 %.
    const verre = meler(c.surface!, meler(p.corps[1], voile, .35), .2)
    // Un widget : sa surface, teintee de 7 % d'accent.
    const widget = p.nuit ? c.surface! : meler(c.surface!, c.accent!, .07)
    const couples: [string, string, string, number][] = [
      ['verre des volets', c.texte!, verre, 4.5], ['second des volets', meler(c.second!, c.texte!, .3), verre, 4.5],
      ['texte', c.texte!, c.surface!, 7], ['second', c.second!, c.surface!, 4.5], ['accent', c['accent-texte']!, c.surface!, 4.5],
      ['bouton allume', c['sur-accent']!, c.accent!, 4.5], ['titre sur le fond', c['sur-fond']!, voile, 7],
      ['nombre sur le fond', c['accent-fond']!, voile, 4.5],
      ['texte d\'un widget', c.texte!, widget, 7], ['second d\'un widget', c.second!, widget, 4.5], ['titre d\'un widget', c['accent-texte']!, widget, 4],
      ...['relancer', 'reprendre', 'traiter'].map((e): [string, string, string, number] => [e, c[`${e}-texte`]!, c.surface!, 4.5]),
      ...['rcs', 'jud', 'surv', 'compta'].map((d): [string, string, string, number] => [d, c[`domaine-${d}-texte`]!, c.surface!, 4.5]),
      ...['rcs', 'jud', 'surv', 'compta'].flatMap((d): [string, string, string, number][] => {
        const teinte = c[`domaine-${d}-texte`]!, volet = meler(c.surface!, teinte, .2)
        return [[`titre des volets ${d}`, meler(teinte, c.texte!, .28), verre, 4.5], [`detail ${d}`, c.texte!, volet, 4.5], [`second du detail ${d}`, meler(c.second!, c.texte!, .45), volet, 4.5]]
      }),
    ]
    expect(couples.filter(([, a, b, seuil]) => contraste(a, b) < seuil).map(([nom, a, b]) => `${nom} ${a} sur ${b} : ${contraste(a, b).toFixed(2)}`)).toEqual([])
  })

  // Les panneaux choisis a cote du theme (conv-2845) : chaque theme se lit encore, en panneaux teintes, clairs ou noirs.
  it.each(Object.keys(PALETTES).flatMap((t) => (['theme', 'clair', 'sombre'] as const).map((m): [string, 'theme' | 'clair' | 'sombre'] => [t, m])))('%s en panneaux %s : chaque texte se lit sur le panneau', (theme, matiere) => {
    const p = palettePanneaux(PALETTES[theme]!, matiere), c = couleurs(p)
    expect(Boolean(p.nuit)).toBe(matiere !== 'clair')
    const couples: [string, string, number][] = [
      ['texte', c.texte!, 7], ['second', c.second!, 4.5], ['accent', c['accent-texte']!, 4.5],
      ...['relancer', 'reprendre', 'traiter'].map((e): [string, string, number] => [e, c[`${e}-texte`]!, 4.5]),
      ...['rcs', 'jud', 'surv', 'compta'].map((d): [string, string, number] => [d, c[`domaine-${d}-texte`]!, 4.5]),
    ]
    expect(couples.filter(([, a, seuil]) => contraste(a, c.surface!) < seuil).map(([nom, a]) => `${nom} ${a} sur ${c.surface} : ${contraste(a, c.surface!).toFixed(2)}`)).toEqual([])
    // Le fond du theme ne change pas : le texte pose dessus non plus.
    expect([c['sur-fond'], c.voile]).toEqual([couleurs(PALETTES[theme]!)['sur-fond'], couleurs(PALETTES[theme]!).voile])
  })

  // Demande du 22/12/2026 (conv-3101) : ce que « Sombre » montrait passe dans « Selon le theme », et « Sombre » devient noir.
  it.each(Object.keys(PALETTES))('%s : « selon le theme » est fonce a la teinte du theme, « sombre » est noir', (theme) => {
    const ecart = (c: string) => { const v = rvb(c); return Math.max(...v) - Math.min(...v) }
    const teinte = palettePanneaux(PALETTES[theme]!, 'theme'), noir = palettePanneaux(PALETTES[theme]!, 'sombre')
    expect([noir.surface, ecart(noir.texte), ecart(noir.second)]).toEqual(['#000000', 0, 0])
    expect(noir.accent).toBe(PALETTES[theme]!.accent)
    expect(ecart(teinte.surface)).toBeGreaterThan(0)
    if (PALETTES[theme]!.nuit) expect(teinte).toBe(PALETTES[theme])
  })

  it('« verre » garde les couleurs du theme, de jour comme de nuit ; lui seul allume rig-na--verre', () => {
    expect(habitDe('foret', 'theme').style).toEqual(habitDe('foret').style)
    expect(habitDe('foret', 'verre')).toMatchObject({ verre: true, nuit: true, style: habitDe('foret').style })
    expect(habitDe('clair', 'verre')).toMatchObject({ verre: true, nuit: false })
    expect(habitDe('clair', 'theme')).toMatchObject({ verre: false, nuit: true })
    expect(habitDe('clair', 'sombre')).toMatchObject({ verre: false, nuit: true })
    expect(habitDe('sombre', 'clair').nuit).toBe(false)
  })

  it('un code inconnu prend l\'habit du clair ; le meme theme rend toujours le meme habit', () => {
    expect(habitDe('inconnu').style).toEqual(habitDe('clair').style)
    expect(habitDe('argile')).toBe(habitDe('argile'))
  })

  it('une teinte deja lisible ne bouge pas, une trop pale est poussee jusqu\'au seuil', () => {
    expect(lisible('#101010', '#FFFFFF', '#000000')).toBe('#101010')
    expect(contraste(lisible('#F5B912', '#FFFFFF', '#15171F'), '#FFFFFF')).toBeGreaterThanOrEqual(4.6)
  })
})
