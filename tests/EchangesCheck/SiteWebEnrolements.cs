using System.Globalization;
using System.Text.RegularExpressions;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Logging.Abstractions;
using RigV3.Base;
using RigV3.Contrats.EcransGeneres;
using RigV3.Contrats.EcransMain;
using RigV3.Serveur.Numerotation.Compteur;
using RigV3.Serveur.Socle.Comptes;
using RigV3.Serveur.Socle.EcransGeneres;
using RigV3.Serveur.Socle.EcransMain;
using RigV3.Serveur.Socle.Echanges;

// Section « ECHANGES JUDICIAIRES », L'ENROLEMENT PAR LE SITE WEB (Serveur\Socle\Echanges\SiteWebEnrolements.cs), lot 30 du plan-9ec7f16d :
//   vingt enrolements du site valides dans RIG v2 depuis 2025 (WEB_DEMANDE, type RASS), tires au sort. La base du site (WWW_GTC) n'est pas sur le serveur de developpement : le chemin
//   inverse, comme pour ses commandes (Infogreffe.cs, SiteWebAsync). Chaque affaire est defaite en lignes du site dans une base jetable ; la V3 les prend, ouvre la demande, l'agent accepte ;
//   l'affaire est comparee a celle de RIG v2. NON PROUVE ICI : le nom exact que l'avocat a tape quand il n'a pas donne de SIREN -- RIG v2 ne le garde pas ; le banc le relit dans la partie.
internal static partial class BancJudiciaire
{
    private static async Task EnrolementsSiteAsync(Banc b, Action<bool, string> exigerBrut)
    {
        void Exiger(bool ok, string quoi) => exigerBrut(ok, "Enrôlement par le site : " + quoi);
        static string V(object? v) => v switch { null or DBNull => "", DateTime d => d.ToString("s", CultureInfo.InvariantCulture), decimal m => m.ToString("0.00", CultureInfo.InvariantCulture), _ => Convert.ToString(v, CultureInfo.InvariantCulture)!.Trim() };
        const string depuis = "FROM WEB_DEMANDE w JOIN INSTANCE i ON i.INSTN_ID_INSTN = w.WDMND_ID_INSTN WHERE w.WDMND_DATE >= '" + Depuis + "' AND w.WDMND_TYPE_DEMANDE_WEB = 'RASS'";
        var tous = Convert.ToInt32((await Lire(b.Rig, "SELECT COUNT(*) n " + depuis))[0]["n"], CultureInfo.InvariantCulture);
        var tires = await Lire(b.Rig, $"""
            SELECT TOP ({Tirage}) w.WDMND_ID_WEB web, w.WDMND_DATE le, w.WDMND_ADRESSE_MAIL mail, w.WDMND_ETAT etat, i.*, (SELECT TOP (1) DMND_NUM_DEMANDE FROM DEMANDE WHERE DMND_ID_AFFRE = i.INSTN_ID_AFFRE AND DMND_CODE_PROSS = 'ETA_WEB' ORDER BY DMND_ID_DMND) num
            {depuis} ORDER BY HASHBYTES('SHA2_256', CONCAT('lot30', w.WDMND_ID_WDMND))
            """);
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
                var tape = siren.Length > 0 || abrege.Length > 0 ? "NOM DU SITE" : Regex.Replace(nom, "^(la société |la |l')", "", RegexOptions.IgnoreCase);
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
        Exiger(tires.Count == Tirage && pris == Tirage && encore == 0 && erreurs.Count == 0 && (await EnrolementsSiteWeb.APrendreAsync(site, default)).Count == 0, $"{pris}/{tires.Count} assignations prises sur le site (sur {tous} enrôlements depuis 2025), aucune deux fois{(erreurs.Count == 0 ? "" : " ; " + erreurs[0])}");
        var (ouverts, refusOuverture) = await EnrolementsSiteWeb.IntegrerAsync(b.Commune, b.Greffe, Greffe, numeros, () => DateTime.Now, default);
        Exiger(ouverts == Tirage && refusOuverture.Count == 0, $"{ouverts}/{pris} demandes ouvertes au greffe{(refusOuverture.Count == 0 ? "" : " ; " + refusOuverture[0])}");
        var liste = await LectureConsultationJud.LireAsync(b.Greffe, default);
        Exiger(liste.Lignes.Count(l => l.EtatTraitement == "En attente") == Tirage, $"« Consultation judiciaire » les montre toutes, en attente ({liste.Total})");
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
        var (acceptes, champs, identiques, exacts, refus, ecarts, details) = (0, 0, 0, 0, new List<string>(), new SortedDictionary<string, int>(StringComparer.Ordinal), new List<string>());
        var premier = 0;
        foreach (var t in tires)
        {
            var (web, le) = ((int)t["web"]!, (DateTime)t["le"]!);
            var id = (int)(await Lire(b.Greffe, "SELECT RPJCE_ID_RPJCE i FROM v2.DEMAT_RPJC_ENR WHERE RPJCE_REFERENCE_DEMANDE = @w", ("@w", V(web))))[0]["i"]!;
            if (premier == 0) premier = id;
            var issue = await Accepter(id, le, (TraitementEnrolement.Etat, "A"));
            if (issue is not IssueGeste.Fait) { refus.Add($"{web} : {(issue as IssueGeste.Refus)?.Motif}"); continue; }
            acceptes++;
            var n = (await Lire(b.Greffe, "SELECT RPJCE_ID_INSTN n, DMND_NUM_DEMANDE num FROM v2.DEMAT_RPJC_ENR JOIN v2.DEMANDE ON DMND_ID_DMND = RPJCE_ID_DMND WHERE RPJCE_ID_RPJCE = @i AND RPJCE_ETAT = '10' AND RPJCE_ETAT_TRAITEMENT_RIG = 'A'", ("@i", id)))[0];
            var memes = true;
            foreach (var (quoi, v2, v3) in new (string, string, string)[]
            {
                ("affaire", Affaire("dbo."), Affaire("v2.")), ("partie", PartiesDe("dbo."), PartiesDe("v2.")),
                ("audience", "SELECT APPAF_ID_ADNC a, APPAF_TYPE_CLASSEMENT c, APPAF_HEURE_APPEL h FROM APPEL_AFFAIRE WHERE APPAF_ID_INSTN = @n AND APPAF_NUM_ORDRE = 1", "SELECT IdAudience a, TypeClassement c, HeureAppel h FROM pcol.AppelAffaire WHERE IdInstance = @n AND NumeroOrdre = 1"),
                ("chef de demande", Chef("dbo."), Chef("v2.")),
                ("demande du site", Web("dbo."), Web("v2.")),
                ("événement", "SELECT EVNPR_CODE_EVE_PRO, EVNPR_DATE, EVNPR_SURVENU, EVNPR_AVEC_PIECE_NUMERISE, EVNPR_NATURE_DOC_GED, EVNPR_TYPE_DEPOSANT_GED, EVNPR_ID_DEPOSANT_GED FROM EVENEMENT_PROCEDURE WHERE EVNPR_ID_INSTN = @n AND EVNPR_NUM_ORDRE = 1",
                    "SELECT EVNPR_CODE_EVE_PRO, EVNPR_DATE, EVNPR_SURVENU, EVNPR_AVEC_PIECE_NUMERISE, EVNPR_NATURE_DOC_GED, EVNPR_TYPE_DEPOSANT_GED, EVNPR_ID_DEPOSANT_GED FROM v2.EVENEMENT_PROCEDURE WHERE EVNPR_ID_INSTN = @n AND EVNPR_NUM_ORDRE = 1"),
                ("article", "SELECT ARTUT_CODE_ARTICLE, ARTUT_QUANTITE, ARTUT_PRIX_UHT, ARTUT_MONTANT_TTC, ARTUT_ID_CLIEN FROM ARTICLE_UTILISE WHERE ARTUT_NUM_DEMANDE = @d ORDER BY ARTUT_CODE_ARTICLE, ARTUT_ID_ARTUT",
                    "SELECT ARTUT_CODE_ARTICLE, ARTUT_QUANTITE, ARTUT_PRIX_UHT, ARTUT_MONTANT_TTC, ARTUT_ID_CLIEN FROM v2.ARTICLE_UTILISE WHERE ARTUT_NUM_DEMANDE = @d ORDER BY ARTUT_CODE_ARTICLE, ARTUT_ID_ARTUT"),
            })
            {
                var (attendues, ecrites) = (await Lire(b.Rig, v2, ("@n", t["INSTN_ID_INSTN"]), ("@d", t["num"])), await Lire(b.Greffe, v3, ("@n", n["n"]), ("@d", n["num"])));
                if (attendues.Count != ecrites.Count) { memes = false; ecarts[quoi + " : nombre"] = ecarts.GetValueOrDefault(quoi + " : nombre") + 1; details.Add($"{web} {quoi} : {attendues.Count} dans RIG v2, {ecrites.Count} dans la V3"); }
                for (var k = 0; k < Math.Min(attendues.Count, ecrites.Count); k++)
                    foreach (var c in attendues[k].Keys)
                    {
                        champs++;
                        if (V(attendues[k][c]).Equals(V(ecrites[k][c]), StringComparison.OrdinalIgnoreCase)) { identiques++; continue; }
                        memes = false;
                        ecarts[$"{quoi} : {c}"] = ecarts.GetValueOrDefault($"{quoi} : {c}") + 1;
                        details.Add($"{web} {quoi} {k + 1} {c}" + (Environment.GetEnvironmentVariable("RIGV3_BANC_VALEURS") == "1" ? $" : « {V(attendues[k][c])} » / « {V(ecrites[k][c])} »" : ""));
                    }
            }
            if (memes) exacts++;
        }
        foreach (var d in details.Take(60)) Console.WriteLine("       " + d);
        Exiger(acceptes == Tirage, $"{acceptes}/{tires.Count} acceptés{(refus.Count == 0 ? "" : " ; " + refus[0])}");
        Exiger(champs > 0 && ecarts.Count == 0, $"{exacts}/{acceptes} affaires comme RIG v2, {identiques}/{champs} champs{(ecarts.Count == 0 ? "" : " ; écarts : " + string.Join(", ", ecarts.Select(e => $"{e.Key} ×{e.Value}")))}");
        var pieces = (int)(await Lire(b.Greffe, "SELECT COUNT(*) n FROM v2.VIDIGED_INDEX JOIN v2.EVENEMENT_PROCEDURE ON EVNPR_ID_EVNPR = VGIDX_ID_EVNPR WHERE VGIDX_NB_PAGES = 1"))[0]["n"]!;
        Exiger(pieces == acceptes, $"{pieces}/{acceptes} assignations classées au dossier numérique (RIG v2 les laissait dans le dossier du site)");

        // --- La confirmation : aux mots de RIG v2, a l'avocat, et seulement pour un enrolement accepte du site.
        await Lire(b.Greffe, "UPDATE ref.InformationGreffe SET SiteLocal = 'http://www.greffe-du-banc.fr'; IF OBJECT_ID('v2.PARAM_EDITIONS') IS NOT NULL DROP TABLE v2.PARAM_EDITIONS; SELECT CONVERT(varchar(50), 'de Grenoble') PRMED_DE_NOM_MIN INTO v2.PARAM_EDITIONS;");
        var courriel = await EnrolementsSiteWeb.ConfirmationAsync(b.Greffe, premier, "greffe@exemple.fr", default);
        var role = V((await Lire(b.Greffe, "SELECT INSTN_NUM_ROLE r FROM v2.INSTANCE JOIN v2.DEMAT_RPJC_ENR ON RPJCE_ID_INSTN = INSTN_ID_INSTN WHERE RPJCE_ID_RPJCE = @i", ("@i", premier)))[0]["r"]);
        Exiger(courriel is not null && courriel.Destinataires == V(tires[0]["mail"]) && courriel.Sujet == $"Greffe de Commerce de Grenoble : Confirmation de votre demande d'enrôlement du {(DateTime)tires[0]["le"]!:dd/MM/yyyy}" && courriel.Html.Contains($"Numéro de rôle : {role}<br />", StringComparison.Ordinal),
            "la confirmation porte le sujet de RIG v2, le numéro de rôle, et va à l'adresse de l'avocat");

        // --- Refuser ; ce qui manque au greffe.
        await Lire(b.Greffe, "UPDATE v2.DEMAT_RPJC_ENR SET RPJCE_ETAT_TRAITEMENT_RIG = NULL, RPJCE_ETAT = '1' WHERE RPJCE_ID_RPJCE = @i", ("@i", premier));
        var audienceV2 = await Lire(b.Greffe, "SELECT * INTO #aud FROM pcol.Audience; DELETE FROM pcol.Audience; SELECT COUNT(*) n FROM v2.INSTANCE");
        var sans = await Accepter(premier, (DateTime)tires[0]["le"]!, (TraitementEnrolement.Etat, "A"));
        Exiger(sans is IssueGeste.Refus { Motif: var motif } && motif.Contains("n'existe pas au greffe", StringComparison.Ordinal) && Equals((await Lire(b.Greffe, "SELECT COUNT(*) n FROM v2.INSTANCE"))[0]["n"], audienceV2[0]["n"]), "une audience inconnue : refusé, rien n'est écrit");
        Exiger((await LectureConsultationJud.LireXmlAsync(b.Greffe, premier, default)).Anomalies!.Contains("Audience non trouvée", StringComparison.Ordinal), "et l'agent le lit avant d'accepter");
        var rejet = await Accepter(premier, DateTime.Now, (TraitementEnrolement.Etat, "R"), (TraitementEnrolement.TypeRejet, "MQPIECE"), (TraitementEnrolement.MotifRejet, "Il manque l'assignation"));
        var suivi = (await Lire(b.Greffe, "SELECT WDMND_ETAT e, WDMND_MOTIF_REJET m, RPJCE_ETAT s FROM v2.WEB_DEMANDE JOIN v2.DEMAT_RPJC_ENR ON RPJCE_REFERENCE_DEMANDE = CONVERT(varchar(12), WDMND_ID_WEB) WHERE RPJCE_ID_RPJCE = @i", ("@i", premier)))[0];
        Exiger(rejet is IssueGeste.Fait && V(suivi["e"]) == "R" && V(suivi["m"]) == "Il manque l'assignation" && V(suivi["s"]) == "10", "un refus : l'avocat lit le motif sur le site, rien ne part à la plateforme des avocats");
        Exiger(await EnrolementsSiteWeb.ConfirmationAsync(b.Greffe, premier, "greffe@exemple.fr", default) is null, "un refus n'a pas de confirmation, comme dans RIG v2");

        static string Affaire(string s) => $"SELECT INSTN_CODE_AFFAIRE, INSTN_NATURE_AFFAIRE, INSTN_NAT_AFF_PART, INSTN_TYPE_INSTANCE, INSTN_CODE_ACTE_PROCE, INSTN_DATE_ACTE, INSTN_DATE_SAISINE_GREFFE, INSTN_DATE_ENROLEMENT, INSTN_NOM_COURANT, INSTN_DELIVRANCE, INSTN_DEMAT_ORIGINE FROM {s}INSTANCE WHERE INSTN_ID_INSTN = @n";
        // La presentation de la partie change a l'audience (« NC », non comparante) : seule celle du demandeur se compare.
        static string PartiesDe(string s) => $"SELECT PRT_QUALIF_PARTIE, PRT_NUM_ORDRE, PRT_CIVILITE, PRT_DESIGNATION, PRT_SIREN, PRT_FORME_JURIDIQUE_UTI, PRT_ID_RPRTR, PRT_ID_PRTRP, PRT_ABREGE, PRT_ID_ADRBS, PRT_ID_MNDTR_POS, PRT_ID_MNDTR_PLAI, PRT_DATE_ACTE, CASE WHEN PRT_QUALIF_PARTIE = 'D' THEN PRT_MODE_PRESENTATION END Presentation FROM {s}PARTIE WHERE PRT_ID_INSTN = @n AND PRT_QUALIF_PARTIE IN ('D', 'F') ORDER BY PRT_QUALIF_PARTIE, PRT_NUM_ORDRE";
        static string Chef(string s) => $"SELECT CHFDM_CODE_CHEF, CHFDM_MONNAIE, CHFDM_SOMME FROM {s}CHEF_DEMANDE WHERE CHFDM_ID_INSTN = @n AND CHFDM_NUM_ORDRE = 1";
        static string Web(string s) => $"SELECT WDMND_ID_WEB, WDMND_TYPE_DEMANDE_WEB, WDMND_ETAT, WDMND_MOTIF_REJET, WDMND_DATE, WDMND_ADRESSE_MAIL FROM {s}WEB_DEMANDE WHERE WDMND_ID_INSTN = @n";
    }

    /// <summary>La base du greffe : celle de l'acceptation des avocats, plus les parties repertoriees, les dossiers des societes assignees et le reglage de leur nom.</summary>
    private static async Task PreparerSiteAsync(Banc b, string sirens)
    {
        await PreparerAcceptationAsync(b, "0", "0");
        await PreparerSuitesAsync(b, "0");
        async Task Neuve(string t, string sql) { await Lire(b.Greffe, $"IF OBJECT_ID('v2.{t}') IS NOT NULL DROP TABLE v2.{t}"); await Copier(b, sql, "v2." + t); }
        await Neuve("REPERTORIE", "SELECT * FROM dbo.REPERTORIE");
        await Neuve("WEB_DEMANDE", "SELECT TOP (0) * FROM dbo.WEB_DEMANDE");
        await Neuve("CHEF_DEMANDE", "SELECT TOP (0) * FROM dbo.CHEF_DEMANDE");
        await Lire(b.Greffe, "DELETE FROM rcs.Dossier; DELETE FROM rcs.Identite; DELETE FROM rcs.Personne; DELETE FROM soc.Reglage WHERE Code = 'PRT_LA_SOCIETE';");
        await Copier(b, $"SELECT DSSRC_ID_DSRCS Id, 'Rcs' Genre, DSSRC_ID_RPRTR IdIdentite, DSSRC_TYPE_RCS TypeRcs, DSSRC_NUM_GESTION NumeroGestion, DSSRC_SIREN Siren, DSSRC_DATE_IMMAT DateImmatriculation, DSSRC_DATE_RADIATION DateRadiation FROM DOSSIER_RCS WHERE DSSRC_SIREN IN ({sirens})", "rcs.Dossier");
        await Copier(b, $"""
            SELECT ENTRP_ID_RPRTR Id, ENTRP_ID_RPRTR IdPersonne, CONVERT(bit, 1) EstCourante, ENTRP_ID_ADRBS IdAdresse, ENTRP_FORME_JURIDIQUE_UTI FormeJuridique, ENTRP_SIREN SirenDeclare, ENTRP_PATRONYME Patronyme, ENTRP_PRENOM Prenom,
                CASE WHEN ENTRP_PATRONYME IS NULL THEN ENTRP_DESIGNATION END Denomination FROM ENTREPRISE WHERE ENTRP_ID_RPRTR IN (SELECT DSSRC_ID_RPRTR FROM DOSSIER_RCS WHERE DSSRC_SIREN IN ({sirens}))
            """, "rcs.Identite");
        foreach (var f in await Lire(b.Rig, "SELECT R_FORMEJURID_VALEUR v, R_FORMEJURID_ABREGE_EDIT a, R_FORMEJURID_GENRE g, R_FORMEJURID_COMPTA_C c FROM FORME_JURIDIQUE_UTI WHERE R_FORMEJURID_VALEUR <> ''"))
            await Lire(b.Greffe, "UPDATE ref.FormeJuridique SET LibelleAbrege = @a, EstMasculin = CASE WHEN @g = 'M' THEN 1 ELSE 0 END, AComptaC = CASE WHEN CONVERT(varchar(5), @c) IN ('1', 'O', 'True') THEN 1 ELSE 0 END WHERE Code = @v", ("@v", f["v"]), ("@a", f["a"]), ("@g", Convert.ToString(f["g"], CultureInfo.InvariantCulture)), ("@c", Convert.ToString(f["c"], CultureInfo.InvariantCulture)));
        foreach (var p in await Lire(b.Rig, "SELECT PARAM_VALEUR v FROM PARAMETRAGE WHERE PARAM_CODE = 'PRT_LA_SOCIETE'")) await Lire(b.Greffe, "INSERT INTO soc.Reglage (Code, Libelle, Valeur) VALUES ('PRT_LA_SOCIETE', 'PRT_LA_SOCIETE', @v)", ("@v", p["v"]));
        foreach (var annee in new[] { 2025, 2026 })
            foreach (var type in new[] { "FACT", "FACV3", "DMD", "JGAFF", "JRREF" })
                await Lire(b.Greffe, "IF NOT EXISTS (SELECT 1 FROM num.Compteur WHERE Type = @t AND Annee = @y) INSERT INTO num.Compteur (Type, Annee, Structure, CodageAnnee, Lettre, TailleChrono, Debut) VALUES (@t, @y, 'AC', 2, '', 6, 1)", ("@t", type), ("@y", annee));
    }
}
