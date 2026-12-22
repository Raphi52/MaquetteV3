// LES FORMES COMMUNES REVIENNENT REMPLIES (plan-faba250a, lot 3, 22/12/2026) : fermer le programme, le rouvrir -- meme sur un autre serveur
// RDS --, et tout est la : les champs, les lignes cochees, l'etape, le mode « Par lot ». Un bloc par forme. Partout les memes promesses :
// ce qui est garde designe les lignes par leur IDENTIFIANT ; une ligne disparue est dite, jamais remplacee par une autre ; une ligne deja
// ecrite ne repart pas ; un geste fait efface la saisie, un geste refuse la garde. (Fiche et Saisie : composants/SaisieGardee.test.tsx.)

import type { ReactElement } from 'react'
import { afterEach, describe, expect, it } from 'vitest'
import { act, cleanup, fireEvent, screen, waitFor } from '@testing-library/react'
import { EcranGenere, type VueLignesEcran } from '../EcranGenere'
import type { ChampEcranVue, DescripteurEcranVue, LigneEcranVue, TypeChampVue } from '../../plan/types'
import { oublierRepliCriteres } from '../../composants/ListeModerne'
import { retirerFauxPont, type FauxPont, type installerFauxPont } from '../../test/faux-pont'
import { programme } from '../../test/programme-rouvert'

afterEach(() => { cleanup(); retirerFauxPont() })

const champ = (libelle: string, type: TypeChampVue = 'Texte', partiel: Partial<ChampEcranVue> = {}): ChampEcranVue =>
  ({ libelle, type, options: [], ...partiel })
const ecran = (forme: DescripteurEcranVue['forme'], partiel: Partial<DescripteurEcranVue> = {}): DescripteurEcranVue => ({
  code: 'PROC_TEST', titre: 'Essai', forme, sujet: 'lignes', recherche: 'Rechercher', criteres: [], valider: 'Valider', rang: 1,
  etats: [{ code: 'AFaire', libelle: 'À faire', icone: 'a-traiter' }, { code: 'Validee', libelle: 'Validée', icone: 'validee' }],
  groupes: ['Table'], marches: [], parametres: [], gestes: [], colonnes: [], sections: [], lignes: [], ...partiel,
})
/** Les lignes portent des noms qu'aucun agent ne tape : les retrouver dans ce qui est garde serait une copie de la base. */
const ligne = (id: string, partiel: Partial<LigneEcranVue> = {}): LigneEcranVue =>
  ({ nom: `LIGNE ${id}`, precisions: `précision ${id}`, groupe: 'Table', etat: 'AFaire', faites: [], id: `id-${id}`, ...partiel })
const base = (lignes: LigneEcranVue[], partiel: Partial<VueLignesEcran> = {}): VueLignesEcran =>
  ({ mode: 'base', message: null, greffe: '3801', lignes, exemples: [], ...partiel })
const ABC = ['A', 'B', 'C'].map((id) => ligne(id))
const lire = (lignes: LigneEcranVue[]) => ({ 'EcranGenere.Lignes': () => base(lignes) })
/** Une fiche lue ou tout se saisit : { section: { champ: valeur } }. */
const fiche = (sections: Record<string, Record<string, string>>, nom = 'LUE') => ({ mode: 'base', message: null, fiche: {
  procedure: 'PROC_TEST', id: '', nom, lectureSeule: false, motif: null,
  sections: Object.entries(sections).map(([titre, champs]) => ({ titre, champs: Object.entries(champs).map(([libelle, valeur]) =>
    ({ libelle, valeur, modifiable: true, colonnes: [], lignes: [] })) })),
} })
const introuvable = { mode: 'exemple', message: 'Objet introuvable.', fiche: null }
const fait = { fait: true, message: 'Fait.', sansEcrivain: false, ids: [] }
const refuse = { fait: false, message: 'Refusé par la règle.', sansEcrivain: false, ids: [] }
const jamais = () => new Promise(() => {})   // le programme se ferme avant la reponse

/** L'ecran ouvert ; `rouvrir` ferme le programme et le relance, avec les memes reponses du C# ou d'autres. */
function ouvrirEcran(ecran: ReactElement, reponses: Parameters<typeof installerFauxPont>[0]) {
  const poste = programme(ecran)
  const e = { garde: poste.garde, pont: poste.ouvrir(reponses).pont, rouvrir: (autres = reponses) => { e.pont = poste.ouvrir(autres).pont } }
  return e
}

const bouton = (name: string | RegExp) => screen.getByRole('button', { name })
const cliquer = (name: string | RegExp) => fireEvent.click(bouton(name))
const champMontre = (libelle: string) => screen.getAllByLabelText(libelle)[0] as HTMLInputElement
const saisir = (libelle: string, value: string) => fireEvent.change(champMontre(libelle), { target: { value } })
const valeur = (libelle: string) => champMontre(libelle).value
const paraitre = (libelle: string) => waitFor(() => champMontre(libelle))
const caseDe = (id: string) => screen.getByRole('checkbox', { name: `Cocher LIGNE ${id}` }) as HTMLInputElement
const cocher = (...ids: string[]) => { for (const id of ids) fireEvent.click(caseDe(id)) }
const estCochee = (id: string) => { const c = caseDe(id); return c.checked || c.getAttribute('aria-checked') === 'true' }
const lignesLues = (id = 'A') => waitFor(() => caseDe(id))
const page = () => document.body.textContent ?? ''
/** Les appels d'une methode : ses arguments. */
const appels = (pont: FauxPont, methode: string) => pont.appels.mock.calls.filter(([n]) => n === methode).map(([, ...a]) => a)
/** Les identifiants envoyes, geste par geste. */
const envoyes = (pont: FauxPont) => appels(pont, 'EcranGenere.Geste').map((a) => (a[4] as string[]).join('+'))
const rienDeLaBase = (contenu: string | null) => { expect(contenu).not.toBeNull(); expect(contenu).not.toMatch(/LIGNE|précision/) }

describe('Référentiel', () => {
  const d = ecran('Referentiel', { colonnes: [champ('Code'), champ('Libellé'), champ('Ville')], duplication: true, parLot: true,
    sections: [{ titre: 'Suite', consigne: '', obligatoire: false, champs: [champ('Note'), champ('Contacts', 'ListeEditable', { colonnes: ['Nom', 'Tél'] })] }],
    sectionsParGroupe: { Table: ['Suite'] }, sectionsAjout: { Table: ['Suite'] } })
  const table = ['A', 'B', 'C'].map((id) => ligne(id, { valeurs: [id, `Libellé ${id}`, 'Amiens'] }))
  const contacts = (...l: Record<string, string>[]) => JSON.stringify(l)
  const lue = (id: string, ville = 'Amiens', liste = '') => fiche({ Table: { Code: id, 'Libellé': `Libellé ${id}`, Ville: ville }, Suite: { Note: '', Contacts: liste } }, `LIGNE ${id}`)
  const ficheDe = (ville = 'Amiens', liste = '') => (_c: unknown, _g: unknown, id: unknown) => lue(String(id).slice(3), ville, liste)
  const modifier = async (id: string) => {
    fireEvent.doubleClick(caseDe(id).closest('tr')!)
    await paraitre('Note')
  }

  it('la ligne en édition et celle mise de côté reviennent, posées sur la table relue ; seuls les champs changés partent', async () => {
    const e = ouvrirEcran(<EcranGenere descripteur={d} />, { ...lire(table), 'EcranGenere.Fiche': ficheDe() })
    await lignesLues()
    await modifier('B')
    saisir('Libellé', 'de côté')
    await modifier('A')
    saisir('Libellé', 'à finir')
    saisir('Ville', 'Lille')
    saisir('Ville', 'Amiens')   // remise a sa valeur : plus une saisie
    saisir('Note', 'relire')
    rienDeLaBase(e.garde())
    expect(e.garde()).not.toContain('Amiens')
    // Les lignes ont change de rang, un collegue a corrige la ville.
    e.rouvrir({ ...lire([...table].reverse()), 'EcranGenere.Fiche': ficheDe('Beauvais'), 'EcranGenere.Geste': () => fait })
    await waitFor(() => expect([valeur('Libellé'), valeur('Ville'), valeur('Note')]).toEqual(['à finir', 'Beauvais', 'relire']))
    cliquer('Enregistrer')
    await waitFor(() => expect(envoyes(e.pont)).toHaveLength(1))
    expect(appels(e.pont, 'EcranGenere.Geste')[0]!.slice(2)).toEqual(['Modifier', null, ['id-A'], { 'Libellé': 'à finir', 'Suite › Note': 'relire' }])
    await waitFor(() => expect(e.garde()).not.toContain('à finir'))
    await modifier('B')
    await waitFor(() => expect(valeur('Libellé')).toBe('de côté'))
    cliquer('Annuler')
    expect(e.garde()).toBeNull()
  })

  it('la ligne n\'existe plus : l\'agent le lit avec ce qu\'il avait saisi, rien ne vise une autre ligne', async () => {
    const e = ouvrirEcran(<EcranGenere descripteur={d} />, { ...lire(table), 'EcranGenere.Fiche': ficheDe() })
    await lignesLues()
    await modifier('A')
    saisir('Libellé', 'orpheline')
    e.rouvrir({ ...lire(table.slice(1)), 'EcranGenere.Fiche': () => introuvable })
    await waitFor(() => expect(page()).toMatch(/n’est plus dans la table/))
    expect(page()).toContain('orpheline')
    expect(screen.queryByRole('button', { name: 'Enregistrer' })).toBeNull()
    cliquer('Oublier cette saisie')
    expect(e.garde()).toBeNull()
  })

  it('hors de la liste lue mais toujours en base : elle se rouvre par sa fiche', async () => {
    const e = ouvrirEcran(<EcranGenere descripteur={d} />, { ...lire(table), 'EcranGenere.Fiche': ficheDe() })
    await lignesLues()
    await modifier('A')
    saisir('Libellé', 'au-delà')
    e.rouvrir({ ...lire(table.slice(1)), 'EcranGenere.Fiche': ficheDe() })
    await waitFor(() => expect([valeur('Code'), valeur('Libellé')]).toEqual(['A', 'au-delà']))
  })

  it('une copie revient avec la ligne copiée relue', async () => {
    const e = ouvrirEcran(<EcranGenere descripteur={d} />, { ...lire(table), 'EcranGenere.Fiche': ficheDe() })
    await lignesLues()
    cliquer('Actions — LIGNE A')
    fireEvent.click(screen.getByRole('menuitem', { name: 'Dupliquer' }))
    saisir('Code', 'A2')
    rienDeLaBase(e.garde())
    e.rouvrir({ ...lire(table), 'EcranGenere.Fiche': ficheDe(), 'EcranGenere.Geste': () => fait })
    await waitFor(() => expect([valeur('Code'), valeur('Libellé')]).toEqual(['A2', 'Libellé A']))
    cliquer('Enregistrer')
    await waitFor(() => expect(envoyes(e.pont)).toHaveLength(1))
    expect(appels(e.pont, 'EcranGenere.Geste')[0]!.slice(2, 5)).toEqual(['Ajouter', null, ['id-A']])
  })

  it('une liste éditable ne garde que les cellules changées : le contact ajouté entre-temps par un collègue reste', async () => {
    const un = { id: '1', Nom: 'DUPONT', 'Tél': '01' }, deux = { id: '2', Nom: 'MARTIN', 'Tél': '02' }
    const e = ouvrirEcran(<EcranGenere descripteur={d} />, { ...lire(table), 'EcranGenere.Fiche': ficheDe('Amiens', contacts(un, deux)) })
    await lignesLues()
    await modifier('A')
    saisir('Tél 1', '99')
    fireEvent.click(screen.getAllByRole('button', { name: 'Retirer' })[1]!)
    expect(e.garde()).not.toMatch(/DUPONT/)
    expect(e.garde()!.match(/MARTIN/g)).toHaveLength(1)   // la ligne retiree, telle que l'agent l'avait sous les yeux
    const trois = { id: '3', Nom: 'DURAND', 'Tél': '03' }
    e.rouvrir({ ...lire(table), 'EcranGenere.Fiche': ficheDe('Amiens', contacts({ ...un, Nom: 'DUPOND' }, deux, trois)), 'EcranGenere.Geste': () => fait })
    await paraitre('Tél 1')
    cliquer('Enregistrer')
    await waitFor(() => expect(envoyes(e.pont)).toHaveLength(1))
    expect(JSON.parse((appels(e.pont, 'EcranGenere.Geste')[0]![5] as Record<string, string>)['Suite › Contacts']!))
      .toEqual([{ ...un, Nom: 'DUPOND', 'Tél': '99' }, trois])
  })
})

describe('File', () => {
  const d = ecran('File', { gestes: ['Relancer', 'Annuler'], parametres: [champ('Motif')], confirmations: { Annuler: 'Annuler {lignes} pour {Motif} ?' } })

  it('les lignes cochées, le champ de l\'action, la recherche et l\'action à confirmer reviennent ; la ligne disparue est dite', async () => {
    const e = ouvrirEcran(<EcranGenere descripteur={d} />, lire(ABC))
    await lignesLues()
    saisir('Rechercher', 'ligne')
    cocher('A', 'C')
    saisir('Motif', 'doublon')
    fireEvent.click(screen.getAllByRole('button', { name: 'Annuler' })[0]!)
    expect(page()).toContain('Annuler LIGNE A, LIGNE C pour doublon ?')
    rienDeLaBase(e.garde())
    e.rouvrir({ ...lire([ligne('N'), ligne('B'), ligne('C')]), 'EcranGenere.Geste': () => fait })
    await lignesLues('C')
    expect([valeur('Motif'), valeur('Rechercher')]).toEqual(['doublon', 'ligne'])
    expect(['N', 'B', 'C'].map(estCochee)).toEqual([false, false, true])
    expect(page()).toMatch(/1 ligne que vous aviez cochée n’est plus/)
    expect(page()).toContain('Annuler LIGNE C pour doublon ?')
    cliquer('Oui')
    await waitFor(() => expect(envoyes(e.pont)).toEqual(['id-C']))
    await waitFor(() => expect(e.garde()).toBeNull())   // fait : plus rien a finir
  })

  it('cocher suffit : une file sans aucun champ revient cochée ; un geste refusé garde les lignes', async () => {
    const e = ouvrirEcran(<EcranGenere descripteur={{ ...d, parametres: [] }} />, { ...lire(ABC), 'EcranGenere.Geste': () => refuse })
    await lignesLues()
    cocher('B')
    cliquer('Relancer')
    await waitFor(() => expect(page()).toContain('Refusé par la règle.'))
    e.rouvrir()
    await lignesLues()
    await waitFor(() => expect(estCochee('B')).toBe(true))
  })

  it('refusé, puis fait sans rien retaper : la saisie est finie', async () => {
    let reponse = refuse
    const e = ouvrirEcran(<EcranGenere descripteur={d} />, { ...lire(ABC), 'EcranGenere.Geste': () => reponse })
    await lignesLues()
    cocher('A')
    saisir('Motif', 'doublon')
    cliquer('Relancer')
    await waitFor(() => expect(page()).toContain('Refusé par la règle.'))
    reponse = fait
    cliquer('Relancer')
    await waitFor(() => expect(e.garde()).toBeNull())
  })

  it('deux groupes, un seul écrit : seules les lignes du groupe refusé restent cochées', async () => {
    const e = ouvrirEcran(<EcranGenere descripteur={{ ...d, groupes: ['Table', 'Autre'] }} />, {
      ...lire([ligne('A'), ligne('B', { groupe: 'Autre' })]), 'EcranGenere.Geste': (...a) => (a[1] === 'Table' ? fait : refuse) })
    await lignesLues()
    cocher('A', 'B')
    cliquer('Relancer')
    await waitFor(() => expect(['A', 'B'].map(estCochee)).toEqual([false, true]))
    e.rouvrir()
    await waitFor(() => expect(['A', 'B'].map(estCochee)).toEqual([false, true]))
  })

  it('la recherche en base n\'a pas encore répondu : la ligne cochée qu\'elle seule trouve n\'est pas dite disparue', async () => {
    const e = ouvrirEcran(<EcranGenere descripteur={d} />, {
      'EcranGenere.Lignes': () => base(ABC, { recherche: true }),
      'EcranGenere.Chercher': () => base([ligne('Z')], { recherche: true, cherchees: ['Table'] }) })
    await lignesLues()
    saisir('Rechercher', 'zed')
    await lignesLues('Z')
    cocher('Z')
    e.rouvrir()
    await lignesLues('Z')
    expect(estCochee('Z')).toBe(true)
    expect(page()).not.toMatch(/n’est plus/)
  })

  it('le serveur en panne à la réouverture : rien n\'est décoché', async () => {
    const e = ouvrirEcran(<EcranGenere descripteur={d} />, lire(ABC))
    await lignesLues()
    cocher('A')
    const garde = e.garde()!
    e.rouvrir({ 'EcranGenere.Lignes': () => base([], { mode: 'erreur', message: 'Panne.' }) })
    await waitFor(() => expect(page()).toContain('Panne.'))
    expect(JSON.parse(e.garde()!).brouillons).toEqual(JSON.parse(garde).brouillons)
  })

  it('fermé pendant l\'envoi : les lignes parties ne repartent pas d\'elles-mêmes', async () => {
    const e = ouvrirEcran(<EcranGenere descripteur={d} />, { ...lire(ABC), 'EcranGenere.Geste': jamais })
    await lignesLues()
    cocher('A', 'B')
    cliquer('Relancer')
    await waitFor(() => expect(envoyes(e.pont)).toEqual(['id-A+id-B']))
    e.rouvrir({ ...lire(ABC), 'EcranGenere.Geste': () => fait })
    await lignesLues()
    await waitFor(() => expect(page()).toMatch(/Envoi resté sans réponse/))
    expect(['A', 'B'].map(estCochee)).toEqual([false, false])
    cliquer('Les recocher')
    expect(['A', 'B', 'C'].map(estCochee)).toEqual([true, true, false])
  })
})

describe('Opération', () => {
  const d = ecran('Operation', { gestes: ['Libérer'], sections: [{ titre: 'Suite', consigne: '', obligatoire: false, champs: [champ('Motif')] }] })
  const u = ecran('Operation', { objetUnique: true, criteres: ['Numéro'], parLot: true })
  const etape = () => document.querySelector('[aria-current="step"]')?.textContent

  it('les objets choisis, les conséquences et le temps reviennent ; tous disparus, l\'écran revient au choix et le dit', async () => {
    const e = ouvrirEcran(<EcranGenere descripteur={d} />, lire(ABC))
    await lignesLues()
    cocher('A', 'B')
    cliquer('Suivant')
    saisir('Motif', 'erreur de saisie')
    cliquer('Suivant')
    rienDeLaBase(e.garde())
    e.rouvrir()
    await waitFor(() => expect(page()).toContain('LIGNE A'))
    expect(etape()).toContain('Confirmer')
    expect(page()).toContain('LIGNE B')
    expect(page()).toContain('erreur de saisie')
    e.rouvrir(lire([ligne('N')]))
    await waitFor(() => expect(page()).toMatch(/2 lignes que vous aviez cochées ne sont plus/))
    expect(etape()).toContain('Choisir')
    expect(estCochee('N')).toBe(false)
    cocher('N')
    cliquer('Suivant')
    expect(valeur('Motif')).toBe('erreur de saisie')
  })

  it('sur un objet : le numéro et le mode « Par lot » reviennent', async () => {
    const e = ouvrirEcran(<EcranGenere descripteur={u} />, lire(ABC))
    await waitFor(() => bouton('Par lot'))
    saisir('Numéro', 'LIGNE B')
    cliquer('Par lot')
    saisir('Numéro (un par ligne)', '101\n103')
    e.rouvrir()
    await waitFor(() => expect(valeur('Numéro (un par ligne)')).toBe('101\n103'))
    cliquer('Un dossier')
    expect(valeur('Numéro')).toBe('LIGNE B')
  })

  it('par lot, fermé au milieu : le numéro écrit a quitté la zone, celui qui était parti ne repart pas seul', async () => {
    const lues = lire(['101', '102', '103'].map((n) => ligne(n, { nom: n })))
    const e = ouvrirEcran(<EcranGenere descripteur={u} />, { ...lues, 'EcranGenere.Geste': (...a) => ((a[4] as string[])[0] === 'id-101' ? fait : jamais()) })
    await waitFor(() => bouton('Par lot'))
    cliquer('Par lot')
    saisir('Numéro (un par ligne)', '101\n102\n103')
    cliquer('Valider sur le lot')
    cliquer('Confirmer')
    await waitFor(() => expect(envoyes(e.pont)).toEqual(['id-101', 'id-102']))
    e.rouvrir({ ...lues, 'EcranGenere.Geste': () => fait })
    await waitFor(() => expect(page()).toMatch(/Envoi resté sans réponse/))
    expect(valeur('Numéro (un par ligne)')).toBe('102\n103')
    cliquer('Valider sur le lot')
    cliquer('Confirmer')
    await waitFor(() => expect(envoyes(e.pont)).toEqual(['id-103']))
    await waitFor(() => expect(valeur('Numéro (un par ligne)')).toBe('102'))
  })
})

it('par lot, réponse perdue : le numéro a pu être écrit, il ne repart que sur demande', async () => {
  const u = ecran('Operation', { objetUnique: true, criteres: ['Numéro'], parLot: true })
  const e = ouvrirEcran(<EcranGenere descripteur={u} />, { ...lire([ligne('101', { nom: '101' })]), 'EcranGenere.Geste': () => ({ ...refuse, avertissement: true }) })
  await waitFor(() => bouton('Par lot'))
  cliquer('Par lot')
  saisir('Numéro (un par ligne)', '101')
  cliquer('Valider sur le lot')
  cliquer('Confirmer')
  await waitFor(() => expect(page()).toMatch(/Envoi resté sans réponse : 101/))
  expect((bouton('Valider sur le lot') as HTMLButtonElement).disabled).toBe(true)
  cliquer('Renvoyer')
  expect((bouton('Valider sur le lot') as HTMLButtonElement).disabled).toBe(false)
  expect(envoyes(e.pont)).toHaveLength(1)
})

describe('Audience', () => {
  const d = ecran('Audience', { gestes: ['Renvoyer'], parametres: [champ('Chambre')], parLot: true })

  it('l\'audience et les affaires cochées reviennent ; un lot joué à moitié ne garde que les affaires refusées', async () => {
    const e = ouvrirEcran(<EcranGenere descripteur={d} />, {
      ...lire(ABC), 'EcranGenere.Verifier': () => ({ ...refuse, controlesPasses: true }),
      'EcranGenere.Lot': (...a) => ({ lignes: (a[5] as { cle: string }[]).map(({ cle }) => ({ cle, resultat: cle === 'id-B' ? refuse : fait })) }),
    })
    await lignesLues()
    saisir('Chambre', 'Première')
    cocher('A', 'B')
    e.rouvrir()
    await waitFor(() => expect(estCochee('A')).toBe(true))
    expect([valeur('Chambre'), estCochee('B'), estCochee('C')]).toEqual(['Première', true, false])
    cliquer('Renvoyer')
    await waitFor(() => expect(page()).toContain('1 affaire traitée'))
    rienDeLaBase(e.garde())
    e.rouvrir()
    await waitFor(() => expect(['A', 'B', 'C'].map(estCochee)).toEqual([false, true, false]))
    expect(valeur('Chambre')).toBe('Première')
    expect(page()).not.toMatch(/Envoi resté sans réponse|n’est plus/)
  })
})

describe('État', () => {
  it('les paramètres, la recherche, l\'onglet, les lignes cochées et l\'action à confirmer reviennent', async () => {
    const d = ecran('Etat', { colonnes: [champ('Libellé')], groupes: ['Table', 'Autre'], parametres: [champ('Titre')], gestes: ['Éditer'], confirmations: { 'Éditer': 'Éditer {Titre} ?' } })
    const lignes = [ligne('A', { valeurs: ['a'] }), ligne('B', { valeurs: ['b'], groupe: 'Autre' }), ligne('C', { valeurs: ['c'], groupe: 'Autre' })]
    const e = ouvrirEcran(<EcranGenere descripteur={d} />, lire(lignes))
    await lignesLues()
    saisir('Titre', 'Journal de mai')
    saisir('Rechercher', 'ligne')
    cliquer(/^Autre/)
    cocher('C')
    cliquer('Éditer')
    rienDeLaBase(e.garde())
    e.rouvrir(lire([ligne('N', { valeurs: ['n'], groupe: 'Autre' }), ...lignes]))
    await lignesLues('C')
    expect([valeur('Titre'), valeur('Rechercher')]).toEqual(['Journal de mai', 'ligne'])
    expect(screen.queryByRole('checkbox', { name: 'Cocher LIGNE A' })).toBeNull()
    await waitFor(() => expect(['N', 'B', 'C'].map(estCochee)).toEqual([false, false, true]))
    expect(page()).toContain('Éditer Journal de mai ?')
  })
})

describe('Fiche par lot', () => {
  const d = ecran('Fiche', { parLot: true, gestes: ['Refuser'], sections: [{ titre: 'Suite', consigne: '', obligatoire: false, champs: [champ('Motif')] }] })
  const lue = { 'EcranGenere.Fiche': () => fiche({ Suite: { Motif: '' } }) }

  it('fermé au milieu du lot : l\'écrite ne revient pas, la partie sans réponse est à vérifier, la refusée et le reste sont cochés', async () => {
    const quatre = [...ABC, ligne('D')]
    const e = ouvrirEcran(<EcranGenere descripteur={d} />, { ...lire(quatre), ...lue,
      'EcranGenere.Geste': (...a) => { const [id] = a[4] as string[]; return id === 'id-A' ? refuse : id === 'id-B' ? fait : jamais() } })
    await waitFor(() => bouton('Par lot'))
    cliquer('Par lot')
    await lignesLues()
    cocher('A', 'B', 'C', 'D')
    await paraitre('Motif')
    saisir('Motif', 'pièce manquante')
    cliquer('Enregistrer le lot')
    await waitFor(() => expect(envoyes(e.pont)).toEqual(['id-A', 'id-B', 'id-C']))
    rienDeLaBase(e.garde())
    e.rouvrir({ ...lire(quatre), ...lue, 'EcranGenere.Geste': () => fait })
    await lignesLues()
    await waitFor(() => expect(['A', 'B', 'C', 'D'].map(estCochee)).toEqual([true, false, false, true]))
    expect(page()).toMatch(/Envoi resté sans réponse.*LIGNE C/)
    await paraitre('Motif')
    expect(valeur('Motif')).toBe('pièce manquante')
    cliquer('Enregistrer le lot')
    await waitFor(() => expect(envoyes(e.pont)).toEqual(['id-A', 'id-D']))
  })
})

describe('Référentiel par lot', () => {
  const d = ecran('Referentiel', { parLot: true, groupes: ['Table', 'Autre'], colonnes: [champ('Code')] })
  const lue = { 'EcranGenere.Fiche': () => fiche({ Table: { Code: 'x' } }) }
  const champsNeufs = () => [...document.querySelectorAll<HTMLInputElement>('.rig-eg-parlot__neuves input')]
  const neuves = () => champsNeufs().map((i) => i.value)
  const remplir = (k: number, value: string) => fireEvent.change(champsNeufs()[k]!, { target: { value } })
  const commun = () => document.querySelector<HTMLInputElement>('.rig-eg-parlot__communs input')
  const codes = (pont: FauxPont) => appels(pont, 'EcranGenere.Geste').map((a) => (a[5] as Record<string, string>).Code)

  it('les cochées, le commun, le groupe et les lignes neuves reviennent ; une neuve écrite ne repart pas', async () => {
    const table = ABC.map((l) => ({ ...l, valeurs: [l.nom] }))
    const e = ouvrirEcran(<EcranGenere descripteur={d} />, { ...lire(table), ...lue,
      'EcranGenere.Geste': (...a) => ((a[5] as Record<string, string>).Code === 'N1' ? fait : jamais()) })
    await waitFor(() => bouton('Par lot'))
    cliquer('Par lot')
    await lignesLues()
    cocher('B')
    await waitFor(() => expect(commun()).not.toBeNull())
    fireEvent.change(commun()!, { target: { value: 'commun' } })
    fireEvent.change(screen.getByLabelText('Groupe des lignes neuves'), { target: { value: 'Autre' } })
    for (const k of [0, 1, 2]) { cliquer('Ajouter une ligne neuve'); remplir(k, `N${k + 1}`) }
    cliquer('Enregistrer les lignes neuves')
    await waitFor(() => expect(codes(e.pont)).toEqual(['N1', 'N2']))
    rienDeLaBase(e.garde())
    e.rouvrir({ ...lire(table), ...lue, 'EcranGenere.Geste': () => fait })
    await waitFor(() => expect(estCochee('B')).toBe(true))
    expect(neuves()).toEqual(['N2', 'N3'])
    expect((screen.getByLabelText('Groupe des lignes neuves') as HTMLSelectElement).value).toBe('Autre')
    await waitFor(() => expect(commun()?.value).toBe('commun'))
    // Une ligne de plus n'est pas confondue avec une ligne revenue.
    cliquer('Ajouter une ligne neuve')
    remplir(2, 'N4')
    expect(neuves()).toEqual(['N2', 'N3', 'N4'])
    cliquer('Enregistrer les lignes neuves')
    await waitFor(() => expect(codes(e.pont)).toEqual(['N3', 'N4']))
    await waitFor(() => expect(neuves()).toEqual(['N2']))
    cliquer('Renvoyer')
    cliquer('Enregistrer les lignes neuves')
    await waitFor(() => expect(neuves()).toEqual([]))
  })
})

describe('Saisie par lot', () => {
  const d = ecran('Saisie', { parLot: true, champsParLigne: ['Dossier › Numéro'], sections: [
    { titre: 'Dossier', consigne: '', obligatoire: false, champs: [champ('Numéro')] },
    { titre: 'Dépôt', consigne: '', obligatoire: true, champs: [champ('Arrivée')] },
  ] })
  type Envoyee = { cle: string; valeurs: Record<string, string> }
  const numero = (l: Envoyee) => l.valeurs['Dossier › Numéro']!
  const numeros = () => [...document.querySelectorAll<HTMLInputElement>('table[aria-label="Lignes du lot"] input')].map((i) => i.value)
  const lot = (...ecrites: string[]) => (...a: unknown[]) =>
    ({ lignes: (a[5] as Envoyee[]).map((l) => ({ cle: l.cle, resultat: ecrites.includes(numero(l)) ? fait : refuse })) })
  const partis = (pont: FauxPont) => appels(pont, 'EcranGenere.Lot').map((a) => (a[5] as Envoyee[]).map(numero))
  const identifiants = (pont: FauxPont) => appels(pont, 'EcranGenere.Lot').map((a) => a[7])
  const commencer = async (reponses: Record<string, (...a: unknown[]) => unknown> = {}) => {
    const e = ouvrirEcran(<EcranGenere descripteur={d} />, { ...lire(ABC), ...reponses })
    await waitFor(() => bouton('Par lot'))
    cliquer('Par lot')
    saisir('Arrivée', 'lundi')
    saisir('Liste à coller', '101\n102\n103')
    cliquer('Ajouter au lot')
    return e
  }

  it('la grille, le commun, le collage et le mode reviennent ; à moitié joué, seules les lignes à écrire, dans le MÊME lot', async () => {
    const e = await commencer({ 'EcranGenere.Lot': lot('101') })
    saisir('Liste à coller', '104')
    e.rouvrir()
    await waitFor(() => expect(numeros()).toEqual(['101', '102', '103']))
    expect([valeur('Arrivée'), valeur('Liste à coller')]).toEqual(['lundi', '104'])
    await lignesLues()
    cliquer('Valider le lot')
    await waitFor(() => expect(page()).toContain('1 ligne écrite'))
    expect(numeros()).toEqual(['101', '102', '103'])   // l'ecrite reste sous les yeux de l'agent
    const [avant] = identifiants(e.pont)
    expect(e.garde()).not.toMatch(/"101"|Refusé/)
    e.rouvrir({ ...lire(ABC), 'EcranGenere.Lot': lot('102', '103', '104') })
    await waitFor(() => expect(numeros()).toEqual(['102', '103']))
    cliquer('Ajouter au lot')
    expect(numeros()).toEqual(['102', '103', '104'])
    await lignesLues()
    cliquer('Valider le lot')
    await waitFor(() => expect(partis(e.pont)).toEqual([['102', '103', '104']]))
    expect(identifiants(e.pont)).toEqual([avant])
    await waitFor(() => expect(e.garde()).toBeNull())
  })

  it('fermé pendant l\'envoi : les lignes parties sont à vérifier et ne repartent que sur demande', async () => {
    const e = await commencer({ 'EcranGenere.Lot': jamais })
    await lignesLues()
    cliquer('Valider le lot')
    await waitFor(() => expect(partis(e.pont)).toHaveLength(1))
    e.rouvrir({ ...lire(ABC), 'EcranGenere.Lot': lot('102') })
    await waitFor(() => expect(numeros()).toEqual(['101', '102', '103']))
    await lignesLues()
    cliquer('Valider le lot')
    expect(partis(e.pont)).toEqual([])
    cliquer('Renvoyer la ligne 2')
    cliquer('Valider le lot')
    await waitFor(() => expect(partis(e.pont)).toEqual([['102']]))
  })

  it('une ligne venue de la liste garde son identifiant, pas son nom ; disparue, c\'est dit sur sa ligne', async () => {
    const e = await commencer()
    await lignesLues()
    cocher('A')
    cliquer('Ajouter les lignes cochées au lot')
    cocher('B')
    expect(page()).toContain('LIGNE A · précision A')
    rienDeLaBase(e.garde())
    e.rouvrir()
    await waitFor(() => expect(page()).toContain('LIGNE A · précision A'))
    expect(estCochee('B')).toBe(true)
    e.rouvrir(lire([ligne('B')]))
    await waitFor(() => expect(page()).toMatch(/id-A, plus dans la liste/))
    expect(numeros()).toHaveLength(4)
  })
})

it('un fichier choisi pour une action de file n\'est jamais gardé', async () => {
  const d = ecran('File', { gestes: ['Intégrer'], gesteAjout: 'Importer', parametres: [champ('Fichier', 'Fichier'), champ('Cabinet')] })
  const e = ouvrirEcran(<EcranGenere descripteur={d} />, lire(ABC))
  await lignesLues()
  saisir('Cabinet', 'n° 3')
  await act(async () => { fireEvent.change(champMontre('Fichier'), { target: { files: [new File(['octets'], 'creances.csv')] } }) })
  await waitFor(() => expect(e.garde()).toContain('"perdu":1'))
  expect(e.garde()).not.toContain('creances.csv')
  e.rouvrir()
  await lignesLues()
  expect(valeur('Cabinet')).toBe('n° 3')
})

it.each(['File', 'Audience', 'Etat'] as const)('%s : le panneau des saisies, replié à chaque démarrage, s\'ouvre sur celles qui reviennent', async (forme) => {
  const replie = () => document.querySelector('.rig-lm--criteres-replies') !== null
  oublierRepliCriteres()
  const e = ouvrirEcran(<EcranGenere descripteur={ecran(forme, { gestes: ['Agir'], parametres: [champ('Motif')], colonnes: [champ('Libellé')] })} />, lire(ABC))
  await lignesLues()
  expect(replie()).toBe(true)
  saisir('Motif', 'doublon')
  oublierRepliCriteres()
  e.rouvrir()
  await lignesLues()
  expect([replie(), valeur('Motif')]).toEqual([false, 'doublon'])
  oublierRepliCriteres()
})
