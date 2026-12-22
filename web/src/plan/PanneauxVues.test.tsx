import { ouvrirMesures } from '../test/panneaux'
import { globSync, mkdtempSync, writeFileSync } from 'node:fs'
import { rm } from 'node:fs/promises'
import { join } from 'node:path'
import { afterAll, afterEach, beforeAll, expect, it, vi } from 'vitest'
import { act, cleanup, fireEvent, render } from '@testing-library/react'
import type { ReactElement } from 'react'
import { Aiguillage } from './Aiguillage'
import { Procedure } from './Procedure'
import { Racine } from '../racine'
import { oublierRepliCriteres } from '../composants/ListeModerne'
import { nouvelAccueil, panneauTuiles, vuePlan } from '../test/accueil'
import { dossier, paletteVue, proc, vueApplication } from '../test/plan'
import { lireDepot } from '../test/feuille'
import { installerFauxPont, retirerFauxPont } from '../test/faux-pont'
import type { DescripteurEcranVue, FormeEcranVue, LigneEdition } from './types'
import type { VueFiche } from '../composants/FicheInformationsDossier'
import type { CoordonneesCw } from '../ecrans/commandesWeb/Coordonnees'
import type { PanneauCw } from '../ecrans/EcranCommandesWeb'

afterEach(() => {
  cleanup()
  retirerFauxPont()
  oublierRepliCriteres()
  delete document.documentElement.dataset.rigTheme
  delete document.documentElement.dataset.rigPanneaux
})

// Le catalogue vient des deux aiguillages et du Pont. C'est le composant réellement choisi
// qui est monté, y compris les deux replis, avec le cadre qui habille les listes en production.
function cas(fichier: string) {
  const valeurs = [...lireDepot('web/src/' + fichier).matchAll(/\bcase\s+['"]([^'"]+)['"]\s*:/g)].map(m => m[1]!)
  expect(valeurs.length).toBeGreaterThan(0)
  return valeurs
}
const codes = cas('plan/Aiguillage.tsx')
const formes = cas('ecrans/EcranGenere.tsx') as FormeEcranVue[]
const racines = globSync('Pont/**/*.cs', { cwd: import.meta.dirname + '/../../..' }).map(lireDepot).flatMap(s => [...s.matchAll(/override\s+string\s+Composant\s*=>\s*([^;]+);/g)].map(m => {
  const nom = /(?:"(\w+)"|nameof\((\w+)\))$/.exec(m[1]!)
  if (!nom) throw Error('Racine à exercer : ' + m[1])
  return nom[1] ?? nom[2]!
}))

function exemple(forme: FormeEcranVue): DescripteurEcranVue {
  const champ = { libelle: 'Numéro', type: 'Texte' as const, options: [] }
  const section = { titre: 'Dossier', consigne: '', obligatoire: true, champs: [champ] }
  return {
    code: 'ESSAI', titre: 'Essai', forme, sujet: 'dossiers', recherche: 'Rechercher', criteres: ['Numéro'],
    valider: 'Valider', rang: 1, etats: [], groupes: [], marches: [section], sections: [section],
    colonnes: [champ], parametres: [champ], gestes: [], lignes: [],
  }
}

const plateau = vueApplication({ barre: true, accueil: vuePlan(), onglets: [
  { code: 'ESSAI', actif: false, detache: false, glisse: false, libelle: 'Essai', verbe: null },
] })
const fenetres = {
  Application: { vue: plateau },
  EcranRefus: { refus: { statut: 'inconnu', compte: 'essai', message: 'Refus', assistance: 'Assistance' } },
  ChoixGreffe: { compte: 'essai', greffes: [{ code: '9201', nom: 'Greffe' }], nonProposes: [] },
  EcranJarvitel: { limite: 1000 },
  DocumentDetacheVue: { sommaire: [{ domaine: 'RCS', titre: 'RCS', teinte: 0,
    pieces: [{ cle: 0, libelle: 'Kbis', icone: 'kbis', date: '03/12/2026', pages: 1 }] }],
    courante: 0, choisir: vi.fn(), piece: { extension: 'PDF', pages: 1, date: '', libelle: 'Kbis', aPdf: false, fichier: '',
    valeurs: [], feuilles: [{ numero: 1, texte: 'Kbis' }] } },
}
function fenetre(composant: string, proprietes: Record<string, unknown>) {
  return <Racine etat={{ composant, proprietes: { theme: 'clair', plan: vi.fn(), geste: vi.fn(), ...proprietes }, rappels: [], bords: false }} />
}

const ancien = vuePlan()
ancien.entete.panneauOuvert = true
ancien.entete.panneau = panneauTuiles()
const casApplication = {
  accueil: { ...plateau, accueil: ancien },
  palette: { ...plateau, palette: paletteVue() },
  dossier: vueApplication({ dossier: dossier() }),
  dialogue: vueApplication({ dossier: dossier(), nouveau: { cible: 'Pièces', natures: [] } }),
  detache: vueApplication({ proc: proc({ code: 'PROC_DEMANDE' }) }),
}

// Réponses minimales des scénarios de chaque famille, sans écriture métier.
const date = () => '2026-12-20'
const lignesVides = () => ({ lignes: [], mode: 'serveur', total: 0, aujourdhui: date() })
const lectures = {
  'EcranActes.Trouver': () => ({ ...lignesVides(), categories: [] }),
  'EcranArrivee.Trouver': () => ({ ...lignesVides(), modes: [], aNumeriser: 0 }),
  'EcranOuvertureDossier.Vue': () => ({ ouverts: [], aujourdhui: date() }),
  'EcranCloture.Affaires': lignesVides,
  'EcranArchivage.Dossiers': () => ({ ...lignesVides(), types: [], maxBordereau: 150 }),
  'EcranBodacc.Annonces': () => ({ annonces: [], total: 0, aujourdhui: date(), periode: '' }),
  'EcranTeletransmission.Flux': () => ({ flux: [], dernier: '' }),
  'EcranVerrous.MonLogin': () => 'A. MARTIN',
  'EcranVerrous.Verrouilles': () => ({ ...lignesVides(), detenteurs: [] }),
  'EcranDepotsJud.DateDuJour': date,
  'EcranDepotsJud.Vue': lignesVides,
  'EcranActeurs.Acteurs': () => ({ acteurs: [] }),
  'EcranConsultationJud.Vue': lignesVides,
  'EcranAudiences.DateProposee': date,
  'EcranAudiences.Vue': () => ({ ...lignesVides(), types: [], chambres: [], sections: [], classements: [] }),
  'EcranGestionAudiences.Vue': lignesVides,
  'EcranGedJud.Etats': () => ({ etats: [] }),
  'EcranGedJud.Natures': () => ({ etats: [] }),
  'EcranRedaction.Listes': () => ({ listes: [] }),
  'EcranGedJud.Documents': lignesVides,
  'EcranRedaction.Decisions': () => ({ decisions: [] }),
  'EcranDocDemat.Pieces': () => ({ pieces: [] }),
  'EcranControleVidiged.Controles': () => ({ mode: 'serveur', controles: { ...lignesVides(), greffesChoisis: [], basesChoisies: [],
    enCours: [], greffesConnus: [], bases: [] } }),
  'EcranControleVidiged.Stockage': () => ({ mode: 'serveur', message: null, controle: { id: 0, le: null, par: '', documents: 0, presents: 0,
    lisibles: 0, dernierDocument: 0, reste: false, documentsRanges: 0, anomalies: [] } }),
  'EcranCoffreFort.Depots': () => ({ depots: [] }),
  'EcranFactures.DemandeDe': () => null,
  'EcranFactures.DateDuJour': date,
  'EcranEncaissements.DateDuJour': date,
  'EcranEncaissements.Depart': () => ({ payeur: '', montant: 0, ventilations: [], mode: 'serveur', message: null }),
  'EcranParametres.Scanners': () => ({ choisi: '', mode: 'serveur', plages: '', peutActiver: false, scanners: [] }),
  'EcranParametres.EtatRecherche': () => ({ plages: '', appareils: [], finie: true }),
  'ChatJarvitel.Disponible': () => false,
  'CarnetJarvitel.Disponible': () => false,
  'PorteJarvitel.EnAttente': () => [],
  'EcranAide.AOuvrirAuDemarrage': () => null,
  'EcranJarvitel.Demandes': () => ({ message: null, demandes: [] }),
  'EcranRequisitions.Fermer': () => null,
  'EcranActualites.Fermer': () => null,
  'EcranCommandesWeb.Fermer': () => null,
  'EcranFicheClient.Clients': () => ({ mode: 'demo', message: null, clients: [], total: 0 }),
  'EcranVisibiliteRecherche.Lire': () => ({ mode: 'serveur', matrice: { greffes: ['DEV', 'TEST'], familles: [{ nom: 'RCS', types: ['entreprise'] }], regles: [], peutModifier: false } }),
  'EcranRecommandes.Lire': () => ({ mode: 'serveur', message: null, jour: '2026-12-20', lettres: [], plageLrCommandee: true }),
  'EcranDocumentsProduits.Lire': () => ({ mode: 'serveur', message: null, documents: [], total: 0 }),
  'EcranImpressions.Lire': () => ({ mode: 'serveur', message: null, files: { mode: 'serveur', message: null, valeur: { files: [], lotsDifferes: [], imprimantes: [] } },
    lots: { mode: 'serveur', message: null, valeur: { lots: [], erreurs: 0, travaux: [] } }, imprimantes: { mode: 'serveur', message: null, valeur: { imprimantes: [], aDeclarer: [] } },
    attente: { mode: 'serveur', message: null, valeur: { actif: false, motif: 'Papercut n\'est pas actif pour le moment.', imprimantes: [], impressions: [] } } }),
  'EcranEtiquettes.Lire': () => ({ mode: 'serveur', message: null, jour: '2026-12-22', refus: null }),
  'EcranTachesLot.Vue': () => ({ session: 'S', lots: [], recette: null, dossiers: [], dernierMessage: '' }),
  'EcranRequisitions.Ouvrir': () => ({ session: 'S', nbATraiter: 0, commandesWeb: [], criteres: { limiteDossiers: 500 },
    volet: 'resultats', nbPanier: 0, trouvees: [], panier: [], articles: null }),
  'EcranCommandesWeb.Ouvrir': () => ({ session: 'S', tuiles: [], rapide: '', rechercheOuverte: true,
    recherche: { famille: '', familles: [], du: '', au: '', siren: '', reference: '', dateTravail: '' },
    tableau: 'ATraiter', etiquettes: [], lignes: [], panneau: null, coordonnees: null }),
  'EcranAide.Ouvrir': () => ({ premiereFois: false, gestes: [], ecranTouches: 'TOUCHES', nomEcranTouches: 'Touches' }),
  'EcranCorrespondances.Ouvrir': () => ({ etatFiche: 'avant-beta', retoursBeta: [], lignes: [] }),
  'EcranActualites.Ouvrir': () => ({ session: 'S', liste: [], types: [], compteRendu: '', titre: '', message: '', jours: '7' }),
  'EcranConflits.Ouvrir': () => ({ mode: 'serveur', tables: [], ecarts: [], alerte: { nonTraites: 0, enRouge: 0 } }),
  'EcranModelesCourriers.Ouvrir': () => ({ mode: 'serveur', message: null, modeles: [{ code: 'RELANCE', libelle: 'Relance', editions: 2, version: 2, modifieLe: date() }] }),
  'EcranModelesCourriers.Modele': () => ({ message: null, modele: { code: 'RELANCE', libelle: 'Relance', styles: '', corps: '<p>Madame, Monsieur,</p>', version: 1, derniere: 1,
    versions: [{ numero: 1, auteur: 'RIG v2', le: null, resume: 'le modèle repris de RIG v2' }], images: [], fusion: [], peutModifier: true,
    dossiers: [{ edition: 1, libelle: 'Exemple', demande: 'D1', le: '2026-12-01T09:00:00' }] } }),
  'EcranModelesCourriers.Passages': () => [],
  'EcranModelesCourriers.Remplir': () => ({ message: null, lettres: [{ edition: 1, motif: null, corps: '<p>Madame, Monsieur,</p>', entete: null, images: [], champs: [] }] }),
  'EcranMessagerie.Ouvrir': () => ({ mode: 'serveur', modeles: [], listes: [], boites: [], dictionnaire: null }),
  'EcranDemandes.Trouver': () => ({ traitements: [], libellesTraitements: [], etats: [], lignes: [], total: 0, mode: 'demo' }),
  'EcranGenere.Lignes': () => ({ mode: 'exemple', message: null, greffe: null, lignes: [], exemples: [] }),
  'EcranJarvitel.Lire': () => ({ mode: 'serveur', interventions: [] }),
}

// Un seul profil jetable, hors de celui de l'utilisateur, pour l'ensemble des essais.
const temporaire = mkdtempSync(join(import.meta.dirname, '../../node_modules/.rig-panneaux-'))
let chrome: Awaited<ReturnType<typeof ouvrirMesures>>
beforeAll(async () => { chrome = await ouvrirMesures(temporaire) }, 30000)
const bilan: Record<string, number[]> = {}
const erreurs: string[] = []
let positions: Awaited<ReturnType<typeof chrome.mesurer>>['positions'] = []

it('File étroite avec filtres ouverts : les actions, la confirmation et le retour par Non laissent les lignes visibles', async () => {
  const d = exemple('File')
  const geste = 'Traiter les publicités'
  d.gestes = [geste]
  d.confirmations = { [geste]: 'Traiter les publicités en attente : {lignes} ?' }
  d.etats = [{ code: 'AFaire', libelle: 'À publier', icone: 'a-traiter' }]
  d.groupes = ['À traiter']
  d.criteres = Array.from({ length: 11 }, (_, i) => 'Critère ' + i)
  d.parametres = d.criteres.map(libelle => ({ libelle, type: 'Texte', options: [] }))
  const lignes = Array.from({ length: 40 }, (_, i) => ({
    nom: 'Publicité en attente ' + (i + 1), precisions: '', groupe: 'À traiter', etat: 'AFaire', faites: [],
  }))
  const pont = installerFauxPont({ ...lectures, 'EcranGenere.Lignes': () => ({
    mode: 'exemple', message: null, greffe: null, lignes, exemples: d.groupes, criteresCherches: d.criteres,
  }) })
  const vue = proc({ code: d.code, ecran: { ...proc().ecran, descripteur: d } })
  const { container } = render(<Procedure proc={vue} plan={vi.fn()} />)
  await act(async () => {})
  const filtres = container.querySelector('.rig-lm-criteres')!
  if (filtres.getAttribute('aria-expanded') === 'false') fireEvent.click(filtres)
  expect(filtres.getAttribute('aria-expanded')).toBe('true')
  fireEvent.click(container.querySelector('thead .rig-eg-case-cellule input')!)
  const cliquer = (texte: string) => fireEvent.click([...container.querySelectorAll('.rig-lm-selection button')]
    .find(b => b.textContent === texte)!)
  const actions = container.innerHTML
  cliquer(geste)
  const confirmation = container.innerHTML
  cliquer('Non')
  expect(container.querySelector('.rig-lm-selection[role="toolbar"]')).not.toBeNull()
  expect(pont.appels.mock.calls.some(([nom]) => nom === 'EcranGenere.Geste')).toBe(false)
  const resultat = await chrome.mesurer({ actions, confirmation, retour: container.innerHTML }, true)
  positions = resultat.positions
  erreurs.push(...resultat.erreurs)
  expect(resultat.erreurs).toEqual([])
  expect(positions).toHaveLength(9)
  for (const nom of ['actions', 'confirmation', 'retour']) {
    const [haut, milieu, fin] = positions.filter(p => p.nom === nom)
    expect(milieu!.premiere).toBeGreaterThan(haut!.premiere)
    expect(fin!.derniere).toBeGreaterThan(milieu!.derniere)
  }
}, 35000)

it('mesure les deux dialogues ouverts de Commandes web et les titres collés du dossier déplié', async () => {
  const coordonnees: CoordonneesCw = {
    id: 1, revision: 0, lectureSeule: false, adresseCorrigee: false, alertes: [], lignes: ['Rue du Test'],
    champs: [{ cle: 'Voie', libelle: 'Voie', valeur: 'Rue du Test', large: true }],
  }
  const panneau: PanneauCw = {
    id: 1, titre: 'Certificat', rang: 1, type: 'Faillite', etat: null, nom: 'Exemple', reference: 'Essai',
    sirenConsultation: '', enveloppe: null, saisie: null, donneesRecues: [], traitee: null, motifAttente: null,
    rapprochement: null, types: null, nonOpposition: null, certificats: null, pied: null, etapes: [], choixDeplie: false,
    decision: { reserve: 'Réserve en cours', confirmation: 'essai', dateTravail: null, refus: null, remplacement: null,
      pieces: [], projets: [], projet: '', etablissements: [], etablissement: '', publication: '', oppositionPossible: false },
  }
  const pages: Record<string, string> = {}
  for (const [nom, etat] of Object.entries({ 'Coordonnées du destinataire': { coordonnees }, 'Confirmer la délivrance': { panneau } })) {
    installerFauxPont({ ...lectures, 'EcranCommandesWeb.Ouvrir': () => ({ ...lectures['EcranCommandesWeb.Ouvrir'](), ...etat }) })
    const { container, findByRole } = render(<Procedure proc={proc({ code: 'PROC_COMMANDES_WEB' })} plan={vi.fn()} />)
    const dialogue = await findByRole('dialog', { name: nom })
    expect(dialogue.parentElement?.classList.contains('rig-voile')).toBe(true)
    pages[nom] = container.innerHTML
    cleanup()
    retirerFauxPont()
  }
  const fiche: VueFiche = {
    session: 'S', domaine: 'Essai', champs: 1, etapes: 1, blocs: 1, titre: 'Informations', numero: '1', sources: '',
    tache: null, verrou: null, filtre: '', frise: null, guide: null, lectureSeule: true, sections: [], rappels: [],
    duGreffe: false, lignes: 0, absents: [],
    remplissage: { choix: 2, remplis: 1, aSaisir: 0, total: 1, aucunChamp: false, guide: false, guidePossible: false },
  }
  const ligne: LigneEdition = {
    destinataire: 'Exemple', nomDocument: 'Notification', agrafage: false, coffreFort: false, tribunalDigital: false,
    envoiParMail: false, exemplaires: 1, imprimer: false, imprimante: '', fileImprimante: '', affAvantImpression: false,
    rectoVerso: false, fileDifferee: '', impressionSupplementaire: false, niveau: 2, estGroupe: false, detail: null,
    nouvelle: false, retiree: false, nonSupprimable: null,
  }
  installerFauxPont({ ...lectures, 'FicheInformationsDossier.Vue': () => fiche })
  const vue = vueApplication({ dossier: dossier({ fiche: { branche: '1', session: 'S', version: 0 }, etapes: null,
    editionsReplie: false, editions: [ligne] }) })
  const { container } = render(fenetre('Application', { vue }))
  await act(async () => {})
  for (const cible of ['.rig-infos__tete', '.rig-editions__par', '.rig-editions__rang--tete'])
    expect(container.querySelector(cible), cible).toBeTruthy()
  pages['dossier déplié'] = container.innerHTML
  const resultat = await chrome.mesurer(pages)
  expect(resultat.erreurs).toEqual([])
}, 35000)

async function rendre(selection: string[]) {
  const pages: Record<string, string> = {}
  const imprevus: string[] = []
  async function relever(nom: string, element: ReactElement, forme?: FormeEcranVue) {
    const pont = installerFauxPont(lectures)
    const { container } = render(element)
    await act(async () => {})
    const filtres = container.querySelector('.rig-lm-criteres[aria-expanded="false"]')
    if (filtres) fireEvent.click(filtres)
    if (forme) expect(container.querySelector('[data-forme]')?.getAttribute('data-forme')).toBe(forme)
    pages[nom] = container.innerHTML
    cleanup()
    for (const r of pont.appels.mock.results) if (r.type === 'throw') imprevus.push(nom + ' ' + r.value)
    retirerFauxPont()
    oublierRepliCriteres()
  }
  for (const code of [...codes, 'SANS_DESCRIPTEUR', ...formes]) {
    if (!selection.includes(code)) continue
    const descripteur = formes.includes(code as FormeEcranVue) ? exemple(code as FormeEcranVue) : null
    const vue = proc({ code: descripteur?.code ?? code, ecran: { ...proc().ecran, descripteur,
      lot: { session: 'S', version: 1 }, recherche: paletteVue(), horsGreffe: { nom: 'Essai', choisie: '', siren: '', numero: '', sources: [{ code: 'IDG', nom: 'IDG', objet: 'Essai', ecran: 'IDG', ecranLibelle: 'Demandes' }] } } })
    const plan = vi.fn()
    const cible = Aiguillage({ proc: vue, plan })
    if (!cible || typeof cible.type !== 'function') throw Error('Pas de composant pour ' + code)
    await relever(code + '/' + cible.type.name, <Procedure proc={vue} plan={plan} />, descripteur?.forme)
  }
  expect(racines.sort()).toEqual(Object.keys(fenetres).sort())
  for (const [nom, props] of Object.entries(fenetres)) if (selection.includes(nom)) await relever(nom, fenetre(nom, props))
  for (const [nom, vue] of Object.entries(casApplication)) if (selection.includes(nom)) await relever(nom, fenetre('Application', { vue }))
  // Le nouvel accueil choisit aussi sa classe et ses variables dans React, pas seulement dans le CSS.
  if (selection.includes('widgets')) for (const theme of ['abysses', 'porcelaine']) {
    for (const panneaux of ['theme', 'clair', 'sombre', 'verre'] as const) {
      const accueil = vuePlan({ nouveau: nouvelAccueil({ panneaux }) })
      accueil.entete.panneauOuvert = true
      accueil.entete.panneau = panneauTuiles({ theme, panneaux })
      const vue = { ...plateau, theme, panneaux, accueil }
      await relever('widgets/' + theme + '/' + panneaux, fenetre('Application', { vue }))
    }
  }
  expect(Object.keys(pages)).toHaveLength(selection.includes('widgets') ? 8 : selection.length)
  expect(imprevus).toEqual([])
  return pages
}

// Un groupe de vues par mesure pour borner le coût du recalcul des styles.
const parcours = [...codes, 'SANS_DESCRIPTEUR', ...formes, ...racines, ...Object.keys(casApplication)]
const taille = 6
const groupes = Array.from({ length: Math.ceil(parcours.length / taille) },
  (_, i) => parcours.slice(i * taille, (i + 1) * taille))
groupes.push(['widgets'])
it.each(groupes.map(cas => ({ cas, debut: cas[0] })))('mesure surfaces et contrôles sur chaque thème à partir de $debut', async ({ cas }) => {
  const selection = await rendre(cas)
  const resultat = await chrome.mesurer(selection)
  Object.assign(bilan, resultat.bilan)
  erreurs.push(...resultat.erreurs)
  expect(Object.keys(resultat.bilan)).toEqual(Object.keys(selection))
  expect(resultat.erreurs).toEqual([])
}, 35000)

afterAll(async () => {
  try {
    await chrome?.fermer()
  } finally {
    await rm(temporaire, { recursive: true, force: true, maxRetries: 3 })
  }
  if (process.env.RIGV3_RELEVE_PANNEAUX) writeFileSync(process.env.RIGV3_RELEVE_PANNEAUX, JSON.stringify({ bilan, erreurs, positions }))
})
