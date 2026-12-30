// UNE FICHE A COLONNES (lot 4 du plan-502d009e, 30/12/2026 : radier, renouveler, corriger, mentionner une inscription) : la liste montre les
// colonnes du descripteur, sur son premier groupe -- les demandes passees n'y viennent qu'a la demande ; la fiche garde l'inscription visee en
// vue, annonce son effet, propose le texte de la mention choisie sans ecraser celui de l'agent, et grise un geste avec sa raison.

import { afterEach, describe, expect, it } from 'vitest'
import { cleanup, fireEvent, render, waitFor } from '@testing-library/react'
import { EcranGenere } from '../EcranGenere'
import type { ChampEcranVue, DescripteurEcranVue, LigneEcranVue, TypeChampVue } from '../../plan/types'
import { installerFauxPont, retirerFauxPont } from '../../test/faux-pont'

afterEach(() => { cleanup(); retirerFauxPont() })

const champ = (libelle: string, type: TypeChampVue = 'Texte', partiel: Partial<ChampEcranVue> = {}): ChampEcranVue => ({ libelle, type, options: [], ...partiel })
const JUGEMENT = 'Nantissement judiciaire définitif'
const mma: DescripteurEcranVue = {
  code: 'PROC_MMA', titre: 'Mentions en marge', forme: 'Fiche', sujet: 'inscriptions', recherche: 'Rechercher…', criteres: [], valider: 'Valider', rang: 2,
  etats: [{ code: 'AFaire', libelle: 'En vigueur', icone: 'a-traiter' }, { code: 'Validee', libelle: 'Validée', icone: 'validee' }],
  groupes: ['Inscriptions', 'Demandes'], marches: [], parametres: [], gestes: [JUGEMENT], lignes: [], parLot: false,
  colonnes: [champ('N° d’inscription'), champ('Débiteur'), champ('Montant', 'Montant'), champ('Péremption', 'Date')],
  sections: [{ titre: 'Mention en marge', consigne: '', obligatoire: false, champs: [champ('Type de mention', 'Liste', { listeDeCodes: 'typesMention' }), champ('Mention marginale', 'Zone')] }],
}
const ligne = (id: string, groupe: string, etat: string, valeurs: string[]): LigneEcranVue => ({ nom: valeurs[1]!, precisions: 'en ligne', groupe, etat, faites: [], id, valeurs })
const lignes = [
  ligne('I1', 'Inscriptions', 'AFaire', ['2026V1', 'ALPHA', '1500.5', '2031-02-01']),
  ligne('I2', 'Inscriptions', 'AFaire', ['2026V2', 'BETA', '200', '2028-02-01']),
  ligne('3', 'Demandes', 'Validee', ['2020V3', 'GAMMA', '', '']),
]
const lu = (libelle: string, partiel = {}) => ({ libelle, valeur: '', modifiable: true, colonnes: [], lignes: [], ...partiel })

function monter(raison: string | null = 'Ce jugement ne vaut que pour un nantissement judiciaire provisoire.', geste?: () => unknown) {
  installerFauxPont({
    ...(geste ? { 'EcranGenere.Geste': geste } : {}),
    'EcranGenere.Lignes': () => ({ mode: 'base', message: null, greffe: '3801', lignes, exemples: [] }),
    'EcranGenere.Choix': () => ({ dossier: null, inscrits: {}, listes: { typesMention: [], 'typesMention V': [{ code: 'ADR', libelle: 'Changement d’adresse' }, { code: 'SUB', libelle: 'Subrogation' }] } }),
    'EcranGenere.Fiche': () => ({ mode: 'base', message: null, fiche: {
      procedure: 'PROC_MMA', id: 'I1', nom: 'Inscription 2026V1 · ALPHA', precisions: 'Privilège de vendeur · au profit de BANQUE', effet: 'Porte la mention sur l’inscription 2026V1.',
      lectureSeule: false, motif: null, gestesInactifs: raison === null ? {} : { [JUGEMENT]: raison },
      sections: [{ titre: 'Mention en marge', champs: [lu('Type de mention', { listeDeCodes: 'typesMention V' }),
        lu('Mention marginale', { proposeSelon: 'Type de mention', propositions: { ADR: 'Transfert du siège au *', SUB: 'Subrogation au profit de *' } })] }],
    } }),
  })
  return render(<EcranGenere descripteur={mma} />)
}
const rangees = (c: HTMLElement) => [...c.querySelectorAll('tbody tr')].map((tr) => [...tr.querySelectorAll('td')].slice(1).map((td) => td.textContent?.replace(/\s/g, ' ')))
const saisie = (c: HTMLElement, libelle: string) => c.querySelector<HTMLSelectElement>(`:is(select, textarea)[aria-label="${libelle}"]`)!

describe('Fiche a colonnes', () => {
  it('montre les colonnes du premier groupe, les triees ; les demandes a la demande', async () => {
    const { container } = monter()
    await waitFor(() => expect(rangees(container)).toHaveLength(2))
    expect(rangees(container)[0]).toEqual(['2026V1', 'ALPHA', expect.stringMatching(/^1.500,50/), '01/02/2031', 'En vigueur'])
    expect(container.textContent).not.toContain('GAMMA')
    fireEvent.click([...container.querySelectorAll('th button, th')].find((e) => e.textContent?.startsWith('Péremption'))!)
    await waitFor(() => expect(rangees(container)[0]![1]).toBe('BETA'))
  })

  it('la fiche annonce, propose le texte du type choisi, garde celui de l’agent, grise le geste', async () => {
    const { container } = monter()
    await waitFor(() => expect(rangees(container)).toHaveLength(2))
    fireEvent.doubleClick([...container.querySelectorAll('tbody tr')].find((tr) => tr.textContent?.includes('ALPHA'))!)
    await waitFor(() => expect(container.textContent).toContain('Porte la mention sur l’inscription 2026V1.'))
    expect(container.querySelector('.rig-eg-passeport__nom')?.textContent).toBe('Inscription 2026V1 · ALPHA')
    expect(container.querySelector('.rig-eg-passeport__precisions')?.textContent).toContain('au profit de BANQUE')
    const geste = [...container.querySelectorAll('button')].find((b) => b.textContent === JUGEMENT)!
    expect(geste.disabled).toBe(true)
    expect(container.textContent).toContain('ne vaut que pour un nantissement judiciaire')
    await waitFor(() => expect(saisie(container, 'Type de mention').options.length).toBe(3))
    const choisir = (code: string) => { const s = saisie(container, 'Type de mention'); fireEvent.change(s, { target: { value: [...s.options].find((o) => o.value.startsWith(code))!.value } }) }
    choisir('ADR')
    await waitFor(() => expect(saisie(container, 'Mention marginale').value).toBe('Transfert du siège au *'))
    choisir('SUB')
    await waitFor(() => expect(saisie(container, 'Mention marginale').value).toBe('Subrogation au profit de *'))
    fireEvent.change(saisie(container, 'Mention marginale'), { target: { value: 'Mon texte' } })
    choisir('ADR')
    expect(saisie(container, 'Mention marginale').value).toBe('Mon texte')
  })
  const ouvrir = async (container: HTMLElement) => {
    await waitFor(() => expect(rangees(container)).toHaveLength(2))
    fireEvent.doubleClick([...container.querySelectorAll('tbody tr')].find((tr) => tr.textContent?.includes('ALPHA'))!)
    await waitFor(() => expect(container.textContent).toContain('Porte la mention sur l’inscription 2026V1.'))
    return [...container.querySelectorAll('button')].find((b) => b.textContent === JUGEMENT)
  }

  it('un geste sans aucun sens sur cet objet (raison vide) ne se montre pas', async () => {
    const { container } = monter('')
    expect(await ouvrir(container)).toBeUndefined()
    expect(container.textContent).not.toContain(JUGEMENT)
  })

  it('le compte rendu d’un geste nomme reste a l’ecran, la fiche refermee', async () => {
    const { container } = monter(null, () => ({ fait: true, message: 'Mention définitive portée sur 2026V1.', sansEcrivain: false, ids: ['I1'] }))
    fireEvent.click((await ouvrir(container))!)
    await waitFor(() => expect(rangees(container)).toHaveLength(2))
    expect(container.textContent).toContain('Mention définitive portée sur 2026V1.')
  })
})
