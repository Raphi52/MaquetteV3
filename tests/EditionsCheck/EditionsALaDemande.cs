using System.Globalization;
using System.Net;
using System.Text;
using System.Text.RegularExpressions;
using Microsoft.Data.SqlClient;
using RigV3.Base;
using RigV3.Serveur.Import;
using RigV3.Serveur.Socle.Editions;

// LES EDITIONS A LA DEMANDE (lot 24 du plan-9ec7f16d, 23/12/2026 ; Serveur\Socle\Editions\FluxEditionsALaDemande.cs) : les registres du RCS, le certificat de parution au BODACC et sa
// lettre, les listes de retour du casier. RIG v2 ne garde AUCUN de ces documents dans sa base (LIGNE_EDITION : identifiants de GED vides sur les 3 700 lignes depuis 2025) : seuls restent ceux du
// partage d'edition (\\ged2\PartageEdition$\9995\Resultats\D<jour>\<demande>), avec le « .mot » (les donnees) a cote du « .doc ». Le controle prend ceux dont les formalites sont encore dans RIG_DEV :
//   1. une base jetable remplie depuis RIG_DEV (lecture seule) avec ce que le document lit, et rien d'autre ; le modele et le nom du greffe 9995, celui qui a imprime ces documents ;
//   2. le document de la V3, lu par Word, compare mot a mot a celui de RIG v2 ;
//   3. contre-epreuve : une formalite retiree se voit.
// « EditionsCheck --a-la-demande ».
internal static partial class Programme
{
    private const string PartageV2 = @"\\ged2\PartageEdition$\9995\Resultats";

    /// <summary>Un document de RIG v2 : son fichier (sans extension), son modele, les valeurs changees dans RIG_DEV depuis, et les mots que son modele a gagnes depuis (l'en-tete de la lettre d'envoi, header.ht2,
    /// retouche le 04/12/2024, dit le nom du greffe ; la lettre est de 2020). La valeur changee de l'agent commercial : la reference du casier finit par le numero du flux envoye, garde dans la base commune
    /// de RIG v2 et non dans RIG_DEV (CasierJudiciaireEdiSortant.cs:122, 271) ; la V3 n'envoie pas encore ces demandes.</summary>
    private sealed record ReferenceALaDemande(string Fichier, string Modele, int Evolutions = 0, string DuModele = "");

    private static readonly ReferenceALaDemande[] ReferencesALaDemande =
    [
        new(@"D20293\D2029300020\6510623_LCHRORC_3_IMP", "LCHRORC_3_IMP", 6), new(@"D20297\D2029700028\6511150_LCHRORC_3_IMP", "LCHRORC_3_IMP", 10), new(@"D21258\D2125800006\6518414_LCHRORC_3_IMP", "LCHRORC_3_IMP", 32),
        // Les registres certifies de 2022 a 2024 du partage viennent d'une autre base d'essai (numeros « G9995… ») : leurs formalites ne sont pas dans RIG_DEV.
        // Le seul registre chronologique non certifie du partage (6514231_LCHRORC_1_IMP, 01/02/2021) aussi : son F20/018304 est la 2020D00902 au 01/12/2020 ; celui de RIG_DEV, la 2018B01811 au 15/10/2020.
        // Ses lignes et son modele sont ceux du registre certifie, compare ci-dessus ; la demande REGR reste « partiel ».
        new(@"D21032\D2103200053\6514278_CORRINT_1_IMP", "CORRINT_1_IMP"), new(@"D21258\D2125800006\6518415_CORRINT_1_IMP", "CORRINT_1_IMP"), new(@"D21258\D2125800008\6518417_CORRINT_1_IMP", "CORRINT_1_IMP"),
        new(@"D21309\D2130900017\6519116_LRDADF_1_IMP", "LRDADF_1_IMP"),
        new(@"D20259\D2025900060\6476241_PDAS_1_IMP", "PDAS_1_IMP", 10),
        new(@"D20281\D2028101082\6502293_ABODCP_1_IMP", "ABODCP_1_IMP"), new(@"D20286\D2028600454\6506673_ABODCP_1_IMP", "ABODCP_1_IMP", 1), new(@"D20286\D2028600454\6506672_EFORMA1_1_IMP", "EFORMA1_1_IMP", DuModele: "d'Amitel dev"),
        // Les courriers vides : l'agent en ecrit le corps dans Word ; dans les deux derniers, il avait decoche la ville, le greffier et la formule (les cases du courrier vide).
        new(@"D20288\D2028800327\6509869_ECOURRIER_1_IMP", "ECOURRIER_1_IMP"), new(@"D10116\D1011600427\2372225_ECOURRIER_1_IMP", "ECOURRIER_1_IMP"), new(@"D19024\D1902400091\6512458_ECOURRIER_1_IMP", "ECOURRIER_1_IMP"),
        new(@"D20282\D2028201181\6504432_ACJNREPONS_1_IMP", "ACJNREPONS_1_IMP"), new(@"D20286\D2028601374\6507718_ACJNREPONS_1_IMP", "ACJNREPONS_1_IMP"), new(@"D20288\D2028800717\6510400_ACJNREPONS_1_IMP", "ACJNREPONS_1_IMP"),
        new(@"D26201\D2620100155\8687478_ACJNREPONS_1_IMP", "ACJNREPONS_1_IMP", 15), new(@"D26201\D2620100058\8687450_ACSCJN_1_IMP", "ACSCJN_1_IMP", 1),
    ];

    /// <summary>« 1/7 » : la page et leur nombre, que Word calcule a l'ouverture sur sa mise en page (celle du registre des depots tient en 6 pages avec le modele repris, 7 dans RIG v2).</summary>
    private static bool EstPagination(string mot) => Regex.IsMatch(mot, @"^\d{1,3}/\d{1,3}$");

    /// <summary>Les valeurs d'un champ du « .mot », dans l'ordre.</summary>
    private static string[] ValeursMot(string mot, string champ)
        => [.. Regex.Matches(mot, @"^LIB_ECRAN=" + Regex.Escape(champ) + @"\r?\nVALEUR=([^\r\n]*)", RegexOptions.Multiline).Select(m => WebUtility.HtmlDecode(m.Groups[1].Value).Trim())];

    /// <summary>Les champs du greffe d'essai qui a imprime ces documents (celui d'Amitel, 9995) : son nom et ses coordonnees, repris du « .mot » sans etre comptes.</summary>
    private static readonly HashSet<string> ChampsDuGreffe = ["adresse greffe", "adresse greffe DCA", "RCS_VILLE", "localité", "adresse destinataire"];

    /// <summary>LES EVOLUTIONS DES DONNEES. RIG_DEV a vecu depuis l'impression (2020, 2021) : une societe renommee, transformee ou reimmatriculee, un siege deplace, les initiales d'un agent. Chaque valeur
    /// de la V3 differente de celle du « .mot » au meme rang du meme champ reprend celle de l'impression ; leur nombre est FIGE par document (ReferenceALaDemande.Evolutions) : une de plus est un ecart
    /// de la V3. Les valeurs ne s'ecrivent pas ici (donnees reelles), leurs champs si. Rend la liste « champ x nombre » et les champs qui ne s'alignent pas.</summary>
    private static (int Nombre, string Detail) ReprendreEvolutions(System.Xml.XmlDocument flux, string mot)
    {
        var operation = "";
        var v2 = new Dictionary<(string, string), List<string>>();
        foreach (Match m in Regex.Matches(mot, @"^\[([^\]\r\n]+)\]\r?\nLIB_ECRAN=([^\r\n]*)(?:\r?\nVALEUR=((?:(?!^\[\d)[^\n]*\n?)*))?", RegexOptions.Multiline))
        {
            var rang = m.Groups[1].Value.Count(c => c == '#');
            var libelle = m.Groups[2].Value.Trim();
            if (rang == 2 && libelle.Length > 0) operation = libelle;
            if (rang != 3 || libelle.Length == 0) continue;
            if (!v2.TryGetValue((operation, libelle), out var liste)) v2[(operation, libelle)] = liste = [];
            liste.Add(WebUtility.HtmlDecode(m.Groups[3].Value).Trim());
        }
        static string Net(string s) => Regex.Replace(s.Replace('|', ' ').Replace('\u00A0', ' '), @"\s+", " ").Trim();
        var changes = new List<string>();
        var nonAlignes = new List<string>();
        foreach (var champ in flux.SelectNodes("//ULT")!.Cast<System.Xml.XmlElement>().GroupBy(u => (((System.Xml.XmlElement)u.ParentNode!).GetAttribute("LIBELLE"), u.GetAttribute("LIBELLE"))))
        {
            var ici = champ.ToList();
            var labas = v2.GetValueOrDefault(champ.Key) ?? [];
            if (labas.Count == 0 && ici.All(u => u.GetAttribute("VALEUR").Length == 0)) continue;
            if (labas.Count != ici.Count && !(labas.Count == 0 && champ.Key.Item2 == "Descriptif")) { nonAlignes.Add($"{champ.Key.Item1}/{champ.Key.Item2} {ici.Count} au lieu de {labas.Count}"); continue; }
            for (var i = 0; i < ici.Count; i++)
            {
                var avant = labas.Count == 0 ? "" : labas[i];
                if (Net(ici[i].GetAttribute("VALEUR")) == Net(avant)) continue;
                if (!ChampsDuGreffe.Contains(champ.Key.Item2)) changes.Add(champ.Key.Item2);
                if (Argument("--valeurs") is not null) Console.WriteLine($"        {champ.Key.Item2} : [{ici[i].GetAttribute("VALEUR")}] <- [{avant}]");
                ici[i].SetAttribute("VALEUR", avant);
            }
        }
        return (changes.Count, string.Join(", ", changes.GroupBy(c => c).Select(g => $"{g.Key} x{g.Count()}")) + (nonAlignes.Count > 0 ? " ; non alignés : " + string.Join(", ", nonAlignes) : ""));
    }

    private static async Task ALaDemandeAsync(SqlConnection v3, SqlConnection v2, string sortie)
    {
        Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
        Console.WriteLine();
        Console.WriteLine("=== Éditions à la demande (registres du RCS, parution au BODACC, retour du casier) contre RIG v2");
        if (!Directory.Exists(PartageV2)) { Exiger(false, $"le partage d'édition de RIG v2 est joignable ({PartageV2})"); return; }
        using var word = new LecteurWord();
        var choisi = Argument("--a-la-demande=")?.Split('=', 2)[1];
        foreach (var r in ReferencesALaDemande.Where(r => choisi is null || r.Fichier.Contains(choisi, StringComparison.OrdinalIgnoreCase)))
        {
            var chemin = Path.Combine(PartageV2, r.Fichier);
            if (!File.Exists(chemin + ".mot")) { Console.WriteLine($"INFO  : {r.Fichier} : données absentes du partage"); continue; }
            await UnDocumentALaDemandeAsync(v3, v2, word, r, await File.ReadAllTextAsync(chemin + ".mot", Encoding.GetEncoding(1252)), File.Exists(chemin + ".doc") ? await File.ReadAllBytesAsync(chemin + ".doc") : null, File.GetLastWriteTime(chemin + ".mot"), sortie);
        }
    }

    private static async Task UnDocumentALaDemandeAsync(SqlConnection v3, SqlConnection v2, LecteurWord word, ReferenceALaDemande r, string mot, byte[]? docV2, DateTime date, string sortie)
    {
        var titre = Path.GetFileName(r.Fichier);
        const int registre = 1;
        static string Sql(DateTime d) => d.ToString("yyyyMMdd HH:mm:ss", CultureInfo.InvariantCulture);
        static DateTime Lire(string s) => DateTime.ParseExact(s, ["dd/MM/yyyy HH:mm:ss", "dd/MM/yyyy"], CultureInfo.InvariantCulture, DateTimeStyles.None);

        // Ce que le document couvre, lu dans ses donnees : les actions du RCS, ou les casiers.
        string actions = "SELECT ACTRC_ID_ACTRC FROM dbo.ACTION_RCS WHERE 1 = 0", casiers = "0", parametres;
        var annonce = 0;
        var numeroDemande = Path.GetFileName(Path.GetDirectoryName(r.Fichier))!;
        if (r.Modele == "LCHRORC_3_IMP")
        {
            var (du, au) = (Lire(ValeursMot(mot, "DateDebut")[0]), Lire(ValeursMot(mot, "DateFin")[0]));
            actions = $"SELECT ACTRC_ID_ACTRC FROM dbo.ACTION_RCS JOIN dbo.INSCRIPTION_RCS ON INSRC_ID_INSRC = ACTRC_ID_INSRC WHERE INSRC_DATE_FORMALITE > '{Sql(du)}' AND INSRC_DATE_FORMALITE < DATEADD(second, 1, '{Sql(au)}')";
            parametres = $"REGISTRE=\"{registre}\"";
        }
        else if (r.Modele == "CORRINT_1_IMP") parametres = $"REGISTRE=\"{registre}\"";
        else if (r.Modele == "LRDADF_1_IMP")
        {
            var (du, au) = (Lire(ValeursMot(mot, "DateDebut")[0]), Lire(ValeursMot(mot, "DateFin")[0]));
            actions = $"SELECT ACTRC_ID_ACTRC FROM dbo.ACTION_RCS WHERE ACTRC_DATE_ARRIVEE >= '{Sql(du)}' AND ACTRC_DATE_ARRIVEE <= '{Sql(au)}' AND ACTRC_CODE_PROSS IN (SELECT CTGR_REFERENCE FROM dbo.CATEGORIE WHERE CTGR_REGISTRE_ARRIVEE = 1)";
            parametres = $"DU=\"{du:yyyy-MM-dd}\" AU=\"{au:yyyy-MM-dd}\"";
        }
        else if (r.Modele == "LCHRORC_1_IMP")
        {
            // Ses bornes ne sont pas dans ses donnees : du premier au dernier de ses numeros.
            var numeros = ValeursMot(mot, "N° chronologique RCS").Where(n => n.Length > 0).Order(StringComparer.Ordinal).ToList();
            actions = $"SELECT ACTRC_ID_ACTRC FROM dbo.ACTION_RCS JOIN dbo.INSCRIPTION_RCS ON INSRC_ID_INSRC = ACTRC_ID_INSRC WHERE INSRC_NUM_CHRONO BETWEEN '{numeros[0]}' AND '{numeros[^1]}'";
            parametres = $"DU_NUMERO=\"{numeros[0]}\" AU_NUMERO=\"{numeros[^1]}\"";
        }
        else if (r.Modele == "PDAS_1_IMP")
        {
            var jour = Lire(ValeursMot(mot, "date du dépôt")[0]);
            actions = $"SELECT ACTRC_ID_ACTRC FROM dbo.ACTION_RCS JOIN dbo.DEPOT_RCS ON DPTRC_ID_DPTRC = ACTRC_ID_DPTRC WHERE DPTRC_DATE >= '{Sql(jour)}' AND DPTRC_DATE < DATEADD(day, 1, '{Sql(jour)}')";
            parametres = $"DU=\"{jour:yyyy-MM-dd}\" AU=\"{jour:yyyy-MM-dd}\"";
        }
        else if (r.Modele is "ABODCP_1_IMP" or "EFORMA1_1_IMP")
        {
            // La lettre d'envoi porte le dossier et le numero chronologique ; le certificat, la parution et la denomination.
            var ou = r.Modele == "EFORMA1_1_IMP"
                ? $"i.INSRC_NUM_CHRONO = '{ValeursMot(mot, "N° chrono")[0]}'"
                : $"b.BDCCR_NUM_PARUTION = '{ValeursMot(mot, "Numéro de parution")[0]}' AND x.BDCRCX_DENOMINATION_USAGE = '{ValeursMot(mot, "Dénomination")[0].Replace("'", "''", StringComparison.Ordinal)}'";
            await using var cmd = new SqlCommand($"SELECT TOP (1) a.ACTRC_ID_ACTRC, b.BDCCR_ID_BDCRC FROM dbo.ACTION_RCS AS a JOIN dbo.BODACC AS b ON b.BDCCR_ID_BDCRC = a.ACTRC_ID_BDCRC JOIN dbo.BODACC_RCS_XML AS x ON x.BDCRCX_ID_BDCRC = b.BDCCR_ID_BDCRC "
                                                 + $"LEFT JOIN dbo.INSCRIPTION_RCS AS i ON i.INSRC_ID_INSRC = a.ACTRC_ID_INSRC WHERE {ou}", v2);
            await using var lu = await cmd.ExecuteReaderAsync();
            if (!await lu.ReadAsync()) { Console.WriteLine($"INFO  : {titre} : cette annonce n'est plus dans RIG_DEV, non comparée"); return; }
            (actions, annonce) = (lu.GetInt32(0).ToString(CultureInfo.InvariantCulture), lu.GetInt32(1));
            parametres = $"BODACC=\"{annonce}\"";
        }
        else if (r.Modele == "ECOURRIER_1_IMP")
        {
            // Le courrier d'un dossier, sans formalite : une action de ce dossier sert a amener ses donnees.
            actions = $"SELECT TOP (1) ACTRC_ID_ACTRC FROM dbo.ACTION_RCS JOIN dbo.DOSSIER_RCS ON DSSRC_ID_DSRCS = ACTRC_ID_DSRCS WHERE DSSRC_NUM_GESTION = '{ValeursMot(mot, "N° de gestion")[0]}' ORDER BY ACTRC_ID_ACTRC DESC";
            // Ce que l'agent avait decoche dans RIG v2 : absent de ses donnees.
            parametres = $"SANS=\"{string.Join(",", new[] { ("villeDate", "Ville, le date"), ("greffier", "Le Greffier du Tribunal..."), ("politesse", "Politesse simplifiée"), ("sceau", "Sceau") }.Where(e => ValeursMot(mot, e.Item2).Length == 0).Select(e => e.Item1))}\"";
        }
        else
        {
            var numeros = ValeursMot(mot, r.Modele == "ACSCJN_1_IMP" ? "Identifiant AC" : "num chrono");
            var noms = ValeursMot(mot, "patronyme");
            var trouves = new List<int>();
            for (var i = 0; i < numeros.Length; i++)
            {
                await using var cmd = new SqlCommand("SELECT TOP (1) CSRJD_ID_CSRJD FROM dbo.CASIER_JUDICIAIRE WHERE CSRJD_NUM_CHRONO = @n AND CSRJD_PATRONYME = @p", v2);
                cmd.Parameters.AddWithValue("@n", numeros[i]);
                cmd.Parameters.AddWithValue("@p", noms[i]);
                if (await cmd.ExecuteScalarAsync() is int id) trouves.Add(id);
            }
            if (trouves.Count < numeros.Length || numeros.Length == 0) { Console.WriteLine($"INFO  : {titre} : {trouves.Count} casier(s) sur {numeros.Length} encore dans RIG_DEV, document non comparé"); return; }
            casiers = string.Join(",", trouves);
            actions = $"SELECT CSRJD_ID_ACTRC FROM dbo.CASIER_JUDICIAIRE WHERE CSRJD_ID_CSRJD IN ({casiers})";
            parametres = $"CASIERS=\"{casiers}\"";
        }

        // Les identifiants d'abord, en listes : imbriquees, ces conditions relisent ACTION_RCS et INSCRIPTION_RCS entieres (delai depasse, mesure le 23/12/2026).
        async Task<string> Ids(string sql)
        {
            await using var cmd = new SqlCommand(sql, v2) { CommandTimeout = 300 };
            await using var lu = await cmd.ExecuteReaderAsync();
            var ids = new HashSet<string> { "0" };
            while (await lu.ReadAsync()) if (!lu.IsDBNull(0)) ids.Add(Convert.ToString(lu.GetValue(0), CultureInfo.InvariantCulture)!);
            return string.Join(", ", ids);
        }
        if (!int.TryParse(actions, out _)) actions = await Ids(actions);
        Task<string> DesActions(string colonne) => Ids($"SELECT {colonne} FROM dbo.ACTION_RCS WHERE ACTRC_ID_ACTRC IN ({actions})");
        var (dossiers, nonInscrits, instances, inscriptions, depots, liasses) = (await DesActions("ACTRC_ID_DSRCS"), await DesActions("ACTRC_ID_NINSC"), await DesActions("ACTRC_ID_INSTN"), await DesActions("ACTRC_ID_INSRC"), await DesActions("ACTRC_ID_DPTRC"), await DesActions("ACTRC_ID_PSSCF"));
        var etablissements = $"ETBLS_ID_DSRCS IN ({dossiers}) OR ETBLS_ID_NINSC IN ({nonInscrits})";
        var adresses = await Ids($"SELECT ETBLS_ID_ADRBS FROM dbo.ETABLISSEMENT WHERE {etablissements}");
        var affaires = await Ids($"SELECT INSTN_ID_AFFRE FROM dbo.INSTANCE WHERE INSTN_ID_INSTN IN ({instances})");
        var demandes = await Ids($"SELECT DMND_ID_DMND FROM dbo.DEMANDE WHERE DMND_ID_ACTRC IN ({actions}) UNION SELECT DMND_ID_DMND FROM dbo.DEMANDE WHERE DMND_ID_AFFRE IN ({affaires}) AND DMND_ID_AFFRE <> 0");
        var toutesAffaires = await Ids($"SELECT DMND_ID_AFFRE FROM dbo.DEMANDE WHERE DMND_ID_DMND IN ({demandes})");
        var numerosDemandes = $"SELECT DMND_NUM_DEMANDE FROM dbo.DEMANDE WHERE DMND_ID_DMND IN ({demandes})";
        (string Table, string Requete)[] tables =
        [
            ("rcs.Action", $"SELECT ACTRC_ID_ACTRC AS Id, ACTRC_ID_DSRCS AS IdDossier, ACTRC_ID_DPTRC AS IdDepot, ACTRC_ID_BDCRC AS IdAnnonceBodacc, ACTRC_ID_INSRC AS IdInscriptionRegistre, ACTRC_ID_PSSCF AS IdPassageCfe, ACTRC_ID_NINSC AS IdNonInscrit, "
                           + $"ACTRC_ID_INSTN AS IdInstance, ACTRC_DATE_ARRIVEE AS DateArrivee, ACTRC_NUM_ARRIVEE AS NumeroArrivee, ACTRC_CODE_PROSS AS CodeProcessus FROM dbo.ACTION_RCS WHERE ACTRC_ID_ACTRC IN ({actions})"),
            ("rcs.InscriptionRegistre", $"SELECT INSRC_ID_INSRC AS Id, INSRC_NUM_CHRONO AS NumeroChrono, INSRC_TYPE_INS_RCS AS TypeInscription, INSRC_DATE_FORMALITE AS DateFormalite, {registre} AS IdRegistreAuthentique FROM dbo.INSCRIPTION_RCS WHERE INSRC_ID_INSRC IN ({inscriptions})"),
            ("rcs.Dossier", $"SELECT DSSRC_ID_DSRCS AS Id, DSSRC_TYPE_RCS AS TypeRcs, DSSRC_NUM_GESTION AS NumeroGestion, DSSRC_SIREN AS Siren, DSSRC_SIREN_PROVISOIRE AS EstSirenProvisoire FROM dbo.DOSSIER_RCS WHERE DSSRC_ID_DSRCS IN ({dossiers})"),
            ("rcs.Depot", $"SELECT DPTRC_ID_DPTRC AS Id, DPTRC_NUM_DEPOT AS NumeroDepot, DPTRC_DATE AS DateDepot, DPTRC_CATEGORIE_DEPOT AS CategorieDepot, DPTRC_ID_EXRCC AS IdExercice FROM dbo.DEPOT_RCS WHERE DPTRC_ID_DPTRC IN ({depots})"),
            ("rcs.Adresse", "SELECT ADRBS_ID_ADRBS AS Id, ADRBS_PRE_ADRESSE AS PreAdresse, ADRBS_NUM_VOIE AS NumeroVoie, ADRBS_COMPLEMENT_NO AS ComplementNumero, ADRBS_TYPE_VOIE AS TypeVoie, ADRBS_NOM_VOIE AS NomVoie, ADRBS_SUITE_ADRESSE AS SuiteAdresse, ADRBS_BOITE_POSTALE AS BoitePostale, "
                            + $"ADRBS_CODE_POSTAL AS CodePostal, ADRBS_LOCALITE_POSTALE AS Localite, ADRBS_CEDEX AS Cedex, ADRBS_DIVISION_TERRIT AS DivisionTerritoriale, ADRBS_PAYS AS Pays FROM dbo.ADRESSE_BASE WHERE ADRBS_ID_ADRBS IN ({adresses}) "
                            + $"OR ADRBS_ID_ADRBS IN (SELECT BDCRCX_ID_ADRBS_EP FROM dbo.BODACC_RCS_XML WHERE BDCRCX_ID_BDCRC = {annonce})"),
            ("rcs.TypeEvenementRegistre", "SELECT R_CODEEVENEM_VALEUR AS Code, R_CODEEVENEM_DEVELOPPE_EDIT AS LibelleDeveloppe FROM dbo.CODE_EVENEMENT_RCS"),
            // Les vues de la base V3 (RCS-006, RCS-007), en tables plates : les colonnes que ces editions lisent.
            ("rcs.InscritMoral", $"SELECT INSPM_ID_DSRCS AS IdDossier, INSPM_ID_INSPM AS IdInscrit, INSPM_DENOMINATION_USAGE AS Denomination, INSPM_FORME_JURIDIQUE_UTI AS FormeJuridique, INSPM_SIGLE AS Sigle FROM dbo.INSCRIT_PM WHERE INSPM_ID_DSRCS IN ({dossiers})"), ("rcs.InscritPhysique", $"SELECT INSPP_ID_DSRCS AS IdDossier, INSPP_ID_INSPP AS IdInscrit, INSPP_CIVILITE AS Civilite, INSPP_PATRONYME AS Patronyme, INSPP_PRENOMS_ETAT_CIVIL AS Prenoms, INSPP_NOM_USAGE AS NomUsage, INSPP_PRENOM_USAGE AS Prenom FROM dbo.INSCRIT_PP WHERE INSPP_ID_DSRCS IN ({dossiers})"),
            ("rcs.NonInscrit", $"SELECT NINSC_ID_NINSC AS Id, NINSC_ID_NINSC AS IdDossier, NINSC_NUM_NON_INSCRIT AS Numero, NINSC_DENOMINATION AS Denomination, NINSC_PM AS EstMorale, NINSC_CIVILITE AS Civilite, NINSC_PATRONYME AS Patronyme, NINSC_PRENOMS AS Prenoms, NINSC_NOM_USAGE AS NomUsage FROM dbo.NON_INSCRIT WHERE NINSC_ID_NINSC IN ({nonInscrits})"), ("rcs.Etablissement", $"SELECT ETBLS_ID_ETBLS AS Id, ISNULL(ETBLS_ID_DSRCS, ETBLS_ID_NINSC) AS IdDossier, ETBLS_ID_ADRBS AS IdAdresse, ETBLS_TYPE_ADRESSE AS TypeAdresse, ETBLS_SUPPRIME AS EstSupprime FROM dbo.ETABLISSEMENT WHERE {etablissements}"),
            ("rcs.PassageCfe", $"SELECT PSSGC_ID_PSSCF AS Id, PSSGC_NUM_LIAISON AS NumeroLiaison FROM dbo.PASSAGE_CFE WHERE PSSGC_ID_PSSCF IN ({liasses})"),
            ("pcol.Instance", $"SELECT * FROM dbo.INSTANCE WHERE INSTN_ID_INSTN IN ({instances})"),
            ("fac.Facture", $"SELECT FACTU_NUMERO_FACTURE AS NumeroFacture, FACTU_NUM_DEMANDE AS NumeroDemande FROM dbo.FACTURE WHERE FACTU_NUM_DEMANDE IN ({numerosDemandes})"),
            ("fac.LigneFacture", $"SELECT ARTUT_ID_ARTUT AS Id, ARTUT_NUM_DEMANDE AS NumeroDemande, ARTUT_NUMERO_FACTURE AS NumeroFacture, ARTUT_ID_AFFRE AS IdAffaire, ARTUT_ID_TITRE_LIE AS IdLigneLiee, ARTUT_CODE_ARTICLE AS CodeArticle, ARTUT_MONTANT_BODACC AS MontantBodacc, ARTUT_MONTANT_INPI AS MontantInpi, ARTUT_PRIX_UHT AS PrixUnitaire, ARTUT_QUANTITE AS Quantite FROM dbo.ARTICLE_UTILISE WHERE ARTUT_NUM_DEMANDE IN ({numerosDemandes}) UNION SELECT ARTUT_ID_ARTUT AS Id, ARTUT_NUM_DEMANDE AS NumeroDemande, ARTUT_NUMERO_FACTURE AS NumeroFacture, ARTUT_ID_AFFRE AS IdAffaire, ARTUT_ID_TITRE_LIE AS IdLigneLiee, ARTUT_CODE_ARTICLE AS CodeArticle, ARTUT_MONTANT_BODACC AS MontantBodacc, ARTUT_MONTANT_INPI AS MontantInpi, ARTUT_PRIX_UHT AS PrixUnitaire, ARTUT_QUANTITE AS Quantite FROM dbo.ARTICLE_UTILISE WHERE ARTUT_ID_AFFRE IN ({toutesAffaires}) AND ARTUT_ID_AFFRE <> 0"),
            ("rcs.ActeDepose", $"SELECT ACTDP_ID_ACDPS AS Id, ACTDP_ID_DPTRC AS IdDepot, ACTDP_NUM_ORDRE AS Ordre, ACTDP_ABREGE_PIECE AS TypeActe, ACTDP_NOMBRE AS Nombre FROM dbo.ACTE_DEPOSE WHERE ACTDP_ID_DPTRC IN ({depots})"),
            ("rcs.EvenementRegistre", $"SELECT EVNRC_ID_EVNRC AS Id, EVNRC_ID_ACTRC AS IdAction, EVNRC_NUM_ORDRE AS Ordre, EVNRC_CODE_EVENEMENT_RCS AS TypeEvenement, EVNRC_TEXTE_EVENEMENT AS Texte FROM dbo.EVENEMENT_RCS WHERE EVNRC_ID_ACTRC IN ({actions})"), ("rcs.TypeActe", "SELECT R_ABREGEPIEC_VALEUR AS Code, R_ABREGEPIEC_DEVELOPPE_EDIT AS LibelleDeveloppe FROM dbo.ABREGE_PIECE"),
            ("edi.Annonce", $"SELECT * FROM dbo.BODACC WHERE BDCCR_ID_BDCRC = {annonce} OR BDCCR_ID_BDCRC IN (SELECT BDCCR_ID_PREC_BOD FROM dbo.BODACC WHERE BDCCR_ID_BDCRC = {annonce})"), ("edi.AnnonceContenu", $"SELECT * FROM dbo.BODACC_RCS_XML WHERE BDCRCX_ID_BDCRC = {annonce}"),
            ("edi.AnnoncePersonne", $"SELECT * FROM dbo.BODACC_RCS_XML_DET WHERE BDCRCXD_ID_BDCRCX IN (SELECT BDCRCX_ID_BDCRCX FROM dbo.BODACC_RCS_XML WHERE BDCRCX_ID_BDCRC = {annonce})"),
            ("rcs.DemandeCasierNommee", "SELECT CSRJD_ID_CSRJD AS Id, CSRJD_ID_ACTRC AS IdAction, CSRJD_NUM_CHRONO AS Numero, CSRJD_PATRONYME AS Patronyme, CSRJD_PRENOMS_ETAT_CIVIL AS Prenoms, CSRJD_NOM_USAGE AS NomUsage, CSRJD_DATE_NAISSANCE AS DateNaissance, "
                                      + "CSRJD_LIEU_NAISSANCE AS LieuNaissance, CSRJD_ARROND_NAISSANCE AS ArrondissementNaissance, CSRJD_DEPARTEMENT_NAISS AS DepartementNaissance, CSRJD_PAYS AS PaysNaissance, CSRJD_NOM_PERE AS NomPere, CSRJD_PRENOMS_PERE AS PrenomsPere, "
                                      + "CSRJD_NOM_MERE AS NomMere, CSRJD_PRENOMS_MERE AS PrenomsMere, CSRJD_ETAT_CJN AS Etat, CSRJD_RETOUR_CJN AS RecueLe, CSRJD_DATE_RECEP_REJET AS RejeteeLe, CSRJD_LIBELLE_REJET AS LibelleRejet, "
                                      + $"CSRJD_ID_TRANSMISSION AS NumeroTransmission FROM dbo.CASIER_JUDICIAIRE WHERE CSRJD_ID_CSRJD IN ({casiers})"),
            ("v2.INFO_DESTINATAIRE", "SELECT * FROM dbo.INFO_DESTINATAIRE WHERE 1 = 0"), ("v2.LIGNE_EDITION", "SELECT TOP (0) LGEDT_ID_LGEDT, LGEDT_ID_DMND, LGEDT_CODE_MODELE_DOC, LGEDT_NOMBRE, LGEDT_NUM_ORDRE FROM dbo.LIGNE_EDITION"),
            ("rcs.RegistreAuthentique", "SELECT TOP (0) RGAUT_ID_RGAUT AS Id, RGAUT_NUM_REGISTRE AS Numero, RGAUT_DATE_MIN AS Du, RGAUT_DATE_MAX AS Au FROM dbo.REGISTRE_AUTHENTIQUE"),
            ("v2.DEMANDE_EDITION", "SELECT TOP (0) DMNED_ID_DMNED, CONVERT(nvarchar(max), DMNED_PARAMETRE_GENERATION) AS DMNED_PARAMETRE_GENERATION FROM dbo.DEMANDE_EDITION"),
            ("rcs.Exercice", "SELECT TOP (0) EXRCC_ID_EXRCC AS Id, EXRCC_DATE_CLOTURE AS DateCloture FROM dbo.EXERCICE"),
            ("rcs.Reclamation", $"{ModeleNeuf.DeV2("EVENEMENT_ATTENDU")!.SourceV2} WHERE EVNAT_ID_DMND IN ({demandes})"),
            ("rcs.ReclamationSuite", $"{ModeleNeuf.DeV2("EVENEMENT_ATTENDU_DETAIL")!.SourceV2} WHERE EVATDT_ID_EVNAT IN (SELECT EVNAT_ID_EVNAT FROM dbo.EVENEMENT_ATTENDU WHERE EVNAT_ID_DMND IN ({demandes}))"),
            ("edi.KbisTransmis", "SELECT TOP (0) * FROM dbo.KBIS_XML"), ("rcs.DemandePassage", $"{ModeleNeuf.DeV2("LIGNE_RAPP_GENE")!.SourceV2} WHERE 1 = 0"), ("rcs.TypeDemande", ModeleNeuf.DeV2("CATEGORIE")!.SourceV2), ("rcs.Traitement", ModeleNeuf.DeV2("MODELE_PROCESSUS")!.SourceV2),
            ("soc.Compte", "SELECT UTLST_ID_UTLST AS Id, UTLST_ID_UTLST AS IdV2, UTLST_ABREGE AS Abrege, UTLST_INITIALES AS Initiales, UTLST_PRENOM AS Prenom, UTLST_NOM AS Nom FROM dbo.UTILISATEUR"),
        ];
        // Les nomenclatures et ce que lit la fusion : telles que la base V3 de dev les porte.
        string[] deLaV3 = ["ref.FormeJuridique", "ref.TypeVoie", "ref.Pays", "ref.Civilite", "ref.Greffe", "ref.TypeGreffe", "ref.InformationGreffe", "soc.Reglage", "v2.PARAM_EDITIONS", "v2.ELEMENT_FUSION"];
        await using var jetable = await BaseJetable.CreerAsync("EditionsDemande");
        await using var cn = new SqlConnection(jetable.Connexion);
        await cn.OpenAsync();
        foreach (var schema in new[] { "v2", "soc", "rcs", "ref", "rec", "fac" }) await new SqlCommand($"CREATE SCHEMA {schema}", cn).ExecuteNonQueryAsync();
        foreach (var (table, requete) in tables) await RecopierAsync(v2, requete, cn, table);
        await RecopierDemandesAsync(v2, cn, $"DMND_ID_DMND IN ({demandes})");
        // Un depot saisi apres l'impression du registre (A2020/007951, enregistre le lendemain a la date de la veille) n'y est pas.
        if (r.Modele == "PDAS_1_IMP")
            await new SqlCommand($"DELETE rcs.Depot WHERE NumeroDepot NOT IN ({string.Join(", ", ValeursMot(mot, "N° de dépôt d'acte").Select(n => $"'{n}'"))})", cn).ExecuteNonQueryAsync();
        foreach (var table in deLaV3) await RecopierAsync(v3, $"SELECT * FROM {table}", cn, table);
        await RecopierAsync(v3, "SELECT * FROM v2.GED_RIG WHERE GDRG_NUM_DOCUMENT IN (SELECT ELMFS_NUM_DOCUMENT FROM v2.ELEMENT_FUSION)", cn, "v2.GED_RIG");
        async Task Jouer(string sql) { await using var cmd = new SqlCommand(sql, cn); await cmd.ExecuteNonQueryAsync(); }
        // Le greffe qui a imprime ces documents est celui des essais d'Amitel : son nom dans le modele, pas une donnee de l'edition.
        await Jouer($"UPDATE v2.PARAM_EDITIONS SET PRMED_DE_NOM_MIN = N'd''Amitel dev', PRMED_NOM_MIN = N'Amitel dev', PRMED_NOM_MAJ = N'{(date.Year < 2026 ? "AMITEL DEV" : "GRENOBLE")}', PRMED_VILLE_MIN = N'Villeurbanne'; UPDATE ref.Greffe SET Ville = N'Villeurbanne'");
        // Le tribunal d'Amitel etait « de Commerce » a l'impression ; RIG_DEV en a fait un tribunal des activites economiques.
        if (date.Year < 2026) await Jouer("UPDATE ref.Greffe SET TypeGreffe = N'C'");
        if (r.Modele == "LCHRORC_3_IMP")
            await Jouer($"INSERT INTO rcs.RegistreAuthentique (Id, Numero, Du, Au) VALUES ({registre}, '{ValeursMot(mot, "NumRegistre")[0]}', '{Sql(Lire(ValeursMot(mot, "DateDebut")[0]))}', '{Sql(Lire(ValeursMot(mot, "DateFin")[0]))}')");
        if (r.Modele == "CORRINT_1_IMP") await PoserCorrectionsAsync(cn, registre, mot);
        var idDemande = 0;
        if (r.Modele == "EFORMA1_1_IMP")
        {
            idDemande = 1;
            await using (var cmd = new SqlCommand($"INSERT INTO rcs.DemandeLiee (Id, NumeroDemande, CodeFonction, IdCompte, IdTypeDemande, IdAction) SELECT 1, '{numeroDemande}', 'BODCP', (SELECT TOP (1) IdV2 FROM soc.Compte WHERE Nom = 'AMISERVICE'), 2218, {actions}; "
                                                + "INSERT INTO v2.LIGNE_EDITION (LGEDT_ID_LGEDT, LGEDT_ID_DMND, LGEDT_CODE_MODELE_DOC, LGEDT_NOMBRE, LGEDT_NUM_ORDRE) VALUES (1, 1, 'EFORMA1_1_IMP', 1, 1), (2, 1, 'ABODCP_1_IMP', 1, 2)", cn))
                await cmd.ExecuteNonQueryAsync();
        }
        if (r.Modele == "ECOURRIER_1_IMP")
        {
            idDemande = 1;
            await using var cmd = new SqlCommand("INSERT INTO rcs.DemandeLiee (Id, NumeroDemande, CodeFonction, IdCompte, IdTypeDemande, IdDossier) SELECT 1, @n, 'COURRIER', "
                                                 + "(SELECT TOP (1) IdV2 FROM soc.Compte WHERE Prenom + ' ' + Nom = @i), 880, (SELECT TOP (1) Id FROM rcs.Dossier)", cn);
            cmd.Parameters.AddWithValue("@n", numeroDemande);
            cmd.Parameters.AddWithValue("@i", ValeursMot(mot, "interlocuteur").FirstOrDefault() ?? "");
            await cmd.ExecuteNonQueryAsync();
        }
        await Jouer($"INSERT INTO v2.DEMANDE_EDITION (DMNED_ID_DMNED, DMNED_PARAMETRE_GENERATION) VALUES (1, N'<PARAMETRES {parametres} />')");
        await Jouer("IF SCHEMA_ID('edi') IS NULL EXEC ('CREATE SCHEMA edi')");
        await Jouer("CREATE TABLE edi.ModeleLotUn (Id int IDENTITY, Code nvarchar(40), Version int, Fichier nvarchar(260), Contenu varbinary(max), Empreinte binary(32), ReprisLe datetime2 DEFAULT SYSDATETIME(), Origine nvarchar(260) NULL)");

        var e = new ModelesLotUn.Edition(1, idDemande, r.Modele, r.Modele, "", "", null, "", null);
        if (await ModelesLotUn.FluxAsync(cn, e, date, default) is not { } flux) { Exiger(false, $"{titre} : la V3 extrait ses données"); return; }
        if (r.Modele == "LRDADF_1_IMP") ReprendreArrivees(flux, mot, titre);
        var (evolutions, detail) = ReprendreEvolutions(flux, mot);
        if (evolutions > 0) Console.WriteLine($"INFO  : {titre} : {evolutions} valeur(s) changée(s) dans RIG_DEV depuis l'impression ({detail})");
        else if (detail.Length > 0) Console.WriteLine($"INFO  : {titre}{detail}");
        Exiger(evolutions == r.Evolutions, $"{titre} : les données de la V3 = celles de RIG v2, aux {r.Evolutions} évolution(s) connues près ({evolutions})");
        // Les modeles par le chemin de l'application (reprise du dossier du greffe, puis du commun) : copies a la main, ils cachaient un defaut vu a l'ecran le 24/12/2026 -- le greffe des essais a
        // recu des maquettes Word d'essai du meme nom (« --NomMaj », « réponsesduCJN-réponsesducasier-identifiant »), et la liste du casier sortait vide.
        await ModelesLotUn.ReprendreAsync(cn, ModelesLotUn.DossierParDefaut("9995"), ModelesLotUn.DossierParDefaut("Commun"), default);
        foreach (var code in ModelesLotUn.ALaDemande.Keys)
            if (await ModelesLotUn.ModeleAsync(cn, code, default) is { Docx: not null }) Exiger(false, $"{titre} : le modèle repris de {code} est celui des greffes en service, pas la maquette Word d'essai");
        if (await ModelesLotUn.ModeleAsync(cn, r.Modele, default) is not { } modele) { Exiger(false, $"{titre} : le modèle {r.Modele} est repris"); return; }
        if (docV2 is null) { Console.WriteLine($"INFO  : {titre} : RIG v2 n'a garde que ses données, comparées ci-dessus ; pas de document à relire"); return; }
        if (word.Lire(docV2, ".doc") is not { } texteV2) { Exiger(false, $"{titre} : document de RIG v2 lisible"); return; }
        async Task<(string Ecart, int Mots)> Comparer(System.Xml.XmlDocument donnees, bool garder)
        {
            var (octets, extension) = await ModelesLotUn.FabriquerAsync(cn, modele, e, donnees, date, default);
            if (word.Lire(octets, extension) is not { } texteV3) return ("Word ne lit pas le document de la V3", 0);
            if (garder)
            {
                await File.WriteAllLinesAsync(Path.Combine(sortie, titre + "-v2.txt"), texteV2);
                await File.WriteAllLinesAsync(Path.Combine(sortie, titre + "-v3.txt"), texteV3);
                await File.WriteAllBytesAsync(Path.Combine(sortie, titre + "-v3" + extension), octets);
            }
            var (manquent, deTrop, total) = Ecarts(texteV2.Select(SansTypographie).SelectMany(Mots).Where(m => !EstPagination(m)), texteV3.Select(SansTypographie).SelectMany(Mots).Where(m => !EstPagination(m)));
            if (r.DuModele.Length > 0 && deTrop.Count > 0 && deTrop.Select(m => m.Split('×')[0]).Order().SequenceEqual(Mots(r.DuModele).Order())) deTrop.Clear();
            return (manquent.Count == 0 && deTrop.Count == 0 ? "" : $"{manquent.Count} mots manquent à la V3 ({string.Join(" ", manquent)}) ; {deTrop.Count} en trop ({string.Join(" ", deTrop)})", texteV2.SelectMany(Mots).Count());
        }
        var (ecart, mots) = await Comparer(flux, true);
        Exiger(ecart.Length == 0, $"{titre} : document de la V3 = document de RIG v2 mot à mot ({mots} mots){(ecart.Length == 0 ? "" : " -- " + ecart[..Math.Min(900, ecart.Length)])}");
        // La contre-epreuve : une donnee changee se voit.
        var faux = (System.Xml.XmlDocument)flux.CloneNode(true);
        var champ = faux.SelectNodes("//ULT")!.Cast<System.Xml.XmlElement>().Last(u => u.GetAttribute("LIBELLE") is "N° de gestion en cours" or "Date de parution" or "N° de demande" or "num chrono" or "Identifiant AC" or "N° de gestion" or "num gestion" or "Gestion");
        champ.SetAttribute("VALEUR", "99Z99");
        Exiger((await Comparer(faux, false)).Ecart.Contains("99Z99", StringComparison.Ordinal), $"{titre} : contre-épreuve, le champ [{champ.GetAttribute("LIBELLE")}] changé se voit");
    }
}
