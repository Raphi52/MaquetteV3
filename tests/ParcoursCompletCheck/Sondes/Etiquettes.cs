using System.Text;
using RigV3Desktop.Pont;

namespace ParcoursCompletCheck;

/// <summary>
/// « Étiquettes des déclarations » (PROC_RETIQ1, Pont/EcranEtiquettes.cs), écran NEUF de la V3 (TRA-014, lot 37 du plan-78e3a1ea, 22/12/2026) :
/// RETIQ1 de RIG v2, une étiquette par inscription au RCS d'un jour, la planche PDF produite par le serveur (RoutesCourriers.Etiquettes, moteur
/// commun des documents). Le détail (contenu de chaque étiquette, deux par ligne, droits JREG et RETIQ1, « Aucun élément trouvé ») est prouvé par
/// tests/TransverseCourriersCheck (TRA-014 CA01 à CA07) ; ici, le parcours par le pont.
///
/// LE JEU : la fonction RETIQ1 donnée à tous les rôles du banc ; les colonnes de v2.INSCRIPTION_RCS et v2.TYPE_INS_RCS que la planche lit, créées si
/// aucun jeu ne les a posées. Trois inscriptions du 31/12/1999 (identifiants 3 700 001 à 3 700 003, rang du lot), posées par le geste.
/// LE GESTE : ÉDITER la planche du 31/12/1999 par le pont, la relire (autant d'étiquettes que la base a d'inscriptions ce jour-là, un vrai PDF,
/// rien d'écrit au journal) ; jumeau refusé joué d'abord : un jour sans inscription, « Aucun élément trouvé » de RIG v2, aucune planche.
/// </summary>
public sealed class SondeEtiquettes : ISondeEcran
{
    private const string Jour = "1999-12-31", JourVide = "1999-12-30";

    public string Code => EcranEtiquettes.Code;

    /// <summary>La fonction RETIQ1 donnée à TOUS les rôles de la base ; rend le nombre de rôles qui ne l'ont pas (0).</summary>
    private const string Droits = """
        INSERT INTO soc.Fonction (Code, Libelle, TypeV2)
        SELECT 'RETIQ1', 'Edition des étiquettes des inscriptions du RCS', 'PROCVB6' WHERE NOT EXISTS (SELECT 1 FROM soc.Fonction f WHERE f.Code = 'RETIQ1');
        INSERT INTO soc.RoleFonction (Role, Fonction) SELECT r.Nom, 'RETIQ1' FROM soc.Role AS r
        WHERE NOT EXISTS (SELECT 1 FROM soc.RoleFonction AS x WHERE x.Role = r.Nom AND x.Fonction = 'RETIQ1');
        SELECT COUNT(*) FROM soc.Role AS r WHERE NOT EXISTS (SELECT 1 FROM soc.RoleFonction AS x WHERE x.Role = r.Nom AND x.Fonction = 'RETIQ1');
        """;

    public string? Jeu => """
        INSERT INTO soc.Fonction (Code, Libelle, TypeV2)
        SELECT 'RETIQ1', 'Edition des étiquettes des inscriptions du RCS', 'PROCVB6' WHERE NOT EXISTS (SELECT 1 FROM soc.Fonction f WHERE f.Code = 'RETIQ1');
        INSERT INTO soc.RoleFonction (Role, Fonction) SELECT r.Nom, 'RETIQ1' FROM soc.Role AS r
        WHERE NOT EXISTS (SELECT 1 FROM soc.RoleFonction AS x WHERE x.Role = r.Nom AND x.Fonction = 'RETIQ1');
        IF OBJECT_ID(N'v2.INSCRIPTION_RCS') IS NULL CREATE TABLE v2.INSCRIPTION_RCS (INSRC_ID_INSRC int NOT NULL PRIMARY KEY);
        IF COL_LENGTH('v2.INSCRIPTION_RCS', 'INSRC_NUM_CHRONO') IS NULL ALTER TABLE v2.INSCRIPTION_RCS ADD INSRC_NUM_CHRONO varchar(12) NULL;
        IF COL_LENGTH('v2.INSCRIPTION_RCS', 'INSRC_TYPE_INS_RCS') IS NULL ALTER TABLE v2.INSCRIPTION_RCS ADD INSRC_TYPE_INS_RCS varchar(1) NULL;
        IF COL_LENGTH('v2.INSCRIPTION_RCS', 'INSRC_DATE_FORMALITE') IS NULL ALTER TABLE v2.INSCRIPTION_RCS ADD INSRC_DATE_FORMALITE datetime NULL;
        IF OBJECT_ID(N'v2.TYPE_INS_RCS') IS NULL
            CREATE TABLE v2.TYPE_INS_RCS (R_TYPEINSRCS_VALEUR varchar(10) NOT NULL PRIMARY KEY, R_TYPEINSRCS_SIMPLIFIE_EDIT varchar(255) NULL);
        IF COL_LENGTH('v2.TYPE_INS_RCS', 'R_TYPEINSRCS_SIMPLIFIE_EDIT') IS NULL ALTER TABLE v2.TYPE_INS_RCS ADD R_TYPEINSRCS_SIMPLIFIE_EDIT varchar(255) NULL;
        """;

    /// <summary>Les inscriptions du jour de la sonde (un lot a part, apres les colonnes ajoutees par le Jeu).</summary>
    private const string Inscriptions = """
        INSERT INTO v2.INSCRIPTION_RCS (INSRC_ID_INSRC, INSRC_NUM_CHRONO, INSRC_TYPE_INS_RCS, INSRC_DATE_FORMALITE)
        SELECT v.Id, v.Chrono, 'M', v.Le FROM (VALUES (3700001, 'S99/000001', CONVERT(datetime, '19991231 09:00')),
            (3700002, 'S99/000002', CONVERT(datetime, '19991231 10:30')), (3700003, 'S99/000003', CONVERT(datetime, '19991231 17:45'))) v (Id, Chrono, Le)
        WHERE NOT EXISTS (SELECT 1 FROM v2.INSCRIPTION_RCS AS i WHERE i.INSRC_ID_INSRC = v.Id);
        """;

    private static string Compte(string jour) => $"""
        SELECT COUNT(*) FROM v2.INSCRIPTION_RCS
        WHERE INSRC_DATE_FORMALITE >= '{jour.Replace("-", "")}' AND INSRC_DATE_FORMALITE < DATEADD(day, 1, '{jour.Replace("-", "")}')
        """;

    public async Task<PreuveSonde> GesteAsync(ContexteSonde c)
    {
        if (await c.Valeur(Droits) != "0" || await c.Commune(Droits) != "0")
            return new(false, false, "la fonction RETIQ1 ne se donne pas aux rôles du banc (base du greffe, base commune)");
        await c.Sql(Inscriptions);
        var lue = await EcranEtiquettes.LireAsync(c.Client, c.Greffe);
        if (lue is not { Mode: EcranEtiquettes.Serveur, Refus: null })
            return new(false, false, $"l'écran ne lit pas le droit de l'agent : {lue.Mode} « {lue.Message} », refus « {lue.Refus} »");

        // Jumeau refusé : un jour sans inscription, le message de RIG v2, aucune planche, rien d'écrit.
        var journalAvant = await c.Journal();
        var vide = await EcranEtiquettes.EditerAsync(c.Client, c.Greffe, JourVide);
        if (await c.Valeur(Compte(JourVide)) != "0" || vide is not { Mode: EcranEtiquettes.Rejete, Planche: null }
            || vide.Message?.Contains("Aucun élément trouvé", StringComparison.Ordinal) != true)
            return new(false, false, $"jumeau : le {JourVide}, sans inscription : {vide.Mode} « {vide.Message} »");

        var attendues = int.Parse(await c.Valeur(Compte(Jour)), System.Globalization.CultureInfo.InvariantCulture);
        var editee = await EcranEtiquettes.EditerAsync(c.Client, c.Greffe, Jour);
        if (editee is not { Mode: EcranEtiquettes.Serveur, Planche: { } planche })
            return new(false, false, $"Éditer les étiquettes du {Jour} : {editee.Mode} « {editee.Message} »");
        var pdf = planche.Pdf.Length > 4 && Encoding.ASCII.GetString(planche.Pdf, 0, 4) == "%PDF";
        var journal = await c.Journal();
        return planche.Etiquettes == attendues && attendues >= 3 && planche.Pages >= 1 && pdf && journal == journalAvant
            ? new(true, true, $"Planche du {Jour} éditée par le pont : {EcranEtiquettes.Nombre(planche.Etiquettes)} (la base en a {attendues} ce jour-là), "
                              + $"{planche.Pages} page(s), {planche.Fichier} ({planche.Pdf.Length} octets, un PDF), journal inchangé ({journal}). Refusé d'abord : "
                              + $"le {JourVide}, « {vide.Message} »")
            : new(true, false, $"planche rendue, mais {planche.Etiquettes} étiquette(s) pour {attendues} inscription(s), PDF {pdf}, journal {journalAvant} -> {journal}");
    }
}
