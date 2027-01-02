import { afterEach, describe, expect, it } from 'vitest'
import { cleanup, fireEvent, screen, waitFor } from '@testing-library/react'
import { EcranArrivee } from './EcranArrivee'
import { EcranCoffreFort } from './EcranCoffreFort'
import { EcranEncaissements } from './EcranEncaissements'
import { EcranEtiquettes } from './EcranEtiquettes'
import { EcranFactures } from './EcranFactures'
import { EcranFicheClient } from './EcranFicheClient'
import { EcranRecommandes } from './EcranRecommandes'
import { contexteDossier } from '../test/dossier'
import { installerFauxPont, retirerFauxPont } from '../test/faux-pont'
import { monterAvecSaisie } from '../test/programme-rouvert'

// LES ECRANS DU GUICHET ET DE L'ARGENT REVIENNENT REMPLIS (lot 4 du plan « les saisies commencees survivent a la fermeture », 22/12/2026) :
// saisir, fermer, rouvrir avec le seul contenu garde. La reponse de depart du serveur n'ecrase rien ; intacte, elle n'est pas une saisie.

afterEach(() => { cleanup(); retirerFauxPont() })

const champ = (libelle: string) => screen.getByLabelText<HTMLInputElement>(libelle)
const valeur = (libelle: string) => champ(libelle).value
const saisir = (libelle: string, value: string) => fireEvent.change(champ(libelle), { target: { value } })
const cliquer = (nom: string | RegExp) => fireEvent.click(screen.getByRole('button', { name: nom }))
const fait = () => ({ fait: true, message: 'Enregistré.', ids: ['26-9'], sansEcrivain: false })
const refuse = { fait: false, message: 'Refus du greffe.', ids: [], sansEcrivain: false }
const attendreReponses = () => new Promise((r) => { setTimeout(r, 0) })

describe('Arrivée', () => {
  const ouvrir = () => {
    let reponse: unknown = refuse
    const pont = installerFauxPont({
      'EcranArrivee.Trouver': () => ({ modes: [{ code: 'ACC', libelle: 'Accueil' }, { code: 'PTT', libelle: 'Poste' }], lignes: [], total: 0,
        aNumeriser: 0, mode: 'serveur', message: null }),
      'EcranArrivee.Choix': () => ({ mode: 'serveur', message: null, agents: [{ idV2: 4, nom: 'BENIER' }],
        types: [{ reference: 'IMM', nom: 'Immatriculation', numerisation: true }, { reference: 'DIV', nom: 'Divers', numerisation: false }] }),
      'EcranArrivee.EnregistrerPli': () => reponse,
    })
    return { ...monterAvecSaisie(<EcranArrivee ouvrirDemande={() => {}} />), pont, repondre: (r: unknown) => { reponse = r } }
  }
  const expediteur = () => screen.getByPlaceholderText<HTMLInputElement>('expéditeur')

  it('le pli commencé revient, ses demandes et les filtres aussi ; un refus le garde, enregistré il est effacé', async () => {
    const { pont, garde, enCours, rouvrir, tenue, repondre } = ouvrir()
    await screen.findByRole('option', { name: 'Poste' })
    fireEvent.change(expediteur(), { target: { value: 'DUPONT' } })
    cliquer('Enregistrer un pli')
    await screen.findByRole('option', { name: 'Immatriculation' })
    expect([enCours(), valeur('Mode du pli')]).toEqual([false, 'PTT'])   // ouvrir le panneau, son mode propose : rien de saisi
    saisir('Date du pli', '2026-12-20')
    saisir('Type de la demande 1', 'IMM')
    saisir('Nom de la demande 1', 'SCI DU PARC')
    fireEvent.click(champ('Numérisation de la demande 1'))
    saisir('Utilisateur désigné de la demande 1', '4')
    cliquer('Ajouter une demande')
    saisir('Nom de la demande 2', 'SCI DU LAC')

    rouvrir()
    expect(tenue()).toBe(true)
    saisir('Nom de la demande 1', 'SCI DU BOIS')   // avant meme la reponse des types : sa numerisation reste
    await screen.findAllByRole('option', { name: 'Immatriculation' })
    expect(['Mode du pli', 'Date du pli', 'Type de la demande 1', 'Nom de la demande 1', 'Utilisateur désigné de la demande 1', 'Nom de la demande 2'].map(valeur))
      .toEqual(['PTT', '2026-12-20', 'IMM', 'SCI DU BOIS', '4', 'SCI DU LAC'])
    expect(champ('Numérisation de la demande 1').checked).toBe(true)
    expect(expediteur().value).toBe('DUPONT')

    cliquer('Enregistrer')
    await screen.findByText(/Refus du greffe/)
    expect(garde()).toContain('SCI DU BOIS')
    repondre(fait())
    cliquer('Enregistrer')
    await screen.findByText('Enregistré.')
    await waitFor(() => expect(pont.appels).toHaveBeenCalledWith('EcranArrivee.Trouver', expect.objectContaining({ critNumArrivee: '26-9' })))
    expect(pont.appels).toHaveBeenCalledWith('EcranArrivee.EnregistrerPli', { mode: 'PTT', date: '2026-12-20', demandes: [
      expect.objectContaining({ typeDemande: 'IMM', numerisation: true, utilisateurDesigne: '4' }), expect.objectContaining({ nom: 'SCI DU LAC' })] })
    expect([garde(), screen.queryByLabelText('Mode du pli')]).toEqual([null, null])
  })

  it('« Annuler » oublie le pli', async () => {
    const { garde } = ouvrir()
    await screen.findByRole('option', { name: 'Poste' })
    cliquer('Enregistrer un pli')
    saisir('Nom de la demande 1', 'SCI DU PARC')
    expect(garde()).not.toBeNull()
    cliquer('Annuler')
    expect(garde()).toBeNull()
    cliquer('Enregistrer un pli')
    expect(valeur('Nom de la demande 1')).toBe('')
  })
})

describe('Encaissements', () => {
  const ligne = (n: number, montant: number) => ({ identifiant: `${n}/12`, idAffaire: n, idClient: 12, affaire: `Affaire ${n}`, client: 'SCI DU PARC',
    abrege: 'PARC', montant, soldeAffaire: montant, soldeClient: montant })
  type Ligne = ReturnType<typeof ligne>
  const depart = (ventilations: Ligne[]) => ({ mode: 'serveur', message: null, payeur: 'SCI DU PARC', adresseRecu: '1 rue du Parc',
    montant: ventilations.reduce((s, l) => s + l.montant, 0), ventilations,
    modes: [{ code: 'CH', libelle: 'Chèque' }, { code: 'CB', libelle: 'Carte bancaire' }, { code: 'VI', libelle: 'Virement' }] })
  const ouvrir = (...lignes: Ligne[]) => {
    let lu = depart(lignes)
    let reponse: unknown = refuse
    const pont = installerFauxPont({ 'EcranEncaissements.DateDuJour': () => '2026-12-22', 'EcranEncaissements.Depart': () => lu,
      'EcranEncaissements.Enregistrer': () => reponse })
    return { ...monterAvecSaisie(<EcranEncaissements dossier={contexteDossier({ numero: '2022B00301' })} />),
      envois: () => pont.appels.mock.calls.filter(([n]) => n === 'EcranEncaissements.Enregistrer'),
      relire: (...l: Ligne[]) => { lu = depart(l) }, repondre: (r: unknown) => { reponse = r } }
  }
  const valider = () => screen.getByRole<HTMLButtonElement>('button', { name: "Valider l'encaissement" })

  it('la saisie revient, la réponse de départ ne l\'écrase pas ; intacte, elle n\'est pas une saisie', async () => {
    const { garde, enCours, rouvrir, tenue, depliee } = ouvrir(ligne(1, 24000), ligne(2, 6000))
    await screen.findByText('Affaire 1')
    await screen.findByDisplayValue('2026-12-22')
    expect([enCours(), garde()]).toEqual([false, null])
    saisir('Montant encaissé', '100')
    expect(enCours()).toBe(true)
    saisir('Montant encaissé', '300.00')   // la valeur lue : plus rien de saisi
    expect(enCours()).toBe(false)
    saisir('Payeur', 'MARTIN')
    saisir('Mode', 'VI')
    saisir('Date de virement', '2026-12-19')
    saisir('Banque', 'BNP')
    saisir('N° de titre', 'VIR-77')
    saisir('Montant encaissé', '100')
    saisir('Montant pour Affaire 1', '100')
    fireEvent.click(screen.getByText('Affaire 2'))
    saisir('Adresse du reçu', '9 rue Neuve')
    saisir('Commentaire', 'premier versement')

    rouvrir()
    expect(tenue()).toBe(true)
    await screen.findByText('Affaire 1')
    await attendreReponses()
    expect(['Payeur', 'Mode', 'Date de virement', 'Banque', 'N° de titre', 'Montant encaissé', 'Montant pour Affaire 1', 'Adresse du reçu', 'Commentaire'].map(valeur))
      .toEqual(['MARTIN', 'VI', '2026-12-19', 'BNP', 'VIR-77', '100', '100', '9 rue Neuve', 'premier versement'])
    expect(screen.queryByLabelText('Montant pour Affaire 2')).toBeNull()   // decochee, elle le reste
    expect([valider().disabled, depliee()]).toEqual([false, true])   // le panneau ou elle a ete saisie est deplie
  })

  it('sans reçu : le choix revient', async () => {
    const { rouvrir } = ouvrir(ligne(1, 24000))
    await screen.findByText('Affaire 1')
    cliquer('Émettre un reçu')
    rouvrir()
    await screen.findByText('Affaire 1')
    expect(screen.getByRole('button', { name: 'Émettre un reçu' }).getAttribute('aria-pressed')).toBe('false')
  })

  it('déjà réglé entre-temps : l\'agent le lit, rien ne part en double', async () => {
    const { envois, relire, rouvrir } = ouvrir(ligne(1, 24000))
    await screen.findByText('Affaire 1')
    saisir('Commentaire', 'chèque du 22')
    relire()
    rouvrir()
    expect(await screen.findByText(/déjà réglé/i)).toBeTruthy()
    expect(valeur('Commentaire')).toBe('chèque du 22')
    expect(valider().disabled).toBe(true)
    fireEvent.click(valider())
    expect(envois()).toEqual([])
  })

  it('en partie réglé entre-temps : « Valider » attend que l\'agent ait vérifié', async () => {
    const { envois, relire, rouvrir } = ouvrir(ligne(1, 24000))
    await screen.findByText('Affaire 1')
    saisir('Montant encaissé', '100')
    relire(ligne(1, 14000))
    rouvrir()
    expect((await screen.findByText(/a changé depuis votre saisie/)).textContent).toMatch(/240,00 €.*140,00 €/)
    expect(valider().disabled).toBe(true)
    cliquer('J’ai vérifié, garder ma saisie')
    expect(valider().disabled).toBe(false)
    fireEvent.click(valider())
    await screen.findByText(/Refus du greffe/)
    expect(envois()).toHaveLength(1)
  })

  it('un refus garde la saisie ; enregistrée, elle est effacée', async () => {
    const { garde, repondre, relire } = ouvrir(ligne(1, 24000))
    await screen.findByText('Affaire 1')
    saisir('Montant encaissé', '100')
    cliquer('Émettre un reçu')
    fireEvent.click(valider())
    await screen.findByText(/Refus du greffe/)
    expect(garde()).toContain('100')
    relire(ligne(1, 14000))
    repondre(fait())
    fireEvent.click(valider())
    await waitFor(() => expect(valeur('Montant encaissé')).toBe('140.00'))
    expect(garde()).toBeNull()
    expect(screen.queryByText(/a changé depuis votre saisie/)).toBeNull()
  })

  it('un numéro de carte n\'est jamais gardé', async () => {
    const { garde } = ouvrir(ligne(1, 24000))
    await screen.findByText('Affaire 1')
    saisir('Banque', 'BNP')
    saisir('N° de titre', '4970 1000 0000 0055')   // un numero de carte, quel que soit le mode choisi
    saisir('Commentaire', 'payé avec 4970100000000055')
    expect(garde()).toContain('BNP')
    expect(garde()).not.toContain('4970')
    saisir('Mode', 'CB')
    saisir('N° de titre', '0055')
    expect(garde()).not.toContain('0055')
  })
})

describe('Factures', () => {
  const article = { id: 1, code: 'IMM01', libelle: 'Immatriculation lue', quantite: 1, prixUht: 100, tauxTva: 20, bodacc: 0, inpi: 0, autre: 0, ttc: 120, commentaire: '' }
  const demande = (partiel: Record<string, unknown> = {}) => ({ numero: 'D1', client: 'PARC', nom: 'SCI DU PARC', adresse: '', solde: 0, mode: 'serveur', message: null,
    facture: '', encaisse: 0, autresFactures: 0, articles: [article, { ...article, id: 2, libelle: 'Copie' }], ...partiel })
  const ouvrir = () => {
    let lue = demande()
    const pont = installerFauxPont({ 'EcranFactures.DateDuJour': () => '2026-12-22', 'EcranFactures.DemandeDe': () => lue,
      'EcranFactures.Facturer': () => { lue = demande({ facture: 'F1' }); return fait() } })
    return { ...monterAvecSaisie(<EcranFactures dossier={contexteDossier()} />), pont, relire: (p: Record<string, unknown>) => { lue = demande(p) } }
  }

  it('la saisie revient sur la demande relue ; intacte, elle n\'est pas une saisie', async () => {
    const { garde, enCours, rouvrir, tenue, depliee } = ouvrir()
    await screen.findByText('Immatriculation lue')
    await screen.findByDisplayValue('2026-12-22')
    expect([enCours(), garde()]).toEqual([false, null])
    const saisies = { 'N° de demande': 'D9', 'Tiers payeur': 'Débiteur', 'Références client': 'R-12', "A l'attention de": 'Mme PETIT', 'Montant encaissé': '50.25',
      "Date d'encaissement": '2026-12-19', 'Mode de paiement': 'Chèque', Banque: 'BNP', 'N° de titre': 'CH-9', Commentaire: 'acompte' }
    for (const [libelle, v] of Object.entries(saisies)) saisir(libelle, v)
    fireEvent.click(screen.getByText('Copie').closest('tr')!)
    cliquer('Tarifer')

    rouvrir()
    expect(tenue()).toBe(true)
    await screen.findByText('Immatriculation lue')
    await attendreReponses()
    expect(Object.fromEntries(Object.keys(saisies).map((l) => [l, valeur(l)]))).toEqual(saisies)
    expect(depliee()).toBe(true)
    expect(screen.getByText('Copie').closest('tr')!.textContent).toContain('Retiré')
    expect(screen.getByRole('button', { name: 'Tarifer' }).className).toContain('actif')
    expect(screen.queryByText(/a changé depuis votre saisie/)).toBeNull()
  })

  it.each([
    ['facturée', { facture: 'F1' }, /F1/],
    ['réglée', { facture: 'F1', encaisse: 240 }, /déjà réglé/i],
    ['changée de montant', { articles: [article] }, /240,00 €.*120,00 €/],
  ])('%s entre-temps : l\'agent le lit, « Valider la facture » attend', async (_cas, partiel, message) => {
    const { pont, relire, rouvrir } = ouvrir()
    await screen.findByText('Immatriculation lue')
    saisir('Montant encaissé', '50.25')
    relire(partiel)
    rouvrir()
    expect((await screen.findByText(/a changé depuis votre saisie/)).textContent).toMatch(message)
    expect(screen.queryByRole<HTMLButtonElement>('button', { name: 'Valider la facture' })?.disabled ?? true).toBe(true)
    expect(pont.appels.mock.calls.some(([n]) => n === 'EcranFactures.Facturer')).toBe(false)
    cliquer('J’ai vérifié, garder ma saisie')
    expect([valeur('Montant encaissé'), screen.queryByText(/a changé depuis votre saisie/)]).toEqual(['50.25', null])
  })

  it('facture validée : la saisie est effacée ; le numéro de carte n\'est jamais gardé', async () => {
    const { garde } = ouvrir()
    await screen.findByText('Immatriculation lue')
    saisir('Mode de paiement', 'Carte bancaire')
    saisir('N° de titre', '4970100000000055')
    expect(garde()).toContain('Carte bancaire')
    expect(garde()).not.toContain('4970')
    cliquer('Valider la facture')
    await screen.findByText('Articles de la facture F1')
    expect(garde()).toBeNull()
    expect(screen.queryByText(/a changé depuis votre saisie/)).toBeNull()
  })
})

describe('Fiche client', () => {
  const clients = [7, 8].map((id) => ({ id, compte: `C${id}`, abrege: `CL${id}`, nom: `CLIENT ${id}`, groupe: '', statut: 'Actif', type: '' }))
  const ouvrir = () => {
    const base = { nomBrut: 'CLIENT 8', mail: 'a@exemple.fr', notes: '' }
    let reponse: unknown = refuse
    let liste = clients
    const pont = installerFauxPont({
      'EcranFicheClient.Clients': () => ({ mode: 'serveur', message: null, total: liste.length, clients: liste }),
      'EcranFicheClient.Fiche': (id) => ({ mode: 'serveur', message: null, mouvements: [], contacts: [],
        fiche: { prenom: '', telPrincipal: '', telPortable: '', ...(id === 8 ? { ...base, nom: base.nomBrut } : { nom: 'CLIENT 7', nomBrut: 'CLIENT 7', mail: '', notes: '' }) } }),
      'EcranFicheClient.Enregistrer': () => reponse,
    })
    return { ...monterAvecSaisie(<EcranFicheClient />), pont, base, repondre: (r: unknown) => { reponse = r }, lister: (l: typeof clients) => { liste = l } }
  }
  const choisir8 = async () => {
    await waitFor(() => expect(valeur('Raison sociale')).toBe('CLIENT 7'))
    saisir('Choisir un client', '8')
    await waitFor(() => expect(valeur('Raison sociale')).toBe('CLIENT 8'))
  }

  it('la fiche modifiée revient ouverte ; seuls les champs changés se reposent sur la fiche relue', async () => {
    const { garde, base, rouvrir, tenue, repondre, pont } = ouvrir()
    await choisir8()
    expect(garde()).toBeNull()
    saisir('Notes client', 'relancer')
    saisir('Principal', '03 22')
    saisir('E-mail du client', 'x')
    saisir('E-mail du client', 'a@exemple.fr')   // remis a la valeur lue : plus une saisie
    base.mail = 'corrige@exemple.fr'
    rouvrir()
    await waitFor(() => expect(valeur('Raison sociale')).toBe('CLIENT 8'))
    expect(tenue()).toBe(true)
    expect(['Notes client', 'Principal', 'E-mail du client'].map(valeur)).toEqual(['relancer', '03 22', 'corrige@exemple.fr'])
    expect(screen.getByLabelText('Notes client').closest('.rig-criteres')).toBeNull()   // la fiche ne se replie pas
    cliquer('Valider la fiche')
    await screen.findByText(/Refus du greffe/)
    expect(garde()).toContain('relancer')
    repondre(fait())
    cliquer('Valider la fiche')
    await screen.findByText('Enregistré.')
    expect(pont.appels).toHaveBeenCalledWith('EcranFicheClient.Enregistrer', 8, { notes: 'relancer', telPrincipal: '03 22' })
    expect(garde()).toBeNull()
  })

  it('écrite juste avant le plantage : la base porte déjà la valeur, plus rien à finir', async () => {
    const { garde, base, rouvrir } = ouvrir()
    await choisir8()
    saisir('Notes client', 'relancer')
    base.notes = 'relancer'
    rouvrir()
    await waitFor(() => expect(garde()).toBeNull())
    expect(valeur('Notes client')).toBe('relancer')
  })

  it('un client sorti de la liste rouvre quand même sa fiche commencée', async () => {
    const { rouvrir, lister } = ouvrir()
    await choisir8()
    saisir('Notes client', 'relancer')
    lister(clients.slice(0, 1))
    rouvrir()
    await waitFor(() => expect(valeur('Notes client')).toBe('relancer'))
    expect([valeur('Choisir un client'), valeur('Raison sociale')]).toEqual(['8', 'CLIENT 8'])
  })
})

describe('Coffre-fort', () => {
  it('le coffre par défaut saisi, les filtres et la liste choisie reviennent ; l\'arrivée des dépôts n\'y change rien', async () => {
    installerFauxPont({ 'EcranCoffreFort.Depots': () => ({ mode: 'serveur', message: null, depots: [], total: 0 }) })
    const { enCours, rouvrir, tenue, depliee } = monterAvecSaisie(<EcranCoffreFort />)
    await screen.findByRole('button', { name: /^Déjà transmis/, pressed: true })
    cliquer(/^A transmettre/)
    saisir('Du', '2026-12-01')
    cliquer('Audience')
    saisir("Nombre de lignes d'historique", '35')
    expect(enCours()).toBe(false)   // des criteres ne sont pas une saisie
    saisir('Coffre par défaut', 'COFFRE_BLANC')
    rouvrir()
    expect(tenue()).toBe(true)
    await attendreReponses()
    expect(['Coffre par défaut', 'Du', "Nombre de lignes d'historique"].map(valeur)).toEqual(['COFFRE_BLANC', '2026-12-01', '35'])
    expect(screen.getByRole('button', { name: /^A transmettre/ }).getAttribute('aria-pressed')).toBe('true')
    expect(screen.getByRole('button', { name: 'Audience' }).className).toContain('actif')
    expect(depliee()).toBe(true)
    saisir('Coffre par défaut', 'COFFRE_LEROY')
    expect(enCours()).toBe(false)
  })
})

describe('Lettres recommandées', () => {
  const ouvrir = () => {
    let reponse: unknown = refuse
    const pont = installerFauxPont({
      'EcranRecommandes.Lire': (jour) => ({ mode: 'serveur', message: null, jour, lettres: [], plageLrCommandee: true }),
      'EcranRecommandes.Saisir': () => reponse, 'EcranRecommandes.Retour': () => reponse, 'EcranRecommandes.Npai': () => reponse,
      'EcranRecommandes.Courrier': () => ({ mode: 'serveur', message: null, courrier: { idDemande: 1, numeroDemande: 'D26', formalite: 'IMMATRICULATION',
        dossier: null, siege: null, dejaTraite: null, actions: ['Enreg'], sansAction: null } }),
    })
    return { ...monterAvecSaisie(<EcranRecommandes />), pont, repondre: (r: unknown) => { reponse = r } }
  }
  const simple = () => screen.getByRole('radio', { name: 'Lettre simple' })

  it('la lettre commencée revient, au jour choisi ; un refus la garde, éditée elle est effacée', async () => {
    const { garde, enCours, rouvrir, tenue, repondre } = ouvrir()
    saisir('Jour des lettres', '2026-12-18')
    expect(enCours()).toBe(false)
    fireEvent.click(simple())
    saisir('Désignation du destinataire 1', 'SCI DU PARC')
    cliquer('Ajouter un destinataire')
    saisir('Adresse du destinataire 2', '1 rue du Lac')
    saisir('Exemplaires du destinataire 2', '3')
    rouvrir()
    expect(tenue()).toBe(true)
    await attendreReponses()
    expect(['Jour des lettres', 'Désignation du destinataire 1', 'Adresse du destinataire 2', 'Exemplaires du destinataire 2'].map(valeur))
      .toEqual(['2026-12-18', 'SCI DU PARC', '1 rue du Lac', '3'])
    expect(simple().getAttribute('aria-checked')).toBe('true')
    cliquer('Éditer les lettres')
    await screen.findByText(/Refus du greffe/)
    expect(garde()).toContain('SCI DU PARC')
    repondre(fait())
    cliquer('Éditer les lettres')
    await screen.findByText('Enregistré.')
    expect(garde()).toBeNull()
    expect(simple().getAttribute('aria-checked')).toBe('true')   // pour la lettre suivante
  })

  it('le retour d\'un pli revient sur son panneau ; enregistré, il est effacé et sa modalité reste pour le pli suivant', async () => {
    const { garde, rouvrir, repondre } = ouvrir()
    cliquer("Retour d'un pli")
    saisir('Numéro du recommandé', '2C 034 739 9335 0')
    saisir('Modalité de retour', 'NPAI')
    saisir('Date de réception', '2026-12-17')
    rouvrir()
    expect(['Numéro du recommandé', 'Modalité de retour', 'Date de réception'].map(valeur)).toEqual(['2C 034 739 9335 0', 'NPAI', '2026-12-17'])
    repondre(fait())
    cliquer('Enregistrer le retour')
    await screen.findByText('Enregistré.')
    expect([garde(), valeur('Numéro du recommandé'), valeur('Modalité de retour')]).toEqual([null, '', 'NPAI'])
  })

  it('le courrier revenu : son numéro revient, le courrier est RELU, jamais gardé', async () => {
    const { garde, rouvrir, pont, repondre } = ouvrir()
    cliquer('Courrier revenu (NPAI)')
    saisir('Courrier revenu', 'D26')
    cliquer('Rechercher')
    await screen.findByText('IMMATRICULATION')
    expect(garde()).not.toContain('IMMATRICULATION')
    rouvrir()
    expect(valeur('Courrier revenu')).toBe('D26')
    await screen.findByText('IMMATRICULATION')
    repondre(fait())
    cliquer('Enregistrement du NPAI')
    await screen.findByText('Enregistré.')
    expect(pont.appels).toHaveBeenCalledWith('EcranRecommandes.Npai', 'D26', 'Enreg')
    expect(garde()).toBeNull()
  })
})

describe('Étiquettes des déclarations', () => {
  it('le jour saisi revient, le jour proposé ne l\'écrase pas ; la planche éditée le finit', async () => {
    let planche: unknown = null
    installerFauxPont({
      'EcranEtiquettes.Lire': () => ({ mode: 'serveur', message: null, jour: '2026-12-22', refus: null }),
      'EcranEtiquettes.Editer': () => planche ? { mode: 'serveur', message: null, planche } : { mode: 'rejete', message: 'Aucun élément trouvé', planche: null },
    })
    const { garde, rouvrir, tenue, depliee } = monterAvecSaisie(<EcranEtiquettes />)
    await waitFor(() => expect(valeur('Jour des formalités')).toBe('2026-12-22'))
    expect(garde()).toBeNull()
    saisir('Jour des formalités', '2026-12-15')
    rouvrir()
    expect(tenue()).toBe(true)
    await attendreReponses()
    expect([valeur('Jour des formalités'), depliee()]).toEqual(['2026-12-15', true])
    cliquer('Éditer les étiquettes')
    await screen.findByText(/Aucun élément trouvé/)
    expect(garde()).toContain('2026-12-15')
    planche = { fichier: 'planche.pdf', pdf: '', etiquettes: 2, pages: 1 }
    cliquer('Éditer les étiquettes')
    await screen.findByText(/2 étiquettes sur 1 page/)
    expect([garde(), valeur('Jour des formalités')]).toEqual([null, '2026-12-15'])
  })
})
