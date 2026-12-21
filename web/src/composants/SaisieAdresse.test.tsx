// TRA-023 CA06 (lot 4 du plan « Reconstruction de RIG — phase 3 », 18/12/2026) : le composant UNIQUE de saisie d'une adresse et d'une
// identite (SaisieAdresse.tsx), branche aux listes de reference du greffe par le pont (Pont/ReferencesCommunes.cs, joue ici par le faux
// pont), et la liste postale dans les formulaires generes (commun.tsx, Sections). Les regles du serveur ont leur banc :
// tests/TransverseReferencesCheck.

import { afterEach, describe, expect, it } from 'vitest'
import { useState } from 'react'
import { cleanup, fireEvent, render, screen, waitFor } from '@testing-library/react'
import { ChampCommune, SaisieAdresse, codePostalDuChamp, lignesAdresse, type AdresseSaisie, type IdentiteSaisie } from './SaisieAdresse'
import { Sections } from '../ecrans/formes/commun'
import { installerFauxPont, retirerFauxPont } from '../test/faux-pont'
import type { MarcheEcranVue } from '../plan/types'

afterEach(() => { cleanup(); retirerFauxPont() })

const commune = (nom: string, codePostal: string, insee: string) =>
  ({ nom, codePostal, insee, departement: codePostal.slice(0, 2), affichage: `${nom} (${codePostal})` })
const POSTALE: Record<string, ReturnType<typeof commune>[]> = {
  '51': [commune('BEZANNES', '51430', '51058'), commune('REIMS', '51100', '51454'), commune('SAINT-BRICE-COURCELLES', '51370', '51486'),
         commune('TINQUEUX', '51430', '51573')],
  '51370': [commune('SAINT-BRICE-COURCELLES', '51370', '51486')],
}
const liste = (nom: string, valeurs: [string, string][]) =>
  ({ liste: nom, libelle: nom, message: null, valeurs: valeurs.map(([code, libelle]) => ({ code, libelle, saisissable: true, affichage: libelle })) })
const LISTES: Record<string, ReturnType<typeof liste>> = {
  pays: liste('pays', [['BEL', 'Belgique'], ['FRA', 'France']]),
  typesVoie: liste('typesVoie', [['AV', 'Avenue'], ['RUE', 'Rue']]),
  civilites: liste('civilites', [['MME', 'Madame'], ['M', 'Monsieur']]),
  nationalites: liste('nationalites', [['FRANCAISE', 'Française']]),
  departements: liste('departements', [['51', 'Marne']]),
}
function pont() {
  return installerFauxPont({
    'References.Communes': (cp) => ({ communes: POSTALE[String(cp)] ?? [], message: POSTALE[String(cp)] ? null : `Aucune commune pour le code postal ${String(cp)}.` }),
    'References.Liste': (nom) => LISTES[String(nom)] ?? { liste: nom, libelle: '', valeurs: [], message: 'inconnue' },
  })
}
const champ = (nom: string) => screen.getByLabelText(nom, { selector: 'input' })
const options = () => [...document.querySelectorAll('.rig-suggestions[role="listbox"] [role="option"]')].map((o) => o.textContent)
function choisir(texte: string) {
  const option = [...document.querySelectorAll('.rig-suggestions[role="listbox"] [role="option"]')].find((o) => o.textContent === texte)
  if (!option) throw new Error(`option absente : ${texte} (${options().join(', ')})`)
  fireEvent.click(option)
}

function Adresse({ depart = {}, identite }: { depart?: AdresseSaisie; identite?: IdentiteSaisie }) {
  const [a, poser] = useState<AdresseSaisie>(depart)
  const [i, poserI] = useState<IdentiteSaisie | undefined>(identite)
  return <>
    <SaisieAdresse adresse={a} changer={poser} identite={i} changerIdentite={poserI} />
    <output data-testid="adresse">{JSON.stringify(a)}</output>
  </>
}
const tenue = () => JSON.parse(screen.getByTestId('adresse').textContent ?? '{}') as AdresseSaisie

describe('SaisieAdresse : le composant unique de saisie d’une adresse et d’une identité (TRA-023)', () => {
  it('TRA-023 CA06 : la liste postale du code postal saisi ; prendre une commune pose la commune et son code postal', async () => {
    const p = pont()
    render(<Adresse />)
    fireEvent.input(champ('Code postal'), { target: { value: '51' } })
    await waitFor(() => expect(p.appels).toHaveBeenCalledWith('References.Communes', '51', 'FRA', false))
    await screen.findByPlaceholderText('4 communes pour 51 : choisir…')
    fireEvent.click(champ('Commune'))
    expect(options()).toEqual(['BEZANNES (51430)', 'REIMS (51100)', 'SAINT-BRICE-COURCELLES (51370)', 'TINQUEUX (51430)'])
    choisir('REIMS (51100)')
    expect(tenue()).toMatchObject({ codePostal: '51100', commune: 'REIMS' })
    expect(options()).toEqual([])   // la commune prise, la liste se referme
    expect(screen.getByRole('note', { name: "Adresse telle qu'elle s'imprimera" }).textContent).toBe('51100 REIMS')
  })

  it('TRA-023 CA06 : un code postal complet d’une seule commune la prend d’office (la liste de RIG v2 n’a qu’une ligne)', async () => {
    pont()
    render(<Adresse />)
    fireEvent.input(champ('Code postal'), { target: { value: '51370' } })
    await waitFor(() => expect(tenue()).toMatchObject({ codePostal: '51370', commune: 'SAINT-BRICE-COURCELLES' }))
  })

  it('TRA-023 CA06 (jumeau) : à l’étranger, pas de liste postale : la commune est libre ; moins de deux chiffres non plus', async () => {
    const p = pont()
    render(<Adresse depart={{ pays: 'Belgique' }} />)
    fireEvent.input(champ('Code postal'), { target: { value: '1000' } })
    fireEvent.input(champ('Commune'), { target: { value: 'Bruxelles' } })
    await new Promise((r) => setTimeout(r, 400))
    expect(p.appels.mock.calls.filter(([nom]) => nom === 'References.Communes')).toEqual([])
    expect(tenue()).toMatchObject({ pays: 'Belgique', codePostal: '1000', commune: 'Bruxelles' })
    expect(lignesAdresse(tenue(), 'Belgique')).toEqual(['1000 BRUXELLES', 'Belgique'])
  })

  it('TRA-023 CA06 : un code postal sans commune le dit sous le champ', async () => {
    pont()
    render(<Adresse />)
    fireEvent.input(champ('Code postal'), { target: { value: '99' } })
    expect(await screen.findByText('Aucune commune pour le code postal 99.')).toBeTruthy()
  })

  it('TRA-023 CA06 : l’identité prend ses listes d’état civil ; née à l’étranger, ni département ni commune de la liste', async () => {
    const p = pont()
    render(<Adresse identite={{}} />)
    await waitFor(() => expect(p.appels.mock.calls.map(([nom, l]) => `${String(nom)}:${String(l)}`).filter((x) => x.startsWith('References.Liste')).sort())
      .toEqual(['References.Liste:civilites', 'References.Liste:departements', 'References.Liste:nationalites', 'References.Liste:pays', 'References.Liste:typesVoie']))
    await waitFor(() => { fireEvent.click(champ('Civilité')); expect(options()).toEqual(['Madame', 'Monsieur']) })
    expect(champ('Département de naissance')).toBeTruthy()
    expect(champ('Commune de naissance')).toBeTruthy()
    fireEvent.input(champ('Pays de naissance'), { target: { value: 'Belgique' } })
    expect(screen.queryByLabelText('Département de naissance')).toBeNull()
    expect(champ('Lieu de naissance')).toBeTruthy()
  })
})

describe('La liste postale dans les formulaires générés (Sections, commun.tsx)', () => {
  it('TRA-023 CA06 : un champ « Commune » que suit le « Code postal » de sa section prend la liste postale ; les deux champs se posent', async () => {
    pont()
    const siege: MarcheEcranVue = {
      titre: 'Siège et établissement', consigne: '', obligatoire: true,
      champs: [{ libelle: 'Voie', type: 'Texte', options: [] }, { libelle: 'Code postal', type: 'Texte', options: [], obligatoire: true },
               { libelle: 'Commune', type: 'Texte', options: [], obligatoire: true }],
    }
    function Ecran() {
      const [saisies, poser] = useState<Record<string, string>>({})
      return <>
        <Sections sections={[siege]} saisies={saisies} changer={(cle, v) => poser((s) => ({ ...s, [cle]: v }))} />
        <output data-testid="saisies">{JSON.stringify(saisies)}</output>
      </>
    }
    render(<Ecran />)
    fireEvent.input(champ('Code postal'), { target: { value: '51' } })
    await screen.findByPlaceholderText('4 communes pour 51 : choisir…')
    fireEvent.click(champ('Commune'))
    choisir('TINQUEUX (51430)')
    expect(JSON.parse(screen.getByTestId('saisies').textContent ?? '{}')).toMatchObject({
      'Siège et établissement › Code postal': '51430', 'Siège et établissement › Commune': 'TINQUEUX',
    })
  })

  it('TRA-023 CA06 : quels champs sont une commune à liste postale', () => {
    const siege = ['Code postal', 'Commune', 'Ville', 'Localité', 'Domicile — code postal', 'Domicile — commune', 'Commune de naissance']
    expect(codePostalDuChamp(siege, 'Commune')).toBe('Code postal')
    expect(codePostalDuChamp(siege, 'Localité')).toBe('Code postal')
    expect(codePostalDuChamp(siege, 'Domicile — commune')).toBe('Domicile — code postal')
    expect(codePostalDuChamp(siege, 'Commune de naissance')).toBeNull()
    expect(codePostalDuChamp(['Commune'], 'Commune')).toBeNull()
  })

  it('TRA-023 CA06 : sans serveur, le motif s’affiche et la commune reste libre', async () => {
    installerFauxPont({ 'References.Communes': () => ({ communes: [], message: 'RIG n’est pas branché sur le serveur d’un greffe.' }) })
    function Champ() {
      const [v, poser] = useState('')
      return <ChampCommune libelle="Commune" codePostal="51100" valeur={v} changer={poser} choisir={poser} />
    }
    render(<Champ />)
    expect(await screen.findByText('RIG n’est pas branché sur le serveur d’un greffe.')).toBeTruthy()
    fireEvent.input(champ('Commune'), { target: { value: 'Reims' } })
    expect((champ('Commune') as HTMLInputElement).value).toBe('Reims')
  })
})
