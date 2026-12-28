using System.Globalization;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.Data.SqlClient;
using RigV3.Contrats.Socle;

namespace RigV3.Repetition;

/// <summary>
/// REJOUER UNE VRAIE CORRECTION DE RIG v2 DANS LA V3, ET COMPARER AVANT ET APRES (lot 2 du plan-30d57fd7, 23/12/2026) : « Modifier une demande » (MDEMANDE) et
/// « Modification d'une demande » (XDEMANDE).
///
/// Chaque passage de RIG v2 est lui-meme une demande (la trace), qui designe la demande corrigee (DMND_ID_AUTRE). La copie de dev porte la demande corrigee telle que RIG v2
/// l'a LAISSEE. L'outil la remet dans son etat d'AVANT, lu dans RIG_DEV -- l'etat de sortie de la session precedente (LIGNE_RAPP_GENE), « en cours » si cette session
/// est restee ouverte, son poste et son agent, sans la ligne du passage --, joue la correction par la route du serveur, puis compare TOUTES les colonnes de la demande, de son
/// action, de son passage CFE et de ses evenements attendus, la ligne du rapport ajoutee, et la trace avec son arrivee.
///
/// COMPARE A LA FORME : le poste (« serveur/session »), l'agent du passage, l'instant du passage (« PASSAGE »), les numeros et les identifiants neufs de la trace.
/// Une demande que RIG v2 a retraitee APRES le passage ne porte plus ce qu'il a laisse : sa ligne, son action et son passage CFE ne sont pas compares, le reste si.
/// Un evenement attendu que le passage a cree (ni date de transmission ni suite) est retire puis recree ; ce que la formalite y a ecrit ensuite (frais, motif survenu) n'est
/// pas compare. La sortie peut porter de vrais noms : elle ne se commite pas.
/// </summary>
internal static partial class RejouerFormalite
{
    private const string Passage = "PASSAGE", SonPoste = "POSTE", SonAgent = "AGENT";

    /// <summary>Rejoue <paramref name="idPassage"/> (la demande MDEMANDE ou XDEMANDE de RIG_DEV) ; rend 0 sans ecart, 4 avec, 1 si la V3 refuse, 2 si l'outil ne sait pas la rejouer.</summary>
    internal static async Task<int> CorrectionAsync(int idPassage, string adresse, string fichier, TextWriter sortie, string? source = null)
    {
        if (await OuvrirJeuAsync(fichier, sortie, source) is not { } bases) return 2;
        await using var v2 = bases.V2;
        await using var v3 = bases.V3;
        var x = (await LireAsync(v2, "SELECT * FROM dbo.DEMANDE WHERE DMND_ID_DMND = @d", ("@d", idPassage))).SingleOrDefault();
        var code = x is null ? "" : T(x, "DMND_CODE_PROSS");
        if (x is null || code is not ("MDEMANDE" or "XDEMANDE") || T(x, "DMND_ETAT_DEMANDE") != "V" || x["DMND_ID_AUTRE"] is not int id)
        {
            sortie.WriteLine($"{idPassage} : pas une correction validee de RIG_DEV.");
            return 2;
        }
        var corrige = code == "XDEMANDE";
        var apresV2 = (await LireAsync(v2, "SELECT * FROM dbo.DEMANDE WHERE DMND_ID_DMND = @d", ("@d", id))).Single();
        var titre = $"{code} {idPassage} sur {id} ({T(apresV2, "DMND_CODE_PROSS")}, {T(apresV2, "DMND_ETAT_DEMANDE")})";
        if ((await LireAsync(v3, "SELECT DMND_ID_DMND FROM {DEMANDE} WHERE DMND_ID_DMND = @d", ("@d", id))).Count == 0)
        {
            sortie.WriteLine($"{titre} : la demande corrigee n'est pas dans ce jeu (demandes-a-soi).");
            return 2;
        }
        var (debut, fin) = (Instant(x["DMND_DATE_CREATION"]).AddSeconds(-2), Instant(x["DMND_DATE_VALIDATION"]).AddSeconds(5));
        const string rapport = "SELECT * FROM {0}.LIGNE_RAPP_GENE WHERE LRPGN_ID_DMND = @d ORDER BY LRPGN_ID_LRPGN";
        var lignes = await LireAsync(v2, string.Format(CultureInfo.InvariantCulture, rapport, "dbo"), ("@d", id));
        var sienne = lignes.FirstOrDefault(l => T(l, "LRPGN_SERVEUR_APPLI").EndsWith("/Processus:" + code, StringComparison.Ordinal) && l["LRPGN_HEURE_FIN"] is DateTime f && f >= debut && f <= fin);
        if (sienne is null) { sortie.WriteLine($"{titre} : sa ligne du rapport ne se retrouve pas."); return 2; }

        // L'AVANT : la session d'avant le passage.
        var precedentes = lignes.TakeWhile(l => !ReferenceEquals(l, sienne)).ToList();
        var precedente = precedentes.LastOrDefault();
        // T_DEMANDE_VALIDATION date tout changement d'etat (et « en cours » d'une qualifiee) : sans cette date, le passage n'a touche ni l'un ni l'autre.
        var datee = apresV2["DMND_DATE_MODIFICATION"] is DateTime quand && quand >= debut && quand <= fin;
        var ouverte = datee ? precedente is not null && T(precedente, "LRPGN_ETAT_DEMANDE_SORTIE").Length == 0 : Vrai(apresV2["DMND_EN_COURS"]);
        var suivie = lignes.Any(l => l["LRPGN_HEURE_DEBUT_SAISIE"] is DateTime h && h > fin);
        if (suivie) (datee, ouverte) = (false, false);
        // Les traitements dont M_DMD suit l'action (ULT_0CTGR.cls), lus dans la CATEGORIE de RIG v2.
        var avecAction = (await LireAsync(v2, "SELECT a.CTGR_REFERENCE AS R FROM dbo.CATEGORIE AS c JOIN dbo.CATEGORIE AS a ON a.CTGR_ID_CTGR = c.CTGR_ID_CTGR_ACTIVITE WHERE c.CTGR_ID_CTGR = @c",
            ("@c", apresV2["DMND_ID_CTGR"]))).Any(r => T(r, "R").ToUpperInvariant() is "IMMAT" or "MODIF" or "RADIA" or "DACT" or "DCAT");
        var etatApres = suivie ? T(sienne, "LRPGN_ETAT_DEMANDE_SORTIE") : T(apresV2, "DMND_ETAT_DEMANDE");
        var etatAvant = suivie ? etatApres : !datee ? T(apresV2, "DMND_ETAT_DEMANDE") : precedentes.Select(l => T(l, "LRPGN_ETAT_DEMANDE_SORTIE")).LastOrDefault(e => e.Length > 0) ?? "Q";
        var evenementsV2 = await EvenementsV2Async(v2, id);
        var cree = corrige ? null : evenementsV2.FirstOrDefault(e => e.Transmission is null && e.Suites.Length == 0 && e.Type != "RETOURNER");
        await ExecuterSqlAsync(v3, $"""
            DELETE FROM rcs.DemandePassage WHERE IdDemande = @d AND Id >= @ligne;
            UPDATE rcs.Demande SET Etat = @etat, EstEnCours = @ouverte, ModifieeLe = @modifiee,
                NomAgent = @poste {(corrige ? "" : ", IdCompte = (SELECT MIN(Id) FROM soc.Compte WHERE IdV2 = @agent)")}
            WHERE Id = @d;
            UPDATE rcs.Action SET EtatAction = @etatAction WHERE Id = @action;
            DECLARE @neufs TABLE (Id int);   -- l'evenement du passage, ou celui d'un rejeu precedent
            INSERT INTO @neufs SELECT EVNAT_ID_EVNAT FROM v2.EVENEMENT_ATTENDU WHERE EVNAT_ID_DMND = @d
                AND EVNAT_ID_EVNAT NOT IN ({string.Join(", ", evenementsV2.Where(e => e != cree).Select(e => e.Id!.Value).DefaultIfEmpty(0))});
            DELETE FROM v2.MOTIF_EVENEMENT WHERE MTFEV_ID_EVNAT IN (SELECT Id FROM @neufs);
            DELETE FROM v2.EVENEMENT_ATTENDU WHERE EVNAT_ID_EVNAT IN (SELECT Id FROM @neufs);
            """, ("@d", id), ("@ligne", sienne["LRPGN_ID_LRPGN"]), ("@etat", etatAvant), ("@ouverte", ouverte), ("@modifiee", apresV2["DMND_DATE_MODIFICATION"] is DateTime m && m >= debut ? apresV2["DMND_DATE_CREATION"] : apresV2["DMND_DATE_MODIFICATION"]),
            ("@poste", corrige ? apresV2["DMND_NOM_UTILISATEUR"] : precedente?["LRPGN_SERVEUR_APPLI"]), ("@agent", precedente?["LRPGN_ID_UTLST"] ?? apresV2["DMND_ID_UTLST"]), ("@action", apresV2["DMND_ID_ACTRC"]),
            ("@etatAction", !corrige && avecAction ? "1" : (await LireAsync(v2, "SELECT ACTRC_ETAT_ACTION FROM dbo.ACTION_RCS WHERE ACTRC_ID_ACTRC = @a", ("@a", apresV2["DMND_ID_ACTRC"]))).SingleOrDefault()?["ACTRC_ETAT_ACTION"]));

        // LE GESTE : l'agent ouvre la fiche, puis enregistre ce que RIG v2 a laisse.
        using var http = new HttpClient { BaseAddress = new Uri(adresse), Timeout = TimeSpan.FromMinutes(3) };
        http.DefaultRequestHeaders.Add("X-RigV3-Compte", bases.Compte);
        var json = new JsonSerializerOptions(JsonSerializerDefaults.Web);
        var numero = T(apresV2, "DMND_NUM_DEMANDE");
        var lecture = await http.PostAsJsonAsync(RoutesSocleDemandes.Pour(RoutesSocleDemandes.Fiche, bases.Greffe), new DemandeVisee(numero) { Correction = corrige }, json);
        if (!lecture.IsSuccessStatusCode) { sortie.WriteLine($"{titre} : la fiche ne s'ouvre pas ({(int)lecture.StatusCode} {await lecture.Content.ReadAsStringAsync()})."); return 1; }
        var fiche = (await lecture.Content.ReadFromJsonAsync<FicheDemande>(json))!;
        var demande = new CorrectionDemande(numero, fiche.Empreinte, T(apresV2, "DMND_NOM"), T(apresV2, "DMND_LIBELLE"), T(apresV2, "DMND_LIBELLE_ECRAN"), T(apresV2, "DMND_NUM_INDICATIF"),
            T(apresV2, "DMND_NUM_LIAISON"), T(apresV2, "DMND_CODE_PROSS"), etatApres)
        {
            Correction = corrige ? new ChampsCorrection(T(apresV2, "DMND_LES_NUMEROS"), T(apresV2, "DMND_NOM_UTILISATEUR"), Vrai(apresV2["DMND_ARRIVEE_SAISIE"]), Vrai(apresV2["DMND_EDITION"]),
                Vrai(apresV2["DMND_EN_COURS"]), Vrai(apresV2["DMND_INHIBEE"]), T(apresV2, "DMND_TEXTE_INHIBITEUR")) : null,
            Agent = corrige ? null : apresV2["DMND_ID_UTLST"] as int?,
            EnCours = corrige ? null : Vrai(apresV2["DMND_EN_COURS"]),
            Evenements = corrige ? null : [.. evenementsV2.Select(e => e == cree ? e with { Id = null, Motifs = [.. e.Motifs.Select(q => q with { Id = null })] } : e)],
        };
        var maintenant = DateTime.Now;
        var reponse = await http.PostAsJsonAsync(RoutesSocleDemandes.Pour(RoutesSocleDemandes.Corriger, bases.Greffe), demande, json);
        if (!reponse.IsSuccessStatusCode)
        {
            var brut = await reponse.Content.ReadAsStringAsync();
            sortie.WriteLine($"{titre} : REFUSEE par la V3 ({(int)reponse.StatusCode}, {(brut.Contains("\"message\":\"", StringComparison.Ordinal) ? JsonDocument.Parse(brut).RootElement.GetProperty("message").GetString() : brut)}) ; avant {etatAvant}{(ouverte ? " en cours" : "")}");
            return 1;
        }

        // LA COMPARAISON.
        var moi = (await LireAsync(v3, "SELECT IdV2 FROM soc.Compte WHERE CompteWindows = @c", ("@c", bases.Compte))).Single()["IdV2"];
        var ecarts = new List<string>();
        string Forme(bool deV2, string colonne, object? valeur)
        {
            if (valeur is DateTime t)
                return deV2 ? (t >= debut && t <= fin ? Passage : t.Date == debut.Date && t.TimeOfDay == TimeSpan.Zero && colonne == "LRPGN_DATE_EFFECTIVE" ? Passage : t.ToString("s", CultureInfo.InvariantCulture))
                            : (Math.Abs((t - maintenant).TotalMinutes) < 10 || (t.Date == maintenant.Date && t.TimeOfDay == TimeSpan.Zero && colonne == "LRPGN_DATE_EFFECTIVE") ? Passage : t.ToString("s", CultureInfo.InvariantCulture));
            var texte = valeur switch { null => "", bool b => b ? "1" : "", decimal n => n.ToString("0.####", CultureInfo.InvariantCulture), _ => Convert.ToString(valeur, CultureInfo.InvariantCulture)!.Trim() };
            if (colonne.EndsWith("ID_UTLST", StringComparison.Ordinal)) return texte == Convert.ToString(deV2 ? x["DMND_ID_UTLST"] : moi, CultureInfo.InvariantCulture) ? SonAgent : texte;
            if (colonne is "DMND_NOM_UTILISATEUR" or "LRPGN_SERVEUR_APPLI")
            {
                var parts = texte.Split('/', 3);
                var sien = deV2 ? texte.StartsWith(T(x, "DMND_NOM_UTILISATEUR"), StringComparison.OrdinalIgnoreCase) : parts.Length > 1 && string.Equals(parts[1], bases.Compte, StringComparison.OrdinalIgnoreCase);
                return sien ? SonPoste + (parts.Length > 2 ? "/" + parts[2] : "") : texte;
            }
            return texte is "0" ? "" : texte.ReplaceLineEndings("\n");
        }
        void Comparer(string table, List<Dictionary<string, object?>> a, List<Dictionary<string, object?>> b, params string[] ignorees)
        {
            if (a.Count != b.Count) { ecarts.Add($"{table} : {a.Count} ligne(s) en V2, {b.Count} en V3"); return; }
            for (var i = 0; i < a.Count; i++)
                foreach (var c in a[i].Keys.Where(c => b[i].ContainsKey(c) && !ignorees.Contains(c)))
                    if (!Equals(a[i][c], b[i][c]) && Forme(true, c, a[i][c]) is var p && Forme(false, c, b[i][c]) is var q && p != q) ecarts.Add($"{table}.{c} : V2 « {p} », V3 « {q} »");
        }
        const string laDemande = "SELECT * FROM {0}.DEMANDE WHERE DMND_ID_DMND = @d";
        Task<List<Dictionary<string, object?>>> Des(SqlConnection cn, string modele, object? cle) => LireAsync(cn, Regex.Replace(modele, @"\{0\}\.(\w+)", m => cn == v2 ? "dbo." + m.Groups[1].Value : Cote(m.Groups[1].Value)), ("@d", cle));
        // Le nom est compare aux blancs pres, comme la base : « Forme » les retire.
        if (!suivie) Comparer("DEMANDE", [apresV2], await Des(v3, laDemande, id));
        var neuves = (await Des(v3, rapport, id)).Where(l => Convert.ToInt32(l["LRPGN_ID_LRPGN"], CultureInfo.InvariantCulture) > Convert.ToInt32(precedente?["LRPGN_ID_LRPGN"] ?? 0, CultureInfo.InvariantCulture)).ToList();
        Comparer("LIGNE_RAPP_GENE", [sienne], neuves, "LRPGN_ID_LRPGN");
        if (!suivie && apresV2["DMND_ID_ACTRC"] is { } action)
        {
            Comparer("ACTION_RCS", await LireAsync(v2, "SELECT * FROM dbo.ACTION_RCS WHERE ACTRC_ID_ACTRC = @d", ("@d", action)), await LireAsync(v3, $"SELECT * FROM {Cote("ACTION_RCS")} WHERE ACTRC_ID_ACTRC = @d", ("@d", action)));
            const string cfe = "SELECT * FROM {0} WHERE PSSGC_ID_PSSCF = (SELECT ACTRC_ID_PSSCF FROM {1} WHERE ACTRC_ID_ACTRC = @d)";
            Comparer("PASSAGE_CFE", await LireAsync(v2, string.Format(CultureInfo.InvariantCulture, cfe, "dbo.PASSAGE_CFE", "dbo.ACTION_RCS"), ("@d", action)),
                await LireAsync(v3, string.Format(CultureInfo.InvariantCulture, cfe, Cote("PASSAGE_CFE"), Cote("ACTION_RCS")), ("@d", action)));
        }
        string[] neufs = cree is null ? [] : ["EVNAT_ID_EVNAT", "EVNAT_FRAIS_RECLAMATION", "EVNAT_FRAIS_REFUS"], motifsNeufs = cree is null ? [] : ["MTFEV_ID_EVNAT", "MTFEV_ID_MTFEV", "MTFEV_ETAT_SURVENU"];
        const string attendus = "SELECT * FROM {0}.EVENEMENT_ATTENDU WHERE EVNAT_ID_DMND = @d ORDER BY EVNAT_ID_EVNAT", dansAttendus = "(SELECT EVNAT_ID_EVNAT FROM {0}.EVENEMENT_ATTENDU WHERE EVNAT_ID_DMND = @d)";
        Comparer("EVENEMENT_ATTENDU", await Des(v2, attendus, id), await Des(v3, attendus, id), neufs);
        const string suites = "SELECT * FROM {0}.EVENEMENT_ATTENDU_DETAIL WHERE EVATDT_ID_EVNAT IN " + dansAttendus + " ORDER BY EVATDT_ID_EVATDT", motifs = "SELECT * FROM {0}.MOTIF_EVENEMENT WHERE MTFEV_ID_EVNAT IN " + dansAttendus + " ORDER BY MTFEV_ID_EVNAT, MTFEV_NUM_ORDRE";
        Comparer("EVENEMENT_ATTENDU_DETAIL", await Des(v2, suites, id), await Des(v3, suites, id));
        Comparer("MOTIF_EVENEMENT", await Des(v2, motifs, id), await Des(v3, motifs, id), motifsNeufs);
        // La trace : la demande du passage, sa ligne du rapport, son arrivee, son affaire deverrouillee.
        var trace = (await LireAsync(v3, "SELECT TOP (1) * FROM {DEMANDE} WHERE DMND_CODE_PROSS = @c AND DMND_ID_AUTRE = @d ORDER BY DMND_ID_DMND DESC", ("@c", code), ("@d", id))).Single();
        Comparer("trace DEMANDE", [x], [trace], "DMND_ID_DMND", "DMND_NUM_DEMANDE", "DMND_ID_ARRV", "DMND_ID_AFFRE");
        Comparer("trace LIGNE_RAPP_GENE", await Des(v2, rapport, idPassage), await Des(v3, rapport, trace["DMND_ID_DMND"]), "LRPGN_ID_LRPGN", "LRPGN_ID_DMND");
        const string arrivee = "SELECT * FROM {0}.ARRIVEE WHERE ARRV_ID_ARRV = @d";
        Comparer("trace ARRIVEE", await Des(v2, arrivee, x["DMND_ID_ARRV"]), await Des(v3, arrivee, trace["DMND_ID_ARRV"]), "ARRV_ID_ARRV", "ARRV_NUM_ARRIVEE");
        const string affaire = "SELECT AFFRE_ID_UTLST_EN_COURS FROM {0}.AFFAIRE WHERE AFFRE_ID_AFFRE = @d";
        Comparer("trace AFFAIRE", await Des(v2, affaire, x["DMND_ID_AFFRE"]), await Des(v3, affaire, trace["DMND_ID_AFFRE"]));

        sortie.WriteLine($"{titre}, avant {etatAvant}{(ouverte ? " en cours" : "")}{(cree is null ? "" : ", évènement créé")}{(suivie ? ", demande retraitée ensuite" : "")} : {(ecarts.Count == 0 ? "sans ecart" : ecarts.Count + " ecart(s)")}");
        foreach (var e in ecarts) sortie.WriteLine("  ECART " + e);
        return ecarts.Count == 0 ? 0 : 4;
    }

    private static DateTime Instant(object? v) => Convert.ToDateTime(v, CultureInfo.InvariantCulture);

    private static async Task<EvenementAttendu[]> EvenementsV2Async(SqlConnection v2, int id)
    {
        var evenements = new List<EvenementAttendu>();
        foreach (var e in await LireAsync(v2, "SELECT * FROM dbo.EVENEMENT_ATTENDU WHERE EVNAT_ID_DMND = @d ORDER BY EVNAT_ID_EVNAT", ("@d", id)))
        {
            var suites = await LireAsync(v2, "SELECT * FROM dbo.EVENEMENT_ATTENDU_DETAIL WHERE EVATDT_ID_EVNAT = @e ORDER BY EVATDT_ID_EVATDT", ("@e", e["EVNAT_ID_EVNAT"]));
            var motifs = await LireAsync(v2, "SELECT * FROM dbo.MOTIF_EVENEMENT WHERE MTFEV_ID_EVNAT = @e ORDER BY MTFEV_NUM_ORDRE, MTFEV_ID_MTFEV", ("@e", e["EVNAT_ID_EVNAT"]));
            evenements.Add(new EvenementAttendu((int)e["EVNAT_ID_EVNAT"]!, T(e, "EVNAT_TYPE_EVENEMENT"), Vrai(e["EVNAT_ETAT"]), e["EVNAT_DATE_TRANSMIS"] as DateTime?, T(e, "EVNAT_DOSSIER_ATTENDU"), T(e, "EVNAT_DEMANDE_ATTENDUE"),
                [.. suites.Select(s => new SuiteAttendue((int)s["EVATDT_ID_EVATDT"]!, s["EVATDT_DATE_TRAITEMENT"] as DateTime?, T(s, "EVATDT_ETAT_DEMANDE"), s["EVATDT_DATE_RECEPTION"] as DateTime?))],
                [.. motifs.Select(q => new MotifAttendu((int)q["MTFEV_ID_MTFEV"]!, T(q, "MTFEV_CODE_MOTIF"), T(q, "MTFEV_TEXTE_MOTIF")))]));
        }
        return [.. evenements];
    }

    private sealed record Jeu(SqlConnection V2, SqlConnection V3, string Greffe, string Compte);

    /// <summary>RIG_DEV (lue seulement) et la base V3 d'un jeu A SOI, sur le SQL Server des bancs de ce poste ; null, dit, si le fichier est celui de tous ou vise un autre serveur.</summary>
    private static async Task<Jeu?> OuvrirJeuAsync(string fichier, TextWriter sortie, string? source)
    {
        if (!File.Exists(fichier) || Path.GetFullPath(fichier).Equals(Path.GetFullPath(PreparationDonneesDev.FichierParDefaut), StringComparison.OrdinalIgnoreCase))
        {
            sortie.WriteLine($"Refuse : --fichier doit nommer un jeu de dev A SOI (demandes-a-soi), pas celui de tous ({PreparationDonneesDev.FichierParDefaut}).");
            return null;
        }
        var jeu = JsonDocument.Parse(File.ReadAllText(fichier)).RootElement;
        string J(string nom) => jeu.GetProperty(nom).GetString()!;
        var chaine = new SqlConnectionStringBuilder(RigV3.Base.BaseJetable.ServeurDesBancs());
        if (!RigV3.Base.BaseJetable.EstServeurLocal(chaine.ConnectionString) || chaine.DataSource != J("serveur"))
        {
            sortie.WriteLine($"Refuse : le jeu est sur {J("serveur")}, RIGV3_SQL vise {chaine.DataSource} (un SQL Server de ce poste).");
            return null;
        }
        chaine.InitialCatalog = J("baseV3");
        var v2 = new SqlConnection(source ?? Source);
        await v2.OpenAsync();
        var v3 = new SqlConnection(chaine.ConnectionString);
        await v3.OpenAsync();
        return new Jeu(v2, v3, J("greffe"), J("compte"));
    }
}
