// LA MOSAÏQUE D'UNE SAISIE (/draft du 29/12/2026, conv-3290, proposition 4) : tout le formulaire a l'ecran, la liste de gauche mene au bloc
// et le surligne, « Prochain champ » et Entree font avancer l'agent. jsdom ne mesure rien : les places des blocs sont posees a la main.
import { act, fireEvent, render, waitFor } from '@testing-library/react'
import { afterEach, describe, expect, it, vi } from 'vitest'
import { EcranGenere } from '../EcranGenere'
import { blocsLarges, famillesDe, tailleDeSection } from '../../composants/blocs'
import { installerFauxPont, retirerFauxPont } from '../../test/faux-pont'
import { petitsTextes, petitsTextesDe } from '../../test/textes'
import type { ChampEcranVue, DescripteurEcranVue, MarcheEcranVue } from '../../plan/types'

const champ = (libelle: string, plus: Partial<ChampEcranVue> = {}): ChampEcranVue => ({ libelle, type: 'Texte', obligatoire: false, options: [], ...plus } as ChampEcranVue)
const section = (titre: string, champs: ChampEcranVue[], obligatoire = false, consigne = ''): MarcheEcranVue => ({ titre, consigne, obligatoire, champs } as MarcheEcranVue)
const longue = 'Une consigne tirée de la fiche RIG v2. '.repeat(12)
const marches = [
  section('Demande reçue', [champ('Nature', { obligatoire: true }), champ('Reçue le', { type: 'Date' })], true, longue),
  section('Dossier RCS', [champ('Numéro de gestion', { obligatoire: true })], true, 'Courte.'),
  section('Dirigeants', ['Nom', 'Prénom', 'Né le', 'À', 'Pays', 'Fonction'].map((l) => champ(l))),
  section('Facturation', [champ('Client')], true),
]
const d = {
  code: 'PROC_TEST', titre: 'Immatriculer', forme: 'Saisie', sujet: 'saisies', recherche: '', criteres: [], valider: 'Valider', rang: 1, etats: [],
  groupes: ['Demandes'], sections: [], colonnes: [], parametres: [], gestes: [], lignes: [], marches,
} as unknown as DescripteurEcranVue

afterEach(() => { retirerFauxPont(); vi.restoreAllMocks() })

async function monter(geste: () => unknown = () => ({ fait: false, message: '', propositions: {} })) {
  const pont = installerFauxPont({ 'EcranGenere.Lignes': () => ({ mode: 'base', message: null, greffe: '3801', lignes: [], exemples: [] }), 'EcranGenere.Geste': geste, 'EcranGenere.Verifier': geste })
  const { container } = render(<EcranGenere descripteur={d} />)
  await waitFor(() => expect(container.querySelector('.rig-mosaique')).not.toBeNull())
  const zone = container.querySelector<HTMLElement>('.rig-parcours__defile')!
  const defiler = vi.fn()
  zone.scrollTo = defiler as typeof zone.scrollTo
  const pas = (titre: string) => [...container.querySelectorAll<HTMLElement>('.rig-frise__pas')].find((p) => p.querySelector('.rig-frise__libelle')!.textContent === titre)!
  return {
    container, zone, defiler, pas, pont,
    bloc: (titre: string) => container.querySelector<HTMLElement>(`section[aria-label="${titre}"]`)!,
    actif: () => [...container.querySelectorAll('.rig-bloc--actif')].map((b) => b.getAttribute('aria-label')),
    courant: () => container.querySelector('.rig-frise__pas--courant .rig-frise__libelle')?.textContent,
    lien: (titre: string) => pas(titre).querySelector('button')!,
    prochain: () => container.querySelector<HTMLButtonElement>('.rig-eg-prochain'),
    saisie: (l: string) => container.querySelector<HTMLInputElement>(`[aria-label="${l}"]`)!,
  }
}

describe('La mosaïque : tout le formulaire se voit', () => {
  it('chaque section est montree, avec ses champs, en un bloc a la teinte de sa famille', async () => {
    const { container, bloc, pas, actif } = await monter()
    expect([...container.querySelectorAll('.rig-bloc')].map((b) => b.getAttribute('aria-label'))).toEqual(marches.map((m) => m.titre))
    for (const l of ['Nature', 'Numéro de gestion', 'Fonction', 'Client']) expect(container.querySelector(`[aria-label="${l}"]`)).not.toBeNull()
    expect(container.querySelector('.rig-bloc[hidden]')).toBeNull()
    for (const [titre, teinte] of [['Demande reçue', 'bleu'], ['Dirigeants', 'violet'], ['Facturation', 'cyan']]) {
      expect(bloc(titre!).classList).toContain(`rig-lm-t-${teinte}`)
      expect(pas(titre!).classList).toContain(`rig-lm-t-${teinte}`)
    }
    expect(actif()).toEqual(['Demande reçue'])
  })

  it('un clic a gauche mene au bloc et le surligne, lui seul ; le dernier aussi', async () => {
    const { lien, defiler, actif, courant, zone } = await monter()
    for (const titre of ['Dirigeants', 'Facturation', 'Dossier RCS']) {
      defiler.mockClear()
      fireEvent.click(lien(titre))
      expect(defiler).toHaveBeenCalledTimes(1)
      expect(actif()).toEqual([titre])
      expect(courant()).toBe(titre)
      // Le defilement que ce clic provoque ne surligne pas les blocs traverses.
      fireEvent.scroll(zone)
      expect(actif()).toEqual([titre])
    }
  })

  it('un clic a gauche palit les autres blocs un instant ; le curseur, jamais', async () => {
    const { lien, zone, saisie } = await monter()
    fireEvent.focus(saisie('Client'))
    expect(zone.classList).not.toContain('rig-parcours__defile--vise')
    vi.useFakeTimers()
    try {
      fireEvent.click(lien('Dirigeants'))
      expect(zone.classList).toContain('rig-parcours__defile--vise')
      act(() => { vi.advanceTimersByTime(2000) })
      expect(zone.classList).not.toContain('rig-parcours__defile--vise')
    } finally { vi.useRealTimers() }
  })

  it('l’avancement a un trait par section, plein quand elle est faite', async () => {
    const { container, saisie } = await monter()
    const traits = () => [...container.querySelectorAll<HTMLElement>('.rig-parcours__avancement > i')].map((t) => `${t.dataset.fait ?? ''}|${t.dataset.ici ?? ''}`)
    expect(traits()).toEqual(['|true', '|', '|', '|'])
    fireEvent.change(saisie('Nature'), { target: { value: 'M0' } })
    expect(traits()[0]).toBe('true|true')
  })

  it('la molette et le curseur emmenent la liste de gauche', async () => {
    const { container, zone, courant, saisie, lien } = await monter()
    Object.defineProperties(zone, { scrollHeight: { value: 1400 }, clientHeight: { value: 400 } })
    const boite = (top: number, h: number) => () => ({ top, bottom: top + h, height: h }) as DOMRect
    zone.getBoundingClientRect = boite(0, 400)
    const poser = (haut: number) => {
      zone.scrollTop = haut
      container.querySelectorAll<HTMLElement>('.rig-bloc').forEach((b, i) => { b.getBoundingClientRect = boite([0, 0, 200, 1000][i]! - haut, [190, 190, 790, 400][i]!) })
    }
    fireEvent.click(lien('Dossier RCS'))
    fireEvent.wheel(zone)
    // A egalite (deux blocs cote a cote), le bloc choisi reste.
    poser(20); fireEvent.scroll(zone)
    expect(courant()).toBe('Dossier RCS')
    poser(500); fireEvent.scroll(zone)
    expect(courant()).toBe('Dirigeants')
    poser(1000); fireEvent.scroll(zone)
    expect(courant()).toBe('Facturation')
    fireEvent.focus(saisie('Nature'))
    expect(courant()).toBe('Demande reçue')
  })

  it('« Prochain champ » mene au champ exige suivant, compte ce qui reste, et disparait quand tout y est', async () => {
    const { container, prochain, saisie, actif, pas } = await monter()
    expect(container.querySelector('.rig-lm-synthese')?.textContent).toBe('3 champs requis restent')
    expect(pas('Dossier RCS').textContent).toContain('1 requis')
    expect(prochain()!.textContent).toBe('Prochain champ : Nature →')
    fireEvent.click(prochain()!)
    expect(document.activeElement).toBe(saisie('Nature'))
    // Laisse vide : le bouton passe au suivant, sans tourner sur place.
    expect(prochain()!.textContent).toContain('Numéro de gestion')
    fireEvent.change(saisie('Nature'), { target: { value: 'M0' } })
    fireEvent.click(prochain()!)
    expect(actif()).toEqual(['Dossier RCS'])
    fireEvent.change(saisie('Numéro de gestion'), { target: { value: '2026B00701' } })
    // Une section obligatoire sans champ exige : son premier champ.
    fireEvent.click(prochain()!)
    expect(document.activeElement).toBe(saisie('Client'))
    fireEvent.change(saisie('Client'), { target: { value: 'SCI' } })
    expect(prochain()).toBeNull()
    expect(container.querySelector('.rig-lm-synthese')?.textContent).toBe('Rien de requis ne manque')
    expect(pas('Dossier RCS').classList).toContain('rig-frise__pas--complet')
  })

  it('Entree passe au champ suivant, d’un bloc a l’autre', async () => {
    const { saisie, actif } = await monter()
    saisie('Reçue le').focus()
    fireEvent.keyDown(saisie('Reçue le'), { key: 'Enter' })
    expect(document.activeElement).toBe(saisie('Numéro de gestion'))
    expect(actif()).toEqual(['Dossier RCS'])
  })

  it('« Créer » mene au premier bloc fautif, surligne', async () => {
    const { container, lien, actif } = await monter()
    fireEvent.click(lien('Facturation'))
    fireEvent.click([...container.querySelectorAll('button')].find((b) => b.textContent === 'Créer')!)
    expect(actif()).toEqual(['Demande reçue'])
    expect(document.activeElement?.getAttribute('aria-label')).toBe('Nature')
  })

  it('une consigne longue tient en deux lignes, sa suite a la demande ; une courte se lit en entier', async () => {
    const { bloc } = await monter()
    expect(bloc('Demande reçue').querySelector('.rig-bloc__consigne--courte')).not.toBeNull()
    fireEvent.click(bloc('Demande reçue').querySelector('.rig-bloc__suite')!)
    expect(bloc('Demande reçue').querySelector('.rig-bloc__consigne--courte')).toBeNull()
    expect(bloc('Dossier RCS').querySelector('.rig-bloc__suite')).toBeNull()
  })

  it('le premier bloc rempli se verifie en silence une seule fois, meme si le curseur y repasse', async () => {
    const { saisie, pont } = await monter()
    const verifs = () => pont.appels.mock.calls.filter((c) => c[0] === 'EcranGenere.Verifier' || c[0] === 'EcranGenere.Geste').length
    fireEvent.change(saisie('Nature'), { target: { value: 'M0' } })
    fireEvent.focus(saisie('Numéro de gestion')); fireEvent.focus(saisie('Nature')); fireEvent.focus(saisie('Client'))
    expect(verifs()).toBeLessThanOrEqual(1)
  })
})

// conv-3290, 30/12/2026 : « les textes sont plus petits et moins lisibles » que dans la maquette. Ils etaient a 10, 11 et 12 px.
describe('Les textes de la saisie se lisent', () => {
  it('aucun sous 13 px, meme dans la plus petite fenetre', () => {
    expect(petitsTextesDe('wwwroot/rig-blocs.css')).toEqual([])
  })
  it('jumeau : l’aide voit un texte trop petit, ecrit en font, en jeton ou dans une regle imbriquee, et laisse passer 13 px', () => {
    expect(petitsTextes(':root { --petit: 10px; } .a { font: 600 12px/1.2 var(--rig-font); } .b { font-size: var(--petit); } .c { color: red; & .d { font-size: calc(var(--rig-lettre) * .9); } } .e { font-size: 1vw; }'))
      .toEqual(['.a : 12px = 12 px', '.b : var(--petit) = 10 px', '.c & .d : calc(var(--rig-lettre) * .9) = 12.6 px', '.e : 1vw (illisible)'])
    expect(petitsTextes('.a { font: 13px/1.2 var(--rig-font); } .b { font-size: var(--rig-lettre-petite); } .c { font-size: .9em; }')).toEqual([])
    expect(petitsTextes('.a { font-size: 11px; } .b { font-size: 14px; }', ['.b'])).toEqual([])
    expect(() => petitsTextes('.a { font-size: 14px; }', ['.absente'])).toThrow('Aucune taille')
  })
})

describe('Les blocs et leurs familles', () => {
  const larges = (sections: MarcheEcranVue[]) => blocsLarges(sections.map(tailleDeSection))
  it('les petites sections vont deux par deux ; une grande, ou une petite sans voisine, prend la ligne', () => {
    const petite = (t: string) => section(t, [champ('x')])
    const moyenne = section('Moyenne', Array.from({ length: 8 }, (_, i) => champ(`m${i}`)))
    const grande = section('Grande', Array.from({ length: 9 }, (_, i) => champ(`c${i}`)))
    expect(larges([petite('a'), petite('b'), petite('c'), grande, petite('d'), petite('e')])).toEqual([false, false, true, true, false, false])
    expect(larges([grande, petite('exercice'), moyenne, petite('editions'), moyenne])).toEqual([true, false, false, false, false])
    expect(larges([section('l', [champ('x', { type: 'ListeEditable' })])])).toEqual([true])
  })
  it('un titre inconnu suit la famille d’avant', () => {
    expect(famillesDe(['Dossier RCS', 'Siège et établissement', 'Bénéficiaires effectifs', 'Actes déposés', 'Zzz', 'Commande d’état', 'Transfert depuis un autre ressort']).map((f) => f.teinte))
      .toEqual(['bleu', 'vert', 'violet', 'orange', 'orange', 'cyan', 'vert'])
  })
})
