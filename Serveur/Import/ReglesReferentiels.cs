namespace RigV3.Serveur.Import;

/// <summary>
/// LE DOMAINE DES REFERENTIELS AU MODELE CIBLE (lot 4 du plan-ed72ac5b, domaine pilote ; refondu au lot 16, 22/12/2026) : d'ou vient chaque table du schema
/// ref (Base/migrations/REF-002_modele-cible.sql) pour le moteur de l'import (MoteurImport.cs). Les numeros et les titres : modele-cible.md §§ 2.3 et 4.18.
///
/// UNE LISTE DE CODES (EstListe) : Code, Libelle, LibelleAbrege, LibelleEdition, LibelleDeveloppe, Ordre, EstActif, et les seules colonnes de plus que
/// la V3 lit. UNE AUTRE TABLE : ses colonnes lues, l'identifiant V2 pour Id. Chaque colonne V2 non reprise a sa raison (Ecartees) : une famille de
/// colonnes que toutes les listes ont (<see cref="EcartsDeListe"/>), ou une raison propre a la table. Les liens du domaine gardent le CODE
/// (Greffe.TypeGreffe) : la cle etrangere vise le code de la liste ; un code absent de sa liste V2 s'y ajoute (HorsListe).
/// Commune.CodeGreffe n'a pas de cle etrangere : une commune (40007) vise un greffe 7862 qui n'existe pas, et l'ajouter a ref.Greffe le ferait apparaitre
/// dans les listes de greffes. Aucun montant (decimal(19,4)) ni numero legal ici.
///
/// N'ont pas de carte, parce que le modele cible ne les importe pas (§ 6) : ETAT_INFO, INSEE_TRANCHE_EFFECTIF, LOCALISATION, PARAM_REFERENCE, PARTENAIRE,
/// TYPE_COMPLEMENT_VOIE, TYPE_LIAISON_2EMEADR, TYPE_MOT ; TITRE_SIEGEANT (un CHECK de pcol.Siege). PARAMETRE_UTILISATEUR rejoint
/// soc.Preference, que Serveur/Socle/Preferences/ReprisePreferences.cs remplit deja.
/// </summary>
public sealed class ReglesReferentiels : IReglesImport
{
    public string Domaine => Referentiels.Schema;

    public IEnumerable<TableImport> Tables => Referentiels.Tables.Select(t => t.Regle());
}

/// <summary>Les tables du domaine des referentiels : leur origine V2 et leurs colonnes (V2 -> V3).</summary>
public static class Referentiels
{
    public const string Schema = "ref";

    /// <summary>Une table du domaine des referentiels (sa carte : <see cref="CarteTable"/>).</summary>
    public sealed record Table(string V2, string V3, string CleV2, (string V2, string V3)[] Colonnes) : CarteTable(V2, V3, CleV2, Colonnes)
    {
        public override string Schema => Referentiels.Schema;
    }

    /// <summary>La table neuve d'une table V2 du domaine (casse ignoree) ; null si la table V2 n'en est pas.</summary>
    public static Table? DeV2(string tableV2) => Tables.FirstOrDefault(t => string.Equals(t.V2, tableV2, StringComparison.OrdinalIgnoreCase));

    /// <summary>La table du domaine d'un nom V3 sans schema (« Civilite ») ; null si elle n'en est pas.</summary>
    public static Table? DeV3(string tableV3) => Tables.FirstOrDefault(t => string.Equals(t.V3, tableV3, StringComparison.OrdinalIgnoreCase));

    public static readonly Table[] Tables =
    [
        new("CHAMBRE_METIER", "ChambreMetier", "R_CHAMBREMET_VALEUR",
        [
            ("R_CHAMBREMET_VALEUR", "Code"), ("R_CHAMBREMET_LIBELLE_ECRAN", "Libelle"), ("R_CHAMBREMET_ABREGE_EDIT", "LibelleAbrege"), ("R_CHAMBREMET_SIMPLIFIE_EDIT", "LibelleEdition"),
            ("R_CHAMBREMET_DEVELOPPE_EDIT", "LibelleDeveloppe"), ("R_CHAMBREMET_UTILISABLE_SAISIE", "EstActif"),
        ])
        {
            EstListe = true,
            Ecartees = EcartsDeListe.Ecarter("R_CHAMBREMET_",
                (EcartsDeListe.Suivi, "DATE_CREATION AUTEUR_CREATION DATE_MODIF AUTEUR_MODIF DATE_DESACTIVATION ETAT"),
                (EcartsDeListe.FormeEdition, "EXHAUSTIF_EDIT"),
                (EcartsDeListe.AncienCode, "ISO SYNONYME"), (EcartsDeListe.AideSaisie, "AIDE_LIGNE CONSIGNES"), (EcartsDeListe.Partenaire, "VALEUR_NFEAI_EMIS VALEUR_NFEAI_RECEP"),
                ("l'adresse d'une chambre, qu'aucun ecran de la V3 ne lit", "NUM_VOIE COMPLEMENT_NO TYPE_VOIE NOM_VOIE CODE_POSTAL LOCALITE_POSTALE PAYS SUITE_ADRESSE BOITE_POSTALE CEDEX")),
        },
        new("CIVILITE", "Civilite", "R_CIVILITE_VALEUR",
        [
            ("R_CIVILITE_VALEUR", "Code"), ("R_CIVILITE_LIBELLE_ECRAN", "Libelle"), ("R_CIVILITE_ABREGE_EDIT", "LibelleAbrege"),
            ("R_CIVILITE_SIMPLIFIE_EDIT", "LibelleEdition"), ("R_CIVILITE_DEVELOPPE_EDIT", "LibelleDeveloppe"), ("R_CIVILITE_UTILISABLE_SAISIE", "EstActif"),
            ("R_CIVILITE_TOUJOURS_PP", "EstToujoursPersonnePhysique"), ("R_CIVILITE_TOUJOURS_PM", "EstToujoursPersonneMorale"),
            ("R_CIVILITE_SEXE_MASCULIN", "EstSexeMasculin"), ("R_CIVILITE_SEXE_FEMININ", "EstSexeFeminin"), ("R_CIVILITE_POLITESSE_SIMPLE", "PolitesseSimple"),
            ("R_CIVILITE_INFOGREFFE", "CodeInfogreffe")
        ])
        {
            EstListe = true,
            HorsListe = new([new("GREFFIER_ASSERMENTE", "GRASS_CIVILITE"), new("ENTREPRISE", "ENTRP_CIVILITE"), new("INSCRIT_PP", "INSPP_CIVILITE"), new("NON_INSCRIT", "NINSC_CIVILITE"),
                new("DIRIGEANT_PP", "DRGPP_CIVILITE"), new("REPRESENTANT_PM", "RPPM_CIVILITE"), new("SITUATION_MATRIMO", "MTRMN_CIVILITE"), .. Etablissements.Civilites, .. Casiers.Civilites, .. Suretes.Civilites, .. Organes.Civilites, new("CLIENT", "CLIEN_CIVILITE", "CLIEN_CIVILITE <> ''"), .. PartiesInstance.Civilites, .. Preventions.Civilites]),
            Ecartees = EcartsDeListe.Ecarter("R_CIVILITE_",
                (EcartsDeListe.AncienCode, "ISO SYNONYME AMITEL AGORA GAGI PARIS NIGD DEDAL"),
                (EcartsDeListe.Suivi, "DATE_CREATION AUTEUR_CREATION DATE_MODIF AUTEUR_MODIF DATE_DESACTIVATION ETAT"),
                (EcartsDeListe.AideSaisie, "REC_FREQEXPERT REC_AUTH REC_STOP REC_NIV EMI_FREQEXPERT EMI_AUTH EMI_STOP AIDE_LIGNE CONSIGNES ORIENTATION"),
                ("code recu dans une liasse du CFE : seul l'outil qui tient les listes de RIG v2 le lit", "VALEUR_NFEAI_RECEP"),
                (EcartsDeListe.FormeEdition, "TITRE_CIVILITE EXHAUSTIF_EDIT POLITESSE_EVOLUEE GENRE NOMBRE POLITESSE_DISTINGUEE")),
        },
        new("TYPE_GREFFE", "TypeGreffe", "R_TYPEGREFFE_VALEUR",
        [
            ("R_TYPEGREFFE_VALEUR", "Code"), ("R_TYPEGREFFE_LIBELLE_ECRAN", "Libelle"), ("R_TYPEGREFFE_DEVELOPPE_EDIT", "LibelleDeveloppe"),
            ("R_TYPEGREFFE_UTILISABLE_SAISIE", "EstActif"), ("R_TYPEGREFFE_NOM_GREFFE_MIN", "NomGreffeMinuscule"),
            ("R_TYPEGREFFE_NOM_GREFFE_MAJ", "NomGreffeMajuscule"), ("R_TYPEGREFFE_NOM_TRIBUNAL_MIN", "NomTribunalMinuscule"),
            ("R_TYPEGREFFE_NOM_TRIBUNAL_MAJ", "NomTribunalMajuscule"), ("R_TYPEGREFFE_TYPE_TRIBUNAL_BODACC", "TypeTribunalBodacc")
        ])
        {
            EstListe = true,
            HorsListe = new([new("CODE_GREFFE", "R_CODEGREFFE_TYPE_GREFFE")]),
            Ecartees = EcartsDeListe.Ecarter("R_TYPEGREFFE_",
                (EcartsDeListe.AncienCode, "SYNONYME"),
                (EcartsDeListe.Partenaire, "TYPE_TRIBUNAL_JAL")),
        },
        new("TYPE_VOIE", "TypeVoie", "R_TYPEVOIE_VALEUR",
        [
            ("R_TYPEVOIE_VALEUR", "Code"), ("R_TYPEVOIE_LIBELLE_ECRAN", "Libelle"), ("R_TYPEVOIE_ABREGE_EDIT", "LibelleAbrege"),
            ("R_TYPEVOIE_SIMPLIFIE_EDIT", "LibelleEdition"), ("R_TYPEVOIE_DEVELOPPE_EDIT", "LibelleDeveloppe"), ("R_TYPEVOIE_UTILISABLE_SAISIE", "EstActif"),
            ("R_TYPEVOIE_INFOGREFFE", "CodeInfogreffe"), ("R_TYPEVOIE_VALEUR_NFEAI_RECEP", "CodeNfeaiReception")
        ])
        {
            EstListe = true,
            HorsListe = new([new("CODE_GREFFE", "R_CODEGREFFE_TYPE_VOIE"), new("JURIDICTION_EXTERIEURE", "R_JURIDICTIO_TYPE_VOIE"), new("ADRESSE_BASE", "ADRBS_TYPE_VOIE")]),
            Ecartees = EcartsDeListe.Ecarter("R_TYPEVOIE_",
                (EcartsDeListe.AncienCode, "ISO SYNONYME AMITEL AGORA GAGI PARIS INS_M_INS_S"),
                (EcartsDeListe.Suivi, "DATE_CREATION AUTEUR_CREATION DATE_MODIF AUTEUR_MODIF DATE_DESACTIVATION ETAT"),
                (EcartsDeListe.AideSaisie, "REC_FREQEXPERT REC_AUTH REC_STOP REC_NIV EMI_FREQEXPERT EMI_AUTH EMI_STOP AIDE_LIGNE CONSIGNES ORIENTATION"),
                (EcartsDeListe.FormeEdition, "GENRE NOMBRE")),
        },
        new("PAYS", "Pays", "R_PAYS_VALEUR",
        [
            ("R_PAYS_VALEUR", "Code"), ("R_PAYS_LIBELLE_ECRAN", "Libelle"), ("R_PAYS_SIMPLIFIE_EDIT", "LibelleEdition"),
            ("R_PAYS_DEVELOPPE_EDIT", "LibelleDeveloppe"), ("R_PAYS_UTILISABLE_SAISIE", "EstActif"), ("R_PAYS_CODE_PAYS_2C", "CodeDeuxLettres"),
            ("R_PAYS_CEE", "EstCee"), ("R_PAYS_MAJUSCULE_SANS_ACCENT", "MajusculeSansAccent"), ("R_PAYS_VALEUR_NFEAI_EMIS", "CodeNfeaiEmission"),
            ("R_PAYS_INFOGREFFE", "CodeInfogreffe"), ("R_PAYS_CODE_PAYS_NUM", "CodeNumerique")
        ])
        {
            EstListe = true,
            HorsListe = new([new("CODE_GREFFE", "R_CODEGREFFE_PAYS"), new("ADRESSE_BASE", "ADRBS_PAYS"), new("INSCRIT_PP", "INSPP_PAYS"), new("NON_INSCRIT", "NINSC_PAYS"),
                new("DIRIGEANT_PP", "DRGPP_PAYS"), new("REPRESENTANT_PM", "RPPM_PAYS"), new("SITUATION_MATRIMO", "MTRMN_PAYS"), new("SITUATION_MATRIMO", "MTRMN_PAYS_2"), new("SITUATION_MATRIMO", "MTRMN_PAYS_3"),
                .. Etablissements.Pays, .. Casiers.Pays, .. Suretes.Pays, .. Organes.Pays, .. PartiesInstance.Pays, .. Factures.Pays]),
            Ecartees = EcartsDeListe.Ecarter("R_PAYS_",
                (EcartsDeListe.AncienCode, "ISO SYNONYME AMITEL AGORA GAGI PARIS BRIS"),
                (EcartsDeListe.Partenaire, "VALEUR_NFEAI_RECEP"),
                (EcartsDeListe.AideSaisie, "REC_FREQEXPERT REC_AUTH REC_STOP REC_NIV EMI_FREQEXPERT EMI_AUTH EMI_STOP"),
                (EcartsDeListe.FormeEdition, "GENRE_NOM_COURANT NOMBRE_NOM_COURANT OFFICIEL_FRANCAIS NOM_ANGLAIS")),
        },
        new("MONNAIE", "Monnaie", "R_MONNAIE_VALEUR",
        [
            ("R_MONNAIE_VALEUR", "Code"), ("R_MONNAIE_LIBELLE_ECRAN", "Libelle"), ("R_MONNAIE_SIMPLIFIE_EDIT", "LibelleEdition"),
            ("R_MONNAIE_DEVELOPPE_EDIT", "LibelleDeveloppe"), ("R_MONNAIE_UTILISABLE_SAISIE", "EstActif"), ("R_MONNAIE_LIBELLE_1MAJ", "LibelleMajuscule"),
            ("R_MONNAIE_SYMBOLE", "Symbole"), ("R_MONNAIE_INFOGREFFE", "CodeInfogreffe")
        ])
        {
            EstListe = true,
            HorsListe = new([new("CODE_GREFFE", "R_CODEGREFFE_MONNAIE"), new("CAPITAL", "CPTL_MONNAIE"), new("NON_INSCRIT", "NINSC_MONNAIE"), .. Etablissements.Monnaies, .. Suretes.Monnaies, .. Preventions.Monnaies]),
            Ecartees = EcartsDeListe.Ecarter("R_MONNAIE_",
                (EcartsDeListe.AncienCode, "ISO SYNONYME AMITEL AGORA GAGI PARIS DEDAL"),
                (EcartsDeListe.AideSaisie, "REC_FREQEXPERT REC_AUTH REC_STOP REC_NIV EMI_FREQEXPERT EMI_AUTH EMI_STOP"),
                ("subdivision de la monnaie (centimes) : la demande au Tresor de RIG v2 ecrit « cts » pour l'euro, rien d'autre ne la lit", "SUBDIVISION_1 DIVISEUR_1 ABREGE_FRANCAIS")),
        },
        new("CODE_GREFFE", "Greffe", "R_CODEGREFFE_VALEUR",
        [
            ("R_CODEGREFFE_VALEUR", "Code"), ("R_CODEGREFFE_LIBELLE_ECRAN", "Libelle"), ("R_CODEGREFFE_SIMPLIFIE_EDIT", "LibelleEdition"),
            ("R_CODEGREFFE_DEVELOPPE_EDIT", "LibelleDeveloppe"), ("R_CODEGREFFE_UTILISABLE_SAISIE", "EstActif"), ("R_CODEGREFFE_TYPE_GREFFE", "TypeGreffe"),
            ("R_CODEGREFFE_NOM_GREFFE", "NomGreffe"), ("R_CODEGREFFE_NOM", "Nom"), ("R_CODEGREFFE_NOM_TRIBUNAL", "NomTribunal"), ("R_CODEGREFFE_VILLE", "Ville"),
            ("R_CODEGREFFE_NUM_VOIE", "NumeroVoie"), ("R_CODEGREFFE_COMPLEMENT_NO", "ComplementNumero"), ("R_CODEGREFFE_TYPE_VOIE", "TypeVoie"),
            ("R_CODEGREFFE_NOM_VOIE", "NomVoie"), ("R_CODEGREFFE_SUITE_ADRESSE", "SuiteAdresse"), ("R_CODEGREFFE_BOITE_POSTALE", "BoitePostale"),
            ("R_CODEGREFFE_CODE_POSTAL", "CodePostal"), ("R_CODEGREFFE_LOCALITE_POSTALE", "LocalitePostale"), ("R_CODEGREFFE_CEDEX", "Cedex"),
            ("R_CODEGREFFE_PAYS", "Pays"), ("R_CODEGREFFE_MONNAIE", "Monnaie"), ("R_CODEGREFFE_TAUX_TVA", "TauxTva"),
            ("R_CODEGREFFE_LIGNE1_PIED_PAGE_DENOMINATION", "PiedPageLigne1"), ("R_CODEGREFFE_LIGNE2_PIED_PAGE_NOM_RCS_NUM_SIREN", "PiedPageLigne2"),
            ("R_CODEGREFFE_LIGNE3_PIED_PAGE_TELEPHONE_SITE_INFOGREFFE", "PiedPageLigne3"), ("R_CODEGREFFE_EDI_NOTIF_PC", "ANotificationEdiPc"),
            ("R_CODEGREFFE_INFOGREFFE", "CodeInfogreffe"), ("R_CODEGREFFE_CODE_GREFFE_BODACC", "CodeGreffeBodacc"), ("R_CODEGREFFE_ETAT", "Etat"), ("R_CODEGREFFE_EMAIL", "Courriel"), ("R_CODEGREFFE_CODE_CJN", "CodeCasierJudiciaire"),
            ("R_CODEGREFFE_DEPARTEMENT", "Departement")
        ])
        {
            EstListe = true,
            HorsListe = new([.. Etablissements.Greffes, .. Organes.Greffes, .. PartiesInstance.Greffes, new("NON_INSCRIT", "NINSC_CODE_GREFFE")]),
            Liens = ["TypeGreffe", "TypeVoie", "Pays", "Monnaie"],
            Conversions = new() { ["R_CODEGREFFE_TAUX_TVA"] = Conversion.EnType("decimal(9,4)") },
            Ecartees = EcartsDeListe.Ecarter("R_CODEGREFFE_",
                (EcartsDeListe.AncienCode, "ISO SYNONYME AMITEL AGORA GAGI PARIS"),
                (EcartsDeListe.Partenaire, "CODE_STATISTIQUE VALEUR_NFEAI_RECEP EDI_NOTIF CODE_GREFFE_JAL"),
                (EcartsDeListe.Suivi, "DATE_CREATION AUTEUR_CREATION DATE_MODIF AUTEUR_MODIF DATE_DESACTIVATIO"),
                (EcartsDeListe.AideSaisie, "REC_FREQEXPERT REC_AUTH REC_STOP REC_NIV EMI_FREQEXPERT EMI_AUTH EMI_STOP"),
                ("reglage de la compensation entre greffes, que la V3 ne fait pas", "DISTRI_GENE_AUTO EN_COMPTE UNITAIRE_CHEQUE UNITAIRE_VIREMENT MENSUEL_COMPENSA"),
                ("ressort du greffe : la V3 le lit commune par commune (ref.Commune)", "DEPARTEMENT_ENTIER"),
                ("telephones et telecopie des autres greffes, qu'aucun ecran ne lit", "PHONE_STANDARD PHONE_RCS PHONE_JUDICIAIRE FAX CODE_ROUTAGE")),
        },
        new("JURIDICTION_EXTERIEURE", "Juridiction", "R_JURIDICTIO_VALEUR",
        [
            ("R_JURIDICTIO_VALEUR", "Code"), ("R_JURIDICTIO_LIBELLE_ECRAN", "Libelle"), ("R_JURIDICTIO_ABREGE_EDIT", "LibelleAbrege"), ("R_JURIDICTIO_SIMPLIFIE_EDIT", "LibelleEdition"),
            ("R_JURIDICTIO_DEVELOPPE_EDIT", "LibelleDeveloppe"), ("R_JURIDICTIO_UTILISABLE_SAISIE", "EstActif"), ("R_JURIDICTIO_NOM_JURIDICTION", "Nom"), ("R_JURIDICTIO_NOM_GREFFE", "NomGreffe"),
            ("R_JURIDICTIO_NOM_TRIBUNAL", "NomTribunal"), ("R_JURIDICTIO_VILLE", "Ville"), ("R_JURIDICTIO_NUM_VOIE", "NumeroVoie"), ("R_JURIDICTIO_COMPLEMENT_NO", "ComplementNumero"),
            ("R_JURIDICTIO_TYPE_VOIE", "TypeVoie"), ("R_JURIDICTIO_NOM_VOIE", "NomVoie"), ("R_JURIDICTIO_SUITE_ADRESSE", "SuiteAdresse"), ("R_JURIDICTIO_BOITE_POSTALE", "BoitePostale"),
            ("R_JURIDICTIO_CODE_POSTAL", "CodePostal"), ("R_JURIDICTIO_LOCALITE_POSTALE", "LocalitePostale"), ("R_JURIDICTIO_CEDEX", "Cedex")
        ])
        {
            EstListe = true, Liens = ["TypeVoie"], Conversions = new() { ["R_JURIDICTIO_TYPE_VOIE"] = Conversion.VideEnNull },
            HorsListe = new([new("PROCEDURE_COLLECTIVE", "PRCLL_JURIDICTION_EXTERIEURE", "PRCLL_JURIDICTION_EXTERIEURE <> ''")]),
            Ecartees = EcartsDeListe.Ecarter("R_JURIDICTIO_",
                (EcartsDeListe.AncienCode, "SYNONYME ISO SYNO_AMITEL SYNO_AGORA SYNO_GAGI SYNO_PARIS"),
                (EcartsDeListe.Suivi, "DATE_CREATION AUTEUR_CREATION DATE_MODIF AUTEUR_MODIF DATE_DESACTIVATION ETAT"),
                (EcartsDeListe.AideSaisie, "AIDE_LIGNE CONSIGNES TEXTES_LEGAUX"),
                (EcartsDeListe.FormeEdition, "EXHAUSTIF_EDIT GENRE NOMBRE")),
        },
        new("ANCIEN_CODE_GREFFE", "AncienCodeGreffe", "ANCIEN_CODE",
        [
            ("ANCIEN_CODE", "Code"), ("LIBELLE_GREFFE", "Libelle"), ("NOUVEAU_CODE", "NouveauCode")
        ])
        {
            EstListe = true,
            Liens = ["NouveauCode"],
            Ecartees = EcartsDeListe.Ecarter("",
                ("note de la reprise de 2009 sur six greffes", "COMMENTAIRE")),
        },
        new("FORME_JURIDIQUE_UTI", "FormeJuridique", "R_FORMEJURID_VALEUR",
        [
            ("R_FORMEJURID_VALEUR", "Code"), ("R_FORMEJURID_LIBELLE_ECRAN", "Libelle"), ("R_FORMEJURID_ABREGE_EDIT", "LibelleAbrege"),
            ("R_FORMEJURID_SIMPLIFIE_EDIT", "LibelleEdition"), ("R_FORMEJURID_DEVELOPPE_EDIT", "LibelleDeveloppe"),
            ("R_FORMEJURID_UTILISABLE_SAISIE", "EstActif"), ("R_FORMEJURID_ABREGE_FRANCAIS", "AbregeFrancais"),
            ("R_FORMEJURID_EXHAUSTIF_EDIT", "LibelleExhaustif"), ("R_FORMEJURID_GENRE", "EstMasculin"), ("R_FORMEJURID_FILE_NUM_GESTION", "FileNumeroGestion"),
            ("R_FORMEJURID_COMPTA_C", "AComptaC"), ("R_FORMEJURID_VERIF_CAPITAL", "AVerificationCapital"), ("R_FORMEJURID_DCA_OBLIGATOIRE", "DcaObligatoire"),
            ("R_FORMEJURID_DELAI_TENUE_AGO_VARIABLE", "ADelaiTenueAgoVariable"), ("R_FORMEJURID_COMPA_PIECE", "CompatibilitePiece"),
            ("R_FORMEJURID_TYPE_BEN", "TypeBeneficiaire"), ("R_FORMEJURID_SIEGE_ETRANGER", "SiegeEtranger"),
            ("R_FORMEJURID_VALEUR_NFEAI_RECEP", "CodeNfeaiReception"), ("R_FORMEJURID_INFOGREFFE", "CodeInfogreffe"),
            ("R_FORMEJURID_CAPITAL_VARIABLE", "EstCapitalVariable")
        ])
        {
            EstListe = true,
            HorsListe = new([new("ENTREPRISE", "ENTRP_FORME_JURIDIQUE_UTI"), new("INSCRIT_PM", "INSPM_FORME_JURIDIQUE_UTI"), new("NON_INSCRIT", "NINSC_FORME_JURIDIQUE_UTI"),
                new("DIRIGEANT_PM", "DRGPM_FORME_JURIDIQUE_UTI"), new("REPRESENTANT_PM", "RPPM_FORME_JURIDIQUE_UTI"), .. Etablissements.FormesJuridiques, .. Suretes.Formes, .. PartiesInstance.Formes]),
            Ecartees = EcartsDeListe.Ecarter("R_FORMEJURID_",
                (EcartsDeListe.AncienCode, "ISO SYNONYME AMITEL AGORA GAGI PARIS DEDAL"),
                (EcartsDeListe.Partenaire, "EXPERIAN TOP_EXPERIAN TNS_OUI DATE_EXPERIAN EMISSION_EDI_URSSAF TRANS_RSI INFOGREFFE_RECEP"),
                (EcartsDeListe.Suivi, "ETAT DATE_CREATION AUTEUR_CREATION DATE_MODIF AUTEUR_MODIF DATE_DESACTIVATION"),
                (EcartsDeListe.AideSaisie, "REC_FREQEXPERT REC_AUTH REC_STOP REC_NIV EMI_FREQEXPERT EMI_AUTH EMI_STOP AIDE_LIGNE CONSIGNES TEXTES_LEGAUX"),
                (EcartsDeListe.FormeEdition, "NOM_FRANCAIS NOMBRE"),
                ("fonctions de dirigeant admises par la forme : ref.FonctionParForme les porte (lot 18)",
                    """
                    FONCTION_1 MINI_FONCTION_1 MAXI_FONCTION_1 FONCTION_2 MINI_FONCTION_2 MAXI_FONCTION_2 FONCTION_3 MINI_FONCTION_3
                    MAXI_FONCTION_3 FONCTION_4 MINI_FONCTION_4 MAXI_FONCTION_4 FONCTION_5 MINI_FONCTION_5 MAXI_FONCTION_5
                    """),
                ("reglage d'un controle de RIG v2 qu'aucun ecran de la V3 ne fait par cette colonne",
                    """
                    BODACC_OUI BODACC_PUBLIER COMPTA_B COMPTA_D NANTIS SOCIETE_ELECTRICE CATEGORIE_JURIDIQUE SARL_GERANCE
                    RCAC GREFFE_CFE DIRI_ENGAG_STE AGRICOLE ACTIONNAIRE_UNIQUE
                    """)),
        },
        new("NATIONALITE", "Nationalite", "R_NATIONALIT_VALEUR",
        [
            ("R_NATIONALIT_VALEUR", "Code"), ("R_NATIONALIT_LIBELLE_ECRAN", "Libelle"), ("R_NATIONALIT_SIMPLIFIE_EDIT", "LibelleEdition"),
            ("R_NATIONALIT_DEVELOPPE_EDIT", "LibelleDeveloppe"), ("R_NATIONALIT_UTILISABLE_SAISIE", "EstActif"),
            ("R_NATIONALIT_LIBELLE_1MAJ", "LibelleMajuscule"), ("R_NATIONALIT_INFOGREFFE", "CodeInfogreffe")
        ])
        {
            EstListe = true,
            HorsListe = new([new("INSCRIT_PP", "INSPP_NATIONALITE"), new("INSCRIT_PM", "INSPM_NATIONALITE"), new("INSCRIT_PM", "INSPM_NATIONALITE_2"), new("NON_INSCRIT", "NINSC_NATIONALITE"),
                new("DIRIGEANT_PP", "DRGPP_NATIONALITE"), new("DIRIGEANT_PM", "DRGPM_NATIONALITE"), new("DIRIGEANT_PM", "DRGPM_NATIONALITE_2"), new("REPRESENTANT_PM", "RPPM_NATIONALITE"),
                new("SITUATION_MATRIMO", "MTRMN_NATIONALITE"), .. Etablissements.Nationalites, .. Casiers.Nationalites, .. Suretes.Nationalites, .. Organes.Nationalites, .. PartiesInstance.Nationalites]),
            Ecartees = EcartsDeListe.Ecarter("R_NATIONALIT_",
                (EcartsDeListe.AncienCode, "ISO SYNONYME AMITEL AGORA GAGI PARIS"),
                (EcartsDeListe.Partenaire, "VALEUR_NFEAI_RECEP VALEUR_NFEAI_EMIS"),
                (EcartsDeListe.AideSaisie, "REC_FREQEXPERT REC_AUTH REC_STOP REC_NIV EMI_FREQEXPERT EMI_AUTH EMI_STOP"),
                (EcartsDeListe.FormeEdition, "NATIO_ANGLAIS MSHAB_FRANCAIS MPHAB_FRANCAIS FSHAB_FRANCAIS FPHAB_FRANCAIS MSHAB_ANGLAIS"),
                ("obligation d'un titre de sejour et droit de vote au tribunal, controles que la V3 ne fait pas", "OBLIGATION_TITRE NAT_ELECTEUR")),
        },
        new("CATEGORIE_JURIDIQUE", "CategorieJuridique", "R_CATEGORIEJ_VALEUR",
        [
            ("R_CATEGORIEJ_VALEUR", "Code"), ("R_CATEGORIEJ_LIBELLE_ECRAN", "Libelle"), ("R_CATEGORIEJ_ABREGE_EDIT", "LibelleAbrege"),
            ("R_CATEGORIEJ_SIMPLIFIE_EDIT", "LibelleEdition"), ("R_CATEGORIEJ_DEVELOPPE_EDIT", "LibelleDeveloppe"),
            ("R_CATEGORIEJ_UTILISABLE_SAISIE", "EstActif")
        ])
        {
            EstListe = true, HorsListe = new(Preventions.Categories),
            Ecartees = EcartsDeListe.Ecarter("R_CATEGORIEJ_",
                (EcartsDeListe.AncienCode, "ISO SYNONYME SYNO_AMITEL SYNO_AGORA SYNO_GAGI SYNO_PARIS"),
                (EcartsDeListe.Suivi, "DATE_CREATION AUTEUR_CREATION DATE_MODIF AUTEUR_MODIF DATE_DESACTIVATIO ETAT"),
                (EcartsDeListe.AideSaisie, "AIDE_LIGNE CONSIGNES TEXTES_LEGAUX"),
                (EcartsDeListe.FormeEdition, "EXHAUSTIF_EDIT GENRE NOMBRE"),
                ("reglage d'un controle de RIG v2 qu'aucun ecran de la V3 ne fait par cette colonne", "TRANSMISSION_RM COMMUNIC_PARQUET NON_INSCRIT")),
        },
        new("TYPE_ADRESSE", "TypeAdresse", "R_TYPEADRESS_VALEUR",
        [
            ("R_TYPEADRESS_VALEUR", "Code"), ("R_TYPEADRESS_LIBELLE_ECRAN", "Libelle"), ("R_TYPEADRESS_ABREGE_EDIT", "LibelleAbrege"),
            ("R_TYPEADRESS_SIMPLIFIE_EDIT", "LibelleEdition"), ("R_TYPEADRESS_DEVELOPPE_EDIT", "LibelleDeveloppe"),
            ("R_TYPEADRESS_UTILISABLE_SAISIE", "EstActif"), ("R_TYPEADRESS_ANCIEN_ETABLISSEMENT", "EstAncienEtablissement")
        ])
        {
            EstListe = true,
            HorsListe = new(Etablissements.TypesAdresse),
            Ecartees = EcartsDeListe.Ecarter("R_TYPEADRESS_",
                (EcartsDeListe.AncienCode, "ISO SYNONYME AMITEL AGORA GAGI PARIS ANCIEN_TYPE"),
                (EcartsDeListe.Suivi, "DATE_CREATION AUTEUR_CREATION DATE_MODIF AUTEUR_MODIF DATE_DESACTIVATIO ETAT"),
                (EcartsDeListe.AideSaisie, "REC_FREQEXPERT REC_AUTH REC_STOP REC_NIV EMI_FREQEXPERT EMI_AUTH EMI_STOP AIDE_LIGNE CONSIGNES MODE_SAISIE"),
                (EcartsDeListe.FormeEdition, "EXHAUSTIF_EDIT"),
                ("types compatibles entre eux, controle que la V3 ne fait pas", "COMPA_TYPE_RCS")),
        },
        new("CALENDRIER", "Calendrier", "R_CALENDRIER_VALEUR",
        [
            ("R_CALENDRIER_VALEUR", "Code"), ("R_CALENDRIER_LIBELLE_ECRAN", "Libelle"), ("R_CALENDRIER_ABREGE_EDIT", "LibelleAbrege"),
            ("R_CALENDRIER_SIMPLIFIE_EDIT", "LibelleEdition"), ("R_CALENDRIER_DEVELOPPE_EDIT", "LibelleDeveloppe"),
            ("R_CALENDRIER_UTILISABLE_SAISIE", "EstActif"), ("R_CALENDRIER_CODE_EVE_PRO_CREATION", "CodeEvenementProcedureCreation")
        ])
        {
            EstListe = true,
            HorsListe = new([new("INSTANCE", "INSTN_CALENDRIER", "INSTN_CALENDRIER <> ''"), .. Preventions.Calendriers]),
            Ecartees = EcartsDeListe.Ecarter("R_CALENDRIER_",
                (EcartsDeListe.AncienCode, "SYNONYME ISO SYNO_AMITEL SYNO_AGORA SYNO_GAGI SYNO_PARIS"),
                (EcartsDeListe.Partenaire, "DATE_EXPERIAN TOP_EXPERIAN"),
                (EcartsDeListe.Suivi, "DATE_CREATION AUTEUR_CREATION DATE_MODIF AUTEUR_MODIF DATE_DESACTIVATION ETAT"),
                (EcartsDeListe.AideSaisie, "AIDE_LIGNE CONSIGNES TEXTES_LEGAUX"),
                (EcartsDeListe.FormeEdition, "EXHAUSTIF_EDIT GENRE NOMBRE"),
                ("etapes du calendrier en listes separees par des points-virgules : la V3 lit LISTE_CODE_ETAPE_CALENDRIER, une ligne par etape", "CALENDRIER DELAI TYPE_AUD_CAB TYPE_CLASSEMENT CODE_EVE_PRO LIBELLE PAS_RECHERCHE")),
        },
        new("CODE_NAF", "CodeNaf", "R_CODENAF_VALEUR",
        [
            ("R_CODENAF_VALEUR", "Code"), ("R_CODENAF_LIBELLE_ECRAN", "Libelle"), ("R_CODENAF_ABREGE_EDIT", "LibelleAbrege"),
            ("R_CODENAF_SIMPLIFIE_EDIT", "LibelleEdition"), ("R_CODENAF_DEVELOPPE_EDIT", "LibelleDeveloppe"), ("R_CODENAF_UTILISABLE_SAISIE", "EstActif")
        ])
        {
            EstListe = true,
            HorsListe = new(Etablissements.Nafs),
            Ecartees = EcartsDeListe.Ecarter("R_CODENAF_",
                (EcartsDeListe.AncienCode, "ISO SYNONYME AMITEL AGORA GAGI PARIS"),
                (EcartsDeListe.Suivi, "DATE_CREATION AUTEUR_CREATION DATE_MODIF AUTEUR_MODIF DATE_DESACTIVATION ETAT"),
                (EcartsDeListe.AideSaisie, "REC_FREQEXPERT REC_AUTH REC_STOP REC_NIV EMI_FREQEXPERT EMI_AUTH EMI_STOP CONSIGNES"),
                (EcartsDeListe.FormeEdition, "GENRE NOMBRE"),
                ("libelle d'activite long, qu'aucun ecran ne lit : LibelleDeveloppe porte celui de la nomenclature", "LIBELLE_ACTIVITE")),
        },
        new("CODE_APE", "CodeApe", "R_CODEAPE_VALEUR",
        [
            ("R_CODEAPE_VALEUR", "Code"), ("R_CODEAPE_LIBELLE_ECRAN", "Libelle"), ("R_CODEAPE_ABREGE_EDIT", "LibelleAbrege"),
            ("R_CODEAPE_SIMPLIFIE_EDIT", "LibelleEdition"), ("R_CODEAPE_DEVELOPPE_EDIT", "LibelleDeveloppe"), ("R_CODEAPE_UTILISABLE_SAISIE", "EstActif")
        ])
        {
            EstListe = true,
            HorsListe = new(Etablissements.Apes),
            Ecartees = EcartsDeListe.Ecarter("R_CODEAPE_",
                (EcartsDeListe.AncienCode, "ISO SYNONYME AMITEL AGORA GAGI PARIS"),
                (EcartsDeListe.Suivi, "DATE_CREATION AUTEUR_CREATION DATE_MODIF AUTEUR_MODIF DATE_DESACTIVATION ETAT"),
                (EcartsDeListe.AideSaisie, "REC_FREQEXPERT REC_AUTH REC_STOP REC_NIV EMI_FREQEXPERT EMI_AUTH EMI_STOP CONSIGNES DEGRE_HABILITATION"),
                (EcartsDeListe.FormeEdition, "GENRE NOMBRE"),
                ("libelle d'activite long, qu'aucun ecran ne lit : LibelleDeveloppe porte celui de la nomenclature", "LIBELLE_ACTIVITE")),
        },
        new("CODE_SITUATION", "CodeSituation", "R_CODESITUAT_VALEUR",
        [
            ("R_CODESITUAT_VALEUR", "Code"), ("R_CODESITUAT_LIBELLE_ECRAN", "Libelle"), ("R_CODESITUAT_ABREGE_EDIT", "LibelleAbrege"),
            ("R_CODESITUAT_SIMPLIFIE_EDIT", "LibelleEdition"), ("R_CODESITUAT_DEVELOPPE_EDIT", "LibelleDeveloppe"),
            ("R_CODESITUAT_UTILISABLE_SAISIE", "EstActif")
        ])
        {
            EstListe = true,
            HorsListe = new([new("DIRIGEANT_PP", "DRGPP_CODE_SITUATION")]),
            Ecartees = EcartsDeListe.Ecarter("R_CODESITUAT_",
                (EcartsDeListe.AncienCode, "ISO SYNONYME AMITEL AGORA GAGI PARIS"),
                (EcartsDeListe.Partenaire, "CODE_NFEAI CODE_INPI VALEUR_INPI"),
                ("code de la situation dans une liasse du CFE, que la V3 n'envoie pas", "VALEUR_NFEAI_EMIS VALEUR_NFEAI_RECEP"),
                (EcartsDeListe.Suivi, "DATE_CREATION AUTEUR_CREATION DATE_MODIF AUTEUR_MODIF DATE_DESACTIVATIO ETAT"),
                (EcartsDeListe.AideSaisie,
                    """
                    REC_FREQEXPERT REC_AUTH REC_STOP REC_NIV EMI_FREQEXPERT EMI_AUTH EMI_STOP AIDE_LIGNE CONSIGNES TEXTES_LEGAUX
                    ORIENTATION
                    """),
                (EcartsDeListe.FormeEdition, "EXHAUSTIF_EDIT GENRE NOMBRE"),
                ("champs de mariage a saisir, regle que la V3 ne lit pas ici", "SAISIE_MARIAGE")),
        },
        new("DEPARTEMENT", "Departement", "R_DEPARTEMEN_VALEUR",
        [
            ("R_DEPARTEMEN_VALEUR", "Code"), ("R_DEPARTEMEN_LIBELLE_ECRAN", "Libelle"), ("R_DEPARTEMEN_UTILISABLE_SAISIE", "EstActif"),
            ("R_DEPARTEMEN_NOM_MINUSCULE", "NomMinuscule")
        ])
        {
            EstListe = true,
            HorsListe = new([new("COMMUNE", "R_COMMUNE_DEPARTEMENT")]),
            Ecartees = EcartsDeListe.Ecarter("R_DEPARTEMEN_",
                (EcartsDeListe.AncienCode, "SYNONYME"),
                (EcartsDeListe.FormeEdition, "NOM_MAJUSCULE")),
        },
        new("STATUT", "Statut", "R_STATUT_VALEUR",
        [
            ("R_STATUT_VALEUR", "Code"), ("R_STATUT_LIBELLE_ECRAN", "Libelle"), ("R_STATUT_ABREGE_EDIT", "LibelleAbrege"),
            ("R_STATUT_SIMPLIFIE_EDIT", "LibelleEdition"), ("R_STATUT_DEVELOPPE_EDIT", "LibelleDeveloppe"), ("R_STATUT_UTILISABLE_SAISIE", "EstActif")
        ])
        {
            EstListe = true,
            HorsListe = new([new("GREFFIER_ASSERMENTE", "GRASS_STATUT"), .. Organes.Statuts]),
            Ecartees = EcartsDeListe.Ecarter("R_STATUT_",
                (EcartsDeListe.AncienCode, "SYNONYME ISO SYNO_AMITEL SYNO_AGORA SYNO_GAGI SYNO_PARIS"),
                (EcartsDeListe.Suivi, "DATE_CREATION AUTEUR_CREATION DATE_MODIF AUTEUR_MODIF DATE_DESACTIVATION ETAT"),
                (EcartsDeListe.AideSaisie, "AIDE_LIGNE CONSIGNES TEXTES_LEGAUX"),
                (EcartsDeListe.FormeEdition, "GENRE NOMBRE"),
                ("statut reserve aux juges ou aux presidents : aucun ecran de la V3 ne filtre par ces colonnes", "JUGE PRESIDENT_OU_VICE")),
        },
        new("STATUT_LOCAL", "StatutLocal", "R_STATUTLOCA_VALEUR",
        [
            ("R_STATUTLOCA_VALEUR", "Code"), ("R_STATUTLOCA_LIBELLE_ECRAN", "Libelle"), ("R_STATUTLOCA_ABREGE_EDIT", "LibelleAbrege"),
            ("R_STATUTLOCA_SIMPLIFIE_EDIT", "LibelleEdition"), ("R_STATUTLOCA_DEVELOPPE_EDIT", "LibelleDeveloppe"),
            ("R_STATUTLOCA_UTILISABLE_SAISIE", "EstActif")
        ])
        {
            EstListe = true,
            HorsListe = new(Etablissements.StatutsLocal),
            Ecartees = EcartsDeListe.Ecarter("R_STATUTLOCA_",
                (EcartsDeListe.AncienCode, "ISO SYNONYME AMITEL AGORA GAGI PARIS"),
                (EcartsDeListe.Suivi, "DATE_CREATION AUTEUR_CREATION DATE_MODIF AUTEUR_MODIF DATE_DESACTIVATIO ETAT"),
                (EcartsDeListe.AideSaisie, "REC_FREQEXPERT REC_AUTH REC_STOP REC_NIV EMI_FREQEXPERT EMI_AUTH EMI_STOP AIDE_LIGNE CONSIGNES TEXTES_LEGAUX"),
                (EcartsDeListe.FormeEdition, "EXHAUSTIF_EDIT GENRE NOMBRE"),
                ("duree limite de la domiciliation, que la V3 ne controle pas par cette colonne", "LIMITE_ANS LIMITE_MOIS")),
        },
        new("QUALIF_PROFESSION", "QualificationProfession", "R_QUALIFPROF_VALEUR",
        [
            ("R_QUALIFPROF_VALEUR", "Code"), ("R_QUALIFPROF_LIBELLE_ECRAN", "Libelle"), ("R_QUALIFPROF_ABREGE_EDIT", "LibelleAbrege"),
            ("R_QUALIFPROF_SIMPLIFIE_EDIT", "LibelleEdition"), ("R_QUALIFPROF_DEVELOPPE_EDIT", "LibelleDeveloppe"),
            ("R_QUALIFPROF_UTILISABLE_SAISIE", "EstActif")
        ])
        {
            EstListe = true, HorsListe = new([.. Organes.Qualifications, .. PartiesInstance.Qualifications, .. Preventions.Qualifications]),
            Ecartees = EcartsDeListe.Ecarter("R_QUALIFPROF_",
                (EcartsDeListe.AncienCode, "ISO SYNONYME SYNO_AMITEL SYNO_AGORA SYNO_GAGI SYNO_PARIS"),
                (EcartsDeListe.Suivi, "DATE_CREATION AUTEUR_CREATION DATE_MODIF AUTEUR_MODIF DATE_DESACTIVATIO ETAT"),
                (EcartsDeListe.AideSaisie, "AIDE_LIGNE CONSIGNES TEXTES_LEGAUX"),
                (EcartsDeListe.FormeEdition, "EXHAUSTIF_EDIT GENRE NOMBRE")),
        },
        new("PIECE_IDENTITE", "PieceIdentite", "R_PIECEIDENT_VALEUR",
        [
            ("R_PIECEIDENT_VALEUR", "Code"), ("R_PIECEIDENT_LIBELLE_ECRAN", "Libelle"), ("R_PIECEIDENT_DEVELOPPE_EDIT", "LibelleDeveloppe"),
            ("R_PIECEIDENT_UTILISABLE_SAISIE", "EstActif")
        ])
        {
            EstListe = true,
            HorsListe = new([new("INSCRIT_PP", "INSPP_TYPE_PIECE_IDENT"), new("DIRIGEANT_PP", "DRGPP_TYPE_PIECE_IDENT"), new("REPRESENTANT_PM", "RPPM_TYPE_PIECE_IDENT"),
                new("SITUATION_MATRIMO", "MTRMN_TYPE_PIECE_IDENT")]),
            Ecartees = EcartsDeListe.Ecarter("R_PIECEIDENT_",
                (EcartsDeListe.AncienCode, "SYNONYME"),
                (EcartsDeListe.Partenaire, "VALEUR_DOCVERIF")),
        },
        new("SENS_DATE_ENTOURAGE", "SensDateEntourage", "R_SENSDATEEN_VALEUR",
        [
            ("R_SENSDATEEN_VALEUR", "Code"), ("R_SENSDATEEN_LIBELLE_ECRAN", "Libelle"), ("R_SENSDATEEN_ABREGE_EDIT", "LibelleAbrege"),
            ("R_SENSDATEEN_SIMPLIFIE_EDIT", "LibelleEdition"), ("R_SENSDATEEN_DEVELOPPE_EDIT", "LibelleDeveloppe"),
            ("R_SENSDATEEN_UTILISABLE_SAISIE", "EstActif")
        ])
        {
            EstListe = true,
            HorsListe = new(Etablissements.SensDates),
            Ecartees = EcartsDeListe.Ecarter("R_SENSDATEEN_",
                (EcartsDeListe.AncienCode, "ISO SYNONYME AMITEL AGORA GAGI PARIS"),
                (EcartsDeListe.Suivi, "DATE_CREATION AUTEUR_CREATION DATE_MODIF AUTEUR_MODIF DATE_DESACTIVATION ETAT"),
                (EcartsDeListe.AideSaisie, "REC_FREQEXPERT REC_AUTH REC_STOP REC_NIV EMI_FREQEXPERT EMI_AUTH EMI_STOP AIDE_LIGNE CONSIGNE TEXTES_LEGAUX"),
                (EcartsDeListe.FormeEdition, "EXHAUSTIF_EDIT GENRE NOMBRE")),
        },
        // Les motifs d'une reclamation ou d'un refus : le registre, les comptes, les actes, les suretes et le judiciaire s'en servent (RCS-016, lot 29).
        new("CODE_MOTIF", "Motif", "R_CODEMOTIF_VALEUR",
        [
            ("R_CODEMOTIF_VALEUR", "Code"), ("R_CODEMOTIF_LIBELLE_ECRAN", "Libelle"), ("R_CODEMOTIF_ABREGE_EDIT", "LibelleAbrege"),
            ("R_CODEMOTIF_SIMPLIFIE_EDIT", "LibelleEdition"), ("R_CODEMOTIF_DEVELOPPE_EDIT", "LibelleDeveloppe"), ("R_CODEMOTIF_UTILISABLE_SAISIE", "EstActif"),
            ("R_CODEMOTIF_RCS_RECL", "EstReclamationRegistre"), ("R_CODEMOTIF_RCS_REF", "EstRefusRegistre"), ("R_CODEMOTIF_DCA_RECL", "EstReclamationComptes"),
            ("R_CODEMOTIF_DCA_REF", "EstRefusComptes"), ("R_CODEMOTIF_DAS_RECL", "EstReclamationActes"), ("R_CODEMOTIF_DAS_REF", "EstRefusActes"),
            ("R_CODEMOTIF_INS", "EstInscription"), ("R_CODEMOTIF_JUDICIAIRE", "EstJudiciaire"), ("R_CODEMOTIF_ID_CMI", "MotifInpi"), ("R_CODEMOTIF_ID_CMIFG", "MotifInfogreffe")
        ])
        {
            EstListe = true,
            HorsListe = new([new("MOTIF_EVENEMENT", "MTFEV_CODE_MOTIF")]),
            Ecartees = EcartsDeListe.Ecarter("R_CODEMOTIF_",
                (EcartsDeListe.AncienCode, "ISO SYNONYME AMITEL AGORA GAGI PARIS"),
                (EcartsDeListe.Suivi, "DATE_CREATION AUTEUR_CREATION DATE_MODIF AUTEUR_MODIF DATE_DESACTIVATION ETAT"),
                (EcartsDeListe.AideSaisie, "REC_FREQEXPERT REC_AUTH REC_STOP REC_NIV EMI_FREQEXPERT EMI_AUTH EMI_STOP AIDE_LIGNE CONSIGNES TEXTES_LEGAUX ORIENTATION"),
                (EcartsDeListe.FormeEdition, "EXHAUSTIF_EDIT GENRE NOMBRE"),
                ("droit du motif avant que RIG v2 ne separe la reclamation du refus : les colonnes _RECL et _REF l'ont remplace", "RCS DCA DAS"),
                ("reglage de l'ancien ecran, qu'aucun ecran de la V3 ne lit", "PJ_DMAT AP")),
        },
        new("ENTITE", "Entite", "ENTT_CODE_ENTITE",
        [
            ("ENTT_CODE_ENTITE", "Code"), ("ENTT_LIBELLE", "Libelle"), ("ENTT_TETE_DE_BRANCHE", "TeteDeBranche")
        ])
        {
            EstListe = true,
            Ecartees = EcartsDeListe.Ecarter("ENTT_",
                ("table et colonnes de RIG v2 de l'entite, pour son moteur d'edition : la V3 a les siennes dans son code", "TABLE ATTRIBUT_CLE ATTRIBUT_LIBELLE ATTRIBUTS_ADRESSE REQUETTE")),
        },
        new("MENU_SOUSMENU", "MenuSousMenu", "MSSMNU_NOM",
        [
            ("MSSMNU_NOM", "Code"), ("MSSMNU_LIBELLE", "Libelle")
        ])
        {
            EstListe = true,
            Ecartees = EcartsDeListe.Ecarter("MSSMNU_",
                ("menu de RIG v2 : la V3 a le sien (Pont/MenuAccueil.cs), les alertes ne lisent que le code", "DESCRIPTION")),
        },
        new("COMMUNE", "Commune", "R_COMMUNE_ID_COMMN",
        [
            ("R_COMMUNE_ID_COMMN", "Id"), ("R_COMMUNE_COMMUNE", "Nom"), ("R_COMMUNE_COMMUNE_MAJ", "NomMajuscule"), ("R_COMMUNE_COMMUNE_MIN", "NomMinuscule"),
            ("R_COMMUNE_CODE_POSTAL", "CodePostal"), ("R_COMMUNE_CODE_INSEE", "CodeInsee"), ("R_COMMUNE_CODE_GREFFE", "CodeGreffe"),
            ("R_COMMUNE_DEPARTEMENT", "Departement"), ("R_COMMUNE_ARRONDISSEMENT", "Arrondissement"), ("R_COMMUNE_LOCALITE_POSTALE", "LocalitePostale"),
            ("R_COMMUNE_CODE_PERIME", "EstPerime"), ("R_COMMUNE_CJN_COURRIER", "ACourrierCjn")
        ])
        {
            Liens = ["Departement"],
            Ecartees = EcartsDeListe.Ecarter("R_COMMUNE_",
                (EcartsDeListe.AncienCode, "SYNONYME"),
                (EcartsDeListe.Suivi, "DATE_CREATION AUTEUR_CREATION DATE_MODIF AUTEUR_MODIF DATE_DESACTIVATION ETAT"),
                (EcartsDeListe.AideSaisie, "REC_FREQEXPERT REC_AUTH REC_STOP REC_NIV EMI_FREQEXPERT EMI_AUTH EMI_STOP"),
                ("centres de formalites qu'aucune liasse emise ne vise (les autres : ReglesEquivalences.cs)", "CFE_COMMERCE CFE_METIERS CFE_C CFE_G CFE_I CFE_A CFE_B CFE_Q"),
                ("decoupage administratif, juridictions et population de la commune, qu'aucun ecran ne lit : ils se rechargent du fichier public de l'INSEE", "LETTRE_CODE_GREFFE CODE_COMMUNE CODE_CANTON CODE_TGI CODE_PRUDHOMME CODE_TI CHOIX_GEO CODE_ROUTAGE POPULATION")),
        },
        new("INFO_GREFFE", "InformationGreffe", "CODE_GREFFE",
        [
            ("CODE_GREFFE", "CodeGreffe"), ("LIGNE_ADRESSE", "LigneAdresse"), ("CODE_POSTAL", "CodePostal"), ("VILLE", "Ville"), ("SITE_LOCAL", "SiteLocal"),
            ("CODE_GREFFE_POURADRESSE", "CodeGreffePourAdresse"), ("CIVILITE_TGI", "CiviliteTgi"), ("NOM_TGI", "NomTgi"), ("ADRESSE_TGI", "AdresseTgi"), ("DE_VILLE_TGI", "DeVilleTgi"),
            ("NOM_COMPLET_COUR_APPEL", "NomCompletCourAppel"), ("ADRESSE_COUR_APPEL", "AdresseCourAppel"), ("LRAR_RAISON_SOCIALE", "LrarRaisonSociale"),
            ("LRAR_SITE_DEPOT", "LrarSiteDepot"), ("LRAR_NUM_COCLICO", "LrarNumeroCoclico"), ("LRAR_NUM_CPTE_SUIVI", "LrarNumeroCompteSuivi"),
            ("ADRESSE_MAIL_RCS", "CourrielRcs"), ("ADRESSE_MAIL_JUDICIAIRE", "CourrielJudiciaire"), ("ADRESSE_MAIL_NANTISSEMENTS", "CourrielNantissements"),
            ("ADRESSE_MAIL_COMPTABILITE", "CourrielComptabilite"), ("ADRESSE_MAIL_NO_REPLY", "CourrielSansReponse"),
            ("ADRESSE_MAIL_ACCUSE_ENVOI_JUD", "CourrielAccuseEnvoiJudiciaire"), ("ADRESSE_MAIL_ACCUSE_ENVOI_CPT", "CourrielAccuseEnvoiComptabilite"),
            ("ADRESSE_MAIL_ACCUSE_ENVOI_NANT", "CourrielAccuseEnvoiNantissements"), ("ADRESSE_MAIL_ACCUSE_ENVOI_RCS", "CourrielAccuseEnvoiRcs")
        ])
        {
            Liens = ["CodeGreffe"], Jointure = "LEFT JOIN (SELECT TOP (1) * FROM dbo.PARAM_EDITIONS) AS editions ON 1 = 1",
            Complements = [.. Maquettes.DuGreffe.Select(c => new ColonneReprise("", c.V3, new("son nom sur ses documents (PARAM_EDITIONS)", "editions." + c.V2)))],
            Ecartees = EcartsDeListe.Ecarter("",
                (EcartsDeListe.AncienCode, "SYNONYME"),
                (EcartsDeListe.Partenaire, "CODE_CLIENT_EXPERIAN CODE_ABONNE_EXPERIAN"),
                (EcartsDeListe.Suivi, "DATE_MODIF"),
                (EcartsDeListe.FormeEdition, "NOM_COUR_APPEL"),
                ("reglage de l'ancien logiciel, qu'aucun ecran de la V3 ne lit", "MODE_COMPTABILISATION NIVEAU_ROMPU DIFFERE NIVEAU_DOMAINE STATUT GESTION_ARCHIVE SERVEUR_EDITION LR_NUM_CPTE_SUIVI"),
                ("identite fiscale du greffe : la V3 la tient dans soc.Greffe et soc.ParametreGreffe", "SIREN SIRET TVA_INTRA"),
                ("certification NF525 de RIG v2 : la V3 a la sienne (soc.Certification)", "CERTIF_NF525 DATE_ACTIVATION_CERTIF_NF525"),
                ("identifiant de connexion de l'ancien logiciel : un secret ne se recopie pas", "USER_SQL PWD_SQL ADMIN_GREFFE PWD_GREFFE"),
                ("adresse de la base de l'ancien logiciel, sans objet dans la V3", "SERVEUR_GREFFE BASE_GREFFE")),
        },
        new("GREFFIER_ASSERMENTE", "GreffierAssermente", "GRASS_ID_GRASS",
        [
            ("GRASS_ID_GRASS", "Id"), ("GRASS_ABREGE", "Abrege"), ("GRASS_CIVILITE", "Civilite"), ("GRASS_NOM", "Nom"), ("GRASS_PRENOM", "Prenom"),
            ("GRASS_STATUT", "Statut"), ("GRASS_ADRESSE_MAIL", "Courriel"), ("GRASS_TELEPHONE", "Telephone"), ("GRASS_FAX", "Fax"), ("GRASS_ACTIF", "EstActif"),
            ("GRASS_ID_UTLST", "IdCompte")
        ])
        {
            Liens = ["Civilite", "Statut", "IdCompte"],
            Ecartees = EcartsDeListe.Ecarter("GRASS_",
                (EcartsDeListe.Partenaire, "TOP_EXPERIAN DATE_EXPERIAN")),
        },
        // Libelle, ancienne date et fraicheur automatique : montres par l'ecran « Dates de travail » et ecrits par ses regles (LecteurDatesTravail.cs,
        // Socle/Reglages/DatesTravail.cs), remis par Base/migrations/TRA-017_dates-travail.sql (lot 32 du plan-78e3a1ea).
        new("DATE_TRAVAIL", "DateTravail", "DTTRV_CODE_DATE_TRAVAIL",
        [
            ("DTTRV_CODE_DATE_TRAVAIL", "Code"), ("DTTRV_LIBELLE", "Libelle"), ("DTTRV_DATE_TRAVAIL", "DateTravail"),
            ("DTTRV_ANCIENNE_DATE_TRAVA", "AncienneDateTravail"), ("DTTRV_DATE_FRAICHEUR", "DateFraicheur"),
            ("DTTRV_AUTOMATIQUE", "EstAutomatique"), ("DTTRV_ACTIF", "EstActif"), ("DTTRV_AUTOMATIQUE_FRAICHEUR", "EstAutomatiqueFraicheur")
        ]),
        new("MENU_ONGLET", "MenuOnglet", "MONGL_NOM",
        [
            ("MONGL_NOM", "Code")
        ])
        {
            Ecartees = EcartsDeListe.Ecarter("MONGL_",
                (EcartsDeListe.AncienCode, "NOM_IMAGE"),
                ("menu de RIG v2 : la V3 a le sien (Pont/MenuAccueil.cs), les alertes ne lisent que le code", "NUM_ORDRE LIBELLE TITRE ONLYADMIN")),
        },
        new("MENU_ONGLET_SOUSMENU", "MenuOngletSousMenu", "MOSM_ID_MOSM",
        [
            ("MOSM_ID_MOSM", "Id"), ("MOSM_MONGL_NOM", "CodeOnglet"), ("MOSM_MSSMNU_NOM", "CodeSousMenu")
        ])
        {
            Liens = ["CodeOnglet", "CodeSousMenu"],
            Ecartees = EcartsDeListe.Ecarter("MOSM_",
                ("menu de RIG v2 : la V3 a le sien (Pont/MenuAccueil.cs), les alertes ne lisent que le code", "NUM_ORDRE")),
        },
        new("MENU_SOUSMENU_PROCESSUS", "MenuSousMenuProcessus", "MSMP_ID_MSMP",
        [
            ("MSMP_ID_MSMP", "Id"), ("MSMP_MSSMNU_NOM", "CodeSousMenu"), ("MSMP_PROCF_CODE_PROC", "CodeProcessus")
        ])
        {
            Liens = ["CodeSousMenu"],
        },
    ];
}
