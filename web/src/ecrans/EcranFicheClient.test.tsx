import { afterEach, describe, expect, it, vi } from 'vitest'
import { cleanup, fireEvent, render, screen, within } from '@testing-library/react'
import { HabitDesListes } from '../composants/ListeModerne'
import { EcranFicheClient, type VueClients, type VueFicheClient } from './EcranFicheClient'
import { installerFauxPont, retirerFauxPont } from '../test/faux-pont'
import { libellesZone, valeurAffichee } from '../test/zones'

afterEach(() => { cleanup(); retirerFauxPont() })

// Sans serveur, la liste des clients rend le mode « demo » : l'ecran montre ses fiches d'exemple, marquees (Pont/EcranFicheClientBase.cs).
const Demo: VueClients = { mode: 'demo', message: null, clients: [], total: 0 }
async function ouvrir(liste: VueClients = Demo, fiche?: (id: unknown) => VueFicheClient) {
  const pont = installerFauxPont({ 'EcranFicheClient.Clients': () => liste, ...(fiche ? { 'EcranFicheClient.Fiche': fiche } : {}) })
  const r = render(<HabitDesListes.Provider value="rig-panneau"><EcranFicheClient /></HabitDesListes.Provider>)
  await vi.waitFor(() => expect(pont.appels).toHaveBeenCalledWith('EcranFicheClient.Clients'))
  await vi.waitFor(() => expect(r.container.querySelector('.rig-lm-synthese, .rig-eg-note[role=alert], .rig-eg-note[role=note]')).not.toBeNull())
  return { ...r, pont }
}

// Valeurs attendues : celles de l'ecran Blazor (EcranFicheClient.razor), fiche LEROY au depart.
// Milliers : montant() (ListeModerne.tsx) les separe par l'espace insecable U+00A0.
const lignes = (c: HTMLElement) =>
  [...c.querySelectorAll('tbody tr')].map((tr) => [...tr.querySelectorAll('td:not(.rig-lm-cellule-case)')].map((td) => td.textContent))
const valeur = valeurAffichee
const synthese = (c: HTMLElement) => c.querySelector('.rig-lm-synthese')!.textContent
// Les onglets de la fiche, en puces comptees.
const puce = (nom: RegExp) => screen.getByRole('button', { name: nom })

function ficheServeur(nomBrut: string, prenom = '', mail = ''): VueFicheClient {
  return { mode: 'serveur', message: null, mouvements: [], contacts: [],
    fiche: { abrege: 'CLA', nom: (nomBrut + ' ' + prenom).trim(), nomBrut, prenom, compte: 'C7', siren: '', adresse: '', type: 'En compte',
      etatCompte: 'Actif', groupe: 'Avocats', naissance: '', numPc: '', mail, telPrincipal: '', telPortable: '', modePaiement: 'CH',
      provision: 0, releveFacture: true, factuPremiere: '', factuDerniere: '', encaissPremier: '', encaissDernier: '', nbFactures: 0,
      nbEncaissements: 0, derniereModif: '', synchroInfogreffe: 'Non transmis', notes: '' } }
}

describe('EcranFicheClient', () => {
  it('affiche la fiche LEROY, son compte et son solde', async () => {
    const { container } = await ouvrir()
    expect(valeur('Raison sociale')).toBe('SELARL LEROY & ASSOCIES')
    expect(valeur('Adresse')).toBe('12 rue du Palais\n51100 Reims')
    // ToString("N2") en fr-FR : milliers separes par U+202F, comme .NET.
    expect(valeur('Montant de provision')).toBe('1 500,00')
    expect(valeur('Nb factures')).toBe('412')
    expect(screen.getByText('Relevé de facture actif').className).toBe('rig-etat rig-etat--ok')
    expect(synthese(container)).toBe('3 mouvements · solde actuel 812,40 €')
    // Debit, credit et solde avec leur mini-barre ; un montant nul reste une cellule vide.
    expect(lignes(container)).toEqual([
      ['04/07/2026', 'Facture FA-44120', '194,85 €', '', '194,85 €'],
      ['28/07/2026', 'Encaissement CH-4471', '', '194,85 €', '0,00 €'],
      ['19/08/2026', 'Facture FA-45120', '812,40 €', '', '812,40 €'],
    ])
    expect(container.querySelectorAll('tbody tr')[0]!.querySelectorAll('.rig-lm-montant')).toHaveLength(2)
    expect([...container.querySelectorAll('.rig-lm-carte__valeur')].map((v) => v.textContent))
      .toEqual(['812,40 €', '1\u00a0007,25 € 2 mouvement(s)', '194,85 € 1 mouvement(s)'])
    expect(container.querySelector('.rig-lm-pied')!.textContent)
      .toBe('3 mouvements affichésDébit 1\u00a0007,25 €Crédit 194,85 €Solde 812,40 €')
  })

  it('changer de client change la fiche ; la puce Contacts liste ses contacts', async () => {
    const { container } = await ouvrir()
    fireEvent.change(screen.getByLabelText('Choisir un client'), { target: { value: 'DUPONT' } })
    expect(valeur('État du compte')).toBe('Bloqué')
    expect(valeur('Montant de provision')).toBe('0,00')
    expect(screen.getByText('Pas de relevé de facture').className).toBe('rig-etat rig-etat--attente')
    expect(synthese(container)).toBe('1 mouvement · solde actuel 145,00 €')
    const compte = container.querySelector('.rig-lm.rig-panneau--groupe')
    expect(compte?.querySelector('tbody')?.textContent).toContain('145,00')
    expect(screen.getByLabelText('Choisir un client').closest('.rig-fiche-et-liste__fiche.rig-panneau')).toBeTruthy()

    fireEvent.change(screen.getByLabelText('Choisir un client'), { target: { value: 'LEROY' } })
    expect(puce(/^Contacts/).textContent).toBe('Contacts 2')
    fireEvent.click(puce(/^Contacts/))
    expect(puce(/^Contacts/).getAttribute('aria-pressed')).toBe('true')
    expect(puce(/^Compte/).getAttribute('aria-pressed')).toBe('false')
    expect(synthese(container)).toBe('2 contacts · 1 principal')
    expect(compte?.querySelector('tbody')?.textContent).toContain('Mandataire')
    expect(compte?.querySelector('.rig-panneau')).toBeNull()
    // Nom en gras puis fonction ; principal en point vert.
    expect(lignes(container)).toEqual([
      ['Antoine LEROYMandataire', '03 26 40 11 22', 'a.leroy@exemple.fr', 'oui'],
      ['Sarah HUETAssistante', '03 26 40 11 25', 's.huet@exemple.fr', ''],
    ])
    expect(container.querySelector('tbody .rig-lm-etat')!.className).toBe('rig-lm-etat rig-lm-t-vert')
  })

  it('les cartes Débits et Credits filtrent les mouvements sans changer le solde ; « Aller à un mouvement… » aussi', async () => {
    const { container } = await ouvrir()
    const [, debits, credits] = [...container.querySelectorAll<HTMLElement>('.rig-lm-carte')]
    fireEvent.click(credits!)
    expect(lignes(container).map((l) => l[1])).toEqual(['Encaissement CH-4471'])
    expect(synthese(container)).toBe('3 mouvements · solde actuel 812,40 €')
    fireEvent.click(debits!)
    expect(lignes(container).map((l) => l[1])).toEqual(['Facture FA-44120', 'Facture FA-45120'])
    fireEvent.click(debits!)
    expect(lignes(container)).toHaveLength(3)

    fireEvent.change(screen.getByLabelText('Aller à un mouvement…'), { target: { value: 'fa-45' } })
    expect(lignes(container).map((l) => l[1])).toEqual(['Facture FA-45120'])
    fireEvent.change(screen.getByLabelText('Aller à un mouvement…'), { target: { value: 'zzz' } })
    expect(container.querySelector('.rig-table__vide')!.textContent).toBe('Aucun mouvement ne répond à ce filtre.')
  })

  // Branche sur la base (lot 14) : le choix vient de la liste des clients, la fiche du pont, par le NUMERO du client choisi.
  it('en base, le premier client est choisi, sa fiche lue par son numéro ; changer de client relit la fiche', async () => {
    const liste: VueClients = { mode: 'serveur', message: null, total: 2, clients: [
      { id: 7, compte: 'C7', abrege: 'CLA', nom: 'CLA SARL', groupe: 'Avocats', statut: 'Actif', type: 'En compte' },
      { id: 8, compte: 'C8', abrege: 'CLB', nom: 'CLB SAS', groupe: 'Avocats', statut: 'Bloqué', type: 'En compte' }] }
    const fiche = (id: unknown): VueFicheClient => {
      const vue = ficheServeur(id === 7 ? 'CLA SARL' : 'CLB SAS')
      if (id === 8 && vue.fiche) Object.assign(vue.fiche, { abrege: 'CLB', compte: 'C8', etatCompte: 'Bloqué' })
      return vue
    }
    const { pont } = await ouvrir(liste, fiche)
    await vi.waitFor(() => expect((screen.getByLabelText('Raison sociale') as HTMLInputElement).value).toBe('CLA SARL'))
    expect(pont.appels).toHaveBeenCalledWith('EcranFicheClient.Fiche', 7)
    expect(screen.queryByText(/LEROY/)).toBeNull()
    fireEvent.change(screen.getByLabelText('Choisir un client'), { target: { value: '8' } })
    await vi.waitFor(() => expect(valeur('État du compte')).toBe('Bloqué'))
    expect(pont.appels).toHaveBeenCalledWith('EcranFicheClient.Fiche', 8)
  })

  // Réception du lot 12 (29/11/2026) : aucun bouton n'appelait EcranFicheClient.Enregistrer, la fiche ne se modifiait que par le banc.
  // En base, la raison sociale et le courriel se saisissent ; « Valider la fiche » n'envoie que les champs CHANGÉS ; refus affiché, la
  // saisie reste, rien de relu ; fait, la fiche est relue. Entrée qui ferait échouer ce test si le bouton était faux : le client 7 et
  // la saisie { nom: 'cla renommee', mail: 'cla@exemple.fr' } (sans les champs non touchés) envoyés au pont, et la valeur de la base
  // (« CLA RENOMMEE », mise en majuscules par le faux serveur) affichée après le succès seulement -- seule une relecture la montre.
  it('en base, « Valider la fiche » : champs changés écrits par le pont, refus affiché, relu après succès', async () => {
    const liste: VueClients = { mode: 'serveur', message: null, total: 1, clients: [
      { id: 7, compte: 'C7', abrege: 'CLA', nom: 'CLA SARL', groupe: 'Avocats', statut: 'Actif', type: 'En compte' }] }
    let nom = 'CLA SARL'
    let mail = ''
    let refuser = true
    const pont = installerFauxPont({
      'EcranFicheClient.Clients': () => liste,
      'EcranFicheClient.Fiche': () => ficheServeur(nom, '', mail),
      'EcranFicheClient.Enregistrer': (_id: unknown, saisie: unknown) => {
        if (refuser) return { fait: false, message: 'L\'abrégé d\'un client transmis à Infogreffe ne se modifie pas.' }
        // Le « serveur » écrit le nom en majuscules : relu, l'écran montre la valeur de la base, pas la saisie.
        ;({ nom, mail } = saisie as { nom: string; mail: string })
        nom = nom.toUpperCase()
        return { fait: true, message: 'Client CLA modifié (demande n°D2633300071).', ids: ['7'] }
      },
    })
    render(<EcranFicheClient />)
    await vi.waitFor(() => expect((screen.getByLabelText('Raison sociale') as HTMLInputElement).value).toBe('CLA SARL'))
    const valider = () => screen.getByRole<HTMLButtonElement>('button', { name: 'Valider la fiche' })
    expect(valider().disabled).toBe(true)
    // « À saisir / À lire » (conv-2576) : les champs que RIG v2 laisse modifier d'un cote, les valeurs lues de l'autre, section par section.
    expect(libellesZone('Entreprise', 'à saisir')).toEqual(['Raison sociale', 'Prénom', 'E-mail du client'])
    expect(libellesZone('Entreprise', 'à lire')).toEqual(['N° de compte', 'Siren', 'Adresse', 'Abrégé', 'Type de compte', 'État du compte',
      'Groupe client', 'Date de naissance', 'N PC ou prévention'])
    expect([libellesZone('Telephones', 'à saisir'), libellesZone('Telephones', 'à lire')]).toEqual([['Principal', 'Portable'], null])
    expect([libellesZone('Paramétrage', 'à saisir'), libellesZone('Paramétrage', 'à lire')]).toEqual([null, ['Mode de paiement', 'Montant de provision']])
    expect(libellesZone('Informations', 'à saisir')).toEqual(['Notes client'])
    // « Replier » dans une section replie « À lire » dans toute la fiche, jamais « À saisir ».
    fireEvent.click(screen.getAllByRole('button', { name: /^Replier/ })[0]!)
    expect([...document.querySelectorAll<HTMLElement>('.rig-eg-lire')].map((z) => z.hidden)).toEqual([true, true, true])
    fireEvent.click(screen.getAllByRole('button', { name: /^Déplier/ })[0]!)
    fireEvent.change(screen.getByLabelText('Raison sociale'), { target: { value: 'cla renommée' } })
    fireEvent.change(screen.getByLabelText('E-mail du client'), { target: { value: 'cla@exemple.fr' } })
    expect(valider().disabled).toBe(false)
    fireEvent.click(valider())
    expect((await screen.findByRole('alert')).textContent).toBe('Refus L\'abrégé d\'un client transmis à Infogreffe ne se modifie pas.')
    expect(pont.appels).toHaveBeenCalledWith('EcranFicheClient.Enregistrer', 7, { nom: 'cla renommée', mail: 'cla@exemple.fr' })
    expect(pont.appels.mock.calls.filter(([n]) => n === 'EcranFicheClient.Fiche')).toHaveLength(1)
    expect((screen.getByLabelText('Raison sociale') as HTMLInputElement).value).toBe('cla renommée')

    refuser = false
    fireEvent.click(valider())
    expect((await screen.findByRole('status')).textContent).toBe('Client CLA modifié (demande n°D2633300071).')
    // La valeur de la BASE (en majuscules) ne peut venir que de la relecture : la saisie est en minuscules.
    // fix-ok: mesuré le 29/11/2026 (tests.ps1 Vitest, 1 rouge à la ligne « valider().disabled ») -- l'attente portait sur des valeurs
    // que la SAISIE affichait déjà : elle passait avant le retour de la relecture, le bouton encore actif. Le test attend la valeur relue.
    await vi.waitFor(() => expect((screen.getByLabelText('Raison sociale') as HTMLInputElement).value).toBe('CLA RENOMMÉE'))
    expect(pont.appels.mock.calls.filter(([n]) => n === 'EcranFicheClient.Fiche')).toHaveLength(2)
    expect((screen.getByLabelText('E-mail du client') as HTMLInputElement).value).toBe('cla@exemple.fr')
    expect(valider().disabled).toBe(true)
  })

  it.each([
    ['DE LA ROCHE', 'Anne Marie'],
    ['DU VAL', ''],
    ['SAS LES DEUX RIVES', ''],
  ])('sépare le nom « %s » et le prénom « %s » à chaque relecture', async (nom, prenom) => {
    // Réponses successives indépendantes du contenu envoyé, que le test contrôle à part.
    const mail = 'test@example.org'
    const lectures = [ficheServeur(nom, prenom), ficheServeur(nom + ' A', prenom), ficheServeur(nom + ' A B', prenom),
      ficheServeur(nom + ' A B', prenom, mail)]
    let rang = 0
    const pont = installerFauxPont({
      'EcranFicheClient.Clients': (): VueClients => ({ mode: 'serveur', message: null, total: 1, clients: [
        { id: 7, compte: 'C7', abrege: 'CLA', nom: lectures[rang]!.fiche!.nom, groupe: 'Avocats', statut: 'Actif', type: 'En compte' }] }),
      'EcranFicheClient.Fiche': () => lectures[rang],
      'EcranFicheClient.Enregistrer': () => {
        rang++
        return { fait: true, message: 'Client modifié.', ids: ['7'] }
      },
    })
    render(<EcranFicheClient />)
    const champ = (libelle: string) => screen.getByLabelText<HTMLInputElement>(libelle)
    const valider = () => screen.getByRole<HTMLButtonElement>('button', { name: 'Valider la fiche' })
    const verifier = async () => {
      const attendu = lectures[rang]!.fiche!
      await vi.waitFor(() => {
        expect(pont.appels.mock.calls.filter(([n]) => n === 'EcranFicheClient.Fiche')).toHaveLength(rang + 1)
        expect(champ('Raison sociale').value).toBe(attendu.nomBrut)
        expect(champ('Prénom').value).toBe(attendu.prenom)
        expect(champ('E-mail du client').value).toBe(attendu.mail)
        expect(screen.getByRole('option').textContent).toBe('CLA — ' + attendu.nom)
        expect(valider().disabled).toBe(true)
      })
    }
    const modifier = async (libelle: string, valeur: string) => {
      fireEvent.change(champ(libelle), { target: { value: valeur } })
      expect(valider().disabled).toBe(false)
      fireEvent.click(valider())
      await verifier()
    }
    await verifier()
    // On prolonge exactement le texte affiché, deux fois de suite.
    for (const suffixe of [' A', ' B']) await modifier('Raison sociale', champ('Raison sociale').value + suffixe)
    fireEvent.change(champ('Raison sociale'), { target: { value: 'Temporaire' } })
    fireEvent.change(champ('Raison sociale'), { target: { value: nom + ' A B' } })
    fireEvent.change(champ('Prénom'), { target: { value: 'Temporaire' } })
    fireEvent.change(champ('Prénom'), { target: { value: prenom } })
    expect(valider().disabled).toBe(true)
    await modifier('E-mail du client', mail)
    expect(pont.appels.mock.calls.filter(([n]) => n === 'EcranFicheClient.Enregistrer')).toEqual([
      ['EcranFicheClient.Enregistrer', 7, { nom: nom + ' A' }],
      ['EcranFicheClient.Enregistrer', 7, { nom: nom + ' A B' }],
      ['EcranFicheClient.Enregistrer', 7, { mail }],
    ])
  })

  it('garde le prénom saisi en cas de panne puis relit la correction du seul prénom', async () => {
    let ecrit = false
    const pont = installerFauxPont({
      'EcranFicheClient.Clients': (): VueClients => ({ mode: 'serveur', message: null, total: 1, clients: [
        { id: 7, compte: 'C7', abrege: 'CLA', nom: ecrit ? 'DU VAL Camille' : 'DU VAL', groupe: 'Avocats', statut: 'Actif', type: 'En compte' }] }),
      'EcranFicheClient.Fiche': () => ficheServeur('DU VAL', ecrit ? 'Camille' : ''),
      'EcranFicheClient.Enregistrer': () => {
        if (!ecrit) throw new Error('Pont indisponible')
        return { fait: true, message: 'Client modifié.', ids: ['7'] }
      },
    })
    render(<EcranFicheClient />)
    const prenom = await screen.findByLabelText<HTMLInputElement>('Prénom')
    const valider = screen.getByRole<HTMLButtonElement>('button', { name: 'Valider la fiche' })
    fireEvent.change(prenom, { target: { value: 'Camille' } })
    fireEvent.click(valider)
    expect((await screen.findByRole('alert')).textContent).toContain("Le pont n'a pas répondu")
    expect(prenom.value).toBe('Camille')
    expect(valider.disabled).toBe(false)
    expect(pont.appels.mock.calls.filter(([n]) => n === 'EcranFicheClient.Fiche')).toHaveLength(1)
    ecrit = true
    fireEvent.click(valider)
    await vi.waitFor(() => expect(screen.getByRole('option').textContent).toBe('CLA — DU VAL Camille'))
    expect(pont.appels.mock.calls.filter(([n]) => n === 'EcranFicheClient.Enregistrer')).toEqual([
      ['EcranFicheClient.Enregistrer', 7, { prenom: 'Camille' }],
      ['EcranFicheClient.Enregistrer', 7, { prenom: 'Camille' }],
    ])
    expect(pont.appels.mock.calls.filter(([n]) => n === 'EcranFicheClient.Fiche')).toHaveLength(2)
    expect(prenom.value).toBe('Camille')
    expect(valider.disabled).toBe(true)
  })

  // Sans serveur (démonstration), la fiche reste en lecture et aucun bouton ne s'offre : rien ne s'écrirait (jumeau du précédent).
  it('en démonstration, la fiche reste en lecture, sans « Valider la fiche »', async () => {
    await ouvrir()
    // « À saisir / À lire » (conv-2576) : rien a remplir, chaque valeur dans une tuile, aucun champ bloque.
    expect(document.querySelector('.rig-eg-zone--saisir')).toBeNull()
    expect(libellesZone('Telephones', 'à lire')).toEqual(['Principal', 'Portable'])
    expect(libellesZone('Entreprise', 'à lire')).toEqual(['Raison sociale', 'N° de compte', 'Siren', 'Adresse', 'Abrégé', 'Type de compte',
      'État du compte', 'Groupe client', 'Date de naissance', 'N PC ou prévention', 'E-mail du client'])
    expect(screen.queryByRole('button', { name: 'Valider la fiche' })).toBeNull()
  })
})

/** La barre noire de la selection (BarreSelection du socle). */
const barreSelection = () => screen.getByRole('toolbar', { name: 'Actions sur la sélection' })
/** « Copier » de la barre : rend le texte tabule envoye au presse-papiers. */
async function copierLaSelection(): Promise<string> {
  const ecrire = vi.fn().mockResolvedValue(undefined)
  const avant = Object.getOwnPropertyDescriptor(navigator, 'clipboard')
  Object.defineProperty(navigator, 'clipboard', { configurable: true, value: { writeText: ecrire } })
  try {
    fireEvent.click(within(barreSelection()).getByRole('button', { name: 'Copier' }))
    await vi.waitFor(() => expect(ecrire).toHaveBeenCalledTimes(1))
    return ecrire.mock.calls[0]![0] as string
  } finally {
    if (avant) Object.defineProperty(navigator, 'clipboard', avant)
    else delete (navigator as { clipboard?: unknown }).clipboard
  }
}

describe('EcranFicheClient — sélection multiple et filtre des contacts', () => {
  it('Compte : « Tout cocher » sur les mouvements affichés, Copier ; la carte Débits resserre la sélection', async () => {
    const { container } = await ouvrir()
    fireEvent.click(screen.getByRole('checkbox', { name: 'Tout cocher' }))
    expect(container.querySelectorAll('tbody tr.rig-lm-cochee')).toHaveLength(3)
    expect((await copierLaSelection()).split('\r\n')).toEqual([
      'Date\tMouvement\tDébit\tCrédit\tSolde',
      '04/07/2026\tFacture FA-44120\t194,85\t\t194,85',
      '28/07/2026\tEncaissement CH-4471\t\t194,85\t0,00',
      '19/08/2026\tFacture FA-45120\t812,40\t\t812,40',
    ])
    const [, debits] = [...container.querySelectorAll<HTMLElement>('.rig-lm-carte')]
    fireEvent.click(debits!)
    expect(barreSelection().textContent).toContain('2sélectionnées')
  })

  it('Contacts : « Aller à un contact… » filtre nom, role, e-mail et téléphone ; « Tout cocher », Copier', async () => {
    const { container } = await ouvrir()
    fireEvent.click(puce(/^Contacts/))
    const champ = screen.getByRole('textbox', { name: 'Aller à un contact…' })
    fireEvent.change(champ, { target: { value: 'assistante' } })
    expect(lignes(container).map((l) => l[0])).toEqual(['Sarah HUETAssistante'])
    fireEvent.change(champ, { target: { value: 'a.leroy@' } })
    expect(lignes(container).map((l) => l[0])).toEqual(['Antoine LEROYMandataire'])
    fireEvent.change(champ, { target: { value: '11 25' } })
    expect(lignes(container).map((l) => l[0])).toEqual(['Sarah HUETAssistante'])
    fireEvent.change(champ, { target: { value: 'zzz' } })
    expect(screen.getByText('Aucun des 2 contacts ne contient « zzz ».')).toBeTruthy()
    fireEvent.change(champ, { target: { value: '' } })

    fireEvent.click(screen.getByRole('checkbox', { name: 'Tout cocher' }))
    expect(container.querySelectorAll('tbody tr.rig-lm-cochee')).toHaveLength(2)
    expect((await copierLaSelection()).split('\r\n')).toEqual([
      'Contact\tRôle\tTéléphone\tE-mail\tPrincipal',
      'Antoine LEROY\tMandataire\t03 26 40 11 22\ta.leroy@exemple.fr\toui',
      'Sarah HUET\tAssistante\t03 26 40 11 25\ts.huet@exemple.fr\t',
    ])
    fireEvent.change(champ, { target: { value: 'huet' } })
    expect(barreSelection().textContent).toContain('1sélectionnée')
  })
})
