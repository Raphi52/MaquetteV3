// LOT 19 DU PLAN-0b5d53ce (04/12/2026), les manques communs d'interface relevés par les lots 1 à 6 :
//   1. OUVRIR UN AUTRE ÉCRAN depuis une ligne, comme RIG v2 (« Envoyer au VGED », OPE_RESULTATS.cs:62-80) : un geste fait qui rend
//      ResultatGeste.Ouvrir fait ouvrir l'onglet de l'écran nommé sur une fiche ; l'écran ouvert lit cette fiche par sa route, sans
//      recherche (RIG v2 ouvre l'objet ; la recherche « Dossier RCS » par numéro dépasse 120 s sur la copie de dev, mesuré le 04/12/2026) ;
//   2. PRÉ-REMPLIR LE MODE « PAR LOT » depuis les lignes cochées : ce que la ligne apporte (LigneLue.Saisies, le numéro de gestion du
//      dossier d'un dépôt DCA), et non plus le seul SIREN qu'elle montre ;
//   3. LA TUILE « À CORRIGER » d'une file compte ses lignes rouges (Signature électronique : « 0 sur 67 » sous « À corriger : 51 »).
// Chaque refus a son jumeau accepté. Le faux pont joue le C# (Pont/EcranGenere.cs).
// fix-ok: fichier neuf, ses retouches suivent des causes mesurees au 1er passage de vitest (04/12/2026) : selecteurs de tuile et de champ de
// recherche lus dans ListeModerne.tsx (.rig-lm-carte, .rig-lm-cherche__saisie) ; la fiche en lecture montre du texte, pas un input ; la
// saisie unitaire liste ses depots SANS case (FormeSaisie.tsx), seul « Par lot » les rend cochables.

import { afterEach, describe, expect, it, vi } from 'vitest'
import { cleanup, fireEvent, render, waitFor } from '@testing-library/react'
import { EcranGenere, type VueLignesEcran } from '../EcranGenere'
import type { ChampEcranVue, DescripteurEcranVue, LigneEcranVue } from '../../plan/types'
import { installerFauxPont, retirerFauxPont } from '../../test/faux-pont'

afterEach(() => { cleanup(); retirerFauxPont() })

const champ = (libelle: string, type: ChampEcranVue['type'] = 'Texte'): ChampEcranVue => ({ libelle, type, options: [] })
const base = (lignes: LigneEcranVue[]): VueLignesEcran => ({ mode: 'base', message: null, greffe: '3801', lignes, exemples: [] })
const bouton = (c: HTMLElement, texte: string) => [...c.querySelectorAll('button')].find((b) => b.textContent === texte)!
const appelsA = (pont: ReturnType<typeof installerFauxPont>, nom: string) => pont.appels.mock.calls.filter((x) => x[0] === nom)

// ------------------------------------------------------------------ 1. Ouvrir un autre écran
// Comme « Actes web non transmis » (PROC_ACTREJ_CMD_WEB, FonctionsRetrouvees.cs) : « Envoyer au VGED » sur une ligne.
const actesWeb: DescripteurEcranVue = {
  code: 'PROC_ACTREJ_CMD_WEB', titre: 'Actes web non transmis', forme: 'File', sujet: 'actes commandés par le web', recherche: 'Rechercher…',
  criteres: [], valider: 'Envoyer au VGED', rang: 5, etats: [{ code: 'AFaire', libelle: 'À transmettre', icone: 'a-traiter' }],
  groupes: ['Commandes du jour'], marches: [], sections: [], colonnes: [], parametres: [], lignes: [],
  gestes: ['Envoyer au VGED', 'Annuler'],
}
const acte: LigneEcranVue = { nom: 'ALPHA SARL · 2019 B 00101', precisions: 'Dépôt 4410', groupe: 'Commandes du jour', etat: 'AFaire', faites: [], id: '77' }

async function envoyerAuVged(reponse: unknown) {
  installerFauxPont({ 'EcranGenere.Lignes': () => base([acte]), 'EcranGenere.Geste': () => reponse })
  const ouvrir = vi.fn()
  const { container } = render(<EcranGenere descripteur={actesWeb} ouvrir={ouvrir} />)
  await waitFor(() => expect(container.querySelector('input[aria-label="Cocher ALPHA SARL · 2019 B 00101"]')).not.toBeNull())
  fireEvent.click(container.querySelector('input[aria-label="Cocher ALPHA SARL · 2019 B 00101"]')!)
  fireEvent.click(bouton(container, 'Envoyer au VGED'))
  await waitFor(() => expect(container.querySelector('.rig-eg-annonce')).not.toBeNull())
  return { container, ouvrir }
}

describe('Un geste ouvre un autre écran dans son onglet (ResultatGeste.Ouvrir)', () => {
  it('« Envoyer au VGED » fait : l’onglet « Dossier RCS » s’ouvre sur la fiche du dossier du dépôt rendue par l’écrivain', async () => {
    const versLaFiche = { code: 'PROC_VDOSSIER', groupe: 'Dossier RCS', id: 'D-12', nom: 'Dossier 2019 B 00101' }
    const { ouvrir } = await envoyerAuVged({ fait: true, sansEcrivain: false, ids: ['77'],
      message: 'GED du dépôt 4410 ouverte dans l’onglet « Dossier RCS », sur le dossier 2019 B 00101 : rangez-y l’acte.', ouvrir: versLaFiche })
    await waitFor(() => expect(ouvrir).toHaveBeenCalledWith(versLaFiche))
  })

  it('jumeau : un refus (l’acte est déjà rangé) n’ouvre rien, son message est dit', async () => {
    const { container, ouvrir } = await envoyerAuVged({ fait: false, sansEcrivain: false, ids: [],
      message: 'L’acte 77 n’attend plus de commande web : il est déjà rangé dans la GED, ou sa commande est annulée.',
      ouvrir: { code: 'PROC_VDOSSIER', groupe: 'Dossier RCS', id: 'D-12', nom: 'Dossier 2019 B 00101' } })
    expect(container.querySelector('.rig-eg-annonce')!.textContent).toContain('déjà rangé dans la GED')
    expect(ouvrir).not.toHaveBeenCalled()
  })
})

// Comme « Dossier RCS » (PROC_VDOSSIER, Trouver.cs) : une Consultation qui cherche dans la base, et qui s'ouvre sans liste.
const dossierRcs: DescripteurEcranVue = {
  code: 'PROC_VDOSSIER', titre: 'Dossier RCS', forme: 'Consultation', sujet: 'dossiers RCS', recherche: 'Rechercher un dossier…',
  criteres: [], valider: 'Valider', rang: 4, etats: [{ code: 'AFaire', libelle: 'Actif', icone: 'a-traiter' }], groupes: ['Dossier RCS'],
  marches: [], colonnes: [], parametres: [], gestes: [], lignes: [],
  sections: [{ titre: 'Identité', consigne: '', obligatoire: true, champs: [champ('Numéro de gestion')] }],
}
const fiche = (id: string) => ({ mode: 'base', message: null, fiche: { procedure: 'PROC_VDOSSIER', id, nom: 'ALPHA SARL', lectureSeule: true, motif: null,
  sections: [{ titre: 'Identité', champs: [{ libelle: 'Numéro de gestion', valeur: '2019B00101', modifiable: false, colonnes: [], lignes: [] }] }] } })
const surLaFiche = { groupe: 'Dossier RCS', id: 'D-12', nom: 'Dossier 2019 B 00101' }

describe('L’écran ouvert par un geste s’ouvre sur sa fiche, lue sans recherche', () => {
  it.each(['Consultation', 'Fiche'] as const)('forme %s : la fiche D-12 est lue par sa route, aucune recherche ne part ; « ← Résultats » revient à la liste sans la rouvrir', async (forme) => {
    const pont = installerFauxPont({
      'EcranGenere.Lignes': () => ({ ...base([]), recherche: true }), 'EcranGenere.Chercher': () => base([]),
      'EcranGenere.Fiche': (_c, _g, id) => fiche(id as string),
    })
    const { container } = render(<EcranGenere descripteur={{ ...dossierRcs, forme }} ouverture={surLaFiche} />)
    await waitFor(() => expect(container.textContent).toContain('2019B00101'))
    expect(appelsA(pont, 'EcranGenere.Fiche').map((x) => x.slice(1, 4))).toEqual([['PROC_VDOSSIER', 'Dossier RCS', 'D-12']])
    expect(container.textContent).toContain('Dossier 2019 B 00101')
    fireEvent.click(bouton(container, '← Résultats'))
    await waitFor(() => expect(container.querySelector('.rig-lm-cherche__saisie')).not.toBeNull())
    await new Promise((fin) => setTimeout(fin, 450))
    expect(container.querySelector<HTMLInputElement>('.rig-lm-cherche__saisie')!.value).toBe('')
    expect(appelsA(pont, 'EcranGenere.Fiche')).toHaveLength(1)
    expect(appelsA(pont, 'EcranGenere.Chercher').filter((x) => (x[2] as string) !== '')).toHaveLength(0)
  })

  it('jumeau : ouvert d’ailleurs (sans ouverture), l’écran s’ouvre sur sa liste : aucune fiche lue, rien n’est cherché', async () => {
    const pont = installerFauxPont({
      'EcranGenere.Lignes': () => ({ ...base([]), recherche: true }), 'EcranGenere.Chercher': () => base([]),
      'EcranGenere.Fiche': (_c, _g, id) => fiche(id as string),
    })
    const { container } = render(<EcranGenere descripteur={dossierRcs} />)
    await waitFor(() => expect(appelsA(pont, 'EcranGenere.Lignes')).toHaveLength(1))
    await new Promise((fin) => setTimeout(fin, 450))
    expect(appelsA(pont, 'EcranGenere.Fiche')).toHaveLength(0)
    expect(appelsA(pont, 'EcranGenere.Chercher').filter((x) => (x[2] as string) !== '')).toHaveLength(0)
    expect(container.textContent).not.toContain('2019B00101')
  })
})

// ------------------------------------------------------------------ 2. Pré-remplir « Par lot » depuis les lignes cochées
// Comme « Comptes annuels » (PROC_DCA) : le dossier par son numéro de gestion ou son SIREN, et l'origine, par ligne.
const dca: DescripteurEcranVue = {
  code: 'PROC_DCA', titre: 'Comptes annuels', forme: 'Saisie', sujet: 'dépôts de comptes annuels', recherche: 'Rechercher…', criteres: [],
  valider: 'Valider le dépôt', rang: 1, etats: [{ code: 'AFaire', libelle: 'À enregistrer', icone: 'a-traiter' }], groupes: ['Guichet'],
  marches: [
    { titre: 'Dossier RCS', consigne: '', obligatoire: true, champs: [champ('Numéro de gestion'), champ('SIREN')] },
    { titre: 'Exercices', consigne: '', obligatoire: true, champs: [champ('Date de clôture', 'Date')] },
  ],
  sections: [], colonnes: [], parametres: [], gestes: [], lignes: [],
}
// La ligne du lecteur (LecteurComptesAnnuels.Saisies) : elle ne MONTRE que le SIREN, elle APPORTE le numéro de gestion.
const depot = (id: string, nom: string, siren: string, saisies?: Record<string, string>): LigneEcranVue =>
  ({ nom: `${nom} · SIREN ${siren}`, precisions: 'Exercice 2025', groupe: 'Guichet', etat: 'AFaire', faites: [], id, ...(saisies ? { saisies } : {}) })
const gestion = (numero: string) => ({ 'Dossier RCS › Numéro de gestion': numero })
const cellule = (c: HTMLElement, libelle: string, k: number) => c.querySelector<HTMLInputElement>(`input[aria-label="${libelle}, ligne ${k + 1}"]`)!.value

async function cocherEtAjouter(lignes: LigneEcranVue[]) {
  installerFauxPont({ 'EcranGenere.Lignes': () => base(lignes) })
  const { container } = render(<EcranGenere descripteur={dca} />)
  // La saisie unitaire liste les dépôts sans case ; « Par lot » les rend cochables.
  await waitFor(() => expect(container.querySelectorAll('.rig-lm-identite__nom').length).toBe(lignes.length))
  fireEvent.click(bouton(container, 'Par lot'))
  await waitFor(() => expect(container.querySelectorAll('tbody input[type="checkbox"]').length).toBe(lignes.length))
  for (const l of lignes) fireEvent.click(container.querySelector(`input[aria-label="Cocher ${l.nom}"]`)!)
  fireEvent.click(bouton(container, 'Ajouter les lignes cochées au lot'))
  return container
}

describe('Par lot : les lignes cochées apportent ce que leur lecteur donne (LigneLue.Saisies)', () => {
  it('trois dossiers DCA cochés -- déposé, en réclamation, refusé : trois lignes du lot, chacune avec SON numéro de gestion (que la liste ne montre pas), sans SIREN', async () => {
    const c = await cocherEtAjouter([
      { ...depot('1', 'ALPHA SARL', '900 300 001', gestion('2001B00101')), etat: 'Validee' },
      { ...depot('2', 'BETA SAS', '900 300 002', gestion('2002B00202')), etat: 'EnAttente' },
      { ...depot('3', 'GAMMA SARL', '900 300 003', gestion('2003B00303')), etat: 'Rejetee' },
    ])
    expect([0, 1, 2].map((k) => cellule(c, 'Numéro de gestion', k))).toEqual(['2001B00101', '2002B00202', '2003B00303'])
    expect([0, 1, 2].map((k) => cellule(c, 'SIREN', k))).toEqual(['', '', ''])
  })

  it('jumeau : une ligne qui n’apporte rien garde la règle d’avant -- le SIREN qu’elle montre, le numéro de gestion vide', async () => {
    const c = await cocherEtAjouter([depot('4', 'DELTA SAS', '900 300 004')])
    expect(cellule(c, 'Numéro de gestion', 0)).toBe('')
    expect(cellule(c, 'SIREN', 0)).toBe('900 300 004')
  })
})

// ------------------------------------------------------------------ 2 bis. La validation rapide d'une régularisation (lot 23, plan-30d57fd7)
describe('« Validation rapide » d’un DCA réclamé (LigneLue.Rapide, ResultatGeste.Suivante)', () => {
  const cle = 'Réclamation ou refus › Validation rapide'
  const reclame = { ...depot('5', 'EPSILON SAS', '900 300 005', gestion('2005B00505')), etat: 'EnAttente' }
  const ouvrir = async (l: LigneEcranVue, reponse: unknown = {}) => {
    const pont = installerFauxPont({ 'EcranGenere.Lignes': () => base([l]), 'EcranGenere.Geste': () => reponse,
      'EcranGenere.Verifier': () => ({ fait: false, sansEcrivain: false, ids: [], message: '' }), 'EcranGenere.EditionsDemande': () => [] })
    const { container } = render(<EcranGenere descripteur={dca} />)
    await waitFor(() => expect(container.querySelector('.rig-lm-identite__nom')).not.toBeNull())
    fireEvent.click(container.querySelector('.rig-lm-identite__nom')!)
    return { container, pont }
  }

  it('la ligne s’ouvre remplie ; le bouton envoie la saisie sans exiger les dates, puis la régularisation suivante s’ouvre', async () => {
    const { container, pont } = await ouvrir({ ...reclame, rapide: cle }, { fait: true, sansEcrivain: false, ids: ['5'],
      message: 'Dépôt enregistré. Suivante : demande D26.', suivante: { nom: 'demande D26', saisies: gestion('2006B00606') } })
    await waitFor(() => expect(bouton(container, 'Validation rapide')).toBeTruthy())
    fireEvent.click(bouton(container, 'Validation rapide'))
    await waitFor(() => expect(container.innerHTML).toContain('2006B00606'))
    expect(appelsA(pont, 'EcranGenere.Geste')[0]!.at(-1)).toEqual({ ...gestion('2005B00505'), [cle]: 'oui' })
    expect(bouton(container, 'Validation rapide')).toBeTruthy()
    expect(container.textContent).toContain('Suivante : demande D26')
  })

  it('jumeau : sans la clé du serveur (réglage du greffe éteint), aucun bouton', async () => {
    const { container } = await ouvrir(reclame)
    await waitFor(() => expect(bouton(container, 'Créer')).toBeTruthy())
    expect(bouton(container, 'Validation rapide')).toBeUndefined()
  })
})

// ------------------------------------------------------------------ 3. La tuile « À corriger » compte les lignes rouges
// Comme « Signature électronique » (PROC_SIGNJUD, ModifierEnvois.cs) : un état « À corriger » (A_CORRIGER d'Oodrive).
const signature: DescripteurEcranVue = {
  code: 'PROC_SIGNJUD', titre: 'Signature electronique', forme: 'File', sujet: 'décisions à signer', recherche: 'Rechercher…', criteres: [],
  valider: 'Envoyer au juge', rang: 2, groupes: ['Pour le juge'], marches: [], sections: [], colonnes: [], parametres: [], lignes: [],
  gestes: ['Envoyer au juge'],
  etats: [{ code: 'AFaire', libelle: 'À traiter', icone: 'a-traiter' }, { code: 'EnCours', libelle: 'À corriger', icone: 'saisie-manuelle' }],
}
const decision = (id: string, etat: string, erreur?: string): LigneEcranVue =>
  ({ nom: `Décision ${id}`, precisions: `Rôle 2010IP0${id}`, groupe: 'Pour le juge', etat, faites: [], id, ...(erreur ? { erreur } : {}) })
const tuile = (c: HTMLElement, titre: string) =>
  [...c.querySelectorAll<HTMLElement>('.rig-lm-carte')].find((t) => t.querySelector('.rig-lm-carte__titre')?.textContent === titre)

describe('File : la tuile « À corriger » compte et montre les lignes en rouge', () => {
  it('six décisions lues en erreur et une à l’état A_CORRIGER : « À corriger » vaut 7 ; cliquée, elle ne montre qu’elles', async () => {
    const lignes = [...['1', '2', '3', '4', '5', '6'].map((id) => decision(id, 'AFaire', 'Pas de juge')), decision('7', 'EnCours'), decision('8', 'AFaire')]
    installerFauxPont({ 'EcranGenere.Lignes': () => base(lignes) })
    const { container } = render(<EcranGenere descripteur={signature} />)
    await waitFor(() => expect(container.textContent).toContain('À corriger : 6'))
    expect(tuile(container, 'À corriger')!.textContent).toBe('À corriger7')
    expect(tuile(container, 'À corriger')!.title).toMatch(/7 sur 8$/)
    fireEvent.click(tuile(container, 'À corriger')!)
    await waitFor(() => expect(container.querySelectorAll('.rig-lm-identite__nom')).toHaveLength(7))
    expect([...container.querySelectorAll('.rig-lm-identite__nom')].map((n) => n.textContent)).not.toContain('Décision 8')
  })

  it('jumeau : sans ligne rouge, « À corriger » ne compte que son état ; une file sans cet état n’a pas de tuile « À corriger »', async () => {
    installerFauxPont({ 'EcranGenere.Lignes': () => base([decision('7', 'EnCours'), decision('8', 'AFaire')]) })
    const { container } = render(<EcranGenere descripteur={signature} />)
    await waitFor(() => expect(tuile(container, 'À corriger')).toBeDefined())
    expect(tuile(container, 'À corriger')!.textContent).toBe('À corriger1')
    expect(tuile(container, 'À corriger')!.title).toMatch(/1 sur 2$/)
    cleanup()
    installerFauxPont({ 'EcranGenere.Lignes': () => base([decision('1', 'AFaire', 'Pas de juge'), decision('8', 'AFaire')]) })
    const sansEtat = { ...signature, etats: [signature.etats[0]!] }
    const r = render(<EcranGenere descripteur={sansEtat} />)
    await waitFor(() => expect(tuile(r.container, 'À corriger')).toBeDefined())
    expect(tuile(r.container, 'À corriger')!.textContent).toBe('À corriger1')
    expect(tuile(r.container, 'À corriger')!.title).toMatch(/1 sur 2$/)
    cleanup()
    installerFauxPont({ 'EcranGenere.Lignes': () => base([decision('8', 'AFaire')]) })
    const r2 = render(<EcranGenere descripteur={sansEtat} />)
    await waitFor(() => expect(tuile(r2.container, 'À traiter')).toBeDefined())
    expect(tuile(r2.container, 'À corriger')).toBeUndefined()
  })
})
