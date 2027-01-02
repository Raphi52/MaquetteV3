namespace RigV3.Serveur.Import;

/// <summary>
/// LES ANNONCES LEGALES (lot 24 du plan-ed72ac5b, 01/01/2027) : au BODACC et dans les journaux, leurs envois, et ce que l'INPI et Infogreffe en accusent.
/// Base/migrations/EDI-027_annonces.sql ; explique : docs/reconstruction/modele-v3/echanges.md § 4.
///
/// Mesure sur RIG_DEV entier le 01/01/2027 (lecture seule) : 738 899 annonces au BODACC et 36 586 dans les journaux ; un detail au plus par annonce (569 171) ; aucun lien casse, sauf 6 annonces de
/// journaux dont l'evenement n'existe plus. Le numero d'annonce d'une parution ne distingue pas deux annonces (chaque greffe a le sien) : c'est l'identifiant chez le partenaire qui le fait.
/// </summary>
public sealed class ReglesAnnonces : IReglesImport
{
    public string Domaine => Recommandes.Schema;

    public IEnumerable<TableImport> Tables => [.. Annonces.Tables.Select(t => t.V2 == "PUBLICITE" ? SansCout(t.Regle()) : t.Regle()), Infogreffe, FamilleEtNature("CODE_EDI_BODACC_JUDICIAIRE", "CEBJU", Annonces.Bodacc),
        FamilleEtNature("CODE_EDI_JAL_JUDICIAIRE", "CEJJU", Annonces.Journal), MotifsInpi];

    /// <summary>RIG v2 ne dit le cout que d'une annonce du BODACC : celles des journaux, dans la meme table, n'en portent aucun.</summary>
    private static TableImport SansCout(TableImport t) => t with { Sommes = [.. t.Sommes, new("Cout", "SELECT CAST(0 AS decimal(19, 4))")] };

    /// <summary>Ce qu'Infogreffe a fait d'une annonce publiee : RIG v2 l'ecrivait sur l'annonce.</summary>
    private static TableImport Infogreffe => ReglesPersonnes.Regle("edi.Transmission", "BODACC", new OrigineV2("BODACC", "BDCCR_ID_BDCRC",
        [
            new("", "Partenaire", Conversion.Constante("Infogreffe")), new("BDCCR_ID_BDCRC", "IdAnnonce"), new("", "EstDerniere", new Conversion("la seule", "CAST(1 AS bit)")),
            new("BDCCR_INFOG_ETAT", "Etat", new Conversion("l'etat en toutes lettres (BODACC_INFOG_ETAT)",
                "CASE {0} WHEN '0' THEN N'SansObjet' WHEN '1' THEN N'AEnvoyer' WHEN '2' THEN N'Envoyee' WHEN '3' THEN N'Acceptee' WHEN '4' THEN N'Envoyee' WHEN '8' THEN N'EnErreur' WHEN '9' THEN N'Rejetee' END")),
            new("BDCCR_INFOG_DATE_ENVOI", "EnvoyeeLe"), new("BDCCR_INFOG_DATE_RETOUR", "AccuseeLe"), new("BDCCR_INFOG_MOTIF_REJET", "MotifRejet"),
        ]) { EstComplement = true, Filtre = "BDCCR_INFOG_ETAT IS NOT NULL" }, ("IdAnnonce", "BODACC"));

    /// <summary>Le libelle d'une famille et d'une nature de jugement dans les fichiers du BODACC, et dans ceux des journaux.</summary>
    private static TableImport FamilleEtNature(string table, string p, string partenaire) => ReglesPersonnes.Regle("edi.EquivalenceCode", table, new OrigineV2(table, $"{p}_CODE",
        [
            new("", "Partenaire", Conversion.Constante(partenaire)), new($"{p}_TYPE", "Liste", new Conversion("ce que le code dit d'un jugement", "CASE {0} WHEN 'FAMILLE_JUGEMENT' THEN N'FamilleJugement' ELSE N'NatureJugement' END")),
            new($"{p}_CODE", "CodeGreffe"), new($"{p}_LIBELLE", "CodePartenaire"),
        ]) { ColonnesEcartees = EcartsDeListe.Ecarter($"{p}_", ("code du meme jugement chez Infogreffe, qu'aucun fichier de la V3 ne porte", "CODE_INFOGREFFE")) });

    /// <summary>Le motif de l'INPI qui repond a un motif du greffe (ref.Motif.MotifInpi).</summary>
    private static TableImport MotifsInpi => ReglesPersonnes.Regle("edi.EquivalenceCode", "CODE_MOTIF_INPI", new OrigineV2("CODE_MOTIF_INPI", "CMI_ID_CMI",
        [
            new("", "Partenaire", Conversion.Constante("Inpi")), new("", "Liste", Conversion.Constante("MotifInpi")), new("CMI_ID_CMI", "CodeGreffe", Conversion.EnType("nvarchar(20)")), new("CMI_CODE_MOTIF", "CodePartenaire"),
        ])
        {
            ColonnesEcartees = EcartsDeListe.Ecarter("CMI_", ("le motif dit en francais, et s'il vaut pour une reclamation ou un refus : regle du guichet unique, la meme pour tous les greffes, ecrite avec le fichier qu'elle forme (InpiReponses.cs)",
                "DESCRIPTION UTILISABLE_SAISIE RCS_RECL RCS_REF DAS_RECL DAS_REF DCA_RECL DCA_REF")),
        });
}

/// <summary>Les cartes des annonces : l'import, et la reecriture du SQL.</summary>
public static class Annonces
{
    /// <summary>Ce que dit la colonne Support.</summary>
    public const string Bodacc = "Bodacc", Journal = "Journal";

    private static readonly Conversion Non = new("non quand RIG v2 ne le dit pas", "ISNULL({0}, 0)"), Montant = Conversion.EnType("decimal(19, 4)");

    private static (string, string)[] Sous(string prefixe, params (string V2, string V3)[] colonnes) => [.. colonnes.Select(c => (prefixe + c.V2, c.V3))];

    private static ColonneReprise[] Sur(string support) => [new("", "Support", Conversion.Constante(support))];

    private const string Anciens = "ISO SYNONYME AMITEL AGORA GAGI PARIS", Reglages = "REC_FREQEXPERT REC_AUTH REC_STOP REC_NIV EMI_FREQEXPERT EMI_AUTH EMI_STOP AIDE_LIGNE CONSIGNE CONSIGNES TEXTES_LEGAUX GENRE NOMBRE",
        Suivis = "DATE_CREATION AUTEUR_CREATION DATE_MODIF AUTEUR_MODIF DATE_DESACTIVATION DATE_DESACTIVATIO ETAT";

    private static ColonneEcartee[] DeListe(string prefixe, string existantes, params (string, string)[] autres)
    {
        string Presentes(string famille) => string.Join(' ', famille.Split(' ').Intersect(existantes.Split(' ')));
        return EcartsDeListe.Ecarter(prefixe, [(EcartsDeListe.AncienCode, Presentes(Anciens)), (EcartsDeListe.AideSaisie, Presentes(Reglages)), (EcartsDeListe.Suivi, Presentes(Suivis)), .. autres]);
    }

    public static readonly Recommandes.Table
        JournalHabilite = new("JOURNAL_ANNONCES", "JournalAnnonces", "R_JOURNALANN_VALEUR", Sous("R_JOURNALANN_",
            [("VALEUR", "Code"), ("LIBELLE_ECRAN", "Libelle"), ("SIMPLIFIE_EDIT", "LibelleEdition"), ("DEVELOPPE_EDIT", "LibelleDeveloppe"), ("UTILISABLE_SAISIE", "EstActif")]))
        {
            EstListe = true, Ecartees = DeListe("R_JOURNALANN_", "ISO SYNONYME AMITEL AGORA GAGI PARIS DATE_CREATION AUTEUR_CREATION DATE_MODIF AUTEUR_MODIF ETAT", (EcartsDeListe.FormeEdition, "EXHAUSTIF_EDIT")),
            HorsListe = new([new("INSCRIT_PM", "INSPM_JOURNAL_ANNONCES", "INSPM_JOURNAL_ANNONCES <> ''"), new("MUTATION_FONDS", "MTFND_JOURNAL_ANNONCES", "MTFND_JOURNAL_ANNONCES <> ''"),
                new("LOI_1956", "LOI56_JOURNAL_ANNONCES", "LOI56_JOURNAL_ANNONCES <> ''"), new("ETABLISSEMENT", "ETBLS_JOURNAL_ANNONCES", "ETBLS_JOURNAL_ANNONCES <> ''")]),
        },

        Categorie = new("BODACC_CATEGORIE", "CategorieAnnonce", "R_BODACCCATE_VALEUR", Sous("R_BODACCCATE_",
            [("VALEUR", "Code"), ("LIBELLE_ECRAN", "Libelle"), ("EXHAUSTIF_EDIT", "LibelleDeveloppe"), ("TYPE_CATEGORIE", "TypeCategorie"), ("UTILISABLE_SAISIE", "EstActif")]))
        {
            EstListe = true, HorsListe = new([new("BODACC_RCS_XML", "BDCRCX_BODACC_CATEGORIE", "BDCRCX_BODACC_CATEGORIE <> ''")]),
            Ecartees = DeListe("R_BODACCCATE_", "SYNONYME", ("le libelle d'ecran, mot pour mot", "DEVELOPPE_EDIT"), ("controle de saisie de RIG v2, qu'aucun ecran de la V3 ne lit", "COMPATIBLE_PM COMPATIBLE_PP"),
                ("la nature et la famille chez Infogreffe : aucun fichier de la V3 ne les porte", "INFOG_NATURE INFOG_FAMILLE")),
        },

        MotifRejet = new("MOTIF_REJET_BODACC", "MotifRejetAnnonce", "R_MOTIFREJET_VALEUR", Sous("R_MOTIFREJET_",
            [("VALEUR", "Code"), ("LIBELLE_ECRAN", "Libelle"), ("SIMPLIFIE_EDIT", "LibelleEdition"), ("DEVELOPPE_EDIT", "LibelleDeveloppe"), ("UTILISABLE_SAISIE", "EstActif")]))
            { EstListe = true, Ecartees = DeListe("R_MOTIFREJET_", "ISO SYNONYME GENRE NOMBRE DATE_CREATION AUTEUR_CREATION ETAT", (EcartsDeListe.FormeEdition, "EXHAUSTIF_EDIT")) },

        Zone = new("SYNONYME_BODACC", "ZoneRectifiee", "R_SYNONYMEBO_VALEUR", Sous("R_SYNONYMEBO_",
            [("VALEUR", "Code"), ("LIBELLE_ECRAN", "Libelle"), ("DEVELOPPE_EDIT", "LibelleDeveloppe"), ("NUM_ORDRE", "Ordre"), ("UTILISABLE_SAISIE", "EstActif")]))
        {
            EstListe = true, HorsListe = new([new("BODACC_MODIF", "BDCCM_SYNONYME_BODACC", "BDCCM_SYNONYME_BODACC <> ''")]),
            Ecartees = DeListe("R_SYNONYMEBO_", "ISO SYNONYME GENRE NOMBRE DATE_CREATION AUTEUR_CREATION ETAT", ("reglage de l'ecran de rectificatif d'avant le XML", "PUBLIABLE")),
        },

        TypeBodacc = new("TYPE_BODACC", "TypeAnnonce", "R_TYPEBODACC_VALEUR", Sous("R_TYPEBODACC_",
        [
            ("VALEUR", "Code"), ("LIBELLE_ECRAN", "Libelle"), ("SIMPLIFIE_EDIT", "LibelleEdition"), ("DEVELOPPE_EDIT", "LibelleDeveloppe"), ("UTILISABLE_SAISIE", "EstActif"), ("ISO", "CodeIso"), ("TYPE_PARUTION", "TypeParution"),
            ("NUMERO_BODACC", "NumeroBodacc"), ("RUBRIQUE", "Rubrique"), ("TARIF_EN_COURS", "CodeTarif"), ("TARIF_PRECEDENTE", "CodeTarifPrecedent"), ("DOMAINE", "Domaine"), ("FAMILLE_JUGEMENT", "FamilleJugement"),
            ("NATURE_JUGEMENT", "NatureJugement"), ("TEXTE_JUGEMENT", "TexteJugement"), ("COMPATIBLE_PP", "EstPourPersonnePhysique"), ("COMPATIBLE_PM", "EstPourPersonneMorale"), ("BORDEREAU", "TypeBordereau"),
        ]))
        {
            EstUneSource = true, Filtre = "f.Support = N'Bodacc'", Complements = Sur(Bodacc), Conversions = new() { ["R_TYPEBODACC_COMPATIBLE_PP"] = Non, ["R_TYPEBODACC_COMPATIBLE_PM"] = Non },
            Ecartees = DeListe("R_TYPEBODACC_", "SYNONYME DATE_CREATION AUTEUR_CREATION DATE_MODIF AUTEUR_MODIF ETAT", ("reste d'un ancien generateur de texte, ou article de tarif d'avant 2008", "ARTICLE ARTICLE_TARIF GENERATEUR"),
                (EcartsDeListe.FormeEdition, "ABREGE_EDIT EXHAUSTIF_EDIT")),
        },

        TypeJournal = new("TYPE_JAL", "TypeAnnonce", "R_TYPEJAL_VALEUR", Sous("R_TYPEJAL_",
        [
            ("VALEUR", "Code"), ("LIBELLE_ECRAN", "Libelle"), ("UTILISABLE_SAISIE", "EstActif"), ("TARIF_EN_COURS", "CodeTarif"), ("DOMAINE", "Domaine"), ("FAMILLE_JUGEMENT", "FamilleJugement"), ("NATURE_JUGEMENT", "NatureJugement"),
            ("TEXTE_JUGEMENT", "TexteJugement"),
        ])) { EstUneSource = true, Filtre = "f.Support = N'Journal'", Complements = Sur(Journal), Ecartees = DeListe("R_TYPEJAL_", "ISO SYNONYME DATE_CREATION AUTEUR_CREATION ETAT") },

        BordereauBodacc = new("BORDEREAU", "Bordereau", "BRDRC_ID_BRDRC", Sous("BRDRC_",
        [
            ("ID_BRDRC", "Id"), ("ID_DMND", "IdDemande"), ("NUMERO_BORDEREAU", "Numero"), ("TYPE_BODACC", "TypeBordereau"), ("NOMBRE", "NombreAnnonces"), ("MODE_SELECTION", "ModeSelection"), ("MINIMUM", "BorneDebut"), ("MAXIMUM", "BorneFin"),
            ("DATE_TRANSMISSION", "TransmisLe"), ("ETAT", "Etat"), ("DONNEE_A_TRANSMETTRE", "DonneesTexte"), ("DATE_CREATION", "CreeLe"), ("DONNEES_XML", "DonneesXml"), ("DATE_CREA_XML", "XmlCreeLe"), ("ETAT_XML", "EtatXml"),
            ("ID_TRANSMISSION_XML", "IdFluxSortant"),
        ]))
        {
            EstUneSource = true, Filtre = "f.Support = N'Bodacc'", Complements = Sur(Bodacc), Liens = ["IdDemande"],
            Conversions = new() { ["BRDRC_DATE_TRANSMISSION"] = new("date ecrite en texte", "TRY_CONVERT(datetime2(3), NULLIF({0}, ''), 103)") { Vides = "{0} = ''" } },
            Ecartees = EcartsDeListe.Ecarter("BRDRC_", ("numero d'un envoi du programme TRANSBOD, arrete avec le passage au XML", "TRANSBOD ID_TRANSMISSION")),
        },

        BordereauJournal = new("BORDEREAU_JAL", "Bordereau", "BRDRJ_ID_BRDRJ", Sous("BRDRJ_",
        [
            ("NUM_BORDEREAU", "Numero"), ("NB_ANNONCES", "NombreAnnonces"), ("DATE_MIN", "BorneDebut"), ("DATE_MAX", "BorneFin"), ("DATE_CREATION", "CreeLe"), ("ETAT", "Etat"), ("DONNEES_XML", "DonneesXml"), ("DATE_CREA_XML", "XmlCreeLe"),
            ("ETAT_XML", "EtatXml"), ("DESTINATAIRE", "Destinataire"), ("DATE_GENERATION", "TransmisLe"),
        ]))
        {
            EstUneSource = true, Filtre = "f.Support = N'Journal'", Complements = Sur(Journal),
            Conversions = new() { ["BRDRJ_DATE_MIN"] = new("le jour, comme la borne d'un bordereau du BODACC", "CONVERT(nvarchar(24), {0}, 103)"), ["BRDRJ_DATE_MAX"] = new("le jour, comme la borne d'un bordereau du BODACC", "CONVERT(nvarchar(24), {0}, 103)") },
        },

        AuBodacc = new("BODACC", "Annonce", "BDCCR_ID_BDCRC", Sous("BDCCR_",
        [
            ("ID_BDCRC", "Id"), ("ID_BRDRC", "IdBordereau"), ("BODACC_PREALABLE", "EstAvisPrealable"), ("TYPE_BODACC", "TypeAnnonce"), ("TEXTE_BODACC", "Texte"), ("DATE_ENVOI", "EnvoyeeLe"), ("NUM_BORDEREAU", "NumeroBordereau"),
            ("DATE_PUBLICITE", "DatePublication"), ("COUT_BODACC", "Cout"), ("MONNAIE", "Monnaie"), ("TARIF_BO_APPLIQUE", "CodeTarif"), ("BODACC_ELECTRONIQUE", "BlocElectronique"), ("ETAT_BODACC", "Etat"), ("ETAT_ELECT", "EstElectronique"),
            ("DATE_ENVOI_TE", "TeletransmiseLe"), ("NUM_PARUTION", "NumeroParution"), ("NUM_FACTURE", "NumeroFacture"), ("BODACC_PAPIER", "BlocPapier"), ("ID_EVNPR", "IdEvenement"), ("NUMERO_SOURCE", "GuidDocument"),
            ("MOTIF_REJET_BODACC_1", "MotifRejet1"), ("MOTIF_REJET_BODACC_2", "MotifRejet2"), ("COMMENTAIRE", "Commentaire"), ("TEXTE_OBSERVATION", "Observation"), ("NUM_AP", "NumeroAvisPrealable"), ("AP_SUR_NI", "EstAvisSurNonInscrit"),
            ("FLUX_XML", "FluxXml"), ("DATE_CREA_XML", "XmlCreeLe"), ("ETAT_XML", "EtatXml"), ("NUMERO_ANNONCE", "NumeroAnnonce"), ("IDENTIFIANT_CLIENT", "IdentifiantClient"), ("TYPE_ANNONCE", "NatureAnnonce"),
            ("ID_PREC_BOD", "IdAnnoncePrecedente"), ("CODE_EP_SUPPR", "CodeEvenementSuppression"), ("DATE_EP_SUPPR", "DateEvenementSuppression"), ("DATE_FACTURE", "DateFacture"), ("MONTANT_FACTURE", "MontantFacture"),
            ("DEVISE_FACTURE", "DeviseFacture"), ("IDENTIFIANT_REEMISSION", "IdentifiantReemission"), ("TYPE_BODACC_2", "SecondType"), ("CONTROLE_QUALITE", "ControleQualite"), ("DATE_LIBRE", "DateLibre"), ("TEXTE_LIBRE", "TexteLibre"),
            ("CONTROLE_QUALITE_VERIFIE", "EstControleVerifie"), ("ID_BDCRC_AP", "IdAvisPrealable"), ("URL_ANNONCE", "Url"),
        ]))
        {
            EstUneSource = true, Filtre = "f.Support = N'Bodacc'", Complements = Sur(Bodacc), Liens = ["IdBordereau", "IdEvenement", "IdAnnoncePrecedente", "IdAvisPrealable"], Sommes = ["Cout", "MontantFacture"],
            Visees = new() { ["IdBordereau"] = "BORDEREAU", ["IdAnnoncePrecedente"] = "BODACC", ["IdAvisPrealable"] = "BODACC" },
            Conversions = new()
            {
                ["BDCCR_COUT_BODACC"] = Montant, ["BDCCR_MONTANT_FACTURE"] = Montant, ["BDCCR_BODACC_PREALABLE"] = Non, ["BDCCR_ETAT_ELECT"] = Non, ["BDCCR_AP_SUR_NI"] = Non, ["BDCCR_CONTROLE_QUALITE_VERIFIE"] = Non,
                ["BDCCR_TYPE_BODACC"] = Conversion.VideEnNull, ["BDCCR_TYPE_ANNONCE"] = Conversion.VideEnNull,
                ["BDCCR_DATE_FACTURE"] = Conversion.JourSeul, ["BDCCR_DATE_LIBRE"] = Conversion.JourSeul, ["BDCCR_DATE_EP_SUPPR"] = Conversion.JourSeul,
            },
            Ecartees = EcartsDeListe.Ecarter("BDCCR_", ("ce qu'Infogreffe a fait de l'annonce : edi.Transmission", "INFOG_ETAT INFOG_DATE_ENVOI INFOG_DATE_RETOUR INFOG_MOTIF_REJET"),
                ("numero d'un bureau de poste, sur une seule annonce", "NUM_OSP")),
        },

        AuJournal = new("PUBLICITE", "Annonce", "PBLCT_ID_PBLCT", Sous("PBLCT_",
        [
            ("ID_EVNPR", "IdEvenement"), ("NUM_ORDRE", "NumeroOrdre"), ("DESTINATAIRE", "Journal"), ("DATE_ENVOI", "EnvoyeeLe"), ("DATE_REALISATION", "DatePublication"), ("ETAT_PUBLICITE", "Etat"), ("JOURNAL_ANNONCES", "JournalSaisi"),
            ("PUBLICITE_EXTERIEURE", "EstExterieure"), ("GREFFE_EXTERIEUR", "EstGreffeExterieur"), ("CODE_GREFFE", "CodeGreffe"), ("NUMERO_SOURCE", "GuidDocument"), ("DATE_ENVOI_ELECTRONIQUE", "TeletransmiseLe"),
            ("DOC_ENVOI_ELECTRONIQUE", "DocumentEnvoi"), ("ID_BRDRJ", "IdBordereau"), ("NUM_BORDEREAU", "NumeroBordereau"), ("TYPE_JAL", "TypeAnnonce"), ("TYPE_ANNONCE", "NatureAnnonce"), ("IDENTIFIANT_CLIENT", "IdentifiantClient"),
            ("TEXTE_JAL", "Texte"), ("FLUX_XML", "FluxXml"), ("DATE_CREA_XML", "XmlCreeLe"), ("ETAT_XML", "EtatXml"), ("NUM_PARUTION", "NumeroParution"), ("NUM_FACTURE", "NumeroFacture"), ("DATE_FACTURE", "DateFacture"),
            ("MONTANT_FACTURE", "MontantFacture"), ("DEVISE_FACTURE", "DeviseFacture"), ("ID_PREC_JAL", "IdAnnoncePrecedente"), ("CODE_EP_SUPPR", "CodeEvenementSuppression"), ("DATE_EP_SUPPR", "DateEvenementSuppression"),
            ("DATE_LIBRE", "DateLibre"), ("TEXTE_LIBRE", "TexteLibre"),
        ]))
        {
            EstUneSource = true, Filtre = "f.Support = N'Journal'", Complements = Sur(Journal), Liens = ["IdBordereau", "IdEvenement", "IdAnnoncePrecedente"], Sommes = ["MontantFacture"], Visees = new() { ["IdBordereau"] = "BORDEREAU_JAL", ["IdAnnoncePrecedente"] = "PUBLICITE" },
            Jointure = "LEFT JOIN (SELECT evx.EVNPR_ID_EVNPR AS Id FROM dbo.EVENEMENT_PROCEDURE AS evx) AS evt ON evt.Id = PBLCT_ID_EVNPR",
            Conversions = new()
            {
                ["PBLCT_ID_EVNPR"] = Clients.SiConnu("evt", "l'evenement, si RIG v2 l'a encore"), ["PBLCT_MONTANT_FACTURE"] = Montant, ["PBLCT_PUBLICITE_EXTERIEURE"] = Non, ["PBLCT_GREFFE_EXTERIEUR"] = Non,
                ["PBLCT_TYPE_JAL"] = Conversion.VideEnNull, ["PBLCT_TYPE_ANNONCE"] = Conversion.VideEnNull,
                ["PBLCT_DATE_FACTURE"] = Conversion.JourSeul, ["PBLCT_DATE_LIBRE"] = Conversion.JourSeul, ["PBLCT_DATE_EP_SUPPR"] = Conversion.JourSeul,
            },
            Ecartees = EcartsDeListe.Ecarter("PBLCT_", ("JAL partout : le support de l'annonce le dit", "TYPE_PUBLICITE")),
        },

        Contenu = new("BODACC_RCS_XML", "AnnonceContenu", "BDCRCX_ID_BDCRCX", Sous("BDCRCX_",
        [
            ("ID_BDCRCX", "Id"), ("ID_BDCRC", "IdAnnonce"), ("STATUT_RCS", "StatutRcs"), ("DENOMINATION_USAGE", "Denomination"), ("FORME_JURIDIQUE_UTI", "FormeJuridique"), ("MONTANT", "MontantCapital"), ("MONNAIE", "Monnaie"),
            ("VARIABLE", "EstCapitalVariable"), ("NOM_COMMERCIAL", "NomCommercial"), ("SIGLE", "Sigle"), ("ACTIVITE_DECLAREE", "Activite"), ("ID_ADRBS_SP", "IdAdresseSiege"), ("ID_ADRBS_EP", "IdAdresseEtablissement"),
            ("ID_ADRBS_EC", "IdAdresseCedant"), ("TYPE_ADRESSE", "TypeAdresse"), ("PATRONYME", "NomPatronymique"), ("PRENOMS_ETAT_CIVIL", "Prenoms"), ("NOM_USAGE", "NomUsage"), ("PSEUDONYME", "Pseudonyme"), ("DESCRIPTIF", "Descriptif"),
            ("DATE_EFFET", "DateEffet"), ("DATE_DEBUT_ACTIVITE", "DateDebutActivite"), ("RADIATION", "EstRadiation"), ("DATE_CESSATION_ACTIVITE", "DateCessationActivite"), ("JOURNAL_TITRE", "TitreJournal"), ("JOURNAL_DATE", "DateJournal"),
            ("ORIGINE_FONDS", "OrigineFonds"), ("OPPOSITIONS", "Oppositions"), ("DECLARATION_CREANCES", "DeclarationCreances"), ("TYPE_FORMALITE", "TypeFormalite"), ("BODACC_CATEGORIE", "CategorieAnnonce"), ("DATE_CLOTURE", "DateCloture"),
            ("CODE_GREFFE", "CodeGreffe"),
        ]))
        {
            Liens = ["IdAnnonce", "IdAdresseSiege", "IdAdresseEtablissement", "IdAdresseCedant", "CategorieAnnonce"], Sommes = ["MontantCapital"],
            Visees = new() { ["IdAnnonce"] = "BODACC", ["IdAdresseSiege"] = "ADRESSE_BASE", ["IdAdresseEtablissement"] = "ADRESSE_BASE", ["IdAdresseCedant"] = "ADRESSE_BASE" },
            Conversions = new()
            {
                ["BDCRCX_VARIABLE"] = Non, ["BDCRCX_RADIATION"] = Non, ["BDCRCX_BODACC_CATEGORIE"] = Conversion.VideEnNull, ["BDCRCX_DATE_EFFET"] = Conversion.JourSeul, ["BDCRCX_DATE_DEBUT_ACTIVITE"] = Conversion.JourSeul,
                ["BDCRCX_DATE_CESSATION_ACTIVITE"] = Conversion.JourSeul, ["BDCRCX_DATE_CLOTURE"] = Conversion.JourSeul, ["BDCRCX_JOURNAL_DATE"] = Conversion.JourSeul,
            },
            Ecartees = EcartsDeListe.Ecarter("BDCRCX_", ("la sous-adresse : elle est dans l'adresse (rcs.Adresse)", "SUITE_ADRESSE_SP_X BOITE_POSTALE_SP_X CEDEX_SP_X DIVISION_TERRIT_SP_X SUITE_ADRESSE_EP_X BOITE_POSTALE_EP_X CEDEX_EP_X " +
                "DIVISION_TERRIT_EP_X SUITE_ADRESSE_EC_X BOITE_POSTALE_EC_X CEDEX_EC_X DIVISION_TERRIT_EC_X")),
        },

        Personne = new("BODACC_RCS_XML_DET", "AnnoncePersonne", "BDCRCXD_ID_BDCRCXD", Sous("BDCRCXD_",
        [
            ("ID_BDCRCXD", "Id"), ("ID_BDCRCX", "IdAnnonceContenu"), ("TYPE_DETAIL", "Role"), ("ADMINISTRATION", "Administration"), ("SIREN", "Siren"), ("CODE_GREFFE", "CodeGreffe"), ("NON_INSCRIT", "EstNonInscrite"),
            ("DENOMINATION_USAGE", "Denomination"), ("PATRONYME", "NomPatronymique"), ("PRENOMS", "Prenoms"), ("NOM_USAGE", "NomUsage"), ("PM", "EstPersonneMorale"), ("STATUT_RCS", "StatutRcs"), ("NUM_GESTION", "NumeroGestion"),
        ])) { Liens = ["IdAnnonceContenu"], Conversions = new() { ["BDCRCXD_NON_INSCRIT"] = Non, ["BDCRCXD_PM"] = Non } },

        Rectificatif = new("BODACC_MODIF", "RectificatifAnnonce", "BDCCM_ID_BDCCM", Sous("BDCCM_",
        [
            ("ID_BDCCM", "Id"), ("ID_BDCRC", "IdAnnonce"), ("NUMERO_ORDRE", "Ordre"), ("SYNONYME_BODACC", "ZoneRectifiee"), ("RATTACHE_A", "RattacheA"), ("SYNONYME_PUBLIE", "ZonePubliee"), ("BLOC_ELECTRONIQUE", "BlocElectronique"),
            ("BLOC_PAPIER", "BlocPapier"),
        ])) { Liens = ["IdAnnonce", "ZoneRectifiee"], Visees = new() { ["IdAnnonce"] = "BODACC" }, Conversions = new() { ["BDCCM_SYNONYME_BODACC"] = Conversion.VideEnNull } },

        Paiement = new("BODACC_PAIEMENT", "PaiementAnnonce", "BODPA_ID_BODPA", Sous("BODPA_",
            [("ID_BODPA", "Id"), ("NUM_FACTURE", "NumeroFactureBodacc"), ("DATE_PAIEMENT", "PayeLe"), ("NUM_TITRE", "NumeroTitre"), ("MONTANT", "Montant"), ("NUMERO_PIECE", "NumeroPiece")])) { Sommes = ["Montant"] },

        EnvoiInpi = new("INPI_TRANS_DEPOT_IMR", "Transmission", "ITDI_ID_ITDI", Sous("ITDI_",
        [
            ("ID_ITDI", "Id"), ("ID_ACDPS", "IdActeDepose"), ("ID_INSRC", "IdInscriptionRegistre"), ("IS_LAST", "EstDerniere"), ("DATE_ENVOI", "EnvoyeeLe"), ("DATE_AR", "AccuseeLe"), ("DATE_CT", "ControleeLe"), ("MOTIF_REJET", "MotifRejet"),
            ("INPI_DATE_ENVOI", "RemiseLe"), ("INPI_DATE_RECU", "RecueLe"), ("INPI_DATE_INTGR", "AccepteeLe"), ("INPI_DATE_REJET", "RejeteeLe"),
        ]))
        {
            EstUneSource = true, Filtre = "f.Partenaire = N'Inpi'", Liens = ["IdActeDepose", "IdInscriptionRegistre"],
            Jointure = "LEFT JOIN (SELECT adx.ACTDP_ID_ACDPS AS Id FROM dbo.ACTE_DEPOSE AS adx) AS acd ON acd.Id = ITDI_ID_ACDPS LEFT JOIN (SELECT inx.INSRC_ID_INSRC AS Id FROM dbo.INSCRIPTION_RCS AS inx) AS ins ON ins.Id = ITDI_ID_INSRC",
            Conversions = new()
            {
                ["ITDI_MOTIF_REJET"] = Conversion.VideEnNull, ["ITDI_IS_LAST"] = Non,
                ["ITDI_ID_ACDPS"] = Clients.SiConnu("acd", "l'acte, si RIG v2 l'a encore : aucune cle ne l'y tenait"), ["ITDI_ID_INSRC"] = Clients.SiConnu("ins", "l'inscription, si RIG v2 l'a encore : aucune cle ne l'y tenait"),
            },
            Complements = [new("", "Partenaire", Conversion.Constante("Inpi")), new("", "Etat", new Conversion("la derniere etape que ses dates disent",
                "CASE WHEN ITDI_INPI_DATE_REJET IS NOT NULL OR ITDI_MOTIF_REJET <> '' THEN N'Rejetee' WHEN ITDI_INPI_DATE_INTGR IS NOT NULL THEN N'Acceptee' ELSE N'Envoyee' END"))],
        };

    /// <summary>Ce que <see cref="ModeleNeuf"/> en garde.</summary>
    public static readonly Recommandes.Table[] Tables = [JournalHabilite, Categorie, MotifRejet, Zone, TypeBodacc, TypeJournal, BordereauBodacc, BordereauJournal, AuBodacc, AuJournal, Contenu, Personne, Rectificatif, Paiement, EnvoiInpi];
}
