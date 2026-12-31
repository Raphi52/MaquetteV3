// « Bateaux et navires » (PROC_BATEAU, lot 7 du plan-502d009e) : la fiche suit la nature, les parts font 100 %, et l'inscription choisit son bateau. Le faux pont joue le serveur ; ses regles sont celles
// du banc EcransGeneresBaseCheck (Jeux/PROC_BATEAU.gestes, Jeux/Apres/PROC_CINS.gestes).
import { afterEach, describe, expect, it, vi } from 'vitest'
import { act, cleanup, fireEvent, render, waitFor } from '@testing-library/react'
import { EcranGenere } from './EcranGenere'
import { sommeDesParts } from './EcranBateaux'
import { ChoixBateau } from './endettement/Bateau'
import type { ChampEcranVue, DescripteurEcranVue } from '../plan/types'
import { SaisieCourante, SaisieDeLEcran } from '../brouillons'
import { installerFauxPont, retirerFauxPont } from '../test/faux-pont'

afterEach(() => { vi.unstubAllGlobals(); cleanup(); retirerFauxPont(); localStorage.clear() })

const champ = (libelle: string, plus: Partial<ChampEcranVue> = {}): ChampEcranVue => ({ libelle, type: 'Texte', options: [], obligatoire: false, ...plus }) as unknown as ChampEcranVue
const descripteur = {
  code: 'PROC_BATEAU', titre: 'Bateaux et navires', forme: 'Referentiel', sujet: 'bateaux', recherche: 'Nom', criteres: ['Nature'], valider: 'Enregistrer', rang: 1, etats: [], groupes: ['Navires', 'Bateaux fluviaux'],
  marches: [], colonnes: [], parametres: [], lignes: [], gestes: [],
  sections: [
    { titre: 'Bateau', consigne: '', obligatoire: true, champs: [champ('Nature', { obligatoire: true }), champ("Numéro d'enregistrement", { obligatoire: true }), champ("Numéro d'immatriculation", { obligatoire: true }),
      champ('Nom', { obligatoire: true }), champ('Port', { obligatoire: true })] },
    { titre: 'Copropriété', consigne: '', obligatoire: true, champs: [champ('Copropriétaires', { type: 'ListeEditable', colonnes: ['Nom ou raison sociale', 'Civilité', 'Prénoms', 'SIREN', 'Part (%)', 'Gérant'], colonnesCases: ['Gérant'] })] },
  ],
} as unknown as DescripteurEcranVue
const PARTS = JSON.stringify([{ id: '1', Civilité: 'PM', 'Nom ou raison sociale': 'ARMEMENT ALPHA', SIREN: '912003035', 'Part (%)': '60', Gérant: 'oui' }, { id: '2', Civilité: 'MR', 'Nom ou raison sociale': 'MARIN', Prénoms: 'Yves', 'Part (%)': '40' }])
const mistral = { id: '7', nom: 'MISTRAL', precisions: 'BX7001 · Bordeaux', groupe: 'Navires', etat: 'EnCours', faites: [], valeurs: ['BX7001', 'MISTRAL', 'Bordeaux', '1'] }
const un = (libelle: string, valeur: string) => ({ libelle, valeur, modifiable: true, colonnes: [], lignes: [] })

function serveur() {
  const trouvees = (lignes: object[]) => ({ mode: 'base', message: null, greffe: '9201', exemples: [], lignes })
  const pont = installerFauxPont({
    'EcranGenere.Lignes': () => trouvees([mistral]), 'EcranGenere.Choix': () => ({ dossier: null, inscrits: {}, listes: {} }),
    'EcranGenere.Chercher': (code: unknown) => (code === 'PROC_BATEAU' ? trouvees([mistral]) : trouvees([])),
    'EcranGenere.Fiche': (_c: unknown, _g: unknown, id: unknown) => ({ mode: 'base', message: null, fiche: { procedure: 'PROC_BATEAU', id, nom: 'MISTRAL', lectureSeule: false, motif: null, sections: [
      { titre: 'Bateau', champs: [un('Nature', 'Navire'), un("Numéro d'enregistrement", 'BX7001'), un('Nom', 'MISTRAL'), un('Port', 'BX')] }, { titre: 'Copropriété', champs: [un('Copropriétaires', PARTS)] },
      { titre: 'Inscriptions liées', champs: [{ libelle: 'Inscriptions du bateau', valeur: '', modifiable: false, colonnes: [], lignes: [['2024Q700001', '12/03/2024', 'Hypothèque maritime', 'ARMEMENT ALPHA', 'En vigueur', '55'], ['2010Q1', '01/01/2010', 'Hypothèque maritime', 'X', 'Radiée', '9']] }] },
    ] } }),
    'EcranGenere.Geste': () => ({ sansEcrivain: false, ids: ['8'], fait: true, message: 'Navire enregistré.', erreurs: [] }),
  })
  return { lues: () => pont.appels.mock.calls.filter((x) => x[0] === 'EcranGenere.Fiche').length, gestes: () => pont.appels.mock.calls.filter((x) => x[0] === 'EcranGenere.Geste') }
}
const monter = (ouvrir?: (o: unknown) => void) => {
  const s = serveur()
  const vue = render(<SaisieCourante.Provider value={new SaisieDeLEcran()}><EcranGenere descripteur={descripteur} ouvrir={ouvrir} /></SaisieCourante.Provider>)
  return { ...s, ...vue, ecrire: (nom: RegExp, valeur: string) => fireEvent.change(vue.getByRole('textbox', { name: nom }), { target: { value: valeur } }) }
}

describe('Bateaux et navires', () => {
  it('additionne les parts sans reste : trois tiers écrits à deux décimales font 100', () => {
    expect(sommeDesParts([{ 'Part (%)': '33,33' }, { 'Part (%)': '33,33' }, { 'Part (%)': '33,34' }])).toBe(100)
    expect(sommeDesParts([{ 'Part (%)': '60' }, {}])).toBe(60)
  })

  it('crée un navire : numéro, port et parts exigés, puis la nature part avec la saisie', async () => {
    const v = monter()
    await v.findByRole('button', { name: /MISTRAL/ })
    fireEvent.click(v.getByRole('button', { name: 'Nouveau bateau' }))
    v.ecrire(/^Nom/, 'GOELAND')
    fireEvent.click(v.getByRole('button', { name: 'Créer le bateau' }))
    expect(v.gestes()).toHaveLength(0)
    expect(v.getByText('Un navire a au moins un copropriétaire.')).toBeTruthy()
    v.ecrire(/^Numéro d'enregistrement/, 'LR7005'); v.ecrire(/^Port/, 'LR')
    fireEvent.click(v.getByRole('button', { name: 'Ajouter un copropriétaire' }))
    v.ecrire(/Nom ou raison sociale/, 'ARMEMENT NEUF')
    v.ecrire(/Part/, '90')
    fireEvent.click(v.getByRole('button', { name: 'Créer le bateau' }))
    expect(v.getByText(/La somme des parts est différente de 100/)).toBeTruthy()
    v.ecrire(/Part/, '100')
    fireEvent.click(v.getByRole('button', { name: 'Créer le bateau' }))
    await waitFor(() => expect(v.gestes()).toHaveLength(1))
    expect(v.gestes()[0]!.at(-1)).toMatchObject({ 'Bateau › Nature': 'Navire', "Bateau › Numéro d'enregistrement": 'LR7005', 'Bateau › Port': 'LR' })
  })

  it('un bateau fluvial n’a ni port ni copropriétaire, mais une immatriculation', async () => {
    const v = monter()
    fireEvent.click(await v.findByRole('button', { name: 'Nouveau bateau' }))
    fireEvent.click(v.getByRole('radio', { name: 'Bateau fluvial' }))
    expect(v.queryByRole('textbox', { name: /^Port/ })).toBeNull()
    expect(v.queryByRole('button', { name: 'Ajouter un copropriétaire' })).toBeNull()
    expect(v.getByRole('textbox', { name: /^Numéro d'immatriculation/ })).toBeTruthy()
  })

  it('une inscription en vigueur du bateau s’ouvre dans la mention et la radiation ; une radiée, non', async () => {
    const ouvrir = vi.fn()
    const v = monter(ouvrir)
    fireEvent.click(await v.findByRole('button', { name: /MISTRAL/ }))
    fireEvent.click(await v.findByRole('button', { name: 'Radier 2024Q700001' }))
    expect(ouvrir).toHaveBeenCalledWith({ code: 'PROC_RADINS', groupe: 'Inscriptions', id: 'I55', nom: 'ARMEMENT ALPHA' })
    expect(v.queryByRole('button', { name: 'Radier 2010Q1' })).toBeNull()
  })

  it('relit la fiche au retour sur l’onglet (une radiation a pu passer), sans perdre la saisie ni relire à l’ouverture', async () => {
    let voir = (_: boolean) => {}
    vi.stubGlobal('IntersectionObserver', class {
      constructor(rappel: IntersectionObserverCallback) { voir = (isIntersecting) => act(() => rappel([{ isIntersecting } as IntersectionObserverEntry], this as unknown as IntersectionObserver)) }
      observe() {} disconnect() {}
    })
    const v = monter()
    fireEvent.click(await v.findByRole('button', { name: /MISTRAL/ }))
    await v.findByText('2024Q700001')
    v.ecrire(/^Nom$/, 'MISTRAL II')
    voir(true)
    expect(v.lues()).toBe(1)
    voir(false); voir(true)
    await waitFor(() => expect(v.lues()).toBe(2))
    expect((v.getByRole('textbox', { name: /^Nom$/ }) as HTMLInputElement).value).toBe('MISTRAL II')
  })
})

describe('Le bateau d’une inscription', () => {
  const choix = (numero: string) => {
    serveur()
    const changer = vi.fn(), designer = vi.fn()
    return { changer, designer, ...render(<ChoixBateau navire numero={numero} erreur={undefined} changer={changer} designer={designer} />) }
  }

  it('se cherche par son nom, et la saisie n’en garde que le numéro', async () => {
    const v = choix('')
    fireEvent.change(v.getByRole('searchbox', { name: 'Chercher le navire' }), { target: { value: 'mistral' } })
    fireEvent.click(await v.findByRole('button', { name: /MISTRAL/ }))
    await waitFor(() => expect(v.changer).toHaveBeenCalledWith('BX7001'))
  })

  it('propose ses copropriétaires comme débiteurs, hors registre s’ils n’y sont pas', async () => {
    const v = choix('BX7001')
    fireEvent.click(await v.findByRole('button', { name: 'Désigner débiteur : Yves MARIN' }))
    await waitFor(() => expect(v.designer).toHaveBeenCalled())
    expect(v.designer.mock.calls[0]).toMatchObject(['', { nom: 'Yves MARIN' }, { Nom: 'MARIN', Civilité: 'MR', Prénoms: 'Yves' }])
  })
})
