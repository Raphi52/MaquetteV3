using System.Globalization;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.Data.SqlClient;
using RigV3.Contrats.EcransGeneres;

namespace RigV3.Repetition;

/// <summary>
/// UNE OPPOSITION A INJONCTION DE PAYER (OIPE) REJOUEE (lot 11 du plan-30d57fd7, 30/12/2026). Dans RIG v2, personne n'ouvre OIPE : la demande nait de la provision recue a temps, saisie dans le
/// suivi des injonctions (IPSUIVI, OPE_IPSUIVI.cs:2033-2052, :2497-2504). Le rejeu remet donc l'injonction a la veille (l'instance au fond de RIG v2 deliee, la provision de nouveau attendue, ce qui
/// est venu apres mis de cote), saisit la provision et l'audience choisie dans « Suivi des injonctions de payer », puis compare les deux demandes et l'instance au fond : ses chefs, ses parties, son
/// appel, ses evenements, sa facture, ses editions.
/// L'AUDIENCE de RIG v2 est passee : elle est deplacee a un jour libre a venir, et l'appel de la V3 doit la viser, elle.
/// </summary>
internal static partial class RejouerFormalite
{
    private const string SonAffaire = "(SELECT DMND_ID_AFFRE FROM {DEMANDE} WHERE DMND_ID_DMND = @d)";
    private const string SonInstance = "(SELECT INSTN_ID_INSTN FROM {INSTANCE} WHERE INSTN_ID_AFFRE = " + SonAffaire + ")";

    /// <summary>Les colonnes nommees : celles que la suite de l'affaire (plumitif, jugement, numerisation) ne reecrit pas.</summary>
    private static Table Colonnes(string nom, string colonnes, string filtre, string ordre)
    {
        var t = Meme(nom, filtre, ordre);
        return t with { V2 = colonnes + t.V2[1..], V3 = colonnes + t.V3[1..] };
    }

    private static readonly Table[] TablesOpposition =
    [
        Meme("DEMANDE", "DMND_ID_DMND = @d", "DMND_ID_DMND"),
        Colonnes("DOSSIER_DEMANDE", "DSSDM_CODE_SEQUENCEUR", "DSSDM_ID_DMND = @d", "DSSDM_CODE_SEQUENCEUR"),
        Meme("ARRIVEE", "ARRV_ID_ARRV = (SELECT DMND_ID_ARRV FROM {DEMANDE} WHERE DMND_ID_DMND = @d)", "ARRV_ID_ARRV"),
        Colonnes("INSTANCE", "INSTN_CODE_AFFAIRE, INSTN_TYPE_INSTANCE, INSTN_NATURE_AFFAIRE, INSTN_NAT_AFF_PART, INSTN_CODE_ACTE_PROCE, INSTN_DATE_ACTE, INSTN_DATE_SAISINE_GREFFE, INSTN_DATE_ENROLEMENT, INSTN_DATE_JONCTION, INSTN_NOM_COURANT",
            "INSTN_ID_AFFRE = " + SonAffaire, "INSTN_ID_INSTN"),
        Colonnes("CHEF_DEMANDE", "CHFDM_CODE_CHEF, CHFDM_SOMME, CHFDM_MONNAIE, CHFDM_DATE_1, CHFDM_DATE_2, CHFDM_TYPE_INTERET, CHFDM_TAUX_INTERET, CHFDM_TEXTE_LIBRE, CHFDM_TEXTE_DEMANDE", "CHFDM_ID_INSTN IN " + SonInstance, "CHFDM_ID_CHFDM"),
        Colonnes("PARTIE", "PRT_QUALIF_PARTIE, PRT_NUM_ORDRE, PRT_CIVILITE, PRT_DESIGNATION, PRT_FORME_JURIDIQUE_UTI, PRT_SIREN, PRT_MODE_PRESENTATION, PRT_TEXTE_ESQUALITE, PRT_ADRESSE_MAIL, PRT_REFERENCES", "PRT_ID_INSTN IN " + SonInstance, "PRT_ID_PRT"),
        Colonnes("APPEL_AFFAIRE", "APPAF_NUM_ORDRE, APPAF_TYPE_CLASSEMENT, APPAF_HEURE_APPEL, APPAF_NOTE_AUDIENCE", "APPAF_NUM_ORDRE = 1 AND APPAF_ID_INSTN IN " + SonInstance, "APPAF_ID_APPAF"),
        FactureDuGeste(),
        Meme("ARTICLE_UTILISE", "ARTUT_NUM_DEMANDE = @n", "CASE WHEN ARTUT_CODE_ARTICLE LIKE '__-%' THEN SUBSTRING(ARTUT_CODE_ARTICLE, 4, 20) ELSE ARTUT_CODE_ARTICLE END, ARTUT_QUANTITE, ARTUT_ID_ARTUT"),
    ];

    /// <summary>Rend 0 sans ecart, 4 avec, 1 si la V3 refuse, 2 pour une demande ou un jeu inutilisable.</summary>
    internal static async Task<int> OppositionAsync(int idDemande, string adresse, string fichier, TextWriter sortie, string? source)
    {
        if (await OuvrirJeuAsync(fichier, sortie, source ?? CopieDuJeu(fichier)) is not { } jeu) return 2;
        await using var v2 = jeu.V2;
        await using var v3 = jeu.V3;
        var d = (await LireAsync(v2, "SELECT * FROM dbo.DEMANDE WHERE DMND_ID_DMND = @d AND DMND_CODE_PROSS = 'OIPE' AND DMND_ETAT_DEMANDE = 'V'", ("@d", idDemande))).SingleOrDefault();
        var j = d is null ? null : (await LireAsync(v2, "SELECT INSTN_ID_INSTN AS j, INSTN_ID_INSTN_INSTANCE_PRINCIPA AS ip FROM dbo.INSTANCE WHERE INSTN_ID_AFFRE = @a AND INSTN_CODE_AFFAIRE = 'TIP1'", ("@a", d["DMND_ID_AFFRE"]))).SingleOrDefault();
        var appel = j is null ? null : (await LireAsync(v2, """
            SELECT TOP (1) a.APPAF_ID_ADNC AS n, a.APPAF_TYPE_CLASSEMENT AS t, a.APPAF_HEURE_APPEL AS ha, a.APPAF_NOTE_AUDIENCE AS note, c.AUDNC_HEURE AS h, c.AUDNC_CHAMBRE AS c
            FROM dbo.APPEL_AFFAIRE AS a JOIN dbo.AUDIENCE_CABINET AS c ON c.AUDNC_ID_ADNC = a.APPAF_ID_ADNC WHERE a.APPAF_ID_INSTN = @j AND a.APPAF_NUM_ORDRE = 1
            """, ("@j", j["j"]))).SingleOrDefault();
        if (d is null || j?["ip"] is not int ip || appel is null || (await LireAsync(v3, "SELECT 1 AS n FROM pcol.Instance WHERE Id = @i", ("@i", ip))).Count == 0)
        { sortie.WriteLine($"Refuse : {idDemande} n'est pas une opposition validee dont le jeu contient l'injonction, l'instance au fond et l'audience (demandes-a-soi --judiciaires, avec sa demande IPSUIVI)."); return 2; }
        var jour = Convert.ToDateTime(d["DMND_DATE_VALIDATION"], CultureInfo.InvariantCulture).Date;
        var validee = Convert.ToDateTime(d["DMND_DATE_VALIDATION"], CultureInfo.InvariantCulture);
        // La demande du suivi, validee avec elle.
        var suivi = (await LireAsync(v2, """
            SELECT TOP (1) x.* FROM dbo.DEMANDE AS x JOIN dbo.DOSSIER_DEMANDE AS l ON l.DSSDM_ID_DMND = x.DMND_ID_DMND AND l.DSSDM_CODE_SEQUENCEUR = '2J' AND l.DSSDM_VALEUR_SEQUENCEUR = CONVERT(varchar(20), @i)
            WHERE x.DMND_CODE_PROSS = 'IPSUIVI' AND x.DMND_ETAT_DEMANDE = 'V' AND x.DMND_DATE_VALIDATION BETWEEN DATEADD(minute, -10, @v) AND DATEADD(minute, 10, @v) ORDER BY ABS(DATEDIFF(second, x.DMND_DATE_VALIDATION, @v))
            """, ("@i", ip), ("@v", validee))).SingleOrDefault();
        // La provision que l'agent a saisie : la derniere survenue au jour de l'opposition enrolee.
        var provision = (await LireAsync(v2, """
            SELECT TOP (1) EVNPR_ID_EVNPR AS n, EVNPR_CODE_EVE_PRO AS c, EVNPR_DATE AS le FROM dbo.EVENEMENT_PROCEDURE
            WHERE EVNPR_ID_INSTN = @i AND EVNPR_CODE_EVE_PRO IN ('IPCONSOPOS', 'ICONSOIP') AND EVNPR_SURVENU = 1 AND EVNPR_DATE <= @v ORDER BY EVNPR_DATE DESC, EVNPR_ID_EVNPR DESC
            """, ("@i", ip), ("@v", validee))).SingleOrDefault();
        if (provision?["le"] is not DateTime recue) { sortie.WriteLine($"Refuse : {idDemande}, aucune provision survenue sur l'injonction {ip}."); return 2; }

        // L'AVANT.
        await ExecuterSqlAsync(v3, """
            DECLARE @ailleurs int = (SELECT TOP (1) Id FROM pcol.Instance WHERE Id NOT IN (@i, @j) ORDER BY Id);
            UPDATE pcol.Instance SET IdInstancePrincipale = NULL WHERE IdInstancePrincipale = @i AND TypeAffaire = 'TIP1';
            UPDATE pcol.Evenement SET IdInstance = @ailleurs WHERE IdInstance = @i AND ISNULL(IdV2, 0) <> @p
              AND (DateEvenement > @v OR (EstSurvenu = 0 AND (TypeEvenement IN ('IPCONSOPOS', 'ICONSOIP') OR IdV2 > @p)));
            UPDATE pcol.Evenement SET IdInstance = @i, EstSurvenu = 0, EstDelaiExpire = 0, DateEvenement = NULL, DateMaximale = DATEADD(day, 10, CONVERT(date, GETDATE())) WHERE IdV2 = @p;
            UPDATE rcs.Demande SET EstEnCours = 0, Etat = CASE WHEN Etat IN ('W', 'I', 'N') THEN 'V' ELSE Etat END WHERE Id IN (SELECT IdDemande FROM rcs.DemandeObjet WHERE IdInstance IN (@i, @j));
            """, ("@i", ip), ("@j", j["j"]), ("@p", provision["n"]), ("@v", validee));
        await ExecuterSqlAsync(v3, """
            DECLARE @le date = DATEADD(day, 60, CONVERT(date, GETDATE()));
            WHILE EXISTS (SELECT 1 FROM pcol.Audience WHERE CONVERT(date, DateAudience) = @le AND Id <> @n) SET @le = DATEADD(day, 1, @le);
            UPDATE pcol.Audience SET DateAudience = @le, EstAudience = 1 WHERE Id = @n;
            """, ("@n", appel["n"]));
        var audience = (await LireAsync(v3, "SELECT DateAudience AS le FROM pcol.Audience WHERE Id = @n", ("@n", appel["n"]))).SingleOrDefault()?["le"];
        if (audience is null) { sortie.WriteLine($"Refuse : l'audience {appel["n"]} de {idDemande} n'est pas dans le jeu."); return 2; }

        var valeurs = new Dictionary<string, string>(StringComparer.Ordinal);
        void Saisir(string etape, string champ, string valeur) { if (valeur.Length > 0) valeurs[GesteEcran.Cle(etape, champ)] = valeur; }
        Saisir("Actes après l'ordonnance", "Provision", Decalee(recue, jour));
        Saisir("Audience", "Date", Convert.ToDateTime(audience, CultureInfo.InvariantCulture).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture));
        Saisir("Audience", "Type de classement", T(appel, "t"));
        Saisir("Audience", "H. appel", T(appel, "ha"));
        Saisir("Audience", "Commentaire pour l’audience (présent sur plumitif)", T(appel, "note"));
        // La facture : ses articles sont ceux que la V3 propose ; le client, celui que l'agent a laisse (la fiche ne propose pas l'impression de la facture).
        var facture = (await LireAsync(v2, "SELECT FACTU_ID_CLIEN FROM dbo.FACTURE WHERE FACTU_NUM_DEMANDE = @n", ("@n", d["DMND_NUM_DEMANDE"]))).FirstOrDefault();
        if (facture is null) Saisir("Facturation", "Facturer", "non");
        else
        {
            Saisir("Facturation", "Client à facturer", await ClientDuJeuAsync(v3, facture["FACTU_ID_CLIEN"], sortie));
        }
        await AvantOppositionAsync(v2, v3, d, ip, sortie);
        // Le titre a 0 % : l'agent a ouvert le tableau de facturation, qui relit les articles (ArticlesDataGridView.cs:513-517) -- ses articles sont alors saisis, tels qu'il les a laisses.
        var articles = await LireAsync(v2, "SELECT * FROM dbo.ARTICLE_UTILISE WHERE ARTUT_NUM_DEMANDE = @n ORDER BY ARTUT_ID_ARTUT", ("@n", d["DMND_NUM_DEMANDE"]));
        if (facture is not null && articles.Any(a => a["ARTUT_ID_TITRE_LIE"] is null or 0 && a["ARTUT_PRIX_UHT"] is null or 0m && a["ARTUT_TAUX_TVA"] is null or 0m or 0f or 0d))
        {
            Saisir("Facturation", "Articles", await ArticlesASaisirAsync(v3, articles, sortie));
            sortie.WriteLine("  saisi : les articles du tableau de facturation, que l'agent avait ouvert (titre a 0 %)");
        }
        var borne = (await LireAsync(v3, "SELECT ISNULL(MAX(DMND_ID_DMND), 0) AS d FROM {DEMANDE}")).Single()["d"];

        using var http = new HttpClient { BaseAddress = new Uri(adresse), Timeout = TimeSpan.FromMinutes(5) };
        http.DefaultRequestHeaders.Add("X-RigV3-Compte", jeu.Compte);
        var reponse = await http.PostAsJsonAsync(RoutesEcransGeneres.GestesPour(jeu.Greffe, "PROC_IPSUIVI"), new GesteEcran(TypeGeste.Enregistrer, [ip.ToString(CultureInfo.InvariantCulture)], valeurs), new JsonSerializerOptions(JsonSerializerDefaults.Web));
        var texte = System.Text.RegularExpressions.Regex.Unescape(await reponse.Content.ReadAsStringAsync());
        sortie.WriteLine($"OIPE {idDemande} (injonction {ip}, provision {T(provision, "c")}, validee le {jour:dd/MM/yyyy}) : {(int)reponse.StatusCode}");
        sortie.WriteLine("  " + (texte.Length > 700 ? texte[..700] + "…" : texte));
        if (!reponse.IsSuccessStatusCode) { sortie.WriteLine($"  OIPE {idDemande} : REFUSEE par la V3"); return 1; }
        var neuves = await LireAsync(v3, "SELECT * FROM {DEMANDE} WHERE DMND_ID_DMND > @n AND DMND_CODE_PROSS IN ('OIPE', 'IPSUIVI') ORDER BY DMND_ID_DMND", ("@n", borne));
        if (neuves.FirstOrDefault(n => T(n, "DMND_CODE_PROSS") == "OIPE") is not { } neuve) { sortie.WriteLine($"  OIPE {idDemande} : aucune opposition enrolee par la V3"); return 1; }

        using var excuses = await ExcuserAffaireAsync(v2, v3, d, jour, Convert.ToInt32(j["j"], CultureInfo.InvariantCulture));
        await ExcuserAuFondAsync(d, Convert.ToInt32(j["j"], CultureInfo.InvariantCulture));
        var ecarts = await ComparerTablesAsync(v2, v3, d, neuve, await TablesDuJourAsync(v2, d, Convert.ToInt32(j["j"], CultureInfo.InvariantCulture), jour, sortie), jour, sortie);
        // L'appel vise la meme audience ; l'instance est jointe a la meme injonction ; les evenements de l'enrolement (ceux du jour) ont les memes codes.
        var nee = (await LireAsync(v3, "SELECT i.Id AS j, i.IdInstancePrincipale AS ip, a.IdAudience AS n FROM pcol.Instance AS i LEFT JOIN pcol.AppelAffaire AS a ON a.IdInstance = i.Id AND a.NumeroOrdre = 1 WHERE i.IdAffaire = @a", ("@a", neuve["DMND_ID_AFFRE"]))).Single();
        void Meme2(string quoi, object? p, object? q) { if (T(new() { ["x"] = p }, "x") != T(new() { ["x"] = q }, "x")) { ecarts++; sortie.WriteLine($"  ECART {quoi} : V2 « {p} », V3 « {q} »"); } }
        Meme2("APPEL_AFFAIRE.APPAF_ID_ADNC", appel["n"], nee["n"]);
        Meme2("INSTANCE.INSTN_ID_INSTN_INSTANCE_PRINCIPA", ip, nee["ip"]);
        static async Task<string> EvenementsDuJour(SqlConnection cn, string requete, object? i, DateTime le) => string.Join(" ", (await LireAsync(cn, requete,
            ("@i", i), ("@j", le.Date))).Select(x => T(x, "c")));
        Meme2("EVENEMENT_PROCEDURE de l'instance au fond", await EvenementsDuJour(v2, "SELECT EVNPR_CODE_EVE_PRO AS c FROM dbo.EVENEMENT_PROCEDURE WHERE EVNPR_ID_INSTN = @i AND EVNPR_SURVENU = 1 AND CONVERT(date, EVNPR_DATE) = @j ORDER BY EVNPR_CODE_EVE_PRO", j["j"], jour),
            await EvenementsDuJour(v3, "SELECT TypeEvenement AS c FROM pcol.Evenement WHERE IdInstance = @i AND EstSurvenu = 1 AND DateEvenement = @j ORDER BY TypeEvenement", nee["j"], DateTime.Today));
        var survenue = (await LireAsync(v3, "SELECT EstSurvenu AS s, DateEvenement AS le FROM pcol.Evenement WHERE IdV2 = @p", ("@p", provision["n"]))).Single();
        Meme2("EVENEMENT_PROCEDURE de la provision", $"survenue J{(recue.Date - jour).Days}", survenue["s"] is true && survenue["le"] is DateTime sl ? $"survenue J{(sl.Date - DateTime.Today).Days}" : "attendue");
        ecarts += await ComparerEditionsAsync(v2, v3, d, neuve, jour, sortie);
        // Et la demande du suivi elle-meme.
        if (suivi is null) sortie.WriteLine("  IPSUIVI : la demande du suivi n'est pas dans la copie, non comparee");
        else if (neuves.FirstOrDefault(n => T(n, "DMND_CODE_PROSS") == "IPSUIVI") is not { } suivie) { ecarts++; sortie.WriteLine("  ECART IPSUIVI : la V3 n'a pas ecrit la demande du suivi"); }
        else
        {
            ecarts += await ComparerTablesAsync(v2, v3, suivi, suivie, [.. TablesOpposition.Take(3)], jour, sortie);
            ecarts += await ComparerEditionsAsync(v2, v3, suivi, suivie, jour, sortie);
        }
        sortie.WriteLine($"  OIPE {idDemande} : {ecarts} ecart(s)");
        return ecarts == 0 ? 0 : 4;
    }
}
