import { describe, expect, it } from 'vitest'
import type { LigneEdition } from '../types'
import { annuler, aRelire, cachetees, cacheter, cacheterSansOuvrir, cacheterTous, categorie, CATEGORIES, couper, enLumiere, enveloppes, ouvrir, rangees, RELEVE_VIDE } from './modele'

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

  it("commence par la premiere des envois ; apres un cachet, la premiere a relire passe, puis plus rien", () => {
    // SERRANO part en LRAR, SCI DU PARC en simple, SIVERA par courriel : l'ordre des envois n'est pas celui du tableau.
    expect([enLumiere(toutes, RELEVE_VIDE)!.cle, aRelire(toutes, RELEVE_VIDE, null).map((e) => e.cle)]).toEqual([a, [a, c, b]])
    // Cachetee hors de son rang, la suivante n'est pas sa voisine : c'est la premiere a relire.
    const un = cacheter(toutes, ouvrir(RELEVE_VIDE, c!), c!)
    expect([enLumiere(toutes, un)!.cle, cachetees(toutes, un)]).toEqual([a, [c]])
    const deux = cacheter(toutes, un, a!)
    expect([enLumiere(toutes, deux)!.cle, aRelire(toutes, deux, b!)]).toEqual([b, []])
    expect(enLumiere(toutes, cacheter(toutes, deux, b!))).toBeNull()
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

// « 4 · Glisser pour cacheter » (/draft conv-2693) : a gauche, celles a traiter rangees par envoi ; a droite, la pile des cachetees.
// Huit destinataires meles : quatre LRAR dont URSSAF en erreur, un LR, un simple, TRANSNORD en LR et en simple, un courriel.
const envois = [
  ligne('Mme SIVERA', 'Information du JC', { imprimer: false, envoiParMail: true }),
  ligne('SCI DU PARC', 'Facture : SCI DU PARC'),
  ligne('TRANSNORD SA', 'Facture', { modeEnvoi: 'lr' }),
  ligne('Me SERRANO', 'Duplicata BODACC', { modeEnvoi: 'lrar' }),
  ligne('TRANSNORD SA', 'Extrait Kbis'),
  ligne('Banque de France', 'Avis', { modeEnvoi: 'lr' }),
  ligne('URSSAF', 'Avis', { modeEnvoi: 'lrar' }),
  ligne('Tribunal', 'Avis', { modeEnvoi: 'lrar' }),
  ligne('INPI', 'Avis', { modeEnvoi: 'lrar' }),
]
const ERREUR_URSSAF = { ligne: 6, canal: 'imp', message: 'Imprimante incorrecte' }
const ENVOIS = enveloppes(envois, [ERREUR_URSSAF])
const cles = (l: readonly { cle: string }[]) => l.map((e) => e.cle)

describe('Les envois, a traiter a gauche et cachetes a droite', () => {
  it("chacune se range par son envoi, LRAR, LR, Simple, Mixte puis Courriel ; dans un envoi, l'ordre du tableau", () => {
    expect(CATEGORIES.map(([c, nom]) => `${c}:${nom}`)).toEqual(['lrar:LRAR', 'lr:LR', 'simple:Simple', 'mixte:Mixte', 'courriel:Courriel'])
    expect(ENVOIS.map((e) => categorie(e))).toEqual(['courriel', 'simple', 'mixte', 'lrar', 'lr', 'lrar', 'lrar', 'lrar'])
    expect([enLumiere(ENVOIS, RELEVE_VIDE)!.cle, cles(aRelire(ENVOIS, RELEVE_VIDE, null))])
      .toEqual(['Me SERRANO', ['Me SERRANO', 'URSSAF', 'Tribunal', 'INPI', 'Banque de France', 'SCI DU PARC', 'TRANSNORD SA', 'Mme SIVERA']])
    // Sans impression du tout (tous ses documents retires), elle n'a pas de mode : courriel.
    expect(categorie(enveloppes([ligne('X', 'Avis', { modeEnvoi: 'lr', retiree: true })])[0]!)).toBe('courriel')
  })
  it("les fleches tournent dans cet ordre : a partir de la suivante, puis les precedentes", () => {
    expect(cles(aRelire(ENVOIS, RELEVE_VIDE, 'Banque de France'))).toEqual(['SCI DU PARC', 'TRANSNORD SA', 'Mme SIVERA', 'Me SERRANO', 'URSSAF', 'Tribunal', 'INPI'])
  })
  it('la colonne de gauche : un rang par envoi qui en a, sans la choisie ni les cachetees, avec le compte des pretes', () => {
    const rangs = (r: ReturnType<typeof rangees>) => r.map((x) => [x.categorie, x.nom, cles(x.enveloppes), x.pretes])
    expect(rangs(rangees(ENVOIS, RELEVE_VIDE))).toEqual([
      ['lrar', 'LRAR', ['URSSAF', 'Tribunal', 'INPI'], 2], ['lr', 'LR', ['Banque de France'], 1], ['simple', 'Simple', ['SCI DU PARC'], 1],
      ['mixte', 'Mixte', ['TRANSNORD SA'], 1], ['courriel', 'Courriel', ['Mme SIVERA'], 1],
    ])
    const sivera = ouvrir(cacheter(ENVOIS, RELEVE_VIDE, 'Banque de France'), 'Mme SIVERA')
    expect(rangs(rangees(ENVOIS, sivera))).toEqual([
      ['lrar', 'LRAR', ['Me SERRANO', 'URSSAF', 'Tribunal', 'INPI'], 3], ['simple', 'Simple', ['SCI DU PARC'], 1], ['mixte', 'Mixte', ['TRANSNORD SA'], 1],
    ])
  })
  it("« Cacheter les N » cachette les pretes de l'envoi, ce que le bandeau compte, et la choisie reste ouverte", () => {
    const choisie = ouvrir(RELEVE_VIDE, 'Tribunal'), tous = cacheterTous(ENVOIS, choisie, 'lrar')
    expect([enLumiere(ENVOIS, tous)!.cle, tous.choisie, cachetees(ENVOIS, tous)]).toEqual(['Tribunal', 'Tribunal', ['Me SERRANO', 'INPI']])
    expect(cachetees(ENVOIS, tous).length).toBe(rangees(ENVOIS, choisie)[0]!.pretes)
    // Il ne reste que l'URSSAF, en erreur : un second clic ne change rien.
    expect(rangees(ENVOIS, tous)[0]).toEqual({ categorie: 'lrar', nom: 'LRAR', enveloppes: [ENVOIS[5]], pretes: 0 })
    expect(cacheterTous(ENVOIS, tous, 'lrar')).toBe(tous)
  })
  it('glissee sur la pile, elle se cachette sans rien ouvrir ; la choisie glissee, c\'est Cacheter', () => {
    const glissee = cacheterSansOuvrir(ENVOIS, RELEVE_VIDE, 'SCI DU PARC')
    expect([enLumiere(ENVOIS, glissee)!.cle, glissee.choisie, cachetees(ENVOIS, glissee)]).toEqual(['Me SERRANO', null, ['SCI DU PARC']])
    const inpi = ouvrir(RELEVE_VIDE, 'INPI')
    expect([cacheterSansOuvrir(ENVOIS, inpi, 'Tribunal').choisie, cachetees(ENVOIS, cacheterSansOuvrir(ENVOIS, inpi, 'Tribunal'))]).toEqual(['INPI', ['Tribunal']])
    expect([cacheterSansOuvrir(ENVOIS, inpi, 'INPI'), cacheterSansOuvrir(ENVOIS, inpi, 'INPI').choisie]).toEqual([cacheter(ENVOIS, inpi, 'INPI'), 'Me SERRANO'])
    // Sans choix, celle sous la lumiere est la premiere a relire : la glisser l'envoie aussi a la pile, et la suivante s'ouvre.
    expect(cacheterSansOuvrir(ENVOIS, RELEVE_VIDE, 'Me SERRANO')).toEqual(cacheter(ENVOIS, RELEVE_VIDE, 'Me SERRANO'))
  })
  it('Ctrl+Z rouvre la derniere cachetee et la met sous la lumiere ; sans cachet, rien', () => {
    const deux = cacheterSansOuvrir(ENVOIS, cacheter(ENVOIS, RELEVE_VIDE, 'Me SERRANO'), 'Tribunal')
    expect(cachetees(ENVOIS, deux)).toEqual(['Me SERRANO', 'Tribunal'])
    const un = annuler(deux)
    expect([enLumiere(ENVOIS, un)!.cle, cachetees(ENVOIS, un)]).toEqual(['Tribunal', ['Me SERRANO']])
    expect([enLumiere(ENVOIS, annuler(un))!.cle, cachetees(ENVOIS, annuler(un))]).toEqual(['Me SERRANO', []])
    // Apres « Cacheter les N », la derniere du lot.
    expect(annuler(cacheterTous(ENVOIS, RELEVE_VIDE, 'lrar')).choisie).toBe('INPI')
    expect(annuler(RELEVE_VIDE)).toBe(RELEVE_VIDE)
  })
  it("une enveloppe en erreur n'est jamais cachetee : ni seule, ni glissee, ni avec son envoi ; reglee, elle l'est", () => {
    const urssaf = ouvrir(RELEVE_VIDE, 'URSSAF')
    expect(cacheter(ENVOIS, urssaf, 'URSSAF')).toBe(urssaf)
    expect(cacheterSansOuvrir(ENVOIS, urssaf, 'URSSAF')).toBe(urssaf)
    expect(cacheterSansOuvrir(ENVOIS, RELEVE_VIDE, 'URSSAF')).toBe(RELEVE_VIDE)
    expect(cachetees(ENVOIS, cacheterTous(ENVOIS, RELEVE_VIDE, 'lrar'))).toEqual(['Tribunal', 'INPI'])
    const reglees = enveloppes(envois)
    expect(cachetees(reglees, cacheterTous(reglees, RELEVE_VIDE, 'lrar'))).toEqual(['URSSAF', 'Tribunal', 'INPI'])
    expect(cachetees(reglees, cacheterSansOuvrir(reglees, RELEVE_VIDE, 'URSSAF'))).toEqual(['URSSAF'])
  })
})
