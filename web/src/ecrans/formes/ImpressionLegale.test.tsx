// « IMPRESSION LÉGALE » : LA SÉLECTION PART EN UN SEUL GESTE (lot 16 du plan-5c192605, 20/12/2026 ; FormeAudience.tsx, jouerUne).
// RIG v2 passe les décisions cochées d'une audience à UNE demande du processus (OPE_IMPLEG.cs:286-404) ; par lot, la V3 envoyait chaque
// décision seule (EcranGenere.Lot), une demande du processus par décision (écart relevé au lot 10). Le descripteur C# porte désormais
// ParLot = false (Pont/EcransGeneres/ModifierEnvois.cs) : ce test le LIT, et joue depuis l'écran les ids du bloc du banc serveur qui
// prouve les lignes écrites (tests/EcransGeneresBaseCheck/Jeux/Apres/PROC_IMPLEG.gestes, « 2 audiences ») -- le même cas des deux côtés.
// Les autres audiences (retour d'audience...) restent par lot : AudienceParLot.test.tsx.

import { readFileSync } from 'node:fs'
import { join } from 'node:path'
import { afterEach, describe, expect, it } from 'vitest'
import { cleanup, fireEvent, render, waitFor } from '@testing-library/react'
import { EcranGenere } from '../EcranGenere'
import type { ChampEcranVue, DescripteurEcranVue, LigneEcranVue } from '../../plan/types'
import { installerFauxPont, retirerFauxPont, type FauxPont } from '../../test/faux-pont'

afterEach(() => { cleanup(); retirerFauxPont() })

const racine = join(import.meta.dirname, '../../../..')

// Le bloc PROC_IMPLEG du descripteur C#, jusqu'au descripteur suivant.
const descripteurCs = (() => {
  const cs = readFileSync(join(racine, 'Pont/EcransGeneres/ModifierEnvois.cs'), 'utf8')
  const debut = cs.indexOf('Code = "PROC_IMPLEG"')
  return cs.slice(debut, cs.indexOf('new DescripteurEcran', debut))
})()

// Les ids du bloc accepté « 2 audiences » du banc serveur.
const idsDuBanc = (() => {
  const gestes = readFileSync(join(racine, 'tests/EcransGeneresBaseCheck/Jeux/Apres/PROC_IMPLEG.gestes'), 'utf8').split(/\r?\n---\r?\n/)
  const bloc = gestes.find((b) => /^resultat: fait$/m.test(b) && b.includes('2 audiences, une demande du processus chacune'))!
  return /^ids: (.+)$/m.exec(bloc)![1]!.trim().split(',')
})()

const champ = (libelle: string, type: ChampEcranVue['type'] = 'Texte'): ChampEcranVue => ({ libelle, type, options: [] })
const groupe = 'Décisions de l\'audience'
const impleg: DescripteurEcranVue = {
  code: 'PROC_IMPLEG', titre: 'Impression légale', forme: 'Audience', sujet: 'décisions d\'une audience', recherche: 'Rechercher…', criteres: [],
  valider: 'Imprimer la sélection', gestes: ['Imprimer la sélection'], rang: 2,
  etats: [{ code: 'AFaire', libelle: 'Minute éditée', icone: 'a-traiter' }],
  groupes: [groupe], marches: [], sections: [], colonnes: [], lignes: [],
  parametres: [champ('Date de l\'audience', 'Date'), champ('Chambre')],
  // Une vraie ligne d'initialiseur, pas un commentaire qui la citerait (« // ParLot = false, » laissait le test vert sans la correction).
  parLot: !/^\s*ParLot = false,/m.test(descripteurCs),
}
// Les lignes du banc (Jeux/PROC_IMPLEG.sql) : deux audiences du jour choisi, plus le brouillon 2000703 qu'une liste périmée montrerait encore.
const decision = (id: string, nom: string, audience: string): LigneEcranVue =>
  ({ nom, precisions: `Rôle 2026IL2${id.slice(-4)} · Minute éditée · Audience du ${audience} à 10:00`, groupe, etat: 'AFaire', faites: [], id })
const base = { mode: 'base', message: null, greffe: '9201', exemples: [], lignes: [
  decision('2000702', 'IMPLEG B', '11/06/1990'), decision('2000705', 'IMPLEG E', '12/06/1990'), decision('2000703', 'IMPLEG C', '11/06/1990')] }

const minute = (id: string, n: number) =>
  ({ document: `2026IL2${id.slice(-4)} MINUTE`, destinataire: 'Document interne', file: '', etat: 'à générer', idEdition: 4451390 + n, produite: true })
const rangee = (c: HTMLElement, nom: string) => [...c.querySelectorAll('tr')].find((tr) => tr.querySelector('.rig-lm-identite__nom')?.textContent === nom)!
const enRouge = (c: HTMLElement, nom: string) => rangee(c, nom).classList.contains('rig-eg-ligne--erreur')
const cocher = (c: HTMLElement, nom: string) => fireEvent.click(rangee(c, nom).querySelector<HTMLInputElement>('input[type="checkbox"]')!)
const bouton = (c: HTMLElement, texte: string) => [...c.querySelectorAll('button')].find((b) => b.textContent === texte)!
const appelsA = (pont: FauxPont, nom: string) => pont.appels.mock.calls.filter((x) => x[0] === nom)
const editionsAffichees = (c: HTMLElement) => [...c.querySelectorAll('table[aria-label="Éditions mises dans la file"] tbody tr')].map((tr) => tr.textContent)

async function ouvrir(reponses: Parameters<typeof installerFauxPont>[0]) {
  const pont = installerFauxPont({ 'EcranGenere.Lignes': () => base, 'EcranGenere.Chercher': () => base, ...reponses })
  const { container } = render(<EcranGenere descripteur={impleg} />)
  await waitFor(() => expect(container.querySelectorAll('tbody input[type="checkbox"]')).toHaveLength(3))
  return { pont, c: container }
}

describe('Impression légale : les décisions cochées partent ensemble, comme OPE_IMPLEG', () => {
  it('le descripteur C# ne la traite pas par lot, et le banc serveur porte le cas joué ici', () => {
    expect(descripteurCs).toContain('Forme = FormeEcran.Audience')
    expect(impleg.parLot).toBe(false)
    expect(idsDuBanc).toEqual(['2000702', '2000705'])
  })

  it('deux décisions de deux audiences : UN geste avec les deux ids, aucun lot, les deux minutes avec « Visualiser »', async () => {
    const { pont, c } = await ouvrir({
      'EcranGenere.Geste': () => ({ fait: true, sansEcrivain: false, ids: idsDuBanc, editions: [minute('2000702', 1), minute('2000705', 2)],
        message: '2 décisions passées « Impression légale effectuée » ; 2 audiences, une demande du processus chacune ; demandes D1, D2, D3, D4 validées.' }),
    })
    cocher(c, 'IMPLEG B')
    cocher(c, 'IMPLEG E')
    expect(c.textContent).not.toContain('Par lot : une affaire par ligne')
    fireEvent.click(bouton(c, 'Imprimer la sélection'))
    await waitFor(() => expect(appelsA(pont, 'EcranGenere.Geste')).toHaveLength(1))
    const [, code, g, type, nom, ids] = appelsA(pont, 'EcranGenere.Geste')[0]!
    expect([code, g, type, nom, ids]).toEqual(['PROC_IMPLEG', groupe, 'Decider', 'Imprimer la sélection', idsDuBanc])
    expect(appelsA(pont, 'EcranGenere.Lot')).toHaveLength(0)
    expect(appelsA(pont, 'EcranGenere.Verifier')).toHaveLength(0)
    await waitFor(() => expect(editionsAffichees(c)).toEqual([
      '2026IL20702 MINUTEDocument interneimmédiateà générerVisualiser', '2026IL20705 MINUTEDocument interneimmédiateà générerVisualiser']))
    expect(c.textContent).toContain('2 audiences, une demande du processus chacune')
  })

  it('une décision refusée : rien n’est écrit, elle passe en rouge, l’autre non, aucune minute', async () => {
    const motif = 'Décision introuvable parmi celles à imprimer de l\'audience (2000703).'
    const { pont, c } = await ouvrir({
      'EcranGenere.Geste': () => ({ fait: false, sansEcrivain: false, ids: [], message: motif, erreurs: [{ champ: '', message: motif, id: '2000703' }] }),
    })
    cocher(c, 'IMPLEG E')
    cocher(c, 'IMPLEG C')
    fireEvent.click(bouton(c, 'Imprimer la sélection'))
    await waitFor(() => expect(enRouge(c, 'IMPLEG C')).toBe(true))
    expect(appelsA(pont, 'EcranGenere.Geste').map((x) => x[5])).toEqual([['2000705', '2000703']])
    expect(rangee(c, 'IMPLEG C').nextElementSibling?.textContent).toBe(motif)
    expect(enRouge(c, 'IMPLEG E')).toBe(false)
    expect(editionsAffichees(c)).toEqual([])
  })

  it('une seule décision cochée : le même geste, avec son id', async () => {
    const { pont, c } = await ouvrir({
      'EcranGenere.Geste': () => ({ fait: true, sansEcrivain: false, ids: ['2000705'], editions: [minute('2000705', 2)],
        message: 'Décision passée « Impression légale effectuée » ; demandes D1, D2 validées.' }),
    })
    cocher(c, 'IMPLEG E')
    fireEvent.click(bouton(c, 'Imprimer la sélection'))
    await waitFor(() => expect(editionsAffichees(c)).toHaveLength(1))
    expect(appelsA(pont, 'EcranGenere.Geste').map((x) => x[5])).toEqual([['2000705']])
  })
})
