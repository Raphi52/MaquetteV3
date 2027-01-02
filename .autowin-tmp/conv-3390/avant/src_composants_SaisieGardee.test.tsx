import { afterEach, describe, expect, it, vi } from 'vitest'
import { act, cleanup, fireEvent, render, screen, waitFor } from '@testing-library/react'
import { Application, type GestePlanIle } from './Application'
import { EcranFicheClient } from '../ecrans/EcranFicheClient'
import { EcranGenere } from '../ecrans/EcranGenere'
import { EcranRedaction } from '../ecrans/EcranRedaction'
import { dossier, proc, vueApplication } from '../test/plan'
import { contexteDossier } from '../test/dossier'
import { installerFauxPont, retirerFauxPont } from '../test/faux-pont'
import type { DescripteurEcranVue, OngletBarreVue, ProcVue, VueApplication } from '../plan/types'

// UNE SAISIE COMMENCEE NE SE PERD PAS (22/12/2026, conv-3074 : « quand les utilisateurs commencent a saisir et qu'ils retournent sur ce
// qu'ils ont commence a remplir ils perdent rien »). Les ecrans sont les VRAIS, la page est l'application entiere ; seul le C# est simule.

const resultat = (partiel: Record<string, unknown>) =>
  ({ fait: false, message: '', sansEcrivain: false, ids: [], ...partiel })

const onglet = (code: string, libelle: string, partiel: Partial<OngletBarreVue> = {}): OngletBarreVue =>
  ({ code, libelle, actif: false, detache: false, glisse: false, verbe: null, ...partiel })

const champ = (libelle: string) => ({ libelle, type: 'Texte' as const, options: [] })
const descripteur = (partiel: Partial<DescripteurEcranVue> = {}): DescripteurEcranVue => ({
  code: 'ECRAN_TEST', titre: 'Créer une instance', forme: 'Saisie', sujet: 'instances', recherche: 'Chercher', criteres: [],
  valider: 'Valider', rang: 1, etats: [], groupes: ['Instances'], marches: [], colonnes: [], parametres: [], gestes: [], parLot: false,
  sections: [{ titre: 'Demandeur', consigne: '', obligatoire: false, champs: [champ('Nom'), champ('Ville')] }],
  lignes: [], ...partiel,
} as DescripteurEcranVue)
const ecran = (d: DescripteurEcranVue, partiel: Partial<ProcVue['ecran']> = {}): ProcVue =>
  proc({ code: d.code, libelle: d.titre, ecran: { ...proc().ecran, descripteur: d, ...partiel } })

const base = (lignes: unknown[] = []) => ({ mode: 'base', message: null, greffe: '3801', lignes, exemples: [] })
const accueil = (onglets: OngletBarreVue[] = []): VueApplication => vueApplication({ barre: true, onglets, proc: null })

function ouvrir(vue: VueApplication, reponses: Parameters<typeof installerFauxPont>[0] = {}) {
  const pont = installerFauxPont({ 'EcranAide.AOuvrirAuDemarrage': () => null, 'EcranGenere.Lignes': () => base(), ...reponses })
  const plan = vi.fn<(g: GestePlanIle) => Promise<unknown>>(() => Promise.resolve(null))
  const geste = vi.fn()
  const r = render(<Application vue={vue} geste={geste} plan={plan} />)
  // Une vue du C# posterieure au dernier geste parti : plus ancienne, la page l'ignorerait.
  const montrer = (v: VueApplication) =>
    r.rerender(<Application vue={{ ...v, geste: plan.mock.calls.length }} geste={geste} plan={plan} />)
  const saisies = () => plan.mock.calls.map(([g]) => g).filter((g) => g.nom === 'saisiesEnCours').map((g) => g.valeur)
  return { ...r, montrer, pont, plan, saisies }
}
/** Les champs de l'ecran MONTRE : un ecran garde en reserve reste dans la page, cache. */
const montres = () => screen.getAllByRole('textbox') as HTMLInputElement[]
const champMontre = (libelle: string) => montres().find((e) => e.getAttribute('aria-label') === libelle)!
const saisir = (libelle: string, value: string) => fireEvent.change(champMontre(libelle), { target: { value } })
const valeur = (libelle: string) => champMontre(libelle).value
const pret = () => waitFor(() => expect(champMontre('Nom')).toBeTruthy())

afterEach(() => { cleanup(); retirerFauxPont() })

describe('Une saisie commencée ne se perd pas', () => {
  const creer = ecran(descripteur())
  const ouvert = (p: ProcVue) => vueApplication({ barre: true, onglets: [onglet(p.code, p.libelle, { actif: true })], proc: p })

  it('onglet ferme puis écran rouvert : la saisie est la, et l\'agent peut repartir a vidé', async () => {
    const { montrer } = ouvrir(ouvert(creer))
    await pret()
    saisir('Nom', 'SCI DU PARC')
    saisir('Ville', 'Amiens')
    montrer(accueil())
    montrer(ouvert(creer))
    await pret()
    expect(valeur('Nom')).toBe('SCI DU PARC')
    expect(valeur('Ville')).toBe('Amiens')
    fireEvent.click(screen.getByRole('button', { name: 'Repartir à vide' }))
    await pret()
    expect(valeur('Nom')).toBe('')
    expect(screen.queryByRole('button', { name: 'Repartir à vide' })).toBeNull()
  })

  it('rien de saisi : l\'écran rouvert est neuf, comme avant', async () => {
    const { montrer, pont } = ouvrir(ouvert(creer))
    await pret()
    montrer(accueil())
    montrer(ouvert(creer))
    await pret()
    expect(screen.queryByRole('button', { name: 'Repartir à vide' })).toBeNull()
    expect(pont.appels.mock.calls.filter(([n]) => n === 'EcranGenere.Lignes')).toHaveLength(2)
  })

  it('saisie créée : elle est finie, l\'écran rouvert repart a vidé', async () => {
    const { montrer } = ouvrir(ouvert(creer), { 'EcranGenere.Geste': () => resultat({ fait: true, message: 'Creee.' }) })
    await pret()
    saisir('Nom', 'SCI DU PARC')
    await waitFor(() => { fireEvent.click(screen.getByRole('button', { name: 'Créer' })); expect(screen.getByRole('button', { name: 'Nouvelle saisie' })).toBeTruthy() })
    montrer(accueil())
    montrer(ouvert(creer))
    await pret()
    expect(valeur('Nom')).toBe('')
    expect(screen.queryByRole('button', { name: 'Repartir à vide' })).toBeNull()
  })

  it('revenue puis enregistrée : la saisie suivante n\'est pas annoncée comme revenue', async () => {
    const { montrer } = ouvrir(ouvert(creer), { 'EcranGenere.Geste': () => resultat({ fait: true, message: 'Creee.' }) })
    await pret()
    saisir('Nom', 'SCI DU PARC')
    montrer(accueil())
    montrer(ouvert(creer))
    await pret()
    expect(screen.getByRole('button', { name: 'Repartir à vide' })).toBeTruthy()
    fireEvent.click(screen.getByRole('button', { name: 'Créer' }))
    fireEvent.click(await screen.findByRole('button', { name: 'Nouvelle saisie' }))
    saisir('Nom', 'SCI DU LAC')
    expect(screen.queryByRole('button', { name: 'Repartir à vide' })).toBeNull()
  })

  it('un écran qui ne suit pas l\'affaire garde sa saisie, qu\'on le rouvre du menu ou d\'un dossier', async () => {
    const { montrer } = ouvrir(ouvert(ecran(descripteur(), { dossier: contexteDossier({ vise: false }) })))
    await pret()
    saisir('Nom', 'SCI DU PARC')
    montrer(ouvert(creer))
    expect(valeur('Nom')).toBe('SCI DU PARC')
  })

  it('un écran généré ouvert SUR un dossier garde une saisie par dossier : une autre ne la remplace pas, le même la retrouve (conv-3132)', async () => {
    const pour = (numero: string) => ouvert(ecran(descripteur(), { dossier: contexteDossier({ numero, champ: 'Demandeur › Ville' }) }))
    const { montrer } = ouvrir(pour('2022B00004'))
    await pret()
    expect(valeur('Ville')).toBe('2022B00004')
    saisir('Nom', 'SCI DU PARC')
    montrer(pour('1995B00907'))
    await waitFor(() => expect(valeur('Ville')).toBe('1995B00907'))
    expect(valeur('Nom')).toBe('')
    montrer(pour('2022B00004'))
    await waitFor(() => expect(valeur('Nom')).toBe('SCI DU PARC'))
    expect(valeur('Ville')).toBe('2022B00004')
  })

  it('le C# sait quels onglets portent une saisie en cours, et quand elle est finie', async () => {
    const { saisies } = ouvrir(ouvert(creer), { 'EcranGenere.Geste': () => resultat({ fait: true, message: 'Creee.' }) })
    await pret()
    expect(saisies()).toEqual([])
    saisir('Nom', 'SCI')
    saisir('Nom', 'SCI DU')
    expect(saisies()).toEqual([['ECRAN_TEST']])
    await waitFor(() => { fireEvent.click(screen.getByRole('button', { name: 'Créer' })); expect(saisies()).toEqual([['ECRAN_TEST'], []]) })
  })
})

// Un ecran fait main : ses zones « À saisir » sont dans le panneau des criteres, a cote de sa recherche.
describe('Un écran fait main (Encaissements)', () => {
  const pour = (numero: string | null) => proc({ code: 'PROC_ENCAISS', libelle: 'Encaissements',
    ecran: { ...proc().ecran, dossier: numero === null ? null : { ...contexteDossier(), numero } } })
  const ouvert = (numero: string | null) =>
    vueApplication({ barre: true, onglets: [onglet('PROC_ENCAISS', 'Encaissements', { actif: true })], proc: pour(numero) })
  const depart = { mode: 'serveur', montant: 10, payeur: 'SCI', adresseRecu: '1 rue', modes: [{ code: 'CH', libelle: 'Chèque' }],
    ventilations: [{ identifiant: 'V1', idAffaire: 1, idClient: 1, client: 'SCI', abrege: 'SCI', affaire: 'A', montant: 10, solde: 10 }] }
  const reponses = { 'EcranEncaissements.DateDuJour': () => '2026-12-22', 'EcranEncaissements.Depart': () => depart }
  const commentaire = () => screen.getAllByRole('textbox', { name: 'Commentaire' })[0] as HTMLTextAreaElement
  const noter = (value: string) => fireEvent.change(commentaire(), { target: { value } })

  it('ouvert pour une autre affaire, puis retour a la première : chacune garde la sienne', async () => {
    const { montrer } = ouvrir(ouvert('004176'), reponses)
    noter('pour 004176')
    montrer(ouvert('004151'))
    expect(commentaire().value).toBe('')
    noter('pour 004151')
    montrer(ouvert('004176'))
    expect(commentaire().value).toBe('pour 004176')
    montrer(accueil())
    montrer(ouvert('004151'))
    expect(commentaire().value).toBe('pour 004151')
  })

  it('rien n\'est annonce avant que le champ ait reçu la lettre : redessiner entre-temps l\'effacerait', async () => {
    // Dans un navigateur, React redessine entre la descente d'un evenement (capture) et sa remontee : une saisie notee des la descente
    // rendait au champ sa valeur d'avant, et chaque lettre tapee disparaissait (vu sur le bureau cache, 22/12/2026). jsdom enchaine les
    // deux sans redessiner : on verifie donc le moment de l'annonce.
    const { saisies } = ouvrir(ouvert(null), reponses)
    const champ = commentaire()
    const pendant: unknown[] = []
    champ.addEventListener('input', () => pendant.push(...saisies()), true)
    Object.getOwnPropertyDescriptor(HTMLTextAreaElement.prototype, 'value')!.set!.call(champ, 'c')
    fireEvent(champ, new InputEvent('input', { bubbles: true, data: 'c' }))
    expect(pendant).toEqual([])
    expect(saisies()).toEqual([['PROC_ENCAISS']])
    expect(commentaire().value).toBe('c')
  })

  it('champ efface, ou encaissement enregistre : plus rien à garder', async () => {
    const { montrer, saisies } = ouvrir(ouvert(null), { ...reponses, 'EcranEncaissements.Enregistrer': () => resultat({ fait: true, message: 'Encaisse.' }) })
    await waitFor(() => expect(screen.getAllByText('SCI').length).toBeGreaterThan(0))
    noter('cheque')
    expect(saisies().at(-1)).toEqual(['PROC_ENCAISS'])
    noter('')
    expect(saisies().at(-1)).toEqual([])
    noter('cheque')
    fireEvent.click(screen.getByRole('button', { name: /Emettre un recu/ }))
    fireEvent.click(await screen.findByRole('button', { name: /^Valider/ }))
    await waitFor(() => expect(saisies().at(-1)).toEqual([]))
    montrer(accueil())
    montrer(ouvert(null))
    expect(commentaire().value).toBe('')
  })

  it('un refus garde la saisie', async () => {
    const { saisies } = ouvrir(ouvert(null), { ...reponses, 'EcranEncaissements.Enregistrer': () => resultat({ message: 'Refuse.' }) })
    await waitFor(() => expect(screen.getAllByText('SCI').length).toBeGreaterThan(0))
    noter('cheque')
    fireEvent.click(await screen.findByRole('button', { name: /^Valider/ }))
    await screen.findByText(/Refuse\./)
    expect(saisies()).toEqual([['PROC_ENCAISS']])
  })

  it('chercher n\'est pas saisir : un filtre de liste ne garde pas l\'écran', () => {
    const { container, saisies } = ouvrir(ouvert(null), reponses)
    fireEvent.change(container.querySelector('.rig-lm-tete input')!, { target: { value: 'SCI' } })
    expect(saisies()).toEqual([])
  })
})

describe('Une fiche commencée puis quittée pour une autre', () => {
  const d = descripteur({ forme: 'Fiche', titre: 'Corriger une affaire', criteres: [] })
  const lignes = ['A', 'B'].map((id) => ({ nom: 'Affaire ' + id, precisions: '', groupe: 'Instances', etat: 'AFaire', id }))
  const fiche = (id: string) => ({ mode: 'base', message: null, fiche: {
    procedure: 'ECRAN_TEST', id, nom: 'Affaire ' + id, lectureSeule: false, motif: null,
    sections: [{ titre: 'Demandeur', champs: ['Nom', 'Ville'].map((libelle) => ({ libelle, valeur: libelle + ' ' + id, modifiable: true, colonnes: [], lignes: [] })) }],
  } })
  const p = ecran(d)
  const vue = vueApplication({ barre: true, onglets: [onglet(p.code, p.libelle, { actif: true })], proc: p })
  const reponses = { 'EcranGenere.Lignes': () => base(lignes), 'EcranGenere.Fiche': (_c: unknown, _g: unknown, id: unknown) => fiche(String(id)) }
  const entrer = async (nom: string) => {
    fireEvent.doubleClick((await screen.findAllByText(nom))[0]!.closest('tr')!)
    await waitFor(() => expect(valeur('Ville')).toBe('Ville ' + nom.slice(-1)))
  }
  const retour = () => fireEvent.click(screen.getByRole('button', { name: /Résultats/ }))

  it('chaque fiche retrouve sa saisie ; « Abandonner la saisie » remet les valeurs de la base', async () => {
    ouvrir(vue, reponses)
    await entrer('Affaire A')
    saisir('Nom', 'corrige A')
    retour()
    await entrer('Affaire B')
    expect(valeur('Nom')).toBe('Nom B')
    saisir('Nom', 'corrige B')
    retour()
    await entrer('Affaire A')
    expect(valeur('Nom')).toBe('corrige A')
    fireEvent.click(screen.getByRole('button', { name: 'Abandonner la saisie' }))
    expect(valeur('Nom')).toBe('Nom A')
    retour()
    await entrer('Affaire B')
    expect(valeur('Nom')).toBe('corrige B')
  })

  it('une fiche enregistrée est finie, celle commencée a cote reste en cours', async () => {
    const { montrer, saisies } = ouvrir(vue, { ...reponses, 'EcranGenere.Geste': () => resultat({ fait: true, message: 'Enregistre.' }) })
    await entrer('Affaire A')
    saisir('Nom', 'corrige A')
    retour()
    await entrer('Affaire B')
    saisir('Nom', 'corrige B')
    fireEvent.click(screen.getByRole('button', { name: 'Enregistrer' }))
    await screen.findByText('Enregistre.')
    expect(saisies().at(-1)).toEqual(['ECRAN_TEST'])
    montrer(accueil())
    montrer(vue)
    retour()
    await entrer('Affaire A')
    expect(valeur('Nom')).toBe('corrige A')
  })
})

describe('Une affaire quittée', () => {
  const affaire = (numero: string) => vueApplication({
    barre: true, dossier: dossier({ numero }), proc: null, onglets: [onglet('AFFAIRE:' + numero, numero, { actif: true })],
  })

  it('le message commence dans le Fil revient avec son affaire, et ne passe pas dans une autre', () => {
    const { montrer, saisies } = ouvrir(affaire('004176'))
    const fil = () => screen.getByLabelText('Écrire au fil') as HTMLTextAreaElement
    fireEvent.change(fil(), { target: { value: 'rappeler le greffe' } })
    expect(saisies().at(-1)).toEqual(['AFFAIRE:004176'])
    montrer(affaire('004151'))
    expect(fil().value).toBe('')
    montrer(accueil())
    montrer(affaire('004176'))
    expect(fil().value).toBe('rappeler le greffe')
    fireEvent.keyDown(fil(), { key: 'Enter' })
    expect(fil().value).toBe('')
    expect(saisies().at(-1)).toEqual([])
  })
})

// Changer d'objet SANS quitter l'ecran : chacun retrouve ce qu'on y a commence.
describe('Le même écran, un autre objet, puis retour', () => {
  afterEach(() => { cleanup(); retirerFauxPont() })

  it('Rédaction : la modification d\'une décision ne passe pas sous une autre, et l\'attend', async () => {
    const decision = (id: number, affaire: string) => ({
      id, numero: '2026J0012' + id, affaire, delibere: true, typeDecision: '', sensGeneral: '', ressort: '', date: '', datePrevue: '',
      miseEnDelibere: '', prononce: '', avantDireDroit: '', contradictoire: '', executionProvisoire: '', debatsPublics: false,
      decisionPublique: false, mesureInstruction: false, documents: 0, mesures: [],
    })
    const pont = installerFauxPont({
      'EcranRedaction.Decisions': () => ({ decisions: [decision(1, 'AMITEL'), decision(2, 'MARTIN')], mode: 'serveur', message: null }),
      'EcranRedaction.Listes': () => ({ listes: [{ champ: 'Ressort', obligatoire: false, valeurs: [{ valeur: 'P', libelle: 'Premier ressort' }] }] }),
      'EcranRedaction.Valider': () => resultat({ fait: true, message: 'Ecrite.' }),
    })
    render(<EcranRedaction />)
    fireEvent.click(await screen.findByRole('button', { name: 'Modifier la décision' }))
    fireEvent.change(screen.getByRole('combobox', { name: 'Ressort' }), { target: { value: 'P' } })
    fireEvent.click(screen.getByRole('button', { name: '2026J00122 — MARTIN' }))
    expect(screen.queryByRole('button', { name: 'Valider' })).toBeNull()
    fireEvent.click(screen.getByRole('button', { name: '2026J00121 — AMITEL' }))
    expect((screen.getByRole('combobox', { name: 'Ressort' }) as HTMLSelectElement).value).toBe('P')
    fireEvent.click(screen.getByRole('button', { name: 'Valider' }))
    await screen.findByText('Ecrite.')
    expect(pont.appels).toHaveBeenCalledWith('EcranRedaction.Valider', 1, expect.objectContaining({ Ressort: 'P' }))
  })

  it('Fiche client : chaque client garde ses champs changes, jusqu\'a « Abandonner la saisie »', async () => {
    const client = (id: number, nom: string) => ({ id, compte: 'C' + id, abrege: nom, nom, groupe: '', statut: 'Actif', type: '' })
    installerFauxPont({
      'EcranFicheClient.Clients': () => ({ mode: 'serveur', message: null, total: 2, clients: [client(7, 'CLA'), client(8, 'CLB')] }),
      'EcranFicheClient.Fiche': (id: unknown) => ({ mode: 'serveur', message: null, mouvements: [], contacts: [],
        fiche: { nom: id === 7 ? 'CLA' : 'CLB', nomBrut: id === 7 ? 'CLA' : 'CLB', prenom: '', mail: '', telPrincipal: '', telPortable: '', notes: '' } }),
    })
    render(<EcranFicheClient />)
    const raison = () => screen.getByLabelText('Raison sociale') as HTMLInputElement
    const choisir = async (id: string, nom: string) => {
      fireEvent.change(screen.getByLabelText('Choisir un client'), { target: { value: id } })
      await waitFor(() => expect(raison().value).toBe(nom))
    }
    await waitFor(() => expect(raison().value).toBe('CLA'))
    fireEvent.change(raison(), { target: { value: 'CLA RENOMMEE' } })
    await choisir('8', 'CLB')
    await choisir('7', 'CLA RENOMMEE')
    fireEvent.click(screen.getByRole('button', { name: 'Abandonner la saisie' }))
    expect(raison().value).toBe('CLA')
  })

  const table = descripteur({ forme: 'Referentiel', titre: 'Codes', groupes: ['Codes'], colonnes: [champ('Code'), champ('Libellé')] })
  const codes = ['A', 'B'].map((id) => ({ nom: id, precisions: '', groupe: 'Codes', etat: 'AFaire', id, valeurs: [id, 'Libellé ' + id] }))
  const fiche = (id: unknown) => ({ mode: 'base', message: null, fiche: { procedure: 'ECRAN_TEST', id, nom: id, lectureSeule: false, motif: null,
    sections: [{ titre: 'Demandeur', champs: [['Code', id], ['Libellé', 'Libellé ' + String(id)]].map(([libelle, v]) => ({ libelle, valeur: v, modifiable: true, colonnes: [], lignes: [] })) }] } })
  const libelleDe = () => screen.getByLabelText('Libellé') as HTMLInputElement
  const modifier = async (nom: string) => {
    fireEvent.doubleClick(screen.getByRole('checkbox', { name: 'Cocher ' + nom }).closest('tr')!)
    await waitFor(() => expect(libelleDe()).toBeTruthy())
  }

  it('Table de référence : une ligne quittée pour une autre retrouve sa saisie ; « Annuler » l\'oublie', async () => {
    installerFauxPont({ 'EcranGenere.Lignes': () => base(codes), 'EcranGenere.Fiche': (_c: unknown, _g: unknown, id: unknown) => fiche(id) })
    render(<EcranGenere descripteur={table} />)
    await screen.findByRole('checkbox', { name: 'Cocher A' })
    await modifier('A')
    fireEvent.change(libelleDe(), { target: { value: 'corrige A' } })
    await modifier('B')
    expect(libelleDe().value).toBe('Libellé B')
    await modifier('A')
    expect(libelleDe().value).toBe('corrige A')
    fireEvent.click(screen.getByRole('button', { name: 'Annuler' }))
    await modifier('A')
    expect(libelleDe().value).toBe('Libellé A')
  })

  it('Table de référence : une recherche qui renumérote les lignes laisse la saisie sur SA ligne', async () => {
    const pont = installerFauxPont({
      'EcranGenere.Lignes': () => ({ ...base(codes), recherche: true }),
      'EcranGenere.Chercher': () => ({ ...base([codes[1]]), recherche: true, cherchees: ['Codes'] }),
      'EcranGenere.Fiche': (_c: unknown, _g: unknown, id: unknown) => fiche(id),
    })
    const { container } = render(<EcranGenere descripteur={table} />)
    await screen.findByRole('checkbox', { name: 'Cocher A' })
    await modifier('A')
    fireEvent.change(libelleDe(), { target: { value: 'corrige A' } })
    fireEvent.change(container.querySelector('.rig-lm-tete input')!, { target: { value: 'B' } })
    await waitFor(() => expect(pont.appels).toHaveBeenCalledWith('EcranGenere.Chercher', 'ECRAN_TEST', 'B', {}))
    await screen.findByRole('checkbox', { name: 'Cocher B' })
    await waitFor(() => expect(screen.queryByLabelText('Libellé')).toBeNull())
  })

  it('le lot commence attend quand on repasse par « Un dossier »', async () => {
    installerFauxPont({ 'EcranGenere.Lignes': () => base() })
    render(<EcranGenere descripteur={descripteur({ parLot: true })} />)
    fireEvent.click(await screen.findByRole('button', { name: 'Par lot' }))
    const collage = () => screen.getAllByRole('textbox').find((e) => e.tagName === 'TEXTAREA') as HTMLTextAreaElement
    fireEvent.change(collage(), { target: { value: 'SCI DU PARC' } })
    fireEvent.click(screen.getByRole('button', { name: 'Un dossier' }))
    expect(collage()).toBeUndefined()
    fireEvent.click(screen.getByRole('button', { name: 'Par lot' }))
    expect(collage().value).toBe('SCI DU PARC')
  })
})

describe('« Repartir à vide » et l\'avis des onglets', () => {
  it('Factures : la saisie revient avec son écran, « Repartir à vide » remet le montant propose', async () => {
    const factures = proc({ code: 'PROC_FACTURE', libelle: 'Factures' })
    const ouvert = vueApplication({ barre: true, onglets: [onglet('PROC_FACTURE', 'Factures', { actif: true })], proc: factures })
    const { montrer } = ouvrir(ouvert, {
      'EcranFactures.DateDuJour': () => '2026-12-22',
      'EcranFactures.DemandeDe': () => ({ mode: 'demo', numero: '', client: '' }),
    })
    const montant = () => screen.getByLabelText('Montant encaisse') as HTMLInputElement
    await screen.findByDisplayValue('2026-12-22')
    const depart = montant().value
    fireEvent.change(montant(), { target: { value: '150.25' } })
    montrer(accueil())
    montrer(ouvert)
    expect(montant().value).toBe('150.25')
    fireEvent.click(screen.getByRole('button', { name: 'Repartir à vide' }))
    await screen.findByDisplayValue('2026-12-22')
    expect(montant().value).toBe(depart)
  })

  it('le C# retient un onglet : la page dit pourquoi', () => {
    ouvrir({ ...accueil([onglet('PROC_FACTURE', 'Factures')]), avisOnglets: '« Factures » porte une saisie en cours.' })
    expect(screen.getByRole('alert').textContent).toBe('« Factures » porte une saisie en cours.')
  })
})

// LE PROGRAMME FERME PUIS ROUVERT (22/12/2026, conv-3081) : la page est neuve, seul ce que le C# garde (Pont/SaisiesServeur.cs) reste.
describe('Le programme rouvert', () => {
  type Gardee = { ecran: string; contexte: string; contenu: string; le: string }
  const base22 = new Map<string, Gardee>()
  const depots: { contenu: string | null; toutDeSuite: boolean }[] = []
  const pontDesSaisies = {
    'Saisies.Lire': () => [...base22.values()],
    'Saisies.Deposer': (_page: unknown, ecran: unknown, contexte: unknown, contenu: unknown, toutDeSuite: unknown) => {
      const cle = `${String(ecran)}|${String(contexte)}`
      depots.push({ contenu: contenu as string | null, toutDeSuite: toutDeSuite as boolean })
      if (contenu === null) base22.delete(cle)
      else base22.set(cle, { ecran: String(ecran), contexte: String(contexte), contenu: String(contenu), le: '2026-12-22T14:05:00' })
    },
    'EcranAide.AOuvrirAuDemarrage': () => null, 'EcranGenere.Lignes': () => base(),
  }
  afterEach(() => { base22.clear(); depots.length = 0 })

  /** Ferme la page s'il y en a une, et en ouvre une neuve sur `vue`. */
  function demarrer(vue: VueApplication, reponses: Parameters<typeof installerFauxPont>[0] = {}) {
    cleanup()
    const pont = installerFauxPont({ ...pontDesSaisies, ...reponses })
    const plan = vi.fn<(g: GestePlanIle) => Promise<unknown>>(() => Promise.resolve(null))
    const page = (v: VueApplication) => <Application vue={{ ...v, geste: plan.mock.calls.length }} geste={vi.fn()} plan={plan} saisies />
    const r = render(page(vue))
    const saisies = () => plan.mock.calls.map(([g]) => g).filter((g) => g.nom === 'saisiesEnCours').map((g) => g.valeur)
    return { ...r, pont, saisies, montrer: (v: VueApplication) => r.rerender(page(v)) }
  }
  const ouvert = (p: ProcVue) => vueApplication({ barre: true, onglets: [onglet(p.code, p.libelle, { actif: true })], proc: p })
  const deuxEtapes = ecran(descripteur({ sections: [
    { titre: 'Demandeur', consigne: '', obligatoire: false, champs: [champ('Nom')] },
    { titre: 'Pièces', consigne: '', obligatoire: false, champs: [champ('Note'), { ...champ('Scan'), type: 'Fichier' }] },
  ] }))
  const repartirAVide = () => screen.queryByRole('button', { name: 'Repartir à vide' })
  /** Le bandeau de la reprise ; « Lecture des lignes » est un `status` aussi. */
  const bandeau = () => screen.queryAllByRole('status').find((e) => e.classList.contains('rig-proc__reprise'))?.textContent ?? null
  const parti = () => waitFor(() => expect(base22.size).toBe(1))

  it('un formulaire commence revient rempli, a son étape, date ; son onglet ferme avant n\'y change rien', async () => {
    const { montrer, saisies } = demarrer(ouvert(deuxEtapes))
    await pret()
    saisir('Nom', 'SCI DU PARC')
    fireEvent.click(screen.getByRole('button', { name: /Pièces/ }))
    saisir('Note', 'à compléter')
    await waitFor(() => expect([...base22.values()][0]?.contenu).toContain('à compléter'))
    expect(saisies()).toEqual([])   // gardee en entier, elle ne retient pas son onglet
    montrer(accueil())
    demarrer(accueil()).montrer(ouvert(deuxEtapes))
    await waitFor(() => expect(valeur('Note')).toBe('à compléter'))
    expect(bandeau()).toContain('Votre saisie du 22/12 à 14 h 05 est revenue')
    expect(screen.getByRole('button', { name: /Pièces/ }).getAttribute('aria-current')).toBe('step')
    expect(valeur('Nom')).toBe('SCI DU PARC')
    fireEvent.click(repartirAVide()!)
    await waitFor(() => expect(base22.size).toBe(0))
    demarrer(ouvert(deuxEtapes))
    await pret()
    expect([valeur('Nom'), repartirAVide()]).toEqual(['', null])
  })

  it('un geste refuse garde la saisie ; fait, elle est effacée tout de suite', async () => {
    let reponse: unknown = resultat({ message: 'Refuse.' })
    demarrer(ouvert(ecran(descripteur())), { 'EcranGenere.Geste': () => reponse })
    await pret()
    saisir('Nom', 'SCI DU PARC')
    await parti()
    fireEvent.click(screen.getByRole('button', { name: 'Créer' }))
    await screen.findByText(/Refuse\./)
    expect(base22.size).toBe(1)
    reponse = resultat({ fait: true, message: 'Creee.' })
    fireEvent.click(screen.getByRole('button', { name: 'Créer' }))
    await waitFor(() => expect(base22.size).toBe(0))
    expect(depots.at(-1)).toEqual({ contenu: null, toutDeSuite: true })
  })

  const d = descripteur({ forme: 'Fiche', titre: 'Corriger une affaire', sections: [
    { titre: 'Demandeur', consigne: '', obligatoire: false, champs: [champ('Nom'), champ('Ville')] },
    { titre: 'Suite', consigne: '', obligatoire: false, champs: [champ('Motif')] },
  ] })
  const ligneA = { nom: 'Affaire A', precisions: '', groupe: 'Instances', etat: 'AFaire', id: 'A' }
  const ficheA = (valeurs: Record<string, string>) => () => ({ mode: 'base', message: null, fiche: {
    procedure: 'ECRAN_TEST', id: 'A', nom: 'Affaire A', lectureSeule: false, motif: null,
    sections: d.sections.map((s) => ({ titre: s.titre, champs: s.champs.map((c) => ({ libelle: c.libelle, valeur: valeurs[c.libelle] ?? '', modifiable: true, colonnes: [], lignes: [] })) })),
  } })
  const lue = { Nom: 'DUPONT', Ville: 'Amiens', Motif: '' }
  const ouvrirA = async () => {
    fireEvent.doubleClick((await screen.findAllByText('Affaire A'))[0]!.closest('tr')!)
    await waitFor(() => expect(valeur('Ville')).toBe('Amiens'))
  }

  it('une fiche corrigée revient ouverte, a sa section ; un collègue l\'a changée : seuls les champs touches se reposent dessus', async () => {
    demarrer(ouvert(ecran(d)), { 'EcranGenere.Lignes': () => base([ligneA]), 'EcranGenere.Fiche': ficheA(lue) })
    await ouvrirA()
    saisir('Nom', 'DUPOND')
    saisir('Ville', 'Lille')
    saisir('Ville', 'Amiens')   // remise a sa valeur : plus une saisie
    fireEvent.click(screen.getByRole('button', { name: /Suite/ }))
    await waitFor(() => expect([...base22.values()][0]?.contenu).toContain('"titre":"Suite"'))
    const contenu = [...base22.values()][0]!.contenu
    expect(contenu).toContain('DUPOND')
    expect(contenu).not.toMatch(/Amiens|Affaire A/)   // rien de ce que la base a rendu, sauf ce que l'agent avait sous les yeux du champ touche
    expect(contenu.match(/DUPONT/g)).toHaveLength(1)
    // Rouvert : la ligne n'est plus dans la liste de travail, la fiche se lit par sa route.
    const geste = vi.fn((..._: unknown[]) => resultat({ fait: true, message: 'Enregistre.' }))
    demarrer(ouvert(ecran(d)), { 'EcranGenere.Lignes': () => base([]), 'EcranGenere.Fiche': ficheA({ ...lue, Ville: 'Beauvais' }), 'EcranGenere.Geste': geste })
    await waitFor(() => expect(screen.getAllByText('Affaire A').length).toBeGreaterThan(0))
    expect(screen.getByRole('button', { name: /Suite/ }).getAttribute('aria-current')).toBe('step')
    fireEvent.click(screen.getByRole('button', { name: /Demandeur/ }))
    expect([valeur('Nom'), valeur('Ville')]).toEqual(['DUPOND', 'Beauvais'])
    fireEvent.click(screen.getByRole('button', { name: 'Enregistrer' }))
    await waitFor(() => expect(base22.size).toBe(0))
    expect(JSON.stringify(geste.mock.calls)).toContain('DUPOND')
    expect(JSON.stringify(geste.mock.calls)).not.toMatch(/Amiens|Beauvais/)
  })

  it('un fichier joint n\'est jamais déposé, et l\'écran le dit a la reprise', async () => {
    demarrer(ouvert(deuxEtapes))
    await pret()
    saisir('Nom', 'SCI')
    fireEvent.click(screen.getByRole('button', { name: /Pièces/ }))
    fireEvent.change(screen.getByLabelText('Scan'), { target: { files: [new File(['octets'], 'scan.pdf')] } })
    await waitFor(() => expect([...base22.values()][0]?.contenu).toContain('"perdu":1'))
    expect([...base22.values()][0]!.contenu).not.toContain('scan.pdf')
    demarrer(ouvert(deuxEtapes))
    await waitFor(() => expect(bandeau()).toContain('Ce que vous aviez joint n’est pas gardé'))
  })

  it('l\'écran casse sur une saisie d\'une autre version : il s\'ouvre a vidé et le dit, la page tient', async () => {
    const console_ = vi.spyOn(console, 'error').mockImplementation(() => {})
    // Un tableau, comme l'ecran l'attend : rien ne l'annonce, c'est le rendu de ses lignes qui casse.
    base22.set('ECRAN_TEST|ECRAN_TEST', { ecran: 'ECRAN_TEST', contexte: 'ECRAN_TEST', le: '2026-12-22T14:05:00',
      contenu: '{"v":1,"brouillons":{"lot : lignes":{"v":[1]}},"reperes":{"par lot":true}}' })
    demarrer(ouvert(ecran(descripteur({ parLot: true }))))
    await waitFor(() => expect(bandeau()).toContain('n’a pas pu être relue : l’écran s’ouvre à vide'))
    await pret()
    expect(base22.size).toBe(1)
    fireEvent.click(repartirAVide()!)
    await waitFor(() => expect(base22.size).toBe(0))
    console_.mockRestore()
  })

  it('l\'onglet sorti emporte sa saisie, et ce qui y est changé revient avec lui', async () => {
    const p = ecran(descripteur())
    const { montrer, pont } = demarrer(ouvert(p))
    await pret()
    saisir('Nom', 'ici')
    await parti()
    const { contenu, contexte } = [...base22.values()][0]!
    montrer(vueApplication({ barre: true, onglets: [onglet(p.code, p.libelle, { detache: true })], proc: null }))
    expect(screen.queryAllByLabelText('Nom')).toEqual([])   // aucune copie cachee, qui vieillirait
    pont.pousser('saisies', { page: 'autre', quoi: 'posee', ecran: p.code, contexte, contenu: contenu.replace('ici', 'là-bas'), le: '2026-12-22T15:00:00', refus: null })
    montrer(ouvert(p))
    await pret()
    expect(valeur('Nom')).toBe('là-bas')
  })

  it('le serveur refuse cette saisie : l\'agent l\'apprend, puis plus rien quand il la garde de nouveau', async () => {
    const p = ecran(descripteur())
    const { pont } = demarrer(ouvert(p))
    await pret()
    saisir('Nom', 'long')
    await parti()
    const jugee = (refus: string | null) => act(() => pont.pousser('saisies', { page: '', quoi: 'jugee', ecran: p.code, contexte: [...base22.values()][0]!.contexte, contenu: null, le: '', refus }))
    jugee('elle est trop longue.')
    expect(bandeau()).toContain('Fermer RIG la perdrait : elle est trop longue.')
    jugee(null)
    expect(bandeau()).toBeNull()
  })

  // ---- Une affaire (plan-faba250a, lot 8) : le Fil, puis ce qui se pose par-dessus.
  const affaire = (numero: string) => vueApplication({
    barre: true, dossier: dossier({ numero }), proc: null, onglets: [onglet('AFFAIRE:' + numero, numero, { actif: true })],
  })
  const fil = () => screen.getByLabelText('Écrire au fil') as HTMLTextAreaElement
  const reprise = () => [...document.querySelectorAll('.rig-fil [role=status]')].map((e) => e.textContent).join()

  it('le message commence dans le Fil revient quand l\'affaire est rouverte, elle seule, même si son onglet ne l\'est pas', async () => {
    const { saisies } = demarrer(affaire('004176'))
    await waitFor(() => fil())
    fireEvent.change(fil(), { target: { value: 'rappeler le greffe' } })
    await parti()
    expect(saisies().filter((v) => (v as string[]).length > 0)).toEqual([])   // gardee : elle ne retient pas son onglet
    const { montrer } = demarrer(accueil())
    await act(async () => {})
    montrer(affaire('004151'))
    expect([fil().value, reprise()]).toEqual(['', ''])
    montrer(affaire('004176'))
    expect(fil().value).toBe('rappeler le greffe')
    expect(reprise()).toContain('Votre saisie du 22/12 à 14 h 05 est revenue')
    fireEvent.click(repartirAVide()!)
    expect(fil().value).toBe('')
    await waitFor(() => expect(base22.size).toBe(0))
  })

  it('le message envoyé au Fil n\'est plus gardé', async () => {
    demarrer(affaire('004176'))
    await waitFor(() => fil())
    fireEvent.change(fil(), { target: { value: 'rappeler le greffe' } })
    await parti()
    fireEvent.keyDown(fil(), { key: 'Enter' })
    await waitFor(() => expect(base22.size).toBe(0))
  })

  it('l\'affaire sortie puis ramenee montre ce que sa fenêtre a gardé en dernier', async () => {
    const { montrer, pont } = demarrer(affaire('004176'))
    await waitFor(() => fil())
    fireEvent.change(fil(), { target: { value: 'ici' } })
    await parti()
    const { ecran: code, contexte, contenu } = [...base22.values()][0]!
    montrer(accueil())
    act(() => pont.pousser('saisies', { page: 'autre', quoi: 'posee', ecran: code, contexte, contenu: contenu.replace('ici', 'là-bas'), le: '2026-12-22T15:00:00', refus: null }))
    montrer(affaire('004176'))
    expect(fil().value).toBe('là-bas')
  })

  it('« Signaler un défaut » : la phrase commencée revient, avec l\'écran d\'ou elle partait ; envoyée, elle n\'est plus gardée', async () => {
    const contexteDe = (nom: unknown, code: unknown) => ({
      mode: 'serveur', ecran: nom, codeEcran: code, codeGreffe: '3801', greffe: 'Grenoble', agent: 'V. Fayolle', version: '1', heure: '14:05', derniereErreur: null,
    })
    const envoyer = vi.fn((d: unknown) => ({ envoye: true, suivi: 'H8RZ-4K2Q', message: 'Signalé.', contexte: contexteDe((d as { ecran: string }).ecran, null) }))
    const reponses = { 'EcranSignalement.Preparer': contexteDe, 'EcranSignalement.Envoyer': envoyer }
    const signaler = () => fireEvent.keyDown(document, { key: 'D', ctrlKey: true, shiftKey: true })
    const phrase = async () => await screen.findByLabelText('Ce que vous avez constaté, en une phrase') as HTMLTextAreaElement
    demarrer(affaire('004176'), reponses)
    await waitFor(() => fil())
    signaler()
    fireEvent.change(await phrase(), { target: { value: 'Le tri disparaît' } })
    await parti()
    demarrer(accueil(), reponses)
    await act(async () => {})
    expect(screen.queryByRole('dialog', { name: 'Signaler un défaut' })).toBeNull()   // rien ne s'ouvre tout seul
    signaler()
    expect((await phrase()).value).toBe('Le tri disparaît')
    const boite = screen.getByRole('dialog', { name: 'Signaler un défaut' })
    expect(boite.textContent).toContain('Page du dossier 004176')
    expect(boite.textContent).toContain('est revenue')
    expect(envoyer).not.toHaveBeenCalled()
    fireEvent.click(screen.getByRole('button', { name: 'Envoyer à Amitel' }))
    await screen.findByText('Défaut signalé')
    await waitFor(() => expect(base22.size).toBe(0))
  })

  it('« Signaler un défaut » : « Repartir à vide » rend l\'écran d\'ici et une phrase vide', async () => {
    const reponses = { 'EcranSignalement.Preparer': (nom: unknown, code: unknown) => ({ mode: 'serveur', ecran: nom, codeEcran: code, codeGreffe: null, greffe: null, agent: '', version: '', heure: '', derniereErreur: null }) }
    const signaler = () => fireEvent.keyDown(document, { key: 'D', ctrlKey: true, shiftKey: true })
    demarrer(affaire('004176'), reponses)
    await waitFor(() => fil())
    signaler()
    fireEvent.change(await screen.findByLabelText('Ce que vous avez constaté, en une phrase'), { target: { value: 'x' } })
    await parti()
    fireEvent.click(screen.getByRole('button', { name: 'Annuler' }))
    demarrer(accueil(), reponses)
    await act(async () => {})
    signaler()
    await screen.findByDisplayValue('x')
    fireEvent.click(repartirAVide()!)
    await waitFor(() => expect((screen.getByLabelText('Ce que vous avez constaté, en une phrase') as HTMLTextAreaElement).value).toBe(''))
    await waitFor(() => expect(screen.getByRole('dialog', { name: 'Signaler un défaut' }).textContent).toContain('Accueil'))
    await waitFor(() => expect(base22.size).toBe(0))
  })

  it('le C# ne rend rien (pont en échec) : l\'écran s\'ouvre et se remplit comme avant', async () => {
    const console_ = vi.spyOn(console, 'error').mockImplementation(() => {})
    const echec = () => { throw new Error('panne') }
    demarrer(ouvert(ecran(descripteur())), { 'Saisies.Lire': echec, 'Saisies.Deposer': echec })
    await pret()
    saisir('Nom', 'SCI')
    expect(valeur('Nom')).toBe('SCI')
    console_.mockRestore()
  })
})
