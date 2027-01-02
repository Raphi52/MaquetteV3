// CHOISIR CE QUI EST INSCRIT AU DOSSIER AU LIEU DE LE RETAPER (lot 16 du plan-30d57fd7, 25/12/2026) : un gerant part, un autre arrive, un associe demenage ; aucun code
// ni aucun nom inscrit n'est tape, et l'ecrivain recoit les memes valeurs qu'avant (les grilles d'EcrivainModificationRcs). Le faux pont joue EcranGenere.Choix (LecteurModificationRcs).

import { afterEach, describe, expect, it } from 'vitest'
import { cleanup, fireEvent, render, waitFor, within } from '@testing-library/react'
import { EcranGenere } from '../EcranGenere'
import type { ChampEcranVue, ChoixEcranVue, DescripteurEcranVue, GesteInscritVue, TypeChampVue } from '../../plan/types'
import { installerFauxPont, retirerFauxPont } from '../../test/faux-pont'

afterEach(() => { cleanup(); retirerFauxPont() })

const champ = (libelle: string, type: TypeChampVue = 'Texte', plus: Partial<ChampEcranVue> = {}): ChampEcranVue => ({ libelle, type, options: [], ...plus })
const personne = { Fonction: '@fonction', Nom: '@nom', Prénoms: '@prenoms' }
const geste = (libelle: string, plus: Partial<GesteInscritVue> = {}): GesteInscritVue => ({ source: 'dirigeants', libelle, remplit: personne, ...plus })
const DOMID = 'Adresse d’un dirigeant (DOMID)'
const mb1: DescripteurEcranVue = {
  code: 'ECRAN_TEST', titre: 'Modification', forme: 'Saisie', sujet: 'modifications', recherche: '', criteres: [], valider: 'Valider', rang: 1,
  etats: [{ code: 'AFaire', libelle: 'À saisir', icone: 'a-traiter' }, { code: 'EnCours', libelle: 'En cours', icone: 'saisie-manuelle' }, { code: 'Validee', libelle: 'Modifiée', icone: 'validee' }],
  groupes: ['Guichet'], sections: [], colonnes: [], parametres: [], gestes: [], lignes: [],
  marches: [
    { titre: 'Demande reçue', consigne: '', obligatoire: true, champs: [champ('N° de la demande')] },
    { titre: 'Dirigeants', consigne: '', obligatoire: false, champs: [
      champ('Dirigeants (DSTE)', 'Case'), champ('Associés (ASCI)', 'Case'),
      champ('Dirigeants qui partent', 'ListeEditable', { colonnes: ['Fonction', 'Nom', 'Prénoms', 'Date de départ'], inscrits: [geste('Part', { coche: '@case', demande: [] })] }),
      champ('Nouveaux dirigeants', 'ListeEditable', { colonnes: ['Fonction', 'Nom', 'Rang'], listesColonnes: { Fonction: 'fonctions' }, ajouter: 'Ajouter un dirigeant', cocheSelon: 'Fonction', colonnesEnPlus: ['Rang'] }),
    ] },
    { titre: 'Adresse', consigne: '', obligatoire: false, champs: [
      champ(DOMID, 'Case'),
      champ('Dirigeants qui déménagent', 'ListeEditable', { colonnes: ['Fonction', 'Nom', 'Prénoms', 'Voie', 'Date d’effet'], inscrits: [geste('Déménage', { coche: DOMID, demande: ['Voie'] })] }),
    ] },
    { titre: 'Établissements', consigne: '', obligatoire: false, champs: [
      champ('Établissements modifiés', 'ListeEditable', { colonnes: ['Évènements', 'Établissement', 'Enseigne', 'Nom commercial'], ajouter: 'Ajouter un établissement qui ouvre', ligneNeuve: { Évènements: 'OETSC' },
        inscrits: [['Enseigne', 'ENSE'], ['Nom commercial', 'NOCOM']].map(([libelle, code]) =>
          ({ source: 'etablissements', libelle: libelle!, cumule: 'Évènements', demande: [libelle!], remplit: { Évènements: code!, Établissement: '@designation' } })) }),
    ] },
    { titre: 'Commerçant', consigne: '', obligatoire: false, champs: [champ('N° de voie', 'Texte', { inscrits: [geste('', { source: 'commercant', remplit: {} })] })] },
  ],
}
const inscrit = (qualite: string, nom: string, donnees: Record<string, string>) => ({ qualite, nom, detail: '', donnees })
const choix: ChoixEcranVue = {
  dossier: '2020 D 00101 · SCI DE L’EXEMPLE',
  inscrits: {
    dirigeants: [
      inscrit('Gérant', 'MODELE Anne', { fonction: 'GERAN', nom: 'MODELE', prenoms: 'Anne', case: 'Dirigeants (DSTE)' }),
      inscrit('Associé', 'EXEMPLE Paul', { fonction: 'ASSO', nom: 'EXEMPLE', prenoms: 'Paul', case: 'Associés (ASCI)' }),
    ],
    etablissements: [inscrit('Établissement principal', '1 rue du Test', { designation: 'principal' })],
    commercant: [{ qualite: 'Commerçant', nom: 'MODELE Lucie', detail: 'domicile 4 rue de l’Exemple 38000 VILLE', donnees: {} }],
  },
  listes: { fonctions: [{ code: 'GERAN', libelle: 'Gérant' }, { code: 'ASSO', libelle: 'Associé' }], cases: [{ code: 'GERAN', libelle: 'Dirigeants (DSTE)' }, { code: 'ASSO', libelle: 'Associés (ASCI)' }] },
}
const base = { mode: 'base', message: null, greffe: '3801', exemples: [], lignes: [] }

const ouvrir = async (reponse: ChoixEcranVue | ((demande: unknown) => ChoixEcranVue) = choix) => {
  const pont = installerFauxPont({
    'EcranGenere.Lignes': () => base, 'EcranGenere.Choix': (_code: unknown, demande: unknown) => (typeof reponse === 'function' ? reponse(demande) : reponse),
    'EcranGenere.Geste': () => ({ fait: true, sansEcrivain: false, ids: ['1'], message: 'Enregistré.', editions: [] }),
    'EcranGenere.Verifier': () => ({ fait: false, sansEcrivain: false, ids: [], message: '', erreurs: [], propositions: {} }),
  })
  const vue = render(<EcranGenere descripteur={mb1} />)
  await waitFor(() => expect(vue.container.querySelector('.rig-eg-note')).not.toBeNull())
  fireEvent.change(vue.getByLabelText('N° de la demande'), { target: { value: 'D2600000001' } })
  return { pont, ...vue }
}
const etape = (v: { container: HTMLElement }, titre: string) => fireEvent.click([...v.container.querySelectorAll<HTMLButtonElement>('.rig-frise__bouton')].find((b) => b.textContent!.includes(titre))!)

/** Une section : toutes sont a l'ecran (la mosaïque, conv-3290), et une personne se montre dans chacune de celles qui la changent. */
const dans = (v: { container: HTMLElement }, titre: string) => within(v.container.querySelector<HTMLElement>(`.rig-bloc[aria-label="${titre}"]`)!)

describe('les inscrits du dossier se choisissent', () => {
  it('un gérant part, un autre arrive, un associé déménage : l’écrivain reçoit les codes et les noms de la base, sans qu’aucun soit tapé', async () => {
    const v = await ouvrir()
    etape(v, 'Dirigeants')
    // Sa fonction en clair, jamais le code ; la liste vide « Dirigeants qui partent » n'encombre pas l'étape.
    const gerant = await dans(v, 'Dirigeants').findByLabelText('Ce qui arrive à MODELE Anne (Gérant)')
    expect(v.queryByText('Dirigeants qui partent')).toBeNull()
    fireEvent.change(gerant, { target: { value: '0' } })
    expect((v.getByRole('checkbox', { name: 'Dirigeants (DSTE)' }) as HTMLInputElement).checked).toBe(true)
    expect(v.getByRole('group', { name: 'Dirigeants qui partent : Gérant · MODELE Anne' })).toBeTruthy()

    fireEvent.click(v.getByRole('button', { name: 'Ajouter un dirigeant' }))
    const fonction = v.getByLabelText('Fonction 1')
    fireEvent.click(fonction)
    fireEvent.click(v.getByRole('option', { name: 'Gérant (GERAN)' }))
    fireEvent.change(v.getByLabelText('Nom 1'), { target: { value: 'NEUVE' } })

    fireEvent.change(dans(v, 'Dirigeants').getByLabelText('Ce qui arrive à EXEMPLE Paul (Associé)'), { target: { value: '1' } })
    fireEvent.click(v.getByRole('button', { name: 'Déménage : compléter →' }))
    expect(v.container.querySelector('.rig-bloc--actif')?.getAttribute('aria-label')).toBe('Adresse')
    // Menée à l'étape qui le complète : sa voie seule est demandée, sa date d'effet est repliée.
    fireEvent.change(v.getByLabelText('Voie 1'), { target: { value: 'Rue Neuve' } })
    expect(v.queryByLabelText('Date d’effet 1')).toBeNull()

    fireEvent.click([...v.container.querySelectorAll('button')].find((b) => b.textContent === 'Créer')!)
    await waitFor(() => expect(v.pont.appels.mock.calls.some((x) => x[0] === 'EcranGenere.Geste')).toBe(true))
    expect(v.pont.appels.mock.calls.find((x) => x[0] === 'EcranGenere.Geste')![6]).toEqual({
      'Demande reçue › N° de la demande': 'D2600000001', 'Dirigeants › Dirigeants (DSTE)': 'oui', [`Adresse › ${DOMID}`]: 'oui',
      'Dirigeants › Dirigeants qui partent': '[{"Fonction":"GERAN","Nom":"MODELE","Prénoms":"Anne"}]',
      'Dirigeants › Nouveaux dirigeants': '[{"Fonction":"GERAN","Nom":"NEUVE"}]',
      'Adresse › Dirigeants qui déménagent': '[{"Fonction":"ASSO","Nom":"EXEMPLE","Prénoms":"Paul","Voie":"Rue Neuve"}]',
    })
  })

  it('annuler un choix retire sa ligne et décoche la case que plus rien ne demande', async () => {
    const v = await ouvrir()
    etape(v, 'Dirigeants')
    fireEvent.change(await dans(v, 'Dirigeants').findByLabelText('Ce qui arrive à MODELE Anne (Gérant)'), { target: { value: '0' } })
    fireEvent.change(dans(v, 'Dirigeants').getByLabelText('Ce qui arrive à EXEMPLE Paul (Associé)'), { target: { value: '0' } })
    fireEvent.click(v.getByRole('button', { name: 'Annuler « Part » pour MODELE Anne' }))
    expect((v.getByRole('checkbox', { name: 'Dirigeants (DSTE)' }) as HTMLInputElement).checked).toBe(false)
    expect((v.getByRole('checkbox', { name: 'Associés (ASCI)' }) as HTMLInputElement).checked).toBe(true)
    expect(v.getByRole('group', { name: 'Dirigeants qui partent : Associé · EXEMPLE Paul' })).toBeTruthy()
  })

  it('deux changements du même établissement tiennent sur sa ligne', async () => {
    const v = await ouvrir()
    etape(v, 'Établissements')
    const quoi = 'Ce qui arrive à 1 rue du Test (Établissement principal)'
    fireEvent.change(await v.findByLabelText(quoi), { target: { value: '0' } })
    fireEvent.change(v.getByLabelText(quoi), { target: { value: '0' } })
    fireEvent.change(v.getByLabelText('Enseigne 1'), { target: { value: 'AU TEST' } })
    fireEvent.click([...v.container.querySelectorAll('button')].find((b) => b.textContent === 'Créer')!)
    await waitFor(() => expect(v.pont.appels.mock.calls.some((x) => x[0] === 'EcranGenere.Geste')).toBe(true))
    const valeurs = v.pont.appels.mock.calls.find((x) => x[0] === 'EcranGenere.Geste')![6] as Record<string, string>
    expect(valeurs['Établissements › Établissements modifiés']).toBe('[{"Évènements":"ENSE+NOCOM","Établissement":"principal","Enseigne":"AU TEST"}]')
  })

  it('un geste sans libellé montre ce qui est inscrit sans rien proposer (le domicile avant de le changer)', async () => {
    const v = await ouvrir()
    etape(v, 'Commerçant')
    expect(await v.findByText('MODELE Lucie')).toBeTruthy()
    expect(v.getByText('domicile 4 rue de l’Exemple 38000 VILLE')).toBeTruthy()
    expect(v.queryByLabelText('Ce qui arrive à MODELE Lucie (Commerçant)')).toBeNull()
    expect(v.getByLabelText('N° de voie')).toBeTruthy()
  })

  it('taper le code marche toujours, et le libellé s’affiche en quittant le champ', async () => {
    const v = await ouvrir()
    etape(v, 'Dirigeants')
    await dans(v, 'Dirigeants').findByLabelText('Ce qui arrive à MODELE Anne (Gérant)')
    fireEvent.click(v.getByRole('button', { name: 'Ajouter un dirigeant' }))
    const fonction = v.getByLabelText('Fonction 1') as HTMLInputElement
    fireEvent.focus(fonction)
    fireEvent.input(fonction, { target: { value: 'asso' } })
    fireEvent.blur(fonction)
    await waitFor(() => expect((v.getByLabelText('Fonction 1') as HTMLInputElement).value).toBe('Associé (ASSO)'))
    expect((v.getByRole('checkbox', { name: 'Associés (ASCI)' }) as HTMLInputElement).checked).toBe(true)
  })

  it('sans dossier connu, le motif le dit et les listes restent saisissables', async () => {
    const v = await ouvrir({ dossier: null, motif: 'Sans serveur : les personnes inscrites ne se lisent pas.', inscrits: {}, listes: {} })
    etape(v, 'Dirigeants')
    expect(await v.findByText('Sans serveur : les personnes inscrites ne se lisent pas.')).toBeTruthy()
    fireEvent.click(v.getAllByRole('button', { name: 'Ajouter une ligne' })[0]!)
    expect(v.getByLabelText('Nom 1')).toBeTruthy()
  })

  const autre: ChoixEcranVue = { ...choix, dossier: '2021 B 00202 · AUTRE SARL', inscrits: { dirigeants: [inscrit('Gérant', 'TIERS Jean', { fonction: 'GERAN', nom: 'TIERS', prenoms: 'Jean', case: 'Dirigeants (DSTE)' })] } }
  const changerDeDemande = (v: { getByLabelText: (t: string) => HTMLElement }, numero: string) => fireEvent.change(v.getByLabelText('N° de la demande'), { target: { value: numero } })

  it('la demande change de dossier : ce qui vient de l’autre se dit, rien ne s’efface seul, un clic le retire avec sa case', async () => {
    const v = await ouvrir((d) => (d === 'D2600000002' ? autre : choix))
    fireEvent.change(await dans(v, 'Dirigeants').findByLabelText('Ce qui arrive à MODELE Anne (Gérant)'), { target: { value: '0' } })
    expect(v.queryByRole('alert')).toBeNull()
    changerDeDemande(v, 'D2600000002')
    const alerte = await waitFor(() => { const a = v.container.querySelector('.rig-inscrits__ailleurs'); expect(a).not.toBeNull(); return a! })
    expect(alerte.textContent).toContain('2020 D 00101 · SCI DE L’EXEMPLE')
    expect(alerte.textContent).toContain('Gérant MODELE Anne, « Part »')
    expect(v.getByRole('group', { name: 'Dirigeants qui partent : ligne 1' })).toBeTruthy()
    // Un choix du nouveau dossier n'est pas dans l'avertissement, et reste quand l'autre ligne se retire.
    fireEvent.change(dans(v, 'Dirigeants').getByLabelText('Ce qui arrive à TIERS Jean (Gérant)'), { target: { value: '0' } })
    fireEvent.click(v.getByRole('button', { name: 'Retirer cette ligne' }))
    expect(v.container.querySelector('.rig-inscrits__ailleurs')).toBeNull()
    expect(v.queryByText(/MODELE Anne/)).toBeNull()
    expect((v.getByRole('checkbox', { name: 'Dirigeants (DSTE)' }) as HTMLInputElement).checked).toBe(true)
    fireEvent.click(v.getByRole('button', { name: 'Annuler « Part » pour TIERS Jean' }))
    expect((v.getByRole('checkbox', { name: 'Dirigeants (DSTE)' }) as HTMLInputElement).checked).toBe(false)
  })

  it('l’ancien numéro remis, l’avertissement s’en va et la ligne est toujours là ; seule ligne retirée, sa case se décoche', async () => {
    const v = await ouvrir((d) => (d === 'D2600000002' ? autre : choix))
    fireEvent.change(await dans(v, 'Dirigeants').findByLabelText('Ce qui arrive à MODELE Anne (Gérant)'), { target: { value: '0' } })
    changerDeDemande(v, 'D2600000002')
    await v.findByRole('button', { name: 'Retirer cette ligne' })
    changerDeDemande(v, 'D2600000001')
    await waitFor(() => expect(v.container.querySelector('.rig-inscrits__ailleurs')).toBeNull())
    expect(v.getByRole('group', { name: 'Dirigeants qui partent : Gérant · MODELE Anne' })).toBeTruthy()
    changerDeDemande(v, 'D2600000002')
    fireEvent.click(await v.findByRole('button', { name: 'Retirer cette ligne' }))
    expect((v.getByRole('checkbox', { name: 'Dirigeants (DSTE)' }) as HTMLInputElement).checked).toBe(false)
  })
})
