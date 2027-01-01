namespace RigV3.Bancs;

/// <summary>
/// LES INSCRIPTIONS ET LES SURVEILLANCES RECUES DES CREANCIERS, LES EVENEMENTS TRANSMIS, DANS UN JEU (lot 8 du plan-ed72ac5b, 01/01/2027 ; EDI-029), sous les noms et les types de RIG v2, a lire comme a ecrire.
/// Ce que le creancier a envoye est sur l'inscription recue : poser une ligne d'EDI_IM_ORIGINE complete son inscription, qui doit deja y etre. Un motif de rejet et une civilite que les listes n'ont pas y entrent.
/// </summary>
internal static partial class LiensDuJeu
{
    private static (string V2, string Vue)[] LesRecues =>
    [
        ("v2.EDI_IM_CREANCIER", "jeu.CreancierEmetteurV2"), ("v2.EDI_IM_LOT", "jeu.LotInscriptionV2"), ("v2.EDI_IM_INSCRIPTION", "jeu.InscriptionRecueV2"), ("v2.EDI_IM_ORIGINE", "jeu.InscriptionOrigineV2"),
        ("v2.EDI_IM_DEBITEUR", "jeu.DebiteurRecuV2"), ("v2.EDI_IS_LOT", "jeu.LotSurveillanceV2"), ("v2.EDI_IS_DEBITEUR", "jeu.DebiteurSurveilleV2"), ("v2.DEBITEUR_TRANSCOD_NUMDEB", "jeu.SocieteSurveilleeV2"),
        ("v2.EXPERIAN_HISTO_CENTRALISATION", "jeu.EvenementTransmisV2"),
    ];

    private static (string, string, string, string) Agent(string v2) => (v2, "(SELECT k.IdV2 FROM soc.Compte AS k WHERE k.Id = f.IdCompte)", "IdCompte", $"(SELECT MIN(k.Id) FROM soc.Compte AS k WHERE k.IdV2 = i.{v2})");

    private static string AdresseDecoupee(string prefixe) => $", CAST(NULL AS varchar(255)) AS {prefixe}SUITE_ADRESSE, CAST(NULL AS varchar(7)) AS {prefixe}BOITE_POSTALE, CAST(NULL AS varchar(4)) AS {prefixe}CEDEX, CAST(NULL AS varchar(9)) AS {prefixe}DIVISION_TERRIT";

    private static readonly Sous[] Recues =
    [
        new("CreancierEmetteurV2", "CreancierEmetteur", "1 = 1", "IMCRN_ID_IMCRN",
        [
            Valeur("IMCRN_ID_ADRBS", "IdAdresse"), Texte("IMCRN_NUMERO_EDI", "NumeroEdi", "char(4)"), Texte("IMCRN_CIVILITE", "Civilite", "varchar(7)"), ("IMCRN_NOM", "CAST(f.Nom AS varchar(128))", "Nom", "i.IMCRN_NOM"),
            Texte("IMCRN_ABREGE", "NomAbrege", "varchar(16)"), ("IMCRN_GROUPE_APPARTENANCE", "CAST(f.Groupe AS varchar(100))", "Groupe", "ISNULL(i.IMCRN_GROUPE_APPARTENANCE, '')"),
            ("IMCRN_DATE_DERNIERE_MODIFICATION", "CAST(f.ModifieLe AS datetime)", "ModifieLe", "ISNULL(i.IMCRN_DATE_DERNIERE_MODIFICATION, '20000101')"), Texte("IMCRN_SUITE_ADRESSE", "ComplementAdresse", "varchar(255)"),
        ], [], "INSERT INTO ref.Civilite (Code) SELECT DISTINCT i.IMCRN_CIVILITE FROM inserted AS i WHERE NOT EXISTS (SELECT 1 FROM ref.Civilite AS c WHERE c.Code = i.IMCRN_CIVILITE);"),

        new("LotInscriptionV2", "LotInscription", "1 = 1", "IMLOT_ID_IMLOT",
        [
            Agent("IMLOT_ID_UTLST"), Valeur("IMLOT_ID_IMCRN", "IdCreancierEmetteur"), Valeur("IMLOT_ID_DMND", "IdDemande"), Texte("IMLOT_NUMERO_EDI", "NumeroEdi", "varchar(15)"), Texte("IMLOT_ETAT_TRAITEMENT", "Etat", "varchar(2)"),
            Moment("IMLOT_DATE_ARRIVEE", "RecuLe"), Texte("IMLOT_NUMERO_FACTURE", "NumeroFacture", "varchar(20)"), Valeur("IMLOT_ID_TRANSMISSION_ARRIVE", "IdFluxArrivee"), Valeur("IMLOT_ID_TRANSMISSION_DEPART", "IdFichierReponse"),
        ], []),

        new("InscriptionRecueV2", "InscriptionRecue", "1 = 1", "IMINS_ID_IMINS",
        [
            Valeur("IMINS_ID_IMLOT", "IdLotInscription"), Valeur("IMINS_ID_INSCR", "IdSurete"), Valeur("IMINS_ID_DMND", "IdDemande"), Texte("IMINS_NUMERO_EDI", "NumeroEdi", "varchar(15)"), Texte("IMINS_NUM_INSCRIPTION", "NumeroInscription", "varchar(11)"),
            Texte("IMINS_TYPE_INSCRIPTION", "TypeSurete", "varchar(5)"), Moment("IMINS_DATE_INSCRIPTION", "DateInscription"), Moment("IMINS_DATE_EXPIRATION", "DateExpiration"), Texte("IMINS_ETAT_TRAITEMENT", "Etat", "varchar(2)"),
            Texte("IMINS_MOTIF_REJET", "MotifRejet", "char(3)"), ("IMINS_DESCRIPTION_BIEN", "CAST(f.DescriptionBien AS varchar(1396))", "DescriptionBien", "i.IMINS_DESCRIPTION_BIEN"), Valeur("IMINS_MONTANT_TOTAL", "MontantTotal"),
            Texte("IMINS_MONNAIE", "Monnaie", "char(3)"), Moment("IMINS_DATE_COMMENTAIRE", "DateCommentaire"), ("IMINS_TEXTE_COMMENTAIRE", "CAST(f.TexteCommentaire AS varchar(500))", "TexteCommentaire", "i.IMINS_TEXTE_COMMENTAIRE"),
            Valeur("IMINS_COMMENTAIRE_PUBLIABLE", "EstCommentairePubliable"), ("IMINS_REFERENCE_CONTRAT", "CAST(f.ReferenceContrat AS varchar(32))", "ReferenceContrat", "i.IMINS_REFERENCE_CONTRAT"),
        ], [], """
            INSERT INTO edi.MotifRejetInscription (Code, Libelle, EstActif) SELECT DISTINCT RTRIM(i.IMINS_MOTIF_REJET), RTRIM(i.IMINS_MOTIF_REJET), 0 FROM inserted AS i
            WHERE i.IMINS_MOTIF_REJET <> '' AND NOT EXISTS (SELECT 1 FROM edi.MotifRejetInscription AS m WHERE m.Code = RTRIM(i.IMINS_MOTIF_REJET));
            """),

        new("InscriptionOrigineV2", "InscriptionRecue", "1 = 1", "IMORI_ID_IMINS",
        [
            Valeur("IMORI_ID_ADRBS", "IdAdresseRecue"), Texte("IMORI_CIVILITE", "CiviliteRecue", "varchar(7)"), Texte("IMORI_DESIGNATION", "DesignationRecue", "varchar(128)"), Texte("IMORI_PATRONYME", "PatronymeRecu", "varchar(70)"),
            Texte("IMORI_PRENOMS", "PrenomsRecus", "varchar(62)"), Texte("IMORI_DENOMINATION", "DenominationRecue", "varchar(500)"), Texte("IMORI_NUM_SIREN", "SirenRecu", "varchar(10)"), Moment("IMORI_DATE_EXPIRATION", "DateExpirationRecue"),
            ("IMORI_DESCRIPTION_BIEN", "CAST(f.DescriptionRecue AS varchar(1396))", "DescriptionRecue", "i.IMORI_DESCRIPTION_BIEN"), Valeur("IMORI_MONTANT_TOTAL", "MontantRecu"), Texte("IMORI_MONNAIE", "MonnaieRecue", "char(3)"),
        ], [], Ecartees: ", f.Id + 0 AS IMORI_ID_IMORI" + AdresseDecoupee("IMORI_")) { EstComplement = true },

        new("DebiteurRecuV2", "DebiteurRecu", "1 = 1", "IMDEB_ID_IMDEB",
        [
            Valeur("IMDEB_ID_ADRBS", "IdAdresse"), Valeur("IMDEB_ID_IMINS", "IdInscriptionRecue"), Valeur("IMDEB_ID_RPRTR", "IdIdentite"), Valeur("IMDEB_ID_DBEND", "IdPartieSurete"), Valeur("IMDEB_NUM_ORDRE", "Ordre"),
            Texte("IMDEB_CIVILITE", "Civilite", "varchar(7)"), Texte("IMDEB_DESIGNATION", "Designation", "varchar(128)"), Texte("IMDEB_PATRONYME", "Patronyme", "varchar(70)"), Texte("IMDEB_PRENOMS", "Prenoms", "varchar(62)"),
            Texte("IMDEB_NOM_CONJOINT", "NomConjoint", "varchar(35)"), Texte("IMDEB_FORME_JURIDIQUE_UTI", "FormeJuridique", "varchar(10)"), Texte("IMDEB_DENOMINATION", "Denomination", "varchar(500)"), Texte("IMDEB_ACTIVITE", "Activite", "varchar(128)"),
            Texte("IMDEB_NUM_SIREN", "Siren", "varchar(10)"), Texte("IMDEB_NUMERO_EDI", "NumeroEdi", "varchar(8)"), Texte("IMDEB_LIBELLE_FORME_JURI", "LibelleFormeJuridique", "varchar(92)"),
        ], [], Ecartees: AdresseDecoupee("IMDEB_")),

        new("LotSurveillanceV2", "LotSurveillance", "1 = 1", "ISLOT_ID_ISLOT",
        [
            Agent("ISLOT_ID_UTLST"), Valeur("ISLOT_ID_DMND", "IdDemande"), Texte("ISLOT_NUMERO_EDI", "NumeroEdi", "varchar(8)"), Texte("ISLOT_ETAT_TRAITEMENT", "Etat", "varchar(2)"), Moment("ISLOT_DATE_ARRIVEE", "RecuLe"),
            Texte("ISLOT_CODE_CLIENT", "CodeClient", "varchar(8)"), Texte("ISLOT_NOM_CLIENT", "NomClient", "varchar(42)"), Valeur("ISLOT_ID_TRANSMISSION_ARRIVEE", "IdFluxArrivee"), Moment("ISLOT_DATE_CLOTURE", "ClosLe"),
        ], [], Ecartees: ", CAST(NULL AS int) AS ISLOT_ID_TRANSMISSION_DEPART"),

        new("DebiteurSurveilleV2", "DebiteurSurveille", "1 = 1", "ISDEB_ID_ISDEB",
        [
            Valeur("ISDEB_ID_ISLOT", "IdLotSurveillance"), Valeur("ISDEB_ID_ADRBS", "IdAdresse"), Valeur("ISDEB_ID_RPRTR", "IdIdentite"), Valeur("ISDEB_ID_ADRBS_CIBLE", "IdAdresseSurveillee"), Valeur("ISDEB_ID_TRSCOD", "IdSocieteSurveillee"),
            Texte("ISDEB_ETAT_TRAITEMENT", "Etat", "varchar(2)"), Texte("ISDEB_NUM_SURVEILLANCE", "NumeroSurveillance", "varchar(10)"), Moment("ISDEB_DATE_DEMANDE", "DemandeeLe"), Texte("ISDEB_REF_CLIENT", "ReferenceClient", "varchar(15)"),
            Texte("ISDEB_CODE_CATALOGUE_IP", "CodeCatalogue", "varchar(6)"), Texte("ISDEB_TYPE_MOUVEMENT", "TypeMouvement", "varchar(2)"), Texte("ISDEB_SIREN", "Siren", "varchar(10)"), Texte("ISDEB_DENOMINATION", "Denomination", "varchar(64)"),
        ], [], Ecartees: AdresseDecoupee("ISDEB_")),

        new("SocieteSurveilleeV2", "SocieteSurveillee", "1 = 1", "DEB_TRSCOD_ID_TRSCOD", [Valeur("DEB_TRSCOD_ID_ENTRP", "IdIdentite"), Valeur("DEB_TRSCOD_ID_ADRBS", "IdAdresse")], [], Ecartees: ", CAST(NULL AS datetime) AS DEB_TRSCOD_DATE_TRANS_ORPHELIN"),

        new("EvenementTransmisV2", "EvenementTransmis", "1 = 1", "EXPHC_ID_EXPHC",
        [
            Valeur("EXPHC_INSTN_ID_INSTN", "IdInstance"), Valeur("EXPHC_APPAF_ID_APPAF", "IdAppel"), Valeur("EXPHC_DCJDC_ID_DCJDC", "IdDecision"), Valeur("EXPHC_NUM_HISTO", "Numero"), Texte("EXPHC_REFERENCE", "Reference", "varchar(25)"),
        ], []),
    ];
}
