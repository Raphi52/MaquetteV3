import { afterEach, describe, expect, it, vi } from 'vitest'
import { SEUIL_MS, fichierDe, surveillerGels, versTache, type EntreeLongue, type FabriqueObservateur, type TacheLongue } from './sondeGels'

/** Un observateur pilote a la main : `emettre` joue ce que le navigateur signalerait. */
function fauxObservateur() {
  let rappel: ((e: EntreeLongue[]) => void) | undefined
  const deconnecte = vi.fn()
  const fabrique: FabriqueObservateur = (r) => { rappel = r; return { disconnect: deconnecte } }
  return { fabrique, deconnecte, emettre: (e: EntreeLongue[]) => rappel?.(e) }
}

const image = (duree: number, scripts?: EntreeLongue['scripts']): EntreeLongue =>
  ({ entryType: 'long-animation-frame', startTime: 1000, duration: duree, blockingDuration: duree - 50, scripts })

afterEach(() => { vi.useRealTimers(); document.body.innerHTML = '' })

describe('sondeGels', () => {
  it('ecarte une image sous le seuil, garde celle du seuil', () => {
    expect(versTache(image(SEUIL_MS - 1), 0, {})).toBeUndefined()
    expect(versTache(image(SEUIL_MS), 0, {})?.dureeMs).toBe(SEUIL_MS)
  })

  it('nomme le script le plus long d\'abord, avec son fichier sans serveur ni requete', () => {
    const t = versTache(image(640, [
      { duration: 40, invoker: 'TimerHandler:setTimeout', sourceURL: 'https://rigv3.example/app/rig-iles.js', sourceFunctionName: 'petit' },
      { duration: 580, invoker: 'BUTTON.onclick', sourceURL: 'http://localhost:5173/src/accueil/Grille.tsx?t=17', sourceFunctionName: 'rangerWidgets' },
    ]), Date.parse('2026-12-19T10:00:00Z'), { ile: 'PlanTravail', ecran: 'FACT' })!
    expect(t.scripts?.[0]).toEqual({ fonction: 'rangerWidgets', source: 'Grille.tsx', invocateur: 'BUTTON.onclick', dureeMs: 580 })
    expect(t).toMatchObject({ dureeMs: 640, bloquantMs: 590, ile: 'PlanTravail', ecran: 'FACT', ts: '2026-12-19T10:00:01.000Z' })
  })

  it('groupe les taches d\'une periode en UN envoi, avec l\'ecran affiche', async () => {
    vi.useFakeTimers()
    document.body.innerHTML = '<div data-ile="PlanTravail"><div class="rig-vonglet rig-vonglet--actif" data-rig-onglet="ACTES"></div></div>'
    const lots: TacheLongue[][] = []
    const obs = fauxObservateur()
    surveillerGels(async (lot) => { lots.push(lot) }, obs.fabrique, 2000)
    obs.emettre([image(300), image(120)])
    obs.emettre([image(900)])
    expect(lots).toHaveLength(0)
    await vi.advanceTimersByTimeAsync(2000)
    expect(lots).toHaveLength(1)
    expect(lots[0]!.map((t) => t.dureeMs)).toEqual([300, 900])
    expect(lots[0]![0]).toMatchObject({ ile: 'PlanTravail', ecran: 'ACTES' })
  })

  it('se tait quand le pont refuse ou manque, et envoie le reste a l\'arret', async () => {
    const obs = fauxObservateur()
    const envoyer = vi.fn(() => Promise.reject(new Error('Pont indisponible')))
    const arreter = surveillerGels(envoyer, obs.fabrique, 60_000)
    obs.emettre([image(250)])
    expect(() => arreter()).not.toThrow()
    expect(envoyer).toHaveBeenCalledTimes(1)
    expect(obs.deconnecte).toHaveBeenCalled()
    await Promise.resolve()
  })

  it('ne casse rien sans observateur (moteur sans long-animation-frame ni longtask)', () => {
    expect(() => surveillerGels(async () => undefined, () => undefined)()).not.toThrow()
  })

  it('fichierDe garde le seul nom de fichier', () => {
    expect(fichierDe('https://rigv3.example/app/rig-iles.js?v=3#x')).toBe('rig-iles.js')
    expect(fichierDe('')).toBeUndefined()
    expect(fichierDe(undefined)).toBeUndefined()
  })
})
