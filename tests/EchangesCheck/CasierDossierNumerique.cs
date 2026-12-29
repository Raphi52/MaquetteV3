using System.Globalization;
using System.Text;
using System.Xml;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Logging.Abstractions;
using RigV3.Bancs;
using RigV3.Serveur;
using RigV3.Serveur.Import;
using RigV3.Serveur.Numerotation.Compteur;
using RigV3.Serveur.Socle.Echanges;
using RigV3.Serveur.Socle.Editions;
using RigV3.Serveur.Socle.Greffes;
using RigV3.Serveur.Socle.Supervision;

// Section « ECHANGES JUDICIAIRES », LA REPONSE DU CASIER AU DOSSIER NUMERIQUE (Serveur\Socle\Echanges\CasierDossierNumerique.cs), nouveaute de RIG v2 2026.6.5, lot 40 du plan-9ec7f16d, 25/12/2026 :
// « EchangesCheck --judiciaire casier [n] » ; n : les retours tires au sort dans RIG_DEV (300 par defaut), 0 : TOUS ceux recus depuis 2025.
//   A. CONTRE LE CODE : les memes vrais retours (demandes, formalites, etats des demandes de RIG_DEV) passes a la V3 et a CasierJudiciaireEdiEntrant de RIG v2 2026.6.5 compile tel quel
//      (OracleV2\OracleCasier.proj) : la reception du fichier, l'etat de chaque casier, ce qui est classe et avec qui, les champs imprimes, l'annexe, la reference et la piece de chaque flux. Quelques depots
//      rates (Word), quelques formalites desinscrites et une reponse inconnue y sont meles ; un second passage les reprend.
//   B. CONTRE LA TRACE : les annexes que RIG v2 a vraiment classees dans RIG_RECETTE (18/09/2026) et RIG_DEV : memes casiers reunis, meme libelle, et pour un tirage, converti par Word et Aspose, meme nombre
//      de pages, meme texte que les donnees.
// Ce que RIG v2 imprime de ces donnees est compare ailleurs (EditionsCheck : ACSCJN_1_IMP, lot 24). Les vrais PDF classes sont dans VidiGED, hors d'atteinte : leur texte n'est pas compare.
internal static partial class BancJudiciaire
{
    private const string Casiers2025 = "CSRJD_RETOUR_CJN >= '20250101' AND CSRJD_ETAT_CJN IN ('2', '3', '8') AND CSRJD_ID_ACTRC IS NOT NULL";

    /// <summary>Le texte d'un document a convertir : une archive web, dont chaque fichier est en base 64.</summary>
    private static bool Porte(byte[] document, IEnumerable<string> casiers)
    {
        var page = Encoding.Latin1.GetString(document).Split("Content-Transfer-Encoding: base64", 2)[1].Split("\r\n\r\n", 3)[1];
        var texte = Encoding.Latin1.GetString(Convert.FromBase64String(page.Split("\r\n--")[0].Replace("\r\n", "", StringComparison.Ordinal)));
        return casiers.Any(i => texte.Contains($"{Greffe}-{i}-", StringComparison.Ordinal));
    }

    /// <summary>Un essai seul, sans Word : une page, qui echoue pour les casiers voulus.</summary>
    private static ConversionPdf SansWord(HashSet<int> rates) => (document, _) =>
        rates.Count > 0 && Porte(document, rates.Select(i => i.ToString(CultureInfo.InvariantCulture))) ? throw new InvalidDataException("Word du banc : refus") : Task.FromResult(ArchivageDepotsRecus.Garde("Bulletin du banc"));

    /// <summary>Les casiers <paramref name="filtre"/> de <paramref name="rig"/> et leurs formalites, dans la base V3 du banc ; tout y est « en cours », comme avant leur retour.</summary>
    private static async Task PoserCasiersAsync(Banc b, SqlConnection rig, string filtre)
    {
        var source = new Banc(rig, b.Commune, b.Greffe, b.ChaineCommune, b.ChaineGreffe, b.Dossier);
        await Lire(b.Greffe, "DELETE FROM rcs.DemandeCasier; DELETE FROM rcs.Identite WHERE TableV2 = 'CASIER_JUDICIAIRE'; DELETE FROM rcs.Mention; DELETE FROM rcs.Dossier; DELETE FROM rcs.Action; DELETE FROM rcs.InscriptionRegistre; DELETE FROM rcs.PassageCfe; DELETE FROM ref.Greffe; DELETE FROM ref.Pays;");
        await Lire(b.Commune, "DELETE p FROM edi.PieceJointeEntrant AS p JOIN edi.FluxEntrant AS f ON f.Id = p.IdFlux WHERE f.CodeEdi = 'CASIER_JUD'; DELETE FROM edi.FluxEntrant WHERE CodeEdi = 'CASIER_JUD'; DELETE FROM edi.FluxSortant WHERE CodeEdi = 'CASIER_JUD'; DELETE FROM edi.FichierEntrant WHERE CodeEdi = 'CASIER_JUD';");
        await PoserAsync(source, Casiers.Demande, filtre);
        // Une formalite, son passage, et l'action que ce passage designe (la premiere).
        await Lire(b.Greffe, "IF OBJECT_ID('dbo.LesActions') IS NOT NULL DROP TABLE dbo.LesActions; CREATE TABLE dbo.LesActions (i int)");
        const string actions = "SELECT ACTRC_ID_ACTRC FROM dbo.ACTION_RCS WHERE ACTRC_ID_ACTRC IN (SELECT CSRJD_ID_ACTRC FROM dbo.CASIER_JUDICIAIRE WHERE {0}) OR ACTRC_ID_PSSCF IN (SELECT x.ACTRC_ID_PSSCF FROM dbo.ACTION_RCS AS x JOIN dbo.CASIER_JUDICIAIRE ON CSRJD_ID_ACTRC = x.ACTRC_ID_ACTRC WHERE {0})";
        var ids = string.Join(",", (await Lire(rig, string.Format(CultureInfo.InvariantCulture, actions, filtre))).Select(l => l["ACTRC_ID_ACTRC"]));
        await Copier(source, $"SELECT ACTRC_ID_ACTRC Id, ACTRC_ID_DSRCS IdDossier, ACTRC_ID_INSRC IdInscriptionRegistre, ACTRC_ID_PSSCF IdPassageCfe, ACTRC_CODE_PROSS CodeProcessus, '1' EtatAction FROM dbo.ACTION_RCS WHERE ACTRC_ID_ACTRC IN ({ids})", "rcs.Action");
        await Copier(source, $"SELECT INSRC_ID_INSRC Id, INSRC_NUM_CHRONO NumeroChrono, INSRC_TYPE_INS_RCS TypeInscription, INSRC_DATE_FORMALITE DateFormalite FROM dbo.INSCRIPTION_RCS WHERE INSRC_ID_INSRC IN (SELECT ACTRC_ID_INSRC FROM dbo.ACTION_RCS WHERE ACTRC_ID_ACTRC IN ({ids}))", "rcs.InscriptionRegistre");
        await Copier(source, $"SELECT PSSGC_ID_PSSCF Id, PSSGC_CFE CentreFormalites, PSSGC_TYPE_LIASSE_CFE TypeLiasse, PSSGC_NUM_LIAISON NumeroLiaison, PSSGC_NUM_LIAISON_OLD AncienNumeroLiaison FROM dbo.PASSAGE_CFE WHERE PSSGC_ID_PSSCF IN (SELECT ACTRC_ID_PSSCF FROM dbo.ACTION_RCS WHERE ACTRC_ID_ACTRC IN ({ids}))", "rcs.PassageCfe");
        await Copier(source, $"SELECT DSSRC_ID_DSRCS Id, DSSRC_TYPE_RCS TypeRcs, DSSRC_NUM_GESTION NumeroGestion, CONVERT(date, '20000101') DateImmatriculation, 'X' MotifImmatriculation, GETDATE() ModifieLe, '1' EtatDossier FROM dbo.DOSSIER_RCS WHERE DSSRC_ID_DSRCS IN (SELECT ACTRC_ID_DSRCS FROM dbo.ACTION_RCS WHERE ACTRC_ID_ACTRC IN ({ids}))", "rcs.Dossier");
        async Task Neuve(string table, string sql) { await Lire(b.Greffe, $"IF OBJECT_ID('v2.{table}') IS NOT NULL DROP TABLE v2.{table}"); await Copier(source, sql, "v2." + table); }
        await Lire(b.Greffe, "DELETE FROM jeu.DemandeV2");
        await Copier(source, $"SELECT * FROM dbo.DEMANDE WHERE DMND_ID_ACTRC IN ({ids})", "jeu.DemandeV2");
        await Neuve("PASSAGE_CFE_GED_ANNEXES", "SELECT TOP (0) * FROM dbo.PASSAGE_CFE_GED_ANNEXES");
        await Neuve("PARAM_EDITIONS", "SELECT * FROM dbo.PARAM_EDITIONS");
        await Neuve("ELEMENT_FUSION", "SELECT * FROM dbo.ELEMENT_FUSION");
        await Neuve("GED_RIG", "SELECT * FROM dbo.GED_RIG WHERE GDRG_NUM_DOCUMENT IN (SELECT ELMFS_NUM_DOCUMENT FROM dbo.ELEMENT_FUSION)");
        await Copier(source, "SELECT R_CODEGREFFE_VALEUR Code, R_CODEGREFFE_CODE_CJN CodeCasierJudiciaire FROM dbo.CODE_GREFFE", "ref.Greffe");
        await Copier(source, "SELECT R_PAYS_VALEUR Code, R_PAYS_CODE_PAYS_NUM CodeNumerique FROM dbo.PAYS", "ref.Pays");
        if ((await Lire(b.Greffe, "SELECT TOP (1) 1 x FROM edi.ModeleLotUn WHERE Code = 'ACSCJN_1_IMP'")).Count == 0) await ModelesLotUn.ReprendreAsync(b.Greffe, ModelesLotUn.DossierParDefaut(Greffe), ModelesLotUn.DossierParDefaut("Commun"), default);
        await Lire(b.Greffe, "UPDATE rcs.DemandeCasier SET NumeroTransmission = Etat");
    }

    /// <summary>Le fichier de reponses et celui de rejets du casier national, refaits des reponses que RIG v2 a gardees ; <paramref name="inconnue"/> : ce casier-la recoit « 7 ».</summary>
    private static async Task<(string Reponses, string Rejets, List<string> Envoyes)> FichiersAsync(Banc b, int inconnue)
    {
        var (reponses, rejets, envoyes) = (new List<string> { "1".PadRight(440) }, new List<string> { "1" + "0000-1".PadRight(12) + "02" + "00001" + "000000" }, new List<string>());
        var (idFlux, lignes) = (900000, await Lire(b.Greffe, "SELECT Id i, Etat e, CodesRejet c FROM rcs.DemandeCasier ORDER BY Id"));
        await Lire(b.Greffe, "UPDATE rcs.DemandeCasier SET Etat = '5', RecueLe = NULL, CodesRejet = NULL, LibelleRejet = NULL, RejeteeLe = NULL, GuidReponse = NULL");
        using var flux = new System.Data.DataTable();
        foreach (var (nom, type) in new[] { ("Id", typeof(int)), ("CodeEdi", typeof(string)), ("CodeGreffe", typeof(string)), ("Etat", typeof(int)), ("Flux", typeof(byte[])), ("Type", typeof(string)), ("RigId", typeof(int)), ("CreeLe", typeof(DateTime)) }) flux.Columns.Add(nom, type);
        foreach (var l in lignes)
        {
            var id = (int)l["i"]!;
            idFlux++;
            var f = (await CasierJudiciaireNational.ComposerAsync(b.Greffe, Greffe, id, idFlux, default))!;
            var octets = CasierJudiciaireNational.Ecrire(f);
            flux.Rows.Add(idFlux, CasierJudiciaireNational.CodeEdi, Greffe, 2, octets, "XML", id, DateTime.Now);
            envoyes.Add($"S\t{idFlux}\t{id}\t{Convert.ToBase64String(octets)}");
            if (l["e"] as string == "2") rejets.Add(CasierJudiciaireNational.Ligne(f, Greffe) + ((l["c"] as string)?.Trim() ?? "9900000000").PadRight(10, '0'));
            else reponses.Add(("2".PadRight(52) + $"{Greffe}-{id}-{idFlux}".PadRight(32)).PadRight(415) + (id == inconnue ? "7" : l["e"] as string == "3" ? "1" : "0") + new string(' ', 24));
        }
        using var copie = new SqlBulkCopy(b.Commune, SqlBulkCopyOptions.KeepIdentity, null) { DestinationTableName = "edi.FluxSortant", BulkCopyTimeout = 600 };
        foreach (System.Data.DataColumn c in flux.Columns) copie.ColumnMappings.Add(c.ColumnName, c.ColumnName);
        await copie.WriteToServerAsync(flux);
        static string Fichier(List<string> l) => string.Concat(l.Select(x => x + "\r\n"));
        return (Fichier(reponses), Fichier(rejets), envoyes);
    }

    private sealed record EtatCasier(string Etat, string Codes, string Libelle, string Retour, string? Guid);
    private sealed record EtatFlux(int Casier, string Etat, string Reference, string Erreur, string Pieces);
    private sealed record Vue(Dictionary<int, EtatCasier> Casiers, Dictionary<int, EtatFlux> Flux, List<(string Annexe, string? Guid)> Annexes);

    /// <summary>Une reference sans son identifiant de document, tire au hasard de chaque cote.</summary>
    private static string SansGuid(string? reference) => System.Text.RegularExpressions.Regex.Replace(reference ?? "", "GuidReponseB2=[^;]+", "GuidReponseB2=*");

    private static async Task<Vue> VueV3Async(Banc b)
    {
        static string T(object? v) => v is DateTime d ? d.ToString("s", CultureInfo.InvariantCulture) : Convert.ToString(v, CultureInfo.InvariantCulture)?.Trim() ?? "";
        var casiers = (await Lire(b.Greffe, "SELECT Id i, Etat e, CodesRejet c, LibelleRejet l, RecueLe r, RejeteeLe j, GuidReponse g FROM rcs.DemandeCasier")).ToDictionary(l => (int)l["i"]!, l => new EtatCasier(T(l["e"]), T(l["c"]), T(l["l"]), T(l["e"]) is "3" or "8" ? T(l["r"]) : "", (l["g"] as Guid?)?.ToString()));
        var pieces = (await Lire(b.Commune, "SELECT p.IdFlux f, p.Nom n, p.Reference r FROM edi.PieceJointeEntrant AS p JOIN edi.FluxEntrant AS f ON f.Id = p.IdFlux WHERE f.CodeEdi = 'CASIER_JUD' ORDER BY p.Id")).ToLookup(l => (int)l["f"]!, l => $"{l["n"]}/{l["r"]}");
        var flux = (await Lire(b.Commune, "SELECT Id i, RigId c, Etat e, Reference r, Erreur x FROM edi.FluxEntrant WHERE CodeEdi = 'CASIER_JUD'")).ToDictionary(l => (int)l["i"]!, l => new EtatFlux((int)l["c"]!, T(l["e"]), SansGuid(T(l["r"])), l["x"] is null ? "" : "erreur", string.Join("+", pieces[(int)l["i"]!])));
        var annexes = (await Lire(b.Greffe, "SELECT PSSDT_ID_PSSCF p, PSSDT_LIBELLE_PIECE l, PSSDT_VIDI_SOURCE s, PSSDT_VIDI_EXTENTION x, PSSDT_IS_DEMAT d, PSSDT_VIDI_GUID g FROM v2.PASSAGE_CFE_GED_ANNEXES")).Select(l => ($"{l["p"]}|{T(l["l"])}|{l["s"]}|{l["x"]}|{(l["d"] is true ? 1 : 0)}", (l["g"] as Guid?)?.ToString())).ToList();
        return new(casiers, flux, annexes);
    }

    private static Vue VueV2(IEnumerable<string> sortie, Vue v3)
    {
        var (casiers, flux, annexes) = (new Dictionary<int, EtatCasier>(), new Dictionary<int, EtatFlux>(), new List<(string, string?)>());
        foreach (var c in sortie.Select(l => l.Split('\t')))
            if (c[0] == "casier") casiers[int.Parse(c[1], CultureInfo.InvariantCulture)] = new(c[2], c[4], c[5], c[2] is "3" or "8" ? c[3] : "", c[6].Length == 0 ? null : c[6]);
            else if (c[0] == "annexe") annexes.Add(($"{c[1]}|{c[2]}|{c[5]}|{c[6]}|{c[7]}", c[3]));
            else if (c[0] == "flux") flux[int.Parse(c[1], CultureInfo.InvariantCulture)] = new(int.Parse(c[2], CultureInfo.InvariantCulture), c[3], SansGuid(c[4]), c[5].Length == 0 ? "" : "erreur", string.Join("+", c[6].Split("¤¤", StringSplitOptions.RemoveEmptyEntries).Select(p => string.Join("/", p.Split('/').Take(2)))));
        return new(casiers, flux, annexes);
    }

    /// <summary>Chaque annexe avec les casiers que son document porte.</summary>
    private static List<string> Groupes(Vue v) => [.. v.Annexes.Select(a => $"{a.Annexe} : {string.Join(",", v.Casiers.Where(c => c.Value.Guid is not null && string.Equals(c.Value.Guid, a.Guid, StringComparison.OrdinalIgnoreCase)).Select(c => c.Key).Order())}").Order(StringComparer.Ordinal)];

    /// <summary>L'entree du temoin : la base V3 telle qu'elle est, et les flux a integrer.</summary>
    private static async Task<List<string>> EntreeAsync(Banc b, IEnumerable<int> rates)
    {
        static string T(object? v) => Convert.ToString(v, CultureInfo.InvariantCulture)?.Replace('\t', ' ').Replace("\r", "", StringComparison.Ordinal).Replace('\n', ' ').Trim() ?? "";
        var lignes = new List<string>();
        lignes.AddRange((await Lire(b.Greffe, "SELECT * FROM rcs.DemandeCasierNommee")).Select(c => string.Join('\t', "C", c["Id"], T(c["Registre"]), T(c["Sexe"]), T(c["LieuNaissance"]), T(c["ArrondissementNaissance"]), T(c["DepartementNaissance"]), T(c["PaysNaissance"]), T(c["GuidReponse"]), T(c["IdAction"]))));
        lignes.AddRange((await Lire(b.Greffe, "SELECT a.Id i, CASE WHEN i.Id IS NULL THEN 0 ELSE 1 END n, a.IdPassageCfe p, a.IdDossier d, d.NumeroGestion g, a.CodeProcessus c FROM rcs.Action AS a LEFT JOIN rcs.InscriptionRegistre AS i ON i.Id = a.IdInscriptionRegistre LEFT JOIN rcs.Dossier AS d ON d.Id = a.IdDossier")).Select(a => string.Join('\t', "A", a["i"], a["n"], T(a["p"]), T(a["d"]), T(a["g"]), T(a["c"]))));
        lignes.AddRange((await Lire(b.Greffe, "SELECT p.Id i, p.TypeLiasse t, p.NumeroLiaison n, p.AncienNumeroLiaison o, (SELECT MIN(a.Id) FROM rcs.Action AS a WHERE a.IdPassageCfe = p.Id) a FROM rcs.PassageCfe AS p")).Select(p => string.Join('\t', "P", p["i"], T(p["t"]), T(p["n"]), T(p["o"]), T(p["a"]))));
        lignes.AddRange((await Lire(b.Greffe, "SELECT DMND_ID_DMND i, DMND_ID_ACTRC a, DMND_CODE_PROSS c, DMND_ETAT_DEMANDE e FROM jeu.DemandeV2 ORDER BY DMND_ID_DMND")).Select(d => string.Join('\t', "D", d["i"], d["a"], T(d["c"]), T(d["e"]))));
        lignes.AddRange((await Lire(b.Rig, "SELECT R_ETATDEMAND_VALEUR v, R_ETATDEMAND_LIBELLE_ECRAN l FROM dbo.ETAT_DEMANDE")).Select(e => $"E\t{T(e["v"])}\t{T(e["l"])}"));
        lignes.AddRange(rates.Select(i => $"X\t{i}"));
        return lignes;
    }

    private static async Task CasierDossierAsync(Banc b, string racine, int nombre, Action<bool, string> exigerBrut)
    {
        void Exiger(bool ok, string quoi) => exigerBrut(ok, "Réponses du casier au dossier numérique : " + quoi);
        if (!Directory.Exists(Sources2026)) { Exiger(false, $"les sources de RIG v2 2026.6.5 manquent ({Sources2026} ; RIGV2_SOURCES_2026)"); return; }
        await LiensDuJeu.SuspendreAsync(b.ChaineGreffe);
        var temoin = Path.Combine(racine, "tests", "EchangesCheck", "binverif", "oracle-casier") + Path.DirectorySeparatorChar;
        var (construit, dit) = await Lancer("dotnet", "build", Path.Combine(racine, "tests", "EchangesCheck", "OracleV2", "OracleCasier.proj"), "--nologo", "-v:q", $"-p:OutputPath={temoin}", $"-p:SourcesV2={Sources2026}");
        Exiger(construit == 0, "témoin : CasierJudiciaireEdiEntrant de RIG v2 2026.6.5 se compile tel quel (net48)" + (construit == 0 ? "" : " : " + string.Join(" | ", dit.Split('\n').Where(l => l.Contains("error")).Take(3))));
        if (construit != 0) return;
        var (entree, sortie) = (Path.Combine(b.Dossier, "casier.txt"), Path.Combine(b.Dossier, "casier-v2.txt"));
        async Task<string[]?> RigV2(List<string> lignes)
        {
            await File.WriteAllLinesAsync(entree, lignes);
            var (code, erreurs) = await Lancer(temoin + "OracleCasier.exe", entree, sortie);
            if (code == 0) return await File.ReadAllLinesAsync(sortie);
            Exiger(false, "témoin : " + erreurs.Split('\n')[0]);
            return null;
        }

        // ================================================================= A. Contre le code.
        // Des formalites tirees au sort, avec tous leurs dirigeants ; en plus, de celles qui ne sont pas inscrites, rares : 147 sur 12 795.
        var total = (int)(await Lire(b.Rig, $"SELECT COUNT(*) n FROM dbo.CASIER_JUDICIAIRE WHERE {Casiers2025}"))[0]["n"]!;
        const string auSort = "HASHBYTES('SHA2_256', CONVERT(varchar(12), CSRJD_ID_CSRJD))";
        await PoserCasiersAsync(b, b.Rig, nombre == 0 ? Casiers2025
            : $"{Casiers2025} AND CSRJD_ID_ACTRC IN (SELECT i FROM (SELECT TOP ({nombre}) CSRJD_ID_ACTRC i FROM dbo.CASIER_JUDICIAIRE WHERE {Casiers2025} ORDER BY {auSort}) x UNION ALL SELECT i FROM (SELECT TOP ({nombre / 5}) CSRJD_ID_ACTRC i FROM dbo.CASIER_JUDICIAIRE JOIN dbo.ACTION_RCS ON ACTRC_ID_ACTRC = CSRJD_ID_ACTRC WHERE {Casiers2025} AND ACTRC_ID_INSRC IS NULL ORDER BY {auSort}) y)");
        // Meles au tirage : dix formalites que l'on desinscrit, demande ouverte ; cinq sans passage ; dix documents que Word refuse ; une reponse inconnue.
        var choisis = (await Lire(b.Greffe, "SELECT c.Id i FROM rcs.DemandeCasier AS c JOIN rcs.Action AS a ON a.Id = c.IdAction WHERE a.IdInscriptionRegistre IS NOT NULL AND c.Etat IN ('3', '8') ORDER BY HASHBYTES('SHA2_256', CONVERT(varchar(12), c.Id))")).Select(l => (int)l["i"]!).ToList();
        var (desinscrits, sansPassage, rates, inconnue) = (choisis.Take(10).ToList(), choisis.Skip(10).Take(5).ToList(), choisis.Skip(15).Take(10).ToHashSet(), choisis[25]);
        await Lire(b.Greffe, $"UPDATE d SET Etat = 'I' FROM rcs.Demande AS d JOIN rcs.DemandeLiee AS l ON l.Id = d.Id JOIN rcs.DemandeCasier AS c ON c.IdAction = l.IdAction WHERE c.Id IN ({string.Join(",", desinscrits)}); UPDATE a SET IdInscriptionRegistre = NULL FROM rcs.Action AS a JOIN rcs.DemandeCasier AS c ON c.IdAction = a.Id WHERE c.Id IN ({string.Join(",", desinscrits)});"
                             + $"UPDATE a SET IdPassageCfe = NULL FROM rcs.Action AS a JOIN rcs.DemandeCasier AS c ON c.IdAction = a.Id WHERE c.Id IN ({string.Join(",", sansPassage)});");

        // --- A1. La reception du fichier.
        var (reponses, rejets, envoyes) = await FichiersAsync(b, inconnue);
        var refusReponses = await CasierJudiciaireNational.RecevoirAsync(b.Commune, "reponses", Encoding.UTF8.GetBytes(reponses), null, DateTime.Now, default);
        var refusRejets = await CasierJudiciaireNational.RecevoirAsync(b.Commune, "rejets", Encoding.UTF8.GetBytes(rejets), null, DateTime.Now, default);
        var recus = (await Lire(b.Commune, "SELECT Id i, RigId c, CreeLe d, Reference r, Flux x FROM edi.FluxEntrant WHERE CodeEdi = 'CASIER_JUD' ORDER BY CreeLe, Id")).ToList();
        var libelles = CasierJudiciaireNational.LibellesAnomalies.Select(l => $"L\t{l.Key}\t{l.Value}").ToList();
        var (justes, ecarts) = (0, new List<string>());
        foreach (var (contenu, fichierEnErreur) in new[] { (reponses, true), (rejets, false) })
        {
            var chemin = Path.Combine(b.Dossier, "retour.txt");
            await File.WriteAllTextAsync(chemin, contenu);
            if (await RigV2([.. libelles, .. envoyes, $"T\t{chemin}"]) is not { } lus) return;
            Exiger(lus.Any(l => l.StartsWith(fichierEnErreur ? "fichier\t7\t" : "fichier\t2\t", StringComparison.Ordinal)), $"témoin : le fichier est pris{(fichierEnErreur ? ", en erreur pour sa réponse inconnue" : "")}");
            foreach (var c in lus.Where(l => l.StartsWith("flux\t", StringComparison.Ordinal)).Select(l => l.Split('\t')))
            {
                var v3 = recus.Find(r => (int)r["c"]! == int.Parse(c[2], CultureInfo.InvariantCulture));
                if (v3 is not null && ((byte[])v3["x"]!).AsSpan().SequenceEqual(Convert.FromBase64String(c[7])) && v3["r"] as string == c[4]) justes++;
                else ecarts.Add($"{c[2]} : {(v3 is null ? "absent" : v3["r"] as string != c[4] ? "référence" : PremierEcart(Convert.FromBase64String(c[7]), (byte[])v3["x"]!))}");
            }
        }
        Exiger(justes == recus.Count && ecarts.Count == 0 && recus.Count > 25, $"{justes}/{recus.Count} retours reçus comme RIG v2 (sur {total} depuis 2025{(nombre == 0 ? ", tous" : ", tirés au sort")}) : le flux aux mêmes octets, sa référence{(ecarts.Count == 0 ? "" : " ; " + string.Join(" ; ", ecarts.Take(6)))}");
        Exiger(refusReponses.Refus?.Contains("valeur attendue : 0 ou 1", StringComparison.Ordinal) == true && refusRejets.Refus is null, "une réponse inconnue met le fichier en erreur sans perdre les autres lignes");

        // --- A2. L'integration, deux passages : le second reprend ce que Word a refuse et ce qui n'etait pas inscrit.
        for (var passage = 1; passage <= 2; passage++)
        {
            if (passage == 2) await Lire(b.Greffe, $"UPDATE a SET IdInscriptionRegistre = (SELECT MIN(Id) FROM rcs.InscriptionRegistre) FROM rcs.Action AS a JOIN rcs.DemandeCasier AS c ON c.IdAction = a.Id WHERE c.Id IN ({string.Join(",", desinscrits.Take(5))})");
            var aIntegrer = await FluxEntrants.AIntegrerAsync(b.Commune, CasierJudiciaireNational.CodeEdi, Greffe, default);
            var refuses = passage == 1 ? rates : [];
            var lignes = await EntreeAsync(b, refuses);
            lignes.AddRange(aIntegrer.Select(f => string.Join('\t', "F", f.Id, f.RigId, f.CreeLe.ToString("s", CultureInfo.InvariantCulture), f.Reference, Convert.ToBase64String(f.Flux!))));
            if (await RigV2(lignes) is not { } lus) return;
            var avant = (await VueV3Async(b)).Annexes.Select(a => a.Guid).ToHashSet();
            var bilan = await CasierJudiciaireNational.IntegrerAsync(b.Commune, b.Greffe, Greffe, () => DateTime.Now, _ => { }, default, SansWord([.. refuses]));
            var toutV3 = await VueV3Async(b);
            var v2 = VueV2(lus, toutV3);
            // Le second passage ne porte que ses flux.
            var v3 = new Vue(toutV3.Casiers.Where(c => v2.Casiers.ContainsKey(c.Key)).ToDictionary(), toutV3.Flux.Where(f => v2.Flux.ContainsKey(f.Key)).ToDictionary(), [.. toutV3.Annexes.Where(a => !avant.Contains(a.Guid))]);
            var casiersFaux = v2.Casiers.Where(c => v3.Casiers[c.Key] with { Guid = null } != c.Value with { Guid = null } || v3.Casiers[c.Key].Guid is null != c.Value.Guid is null).Select(c => $"{c.Key} {c.Value} et {v3.Casiers[c.Key]}").ToList();
            // Un flux qui attend garde en V3 la cause de son échec (28da1eb1), que RIG v2 ne note pas : elle est verifiee plus bas, pas comparee ici.
            var fluxFaux = v2.Flux.Where(f => (v3.Flux[f.Key].Etat == "1" ? v3.Flux[f.Key] with { Erreur = f.Value.Erreur } : v3.Flux[f.Key]) != f.Value).Select(f => $"{f.Key} {System.Text.RegularExpressions.Regex.Replace($"{f.Value} et {v3.Flux[f.Key]}", "Identite=[^;]*", "Identite=*")}").ToList();
            var (g2, g3) = (Groupes(v2), Groupes(v3));
            var annexesFausses = g2.Except(g3).Select(a => "RIG v2 " + a).Concat(g3.Except(g2).Select(a => "V3 " + a)).Select(a => System.Text.RegularExpressions.Regex.Replace(a, "casier [^|]*\\(", "casier * (")).ToList();
            var (seuls, groupes) = (g3.Count(a => a.Contains("|Retour casier ", StringComparison.Ordinal)), g3.Where(a => a.Contains("|Retours casiers|", StringComparison.Ordinal)).ToList());
            Exiger(v2.Casiers.Count == aIntegrer.Count && casiersFaux.Count == 0, $"passage {passage}, {v2.Casiers.Count - casiersFaux.Count}/{aIntegrer.Count} casiers dans l'état de RIG v2 : réponse, date de retour, motifs du rejet{(casiersFaux.Count == 0 ? "" : " ; " + string.Join(" ; ", casiersFaux.Take(3)))}");
            Exiger(annexesFausses.Count == 0 && g3.Count > 0, $"passage {passage}, {g3.Count - annexesFausses.Count}/{g2.Count} documents classés comme RIG v2, avec les mêmes casiers : {seuls} d'un agent commercial seul, {groupes.Count} d'une formalité dont {groupes.Count(g => g.Contains(',', StringComparison.Ordinal))} à plusieurs dirigeants{(annexesFausses.Count == 0 ? "" : " ; " + string.Join(" ; ", annexesFausses.Take(4)))}");
            Exiger(fluxFaux.Count == 0, $"passage {passage}, {v2.Flux.Count - fluxFaux.Count}/{v2.Flux.Count} flux finis comme RIG v2 : {string.Join(", ", v3.Flux.Values.GroupBy(f => f.Etat == "2" ? "intégrés" : f.Etat == "7" ? "en erreur" : f.Reference.Contains("DepotDiffere", StringComparison.Ordinal) ? "différés" : "à reprendre").Select(g => $"{g.Count()} {g.Key}"))}{(fluxFaux.Count == 0 ? "" : " ; " + string.Join(" ; ", fluxFaux.Take(3)))}");
            // Les champs imprimes : chaque section du document de RIG v2, refaite par la V3.
            var (sections, sectionsFausses) = (0, new List<string>());
            var champsV2 = lus.Where(l => l.StartsWith("document\t", StringComparison.Ordinal)).SelectMany(l => l.Split('\t')[7].Split('¤').Skip(1)).ToList();
            var parCasier = aIntegrer.ToDictionary(f => (int)f.RigId!, f => CasierJudiciaireNational.Lire(f.Flux!));
            foreach (var lot in champsV2.Chunk(500))
            {
                var ids = lot.Select(s => int.Parse(s.Split("Référence casier=")[1].Split('-')[1], CultureInfo.InvariantCulture)).ToList();
                var x = await FluxEditionsRcs.BulletinsCasierAsync(b.Greffe, Greffe, [.. ids.Select(i => (i, (IReadOnlyDictionary<string, string>)parCasier[i]))], default);
                foreach (var (attendu, operation) in lot.Zip(x.SelectNodes("//OPERATION")!.Cast<XmlElement>()))
                {
                    sections++;
                    var obtenu = string.Join("|", operation.ChildNodes.Cast<XmlElement>().Select(u => u.GetAttribute("LIBELLE") + "=" + u.GetAttribute("VALEUR").Trim()));
                    // « ( » et « ) » : deux constantes que la V3 laisse au modele.
                    var voulu = string.Join("|", attendu.Split('|').Where(c => c is not ("'('=(" or "')'=)")).Select(c => c.Split('=', 2) is var p ? $"{p[0]}={p[1].Trim()}" : c));
                    if (voulu != obtenu) sectionsFausses.Add(string.Join(", ", voulu.Split('|').Except(obtenu.Split('|')).Select(c => c.Split('=')[0])));
                }
            }
            Exiger(sections > 0 && sectionsFausses.Count == 0, $"passage {passage}, {sections - sectionsFausses.Count}/{sections} bulletins aux champs de RIG v2, « néant » ou « à communiquer juge »{(sectionsFausses.Count == 0 ? "" : " ; champs : " + string.Join(" ; ", sectionsFausses.Distinct().Take(5)))}");
            if (passage == 1) Exiger(rates.All(i => toutV3.Casiers[i].Guid is null && toutV3.Casiers[i].Etat is "3" or "8") && bilan.ADire.Count(d => d.Contains("nouvel essai", StringComparison.Ordinal)) > 0 && toutV3.Flux.Values.Where(f => rates.Contains(f.Casier)).All(f => f is { Etat: "1", Erreur.Length: > 0 }), "un dépôt raté : la réponse est enregistrée, rien n'est classé, le flux attend avec sa cause et le journal le dit");
            else Exiger(rates.All(i => toutV3.Casiers[i].Guid is not null) && toutV3.Flux.Values.Where(f => rates.Contains(f.Casier)).All(f => f.Erreur == "") && desinscrits.Take(5).All(i => toutV3.Casiers[i].Guid is not null) && desinscrits.Skip(5).All(i => toutV3.Casiers[i].Guid is null), "au passage suivant : le dépôt raté est refait, la formalité inscrite entre-temps est classée, l'autre attend encore");
        }
        // --- A3. Classe une seconde fois : la meme annexe, un nouveau document.
        var refait = (await Lire(b.Greffe, "SELECT TOP (1) c.Id i, c.GuidReponse g FROM rcs.DemandeCasier AS c WHERE c.GuidReponse IS NOT NULL ORDER BY c.Id"))[0];
        var nombreAnnexes = (await VueV3Async(b)).Annexes.Count;
        await Lire(b.Commune, "UPDATE edi.FluxEntrant SET Etat = 1 WHERE CodeEdi = 'CASIER_JUD' AND RigId = @i", ("@i", refait["i"]));
        await CasierJudiciaireNational.IntegrerAsync(b.Commune, b.Greffe, Greffe, () => DateTime.Now, _ => { }, default, SansWord([]));
        var apres = await VueV3Async(b);
        Exiger(apres.Annexes.Count == nombreAnnexes && apres.Annexes.All(a => a.Guid != refait["g"]?.ToString()) && apres.Casiers[(int)refait["i"]!].Guid is { } neuf && apres.Annexes.Any(a => a.Guid == neuf), "classée une seconde fois : la même annexe porte le nouveau document, aucune en double");

        // ================================================================= B. Contre ce que RIG v2 a vraiment classe.
        await using var recette = new SqlConnection(Serveur + "RIG_RECETTE");
        await recette.OpenAsync();
        foreach (var (nom, rig) in new[] { ("RIG_RECETTE", recette), ("RIG_DEV", b.Rig) })
        {
            var classes = await Lire(rig, "SELECT PSSDT_ID_PSSCF p, PSSDT_LIBELLE_PIECE l, PSSDT_VIDI_NB_PAGE n, PSSDT_VIDI_GUID g, CSRJD_ID_CSRJD i FROM dbo.PASSAGE_CFE_GED_ANNEXES JOIN dbo.CASIER_JUDICIAIRE ON CSRJD_GUID_REPONSE_B2 = PSSDT_VIDI_GUID WHERE PSSDT_VIDI_SOURCE = 'EdiCasierJudiciaire' ORDER BY PSSDT_ID_PSSDT, CSRJD_ID_CSRJD");
            await PoserCasiersAsync(b, rig, $"CSRJD_ID_CSRJD IN ({string.Join(",", classes.Select(c => c["i"]))})");
            (reponses, _, _) = await FichiersAsync(b, 0);
            await CasierJudiciaireNational.RecevoirAsync(b.Commune, "reponses-" + nom, Encoding.UTF8.GetBytes(reponses), null, DateTime.Now, default);
            var attendues = classes.GroupBy(c => (Guid)c["g"]!).Select(g => (Passage: (int)g.First()["p"]!, Libelle: (string)g.First()["l"]!, Pages: g.First()["n"] as int?, Casiers: string.Join(",", g.Select(c => c["i"])))).ToList();
            // Word et Aspose pour un tirage : dix secondes par document.
            var reels = attendues.OrderByDescending(a => a.Casiers.Count(c => c == ',')).Take(nombre == 0 ? 8 : 2).Concat(attendues.Where(a => a.Libelle.StartsWith("Retour casier", StringComparison.Ordinal)).Take(nombre == 0 ? 2 : 1)).Concat(attendues.OrderBy(a => Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(Encoding.ASCII.GetBytes(a.Casiers))))).Distinct().Take(nombre == 0 ? 20 : 4).SelectMany(a => a.Casiers.Split(',')).ToHashSet();
            var (sansWord, convertis) = (SansWord([]), 0);
            await CasierJudiciaireNational.IntegrerAsync(b.Commune, b.Greffe, Greffe, () => DateTime.Now, _ => { }, default, async (document, ct) =>
            {
                if (!Porte(document, reels)) return await sansWord(document, ct);
                convertis++;
                return await CasierDossierNumerique.EnPdfAsync(document, ct);
            });
            var vue = await VueV3Async(b);
            var pages = (await Lire(b.Greffe, "SELECT PSSDT_VIDI_GUID g, PSSDT_VIDI_NB_PAGE n, a.GDRG_FICHIER f, a.GDRG_NOM_FICHIER m FROM v2.PASSAGE_CFE_GED_ANNEXES JOIN v2.GED_RIG AS a ON a.GDRG_GUID_VIDIGED = PSSDT_VIDI_GUID")).ToDictionary(l => ((Guid)l["g"]!).ToString());
            var (bonnes, pagesBonnes, textes, fausses) = (0, 0, 0, new List<string>());
            foreach (var a in attendues)
            {
                var casiers = a.Casiers.Split(',').Select(i => int.Parse(i, CultureInfo.InvariantCulture)).ToList();
                var guids = casiers.Select(i => vue.Casiers[i].Guid).Distinct().ToList();
                if (guids is not [{ } guid] || vue.Casiers.Count(c => c.Value.Guid == guid) != casiers.Count) { fausses.Add($"{a.Casiers} : pas réunis de même"); continue; }
                var annexe = vue.Annexes.Find(x => x.Guid == guid).Annexe.Split('|');
                // Les essais de RIG v2 du 20/07/2026 portaient un autre libelle, abandonne depuis.
                var essai = a.Libelle == "CASIER JUDICIAIRE" || a.Libelle.EndsWith(']');
                if (annexe[0] != a.Passage.ToString(CultureInfo.InvariantCulture) || annexe[1] != a.Libelle && !essai) { fausses.Add($"{a.Casiers} : passage ou libellé"); continue; }
                bonnes++;
                if (!reels.Contains(a.Casiers.Split(',')[0])) continue;
                using var pdf = UglyToad.PdfPig.PdfDocument.Open(System.IO.Compression.ZipFile.Open(Deposer(pages[guid]), System.IO.Compression.ZipArchiveMode.Read) is var zip ? Octets(zip) : []);
                if (a.Pages is null || pdf.NumberOfPages == a.Pages && (int)pages[guid]["n"]! == a.Pages) pagesBonnes++; else fausses.Add($"{a.Casiers} : {pdf.NumberOfPages} page(s), {a.Pages} dans RIG v2");
                var texte = string.Concat(pdf.GetPages().Select(p => string.Concat(p.Letters.Select(l => l.Value)))).Replace(" ", "", StringComparison.Ordinal);
                if (casiers.TrueForAll(i => texte.Contains($"{Greffe}-{i}-", StringComparison.Ordinal))) textes++; else fausses.Add($"{a.Casiers} : référence absente du document");
            }
            var reelles = attendues.Count(a => reels.Contains(a.Casiers.Split(',')[0]));
            Exiger(attendues.Count >= 20 && bonnes == attendues.Count, $"{nom} : {bonnes}/{attendues.Count} annexes que RIG v2 a vraiment classées, refaites : mêmes casiers réunis ({classes.Count}), même formalité, même libellé{(fausses.Count == 0 ? "" : " ; " + string.Join(" ; ", fausses.Take(6)))}");
            Exiger(pagesBonnes == reelles && textes == reelles, $"{nom} : {pagesBonnes}/{reelles} documents tirés au sort passés par Word et Aspose ({convertis} conversions) : le nombre de pages de RIG v2, chaque casier dessus");
        }

        string Deposer(Dictionary<string, object?> ged) { var f = Path.Combine(b.Dossier, Guid.NewGuid().ToString("N") + ".zip"); File.WriteAllBytes(f, (byte[])ged["f"]!); return f; }
        static byte[] Octets(System.IO.Compression.ZipArchive zip) { using (zip) using (var s = zip.Entries[0].Open()) using (var m = new MemoryStream()) { s.CopyTo(m); return m.ToArray(); } }
    }
}
