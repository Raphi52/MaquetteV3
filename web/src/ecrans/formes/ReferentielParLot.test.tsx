// LE MODE PAR LOT D'UN REFERENTIEL (lot 21 du plan-0b5d53ce, 05/12/2026 ; ReferentielParLot.tsx) : un client en compte ou un tiers payeur (une
// table, des colonnes, un Ajouter) se traite par lot comme une fiche. Jumeaux : cocher deux lignes et les modifier d'un coup (un geste Modifier par
// ligne, ses ids, la valeur commune une fois) ; une ligne refusee passe en rouge avec son message, l'autre s'ecrit ; supprimer plusieurs lignes ;
// ajouter des lignes neuves (un Ajouter par ligne, ses colonnes et le commun) ; un descripteur qui exclut le lot n'offre pas le choix.

import { afterEach, describe, expect, it } from 'vitest'
import { cleanup, fireEvent, render, waitFor } from '@testing-library/react'
import { EcranGenere, type VueLignesEcran } from '../EcranGenere'
import type { ChampEcranVue, DescripteurEcranVue, LigneEcranVue, TypeChampVue } from '../../plan/types'
import { installerFauxPont, retirerFauxPont } from '../../test/faux-pont'

afterEach(() => { cleanup(); retirerFauxPont() })

const champ = (libelle: string, type: TypeChampVue = 'Texte', partiel: Partial<ChampEcranVue> = {}): ChampEcranVue =>
  ({ libelle, type, options: [], ...partiel })

const clients = (partiel: Partial<DescripteurEcranVue> = {}): DescripteurEcranVue => ({
  code: 'PROC_GCLIENT', titre: 'Clients en compte', forme: 'Referentiel', sujet: 'clients en compte', recherche: 'Rechercher…', criteres: [],
  valider: 'Valider', rang: 5,
  etats: [
    { code: 'AFaire', libelle: 'À traiter', icone: 'a-traiter' },
    { code: 'EnCours', libelle: 'En cours', icone: 'saisie-manuelle' },
    { code: 'Validee', libelle: 'Validée', icone: 'validee' },
  ],
  groupes: ['Standard'], marches: [], parametres: [], gestes: [], lignes: [],
  colonnes: [champ('Abrégé'), champ('Nom')],
  sections: [{ titre: 'Identité', consigne: '', obligatoire: false, champs: [champ('Prénom')] }],
  sectionsAjout: { Standard: ['Identité'] },
  ...partiel,
})

const ligne = (id: string, nom: string): LigneEcranVue => ({ nom, precisions: '', groupe: 'Standard', etat: 'Validee', faites: [], id })
const lignes = [ligne('2208101', 'Client Alpha'), ligne('2208102', 'Client Bêta'), ligne('2208103', 'Client Gamma')]
const base = (): VueLignesEcran => ({ mode: 'base', message: null, greffe: '3801', lignes, exemples: [] })

const lu = (libelle: string, valeur: string, modifiable = true) => ({ libelle, valeur, modifiable, colonnes: [], lignes: [] })
/** La fiche lue d'un client (EcranGenere.Fiche) : ses colonnes et son champ de section, tous modifiables. */
const ficheClient = (_c: unknown, _g: unknown, id: unknown) => ({ mode: 'base', message: null, fiche: {
  procedure: 'PROC_GCLIENT', id, nom: `Client ${String(id)}`, lectureSeule: false, motif: null,
  sections: [
    { titre: 'Clients', champs: [lu('Abrégé', 'ABRG'), lu('Nom', 'NOM')] },
    { titre: 'Identité', champs: [lu('Prénom', '')] },
  ],
} })

const bouton = (c: HTMLElement, texte: string) => [...c.querySelectorAll('button')].find((b) => b.textContent === texte)!
const annonce = (c: HTMLElement) => c.querySelector('.rig-eg-annonce')?.textContent ?? null
const cocher = (c: HTMLElement, nom: string) => fireEvent.click(c.querySelector(`input[aria-label="Cocher ${nom}"]`)!)
const parLot = async (c: HTMLElement) => {
  await waitFor(() => expect(bouton(c, 'Par lot')).toBeDefined())
  fireEvent.click(bouton(c, 'Par lot'))
  await waitFor(() => expect(c.querySelector('[data-par-lot="oui"]')).not.toBeNull())
}
/** Le champ commun « Prénom » (la section Identité) : il se montre une fois une fiche cochee lue. */
const prenomCommun = async (c: HTMLElement) => {
  await waitFor(() => expect(c.querySelector<HTMLInputElement>('section[aria-label="Champs communs du lot"] input[aria-label="Prénom"]')).not.toBeNull())
  return c.querySelector<HTMLInputElement>('section[aria-label="Champs communs du lot"] input[aria-label="Prénom"]')!
}

describe('Referentiel par lot : les lignes cochees se modifient d’un coup, une transaction par ligne', () => {
  it('trois clients cochés, un prénom saisi une fois : un Modifier par ligne, son id, la valeur commune ; une ligne refusée reste rouge, les autres s’écrivent', async () => {
    const pont = installerFauxPont({
      'EcranGenere.Lignes': () => base(),
      'EcranGenere.Fiche': ficheClient,
      'EcranGenere.Geste': (_c: unknown, _g: unknown, _t: unknown, _n: unknown, ids: unknown) =>
        (ids as string[])[0] === '2208102'
          ? { fait: false, message: 'Le client n’est pas modifiable.', sansEcrivain: false, ids: [],
              erreurs: [{ champ: 'Identité › Prénom', message: '« Prénom » : 60 caractères au plus.' }] }
          : { fait: true, message: 'Client modifié.', sansEcrivain: false, ids: ids as string[] },
    })
    const { container } = render(<EcranGenere descripteur={clients()} />)
    await parLot(container)
    cocher(container, 'Client Alpha')
    cocher(container, 'Client Bêta')
    cocher(container, 'Client Gamma')
    fireEvent.change(await prenomCommun(container), { target: { value: 'Léa' } })
    fireEvent.click(bouton(container, 'Enregistrer le lot'))
    await waitFor(() => expect(annonce(container)).toContain('2 lignes traitées ; 1 ligne refusée, en rouge'))
    // UN geste Modifier par ligne cochee, avec son id, et la valeur commune une fois.
    const gestes = pont.appels.mock.calls.filter((x) => x[0] === 'EcranGenere.Geste')
    expect(gestes.map((x) => [x[3], x[5]])).toEqual([['Modifier', ['2208101']], ['Modifier', ['2208102']], ['Modifier', ['2208103']]])
    for (const x of gestes) expect(x[6]).toEqual({ 'Identité › Prénom': 'Léa' })
    // La ligne refusee est rouge, avec son champ en rouge et son message ; les deux autres ne le sont pas.
    const rouges = [...container.querySelectorAll('tr.rig-eg-ligne--erreur')]
    expect(rouges).toHaveLength(1)
    expect(rouges[0]!.textContent).toContain('Client Bêta')
    // Le champ commun que la ligne refusee nomme est rouge aussi (aria-invalid), comme dans la fiche unitaire.
    expect(container.querySelector('section[aria-label="Champs communs du lot"] input[aria-label="Prénom"][aria-invalid="true"]')).not.toBeNull()
  })

  it('une liste (contacts, autres adresses) ne se lote jamais : même modifiable chez chaque fiche lue, le lot ne l’offre pas (un remplacement par lot effacerait les contacts des autres clients)', async () => {
    const ficheAvecListe = (_c: unknown, _g: unknown, id: unknown) => ({ mode: 'base', message: null, fiche: {
      procedure: 'PROC_GCLIENT', id, nom: `Client ${String(id)}`, lectureSeule: false, motif: null,
      sections: [
        { titre: 'Clients', champs: [lu('Abrégé', 'ABRG'), lu('Nom', 'NOM')] },
        { titre: 'Identité', champs: [lu('Prénom', '')] },
        { titre: 'Contacts', champs: [lu('Liste des contacts', '[]')] },
      ],
    } })
    installerFauxPont({ 'EcranGenere.Lignes': () => base(), 'EcranGenere.Fiche': ficheAvecListe })
    const descripteur = clients({ sections: [
      { titre: 'Identité', consigne: '', obligatoire: false, champs: [champ('Prénom')] },
      { titre: 'Contacts', consigne: '', obligatoire: false, champs: [champ('Liste des contacts', 'SousListe', { colonnes: [champ('Nom')] })] },
    ] })
    const { container } = render(<EcranGenere descripteur={descripteur} />)
    await parLot(container)
    cocher(container, 'Client Alpha')
    cocher(container, 'Client Bêta')
    // Jumeau : le prénom, champ simple et modifiable, est offert au lot ; la liste, non.
    await prenomCommun(container)
    const communs = container.querySelector<HTMLElement>('section[aria-label="Champs communs du lot"]')!
    expect(communs.textContent).toContain('Prénom')
    expect(communs.textContent).not.toContain('Liste des contacts')
    expect([...communs.querySelectorAll('button')].some((b) => b.textContent === 'Ajouter une ligne')).toBe(false)
  })

  it('supprimer le lot : un Supprimer par ligne cochée, sans champ', async () => {
    const pont = installerFauxPont({
      'EcranGenere.Lignes': () => base(),
      'EcranGenere.Fiche': ficheClient,
      'EcranGenere.Geste': (_c: unknown, _g: unknown, _t: unknown, _n: unknown, ids: unknown) => ({ fait: true, message: 'Supprimé.', sansEcrivain: false, ids: ids as string[] }),
    })
    const { container } = render(<EcranGenere descripteur={clients()} />)
    await parLot(container)
    cocher(container, 'Client Alpha')
    cocher(container, 'Client Gamma')
    fireEvent.click(bouton(container, 'Supprimer le lot'))
    await waitFor(() => expect(annonce(container)).toContain('2 lignes traitées'))
    const gestes = pont.appels.mock.calls.filter((x) => x[0] === 'EcranGenere.Geste')
    expect(gestes.map((x) => [x[3], x[5], x[6]])).toEqual([['Supprimer', ['2208101'], {}], ['Supprimer', ['2208103'], {}]])
  })

  it('lignes neuves : deux clients ajoutés d’un coup, chacun avec ses colonnes et le prénom commun une fois', async () => {
    const pont = installerFauxPont({
      'EcranGenere.Lignes': () => base(),
      'EcranGenere.Fiche': ficheClient,
      'EcranGenere.Geste': (_c: unknown, _g: unknown, _t: unknown, _n: unknown, ids: unknown) => ({ fait: true, message: 'Client créé.', sansEcrivain: false, ids: ids as string[] }),
    })
    const { container } = render(<EcranGenere descripteur={clients()} />)
    await parLot(container)
    fireEvent.click(bouton(container, 'Ajouter une ligne neuve'))
    fireEvent.click(bouton(container, 'Ajouter une ligne neuve'))
    const neuves = () => container.querySelector('section[aria-label="Lignes neuves du lot"]')!
    const saisir = (index: number, libelle: string, valeur: string) =>
      fireEvent.change(neuves().querySelectorAll<HTMLInputElement>(`input[aria-label="${libelle}"]`)[index]!, { target: { value: valeur } })
    saisir(0, 'Abrégé', 'AAA')
    saisir(0, 'Nom', 'ALPHA')
    saisir(1, 'Abrégé', 'BBB')
    saisir(1, 'Nom', 'BETA')
    fireEvent.change(neuves().querySelector<HTMLInputElement>('input[aria-label="Prénom"]')!, { target: { value: 'Léa' } })
    fireEvent.click(bouton(container, 'Enregistrer les lignes neuves'))
    await waitFor(() => expect(annonce(container)).toContain('2 lignes ajoutées'))
    const gestes = pont.appels.mock.calls.filter((x) => x[0] === 'EcranGenere.Geste')
    expect(gestes.map((x) => [x[3], x[5], x[6]])).toEqual([
      ['Ajouter', [], { Abrégé: 'AAA', Nom: 'ALPHA', 'Identité › Prénom': 'Léa' }],
      ['Ajouter', [], { Abrégé: 'BBB', Nom: 'BETA', 'Identité › Prénom': 'Léa' }],
    ])
    // Les lignes ajoutees sortent de la grille neuve.
    expect(neuves().querySelectorAll('tbody tr')).toHaveLength(0)
  })

  it('un descripteur qui exclut le lot (parLot faux) n’offre pas le choix', async () => {
    installerFauxPont({ 'EcranGenere.Lignes': () => base(), 'EcranGenere.Fiche': ficheClient })
    const { container } = render(<EcranGenere descripteur={clients({ parLot: false })} />)
    await waitFor(() => expect(container.querySelector('tbody tr')).not.toBeNull())
    expect(container.querySelectorAll('button').length).toBeGreaterThan(0)
    expect([...container.querySelectorAll('button')].some((b) => b.textContent === 'Par lot')).toBe(false)
  })
})
