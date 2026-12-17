import { describe, expect, it } from 'vitest'
import type { LigneEdition } from '../types'
import { aRelire, cachetees, cacheter, couper, enLumiere, enveloppes, ouvrir, RELEVE_VIDE } from './modele'

const ligne = (destinataire: string, nomDocument: string, autres: Partial<LigneEdition> = {}): LigneEdition => ({
  destinataire, nomDocument, agrafage: false, coffreFort: false, tribunalDigital: false, envoiParMail: false, exemplaires: 1, imprimer: true, imprimante: 'GREFFE-01',
  fileImprimante: '', affAvantImpression: false, rectoVerso: false, fileDifferee: '', impressionSupplementaire: false, niveau: 2, estGroupe: false, detail: null,
  nouvelle: false, retiree: false, nonSupprimable: null, ...autres,
})
const detail = (autres: object) => ({
  designation: '', attentionDe: '', adressePostale: '', typePapier: '', telephone: '', siren: '', natureCoffreFort: '', coffreFort: '', natureTribunalDigital: '', tribunalDigital: '',
  erreurTribunalDigital: '', courriel: '', conserverPjOrigine: false, observation: '', ...autres,
})
// Deux destinataires entrelaces, un groupe entre eux : la place d'une ligne dans le tableau du C# n'est pas son rang dans l'enveloppe.
const SERRANO = 'Me SERRANO Philippe (Liquidateur judiciaire)'
const tableau = [
  ligne('Processus : LJ', '', { estGroupe: true }),
  ligne(SERRANO, 'Publicite RCS (ouverture) : 1 LIR - 10/09/2026 (EP n 16)', { modeEnvoi: 'lrar', coffreFort: true, detail: detail({ designation: 'Maitre SERRANO Philippe', adressePostale: 'Mandataire\n\n12 rue de la Republique', coffreFort: '3801_MANDATAIRE' }) }),
  ligne('Mme SIVERA', 'Information du JC', { imprimer: false, envoiParMail: true, detail: detail({ courriel: 'b.sivera@greffe.fr' }) }),
  ligne('Facture du dossier', '', { estGroupe: true }),
  ligne(SERRANO, 'Duplicata BODACC', { modeEnvoi: 'lrar', coffreFort: true, detail: detail({ coffreFort: '3801_MANDATAIRE' }) }),
  ligne('SCI DU PARC', 'Facture : SCI DU PARC'),
]

describe('Une enveloppe par destinataire', () => {
  const [serrano, sivera, sci] = enveloppes(tableau, [{ ligne: 5, canal: 'imp', message: 'Imprimante incorrecte' }])

  it('ses documents gardent leur ligne du tableau, groupes compris ; leur nom se coupe a ses deux-points', () => {
    expect(serrano!.documents.map((d) => [d.ligne, d.titre, d.suite])).toEqual([[1, 'Publicite RCS (ouverture)', '1 LIR - 10/09/2026 (EP n 16)'], [4, 'Duplicata BODACC', '']])
    expect([serrano!.nom, serrano!.qualite]).toEqual(['Me SERRANO Philippe', 'Liquidateur judiciaire'])
    expect(couper('Sans deux-points')).toEqual(['Sans deux-points', ''])
  })
  it("l'adresse vient de sa fiche, sans ligne vide ; sans fiche, son nom", () => {
    expect(serrano!.adresse).toEqual(['Maitre SERRANO Philippe', 'Mandataire', '12 rue de la Republique'])
    expect(sci!.adresse).toEqual(['SCI DU PARC'])
  })
  it("ses canaux et leurs cibles, une seule fois chacune ; rien d'imprime : elle est numerique", () => {
    expect(serrano!.canaux).toEqual([{ code: 'imp', cibles: ['GREFFE-01'] }, { code: 'cof', cibles: ['3801_MANDATAIRE'] }])
    expect([serrano!.numerique, sivera!.numerique, sivera!.mode]).toEqual([false, true, null])
  })
  it("le mode de l'impression, « mixte » quand ses documents different, fige avec son motif", () => {
    expect(serrano!.mode).toBe('lrar')
    const autre = tableau.map((e, i) => i === 4 ? { ...e, modeEnvoi: 'simple' as const } : e)
    expect(enveloppes(autre)[0]!.mode).toBe('mixte')
    expect(enveloppes(tableau, [], [{ ligne: 4, canal: 'mode', cibleSeule: false, motif: 'Pose a la creation' }]).map((e) => e.modeFige)).toEqual(['Pose a la creation', null, null])
    // Une imprimante figee seule (edition groupee) laisse le mode libre.
    expect(enveloppes(tableau, [], [{ ligne: 4, canal: 'imp', cibleSeule: true, motif: 'Groupee' }])[0]!.modeFige).toBeNull()
  })
  it('ses erreurs sont celles de ses lignes ; une ligne retiree sort du compte, pas de la fiche', () => {
    expect([serrano!.erreurs.length, sci!.erreurs.length]).toEqual([0, 1])
    const sans = enveloppes(tableau.map((e, i) => i === 1 ? { ...e, retiree: true } : e), [{ ligne: 1, canal: 'imp', message: 'x' }])[0]!
    expect([sans.documents.map((d) => d.ligne), sans.retires.map((d) => d.ligne), sans.erreurs]).toEqual([[4], [1], []])
  })
})

describe('La relecture', () => {
  const toutes = enveloppes(tableau), [a, b, c] = toutes.map((e) => e.cle)

  it('commence par la premiere ; cacheter passe a la suivante, puis revient au debut, puis plus rien', () => {
    expect(enLumiere(toutes, RELEVE_VIDE)!.cle).toBe(a)
    const un = cacheter(toutes, ouvrir(RELEVE_VIDE, b!), b!)
    expect([enLumiere(toutes, un)!.cle, cachetees(toutes, un)]).toEqual([c, [b]])
    const deux = cacheter(toutes, un, c!)
    expect([enLumiere(toutes, deux)!.cle, aRelire(toutes, deux, a!)]).toEqual([a, []])
    expect(enLumiere(toutes, cacheter(toutes, deux, a!))).toBeNull()
  })
  it('toucher une enveloppe cachetee la rouvre', () => {
    const un = ouvrir(cacheter(toutes, RELEVE_VIDE, a!), a!)
    expect([enLumiere(toutes, un)!.cle, cachetees(toutes, un)]).toEqual([a, []])
  })
  it('une ligne changee depuis la rouvre : ce qui a ete relu n\'est plus ce qui part', () => {
    const un = cacheter(toutes, RELEVE_VIDE, a!)
    expect(cachetees(enveloppes(tableau.map((e, i) => i === 4 ? { ...e, modeEnvoi: 'simple' as const } : e)), un)).toEqual([])
    expect(cachetees(enveloppes(tableau.map((e, i) => i === 5 ? { ...e, exemplaires: 2 } : e)), un)).toEqual([a])
  })
  it('une enveloppe en erreur ou vide ne se cachette pas', () => {
    expect(cacheter(enveloppes(tableau, [{ ligne: 1, canal: 'mel', message: 'x' }]), RELEVE_VIDE, a!)).toBe(RELEVE_VIDE)
    const vide = enveloppes(tableau.map((e, i) => i === 2 ? { ...e, retiree: true } : e))
    expect([cacheter(vide, RELEVE_VIDE, b!), aRelire(vide, RELEVE_VIDE, a!).map((e) => e.cle)]).toEqual([RELEVE_VIDE, [c]])
  })
})
