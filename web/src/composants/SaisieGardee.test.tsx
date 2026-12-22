import { afterEach, describe, expect, it, vi } from 'vitest'
import { cleanup, fireEvent, render, screen, waitFor } from '@testing-library/react'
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
  code: 'ECRAN_TEST', titre: 'Creer une instance', forme: 'Saisie', sujet: 'instances', recherche: 'Chercher', criteres: [],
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

describe('Une saisie commencee ne se perd pas', () => {
  const creer = ecran(descripteur())
  const ouvert = (p: ProcVue) => vueApplication({ barre: true, onglets: [onglet(p.code, p.libelle, { actif: true })], proc: p })

  it('onglet ferme puis ecran rouvert : la saisie est la, et l\'agent peut repartir a vide', async () => {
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

  it('rien de saisi : l\'ecran rouvert est neuf, comme avant', async () => {
    const { montrer, pont } = ouvrir(ouvert(creer))
    await pret()
    montrer(accueil())
    montrer(ouvert(creer))
    await pret()
    expect(screen.queryByRole('button', { name: 'Repartir à vide' })).toBeNull()
    expect(pont.appels.mock.calls.filter(([n]) => n === 'EcranGenere.Lignes')).toHaveLength(2)
  })

  it('saisie creee : elle est finie, l\'ecran rouvert repart a vide', async () => {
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

  it('revenue puis enregistree : la saisie suivante n\'est pas annoncee comme revenue', async () => {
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

  it('un ecran qui ne suit pas l\'affaire garde sa saisie, qu\'on le rouvre du menu ou d\'un dossier', async () => {
    const { montrer } = ouvrir(ouvert(ecran(descripteur(), { dossier: contexteDossier() })))
    await pret()
    saisir('Nom', 'SCI DU PARC')
    montrer(ouvert(creer))
    expect(valeur('Nom')).toBe('SCI DU PARC')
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

// Un ecran fait main, qui ne declare rien : la page suit ses champs. Ses zones « À saisir » sont dans le panneau des criteres.
describe('Un ecran fait main (Encaissements)', () => {
  const pour = (numero: string | null) => proc({ code: 'PROC_ENCAISS', libelle: 'Encaissements',
    ecran: { ...proc().ecran, dossier: numero === null ? null : { ...contexteDossier(), numero } } })
  const ouvert = (numero: string | null) =>
    vueApplication({ barre: true, onglets: [onglet('PROC_ENCAISS', 'Encaissements', { actif: true })], proc: pour(numero) })
  const depart = { mode: 'serveur', montant: 10, payeur: 'SCI', adresseRecu: '1 rue', modes: [{ code: 'CH', libelle: 'Cheque' }],
    ventilations: [{ identifiant: 'V1', idAffaire: 1, idClient: 1, client: 'SCI', abrege: 'SCI', affaire: 'A', montant: 10, solde: 10 }] }
  const reponses = { 'EcranEncaissements.DateDuJour': () => '2026-12-22', 'EcranEncaissements.Depart': () => depart }
  const commentaire = () => screen.getAllByRole('textbox', { name: 'Commentaire' })[0] as HTMLTextAreaElement
  const noter = (value: string) => fireEvent.change(commentaire(), { target: { value } })

  it('ouvert pour une autre affaire, puis retour a la premiere : chacune garde la sienne', async () => {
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

  it('rien n\'est annonce avant que le champ ait recu la lettre : redessiner entre-temps l\'effacerait', async () => {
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

  it('champ efface, ou encaissement enregistre : plus rien a garder', async () => {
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

  it('chercher n\'est pas saisir : un filtre de liste ne garde pas l\'ecran', () => {
    const { container, saisies } = ouvrir(ouvert(null), reponses)
    fireEvent.change(container.querySelector('.rig-lm-tete input')!, { target: { value: 'SCI' } })
    expect(saisies()).toEqual([])
  })
})

describe('Une fiche commencee puis quittee pour une autre', () => {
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

  it('une fiche enregistree est finie, celle commencee a cote reste en cours', async () => {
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

describe('Une affaire quittee', () => {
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
describe('Le meme ecran, un autre objet, puis retour', () => {
  afterEach(() => { cleanup(); retirerFauxPont() })

  it('Redaction : la modification d\'une decision ne passe pas sous une autre, et l\'attend', async () => {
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

  it('Table de reference : une ligne quittee pour une autre retrouve sa saisie ; « Annuler » l\'oublie', async () => {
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

  it('Table de reference : une recherche qui renumerote les lignes laisse la saisie sur SA ligne', async () => {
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
  it('Factures : la saisie que le C# garde pour les autres fenetres est oubliee aussi', async () => {
    let memoire: unknown = null
    const factures = proc({ code: 'PROC_FACTURE', libelle: 'Factures' })
    const ouvert = vueApplication({ barre: true, onglets: [onglet('PROC_FACTURE', 'Factures', { actif: true })], proc: factures })
    const { montrer } = ouvrir(ouvert, {
      'EcranFactures.DateDuJour': () => '2026-12-22',
      'EcranFactures.DemandeDe': () => ({ mode: 'demo', numero: '', client: '', brouillon: memoire }),
      'EcranFactures.Memoriser': (_a: unknown, _b: unknown, _c: unknown, saisie: unknown) => { memoire = saisie },
      'EcranFactures.Oublier': () => { memoire = null },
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
