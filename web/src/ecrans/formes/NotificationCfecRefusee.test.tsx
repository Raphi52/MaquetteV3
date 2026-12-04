// REFUSER UNE NOTIFICATION CFEC N'ENREGISTRE PAS LA PROCEDURE (04/12/2026, lot 25 du plan-0b5d53ce) : PROC_NPC.cs:158-164 (DoValider ->
// Refuser) saute la validation de l'etape « Procédure », et la consigne de l'etape dit « l'etape reste vide ». FormeSaisie.tsx ne demande
// donc pas le nom de l'affaire exige avant l'envoi d'un refus (Décision = Refuser). Jumeau : sans refus (Accepter), le nom exige vide bloque
// l'envoi et passe en rouge. Harnais : SaisieDecision.test.tsx.
// fix-ok: cause mesurée (grep FormeSaisie.tsx:176, 04/12/2026) : le bouton de création s'appelle « Créer » ; le libellé RIG v2 du descripteur
// (« Enregistrer la procédure ») n'est que son infobulle. Mes deux premiers clics visaient ce libellé : c'est corrigé ici.

import { afterEach, describe, expect, it } from 'vitest'
import { cleanup, fireEvent, render, waitFor } from '@testing-library/react'
import { EcranGenere } from '../EcranGenere'
import type { ChampEcranVue, DescripteurEcranVue, TypeChampVue } from '../../plan/types'
import { installerFauxPont, retirerFauxPont } from '../../test/faux-pont'

afterEach(() => { cleanup(); retirerFauxPont() })

const champ = (libelle: string, type: TypeChampVue = 'Texte', obligatoire = false, options: string[] = []): ChampEcranVue =>
  ({ libelle, type, options, obligatoire })
// Le descripteur PROC_NPC, réduit à ses deux étapes : « Procédure » (le nom de l'affaire exigé) et « Notification CFEC ».
const npc: DescripteurEcranVue = {
  code: 'PROC_NPC', titre: 'Nouvelle proc. collective', forme: 'Saisie', sujet: 'procédures et préventions', recherche: 'Rechercher…', criteres: [],
  valider: 'Enregistrer la procédure', rang: 1, etats: [{ code: 'AFaire', libelle: 'À saisir', icone: 'a-traiter' }],
  groupes: ['Procédure collective (PC)'], sections: [], colonnes: [], parametres: [], gestes: [], lignes: [],
  marches: [
    { titre: 'Procédure', consigne: '', obligatoire: false,
      champs: [champ('Débiteur'), champ("Nom de l'affaire", 'Texte', true), champ('Juridiction extérieure')] },
    { titre: 'Notification CFEC', consigne: '', obligatoire: false,
      champs: [champ('Notification'), champ('Décision', 'Liste', false, ['Accepter', 'Refuser']), champ('Motif du rejet', 'Zone')] },
  ],
}
const base = { mode: 'base', message: null, greffe: '3801', lignes: [], exemples: [] }
const bouton = (c: HTMLElement, texte: string) => [...c.querySelectorAll('button')].find((b) => b.textContent === texte)!
const etapeFrise = (c: HTMLElement, titre: string) => [...c.querySelectorAll<HTMLButtonElement>('.rig-frise__bouton')].find((b) => b.textContent?.includes(titre))!
const saisieDe = (c: HTMLElement, libelle: string) => c.querySelector<HTMLInputElement | HTMLSelectElement>(`[aria-label="${libelle}"]`)
const fait = { fait: true, sansEcrivain: false, ids: ['1'], message: 'Notification traitée.' }

async function ecran(pont: Record<string, (...a: unknown[]) => unknown>) {
  const p = installerFauxPont({ 'EcranGenere.Lignes': () => base, ...pont })
  const r = render(<EcranGenere descripteur={npc} />)
  await waitFor(() => expect(r.container.querySelector('.rig-eg-note')).not.toBeNull())
  return { ...r, pont: p }
}

describe('Saisie : un refus de notification CFEC n’enregistre pas la procédure, son nom n’est pas exigé', () => {
  it('le refus (Décision = Refuser) part sans nom de l’affaire : le champ exigé reste vide, sans rouge', async () => {
    const { container, pont } = await ecran({ 'EcranGenere.Geste': () => fait })
    fireEvent.click(etapeFrise(container, 'Notification CFEC'))
    fireEvent.change(saisieDe(container, 'Notification')!, { target: { value: '1516392' } })
    fireEvent.change(saisieDe(container, 'Décision')!, { target: { value: 'Refuser' } })
    fireEvent.change(saisieDe(container, 'Motif du rejet')!, { target: { value: 'doublon' } })
    fireEvent.click(bouton(container, 'Créer'))
    await waitFor(() => expect(pont.appels.mock.calls.some((x) => x[0] === 'EcranGenere.Geste')).toBe(true))
    expect(container.querySelector('[aria-invalid="true"]')).toBeNull()
  })

  it('jumeau : sans refus (Décision = Accepter), le nom de l’affaire exigé vide bloque l’envoi et passe en rouge', async () => {
    const { container, pont } = await ecran({ 'EcranGenere.Geste': () => fait })
    fireEvent.click(etapeFrise(container, 'Notification CFEC'))
    fireEvent.change(saisieDe(container, 'Notification')!, { target: { value: '1516391' } })
    fireEvent.change(saisieDe(container, 'Décision')!, { target: { value: 'Accepter' } })
    fireEvent.click(bouton(container, 'Créer'))
    await waitFor(() => expect(saisieDe(container, "Nom de l'affaire")?.getAttribute('aria-invalid')).toBe('true'))
    expect(container.textContent).toContain("« Nom de l'affaire » est obligatoire.")
    expect(pont.appels.mock.calls.some((x) => x[0] === 'EcranGenere.Geste')).toBe(false)
  })

  it('« Vérifier » part avec le nom vide : l’écrivain propose le nom, qui remplit le champ', async () => {
    const proposition = { fait: false, sansEcrivain: false, ids: [], message: 'Nom proposé.', propositions: { "Procédure › Nom de l'affaire": 'NPC EPSILON SA' } }
    const { container, pont } = await ecran({ 'EcranGenere.Verifier': () => proposition })
    fireEvent.change(saisieDe(container, 'Débiteur')!, { target: { value: '1990B16301' } })
    fireEvent.click(bouton(container, 'Vérifier'))
    await waitFor(() => expect(saisieDe(container, "Nom de l'affaire")?.value).toBe('NPC EPSILON SA'))
    expect(pont.appels.mock.calls.some((x) => x[0] === 'EcranGenere.Verifier')).toBe(true)
  })
})
