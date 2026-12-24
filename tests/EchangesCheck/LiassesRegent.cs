using System.Globalization;
using System.Xml.Linq;
using Microsoft.Data.SqlClient;
using RigV3.Bancs;
using RigV3.Base;
using RigV3.Contrats.EcransGeneres;
using RigV3.Serveur.Import;
using RigV3.Serveur.Socle.Comptes;
using RigV3.Serveur.Socle.EcransGeneres;
using RigV3.Serveur.Socle.Echanges;

// La liasse REGENT que le greffe émet (lot 15 du plan-9ec7f16d, Serveur/Socle/Echanges/LiassesRegent.cs). De vraies liasses de RIG v2, tirées au sort par évènement dans RIG_DEV :
// la V3 part des DONNÉES du dossier et son XML est comparé caractère par caractère à celui que RIG v2 a gardé (CFE_LIASSE_XML_FILE.LIAFILE_XML), organismes compris.
//   --regent [n]        n liasses par évènement (20 par défaut), avec RIGV3_FORMALITES_REFERENCE=RIG_DEV ;
//   --regent-refus      toutes celles depuis le 01/07/2025 : ce que la V3 refuse encore, compté par motif.
internal static partial class BancDemat
{
    private static readonly string[] TablesRegent = ["ETABLISSEMENT", "ACTIVITE", "ENTOURAGE", "MUTATION_FONDS", "PASSAGE_CFE", "INFO_CFE", "DEMANDE", "DEMAT_LIASSE_CFE", "ORIGINE_FONDS", "DESTINATION_ETBLS_CFE",
        "JOURNAL_ANNONCES", "NATURE_ACTIVITES", "ACTIVITE_ORIGINE_CFE", "CFE_LIASSE_XML_FILE", "CFE_LIASSE_XML"];
    private const string EvenementsRegent = "'29M','94M','40M','94P','51M','40P','96M','29P','21P','96P','61M','52M','41P','60M'";

    public static async Task RegentAsync(string racine, Action<bool, string> exiger, int parEvenement, bool refus)
    {
        await using var commune = await BaseJetable.CreerAsync("RegentEdi");
        await using var greffe = await BaseJetable.CreerAsync("RegentGreffe");
        var (edi, cn) = (commune.Connexion, greffe.Connexion);
        foreach (var b in new[] { commune, greffe }) await Migrateur.AppliquerAsync(b.Connexion, Path.Combine(racine, "Base", "migrations"));
        if (Environment.GetEnvironmentVariable("RIGV3_FORMALITES_REFERENCE") != "RIG_DEV") { Console.WriteLine("Liasses REGENT réelles : non jouées, RIGV3_FORMALITES_REFERENCE=RIG_DEV requis."); return; }
        await StructureRegentAsync(cn);
        // Hors des liasses recalculées dans la base d'essai (émetteur « GIMPO ») après la copie de production.
        var tirees = await Lignes(RigDev, $"""
            SELECT * FROM (SELECT f.LIAFILE_ID_LIAFILE id, f.LIAFILE_ID_ACTRC action_, f.LIAFILE_LISTE_CODE_EVT evt, f.LIAFILE_XML x, a.ACTRC_ID_DSRCS dossier, a.ACTRC_ID_PSSCF passage,
                    ROW_NUMBER() OVER (PARTITION BY f.LIAFILE_LISTE_CODE_EVT ORDER BY HASHBYTES('MD5', CONCAT('{Graine}', f.LIAFILE_ID_LIAFILE))) rang, COUNT(*) OVER (PARTITION BY f.LIAFILE_LISTE_CODE_EVT) total
                FROM dbo.CFE_LIASSE_XML_FILE f JOIN dbo.ACTION_RCS a ON a.ACTRC_ID_ACTRC = f.LIAFILE_ID_ACTRC
                WHERE f.LIAFILE_DATE_CREATION BETWEEN '20250701' AND '20260401' AND f.LIAFILE_XML LIKE '%<Emetteur>G3802</Emetteur>%' {(refus ? "" : $"AND f.LIAFILE_LISTE_CODE_EVT IN ({EvenementsRegent})")}) t
            WHERE rang <= {(refus ? 100000 : parEvenement)} ORDER BY total DESC, evt, rang
            """);
        var bilan = new List<(string Evt, int Total, bool Egal, string? Motif)>();
        await using var cnGreffe = new SqlConnection(cn);
        await cnGreffe.OpenAsync();
        foreach (var lot in tirees.Chunk(200))
        {
            await DossiersRegentAsync(cn, lot);
            var organismes = (await Lignes(cn, "SELECT LIAXML_ID_LIAFILE f, RTRIM(LIAXML_DESTINATAIRE) d FROM v2.CFE_LIASSE_XML ORDER BY LIAXML_ID_LIAXML")).ToLookup(l => (int)l["f"]!, l => (string)l["d"]!);
            foreach (var t in lot)
            {
                var (evt, attendu, id) = ((string)t["evt"]!, (string)t["x"]!, (int)t["id"]!);
                string? motif;
                await using (var tx = (SqlTransaction)await cnGreffe.BeginTransactionAsync())
                {
                    await RemonterAsync(cnGreffe, tx, (int)t["dossier"]!, (int)t["action_"]!);
                    var g = new GesteEnCours(cnGreffe, tx, new GesteEcran(TypeGeste.Creer, [], new Dictionary<string, string>()), new Appelant(0, "banc", "banc", false, false, false), DateTime.Now, null!);
                    var emission = DateTime.ParseExact(XDocument.Parse(attendu).Root!.Element("DateHeureEmission")!.Value, "yyyy-MM-ddTHH:mm:ss", CultureInfo.InvariantCulture);
                    try
                    {
                        var l = await LiassesRegent.RedigerAsync(g, Greffe, (int)t["action_"]!, emission, default);
                        motif = l is null ? "aucun évènement transmis" : l.Xml != attendu ? EcartRegent(attendu, l.Xml) : !l.Destinataires.SequenceEqual(organismes[id]) ? "organismes" : string.Join(";", l.Evenements) != evt ? "évènements" : null;
                    }
                    catch (InvalidDataException e) { motif = "refusée : " + e.Message; }
                }
                bilan.Add((evt, (int)t["total"]!, motif is null, motif));
                if (motif is null || refus) continue;
                Console.WriteLine($"  écart {evt} liasse {id} : {motif}");
                if (Environment.GetEnvironmentVariable("RIGV3_REGENT_DETAIL") != "1") continue;
                // De quoi trancher un écart : l'état d'aujourd'hui des lieux et des évènements (numéros et codes seuls, aucune donnée personnelle).
                foreach (var l in await Lignes(cn, $"SELECT ETBLS_ID_ETBLS i, RTRIM(ETBLS_TYPE_ADRESSE) t, RTRIM(ETBLS_ETAT_ETBLS_CFE) e, ETBLS_ID_ACTRC d, ETBLS_ID_ACTRC_FIN f, ETBLS_SUPPRIME s, RTRIM(ETBLS_CATEGORIE_ETBLS_CFE) c, ETBLS_ID_ADRBS a FROM v2.ETABLISSEMENT WHERE ETBLS_ID_DSRCS = {t["dossier"]}"))
                    Console.WriteLine($"      action {t["action_"]} lieu {string.Join(" | ", l.Select(x => $"{x.Key}={x.Value}"))}");
                foreach (var code in System.Text.RegularExpressions.Regex.Matches(motif, @"\.3 « (\d{5}) »").Select(m => m.Groups[1].Value).Distinct())
                    foreach (var l in await Lignes(cn, $"SELECT Id, Nom, CodePostal, CodeInsee, EstPerime FROM ref.Commune WHERE CodeInsee = '{code}'"))
                        Console.WriteLine($"      commune {string.Join(" | ", l.Select(x => $"{x.Key}={x.Value}"))}");
                foreach (var l in await Lignes(cn, $"SELECT e.TypeEvenement c, t.EvenementsNfeaiEmission n FROM rcs.EvenementRegistre e JOIN rcs.TypeEvenementRegistre t ON t.Code = e.TypeEvenement WHERE e.IdAction = {t["action_"]}"))
                    Console.WriteLine($"      évènement {l["c"]} -> {l["n"]}");
            }
        }
        if (refus)
        {
            foreach (var m in bilan.Where(b => b.Motif is not null).GroupBy(b => b.Motif!.StartsWith("refusée") ? b.Motif! : "écart : " + string.Join(", ", b.Motif!.Split(", ").Select(x => x.Split(" « ")[0]))).OrderByDescending(m => m.Count()))
                Console.WriteLine($"  {m.Count(),5}  {m.Key}");
        }
        foreach (var e in bilan.GroupBy(b => b.Evt).Where(e => !refus || e.Any(b => !b.Egal))) Console.WriteLine($"  {e.Key,-6} {e.First().Total,5} liasses depuis le 01/07/2025 : {e.Count(b => b.Egal)} identiques sur {e.Count()}");
        var egales = bilan.Count(b => b.Egal);
        var usage = bilan.GroupBy(b => b.Evt).Sum(e => e.First().Total * (double)e.Count(b => b.Egal) / e.Count()) / Math.Max(1, bilan.GroupBy(b => b.Evt).Sum(e => e.First().Total));
        exiger(bilan.Count > 0 && egales >= 0.9 * bilan.Count && usage >= 0.9, $"liasses REGENT {(refus ? "toutes" : "tirées au sort")} : {egales}/{bilan.Count} au caractère près comme RIG v2, {100 * usage:0.0} % en usage");
    }

    /// <summary>
    /// Les établissements du dossier tels qu'ils étaient le jour de la liasse : RIG_DEV est lue des mois après, et une formalité POSTÉRIEURE a pu déplacer le siège ou fermer l'établissement.
    /// Postérieure : inscrite après (ACTION_RCS.ACTRC_ID_INSRC). Son établissement disparaît ; celui qu'elle a clos est rouvert (« ASM » redevient « SPM »). Joué dans la transaction du cas, annulée ensuite.
    /// </summary>
    private static async Task RemonterAsync(SqlConnection cn, SqlTransaction tx, int dossier, int action)
    {
        await using var cmd = new SqlCommand("""
            DECLARE @rang int = (SELECT ISNULL(IdInscriptionRegistre, 2147483647) FROM rcs.Action WHERE Id = @a);
            -- Un lieu corrigé sur place n'a pas gardé son état d'avant : rien à remonter.
            IF NOT EXISTS (SELECT 1 FROM v2.ETABLISSEMENT e LEFT JOIN rcs.Action a ON a.Id = e.ETBLS_ID_ACTRC WHERE e.ETBLS_ID_DSRCS = @d AND (a.Id IS NULL OR a.Id = @a OR ISNULL(a.IdInscriptionRegistre, 2147483647) <= @rang)) RETURN;
            DELETE e FROM v2.ETABLISSEMENT e JOIN rcs.Action a ON a.Id = e.ETBLS_ID_ACTRC WHERE e.ETBLS_ID_DSRCS = @d AND a.Id <> @a AND ISNULL(a.IdInscriptionRegistre, 2147483647) > @rang;
            UPDATE e SET ETBLS_ID_ACTRC_FIN = NULL, ETBLS_SUPPRIME = 0, ETBLS_DATE_CES_EMPLOI_SALARIE = NULL, ETBLS_ETAT_ETBLS_CFE = CASE WHEN e.ETBLS_ID_ACTRC IS NULL THEN NULL ELSE 'O' END,
                ETBLS_TYPE_ADRESSE = CASE WHEN RTRIM(e.ETBLS_TYPE_ADRESSE) IN ('ASM', 'AEPM', 'AEPP', 'AEC', 'AESM', 'AHRM') THEN REPLACE(STUFF(RTRIM(e.ETBLS_TYPE_ADRESSE), 1, 1, ''), 'SM', CASE WHEN RTRIM(e.ETBLS_TYPE_ADRESSE) = 'ASM' THEN 'SPM' ELSE 'SM' END) ELSE e.ETBLS_TYPE_ADRESSE END
            FROM v2.ETABLISSEMENT e JOIN rcs.Action a ON a.Id = e.ETBLS_ID_ACTRC_FIN WHERE e.ETBLS_ID_DSRCS = @d AND a.Id <> @a AND ISNULL(a.IdInscriptionRegistre, 2147483647) > @rang;
            """, cn, tx);
        cmd.Parameters.AddWithValue("@d", dossier);
        cmd.Parameters.AddWithValue("@a", action);
        await cmd.ExecuteNonQueryAsync();
    }

    /// <summary>Les rubriques qui diffèrent, la valeur de RIG v2 puis celle de la V3.</summary>
    private static string EcartRegent(string attendu, string obtenu)
    {
        static List<string> Feuilles(string x) => [.. XDocument.Parse(x).Descendants().Where(e => !e.HasElements).Select(e => $"{e.Parent?.Name}/{e.Name} « {e.Value} »")];
        var (a, b) = (Feuilles(attendu), Feuilles(obtenu));
        var (moins, plus) = (a.Except(b).Take(4).ToList(), b.Except(a).Take(4).ToList());
        return moins.Count + plus.Count == 0 ? "ordre ou répétition" : string.Join(", ", moins.Select(m => "-" + m).Concat(plus.Select(p => "+" + p)));
    }

    // Les tables v2 lues, telles que RIG_DEV les définit, sans contrainte ; les listes par la carte de l'import (mêmes colonnes, mêmes noms).
    private static async Task StructureRegentAsync(string cn)
    {
        await Jouer(cn, "IF SCHEMA_ID('v2') IS NULL EXEC('CREATE SCHEMA v2')");
        foreach (var t in TablesRegent)
        {
            var colonnes = await Lignes(RigDev, $"SELECT COLUMN_NAME n, DATA_TYPE t, CHARACTER_MAXIMUM_LENGTH l, NUMERIC_PRECISION p, NUMERIC_SCALE s FROM INFORMATION_SCHEMA.COLUMNS WHERE TABLE_NAME = '{t}' AND DATA_TYPE NOT IN ('image', 'timestamp') ORDER BY ORDINAL_POSITION");
            string Type(Dictionary<string, object?> c) => (string)c["t"]! switch
            {
                "varchar" or "char" or "nvarchar" => $"{c["t"]}({(c["l"] is -1 ? "max" : c["l"])})", "text" => "varchar(max)", "decimal" or "numeric" => $"decimal({c["p"]}, {c["s"]})", var autre => autre
            };
            await Jouer(cn, $"IF OBJECT_ID('v2.{t}') IS NULL CREATE TABLE v2.{t} ({string.Join(", ", colonnes.Select(c => $"[{c["n"]}] {Type(c)} NULL"))});");
        }
        await Jouer(cn, string.Concat(new[] { "rcs.Action", "rcs.Dossier", "rcs.EvenementRegistre", "rcs.TypeEvenementRegistre", "rcs.Adresse", "rcs.Identite", "rcs.DossierMorale", "rcs.DossierPhysique", "ref.Greffe", "ref.Commune", "ref.InformationGreffe" }
            .Select(t => $"IF OBJECT_ID('{t}') IS NOT NULL ALTER TABLE {t} NOCHECK CONSTRAINT ALL;")));
        foreach (var t in new[] { "ORIGINE_FONDS", "DESTINATION_ETBLS_CFE", "JOURNAL_ANNONCES", "NATURE_ACTIVITES", "ACTIVITE_ORIGINE_CFE" }) await CopierLignes(RigDev, cn, "dbo." + t, "1=1", "v2." + t);
        foreach (var (t, voulues) in new (string, string[])[]
        {
            ("CIVILITE", ["Code", "Libelle", "CodeNfeaiEmission"]), ("TYPE_VOIE", ["Code", "Libelle", "CodeNfeaiEmission"]), ("PAYS", ["Code", "Libelle", "CodeNfeaiEmission", "CodeGeographiqueNfeai"]),
            ("FORME_JURIDIQUE_UTI", ["Code", "Libelle", "CodeNfeaiEmission"]), ("CODE_GREFFE", ["Code", "Libelle", "CodeNfeaiEmission"]), ("INFO_GREFFE", ["CodeGreffe", "CodeGreffePourAdresse"]),
            ("COMMUNE", ["Id", "Nom", "CodePostal", "CodeInsee", "CodeGreffe", "EstPerime", "DestinataireMetiers", "DestinataireUrssaf", "DestinataireInsee", "DestinataireAgriculture", "DestinataireRsi"])
        })
            await VerserAsync(cn, "ref." + Referentiels.DeV2(t)!.V3, $"SELECT {string.Join(", ", voulues.Select(c => $"{Referentiels.DeV2(t)!.Colonnes.Single(x => x.V3 == c).V2} AS {c}"))} FROM dbo.{t}");
        var evenement = Registre.Tables.Single(x => x.V2 == "CODE_EVENEMENT_RCS");
        await VerserAsync(cn, "rcs.TypeEvenementRegistre", $"SELECT {string.Join(", ", new[] { "Code", "Libelle", "LibelleDeveloppe", "EvenementsNfeaiEmission" }.Select(c => $"{evenement.Colonnes.Single(x => x.V3 == c).V2} AS {c}"))} FROM dbo.CODE_EVENEMENT_RCS");
    }

    private static async Task VerserAsync(string cible, string table, string sql)
    {
        await using var source = new SqlConnection(RigDev);
        await source.OpenAsync();
        await using var cmd = new SqlCommand(sql, source) { CommandTimeout = 300 };
        await using var r = await cmd.ExecuteReaderAsync();
        using var copie = new SqlBulkCopy(cible, SqlBulkCopyOptions.KeepIdentity) { DestinationTableName = table, BulkCopyTimeout = 300 };
        for (var i = 0; i < r.FieldCount; i++) copie.ColumnMappings.Add(r.GetName(i), r.GetName(i));
        await copie.WriteToServerAsync(r);
    }

    private static async Task DossiersRegentAsync(string cn, IReadOnlyList<Dictionary<string, object?>> lot)
    {
        string Ids(string c) => string.Join(",", lot.Select(l => l[c]).OfType<int>().Distinct());
        var (dossiers, actions, passages) = (Ids("dossier"), Ids("action_"), Ids("passage"));
        await Jouer(cn, "DELETE FROM rcs.EvenementRegistre; DELETE FROM rcs.Action; DELETE FROM rcs.DossierMorale; DELETE FROM rcs.DossierPhysique; DELETE FROM rcs.Dossier; DELETE FROM rcs.Identite; DELETE FROM rcs.Adresse;"
            + string.Concat(new[] { "ETABLISSEMENT", "ACTIVITE", "ENTOURAGE", "MUTATION_FONDS", "PASSAGE_CFE", "INFO_CFE", "DEMANDE", "DEMAT_LIASSE_CFE", "CFE_LIASSE_XML" }.Select(t => $"DELETE FROM v2.{t};")));
        Task Copier(string t, string filtre) => CopierLignes(RigDev, cn, "dbo." + t, filtre, "v2." + t);
        var lieux = $"SELECT ETBLS_ID_ETBLS FROM dbo.ETABLISSEMENT WHERE ETBLS_ID_DSRCS IN ({dossiers})";
        await Copier("ETABLISSEMENT", $"ETBLS_ID_DSRCS IN ({dossiers})");
        await Copier("ACTIVITE", $"ACTVT_ID_DSRCS IN ({dossiers}) OR ACTVT_ID_ACTVT IN (SELECT ETBLS_ID_ACTVT FROM dbo.ETABLISSEMENT WHERE ETBLS_ID_DSRCS IN ({dossiers}))");
        await Copier("ENTOURAGE", $"ENTRG_ID_ETBLS IN ({lieux})");
        await Copier("MUTATION_FONDS", $"MTFND_ID_MTFND IN (SELECT ETBLS_ID_MTFND FROM dbo.ETABLISSEMENT WHERE ETBLS_ID_DSRCS IN ({dossiers}))");
        await Copier("PASSAGE_CFE", $"PSSGC_ID_PSSCF IN ({passages})");
        await Copier("INFO_CFE", $"INFCF_ID_INFCF IN (SELECT PSSGC_ID_INFCF FROM dbo.PASSAGE_CFE WHERE PSSGC_ID_PSSCF IN ({passages}))");
        await Copier("DEMANDE", $"DMND_ID_ACTRC IN ({actions})");
        await Copier("DEMAT_LIASSE_CFE", $"DMTLCF_ID_DMND IN (SELECT DMND_ID_DMND FROM dbo.DEMANDE WHERE DMND_ID_ACTRC IN ({actions}))");
        await Copier("CFE_LIASSE_XML", $"LIAXML_ID_LIAFILE IN ({Ids("id")})");
        await VerserAsync(cn, "rcs.Dossier", $"""
            SELECT DSSRC_ID_DSRCS Id, DSSRC_ID_DSRCS IdIdentite, RTRIM(DSSRC_TYPE_RCS) TypeRcs, DSSRC_NUM_GESTION NumeroGestion, DSSRC_SIREN Siren, DSSRC_DATE_IMMAT DateImmatriculation, 'X' MotifImmatriculation, GETDATE() ModifieLe, '1' EtatDossier,
                DSSRC_AUTO_ENTREPRENEUR EstAutoEntrepreneur FROM dbo.DOSSIER_RCS WHERE DSSRC_ID_DSRCS IN ({dossiers})
            """);
        await VerserAsync(cn, "rcs.Action", $"SELECT ACTRC_ID_ACTRC Id, ACTRC_ID_DSRCS IdDossier, ACTRC_ID_PSSCF IdPassageCfe, ACTRC_ID_INSRC IdInscriptionRegistre, RTRIM(ACTRC_CODE_PROSS) CodeProcessus, '2' EtatAction FROM dbo.ACTION_RCS WHERE ACTRC_ID_DSRCS IN ({dossiers})");
        await VerserAsync(cn, "rcs.EvenementRegistre", $"SELECT EVNRC_ID_EVNRC Id, EVNRC_ID_ACTRC IdAction, EVNRC_NUM_ORDRE Ordre, RTRIM(EVNRC_CODE_EVENEMENT_RCS) TypeEvenement, EVNRC_DATE_EFFET DateEffet FROM dbo.EVENEMENT_RCS WHERE EVNRC_ID_ACTRC IN ({actions})");
        await VerserAsync(cn, "rcs.Identite", $"""
            SELECT INSPM_ID_DSRCS Id, INSPM_ID_DSRCS IdPersonne, INSPM_DENOMINATION_USAGE Denomination, RTRIM(INSPM_FORME_JURIDIQUE_UTI) FormeJuridique FROM dbo.INSCRIT_PM WHERE INSPM_ID_DSRCS IN ({dossiers})
            """);
        await VerserAsync(cn, "rcs.Identite", $"""
            SELECT INSPP_ID_DSRCS Id, INSPP_ID_DSRCS IdPersonne, RTRIM(INSPP_CIVILITE) Civilite, INSPP_PATRONYME Patronyme, INSPP_PRENOMS_ETAT_CIVIL Prenoms, INSPP_NOM_USAGE NomUsage, INSPP_PSEUDONYME Pseudonyme, INSPP_PRENOM_PSEUDO PrenomPseudonyme,
                INSPP_DATE_NAISSANCE DateNaissance, INSPP_DATE_NAISSANCE_NC NaissanceNonControlee, INSPP_LIEU_NAISSANCE LieuNaissance, INSPP_DEPARTEMENT_NAISS DepartementNaissance, INSPP_ARROND_NAISSANCE ArrondissementNaissance, INSPP_PAYS PaysNaissance
            FROM dbo.INSCRIT_PP WHERE INSPP_ID_DSRCS IN ({dossiers})
            """);
        await VerserAsync(cn, "rcs.DossierMorale", $"SELECT INSPM_ID_DSRCS IdDossier, INSPM_ID_DSRCS IdIdentite, INSPM_STATUT_LEGAL StatutLegal, INSPM_ECO_SOCI_SOLI EstEconomieSociale, INSPM_SOCI_A_MISSION EstMission FROM dbo.INSCRIT_PM WHERE INSPM_ID_DSRCS IN ({dossiers})");
        await VerserAsync(cn, "rcs.DossierPhysique", $"SELECT INSPP_ID_DSRCS IdDossier, INSPP_ID_DSRCS IdIdentite, INSPP_ID_ADRBS IdAdresseDomicile, INSPP_FORAIN EstForain, INSPP_CESS_DECES EstCessationDeces, INSPP_DATE_CES_EMPLOI_SALARIE DateFinEmploi FROM dbo.INSCRIT_PP WHERE INSPP_ID_DSRCS IN ({dossiers})");
        await VerserAsync(cn, "rcs.Adresse", $"""
            SELECT ADRBS_ID_ADRBS Id, ADRBS_NUM_VOIE NumeroVoie, ADRBS_COMPLEMENT_NO ComplementNumero, RTRIM(ADRBS_TYPE_VOIE) TypeVoie, ADRBS_NOM_VOIE NomVoie, ADRBS_CODE_POSTAL CodePostal, ADRBS_LOCALITE_POSTALE Localite, RTRIM(ADRBS_PAYS) Pays,
                ADRBS_PRE_ADRESSE PreAdresse, ADRBS_SUITE_ADRESSE SuiteAdresse, ADRBS_BOITE_POSTALE BoitePostale, ADRBS_CEDEX Cedex
            FROM dbo.ADRESSE_BASE WHERE ADRBS_ID_ADRBS IN (SELECT ETBLS_ID_ADRBS FROM dbo.ETABLISSEMENT WHERE ETBLS_ID_DSRCS IN ({dossiers}) UNION SELECT INSPP_ID_ADRBS FROM dbo.INSCRIT_PP WHERE INSPP_ID_DSRCS IN ({dossiers})
                UNION SELECT v.i FROM dbo.PASSAGE_CFE JOIN dbo.INFO_CFE ON INFCF_ID_INFCF = PSSGC_ID_INFCF CROSS APPLY (VALUES (INFCF_ID_ADRBS_CORRESPONDANCE), (INFCF_ID_ADRBS_SIGNATAIRE)) v(i) WHERE PSSGC_ID_PSSCF IN ({passages}))
            """);
    }
}
