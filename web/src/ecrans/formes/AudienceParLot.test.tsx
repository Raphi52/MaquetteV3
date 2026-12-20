// UNE AUDIENCE PAR LOT ET EN ROUGE (lot 16 du plan-0b5d53ce, 04/12/2026 ; FormeAudience.tsx). Plusieurs affaires cochees partent par la
// route des lots (EcranGenere.Lot), une par ligne, apres les controles de la selection entiere (EcranGenere.Verifier) : une affaire que
// ces controles refusent reste en rouge, hors du lot ; une affaire refusee DANS le lot passe en rouge avec son message, les autres sont
// ecrites. Un parametre que l'ecrivain refuse passe en rouge sous son champ. Une seule affaire : le geste unitaire. Le faux pont joue le
// C# ; les ecritures ligne par ligne sont prouvees par le banc EcransGeneresBaseCheck (section 3 (g), PROC_RETAUD.gestes).

import { afterEach, describe, expect, it } from 'vitest'
import { cleanup, fireEvent, render, waitFor } from '@testing-library/react'
import { EcranGenere } from '../EcranGenere'
import type { ChampEcranVue, DescripteurEcranVue, LigneEcranVue } from '../../plan/types'
import { installerFauxPont, retirerFauxPont, type FauxPont } from '../../test/faux-pont'

afterEach(() => { cleanup(); retirerFauxPont() })

const champ = (libelle: string, type: ChampEcranVue['type'] = 'Texte'): ChampEcranVue => ({ libelle, type, options: [] })

// Le descripteur de PROC_RETAUD (Pont/EcransGeneres/Surveiller.cs), reduit a ce que le test lit.
const retour: DescripteurEcranVue = {
  code: 'PROC_RETAUD', titre: 'Retour d\'audience', forme: 'Audience', sujet: 'affaires d\'audience', recherche: 'Rechercher…', criteres: [],
  valider: 'Saisir les décisions', gestes: ['Renvoyer'], rang: 1,
  etats: [{ code: 'AFaire', libelle: 'À traiter', icone: 'a-traiter' }],
  groupes: ['Audience'], marches: [], sections: [], colonnes: [], lignes: [],
  parametres: [champ('Date de l\'audience', 'Date'), champ('Résultat')],
}
const affaire = (n: number): LigneEcranVue =>
  ({ nom: `AFFAIRE ${n}`, precisions: `Rôle 2026J1700${n}`, groupe: 'Audience', etat: 'AFaire', faites: [], id: `170051${n}` })
const base = { mode: 'base', message: null, greffe: '9201', lignes: [affaire(1), affaire(2), affaire(3)], exemples: [] }
const verrou = 'Instance bloquée (D2617008010), demande "En cours" : MPCS par BANC RETAUD'
const incompatible = 'Le code plumitif « R17 » n\'est pas compatible avec le type d\'instance du rôle 2026J17003.'

const rangee = (c: HTMLElement, nom: string) => [...c.querySelectorAll('tr')].find((tr) => tr.querySelector('.rig-lm-identite__nom')?.textContent === nom)!
const enRouge = (c: HTMLElement, nom: string) => rangee(c, nom).classList.contains('rig-eg-ligne--erreur')
const bouton = (c: HTMLElement, texte: string) => [...c.querySelectorAll('button')].find((b) => b.textContent === texte)!
const appelsA = (pont: FauxPont, nom: string) => pont.appels.mock.calls.filter((x) => x[0] === nom)
const saisieDe = (c: HTMLElement, libelle: string) => c.querySelector<HTMLInputElement>(`input[aria-label="${libelle}"]`)!

async function ouvrir(reponses: Parameters<typeof installerFauxPont>[0]) {
  const pont = installerFauxPont({ 'EcranGenere.Lignes': () => base, 'EcranGenere.Chercher': () => base, ...reponses })
  const { container } = render(<EcranGenere descripteur={retour} />)
  await waitFor(() => expect(container.querySelectorAll('tbody input[type="checkbox"]')).toHaveLength(3))
  fireEvent.change(saisieDe(container, 'Résultat'), { target: { value: 'R17' } })
  return { pont, c: container }
}

describe('Audience : plusieurs affaires cochées se traitent par lot, chacune avec son résultat', () => {
  it('une affaire tenue sort du lot en rouge ; dans le lot, une refusée en rouge, l’autre écrite', async () => {
    let verifications = 0
    const { pont, c } = await ouvrir({
      // Les controles de la selection : 1700512 est tenue ; rejoues sans elle, ils passent.
      'EcranGenere.Verifier': () => (++verifications === 1
        ? { fait: false, message: `Certaines instances sont bloquées, décochez-les pour travailler sur les autres : ${verrou}`, sansEcrivain: false,
            ids: [], erreurs: [{ champ: '', message: verrou, id: '1700512' }] }
        : { fait: false, message: 'Contrôles passés : rien n’est écrit.', sansEcrivain: false, ids: [], controlesPasses: true }),
      'EcranGenere.Lot': () => ({ lignes: [
        { cle: '1700511', resultat: { fait: true, message: '1 affaire renvoyée.', sansEcrivain: false, ids: ['1700511'] } },
        { cle: '1700513', resultat: { fait: false, message: incompatible, sansEcrivain: false, ids: [], erreurs: [{ champ: '', message: incompatible, id: '1700513' }] } },
      ] }),
    })
    for (const cb of c.querySelectorAll<HTMLInputElement>('tbody input[type="checkbox"]')) fireEvent.click(cb)
    fireEvent.click(bouton(c, 'Renvoyer'))
    await waitFor(() => expect(appelsA(pont, 'EcranGenere.Lot')).toHaveLength(1))
    // Deux verifications (la selection, puis sans l'affaire tenue), aucun geste unitaire ; le lot ne porte que 1700511 et 1700513.
    expect(appelsA(pont, 'EcranGenere.Verifier').map((x) => x[5])).toEqual([['1700511', '1700512', '1700513'], ['1700511', '1700513']])
    expect(appelsA(pont, 'EcranGenere.Geste')).toHaveLength(0)
    const [, code, groupe, type, nom, communes, lignes] = appelsA(pont, 'EcranGenere.Lot')[0]!
    expect([code, groupe, type, nom]).toEqual(['PROC_RETAUD', 'Audience', 'Decider', 'Renvoyer'])
    expect(communes).toEqual({ 'Résultat': 'R17' })
    expect(lignes).toEqual([{ cle: '1700511', ids: ['1700511'], valeurs: {} }, { cle: '1700513', ids: ['1700513'], valeurs: {} }])
    // Le resultat ligne par ligne : la tenue et la refusee en rouge avec leur message, l'ecrite non.
    await waitFor(() => expect(enRouge(c, 'AFFAIRE 2')).toBe(true))
    expect(rangee(c, 'AFFAIRE 2').nextElementSibling?.textContent).toBe(verrou)
    expect(enRouge(c, 'AFFAIRE 3')).toBe(true)
    expect(rangee(c, 'AFFAIRE 3').nextElementSibling?.textContent).toBe(incompatible)
    expect(enRouge(c, 'AFFAIRE 1')).toBe(false)
    expect(c.textContent).toContain('« Renvoyer » : 1 affaire traitée ; 2 affaires refusées, en rouge')
    expect(c.textContent).toContain('À corriger : 2')
  })

  it('un paramètre refusé par les contrôles de la sélection : en rouge sous le champ, aucun lot ne part', async () => {
    const message = 'Le code plumitif « R17 » n\'est pas utilisable en saisie dans la base du greffe.'
    const { pont, c } = await ouvrir({
      'EcranGenere.Verifier': () => ({ fait: false, message, sansEcrivain: false, ids: [], erreurs: [{ champ: 'Résultat', message }] }),
    })
    for (const cb of c.querySelectorAll<HTMLInputElement>('tbody input[type="checkbox"]')) fireEvent.click(cb)
    fireEvent.click(bouton(c, 'Renvoyer'))
    await waitFor(() => expect(saisieDe(c, 'Résultat').getAttribute('aria-invalid')).toBe('true'))
    expect(c.querySelector(`#${CSS.escape(saisieDe(c, 'Résultat').getAttribute('aria-describedby')!)}`)?.textContent).toBe(message)
    expect(appelsA(pont, 'EcranGenere.Lot')).toHaveLength(0)
    expect(enRouge(c, 'AFFAIRE 1')).toBe(false)
  })

  it('jumeau : une seule affaire part en geste unitaire, sans lot ni vérification', async () => {
    const { pont, c } = await ouvrir({
      'EcranGenere.Geste': () => ({ fait: true, message: '1 affaire renvoyée.', sansEcrivain: false, ids: ['1700511'] }),
    })
    fireEvent.click(c.querySelectorAll<HTMLInputElement>('tbody input[type="checkbox"]')[0]!)
    fireEvent.click(bouton(c, 'Renvoyer'))
    await waitFor(() => expect(appelsA(pont, 'EcranGenere.Geste')).toHaveLength(1))
    expect(appelsA(pont, 'EcranGenere.Lot')).toHaveLength(0)
    expect(appelsA(pont, 'EcranGenere.Verifier')).toHaveLength(0)
    await waitFor(() => expect(c.textContent).toContain('1 affaire renvoyée.'))
  })
})

// LE PARAMETRE EXIGE, AVANT L'ENVOI (repasse du lot 46, demande d'origine du lot 1) : comme « Convocations » (PROC_GCONV, Surveiller.cs) dont
// RIG v2 exige l'huissier (OPE_CITATIONS.cs:276), un parametre exige vide passe en rouge sous son champ, l'agent y est amene, et RIEN ne part
// a l'ecrivain ; jumeau : rempli, le geste part.
describe('Audience : un paramètre exigé vide est rouge avant l’envoi', () => {
  const convocations: DescripteurEcranVue = { ...retour, code: 'PROC_GCONV', titre: 'Convocations', gestes: [], valider: 'Citer par huissier',
    parametres: [champ("Date de l'audience", 'Date'), { ...champ('Huissier'), obligatoire: true }] }
  async function citer(huissier: string) {
    const pont = installerFauxPont({ 'EcranGenere.Lignes': () => base, 'EcranGenere.Chercher': () => base,
      'EcranGenere.Geste': () => ({ fait: true, message: '1 instance citée.', sansEcrivain: false, ids: ['1700511'] }) })
    const { container: c } = render(<EcranGenere descripteur={convocations} />)
    await waitFor(() => expect(c.querySelectorAll('tbody input[type="checkbox"]')).toHaveLength(3))
    if (huissier) fireEvent.change(saisieDe(c, 'Huissier'), { target: { value: huissier } })
    fireEvent.click(c.querySelector<HTMLInputElement>('tbody input[type="checkbox"]')!)
    fireEvent.click(bouton(c, 'Citer par huissier'))
    return { pont, c }
  }

  it('l’huissier vide : rouge sous son champ, l’agent y est amené, rien n’est envoyé', async () => {
    const { pont, c } = await citer('')
    const h = saisieDe(c, 'Huissier')
    expect(h.getAttribute('aria-invalid')).toBe('true')
    expect(c.querySelector(`#${CSS.escape(h.getAttribute('aria-describedby')!)}`)?.textContent).toBe('« Huissier » est obligatoire.')
    await waitFor(() => expect(document.activeElement).toBe(h))
    expect(appelsA(pont, 'EcranGenere.Geste')).toHaveLength(0)
    expect(c.querySelector('[role="alert"]')!.textContent).toContain('1 erreur à corriger, en rouge : rien n’est envoyé.')
  })

  it('jumeau : l’huissier saisi, le geste part', async () => {
    const { pont, c } = await citer('DUPONT')
    await waitFor(() => expect(appelsA(pont, 'EcranGenere.Geste')).toHaveLength(1))
    expect(saisieDe(c, 'Huissier').getAttribute('aria-invalid')).toBeNull()
  })
})

// LA SYNTHESE DIT L'AUDIENCE CHOISIE AU FORMAT DE L'APPLI (lot 55 du plan-0b5d53ce, 12/12/2026) : la date du champ (aaaa-mm-jj, la valeur
// d'un <input type="date">) s'affichait telle quelle (« audience 2026-05-20 » dans Composition) ; elle se lit en jj/mm/aaaa, comme les
// cellules d'une liste (FormeReferentiel.lisible), et une case cochee se lit par son libelle.
describe('Audience : la synthèse montre la date choisie en jj/mm/aaaa', () => {
  it('« audience 20/05/2026 », jamais la valeur brute 2026-05-20', async () => {
    const composition: DescripteurEcranVue = { ...retour, code: 'PROC_COMPO', titre: 'Composition', gestes: [], valider: 'Valider',
      parametres: [champ("Date de l'audience", 'Date'), champ('Chambre'), champ('Avec la composition', 'Case')] }
    installerFauxPont({ 'EcranGenere.Lignes': () => base, 'EcranGenere.Chercher': () => base })
    const { container: c } = render(<EcranGenere descripteur={composition} />)
    await waitFor(() => expect(c.querySelectorAll('tbody input[type="checkbox"]')).toHaveLength(3))
    fireEvent.change(saisieDe(c, "Date de l'audience"), { target: { value: '2026-05-20' } })
    fireEvent.change(saisieDe(c, 'Chambre'), { target: { value: '1' } })
    fireEvent.click(c.querySelector<HTMLInputElement>('input[type="checkbox"][aria-label="Avec la composition"]')!)
    await waitFor(() => expect(c.textContent).toContain('audience 20/05/2026 · 1 · Avec la composition'))
    expect(c.textContent).not.toContain('2026-05-20')
  })
})

// LES EDITIONS DU GESTE (lot 4 du plan-e9308773, 19/12/2026) : l'impression legale pose la minute de chaque decision ; le geste les rend
// (ResultatGesteVue.editions) et la forme Audience les montre comme la File (TableauEditionsGeste), une minute fabricable avec « Visualiser ».
describe('Audience : les éditions que le geste a mises dans la file s’affichent, avec « Visualiser »', () => {
  const minute = (n: number) => ({ document: `2026J1700${n} MINUTE`, destinataire: 'Document interne', file: '', etat: 'à générer', idEdition: 4451390 + n, produite: true })
  const editionsAffichees = (c: HTMLElement) => [...c.querySelectorAll('table[aria-label="Éditions mises dans la file"] tbody tr')].map((tr) => tr.textContent)

  it('une affaire : la minute du geste unitaire, avec « Visualiser »', async () => {
    const { pont, c } = await ouvrir({
      'EcranGenere.Geste': () => ({ fait: true, message: 'Décision passée « Impression légale effectuée ».', sansEcrivain: false, ids: ['1700511'], editions: [minute(1)] }),
    })
    fireEvent.click(c.querySelectorAll<HTMLInputElement>('tbody input[type="checkbox"]')[0]!)
    fireEvent.click(bouton(c, 'Renvoyer'))
    await waitFor(() => expect(appelsA(pont, 'EcranGenere.Geste')).toHaveLength(1))
    await waitFor(() => expect(editionsAffichees(c)).toEqual(['2026J17001 MINUTEDocument interneimmédiateà générerVisualiser']))
  })

  it('par lot : les minutes des affaires écrites seulement, la refusée n’en pose pas', async () => {
    const { c } = await ouvrir({
      'EcranGenere.Verifier': () => ({ fait: false, message: 'Contrôles passés : rien n’est écrit.', sansEcrivain: false, ids: [], controlesPasses: true }),
      'EcranGenere.Lot': () => ({ lignes: [
        { cle: '1700511', resultat: { fait: true, message: 'ok', sansEcrivain: false, ids: ['1700511'], editions: [minute(1)] } },
        { cle: '1700512', resultat: { fait: true, message: 'ok', sansEcrivain: false, ids: ['1700512'], editions: [minute(2)] } },
        { cle: '1700513', resultat: { fait: false, message: incompatible, sansEcrivain: false, ids: [], erreurs: [{ champ: '', message: incompatible, id: '1700513' }] } },
      ] }),
    })
    for (const cb of c.querySelectorAll<HTMLInputElement>('tbody input[type="checkbox"]')) fireEvent.click(cb)
    fireEvent.click(bouton(c, 'Renvoyer'))
    await waitFor(() => expect(editionsAffichees(c)).toHaveLength(2))
    expect(editionsAffichees(c)).toEqual(['2026J17001 MINUTEDocument interneimmédiateà générerVisualiser', '2026J17002 MINUTEDocument interneimmédiateà générerVisualiser'])
  })
})
