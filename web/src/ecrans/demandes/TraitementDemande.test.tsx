// Le traitement d'une demande a l'ecran (lot 2 de la phase 3) : ce que la saisie guidee envoie a « Interrompre » et ce que « Traiter »
// rend a l'agent. Les regles elles-memes (etats, droits, verrous) sont jouees sur une vraie base par tests/TransverseDemandesCheck.
import { cleanup, fireEvent, render, screen, waitFor } from '@testing-library/react'
import { afterEach, describe, expect, it, vi } from 'vitest'
import { SaisieCourante, SaisieDeLEcran } from '../../brouillons'
import { installerFauxPont, retirerFauxPont } from '../../test/faux-pont'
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
