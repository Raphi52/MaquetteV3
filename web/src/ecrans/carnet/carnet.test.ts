import { readFileSync } from 'node:fs'
import { join } from 'node:path'
import { describe, expect, it } from 'vitest'
import scene from './scene.ts?raw'
import { decompte, filtrer, lunes, LUNES_AU_PLUS, mondes, prochaine, statut, type CommitCarnet, type DemandeCarnet, type VueDemande } from './modele'
import { aLEcart, boites, caler, dansLeCadre, jeu, RAYONS, surAnneau, type Astre, type Cadre, type Repere } from './placement'

const commit: CommitCarnet = { sha: 'a', court: 'a', instant: '2026-12-16T10:00:00Z', sujet: 's', fichiers: [] }
let n = 0
const demande = (ecran: string, etat: DemandeCarnet['etat'] | 'Faite', texte = 'texte'): VueDemande => ({
  demande: { nature: 'Envie', pourquoi: '', etat: etat === 'Faite' ? 'Lancee' : etat, decisions: [], annulation: [],
    message: { fil: 'conv-' + ++n, instant: '2026-12-16T10:00:00Z', ecran, codeEcran: null, agent: 'A', greffe: null, texte, capture: null } },
  commits: etat === 'Faite' ? [commit] : [], annulations: [],
})

describe('le rangement des demandes', () => {
  it('met un écran sur l’anneau de sa demande la plus pressée, et à l’écart s’il ne reste que du refusé', () => {
    const liste = [demande('Accueil', 'Faite'), demande('Accueil', 'AAccorder'), demande('Factures', 'Faite'), demande('Factures', 'Lancee'),
      demande('Audiences', 'Faite'), demande('BODACC', 'Refusee'), demande('BODACC', 'Annulee')]
    expect(mondes(liste).map(m => [m.nom, m.anneau])).toEqual([
      ['Accueil', 'AAccorder'], ['Factures', 'Lancee'], ['Audiences', 'Faite'], ['BODACC', null]])
    expect(decompte(mondes(liste)[0]!).map(x => x.texte)).toEqual(['1 à accorder', '1 faite'])
  })

  it('borne les lunes sans jamais cacher une demande à traiter ni celle qu’on lit', () => {
    const anciennes = Array.from({ length: 30 }, () => demande('Accueil', 'Faite'))
    const attente = demande('Accueil', 'AAccorder'), cours = demande('Accueil', 'Lancee')
    const monde = mondes([...anciennes, attente, cours])[0]!
    const lue = anciennes[25]!.demande.message.fil
    const montrees = lunes(monde, lue)
    expect(montrees).toHaveLength(LUNES_AU_PLUS)
    expect(montrees).toContain(attente)
    expect(montrees).toContain(cours)
    expect(montrees.map(v => v.demande.message.fil)).toContain(lue)
    expect(lunes(mondes([attente, cours])[0]!, null)).toEqual([attente, cours])
  })

  it('après une décision, finit l’écran puis passe au suivant, en boucle', () => {
    const a = demande('Accueil', 'AAccorder'), f = demande('Factures', 'Refusee'), e = demande('Éditions', 'AAccorder')
    expect(prochaine([a, f, e], 'Factures')).toBe(e.demande.message.fil)
    expect(prochaine([a, f], 'Factures')).toBe(a.demande.message.fil)
    expect(prochaine([f], 'Factures')).toBeNull()
  })

  it('cherche sans accents dans la phrase, l’écran et l’état', () => {
    const liste = [demande('Éditions', 'Refusee', 'Changer le format'), demande('Accueil', 'Faite')]
    expect(filtrer(liste, 'editions')).toEqual([liste[0]])
    expect(filtrer(liste, 'refusée')).toEqual([liste[0]])
    expect(filtrer(liste, ' ')).toBe(liste)
    expect(statut(liste[1]!)).toBe('Faite')
  })
})

it('chaque couleur d’état que la scène lit est déclarée dans la feuille de style', () => {
  // Lue sur le disque : vitest rend vide toute feuille importée, même en ?raw.
  const feuille = readFileSync(join(import.meta.dirname, '../Jarvitel.css'), 'utf8')
  const lues = Array.from(scene.matchAll(/lire\('(--jv-[a-z]+)'\)/g), m => m[1]!)
  expect(new Set(lues).size).toBe(4)
  for (const nom of lues) expect(feuille, nom).toMatch(new RegExp(nom + ': #[0-9a-f]{6};'))
})

describe('le placement des planètes', () => {
  // Le ciel d'une fenêtre de 1500 × 900 : 46 unités de large, 41 de haut, le panneau à droite.
  const repere: Repere = { centre: { x: -12, y: -1 }, pente: -.66, roulis: -.1 }
  const cadre: Cadre = { gauche: -35, droite: 11, haut: 19.5, bas: -21.5 }
  const taille = (nb: number) => nb <= 6 ? 2.45 : nb <= 9 ? 2.05 : 1.6
  const astres = (noms: [string, Astre['anneau']][], ici: string): Astre[] => noms.map(([nom, anneau]) =>
    ({ nom, anneau, rayon: (nom === ici ? 4.1 : taille(noms.length)) * (anneau ? 1 : .62), etiquette: [nom.length * .19 + .2, nom === ici ? 1.1 : .5] }))
  const charge: [string, Astre['anneau']][] = [['Accueil', 'AAccorder'], ['Commandes web', 'AAccorder'], ['Modification', 'AAccorder'],
    ['Relances et injonctions', 'AAccorder'], ['Instance judiciaire', 'Lancee'], ['Factures', 'Faite'], ['Refacturation et relevés', 'Faite'], ['Surveillance BODACC', null]]

  // Puis tout est accepté : cinq planètes se partagent l'anneau du milieu, deux celui du dehors.
  const accepte = charge.map(([nom, anneau]): typeof charge[number] => [nom, anneau === 'AAccorder' ? 'Lancee' : anneau])

  it.each([...charge.map(([nom]) => [nom, 'à accorder', charge] as const), ...accepte.map(([nom]) => [nom, 'accepté', accepte] as const)])(
  'laisse lisibles les huit écrans d’une journée chargée quand on lit « %s » (%s)', (ici, _, jour) => {
    const liste = astres(jour, ici), angles = caler(liste, ici, repere, cadre, new Map()), ecart = aLEcart(liste, cadre)
    const places = liste.map(a => boites(ecart.get(a.nom) ?? surAnneau(angles.get(a.nom)!, RAYONS[a.anneau!], repere), a, a.nom === ici, repere))
    places.forEach((siennes, i) => {
      for (const b of siennes) {
        expect(dansLeCadre(b, cadre), liste[i]!.nom + ' sort du ciel').toBeGreaterThanOrEqual(0)
        places.slice(i + 1).forEach((autres, j) => { for (const c of autres) expect(jeu(b, c), liste[i]!.nom + ' touche ' + liste[i + 1 + j]!.nom).toBeGreaterThanOrEqual(0) })
      }
    })
  })

  it('amène l’écran choisi au même endroit, face au panneau, quel que soit son rang', () => {
    const a = caler(astres(charge, 'Accueil'), 'Accueil', repere, cadre, new Map()).get('Accueil')!
    const b = caler(astres(charge, 'Modification'), 'Modification', repere, cadre, new Map()).get('Modification')!
    const p = surAnneau(a, RAYONS.AAccorder, repere), q = surAnneau(b, RAYONS.AAccorder, repere)
    expect(p.x).toBeGreaterThan(repere.centre.x + 8)
    expect(q.x).toBeCloseTo(p.x)
    expect(q.y).toBeCloseTo(p.y)
  })
})
