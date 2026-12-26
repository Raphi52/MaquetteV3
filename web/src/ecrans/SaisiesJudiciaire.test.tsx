// LES ECRANS DU JUDICIAIRE REVIENNENT REMPLIS (plan-faba250a, lot 5, 22/12/2026) : saisir, fermer, rouvrir avec ce qui etait garde. Un
// describe par ecran ; le C# est simule, l'ecran et sa saisie sont les vrais (src/test/programme-rouvert.tsx).

import { afterEach, describe, expect, it, vi } from 'vitest'
import { cleanup, fireEvent, screen, waitFor, within } from '@testing-library/react'
import { retirerFauxPont } from '../test/faux-pont'
import { programme } from '../test/programme-rouvert'
import { oublierRepliCriteres, oublierVuesDeSession } from '../composants/ListeModerne'
import { EcranActeurs } from './EcranActeurs'
import { EcranAudiences } from './EcranAudiences'
import { EcranCloture } from './EcranCloture'
import { EcranConsultationJud } from './EcranConsultationJud'
import { EcranDepotsJud } from './EcranDepotsJud'
import { EcranGedJud } from './EcranGedJud'
import { EcranGestionAudiences } from './EcranGestionAudiences'
import { EcranRedaction } from './EcranRedaction'

afterEach(() => { cleanup(); retirerFauxPont(); oublierVuesDeSession(); oublierRepliCriteres() })

const fait = { fait: true, message: 'Ecrit.', sansEcrivain: false, ids: [] }
const refuse = { fait: false, message: 'Non.', sansEcrivain: false, ids: [] }
/** Un geste du C# : il refuse tant que le test ne dit pas le contraire. */
const geste = (reponse: unknown = refuse) => vi.fn((..._: unknown[]): unknown => reponse)
const champ = (libelle: string) => screen.getByLabelText<HTMLInputElement & { options: HTMLOptionsCollection }>(libelle, { selector: 'input, select, textarea' })
const poser = (libelle: string, value: string) => fireEvent.change(champ(libelle), { target: { value } })
const bouton = (name: string | RegExp) => screen.getByRole<HTMLButtonElement>('button', { name })
const cliquer = (name: string | RegExp) => fireEvent.click(bouton(name))
const lignesDe = (c: HTMLElement) => [...c.querySelectorAll<HTMLTableRowElement>('tbody tr:not(.rig-lm-detail)')]

describe('Redaction', () => {
  const decision = (id: number, affaire: string, partiel: Record<string, unknown> = {}) => ({
    id, numero: 'N' + id, affaire, delibere: true, typeDecision: '', sensGeneral: '', ressort: '', date: '', datePrevue: '', miseEnDelibere: '',
    prononce: '', avantDireDroit: '', contradictoire: '', executionProvisoire: '', debatsPublics: false, decisionPublique: false,
    mesureInstruction: false, documents: 0, mesures: [], ...partiel,
  })
  const reponses = (decisions: unknown[], autres = {}) => ({
    'EcranRedaction.Decisions': () => ({ decisions, mode: 'serveur', message: null }),
    'EcranRedaction.Listes': () => ({ listes: [{ champ: 'Ressort', obligatoire: false, valeurs: [{ valeur: 'P', libelle: 'Premier ressort' }, { valeur: 'D', libelle: 'Dernier ressort' }] }] }),
    ...autres,
  })

  it('deux decisions gardent chacune la leur ; la fiche relue garde la correction d\'un collegue ; ecrite, plus rien n\'est garde', async () => {
    const poste = programme(<EcranRedaction />)
    poste.ouvrir(reponses([decision(1, 'AMITEL'), decision(2, 'MARTIN')]))
    fireEvent.click(await screen.findByRole('button', { name: 'Modifier la décision' }))
    expect(poste.garde()).toBeNull()   // ouvrir la modification n'est pas saisir
    poser('Ressort', 'P')
    cliquer('N2 — MARTIN')
    cliquer('Modifier la décision')
    poser('Date prévue', '2027-01-15')
    expect(poste.garde()).not.toMatch(/MARTIN|AMITEL/)
    const valider = geste()
    poste.ouvrir(reponses([decision(1, 'AMITEL'), decision(2, 'MARTIN', { ressort: 'Dernier ressort' })], { 'EcranRedaction.Valider': valider }))
    await waitFor(() => expect(champ('Date prévue').value).toBe('2027-01-15'))
    expect(bouton('N2 — MARTIN').className).toContain('actif')
    expect(champ('Ressort').value).toBe('D')
    cliquer('Valider')
    await screen.findByText('Non.')
    expect(poste.garde()).toContain('2027-01-15')
    cliquer('N1 — AMITEL')
    expect(champ('Ressort').value).toBe('P')
    valider.mockReturnValue(fait)
    cliquer('Valider')
    await waitFor(() => expect(valider).toHaveBeenLastCalledWith(1, expect.objectContaining({ Ressort: 'P' })))
    await waitFor(() => expect(poste.garde()).not.toContain('"P"'))
    cliquer('N2 — MARTIN')
    cliquer('Valider')
    await waitFor(() => expect(poste.garde()).toBeNull())
  })

  it('la decision a disparu : l\'agent le lit, aucune autre ne s\'ouvre a sa place ; en panne, rien n\'est dit perdu', async () => {
    const poste = programme(<EcranRedaction />)
    poste.ouvrir(reponses([decision(1, 'AMITEL'), decision(2, 'MARTIN')]))
    fireEvent.click(await screen.findByRole('button', { name: 'Modifier la décision' }))
    poser('Ressort', 'P')
    poste.ouvrir({ ...reponses([]), 'EcranRedaction.Decisions': () => ({ decisions: [], mode: 'erreur', message: 'Panne.' }) })
    await screen.findByText(/Panne\./)
    expect(screen.queryByText(/n’est plus dans la liste/)).toBeNull()
    poste.ouvrir(reponses([decision(2, 'MARTIN')]))
    await screen.findByText(/La décision que vous modifiiez n’est plus dans la liste/)
    expect(screen.queryByRole('button', { name: 'Valider' })).toBeNull()
    expect(poste.garde()).toContain('"P"')
  })
})

describe('Acteurs', () => {
  const acteur = (n: number, partiel: Record<string, unknown> = {}) => ({
    abrege: 'J' + n, civilite: 'MR', nom: 'NOM' + n, prenom: '', complementNom: '', adresse: '', tel: '010101010' + n, fax: '', mail: '', qualif: '', statut: '',
    chambre: '', section: '', debut: '', fin: null, bureau: '', nomCoffre: '', actif: true, type: 'Parquetier', siren: '', utilisateur: '', cle: 'Parquetier-' + n, ...partiel,
  })
  const reponses = (acteurs: unknown[], autres = {}) => ({ 'EcranActeurs.Acteurs': () => ({ mode: 'serveur', message: null, acteurs, total: acteurs.length }), ...autres })
  const choisir = async (n: number) => fireEvent.click((await screen.findAllByText('MR NOM' + n))[0]!)

  it('chaque acteur garde ses coordonnees changees, posees sur sa fiche relue ; refuse, elles restent ; ecrites, plus rien', async () => {
    const poste = programme(<EcranActeurs />)
    poste.ouvrir(reponses([acteur(1), acteur(2)]))
    await choisir(1)
    poser('Fax', '0322000001')
    await choisir(2)
    poser('E-mail', 'deux@exemple.fr')
    poser('Telephone', '9'); poser('Telephone', '0101010102')   // remis a sa valeur lue
    expect(poste.garde()).not.toMatch(/NOM|010101010/)
    const enregistrer = geste()
    poste.ouvrir(reponses([acteur(1), acteur(2, { tel: '0199999999' })], { 'EcranActeurs.EnregistrerCoordonnees': enregistrer }))
    await waitFor(() => expect(champ('E-mail').value).toBe('deux@exemple.fr'))
    expect(champ('Telephone').value).toBe('0199999999')
    cliquer('Enregistrer les coordonnees')
    await screen.findByText('Non.')
    expect(enregistrer).toHaveBeenCalledWith('Parquetier-2', '0199999999', '', 'deux@exemple.fr')
    expect(poste.garde()).toContain('deux@exemple.fr')
    enregistrer.mockReturnValue(fait)
    cliquer('Enregistrer les coordonnees')
    await waitFor(() => expect(poste.garde()).not.toContain('deux@exemple.fr'))
    await choisir(1)
    expect(champ('Fax').value).toBe('0322000001')
    cliquer('Abandonner la saisie')
    expect(poste.garde()).toBeNull()
  })

  it('l\'acteur passe inactif revient ouvert et le montre ; disparu, l\'agent le lit', async () => {
    const poste = programme(<EcranActeurs />)
    poste.ouvrir(reponses([acteur(1), acteur(2)]))
    await choisir(1)
    poser('Fax', '0322000001')
    poste.ouvrir(reponses([acteur(1, { actif: false }), acteur(2)]))
    await waitFor(() => expect(champ('Fax').value).toBe('0322000001'))
    expect(document.querySelector('.rig-lm-fiche__etat')!.textContent).toContain('Inactif')
    poste.ouvrir(reponses([acteur(2)]))
    await screen.findByText(/L’acteur que vous corrigiez n’est plus dans la liste/)
    expect(screen.queryByLabelText('Fax')).toBeNull()
    expect(poste.garde()).toContain('0322000001')
  })
})

describe('Audiences', () => {
  const vue = (options: [string, string][]) => () => ({
    mode: 'serveur', message: null, total: 0, lignes: [], types: [], chambres: [], sections: [], classements: [],
    options: options.map(([liste, code]) => ({ liste, code, libelle: 'L ' + code })),
  })
  const toutes: [string, string][] = [['type', 'CX'], ['type', 'RF'], ['chambre', 'INT'], ['chambre', 'PLD'], ['section', 'INT.LU'], ['section', 'PLD.LU'],
    ['classement', 'RE'], ['classement', 'RA']]
  const reponses = (options = toutes, autres = {}) => ({ 'EcranAudiences.DateProposee': () => '2026-12-29', 'EcranAudiences.Vue': vue(options), ...autres })
  const pret = () => waitFor(() => expect(champ('Chambre').options.length).toBeGreaterThan(0))

  it('la creation revient remplie ; refusee elle reste, creee elle n\'est plus gardee', async () => {
    const poste = programme(<EcranAudiences />)
    poste.ouvrir(reponses())
    await pret()
    await waitFor(() => expect(champ('Date d\'audience').value).toBe('2026-12-29'))
    expect(poste.garde()).toBeNull()   // les valeurs proposees ne sont pas une saisie
    expect(bouton(/^Saisie/).getAttribute('aria-expanded')).toBe('false')
    poser('Date d\'audience', '2027-02-03'); poser('Heure de debut', '14:30')
    poser('Type d\'audience', 'RF'); poser('Chambre', 'PLD'); poser('Section', 'PLD.LU')
    cliquer('Audience publique'); cliquer('L RE'); cliquer('L RA')
    const creer = geste()
    poste.ouvrir(reponses(toutes, { 'EcranAudiences.Creer': creer }))
    await pret()
    expect(['Date d\'audience', 'Heure de debut', 'Type d\'audience', 'Chambre', 'Section'].map((c) => champ(c).value))
      .toEqual(['2027-02-03', '14:30', 'RF', 'PLD', 'PLD.LU'])
    // Replie a chaque demarrage, le panneau cachait ce qui revenait.
    expect(bouton(/^Saisie/).getAttribute('aria-expanded')).toBe('true')
    cliquer('Creer l\'audience')
    await screen.findByText('Non.')
    expect(creer).toHaveBeenCalledWith({ date: '2027-02-03', heure: '14:30', type: 'RF', chambre: 'PLD', section: 'PLD.LU', classements: ['RA'], publique: false, nonDisponibleWeb: false })
    expect(poste.garde()).toContain('PLD.LU')
    creer.mockReturnValue(fait)
    cliquer('Creer l\'audience')
    await waitFor(() => expect(poste.garde()).toBeNull())
  })

  it('une chambre qui n\'existe plus n\'est pas remplacee par la premiere : l\'agent le lit', async () => {
    const poste = programme(<EcranAudiences />)
    poste.ouvrir(reponses())
    await pret()
    poser('Chambre', 'PLD'); poser('Section', 'PLD.LU')
    const creer = geste()
    poste.ouvrir(reponses(toutes.filter(([, code]) => !code.startsWith('PLD')), { 'EcranAudiences.Creer': creer }))
    await screen.findByText(/n’est plus proposé.* : chambre, section/)
    expect([champ('Chambre').value, champ('Section').value]).toEqual(['', ''])
    cliquer('Creer l\'audience')
    await waitFor(() => expect(creer).toHaveBeenCalledWith(expect.objectContaining({ chambre: '', section: '' })))
    poser('Chambre', 'INT')
    expect(screen.queryByText(/n’est plus proposé/)).toBeNull()
  })
})

describe('Depots judiciaires', () => {
  const instance = (numero: string) => ({ numero, denomination: 'SOC ' + numero, nature: '', chambre: '', ouverture: '', dernierEvenement: '', etat: 'En cours', statut: 'action',
    aFacturer: false, dossier: numero })
  const reponses = (numeros: string[], codes = ['DJ38', 'DJ39'], autres = {}) => ({
    'EcranDepotsJud.DateDuJour': () => '2026-12-22', 'EcranDepotsJud.Vue': () => ({ mode: 'serveur', message: null, total: numeros.length, lignes: numeros.map(instance) }),
    'EcranDepotsJud.Codes': () => ({ codes: codes.map((code) => ({ code, libelle: '' })), message: null }), ...autres,
  })
  const commencer = async () => {
    const poste = programme(<EcranDepotsJud ouvrirDossier={vi.fn()} />)
    const { container } = poste.ouvrir(reponses(['J1', 'J2']))
    await screen.findByText('SOC J2')
    cliquer('Nouvel evenement survenu')
    fireEvent.click(lignesDe(container)[1]!.querySelector('.rig-lm-chevron')!)
    await waitFor(() => expect(champ('Evenement survenu').value).toBe('DJ38'))
    expect(poste.garde()).toBeNull()
    poser('Evenement survenu', 'DJ39'); poser('Date de l\'evenement', '2026-12-01')
    fireEvent.click(champ('Editer un certificat de dépôt'))
    return poste
  }

  it('l\'etape, l\'instance depliee et l\'evenement reviennent ; refuse il reste, depose il n\'est plus garde', async () => {
    const poste = await commencer()
    const deposer = geste()
    poste.ouvrir(reponses(['J1', 'J2'], undefined, { 'EcranDepotsJud.Deposer': deposer }))
    await waitFor(() => expect(champ('Evenement survenu').value).toBe('DJ39'))
    fireEvent.click(await screen.findByRole('button', { name: 'Enregistrer le depot sur J2' }))
    await screen.findByText('Non.')
    expect(deposer).toHaveBeenCalledWith('J2', 'DJ39', '2026-12-01', true)
    expect(poste.garde()).toContain('DJ39')
    deposer.mockReturnValue(fait)
    cliquer('Enregistrer le depot sur J2')
    await waitFor(() => expect(poste.garde()).toBeNull())
  })

  it('instance disparue, ou evenement qui ne lui est plus propose : l\'agent le lit, rien ne part a la place', async () => {
    const poste = await commencer()
    poste.ouvrir(reponses(['J1', 'J2'], ['DJ38']))
    await screen.findByText(/L’événement DJ39 n’est pas proposé pour J2/)
    expect(bouton('Enregistrer le depot sur J2').disabled).toBe(true)
    poste.ouvrir(reponses(['J1']))
    await screen.findByText(/L’instance J2 n’est plus dans la liste/)
    expect(screen.queryByRole('button', { name: /^Enregistrer le depot/ })).toBeNull()
  })
})

describe('Consultation judiciaire', () => {
  const affaire = (id: string, etatTraitement = 'En attente') => ({ id, affaire: 'R' + id, denomination: 'SOC ' + id, etatDemat: 'Validé', etatTraitement, typeRejet: '',
    creation: '2026-12-01', traitement: null, nbPieces: null, anomalies: '', motifRejet: '', xml: '', dossier: '' })
  const reponses = (lignes: unknown[], autres = {}) => ({ 'EcranConsultationJud.Vue': () => ({ mode: 'serveur', message: null, total: lignes.length, lignes }), ...autres })
  const commencer = async () => {
    const poste = programme(<EcranConsultationJud ouvrirDossier={vi.fn()} />)
    poste.ouvrir(reponses([affaire('1'), affaire('2')]))
    fireEvent.click(await screen.findByText('SOC 2'))
    expect(poste.garde()).toBeNull()
    poser('Type rejet', 'PAIEMENT'); poser('Motif rejet', 'chèque sans provision')
    return poste
  }

  it('l\'affaire choisie et le traitement saisi reviennent ; refuse il reste, ecrit il n\'est plus garde', async () => {
    const poste = await commencer()
    expect(poste.garde()).not.toContain('SOC')
    const traiter = geste()
    poste.ouvrir(reponses([affaire('1'), affaire('2')], { 'EcranConsultationJud.Traiter': traiter }))
    await waitFor(() => expect(champ('Motif rejet').value).toBe('chèque sans provision'))
    expect(champ('Type rejet').value).toBe('PAIEMENT')
    cliquer('Valider')
    await screen.findByText('Non.')
    expect(traiter).toHaveBeenCalledWith('2', 'R', 'PAIEMENT', 'chèque sans provision')
    expect(poste.garde()).toContain('chèque')
    traiter.mockReturnValue(fait)
    cliquer('Valider')
    await waitFor(() => expect(poste.garde()).toBeNull())
  })

  it('un lot ecrit en partie : la saisie reste gardee pour les affaires refusees', async () => {
    const poste = await commencer()
    const traiter = vi.fn((id: unknown) => (id === '1' ? fait : refuse))
    poste.ouvrir(reponses([affaire('1'), affaire('2')], { 'EcranConsultationJud.Traiter': traiter }))
    await waitFor(() => expect(champ('Motif rejet').value).toBe('chèque sans provision'))
    fireEvent.click(screen.getByRole('checkbox', { name: 'Tout cocher' }))
    cliquer('Traiter (2)')
    fireEvent.click(within(screen.getByRole('alertdialog')).getByRole('button', { name: 'Oui' }))
    await screen.findByText(/1 affaire\(s\) traitée\(s\) sur 2/)
    expect(poste.garde()).toContain('chèque')
  })

  it('traitee entre-temps, ou disparue : l\'agent le lit', async () => {
    const poste = await commencer()
    poste.ouvrir(reponses([affaire('1'), affaire('2', 'Accepté')]))
    await screen.findByText(/R2 n’est plus en attente \(Accepté\)/)
    expect(screen.queryByRole('button', { name: 'Valider' })).toBeNull()
    poste.ouvrir(reponses([affaire('1')]))
    await screen.findByText(/L’affaire que vous traitiez n’est plus dans la liste/)
    expect(poste.garde()).toContain('chèque')
  })
})

describe('GED judiciaire', () => {
  const doc = (n: number, partiel: Record<string, unknown> = {}) => ({
    id: 'v' + n, decision: 'Piece ' + n, minute: '', instance: '2026J' + n, typeEntite: 'Instance', codeTypeEntite: 'INS', idEntite: 70 + n, nature: 'Assignation', codeNature: 'AS',
    dateDecision: null, datePrevue: '', nbLies: 0, etat: 'Validé', codeEtat: 'V', statut: 'ok', dossier: '', reception: null, commentaire: 'lu ' + n, motifRejet: '', historiques: [],
    document: 'G' + n, ...partiel,
  })
  const lien = (id: number, ordre: number | null = null) => ({ id, idInstance: 1, role: 'D' + id, libelle: 'Jugement', date: null, ordre })
  const reponses = (lignes: unknown[], autres = {}) => ({
    'EcranGedJud.Documents': () => ({ mode: 'serveur', message: null, total: lignes.length, lignes }),
    'EcranGedJud.Etats': () => ({ etats: [{ code: 'V', libelle: 'Validé' }, { code: 'R', libelle: 'Rejeté' }] }),
    'EcranGedJud.Natures': () => ({ etats: [{ code: 'AS', libelle: 'Assignation' }] }),
    'EcranGedJud.Modeles': () => ({ modeles: [] }),
    'EcranGedJud.CopiesConformes': () => ({ types: [{ valeur: 'COPIE_CONFORME', libelle: 'Copie certifiée conforme', parDefaut: false }] }), ...autres,
  })
  const ecran = () => programme(<EcranGedJud ouvrirDossier={vi.fn()} />)
  const libelleModif = () => within(screen.getByRole('group', { name: 'Modifier le document : à saisir' })).getByLabelText<HTMLInputElement>('Libellé')

  it('deux documents gardent chacun leur modification ; un geste refuse la garde, fait l\'efface', async () => {
    const poste = ecran()
    poste.ouvrir(reponses([doc(1), doc(2)]))
    fireEvent.click(await screen.findByText('Piece 1'))
    fireEvent.click(await screen.findByRole('button', { name: 'Modifier le document' }))
    expect(poste.garde()).toBeNull()
    fireEvent.change(libelleModif(), { target: { value: 'corrigé un' } })
    fireEvent.click(screen.getByText('Piece 2'))
    cliquer('Modifier le document')
    fireEvent.change(libelleModif(), { target: { value: 'corrigé deux' } })
    expect(poste.garde()).not.toMatch(/Piece/)
    expect(poste.garde()!.match(/lu [12]/g)).toEqual(['lu 1', 'lu 2'])   // ce que l'agent avait sous les yeux du champ touche, seul
    const modifier = geste()
    poste.ouvrir(reponses([doc(1), doc(2, { codeNature: 'CC' })], { 'EcranGedJud.Modifier': modifier }))
    await waitFor(() => expect(libelleModif().value).toBe('corrigé deux'))
    cliquer('Enregistrer')
    await screen.findByText('Non.')
    expect(modifier).toHaveBeenCalledWith('v2', 'V', '', 'corrigé deux', 'CC')
    modifier.mockReturnValue(fait)
    cliquer('Enregistrer')
    await waitFor(() => expect(poste.garde()).not.toContain('corrigé deux'))
    fireEvent.click(screen.getByText('Piece 1'))
    expect(libelleModif().value).toBe('corrigé un')
    cliquer('Annuler')
    expect(poste.garde()).toBeNull()
  })

  it('un destinataire propose s\'ajoute au courriel, une liste de diffusion par adresse, sans doublon ; garde a la fermeture', async () => {
    const poste = ecran()
    const envoyer = geste(fait)
    const proposes = [{ groupe: 'Affaire', designation: 'M. JUGE', adresse: 'juge@b.example' }, { groupe: 'Listes de diffusion', designation: 'Liste', adresse: 'a@b.example;juge@b.example' }]
    const avec = { 'EcranGedJud.Destinataires': () => ({ destinataires: proposes }), 'EcranGedJud.Diffuser': envoyer }
    poste.ouvrir(reponses([doc(1)], avec))
    fireEvent.click(await screen.findByText('Piece 1'))
    cliquer('Envoyer par e-mail')
    const choix = await screen.findByLabelText('Ajouter un destinataire connu')
    fireEvent.change(choix, { target: { value: '0' } })
    fireEvent.change(choix, { target: { value: '1' } })
    expect(poste.garde()).toContain('a@b.example')
    fireEvent.change(await screen.findByLabelText('Type de copie conforme'), { target: { value: 'COPIE_CONFORME' } })
    cliquer('Envoyer')
    await waitFor(() => expect(envoyer).toHaveBeenCalledWith(['G1'], [{ designation: 'M. JUGE', adresse: 'juge@b.example' }, { designation: 'Liste', adresse: 'a@b.example' }], 'Piece 1', '', '', 'COPIE_CONFORME'))
  })

  it('les decisions cochees se reposent sur la liste relue ; une decision disparue se dit et ne part pas', async () => {
    const poste = ecran()
    const decisions = (liste: unknown[]) => ({ 'EcranGedJud.Decisions': () => ({ mode: 'serveur', decisions: { numero: 'G1', libelle: '', decisions: liste, motif: null } }) })
    poste.ouvrir(reponses([doc(1)], decisions([lien(5, 1), lien(6), lien(7)])))
    fireEvent.click(await screen.findByText('Piece 1'))
    fireEvent.click(screen.getAllByRole('button', { name: 'Lier à une décision' }).at(-1)!)   // celui du document ouvert ; le premier est la barre des critères
    fireEvent.click(await screen.findByLabelText('D6 — Jugement'))
    fireEvent.click(champ('D7 — Jugement'))
    expect(poste.garde()).not.toContain('Jugement')
    const lier = geste(fait)
    // Un collegue a lie la 8 entre-temps ; la 7 n'existe plus.
    poste.ouvrir(reponses([doc(1)], { ...decisions([lien(5, 1), lien(6), lien(8, 2)]), 'EcranGedJud.Lier': lier }))
    await waitFor(() => expect(champ('D6 — Jugement').checked).toBe(true))
    await screen.findByText(/1 décision que vous aviez cochée n’est plus/)
    cliquer('Enregistrer')
    await waitFor(() => expect(lier).toHaveBeenCalledWith('G1', [5, 8, 6]))
    await waitFor(() => expect(poste.garde()).toBeNull())
  })

  it('l\'envoi par e-mail revient avec ses documents ; un document disparu se dit et ne part pas', async () => {
    const poste = ecran()
    const { container } = poste.ouvrir(reponses([doc(1), doc(2)]))
    await screen.findByText('Piece 2')
    fireEvent.click(within(lignesDe(container)[1]!).getByRole('checkbox'))
    fireEvent.click(screen.getByText('Piece 1'))
    cliquer('Envoyer par e-mail')
    expect(poste.garde()).toBeNull()
    poser('Adresse mail 1', 'me@exemple.fr'); poser('Texte', 'Bonjour')
    const diffuser = geste(fait)
    poste.ouvrir(reponses([doc(1)], { 'EcranGedJud.Diffuser': diffuser }))
    await waitFor(() => expect(champ('Adresse mail 1').value).toBe('me@exemple.fr'))
    await screen.findByText(/1 document à envoyer n’est plus dans la GED/)
    cliquer('Envoyer')
    await waitFor(() => expect(diffuser).toHaveBeenCalledWith(['G1'], [{ designation: '', adresse: 'me@exemple.fr' }], 'Piece 1', 'Bonjour', '', ''))
    await waitFor(() => expect(poste.garde()).toBeNull())
  })

  it('un fichier recu n\'est jamais garde, son libelle si ; le document disparu se dit', async () => {
    const poste = ecran()
    poste.ouvrir(reponses([doc(1)]))
    fireEvent.click(await screen.findByText('Piece 1'))
    cliquer('Insérer un document')
    fireEvent.change(document.querySelector('input[type=file]')!, { target: { files: [new File(['octets'], 'recu.pdf')] } })
    await waitFor(() => expect(poste.garde()).toContain('"perdu":1'))
    expect(poste.garde()).not.toMatch(/recu\.pdf|b2N0ZXRz/)
    poste.ouvrir(reponses([doc(1)]))
    await screen.findByText('Insérer un document — Instance 2026J1')
    expect(champ('Libellé').value).toBe('recu')
    expect(bouton('Ranger').disabled).toBe(true)
    poste.ouvrir(reponses([doc(2)]))
    await screen.findByText(/Le document que vous traitiez n’est plus dans la liste/)
    expect(screen.queryByRole('button', { name: 'Ranger' })).toBeNull()
  })
})

describe('Cloture', () => {
  const pc = (n: number, partiel: Record<string, unknown> = {}) => ({
    role: 'P' + n, affaire: 'SOC ' + n, demandeur: '', defendeur: 'SOC ' + n, chambre: '', audience: '', heureAppel: '', classement: '', limiteExamen: '2026-01-01', aFacturer: false,
    dernierCourrier: '', dossier: 'P' + n, numPc: 'P' + n, heureDebut: '', dirigeants: '', liquidateurs: 'ME ' + n, forfait: '', huissier: '', codePostalVille: '', acteSaisine: '', depot: '',
    facturation: '', auForfait: false, id: n, ...partiel,
  })
  const reponses = (lignes: unknown[], autres = {}) => ({
    'EcranCloture.Affaires': () => ({ mode: 'serveur', message: null, lignes, total: lignes.length, aujourdhui: '2026-12-22', huissiers: [{ id: 9, nom: 'SCP NEUF' }] }),
    'EcranCloture.Enrolements': () => ({ mode: 'serveur', message: null, lignes: [], total: 0 }), ...autres,
  })
  const ecran = () => programme(<EcranCloture ouvrirDossier={vi.fn()} />)

  it('la grille d\'enrolement revient ligne par ligne ; un liquidateur disparu se dit ; enrolee, elle n\'est plus gardee', async () => {
    const poste = ecran()
    poste.ouvrir(reponses([pc(1), pc(2)]))
    await screen.findByLabelText('Heure de début — ME 1')
    poser('Date d\'audience — ME 1', '2027-01-10'); poser('Heure de début — ME 1', '09:30'); poser('Huissier utilisé si vide ci-dessus — ME 1', '9')
    poser('Heure de début — ME 2', '14:00')
    expect(poste.garde()).not.toMatch(/SOC|NEUF/)
    const enroler = geste()
    poste.ouvrir(reponses([pc(1)], { 'EcranCloture.EnrolerSurSaisineOffice': enroler }))
    await screen.findByLabelText('Heure de début — ME 1')
    expect(['Date d\'audience', 'Heure de début', 'Huissier utilisé si vide ci-dessus'].map((c) => champ(`${c} — ME 1`).value)).toEqual(['2027-01-10', '09:30', '9'])
    expect(screen.getByText(/n’a plus de procédure à clôturer.*ME 2/)).toBeTruthy()
    cliquer('Enrôler sur saisine d\'office')
    await screen.findByText('Non.')
    expect(enroler).toHaveBeenCalledWith([1], [{ liquidateur: 'ME 1', dateAudience: '2027-01-10', heureAudience: '09:30', classement: '', heureAppel: '', huissier: '9' }], false)
    expect(poste.garde()).toContain('2027-01-10')
    enroler.mockReturnValue(fait)
    cliquer('Enrôler sur saisine d\'office')
    await waitFor(() => expect(poste.garde()).not.toContain('2027-01-10'))
    cliquer('Selection PC')
    cliquer('Retirer cette saisie')
    expect(poste.garde()).toBeNull()
  })

  it('requetes jouees en partie : l\'ecrite ne revient ni ne repart, le reste revient saisi', async () => {
    const poste = ecran()
    const lot = (faites: number[]) => vi.fn((demandes: unknown) => ({ recapitulatif: null, lignes: (demandes as { idPc: number }[]).map((d) => ({ idPc: d.idPc,
      resultat: faites.includes(d.idPc) ? fait : { ...refuse, erreurs: [{ champ: 'Requête › Saisine tribunal', message: 'exigée' }] } })) }))
    poste.ouvrir(reponses([pc(1), pc(2)], { 'EcranCloture.EnrolerSurRequete': lot([1]) }))
    fireEvent.click(await screen.findByRole('button', { name: 'Enrôler sur requête' }))
    expect(poste.garde()).toBeNull()   // ouvrir la grille n'est pas saisir
    poser('Demandeur — P1', 'M. UN'); poser('Demandeur — P2', 'M. DEUX')
    poser('N° de la procédure collective à ajouter', '2023RJ9')
    cliquer('Ajouter la PC')
    poser('Demandeur — 2023RJ9', 'M. NEUF')
    expect(poste.garde()).not.toContain('SOC')
    cliquer('Enrôler les requêtes (3)')
    await screen.findByText('enrôlée')
    // L'ecrite reste a l'ecran avec ce qui a ete envoye ; elle n'est plus a garder.
    expect([champ('Demandeur — P1').value, champ('Demandeur — P1').readOnly]).toEqual(['M. UN', true])
    expect(poste.garde()).not.toContain('M. UN')

    // Rouvert : la base montre ENCORE la 1 (une relecture en retard), elle ne revient pas pour autant.
    const second = lot([2, -1])
    poste.ouvrir(reponses([pc(1), pc(2)], { 'EcranCloture.EnrolerSurRequete': second }))
    await waitFor(() => expect(champ('Demandeur — P2').value).toBe('M. DEUX'))
    expect(champ('Demandeur — 2023RJ9').value).toBe('M. NEUF')
    expect(screen.queryByLabelText('Demandeur — P1')).toBeNull()
    cliquer('Enrôler les requêtes (2)')
    await waitFor(() => expect(second).toHaveBeenCalledTimes(1))
    expect((second.mock.calls[0]![0] as { idPc: number; numPc: string | null }[]).map((d) => [d.idPc, d.numPc])).toEqual([[2, null], [-1, '2023RJ9']])
    await waitFor(() => expect(poste.garde()).toBeNull())
  })

  it('programme coupe pendant l\'envoi : la requete partie sans reponse ne repart pas d\'elle-meme', async () => {
    const poste = ecran()
    poste.ouvrir(reponses([pc(1)], { 'EcranCloture.EnrolerSurRequete': () => new Promise(() => {}) }))
    fireEvent.click(await screen.findByRole('button', { name: 'Enrôler sur requête' }))
    poser('Demandeur — P1', 'M. UN')
    cliquer('Enrôler les requêtes (1)')
    const lot = vi.fn((..._: unknown[]) => ({ lignes: [{ idPc: 1, resultat: fait }], recapitulatif: null }))
    poste.ouvrir(reponses([pc(1)], { 'EcranCloture.EnrolerSurRequete': lot }))
    await screen.findByText(/P1 est partie sans réponse/)
    expect(champ('Demandeur — P1').value).toBe('M. UN')
    expect(bouton('Enrôler les requêtes (0)').disabled).toBe(true)
    cliquer('P1 n’est pas enrôlée : la renvoyer')
    cliquer('Enrôler les requêtes (1)')
    await waitFor(() => expect(lot).toHaveBeenCalledTimes(1))
    await waitFor(() => expect(poste.garde()).toBeNull())
  })

  it('une PC sortie de la selection se dit, ne part pas, et se retire', async () => {
    const poste = ecran()
    poste.ouvrir(reponses([pc(1), pc(2)]))
    fireEvent.click(await screen.findByRole('button', { name: 'Enrôler sur requête' }))
    poser('Demandeur — P1', 'M. UN'); poser('Demandeur — P2', 'M. DEUX')
    const lot = vi.fn((..._: unknown[]) => ({ lignes: [{ idPc: 2, resultat: fait }], recapitulatif: null }))
    poste.ouvrir(reponses([pc(2)], { 'EcranCloture.EnrolerSurRequete': lot }))
    await screen.findByText(/P1 n’est plus à clôturer/)
    expect(champ('Demandeur — P1').readOnly).toBe(true)
    cliquer('Enrôler les requêtes (1)')
    await waitFor(() => expect(lot).toHaveBeenCalledWith([expect.objectContaining({ idPc: 2, demandeur: 'M. DEUX' })], true))
    await waitFor(() => expect(poste.garde()).not.toContain('M. DEUX'))
    cliquer('Retirer P1 de la grille')
    expect(poste.garde()).toBeNull()
  })
})

describe('Gestion des audiences', () => {
  // Cet ecran ne se remplit pas : que des criteres de recherche (PROC_GESTAUDS n'ecrit rien dans RIG v2). Retrouver n'est pas saisir.
  it('ses criteres ne commencent aucune saisie, et la page n\'en suit aucun champ', async () => {
    const poste = programme(<EcranGestionAudiences />)
    poste.ouvrir({ 'EcranGestionAudiences.Vue': () => ({ mode: 'serveur', message: null, total: 0, lignes: [] }) })
    await screen.findByRole('button', { name: 'Rechercher' })
    poser('Du', '2026-12-01'); poser('Nombre de resultats maximum', '20')
    cliquer('Recherche par cabinets')
    expect([poste.garde(), poste.entiere()]).toEqual([null, true])
  })
})
