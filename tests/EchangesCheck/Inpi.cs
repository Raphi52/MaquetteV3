using System.Globalization;
using RigV3.Bancs;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using System.Xml.Linq;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using PdfSharp.Drawing;
using PdfSharp.Pdf;
using PdfSharp.Pdf.IO;
using RigV3.Base;
using RigV3.Contrats.Socle;
using RigV3.Serveur.Import;
using RigV3.Serveur;
using RigV3.Serveur.Recopie;
using RigV3.Serveur.Socle.Echanges;
using RigV3.Serveur.Socle.Greffes;
using RigV3.Serveur.Socle.Supervision;

// Section « INPI » du banc des echanges (lot 7 du plan-e9308773, 19/12/2026) : la TRANSMISSION DES DEPOTS A L'INPI (EDI
// INPI_SUPDOUBLE_DEPOT, celle qui ecrit INPI_TRANS_DEPOT_IMR) refaite par la V3 (Serveur/Socle/Echanges/InpiImr.cs).
//
//   0. LES CONSTATS de la copie de dev (copie de RIG_DEV, %LOCALAPPDATA%\RigV3\donnees-dev.json ou RIGV3_DONNEES_DEV) : quel programme
//      de RIG v2 transmet vraiment (EdiImrINPI ou EdiINPISupDoubleOrig), d'ou viennent les liasses recues ;
//   1. LES DEPOTS : des actes et bilans REELS du greffe 3801 que RIG v2 a transmis a l'INPI (ACTDP_INPI_ETAT recu ou valide), de chaque
//      categorie et piece, avec identités PP fictives (aucun nom de personne à extraire de la copie) dans un monde
//      jetable (base commune + base V3 du greffe, migrations du depot), remis « a envoyer » (dit tel) ; et des JUMEAUX refuses (meme
//      depot, un critere de la selection change) ;
//   2. reprise dans la GED V3 puis planification sans les sources ; PDF fournis ou fabriqués et décomptés séparément ;
//   3. ce que la transmission doit etre, regle par regle de la V2 : la selection, la reference du flux, le bordereau et la demande
//      d'archivage (valides par les schemas de la V2), la cle de demande, la transmission INPI_TRANS_DEPOT_IMR et l'etat de l'acte, le zip
//      Extelia (noms, sequences, XML technique, page de garde otee) ; un second passage ne refait rien ; l'activation par greffe ;
//   4. la comparaison a RIG v2 : voir l'en-tete de Serveur/Socle/Echanges/InpiImr.cs et traitements.md (ligne INPI / RNE).
// Aucun envoi : la V3 depose le zip dans un dossier temporaire.
internal static class BancInpi
{
    private const string Greffe = "3801", Inactif = "7501";

    /// <summary>Les reglages Extelia du banc (FABRIQUES : les vrais sont dans la base EDI de RIG v2, traitements.md « Mise en service »).</summary>
    private static readonly (string Cle, string Valeur)[] ReglagesBanc =
    [
        ("Echanges:Inpi:CodeNumTransmission", "INPI_SUPDOUBLE"), ("Echanges:Inpi:TypeFichier", "DACDC"), ("Echanges:Inpi:Plateforme", "INPI"),
        ("Echanges:Inpi:IdfCft", "INPIDOC"), ("Echanges:Inpi:Version", "V2013.06"), ("Echanges:Inpi:CodeDestinataire", "00990001"),
        ($"Echanges:Inpi:{Greffe}:CodeClient", "0038"), ($"Echanges:Inpi:{Greffe}:CodeAbonne", "0001"), ($"Echanges:Inpi:{Greffe}:CodeGreffeExtelia", "3801"),
        ($"Echanges:Inpi:{Greffe}:Identifiant", "GRENOBLE-BANC"), ($"Echanges:Inpi:{Greffe}:CleCryptage", "cle-du-banc-pas-un-secret"),
    ];

    public static async Task JouerAsync(string racine, string sourcesV2, string dossierTemoin, Action<bool, string> exiger)
    {
        Console.WriteLine();
        Console.WriteLine("--- INPI (lot 7 du plan-e9308773) : transmission des dépôts (INPI_SUPDOUBLE_DEPOT, INPI_TRANS_DEPOT_IMR)");
        void Exiger(bool ok, string quoi) => exiger(ok, "INPI : " + quoi);

        var fichierDonnees = Environment.GetEnvironmentVariable("RIGV3_DONNEES_DEV") is { Length: > 0 } f0 ? f0
            : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "RigV3", "donnees-dev.json");
        Exiger(File.Exists(fichierDonnees), $"la copie de dev est decrite ({fichierDonnees} ; RIGV3_DONNEES_DEV pour un autre fichier)");
        if (!File.Exists(fichierDonnees)) return;
        var schemas = Environment.GetEnvironmentVariable("RIGV2_SCHEMAS_INPI") is { Length: > 0 } ds ? ds : DepotsInpi.DossierSchemasParDefaut;
        Exiger(File.Exists(Path.Combine(schemas, "dbor_bordereau.xsd")) && File.Exists(Path.Combine(schemas, "geid_demande_archivage_centralisation_document.xsd")),
            $"les schemas INPI de la V2 sont lisibles ({schemas} ; RIGV2_SCHEMAS_INPI pour un autre dossier)");
        var donnees = JsonNode.Parse(await File.ReadAllTextAsync(fichierDonnees))!.AsObject();
        var serveurCopie = (string)donnees["serveur"]!;
        string Connexion(string baseCopie)
        {
            var b = new SqlConnectionStringBuilder(BaseJetable.ServeurDesBancs());
            if (!string.Equals(b.DataSource, serveurCopie, StringComparison.OrdinalIgnoreCase)) b = new SqlConnectionStringBuilder(BaseJetable.ServeurDeveloppement) { DataSource = serveurCopie };
            b.InitialCatalog = baseCopie;
            return b.ConnectionString;
        }
        var copieV2 = Connexion((string)donnees["copie"]!);
        var copieV3 = Connexion((string)donnees["baseV3"]!);

        // --- 0. Les constats.
        var imr = await Lignes(copieV2, """
            SELECT SUM(CASE WHEN a.ACTDP_INPI_ETAT_DATA = '2' THEN 1 ELSE 0 END), SUM(CASE WHEN a.ACTDP_INPI_ETAT_DATA = '1' THEN 1 ELSE 0 END),
                   SUM(CASE WHEN a.ACTDP_INPI_ETAT IN ('2', '4', '5', '7', '9') AND d.DPTRC_DATE >= '20250101' THEN 1 ELSE 0 END),
                   (SELECT COUNT(*) FROM INSCRIPTION_RCS WHERE INSRC_INPI_ETAT_DATA IN ('1', '2')),
                   (SELECT COUNT(*) FROM ACTE_DEPOSE AS a2 JOIN DEPOT_RCS AS d2 ON d2.DPTRC_ID_DPTRC = a2.ACTDP_ID_DPTRC JOIN ACTION_RCS AS r ON r.ACTRC_ID_DPTRC = d2.DPTRC_ID_DPTRC
                    JOIN INSCRIT_PP AS p ON p.INSPP_ID_DSRCS = r.ACTRC_ID_DSRCS WHERE a2.ACTDP_INPI_ETAT IN ('2', '4', '5', '7', '9') AND d2.DPTRC_DATE >= '20250101')
            FROM ACTE_DEPOSE AS a JOIN DEPOT_RCS AS d ON d.DPTRC_ID_DPTRC = a.ACTDP_ID_DPTRC
            """);
        Console.WriteLine($"    constat : EdiImrINPI a marque {imr[0][0]} dépôt « envoyé » (ACTDP_INPI_ETAT_DATA = 2) ; {imr[0][1]} restent « à envoyer » ; " +
                          $"{imr[0][3]} inscription porte son état ; EdiINPISupDoubleOrig a transmis {imr[0][2]} dépôts de 2025-2026 (ACTDP_INPI_ETAT envoyé, reçu ou validé), " +
                          $"dont {imr[0][4]} d'une personne physique");
        Exiger(Convert.ToInt32(imr[0][0], CultureInfo.InvariantCulture) == 0 && Convert.ToInt32(imr[0][2], CultureInfo.InvariantCulture) > 0,
            "constat : la transmission qui part est celle d'EdiINPISupDoubleOrig (INPI_SUPDOUBLE_DEPOT) ; EdiImrINPI n'a jamais marqué un dépôt envoyé");
        foreach (var l in await Lignes(copieV2, """
            SELECT ISNULL(DMTLCF_ORIGINE, '(vide)'), COUNT(*), MAX(DMTLCF_DATE_CREATION) FROM DEMAT_LIASSE_CFE WHERE DMTLCF_DATE_CREATION >= '20250101' GROUP BY DMTLCF_ORIGINE
            """))
            Console.WriteLine($"    constat : liasses reçues depuis 2025, origine {l[0]} : {l[1]} (dernière {l[2]:dd/MM/yyyy})");

        // --- 1. Les dépôts de chaque catégorie et pièce, en conservant l'échantillon PM et en incluant les PP.
        var choisis = await Lignes(copieV2, """
            WITH t AS (
                SELECT a.ACTDP_ID_ACDPS AS Id, d.DPTRC_CATEGORIE_DEPOT AS Cat, a.ACTDP_ABREGE_PIECE AS Piece, a.ACTDP_PAGE_GARDE AS Garde,
                       p.INSPP_ID_DSRCS AS DossierPp,
                       ROW_NUMBER() OVER (PARTITION BY d.DPTRC_CATEGORIE_DEPOT, a.ACTDP_ABREGE_PIECE, a.ACTDP_PAGE_GARDE,
                           IIF(p.INSPP_ID_DSRCS IS NULL, 0, 1) ORDER BY a.ACTDP_ID_ACDPS DESC) AS Rang
                FROM ACTE_DEPOSE AS a JOIN DEPOT_RCS AS d ON d.DPTRC_ID_DPTRC = a.ACTDP_ID_DPTRC
                JOIN ACTION_RCS AS r ON r.ACTRC_ID_DPTRC = d.DPTRC_ID_DPTRC JOIN DOSSIER_RCS AS s ON s.DSSRC_ID_DSRCS = r.ACTRC_ID_DSRCS
                LEFT JOIN INSCRIT_PP AS p ON p.INSPP_ID_DSRCS = s.DSSRC_ID_DSRCS
                WHERE a.ACTDP_INPI_ETAT IN ('2', '4', '5', '7', '9') AND a.ACTDP_COMMANDABLE = 1 AND a.ACTDP_GUID_VIDIGED IS NOT NULL
                  AND d.DPTRC_ENVOI_INPI = 0 AND d.DPTRC_NUM_DEPOT_REMPLACE IS NULL AND d.DPTRC_DATE >= '20240101'
                  AND (p.INSPP_ID_DSRCS IS NOT NULL OR EXISTS (SELECT 1 FROM INSCRIT_PM AS i WHERE i.INSPM_ID_DSRCS = s.DSSRC_ID_DSRCS))),
            echantillon AS (
                SELECT *, ROW_NUMBER() OVER (PARTITION BY IIF(DossierPp IS NULL, 0, 1) ORDER BY Id DESC) AS Numero FROM t WHERE Rang = 1)
            SELECT Id, Cat, Piece, Garde, DossierPp FROM echantillon WHERE Numero <= 14 ORDER BY Id DESC
            """);
        // Acte encore dû lors de la répétition du 19/12, en plus de l'échantillon historique.
        var repetition = await Lignes(copieV2, """
            SELECT a.ACTDP_ID_ACDPS, d.DPTRC_CATEGORIE_DEPOT, a.ACTDP_ABREGE_PIECE, a.ACTDP_PAGE_GARDE, NULL
            FROM ACTE_DEPOSE a JOIN DEPOT_RCS d ON d.DPTRC_ID_DPTRC=a.ACTDP_ID_DPTRC
            WHERE a.ACTDP_ID_ACDPS=1956558 AND a.ACTDP_GUID_VIDIGED IS NOT NULL
            """);
        Exiger(repetition.Count == 1, "acte 1956558 de la répétition présent dans la copie");
        if (repetition.Count == 0) return;
        if (!choisis.Any(c => (int)c[0]! == 1956558)) choisis.Add(repetition.Single());
        Console.WriteLine($"    échantillon de la copie : {choisis.Count(c => c[4] is null)} PM, {choisis.Count(c => c[4] is not null)} PP");
        var pm = choisis.Where(c => c[4] is null).ToList();
        Exiger(pm.Count >= 5 && pm.Any(c => (string)c[1]! == "B") && pm.Any(c => (string)c[1]! != "B") && pm.Any(c => true.Equals(c[3])),
            $"échantillon PM conservé : bilans et actes, avec et sans page de garde ({pm.Count} retenus)");
        if (choisis.Count == 0) return;
        // Les jumeaux REFUSES : d'autres depots reels, chacun avec UN critere de la selection change dans le monde jetable (le depot exclu
        // de l'envoi, le PDF absent de VidiGED, l'acte non commandable, deja envoye, remplace, un acte de moins de 5 jours) ; et le jumeau ACCEPTE
        // de ce dernier : un bilan de moins de 5 jours part (les bilans n'attendent pas).
        var exclus = string.Join(",", choisis.Select(c => c[0]));
        string Autres(string categorie, int nombre) => $"""
            SELECT TOP ({nombre}) MAX(a.ACTDP_ID_ACDPS), d.DPTRC_CATEGORIE_DEPOT, r.ACTRC_ID_DSRCS, p.INSPP_ID_DSRCS
            FROM ACTE_DEPOSE AS a JOIN DEPOT_RCS AS d ON d.DPTRC_ID_DPTRC = a.ACTDP_ID_DPTRC
            JOIN ACTION_RCS AS r ON r.ACTRC_ID_DPTRC = d.DPTRC_ID_DPTRC JOIN DOSSIER_RCS AS s ON s.DSSRC_ID_DSRCS = r.ACTRC_ID_DSRCS
            LEFT JOIN INSCRIT_PP AS p ON p.INSPP_ID_DSRCS = s.DSSRC_ID_DSRCS
            WHERE a.ACTDP_INPI_ETAT IN ('2', '4', '5', '7', '9') AND a.ACTDP_COMMANDABLE = 1 AND a.ACTDP_GUID_VIDIGED IS NOT NULL
              AND d.DPTRC_ENVOI_INPI = 0 AND d.DPTRC_NUM_DEPOT_REMPLACE IS NULL AND d.DPTRC_CATEGORIE_DEPOT {categorie}
              AND (p.INSPP_ID_DSRCS IS NOT NULL OR EXISTS (SELECT 1 FROM INSCRIT_PM AS i WHERE i.INSPM_ID_DSRCS = s.DSSRC_ID_DSRCS))
              AND NOT EXISTS (SELECT 1 FROM ACTE_DEPOSE x JOIN ACTION_RCS y ON y.ACTRC_ID_DPTRC = x.ACTDP_ID_DPTRC
                              WHERE x.ACTDP_ID_ACDPS IN ({exclus}) AND y.ACTRC_ID_DSRCS = r.ACTRC_ID_DSRCS)
            GROUP BY r.ACTRC_ID_DSRCS, d.DPTRC_CATEGORIE_DEPOT, p.INSPP_ID_DSRCS ORDER BY MAX(a.ACTDP_ID_ACDPS) DESC
            """;
        var autres = (await Lignes(copieV2, Autres("<> 'B'", 6))).Concat(await Lignes(copieV2, Autres("= 'B'", 1))).ToList();
        Exiger(autres.Count == 7 && (string)autres[^1][1]! == "B", $"la copie de dev a sept autres dépôts transmis pour les jumeaux (six actes, un bilan : {autres.Count})");
        if (autres.Count < 7) return;
        var ids = choisis.Select(c => (int)c[0]!).ToList();
        var idsJumeaux = autres.Select(a => (int)a[0]!).ToList();
        // La copie ne fournit que des bilans PP. Ajouter des actes ordinaires de dossiers distincts, en remplaçant
        // leur inscrit par une PP fictive dans les deux bases jetables. Deux autres restent en attente du test de refus.
        var cas = new (string Civilite, string Patronyme, string? Usage, string Prenoms, string? PrenomUsage, string Attendu)[]
        {
            ("MME", "ÉVRARD", "D'ESSAI", "Léa Zoé", "Zoé", "Mme D'ESSAI Zoé née ÉVRARD"),
            ("MR", "DUMODÈLE", null, "Éloi Noé", null, "M. DUMODÈLE Éloi Noé"),
            ("MR", "DUTEST", "DÉMO", "André", "", "M. DÉMO André né DUTEST"),
            ("", "TÉMOIN", "EXEMPLE", "Anaïs", null, "EXEMPLE Anaïs né(e) TÉMOIN"),
            ("ND", "ÉGAL", "ÉGAL", "Maël", "Maël", " ÉGAL Maël"),
            ("MLLE", "", "ESSAI", "", "Inès", "Mlle ESSAI Inès"),
        };
        exclus = string.Join(",", ids.Concat(idsJumeaux));
        var actesPp = await Lignes(copieV2, Autres("= 'A'", cas.Length + 2));
        Exiger(actesPp.Count == cas.Length + 2, "dossiers distincts pour les actes PP et les refus");
        if (actesPp.Count != cas.Length + 2) return;
        var pp = actesPp.Take(cas.Length).Select((a, i) => (Acte: (int)a[0]!, Dossier: (int)a[2]!, Identite: cas[i])).ToList();
        foreach (var a in choisis.Where(c => c[4] is int))
            pp.Add(((int)a[0]!, (int)a[4]!, cas[0]));
        if (autres[^1][3] is int dossierBilan) pp.Add((idsJumeaux[6], dossierBilan, cas[0]));
        var invalidesPp = actesPp.Skip(cas.Length).Select(a => (Acte: (int)a[0]!, Dossier: (int)a[2]!)).ToArray();
        var dossiersPp = string.Join(",", actesPp.Select(a => a[2]));
        ids.AddRange(actesPp.Take(cas.Length).Select(a => (int)a[0]!));
        var tous = string.Join(",", ids.Concat(idsJumeaux));
        var aCopier = tous + "," + string.Join(",", invalidesPp.Select(p => p.Acte));

        // --- 2. Le monde jetable : la base commune et la base V3 du greffe, les lignes de la copie V3 telles quelles.
        await using var commune = await BaseJetable.CreerAsync("InpiV3Commune");
        await using var v3 = await BaseJetable.CreerAsync("InpiV3G" + Greffe);
        var migrations = Path.Combine(racine, "Base", "migrations");
        foreach (var b in new[] { commune, v3 }) await Migrateur.AppliquerAsync(b.Connexion, migrations);
        foreach (var t in new[] { "INPI_TRANS_DEPOT_IMR", "GED_RIG" })
            await CopierStructure(copieV3, "v2." + t, v3.Connexion, "v2." + t);
        var depots = $"SELECT IdDepot FROM rcs.ActeDepose WHERE Id IN ({aCopier})";
        var dossiers = $"SELECT IdDossier FROM rcs.Action WHERE IdDepot IN ({depots})";
        await CopierLignes(copieV3, "rcs.ActeDepose", v3.Connexion, "rcs.ActeDepose", $"IdDepot IN ({depots})");
        await CopierLignes(copieV3, "rcs.Depot", v3.Connexion, "rcs.Depot", $"Id IN ({depots})");
        await CopierLignes(copieV3, "rcs.Action", v3.Connexion, "rcs.Action", $"IdDepot IN ({depots})");
        await CopierLignes(copieV3, "rcs.Dossier", v3.Connexion, "rcs.Dossier", $"Id IN ({dossiers})");
        var societes = $"IdDossier IN ({dossiers}) AND IdDossier NOT IN ({dossiersPp})";
        var identitesReprises = $"SELECT IdIdentite FROM rcs.Dossier WHERE Id IN ({dossiers}) UNION SELECT IdIdentite FROM rcs.DossierMorale WHERE {societes}";
        await CopierLignes(copieV3, "rcs.Personne", v3.Connexion, "rcs.Personne", $"Id IN (SELECT IdPersonne FROM rcs.Identite WHERE Id IN ({identitesReprises}))");
        await CopierLignes(copieV3, "rcs.Identite", v3.Connexion, "rcs.Identite", $"Id IN ({identitesReprises})");
        await CopierLignes(copieV3, "rcs.DossierMorale", v3.Connexion, "rcs.DossierMorale", societes);
        await CopierLignes(copieV3, "rcs.Etablissement", v3.Connexion, "rcs.Etablissement", $"IdDossier IN ({dossiers})");
        await CopierLignes(copieV3, "rcs.Adresse", v3.Connexion, "rcs.Adresse", $"Id IN (SELECT IdAdresse FROM rcs.Etablissement WHERE IdDossier IN ({dossiers}))");
        await CopierLignes(copieV3, "rcs.Exercice", v3.Connexion, "rcs.Exercice", $"Id IN (SELECT IdExercice FROM rcs.Depot WHERE Id IN ({depots}))");
        await CopierLignes(copieV3, "rcs.EvenementRegistre", v3.Connexion, "rcs.EvenementRegistre", $"IdAction IN (SELECT Id FROM rcs.Action WHERE IdDepot IN ({depots}))");
        await CopierLignes(copieV3, "rcs.TypeActe", v3.Connexion, "rcs.TypeActe", "1 = 1");
        // Les referentiels du modele neuf (REF-001, que les migrations ont crees), dans l'ordre de leurs cles etrangeres.
        foreach (var t in new[] { "FormeJuridique", "Civilite", "TypeVoie", "TypeGreffe", "Greffe", "InformationGreffe", "Pays" })
            await CopierLignes(copieV3, "ref." + t, v3.Connexion, "ref." + t, "1 = 1");
        var parametre = await Lignes(copieV3, $"SELECT PARAM_CODE_GREFFE, PARAM_VALEUR_INT FROM commun.RIG_PARAMETRE WHERE PARAM_NOM = '{DepotsInpi.ParametreVersement}'");
        if (parametre.Count > 0) await CopierLignes(copieV3, "commun.RIG_PARAMETRE", v3.Connexion, "commun.RIG_PARAMETRE", $"PARAM_NOM = '{DepotsInpi.ParametreVersement}'");
        else await Sql(v3.Connexion, "INSERT INTO commun.RIG_PARAMETRE (PARAM_NOM, PARAM_CODE_GREFFE, PARAM_VALEUR_INT) VALUES (@n, NULL, 38);", ("@n", DepotsInpi.ParametreVersement));
        Console.WriteLine(parametre.Count > 0
            ? $"    paramètre {DepotsInpi.ParametreVersement} de la copie : {string.Join(", ", parametre.Select(p => $"{p[0] ?? "tous"} = {p[1]}"))}"
            : $"    paramètre {DepotsInpi.ParametreVersement} absent de la copie : FABRIQUÉ (tous greffes = 38)");
        // --- 2 bis. Le monde de la V2 : la base RIG du greffe (structure et lignes de la copie V2, schema dbo, les MEMES depots) et la base EDI.
        await using var v2Edi = await BaseJetable.CreerAsync("InpiV2Edi");
        await using var v2 = await BaseJetable.CreerAsync("InpiV2G" + Greffe);
        foreach (var t in new[] { "ACTE_DEPOSE", "DEPOT_RCS", "ACTION_RCS", "DOSSIER_RCS", "INSCRIT_PM", "INSCRIT_PP", "CIVILITE", "FORME_JURIDIQUE_UTI", "ETABLISSEMENT", "ADRESSE_BASE",
                                  "TYPE_VOIE", "INFO_GREFFE", "PAYS", "ABREGE_PIECE", "EXERCICE", "EVENEMENT_RCS", "INPI_TRANS_DEPOT_IMR" })
            await CopierStructure(copieV2, "dbo." + t, v2.Connexion, "dbo." + t);
        var depotsV2 = $"SELECT ACTDP_ID_DPTRC FROM dbo.ACTE_DEPOSE WHERE ACTDP_ID_ACDPS IN ({aCopier})";
        var dossiersV2 = $"SELECT ACTRC_ID_DSRCS FROM dbo.ACTION_RCS WHERE ACTRC_ID_DPTRC IN ({depotsV2})";
        foreach (var (t, filtre) in new[]
        {
            ("ACTE_DEPOSE", $"ACTDP_ID_DPTRC IN ({depotsV2})"), ("DEPOT_RCS", $"DPTRC_ID_DPTRC IN ({depotsV2})"), ("ACTION_RCS", $"ACTRC_ID_DPTRC IN ({depotsV2})"),
            ("DOSSIER_RCS", $"DSSRC_ID_DSRCS IN ({dossiersV2})"), ("INSCRIT_PM", $"INSPM_ID_DSRCS IN ({dossiersV2}) AND INSPM_ID_DSRCS NOT IN ({dossiersPp})"),
            ("CIVILITE", "1 = 1"),
            ("ETABLISSEMENT", $"ETBLS_ID_DSRCS IN ({dossiersV2})"),
            ("ADRESSE_BASE", $"ADRBS_ID_ADRBS IN (SELECT ETBLS_ID_ADRBS FROM dbo.ETABLISSEMENT WHERE ETBLS_ID_DSRCS IN ({dossiersV2}))"),
            ("EXERCICE", $"EXRCC_ID_EXRCC IN (SELECT DPTRC_ID_EXRCC FROM dbo.DEPOT_RCS WHERE DPTRC_ID_DPTRC IN ({depotsV2}))"),
            ("EVENEMENT_RCS", $"EVNRC_ID_ACTRC IN (SELECT ACTRC_ID_ACTRC FROM dbo.ACTION_RCS WHERE ACTRC_ID_DPTRC IN ({depotsV2}))"),
            ("FORME_JURIDIQUE_UTI", "1 = 1"), ("TYPE_VOIE", "1 = 1"), ("INFO_GREFFE", "1 = 1"), ("PAYS", "1 = 1"), ("ABREGE_PIECE", "1 = 1"),
        })
            await CopierLignes(copieV2, "dbo." + t, v2.Connexion, "dbo." + t, filtre);
        // RigParametre : la V2 le lit dans RIG_PARAMETRE ; la V3 dans commun.RIG_PARAMETRE (REC-016) : la meme ligne des deux cotes.
        await Sql(v2.Connexion, "CREATE TABLE dbo.RIG_PARAMETRE (PARAM_ID int IDENTITY(1, 1) PRIMARY KEY, PARAM_NOM varchar(80) NOT NULL, PARAM_CODE_GREFFE varchar(40) NULL, PARAM_VALEUR_INT int NULL);");
        foreach (var p in await Lignes(v3.Connexion, $"SELECT PARAM_CODE_GREFFE, PARAM_VALEUR_INT FROM commun.RIG_PARAMETRE WHERE PARAM_NOM = '{DepotsInpi.ParametreVersement}' ORDER BY PARAM_ID"))
            await Sql(v2.Connexion, "INSERT INTO dbo.RIG_PARAMETRE (PARAM_NOM, PARAM_CODE_GREFFE, PARAM_VALEUR_INT) VALUES (@n, @g, @v);", ("@n", DepotsInpi.ParametreVersement), ("@g", p[0]), ("@v", p[1]));
        // La base EDI : flux, fichiers, pieces et numeros de transmission (colonnes que l'echange lit ou ecrit ; types de EDI_GREFFE_2025 pour
        // FLUX_SORTANT et FICHIER_SORTANT, lus par le lot 3), et ses tables de reference Extelia, aux reglages du banc (les memes que la V3).
        await Sql(v2Edi.Connexion, $"""
            CREATE TABLE dbo.FLUX_SORTANT (FLUSOR_ID_FLUSOR int IDENTITY(1, 1) NOT NULL PRIMARY KEY, FLUSOR_CODE_EDI varchar(20) NOT NULL,
                FLUSOR_CODE_GREFFE char(4) NOT NULL, FLUSOR_ETAT int NOT NULL, FLUSOR_FLUX varbinary(max) NULL, FLUSOR_FLUX_TYPE varchar(3) NULL,
                FLUSOR_RIG_ID int NULL, FLUSOR_REFERENCE varchar(1024) NULL, FLUSOR_ID_FICSOR int NULL, FLUSOR_DATE_CREATION datetime NOT NULL,
                FLUSOR_DATE_FICHIER datetime NULL, FLUSOR_ERREUR varchar(max) NULL);
            CREATE TABLE dbo.FICHIER_SORTANT (FICSOR_ID_FICSOR int IDENTITY(1, 1) NOT NULL PRIMARY KEY, FICSOR_CODE_EDI varchar(20) NOT NULL,
                FICSOR_ETAT int NOT NULL, FICSOR_FICHIER varbinary(max) NULL, FICSOR_NOM_FICHIER varchar(128) NULL, FICSOR_FICHIER_TYPE varchar(3) NULL,
                FICSOR_DATE_CREATION datetime NOT NULL, FICSOR_ERREUR varchar(max) NULL, FICSOR_IDF_CFT varchar(128) NULL,
                FICSOR_FICHIER_XMLT_NOM varchar(128) NULL, FICSOR_FICHIER_XMLT varbinary(max) NULL);
            CREATE TABLE dbo.PIECE_JOINTE_SORTANT (PIJOSO_ID_PIJOSO int IDENTITY(1, 1) NOT NULL PRIMARY KEY, PIJOSO_ID_FLUSOR int NULL, PIJOSO_PIECE_NOM varchar(128) NULL,
                PIJOSO_PIECE_TYPE varchar(3) NULL, PIJOSO_PIECE_JOINTE varbinary(max) NULL, PIJOSO_BASE_VIDIGED varchar(20) NULL, PIJOSO_GUID_VIDIGED varchar(40) NULL,
                PIJOSO_GREFFE_BASE_VIDIGED varchar(20) NULL, PIJOSO_DATE_ARCHIVAGE datetime NULL, PIJOSO_DATE_CREATION datetime NULL);
            CREATE TABLE dbo.NUM_TRANSMISSION (NUMTRA_CODE_NUMTRA varchar(20) NOT NULL, NUMTRA_CODE_GREFFE varchar(20) NULL, NUMTRA_NUM_TRANSMISSION int NOT NULL);
            CREATE TABLE dbo.CODE_GREFFE (CodeGreffeId int IDENTITY(1, 1) PRIMARY KEY, CodeGreffeRIG varchar(4) NOT NULL, CodeClientExperian varchar(4) NULL,
                CodeAbonneExperian varchar(4) NULL, CodeGreffeExtelia varchar(4) NULL, CodeGreffeInsee varchar(4) NULL);
            CREATE TABLE dbo.EXTELIA_FICHIER_TYPE (EXFITY_NUM int IDENTITY(1, 1) PRIMARY KEY, EXFITY_ID_EXFITY varchar(5) NOT NULL, EXFITY_VERSION varchar(20) NULL,
                EXFITY_XML_SCHEMA_VALIDATEUR varchar(128) NULL, EXFITY_EXTENSION varchar(5) NULL, EXFITY_PATH_LOT2 varchar(128) NULL);
            CREATE TABLE dbo.EXTELIA_PLATEFORME_TYPE (EXPLTY_NUM int IDENTITY(1, 1) PRIMARY KEY, EXPLTY_ID_EXPLTY varchar(4) NOT NULL, EXPLTY_CODE_DESTINATAIRE varchar(8) NULL);
            INSERT INTO dbo.CODE_GREFFE (CodeGreffeRIG, CodeClientExperian, CodeAbonneExperian, CodeGreffeExtelia, CodeGreffeInsee) VALUES ('{Greffe}', '0038', '0001', '3801', '3801');
            INSERT INTO dbo.EXTELIA_FICHIER_TYPE (EXFITY_ID_EXFITY, EXFITY_VERSION, EXFITY_XML_SCHEMA_VALIDATEUR, EXFITY_EXTENSION, EXFITY_PATH_LOT2)
                VALUES ('DACDC', 'V2013.06', 'geid_demande_archivage_centralisation_document.xsd', 'zip', '');
            INSERT INTO dbo.EXTELIA_PLATEFORME_TYPE (EXPLTY_ID_EXPLTY, EXPLTY_CODE_DESTINATAIRE) VALUES ('INPI', '00990001');
            """);

        // Les memes preparations des deux cotes : les depots repartent « a envoyer » (dit tel : RIG v2 les a deja transmis), un envoi precedent du
        // premier (historique), les jumeaux refuses et le jumeau accepte ; les autres actes des memes depots ne sont pas a envoyer.
        var refus = new (string Quoi, string Sql)[]
        {
            ("dépôt exclu de l'envoi (DPTRC_ENVOI_INPI = 1)", $"UPDATE {{s}}.DEPOT_RCS SET DPTRC_ENVOI_INPI = 1 WHERE DPTRC_ID_DPTRC = (SELECT ACTDP_ID_DPTRC FROM {{s}}.ACTE_DEPOSE WHERE ACTDP_ID_ACDPS = {idsJumeaux[0]});"),
            ("PDF absent de VidiGED (ACTDP_GUID_VIDIGED NULL)", $"UPDATE {{s}}.ACTE_DEPOSE SET ACTDP_GUID_VIDIGED = NULL WHERE ACTDP_ID_ACDPS = {idsJumeaux[1]};"),
            ("acte non commandable", $"UPDATE {{s}}.ACTE_DEPOSE SET ACTDP_COMMANDABLE = 0 WHERE ACTDP_ID_ACDPS = {idsJumeaux[2]};"),
            ("acte déjà envoyé (ACTDP_INPI_ETAT = 2)", $"UPDATE {{s}}.ACTE_DEPOSE SET ACTDP_INPI_ETAT = '2' WHERE ACTDP_ID_ACDPS = {idsJumeaux[3]};"),
            ("dépôt remplacé", $"UPDATE {{s}}.DEPOT_RCS SET DPTRC_NUM_DEPOT_REMPLACE = 'A2099/000001' WHERE DPTRC_ID_DPTRC = (SELECT ACTDP_ID_DPTRC FROM {{s}}.ACTE_DEPOSE WHERE ACTDP_ID_ACDPS = {idsJumeaux[4]});"),
            ("acte déposé il y a 2 jours (attente de 5 jours)", $"UPDATE {{s}}.DEPOT_RCS SET DPTRC_DATE = CONVERT(date, DATEADD(day, -2, GETDATE())) WHERE DPTRC_ID_DPTRC = (SELECT ACTDP_ID_DPTRC FROM {{s}}.ACTE_DEPOSE WHERE ACTDP_ID_ACDPS = {idsJumeaux[5]});"),
        };
        foreach (var (connexion, schema) in new[] { (v3.Connexion, "v2"), (v2.Connexion, "dbo") })
        {
            // Une preparation s'ecrit une fois, aux noms de RIG v2 ; cote V3, la carte de l'import donne la table neuve et ses colonnes.
            string S(string sql)
            {
                if (schema == "v2")
                    foreach (var t in new[] { "ACTE_DEPOSE", "DEPOT_RCS" }.Select(n => ModeleNeuf.DeV2(n)!))
                        sql = Regex.Replace(sql.Replace($"{{s}}.{t.V2}", t.Cible), string.Join("|", t.NomsV3.Keys.OrderByDescending(c => c.Length)), c => t.NomsV3[c.Value]);
                return sql.Replace("{s}", schema);
            }
            var autresPp = autres.Take(refus.Length).Where(a => a[3] is int).Select(a => (Acte: (int)a[0]!, Dossier: (int)a[3]!, Identite: cas[0]));
            foreach (var personne in pp.Concat(autresPp).Concat(invalidesPp.Select((p, index) => (p.Acte, p.Dossier, Identite: cas[index]))).DistinctBy(p => p.Dossier))
            {
                var i = personne.Identite;
                await Sql(connexion, schema == "v2"
                    ? "INSERT INTO jeu.InscritPhysique (IdDossier, Civilite, Patronyme, NomUsage, Prenoms, Prenom) VALUES (@id, @cv, @nom, @usage, @prenoms, @prenom);"
                    : """
                    INSERT INTO dbo.INSCRIT_PP (INSPP_ID_DSRCS, INSPP_CIVILITE, INSPP_PATRONYME, INSPP_NOM_USAGE,
                        INSPP_PRENOMS_ETAT_CIVIL, INSPP_PRENOM_USAGE, INSPP_CONJOINT_COLLABO, INSPP_ETAT_INFO, INSPP_TUTELLE,
                        INSPP_CURATELLE, INSPP_CONJOINT_SALARIE, INSPP_FORAIN)
                    VALUES (@id, @cv, @nom, @usage, @prenoms, @prenom, 0, 1, 0, 0, 0, 0);
                    """, ("@id", personne.Dossier), ("@cv", i.Civilite), ("@nom", i.Patronyme), ("@usage", i.Usage),
                    ("@prenoms", i.Prenoms), ("@prenom", i.PrenomUsage));
            }
            await Sql(connexion, S($"UPDATE {{s}}.ACTE_DEPOSE SET ACTDP_INPI_ETAT = '9' WHERE ACTDP_ID_ACDPS NOT IN ({tous}); UPDATE {{s}}.ACTE_DEPOSE SET ACTDP_INPI_ETAT = '1' WHERE ACTDP_ID_ACDPS IN ({tous});"));
            await Sql(connexion, S("INSERT INTO {s}.INPI_TRANS_DEPOT_IMR (ITDI_ID_ACDPS, ITDI_IS_LAST, ITDI_DATE_ENVOI) VALUES (@a, 1, '20250102');"), ("@a", ids[0]));
            foreach (var (_, sql) in refus) await Sql(connexion, S(sql));
            // Le jumeau accepte du dernier : un bilan depose il y a 2 jours part (les bilans n'attendent pas, :213).
            await Sql(connexion, S($"UPDATE {{s}}.DEPOT_RCS SET DPTRC_DATE = CONVERT(date, DATEADD(day, -2, GETDATE())) WHERE DPTRC_ID_DPTRC = (SELECT ACTDP_ID_DPTRC FROM {{s}}.ACTE_DEPOSE WHERE ACTDP_ID_ACDPS = {idsJumeaux[6]});"));
        }
        var attendus = ids.Append(idsJumeaux[6]).ToHashSet();

        var instance = new SqlConnectionStringBuilder(BaseJetable.ServeurDesBancs()).DataSource;
        var authentification = new SqlConnectionStringBuilder(BaseJetable.ServeurDesBancs());
        authentification.Remove("Data Source");
        foreach (var (code, nomBase) in new[] { (Greffe, v3.Nom), (Inactif, BaseJetable.Prefixe + "inexistante") })
            await Sql(commune.Connexion, """
                INSERT INTO soc.Greffe (CodeGreffe, Nom, Serveur, BaseV2, BaseV3, BaseV3CreeeLe, EstBeta, EstOutreMer, Fuseau, ModifiePar, ModifieLe)
                VALUES (@c, @n, @s, @v2, @v3, SYSDATETIME(), 0, 0, 'Romance Standard Time', 'banc', SYSDATETIME());
                """, ("@c", code), ("@n", "Greffe " + code + " du banc"), ("@s", instance), ("@v2", "RIG_BANC_" + code), ("@v3", nomBase));
        Console.WriteLine($"    bases jetables : {ids.Count} dépôts dont {pp.Count} PP fictives, {refus.Length} jumeaux refusés, 1 accepté");

        // --- 3. La soirée, par la planification de la V3.
        var dossierSortie = Path.Combine(Path.GetTempPath(), "EchangesInpi_" + Guid.NewGuid().ToString("N")[..8]);
        IConfiguration Config(params (string Cle, string? Valeur)[] cles)
        {
            var valeurs = new Dictionary<string, string?> { [CatalogueGreffes.CleAuthentification] = authentification.ConnectionString, ["Echanges:Inpi:Schemas"] = schemas };
            foreach (var (cle, valeur) in ReglagesBanc) valeurs[cle] = valeur;
            foreach (var (cle, valeur) in cles) valeurs[cle] = valeur;
            return new ConfigurationBuilder().AddInMemoryCollection(valeurs).Build();
        }
        var configuration = Config((EnvoiDepotsInpi.CleGreffes, Greffe), (EnvoiAvisRcsBanqueDeFrance.CleDossierSortie, dossierSortie));
        var baseCommune = new BaseRig(commune.Connexion);
        var catalogue = new CatalogueGreffes(baseCommune, configuration);
        var journal = new JournalErreurs(baseCommune, NullLogger<JournalErreurs>.Instance);
        // Même export GUID.pdf pour la reprise V3 et le témoin V2. Une archive réelle reste prioritaire.
        // On ne change taille et empreinte que pour les PDF fabriqués du banc, dans la base jetable.
        var tmpTemoin = Path.Combine(Path.GetTempPath(), "EchangesInpi_V2_" + Guid.NewGuid().ToString("N")[..8]);
        var dossierPdf = Path.Combine(tmpTemoin, Greffe, "DEPOT");
        Directory.CreateDirectory(dossierPdf);
        var source = Environment.GetEnvironmentVariable("RIGV3_PIECES_DEPOT");
        var originaux = new HashSet<Guid>();
        var pdfs = new Dictionary<Guid, byte[]>();
        var liens = await Lignes(v3.Connexion, $"SELECT Id AS ACTDP_ID_ACDPS, GuidDocument AS ACTDP_GUID_VIDIGED FROM rcs.ActeDepose WHERE Id IN ({tous}) AND GuidDocument IS NOT NULL");
        foreach (var guid in liens.Select(l => (Guid)l[1]!).Distinct())
        {
            var fichier = $"{guid:D}.pdf";
            var copie = string.IsNullOrWhiteSpace(source) ? null : Path.Combine(source, Greffe, "DEPOT", fichier);
            byte[] contenu;
            if (File.Exists(copie))
            {
                contenu = await File.ReadAllBytesAsync(copie);
                originaux.Add(guid);
            }
            else
            {
                contenu = Pdf(guid.ToString());
                await Sql(v3.Connexion, """
                    UPDATE rcs.ActeDepose SET EmpreinteMd5=@md5, TailleDocument=@taille
                    WHERE GuidDocument=@guid
                    """, ("@md5", Convert.ToHexString(MD5.HashData(contenu))), ("@taille", contenu.Length), ("@guid", guid));
            }
            pdfs.Add(guid, contenu);
            await File.WriteAllBytesAsync(Path.Combine(dossierPdf, fichier), contenu);
        }
        var jourJ = (Guid)liens.Single(l => (int)l[0]! == 1956558)[1]!;
        Console.WriteLine($"    acte 1956558 de la répétition : PDF {(originaux.Contains(jourJ) ? "historique fourni" : "FABRIQUÉ, original absent")}");
        await using var greffeV3 = await catalogue.OuvrirBaseV3Async(Greffe, CancellationToken.None);
        Task<ReprisePiecesDepot.Bilan> Reprendre() => ReprisePiecesDepot.ReprendreAsync(greffeV3, Greffe, tmpTemoin, CancellationToken.None);
        var fichierJourJ = Path.Combine(dossierPdf, $"{jourJ:D}.pdf");
        var autreGreffe = Directory.CreateDirectory(Path.Combine(tmpTemoin, Inactif, "DEPOT")).FullName;
        var homonyme = Path.Combine(autreGreffe, Path.GetFileName(fichierJourJ));
        File.Move(fichierJourJ, homonyme);
        var incomplet = await Reprendre();
        Exiger(incomplet.Absentes == 1, "sans le PDF de 1956558, son homonyme du greffe inactif ne sert pas");
        File.Move(homonyme, fichierJourJ);
        var premiere = await Reprendre();
        var seconde = await Reprendre();
        var requis = liens.Where(l => attendus.Contains((int)l[0]!)).Select(l => (Guid)l[1]!).ToHashSet();
        Exiger(premiere.Ajoutees == 1 && premiere.DejaPresentes == incomplet.Ajoutees && seconde.DejaPresentes >= requis.Count && premiere.Absentes == 0 && seconde.Ajoutees == 0
            && seconde.DejaPresentes == incomplet.Ajoutees + 1 && seconde.Absentes == 0
            && (int)(await Scalaire(v3.Connexion, "SELECT COUNT(*) FROM v2.GED_RIG"))! == seconde.DejaPresentes,
            $"reprise de {seconde.DejaPresentes} PDF, dont {requis.Count} à transmettre ({requis.Count(originaux.Contains)} originaux), zéro ajout au 2e passage");
        // Tous les noms sont identiques, les GUID et les contenus restent distincts.
        await Sql(v3.Connexion, "UPDATE v2.GED_RIG SET GDRG_NOM_FICHIER='acte.pdf'");
        var envoi = new EnvoiDepotsInpi(catalogue, baseCommune, journal, new ReglagesSupervision(), configuration, NullLogger<EnvoiDepotsInpi>.Instance);
        var paris = TimeZoneInfo.FindSystemTimeZoneById("Romance Standard Time");
        DateTime Utc(int h, int m) => TimeZoneInfo.ConvertTimeToUtc(DateTime.SpecifyKind(DateTime.Today.AddHours(h).AddMinutes(m), DateTimeKind.Unspecified), paris);
        var fiches = (await catalogue.ListerAsync()).ToDictionary(f => f.Code);
        async Task<string> Dues(string code, int h, int m) => string.Join(",", await envoi.ChargesDuesAsync(fiches[code], Utc(h, m), CancellationToken.None));
        Exiger(await Dues(Greffe, 19, 59) == "" && await Dues(Greffe, 20, 0) == EnvoiDepotsInpi.ChargeExtraire && await Dues(Inactif, 20, 0) == "",
            "planification : rien à 19:59 ; à 20:00, « extraire » est dû pour un greffe actif qui a des dépôts à envoyer ; jumeau : rien pour un greffe inactif");
        var element = 0L;
        async Task Traiter(string charge) => await envoi.TraiterAsync(new ElementFile(++element, EnvoiDepotsInpi.NomTraitement, Greffe, charge, 0), CancellationToken.None);
        var repli = Path.Combine(tmpTemoin, "hors-ligne");
        Directory.Move(dossierPdf, repli);
        // Seule la base V2 jetable du témoin est arrêtée. Aucune base V2 n'est déclarée au catalogue V3.
        await Sql(commune.Connexion, $"ALTER DATABASE [{v2.Nom}] SET OFFLINE WITH ROLLBACK IMMEDIATE");
        try
        {
            Exiger(await Scalaire(commune.Connexion, $"SELECT state_desc FROM sys.databases WHERE name='{v2.Nom}'") is "OFFLINE"
                   && !Directory.Exists(dossierPdf) && await Scalaire(v3.Connexion, "SELECT COUNT(*) FROM commun.VIDIGED_BASE") is 0,
                "base V2 du témoin hors ligne, dossier de reprise retiré et catalogue VidiGED vide");
            await Traiter(EnvoiDepotsInpi.ChargeExtraire);
            Exiger(await Scalaire(v3.Connexion, $"SELECT COUNT(*) FROM rcs.ActeDepose WHERE Id IN ({tous}) AND EtatInpi = '2' AND Id <> {idsJumeaux[3]}") is 0
                   && await Scalaire(v3.Connexion, "SELECT COUNT(*) FROM jeu.TransmissionV2") is 1,
                "avant le ZIP, aucun acte nouvellement envoyé, seule la transmission historique existe");
            var refusIdentite = await Scalaire(commune.Connexion, $"SELECT COUNT(*) FROM edi.FluxSortant WHERE Etat = {EtatsFluxSortant.ErreurExtraction}");
            Exiger(refusIdentite is 0, $"extraction des personnes physiques et morales : {refusIdentite} refus");
            Exiger(await Dues(Greffe, 20, 5) == EnvoiDepotsInpi.ChargeConstruire && await Dues(Greffe, 20, 4) == "",
                "planification : après l'extraction, « construire » est dû à 20:05, pas à 20:04 ; plus d'« extraire »");
            await Traiter(EnvoiDepotsInpi.ChargeConstruire);
        }
        finally
        {
            await Sql(commune.Connexion, $"ALTER DATABASE [{v2.Nom}] SET ONLINE");
            Directory.Move(repli, dossierPdf);
        }
        Exiger(await Dues(Greffe, 20, 30) == "", "planification : une fois le zip construit, plus rien n'est dû");
        var journalEchange = await Lignes(commune.Connexion, $"SELECT Message FROM soc.ErreurTechnique WHERE Programme = 'traitement {EnvoiDepotsInpi.NomTraitement}'");
        Exiger(journalEchange.Count == 0, $"journal technique : {journalEchange.Count} erreur(s)");
        var fichiers = await Lignes(commune.Connexion, "SELECT Id, Nom, Etat, Type, IdfCft, Contenu, NomXmlt, Xmlt, Chemin, Erreur FROM edi.FichierSortant WHERE CodeEdi = 'INPI_SUPDOUBLE_DEPOT'");
        var zipV3 = fichiers.SingleOrDefault()?[5] as byte[];
        Exiger(zipV3 is not null && fichiers[0][8] is string chemin && File.Exists(chemin) && File.ReadAllBytes(chemin).SequenceEqual(zipV3)
               && Entrees(zipV3).Count == 1 + 2 * attendus.Count,
            $"avant même la compilation du témoin : ZIP V3 sur disque identique à la base, pour {pp.Count} PP et {attendus.Count - pp.Count} PM");

        // --- 3 bis. La meme soiree jouee par le CODE DE LA V2, puis la comparaison des deux mondes, 0 ecart attendu.
        var sortieTemoin = Path.Combine(tmpTemoin, "oracle") + Path.DirectorySeparatorChar;
        // La fin de Metier.cs (Windows-1252) contient IPersonnePhysique et PersonnePhysiqueEx. Compiler ces types
        // tels quels, sans les fonctions de session de la classe Metier qui précède et sans réécrire la règle dans le banc.
        Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
        var metier = await File.ReadAllTextAsync(Path.Combine(sourcesV2, "Outils", "DLL", "RigMetier", "Divers", "Metier.cs"), Encoding.GetEncoding(1252));
        var debut = metier.IndexOf("public interface IPersonnePhysique", StringComparison.Ordinal);
        if (debut < 0) throw new InvalidDataException("IPersonnePhysique introuvable dans RigMetier/Divers/Metier.cs.");
        Directory.CreateDirectory(sortieTemoin);
        await File.WriteAllTextAsync(Path.Combine(sortieTemoin, "PersonnePhysiqueEx.cs"),
            "using System;\nusing RIG.SQL;\nnamespace RIG.METIER {\n" + metier[debut..], Encoding.UTF8);
        var (codeConstruction, journalConstruction) = await Lancer("dotnet", ["build", Path.Combine(dossierTemoin, "OracleInpi.proj"), "--nologo", "-v:q",
                                                                              $"-p:OutputPath={sortieTemoin}", $"-p:SourcesV2={sourcesV2}"]);
        var exeTemoin = Path.Combine(sortieTemoin, "OracleInpi.exe");
        Exiger(codeConstruction == 0 && File.Exists(exeTemoin),
            "témoin compilé depuis les sources V2 non modifiées, dont PersonnePhysiqueEx et INPISupDoubleOrigBordereauXml"
            + (codeConstruction == 0 ? "" : " : " + Dernieres(journalConstruction)));
        if (codeConstruction != 0 || !File.Exists(exeTemoin)) return;
        string[] ArgumentsTemoin() =>
        [
            "--edi", PourV2(v2Edi.Connexion), "--greffe", $"{Greffe}={PourV2(v2.Connexion)}", "--actifs", Greffe, "--tmp", tmpTemoin, "--pdf", dossierPdf,
            "--xsd", Path.GetDirectoryName(schemas.TrimEnd('\\'))!, "--param", "SchemaValidateurBordereau=dbor_bordereau.xsd",
            "--reglage", "EDISOR_CODE_NUMTRA=INPI_SUPDOUBLE", "--reglage", "EDISOR_EXTELIA_TYPE_FICHIER=DACDC", "--reglage", "EDISOR_EXTELIA_PLATEFORME=INPI",
            "--reglage", "EDISOR_CFT_IDF=INPIDOC", "--edi-greffe", $"{Greffe}=GRENOBLE-BANC|cle-du-banc-pas-un-secret",
        ];
        var (codeV2, sortieV2) = await Lancer(exeTemoin, ArgumentsTemoin());
        Exiger(codeV2 == 0 && sortieV2.Contains($"extraits={attendus.Count} fichiers=1", StringComparison.Ordinal),
            $"le code V2 extrait les {attendus.Count} mêmes actes et construit 1 zip ({Resume(sortieV2)})");
        // Les dates et heures du soir (noms Extelia, dateHeure des demandes) different d'une execution a l'autre : « {date}H{heure} », « {dateHeure} ».
        static string N(string t) => Regex.Replace(Regex.Replace(t, @"D\d{8}H\d{6}", "D{date}H{heure}"), @"\d{4}-\d{2}-\d{2}T\d{2}:\d{2}:\d{2}", "{dateHeure}");
        static string Cellule(object? o) => o switch { null => "NULL", byte[] b => N(Encoding.UTF8.GetString(b)), DateTime d => d.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture), _ => N(Convert.ToString(o, CultureInfo.InvariantCulture)!) };
        async Task<List<string>> Monde(string connexion, string sql) => [.. (await Lignes(connexion, sql)).Select(l => string.Join(" | ", l.Select(Cellule)))];
        static List<string> Zip(object? octets) => octets is not byte[] b ? ["(pas de zip)"]
            : [.. Entrees(b).Select(e => N(e.Nom) + " : " + (e.Nom.EndsWith(".pdf", StringComparison.OrdinalIgnoreCase) ? Pages(e.Octets) : N(Encoding.UTF8.GetString(e.Octets))))];
        var zipV2 = (await Lignes(v2Edi.Connexion, "SELECT FICSOR_FICHIER FROM dbo.FICHIER_SORTANT ORDER BY FICSOR_ID_FICSOR")).Select(l => l[0]).FirstOrDefault();
        List<string> mondeV2 =
        [
            .. await Monde(v2Edi.Connexion, "SELECT FICSOR_ID_FICSOR, FICSOR_CODE_EDI, FICSOR_ETAT, FICSOR_NOM_FICHIER, FICSOR_FICHIER_TYPE, FICSOR_IDF_CFT, FICSOR_ERREUR, FICSOR_FICHIER_XMLT_NOM, FICSOR_FICHIER_XMLT FROM dbo.FICHIER_SORTANT ORDER BY 1"),
            .. await Monde(v2Edi.Connexion, "SELECT FLUSOR_ID_FLUSOR, FLUSOR_CODE_EDI, RTRIM(FLUSOR_CODE_GREFFE), FLUSOR_ETAT, FLUSOR_RIG_ID, FLUSOR_REFERENCE, FLUSOR_FLUX_TYPE, FLUSOR_FLUX, FLUSOR_ID_FICSOR, FLUSOR_ERREUR FROM dbo.FLUX_SORTANT ORDER BY 1"),
            .. await Monde(v2Edi.Connexion, "SELECT PIJOSO_ID_PIJOSO, PIJOSO_ID_FLUSOR, PIJOSO_PIECE_NOM, PIJOSO_PIECE_TYPE, PIJOSO_PIECE_JOINTE, PIJOSO_BASE_VIDIGED, PIJOSO_GUID_VIDIGED, PIJOSO_GREFFE_BASE_VIDIGED FROM dbo.PIECE_JOINTE_SORTANT ORDER BY 1"),
            .. await Monde(v2Edi.Connexion, "SELECT NUMTRA_CODE_NUMTRA, NUMTRA_CODE_GREFFE, NUMTRA_NUM_TRANSMISSION FROM dbo.NUM_TRANSMISSION ORDER BY 1, 2"),
            .. await Monde(v2.Connexion, $"SELECT ACTDP_ID_ACDPS, ACTDP_INPI_ETAT FROM dbo.ACTE_DEPOSE ORDER BY 1"),
            .. await Monde(v2.Connexion, "SELECT ITDI_ID_ITDI, ITDI_ID_ACDPS, ITDI_IS_LAST FROM dbo.INPI_TRANS_DEPOT_IMR ORDER BY 1"),
            .. Zip(zipV2),
        ];
        List<string> mondeV3 =
        [
            .. await Monde(commune.Connexion, "SELECT Id, CodeEdi, Etat, Nom, Type, IdfCft, Erreur, NomXmlt, Xmlt FROM edi.FichierSortant ORDER BY 1"),
            .. await Monde(commune.Connexion, "SELECT Id, CodeEdi, CodeGreffe, Etat, RigId, Reference, Type, Flux, IdFichier, Erreur FROM edi.FluxSortant ORDER BY 1"),
            .. await Monde(commune.Connexion, "SELECT Id, IdFlux, Nom, Type, Contenu, BaseVidiged, GuidVidiged, GreffeBaseVidiged FROM edi.PieceJointeSortant ORDER BY 1"),
            .. await Monde(commune.Connexion, "SELECT CodeNumTransmission, CodeGreffe, Numero FROM edi.NumTransmission ORDER BY 1, 2"),
            .. await Monde(v3.Connexion, "SELECT Id AS ACTDP_ID_ACDPS, EtatInpi AS ACTDP_INPI_ETAT FROM rcs.ActeDepose ORDER BY 1"),
            .. await Monde(v3.Connexion, "SELECT ITDI_ID_ITDI, ITDI_ID_ACDPS, ITDI_IS_LAST FROM jeu.TransmissionV2 ORDER BY 1"),
            .. Zip(zipV3),
        ];
        var ecarts = NombreEcarts(mondeV2, mondeV3);
        if (Environment.GetEnvironmentVariable("RIGV3_INPI_DUMP") is { Length: > 0 } dump)   // pour lire les ecarts en entier
        { await File.WriteAllLinesAsync(Path.Combine(dump, "inpi-v2.txt"), mondeV2); await File.WriteAllLinesAsync(Path.Combine(dump, "inpi-v3.txt"), mondeV3); }
        Exiger(ecarts == 0 && mondeV2.Count > 4 * attendus.Count,
            $"comparaison V3 / code V2 sur les mêmes dépôts : le zip (nom, état, partenaire, XML technique), chaque flux (état, ligne, référence, demande d'archivage), " +
            $"chaque pièce (nom, contenu du bordereau, référence VidiGED), les numéros de transmission, l'état de chaque acte, INPI_TRANS_DEPOT_IMR, le contenu du zip " +
            $"(ordre, noms, XML hors horodatages, contenu des pages PDF) -- {mondeV2.Count} lignes ; {ecarts} écart(s)");
        try { Directory.Delete(tmpTemoin, true); } catch (IOException e) { Console.WriteLine("Nettoyage incomplet : " + e.Message); }

        // --- 4. Ce que la transmission doit etre, regle par regle de la V2.
        var flux = await Lignes(commune.Connexion, "SELECT Id, RigId, Etat, Reference, Flux, IdFichier, Erreur, Type FROM edi.FluxSortant WHERE CodeEdi = 'INPI_SUPDOUBLE_DEPOT' ORDER BY Id");
        var extraits = flux.Select(f => (int)f[1]!).ToHashSet();
        Exiger(extraits.SetEquals(attendus) && flux.All(f => (int)f[2]! == EtatsFluxSortant.DansFichier && f[6] is null && (string)f[7]! == "XML"),
            $"sélection : les {attendus.Count} dépôts attendus ont un flux « dans un fichier », sans erreur ; aucun des {refus.Length} jumeaux refusés ({string.Join(", ", refus.Select(r => r.Quoi))}) ; " +
            $"le bilan de 2 jours part ({flux.Count} flux)");
        var actes = (await Lignes(v3.Connexion, $"""
            SELECT a.Id AS ACTDP_ID_ACDPS, a.EtatInpi AS ACTDP_INPI_ETAT, d.NumeroDepot AS DPTRC_NUM_DEPOT, s.NumeroGestion, s.Siren, a.TypeActe AS ACTDP_ABREGE_PIECE, p.Libelle AS R_ABREGEPIEC_LIBELLE_ECRAN, a.AvecPageGarde,
                   d.CategorieDepot AS DPTRC_CATEGORIE_DEPOT, a.GuidDocument AS ACTDP_GUID_VIDIGED
            FROM rcs.ActeDepose AS a JOIN rcs.Depot AS d ON d.Id = a.IdDepot JOIN rcs.Action AS r ON r.IdDepot = d.Id
            JOIN rcs.Dossier AS s ON s.Id = r.IdDossier LEFT JOIN rcs.TypeActe AS p ON p.Code = a.TypeActe
            WHERE a.Id IN ({tous})
            """)).ToDictionary(a => (int)a[0]!);
        var transmissions = await Lignes(v3.Connexion, $"SELECT ITDI_ID_ITDI, ITDI_ID_ACDPS, ITDI_IS_LAST FROM jeu.TransmissionV2 WHERE ITDI_ID_ACDPS IN ({tous}) ORDER BY ITDI_ID_ITDI");
        Exiger(attendus.All(a => (string)actes[a][1]! == "2") && idsJumeaux.Take(refus.Length).Where((_, i) => i != 3).All(j => (string)actes[j][1]! == "1")
               && transmissions.Count == attendus.Count + 1 && transmissions.Count(t => true.Equals(t[2])) == attendus.Count
               && transmissions.Where(t => (int)t[1]! == ids[0]).Select(t => t[2]).SequenceEqual([false, true]),
            "base du greffe : chaque acte transmis passe « envoyé » (2) et a sa ligne INPI_TRANS_DEPOT_IMR, la dernière ; l'envoi précédent du 1er devient de l'historique ; les jumeaux refusés restent à 1");
        var referencesOk = flux.All(f =>
        {
            var a = actes[(int)f[1]!];
            var itdi = transmissions.LastOrDefault(t => (int)t[1]! == (int)f[1]!)?[0];
            return (string)f[3]! == $"Itdi={itdi};Depot={a[2]};Dossier={a[3]};Siren={a[4]};Piece={a[5]} ({a[6]})";
        });
        Exiger(referencesOk, "référence de chaque flux : « Itdi=…;Depot=…;Dossier=…;Siren=…;Piece=ABRÉGÉ (libellé) » (FDDA 16523), la transmission écrite");

        // Le zip.
        Exiger(fichiers.Count == 1 && (int)fichiers[0][2]! == EtatsFichierSortant.Construit && (string)fichiers[0][3]! == "ZIP" && (string)fichiers[0][4]! == "INPIDOC" && fichiers[0][9] is null
               && flux.All(f => Equals(f[5], fichiers[0][0])),
            "un zip (moins de 100 flux), construit, type ZIP, partenaire CFT de l'EDI ; chaque flux y est rattaché");
        if (fichiers.Count != 1) return;
        var nomZip = (string)fichiers[0][1]!;
        var motif = new Regex(@"^C0038A0001L(\d{6})D(\d{8})H(\d{6})TDACDCPINPI\.zip$");
        var m = motif.Match(nomZip);
        var numeros = await Lignes(commune.Connexion, "SELECT CodeNumTransmission, CodeGreffe, Numero FROM edi.NumTransmission");
        Exiger(m.Success && int.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture) == attendus.Count + 1 && numeros.Count == 1 && (int)numeros[0][2]! == attendus.Count + 1,
            $"nom Extelia du zip {nomZip} : C client A abonné L numéro D date H heure T type P plateforme ; le numéro de transmission sert une fois par acte extrait puis une fois pour le zip, comme la V2 ({numeros.Select(n => n[2]).FirstOrDefault()})");
        var entrees = Entrees((byte[])fichiers[0][5]!);
        var nomXmlt = (string)fichiers[0][6]!;
        var prefixe = nomZip[..nomZip.IndexOf('T')];
        // Le témoin V2 archive le répertoire par nom (SocleInpi.cs, AmiArchive.InsertDirectory).
        // La séquence 001 du XML technique et sa position physique dans le ZIP sont distinctes.
        var techniqueZip = entrees.Single(e => e.Nom == nomXmlt);
        Exiger(entrees.Count == 1 + 2 * attendus.Count && nomXmlt == $"{prefixe}TXMLTCS001PINPI.xml"
               && techniqueZip.Octets.SequenceEqual((byte[])fichiers[0][7]!)
               && zipV2 is byte[] temoin && Entrees(temoin).Select(e => N(e.Nom)).SequenceEqual(entrees.Select(e => N(e.Nom))),
            $"ZIP sur disque : même ordre des {entrees.Count} entrées que le témoin V2, XML technique de séquence 1 conservé à part");
        var technique = XDocument.Load(new MemoryStream(techniqueZip.Octets));
        var demandes = technique.Root!.Elements("demandeArchivageCentralisation").ToList();
        var identites = pp.ToDictionary(p => p.Acte, p => p.Identite.Attendu);
        var ppConformes = 0;
        var sequence = 2;
        var zipOk = true;
        var problemes = new List<string>();
        foreach (var f in flux)
        {
            if ((int)f[2]! != EtatsFluxSortant.DansFichier) { zipOk = false; continue; }
            var idActe = (int)f[1]!;
            var a = actes[idActe];
            var bdx = $"{prefixe}TPIJTXS{sequence:000}PINPI.XML";
            var pdf = $"{prefixe}TPIJTES{sequence:000}PINPI.PDF";
            var d = demandes.ElementAtOrDefault(sequence - 2);
            var infoArchivage = d?.Element("infoArchivageCentralisation")?.Element("infoArchivage");
            var bordereau = entrees.FirstOrDefault(e => e.Nom == bdx).Octets;
            if (bordereau is not null && identites.TryGetValue(idActe, out var attendu))
            {
                // INPISupDoubleOrigBordereauXml.cs:68-80,233-243 : vérifier les champs dans le ZIP lui-même.
                var xml = XDocument.Load(new MemoryStream(bordereau));
                var entreprise = xml.Root?.Element("identificationDossier")?.Element("infoEntreprise");
                var forme = entreprise?.Element("formeJuridique");
                var categorie = (string)a[8]!;
                var profil = xml.Root?.Element("infoDocument")?.Element("profilDocument");
                var profilConforme = categorie is "B" or "K" ? profil?.Element("profilComptesAnnuels") is not null
                    : profil?.Element("profilActe")?.Element("codeNatureActe")?.Value == (categorie switch { "P" => "R", "N" => "E", _ => "P" });
                if (entreprise?.Element("denomination")?.Value == attendu && entreprise.Element("natureEntreprise")?.Value == "A"
                    && forme?.Element("codeFormeJuridique")?.Value == "" && forme.Element("libelleFormeJuridique")?.Value == "" && profilConforme)
                    ppConformes++;
            }
            var document = entrees.FirstOrDefault(e => e.Nom == pdf).Octets;
            var original = pdfs[(Guid)a[9]!];
            var avecGarde = true.Equals(a[7]);
            var conforme = document is not null && (avecGarde ? Pages(document) == Pages(original, 1) : document.SequenceEqual(original));
            var cle = infoArchivage?.Element("signatureParDelegation")?.Element("cleDemande")?.Value;
            var cleAttendue = DepotsInpi.CleDemande("GRENOBLE-BANC", ((int)f[0]!).ToString(CultureInfo.InvariantCulture), "cle-du-banc-pas-un-secret");
            var ok = bordereau is not null && infoArchivage?.Element("fichierBordereauXml")?.Value == bdx && infoArchivage?.Element("fichierDocument")?.Value == pdf
                     && conforme && cle == cleAttendue && d!.Element("referenceCentralisation")?.Element("identifiantCentralisation")?.Value == ((int)f[0]!).ToString(CultureInfo.InvariantCulture);
            if (!ok) problemes.Add($"séquence {sequence} : bordereau {(bordereau is null ? "absent" : "ok")}, PDF conforme {conforme}, clé {(cle == cleAttendue ? "ok" : "invalide")}");
            zipOk &= ok;
            sequence++;
        }
        // Ce que le greffe envoie, d'une version de la V3 a l'autre : le nom du zip porte l'heure, il ne compte pas dans l'empreinte.
        var envoyes = string.Concat(entrees.Where(e => e.Nom.EndsWith(".XML", StringComparison.Ordinal)).OrderBy(e => e.Nom, StringComparer.Ordinal).Select(e => Encoding.Latin1.GetString(e.Octets).Replace(prefixe, "", StringComparison.Ordinal)));
        Console.WriteLine($"    empreinte des {entrees.Count(e => e.Nom.EndsWith(".XML", StringComparison.Ordinal))} fichiers XML du zip (nom du zip ote) : SHA-256 {Convert.ToHexString(SHA256.HashData(Encoding.Latin1.GetBytes(envoyes)))}");
        Exiger(ppConformes == pp.Count, $"ZIP : {ppConformes}/{pp.Count} bordereaux PP avec dénomination exacte, nature A, forme vide et profil conforme");
        Exiger(zipOk && demandes.Count == attendus.Count,
            $"par flux, dans l'ordre (séquences 2 à {sequence - 1}) : bordereau PIJTX…XML et PDF PIJTE…PDF nommés dans sa demande ; PDF identique ou mêmes pages après retrait de la garde ; " +
            $"cléDemande = SHA-256(identifiant + n° du flux + clé) ({string.Join(" ; ", problemes)})");
        var invalides = entrees.Where(e => e.Nom.EndsWith(".XML", StringComparison.OrdinalIgnoreCase))
            .Select(e => (e.Nom, Erreur: Valider(e.Octets, Path.Combine(schemas, e.Nom == nomXmlt ? "geid_demande_archivage_centralisation_document.xsd" : "dbor_bordereau.xsd"))))
            .Where(e => e.Erreur is not null).ToList();
        Exiger(invalides.Count == 0, $"chaque bordereau et le XML technique sont valides par les schémas de la V2 ({string.Join(" ; ", invalides.Select(i => i.Nom + " : " + i.Erreur))})");
        var pieces = await Lignes(commune.Connexion, "SELECT p.IdFlux, p.Nom, p.Type, p.BaseVidiged, p.GuidVidiged, p.GreffeBaseVidiged, CASE WHEN p.Contenu IS NULL THEN 0 ELSE 1 END FROM edi.PieceJointeSortant AS p ORDER BY p.Id");
        Exiger(pieces.Count == 2 * attendus.Count && pieces.Where(p => (string)p[2]! == "PDF").All(p => (string)p[3]! == "DEPOT" && (string)p[5]! == Greffe && (int)p[6]! == 0)
               && pieces.Where(p => (string)p[2]! == "XML").All(p => (int)p[6]! == 1) && pieces.All(p => entrees.Any(e => e.Nom == (string)p[1]!)),
            "pièces de chaque flux : le bordereau (contenu) et la RÉFÉRENCE du PDF dans la GED du greffe (DEPOT, GUID, greffe ; sans contenu), renommées comme dans le zip");
        foreach (var e in entrees.Take(3)) Console.WriteLine($"      {e.Nom} ({e.Octets.Length} octets)");

        // --- 5. Un second soir sans depot nouveau : rien ; l'activation ; aucun envoi.
        var avant = Directory.GetFiles(dossierSortie).Length;
        await Traiter(EnvoiDepotsInpi.ChargeExtraire);
        await Traiter(EnvoiDepotsInpi.ChargeConstruire);
        Exiger((long)(await Scalaire(commune.Connexion, "SELECT COUNT_BIG(*) FROM edi.FluxSortant"))! == flux.Count && Directory.GetFiles(dossierSortie).Length == avant
               && await Dues(Greffe, 20, 0) == "",
            "second passage : aucun flux ni fichier de plus, plus rien n'est dû");
        var parDefaut = new EnvoiDepotsInpi(catalogue, baseCommune, journal, new ReglagesSupervision(), Config(), NullLogger<EnvoiDepotsInpi>.Instance);
        var tousActifs = new EnvoiDepotsInpi(catalogue, baseCommune, journal, new ReglagesSupervision(),
            Config((EnvoiDepotsInpi.CleGreffes, "*"), (EnvoiAvisRcsBanqueDeFrance.CleDossierSortie, dossierSortie)), NullLogger<EnvoiDepotsInpi>.Instance);
        Exception? sansDossier = null;
        try { _ = new EnvoiDepotsInpi(catalogue, baseCommune, journal, new ReglagesSupervision(), Config((EnvoiDepotsInpi.CleGreffes, Greffe)), NullLogger<EnvoiDepotsInpi>.Instance); }
        catch (InvalidOperationException e) { sansDossier = e; }
        Exiger(!parDefaut.EstActif(Greffe) && tousActifs.EstActif(Inactif) && sansDossier?.Message.Contains(EnvoiAvisRcsBanqueDeFrance.CleDossierSortie) == true,
            $"activation : sans réglage ({EnvoiDepotsInpi.CleGreffes} vide) aucun greffe ne part ; « * » les active tous ; actif sans dossier de sortie = refus au démarrage");
        // Relance d'un acte sans garde et d'un autre avec garde, déjà comparés à la V2.
        // On vérifie les échecs au même point d'entrée que le succès, en conservant l'historique.
        var sansGardeId = attendus.First(id => !true.Equals(actes[id][7]));
        var idGarde = 1956558;
        var lien = (Guid)actes[sansGardeId][9]!;
        await Sql(v3.Connexion, """
            UPDATE rcs.ActeDepose SET EtatInpi='1' WHERE Id IN (@a,@b);
            UPDATE v2.GED_RIG SET GDRG_BASE_VIDIGED='JUDICIAIRE' WHERE GDRG_GUID_VIDIGED=@guid;
            UPDATE v2.GED_RIG SET GDRG_FICHIER=0x255044462D WHERE GDRG_GUID_VIDIGED=@garde;
            """, ("@a", sansGardeId), ("@b", idGarde), ("@guid", lien), ("@garde", jourJ));
        async Task VerifierRefus(string motif)
        {
            await Traiter(EnvoiDepotsInpi.ChargeConstruire);
            Exiger(await Scalaire(v3.Connexion, $"SELECT COUNT(*) FROM rcs.ActeDepose WHERE Id IN ({sansGardeId},{idGarde}) AND EtatInpi='1'") is 2
                   && (int)(await Scalaire(v3.Connexion, "SELECT COUNT(*) FROM jeu.TransmissionV2"))! == transmissions.Count
                   && await Scalaire(commune.Connexion, $"SELECT COUNT(*) FROM edi.FluxSortant WHERE Etat={EtatsFluxSortant.ErreurIntegration} AND IdFichier IS NULL AND Erreur IS NOT NULL") is 2
                   && await Scalaire(commune.Connexion, "SELECT COUNT(*) FROM edi.FichierSortant") is 1 && Directory.GetFiles(dossierSortie).Length == avant,
                $"{motif} : deux actes à 1, refus tracés, aucune transmission, aucun ZIP même partiel");
        }
        await Traiter(EnvoiDepotsInpi.ChargeExtraire);
        await VerifierRefus("PDF absent sans garde (même GUID judiciaire), PDF tronqué avec garde");
        await Sql(v3.Connexion, """
            UPDATE v2.GED_RIG SET GDRG_BASE_VIDIGED='DEPOT', GDRG_FICHIER=@autre WHERE GDRG_GUID_VIDIGED=@guid;
            UPDATE v2.GED_RIG SET GDRG_FICHIER=@original WHERE GDRG_GUID_VIDIGED=@garde;
            """, ("@autre", pdfs[jourJ]), ("@guid", lien), ("@original", pdfs[jourJ]), ("@garde", jourJ));
        await Traiter(EnvoiDepotsInpi.ChargeExtraire);
        await Sql(commune.Connexion, "UPDATE edi.PieceJointeSortant SET GreffeBaseVidiged=@g WHERE GuidVidiged=@guid AND IdFlux IN (SELECT Id FROM edi.FluxSortant WHERE IdFichier IS NULL)",
            ("@g", Inactif), ("@guid", jourJ.ToString()));
        await VerifierRefus("PDF homonyme d’un autre acte et référence d’un autre greffe");
        await Sql(v3.Connexion, "UPDATE v2.GED_RIG SET GDRG_FICHIER=@pdf WHERE GDRG_GUID_VIDIGED=@guid", ("@pdf", pdfs[lien]), ("@guid", lien));
        await Traiter(EnvoiDepotsInpi.ChargeExtraire);
        await Traiter(EnvoiDepotsInpi.ChargeConstruire);
        await Traiter(EnvoiDepotsInpi.ChargeExtraire);
        await Traiter(EnvoiDepotsInpi.ChargeConstruire);
        Exiger((int)(await Scalaire(v3.Connexion, "SELECT COUNT(*) FROM jeu.TransmissionV2"))! == transmissions.Count + 2
               && (int)(await Scalaire(commune.Connexion, "SELECT COUNT(*) FROM edi.FluxSortant"))! == flux.Count + 2
               && await Scalaire(v3.Connexion, $"SELECT COUNT(*) FROM rcs.ActeDepose WHERE Id IN ({sansGardeId},{idGarde}) AND EtatInpi='2'") is 2
               && Directory.GetFiles(dossierSortie).Length == avant + 1
               && Entrees((byte[])(await Scalaire(commune.Connexion, "SELECT TOP 1 Contenu FROM edi.FichierSortant ORDER BY Id DESC"))!).Count == 5,
            "après correction et deux relances, les deux flux repris donnent deux transmissions et un seul ZIP de cinq entrées");
        avant = Directory.GetFiles(dossierSortie).Length;
        // Deux actes jamais transmis deviennent éligibles, mais sans aucun nom ou sans aucun prénom.
        // Le schéma d'une dénomination libre ne suffit pas pour refuser une identité partielle.
        var sansNom = invalidesPp[0];
        var sansPrenom = invalidesPp[1];
        await Sql(v3.Connexion, """
            UPDATE rcs.InscritPhysique SET NomUsage = NULL, Patronyme = '  ' WHERE IdDossier = @d1;
            UPDATE rcs.InscritPhysique SET Prenom = NULL, Prenoms = '' WHERE IdDossier = @d2;
            UPDATE rcs.ActeDepose SET EtatInpi = '1' WHERE Id IN (@a, @b);
            """, ("@d1", sansNom.Dossier), ("@d2", sansPrenom.Dossier), ("@a", sansNom.Acte), ("@b", sansPrenom.Acte));
        await Traiter(EnvoiDepotsInpi.ChargeExtraire);
        await Traiter(EnvoiDepotsInpi.ChargeConstruire);
        foreach (var (id, motifRefus) in new[] { (sansNom.Acte, "nom d’usage"), (sansPrenom.Acte, "prénom") })
        {
            var erreur = await Scalaire(commune.Connexion, $"""
                SELECT Erreur FROM edi.FluxSortant f WHERE f.RigId = {id} AND f.Etat = {EtatsFluxSortant.ErreurExtraction}
                  AND f.IdFichier IS NULL AND f.Flux IS NULL AND NOT EXISTS (SELECT 1 FROM edi.PieceJointeSortant p WHERE p.IdFlux = f.Id)
                """);
            var etat = await Scalaire(v3.Connexion, $"""
                SELECT EtatInpi AS ACTDP_INPI_ETAT FROM rcs.ActeDepose WHERE Id = {id}
                  AND NOT EXISTS (SELECT 1 FROM jeu.TransmissionV2 WHERE ITDI_ID_ACDPS = {id})
                """);
            Exiger(erreur is string message && message.Contains(motifRefus, StringComparison.OrdinalIgnoreCase) && etat is "1"
                   && Directory.GetFiles(dossierSortie).Length == avant, $"PP sans {motifRefus} ni repli : erreur explicite, acte à 1, aucune pièce, transmission ni archive supplémentaire");
        }
        try { Directory.Delete(dossierSortie, true); } catch (IOException e) { Console.WriteLine("Nettoyage incomplet : " + e.Message); }
    }

    /// <summary>Un PDF fabrique pour un GUID de VidiGED : 3 pages, la premiere (la « page de garde ») large de 100 points, les autres de 595 :
    /// le banc sait ainsi laquelle a ete otee. Sans texte (aucune police a resoudre).</summary>
    private static byte[] Pdf(string guid)
    {
        using var document = new PdfDocument();
        document.Info.Title = guid;
        for (var i = 1; i <= 3; i++)
        {
            var page = document.AddPage();
            page.Width = XUnit.FromPoint(i == 1 ? 100 : 595);
            page.Height = XUnit.FromPoint(842);
            using var dessin = XGraphics.FromPdfPage(page);
            dessin.DrawLine(XPens.Black, 5, i * 10, 10 + Guid.Parse(guid).ToByteArray()[i], 30 + i);
        }
        using var ms = new MemoryStream();
        document.Save(ms, false);
        return ms.ToArray();
    }

    /// <summary>Comparer chaque page et ses flux graphiques dans leur ordre, sans les dates du conteneur PDF.</summary>
    private static string Pages(byte[] pdf, int ignorer = 0)
    {
        using var d = PdfReader.Open(new MemoryStream(pdf), PdfDocumentOpenMode.Import);
        return string.Join(";", d.Pages.Cast<PdfPage>().Skip(ignorer).Select(p =>
            $"{p.Width.Point}x{p.Height.Point}:{p.Rotate}:" + string.Join(",", Enumerable.Range(0, p.Contents.Elements.Count)
                // fix-ok: GetObject renvoie PdfObject (CS1061). Un flux de page est un dictionnaire avec un contenu binaire.
                .Select(i => p.Contents.Elements.GetObject(i) is PdfDictionary { Stream: { } flux }
                    ? Convert.ToHexString(SHA256.HashData(flux.Value))
                    : throw new InvalidDataException("Flux de page PDF absent.")))));
    }

    private static int NombreEcarts(List<string> v2, List<string> v3)
    {
        // Ne pas faire figurer les données des dossiers dans les diagnostics.
        return Math.Abs(v2.Count - v3.Count) + v2.Zip(v3).Count(l => l.First != l.Second);
    }

    private static async Task<(int Code, string Sortie)> Lancer(string exe, IEnumerable<string> arguments)
    {
        var info = new System.Diagnostics.ProcessStartInfo(exe) { RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false };
        foreach (var a in arguments) info.ArgumentList.Add(a);
        using var p = System.Diagnostics.Process.Start(info)!;
        var sortie = p.StandardOutput.ReadToEndAsync();
        var erreur = p.StandardError.ReadToEndAsync();
        await p.WaitForExitAsync();
        return (p.ExitCode, await sortie + await erreur);
    }

    /// <summary>Le temoin tourne sur System.Data.SqlClient (.NET Framework) : une chaine de connexion a l'ancienne.</summary>
    private static string PourV2(string connexion)
    {
        var b = new SqlConnectionStringBuilder(connexion);
        return $"Data Source={b.DataSource};Initial Catalog={b.InitialCatalog};"
             + (b.IntegratedSecurity ? "Integrated Security=True;" : $"User ID={b.UserID};Password={b.Password};") + "Encrypt=True;TrustServerCertificate=True";
    }

    private static string Resume(string sortie)
    {
        var lignes = sortie.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        return string.Join(" / ", lignes.Where(l => l.StartsWith("extraits=", StringComparison.Ordinal) || l.StartsWith("ECHEC", StringComparison.Ordinal) || l.StartsWith("LOG", StringComparison.Ordinal)).Take(4));
    }

    private static string Dernieres(string sortie)
        => string.Join(" / ", sortie.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).TakeLast(3));

    private static string? Valider(byte[] xml, string schema)
    {
        var set = new System.Xml.Schema.XmlSchemaSet { XmlResolver = System.Xml.XmlResolver.FileSystemResolver };
        set.Add(null, schema);
        var erreurs = new List<string>();
        var parametres = new System.Xml.XmlReaderSettings { ValidationType = System.Xml.ValidationType.Schema, Schemas = set };
        parametres.ValidationEventHandler += (_, e) => erreurs.Add(e.Message);
        using (var lecteur = System.Xml.XmlReader.Create(new MemoryStream(xml), parametres)) while (lecteur.Read()) { }
        return erreurs.Count == 0 ? null : string.Join(" / ", erreurs);
    }

    private static List<(string Nom, byte[] Octets)> Entrees(byte[] zip)
    {
        using var archive = new ZipArchive(new MemoryStream(zip), ZipArchiveMode.Read);
        return [.. archive.Entries.Select(e => { using var s = e.Open(); using var ms = new MemoryStream(); s.CopyTo(ms); return (e.FullName, ms.ToArray()); })];
    }

    private static Task Sql(string connexion, string sql, params (string Nom, object? Valeur)[] p)
    {
        sql = BancBodacc.Ici(connexion, sql);
        return LiensDuJeu.PoserAsync(connexion, sql, () => Jouer(connexion, sql, p));
    }


    private static async Task Jouer(string connexion, string sql, params (string Nom, object? Valeur)[] p)
    {
        await using var cn = new SqlConnection(connexion);
        await cn.OpenAsync();
        await using var cmd = new SqlCommand(sql, cn) { CommandTimeout = 300 };
        foreach (var (n, v) in p) cmd.Parameters.AddWithValue(n, v ?? DBNull.Value);
        await cmd.ExecuteNonQueryAsync();
    }

    private static async Task<object?> Scalaire(string connexion, string sql)
    {
        sql = BancBodacc.Ici(connexion, sql);
        await using var cn = new SqlConnection(connexion);
        await cn.OpenAsync();
        await using var cmd = new SqlCommand(sql, cn) { CommandTimeout = 300 };
        var v = await cmd.ExecuteScalarAsync();
        return v is DBNull ? null : v;
    }

    private static async Task<List<object?[]>> Lignes(string connexion, string sql)
    {
        sql = BancBodacc.Ici(connexion, sql);
        var lues = new List<object?[]>();
        await using var cn = new SqlConnection(connexion);
        await cn.OpenAsync();
        await using var cmd = new SqlCommand(sql, cn) { CommandTimeout = 300 };
        await using var r = await cmd.ExecuteReaderAsync();
        while (await r.ReadAsync())
        {
            var ligne = new object?[r.FieldCount];
            for (var i = 0; i < r.FieldCount; i++) ligne[i] = r.IsDBNull(i) ? null : r.GetValue(i);
            lues.Add(ligne);
        }
        return lues;
    }

    /// <summary>La table <paramref name="table"/> de <paramref name="source"/>, creee dans <paramref name="cible"/> si elle n'y est pas :
    /// memes colonnes, memes types, identite comprise, sans contrainte (les tables v2.* de la base V3 sont faites par la recopie, pas par les migrations).</summary>
    private static async Task CopierStructure(string source, string table, string cible, string tableCible)
    {
        if (LiensDuJeu.CibleDe(tableCible) != tableCible) { await LiensDuJeu.DemandesDUnExtraitAsync(cible); return; }
        var colonnes = await Lignes(source, $"""
            SELECT c.name, t.name, c.max_length, c.precision, c.scale, c.is_nullable, c.is_identity
            FROM sys.columns AS c JOIN sys.types AS t ON t.user_type_id = c.user_type_id WHERE c.object_id = OBJECT_ID('{table}') ORDER BY c.column_id
            """);
        if (colonnes.Count == 0) throw new InvalidOperationException($"{table} absente de la copie de dev");
        static string Type(object?[] c)
        {
            var t = (string)c[1]!;
            var l = Convert.ToInt32(c[2], CultureInfo.InvariantCulture);
            return t switch
            {
                "varchar" or "char" or "varbinary" or "binary" => $"{t}({(l == -1 ? "max" : l.ToString(CultureInfo.InvariantCulture))})",
                "nvarchar" or "nchar" => $"{t}({(l == -1 ? "max" : (l / 2).ToString(CultureInfo.InvariantCulture))})",
                "decimal" or "numeric" => $"{t}({c[3]}, {c[4]})",
                "datetime2" or "time" or "datetimeoffset" => $"{t}({c[4]})",
                _ => t,
            };
        }
        var definition = string.Join(", ", colonnes.Select(c => $"[{c[0]}] {Type(c)}{((bool)c[6]! ? " IDENTITY(1, 1)" : "")}{((bool)c[5]! ? " NULL" : " NOT NULL")}"));
        var schema = table.Split('.')[0];
        await Sql(cible, $"IF SCHEMA_ID('{schema}') IS NULL EXEC ('CREATE SCHEMA [{schema}]'); IF OBJECT_ID('{tableCible}', 'U') IS NULL CREATE TABLE {tableCible} ({definition});");
    }

    /// <summary>Les lignes de <paramref name="table"/> qui passent <paramref name="filtre"/>, copiees telles quelles (identite comprise), sur les colonnes communes.</summary>
    private static async Task CopierLignes(string source, string table, string cible, string tableCible, string filtre)
    {
        if (LiensDuJeu.CibleDe(tableCible) is var vue && vue != tableCible) { tableCible = vue; await LiensDuJeu.DemandesDUnExtraitAsync(cible); }
        async Task<HashSet<string>> Colonnes(string cn, string t) => [.. (await Lignes(cn, $"SELECT name FROM sys.columns WHERE is_computed = 0 AND object_id = OBJECT_ID('{t}')")).Select(l => (string)l[0]!)];
        var communes = (await Colonnes(source, table)).Intersect(await Colonnes(cible, tableCible), StringComparer.OrdinalIgnoreCase).ToList();
        await using var cnSource = new SqlConnection(source);
        await cnSource.OpenAsync();
        await using var cmd = new SqlCommand($"SELECT {string.Join(", ", communes.Select(c => "[" + c + "]"))} FROM {table} WHERE {filtre}", cnSource) { CommandTimeout = 300 };
        await using var r = await cmd.ExecuteReaderAsync();
        await using var cnCible = new SqlConnection(cible);
        await cnCible.OpenAsync();
        using var copie = new SqlBulkCopy(cnCible, SqlBulkCopyOptions.KeepIdentity | SqlBulkCopyOptions.KeepNulls, null) { DestinationTableName = tableCible, BulkCopyTimeout = 300 };
        foreach (var c in communes) copie.ColumnMappings.Add(c, c);
        await copie.WriteToServerAsync(r);
    }
}
