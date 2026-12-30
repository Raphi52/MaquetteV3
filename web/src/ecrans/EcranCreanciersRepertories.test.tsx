// « Créanciers répertoriés » (PROC_CREANREP, lot 6 du plan-502d009e) : la liste et la fiche au meme endroit. Le faux pont joue le serveur : il retient ce qu'on lui enregistre
// et refuse un abrege deja pris ; ses propres regles sont celles du banc EcransGeneresBaseCheck (Jeux/PROC_CREANREP.gestes).
import { afterEach, describe, expect, it } from 'vitest'
import { cleanup, fireEvent, render, waitFor } from '@testing-library/react'
import { EcranGenere } from './EcranGenere'
import type { ChampEcranVue, DescripteurEcranVue, TypeChampVue } from '../plan/types'
import { SaisieCourante, SaisieDeLEcran } from '../brouillons'
import { installerFauxPont, retirerFauxPont } from '../test/faux-pont'

afterEach(() => { cleanup(); retirerFauxPont(); localStorage.clear() })

const champ = (libelle: string, obligatoire = false, type: TypeChampVue = 'Texte'): ChampEcranVue => ({ libelle, type, options: [], obligatoire }) as unknown as ChampEcranVue
const descripteur = {
  code: 'PROC_CREANREP', titre: 'Créanciers répertoriés', forme: 'Referentiel', sujet: 'créanciers', recherche: 'Abrégé, nom ou SIREN', criteres: ['État'], valider: 'Enregistrer', rang: 1,
  etats: [], groupes: ['Personnes morales', 'Personnes physiques'], marches: [], colonnes: [], parametres: [], lignes: [], gestes: [],
  sections: [
    { titre: 'Créancier', consigne: '', obligatoire: true, champs: [champ('Code abrégé', true), champ('Type de créancier', true), champ('Civilité', true), champ('Désignation', true), champ('Prénoms'), champ("Nom d'usage"), champ('Forme juridique'), champ('SIREN')] },
    { titre: 'Adresse', consigne: '', obligatoire: true, champs: [champ('Nom de la voie', true), champ('Ville', true)] },
    { titre: 'Désactivation', consigne: 'Il reste lisible sur ses inscriptions.', obligatoire: false, champs: [champ('Désactivé', false, 'Case')] },
  ],
} as unknown as DescripteurEcranVue

type Valeurs = Record<string, string>
const LIBELLES = descripteur.sections.flatMap((s) => s.champs.map((c) => [s.titre, c.libelle] as const))

function serveur() {
  const base: Record<string, Valeurs> = {
    1: { 'Code abrégé': 'BQA', 'Type de créancier': 'Personne morale', Désignation: 'BANQUE ALPHA', SIREN: '912003019', 'Nom de la voie': '', Ville: 'PARIS' },
    2: { 'Code abrégé': 'MART', 'Type de créancier': 'Personne physique', Civilité: 'MR', Désignation: 'MARTIN', 'Nom de la voie': 'Haute', Ville: 'DIJON', Désactivé: 'oui' },
  }
  const lignes = (etat?: string) => ({ mode: 'base', message: null, greffe: '9201', exemples: [], lignes: Object.entries(base).filter(([, v]) => !etat || (etat === 'Désactivé') === (v['Désactivé'] === 'oui'))
    .map(([id, v]) => ({ id, nom: v['Désignation'], precisions: v['Code abrégé'], groupe: v['Type de créancier'] === 'Personne physique' ? 'Personnes physiques' : 'Personnes morales', etat: v['Désactivé'] === 'oui' ? 'EnCours' : 'AFaire', faites: [] })) })
  const refus = (c: string, message: string) => ({ sansEcrivain: false, ids: [], fait: false, message, erreurs: [{ id: null, champ: c, message }] })
  const pont = installerFauxPont({
    'EcranGenere.Lignes': () => lignes(),
    'EcranGenere.Chercher': (...args: unknown[]) => lignes((args.find((a) => typeof a === 'object' && a !== null) as Valeurs | undefined)?.['État']),
    'EcranGenere.Fiche': (_c: unknown, _g: unknown, id: unknown) => ({ mode: 'base', message: null, fiche: { procedure: 'PROC_CREANREP', id, nom: '', lectureSeule: false, motif: null, sections: [
      ...descripteur.sections.map((s) => ({ titre: s.titre, champs: s.champs.map((c) => ({ libelle: c.libelle, valeur: base[id as string]![c.libelle] ?? '', modifiable: true, colonnes: [], lignes: [] })) })),
      { titre: 'Inscriptions liées', champs: [{ libelle: "Nombre d'inscriptions", valeur: '1', modifiable: false, colonnes: [], lignes: [] },
        { libelle: 'Dernières inscriptions', valeur: '', modifiable: false, colonnes: ['Inscription', 'Nom du créancier inscrit'], lignes: [['2010V000001', 'ANCIEN NOM']] }] },
    ] } }),
    ...Object.fromEntries(['EcranGenere.Geste', 'EcranGenere.Verifier'].map((nom) => [nom, (...args: unknown[]) => {
      const [, , type, , ids, valeurs] = args as [string, string, string, string, string[], Valeurs]
      if (nom === 'EcranGenere.Verifier') return { sansEcrivain: false, ids: [], fait: false, controlesPasses: false, message: '« Ville » est obligatoire.', erreurs: [], propositions: { 'Créancier › Désignation': 'CONNUE DU GREFFE', 'Adresse › Ville': 'LYON' } }
      const abrege = valeurs['Créancier › Code abrégé']
      if (abrege && Object.entries(base).some(([id, v]) => id !== ids[0] && v['Code abrégé'] === abrege)) return refus('Créancier › Code abrégé', `Le code abrégé ${abrege} est déjà utilisé. Merci de saisir une valeur différente.`)
      const id = type === 'Ajouter' ? '3' : ids[0]!
      base[id] = { ...base[id], ...Object.fromEntries(LIBELLES.filter(([s, l]) => `${s} › ${l}` in valeurs).map(([s, l]) => [l, valeurs[`${s} › ${l}`]!])) }
      return { sansEcrivain: false, ids: [id], fait: true, message: 'Créancier enregistré.', erreurs: [] }
    }])),
  })
  return { base, gestes: () => pont.appels.mock.calls.filter((x) => x[0] === 'EcranGenere.Geste') }
}
async function ouvrir() {
  const s = serveur()
  const vue = render(<SaisieCourante.Provider value={new SaisieDeLEcran()}><EcranGenere descripteur={descripteur} /></SaisieCourante.Provider>)
  await vue.findByRole('button', { name: /BANQUE ALPHA/ })
  return { ...s, ...vue, ecrire: (libelle: string, valeur: string) => fireEvent.change(vue.getByRole('textbox', { name: new RegExp(`^${libelle}`) }), { target: { value: valeur } }) }
}

describe('Créanciers répertoriés', () => {
  it('crée un créancier : les champs vides se disent, un abrégé pris se refuse en gardant la saisie, puis la fiche créée s’ouvre', async () => {
    const e = await ouvrir()
    fireEvent.click(e.getByRole('button', { name: 'Nouveau créancier' }))
    e.ecrire('Code abrégé', 'BQA')
    fireEvent.click(e.getByRole('button', { name: 'Créer le créancier' }))
    expect(e.gestes()).toHaveLength(0)
    expect(e.getByRole('textbox', { name: /^Désignation/ }).getAttribute('aria-invalid')).toBe('true')

    e.ecrire('Désignation', 'CREDIT NEUF'); e.ecrire('Nom de la voie', 'du Port'); e.ecrire('Ville', 'NANTES')
    fireEvent.click(e.getByRole('button', { name: 'Créer le créancier' }))
    await e.findAllByText(/Le code abrégé BQA est déjà utilisé/)
    expect((e.getByRole('textbox', { name: /^Désignation/ }) as HTMLInputElement).value).toBe('CREDIT NEUF')

    e.ecrire('Code abrégé', 'NEUF')
    fireEvent.click(e.getByRole('button', { name: 'Créer le créancier' }))
    await e.findByText('Créancier NEUF')
    expect(e.base[3]).toMatchObject({ 'Type de créancier': 'Personne morale', Désignation: 'CREDIT NEUF' })
  })

  it('désactive un créancier repris sans rue : seul ce changement part, il quitte le filtre des proposés, ses inscriptions restent lisibles', async () => {
    const e = await ouvrir()
    fireEvent.click(e.getByRole('button', { name: /BANQUE ALPHA/ }))
    fireEvent.click(await e.findByRole('checkbox', { name: /Désactivé/ }))
    fireEvent.click(e.getByRole('button', { name: 'Enregistrer' }))
    await e.findByText('Désactivé : plus proposé à la saisie')
    expect(e.gestes()[0]!.at(-1)).toEqual({ 'Désactivation › Désactivé': 'oui' })
    expect(e.getByRole('cell', { name: 'ANCIEN NOM' })).toBeTruthy()

    fireEvent.click(e.getByRole('button', { name: 'Proposés à la saisie' }))
    await waitFor(() => expect(e.queryByRole('button', { name: /BANQUE ALPHA/ })).toBeNull())
    fireEvent.click(e.getByRole('button', { name: 'Désactivés' }))
    await e.findByRole('button', { name: /BANQUE ALPHA/ })
  })

  it('une personne physique a une civilité et un nom, pas de forme juridique ; ce que le greffe connaît du SIREN remplit les champs', async () => {
    const e = await ouvrir()
    fireEvent.click(e.getByRole('button', { name: 'Nouveau créancier' }))
    expect(e.queryByText('Civilité')).toBeNull()
    e.ecrire('SIREN', '912 003 027')
    fireEvent.click(e.getByRole('button', { name: /Reprendre ce que le greffe connaît/ }))
    await waitFor(() => expect((e.getByRole('textbox', { name: /^Ville/ }) as HTMLInputElement).value).toBe('LYON'))
    fireEvent.click(e.getByRole('radio', { name: 'Personne physique' }))
    expect(e.getByRole('textbox', { name: /^Civilité/ })).toBeTruthy()
    expect((e.getByRole('textbox', { name: /^Nom(?! )/ }) as HTMLInputElement).value).toBe('CONNUE DU GREFFE')
    expect(e.queryByRole('textbox', { name: /^Forme juridique/ })).toBeNull()
    e.ecrire('Nom(?! )', '')
    fireEvent.click(e.getByRole('button', { name: 'Créer le créancier' }))
    expect(e.getByText('« Nom » est obligatoire.')).toBeTruthy()
    expect(e.gestes()).toHaveLength(0)
  })
})
