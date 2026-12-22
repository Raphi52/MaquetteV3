import { readFileSync } from 'node:fs'
import { join } from 'node:path'
import { afterEach, describe, expect, it, onTestFinished, vi } from 'vitest'
import { act, cleanup, fireEvent, render, screen, waitFor, within } from '@testing-library/react'
import { DureeBascule, DureeRoulement, EcranCommandesWeb, SuiviAutomate, type CreationNonInscritCw, type PanneauCw, type RapprochementCw, type VueCommandesWeb } from './EcranCommandesWeb'
import { installerFauxPont, retirerFauxPont } from '../test/faux-pont'
import { contexteDossier } from '../test/dossier'
import type { LigneEdition } from '../plan/types'
import { jetonsDuPanneau, PLEINES } from '../accueil/nouveau/charte'
import { contraste, meler, PALETTES } from '../accueil/nouveau/habits'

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

// Les regles (tuiles, filtre, groupes, rapprochement, delivrance, transitions)
// sont dans Metier/TraitementCommandes.cs, jouees par Pont/EcranCommandesWeb.cs
// et EXECUTEES par tests/CommandesWebCheck. Ici : l'ecran affiche la vue que
// la session lui rend, et lui remonte le bon geste.

function vueDeBase(): VueCommandesWeb {
  return {
    session: 'S',
    tuiles: [
      { etat: 'ATraiter', libelle: 'À traiter', nombre: 6, actif: true, part: 67, detail: 'dont 1 rejetée(s)' },
      { etat: 'EnAttente', libelle: 'Mise en attente', nombre: 2, actif: false, part: 22, detail: 'en attente d\'un complément' },
      { etat: 'Validee', libelle: 'Validée', nombre: 0, actif: false, part: 0, detail: 'dont 0 par l\'automate' },
      { etat: 'Manuelles', libelle: 'Commandes manuelles', nombre: 1, actif: false, part: 11, detail: 'saisies au guichet' },
    ],
    rapide: '',
    rechercheOuverte: false, rechercheAffinee: false, resumeCriteres: 'Tous les types', criteresAppliques: '',
    recherche: { famille: '', familles: [{ valeur: 'Faillite', libelle: 'Faillite' }], du: '', au: '', siren: '',
                 reference: '', enAttenteEnvoi: false, dateTravail: '18/11/2026' },
    message: null, tableau: 'ATraiter',
    etiquettes: [
      { famille: '', libelle: 'Toutes', nombre: 2, active: true },
      { famille: 'EtatEndettement', libelle: 'État d\'endettement', nombre: 1, active: false },
      { famille: 'NonOpposition', libelle: 'Non-opposition', nombre: 1, active: false },
    ],
    statistiques: {
      reussies: 3, ratees: 2, taux: 60, nonPassees: 1,
      raisons: [
        { texte: 'Aucun débiteur trouvé', nombre: 2, part: 100 },
        { texte: 'Aucun type d\'inscription coché', nombre: 1, part: 50 },
      ],
    },
    lignes: [
      { id: 3, rang: 1, active: false, nom: 'TRANSNORD SA', precisions: 'IG-12345 · 12/11', type: 'État d\'endettement', direct: true,
        avancement: '2/3', prete: false, date: '12/11/2026', reference: 'IG-12345', etat: 'À traiter', valideePar: null,
        raison: 'Aucun débiteur trouvé', sorteRaison: 'automate' },
      { id: 7, rang: 5, active: false, nom: 'SCI DU PARC', precisions: 'IG-12399 · 13/11', type: 'Non-opposition', direct: false,
        avancement: '3/3', prete: true, date: '13/11/2026', reference: 'IG-12399', etat: 'Rejetée', valideePar: null,
        raison: 'Rejetée : doublon', sorteRaison: 'rejet' },
    ],
    panneau: null, coordonnees: null,
  }
}

function panneau(): PanneauCw {
  return {
    id: 7, titre: 'Faillite — SCI DU PARC', rang: 5, type: 'Faillite', etat: null, nom: 'SCI DU PARC',
    reference: 'IG-12399 · reçue le 13/11/2026', sirenConsultation: '418 500 004', enveloppe: null, saisie: null,
    donneesRecues: [{ libelle: 'Raison sociale', valeur: 'SCI DU PARC' }], traitee: null, motifAttente: null,
    rapprochement: null, types: null, nonOpposition: null,
    certificats: { dateTravail: '18/11/2026', basculeFaillite: false, certificatDeFaillite: false,
                   lignes: [{ valeur: 'NonFaillite', libelle: 'Certificat de non-faillite', quantite: 1, actif: true, bloque: false, motif: null }] },
    pied: { bande: null, barre: '1 document à éditer', documents: [{ document: 'Certificat', bac: 'Bac 1', exemplaires: '1', origine: 'Paramètre' }],
            attenteRefusee: false, blocage: 'Retenez un dossier avant de valider.', avancement: '2 / 3' },
    etapes: [
      { nom: 'Dossier concerné', faite: false, resume: '', manque: 'Retenez un dossier avant de valider.' },
      { nom: 'Certificats', faite: true, resume: 'Certificat de non-faillite × 1', manque: null },
      { nom: 'Édition', faite: true, resume: '1 document à éditer', manque: null },
    ],
    choixDeplie: false,
  }
}

function session(depart: VueCommandesWeb, reagir: (vue: VueCommandesWeb, geste: string, valeur: unknown) => VueCommandesWeb = (v) => v) {
  const gestes: Array<[string, unknown]> = []
  let vue = depart
  const pont = installerFauxPont({
    'EcranCommandesWeb.Ouvrir': () => vue,
    'EcranCommandesWeb.Agir': (_s, geste, valeur) => {
      gestes.push([geste as string, valeur])
      vue = reagir(structuredClone(vue), geste as string, valeur)
      return vue
    },
    'EcranCommandesWeb.Fermer': () => undefined,
  })
  return { gestes, pont }
}

// Les initiales décoratives sont contrôlées à part du texte de la cellule.
function texteCellule(c: Element) {
  return (c.querySelector('.rig-lm-identite__textes') ?? c).textContent
}

describe('Décision sur les certificats', () => {
  it('montre le contrôle daté et le refus sans imposer de projet de fusion', async () => {
    const p = panneau()
    p.certificats = null
    p.nonOpposition = { sousTypes: [{ valeur: 'FusionScission', libelle: 'CNO-FS', inerte: false, coche: true }],
      quantite: 2, quantiteActive: true, certificatDOpposition: false, produit: 'CNO-FS', typeProbable: 'FusionScission',
      controle: { derniereFormalite: '12/12/2026', delai: '8 j < 9 j', seuil: 9, issue: 'Rejet', motif: 'Choisissez un projet.' } }
    p.decision = { dateTravail: '2026-12-20', confirmation: null, refus: 'Choisissez un projet.', reserve: null,
      remplacement: null, pieces: [], projet: '', etablissement: '', publication: 'BODACC', oppositionPossible: true,
      etablissements: [], projets: ['P1', 'P2'].map(cle => ({ cle, code: 'PFU', dateEffet: null, numero: cle, dateFormalite: null })) }
    p.pied!.blocage = p.decision.refus
    p.passageReussi = false
    p.raison = 'Fusion à vérifier'
    const { gestes } = session({ ...vueDeBase(), panneau: p })
    render(<EcranCommandesWeb />)
    const projets = await screen.findByRole('combobox', { name: /Projet de fusion/ })
    expect((projets as HTMLSelectElement).value).toBe('')
    expect(screen.getByText('12/12/2026')).toBeTruthy()
    expect(screen.getByText('8 j < 9 j')).toBeTruthy()
    expect(screen.getByText('20/12/2026')).toBeTruthy()
    expect(screen.getByText('Fusion à vérifier')).toBeTruthy()
    expect(screen.getByRole('alert').textContent).toBe('Choisissez un projet.')
    fireEvent.click(screen.getByRole('button', { name: /Valider/ }))
    expect(gestes).toEqual([])
    fireEvent.change(projets, { target: { value: 'P2' } })
    await waitFor(() => expect(gestes).toEqual([['ProjetFusion', 'P2']]))
  })

  it('garde le motif en vue et annule sans valider le remplacement', async () => {
    const p = panneau()
    p.pied!.blocage = null
    const decision = { reserve: 'Le greffe exige une validation manuelle.', refus: null,
      confirmation: null as string | null, dateTravail: '2026-12-20', projets: [], etablissements: [],
      projet: '', etablissement: '', publication: 'BODACC', oppositionPossible: false, remplacement: 'non-faillite', pieces: [
        { libelle: 'Certificat de faillite', exemplaires: 2, maquette: 'CERT_F', lettre: false, avantImpression: true },
      ] }
    const { gestes } = session({ ...vueDeBase(), panneau: { ...p, decision } }, (v, nom) => {
      Object.assign(v.panneau!, { decision: { ...decision, confirmation: nom === 'Decider' ? 'accord-7' : null } })
      return v
    })
    render(<EcranCommandesWeb />)
    expect(await screen.findByText(decision.reserve)).toBeTruthy()
    expect(screen.getByText(/remplace.*non-faillite/i)).toBeTruthy()
    fireEvent.click(screen.getByRole('button', { name: /Valider/ }))
    const dialogue = await screen.findByRole('dialog')
    expect(dialogue.textContent).toContain(decision.reserve)
    expect(dialogue.textContent).toContain('Certificat de faillite × 2')
    fireEvent.click(within(dialogue).getByRole('button', { name: 'Annuler' }))
    await waitFor(() => expect(screen.queryByRole('dialog')).toBeNull())
    expect(gestes).toEqual([['Decider', 'Valider'], ['AnnulerDecision', null]])
    expect(screen.getByText(decision.reserve)).toBeTruthy()
    fireEvent.click(screen.getByRole('button', { name: /Valider/ }))
    fireEvent.click(within(await screen.findByRole('dialog')).getByRole('button', { name: 'Confirmer la délivrance' }))
    await waitFor(() => expect(gestes.at(-1)).toEqual(['ConfirmerDecision', 'accord-7']))
  })
})

describe('Consultation nationale depuis la commande', () => {
  function ouvrir(consulter: (...args: unknown[]) => unknown) {
    const vue = { ...vueDeBase(), panneau: panneau() }
    const pont = installerFauxPont({
      'EcranCommandesWeb.Ouvrir': () => vue,
      'EcranCommandesWeb.Consulter': consulter,
      'EcranCommandesWeb.Agir': (_, geste, id) => geste === 'Choisir'
        ? { ...vue, panneau: { ...panneau(), id, nom: 'Autre commande', sirenConsultation: '' } } : vue,
      'EcranCommandesWeb.Fermer': () => undefined,
    })
    render(<EcranCommandesWeb />)
    return pont
  }
  const pdf = (texte: string) => ({ type: 'application/pdf', pages: [btoa('%PDF-' + texte)], motif: null })

  it('annonce le SIREN de la commande avant tout clic, même sans dossier retenu', async () => {
    const consulter = vi.fn()
    ouvrir(consulter)
    const kbis = await screen.findByRole('button', { name: 'Kbis hors ressort' })
    const rne = screen.getByRole('button', { name: 'Synthèse RNE' })
    fireEvent.mouseEnter(kbis)
    const bulle = screen.getByRole('tooltip')
    expect(bulle.id).toBe(kbis.getAttribute('aria-describedby'))
    expect(bulle.textContent).toContain('Extrait RCS demandé pour le SIREN 418 500 004')
    fireEvent.mouseLeave(kbis)
    expect(screen.queryByRole('tooltip')).toBeNull()
    fireEvent.focus(rne)
    expect(screen.getByRole('tooltip').textContent).toContain("l'INPI pour le SIREN 418 500 004")
    fireEvent.keyDown(rne, { key: 'Escape' })
    expect(screen.queryByRole('tooltip')).toBeNull()
    expect(consulter).not.toHaveBeenCalled()
  })

  it('sans SIREN, explique l’absence des deux documents nationaux et garde les boutons locaux', async () => {
    const consulter = vi.fn()
    ouvrir(consulter)
    fireEvent.click(await screen.findByText('TRANSNORD SA'))
    await screen.findByText('Autre commande')
    expect(screen.queryByText('Kbis hors ressort')).toBeNull()
    expect(screen.queryByText('Synthèse RNE')).toBeNull()
    expect(screen.getByText(/aucun SIREN/)).toBeTruthy()
    for (const nom of ['Kbis', 'État de synthèse', 'Coordonnées du destinataire'])
      expect(screen.getByRole('button', { name: nom })).toBeTruthy()
    expect(consulter).not.toHaveBeenCalled()
  })

  it('ouvre le contenu des deux PDF distincts et revient sur la même commande', async () => {
    const blobs: Blob[] = []
    const revoquer = vi.fn()
    vi.stubGlobal('URL', class extends URL {
      static override createObjectURL(blob: Blob) { return 'blob:piece-' + blobs.push(blob) }
      static override revokeObjectURL = revoquer
    })
    onTestFinished(() => { vi.unstubAllGlobals() })
    const pont = ouvrir((_session, _id, source) => pdf(source + ' 418500004'))
    for (const [libelle, source] of [['Kbis hors ressort', 'KbisHorsRessort'], ['Synthèse RNE', 'SyntheseRne']] as const) {
      fireEvent.click(await screen.findByText(libelle))
      const cadre = await screen.findByTitle(libelle)
      expect(pont.appels).toHaveBeenCalledWith('EcranCommandesWeb.Consulter', 'S', 7, source)
      const url = 'blob:piece-' + blobs.length
      expect(cadre.getAttribute('src')?.split('#')[0]).toBe(url)
      const blob = blobs.at(-1)!
      expect(blob.type).toBe('application/pdf')
      const lecteur = new FileReader()
      lecteur.readAsText(blob)
      await waitFor(() => expect(lecteur.result).toBe('%PDF-' + source + ' 418500004'))
      fireEvent.click(screen.getByText('Retour à la commande'))
      expect(screen.queryByTitle(libelle)).toBeNull()
      expect(revoquer).toHaveBeenCalledWith(url)
      expect(screen.getByText(/IG-12399 · reçue/)).toBeTruthy()
    }
    expect(blobs).toHaveLength(2)
  })

  it('ignore une réponse tardive après le changement de commande', async () => {
    let finir!: (v: unknown) => void
    ouvrir(() => new Promise(resolve => { finir = resolve }))
    fireEvent.click(await screen.findByText('Synthèse RNE'))
    await screen.findByText(/Chargement de la synthèse RNE/)
    fireEvent.click(screen.getByText('TRANSNORD SA'))
    await screen.findByText('Autre commande')
    await act(async () => finir(pdf('ancienne commande')))
    expect(screen.getByText(/aucun SIREN/)).toBeTruthy()
    expect(screen.queryByText(/Chargement de la synthèse RNE/)).toBeNull()
    expect(screen.queryByTitle('Synthèse RNE')).toBeNull()
    expect(screen.queryByRole('alert')).toBeNull()
  })

  it('explique la panne, permet une nouvelle tentative et indique le SIREN absent', async () => {
    const consulter = vi.fn().mockResolvedValueOnce({ type: '', pages: [], motif: 'Infogreffe indisponible.' })
      .mockResolvedValueOnce({ type: '', pages: [], motif: 'Cette commande ne porte aucun SIREN.' })
    ouvrir(consulter)
    fireEvent.click(await screen.findByText('Kbis hors ressort'))
    await screen.findByText('Infogreffe indisponible.')
    fireEvent.click(screen.getByText('Réessayer'))
    await screen.findByText(/aucun SIREN/)
    expect(consulter).toHaveBeenCalledTimes(2)
    expect(screen.queryByTitle('Kbis hors ressort')).toBeNull()
  })
})

describe('EcranCommandesWeb', () => {
  it('illustre les filtres, la machine et la commande choisie sans changer les gestes', async () => {
    const v = vueDeBase()
    v.etiquettes[2] = { famille: 'Faillite', libelle: 'Faillite', active: false, nombre: 1 }
    const { gestes } = session(v, (vue, geste, valeur) => {
      if (geste === 'Choisir') vue.panneau = valeur === 7 ? panneau() : { ...panneau(), id: 3, rapprochement: sansDossier() }
      if (geste === 'LancerAutomate') vue.automateEnCours = true
      return vue
    })
    const { container } = render(<EcranCommandesWeb />)
    await screen.findByText('TRANSNORD SA')
    const dessins = (zone: string) => [...container.querySelectorAll(`${zone} svg[data-dessin][aria-hidden="true"]`)]
      .map(d => d.getAttribute('data-dessin'))
    expect(dessins('.rig-tcw__tuiles')).toEqual(['web', 'attente', 'validee', 'manuelles'])
    expect(dessins('.rig-tcw__automate')).toEqual(['automate'])
    expect(dessins('.rig-tcw__etiquettes')).toEqual(['toutes', 'endettement', 'faillite'])
    expect(dessins('.rig-tcw__liste-entete')).toEqual(['portail'])
    fireEvent.click(screen.getByText('SCI DU PARC'))
    await waitFor(() => expect(dessins('.rig-tcw__panneau-tete')).toEqual(['recu']))
    expect(dessins('.rig-tcw__marches')).toEqual(['dossier', 'certificat', 'imprimante'])
    fireEvent.click(screen.getByText('TRANSNORD SA'))
    await waitFor(() => expect(dessins('.rig-tcw__panneau-tete')).toEqual(['rapprochement']))
    fireEvent.click(screen.getByRole('button', { name: "Lancer l'automate" }))
    const lancer = await screen.findByRole('button', { name: 'Passe en cours…' })
    expect(lancer.getAttribute('aria-busy')).toBe('true')
    expect(lancer.hasAttribute('disabled')).toBe(true)
    expect(gestes).toEqual([['Choisir', 7], ['Choisir', 3], ['LancerAutomate', null]])
  })

  it('déplie le détail de chaque étape sans modifier la commande ni sa progression', async () => {
    const { gestes } = session({ ...vueDeBase(), panneau: panneau() })
    render(<EcranCommandesWeb />)
    const marches = await screen.findByRole('list', { name: 'Marches de la commande' })
    for (const [nom, texte] of [['Dossier concerné', 'Retenez un dossier'], ['Certificats', 'Certificat de non-faillite × 1'], ['Édition', 'Bac 1']] as const) {
      const bouton = within(marches).getByRole('button', { name: nom })
      fireEvent.click(bouton)
      expect(bouton.getAttribute('aria-expanded')).toBe('true')
      expect(document.getElementById(bouton.getAttribute('aria-controls')!)!.textContent).toContain(texte)
      expect(marches.querySelectorAll('[aria-expanded="true"]')).toHaveLength(1)
    }
    fireEvent.click(within(marches).getByRole('button', { name: 'Édition' }))
    expect(marches.querySelector('[aria-expanded="true"]')).toBeNull()
    expect(marches.querySelector('.rig-tcw__pas--en-cours')!.textContent).toContain('Dossier concerné')
    expect(gestes).toEqual([])
  })

  it('montre les cinq pièces au survol ou au clavier sans les demander, puis ouvre au clic', async () => {
    const { gestes } = session({ ...vueDeBase(), panneau: panneau() })
    const { container } = render(<EcranCommandesWeb />)
    const piece = () => container.querySelector('.rig-tcw__documents svg[data-dessin]')?.getAttribute('data-dessin')
    await screen.findByText('Kbis hors ressort')
    expect(piece()).toBe('destinataire')
    for (const [nom, dessin] of [['Kbis', 'kbis'], ['État de synthèse', 'synthese'], ['Kbis hors ressort', 'ressort'], ['Synthèse RNE', 'rne']] as const) {
      const bouton = screen.getByRole('button', { name: nom })
      fireEvent.mouseEnter(bouton)
      expect(piece()).toBe(dessin)
      fireEvent.mouseLeave(bouton)
      fireEvent.focus(bouton)
      expect(piece()).toBe(dessin)
      fireEvent.keyDown(bouton, { key: 'Escape' })
      expect(piece()).toBe('destinataire')
      fireEvent.blur(bouton)
    }
    expect(gestes).toEqual([])
    fireEvent.click(screen.getByRole('button', { name: 'Kbis' }))
    await waitFor(() => expect(gestes).toEqual([['Consulter', 'Kbis']]))
  })

  it('la recherche en pilule ouvre l\'ecran, sans en-tete au-dessus (ni date, ni compte « à traiter »)', async () => {
    session(vueDeBase())
    const { container } = render(<EcranCommandesWeb />)
    await screen.findByText('TRANSNORD SA')
    // L'ordre de la maquette 6 (conv-2786) : pilule, bandeau des pastilles et de l'automate, tableau et detail, puis les familles en
    // bas. L'en-tete date + compte a ete retire (conv-2010) : il prenait de la place, les pastilles donnent ces chiffres.
    expect([...container.querySelector('.rig-tcw')!.children].map((e) => e.className.trim()))
      .toEqual(['rig-lm-tete rig-panneau', 'rig-tcw__bandeau rig-panneau', 'rig-tcw__scene', 'rig-tcw__etiquettes rig-panneau'])
    expect([...container.querySelector('.rig-tcw__bandeau')!.children].map((e) => e.className))
      .toEqual(['rig-tcw__tuiles', 'rig-tcw__espace', 'rig-tcw__automate'])
    // Pas de badge « Ctrl K » dans la pilule (conv-3077) ; le raccourci, lui, y pose toujours le curseur (test plus bas).
    expect(container.querySelector('.rig-lm-tete')!.textContent).not.toContain('Ctrl')
    expect(container.querySelector('.rig-proue')).toBeNull()
    expect(container.textContent).not.toContain('commandes à traiter')
  })

  it('une pastille par tableau (son nombre sur son degrade, puis son libelle), puis le tableau de la pastille active, ses colonnes et ses raisons', async () => {
    session(vueDeBase())
    const { container } = render(<EcranCommandesWeb />)
    await screen.findByText('TRANSNORD SA')
    const tuiles = [...container.querySelectorAll('.rig-tcw__bandeau > .rig-tcw__tuiles > .rig-tcw__tuile')]
    expect(tuiles.map((t) => t.className)).toEqual([
      'rig-tcw__tuile rig-tcw__tuile--ATraiter', 'rig-tcw__tuile rig-tcw__tuile--EnAttente',
      'rig-tcw__tuile rig-tcw__tuile--Validee', 'rig-tcw__tuile rig-tcw__tuile--Manuelles',
    ])
    expect(tuiles.map((t) => t.getAttribute('aria-pressed'))).toEqual(['true', 'false', 'false', 'false'])
    // Les libelles de la maquette 6 (« Manuelles ») ; le nom accessible et l'infobulle gardent ceux du pont et leur detail.
    expect(tuiles.map((t) => t.querySelector('.rig-tcw__tuile-libelle')!.textContent)).toEqual(['À traiter', 'Mise en attente', 'Validée', 'Manuelles'])
    expect(tuiles.map((t) => t.querySelector('.rig-tcw__tuile-nombre')!.textContent)).toEqual(['6', '2', '0', '1'])
    expect(tuiles[0]!.getAttribute('aria-label')).toBe('À traiter : 6 (dont 1 rejetée(s))')
    expect(tuiles[3]!.getAttribute('title')).toBe('Commandes manuelles : saisies au guichet')
    // Le titre de la liste : l'icone, le libelle et le nombre de la pastille active.
    const titre = container.querySelector('.rig-tcw__liste-entete > .rig-tcw__liste-titre')!
    expect(titre.textContent).toBe('À traiter6')
    expect(titre.querySelector('svg')).not.toBeNull()

    // « À traiter » : reçue le, référence, débiteur, famille, raison ; la raison de l'automate et le motif du rejet, teintés.
    const tableau = container.querySelector('.rig-tcw__scene > .rig-tcw__liste table.rig-table')!
    // Sans le cadre .rig-lm, le tableau perd les traits et l'en-tête communs aux listes.
    expect(tableau.matches('.rig-lm .rig-table-cadre > .rig-lm-table')).toBe(true)
    // Hors la case « Tout cocher » de la premiere colonne (la selection, test plus bas).
    expect([...tableau.querySelectorAll('thead th:not(.rig-lm-cellule-case)')].map((t) => t.textContent)).toEqual(['Reçue le', 'Référence', 'Débiteur', 'Famille', 'Raison'])
    const lignes = [...tableau.querySelectorAll('tbody tr')]
    expect(lignes.map((l) => [...l.querySelectorAll('td:not(.rig-lm-cellule-case)')].map(texteCellule))).toEqual([
      ['12/11/2026', 'IG-12345', 'TRANSNORD SARapprochement direct', 'État d\'endettement',
       'Aucun débiteur trouvé'],
      ['13/11/2026', 'IG-12399', 'SCI DU PARC', 'Non-opposition', 'Rejetée : doublon'],
    ])
    expect(lignes.map((l) => l.querySelector('.rig-lm-identite__nom')?.textContent)).toEqual(['TRANSNORD SA', 'SCI DU PARC'])
    expect(lignes[0]!.querySelector('.rig-lm-identite__objet .rig-lm-pastille')?.textContent).toBe('Rapprochement direct')
    expect(container.querySelector('.rig-lm-pied')?.textContent).toBe('2 commandes affichées')
    expect(lignes[0]!.querySelector('td:nth-child(5) .rig-lm-pastille')!.className).toBe('rig-lm-pastille rig-lm-t-bleu')
    expect(lignes[0]!.querySelector('td:nth-child(6) .rig-lm-etat')!.className).toBe('rig-lm-etat rig-lm-t-orange')
    expect(lignes[1]!.querySelector('td:nth-child(6) .rig-lm-etat')!.className).toBe('rig-lm-etat rig-lm-t-rouge')
    expect(lignes[0]!.hasAttribute('aria-current')).toBe(false)
    expect(container.querySelector('.rig-tcw__scene')!.className).toBe('rig-tcw__scene')
  })

  it('au repos, aucune pastille n\'est entouree, pas meme l\'active : seule celle qui gagne une commande prend l\'anneau, le temps de sa lueur', async () => {
    // Maquette 6 : le titre de la liste nomme le tableau montre. Un anneau permanent sur la pastille active doublait celui de la lueur
    // (deux pastilles entourees apres « Mettre en attente… », une seule sur la maquette). Les regles des pastilles sont lues dans
    // rig-accueil.css et jouees sur le vrai DOM ; le survol et le focus clavier ne sont pas le repos.
    const feuille = readFileSync(join(import.meta.dirname, '../../../wwwroot/rig-accueil.css'), 'utf8').replace(/\r\n/g, '\n')
    const regles = [...feuille.matchAll(/\n([^{}\n@/]*rig-tcw__tuile[^{}\n]*)\{([^{}]*)\}/g)]
      .map(([, selecteur, declarations]) => ({ selecteur: selecteur!.trim(), declarations: declarations! }))
      .filter((r) => !/:hover|:focus/.test(r.selecteur))
    const anneau = (e: Element) => regles.filter((r) => e.matches(r.selecteur))
      .map((r) => /(?:^|[;\s])box-shadow:\s*([^;]+);/.exec(r.declarations)?.[1]?.trim()).filter(Boolean).at(-1)
    session(vueDeBase())
    const { container } = render(<EcranCommandesWeb />)
    await screen.findByText('TRANSNORD SA')
    const tuiles = [...container.querySelectorAll('.rig-tcw__tuile')]
    expect(tuiles.map((t) => t.getAttribute('aria-pressed'))).toEqual(['true', 'false', 'false', 'false'])
    expect(tuiles.map(anneau)).toEqual(Array(4).fill('inset 0 0 0 1px color-mix(in srgb, var(--rig-surface) 90%, transparent)'))
    // L'anneau de l'accent n'est que dans la lueur, que porte la pastille qui gagne une commande.
    expect(feuille).toMatch(/@keyframes rig-tcw-luire \{[^}]*box-shadow: inset 0 0 0 1\.5px var\(--rig-accent\)/)
    expect(regles.find((r) => r.selecteur === '.rig-tcw__tuile--hausse')?.declarations).toContain('animation: rig-tcw-luire')
  })

  it('la provenance (demonstration, panne de la base) se pose sur le verre du bandeau, jamais a nu sur la peinture du theme', async () => {
    // Maquette 6 : la peinture du theme est derriere l'ecran. La ligne de provenance (provenance.tsx) est hors de la liste : sans son
    // propre verre, elle tombait sur la peinture et ne se lisait plus (capture de la demonstration, 18/12/2026). Elle est un PANNEAU
    // (portee .rig-panneau, rig-panneaux.css, qui la peint) ; les regles de l'ecran qui la visent, lues dans rig-accueil.css et jouees
    // sur le vrai DOM, ne repeignent pas son fond.
    const feuille = readFileSync(join(import.meta.dirname, '../../../wwwroot/rig-accueil.css'), 'utf8').replace(/\r\n/g, '\n')
    const regles = [...feuille.matchAll(/\n([^{}\n@/]*rig-eg-note[^{}\n]*)\{([^{}]*)\}/g)]
      .map(([, selecteur, declarations]) => ({ selecteur: selecteur!.trim(), declarations: declarations! }))
    for (const [mode, texte] of [['demo', 'Commandes de démonstration'], ['erreur', 'Base injoignable']] as const) {
      session({ ...vueDeBase(), mode, provenance: 'la base du greffe ne répond pas' })
      const { container, unmount } = render(<EcranCommandesWeb />)
      await screen.findByText('TRANSNORD SA')
      const note = container.querySelector('.rig-tcw > .rig-eg-note')
      expect(note?.textContent).toContain(texte)
      expect(note!.classList.contains('rig-panneau'), mode).toBe(true)
      const propres = regles.filter((r) => note!.matches(r.selecteur)).map((r) => r.declarations).join(';')
      expect(propres, mode).not.toMatch(/(?:^|[;\s])(background|backdrop-filter):/)
      unmount()
      cleanup()
      retirerFauxPont()
    }
  })

  it('chaque panneau porte la portee .rig-panneau ; « Selon le theme », sa matiere est le verre d\'avant, a l\'identique', async () => {
    // Le reglage « Panneaux » de l'accueil vaut pour Commandes web (plan-206476cf, 19/12/2026) : la recherche, le bandeau, la liste,
    // la commande ouverte et les familles sont peints par la portee partagee (wwwroot/rig-panneaux.css), plus par un verre propre a
    // l'ecran. En « Selon le theme », la matiere composee doit rester celle de la maquette 6 : la surface du theme a 70 %, le flou de
    // 12 px, le filet, l'ombre et le halo d'avant (texte de --tcw-verre, --tcw-verre-filet et --tcw-verre-ombre au commit c89ecb37).
    session({ ...vueDeBase(), panneau: panneau() })
    const { container } = render(<EcranCommandesWeb />)
    await screen.findByRole('button', { name: 'Fermer' })
    const lire = (f: string) => readFileSync(join(import.meta.dirname, '../../../wwwroot', f), 'utf8').replace(/\r\n/g, '\n')
    // Les groupes (Jarvitel, onglets) partagent les variables mais pas le fond ni le flou.
    // Lire les regles qui visent chaque panneau rendu, meme si elles sont reparties sur plusieurs blocs.
    const feuille = new CSSStyleSheet()
    feuille.replaceSync(lire('rig-panneaux.css').trimStart())
    const regles = [...feuille.cssRules].filter((r): r is CSSStyleRule => r instanceof CSSStyleRule)
    const lireStyle = (e: Element) => {
      const propres = regles.filter((r) => e.matches(r.selectorText))
      return (nom: string) => propres.map((r) => r.style.getPropertyValue(nom)).filter(Boolean).at(-1)
    }
    const racine = lireStyle(document.documentElement)
    // L'ombre a halo, partagee avec le dossier ouvert (.rig-vged .rig-panneau, plan-206476cf, lot 5).
    const accueil = lire('rig-accueil.css')
    const ombre = /\n\.rig-tcw \.rig-panneau, \.rig-vged \.rig-panneau \{[^}]*box-shadow:\s*([^;]+);/.exec(accueil)![1]!.trim()
    for (const selecteur of ['.rig-tcw > .rig-lm-tete', '.rig-tcw__bandeau', '.rig-tcw__liste', '.rig-tcw__panneau', '.rig-tcw__etiquettes']) {
      const element = container.querySelector(selecteur)
      expect(element?.classList.contains('rig-panneau'), selecteur).toBe(true)
      const valeur = lireStyle(element!)
      // Seules les variables sont heritees de :root. Le halo, declare par l'ecran, reste tel quel.
      const deplier = (texte: string): string => texte.replace(/var\((--rig-panneau-[a-z]+)\)/g, (tout, nom: string) => {
        const v = valeur(nom) ?? racine(nom)
        return v === undefined ? tout : deplier(v)
      })
      expect(deplier(valeur('background') ?? ''), selecteur).toBe('color-mix(in srgb, var(--rig-surface) 70%, transparent)')
      expect(deplier(valeur('backdrop-filter') ?? ''), selecteur).toBe('blur(12px) saturate(1.35)')
      expect(deplier(ombre), selecteur).toBe('inset 0 0 0 1px color-mix(in srgb, var(--rig-surface) 75%, transparent), '
        + '0 12px 28px -14px color-mix(in srgb, var(--rig-texte) 45%, transparent), 0 0 26px -6px var(--rig-panneau-halo)')
    }
    // Plus aucun verre propre a l'ecran : une seule source pour la matiere des panneaux.
    expect(accueil).not.toMatch(/--tcw-verre/)
  })

  it('en panneaux clairs et sombres, les dates, les alertes et les marques ecrites dans une teinte se lisent sur le panneau (4,5:1)', async () => {
    // Les textes « encres » de l'ecran melangent une teinte au texte : color-mix(in srgb, var(--x) N%, var(--rig-texte)) dans
    // rig-accueil.css (CharteCheck les mesure deja sur chaque theme, en « Selon le theme »). Dans un panneau clair ou sombre, la teinte
    // et le texte sont ceux que le panneau re-declare (jetonsDuPanneau) : chaque melange y est mesure, theme par theme.
    const accueil = readFileSync(join(import.meta.dirname, '../../../wwwroot/rig-accueil.css'), 'utf8').replace(/\r\n/g, '\n')
    const regles = [...accueil.matchAll(/[^{}]*rig-tcw[^{}]*\{([^{}]*)\}/g)].map((m) => m[1]!).join('\n')
    const alias = Object.fromEntries([...regles.matchAll(/(--tcw-[a-z]+):\s*var\(--rig-([a-z0-9-]+)\);/g)].map((m) => [m[1]!, m[2]!]))
    const encres = [...new Set([...regles.matchAll(/color-mix\(in srgb, var\((--(?:rig|tcw)-[a-z0-9-]+)\) (\d+)%, var\(--rig-texte\)\)/g)]
      .filter((m) => m[1] !== '--tcw-teinte').map((m) => `${m[1]}|${m[2]}`))].map((e) => e.split('|') as [string, string])
    expect(encres.map(([j]) => j)).toEqual(expect.arrayContaining(['--tcw-r', '--tcw-o', '--rig-palier-vide']))
    const illisibles = Object.keys(PALETTES).flatMap((theme) => PLEINES.flatMap((matiere) => {
      const j = jetonsDuPanneau(PALETTES[theme]!, matiere)
      return encres.map(([jeton, part]) => {
        const nom = jeton.startsWith('--tcw-') ? alias[jeton]! : jeton.slice('--rig-'.length)
        const encre = meler(j.texte!, j[nom]!, Number(part) / 100), ratio = contraste(encre, j.surface!)
        return ratio < 4.5 ? `${theme} ${matiere} ${jeton} ${part} % : ${ratio.toFixed(2)}` : ''
      }).filter(Boolean)
    }))
    expect(illisibles).toEqual([])
  })

  it('les colonnes suivent la tuile : « Validée par » l\'automate ou l\'agent ; les commandes manuelles, leur client et leur état', async () => {
    const ligne = vueDeBase().lignes[0]!
    session({ ...vueDeBase(), tableau: 'Validee', statistiques: null, lignes: [
      { ...ligne, id: 1, raison: null, sorteRaison: null, valideePar: 'Automate', date: '03/12/2026' },
      { ...ligne, id: 2, raison: null, sorteRaison: null, valideePar: 'arthur.lepley', date: '01/12/2026', direct: false },
    ] })
    const { container, unmount } = render(<EcranCommandesWeb />)
    await screen.findByText('arthur.lepley')
    expect([...container.querySelectorAll('thead th:not(.rig-lm-cellule-case)')].map((t) => t.textContent)).toEqual(['Traitée le', 'Référence', 'Débiteur', 'Famille', 'Validée par'])
    expect(container.querySelector('tbody tr td:nth-child(6) .rig-lm-pastille')!.textContent).toBe('Automate')
    // Pas de statistiques hors « À traiter ».
    expect(container.querySelector('.rig-tcw__statistiques')).toBeNull()
    unmount()
    cleanup()
    retirerFauxPont()

    session({ ...vueDeBase(), tableau: 'Manuelles', statistiques: null, lignes: [
      { ...ligne, id: 12, nom: 'DECOR LOISIRS', reference: 'MAN-3801-0001', date: '01/10/2026', raison: null, sorteRaison: null, etat: 'Validée', direct: false },
    ] })
    const deux = render(<EcranCommandesWeb />)
    await screen.findByText('DECOR LOISIRS')
    expect([...deux.container.querySelectorAll('thead th:not(.rig-lm-cellule-case)')].map((t) => t.textContent)).toEqual(['Saisie le', 'Référence', 'Client', 'État'])
    expect([...deux.container.querySelectorAll('tbody td:not(.rig-lm-cellule-case)')].map(texteCellule)).toEqual(['01/10/2026', 'MAN-3801-0001', 'DECOR LOISIRS', 'Validée'])
    expect(deux.container.querySelector('.rig-lm-identite__nom')?.textContent).toBe('DECOR LOISIRS')
    expect(deux.container.querySelector('.rig-lm-pied')?.textContent).toBe('1 commande affichée')
    expect(deux.container.querySelector('tbody .rig-lm-etat')!.className).toBe('rig-lm-etat rig-lm-t-vert')
  })

  it('commande manuelle ouverte : le trait garde la couleur de l’état quand sa colonne disparaît', async () => {
    const vue = vueDeBase()
    const ligne = { ...vue.lignes[1]!, active: true, raison: null, sorteRaison: null, etat: 'Rejetée' }
    session({ ...vue, tableau: 'Manuelles', statistiques: null, lignes: [ligne], panneau: panneau() })
    const { container } = render(<EcranCommandesWeb />)
    const nom = await screen.findByText(ligne.nom, { selector: '.rig-tcw__cmd-nom' })
    const ouverte = nom.closest('tr')!
    expect(ouverte.style.getPropertyValue('--rig-lm-trait')).toBe('var(--rig-liste-rouge)')
    expect(ouverte.querySelector('.rig-lm-etat')).toBeNull()
    expect(container.querySelector('.rig-tcw__panneau')).not.toBeNull()
  })

  it('en attente sans dénomination : conserve le tiret sans inventer d’initiales et affiche le motif', async () => {
    const vue = vueDeBase()
    session({ ...vue, tableau: 'EnAttente', statistiques: null, lignes: [
      { ...vue.lignes[0]!, nom: '—', direct: false, raison: 'Pièce manquante', sorteRaison: 'motif' },
    ] })
    const { container } = render(<EcranCommandesWeb />)
    await screen.findByRole('columnheader', { name: 'Motif' })
    expect(container.querySelector('.rig-lm-identite__nom')?.textContent).toBe('—')
    expect(container.querySelector('.rig-lm-avatar')).toBeNull()
    expect(container.querySelector('.rig-lm-etat span')?.getAttribute('title')).toBe('Pièce manquante')
  })

  it('les etiquettes de famille remontent leur famille (« Toutes » : vide) ; « Lancer l\'automate » remonte son geste', async () => {
    const { gestes } = session(vueDeBase())
    const { container } = render(<EcranCommandesWeb />)
    await screen.findByText('TRANSNORD SA')
    const puces = [...container.querySelectorAll('.rig-tcw__etiquettes .rig-lm-vue')]
    expect(puces.map((p) => p.textContent)).toEqual(['Toutes 2', 'État d\'endettement 1', 'Non-opposition 1'])
    expect(puces.map((p) => p.getAttribute('aria-pressed'))).toEqual(['true', 'false', 'false'])
    // Chaque famille a son illustration, muette pour un lecteur d'écran.
    const icones = puces.map((p) => p.querySelector(':scope > .rig-lm-vue__icone > svg.rig-tcw__famille-icone'))
    expect(icones.map((i) => i?.getAttribute('aria-hidden'))).toEqual(['true', 'true', 'true'])
    expect(new Set(icones.map((i) => i!.innerHTML)).size).toBe(3)
    fireEvent.click(puces[2]!)
    fireEvent.click(puces[0]!)
    fireEvent.click(screen.getByRole('button', { name: 'Lancer l\'automate' }))
    expect(gestes).toEqual([['ChoisirFamille', 'NonOpposition'], ['ChoisirFamille', ''], ['LancerAutomate', null]])
  })

  it('menu du bas : chaque famille a SA teinte, celle de son groupe, comme chaque pastille du dock de l\'accueil a celle de son domaine', async () => {
    // Demande du 18/12/2026 (« des belles icones comme l'accueil ») : au dock, chaque pastille a sa couleur ; les familles du bas etaient
    // toutes dans le violet de la vue. Les regles du menu du bas sont lues dans rig-accueil.css et jouees sur le vrai DOM (:has compris).
    const feuille = readFileSync(join(import.meta.dirname, '../../../wwwroot/rig-accueil.css'), 'utf8').replace(/\r\n/g, '\n')
    const regles = [...feuille.matchAll(/\n([^{}\n@/]*rig-tcw__etiquettes[^{}\n]*)\{([^{}]*)\}/g)]
      .map(([, selecteur, declarations]) => ({ selecteur: selecteur!.trim(), declarations: declarations! }))
    // La valeur que la derniere regle qui s'applique donne a une propriete (les regles de teinte suivent la regle generale).
    const valeur = (e: Element, propriete: string) => regles.filter((r) => e.matches(r.selecteur))
      .map((r) => new RegExp(`(?:^|[;\\s])${propriete}:\\s*([^;]+);`).exec(r.declarations)?.[1]?.trim()).filter(Boolean).at(-1)

    const familles = ['', 'EtatEndettement', 'EtatEndettementNonInscrit', 'EtatEndettementRequisition', 'Faillite', 'NonOpposition']
    session({ ...vueDeBase(), etiquettes: familles.map((famille, i) => ({ famille, libelle: famille || 'Toutes', nombre: i + 1, active: famille === 'Faillite' })) })
    const { container } = render(<EcranCommandesWeb />)
    await screen.findByText('TRANSNORD SA')
    const puces = [...container.querySelectorAll('.rig-tcw__etiquettes .rig-lm-vue')]
    expect(puces).toHaveLength(6)

    // L'encre de chaque famille : le verbe du menu de son groupe (.rig-tcw__rang-N, TraitementCommandes.RangGroupe : or de « ouvrir »
    // pour l'endettement, bleu de « trouver » pour la non-faillite, brique de « surveiller » pour la non-opposition), une nuance voisine
    // par famille d'endettement ; melangee au texte du theme, que CharteCheck mesure. « Toutes » garde le violet de la vue.
    const verbe = (p: Element) => {
      const encre = valeur(p, '--tcw-famille') ?? ''
      return /^color-mix\(in srgb, var\(--rig-verbe-([a-z]+)\) \d+%, var\(--rig-texte\)\)$/.exec(encre)?.[1] ?? encre
    }
    expect(puces.map(verbe)).toEqual(['var(--tcw-vi)', 'ouvrir', 'modifier', 'facturer', 'trouver', 'surveiller'])

    // La pastille et son nombre la lisent : aucune regle du menu ne peint plus dans le violet de la vue en dehors de « Toutes ».
    expect(regles.filter((r) => r.declarations.includes('var(--tcw-vi)')).map((r) => r.selecteur)).toEqual(['.rig-tcw__etiquettes .rig-lm-vue'])
    const pastille = (i: number) => puces[i]!.querySelector(':scope > .rig-lm-vue__icone')!
    expect(valeur(pastille(1), 'color')).toBe('var(--tcw-famille)')
    // Le fond et l'anneau de la pastille prennent la teinte VIVE du meme verbe, comme le fond des pastilles du dock.
    expect(puces.slice(1).map((p) => valeur(p, '--tcw-famille-vive')))
      .toEqual(['ouvrir', 'modifier', 'facturer', 'trouver', 'surveiller'].map((v) => `var(--rig-verbe-${v})`))
    expect(valeur(pastille(1), 'background')).toMatch(/color-mix\(in srgb, var\(--tcw-famille-vive\) \d+%, var\(--rig-surface\)\)/)
    // « Toutes » n'est aucune famille : au repos, icone a la couleur du texte dans la couronne des cinq teintes (son violet se confondait
    // avec l'or de l'endettement en theme sombre, capture du 18/12/2026).
    expect(puces[0]!.getAttribute('aria-pressed')).toBe('false')
    expect(valeur(pastille(0), 'color')).toBe('var(--rig-texte)')
    const couronne = valeur(pastille(0), 'background') ?? ''
    expect(['ouvrir', 'modifier', 'facturer', 'trouver', 'surveiller'].filter((v) => couronne.includes(`var(--rig-verbe-${v})`))).toHaveLength(5)
    // La famille choisie se remplit de SA teinte, l'icone a la couleur de la surface, comme la pastille visee du dock ; son nombre aussi.
    expect(puces[4]!.getAttribute('aria-pressed')).toBe('true')
    expect(valeur(pastille(4), 'background')).toBe('var(--tcw-famille-plein)')
    expect(valeur(puces[4]!, '--tcw-famille-plein')).toMatch(/var\(--tcw-famille\)/)
    expect(valeur(puces[0]!, '--tcw-famille-plein')).toBe('linear-gradient(150deg, var(--tcw-vi), var(--tcw-ro))')
    expect(valeur(puces[4]!.querySelector('.rig-lm-vue__compte')!, 'background')).toBe('var(--tcw-famille)')
  })

  it('un nombre de pastille qui change ROULE (6 -> 5, 0 -> 1) ; celle qui gagne une commande luit, le temps du roulement', async () => {
    vi.useFakeTimers({ shouldAdvanceTime: true })
    try {
      // Une passe de l'automate qui valide une commande a traiter : le pont relit les pastilles. Puis un filtre de famille, puis une
      // seconde passe qui met une commande a traiter en attente.
      let passes = 0
      session(vueDeBase(), (v, geste) => {
        if (geste === 'LancerAutomate' && ++passes === 1) { v.tuiles[0]!.nombre = 5; v.tuiles[2]!.nombre = 1 }
        if (geste === 'LancerAutomate' && passes === 2) { v.tuiles[0]!.nombre = 2; v.tuiles[1]!.nombre = 2 }
        if (geste === 'ChoisirFamille') { v.tuiles[0]!.nombre = 3; v.tuiles[1]!.nombre = 1; v.tuiles[2]!.nombre = 2; v.tuiles[3]!.nombre = 0 }
        return v
      })
      const { container } = render(<EcranCommandesWeb />)
      await screen.findByText('TRANSNORD SA')
      const pastille = (etat: string) => container.querySelector(`.rig-tcw__tuile--${etat}`)!
      // Au premier affichage, rien ne roule.
      expect(container.querySelector('.rig-tcw__tuile-avant')).toBeNull()
      expect(container.querySelector('.rig-tcw__tuile--roule')).toBeNull()
      fireEvent.click(screen.getByRole('button', { name: 'Lancer l\'automate' }))
      await waitFor(() => expect(pastille('ATraiter').querySelector('.rig-tcw__tuile-valeur')!.textContent).toBe('5'))
      expect(pastille('ATraiter').querySelector('.rig-tcw__tuile-avant')!.textContent).toBe('6')
      expect(pastille('ATraiter').getAttribute('aria-label')).toBe('À traiter : 5 (dont 1 rejetée(s))')
      expect(pastille('ATraiter').className).toBe('rig-tcw__tuile rig-tcw__tuile--ATraiter rig-tcw__tuile--roule')
      expect(pastille('Validee').className).toBe('rig-tcw__tuile rig-tcw__tuile--Validee rig-tcw__tuile--roule rig-tcw__tuile--hausse')
      expect(pastille('Validee').querySelector('.rig-tcw__tuile-avant')!.getAttribute('aria-hidden')).toBe('true')
      // Une pastille dont le nombre ne change pas ne roule pas.
      expect(pastille('EnAttente').className).toBe('rig-tcw__tuile rig-tcw__tuile--EnAttente')
      await vi.advanceTimersByTimeAsync(DureeRoulement)
      await waitFor(() => expect(container.querySelector('.rig-tcw__tuile-avant')).toBeNull())
      expect(pastille('Validee').className).toBe('rig-tcw__tuile rig-tcw__tuile--Validee')
      // Un filtre change le total : les nombres roulent, aucune pastille ne luit, meme celle qui monte (1 -> 2).
      fireEvent.click(container.querySelectorAll('.rig-tcw__etiquettes .rig-lm-vue')[1]!)
      await waitFor(() => expect(pastille('Validee').querySelector('.rig-tcw__tuile-valeur')!.textContent).toBe('2'))
      expect(pastille('Validee').className).toBe('rig-tcw__tuile rig-tcw__tuile--Validee rig-tcw__tuile--roule')
      expect(container.querySelector('.rig-tcw__tuile--hausse')).toBeNull()
      // Une commande change de tableau pendant que les nombres du filtre roulent encore : celle qui la gagne luit (1 -> 2), et pas
      // « Validee », montee par le filtre et dont le nombre roule toujours.
      fireEvent.click(screen.getByRole('button', { name: 'Lancer l\'automate' }))
      await waitFor(() => expect(pastille('EnAttente').querySelector('.rig-tcw__tuile-valeur')!.textContent).toBe('2'))
      expect(pastille('EnAttente').className).toBe('rig-tcw__tuile rig-tcw__tuile--EnAttente rig-tcw__tuile--roule rig-tcw__tuile--hausse')
      expect(pastille('Validee').className).toBe('rig-tcw__tuile rig-tcw__tuile--Validee rig-tcw__tuile--roule')
      expect(pastille('ATraiter').className).toBe('rig-tcw__tuile rig-tcw__tuile--ATraiter rig-tcw__tuile--roule')
    } finally {
      vi.useRealTimers()
    }
  })

  // fix-ok: cause mesuree -- passer de « État d'endettement » (2/1/2/0) a « Non-opposition » (3/0/1/1), meme total de 5, allumait
  // « À traiter » : useDeplacement prenait « total inchange » pour « une commande a change de tableau ». Ce test echouait avant la
  // correction (les criteres appliques compares d'une vue a l'autre).
  it('un filtre qui GARDE le total (deux familles de meme compte) fait rouler les nombres sans rien allumer ; une decision ensuite luit', async () => {
    vi.useFakeTimers({ shouldAdvanceTime: true })
    try {
      // Comme le pont : une famille posee change les criteres appliques (resume, cle, etiquette active) dans la meme vue que les
      // nombres ; une tuile choisie change les criteres (« famille · tableau ») sans toucher aux nombres.
      const comptes: Record<string, number[]> = { EtatEndettement: [2, 1, 2, 0], NonOpposition: [3, 0, 1, 1] }
      const resumer = (v: VueCommandesWeb) => {
        v.resumeCriteres = `${v.etiquettes.find((e) => e.active)!.libelle} · ${v.tuiles.find((t) => t.actif)!.libelle}`
        v.criteresAppliques = v.resumeCriteres
      }
      session(vueDeBase(), (v, geste, valeur) => {
        if (geste === 'ChoisirFamille') {
          comptes[String(valeur)]!.forEach((n, i) => { v.tuiles[i]!.nombre = n })
          v.etiquettes = v.etiquettes.map((e) => ({ ...e, active: e.famille === valeur }))
          v.rechercheAffinee = true
          resumer(v)
        }
        if (geste === 'ChoisirOnglet') { v.tuiles.forEach((t) => { t.actif = t.etat === valeur }); resumer(v) }
        // Une decision sous ces criteres : une commande a traiter passe en attente (meme total).
        if (geste === 'LancerAutomate') { v.tuiles[0]!.nombre -= 1; v.tuiles[1]!.nombre += 1 }
        return v
      })
      const { container } = render(<EcranCommandesWeb />)
      await screen.findByText('TRANSNORD SA')
      const pastille = (etat: string) => container.querySelector(`.rig-tcw__tuile--${etat}`)!
      const nombre = (etat: string) => pastille(etat).querySelector('.rig-tcw__tuile-valeur')!.textContent
      const famille = (rang: number) => fireEvent.click(container.querySelectorAll('.rig-tcw__etiquettes .rig-lm-vue')[rang]!)
      famille(1)
      await waitFor(() => expect(nombre('Validee')).toBe('2'))
      await vi.advanceTimersByTimeAsync(DureeRoulement)
      await waitFor(() => expect(container.querySelector('.rig-tcw__tuile--roule')).toBeNull())
      // Une autre famille, de meme total (5) : les nombres roulent, rien ne luit, ni « À traiter » (2 -> 3) ni « Manuelles » (0 -> 1).
      famille(2)
      await waitFor(() => expect(nombre('ATraiter')).toBe('3'))
      expect(pastille('ATraiter').className).toBe('rig-tcw__tuile rig-tcw__tuile--ATraiter rig-tcw__tuile--roule')
      expect(pastille('Manuelles').className).toBe('rig-tcw__tuile rig-tcw__tuile--Manuelles rig-tcw__tuile--roule')
      expect(container.querySelector('.rig-tcw__tuile--hausse')).toBeNull()
      // Une autre tuile choisie change le resume sans changer les nombres ; puis, sous ces criteres, une commande change de tableau :
      // celle qui la gagne luit (0 -> 1).
      fireEvent.click(pastille('EnAttente'))
      await waitFor(() => expect(pastille('EnAttente').getAttribute('aria-pressed')).toBe('true'))
      fireEvent.click(screen.getByRole('button', { name: 'Lancer l\'automate' }))
      await waitFor(() => expect(nombre('EnAttente')).toBe('1'))
      expect(pastille('EnAttente').className)
        .toBe('rig-tcw__tuile rig-tcw__tuile--EnAttente rig-tcw__tuile--roule rig-tcw__tuile--hausse')
    } finally {
      vi.useRealTimers()
    }
  })

  // fix-ok: cause mesuree -- le resume des criteres ecrit la periode en jour/mois (TraitementCommandes.Resumer) : chercher la meme
  // periode un an plus tot, a total egal, gardait le meme resume et allumait « Validée » (0 -> 2). Ce test echouait avant que l'ecran
  // compare les criteres appliques entiers, dates a l'annee (criteresAppliques, TraitementCommandes.Cle).
  it('la meme periode un an plus tot (meme resume, meme total) fait rouler les nombres sans rien allumer ; une decision ensuite luit', async () => {
    vi.useFakeTimers({ shouldAdvanceTime: true })
    try {
      // Comme le pont : les dates saisies restent dans la carte ; « Rechercher » les applique. Le resume ne garde que jour et mois.
      const cle = (annee: number) => `|ATraiter|${annee}-12-01|${annee}-12-31||||`
      const depart: VueCommandesWeb = {
        ...vueDeBase(), rechercheOuverte: true, rechercheAffinee: true, resumeCriteres: 'Toutes · À traiter · 01/12 → 31/12',
        criteresAppliques: cle(2026),
      }
      depart.recherche = { ...depart.recherche, du: '2026-12-01', au: '2026-12-31' }
      session(depart, (v, geste, valeur) => {
        if (geste === 'Du') v.recherche.du = String(valeur)
        if (geste === 'Au') v.recherche.au = String(valeur)
        if (geste === 'Rechercher') {
          [5, 1, 2, 1].forEach((n, i) => { v.tuiles[i]!.nombre = n })
          v.criteresAppliques = cle(Number(v.recherche.du.slice(0, 4)))
        }
        // Une decision sous ces criteres : une commande a traiter passe en attente (meme total).
        if (geste === 'LancerAutomate') { v.tuiles[0]!.nombre -= 1; v.tuiles[1]!.nombre += 1 }
        return v
      })
      const { container } = render(<EcranCommandesWeb />)
      await screen.findByText('TRANSNORD SA')
      const pastille = (etat: string) => container.querySelector(`.rig-tcw__tuile--${etat}`)!
      const nombre = (etat: string) => pastille(etat).querySelector('.rig-tcw__tuile-valeur')!.textContent
      fireEvent.change(screen.getByLabelText('Période du'), { target: { value: '2025-12-01' } })
      fireEvent.change(screen.getByLabelText('au'), { target: { value: '2025-12-31' } })
      fireEvent.click(screen.getByRole('button', { name: 'Rechercher' }))
      // Meme total (9), meme resume : les nombres roulent, rien ne luit, ni « Validée » (0 -> 2) qui monte.
      await waitFor(() => expect(nombre('Validee')).toBe('2'))
      expect(pastille('Validee').className).toBe('rig-tcw__tuile rig-tcw__tuile--Validee rig-tcw__tuile--roule')
      expect(container.querySelector('.rig-tcw__tuile--hausse')).toBeNull()
      // Sous ces criteres, une commande change de tableau : celle qui la gagne luit (1 -> 2).
      fireEvent.click(screen.getByRole('button', { name: 'Lancer l\'automate' }))
      await waitFor(() => expect(nombre('EnAttente')).toBe('2'))
      expect(pastille('EnAttente').className).toBe('rig-tcw__tuile rig-tcw__tuile--EnAttente rig-tcw__tuile--roule rig-tcw__tuile--hausse')
    } finally {
      vi.useRealTimers()
    }
  })

  it('l\'interrupteur « Automate » dit son etat, remonte la valeur voulue, et n\'existe pas sans base', async () => {
    const { gestes } = session({ ...vueDeBase(), automateAllume: false }, (v, geste, valeur) => {
      if (geste === 'BasculerAutomate') v.automateAllume = valeur as boolean
      return v
    })
    const { unmount } = render(<EcranCommandesWeb />)
    await screen.findByText('TRANSNORD SA')
    const inter = screen.getByRole('switch', { name: 'Automate : éteint' })
    expect(inter.getAttribute('aria-checked')).toBe('false')
    // A cote de « Lancer l'automate », au bout du bandeau des pastilles (maquette 6) ; son libelle court, l'etat dans son nom.
    expect(inter.closest('.rig-tcw__bandeau > .rig-tcw__automate')).not.toBeNull()
    expect(inter.textContent).toBe('Automate')
    expect(screen.getByRole('button', { name: 'Lancer l\'automate' }).textContent).toBe('Lancer')
    fireEvent.click(inter)
    const allume = await screen.findByRole('switch', { name: 'Automate : allumé' })
    expect(allume.getAttribute('aria-checked')).toBe('true')
    expect(allume.className).toContain('rig-bascule--actif')
    fireEvent.click(allume)
    await screen.findByRole('switch', { name: 'Automate : éteint' })
    expect(gestes).toEqual([['BasculerAutomate', true], ['BasculerAutomate', false]])
    unmount()
    session(vueDeBase())
    const demo = render(<EcranCommandesWeb />)
    await screen.findByText('TRANSNORD SA')
    expect(demo.container.querySelector('[role="switch"]')).toBeNull()
  })

  it('« À traiter » : les statistiques de l\'automate, puis ses raisons classees avec leur barre', async () => {
    session(vueDeBase())
    const { container } = render(<EcranCommandesWeb />)
    await screen.findByText('TRANSNORD SA')
    const stats = container.querySelector('.rig-tcw__liste > .rig-tcw__statistiques')!
    // « Ratées » compte le verdict de l'automate (son dernier passage), pas l'état du jour : une ratée qu'un agent a validée
    // depuis y reste. Le libellé dit donc ce verdict, jamais « laissées à traiter », faux pour celle-là.
    expect([...stats.querySelectorAll('.rig-lm-carte')].map((c) => [c.querySelector('.rig-lm-carte__titre')!.textContent,
                                                                     c.querySelector('.rig-lm-carte__valeur')!.textContent]))
      .toEqual([['Réussies', '3 validées par l\'automate'], ['Ratées', '2 non validées par l\'automate'], ['Taux de réussite', '60 % sur 5 passage(s)'],
                ['Pas encore passées', '1 par l\'automate']])
    const raisons = [...stats.querySelectorAll('.rig-tcw__raison')]
    expect(raisons.map((r) => [r.querySelector('.rig-lm-montant__texte')!.textContent, r.querySelector('.rig-tcw__raison-texte')!.textContent,
                               (r.querySelector('.rig-lm-montant__barre b') as HTMLElement).style.width]))
      .toEqual([['2', 'Aucun débiteur trouvé', '100%'],
                ['1', 'Aucun type d\'inscription coché', '50%']])
  })

  it('cliquer une tuile remonte son tableau, une ligne son IDENTIFIANT ; la commande s\'ouvre a cote, le tableau se resserre', async () => {
    const { gestes } = session(vueDeBase(), (v, geste) => {
      if (geste === 'Choisir') {
        v.panneau = { ...panneau(), raison: 'Aucun débiteur trouvé', consigne: 'Retenez le débiteur dans le rapprochement pour rattacher la commande.' }
        v.lignes[1]!.active = true
      }
      return v
    })
    const { container } = render(<EcranCommandesWeb />)
    fireEvent.click(await screen.findByRole('button', { name: /^Mise en attente/ }))
    fireEvent.click(screen.getByText('SCI DU PARC').closest('tr')!)
    await waitFor(() => expect(container.querySelector('.rig-tcw__scene > .rig-tcw__panneau')).not.toBeNull())
    expect(gestes).toEqual([['ChoisirOnglet', 'EnAttente'], ['Choisir', 7]])
    // L'ouverture est une bascule animee (fondu sur place, conv-2021), qui retombe d'elle-meme.
    expect(container.querySelector('.rig-tcw__scene')!.className).toBe('rig-tcw__scene rig-tcw__scene--ouverte rig-tcw__scene--bascule')
    await waitFor(() => expect(container.querySelector('.rig-tcw__scene')!.className).toBe('rig-tcw__scene rig-tcw__scene--ouverte'))
    expect(container.querySelector('.rig-tcw__panneau')!.getAttribute('aria-label')).toBe('Faillite — SCI DU PARC')
    expect(container.querySelector('tr.rig-ligne--valide')!.getAttribute('aria-current')).toBe('true')
    // Resserre (maquette 6) : une colonne, le nom, sa raison dessous, le jour a droite ; le titre de colonne reste aux lecteurs
    // d'ecran, les precisions et les marches faites a l'infobulle. Les statistiques laissent la place au detail.
    expect([...container.querySelectorAll('.rig-tcw__liste thead th')].map((t) => t.textContent)).toEqual(['Commande'])
    expect(container.querySelector('.rig-tcw__liste table')!.classList.contains('rig-lm-table--sans-titres')).toBe(true)
    const choisie = container.querySelector('.rig-lm .rig-lm-table tr[aria-current="true"]')!
    expect(choisie.querySelector('.rig-tcw__cmd-nom')?.textContent).toBe('SCI DU PARC')
    expect(choisie.querySelector('.rig-tcw__cmd-date')?.textContent).toBe('13/11')
    expect(choisie.querySelector('td')!.getAttribute('title')).toBe('SCI DU PARC · IG-12399 · 13/11 · marches faites 3/3')
    expect(container.querySelector('tr.rig-ligne--valide .rig-lm-etat')!.textContent).toBe('Rejetée : doublon')
    expect(container.querySelector('tr.rig-ligne--valide .rig-lm-etat')!.className).toBe('rig-lm-etat rig-lm-t-rouge')
    expect(container.querySelector('.rig-tcw__statistiques')).toBeNull()
    // En tete du detail : la cause de l'automate, puis la consigne de l'escalier.
    const detail = container.querySelector('.rig-tcw__panneau .rig-tcw__detail')!
    expect(detail.firstElementChild!.textContent).toBe('Aucun débiteur trouvé — Retenez le débiteur dans le rapprochement pour rattacher la commande.')
    expect(detail.firstElementChild!.querySelector('b')!.textContent).toBe('Aucun débiteur trouvé')
    expect(detail.firstElementChild!.getAttribute('role')).toBe('note')
  })

  it('une ecriture de Jarvitel (« jarvitel-ecriture ») fait relire l\'ecran par sa session (« Relire ») : les nombres changent, sans clic (lot 8)', async () => {
    // Jarvitel valide une commande a traiter, confirmee par l'agent dans sa barre : la fenetre pousse « jarvitel-ecriture » a sa page
    // (MainWindow.xaml.cs). La session relit la base pour l'onglet, les filtres et la commande ouverte de l'ecran (EcranCommandesWebBase.cs),
    // qui ne changent pas.
    const { gestes, pont } = session(vueDeBase(), (v, geste) => {
      if (geste === 'Relire') { v.tuiles[0]!.nombre = 5; v.tuiles[2]!.nombre = 1 }
      return v
    })
    const { container } = render(<EcranCommandesWeb />)
    await screen.findByText('TRANSNORD SA')
    const nombre = (etat: string) => container.querySelector(`.rig-tcw__tuile--${etat} .rig-tcw__tuile-valeur`)!.textContent
    expect([nombre('ATraiter'), nombre('Validee')]).toEqual(['6', '0'])
    pont.pousser('jarvitel-ecriture', 'commandes-web-traiter')
    await waitFor(() => expect([nombre('ATraiter'), nombre('Validee')]).toEqual(['5', '1']))
    expect(gestes).toEqual([['Relire', null]])
    // Les autres evenements de la porte (une demande qui attend l'agent, un refus) ne relisent rien : rien n'a ete ecrit.
    pont.pousser('jarvitel-demandes', [])
    await new Promise((r) => setTimeout(r, 20))
    expect(gestes).toEqual([['Relire', null]])
  })

  it('« Lancer l\'automate » : la passe en cours, le bouton le dit, et l\'ecran la relit (« SuivreAutomate ») jusqu\'a sa fin', async () => {
    vi.useFakeTimers({ shouldAdvanceTime: true })
    try {
      let relectures = 0
      const { gestes } = session({ ...vueDeBase(), automateEnCours: true, message: { texte: 'Passe en cours sur le serveur', severite: 'info' } },
        (v, geste) => {
          if (geste === 'SuivreAutomate' && ++relectures === 2) {
            v.automateEnCours = false
            v.message = { texte: 'Automate des commandes web : 2 validée(s)', severite: 'succes' }
          }
          return v
        })
      render(<EcranCommandesWeb />)
      const enCours = await screen.findByRole('button', { name: 'Passe en cours…' })
      expect(enCours.hasAttribute('disabled')).toBe(true)
      expect(enCours.getAttribute('aria-busy')).toBe('true')
      await vi.advanceTimersByTimeAsync(SuiviAutomate)
      await waitFor(() => expect(gestes).toEqual([['SuivreAutomate', null]]))
      await vi.advanceTimersByTimeAsync(SuiviAutomate)
      await screen.findByText('Automate des commandes web : 2 validée(s)')
      expect(screen.getByRole('button', { name: 'Lancer l\'automate' }).hasAttribute('disabled')).toBe(false)
      // Finie, la passe n'est plus relue.
      await vi.advanceTimersByTimeAsync(3 * SuiviAutomate)
      expect(gestes).toEqual([['SuivreAutomate', null], ['SuivreAutomate', null]])
    } finally {
      vi.useRealTimers()
    }
  })

  it('fermer une commande la fait RESSORTIR : le meme panneau reste, inerte, le temps de la bascule, puis s\'en va', async () => {
    const { gestes } = session({ ...vueDeBase(), panneau: panneau() }, (v, geste) => {
      if (geste === 'FermerPanneau') v.panneau = null
      return v
    })
    const { container } = render(<EcranCommandesWeb />)
    const scene = () => container.querySelector('.rig-tcw__scene') as HTMLElement
    await screen.findByText('1 document à éditer')
    // La duree de la bascule est posee par l'ecran : la CSS la lit dans --tcw-duree.
    expect(scene().style.getPropertyValue('--tcw-duree')).toBe(`${DureeBascule}ms`)
    await waitFor(() => expect(scene().className).toBe('rig-tcw__scene rig-tcw__scene--ouverte'))
    const ouvert = container.querySelector('.rig-tcw__scene > .rig-tcw__panneau')!
    expect(ouvert.hasAttribute('inert')).toBe(false)

    fireEvent.click(screen.getByRole('button', { name: 'Fermer' }))
    await waitFor(() => expect(scene().className).toBe('rig-tcw__scene rig-tcw__scene--bascule'))
    expect(gestes.map(([g]) => g)).toEqual(['FermerPanneau'])
    // Le MEME element (rien n'est remonte), inerte : ni clic ni focus, la session ne le connait plus.
    expect(container.querySelector('.rig-tcw__scene > .rig-tcw__panneau')).toBe(ouvert)
    expect(ouvert.hasAttribute('inert')).toBe(true)
    // Le tableau, lui, est deja celui d'une commande fermee : plus de poignee, toutes ses colonnes.
    expect(container.querySelector('.rig-tcw__poignee')).toBeNull()
    expect(container.querySelectorAll('.rig-tcw__liste thead th')).toHaveLength(6)

    await waitFor(() => expect(container.querySelector('.rig-tcw__panneau')).toBeNull())
    expect(scene().className).toBe('rig-tcw__scene')
  })

  it('commande ouverte : une poignee ENTRE la liste et le panneau regle la largeur de la liste, sans rien remonter a la session', async () => {
    const { gestes } = session({ ...vueDeBase(), panneau: panneau() })
    const { container } = render(<EcranCommandesWeb />)
    await screen.findByText('SCI DU PARC', { selector: '.rig-tcw__cmd-nom' })
    const scene = container.querySelector('.rig-tcw__scene') as HTMLElement
    expect([...scene.children].map((e) => e.className)).toEqual(['rig-tcw__liste rig-panneau', 'rig-tcw__poignee', 'rig-tcw__panneau rig-panneau'])
    // jsdom ne mesure rien : la scene fait 1200 px, la liste 300, la poignee 8.
    const mesure = (el: Element, width: number) => { el.getBoundingClientRect = () => ({ width }) as DOMRect }
    mesure(scene, 1200)
    mesure(container.querySelector('.rig-tcw__liste')!, 300)
    const poignee = screen.getByRole('separator', { name: 'Largeur de la liste des commandes' })
    mesure(poignee, 8)
    // Au repos : aucune largeur posee, la CSS garde ses 35 % (maquette 6).
    expect(scene.style.getPropertyValue('--tcw-liste')).toBe('')

    fireEvent.pointerDown(poignee, { clientX: 310, button: 0, pointerId: 1 })
    fireEvent.pointerMove(poignee, { clientX: 450 })
    fireEvent.pointerUp(poignee)
    expect(scene.style.getPropertyValue('--tcw-liste')).toBe('440px')
    // Jamais au point d'ecraser le panneau : 1200 - 8 - 420 = 772 px au plus.
    fireEvent.pointerDown(poignee, { clientX: 450, button: 0, pointerId: 1 })
    fireEvent.pointerMove(poignee, { clientX: 1500 })
    fireEvent.pointerUp(poignee)
    expect(scene.style.getPropertyValue('--tcw-liste')).toBe('772px')
    // Double-clic : la largeur d'origine revient.
    fireEvent.doubleClick(poignee)
    expect(scene.style.getPropertyValue('--tcw-liste')).toBe('')
    expect(gestes).toEqual([])
  })

  it('« Suivant », en bas a droite du detail, ouvre la commande sous celle qui est ouverte ; a la derniere, il s\'eteint', async () => {
    const ouvrir = (v: VueCommandesWeb, id: unknown) => {
      v.lignes.forEach((l) => { l.active = l.id === id })
      const l = v.lignes.find((x) => x.id === id)!
      v.panneau = { ...panneau(), id: l.id, nom: l.nom }
      return v
    }
    const { gestes } = session(ouvrir(vueDeBase(), 3), (v, geste, valeur) => geste === 'Choisir' ? ouvrir(v, valeur) : v)
    const { container } = render(<EcranCommandesWeb />)
    const suivant = await screen.findByRole<HTMLButtonElement>('button', { name: 'Suivant' })
    // Le bout droit du pied, apres les decisions : il avance sans rien decider.
    expect(container.querySelector('.rig-tcw__pied-ligne')!.lastElementChild).toBe(suivant)
    expect(suivant.disabled).toBe(false)
    expect(suivant.title).toBe('Commande suivante : SCI DU PARC')
    fireEvent.click(suivant)
    await waitFor(() => expect(container.querySelector('.rig-tcw__titre')!.textContent).toBe('SCI DU PARC'))
    expect(gestes).toEqual([['Choisir', 7]])
    const dernier = screen.getByRole<HTMLButtonElement>('button', { name: 'Suivant' })
    expect(dernier.disabled).toBe(true)
    expect(dernier.title).toBe('Dernière commande de la liste')
  })

  it('« Suivant » : une commande deja traitee, sans decision, le garde en pied ; hors de la liste filtree, il ouvre la premiere', async () => {
    const { gestes } = session({ ...vueDeBase(), panneau: { ...panneau(), certificats: null, pied: null, etapes: [],
      traitee: { rejetee: true, motif: 'doublon', reference: 'D26', envoyes: [] } } })
    const { container } = render(<EcranCommandesWeb />)
    const suivant = await screen.findByRole('button', { name: 'Suivant' })
    expect(suivant.closest('.rig-tcw__pied')).not.toBeNull()
    expect(container.querySelector('.rig-tcw__decisions')).toBeNull()
    expect(screen.getByText('Commande rejetée', { selector: '.rig-tcw__section' })).toBeTruthy()
    expect(screen.getByText('Motif du rejet : doublon')).toBeTruthy()
    expect(screen.queryByText('Ce qui a été envoyé')).toBeNull()
    fireEvent.click(suivant)
    await waitFor(() => expect(gestes).toEqual([['Choisir', 3]]))
  })

  it('la liste de gauche se replie en un rail, qui la rouvre ; elle reste repliee d\'une commande a l\'autre, sans geste de session', async () => {
    const { gestes } = session({ ...vueDeBase(), panneau: panneau() }, (v, geste, valeur) => {
      if (geste === 'Choisir') v.panneau = { ...panneau(), id: valeur as number }
      if (geste === 'FermerPanneau') v.panneau = null
      return v
    })
    const { container } = render(<EcranCommandesWeb />)
    const scene = () => container.querySelector('.rig-tcw__scene')!
    fireEvent.click(await screen.findByRole('button', { name: 'Replier la liste des commandes' }))
    expect(scene().classList.contains('rig-tcw__scene--repliee')).toBe(true)
    expect(container.querySelector('.rig-tcw__liste table')).toBeNull()
    expect(screen.queryByRole('separator')).toBeNull()
    const rail = screen.getByRole('button', { name: 'Rouvrir la liste des commandes' })
    expect(rail.textContent).toBe('Commandes2')
    expect(gestes).toEqual([])

    // « Suivant » avance, la liste reste repliee.
    fireEvent.click(screen.getByRole('button', { name: 'Suivant' }))
    await waitFor(() => expect(gestes).toEqual([['Choisir', 3]]))
    expect(screen.getByRole('button', { name: 'Rouvrir la liste des commandes' })).toBeTruthy()

    fireEvent.click(screen.getByRole('button', { name: 'Rouvrir la liste des commandes' }))
    expect(scene().classList.contains('rig-tcw__scene--repliee')).toBe(false)
    expect(container.querySelectorAll('.rig-tcw__liste tbody tr')).toHaveLength(2)
    expect(screen.getByRole('separator', { name: 'Largeur de la liste des commandes' })).toBeTruthy()

    // Repliee puis commande fermee : la liste est tout l'ecran, elle se montre entiere, sans bouton de repli.
    fireEvent.click(screen.getByRole('button', { name: 'Replier la liste des commandes' }))
    fireEvent.click(screen.getByRole('button', { name: 'Fermer' }))
    await waitFor(() => expect(container.querySelectorAll('.rig-tcw__liste thead th')).toHaveLength(6))
    expect(screen.queryByRole('button', { name: /la liste des commandes$/ })).toBeNull()
  })

  it('la croix « Fermer » reste a droite de l\'en-tete : l\'espace qui l\'y pousse n\'est retire que dans l\'en-tete de la liste', async () => {
    const style = document.createElement('style')
    style.textContent = readFileSync(join(import.meta.dirname, '../../../wwwroot/rig-accueil.css'), 'utf8')
    document.head.appendChild(style)
    try {
      session({ ...vueDeBase(), panneau: panneau() })
      const { container } = render(<EcranCommandesWeb />)
      const croix = await screen.findByRole('button', { name: 'Fermer' })
      const espace = croix.previousElementSibling!
      expect(espace.className).toBe('rig-tcw__espace')
      expect(getComputedStyle(espace).display).not.toBe('none')
      expect(getComputedStyle(espace).flexGrow).toBe('1')
      expect(getComputedStyle(container.querySelector('.rig-tcw__liste-entete > .rig-tcw__espace')!).display).toBe('none')
    } finally { style.remove() }
  })

  it('fenetre etroite : la liste ne garde que la ligne ouverte et ses voisines, et se montre entiere quand la recherche l\'a filtree', async () => {
    // jsdom n'evalue pas @container : la regle qui cache les lignes est lue dans rig-accueil.css et son selecteur joue sur le vrai
    // DOM de l'ecran. Sans la ligne ouverte (une recherche l'a retiree, commandeSuivante le prevoit), elle cachait TOUTES les lignes.
    const feuille = readFileSync(join(import.meta.dirname, '../../../wwwroot/rig-accueil.css'), 'utf8').replace(/\r\n/g, '\n')
    const etroite = feuille.slice(feuille.indexOf('@container tcw (max-width: 640px) {'))
    const regle = /\n\s*([^{}\n]*aria-current[^{}\n]*)\{\s*display:\s*none;\s*\}/.exec(etroite.slice(0, etroite.indexOf('\n}\n')))
    expect(regle, 'regle des lignes cachees en fenetre etroite').not.toBeNull()
    const cachees = (racine: Element) => [...racine.querySelectorAll(regle![1]!)].map((tr) => tr.querySelector('.rig-tcw__cmd-nom')!.textContent)

    const cinq = vueDeBase()
    cinq.lignes = ['A', 'B', 'C', 'D', 'E'].map((nom, i) => ({ ...cinq.lignes[0]!, id: 20 + i, rang: i + 1, nom }))
    cinq.lignes[2]!.active = true
    session({ ...cinq, panneau: { ...panneau(), id: 22 } })
    const ouverte = render(<EcranCommandesWeb />)
    await screen.findByText('C')
    expect(cachees(ouverte.container)).toEqual(['A', 'E'])
    ouverte.unmount()

    // Commande ouverte absente de la liste filtree : aucune ligne cachee.
    cinq.lignes[2]!.active = false
    session({ ...cinq, panneau: { ...panneau(), id: 99 } })
    const filtree = render(<EcranCommandesWeb />)
    await screen.findByText('C')
    expect(filtree.container.querySelector('.rig-tcw__scene--ouverte')).not.toBeNull()
    expect(cachees(filtree.container)).toEqual([])
  })

  it('fenetre etroite : la scene defile entre le bandeau et les familles, aucune regle ne vise l\'ecran qui porte le container', async () => {
    // Le bloc @container tcw interroge un container ANCETRE nomme tcw : .rig-tcw porte ce container et n'a aucun ancetre de ce nom, la
    // regle ne le vise donc pas (Chrome 159, mesure du 18/12/2026 : overflow-y reste hidden). « .rig-tcw { overflow-y: auto } » y etait
    // sans effet : a moins de 640 px, l'ecran restait coupe en bas et le menu
    // des familles hors d'atteinte. Chaque regle du bloc est jouee sur le vrai DOM de l'ecran, commande ouverte.
    const feuille = readFileSync(join(import.meta.dirname, '../../../wwwroot/rig-accueil.css'), 'utf8').replace(/\r\n/g, '\n')
    const debut = feuille.indexOf('@container tcw (max-width: 640px) {')
    const regles = [...feuille.slice(debut, feuille.indexOf('\n}\n', debut)).matchAll(/\n\s*([^{}\n]+)\{([^{}]*)\}/g)]
      .map(([, selecteur, declarations]) => ({ selecteur: selecteur!.trim(), declarations: declarations! }))
    expect(regles.length, 'regles du bloc de la fenetre etroite').toBeGreaterThan(5)

    session({ ...vueDeBase(), panneau: panneau() })
    const { container } = render(<EcranCommandesWeb />)
    await screen.findByRole('button', { name: 'Fermer' })
    const ecran = container.querySelector('.rig-tcw')!
    expect(regles.filter((r) => ecran.matches(r.selecteur)).map((r) => r.selecteur)).toEqual([])

    const scene = ecran.querySelector('.rig-tcw__scene')!
    const defile = regles.filter((r) => scene.matches(r.selecteur) && /overflow(-y)?:\s*(hidden\s+)?auto\b/.test(r.declarations))
    expect(defile.map((r) => r.selecteur), 'la scene est ce qui defile').toHaveLength(1)
    expect(defile[0]!.declarations).not.toMatch(/flex:\s*none/)
    // Les familles, soeur de la scene sous elle : hors de ce qui defile, elles restent en bas comme le dock de l'accueil.
    expect(scene.nextElementSibling?.className).toBe('rig-tcw__etiquettes rig-panneau')
  })

  it('la ligne de la commande ouverte reste visible dans la liste quand « Suivant » avance', async () => {
    const original = Element.prototype.scrollIntoView
    const montrees: string[] = []
    Element.prototype.scrollIntoView = function (this: Element) { montrees.push(this.querySelector('.rig-tcw__cmd-nom')!.textContent!) }
    try {
      const depart = vueDeBase()
      depart.lignes[0]!.active = true
      session({ ...depart, panneau: { ...panneau(), id: 3 } }, (v, geste) => {
        if (geste === 'Choisir') { v.lignes[0]!.active = false; v.lignes[1]!.active = true; v.panneau = panneau() }
        return v
      })
      render(<EcranCommandesWeb />)
      fireEvent.click(await screen.findByRole('button', { name: 'Suivant' }))
      await waitFor(() => expect(montrees).toEqual(['TRANSNORD SA', 'SCI DU PARC']))
    } finally {
      Element.prototype.scrollIntoView = original
    }
  })

  it('sans commande ouverte, pas de poignee : la liste occupe toute la largeur', async () => {
    session(vueDeBase())
    const { container } = render(<EcranCommandesWeb />)
    await screen.findByText('TRANSNORD SA')
    expect(container.querySelector('.rig-tcw__poignee')).toBeNull()
    expect(screen.queryByRole('separator')).toBeNull()
  })

  it('une tuile sans commande : la liste le dit', async () => {
    session({ ...vueDeBase(), lignes: [] })
    const { container } = render(<EcranCommandesWeb />)
    expect((await screen.findByText('Aucune commande ne correspond aux critères.')).className).toBe('rig-tcw__vide')
    expect(container.querySelector('table')).toBeNull()
  })

  it('la barre filtre a chaque frappe et montre le texte de la session ; Ctrl K y pose le curseur', async () => {
    const { gestes } = session({ ...vueDeBase(), rapide: 'tra' })
    const { container } = render(<EcranCommandesWeb />)
    const champ = await screen.findByPlaceholderText('Rechercher une commande, un SIREN, un n° IG-…') as HTMLInputElement
    expect(container.querySelectorAll('.rig-lm-tete')).toHaveLength(1)
    expect(champ.value).toBe('tra')
    expect(champ.title).toMatch(/^Tapez ce que vous avez/)

    fireEvent.input(champ, { target: { value: 'parc' } })
    expect(gestes).toEqual([['FiltrerRapide', 'parc']])

    expect(document.activeElement).not.toBe(champ)
    fireEvent.keyDown(window, { key: 'k', ctrlKey: true })
    expect(document.activeElement).toBe(champ)
    // Une autre touche avec Ctrl ne prend pas le curseur.
    champ.blur()
    fireEvent.keyDown(window, { key: 'j', ctrlKey: true })
    expect(document.activeElement).not.toBe(champ)
  })

  it('la famille choisie et les criteres sont des jetons de la barre ; un clic les retire, une famille s\'ecrit', async () => {
    const base = vueDeBase()
    const { gestes } = session({ ...base, recherche: { ...base.recherche, siren: '412' },
                                 etiquettes: base.etiquettes.map((e, i) => ({ ...e, active: i === 1 })) })
    const { container } = render(<EcranCommandesWeb />)
    const champ = await screen.findByPlaceholderText('Rechercher une commande, un SIREN, un n° IG-…') as HTMLInputElement
    expect([...container.querySelectorAll('.rig-lm-jeton')].map((j) => j.textContent)).toEqual(['SIREN : 412', base.etiquettes[1]!.libelle])
    for (const j of container.querySelectorAll('.rig-lm-jeton')) fireEvent.click(j)
    const autre = base.etiquettes[2]!
    fireEvent.input(champ, { target: { value: autre.libelle.slice(0, -1) } })
    fireEvent.keyDown(champ, { key: 'Tab' })
    expect(gestes).toEqual([
      ['Texte', { champ: 'SirenCherche', valeur: '' }], ['Rechercher', null], ['ChoisirFamille', ''],
      ['FiltrerRapide', autre.libelle.slice(0, -1)], ['FiltrerRapide', ''], ['ChoisirFamille', autre.famille],
    ])
  })

  it('commande validee lue en base sans pièce : dossier et demande sans annonce d’envoi (lot 7)', async () => {
    // Le pont rend « rattachement » pour une commande validee en base (Pont/EcranCommandesWebBase.cs, RattachementDe) ; sans lui, la
    // commande validee ne dirait pas a quel dossier elle a ete rattachee. Jumeau : une commande traitee sans rattachement, aucune ligne.
    const rattachement = 'Rattachée au dossier 2019B27001 · demande n° D2633200001'
    const validee = (r?: string) => ({ ...vueDeBase(), panneau: { ...panneau(), etat: { icone: 'check', libelle: 'Validée' }, certificats: null,
      pied: null, etapes: [], traitee: { rejetee: false, motif: '', reference: 'IG-12399', envoyes: [], fileEditions: true, rattachement: r ?? null } } })
    session(validee(rattachement))
    const { unmount } = render(<EcranCommandesWeb />)
    expect((await screen.findByText(rattachement)).className).toBe('rig-tcw__ligne-statut')
    expect(screen.getByText('Documents de la commande', { selector: '.rig-tcw__section' })).toBeTruthy()
    expect(screen.queryByText('Ce qui a été envoyé')).toBeNull()
    expect(screen.getByText('Aucun document n\'a été édité pour cette demande.')).toBeTruthy()
    unmount()
    retirerFauxPont()
    session(validee())
    render(<EcranCommandesWeb />)
    expect(await screen.findByText('Aucun document n\'a été édité pour cette demande.')).toBeTruthy()
    expect(screen.queryByText(/Rattachée au dossier/)).toBeNull()
  })

  // fix-ok: pas un correctif a l'aveugle -- lot 19 (plan-f4fb097f), tests ecrits en plusieurs passes ; cause mesuree : capture
  // lot19\04-dev-non-faillite-VCNGT-relue-validee-documents-dans-la-file.png, l'en-tete « Origine de la règle » ne disait pas l'etat
  // d'un document de la file des editions.
  it('commande validee lue en base : ses documents sont ceux de la file des editions, pas « envoyés » (lot 19)', async () => {
    // Le pont rend fileEditions et les editions posees pour la demande de la validation (Pont/EcranCommandesWebBase.cs, Envoye) ;
    // sans fileEditions, l'ecran dirait « envoyé(s) » des documents qui attendent encore le service d'edition de RIG v2.
    const envoyes = [
      { document: 'lettre d\'envoi REQUI', bac: 'Normal', exemplaires: '1', origine: 'file des éditions · en attente du service d\'édition' },
      { document: 'Editer un état d\'inscriptions - nouvelle génération', bac: 'Sécurisé', exemplaires: '2',
        origine: 'file des éditions · en attente du service d\'édition' },
    ]
    const validee = (fileEditions: boolean) => ({ ...vueDeBase(), panneau: { ...panneau(), etat: { icone: 'check', libelle: 'Validée' },
      certificats: null, pied: null, etapes: [],
      traitee: { rejetee: false, motif: '', reference: 'D2633200014', envoyes, rattachement: null, fileEditions } } })
    session(validee(true))
    const { unmount } = render(<EcranCommandesWeb />)
    expect((await screen.findByText(/Demande n° D2633200014 · 2 document\(s\)/)).textContent).toBe('Demande n° D2633200014 · 2 document(s) dans la file des éditions')
    expect(screen.getByText('File des éditions', { selector: '.rig-tcw__section' })).toBeTruthy()
    expect(screen.queryByText('Ce qui a été envoyé')).toBeNull()
    expect(screen.getByText('Editer un état d\'inscriptions - nouvelle génération')).toBeTruthy()
    expect(screen.getByText('État dans la file')).toBeTruthy()
    expect(screen.queryByText('Origine de la règle')).toBeNull()
    expect(screen.queryByText('Aucun document n\'a été édité pour cette demande.')).toBeNull()
    unmount()
    retirerFauxPont()
    session(validee(false))
    render(<EcranCommandesWeb />)
    expect((await screen.findByText(/Demande n° D2633200014 · 2 document\(s\)/)).textContent).toBe('Demande n° D2633200014 · 2 document(s) envoyé(s)')
    expect(screen.getByText('Ce qui a été envoyé', { selector: '.rig-tcw__section' })).toBeTruthy()
    expect(screen.getByText('Origine de la règle')).toBeTruthy()
  })

  it('commande validee : l\'etat de la file dit en entier, au survol, ce qu\'une ligne coupee cache (lot 2 du plan parite)', async () => {
    // Une ligne de grille tient sur UNE ligne (rig-accueil.css, .rig-table tbody td, decision du 17/09/2026) : l'imprimante, le mail
    // et la mention « AUTRES INSCRIPTIONS » de l'etat (Pont/EcranCommandesWebBase.cs, Envoye) depassent et sont coupes. Le texte entier
    // est l'info-bulle de sa cellule. Jumeau : la cellule courte la porte aussi, identique a son texte.
    const long = 'file des éditions · en attente du service d\'édition · imprimante Grenoble Procedures2'
      + ' · avec la mention « il existe des inscriptions sur d\'autres adresses. »'
    const court = 'file des éditions · en attente du service d\'édition'
    session({ ...vueDeBase(), panneau: { ...panneau(), etat: { icone: 'check', libelle: 'Validée' }, certificats: null, pied: null, etapes: [],
      traitee: { rejetee: false, motif: '', reference: 'D2633700010', rattachement: null, fileEditions: true, envoyes: [
        { document: 'lettre d\'envoi REQUI', bac: 'Normal', exemplaires: '1', origine: court },
        { document: 'Editer un état d\'inscriptions - nouvelle génération', bac: 'Sécurisé', exemplaires: '1', origine: long }] } } })
    render(<EcranCommandesWeb />)
    expect((await screen.findByText(long)).getAttribute('title')).toBe(long)
    expect(screen.getByText(court).getAttribute('title')).toBe(court)
  })

  it('le tableau : « Tout cocher », cocher n\'ouvre pas la commande, la barre copie et exporte les cochées ; compact, aucune case', async () => {
    const { gestes } = session(vueDeBase())
    const { container } = render(<EcranCommandesWeb />)
    await screen.findByText('TRANSNORD SA')
    const { copier, telecharger } = espionnerCopieExport()
    const surlignees = () => [...container.querySelectorAll('.rig-tcw__tableau tbody tr.rig-lm-cochee')]
    const caseParc = screen.getByRole('checkbox', { name: 'Cocher la commande IG-12399' })
    fireEvent.click(caseParc)
    expect(surlignees()).toEqual([caseParc.closest('tr')])
    expect(gestes.filter(([g]) => g === 'Choisir')).toEqual([])
    expect(screen.getByRole('checkbox', { name: 'Tout cocher' }).getAttribute('aria-checked')).toBe('mixed')
    fireEvent.click(screen.getByRole('checkbox', { name: 'Tout cocher' }))
    expect(surlignees()).toHaveLength(2)
    expect(screen.getByRole('toolbar', { name: 'Actions sur la sélection' }).textContent).toContain('2sélectionnées')
    fireEvent.click(screen.getByRole('button', { name: 'Copier' }))
    await vi.waitFor(() => expect(copier).toHaveBeenCalledWith(
      'Reçue le\tRéférence\tDébiteur\tFamille\tRaison\r\n12/11/2026\tIG-12345\tTRANSNORD SA\tÉtat d\'endettement\tAucun débiteur trouvé\r\n'
      + '13/11/2026\tIG-12399\tSCI DU PARC\tNon-opposition\tRejetée : doublon'))
    fireEvent.click(screen.getByRole('button', { name: 'Exporter' }))
    expect(telecharger).toHaveBeenCalledTimes(1)
    fireEvent.click(screen.getByRole('button', { name: 'Vider la sélection' }))
    expect(surlignees()).toHaveLength(0)
    expect(screen.queryByRole('toolbar', { name: 'Actions sur la sélection' })).toBeNull()
    expect(container.querySelectorAll('.rig-tcw__liste .rig-lm-case--cochee')).toHaveLength(0)
  })

  it('types et sous-types : le filtre local ne resserre que les cases montrées ; « Tout » coche les sous-types visibles par leur geste', async () => {
    const items = ['Déclaration de créance', 'Nantissement du fonds', 'Privilège du Trésor', 'Crédit-bail']
      .map((libelle, i) => ({ regroupement: false, code: String.fromCharCode(65 + i), libelle, enfant: false, coche: false }))
    const { gestes } = session({ ...vueDeBase(), panneau: { ...panneau(), certificats: null, choixDeplie: true,
      types: { dateTravail: '28/11/2026', toutCoche: false, quantite: 1, nonReconnus: null,
               items: [{ regroupement: true, code: 'G', libelle: 'Groupe', enfant: false, coche: false }, ...items] } } })
    const { unmount } = render(<EcranCommandesWeb />)
    fireEvent.change(await screen.findByRole('textbox', { name: 'Filtrer types d\'inscription' }), { target: { value: 'nanti' } })
    expect(screen.getByText('Nantissement du fonds')).toBeTruthy()
    expect(screen.queryByText('Déclaration de créance')).toBeNull()
    expect(screen.queryByText('G — Groupe')).toBeNull()
    // Le « Tout cocher » du pont reste, et le filtre n'a remonté aucun geste.
    expect(screen.getByText('Tout cocher')).toBeTruthy()
    expect(gestes).toEqual([])
    unmount()
    retirerFauxPont()

    const sousTypes = ['CNO-RC — Réduction de capital', 'CNO-TUP — Transmission universelle', 'CNO-FS — Fusion', 'CNO-IP — Injonction de payer']
      .map((libelle, i) => ({ valeur: `V${i}`, libelle, inerte: i === 3, coche: i === 0 }))
    const deux = session({ ...vueDeBase(), panneau: { ...panneau(), type: 'Non-opposition', certificats: null, choixDeplie: true,
      nonOpposition: { sousTypes, quantite: 1, quantiteActive: true, certificatDOpposition: false, controle: null, sansControle: 'Aucun type coché.',
                       produit: '', typeProbable: null } } })
    render(<EcranCommandesWeb />)
    fireEvent.change(await screen.findByRole('textbox', { name: 'Filtrer sous-types' }), { target: { value: 'cno-' } })
    fireEvent.click(screen.getByRole('button', { name: 'Tout cocher (sous-types)' }))
    // Les deux visibles non cochés et sélectionnables ; CNO-RC l'était déjà, CNO-IP est inerte.
    await waitFor(() => expect(deux.gestes).toEqual([['SousType', { valeur: 'V1', coche: true }], ['SousType', { valeur: 'V2', coche: true }]]))
    fireEvent.change(screen.getByRole('textbox', { name: 'Filtrer sous-types' }), { target: { value: 'fusion' } })
    expect(screen.queryByText('CNO-TUP — Transmission universelle')).toBeNull()
    expect(screen.getByText('CNO-FS — Fusion')).toBeTruthy()
  })

  it('types d\'inscription : les types recus sans case sont dits sous les cases (lot 19)', async () => {
    // Inscriptions_NonReconnus de NeoRIG : un type du flux sans case (ANAEM) ne disparait pas de la commande. Jumeau : sans, rien.
    const types = (nonReconnus: string | null) => ({ ...vueDeBase(), panneau: { ...panneau(), certificats: null, choixDeplie: true,
      types: { dateTravail: '28/11/2026', toutCoche: true, quantite: 1, nonReconnus,
               items: [{ regroupement: false, code: 'D', libelle: 'Déclaration de créance', enfant: false, coche: true }] } } })
    session(types('Types reçus sans case correspondante : Privilège de l\'ANAEM'))
    const { unmount } = render(<EcranCommandesWeb />)
    expect(await screen.findByText('Types reçus sans case correspondante : Privilège de l\'ANAEM')).toBeTruthy()
    unmount()
    retirerFauxPont()
    session(types(null))
    render(<EcranCommandesWeb />)
    await screen.findByText('Déclaration de créance')
    expect(screen.queryByText(/Types reçus sans case/)).toBeNull()
  })

  it('non-opposition : sans controle, le cadre « Controle de delivrance » dit la raison du pont (en base, type pourtant coche)', async () => {
    // Lot 20 : il disait toujours « Cochez un type de certificat », meme un type coche, quand le pont (en base) ne joue pas le controle.
    const raison = 'Contrôle de délivrance non joué : il cherche l\'entreprise du SIREN de la commande.'
    session({ ...vueDeBase(), panneau: { ...panneau(), type: 'Non-opposition', certificats: null,
      nonOpposition: { sousTypes: [{ valeur: 'ReductionCapital', libelle: 'CNO-RC — Réduction de capital', inerte: false, coche: true }],
                       quantite: 1, quantiteActive: true, certificatDOpposition: false, controle: null, sansControle: raison,
                       produit: 'CNO-RC', typeProbable: 'ReductionCapital' },
      etapes: [
        { nom: 'Dossier concerné', faite: false, resume: '', manque: 'Sélectionnez le dossier concerné pour rattacher le certificat.' },
        { nom: 'Type de certificat de non-opposition', faite: false, resume: '', manque: raison },
        { nom: 'Édition', faite: true, resume: '2 document(s)', manque: null },
      ] } })
    render(<EcranCommandesWeb />)
    expect((await screen.findByText(raison)).className).toBe('rig-tcw__ligne-statut rig-tcw__ligne-statut--attente')
    expect(screen.queryByText('Cochez un type de certificat pour lancer le contrôle de délivrance.')).toBeNull()
  })

  it('decisions en pied dans l\'ordre de la maquette ; Valider bloque porte son motif et compte les marches', async () => {
    session({ ...vueDeBase(), panneau: panneau() })
    const { container } = render(<EcranCommandesWeb />)
    await screen.findByText('1 document à éditer')
    const decisions = [...container.querySelectorAll('.rig-tcw__decisions button')]
    expect(decisions.map((b) => b.firstChild!.textContent)).toEqual(['Rejeter…', 'Mettre en attente…', 'Valider'])
    const valider = decisions[2] as HTMLButtonElement
    expect(valider.disabled).toBe(true)
    expect(valider.getAttribute('title')).toBe('Retenez un dossier avant de valider.')
    expect(valider.querySelector('.rig-tcw__valider-compte')!.textContent).toBe('2 / 3')
    expect(container.querySelector('.rig-tcw__blocage')!.textContent).toBe('Retenez un dossier avant de valider.')
    // Les marches sont en haut du panneau (maquette 6) : plus de bout de trait dans le pied, les decisions puis « Suivant ».
    expect([...container.querySelector('.rig-tcw__pied-ligne')!.children].map((e) => e.className))
      .toEqual(['rig-tcw__decisions', 'rig-bouton rig-tcw__bouton rig-tcw__suivant'])
  })

  it('escalier : trois marches EN LIGNE sous le titre, voyant par marche, la premiere a faire en cours ; leur contenu dessous ; le choix fait se replie, « Modifier » le rouvre', async () => {
    const { gestes } = session({ ...vueDeBase(), panneau: panneau() }, (v, geste) => {
      if (geste === 'Basculer') v.panneau!.choixDeplie = !v.panneau!.choixDeplie
      return v
    })
    const { container } = render(<EcranCommandesWeb />)
    await screen.findByText('1 document à éditer')
    const marches = [...container.querySelectorAll('.rig-tcw__escalier > .rig-tcw__marche')]
    expect(marches.map((m) => m.className)).toEqual([
      'rig-tcw__marche rig-tcw__marche--a-faire', 'rig-tcw__marche rig-tcw__marche--faite', 'rig-tcw__marche rig-tcw__marche--faite',
    ])
    // Les marches en ligne : dans la tete du panneau, juste sous le titre (maquette 6), numerotees, leur nom a cote.
    const enLigne = container.querySelector('.rig-tcw__panneau-haut > .rig-tcw__titre + .rig-tcw__marches')!
    const pas = [...enLigne.querySelectorAll(':scope > li')]
    expect(pas.map((l) => l.className)).toEqual(['rig-tcw__pas rig-tcw__pas--en-cours', 'rig-tcw__pas rig-tcw__pas--fait', 'rig-tcw__pas rig-tcw__pas--fait'])
    expect(pas.map((l) => l.querySelector('.rig-tcw__pas-nom')!.textContent)).toEqual(['Dossier concerné', 'Certificats', 'Édition'])
    const voyants = pas.map((l) => l.querySelector(':scope > .rig-tcw__voyant')!)
    expect(voyants.map((v) => v.textContent)).toEqual(['1', '2', '3'])
    expect(voyants.map((v) => v.getAttribute('aria-label'))).toEqual(['Dossier concerné : à faire', 'Certificats : fait', 'Édition : fait'])
    expect(voyants[0]!.getAttribute('title')).toBe('Retenez un dossier avant de valider.')
    // Le voyant n'est plus dans la marche du detail.
    expect(container.querySelector('.rig-tcw__escalier .rig-tcw__voyant')).toBeNull()
    // L'edition est la troisieme marche (elle n'est plus dans le pied).
    expect(marches[2]!.querySelector('details.rig-tcw__edition > summary')!.textContent).toBe('1 document à éditer')
    expect(container.querySelector('.rig-tcw__pied .rig-tcw__edition')).toBeNull()

    // Le choix fait : une ligne (nom, resume), la zone des certificats n'est pas montree.
    const ligne = marches[1]!.querySelector('.rig-tcw__marche-ligne')!
    expect(ligne.querySelector('.rig-tcw__section')!.textContent).toBe('Certificats')
    expect(ligne.querySelector('.rig-tcw__marche-resume')!.textContent).toBe('Certificat de non-faillite × 1')
    expect(screen.queryByText('Travail 18/11/2026')).toBeNull()
    fireEvent.click(screen.getByText('Modifier'))
    await screen.findByText('Travail 18/11/2026')
    expect(container.querySelector('.rig-tcw__marche-ligne')).toBeNull()
    fireEvent.click(screen.getByText('Replier'))
    await waitFor(() => expect(container.querySelector('.rig-tcw__marche-ligne')).not.toBeNull())
    expect(gestes).toEqual([['Basculer', 'ChoixDeplie'], ['Basculer', 'ChoixDeplie']])
  })

  it("marche « Édition » : le panneau Éditions de la vue du dossier, sa liste des documents, ses gestes sous « Edition » (conv-2445)", async () => {
    // Demande du 10/12/2026 : « faut pas que ça reprenne NéoRIG [...] on a un bloc édition dans la vue d'un dossier ». La marche montre
    // EditionsDossier (plan/Editions.tsx) monte `integre` : ni poignee ni « Envoyer » (Valider envoie), aucun libelle de la zone NéoRIG.
    const ligne = (nomDocument: string, envoiParMail: boolean): LigneEdition => ({
      destinataire: 'CABINET MARTIN', nomDocument, agrafage: false, coffreFort: false, tribunalDigital: false, envoiParMail,
      exemplaires: 1, imprimer: true, imprimante: 'IMP_A', fileImprimante: '', affAvantImpression: false, rectoVerso: false,
      fileDifferee: '', impressionSupplementaire: false, niveau: 0, estGroupe: false,
      detail: { designation: 'CABINET MARTIN', attentionDe: '', adressePostale: 'CABINET MARTIN\n12 RUE DES LILAS', typePapier: '', telephone: '', siren: '',
                natureCoffreFort: '', coffreFort: '', natureTribunalDigital: '', tribunalDigital: '', erreurTribunalDigital: '',
                courriel: 'cabinet@exemple.fr', conserverPjOrigine: false, observation: '' },
      nouvelle: false, retiree: false, nonSupprimable: "Ce document vient du choix de la commande : il se retire à l'étape précédente.",
    })
    const p = panneau()
    p.pied = { ...p.pied!, edition: {
      editions: [ligne('Certificat de non-faillite', true), ligne("Lettre d'accompagnement", false)], replie: false,
      pieces: [{ commande: p.id, maquette: 'ACNF_1_IMP', corrigee: false }, null],
      figees: [0, 1].flatMap((l) => [{ ligne: l, canal: 'cof', cibleSeule: false, motif: "Une commande web n'envoie pas au coffre-fort." },
                                     { ligne: l, canal: 'trib', cibleSeule: false, motif: "Une commande web n'envoie pas au tribunal digital." }]),
      vide: 'Aucun document à éditer pour cette commande.', avis: 'Édition : 2 document(s), dont 1 par mail — imprimante : IMP_A',
      suggestions: { imp: ['IMP_A', 'IMP_B'], cof: [], mel: ['cabinet@exemple.fr'], trib: [], catalogue: { imp: [], cof: [] } },
    } }
    const { gestes } = session({ ...vueDeBase(), panneau: p })
    const { container } = render(<EcranCommandesWeb />)
    const editions = await screen.findByRole('region', { name: 'Éditions' })
    const destinataire = screen.getByRole('button', { name: 'Coordonnées du destinataire' })
    fireEvent.focus(destinataire)
    expect(screen.getByRole('tooltip').textContent).toContain('CABINET MARTIN\n12 RUE DES LILAS')
    fireEvent.blur(destinataire)
    expect(gestes).toEqual([])
    // Dans la troisieme marche, a la place du tableau des documents.
    const marches = [...container.querySelectorAll('.rig-tcw__escalier > .rig-tcw__marche')]
    expect(marches[2]!.contains(editions)).toBe(true)
    expect(marches[2]!.querySelector('details.rig-tcw__edition')).toBeNull()
    expect(editions.className).toBe('rig-vged__editions rig-vged__editions--integre')
    // Les documents dans la liste ; le tableau montre le premier, sous l'en-tete des canaux (plan-b3a40c25 lot 1).
    expect([...editions.querySelectorAll('.rig-editions__document-nom')].map((d) => d.textContent))
      .toEqual(['Certificat de non-faillite', "Lettre d'accompagnement"])
    expect(within(editions).getAllByRole('row')).toHaveLength(2)
    expect(within(editions).getByRole('status').textContent).toBe('Édition : 2 document(s), dont 1 par mail — imprimante : IMP_A')
    // Ni poignee, ni Envoyer, ni rien de la zone NéoRIG.
    expect(editions.querySelector('.rig-editions__poignee')).toBeNull()
    expect(within(editions).queryByRole('button', { name: 'Envoyer' })).toBeNull()
    for (const neorig of ['Appliquer à tous', 'Garder par défaut', 'Modèle du mail', 'Adresse par défaut', '— courrier seul —'])
      expect(container.textContent).not.toContain(neorig)
    // Le Coffre-fort et le Tribunal digital, figes et sans adresse, sont replies ; pas de Simple · LR · LRAR, que cet ecran ignore
    // (Pont/EcranCommandesWebEditions.cs, case "imp") ; le Courriel de la premiere ligne s'eteint par le geste « Edition ».
    expect(within(editions).queryAllByRole('switch', { name: 'Coffre-fort pour CABINET MARTIN' })).toEqual([])
    expect([...editions.querySelectorAll('.rig-editions__repli')].map((r) => r.getAttribute('aria-label'))).toEqual(['Coffre-fort', 'Tribunal digital'])
    expect(within(editions).getAllByRole('radiogroup').map((g) => g.getAttribute('aria-label'))).toEqual(['Ranger les éditions par'])
    const courriel = within(editions).getAllByRole('switch', { name: 'Courriel pour CABINET MARTIN' })
    expect(courriel.map((c) => c.getAttribute('aria-checked'))).toEqual(['true'])
    fireEvent.click(courriel[0]!)
    fireEvent.click(within(editions).getByRole('button', { name: 'Voir' }))
    fireEvent.click(within(editions).getByTitle('Replier les éditions'))
    await waitFor(() => expect(gestes).toHaveLength(3))
    expect(gestes).toEqual([
      ['Edition', { nom: 'editionModifier', valeur: { ligne: 0, canal: 'mel', coche: false } }],
      ['Edition', { nom: 'editionVoir', valeur: { commande: p.id, maquette: 'ACNF_1_IMP' } }],
      ['Edition', { nom: 'editionsReplier' }],
    ])
  })

  it('isole le rendu et contrôle la correction sur la pièce ouverte sans lancer Valider', async () => {
    const p = panneau()
    const cle = { commande: p.id, maquette: 'ACNF_1_IMP' }
    p.pied = { ...p.pied!, edition: {
      editions: [], replie: false, figees: [], vide: '', avis: null,
      suggestions: { imp: [], cof: [], mel: [], trib: [], catalogue: { imp: [], cof: [] } },
      apercu: { ...cle, titre: 'Certificat', controle: false,
        vue: { refus: null, version: 'v1', html: '<p>12 RUE DES LILAS</p>', textes: ['Initial'] } },
    } }
    const { gestes } = session({ ...vueDeBase(), panneau: p })
    render(<EcranCommandesWeb />)
    const cadre = await screen.findByTitle('Certificat')
    expect(cadre.getAttribute('sandbox')).toBe('')
    expect(cadre.getAttribute('srcdoc')).toContain('12 RUE DES LILAS')
    fireEvent.click(screen.getByRole('button', { name: 'Éditer' }))
    fireEvent.change(screen.getByLabelText('Texte 1'), { target: { value: '<svg>Texte' } })
    fireEvent.click(screen.getByRole('button', { name: 'Contrôler le résultat' }))
    await waitFor(() => expect(gestes).toEqual([
      ['Edition', { nom: 'editionControler', valeur: { ...cle, version: 'v1', textes: ['<svg>Texte'] } }],
    ]))
  })

  it('escalier : la marche du choix a faire montre sa zone ouverte, sans « Replier »', async () => {
    const p = panneau()
    p.etapes[1] = { nom: 'Certificats', faite: false, resume: '', manque: 'Aucun certificat n\'est délivrable : la commande doit être rejetée.' }
    session({ ...vueDeBase(), panneau: p })
    const { container } = render(<EcranCommandesWeb />)
    await screen.findByText('Travail 18/11/2026')
    expect(container.querySelector('.rig-tcw__marche-ligne')).toBeNull()
    expect(screen.queryByText('Replier')).toBeNull()
  })

  it('escalier : Valider ouvert — les trois marches passent au vert, aucune en cours, le compte disparait', async () => {
    const p = panneau()
    p.pied = { ...p.pied!, blocage: null, avancement: '' }
    p.etapes = p.etapes.map((e) => ({ ...e, faite: true, manque: null }))
    session({ ...vueDeBase(), panneau: p })
    const { container } = render(<EcranCommandesWeb />)
    await screen.findByText('1 document à éditer')
    const valider = container.querySelector('.rig-tcw__valider') as HTMLButtonElement
    expect(valider.disabled).toBe(false)
    expect(valider.querySelector('.rig-tcw__valider-compte')!.textContent).toBe('')
    expect([...container.querySelectorAll('.rig-tcw__marches > li')].map((l) => l.className))
      .toEqual(['rig-tcw__pas rig-tcw__pas--fait', 'rig-tcw__pas rig-tcw__pas--fait', 'rig-tcw__pas rig-tcw__pas--fait'])
    expect(container.querySelector('.rig-tcw__blocage')).toBeNull()
  })

  it('« Rejeter… » ouvre la bande ; le motif remonte a chaque frappe ; Confirmer suit le refus de la session', async () => {
    const { gestes } = session({ ...vueDeBase(), panneau: panneau() }, (v, geste, valeur) => {
      const pied = v.panneau!.pied!
      if (geste === 'OuvrirBande') pied.bande = { rejet: true, motifSaisi: '', confirmerRefuse: true, longueurMax: 250 }
      if (geste === 'Texte') pied.bande = { ...pied.bande!, motifSaisi: (valeur as { valeur: string }).valeur, confirmerRefuse: false }
      return v
    })
    render(<EcranCommandesWeb />)
    fireEvent.click(await screen.findByText('Rejeter…'))
    const motif = await screen.findByPlaceholderText('Saisir le motif…') as HTMLInputElement
    expect(motif.maxLength).toBe(250)
    const confirmer = screen.getByText('Confirmer le rejet') as HTMLButtonElement
    expect(confirmer.disabled).toBe(true)
    expect(confirmer.getAttribute('title')).toBe('Obligatoire pour un rejet')

    fireEvent.input(motif, { target: { value: 'Siren inconnu' } })
    await waitFor(() => expect((screen.getByText('Confirmer le rejet') as HTMLButtonElement).disabled).toBe(false))
    fireEvent.click(screen.getByText('Confirmer le rejet'))
    expect(gestes).toEqual([
      ['OuvrirBande', 'Rejeter'],
      ['Texte', { champ: 'MotifSaisi', valeur: 'Siren inconnu' }],
      ['Decider', 'Rejeter'],
    ])
  })

  it('la recherche s\'ouvre derriere la pastille ; une saisie remonte, Entree lance la recherche', async () => {
    const { gestes } = session(vueDeBase(), (v, geste) => {
      if (geste === 'Basculer') v.rechercheOuverte = !v.rechercheOuverte
      return v
    })
    const { container } = render(<EcranCommandesWeb />)
    await screen.findByText('TRANSNORD SA')
    const pastille = container.querySelector('.rig-lm-criteres')!
    expect(pastille.getAttribute('aria-expanded')).toBe('false')
    expect(pastille.getAttribute('title')).toBe('Tous les types')
    fireEvent.click(pastille)
    const siren = await screen.findByPlaceholderText('123456789')
    expect(pastille.getAttribute('aria-expanded')).toBe('true')
    expect(screen.getByText('18/11/2026').className).toBe('rig-tcw__date-valeur')

    fireEvent.input(siren, { target: { value: '412' } })
    fireEvent.change(container.querySelector('.rig-tcw__criteres select')!, { target: { value: 'Faillite' } })
    fireEvent.keyDown(siren, { key: 'Enter' })
    expect(gestes).toEqual([
      ['Basculer', 'RechercheOuverte'],
      ['Texte', { champ: 'SirenCherche', valeur: '412' }],
      ['Famille', 'Faillite'],
      ['Rechercher', null],
    ])
  })

  // LE FACE-A-FACE (commandesWeb/FaceAFace.tsx, demande du 17/12/2026) : ses lignes, ses fils et son champ sont joues par
  // commandesWeb/FaceAFace.test.tsx ; ici, sa place dans l'escalier, et les gestes qui partent a la session.
  it('rapprochement : pourquoi l\'automate n\'a pas valide, le face-a-face, et la recherche par criteres derriere un lien', async () => {
    const rapprochement: RapprochementCw = {
      debiteur: true, faillite: false, aRetenue: false, deplie: false, traitee: false, retenue: null,
      rechSiren: '402118447', rechRaison: 'AMIENS BILLARDS', tousDebiteurs: false, tousEtablissements: false,
      message: 'Aucun dossier RCS ni non-inscrit ne correspond.', resumeRapprochement: '', commandeSiren: '402 118 447', commandeRaison: 'AMIENS BILLARDS',
      commandeGestion: '—', rechercheOuverte: false, entites: [], face: null, propositions: [], texteDossier: '',
      pourquoi: 'L\'automate n\'a pas validé : le SIREN 402 118 447 n\'est dans aucun dossier du greffe.',
    }
    const { gestes } = session({ ...vueDeBase(), panneau: { ...panneau(), rapprochement } }, (v, geste) => {
      if (geste === 'Basculer') v.panneau!.rapprochement!.rechercheOuverte = !v.panneau!.rapprochement!.rechercheOuverte
      return v
    })
    const { container } = render(<EcranCommandesWeb />)
    const zone = (await screen.findByText('Débiteur — rapprochement')).closest('.rig-tcw__zone')!
    expect(zone.querySelector('.rig-tcw__face-pourquoi')!.textContent).toBe(rapprochement.pourquoi)
    expect(zone.querySelector('.rig-tcw__face-pourquoi')!.compareDocumentPosition(zone.querySelector('.rig-tcw__face')!)).toBe(Node.DOCUMENT_POSITION_FOLLOWING)
    // Aucun dossier : le message de la recherche reste lu (la creation du non-inscrit se fait ailleurs).
    expect(zone.textContent).toContain('Aucun dossier RCS ni non-inscrit ne correspond.')

    expect(screen.queryByPlaceholderText('Raison sociale')).toBeNull()
    const lien = screen.getByText('Chercher un autre dossier')
    expect(lien.getAttribute('aria-expanded')).toBe('false')
    fireEvent.click(lien)
    await screen.findByPlaceholderText('Raison sociale')
    expect(screen.getByText('Tous les débiteurs')).toBeTruthy()
    expect(screen.getByText('Masquer la recherche').getAttribute('aria-expanded')).toBe('true')
    expect(gestes).toEqual([['Basculer', 'RechercheRapprochementOuverte']])
    expect(container.querySelector('.rig-tcw__corresp')).toBeNull()

    // La cause de l'automate en tete du panneau : elle porte ce pourquoi, a la place de la consigne que le pied repete, et la zone ne le redit pas.
    cleanup()
    session({ ...vueDeBase(), panneau: { ...panneau(), rapprochement, raison: 'Aucun débiteur trouvé', consigne: 'Retenez le débiteur dans le rapprochement.' } }, (v) => v)
    const avecCause = render(<EcranCommandesWeb />).container
    await waitFor(() => expect(avecCause.querySelector('.rig-tcw__raison-tete')?.textContent).toBe(`Aucun débiteur trouvé — ${rapprochement.pourquoi}`))
    expect(avecCause.querySelector('.rig-tcw__face-pourquoi')).toBeNull()
  })

  // QUE FAIRE QUAND RIEN NE CORRESPOND (demande du 18/12/2026, conv-2765 : « j'ai des cases rouges et je sais pas quoi faire »). La regle
  // « rien ne correspond » et la phrase sous Valider viennent du pont (RapprochementCw.rienNeCorrespond, PiedCw.sortie), executees par
  // tests/CommandesWebCheck ; ici, l'encart, ses gestes, la copie pour RIG V2, et la phrase du pied a la place de la consigne.
  /** Une commande que rien ne rattache (le SIREN 419 999 999 absent du greffe), avec « Créer le non-inscrit… » tel que le pont le rend. */
  const consigneDebiteur = 'Retenez le débiteur dans le rapprochement pour rattacher la commande.'
  const creationOfferte: CreationNonInscritCw = {
    denomination: 'PERSONNE INCONNUE', siren: '419 999 999', adresse: '12 RUE DES LILAS 38000 GRENOBLE', motif: null, ouverte: false, refus: null,
  }
  function sansDossier(creation: CreationNonInscritCw | null = creationOfferte): RapprochementCw {
    return {
      debiteur: true, faillite: false, aRetenue: false, deplie: false, traitee: false, retenue: null,
      rechSiren: '419999999', rechRaison: 'PERSONNE INCONNUE', tousDebiteurs: false, tousEtablissements: false,
      // Le pont ote de la vue la phrase de la recherche qui redit l'encart (TraitementCommandes.AucunNeCorrespond) : il la rend nulle.
      message: null, resumeRapprochement: '',
      commandeSiren: '419 999 999', commandeRaison: 'PERSONNE INCONNUE',
      commandeGestion: '—', rechercheOuverte: false, entites: [], face: null, propositions: [], texteDossier: '',
      pourquoi: 'L\'automate n\'a pas validé : le SIREN 419 999 999 n\'est dans aucun dossier ni non-inscrit du greffe.', rienNeCorrespond: true,
      creation,
    }
  }

  it('rien ne correspond : l\'encart « Que faire ? » donne les sorties, copie pour RIG V2, et le pied dit la sortie', async () => {
    const { copier } = espionnerCopieExport()
    const rapprochement = sansDossier()
    const consigne = consigneDebiteur
    const sortie = 'Ce débiteur n\'est pas connu du greffe : créez le non-inscrit, ou rejetez la commande.'
    const pied = { ...panneau().pied!, blocage: consigne, sortie }
    const { gestes } = session({ ...vueDeBase(), panneau: { ...panneau(), rapprochement, pied } })
    const { container } = render(<EcranCommandesWeb />)
    const encart = await screen.findByRole('region', { name: 'Que faire ?' })
    // L'encart dit deja que la personne n'est pas au greffe et ou creer le non-inscrit : le pont ote la phrase de la recherche qui le
    // redit (doublon, conv-2765), aucune ligne bleue ; une phrase discrete dit ce que fait « Suivant ».
    expect(container.querySelector('.rig-tcw__ligne-statut--info')).toBeNull()
    expect(container.textContent).not.toContain('Aucun dossier RCS ni non-inscrit ne correspond')
    expect(within(encart).getByText('Suivant passe à la commande d\'après sans rien décider.').className).toBe('rig-tcw__discret')
    // « Créer le non-inscrit… » d'abord (lot 3 du plan-0bad6f9f), que le texte de l'encart nomme avant RIG V2.
    expect(within(encart).getAllByRole('button').map((b) => b.textContent))
      .toEqual(['Créer le non-inscrit…', 'Chercher autrement', 'Copier pour RIG V2', 'Je l\'ai créé : chercher à nouveau', 'Rejeter…', 'Mettre en attente…'])
    expect(encart.textContent).toContain('Si la commande est juste, « Créer le non-inscrit… » le crée et le retient comme débiteur')
    expect(encart.textContent!.indexOf('Créer le non-inscrit…')).toBeLessThan(encart.textContent!.indexOf('RIG V2'))
    fireEvent.click(within(encart).getByText('Chercher autrement'))
    fireEvent.click(within(encart).getByText('Copier pour RIG V2'))
    await waitFor(() => expect(copier).toHaveBeenCalledWith('419999999\r\nPERSONNE INCONNUE'))
    expect(await within(encart).findByRole('status')).toBeTruthy()
    expect(within(encart).getByRole('status').textContent).toContain('RIG V2')
    fireEvent.click(within(encart).getByText('Je l\'ai créé : chercher à nouveau'))
    fireEvent.click(within(encart).getByText('Rejeter…'))
    fireEvent.click(within(encart).getByText('Mettre en attente…'))
    expect(gestes).toEqual([['Basculer', 'RechercheRapprochementOuverte'], ['RelancerRapprochement', null],
                            ['OuvrirBande', 'Rejeter'], ['OuvrirBande', 'MettreEnAttente']])
    // Le pied dit la sortie ; Valider garde la regle de l'escalier en bulle (celle de l'automate).
    expect(container.querySelector('.rig-tcw__blocage')!.textContent).toBe(sortie)
    expect(container.querySelector('.rig-tcw__valider')!.getAttribute('title')).toBe(consigne)

    // LE JUMEAU : un dossier est trouve (rienNeCorrespond faux) -- pas d'encart, le pied garde la consigne de l'escalier.
    cleanup()
    const aucun = 'Aucun dossier RCS ni non-inscrit ne correspond. La création du non-inscrit se fait dans RIG V2.'
    session({ ...vueDeBase(), panneau: { ...panneau(), rapprochement: { ...rapprochement, rienNeCorrespond: false, message: aucun },
                                         pied: { ...pied, sortie: null } } })
    const trouve = render(<EcranCommandesWeb />).container
    await screen.findByText('Débiteur — rapprochement')
    expect(screen.queryByRole('region', { name: 'Que faire ?' })).toBeNull()
    expect(trouve.querySelector('.rig-tcw__blocage')!.textContent).toBe(consigne)
    // Sans encart, la ligne bleue de la recherche reste (une recherche lancee a la main qui ne trouve rien, un dossier deja retenu).
    expect(trouve.querySelector('.rig-tcw__ligne-statut--info')!.textContent).toBe(aucun)
    expect(screen.queryByText('Suivant passe à la commande d\'après sans rien décider.')).toBeNull()
  })

  // L'ENCART NE TAIT QUE SON DOUBLON (objection du juge final du plan-0bad6f9f) : « Chercher autrement », champs vides ou SIREN mal tape,
  // puis « Rechercher » -- le pont repond par la ligne bleue (EcranCommandesWebBase.cs, RechercherAsync) et l'encart reste. Taire toute la
  // ligne tant que l'encart est la rendait ce clic muet.
  it('rien ne correspond : sous l\'encart, la ligne bleue dit pourquoi une recherche à la main n\'a pas été faite', async () => {
    for (const message of ['Saisissez un SIREN, une raison sociale ou une adresse (voie ou ville), puis lancez la recherche.',
                           '« 12AB » n\'est pas un SIREN (9 chiffres au plus) : il n\'est pas utilisé.']) {
      cleanup()
      session({ ...vueDeBase(), panneau: { ...panneau(),
        rapprochement: { ...sansDossier(), rechercheOuverte: true, rechSiren: message.startsWith('«') ? '12AB' : '', rechRaison: '', message } } })
      const { container } = render(<EcranCommandesWeb />)
      await screen.findByRole('region', { name: 'Que faire ?' })
      expect(container.querySelector('.rig-tcw__ligne-statut--info')?.textContent).toBe(message)
    }
  })

  // « CRÉER LE NON-INSCRIT… » (lot 3 du plan-0bad6f9f, comme « Créer NI » de NéoRIG, après confirmation). La regle (offert, desactive, cree,
  // repris, refuse) et l'ecriture sont au pont et au serveur, executees par tests/CommandesWebCheck ; ici, ce que l'ecran montre et remonte.
  it('« Créer le non-inscrit… » : la confirmation montre ce qui sera créé ; Annuler ne remonte aucune création ; Créer, il est retenu', async () => {
    const pied = { ...panneau().pied!, blocage: consigneDebiteur, sortie: 'Ce débiteur n\'est pas connu du greffe : créez le non-inscrit, ou rejetez la commande.' }
    const depart: VueCommandesWeb = { ...vueDeBase(), panneau: { ...panneau(), rapprochement: sansDossier(), pied } }
    // Ce que le pont rend apres « Créer » : le non-inscrit retenu, plus d'encart, l'escalier passe a la marche suivante, et le message de
    // NéoRIG au mot pres, sans numero (tests/CommandesWebCheck le lit du pont) : le numero se lit dans la ligne retenue.
    const retenu: VueCommandesWeb = {
      ...depart, message: { texte: 'Non-inscrit créé. Le non-inscrit créé est la cible du rattachement.', severite: 'succes' },
      panneau: {
        ...depart.panneau!,
        rapprochement: { ...sansDossier(null), aRetenue: true, rienNeCorrespond: false, pourquoi: null,
                         retenue: { code: '2026NI00001', designation: 'PERSONNE INCONNUE', radie: false, detail: 'SIÈGE · 12 RUE DES LILAS 38000 GRENOBLE', ecarts: [] } },
        pied: { ...pied, blocage: null, sortie: null, avancement: '' },
      },
    }
    const { gestes } = session(depart, (vue, geste) => {
      if (geste === 'CreerNonInscrit') return structuredClone(retenu)
      if (geste === 'OuvrirCreationNonInscrit' || geste === 'AnnulerCreationNonInscrit')
        vue.panneau!.rapprochement!.creation!.ouverte = geste === 'OuvrirCreationNonInscrit'
      return vue
    })
    const { container } = render(<EcranCommandesWeb />)
    const encart = await screen.findByRole('region', { name: 'Que faire ?' })
    const confirmation = () => within(encart).queryByRole('group', { name: 'Créer le non-inscrit' })
    expect(confirmation()).toBeNull()

    // Ouvrir : la confirmation dit la denomination, le SIREN et l'adresse de l'entreprise lus dans le flux ; elle porte Créer et Annuler.
    fireEvent.click(within(encart).getByRole('button', { name: 'Créer le non-inscrit…' }))
    await waitFor(() => expect(confirmation()).not.toBeNull())
    const lus = [...confirmation()!.querySelectorAll('dt')].map((dt) => `${dt.textContent} : ${dt.nextElementSibling?.textContent}`)
    expect(lus).toEqual(['Dénomination : PERSONNE INCONNUE', 'SIREN : 419 999 999', 'Adresse de l\'entreprise : 12 RUE DES LILAS 38000 GRENOBLE'])
    expect(within(confirmation()!).getAllByRole('button').map((b) => b.textContent)).toEqual(['Créer', 'Annuler'])

    // Annuler : la confirmation se ferme, et aucun « CreerNonInscrit » n'est parti.
    fireEvent.click(within(confirmation()!).getByRole('button', { name: 'Annuler' }))
    await waitFor(() => expect(confirmation()).toBeNull())
    expect(gestes).toEqual([['OuvrirCreationNonInscrit', null], ['AnnulerCreationNonInscrit', null]])

    // Créer : le geste part UNE fois ; le non-inscrit est retenu, l'encart s'efface, la phrase sous Valider aussi, le message le dit.
    fireEvent.click(within(encart).getByRole('button', { name: 'Créer le non-inscrit…' }))
    await waitFor(() => expect(confirmation()).not.toBeNull())
    fireEvent.click(within(confirmation()!).getByRole('button', { name: 'Créer' }))
    await waitFor(() => expect(screen.queryByRole('region', { name: 'Que faire ?' })).toBeNull())
    expect(gestes.filter(([g]) => g === 'CreerNonInscrit')).toEqual([['CreerNonInscrit', null]])
    expect(screen.getByText('Non-inscrit créé. Le non-inscrit créé est la cible du rattachement.')).toBeTruthy()
    expect(container.querySelector('.rig-tcw__retenue-code')!.textContent).toBe('2026NI00001')
    expect(container.querySelector('.rig-tcw__blocage')).toBeNull()
  })

  it('« Créer le non-inscrit… » refusé : le message de NéoRIG dans l\'encart, RIG V2 reste la sortie ; sans adresse, bouton désactivé et motif en bulle', async () => {
    const refus = 'Ce SIREN est déjà celui d\'un dossier RCS ou d\'une entreprise du greffe, sans non-inscrit : le non-inscrit n\'est pas créé.'
    session({ ...vueDeBase(), panneau: { ...panneau(), rapprochement: sansDossier({ ...creationOfferte, refus }) } })
    render(<EcranCommandesWeb />)
    const encart = await screen.findByRole('region', { name: 'Que faire ?' })
    expect(within(encart).getByRole('alert').textContent).toBe(refus)
    expect(within(encart).getAllByRole('button').map((b) => b.textContent))
      .toEqual(expect.arrayContaining(['Copier pour RIG V2', 'Je l\'ai créé : chercher à nouveau']))

    // Sans adresse de l'entreprise dans le flux : desactive, le refus de NéoRIG en bulle ; l'encart renvoie a RIG V2.
    cleanup()
    const motif = 'La commande ne porte pas d\'adresse d\'entreprise : le non-inscrit ne peut pas être créé.'
    const { gestes } = session({ ...vueDeBase(), panneau: { ...panneau(), rapprochement: sansDossier({ ...creationOfferte, adresse: '—', motif }) } })
    render(<EcranCommandesWeb />)
    const sansAdresse = await screen.findByRole('region', { name: 'Que faire ?' })
    const bouton = within(sansAdresse).getByRole('button', { name: 'Créer le non-inscrit…' }) as HTMLButtonElement
    expect(bouton.disabled).toBe(true)
    expect(bouton.title).toBe(motif)
    fireEvent.click(bouton)
    expect(gestes).toEqual([])
    expect(sansAdresse.textContent).toContain('la commande ne porte pas d\'adresse d\'entreprise')
    expect(within(sansAdresse).queryByRole('alert')).toBeNull()
  })

  it('un message se ferme par sa croix ; sa severite donne sa classe', async () => {
    const { gestes } = session({ ...vueDeBase(), message: { texte: 'Commande validée.', severite: 'succes' } },
      (v, geste) => { if (geste === 'FermerMessage') v.message = null; return v })
    const { container } = render(<EcranCommandesWeb />)
    await screen.findByText('Commande validée.')
    expect(container.querySelector('.rig-tcw__message')!.className).toBe('rig-tcw__message rig-tcw__message--succes')
    fireEvent.click(container.querySelector('.rig-tcw__message .rig-tcw__fermer')!)
    await waitFor(() => expect(screen.queryByText('Commande validée.')).toBeNull())
    expect(gestes).toEqual([['FermerMessage', null]])
  })

  it('destinataire serveur : distingue les homonymes, choisit au clavier et retire aussitôt les anciennes voies', async () => {
    const champs = ['Nom', 'CodePostal', 'Localite', 'Voie'].map((cle) => ({ cle, libelle: cle, large: true, valeur: '' }))
    const localites = ['00111', '00222'].map((codeInsee) => ({ codeInsee, localite: 'VILLE', codePostal: '38000' }))
    const { gestes } = session({
      ...vueDeBase(), panneau: panneau(),
      coordonnees: { id: 7, revision: 0, lectureSeule: false, champs, localites, lignes: [], alertes: [], adresseCorrigee: false },
    }, (v, nom, arg) => {
      if (nom === 'Adresse') {
        const a = arg as { cle: string; valeur: string; revision: number }
        v.coordonnees!.revision = a.revision
        v.coordonnees!.champs.find(c => c.cle === a.cle)!.valeur = a.valeur
        v.coordonnees!.voies = a.cle === 'CodePostal' ? [] : [{ saisie: '12 bis Rue DE LA LIBERTÉ', libelle: 'Rue DE LA LIBERTÉ' }]
      }
      return v
    })
    render(<EcranCommandesWeb />)
    const boite = within(await screen.findByRole('dialog'))
    expect((boite.getByLabelText('Nom') as HTMLInputElement).disabled).toBe(true)
    const ville = boite.getByLabelText('Localite')
    fireEvent.click(ville)
    expect(boite.getAllByRole('option').map(o => o.textContent)).toEqual(['VILLE · 00111', 'VILLE · 00222'])
    fireEvent.keyDown(ville, { key: 'ArrowUp' })
    fireEvent.keyDown(ville, { key: 'Enter' })
    await waitFor(() => expect(gestes.at(-1)?.[1]).toMatchObject({ cle: 'Localite', valeur: 'VILLE', insee: '00222' }))
    const voie = boite.getByLabelText('Voie')
    fireEvent.input(voie, { target: { value: '12 bis lib' } })
    await boite.findByRole('option')
    fireEvent.keyDown(voie, { key: 'ArrowDown' })
    fireEvent.keyDown(voie, { key: 'Enter' })
    await waitFor(() => expect(gestes.at(-1)?.[1]).toMatchObject({ cle: 'Voie', valeur: '12 bis Rue DE LA LIBERTÉ' }))
    fireEvent.click(voie)
    await boite.findByRole('option')
    fireEvent.input(boite.getByLabelText('CodePostal'), { target: { value: '99' } })
    expect(boite.queryByRole('option')).toBeNull()
  })

  it('enveloppe : deux clics pendant la demande ne jouent qu’un envoi, une erreur permet de réessayer', async () => {
    const vue = vueDeBase()
    vue.panneau = { ...panneau(), enveloppe: { reference: 'GROUPE', etat: '1 en attente', envoiEnAttente: true, membres: [] } }
    const { gestes } = session(vue, v => ({ ...v, message: { texte: 'Échec de mise en file', severite: 'avertissement' } }))
    render(<EcranCommandesWeb />)
    const envoyer = await screen.findByRole('button', { name: 'Envoyer sans attendre' })
    fireEvent.click(envoyer)
    fireEvent.click(envoyer)
    await screen.findByText('Échec de mise en file')
    expect(gestes).toEqual([['EnvoyerSansAttendre', { id: 7 }]])
    fireEvent.click(envoyer)
    await waitFor(() => expect(gestes).toHaveLength(2))
  })

  it('coordonnees : un clic sur le voile ferme, un clic dans la boite ne ferme pas', async () => {
    const { gestes } = session({
      ...vueDeBase(), panneau: panneau(),
      coordonnees: { lectureSeule: false, champs: [{ cle: 'Nom', libelle: 'Nom', large: true, valeur: 'SCI DU PARC' }],
                     lignes: ['SCI DU PARC'], alertes: [], adresseCorrigee: false },
    })
    const { container } = render(<EcranCommandesWeb />)
    const nom = (await screen.findByRole('dialog', { name: 'Coordonnées du destinataire' })).querySelector('input')!
    fireEvent.click(nom)
    fireEvent.input(nom, { target: { value: 'SCI DU PARC 2' } })
    fireEvent.click(container.querySelector('.rig-voile')!)
    expect(gestes).toEqual([['Adresse', { cle: 'Nom', valeur: 'SCI DU PARC 2' }], ['FermerCoordonnees', null]])
  })

  it('appelle SON pont, et lui seul, et ferme la session au demontage', async () => {
    const { pont } = session(vueDeBase())
    const { unmount } = render(<EcranCommandesWeb />)
    await screen.findByText('TRANSNORD SA')
    unmount()
    expect(pont.appels.mock.calls.map((c) => c[0])).toEqual(['EcranCommandesWeb.Ouvrir', 'EcranCommandesWeb.Fermer'])
  })

  it('enveloppe : un blanc avant et apres les membres, comme le .razor (« avec » texte, puis @foreach, puis « · »)', async () => {
    // Capture du 19/11/2026 (IG-90812) : le .razor rendait « — avec [membre] · 2 a
    // traiter… ». Razor ne retire que les blancs SEULS autour d'un @foreach ; ici
    // ils terminent « — avec » et ouvrent « · », il les gardait.
    const vue = vueDeBase()
    vue.panneau = { ...panneau(), enveloppe: {
      reference: 'IG-90812', etat: '2 à traiter avant l\'envoi.', envoiEnAttente: false,
      membres: [{ id: 6, titre: 'Certificat de non-faillite : À traiter', icone: 'a-traiter', libelle: 'Certificat de non-faillite' }],
    } }
    session(vue)
    const { container } = render(<EcranCommandesWeb />)
    await screen.findByText('Enveloppe · IG-90812')
    expect(container.querySelector('.rig-tcw__enveloppe-texte')!.textContent)
      .toBe('Enveloppe · IG-90812 — avec Certificat de non-faillite · 2 à traiter avant l\'envoi.')
  })
})

// Ouvert depuis la page d'une affaire : des que la session repond, ses commandes
// sont cherchees par son SIREN (critere « SIREN » puis « Rechercher »), une
// seule fois (plan « Vue du dossier », lot 2).
describe('EcranCommandesWeb ouvert depuis une affaire', () => {
  it('pose son SIREN et lance la recherche, une fois', async () => {
    const { gestes } = session(vueDeBase())
    const { rerender } = render(<EcranCommandesWeb dossier={contexteDossier()} />)
    await waitFor(() => expect(gestes).toEqual([['Texte', { champ: 'SirenCherche', valeur: '812 445 901' }], ['Rechercher', null]]))
    rerender(<EcranCommandesWeb dossier={contexteDossier()} />)
    await new Promise((r) => setTimeout(r, 20))
    expect(gestes).toHaveLength(2)
  })

  it('sans affaire, ou une affaire sans SIREN : aucun geste a l\'ouverture', async () => {
    const { gestes } = session(vueDeBase())
    const sans = render(<EcranCommandesWeb dossier={null} />)
    await waitFor(() => expect(sans.container.querySelector('.rig-lm-tete')).not.toBeNull())
    sans.unmount()
    const vide = render(<EcranCommandesWeb dossier={contexteDossier({ siren: '' })} />)
    await waitFor(() => expect(vide.container.querySelector('.rig-lm-tete')).not.toBeNull())
    await new Promise((r) => setTimeout(r, 20))
    expect(gestes).toEqual([])
  })
})
