using System.Globalization;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.Data.SqlClient;
using RigV3.Contrats.EcransGeneres;

namespace RigV3.Repetition;

/// <summary>
/// REJOUER UNE VRAIE RADIATION OU MENTION D'OFFICE DE RIG v2 DANS LA V3 (lot 9 du plan-9ec7f16d, 23/12/2026), comme une modification (RejouerModification.cs) :
/// le jeu a soi porte le dossier d'APRES ; l'outil lui rend son etat d'AVANT (ni radie, ni cesse par elle, sa mention retiree, la ligne EDI_MOF en attente, son
/// chrono efface de l'evenement, un reglage cree depuis retire), joue le geste par la route du serveur, puis compare les lignes de l'action table par table.
/// Le dossier et ses etablissements ne sont compares que si rien n'est passe sur le dossier depuis : c'est dit sinon.
/// LA SAISIE rejouee est celle de RIG v2 : motif, date d'effet, cessation, fin d'emploi, actes, et ses « Sans ... » (une edition ou une annonce que l'agent n'a pas gardee).
/// Le texte de la mention est d'abord laisse vide -- la V3 doit ecrire celui de RIG v2 -- ; seul un texte que la V3 rend a completer est resaisi. Une radiation reclamee
/// est d'abord reclamee. Une ROF ou une MOF de la « Console des surveillances » (editions aux rangs 1, 2, 3) est dite telle : le registre est compare, pas ses editions.
/// « --serveur automatique » (lot 14 du plan-9ec7f16d) : une EDI_MOF ou EDI_ROF passe par le robot de 16 h (MentionsOfficeAutomatiques.cs) au lieu de l'ecran ; memes comparaisons.
/// </summary>
internal static partial class RejouerFormalite
{
    private const string UnPassage = "(SELECT PSSGC_ID_INFCF FROM {PASSAGE_CFE} WHERE PSSGC_ID_PSSCF IN (SELECT ACTRC_ID_PSSCF FROM {ACTION_RCS} WHERE ACTRC_ID_ACTRC = @a))";

    private static readonly Table[] TablesRadiation =
    [
        .. Tables.Where(t => t.Nom is "DEMANDE" or "DOSSIER_RCS" or "INSCRIT_PM" or "ACTION_RCS" or "EVENEMENT_RCS" or "INSCRIPTION_RCS" or "DEPOT_RCS" or "ACTE_DEPOSE" or "MENTION_OBSERVATION"
            or "OBSERVATION_RCS" or "BODACC" or "BODACC_RCS_XML" or "FACTURE" or "ARTICLE_UTILISE" or "LIGNE_EDITION"),
        Meme("PASSAGE_CFE", "PSSGC_ID_PSSCF IN " + De(UneAction, "ACTRC_ID_PSSCF"), "PSSGC_ID_PSSCF"),
        Meme("INFO_CFE", "INFCF_ID_INFCF IN " + UnPassage, "INFCF_ID_INFCF"),
        new("MENTION_SPECIAL", "MNTSP_JUGEMENT_EN_DATE_DU, MNTSP_DUREE_INTERDICTION FROM dbo.MENTION_SPECIAL JOIN dbo.MENTION_OBSERVATION ON MNTOB_ID_MNOBS = MNTSP_ID_MNOBS WHERE MNTOB_ID_ACTRC = @a",
            "DateJugement AS MNTSP_JUGEMENT_EN_DATE_DU, DureeInterdiction AS MNTSP_DUREE_INTERDICTION FROM rcs.Mention WHERE IdAction = @a AND DateJugement IS NOT NULL", "MNTSP_JUGEMENT_EN_DATE_DU"),
        // Les etablissements que l'action a fermes, et le compte des autres.
        Meme("ETABLISSEMENT", "ETBLS_ID_ACTRC_FIN = @a", "ETBLS_TYPE_ADRESSE, ETBLS_ID_ETBLS"),
    ];

    private static bool EstRadiation(string code) => code is "EDI_MOF" or "EDI_ROF" or "ROF" or "MOF" or "RY" || EstDemandee(code);

    private static bool EstDemandee(string code) => code is "RA1" or "RB1" or "RB2" or "RD1" or "RADAC";

    private static async Task<int> RadiationAsync(SqlConnection v2, SqlConnection v3, Dictionary<string, object?> d, int dossier, string code, string adresse, string greffe,
                                                  string compte, TextWriter sortie)
    {
        Task<List<Dictionary<string, object?>>> Q(string sql) => LireAsync(v2, sql, ("@s", dossier), ("@a", d["DMND_ID_ACTRC"]), ("@n", d["DMND_NUM_DEMANDE"]), ("@v", d["DMND_DATE_VALIDATION"]));
        var evenement = (await Q("SELECT * FROM dbo.EVENEMENT_RCS WHERE EVNRC_ID_ACTRC = @a ORDER BY EVNRC_NUM_ORDRE"))[0];
        var chrono = T((await Q("SELECT INSRC_NUM_CHRONO FROM dbo.INSCRIPTION_RCS WHERE INSRC_ID_INSRC = (SELECT ACTRC_ID_INSRC FROM dbo.ACTION_RCS WHERE ACTRC_ID_ACTRC = @a)")).Single(), "INSRC_NUM_CHRONO");
        var radie = code != "EDI_MOF" && code != "MOF";
        // Une formalite, ou un geste, passe sur le dossier apres celle-ci : son etat final n'est plus le sien.
        var suites = await SuitesAsync(v2, d);

        await RemettreAvantAsync(v2, v3, d, dossier, code);

        var geste = new GesteEcran(TypeGeste.Agir, [], new Dictionary<string, string>());
        var ecran = code is "EDI_MOF" or "EDI_ROF" ? "PROC_EDI_MOF" : code == "MOF" ? "PROC_MOF" : EstDemandee(code) ? "PROC_RADIATION" : "PROC_ROF";
        var texteV2 = "";
        var numero = "";
        var (reclamations, console) = (0, false);
        if (code is "EDI_MOF" or "EDI_ROF")
        {
            var ligne = (await LireAsync(v2, """
                SELECT TOP (1) m.EDIMOF_ID_EDIMOF, m.EDIMOF_ID_EVEPRO FROM dbo.EDI_MOF AS m JOIN dbo.DOSSIER_RCS AS s ON s.DSSRC_NUM_GESTION = m.EDIMOF_NUM_GESTION
                JOIN dbo.EVENEMENT_PROCEDURE AS e ON e.EVNPR_ID_EVNPR = m.EDIMOF_ID_EVEPRO
                WHERE s.DSSRC_ID_DSRCS = @s AND (e.EVNPR_NUM_CHRONO_MOF LIKE '%' + @c + '%' OR e.EVNPR_NUM_CHRONO_ROF LIKE '%' + @c + '%'
                      -- L'evenement n'a pas garde le chrono : la ligne que le robot a passee ce jour-la, si elle est seule sur le dossier.
                      OR CONVERT(date, m.EDIMOF_DATE_EXTRACTION) = CONVERT(date, @v) AND 1 = (SELECT COUNT(*) FROM dbo.EDI_MOF AS x WHERE x.EDIMOF_NUM_GESTION = m.EDIMOF_NUM_GESTION AND CONVERT(date, x.EDIMOF_DATE_EXTRACTION) = CONVERT(date, @v)))
                """, ("@s", dossier), ("@c", chrono), ("@v", d["DMND_DATE_VALIDATION"]))).SingleOrDefault();
            if (ligne is null) { sortie.WriteLine($"Refuse : aucune ligne EDI_MOF ne porte l'inscription {chrono} de la demande {d["DMND_ID_DMND"]}."); return 2; }
            // Les reglages EDIMOFROF_* sont nes apres (30/06/2026) : a la date de la formalite, RIG v2 ne les avait pas.
            await ExecuterSqlAsync(v3, """
                UPDATE v2.EDI_MOF SET EDIMOF_XML_GENERE = 0, EDIMOF_DATE_EXTRACTION = NULL,
                       EDIMOF_DATE_EFFET = CASE WHEN CONVERT(date, EDIMOF_DATE_EFFET) = CONVERT(date, @v) THEN CONVERT(date, GETDATE()) ELSE EDIMOF_DATE_EFFET END,
                       EDIMOF_DATE_JUGEMENT = CASE WHEN CONVERT(date, EDIMOF_DATE_JUGEMENT) = CONVERT(date, @v) THEN CONVERT(date, GETDATE()) ELSE EDIMOF_DATE_JUGEMENT END,
                       EDIMOF_TEXTE_MOF = REPLACE(EDIMOF_TEXTE_MOF, CONVERT(char(10), @v, 103), CONVERT(char(10), GETDATE(), 103)) WHERE EDIMOF_ID_EDIMOF = @m;
                UPDATE v2.EVENEMENT_PROCEDURE SET EVNPR_NUM_CHRONO_MOF = NULL, EVNPR_NUM_CHRONO_ROF = NULL WHERE EVNPR_ID_EVNPR = @e;
                DELETE FROM soc.Reglage WHERE Code LIKE 'EDIMOFROF[_]%' AND DateCreation > @v;
                -- La mention du code 4CMANDMOP etait JCHL du 15/07 au 04/08/2025 (438 formalites sur 438, RIG_DEV) ; elle est vide aujourd'hui, soit OBSPC.
                UPDATE v2.CODE_EVE_PRO SET R_CODEEVEPRO_CODE_MENTION = CASE WHEN @v >= '20250715' AND @v < '20250805' THEN 'JCHL' END WHERE R_CODEEVEPRO_VALEUR = '4CMANDMOP';
                """, ("@m", ligne["EDIMOF_ID_EDIMOF"]), ("@e", ligne["EDIMOF_ID_EVEPRO"]), ("@v", d["DMND_DATE_VALIDATION"]));
            geste = geste with { Ids = [T(ligne, "EDIMOF_ID_EDIMOF")], Nom = "Inscrire au registre" };
        }

        else
        {
            var editions = (await Q("SELECT RTRIM(LGEDT_CODE_MODELE_DOC) AS m, LGEDT_NUM_ORDRE AS r FROM dbo.LIGNE_EDITION WHERE LGEDT_ID_DMND = (SELECT DMND_ID_DMND FROM dbo.DEMANDE WHERE DMND_NUM_DEMANDE = @n)"))
                .Select(e => (Modele: T(e, "m"), Rang: T(e, "r"))).ToList();
            if (code == "ROF" && T(evenement, "EVNRC_CODE_EVENEMENT_RCS") != "ROSS" && editions.Any(e => e.Modele == "ROFRCSED_1_IMP" && e.Rang == "1") || code == "MOF" && !editions.Any(e => e.Modele == "KBISXML_1_PDF" && e.Rang == "3"))
            {
                sortie.WriteLine($"  la {code} {d["DMND_ID_DMND"]} vient de la console des surveillances (ses editions sont aux rangs 1, 2, 3), pas d'une saisie : ses editions ne sont pas comparees.");
                console = true;
            }
            var action = (await Q("SELECT * FROM dbo.ACTION_RCS WHERE ACTRC_ID_ACTRC = @a")).Single();
            var rcs = (await Q("SELECT * FROM dbo.DOSSIER_RCS WHERE DSSRC_ID_DSRCS = @s")).Single();
            var ferme = (await Q("SELECT * FROM dbo.ETABLISSEMENT WHERE ETBLS_ID_ACTRC_FIN = @a ORDER BY CASE ETBLS_TYPE_ADRESSE WHEN 'SPM' THEN 1 ELSE 0 END")).FirstOrDefault() ?? [];
            var motif = T(evenement, "EVNRC_CODE_EVENEMENT_RCS");
            var effet = evenement["EVNRC_DATE_EFFET"] as DateTime?;
            texteV2 = T((await Q("SELECT TOP (1) OBSRC_TEXTE_MENTION FROM dbo.MENTION_OBSERVATION JOIN dbo.OBSERVATION_RCS ON OBSRC_ID_OBSRC = MNTOB_ID_OBSRC WHERE MNTOB_ID_ACTRC = @a")).FirstOrDefault() ?? [], "OBSRC_TEXTE_MENTION")
                .Replace(_jourSource.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture), DateTime.Today.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture), StringComparison.Ordinal);
            // La cessation d'avant (une formalite anterieure l'a posee) reste ; sinon elle est de cette radiation : la date d'effet, ou celle que l'agent a saisie.
            var cessation = rcs["DSSRC_DATE_CESSATION"] as DateTime?;
            // Une cessation datee d'apres la formalite, une autre l'a posee depuis (6880921 : mention d'office du 14/11/2025, cessation au 31/12/2025).
            if (cessation?.Date > _jourSource) cessation = null;
            var anterieure = (await Q("SELECT TOP (1) 1 AS n FROM dbo.EVENEMENT_RCS JOIN dbo.ACTION_RCS ON ACTRC_ID_ACTRC = EVNRC_ID_ACTRC WHERE ACTRC_ID_DSRCS = @s AND ACTRC_ID_ACTRC < @a AND EVNRC_CODE_EVENEMENT_RCS LIKE 'CES%'")).Count > 0
                // Ou une formalite de dissolution l'a posee, un jour d'avant (6584170 : MB1 du 18/02/2025, radiation du 27).
                || rcs["DSSRC_DATE_FORMALITE_CESS"] is DateTime posee && posee.Date < _jourSource;
            var (etape, saisie) = (EstDemandee(code) ? "Radiation › " : "Formalité › ", new Dictionary<string, string>(StringComparer.Ordinal));
            if (!anterieure && (radie || motif == "CES40"))
                await ExecuterSqlAsync(v3, "UPDATE rcs.Dossier SET DateCessation = NULL, DateFormaliteCessation = NULL, EtatDossier = '1' WHERE Id = @s", ("@s", dossier));
            if (radie && T(rcs, "DSSRC_INPI_IO_ETAT").Length == 0) await ExecuterSqlAsync(v3, "UPDATE rcs.Dossier SET EtatInpi = NULL WHERE Id = @s", ("@s", dossier));
            saisie[etape + "Motif"] = motif;
            saisie[etape + "Date d'effet"] = Jour(effet);
            saisie[etape + "Date de cessation d'activité"] = anterieure || cessation?.Date == effet?.Date && (code == "MOF" || EstDemandee(code) && motif is not ("RTUPA" or "RAFU")) ? "" : Jour(cessation);
            if (motif == "RATSS" && (await Q("SELECT 1 AS n FROM dbo.ETABLISSEMENT WHERE ETBLS_ID_ACTRC_FIN = @a AND ETBLS_TYPE_ADRESSE = 'EPM'")).Count > 0) saisie[etape + "Établissement principal fermé aussi"] = "true";
            saisie[etape + "Fin de l'emploi de salariés"] = Jour(ferme.GetValueOrDefault("ETBLS_DATE_CES_EMPLOI_SALARIE"));
            string Sans(string modele) => editions.Any(e => e.Modele == modele) ? "" : "true";
            saisie["Éditions › Sans Kbis"] = Sans("KBISXML_1_PDF");
            if (EstDemandee(code))
            {
                saisie["Radiation › Devenir de l'établissement principal"] = T(ferme, "ETBLS_DESTINATION_ETBLS_CFE") switch { "S" => "Supprimé", "V" => "Vendu", "A" => "Autre", _ => "" };
                var assemblee = System.Text.RegularExpressions.Regex.Match(texteV2, @"Assemblée générale en date du (\d{2}/\d{2}/\d{4})");
                if (assemblee.Success) saisie["Radiation › Date de l'assemblée"] = Jour(DateTime.ParseExact(assemblee.Groups[1].Value, "dd/MM/yyyy", CultureInfo.InvariantCulture));
                saisie["Actes déposés › Actes déposés"] = Grille((await Q("SELECT * FROM dbo.ACTE_DEPOSE WHERE ACTDP_ID_DPTRC = (SELECT ACTRC_ID_DPTRC FROM dbo.ACTION_RCS WHERE ACTRC_ID_ACTRC = @a) ORDER BY ACTDP_NUM_ORDRE"))
                    .Select(a => new Dictionary<string, string> { ["Pièce"] = T(a, "ACTDP_ABREGE_PIECE"), ["Date de l'acte"] = JourFr(a["ACTDP_DATE"]) }).ToList());
                saisie["Éditions › Sans lettre d'envoi"] = Sans("EFORMA1_1_IMP");
                if (code is "RB1" or "RD1" && editions.Any(e => e.Modele == "ANOTIF_1_IMP")) saisie["Éditions › Notification à un autre greffe"] = "true";
                saisie["Éditions › Sans annonce BODACC"] = action["ACTRC_ID_BDCRC"] is null ? "true" : "";
                reclamations = Convert.ToInt32((await Q("SELECT ISNULL(MAX(ARTUT_QUANTITE), 0) AS n FROM dbo.ARTICLE_UTILISE WHERE ARTUT_NUM_DEMANDE = @n AND ARTUT_CODE_ARTICLE LIKE '%RCREJ'")).Single()["n"], CultureInfo.InvariantCulture);
                saisie["Facturation › Client à facturer"] = T((await LireAsync(v3, """
                    SELECT TOP (1) c.Abrege FROM rec.Client AS c WHERE c.Statut = 'A' AND c.Type = 'D' AND NULLIF(c.Abrege, '') IS NOT NULL
                      AND EXISTS (SELECT 1 FROM rec.ClientAdresse AS a WHERE a.IdClient = c.Id AND a.ParDefaut = 1) ORDER BY c.Id DESC
                    """)).Single(), "Abrege");
            }
            else
            {
                saisie["Éditions › Sans certificat"] = Sans(code == "MOF" ? "MOFRCSED_1_IMP" : "ROFRCSED_1_IMP");
                saisie["Éditions › Sans avis à l'INPI"] = Sans("AINPI_1_IMP");
                saisie["Éditions › Lettre au procureur"] = editions.Any(e => e.Modele.StartsWith("LPAROFED", StringComparison.Ordinal)) ? "true" : "";
                if (code != "RY") saisie["Dossier RCS › Numéro de gestion"] = T(rcs, "DSSRC_NUM_GESTION");
            }
            if (EstDemandee(code) || code == "RY")
            {
                numero = await PoserDemandeAsync(v3, d, code, dossier, new() { ["Demande reçue › Date d'arrivée"] = Jour(DateTime.Today - (_jourSource - ((DateTime)action["ACTRC_DATE_ARRIVEE"]!).Date)) });
                await ExecuterSqlAsync(v3, "UPDATE v2.DEMANDE SET DMND_ID_DSRCS = @s, DMND_DATE_CREATION = DATEADD(day, -@j, GETDATE()) WHERE DMND_NUM_DEMANDE = @n", ("@s", dossier), ("@n", numero),
                    ("@j", (_jourSource - Convert.ToDateTime(d["DMND_DATE_CREATION"], CultureInfo.InvariantCulture).Date).Days));
                saisie[code == "RY" ? "Dossier RCS › N° de la notification reçue" : "Demande reçue › N° de la demande"] = numero;
            }
            geste = new GesteEcran(TypeGeste.Creer, [], saisie.Where(v => v.Value.Length > 0).ToDictionary(v => v.Key, v => v.Value));
        }

        var automatique = adresse == Automatique;
        if (automatique && ecran != "PROC_EDI_MOF") { sortie.WriteLine($"Refuse : le robot de 16 h ne passe que les EDI_MOF et EDI_ROF, pas une {code}."); return 2; }
        using var http = new HttpClient { BaseAddress = new Uri(automatique ? "http://127.0.0.1" : adresse), Timeout = TimeSpan.FromMinutes(3) };
        http.DefaultRequestHeaders.Add("X-RigV3-Compte", compte);
        var debut = Convert.ToInt32((await LireAsync(v3, "SELECT ISNULL(MAX(DMND_ID_DMND), 0) AS n FROM v2.DEMANDE")).Single()["n"], CultureInfo.InvariantCulture);
        Task<HttpResponseMessage> Jouer(GesteEcran g) => automatique ? PasserAsync(v3, greffe, g.Ids[0]) : http.PostAsJsonAsync(RoutesEcransGeneres.GestesPour(greffe, ecran), g, new JsonSerializerOptions(JsonSerializerDefaults.Web));
        for (var n = 0; n < reclamations; n++)
        {
            var client = geste.Valeurs["Facturation › Client à facturer"];
            using var decision = await Jouer(geste with { Valeurs = new Dictionary<string, string> { ["Demande reçue › N° de la demande"] = numero, ["Réclamation ou refus › Décision"] = "Réclamer",
                ["Réclamation ou refus › Code du motif"] = "9LIB", ["Réclamation ou refus › Motif"] = "Pièce à compléter.", ["Facturation › Client à facturer"] = client } });
            sortie.WriteLine($"  reclamation d'abord : {(int)decision.StatusCode} {(decision.IsSuccessStatusCode ? "" : await decision.Content.ReadAsStringAsync())}");
            geste = geste with { Valeurs = new Dictionary<string, string>(geste.Valeurs) { ["Réclamation ou refus › Date de réception"] = Jour(DateTime.Today) } };
        }
        var reponse = await Jouer(geste);
        if (!reponse.IsSuccessStatusCode && (await reponse.Content.ReadAsStringAsync()).Contains("Complétez ce texte", StringComparison.Ordinal))
        {
            sortie.WriteLine("  texte de la mention a completer : resaisi comme RIG v2.");
            geste = geste with { Valeurs = new Dictionary<string, string>(geste.Valeurs) { [(EstDemandee(code) ? "Radiation" : "Formalité") + " › Texte de la mention"] = texteV2 } };
            reponse = await Jouer(geste);
        }
        sortie.WriteLine($"{code} {d["DMND_ID_DMND"]} ({T(evenement, "EVNRC_CODE_EVENEMENT_RCS")}) -> {ecran} : {(int)reponse.StatusCode}");
        sortie.WriteLine("  " + await reponse.Content.ReadAsStringAsync());
        var ecrite = (await LireAsync(v3, "SELECT TOP (1) * FROM v2.DEMANDE WHERE (DMND_ID_DMND > @i AND DMND_ID_DSRCS = @s AND DMND_CODE_PROSS = @c AND @n = '') OR DMND_NUM_DEMANDE = @n ORDER BY DMND_ID_DMND DESC",
            ("@i", debut), ("@s", dossier), ("@c", code), ("@n", numero))).SingleOrDefault();
        if (!reponse.IsSuccessStatusCode || ecrite is null || T(ecrite, "DMND_ETAT_DEMANDE") != "V") { sortie.WriteLine("  REFUSEE par la V3 : rien a comparer."); return 1; }

        return await ComparerRadiationAsync(v2, v3, d, ecrite, code, suites, console, geste.Ids.FirstOrDefault(), sortie);
    }

    /// <summary>Le jeu porte le dossier d'APRES la formalite : il revient a son etat d'avant (en tete).</summary>
    private static async Task RemettreAvantAsync(SqlConnection v2, SqlConnection v3, Dictionary<string, object?> d, int dossier, string code)
    {
        Task<List<Dictionary<string, object?>>> Q(string sql) => LireAsync(v2, sql, ("@s", dossier), ("@a", d["DMND_ID_ACTRC"]));
        var radie = code != "EDI_MOF" && code != "MOF";
        await ExecuterSqlAsync(v3, """
            -- Sa mention, et celles d'un rejeu precedent.
            DELETE FROM rcs.Mention WHERE IdAction = @a OR (IdDossier = @s AND DateMention >= CONVERT(date, GETDATE()));
            -- Une EDI_ROF ne ferme pas l'etablissement (663 sur 664) : ferme, il l'etait deja par une radiation anterieure (6742140, ROF de 2023), et il le reste.
            UPDATE rcs.Etablissement SET IdActionFermeture = NULL, Etat = CASE WHEN @ouvre = 1 THEN NULLIF(Etat, 'F') ELSE Etat END,
                   Destination = CASE WHEN @ouvre = 1 THEN NULL ELSE Destination END, DateFin = NULL,
                   TypeAdresse = CASE WHEN EstSupprime = 1 AND Ordre >= 100000 THEN CASE TypeAdresse WHEN 'ASM' THEN 'SPM' ELSE STUFF(TypeAdresse, 1, 1, '') END ELSE TypeAdresse END,
                   Ordre = CASE WHEN Ordre >= 100000 THEN Ordre - 100000 ELSE Ordre END, EstSupprime = 0
            WHERE IdActionFermeture = @a OR (@ouvre = 1 AND IdDossier = @s AND IdActionFermeture > @a AND ISNULL(IdActionOuverture, 0) <= @a) OR (IdDossier = @s AND DateFin >= CONVERT(date, GETDATE()));
            -- Un etablissement ne depuis (la reprise d'activite apres une cessation d'office) n'existait pas.
            IF @ouvre = 1 UPDATE rcs.Etablissement SET EstSupprime = 1 WHERE IdDossier = @s AND IdActionOuverture > @a;
            """, ("@s", dossier), ("@a", d["DMND_ID_ACTRC"]), ("@ouvre", code is "EDI_MOF" or "EDI_ROF" ? 0 : 1));
        // Le rang des mentions du dossier, relu dans RIG v2 : celles d'avant gardent le leur, celles d'apres n'existaient pas encore.
        var rangs = await Q("SELECT MNTOB_ID_MNOBS AS id, MNTOB_NUM_ORDRE AS n, CASE WHEN MNTOB_ID_MNOBS >= (SELECT MIN(x.MNTOB_ID_MNOBS) FROM dbo.MENTION_OBSERVATION AS x WHERE x.MNTOB_ID_ACTRC = @a) THEN 1 ELSE 0 END AS apres FROM dbo.MENTION_OBSERVATION WHERE MNTOB_ID_DSRCS = @s");
        foreach (var m in rangs) await ExecuterSqlAsync(v3, "UPDATE rcs.Mention SET Ordre = @n WHERE Id = @i", ("@n", T(m, "apres") == "1" ? 0 : m["n"]), ("@i", m["id"]));
        // Radie par elle, ou par une formalite passee depuis (10 des 20 mentions d'office tirees au sort) : il ne l'etait pas encore.
        var radiation = (await Q("SELECT DSSRC_DATE_RADIATION FROM dbo.DOSSIER_RCS WHERE DSSRC_ID_DSRCS = @s")).Single()["DSSRC_DATE_RADIATION"];
        if (radie || radiation is DateTime le && le.Date >= _jourSource) await ExecuterSqlAsync(v3, "UPDATE rcs.Dossier SET EtatDossier = CASE WHEN DateRadiation IS NULL THEN EtatDossier ELSE '1' END, DateRadiation = NULL WHERE Id = @s", ("@s", dossier));
    }

    /// <summary>Les lignes de l'action, table par table, des deux cotes ; 0 sans ecart, 4 sinon. <paramref name="console"/> : elle vient de la console des surveillances. <paramref name="ligneEdi"/> : la ligne EDI_MOF passee.</summary>
    private static async Task<int> ComparerRadiationAsync(SqlConnection v2, SqlConnection v3, Dictionary<string, object?> d, Dictionary<string, object?> ecrite, string code, List<FormaliteSuivante> suites,
                                                          bool console, string? ligneEdi, TextWriter sortie)
    {
        Task<List<Dictionary<string, object?>>> Q(string sql) => LireAsync(v2, sql, ("@a", d["DMND_ID_ACTRC"]), ("@v", d["DMND_DATE_VALIDATION"]));
        var (ecarts, nonComparees, vecus) = (0, new List<string>(), new List<string>());
        // Ce que la date de la formalite empeche de comparer, compte sur toutes les EDI_MOF et EDI_ROF de RIG_DEV depuis 2025 : RIG v2 ne pose l'etat d'envoi a l'INPI que
        // depuis le 21/10/2025 (aucune avant) ; sur l'inscription d'une mention, il l'a pose jusqu'au 03/02/2026, puis plus que pour MORAP, MORCE, MORDI, MORBE, MORBD
        // (ULT_INPI_MODOF, « fiche 371 »), la regle que la V3 reprend. Une radiation l'a toujours depuis le 21/10/2025.
        var valide = Convert.ToDateTime(d["DMND_DATE_VALIDATION"], CultureInfo.InvariantCulture);
        // Une demande de la console se nommait « ROFSURV - Radiation d'Office - X » jusqu'en 2026 ; RIG v2 a change ce nom, ses numeros et ses parametres depuis (PROC_ROFSURV.cs au 31/08/2026).
        var deLaConsole = T(d, "DMND_NOM").StartsWith("ROFSURV", StringComparison.Ordinal);
        if (deLaConsole) nonComparees.Add("DMND_NOM, DMND_LES_NUMEROS (RIG v2 les a changes depuis)");
        var office = code is "EDI_MOF" or "EDI_ROF" || deLaConsole;
        var sansInpi = office && valide < new DateTime(2025, 10, 21);
        var ancienneRegleInpi = code == "EDI_MOF" && valide < new DateTime(2026, 2, 4) || code == "MOF" && valide < new DateTime(2026, 2, 5);
        // Un agent a corrige la formalite ensuite (une autre demande sur la meme action) : la mention de RIG v2 n'est plus celle du robot. Le texte attendu est celui de la ligne qu'il a lue.
        var corrigee = office ? (await Q("SELECT TOP (1) DMND_ID_DMND, DMND_CODE_PROSS FROM dbo.DEMANDE WHERE DMND_ID_ACTRC = @a AND DMND_DATE_VALIDATION > @v ORDER BY DMND_ID_DMND")).FirstOrDefault() : null;
        if (ligneEdi is null) corrigee = null;
        var (articlesDe, facturesDe) = (TablesRadiation.Single(t => t.Nom == "ARTICLE_UTILISE"), TablesRadiation.Single(t => t.Nom == "FACTURE"));
        var (articlesV2, articlesV3) = (await LignesAsync(v2, articlesDe.V2, articlesDe.Ordre, d), await LignesAsync(v3, articlesDe.V3, articlesDe.Ordre, ecrite));
        var (facturesV2, facturesV3) = (await LignesAsync(v2, facturesDe.V2, facturesDe.Ordre, d), await LignesAsync(v3, facturesDe.V3, facturesDe.Ordre, ecrite));
        await AuTarifAsync(v2, articlesV2, facturesV2, _jourSource, vraie: true);
        await AuTarifAsync(v2, articlesV3, facturesV3, DateTime.Today, vraie: false);
        if (RetirerAffranchissement(articlesV2)) nonComparees.Add("l'affranchissement 801 des reclamations, que RIG v2 ne facture plus depuis juillet 2025");
        foreach (var t in TablesRadiation)
        {
            // Le passage au centre de formalites d'une demande de l'INPI est cree avec elle, par le flux qui la recoit : la demande posee ici n'en a pas.
            if (t.Nom is "PASSAGE_CFE" or "INFO_CFE" && EstDemandee(code)) { nonComparees.Add($"{t.Nom} (arrive avec la demande)"); continue; }
            // RIG v2 fermait l'etablissement referent a chaque radiation de la console ; depuis sa livraison du 11/08/2026 (fa604777a), pour une mention d'office seulement. La V3 suit la regle d'aujourd'hui.
            if (t.Nom == "ETABLISSEMENT" && console && code == "ROF") { nonComparees.Add("ETABLISSEMENT (RIG v2 ne le ferme plus depuis le 11/08/2026)"); continue; }
            if (t.Nom == "LIGNE_EDITION" && console) { nonComparees.Add("LIGNE_EDITION (celles de la console)"); continue; }
            var (avant, apres) = t.Nom == "ARTICLE_UTILISE" ? (articlesV2, articlesV3) : t.Nom == "FACTURE" ? (facturesV2, facturesV3) : (await LignesAsync(v2, t.V2, t.Ordre, d), await LignesAsync(v3, t.V3, t.Ordre, ecrite));
            if (avant.Count != apres.Count) { ecarts++; sortie.WriteLine($"  ECART {t.Nom} : {avant.Count} ligne(s) en V2, {apres.Count} en V3"); }
            for (var i = 0; i < Math.Min(avant.Count, apres.Count); i++)
            {
                if (corrigee is not null && t.Nom == "OBSERVATION_RCS")
                {
                    var lu = T((await LireAsync(v2, "SELECT EDIMOF_TEXTE_MOF AS t FROM dbo.EDI_MOF WHERE EDIMOF_ID_EDIMOF = @m", ("@m", ligneEdi))).Single(), "t");
                    avant[i]["OBSRC_TEXTE_MENTION"] = (code == "EDI_ROF" ? "Radiation suite au " : "") + lu.ReplaceLineEndings("\r\n");
                    nonComparees.Add($"la mention de RIG v2, corrigee par la demande {T(corrigee, "DMND_ID_DMND")} ({T(corrigee, "DMND_CODE_PROSS")}) : le texte est compare a celui que le robot a lu");
                }
                foreach (var colonne in avant[i].Keys.Where(c => apres[i].ContainsKey(c) && !Ignoree(c) && !(EstDemandee(code) && c.StartsWith("DMND_LIBELLE", StringComparison.Ordinal)) && !SignatureDuGreffe(c, apres[i]) && !(deLaConsole && c is "DMND_NOM" or "DMND_LES_NUMEROS" or "DMND_TEXTE_PARAMETRE")))
                {
                    var (x, y) = (await NormaliserAsync(v2, "dbo", colonne, avant[i][colonne], _jourSource), await NormaliserAsync(v3, "v3", colonne, apres[i][colonne], DateTime.Today));
                    if (colonne == "DSSRC_INPI_IO_ETAT" && sansInpi || colonne == "INSRC_INPI_IO_ETAT" && (sansInpi || ancienneRegleInpi)) { nonComparees.Add($"{colonne} (V2 « {x} », V3 « {y} » : regle de RIG v2 posterieure)"); continue; }
                    // Un numero de liaison se compare a la forme ; un envoi a l'INPI, a son depart (le service de RIG v2 l'a envoye depuis).
                    if (colonne.EndsWith("NUM_LIAISON", StringComparison.Ordinal)) (x, y) = (Forme(x), Forme(y));
                    if (colonne.EndsWith("INPI_IO_ETAT", StringComparison.Ordinal)) (x, y) = (x == "Envoye" ? "AEnvoyer" : x, y == "Envoye" ? "AEnvoyer" : y);
                    // La date du centre de formalites est celle de l'arrivee : comptee du jour de la validation.
                    if (colonne == "PSSGC_DATE_CFE" && avant[i][colonne] is DateTime cfeV2 && apres[i][colonne] is DateTime cfeV3) (x, y) = ($"JOUR-{(_jourSource - cfeV2.Date).Days}", $"JOUR-{(DateTime.Today - cfeV3.Date).Days}");
                    // Le generateur VB6 laisse deux blancs dans un texte de mention (« commerce  à compter ») : la V3 en ecrit un.
                    if (string.Equals(Blancs(x), Blancs(y), StringComparison.OrdinalIgnoreCase)) continue;
                    if (Vecu(t.Nom, colonne, suites) is { } cause) { vecus.Add($"{t.Nom}[{i + 1}].{colonne} : V2 « {x} », V3 « {y} » [{cause}]"); continue; }
                    ecarts++;
                    sortie.WriteLine($"  ECART {t.Nom}[{i + 1}].{colonne} : V2 « {x} », V3 « {y} »");
                }
            }
            if (avant.Count > 0) sortie.WriteLine($"  {t.Nom} : {avant.Count} ligne(s) comparee(s)");
        }
        foreach (var vecu in vecus) sortie.WriteLine($"  VECU {vecu}");
        if (nonComparees.Count > 0) sortie.WriteLine($"  NON COMPARE : {string.Join(", ", nonComparees)}");
        sortie.WriteLine($"  {code} {d["DMND_ID_DMND"]} : {ecarts} ecart(s)");
        return ecarts == 0 ? 0 : 4;
    }

    internal const string Automatique = "automatique";

    /// <summary>Le robot de 16 h, a 16 h 05 aujourd'hui, sur le jeu : son planificateur doit la dire due, il la passe, puis plus rien n'est du. Les autres lignes en attente du jeu sont closes d'abord.</summary>
    private static async Task<HttpResponseMessage> PasserAsync(SqlConnection v3, string greffe, string ligne)
    {
        await ExecuterSqlAsync(v3, "UPDATE v2.EDI_MOF SET EDIMOF_XML_GENERE = 1 WHERE EDIMOF_ID_EDIMOF <> @m AND ISNULL(EDIMOF_XML_GENERE, 0) = 0", ("@m", int.Parse(ligne, CultureInfo.InvariantCulture)));
        await using var bases = await RobotDesMentions.OuvrirAsync(v3.Database, greffe);
        var (due, erreurs, encore) = await bases.PasserAsync();
        var texte = $"robot de 16 h : {(due ? "due" : "PAS due")} a 16 h 05 ; {(erreurs.Count == 0 ? "inscrite" : string.Join(" ; ", erreurs))} ; {(encore ? "ENCORE due" : "plus rien n'est du")}";
        return new HttpResponseMessage(due && erreurs.Count == 0 && !encore ? System.Net.HttpStatusCode.OK : System.Net.HttpStatusCode.UnprocessableEntity) { Content = new StringContent(texte) };
    }

    /// <summary>Et l'apostrophe : RO442 l'ecrivait courbe (32 mentions sur 32 depuis juin 2024), le texte par defaut de CODE_MENTION, que la V3 reprend, l'a droite dans la copie de mars 2026.</summary>
    private static string Blancs(string texte) => System.Text.RegularExpressions.Regex.Replace(texte, " {2,}", " ").Replace('\u2019', '\'');

    private static string Forme(string numero) => string.Concat(numero.Select(c => char.IsAsciiDigit(c) ? '9' : c));

    /// <summary>Le greffe signataire et son adresse : la copie de RIG_DEV est celle du greffe 9995 (« Immatriculation à l'étranger »), pas de celui qui a valide.</summary>
    private static bool SignatureDuGreffe(string colonne, Dictionary<string, object?> ligne) =>
        colonne is "INFCF_SIGNATAIRE" or "INFCF_ID_ADRBS_SIGNATAIRE" or "INFCF_DENOMINATION_CORRESPONDANCE" or "INFCF_ID_ADRBS_CORRESPONDANCE" && T(ligne, "INFCF_SIGNATAIRE").StartsWith("Immatriculation", StringComparison.Ordinal)
        // La console signe du greffe de la base : « GTC DEV » dans RIG_DEV.
        || colonne is "INFCF_SIGNATAIRE" or "INFCF_ID_ADRBS_SIGNATAIRE" && T(ligne, "INFCF_SIGNATAIRE") == "GTC DEV";
}
