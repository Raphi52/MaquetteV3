import { afterEach, describe, expect, it, vi } from 'vitest'
import { cleanup, fireEvent, render, screen, waitFor, within } from '@testing-library/react'
import { EcranEncaissements, type VueEncaissement } from './EcranEncaissements'
import { installerFauxPont, retirerFauxPont } from '../test/faux-pont'
import { libellesZone } from '../test/zones'
import { contexteDossier } from '../test/dossier'

afterEach(() => { cleanup(); retirerFauxPont() })

// Valeurs attendues : celles de l'ecran Blazor (EcranEncaissements.razor) : 357,57 encaisses,
// deux ventilations choisies, date de virement = JeuDemo.Aujourdhui (09/09/2026).
function ouvrir() {
  const pont = installerFauxPont({ 'EcranEncaissements.DateDuJour': () => '2026-09-09' })
  return { pont, ...render(<EcranEncaissements />) }
}
// La synthese de la tete de liste : choisies, ventile sur encaisse, reste.
const compte = (c: HTMLElement) => c.querySelector('.rig-lm-synthese')!.textContent!.trim()
const identifiants = (c: HTMLElement) => [...c.querySelectorAll('tbody tr')].map((tr) => tr.querySelector('td:not(.rig-lm-cellule-case)')!.textContent)

describe('EcranEncaissements', () => {
  it('affiche la saisie, la date du pont et une ventilation complete', async () => {
    const { container, pont } = ouvrir()
    expect(await screen.findByDisplayValue('2026-09-09')).toBeTruthy()
    expect(pont.appels).toHaveBeenCalledWith('EcranEncaissements.DateDuJour')
    const saisie = screen.getByLabelText('Montant encaissé').closest('.rig-criteres.rig-panneau')
    expect(saisie?.contains(screen.getByLabelText('Payeur'))).toBe(true)
    expect(saisie?.querySelector('.rig-panneau')).toBeNull()
    expect((screen.getByLabelText('Payeur') as HTMLInputElement).value).toBe('SELARL LEROY & ASSOCIES')
    expect(compte(container)).toBe('2 choisie(s) sur 4 · 357,57 € ventilé(s) sur 357,57 € · solde nul')
    expect(container.querySelectorAll('tbody tr.rig-ligne--valide')).toHaveLength(2)
    // Client en gras et abrege, montant avec sa mini-barre, ventile en point vert.
    expect([...container.querySelectorAll('tbody tr')[0]!.querySelectorAll('td:not(.rig-lm-cellule-case)')].map((td) => td.textContent))
      .toEqual(['V-2026-8801', 'SELARL LEROY & ASSOCIESLEROY', '2026B00811 — Immatriculation', '194,85 €', '194,85 / 812,40', 'oui'])
    expect(container.querySelectorAll('tbody tr')[2]!.querySelectorAll('td:not(.rig-lm-cellule-case)')[5]!.textContent).toBe('')
    expect(container.querySelector('.rig-lm-pied')!.textContent).toContain('4 ventilations affichées')
    expect(screen.getByText('Encaissement entièrement ventilé').className).toBe('rig-etat rig-etat--ok')
    expect(screen.getByText(/Encaissement repris : E-2026-0447/)).toBeTruthy()
  })

  it('décocher une affaire laisse un reste à ventiler ; le montant saisi le change', async () => {
    const { container } = ouvrir()
    await screen.findByDisplayValue('2026-09-09')
    fireEvent.click(container.querySelectorAll('tbody tr')[1]!)
    expect(compte(container)).toBe('1 choisie(s) sur 4 · 194,85 € ventilé(s) sur 357,57 € · 162,72 € à ventiler')
    expect(screen.getByText('Ventilation incomplète').className).toBe('rig-etat rig-etat--attente')

    fireEvent.change(screen.getByLabelText('Montant encaissé'), { target: { value: '194.85' } })
    expect(compte(container)).toBe('1 choisie(s) sur 4 · 194,85 € ventilé(s) sur 194,85 € · solde nul')
    fireEvent.change(screen.getByLabelText('Montant encaissé'), { target: { value: '' } })
    expect(screen.getByLabelText('Montant encaissé').getAttribute('aria-invalid')).toBe('true')
    expect(compte(container)).toContain('Montant à corriger')
    expect(compte(container)).not.toContain('solde nul')
  })

  it('les cartes filtrent l\'affichage sans rien cocher : ventilations choisies, puis un client', async () => {
    const { container } = ouvrir()
    await screen.findByDisplayValue('2026-09-09')
    const [carteVentile] = [...container.querySelectorAll<HTMLElement>('.rig-lm-carte')]
    expect([...container.querySelectorAll('.rig-lm-carte__valeur')].map((v) => v.textContent))
      .toEqual(['357,57 € sur 357,57 €', '500,00 €', 'solde nul'])
    fireEvent.click(carteVentile!)
    expect(identifiants(container)).toEqual(['V-2026-8801', 'V-2026-8802'])
    expect(compte(container)).toBe('2 choisie(s) sur 4 · 357,57 € ventilé(s) sur 357,57 € · solde nul')
    fireEvent.click(carteVentile!)
    fireEvent.click(screen.getByRole('button', { name: 'BLANC 53,52 €', pressed: false }))
    expect(identifiants(container)).toEqual(['V-2026-8803'])
    // Cocher la ligne affichee reste le geste de la ligne : la ventilation change, le filtre reste.
    fireEvent.click(container.querySelectorAll('tbody tr')[0]!)
    expect(compte(container)).toBe('3 choisie(s) sur 4 · 411,09 € ventilé(s) sur 357,57 € · -53,52 € à ventiler')
    fireEvent.click(screen.getByRole('button', { name: /^Montants par client/ }))
    expect(identifiants(container)).toHaveLength(4)
  })

  it('« Aller à une ventilation… » filtre la liste affichée ; Entrée coche ou décoche la ventilation restée seule', async () => {
    const { container } = ouvrir()
    await screen.findByDisplayValue('2026-09-09')
    const champ = screen.getByLabelText('Aller à une ventilation…')
    fireEvent.change(champ, { target: { value: 'dupont' } })
    expect(identifiants(container)).toEqual(['V-2026-8804'])
    fireEvent.keyDown(champ, { key: 'Enter' })
    expect(container.querySelector('tbody tr')!.className).toBe('rig-ligne--valide')
    expect(compte(container)).toBe('3 choisie(s) sur 4 · 446,48 € ventilé(s) sur 357,57 € · -88,91 € à ventiler')
    fireEvent.change(champ, { target: { value: 'zzz' } })
    expect(container.querySelector('.rig-table__vide')!.textContent).toBe('Aucune ventilation ne répond à ce filtre.')
  })

  it('« Émettre un reçu » éteint fait disparaître l\'adresse du reçu', () => {
    ouvrir()
    expect(screen.getByLabelText('Adresse du reçu')).toBeTruthy()
    // « À saisir / À lire » (conv-2576) : le compte de la tuile suit ses champs.
    const detail = () => document.querySelector('.rig-eg-zone__detail')!.textContent
    expect(libellesZone('Saisie d\'encaissement', 'à saisir')).toEqual(['Payeur', 'Mode', 'Date de virement', 'Banque', 'N° de titre', 'Montant encaissé',
      'Émettre un reçu', 'Adresse du reçu', 'Commentaire'])
    expect(detail()).toBe('9 champs')
    fireEvent.click(screen.getByRole('button', { name: 'Émettre un reçu' }))
    expect(detail()).toBe('8 champs')
    expect(screen.queryByLabelText('Adresse du reçu')).toBeNull()
  })
})

// Ouvert depuis la page d'une affaire : le reglement est pour elle (bloc « Pour
// le dossier »), et seules SES ventilations sont cochees au depart -- jamais
// celles d'autres affaires (plan « Vue du dossier », lot 2).
describe('EcranEncaissements ouvert depuis une affaire', () => {
  const rendre = (dossier: ReturnType<typeof contexteDossier> | null) => {
    installerFauxPont({ 'EcranEncaissements.DateDuJour': () => '2026-09-09' })
    return render(<EcranEncaissements dossier={dossier} />)
  }

  it('coche ses ventilations, et elles seules', () => {
    const { container } = rendre(contexteDossier({ numero: '2019B00233', nom: 'SCI DU MOULIN' }))
    expect((screen.getByLabelText('N° de dossier') as HTMLInputElement).value).toBe('2019B00233')
    const cochees = container.querySelectorAll('tbody tr.rig-ligne--valide')
    expect([...cochees].map((tr) => tr.querySelector('td:not(.rig-lm-cellule-case)')!.textContent)).toEqual(['V-2026-8802'])
  })

  it('une affaire sans ventilation n\'en coche aucune ; sans affaire, les deux d\'avant', () => {
    const avec = rendre(contexteDossier())
    expect(screen.getByText('Pour le dossier')).toBeTruthy()
    expect(avec.container.querySelectorAll('tbody tr.rig-ligne--valide')).toHaveLength(0)
    expect(screen.getByText('Choisissez les affaires à solder')).toBeTruthy()
    avec.unmount()
    retirerFauxPont()

    const sans = rendre(null)
    expect(screen.queryByText('Pour le dossier')).toBeNull()
    expect(sans.container.querySelectorAll('tbody tr.rig-ligne--valide')).toHaveLength(2)
    expect(compte(sans.container)).toBe('2 choisie(s) sur 4 · 357,57 € ventilé(s) sur 357,57 € · solde nul')
  })
})

// D'ou part l'encaissement (plan « RIG v3 100 % fonctionnel », lot 12) : la demonstration est marquee « exemple » ; branche, l'ecran
// part de l'encaissement que RIG v2 prepare pour les factures du dossier ; depuis l'accueil, d'un encaissement vide ; en panne, le
// motif et aucune ventilation (Pont/EcranEncaissements.cs).
describe('EcranEncaissements : provenance de l encaissement', () => {
  const base: VueEncaissement = {
    payeur: 'CLIENT DU BANC', montant: 14250, mode: 'serveur', message: null,
    ventilations: [{ identifiant: '2201101', affaire: '2201101 — Affaire du banc', client: 'CLIENT DU BANC', abrege: 'L12ENC',
                     montant: 14250, soldeAffaire: 14250, soldeClient: 20000 }],
  }

  it('sans serveur, les ventilations de démonstration sont marquées « exemple »', () => {
    ouvrir()
    expect(document.querySelector('[role="note"]')!.textContent).toContain('Ventilations de démonstration')
  })

  it('ouvert pour un dossier, branche : le payeur, le montant et la ventilation de la base, cochée, sans mention', async () => {
    const pont = installerFauxPont({ 'EcranEncaissements.DateDuJour': () => '2026-11-27', 'EcranEncaissements.Depart': () => base })
    render(<EcranEncaissements dossier={contexteDossier({ numero: 'L12DOS01', nom: 'CLIENT DU BANC' })} />)
    await screen.findByText('Affaire du banc', { exact: false })
    expect(pont.appels).toHaveBeenCalledWith('EcranEncaissements.Depart', 'L12DOS01')
    expect(document.querySelector('[role="note"]')).toBeNull()
    expect((screen.getByLabelText('Payeur') as HTMLInputElement).value).toBe('CLIENT DU BANC')
    expect(document.querySelector('.rig-lm-synthese')!.textContent).toContain('1 choisie(s) sur 1')
    expect(screen.queryByText('SELARL LEROY & ASSOCIES')).toBeNull()
    expect(screen.queryByText('Encaissement repris', { exact: false })).toBeNull()
  })

  it('depuis l accueil, branche : un encaissement vide, aucune ventilation', async () => {
    const pont = installerFauxPont({ 'EcranEncaissements.DateDuJour': () => '2026-11-27',
      'EcranEncaissements.Depart': () => ({ payeur: '', montant: 0, ventilations: [], mode: 'serveur', message: null }) })
    render(<EcranEncaissements />)
    await waitFor(() => expect(document.querySelector('.rig-lm-synthese')!.textContent).toContain('0 choisie(s) sur 0'))
    expect(pont.appels).toHaveBeenCalledWith('EcranEncaissements.Depart', null)
    expect((screen.getByLabelText('Payeur') as HTMLInputElement).value).toBe('')
  })

  it('en panne, le motif et aucune ventilation (jamais la démonstration a la place)', async () => {
    installerFauxPont({ 'EcranEncaissements.DateDuJour': () => '2026-11-27',
      'EcranEncaissements.Depart': () => ({ payeur: '', montant: 0, ventilations: [], mode: 'erreur', message: 'La base du greffe 3801 ne répond pas.' }) })
    render(<EcranEncaissements />)
    expect((await screen.findByRole('alert')).textContent).toContain('La base du greffe 3801 ne répond pas.')
    expect(screen.queryByText('SELARL LEROY & ASSOCIES')).toBeNull()
  })
})

describe('Saisie réelle et message adressé au pont', () => {
  const ligne = { identifiant: '4200201', idAffaire: 4200201, idClient: 12, affaire: 'Affaire A',
    client: 'CLIENT DU BANC', abrege: 'BANC', montant: 24000, soldeAffaire: 24000, soldeClient: 24000 }
  const autre = { ...ligne, identifiant: '4200202', idAffaire: 4200202, affaire: 'Affaire B', montant: 6000, soldeAffaire: 6000 }
  const saisir = (label: string, value: string) => fireEvent.change(screen.getByLabelText(label), { target: { value } })
  const valider = () => fireEvent.click(screen.getByRole('button', { name: "Valider l'encaissement" }))
  async function ouvrirDossier(ventilations = [ligne], avecRecu = false, adresseRecu = '') {
    const modes = [{ code: 'CH', libelle: 'Chèque' }, { code: 'S12CH', libelle: 'Chèque sonde 12' },
      { code: 'RBT', libelle: 'Remboursement' }]
    const depart = vi.fn().mockReturnValueOnce({ mode: 'serveur', payeur: ligne.client, ventilations, modes, adresseRecu,
      montant: ventilations.reduce((s, l) => s + l.montant, 0) })
      .mockReturnValue({ mode: 'serveur', payeur: ligne.client, montant: 14000, ventilations: [{ ...ligne, montant: 14000, soldeAffaire: 14000 }] })
    const enregistrer = vi.fn().mockResolvedValue({ fait: true, message: 'Enregistré' })
    const ouvrirEdition = vi.fn()
    installerFauxPont({ 'EcranEncaissements.DateDuJour': () => '2026-12-20', 'EcranEncaissements.Depart': depart,
      'EcranEncaissements.Enregistrer': enregistrer, 'EcranGenere.OuvrirEdition': ouvrirEdition })
    const { container } = render(<EcranEncaissements dossier={contexteDossier({ numero: 'S12-ENC' })} />)
    await screen.findByText('Affaire A')
    if (!avecRecu) fireEvent.click(screen.getByRole('button', { name: 'Émettre un reçu' }))
    return { container, depart, enregistrer, ouvrirEdition }
  }

  it('effacer 240, saisir un montant incomplet, arrondi, nul ou hors limites ne transmet rien', async () => {
    const { enregistrer, container } = await ouvrirDossier()
    for (const texte of ['', '-', '1.', '240,', '240abc', '2.4e2', '240.001', '2 40', '0', '90071992547409.92']) {
      saisir('Montant encaissé', texte)
      valider()
      expect(enregistrer, texte).not.toHaveBeenCalled()
      expect(screen.getByRole('alert').textContent).toMatch(/montant/i)
      expect(compte(container)).not.toContain('solde nul')
    }
  })

  it('100 sur 240, sans reçu, envoie 100 sur la ligne puis relit les 140 dus', async () => {
    const { container, depart, enregistrer } = await ouvrirDossier()
    saisir('Montant encaissé', '100,00')
    expect(compte(container)).toContain('100,00 € ventilé(s) sur 100,00 € · solde nul')
    valider()
    valider()
    expect(enregistrer).toHaveBeenCalledTimes(1)
    expect(enregistrer).toHaveBeenCalledWith(expect.objectContaining({ montant: 10000, mode: 'CH', recuDemande: false, adresseRecu: '',
      ventilations: [{ idAffaire: 4200201, idClient: 12, montant: 10000 }] }))
    await waitFor(() => expect(compte(container)).toContain('140,00 € ventilé(s) sur 140,00 €'))
    expect(depart).toHaveBeenLastCalledWith('S12-ENC')
    expect(depart).toHaveBeenCalledTimes(2)
  })

  it('garde le paiement intégral et exige une adresse si le reçu est demandé', async () => {
    const { enregistrer } = await ouvrirDossier([ligne], true)
    valider()
    expect(enregistrer).not.toHaveBeenCalled()
    expect(screen.getByRole('alert').textContent).toMatch(/adresse/i)
    saisir('Adresse du reçu', '7 rue du Banc\n38000 TEST')
    valider()
    expect(enregistrer).toHaveBeenCalledWith(expect.objectContaining({ montant: 24000, recuDemande: true, adresseRecu: '7 rue du Banc\n38000 TEST',
      ventilations: [{ idAffaire: 4200201, idClient: 12, montant: 24000 }] }))
  })

  it('remplace l’adresse proposée, envoie le code du greffe et ouvre le seul reçu confirmé', async () => {
    const { enregistrer, ouvrirEdition } = await ouvrirDossier([ligne], true, '12 rue du Bilan')
    expect(screen.getByDisplayValue('12 rue du Bilan')).toBeTruthy()
    saisir('Mode', 'S12CH')
    saisir('Montant pour Affaire A', '100')
    saisir('Adresse du reçu', '7 rue du Banc\n38000 TEST')
    enregistrer.mockResolvedValueOnce({ fait: true, message: 'Enregistré', editions: [
      { idEdition: 12, document: 'Reçu du banc', produite: true, destinataire: ligne.client, etat: 'Produit' },
    ] })
    valider()
    expect(enregistrer).toHaveBeenCalledWith(expect.objectContaining({ mode: 'S12CH', montant: 10000,
      recuDemande: true, adresseRecu: '7 rue du Banc\n38000 TEST',
      ventilations: [{ idAffaire: 4200201, idClient: 12, montant: 10000 }] }))
    fireEvent.click(await screen.findByRole('button', { name: 'Visualiser' }))
    expect(ouvrirEdition).toHaveBeenCalledWith(12)
  })

  it('un refus du reçu permet de corriger, une réponse perdue interdit un second envoi', async () => {
    const { depart, enregistrer } = await ouvrirDossier([ligne], true, '12 rue du Bilan')
    enregistrer.mockResolvedValueOnce({ fait: false, message: 'Échec du reçu. Aucun encaissement enregistré.' })
      .mockRejectedValueOnce(new Error('Réponse perdue'))
    valider()
    expect((await screen.findByRole('alert')).textContent).toContain('Échec du reçu')
    valider()
    await screen.findByText(/Enregistrement non confirmé/)
    valider()
    expect(enregistrer).toHaveBeenCalledTimes(2)
    expect(depart).toHaveBeenCalledTimes(1)
    expect(screen.queryByText('Visualiser')).toBeNull()
  })

  it('paiement confirmé sans reçu demandé en retour, avertit et relit le solde sans réencaisser', async () => {
    const { depart, enregistrer } = await ouvrirDossier([ligne], true, '12 rue du Bilan')
    saisir('Montant encaissé', '100')
    valider()
    await waitFor(() => expect((screen.getByLabelText('Montant encaissé') as HTMLInputElement).value).toBe('140.00'))
    expect(screen.getByText(/paiement enregistré.*reçu.*non confirmé/i).getAttribute('role')).toBe('alert')
    expect(screen.queryByText('Visualiser')).toBeNull()
    expect(enregistrer).toHaveBeenCalledTimes(1)
    expect(depart).toHaveBeenCalledTimes(2)
  })

  it('répartit au centime, refuse un écart et une ligne incomplète, ne décoche pas au clic dans le champ', async () => {
    const { container, enregistrer } = await ouvrirDossier([ligne, autre])
    saisir('Montant encaissé', '100')
    fireEvent.click(screen.getByLabelText('Montant pour Affaire A'))
    saisir('Montant pour Affaire A', '60,01')
    saisir('Montant pour Affaire B', '39.98')
    expect(compte(container)).toContain('0,01 € à ventiler')
    valider()
    saisir('Montant pour Affaire B', '')
    valider()
    expect(enregistrer).not.toHaveBeenCalled()
    saisir('Montant pour Affaire B', '39.99')
    expect(compte(container)).toContain('100,00 € ventilé(s) sur 100,00 € · solde nul')
    valider()
    expect(enregistrer).toHaveBeenCalledWith(expect.objectContaining({ montant: 10000, ventilations: [
      { idAffaire: 4200201, idClient: 12, montant: 6001 }, { idAffaire: 4200202, idClient: 12, montant: 3999 }] }))
  })

  it('retirer une ligne exclut sa saisie, retirer l’affaire initiale bloque la validation', async () => {
    const { enregistrer, container } = await ouvrirDossier([ligne, autre])
    fireEvent.click(screen.getByText('Affaire A'))
    saisir('Montant encaissé', '60')
    expect(container.querySelectorAll('.rig-lm-carte__valeur')[1]!.textContent).toBe('60,00 €')
    valider()
    expect(enregistrer).not.toHaveBeenCalled()
    fireEvent.click(screen.getByText('Affaire A'))
    saisir('Montant pour Affaire B', 'invalide')
    fireEvent.click(screen.getByText('Affaire B'))
    saisir('Montant encaissé', '240')
    valider()
    expect(enregistrer).toHaveBeenCalledWith(expect.objectContaining({ montant: 24000,
      ventilations: [{ idAffaire: 4200201, idClient: 12, montant: 24000 }] }))
  })

  it('le remboursement exige un montant négatif et le chèque le refuse', async () => {
    const { enregistrer } = await ouvrirDossier()
    saisir('Montant encaissé', '-10,50')
    valider()
    expect(screen.getByRole('option', { name: 'Remboursement' })).toBeTruthy()
    saisir('Mode', 'RBT')
    saisir('Montant encaissé', '10.50')
    valider()
    expect(enregistrer).not.toHaveBeenCalled()
    saisir('Montant encaissé', '-10,50')
    valider()
    expect(enregistrer).toHaveBeenCalledWith(expect.objectContaining({ mode: 'RBT', montant: -1050,
      ventilations: [{ idAffaire: 4200201, idClient: 12, montant: -1050 }] }))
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

describe('EcranEncaissements — sélection multiple', () => {
  it('la case coche pour copier sans ventiler ; « Tout cocher » ; le filtre resserre la sélection', async () => {
    const { container } = ouvrir()
    await screen.findByDisplayValue('2026-09-09')
    fireEvent.click(screen.getByRole('checkbox', { name: 'Cocher la ventilation V-2026-8803' }))
    // La case ne touche pas a la ventilation : toujours deux lignes ventilees.
    expect(container.querySelectorAll('tbody tr.rig-ligne--valide')).toHaveLength(2)
    expect(barreSelection().textContent).toContain('1sélectionnée')
    fireEvent.click(screen.getByRole('checkbox', { name: 'Tout cocher' }))
    expect(container.querySelectorAll('tbody tr.rig-lm-cochee')).toHaveLength(4)
    expect(container.querySelectorAll('tbody tr.rig-ligne--valide.rig-lm-cochee')).toHaveLength(2)
    const texte = (await copierLaSelection()).split('\r\n')
    expect(texte[0]).toBe('N° identifiant\tClient\tAbrégé\tAffaire\tMontant\tSolde affaire\tSolde client\tVentilé')
    expect(texte[1]).toBe('V-2026-8801\tSELARL LEROY & ASSOCIES\tLEROY\t2026B00811 — Immatriculation\t194,85\t194,85\t812,40\toui')
    expect(texte).toHaveLength(5)
    fireEvent.change(screen.getByRole('textbox', { name: 'Aller à une ventilation…' }), { target: { value: '8804' } })
    expect(barreSelection().textContent).toContain('1sélectionnée')
  })
})
