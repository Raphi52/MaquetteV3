import { afterEach, describe, expect, it, vi } from 'vitest'
import { cleanup, fireEvent, render, waitFor } from '@testing-library/react'
import { Palette } from './Palette'
import type { PaletteVue } from '../plan/types'
import type { DossierTrouve } from '../ecrans/affaires/dossiersTrouves'
import { installerFauxPont, retirerFauxPont } from '../test/faux-pont'

afterEach(() => { cleanup(); retirerFauxPont() })

// TRA-008 (lot 7 du plan « Reconstruction de RIG — phase 3 ») : la palette Ctrl K, ouverte depuis n'importe quel ecran, montre ce que le
// texte tape porte dans la base du greffe (procedure collective, instance, affaire) et ouvre sa page. Ce que la base trouve est joue sur
// une vraie base par tests/TransverseAffairesCheck ; ici, la palette DEMANDE au pont, MONTRE et OUVRE.

function vue(texte: string): PaletteVue {
  return {
    texte, filtre: 'tout', filtres: [{ code: 'tout', libelle: 'Tout', nombre: 0 }],
    moi: { signature: 'R. VILAIN', initiales: 'RV', nom: 'Raphael' }, agents: [], travail: [], travailTrouve: 0, pieces: [],
    dossierDesPieces: '', numeroDesPieces: '', horsGreffe: [],
    bilan: { jour: 'jeudi 18 decembre', horsDelai: 0, arriveesDuJour: 0, mAttendent: 0, plusAncienne: 0 },
    sirenInconnu: null, ecrans: [], elements: [], ancree: false, depots: [], avis: null, actions: [], nationale: null,
  }
}

const instance: DossierTrouve = {
  nature: 'instance', numero: '2026CI00022', nom: 'La SA MATEC HOLDING # LA SA 3C', detail: 'Instance · RG 2026004395 · enrôlée le 06/04/2026',
  aOuvrir: '2026CI00022',
}
const affaireSansDossier: DossierTrouve = { nature: 'affaire', numero: '12', nom: 'Affaire MU', detail: 'Affaire · sans demande', aOuvrir: null }

function rendre(texte: string, elements: DossierTrouve[], bilan?: PaletteVue['bilan']) {
  const pont = installerFauxPont({
    'EcranRechAffaires.TrouverDossiers': () => ({ elements }),
    'EcranBodacc.Chercher': () => ({ mode: 'serveur', message: null, annonces: [], total: 0 }),
  })
  const plan = vi.fn<(nom: string, valeur?: unknown) => void>()
  const r = render(<Palette vue={{ ...vue(texte), ...(bilan ? { bilan } : {}) }} plan={plan} />)
  const titres = () => [...r.container.querySelectorAll('.rig-palette__liste > .rig-palette__groupe > .rig-palette__titre')].map((t) => t.textContent)
  const onglets = () => [...r.container.querySelectorAll('.rig-palette__source')].map((o) => o.textContent)
  const champ = () => r.container.querySelector<HTMLInputElement>('.rig-palette__champ')!
  return { ...r, pont, plan, titres, onglets, champ }
}

describe('Palette — dossiers, affaires et instances de la base (TRA-008)', () => {
  it('TRA-008 CA05 : le numero tape part au pont ; l\'instance trouvee s\'affiche dans son onglet et Entree ouvre sa page', async () => {
    const p = rendre('2026CI00022', [instance])
    await waitFor(() => expect(p.titres()).toEqual(['Dossiers, affaires et instances1']))
    expect(p.pont.appels).toHaveBeenCalledWith('EcranRechAffaires.TrouverDossiers', '2026CI00022')
    expect(p.onglets()).toContain('Dossiers et affaires1')
    const ligne = p.container.querySelector('.rig-palette__ligne--choisie')!
    expect(ligne.textContent).toBe('2026CI00022La SA MATEC HOLDING # LA SA 3CInstance · RG 2026004395 · enrôlée le 06/04/2026Instance›')
    expect(p.container.querySelector('.rig-palette__apercu')!.textContent).toContain('Entree ouvre sa page (2026CI00022)')

    fireEvent.keyDown(p.champ(), { key: 'Enter' })
    expect(p.plan).toHaveBeenCalledWith('paletteAller', { nature: 'aff', cle: '2026CI00022' })
  })

  it('TRA-008 CA05 : une affaire sans dossier a ouvrir se copie ; sans resultat, l\'onglet n\'apparait pas', async () => {
    const p = rendre('12', [affaireSansDossier])
    await waitFor(() => expect(p.titres()).toEqual(['Dossiers, affaires et instances1']))
    expect(p.container.querySelector('.rig-palette__apercu')!.textContent).toContain('sans dossier ni instance a ouvrir')
    fireEvent.keyDown(p.champ(), { key: 'Enter' })
    expect(p.plan).not.toHaveBeenCalledWith('paletteAller', expect.anything())

    cleanup(); retirerFauxPont()
    const vide = rendre('zzz', [])
    await waitFor(() => expect(vide.pont.appels).toHaveBeenCalledWith('EcranRechAffaires.TrouverDossiers', 'zzz'))
    expect(vide.onglets().some((o) => o?.startsWith('Dossiers et affaires'))).toBe(false)
  })

  // Lot 46 : branchee a un serveur, le bilan ne garde que ce qu'une route sert (« hors delai », chiffres de l'accueil TRA-003) ;
  // un chiffre null ne s'affiche pas, plus aucun ne laisse le bilan vide. Le pont qui rend ces null : tests/PaletteCheck (TRA-008 CA05).
  it('TRA-008 CA05 : branchee a la base, un chiffre du bilan que la base ne sert pas est masque', () => {
    const mini = (b: PaletteVue['bilan']) => {
      cleanup(); retirerFauxPont()
      return rendre('', [], b).container.querySelector('.rig-palette__mini')?.textContent ?? null
    }
    expect(mini({ jour: 'mardi 22 decembre', horsDelai: 3, arriveesDuJour: null, mAttendent: null, plusAncienne: null })).toBe('3hors delai')
    expect(mini({ jour: 'mardi 22 decembre', horsDelai: null, arriveesDuJour: null, mAttendent: null, plusAncienne: null })).toBeNull()
    expect(mini({ jour: 'mercredi 9 septembre', horsDelai: 2, arriveesDuJour: 3, mAttendent: 4, plusAncienne: 4 })).toBe('2hors delai4m attendent')
  })
})
