// LES ECRANS DES DEMANDES, DES DOSSIERS ET DES COURRIERS REVIENNENT REMPLIS (plan-faba250a, lot 6, 22/12/2026) : fermer le programme, le
// rouvrir, et tout est la. Un bloc par ecran. Partout les memes promesses : seuls les champs que l'agent a changes sont gardes, poses sur
// l'objet RELU -- la correction d'un collegue reste -- ; un geste fait efface la saisie, un geste refuse la garde.

import { afterEach, describe, expect, it, vi } from 'vitest'
import { act, cleanup, fireEvent, screen, waitFor, within } from '@testing-library/react'
import { useBrouillon } from '../brouillons'
import { oublierVuesDeSession } from '../composants/ListeModerne'
import { retirerFauxPont, type FauxPont } from '../test/faux-pont'
import { programme } from '../test/programme-rouvert'
import { PanneauAnalyseDca } from './analyseDca/PanneauAnalyseDca'
import { EcranActes } from './EcranActes'
import { EcranBodacc } from './EcranBodacc'
import { EcranDemandes } from './EcranDemandes'
import { EcranMessagerie } from './EcranMessagerie'
import { EcranModelesCourriers } from './EcranModelesCourriers'
import { EcranOuvertureDossier } from './EcranOuvertureDossier'

afterEach(() => { cleanup(); retirerFauxPont(); oublierVuesDeSession() })

const champ = (libelle: string) => screen.getByLabelText<HTMLInputElement>(libelle)
const saisir = (libelle: string, value: string) => fireEvent.change(champ(libelle), { target: { value } })
const bouton = (name: string | RegExp) => screen.getByRole('button', { name })
const cliquer = (name: string | RegExp) => fireEvent.click(bouton(name))
/** Ce qui est parti au dernier appel de ce nom. */
const envoye = (pont: FauxPont, nom: string) => pont.appels.mock.calls.filter((c) => c[0] === nom).at(-1)?.slice(1)
/** Les reponses en vol sont arrivees. */
const repos = () => act(() => new Promise<void>((r) => { setTimeout(r, 20) }))

describe('Demandes', () => {
  const ligne = (numero: string) => ({
    numero, nom: `Création - SOCIETE ${numero}`, dossier: '2020B00010', siren: '', client: '', traitement: 'IMMAT', etat: 'Arrivée', statut: '',
    enCours: false, creation: '01/12/2026', validation: '', utilisateur: '', alerte: false, traitementLibelle: 'Immatriculation',
  })
  const fiche = (plus: object = {}) => ({
    numero: 'D2', nom: 'Nom lu', libelle: 'Libellé lu', libelleEcran: 'Écran lu', dossier: '2020B00010', liaison: '', processus: 'IMMAT',
    processusLibelle: 'Immatriculation', etat: 'A', etatLibelle: 'Arrivée', enCours: false, enCoursPar: '', agent: '', creation: null, validation: null,
    etatsPossibles: [{ valeur: 'A', libelle: 'Arrivée' }, { valeur: 'Q', libelle: 'Qualifiée' }], processusModifiable: true, peutCorriger: true,
    empreinte: 'e1', saisieGardee: false, ...plus,
  })
  const pont = (numeros: string[], lue: object = fiche(), plus: object = {}) => ({
    'EcranDemandes.Trouver': () => ({ traitements: ['IMMAT', 'MODIF'], etats: ['Arrivée'], total: numeros.length, lignes: numeros.map(ligne),
      libellesTraitements: ['Immatriculation', 'Modification'], mode: 'serveur', message: null }),
    'EcranDemandes.Fiche': () => ({ mode: 'serveur', message: null, valeur: lue }), ...plus,
  })
  const modifierD2 = async () => {
    fireEvent.click(await screen.findByRole('button', { name: 'Actions de la demande D2' }))
    fireEvent.click(await screen.findByRole('menuitem', { name: 'Modifier la demande' }))
    await screen.findByLabelText('Nom de la demande')
  }

  it('la demande en cours de correction revient ouverte, sur la fiche relue, à sa nouvelle place dans la liste', async () => {
    const poste = programme(<EcranDemandes valides={[]} ouvrir={vi.fn()} />)
    poste.ouvrir(pont(['D1', 'D2']))
    await modifierD2()
    saisir('Nom de la demande', 'Nom saisi')
    saisir('Demande', 'SOCIETE')
    expect(poste.entiere()).toBe(true)
    expect(poste.garde()).toContain('Nom saisi')
    expect(poste.garde()).not.toMatch(/Libellé lu|SOCIETE D/)

    poste.ouvrir(pont(['D9', 'D1', 'D2'], fiche({ libelle: 'Libellé du collègue', empreinte: 'e2' })))
    await waitFor(() => expect(champ('Nom de la demande').value).toBe('Nom saisi'))
    expect(champ('Libellé complet').value).toBe('Libellé du collègue')
    expect(champ('Demande').value).toBe('SOCIETE')
    expect(screen.getByLabelText('Modifier la demande D2').closest('tr')!.previousElementSibling!.textContent).toContain('D2')
  })

  it('sortie de la liste entre-temps, la demande corrigée reste à l’écran', async () => {
    const poste = programme(<EcranDemandes valides={[]} ouvrir={vi.fn()} />)
    poste.ouvrir(pont(['D1', 'D2']))
    await modifierD2()
    saisir('Nom de la demande', 'Nom saisi')
    poste.ouvrir(pont(['D9']))
    await waitFor(() => expect(champ('Nom de la demande').value).toBe('Nom saisi'))
  })

  it('un refus garde la correction, l’enregistrement l’efface ; un champ remis à sa valeur n’est plus une saisie', async () => {
    const poste = programme(<EcranDemandes valides={[]} ouvrir={vi.fn()} />)
    let resultat: object = { fait: false, message: 'La demande a changé.', fiche: fiche({ libelle: 'Libellé du collègue', empreinte: 'e2' }) }
    const { pont: p } = poste.ouvrir(pont(['D2'], fiche(), { 'EcranDemandes.Corriger': () => resultat }))
    await modifierD2()
    saisir('Nom de la demande', 'autre')
    saisir('Nom de la demande', 'Nom lu')
    expect(poste.garde()).toBeNull()
    saisir('Nom de la demande', 'Nom saisi')
    cliquer('Enregistrer')
    await screen.findByText('La demande a changé.')
    expect(champ('Nom de la demande').value).toBe('Nom saisi')
    expect(poste.garde()).toContain('Nom saisi')
    resultat = { fait: true, message: 'Corrigée.', fiche: fiche({ nom: 'Nom saisi' }) }
    cliquer('Enregistrer')
    await screen.findByText('Corrigée.')
    expect(envoye(p, 'EcranDemandes.Corriger')![0]).toMatchObject({ empreinte: 'e2', libelle: 'Libellé du collègue' })
    expect(poste.garde()).toBeNull()
  })

  it('un état qui n’est plus permis ne repart pas', async () => {
    const poste = programme(<EcranDemandes valides={[]} ouvrir={vi.fn()} />)
    poste.ouvrir(pont(['D2']))
    await modifierD2()
    saisir('Nom de la demande', 'Nom saisi')
    saisir('État de la demande', 'Q')
    const { pont: p } = poste.ouvrir(pont(['D2'], fiche({ etat: 'V', etatsPossibles: [{ valeur: 'V', libelle: 'Validée' }] }),
      { 'EcranDemandes.Corriger': () => ({ fait: true, message: 'Corrigée.', fiche: fiche() }) }))
    await waitFor(() => expect(champ('État de la demande').value).toBe('V'))
    cliquer('Enregistrer')
    await screen.findByText('Corrigée.')
    expect(envoye(p, 'EcranDemandes.Corriger')![0]).toMatchObject({ etat: 'V', nom: 'Nom saisi' })
  })
})

describe('Analyse du dépôt', () => {
  const analyse = (idFlux: number, commentaire: string | null = null) => ({
    idFlux, analyse: {
      id: idFlux, idFlux, versionMoteur: '1', etat: 'Finie', raison: null, synthese: 'AReviser', texteReclamation: null, lanceePar: 'x',
      debutLe: '2026-12-18T01:00:00', finLe: null, perimee: false, raisonPerimee: null,
      resultats: [{ id: 'siren', libelle: 'SIREN', theme: 'Contrôle dossier', verdict: 'Conforme', preuve: null, raison: '', motifReclamation: null, etage: 1 }],
      avis: commentaire === null ? [] : [{ controle: 'siren', dAccord: true, commentaire, agent: 'x', nomAgent: 'X', donneLe: '2026-12-18T01:00:00', remplaces: 0 }],
    },
  })
  const flux = (idFlux: number) => ({ idFlux, idDemande: idFlux, etatDemande: 'Q', origine: 'INPI', cloture: '2025-12-31', recuLe: null })
  const serveur = (valeur: unknown) => ({ mode: 'serveur', message: null, valeur })
  const pont = {
    'AnalyseDca.Flux': () => serveur({ numeroGestion: '2024B01668', flux: [flux(1), flux(2)] }),
    'AnalyseDca.Lire': (id: unknown) => serveur(analyse(id as number)),
    'AnalyseDca.DonnerAvis': () => serveur(analyse(2, 'à revoir')),
  }

  it('le commentaire revient avec le flux choisi, et reste à ce flux ; l’avis donné l’efface', async () => {
    const poste = programme(<PanneauAnalyseDca dossier="2024B01668" cloture="31/12/2025" reclamer={vi.fn()} />)
    poste.ouvrir(pont)
    fireEvent.change(await screen.findByLabelText('Flux analysé'), { target: { value: '2' } })
    await repos()
    saisir('Commentaire sur « SIREN »', 'à revoir')
    expect(poste.entiere()).toBe(true)

    poste.ouvrir(pont)
    await waitFor(() => expect(champ('Commentaire sur « SIREN »').value).toBe('à revoir'))
    expect(champ('Flux analysé').value).toBe('2')
    saisir('Flux analysé', '1')
    await repos()
    expect(champ('Commentaire sur « SIREN »').value).toBe('')
    saisir('Flux analysé', '2')
    await repos()
    expect(champ('Commentaire sur « SIREN »').value).toBe('à revoir')
    cliquer('D’accord')
    await screen.findByText(/Avis enregistré/)
    expect(poste.garde()).toBeNull()
  })
})

describe('Ouverture d’un dossier', () => {
  const ouvert = (siren: string) => ({ numero: '2026B00001', siren, denomination: 'SOCIETE Z', forme: 'SAS', immatriculation: '', capital: '', monnaie: '', origine: '' })
  const pont = (ouverts: object[] = [], plus: object = {}) => ({
    'EcranOuvertureDossier.Vue': () => ({ aujourdhui: '2026-12-22', ouverts, mode: 'serveur', message: null }), ...plus,
  })

  it('la fiche commencée pour un SIREN revient remplie ; ce qui n’est pas touché reste proposé', async () => {
    const poste = programme(<EcranOuvertureDossier sirenDemande="512345678" />)
    poste.ouvrir(pont())
    await waitFor(() => expect(champ('Date d\'immatriculation').value).toBe('2026-12-22'))
    expect(poste.garde()).toBeNull()
    saisir('Dénomination', 'ALPHA')
    saisir('Forme juridique utilisée', 'SCI')
    saisir('Montant du capital', '2500')
    saisir('Qualité', 'Gérant')
    expect(poste.entiere()).toBe(true)
    expect(poste.garde()).not.toContain('2026-12-22')

    poste.ouvrir({ 'EcranOuvertureDossier.Vue': () => ({ aujourdhui: '2026-12-23', ouverts: [] }) })
    await waitFor(() => expect(champ('Date d\'immatriculation').value).toBe('2026-12-23'))
    expect(['N° SIREN', 'Dénomination', 'Forme juridique utilisée', 'Montant du capital', 'Qualité', 'Monnaie'].map((l) => champ(l).value))
      .toEqual(['512345678', 'ALPHA', 'SCI', '2500', 'Gérant', 'EUR'])
  })

  it('un dossier déjà ouvert entre-temps est dit, et ne se crée pas en double', async () => {
    const poste = programme(<EcranOuvertureDossier sirenDemande="512345678" />)
    poste.ouvrir(pont())
    await repos()
    saisir('Dénomination', 'ALPHA')
    const { pont: p } = poste.ouvrir(pont([ouvert('512 345 678')]))
    expect((await screen.findByRole('alert')).textContent).toBe('Ce SIREN a déjà un dossier ouvert : 2026B00001. Rien ne sera créé en double.')
    cliquer('Ouvrir le dossier')
    expect(envoye(p, 'EcranOuvertureDossier.Ouvrir')).toBeUndefined()
    expect(champ('Dénomination').value).toBe('ALPHA')
    saisir('N° SIREN', '612345678')
    expect(screen.queryByRole('alert')).toBeNull()
  })

  it('un refus garde la fiche, l’ouverture et « Vider » l’effacent', async () => {
    const poste = programme(<EcranOuvertureDossier />)
    let bloquant = true
    poste.ouvrir(pont([], { 'EcranOuvertureDossier.Ouvrir': () => ({ message: bloquant ? 'Refusé.' : 'Ouvert.', bloquant, ouverts: [] }) }))
    await repos()
    saisir('Dénomination', 'ALPHA')
    cliquer('Ouvrir le dossier')
    await screen.findByText('Refusé.')
    expect(poste.garde()).toContain('ALPHA')
    bloquant = false
    cliquer('Ouvrir le dossier')
    await screen.findByText('Ouvert.')
    expect(poste.garde()).toBeNull()
    saisir('Forme juridique utilisée', 'SCI')
    expect(poste.garde()).toContain('SCI')
    cliquer('Vider')
    expect(poste.garde()).toBeNull()
  })
})

describe('Messagerie', () => {
  const modele = (plus: object = {}) => ({
    type: 'CA', libelleEcran: 'Certificat', sujet: 'Sujet lu', corpsHtml: false, expediteur: '[ADRESSE_MAIL_RCS]', reponse: null, copie: null,
    destinataireDefaut: null, reserveAmitel: false, envoiAutomatique: false, utilisableEnSaisie: true, lot1: true, lot2: false, inscription: false,
    comptabilite: false, ...plus,
  })
  const relance = modele({ type: 'RELANCE', libelleEcran: 'Relance' })
  const liste = (plus: object = {}) => ({
    id: 7, code: 'MANDATAIRES', libelle: 'Mandataires', adresses: 'a@x.example', rcs: false, judiciaire: true, proprietaire: '*', actif: true, ...plus,
  })
  const vue = (listes: object[] = [liste()], habillageRegle = false) => ({
    mode: 'serveur', message: null, greffe: '3801', voitReservesAmitel: false, modeles: [modele(), relance], listes, peutModifier: true, estAmitel: false,
    compte: 'x', dictionnaire: null, boites: { boites: [], habillageRegle, habillagePresent: false },
  })
  const apercu = (m: object, corps = 'Texte lu') => ({ mode: 'serveur', message: null, apercu: {
    modele: m, corps, expediteur: '', reponse: '', copie: '', destinataireDefaut: '', rendu: '', habille: false, valeursManquantes: [], listesParDefaut: [],
    signatureActive: false, signature: null } })
  const pont = (plus: object = {}, v: object = vue()) => ({
    'EcranMessagerie.Ouvrir': () => v,
    'EcranMessagerie.Modele': (t: unknown) => apercu(t === 'CA' ? modele() : relance), ...plus,
  })

  it('le modèle ouvert revient avec les seuls champs changés, sur le modèle relu ; un refus garde, l’enregistrement efface', async () => {
    const poste = programme(<EcranMessagerie />)
    poste.ouvrir(pont())
    await screen.findByLabelText('Sujet')
    cliquer(/^RELANCE/)
    await screen.findByText('Modèle RELANCE')
    saisir('Texte du modèle', 'Texte saisi')
    expect(poste.entiere()).toBe(true)
    expect(poste.garde()).toContain('Texte saisi')
    expect(poste.garde()).not.toMatch(/Sujet lu/)
    expect(poste.garde()!.match(/Texte lu/g)).toHaveLength(1)   // ce que l'agent avait sous les yeux du champ touche, seul

    let ok = false
    const corrige = modele({ type: 'RELANCE', libelleEcran: 'Relance', sujet: 'Sujet du collègue' })
    const { pont: p } = poste.ouvrir(pont({
      'EcranMessagerie.Modele': () => apercu(corrige),
      'EcranMessagerie.EnregistrerModele': () => (ok ? { ok, message: 'Fait.', vue: vue(), fiche: apercu(corrige, 'Texte saisi') }
        : { ok, message: 'Refusé par la règle.', vue: null, fiche: null }),
    }))
    await screen.findByText('Modèle RELANCE')
    expect([champ('Texte du modèle').value, champ('Sujet').value]).toEqual(['Texte saisi', 'Sujet du collègue'])
    cliquer('Enregistrer')
    await screen.findByText(/Refusé par la règle/)
    expect(poste.garde()).toContain('Texte saisi')
    ok = true
    cliquer('Enregistrer')
    await screen.findByText(/Fait\./)
    expect(envoye(p, 'EcranMessagerie.EnregistrerModele')).toMatchObject([{ sujet: 'Sujet du collègue', corps: 'Texte saisi' }, 'RELANCE'])
    expect(poste.garde()).toBeNull()
  })

  it('un collègue a fait le même changement : il n’y a plus rien à enregistrer', async () => {
    const poste = programme(<EcranMessagerie />)
    poste.ouvrir(pont())
    await screen.findByLabelText('Sujet')
    saisir('Sujet', 'Sujet neuf')
    expect(poste.garde()).toContain('Sujet neuf')
    poste.ouvrir(pont({ 'EcranMessagerie.Modele': () => apercu(modele({ sujet: 'Sujet neuf' })) }))
    await screen.findByLabelText('Sujet')
    await waitFor(() => expect(poste.garde()).toBeNull())
  })

  it('le texte mis en forme revient dans son éditeur, même si le greffe n’a plus d’habillage', async () => {
    const poste = programme(<EcranMessagerie />)
    const html = () => apercu(modele({ corpsHtml: true }), '<p>lu</p>')
    poste.ouvrir(pont({ 'EcranMessagerie.Modele': html }, vue([liste()], true)))
    const zone = await screen.findByRole('textbox', { name: 'Texte du modèle' })
    zone.innerHTML = '<p>saisi</p>'
    fireEvent.input(zone)
    poste.ouvrir(pont({ 'EcranMessagerie.Modele': html }))
    await waitFor(() => expect(screen.getByRole('textbox', { name: 'Texte du modèle' }).innerHTML).toBe('<p>saisi</p>'))
  })

  it('un modèle neuf revient ; « Annuler » l’efface', async () => {
    const poste = programme(<EcranMessagerie />)
    poste.ouvrir(pont())
    await screen.findByLabelText('Sujet')
    cliquer('Nouveau modèle')
    saisir('Nom du modèle', 'NEUF')
    poste.ouvrir(pont())
    await waitFor(() => expect(champ('Nom du modèle').value).toBe('NEUF'))
    cliquer('Annuler')
    expect(poste.garde()).toBeNull()
  })

  it('une liste de distribution revient ouverte, sur la liste relue', async () => {
    const poste = programme(<EcranMessagerie />)
    poste.ouvrir(pont())
    await screen.findByLabelText('Sujet')
    cliquer('Listes de distribution')
    fireEvent.click(screen.getByText('MANDATAIRES'))
    saisir('Libellé', 'Libellé saisi')
    expect(poste.garde()).not.toContain('a@x.example')
    poste.ouvrir(pont({}, vue([liste({ adresses: 'b@x.example' })])))
    await waitFor(() => expect(champ('Libellé').value).toBe('Libellé saisi'))
    expect(champ('Adresses (une par ligne)').value).toBe('b@x.example')
    cliquer('Annuler')
    expect(poste.garde()).toBeNull()
  })

  it('« Non » à la question du changement de modèle abandonne la saisie', async () => {
    const poste = programme(<EcranMessagerie />)
    poste.ouvrir(pont())
    await screen.findByLabelText('Sujet')
    saisir('Sujet', 'Sujet saisi')
    expect(poste.garde()).toContain('Sujet saisi')
    cliquer(/^RELANCE/)
    fireEvent.click(within(screen.getByRole('alertdialog')).getByRole('button', { name: 'Non' }))
    await screen.findByText('Modèle RELANCE')
    expect(poste.garde()).toBeNull()
  })
})

describe('Modèles de courriers', () => {
  const corps = (...p: string[]) => `<div class="WordSection1">${p.map((t) => `<p class="MsoNormal">${t}</p>`).join('')}</div>`
  const [Debut, Un, Deux, Fin] = ['Madame, Monsieur,', 'Premier passage.', 'Second passage.', 'Salutations.'] as const
  const Lu = [Debut, Un, Deux, Fin]
  const dossiers = [{ cle: 'E10', libelle: 'A', demande: 'D1', le: '2026-11-23T09:00:00' }, { cle: 'E11', libelle: 'B', demande: 'D2', le: '2026-11-20T09:00:00' }]
  /** Les versions du modele, de la premiere a la derniere : sans numero, le serveur rend la derniere. */
  const pont = (versions: string[], plus: object = {}) => ({
    'EcranModelesCourriers.Ouvrir': () => ({ mode: 'serveur', message: null,
      modeles: ['KBIS', 'RELANCE'].map((code) => ({ code, libelle: `Lettre ${code}`, editions: 1, version: 1, modifieLe: null, entite: null, retire: false })) }),
    'EcranModelesCourriers.Modele': (code: unknown, version: unknown) => {
      const n = (version as number | null) ?? versions.length
      return { message: null, modele: { code, libelle: `Lettre ${String(code)}`, styles: '@page WordSection1 {size:595.3pt 841.9pt;}', corps: versions[n - 1],
        version: n, derniere: versions.length, versions: [], images: [], fusion: [], dossiers, peutModifier: true, entite: null, retire: false } }
    },
    'EcranModelesCourriers.Passages': () => [],
    'EcranModelesCourriers.Remplir': (_: unknown, c: unknown, cles: unknown) => ({ message: null,
      lettres: (cles as string[]).map((dossier) => ({ dossier, motif: null, corps: c ?? '', entete: null, images: [], champs: [] })) }),
    ...plus,
  })
  const lettre = () => screen.getByRole('textbox', { name: 'Texte de la lettre' })
  const texte = () => [...lettre().querySelectorAll('p')].map((p) => p.textContent)
  const ecrire = (n: number, t: string) => { lettre().querySelectorAll('p')[n]!.firstChild!.nodeValue = t; fireEvent.input(lettre()) }
  const enregistrable = () => waitFor(() => expect(bouton('Enregistrer…')).toHaveProperty('disabled', false))
  const ouvrirRelance = async () => {
    await waitFor(() => expect(texte()).toEqual(Lu))
    cliquer(/Lettre RELANCE/)
    await screen.findByText(/^RELANCE · /, { selector: '.rig-mc-ouverte *' })
    await repos()
  }

  it('la lettre revient avec ses seuls paragraphes changés, son dossier ; enregistrée, elle n’est plus gardée', async () => {
    const poste = programme(<EcranModelesCourriers />)
    poste.ouvrir(pont([corps(...Lu)]))
    await ouvrirRelance()
    cliquer(/^B/)
    ecrire(1, 'Passage saisi.')
    await enregistrable()
    expect(poste.entiere()).toBe(true)
    expect(poste.garde()).toContain('Passage saisi.')
    expect(poste.garde()).not.toMatch(/Madame|Second passage|Salutations/)

    const { pont: p } = poste.ouvrir(pont([corps(...Lu)], {
      'EcranModelesCourriers.Enregistrer': () => ({ ok: true, message: 'Version 2 enregistrée.', version: { numero: 2, autresModeles: [] } }) }))
    await waitFor(() => expect(texte()).toEqual([Debut, 'Passage saisi.', Deux, Fin]))
    expect(screen.getByRole('button', { name: /^B/ }).getAttribute('aria-current')).toBe('true')
    await enregistrable()
    cliquer('Enregistrer…')
    expect(screen.getByRole('dialog').textContent).toContain('1 paragraphe modifié')
    cliquer('Enregistrer la version 2')
    await screen.findByText('Version 2 enregistrée.')
    expect(envoye(p, 'EcranModelesCourriers.Enregistrer')![0]).toMatchObject({ code: 'RELANCE', base: 1, corps: corps(Debut, 'Passage saisi.', Deux, Fin) })
    expect(poste.garde()).toBeNull()
  })

  it('un courrier neuf commencé revient avec son nom et son genre ; annulé, il n’est plus gardé', async () => {
    const poste = programme(<EcranModelesCourriers />)
    poste.ouvrir(pont([corps(...Lu)]))
    await waitFor(() => expect(texte()).toEqual(Lu))
    cliquer('Nouveau courrier…')
    fireEvent.change(screen.getByRole('textbox', { name: /^Nom du courrier/ }), { target: { value: 'Rappel de pièces' } })
    fireEvent.click(screen.getByRole('radio', { name: 'Les affaires' }))
    expect(poste.entiere()).toBe(true)

    poste.ouvrir(pont([corps(...Lu)]))
    await waitFor(() => expect(texte()).toEqual(Lu))
    expect(screen.getByRole('textbox', { name: /^Nom du courrier/ })).toHaveProperty('value', 'Rappel de pièces')
    expect(screen.getByRole('radio', { name: 'Les affaires' })).toHaveProperty('checked', true)
    cliquer('Annuler')
    expect(poste.garde()).toBeNull()
  })

  it('un paragraphe ajouté et un autre modifié : la reprise compte les mêmes changements', async () => {
    const poste = programme(<EcranModelesCourriers />)
    poste.ouvrir(pont([corps(...Lu)]))
    await waitFor(() => expect(texte()).toEqual(Lu))
    const neuf = document.createElement('p')
    neuf.textContent = 'Paragraphe ajouté.'
    lettre().querySelectorAll('p')[0]!.after(neuf)
    ecrire(2, 'Passage saisi.')
    await enregistrable()
    poste.ouvrir(pont([corps(...Lu)]))
    await waitFor(() => expect(texte()).toEqual([Debut, 'Paragraphe ajouté.', 'Passage saisi.', Deux, Fin]))
    await enregistrable()
    cliquer('Enregistrer…')
    expect(screen.getByRole('dialog').textContent).toContain('1 paragraphe modifié, 1 ajouté.')
  })

  it('un collègue a enregistré une version entre-temps : ses paragraphes restent, ceux de l’agent s’y reposent', async () => {
    const poste = programme(<EcranModelesCourriers />)
    poste.ouvrir(pont([corps(...Lu)]))
    await waitFor(() => expect(texte()).toEqual(Lu))
    ecrire(1, 'Passage saisi.')
    await enregistrable()
    const v2 = corps(Debut, Un, 'Second passage du collègue.', 'Paragraphe du collègue.', Fin)
    const { pont: p } = poste.ouvrir(pont([corps(...Lu), v2], {
      'EcranModelesCourriers.Enregistrer': () => ({ ok: false, message: 'Refusé.', version: null }) }))
    await waitFor(() => expect(texte()).toEqual([Debut, 'Passage saisi.', 'Second passage du collègue.', 'Paragraphe du collègue.', Fin]))
    expect(screen.getByText(/version 2 a été enregistrée/)).toBeTruthy()
    await enregistrable()
    cliquer('Enregistrer…')
    cliquer('Enregistrer la version 3')
    await screen.findByText('Refusé.')
    expect(envoye(p, 'EcranModelesCourriers.Enregistrer')![0]).toMatchObject({ base: 2 })
    expect(poste.garde()).toContain('Passage saisi.')
  })

  it('le même paragraphe changé des deux côtés : celui de l’agent reste, et l’écran le dit', async () => {
    const poste = programme(<EcranModelesCourriers />)
    poste.ouvrir(pont([corps(...Lu)]))
    await waitFor(() => expect(texte()).toEqual(Lu))
    ecrire(1, 'Passage saisi.')
    await enregistrable()
    poste.ouvrir(pont([corps(...Lu), corps(Debut, 'Premier passage du collègue.', 'Second passage du collègue.', Fin)]))
    await waitFor(() => expect(texte()).toEqual([Debut, 'Passage saisi.', 'Second passage du collègue.', Fin]))
    expect(screen.getByText(/change aussi un passage que vous aviez changé/)).toBeTruthy()
  })

  it('« Abandonner les changements » efface ce qui était gardé', async () => {
    const poste = programme(<EcranModelesCourriers />)
    poste.ouvrir(pont([corps(...Lu)]))
    await waitFor(() => expect(texte()).toEqual(Lu))
    ecrire(1, 'Passage saisi.')
    await enregistrable()
    expect(poste.garde()).not.toBeNull()
    cliquer('Enregistrer…')
    cliquer('Abandonner les changements')
    expect(poste.garde()).toBeNull()
    expect(texte()).toEqual(Lu)
  })
})

/** Les deux ecrans qui suivent ne font rien remplir : leurs criteres et leurs lignes cochees reviennent AVEC une saisie, sans en commencer une. */
function Temoin() {
  const [texte, setTexte] = useBrouillon('témoin', '')
  return <input aria-label="Témoin" data-saisie-tenue="" value={texte} onChange={(e) => setTexte(e.target.value)} />
}

describe('Actes numérisés', () => {
  const pont = { 'EcranActes.Trouver': () => ({ categories: [], mode: 'serveur', message: null, lignes: [1, 2].map((n) => ({
    rang: n, id: `a${n}`, dossier: `00417${n}`, depot: `D${n}`, denomination: `SOCIETE ${n}`, categorieLisible: '', abrege: '', description: '', depose: '',
    acte: '', cloture: '', confidentiel: false, demat: true, anomalie: '', numerisable: true })) }) }

  it('les critères et les lignes cochées reviennent, sans commencer une saisie', async () => {
    const poste = programme(<><Temoin /><EcranActes ouvrirDossier={vi.fn()} /></>)
    poste.ouvrir(pont)
    await screen.findByText('SOCIETE 2')
    saisir('Abrégé pièce', 'BILAN')
    saisir("Nombre maxi. d'actes affichés", '12')
    fireEvent.click(screen.getByRole('checkbox', { name: 'Cocher l\'acte D2' }))
    expect(poste.garde()).toBeNull()
    expect(poste.entiere()).toBe(true)
    saisir('Témoin', 'x')
    expect(poste.garde()).not.toContain('SOCIETE')
    poste.ouvrir(pont)
    await screen.findByText('SOCIETE 2')
    expect([champ('Abrégé pièce').value, champ("Nombre maxi. d\'actes affichés").value]).toEqual(['BILAN', '12'])
    expect(document.querySelectorAll('tr.rig-lm-cochee')).toHaveLength(1)
  })
})

describe('Annonces BODACC', () => {
  const pont = { 'EcranBodacc.Annonces': () => ({ mode: 'demo', message: null, annonces: [], total: 0, aujourdhui: '2026-09-09', periode: '' }) }

  it('l’onglet, les critères et la ligne dépliée reviennent, sans commencer une saisie', async () => {
    const poste = programme(<><Temoin /><EcranBodacc ouvrirDossier={vi.fn()} /></>)
    poste.ouvrir(pont)
    await screen.findByText('Changement de gérant')
    cliquer(/^BODACC déjà envoyé/)
    saisir('Num bordereau', 'BD-2610')
    fireEvent.click(screen.getAllByRole('button', { name: 'Déplier la ligne' })[0]!)
    expect(poste.garde()).toBeNull()
    expect(poste.entiere()).toBe(true)
    saisir('Témoin', 'x')
    poste.ouvrir(pont)
    await screen.findByText('Dépôt des comptes 2025')
    expect(champ('Num bordereau').value).toBe('BD-2610')
    expect(document.querySelector('.rig-lm-detail')!.textContent).toContain('A2026-1150')
  })
})
