// CHANGE ENTRE-TEMPS (plan-faba250a, lot 11, 22/12/2026) : le programme ferme, un collegue corrige LE MEME champ, l'agent rouvre. Partout les
// memes promesses : le champ le dit, avec la valeur de la base ; rien ne part avant le choix, et l'agent est amene au premier ; ses deux choix
// s'appliquent ; un AUTRE champ corrige par le collegue reste ; la meme valeur des deux cotes n'est pas un croisement ; une saisie gardee avant
// ce lot (sans la valeur d'avant) revient, sans signalement.

import type { ReactElement } from 'react'
import { afterEach, describe, expect, it, vi } from 'vitest'
import { cleanup, fireEvent, screen, waitFor } from '@testing-library/react'
import { oublierRepliCriteres, oublierVuesDeSession } from '../composants/ListeModerne'
import type { ChampEcranVue, DescripteurEcranVue, LigneEcranVue, TypeChampVue } from '../plan/types'
import { retirerFauxPont, type FauxPont, type installerFauxPont } from '../test/faux-pont'
import { programme } from '../test/programme-rouvert'
import { PanneauModifier } from './demandes/TraitementDemande'
import { EcranActeurs } from './EcranActeurs'
import { EcranFicheClient } from './EcranFicheClient'
import { EcranGedJud } from './EcranGedJud'
import { EcranGenere } from './EcranGenere'
import { EcranMessagerie } from './EcranMessagerie'
import { EcranRedaction } from './EcranRedaction'

afterEach(() => { cleanup(); retirerFauxPont(); oublierVuesDeSession(); oublierRepliCriteres() })

type Reponses = Parameters<typeof installerFauxPont>[0]
type Champs = Record<string, string>
const refuse = { fait: false, message: 'Non.', sansEcrivain: false, ids: [] }

const champ = (libelle: string) => screen.getAllByLabelText<HTMLInputElement>(libelle, { selector: 'input, select, textarea' })[0]!
const valeur = (libelle: string) => champ(libelle).value
const saisir = (libelle: string, value: string) => fireEvent.change(champ(libelle), { target: { value } })
const bouton = (name: string | RegExp) => screen.getByRole<HTMLButtonElement>('button', { name })
const cliquer = (name: string | RegExp) => fireEvent.click(bouton(name))
const signale = () => [...document.querySelectorAll('[data-a-choisir]')].map((e) => (e.textContent ?? '').replaceAll('\u00a0', ' '))
const appels = (pont: FauxPont, methode: string) => pont.appels.mock.calls.filter(([n]) => n === methode).map(([, ...a]) => a)
const paraitre = (libelle: string, v: string) => waitFor(() => expect(valeur(libelle)).toBe(v))

/** Une saisie d'avant ce lot : la valeur que l'agent avait sous les yeux n'y est pas. */
const sansValeurDAvant = (contenu: string) => JSON.stringify(JSON.parse(contenu), (cle, v: unknown) => (/vu$/.test(cle) ? undefined : v))

interface Cas {
  nom: string
  ecran: ReactElement
  /** Les reponses du C# pour cette fiche en base. */
  pont: (base: Champs) => Reponses
  /** Ouvrir la fiche, prete a saisir. */
  ouvrir: () => Promise<unknown>
  /** Le champ croise, et un autre : leur libelle ; leur valeur en base, chez l'agent, chez le collegue. */
  a: [libelle: string, base: string, agent: string, collegue: string]
  b: [libelle: string, base: string, collegue: string]
  /** Ce que la base dit de la valeur du collegue, en clair. */
  dit: string
  enregistrer: string
  geste: string
  /** Les valeurs de a et de b que porte l'envoi ; undefined : non envoyee, la base garde la sienne. */
  envoye: (args: unknown[]) => [unknown, unknown]
}

// ---------------------------------------------------------------- les formes generees

const champD = (libelle: string, type: TypeChampVue = 'Texte', partiel: Partial<ChampEcranVue> = {}): ChampEcranVue => ({ libelle, type, options: [], ...partiel })
const ecranD = (forme: DescripteurEcranVue['forme'], partiel: Partial<DescripteurEcranVue> = {}): DescripteurEcranVue => ({
  code: 'PROC_TEST', titre: 'Essai', forme, sujet: 'lignes', recherche: 'Rechercher', criteres: [], valider: 'Valider', rang: 1,
  etats: [{ code: 'AFaire', libelle: 'À faire', icone: 'a-traiter' }], groupes: ['Table'], marches: [], parametres: [], gestes: [], colonnes: [], sections: [],
  lignes: [], parLot: false, ...partiel,
})
const ligneA: LigneEcranVue = { nom: 'LIGNE A', precisions: 'précision', groupe: 'Table', etat: 'AFaire', faites: [], id: 'id-A' }
const lignes = (partiel: Partial<LigneEcranVue> = {}) => () => ({ mode: 'base', message: null, greffe: '3801', lignes: [{ ...ligneA, ...partiel }], exemples: [] })
const ficheLue = (sections: Record<string, Champs>) => () => ({ mode: 'base', message: null, fiche: {
  procedure: 'PROC_TEST', id: 'id-A', nom: 'LIGNE A', lectureSeule: false, motif: null,
  sections: Object.entries(sections).map(([titre, champs]) => ({ titre, champs: Object.entries(champs).map(([libelle, v]) =>
    ({ libelle, valeur: v, modifiable: true, colonnes: [], lignes: [] })) })),
} })
const envoiGenere = (a: string, b: string) => (args: unknown[]): [unknown, unknown] => { const v = args[5] as Champs; return [v[a], v[b]] }

const dFiche = ecranD('Fiche', { gestes: ['Copier'], sections: [
  { titre: 'Identité', consigne: '', obligatoire: false, champs: [champD('Nom'), champD('Ville')] },
  { titre: 'Suite', consigne: '', obligatoire: false, champs: [champD('Du', 'Date'), champD('Clos', 'Case'), champD('Motif', 'Texte', { visibleSi: 'Clos' }),
    champD('Lignes', 'ListeEditable', { colonnes: ['Compte', 'Débit'] })] },
] })
const ouvrirFiche = async (libelle = 'Nom') => {
  fireEvent.doubleClick((await screen.findAllByText('LIGNE A'))[0]!.closest('tr')!)
  await waitFor(() => champ(libelle))
}
const pontFiche = (identite: Champs, suite: Champs = {}): Reponses => ({ 'EcranGenere.Lignes': lignes(),
  'EcranGenere.Fiche': ficheLue({ 'Identité': identite, Suite: { Du: '', Clos: '', Motif: '', Lignes: '', ...suite } }), 'EcranGenere.Geste': () => refuse })

const dTable = ecranD('Referentiel', { colonnes: [champD('Code'), champD('Libellé'), champD('Ville')], sectionsParGroupe: { Table: ['Suite'] },
  sections: [{ titre: 'Suite', consigne: '', obligatoire: false, champs: [champD('Note'), champD('Contacts', 'ListeEditable', { colonnes: ['Nom', 'Tél'] })] }] })
const pontTable = (colonnes: Champs, suite: Champs = {}): Reponses => ({
  'EcranGenere.Lignes': lignes({ nom: 'LIGNE A', valeurs: ['LIGNE A', colonnes['Libellé'] ?? 'Lu', colonnes.Ville ?? 'Amiens'] }),
  'EcranGenere.Fiche': ficheLue({ Table: { Code: 'LIGNE A', 'Libellé': 'Lu', Ville: 'Amiens', ...colonnes }, Suite: { Note: '', Contacts: '', ...suite } }),
  'EcranGenere.Geste': () => refuse })
const ouvrirLigne = () => ouvrirFiche('Note')

// ---------------------------------------------------------------- les ecrans faits main

const ficheDemande = (plus: object = {}) => ({
  numero: 'D2', nom: 'Nom lu', libelle: 'Libellé lu', libelleEcran: '', dossier: '2020B00010', liaison: '', processus: 'IMMAT',
  processusLibelle: 'Immatriculation', etat: 'A', etatLibelle: 'Arrivée', enCours: false, enCoursPar: '', agent: '', creation: null, validation: null,
  etatsPossibles: [{ valeur: 'A', libelle: 'Arrivée' }, { valeur: 'Q', libelle: 'Qualifiée' }], processusModifiable: true, peutCorriger: true,
  empreinte: 'e1', saisieGardee: false, ...plus,
})
const panneauDemande = <PanneauModifier numero="D2" traitements={['IMMAT', 'MODIF']} libellesTraitements={['Immatriculation', 'Modification']} corrigee={() => {}} />
const pontDemande = (plus: object = {}, corriger: (...a: unknown[]) => unknown = () => refuse): Reponses => ({
  'EcranDemandes.Fiche': () => ({ mode: 'serveur', message: null, valeur: ficheDemande(plus) }), 'EcranDemandes.Corriger': corriger })

const acteur = (plus: object) => ({
  abrege: 'J1', civilite: 'MR', nom: 'NOM1', prenom: '', complementNom: '', adresse: '', tel: '', fax: '', mail: '', qualif: '', statut: '', chambre: '', section: '',
  debut: '', fin: null, bureau: '', nomCoffre: '', actif: true, type: 'Parquetier', siren: '', utilisateur: '', cle: 'Parquetier-1', ...plus })
const decision = (plus: object) => ({
  id: 1, numero: 'N1', affaire: 'AMITEL', delibere: true, typeDecision: '', sensGeneral: '', ressort: '', date: '', datePrevue: '', miseEnDelibere: '',
  prononce: '', avantDireDroit: '', contradictoire: '', executionProvisoire: '', debatsPublics: false, decisionPublique: false, mesureInstruction: false,
  documents: 0, mesures: [], ...plus })
const documentGed = (plus: object) => ({
  decision: 'Jugement', minute: '', instance: '2026J1', nature: 'Jugement', dateDecision: null, datePrevue: '', nbLies: 0, etat: 'En attente', statut: '', dossier: '',
  historiques: [], id: 'g1', typeEntite: 'Instance', codeEtat: 'A', reception: null, commentaire: '', motifRejet: '', document: null, codeNature: '', ...plus })
const modele = (plus: object = {}) => ({
  type: 'CA', libelleEcran: 'Certificat', sujet: 'Sujet lu', corpsHtml: false, expediteur: '[ADRESSE_MAIL_RCS]', reponse: null, copie: null, destinataireDefaut: null,
  reserveAmitel: false, envoiAutomatique: false, utilisableEnSaisie: true, lot1: true, lot2: false, inscription: false, comptabilite: false, ...plus })
const listeMail = (plus: object = {}) => ({ id: 7, code: 'MANDATAIRES', libelle: 'Mandataires', adresses: 'a@x.example', rcs: false, judiciaire: true, proprietaire: '*', actif: true, ...plus })
const pontMessagerie = (m: object, l: object = {}): Reponses => ({
  'EcranMessagerie.Ouvrir': () => ({ mode: 'serveur', message: null, greffe: '3801', voitReservesAmitel: false, modeles: [modele(m)], listes: [listeMail(l)], peutModifier: true,
    estAmitel: false, compte: 'x', dictionnaire: null, boites: { boites: [], habillageRegle: false, habillagePresent: false } }),
  'EcranMessagerie.Modele': () => ({ mode: 'serveur', message: null, apercu: { modele: modele(m), corps: 'Texte lu', expediteur: '', reponse: '', copie: '', destinataireDefaut: '',
    rendu: '', habille: false, valeursManquantes: [], listesParDefaut: [], signatureActive: false, signature: null } }),
  'EcranMessagerie.EnregistrerModele': () => ({ ok: false, message: 'Non.', vue: null, fiche: null }),
  'EcranMessagerie.EnregistrerListe': () => ({ ok: false, message: 'Non.', vue: null, fiche: null }) })

const CAS: Cas[] = [
  { nom: 'Fiche générée', ecran: <EcranGenere descripteur={dFiche} />, pont: (b) => pontFiche(b), ouvrir: ouvrirFiche,
    a: ['Nom', 'DUPONT', 'DURAND', 'DUPOND'], b: ['Ville', 'Amiens', 'Lille'], dit: 'DUPOND', enregistrer: 'Enregistrer', geste: 'EcranGenere.Geste',
    envoye: envoiGenere('Identité › Nom', 'Identité › Ville') },
  { nom: 'Référentiel, une colonne', ecran: <EcranGenere descripteur={dTable} />, pont: (b) => pontTable(b), ouvrir: ouvrirLigne,
    a: ['Libellé', 'Lu', 'Agent', 'Collègue'], b: ['Ville', 'Amiens', 'Lille'], dit: 'Collègue', enregistrer: 'Enregistrer', geste: 'EcranGenere.Geste',
    envoye: envoiGenere('Libellé', 'Ville') },
  { nom: 'Référentiel, un champ sous la ligne', ecran: <EcranGenere descripteur={dTable} />,
    pont: ({ Note = '', ...colonnes }) => pontTable(colonnes, { Note }), ouvrir: ouvrirLigne,
    a: ['Note', 'lue', 'agent', 'collègue'], b: ['Ville', 'Amiens', 'Lille'], dit: 'collègue', enregistrer: 'Enregistrer', geste: 'EcranGenere.Geste',
    envoye: envoiGenere('Suite › Note', 'Ville') },
  { nom: 'Demande', ecran: panneauDemande,
    pont: (b) => pontDemande({ dossier: b['N° du dossier affecté'], libelle: b['Libellé complet'], empreinte: `e ${JSON.stringify(b)}` }),
    ouvrir: () => screen.findByLabelText('Nom de la demande'),
    a: ['N° du dossier affecté', '2020B00010', '2020B00011', '2020B00012'], b: ['Libellé complet', 'Libellé lu', 'Libellé corrigé'], dit: '2020B00012',
    enregistrer: 'Enregistrer', geste: 'EcranDemandes.Corriger', envoye: ([c]) => [(c as Champs).dossier, (c as Champs).libelle] },
  { nom: 'Modèle de courriel', ecran: <EcranMessagerie />, pont: (b) => pontMessagerie({ sujet: b.Sujet, libelleEcran: b['Libellé écran'] }),
    ouvrir: () => screen.findByLabelText('Sujet'),
    a: ['Sujet', 'Sujet lu', 'Sujet agent', 'Sujet collègue'], b: ['Libellé écran', 'Certificat', 'Attestation'], dit: 'Sujet collègue', enregistrer: 'Enregistrer',
    geste: 'EcranMessagerie.EnregistrerModele', envoye: ([m]) => [(m as Champs).sujet, (m as Champs).libelleEcran] },
  { nom: 'Liste de distribution', ecran: <EcranMessagerie />,
    pont: (b) => pontMessagerie({}, { libelle: b['Libellé'], adresses: b['Adresses (une par ligne)'] }),
    ouvrir: async () => { await screen.findByLabelText('Sujet'); cliquer('Listes de distribution'); fireEvent.click(screen.getByText('MANDATAIRES').closest('tr')!) },
    a: ['Libellé', 'Mandataires', 'Mandataires du greffe', 'Les mandataires'], b: ['Adresses (une par ligne)', 'a@x.example', 'b@x.example'], dit: 'Les mandataires',
    enregistrer: 'Enregistrer', geste: 'EcranMessagerie.EnregistrerListe', envoye: ([l]) => [(l as Champs).libelle, (l as Champs).adresses] },
  { nom: 'Fiche client', ecran: <EcranFicheClient />,
    pont: (b) => ({
      'EcranFicheClient.Clients': () => ({ mode: 'serveur', message: null, total: 1, clients: [{ id: 7, compte: 'C', abrege: 'C7', nom: 'CLIENT 7', groupe: '', statut: '', type: '' }] }),
      'EcranFicheClient.Fiche': () => ({ mode: 'serveur', message: null, mouvements: [], contacts: [], fiche: { nom: 'CLIENT 7', nomBrut: 'CLIENT 7', prenom: '', mail: b['E-mail du client'],
        telPrincipal: b.Principal, telPortable: '', notes: '' } }),
      'EcranFicheClient.Enregistrer': () => refuse }),
    ouvrir: () => screen.findByLabelText('Principal'),
    a: ['Principal', '03 01', '03 02', '03 03'], b: ['E-mail du client', 'a@x.example', 'b@x.example'], dit: '03 03', enregistrer: 'Valider la fiche',
    geste: 'EcranFicheClient.Enregistrer', envoye: ([, c]) => [(c as Champs).telPrincipal, (c as Champs).mail] },
  { nom: 'Acteurs', ecran: <EcranActeurs />,
    pont: (b) => ({ 'EcranActeurs.Acteurs': () => ({ mode: 'serveur', message: null, total: 1, acteurs: [acteur({ tel: b['Téléphone'], fax: b.Fax })] }),
      'EcranActeurs.EnregistrerCoordonnees': () => refuse }),
    ouvrir: async () => fireEvent.click((await screen.findAllByText('MR NOM1'))[0]!),
    a: ['Téléphone', '01', '02', '03'], b: ['Fax', '11', '12'], dit: '03', enregistrer: 'Enregistrer les coordonnées', geste: 'EcranActeurs.EnregistrerCoordonnees',
    envoye: ([, tel, fax]) => [tel, fax] },
  { nom: 'Document de la GED', ecran: <EcranGedJud ouvrirDossier={() => {}} />,
    pont: (b) => ({ 'EcranGedJud.Documents': () => ({ mode: 'serveur', message: null, total: 1, lignes: [documentGed({ commentaire: b['Libellé'], codeNature: b['Nature doc GED'] })] }),
      'EcranGedJud.Etats': () => ({ etats: [{ code: 'A', libelle: 'En attente' }, { code: 'V', libelle: 'Validé' }] }),
      'EcranGedJud.Natures': () => ({ etats: [{ code: 'JGT', libelle: 'Jugement' }, { code: 'ORD', libelle: 'Ordonnance' }] }), 'EcranGedJud.Modifier': () => refuse }),
    ouvrir: async () => { fireEvent.click((await screen.findAllByText('2026J1'))[0]!.closest('tr')!); fireEvent.click(await screen.findByRole('button', { name: 'Modifier le document' })) },
    a: ['Libellé', 'lu', 'agent', 'collègue'], b: ['Nature doc GED', 'JGT', 'ORD'], dit: 'collègue', enregistrer: 'Enregistrer', geste: 'EcranGedJud.Modifier',
    envoye: ([, , , commentaire, nature]) => [commentaire, nature] },
  { nom: 'Rédaction', ecran: <EcranRedaction />,
    pont: (b) => ({ 'EcranRedaction.Decisions': () => ({ mode: 'serveur', message: null, decisions: [decision({ ressort: b.Ressort === 'D' ? 'Dernier ressort' : 'Premier ressort',
        datePrevue: b['Date prévue']!.split('-').reverse().join('/') })] }),
      'EcranRedaction.Listes': () => ({ listes: [{ champ: 'Ressort', obligatoire: false, valeurs: [{ valeur: 'P', libelle: 'Premier ressort' }, { valeur: 'D', libelle: 'Dernier ressort' }] }] }),
      'EcranRedaction.Valider': () => refuse }),
    ouvrir: async () => fireEvent.click(await screen.findByRole('button', { name: 'Modifier la décision' })),
    a: ['Date prévue', '2027-01-01', '2027-02-02', '2027-03-03'], b: ['Ressort', 'P', 'D'], dit: '03/03/2027', enregistrer: 'Valider', geste: 'EcranRedaction.Valider',
    envoye: ([, c]) => [(c as Champs)['Date prévue'], (c as Champs).Ressort] },
]

describe.each(CAS)('$nom', ({ ecran, pont, ouvrir, a: [a, base, agent, collegue], b: [b, baseB, collegueB], dit, enregistrer, geste, envoye }) => {
  const depart = { [a]: base, [b]: baseB }
  /** La saisie de l'agent sur `a`, le programme ferme, puis rouvert sur ce que la base dit maintenant. */
  const rouvrirSur = async (apres: Champs, ancienne = false) => {
    const poste = programme(ecran)
    poste.ouvrir(pont(depart))
    await ouvrir()
    await paraitre(a, base)
    saisir(a, agent)
    const { pont: p } = poste.ouvrir(pont({ ...depart, ...apres }), ancienne ? sansValeurDAvant : undefined)
    return { poste, p }
  }

  it('même champ changé des deux côtés : signalé, rien ne part ; « Garder la mienne » l’envoie', async () => {
    const { poste, p } = await rouvrirSur({ [a]: collegue })
    await waitFor(() => expect(signale()).toHaveLength(1))
    expect(signale()[0]).toContain(`Changé entre-temps : la base dit « ${dit} »`)
    expect(valeur(a)).toBe(agent)
    expect(champ(a).getAttribute('aria-invalid')).toBe('true')
    expect(document.getElementById(champ(a).getAttribute('aria-describedby')!)!.textContent).toContain(dit)
    expect(screen.getAllByRole('alert').some((e) => /^1 champ a changé/.test(e.textContent ?? ''))).toBe(true)
    cliquer(enregistrer)
    await waitFor(() => expect(document.activeElement).toBe(champ(a)))
    expect(appels(p, geste)).toEqual([])
    cliquer(`Garder la mienne : ${a}`)
    expect(signale()).toEqual([])
    expect(document.activeElement).toBe(champ(a))
    expect(valeur(a)).toBe(agent)
    cliquer(enregistrer)
    await waitFor(() => expect(appels(p, geste)).toHaveLength(1))
    expect(envoye(appels(p, geste)[0]!)[0]).toBe(agent)
    // Le choix est garde : rouvert sur la meme base, plus rien a choisir ; changee encore, elle se redit.
    poste.ouvrir(pont({ ...depart, [a]: collegue }))
    await paraitre(a, agent)
    expect(signale()).toEqual([])
    poste.ouvrir(pont(depart))
    await waitFor(() => expect(signale()).toHaveLength(1))
    cliquer(`Prendre celle de la base : ${a}`)
    expect(valeur(a)).toBe(base)
    expect(poste.garde()).toBeNull()
  })

  it('« Prendre celle de la base » : la valeur du collègue, plus rien à enregistrer', async () => {
    const { poste, p } = await rouvrirSur({ [a]: collegue })
    await waitFor(() => expect(signale()).toHaveLength(1))
    cliquer(`Prendre celle de la base : ${a}`)
    expect(valeur(a)).toBe(collegue)
    expect(signale()).toEqual([])
    expect(poste.garde()).toBeNull()
    expect(appels(p, geste)).toEqual([])
  })

  it('un autre champ changé par le collègue : conservé, sans signalement', async () => {
    const { p } = await rouvrirSur({ [b]: collegueB })
    await paraitre(a, agent)
    await paraitre(b, collegueB)
    expect(signale()).toEqual([])
    cliquer(enregistrer)
    await waitFor(() => expect(appels(p, geste)).toHaveLength(1))
    const [envoyeA, envoyeB] = envoye(appels(p, geste)[0]!)
    expect(envoyeA).toBe(agent)
    expect([undefined, collegueB]).toContain(envoyeB)
  })

  it('la même valeur des deux côtés : rien à choisir', async () => {
    await rouvrirSur({ [a]: agent })
    await paraitre(a, agent)
    expect(signale()).toEqual([])
  })

  it('une saisie gardée sans la valeur d’avant revient, sans signalement', async () => {
    await rouvrirSur({ [a]: collegue }, true)
    await paraitre(a, agent)
    expect(signale()).toEqual([])
  })
})

describe('Fiche générée, en plus', () => {
  it('le champ croisé est dans une autre section : Enregistrer, Vérifier et un geste nommé y mènent, rien ne part', async () => {
    const poste = programme(<EcranGenere descripteur={dFiche} />)
    poste.ouvrir(pontFiche({ Nom: 'DUPONT', Ville: 'Amiens' }, { Du: '2027-01-01' }))
    await ouvrirFiche()
    saisir('Du', '2027-02-02')
    const { pont: p } = poste.ouvrir(pontFiche({ Nom: 'DUPONT', Ville: 'Amiens' }, { Du: '2027-03-03' }))
    await waitFor(() => expect(signale()[0]).toContain('« 03/03/2027 »'))
    for (const geste of ['Enregistrer', 'Vérifier', 'Copier']) {
      fireEvent.click(screen.getByRole('button', { name: /^1\s*Identité/ }))
      cliquer(geste)
      await waitFor(() => expect(document.activeElement).toBe(champ('Du')))
      expect(champ('Du').closest('section')!.hidden).toBe(false)
    }
    expect([...appels(p, 'EcranGenere.Geste'), ...appels(p, 'EcranGenere.Verifier')]).toEqual([])
  })

  it('un champ que la fiche ne montre plus : le choix se fait en tête', async () => {
    const poste = programme(<EcranGenere descripteur={dFiche} />)
    poste.ouvrir(pontFiche({ Nom: 'DUPONT' }, { Clos: 'oui', Motif: 'lu' }))
    await ouvrirFiche()
    fireEvent.click(champ('Clos'))   // decochee : son motif se vide, cache
    poste.ouvrir(pontFiche({ Nom: 'DUPONT' }, { Clos: 'oui', Motif: 'collègue' }))
    await waitFor(() => expect(signale()).toHaveLength(1))
    cliquer('Enregistrer')
    await waitFor(() => expect(document.activeElement).toBe(bouton('Garder la mienne : Motif')))
    cliquer('Garder la mienne : Motif')
    expect(signale()).toEqual([])
  })

  it('une liste entière (« Lignes » d’une pièce comptable) suit la même règle', async () => {
    const piece = (...l: Champs[]) => JSON.stringify(l)
    const un = { id: '1', Compte: '411', 'Débit': '10' }
    const base = (l: string) => pontFiche({ Nom: 'P1' }, { Lignes: l })
    const poste = programme(<EcranGenere descripteur={dFiche} />)
    poste.ouvrir(base(piece(un)))
    await ouvrirFiche()
    saisir('Débit 1', '20')
    // La meme liste, ecrite autrement par le serveur : rien n'a change.
    poste.ouvrir(base('[ {"id":"1", "Compte":"411", "D\\u00e9bit":"10"} ]'))
    await paraitre('Débit 1', '20')
    expect(signale()).toEqual([])
    const { pont: p } = poste.ouvrir(base(piece({ ...un, 'Débit': '30' }, { id: '2', Compte: '706', 'Débit': '5' })))
    await waitFor(() => expect(signale()[0]).toContain('« 411 · 30 ; 706 · 5 »'))
    cliquer('Enregistrer')
    expect(appels(p, 'EcranGenere.Geste')).toEqual([])
    cliquer('Prendre celle de la base : Lignes')
    expect([valeur('Débit 1'), valeur('Débit 2')]).toEqual(['30', '5'])
    expect(poste.garde()).toBeNull()
  })
})

describe('Référentiel, une liste éditable', () => {
  const contacts = (...l: Champs[]) => ({ Contacts: JSON.stringify(l) })
  const un = { id: '1', Nom: 'DUPONT', 'Tél': '01' }, deux = { id: '2', Nom: 'MARTIN', 'Tél': '02' }
  const rouvrir = async (...apres: Champs[]) => {
    const poste = programme(<EcranGenere descripteur={dTable} />)
    poste.ouvrir(pontTable({}, contacts(un, deux)))
    await ouvrirLigne()
    saisir('Tél 1', '99')
    fireEvent.click(screen.getAllByRole('button', { name: 'Retirer' })[1]!)
    const { pont: p } = poste.ouvrir(pontTable({}, contacts(...apres)))
    await waitFor(() => champ('Tél 1'))
    return { poste, p }
  }

  it('la même cellule changée, ou la ligne retirée corrigée : signalé ; prendre celle de la base ne perd que cela', async () => {
    const { poste, p } = await rouvrir({ ...un, 'Tél': '55' }, deux)
    await waitFor(() => expect(signale()[0]).toContain('« DUPONT · 55 »'))
    cliquer('Enregistrer')
    expect(appels(p, 'EcranGenere.Geste')).toEqual([])
    cliquer('Prendre celle de la base : Contacts')
    expect(valeur('Tél 1')).toBe('55')
    expect(screen.queryByLabelText('Tél 2')).toBeNull()   // le retrait de MARTIN reste
    const { pont: p2 } = poste.ouvrir(pontTable({}, contacts({ ...un, 'Tél': '55' }, { ...deux, 'Tél': '77' })))
    await waitFor(() => expect(signale()[0]).toContain('« MARTIN · 77 »'))
    cliquer('Garder la mienne : Contacts')
    expect(signale()).toEqual([])
    cliquer('Enregistrer')
    await waitFor(() => expect(appels(p2, 'EcranGenere.Geste')).toHaveLength(1))
  })

  it('une autre cellule de la ligne : conservée, sans signalement', async () => {
    await rouvrir({ ...un, Nom: 'DUPOND' }, deux)
    await waitFor(() => expect([valeur('Nom 1'), valeur('Tél 1')]).toEqual(['DUPOND', '99']))
    expect(signale()).toEqual([])
  })
})

describe('Demande, en plus', () => {
  it('l’empreinte a changé pendant que l’agent corrige : refusé, la demande est relue et le champ croisé se dit', async () => {
    let enBase: object = {}
    const corriger = vi.fn((c: unknown) => ({ fait: (c as Champs).empreinte === 'e2', message: 'La demande D2 a été ouverte ou modifiée.' }))
    const poste = programme(panneauDemande)
    poste.ouvrir({ 'EcranDemandes.Fiche': () => ({ mode: 'serveur', message: null, valeur: ficheDemande(enBase) }), 'EcranDemandes.Corriger': (c) => corriger(c) })
    await screen.findByLabelText('Nom de la demande')
    saisir('Nom de la demande', 'Nom agent')
    enBase = { nom: 'Nom collègue', libelle: 'Libellé collègue', empreinte: 'e2' }
    cliquer('Enregistrer')
    await waitFor(() => expect(signale()[0]).toContain('« Nom collègue »'))
    expect(valeur('Libellé complet')).toBe('Libellé collègue')
    cliquer('Enregistrer')
    expect(corriger).toHaveBeenCalledTimes(1)
    cliquer('Garder la mienne : Nom de la demande')
    cliquer('Enregistrer')
    await waitFor(() => expect(corriger).toHaveBeenLastCalledWith(expect.objectContaining({ empreinte: 'e2', nom: 'Nom agent', libelle: 'Libellé collègue' })))
    await waitFor(() => expect(poste.garde()).toBeNull())
  })

  it('l’état choisi n’est plus permis : l’agent lit ce qu’il avait choisi, jusqu’à ce qu’il le dise lu', async () => {
    const poste = programme(panneauDemande)
    poste.ouvrir(pontDemande())
    await screen.findByLabelText('Nom de la demande')
    saisir('État de la demande', 'Q')
    const validee = pontDemande({ etat: 'V', etatLibelle: 'Validée', etatsPossibles: [{ valeur: 'V', libelle: 'Validée' }], processusModifiable: false })
    poste.ouvrir(validee)
    await screen.findByText(/Vous aviez choisi « Qualifiée » \(État de la demande\)/)
    expect(valeur('État de la demande')).toBe('V')
    expect(signale()).toEqual([])
    poste.ouvrir(validee)   // ferme sans l'avoir lu : il le relit
    await screen.findByText(/Vous aviez choisi/)
    cliquer('J’ai compris')
    expect(screen.queryByText(/Vous aviez choisi/)).toBeNull()
    expect(poste.garde()).toBeNull()
  })
})
