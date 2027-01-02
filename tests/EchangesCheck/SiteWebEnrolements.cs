using System.Globalization;
using System.Text.RegularExpressions;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Logging.Abstractions;
using RigV3.Bancs;
using RigV3.Base;
using RigV3.Contrats.EcransGeneres;
using RigV3.Contrats.EcransMain;
using RigV3.Serveur.Import;
using RigV3.Serveur.Numerotation.Compteur;
using RigV3.Serveur.Socle.Comptes;
using RigV3.Serveur.Socle.EcransGeneres;
using RigV3.Serveur.Socle.EcransMain;
using RigV3.Serveur.Socle.Echanges;

// Section « ECHANGES JUDICIAIRES », L'ENROLEMENT PAR LE SITE WEB (Serveur\Socle\Echanges\SiteWebEnrolements.cs), lot 30 du plan-9ec7f16d :
//   vingt enrolements du site valides dans RIG v2 depuis 2025 (WEB_DEMANDE, type RASS), tires au sort (« --judiciaire site 1000 » : tous). La base du site (WWW_GTC) n'est pas sur le serveur de developpement : le chemin
//   inverse, comme pour ses commandes (Infogreffe.cs, SiteWebAsync). Chaque affaire est defaite en lignes du site dans une base jetable ; la V3 les prend, ouvre la demande, l'agent accepte ;
//   l'affaire est comparee a celle de RIG v2. NON PROUVE ICI : le nom exact que l'avocat a tape quand il n'a pas donne de SIREN -- RIG v2 ne le garde pas ; le banc le relit dans la partie.
internal static partial class BancJudiciaire
{
    private static async Task EnrolementsSiteAsync(Banc b, Action<bool, string> exigerBrut, int nombre)
    {
        void Exiger(bool ok, string quoi) => exigerBrut(ok, "Enrôlement par le site : " + quoi);
        static string V(object? v) => v switch { null or DBNull => "", DateTime d => d.ToString("s", CultureInfo.InvariantCulture), decimal m => m.ToString("0.00", CultureInfo.InvariantCulture), _ => Convert.ToString(v, CultureInfo.InvariantCulture)!.Trim() };
        const string depuis = "FROM WEB_DEMANDE w JOIN INSTANCE i ON i.INSTN_ID_INSTN = w.WDMND_ID_INSTN WHERE w.WDMND_DATE >= '" + Depuis + "' AND w.WDMND_TYPE_DEMANDE_WEB = 'RASS'";
        var tous = Convert.ToInt32((await Lire(b.Rig, "SELECT COUNT(*) n " + depuis))[0]["n"], CultureInfo.InvariantCulture);
        var tires = await Lire(b.Rig, $"""
            SELECT TOP ({nombre}) w.WDMND_ID_WEB web, w.WDMND_DATE le, w.WDMND_ADRESSE_MAIL mail, w.WDMND_ETAT etat, i.*, (SELECT TOP (1) DMND_NUM_DEMANDE FROM DEMANDE WHERE DMND_ID_AFFRE = i.INSTN_ID_AFFRE AND DMND_CODE_PROSS = 'ETA_WEB' ORDER BY DMND_ID_DMND) num
            {depuis} ORDER BY HASHBYTES('SHA2_256', CONCAT('lot30', w.WDMND_ID_WDMND))
            """);
        var attendu = Math.Min(nombre, tous);
        var ids = string.Join(",", tires.Select(t => t["INSTN_ID_INSTN"]));
        var parties = await Lire(b.Rig, $"SELECT * FROM PARTIE WHERE PRT_ID_INSTN IN ({ids}) AND PRT_QUALIF_PARTIE IN ('D', 'F') ORDER BY PRT_ID_INSTN, PRT_QUALIF_PARTIE, PRT_NUM_ORDRE");
        await PreparerSiteAsync(b, string.Join(",", parties.Where(p => V(p["PRT_SIREN"]).Length == 9).Select(p => $"'{V(p["PRT_SIREN"])}'").Prepend("''")));
        await using var baseSite = await BaseJetable.CreerAsync("EnrolementsSite");
        await using var site = new SqlConnection(baseSite.Connexion);
        await site.OpenAsync();
        await Lire(site, """
            CREATE TABLE AVOCAT_PARAMETRAGE (PARAM varchar(50), VALEUR varchar(200)); INSERT INTO AVOCAT_PARAMETRAGE VALUES ('Actif', '1'), ('ETAT_DEMANDE', 'A'), ('CODE_CHEF_DEMANDE', 'WEB');
            CREATE TABLE UTILISATEUR (ID numeric(18,0), Mail varchar(100));
            CREATE TABLE AVOCAT_ASSIGNATION (IDAssignation numeric(18,0), Date_Assignation datetime, Nature_Affaire varchar(250), IDTypeAssignation numeric(18,0), IDAudience varchar(50), Date_Demande datetime, IDUtilisateur numeric(18,0), Traite bit, EtapesCompletes int, Num_Role_Princ varchar(11));
            CREATE TABLE AVOCAT_TYPE_ASSIGNATION (IDTypeAssignation numeric(18,0), CodeAffaire varchar(10), Audience_Type_Classement varchar(50), Type_Demande_Web varchar(50), Code_Acte varchar(50)); INSERT INTO AVOCAT_TYPE_ASSIGNATION VALUES (1, 'RDI1WEB', 'REF', 'RASS', 'ASS');
            CREATE TABLE AVOCAT_ACTEURS (IDActeur numeric(18,0) IDENTITY, Type_Acteur varchar(50), Civilite varchar(20), Prenom varchar(50), Nom varchar(150), Denomination varchar(512), IDAdresseRig varchar(50), Suite_Adresse varchar(50), BoitePostale varchar(50), Cedex varchar(50), IDAssignation numeric(18,0), SIREN varchar(10), Mode_Presentation varchar(3), AbregeRIG varchar(16));
            CREATE TABLE AVOCAT_MANDATAIRES (IDRigMandataire varchar(50), Type_Mandataire varchar(50), IDActeur numeric(18,0));
            """);
        var pdfs = Directory.CreateDirectory(Path.Combine(b.Dossier, "site")).FullName;
        foreach (var t in tires)
        {
            var (web, n) = ((int)t["web"]!, t["INSTN_ID_INSTN"]);
            var audience = (await Lire(b.Rig, "SELECT APPAF_ID_ADNC a FROM APPEL_AFFAIRE WHERE APPAF_ID_INSTN = @n AND APPAF_NUM_ORDRE = 1", ("@n", n)))[0]["a"];
            await Lire(site, "INSERT INTO UTILISATEUR VALUES (@id, @mail); INSERT INTO AVOCAT_ASSIGNATION VALUES (@id, @acte, @nature, 1, @aud, @le, @id, 0, 5, NULL);", ("@id", web), ("@mail", t["mail"]), ("@acte", t["INSTN_DATE_ACTE"]), ("@nature", t["INSTN_NATURE_AFFAIRE"]), ("@aud", V(audience)), ("@le", t["le"]));
            foreach (var p in parties.Where(p => Equals(p["PRT_ID_INSTN"], n)))
            {
                var (nom, morale, siren, abrege) = (V(p["PRT_DESIGNATION"]), V(p["PRT_CIVILITE"]) == "PM", V(p["PRT_SIREN"]), V(p["PRT_ABREGE"]));
                // Ce que l'avocat a tape : sans l'article que le greffe ajoute ; un SIREN ou un abrege suffit au greffe, le banc ne donne alors pas le nom.
                var tape = siren.Length > 0 || abrege.Length > 0 ? "NOM DU SITE" : Regex.Replace(nom, "^(la soci[ée]t[ée] |la |l')", "", RegexOptions.IgnoreCase);
                var acteur = (await Lire(site, """
                    INSERT INTO AVOCAT_ACTEURS (Type_Acteur, Civilite, Nom, Denomination, IDAdresseRig, IDAssignation, SIREN, AbregeRIG) OUTPUT inserted.IDActeur i VALUES (@t, @civ, @nom, @den, @adr, @a, @siren, @ab)
                    """, ("@t", V(p["PRT_QUALIF_PARTIE"]) == "D" ? "Demandeur" : "Defendeur"), ("@civ", V(p["PRT_CIVILITE"])), ("@nom", morale ? null : nom), ("@den", morale ? tape : null), ("@adr", siren.Length > 0 ? null : V(p["PRT_ID_ADRBS"])), ("@a", web), ("@siren", siren), ("@ab", abrege)))[0]["i"];
                if (p["PRT_QUALIF_PARTIE"] is "D" && p["PRT_ID_MNDTR_POS"] is int m) await Lire(site, "INSERT INTO AVOCAT_MANDATAIRES VALUES (@m, 'Postulant', @a)", ("@m", m), ("@a", acteur));
            }
            await File.WriteAllBytesAsync(Path.Combine(Directory.CreateDirectory(Path.Combine(pdfs, Greffe, web.ToString("000000", CultureInfo.InvariantCulture))).FullName, "assignation.pdf"), PdfFabrique);
        }

        // --- Prendre : tout, une fois ; une panne avant la marque du site ne prend pas deux fois.
        var numeros = new DistributeurNumeros();
        var (pris, erreurs) = await EnrolementsSiteWeb.PrendreAsync(site, b.Greffe, b.Commune, Greffe, pdfs, DateTime.Now, default);
        await Lire(site, "UPDATE AVOCAT_ASSIGNATION SET Traite = 0 WHERE IDAssignation = @i", ("@i", tires[0]["web"]));
        var (encore, _) = await EnrolementsSiteWeb.PrendreAsync(site, b.Greffe, b.Commune, Greffe, pdfs, DateTime.Now, default);
        Exiger(tires.Count == attendu && pris == attendu && encore == 0 && erreurs.Count == 0 && (await EnrolementsSiteWeb.APrendreAsync(site, default)).Count == 0, $"{pris}/{tires.Count} assignations prises sur le site (sur {tous} enrôlements depuis 2025), aucune deux fois{(erreurs.Count == 0 ? "" : " ; " + erreurs[0])}");
        var (ouverts, refusOuverture) = await EnrolementsSiteWeb.IntegrerAsync(b.Commune, b.Greffe, Greffe, numeros, () => DateTime.Now, default);
        Exiger(ouverts == attendu && refusOuverture.Count == 0, $"{ouverts}/{pris} demandes ouvertes au greffe{(refusOuverture.Count == 0 ? "" : " ; " + refusOuverture[0])}");
        var liste = await LectureConsultationJud.LireAsync(b.Greffe, default);
        Exiger(liste.Lignes.Count(l => l.EtatTraitement == "En attente") == attendu, $"« Consultation judiciaire » les montre toutes, en attente ({liste.Total})");
        var anomalies = 0;
        foreach (var l in liste.Lignes) if ((await LectureConsultationJud.LireXmlAsync(b.Greffe, l.Id, default)).Anomalies is not "") anomalies++;
        Exiger(anomalies == 0, $"aucune anomalie sur ces enrôlements, que RIG v2 a validés ({anomalies})");

        // --- Accepter, le jour ou l'agent de RIG v2 l'a fait.
        async Task<IssueGeste> Accepter(int id, DateTime le, params (string Champ, string Valeur)[] saisies)
        {
            await using var tx = (SqlTransaction)await b.Greffe.BeginTransactionAsync();
            var geste = new GesteEnCours(b.Greffe, tx, new GesteEcran(TypeGeste.Enregistrer, [id.ToString(CultureInfo.InvariantCulture)], saisies.ToDictionary(s => GesteEcran.Cle(TraitementEnrolement.Section, s.Champ), s => s.Valeur)),
                new Appelant(0, "amiservice", "amiservice", false, false, false), le, numeros);
            var issue = await EcritureConsultationJud.JouerAsync(geste, (i, ct) => AvocatsAcceptation.PiecesRecuesAsync(b.Commune, Greffe, i, ct), NullLogger.Instance, default);
            if (issue is IssueGeste.Fait) await tx.CommitAsync(); else await tx.RollbackAsync();
            return issue;
        }
        // Ce que RIG v2 a ecrit APRES l'enrolement, ou que l'agent a retouche : verifie dans RIG_DEV le 25/12/2026 sur les 420, compte a part.
        static string? Excuse(string champ, object? v2, object? v3) => champ switch
        {
            "PRT_DATE_ACTE" when v2 is null or DBNull => "date d'acte que RIG v2 pose au premier enregistrement suivant (Instance.cs:3956)",
            "ARTUT_PRIX_UHT" or "ARTUT_MONTANT_TTC" when V(v2) != "0.00" && V(v3) != "0.00" => "tarif du 03/03/2026 changé depuis au greffe",
            "PRT_ID_MNDTR_POS" when v3 is null or DBNull => "avocat constitué après l'enrôlement",
            "PRT_DESIGNATION" or "INSTN_NOM_COURANT" when CultureInfo.InvariantCulture.CompareInfo.Compare(V(v2), V(v3), CompareOptions.IgnoreCase | CompareOptions.IgnoreNonSpace) == 0 => "« SOCIETE » sans accent, retouche de l'agent",
            _ => null,
        };
        var (excusees, raisons) = (0, new SortedDictionary<string, int>(StringComparer.Ordinal));
        var (acceptes, champs, identiques, exacts, refus, ecarts, details) = (0, 0, 0, 0, new List<string>(), new SortedDictionary<string, int>(StringComparer.Ordinal), new List<string>());
        var premier = 0;
        foreach (var t in tires)
        {
            var (web, le) = ((int)t["web"]!, (DateTime)t["le"]!);
            var id = (int)(await Lire(b.Greffe, "SELECT RPJCE_ID_RPJCE i FROM jeu.EnrolementRecuV2 WHERE RPJCE_REFERENCE_DEMANDE = @w", ("@w", V(web))))[0]["i"]!;
            if (premier == 0) premier = id;
            var issue = await Accepter(id, le, (TraitementEnrolement.Etat, "A"));
            if (issue is not IssueGeste.Fait) { refus.Add($"{web} : {(issue as IssueGeste.Refus)?.Motif}"); continue; }
            acceptes++;
            var n = (await Lire(b.Greffe, "SELECT RPJCE_ID_INSTN n, DMND_NUM_DEMANDE num FROM jeu.EnrolementRecuV2 JOIN jeu.DemandeV2 ON DMND_ID_DMND = RPJCE_ID_DMND WHERE RPJCE_ID_RPJCE = @i AND RPJCE_ETAT = '10' AND RPJCE_ETAT_TRAITEMENT_RIG = 'A'", ("@i", id)))[0];
            var memes = true;
            var siennes = new SortedSet<string>(StringComparer.Ordinal);
            foreach (var (quoi, v2, v3) in new (string, string, string)[]
            {
                ("affaire", Affaire("dbo.INSTANCE"), Affaire("jeu.InstanceV2")), ("partie", PartiesDe("dbo.PARTIE"), PartiesDe("jeu.PartieNommeeV2")),
                ("audience", "SELECT APPAF_ID_ADNC a, APPAF_TYPE_CLASSEMENT c, APPAF_HEURE_APPEL h FROM APPEL_AFFAIRE WHERE APPAF_ID_INSTN = @n AND APPAF_NUM_ORDRE = 1", "SELECT IdAudience a, TypeClassement c, HeureAppel h FROM pcol.AppelAffaire WHERE IdInstance = @n AND NumeroOrdre = 1"),
                ("chef de demande", Chef("dbo.CHEF_DEMANDE"), Chef("jeu.ChefDemandeV2")),
                ("demande du site", Web("dbo.WEB_DEMANDE"), Web("jeu.DemandeSiteWebV2")),
                ("événement", "SELECT EVNPR_CODE_EVE_PRO, EVNPR_DATE, EVNPR_SURVENU, EVNPR_AVEC_PIECE_NUMERISE, EVNPR_NATURE_DOC_GED, EVNPR_TYPE_DEPOSANT_GED, EVNPR_ID_DEPOSANT_GED FROM EVENEMENT_PROCEDURE WHERE EVNPR_ID_INSTN = @n AND EVNPR_NUM_ORDRE = 1",
                    "SELECT EVNPR_CODE_EVE_PRO, EVNPR_DATE, EVNPR_SURVENU, EVNPR_AVEC_PIECE_NUMERISE, EVNPR_NATURE_DOC_GED, EVNPR_TYPE_DEPOSANT_GED, EVNPR_ID_DEPOSANT_GED FROM jeu.EvenementV2 WHERE EVNPR_ID_INSTN = @n AND EVNPR_NUM_ORDRE = 1"),
                ("article", "SELECT ARTUT_CODE_ARTICLE, ARTUT_QUANTITE, ARTUT_PRIX_UHT, ARTUT_MONTANT_TTC, ARTUT_ID_CLIEN FROM ARTICLE_UTILISE WHERE ARTUT_NUM_DEMANDE = @d ORDER BY ARTUT_CODE_ARTICLE, ARTUT_ID_ARTUT",
                    "SELECT ARTUT_CODE_ARTICLE, ARTUT_QUANTITE, ARTUT_PRIX_UHT, ARTUT_MONTANT_TTC, ARTUT_ID_CLIEN FROM jeu.LigneFactureV2 WHERE ARTUT_NUM_DEMANDE = @d ORDER BY ARTUT_CODE_ARTICLE, ARTUT_ID_ARTUT"),
            })
            {
                var (attendues, ecrites) = (await Lire(b.Rig, v2, ("@n", t["INSTN_ID_INSTN"]), ("@d", t["num"])), await Lire(b.Greffe, v3, ("@n", n["n"]), ("@d", n["num"])));
                if (attendues.Count != ecrites.Count) { memes = false; ecarts[quoi + " : nombre"] = ecarts.GetValueOrDefault(quoi + " : nombre") + 1; details.Add($"{web} {quoi} : {attendues.Count} dans RIG v2, {ecrites.Count} dans la V3"); }
                for (var k = 0; k < Math.Min(attendues.Count, ecrites.Count); k++)
                    foreach (var c in attendues[k].Keys)
                    {
                        champs++;
                        if (V(attendues[k][c]).Equals(V(ecrites[k][c]), StringComparison.OrdinalIgnoreCase)) { identiques++; continue; }
                        if (Excuse(c, attendues[k][c], ecrites[k][c]) is { } raison) { siennes.Add(raison); continue; }
                        memes = false;
                        ecarts[$"{quoi} : {c}"] = ecarts.GetValueOrDefault($"{quoi} : {c}") + 1;
                        details.Add($"{web} {quoi} {k + 1} {c}" + (Environment.GetEnvironmentVariable("RIGV3_BANC_VALEURS") == "1" ? $" : « {V(attendues[k][c])} » / « {V(ecrites[k][c])} »" : ""));
                    }
            }
            if (memes && siennes.Count == 0) exacts++;
            if (memes && siennes.Count > 0) excusees++;
            foreach (var s in siennes) raisons[s] = raisons.GetValueOrDefault(s) + 1;
        }
        foreach (var d in details.Take(Math.Max(60, nombre))) Console.WriteLine("       " + d);
        Exiger(acceptes == attendu, $"{acceptes}/{tires.Count} acceptés{(refus.Count == 0 ? "" : " ; " + refus[0])}");
        Exiger(champs > 0 && exacts + excusees >= acceptes * 0.9, $"{exacts}/{acceptes} affaires comme RIG v2, {identiques}/{champs} champs{(raisons.Count == 0 ? "" : $" ; {excusees} de plus, excusées : " + string.Join(", ", raisons.Select(e => $"{e.Key} ×{e.Value}")))}{(ecarts.Count == 0 ? "" : " ; écarts : " + string.Join(", ", ecarts.Select(e => $"{e.Key} ×{e.Value}")))}");
        var pieces = (int)(await Lire(b.Greffe, "SELECT COUNT(*) n FROM v2.VIDIGED_INDEX JOIN jeu.EvenementV2 ON EVNPR_ID_EVNPR = VGIDX_ID_EVNPR WHERE VGIDX_NB_PAGES = 1"))[0]["n"]!;
        Exiger(pieces == acceptes, $"{pieces}/{acceptes} assignations classées au dossier numérique (RIG v2 les laissait dans le dossier du site)");

        // --- La confirmation : aux mots de RIG v2, a l'avocat, et seulement pour un enrolement accepte du site.
        await Lire(b.Greffe, "UPDATE ref.InformationGreffe SET SiteLocal = 'http://www.greffe-du-banc.fr'; IF OBJECT_ID('v2.PARAM_EDITIONS') IS NOT NULL DROP TABLE v2.PARAM_EDITIONS; SELECT CONVERT(varchar(50), 'de Grenoble') PRMED_DE_NOM_MIN INTO v2.PARAM_EDITIONS;");
        var courriel = await EnrolementsSiteWeb.ConfirmationAsync(b.Greffe, premier, "greffe@exemple.fr", default);
        var role = V((await Lire(b.Greffe, "SELECT INSTN_NUM_ROLE r FROM jeu.InstanceV2 JOIN jeu.EnrolementRecuV2 ON RPJCE_ID_INSTN = INSTN_ID_INSTN WHERE RPJCE_ID_RPJCE = @i", ("@i", premier)))[0]["r"]);
        Exiger(courriel is not null && courriel.Destinataires == V(tires[0]["mail"]) && courriel.Sujet == $"Greffe de Commerce de Grenoble : Confirmation de votre demande d'enrôlement du {(DateTime)tires[0]["le"]!:dd/MM/yyyy}" && courriel.Html.Contains($"Numéro de rôle : {role}<br />", StringComparison.Ordinal),
            "la confirmation porte le sujet de RIG v2, le numéro de rôle, et va à l'adresse de l'avocat");

        // --- Refuser ; ce qui manque au greffe.
        await Lire(b.Greffe, "UPDATE jeu.EnrolementRecuV2 SET RPJCE_ETAT_TRAITEMENT_RIG = NULL, RPJCE_ETAT = '1' WHERE RPJCE_ID_RPJCE = @i", ("@i", premier));
        var audienceV2 = await Lire(b.Greffe, "SELECT * INTO #aud FROM pcol.Audience; DELETE FROM pcol.Audience; SELECT COUNT(*) n FROM jeu.InstanceV2");
        var sans = await Accepter(premier, (DateTime)tires[0]["le"]!, (TraitementEnrolement.Etat, "A"));
        Exiger(sans is IssueGeste.Refus { Motif: var motif } && motif.Contains("n'existe pas au greffe", StringComparison.Ordinal) && Equals((await Lire(b.Greffe, "SELECT COUNT(*) n FROM jeu.InstanceV2"))[0]["n"], audienceV2[0]["n"]), "une audience inconnue : refusé, rien n'est écrit");
        Exiger((await LectureConsultationJud.LireXmlAsync(b.Greffe, premier, default)).Anomalies!.Contains("Audience non trouvée", StringComparison.Ordinal), "et l'agent le lit avant d'accepter");
        var rejet = await Accepter(premier, DateTime.Now, (TraitementEnrolement.Etat, "R"), (TraitementEnrolement.TypeRejet, "MQPIECE"), (TraitementEnrolement.MotifRejet, "Il manque l'assignation"));
        var suivi = (await Lire(b.Greffe, "SELECT WDMND_ETAT e, WDMND_MOTIF_REJET m, RPJCE_ETAT s FROM jeu.DemandeSiteWebV2 JOIN jeu.EnrolementRecuV2 ON RPJCE_REFERENCE_DEMANDE = CONVERT(varchar(12), WDMND_ID_WEB) WHERE RPJCE_ID_RPJCE = @i", ("@i", premier)))[0];
        Exiger(rejet is IssueGeste.Fait && V(suivi["e"]) == "R" && V(suivi["m"]) == "Il manque l'assignation" && V(suivi["s"]) == "10", "un refus : l'avocat lit le motif sur le site, rien ne part à la plateforme des avocats");
        Exiger(await EnrolementsSiteWeb.ConfirmationAsync(b.Greffe, premier, "greffe@exemple.fr", default) is null, "un refus n'a pas de confirmation, comme dans RIG v2");

        static string Affaire(string s) => $"SELECT INSTN_CODE_AFFAIRE, INSTN_NATURE_AFFAIRE, INSTN_NAT_AFF_PART, INSTN_TYPE_INSTANCE, INSTN_CODE_ACTE_PROCE, INSTN_DATE_ACTE, INSTN_DATE_SAISINE_GREFFE, INSTN_DATE_ENROLEMENT, INSTN_NOM_COURANT, INSTN_DELIVRANCE, INSTN_DEMAT_ORIGINE FROM {s} WHERE INSTN_ID_INSTN = @n";
        // La presentation de la partie change a l'audience (« NC », non comparante) : seule celle du demandeur se compare.
        static string PartiesDe(string s) => $"SELECT PRT_QUALIF_PARTIE, PRT_NUM_ORDRE, PRT_CIVILITE, PRT_DESIGNATION, PRT_SIREN, PRT_FORME_JURIDIQUE_UTI, PRT_ID_RPRTR, PRT_ID_PRTRP, PRT_ABREGE, PRT_ID_ADRBS, PRT_ID_MNDTR_POS, PRT_ID_MNDTR_PLAI, PRT_DATE_ACTE, CASE WHEN PRT_QUALIF_PARTIE = 'D' THEN PRT_MODE_PRESENTATION END Presentation FROM {s} WHERE PRT_ID_INSTN = @n AND PRT_QUALIF_PARTIE IN ('D', 'F') ORDER BY PRT_QUALIF_PARTIE, PRT_NUM_ORDRE";
        static string Chef(string s) => $"SELECT CHFDM_CODE_CHEF, CHFDM_SOMME FROM {s} WHERE CHFDM_ID_INSTN = @n AND CHFDM_NUM_ORDRE = 1";
        static string Web(string table) => $"SELECT WDMND_ID_WEB, WDMND_TYPE_DEMANDE_WEB, WDMND_ETAT, WDMND_MOTIF_REJET, WDMND_DATE, WDMND_ADRESSE_MAIL FROM {table} WHERE WDMND_ID_INSTN = @n";
    }

    /// <summary>La base du greffe : celle de l'acceptation des avocats, plus les parties repertoriees, les dossiers des societes assignees et le reglage de leur nom.</summary>
    private static async Task PreparerSiteAsync(Banc b, string sirens)
    {
        await PreparerAcceptationAsync(b, "0", "0");
        await PreparerSuitesAsync(b, "0");
        async Task Neuve(string t, string sql) { await Lire(b.Greffe, $"IF OBJECT_ID('v2.{t}') IS NOT NULL DROP TABLE v2.{t}"); await Copier(b, sql, "v2." + t); }
        await Neuve("REPERTORIE", "SELECT * FROM dbo.REPERTORIE");
        await Neuve("WEB_DEMANDE", "SELECT TOP (0) * FROM dbo.WEB_DEMANDE");
        await Lire(b.Greffe, "DELETE FROM rcs.Dossier; DELETE FROM rcs.Identite WHERE Id > 0; DELETE FROM rcs.Personne WHERE Id > 0; DELETE FROM soc.Reglage WHERE Code = 'PRT_LA_SOCIETE';");
        await Copier(b, $"SELECT DSSRC_ID_DSRCS Id, 'Rcs' Genre, DSSRC_ID_RPRTR IdIdentite, DSSRC_TYPE_RCS TypeRcs, DSSRC_NUM_GESTION NumeroGestion, DSSRC_SIREN Siren, DSSRC_DATE_IMMAT DateImmatriculation, DSSRC_DATE_RADIATION DateRadiation FROM DOSSIER_RCS WHERE DSSRC_SIREN IN ({sirens})", "rcs.Dossier");
        await Copier(b, $"""
            SELECT ENTRP_ID_RPRTR Id, CASE WHEN ENTRP_PATRONYME IS NULL THEN 'Morale' ELSE 'Physique' END Nature, CONVERT(bit, 1) EstEntreprise FROM ENTREPRISE
            WHERE ENTRP_SIREN IN ({sirens}) OR ENTRP_ID_RPRTR IN (SELECT DSSRC_ID_RPRTR FROM DOSSIER_RCS WHERE DSSRC_SIREN IN ({sirens}))
            """, "rcs.Personne");
        await Copier(b, $"""
            SELECT ENTRP_ID_RPRTR Id, ENTRP_ID_RPRTR IdPersonne, CONVERT(bit, 1) EstCourante, ENTRP_ID_ADRBS IdAdresse, ENTRP_FORME_JURIDIQUE_UTI FormeJuridique, ENTRP_SIREN SirenDeclare, ENTRP_PATRONYME Patronyme, ENTRP_PRENOM Prenom,
                CASE WHEN ENTRP_PATRONYME IS NULL THEN ENTRP_DESIGNATION END Denomination FROM ENTREPRISE WHERE ENTRP_SIREN IN ({sirens}) OR ENTRP_ID_RPRTR IN (SELECT DSSRC_ID_RPRTR FROM DOSSIER_RCS WHERE DSSRC_SIREN IN ({sirens}))
            """, "rcs.Identite");
        foreach (var f in await Lire(b.Rig, "SELECT R_FORMEJURID_VALEUR v, R_FORMEJURID_ABREGE_EDIT a, R_FORMEJURID_GENRE g, R_FORMEJURID_COMPTA_C c FROM FORME_JURIDIQUE_UTI WHERE R_FORMEJURID_VALEUR <> ''"))
            await Lire(b.Greffe, "UPDATE ref.FormeJuridique SET LibelleAbrege = @a, EstMasculin = CASE WHEN @g = 'M' THEN 1 ELSE 0 END, AComptaC = CASE WHEN CONVERT(varchar(5), @c) IN ('1', 'O', 'True') THEN 1 ELSE 0 END WHERE Code = @v", ("@v", f["v"]), ("@a", f["a"]), ("@g", Convert.ToString(f["g"], CultureInfo.InvariantCulture)), ("@c", Convert.ToString(f["c"], CultureInfo.InvariantCulture)));
        foreach (var p in await Lire(b.Rig, "SELECT PARAM_VALEUR v FROM PARAMETRAGE WHERE PARAM_CODE = 'PRT_LA_SOCIETE'")) await Lire(b.Greffe, "INSERT INTO soc.Reglage (Code, Libelle, Valeur) VALUES ('PRT_LA_SOCIETE', 'PRT_LA_SOCIETE', @v)", ("@v", p["v"]));
        foreach (var annee in new[] { 2025, 2026 })
            foreach (var type in new[] { "FACT", "FACV3", "DMD", "JGAFF", "JRREF" })
                await Lire(b.Greffe, "IF NOT EXISTS (SELECT 1 FROM num.Compteur WHERE Type = @t AND Annee = @y) INSERT INTO num.Compteur (Type, Annee, Structure, CodageAnnee, Lettre, TailleChrono, Debut) VALUES (@t, @y, 'AC', 2, '', 6, 1)", ("@t", type), ("@y", annee));
    }
}

// Section « ... », LES LISTES VENDUES ET LES DATES RENDUES AU SITE (Serveur\Socle\Echanges\SiteWebListes.cs), lot 30 :
//   les trente listes de RIG v2 (six par delai) refaites au 24/03/2026, dernier jour vivant de RIG_DEV, et comparees ligne a ligne aux requetes de TMS_SWLG_LISTE_ENTRP jouees sur RIG_DEV ; puis les
//   dates de depart de vraies commandes du site, rendues a une base du site jetable.
internal static partial class BancJudiciaire
{
    private static async Task ListesSiteAsync(Banc commun, Action<bool, string> exigerBrut)
    {
        void Exiger(bool ok, string quoi) => exigerBrut(ok, "Listes du site : " + quoi);
        var le = new DateTime(2026, 3, 24, 5, 0, 0);
        await using var baseListes = await BaseJetable.CreerAsync("SiteListes");
        await using var g = new SqlConnection(baseListes.Connexion);
        await g.OpenAsync();
        using var b = new Banc(commun.Rig, commun.Commune, g, commun.ChaineCommune, baseListes.Connexion, Directory.CreateTempSubdirectory("rigv3-listes-").FullName);
        foreach (var s in new[] { "v2", "rcs", "ref", "soc", "edi" }) await Lire(g, $"CREATE SCHEMA {s}");
        const string nes = "DSSRC_DATE_IMMAT >= '20250320'";
        foreach (var (sql, table) in new[]
        {
            ($"SELECT DSSRC_ID_DSRCS Id, DSSRC_NUM_GESTION NumeroGestion, DSSRC_DATE_IMMAT DateImmatriculation, DSSRC_SIREN Siren, DSSRC_ID_RPRTR IdIdentite FROM DOSSIER_RCS WHERE {nes}", "rcs.Dossier"),
            ($"SELECT INSPM_ID_DSRCS IdDossier, INSPM_DENOMINATION_USAGE Denomination FROM INSCRIT_PM JOIN DOSSIER_RCS ON DSSRC_ID_DSRCS = INSPM_ID_DSRCS WHERE {nes}", "rcs.InscritMoral"),
            ($"SELECT INSPP_ID_DSRCS IdDossier, INSPP_CIVILITE Civilite, INSPP_PATRONYME Patronyme, INSPP_PRENOMS_ETAT_CIVIL Prenoms, INSPP_ID_ADRBS IdAdresseDomicile FROM INSCRIT_PP JOIN DOSSIER_RCS ON DSSRC_ID_DSRCS = INSPP_ID_DSRCS WHERE {nes}", "rcs.InscritPhysique"),
            ("SELECT ENTRP_ID_RPRTR Id, ENTRP_ID_ADRBS IdAdresse, ENTRP_SIREN SirenDeclare FROM ENTREPRISE", "rcs.Identite"),
            ("SELECT ADRBS_ID_ADRBS Id, ADRBS_NUM_VOIE NumeroVoie, ADRBS_TYPE_VOIE TypeVoie, ADRBS_NOM_VOIE NomVoie, ADRBS_CODE_POSTAL CodePostal, ADRBS_LOCALITE_POSTALE Localite FROM ADRESSE_BASE", "rcs.Adresse"),
            ("SELECT R_TYPEVOIE_VALEUR Code, R_TYPEVOIE_LIBELLE_ECRAN Libelle FROM TYPE_VOIE", "ref.TypeVoie"), ("SELECT R_CODENAF_VALEUR Code, R_CODENAF_LIBELLE_ECRAN Libelle FROM CODE_NAF", "ref.CodeNaf"),
            ($"SELECT DRGNT_ID_DSRCS IdDossier, DRGNT_NUM_ORDRE Ordre, CONVERT(bit, 1) EstPhysique, DRGNT_FONCTION_DIRIGEANT Fonction, DRGPP_CIVILITE Civilite, DRGPP_PATRONYME Patronyme, DRGPP_PRENOMS_ETAT_CIVIL Prenoms FROM DIRIGEANT JOIN DIRIGEANT_PP ON DRGPP_ID_DRGNT = DRGNT_ID_DRGNT JOIN DOSSIER_RCS ON DSSRC_ID_DSRCS = DRGNT_ID_DSRCS WHERE {nes}", "rcs.DirigeantNomme"),
            ($"SELECT ACTVT_ID_DSRCS IdDossier, 'Inscrit' Niveau, ACTVT_CODE_NAF CodeNaf FROM ACTIVITE JOIN DOSSIER_RCS ON DSSRC_ID_DSRCS = ACTVT_ID_DSRCS WHERE {nes}", "rcs.Activite"),
            ("SELECT PARAM_CODE Code, PARAM_VALEUR Valeur FROM PARAMETRAGE WHERE PARAM_CODE = 'WEB_LISTES_DELAIS'", "soc.Reglage"),
        }) await Copier(b, sql, table);
        foreach (var t in new[] { "PROCEDURE_COLLECTIVE", "GERER_PC", "MANDATAIRE_PC", "ETRE_JUGE_COMM", "JUGE", "TYPE_PC", "CODE_SOLUTION", "CODE_CLOTURE" })
        {
            var (sql, table) = await LiensDuJeu.EnTableNeuveAsync("SELECT * FROM dbo." + t, g, Procedures.Tables.Concat<CarteTable>(Organes.Roles).FirstOrDefault(p => p.V2 == t)?.Cible ?? "v2." + t);
            await Copier(b, sql, table);
        }

        // Les tables ci-dessus sont fabriquees : les deux requetes du registre se lisent aussi sur les vraies tables et vues de la V3 (toutes les migrations).
        foreach (var sql in new[] { ListesSiteWeb.Societes, ListesSiteWeb.Commercants })
            Exiger((await Lire(commun.Greffe, "SELECT error_message m FROM sys.dm_exec_describe_first_result_set(@q, N'@depuis datetime', 0)", ("@q", sql))) is var colonnes && colonnes.Count >= 9 && colonnes.All(c => c["m"] is null), "la liste des créations se lit sur le modèle de la V3" + (colonnes.FirstOrDefault()?["m"] is { } m ? " : " + m : ""));
        var delais = await ListesSiteWeb.DelaisAsync(g, default);
        var listes = await ListesSiteWeb.FaireAsync(g, Greffe, delais, le, default);
        // Les requetes de RIG v2 (liste.txt du lot : TMS_SWLG_LISTE_ENTRP, m_CreerFichier*), sans leur mise en page.
        const string adresse = "ADRBS_NUM_VOIE + ' ' + R_TYPEVOIE_LIBELLE_ECRAN + ' ' + ADRBS_NOM_VOIE, ADRBS_CODE_POSTAL, ADRBS_LOCALITE_POSTALE, ACTVT_CODE_NAF, R_CODENAF_LIBELLE_ECRAN";
        static string Mandataire(string f) => $"(SELECT top 1 IsNull(MNDPC_CIVILITE,'') + ' ' + IsNull(MNDPC_NOM,'') + ' ' + IsNull(MNDPC_COMPLEMENT_NOM,'') + ' ' + LTRIM(IsNull(ADRBS_NUM_VOIE,'') + ' ' + IsNull(ADRBS_TYPE_VOIE,'') + ' ' + IsNull(ADRBS_NOM_VOIE,'') + ' ' + IsNull(ADRBS_CODE_POSTAL,'') + ' ' + IsNull(ADRBS_LOCALITE_POSTALE,'')) FROM GERER_PC INNER JOIN MANDATAIRE_PC ON GRRPC_ID_MNDPC = MNDPC_ID_MNDPC LEFT OUTER JOIN ADRESSE_BASE ON MNDPC_ID_ADRBS = ADRBS_ID_ADRBS WHERE GRRPC_FONCTION_PC in ({f}) AND GRRPC_ID_PRCLL = PC.PRCLL_ID_PRCLL ORDER BY GRRPC_NUM_ORDRE)";
        const string juge = "(SELECT top 1 IsNull(JUG_CIVILITE,'') + ' ' + IsNull(JUG_NOM,'') + ' ' + IsNull(JUG_PRENOM,'') FROM ETRE_JUGE_COMM INNER JOIN JUGE ON ETJCM_ID_JUG = JUG_ID_JUG WHERE ETJCM_FONCTION_PC = 'JCT' AND ETJCM_ID_PRCLL = PC.PRCLL_ID_PRCLL)";
        static string Pc(string dates, string choix, string borne, bool organes = true) => $"""
            SELECT PRCLL_NUM_PC, PRCLL_NOM_AFFAIRE, ENTRP_SIREN, LTRIM(IsNull(ADRBS_NUM_VOIE,'') + ' ' + IsNull(ADRBS_TYPE_VOIE,'') + ' ' + IsNull(ADRBS_NOM_VOIE,'')), IsNull(ADRBS_CODE_POSTAL,''), IsNull(ADRBS_LOCALITE_POSTALE,''), R_TYPEPC_LIBELLE_ECRAN, {dates},
                R_CODESOLUTI_LIBELLE_ECRAN, PRCLL_DATE_SOLUTION, R_CODECLOTUR_LIBELLE_ECRAN, PRCLL_DATE_CLOTURE{(organes ? $", {Mandataire("'CEP'")}, {Mandataire("'ADJ'")}, {Mandataire("'LIQ','LQJ','RDC','MDJ'")}, {juge}" : "")}
            FROM PROCEDURE_COLLECTIVE PC LEFT OUTER JOIN ENTREPRISE ON PRCLL_ID_RPRTR = ENTRP_ID_RPRTR LEFT OUTER JOIN TYPE_PC ON PRCLL_TYPE_PC = R_TYPEPC_VALEUR LEFT OUTER JOIN CODE_SOLUTION ON PRCLL_CODE_SOLUTION = R_CODESOLUTI_VALEUR
                LEFT OUTER JOIN CODE_CLOTURE ON PRCLL_CODE_CLOTURE = R_CODECLOTUR_VALEUR LEFT OUTER JOIN ADRESSE_BASE ON PRCLL_ID_ADRBS = ADRBS_ID_ADRBS
            WHERE {choix} AND PRCLL_EXTERIEUR = 0 AND {borne} >= @depuis AND {borne} <= @jusque
            """;
        const string redressement = "(PRCLL_CODE_SOLUTION IS NULL OR PRCLL_CODE_SOLUTION NOT LIKE 'LIJI%')";
        var requetes = new Dictionary<string, string[]>
        {
            ["ENTC"] = [
                $"SELECT DSSRC_NUM_GESTION, DSSRC_DATE_IMMAT, INSPM_DENOMINATION_USAGE, DSSRC_SIREN, {adresse}, DRGPP_CIVILITE + ' ' + DRGPP_PATRONYME + ' ' + DRGPP_PRENOMS_ETAT_CIVIL, DRGNT_FONCTION_DIRIGEANT FROM DIRIGEANT INNER JOIN DOSSIER_RCS INNER JOIN INSCRIT_PM ON DSSRC_ID_DSRCS = INSPM_ID_DSRCS INNER JOIN ENTREPRISE ON DSSRC_ID_RPRTR = ENTRP_ID_RPRTR INNER JOIN ADRESSE_BASE ON ENTRP_ID_ADRBS = ADRBS_ID_ADRBS INNER JOIN TYPE_VOIE ON ADRBS_TYPE_VOIE = R_TYPEVOIE_VALEUR ON DRGNT_ID_DSRCS = DSSRC_ID_DSRCS INNER JOIN DIRIGEANT_PP ON DRGNT_ID_DRGNT = DRGPP_ID_DRGNT LEFT OUTER JOIN CODE_NAF INNER JOIN ACTIVITE ON R_CODENAF_VALEUR = ACTVT_CODE_NAF ON DSSRC_ID_DSRCS = ACTVT_ID_DSRCS WHERE DRGNT_NUM_ORDRE = 1 AND DSSRC_DATE_IMMAT >= @depuis",
                $"SELECT DSSRC_NUM_GESTION, DSSRC_DATE_IMMAT, INSPP_CIVILITE + ' ' + INSPP_PATRONYME + ' ' + INSPP_PRENOMS_ETAT_CIVIL, DSSRC_SIREN, {adresse} FROM DOSSIER_RCS INNER JOIN ENTREPRISE ON DSSRC_ID_RPRTR = ENTRP_ID_RPRTR INNER JOIN ADRESSE_BASE ON ENTRP_ID_ADRBS = ADRBS_ID_ADRBS INNER JOIN TYPE_VOIE ON ADRBS_TYPE_VOIE = R_TYPEVOIE_VALEUR INNER JOIN INSCRIT_PP ON DSSRC_ID_DSRCS = INSPP_ID_DSRCS AND ADRBS_ID_ADRBS = INSPP_ID_ADRBS LEFT OUTER JOIN CODE_NAF INNER JOIN ACTIVITE ON R_CODENAF_VALEUR = ACTVT_CODE_NAF ON DSSRC_ID_DSRCS = ACTVT_ID_DSRCS WHERE DSSRC_DATE_IMMAT >= @depuis"],
            ["REDJ"] = [Pc("PRCLL_DATE_OUVERTURE", redressement, "PRCLL_DATE_OUVERTURE")], ["SAUV"] = [Pc("PRCLL_DATE_SAUVEGARDE, PRCLL_DATE_OUVERTURE", redressement, "PRCLL_DATE_SAUVEGARDE")],
            ["LIQJ"] = [Pc("PRCLL_DATE_OUVERTURE", "(PRCLL_CODE_SOLUTION LIKE 'LIJI%' OR PRCLL_CODE_SOLUTION LIKE 'LJ%')", "PRCLL_DATE_SOLUTION")],
            ["PLAN"] = [Pc("PRCLL_DATE_OUVERTURE", "(PRCLL_CODE_SOLUTION LIKE 'CS%' OR PRCLL_CODE_SOLUTION LIKE 'CT%' OR PRCLL_CODE_SOLUTION LIKE 'PLSAU%')", "PRCLL_DATE_SOLUTION")],
            ["CLOT"] = [Pc("PRCLL_DATE_OUVERTURE", "PRCLL_CODE_CLOTURE IS NOT NULL", "PRCLL_DATE_CLOTURE", organes: false)],
        };
        var (egales, lignes, lignesV2, ecarts) = (0, 0, 0, new List<string>());
        for (var k = 0; k < listes.Count; k++)
        {
            var (liste, delai) = (listes[k], delais[k / 6]);
            var cellules = Regex.Matches(System.Text.CodePagesEncodingProvider.Instance.GetEncoding(1252)!.GetString(liste.Contenu), "C;Y([0-9]+);X([0-9]+);K\"(.*?)\"\r\n", RegexOptions.Singleline)
                .GroupBy(m => int.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture)).OrderBy(x => x.Key).Select(x => string.Join('|', x.Select(m => m.Groups[3].Value.Replace(";;", ";")))).ToList();
            var ecrites = cellules.Where(c => c is not ("Sociétés" or "Commerçants") && !c.StartsWith("Numéro|Date|", StringComparison.Ordinal) && !c.StartsWith("Procédure|", StringComparison.Ordinal)).ToList();
            var attendues = new List<string>();
            foreach (var sql in requetes[liste.Article[..4]])
            {
                await using var cmd = new SqlCommand(sql, b.Rig) { CommandTimeout = 300 };
                cmd.Parameters.AddWithValue("@depuis", le.Date.AddDays(-delai));
                cmd.Parameters.AddWithValue("@jusque", le.Date.AddDays(1).AddSeconds(-1));
                await using var r = await cmd.ExecuteReaderAsync();
                while (await r.ReadAsync())
                    attendues.Add(string.Join('|', Enumerable.Range(0, r.FieldCount).Select(i => r.IsDBNull(i) ? "" : r[i] is DateTime d ? d.ToString(d.TimeOfDay == TimeSpan.Zero ? "dd/MM/yyyy" : "dd/MM/yyyy HH:mm:ss", CultureInfo.InvariantCulture) : Convert.ToString(r[i], CultureInfo.InvariantCulture)!.Trim())));
            }
            lignes += ecrites.Count;
            lignesV2 += attendues.Count;
            if (liste.Nombre == attendues.Count && ecrites.Order(StringComparer.Ordinal).SequenceEqual(attendues.Order(StringComparer.Ordinal))) egales++;
            else ecarts.Add($"{liste.Article} : {ecrites.Count} lignes contre {attendues.Count}, {attendues.Except(ecrites).Count()} manquantes" + (Environment.GetEnvironmentVariable("RIGV3_BANC_VALEURS") == "1" ? $" « {attendues.Except(ecrites).FirstOrDefault()} » / « {ecrites.Except(attendues).FirstOrDefault()} »" : ""));
        }
        foreach (var e in ecarts.Take(8)) Console.WriteLine("       " + e);
        Exiger(listes.Count == 30 && lignes > 1000 && ecarts.Count == 0, $"{egales}/{listes.Count} listes du 24/03/2026 comme les requêtes de RIG v2 ({lignes} lignes, {lignesV2} dans RIG v2)");
        Exiger(listes[0].Nom == "Greffe_3801_Dernieres-Entreprises-Creees_J-7_24-03-2026_05_00_00.csv" && listes.Select(l => l.Article).Distinct().Count() == 30 && listes.Any(l => l.Article == "REDJ6M") && listes.Any(l => l.Article == "CLOT1A") && listes[0].Article == "ENTC07",
            "les articles et les noms de fichier sont ceux que le site vend (ENTC07, REDJ6M, CLOT1A)");

        // --- Mises en vente une fois par jour.
        await using var baseSite = await BaseJetable.CreerAsync("SiteVente");
        await using var site = new SqlConnection(baseSite.Connexion);
        await site.OpenAsync();
        await Lire(site, """
            CREATE TABLE FICHIERENTREPRISE (ID numeric(18,0) IDENTITY, IDArticle char(6) NOT NULL, Nom varchar(150) NOT NULL, Libelle varchar(200), NBEntreprise int NOT NULL, DateCreation datetime NOT NULL DEFAULT GETDATE());
            CREATE TABLE COMMANDEARTICLE (ID numeric(18,0) IDENTITY, IDCommande numeric(18,0), DateEdition datetime, DateAffranchissement datetime, RIG_NUM_DEMANDE varchar(50));
            """);
        var avant = await ListesSiteWeb.FaitesAsync(site, DateTime.Now, default);
        await ListesSiteWeb.DeposerAsync(site, b.Dossier, listes, default);
        Exiger(!avant && await ListesSiteWeb.FaitesAsync(site, DateTime.Now, default) && Directory.GetFiles(b.Dossier).Length == 30 && (int)(await Lire(site, "SELECT COUNT(*) n FROM FICHIERENTREPRISE"))[0]["n"]! == 30, "trente fichiers déposés et trente articles en vente, une seule fois par jour");

        // --- Les dates de depart de vraies commandes du site, les sept derniers jours d'expedition de RIG_DEV.
        var dernier = (DateTime)(await Lire(b.Rig, "SELECT MAX(LGEDT_PLIEUSE_DATE_AFFRANCHISSEMENT) m FROM LIGNE_EDITION WHERE LGEDT_CODE_MODELE_DOC = 'CMDWEB_1_IMP' AND LGEDT_TEXTE_PARAMETRE LIKE '%SL-GTC3801-%'"))[0]["m"]!;
        var jour = dernier.Date.AddDays(1);
        await Copier(b, $"SELECT LGEDT_CODE_MODELE_DOC CodeModele, LGEDT_TEXTE_PARAMETRE Parametres, LGEDT_PLIEUSE_DATE_IMPRESSION ImprimeeLe, LGEDT_PLIEUSE_DATE_AFFRANCHISSEMENT AffranchieLe, LGEDT_ID_DMND IdDemande FROM LIGNE_EDITION WHERE LGEDT_CODE_MODELE_DOC = 'CMDWEB_1_IMP' AND LGEDT_PLIEUSE_DATE_IMPRESSION BETWEEN '{jour.AddDays(-20):yyyyMMdd}' AND '{jour:yyyyMMdd}'", "edi.LigneEdition");
        await Copier(b, "SELECT TOP (0) DMNED_TYPE_GENERATION TypeGeneration, DMNED_CODE_MAQUETTE CodeMaquette, DMNED_PARAMETRE_GENERATION Parametres, DMNED_PLIEUSE_DATE_IMPRESSION ImprimeeLe, DMNED_PLIEUSE_DATE_AFFRANCHISSEMENT AffranchieLe, DMNED_ID_DMND IdDemande FROM DEMANDE_EDITION", "edi.Edition");
        await Copier(b, "SELECT DMND_ID_DMND Id, DMND_NUM_DEMANDE NumeroDemande FROM DEMANDE WHERE DMND_ID_DMND IN (" + string.Join(',', (await Lire(g, "SELECT DISTINCT IdDemande d FROM edi.LigneEdition WHERE IdDemande IS NOT NULL")).Select(l => l["d"])) + ")", "rcs.Demande");
        var parties = (await Lire(g, "SELECT CONVERT(varchar(max), l.Parametres) p, l.ImprimeeLe i, l.AffranchieLe a, (SELECT d.NumeroDemande FROM rcs.Demande d WHERE d.Id = l.IdDemande) n FROM edi.LigneEdition l"))
            .Select(l => (Commande: Regex.Match((string)l["p"]!, "REFERENCE=SL-GTC3801-([0-9]+)").Groups[1].Value, I: l["i"] as DateTime?, A: l["a"] as DateTime?, N: l["n"])).Where(p => p.Commande.Length > 0).ToList();
        foreach (var c in parties.Select(p => p.Commande).Distinct()) await Lire(site, "INSERT INTO COMMANDEARTICLE (IDCommande) VALUES (@c)", ("@c", c));
        var dejaRendue = parties.First(p => p.A > jour.AddDays(-DatesSiteWeb.Jours)).Commande;
        await Lire(site, "UPDATE COMMANDEARTICLE SET DateAffranchissement = '20200101' WHERE IDCommande = @c", ("@c", dejaRendue));
        var rendus = await DatesSiteWeb.RendreAsync(site, g, Greffe, jour, default);
        var recentes = parties.Where(p => p.I > jour.AddDays(-DatesSiteWeb.Jours) || p.A > jour.AddDays(-DatesSiteWeb.Jours)).ToList();
        var justes = 0;
        foreach (var p in recentes.DistinctBy(p => p.Commande))
        {
            var a = (await Lire(site, "SELECT DateEdition i, DateAffranchissement a, RIG_NUM_DEMANDE n FROM COMMANDEARTICLE WHERE IDCommande = @c", ("@c", p.Commande)))[0];
            var memes = recentes.Where(x => x.Commande == p.Commande).ToList();
            if (memes.Any(x => Equals(a["i"], x.I)) && (p.Commande == dejaRendue ? a["a"] is DateTime { Year: 2020 } : memes.Any(x => Equals(a["a"], x.A))) && memes.Any(x => Convert.ToString(a["n"], CultureInfo.InvariantCulture)!.Trim() == Convert.ToString(x.N, CultureInfo.InvariantCulture)!.Trim())) justes++;
        }
        var commandes = recentes.Select(p => p.Commande).Distinct().Count();
        var vides = (int)(await Lire(site, "SELECT COUNT(*) n FROM COMMANDEARTICLE WHERE DateEdition IS NULL AND DateAffranchissement IS NULL"))[0]["n"]!;
        Exiger(commandes >= 10 && justes == commandes && vides == parties.Select(p => p.Commande).Distinct().Count() - commandes && await DatesSiteWeb.RendreAsync(site, g, Greffe, jour, default) == 0,
            $"{justes}/{commandes} commandes parties en sept jours : dates et numéro de demande rendus au client ({rendus} articles), une date déjà rendue gardée, {vides} plus anciennes laissées, rien au second passage");
        // Les deux semaines d'avant, jouees a leur date : les autres commandes recoivent les leurs.
        foreach (var semaine in new[] { 7, 14 }) await DatesSiteWeb.RendreAsync(site, g, Greffe, jour.AddDays(-semaine), default);
        var datees = 0;
        foreach (var c in parties.GroupBy(p => p.Commande))
            if ((await Lire(site, "SELECT DateEdition i FROM COMMANDEARTICLE WHERE IDCommande = @c", ("@c", c.Key)))[0]["i"] is DateTime i && c.Any(p => p.I == i)) datees++;
        Exiger(datees >= Tirage && datees == parties.Select(p => p.Commande).Distinct().Count(), $"sur trois semaines, {datees}/{parties.Select(p => p.Commande).Distinct().Count()} commandes ont leur vraie date d'impression");
    }
}
