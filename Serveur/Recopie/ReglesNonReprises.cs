namespace RigV3.Serveur.Recopie;

/// <summary>
/// LES TABLES MORTES DE RIG v2 : regle DEFINITIVE « non reprise » (lot 5 du plan-72560f4a, 19/12/2026). Le transfert ne les copie
/// pas ; sa ligne de rapport dit combien de lignes restent dans la V2, et pourquoi (RegleTable.NonReprise, MoteurTransfert).
///
/// Une table est ici seulement si TOUT ce qui suit est vrai, mesure le 19/12/2026 (rejouable : docs/reconstruction/couverture-v2/
/// reprise.md, section « Lot 5 ») :
///  - aucun code de la V3 ne la nomme (ce depot entier, documentation et bancs compris ; et D:\RIG-V3) ;
///  - aucun code de la V2 ne s'en sert : ni les sources D:\RigApplication\Source (dernier commit du 31/08/2026 ; recherche au mot
///    entier, sans casse, hors la definition de la table elle-meme), ni les 917 procedures, vues, fonctions et declencheurs de
///    RIG_DEV (sys.sql_modules) ;
///  - elle n'est pas une table de codes (aucune colonne R_..._VALEUR) : la fiche du dossier lit celles-la sans les nommer ;
///  - aucune cle etrangere ni aucun declencheur ne la relie a une autre table ;
///  - elle est FIGEE sur RIG_DEV : creee avant le 31/08/2026 (le code de la V2 lu est d'apres), et aucune ecriture depuis le
///    demarrage du serveur le 15/07/2026 (sys.dm_db_index_usage_stats.last_user_update), sinon le seul jour de sa creation.
/// Les tables mortes creees APRES le 31/08/2026 (AIRM_SYNTHESE_RNE, BODACC_AUTO_ERREUR, INSEE_RADIATION_AE_JUILLET,
/// INSEE_RADIATION_AE_JUIN_2026, TEST_WI256_ANNONCES_INVALIDES) ne sont pas ici : le code de la V2 qui pourrait s'en servir est
/// plus recent que les sources lues ; elles restent provisoires.
/// Une table « non reprise » est FACULTATIVE : une base qui ne l'a pas n'a rien a perdre. Si une story en a besoin un jour, elle
/// REMPLACE sa ligne ici par sa regle.
/// </summary>
internal sealed class ReglesNonReprises : IReglesTransfert
{
    public const string Story = "REC-001";

    public IEnumerable<RegleTable> Regles => Mortes.Select(m => RegleTable.NonReprise(m.Table, Story, m.Preuve));

    /// <summary>« figee sur RIG_DEV (N lignes, creee le X, aucune ecriture depuis le 15/07/2026) ; aucun code V2 ni V3 ne s'en sert ».</summary>
    private static string Figee(long lignes, string creee, string? ecrite = null, string? v2 = null)
        => $"table morte : figee sur RIG_DEV ({lignes} lignes, creee le {creee}, " +
           (ecrite is null ? "aucune ecriture depuis le 15/07/2026" : $"ecrite le seul jour de sa creation ({ecrite})") +
           $") ; aucun code V2 ni V3 ne s'en sert{(v2 is null ? "" : $" ({v2})")} (lot 5 plan-72560f4a, reprise.md)";

    private const string DefinitionSeule = "dans la V2, seulement sa definition : RigDatabase\\dbo\\Tables, RigDatabase.sqlproj";

    internal static readonly (string Table, string Preuve)[] Mortes =
    [
        // Listes de codes de 2001 a 2006.
        ("CODE_ARTICLES", Figee(815, "2001-10-17")),
        ("NAF2003", Figee(1602, "2006-09-03")),
        ("REF_ARRIVEE_MODE", Figee(6, "2001-10-17")),
        ("REF_CASE_COURRIER", Figee(7, "2001-10-17")),
        ("REF_HF_ETAT", Figee(4, "2001-10-17")),
        ("REF_HF_TYPE", Figee(4, "2001-10-17")),
        ("REF_PROFESSION_CODE", Figee(7, "2001-10-17", v2: DefinitionSeule)),
        ("REF_RETOUR_MODE", Figee(7, "2001-10-17", v2: DefinitionSeule)),
        ("REF_RETOUR_MOTIF", Figee(4, "2001-10-17")),
        ("situer_autre_x", Figee(173434, "2001-10-17")),
        // Dictionnaires de 2002.
        ("DICO_VAX", Figee(229, "2002-07-10")),
        ("DICO_XML", Figee(230, "2002-07-10")),
        // Tables RETRO_GJ* de 2003-2004.
        ("RETRO_GJMOD", Figee(1714329, "2003-09-01")),
        ("RETRO_GJMOTPC", Figee(562107, "2003-09-01")),
        ("RETRO_GJPARTI", Figee(451535, "2003-09-01")),
        ("RETRO_GJPC", Figee(50108, "2003-09-01")),
        ("RETRO_GJROLE", Figee(137940, "2004-05-17", v2: "dans la V2, seulement une ligne en commentaire : CPP\\EXE\\dumpBD\\dumpBD.cpp:609")),
        // Sauvegardes ponctuelles faites sur RIG_DEV (nom date, ou suffixe _BACKUP).
        ("GTPE_RIGDEV_BAK_20260824_163853", Figee(5, "2026-08-24")),
        ("GTPF_RIGDEV_BAK_20260824_163853", Figee(14, "2026-08-24")),
        ("ZZ_CLAUDE_TPG_DEM_BACKUP", Figee(1, "2026-07-29", ecrite: "2026-07-29")),
        ("ZZ_CLAUDE_TPG_ECR_BACKUP", Figee(542, "2026-07-29", ecrite: "2026-07-29")),
        ("ZZ_CLAUDE_TPG_FREE_BACKUP", Figee(682, "2026-07-29", ecrite: "2026-07-29")),
        ("ZZ_CLAUDE_TPG_PC_BACKUP", Figee(20, "2026-07-29", ecrite: "2026-07-29")),
    ];
}
