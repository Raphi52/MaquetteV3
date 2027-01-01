namespace RigV3.Serveur.Import;

/// <summary>
/// LES INSCRIPTIONS ET LES SURVEILLANCES RECUES DES CREANCIERS, CE QUI A ETE TRANSMIS DES INSTANCES (lot 8 du plan-ed72ac5b, 01/01/2027).
/// Base/migrations/EDI-029_inscriptions-et-surveillances-recues.sql ; explique : docs/reconstruction/modele-v3/echanges.md § 6.
///
/// Mesure sur RIG_DEV entier le 01/01/2027 (lecture seule) : 38 492 lots de 88 678 inscriptions, chacune avec sa ligne EDI_IM_ORIGINE (une pour une) ; 88 690 debiteurs, dont 159 d'une entreprise et 1 147
/// d'un debiteur d'inscription disparus ; 6 691 lots de 34 310 surveillances ; 88 424 entreprises surveillees, dont 686 disparues ; 971 963 evenements transmis, 987 d'une instance supprimee.
/// </summary>
public static class InscriptionsDesCreanciers
{
    private static (string, string)[] Sous(string prefixe, params (string V2, string V3)[] colonnes) => [.. colonnes.Select(c => (prefixe + c.V2, c.V3))];

    private static string Connu(string alias, string table, string cle, string colonne) => $"LEFT JOIN (SELECT {alias}x.{cle} AS Id FROM dbo.{table} AS {alias}x) AS {alias} ON {alias}.Id = {colonne}";

    private const string AdresseDecoupee = "decoupage de l'adresse recue, vide partout : rcs.Adresse la porte", SuiteDeLAdresse = "la suite de l'adresse recue : rcs.Adresse la porte deja";

    private static readonly Recommandes.Table

        MotifInscription = new("EDI_IM_MOTIF_REJET", "MotifRejetInscription", "IMREJ_VALEUR", Sous("IMREJ_",
        [
            ("VALEUR", "Code"), ("LIBELLE", "Libelle"),
        ])) { EstListe = true, Conversions = new() { ["IMREJ_VALEUR"] = new("le numero en texte", "CONVERT(nvarchar(3), {0})") } },

        MotifSurveillance = new("EDI_IS_MOTIF_REJET", "MotifRejetSurveillance", "ISREJ_VALEUR", Sous("ISREJ_",
        [
            ("VALEUR", "Code"), ("LIBELLE", "Libelle"),
        ])) { EstListe = true },

        Creancier = new("EDI_IM_CREANCIER", "CreancierEmetteur", "IMCRN_ID_IMCRN", Sous("IMCRN_",
        [
            ("ID_IMCRN", "Id"), ("NUMERO_EDI", "NumeroEdi"), ("ID_ADRBS", "IdAdresse"), ("CIVILITE", "Civilite"), ("NOM", "Nom"), ("ABREGE", "NomAbrege"), ("GROUPE_APPARTENANCE", "Groupe"), ("SUITE_ADRESSE", "ComplementAdresse"),
            ("DATE_DERNIERE_MODIFICATION", "ModifieLe"),
        ]))
        {
            Liens = ["IdAdresse", "Civilite"], Visees = new() { ["IdAdresse"] = "ADRESSE_BASE" }, Conversions = new() { ["IMCRN_NUMERO_EDI"] = SansBlancs },
            Ecartees = [new("IMCRN_BOITE_POSTALE", AdresseDecoupee, "{0} = ''"), new("IMCRN_CEDEX", AdresseDecoupee, "{0} = ''"), new("IMCRN_DIVISION_TERRIT", AdresseDecoupee, "{0} = ''")],
        },

        LotInscription = new("EDI_IM_LOT", "LotInscription", "IMLOT_ID_IMLOT", Sous("IMLOT_",
        [
            ("ID_IMLOT", "Id"), ("ID_IMCRN", "IdCreancierEmetteur"), ("NUMERO_EDI", "NumeroEdi"), ("ETAT_TRAITEMENT", "Etat"), ("DATE_ARRIVEE", "RecuLe"), ("ID_DMND", "IdDemande"), ("ID_UTLST", "IdCompte"),
            ("NUMERO_FACTURE", "NumeroFacture"), ("ID_TRANSMISSION_ARRIVE", "IdFluxArrivee"), ("ID_TRANSMISSION_DEPART", "IdFichierReponse"),
        ]))
        {
            Liens = ["IdCreancierEmetteur", "IdDemande", "IdCompte"], Jointure = Clients.AgentConnu("IMLOT_ID_UTLST"), Numeros = ["NumeroEdi"],
            Conversions = new() { ["IMLOT_ID_UTLST"] = Clients.SiConnu("agt", "l'agent, si RIG v2 l'a encore"), ["IMLOT_NUMERO_FACTURE"] = SansBlancs },
        },

        Inscription = new("EDI_IM_INSCRIPTION", "InscriptionRecue", "IMINS_ID_IMINS",
        [
            .. Sous("IMINS_",
            [
                ("ID_IMINS", "Id"), ("ID_IMLOT", "IdLotInscription"), ("ID_INSCR", "IdSurete"), ("ID_DMND", "IdDemande"), ("NUMERO_EDI", "NumeroEdi"), ("NUM_INSCRIPTION", "NumeroInscription"), ("TYPE_INSCRIPTION", "TypeSurete"),
                ("DATE_INSCRIPTION", "DateInscription"), ("DATE_EXPIRATION", "DateExpiration"), ("ETAT_TRAITEMENT", "Etat"), ("MOTIF_REJET", "MotifRejet"), ("DESCRIPTION_BIEN", "DescriptionBien"), ("MONTANT_TOTAL", "MontantTotal"),
                ("MONNAIE", "Monnaie"), ("DATE_COMMENTAIRE", "DateCommentaire"), ("TEXTE_COMMENTAIRE", "TexteCommentaire"), ("COMMENTAIRE_PUBLIABLE", "EstCommentairePubliable"), ("REFERENCE_CONTRAT", "ReferenceContrat"),
            ]),
        ])
        {
            Liens = ["IdLotInscription", "IdSurete", "IdDemande", "TypeSurete", "MotifRejet", "IdAdresseRecue"], Visees = new() { ["IdAdresseRecue"] = "ADRESSE_BASE" },
            Numeros = ["NumeroEdi", "NumeroInscription"], Sommes = ["MontantTotal", "MontantRecu"],
            Complements = [.. Sous("IMORI_", Recues).Select(c => new ColonneReprise("", c.Item2, new("ce que le creancier a envoye (EDI_IM_ORIGINE)",
                (c.Item1 == "IMORI_DATE_EXPIRATION" ? Conversion.JourSeul.Expression : c.Item1 == "IMORI_MONNAIE" ? SansBlancs.Expression : "{0}").Replace("{0}", c.Item1, StringComparison.Ordinal))))],
            Jointure = "LEFT JOIN dbo.EDI_IM_ORIGINE ON IMORI_ID_IMINS = IMINS_ID_IMINS",
            Jointes =
            [
                new("EDI_IM_ORIGINE", "IMORI_ID_IMORI", "IMORI_ID_IMINS = IMINS_ID_IMINS")
                {
                    Ecartees =
                    [
                        .. EcartsDeListe.Ecarter("IMORI_", ("son numero : il n'a qu'une ligne par inscription, que rien ne vise", "ID_IMORI"), ("l'inscription elle-meme", "ID_IMINS"), (SuiteDeLAdresse, "SUITE_ADRESSE")),
                        new("IMORI_BOITE_POSTALE", AdresseDecoupee, "{0} = ''"), new("IMORI_CEDEX", AdresseDecoupee, "{0} = ''"), new("IMORI_DIVISION_TERRIT", AdresseDecoupee, "{0} = ''"),
                    ],
                },
            ],
            Conversions = new()
            {
                ["IMINS_DATE_INSCRIPTION"] = Conversion.JourSeul, ["IMINS_DATE_EXPIRATION"] = Conversion.JourSeul, ["IMINS_DATE_COMMENTAIRE"] = Conversion.JourSeul, ["IMINS_MOTIF_REJET"] = SansBlancs, ["IMINS_MONNAIE"] = SansBlancs,
                ["IMINS_TYPE_INSCRIPTION"] = Conversion.VideEnNull,
            },
        },

        Debiteur = new("EDI_IM_DEBITEUR", "DebiteurRecu", "IMDEB_ID_IMDEB", Sous("IMDEB_",
        [
            ("ID_IMDEB", "Id"), ("ID_IMINS", "IdInscriptionRecue"), ("NUM_ORDRE", "Ordre"), ("NUMERO_EDI", "NumeroEdi"), ("ID_ADRBS", "IdAdresse"), ("ID_RPRTR", "IdIdentite"), ("ID_DBEND", "IdPartieSurete"), ("CIVILITE", "Civilite"),
            ("DESIGNATION", "Designation"), ("PATRONYME", "Patronyme"), ("PRENOMS", "Prenoms"), ("NOM_CONJOINT", "NomConjoint"), ("FORME_JURIDIQUE_UTI", "FormeJuridique"), ("LIBELLE_FORME_JURI", "LibelleFormeJuridique"),
            ("DENOMINATION", "Denomination"), ("ACTIVITE", "Activite"), ("NUM_SIREN", "Siren"),
        ]))
        {
            Liens = ["IdInscriptionRecue", "IdAdresse", "IdIdentite", "IdPartieSurete"], Visees = new() { ["IdAdresse"] = "ADRESSE_BASE", ["IdIdentite"] = "ENTREPRISE", ["IdPartieSurete"] = "DEBITEUR_END" },
            Jointure = Connu("ent", "ENTREPRISE", "ENTRP_ID_RPRTR", "IMDEB_ID_RPRTR") + " " + Connu("dbe", "DEBITEUR_END", "DBEND_ID_DBEND", "IMDEB_ID_DBEND"),
            Conversions = new()
            {
                ["IMDEB_ID_RPRTR"] = Clients.SiConnu("ent", "l'entreprise, si RIG v2 l'a encore : aucune cle ne l'y tenait"), ["IMDEB_ID_DBEND"] = Clients.SiConnu("dbe", "le debiteur de l'inscription, si RIG v2 l'a encore : aucune cle ne l'y tenait"),
            },
            Ecartees =
            [
                .. EcartsDeListe.Ecarter("IMDEB_", (SuiteDeLAdresse, "SUITE_ADRESSE")), new("IMDEB_BOITE_POSTALE", AdresseDecoupee, "{0} = ''"), new("IMDEB_CEDEX", AdresseDecoupee, "{0} = ''"),
                new("IMDEB_DIVISION_TERRIT", AdresseDecoupee, "{0} = ''"),
            ],
        },

        Tarif = new("EDI_IM_TARIF", "TarifInscription", "IMTRF_CODE_ARTICLE|IMTRF_TYPE_INSCRIPTION", Sous("IMTRF_",
        [
            ("CODE_ARTICLE", "CodeArticle"), ("TYPE_INSCRIPTION", "TypesSurete"), ("COURRIER", "EstParCourrier"), ("RENOUVELLEMENT", "EstRenouvellement"), ("INFERIEUR_SEUIL", "EstSousSeuil"),
        ])),

        Societe = new("DEBITEUR_TRANSCOD_NUMDEB", "SocieteSurveillee", "DEB_TRSCOD_ID_TRSCOD", Sous("DEB_TRSCOD_",
        [
            ("ID_TRSCOD", "Id"), ("ID_ENTRP", "IdIdentite"), ("ID_ADRBS", "IdAdresse"),
        ]))
        {
            Liens = ["IdIdentite", "IdAdresse"], Visees = new() { ["IdIdentite"] = "ENTREPRISE", ["IdAdresse"] = "ADRESSE_BASE" },
            Jointure = Connu("ent", "ENTREPRISE", "ENTRP_ID_RPRTR", "DEB_TRSCOD_ID_ENTRP") + " " + Connu("adr", "ADRESSE_BASE", "ADRBS_ID_ADRBS", "DEB_TRSCOD_ID_ADRBS"),
            Conversions = new()
            {
                ["DEB_TRSCOD_ID_ENTRP"] = Clients.SiConnu("ent", "l'entreprise, si RIG v2 l'a encore : aucune cle ne l'y tenait"), ["DEB_TRSCOD_ID_ADRBS"] = Clients.SiConnu("adr", "l'adresse, si RIG v2 l'a encore : aucune cle ne l'y tenait"),
            },
            Ecartees = EcartsDeListe.Ecarter("DEB_TRSCOD_", ("le jour ou RIG v2 a vu que l'entreprise avait disparu : IdIdentite vide le dit", "DATE_TRANS_ORPHELIN")),
        },

        LotSurveillance = new("EDI_IS_LOT", "LotSurveillance", "ISLOT_ID_ISLOT", Sous("ISLOT_",
        [
            ("ID_ISLOT", "Id"), ("NUMERO_EDI", "NumeroEdi"), ("ETAT_TRAITEMENT", "Etat"), ("DATE_ARRIVEE", "RecuLe"), ("DATE_CLOTURE", "ClosLe"), ("CODE_CLIENT", "CodeClient"), ("NOM_CLIENT", "NomClient"), ("ID_DMND", "IdDemande"),
            ("ID_UTLST", "IdCompte"), ("ID_TRANSMISSION_ARRIVEE", "IdFluxArrivee"),
        ]))
        {
            Liens = ["IdDemande", "IdCompte"], Jointure = Clients.AgentConnu("ISLOT_ID_UTLST"), Numeros = ["NumeroEdi"],
            Conversions = new() { ["ISLOT_ID_UTLST"] = Clients.SiConnu("agt", "l'agent, si RIG v2 l'a encore (aucune cle ne l'y tenait)") },
            Ecartees = [new("ISLOT_ID_TRANSMISSION_DEPART", "vide partout : RIG v2 ne l'ecrit pas", "{0} = 0")],
        },

        Surveille = new("EDI_IS_DEBITEUR", "DebiteurSurveille", "ISDEB_ID_ISDEB", Sous("ISDEB_",
        [
            ("ID_ISDEB", "Id"), ("ID_ISLOT", "IdLotSurveillance"), ("ID_ADRBS", "IdAdresse"), ("ID_RPRTR", "IdIdentite"), ("ID_ADRBS_CIBLE", "IdAdresseSurveillee"), ("ID_TRSCOD", "IdSocieteSurveillee"), ("ETAT_TRAITEMENT", "Etat"),
            ("NUM_SURVEILLANCE", "NumeroSurveillance"), ("DATE_DEMANDE", "DemandeeLe"), ("REF_CLIENT", "ReferenceClient"), ("CODE_CATALOGUE_IP", "CodeCatalogue"), ("TYPE_MOUVEMENT", "TypeMouvement"), ("SIREN", "Siren"),
            ("DENOMINATION", "Denomination"),
        ]))
        {
            Liens = ["IdLotSurveillance", "IdAdresse", "IdIdentite", "IdAdresseSurveillee", "IdSocieteSurveillee"],
            Visees = new() { ["IdAdresse"] = "ADRESSE_BASE", ["IdAdresseSurveillee"] = "ADRESSE_BASE", ["IdIdentite"] = "ENTREPRISE" },
            Conversions = new() { ["ISDEB_DATE_DEMANDE"] = Conversion.JourSeul }, Numeros = ["NumeroSurveillance"],
            Ecartees =
            [
                .. EcartsDeListe.Ecarter("ISDEB_", (SuiteDeLAdresse, "SUITE_ADRESSE")), new("ISDEB_BOITE_POSTALE", AdresseDecoupee, "{0} = ''"), new("ISDEB_CEDEX", AdresseDecoupee, "{0} = ''"),
                new("ISDEB_DIVISION_TERRIT", AdresseDecoupee, "{0} = ''"),
            ],
        },

        Transmis = new("EXPERIAN_HISTO_CENTRALISATION", "EvenementTransmis", "EXPHC_ID_EXPHC", Sous("EXPHC_",
        [
            ("ID_EXPHC", "Id"), ("INSTN_ID_INSTN", "IdInstance"), ("APPAF_ID_APPAF", "IdAppel"), ("DCJDC_ID_DCJDC", "IdDecision"), ("NUM_HISTO", "Numero"), ("REFERENCE", "Reference"),
        ]))
        {
            Liens = ["IdInstance", "IdAppel", "IdDecision"],
            Jointure = string.Join(" ", Connu("ins", "INSTANCE", "INSTN_ID_INSTN", "EXPHC_INSTN_ID_INSTN"), Connu("app", "APPEL_AFFAIRE", "APPAF_ID_APPAF", "EXPHC_APPAF_ID_APPAF"), Connu("dcj", "DECISION_JUDICIAIRE", "DCJDC_ID_DCJDC", "EXPHC_DCJDC_ID_DCJDC")),
            Conversions = new() { ["EXPHC_APPAF_ID_APPAF"] = Clients.SiConnu("app", "l'appel, si RIG v2 l'a encore"), ["EXPHC_DCJDC_ID_DCJDC"] = Clients.SiConnu("dcj", "la decision, si RIG v2 l'a encore") },
        };

    /// <summary>Ce que le creancier a envoye (EDI_IM_ORIGINE), sur la ligne de son inscription.</summary>
    private static (string V2, string V3)[] Recues =>
    [
        ("ID_ADRBS", "IdAdresseRecue"), ("CIVILITE", "CiviliteRecue"), ("DESIGNATION", "DesignationRecue"), ("PATRONYME", "PatronymeRecu"), ("PRENOMS", "PrenomsRecus"), ("DENOMINATION", "DenominationRecue"), ("NUM_SIREN", "SirenRecu"),
        ("DATE_EXPIRATION", "DateExpirationRecue"), ("DESCRIPTION_BIEN", "DescriptionRecue"), ("MONTANT_TOTAL", "MontantRecu"), ("MONNAIE", "MonnaieRecue"),
    ];

    private static Conversion SansBlancs => new("sans les blancs qui le completent ; vide : NULL", "NULLIF(RTRIM({0}), '')") { Vides = "{0} = ''" };

    /// <summary>Ce que <see cref="ModeleNeuf"/> en garde.</summary>
    public static readonly Recommandes.Table[] Tables = [MotifInscription, MotifSurveillance, Creancier, LotInscription, Inscription, Debiteur, Tarif, Societe, LotSurveillance, Surveille, Transmis];

    /// <summary>L'histoire d'une instance que RIG v2 a supprimee ne sert plus : le partenaire la garde, aucun envoi ne la relira.</summary>
    internal static TableImport Regle(Recommandes.Table t)
    {
        var regle = t.Regle();
        return t != Transmis ? regle
            : ReglesPersonnes.Regle(regle.Cible, null, regle.Origine! with { Ecartees = [new("ins.Id IS NULL", "l'histoire d'une instance que RIG v2 a supprimee : aucun envoi ne la relira")] }, [.. t.Liens.Select(l => (l, (string?)null))]);
    }
}

public sealed class ReglesInscriptionsRecues : IReglesImport
{
    /// <summary>« Surveillances » : ce que leur code de catalogue demande de surveiller, « G » toute l'entreprise, « S » une adresse.</summary>
    public const string Surveillances = "Surveillances", Privilege = "privilege";

    public string Domaine => Recommandes.Schema;

    public IEnumerable<TableImport> Tables => [.. InscriptionsDesCreanciers.Tables.Select(InscriptionsDesCreanciers.Regle), ReglesPersonnes.Regle("edi.EquivalenceCode", "EDI_IS_CATALOGUE", new OrigineV2("EDI_IS_CATALOGUE", "ISCAT_CODE_CATALOGUE",
        [
            new("", "Partenaire", Conversion.Constante(Surveillances)), new("", "Liste", Conversion.Constante(Privilege)), new("ISCAT_CODE_CATALOGUE", "CodeGreffe"), new("ISCAT_TYPE_PRIVILEGE", "CodePartenaire"),
        ]) { ColonnesEcartees = EcartsDeListe.Ecarter("ISCAT_", ("le libelle du catalogue : aucun ecran ne le lit", "TYPE_INSCRIPTION_EXPERIAN TYPE_INSCRIPTION_RIG")) })];
}
