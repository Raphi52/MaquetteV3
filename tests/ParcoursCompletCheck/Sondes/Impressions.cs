using RigV3Desktop.Pont;

namespace ParcoursCompletCheck;

/// <summary>
/// « Impressions » (PROC_IMPRESSIONS, Pont/EcranImpressions.cs), écran NEUF de la V3 (lot 13 du plan-78e3a1ea, 21/12/2026) : accumuler des
/// documents dans une file et l'imprimer en une fois (SED-004), les lots et leur relance (SED-005), les imprimantes du greffe et les noms que
/// les documents utilisent (SED-006), les impressions retenues sur l'imprimante partagée (SED-007). Le détail (impression en une fois par le
/// moteur commun sur l'imprimante simulée, groupe en erreur puis relancé, retenue et libération PaperCut, droits de RIG v2) est prouvé par
/// tests/EditionsImpressionCheck ; ici, le parcours par le pont, sans rien envoyer à une imprimante.
///
/// LE JEU : les quatre fonctions de RIG v2 de l'écran (EDT_DIFF, RELANCELOT, IMP_WIN, PROC_PAPERCUT) données aux rôles du banc ; les tables des
/// imprimantes du greffe (v2.IMPRIMANTE_EDITION, v2.TAG_POSTSCRIPT, aux types de RIG_DEV) créées si aucun jeu ne les a posées. Les files et les
/// lots sont ceux des jeux (PROC_EDT_DIFF.sql).
/// LE GESTE : DÉCLARER une imprimante par le pont, la relire dans la partie « Imprimantes », puis la retirer ; jumeau refusé joué d'abord : la
/// déclarer sans imprimante physique -- le refus de RIG v2, rien d'écrit (journal inchangé).
/// </summary>
public sealed class SondeImpressions : ISondeEcran
{
    private const string Nom = "IMP_SONDE_IMPRESSIONS";

    public string Code => EcranImpressions.Code;

    /// <summary>Les fonctions de l'écran données à TOUS les rôles de la base ; rend les rôles à qui il en manque une (0).</summary>
    private const string Droits = """
        INSERT INTO soc.Fonction (Code, Libelle, TypeV2)
        SELECT v.Code, v.Libelle, 'DLL' FROM (VALUES ('EDT_DIFF', 'Éditions différées'), ('RELANCELOT', 'Relancer un lot'), ('IMP_WIN', 'Imprimantes du greffe'),
            ('PROC_PAPERCUT', 'File d''impression')) v (Code, Libelle) WHERE NOT EXISTS (SELECT 1 FROM soc.Fonction f WHERE f.Code = v.Code);
        INSERT INTO soc.RoleFonction (Role, Fonction) SELECT r.Nom, f.Code FROM soc.Role AS r
        CROSS JOIN (VALUES ('EDT_DIFF'), ('RELANCELOT'), ('IMP_WIN'), ('PROC_PAPERCUT')) f (Code)
        WHERE NOT EXISTS (SELECT 1 FROM soc.RoleFonction AS x WHERE x.Role = r.Nom AND x.Fonction = f.Code);
        """ + Manque;

    /// <summary>Le nombre de roles a qui il manque une des quatre fonctions (0 attendu).</summary>
    private const string Manque = """
        SELECT COUNT(*) FROM soc.Role AS r CROSS JOIN (VALUES ('EDT_DIFF'), ('RELANCELOT'), ('IMP_WIN'), ('PROC_PAPERCUT')) f (Code)
        WHERE NOT EXISTS (SELECT 1 FROM soc.RoleFonction AS x WHERE x.Role = r.Nom AND x.Fonction = f.Code)
        """;

    public string? Jeu => """
        INSERT INTO soc.Fonction (Code, Libelle, TypeV2)
        SELECT v.Code, v.Libelle, 'DLL' FROM (VALUES ('EDT_DIFF', 'Éditions différées'), ('RELANCELOT', 'Relancer un lot'), ('IMP_WIN', 'Imprimantes du greffe'),
            ('PROC_PAPERCUT', 'File d''impression')) v (Code, Libelle) WHERE NOT EXISTS (SELECT 1 FROM soc.Fonction f WHERE f.Code = v.Code);
        INSERT INTO soc.RoleFonction (Role, Fonction) SELECT r.Nom, f.Code FROM soc.Role AS r
        CROSS JOIN (VALUES ('EDT_DIFF'), ('RELANCELOT'), ('IMP_WIN'), ('PROC_PAPERCUT')) f (Code)
        WHERE NOT EXISTS (SELECT 1 FROM soc.RoleFonction AS x WHERE x.Role = r.Nom AND x.Fonction = f.Code);
        IF OBJECT_ID(N'v2.IMPRIMANTE_EDITION') IS NULL
            CREATE TABLE v2.IMPRIMANTE_EDITION (IMPED_NOM_LOGIQUE varchar(255) NOT NULL PRIMARY KEY, IMPED_NOM_PHYSIQUE varchar(255) NULL,
                IMPED_ONLY_AMITEL bit NOT NULL DEFAULT 0);
        IF OBJECT_ID(N'v2.TAG_POSTSCRIPT') IS NULL
            CREATE TABLE v2.TAG_POSTSCRIPT (TAGPS_NOM_TAG varchar(255) NOT NULL, TAGPS_NOM_IMPRIMANTE varchar(255) NOT NULL,
                TAGPS_CHAINE_POSTSCRIPT varchar(max) NULL, TAGPS_BAC_MANUEL bit NOT NULL DEFAULT 0, PRIMARY KEY (TAGPS_NOM_TAG, TAGPS_NOM_IMPRIMANTE));
        """;

    public async Task<PreuveSonde> GesteAsync(ContexteSonde c)
    {
        await c.Sql(Droits);
        if (await c.Valeur(Manque) != "0" || await c.Commune(Droits) != "0")
            return new(false, false, "les fonctions de l'écran ne se donnent pas aux rôles du banc (base du greffe, base commune)");
        var lue = await EcranImpressions.LireAsync(c.Client, c.Greffe);
        if (lue is not { Mode: EcranImpressions.Serveur } || lue.Imprimantes.Valeur is null || lue.Files.Mode != EcranImpressions.Serveur
            || lue.Lots.Mode != EcranImpressions.Serveur || lue.Attente.Mode != EcranImpressions.Serveur)
            return new(false, false, $"l'écran ne lit pas ses quatre parties : {lue.Mode} « {lue.Message} » ; files {lue.Files.Mode} « {lue.Files.Message} », "
                                     + $"lots {lue.Lots.Mode} « {lue.Lots.Message} », imprimantes {lue.Imprimantes.Mode} « {lue.Imprimantes.Message} », en attente {lue.Attente.Mode}");

        // Jumeau refusé : sans imprimante physique, RIG v2 refuse (MetierObligatoire), rien d'écrit.
        var journalAvant = await c.Journal();
        var refuse = await EcranImpressions.AgirAsync(c.Client, c.Greffe, new GesteImpressionsVue(EcranImpressions.Declarer, Nom: Nom, Physique: ""));
        if (refuse.Fait || !refuse.Message.Contains("obligatoire", StringComparison.Ordinal) || await c.Journal() != journalAvant)
            return new(false, false, $"jumeau : déclarer sans imprimante physique : « {refuse.Message} », journal {journalAvant} -> {await c.Journal()}");

        var declare = await EcranImpressions.AgirAsync(c.Client, c.Greffe, new GesteImpressionsVue(EcranImpressions.Declarer, Nom: Nom, Physique: "SONDE-1"));
        if (!declare.Fait) return new(false, false, $"Déclarer {Nom} : refusé « {declare.Message} »");
        var relue = await EcranImpressions.LireAsync(c.Client, c.Greffe);
        if (relue.Imprimantes.Valeur?.Imprimantes.FirstOrDefault(i => i.Nom == Nom) is not { Physique: "SONDE-1" } imprimante)
            return new(true, false, $"déclarée (« {declare.Message} »), mais la partie « Imprimantes » ne la relit pas");
        var retire = await EcranImpressions.AgirAsync(c.Client, c.Greffe, new GesteImpressionsVue(EcranImpressions.SupprimerImprimante, Nom: Nom));
        return retire.Fait
            ? new(true, true, $"Imprimante {Nom} déclarée par le pont (« {declare.Message} », relue : {imprimante.Physique}, {string.Join(", ", imprimante.TypesPapier)}), "
                              + $"puis retirée (« {retire.Message} »). Refusé d'abord : sans imprimante physique, « {refuse.Message} », rien d'écrit")
            : new(true, false, $"déclarée et relue, mais la suppression est refusée : « {retire.Message} »");
    }
}
