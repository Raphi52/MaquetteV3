using RigV3.Bancs;
using System.Globalization;
using System.IO.Compression;
using System.Text;
using System.Text.RegularExpressions;
using Microsoft.Data.SqlClient;
using RigV3.Base;
using RigV3.Serveur.Socle.Echanges;
using Bdf = BancBanqueDeFrance;

// Section 6 bis du banc des ECHANGES : DE VRAIS PLIS (lot 3 du plan-30d57fd7, 23/12/2026). Lrar.cs joue un jeu fabrique, un cas par regle ; ici les lettres
// sont TIREES AU SORT parmi les 29 075 LRAR Premium mises sous pli de RIG_DEV (greffe 3801), ordre de l'empreinte de leur numero et de la graine : le tirage se
// rejoue a l'identique, et « --lrar-reel <graine> » en fait un autre.
//
//   A. L'HISTOIRE REJOUEE. Pour chaque lettre, le centre d'impression recoit ses vrais statuts (LRAR_DEMAT) et La Poste son vrai accuse, aux instants ou ils sont
//      arrives ; la V3 passe a chaque instant ou RIG v2 a pu agir, avec l'heure de cet instant. Temoin : CE QUE RIG v2 A ECRIT EN PRODUCTION (LRAR_INFOS, LRAR_DEMAT,
//      VIDIGED_INDEX, DIVERGENCE_PJ de RIG_DEV).
//   B. LE CODE DE RIG v2 COMPILE (OracleLrar, version de reference ae2c2f5fe) sur les memes lettres, tout arrive : LRAR_INFOS et LRAR_DEMAT, toutes colonnes, 0 ecart.
//   C. LE SUIVI DU CENTRE : les dates d'impression, d'affranchissement et de remise des memes lettres, et celles de vraies editions du lot 1, effacees puis rendues par
//      la V3 et par ExtraireRigRig de RIG v2 (requete de l'EDI lue dans EDI_SORTANT) ; comparees entre elles et a la production.
//   D. LES VRAIS FICHIERS DE LA POSTE (EDI_GREFFE_2025 garde ceux des 16 et 17/02/2026) : chaque ZIP decoupe par la V3, compare aux flux que RIG v2 en a tires.
// Les tables du centre (IMP_ENVELOPPE, SUIVI_ENVELOPPE) n'existent nulle part hors production : elles sont RECONSTRUITES depuis ces lignes. Le type de date de chaque
// code de statut est lu de meme (la date de reception d'une lettre est celle du statut qui l'a posee). Le PDF d'un accuse anterieur au 16/02/2026 est fictif.
// Lecture seule sur SQL-DEV ; bases jetables sur le poste ; aucun nom n'est affiche.
internal static partial class BancLrar
{
    private const string Reel = "3801";
    private static string Dev(string b) => $"Server=SQL-DEV\\DEV;Database={b};Integrated Security=True;TrustServerCertificate=True;Application Name=RigV3.EchangesCheck;ApplicationIntent=ReadOnly;Connect Timeout=20";
    private static readonly Regex Instant = new(@"\d{2}/\d{2}/\d{4} \d{2}:\d{2}:\d{2}", RegexOptions.CultureInvariant);

    /// <summary>Les lignes d'une requete, valeurs telles quelles.</summary>
    private static async Task<List<object?[]>> Brutes(string connexion, string sql, params (string Nom, object? Valeur)[] p)
    {
        var lues = new List<object?[]>();
        await using var cn = new SqlConnection(connexion);
        await cn.OpenAsync();
        await using var cmd = new SqlCommand(sql, cn) { CommandTimeout = 300 };
        foreach (var (n, v) in p) cmd.Parameters.AddWithValue(n, v ?? DBNull.Value);
        await using var r = await cmd.ExecuteReaderAsync();
        while (await r.ReadAsync())
        {
            var ligne = new object?[r.FieldCount];
            for (var i = 0; i < r.FieldCount; i++) ligne[i] = r.IsDBNull(i) ? null : r.GetValue(i);
            lues.Add(ligne);
        }
        return lues;
    }

    private sealed record LettreReelle(string Numero, int Enveloppe, string? Demande, bool Agent, DateTime? Accuse, string Voie);

    public static async Task ReelAsync(string racine, string sourcesV2, string dossierTemoin, Action<bool, string> exigerTout, string? graine = null, bool complet = true)
    {
        void Exiger(bool ok, string quoi) => exigerTout(ok, "LRAR RÉEL : " + quoi);
        graine = string.IsNullOrWhiteSpace(graine) ? "lot3" : graine;
        string rig = Dev("RIG_DEV"), edi = Dev("EDI_GREFFE_2025");
        Console.WriteLine($"\n--- LRAR : vrais plis de RIG_DEV, tirage « {graine} »");
        var sortie = Path.Combine(racine, "tests", "EchangesCheck", "binverif", "oracle-lrar") + Path.DirectorySeparatorChar;
        ExtraireReception(sourcesV2, sortie);
        var (codeConstruction, journal) = await Lancer("dotnet", ["build", Path.Combine(dossierTemoin, "OracleLrar.proj"), "--nologo", "-v:q", $"-p:OutputPath={sortie}", $"-p:SourcesV2={sourcesV2}"]);
        Exiger(codeConstruction == 0, "le témoin de RIG v2 se construit" + (codeConstruction == 0 ? "" : " : " + Dernieres(journal)));
        if (codeConstruction != 0) return;

        // --- Le tirage : 60 lettres parmi toutes (24 dans le banc complet, qui rejoue les memes), 10 de plus (6) parmi les 155 lettres de divergence (0,5 % des lettres, une autre voie de classement).
        const string Tirage = """
            SELECT TOP ({0}) i.LRARI_NUM_LRAR, i.LRARI_ID_ENVELOPPE,
                   (SELECT TOP (1) m.DMND_NUM_DEMANDE FROM dbo.DEMANDE_EDITION d JOIN dbo.DEMANDE m ON m.DMND_ID_DMND = d.DMNED_ID_DMND WHERE d.DMNED_NUM_LRAR = i.LRARI_NUM_LRAR ORDER BY d.DMNED_ID_DMNED),
                   CASE WHEN i.LRARI_UTIL_MODIF IS NULL THEN 0 ELSE 1 END,
                   (SELECT TOP (1) x.VGIDX_DATE_RECEPTION FROM dbo.VIDIGED_INDEX x WHERE x.VGIDX_NUM_LRAR = i.LRARI_NUM_LRAR AND x.VGIDX_ORIGINE = 'EDI LA POSTE entrant' ORDER BY x.VGIDX_ID_VGIDX),
                   (SELECT TOP (1) i.LRARI_DATE_RECEPTION FROM dbo.DEMANDE_EDITION d JOIN dbo.DIVERGENCE_PJ p ON p.DIVPJ_ID_DIVER = TRY_CONVERT(int, d.DMNED_VALEUR_ID_SOURCE)
                    WHERE d.DMNED_NUM_LRAR = i.LRARI_NUM_LRAR AND d.DMNED_CODE_ENTITE_SOURCE = 'DIVERGENCE' AND p.DIVPJ_NOM_FICHIER LIKE 'ARN[_]' + RTRIM(i.LRARI_ID_PLI_CIP) + '[_]%')
            FROM dbo.LRAR_INFOS i WHERE i.LRARI_TYPE = 'CIPREMIUM_LRAR' AND i.LRARI_ID_ENVELOPPE IS NOT NULL {1}
            ORDER BY HASHBYTES('SHA2_256', CONCAT(@graine, i.LRARI_NUM_LRAR))
            """;
        var lettres = new List<LettreReelle>();
        foreach (var (n, filtre) in new[] { (complet ? 60 : 24, ""), (complet ? 10 : 6, "AND EXISTS (SELECT 1 FROM dbo.DEMANDE_EDITION d WHERE d.DMNED_NUM_LRAR = i.LRARI_NUM_LRAR AND d.DMNED_CODE_ENTITE_SOURCE = 'DIVERGENCE')") })
            foreach (var l in await Brutes(rig, string.Format(CultureInfo.InvariantCulture, Tirage, n, filtre), ("@graine", graine)))
                if (lettres.All(x => x.Numero != (string)l[0]!))
                    lettres.Add(new((string)l[0]!, (int)l[1]!, l[2] as string, (int)l[3]! == 1, l[4] as DateTime? ?? l[5] as DateTime?, l[4] is not null ? "GED" : l[5] is not null ? "divergence" : "aucun"));
        var nums = string.Join(",", lettres.Select(l => $"'{l.Numero}'"));
        Exiger(lettres.Count >= (complet ? 60 : 24), $"{lettres.Count} lettres tirées au sort : {lettres.Count(l => l.Voie == "GED")} accusés classés dans la GED judiciaire, {lettres.Count(l => l.Voie == "divergence")} "
            + $"dans une divergence, {lettres.Count(l => l.Voie == "aucun")} sans accusé, {lettres.Count(l => l.Agent)} modifiées par un agent");

        // --- Les bases : le vrai schema de RIG_DEV des deux cotes, les seules lignes de ces lettres et de leur affaire.
        await using var v2Commun = await BaseJetable.CreerAsync("LrarReelV2Commun");
        await using var v2Edi = await BaseJetable.CreerAsync("LrarReelV2Edi");
        await using var v2G = await BaseJetable.CreerAsync("LrarReelV2G");
        await using var v3Centre = await BaseJetable.CreerAsync("LrarReelV3Centre");
        await using var v3Commune = await BaseJetable.CreerAsync("LrarReelV3Commune");
        await using var v3G = await BaseJetable.CreerAsync("LrarReelV3G");
        foreach (var b in new[] { v3Commune, v3G }) await Migrateur.AppliquerAsync(b.Connexion, Path.Combine(racine, "Base", "migrations"));
        await LiensDuJeu.DemandesAsync(v3G.Connexion);
        foreach (var c in new[] { v2Commun.Connexion, v3Centre.Connexion }) await Sql(c, TablesCentre);
        await Sql(v2Edi.Connexion, """
            CREATE TABLE dbo.FLUX_ENTRANT (FLUENT_ID_FLUENT int IDENTITY(1, 1) NOT NULL PRIMARY KEY, FLUENT_CODE_EDI varchar(20) NOT NULL, FLUENT_CODE_GREFFE char(4) NOT NULL,
                FLUENT_ETAT int NOT NULL, FLUENT_FLUX varbinary(max) NULL, FLUENT_FLUX_TYPE varchar(3) NULL, FLUENT_RIG_ID int NULL, FLUENT_REFERENCE varchar(1024) NULL,
                FLUENT_DATE_CREATION datetime NOT NULL, FLUENT_DATE_RIG datetime NULL, FLUENT_ERREUR varchar(max) NULL);
            CREATE TABLE dbo.Piece (Flux int PRIMARY KEY, Nom varchar(128), Pdf varbinary(max));
            """);
        await Sql(v2G.Connexion, "CREATE TABLE dbo.ArchiveAr (Flux int, Enveloppe int, Numero varchar(13), Nom varchar(128), DatePiece datetime, Pdf varbinary(max));");
        // Les identifiants d'abord, de proche en proche : un seul grand filtre ferait relire les tables entieres de RIG_DEV.
        async Task<string> Cles(string sql) => string.Join(",", (await Brutes(rig, sql)).Select(l => l[0]).Where(v => v is not null).Select(v => v is int ? $"{v}" : $"'{v}'").Distinct().DefaultIfEmpty("NULL"));
        string editions = $"DMNED_NUM_LRAR IN ({nums})";
        Task<string> De(string source) => Cles($"SELECT TRY_CONVERT(int, DMNED_VALEUR_ID_SOURCE) FROM DEMANDE_EDITION WHERE {editions} AND DMNED_CODE_ENTITE_SOURCE = '{source}'");
        var idPieces = await De("VIDIGED_INDEX");
        var pieces = $"VGIDX_ID_VGIDX IN ({idPieces})";
        var numEvenements = await Cles($"SELECT DMNED_VALEUR_ID_SOURCE FROM DEMANDE_EDITION WHERE {editions} AND DMNED_CODE_ENTITE_SOURCE = 'EVT_PROC'");
        var idEvenements = await Cles($"SELECT EVNPR_ID_EVNPR FROM EVENEMENT_PROCEDURE WHERE EVNPR_NUMERO_SOURCE IN ({numEvenements}) UNION SELECT VGIDX_ID_EVNPR FROM VIDIGED_INDEX WHERE {pieces}");
        var decisions = $"DCJDC_ID_DCJDC IN ({await Cles($"SELECT VGIDX_ID_DCJDC FROM VIDIGED_INDEX WHERE {pieces}")})";
        var idInstances = await Cles($"""
            SELECT EVNPR_ID_INSTN FROM EVENEMENT_PROCEDURE WHERE EVNPR_ID_EVNPR IN ({idEvenements}) UNION SELECT VGIDX_ID_ENTITE FROM VIDIGED_INDEX WHERE {pieces} AND VGIDX_TYPE_ENTITE = 'INSTANCE'
            UNION SELECT DCJDC_ID_INSTN FROM DECISION_JUDICIAIRE WHERE {decisions} UNION SELECT INSTN_ID_INSTN FROM INSTANCE WHERE INSTN_ID_INSTN IN ({await De("INSTANCE")})
            UNION SELECT INSTN_ID_INSTN FROM INSTANCE WHERE INSTN_NUMERO_SOURCE IN ({await Cles($"SELECT DMNED_VALEUR_ID_SOURCE FROM DEMANDE_EDITION WHERE {editions} AND DMNED_CODE_ENTITE_SOURCE = 'INSTANCE'")})
            """);
        var demandes = $"DMND_ID_DMND IN ({await Cles($"SELECT DMNED_ID_DMND FROM DEMANDE_EDITION WHERE {editions}")})";
        var idActions = await Cles($"SELECT DMND_ID_ACTRC FROM DEMANDE WHERE {demandes}");
        var idRelances = await Cles($"SELECT RLCRC_ID_RLCRC FROM RELANCE_RCS WHERE RLCRC_ID_INSTN IN ({idInstances}) UNION SELECT RLCRC_ID_RLCRC FROM RELANCE_RCS JOIN DILIGENCE_RCS ON DLGRC_ID_DLGRC = RLCRC_ID_DLGRC WHERE DLGRC_ID_ACTRC IN ({idActions})");
        var idDivergences = await De("DIVERGENCE");
        var idDossiers = await Cles($"SELECT ACTRC_ID_DSRCS FROM ACTION_RCS WHERE ACTRC_ID_ACTRC IN ({idActions}) UNION SELECT DIVER_ID_DSRCS FROM DIVERGENCE WHERE DIVER_ID_DIVER IN ({idDivergences}) UNION SELECT DMND_ID_DSRCS FROM DEMANDE WHERE {demandes}");
        var idDiligences = await Cles($"SELECT RLCRC_ID_DLGRC FROM RELANCE_RCS WHERE RLCRC_ID_RLCRC IN ({idRelances})");
        var idLignes = await Cles("SELECT TOP (20) LGEDT_ID_LGEDT FROM LIGNE_EDITION WHERE LGEDT_PLIEUSE_DATE_AFFRANCHISSEMENT IS NOT NULL ORDER BY HASHBYTES('MD5', CONVERT(varchar(12), LGEDT_ID_LGEDT))");
        foreach (var (table, filtre) in new[]
        {
            ("LRAR_INFOS", $"LRARI_NUM_LRAR IN ({nums})"), ("LRAR_DEMAT", "1 = 0"), ("DEMANDE_EDITION", editions), ("DEMANDE", demandes), ("VIDIGED_INDEX", pieces), ("EVENEMENT_PROCEDURE", $"EVNPR_ID_EVNPR IN ({idEvenements})"),
            ("DECISION_JUDICIAIRE", decisions), ("INSTANCE", $"INSTN_ID_INSTN IN ({idInstances})"), ("RELANCE_RCS", $"RLCRC_ID_RLCRC IN ({idRelances})"), ("DILIGENCE_RCS", $"DLGRC_ID_DLGRC IN ({idDiligences})"),
            ("ACTION_RCS", $"ACTRC_ID_ACTRC IN ({idActions})"), ("DOSSIER_RCS", $"DSSRC_ID_DSRCS IN ({idDossiers})"), ("DIVERGENCE", $"DIVER_ID_DIVER IN ({idDivergences})"),
            ("DIVERGENCE_PJ", $"DIVPJ_ID_DIVER IN ({idDivergences}) AND ISNULL(DIVPJ_TYPE_PJ, '') <> 'ARN_LRAR'"), ("NATURE_DILIGENCE_PARAM", "NADIP_CODE_PARAM LIKE 'RenvoiPliPerdu%'"),
            ("PROCEDURE_COLLECTIVE", "1 = 0"), ("MESURE", "1 = 0"), ("PREVENTION", "1 = 0"), ("GROUPE_IMPRESSION", "1 = 0"), ("ACTION_RCS_GED_ANNEXES", "1 = 0"), ("GED_RIG", "1 = 0"), ("VIDIGED_HISTO", "1 = 0"),
            ("LIGNE_EDITION", $"LGEDT_ID_LGEDT IN ({idLignes})"),
        })
        {
            try { await Bdf.CopierAsync(rig, v2G.Connexion, v3G.Connexion, table, filtre); }
            catch (SqlException e) { throw new InvalidOperationException($"copie de {table} : {e.Message}", e); }
        }

        // Les pieces deja la d'un signalement (sa synthese, ses justificatifs) sont dans doc.Piece en V3 (DOC-001) : l'accuse prend leur suite.
        await Sql(v3G.Connexion, """
            INSERT INTO doc.Piece (IdDivergence, Ordre, TypePiece, NomFichier, GuidDocument, NombrePages, Taille, EstDematerialisee, CreeLe)
            SELECT DIVPJ_ID_DIVER, DIVPJ_NUM_ORDRE, DIVPJ_TYPE_PJ, DIVPJ_NOM_FICHIER, DIVPJ_GUID, DIVPJ_NB_PAGE, DIVPJ_TAILLE, ISNULL(DIVPJ_IS_DEMAT, 0), DIVPJ_DATE_CREATION FROM v2.DIVERGENCE_PJ;
            """);

        // Ce que la production a ecrit pour ces lettres : le temoin.
        const string Effacer = "LRARI_DATE_RECEPTION = NULL, LRARI_TYPE_DATE = NULL, LRARI_SMARTDATA = NULL, LRARI_ID_PLI_CIP = NULL, LRARI_MODE_TRAITEMENT = NULL, LRARI_DATE_VALIDATION_RIG = NULL, LRARI_UTIL_MODIF = NULL, LRARI_NUM_LRAR_RENVOYE = NULL";
        var production = (await Brutes(rig, $"""
            SELECT LRARI_NUM_LRAR, LRARI_DATE_RECEPTION, LRARI_TYPE_DATE, LRARI_SMARTDATA, RTRIM(LRARI_ID_PLI_CIP), LRARI_MODE_TRAITEMENT FROM LRAR_INFOS WHERE LRARI_NUM_LRAR IN ({nums})
            """)).ToDictionary(l => (string)l[0]!);
        var statuts = (await Brutes(rig, $"""
            SELECT LRDMT_NUM_LRAR, LRDMT_CODE_STATUT, LRDMT_DATE_DEPOT, LRDMT_DATE_HEURE_CHANGEMENT_STATUT, LRDMT_SITE_CHANGEMENT_STATUT, LRDMT_DATE_HEURE_ENREGISTREMENT_AMITEL, LRDMT_DATE_HEURE_CREA_RIG
            FROM LRAR_DEMAT WHERE LRDMT_NUM_LRAR IN ({nums}) ORDER BY LRDMT_DATE_HEURE_ENREGISTREMENT_AMITEL, LRDMT_ID_LRDMT
            """)).Select((l, i) => (Id: i + 1, Numero: (string)l[0]!, Code: (string)l[1]!, Depot: (DateTime)l[2]!, Change: (DateTime)l[3]!, Site: (string)l[4]!, Enregistre: (DateTime)l[5]!, Integre: (DateTime)l[6]!)).ToList();
        // Le code -> le type de date : celui que porte la majorite des lettres datees de l'instant de ce statut (toutes les lettres de RIG_DEV).
        var types = (await Brutes(rig, """
            SELECT c, t FROM (SELECT d.LRDMT_CODE_STATUT c, i.LRARI_TYPE_DATE t, ROW_NUMBER() OVER (PARTITION BY d.LRDMT_CODE_STATUT ORDER BY COUNT(*) DESC) r
                FROM LRAR_INFOS i JOIN LRAR_DEMAT d ON d.LRDMT_NUM_LRAR = i.LRARI_NUM_LRAR AND d.LRDMT_DATE_HEURE_CHANGEMENT_STATUT = i.LRARI_DATE_RECEPTION
                WHERE i.LRARI_TYPE = 'CIPREMIUM_LRAR' AND i.LRARI_DATE_VALIDATION_RIG IS NULL AND i.LRARI_TYPE_DATE IS NOT NULL
                  AND d.LRDMT_CODE_STATUT NOT LIKE '%REMBOURSER' GROUP BY d.LRDMT_CODE_STATUT, i.LRARI_TYPE_DATE HAVING COUNT(*) > 1) x WHERE r = 1
            """)).ToDictionary(l => (string)l[0]!, l => (string)l[1]!);
        var parEnveloppe = lettres.ToDictionary(l => l.Numero);
        foreach (var cn in new[] { v2Commun.Connexion, v3Centre.Connexion })
        {
            foreach (var code in statuts.Select(s => s.Code).Distinct())
                await Sql(cn, "INSERT INTO dbo.SUIVI_ENVELOPPE_CODE_STATUT (SVECS_CODE_STATUT, SVECS_DESCRIPTION_STATUT, SVECS_TYPE_DATE_RIG) VALUES (@c, @c, @t);", ("@c", code), ("@t", types.GetValueOrDefault(code)));
            foreach (var l in lettres)
                await Sql(cn, """
                    INSERT INTO dbo.IMP_ENVELOPPE (IENV_ID_IMP_ENVELOPPE, IENV_CODEGREFFE, IENV_NUM_DEMANDE, IENV_DATAMATRIX_TIMBRE, IENV_TYPE_TIMBRE, IENV_CIP_ID_PLI, IENV_CIP_TYPE_ENVOI, IENV_DELETED)
                    VALUES (@id, @g, @d, @t, '3', @cip, '1', 0);
                    """, ("@id", l.Enveloppe), ("@g", Reel), ("@d", l.Demande), ("@t", production[l.Numero][3]), ("@cip", production[l.Numero][4]));
        }
        await Sql(v2Commun.Connexion, "INSERT INTO dbo.RIG_PARAMETRE (PARAM_NOM, PARAM_VALEUR_INT, PARAM_VALEUR_BOOL) VALUES (@a, 48, NULL), (@b, NULL, 0);", ("@a", Delai), ("@b", Ignorer));
        await Sql(v3G.Connexion, "DELETE commun.RIG_PARAMETRE WHERE PARAM_NOM IN (@a, @b, @c); INSERT INTO commun.RIG_PARAMETRE (PARAM_NOM, PARAM_VALEUR_INT, PARAM_VALEUR_BOOL) VALUES (@a, 48, NULL), (@b, NULL, 0);",
            ("@a", Delai), ("@b", Ignorer), ("@c", Conserves));
        await Sql(v3G.Connexion, $"UPDATE jeu.LettreSuivieV2 SET {Effacer};");
        await Sql(v2G.Connexion, $"UPDATE dbo.LRAR_INFOS SET {Effacer};");
        var sauvegarde = await Lignes(v3G.Connexion, "SELECT ISNULL(MAX(Id), 0) FROM doc.Piece");
        var dernierIndex = (await Lignes(v3G.Connexion, "SELECT ISNULL(MAX(VGIDX_ID_VGIDX), 0) FROM v2.VIDIGED_INDEX"))[0];

        await using var centre = await RetoursLrar.OuvrirPlieuseAsync(v3Centre.Connexion, default);
        await using var commune = new SqlConnection(v3Commune.Connexion);
        await using var greffe = new SqlConnection(v3G.Connexion);
        await commune.OpenAsync();
        await greffe.OpenAsync();
        async Task PoserStatut(string cn, (int Id, string Numero, string Code, DateTime Depot, DateTime Change, string Site, DateTime Enregistre, DateTime Integre) s) => await Sql(cn, """
            SET IDENTITY_INSERT dbo.SUIVI_ENVELOPPE ON;
            INSERT INTO dbo.SUIVI_ENVELOPPE (SVE_ID_SUIVI_ENVELOPPE, SVE_IENV_ID_IMP_ENVELOPPE, SVE_DATE_DEPOT, SVE_CODE_STATUT, SVE_DATE_HEURE_CHANGEMENT_STATUT, SVE_SITE_CHANGEMENT_STATUT,
                SVE_DATE_HEURE_ENREGISTREMENT_AMITEL, SVE_IS_NEW) VALUES (@id, @e, @d, @c, @le, @site, @en, 0);
            SET IDENTITY_INSERT dbo.SUIVI_ENVELOPPE OFF;
            """, ("@id", s.Id), ("@e", parEnveloppe[s.Numero].Enveloppe), ("@d", s.Depot), ("@c", s.Code), ("@le", s.Change), ("@site", s.Site), ("@en", s.Enregistre));
        string NomAccuse(LettreReelle l) => $"ARN_{production[l.Numero][4]}_00498468_00498468.pdf";
        async Task<int> PoserAccuse(LettreReelle l, DateTime le)
        {
            var remise = new DateTimeOffset(l.Accuse!.Value, TimeZoneInfo.FindSystemTimeZoneById("Romance Standard Time").GetUtcOffset(l.Accuse.Value));
            var json = $"{{\"ackReceipt\":[{{\"letter\":{{\"compInfo1\":\"E{l.Enveloppe:D10}\"}},\"newDeliveryDate\":\"{remise.ToString("yyyy-MM-dd'T'HH:mm:ss.fffzzz", CultureInfo.InvariantCulture)}\"}}]}}";
            await using var tx = (SqlTransaction)await commune.BeginTransactionAsync();
            var id = await FluxEntrants.InscrireFluxAsync(commune, tx, Preuve, Reel, "TXT", 1, Encoding.UTF8.GetBytes(json), l.Enveloppe,
                $"IdEnveloppe={l.Enveloppe};Greffe={Reel};Json=S{Path.ChangeExtension(NomAccuse(l), ".json")};TypeFichier=AvisReception", null, le, default);
            await FluxEntrants.AjouterPieceAsync(commune, tx, id, NomAccuse(l), "PDF", null, Pdf(l.Enveloppe, "AvisReception"), le, default);
            await tx.CommitAsync();
            return id;
        }

        // --- A. L'histoire rejouee.
        var arrivees = new List<(DateTime Le, Func<Task> Faire)>();
        foreach (var s in statuts) arrivees.Add((s.Enregistre, () => PoserStatut(v3Centre.Connexion, s)));
        foreach (var l in lettres.Where(l => l.Accuse is not null))
        {
            // Recu le soir de la remise au plus tot : 19 h, l'heure du fichier de La Poste ; jamais avant l'affranchissement.
            var le = l.Accuse!.Value.Date.AddHours(19) is var soir && soir > l.Accuse.Value ? soir : soir.AddDays(1);
            var dernier = statuts.Where(s => s.Numero == l.Numero).Select(s => s.Enregistre).DefaultIfEmpty(le).Max();
            if (le > dernier.AddDays(30)) le = dernier.AddDays(1);   // une remise a venir (« 2055 » dans un JSON de La Poste) arrive avec les autres
            arrivees.Add((le, async () => await PoserAccuse(l, le)));
        }
        arrivees.Sort((a, b) => a.Le.CompareTo(b.Le));
        var passages = new List<DateTime>();
        foreach (var le in statuts.SelectMany(s => new[] { s.Integre.AddMinutes(1), s.Change.AddHours(48.6) }).Concat(arrivees.Select(a => a.Le.AddMinutes(30))).Order())
            if (passages.Count == 0 || le > passages[^1].AddMinutes(20)) passages.Add(le.AddMinutes(15));
        passages.Add(passages[^1].AddDays(4));
        var depuis = statuts.Min(s => s.Enregistre).AddDays(-1);
        var prochaine = 0;
        var refus = new List<string>();
        foreach (var le in passages)
        {
            for (; prochaine < arrivees.Count && arrivees[prochaine].Le <= le; prochaine++) await arrivees[prochaine].Faire();
            var bilan = await RetoursLrar.PasserAsync(centre, commune, greffe, Reel, depuis, () => le, default);
            refus.AddRange(bilan.Erreurs);
        }
        await RemplirCentreAsync(v3Centre.Connexion, v2G.Connexion, lettres, nums);
        await RetoursLrar.SuivreAsync(centre, greffe, Reel, DateTime.Now, default);
        Exiger(refus.Count == 0 && prochaine == arrivees.Count, $"{passages.Count} passages de la V3 du {passages[0]:dd/MM/yyyy} au {passages[^1]:dd/MM/yyyy}, {statuts.Count} statuts et "
            + $"{lettres.Count(l => l.Accuse is not null)} accusés arrivés à leur heure, aucun refus{Liste(refus)}");
        static string T(object? v) => v switch { null => "NULL", DateTime d => d.ToString("yyyy-MM-dd HH:mm:ss.fff", CultureInfo.InvariantCulture), _ => Convert.ToString(v, CultureInfo.InvariantCulture)!.TrimEnd() };
        async Task<Dictionary<string, List<string>>> Par(string cn, string sql) => (await Brutes(cn, sql)).GroupBy(l => ((string)l[0]!).Trim()).ToDictionary(g => g.Key, g => g.Select(l => string.Join(" | ", l.Skip(1).Select(T))).Order(StringComparer.Ordinal).ToList());
        var v3Lettres = (await Brutes(v3G.Connexion, "SELECT LRARI_NUM_LRAR, LRARI_DATE_RECEPTION, LRARI_TYPE_DATE, LRARI_SMARTDATA, RTRIM(LRARI_ID_PLI_CIP), LRARI_MODE_TRAITEMENT FROM jeu.LettreSuivieV2")).ToDictionary(l => (string)l[0]!);
        const string Demat = "SELECT LRDMT_NUM_LRAR, LRDMT_CODE_STATUT, LRDMT_DATE_DEPOT, LRDMT_DATE_HEURE_CHANGEMENT_STATUT, LRDMT_SITE_CHANGEMENT_STATUT, LRDMT_DATE_HEURE_ENREGISTREMENT_AMITEL, LRDMT_ETAT_TRAITEMENT FROM {0}.LRAR_DEMAT";
        var (dematProd, dematV3) = (await Par(rig, string.Format(CultureInfo.InvariantCulture, Demat, "dbo") + $" WHERE LRDMT_NUM_LRAR IN ({nums})"), await Par(v3G.Connexion, LiensDuJeu.SurLesVues(string.Format(CultureInfo.InvariantCulture, Demat, "v2"))));
        const string Index = """
            SELECT VGIDX_NUM_LRAR, VGIDX_LIBELLE, VGIDX_EXTENSION, VGIDX_DATE_RECEPTION, VGIDX_NATURE_DOC, VGIDX_NOM_DEPOSANT, VGIDX_TYPE_DEPOSANT, VGIDX_TYPE_ENTITE, VGIDX_ID_ENTITE, VGIDX_ETAT, VGIDX_NB_PAGES,
                   VGIDX_ORIGINE, VGIDX_TYPE_GED, VGIDX_ID_EVNPR FROM {0}.VIDIGED_INDEX WHERE VGIDX_ORIGINE = 'EDI LA POSTE entrant' AND
            """;
        static Dictionary<string, List<string>> SansHeure(Dictionary<string, List<string>> d) => d.ToDictionary(p => p.Key, p => p.Value.Select(v => Instant.Replace(v, "{maintenant}")).ToList());
        var (indexProd, indexV3) = (SansHeure(await Par(rig, string.Format(CultureInfo.InvariantCulture, Index, "dbo") + $" VGIDX_NUM_LRAR IN ({nums})")),
                                    SansHeure(await Par(v3G.Connexion, string.Format(CultureInfo.InvariantCulture, Index, "v2") + " VGIDX_ID_VGIDX > " + dernierIndex)));
        var pjProd = await Par(rig, """
            SELECT SUBSTRING(DIVPJ_NOM_FICHIER, 5, 14), DIVPJ_ID_DIVER, DIVPJ_NUM_ORDRE, DIVPJ_NOM_FICHIER, DIVPJ_IS_DEMAT, DIVPJ_NB_PAGE, DIVPJ_TYPE_PJ, CASE WHEN DIVPJ_GUID IS NULL THEN 'sans' ELSE 'guid' END
            FROM dbo.DIVERGENCE_PJ WHERE DIVPJ_TYPE_PJ = 'ARN_LRAR'
            """);
        var pjV3 = await Par(v3G.Connexion, """
            SELECT SUBSTRING(NomFichier, 5, 14), IdDivergence, Ordre, NomFichier, EstDematerialisee, NombrePages, TypePiece, CASE WHEN GuidDocument IS NULL THEN 'sans' ELSE 'guid' END FROM doc.Piece WHERE TypePiece = 'ARN_LRAR'
            """);
        var ecarts = new Dictionary<string, List<string>>();
        void Ecart(string quoi, string detail) { if (!ecarts.TryGetValue(quoi, out var l)) ecarts[quoi] = l = []; l.Add(detail); }
        List<string> Val(Dictionary<string, List<string>> d, string? cle) => cle is not null && d.TryGetValue(cle, out var l) ? l : [];
        var justes = new HashSet<string>();
        // La production date d'avant le 24/03/2026 ; RIG v2 a change depuis, et la V3 suit le code d'aujourd'hui (partie B) :
        //   - 02/04/2026 (b15f67ba9) : l'accuse ne date plus la lettre quand un statut date vient apres lui ; avant, sa date l'emportait toujours ;
        //   - 23/03/2026 (fadf3e1ef) : un statut date n'est retenu qu'apres 48 h sans statut posterieur ; avant, il datait la lettre des son arrivee ;
        //   - un statut deja la (meme code, meme jour de depot) ne se double plus.
        List<string> regle = [], immediates = [], doublons = [];
        foreach (var l in lettres)
        {
            var avant = ecarts.Values.Sum(v => v.Count);
            var siens = statuts.Where(s => s.Numero == l.Numero).ToList();
            if (production[l.Numero][1] is DateTime datee && datee == l.Accuse && T(v3Lettres[l.Numero][1]) != T(datee)
                && siens.Any(s => types.ContainsKey(s.Code) && s.Change > datee && T(s.Change) == T(v3Lettres[l.Numero][1]) && types[s.Code] == v3Lettres[l.Numero][2] as string)) { regle.Add(l.Numero); continue; }
            if (production[l.Numero][1] is DateTime immediate && T(v3Lettres[l.Numero][1]) != T(immediate) && siens.Any(s => s.Change == immediate && s.Integre < new DateTime(2026, 3, 23)
                    && types.GetValueOrDefault(s.Code) == production[l.Numero][2] as string) && siens.Any(s => s.Change > immediate)) { immediates.Add(l.Numero); continue; }
            if (siens.Select(s => (s.Code, s.Depot)).Distinct().Count() is var uniques && uniques < siens.Count && Val(dematV3, l.Numero).Count == uniques) { doublons.Add(l.Numero); continue; }
            string[] champs = ["", "date de réception", "type", "timbre", "pli CIP", "mode"];
            for (var i = 1; i < champs.Length; i++)
                if (T(production[l.Numero][i]) != T(v3Lettres[l.Numero][i])) Ecart("lettre, " + champs[i], $"{l.Numero}{(l.Agent ? " (agent)" : "")} : production {T(production[l.Numero][i])}, V3 {T(v3Lettres[l.Numero][i])}");
            if (!Val(dematProd, l.Numero).SequenceEqual(Val(dematV3, l.Numero))) Ecart("statuts", $"{l.Numero} : production {Val(dematProd, l.Numero).Count}, V3 {Val(dematV3, l.Numero).Count}");
            if (!Val(indexProd, l.Numero).Take(1).SequenceEqual(Val(indexV3, l.Numero))) Ecart("classement en GED", $"{l.Numero} : production {Val(indexProd, l.Numero).Count} ligne(s), V3 {Val(indexV3, l.Numero).Count}");
            var cip = production[l.Numero][4] as string;
            if (!Val(pjProd, cip).SequenceEqual(Val(pjV3, cip))) Ecart("classement en divergence", $"{l.Numero} : production {Val(pjProd, cip).Count}, V3 {Val(pjV3, cip).Count}");
            if (ecarts.Values.Sum(v => v.Count) == avant) justes.Add(l.Numero);
        }
        foreach (var (quoi, liste) in ecarts) { Console.WriteLine($"      écart « {quoi} » : {liste.Count}"); foreach (var e in liste.Take(8)) Console.WriteLine("        " + e); }
        Exiger(justes.Count + regle.Count + immediates.Count + doublons.Count == lettres.Count && justes.Count >= lettres.Count * 7 / 10, $"histoire rejouée : sur {lettres.Count} lettres, {regle.Count} datées autrement par la règle que RIG v2 a changée "
            + $"le 02/04/2026, {immediates.Count} par celle du 23/03/2026 (un statut datait la lettre sans attendre les suivants), {doublons.Count} avec un statut doublé que RIG v2 n'écrit plus, {lettres.Count - justes.Count - regle.Count - immediates.Count - doublons.Count} inexpliquée(s), {justes.Count} identiques à ce que RIG v2 a écrit en production (date et type de réception, timbre, pli, mode, "
            + $"{dematProd.Values.Sum(v => v.Count)} statuts, {indexProd.Values.Count} classements en GED, libellé et affaire compris, {lettres.Count(l => l.Voie == "divergence")} en divergence)");
        var doubles = await Lignes(v3G.Connexion, "SELECT Numero, Nature, COUNT(*) FROM edi.PieceLrar GROUP BY Numero, Nature HAVING COUNT(*) > 1");
        var avantRelance = (await Lignes(v3G.Connexion, "SELECT (SELECT COUNT(*) FROM jeu.StatutRecommandeV2), (SELECT COUNT(*) FROM v2.VIDIGED_INDEX), (SELECT COUNT(*) FROM doc.Piece), (SELECT COUNT(*) FROM edi.PieceLrar), (SELECT COUNT(*) FROM v2.GED_RIG)"))[0];
        await Sql(v3Commune.Connexion, "UPDATE edi.FluxEntrant SET Etat = 1, IntegreLe = NULL WHERE Etat = 2");
        await RetoursLrar.PasserAsync(centre, commune, greffe, Reel, depuis, () => passages[^1].AddHours(1), default);
        var apresRelance = (await Lignes(v3G.Connexion, "SELECT (SELECT COUNT(*) FROM jeu.StatutRecommandeV2), (SELECT COUNT(*) FROM v2.VIDIGED_INDEX), (SELECT COUNT(*) FROM doc.Piece), (SELECT COUNT(*) FROM edi.PieceLrar), (SELECT COUNT(*) FROM v2.GED_RIG)"))[0];
        Exiger(doubles.Count == 0 && avantRelance == apresRelance, $"tous les flux rejoués une seconde fois : aucun doublon ({avantRelance})");

        // --- B. Le code de RIG v2, tout arrive.
        await Sql(v3G.Connexion, $"UPDATE jeu.LettreSuivieV2 SET {Effacer}; DELETE jeu.StatutRecommandeV2; DELETE edi.PieceLrar; DELETE edi.DemandeLrar; DELETE v2.VIDIGED_INDEX WHERE VGIDX_ID_VGIDX > {dernierIndex}; DELETE doc.Piece WHERE Id > {sauvegarde[0]}; DBCC CHECKIDENT ('edi.StatutRecommande', RESEED, 0) WITH NO_INFOMSGS;");
        await Sql(v3Commune.Connexion, "DELETE edi.PieceJointeEntrant; DELETE edi.FluxEntrant;");
        foreach (var s in statuts) await PoserStatut(v2Commun.Connexion, s);
        foreach (var l in lettres.Where(l => l.Accuse is not null))
        {
            // La V2 pose la remise du JSON sur l'enveloppe a la reception du ZIP.
            foreach (var cn in new[] { v2Commun.Connexion, v3Centre.Connexion }) await Sql(cn, "UPDATE dbo.IMP_ENVELOPPE SET IENV_DATE_DISTRIBUTION = @d WHERE IENV_ID_IMP_ENVELOPPE = @id", ("@d", l.Accuse), ("@id", l.Enveloppe));
            await PoserAccuse(l, DateTime.Now);
        }
        await RetoursLrar.ExtraireAsync(centre, commune, greffe, Reel, depuis, DateTime.Now, default);
        await Sql(v3Commune.Connexion, "UPDATE edi.FluxEntrant SET CreeLe = DATEADD(SECOND, Id, '20260101');");
        var nomCommune = new SqlConnectionStringBuilder(v3Commune.Connexion).InitialCatalog;
        await Sql(v2Edi.Connexion, $"""
            SET IDENTITY_INSERT dbo.FLUX_ENTRANT ON;
            INSERT INTO dbo.FLUX_ENTRANT (FLUENT_ID_FLUENT, FLUENT_CODE_EDI, FLUENT_CODE_GREFFE, FLUENT_ETAT, FLUENT_FLUX_TYPE, FLUENT_RIG_ID, FLUENT_REFERENCE, FLUENT_DATE_CREATION, FLUENT_ERREUR, FLUENT_FLUX)
            SELECT Id, CodeEdi, CodeGreffe, Etat, Type, RigId, Reference, CreeLe, Erreur, Flux FROM [{nomCommune}].edi.FluxEntrant;
            SET IDENTITY_INSERT dbo.FLUX_ENTRANT OFF;
            INSERT INTO dbo.Piece SELECT IdFlux, Nom, Contenu FROM [{nomCommune}].edi.PieceJointeEntrant;
            """);
        string[] arguments = ["--commun", PourV2(v2Commun.Connexion), "--edi", PourV2(v2Edi.Connexion), "--greffe", $"{Reel}={PourV2(v2G.Connexion)}", "--actifs", Reel];
        var (codeV2, dit) = await Lancer(Path.Combine(sortie, "OracleLrar.exe"), arguments);
        var bilanB = await RetoursLrar.IntegrerAsync(centre, commune, greffe, Reel, () => DateTime.Now, default);
        async Task<List<string>> Photo(string cn, string schema) =>
        [
            .. await Lignes(cn, $"SELECT * FROM {LiensDuJeu.CibleDe(schema + ".LRAR_INFOS")} ORDER BY LRARI_NUM_LRAR"),
            .. await Lignes(cn, $"""
                SELECT LRDMT_ID_LRDMT, LRDMT_DATE_DEPOT, LRDMT_CODE_STATUT, LRDMT_DATE_HEURE_CHANGEMENT_STATUT, LRDMT_SITE_CHANGEMENT_STATUT, LRDMT_DATE_HEURE_ENREGISTREMENT_AMITEL, LRDMT_ETAT_TRAITEMENT,
                       LRDMT_DATE_TRAITEMENT, LRDMT_LIBELLE_ERREUR, LRDMT_NUM_LRAR FROM {LiensDuJeu.CibleDe(schema + ".LRAR_DEMAT")} ORDER BY LRDMT_ID_LRDMT
                """),
        ];
        var (photoV2, photoV3) = (await Photo(v2G.Connexion, "dbo"), await Photo(v3G.Connexion, "v2"));
        var fluxV2 = await Lignes(v2Edi.Connexion, "SELECT FLUENT_ID_FLUENT, FLUENT_ETAT, FLUENT_REFERENCE FROM dbo.FLUX_ENTRANT ORDER BY 1");
        var fluxV3 = await Lignes(v3Commune.Connexion, "SELECT Id, Etat, Reference FROM edi.FluxEntrant ORDER BY 1");
        var ecartsB = Ecarts(photoV2, photoV3).Concat(Ecarts(fluxV2, fluxV3)).ToList();
        Exiger(codeV2 == 0 && ecartsB.Count == 0 && photoV2.Count == lettres.Count + statuts.Count - (statuts.Count - photoV3.Count + lettres.Count), $"code de RIG v2 {RigV3.Bancs.SourcesV2.VersionDuDossier} compilé, mêmes {lettres.Count} lettres : "
            + $"{photoV2.Count} lignes de LRAR_INFOS et LRAR_DEMAT, toutes colonnes, et {fluxV2.Count} flux, {ecartsB.Count} écart ; V3 {bilanB.Integres} intégrés, {bilanB.EnAttente} en attente, {bilanB.EnErreur} refus{Liste(ecartsB)}{(codeV2 == 0 ? "" : Dernieres(dit))}");
        var archives = await Lignes(v2G.Connexion, "SELECT Numero, Nom, DatePiece, CHECKSUM(Pdf) FROM dbo.ArchiveAr ORDER BY Numero");
        var classes = await Lignes(v3G.Connexion, "SELECT Numero, Nom, DatePiece, CHECKSUM(Contenu) FROM edi.PieceLrar WHERE Nature = 'AvisReception' ORDER BY Numero");
        Exiger(archives.Count == lettres.Count(l => l.Accuse is not null) && archives.Select(a => a[..^4]).SequenceEqual(classes.Select(a => a[..^4])), $"{archives.Count} accusés acceptés et datés par les deux codes, mêmes fichiers{Liste(Ecarts(archives, classes))}");

        await SuiviReelAsync(rig, edi, v2Commun.Connexion, v2G.Connexion, v3Centre.Connexion, v3G.Connexion, centre, greffe, lettres, nums, Path.Combine(sortie, "OracleLrar.exe"), arguments, Exiger);
        await FichiersReelsAsync(edi, v3Centre.Connexion, v3Commune.Connexion, centre, commune, greffe, complet, Exiger);
    }

    private const string Dates = "DMNED_PLIEUSE_DATE_IMPRESSION, DMNED_PLIEUSE_DATE_AFFRANCHISSEMENT, DMNED_PLIEUSE_DATE_REMISE";
    private const string DatesLigne = "LGEDT_PLIEUSE_DATE_IMPRESSION, LGEDT_PLIEUSE_DATE_AFFRANCHISSEMENT, LGEDT_PLIEUSE_DATE_REMISE, LGEDT_PLIEUSE_PRIX_AFFRANCHISSEMENT, LGEDT_PLIEUSE_POIDS, LGEDT_PLIEUSE_NB_FEUILLE";

    /// <summary>Les plis et leurs editions au centre <paramref name="cn"/>, aux dates que portent les vraies editions (<paramref name="source"/>).</summary>
    private static async Task RemplirCentreAsync(string cn, string source, List<LettreReelle> lettres, string nums)
    {
        var valeurs = await Brutes(source, $"SELECT DMNED_ID_DMNED, DMNED_NUM_LRAR, {Dates} FROM dbo.DEMANDE_EDITION WHERE DMNED_NUM_LRAR IN ({nums}) ORDER BY 1");
        var lot1 = await Brutes(source, $"SELECT LGEDT_ID_LGEDT, {DatesLigne} FROM dbo.LIGNE_EDITION ORDER BY 1");
        await Sql(cn, "DELETE dbo.IMP_FICHIER; DELETE dbo.IMP_ENVELOPPE WHERE IENV_ID_IMP_ENVELOPPE > 90000000;");
        foreach (var l in lettres)
        {
            var siennes = valeurs.Where(v => (string)v[1]! == l.Numero).ToList();
            await Sql(cn, """
                UPDATE dbo.IMP_ENVELOPPE SET IENV_DATE_CREATION = SYSDATETIME(), IENV_DATE_IMPRESSION = @i, IENV_DATE_AFFRANCHISSEMENT = @a, IENV_DATE_DISTRIBUTION = @r, IENV_NB_FEUILLE = 2,
                    IENV_CIP_DATE_HEURE_RETOUR_ANNONCE_DEPOT = @i, IENV_ETAT = 'M' WHERE IENV_ID_IMP_ENVELOPPE = @id;
                """, ("@id", l.Enveloppe), ("@i", siennes.FirstOrDefault()?[2]), ("@a", siennes.FirstOrDefault()?[3]), ("@r", siennes.FirstOrDefault()?[4]));
            for (var i = 0; i < siennes.Count; i++)
                await Sql(cn, "INSERT INTO dbo.IMP_FICHIER (IFIC_ID_IMP_ENVELOPPE, IFIC_CODE_GREFFE, IFIC_FICHIER_TYPE_FICHIER_RIG, IFIC_FICHIER_ID, IFIC_NUM_ORDRE) VALUES (@e, @g, 'DemandeEdition', @id, @n);",
                    ("@e", l.Enveloppe), ("@g", Reel), ("@id", siennes[i][0]), ("@n", i + 1));
        }
        // Une edition du lot 1 par enveloppe, en lettre simple.
        var enveloppe = 90000000;
        foreach (var v in lot1)
            await Sql(cn, """
                INSERT INTO dbo.IMP_ENVELOPPE (IENV_ID_IMP_ENVELOPPE, IENV_CODEGREFFE, IENV_TYPE_TIMBRE, IENV_CIP_TYPE_ENVOI, IENV_DELETED, IENV_ETAT, IENV_DATE_CREATION, IENV_DATE_IMPRESSION, IENV_DATE_AFFRANCHISSEMENT,
                    IENV_DATE_DISTRIBUTION, IENV_PRIX_AFFRANCHISSEMENT, IENV_POIDS, IENV_NB_FEUILLE) VALUES (@e, @g, '0', '0', 0, 'M', SYSDATETIME(), @i, @a, @r, @p, @poids, ISNULL(@f, 1));
                INSERT INTO dbo.IMP_FICHIER (IFIC_ID_IMP_ENVELOPPE, IFIC_CODE_GREFFE, IFIC_FICHIER_TYPE_FICHIER_RIG, IFIC_FICHIER_ID, IFIC_NUM_ORDRE) VALUES (@e, @g, 'LigneEdition', @id, 1);
                """, ("@e", ++enveloppe), ("@g", Reel), ("@id", v[0]), ("@i", v[1]), ("@a", v[2]), ("@r", v[3]), ("@p", v[4]), ("@poids", v[5]), ("@f", v[6]));
    }

    // --- C. Le suivi du centre.
    private static async Task SuiviReelAsync(string rig, string edi, string v2Commun, string v2G, string v3Centre, string v3G, SqlConnection centre, SqlConnection greffe,
        List<LettreReelle> lettres, string nums, string exe, string[] arguments, Action<bool, string> exiger)
    {
        Task<List<string>> Editions(string cn, string schema) => Lignes(cn, $"SELECT DMNED_ID_DMNED, {Dates} FROM {LiensDuJeu.CibleDe(schema + ".DEMANDE_EDITION")} WHERE DMNED_NUM_LRAR IN ({nums}) ORDER BY 1");
        Task<List<string>> LignesLot1(string cn, string schema) => Lignes(cn, $"SELECT LGEDT_ID_LGEDT, {DatesLigne} FROM {LiensDuJeu.CibleDe(schema + ".LIGNE_EDITION")} ORDER BY 1");
        var production = (await Editions(v2G, "dbo"), await LignesLot1(v2G, "dbo"));
        foreach (var cn in new[] { v2Commun, v3Centre }) await RemplirCentreAsync(cn, v2G, lettres, nums);
        foreach (var (cn, s) in new[] { (v2G, "dbo"), (v3G, "v2") })
            await Sql(cn, $"UPDATE {LiensDuJeu.CibleDe(s + ".DEMANDE_EDITION")} SET {Dates.Replace(",", " = NULL,")} = NULL; UPDATE {LiensDuJeu.CibleDe(s + ".LIGNE_EDITION")} SET {DatesLigne.Replace(",", " = NULL,")} = NULL; UPDATE {LiensDuJeu.CibleDe(s + ".LRAR_INFOS")} SET LRARI_SMARTDATA = NULL, LRARI_ID_PLI_CIP = NULL, LRARI_MODE_TRAITEMENT = NULL;");
        var requete = string.Format(CultureInfo.InvariantCulture, (string)(await Scalaire(edi, "SELECT EDISOR_SQL_DATARIG_EXTRAIRE FROM EDI_SORTANT WHERE EDISOR_CODE_EDI = 'PLIEUSE_SUIVI'"))!, "@g");
        var (code, dit) = await Lancer(exe, [.. arguments, "--suivi", requete]);
        var changees = await RetoursLrar.SuivreAsync(centre, greffe, Reel, DateTime.Now, default);
        var bis = await RetoursLrar.SuivreAsync(centre, greffe, Reel, DateTime.Now, default);
        const string Timbres = "SELECT LRARI_NUM_LRAR, LRARI_SMARTDATA, LRARI_ID_PLI_CIP, LRARI_MODE_TRAITEMENT FROM {0}.LRAR_INFOS ORDER BY 1";
        var ecartsCodes = Ecarts([.. await Editions(v2G, "dbo"), .. await LignesLot1(v2G, "dbo"), .. await Lignes(v2G, string.Format(CultureInfo.InvariantCulture, Timbres, "dbo"))],
                                 [.. await Editions(v3G, "v2"), .. await LignesLot1(v3G, "v2"), .. await Lignes(v3G, LiensDuJeu.SurLesVues(string.Format(CultureInfo.InvariantCulture, Timbres, "v2")))]);
        var ecartsProduction = Ecarts(production.Item1, await Editions(v3G, "v2"));
        exiger(code == 0 && production.Item1.Count >= lettres.Count && production.Item2.Count == 20 && ecartsCodes.Count == 0 && ecartsProduction.Count == 0 && changees >= lettres.Count && bis == 0,
            $"suivi du centre : {production.Item1.Count} éditions et {production.Item2.Count} lignes du lot 1 rendues à l'identique par la V3 et par ExtraireRigRig de RIG v2, {ecartsCodes.Count} écart ; dates des éditions égales à la "
            + $"production, {ecartsProduction.Count} écart ; {changees} changées, puis {bis} au second passage{Liste(ecartsCodes.Concat(ecartsProduction))}{(code == 0 ? "" : Dernieres(dit))}");
    }

    // --- D. Les vrais fichiers de La Poste.
    private static async Task FichiersReelsAsync(string edi, string v3Centre, string v3Commune, SqlConnection centre, SqlConnection commune, SqlConnection greffe, bool complet, Action<bool, string> exiger)
    {
        // « ARN » : sans espace, le parametre reel est « ARN;ADD_;... » ; les attestations « RR_ » presentes ces jours-la portent « BD » et « ADD ».
        await Sql(greffe.ConnectionString is var _ ? new SqlConnectionStringBuilder(v3Commune) { InitialCatalog = greffe.Database }.ConnectionString : "", "DELETE commun.RIG_PARAMETRE WHERE PARAM_NOM = @n; INSERT INTO commun.RIG_PARAMETRE (PARAM_NOM, PARAM_VALEUR_STRING) VALUES (@n, 'ARN;ADD_;BD_');", ("@n", RetoursLrar.ParametreAttestations));
        var fichiers = await Brutes(edi, $"""
            SELECT FICENT_ID_FICENT, FICENT_NOM_FICHIER FROM FICHIER_ENTRANT WHERE FICENT_CODE_EDI = 'POSTE_PREUVE_DEPOT' AND FICENT_ETAT = 2 AND FICENT_FICHIER IS NOT NULL
              AND FICENT_DATE_CREATION >= '20260216' AND (FICENT_FICHIER_LEN < 3000000{(complet ? " OR FICENT_NOM_FICHIER = 'ARN_00498468_00498468_1_1_20260217170003.ZIP'" : "")}) ORDER BY FICENT_ID_FICENT
            """);
        await Sql(v3Commune, "DELETE edi.PieceJointeEntrant; DELETE edi.FluxEntrant; DELETE edi.PieceJointeSortant; DELETE edi.FluxSortant;");
        int entrants = 0, sortants = 0, del3801 = 0;
        var ecarts = new List<string>();
        static string Empreinte(byte[] o) => Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(o))[..16];
        foreach (var f in fichiers)
        {
            var zip = (byte[])(await Scalaire(edi, "SELECT FICENT_FICHIER FROM FICHIER_ENTRANT WHERE FICENT_ID_FICENT = @f", ("@f", f[0])))!;
            string[] noms;
            using (var a = new ZipArchive(new MemoryStream(zip), ZipArchiveMode.Read)) noms = [.. a.Entries.Select(e => e.Name).Where(n => n.EndsWith(".pdf", StringComparison.OrdinalIgnoreCase))];
            // Ce que RIG v2 en a fait : un flux entrant par piece d'un greffe RIG, un flux sortant par piece d'un greffe GAGI (meme nom de fichier).
            var v2 = await Brutes(edi, """
                SELECT RTRIM(FLUENT_CODE_GREFFE), FLUENT_RIG_ID, FLUENT_REFERENCE, FLUENT_FLUX_TYPE, FLUENT_FLUX, PIJOEN_PIECE_NOM, PIJOEN_PIECE_TYPE, PIJOEN_REFERENCE, PIJOEN_PIECE_JOINTE
                FROM FLUX_ENTRANT JOIN PIECE_JOINTE_ENTRANT ON PIJOEN_ID_FLUENT = FLUENT_ID_FLUENT WHERE FLUENT_ID_FICENT = @f ORDER BY FLUENT_ID_FLUENT
                """, ("@f", f[0]));
            var gagi = noms.Length == v2.Count ? [] : await Brutes(edi, $"""
                SELECT RTRIM(FLUSOR_CODE_GREFFE), FLUSOR_RIG_ID, FLUSOR_REFERENCE, FLUSOR_FLUX_TYPE, FLUSOR_FLUX, PIJOSO_PIECE_NOM, PIJOSO_PIECE_TYPE, PIJOSO_PIECE_JOINTE
                FROM FLUX_SORTANT JOIN PIECE_JOINTE_SORTANT ON PIJOSO_ID_FLUSOR = FLUSOR_ID_FLUSOR WHERE FLUSOR_CODE_EDI = 'POSTE_PREUVE_DEPOT' AND FLUSOR_DATE_CREATION >= '20260215' AND PIJOSO_REFERENCE = @z
                ORDER BY FLUSOR_ID_FLUSOR
                """, ("@z", "Zip=" + f[1]));
            // Les enveloppes de ces pieces, au centre.
            foreach (var l in v2.Concat(gagi))
                await Sql(v3Centre, """
                    IF NOT EXISTS (SELECT 1 FROM dbo.IMP_ENVELOPPE WHERE IENV_ID_IMP_ENVELOPPE = @e)
                        INSERT INTO dbo.IMP_ENVELOPPE (IENV_ID_IMP_ENVELOPPE, IENV_CODEGREFFE, IENV_NUM_DEMANDE, IENV_TYPE_TIMBRE, IENV_DELETED) VALUES (@e, @g, @d, '3', 0);
                    """, ("@e", l[1]), ("@g", l[0]), ("@d", ((string)l[2]!).Split(' ')[^1] is var d && d.Length <= 20 ? d : null));
            var greffesGagi = gagi.Select(l => (string)l[0]!).ToHashSet();
            var bilan = await RetoursLrar.RecevoirZipAsync(centre, commune, greffe, (string)f[1]!, zip, null, g => !greffesGagi.Contains(g),
                async (tx, p, ct) => { if (!greffesGagi.Contains(p.Greffe)) return false; await PlieuseGagi.GarderPreuveAsync(centre, commune, tx, p, DateTime.Now, ct); return true; }, DateTime.Now, default);
            var v3 = await Brutes(v3Commune, """
                SELECT f.CodeGreffe, f.RigId, f.Reference, f.Type, f.Flux, p.Nom, p.Type, p.Reference, p.Contenu FROM edi.FluxEntrant f JOIN edi.PieceJointeEntrant p ON p.IdFlux = f.Id JOIN edi.FichierEntrant e ON e.Id = f.IdFichier
                WHERE e.Nom = @z ORDER BY f.Id
                """, ("@z", f[1]));
            var v3Gagi = gagi.Count == 0 ? [] : await Brutes(v3Commune, $"""
                SELECT f.CodeGreffe, f.RigId, f.Reference, f.Type, f.Flux, p.Nom, p.Type, p.Contenu FROM edi.FluxSortant f JOIN edi.PieceJointeSortant p ON p.IdFlux = f.Id
                WHERE f.CodeEdi = 'POSTE_PREUVE_DEPOT' AND p.Nom IN ({string.Join(",", noms.Select(n => $"'{n}'"))}) ORDER BY f.Id
                """);
            static List<string> Texte(List<object?[]> lignes) => [.. lignes.Select(l => string.Join(" | ", l.Select(c => c is byte[] o ? Empreinte(o) : Convert.ToString(c, CultureInfo.InvariantCulture)!.Trim()))).Order(StringComparer.Ordinal)];
            var ici = Ecarts(Texte(v2), Texte(v3)).Concat(Ecarts(Texte(gagi), Texte(v3Gagi))).ToList();
            ecarts.AddRange(ici.Select(e => $"{f[1]} : {e}"));
            if (v2.Count + gagi.Count == noms.Length && bilan.Erreurs.Count > 0) ecarts.Add($"{f[1]} : {bilan.Erreurs[0]}");
            (entrants, sortants, del3801) = (entrants + v2.Count, sortants + gagi.Count, del3801 + v2.Count(l => (string)l[0]! == Reel));
        }
        exiger(fichiers.Count >= 10 && ecarts.Count == 0 && del3801 >= (complet ? 20 : 1), $"{fichiers.Count} vrais fichiers de La Poste découpés : {entrants} pièces des greffes RIG (dont {del3801} du greffe {Reel}) et {sortants} des greffes GAGI, "
            + $"greffe, enveloppe, référence, JSON et PDF identiques à ceux que RIG v2 en a tirés, {ecarts.Count} écart{Liste(ecarts)}");
    }
}
