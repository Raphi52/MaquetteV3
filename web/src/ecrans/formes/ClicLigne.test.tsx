// LE CLIC SUR UNE LIGNE (conv-3050, 21/12/2026) : « ya des menus ou j'arrive sur une liste et puis plus rien il se passe rien quand je click
// sur un element de la liste ». Cause lue : TableLignes (commun.tsx) ne branchait le clic de la rangee que sur `ouvrir`, que seules les
// formes Fiche, Consultation (Resultats.tsx) et Saisie passent. File (52 procedures du menu), Audience, Operation et les formes par lot
// n'en passent pas : la rangee prenait la main et le voile du survol (.rig-table tbody tr, rig-accueil.css), et le clic ne faisait rien --
// seuls le chevron et la case reagissaient. La regle : un clic sur la rangee fait ce que fait son chevron (deplier son detail) ; sans
// detail, il coche sa case ; sans l'un ni l'autre, la rangee est inerte (ni main ni voile).

import { afterEach, describe, expect, it, vi } from 'vitest'
import { cleanup, fireEvent, render, waitFor, within } from '@testing-library/react'
import { EcranGenere } from '../EcranGenere'
import { TableLignes, type LigneTenue } from './commun'
import type { DescripteurEcranVue, LigneEcranVue } from '../../plan/types'
import { installerFauxPont, retirerFauxPont } from '../../test/faux-pont'

afterEach(() => { cleanup(); retirerFauxPont() })

const relances: DescripteurEcranVue = {
  code: 'PROC_DBE_RELANCE', titre: 'Relances beneficiaires', forme: 'File', sujet: 'entreprises', recherche: 'Rechercher…', criteres: [],
  valider: 'Générer les courriers de relance', gestes: ['Générer les courriers de relance'], rang: 1,
  etats: [{ code: 'AFaire', libelle: 'À relancer', icone: 'a-traiter' }, { code: 'Validee', libelle: 'Relancée', icone: 'valide' }],
  groupes: ['DBE non déposée'], marches: [], parametres: [], colonnes: [], lignes: [],
  sections: [{ titre: 'Relance', consigne: 'Le courrier part au représentant légal.', obligatoire: false, champs: [] }],
}
const axe: LigneEcranVue = { nom: 'AXE SAS', precisions: 'Relance 1 due', groupe: 'DBE non déposée', etat: 'AFaire', faites: [], id: 'dossier:1' }
const sldi: LigneEcranVue = { nom: 'SLDI', precisions: 'Relance 1 due', groupe: 'DBE non déposée', etat: 'AFaire', faites: [], id: 'dossier:2' }

const rangee = (c: HTMLElement, nom: string) =>
  [...c.querySelectorAll<HTMLTableRowElement>('tbody tr:not(.rig-eg-detail)')].find((tr) => tr.textContent?.includes(nom))!

describe('Un clic sur une ligne d’écran généré fait quelque chose', () => {
  it('File : cliquer la ligne déplie son détail, comme le chevron ; un second clic le replie', async () => {
    installerFauxPont({ 'EcranGenere.Lignes': () => ({ mode: 'base', message: null, greffe: '3801', lignes: [axe, sldi], exemples: [] }) })
    const { container } = render(<EcranGenere descripteur={relances} />)
    await waitFor(() => expect(rangee(container, 'AXE SAS')).toBeTruthy())
    const ligne = rangee(container, 'AXE SAS')
    expect(ligne.className).toContain('rig-eg-ligne--ouvrable')

    fireEvent.click(within(ligne).getByText('AXE SAS'))
    expect(container.querySelectorAll('.rig-eg-detail')).toHaveLength(1)
    expect(ligne.nextElementSibling?.className).toBe('rig-eg-detail')
    expect(ligne.nextElementSibling?.textContent).toContain('Le courrier part au représentant légal.')

    fireEvent.click(within(ligne).getByText('AXE SAS'))
    expect(container.querySelector('.rig-eg-detail')).toBeNull()
  })

  it('File : la case et le menu « … » gardent leur geste, sans déplier la ligne', async () => {
    installerFauxPont({ 'EcranGenere.Lignes': () => ({ mode: 'base', message: null, greffe: '3801', lignes: [axe, sldi], exemples: [] }) })
    const { container } = render(<EcranGenere descripteur={relances} />)
    await waitFor(() => expect(rangee(container, 'SLDI')).toBeTruthy())
    const ligne = rangee(container, 'SLDI')
    const caseLigne = within(ligne).getByRole('checkbox') as HTMLInputElement
    fireEvent.click(caseLigne)
    expect(caseLigne.checked).toBe(true)
    fireEvent.click(within(ligne).getByRole('button', { name: 'Actions — SLDI' }))
    expect(container.querySelector('.rig-eg-detail')).toBeNull()
  })

  const d: DescripteurEcranVue = { ...relances, forme: 'Fiche', sections: [] }
  const tenue = (l: LigneEcranVue, i: number): LigneTenue => ({ ...l, i })

  it('sans détail (formes par lot) : cliquer la ligne coche sa case ; une ligne figée ne se coche pas', () => {
    const basculer = vi.fn()
    const lignes = [tenue(axe, 0), tenue({ ...sldi, etat: 'Validee' }, 1)]
    const { container } = render(
      <TableLignes d={d} vue={null} lignes={lignes} total={2}
                   cases={{ cochees: new Set(), basculer, cochable: (l) => l.etat === 'AFaire' }} />)
    fireEvent.click(within(rangee(container, 'AXE SAS')).getByText('AXE SAS'))
    expect(basculer).toHaveBeenCalledWith(0)
    expect(rangee(container, 'AXE SAS').className).toContain('rig-eg-ligne--ouvrable')
    fireEvent.click(within(rangee(container, 'SLDI')).getByText('SLDI'))
    expect(basculer).toHaveBeenCalledTimes(1)
    expect(rangee(container, 'SLDI').className).toContain('rig-table__ligne--inerte')
  })

  it('ni détail, ni case, ni ouverture : la ligne est inerte (ni main ni voile au survol)', () => {
    const { container } = render(<TableLignes d={d} vue={null} lignes={[tenue(axe, 0)]} total={1} />)
    expect(rangee(container, 'AXE SAS').className).toContain('rig-table__ligne--inerte')
  })
})
