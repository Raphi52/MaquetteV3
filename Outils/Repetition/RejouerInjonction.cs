using System.Globalization;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.Data.SqlClient;
using RigV3.Contrats.EcransGeneres;

namespace RigV3.Repetition;

/// <summary>
/// REJOUER LES INJONCTIONS DES SURVEILLANCES DE RIG v2 DANS LA V3 (lot 10 du plan-9ec7f16d, 23/12/2026) : vingt SDCA (IDCA) et vingt SDBE (IDBE) tirees au sort depuis 2025. Pour chacune, la base V3
/// du jeu revient a la veille de l'injonction (sa relance et son instance defaites, ce qui est passe sur le dossier depuis aussi), son cabinet redevient a venir, puis « Générer les injonctions » se joue
/// sur l'ecran PROC_ISURV ; l'instance, ses parties, son chef de demande, son appel, sa decision, ses evenements et la relance se comparent a ceux de RIG v2. A jouer sur un instantane de la base : elle change.
/// </summary>
internal static partial class RejouerFormalite
{
    private static readonly Table[] TablesInjonction =
    [
        Meme("INSTANCE", "INSTN_ID_INSTN = @i", "INSTN_ID_INSTN"), Meme("PARTIE", "PRT_ID_INSTN = @i", "PRT_NUM_ORDRE"), Meme("CHEF_DEMANDE", "CHFDM_ID_INSTN = @i", "CHFDM_ID_CHFDM"),
        Meme("APPEL_AFFAIRE", "APPAF_ID_APPAF = (SELECT MIN(APPAF_ID_APPAF) FROM {APPEL_AFFAIRE} WHERE APPAF_ID_INSTN = @i)", "APPAF_ID_APPAF"), Meme("DECISION_JUDICIAIRE", "DCJDC_ID_INSTN = @i AND DCJDC_TYPE_DECISION = @t", "DCJDC_ID_DCJDC"),
        Meme("RELANCE_RCS", "RLCRC_ID_INSTN = @i", "RLCRC_ID_RLCRC"),
    ];

    // Ce que la suite de l'affaire a change dans RIG v2 (signature, notification, depot, retrait du role) et ce que l'agent a choisi ce jour-la (le juge du cabinet).
    private static bool SuiteDeLInjonction(string colonne) => colonne.Contains("ETAT", StringComparison.Ordinal) || colonne.Contains("SIGNATURE", StringComparison.Ordinal) || colonne.Contains("DATE_PRONONCE", StringComparison.Ordinal)
        || colonne.Contains("NUMERO_SOURCE", StringComparison.Ordinal) || colonne.Contains("GUID", StringComparison.Ordinal) || colonne.EndsWith("DATE_MAJ", StringComparison.Ordinal) || colonne.EndsWith("FACTURE", StringComparison.Ordinal)
        || colonne is "INSTN_PREMIERE_AUDIENCE" or "INSTN_NOTE_AUDIENCE" or "INSTN_DATE_MAJ_INFOG" or "INSTN_TOP_EXPERIAN" or "INSTN_DATE_EXPERIAN"
        // Le numero d'appel est donne quand le role du cabinet s'attribue (AUDNC_NUM_APPEL_ATTRIB), le plumitif a l'audience ; la date et le repertoire de la decision quand elle est prononcee
        // (mesure sur la copie : aucun avant) ; la date prevue est celle que l'agent saisit.
        or "APPAF_NUM_APPEL" or "APPAF_CODE_PLUMITIF" or "DCJDC_DATE" or "DCJDC_NUM_REPERTOIRE" or "DCJDC_DATE_PREVUE";

    // PROC_ISURV depuis le 02/12/2026 (FT 1232, _GenererNomIntervenant) : l'intervenant porte tous ses prenoms et son lieu de naissance ; les injonctions d'avant, un prenom et pas de lieu.
    private static bool IntervenantDAvant(string table, int rang, string colonne, string v2, string v3) => table == "PARTIE" && rang == 2
        && (colonne is "PRT_LIEU_NAISSANCE" or "PRT_PAYS" or "PRT_DEPARTEMENT_NAISS" or "PRT_ARROND_NAISSANCE" && v2.Length == 0 || colonne is "PRT_NOM" or "PRT_DESIGNATION" && v3.StartsWith(v2 + " ", StringComparison.OrdinalIgnoreCase));

    private const string VeilleDeLInjonction = """
        UPDATE rcs.Dossier SET DateRadiation = CASE WHEN DateRadiation >= @j THEN NULL ELSE DateRadiation END, DateCessation = CASE WHEN DateFormaliteCessation >= @j THEN NULL ELSE DateCessation END,
               DateFormaliteCessation = CASE WHEN DateFormaliteCessation >= @j THEN NULL ELSE DateFormaliteCessation END WHERE Id = @s;
        UPDATE rcs.Dossier SET EtatDossier = '1' WHERE Id = @s AND DateRadiation IS NULL;
        UPDATE rcs.DossierMorale SET DateDissolution = NULL, DateFormaliteDissolution = NULL WHERE IdDossier = @s AND DateFormaliteDissolution >= @j;
        UPDATE pcol.ProcedureCollective SET IdDossier = NULL WHERE IdDossier = @s AND COALESCE(DateOuverture, DateSauvegarde, DateSolution, '99991231') >= @j;
        UPDATE rcs.Demande SET Etat = 'X', EstEnCours = 0 WHERE CreeLe >= @j AND Etat IN ('Q', 'W', 'I', 'N') AND Id IN (SELECT IdDemande FROM rcs.DemandeObjet WHERE IdDossier = @s AND Role = 'Principal');
        UPDATE rcs.Action SET IdDepot = NULL, IdInscriptionRegistre = NULL WHERE IdDossier = @s AND DateArrivee >= @j;
        UPDATE p SET IdDossier = NULL FROM pcol.Partie AS p JOIN rcs.Dossier AS x ON x.Id = p.IdDossier AND x.Genre = N'Rcs' WHERE p.IdInstance = @i;
        DELETE rcs.Relance WHERE IdDiligence = @g AND NumeroOrdre >= 2;
        -- La relance 1, que « surveillances-reculer » a pu defaire (faite en 2025 elle aussi) : echue avant l'injonction.
        INSERT INTO rcs.Relance (IdDiligence, NumeroOrdre, Auteur, Intervenant, DateRelance, TypeRelance, DateLimite, EstFacturee)
        SELECT @g, 1, '3', '1', DATEADD(DAY, -90, @j), 'S', DATEADD(DAY, -60, @j), 0 WHERE NOT EXISTS (SELECT 1 FROM rcs.Relance WHERE IdDiligence = @g AND NumeroOrdre = 1);
        UPDATE rcs.Diligence SET EtatDiligence = '9' WHERE EtatDiligence = '1' AND Id <> @g AND NatureDiligence = (SELECT NatureDiligence FROM rcs.Diligence WHERE Id = @g) AND IdActionRcs IN (SELECT Id FROM rcs.Action WHERE IdDossier = @s);
        UPDATE rcs.Diligence SET EtatDiligence = '1', EtatRelance = '2', DateRegularisation = NULL WHERE Id = @g;
        UPDATE rcs.Exercice SET IdDiligence = @g, EstDepose = 0, EtatDca = '22', EstNonApprouve = 0, IdDemandeReclamation = NULL WHERE Id = @e;
        UPDATE pcol.Audience SET DateAudience = @futur, EstAudience = 0 WHERE Id = @c;
        """;

    internal static async Task<int> RejouerInjonctionsAsync(IReadOnlyCollection<int> ids, Terrain terrain)
    {
        var (fichier, adresse, sortie) = (terrain.Jeu, terrain.Serveur, terrain.Sortie);
        var instances = ids.Contains(0) ? null : string.Join(",", ids);
        var (jeu, ouvrir) = JeuASoi(fichier);
        await using var v2 = ouvrir(jeu.Copie + "_avant");
        await using var v3 = ouvrir(jeu.BaseV3);
        await v2.OpenAsync();
        await v3.OpenAsync();
        var tirees = await LireAsync(v2, $"""
            WITH i AS (SELECT x.RLCRC_ID_INSTN AS Instance, x.RLCRC_TYPE_RELANCE AS Type, x.RLCRC_DATE_RELANCE AS Jour, g.DLGRC_ID_DLGRC AS Diligence, a.ACTRC_ID_DSRCS AS Dossier,
                              ROW_NUMBER() OVER (PARTITION BY x.RLCRC_TYPE_RELANCE ORDER BY HASHBYTES('SHA2_256', CONCAT('lot10-', x.RLCRC_ID_RLCRC))) AS Rang
                       FROM dbo.RELANCE_RCS AS x JOIN dbo.DILIGENCE_RCS AS g ON g.DLGRC_ID_DLGRC = x.RLCRC_ID_DLGRC JOIN dbo.ACTION_RCS AS a ON a.ACTRC_ID_ACTRC = g.DLGRC_ID_ACTRC
                       WHERE x.RLCRC_ID_INSTN IS NOT NULL AND x.RLCRC_DATE_RELANCE >= '20250101')
            SELECT i.*, (SELECT MIN(EXRCC_ID_EXRCC) FROM dbo.EXERCICE WHERE EXRCC_ID_DLGRC = i.Diligence) AS Exercice, ap.APPAF_ID_ADNC AS Cabinet, ap.APPAF_TYPE_CLASSEMENT AS Classement, ap.APPAF_HEURE_APPEL AS Heure,
                   (SELECT TOP (1) DCJDC_ID_GRASS FROM dbo.DECISION_JUDICIAIRE WHERE DCJDC_ID_INSTN = i.Instance ORDER BY DCJDC_ID_DCJDC) AS Greffier
            FROM i OUTER APPLY (SELECT TOP (1) * FROM dbo.APPEL_AFFAIRE WHERE APPAF_ID_INSTN = i.Instance ORDER BY APPAF_ID_APPAF) AS ap
            WHERE {(string.IsNullOrEmpty(instances) ? "Rang <= 20" : $"Instance IN ({instances})")} ORDER BY Type, Rang
            """);
        using var http = new HttpClient { BaseAddress = new Uri(adresse), Timeout = TimeSpan.FromMinutes(5) };
        http.DefaultRequestHeaders.Add("X-RigV3-Compte", jeu.Compte);
        var bilan = new SortedDictionary<string, (int Identiques, int Ecarts, int Hors)>(StringComparer.Ordinal);
        var futur = DateTime.Today.AddMonths(3);
        foreach (var d in tirees)
        {
            var (type, instance) = (T(d, "Type"), T(d, "Instance"));
            var b = bilan.GetValueOrDefault(type);
            var decision = Convert.ToString((await LireAsync(v3, "SELECT Valeur FROM rcs.ReglageDiligence WHERE NatureDiligence = @n AND CodeProcessus = 'ISURV' AND Nom = 'TypeDecision'", ("@n", "S" + type[1..]))).First()["Valeur"], CultureInfo.InvariantCulture)!;
            // Le jour de chaque cabinet : un de plus a chaque injonction, un seul cabinet a sa date.
            futur = futur.AddDays(1);
            await using (var veille = new SqlCommand(VeilleDeLInjonction, v3) { CommandTimeout = 0 })
            {
                foreach (var (nom, valeur) in new[] { ("@j", d["Jour"]), ("@s", d["Dossier"]), ("@i", d["Instance"]), ("@g", d["Diligence"]), ("@e", d["Exercice"]), ("@c", d["Cabinet"]), ("@futur", (object?)futur) })
                    veille.Parameters.AddWithValue(nom, valeur ?? DBNull.Value);
                await veille.ExecuteNonQueryAsync();
            }
            var iso = futur.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
            var valeurs = new Dictionary<string, string> { ["Date du cabinet"] = iso, ["Date prévue"] = iso, ["Type de classement"] = T(d, "Classement"), ["Heure d'appel"] = T(d, "Heure"),
                ["Greffier"] = Convert.ToString((await LireAsync(v3, "SELECT Abrege FROM ref.GreffierAssermente WHERE Id = @g", ("@g", d["Greffier"]))).FirstOrDefault()?["Abrege"], CultureInfo.InvariantCulture) ?? "" };
            // La date limite pour deposer que l'agent a saisie ce jour-la (INJLIMITE), au meme ecart du jour.
            if ((await LireAsync(v2, "SELECT MIN(EVNPR_DATE_MAXI) AS Limite FROM dbo.EVENEMENT_PROCEDURE WHERE EVNPR_ID_INSTN = @i AND EVNPR_CODE_EVE_PRO = 'INJLIMITE'", ("@i", d["Instance"]))).Single()["Limite"] is DateTime limiteV2)
                valeurs["Date limite pour déposer"] = DateTime.Today.AddDays((limiteV2.Date - ((DateTime)d["Jour"]!).Date).Days).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
            var debut = Convert.ToInt32((await LireAsync(v3, "SELECT ISNULL(MAX(Id), 0) AS n FROM pcol.Instance")).Single()["n"], CultureInfo.InvariantCulture);
            var geste = new GesteEcran(TypeGeste.Agir, [$"S{type[1..]}:{T(d, "Dossier")}"], valeurs) { Nom = "Générer les injonctions" };
            var reponse = await http.PostAsJsonAsync(RoutesEcransGeneres.GestesPour(jeu.Greffe, "PROC_ISURV"), geste, new JsonSerializerOptions(JsonSerializerDefaults.Web));
            var texte = await reponse.Content.ReadAsStringAsync();
            var ecrite = (await LireAsync(v3, "SELECT RLCRC_ID_INSTN = IdInstance FROM rcs.Relance WHERE IdInstance > @d AND IdDiligence = @g", ("@d", debut), ("@g", d["Diligence"]))).FirstOrDefault();
            if (!reponse.IsSuccessStatusCode || ecrite is null)
            {
                sortie.WriteLine($"{type} {instance} : NON REJOUEE, {(int)reponse.StatusCode} {texte}");
                bilan[type] = b with { Hors = b.Hors + 1 };
                continue;
            }
            var ecarts = 0;
            // Un reglage change depuis (SDBE en 2025 : acte « Q » et chef « INJDEP », aujourd'hui « QP » et aucun) : l'acte, son texte, le chef et l'evenement de saisine suivent le reglage du jour.
            async Task<string> ActeAsync(SqlConnection cn, string schema, object? i) => T((await LireAsync(cn, $"SELECT INSTN_CODE_ACTE_PROCE AS Acte FROM {schema}.INSTANCE WHERE INSTN_ID_INSTN = @i", ("@i", i))).Single(), "Acte");
            var reglageChange = await ActeAsync(v2, "dbo", d["Instance"]) != await ActeAsync(v3, "v2", ecrite["RLCRC_ID_INSTN"]);
            var (jourV2, jourV3) = (((DateTime)d["Jour"]!).Date, DateTime.Today);
            foreach (var t in TablesInjonction.Where(t => !(reglageChange && t.Nom == "CHEF_DEMANDE")))
            {
                Task<List<Dictionary<string, object?>>> Lignes(SqlConnection cn, string requete, object? i) => LireAsync(cn, $"SELECT {requete} ORDER BY {t.Ordre}", ("@i", i), ("@t", decision));
                var (avant, apres) = (await Lignes(v2, t.V2, d["Instance"]), await Lignes(v3, t.V3, ecrite["RLCRC_ID_INSTN"]));
                if (avant.Count != apres.Count) { ecarts++; sortie.WriteLine($"  ECART {t.Nom} : {avant.Count} ligne(s) en V2, {apres.Count} en V3"); }
                for (var n = 0; n < Math.Min(avant.Count, apres.Count); n++)
                    foreach (var colonne in avant[n].Keys.Where(c => apres[n].ContainsKey(c) && !Ignoree(c) && !SuiteDeLInjonction(c)))
                    {
                        var (x, y) = (await NormaliserAsync(v2, "dbo", colonne, avant[n][colonne], jourV2), await NormaliserAsync(v3, "v3", colonne, apres[n][colonne], jourV3));
                        if (colonne.EndsWith("_ROLE", StringComparison.Ordinal) || colonne.EndsWith("_REP_GENERAL", StringComparison.Ordinal)) (x, y) = (Forme(x), Forme(y));
                        if (string.Equals(Blancs(x), Blancs(y), StringComparison.OrdinalIgnoreCase) || IntervenantDAvant(t.Nom, n, colonne, Blancs(x), Blancs(y))) continue;
                        if (reglageChange && colonne is "INSTN_CODE_ACTE_PROCE" or "INSTN_TEXTE_ACTE") continue;
                        ecarts++;
                        sortie.WriteLine($"  ECART {t.Nom}[{n + 1}].{colonne} : V2 « {x} », V3 « {y} »");
                    }
            }
            // Les evenements DE LA GENERATION, dans les deux sens : la date limite pour deposer, et ceux du jour ; ceux d'apres (signature, notification, citation...) ne se comparent pas.
            const string evenements = "SELECT CONCAT(EVNPR_CODE_EVE_PRO, ' ', DATEDIFF(DAY, @j, EVNPR_DATE_MAXI)) AS Code FROM {0} WHERE EVNPR_ID_INSTN = @i AND (EVNPR_SURVENU = 0 AND EVNPR_CODE_EVE_PRO = 'INJLIMITE' OR {1})";
            var saisine = reglageChange ? "1 = 0" : "CONVERT(date, EVNPR_DATE) = @j";
            async Task<string> EvenementsAsync(SqlConnection cn, string table, object? i, DateTime jour, string lesquels) => string.Join(", ",
                (await LireAsync(cn, string.Format(CultureInfo.InvariantCulture, evenements, table, lesquels), ("@i", i), ("@j", jour))).Select(x => T(x, "Code").Trim()).Order(StringComparer.Ordinal));
            var (evtV2, evtV3) = (await EvenementsAsync(v2, "dbo.EVENEMENT_PROCEDURE", d["Instance"], jourV2, saisine), await EvenementsAsync(v3, Cote("EVENEMENT_PROCEDURE"), ecrite["RLCRC_ID_INSTN"], jourV3, reglageChange ? saisine : "EVNPR_CODE_EVE_PRO <> 'INJLIMITE'"));
            if (evtV2 != evtV3) { ecarts++; sortie.WriteLine($"  ECART EVENEMENT_PROCEDURE : V2 « {evtV2} », V3 « {evtV3} »"); }
            sortie.WriteLine($"{type} {instance} -> {T(ecrite, "RLCRC_ID_INSTN")} : {ecarts} ecart(s)");
            bilan[type] = ecarts == 0 ? b with { Identiques = b.Identiques + 1 } : b with { Ecarts = b.Ecarts + 1 };
        }
        sortie.WriteLine("injonction | rejouees sans ecart | avec ecart | non rejouees");
        foreach (var (type, b) in bilan) sortie.WriteLine($"{type} | {b.Identiques} | {b.Ecarts} | {b.Hors}");
        return bilan.Values.All(b => b is { Ecarts: 0, Hors: 0 }) ? 0 : 4;
    }
}
