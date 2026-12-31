// « Inscriptions en masse » (INS_M, lot 11 du plan-9ec7f16d) : le lot ouvert se controle au clavier, ligne par ligne ; une ligne refusee reste ouverte, en rouge, avec
// ce que l'agent a saisi ; corrigee, elle s'enregistre et l'ecran passe a la suivante ; la derniere decidee, le lot se valide. Le faux pont joue le serveur.
import { afterEach, describe, expect, it } from 'vitest'
import { cleanup, fireEvent, render, waitFor, within } from '@testing-library/react'
import { EcranGenere } from './EcranGenere'
import type { ChampEcranVue, DescripteurEcranVue, TypeChampVue } from '../plan/types'
import { SaisieCourante, SaisieDeLEcran } from '../brouillons'
import { installerFauxPont, retirerFauxPont } from '../test/faux-pont'

afterEach(() => { cleanup(); retirerFauxPont(); localStorage.clear() })

const champ = (libelle: string, type: TypeChampVue = 'Texte'): ChampEcranVue => ({ libelle, type, options: [] })
const DEBITEUR = ['Entreprise retenue', 'Adresse retenue', 'Nouvelle entreprise', 'Civilité', 'Dénomination', 'Désignation', 'Patronyme', 'Prénoms', "Nom d'usage", 'SIREN', 'Forme juridique', 'Activité']
const descripteur = {
  code: 'PROC_INS_M', titre: 'Inscriptions en masse', forme: 'File', contenuDuLot: 'inscription', sujet: 'lots', recherche: 'Rechercher…', criteres: [], valider: 'Valider le lot', rang: 1,
  etats: [{ code: 'AFaire', libelle: 'À traiter', icone: 'a-traiter' }, { code: 'EnCours', libelle: 'Traité, à valider', icone: 'saisie-manuelle' }, { code: 'Validee', libelle: 'Validé', icone: 'validee' }],
  groupes: ['Lots d\'inscriptions'], marches: [], colonnes: [], parametres: [], lignes: [], gestes: ['Valider le lot'],
  sections: [
    { titre: 'Lot', consigne: '', obligatoire: false, champs: [champ('N° lot'), champ('Créancier'), champ("Date d'arrivée", 'Date'), champ('Date de travail', 'Date'), champ('État')] },
    { titre: 'Inscription reçue', consigne: '', obligatoire: false, champs: ['Montant', "Date d'expiration", 'Référence du contrat', 'Adresse reçue', 'Forme juridique reçue', 'Description du bien'].map((l) => champ(l)) },
    { titre: 'Débiteur', consigne: '', obligatoire: false, champs: DEBITEUR.map((l) => champ(l)) },
    { titre: 'Décision', consigne: '', obligatoire: false, champs: [champ('Décision'), champ('Motif de rejet'), champ('Commentaire', 'Zone'), champ('Date du commentaire', 'Date'), champ('Publiable', 'Case')] },
  ],
} as unknown as DescripteurEcranVue

/** Un geste du pont : (procedure, groupe, type, nom, ids, valeurs). */
const gesteDe = ([, , , nom, ids, valeurs]: unknown[]) => ({ nom, ids, valeurs }) as { nom: string; ids: string[]; valeurs: Record<string, string> }

/** Un lot de deux inscriptions, et ce que le serveur en a enregistre. */
function lot(refus: (valeurs: Record<string, string>) => { champ: string; message: string }[]) {
  const etats: Record<string, string> = { I1: 'En attente', I2: 'En attente' }
  let valide = false
  const c = (libelle: string, valeur: string, lignes: string[][] = []) => ({ libelle, valeur, modifiable: true, colonnes: [], lignes })
  const recue = (id: string) => ({
    procedure: 'PROC_INS_M', id, nom: `Lot E1 · DEBITEUR ${id}`, lectureSeule: false, motif: null, sections: [
      { titre: 'Inscription reçue', champs: [c('N° reçu', id), c('Type', 'Crédit bail'), c('Montant', '12000.50'), c('Monnaie', 'EUR')] },
      { titre: 'Débiteur', champs: [c('Civilité', 'PM'), c('Dénomination', `DEBITEUR ${id}`), c('SIREN', '511010301'), c('Adresse retenue', '7')] },
      { titre: 'Entreprises trouvées', champs: [c('Entreprises', '', [['D10', '7', `DEBITEUR ${id}`, '1 rue A', '511010301', '2020B1', '3', '', '', 'PM', 'S'], ['D11', '8', 'AUTRE', '2 rue B', '511010302', '2020B2', '0', '', '', 'PM', 'S']])] },
      { titre: 'Listes', champs: [c('Motifs de rejet', '', [['80 · Défaut de montant']]), c('Civilités', '', [['PM'], ['MME']])] },
    ],
  })
  const pont = installerFauxPont({
    'EcranGenere.Lignes': () => ({ mode: 'base', message: null, greffe: '9201', exemples: [], lignes: [{ nom: 'E1 · BAILLEUR', precisions: '', groupe: descripteur.groupes[0], etat: valide ? 'Validee' : 'AFaire', faites: [], id: 'L1' }] }),
    'EcranGenere.Fiche': (...args: unknown[]) => {
      const id = args.find((a) => typeof a === 'string' && /^[LI]\d/.test(a)) as string
      return { mode: 'base', message: null, fiche: id.startsWith('I') ? recue(id) : {
        procedure: 'PROC_INS_M', id, nom: 'Lot E1', lectureSeule: valide, motif: null, sections: [
          { titre: 'Lot', champs: [c('N° lot', 'E1'), c('Créancier', 'BAILLEUR'), c('État', valide ? 'Validé' : 'À traiter')] },
          { titre: 'Inscriptions du lot', champs: [c('Inscriptions', '', ['I1', 'I2'].map((i) => [i, i, 'Crédit bail', `DEBITEUR ${i}`, '', '', etats[i]!, '', '', '']))] },
        ] } }
    },
    'EcranGenere.Geste': (...args: unknown[]) => {
      const geste = gesteDe(args)
      if (geste.nom === 'Valider le lot') { valide = true; return { sansEcrivain: false, ids: [], fait: true, message: '2 inscriptions créées.', erreurs: [] } }
      const erreurs = refus(geste.valeurs)
      if (erreurs.length > 0) return { sansEcrivain: false, ids: [], fait: false, message: erreurs[0]!.message, erreurs: erreurs.map((e) => ({ id: null, ...e })) }
      etats[geste.ids[0]!] = geste.valeurs['Décision › Décision']!
      return { sansEcrivain: false, ids: [], fait: true, message: 'enregistré', erreurs: [] }
    },
  })
  return { pont, etats }
}
const gestes = (pont: ReturnType<typeof installerFauxPont>) => pont.appels.mock.calls.filter((x) => x[0] === 'EcranGenere.Geste').map((x) => gesteDe(x.slice(1)))

async function ouvrir(refus: Parameters<typeof lot>[0]) {
  const serveur = lot(refus)
  const vue = render(<SaisieCourante.Provider value={new SaisieDeLEcran()}><EcranGenere descripteur={descripteur} /></SaisieCourante.Provider>)
  // L'ecran s'ouvre sur la liste a traiter, au premier lot : aucun clic.
  await vue.findByRole('heading', { name: 'DEBITEUR I1' }, { timeout: 5000 })
  return { ...serveur, ...vue, recap: within(vue.getByRole('complementary', { name: 'Récapitulatif' })) }
}

describe('Inscriptions en masse', () => {
  it('une ligne refusée reste ouverte en rouge avec sa saisie, puis passe une fois corrigée ; la dernière décidée, le lot se valide', async () => {
    const e = await ouvrir((v) => v['Décision › Décision'] === 'Rejetée' && !v['Décision › Motif de rejet'] ? [{ champ: 'Décision › Motif de rejet', message: 'Veuillez choisir un motif de rejet' }] : [])
    const zone = () => e.container.querySelector('.rig-insm__recue')!
    // Le montant se lit à la française, et le bouton reste hors de ce qui défile.
    expect(e.recap.getByText('12 000,50 €')).toBeTruthy()
    expect(e.getByRole('button', { name: 'Enregistrer et passer à la suivante' }).closest('.rig-insc__defile')).toBeNull()

    // Alt+R rejette, Ctrl+Entrée envoie : refusée, la ligne reste là, en rouge, et rien n'est enregistré.
    fireEvent.keyDown(zone(), { key: 'r', altKey: true })
    fireEvent.keyDown(zone(), { key: 'Enter', ctrlKey: true })
    await waitFor(() => expect(e.getByLabelText('Motif de rejet').getAttribute('aria-invalid')).toBe('true'))
    expect(e.getByRole('heading', { name: 'DEBITEUR I1' })).toBeTruthy()
    expect((e.getByRole('radio', { name: 'Rejeter (Alt+R)' }) as HTMLInputElement).checked).toBe(true)
    expect(e.etats).toEqual({ I1: 'En attente', I2: 'En attente' })

    // Corrigée, elle s'enregistre et la suivante s'ouvre.
    fireEvent.change(e.getByLabelText('Motif de rejet'), { target: { value: '80 · Défaut de montant' } })
    fireEvent.keyDown(zone(), { key: 'Enter', ctrlKey: true })
    await e.findByRole('heading', { name: 'DEBITEUR I2' })
    expect(e.etats).toEqual({ I1: 'Rejetée', I2: 'En attente' })
    expect((e.getByRole('button', { name: 'Valider le lot' }) as HTMLButtonElement).disabled).toBe(true)

    // La seconde acceptée avec l'entreprise choisie : le lot peut se valider.
    fireEvent.click(e.getByRole('radio', { name: /1 rue A/ }))
    fireEvent.keyDown(zone(), { key: 'Enter', ctrlKey: true })
    await waitFor(() => expect((e.getByRole('button', { name: 'Valider le lot' }) as HTMLButtonElement).disabled).toBe(false))
    // La dernière décidée reste ouverte : sa fiche est relue APRÈS le geste, elle montre l'entreprise retenue.
    await waitFor(() => {
      const noms = e.pont.appels.mock.calls.map((x) => `${String(x[0])} ${JSON.stringify(x.slice(1))}`)
      const geste = noms.map((n) => n.startsWith('EcranGenere.Geste')).lastIndexOf(true)
      expect(noms.slice(geste).some((n) => n.startsWith('EcranGenere.Fiche') && n.includes('I2'))).toBe(true)
    })
    const decision = gestes(e.pont).at(-1)!
    expect([decision.ids, decision.valeurs['Décision › Décision'], decision.valeurs['Débiteur › Entreprise retenue']]).toEqual([['I2'], 'Acceptée', 'D10'])
    fireEvent.click(e.getByRole('button', { name: 'Valider le lot' }))
    await waitFor(() => expect(gestes(e.pont).at(-1)).toMatchObject({ nom: 'Valider le lot', ids: ['L1'] }))
  })

  it('la saisie commencée survit à une fermeture de l’écran, inscription par inscription', async () => {
    const e = await ouvrir(() => [])
    fireEvent.change(e.getByLabelText('Dénomination'), { target: { value: 'NOM CORRIGÉ' } })
    fireEvent.click(e.getByRole('button', { name: /DEBITEUR I2/ }))
    await e.findByRole('heading', { name: 'DEBITEUR I2' })
    expect((e.getByLabelText('Dénomination') as HTMLInputElement).value).toBe('DEBITEUR I2')
    fireEvent.click(e.getByRole('button', { name: /DEBITEUR I1/ }))
    await e.findByRole('heading', { name: 'DEBITEUR I1' })
    expect((e.getByLabelText('Dénomination') as HTMLInputElement).value).toBe('NOM CORRIGÉ')
  })

  it('décider une inscription ne perd pas la saisie commencée sur une autre', async () => {
    const e = await ouvrir(() => [])
    fireEvent.click(e.getByRole('button', { name: /DEBITEUR I2/ }))
    await e.findByRole('heading', { name: 'DEBITEUR I2' })
    fireEvent.change(e.getByLabelText('Dénomination'), { target: { value: 'NOM CORRIGÉ' } })
    fireEvent.click(e.getByRole('button', { name: /DEBITEUR I1/ }))
    await e.findByRole('heading', { name: 'DEBITEUR I1' })
    fireEvent.click(e.getByRole('radio', { name: /1 rue A/ }))
    fireEvent.keyDown(e.container.querySelector('.rig-insm__recue')!, { key: 'Enter', ctrlKey: true })
    await e.findByRole('heading', { name: 'DEBITEUR I2' })
    expect((e.getByLabelText('Dénomination') as HTMLInputElement).value).toBe('NOM CORRIGÉ')
  })

  it('la présentation de la saisie manuelle, remplie par ce qui est reçu : le débiteur au SIREN reçu est proposé, et part avec la décision', async () => {
    const e = await ouvrir(() => [])
    for (const bloc of ['Débiteur', 'Créance']) expect(e.getByRole('region', { name: bloc })).toBeTruthy()
    expect((e.getByRole('radio', { name: /1 rue A/ }) as HTMLInputElement).checked).toBe(true)
    expect(e.recap.getByText('DEBITEUR I1')).toBeTruthy()
    expect(e.recap.getByText('BAILLEUR')).toBeTruthy()
    expect(e.recap.getByRole('status').textContent).toBe('Tout est prêt.')
    fireEvent.keyDown(e.container.querySelector('.rig-insm__recue')!, { key: 'Enter', ctrlKey: true })
    await e.findByRole('heading', { name: 'DEBITEUR I2' })
    expect(gestes(e.pont).at(-1)!.valeurs).toMatchObject({ 'Débiteur › Entreprise retenue': 'D10', 'Débiteur › Adresse retenue': '7', 'Décision › Décision': 'Acceptée' })
  })

  it('la liste à traiter ne garde que ce qui attend ; « Toutes » montre les décisions prises, « Tous les lots » la liste des lots', async () => {
    const e = await ouvrir(() => [])
    fireEvent.keyDown(e.container.querySelector('.rig-insm__recue')!, { key: 'Enter', ctrlKey: true })
    await e.findByRole('heading', { name: 'DEBITEUR I2' })
    const liste = within(e.getByRole('complementary', { name: 'Liste à traiter' }))
    await waitFor(() => expect(liste.queryByRole('button', { name: /DEBITEUR I1/ })).toBeNull())
    fireEvent.click(liste.getByRole('button', { name: 'Toutes (2)' }))
    expect(liste.getByRole('button', { name: /DEBITEUR I1/ }).textContent).toContain('Acceptée')
    fireEvent.click(liste.getByRole('button', { name: 'Tous les lots' }))
    await waitFor(() => expect(e.container.querySelector('.rig-lm-identite__nom')).not.toBeNull())
  })

  it('« Saisir une inscription », par lot : les inscriptions reçues à traiter ; la grille à coller reste à un clic, et on en revient', async () => {
    lot(() => [])
    const saisie = {
      code: 'PROC_CINS', titre: 'Saisir une inscription', forme: 'Saisie', sujet: 'inscriptions', recherche: '', criteres: [], valider: "Valider l'inscription", rang: 1,
      etats: [{ code: 'AFaire', libelle: 'À saisir', icone: 'a-faire' }], groupes: ['Saisie unitaire'], sections: [], colonnes: [], parametres: [], lignes: [], gestes: [], parFlux: descripteur,
      marches: [{ titre: 'Inscription', consigne: '', obligatoire: true, champs: [champ("Type d'inscription", 'Liste')] }],
    } as unknown as DescripteurEcranVue
    const e = render(<SaisieCourante.Provider value={new SaisieDeLEcran()}><EcranGenere descripteur={saisie} /></SaisieCourante.Provider>)
    fireEvent.click(await e.findByRole('button', { name: 'Par lot' }, { timeout: 5000 }))
    await e.findByRole('heading', { name: 'DEBITEUR I1' })
    expect(e.getByRole('complementary', { name: 'Liste à traiter' })).toBeTruthy()
    fireEvent.click(e.getByRole('button', { name: 'Saisir un lot à la main' }))
    expect(e.queryByRole('heading', { name: 'DEBITEUR I1' })).toBeNull()
    fireEvent.click(e.getByRole('button', { name: 'Inscriptions reçues' }))
    await e.findByRole('heading', { name: 'DEBITEUR I1' })
  })
})
