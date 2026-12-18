// LE MODE « PAR LOT » D'UNE SAISIE (lot 2 du plan-0b5d53ce, 03/12/2026) : une grille, une ligne par dossier (numeros colles ou lignes
// cochees), les champs communs saisis une fois ; « Vérifier » et « Valider le lot » jouent les controles de la saisie unitaire sur chaque
// ligne, puis le pont (EcranGenere.Lot) joue l'ecrivain ligne par ligne ; chaque ligne rend son resultat, les refusees restent en rouge pour
// etre corrigees et relancees -- seules elles repartent. Chaque refus a son jumeau accepte. Le faux pont joue le C# (Pont/EcranGenere.cs).

import { afterEach, describe, expect, it } from 'vitest'
import { cleanup, fireEvent, render, waitFor } from '@testing-library/react'
import { EcranGenere } from '../EcranGenere'
import type { ChampEcranVue, DescripteurEcranVue, LigneEcranVue, TypeChampVue } from '../../plan/types'
import { installerFauxPont, retirerFauxPont } from '../../test/faux-pont'
import { NUMERO_INVALIDE } from './commun'
import { champsParLigne, lireCollage } from './SaisieParLot'

afterEach(() => { cleanup(); retirerFauxPont() })

const champ = (libelle: string, type: TypeChampVue = 'Texte', partiel: Partial<ChampEcranVue> = {}): ChampEcranVue =>
  ({ libelle, type, options: [], ...partiel })

// Comme « Comptes annuels » (PROC_DCA, Pont/EcransGeneres/FonctionsRetrouvees.cs) : le dossier, puis les exercices.
const dca: DescripteurEcranVue = {
  code: 'PROC_DCA', titre: 'Comptes annuels', forme: 'Saisie', sujet: 'dépôts de comptes annuels', recherche: 'Rechercher…', criteres: [],
  valider: 'Valider le dépôt', rang: 1,
  etats: [
    { code: 'AFaire', libelle: 'À enregistrer', icone: 'a-traiter' },
    { code: 'EnCours', libelle: 'En cours', icone: 'saisie-manuelle' },
    { code: 'Validee', libelle: 'Déposé', icone: 'validee' },
  ],
  groupes: ['Guichet'],
  marches: [
    { titre: 'Dossier RCS', consigne: '', obligatoire: true, champs: [champ('Numéro de gestion')] },
    { titre: 'Exercices', consigne: '', obligatoire: true, champs: [champ('Date de clôture', 'Date'), champ('Bilan confidentiel', 'Case'), champ('Date d\'arrivée', 'Date')] },
    { titre: 'Facturation', consigne: '', obligatoire: true, champs: [champ('Articles de facturation', 'Tableau')] },
  ],
  sections: [], colonnes: [], parametres: [], gestes: [], lignes: [],
}
const base = (lignes: LigneEcranVue[] = []) => ({ mode: 'base', message: null, greffe: '9201', lignes, exemples: [] })

interface LigneEnvoyee { cle: string; ids: string[]; valeurs: Record<string, string> }
/** Le faux ecrivain du lot : chaque ligne par son numero -- « 2001B26099 » refuse sans champ, « 2001B26098 » refuse sur son champ. */
function ecrivain(verifierAussi = false) {
  return (_code: unknown, _groupe: unknown, _type: unknown, _nom: unknown, _communes: unknown, lignes: unknown, verifier: unknown) => ({
    lignes: (lignes as LigneEnvoyee[]).map((l) => {
      const numero = l.valeurs['Dossier RCS › Numéro de gestion']
      if (numero === '2001B26099')
        return { cle: l.cle, resultat: { fait: false, sansEcrivain: false, ids: [], message: `Aucun dossier RCS ne porte le numéro « ${numero} » dans la base du greffe.` } }
      if (numero === '2001B26098')
        return { cle: l.cle, resultat: { fait: false, sansEcrivain: false, ids: [], message: 'Dossier radié.',
          erreurs: [{ champ: 'Dossier RCS › Numéro de gestion', message: 'Dossier radié.' }] } }
      if (verifier && verifierAussi) return { cle: l.cle, resultat: { fait: false, sansEcrivain: false, ids: [], message: 'Vérification : les contrôles de RIG v2 passent, rien n’est écrit.', controlesPasses: true } }
      return { cle: l.cle, resultat: { fait: true, sansEcrivain: false, ids: [numero], message: `Dépôt des comptes de ${numero} enregistré.` } }
    }),
  })
}

const bouton = (c: HTMLElement, texte: string) => [...c.querySelectorAll('button')].find((b) => b.textContent === texte)!
const annonce = (c: HTMLElement) => c.querySelector('.rig-eg-annonce')?.textContent ?? null
const appelsA = (pont: ReturnType<typeof installerFauxPont>, nom: string) => pont.appels.mock.calls.filter((x) => x[0] === nom)
const rangees = (c: HTMLElement) => [...c.querySelectorAll<HTMLTableRowElement>('table[aria-label="Lignes du lot"] tbody tr[data-etat]')]
const etatDe = (c: HTMLElement, k: number) => rangees(c)[k]!.getAttribute('data-etat')
const numeroDe = (c: HTMLElement, k: number) => c.querySelector<HTMLInputElement>(`input[aria-label="Numéro de gestion, ligne ${k + 1}"]`)!
/** Le message rouge sous la ligne k (refus de la ligne entiere), ou null. */
const erreurDe = (c: HTMLElement, k: number) => {
  const suivante = rangees(c)[k]!.nextElementSibling
  return suivante?.classList.contains('rig-eg-ligne-erreur') ? suivante.textContent : null
}

async function ouvrirParLot(pont: ReturnType<typeof installerFauxPont>, d = dca) {
  const r = render(<EcranGenere descripteur={d} />)
  await waitFor(() => expect(appelsA(pont, 'EcranGenere.Lignes').length).toBeGreaterThan(0))
  fireEvent.click(bouton(r.container, 'Par lot'))
  return r.container
}
function coller(c: HTMLElement, texte: string) {
  fireEvent.change(c.querySelector('textarea[aria-label="Liste à coller"]')!, { target: { value: texte } })
  fireEvent.click(bouton(c, 'Ajouter au lot'))
}
const saisirCommun = (c: HTMLElement, libelle: string, valeur: string) =>
  fireEvent.change(c.querySelector(`section[aria-label="Champs communs du lot"] input[aria-label="${libelle}"]`)!, { target: { value: valeur } })

describe('Saisie par lot : une grille, une ligne par dossier, l’écrivain de la saisie unitaire ligne par ligne', () => {
  it('cinq numéros collés et une date commune : quatre écrits, le cinquième reste en rouge avec son message ; corrigé, lui seul repart et s’écrit', async () => {
    const pont = installerFauxPont({ 'EcranGenere.Lignes': () => base(), 'EcranGenere.Lot': ecrivain() })
    const c = await ouvrirParLot(pont)
    // Le numero est PAR LIGNE (la premiere etape) ; les exercices sont communs : leurs champs sont en tete, pas dans la grille.
    expect([...c.querySelectorAll('table[aria-label="Lignes du lot"] thead th')].map((th) => th.textContent)).toEqual(['#', 'Numéro de gestion', 'Résultat', ''])
    expect(c.querySelector('section[aria-label="Champs communs du lot"] input[aria-label="Date d\'arrivée"]')).not.toBeNull()
    coller(c, '2001B26001\n2001B26002\r\n2001B26003\n\n2001B26004\n2001B26099\n2001B26001')
    expect(rangees(c)).toHaveLength(5)                                  // le doublon n'est pas ajoute
    expect(annonce(c)).toBe('5 lignes ajoutées au lot ; 1 doublon ignoré.')
    saisirCommun(c, 'Date de clôture', '2025-12-31')
    saisirCommun(c, 'Date d\'arrivée', '2026-11-02')
    fireEvent.click(bouton(c, 'Valider le lot'))
    await waitFor(() => expect(etatDe(c, 0)).toBe('ecrite'))
    const [, code, groupe, type, nom, communes, lignes, verifier] = appelsA(pont, 'EcranGenere.Lot')[0]!
    expect([code, groupe, type, nom, verifier]).toEqual(['PROC_DCA', 'Guichet', 'Creer', null, false])
    expect(communes).toEqual({ 'Exercices › Date de clôture': '2025-12-31', 'Exercices › Date d\'arrivée': '2026-11-02' })
    expect((lignes as LigneEnvoyee[]).map((l) => l.valeurs)).toEqual(
      ['2001B26001', '2001B26002', '2001B26003', '2001B26004', '2001B26099'].map((n) => ({ 'Dossier RCS › Numéro de gestion': n })))
    expect([0, 1, 2, 3, 4].map((k) => etatDe(c, k))).toEqual(['ecrite', 'ecrite', 'ecrite', 'ecrite', 'refusee'])
    expect(erreurDe(c, 4)).toBe('Aucun dossier RCS ne porte le numéro « 2001B26099 » dans la base du greffe.')
    expect(rangees(c)[4]!.classList.contains('rig-eg-ligne--erreur')).toBe(true)
    expect(numeroDe(c, 0).disabled).toBe(true)                          // une ligne ecrite est verrouillee
    expect(annonce(c)).toContain('Valider le lot : 4 lignes écrites ; 1 ligne refusée, en rouge.')
    expect(appelsA(pont, 'EcranGenere.Lignes').length).toBe(2)          // la liste du greffe est relue apres les ecritures
    // Corrigee : son rouge s'efface ; relancee, SEULE elle repart, et s'ecrit.
    fireEvent.change(numeroDe(c, 4), { target: { value: '2001B26005' } })
    expect(etatDe(c, 4)).toBe('a-valider')
    expect(erreurDe(c, 4)).toBeNull()
    fireEvent.click(bouton(c, 'Valider le lot'))
    await waitFor(() => expect(etatDe(c, 4)).toBe('ecrite'))
    const relance = appelsA(pont, 'EcranGenere.Lot')[1]![6] as LigneEnvoyee[]
    expect(relance.map((l) => l.valeurs['Dossier RCS › Numéro de gestion'])).toEqual(['2001B26005'])
    expect(annonce(c)).toBe('Valider le lot : 1 ligne écrite.')
  })

  // Lot 52 du plan-0b5d53ce (12/12/2026, refus du chef) : une ligne rouge corrigée puis revalidée doit rejoindre LA MÊME demande mère et la même
  // facture (RIG v2 : une mère CINSM et une facture pour toute la grille, PROC_CINSM.cs:382-438). Le pont tirait un identifiant à chaque clic
  // (Pont/EcranGenere.cs:89, Guid.NewGuid) : la ligne corrigée partait dans un nouveau lot. L'écran tient l'identifiant du lot et dit au serveur
  // si l'envoi ferme le lot (aucune ligne retenue en rouge à l'écran) ; un lot fermé, toutes ses lignes écrites, le suivant a un autre identifiant.
  it('une ligne corrigée puis revalidée reste du même lot ; le lot ne se ferme qu’avec sa dernière ligne écrite ; puis un nouveau lot', async () => {
    const pont = installerFauxPont({ 'EcranGenere.Lignes': () => base(), 'EcranGenere.Lot': ecrivain() })
    const c = await ouvrirParLot(pont)
    coller(c, '2001B26001\n2001B2600X\n2001B26003')
    saisirCommun(c, 'Date d\'arrivée', '2026-11-02')
    fireEvent.click(bouton(c, 'Valider le lot'))
    await waitFor(() => expect(etatDe(c, 2)).toBe('ecrite'))
    // 1er envoi : la ligne 2 (format faux) est retenue en rouge à l'écran -- l'envoi ne ferme pas le lot.
    const [premier] = appelsA(pont, 'EcranGenere.Lot').map((x) => [x[8], x[9]])
    expect(typeof premier![0] === 'string' && (premier![0] as string).length > 0).toBe(true)
    expect(premier![1]).toBe(false)
    // Corrigée sur un numéro que l'écrivain refuse : l'envoi ferme le lot (plus rien retenu), même identifiant ; la ligne est refusée.
    fireEvent.change(numeroDe(c, 1), { target: { value: '2001B26099' } })
    fireEvent.click(bouton(c, 'Valider le lot'))
    await waitFor(() => expect(etatDe(c, 1)).toBe('refusee'))
    // Corrigée encore : écrite, toujours du même lot -- la dernière ligne du lot le ferme.
    fireEvent.change(numeroDe(c, 1), { target: { value: '2001B26002' } })
    fireEvent.click(bouton(c, 'Valider le lot'))
    await waitFor(() => expect(etatDe(c, 1)).toBe('ecrite'))
    // Jumeau : le lot fermé, une nouvelle ligne part dans un AUTRE lot.
    coller(c, '2001B26007')
    fireEvent.click(bouton(c, 'Valider le lot'))
    await waitFor(() => expect(etatDe(c, 3)).toBe('ecrite'))
    const envois = appelsA(pont, 'EcranGenere.Lot').map((x) => ({ identifiant: x[8], fin: x[9] }))
    expect(envois.map((e) => e.fin)).toEqual([false, true, true, true])
    expect(envois.slice(1, 3).map((e) => e.identifiant)).toEqual([premier![0], premier![0]])
    expect(envois[3]!.identifiant).not.toBe(premier![0])
  })

  it('un refus de l’écrivain qui nomme le champ de la ligne : la cellule en rouge avec son message ; jumeau : les autres lignes s’écrivent', async () => {
    const pont = installerFauxPont({ 'EcranGenere.Lignes': () => base(), 'EcranGenere.Lot': ecrivain() })
    const c = await ouvrirParLot(pont)
    coller(c, '2001B26098;2001B26001')
    saisirCommun(c, 'Date d\'arrivée', '2026-11-02')
    fireEvent.click(bouton(c, 'Valider le lot'))
    await waitFor(() => expect(etatDe(c, 1)).toBe('ecrite'))
    expect(etatDe(c, 0)).toBe('refusee')
    expect(numeroDe(c, 0).getAttribute('aria-invalid')).toBe('true')
    expect(numeroDe(c, 0).closest('td')!.querySelector('.rig-saisie-champ__erreur')!.textContent).toBe('Dossier radié.')
    expect(erreurDe(c, 0)).toBeNull()                                   // nomme sur le champ, pas en double sur la ligne
    // Rouge sur SON champ, pas la ligne entiere (demande d'origine du lot 2) : la rangee n'est pas teintee ; jumeau ci-dessus, un refus
    // sans champ (2001B26099) la teinte.
    expect(rangees(c)[0]!.classList.contains('rig-eg-ligne--erreur')).toBe(false)
    expect(numeroDe(c, 0).closest('td')!.classList.contains('rig-eg-parlot__cellule--erreur')).toBe(true)
  })

  it('les contrôles de la saisie unitaire avant l’envoi : un numéro au format faux reste en rouge et ne part pas ; jumeau : les autres partent', async () => {
    const pont = installerFauxPont({ 'EcranGenere.Lignes': () => base(), 'EcranGenere.Lot': ecrivain() })
    const c = await ouvrirParLot(pont)
    coller(c, '2001B26001\n2001B2600X')
    saisirCommun(c, 'Date d\'arrivée', '2026-11-02')
    fireEvent.click(bouton(c, 'Valider le lot'))
    await waitFor(() => expect(etatDe(c, 0)).toBe('ecrite'))
    expect(etatDe(c, 1)).toBe('refusee')
    expect(numeroDe(c, 1).closest('td')!.querySelector('.rig-saisie-champ__erreur')!.textContent).toBe(NUMERO_INVALIDE)
    expect(rangees(c)[1]!.classList.contains('rig-eg-ligne--erreur')).toBe(false)        // le champ, pas la ligne
    expect((appelsA(pont, 'EcranGenere.Lot')[0]![6] as LigneEnvoyee[]).map((l) => l.valeurs['Dossier RCS › Numéro de gestion'])).toEqual(['2001B26001'])
    expect(annonce(c)).toBe('Refus Valider le lot : 1 ligne écrite ; 1 ligne à corriger, en rouge, non envoyée.')
  })

  it('une étape obligatoire toute commune laissée vide : en rouge en tête, rien n’est envoyé ; jumeau : remplie, le lot part', async () => {
    const pont = installerFauxPont({ 'EcranGenere.Lignes': () => base(), 'EcranGenere.Lot': ecrivain() })
    const c = await ouvrirParLot(pont)
    coller(c, '2001B26001')
    fireEvent.click(bouton(c, 'Valider le lot'))
    expect(c.querySelector('section[aria-label="Exercices"]')!.classList.contains('rig-eg-section--erreur')).toBe(true)
    expect(annonce(c)).toBe('Refus Valider le lot : 1 champ commun à corriger, en rouge : rien n’est envoyé.')
    expect(appelsA(pont, 'EcranGenere.Lot')).toHaveLength(0)
    saisirCommun(c, 'Date d\'arrivée', '2026-11-02')
    fireEvent.click(bouton(c, 'Valider le lot'))
    await waitFor(() => expect(appelsA(pont, 'EcranGenere.Lot')).toHaveLength(1))
  })

  it('« Vérifier » : chaque ligne passe les contrôles de l’écrivain sans rien écrire ; la ligne refusée est en rouge', async () => {
    const pont = installerFauxPont({ 'EcranGenere.Lignes': () => base(), 'EcranGenere.Lot': ecrivain(true) })
    const c = await ouvrirParLot(pont)
    coller(c, '2001B26001\n2001B26099')
    saisirCommun(c, 'Date d\'arrivée', '2026-11-02')
    fireEvent.click(bouton(c, 'Vérifier'))
    await waitFor(() => expect(etatDe(c, 0)).toBe('verifiee'))
    expect(appelsA(pont, 'EcranGenere.Lot')[0]![7]).toBe(true)
    expect(etatDe(c, 1)).toBe('refusee')
    expect(annonce(c)).toContain('Vérifier : 1 ligne passe les contrôles ; 1 ligne refusée, en rouge. Rien n’est écrit.')
    expect(appelsA(pont, 'EcranGenere.Lignes').length).toBe(1)          // rien d'ecrit : la liste n'est pas relue
  })

  it('les lignes cochées de la liste du greffe : le numéro de gestion qu’elles montrent ; une ligne qui n’en montre pas est à compléter', async () => {
    const lignes: LigneEcranVue[] = [
      { nom: 'ALPHA SARL · 2001B26001', precisions: 'Exercice 2025', groupe: 'Guichet', etat: 'AFaire', faites: [], id: '11' },
      { nom: 'BETA SAS · SIREN 900 300 002', precisions: '', groupe: 'Guichet', etat: 'AFaire', faites: [], id: '12' },
    ]
    const pont = installerFauxPont({ 'EcranGenere.Lignes': () => base(lignes), 'EcranGenere.Lot': ecrivain() })
    const c = await ouvrirParLot(pont)
    await waitFor(() => expect(c.querySelector('input[aria-label="Cocher BETA SAS · SIREN 900 300 002"]')).not.toBeNull())
    fireEvent.click(c.querySelector('input[aria-label="Cocher ALPHA SARL · 2001B26001"]')!)
    fireEvent.click(c.querySelector('input[aria-label="Cocher BETA SAS · SIREN 900 300 002"]')!)
    fireEvent.click(bouton(c, 'Ajouter les lignes cochées au lot'))
    expect(rangees(c)).toHaveLength(2)
    expect(numeroDe(c, 0).value).toBe('2001B26001')
    expect(numeroDe(c, 1).value).toBe('')
    expect(rangees(c)[1]!.querySelector('.rig-eg-parlot__repere')!.textContent).toBe('BETA SAS · SIREN 900 300 002')
    saisirCommun(c, 'Date d\'arrivée', '2026-11-02')
    fireEvent.click(bouton(c, 'Valider le lot'))
    await waitFor(() => expect(etatDe(c, 0)).toBe('ecrite'))
    expect(numeroDe(c, 1).closest('td')!.querySelector('.rig-saisie-champ__erreur')!.textContent).toBe('« Numéro de gestion » est obligatoire.')
  })

  // La liste du greffe se filtre et se coche en entier (plan-d19f5870, lot 7 : le garde-fou de regles.test.ts l'a trouvee sans filtre).
  it('la liste du greffe se filtre : une ligne cochée puis masquée quitte la sélection et n’entre pas au lot ; Copier et Exporter suivent', async () => {
    const lignes: LigneEcranVue[] = [
      { nom: 'ALPHA SARL · 2001B26001', precisions: 'Exercice 2025', groupe: 'Guichet', etat: 'AFaire', faites: [], id: '11' },
      { nom: 'BETA SAS · 2001B26002', precisions: 'Exercice 2025', groupe: 'Guichet', etat: 'AFaire', faites: [], id: '12' },
    ]
    const pont = installerFauxPont({ 'EcranGenere.Lignes': () => base(lignes), 'EcranGenere.Lot': ecrivain() })
    const c = await ouvrirParLot(pont)
    await waitFor(() => expect(c.querySelector('input[aria-label="Cocher BETA SAS · 2001B26002"]')).not.toBeNull())
    fireEvent.click(c.querySelector('input[aria-label="Tout cocher"]')!)
    const barre = () => c.querySelector('[role=toolbar][aria-label="Actions sur la sélection"]')!
    expect(barre().querySelector('.rig-lm-selection__nombre')!.textContent).toBe('2')
    expect([...barre().querySelectorAll('.rig-lm-selection__action')].map((b) => b.textContent))
      .toEqual(['Ajouter les lignes cochées au lot', 'Copier', 'Exporter'])
    fireEvent.change(c.querySelector('input[aria-label="Rechercher…"]')!, { target: { value: 'alpha' } })
    await waitFor(() => expect(c.querySelector('input[aria-label="Cocher BETA SAS · 2001B26002"]')).toBeNull())
    await waitFor(() => expect(barre().querySelector('.rig-lm-selection__nombre')!.textContent).toBe('1'))
    fireEvent.click(bouton(c, 'Ajouter les lignes cochées au lot'))
    expect(rangees(c)).toHaveLength(1)
    expect(numeroDe(c, 0).value).toBe('2001B26001')
  })

  it('sans base (démonstration) : rien n’est envoyé, le lot reste ; un descripteur qui refuse le lot n’offre pas « Par lot »', async () => {
    const pont = installerFauxPont({ 'EcranGenere.Lignes': () => ({ ...base(), mode: 'exemple', exemples: ['Guichet'] }), 'EcranGenere.Lot': ecrivain() })
    const c = await ouvrirParLot(pont)
    coller(c, '2001B26001')
    saisirCommun(c, 'Date d\'arrivée', '2026-11-02')
    fireEvent.click(bouton(c, 'Valider le lot'))
    expect(appelsA(pont, 'EcranGenere.Lot')).toHaveLength(0)
    expect(annonce(c)).toContain('Démonstration')
    expect(rangees(c)).toHaveLength(1)
    cleanup()
    const { container } = render(<EcranGenere descripteur={{ ...dca, parLot: false }} />)
    await waitFor(() => expect(container.querySelector('[data-forme="Saisie"]')).not.toBeNull())
    expect([...container.querySelectorAll('button')].some((b) => b.textContent === 'Par lot')).toBe(false)
  })

  it('le collage et les champs par ligne : une valeur par ligne ou séparées ; plusieurs champs, une tabulation ou « ; » ; le descripteur les nomme', () => {
    expect(lireCollage('2001B26001, 2001B26002\n\n2001B26003\t2001B26004', 1)).toEqual([['2001B26001'], ['2001B26002'], ['2001B26003'], ['2001B26004']])
    expect(lireCollage('2001B26001\t31/12/2025\n2001B26002;30/06/2025', 2)).toEqual([['2001B26001', '31/12/2025'], ['2001B26002', '30/06/2025']])
    expect(champsParLigne(dca).map((x) => x.cle)).toEqual(['Dossier RCS › Numéro de gestion'])
    expect(champsParLigne({ ...dca, champsParLigne: ['Dossier RCS › Numéro de gestion', 'Exercices › Date de clôture'] }).map((x) => x.cle))
      .toEqual(['Dossier RCS › Numéro de gestion', 'Exercices › Date de clôture'])
  })

  it('les étapes communes facultatives sont repliées sous la grille à portée ; un refus qui en nomme un champ les ouvre, le champ en rouge', async () => {
    // Comme le vrai PROC_DCA : Pieces jointes et Facturation sont facultatives, et longues -- depliees, elles poussaient la liste a
    // coller et la grille a 1 350 px du haut (capture du bureau cache, 03/12/2026).
    const avecFacturation: DescripteurEcranVue = { ...dca, marches: [...dca.marches.slice(0, 2),
      { titre: 'Facturation', consigne: '', obligatoire: false, champs: [champ('Client à facturer'), champ('Articles', 'Zone')] }] }
    const refusClient = () => ({ lignes: [{ cle: 'L1', resultat: { fait: false, sansEcrivain: false, ids: [], message: '« Facturation › Client à facturer » : Le client X est en sommeil.',
      erreurs: [{ champ: 'Facturation › Client à facturer', message: 'Le client X est en sommeil.' }] } }] })
    const pont = installerFauxPont({ 'EcranGenere.Lignes': () => base(), 'EcranGenere.Lot': refusClient })
    const c = await ouvrirParLot(pont, avecFacturation)
    const replie = c.querySelector<HTMLDetailsElement>('section[aria-label="Champs communs du lot"] details')!
    expect(replie.open).toBe(false)
    expect(replie.querySelector('summary')!.textContent).toBe('Champs communs facultatifs : Facturation')
    expect(replie.querySelector('section[aria-label="Facturation"]')).not.toBeNull()
    expect(c.querySelector('section[aria-label="Exercices"]')!.closest('details')).toBeNull()      // obligatoire : toujours a la vue
    coller(c, '2001B26001')
    saisirCommun(c, 'Date d\'arrivée', '2026-11-02')
    fireEvent.click(bouton(c, 'Valider le lot'))
    await waitFor(() => expect(etatDe(c, 0)).toBe('refusee'))
    expect(replie.open).toBe(true)                                                                 // jumeau : le rouge l'ouvre
    expect(c.querySelector('input[aria-label="Client à facturer"]')!.getAttribute('aria-invalid')).toBe('true')
    expect(erreurDe(c, 0)).toBe('« Facturation › Client à facturer » : Le client X est en sommeil.')
  })

  it('plusieurs champs par ligne : collés en colonnes, la date jj/mm/aaaa devient celle du champ date ; la date commune reste en tête', async () => {
    const pont = installerFauxPont({ 'EcranGenere.Lignes': () => base(), 'EcranGenere.Lot': ecrivain() })
    const c = await ouvrirParLot(pont, { ...dca, champsParLigne: ['Dossier RCS › Numéro de gestion', 'Exercices › Date de clôture'] })
    coller(c, '2001B26001\t31/12/2025\n2001B26002;30/06/2025')
    expect(c.querySelector<HTMLInputElement>('input[aria-label="Date de clôture, ligne 2"]')!.value).toBe('2025-06-30')
    expect(c.querySelector('section[aria-label="Champs communs du lot"] input[aria-label="Date de clôture"]')).toBeNull()
    saisirCommun(c, 'Date d\'arrivée', '2026-11-02')
    fireEvent.click(bouton(c, 'Valider le lot'))
    await waitFor(() => expect(appelsA(pont, 'EcranGenere.Lot')).toHaveLength(1))
    expect((appelsA(pont, 'EcranGenere.Lot')[0]![6] as LigneEnvoyee[])[1]!.valeurs)
      .toEqual({ 'Dossier RCS › Numéro de gestion': '2001B26002', 'Exercices › Date de clôture': '2025-06-30' })
  })
})

// UN CHAMP PAR LIGNE QUE SA CASE COMMUNE MASQUE (lot 56 du plan-0b5d53ce, 12/12/2026) : comme « Modification d'une société » (PROC_MB1,
// Pont/EcransGeneres/Formalites.cs), la nouvelle dénomination est par ligne mais ne vaut que si la case DENO, commune, est cochée. Mesure sur le
// bureau caché (copie de dev, MB1 de capital par lot) : chaque ligne refusée « « Nouvelle dénomination » est obligatoire. » sans DENO cochée.
describe('Saisie par lot : un champ par ligne masqué par sa case (visibleSi) ne s’exige pas', () => {
  const mb1: DescripteurEcranVue = {
    ...dca, code: 'PROC_MB1', titre: 'Modification d’une société', valider: 'Valider la modification',
    marches: [
      { titre: 'Demande reçue', consigne: '', obligatoire: true, champs: [champ('N° de la demande', 'Texte', { obligatoire: true })] },
      { titre: 'Capital', consigne: '', obligatoire: false, champs: [champ('Modification du capital (CAPI)', 'Case'), champ('Nouveau capital', 'Texte', { visibleSi: 'Modification du capital (CAPI)' })] },
      { titre: 'Dénomination', consigne: '', obligatoire: false, champs: [champ('Modification de la dénomination (DENO)', 'Case'),
        champ('Nouvelle dénomination', 'Texte', { obligatoire: true, visibleSi: 'Modification de la dénomination (DENO)' })] },
    ],
    champsParLigne: ['Demande reçue › N° de la demande', 'Dénomination › Nouvelle dénomination'],
  }
  const cocherCommun = (c: HTMLElement, libelle: string) =>
    fireEvent.click(c.querySelector(`section[aria-label="Champs communs du lot"] input[type="checkbox"][aria-label="${libelle}"]`)!)
  const lot = () => ({ lignes: [] as unknown[] })
  const ecrit = (_c: unknown, _g: unknown, _t: unknown, _n: unknown, _co: unknown, lignes: unknown) => ({
    ...lot(), lignes: (lignes as LigneEnvoyee[]).map((l) => ({ cle: l.cle, resultat: { fait: true, sansEcrivain: false, ids: [], message: 'Modification enregistrée.' } })),
  })

  it('DENO non cochée : la dénomination vide de chaque ligne ne bloque pas, le lot part ; jumeau : DENO cochée, elle est exigée sur chaque ligne', async () => {
    const pont = installerFauxPont({ 'EcranGenere.Lignes': () => base(), 'EcranGenere.Lot': ecrit })
    const c = await ouvrirParLot(pont, mb1)
    coller(c, 'D2634656005\nD2634656006')
    cocherCommun(c, 'Modification du capital (CAPI)')
    fireEvent.click(bouton(c, 'Valider le lot'))
    await waitFor(() => expect(etatDe(c, 0)).toBe('ecrite'))
    expect([etatDe(c, 0), etatDe(c, 1)]).toEqual(['ecrite', 'ecrite'])
    expect(appelsA(pont, 'EcranGenere.Lot')).toHaveLength(1)
    // Le jumeau : DENO cochée, la dénomination de chaque ligne est exigée avant l'envoi -- sa cellule en rouge, rien ne part.
    coller(c, 'D2634656007')
    cocherCommun(c, 'Modification de la dénomination (DENO)')
    fireEvent.click(bouton(c, 'Valider le lot'))
    await waitFor(() => expect(etatDe(c, 2)).toBe('refusee'))
    expect(c.querySelector('input[aria-label="Nouvelle dénomination, ligne 3"]')!.getAttribute('aria-invalid')).toBe('true')
    expect(appelsA(pont, 'EcranGenere.Lot')).toHaveLength(1)
  })
})
