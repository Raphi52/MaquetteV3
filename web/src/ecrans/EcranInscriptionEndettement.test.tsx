// L'inscription d'endettement (PROC_CINS, lot 2 du plan-502d009e) : le type d'abord, les recherches qui remplissent, le recapitulatif et ce qui manque. Le faux pont joue le serveur ; ses vraies
// regles sont celles des bancs EcransGeneresCheck (ReglesParType.cs) et EcransGeneresBaseCheck (Jeux/PROC_CINS.gestes).
import { afterEach, describe, expect, it } from 'vitest'
import { cleanup, fireEvent, render, waitFor, within } from '@testing-library/react'
import { EcranGenere } from './EcranGenere'
import type { ChampEcranVue, DescripteurEcranVue } from '../plan/types'
import { SaisieCourante, SaisieDeLEcran } from '../brouillons'
import { installerFauxPont, retirerFauxPont } from '../test/faux-pont'
import { decouperAdresse, lireArticles, totalFacture } from './endettement/inscription'

afterEach(() => { cleanup(); retirerFauxPont(); localStorage.clear() })

const champ = (libelle: string, plus: Partial<ChampEcranVue> = {}): ChampEcranVue => ({ libelle, type: 'Texte', options: [], obligatoire: false, ...plus }) as unknown as ChampEcranVue
const etape = (titre: string, champs: ChampEcranVue[], obligatoire = false) => ({ titre, consigne: '', obligatoire, champs })
const marches = [
  etape('Débiteur', [champ('Numéro de gestion'), champ('SIREN'), champ('Débiteur hors RCS', { type: 'Case' }), champ('Dénomination du débiteur'), champ('Forme juridique du débiteur'), champ('Adresse du débiteur'),
    champ('Code postal du débiteur'), champ('Ville du débiteur'), champ('Civilité du débiteur'), champ('Prénoms du débiteur'), champ('Matricule employeur')], true),
  etape('Autres débiteurs', [champ("Débiteurs d'ordre 2 et suivants", { type: 'ListeEditable', colonnes: ['Numéro de gestion', 'Nom', 'Civilité', "Commander l'état"], colonnesCases: ["Commander l'état"], ajouter: 'Ajouter' })]),
  etape('Inscription', [champ("Type d'inscription", { type: 'Liste', obligatoire: true, listeDeCodes: 'typesInscription' }), champ("Date d'inscription", { type: 'Date' })], true),
  etape('Créancier', [champ('Nom du créancier'), champ('Civilité du créancier'), champ('Prénoms du créancier'), champ('Forme juridique'), champ('SIREN du créancier'), champ('Adresse du créancier'), champ('Code postal'), champ('Ville'), champ('Créancier répertorié')]),
  etape('Créance', [champ('Montant total'), champ('Pacte commissoire', { type: 'Case' })]),
  etape('Bien concerné', [champ('Désignation du bien', { type: 'Zone' })]),
  etape('Facturation', [champ('Client à facturer'), champ('Articles', { type: 'Zone' })]),
  etape('Éditions', [champ('Certificat INPI', { type: 'Case' }), champ('Sans récépissé', { type: 'Case' })]),
  etape('Réclamation ou refus', [champ('Décision', { type: 'Liste' }), champ('Code du motif'), champ('Motif', { type: 'Zone' })]),
]
const descripteur = {
  code: 'PROC_CINS', titre: "Inscriptions d'endettement", forme: 'Saisie', sujet: 'inscriptions', recherche: '', criteres: [], valider: "Valider l'inscription", rang: 1, regleSelon: "Inscription › Type d'inscription",
  etats: [{ code: 'AFaire', libelle: 'À saisir', icone: 'a-faire' }], groupes: ['Saisie unitaire'], sections: [], marches, colonnes: [], parametres: [], lignes: [], gestes: [],
} as unknown as DescripteurEcranVue

const O = { etat: 'Obligatoire', saufSi: [] }, M = { etat: 'Masque', saufSi: [] }
const regle = (libelle: string, validite: string, champs: Record<string, unknown>) => ({ libelle, validite, multiples: ['Débiteur'], champs: { Débiteur: O, 'Débiteur › Matricule employeur': M, Inscription: O, Créancier: O, 'Créancier › Nom du créancier': O, ...champs } })
const choix = {
  dossier: null, inscrits: {}, listes: { typesInscription: [{ code: 'C', libelle: 'Crédit bail' }, { code: 'S', libelle: 'Sécurité sociale' }, { code: 'P', libelle: 'Protêt' }], voies: [{ code: 'RUE', libelle: 'rue' }] },
  regles: { C: regle('Crédit bail', '5 ans', { 'Bien concerné': O, 'Bien concerné › Désignation du bien': O, 'Créance › Pacte commissoire': M }),
    S: regle('Sécurité sociale', '2 ans et 6 mois', { 'Bien concerné': M, 'Débiteur › Matricule employeur': O, Créance: O, 'Créance › Montant total': O }) },
}
const fiche = (sections: Record<string, Record<string, string>>) => ({ mode: 'base', message: null, fiche: { procedure: '', id: '', nom: '', lectureSeule: true, motif: null,
  sections: Object.entries(sections).map(([titre, champs]) => ({ titre, champs: Object.entries(champs).map(([libelle, valeur]) => ({ libelle, valeur, modifiable: false, colonnes: [], lignes: [] })) })) } })
const trouvees = (lignes: object[]) => ({ mode: 'base', message: null, greffe: '9201', exemples: [], lignes })

async function ouvrir() {
  const envoyees: { verifier: boolean; valeurs: Record<string, string> }[] = []
  const geste = (verifier: boolean) => (...args: unknown[]) => {
    const valeurs = args[5] as Record<string, string>
    envoyees.push({ verifier, valeurs })
    return verifier ? { sansEcrivain: false, ids: [], fait: false, controlesPasses: true, message: 'Contrôles passés. Facture prévue : 1 article, 45,20 € TTC dont 7,53 € de TVA.', erreurs: [], propositions: {
      'Récapitulatif › Péremption': '30/12/2031', "Récapitulatif › Date d'inscription": '30/12/2026', 'Récapitulatif › Éditions': "lettre d'envoi\nrécépissé d'inscription", 'Facturation › Articles': '3-1 · Inscription de crédit-bail · 37,67 € HT · TVA 20 % · 45,20 € TTC' } }
      : { sansEcrivain: false, ids: ['12'], fait: true, message: 'Inscription 2026C000012 (Crédit bail) du 30/12/2026 enregistrée. Rien ne manque.', erreurs: [], editions: [] }
  }
  installerFauxPont({
    'EcranGenere.Lignes': () => trouvees([]), 'EcranGenere.Choix': () => choix, 'Communes.Chercher': () => ({ communes: [], message: null }),
    'EcranGenere.Chercher': (code: unknown) => (code === 'PROC_VDOSSIER'
      ? trouvees([{ id: 'D-1', nom: 'GARAGE MARTIN', precisions: 'Dossier RCS 2013 B 13301 · SIREN 751 000 001', groupe: 'Dossier RCS', etat: 'AFaire', faites: [] }, { id: 'X', nom: 'Demande', precisions: '', groupe: 'Demande', etat: 'AFaire', faites: [] }])
      : trouvees([{ id: '7', nom: 'PEAC', precisions: 'PEAC', groupe: 'Personnes morales', etat: 'AFaire', faites: [] }])),
    'EcranGenere.Fiche': (code: unknown) => (code === 'PROC_VDOSSIER'
      ? fiche({ Identité: { Dénomination: 'GARAGE MARTIN', 'Numéro de gestion': '2013 B 13301', SIREN: '751 000 001', Adresse: '2 RUE HAUTE 92000 NANTERRE' } })
      : fiche({ Créancier: { 'Code abrégé': 'PEAC', 'Type de créancier': 'Personne morale', Désignation: 'PEAC FINANCE', SIREN: '448 397 042' }, Adresse: { Numéro: '29', 'Type de voie': 'RUE', 'Nom de la voie': 'du Louvre', 'Code postal': '75002', Ville: 'PARIS' } })),
    'EcranGenere.Geste': geste(false), 'EcranGenere.Verifier': geste(true),
  })
  const vue = render(<SaisieCourante.Provider value={new SaisieDeLEcran()}><EcranGenere descripteur={descripteur} /></SaisieCourante.Provider>)
  await vue.findByRole('button', { name: /^Crédit-bail/ })
  const recap = () => within(vue.getByRole('complementary', { name: 'Récapitulatif' }))
  const prendre = async (champDeRecherche: string, texte: string, resultat: RegExp) => {
    fireEvent.change(vue.getByRole('searchbox', { name: champDeRecherche }), { target: { value: texte } })
    fireEvent.click(await vue.findByRole('button', { name: resultat }))
  }
  return { ...vue, recap, prendre, envoyees }
}

describe('Inscription d’endettement', () => {
  it('demande le type par son nom, sans code, et ne montre que ses étapes', async () => {
    const v = await ouvrir()
    expect(v.queryByRole('region', { name: 'Débiteur' })).toBeNull()
    expect(v.getByRole('group', { name: 'Type d’inscription' }).textContent).not.toMatch(/\bC\b|\(S\)/)
    fireEvent.click(v.getByRole('button', { name: /^Privilège de la Sécurité sociale/ }))
    expect(v.getByRole('region', { name: 'Débiteur' })).toBeTruthy()
    expect(v.queryByRole('region', { name: 'Bien concerné' })).toBeNull()
    expect(v.recap().getByRole('button', { name: 'Débiteur : matricule employeur' })).toBeTruthy()
    fireEvent.click(v.getByRole('button', { name: 'Changer de type' }))
    fireEvent.click(v.getByRole('button', { name: /^Crédit-bail/ }))
    expect(v.getByRole('region', { name: 'Bien concerné' })).toBeTruthy()
    expect(v.recap().queryByRole('button', { name: 'Débiteur : matricule employeur' })).toBeNull()
  })

  it('remplit le débiteur et le créancier depuis leurs recherches, calcule, puis inscrit', async () => {
    const v = await ouvrir()
    fireEvent.click(v.getByRole('button', { name: /^Crédit-bail/ }))
    fireEvent.click(v.getByRole('button', { name: 'Valider l’inscription' }))
    expect(v.envoyees).toEqual([])
    await v.prendre('Chercher le débiteur', 'garage', /GARAGE MARTIN/)
    await v.findByText('2 RUE HAUTE 92000 NANTERRE')
    await v.prendre('Chercher un créancier répertorié', 'peac', /PEAC/)
    await waitFor(() => expect((v.getByRole('textbox', { name: 'Dénomination' }) as HTMLInputElement).value).toBe('PEAC FINANCE'))
    fireEvent.change(v.getByRole('textbox', { name: 'Désignation' }), { target: { value: 'Pelleteuse' } })
    await v.recap().findByText('Tout est prêt.', undefined, { timeout: 4000 })
    for (const lu of ['GARAGE MARTIN', 'PEAC FINANCE', '30/12/2031', 'Récépissé d\'inscription', 'Total : 45,20 € TTC']) expect(v.recap().getByText(lu)).toBeTruthy()
    fireEvent.click(v.getByRole('button', { name: 'Valider l’inscription' }))
    await v.findByRole('heading', { name: 'Inscription 2026C000012 enregistrée' })
    const envoi = v.envoyees.at(-1)!
    expect(envoi.verifier).toBe(false)
    expect(envoi.valeurs).toMatchObject({ 'Débiteur › Numéro de gestion': '2013B13301', 'Créancier › Créancier répertorié': 'PEAC', 'Créancier › Adresse du créancier': '29 rue du Louvre', 'Créancier › Code postal': '75002',
      'Bien concerné › Désignation du bien': 'Pelleteuse', "Inscription › Type d'inscription": 'C · Crédit bail' })
    expect(Object.keys(envoi.valeurs).filter((c) => c.startsWith('Récapitulatif') || c === 'Facturation › Articles')).toEqual([])
  })

  it('un nom de créancier changé à la main n’est plus celui du répertoire', async () => {
    const v = await ouvrir()
    fireEvent.click(v.getByRole('button', { name: /^Crédit-bail/ }))
    await v.prendre('Chercher un créancier répertorié', 'peac', /PEAC/)
    await v.findByText(/Créancier répertorié : l’inscription/)
    fireEvent.change(v.getByRole('textbox', { name: 'Dénomination' }), { target: { value: 'AUTRE' } })
    expect(v.queryByText(/Créancier répertorié : l’inscription/)).toBeNull()
  })

  it('une réclamation change le bouton et n’exige plus le bien ; un document d’office se décoche', async () => {
    const v = await ouvrir()
    fireEvent.click(v.getByRole('button', { name: /^Crédit-bail/ }))
    fireEvent.click(v.getByRole('button', { name: /^Éditions/ }))
    const recepisse = v.getByRole('checkbox', { name: 'Récépissé' }) as HTMLInputElement
    expect(recepisse.checked).toBe(true)
    fireEvent.click(recepisse)
    expect(recepisse.checked).toBe(false)
    fireEvent.click(v.getByRole('button', { name: /^Dossier incomplet ou irrecevable/ }))
    fireEvent.click(v.getByRole('radio', { name: 'Refuser' }))
    expect(v.getByRole('button', { name: 'Enregistrer le refus' })).toBeTruthy()
    expect(v.recap().queryByRole('button', { name: /Bien concerné/ })).toBeNull()
  })

  it('ajoute un débiteur suivant par la même recherche', async () => {
    const v = await ouvrir()
    fireEvent.click(v.getByRole('button', { name: /^Crédit-bail/ }))
    fireEvent.click(v.getByRole('button', { name: 'Ajouter un autre débiteur' }))
    await v.prendre('Chercher un autre débiteur', 'garage', /GARAGE MARTIN/)
    expect(await v.findByText('2e débiteur : GARAGE MARTIN')).toBeTruthy()
  })
})

describe('lectures du récapitulatif', () => {
  it('découpe une adresse, les articles et le total', () => {
    expect(decouperAdresse('2 RUE HAUTE 92000 NANTERRE')).toEqual({ voie: '2 RUE HAUTE', codePostal: '92000', ville: 'NANTERRE' })
    expect(decouperAdresse('LIEU DIT')).toEqual({ voie: 'LIEU DIT', codePostal: '', ville: '' })
    expect(lireArticles('3-1 x 2 · Inscription · 1,00 € HT · TVA 20 % · 1,20 € TTC\n↳ 801 · Port · 1 € HT')).toEqual([{ code: '3-1 x 2', libelle: 'Inscription', ttc: '1,20 € TTC' }])
    expect(totalFacture('Rien.')).toBe('')
  })
})
