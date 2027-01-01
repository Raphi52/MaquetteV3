namespace RigV3.Serveur.Import;

/// <summary>
/// LES NOTIFICATIONS AUX AUTRES GREFFES (lot 8 du plan-ed72ac5b, 01/01/2027). Base/migrations/EDI-030_notifications-entre-greffes.sql ; explique : docs/reconstruction/modele-v3/echanges.md § 7.
///
/// Mesure sur RIG_DEV entier le 01/01/2027 (lecture seule) : 12 788 notifications du registre et leurs 17 515 objets, 1 779 judiciaires, 7 412 anterieures a 2003 dont 26 d'un encaissement disparu ; 10 808
/// mandataires, 8 d'aucune notification, certains partages : chaque notification porte le sien. Tous les greffes et tous les types y sont connus, PCL et PCS mis a part.
/// </summary>
public static class NotificationsEntreGreffes
{
    /// <summary>Ce que dit la colonne Domaine.</summary>
    public const string Registre = "Rcs", Judiciaire = "Judiciaire", Papier = "Courrier";

    /// <summary>Ce que dit la colonne Reglement : a regler par lettre-cheque, a regler a un greffe qui echange par EDI, refusee par lui, retiree de la liste, reglee.</summary>
    public const string ARegler = "ARegler", AReglerEdi = "AReglerEdi", Rejetee = "Rejetee", Supprimee = "Supprimee", Reglee = "Reglee";

    private static (string, string)[] Sous(string prefixe, params (string V2, string V3)[] colonnes) => [.. colonnes.Select(c => (prefixe + c.V2, c.V3))];

    private const string Recalculee = "ce que la notification annonce se lit au dossier et dans ses objets : aucun ecran ne lit cette photographie", AdresseEcrite = "l'adresse en clair : rcs.Adresse la porte (IdAdresseMandataire)";

    private static readonly Conversion EnReglement = new("les sentinelles de RIG v2 en toutes lettres : vide, 0 (EDI), -1 (rejetee), 1 (supprimee), sinon l'encaissement",
        $"CASE WHEN {{0}} IS NULL THEN N'{ARegler}' WHEN {{0}} = 0 THEN N'{AReglerEdi}' WHEN {{0}} < 0 THEN N'{Rejetee}' WHEN {{0}} = 1 THEN N'{Supprimee}' ELSE N'{Reglee}' END");

    private static Conversion LEncaissement => new("l'encaissement, si RIG v2 l'a encore", "CASE WHEN {0} > 1 THEN enc.Id END") { Vides = "{0} <= 1 OR enc.Id IS NULL" };

    private static string SonEncaissement(string colonne) => $"LEFT JOIN (SELECT ecx.ENCMT_ID_ENCMT AS Id FROM dbo.ENCAISSEMENT AS ecx) AS enc ON enc.Id = {colonne}";

    private static ColonneReprise DuMandataire(string v2, string v3, string expression = "NULLIF(RTRIM({0}), '')") => new("", v3, new("le mandataire de la notification (NOTIFICATION_RCS_XML_MANDATAIRE)", expression.Replace("{0}", "NTXMDT_" + v2, StringComparison.Ordinal)));

    private static readonly Recommandes.Table

        Type = new("TYPE_NOTIFICATION", "TypeNotification", "R_TYPENOTIFI_VALEUR", Sous("R_TYPENOTIFI_",
        [
            ("VALEUR", "Code"), ("LIBELLE_ECRAN", "Libelle"), ("MONTANT", "Montant"), ("CODE_TARIF", "CodeTarif"), ("UTILISABLE_SAISIE", "EstActif"),
        ]))
        {
            EstListe = true, Sommes = ["Montant"],
            HorsListe = new([new("NOTIFICATION_RCS_XML", "NTFXML_TYPE_NOTIFICATION"), new("NOTIFICATION_RCS", "NTFRC_TYPE_NOTIFICATION"), new("NOTIFICATION_JUD_XML", "NTFJUDXML_TYPE_NOTIFICATION")])
            {
                Connus =
                [
                    new("PCL", "Évènement d'une procédure collective", "RIG v2 l'ecrit sur chaque notification judiciaire, sa liste ne l'a pas"),
                    new("PCS", "Suppression d'un évènement de procédure collective", "RIG v2 et la V3 l'ecrivent a la suppression d'un evenement, sa liste ne l'a pas"),
                ],
            },
            Ecartees = EcartsDeListe.Ecarter("R_TYPENOTIFI_", (EcartsDeListe.AncienCode, "ISO SYNONYME AMITEL AGORA GAGI PARIS"), (EcartsDeListe.Suivi, "DATE_CREATION AUTEUR_CREATION DATE_MODIF AUTEUR_MODIF DATE_DESACTIVATION ETAT"),
                (EcartsDeListe.FormeEdition, "ABREGE_EDIT SIMPLIFIE_EDIT DEVELOPPE_EDIT EXHAUSTIF_EDIT"),
                ("reglage de la reception et de l'emission par fax de RIG v2, que rien ne lit", "REC_FREQEXPERT REC_AUTH REC_STOP REC_NIV EMI_FREQEXPERT EMI_AUTH EMI_STOP"), ("ni ecran ni edition ne le lit", "MONNAIE CODE_TARIF_REVERSE")),
        },

        // Le registre d'abord : ses notifications gardent leur numero.
        DuRegistre = new("NOTIFICATION_RCS_XML", "NotificationGreffe", "NTFXML_ID_NTFXML", Sous("NTFXML_",
        [
            ("ID_NTFXML", "Id"), ("ID_ACTRC", "IdAction"), ("ID_ENCMT", "IdEncaissement"), ("TYPE_NOTIFICATION", "TypeNotification"), ("CODE_GREFFE", "CodeGreffe"), ("TYPE_DESTINATAIRE", "TypeDestinataire"), ("ETAT_TRAITMENT", "Etat"),
            ("DATE_GENERATION", "CreeLe"), ("DATE_ENVOI", "EnvoyeeLe"), ("DATE_RECEPTION", "RecueLe"), ("DATE_TRAITEMENT", "TraiteeLe"), ("TEXTE_MENTION", "Texte"), ("LIBELLE_REJET", "Motif"),
        ]))
        {
            EstUneSource = true, Filtre = "f.Domaine = N'Rcs'", Liens = ["IdAction", "IdEncaissement", "TypeNotification", "CodeGreffe", "IdAdresseMandataire"],
            Visees = new() { ["IdAdresseMandataire"] = "ADRESSE_BASE" },
            Complements =
            [
                new("", "Domaine", Conversion.Constante(Registre)), new("NTFXML_ID_NTFXML", "Identifiant"), new("NTFXML_ID_ENCMT", "Reglement", EnReglement),
                new("", "Commentaire", new("la description saisie (NOTIFICATION_RCS_XML_DETAIL)", "NULLIF(CONVERT(nvarchar(max), NTXDT_DESCRIPTIF), '')")),
                DuMandataire("NOM_MANDATAIRE", "Mandataire"), DuMandataire("CIVILITE", "CiviliteMandataire"), DuMandataire("NOM", "NomMandataire"), DuMandataire("PRENOM", "PrenomMandataire"),
                DuMandataire("ID_ADRBS", "IdAdresseMandataire", "{0}"), DuMandataire("DESTINATAIRE_PAIEMENT", "DestinatairePaiement"),
            ],
            Jointure = string.Join(" ", SonEncaissement("NTFXML_ID_ENCMT"), "LEFT JOIN dbo.NOTIFICATION_RCS_XML_DETAIL ON NTXDT_ID_NTXDT = NTFXML_ID_NTXDT LEFT JOIN dbo.NOTIFICATION_RCS_XML_MANDATAIRE ON NTXMDT_ID_NTXMDT = NTFXML_ID_NTXMDT"),
            Conversions = new() { ["NTFXML_ID_ENCMT"] = LEncaissement, ["NTFXML_TYPE_DESTINATAIRE"] = Conversion.VideEnNull, ["NTFXML_ETAT_TRAITMENT"] = Conversion.VideEnNull },
            Rendues = new() { ["NTFXML_ID_ENCMT"] = $"CASE f.Reglement WHEN N'{AReglerEdi}' THEN 0 WHEN N'{Rejetee}' THEN -1 WHEN N'{Supprimee}' THEN 1 WHEN N'{Reglee}' THEN f.IdEncaissement END" },
            Jointes =
            [
                new("NOTIFICATION_RCS_XML_DETAIL", "NTXDT_ID_NTXDT", "NTXDT_ID_NTXDT = NTFXML_ID_NTXDT")
                {
                    Ecartees = EcartsDeListe.Ecarter("NTXDT_", (Recalculee, "ID_NTXDT DENO_USAGE DENO_USAGE_ANC DENO_USAGE_DT SIGLE SIGLE_ANC SIGLE_DT FORME_JURIDIQUE_UTI FORME_JURIDIQUE_UTI_ANC FORME_JURIDIQUE_UTI_DT ASSOCIE_UNIQUE " +
                        "ASSOCIE_UNIQUE_ANC ASSOCIE_UNIQUE_DT DATE_DISSOLUTION DATE_DISSOLUTION_DT DATE_CESSATION DATE_CESSATION_DT PATRONYME PATRONYME_ANC PATRONYME_DT NOM_USAGE NOM_USAGE_ANC NOM_USAGE_DT PRENOMS_ETAT_CIVIL " +
                        "PRENOMS_ETAT_CIVIL_ANC PRENOMS_ETAT_CIVIL_DT PRENOM_USAGE PRENOM_USAGE_ANC PRENOM_USAGE_DT PSEUDONYME PSEUDONYME_ANC PSEUDONYME_DT PRENOM_PSEUDO PRENOM_PSEUDO_ANC PRENOM_PSEUDO_DT ACTIVITE ACTIVITE_ANC " +
                        "ACTIVITE_DT MAINTENU_SUPP TYPE_ADR ID_ADRBS ID_ADRBS_ANC ID_ADRBS_DE ID_ADRBS_DT DESTINATION")),
                    Seules = new("NOT EXISTS (SELECT 1 FROM dbo.NOTIFICATION_RCS_XML AS ntx WHERE ntx.NTFXML_ID_NTXDT = NTXDT_ID_NTXDT)", "la description d'une notification que RIG v2 a supprimee (8 dans RIG_DEV, vides)"),
                },
                new("NOTIFICATION_RCS_XML_MANDATAIRE", "NTXMDT_ID_NTXMDT", "NTXMDT_ID_NTXMDT = NTFXML_ID_NTXMDT")
                {
                    Ecartees = EcartsDeListe.Ecarter("NTXMDT_", ("son numero : la notification le porte", "ID_NTXMDT"), (AdresseEcrite, "ADRESSE CODE_POSTAL LOCALITE PAYS SUITE_ADRESSE")),
                    Seules = new("NOT EXISTS (SELECT 1 FROM dbo.NOTIFICATION_RCS_XML AS ntx WHERE ntx.NTFXML_ID_NTXMDT = NTXMDT_ID_NTXMDT)", "le mandataire d'une notification que RIG v2 a supprimee (8 dans RIG_DEV)"),
                },
            ],
            Ecartees = EcartsDeListe.Ecarter("NTFXML_", ("la photographie du dossier (NOTIFICATION_RCS_XML_DOSSIER), que rien ne relit", "ID_NTXDSS"), ("rejointe : sa description et son mandataire sont sur la ligne", "ID_NTXDT ID_NTXMDT"),
                ("le code EDI du greffe destinataire : il se deduit du greffe", "CODE_GREFFE_EDI"), ("vide partout", "NUMERO_LOT IDENTIFIANT COMMENTAIRE ID_NOTIFICATION_BC"), ("le flux parti, que la base commune garde", "FLUX_XML")),
        },

        Objet = new("TYPE_NOTIFICATION_RCS_XML", "NotificationObjet", "TYPNXL_ID_TYPNXL",
        [
            ("TYPNXL_ID_TYPNXL", "Id"), ("TYPNXL_ID_NTFXML", "IdNotificationGreffe"), ("TYPNXL_TYPE_NOTIFICATION_EDI", "Evenement"), ("TYPNXL_DATE_EFFET", "DateEffet"), ("NTFXML_TYPE_ETABLISSEMENT", "TypeEtablissement"),
            ("TYPNXL_SORT_ACTIVITE", "SortActivite"), ("TYPNXL_GREFFE_ETAB_ORIGINE", "GreffeOrigine"), ("TYPNXL_ID_ADRBS_ETAB_ORIGINE", "IdAdresseOrigine"),
        ])
        {
            Liens = ["IdNotificationGreffe", "GreffeOrigine", "IdAdresseOrigine"], Visees = new() { ["IdNotificationGreffe"] = "NOTIFICATION_RCS_XML", ["IdAdresseOrigine"] = "ADRESSE_BASE" },
            Conversions = new() { ["NTFXML_TYPE_ETABLISSEMENT"] = Conversion.VideEnNull, ["TYPNXL_SORT_ACTIVITE"] = Conversion.VideEnNull, ["TYPNXL_GREFFE_ETAB_ORIGINE"] = Conversion.VideEnNull },
        },

        DuTribunal = new("NOTIFICATION_JUD_XML", "NotificationGreffe", "NTFJUDXML_ID_NTFJUDXML", Sous("NTFJUDXML_",
        [
            ("ID_DMND", "IdDemande"), ("ID_EVNPR", "IdEvenement"), ("ID_PRCLL", "IdProcedure"), ("CODE_GREFFE", "CodeGreffe"), ("TYPE_NOTIFICATION", "TypeNotification"), ("TYPE_DESTINATAIRE", "TypeDestinataire"),
            ("CODE_EVE_PRO", "TypeEvenement"), ("TEXTE_NARRATIF", "Texte"), ("COMMENTAIRE", "Commentaire"), ("ETAT_TRAITMENT", "Etat"), ("DATE_GENERATION", "CreeLe"), ("DATE_ENVOI", "EnvoyeeLe"), ("DATE_RECEPTION", "RecueLe"),
            ("DATE_TRAITEMENT", "TraiteeLe"), ("ERREUR", "Motif"), ("AUTEUR_SUPPRESSION", "SupprimeePar"), ("DATE_SUPRESSION", "SupprimeeLe"), ("ID_EVNPR_SUPPR", "NumeroEvenementSupprime"), ("ID_NTFJUDXML_SUPPR", "IdNotificationSupprimee"),
        ]))
        {
            EstUneSource = true, Filtre = "f.Domaine = N'Judiciaire'", Liens = ["IdDemande", "IdEvenement", "IdProcedure", "CodeGreffe", "TypeNotification", "TypeEvenement", "IdNotificationSupprimee", "IdDossier"],
            Visees = new() { ["IdNotificationSupprimee"] = "NOTIFICATION_JUD_XML", ["IdDossier"] = LienImport.SelonLaLigne },
            Complements =
            [
                new("", "Domaine", Conversion.Constante(Judiciaire)), new("NTFJUDXML_ID_NTFJUDXML", "Identifiant"),
                new("", "IdDossier", Conversion.LUnOuLAutre(("DOSSIER_RCS", "NTFJUDXML_ID_DSRCS"), ("NON_INSCRIT", "NTFJUDXML_ID_NINSC")) with { Vides = "NTFJUDXML_ID_DSRCS IS NULL AND NTFJUDXML_ID_NINSC IS NULL" }),
            ],
            Conversions = new() { ["NTFJUDXML_TYPE_DESTINATAIRE"] = Conversion.VideEnNull, ["NTFJUDXML_CODE_EVE_PRO"] = Conversion.VideEnNull, ["NTFJUDXML_TEXTE_NARRATIF"] = Conversion.VideEnNull },
            Ecartees =
            [
                .. EcartsDeListe.Ecarter("NTFJUDXML_", ("le debiteur, inscrit ou non : IdDossier", "ID_DSRCS ID_NINSC"), ("le flux parti la designe deja (edi.FluxSortant.RigId)", "IDENTIFIANT_FLUX_SORTANT")),
                new("NTFJUDXML_ID_AFFPA", "vide partout : aucun patrimoine affecte n'a ete notifie"),
            ],
        },

        // Parties sur papier de 1998 a 2002 : elles tiennent encore leur inscription au registre, qu'une notification empeche d'effacer.
        SurPapier = new("NOTIFICATION_RCS", "NotificationGreffe", "NTFRC_ID_NTFRC", Sous("NTFRC_",
        [
            ("ID_ACTRC", "IdAction"), ("ID_ENCMT", "IdEncaissement"), ("TYPE_NOTIFICATION", "TypeNotification"), ("CODE_GREFFE", "CodeGreffe"), ("DATE_FORMALITE", "CreeLe"), ("DATE_ENVOI", "EnvoyeeLe"), ("TEXTE_NOTIFICATION", "Texte"),
        ]))
        {
            EstUneSource = true, Filtre = "f.Domaine = N'Courrier'", Liens = ["IdAction", "IdEncaissement", "TypeNotification", "CodeGreffe"],
            Complements = [new("", "Domaine", Conversion.Constante(Papier)), new("NTFRC_ID_NTFRC", "Identifiant"), new("NTFRC_ID_ENCMT", "Reglement", EnReglement)],
            Jointure = SonEncaissement("NTFRC_ID_ENCMT"), Conversions = new() { ["NTFRC_ID_ENCMT"] = LEncaissement },
            Ecartees = EcartsDeListe.Ecarter("NTFRC_", ("le suivi du bordereau papier, arrete en 2002 : aucun ecran ne le lit", "NUM_ORDRE NUM_BORDEREAU ETAT_NOTIF")),
        };

    /// <summary>Les codes d'evenement que seule une notification porte.</summary>
    internal static readonly CodePorte[] Evenements = [new("NOTIFICATION_JUD_XML", "NTFJUDXML_CODE_EVE_PRO", "NTFJUDXML_CODE_EVE_PRO <> ''")];

    /// <summary>Ce que <see cref="ModeleNeuf"/> en garde.</summary>
    public static readonly Recommandes.Table[] Tables = [Type, DuRegistre, Objet, DuTribunal, SurPapier];
}

public sealed class ReglesNotificationsGreffes : IReglesImport
{
    public string Domaine => Recommandes.Schema;

    public IEnumerable<TableImport> Tables => NotificationsEntreGreffes.Tables.Select(t => t.Regle());
}
