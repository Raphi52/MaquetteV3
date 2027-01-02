using System.Globalization;
using System.Net.Http.Json;
using System.Text;
using System.Text.RegularExpressions;
using Microsoft.Data.SqlClient;
using RigV3.Contrats.EcransGeneres;

namespace RigV3.Repetition;

/// <summary>
/// REJOUER UNE VRAIE MODIFICATION DE RIG v2 (MB1, MD1) DANS LA V3 (lot 4 du plan-9ec7f16d, 23/12/2026) : le jeu a soi porte le dossier d'APRES la
/// formalite. Il est donc remis dans son etat d'AVANT -- les dirigeants entres sont retires, ceux partis reviennent, l'ancien capital, l'ancienne
/// adresse et l'ancienne denomination se relisent dans le texte des mentions de RIG v2 --, la demande est reposee, la meme saisie est jouee par la
/// route du serveur, puis ce que l'action a ecrit des deux cotes est compare ligne a ligne, comme une immatriculation (RejouerFormalite.cs).
/// COMPARE : seulement les lignes de l'ACTION (un dossier a vecu depuis). Une table que la source n'a pas pour cette demande (facture, editions d'une
/// copie partielle) est dite « non comparee », jamais passee sous silence. Un evenement que l'outil ne sait pas defaire l'arrete.
/// LOT 1 DU PLAN-30d57fd7 (23/12/2026) : tous les evenements que l'ecran inscrit, la deuxieme action des beneficiaires, l'inscrit PM, les etablissements et leurs
/// activites, la facture, les editions et le detail de l'annonce. La source est la copie V2 du jeu a soi (JeuDeDemandes.cs), qui porte ces demandes entieres ; les
/// lignes du dossier reprennent leur etat d'avant a chaque rejeu (RemettreAsync) : la meme demande se rejoue autant de fois qu'on veut.
/// REPRISE DU MEME JOUR (24 demandes tirees au hasard par le chef) : les fonctions ajoutees (« C ») et les corrections internes (« X »), les representants des personnes morales,
/// l'occupation du siege et son domiciliataire, le pays, « 16 bis » et le cedex d'une adresse, MBEG, les mentions libres, les signalements de divergence. CE QUE L'OUTIL NE
/// REJOUE PAS EST UN ECART, compte comme tel ; une ligne que la V2 n'a pas aussi. Les beneficiaires ecrits le meme jour par une AUTRE demande (7005778, 7011120) ne sont pas a
/// celle-ci : sans declaration dans ses evenements, elle n'en a aucun. Une date de mise a jour posterieure a la validation vient d'une demande suivante (6982277, 6988425).
/// NE SE COMPARE PAS : les frais d'une reclamation (RCREJ), que la demande reposee n'a pas eue ; les tables BODACC, FACTURE en portent la note.
/// </summary>
internal static partial class RejouerFormalite
{
    private const string LesDirigeants = "(SELECT DRGNT_ID_DRGNT FROM {DIRIGEANT} WHERE DRGNT_ID_ACTRC = @a)", LesAnnonces = "(SELECT ACTRC_ID_BDCRC FROM {ACTION_RCS} WHERE ACTRC_ID_ACTRC = @a)",
                         LesEtablissements = "{ETABLISSEMENT} WHERE ETBLS_ID_DSRCS = @s AND (ETBLS_ID_ACTRC = @a OR ETBLS_ID_ACTRC_FIN = @a)",
                         BenefDuJour = "BENEF_ID_DSRCS = @s AND (BENEF_CREATE_DATE >= @j AND BENEF_CREATE_DATE < DATEADD(day, 1, @j) OR BENEF_DATE_MODIFICATION >= @j AND BENEF_DATE_MODIFICATION < DATEADD(day, 1, @j))";

    private static readonly Table[] TablesModification =
    [
        // L'ordre des evenements et des mentions est celui de la saisie de l'agent : ils se comparent par leur code.
        .. Tables.Select(t => t.Nom switch
        {
            "EVENEMENT_RCS" => t with { Ordre = "EVNRC_CODE_EVENEMENT_RCS, EVNRC_DATE_EFFET" }, "MENTION_OBSERVATION" or "OBSERVATION_RCS" => t with { Ordre = "MNTOB_CODE_MENTION" }, "ARTICLE_UTILISE" => t with { Ordre = "CASE WHEN CHARINDEX('-', ARTUT_CODE_ARTICLE) = 3 THEN SUBSTRING(ARTUT_CODE_ARTICLE, 4, 20) ELSE ARTUT_CODE_ARTICLE END, ARTUT_QUANTITE" }, _ => t,
        }).Where(t => t.Nom is "DEMANDE" or "ACTION_RCS" or "EVENEMENT_RCS" or "INSCRIPTION_RCS" or "DEPOT_RCS" or "ACTE_DEPOSE" or "MENTION_OBSERVATION" or "INSCRIT_PM" or "INSCRIT_PP"
            or "OBSERVATION_RCS" or "CAPITAL" or "BODACC" or "FACTURE" or "ARTICLE_UTILISE" or "LIGNE_EDITION"),
        Meme("DOSSIER_RCS", "DSSRC_ID_DSRCS = @s", "DSSRC_NUM_GESTION"),
        Meme("DIRIGEANT", "DRGNT_ID_ACTRC = @a", "DRGNT_SUPPRIME, DRGNT_FONCTION_DIRIGEANT, DRGNT_MODIF_DIRIGEANT_CFE, DRGNT_NUM_ORDRE, DRGNT_ID_ADRBS"),
        Meme("DIRIGEANT_PP", "DRGPP_ID_DRGNT IN " + LesDirigeants, "DRGPP_PATRONYME, DRGPP_PRENOMS_ETAT_CIVIL, DRGPP_ID_DRGPP"),
        Meme("DIRIGEANT_PM", "DRGPM_ID_DRGNT IN " + LesDirigeants, "DRGPM_DENOMINATION_USAGE, DRGPM_ID_DRGPM"),
        Meme("REPRESENTANT_PM", "RPPM_ID_DRGPM IN (SELECT DRGPM_ID_DRGPM FROM {DIRIGEANT_PM} JOIN {DIRIGEANT} ON DRGNT_ID_DRGNT = DRGPM_ID_DRGNT WHERE DRGNT_ID_ACTRC = @a AND DRGNT_MODIF_DIRIGEANT_CFE <> 'P')", "RPPM_NUM_ORDRE, RPPM_PATRONYME"),
        Meme("DIVERGENCE", "DIVER_ID_DSRCS = @s", "DIVER_ID_DIVER"),
        Meme("CASIER_JUDICIAIRE", "CSRJD_ID_ACTRC = @a", "CSRJD_PATRONYME, CSRJD_PRENOMS_ETAT_CIVIL"),
        Meme("ETABLISSEMENT", LesEtablissements[(LesEtablissements.IndexOf("WHERE", StringComparison.Ordinal) + 6)..], "ETBLS_TYPE_ADRESSE, ETBLS_ID_ETBLS"),
        // Le nom de domaine d'un etablissement : deux colonnes de sa ligne dans RIG v2, une ligne rcs.NomDomaine dans la V3.
        new("NOM_DOMAINE", "ETBLS_NOM_DOMAINE AS NOMDOM_NOM, ETBLS_ETAT_NOM_DOMAINE AS NOMDOM_ETAT FROM dbo.ETABLISSEMENT WHERE ETBLS_ID_DSRCS = @s AND (ETBLS_ID_ACTRC = @a OR ETBLS_ID_ACTRC_FIN = @a) AND ETBLS_NOM_DOMAINE <> ''",
            "n.Nom AS NOMDOM_NOM, n.Etat AS NOMDOM_ETAT FROM rcs.NomDomaine AS n JOIN rcs.Etablissement AS e ON e.Id = n.IdEtablissement WHERE e.IdDossier = @s AND (e.IdActionOuverture = @a OR e.IdActionFermeture = @a)", "1, 2"),
        Meme("ACTIVITE", $"ACTVT_ID_DSRCS = @s OR ACTVT_ID_ACTVT IN (SELECT ETBLS_ID_ACTVT FROM {LesEtablissements})", "ACTVT_ID_DSRCS, CONVERT(varchar(400), ACTVT_ACTIVITE_DECLAREE), ACTVT_ID_ACTVT"),
        Meme("BENEFICIAIRE_EFFECTIF", BenefDuJour, "BENEF_PATRONYME, BENEF_PRENOM_ETAT_CIVIL"),
        Meme("BEN_EFFEC_MODAL_CTRL", $"BENMC_ID_BENEF IN (SELECT BENEF_ID_BENEF FROM {{BENEFICIAIRE_EFFECTIF}} WHERE {BenefDuJour})", "BENMC_ID_BENEF"),
        Meme("ENTOURAGE", "ENTRG_ID_INSPM IN (SELECT INSPM_ID_INSPM FROM {INSCRIT_PM} WHERE INSPM_ID_DSRCS = @s) AND ENTRG_ROLE_ENTOURAGE IN ('ASU', 'FU', 'APA')", "ENTRG_ID_ENTRG"),
        .. TablesFonds,
        Meme("EXERCICE", "EXRCC_ID_DSRCS = @s", "EXRCC_DATE_CLOTURE"),
        Meme("HORS_RESSORT", "HRRSS_ID_DSRCS = @s", "HRRSS_SUPPRIME, HRRSS_CODE_GREFFE, HRRSS_ID_HRRSS"),
        Meme("BODACC_RCS_XML", "BDCRCX_ID_BDCRC IN " + LesAnnonces, "BDCRCX_ID_BDCRCX"),
        Meme("BODACC_RCS_XML_DET", "BDCRCXD_ID_BDCRCX IN (SELECT BDCRCX_ID_BDCRCX FROM {BODACC_RCS_XML} WHERE BDCRCX_ID_BDCRC IN " + LesAnnonces + ")", "CONVERT(varchar(400), BDCRCXD_ADMINISTRATION)"),
    ];

    /// <summary>L'intitule d'un acte depose que l'agent de RIG v2 a corrige (7 demandes sur 5 700 depuis le 01/09/2025) : un texte ressaisi, comme celui d'une mention.</summary>
    private const string Intitule = "intitulé d'un acte";

    private static readonly string[] SansDonnee = ["MSTA", "CPAR", "DONA", "DEVO", "PART", "APPO", "RMAND", "PERT", "RECP", "SUBST", "SUBRP", "RLUNI", "UNIRL", "NAGE", "PROR", "MORCA", "MORAP", "REPAC", "ATIT", "MORCE", "RACT", "MDAP", "RCAP", "ACAP", "EURO", "SCISS", "VENTE", "RESLG", "AESS", "MISSI"],
        AvecEtape = ["DSTE", "ASCI", "ASSO", "CAC", "DGIE", "MGIE", "DOMID", "RUEDI", "CAPI", "DENO", "TSSEP", "CESM", "DISS", "FORM", "MACTM", "SIGL", "EXER", "DURE", "PEXE", "TUPA", "OCDOM", "COLPM", "AACT", "SACT", "AACTS", "ENSE", "NOCOM", "SNCOM",
                     "MDDA", "RUE", "TETS", "TSSM", "OETSC", "FETS", "DACR", "MBE", "MBEG", "BEFH", "BEF",
                     "DOMI", "RUEPP", "NUSA", "NOPA", "COLL", "CTEM", "TSPP", "NOCOP", "SNCOP", "NODET",
                     "OETSL", "OETSA", "AACT2", "SACTS", "ORIG", "MLGE", "MLOG", "TEPMH", "RUEN", "TEPPM", "OETSN", "FETSN", "TETSN", "DAN", .. FondsEtSocietes];

    /// <summary>Les evenements qui portent les personnes d'un dossier ; DGIE et MGIE, ceux d'un groupement.</summary>
    private static readonly string[] DesPersonnes = ["DSTE", "ASCI", "ASSO", "CAC", "DGIE", "MGIE"];

    /// <summary>Les tables d'un dossier que l'ecran modifie, une table visee avant celle qui la vise. Une ligne de RIG v2 s'y decoupe (qui il est, ce qu'il fait) : elles ne se relisent pas dans la
    /// copie V2, mais dans la photo prise au premier rejeu du dossier (schema « rejeu » de SA copie V3).</summary>
    private static readonly (string Table, string Cle, string Filtre)[] LignesNeuves =
    [
        ("Identite", "Id", "IdPersonne IN (SELECT i.IdPersonne FROM rcs.Identite AS i WHERE i.Id IN (SELECT IdIdentite FROM rcs.Dossier WHERE Id = @s UNION SELECT IdIdentite FROM rcs.DossierMorale WHERE IdDossier = @s UNION SELECT IdIdentite FROM rcs.DossierPhysique WHERE IdDossier = @s UNION SELECT IdIdentite FROM rcs.Dirigeant WHERE IdDossier = @s))"), ("Dossier", "Id", "Id = @s"),
        ("DossierMorale", "IdDossier", "IdDossier = @s"), ("DossierPhysique", "IdDossier", "IdDossier = @s"), ("Dirigeant", "Id", "IdDossier = @s"), ("RepresentantPermanent", "Id", "IdDirigeant IN (SELECT Id FROM rcs.Dirigeant WHERE IdDossier = @s)"),
        ("BeneficiaireEffectif", "Id", "IdDossier = @s"), ("BeneficiaireEffectifVersion", "Id", "IdBeneficiaireEffectif IN (SELECT Id FROM rcs.BeneficiaireEffectif WHERE IdDossier = @s)"),
        ("Etablissement", "Id", "IdDossier = @s"), ("Activite", "Id", "IdDossier = @s"), ("ConditionExercice", "Id", LeursLieux), ("Entourage", "Id", "IdDossier = @s"), ("NomDomaine", "Id", "IdDossier = @s"),
        ("OrigineFonds", "Id", LeursLieux), ("ImmatriculationExterieure", "Id", "IdDossier = @s"),
    ];

    private const string LeursLieux = "IdEtablissement IN (SELECT Id FROM rcs.Etablissement WHERE IdDossier = @s)";

    /// <summary>Le dossier de SA copie V3 redevient celui d'avant le premier rejeu : les lignes qu'un rejeu precedent a creees partent, celles qu'il a retirees reviennent, les autres reprennent leurs valeurs.</summary>
    private static async Task RemettreAsync(SqlConnection v2, SqlConnection v3, int dossier)
    {
        await ExecuterSqlAsync(v3, "IF SCHEMA_ID('rejeu') IS NULL EXEC ('CREATE SCHEMA rejeu')");
        foreach (var (table, _, _) in LignesNeuves)
            // fix-ok: la photo heritait du compteur automatique de Id (SELECT INTO le recopie), et l'INSERT qui la remplit etait refuse ; un UNION ALL ne le recopie pas.
            await ExecuterSqlAsync(v3, $"IF OBJECT_ID('rejeu.{table}') IS NULL SELECT TOP (0) 1 AS DossierRejoue, t.* INTO rejeu.{table} FROM rcs.{table} AS t UNION ALL SELECT TOP (0) 1, t.* FROM rcs.{table} AS t");
        // Une table photographiee depuis peu : les dossiers deja rejoues, qu'aucun rejeu n'y a encore changes, y entrent tels qu'ils sont.
        await ExecuterSqlAsync(v3, "IF NOT EXISTS (SELECT 1 FROM rejeu.ImmatriculationExterieure) INSERT INTO rejeu.ImmatriculationExterieure SELECT d.Id, t.* FROM rcs.ImmatriculationExterieure AS t JOIN rejeu.Dossier AS d ON d.Id = t.IdDossier");
        if ((await LireAsync(v3, "SELECT 1 AS n FROM rejeu.Dossier WHERE DossierRejoue = @s", ("@s", dossier))).Count == 0)
        {
            // Le dossier en dernier : une photo coupee en route se reprend.
            foreach (var (table, _, filtre) in LignesNeuves.OrderBy(l => l.Table == "Dossier"))
                await ExecuterSqlAsync(v3, $"DELETE FROM rejeu.{table} WHERE DossierRejoue = @s; INSERT INTO rejeu.{table} SELECT @s, t.* FROM rcs.{table} AS t WHERE {filtre}", ("@s", dossier));
        }
        else
        {
            await ExecuterSqlAsync(v3, $"""
                UPDATE rcs.BeneficiaireEffectif SET IdDirigeant = NULL WHERE IdDossier = @s;
                UPDATE v SET IdDirigeant = NULL FROM rcs.BeneficiaireEffectifVersion AS v JOIN rcs.BeneficiaireEffectif AS b ON b.Id = v.IdBeneficiaireEffectif WHERE b.IdDossier = @s;
                {string.Concat(LignesNeuves.SkipWhile(l => l.Table != "Etablissement").Reverse().Select(l => $"DELETE FROM rcs.{l.Table} WHERE {l.Filtre} AND Id NOT IN (SELECT Id FROM rejeu.{l.Table} WHERE DossierRejoue = @s);\n"))}
                DELETE FROM rcs.BeneficiaireEffectif WHERE IdDossier = @s AND Id NOT IN (SELECT Id FROM rejeu.BeneficiaireEffectif WHERE DossierRejoue = @s);
                DELETE FROM rcs.RepresentantPermanent WHERE IdDirigeant IN (SELECT Id FROM rcs.Dirigeant WHERE IdDossier = @s) AND Id NOT IN (SELECT Id FROM rejeu.RepresentantPermanent WHERE DossierRejoue = @s);
                DELETE FROM rcs.Dirigeant WHERE IdDossier = @s AND Id NOT IN (SELECT Id FROM rejeu.Dirigeant WHERE DossierRejoue = @s);
                UPDATE rcs.Identite SET EstCourante = 0 WHERE IdPersonne IN (SELECT IdPersonne FROM rejeu.Identite WHERE DossierRejoue = @s)
                """, ("@s", dossier));
            foreach (var (table, cle, _) in LignesNeuves)
            {
                var colonnes = await LireAsync(v3, "SELECT name, is_identity FROM sys.columns WHERE object_id = OBJECT_ID(@t) AND is_computed = 0", ("@t", "rcs." + table));
                var (noms, automatique) = (colonnes.Select(c => T(c, "name")).ToList(), colonnes.Any(c => Vrai(c["is_identity"])));
                await ExecuterSqlAsync(v3, $"""
                    UPDATE t SET {string.Join(", ", noms.Where(c => c != cle).Select(c => $"{c} = s.{c}"))} FROM rcs.{table} AS t JOIN rejeu.{table} AS s ON s.{cle} = t.{cle} WHERE s.DossierRejoue = @s;
                    {(automatique ? $"SET IDENTITY_INSERT rcs.{table} ON;" : "")}
                    INSERT INTO rcs.{table} ({string.Join(", ", noms)}) SELECT {string.Join(", ", noms)} FROM rejeu.{table} AS s WHERE s.DossierRejoue = @s AND NOT EXISTS (SELECT 1 FROM rcs.{table} AS t WHERE t.{cle} = s.{cle});
                    {(automatique ? $"SET IDENTITY_INSERT rcs.{table} OFF;" : "")}
                    """, ("@s", dossier));
            }
        }
        var d = (await LireAsync(v2, "SELECT * FROM dbo.DOSSIER_RCS WHERE DSSRC_ID_DSRCS = @s", ("@s", dossier))).Single();
        await ExecuterSqlAsync(v3, "UPDATE rcs.Dossier SET EtatDossier = @e, DateCessation = @c, DateFormaliteCessation = @f, DateRadiation = @r, EstSansActivite = @a WHERE Id = @s; DELETE FROM rcs.Mention WHERE IdDossier = @s AND IdV2 IS NULL",
            ("@e", d["DSSRC_ETAT_DOSSIER"]), ("@c", d["DSSRC_DATE_CESSATION"]), ("@f", d["DSSRC_DATE_FORMALITE_CESS"]), ("@r", d["DSSRC_DATE_RADIATION"]), ("@a", d.GetValueOrDefault("DSSRC_PROVISOIREMENT_SANS") ?? false), ("@s", dossier));
    }

    /// <summary>Les actions du dossier inscrites APRES celle qu'on rejoue : la copie porte le dossier d'aujourd'hui, elles n'existaient pas encore.</summary>
    private static HashSet<int> _suivantes = [];

    /// <summary>Le nom que la societe portait a la validation, quand une demande suivante l'a renommee (6801906) ; null : celui d'aujourd'hui.</summary>
    private static string? _nomDAlors;
    /// <summary>Une MB2 ou une MY : la societe est immatriculee ici a titre secondaire, ou un autre greffe la notifie.</summary>
    private static bool _secondaire;
    /// <summary>Les rangs que portent aujourd'hui les etablissements fermes du dossier.</summary>
    private static HashSet<int> _rangsFermes = [], _rangsPartis = [];
    /// <summary>La demande n'inscrit que des adresses confidentielles (et ses actes substitués) ; une demande suivante a fait entrer ou partir un dirigeant.</summary>
    private static bool _occultationSeule, _rangsMelanges, _arriveRouvert, _capitalCorrige;
    /// <summary>L'activite corrigee dans RIG v2 apres la validation : celle de la base aujourd'hui, et celle que l'agent avait saisie.</summary>
    private static (string Corrigee, string Saisie)? _activiteDAlors;
    private static string ActiviteDAlors(string activite) => _activiteDAlors is { } a && a.Corrigee == activite ? a.Saisie : activite;

    /// <summary>Defait dans SA copie V3 ce que ces actions ont fait des dirigeants, des etablissements et des beneficiaires : ceux qu'elles ont crees partent, ceux
    /// qu'elles ont fermes reviennent. Une ligne qu'elles ont seulement modifiee garde ses valeurs d'aujourd'hui.</summary>
    private static async Task<HashSet<int>> RemonterAsync(SqlConnection v2, SqlConnection v3, Dictionary<string, object?> d, int dossier)
    {
        var suivantes = (await LireAsync(v2, """
            SELECT a.ACTRC_ID_ACTRC AS n FROM dbo.ACTION_RCS AS a JOIN dbo.INSCRIPTION_RCS AS i ON i.INSRC_ID_INSRC = a.ACTRC_ID_INSRC
            WHERE a.ACTRC_ID_DSRCS = @s AND a.ACTRC_ID_ACTRC NOT IN (@a, ISNULL(@b, 0)) AND i.INSRC_DATE_FORMALITE > (SELECT MAX(j.INSRC_DATE_FORMALITE) FROM dbo.ACTION_RCS AS b JOIN dbo.INSCRIPTION_RCS AS j ON j.INSRC_ID_INSRC = b.ACTRC_ID_INSRC WHERE b.ACTRC_ID_ACTRC IN (@a, @b))
            """, ("@s", dossier), ("@a", d["DMND_ID_ACTRC"]), ("@b", d["DMND_ID_ACTION_2"] ?? 0))).Select(x => Convert.ToInt32(x["n"], CultureInfo.InvariantCulture)).ToHashSet();
        if (suivantes.Count > 0)
        {
            var ids = string.Join(", ", suivantes);
            foreach (var g in await LireAsync(v2, $"SELECT * FROM dbo.DIRIGEANT WHERE DRGNT_ID_DSRCS = @s AND DRGNT_ID_ACTRC IN ({ids})", ("@s", dossier)))
                if (T(g, "DRGNT_MODIF_DIRIGEANT_CFE") is "N" or "Z" or "C") await RetirerAsync(v3, Convert.ToInt32(g["DRGNT_ID_DRGNT"], CultureInfo.InvariantCulture));
                else if (T(g, "DRGNT_MODIF_DIRIGEANT_CFE") is "P" or "F") await RouvrirAsync(v3, Convert.ToInt32(g["DRGNT_ID_DRGNT"], CultureInfo.InvariantCulture));
            // La societe devenue unipersonnelle, ou l'inverse, par une demande suivante ne l'etait pas encore : l'annonce BODACC en depend (6884443).
            if ((await LireAsync(v2, $"SELECT TOP (1) EVNRC_CODE_EVENEMENT_RCS AS c FROM dbo.EVENEMENT_RCS WHERE EVNRC_CODE_EVENEMENT_RCS IN ('RLUNI', 'UNIRL') AND EVNRC_ID_ACTRC IN ({ids}) ORDER BY EVNRC_ID_ACTRC")).FirstOrDefault() is { } unique)
                await ExecuterSqlAsync(v3, "UPDATE rcs.DossierMorale SET EstAssocieUnique = @u, PublicationBodacc = CASE WHEN @u = 0 AND PublicationBodacc = '6' THEN '1' ELSE PublicationBodacc END WHERE IdDossier = @s", ("@u", T(unique, "c") == "UNIRL"), ("@s", dossier));
            await ExecuterSqlAsync(v3, $"""
                {RetirerEtablissements($"IdDossier = @s AND IdActionOuverture IN ({ids})")}
                UPDATE rcs.Etablissement SET TypeAdresse = {Rouvert}, EstSupprime = 0, DateFin = NULL,
                       IdActionFermeture = NULL, Etat = NULL, Destination = NULL, Ordre = CASE WHEN TypeAdresse = 'AEC' THEN 2 ELSE 1 END
                WHERE IdDossier = @s AND IdActionFermeture IN ({ids})
                """, ("@s", dossier));
            // Un secondaire qu'une suivante a recree (location-gerance, activite...) lui a laisse son rang (6861622).
            foreach (var x in await LireAsync(v2, $"""
                SELECT f.ETBLS_ID_ETBLS AS n, MIN(o.ETBLS_NUM_ORDRE) AS r FROM dbo.ETABLISSEMENT AS f JOIN dbo.ETABLISSEMENT AS o ON o.ETBLS_ID_ACTRC = f.ETBLS_ID_ACTRC_FIN AND o.ETBLS_TYPE_ADRESSE IN ('EC', 'AEC') AND o.ETBLS_NUM_ORDRE < 100000
                WHERE f.ETBLS_ID_DSRCS = @s AND f.ETBLS_TYPE_ADRESSE = 'AEC' AND f.ETBLS_ID_ACTRC_FIN IN ({ids}) GROUP BY f.ETBLS_ID_ETBLS
                """, ("@s", dossier)))
                await ExecuterSqlAsync(v3, "UPDATE rcs.Etablissement SET Ordre = @r WHERE Id = @i", ("@r", x["r"]), ("@i", x["n"]));
        }
        (_activiteDAlors, _arriveRouvert, _capitalCorrige, _secondaire) = (null, false, false, EstSecondaire(T(d, "DMND_CODE_PROSS")));
        _occultationSeule = (await LireAsync(v2, "SELECT EVNRC_CODE_EVENEMENT_RCS AS c FROM dbo.EVENEMENT_RCS WHERE EVNRC_ID_ACTRC = @a", ("@a", d["DMND_ID_ACTRC"]))).Select(x => T(x, "c")).ToList() is var siens && siens.Contains("OCDOM") && siens.All(c => c is "OCDOM" or "SUBST" or "SUBRP");
        _rangsMelanges = suivantes.Count > 0 && (await LireAsync(v2, $"SELECT TOP (1) 1 AS n FROM dbo.DIRIGEANT WHERE DRGNT_ID_DSRCS = @s AND DRGNT_ID_ACTRC IN ({string.Join(", ", suivantes)}) AND DRGNT_MODIF_DIRIGEANT_CFE IN ('N', 'Z', 'C', 'P', 'F')", ("@s", d["DMND_ID_DSRCS"]))).Count > 0;
        _rangsFermes = [.. (await LireAsync(v2, "SELECT ETBLS_NUM_ORDRE AS n FROM dbo.ETABLISSEMENT WHERE ETBLS_ID_DSRCS = @s AND ETBLS_NUM_ORDRE > 100000", ("@s", d["DMND_ID_DSRCS"]))).Select(x => Convert.ToInt32(x["n"], CultureInfo.InvariantCulture))];
        _rangsPartis = [.. (await LireAsync(v2, "SELECT DRGNT_NUM_ORDRE AS n FROM dbo.DIRIGEANT WHERE DRGNT_ID_DSRCS = @s AND DRGNT_NUM_ORDRE > 100000", ("@s", d["DMND_ID_DSRCS"]))).Select(x => Convert.ToInt32(x["n"], CultureInfo.InvariantCulture))];
        _nomDAlors = suivantes.Count == 0 ? null : (await LireAsync(v2, $"""
            SELECT TOP (1) OBSRC_TEXTE_MENTION AS t FROM dbo.MENTION_OBSERVATION JOIN dbo.OBSERVATION_RCS ON OBSRC_ID_OBSRC = MNTOB_ID_OBSRC
            WHERE MNTOB_CODE_MENTION = 'DENO' AND MNTOB_ID_ACTRC IN ({string.Join(", ", suivantes)}) ORDER BY MNTOB_ID_ACTRC
            """)).Select(m => Regex.Match(T(m, "t"), @"Ancienne (?:mention|valeur) : (.*?)\s*\r?\n")).FirstOrDefault(m => m.Success)?.Groups[1].Value.Trim();
        if (_nomDAlors is not null)
            await ExecuterSqlAsync(v3, "UPDATE rcs.Identite SET Denomination = @v WHERE Id IN (SELECT IdIdentite FROM rcs.Dossier WHERE Id = @s UNION SELECT IdIdentite FROM rcs.DossierMorale WHERE IdDossier = @s)", ("@v", _nomDAlors), ("@s", dossier));
        await ExecuterSqlAsync(v3, """
            DELETE v FROM rcs.BeneficiaireEffectifVersion AS v JOIN rcs.BeneficiaireEffectif AS x ON x.Id = v.IdBeneficiaireEffectif WHERE x.IdDossier = @s AND x.CreeLe >= DATEADD(day, 1, @j);
            UPDATE t SET IdBeneficiaireEffectif = NULL FROM rcs.DivergenceDetail AS t JOIN rcs.BeneficiaireEffectif AS x ON x.Id = t.IdBeneficiaireEffectif WHERE x.IdDossier = @s AND x.CreeLe >= DATEADD(day, 1, @j);
            DELETE FROM rcs.BeneficiaireEffectif WHERE IdDossier = @s AND CreeLe >= DATEADD(day, 1, @j);
            UPDATE rcs.BeneficiaireEffectif SET EstSupprime = 0, TypeModification = NULL, DateDepart = NULL WHERE IdDossier = @s AND EstSupprime = 1 AND ModifieLe >= DATEADD(day, 1, @j)
            """, ("@s", dossier), ("@j", _jourSource));
        return suivantes;
    }

    /// <summary>Le type d'un etablissement avant sa fermeture : « AEPP » redevient « EPP ».</summary>
    private const string Rouvert = "CASE WHEN RTRIM(TypeAdresse) = 'ASM' THEN 'SPM' WHEN RTRIM(TypeAdresse) IN ('AEPM', 'AEC', 'AEPP', 'AAPA', 'AESM', 'AHRM', 'ANQ') THEN SUBSTRING(TypeAdresse, 2, 10) ELSE TypeAdresse END";
    private static string Ouvert(Dictionary<string, object?> e) => T(e, "ETBLS_TYPE_ADRESSE") switch { "ASM" => "SPM", "AEPM" or "AEC" or "AEPP" or "AAPA" or "AESM" or "AHRM" or "ANQ" => T(e, "ETBLS_TYPE_ADRESSE")[1..], var t => t };

    /// <summary>La mention d'un evenement porte son code, sauf le domicile d'un commercant.</summary>
    private static string CodeMention(string evenement) => evenement switch { "DOMI" => "DOMIP", "TEPMH" => "TEPPM", _ => evenement };

    /// <summary>Un etablissement tel que l'action l'a ecrit : ce qu'une action suivante en a ferme est rouvert.</summary>
    private static List<Dictionary<string, object?>> DEpoque(List<Dictionary<string, object?>> etablissements)
    {
        foreach (var e in etablissements.Where(e => e["ETBLS_ID_ACTRC_FIN"] is int fin && _suivantes.Contains(fin)))
        {
            e["ETBLS_TYPE_ADRESSE"] = Ouvert(e);
            (e["ETBLS_SUPPRIME"], e["ETBLS_SUPPRIM_DATE_FIN"], e["ETBLS_ID_ACTRC_FIN"], e["ETBLS_ETAT_ETBLS_CFE"], e["ETBLS_DESTINATION_ETBLS_CFE"]) = (false, null, null, null, null);
            if (T(e, "ETBLS_TYPE_ADRESSE") != "EC") e["ETBLS_NUM_ORDRE"] = 1;
            e["#ferme depuis"] = true;
        }
        return etablissements;
    }

    /// <summary>Le dossier a ete repris d'office apres la demande : RIG v2 y reecrit l'activite resumee.</summary>
    private static bool _dossierRepris;

    private static async Task<int> ModificationAsync(SqlConnection v2, SqlConnection v3, Dictionary<string, object?> d, int dossier, string code, string adresse, string greffe,
                                                     string compte, TextWriter sortie, HashSet<string>? ressaisis = null, string articles = "")
    {
        var textesSaisis = ressaisis ?? [];
        Task<List<Dictionary<string, object?>>> Q(string sql) => LireAsync(v2, sql, ("@s", dossier), ("@a", d["DMND_ID_ACTRC"]), ("@b", d["DMND_ID_ACTION_2"]), ("@n", d["DMND_NUM_DEMANDE"]), ("@j", _jourSource));
        var evenements = await Q("SELECT * FROM dbo.EVENEMENT_RCS WHERE EVNRC_ID_ACTRC = @a ORDER BY EVNRC_NUM_ORDRE");
        string Code(Dictionary<string, object?> e) => T(e, "EVNRC_CODE_EVENEMENT_RCS");
        if (evenements.Select(Code).Except([.. SansDonnee, .. AvecEtape]).ToList() is { Count: > 0 } || evenements.Count == 0)
        {
            sortie.WriteLine($"Refuse : {code} {d["DMND_ID_DMND"]} porte des evenements que l'outil ne sait pas defaire ({string.Join(", ", evenements.Select(Code))}).");
            return 2;
        }
        await RemettreAsync(v2, v3, dossier);
        _suivantes = await RemonterAsync(v2, v3, d, dossier);
        await TransformationAvantAsync(v2, v3, code, dossier);
        _dossierRepris = (await Q("SELECT TOP (1) 1 AS n FROM dbo.DEMANDE WHERE DMND_ID_DSRCS = @s AND DMND_CODE_PROSS LIKE 'REPRI%' AND DMND_DATE_VALIDATION > @j")).Count > 0;
        // Les anciennes valeurs, dans le texte des mentions de RIG v2.
        var mentions = (await Q("SELECT MNTOB_CODE_MENTION, OBSRC_TEXTE_MENTION, MNTOB_DIFFUSABLE, MNTOB_DIFFUSABLE_HISTO FROM dbo.MENTION_OBSERVATION JOIN dbo.OBSERVATION_RCS ON OBSRC_ID_OBSRC = MNTOB_ID_OBSRC WHERE MNTOB_ID_ACTRC = @a"))
            .GroupBy(m => T(m, "MNTOB_CODE_MENTION")).ToDictionary(g => g.Key, g => g.First());
        var textes = mentions.ToDictionary(m => m.Key, m => T(m.Value, "OBSRC_TEXTE_MENTION"));
        string Entre(string mention, string motif) => Regex.Match(textes.GetValueOrDefault(mention, ""), motif, RegexOptions.Singleline) is { Success: true } m ? m.Groups[1].Value.Trim() : "";
        var coches = evenements.Select(Code).ToHashSet();
        _rapportOffice = _jourSource < new DateTime(2026, 7, 1) && coches.Overlaps(["MORCA", "MORAP", "MORCE", "MORDI", "MOSDI", "MORNR", "MOSNR"]);
        var action = (await Q("SELECT * FROM dbo.ACTION_RCS WHERE ACTRC_ID_ACTRC = @a")).Single();
        // Ceux dont l'action a touche la ligne : RIG v2 ne compose de phrase que sur eux. Une phrase qui n'en nomme aucun est de la main de l'agent (6859763 : « régularisation formalité F25/026771 », aucune ligne).
        var touches = (await Q("""
            SELECT 'PP|' + DRGPP_PATRONYME AS n FROM dbo.DIRIGEANT JOIN dbo.DIRIGEANT_PP ON DRGPP_ID_DRGNT = DRGNT_ID_DRGNT WHERE DRGNT_ID_ACTRC = @a
            UNION SELECT 'PM|' + DRGPM_DENOMINATION_USAGE FROM dbo.DIRIGEANT JOIN dbo.DIRIGEANT_PM ON DRGPM_ID_DRGNT = DRGNT_ID_DRGNT WHERE DRGNT_ID_ACTRC = @a
            UNION SELECT 'PM|' + RPPM_PATRONYME FROM dbo.DIRIGEANT JOIN dbo.DIRIGEANT_PM ON DRGPM_ID_DRGNT = DRGNT_ID_DRGNT JOIN dbo.REPRESENTANT_PM ON RPPM_ID_DRGPM = DRGPM_ID_DRGPM WHERE DRGNT_ID_ACTRC = @a
            """)).Select(x => T(x, "n")).Where(n => n.Length > 0).ToList();
        // Reprise depuis par une demande suivante, sa ligne ne porte plus cette action : la phrase, elle, est restee telle que RIG v2 la compose (« Forme NOM devient Fonction », sans « : » ni point).
        if (_suivantes.Count > 0) touches.AddRange((await Q($"""
            SELECT COALESCE('PP|' + DRGPP_PATRONYME, 'PM|' + DRGPM_DENOMINATION_USAGE) AS n FROM dbo.DIRIGEANT LEFT JOIN dbo.DIRIGEANT_PP ON DRGPP_ID_DRGNT = DRGNT_ID_DRGNT LEFT JOIN dbo.DIRIGEANT_PM ON DRGPM_ID_DRGNT = DRGNT_ID_DRGNT
            WHERE DRGNT_ID_ACTRC IN ({string.Join(", ", _suivantes)})
            """)).Select(x => T(x, "n")).Where(n => n.Length > 0));
        var s = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["Demande reçue › Date d'arrivée"] = Jour(DateTime.Today - (_jourSource - ((DateTime)action["ACTRC_DATE_ARRIVEE"]!).Date)),
            ["Dirigeants › Modification des dirigeants (DSTE)"] = coches.Contains("DSTE") ? "true" : "", ["Dirigeants › Modification des associés (ASCI)"] = coches.Contains("ASCI") ? "true" : "", ["Dirigeants › Modification des associés en nom (ASSO)"] = coches.Contains("ASSO") ? "true" : "",
            ["Dirigeants › Modification des commissaires aux comptes (CAC)"] = coches.Contains("CAC") ? "true" : "",
            ["Dirigeants › Modification des dirigeants du groupement (DGIE)"] = coches.Contains("DGIE") ? "true" : "", ["Dirigeants › Modification des membres du groupement (MGIE)"] = coches.Contains("MGIE") ? "true" : "",
            ["Actes déposés › Actes déposés"] = Grille((await Q("SELECT * FROM dbo.ACTE_DEPOSE WHERE ACTDP_ID_DPTRC = (SELECT ACTRC_ID_DPTRC FROM dbo.ACTION_RCS WHERE ACTRC_ID_ACTRC = @a) ORDER BY ACTDP_NUM_ORDRE"))
                .Select(a => new Dictionary<string, string> { ["Pièce"] = T(a, "ACTDP_ABREGE_PIECE"), ["Date de l'acte"] = JourFr(a["ACTDP_DATE"]), ["Intitulé"] = textesSaisis.Contains(Intitule) ? T(a, "ACTDP_DESCRIPTION") : "", ["Nature"] = T(a, "ACTDP_NATURE_ACTE"), ["Forme"] = T(a, "ACTDP_FORME_PIECE") }).ToList()),
            ["Actes déposés › Sans dépôt d'actes"] = action["ACTRC_ID_DPTRC"] is null ? "true" : "",
        };
        // La date d'effet commune ; un evenement qui en a une autre, ou dont l'agent a change le texte, la porte dans « Autres évènements ».
        var effets = evenements.Where(e => e["EVNRC_DATE_EFFET"] is not null).ToList();
        var effet = effets.Count == 0 ? _jourSource : (DateTime)(effets.FirstOrDefault(e => Code(e) is not ("DSTE" or "ASCI" or "ASSO" or "CAC" or "DGIE" or "MGIE")) ?? effets[0])["EVNRC_DATE_EFFET"]!;
        var sansDate = effets.Count == 0 && evenements.Any(e => Code(e) is "MBE" or "MBEG" or "BEFH" or "BEF");
        (s["Évènements › Date d'effet"], s["Évènements › Sans date d'effet"]) = (sansDate ? "" : Jour(effet), sansDate ? "true" : "");
        // La date d'entree ou de sortie des personnes, qui peut n'etre pas celle de l'evenement (6960743 : 28/07/2025, evenement du 19/01/2026).
        var personne = (await Q("SELECT * FROM dbo.DIRIGEANT WHERE DRGNT_ID_ACTRC = @a ORDER BY CASE WHEN DRGNT_MODIF_DIRIGEANT_CFE = 'M' THEN 1 ELSE 0 END, DRGNT_ID_DRGNT")).Select(g => g["DRGNT_SUPPRIM_DATE_FIN"] ?? g["DRGNT_DATE_EFFET_MODIF"]).FirstOrDefault(x => x is not null);
        var effetPersonnes = coches.Overlaps(DesPersonnes) ? personne as DateTime? ?? (DateTime?)evenements.First(e => Code(e) is "DSTE" or "ASCI" or "ASSO" or "CAC" or "DGIE" or "MGIE")["EVNRC_DATE_EFFET"] : null;
        s["Dirigeants › Date d'effet, si elle diffère"] = Jour(effetPersonnes);

        var physique = Ecran(code) == "PROC_MA1";
        // Une societe peut etre agent commercial (6506565) : rien de sa personne ne change par l'etape « Commerçant ».
        if (physique && (await Q("SELECT TOP (1) 1 AS n FROM dbo.INSCRIT_PP WHERE INSPP_ID_DSRCS = @s")).Count > 0) await CommercantAvantAsync(v2, v3, Q, s, textes, coches, dossier, effet);
        else
        {
            await DirigeantsAsync(v2, v3, Q, s, textes, coches, effet, sortie);
            await SocieteAvantAsync(v3, Q, s, Entre, coches, dossier, effet);
        }
        await HorsRessortAvantAsync(v3, Q, evenements.Select(Code).ToHashSet(), textes, dossier);
        await EtablissementsAvantAsync(v2, v3, Q, s, Entre, textes, evenements, coches, dossier, sortie);
        await BeneficiairesAvantAsync(v2, v3, Q, s, d, coches, dossier);
        // Le 47 d'une MB2 ou d'une MY est le leur, pas celui d'un greffe a prevenir.
        s["Éditions › Autres greffes à notifier (nombre)"] = !EstSecondaire(code) && (await Q("SELECT * FROM dbo.ARTICLE_UTILISE WHERE ARTUT_NUM_DEMANDE = @n")).FirstOrDefault(a => T(a, "ARTUT_CODE_ARTICLE").EndsWith("-47", StringComparison.Ordinal)) is { } notifie ? T(notifie, "ARTUT_QUANTITE") : "";
        s["Éditions › Sans annonce BODACC"] = action["ACTRC_ID_BDCRC"] is null ? "true" : "";
        s["Facturation › Client à facturer"] = T((await LireAsync(v3, """
            SELECT TOP (1) c.Abrege FROM fac.ClientNomme AS c WHERE c.Statut = 'A' AND c.Type = 'D' AND NULLIF(c.Abrege, '') IS NOT NULL
              AND EXISTS (SELECT 1 FROM fac.AdresseDeClient AS a WHERE a.IdClient = c.Id AND a.ParDefaut = 1) ORDER BY c.Id DESC
            """)).Single(), "Abrege");
        s["Facturation › Articles"] = articles;
        // Le rang des mentions suit celles du dossier : celles de cette action et des suivantes n'existaient pas encore.
        await ExecuterSqlAsync(v3, "UPDATE rcs.Mention SET Ordre = 0 WHERE IdDossier = @s AND Ordre >= (SELECT MIN(Ordre) FROM rcs.Mention WHERE IdAction = @a)", ("@s", dossier), ("@a", d["DMND_ID_ACTRC"]));
        // Le premier passage ne donne que les textes que l'ecran fait toujours taper (« [*] ») : un texte retouche a la main s'y voit comme un ecart, le second passage le ressaisit (PhraseAbsente).
        var defauts = (await LireAsync(v3, "SELECT Code, TexteParDefaut, EstDiffusableKbis, EstDiffusableHistorique FROM rcs.TypeMention")).ToDictionary(m => T(m, "Code"));
        string Defaut(string c) => T(defauts.GetValueOrDefault(CodeMention(c)) ?? [], "TexteParDefaut");
        string Diffusee(string c) => mentions.TryGetValue(CodeMention(c), out var m) && Vrai(m["MNTOB_DIFFUSABLE"]) != Vrai(defauts.GetValueOrDefault(CodeMention(c))?["EstDiffusableKbis"]) ? Vrai(m["MNTOB_DIFFUSABLE"]) ? "oui" : "non" : "";
        // La mention que l'agent a retiree de l'historique (ou y a mise) : une case de l'ecran de RIG v2.
        string DansHistorique(string c) => mentions.TryGetValue(CodeMention(c), out var m) && defauts.TryGetValue(CodeMention(c), out var t) && Vrai(m["MNTOB_DIFFUSABLE_HISTO"]) != Vrai(t["EstDiffusableHistorique"]) ? Vrai(m["MNTOB_DIFFUSABLE_HISTO"]) ? "oui" : "non" : "";
        s["Autres évènements › Autres évènements"] = Grille(evenements.Where(e => Code(e) is not ("MBE" or "MBEG" or "BEFH" or "BEF"))
            .Select(e => (e, Libre: textesSaisis.Contains(CodeMention(Code(e))) || Defaut(Code(e)).Contains("[*]", StringComparison.Ordinal) && mentions.ContainsKey(CodeMention(Code(e))) ? textes.GetValueOrDefault(CodeMention(Code(e))) : !mentions.ContainsKey(CodeMention(Code(e))) && Defaut(Code(e)).Length > 0 ? "-" : null, Diffusion: Diffusee(Code(e)), Historique: DansHistorique(Code(e)),
                AutreDate: e["EVNRC_DATE_EFFET"] is DateTime sienne && (Code(e) is "DSTE" or "ASCI" or "ASSO" or "CAC" or "DGIE" or "MGIE" ? sienne != effetPersonnes : sienne != effet)))
            .Where(x => SansDonnee.Contains(Code(x.e)) || Code(x.e) == "GAEAR" || physique && Code(x.e) == "RUEDI" || evenements.Count(y => Code(y) == Code(x.e)) > 1 || x.Libre is not null || x.AutreDate || x.Diffusion.Length > 0 || x.Historique.Length > 0)
            .Select(x => new Dictionary<string, string> { ["Évènement"] = Code(x.e), ["Date d'effet"] = JourFr(x.e["EVNRC_DATE_EFFET"]), ["Texte de la mention"] = x.Libre ?? "", ["Diffusée sur l'extrait (oui ou non)"] = x.Diffusion, ["Diffusée dans l'historique (oui ou non)"] = x.Historique })
            .DistinctBy(l => l["Évènement"] is "DSTE" or "ASCI" or "ASSO" or "CAC" or "DGIE" or "MGIE" ? (l["Évènement"], l["Date d'effet"]) : (l["Évènement"], ""))
            .GroupBy(l => l["Évènement"]).SelectMany(g => g.Select((l, i) => { if (i > 0) l["Texte de la mention"] = ""; return l; })).ToList());
        // Une mention sans evenement est une observation que l'agent a ecrite (OBS).
        s["Autres évènements › Observations au registre"] = Grille((await Q("SELECT MNTOB_CODE_MENTION, OBSRC_TEXTE_MENTION, MNTOB_DIFFUSABLE FROM dbo.MENTION_OBSERVATION JOIN dbo.OBSERVATION_RCS ON OBSRC_ID_OBSRC = MNTOB_ID_OBSRC WHERE MNTOB_ID_ACTRC = @a ORDER BY MNTOB_NUM_ORDRE"))
            .Where(m => !coches.Select(CodeMention).Contains(T(m, "MNTOB_CODE_MENTION"))).Select(m => new Dictionary<string, string> { ["Mention"] = T(m, "MNTOB_CODE_MENTION"), ["Texte"] = T(m, "OBSRC_TEXTE_MENTION"), ["Diffusée sur l'extrait (oui ou non)"] = Vrai(m["MNTOB_DIFFUSABLE"]) ? "oui" : "non" }).ToList());

        var nonRejoues = int.Parse(s.GetValueOrDefault("#non rejoues", "0"), CultureInfo.InvariantCulture);
        s.Remove("#non rejoues");
        var occulteRepris = s.Remove("#occulte repris");
        var reprises = s.TryGetValue("#reprises", out var liste) ? liste.Split('\n').ToList() : [];
        s.Remove("#reprises");
        var numero = await PoserDemandeAsync(v2, v3, d, code, dossier, s);
        await ExecuterSqlAsync(v3, "UPDATE rcs.Demande SET Libelle = @l, LibelleEcran = @le, EstEditee = @ed, CreeLe = DATEADD(day, -@j, GETDATE()) WHERE NumeroDemande = @n; " + SonDossier, ("@s", dossier), ("@n", numero),
            // Ce que l'arrivee pose, pas la validation : ses libelles.
            ("@l", d["DMND_LIBELLE"]), ("@le", d["DMND_LIBELLE_ECRAN"]), ("@ed", d["DMND_EDITION"]),
            ("@j", (_jourSource - Convert.ToDateTime(d["DMND_DATE_CREATION"], CultureInfo.InvariantCulture).Date).Days));
        await ExecuterSqlAsync(v3, "UPDATE rcs.Action SET EtatAction = @e WHERE Id = (SELECT DMND_ID_ACTRC FROM {DEMANDE} WHERE DMND_NUM_DEMANDE = @n)", ("@e", action["ACTRC_ETAT_ACTION"]), ("@n", numero));
        s["Demande reçue › N° de la demande"] = numero;
        foreach (var vide in s.Where(v => v.Value.Length == 0).Select(v => v.Key).ToList()) s.Remove(vide);
        using var http = new HttpClient { BaseAddress = new Uri(adresse), Timeout = TimeSpan.FromMinutes(3) };
        http.DefaultRequestHeaders.Add("X-RigV3-Compte", compte);
        // Un commercant ne paie parfois que parce que sa demande a ete reclamee : elle l'est d'abord, comme dans RIG v2, et sa facture se compare entiere.
        if (physique) await ReclamerAsync(http, RoutesEcransGeneres.GestesPour(greffe, Ecran(code)!), new System.Text.Json.JsonSerializerOptions(System.Text.Json.JsonSerializerDefaults.Web), v2, d, s, sortie);
        var reponse = await http.PostAsJsonAsync(RoutesEcransGeneres.GestesPour(greffe, Ecran(code)!), new GesteEcran(TypeGeste.Creer, [], s), new System.Text.Json.JsonSerializerOptions(System.Text.Json.JsonSerializerDefaults.Web));
        sortie.WriteLine($"{code} {d["DMND_ID_DMND"]} ({string.Join(" + ", evenements.Select(Code))}{(d["DMND_ID_ACTION_2"] is null ? "" : " + beneficiaires")}) -> {Ecran(code)}, demande {numero} : {(int)reponse.StatusCode}");
        sortie.WriteLine("  " + await reponse.Content.ReadAsStringAsync());
        var ecrite = (await LireAsync(v3, "SELECT * FROM {DEMANDE} WHERE DMND_NUM_DEMANDE = @n", ("@n", numero))).Single();
        if (!reponse.IsSuccessStatusCode || T(ecrite, "DMND_ETAT_DEMANDE") != "V")
        {
            // Un evenement dont l'agent a ecrit lui-meme toute la mention ne designe personne a l'ecran : elle se saisit, si rien n'y est compose par RIG v2.
            var aLaMain = ressaisis is null ? textes.Where(m => coches.Select(CodeMention).Contains(m.Key) && Defaut(m.Key) is { Length: > 0 } defaut && !defaut.Contains("[*]", StringComparison.Ordinal) && PhraseAbsente(defaut, Lignes(EnLigne(m.Value)), "", touches) is null).Select(m => m.Key).ToHashSet() : [];
            sortie.WriteLine($"  REFUSEE par la V3 : {(aLaMain.Count == 0 ? "rien a comparer" : $"rejoue avec le texte ecrit a la main ({string.Join(", ", aLaMain)})")}.");
            return aLaMain.Count == 0 ? 1 : await ModificationAsync(v2, v3, d, dossier, code, adresse, greffe, compte, sortie, aLaMain, articles) == 0 ? 5 : 4;
        }

        var (ecarts, nonComparees, notes) = (nonRejoues, new List<string>(), new List<string>());
        if (_nomDAlors is not null) notes.Add($"la societe a ete renommee par une demande suivante : le dossier reprend son nom d'alors (« {Court(_nomDAlors)} »)");
        // Le prix HT de chaque article en V2 : une facture d'avant le tarif courant (44 a 44,48, la taxe BODACC a 116) se compare aux articles et quantites pres.
        async Task<string> TarifAsync(SqlConnection cn, string schema, object? n) => string.Join(";", (await LireAsync(cn, $"SELECT * FROM {schema}.ARTICLE_UTILISE WHERE ARTUT_NUM_DEMANDE = @n", ("@n", n)))
            .Select(a => $"{T(a, "ARTUT_CODE_ARTICLE").Split('-', 2)[^1]} {T(a, "ARTUT_PRIX_UHT")} {(Convert.ToDecimal(a["ARTUT_MONTANT_BODACC"] ?? 0m, CultureInfo.InvariantCulture)):0.00}").Distinct().Order());
        // La reclamation que RIG v2 a facturee avec la validation (RCREJ et son acte 1) : la demande reposee n'en a pas eu, la facture se compare sans elle.
        var reclamation = !physique && (await Q("SELECT * FROM dbo.ARTICLE_UTILISE WHERE ARTUT_NUM_DEMANDE = @n")).Any(a => T(a, "ARTUT_CODE_ARTICLE").EndsWith("-RCREJ", StringComparison.Ordinal) || T(a, "ARTUT_CODE_ARTICLE").EndsWith("-RCSBEN", StringComparison.Ordinal));
        // Une demande arrivee avant le 02/03/2026 se facture au tarif d'avant (24-) : les memes articles, les memes quantites, d'autres prix.
        var autreTarif = (await Q("SELECT * FROM dbo.ARTICLE_UTILISE WHERE ARTUT_NUM_DEMANDE = @n")).Any(a => T(a, "ARTUT_CODE_ARTICLE").StartsWith("24-", StringComparison.Ordinal));
        if (!autreTarif)
        {
            var (x, y) = (Prix(await TarifAsync(v2, "dbo", d["DMND_NUM_DEMANDE"])), Prix(await TarifAsync(v3, "v2", numero)));
            autreTarif = x.Any(p => y.TryGetValue(p.Key, out var autre) && autre != p.Value);
        }
        static Dictionary<string, string> Prix(string tarif) => tarif.Split(';', StringSplitOptions.RemoveEmptyEntries).Select(l => l.Split(' ', 2)).DistinctBy(l => l[0]).ToDictionary(l => l[0], l => l[1]);
        if (autreTarif) notes.Add("le tarif a change depuis la demande : articles, quantites et taux compares, pas les prix");
        var (retouches, intitules) = (new HashSet<string>(StringComparer.Ordinal), 0);
        // Les ecarts de la seule facture, et les lignes de chaque cote (sans les relances).
        var (ecartsFacture, factureV2, factureV3) = (0, new List<Dictionary<string, object?>>(), new List<Dictionary<string, object?>>());
        var declareBe = (await Q("SELECT * FROM dbo.EVENEMENT_RCS WHERE EVNRC_ID_ACTRC IN (@a, @b) AND EVNRC_CODE_EVENEMENT_RCS IN ('MBE', 'MBEG', 'BEFH', 'BEF')")).Count > 0;
        var (beneficiairesV2, beneficiairesV3) = (new Dictionary<string, int>(), new Dictionary<string, int>());
        static string NomTrie(Dictionary<string, object?> x) => new([.. $"{T(x, "BENEF_PATRONYME")}|{T(x, "BENEF_PRENOM_ETAT_CIVIL")}".ToUpperInvariant().Normalize(NormalizationForm.FormD).Where(c => CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark)]);
        static Dictionary<string, int> RangsDe(List<Dictionary<string, object?>> lignes) => lignes.Select((x, i) => (Id: T(x, "BENEF_ID_BENEF"), i)).DistinctBy(x => x.Id).ToDictionary(x => x.Id, x => x.i);
        foreach (var t in TablesModification)
        {
            var (avant, apres) = (await LignesAsync(v2, t.V2, t.Ordre, d, _jourSource), await LignesAsync(v3, t.V3, t.Ordre, ecrite, DateTime.Today));
            if (t.Nom == "ETABLISSEMENT") avant = [.. DEpoque(avant).OrderBy(e => T(e, "ETBLS_TYPE_ADRESSE"), StringComparer.Ordinal).ThenBy(e => Convert.ToInt32(e["ETBLS_ID_ETBLS"], CultureInfo.InvariantCulture))];
            // Les beneficiaires, puis leurs parts, dans l'ordre de leurs noms : les deux bases ne numerotent ni ne trient (accents) pareil (6794546).
            if (t.Nom == "BENEFICIAIRE_EFFECTIF")
                foreach (var l in new[] { avant, apres }) l.Sort((x, y) => string.CompareOrdinal(NomTrie(x), NomTrie(y)));
            if (t.Nom == "BENEFICIAIRE_EFFECTIF") (beneficiairesV2, beneficiairesV3) = (RangsDe(avant), RangsDe(apres));
            if (t.Nom == "BEN_EFFEC_MODAL_CTRL")
            {
                avant = [.. avant.OrderBy(x => beneficiairesV2.GetValueOrDefault(T(x, "BENMC_ID_BENEF"), int.MaxValue))];
                apres = [.. apres.OrderBy(x => beneficiairesV3.GetValueOrDefault(T(x, "BENMC_ID_BENEF"), int.MaxValue))];
            }
            // L'activite corrigee depuis se compare a la meme ligne : le texte d'alors, dans le meme ordre.
            if (t.Nom == "ACTIVITE" && _activiteDAlors is not null)
            {
                foreach (var x in avant) x["ACTVT_ACTIVITE_DECLAREE"] = ActiviteDAlors(T(x, "ACTVT_ACTIVITE_DECLAREE"));
                List<Dictionary<string, object?>> Ranger(List<Dictionary<string, object?>> l) => [.. l.OrderBy(x => x["ACTVT_ID_DSRCS"] is null ? 0 : 1).ThenBy(x => Regex.Replace(T(x, "ACTVT_ACTIVITE_DECLAREE"), @"\s+", ""), StringComparer.OrdinalIgnoreCase).ThenBy(x => Convert.ToInt32(x["ACTVT_ID_ACTVT"], CultureInfo.InvariantCulture))];
                (avant, apres) = (Ranger(avant), Ranger(apres));
            }
            // Une demande suivante a insere d'autres dirigeants au-dessus : le rang d'alors -- seulement si la demande renumerote elle-meme (une arrivee, un depart) : sinon sa ligne garde le rang de la base (6958510).
            if (t.Nom == "DIRIGEANT" && _suivantes.Count > 0 && avant.Any(x => T(x, "DRGNT_MODIF_DIRIGEANT_CFE") is "N" or "Z" or "C" or "P" or "F" || T(x, "DRGNT_MODIF_DIRIGEANT_CFE") == "X" && x["DRGNT_DATE_ENTREE"] is DateTime entre && Equals(entre, x["DRGNT_DATE_EFFET_MODIF"])))
            {
                var inseres = (await Q("SELECT * FROM dbo.DIRIGEANT WHERE DRGNT_ID_DSRCS = @s AND ISNULL(DRGNT_SUPPRIME, 0) = 0")).Where(x => x["DRGNT_ID_ACTRC"] is int sienne && _suivantes.Contains(sienne) && T(x, "DRGNT_MODIF_DIRIGEANT_CFE") is "N" or "Z" or "C")
                    .Select(x => Convert.ToInt32(x["DRGNT_NUM_ORDRE"] ?? 0, CultureInfo.InvariantCulture)).ToList();
                var trisFonctions = (await LireAsync(v2, "SELECT R_FONCTIONDI_VALEUR AS Code, R_FONCTIONDI_ORDRE_TRI AS Tri FROM dbo.FONCTION_DIRIGEANT")).ToDictionary(x => T(x, "Code"), x => Convert.ToInt32(x["Tri"] ?? 32000, CultureInfo.InvariantCulture), StringComparer.OrdinalIgnoreCase);
                int TriDe(Dictionary<string, object?> x) => trisFonctions.GetValueOrDefault(T(x, "DRGNT_FONCTION_DIRIGEANT"), 32000);
                // Ceux qu'une demande suivante a fait partir etaient au-dessus des arrives, plus recents (6822828, 6787201) ; ceux qui ont change de fonction gardent la place de leur copie.
                var partisDepuis = (await Q("SELECT * FROM dbo.DIRIGEANT WHERE DRGNT_ID_DSRCS = @s AND DRGNT_SUPPRIME = 1 AND DRGNT_MODIF_DIRIGEANT_CFE IN ('P', 'F')")).Where(x => x["DRGNT_ID_ACTRC"] is int sienne && _suivantes.Contains(sienne)).Select(x => (Id: Convert.ToInt32(x["DRGNT_ID_DRGNT"], CultureInfo.InvariantCulture), Tri: TriDe(x))).ToList();
                foreach (var x in avant.Where(x => x["DRGNT_NUM_ORDRE"] is not null))
                    if (Convert.ToInt32(x["DRGNT_NUM_ORDRE"], CultureInfo.InvariantCulture) is < 100_000 and var rang) x["DRGNT_NUM_ORDRE"] = rang - inseres.Count(n => n < rang) + partisDepuis.Count(p => p.Id < Convert.ToInt32(x["DRGNT_ID_DRGNT"], CultureInfo.InvariantCulture) && p.Tri <= TriDe(x));
            }
            // Une personne entree par cette action, qu'une demande suivante a reprise a son compte : saisie, elle n'a plus de ligne a elle dans RIG v2.
            if (t.Nom is "DIRIGEANT" or "DIRIGEANT_PP" or "DIRIGEANT_PM" or "CASIER_JUDICIAIRE" && reprises.Count > 0 && avant.Count < apres.Count)
            {
                var siennes = (await LireAsync(v3, "SELECT Id AS n, CASE WHEN EstPhysique = 1 THEN Patronyme + '|' + ISNULL(Prenoms, '') ELSE Denomination END + '|' + Fonction AS Qui FROM rcs.DirigeantNomme WHERE IdAction = @a", ("@a", ecrite["DMND_ID_ACTRC"])))
                    .Where(x => reprises.Contains(T(x, "Qui"), StringComparer.OrdinalIgnoreCase)).Select(x => Convert.ToInt32(x["n"], CultureInfo.InvariantCulture)).ToHashSet();
                apres.RemoveAll(x => t.Nom == "CASIER_JUDICIAIRE" ? reprises.Any(q => q.StartsWith($"{T(x, "CSRJD_PATRONYME")}|{T(x, "CSRJD_PRENOMS_ETAT_CIVIL")}|", StringComparison.OrdinalIgnoreCase))
                    : siennes.Contains(Convert.ToInt32(x[t.Nom == "DIRIGEANT" ? "DRGNT_ID_DRGNT" : t.Nom == "DIRIGEANT_PP" ? "DRGPP_ID_DRGNT" : "DRGPM_ID_DRGNT"], CultureInfo.InvariantCulture)));
                notes.Add($"{t.Nom} : {string.Join(", ", reprises.Select(q => q.Replace('|', ' ')))} appartient aujourd'hui a une demande suivante, non compare");
            }
            if (t.Nom == "HORS_RESSORT") { avant.RemoveAll(x => !HorsRessortCompare(x, true)); apres.RemoveAll(x => !HorsRessortCompare(x, false)); }
            if (t.Nom is "BENEFICIAIRE_EFFECTIF" or "BEN_EFFEC_MODAL_CTRL" && !declareBe) avant.Clear();
            // Les frais de relance facturés avec la validation : la réclamation (RCREJ) et la relance des bénéficiaires (RCSBEN), chacune avec les articles liés à son titre (ARTUT_ID_TITRE_LIE).
            if (t.Nom == "ARTICLE_UTILISE" && !physique)
            {
                var relances = avant.Where(a => T(a, "ARTUT_CODE_ARTICLE") is var c && (c.EndsWith("-RCREJ", StringComparison.Ordinal) || c.EndsWith("-RCSBEN", StringComparison.Ordinal))).ToList();
                avant.RemoveAll(a => relances.Contains(a) || relances.Any(x => Equals(a.GetValueOrDefault("ARTUT_ID_TITRE_LIE"), x["ARTUT_ID_ARTUT"])) && T(a, "ARTUT_CODE_ARTICLE") is var c && (c is "801" || c.EndsWith("-1", StringComparison.Ordinal)));
            }
            else if (t.Nom == "ARTICLE_UTILISE" && RetirerAffranchissement(avant)) notes.Add("l'affranchissement 801 des reclamations, que RIG v2 ne facture plus depuis le 11/07/2025, n'est pas compare");
            if (t.Nom == "ARTICLE_UTILISE" && _rapportOffice && RetirerLettreRapport(avant)) notes.Add("l'acte 1 et la lettre 806 d'une mention d'office rapportee, que RIG v2 ne facture plus depuis juillet 2026 (ULT_ART_MOF.cs), ne sont pas compares");
            if (t.Nom == "LIGNE_EDITION") avant.RemoveAll(l => T(l, "LGEDT_CODE_MODELE_DOC") is "NUMLIASSE1_1_IMP" or "KBISEDIT_1_PDF");
            if (occulteRepris && (t.Nom is "DIRIGEANT" or "DIRIGEANT_PP") && avant.Count == 0) { nonComparees.Add($"{t.Nom} ({apres.Count} en V3)"); continue; }
            if (t.Nom == "ARTICLE_UTILISE") (factureV2, factureV3) = (avant, apres);
            if (avant.Count != apres.Count)
            {
                ecarts++;
                if (t.Nom is "ARTICLE_UTILISE" or "FACTURE") ecartsFacture++;
                var cle = avant.Concat(apres).First().Keys.FirstOrDefault(c => c.Contains("CODE_ARTICLE", StringComparison.Ordinal) || c.Contains("CODE_MODELE", StringComparison.Ordinal) || c.Contains("CODE_MENTION", StringComparison.Ordinal) || c.EndsWith("TYPE_ADRESSE", StringComparison.Ordinal) || c.EndsWith("ADMINISTRATION", StringComparison.Ordinal) || c.EndsWith("PATRONYME", StringComparison.Ordinal));
                sortie.WriteLine($"  ECART {t.Nom} : {avant.Count} ligne(s) en V2, {apres.Count} en V3{(cle is null ? "" : $" -- V2 {string.Join(" ", avant.Select(l => T(l, cle)))} ; V3 {string.Join(" ", apres.Select(l => T(l, cle)))}")}");
                continue;
            }
            for (var i = 0; i < avant.Count; i++)
                foreach (var colonne in avant[i].Keys.Where(c => apres[i].ContainsKey(c) && !Ignoree(c) && c is not ("EVNRC_NUM_ORDRE" or "MNTOB_NUM_ORDRE" or "MNTOB_NUM_MENTION") && !(reclamation && t.Nom == "FACTURE") && !(autreTarif && (c.Contains("MONTANT", StringComparison.Ordinal) || c.Contains("PRIX", StringComparison.Ordinal)) && t.Nom is "FACTURE" or "ARTICLE_UTILISE")))
                {
                    var (x, y) = (await NormaliserAsync(v2, "dbo", colonne, avant[i][colonne], _jourSource), await NormaliserAsync(v3, "v3", colonne, apres[i][colonne], DateTime.Today));
                    // Les dirigeants d'une mention, les phrases d'un descriptif : dans l'ordre ou l'agent les a saisis.
                    if (colonne == "OBSRC_TEXTE_MENTION") (x, y) = (Lignes(x.Replace("responsabilitée", "responsabilité", StringComparison.Ordinal)), Lignes(y));
                    // RIG v2 ecrit deux blancs avant la date de quelques evenements (MISSI).
                    if (colonne == "EVNRC_TEXTE_EVENEMENT") (x, y) = (Regex.Replace(x, " +", " "), Regex.Replace(y, " +", " "));
                    if (colonne == "BDCRCX_DESCRIPTIF") (x, y) = (string.Join(". ", x.Split(". ").Select(l => l.Trim('.', ' ')).Order()), string.Join(". ", y.Split(". ").Select(l => l.Trim('.', ' ')).Order()));
                    if (string.Equals(x, y, StringComparison.OrdinalIgnoreCase)) continue;
                    // Une echeance a tant d'annees, tombee un jour different : la meme date.
                    if (avant[i][colonne] is DateTime dx && apres[i][colonne] is DateTime dy && dx == dy) continue;
                    if (NonComparee(colonne, avant[i], y, apres[i]) is { } raison) { notes.Add($"{colonne} : {raison} (V2 « {Court(x)} », V3 « {Court(y)} »)"); continue; }
                    ecarts++;
                    if (t.Nom is "ARTICLE_UTILISE" or "FACTURE") ecartsFacture++;
                    if (colonne == "OBSRC_TEXTE_MENTION" && textes.FirstOrDefault(m => m.Value.Trim() == T(avant[i], colonne)).Key is { } mention && !textesSaisis.Contains(mention))
                    {
                        // RIG v2 ecrit le nom d'usage tel qu'il est, meme vide (« Madame  Frédérique », 6904542) ; la V3 prend alors le nom.
                        if (Regex.IsMatch(x, @"\b(Madame|Monsieur|Mademoiselle)  \p{L}")) notes.Add($"{mention} : RIG v2 n'a pas de nom d'usage pour cette personne et laisse un blanc, la V3 ecrit son nom");
                        if (PhraseAbsente(Defaut(mention), x, y, touches) is { } phrase) sortie.WriteLine($"  PHRASE DE RIG v2 QUE LA V3 N'ECRIT PAS ({mention}) : « {Court(phrase)} »");
                        else retouches.Add(mention);
                    }
                    // Plusieurs actes corriges : un seul texte ressaisi, autant d'ecarts.
                    if (colonne == "ACTDP_DESCRIPTION" && !textesSaisis.Contains(Intitule) && !retouches.Add(Intitule)) intitules++;
                    // D'un texte de mention, les seules lignes qui different.
                    if (colonne == "OBSRC_TEXTE_MENTION" && Seules(x, y) + Seules(y, x) is { Length: > 0 }) (x, y) = (Seules(x, y), Seules(y, x));
                    sortie.WriteLine($"  ECART {t.Nom}[{i + 1}].{colonne} : V2 « {Court(x)} », V3 « {Court(y)} »");
                }
            if (avant.Count > 0) sortie.WriteLine($"  {t.Nom} : {avant.Count} ligne(s) comparee(s)");
        }
        foreach (var note in notes.Distinct()) sortie.WriteLine("  NOTE " + note);
        if (nonComparees.Count > 0) sortie.WriteLine($"  NON COMPARE (la source n'a pas ces lignes pour la demande) : {string.Join(", ", nonComparees)}");
        sortie.WriteLine($"  {code} {d["DMND_ID_DMND"]} : {ecarts} ecart(s)");
        // Le seul texte d'une mention differe, et la V3 y compose tout ce que RIG v2 compose (PhraseAbsente) : l'agent l'a retouche apres. L'ecart reste compte (code 5) ; la meme demande se
        // rejoue avec le texte de l'agent saisi dans « Autres évènements », pour prouver que la V3 l'accepte et l'inscrit.
        var retapes = articles.Length == 0 && ecartsFacture > 0 && !physique && ecarts == retouches.Count + intitules + ecartsFacture ? await ArticlesDeLAgentAsync(v2, d, code, factureV2, factureV3, sortie) : "";
        if (ecarts > 0 && ecarts == retouches.Count + intitules + (retapes.Length > 0 ? ecartsFacture : 0))
        {
            if (retouches.Count > 0) sortie.WriteLine($"  TEXTE RETOUCHE A LA MAIN ({string.Join(", ", retouches)}) : rejoue avec le texte de l'agent.");
            if (retapes.Length > 0) sortie.WriteLine($"  FACTURE RETOUCHEE A LA MAIN : rejoue avec les articles de l'agent ({EnLigne(retapes)}).");
            return await ModificationAsync(v2, v3, d, dossier, code, adresse, greffe, compte, sortie, [.. textesSaisis, .. retouches], retapes.Length > 0 ? retapes : articles) == 0 ? 5 : 4;
        }
        return ecarts == 0 ? 0 : 4;
    }

    /// <summary>Une mention d'office rapportee avant juillet 2026 : sa facture portait encore l'acte 1 et la lettre 806.</summary>
    private static bool _rapportOffice;

    private static bool RetirerLettreRapport(List<Dictionary<string, object?>> articles)
    {
        if (articles.FirstOrDefault(a => T(a, "ARTUT_CODE_ARTICLE") == "806") is not { } lettre) return false;
        articles.Remove(lettre);
        if (articles.FirstOrDefault(a => T(a, "ARTUT_CODE_ARTICLE").EndsWith("-1", StringComparison.Ordinal) && Equals(a["ARTUT_ID_TITRE_LIE"], lettre["ARTUT_ID_TITRE_LIE"])) is { } acte) articles.Remove(acte);
        return true;
    }

    /// <summary>La facture que l'agent a corrigee, telle qu'il la taperait dans « Facturation › Articles » (un titre par ligne, puis « = code x quantite » pour sa composition) ; vide : rien ne prouve que c'est lui.
    /// LA PREUVE, pour qu'une regle que la V3 ignore ne passe pas pour une retouche : parmi les demandes du meme processus et des memes evenements, plus nombreuses sont celles que RIG v2 a facturees comme la V3.</summary>
    private static async Task<string> ArticlesDeLAgentAsync(SqlConnection v2, Dictionary<string, object?> d, string code, List<Dictionary<string, object?>> factureV2, List<Dictionary<string, object?>> factureV3, TextWriter sortie)
    {
        static string Court(Dictionary<string, object?> a) => T(a, "ARTUT_CODE_ARTICLE") is var c && c.IndexOf('-') == 2 ? c[3..] : c;
        static int Quantite(Dictionary<string, object?> a) => Convert.ToInt32(a["ARTUT_QUANTITE"] ?? 1, CultureInfo.InvariantCulture);
        static string Signature(IEnumerable<Dictionary<string, object?>> lignes) => string.Join(" ", lignes.Select(a => $"{Court(a)}x{Quantite(a)}").Order(StringComparer.Ordinal));
        if (factureV2.Count == 0 || factureV3.Count == 0 || Signature(factureV2) == Signature(factureV3)) return "";
        var pareilles = await LireAsync(v2, """
            WITH e AS (SELECT d.DMND_ID_DMND AS Id, d.DMND_NUM_DEMANDE AS Numero, (SELECT STRING_AGG(RTRIM(x.EVNRC_CODE_EVENEMENT_RCS), '+') WITHIN GROUP (ORDER BY x.EVNRC_CODE_EVENEMENT_RCS) FROM dbo.EVENEMENT_RCS AS x WHERE x.EVNRC_ID_ACTRC IN (d.DMND_ID_ACTRC, d.DMND_ID_ACTION_2)) AS Evenements
                       FROM dbo.DEMANDE AS d WHERE d.DMND_CODE_PROSS = @c AND d.DMND_ETAT_DEMANDE = 'V' AND d.DMND_DATE_VALIDATION >= '20250901')
            SELECT e.Id, a.* FROM e JOIN dbo.ARTICLE_UTILISE AS a ON a.ARTUT_NUM_DEMANDE = e.Numero WHERE e.Evenements = (SELECT y.Evenements FROM e AS y WHERE y.Id = @d)
            """, ("@c", code), ("@d", d["DMND_ID_DMND"]));
        var factures = pareilles.GroupBy(a => a["Id"]).Select(g =>
        {
            var relances = g.Where(a => Court(a) is "RCREJ" or "RCSBEN").Select(a => a["ARTUT_ID_ARTUT"]).ToList();
            var lignesFacture = g.Where(a => !relances.Contains(a["ARTUT_ID_ARTUT"]) && !(relances.Contains(a["ARTUT_ID_TITRE_LIE"]) && Court(a) is "801" or "1")).ToList();
            if (_rapportOffice) RetirerLettreRapport(lignesFacture);
            return Signature(lignesFacture);
        }).ToList();
        var (commeV3, commeAgent) = (factures.Count(f => f == Signature(factureV3)), factures.Count(f => f == Signature(factureV2)));
        sortie.WriteLine($"  FACTURE : {commeV3} demande(s) aux memes evenements facturee(s) comme la V3, {commeAgent} comme celle-ci, sur {factures.Count}");
        if (commeV3 <= commeAgent) return "";
        var lignes = new List<string>();
        var titresV3 = factureV3.Where(a => a["ARTUT_ID_TITRE_LIE"] is null).ToList();
        var orphelins = factureV2.Where(a => a["ARTUT_ID_TITRE_LIE"] is { } titre && factureV2.All(x => !x["ARTUT_ID_ARTUT"]!.Equals(titre))).ToList();
        foreach (var titre in factureV2.Where(a => a["ARTUT_ID_TITRE_LIE"] is null))
        {
            var sien = titresV3.FirstOrDefault(a => Court(a) == Court(titre));
            if (sien is not null) titresV3.Remove(sien);
            var commentaire = T(sien ?? titre, "ARTUT_COMMENTAIRE");
            lignes.Add($"{T(sien ?? titre, "ARTUT_CODE_ARTICLE")} x {Quantite(titre)}{(commentaire.Length > 0 ? " · commentaire : " + commentaire : "")}");
            var (composes, calcules) = (factureV2.Where(a => titre["ARTUT_ID_ARTUT"]!.Equals(a["ARTUT_ID_TITRE_LIE"])).ToList(), sien is null ? [] : factureV3.Where(a => sien["ARTUT_ID_ARTUT"]!.Equals(a["ARTUT_ID_TITRE_LIE"])).ToList());
            // Rattache par l'agent a la relance, qui ne se compare pas (6968652) : sous le premier titre.
            composes.AddRange(orphelins);
            orphelins = [];
            lignes.AddRange(calcules.Where(a => composes.All(x => Court(x) != Court(a))).Select(a => $"= {T(a, "ARTUT_CODE_ARTICLE")} x 0"));
            // Chaque composant est redit, meme juste : une facture saisie ne garde du titre que sa composition au tarif (« BEEMOD » seul : ni 84-2 ni 801, 6781406).
            foreach (var a in composes) lignes.Add($"= {T(calcules.FirstOrDefault(x => Court(x) == Court(a)) ?? a, "ARTUT_CODE_ARTICLE")} x {Quantite(a)}");
        }
        return string.Join("\n", lignes);
    }

    /// <summary>Ce qui differe sans etre un ecart de l'ecran, et pourquoi ; null : c'en est un. Chaque cas est ecrit dans la sortie du rejeu (NOTE).</summary>
    private static string? NonComparee(string colonne, Dictionary<string, object?> ligneV2, string v3, Dictionary<string, object?> ligneV3) => colonne switch
    {
        "DSSRC_DATE_MAJ" or "DSSRC_DATE_MAJ_INFOG" or "DSSRC_DATE_MAJ_INTERG" when ligneV2[colonne] is DateTime apres && apres.Date > _jourSource => "le dossier a ete modifie par une demande suivante",
        "DSSRC_ETAT_DOSSIER" or "DSSRC_DATE_RADIATION" or "DSSRC_DATE_FORMALITE_RAD" or "DSSRC_DATE_CESSATION" or "DSSRC_DATE_FORMALITE_CESS" when _suivantes.Count > 0 => "le dossier a ete modifie par une demande suivante",
        "DSSRC_AUTO_ENTREPRENEUR" when _suivantes.Count > 0 => "le regime du commercant a ete corrige depuis (son annonce porte le tarif d'alors)",
        // Le texte par defaut de DISS dit le journal depuis la fin janvier 2026 (0 dissolution sur 4 avant le 20/01, 13 sur 13 depuis le 26/01).
        "OBSRC_TEXTE_MENTION" when _jourSource < new DateTime(2026, 1, 26) && string.Equals(Regex.Replace(v3, " - Publicité dans un journal d'annonces légales : .*?(?= / |$)", ""), Lignes(T(ligneV2, "OBSRC_TEXTE_MENTION").ReplaceLineEndings(" / ").Replace(_jourSource.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture), "JOUR", StringComparison.Ordinal)), StringComparison.OrdinalIgnoreCase)
            => "le texte par defaut de la dissolution ne disait pas encore le journal",
        "BENEF_DATE_MODIFICATION" or "BENEF_TYPE_MODIF_BE" or "BENEF_SUPPRIME" or "BENEF_DEPART_DATE" when ligneV2["BENEF_DATE_MODIFICATION"] is DateTime apres && apres.Date > _jourSource => "le beneficiaire a ete modifie par une demande suivante",
        // La fonction et la personne ne font qu'une dans le modele neuf : la ligne de la personne fait foi (ReglesDirigeants.cs), et elle est comparee.
        "DRGNT_NUM_SIREN" or "DRGNT_CODE_GREFFE" or "DRGNT_NUM_GESTION" when T(ligneV2, colonne).Length == 0 => "RIG v2 l'ecrit deux fois : compare sur la ligne de la personne (DIRIGEANT_PM, DIRIGEANT_PP)",
        "BDCRCXD_NUM_GESTION" when T(ligneV2, colonne).Length == 0 && _jourSource < new DateTime(2025, 10, 9) => "RIG v2 ne publiait pas encore le numero de gestion de l'ancien proprietaire (35 sur 45 depuis le 09/10/2025, aucun avant)",
        "BRACT_DATE_MAJ" when ligneV2[colonne] is DateTime => "le jour ou RIG v2 a ecrit la ligne pour la derniere fois",
        "INSPM_DENOMINATION_USAGE" or "INSPM_DENOMINATION_USAGE_ANC" when _nomDAlors is not null => "la societe a ete renommee par une demande suivante",
        "ACTVT_ACTIVITE_DECLAREE" or "ETBLS_ACTIVITE_IDEM" when _activiteDAlors is not null => "l'activite a ete corrigee dans RIG v2 apres la validation : l'annonce et la mention gardent celle d'alors",
        // Le nouveau texte est celui que RIG v2 livre depuis (122 MORCA sur 122 entre le 01/09/2025 et le 25/03/2026 portent l'ancien).
        "OBSRC_TEXTE_MENTION" when T(ligneV2, "OBSRC_TEXTE_MENTION").TrimEnd('.') is "Suppression de la mention d'office cessation activité et/ou radiation" && v3.StartsWith("Suppression de la mention d'office de", StringComparison.Ordinal) => "le texte par defaut de la mention a change dans RIG v2 depuis la demande",
        "OBSRC_TEXTE_MENTION" when T(ligneV2, "OBSRC_TEXTE_MENTION").Replace('’', '\'').Replace('\u00a0', ' ').StartsWith("Mention d'office rapportant la radiation d'office à compter du", StringComparison.Ordinal) && v3.Replace('’', '\'').Replace('\u00a0', ' ').StartsWith("Mention d'office rapportant la radiation d'office en application", StringComparison.Ordinal) => "le texte par defaut de la mention a change dans RIG v2 depuis la demande (103 MORAP sur 103 portent l'ancien)",
        // Un etablissement ferme porte le rang suivant des fermes ; RIG v2 en saute parfois (25 fois sur 225), sans qu'aucune ligne ait porte le rang saute.
        "DRGNT_NUM_ORDRE" when Convert.ToInt32(ligneV2[colonne] ?? 0, CultureInfo.InvariantCulture) is > 100_000 and var saut && Convert.ToInt32(ligneV3[colonne] ?? 0, CultureInfo.InvariantCulture) is > 100_000 and var place && place < saut && !_rangsPartis.Contains(place)
            => "RIG v2 a saute un rang de dirigeant parti, qu'aucune ligne du dossier ne porte",
        "ETBLS_NUM_ORDRE" when Convert.ToInt32(ligneV2[colonne] ?? 0, CultureInfo.InvariantCulture) is > 100_000 and var saute && Convert.ToInt32(ligneV3[colonne] ?? 0, CultureInfo.InvariantCulture) is > 100_000 and var suivant && suivant < saute && !_rangsFermes.Contains(suivant)
            => "RIG v2 a saute un rang d'etablissement ferme, qu'aucune ligne du dossier ne porte",
        "ETBLS_NUM_ORDRE" or "ETBLS_ETAT_ETBLS_CFE" or "ETBLS_DATE_CES_EMPLOI_SALARIE" when ligneV2.ContainsKey("#ferme depuis") => "l'etablissement a ete ferme par une demande suivante",
        "ACTVT_RESUME" when _dossierRepris && v3.Length == 0 => "le resume est pose par la reprise d'office du dossier, une demande suivante (REPRIPP, REPRIPM)",
        // « MME <nom d'usage> <prénoms> née <nom> » : la personne porte aujourd'hui, dans RIG v2 aussi, son seul nom de naissance (6625274, 6603712).
        "ARTUT_COMMENTAIRE" when Regex.Match(T(ligneV2, colonne), @" née? (\S+)$") is { Success: true } ne && !v3.Contains(" né", StringComparison.OrdinalIgnoreCase) && v3.Contains(ne.Groups[1].Value, StringComparison.OrdinalIgnoreCase) => "le nom d'usage de la personne a ete retire depuis la demande",
        "FACTU_NIVEAU_RELANCE" when T(ligneV2, colonne).Length > 0 && v3.Length == 0 => "la facture a ete relancee depuis",
        "DMND_DATE_MODIFICATION" when ligneV2[colonne] is DateTime retouche && retouche.Date > _jourSource => "la demande a ete modifiee apres sa validation (Modifier une demande)",
        "INSPM_ASSOCIE_UNIQUE" or "INSPM_BODACC_PUBLIER" when _suivantes.Count > 0 => "l'associe unique a ete declare, ou quitte, par une demande suivante",
        // Une occultation seule ne partait pas a l'INPI ; elle part toujours depuis le 10/02/2026 (54 « 0 » avant, aucun apres ; 6902610, 6941462).
        "INSRC_ENVOI_INPI" when _occultationSeule && _jourSource < new DateTime(2026, 2, 10) => "RIG v2 n'envoyait pas encore toutes les occultations a l'INPI",
        "DRGNT_MODIF_DIRIGEANT_CFE" when _arriveRouvert && T(ligneV2, colonne) == "M" && v3 == "N" => "l'agent a rouvert la ligne de l'arrivant avant de valider",
        "CPTL_MONTANT" when _capitalCorrige => "le capital a ete corrige dans RIG v2 apres la validation : la mention garde celui d'alors",
        "DRGNT_NUM_ORDRE" when _rangsMelanges => "le rang d'alors depend de dirigeants entres ou partis par une demande suivante, que RIG v2 a renumerotes",
        "HRRSS_NUM_INFOGREFFE" or "HRRSS_ETAT_INFO" or "HRRSS_NUM_GESTION" or "HRRSS_DATE_IMMAT" when v3.Length == 0 => "pose apres coup par l'extrait Kbis d'Infogreffe",
        "HRRSS_SUPPRIME" when _ressortsMelanges && _notifies.ContainsKey("OETSN") && v3.Length == 0 => "ouverte par cette demande, fermee par une suivante",
        "HRRSS_NUM_ORDRE" when _ressortsMelanges => "le rang d'alors depend d'une notification suivante, que RIG v2 a renumerotee",
        "INSRC_INPI_IO_ETAT" => "l'etat de l'envoi a l'INPI, pose apres coup par le service d'envoi",
        "ETBLS_NB_SALARIES_ENTREPRISE" or "ETBLS_NB_SALARIES" or "ETBLS_NB_APPRENTIS" or "DRGPM_ASSOCIE_UNIQUE" or "DRGPP_ENGAGE_STE" => "reponse de la liasse du guichet unique que l'ecran ne saisit pas",
        "EVNRC_TEXTE_EVENEMENT" when T(ligneV2, "EVNRC_CODE_EVENEMENT_RCS") is "MORCA" or "MORAP" && v3.StartsWith("Suppression", StringComparison.Ordinal) => "le libelle de l'evenement a change dans RIG v2 depuis la demande",
        _ => null,
    };

    /// <summary>Les lignes d'une mention, dans un ordre fixe : l'agent saisit les personnes dans le sien ; la premiere suit l'introduction de la mention des associes sans retour.</summary>
    private static string Lignes(string texte) => string.Join(" / ", texte.Replace("société civile : ", "société civile : / ", StringComparison.Ordinal).Split(" / ").Select(l => l.Trim()).Where(l => l.Length > 0).Order(StringComparer.OrdinalIgnoreCase));
    private static string Seules(string de, string sans) => string.Join(" / ", de.Split(" / ").Except(sans.Split(" / "), StringComparer.OrdinalIgnoreCase));

    private static string Court(string texte) => texte.Length > 260 ? texte[..260] + "…" : texte;

    /// <summary>Ce que RIG v2 compose lui-meme dans une mention, par jeton du texte par defaut (ULT_CMPMNTOBS.cls : TexteDirigeantPP et PM, TexteRepresentantPM, AdresseDirigeant, TexteOccultation).</summary>
    private static readonly Dictionary<string, string[]> Composees = new()
    {
        ["[TEXTE_DIRIGEANT]"] = [@"\S\s+devient (?!:)", @"\S\s+n'est plus ", "^modification de la désignation d'un dirigeant", "^modification du représentant permanent de", "^Départ du représentant", "^Ajout du représentant", "^devient : "],
        ["[DIRI_ADR_MOD]"] = ["^Ancienne Adresse :", "^Nouvelle Adresse :"], ["[TEXTE_OCCULTATION]"] = ["^Occultation de l'adresse"], ["[CONJOINT_DIRIGEANT]"] = ["^(?:Ajout|Modification|Suppression) du conjoint collaborateur de"],
    };

    /// <summary>Une phrase que le code de RIG v2 compose et que la V3 n'a pas ecrite : ce n'est pas une retouche de l'agent, c'est un ecart de l'ecran (6946315 passait pour une retouche). <paramref name="v2"/> et
    /// <paramref name="v3"/> : les lignes de la mention de chaque cote, comptees par forme ; une phrase retouchee a la main a sa jumelle de la meme forme en V3, une phrase absente n'en a pas.</summary>
    private static string? PhraseAbsente(string defaut, string v2, string v3, IReadOnlyCollection<string> touches)
    {
        // Les lignes du texte par defaut aussi se composent : « Ancien capital : [CAPITAL_ANC] ».
        var formes = Composees.Where(c => defaut.Contains(c.Key, StringComparison.Ordinal)).SelectMany(c => c.Value)
            .Concat(defaut.ReplaceLineEndings("\n").Split('\n').Select(l => l.Trim()).Where(l => l.IndexOf('[', StringComparison.Ordinal) >= 6 && !l.Contains("[*]", StringComparison.Ordinal) && !Composees.Keys.Any(l.Contains)).Select(l => "^" + Regex.Escape(l[..l.IndexOf('[', StringComparison.Ordinal)].Trim())));
        foreach (var forme in formes)
        {
            List<string> De(string texte) => [.. texte.Split(" / ").Where(l => Regex.IsMatch(l.Trim(), forme, RegexOptions.IgnoreCase) && (!Composees["[TEXTE_DIRIGEANT]"].Contains(forme) || touches.Any(n => Nomme(l, n))))];
            if (De(v2) is { Count: > 0 } ecrites && De(v3) is var siennes && ecrites.Count > siennes.Count) return ecrites.FirstOrDefault(l => !siennes.Contains(l, StringComparer.OrdinalIgnoreCase)) ?? ecrites[0];
        }
        return null;
    }

    /// <summary>La phrase nomme cette personne comme RIG v2 le fait : le patronyme en tete, ou la denomination juste avant le verbe. « Prenom NOM n'est plus associe » est de la main de l'agent (6809959).
    /// <paramref name="nom"/> : « PP|NOM » ou « PM|DENOMINATION ».</summary>
    private static bool Nomme(string ligne, string nom)
    {
        var qui = nom[3..].Trim();
        if (!ligne.Contains(qui, StringComparison.OrdinalIgnoreCase)) return false;
        // Une parenthese apres la fonction, RIG v2 n'en compose pas : « n'est plus Associe (regularisation formalite F25/026771) » (6859763).
        if (Regex.IsMatch(ligne, @"(devient|n'est plus) [^(]*\(")) return false;
        return !Regex.IsMatch(ligne, @"\S\s+(devient (?!:)|n'est plus )") || nom.StartsWith("PM", StringComparison.Ordinal) || ligne.TrimStart().StartsWith(qui, StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>La date d'entree (« - » : aucune) et la date d'effet quand elle en differe.</summary>
    private static (string Entree, string Effet) EntreeEtEffet(Dictionary<string, object?> g) =>
        (g["DRGNT_DATE_ENTREE"] is DateTime entree ? JourFr(entree) : "-", g["DRGNT_DATE_EFFET_MODIF"] is DateTime effet && !Equals(effet, g["DRGNT_DATE_ENTREE"]) ? JourFr(effet) : "");

    /// <summary>L'ancienne adresse d'une personne dans la mention ; nommee deux fois (deux fonctions a deux adresses, 6942101), la suivante a chaque fois.</summary>
    private static Match AdresseDAvant(int deja, string adresses, string motif)
    {
        var trouvee = Regex.Match(adresses, motif);
        for (; deja > 0 && trouvee.NextMatch() is { Success: true } suivante; deja--) trouvee = suivante;
        return trouvee;
    }

    private static string EnLigne(string texte) => texte.ReplaceLineEndings(" / ");

    private static Task<List<Dictionary<string, object?>>> LignesAsync(SqlConnection cn, string requete, string ordre, Dictionary<string, object?> demande, DateTime jour) =>
        LireAsync(cn, $"SELECT {requete} ORDER BY {ordre}", ("@d", demande["DMND_ID_DMND"]), ("@s", demande["DMND_ID_DSRCS"]), ("@a", demande["DMND_ID_ACTRC"]), ("@b", demande.GetValueOrDefault("DMND_ID_ACTION_2")),
            ("@n", demande["DMND_NUM_DEMANDE"]), ("@j", jour));

    // ------------------------------------------------------------------------------------------------ LES DIRIGEANTS

    private static async Task DirigeantsAsync(SqlConnection v2, SqlConnection v3, Func<string, Task<List<Dictionary<string, object?>>>> q, Dictionary<string, string> s, Dictionary<string, string> textes, HashSet<string> coches, DateTime effet, TextWriter sortie)
    {
        var lignes = await q("SELECT * FROM dbo.DIRIGEANT WHERE DRGNT_ID_ACTRC = @a ORDER BY DRGNT_ID_DRGNT");
        var (partants, changent, nouveaux, morales, demenagent, occultes) = (new List<Dictionary<string, string>>(), new List<Dictionary<string, string>>(), new List<Dictionary<string, string>>(),
            new List<Dictionary<string, string>>(), new List<Dictionary<string, string>>(), new List<Dictionary<string, string>>());
        const string Repere = "ANCIENNE DESIGNATION";
        var identites = new List<Dictionary<string, string>>();
        var personnesMentionnees = string.Join('\n', DesPersonnes.Select(c => textes.GetValueOrDefault(c, "")));
        var fonctions = (await LireAsync(v2, "SELECT R_FONCTIONDI_VALEUR AS Code, R_FONCTIONDI_DEVELOPPE_EDIT AS Libelle FROM dbo.FONCTION_DIRIGEANT")).ToDictionary(x => T(x, "Code"), x => T(x, "Libelle"), StringComparer.OrdinalIgnoreCase);
        string Libelle(string f) => fonctions.GetValueOrDefault(f, f);
        static Dictionary<string, string> Demenagement(string fonction, string nom, string prenoms, Dictionary<string, object?> a, string date, bool interne) => new()
        {
            ["Fonction"] = fonction, ["Nom"] = nom, ["Prénoms"] = prenoms, ["N° de voie"] = NumeroVoie(a), ["Type de voie"] = T(a, "ADRBS_TYPE_VOIE"), ["Voie"] = T(a, "ADRBS_NOM_VOIE"), ["Complément d'adresse"] = Complement(a),
            ["Code postal"] = T(a, "ADRBS_CODE_POSTAL"), ["Commune"] = CommuneDe(a), ["Pays"] = Pays(a), ["Avant la voie (lieu-dit, bâtiment)"] = Avant(a), ["Date d'effet"] = date, ["Correction interne (oui)"] = interne ? "oui" : "",
        };
        var (revus, conjoints) = (new List<Dictionary<string, string>>(), new List<Dictionary<string, string>>());
        var (cumulent, representants, mouvements) = (new List<Dictionary<string, string>>(), new List<Dictionary<string, string>>(), new List<Dictionary<string, string>>());
        var annonce = string.Join('\n', (await q("SELECT CONVERT(varchar(max), t.BDCRCXD_ADMINISTRATION) AS t FROM dbo.ACTION_RCS JOIN dbo.BODACC_RCS_XML ON BDCRCX_ID_BDCRC = ACTRC_ID_BDCRC JOIN dbo.BODACC_RCS_XML_DET AS t ON t.BDCRCXD_ID_BDCRCX = BDCRCX_ID_BDCRCX WHERE ACTRC_ID_ACTRC = @a")).Select(x => T(x, "t")));
        var fermes = new List<(string Fonction, string Nom, string Prenoms)>();
        // Tous les dirigeants du dossier et leur identite ; ceux que cette action a crees : au-dela du dernier cree par une action d'avant.
        var dossierV2 = await q("""
            SELECT g.*, COALESCE(p.DRGPP_PATRONYME + '|' + ISNULL(p.DRGPP_PRENOMS_ETAT_CIVIL, ''), m.DRGPM_DENOMINATION_USAGE) AS Qui FROM dbo.DIRIGEANT AS g
            LEFT JOIN dbo.DIRIGEANT_PP AS p ON p.DRGPP_ID_DRGNT = g.DRGNT_ID_DRGNT LEFT JOIN dbo.DIRIGEANT_PM AS m ON m.DRGPM_ID_DRGNT = g.DRGNT_ID_DRGNT WHERE g.DRGNT_ID_DSRCS = @s ORDER BY g.DRGNT_ID_DRGNT
            """);
        int Id(Dictionary<string, object?> x) => Convert.ToInt32(x["DRGNT_ID_DRGNT"], CultureInfo.InvariantCulture);
        var dernier = Convert.ToInt32((await q("SELECT ISNULL(MAX(m.n), 0) AS n FROM (SELECT PERCENTILE_DISC(0.5) WITHIN GROUP (ORDER BY g.DRGNT_ID_DRGNT) OVER () AS n FROM dbo.DIRIGEANT AS g JOIN dbo.ACTION_RCS AS a ON a.ACTRC_ID_ACTRC = g.DRGNT_ID_ACTRC JOIN dbo.INSCRIPTION_RCS AS i ON i.INSRC_ID_INSRC = a.ACTRC_ID_INSRC WHERE i.INSRC_DATE_FORMALITE BETWEEN DATEADD(day, -110, @j) AND DATEADD(day, -90, @j) AND g.DRGNT_MODIF_DIRIGEANT_CFE = 'N') AS m")).Single()["n"], CultureInfo.InvariantCulture);
        var neufs = lignes.Where(x => T(x, "DRGNT_MODIF_DIRIGEANT_CFE") is "N" or "Z" or "C" || (T(x, "DRGNT_MODIF_DIRIGEANT_CFE") == "X" && Id(x) > Math.Max(dernier, dossierV2.Where(y => y["DRGNT_ID_ACTRC"] is not int a || (a != Convert.ToInt32(x["DRGNT_ID_ACTRC"], CultureInfo.InvariantCulture) && !_suivantes.Contains(a))).Select(Id).DefaultIfEmpty(0).Max()))).Select(Id).ToHashSet();
        var ajoutes = lignes.Where(x => T(x, "DRGNT_MODIF_DIRIGEANT_CFE") is "C").Select(Id).ToHashSet();
        lignes = [.. lignes.Select(x => dossierV2.First(y => Id(y) == Id(x)))];
        var adresses = string.Join("\r\n", new[] { "DOMID", "RUEDI", "DSTE", "ASCI", "ASSO", "CAC", "DGIE", "MGIE" }.Select(c => textes.GetValueOrDefault(c, "")));
        foreach (var g in lignes.OrderBy(g => T(g, "DRGNT_MODIF_DIRIGEANT_CFE") is "Z" or "X" or "C").ThenBy(g => Convert.ToInt32(g["DRGNT_NUM_ORDRE"] ?? 0, CultureInfo.InvariantCulture)).ToList())
        {
            var id = Convert.ToInt32(g["DRGNT_ID_DRGNT"], CultureInfo.InvariantCulture);
            var pp = (await LireAsync(v2, "SELECT * FROM dbo.DIRIGEANT_PP WHERE DRGPP_ID_DRGNT = @x", ("@x", id))).FirstOrDefault();
            var pm = (await LireAsync(v2, "SELECT * FROM dbo.DIRIGEANT_PM WHERE DRGPM_ID_DRGNT = @x", ("@x", id))).FirstOrDefault();
            var (fonction, nom, prenoms) = (T(g, "DRGNT_FONCTION_DIRIGEANT"), pp is not null ? T(pp, "DRGPP_PATRONYME") : T(pm ?? [], "DRGPM_DENOMINATION_USAGE"), pp is null ? "" : T(pp, "DRGPP_PRENOMS_ETAT_CIVIL"));
            var a = await AdresseAsync(v2, g["DRGNT_ID_ADRBS"]);
            var modification = T(g, "DRGNT_MODIF_DIRIGEANT_CFE");
            // Arrive par cette action, puis rouvert avant la validation : « M » au lieu de « N », mais la mention dit « devient » (6933053) ; par son prenom aussi : le frere revu le meme jour n'arrive pas (6994595).
            if (modification == "M" && id > dernier && personnesMentionnees.Split('\n').Any(l => l.Contains(nom, StringComparison.OrdinalIgnoreCase) && l.Contains(prenoms.Split(' ')[0], StringComparison.OrdinalIgnoreCase) && Regex.IsMatch(l, $@"devient\s+{Regex.Escape(Libelle(fonction))}", RegexOptions.IgnoreCase))
                && dossierV2.Where(x => Id(x) != id && x["DRGNT_ID_ACTRC"] is int autre && autre != Convert.ToInt32(g["DRGNT_ID_ACTRC"], CultureInfo.InvariantCulture) && !_suivantes.Contains(autre)).All(x => Id(x) < id))
            {
                (modification, _arriveRouvert) = ("N", true);
                neufs.Add(id);
            }
            if (coches.Contains("OCDOM") && Vrai(g["DRGNT_ADRESSE_OCCULTEE"]) && modification != "F"
                && (textes.GetValueOrDefault("OCDOM", "").Contains($"{prenoms} {T(pp ?? [], "DRGPP_NOM_USAGE")}".Trim(), StringComparison.OrdinalIgnoreCase)
                    || coches.Contains("OCDOM") && !textes.GetValueOrDefault("OCDOM", "").Contains(" :", StringComparison.Ordinal) && pp is not null
                    || pp is not null && textes.GetValueOrDefault("OCDOM", "").Contains($"{T(pp, "DRGPP_NOM_USAGE")} {T(pp, "DRGPP_PRENOM_USAGE")}", StringComparison.OrdinalIgnoreCase)))
            {
                occultes.Add(new() { ["Fonction"] = fonction, ["Nom"] = nom, ["Prénoms"] = prenoms });
                await ExecuterSqlAsync(v3, "UPDATE rcs.Dirigeant SET EstAdresseOccultee = 0 WHERE IdV2 = @i", ("@i", id));
            }
            // « modification de la désignation d'un dirigeant » : l'ancienne identite n'est nulle part, sauf « Ancienne dénomination » que l'agent ajoute ; son nom d'usage, sa denomination prennent un repere.
            Dictionary<string, string>? Renomme(string f, string n, string p) => personnesMentionnees.Split('\n').Any(l => l.Contains("modification de la désignation d'un dirigeant", StringComparison.OrdinalIgnoreCase) && l.Contains(n, StringComparison.OrdinalIgnoreCase) && l.Contains(Libelle(f), StringComparison.OrdinalIgnoreCase))
                ? new() { ["Fonction"] = f, ["Nom"] = pm is null ? n : Repere, ["Prénoms"] = p, [pm is null ? "Nouveau nom d'usage" : "Nouveau nom"] = pm is null ? T(pp!, "DRGPP_NOM_USAGE") : n } : null;
            async Task RenommerAsync(Dictionary<string, string> ligne)
            {
                identites.Add(ligne);
                foreach (var x in demenagent.Where(x => pm is not null && x["Nom"] == nom && x["Fonction"] == fonction)) x["Nom"] = Repere;
                foreach (var x in mouvements.Where(x => x["Dénomination"] == nom && x["Fonction"] == fonction)) x["Dénomination"] = Repere;
                await ExecuterSqlAsync(v3, $"UPDATE rcs.Identite SET {(pm is null ? "NomUsage" : "Denomination")} = @r WHERE Id = (SELECT IdIdentite FROM rcs.Dirigeant WHERE IdV2 = @i)", ("@r", Repere), ("@i", id));
            }
            // Les representants permanents que l'action a fait arriver ou partir : leur ligne ne porte pas d'action, l'annonce et les mentions les nomment. Leur etat d'avant revient.
            async Task<int> RepresentantsAsync(string fonctionInscrite)
            {
                var trouves = 0;
                foreach (var rep in pm is null ? [] : await LireAsync(v2, "SELECT * FROM dbo.REPRESENTANT_PM WHERE RPPM_ID_DRGPM = @x ORDER BY RPPM_ID_RPPM", ("@x", pm["DRGPM_ID_DRGPM"])))
                {
                    var (nomRep, prenomsRep, arrive) = (T(rep, "RPPM_PATRONYME"), T(rep, "RPPM_PRENOMS_ETAT_CIVIL"), T(rep, "RPPM_MODIF_DIRIGEANT_CFE") == "N");
                    if (T(rep, "RPPM_MODIF_DIRIGEANT_CFE") is not ("N" or "P"))
                    {
                        // RIG v2 a rattache a la societe qui PART le representant saisi ce jour-la, sans le marquer (6850920) : seule la phrase « Ajout du représentant » le dit. La V3 le saisit au meme endroit.
                        if (T(g, "DRGNT_MODIF_DIRIGEANT_CFE") != "P" || !personnesMentionnees.Split('\n').Any(l => l.TrimStart().StartsWith("Ajout du représentant", StringComparison.OrdinalIgnoreCase) && l.Contains(nomRep, StringComparison.OrdinalIgnoreCase))) continue;
                        arrive = true;
                        sortie.WriteLine($"  NOTE RIG v2 a rattache le representant {nomRep} a la societe qui part ({nom}) : saisi de meme");
                    }
                    if (!Regex.IsMatch(annonce, Regex.Escape($"{nomRep} {prenomsRep}") + $"[^;.]*? {(arrive ? "devient" : "n'est plus")} représentant permanent", RegexOptions.IgnoreCase)
                        && !personnesMentionnees.Split('\n').Any(l => l.Contains("représentant", StringComparison.OrdinalIgnoreCase) && l.Contains(nomRep, StringComparison.OrdinalIgnoreCase) && l.Contains(prenomsRep, StringComparison.OrdinalIgnoreCase))) continue;
                    trouves++;
                    var l = new Dictionary<string, string> { ["Fonction"] = fonctionInscrite, ["Dénomination"] = nom, ["Mouvement (arrive ou part)"] = arrive ? "arrive" : "part", ["Nom"] = nomRep, ["Prénoms"] = prenomsRep };
                    if (arrive)
                    {
                        var ra = await AdresseAsync(v2, rep["RPPM_ID_ADRBS"]);
                        (l["Civilité"], l["Nom d'usage"], l["Date de naissance"], l["Lieu de naissance"], l["Département de naissance"], l["Pays de naissance"], l["Nationalité"]) = (T(rep, "RPPM_CIVILITE"), T(rep, "RPPM_NOM_USAGE"),
                            JourFr(rep["RPPM_DATE_NAISSANCE"]), T(rep, "RPPM_LIEU_NAISSANCE"), T(rep, "RPPM_DEPARTEMENT_NAISS"), T(rep, "RPPM_PAYS"), T(rep, "RPPM_NATIONALITE"));
                        (l["Domicile — voie"], l["Domicile — code postal"], l["Domicile — commune"], l["Domicile — pays"]) = (Voie(ra), T(ra, "ADRBS_CODE_POSTAL"), CommuneDe(ra), Pays(ra));
                    }
                    mouvements.Add(l);
                    await ExecuterSqlAsync(v3, arrive ? "DELETE FROM rcs.RepresentantPermanent WHERE IdV2 = @i" : "UPDATE rcs.RepresentantPermanent SET EstSupprime = 0, ModificationCfe = NULL, Ordre = 1 WHERE IdV2 = @i", ("@i", rep["RPPM_ID_RPPM"]));
                }
                return trouves;
            }
            // L'adresse confidentielle d'un representant : nommee dans la mention, sa ligne est « M » (« N » s'il arrive) ; elle redevient publique.
            var representantOcculte = false;
            if (pm is not null && coches.Contains("OCDOM"))
                foreach (var rep in await LireAsync(v2, "SELECT * FROM dbo.REPRESENTANT_PM WHERE RPPM_ID_DRGPM = @x AND RPPM_ADRESSE_OCCULTEE = 1 AND ISNULL(RPPM_SUPPRIME, 0) = 0", ("@x", pm["DRGPM_ID_DRGPM"])))
                    if (textes.GetValueOrDefault("OCDOM", "").Split('\n').Any(l => l.Contains("représentant", StringComparison.OrdinalIgnoreCase) && l.Contains(T(rep, "RPPM_PRENOMS_ETAT_CIVIL").Split(' ')[0], StringComparison.OrdinalIgnoreCase)
                        && (l.Contains(T(rep, "RPPM_NOM_USAGE"), StringComparison.OrdinalIgnoreCase) || l.Contains(T(rep, "RPPM_PATRONYME"), StringComparison.OrdinalIgnoreCase))))
                    {
                        representantOcculte = true;
                        occultes.Add(new() { ["Fonction"] = fonction, ["Nom"] = nom, ["Prénoms"] = "", ["Représentant permanent"] = $"{T(rep, "RPPM_PATRONYME")} {T(rep, "RPPM_PRENOMS_ETAT_CIVIL")}" });
                        await ExecuterSqlAsync(v3, "UPDATE rcs.RepresentantPermanent SET EstAdresseOccultee = 0, ModificationCfe = NULL WHERE IdV2 = @i", ("@i", rep["RPPM_ID_RPPM"]));
                    }
            var sesRepresentants = modification is "M" or "P" ? await RepresentantsAsync(fonction) : 0;
            switch (modification)
            {
                case "P": partants.Add(new() { ["Fonction"] = fonction, ["Nom"] = nom, ["Prénoms"] = prenoms, ["Date de départ"] = JourFr(g["DRGNT_SUPPRIM_DATE_FIN"]) }); await RouvrirAsync(v3, id); break;
                case "F":
                    fermes.Add((fonction, nom, prenoms));
                    await RouvrirAsync(v3, id);
                    break;
                case "Z" or "X" when fermes.Any(f => f.Nom == nom && f.Prenoms == prenoms) && (modification == "Z" || T(g, "DRGNT_ANC_FONCTION_DIRIGEANT").Length > 0):
                    var anciennes = fermes.Where(f => f.Nom == nom && f.Prenoms == prenoms).ToList();
                    var ancienne = anciennes.FirstOrDefault(f => f.Fonction == T(g, "DRGNT_ANC_FONCTION_DIRIGEANT")) is { Fonction: { } } juste ? juste : anciennes[0];
                    fermes.Remove(ancienne);
                    changent.Add(new() { ["Fonction"] = ancienne.Fonction, ["Nom"] = nom, ["Prénoms"] = prenoms, ["Nouvelle fonction"] = fonction, ["Correction interne (oui)"] = modification == "X" ? "oui" : "",
                        ["Date d'effet"] = g["DRGNT_DATE_EFFET_MODIF"] is DateTime sonEffet && sonEffet != effet ? JourFr(sonEffet) : "" });
                    if (coches.Overlaps(["DOMID", "RUEDI"]) && lignes.FirstOrDefault(x => T(x, "DRGNT_MODIF_DIRIGEANT_CFE") == "F" && T(x, "Qui") == T(g, "Qui")) is { } close && !Equals(close["DRGNT_ID_ADRBS"], g["DRGNT_ID_ADRBS"]))
                        demenagent.Add(Demenagement(ancienne.Fonction, nom, prenoms, a, "", modification == "X"));
                    await RetirerAsync(v3, id);
                    break;
                case "C" or "X" when neufs.Contains(id) && lignes.Concat(dossierV2).FirstOrDefault(x => Convert.ToInt32(x["DRGNT_ID_DRGNT"], CultureInfo.InvariantCulture) != id && !ajoutes.Contains(Convert.ToInt32(x["DRGNT_ID_DRGNT"], CultureInfo.InvariantCulture))
                                                                  && T(x, "Qui") == T(dossierV2.First(y => Convert.ToInt32(y["DRGNT_ID_DRGNT"], CultureInfo.InvariantCulture) == id), "Qui") && (x["DRGNT_ID_ACTRC"]?.Equals(g["DRGNT_ID_ACTRC"]) == true || !Vrai(x["DRGNT_SUPPRIME"]))) is { } source:
                    cumulent.Add(new() { ["Fonction"] = T(source, "DRGNT_FONCTION_DIRIGEANT"), ["Nom"] = nom, ["Prénoms"] = prenoms, ["Fonction ajoutée"] = fonction, ["Date d'effet"] = JourFr(g["DRGNT_DATE_EFFET_MODIF"]),
                        ["Pièce d'identité"] = T(pp ?? [], "DRGPP_TYPE_PIECE_IDENT"), ["Date de la pièce"] = JourFr(pp?["DRGPP_DATE_PIECE_IDENT"]), ["N° de la pièce"] = T(pp ?? [], "DRGPP_NUM_PIECE_IDENT"), ["Correction interne (oui)"] = modification == "X" ? "oui" : "" });
                    await RetirerAsync(v3, id);
                    break;
                case "N" or "X" when pp is not null && (modification == "N" || neufs.Contains(id)):
                    var ligne = new Dictionary<string, string> { ["Fonction"] = fonction, ["Domicile — pays"] = Pays(a), ["Correction interne (oui)"] = modification == "X" ? "oui" : "" };
                    Identite(ligne, "", pp, "DRGPP");
                    ligne["Date de la pièce"] = JourFr(pp["DRGPP_DATE_PIECE_IDENT"]);
                    (ligne["Date d'entrée"], ligne["Date d'effet"]) = EntreeEtEffet(g);
                    ligne["Date de naissance"] = JourFr(pp["DRGPP_DATE_NAISSANCE"]);
                    (ligne["Domicile — voie"], ligne["Domicile — code postal"], ligne["Domicile — commune"]) = (Voie(a), T(a, "ADRBS_CODE_POSTAL"), CommuneDe(a));
                    nouveaux.Add(ligne);
                    await RetirerAsync(v3, id);
                    break;
                case "N" or "X" when pm is not null && (modification == "N" || neufs.Contains(id)):
                    morales.Add(new() { ["Correction interne (oui)"] = modification == "X" ? "oui" : "", ["Fonction"] = fonction, ["Dénomination"] = nom, ["Forme juridique"] = T(pm!, "DRGPM_FORME_JURIDIQUE_UTI"), ["SIREN"] = T(pm!, "DRGPM_NUM_SIREN"), ["Greffe"] = T(pm!, "DRGPM_CODE_GREFFE"),
                        ["Siège — voie"] = Voie(a), ["Siège — code postal"] = T(a, "ADRBS_CODE_POSTAL"), ["Siège — commune"] = CommuneDe(a), ["Siège — pays"] = Pays(a), ["Date d'entrée"] = EntreeEtEffet(g).Entree, ["Date d'effet"] = EntreeEtEffet(g).Effet });
                    if ((await LireAsync(v2, "SELECT * FROM dbo.REPRESENTANT_PM WHERE RPPM_ID_DRGPM = @x AND ISNULL(RPPM_SUPPRIME, 0) = 0 ORDER BY RPPM_NUM_ORDRE", ("@x", pm!["DRGPM_ID_DRGPM"]))).FirstOrDefault() is { } rep)
                    {
                        var ra = await AdresseAsync(v2, rep["RPPM_ID_ADRBS"]);
                        representants.Add(new() { ["Dirigeant personne morale n°"] = morales.Count.ToString(CultureInfo.InvariantCulture), ["Civilité"] = T(rep, "RPPM_CIVILITE"), ["Nom"] = T(rep, "RPPM_PATRONYME"), ["Prénoms"] = T(rep, "RPPM_PRENOMS_ETAT_CIVIL"), ["Date de naissance"] = JourFr(rep["RPPM_DATE_NAISSANCE"]),
                            ["Lieu de naissance"] = T(rep, "RPPM_LIEU_NAISSANCE"), ["Nationalité"] = T(rep, "RPPM_NATIONALITE"), ["Domicile — voie"] = Voie(ra), ["Domicile — code postal"] = T(ra, "ADRBS_CODE_POSTAL"), ["Domicile — commune"] = CommuneDe(ra) });
                    }
                    await RetirerAsync(v3, id);
                    break;
                case "M" or "X" when AdresseDAvant(demenagent.Count(x => x["Nom"] == nom && x["Prénoms"] == prenoms), adresses, Regex.Escape(pp is null ? nom : $"{T(pp, "DRGPP_NOM_USAGE")} {T(pp, "DRGPP_PRENOM_USAGE")}") + @"[^\r\n]*\s+Ancienne Adresse : (?:(.*?) (\d{5}) ([^\r\n]*?)|([^\r\n]*?))\s*(\r|\n|$)") is { Success: true } avant:
                    demenagent.Add(Demenagement(fonction, nom, prenoms, a, g["DRGNT_DATE_EFFET_MODIF"] is DateTime sienne && sienne != effet ? JourFr(sienne) : "", modification == "X"));
                    // Son identite change aussi (6994291 : KPMG SA).
                    if (Renomme(fonction, nom, prenoms) is { } aussi) await RenommerAsync(aussi);
                    await ExecuterSqlAsync(v3, """
                        INSERT INTO rcs.Adresse (NomVoie, CodePostal, Localite) VALUES (@v, @c, @l);
                        UPDATE rcs.Dirigeant SET IdAdresse = SCOPE_IDENTITY(), IdAction = NULL WHERE IdV2 = @i
                        """, // Une ancienne adresse a l'etranger, sans code postal francais, se garde telle que la mention la dit.
                        ("@v", avant.Groups[2].Success ? avant.Groups[1].Value : avant.Groups[4].Value), ("@c", avant.Groups[2].Success ? avant.Groups[2].Value : null), ("@l", avant.Groups[2].Success ? avant.Groups[3].Value : ""), ("@i", id));
                    break;
                case "M" when sesRepresentants == 0 && (representantOcculte || occultes.Any(o => o["Nom"] == nom && o["Prénoms"] == prenoms)):
                    await ExecuterSqlAsync(v3, "UPDATE rcs.Dirigeant SET IdAction = NULL, ModificationCfe = NULL WHERE IdV2 = @i", ("@i", id));
                    break;
                case "M" when Renomme(fonction, nom, prenoms) is { } change:
                    await RenommerAsync(change);
                    await ExecuterSqlAsync(v3, "UPDATE rcs.Dirigeant SET IdAction = NULL, ModificationCfe = NULL WHERE IdV2 = @i", ("@i", id));
                    break;
                // « modification du représentant permanent de » : la societe est modifiee sans que rien d'autre se voie (6877087), ou seuls ses representants changent.
                case "M" when pm is not null && coches.Overlaps(DesPersonnes) && (sesRepresentants > 0 || personnesMentionnees.Split('\n').Any(l => l.Contains("modification du représentant permanent de", StringComparison.OrdinalIgnoreCase) && l.Contains(nom, StringComparison.OrdinalIgnoreCase))):
                    if (sesRepresentants == 0) mouvements.Add(new() { ["Fonction"] = fonction, ["Dénomination"] = nom });
                    await ExecuterSqlAsync(v3, "UPDATE rcs.Dirigeant SET IdAction = NULL, ModificationCfe = NULL WHERE IdV2 = @i", ("@i", id));
                    break;
                // Son adresse a change sans que la mention la nomme (6779835), ou la mention parle d'autre chose (6963191) : l'ancienne est inconnue.
                case "M" when coches.Overlaps(["DOMID", "RUEDI"]) && !personnesMentionnees.Contains(nom, StringComparison.OrdinalIgnoreCase):
                    demenagent.Add(Demenagement(fonction, nom, prenoms, a, g["DRGNT_DATE_EFFET_MODIF"] is DateTime sonJour && sonJour != effet ? JourFr(sonJour) : "", interne: false));
                    sortie.WriteLine($"  NOTE {nom} ({fonction}) demenage sans que la mention le nomme : son ancienne adresse est inconnue");
                    await ExecuterSqlAsync(v3, """
                        INSERT INTO rcs.Adresse (NomVoie, CodePostal, Localite) VALUES ('ANCIENNE ADRESSE INCONNUE', '00000', 'INCONNUE');
                        UPDATE rcs.Dirigeant SET IdAdresse = SCOPE_IDENTITY(), IdAction = NULL WHERE IdV2 = @i
                        """, ("@i", id));
                    break;
                // Son conjoint (COLPM) : le nom d'avant n'est que dans la mention, un ajout n'en avait pas.
                case "M" when pp is not null && Regex.Match(textes.GetValueOrDefault("COLPM", ""), $@"^(Ajout|Modification|Suppression) du conjoint collaborateur de : [^\r\n]*{Regex.Escape(nom)}", RegexOptions.Multiline) is { Success: true } sien:
                    var union = pp["DRGPP_ID_MTRMN"] is int m ? (await LireAsync(v2, "SELECT * FROM dbo.SITUATION_MATRIMO WHERE MTRMN_ID_MTRMN = @x", ("@x", m))).FirstOrDefault() ?? [] : [];
                    conjoints.Add(new() { ["Fonction"] = fonction, ["Nom"] = nom, ["Prénoms"] = prenoms, ["Son conjoint est"] = T(pp, "DRGPP_TYPE_CONJOINT") switch { "1" => "collaborateur", "2" => "associé", "3" => "salarié", _ => "retiré" },
                        ["Conjoint — civilité"] = T(union, "MTRMN_CIVILITE"), ["Conjoint — nom"] = T(union, "MTRMN_NOM_CONJOINT"), ["Conjoint — prénoms"] = T(union, "MTRMN_PRENOMS_CONJOINT"),
                        ["Conjoint — date de naissance"] = JourFr(union.GetValueOrDefault("MTRMN_DATE_NAISSANCE")), ["Conjoint — lieu de naissance"] = T(union, "MTRMN_LIEU_NAISSANCE") });
                    await ExecuterSqlAsync(v3, "UPDATE rcs.Dirigeant SET IdAction = NULL, ModificationCfe = NULL, TypeConjoint = @t, IdSituationMatrimoniale = NULL WHERE IdV2 = @i", ("@i", id), ("@t", sien.Groups[1].Value == "Ajout" ? null : "1"));
                    break;
                // Rien que la base garde ne dit qu'il a change : sa fiche a ete rouverte puis refermee (6837916, 6965352, 6994595).
                case "M" or "X" when !neufs.Contains(id):
                    revus.Add(new() { ["Fonction"] = fonction, ["Nom"] = nom, ["Prénoms"] = prenoms, ["Correction interne (oui)"] = modification == "X" ? "oui" : "",
                        ["Date d'effet"] = modification == "M" ? JourFr(g["DRGNT_DATE_EFFET_MODIF"]) : "" });
                    await ExecuterSqlAsync(v3, "UPDATE rcs.Dirigeant SET IdAction = NULL, ModificationCfe = NULL WHERE IdV2 = @i", ("@i", id));
                    break;
                case var autre:
                    sortie.WriteLine($"  ECART dirigeant {id} ({fonction}) modifie « {autre} » : pas rejoue");
                    s["#non rejoues"] = (int.Parse(s.GetValueOrDefault("#non rejoues", "0"), CultureInfo.InvariantCulture) + 1).ToString(CultureInfo.InvariantCulture);
                    break;
            }
        }
        // Une occultation dont la ligne porte aujourd'hui une autre action (6973182) : le nom est dans la mention.
        if (coches.Contains("OCDOM") && occultes.Count == 0)
            foreach (var g in await q("SELECT * FROM dbo.DIRIGEANT JOIN dbo.DIRIGEANT_PP ON DRGPP_ID_DRGNT = DRGNT_ID_DRGNT WHERE DRGNT_ID_DSRCS = @s AND DRGNT_SUPPRIME = 0 AND DRGNT_ADRESSE_OCCULTEE = 1"))
                if (textes.GetValueOrDefault("OCDOM", "").Contains($"{T(g, "DRGPP_PRENOMS_ETAT_CIVIL")} {T(g, "DRGPP_NOM_USAGE")}", StringComparison.OrdinalIgnoreCase))
                {
                    if (occultes.Any(o => o["Nom"] == T(g, "DRGPP_PATRONYME") && o["Prénoms"] == T(g, "DRGPP_PRENOMS_ETAT_CIVIL")) && Regex.Matches(textes["OCDOM"], Regex.Escape($"{T(g, "DRGPP_PRENOMS_ETAT_CIVIL")} {T(g, "DRGPP_NOM_USAGE")}"), RegexOptions.IgnoreCase).Count < 2) continue;
                    occultes.Add(new() { ["Fonction"] = T(g, "DRGNT_FONCTION_DIRIGEANT"), ["Nom"] = T(g, "DRGPP_PATRONYME"), ["Prénoms"] = T(g, "DRGPP_PRENOMS_ETAT_CIVIL") });
                    sortie.WriteLine("  NOTE la ligne du dirigeant occulte n'est plus reliee a cette action dans RIG v2 : non comparee");
                    s["#occulte repris"] = "oui";
                    await ExecuterSqlAsync(v3, "UPDATE rcs.Dirigeant SET EstAdresseOccultee = 0 WHERE IdV2 = @i", ("@i", g["DRGNT_ID_DRGNT"]));
                }
        // Le premier dirigeant qui demenage se saisit dans les champs, les autres dans la grille : la grille seule suffit a la V3 des qu'il y en a un.
        s["Dirigeants › Dirigeants qui partent"] = Grille(partants);
        s["Dirigeants › Dirigeants qui changent de fonction"] = Grille(changent);
        // Une personne que la mention fait entrer et dont la ligne appartient aujourd'hui a une demande suivante (6951015) : elle se saisit quand meme.
        var reprises = new List<string>();
        foreach (var g in dossierV2.Where(x => x["DRGNT_ID_ACTRC"] is int action && _suivantes.Contains(action) && Id(x) > dernier))
        {
            var pp = (await LireAsync(v2, "SELECT * FROM dbo.DIRIGEANT_PP WHERE DRGPP_ID_DRGNT = @x", ("@x", Id(g)))).FirstOrDefault();
            if (pp is null || T(g, "DRGNT_MODIF_DIRIGEANT_CFE") is "N" or "Z" or "C") continue;
            var fonction = T(g, "DRGNT_FONCTION_DIRIGEANT");
            if (!personnesMentionnees.Split('\n').Any(l => l.Contains($"{T(pp, "DRGPP_PATRONYME")} {T(pp, "DRGPP_PRENOMS_ETAT_CIVIL")}", StringComparison.OrdinalIgnoreCase) && l.Contains($"devient {Libelle(fonction)}", StringComparison.OrdinalIgnoreCase))) continue;
            // Il change de fonction : l'action a ferme l'ancienne (6804628, president puis gerant, puis liquidateur par la demande suivante).
            if (fermes.FirstOrDefault(f => $"{f.Nom}|{f.Prenoms}" == T(g, "Qui")) is { Fonction: { } quittee } fermee)
            {
                fermes.Remove(fermee);
                changent.Add(new() { ["Fonction"] = quittee, ["Nom"] = fermee.Nom, ["Prénoms"] = fermee.Prenoms, ["Nouvelle fonction"] = fonction, ["Correction interne (oui)"] = "" });
            }
            else if (dossierV2.FirstOrDefault(x => Id(x) != Id(g) && T(x, "Qui") == T(g, "Qui") && !Vrai(x["DRGNT_SUPPRIME"]) && !(x["DRGNT_ID_ACTRC"] is int depuis && _suivantes.Contains(depuis) && T(x, "DRGNT_MODIF_DIRIGEANT_CFE") is "N" or "Z" or "C")) is { } deja)
                cumulent.Add(new() { ["Fonction"] = T(deja, "DRGNT_FONCTION_DIRIGEANT"), ["Nom"] = T(pp, "DRGPP_PATRONYME"), ["Prénoms"] = T(pp, "DRGPP_PRENOMS_ETAT_CIVIL"), ["Fonction ajoutée"] = fonction });
            else
            {
                var a = await AdresseAsync(v2, g["DRGNT_ID_ADRBS"]);
                var ligne = new Dictionary<string, string> { ["Fonction"] = fonction };
                Identite(ligne, "", pp, "DRGPP");
                (ligne["Date de naissance"], ligne["Date de la pièce"], ligne["Date d'entrée"]) = (JourFr(pp["DRGPP_DATE_NAISSANCE"]), JourFr(pp["DRGPP_DATE_PIECE_IDENT"]), JourFr(g["DRGNT_DATE_ENTREE"]));
                (ligne["Domicile — voie"], ligne["Domicile — code postal"], ligne["Domicile — commune"], ligne["Domicile — pays"]) = (Voie(a), T(a, "ADRBS_CODE_POSTAL"), CommuneDe(a), Pays(a));
                nouveaux.Add(ligne);
            }
            reprises.Add($"{T(g, "Qui")}|{fonction}");
            await RetirerAsync(v3, Id(g));
        }
        // De meme, un demenagement dont la ligne appartient a une demande suivante (6962847, 6986199) : les deux adresses se lisent dans la mention.
        foreach (Match m in Regex.Matches(textes.GetValueOrDefault("DOMID", "") + "\r\n" + textes.GetValueOrDefault("RUEDI", ""), @"(?<qui>[^\r\n]+)\s+Ancienne Adresse : (?<v1>[^\r\n]*?) (?<c1>\d{5}) (?<l1>[^\r\n]*?)\s*[\r\n]+Nouvelle Adresse : (?<v2>[^\r\n]*?) (?<c2>\d{5}) (?<l2>[^\r\n]*?)\s*(?=[\r\n]|$)"))
            foreach (var g in dossierV2.Where(x => x["DRGNT_ID_ACTRC"] is int action && _suivantes.Contains(action) && T(x, "DRGNT_MODIF_DIRIGEANT_CFE") is "M" or "P" or "F"))
            {
                var pp = (await LireAsync(v2, "SELECT * FROM dbo.DIRIGEANT_PP WHERE DRGPP_ID_DRGNT = @x", ("@x", Id(g)))).FirstOrDefault();
                if (pp is null || !m.Groups["qui"].Value.Trim().EndsWith($"{T(pp, "DRGPP_NOM_USAGE")} {T(pp, "DRGPP_PRENOM_USAGE")}", StringComparison.OrdinalIgnoreCase)) continue;
                var (nomPp, prenomsPp) = (T(pp, "DRGPP_PATRONYME"), T(pp, "DRGPP_PRENOMS_ETAT_CIVIL"));
                if (demenagent.Any(x => x["Nom"] == nomPp && x["Prénoms"] == prenomsPp)) continue;
                demenagent.Add(new() { ["Fonction"] = T(g, "DRGNT_FONCTION_DIRIGEANT"), ["Nom"] = nomPp, ["Prénoms"] = prenomsPp, ["Voie"] = m.Groups["v2"].Value, ["Code postal"] = m.Groups["c2"].Value, ["Commune"] = m.Groups["l2"].Value, ["Date d'effet"] = "", ["Correction interne (oui)"] = "" });
                reprises.Add($"{T(g, "Qui")}|{T(g, "DRGNT_FONCTION_DIRIGEANT")}");
                await ExecuterSqlAsync(v3, """
                    INSERT INTO rcs.Adresse (NomVoie, CodePostal, Localite) VALUES (@v, @c, @l);
                    UPDATE rcs.Dirigeant SET IdAdresse = SCOPE_IDENTITY(), IdAction = NULL WHERE IdV2 = @i
                    """, ("@v", m.Groups["v1"].Value), ("@c", m.Groups["c1"].Value), ("@l", m.Groups["l1"].Value), ("@i", Id(g)));
                break;
            }
        // Les rangs d'avant. RIG v2 ne garde que ceux d'apres : un dirigeant clos etait la ou est sa copie « Z », un partant avant celui clos apres lui ; les clos se suivent dans l'ordre de leurs rangs.
        var clos = lignes.Where(x => T(x, "DRGNT_MODIF_DIRIGEANT_CFE") is "P" or "F").OrderBy(x => Convert.ToInt32(x["DRGNT_NUM_ORDRE"] ?? 0, CultureInfo.InvariantCulture)).ToList();
        int Rang(Dictionary<string, object?> x) => Convert.ToInt32(x["DRGNT_NUM_ORDRE"] ?? 0, CultureInfo.InvariantCulture);
        if (clos.Count > 0)
        {
            await ExecuterSqlAsync(v3, "UPDATE rcs.Dirigeant SET Ordre = Ordre * 100 WHERE IdDossier = @s AND EstSupprime = 0 AND Ordre < 900", ("@s", lignes[0]["DRGNT_ID_DSRCS"]));
            var place = 0;
            foreach (var x in clos)
            {
                var copie = lignes.FirstOrDefault(y => T(y, "DRGNT_MODIF_DIRIGEANT_CFE") is "Z" or "X" && T(y, "Qui") == T(x, "Qui"));
                place = Math.Max(place + 1, T(x, "DRGNT_MODIF_DIRIGEANT_CFE") == "F" && copie is not null ? Rang(copie) * 100 : 0);
                await ExecuterSqlAsync(v3, "UPDATE rcs.Dirigeant SET Ordre = @r WHERE IdV2 = @i", ("@r", place), ("@i", Id(x)));
            }
        }
        // Le rang que l'agent a choisi : quand la ligne n'est pas a la suite de celles de sa fonction (R_FONCTIONDI_ORDRE_TRI).
        var tris = (await LireAsync(v2, "SELECT R_FONCTIONDI_VALEUR AS Code, R_FONCTIONDI_ORDRE_TRI AS Tri FROM dbo.FONCTION_DIRIGEANT")).ToDictionary(x => T(x, "Code"), x => Convert.ToInt32(x["Tri"] ?? 32000, CultureInfo.InvariantCulture), StringComparer.OrdinalIgnoreCase);
        int Tri(Dictionary<string, object?> x) => tris.GetValueOrDefault(T(x, "DRGNT_FONCTION_DIRIGEANT"), 32000);
        var actifs = dossierV2.Where(x => !Vrai(x["DRGNT_SUPPRIME"]) && !(x["DRGNT_ID_ACTRC"] is int a && _suivantes.Contains(a) && T(x, "DRGNT_MODIF_DIRIGEANT_CFE") is "N" or "Z" or "C")).ToList();
        void Ranger(List<Dictionary<string, string>> grille, string colonne, string nom)
        {
            foreach (var l in grille)
                if (actifs.LastOrDefault(x => neufs.Contains(Id(x)) && T(x, "DRGNT_FONCTION_DIRIGEANT") == l[colonne] && T(x, "Qui").StartsWith(l[nom], StringComparison.OrdinalIgnoreCase) && T(x, "Qui").EndsWith(l.GetValueOrDefault("Prénoms", ""), StringComparison.OrdinalIgnoreCase)) is { } sienne
                    && actifs.Any(y => Id(y) != Id(sienne) && (Tri(y) < Tri(sienne) && Rang(y) > Rang(sienne) || Tri(y) > Tri(sienne) && Rang(y) < Rang(sienne) || Tri(y) == Tri(sienne) && !neufs.Contains(Id(y)) && Rang(y) > Rang(sienne) && T(sienne, "DRGNT_MODIF_DIRIGEANT_CFE") != "Z" || Tri(y) == Tri(sienne) && T(sienne, "DRGNT_MODIF_DIRIGEANT_CFE") == "C" && T(y, "DRGNT_MODIF_DIRIGEANT_CFE") == "N" && neufs.Contains(Id(y)) && Rang(y) > Rang(sienne))))
                    l["Rang"] = Rang(sienne).ToString(CultureInfo.InvariantCulture);
        }
        // Un dirigeant revu n'est pas a la place de sa fonction : l'agent a choisi son rang (6982842).
        foreach (var l in revus)
            if (actifs.FirstOrDefault(x => T(x, "DRGNT_FONCTION_DIRIGEANT") == l["Fonction"] && T(x, "Qui").StartsWith(l["Nom"], StringComparison.OrdinalIgnoreCase) && T(x, "Qui").EndsWith(l["Prénoms"], StringComparison.OrdinalIgnoreCase)) is { } sien
                && actifs.Any(y => Tri(y) < Tri(sien) && Rang(y) > Rang(sien) || Tri(y) > Tri(sien) && Rang(y) < Rang(sien)))
                l["Rang"] = Rang(sien).ToString(CultureInfo.InvariantCulture);
        Ranger(nouveaux, "Fonction", "Nom"); Ranger(cumulent, "Fonction ajoutée", "Nom"); Ranger(changent, "Nouvelle fonction", "Nom"); Ranger(morales, "Fonction", "Dénomination");
        s["Dirigeants › Dirigeants qui changent de fonction"] = Grille(changent);
        s["Dirigeants › Nouveaux dirigeants"] = Grille(nouveaux);
        s["Dirigeants › Nouveaux dirigeants personnes morales"] = Grille(morales);
        if (reprises.Count > 0) s["#reprises"] = string.Join('\n', reprises);
        s["Dirigeants › Dirigeants dont l'identité change"] = Grille(identites);
        s["Dirigeants › Dirigeants revus sans changement"] = Grille(revus);
        s["Dirigeants › Conjoint d'un dirigeant"] = Grille(conjoints);
        s["Dirigeants › Fonctions ajoutées à un dirigeant"] = Grille(cumulent);
        s["Dirigeants › Représentants permanents"] = Grille(representants);
        s["Dirigeants › Changements de représentant permanent"] = Grille(mouvements);
        s["Adresse d'un dirigeant › Adresses confidentielles (OCDOM)"] = Grille(occultes);
        if (demenagent.Count == 0) return;
        const string e = "Adresse d'un dirigeant › ";
        s[e + "Adresse d'un dirigeant (DOMID)"] = coches.Contains("DOMID") ? "true" : "";
        s[e + "Par décision municipale (RUEDI)"] = coches.Contains("RUEDI") ? "true" : "";
        s[e + "Dirigeants qui déménagent"] = Grille(demenagent);
    }

    // ------------------------------------------------------------------------------------------------ LA SOCIETE

    private static async Task SocieteAvantAsync(SqlConnection v3, Func<string, Task<List<Dictionary<string, object?>>>> q, Dictionary<string, string> s, Func<string, string, string> entre, HashSet<string> coches, int dossier, DateTime effet)
    {
        var pm = (await q("SELECT * FROM dbo.INSCRIT_PM WHERE INSPM_ID_DSRCS = @s")).First();
        Task Inscrit(string colonne, object? valeur) => ExecuterSqlAsync(v3, $"UPDATE rcs.DossierMorale SET {colonne} = @v WHERE IdDossier = @s", ("@v", valeur), ("@s", dossier));
        // Le nom, la forme et le sigle : ceux que le greffe donne a la societe et ceux qu'elle declare (RIG v2 change les deux).
        Task Nommer(string colonne, object? valeur) => ExecuterSqlAsync(v3,
            $"UPDATE rcs.Identite SET {colonne} = @v WHERE Id IN (SELECT IdIdentite FROM rcs.Dossier WHERE Id = @s UNION SELECT IdIdentite FROM rcs.DossierMorale WHERE IdDossier = @s)", ("@v", valeur), ("@s", dossier));
        if (coches.Contains("CAPI"))
        {
            var capital = (await q("SELECT c.* FROM dbo.CAPITAL AS c JOIN dbo.INSCRIT_PM ON INSPM_ID_INSPM = CPTL_ID_INSPM WHERE INSPM_ID_DSRCS = @s")).First();
            string Decimal(string colonne) => capital[colonne] is null or DBNull ? "" : Convert.ToDecimal(capital[colonne], CultureInfo.InvariantCulture).ToString("0.##", CultureInfo.InvariantCulture);
            var (ancien, ancienMinimum) = (entre("CAPI", @"Ancien capital : ([\d.]+) "), entre("CAPI", @"Ancien capital : minimum statutaire : ([\d.]+) "));
            (s["Capital › Modification du capital (CAPI)"], s["Capital › Nouveau capital"], s["Capital › Monnaie"]) = ("true", Decimal("CPTL_MONTANT"), T(capital, "CPTL_MONNAIE"));
            s["Capital › Capital minimum statutaire"] = Vrai(capital["CPTL_VARIABLE"]) ? Decimal("CPTL_MINIMUM_STATUTAIRE") : "";
            s["Capital › Capital variable"] = Vrai(capital["CPTL_VARIABLE"]) ? "true" : "";
            // Le montant de la mention, quand la base en porte un autre : corrige depuis (6800722).
            if (decimal.TryParse(entre("CAPI", @"Nouveau capital : ([\d.]+) "), NumberStyles.Number, CultureInfo.InvariantCulture, out var dit) && dit > 0 && dit.ToString("0.##", CultureInfo.InvariantCulture) != Decimal("CPTL_MONTANT"))
                (s["Capital › Nouveau capital"], _capitalCorrige) = (dit.ToString("0.##", CultureInfo.InvariantCulture), true);
            await Inscrit("MontantCapital", decimal.TryParse(ancien, NumberStyles.Number, CultureInfo.InvariantCulture, out var montantAncien) ? montantAncien : null);
            await Inscrit("CapitalMinimum", decimal.TryParse(ancienMinimum, NumberStyles.Number, CultureInfo.InvariantCulture, out var minimumAncien) ? minimumAncien : null);
        }
        if (coches.Contains("DENO"))
        {
            (s["Dénomination › Modification de la dénomination (DENO)"], s["Dénomination › Nouvelle dénomination"]) = ("true", _nomDAlors ?? T(pm, "INSPM_DENOMINATION_USAGE"));
            await Nommer("Denomination", entre("DENO", @"Ancienne (?:mention|valeur) : (.*?)\s*\r?\n?\s*Nouvelle"));
        }
        if (coches.Overlaps(["FORM", "GAEAR"])) { s["Société › Forme juridique"] = T(pm, "INSPM_FORME_JURIDIQUE_UTI"); await Nommer("FormeJuridique", pm["INSPM_FORME_JURIDIQUE_UTI_2"]); }
        if (coches.Contains("SIGL")) { s["Société › Sigle"] = T(pm, "INSPM_SIGLE") is { Length: > 0 } sigle ? sigle : "-"; await Nommer("Sigle", pm["INSPM_SIGLE_ANC"]); }
        if (coches.Contains("EXER"))
        {
            var cloture = T(pm, "INSPM_CLOTURE_STATUTAIRE");
            s["Société › Clôture de l'exercice"] = $"{cloture[..2]}/{cloture[2..]}";
            await Inscrit("ClotureStatutaire", DateTime.TryParseExact(entre("EXER", @"Ancienne date : (.*?)\s*\r?\n") + " 2024", "d MMMM yyyy", CultureInfo.GetCultureInfo("fr-FR"), DateTimeStyles.None, out var ancienne) ? ancienne.ToString("ddMM", CultureInfo.InvariantCulture) : null);
        }
        if (coches.Contains("DURE")) { s["Société › Date d'expiration"] = Jour(pm["INSPM_EXPIRATION_PM"]); await Inscrit("DateExpiration", null); }
        if (coches.Contains("RLUNI") || coches.Contains("UNIRL")) await Inscrit("EstAssocieUnique", coches.Contains("UNIRL"));
        if (coches.Contains("PEXE") && (await q("SELECT TOP (1) * FROM dbo.EXERCICE WHERE EXRCC_ID_DSRCS = @s ORDER BY EXRCC_DATE_CLOTURE")).FirstOrDefault() is { } exercice)
        {
            s["Société › Clôture du premier exercice"] = Jour(exercice["EXRCC_DATE_CLOTURE"]);
            await ExecuterSqlAsync(v3, "UPDATE rcs.Exercice SET DateCloture = DATEADD(year, -1, DateCloture), EstClotureDerogatoire = 0, DateLimiteAssemblee = NULL, DateLimiteDepot = NULL WHERE IdDossier = @s AND DateCloture = @c", ("@s", dossier), ("@c", exercice["EXRCC_DATE_CLOTURE"]));
        }
        if (coches.Contains("MACTM"))
        {
            var objet = T((await q("SELECT TOP (1) * FROM dbo.ACTIVITE WHERE ACTVT_ID_DSRCS = @s ORDER BY ACTVT_ID_ACTVT DESC")).First(), "ACTVT_ACTIVITE_DECLAREE");
            // L'activite corrigee dans RIG v2 apres la validation (« parle PLU » devenu « par le PLU », 6809959) : l'annonce et la mention disent toutes deux celle que l'agent a saisie.
            var annoncee = T((await q("SELECT * FROM dbo.BODACC_RCS_XML WHERE BDCRCX_ID_BDCRC = (SELECT ACTRC_ID_BDCRC FROM dbo.ACTION_RCS WHERE ACTRC_ID_ACTRC = @a)")).FirstOrDefault() ?? [], "BDCRCX_ACTIVITE_DECLAREE");
            string Serre(string x) => Regex.Replace(x, @"\s+", "").Trim('.');
            if (annoncee.Length > 0 && annoncee.Trim() != objet.Trim() && Math.Abs(Serre(annoncee).Length - Serre(objet).Length) <= 5 && Serre(entre("MACTM", @"(Nouvelle\(s\) activité\(s\).*)")).Contains(Serre(annoncee), StringComparison.Ordinal))
                (_activiteDAlors, objet) = ((objet, annoncee), annoncee);
            s["Société › Objet social"] = objet;
            await ExecuterSqlAsync(v3, "UPDATE rcs.Activite SET ActiviteDeclaree = @v WHERE IdDossier = @s AND Niveau = N'Inscrit'", ("@v", entre("MACTM", @"Ancienne\(s\) activité\(s\) :(.*?)\r?\nNouvelle\(s\)")), ("@s", dossier));
        }
        if (coches.Contains("CESM"))
        {
            s["Cessation d'activité › Cessation totale d'activité (CESM)"] = "true";
            await ExecuterSqlAsync(v3, "UPDATE rcs.Dossier SET EtatDossier = '1', DateCessation = NULL, DateFormaliteCessation = NULL WHERE Id = @s", ("@s", dossier));
        }
        if (coches.Contains("DISS") || coches.Contains("TUPA"))
        {
            if (coches.Contains("DISS"))
            {
                (s["Dissolution › Dissolution (DISS)"], s["Dissolution › Journal d'annonces légales"], s["Dissolution › Date de parution au JAL"]) = ("true", T(pm, "INSPM_JOURNAL_ANNONCES"), Jour(pm["INSPM_DISSO_JAL_DATE"]));
                s["Dissolution › Lieu de liquidation"] = T(pm, "INSPM_LIEU_LIQUIDATION_CFE") switch { "L" => "Adresse du liquidateur", "A" => "Autre adresse", "S" => "Siège", _ => _secondaire ? "" : "Siège" };
                if (T(pm, "INSPM_LIEU_LIQUIDATION_CFE") == "A" && (await q($"SELECT * FROM dbo.ADRESSE_BASE WHERE ADRBS_ID_ADRBS = {T(pm, "INSPM_ID_ADRBS")}")).FirstOrDefault() is { } autre)
                    (s["Dissolution › N° de voie"], s["Dissolution › Type de voie"], s["Dissolution › Voie"], s["Dissolution › Complément d'adresse"], s["Dissolution › Code postal"], s["Dissolution › Commune"], s["Dissolution › Pays"]) =
                        (NumeroVoie(autre), T(autre, "ADRBS_TYPE_VOIE"), T(autre, "ADRBS_NOM_VOIE"), Complement(autre), T(autre, "ADRBS_CODE_POSTAL"), CommuneDe(autre), Pays(autre));
                if (T(pm, "INSPM_LIEU_LIQUIDATION_CFE") == "L" && (await q($"SELECT * FROM dbo.ADRESSE_BASE WHERE ADRBS_ID_ADRBS = {(T(pm, "INSPM_ID_ADRBS") is { Length: > 0 } id ? id : "0")}")).FirstOrDefault() is { } ecrite
                    && (await q("SELECT a.* FROM dbo.DIRIGEANT JOIN dbo.ADRESSE_BASE AS a ON ADRBS_ID_ADRBS = DRGNT_ID_ADRBS WHERE DRGNT_ID_ACTRC = @a AND DRGNT_FONCTION_DIRIGEANT = 'LIQ'")).FirstOrDefault() is { } sienne && UneLigne(ecrite) != UneLigne(sienne))
                    (s["Dissolution › Avant la voie (lieu-dit, bâtiment)"], s["Dissolution › N° de voie"], s["Dissolution › Type de voie"], s["Dissolution › Voie"], s["Dissolution › Complément d'adresse"], s["Dissolution › Code postal"], s["Dissolution › Commune"], s["Dissolution › Pays"]) =
                        (Avant(ecrite), NumeroVoie(ecrite), T(ecrite, "ADRBS_TYPE_VOIE"), T(ecrite, "ADRBS_NOM_VOIE"), Complement(ecrite), T(ecrite, "ADRBS_CODE_POSTAL"), CommuneDe(ecrite), Pays(ecrite));
                if (s["Dissolution › Lieu de liquidation"] == "Autre adresse") s["Dissolution › Avant la voie (lieu-dit, bâtiment)"] = Avant((await q($"SELECT * FROM dbo.ADRESSE_BASE WHERE ADRBS_ID_ADRBS = {T(pm, "INSPM_ID_ADRBS")}")).FirstOrDefault() ?? []);
            }
            else
            {
                var associe = (await q("SELECT * FROM dbo.ENTOURAGE JOIN dbo.INSCRIT_PM ON INSPM_ID_INSPM = ENTRG_ID_INSPM LEFT JOIN dbo.ADRESSE_BASE ON ADRBS_ID_ADRBS = ENTRG_ID_ADRBS WHERE INSPM_ID_DSRCS = @s AND ENTRG_ROLE_ENTOURAGE = 'ASU' ORDER BY ENTRG_ID_ENTRG DESC")).FirstOrDefault() ?? throw new InvalidOperationException("TUPA : RIG v2 n'a pas de ligne d'associe unique (ENTOURAGE) pour ce dossier, RIG v2 l'a retiree depuis (34 TUPA sur 63 entre le 01/09/2025 et le 25/03/2026)");
                s["Dissolution › Transmission à l'associé unique (TUPA)"] = Grille([new()
                {
                    ["Dénomination"] = T(associe, "ENTRG_DENOMINATION"), ["Forme juridique"] = T(associe, "ENTRG_FORME_JURIDIQUE_UTI"), ["SIREN"] = T(associe, "ENTRG_NUM_SIREN"), ["Greffe"] = T(associe, "ENTRG_CODE_GREFFE"), ["N° de gestion"] = T(associe, "ENTRG_NUM_GESTION"),
                    ["N° de voie"] = NumeroVoie(associe), ["Type de voie"] = T(associe, "ADRBS_TYPE_VOIE"), ["Voie"] = T(associe, "ADRBS_NOM_VOIE"), ["Complément d'adresse"] = Complement(associe), ["Associé depuis le"] = JourFr(associe["ENTRG_DATE_ENTOURAGE"]), ["Code postal"] = T(associe, "ADRBS_CODE_POSTAL"), ["Commune"] = CommuneDe(associe),
                    ["Journal d'annonces légales"] = T(pm, "INSPM_JOURNAL_ANNONCES"), ["Date de parution au JAL"] = JourFr(pm["INSPM_DISSO_JAL_DATE"]),
                }]);
                await ExecuterSqlAsync(v3, "DELETE FROM rcs.Entourage WHERE Id = @i", ("@i", associe["ENTRG_ID_ENTRG"]));
            }
            await ExecuterSqlAsync(v3, """
                UPDATE rcs.DossierMorale SET DateDissolution = NULL, DateFormaliteDissolution = NULL, LieuLiquidation = NULL, IdAdresseLiquidation = NULL, JournalAnnonces = NULL, DateAnnonceDissolution = NULL
                WHERE IdDossier = @s;
                UPDATE rcs.Dossier SET EtatDossier = CASE WHEN @cessee = 1 THEN '2' ELSE '1' END WHERE Id = @s
                """, ("@s", dossier),
                // Une societe deja cessee le reste quand elle se dissout (6926147).
                ("@cessee", !coches.Contains("CESM") && _suivantes.Count == 0 && (await q("SELECT DSSRC_DATE_CESSATION FROM dbo.DOSSIER_RCS WHERE DSSRC_ID_DSRCS = @s")).FirstOrDefault()?["DSSRC_DATE_CESSATION"] is not null));
        }
        if (coches.Overlaps(["MORCA", "MORAP", "REPAC"]))
            await ExecuterSqlAsync(v3, $"UPDATE rcs.Dossier SET EtatDossier = '2', DateCessation = @e, DateFormaliteCessation = @e{(coches.Contains("MORAP") ? ", DateRadiation = @e" : "")} WHERE Id = @s", ("@e", effet), ("@s", dossier));
    }

    // ------------------------------------------------------------------------------------------------ LES ETABLISSEMENTS

    private static async Task EtablissementsAvantAsync(SqlConnection v2, SqlConnection v3, Func<string, Task<List<Dictionary<string, object?>>>> q, Dictionary<string, string> s, Func<string, string, string> entre,
        Dictionary<string, string> textes, List<Dictionary<string, object?>> evenements, HashSet<string> coches, int dossier, TextWriter sortie)
    {
        var nouveaux = DEpoque(await q("SELECT * FROM dbo.ETABLISSEMENT WHERE ETBLS_ID_DSRCS = @s AND ETBLS_ID_ACTRC = @a ORDER BY ETBLS_ID_ETBLS"));
        var anciens = await q("SELECT * FROM dbo.ETABLISSEMENT WHERE ETBLS_ID_DSRCS = @s AND ETBLS_ID_ACTRC_FIN = @a ORDER BY ETBLS_ID_ETBLS");
        // Une mention d'office rapportee rouvre l'etablissement d'un commercant sur place : la meme ligne, fermee « F » avant elle.
        if (coches.Overlaps(["MORCA", "MORAP"]))
            foreach (var n in nouveaux.Where(n => T(n, "ETBLS_TYPE_ADRESSE") is "EPP" or "APA").ToList())
            {
                await ExecuterSqlAsync(v3, "UPDATE rcs.Etablissement SET Etat = 'F', IdActionOuverture = NULL WHERE Id = @i", ("@i", n["ETBLS_ID_ETBLS"]));
                nouveaux.Remove(n);
            }
        foreach (var n in nouveaux) await ExecuterSqlAsync(v3, RetirerEtablissements("Id = @i"), ("@i", n["ETBLS_ID_ETBLS"]));
        foreach (var a in anciens)
        {
            var remplacant = nouveaux.FirstOrDefault(n => T(n, "ETBLS_TYPE_ADRESSE") == Ouvert(a));
            await ExecuterSqlAsync(v3, """
                UPDATE rcs.Etablissement SET TypeAdresse = @t, EstSupprime = 0, DateFin = NULL, IdActionFermeture = NULL, Etat = NULL, Destination = NULL, Ordre = @o,
                    AutreDestination = NULL, DateFinEmploi = NULL
                WHERE Id = @i
                """, ("@t", Ouvert(a)), ("@o", Ouvert(a) == "EC" ? remplacant?["ETBLS_NUM_ORDRE"] ?? 2 : 1), ("@i", a["ETBLS_ID_ETBLS"]));
        }
        var physique = nouveaux.Concat(anciens).Any(e => Ouvert(e) is "EPP" or "APA") || coches.Overlaps(["DOMI", "RUEPP", "CTEM"]) || (await q("SELECT * FROM dbo.INSCRIT_PP WHERE INSPP_ID_DSRCS = @s")).Count > 0;
        var lignes = new List<Dictionary<string, string>>();
        static void Fermeture(Dictionary<string, string> l, Dictionary<string, object?> ferme)
        {
            (l["Précision du devenir"], l["Fin d'emploi des salariés"]) = (T(ferme, "ETBLS_DESTINATION_AUTRE"), JourFr(ferme["ETBLS_DATE_CES_EMPLOI_SALARIE"]));
            if (l["Précision du devenir"].Length > 0) l["Devenir s'il ferme"] = "A";
        }
        async Task<Dictionary<string, string>> LigneAsync(string codes, Dictionary<string, object?>? n, string designation, bool avecAdresse, bool entier)
        {
            var l = new Dictionary<string, string> { ["Évènements"] = codes, ["Établissement"] = designation };
            if (n is null) return l;
            l["Déjà connu (oui ou non)"] = Vrai(n["ETBLS_DEJA_CONNU_TRANSFERT"]) ? "oui" : "non";
            var liste = codes.Split('+');
            if (liste.Any(c => c is "AACT" or "SACT" or "AACTS" or "AACT2" or "SACTS" or "MLGE" or "TEPMH") || entier)
            {
                var activite = (await LireAsync(v2, "SELECT * FROM dbo.ACTIVITE WHERE ACTVT_ID_ACTVT = @i", ("@i", n["ETBLS_ID_ACTVT"]))).FirstOrDefault() ?? [];
                (l["Activité"], l["Code NAF"], l["Nature de l'activité"]) = (ActiviteDAlors(T(activite, "ACTVT_ACTIVITE_DECLAREE")), T(activite, "ACTVT_CODE_NAF"), T(activite, "ACTVT_NATURE_ACTIVITES"));
            }
            var ancien = anciens.FirstOrDefault(a => Ouvert(a) == T(n, "ETBLS_TYPE_ADRESSE"));
            if (ancien is not null) Fermeture(l, ancien);
            if (ancien is not null && !entier && !l.ContainsKey("Code NAF"))
            {
                async Task<string> NafAsync(Dictionary<string, object?> x) => T((await LireAsync(v2, "SELECT * FROM dbo.ACTIVITE WHERE ACTVT_ID_ACTVT = @i", ("@i", x["ETBLS_ID_ACTVT"]))).FirstOrDefault() ?? [], "ACTVT_CODE_NAF");
                if (await NafAsync(n) is var naf && naf != await NafAsync(ancien)) l["Code NAF"] = naf.Length > 0 ? naf : "-";
            }
            if (T(n, "ETBLS_TYPE_ADRESSE") is not ("SPM" or "HRM"))
            {
                l["Origine du fonds"] = T(n, "ETBLS_ORIGINE_FONDS");
                if (!physique && !entier && ancien is not null && liste.Contains("TETS") && T(n, "ETBLS_ID_ACTVT").Length > 0 && !l.ContainsKey("Activité"))
                {
                    // L'activite que l'agent a corrigee en transferant (6906162).
                    async Task<string> DeclareeAsync(Dictionary<string, object?> x) => T((await LireAsync(v2, "SELECT * FROM dbo.ACTIVITE WHERE ACTVT_ID_ACTVT = @i", ("@i", x["ETBLS_ID_ACTVT"]))).FirstOrDefault() ?? [], "ACTVT_ACTIVITE_DECLAREE");
                    if (await DeclareeAsync(n) is { Length: > 0 } dite && dite != await DeclareeAsync(ancien)) l["Activité"] = ActiviteDAlors(dite);
                }
                if (physique && ancien is not null)
                {
                    async Task<Dictionary<string, object?>> SienneAsync(Dictionary<string, object?> x) => (await LireAsync(v2, "SELECT * FROM dbo.ACTIVITE WHERE ACTVT_ID_ACTVT = @i", ("@i", x["ETBLS_ID_ACTVT"]))).FirstOrDefault() ?? [];
                    var (neuve, vieille) = (await SienneAsync(n), await SienneAsync(ancien));
                    // Le formulaire porte aussi l'activite d'un transfert, que l'agent corrige parfois (6849574).
                    if (!l.ContainsKey("Activité") && T(neuve, "ACTVT_ACTIVITE_DECLAREE") is var redite && redite != T(vieille, "ACTVT_ACTIVITE_DECLAREE")) l["Activité"] = redite;
                    if (Vrai(neuve.GetValueOrDefault("ACTVT_ACTIVITE_AMBULANTE")) is var ambulante && ambulante != Vrai(vieille.GetValueOrDefault("ACTVT_ACTIVITE_AMBULANTE"))) l["Activité ambulante (oui ou non)"] = ambulante ? "oui" : "non";
                    if (Vrai(n["ETBLS_ACTIVITE_IDEM"]) != Vrai(ancien["ETBLS_ACTIVITE_IDEM"]) || T(n, "ETBLS_TYPE_ADRESSE") == "APA" && liste.Any(c => c is "AACT" or "SACT")) l["Même activité que le dossier (oui ou non)"] = Vrai(n["ETBLS_ACTIVITE_IDEM"]) ? "oui" : "non";
                }
                if (entier) l["Salariés (oui ou non)"] = Vrai(n["ETBLS_PRESENCE_SALARIE_OUI"]) ? "oui" : Vrai(n["ETBLS_PRESENCE_SALARIE_NON"]) ? "non" : "";
                if (entier && !physique) l["Même activité que la société (oui ou non)"] = Vrai(n["ETBLS_ACTIVITE_IDEM"]) ? "oui" : "";
                async Task<string> NatureAsync(Dictionary<string, object?> x) => T((await LireAsync(v2, "SELECT * FROM dbo.ACTIVITE WHERE ACTVT_ID_ACTVT = @i", ("@i", x["ETBLS_ID_ACTVT"]))).FirstOrDefault() ?? [], "ACTVT_NATURE_ACTIVITES");
                if (!entier && l.GetValueOrDefault("Nature de l'activité", "").Length == 0 && await NatureAsync(n) is var nature && ancien is not null && nature != await NatureAsync(ancien)) l["Nature de l'activité"] = nature.Length > 0 ? nature : "-";
                // L'activite ressaisie dans un transfert l'est avec sa nature, meme si celle-ci n'a pas change (6543744, 6805257).
                else if (!entier && !liste.Contains("AACT") && l.ContainsKey("Activité") && l.GetValueOrDefault("Nature de l'activité", "").Length == 0 && await NatureAsync(n) is { Length: > 0 } redite) l["Nature de l'activité"] = redite;
            }
            if ((liste.Any(c => c is "AACT" or "SACT" or "TETS") && T(n, "ETBLS_TYPE_ADRESSE") == "EPM" || !entier && !physique && liste.Any(DuFonds.Contains) && Vrai(n["ETBLS_ACTIVITE_IDEM"]) != Vrai(ancien?["ETBLS_ACTIVITE_IDEM"])) && _activiteDAlors is null) l["Même activité que la société (oui ou non)"] = Vrai(n["ETBLS_ACTIVITE_IDEM"]) ? "oui" : "non";
            if (!entier && T(n, "ETBLS_TYPE_ADRESSE") is not ("SPM" or "HRM") && ancien is not null && (Vrai(n["ETBLS_PRESENCE_SALARIE_OUI"]) != Vrai(ancien["ETBLS_PRESENCE_SALARIE_OUI"]) || Vrai(n["ETBLS_PRESENCE_SALARIE_NON"]) != Vrai(ancien["ETBLS_PRESENCE_SALARIE_NON"]))) l["Salariés (oui ou non)"] = Vrai(n["ETBLS_PRESENCE_SALARIE_OUI"]) ? "oui" : !Vrai(n["ETBLS_PRESENCE_SALARIE_NON"]) ? "-" : "non";
            string Change(string colonne) => T(n, colonne) is var v && v == T(ancien ?? [], colonne) && !entier ? "" : v.Length > 0 ? v : entier ? "" : "-";
            l["Enseigne"] = liste.Contains("ENSE") ? T(n, "ETBLS_ENSEIGNE") is { Length: > 0 } enseigne ? enseigne : "-" : Change("ETBLS_ENSEIGNE");
            l["Nom commercial"] = liste.Any(c => c is "NOCOM" or "NOCOP") ? T(n, "ETBLS_NOM_COMMERCIAL") is { Length: > 0 } nom ? nom : "-" : Change("ETBLS_NOM_COMMERCIAL");
            if (entier || liste.Contains("MDDA") || JourFr(n["ETBLS_DATE_DEBUT"]) != JourFr(ancien?["ETBLS_DATE_DEBUT"])) l["Date de début"] = JourFr(n["ETBLS_DATE_DEBUT"]);
            if (entier || liste.Any(c => c is "TETS" or "TSPP" or "TEPPM" or "TEPMH") || T(n, "ETBLS_NIC") != T(ancien ?? [], "ETBLS_NIC")) l["NIC"] = T(n, "ETBLS_NIC");
            if (liste.Contains("NODET")) l["Nom de domaine"] = T(n, "ETBLS_NOM_DOMAINE") is { Length: > 0 } domaine ? domaine : "-";
            // Le nom de domaine de la société, dit aussi de son établissement (6824304).
            else if (coches.Contains("NODOM")) l["Nom de domaine"] = Change("ETBLS_NOM_DOMAINE");
            // Un commercant dit l'occupation de son local quand il la remplit : vide, RIG v2 la vide.
            if (physique) foreach (var (champ, valeur) in Occupation(n)) l[champ] = valeur;
            if (liste.Contains("MLGE") && T(ancien ?? [], "ETBLS_DESTINATION_ETBLS_CFE") == "MGM") l["Devenir s'il ferme"] = "MGM";
            var a = await AdresseAsync(v2, n["ETBLS_ID_ADRBS"]);
            // Un commercant dont l'agent corrige l'adresse avec un autre changement, sans la dire transferee (6662715).
            if (physique && !avecAdresse && ancien is not null && await AdresseAsync(v2, ancien["ETBLS_ID_ADRBS"]) is var ailleurs) avecAdresse = Voie(a) != Voie(ailleurs) || T(a, "ADRBS_CODE_POSTAL") != T(ailleurs, "ADRBS_CODE_POSTAL");
            if (!avecAdresse) return l;
            (l["N° de voie"], l["Type de voie"], l["Voie"], l["Complément d'adresse"], l["Code postal"], l["Commune"]) =
                (NumeroVoie(a), T(a, "ADRBS_TYPE_VOIE"), T(a, "ADRBS_NOM_VOIE"), Complement(a), T(a, "ADRBS_CODE_POSTAL"), CommuneDe(a));
            l["Avant la voie (lieu-dit, bâtiment)"] = Avant(a);
            if (liste.Any(c => c is "TETS" or "TSPP" or "TEPPM" or "TEPMH") && ancien is not null && T(ancien, "ETBLS_DESTINATION_ETBLS_CFE") is "F" or "S" or "V" or "A" or "SEC" or "SI") l["Devenir s'il ferme"] = T(ancien!, "ETBLS_DESTINATION_ETBLS_CFE");
            if (liste.Contains("TSSM")) foreach (var (champ, valeur) in Occupation(n)) l[champ] = valeur;
            if (liste.Contains("TSSM") && T(n, "ETBLS_TYPE_ADRESSE") == "HRM") l["Greffe"] = T(n, "ETBLS_CODE_GREFFE");
            return l;
        }
        Dictionary<string, object?>? Type(string type) => nouveaux.FirstOrDefault(n => T(n, "ETBLS_TYPE_ADRESSE") == type);
        // L'ancien siege qui reste, etablissement secondaire (« C ») : pas une ouverture.
        var restant = anciens.Any(x => T(x, "ETBLS_DESTINATION_ETBLS_CFE") == "SEC") ? nouveaux.FirstOrDefault(n => T(n, "ETBLS_TYPE_ADRESSE") == "EC" && T(n, "ETBLS_CATEGORIE_ETBLS_CFE") == "ES" && adresseQuittee(n)) : null;
        bool adresseQuittee(Dictionary<string, object?> n) => T(n, "ETBLS_ETAT_ETBLS_CFE") == "C" || !coches.Overlaps(["OETSC", "OETSL", "OETSA"]);
        var (principal, siege, secondaire) = (coches.Overlaps(HorsRessort) ? null : Type("EPM") ?? Type("EPP") ?? Type("APA") ?? Type("ESM"), Type("SPM") ?? Type("HRM"), nouveaux.FirstOrDefault(n => T(n, "ETBLS_TYPE_ADRESSE") == "EC" && n != restant));
        // Le siege d'une transformation part dans un autre ressort : une ligne d'etablissement, avec le greffe qui la recoit (EcrivainTransformationRcs.cs).
        var part = DevientSecondaire(T((await q("SELECT DMND_CODE_PROSS FROM dbo.DEMANDE WHERE DMND_NUM_DEMANDE = @n")).Single(), "DMND_CODE_PROSS"));
        var surPlace = evenements.Select(x => T(x, "EVNRC_CODE_EVENEMENT_RCS")).Where(c => c is "AACT" or "SACT" or "ENSE" or "NOCOM" or "SNCOM" or "MDDA" or "RUE" or "TETS" || c == "TSPP" && !part || c is "NOCOP" or "SNCOP" or "NODET" or "AACT2" or "SACTS" or "ORIG" or "MLGE" or "MLOG" or "TEPPM" or "TEPMH" || DuFonds.Except(Ouvrent).Contains(c) || c == "AACTS" && anciens.All(a => Ouvert(a) != "EC")).Distinct().ToList();
        async Task<Dictionary<string, object?>> ActiviteDeAsync(Dictionary<string, object?> x) => (await LireAsync(v2, "SELECT * FROM dbo.ACTIVITE WHERE ACTVT_ID_ACTVT = @i", ("@i", x["ETBLS_ID_ACTVT"]))).FirstOrDefault() ?? [];
        if (coches.Contains("TSSEP") && siege is not null && !part)
        {
            var a = await AdresseAsync(v2, siege["ETBLS_ID_ADRBS"]);
            const string e = "Nouveau siège › ";
            (s[e + "Transfert du siège (TSSEP)"], s[e + "N° de voie"], s[e + "Type de voie"], s[e + "Voie"], s[e + "Complément d'adresse"], s[e + "Code postal"], s[e + "Commune"], s[e + "NIC"]) =
                ("true", NumeroVoie(a), T(a, "ADRBS_TYPE_VOIE"), T(a, "ADRBS_NOM_VOIE"), Complement(a), T(a, "ADRBS_CODE_POSTAL"), CommuneDe(a), T(siege, "ETBLS_NIC"));
            foreach (var (champ, valeur) in Occupation(siege)) s[e + champ] = valeur;
            if (T(siege, "ETBLS_NIC").Length == 0) s[e + "NIC"] = "-";
            if (principal is not null && anciens.FirstOrDefault(x => Ouvert(x) == "EPM") is { } avantLui && !anciens.Any(x => Ouvert(x) == "EC"))
            {
                if (principal["ETBLS_DATE_DEBUT"] is DateTime debutLui && !Equals(debutLui, avantLui["ETBLS_DATE_DEBUT"])) s[e + "Date de début d'activité"] = Jour(debutLui);
                foreach (var (champ, colonne, evenement) in new[] { ("Enseigne", "ETBLS_ENSEIGNE", "ENSE"), ("Nom commercial", "ETBLS_NOM_COMMERCIAL", "NOCOM") })
                    if (!coches.Contains(evenement) && !coches.Contains("SNCOM") && T(principal, colonne) is var neuf && neuf != T(avantLui, colonne)) s[e + champ] = neuf.Length > 0 ? neuf : "-";
            }
            var quitte = anciens.FirstOrDefault(x => Ouvert(x) == "EPM") ?? anciens.FirstOrDefault(x => Ouvert(x) == "SPM") ?? [];
            s[e + "Devenir de l'ancien établissement"] = T(quitte, "ETBLS_DESTINATION_ETBLS_CFE") switch { "S" => "Supprimé", "V" => "Vendu", "A" => "Autre", "SEC" => "Devient un établissement secondaire", _ => "" };
            (s[e + "Précision du devenir"], s[e + "Fin d'emploi des salariés"]) = (T(quitte, "ETBLS_DESTINATION_AUTRE"), Jour(quitte.GetValueOrDefault("ETBLS_DATE_CES_EMPLOI_SALARIE")));
            if (restant is not null) s[e + "NIC de l'ancien établissement"] = T(restant, "ETBLS_NIC");
            if (principal is not null) s[e + "Emploie des salariés"] = Vrai(principal["ETBLS_PRESENCE_SALARIE_OUI"]) ? "Oui" : Vrai(principal["ETBLS_PRESENCE_SALARIE_NON"]) ? "Non" : "Sans réponse";
            if (principal is not null) s[e + "Même activité que la société"] = Vrai(principal["ETBLS_ACTIVITE_IDEM"]) ? "Oui" : "Non";
            s[e + "Avant la voie (lieu-dit, bâtiment)"] = Avant(a);
            if (principal is not null && anciens.FirstOrDefault(x => Ouvert(x) == "EPM") is { } emmene)
            {
                s[e + "Origine du fonds"] = T(principal, "ETBLS_ORIGINE_FONDS") is { Length: > 0 } origine ? origine : "-";
                var (avant, apres) = (await ActiviteDeAsync(emmene), await ActiviteDeAsync(principal));
                if (!surPlace.Any(x => x is "AACT" or "SACT") && T(apres, "ACTVT_ACTIVITE_DECLAREE") != T(avant, "ACTVT_ACTIVITE_DECLAREE")) s[e + "Activité de l'établissement principal"] = ActiviteDAlors(T(apres, "ACTVT_ACTIVITE_DECLAREE"));
                // Le code NAF que l'agent a corrige en transferant (11 transferts sur 874 depuis le 01/09/2025 : 6801578).
                if (T(apres, "ACTVT_CODE_NAF") is var naf && naf != T(avant, "ACTVT_CODE_NAF")) s[e + "Code NAF"] = naf.Length > 0 ? naf : "-";
                if (T(apres, "ACTVT_NATURE_ACTIVITES") is var nature && (nature.Length > 0 || T(avant, "ACTVT_NATURE_ACTIVITES").Length > 0)) s[e + "Nature de l'activité"] = nature.Length > 0 ? nature : "-";
            }
        }
        if (coches.Contains("CESM") && anciens.FirstOrDefault(a => Ouvert(a) == "EPM") is { } cesse)
            (s["Cessation d'activité › Fin d'emploi des salariés"], s["Cessation d'activité › Devenir de l'établissement principal"]) =
                (Jour(cesse.GetValueOrDefault("ETBLS_DATE_CES_EMPLOI_SALARIE")), T(cesse, "ETBLS_DESTINATION_ETBLS_CFE") switch { "S" => "Supprimé", "V" => "Vendu", "A" => "Autre", _ => "Fermé" });
        if (surPlace.Count > 0)
            lignes.Add(await LigneAsync(string.Join("+", surPlace), principal ?? secondaire, principal is not null ? "" : anciens.Count == 0 ? "" : await DesignationAsync(v2, anciens.FirstOrDefault(a => Ouvert(a) == "EC") ?? anciens[0]), surPlace.Any(c => c is "RUE" or "TETS" or "TSPP" or "TEPPM" or "TEPMH"), false));
        if (coches.Contains("AACTS") && !surPlace.Contains("AACTS") && anciens.First(a => Ouvert(a) == "EC") is { } sonAncien)
            // Un secondaire sans NIC se designe par sa voie (6811224).
            lignes.Add(await LigneAsync("AACTS", secondaire, T(sonAncien, "ETBLS_NIC") is { Length: > 0 } sonNic ? sonNic : T(await AdresseAsync(v2, sonAncien["ETBLS_ID_ADRBS"]), "ADRBS_NOM_VOIE"), false, false));
        if (part && coches.FirstOrDefault(c => c is "TSSM" or "TSSEP" or "TSPP") is { } depart)
        {
            var parti = nouveaux.FirstOrDefault(n => T(n, "ETBLS_TYPE_ADRESSE") is "HRM" or "HRP") ?? [];
            var quitte = anciens.FirstOrDefault(a => Ouvert(a) == (depart == "TSPP" ? "EPP" : "SPM")) ?? anciens.FirstOrDefault() ?? [];
            var l = parti.Count == 0 ? new() { ["Évènements"] = depart, ["Établissement"] = "" } : await LigneAsync(depart, parti, depart == "TSPP" ? "" : "siège", true, false);
            (l["Greffe"], l["NIC"], l["Devenir s'il ferme"]) = (T(parti, "ETBLS_CODE_GREFFE"), T(parti, "ETBLS_NIC"), T(quitte, "ETBLS_DESTINATION_ETBLS_CFE"));
            lignes.Add(l);
        }
        else if (coches.Contains("TSSM")) lignes.Add(await LigneAsync("TSSM", siege, "siège", true, false));
        if (coches.Contains("RUEN")) lignes.Add(await LigneAsync("RUEN", siege, "siège", true, false));
        // Une notification : le greffe est celui de la ligne ecrite (TETSN, DAN), ou celui que nomme sa mention (HorsRessortAvantAsync).
        foreach (var c in coches.Where(HorsRessort.Contains))
        {
            var pris = nouveaux.FirstOrDefault(n => T(n, "ETBLS_TYPE_ADRESSE") is "EPM" or "EPP");
            lignes.Add(new() { ["Évènements"] = c, ["Établissement"] = "", ["Greffe"] = c is "TETSN" or "DAN" ? T(pris ?? [], "ETBLS_CODE_GREFFE") : _notifies.GetValueOrDefault(c, ""), ["NIC"] = c is "TETSN" or "DAN" ? T(pris ?? [], "ETBLS_NIC") : "",
                ["Devenir s'il ferme"] = c == "TETSN" && T(anciens.FirstOrDefault() ?? [], "ETBLS_DESTINATION_ETBLS_CFE") is "S" or "V" or "A" or "SI" ? T(anciens[0], "ETBLS_DESTINATION_ETBLS_CFE") : "" });
        }
        foreach (var c in coches.Where(c => c is "OETSL" or "OETSA")) lignes.Add(await LigneAsync(c, secondaire, "", true, true));
        if (coches.Contains("OETSC")) lignes.Add(await LigneAsync("OETSC", secondaire, "", true, true));
        if (coches.FirstOrDefault(c => c == "DACR" || Ouvrent.Contains(c)) is { } commence)
        {
            // L'adresse du siège, sauf un fonds repris ailleurs.
            var ailleurs = commence != "DACR" && principal is not null && (siege ?? (await q("SELECT * FROM dbo.ETABLISSEMENT WHERE ETBLS_ID_DSRCS = @s AND ETBLS_TYPE_ADRESSE IN ('SPM', 'HRM')")).FirstOrDefault()) is { } sonSiege
                && UneLigne(await AdresseAsync(v2, principal["ETBLS_ID_ADRBS"])) != UneLigne(await AdresseAsync(v2, sonSiege["ETBLS_ID_ADRBS"]));
            var debut = await LigneAsync(commence, principal, "", ailleurs, true);
            // L'agent de RIG v2 a vide le NIC que l'ecran proposait (celui du siege).
            if (debut.GetValueOrDefault("NIC", "").Length == 0 && !coches.Contains("TSSM")) debut["NIC"] = "-";
            lignes.Add(debut);
        }
        if (coches.Contains("FETS"))
            foreach (var ferme in anciens.Where(a => Ouvert(a) == "EC" && T(a, "ETBLS_ETAT_ETBLS_CFE") == "F").DefaultIfEmpty(anciens.FirstOrDefault(a => Ouvert(a) == "EC") ?? (nouveaux.Count == 0 ? anciens.FirstOrDefault() : null) ?? []))
            {
                var l = await LigneAsync("FETS", null, ferme.Count == 0 ? "" : Ouvert(ferme) is "EPP" or "APA" ? "principal" : await DesignationAsync(v2, ferme), false, false);
                l["Devenir s'il ferme"] = T(ferme, "ETBLS_DESTINATION_ETBLS_CFE");
                if (ferme.Count > 0) Fermeture(l, ferme);
                lignes.Add(l);
            }
        await FondsAvantAsync(v2, v3, q, s, textes, coches, nouveaux, anciens, lignes, dossier);
        await PreciserAsync(v3, lignes, anciens, dossier);
        s["Établissements › Établissements modifiés"] = Grille(lignes);
        if (coches.Contains("DACR") || coches.Overlaps(Ouvrent)) await ExecuterSqlAsync(v3, "UPDATE rcs.Dossier SET EstSansActivite = 1 WHERE Id = @s", ("@s", dossier));
        if (coches.Contains("MDDA")) await ExecuterSqlAsync(v3, "UPDATE rcs.Etablissement SET DateDebut = @d WHERE IdDossier = @s AND TypeAdresse IN ('EPM', 'EPP', 'APA')",
            ("@d", DateTime.ParseExact(entre("MDDA", @"Ancienne date : (\S+)"), "dd/MM/yyyy", CultureInfo.InvariantCulture)), ("@s", dossier));
        _ = sortie;
    }

    /// <summary>Le SQL qui retire de la base V3 les etablissements <paramref name="lesquels"/>, et ce qui n'est qu'a eux.</summary>
    private static string RetirerEtablissements(string lesquels) => string.Concat(new[] { "OrigineFonds", "NomDomaine", "ConditionExercice", "Entourage", "Activite" }
        .Select(t => $"DELETE FROM rcs.{t} WHERE IdEtablissement IN (SELECT Id FROM rcs.Etablissement WHERE {lesquels});\n")) + $"DELETE FROM rcs.Etablissement WHERE {lesquels};";

    // ------------------------------------------------------------------------------------------------ LES BENEFICIAIRES EFFECTIFS

    private static async Task BeneficiairesAvantAsync(SqlConnection v2, SqlConnection v3, Func<string, Task<List<Dictionary<string, object?>>>> q, Dictionary<string, string> s, Dictionary<string, object?> d, HashSet<string> coches, int dossier)
    {
        var declaration = (await q("SELECT * FROM dbo.EVENEMENT_RCS WHERE EVNRC_ID_ACTRC IN (@a, @b) AND EVNRC_CODE_EVENEMENT_RCS IN ('MBE', 'MBEG', 'BEFH', 'BEF')")).FirstOrDefault();
        if (declaration is null) return;
        const string e = "Bénéficiaires effectifs › ";
        s[e + "Nature de la déclaration"] = T(declaration, "EVNRC_CODE_EVENEMENT_RCS") switch { "MBEG" => "Modification gratuite", "BEFH" => "Régularisation", "BEF" => "Première déclaration", _ => "Modification" };
        if (declaration["EVNRC_DATE_EFFET"] is not null) s[e + "Date d'effet"] = Jour(declaration["EVNRC_DATE_EFFET"]);
        // Les signalements de divergence que cette declaration a regles et factures : de nouveau en cours.
        if ((await q("SELECT * FROM dbo.ARTICLE_UTILISE WHERE ARTUT_NUM_DEMANDE = @n")).Any(a => T(a, "ARTUT_CODE_ARTICLE") is var c && (c.EndsWith("-BEDIV", StringComparison.Ordinal) || c.EndsWith("-BEDIVLR", StringComparison.Ordinal))))
        {
            s[e + "Signalements de divergence traités"] = "true";
            foreach (var v in await q("SELECT * FROM dbo.DIVERGENCE WHERE DIVER_ID_DSRCS = @s AND DIVER_STATUS = 1"))
                if (v["DIVER_DATE_MODIFICATION"] is DateTime regle && regle >= Convert.ToDateTime(d["DMND_DATE_CREATION"], CultureInfo.InvariantCulture) && regle.Date <= _jourSource)
                    await ExecuterSqlAsync(v3, "UPDATE rcs.Divergence SET Statut = 0 WHERE IdV2 = @i", ("@i", v["DIVER_ID_DIVER"]));
        }
        var (nouveaux, modifies, partants, parts) = (new List<Dictionary<string, string>>(), new List<Dictionary<string, string>>(), new List<Dictionary<string, string>>(), new List<Dictionary<string, string>>());
        foreach (var b in await q($"SELECT * FROM dbo.BENEFICIAIRE_EFFECTIF LEFT JOIN dbo.BEN_EFFEC_MODAL_CTRL ON BENMC_ID_BENEF = BENEF_ID_BENEF WHERE {BenefDuJour} ORDER BY BENEF_ID_BENEF"))
        {
            var (id, nom, prenoms) = (b["BENEF_ID_BENEF"], T(b, "BENEF_PATRONYME"), T(b, "BENEF_PRENOM_ETAT_CIVIL"));
            var ligne = new Dictionary<string, string> { ["Nom"] = nom, ["Prénoms"] = prenoms };
            if (T(b, "BENEF_TYPE_MODIF_BE") == "P")
            {
                ligne["Date de départ"] = JourFr(b["BENEF_DEPART_DATE"]);
                partants.Add(ligne);
                await ExecuterSqlAsync(v3, "UPDATE rcs.BeneficiaireEffectif SET EstSupprime = 0, TypeModification = NULL, DateDepart = NULL, ModifieLe = NULL WHERE IdV2 = @i", ("@i", id));
                continue;
            }
            (ligne["% du capital"], ligne["% des droits de vote"], ligne["Date d'effet"]) = (T(b, "BENMC_CAPITAL_PCT_TOTAL"), T(b, "BENMC_DROITVOTE_PCT_TOTAL"), JourFr(b["BENEF_DATE_EFFET"]));
            // Cree ce jour, puis modifie par une demande suivante (6988425) : nouveau.
            if (T(b, "BENEF_TYPE_MODIF_BE") == "N" || (b["BENEF_CREATE_DATE"] as DateTime?)?.Date == _jourSource)
            {
                if (b["BENEF_ID_DRGNT"] is { } lien) ligne["Dirigeant"] = T((await LireAsync(v2, "SELECT * FROM dbo.DIRIGEANT WHERE DRGNT_ID_DRGNT = @i", ("@i", lien))).FirstOrDefault() ?? [], "DRGNT_FONCTION_DIRIGEANT");
                else
                {
                    var a = await AdresseAsync(v2, b["BENEF_ID_ADRBS"]);
                    foreach (var (champ, colonne) in new[] { ("Civilité", "CIVILITE"), ("Nom d'usage", "NOM_USAGE"), ("Lieu de naissance", "LIEU_NAISSANCE"), ("Département de naissance", "DEPARTEMENT_NAISS"), ("Pays de naissance", "PAYS"), ("Nationalité", "NATIONALITE") })
                        ligne[champ] = T(b, "BENEF_" + colonne);
                    ligne["Date de naissance"] = JourFr(b["BENEF_DATE_NAISSANCE"]);
                    (ligne["Voie"], ligne["Code postal"], ligne["Commune"], ligne["Pays"]) = (Voie(a), T(a, "ADRBS_CODE_POSTAL"), CommuneDe(a), Pays(a));
                }
                nouveaux.Add(ligne);
                await ExecuterSqlAsync(v3, """
                    DELETE v FROM rcs.BeneficiaireEffectifVersion AS v JOIN rcs.BeneficiaireEffectif AS x ON x.Id = v.IdBeneficiaireEffectif WHERE x.IdV2 = @i;
                    UPDATE t SET IdBeneficiaireEffectif = NULL FROM rcs.DivergenceDetail AS t JOIN rcs.BeneficiaireEffectif AS x ON x.Id = t.IdBeneficiaireEffectif WHERE x.IdV2 = @i;
                    DELETE FROM rcs.BeneficiaireEffectif WHERE IdV2 = @i
                    """, ("@i", id));
            }
            else
            {
                modifies.Add(ligne);
                await ExecuterSqlAsync(v3, "UPDATE rcs.BeneficiaireEffectif SET TypeModification = NULL, ModifieLe = NULL WHERE IdV2 = @i", ("@i", id));
            }
            foreach (var (m, mode) in new[] { ("DIRECT", "directe"), ("INDIVI", "indivision"), ("PM", "personne morale") })
                foreach (var (n, nature) in new[] { ("plein", "pleine propriété"), ("nue", "nue-propriété"), ("usu", "usufruit") })
                    if ((m, n) != ("DIRECT", "plein") && (T(b, $"BENMC_CAP_{m}_{n}"), T(b, $"BENMC_DV_{m}_{n}")) is var (c, v) && (c is not ("" or "0") || v is not ("" or "0")))
                        parts.Add(new() { ["Bénéficiaire"] = $"{nom} {prenoms}", ["Mode"] = mode, ["Nature"] = nature, ["% du capital"] = c, ["% des droits de vote"] = v });
            // Le total d'un mode que ses natures n'expliquent pas (6880442 : « indivision 33,33 % », rien d'autre ; 6903201 : l'usufruit, dont le capital n'a pas de colonne) : sur la part en usufruit, sinon une part sans nature.
            foreach (var (m, mode) in new[] { ("INDIVI", "indivision"), ("PM", "personne morale") })
            {
                double Manque(string droit) => Math.Round(Nombre($"BENMC_{droit}_{m}_total") - new[] { "plein", "nue", "usu" }.Sum(n => Nombre($"BENMC_{droit}_{m}_{n}")), 2);
                var (c, v) = (Manque("CAP"), Manque("DV"));
                if (c <= 0 && v <= 0) continue;
                static string Dit(double p) => p > 0 ? p.ToString(CultureInfo.InvariantCulture) : "";
                var usufruit = v <= 0 ? parts.FirstOrDefault(x => x["Bénéficiaire"] == $"{nom} {prenoms}" && x["Mode"] == mode && x["Nature"] == "usufruit") : null;
                if (usufruit is not null) usufruit["% du capital"] = Dit(c);
                else parts.Add(new() { ["Bénéficiaire"] = $"{nom} {prenoms}", ["Mode"] = mode, ["Nature"] = "non précisée", ["% du capital"] = Dit(c), ["% des droits de vote"] = Dit(v) });
            }
            // La pleine propriete directe se deduit du total ; l'agent de RIG v2 en a parfois saisi une autre.
            var (directe, vote) = (Nombre("BENMC_CAP_DIRECT_plein"), Nombre("BENMC_DV_DIRECT_plein"));
            if (parts.Any(x => x["Bénéficiaire"] == $"{nom} {prenoms}") && (Deduite("CAP", "BENMC_CAPITAL_PCT_TOTAL") != directe || Deduite("DV", "BENMC_DROITVOTE_PCT_TOTAL") != vote))
                parts.Add(new() { ["Bénéficiaire"] = $"{nom} {prenoms}", ["Mode"] = "directe", ["Nature"] = "pleine propriété", ["% du capital"] = T(b, "BENMC_CAP_DIRECT_plein") is { Length: > 0 } c0 ? c0 : "0", ["% des droits de vote"] = T(b, "BENMC_DV_DIRECT_plein") is { Length: > 0 } v0 ? v0 : "0" });
            double Nombre(string colonne) => b.GetValueOrDefault(colonne) is { } valeur ? Convert.ToDouble(valeur, CultureInfo.InvariantCulture) : 0;
            double Deduite(string droit, string total) => Math.Max(0, Math.Round(Nombre(total) - new[] { "DIRECT", "INDIVI", "PM" }.SelectMany(m => new[] { "plein", "nue", "usu" }, (m, n) => (m, n)).Where(x => x != ("DIRECT", "plein")).Sum(x => Nombre($"BENMC_{droit}_{x.m}_{x.n}"))
                - new[] { "INDIVI", "PM" }.Sum(m => Math.Max(0, Nombre($"BENMC_{droit}_{m}_total") - new[] { "plein", "nue", "usu" }.Sum(n => Nombre($"BENMC_{droit}_{m}_{n}")))), 2));
        }
        (s[e + "Nouveaux bénéficiaires"], s[e + "Bénéficiaires modifiés"], s[e + "Bénéficiaires qui partent"], s[e + "Modalités de détention"]) = (Grille(nouveaux), Grille(modifies), Grille(partants), Grille(parts));
        _ = (d, coches, dossier);
    }

    /// <summary>L'adresse comme l'agent la tape : « 16 bis », « BP 12 » en complement, « GRENOBLE CEDEX 1 », le code d'un pays etranger.</summary>
    private static string NumeroVoie(Dictionary<string, object?> a) => $"{T(a, "ADRBS_NUM_VOIE")} {T(a, "ADRBS_COMPLEMENT_NO")}".Trim();
    private static string Complement(Dictionary<string, object?> a) => $"{(T(a, "ADRBS_BOITE_POSTALE") is { Length: > 0 } bp ? $"BP {bp} " : "")}{T(a, "ADRBS_SUITE_ADRESSE")}".Trim();
    private static string Avant(Dictionary<string, object?> a) => T(a, "ADRBS_PRE_ADRESSE");
    private static string UneLigne(Dictionary<string, object?> a) => $"{Avant(a)} {NumeroVoie(a)} {T(a, "ADRBS_TYPE_VOIE")} {T(a, "ADRBS_NOM_VOIE")} {Complement(a)} {T(a, "ADRBS_CODE_POSTAL")} {CommuneDe(a)}".ToUpperInvariant();
    private static string CommuneDe(Dictionary<string, object?> a) => $"{T(a, "ADRBS_LOCALITE_POSTALE")}{(T(a, "ADRBS_CEDEX") is { Length: > 0 } cedex ? $" CEDEX {(cedex == "." ? "" : cedex)}" : "")}".Trim();
    private static string Pays(Dictionary<string, object?> a) => T(a, "ADRBS_PAYS") is "FRA" ? "" : T(a, "ADRBS_PAYS");

    /// <summary>L'occupation du siege et son contrat de domiciliation.</summary>
    private static IEnumerable<(string Champ, string Valeur)> Occupation(Dictionary<string, object?> siege) =>
        [("Occupation du local", T(siege, "ETBLS_STATUT_LOCAL")), ("Domiciliataire", T(siege, "ETBLS_DOMICILIATAIRE")), ("SIREN du domiciliataire", T(siege, "ETBLS_SIREN_DOMICI")), ("Greffe du domiciliataire", T(siege, "ETBLS_STATUT_LOCAL") == "D" ? T(siege, "ETBLS_CODE_GREFFE_2") : ""), ("Date de domiciliation", JourFr(siege["ETBLS_DATE_DOMICILIATION"]))];

    /// <summary>Le dirigeant que l'action a fait partir ou a clos revient : actif, a son rang, sans action ni modification.</summary>
    private static Task RouvrirAsync(SqlConnection v3, int id) => ExecuterSqlAsync(v3, """
        UPDATE rcs.Dirigeant SET EstSupprime = 0, DateFin = NULL, ModificationCfe = NULL, IdAction = NULL, Ordre = CASE WHEN Ordre >= 100000 THEN Ordre - 100000 ELSE Ordre END
        WHERE IdV2 = @i
        """, ("@i", id));

    /// <summary>Le dirigeant que l'action a fait entrer n'est pas encore la : sa ligne quitte SA copie, avec ses representants. Le beneficiaire qui le vise reste, sans ce lien.</summary>
    private static Task RetirerAsync(SqlConnection v3, int id) => ExecuterSqlAsync(v3, """
        UPDATE b SET IdDirigeant = NULL FROM rcs.BeneficiaireEffectif AS b JOIN rcs.Dirigeant AS d ON d.Id = b.IdDirigeant WHERE d.IdV2 = @i;
        UPDATE b SET IdDirigeant = NULL FROM rcs.BeneficiaireEffectifVersion AS b JOIN rcs.Dirigeant AS d ON d.Id = b.IdDirigeant WHERE d.IdV2 = @i;
        DELETE r FROM rcs.RepresentantPermanent AS r JOIN rcs.Dirigeant AS d ON d.Id = r.IdDirigeant WHERE d.IdV2 = @i;
        DELETE FROM rcs.Dirigeant WHERE IdV2 = @i
        """, ("@i", id));
}
