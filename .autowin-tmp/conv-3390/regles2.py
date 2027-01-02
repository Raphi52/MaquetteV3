p='web/src/test/sansAccent.ts'
s=open(p,encoding='utf-8',newline='').read()
nl='\r\n' if '\r\n' in s else '\n'
def rep(a,b):
    global s
    a=a.replace('\n',nl); b=b.replace('\n',nl)
    assert a in s,a
    s=s.replace(a,b,1)
rep("unipersonnelle|répond","répond")
rep("société|societe|","")
rep("  [/((?:^|\\s)d)(es)(?= que )/giu","""  [/((?:société|societe|unipersonnelle)\\s+)(a)(?= (?:responsabilité|responsabilite|mission|capital|associé) )/giu, '« a » pour « à »'],
  [/((?:^|\\s)d)(es)(?= que )/giu""")
rep("\\b(?:refuse|signe) par\\b","(?<![\\p{L}])(?:refuse|signe) par(?![\\p{L}])")
rep("|Mise a disposition/u","|Mise a disposition|Location-gerance/u")
rep("    const forme = `${m[5]}${m[6]}`.toLowerCase()\n","    const forme = `${m[5]}${m[6]}`.toLowerCase()\n    if (/^\\p{Lu}{2,}$/u.test(`${m[5]}${m[6]}`)) continue // un code (« la nature est FACTURE ou AVOIR »)\n")
rep("/** Tous les textes lus à l'écran qui ont perdu un accent. */","""/**
 * LES TEXTES D'ORIGINE : écrits en base, envoyés, comparés, imprimés ou composés pour le registre. Ils gardent l'orthographe de
 * RIG v2 (ou celle que leur lecteur attend), même lus aussi à l'écran. [fichier, morceaux de texte (null : tout le fichier), raison].
 */
const COMPOSE = 'texte d’un document composé ou imprimé, comparé à RIG v2'
const REGISTRE = 'texte composé pour le registre ou le BODACC'
const ECRIT = 'valeur écrite en base, dans le journal ou dans la file des éditions'
const ENVOYE = 'texte envoyé (courriel, échange, fichier) tel que RIG v2 l’envoie'
const COMPARE = 'texte comparé ou lu par le code : l’accentuer casse la règle'
const TexteDOrigine: ReadonlyArray<readonly [string, readonly string[] | null, string]> = [
  ['Metier/CourriersDivers.cs', null, COMPOSE],
  ['Metier/SimulationEdi.cs', null, 'contenu d’un flux reçu simulé : de la donnée'],
  ['Pont/ApercuKbis.cs', null, REGISTRE],
  ['Serveur/Socle/AnalyseDepots/ReglesDca.cs', ['resultat'], COMPARE],
  ['Serveur/Socle/Courriers/ModuleCourriers.cs', ['Etiquettes'], 'nom du fichier PDF imprimé'],
  ['Serveur/Socle/Echanges/CasierDossierNumerique.cs', ['A communiquer juge'], COMPARE],
  ['Serveur/Socle/Echanges/CorrectifsBanqueDeFrance.cs', ['Etat : A envoyer'], ECRIT],
  ['Serveur/Socle/Echanges/CourrielsEchanges.cs', ['mettre a jour', 'mis a jour', 'formalite'], ENVOYE],
  ['Serveur/Socle/Echanges/DivergencesBeneficiaires.cs', ['Non defini'], COMPARE],
  ['Serveur/Socle/Echanges/HypothequesMaritimes.cs', ['hypotheque', 'Echec d'], ENVOYE],
  ['Serveur/Socle/Echanges/InfogreffeCommandes.cs', ['Etat de faillite', 'ActeDepose numero'], COMPARE],
  ['Serveur/Socle/Echanges/InfogreffeXsd.cs', ['(depot'], ENVOYE],
  ['Serveur/Socle/Echanges/NotificationsReponses.cs', ['Emetteur :'], ENVOYE],
  ['Serveur/Socle/Echanges/RegistresEuropeens.cs', ['schema validateur'], ENVOYE],
  ['Serveur/Socle/Echanges/TransportFichiers.cs', ['Infos et Resultat'], ENVOYE],
  ['Serveur/Socle/EcransGeneres/DepotsInstanceV2.cs', ['Libelle :'], ECRIT],
  ['Serveur/Socle/EcransGeneres/EtapesInstanceV2.cs', ['Libelle :'], ECRIT],
  ['Serveur/Socle/EcransGeneres/EcrivainSuiviIp.cs', ['Libelle :'], ECRIT],
  ['Serveur/Socle/EcransGeneres/EcrivainAvisPrealable.cs', ['Etablissement'], REGISTRE],
  ['Serveur/Socle/EcransGeneres/EcrivainImmatriculation.Fonds.cs', ['Etablissement principal'], REGISTRE],
  ['Serveur/Socle/EcransGeneres/EcrivainImmatriculation.cs', ['propriete', 'non precisee'], COMPARE],
  ['Serveur/Socle/EcransGeneres/EcrivainModificationRcs.Fonds.cs', ['Etablissement'], REGISTRE],
  ['Serveur/Socle/EcransGeneres/EcrivainModificationRcs.cs', ['nouvelle identite'], REGISTRE],
  ['Serveur/Socle/EcransGeneres/EcrivainClientsExpresso.cs', ['Etiquettes client'], COMPOSE],
  ['Serveur/Socle/EcransGeneres/EcrivainComptabiliteGenerale.cs', ['Emoluments facturés', 'Ecritures comptables'], ECRIT],
  ['Serveur/Socle/EcransGeneres/EcrivainComptesPc.cs', ['Etat des comptes PC'], COMPOSE],
  ['Serveur/Socle/EcransGeneres/EcrivainEditionTarifs.cs', ['Edition du tarif'], COMPOSE],
  ['Serveur/Socle/EcransGeneres/EcrivainEncaissementsExpresso.cs', ['reedition recu'], 'journal signé NF525'],
  ['Serveur/Socle/EcransGeneres/EcrivainExpertises.cs', ['Etat du compte', 'Etat des comptes'], COMPOSE],
  ['Serveur/Socle/EcransGeneres/EcrivainGestionComptesPc.cs', ['Regul pour solde'], ECRIT],
  ['Serveur/Socle/EcransGeneres/EcrivainInscriptionsMasse.Lot.cs', ['Emission directe'], ECRIT],
  ['Serveur/Socle/EcransGeneres/EcrivainRegistreDesPc.cs', ['Emission directe'], ECRIT],
  ['Serveur/Socle/EcransGeneres/EcrivainRelancesFactures.cs', ['Etat des créances'], COMPOSE],
  ['Serveur/Socle/EcransGeneres/EcrivainTauxTva.cs', ['Emolument HT'], ECRIT],
  ['Serveur/Socle/EcransGeneres/EcrivainTvaExpresso.cs', ['Edition mensuelle'], COMPOSE],
  ['Serveur/Socle/EcransGeneres/EtatsEndettementLiberes.cs', ['Editer un état'], ECRIT],
  ['Serveur/Socle/EcransGeneres/LecteurClientsExpresso.cs', ['Evolution du CA'], COMPOSE],
  ['Serveur/Socle/EcransGeneres/LecteurEtatAffaire.cs', ["Etat de l'affaire"], COMPOSE],
  ['Serveur/Socle/EcransGeneres/LecteurStatistiquesExpresso.cs', ['Evolution du'], COMPOSE],
  ['Serveur/Socle/EcransMain/AnomaliesEnrolement.cs', ['Defendeur :', 'de numero CNBF'], ECRIT],
  ['Serveur/Socle/EcransMain/EcritureCommandesWeb.cs', ['Editer un état'], ECRIT],
  ['Serveur/Socle/EcransMain/EcritureDocumentsRequi.cs', ['Editer un état'], ECRIT],
  ['Serveur/Socle/EcransMain/PiecesCommandesWeb.cs', ['Entete etat'], COMPOSE],
  ['Serveur/Socle/EcransMain/RejetCommandesWeb.cs', ['role="presentation"'], 'attribut HTML'],
  ['Serveur/Socle/Recommandes/LettresRecommandees.cs', ['reference '], 'nom de champ de la fusion des lettres'],
  ['Pont/ClientsEnvoi.cs', ['Interesse'], ECRIT],
  ['Pont/EcranClientsBase.cs', ['Prevention'], COMPARE],
  ['Pont/EcranCommandesWeb.cs', ['Complement', 'Localite'], COMPARE],
  ['Pont/EcranCommandesWebSaisie.cs', ['Etablissement'], COMPARE],
  ['Pont/EcransGeneres/InscriptionsMasse.cs', ['Emis'], 'code d’état'],
  ['Pont/EcransGeneres/SurveillancesRecues.cs', ['Emis'], 'code d’état'],
  ['Pont/EcranTachesLot.cs', ['publications marquees', 'terminee en lot'], ECRIT],
  ['Pont/PlanTravail.cs', ['terminee par', 'nouvel element', 'piece jointe', 'controle final', 'apres validation'], ECRIT],
  ['Pont/PlanTravail.cs', ['piece', 'Convocation', 'Madame, Monsieur', 'Demande de pieces'], 'modèle de courriel envoyé'],
  ['Pont/PlanTravailPalette.cs', ['piece jointe'], ECRIT],
]
export const dOrigine = (fichier: string, texte: string) =>
  TexteDOrigine.some(([f, morceaux]) => f === fichier && (morceaux === null || morceaux.some((m) => texte.includes(m))))

/** Tous les textes lus à l'écran qui ont perdu un accent. */""")
rep("      // Dans le serveur, un mot seul","      if (dOrigine(fichier, texte)) return []\n      // Dans le serveur, un mot seul")
open(p,'w',encoding='utf-8',newline='').write(s)
