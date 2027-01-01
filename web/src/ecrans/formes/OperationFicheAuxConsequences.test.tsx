// L'OBJET AVANT DE CONFIRMER (descripteur.ficheAuxConsequences ; plan-502d009e, lot 5, 30/12/2026 ; FormeOperation.tsx) : « Supprimer une inscription », « Transférer des inscriptions »,
// « Renouveler le privilège du Trésor ». Aux conséquences, la fiche de l'inscription cochée et ses champs déjà remplis ; seul ce que l'agent change part, vidé compris.

import { afterEach, describe, expect, it } from 'vitest'
import { cleanup, fireEvent, render, waitFor } from '@testing-library/react'
import { EcranGenere } from '../EcranGenere'
import type { ChampEcranVue, DescripteurEcranVue, LigneEcranVue } from '../../plan/types'
import { installerFauxPont, retirerFauxPont } from '../../test/faux-pont'

afterEach(() => { cleanup(); retirerFauxPont() })

const champ = (libelle: string, type: ChampEcranVue['type'] = 'Texte'): ChampEcranVue => ({ libelle, type, options: [] })
const descripteur: DescripteurEcranVue = {
  code: 'PROC_RENTP', titre: 'Renouveler', forme: 'Operation', sujet: 'inscriptions', recherche: 'Rechercher…', criteres: [], valider: 'Renouveler', gestes: [], rang: 1,
  etats: [{ code: 'AFaire', libelle: 'À renouveler', icone: 'a-traiter' }], groupes: ['Inscriptions'], marches: [], colonnes: [], lignes: [], parametres: [], ficheAuxConsequences: true,
  sections: [
    { titre: 'Créancier', consigne: '', obligatoire: false, champs: [champ('Nom du créancier'), champ('Ville')] },
    { titre: 'Garantie', consigne: '', obligatoire: false, champs: [champ('Biens concernés', 'Tableau'), champ('Warrant', 'Tableau')] },
  ],
}
const ligne = (n: number): LigneEcranVue => ({ nom: `DEBITEUR ${n}`, precisions: `Inscription ${n}`, groupe: 'Inscriptions', etat: 'AFaire', faites: [], id: `I${n}` })
const base = { mode: 'base', message: null, greffe: '3801', lignes: [ligne(1), ligne(2)], exemples: [] }
const lu = (libelle: string, valeur: string) => ({ libelle, valeur, colonnes: [], lignes: [], modifiable: true })
const fiche = (id: string) => ({ mode: 'base', message: null, fiche: { procedure: 'PROC_RENTP', id, titre: id, lectureSeule: false, motif: null, sections: [
  { titre: 'Créancier', champs: [lu('Nom du créancier', `TRESOR ${id}`), lu('Ville', 'Grenoble')] },
  { titre: 'Garantie', champs: [{ libelle: 'Biens concernés', valeur: '', colonnes: ['Description'], lignes: [[`Presse ${id}`]], modifiable: false }] },
] } })

const bouton = (c: HTMLElement, texte: string) => [...c.querySelectorAll('button')].find((b) => b.textContent?.trim() === texte)!
const saisieDe = (c: HTMLElement, libelle: string) => c.querySelector<HTMLInputElement>(`input[aria-label="${libelle}"]`)
const coches = (c: HTMLElement) => [...c.querySelectorAll<HTMLInputElement>('tbody input[type="checkbox"]')]

async function ouvrir() {
  const pont = installerFauxPont({ 'EcranGenere.Lignes': () => base, 'EcranGenere.Chercher': () => base, 'EcranGenere.Fiche': (...a: unknown[]) => fiche(String(a[2])),
    'EcranGenere.Geste': () => ({ fait: true, message: 'Renouvelée.', sansEcrivain: false, ids: [] }) })
  const { container: c } = render(<EcranGenere descripteur={descripteur} />)
  await waitFor(() => expect(coches(c)).toHaveLength(2))
  return { c, pont }
}

describe('Opération : l’objet entier avant de confirmer', () => {
  it('une inscription : sa fiche et ses champs remplis, sans la liste qu’elle n’a pas ; seul ce qui change part, vidé compris', async () => {
    const { c, pont } = await ouvrir()
    fireEvent.click(coches(c)[0]!)
    fireEvent.click(bouton(c, 'Suivant'))
    await waitFor(() => expect(saisieDe(c, 'Nom du créancier')?.value).toBe('TRESOR I1'))
    expect(c.textContent).toContain('Presse I1')
    expect(c.textContent).not.toContain('Warrant')
    fireEvent.change(saisieDe(c, 'Ville')!, { target: { value: '' } })
    fireEvent.click(bouton(c, 'Suivant'))
    fireEvent.click(bouton(c, 'Renouveler'))
    await waitFor(() => expect(pont.appels.mock.calls.filter((x) => x[0] === 'EcranGenere.Geste')).toHaveLength(1))
    expect(pont.appels.mock.calls.find((x) => x[0] === 'EcranGenere.Geste')![6]).toEqual({ 'Créancier › Ville': '' })
  })

  it('un objet que la base refuse : sa raison, et rien ne part', async () => {
    const refusee = (id: string) => { const f = fiche(id); return { ...f, fiche: { ...f.fiche, lectureSeule: true, motif: 'Elle est facturée.' } } }
    installerFauxPont({ 'EcranGenere.Lignes': () => base, 'EcranGenere.Chercher': () => base, 'EcranGenere.Fiche': (...a: unknown[]) => refusee(String(a[2])) })
    const { container: c } = render(<EcranGenere descripteur={descripteur} />)
    await waitFor(() => expect(coches(c)).toHaveLength(2))
    fireEvent.click(coches(c)[0]!)
    fireEvent.click(bouton(c, 'Suivant'))
    await waitFor(() => expect(c.textContent).toContain('Elle est facturée.'))
    expect(bouton(c, 'Suivant').disabled).toBe(true)
    expect([...c.querySelectorAll<HTMLButtonElement>('.rig-frise__bouton')][2]!.disabled).toBe(true)
  })

  it('plusieurs : leurs noms et les champs à remplir, sans fiche', async () => {
    const { c } = await ouvrir()
    coches(c).forEach((x) => fireEvent.click(x))
    fireEvent.click(bouton(c, 'Suivant'))
    await waitFor(() => expect(saisieDe(c, 'Nom du créancier')?.value).toBe(''))
    expect(c.textContent).toContain('DEBITEUR 1')
    expect(c.textContent).toContain('DEBITEUR 2')
    expect(c.textContent).not.toContain('Biens concernés')
  })

  it('une autre inscription choisie ensuite : la correction faite sur la première ne la suit pas', async () => {
    const { c } = await ouvrir()
    fireEvent.click(coches(c)[0]!)
    fireEvent.click(bouton(c, 'Suivant'))
    await waitFor(() => expect(saisieDe(c, 'Nom du créancier')?.value).toBe('TRESOR I1'))
    fireEvent.change(saisieDe(c, 'Nom du créancier')!, { target: { value: 'AUTRE' } })
    fireEvent.click(bouton(c, 'Précédent'))
    fireEvent.click(coches(c)[0]!)
    fireEvent.click(coches(c)[1]!)
    fireEvent.click(bouton(c, 'Suivant'))
    await waitFor(() => expect(saisieDe(c, 'Nom du créancier')?.value).toBe('TRESOR I2'))
  })

  it('une case cochée d’office : relue avant de confirmer sans qu’on y touche, « Non » une fois décochée et partie vide', async () => {
    const libere = { ...descripteur, sections: [{ titre: 'Suppression', consigne: '', obligatoire: false, champs: [champ('Libérer le numéro', 'Case')] }] }
    const pont = installerFauxPont({ 'EcranGenere.Lignes': () => base, 'EcranGenere.Chercher': () => base,
      'EcranGenere.Fiche': (...a: unknown[]) => { const f = fiche(String(a[2])); return { ...f, fiche: { ...f.fiche, sections: [{ titre: 'Suppression', champs: [lu('Libérer le numéro', 'oui')] }] } } },
      'EcranGenere.Geste': () => ({ fait: true, message: 'Supprimée.', sansEcrivain: false, ids: [] }) })
    const { container: c } = render(<EcranGenere descripteur={libere} />)
    await waitFor(() => expect(coches(c)).toHaveLength(2))
    fireEvent.click(coches(c)[0]!)
    fireEvent.click(bouton(c, 'Suivant'))
    await waitFor(() => expect(saisieDe(c, 'Libérer le numéro')?.checked).toBe(true))
    fireEvent.click(bouton(c, 'Suivant'))
    expect(c.querySelector('.rig-eg-recap')?.textContent).toContain('Libérer le numéroOui')
    fireEvent.click(bouton(c, 'Précédent'))
    fireEvent.click(saisieDe(c, 'Libérer le numéro')!)
    fireEvent.click(bouton(c, 'Suivant'))
    expect(c.querySelector('.rig-eg-recap')?.textContent).toContain('Libérer le numéroNon')
    fireEvent.click(bouton(c, 'Renouveler'))
    await waitFor(() => expect(pont.appels.mock.calls.filter((x) => x[0] === 'EcranGenere.Geste')).toHaveLength(1))
    expect(pont.appels.mock.calls.find((x) => x[0] === 'EcranGenere.Geste')![6]).toEqual({ 'Suppression › Libérer le numéro': '' })
  })
})
