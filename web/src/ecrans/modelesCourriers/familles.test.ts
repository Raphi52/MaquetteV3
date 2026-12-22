// LES DIX FAMILLES de « Modèles de courriers » (conv-3082) : de vrais noms de modèles (greffe de développement), rangés comme un agent les
// chercherait. Un modèle que rien ne reconnaît est une lettre ; aucun ne disparaît.

import { describe, expect, it } from 'vitest'
import { FAMILLES, parFamille, rangFamille } from './familles'

const famille = (libelle: string, code: string) => FAMILLES[rangFamille({ code, libelle })]!.cle

describe('les familles de modèles', () => {
  it.each([
    ['certificats', 'Certificat de dépot PC', '3801_DEPOT_PC'],
    ['certificats', 'Récépissé d\'inscription', 'LOT2_RECEPISSE_INS'],
    ['certificats', 'Certificat de parution Bodacc', '3801_CERTIF_BOD'],
    ['convocations', 'convocation', '3801_CONVOC_CX'],
    ['convocations', '3801_CONVOC_PC', '3801_CONVOC_PC'],
    ['convocations', 'Placet enrôlement électronique', '3801_PLACET'],
    ['notifications', 'Notification ordonnance JC5', '3801_NOTIF_JC5'],
    ['notifications', 'Communic. ordo. JC LSE appel', 'LOT2_JC_COMPART_LSE'],
    ['ordonnances', 'Ordonnance demande trésor PC', 'LOT2_OP_TRESPC'],
    ['ordonnances', 'Ordo remb Trésor Public', '3801_01DEBOURS'],
    ['injonctions', 'Ordonnance IP acceptation totale', '3801_IP_ACCTT'],
    ['injonctions', 'Placet des injonctions de payer', 'LOT2_IP_PLACET_A4'],
    ['publicites', 'Publicité RCS (ouverture)', '3801_PRCS_OUV'],
    ['publicites', 'Pub PC Extérieures', '3801_01LIJIRC2'],
    ['comptes', 'Certificat de dépôt des comptes', 'LOT2_CDCA_CERTIF_DEP'],
    ['comptes', 'Placet injonction de DCA', '3801_PLACET_A3_IDCA'],
    ['beneficiaires', 'Relance Greffe DBE', 'LOT2_REL_RDBE'],
    ['beneficiaires', 'Courrier régul BE 47_1', 'REGUL_BE_47_1'],
    ['fiches', 'Code barre', '3801_CODE_BARRE'],
    ['fiches', 'imprimé LRAR La Poste', '3801_JLRAR'],
    ['lettres', 'lettre d\'envoi RCS', 'LOT2_ENVOI_FORMA_RCS'],
    ['lettres', '', 'INCONNU'],
  ])('%s : « %s » (%s)', (cle, libelle, code) => expect(famille(libelle, code)).toBe(cle))

  it('dix familles, chacune son nom et son objet', () => {
    expect(FAMILLES).toHaveLength(10)
    for (const quoi of ['cle', 'nom', 'objet'] as const) expect(new Set(FAMILLES.map((f) => f[quoi])).size, quoi).toBe(10)
  })

  it('aucun modèle ne se perd, et chaque famille garde l\'ordre reçu', () => {
    const modeles = ['convocation B', 'Fiche PC', 'convocation A', 'autre'].map((libelle, i) => ({ code: String(i), libelle }))
    const rangs = parFamille(modeles)
    expect(rangs).toHaveLength(10)
    expect(rangs.flat()).toHaveLength(4)
    expect(rangs[1]!.map((m) => m.libelle)).toEqual(['convocation B', 'convocation A'])
  })
})
