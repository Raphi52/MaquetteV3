// Le papier des enveloppes (maquette 4 de conv-2693, « papier blanc satine »). jsdom n'a pas de dessin 2D : chaque toile recoit un
// contexte qui note ce qu'on lui fait (couleurs posees, textes ecrits). Le rendu lui-meme se voit par web/outils/planche-enveloppes.mjs.
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'
import { Mesh, MeshStandardMaterial } from 'three'
import { creerEnveloppe, creerMoules, dessinerRecto, lin, type Recto } from './objets'

let notes: unknown[][] = []
beforeEach(() => {
  notes = []
  vi.spyOn(HTMLCanvasElement.prototype, 'getContext').mockImplementation(() => new Proxy({}, {
    get: (_, nom) => nom === 'measureText' ? (t: string) => ({ width: t.length * 12 })
      : nom === 'createLinearGradient' ? () => ({ addColorStop() {} })
      : (...a: unknown[]) => { notes.push([nom, ...a]) },
    set: (_, nom, v) => { notes.push([nom, v]); return true },
  }) as never)
})
afterEach(() => { vi.restoreAllMocks(); vi.useRealTimers() })

const AFFAIRE = { numero: '004151', objet: 'TRANSNORD SA' }
const lettre = (autres: Partial<Recto> = {}): Recto => ({ adresse: ['Me SERRANO Philippe', '12 rue de la Republique'], mode: 'simple', numerique: false, affaire: AFFAIRE, ...autres })
/** Ce que le recto ecrit, et les couleurs qu'il pose ; `polices`, la police de chaque texte ecrit. */
function recto(r: Recto, options?: Parameters<typeof dessinerRecto>[1]) {
  notes = []
  dessinerRecto(r, options)
  let police = ''
  const polices = new Map<unknown, string>()
  for (const n of notes) if (n[0] === 'font') police = String(n[1]); else if (n[0] === 'fillText') polices.set(n[1], police)
  return { textes: notes.filter((n) => n[0] === 'fillText').map((n) => n[1]), couleurs: notes.filter((n) => n[0] === 'fillStyle' || n[0] === 'strokeStyle').map((n) => n[1]), polices }
}
/** La taille, en pixels, d'une police « 800 34px ... ». */
const taille = (police: string | undefined) => Number(/(\d+)px/.exec(police ?? '')?.[1] ?? 0)

describe('Le recto', () => {
  it("par defaut, il ecrit le nom et l'adresse, comme avant", () => {
    expect(recto(lettre()).textes).toEqual(expect.arrayContaining(['Me SERRANO Philippe', '12 rue de la Republique']))
  })

  it("sans l'adresse, il n'ecrit ni le nom ni l'adresse, et le reste ne change pas", () => {
    const avec = recto(lettre()).textes, sans = recto(lettre(), { avecAdresse: false }).textes
    expect(sans).not.toContain('Me SERRANO Philippe')
    expect(sans).not.toContain('12 rue de la Republique')
    expect(sans).toEqual(avec.filter((t) => t !== 'Me SERRANO Philippe' && t !== '12 rue de la Republique'))
  })

  it('une lettre : papier blanc satine, filet gris, empreinte rouge de machine a affranchir datee du jour ; plus de timbre dore', () => {
    vi.useFakeTimers({ now: new Date(2026, 11, 18, 10) })
    const { textes, couleurs } = recto(lettre())
    expect(couleurs[0]).toBe('#fbfaf6')
    expect(couleurs).toEqual(expect.arrayContaining(['rgba(60,60,70,.18)', '#c42a3a']))
    expect(couleurs).not.toContain('#c8892f')
    expect(textes).toEqual(expect.arrayContaining(['LA POSTE', 'LETTRE VERTE', '18.12.26']))
    expect(textes).not.toContain('@')
  })

  it('un courriel : du meme papier, avec le cachet bleu « @ » ; ni verre bleu, ni quadrillage, ni affranchissement', () => {
    const { textes, couleurs } = recto(lettre({ mode: null, numerique: true }))
    expect(couleurs[0]).toBe('#fbfaf6')
    expect(couleurs).toContain('#2c56b8')
    expect(couleurs.filter((c) => typeof c === 'string' && /^rgba\((40,96,190|150,200,255)/.test(c))).toEqual([])
    expect(textes).toEqual(expect.arrayContaining(['@', 'COURRIEL']))
    expect(textes).not.toContain('LA POSTE')
  })

  it("l'empreinte de la maquette sur toute lettre, Simple, LR ou LRAR : « LA POSTE », « 1,39 € » en gros, « LETTRE VERTE », le cachet rond date du jour ; plus de « PORT PAYÉ »", () => {
    // Choix de Raphael (18/12, plan-5f5dda2c lot 8) : la fonction affranchi de t8/habits.js, la meme sur toutes les enveloppes postales.
    vi.useFakeTimers({ now: new Date(2026, 11, 18, 10) })
    const empreintes = (['simple', 'lr', 'lrar'] as const).map((mode) => {
      const { textes, polices } = recto(lettre({ mode }))
      const empreinte = ['LA POSTE', '1,39 €', 'LETTRE VERTE', 'GREFFE', '18.12.26'].filter((t) => textes.includes(t))
      const plusGros = Math.max(...['LA POSTE', 'LETTRE VERTE', 'GREFFE', '18.12.26'].map((t) => taille(polices.get(t))))
      return { mode, empreinte, portPaye: textes.includes('PORT PAYÉ'), prix: taille(polices.get('1,39 €')), plusGrosQueLeReste: taille(polices.get('1,39 €')) > plusGros }
    })
    const attendue = (mode: string) => ({ mode, empreinte: ['LA POSTE', '1,39 €', 'LETTRE VERTE', 'GREFFE', '18.12.26'], portPaye: false, prix: 34, plusGrosQueLeReste: true })
    expect(empreintes).toEqual(['simple', 'lr', 'lrar'].map(attendue))
    // Le courriel garde son cachet « @ », sans empreinte.
    const courriel = recto(lettre({ mode: null, numerique: true })).textes
    expect(['LA POSTE', '1,39 €', 'LETTRE VERTE'].filter((t) => courriel.includes(t))).toEqual([])
  })

  it('la vignette collée dit la recommandation, pour une LR et une LRAR seulement ; l’empreinte ne la redit plus', () => {
    // Comme la maquette (t8/p/4.png) : la vignette porte « LR » ou « LRAR » et son code-barres ; l'empreinte est la meme sur toute lettre.
    const recommandees = (['lr', 'lrar', 'simple'] as const).map((mode) => recto(lettre({ mode })).textes.filter((t) => typeof t === 'string' && /^LR|RECOMMAND/.test(t)))
    expect(recommandees).toEqual([['LR'], ['LRAR'], []])
  })
})

describe("L'enveloppe", () => {
  it('la poche et le rabat en papier blanc, la doublure grise lignee', () => {
    notes = []
    creerMoules()
    const fonds = notes.filter((n) => n[0] === 'fillStyle').map((n) => n[1])
    expect(fonds.filter((c) => c === '#fbfaf6')).toHaveLength(2)
    expect(fonds).toEqual(expect.arrayContaining(['#e7e5e0', 'rgba(60,60,70,.09)']))
    expect(fonds).not.toContain('#1a1c2c')
  })

  it('un courriel est du meme papier et porte la meme cire rouge', () => {
    const moules = creerMoules(), papier = creerEnveloppe(moules, dessinerRecto(lettre()))
    const courriel = creerEnveloppe(moules, dessinerRecto(lettre({ mode: null, numerique: true })))
    const matieres: unknown[] = []
    courriel.groupe.traverse((o) => { if (o instanceof Mesh) matieres.push(o.material) })
    expect(matieres.every((m) => m instanceof MeshStandardMaterial)).toBe(true)
    const { poche, rabat, doublure, doublureRabat } = moules.matieres
    for (const m of [poche, rabat, doublure, doublureRabat]) expect(matieres).toContain(m)
    expect(courriel.cire.material.color.getHex()).toBe(lin('#a3161f').getHex())
    expect(courriel.froide.getHex()).toBe(papier.froide.getHex())
    courriel.groupe.traverse((o) => { if (o instanceof Mesh) expect(o.castShadow).toBe(true) })
  })
})
