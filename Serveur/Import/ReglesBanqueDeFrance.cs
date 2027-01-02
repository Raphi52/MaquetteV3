namespace RigV3.Serveur.Import;

/// <summary>
/// LES AVIS A LA BANQUE DE FRANCE, LES MENTIONS D'OFFICE DU TRIBUNAL ET LES NOTIFICATIONS DES REGISTRES EUROPEENS (lot 8 du plan-ed72ac5b, 01/01/2027).
/// Base/migrations/EDI-028_banque-de-france-et-mentions.sql ; explique : docs/reconstruction/modele-v3/echanges.md § 5.
///
/// Mesure sur RIG_DEV entier le 01/01/2027 (lecture seule) : 271 546 avis du registre, 888 d'un dossier disparu ; 42 360 avis de jugement, 13 d'une procedure disparue, 5 encore a envoyer ; 41 066 mentions,
/// dont 702 d'un evenement supprime depuis, toutes d'un dossier connu ; 11 notifications europeennes. Aucun jour n'y porte d'heure. Un numero de procedure sert deux fois : la premiere est prise.
/// </summary>
public static class BanqueDeFrance
{
    /// <summary>Ce que dit la colonne Nature.</summary>
    public const string Jugement = "Jugement", Registre = "Rcs";

    private static (string, string)[] Sous(string prefixe, params (string V2, string V3)[] colonnes) => [.. colonnes.Select(c => (prefixe + c.V2, c.V3))];

    private static readonly Conversion SansBlancs = new("sans les blancs qui le completent ; vide : NULL", "NULLIF(RTRIM({0}), '')") { Vides = "{0} = ''" };

    private static string LeDossier(string gestion) => $"LEFT JOIN (SELECT dsx.DSSRC_ID_DSRCS AS Id, dsx.DSSRC_NUM_GESTION AS Numero FROM dbo.DOSSIER_RCS AS dsx) AS dos ON dos.Numero = {gestion}";

    private static ColonneReprise Dossier => new("", "IdDossier", new Conversion("le dossier de ce numero de gestion", "dos.Id"));

    private static readonly Recommandes.Table

        // Le registre d'abord : ses avis gardent leur numero.
        DuRegistre = new("EDI_BDF_RCS", "AvisBanqueFrance", "DBDRC_ID_DBDRC", Sous("DBDRC_",
        [
            ("ID_DBDRC", "Id"), ("NUM_GESTION", "NumeroGestion"), ("NUM_SIREN", "Siren"), ("CODE_PROCESSUS", "CodeProcessus"), ("ETAT", "Etat"), ("ID_TRANSMISSION", "NumeroFichier"), ("AVIS", "Texte"), ("DATE_ENVOI", "EnvoyeLe"),
        ]))
        {
            EstUneSource = true, Filtre = "f.Nature = N'Rcs'", Complements = [new("", "Nature", Conversion.Constante(Registre)), Dossier], Jointure = LeDossier("DBDRC_NUM_GESTION"), Liens = ["IdDossier"],
            Visees = new() { ["IdDossier"] = "DOSSIER_RCS" },
            Conversions = new()
            {
                ["DBDRC_NUM_GESTION"] = SansBlancs, ["DBDRC_NUM_SIREN"] = SansBlancs,
                ["DBDRC_ETAT"] = new("l'etat en toutes lettres (eEtatTraitement)", "CASE {0} WHEN '1' THEN N'ATraiter' WHEN '2' THEN N'AEnvoyer' WHEN '3' THEN N'Envoye' WHEN '1Z' THEN N'Ecarte' WHEN '2Z' THEN N'Ecarte' END"),
            },
        },

        DuTribunal = new("EDI_BDF", "AvisBanqueFrance", "EDIBDF_ID_EDIBDF", Sous("EDIBDF_",
        [
            ("NUMFICHIER", "NumeroFichier"), ("DATE_INSERTION_DANS_FICHIER", "EnvoyeLe"), ("DATE_INSERTION_TABLE", "CreeLe"), ("NUM_GESTION", "NumeroGestion"), ("TYPE_ENTITE", "TypeEntite"), ("NUM_SIREN", "Siren"),
            ("CODE_JGT_BDF", "CodeJugement"), ("DATE_EFFET_JGT", "DateEffet"), ("DATE_ECH_JGT", "DateEcheance"), ("DATE_CESS_PAIEMENT", "DateCessationPaiement"), ("NUM_PC", "NumeroProcedure"), ("CODE_ACTION", "EstAnnulation"),
            ("NARRATIF_JGT", "Texte"), ("CODE_EVE_PRO_RIG", "TypeEvenement"),
        ]))
        {
            EstUneSource = true, Filtre = "f.Nature = N'Jugement'", Liens = ["IdDossier", "IdProcedure", "TypeEvenement"], Visees = new() { ["IdDossier"] = "DOSSIER_RCS" },
            Complements =
            [
                new("", "Nature", Conversion.Constante(Jugement)), Dossier, new("", "IdProcedure", new Conversion("la procedure de ce numero", "prc.Id")),
                new("EDIBDF_NUMFICHIER", "Etat", new Conversion("envoye des qu'un fichier le porte", "CASE WHEN {0} IS NULL THEN N'AEnvoyer' ELSE N'Envoye' END")),
            ],
            Jointure = LeDossier("EDIBDF_NUM_GESTION") + " LEFT JOIN (SELECT MIN(pcx.PRCLL_ID_PRCLL) AS Id, pcx.PRCLL_NUM_PC AS Numero FROM dbo.PROCEDURE_COLLECTIVE AS pcx GROUP BY pcx.PRCLL_NUM_PC) AS prc ON prc.Numero = EDIBDF_NUM_PC",
            Conversions = new()
            {
                ["EDIBDF_NUM_GESTION"] = Conversion.VideEnNull, ["EDIBDF_TYPE_ENTITE"] = Conversion.VideEnNull, ["EDIBDF_NUM_SIREN"] = Conversion.VideEnNull, ["EDIBDF_CODE_JGT_BDF"] = Conversion.VideEnNull,
                ["EDIBDF_CODE_EVE_PRO_RIG"] = Conversion.VideEnNull, ["EDIBDF_DATE_EFFET_JGT"] = Conversion.JourSeul, ["EDIBDF_DATE_ECH_JGT"] = Conversion.JourSeul, ["EDIBDF_DATE_CESS_PAIEMENT"] = Conversion.JourSeul,
                ["EDIBDF_CODE_ACTION"] = new("« A » annule, « C » cree", "CAST(CASE {0} WHEN 'A' THEN 1 WHEN 'C' THEN 0 END AS bit)"),
            },
        },

        Mention = new("EDI_MOF", "MentionTransmise", "EDIMOF_ID_EDIMOF", Sous("EDIMOF_",
        [
            ("ID_EDIMOF", "Id"), ("NUM_PC", "NumeroProcedure"), ("NUM_GESTION", "NumeroGestion"), ("ID_EVEPRO", "IdEvenement"), ("CODE_EVE_PRO", "TypeEvenement"), ("DATE_EFFET", "DateEffet"), ("TYPE_MOF", "TypeMention"),
            ("TEXTE_MOF", "Texte"), ("XML_GENERE", "EstInscrite"), ("DATE_JUGEMENT", "DateJugement"), ("DUREE_MENTION", "DureeMois"), ("EP_SUPPRIME", "EstEvenementSupprime"), ("DATE_EXTRACTION", "InscriteLe"), ("ID_DMTNTF", "IdNotification"),
        ]))
        {
            Complements = [Dossier], Liens = ["IdEvenement", "IdDossier", "TypeEvenement", "IdNotification"], Visees = new() { ["IdDossier"] = "DOSSIER_RCS", ["IdNotification"] = "DEMAT_NOTIF" },
            Jointure = LeDossier("EDIMOF_NUM_GESTION") + " LEFT JOIN (SELECT evx.EVNPR_ID_EVNPR AS Id FROM dbo.EVENEMENT_PROCEDURE AS evx) AS evn ON evn.Id = EDIMOF_ID_EVEPRO",
            Conversions = new()
            {
                ["EDIMOF_ID_EVEPRO"] = Clients.SiConnu("evn", "l'evenement, s'il n'est pas supprime"), ["EDIMOF_DATE_EFFET"] = Conversion.JourSeul, ["EDIMOF_DATE_JUGEMENT"] = Conversion.JourSeul,
                ["EDIMOF_DUREE_MENTION"] = new("en mois", "TRY_CONVERT(int, NULLIF({0}, ''))") { Vides = "{0} = ''" },
            },
            Ecartees = EcartsDeListe.Ecarter("EDIMOF_", ("controle a la main arrete en 2007 : une seule note, sur 41 066 mentions", "VERIF_MO VERIF_MO_INFOS")),
        },

        Bris = new("BRIS_NOTIF", "NotificationBris", "BRSNTF_ID_BRSNTF", Sous("BRSNTF_",
        [
            ("ID_BRSNTF", "Id"), ("DATE_CREATION", "RecueLe"), ("ETAT_TRAITEMENT", "Etat"), ("IDENTIFIANT_BRIS", "IdentifiantBris"), ("TYPE_FORMALITE", "TypeFormalite"), ("GUID_BRIS_PDF", "GuidDocument"), ("ID_DMND", "IdDemande"),
            ("CODE_ETAT_TRAITEMENT", "Resultat"), ("MOTIF_REJET", "MotifRejet"),
        ]))
        {
            Liens = ["IdDemande"], EstRecente = true,
            Conversions = new() { ["BRSNTF_ETAT_TRAITEMENT"] = new("l'etat en toutes lettres (DEMAT_ETAT)", "CASE {0} WHEN '1' THEN N'Recue' WHEN '2' THEN N'Traitee' WHEN '3' THEN N'Repondue' WHEN '8' THEN N'EnErreur' END") },
            // La requete de l'alerte 191 de RIG v2 cherche le code : il se rend tel quel a qui lit la table sous ses noms V2.
            Rendues = new() { ["BRSNTF_ETAT_TRAITEMENT"] = "CASE f.Etat WHEN N'Recue' THEN '1' WHEN N'Traitee' THEN '2' WHEN N'Repondue' THEN '3' WHEN N'EnErreur' THEN '8' END" },
            Ecartees = EcartsDeListe.Ecarter("BRSNTF_", ("vide partout : RIG v2 ne l'a jamais ecrite", "DATE_TRAITEMENT_RIG")),
        };

    /// <summary>Les codes d'evenement que seuls un avis ou une mention portent.</summary>
    internal static readonly CodePorte[] Evenements = [new("EDI_BDF", "EDIBDF_CODE_EVE_PRO_RIG", "EDIBDF_CODE_EVE_PRO_RIG <> ''"), new("EDI_MOF", "EDIMOF_CODE_EVE_PRO", "EDIMOF_CODE_EVE_PRO <> ''")];

    /// <summary>Ce que <see cref="ModeleNeuf"/> en garde.</summary>
    public static readonly Recommandes.Table[] Tables = [DuRegistre, DuTribunal, Mention, Bris];
}

public sealed class ReglesBanqueDeFrance : IReglesImport
{
    public string Domaine => Recommandes.Schema;

    public IEnumerable<TableImport> Tables => BanqueDeFrance.Tables.Select(t => t.Regle());
}
