using System.Globalization;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.Data.SqlClient;
using RigV3.Base;
using RigV3.Contrats.EcransGeneres;

namespace RigV3.Repetition;

/// <summary>
/// REJOUER UNE VRAIE ORDONNANCE PRÉSIDENTIELLE (demande OPE validée de RIG v2) DANS LA V3 et comparer (lot 21 du plan-9ec7f16d, 23/12/2026), comme RejouerAudience : la
/// référence est la copie de RIG v2 du jeu à soi ; la saisie de l'agent (code affaire, dates, parties, décision, déposant de la pièce, facturation) part par la route du
/// serveur. Comparés : la demande, ses dossiers, l'instance, les parties, la décision, les événements, les articles et les éditions.
/// </summary>
internal static partial class RejouerFormalite
{
    internal static async Task<int> OrdonnanceAsync(int idDemande, string adresse, string fichier, TextWriter sortie)
    {
        var jeu = JsonDocument.Parse(File.ReadAllText(fichier)).RootElement;
        string J(string nom) => jeu.GetProperty(nom).GetString()!;
        var chaine = new SqlConnectionStringBuilder(BaseJetable.ServeurDesBancs());
        if (!BaseJetable.EstServeurLocal(chaine.ConnectionString) || chaine.DataSource != J("serveur")
            || Path.GetFullPath(fichier).Equals(Path.GetFullPath(PreparationDonneesDev.FichierParDefaut), StringComparison.OrdinalIgnoreCase))
        {
            sortie.WriteLine("Refuse : --fichier doit nommer un jeu de dev A SOI, sur le SQL Server que RIGV3_SQL vise.");
            return 2;
        }
        chaine.InitialCatalog = J("copie");
        await using var v2 = new SqlConnection(chaine.ConnectionString);
        await v2.OpenAsync();
        chaine.InitialCatalog = J("baseV3");
        await using var v3 = new SqlConnection(chaine.ConnectionString);
        await v3.OpenAsync();

        var d = (await LireAsync(v2, "SELECT * FROM dbo.DEMANDE WHERE DMND_ID_DMND = @d AND DMND_CODE_PROSS = 'OPE' AND DMND_ETAT_DEMANDE = 'V'", ("@d", idDemande))).SingleOrDefault();
        if (d is null) { sortie.WriteLine($"Refuse : {idDemande} n'est pas une demande OPE validee de la copie."); return 2; }
        var jour = Convert.ToDateTime(d["DMND_DATE_VALIDATION"], CultureInfo.InvariantCulture).Date;
        var i = (await LireAsync(v2, "SELECT * FROM dbo.INSTANCE WHERE INSTN_NUM_ROLE = @r", ("@r", T(d, "DMND_NUM_INDICATIF")))).Single();
        var parties = await LireAsync(v2, """
            -- Un avocat sans abrege se designe par le numero de sa fiche, comme a l'ecran.
            SELECT p.*, ISNULL(NULLIF(RTRIM(m.MNDTR_ABREGE), ''), 'n° ' + CONVERT(varchar(12), m.MNDTR_ID_MNDTR)) AS MNDTR_ABREGE FROM dbo.PARTIE AS p LEFT JOIN dbo.MANDATAIRE AS m ON m.MNDTR_ID_MNDTR = p.PRT_ID_MNDTR_POS WHERE p.PRT_ID_INSTN = @i ORDER BY p.PRT_QUALIF_PARTIE, p.PRT_NUM_ORDRE
            """, ("@i", i["INSTN_ID_INSTN"]));
        var decisions = await LireAsync(v2, """
            SELECT dj.*, j.JUG_ABREGE FROM dbo.DECISION_JUDICIAIRE AS dj LEFT JOIN dbo.JUGE AS j ON j.JUG_ID_JUG = dj.DCJDC_ID_JUG WHERE dj.DCJDC_ID_INSTN = @i ORDER BY dj.DCJDC_NUM_ORDRE
            """, ("@i", i["INSTN_ID_INSTN"]));
        // Les evenements nes avec la demande : ceux que ses editions citent (sans edition quand l'agent n'a pas de piece : NOP et OPPIECES du jour) ; les suivants (signature, notification) viennent d'autres demandes.
        var evenements = await LireAsync(v2, """
            SELECT * FROM dbo.EVENEMENT_PROCEDURE WHERE EVNPR_ID_INSTN = @i AND EVNPR_SURVENU = 1
              AND (EVNPR_NUMERO_SOURCE IN (SELECT DMNED_VALEUR_ID_SOURCE FROM dbo.DEMANDE_EDITION WHERE DMNED_ID_DMND = @d AND DMNED_CODE_ENTITE_SOURCE = 'EVT_PROC')
                   OR (EVNPR_CODE_EVE_PRO IN ('NOP', 'OPPIECES') AND CAST(EVNPR_DATE AS date) = @j)) ORDER BY EVNPR_ID_EVNPR
            """, ("@i", i["INSTN_ID_INSTN"]), ("@d", idDemande), ("@j", jour));
        var articles = await LireAsync(v2, "SELECT ARTUT_ID_ARTUT, ARTUT_CODE_ARTICLE, ARTUT_QUANTITE, ARTUT_PRIX_UHT, ARTUT_NUMERO_FACTURE FROM dbo.ARTICLE_UTILISE WHERE ARTUT_NUM_DEMANDE = @n ORDER BY ARTUT_CODE_ARTICLE",
            ("@n", d["DMND_NUM_DEMANDE"]));
        // Facturee un autre jour (6689396 : validee le 30/05/2025, facturee le 03/06) : l'agent n'a pas facture a la saisie.
        if ((await LireAsync(v2, "SELECT MIN(FACTU_DATE_CREATION) AS le FROM dbo.FACTURE WHERE FACTU_NUM_DEMANDE = @n", ("@n", d["DMND_NUM_DEMANDE"]))).Single()["le"] is DateTime facturee && facturee.Date > jour)
        {
            sortie.WriteLine($"  ARTICLE_UTILISE : facturee le {facturee:dd/MM/yyyy}, apres la validation : non comparee");
            (articles, d["DMND_FACTURE"]) = ([], false);
        }

        var valeurs = new Dictionary<string, string>(StringComparer.Ordinal);
        void Saisir(string etape, string champ, string valeur) { if (valeur.Length > 0) valeurs[GesteEcran.Cle(etape, champ)] = valeur; }
        Saisir("Instance", "Code affaire", T(i, "INSTN_CODE_AFFAIRE"));
        Saisir("Instance", "Nature affaire", T(i, "INSTN_NATURE_AFFAIRE"));
        Saisir("Instance", "Nature particulière de l'affaire", T(i, "INSTN_NAT_AFF_PART"));
        Saisir("Instance", "Acte de saisine", T(i, "INSTN_CODE_ACTE_PROCE"));
        Saisir("Instance", "Date de l'acte", Jour(i["INSTN_DATE_ACTE"]));
        Saisir("Instance", "Saisine tribunal", Jour(i["INSTN_DATE_SAISINE_GREFFE"]));
        Saisir("Instance", "Note sur l'affaire", T(i, "INSTN_NOTE_AUDIENCE"));
        foreach (var p in parties.GroupBy(p => T(p, "PRT_QUALIF_PARTIE")[..1]).Select(g => g.First()))
        {
            var etape = T(p, "PRT_QUALIF_PARTIE")[0] switch { 'D' => "Demandeur", 'F' => "Défendeur", _ => "Intervenant" };
            Saisir(etape, "Civilité", T(p, "PRT_CIVILITE"));
            Saisir(etape, "Désignation", T(p, "PRT_DESIGNATION"));
            Saisir(etape, "N° de Siren", T(p, "PRT_SIREN"));
            Saisir(etape, "Avocat postulant", T(p, "MNDTR_ABREGE"));
            Saisir(etape, "Références de l'avocat", T(p, "PRT_REFERENCES_MANDATAIRE"));
            Saisir(etape, "Courriel", T(p, "PRT_ADRESSE_MAIL"));
            Saisir(etape, "Copie de la décision", Vrai(p["PRT_COPIE_DECISION"]) ? "Oui" : "Non");
            Saisir(etape, "Partie répertoriée", T(p, "PRT_ABREGE"));
            Saisir(etape, "Références", T(p, "PRT_REFERENCES"));
            // « R » ne se saisit pas : l'avocat choisi le pose (EtapesInstanceV2). Son avocat absent de la copie, le mode ne se retrouve pas.
            if (T(p, "PRT_MODE_PRESENTATION") is not "R" and var mode) Saisir(etape, "Représentation", mode);
            else if (T(p, "MNDTR_ABREGE").Length == 0) sortie.WriteLine($"  PARTIE : l'avocat de « {etape} » est absent de la copie.");
            Saisir(etape, "Qualifiant partie", T(p, "PRT_QUALIF_PARTIE"));
            Saisir(etape, "Date de naissance", Jour(p["PRT_DATE_NAISSANCE"]));
            Saisir(etape, "Greffe d'immatriculation", T(p, "PRT_CODE_GREFFE"));
            if (p["PRT_ID_DSRCS"] is null && p["PRT_ID_NINSC"] is null && p["PRT_ID_ADRBS"] is { } laSienne) (valeurs[GesteEcran.Cle(etape, "Adresse")], valeurs[GesteEcran.Cle(etape, "Code postal")], valeurs[GesteEcran.Cle(etape, "Ville")]) = await AdresseSaisieAsync(v2, laSienne);
            var autres = new List<string>();
            foreach (var a in parties.Where(a => a != p && T(a, "PRT_QUALIF_PARTIE")[..1] == T(p, "PRT_QUALIF_PARTIE")[..1]))
            {
                var (voie, cp, ville) = a["PRT_ID_DSRCS"] is null && a["PRT_ID_NINSC"] is null && a["PRT_ID_ADRBS"] is { } sienne ? await AdresseSaisieAsync(v2, sienne) : ("", "", "");
                autres.Add($"{T(a, "PRT_CIVILITE")} ; {T(a, "PRT_DESIGNATION")} ; {T(a, "PRT_SIREN")} ; {voie} ; {cp} ; {ville} ; {T(a, "MNDTR_ABREGE")} ; {(Vrai(a["PRT_COPIE_DECISION"]) ? "oui" : "non")} ; {Jour(a["PRT_DATE_NAISSANCE"])} ; {T(a, "PRT_CODE_GREFFE")}");
            }
            Saisir(etape, "Autres parties", string.Join('\n', autres));
        }
        if (decisions.FirstOrDefault() is { } dj)
        {
            Saisir("Décision", "Type de décision", T(dj, "DCJDC_TYPE_DECISION"));
            Saisir("Décision", "Juge", T(dj, "JUG_ABREGE"));
            Saisir("Décision", "Date prévue", Jour(dj["DCJDC_DATE_PREVUE"]));
            Saisir("Décision", "Copie exécutoire au demandeur", Vrai(dj["DCJDC_COPIE_EXECUTOIRE_DEMANDEUR"]) ? "Oui" : "");
            Saisir("Décision", "Copies facturées aux intervenants", T(dj, "DCJDC_NB_COPIE_FACT_INTERV") is "0" or "-1" ? "" : T(dj, "DCJDC_NB_COPIE_FACT_INTERV"));
        }
        var piece = evenements.FirstOrDefault(e => Vrai(e["EVNPR_AVEC_PIECE_NUMERISE"]));
        Saisir("Événements", "Pièce numérisée", piece is null ? "Non" : evenements.Any(e => T(e, "EVNPR_CODE_EVE_PRO") == "NOP" && !Vrai(e["EVNPR_AVEC_PIECE_NUMERISE"])) ? "Celle de la requête seulement" : "Oui");
        if (piece is not null) Saisir("Événements", "Déposant de la pièce", piece.TryGetValue("EVNPR_NOM_DEPOSANT_GED", out var nd) ? (nd as string ?? "").Trim() : "");
        Saisir("Facturation", "Mode de facturation", articles.Count == 0 ? "Ne pas facturer" : T(articles[0], "ARTUT_NUMERO_FACTURE").Length > 0 ? "Facturer" : "Tarifer");

        // Le client que l'agent a choisi : l'edition de la facture porte alors le numero de ce client ; proposee d'apres la partie ou son avocat, elle porte leur identifiant (ou rien).
        if ((await LireAsync(v2, """
            SELECT TOP (1) RTRIM(c.CLIEN_ABREGE) AS a, CASE WHEN e.DMNED_VALEUR_ID_DESTINATAIRE = CONVERT(varchar(12), c.CLIEN_ID_CLIEN) THEN 1 ELSE 0 END AS choisi FROM dbo.FACTURE AS f
            JOIN dbo.CLIENT AS c ON c.CLIEN_ID_CLIEN = f.FACTU_ID_CLIEN LEFT JOIN dbo.DEMANDE_EDITION AS e ON e.DMNED_ID_DMND = @d AND e.DMNED_LIBELLE_DOCUMENT = 'Facture'
            WHERE f.FACTU_NUM_DEMANDE = @n ORDER BY f.FACTU_NUMERO_FACTURE, e.DMNED_ID_DMNED
            """, ("@n", d["DMND_NUM_DEMANDE"]), ("@d", idDemande))).SingleOrDefault() is { } client && T(client, "choisi") == "1")
            Saisir("Facturation", "Client à facturer", T(client, "a"));
        // L'affranchissement (80x) que l'agent a retire du tableau de facturation : absent de la facture d'un titre qui le compose, il se dit a l'ecran par « Sans frais postaux ».
        if (articles.Count > 0 && !articles.Any(a => T(a, "ARTUT_CODE_ARTICLE").StartsWith("80", StringComparison.Ordinal))) Saisir("Facturation", "Sans frais postaux", "true");
        await RemettreReglagesAsync(v2, v3, d, i, decisions, sortie);
        var borne = (await LireAsync(v3, "SELECT (SELECT ISNULL(MAX(DMND_ID_DMND), 0) FROM {DEMANDE}) AS d")).Single()["d"];
        using var http = new HttpClient { BaseAddress = new Uri(adresse), Timeout = TimeSpan.FromMinutes(3) };
        http.DefaultRequestHeaders.Add("X-RigV3-Compte", J("compte"));
        var reponse = await http.PostAsJsonAsync(RoutesEcransGeneres.GestesPour(J("greffe"), "PROC_OPE"), new GesteEcran(TypeGeste.Creer, [], valeurs), new JsonSerializerOptions(JsonSerializerDefaults.Web));
        sortie.WriteLine($"OPE {idDemande} (rôle {T(i, "INSTN_NUM_ROLE")}, {T(i, "INSTN_CODE_AFFAIRE")}) : {(int)reponse.StatusCode}");
        sortie.WriteLine("  " + await reponse.Content.ReadAsStringAsync());
        var neuve = (await LireAsync(v3, "SELECT TOP (1) * FROM {DEMANDE} WHERE DMND_ID_DMND > @n AND DMND_CODE_PROSS = 'OPE' ORDER BY DMND_ID_DMND", ("@n", borne))).SingleOrDefault();
        if (!reponse.IsSuccessStatusCode || neuve is null) { sortie.WriteLine("  REFUSEE par la V3 : rien a comparer."); return 1; }
        var instance = (await LireAsync(v3, "SELECT * FROM v2.INSTANCE WHERE INSTN_ID_AFFRE = @a", ("@a", neuve["DMND_ID_AFFRE"]))).Single();

        // Ce que la signature et les demandes suivantes posent sur l'instance et la decision, apres la saisie.
        foreach (var c in new[] { "INSTN_ETAT_INSTANCE", "INSTN_ETAT_INFO", "INSTN_NUM_ROLE", "INSTN_NUM_REP_GENERAL", "INSTN_DATE_EXPERIAN", "INSTN_DATE_MAJ_INFOG", "INSTN_TOP_EXPERIAN", "INSTN_DATE_DERNIERE_MODIF" }) i.Remove(c);
        foreach (var dec in decisions)
            foreach (var c in new[] { "DCJDC_ETAT_REDACTION", "DCJDC_ETAT_DIFFUSION", "DCJDC_ETAT_STABILITE", "DCJDC_DATE", "DCJDC_NUM_REPERTOIRE", "DCJDC_SENS_GENERAL", "JUG_ABREGE" }) dec.Remove(c);
        // Une date saisie n'est pas « du jour » : comparee telle quelle ; l'ecran date d'aujourd'hui une decision que l'agent a laissee sans date prevue.
        if (i["INSTN_DATE_SAISINE_GREFFE"] is DateTime ds && ds.Date == jour) (i["INSTN_DATE_SAISINE_GREFFE"], instance["INSTN_DATE_SAISINE_GREFFE"]) = (null, Jour(instance["INSTN_DATE_SAISINE_GREFFE"]) == Jour(ds) ? null : "autre");
        foreach (var dec in decisions.Where(x => x["DCJDC_DATE_PREVUE"] is null)) { sortie.WriteLine("  DECISION_JUDICIAIRE : date prévue laissée vide par l'agent de RIG v2"); dec.Remove("DCJDC_DATE_PREVUE"); }
        var ecarts = 0;
        async Task Comparer(string table, List<Dictionary<string, object?>> avant, List<Dictionary<string, object?>> apres) => ecarts += await ComparerLignesAsync(v2, v3, jour, table, avant, apres, sortie);
        await Comparer("DEMANDE", [d], [neuve]);
        await Comparer("DOSSIER_DEMANDE", await LireAsync(v2, "SELECT DSSDM_CODE_SEQUENCEUR FROM dbo.DOSSIER_DEMANDE WHERE DSSDM_ID_DMND = @d ORDER BY 1", ("@d", idDemande)),
            await LireAsync(v3, "SELECT DSSDM_CODE_SEQUENCEUR FROM {DOSSIER_DEMANDE} WHERE DSSDM_ID_DMND = @d ORDER BY 1", ("@d", neuve["DMND_ID_DMND"])));
        await Comparer("INSTANCE", [i], [instance]);
        var id = instance["INSTN_ID_INSTN"];
        await Comparer("PARTIE", parties, await LireAsync(v3, "SELECT * FROM v2.PARTIE WHERE PRT_ID_INSTN = @i ORDER BY PRT_QUALIF_PARTIE, PRT_NUM_ORDRE", ("@i", id)));
        await Comparer("DECISION_JUDICIAIRE", decisions, await LireAsync(v3, "SELECT * FROM v2.DECISION_JUDICIAIRE WHERE DCJDC_ID_INSTN = @i ORDER BY DCJDC_NUM_ORDRE", ("@i", id)));
        await Comparer("EVENEMENT_PROCEDURE", evenements, await LireAsync(v3, "SELECT * FROM {EVENEMENT_PROCEDURE} WHERE EVNPR_ID_INSTN = @i ORDER BY EVNPR_ID_EVNPR", ("@i", id)));
        var factures = await LireAsync(v3, "SELECT ARTUT_CODE_ARTICLE, ARTUT_QUANTITE, ARTUT_PRIX_UHT FROM v2.ARTICLE_UTILISE WHERE ARTUT_NUM_DEMANDE = @n ORDER BY ARTUT_CODE_ARTICLE", ("@n", neuve["DMND_NUM_DEMANDE"]));
        // L'affranchissement 802 a change de prix (1,97 en 2025, 2,16 en 2026) : chacun au sien.
        foreach (var a in articles.Concat(factures).Where(a => T(a, "ARTUT_CODE_ARTICLE") == "802" && Convert.ToDecimal(a["ARTUT_PRIX_UHT"], CultureInfo.InvariantCulture) is 1.97m or 2.16m)) a["ARTUT_PRIX_UHT"] = "AU TARIF";
        await Comparer("ARTICLE_UTILISE", articles, factures);
        const string ordre = "ORDER BY DMNED_LIBELLE_DOCUMENT, DMNED_CODE_ENTITE_DESTINATAIRE";
        var nees = await LireAsync(v2, $"SELECT * FROM dbo.DEMANDE_EDITION WHERE DMNED_ID_DMND = @d AND DMNED_DATE_CREATION < DATEADD(minute, 30, @j) {ordre}", ("@d", idDemande), ("@j", d["DMND_DATE_VALIDATION"]));
        // Une edition non imprimee perd sa source quand l'agent l'a decochee au tableau des editions (meme regle que RejouerAudience.cs) : comparee sur le reste.
        foreach (var n in nees.Where(n => !Vrai(n["DMNED_IMPRESSION"]) && T(n, "DMNED_CODE_ENTITE_SOURCE").Length == 0)) foreach (var c in new[] { "DMNED_CODE_ENTITE_SOURCE", "DMNED_IMPRESSION", "DMNED_MODE_ENVOI" }) n.Remove(c);
        foreach (var n in nees) foreach (var c in n.Keys.Where(c => PoseesApresAudience.Any(p => c.Contains("DMNED_" + p, StringComparison.Ordinal))).ToList()) n.Remove(c);
        // Le destinataire de la facture est le client que l'agent a choisi (son compte, ou la partie) : l'ecran le propose, l'agent le change.
        foreach (var n in nees.Where(n => T(n, "DMNED_LIBELLE_DOCUMENT") == "Facture")) foreach (var c in new[] { "DMNED_CODE_ENTITE_DESTINATAIRE", "DMNED_VALEUR_ID_DESTINATAIRE", "DMNED_DESIGNATION_DESTINATAIRE", "DMNED_BLOC_ADRESSE_DESTINATAIRE" }) n.Remove(c);
        // L'ordonnance s'imprimait a la validation jusqu'a l'automne 2025 (22 sur 22 au tirage du lot 23, 7 LOT2_OP_REP_AG sur 7) ; le juge la signe depuis a l'ecran, elle ne s'imprime plus (5 sur 5 en mars 2026).
        if (jour < new DateTime(2025, 11, 1))
            foreach (var n in nees.Where(n => T(n, "DMNED_CODE_ENTITE_SOURCE") == "DECI_JUDICIAIRE" && Vrai(n["DMNED_IMPRESSION"]))) { n.Remove("DMNED_IMPRESSION"); sortie.WriteLine("  DEMANDE_EDITION : ordonnance imprimee avant la signature a l'ecran, impression non comparee"); }
        if (nees.Count == 0) sortie.WriteLine("  DEMANDE_EDITION : aucune edition d'origine dans la copie : non comparee");
        else await Comparer("DEMANDE_EDITION", nees, await LireAsync(v3, $"SELECT * FROM v2.DEMANDE_EDITION WHERE DMNED_ID_DMND = @d {ordre}", ("@d", neuve["DMND_ID_DMND"])));
        sortie.WriteLine($"  OPE {idDemande} : {ecarts} ecart(s)");
        return ecarts == 0 ? 0 : 4;
    }

    /// <summary>La voie, le code postal et la ville d'une partie, tels que l'agent les saisit.</summary>
    private static async Task<(string Voie, string CodePostal, string Ville)> AdresseSaisieAsync(SqlConnection v2, object id)
    {
        var a = await AdresseAsync(v2, id);
        return Voie(a).Length > 0 && T(a, "ADRBS_CODE_POSTAL").Length == 5 && T(a, "ADRBS_LOCALITE_POSTALE").Length > 0 ? (Voie(a), T(a, "ADRBS_CODE_POSTAL"), T(a, "ADRBS_LOCALITE_POSTALE")) : ("", "", "");
    }

    /// <summary>
    /// Ce que le greffe a change depuis la demande, rendu au jeu (le sien, jamais la copie) : le juge parti (JUG_ACTIF), le code affaire retire de la saisie (IPCADSO, le 18/03/2026, lendemain de sa derniere
    /// demande), les evenements que le code affaire cree (OPRAG, OPINJFEP, OPNMA : regles les 20/10 et 24/12/2025 ; avant, RIG v2 n'en ecrivait pas tous). La V3 lit ces reglages : elle suit ceux du jour.
    /// </summary>
    private static async Task RemettreReglagesAsync(SqlConnection v2, SqlConnection v3, Dictionary<string, object?> d, Dictionary<string, object?> i, List<Dictionary<string, object?>> decisions, TextWriter sortie)
    {
        foreach (var juge in decisions.Select(x => T(x, "JUG_ABREGE")).Where(x => x.Length > 0).Distinct())
            await ExecuterSqlAsync(v3, "UPDATE pcol.Magistrat SET EstActif = 1 WHERE EstParquet = 0 AND Abrege = @j", ("@j", juge));
        var code = (await LireAsync(v2, "SELECT R_CODEAFFAIR_DATE_MODIF AS le, R_CODEAFFAIR_CODE_EVE_PRO_CREA AS ev FROM dbo.CODE_AFFAIRE WHERE R_CODEAFFAIR_VALEUR = @c", ("@c", i["INSTN_CODE_AFFAIRE"]))).Single();
        var evenements = T(code, "ev");
        if (code["le"] is DateTime le && le > Convert.ToDateTime(d["DMND_DATE_VALIDATION"], CultureInfo.InvariantCulture))
        {
            var ecrits = (await LireAsync(v2, "SELECT RTRIM(EVNPR_CODE_EVE_PRO) AS c FROM dbo.EVENEMENT_PROCEDURE WHERE EVNPR_ID_INSTN = @i AND EVNPR_CODE_EVE_PRO IN ('NOP', 'OPPIECES') ORDER BY EVNPR_ID_EVNPR", ("@i", i["INSTN_ID_INSTN"]))).Select(e => T(e, "c"));
            evenements = string.Join(';', ecrits.Distinct());
            sortie.WriteLine($"  CODE_AFFAIRE {T(i, "INSTN_CODE_AFFAIRE")} : regle le {le:dd/MM/yyyy}, apres la demande ; evenements d'alors « {evenements} »");
        }
        await ExecuterSqlAsync(v3, "UPDATE v2.CODE_AFFAIRE SET R_CODEAFFAIR_UTILISABLE_SAISIE = 1, R_CODEAFFAIR_CODE_EVE_PRO_CREA = @e WHERE R_CODEAFFAIR_VALEUR = @c", ("@e", evenements.Length > 0 ? evenements : null), ("@c", i["INSTN_CODE_AFFAIRE"]));
    }
}
