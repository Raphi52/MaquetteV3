// UNE REPONSE PERDUE apres l'envoi d'un geste de File (lot 17 du plan-5c192605, « Publicités en attente » → « Traiter les publicités ») :
// le pont rend « Résultat inconnu » (EcranGenere.ResultatInconnu : fait faux, avertissement vrai) quand le serveur a pu ecrire sans que sa
// reponse arrive. Mesure du 20/12/2026 (captures pub-resultat.png puis pub-suite.png) : l'ecran disait « Refus … Rien n'est enregistré »
// alors que les 5 publicites etaient traitees. Ici : ni succes ni refus, « À vérifier », la liste RELUE aussitot et le geste envoye UNE
// fois (aucune nouvelle tentative automatique). Jumeaux : un vrai refus garde son badge et ne relit rien ; un succes relit la liste.

import { afterEach, describe, expect, it } from 'vitest'
import { cleanup, fireEvent, render, waitFor } from '@testing-library/react'
import { EcranGenere, type VueLignesEcran } from '../EcranGenere'
import type { DescripteurEcranVue, LigneEcranVue } from '../../plan/types'
import { installerFauxPont, retirerFauxPont } from '../../test/faux-pont'

afterEach(() => { cleanup(); retirerFauxPont() })

const descripteur: DescripteurEcranVue = {
  code: 'PROC_TEST_PUB', titre: 'Publicités test', forme: 'File', sujet: 'publicités', recherche: 'Rechercher…',
  criteres: [], valider: 'Traiter les publicités', rang: 1,
  etats: [
    { code: 'AFaire', libelle: 'À publier', icone: 'a-traiter' },
    { code: 'EnCours', libelle: 'Événements créés', icone: 'saisie-manuelle' },
    { code: 'Validee', libelle: 'Traitée', icone: 'validee' },
  ],
  groupes: ['Publicités à traiter'], marches: [], sections: [], colonnes: [], parametres: [],
  gestes: ['Traiter les publicités'], etatsGestes: {}, lignes: [],
}

const ligne: LigneEcranVue = { nom: 'Publicité 1', precisions: 'Rôle fictif', groupe: 'Publicités à traiter', etat: 'AFaire', faites: [], id: '1' }
const base = (lignes: LigneEcranVue[]): VueLignesEcran => ({ mode: 'base', message: null, greffe: '9201', lignes, exemples: [] })
const PERDUE = 'Résultat inconnu : Le serveur de RIG ne répond pas (http://banc/, TaskCanceledException). '
  + 'Le geste a pu être enregistré avant la coupure : la liste est relue, vérifiez-la avant de recommencer.'
const appelsDe = (pont: ReturnType<typeof installerFauxPont>, methode: string) => pont.appels.mock.calls.filter((c) => c[0] === methode)
const bouton = (c: HTMLElement, texte: string) => [...c.querySelectorAll('button')].find((b) => b.textContent === texte)

async function traiter(container: HTMLElement) {
  await waitFor(() => expect(container.querySelector('tbody input[type="checkbox"]')).not.toBeNull())
  fireEvent.click(container.querySelector('tbody input[type="checkbox"]')!)
  fireEvent.click(bouton(container, 'Traiter les publicités')!)
}

describe('File : la réponse du serveur perdue après l’envoi', () => {
  it('« À vérifier », jamais « Refus » ; la liste est relue, le geste n’est envoyé qu’une fois', async () => {
    let lectures = 0
    const pont = installerFauxPont({
      // Le serveur a ecrit malgre la reponse perdue : la relecture n'a plus la ligne.
      'EcranGenere.Lignes': () => base(lectures++ === 0 ? [ligne] : []),
      'EcranGenere.Geste': () => ({ fait: false, message: PERDUE, sansEcrivain: false, ids: [], avertissement: true }),
    })
    const { container } = render(<EcranGenere descripteur={descripteur} />)
    await traiter(container)
    await waitFor(() => expect(container.textContent).toContain('À vérifier'))
    expect(container.textContent).toContain('Le geste a pu être enregistré')
    expect(container.textContent).not.toContain('Refus')
    expect(container.textContent).not.toContain('Rien n’est enregistré')
    await waitFor(() => expect(appelsDe(pont, 'EcranGenere.Lignes').length).toBeGreaterThanOrEqual(2))
    await waitFor(() => expect(container.querySelector('tbody input[type="checkbox"]')).toBeNull())
    expect(appelsDe(pont, 'EcranGenere.Geste')).toHaveLength(1)
  })

  it('jumeau : un vrai refus garde son badge « Refus » et ne relit pas la liste', async () => {
    const pont = installerFauxPont({
      'EcranGenere.Lignes': () => base([ligne]),
      'EcranGenere.Geste': () => ({ fait: false, message: 'La publicité du rôle fictif est déjà traitée (le 20/12/2026).', sansEcrivain: false, ids: [] }),
    })
    const { container } = render(<EcranGenere descripteur={descripteur} />)
    await traiter(container)
    await waitFor(() => expect(container.textContent).toContain('Refus'))
    expect(container.textContent).toContain('déjà traitée')
    expect(container.textContent).not.toContain('À vérifier')
    expect(appelsDe(pont, 'EcranGenere.Lignes')).toHaveLength(1)
    expect(appelsDe(pont, 'EcranGenere.Geste')).toHaveLength(1)
  })

  it('jumeau : un succès dit son message et relit la liste', async () => {
    const pont = installerFauxPont({
      'EcranGenere.Lignes': () => base([ligne]),
      'EcranGenere.Geste': () => ({ fait: true, message: '1 publicité traitée.', sansEcrivain: false, ids: ['1'] }),
    })
    const { container } = render(<EcranGenere descripteur={descripteur} />)
    await traiter(container)
    await waitFor(() => expect(container.textContent).toContain('1 publicité traitée.'))
    expect(container.textContent).not.toContain('À vérifier')
    expect(container.textContent).not.toContain('Refus')
    await waitFor(() => expect(appelsDe(pont, 'EcranGenere.Lignes').length).toBeGreaterThanOrEqual(2))
  })
})

describe('File : la réponse perdue sur l’un de deux groupes cochés (capture du lot 17 sur le banc, 20/12/2026)', () => {
  const deux: DescripteurEcranVue = { ...descripteur, groupes: ['Événements déjà créés', 'Publicités à traiter'] }
  const lignes: LigneEcranVue[] = [
    { ...ligne, id: '1', groupe: 'Événements déjà créés', etat: 'EnCours' },
    { ...ligne, id: '2', nom: 'Publicité 2', groupe: 'Publicités à traiter' },
  ]

  it('« À vérifier » en tête du compte rendu, la liste relue, un envoi par groupe et pas un de plus', async () => {
    let lectures = 0
    const pont = installerFauxPont({
      'EcranGenere.Lignes': () => base(lectures++ === 0 ? lignes : []),
      'EcranGenere.Geste': (...args: unknown[]) => JSON.stringify(args).includes('Événements déjà créés')
        ? { fait: false, message: PERDUE, sansEcrivain: false, ids: [], avertissement: true }
        : { fait: true, message: '1 publicité traitée.', sansEcrivain: false, ids: ['2'] },
    })
    const { container } = render(<EcranGenere descripteur={deux} />)
    await waitFor(() => expect(container.querySelectorAll('tbody input[type="checkbox"]')).toHaveLength(2))
    container.querySelectorAll('tbody input[type="checkbox"]').forEach((c) => fireEvent.click(c))
    fireEvent.click(bouton(container, 'Traiter les publicités')!)
    await waitFor(() => expect(container.textContent).toContain('À vérifier'))
    expect(container.textContent).toContain('Le geste a pu être enregistré')
    expect(container.textContent).toContain('1 publicité traitée.')
    expect(container.textContent).not.toContain('Refus')
    await waitFor(() => expect(appelsDe(pont, 'EcranGenere.Lignes').length).toBeGreaterThanOrEqual(2))
    expect(appelsDe(pont, 'EcranGenere.Geste')).toHaveLength(2)
  })
})
