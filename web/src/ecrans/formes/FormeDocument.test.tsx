// LES GESTES ECRITS de la forme Document (FormeDocument.tsx), lot 18 du plan « RIG v3 complet », 29/11/2026. « Pivoter des pages »
// (PROC_PDF_WRITER) etait vert au banc du parcours, son ecrivain joue par le pont (Serveur/Socle/EcransGeneres/EcrivainPivoterPages.cs),
// mais la fenetre refusait « Enregistrer le PDF » sans rien envoyer, et ses champs disaient « Non lu dans la base par la V3 ».
//   - la fiche lue dit quels champs l'ecrivain prend (modifiable : pages cochees, plage, rotation, LecteurPivoterPages.cs) : ils se
//     saisissent, partent avec le geste (type Agir, son nom, le document ouvert), la reponse du serveur s'affiche, et la fiche est
//     relue (« Pages tournées » change) ;
//   - un refus de RIG v2 s'affiche en refus, rien n'est relu, la saisie reste a l'ecran (jumeau du geste fait) ;
//   - une visionneuse dont la fiche n'a aucun champ modifiable (Voir un PDF) ne fait rien saisir, et son geste sans ecrivain dit
//     « Demonstration » (jumeau : meme forme, meme geste envoye, aucune saisie) ;
//   - un document en lecture seule (un TIF, que RIG v2 ouvre dans son editeur TIF) ne fait rien saisir.

import { afterEach, describe, expect, it } from 'vitest'
import { cleanup, fireEvent, render, waitFor } from '@testing-library/react'
import { EcranGenere } from '../EcranGenere'
import type { ChampEcranVue, DescripteurEcranVue, LigneEcranVue } from '../../plan/types'
import { installerFauxPont, retirerFauxPont } from '../../test/faux-pont'
import type { ChampFicheVue, FicheVue, ResultatGesteVue } from './commun'

afterEach(() => { cleanup(); retirerFauxPont() })

const texte = (libelle: string): ChampEcranVue => ({ libelle, type: 'Texte', options: [] })

// Le descripteur de « Pivoter des pages » (Pont/EcransGeneres/ModifierEnvois.cs), reduit a ce que la forme lit.
const pivoter: DescripteurEcranVue = {
  code: 'PROC_PDF_WRITER', titre: 'Pivoter des pages', forme: 'Document', sujet: 'documents', recherche: 'Rechercher un document…',
  criteres: [], valider: 'Enregistrer le PDF', rang: 2, gestes: ['Enregistrer le PDF'],
  etats: [{ code: 'AFaire', libelle: 'À pivoter', icone: 'a-traiter' }, { code: 'EnAttente', libelle: 'Éditeur TIF', icone: 'en-attente' }],
  groupes: ['PDF', 'TIF'], marches: [], parametres: [], lignes: [], membres: [], enOnglets: false, colonnes: [],
  sections: [
    { titre: 'Fichier source', consigne: '', obligatoire: true, champs: [texte('Fichier source'), texte('Pages tournées')] },
    { titre: 'Sélection', consigne: '', obligatoire: true, champs: [texte('Pages cochées'), texte('Plage de pages')] },
    { titre: 'Rotation', consigne: '', obligatoire: true,
      champs: [{ libelle: 'Rotation', type: 'Liste', options: ['90° horaire', '90° anti-horaire', '180°'] }] },
    { titre: 'Enregistrement', consigne: '', obligatoire: true, champs: [texte('Fichier de sortie')] },
  ],
}

const pdf: LigneEcranVue = { nom: 'contrat du banc 5.pdf', precisions: 'PDF · 2 pages · 1 Ko', groupe: 'PDF', etat: 'AFaire', faites: [], id: '3500101' }
const tif: LigneEcranVue = { nom: 'scan.tif', precisions: 'TIF · 1 page', groupe: 'TIF', etat: 'EnAttente', faites: [], id: '2110302' }

const lu = (libelle: string, valeur: string, modifiable = false): ChampFicheVue => ({ libelle, valeur, modifiable, colonnes: [], lignes: [] })

/** La fiche que LecteurPivoterPages rend : les pages tournees lues dans le fichier, et les saisies du geste. */
const fichePdf = (tournees: string): FicheVue => ({
  procedure: 'PROC_PDF_WRITER', id: '3500101', nom: pdf.nom, lectureSeule: false, motif: null,
  sections: [
    { titre: 'Fichier source', champs: [lu('Fichier source', pdf.nom), lu('Pages tournées', tournees)] },
    { titre: 'Sélection', champs: [lu('Pages cochées', '', true), lu('Plage de pages', '', true)] },
    { titre: 'Rotation', champs: [lu('Rotation', '', true)] },
    { titre: 'Enregistrement', champs: [lu('Fichier de sortie', 'contrat_du_banc_5.pdf')] },
  ],
})

const resultat = (fait: boolean, message: string): ResultatGesteVue => ({ fait, message, sansEcrivain: false, ids: fait ? ['3500101'] : [] })

function brancher(geste: () => ResultatGesteVue, fiches: FicheVue[], lignes: LigneEcranVue[] = [pdf]) {
  let lues = 0
  return installerFauxPont({
    'EcranGenere.Lignes': () => ({ mode: 'base', message: null, greffe: '9201', lignes, exemples: [] }),
    'EcranGenere.Fiche': () => ({ mode: 'base', message: null, fiche: fiches[Math.min(lues++, fiches.length - 1)] }),
    'EcranGenere.Geste': geste,
  })
}

// Le champ SAISI (la section « Rotation » porte aussi ce libelle).
const champ = (c: HTMLElement, libelle: string) =>
  c.querySelector<HTMLInputElement | HTMLSelectElement>(`input[aria-label="${libelle}"], select[aria-label="${libelle}"]`)
const valeurLue = (c: HTMLElement, libelle: string) => c.querySelector(`.rig-eg-lu__valeur[aria-label="${libelle}"]`)?.textContent ?? null
const bouton = (c: HTMLElement, nom: string) => [...c.querySelectorAll('button')].find((b) => b.textContent === nom)!
const annonce = (c: HTMLElement) => c.querySelector('.rig-eg-annonce')

describe('Forme Document : les gestes partent a l’ecrivain depuis la fenetre', () => {
  it('Pivoter des pages : une page cochee et 90°, « Enregistrer le PDF » part au pont, la reponse s’affiche, la fiche est relue', async () => {
    const message = '« contrat_du_banc_5.pdf » enregistré : page 1 tournée de 90° horaire ; pages tournées : page 1 : 90° ; page 2 : 90°.'
    const pont = brancher(() => resultat(true, message), [fichePdf('page 2 : 90°'), fichePdf('page 1 : 90° ; page 2 : 90°')])
    const { container } = render(<EcranGenere descripteur={pivoter} />)
    await waitFor(() => expect(valeurLue(container, 'Pages tournées')).toBe('page 2 : 90°'))
    expect(container.textContent).not.toContain('Non lu dans la base par la V3')
    expect(valeurLue(container, 'Fichier de sortie')).toBe('contrat_du_banc_5.pdf')

    fireEvent.change(champ(container, 'Pages cochées')!, { target: { value: '1' } })
    fireEvent.change(champ(container, 'Rotation')!, { target: { value: '90° horaire' } })
    expect(champ(container, 'Plage de pages')!.disabled).toBe(false)
    fireEvent.click(bouton(container, 'Enregistrer le PDF'))

    await waitFor(() => expect(pont.appels).toHaveBeenCalledWith('EcranGenere.Geste', 'PROC_PDF_WRITER', 'PDF', 'Agir', 'Enregistrer le PDF',
      ['3500101'], { 'Sélection › Pages cochées': '1', 'Rotation › Rotation': '90° horaire' }))
    await waitFor(() => expect(annonce(container)?.textContent).toBe(message))
    expect(annonce(container)!.getAttribute('role')).toBe('status')
    await waitFor(() => expect(valeurLue(container, 'Pages tournées')).toBe('page 1 : 90° ; page 2 : 90°'))
    expect(pont.appels.mock.calls.filter(([nom]) => nom === 'EcranGenere.Fiche')).toHaveLength(2)
    expect(pont.appels.mock.calls.filter(([nom]) => nom === 'EcranGenere.Lignes')).toHaveLength(2)
    // Fait : la saisie repart a vide sur la fiche relue.
    expect(champ(container, 'Pages cochées')!.value).toBe('')
    expect(champ(container, 'Rotation')!.value).toBe('')
  })

  it('un refus de RIG v2 s’affiche en refus : rien n’est relu, la saisie reste a l’ecran (jumeau du geste fait)', async () => {
    const message = 'Aucune page à pivoter : cochez des pages ou saisissez une plage (ex. 1-3;5). Sans page choisie, RIG v2 ne tourne rien.'
    const pont = brancher(() => resultat(false, message), [fichePdf('page 2 : 90°')])
    const { container } = render(<EcranGenere descripteur={pivoter} />)
    await waitFor(() => expect(champ(container, 'Plage de pages')).not.toBeNull())
    fireEvent.change(champ(container, 'Plage de pages')!, { target: { value: '5' } })
    fireEvent.change(champ(container, 'Rotation')!, { target: { value: '90° horaire' } })
    fireEvent.click(bouton(container, 'Enregistrer le PDF'))

    await waitFor(() => expect(annonce(container)?.getAttribute('role')).toBe('alert'))
    expect(annonce(container)!.textContent).toBe(`Refus ${message}`)
    expect(pont.appels).toHaveBeenCalledWith('EcranGenere.Geste', 'PROC_PDF_WRITER', 'PDF', 'Agir', 'Enregistrer le PDF',
      ['3500101'], { 'Sélection › Plage de pages': '5', 'Rotation › Rotation': '90° horaire' })
    expect(pont.appels.mock.calls.filter(([nom]) => nom === 'EcranGenere.Fiche')).toHaveLength(1)
    expect(champ(container, 'Plage de pages')!.value).toBe('5')
    expect(champ(container, 'Rotation')!.value).toBe('90° horaire')
  })

  it('une visionneuse sans champ modifiable ne fait rien saisir ; son geste sans ecrivain dit « Demonstration »', async () => {
    const voir: DescripteurEcranVue = {
      ...pivoter, code: 'PROC_PDF', titre: 'Voir un PDF', valider: 'Imprimer tout', gestes: [], groupes: ['PDF'],
      sections: [{ titre: 'Ouverture', consigne: '', obligatoire: true, champs: [texte('Fichier'), texte('Dossier')] }],
    }
    const pont = installerFauxPont({
      'EcranGenere.Lignes': () => ({ mode: 'base', message: null, greffe: '9201', lignes: [pdf], exemples: [] }),
      'EcranGenere.Fiche': () => ({ mode: 'base', message: null, fiche: {
        procedure: 'PROC_PDF', id: '3500101', nom: pdf.nom, lectureSeule: false, motif: null,
        sections: [{ titre: 'Ouverture', champs: [lu('Fichier', pdf.nom)] }] } }),
      'EcranGenere.Geste': (): ResultatGesteVue => ({ fait: false, message: 'Aucun écrivain pour PROC_PDF : rien n’est enregistré.', sansEcrivain: true, ids: [] }),
    })
    const { container } = render(<EcranGenere descripteur={voir} />)
    await waitFor(() => expect(valeurLue(container, 'Fichier')).toBe(pdf.nom))
    expect(container.querySelector('.rig-eg-sections input, .rig-eg-sections select, .rig-eg-sections textarea')).toBeNull()
    expect(container.querySelector('.rig-eg-non-lu')?.textContent).toBe('Non lu dans la base par la V3')
    fireEvent.click(bouton(container, 'Imprimer tout'))
    await waitFor(() => expect(pont.appels).toHaveBeenCalledWith('EcranGenere.Geste', 'PROC_PDF', 'PDF', 'Agir', 'Imprimer tout', ['3500101'], {}))
    await waitFor(() => expect(annonce(container)?.textContent)
      .toBe(`Démonstration : rien n’est enregistré — « Imprimer tout » : « ${pdf.nom} » n’est pas modifié.`))
  })

  it('un document en lecture seule (un TIF) ne fait rien saisir', async () => {
    const ficheTif: FicheVue = {
      ...fichePdf(''), id: '2110302', nom: tif.nom, lectureSeule: true,
      motif: 'Ce TIF s’ouvre dans l’éditeur TIF de RIG v2.',
    }
    brancher(() => resultat(false, 'jamais appelé'), [ficheTif], [tif])
    const { container } = render(<EcranGenere descripteur={pivoter} />)
    await waitFor(() => expect(valeurLue(container, 'Fichier source')).toBe(pdf.nom))
    expect(container.querySelector('.rig-eg-sections input, .rig-eg-sections select, .rig-eg-sections textarea')).toBeNull()
  })
})
