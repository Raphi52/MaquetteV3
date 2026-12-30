// « La coulée nette » au judiciaire et a la comptabilite (plan-3f307c79, lot 6) : chaque formulaire, fiche ou groupe est un bloc a bandeau, et
// rien ne se lit sous 13 px. Les blocs se lisent dans la source : un ecran qui reprendrait l'ancien titre gris rougit ici.
import { describe, expect, it } from 'vitest'
import { lireDepot } from '../test/feuille'
import { petitsTextesDe } from '../test/textes'

const BLOCS: Record<string, readonly string[]> = {
  EcranGedJud: ['Modifier le document', 'Lier à une décision judiciaire', 'Envoyer par e-mail', 'Insérer un document', 'Historique'],
  EcranRequisitions: ['Client et envoi', 'Documents', 'Certificats', 'Non-opposition', 'BE et SCI', 'Travail', 'Inscriptions'],
  EcranAudiences: ["Creation d'une audience", 'Types de classement admis'],
  EcranConsultationJud: ['Saisie de la demande', 'Détail de'],
  EcranDepotsJud: ['Nouvel evenement survenu'],
  EcranFactures: ['Informations client', 'Mode', 'Infos complementaires', 'Encaissement'],
  EcranEncaissements: ["Saisie d'encaissement"],
  EcranCloture: ["Enrolement sur saisine d'office", 'Enrôlement sur requête'],
  EcranCoffreFort: ['Historique de'],
  EcranRecommandes: ['Le dossier', 'Type de lettre', 'Adresse', 'Références', 'Bordereau La Poste', "Retour d'un pli", 'Courrier revenu (NPAI)'],
}

describe('Les ecrans du judiciaire et de la comptabilite en blocs', () => {
  it.each(Object.entries(BLOCS))('%s : chaque groupe est un bloc', (ecran, titres) => {
    const source = lireDepot(`web/src/ecrans/${ecran}.tsx`)
    const bandeaux = [...source.matchAll(/<Bloc\b[^\n]*\btitre=([^\n]*) teinte=/g)].map((m) => m[1]!)
    expect(titres.filter((t) => !bandeaux.some((b) => b.includes(t)))).toEqual([])
    // L'ancien titre gris ne reste qu'a un panneau de filtres.
    expect(titres.filter((t) => source.includes(`<Intitule className="rig-kicker">${t}`))).toEqual([])
  })

  it('aucun texte sous 13 px', () => {
    expect(petitsTextesDe('wwwroot/rig-judiciaire-compta.css')).toEqual([])
    expect(petitsTextesDe('wwwroot/rig-accueil.css', [
      /^\.rig-criteres/, /^\.rig-bascule/, /^\.rig-table\b/, /^\.rig-table__/, /^\.rig-etat/, '.rig-saisie-champ__refus', '.rig-saisie-champ__manque', '.rig-historique__liste',
    ])).toEqual([])
  })

  it('la feuille est chargee apres celle des blocs', () => {
    const page = lireDepot('wwwroot/index.html')
    expect(page.indexOf('rig-judiciaire-compta.css')).toBeGreaterThan(page.indexOf('rig-blocs.css'))
  })
})
