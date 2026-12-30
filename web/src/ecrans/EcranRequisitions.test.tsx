import { afterEach, describe, expect, it, onTestFinished, vi } from 'vitest'
import { cleanup, fireEvent, render, screen, waitFor, within } from '@testing-library/react'
import { EcranRequisitions, type ArticlesRequi, type LigneCommandeWebRequi, type VueRequisitions } from './EcranRequisitions'
import { installerFauxPont, retirerFauxPont } from '../test/faux-pont'
import { libellesZone, valeurAffichee } from '../test/zones'
import { contexteDossier } from '../test/dossier'
import { HabitDesListes } from '../composants/ListeModerne'

afterEach(() => { cleanup(); retirerFauxPont() })

/** Le presse-papiers et le téléchargement espionnés : ce que « Copier » et « Exporter » de la barre de sélection reçoivent. */
function espionnerCopieExport() {
  const copier = vi.fn().mockResolvedValue(undefined)
  Object.defineProperty(navigator, 'clipboard', { configurable: true, value: { writeText: copier } })
  const telecharger = vi.spyOn(HTMLAnchorElement.prototype, 'click').mockImplementation(() => {})
  const url = URL.createObjectURL
  const revoquer = URL.revokeObjectURL
  URL.createObjectURL = vi.fn(() => 'blob:test')
  URL.revokeObjectURL = vi.fn()
  onTestFinished(() => {
    delete (navigator as { clipboard?: unknown }).clipboard
    telecharger.mockRestore()
    URL.createObjectURL = url
    URL.revokeObjectURL = revoquer
  })
  return { copier, telecharger }
}
// fix-ok: tests suivis sur la liste moderne (lot 6 des listes) : tete, vues, chevron, pastilles, filtre Ctrl K, pied -- pas un correctif.

// Les regles (filtre, tri, panier, quantites d'inscription) sont dans
// Pont/EcranRequisitions.cs et EXECUTEES par tests/RequiCheck. Ici : l'ecran
// affiche la vue que la session lui rend, et lui remonte le bon geste.

const web = (rang: number, numero: string, recue: string, etat = 'À traiter'): LigneCommandeWebRequi => ({
  rang, classe: '', origine: 'Infogreffe', numero, recue, demandeur: 'ETUDE MARTIN', famille: 'Endettement',
  codeEdi: 'ET-CREQ', societe: 'TRANSNORD SA', siren: '412 345 678', etat,
})

function vueDeBase(): VueRequisitions {
  return {
    session: 'S', nbATraiter: 2, masquerTraitees: false, cleTri: null, triAscendant: true,
    commandesWeb: [web(0, 'IG-2', '12/11/2026 10:00'), web(1, 'IG-1', '10/11/2026 09:00')],
    commandeWebChoisie: false,
    criteres: { raisonSociale: '', siren: '', dirigeant: '', activite: '', numVoie: '', adresse: '', codePostal: '',
                ville: '', phonetique: false, etendre: false, tousEtb: false, supprCompris: false, guichet: false,
                limiteDossiers: 500 },
    raisonSocialeInvalide: false, volet: 'resultats', nbPanier: 0, compteur: 'recherche non lancée', message: '',
    trouvees: [], aRecherche: false, interrompue: false, limiteRetenue: 500, panier: [], articles: null,
  }
}

/** Une fausse session : chaque geste est note, la vue suivante vient de `reagir`. */
function session(reagir: (vue: VueRequisitions, geste: string, valeur: unknown) => VueRequisitions = (v) => v) {
  const gestes: Array<[string, unknown]> = []
  let vue = vueDeBase()
  const pont = installerFauxPont({
    'EcranRequisitions.Ouvrir': () => vue,
    'EcranRequisitions.Agir': (_s, geste, valeur) => {
      gestes.push([geste as string, valeur])
      vue = reagir(structuredClone(vue), geste as string, valeur)
      return vue
    },
    'EcranRequisitions.Fermer': () => undefined,
  })
  return { gestes, pont }
}

describe('EcranRequisitions', () => {
  it('rien de faux avant la reponse du pont, puis la zone haute et le compteur', async () => {
    let repondre: (v: VueRequisitions) => void = () => {}
    installerFauxPont({
      'EcranRequisitions.Ouvrir': () => new Promise<VueRequisitions>((r) => { repondre = r }),
      'EcranRequisitions.Fermer': () => undefined,
    })
    const { container } = render(<EcranRequisitions />)
    expect(container.querySelector('.rig-proc__corps.rig-proc__corps--cmdweb')).not.toBeNull()
    expect(screen.queryByText('Remplissez un filtre puis lancez la recherche.')).toBeNull()

    repondre(vueDeBase())
    expect(await screen.findByText('Commandes web à traiter')).toBeTruthy()
    expect(screen.getByText('Remplissez un filtre puis lancez la recherche.')).toBeTruthy()
    expect(container.querySelector('.rig-cmdweb .rig-lm-synthese')!.textContent).toBe('2 à traiter · 2 affichée(s)')
    expect(container.querySelector('.rig-resultats-proc .rig-lm-synthese')!.textContent).toBe('recherche non lancée')
    // Neuf colonnes d'avant : origine, demandeur, EDI et SIREN sont dans la ligne depliee (et dans « Trier »).
    const entetes = [...container.querySelectorAll('.rig-cmdweb thead th')].map((th) => th.textContent?.trim())
    // La case « Tout cocher », puis le chevron.
    expect(entetes).toEqual(['', '', 'Société visée', 'N° commande', 'Reçue le', 'Famille', 'État'])
    const tri = within(container.querySelector('.rig-cmdweb') as HTMLElement).getByLabelText('Trier') as HTMLSelectElement
    expect([...tri.options].map((o) => o.textContent))
      .toEqual(['Ordre d\'arrivée', 'Origine', 'N° commande', 'Reçue le', 'Demandeur', 'Famille', 'EDI', 'Société visée', 'Siren', 'État'])
  })

  // Le REQUI de RIG v2 n'a pas de zone des commandes web (RCS\Exe\PROC_REQUI, branche 275) : branchee a la base, la session ne la
  // montre pas (zoneCommandesWeb: false), ni la note « exemple » de ses commandes de demonstration. L'ENTREE qui rend ce test rouge si
  // l'ecran etait faux : zoneCommandesWeb: false -- un ecran qui l'ignore afficherait la bande et sa note. Jumeau : le test d'avant.
  it('branchee a la base, pas de zone des commandes web ni de note « exemple » : les criteres et les resultats seuls', async () => {
    installerFauxPont({
      'EcranRequisitions.Ouvrir': () => ({ ...vueDeBase(), commandesWeb: [], nbATraiter: 0, zoneCommandesWeb: false }),
      'EcranRequisitions.Fermer': () => undefined,
    })
    const { container } = render(<HabitDesListes.Provider value="rig-panneau"><EcranRequisitions /></HabitDesListes.Provider>)
    expect(await screen.findByText('Remplissez un filtre puis lancez la recherche.')).toBeTruthy()
    expect(screen.queryByText('Commandes web à traiter')).toBeNull()
    expect(screen.queryByText(/Commandes web de démonstration/)).toBeNull()
    expect(container.querySelector('.rig-cmdweb')).toBeNull()
    expect(container.querySelector('.rig-proc__corps--cmdweb')).toBeNull()
    expect(container.querySelector('.rig-proc__corps > .rig-criteres.rig-panneau')).toBeTruthy()
    expect(screen.getByText('Remplissez un filtre puis lancez la recherche.').closest('.rig-panneau--groupe')).toBeTruthy()
    expect(container.querySelectorAll('.rig-panneau')).toHaveLength(2)
  })

  it('un clic sur l\'en-tete « Recue le » remonte le tri sur la cle Recue, la session rend le nouvel ordre', async () => {
    const { gestes } = session((v, geste, cle) => {
      if (geste !== 'BasculerTri') return v
      v.cleTri = cle as string
      v.commandesWeb = [...v.commandesWeb].reverse()
      return v
    })
    const { container } = render(<EcranRequisitions />)
    await screen.findByText('IG-2')

    // L'en-tete de colonne (« Recue le » est aussi une option de « Trier »).
    fireEvent.click(within(container.querySelector('.rig-cmdweb thead') as HTMLElement).getByText('Reçue le'))
    await waitFor(() => expect(container.querySelector('.rig-cmdweb tbody tr td:nth-child(4)')!.textContent).toBe('IG-1'))
    expect(gestes).toEqual([['BasculerTri', 'Recue']])
  })

  it('« Trier » remonte la meme bascule que l\'en-tete, pour une colonne passee dans la ligne depliee ; le sens la rejoue', async () => {
    const { gestes } = session((v, geste, cle) => {
      if (geste === 'BasculerTri') v.cleTri = cle as string
      return v
    })
    const { container } = render(<EcranRequisitions />)
    await screen.findByText('IG-2')
    const zone = within(container.querySelector('.rig-cmdweb') as HTMLElement)
    fireEvent.change(zone.getByLabelText('Trier'), { target: { value: 'Demandeur' } })
    await waitFor(() => expect((zone.getByLabelText('Trier') as HTMLSelectElement).value).toBe('Demandeur'))
    fireEvent.click(zone.getByRole('button', { name: 'Ordre croissant, inverser' }))
    expect(gestes).toEqual([['BasculerTri', 'Demandeur'], ['BasculerTri', 'Demandeur']])
  })

  it('les vues « Toutes » et « A traiter » sont la bascule « Masquer les traitees » ; « Marquer traitee » est dans la barre', async () => {
    const { gestes } = session((v, geste) => {
      if (geste === 'MasquerTraitees') v.masquerTraitees = !v.masquerTraitees
      if (geste === 'ChoisirCommandeWeb') v.commandeWebChoisie = true
      return v
    })
    const { container } = render(<EcranRequisitions />)
    await screen.findByText('IG-2')
    const zone = within(container.querySelector('.rig-cmdweb') as HTMLElement)
    expect(zone.getByRole('button', { name: 'Toutes' }).getAttribute('aria-pressed')).toBe('true')
    fireEvent.click(zone.getByRole('button', { name: 'Toutes' }))
    expect(gestes).toEqual([])
    fireEvent.click(zone.getByRole('button', { name: 'À traiter 2' }))
    await waitFor(() => expect(zone.getByRole('button', { name: 'À traiter 2' }).getAttribute('aria-pressed')).toBe('true'))
    const marquer = zone.getByRole('button', { name: 'Marquer traitée' }) as HTMLButtonElement
    expect(marquer.disabled).toBe(true)
    fireEvent.click(screen.getByText('IG-1').closest('tr')!)
    await waitFor(() => expect(marquer.disabled).toBe(false))
    fireEvent.click(marquer)
    expect(gestes).toEqual([['MasquerTraitees', null], ['ChoisirCommandeWeb', 1], ['MarquerTraitee', null]])
  })

  it('la ligne depliee d\'une commande web montre origine, demandeur, EDI et SIREN, et rapproche par son rang', async () => {
    const { gestes } = session()
    const { container } = render(<EcranRequisitions />)
    const ligne = (await screen.findByText('IG-1')).closest('tr')!
    expect(ligne.querySelector('.rig-lm-pastille')!.className).toBe('rig-lm-pastille rig-lm-t-orange')
    expect(ligne.querySelector('.rig-lm-etat')!.className).toBe('rig-lm-etat rig-lm-t-orange')
    expect(ligne.querySelector('.rig-lm-identite')!.textContent).toBe('TRANSNORD SA412 345 678')
    fireEvent.click(within(ligne).getByRole('button', { name: 'Deplier la ligne' }))
    const detail = container.querySelector('.rig-cmdweb tr.rig-lm-detail')!
    expect(detail.textContent).toContain('OrigineInfogreffe')
    expect(detail.textContent).toContain('DemandeurETUDE MARTIN')
    expect(detail.textContent).toContain('EDIET-CREQ')
    expect(gestes).toEqual([])
    fireEvent.click(within(detail as HTMLElement).getByRole('button', { name: 'Rapprocher d\'un dossier' }))
    expect(gestes).toEqual([['RapprocherCommandeWeb', 1]])
  })

  it('choisir puis double-cliquer une commande web remonte son RANG (rapprochement)', async () => {
    const { gestes } = session()
    render(<EcranRequisitions />)
    const ligne = (await screen.findByText('IG-1')).closest('tr')!
    expect(ligne.getAttribute('title')).toBe('Double-cliquez pour rapprocher cette commande d\'un dossier.')
    // fireEvent.doubleClick n'envoie que « dblclick » (un vrai double-clic envoie aussi deux « click »).
    fireEvent.click(ligne)
    fireEvent.doubleClick(ligne)
    expect(gestes).toEqual([['ChoisirCommandeWeb', 1], ['RapprocherCommandeWeb', 1]])
  })

  it('une frappe dans un critere remonte a chaque touche ; Entree dans les criteres lance la recherche', async () => {
    const { gestes } = session()
    render(<EcranRequisitions />)
    const raison = await screen.findByPlaceholderText('nom de la société')

    fireEvent.input(raison, { target: { value: 'TRANS' } })
    fireEvent.keyDown(raison, { key: 'Enter' })
    expect(gestes).toEqual([['Critere', { champ: 'CritRaisonSociale', valeur: 'TRANS' }], ['Rechercher', null]])
  })

  it('F7 lance la recherche et F5 efface les criteres, comme dans l\'ancien RIG (frmREQUI.cs:421-425) ; la page ne les garde pas', async () => {
    const { gestes } = session()
    render(<EcranRequisitions />)
    const raison = await screen.findByPlaceholderText('nom de la société')

    // fireEvent rend faux quand la touche est marquee traitee (preventDefault) : le navigateur n'en fait rien.
    expect(fireEvent.keyDown(raison, { key: 'F7' })).toBe(false)
    expect(fireEvent.keyDown(raison, { key: 'F5' })).toBe(false)
    expect(gestes).toEqual([['Rechercher', null], ['Effacer', null]])
  })

  it('la limite de dossiers (un @bind d\'entier) ne remonte qu\'a la sortie du champ', async () => {
    const { gestes } = session()
    render(<EcranRequisitions />)
    const limite = (await screen.findByText('Limite max dossiers (50 à 500)')).parentElement!.querySelector('input')!
    expect(limite.value).toBe('500')
    fireEvent.input(limite, { target: { value: '120' } })
    expect(gestes).toEqual([])
    fireEvent.change(limite, { target: { value: '120' } })
    expect(gestes).toEqual([['LimiteDossiers', '120']])
  })

  it('les deux boutons de .rig-criteres__actions gardent le blanc qui les separait sous Razor', async () => {
    session()
    const { container } = render(<EcranRequisitions />)
    await screen.findByText('Rechercher')
    const actions = container.querySelector('.rig-criteres .rig-criteres__actions')!
    expect(actions.textContent).toBe('Rechercher Réinitialiser')
  })

  it('le resultat double-clique part au panier par son rang', async () => {
    const gestes: Array<[string, unknown]> = []
    installerFauxPont({
      'EcranRequisitions.Ouvrir': () => ({
        ...vueDeBase(), aRecherche: true, compteur: '1 ligne(s) / 1 dossier',
        trouvees: [{ rang: 0, radie: true, infobulle: 'TRANSNORD SA\nDossier radié', id: '7', siren: '412 345 678',
                     gestion: '2001B00042', designation: 'TRANSNORD SA', typeAdresse: 'Siège', adresse: '1 rue du Port',
                     type: 'PM', nonInscrit: false, nbInscriptions: 3 }],
      }),
      'EcranRequisitions.Agir': (_s, geste, valeur) => { gestes.push([geste as string, valeur]); return vueDeBase() },
      'EcranRequisitions.Fermer': () => undefined,
    })
    render(<EcranRequisitions />)
    const ligne = (await screen.findByText('2001B00042')).closest('tr')!
    expect(ligne.className).toBe('rig-table__ligne--inerte')
    expect(ligne.getAttribute('title')).toBe('TRANSNORD SA\nDossier radié')
    // La societe en gras, gestion et SIREN en gris ; le type en pastille, l'etat en point colore.
    expect(ligne.querySelector('.rig-lm-identite')!.textContent).toBe('TRANSNORD SA2001B00042 · 412 345 678')
    expect(ligne.querySelector('.rig-lm-pastille')!.className).toBe('rig-lm-pastille rig-lm-t-bleu')
    expect(ligne.querySelector('.rig-lm-etat')!.textContent).toBe('Radiée')
    expect(document.querySelector('.rig-resultats-proc .rig-lm-pied')!.textContent)
      .toBe('1 société(s) affichée(s)Radiées 1Double-clic sur une ligne pour l\'ajouter au panier.')
    fireEvent.doubleClick(ligne)
    expect(gestes).toEqual([['AjouterAuPanier', 0]])
    // La ligne depliee : Id, gestion, adresse, et « Ajouter au panier », le geste du double-clic.
    fireEvent.click(within(ligne).getByRole('button', { name: 'Deplier la ligne' }))
    const detail = document.querySelector('.rig-resultats-proc tr.rig-lm-detail')!
    expect(detail.textContent).toContain('Id7')
    expect(detail.textContent).toContain('Type AdresseSiège')
    fireEvent.click(within(detail as HTMLElement).getByRole('button', { name: 'Ajouter au panier' }))
    expect(gestes).toEqual([['AjouterAuPanier', 0], ['AjouterAuPanier', 0]])
  })

  it('« Aller à une société… » (Ctrl K) filtre les resultats affiches, sans geste ; les puces changent de volet', async () => {
    const gestes: Array<[string, unknown]> = []
    const societe = (rang: number, designation: string, gestion: string) => ({
      rang, radie: false, infobulle: designation, id: String(rang), siren: '412 345 678', gestion, designation,
      typeAdresse: 'Siège', adresse: '1 rue du Port', type: 'PM', nonInscrit: false, nbInscriptions: 1,
    })
    installerFauxPont({
      'EcranRequisitions.Ouvrir': () => ({
        ...vueDeBase(), aRecherche: true, compteur: '2 ligne(s) / 2 dossiers',
        trouvees: [societe(0, 'TRANSNORD SA', '2001B00042'), societe(1, 'SCI DU PARC', '2019B00412')],
      }),
      'EcranRequisitions.Agir': (_s, geste, valeur) => { gestes.push([geste as string, valeur]); return vueDeBase() },
      'EcranRequisitions.Fermer': () => undefined,
    })
    const { container } = render(<EcranRequisitions />)
    await screen.findByText('2001B00042')
    const champ = screen.getByLabelText('Aller à une société…')
    expect(fireEvent.keyDown(window, { key: 'k', ctrlKey: true })).toBe(false)
    expect(document.activeElement).toBe(champ)
    fireEvent.change(champ, { target: { value: 'parc' } })
    expect([...container.querySelectorAll('.rig-resultats-proc tbody tr')].map((tr) => tr.querySelector('.rig-lm-identite__nom')!.textContent))
      .toEqual(['SCI DU PARC'])
    fireEvent.change(champ, { target: { value: 'zzz' } })
    expect(screen.getByText('Aucune des 2 sociétés ne contient « zzz ».')).toBeTruthy()
    expect(gestes).toEqual([])
    const vues = within(container.querySelector('.rig-resultats-proc .rig-lm-vues') as HTMLElement)
    expect(vues.getByRole('button', { name: 'Résultats 2' }).getAttribute('aria-pressed')).toBe('true')
    fireEvent.click(vues.getByRole('button', { name: 'Panier 0' }))
    expect(gestes).toEqual([['Volet', 'panier']])
  })

  it('volet Articles : refus KBIS, travail perime, et la quantite d\'une inscription cochee', async () => {
    const articles: ArticlesRequi = {
      numCommande: 1, designation: 'TRANSNORD SA', kBisPossible: false, nbKBis: 0, nbHistorique: 0, nbDAS: 0,
      cnfPossible: true, nbCertifNonFaillite: 0, dateCnf: '2026-11-18', nbCertifNonRcs: 0, dateCnRcs: '2026-11-18',
      nbCertifNonRsac: 0, dateCnRsac: '2026-11-18', nbCertifNonOppo: 0, nbNonOppoFusion: 0, nbNonOppoTup: 0, nbNonOppoTupBodacc: 0, dateCnOppo: '2026-11-18', nbDjCopie: 0,
      nbDjExpedition: 0, nbNavire: 0, nbBeInterne: 0, nbBeExterne: 0, nomSci: '', nomRequi: '',
      dateTravail: '2026-09-01', travailFrais: false, ageTravailJours: 78, joursFraicheur: 30, toutCoche: false,
      cases: [{ libelle: 'NJ', titre: 'NJ', cochee: false, qte: 0 }, { libelle: 'Privilege', titre: 'Types d\'inscription : PRIV', cochee: true, qte: 2 }],
      nbInscr: 2,
    }
    const gestes: Array<[string, unknown]> = []
    installerFauxPont({
      'EcranRequisitions.Ouvrir': () => ({ ...vueDeBase(), volet: 'articles', compteur: 'commande 1', articles }),
      'EcranRequisitions.Agir': (_s, geste, valeur) => { gestes.push([geste as string, valeur]); return { ...vueDeBase(), volet: 'articles', articles } },
      'EcranRequisitions.Fermer': () => undefined,
    })
    const { container } = render(<HabitDesListes.Provider value="rig-panneau"><EcranRequisitions /></HabitDesListes.Provider>)
    const commande = await screen.findByText('Commande 1 - TRANSNORD SA')
    const corps = container.querySelector('.rig-proc__corps--cmdweb')!
    expect(screen.getByText('Commandes web à traiter').closest('.rig-panneau')).toBe(corps.querySelector(':scope > .rig-cmdweb'))
    expect(screen.getByText('Rechercher').closest('.rig-panneau')).toBe(corps.querySelector(':scope > .rig-criteres'))
    const volet = screen.getByRole('region', { name: 'Articles commandés' })
    expect(commande.closest('.rig-panneau')).toBe(volet)
    expect(volet.classList.contains('rig-panneau--groupe')).toBe(true)
    expect(corps.querySelectorAll('.rig-panneau')).toHaveLength(3)
    expect(screen.getByText('KBIS interdit : cette ligne n\'est pas inscrite au registre.')).toBeTruthy()
    expect(screen.getByText('KBIS').parentElement!.querySelector('input')!.disabled).toBe(true)
    expect(screen.getByText('Travail périmé : 78 jour(s), au-delà des 30 jours. Pièces à refaire.')).toBeTruthy()

    // « À saisir / À lire » (conv-2576) : le total des inscriptions est la somme du C#, il se lit.
    expect(libellesZone('Commande 1', 'à lire')).toEqual(['Qté inscriptions (total)', 'Âge du travail'])
    expect([valeurAffichee('Qté inscriptions (total)'), valeurAffichee('Âge du travail')]).toEqual(['2', '78 jour(s), limite 30 jours'])
    expect(libellesZone('Inscriptions', 'à saisir')).toContain('Qté Privilege')

    const qte = screen.getByText('Qté Privilege').parentElement!.querySelector('input')!
    expect(qte.value).toBe('2')
    fireEvent.change(qte, { target: { value: '5' } })
    fireEvent.click(within(container.querySelector('.rig-inscriptions') as HTMLElement).getByText('NJ'))
    fireEvent.change(screen.getByText('Date de travail').parentElement!.querySelector('input')!, { target: { value: '2026-11-17' } })
    expect(gestes).toEqual([
      ['ChangerQteInscription', { libelle: 'Privilege', saisie: '5' }],
      ['BasculerInscription', 'NJ'],
      ['Article', { champ: 'DateTravail', valeur: '2026-11-17' }],
    ])
    expect(screen.getByText('Privilege').closest('button')!.getAttribute('title')).toBe('Types d\'inscription : PRIV')
  })

  // Demande du lot 22 (plan-9ec7f16d) : le nom tape dans la barre du haut puis Entree lance la recherche ; jumeau : quand des lignes y repondent, la barre
  // ne fait que filtrer.
  it('la barre du haut puis Entree lance la recherche quand aucune ligne n\'y repond, et seulement alors', async () => {
    const { gestes } = session((v, geste) => {
      if (geste === 'RechercheRapide') {
        v.aRecherche = true
        v.trouvees = [{ rang: 0, id: '1', siren: '412 345 678', gestion: '2012B00114', designation: 'TRANSNORD SA', typeAdresse: 'Siège', adresse: 'AMIENS', type: 'PM',
                        radie: false, nonInscrit: false, nbInscriptions: 2, choisie: false, infobulle: '' } as unknown as VueRequisitions['trouvees'][number]]
        v.approfondir = true
      }
      return v
    })
    render(<EcranRequisitions />)
    const barre = await screen.findByLabelText('Aller à une société…') as HTMLInputElement
    fireEvent.keyDown(barre, { key: 'Enter' })
    expect(gestes).toEqual([])
    fireEvent.change(barre, { target: { value: 'transnord' } })
    fireEvent.keyDown(barre, { key: 'Enter' })
    await screen.findByRole('button', { name: 'Approfondir' })
    expect(gestes).toEqual([['RechercheRapide', 'transnord']])
    fireEvent.change(barre, { target: { value: 'trans' } })
    fireEvent.keyDown(barre, { key: 'Enter' })
    expect(gestes).toHaveLength(1)
    fireEvent.click(screen.getByRole('button', { name: 'Approfondir' }))
    expect(gestes[1]).toEqual(['Approfondir', null])
  })

  it('décisions : le n° de rôle cherché, une décision s\'ajoute au panier par son rang ; celle qui n\'est pas diffusable dit pourquoi', async () => {
    const { gestes, pont } = session()
    const vue = { ...vueDeBase(), volet: 'decisions', horsDossier: { genre: 'decisions', texte: '', message: null, lignes: [
      { rang: 0, titre: '2026F00114 - ALPHA', detail: 'JGT du 12/03/2026', refus: null }, { rang: 1, titre: '2026F00114 - ALPHA', detail: 'ORD du 02/03/2026', refus: 'Son état de diffusion doit être à 3 pour la commander.' }] } }
    retirerFauxPont()
    installerFauxPont({ 'EcranRequisitions.Ouvrir': () => vue, 'EcranRequisitions.Agir': (_s, geste, valeur) => { gestes.push([geste as string, valeur]); return vue }, 'EcranRequisitions.Fermer': () => undefined })
    expect(pont).toBeTruthy()
    render(<EcranRequisitions />)
    const role = await screen.findByLabelText('N° de rôle de l\'affaire')
    fireEvent.input(role, { target: { value: '26f114' } })
    fireEvent.keyDown(role, { key: 'Enter' })
    expect(screen.getAllByRole('button', { name: 'Ajouter au panier' })).toHaveLength(1)
    expect(screen.getByText('Son état de diffusion doit être à 3 pour la commander.')).toBeTruthy()
    fireEvent.click(screen.getByRole('button', { name: 'Ajouter au panier' }))
    await waitFor(() => expect(gestes.map(([g]) => g)).toEqual(['TexteHorsDossier', 'ChercherHorsDossier', 'AjouterHorsDossier']))
    expect(gestes[2]?.[1]).toBe(0)
  })

  it('appelle SON pont, et lui seul, et ferme la session au demontage', async () => {
    const { pont } = session()
    const { unmount } = render(<EcranRequisitions />)
    await screen.findByText('IG-1')
    unmount()
    const appels = pont.appels.mock.calls.map((c) => c[0])
    expect(appels).toEqual(['EcranRequisitions.Ouvrir', 'EcranRequisitions.Fermer'])
    expect(pont.appels).toHaveBeenLastCalledWith('EcranRequisitions.Fermer', 'S')
  })
})

// Ouvert depuis la page d'une affaire : des que la session repond, son
// entreprise est cherchee par son SIREN -- les gestes de l'agent, une seule fois
// (plan « Vue du dossier », lot 2).
describe('EcranRequisitions : filtres et sélection multiple', () => {
  const societe = (rang: number, designation: string) => ({
    rang, radie: false, infobulle: designation, id: String(rang + 1), siren: `41${rang} 000 000`, gestion: `2001B0004${rang}`, designation,
    typeAdresse: 'Siège', adresse: '1 rue du Port', type: 'PM', nonInscrit: false, nbInscriptions: rang,
  })
  const commande = (rang: number, designation: string) => ({
    rang, enCours: false, numCommande: rang + 1, siren: '412 345 678', gestion: '', designation, adresse: '1 rue du Port', resume: 'KBIS x1',
  })

  it('commandes web : le filtre rapide resserre la liste et la sélection ; « Marquer traitées » choisit puis marque chaque cochée', async () => {
    const { gestes } = session()
    const { container } = render(<EcranRequisitions />)
    await screen.findByText('IG-1')
    const zone = within(container.querySelector('.rig-cmdweb') as HTMLElement)
    fireEvent.click(zone.getByRole('checkbox', { name: 'Tout cocher' }))
    expect(zone.getByRole('toolbar', { name: 'Actions sur la sélection' }).textContent).toContain('2sélectionnées')
    // Cocher ne choisit pas la commande.
    expect(gestes).toEqual([])
    fireEvent.change(zone.getByLabelText('Filtrer les commandes web…'), { target: { value: 'IG-1' } })
    expect(container.querySelectorAll('.rig-cmdweb tbody tr')).toHaveLength(1)
    await waitFor(() => expect(zone.getByRole('toolbar', { name: 'Actions sur la sélection' }).textContent).toContain('1sélectionnée'))
    const { copier } = espionnerCopieExport()
    fireEvent.click(zone.getByRole('button', { name: 'Copier' }))
    await waitFor(() => expect(copier).toHaveBeenCalledTimes(1))
    expect(String(copier.mock.calls[0]![0]).split('\r\n')[1]).toBe('Infogreffe\tIG-1\t10/11/2026 09:00\tETUDE MARTIN\tEndettement\tET-CREQ\tTRANSNORD SA\t412 345 678\tÀ traiter')
    fireEvent.click(zone.getByRole('button', { name: 'Marquer traitées' }))
    await waitFor(() => expect(gestes).toEqual([['ChoisirCommandeWeb', 1], ['MarquerTraitee', null]]))
    expect(zone.queryByRole('toolbar', { name: 'Actions sur la sélection' })).toBeNull()
  })

  it('résultats : « Tout cocher » puis « Ajouter au panier » en lot, par rang ; Exporter télécharge', async () => {
    const vue = { ...vueDeBase(), aRecherche: true, compteur: '2 ligne(s)', trouvees: [societe(0, 'ALPHA SA'), societe(1, 'BETA SARL')] }
    const notes: Array<[string, unknown]> = []
    installerFauxPont({
      'EcranRequisitions.Ouvrir': () => vue,
      'EcranRequisitions.Agir': (_s, geste, valeur) => { notes.push([geste as string, valeur]); return vue },
      'EcranRequisitions.Fermer': () => undefined,
    })
    const { container } = render(<EcranRequisitions />)
    await screen.findByText('BETA SARL')
    const resultats = within(container.querySelector('.rig-resultats-proc') as HTMLElement)
    fireEvent.click(resultats.getByRole('checkbox', { name: 'Tout cocher' }))
    const { telecharger } = espionnerCopieExport()
    fireEvent.click(resultats.getByRole('button', { name: 'Exporter' }))
    expect(telecharger).toHaveBeenCalledTimes(1)
    fireEvent.click(resultats.getByRole('button', { name: 'Ajouter au panier' }))
    await waitFor(() => expect(notes).toEqual([['AjouterAuPanier', 0], ['AjouterAuPanier', 1]]))
  })

  it('panier : filtre rapide, sélection resserrée, « Retirer du panier » du dernier au premier (le pont renumérote)', async () => {
    const vue = { ...vueDeBase(), volet: 'panier', nbPanier: 3, compteur: '3 commande(s)',
                  panier: [commande(0, 'ALPHA SA'), commande(1, 'BETA SARL'), commande(2, 'ALPINE SAS')] }
    const notes: Array<[string, unknown]> = []
    installerFauxPont({
      'EcranRequisitions.Ouvrir': () => vue,
      'EcranRequisitions.Agir': (_s, geste, valeur) => { notes.push([geste as string, valeur]); return vue },
      'EcranRequisitions.Fermer': () => undefined,
    })
    const { container } = render(<EcranRequisitions />)
    await screen.findByText('BETA SARL')
    fireEvent.change(screen.getByLabelText('Filtrer le panier…'), { target: { value: 'alp' } })
    expect([...container.querySelectorAll('.rig-resultats-proc tbody .rig-lm-identite__nom')].map((n) => n.textContent)).toEqual(['ALPHA SA', 'ALPINE SAS'])
    const volet = within(container.querySelector('.rig-resultats-proc') as HTMLElement)
    fireEvent.click(volet.getByRole('checkbox', { name: 'Tout cocher' }))
    expect(volet.getByRole('toolbar', { name: 'Actions sur la sélection' }).textContent).toContain('2sélectionnées')
    // Cocher ne choisit pas la commande (son clic l'ouvrirait dans les articles).
    expect(notes).toEqual([])
    fireEvent.click(volet.getByRole('button', { name: 'Retirer du panier' }))
    await waitFor(() => expect(notes).toEqual([['Supprimer', 2], ['Supprimer', 0]]))
  })

  it("panier en base : le client facturé, les cases de l'envoi et la fenêtre de choix, comme la fenêtre d'impression de RIG v2 ; absents sans serveur", async () => {
    const choix = { role: 'Facture', titre: 'Client à facturer', interesse: null, dirigeant: null, sansPersonne: null, sansDirigeant: null, recherche: '', trouves: [],
                    messageRecherche: null, civilites: [], nouveau: { civilite: 'PM', nom: '', prenom: '', voie: '', complement: '', codePostal: '', ville: '' }, erreur: null }
    const envoi = { facture: null, destinataire: null, destinataireDifferent: false, remiseAuGuichet: false, nonFacturable: false, choix: null }
    let vue: object = { ...vueDeBase(), volet: 'panier', nbPanier: 1, compteur: '1 commande(s)', panier: [commande(0, 'ALPHA SA')], envoi }
    const notes: Array<[string, unknown]> = []
    installerFauxPont({
      'EcranRequisitions.Ouvrir': () => vue,
      'EcranRequisitions.Agir': (_s, geste, valeur) => {
        notes.push([geste as string, valeur])
        if (geste === 'OuvrirChoixClient') vue = { ...vue, envoi: { ...envoi, choix } }
        return vue
      },
      'EcranRequisitions.Fermer': () => undefined,
    })
    const { unmount } = render(<EcranRequisitions />)
    fireEvent.click(await screen.findByRole('checkbox', { name: 'Non facturable' }))
    fireEvent.click(screen.getByRole('checkbox', { name: 'Remise au guichet' }))
    fireEvent.click(screen.getByRole('button', { name: 'Choisir…' }))
    expect(await screen.findByRole('dialog', { name: 'Client à facturer' })).toBeTruthy()
    expect(notes).toEqual([['GuichetCase', { cle: 'NonFacturable', coche: true }], ['GuichetCase', { cle: 'RemiseAuGuichet', coche: true }], ['OuvrirChoixClient', 'Facture']])
    unmount()
    vue = { ...vueDeBase(), volet: 'panier', nbPanier: 1, panier: [commande(0, 'ALPHA SA')] }
    render(<EcranRequisitions />)
    await screen.findByText('ALPHA SA')
    expect(screen.queryByRole('checkbox', { name: 'Non facturable' })).toBeNull()
  })

  /** La commande 1 au volet Articles, avec ces cases d'inscriptions (aucune cochee). */
  const commandeAvec = (inscriptions: string[]) => ({
    numCommande: 1, designation: 'TRANSNORD SA', kBisPossible: true, nbKBis: 0, nbHistorique: 0, nbDAS: 0,
    cnfPossible: true, nbCertifNonFaillite: 0, dateCnf: '', nbCertifNonRcs: 0, dateCnRcs: '', nbCertifNonRsac: 0, dateCnRsac: '',
    nbCertifNonOppo: 0, nbNonOppoFusion: 0, nbNonOppoTup: 0, nbNonOppoTupBodacc: 0, dateCnOppo: '', nbDjCopie: 0, nbDjExpedition: 0, nbNavire: 0, nbBeInterne: 0, nbBeExterne: 0, nomSci: '',
    nomRequi: '', dateTravail: '2026-11-18', travailFrais: true, ageTravailJours: 0, joursFraicheur: 30, toutCoche: false, nbInscr: 0,
    cases: inscriptions.map((libelle) => ({ libelle, titre: libelle, cochee: false, qte: 0 })),
  })

  it('articles : le filtre des inscriptions ne resserre que les cases montrées, sans geste', async () => {
    const articles = commandeAvec(['NJ', 'Privilege', 'Nantissement', 'Credit-bail'])
    const notes: Array<[string, unknown]> = []
    installerFauxPont({
      'EcranRequisitions.Ouvrir': () => ({ ...vueDeBase(), volet: 'articles', compteur: 'commande 1', articles }),
      'EcranRequisitions.Agir': (_s, geste, valeur) => { notes.push([geste as string, valeur]); return { ...vueDeBase(), volet: 'articles', articles } },
      'EcranRequisitions.Fermer': () => undefined,
    })
    const { container } = render(<EcranRequisitions />)
    await screen.findByText('Commande 1 - TRANSNORD SA')
    fireEvent.change(screen.getByLabelText('Filtrer les inscriptions'), { target: { value: 'nant' } })
    const cases = () => [...container.querySelectorAll('.rig-inscriptions button')].map((b) => b.textContent)
    expect(cases()).toEqual(['Tout cocher', 'Nantissement'])
    fireEvent.keyDown(screen.getByLabelText('Filtrer les inscriptions'), { key: 'Escape' })
    expect(cases()).toEqual(['Tout cocher', 'NJ', 'Privilege', 'Nantissement', 'Credit-bail'])
    expect(notes).toEqual([])
  })

  it('articles : pendant le filtre, la grille des inscriptions garde sa hauteur entiere (la page ne saute plus sous le champ)', async () => {
    // jsdom ne mesure rien : la grille entiere fait 150 px, puis 30 px une fois resserree.
    let hauteur = 150
    const mesure = vi.spyOn(HTMLElement.prototype, 'offsetHeight', 'get')
      .mockImplementation(function (this: HTMLElement) { return this.classList.contains('rig-inscriptions') ? hauteur : 0 })
    onTestFinished(() => mesure.mockRestore())
    const articles = commandeAvec(['NJ', 'Maritime', 'Fluvial'])
    installerFauxPont({
      'EcranRequisitions.Ouvrir': () => ({ ...vueDeBase(), volet: 'articles', compteur: 'commande 1', articles }),
      'EcranRequisitions.Fermer': () => undefined,
    })
    const { container } = render(<EcranRequisitions />)
    await screen.findByText('Commande 1 - TRANSNORD SA')
    const grille = () => container.querySelector<HTMLElement>('.rig-inscriptions')!
    const filtre = screen.getByLabelText('Filtrer les inscriptions')
    expect(grille().style.minHeight).toBe('')
    fireEvent.change(filtre, { target: { value: 'm' } })
    hauteur = 30
    fireEvent.change(filtre, { target: { value: 'mari' } })
    expect([...grille().querySelectorAll('button')].map((b) => b.textContent)).toEqual(['Tout cocher', 'Maritime'])
    // ... et les cases restantes se rangent en haut, sous le champ.
    expect([grille().style.minHeight, grille().style.alignContent]).toEqual(['150px', 'start'])
    fireEvent.keyDown(filtre, { key: 'Escape' })
    expect(grille().style.minHeight).toBe('')
  })
})

describe('EcranRequisitions ouvert depuis une affaire', () => {
  it('pose son SIREN et lance la recherche, une fois', async () => {
    const { gestes } = session()
    const { rerender } = render(<EcranRequisitions dossier={contexteDossier()} />)
    await waitFor(() => expect(gestes).toEqual([['Critere', { champ: 'CritSiren', valeur: '812 445 901' }], ['Rechercher', null]]))
    rerender(<EcranRequisitions dossier={contexteDossier()} />)
    fireEvent.click(screen.getByRole('button', { name: 'Réinitialiser' }))
    await waitFor(() => expect(gestes.map(([g]) => g)).toEqual(['Critere', 'Rechercher', 'Effacer']))
  })

  it('sans affaire, ou une affaire sans SIREN : aucun geste a l\'ouverture', async () => {
    const { gestes } = session()
    const sans = render(<EcranRequisitions dossier={null} />)
    await screen.findByText('Commandes web à traiter')
    sans.unmount()
    render(<EcranRequisitions dossier={contexteDossier({ siren: '' })} />)
    await screen.findByText('Commandes web à traiter')
    fireEvent.click(screen.getByRole('button', { name: 'Rechercher' }))
    await waitFor(() => expect(gestes).toEqual([['Rechercher', null]]))
  })
})

// Une societe non inscrite n'a pas de gestion : son objet gris ne garde pas de « · » orphelin (capture du lot 6).
describe('EcranRequisitions, identite d\'une societe', () => {
  it('sans gestion, le SIREN seul ; avec, « gestion · SIREN »', async () => {
    const societe = (rang: number, gestion: string, siren: string) => ({
      rang, radie: false, infobulle: '', id: String(rang), siren, gestion, designation: `SOCIETE ${rang}`,
      typeAdresse: 'Siège', adresse: '1 rue du Port', type: 'PP', nonInscrit: gestion === '', nbInscriptions: 0,
    })
    installerFauxPont({
      'EcranRequisitions.Ouvrir': () => ({ ...vueDeBase(), aRecherche: true, compteur: '3 ligne(s)',
        trouvees: [societe(0, '', '412 345 678'), societe(1, '2001B00042', '412 345 679'), societe(2, '', '')] }),
      'EcranRequisitions.Fermer': () => undefined,
    })
    const { container } = render(<EcranRequisitions />)
    await screen.findByText('2001B00042')
    expect([...container.querySelectorAll('.rig-resultats-proc .rig-lm-identite__objet')].map((o) => o.textContent))
      .toEqual(['412 345 678', '2001B00042 · 412 345 679', ''])
    expect(container.querySelector('.rig-resultats-proc tbody .rig-lm-etat')!.textContent).toBe('Non inscrite')
  })
})
