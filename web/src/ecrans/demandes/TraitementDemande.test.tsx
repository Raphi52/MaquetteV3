// Le traitement d'une demande a l'ecran (lot 2 de la phase 3) : ce que la saisie guidee envoie a « Interrompre » et ce que « Traiter »
// rend a l'agent. Les regles elles-memes (etats, droits, verrous) sont jouees sur une vraie base par tests/TransverseDemandesCheck.
import { cleanup, fireEvent, render, screen, waitFor } from '@testing-library/react'
import { afterEach, describe, expect, it, vi } from 'vitest'
import { SaisieCourante, SaisieDeLEcran } from '../../brouillons'
import { installerFauxPont, retirerFauxPont } from '../../test/faux-pont'
import { enRetraits } from './EvenementsAttendus'
import { horodatage, lignesSaisie, PanneauModifier, PanneauReprise, type RepriseDemande } from './TraitementDemande'
import { numeroDemandeSaisie, saisieAGarder } from '../../plan/Etapes'
import type { ChampSaisieVue, EtapesVue } from '../../plan/types'
import { etapes, page } from '../../test/plan'

afterEach(cleanup)

function champ(colonne: string, valeur: string): ChampSaisieVue {
  return { libelle: colonne, colonne, type: 'text', exemple: '', obligatoire: false, largeur: 'moitie', choix: [], valeur, refus: null, manque: false }
}
/** Seules les etapes depliees portent leurs champs (PageEtapeVue.ouverte). */
function vue(pages: Array<{ code: string; champs: ChampSaisieVue[] }>, controle: ChampSaisieVue[] = []): EtapesVue {
  return etapes({ courante: 2, pages: pages.map((p) => page(p.code, p.code, { ouverte: p.champs.length > 0, champs: p.champs })), controle })
}

describe('Interrompre depuis la saisie guidee (TRA-021)', () => {
  it('la demande vient de l\'etape Demande depliee ; repliee ou vide, aucune', () => {
    expect(numeroDemandeSaisie(vue([{ code: 'DEMANDE', champs: [champ('DMND_NUM_DEMANDE', ' D2600000010 ')] }]))).toBe('D2600000010')
    expect(numeroDemandeSaisie(vue([{ code: 'DEMANDE', champs: [] }]))).toBeNull()
    expect(numeroDemandeSaisie(vue([{ code: 'DEMANDE', champs: [champ('DMND_NUM_DEMANDE', '')] }]))).toBeNull()
  })

  it('la saisie gardee : les champs renseignes des etapes depliees et du controle, par etape puis colonne', () => {
    const saisie = saisieAGarder(vue([
      { code: 'DEMANDE', champs: [champ('DMND_NUM_DEMANDE', 'D2600000010'), champ('DMND_LIBELLE_ECRAN', '')] },
      { code: 'CAPITAL', champs: [] },
    ], [champ('MENTION', 'a revoir')]))
    expect(JSON.parse(saisie)).toEqual({ etapes: { DEMANDE: { DMND_NUM_DEMANDE: 'D2600000010' }, CONTROLE: { MENTION: 'a revoir' } } })
  })
})

describe('Modifier une demande, passer a une autre, revenir (conv-3074)', () => {
  afterEach(retirerFauxPont)

  it('chaque demande garde ses champs changes, sur la fiche relue ; « Annuler » les oublie', async () => {
    let dossier = '2020B00010'
    const fiche = (numero: string) => ({ numero, empreinte: 'e', nom: 'Demande ' + numero, libelle: '', libelleEcran: '', dossier, liaison: '',
      processus: 'IMMAT', processusLibelle: 'Immatriculation', etat: 'A', etatsPossibles: [{ valeur: 'A', libelle: 'Arrivee' }], peutCorriger: true,
      processusModifiable: true, enCours: false, enCoursPar: '', saisieGardee: false })
    installerFauxPont({ 'EcranDemandes.Fiche': (n) => ({ mode: 'serveur', message: null, valeur: fiche(String(n)) }) })
    const saisie = new SaisieDeLEcran()
    const vue = (numero: string) => (
      <SaisieCourante.Provider value={saisie}>
        <PanneauModifier key={numero} numero={numero} traitements={['IMMAT']} libellesTraitements={['Immatriculation']} corrigee={() => {}} />
      </SaisieCourante.Provider>)
    const champDe = (libelle: string) => screen.getByLabelText<HTMLInputElement>(libelle)
    const lue = (nom: string) => waitFor(() => expect(champDe('Nom de la demande').value).toBe(nom))
    const { rerender } = render(vue('D1'))
    await lue('Demande D1')
    fireEvent.change(champDe('Nom de la demande'), { target: { value: 'corrige' } })
    rerender(vue('D2'))
    await lue('Demande D2')
    dossier = '2020B00099' // un collegue a corrige le dossier de D1 entre-temps
    rerender(vue('D1'))
    await lue('corrige')
    expect(champDe('N° du dossier affecté').value).toBe('2020B00099')
    fireEvent.click(screen.getByRole('button', { name: 'Annuler' }))
    expect(champDe('Nom de la demande').value).toBe('Demande D1')
    expect(saisie.enCours()).toBe(false)
  })
})

describe('Corriger une demande (XDEMANDE, lot 4 du plan-9ec7f16d)', () => {
  afterEach(retirerFauxPont)

  it('le meme panneau lit la fiche de correction, montre ses champs et envoie ceux qui changent', async () => {
    const envois: Record<string, unknown>[] = []
    const fiche = { numero: 'D1', empreinte: 'e', nom: 'Demande', libelle: '', libelleEcran: '', dossier: '', liaison: '', processus: 'MB1', processusLibelle: 'MB1',
      etat: 'N', etatLibelle: 'Réclamation', etatsPossibles: [{ valeur: 'N', libelle: 'Réclamation' }, { valeur: 'Q', libelle: 'Qualifiée' }], peutCorriger: true,
      processusModifiable: false, enCours: true, enCoursPar: '', agent: '', creation: null, validation: null, saisieGardee: false,
      correction: { lesNumeros: 'F26/1-', poste: 'PC/agent', arriveeSaisie: true, edition: false, inhibee: false, raisonInhibition: '' } }
    installerFauxPont({
      'EcranDemandes.FicheCorrection': () => ({ mode: 'serveur', message: null, valeur: fiche }),
      'EcranDemandes.Corriger': (c) => { envois.push(c as Record<string, unknown>); return { fait: true, message: 'La demande D1 est corrigée.', fiche } },
    })
    render(<PanneauModifier correction numero="D1" traitements={['MB1']} libellesTraitements={['MB1']} corrigee={() => {}} />)
    await waitFor(() => expect(screen.getByLabelText<HTMLInputElement>('Les numéros').value).toBe('F26/1-'))
    fireEvent.click(screen.getByLabelText('Demande en cours'))
    fireEvent.click(screen.getByLabelText('Reprise sans sa saisie'))
    fireEvent.change(screen.getByLabelText('Raison'), { target: { value: 'saisie perdue' } })
    fireEvent.click(screen.getByRole('button', { name: 'Enregistrer' }))
    await waitFor(() => expect(envois).toHaveLength(1))
    expect(envois[0]!.correction).toEqual({ lesNumeros: 'F26/1-', poste: 'PC/agent', arriveeSaisie: true, edition: false, enCours: false, inhibee: true, raisonInhibition: 'saisie perdue' })
  })
})

describe('Traiter : la reprise la ou on l\'a laissee (TRA-021 CA03)', () => {
  const reprise: RepriseDemande = {
    fait: true, message: 'La demande D2600000010 est reprise là où elle a été laissée : étape 3.', dossier: '2020B00010', processus: 'IMMAT',
    etape: 2, saisie: '{"etapes":{"DEMANDE":{"DMND_NOM":"Reprise - KAPPA BANC"}}}', interrompueLe: '2026-12-18T10:05:00', aQualifier: false,
  }

  it('l\'etape et la saisie gardees se lisent, le dossier s\'ouvre', () => {
    const ouvrir = vi.fn()
    const { getByText, getByRole } = render(<PanneauReprise reprise={reprise} ouvrir={ouvrir} qualifier={() => {}} />)
    expect(getByText('Vous en étiez à l’étape 3, interrompue le 18/12/2026 10:05.')).toBeTruthy()
    expect(getByText('etapes › DEMANDE › DMND_NOM : Reprise - KAPPA BANC')).toBeTruthy()
    getByRole('button', { name: 'Ouvrir le dossier 2020B00010' }).click()
    expect(ouvrir).toHaveBeenCalledWith('2020B00010')
  })

  it('une demande arrivee se qualifie d\'abord : « Modifier la demande »', () => {
    const qualifier = vi.fn()
    const { getByRole, queryByRole } = render(<PanneauReprise reprise={{ ...reprise, fait: false, aQualifier: true, etape: null, saisie: null }}
                                                             ouvrir={() => {}} qualifier={qualifier} />)
    expect(queryByRole('button', { name: /Ouvrir le dossier/ })).toBeNull()
    getByRole('button', { name: 'Modifier la demande' }).click()
    expect(qualifier).toHaveBeenCalled()
  })

  it('dates et saisie illisible', () => {
    expect(horodatage('2026-03-02T09:00:00')).toBe('02/03/2026 09:00')
    expect(horodatage('2026-03-02T00:00:00', true)).toBe('02/03/2026')
    expect(horodatage(null)).toBe('')
    expect(lignesSaisie('{pas du json')).toEqual(['{pas du json'])
  })
})

describe('Modifier une demande : l\'evenement attendu, l\'agent, la liasse (lot 2 du plan-30d57fd7)', () => {
  afterEach(retirerFauxPont)

  it('envoie l\'agent, l\'arrivee et l\'evenement changes ; un motif choisi donne son texte ; la liasse ne se lit qu\'ouverte', async () => {
    const envois: unknown[] = []
    const liasses: unknown[] = []
    const fiche = { numero: 'D9', empreinte: 'e', nom: 'Demande', libelle: '', libelleEcran: '', dossier: '', liaison: '', processus: 'MB1', processusLibelle: 'MB1', etat: 'N',
      etatLibelle: 'Reclamation', etatsPossibles: [{ valeur: 'N', libelle: 'Reclamation' }], peutCorriger: true, processusModifiable: false, enCours: false, enCoursPar: '', saisieGardee: false, agent: 'BANC',
      modification: { agent: 101, agents: [{ valeur: '101', libelle: 'BANC Agent' }, { valeur: '102', libelle: 'MARTIN Paul' }], arriveeRegistre: '2026-03-01T00:00:00', auRegistre: true,
        typesEvenement: [{ valeur: 'RINFO', libelle: 'Informations' }], motifs: [{ valeur: 'TJOUIS', libelle: 'Jouissance', texte: 'Copie du bail' }],
        evenements: [{ id: 7, type: 'RINFO', survenu: true, transmission: '2026-03-05T10:12:00', dossier: '', demande: '', suites: [{ id: 3, traitement: '2026-03-05T10:12:00', suite: 'Reclamation', reception: null }], motifs: [] }] } }
    installerFauxPont({
      'EcranDemandes.Fiche': () => ({ mode: 'serveur', message: null, valeur: fiche }),
      'EcranDemandes.Corriger': (c) => { envois.push(c); return { fait: true, message: 'ok', fiche } },
      'EcranDemandes.Liasses': (n, correction) => { liasses.push([n, correction]); return { mode: 'serveur', message: null, valeur: { fichiers: [{ titre: 'Liasse', contenu: '<a><b>1</b></a>' }], message: null } } },
    })
    render(<PanneauModifier numero="D9" traitements={['MB1']} libellesTraitements={['MB1']} corrigee={() => {}} />)
    fireEvent.change(await screen.findByLabelText('Agent de la demande'), { target: { value: '102' } })
    fireEvent.change(screen.getByLabelText('Date d’arrivée au registre'), { target: { value: '2026-02-27' } })
    fireEvent.change(screen.getByLabelText('Régularisation reçue le — Reclamation du 05/03/2026'), { target: { value: '2026-03-09' } })
    fireEvent.click(screen.getByRole('button', { name: 'Ajouter un motif' }))
    fireEvent.change(screen.getByLabelText('Motif 1', { selector: 'select' }), { target: { value: 'TJOUIS' } })
    expect(screen.getByLabelText<HTMLTextAreaElement>('Texte du motif 1, pour l’avis').value).toBe('Copie du bail')
    expect(liasses).toEqual([])
    fireEvent.click(screen.getByRole('button', { name: 'Voir la liasse XML' }))
    await waitFor(() => expect(screen.getByLabelText('Liasse').textContent).toBe('<a>\n  <b>1</b>\n</a>'))
    expect(liasses).toEqual([['D9', false]])
    fireEvent.click(screen.getByRole('button', { name: 'Enregistrer' }))
    await waitFor(() => expect(envois).toHaveLength(1))
    expect(envois[0]).toMatchObject({ agent: 102, arriveeRegistre: '2026-02-27T00:00:00', correction: null,
      evenements: [{ id: 7, transmission: '2026-03-05T10:12:00', suites: [{ id: 3, reception: '2026-03-09T00:00:00' }], motifs: [{ id: null, code: 'TJOUIS', texte: 'Copie du bail' }] }] })
  })

  it('une notification BRIS s\'ouvre dans la visionneuse, avec ce qu\'il reste a faire (lot 19 du plan-30d57fd7)', async () => {
    const ouverts: unknown[] = []
    installerFauxPont({
      'EcranDemandes.Fiche': () => ({ mode: 'serveur', message: null, valeur: { numero: 'D10', empreinte: 'e', nom: 'Notification BRIS - Radiation d\'une succursale - EUID : DEB8537.HRB100018', libelle: '', libelleEcran: '', dossier: '',
        liaison: '', processus: '', processusLibelle: '', etat: 'A', etatLibelle: 'Arrivee', etatsPossibles: [], peutCorriger: true, processusModifiable: false, enCours: false, enCoursPar: '', saisieGardee: false, agent: '', modification: null } }),
      'EcranDemandes.Liasses': () => ({ mode: 'serveur', message: null, valeur: { fichiers: [], message: 'Notification BRIS M-1 : à traiter.', document: 'GUID-1' } }),
      'EcranGedJud.Ouvrir': (n) => { ouverts.push(n); return { mode: 'document', message: null, document: { type: 'image/png', pages: ['AAAA'] }, pages: 1 } },
    })
    render(<PanneauModifier numero="D10" traitements={[]} libellesTraitements={[]} corrigee={() => {}} />)
    fireEvent.click(await screen.findByRole('button', { name: 'Voir la notification BRIS' }))
    expect(await screen.findByText('Notification BRIS M-1 : à traiter.')).toBeTruthy()
    expect(await screen.findByRole('region', { name: 'Notification reçue' })).toBeTruthy()
    expect(ouverts).toEqual(['GUID-1'])
  })

  it('le XML d\'une liasse se lit en retraits, son texte intact', () => {
    expect(enRetraits('<?xml version="1.0"?><l a="1"><n>Jean &amp; fils</n><vide/><m><x>2</x></m></l>'))
      .toBe('<?xml version="1.0"?>\n<l a="1">\n  <n>Jean &amp; fils</n>\n  <vide/>\n  <m>\n    <x>2</x>\n  </m>\n</l>')
  })
})
