// LA LIGNE REFUSEE QUE LA RELECTURE NE REND PLUS (lot 18 du plan-0b5d53ce, 05/12/2026) : une liste a cocher envoie « Générer » sur deux
// lignes ; l'une est refusee par l'ecrivain (« aucune relance n'est due ») pendant que l'autre est ecrite. La liste est relue apres le geste :
// la ligne refusee n'y figure plus (une autre session l'a relancee entre-temps). Elle doit rester EN ROUGE, avec son message, jusqu'au geste
// suivant -- sinon le greffier ne sait ni laquelle ni pourquoi. Mesure a l'ecran sur le bureau cache (05/12/2026, copie de dev 3801) :
// « 2 dossiers relances, 1 ligne refusee en rouge » dans le bandeau, aucune ligne rouge visible. Le faux pont joue le C#.

import { afterEach, describe, expect, it } from 'vitest'
import { cleanup, fireEvent, render, waitFor } from '@testing-library/react'
import { EcranGenere } from '../EcranGenere'
import type { DescripteurEcranVue, LigneEcranVue } from '../../plan/types'
import { installerFauxPont, retirerFauxPont } from '../../test/faux-pont'

afterEach(() => { cleanup(); retirerFauxPont() })

const relances: DescripteurEcranVue = {
  code: 'PROC_DBE_RELANCE', titre: 'Relances beneficiaires', forme: 'File', sujet: 'entreprises', recherche: 'Rechercher…', criteres: [],
  valider: 'Générer les courriers de relance', gestes: ['Générer les courriers de relance'], rang: 1,
  etats: [{ code: 'AFaire', libelle: 'À relancer', icone: 'a-traiter' }, { code: 'Validee', libelle: 'Relancée', icone: 'valide' }],
  groupes: ['DBE non déposée'], marches: [], sections: [], colonnes: [], lignes: [], parametres: [],
}
const ecrite: LigneEcranVue = { nom: 'AXE SAS', precisions: 'Relance 1 due', groupe: 'DBE non déposée', etat: 'AFaire', faites: [], id: 'dossier:1' }
const refusee: LigneEcranVue = { nom: 'SLDI', precisions: 'Relance 1 due', groupe: 'DBE non déposée', etat: 'AFaire', faites: [], id: 'dossier:2' }
const message = 'SLDI · SIREN 439 424 896 : aucune relance n’est due (le dossier n’est plus dans la recherche des bénéficiaires à relancer).'

const bouton = (c: HTMLElement, texte: string) => [...c.querySelectorAll('button')].find((b) => b.textContent === texte)!
// fix-ok: test de reproduction, pas un correctif -- cause mesuree (vitest, 05/12/2026) : avant correction, la relecture sans la ligne refusee
// la fait sortir du tableau ; `.rig-eg-ligne__erreur` est absent (« Received: undefined »). Le correctif est dans FormeFile.tsx.

describe('File : une ligne refusée que la relecture ne rend plus reste en rouge, avec son message', () => {
  it('SLDI, refusée au geste et absente de la liste relue, reste dans le tableau en rouge ; AXE SAS, écrite, en sort', async () => {
    let lectures = 0
    installerFauxPont({
      // Premiere lecture : les deux lignes. La relecture apres le geste : AXE SAS est ecrite, SLDI a ete relancee par une autre session
      // (ni l'une ni l'autre n'est plus « a relancer ») : la liste relue est vide.
      'EcranGenere.Lignes': () => ({ mode: 'base', message: null, greffe: '3801', lignes: lectures++ === 0 ? [ecrite, refusee] : [], exemples: [] }),
      'EcranGenere.Geste': () => ({ fait: true, message: 'Relance 1 faite pour 1 dossier.', sansEcrivain: false, ids: ['1'],
                                    erreurs: [{ champ: '', message, id: 'dossier:2' }] }),
    })
    const { container } = render(<EcranGenere descripteur={relances} />)
    await waitFor(() => expect(container.querySelectorAll('tbody input[type="checkbox"]')).toHaveLength(2))
    const cases = container.querySelectorAll<HTMLInputElement>('tbody input[type="checkbox"]')
    fireEvent.click(cases[0]!)
    fireEvent.click(cases[1]!)
    fireEvent.click(bouton(container, 'Générer les courriers de relance'))

    // La ligne refusee reste, en rouge, avec le message du serveur.
    await waitFor(() => expect(container.querySelector('.rig-eg-ligne__erreur')?.textContent).toBe(message))
    expect(container.textContent).toContain('SLDI')
    // La ligne refusee n'est plus « a relancer » : elle ne compte pas dans la tuile « A relancer » (son etat n'est plus AFaire).
    const ligneRefusee = [...container.querySelectorAll('tr')].find((tr) => tr.textContent?.includes('SLDI'))!
    expect(ligneRefusee.textContent).not.toContain('À relancer')
    // La ligne ecrite, elle, n'est plus dans la liste.
    expect(container.textContent).not.toContain('AXE SAS')
    // Le compte des lignes en rouge le dit : une ligne a corriger.
    expect(container.textContent).toContain('À corriger')
  })

  // Lot 37 du plan-9ec7f16d (24/12/2026), « Intégrer des créances » : le serveur rend 8 erreurs pour trois creances, l'ecran annonce « 8 points a completer »
  // et n'en montrait que 4 -- la derniere erreur d'une ligne effacait les precedentes (erreursDeLignes, commun.tsx).
  it('une ligne refusée pour deux raisons les montre toutes les deux', async () => {
    const adresse = 'SLDI : l’adresse du créancier est manquante.', audience = 'SLDI : son audience n’est pas saisie.'
    installerFauxPont({
      'EcranGenere.Lignes': () => ({ mode: 'base', message: null, greffe: '3801', lignes: [refusee], exemples: [] }),
      'EcranGenere.Geste': () => ({ fait: false, message: 'Intégration impossible : 2 points à compléter, en rouge.', sansEcrivain: false, ids: [],
                                    erreurs: [{ champ: '', message: adresse, id: 'dossier:2' }, { champ: '', message: audience, id: 'dossier:2' }] }),
    })
    const { container } = render(<EcranGenere descripteur={relances} />)
    await waitFor(() => expect(container.querySelectorAll('tbody input[type="checkbox"]')).toHaveLength(1))
    fireEvent.click(container.querySelector<HTMLInputElement>('tbody input[type="checkbox"]')!)
    fireEvent.click(bouton(container, 'Générer les courriers de relance'))
    await waitFor(() => expect(container.querySelector('.rig-eg-ligne__erreur')?.textContent).toBe(`${adresse} ${audience}`))
  })
})
