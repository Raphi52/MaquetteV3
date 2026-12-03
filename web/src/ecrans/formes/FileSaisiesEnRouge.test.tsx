// LES SAISIES D'UNE FILE EN ROUGE (lot 5 du plan-0b5d53ce, 03/12/2026) : quand l'ecrivain d'une File refuse une saisie de l'action
// (« Injonctions comptes annuels » : InjonctionsIsurv.SaisieAsync nomme « Date du cabinet », « Type du cabinet à créer », « Juge »...),
// CE champ passe en rouge avec le message de RIG v2 ; plusieurs champs d'un meme refus le portent chacun. Le rouge d'une LIGNE refusee
// est prouve par ChampsEnRouge.test.tsx (« un geste refusé met en rouge la ligne ») ; l'ecriture des champs nommes, par le banc
// EcransGeneresBaseCheck (PROC_DCA_INJ.gestes blocs 6 et 6 bis, lignes « erreur: »). Le faux pont joue le C#.

import { afterEach, describe, expect, it } from 'vitest'
import { cleanup, fireEvent, render, waitFor } from '@testing-library/react'
import { EcranGenere } from '../EcranGenere'
import type { ChampEcranVue, DescripteurEcranVue, LigneEcranVue } from '../../plan/types'
import { installerFauxPont, retirerFauxPont } from '../../test/faux-pont'

afterEach(() => { cleanup(); retirerFauxPont() })

const champ = (libelle: string, type: ChampEcranVue['type'] = 'Texte'): ChampEcranVue => ({ libelle, type, options: [] })

// Le descripteur de PROC_DCA_INJ (Pont/EcransGeneres/Surveiller.cs), reduit a ce que le test lit.
const injonctions: DescripteurEcranVue = {
  code: 'PROC_DCA_INJ', titre: 'Injonctions comptes annuels', forme: 'File', sujet: 'dossiers', recherche: 'Rechercher…', criteres: [],
  valider: 'Générer les injonctions', gestes: ['Générer les injonctions'], rang: 1,
  etats: [{ code: 'AFaire', libelle: 'À traiter', icone: 'a-traiter' }, { code: 'EnCours', libelle: 'En cours', icone: 'saisie-manuelle' }],
  groupes: ['À enjoindre'], marches: [], sections: [], colonnes: [], lignes: [],
  parametres: [champ('Date du cabinet', 'Date'), champ('Cabinet'), champ('Heure d\'appel'), champ('Juge'), champ('Date prévue', 'Date'),
               champ('Type du cabinet à créer')],
}
const dossier: LigneEcranVue = { nom: 'INJ EPSILON SAS', precisions: 'SIREN 518 006 605', groupe: 'À enjoindre', etat: 'AFaire', faites: [],
                                 id: 'dossier:1800605' }
const sansCabinet = 'Aucun cabinet le 16/02/2099 pour la chambre « L14C2 » dans la base du greffe : choisissez une autre date, ou donnez ' +
  '« Type du cabinet à créer » pour le créer (RIG v2 le crée depuis la recherche des cabinets).'

const saisieDe = (c: HTMLElement, libelle: string) => c.querySelector<HTMLInputElement>(`input[aria-label="${libelle}"]`)!
/** Le message rouge sous la saisie (aria-describedby), ou null si elle n'est pas en rouge. */
function rouge(c: HTMLElement, libelle: string): string | null {
  const s = saisieDe(c, libelle)
  if (s.getAttribute('aria-invalid') !== 'true') return null
  return c.querySelector(`#${CSS.escape(s.getAttribute('aria-describedby')!)}`)?.textContent ?? ''
}
const bouton = (c: HTMLElement, texte: string) => [...c.querySelectorAll('button')].find((b) => b.textContent === texte)!

describe('File : l’écrivain refuse une saisie de l’action, elle passe en rouge avec son message', () => {
  async function generer(reponse: unknown) {
    const pont = installerFauxPont({
      'EcranGenere.Lignes': () => ({ mode: 'base', message: null, greffe: '9201', lignes: [dossier], exemples: [] }),
      'EcranGenere.Geste': () => reponse,
    })
    const { container } = render(<EcranGenere descripteur={injonctions} />)
    await waitFor(() => expect(container.querySelector('tbody input[type="checkbox"]')).not.toBeNull())
    fireEvent.change(saisieDe(container, 'Cabinet'), { target: { value: 'L14C2' } })
    fireEvent.click(container.querySelector('tbody input[type="checkbox"]')!)
    fireEvent.click(bouton(container, 'Générer les injonctions'))
    await waitFor(() => expect(pont.appels.mock.calls.filter((x) => x[0] === 'EcranGenere.Geste')).toHaveLength(1))
    return container
  }

  it('aucun cabinet à la date : « Date du cabinet » et « Type du cabinet à créer » rouges, chacun avec le message ; les autres non', async () => {
    const c = await generer({ fait: false, message: sansCabinet, sansEcrivain: false, ids: [],
      erreurs: [{ champ: 'Date du cabinet', message: sansCabinet }, { champ: 'Type du cabinet à créer', message: sansCabinet }] })
    await waitFor(() => expect(rouge(c, 'Type du cabinet à créer')).toBe(sansCabinet))
    expect(rouge(c, 'Date du cabinet')).toBe(sansCabinet)
    expect(rouge(c, 'Juge')).toBeNull()
    expect(rouge(c, 'Cabinet')).toBeNull()
    expect(saisieDe(c, 'Cabinet').value).toBe('L14C2')                      // la saisie reste, a corriger
  })

  it('jumeau : le geste est fait, aucune saisie n’est rouge', async () => {
    const c = await generer({ fait: true, message: 'Traitements effectués : 1 injonction pour 1 dossier, rôle 2026OP00004.', sansEcrivain: false,
      ids: ['1800605'], erreurs: [] })
    await waitFor(() => expect(c.textContent).toContain('Traitements effectués'))
    for (const l of ['Date du cabinet', 'Type du cabinet à créer', 'Juge', 'Cabinet']) expect(rouge(c, l)).toBeNull()
  })
})
