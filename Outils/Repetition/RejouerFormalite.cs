using System.Globalization;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.Data.SqlClient;
using RigV3.Base;
using RigV3.Contrats.EcransGeneres;
using RigV3.Serveur.Import;

namespace RigV3.Repetition;

/// <summary>
/// REJOUER UNE VRAIE FORMALITE DE RIG v2 DANS LA V3, ET COMPARER CE QUE LES DEUX ONT ECRIT (lot 3 du plan-9ec7f16d, 22/12/2026).
///
/// CE QU'IL FAIT : lit dans la base V2 (RIG_DEV, SELECT seul) une immatriculation ou une reprise VALIDEE ; en refait la saisie de l'ecran V3 ; pose une
/// demande recue du meme code dans SA copie de dev ; joue « Valider la formalité » par la route du serveur ; relit les lignes ecrites, table par
/// table, et dit chaque colonne dont la valeur differe. Rien n'est ecrit dans la base V2, ni dans le jeu de dev partage : l'outil refuse le fichier
/// de l'utilisateur (donnees-dev.json) et tout serveur hors de ce poste.
///
/// CE QUI EST COMPARE A LA FORME, pas a la valeur : un numero (gestion, chronologique, depot, facture...) garde ses lettres et sa longueur, ses
/// chiffres deviennent 9 ; le jour de la validation devient JOUR des deux cotes ; une adresse vaut son code postal et sa commune ; un vide, un zero et un
/// faux se valent. CE QUI N'EST PAS COMPARE : les identifiants, et les colonnes qu'un AUTRE service de RIG v2 remplit apres la validation
/// (<see cref="PoseesApres"/> : numerisation, transmissions, reponse du casier, bordereau BODACC, comptabilisation).
/// La sortie porte de vrais noms : elle ne se commite pas.
/// </summary>
internal static partial class RejouerFormalite
{
    internal const string Source = "Server=SQL-DEV\\DEV;Database=RIG_DEV;Integrated Security=True;TrustServerCertificate=True;ApplicationIntent=ReadOnly;Application Name=RigV3.RejouerFormalite";

    private static readonly string[] PoseesApres =
    [
        "ETAT_TRANSMISSION", "DATE_MODIF_FLAG_TRANS", "GUID", "GED", "INPI_ETAT", "INFOGREFFE", "EDI_", "VIDI", "ARCHIV", "ENVOI_CJN", "RETOUR_CJN", "ETAT_CJN", "RECEP_REJET", "CODE_REJET", "NUMERO_SOURCE",
        "COM_INSEE", "ARROND", "NUMERISE", "NBR_PAGES", "DEMAT", "EMPREINTE", "PAGE_GARDE", "COMPTABILISATION", "SIGN_", "FLUX_XML", "DATE_CREA_XML", "ETAT_XML", "BORDEREAU", "DATE_ENVOI", "DATE_PUBLICITE", "ETAT_ELECT", "BDCCR_NUM_FACTURE", "NUMERO_ANNONCE", "DATE_FACTURE", "MONTANT_FACTURE", "DEVISE_FACTURE", "INFOG_ETAT",
        "CSRJD_DATE_HEURE_CREATION", "ARRIVEE_SAISIE", "FOCUS",
        "ETAT_BODACC", "PARUTION", "NOM_UTILISATEUR", "UTLST", "NOM_FILE", "DESTINATION_PHYSIQUE", "DATE_EDT", "DATE_TRANSMISSION", "ETAT_TRS", "ETAT_EDT", "DATE_TVA", "TRANSFERER", "TRANSFERE",
        "URL_ANNONCE", "IDENTIFIANT_CLIENT", "DESIGNATION_FACTURATION", "ADRESSE_FACTURATION", "POSTAL_FACTURATION", "POSTALE_FACTURATION", "PAYS_FACTURATION", "REFERENCES_CLIENT", "NOM_DOMAINE",
        // Le rang d'un acte est son rang de saisie : les champs dates de l'ecran V3 passent avant sa grille.
        "ACTDP_NUM_ORDRE",
        // Le client facture est un client du jeu, pas celui de la formalite : son adresse n'est pas la sienne.
        "FACTU_ID_ADRBS",
        // RIG v2 ne le remplit jamais (0 des 1 105 dirigeants personnes morales des B1_C et D1 depuis 2025) : le SIREN est sur DIRIGEANT_PM. Le modele neuf n'a qu'une colonne pour les deux.
        "DRGNT_NUM_SIREN",
    ];

    /// <summary>Une table comparee : son nom V2, le FROM ... WHERE de chaque cote (@d = la demande, @s = le dossier, @a et @b = les deux actions), l'ordre des lignes.</summary>
    private sealed record Table(string Nom, string V2, string V3, string Ordre);

    /// <summary>La table V3 qui remplace <paramref name="v2"/>, ses colonnes sous leur nom V2 : la carte de l'import (<see cref="ModeleNeuf"/>) ; v2.&lt;TABLE&gt; si elle n'a pas bouge.</summary>
    private static string Cote(string v2) => v2 == "EXPRIMER" ? "(SELECT Id AS X_EXPRM_ID_DMND, IdClient AS X_EXPRM_ID_CLIEN, ReferenceClient AS X_EXPRM_REFERENCES, AttentionClient AS X_EXPRM_ALATTENTION FROM rcs.Demande WHERE IdClient IS NOT NULL) AS EXPRIMER" : ModeleNeuf.DeV2(v2) is not { } t ? $"v2.{v2}"
        : $"(SELECT {t.ColonnesSousNomsV2("f")}{(v2 == "MENTION_OBSERVATION" ? ", f.Texte AS OBSRC_TEXTE_MENTION" : "")} FROM {t.Cible} AS f WHERE {t.FiltreSur("f")}) AS {v2}";

    /// <summary>Le dossier <c>@s</c> de la demande de numero <c>@n</c>, pose ou change.</summary>
    private const string SonDossier = "DELETE o FROM rcs.DemandeObjet AS o JOIN rcs.Demande AS d ON d.Id = o.IdDemande WHERE d.NumeroDemande = @n AND o.Nature = 'Dossier' AND o.Role = 'Principal'; "
        + "INSERT INTO rcs.DemandeObjet (IdDemande, Nature, Role, IdDossier) SELECT Id, 'Dossier', 'Principal', @s FROM rcs.Demande WHERE NumeroDemande = @n AND @s IS NOT NULL;";

    /// <summary>« {DEMANDE} » et « {DOSSIER_DEMANDE} » dans une requete posee a la base V3 : la demande et ce qu'elle concerne, sous leurs noms V2 (<see cref="Cote"/>), pour les lire seulement.</summary>
    private static string SousNomsV2(string sql) => Demandes.Replace(sql, m => m.Groups[2] is { Success: true } alias ? Cote(m.Groups[1].Value)[..^m.Groups[1].Length] + alias.Value : Cote(m.Groups[1].Value));

    private static readonly System.Text.RegularExpressions.Regex Demandes = new(@"\{(DEMANDE_EDITION|LIGNE_EDITION|DEMANDE|FACTURE|EDI_IS_DEBITEUR|EDI_IS_LOT|ARTICLE_UTILISE|DOSSIER_DEMANDE|ARRIVEE|LIGNE_RAPP_GENE|EVENEMENT_PROCEDURE|DEPOT_PC|DEPOT_RCS|INSTANCE|DECISION_JUDICIAIRE|CHEF_DEMANDE|PARTIE|CREANCE_PC|CREANCE_TRANSITOIRE)\}(?: AS (\w+))?");

    /// <summary>La meme requete des deux cotes, ecrite avec les noms V2 : « {EVENEMENT_RCS} » est la table V2 d'un cote, <see cref="Cote"/> de l'autre.</summary>
    private static Table Meme(string nom, string filtre, string ordre)
    {
        var requete = $"* FROM {{{nom}}} WHERE {filtre}";
        return new(nom, Tableaux.Replace(requete, m => "dbo." + m.Groups[1].Value), Tableaux.Replace(requete, m => Cote(m.Groups[1].Value)), ordre);
    }

    private static readonly System.Text.RegularExpressions.Regex Tableaux = new(@"\{([A-Z_0-9]+)\}");
    private const string Actions = "(SELECT {0} FROM {{ACTION_RCS}} WHERE ACTRC_ID_ACTRC IN (@a, @b))", UneAction = "(SELECT {0} FROM {{ACTION_RCS}} WHERE ACTRC_ID_ACTRC = @a)";
    private static string De(string modele, string colonne) => string.Format(CultureInfo.InvariantCulture, modele, colonne);

    private static readonly Table[] Tables =
    [
        Meme("DEMANDE", "DMND_ID_DMND = @d", "DMND_ID_DMND"),
        Meme("DOSSIER_RCS", "DSSRC_ID_DSRCS = @s", "DSSRC_NUM_GESTION"),
        Meme("INSCRIT_PP", "INSPP_ID_DSRCS = @s", "INSPP_ID_INSPP"),
        Meme("INSCRIT_PM", "INSPM_ID_DSRCS = @s", "INSPM_ID_INSPM"),
        Meme("CAPITAL", "CPTL_ID_INSPM IN (SELECT INSPM_ID_INSPM FROM {INSCRIT_PM} WHERE INSPM_ID_DSRCS = @s)", "CPTL_ID_CPTL"),
        Meme("ACTION_RCS", "ACTRC_ID_ACTRC IN (@a, @b)", "ACTRC_ID_ACTRC"),
        Meme("EVENEMENT_RCS", "EVNRC_ID_ACTRC IN (@a, @b)", "EVNRC_NUM_ORDRE"),
        Meme("INSCRIPTION_RCS", "INSRC_ID_INSRC IN " + De(Actions, "ACTRC_ID_INSRC"), "INSRC_ID_INSRC"),
        Meme("DEPOT_RCS", "DPTRC_ID_DPTRC IN " + De(UneAction, "ACTRC_ID_DPTRC"), "DPTRC_ID_DPTRC"),
        Meme("ACTE_DEPOSE", "ACTDP_ID_DPTRC IN " + De(UneAction, "ACTRC_ID_DPTRC"), "ACTDP_ABREGE_PIECE"),
        Meme("MENTION_OBSERVATION", "MNTOB_ID_ACTRC IN (@a, @b)", "MNTOB_NUM_ORDRE"),
        // Le texte de la mention : OBSERVATION_RCS d'un cote, rcs.Mention.Texte de l'autre.
        new("OBSERVATION_RCS", "OBSRC_TEXTE_MENTION FROM dbo.OBSERVATION_RCS JOIN dbo.MENTION_OBSERVATION ON MNTOB_ID_OBSRC = OBSRC_ID_OBSRC WHERE MNTOB_ID_ACTRC IN (@a, @b)",
            $"OBSRC_TEXTE_MENTION FROM {Cote("MENTION_OBSERVATION")} WHERE MNTOB_ID_ACTRC IN (@a, @b)", "MNTOB_NUM_ORDRE"),
        Meme("ETABLISSEMENT", "ETBLS_ID_DSRCS = @s", "ETBLS_TYPE_ADRESSE"),
        Meme("ACTIVITE", "ACTVT_ID_DSRCS = @s", "ACTVT_ID_ACTVT"),
        Meme("ACTIVITE", "ACTVT_ID_ACTVT IN (SELECT ETBLS_ID_ACTVT FROM {ETABLISSEMENT} WHERE ETBLS_ID_DSRCS = @s)", "ACTVT_ID_ACTVT"),
        // Le fonds repris (vente ou location-gerance) et l'ancien exploitant.
        Meme("MUTATION_FONDS", "MTFND_ID_MTFND IN (SELECT ETBLS_ID_MTFND FROM {ETABLISSEMENT} WHERE ETBLS_ID_DSRCS = @s)", "MTFND_ID_MTFND"),
        Meme("LOI_1956", "LOI56_ID_LOI56 IN (SELECT ETBLS_ID_LOI56 FROM {ETABLISSEMENT} WHERE ETBLS_ID_DSRCS = @s)", "LOI56_ID_LOI56"),
        Meme("ENTOURAGE", "ENTRG_ID_ETBLS IN (SELECT ETBLS_ID_ETBLS FROM {ETABLISSEMENT} WHERE ETBLS_ID_DSRCS = @s)", "ENTRG_ID_ENTRG"),
        Meme("DIRIGEANT", "DRGNT_ID_DSRCS = @s", "DRGNT_NUM_ORDRE"),
        Meme("DIRIGEANT_PP", "DRGPP_ID_DRGNT IN (SELECT DRGNT_ID_DRGNT FROM {DIRIGEANT} WHERE DRGNT_ID_DSRCS = @s)", "DRGPP_PATRONYME, DRGPP_PRENOMS_ETAT_CIVIL"),
        Meme("BENEFICIAIRE_EFFECTIF", "BENEF_ID_DSRCS = @s", "BENEF_ID_BENEF"),
        Meme("BEN_EFFEC_MODAL_CTRL", "BENMC_ID_BENEF IN (SELECT BENEF_ID_BENEF FROM {BENEFICIAIRE_EFFECTIF} WHERE BENEF_ID_DSRCS = @s)", "BENMC_ID_BENMC"),
        Meme("CASIER_JUDICIAIRE", "CSRJD_ID_ACTRC = @a", "CSRJD_NUM_ORDRE"),
        Meme("EXERCICE", "EXRCC_ID_DSRCS = @s", "EXRCC_NUM_ORDRE"),
        Meme("BODACC", "BDCCR_ID_BDCRC IN " + De(UneAction, "ACTRC_ID_BDCRC"), "BDCCR_ID_BDCRC"),
        Meme("BODACC_RCS_XML", "BDCRCX_ID_BDCRC IN " + De(UneAction, "ACTRC_ID_BDCRC"), "BDCRCX_ID_BDCRCX"),
        Meme("FACTURE", "FACTU_NUM_DEMANDE = @n", "FACTU_NUMERO_FACTURE"),
        Meme("ARTICLE_UTILISE", "ARTUT_NUM_DEMANDE = @n", "ARTUT_ID_ARTUT"),
        Meme("LIGNE_EDITION", "LGEDT_ID_DMND = @d AND LGEDT_CODE_MODELE_DOC NOT LIKE 'ARECLA%'", "LGEDT_NUM_ORDRE, LGEDT_CODE_MODELE_DOC"),
    ];

    /// <summary>L'ecran V3 qui saisit chaque code processus de RIG v2.</summary>
    private static string? Ecran(string code) => code switch
    {
        _ when EstImmatSociete(code) => "PROC_IMMAT",
        "A1_C" or "A1_T" or "I1" or "A1_A" or "A1_L" => "PROC_IMMATPP",
        "IAC" => "PROC_IMMATAC",
        "B2" or "C2" or "D2" => "PROC_IMMATSEC",
        "REPRIPM" or "REPRIPM2" or "REPRIPP" or "REPRIPP2" or "REPRIAC" => "PROC_REPRIPM",
        "MB1" or "MD1" or "MB2" or "MY" or "MC1" or "MC2" or "MD2" or "MD1B1" or "MB1D1" or "MB1B2" or "MD1D2" or "MD2B2" => "PROC_MB1",
        "MA1" or "MAC" or "MA2" or "MI1" or "MA1A2" => "PROC_MA1",
        _ when EstRadiation(code) => "PROC_RADIATION",
        _ => null,
    };

    private static bool EstImmatSecondaire(string code) => code is "B2" or "C2" or "D2";

    /// <summary>Une immatriculation principale de societe, par creation, achat, location-gerance ou transfert ; et ses transferts.</summary>
    private static bool EstImmatSociete(string code) => code is "B1_C" or "B1_T" or "B1_A" or "B1_L" or "B1_TA" or "B1_TL" or "C1" or "D1" or "D1_T";

    /// <summary>Rend 0 sans ecart, 4 avec, 1 si la V3 refuse la saisie, 2 pour une demande ou un jeu inutilisable.</summary>
    internal static async Task<int> ExecuterAsync(int idDemande, string adresse, string fichier, TextWriter sortie, string? source = null)
    {
        if (await OuvrirJeuAsync(fichier, sortie, source) is not { } bases) return 2;
        await using var v2 = bases.V2;
        await using var v3 = bases.V3;

        var d = (await LireAsync(v2, "SELECT * FROM dbo.DEMANDE WHERE DMND_ID_DMND = @d", ("@d", idDemande))).SingleOrDefault();
        if (d is null || T(d, "DMND_ETAT_DEMANDE") != "V" || Ecran(T(d, "DMND_CODE_PROSS")) is not { } ecran)
        {
            sortie.WriteLine($"Refuse : la demande {idDemande} n'est pas une immatriculation, une reprise ni une modification de societe validee.");
            return 2;
        }
        var code = T(d, "DMND_CODE_PROSS");
        var dossier = Convert.ToInt32(d["DMND_ID_DSRCS"], CultureInfo.InvariantCulture);
        foreach (var t in await LireAsync(v3, "SELECT Code, Libelle FROM ref.TypeVoie")) TypesVoie[T(t, "Code")] = T(t, "Libelle");
        _jourSource = Convert.ToDateTime(d["DMND_DATE_VALIDATION"], CultureInfo.InvariantCulture).Date;
        if (EstRadiation(code)) return await RadiationAsync(v2, v3, d, dossier, code, adresse, bases.Greffe, bases.Compte, sortie);
        if (ecran is "PROC_MB1" or "PROC_MA1") return await ModificationAsync(v2, v3, d, dossier, code, adresse, bases.Greffe, bases.Compte, sortie);
        if (code == "A1_T" && !DOrigine(await LireAsync(v2, "SELECT * FROM dbo.ETABLISSEMENT WHERE ETBLS_ID_DSRCS = @s ORDER BY ETBLS_ID_ETBLS", ("@s", dossier)), d, "ETBLS").Any(e => T(e, "ETBLS_TYPE_ADRESSE") == "AEPP"))
        {
            sortie.WriteLine($"  {code} {idDemande} : 1 ecart(s) -- NON REJOUEE, le dossier de RIG v2 ne garde pas l'ancien etablissement que l'ecran demande");
            return 2;
        }
        var valeurs = await SaisieAsync(v2, v3, d, dossier, code);
        valeurs[EtatAction] = T((await LireAsync(v2, "SELECT ACTRC_ETAT_ACTION FROM dbo.ACTION_RCS WHERE ACTRC_ID_ACTRC = @a", ("@a", d["DMND_ID_ACTRC"]))).FirstOrDefault() ?? [], "ACTRC_ETAT_ACTION");
        var numero = await PoserDemandeAsync(v2, v3, d, code, dossier, valeurs);
        valeurs.Remove(EtatAction);
        valeurs["Demande reçue › N° de la demande"] = numero;
        foreach (var vide in valeurs.Where(v => v.Value.Length == 0).Select(v => v.Key).ToList()) valeurs.Remove(vide);

        using var http = new HttpClient { BaseAddress = new Uri(adresse), Timeout = TimeSpan.FromMinutes(3) };
        http.DefaultRequestHeaders.Add("X-RigV3-Compte", bases.Compte);
        var json = new JsonSerializerOptions(JsonSerializerDefaults.Web);
        var route = RoutesEcransGeneres.GestesPour(bases.Greffe, ecran);
        var reprise = code.StartsWith("REPRI", StringComparison.Ordinal);
        if (!reprise) await ReclamerAsync(http, route, json, v2, d, valeurs, sortie);
        var suites = await SuitesAsync(v2, d);
        var reponse = await http.PostAsJsonAsync(route, new GesteEcran(TypeGeste.Creer, [], valeurs), json);
        var texte = await reponse.Content.ReadAsStringAsync();
        sortie.WriteLine($"{code} {idDemande} -> {ecran}, demande {numero} : {(int)reponse.StatusCode}");
        sortie.WriteLine("  " + texte);
        var ecrite = (await LireAsync(v3, "SELECT * FROM {DEMANDE} WHERE DMND_NUM_DEMANDE = @n", ("@n", numero))).Single();
        if (!reponse.IsSuccessStatusCode || T(ecrite, "DMND_ETAT_DEMANDE") != "V") { sortie.WriteLine("  REFUSEE par la V3 : rien a comparer."); return 1; }

        var (ecarts, vecus) = (0, new List<string>());
        var (jourV2, jourV3) = (Convert.ToDateTime(d["DMND_DATE_VALIDATION"], CultureInfo.InvariantCulture).Date, Convert.ToDateTime(ecrite["DMND_DATE_VALIDATION"], CultureInfo.InvariantCulture).Date);
        var articles = Tables.Single(t => t.Nom == "ARTICLE_UTILISE");
        var (articlesV2, articlesV3) = (await LignesAsync(v2, articles.V2, articles.Ordre, d), await LignesAsync(v3, articles.V3, articles.Ordre, ecrite));
        var factures = Tables.Single(t => t.Nom == "FACTURE");
        var (facturesV2, facturesV3) = (await LignesAsync(v2, factures.V2, factures.Ordre, d), await LignesAsync(v3, factures.V3, factures.Ordre, ecrite));
        await AuTarifAsync(v2, articlesV2, facturesV2, jourV2, vraie: true);
        await AuTarifAsync(v2, articlesV3, facturesV3, jourV3, vraie: false);
        if (!articlesV3.Any(a => T(a, "ARTUT_CODE_ARTICLE") == "801") && RetirerAffranchissement(articlesV2)) sortie.WriteLine("  NON COMPARE : l'affranchissement 801 des reclamations, que RIG v2 ne facture plus depuis juillet 2025");
        // Un geste change le rang des mentions : AIRM et AAAAC precedent ou suivent BEF selon l'etape saisie d'abord (419 fois et 373) ; elles se comparent alors par code.
        var parCode = !reprise && (await LireAsync(v2, "SELECT 1 AS n FROM dbo.MENTION_OBSERVATION WHERE MNTOB_ID_ACTRC = @a AND MNTOB_CODE_MENTION IN ('AIRM', 'AAAAC')", ("@a", d["DMND_ID_ACTRC"]))).Count > 0;
        foreach (var brute in Tables)
        {
            var t = parCode && brute.Nom is "MENTION_OBSERVATION" or "OBSERVATION_RCS" ? brute with { Ordre = "MNTOB_CODE_MENTION, MNTOB_NUM_ORDRE" } : brute;
            // Une reprise ne touche que la demande, les dates du dossier et les editions : son dossier n'est pas le meme des deux cotes.
            if (reprise && t.Nom is not ("DEMANDE" or "DOSSIER_RCS" or "FACTURE" or "ARTICLE_UTILISE" or "LIGNE_EDITION")) continue;
            var avant = t.Nom == "ARTICLE_UTILISE" ? articlesV2 : t.Nom == "FACTURE" ? facturesV2 : await LignesAsync(v2, t.V2, t.Ordre, d);
            var apres = t.Nom == "ARTICLE_UTILISE" ? articlesV3 : t.Nom == "FACTURE" ? facturesV3 : await LignesAsync(v3, t.V3, t.Ordre, ecrite);
            if (t.Nom == "ETABLISSEMENT") (avant, apres) = (DOrigine(avant, d, "ETBLS"), DOrigine(apres, ecrite, "ETBLS"));
            if (t.Nom == "DIRIGEANT") avant = DOrigine(avant, d, "DRGNT");
            if (avant.Count != apres.Count)
            {
                if (Vecu(t.Nom, "", suites) is { } cause) vecus.Add($"{t.Nom} : {avant.Count} et {apres.Count} ligne(s) [{cause}]");
                else { ecarts++; sortie.WriteLine($"  ECART {t.Nom} : {avant.Count} ligne(s) en V2, {apres.Count} en V3"); }
            }
            for (var i = 0; i < Math.Min(avant.Count, apres.Count); i++)
                foreach (var colonne in avant[i].Keys.Where(c => apres[i].ContainsKey(c) && !Ignoree(c)
                                                                         && !(parCode && c == "MNTOB_NUM_ORDRE")
                                                                         && !(reprise && t.Nom == "DOSSIER_RCS" && !c.StartsWith("DSSRC_DATE_MAJ", StringComparison.Ordinal))
                                                                         && !(reprise && c is "DMND_NUM_INDICATIF" or "DMND_LES_NUMEROS")))
                {
                    var (x, y) = (await NormaliserAsync(v2, "dbo", colonne, avant[i][colonne], jourV2), await NormaliserAsync(v3, "v3", colonne, apres[i][colonne], jourV3));
                    // Les domiciles confidentiels sont dates de l'arrivee : autant de jours avant la validation des deux cotes.
                    if (t.Nom == "EVENEMENT_RCS" && T(avant[i], "EVNRC_CODE_EVENEMENT_RCS") is "OCDOM" or "SUBST" && avant[i]["EVNRC_DATE_EFFET"] is DateTime le && apres[i]["EVNRC_DATE_EFFET"] is DateTime la
                        && (jourV2.Date - le.Date).Days == (jourV3.Date - la.Date).Days)
                        (x, y) = colonne == "EVNRC_DATE_EFFET" ? ("", "") : (x.Replace(Jj(le), "ARRIVEE"), y.Replace(Jj(la), "ARRIVEE"));
                    if (string.Equals(x, y, StringComparison.OrdinalIgnoreCase)) continue;
                    // Le seul etablissement ferme du dossier porte le premier rang des fermes ; RIG v2 en saute parfois, sans qu'aucune ligne ait porte le rang saute (RejouerModification, meme regle).
                    if (colonne == "ETBLS_NUM_ORDRE" && y == "100001" && avant.Count(e => T(e, "ETBLS_NUM_ORDRE") is { Length: 6 }) == 1)
                    { sortie.WriteLine($"  NOTE {colonne} : RIG v2 a saute un rang d'etablissement ferme, qu'aucune ligne du dossier ne porte (V2 « {x} », V3 « {y} »)"); continue; }
                    if (Vecu(t.Nom, colonne, suites) is { } cause) { vecus.Add($"{t.Nom}[{i + 1}].{colonne} : V2 « {x} », V3 « {y} » [{cause}]"); continue; }
                    ecarts++;
                    sortie.WriteLine($"  ECART {t.Nom}[{i + 1}].{colonne} : V2 « {x} », V3 « {y} »");
                }
            if (avant.Count > 0) sortie.WriteLine($"  {t.Nom} : {avant.Count} ligne(s) comparee(s)");
        }
        foreach (var vecu in vecus) sortie.WriteLine($"  VECU {vecu}");
        sortie.WriteLine($"  {code} {idDemande} : {ecarts} ecart(s){(vecus.Count > 0 ? $", {vecus.Count} valeur(s) changee(s) depuis par une autre demande" : "")}");
        return ecarts == 0 ? 0 : 4;
    }

    // ------------------------------------------------------------------------------------------------ LA SAISIE

    private static async Task<Dictionary<string, string>> SaisieAsync(SqlConnection v2, SqlConnection v3, Dictionary<string, object?> d, int dossier, string code)
    {
        var s = new Dictionary<string, string>(StringComparer.Ordinal);
        if (code.StartsWith("REPRI", StringComparison.Ordinal))
        {
            // La lettre d'envoi est un choix de l'agent : le meme que dans RIG v2.
            var lettres = await LireAsync(v2, "SELECT 1 AS n FROM dbo.LIGNE_EDITION WHERE LGEDT_ID_DMND = @d AND LGEDT_CODE_MODELE_DOC = 'EFORMA1_1_IMP'", ("@d", d["DMND_ID_DMND"]));
            s["Éditions › Sans lettre d'envoi"] = lettres.Count == 0 ? "true" : "";
            return s;
        }
        Task<List<Dictionary<string, object?>>> Q(string sql) => LireAsync(v2, sql, ("@s", dossier), ("@a", d["DMND_ID_ACTRC"]), ("@n", d["DMND_NUM_DEMANDE"]));
        var rcs = (await Q("SELECT * FROM dbo.DOSSIER_RCS WHERE DSSRC_ID_DSRCS = @s")).Single();
        var action = (await Q("SELECT * FROM dbo.ACTION_RCS WHERE ACTRC_ID_ACTRC = @a")).Single();
        var etabs = DOrigine(await Q("SELECT * FROM dbo.ETABLISSEMENT WHERE ETBLS_ID_DSRCS = @s ORDER BY ETBLS_ID_ETBLS"), d, "ETBLS");
        Dictionary<string, object?>? Etab(params string[] types) => etabs.FirstOrDefault(e => types.Contains(T(e, "ETBLS_TYPE_ADRESSE")));
        var articles = (await Q("SELECT ARTUT_CODE_ARTICLE FROM dbo.ARTICLE_UTILISE WHERE ARTUT_NUM_DEMANDE = @n")).Select(a => T(a, "ARTUT_CODE_ARTICLE")).ToList();
        // Arrivée autant de jours avant la validation que dans RIG v2 : la V3 valide aujourd'hui.
        s["Demande reçue › Date d'arrivée"] = Jour(DateTime.Today - (Convert.ToDateTime(d["DMND_DATE_VALIDATION"], CultureInfo.InvariantCulture).Date - ((DateTime)action["ACTRC_DATE_ARRIVEE"]!).Date));
        s["Dossier RCS › SIREN"] = T(rcs, "DSSRC_SIREN");
        var transfert = code.Contains("_T", StringComparison.Ordinal);
        if (transfert)
        {
            const string e = "Transfert depuis un autre ressort › ";
            var (ancienSiege, ancienPrincipal) = (Etab("ASM", "AEPP")!, Etab("AEPM", "AEPP"));
            s[e + "Greffe d'origine"] = T(ancienSiege, "ETBLS_CODE_GREFFE") is "3801" ? "9995" : T(ancienSiege, "ETBLS_CODE_GREFFE"); // notre greffe : 9995 dans la copie (Normaliser)
            // Une date egale au jour de la validation reste ce jour.
            var premiere = rcs["DSSRC_DATE_PREMIERE_IMMATRICULATION"] as DateTime?;
            s[e + "Date d'immatriculation hors ressort"] = Jour(premiere?.Date == Convert.ToDateTime(d["DMND_DATE_VALIDATION"], CultureInfo.InvariantCulture).Date ? DateTime.Today : premiere);
            s[e + "Date d'effet du transfert"] = Jour((await Q("SELECT TOP (1) * FROM dbo.EVENEMENT_RCS WHERE EVNRC_ID_ACTRC = @a ORDER BY EVNRC_NUM_ORDRE"))[0]["EVNRC_DATE_EFFET"]);
            var a = await AdresseAsync(v2, ancienSiege["ETBLS_ID_ADRBS"]);
            var ou = code == "A1_T" ? "Ancien établissement" : "Ancien siège";
            (s[e + ou + " — voie"], s[e + ou + " — code postal"], s[e + ou + " — commune"]) = (Voie(a), T(a, "ADRBS_CODE_POSTAL"), T(a, "ADRBS_LOCALITE_POSTALE"));
            s[e + ou + " — NIC"] = T(ancienSiege, "ETBLS_NIC");
            var (maj, notifie) = code == "A1_T" ? ("-46", "-48") : ("-47", "-49");
            var type = articles.Any(x => x.EndsWith(maj, StringComparison.Ordinal)) ? "TM" : articles.Any(x => x.EndsWith(notifie, StringComparison.Ordinal)) ? "TS" : "";
            s[e + "Notification au greffe d'origine"] = type.Length == 0 ? "" : (code == "A1_T" ? "P" : "M") + type + " — transfert";
            if (code == "A1_T")
            {
                // L'ancien etablissement de RIG v2, et le texte de la mention quand l'agent a garde celui de la creation (« ICRE ») au lieu de celui du transfert.
                var cle = e + ou + " — ";
                s[cle + "devenir"] = T(ancienSiege, "ETBLS_DESTINATION_ETBLS_CFE") switch { "S" => "Supprimé", "V" => "Vendu", "A" => "Autre", "SEC" => "Devient un établissement secondaire", _ => "Fermé" };
                (s[cle + "précision du devenir"], s[cle + "fin d'emploi des salariés"]) = (T(ancienSiege, "ETBLS_DESTINATION_AUTRE"), Jour(ancienSiege["ETBLS_DATE_CES_EMPLOI_SALARIE"]));
                s[cle + "début d'activité"] = Jour(ancienSiege["ETBLS_DATE_DEBUT"]);
                (s[cle + "complément d'adresse"], s[cle + "présence de salariés"]) = (T(a, "ADRBS_SUITE_ADRESSE"), Vrai(ancienSiege["ETBLS_PRESENCE_SALARIE_OUI"]) ? "true" : "");
                (s[cle + "nom commercial"], s[cle + "enseigne"]) = (T(ancienSiege, "ETBLS_NOM_COMMERCIAL"), T(ancienSiege, "ETBLS_ENSEIGNE"));
                s[cle + "statut du local"] = T(ancienSiege, "ETBLS_STATUT_LOCAL");
                (s[cle + "domiciliataire"], s[cle + "SIREN du domiciliataire"], s[cle + "date de domiciliation"]) =
                    (T(ancienSiege, "ETBLS_DOMICILIATAIRE"), T(ancienSiege, "ETBLS_SIREN_DOMICI"), Jour(ancienSiege["ETBLS_DATE_DOMICILIATION"]));
                var ancienneActivite = (await LireAsync(v2, "SELECT * FROM dbo.ACTIVITE WHERE ACTVT_ID_ACTVT = @i", ("@i", ancienSiege["ETBLS_ID_ACTVT"] ?? DBNull.Value))).FirstOrDefault() ?? [];
                (s[cle + "activité"], s[cle + "nature de l'activité"]) = (T(ancienneActivite, "ACTVT_ACTIVITE_DECLAREE"), T(ancienneActivite, "ACTVT_NATURE_ACTIVITES"));
                s[cle + "activité ambulante"] = Vrai(ancienneActivite.GetValueOrDefault("ACTVT_ACTIVITE_AMBULANTE")) ? "true" : "";
                var texte = T((await Q("SELECT o.OBSRC_TEXTE_MENTION FROM dbo.MENTION_OBSERVATION AS m JOIN dbo.OBSERVATION_RCS AS o ON o.OBSRC_ID_OBSRC = m.MNTOB_ID_OBSRC WHERE m.MNTOB_ID_ACTRC = @a AND m.MNTOB_CODE_MENTION = 'ITRCA'")).FirstOrDefault() ?? [], "OBSRC_TEXTE_MENTION");
                if (texte.StartsWith("Immatriculation principale d'une personne physique", StringComparison.Ordinal)) { s[e + "Texte de la mention, s'il est retouché"] = texte; Console.WriteLine("  le rejeu ressaisit le texte de la mention : celui de la création, gardé par l'agent"); }
            }
            else
            {
                s[e + "N° de gestion hors ressort"] = "0000B00000";
                if (ancienPrincipal is not null && !Equals(ancienPrincipal["ETBLS_ID_ADRBS"], ancienSiege["ETBLS_ID_ADRBS"]))
                {
                    var p = await AdresseAsync(v2, ancienPrincipal["ETBLS_ID_ADRBS"]);
                    s[e + "Ancien établissement principal à une autre adresse"] = "true";
                    (s[e + "Ancien établissement principal — voie"], s[e + "Ancien établissement principal — code postal"], s[e + "Ancien établissement principal — commune"]) =
                        (Voie(p), T(p, "ADRBS_CODE_POSTAL"), T(p, "ADRBS_LOCALITE_POSTALE"));
                }
            }
        }
        var evenements = (await Q("SELECT EVNRC_CODE_EVENEMENT_RCS FROM dbo.EVENEMENT_RCS WHERE EVNRC_ID_ACTRC = @a")).Select(x => T(x, "EVNRC_CODE_EVENEMENT_RCS")).ToHashSet();
        // Les observations de l'agent : les mentions de l'action qui ne sont ni un évènement, ni celles que la formalité écrit d'elle-même.
        s["Activité › Observations au registre"] = Grille((await Q("""
            SELECT m.MNTOB_CODE_MENTION, m.MNTOB_DIFFUSABLE, o.OBSRC_TEXTE_MENTION FROM dbo.MENTION_OBSERVATION AS m JOIN dbo.OBSERVATION_RCS AS o ON o.OBSRC_ID_OBSRC = m.MNTOB_ID_OBSRC
            WHERE m.MNTOB_ID_ACTRC = @a AND m.MNTOB_CODE_MENTION IN ('AIRM', 'AAAAC', 'NODET', 'NODOM') ORDER BY m.MNTOB_NUM_ORDRE
            """)).Select(m => new Dictionary<string, string> { ["Mention"] = T(m, "MNTOB_CODE_MENTION"), ["Texte"] = T(m, "OBSRC_TEXTE_MENTION").Replace(_jourSource.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture), DateTime.Today.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture), StringComparison.Ordinal),
                ["Diffusée sur l'extrait (oui ou non)"] = Vrai(m["MNTOB_DIFFUSABLE"]) ? "oui" : "non" }).ToList());
        if (evenements.Overlaps(["CSACB", "CSACD"])) s["Siège et établissement › Société sans activité"] = "true";
        if (evenements.Contains("OCDOM")) s["Dirigeants › Domiciles des dirigeants confidentiels"] = "true";
        if (evenements.Contains("ACONJ")) s[(code == "IAC" ? "Agent commercial › " : "Commerçant › ") + "Conjoint commun en biens informé"] = "true";
        var principal = Etab("EPM", "EPP", "APA", "EC", "ESM", "EPAM") ?? Etab("SPM")!;
        var activite = principal["ETBLS_ID_ACTVT"] is { } idActivite ? (await LireAsync(v2, "SELECT * FROM dbo.ACTIVITE WHERE ACTVT_ID_ACTVT = @i", ("@i", idActivite))).FirstOrDefault() ?? [] : [];
        var objet = (await Q("SELECT * FROM dbo.ACTIVITE WHERE ACTVT_ID_DSRCS = @s")).FirstOrDefault() is { } o ? T(o, "ACTVT_ACTIVITE_DECLAREE") : "";
        s["Activité › Activité déclarée"] = objet.Length > 0 ? objet : T(activite, "ACTVT_ACTIVITE_DECLAREE");
        if (objet.Length > 0 && activite.Count > 0 && !Vrai(principal["ETBLS_ACTIVITE_IDEM"]) && (EstImmatSociete(code) || code == "IAC"))
            s["Activité › Activité de l'établissement, si différente"] = T(activite, "ACTVT_ACTIVITE_DECLAREE");
        s["Activité › Code NAF"] = T(activite, "ACTVT_CODE_NAF") is { Length: > 0 } naf ? naf
            : (await Q("SELECT * FROM dbo.ACTIVITE WHERE ACTVT_ID_DSRCS = @s")).FirstOrDefault() is { } ad ? T(ad, "ACTVT_CODE_NAF") : "";
        var section = EstImmatSecondaire(code) ? "Établissement secondaire" : EstImmatSociete(code) ? "Siège et établissement" : "Établissement principal";
        var adresse = await AdresseAsync(v2, (Etab("SPM") ?? principal)["ETBLS_ID_ADRBS"]);
        (s[section + " › N° de voie"], s[section + " › Type de voie"], s[section + " › Voie"]) = ($"{T(adresse, "ADRBS_NUM_VOIE")} {T(adresse, "ADRBS_COMPLEMENT_NO")}".Trim(), T(adresse, "ADRBS_TYPE_VOIE"), T(adresse, "ADRBS_NOM_VOIE"));
        if (!EstImmatSecondaire(code)) s[section + " › Mention avant la voie"] = T(adresse, "ADRBS_PRE_ADRESSE");
        s[section + " › Complément d'adresse"] = T(adresse, "ADRBS_SUITE_ADRESSE");
        s[section + " › Code postal"] = T(adresse, "ADRBS_CODE_POSTAL");
        s[section + " › Commune"] = T(adresse, "ADRBS_LOCALITE_POSTALE");
        s[section + " › Date de début d'activité"] = Jour(principal["ETBLS_DATE_DEBUT"]
            ?? (await Q("SELECT TOP (1) EVNRC_DATE_EFFET FROM dbo.EVENEMENT_RCS WHERE EVNRC_ID_ACTRC = @a ORDER BY EVNRC_NUM_ORDRE")).FirstOrDefault()?["EVNRC_DATE_EFFET"]);
        var evenement = (await Q("SELECT TOP (1) EVNRC_DATE_EFFET FROM dbo.EVENEMENT_RCS WHERE EVNRC_ID_ACTRC = @a ORDER BY EVNRC_NUM_ORDRE")).FirstOrDefault()?["EVNRC_DATE_EFFET"];
        if (code is not ("B2" or "C2" or "D2" or "I1") && !transfert && Jour(evenement) is { Length: > 0 } effet && effet != s[section + " › Date de début d'activité"]) s[section + " › Date d'effet, si différente du début d'activité"] = effet;
        if (!EstImmatSecondaire(code) && Vrai(principal["ETBLS_PRESENCE_SALARIE_OUI"])) s[section + " › Emploie des salariés"] = "true";
        if (code == "IAC")
        {
            if (T(principal, "ETBLS_ORIGINE_FONDS") == "C") s[section + " › Fonds créé par l'agent"] = "true";
            s["Activité › Date de début de l'activité déclarée"] = Jour((await Q("SELECT ACTVT_DATE_DEBUT FROM dbo.ACTIVITE WHERE ACTVT_ID_DSRCS = @s")).FirstOrDefault()?["ACTVT_DATE_DEBUT"]);
            (s["Activité › Date de début de cette activité"], s["Dossier RCS › Date d'effet du dossier"]) = (Jour(activite.GetValueOrDefault("ACTVT_DATE_DEBUT")), Jour(rcs["DSSRC_DATE_EFFET"]));
        }
        if (code is "A1_C" or "A1_A" or "A1_L" && Vrai(principal["ETBLS_AMBULANT"])) s[section + " › Commerçant ambulant"] = "true";
        s[section + " › Enseigne"] = T(principal, "ETBLS_ENSEIGNE");
        if (!EstImmatSecondaire(code))
        {
            s[section + " › NIC"] = T(principal, "ETBLS_NIC");
            var occupe = Etab("SPM") ?? principal;
            s[section + " › Statut du local"] = T(occupe, "ETBLS_STATUT_LOCAL");
            s[section + " › Domiciliataire"] = T(occupe, "ETBLS_DOMICILIATAIRE");
            s[section + " › SIREN du domiciliataire"] = T(occupe, "ETBLS_SIREN_DOMICI");
            s[section + " › Date de domiciliation"] = Jour(occupe["ETBLS_DATE_DOMICILIATION"]);
            if (occupe != principal) s[section + " › NIC"] = T(occupe, "ETBLS_NIC");
            if (occupe != principal && !Equals(occupe["ETBLS_ID_ADRBS"], principal["ETBLS_ID_ADRBS"]))
            {
                var ailleurs = await AdresseAsync(v2, principal["ETBLS_ID_ADRBS"]);
                s[section + " › Établissement principal à une autre adresse"] = "true";
                (s[section + " › Établissement principal — voie"], s[section + " › Établissement principal — code postal"], s[section + " › Établissement principal — commune"],
                 s[section + " › Établissement principal — NIC"]) = (Voie(ailleurs), T(ailleurs, "ADRBS_CODE_POSTAL"), T(ailleurs, "ADRBS_LOCALITE_POSTALE"), T(principal, "ETBLS_NIC"));
            }
        }
        if (!EstImmatSecondaire(code) && Vrai(activite.GetValueOrDefault("ACTVT_ACTIVITE_AMBULANTE"))) s["Activité › Activité ambulante"] = "true";
        s["Activité › Nature de l'activité"] = T(activite, "ACTVT_NATURE_ACTIVITES");

        if (section == "Établissement principal")
        {
            if ((await LireAsync(v2, "SELECT ACTDP_DATE FROM dbo.ACTE_DEPOSE WHERE ACTDP_ID_DPTRC = @p AND ACTDP_ABREGE_PIECE = 'ACONJ'", ("@p", action["ACTRC_ID_DPTRC"]))).FirstOrDefault() is { } conjoint)
                s[(code == "IAC" ? "Agent commercial › " : "Commerçant › ") + "Attestation d'information du conjoint, date"] = Jour(conjoint["ACTDP_DATE"]);
            if ((await LireAsync(v2, "SELECT DPTRC_GRATUIT FROM dbo.DEPOT_RCS WHERE DPTRC_ID_DPTRC = @p", ("@p", action["ACTRC_ID_DPTRC"]))).FirstOrDefault() is { } depot && Vrai(depot["DPTRC_GRATUIT"]))
                s[(code == "IAC" ? "Agent commercial › " : "Commerçant › ") + "Dépôt gratuit à l'INPI"] = "true";
            var pp = (await Q("SELECT * FROM dbo.INSCRIT_PP WHERE INSPP_ID_DSRCS = @s")).Single();
            var etape = code == "IAC" ? "Agent commercial › " : "Commerçant › ";
            if (code is "A1_C" or "A1_A" or "A1_L") s["Dossier RCS › Motif"] = T(rcs, "DSSRC_MOTIF_IMMAT") == "2" ? "Reprise après cessation" : "Nouveau commerçant";
            s["Dossier RCS › Micro-entrepreneur"] = T(rcs, "DSSRC_AUTO_ENTREPRENEUR") is "1" or "True" ? "true" : "";
            Identite(s, etape, pp, "INSPP");
            PrenomUsage(s, etape, pp, "INSPP");
            Parents(s, etape, (await Q("SELECT * FROM dbo.CASIER_JUDICIAIRE WHERE CSRJD_ID_ACTRC = @a")).FirstOrDefault());
            if (T(pp, "INSPP_NOM_USAGE") == T(pp, "INSPP_PATRONYME")) s[etape + "Nom d'usage"] = "";
            s[etape + "Nom commercial"] = T(principal, "ETBLS_NOM_COMMERCIAL");
            var domicile = await AdresseAsync(v2, pp["INSPP_ID_ADRBS"]);
            (s[etape + "Domicile — voie"], s[etape + "Domicile — code postal"], s[etape + "Domicile — commune"]) =
                (Voie(domicile), T(domicile, "ADRBS_CODE_POSTAL"), T(domicile, "ADRBS_LOCALITE_POSTALE"));
        }
        else
        {
            var pm = (await Q("SELECT * FROM dbo.INSCRIT_PM WHERE INSPM_ID_DSRCS = @s")).Single();
            s["Entreprise › Dénomination"] = T(pm, "INSPM_DENOMINATION_USAGE");
            s["Entreprise › Sigle"] = T(pm, "INSPM_SIGLE");
            s["Entreprise › Forme juridique"] = T(pm, "INSPM_FORME_JURIDIQUE_UTI");
            s["Entreprise › Associé unique"] = Vrai(pm["INSPM_ASSOCIE_UNIQUE"]) ? "true" : "";
            if (EstImmatSecondaire(code))
            {
                var siege = Etab("HRM")!;
                var hr = await AdresseAsync(v2, siege["ETBLS_ID_ADRBS"]);
                const string e = "Immatriculation principale › ";
                (s[e + "Greffe de l'immatriculation principale"], s[e + "Siège — voie"], s[e + "Siège — code postal"], s[e + "Siège — commune"]) =
                    (T(siege, "ETBLS_CODE_GREFFE"), Voie(hr), T(hr, "ADRBS_CODE_POSTAL"), T(hr, "ADRBS_LOCALITE_POSTALE"));
                s["Établissement secondaire › Nom commercial"] = T(principal, "ETBLS_NOM_COMMERCIAL");
                s["Établissement secondaire › Rôle de l'établissement"] = evenements.Contains("TEPPM") ? "Principal, transféré du siège"
                    : T(principal, "ETBLS_TYPE_ADRESSE") == "ESM" ? "Principal (siège dans un autre ressort)" : "Secondaire";
                s["Établissement secondaire › NIC de l'ancien établissement principal"] = Etab("AESM") is { } ancien ? T(ancien, "ETBLS_NIC") : "";
                s["Établissement secondaire › Origine du fonds"] = T(principal, "ETBLS_ORIGINE_FONDS") switch
                {
                    "A" => "Achat", "LG" => "Location-gérance", "APAF" => "Apport partiel d'actif", "AQF" => "Fusion", "TUP" => "Transmission universelle du patrimoine", _ => "Création",
                };
            }
            else await SocieteAsync(v2, s, pm, principal, dossier, action, d);
        }
        if (code is "B1_A" or "B1_L" or "B1_TA" or "B1_TL" or "A1_A" or "A1_L") await FondsAsync(v2, s, principal, action);
        // Un client du jeu, actif, sans compte (une demande de l'INPI ne se facture pas a un client en compte).
        s["Facturation › Client à facturer"] = T((await LireAsync(v3, """
            SELECT TOP (1) c.Abrege FROM fac.ClientNomme AS c WHERE c.Statut = 'A' AND c.Type = 'D' AND NULLIF(c.Abrege, '') IS NOT NULL
              AND EXISTS (SELECT 1 FROM fac.AdresseDeClient AS a WHERE a.IdClient = c.Id AND a.ParDefaut = 1) ORDER BY c.Id DESC
            """)).Single(), "Abrege");
        return s;
    }

    /// <summary>Le fonds repris de l'etablissement principal, sa vente ou sa location-gerance, et l'ancien exploitant.</summary>
    private static async Task FondsAsync(SqlConnection v2, Dictionary<string, string> s, Dictionary<string, object?> principal, Dictionary<string, object?> action, List<Dictionary<string, object?>>? exploitants = null)
    {
        async Task<Dictionary<string, object?>> Un(string sql, object? id) => (await LireAsync(v2, sql, ("@i", id ?? DBNull.Value))).FirstOrDefault() ?? [];
        const string f = "Fonds repris › ";
        string V(Dictionary<string, object?> ligne, string colonne) => ligne.Count == 0 ? "" : T(ligne, colonne);
        var vente = await Un("SELECT * FROM dbo.MUTATION_FONDS WHERE MTFND_ID_MTFND = @i", principal["ETBLS_ID_MTFND"]);
        var location = await Un("SELECT * FROM dbo.LOI_1956 WHERE LOI56_ID_LOI56 = @i", principal["ETBLS_ID_LOI56"]);
        var ancien = exploitants is not null ? exploitants.FirstOrDefault() ?? [] : await Un("SELECT * FROM dbo.ENTOURAGE WHERE ENTRG_ID_ETBLS = @i AND ENTRG_ROLE_ENTOURAGE = 'PE' ORDER BY ENTRG_ID_ENTRG", principal["ETBLS_ID_ETBLS"]);
        if (ancien.Count == 0 && exploitants is null) ancien = await Un("SELECT * FROM dbo.ENTOURAGE WHERE ENTRG_ID_ENTRG = @i", vente.Count > 0 ? vente["MTFND_ID_ENTRG"] : location.GetValueOrDefault("LOI56_ID_ENTRG"));
        var annonce = await Un("SELECT * FROM dbo.BODACC_RCS_XML WHERE BDCRCX_ID_BDCRC = @i", action["ACTRC_ID_BDCRC"]);
        var origine = T(principal, "ETBLS_ORIGINE_FONDS");
        s[f + "Origine du fonds"] = origine switch { "ADJ" => "Adjudication", "AFAV" => "Achat d'un fonds artisanal", "AP" => "Apport", "APFAV" => "Apport d'un fonds artisanal", "LG" => "Location-gérance", "D" => "Donation", _ => "Achat" };
        if (vente.Count > 0)
        {
            s[f + "Nature de l'acte"] = T(vente, "MTFND_NATURE_ACTE") switch { "AUT" => "Acte authentique", "SSP" => "Acte sous seing privé", _ => "" };
            (s[f + "Date de l'acte"], s[f + "Précision sur l'acte"], s[f + "Entrée en jouissance"]) = (Jour(vente["MTFND_DATE_ACTE"]), T(vente, "MTFND_TEXTE_ACTE"), Jour(vente["MTFND_DATE_JOUISSANCE"]));
            if (vente["MTFND_MONTANT"] is { } montant) s[f + "Prix"] = Convert.ToDecimal(montant, CultureInfo.InvariantCulture).ToString("0.##", CultureInfo.InvariantCulture);
            (s[f + "Enregistré à"], s[f + "Enregistré le"]) = (T(vente, "MTFND_PERCEPTION"), Jour(vente["MTFND_DATE_ENREGISTREMENT_SIE"]));
            (s[f + "Dossier d'enregistrement"], s[f + "Référence d'enregistrement"]) = (T(vente, "MTFND_VOLUME"), T(vente, "MTFND_REFERENCE"));
            s[f + "Oppositions"] = origine is "AP" or "APFAV" ? V(annonce, "BDCRCX_DECLARATION_CREANCES") : T(vente, "MTFND_ELECTION_DOMICILE");
            (s[f + "Journal d'annonces légales"], s[f + "Date de parution"]) = (T(vente, "MTFND_JOURNAL_ANNONCES"), Jour(vente["MTFND_DATE_JAL_1"]));
        }
        if (location.Count > 0)
        {
            (s[f + "Début de la location-gérance"], s[f + "Fin de la location-gérance"]) = (Jour(location["LOI56_DATE_EFFET"]), Jour(location["LOI56_DATE_EXPIRATION"]));
            (s[f + "Tacite reconduction"], s[f + "Journal d'annonces légales"]) = (Vrai(location["LOI56_TACITE_RECONDUC"]) ? "true" : "", T(location, "LOI56_JOURNAL_ANNONCES"));
            s[f + "Date de parution"] = Jour(location["LOI56_DATE_JAL_1"]);
        }
        if (System.Text.RegularExpressions.Regex.Match(V(annonce, "BDCRCX_DESCRIPTIF"), @"premier avis publié au Bodacc : (\d\d)/(\d\d)/(\d{4})") is { Success: true } avis)
            s[f + "Premier avis publié au BODACC le"] = $"{avis.Groups[3]}-{avis.Groups[2]}-{avis.Groups[1]}";
        await PrecedentAsync(v2, s, ancien);
    }

    /// <summary>La personne de l'étape « Précédent exploitant » : celui qui cède le fonds, ou le locataire qui le prend.</summary>
    private static async Task PrecedentAsync(SqlConnection v2, Dictionary<string, string> s, Dictionary<string, object?> ancien)
    {
        const string p = "Précédent exploitant › ";
        if (ancien.Count == 0) return;
        s[p + "Civilité"] = T(ancien, "ENTRG_CIVILITE") switch { "PM" => "Société", "MR" => "Monsieur", "MME" => "Madame", _ => "Autre" };
        (s[p + "Dénomination"], s[p + "Nom de naissance"], s[p + "Prénoms"], s[p + "Nom d'usage"]) = (T(ancien, "ENTRG_DENOMINATION"), T(ancien, "ENTRG_PATRONYME"), T(ancien, "ENTRG_PRENOMS"), T(ancien, "ENTRG_NOM_USAGE"));
        (s[p + "SIREN"], s[p + "Code du greffe"], s[p + "Numéro de gestion"]) = (T(ancien, "ENTRG_NUM_SIREN"), T(ancien, "ENTRG_CODE_GREFFE"), T(ancien, "ENTRG_NUM_GESTION"));
        s[p + "Non inscrit au registre"] = Vrai(ancien["ENTRG_NON_INSCRIT"]) ? "true" : "";
        (s[p + "Forme juridique"], s[p + "Situation déclarée"]) = (T(ancien, "ENTRG_FORME_JURIDIQUE_UTI"), T(ancien, "ENTRG_MODIF_DIRIGEANT_CFE") == "N" ? "Nouveau" : "");
        (s[p + "Date de naissance"], s[p + "Lieu de naissance"], s[p + "Département de naissance"]) = (Jour(ancien["ENTRG_DATE_NAISSANCE"]), T(ancien, "ENTRG_LIEU_NAISSANCE"), T(ancien, "ENTRG_DEPARTEMENT_NAISS"));
        (s[p + "Pays de naissance"], s[p + "Nationalité"]) = (T(ancien, "ENTRG_PAYS"), T(ancien, "ENTRG_NATIONALITE"));
        if (ancien["ENTRG_ID_ADRBS"] is null) return;
        var a = await AdresseAsync(v2, ancien["ENTRG_ID_ADRBS"]);
        (s[p + "N° de voie"], s[p + "Type de voie"], s[p + "Voie"], s[p + "Complément d'adresse"]) = (NumeroVoie(a), T(a, "ADRBS_TYPE_VOIE"), T(a, "ADRBS_NOM_VOIE"), Complement(a));
        (s[p + "Code postal"], s[p + "Commune"]) = (T(a, "ADRBS_CODE_POSTAL"), T(a, "ADRBS_LOCALITE_POSTALE"));
    }

    private static async Task SocieteAsync(SqlConnection v2, Dictionary<string, string> s, Dictionary<string, object?> pm, Dictionary<string, object?> principal, int dossier,
                                           Dictionary<string, object?> action, Dictionary<string, object?> d)
    {
        Task<List<Dictionary<string, object?>>> Q(string sql) => LireAsync(v2, sql, ("@s", dossier), ("@i", pm["INSPM_ID_INSPM"]), ("@p", action["ACTRC_ID_DPTRC"]));
        s["Entreprise › Nom commercial"] = T(principal, "ETBLS_NOM_COMMERCIAL");
        s["Entreprise › Annonce BODACC"] = T(pm, "INSPM_BODACC_PUBLIER");
        s["Entreprise › Économie sociale et solidaire"] = Vrai(pm["INSPM_ECO_SOCI_SOLI"]) ? "true" : "";
        s["Entreprise › Durée en années"] = T(pm, "INSPM_DUREE");
        if ((await Q("SELECT * FROM dbo.CAPITAL WHERE CPTL_ID_INSPM = @i")).FirstOrDefault() is { } capital)
        {
            // Le capital de l'annonce : celui du jour, quand une formalite l'a change depuis (6678300 : 350 000, puis 383 000).
            var annonce = (await LireAsync(v2, "SELECT BDCRCX_MONTANT FROM dbo.BODACC_RCS_XML WHERE BDCRCX_ID_BDCRC = @b", ("@b", action["ACTRC_ID_BDCRC"]))).FirstOrDefault();
            s["Entreprise › Capital"] = annonce is not null && T(annonce, "BDCRCX_MONTANT").Length > 0 && T(capital, "CPTL_MONTANT").Length > 0 ? T(annonce, "BDCRCX_MONTANT") : T(capital, "CPTL_MONTANT");
            s["Entreprise › Monnaie"] = T(capital, "CPTL_MONNAIE");
            s["Entreprise › Capital minimum statutaire"] = T(capital, "CPTL_MINIMUM_STATUTAIRE");
            s["Entreprise › Capital variable"] = Vrai(capital["CPTL_VARIABLE"]) ? "true" : "";
        }
        var autresActes = new List<Dictionary<string, string>>();
        foreach (var acte in await Q("SELECT * FROM dbo.ACTE_DEPOSE WHERE ACTDP_ID_DPTRC = @p"))
            if (acte["ACTDP_DATE"] is DateTime && T(acte, "ACTDP_ABREGE_PIECE") switch { "STC" or "STMJ" => "Date des statuts", "BANQ" => "Date de l'attestation de dépôt des fonds",
                    "LSOU" => "Date de la liste des souscripteurs", "LSSA" => "Date de la liste des sièges antérieurs", _ => null } is { } champ
                    && s.TryAdd("Actes déposés › " + champ, Jour(acte["ACTDP_DATE"]))) { }
            else autresActes.Add(new() { ["Pièce"] = T(acte, "ACTDP_ABREGE_PIECE"), ["Date de l'acte"] = JourFr(acte["ACTDP_DATE"]) });
        s["Actes déposés › Type de statuts"] = T(pm, "INSPM_CHOIX_STATUTS");
        s["Actes déposés › Autres actes"] = Grille(autresActes);
        if ((await Q("SELECT * FROM dbo.EXERCICE WHERE EXRCC_ID_DSRCS = @s AND EXRCC_NUM_ORDRE = 1")).FirstOrDefault() is { } exercice)
            s["Premier exercice › Date de clôture"] = Jour(exercice["EXRCC_DATE_CLOTURE"]);
        var (autres, morales, rangs) = (new List<Dictionary<string, string>>(), new List<Dictionary<string, string>>(), new Dictionary<object, int>());
        foreach (var dirigeant in DOrigine(await Q("SELECT * FROM dbo.DIRIGEANT WHERE DRGNT_ID_DSRCS = @s ORDER BY DRGNT_NUM_ORDRE"), d, "DRGNT"))
        {
            var fonction = T(dirigeant, "DRGNT_FONCTION_DIRIGEANT");
            var a = await AdresseAsync(v2, dirigeant["DRGNT_ID_ADRBS"]);
            if (Vrai(dirigeant["DRGNT_PERSONNE_PHYSIQUE"]))
            {
                var pp = (await LireAsync(v2, "SELECT * FROM dbo.DIRIGEANT_PP WHERE DRGPP_ID_DRGNT = @x", ("@x", dirigeant["DRGNT_ID_DRGNT"]))).Single();
                var ligne = new Dictionary<string, string> { ["Fonction"] = fonction };
                Identite(ligne, "", pp, "DRGPP");
                PrenomUsage(ligne, "", pp, "DRGPP");
                ligne["Engage la société"] = T(pp, "DRGPP_ENGAGE_STE");
                ligne["Date d'effet du mandat"] = rangs.Count == 0 ? Jour(dirigeant["DRGNT_DATE_EFFET_MODIF"]) : JourFr(dirigeant["DRGNT_DATE_EFFET_MODIF"]);
                Parents(ligne, "", (await LireAsync(v2, "SELECT * FROM dbo.CASIER_JUDICIAIRE WHERE CSRJD_ID_ACTRC = @a AND CSRJD_PATRONYME = @n AND CSRJD_PRENOMS_ETAT_CIVIL = @p",
                    ("@a", action["ACTRC_ID_ACTRC"]), ("@n", pp["DRGPP_PATRONYME"]), ("@p", pp["DRGPP_PRENOMS_ETAT_CIVIL"]))).FirstOrDefault());
                (ligne["Domicile — voie"], ligne["Domicile — code postal"], ligne["Domicile — commune"], ligne["Domicile — pays"]) = (Voie(a), T(a, "ADRBS_CODE_POSTAL"), T(a, "ADRBS_LOCALITE_POSTALE"), T(a, "ADRBS_PAYS"));
                rangs[dirigeant["DRGNT_ID_DRGNT"]!] = rangs.Count + 1;
                if (rangs.Count == 1) foreach (var (c, v) in ligne) s["Dirigeants › " + c] = v;
                else
                {
                    ligne["Date de naissance"] = JourFr(pp["DRGPP_DATE_NAISSANCE"]);
                    ligne["Date de la pièce"] = JourFr(pp["DRGPP_DATE_PIECE_IDENT"]);
                    autres.Add(ligne);
                }
            }
            else if ((await LireAsync(v2, "SELECT * FROM dbo.DIRIGEANT_PM WHERE DRGPM_ID_DRGNT = @x", ("@x", dirigeant["DRGNT_ID_DRGNT"]))).FirstOrDefault() is { } m)
                morales.Add(new() { ["Fonction"] = fonction, ["Dénomination"] = T(m, "DRGPM_DENOMINATION_USAGE"), ["Forme juridique"] = T(m, "DRGPM_FORME_JURIDIQUE_UTI"),
                    ["SIREN"] = T(m, "DRGPM_NUM_SIREN"), ["Siège — voie"] = Voie(a), ["Siège — code postal"] = T(a, "ADRBS_CODE_POSTAL"), ["Siège — commune"] = T(a, "ADRBS_LOCALITE_POSTALE"), ["Rang"] = T(dirigeant, "DRGNT_NUM_ORDRE") });
        }
        s["Dirigeants › Autres dirigeants"] = Grille(autres);
        s["Dirigeants › Dirigeants personnes morales"] = Grille(morales);
        var (benefs, parts) = (new List<Dictionary<string, string>>(), new List<Dictionary<string, string>>());
        foreach (var b in await Q("SELECT * FROM dbo.BENEFICIAIRE_EFFECTIF AS b LEFT JOIN dbo.BEN_EFFEC_MODAL_CTRL AS m ON m.BENMC_ID_BENEF = b.BENEF_ID_BENEF WHERE BENEF_ID_DSRCS = @s ORDER BY BENEF_ID_BENEF"))
        {
            s.TryAdd("Bénéficiaires effectifs › Date d'effet", Jour(b["BENEF_DATE_EFFET"]));
            var ligne = new Dictionary<string, string>();
            if (b["BENEF_ID_DRGNT"] is { } lien && rangs.TryGetValue(lien, out var rang)) ligne["Dirigeant n°"] = rang.ToString(CultureInfo.InvariantCulture);
            else
            {
                var a = await AdresseAsync(v2, b["BENEF_ID_ADRBS"]);
                Identite(ligne, "", b, "BENEF");
                ligne["Prénoms"] = T(b, "BENEF_PRENOM_ETAT_CIVIL");
                ligne["Date de naissance"] = JourFr(b["BENEF_DATE_NAISSANCE"]);
                (ligne["Voie"], ligne["Code postal"], ligne["Commune"], ligne["Pays de l'adresse"]) = (Voie(a), T(a, "ADRBS_CODE_POSTAL"), T(a, "ADRBS_LOCALITE_POSTALE"), T(a, "ADRBS_PAYS"));
            }
            if (Jour(b["BENEF_DATE_EFFET"]) != s["Bénéficiaires effectifs › Date d'effet"]) ligne["Date d'effet"] = JourFr(b["BENEF_DATE_EFFET"]);
            (ligne["% du capital"], ligne["% des droits de vote"]) = (T(b, "BENMC_CAPITAL_PCT_TOTAL"), T(b, "BENMC_DROITVOTE_PCT_TOTAL"));
            if (Vrai(b["BENMC_DETER_DECI_AG_SD"])) ligne["Décide en assemblée"] = "oui";
            benefs.Add(ligne);
            foreach (var (m, mode) in new[] { ("DIRECT", "directe"), ("INDIVI", "indivision"), ("PM", "personne morale") })
                foreach (var (n, nature) in new[] { ("plein", "pleine propriété"), ("nue", "nue-propriété"), ("usu", "usufruit") })
                    if (!(m == "DIRECT" && n == "plein") && (T(b, $"BENMC_CAP_{m}_{n}"), T(b, $"BENMC_DV_{m}_{n}")) is var (c, v) && (c.Length > 0 || v.Length > 0))
                        parts.Add(new() { ["Bénéficiaire n°"] = benefs.Count.ToString(CultureInfo.InvariantCulture), ["Mode"] = mode, ["Nature"] = nature, ["% du capital"] = c, ["% des droits de vote"] = v });
        }
        s["Bénéficiaires effectifs › Bénéficiaires"] = Grille(benefs);
        s["Bénéficiaires effectifs › Modalités de détention"] = Grille(parts);
    }

    private static void Identite(Dictionary<string, string> s, string etape, Dictionary<string, object?> r, string p)
    {
        s[etape + "Civilité"] = T(r, p + "_CIVILITE");
        s[etape + "Nom"] = T(r, p + "_PATRONYME");
        s[etape + "Prénoms"] = T(r, p + "_PRENOMS_ETAT_CIVIL");
        s[etape + "Nom d'usage"] = T(r, p + "_NOM_USAGE");
        s[etape + "Date de naissance"] = Jour(r[p + "_DATE_NAISSANCE"]);
        s[etape + "Lieu de naissance"] = T(r, p + "_LIEU_NAISSANCE");
        s[etape + "Département de naissance"] = T(r, p + "_DEPARTEMENT_NAISS");
        s[etape + "Nationalité"] = T(r, p + "_NATIONALITE");
        s[etape + "Pays de naissance"] = T(r, p + "_PAYS");
        if (!r.ContainsKey(p + "_TYPE_PIECE_IDENT")) return;
        s[etape + "Pièce d'identité"] = T(r, p + "_TYPE_PIECE_IDENT");
        s[etape + "Date de la pièce"] = Jour(r[p + "_DATE_PIECE_IDENT"]);
        s[etape + "N° de la pièce"] = T(r, p + "_NUM_PIECE_IDENT");
    }

    /// <summary>Le prénom d'usage, s'il n'est pas le premier prénom.</summary>
    private static void PrenomUsage(Dictionary<string, string> s, string etape, Dictionary<string, object?> r, string p)
    {
        if (T(r, p + "_PRENOM_USAGE") is { Length: > 0 } usage && !string.Equals(usage, T(r, p + "_PRENOMS_ETAT_CIVIL").Split(' ')[0], StringComparison.OrdinalIgnoreCase)) s[etape + "Prénom d'usage"] = usage;
    }

    /// <summary>Les parents, que la demande de casier judiciaire porte pour une personne née à l'étranger.</summary>
    private static void Parents(Dictionary<string, string> s, string etape, Dictionary<string, object?>? casier)
    {
        if (casier is null) return;
        if (!string.Equals(T(casier, "CSRJD_NOM_PERE"), T(casier, "CSRJD_PATRONYME"), StringComparison.OrdinalIgnoreCase)) s[etape + "Nom du père, s'il diffère"] = T(casier, "CSRJD_NOM_PERE") is { Length: > 0 } pere ? pere : "inconnu";
        (s[etape + "Prénoms du père"], s[etape + "Nom de la mère"], s[etape + "Prénoms de la mère"]) =
            (T(casier, "CSRJD_PRENOMS_PERE"), T(casier, "CSRJD_NOM_MERE"), T(casier, "CSRJD_PRENOMS_MERE"));
    }

    private static string Grille(List<Dictionary<string, string>> lignes) =>
        lignes.Count == 0 ? "" : JsonSerializer.Serialize(lignes.Select(l => l.Where(c => c.Value.Length > 0).ToDictionary(c => c.Key, c => c.Value)),
            new JsonSerializerOptions { Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping });

    // ------------------------------------------------------------------------------------------------ LA DEMANDE RECUE, dans le jeu a soi

    /// <summary>L'etat de l'action de RIG v2, porte a la demande posee : pas une saisie de l'ecran.</summary>
    private const string EtatAction = "(etat de l'action)";

    /// <summary>La demande telle qu'elle arrive : son code, son etat Q, sa liaison INPI et son action (un numero d'arrivee), comme avant la validation de RIG v2 ;
    /// pour une reprise, le dossier du meme type que la copie porte deja.</summary>
    private static async Task<string> PoserDemandeAsync(SqlConnection v2, SqlConnection v3, Dictionary<string, object?> d, string code, int dossier, Dictionary<string, string> valeurs)
    {
        var numero = "D99" + (DateTime.Now.Ticks / 1_000_000 % 100_000_000).ToString("00000000", CultureInfo.InvariantCulture);
        var reprise = code.StartsWith("REPRI", StringComparison.Ordinal);
        int? cible = null;
        if (reprise)
        {
            var types = code switch { "REPRIPP" => "'A1', 'I1'", "REPRIPP2" => "'A2', 'I2'", "REPRIAC" => "'AC'", "REPRIPM" => "'B1', 'C1', 'D1'", _ => "'B2', 'C2', 'D2'" };
            cible = Convert.ToInt32((await LireAsync(v3, $"SELECT TOP (1) Id FROM rcs.Dossier WHERE Genre = 'Rcs' AND TypeRcs IN ({types}) AND DateRadiation IS NULL ORDER BY CASE WHEN Id = @s THEN 0 ELSE 1 END, Id DESC",
                ("@s", dossier))).Single()["Id"], CultureInfo.InvariantCulture);
        }
        // Rejouer deux fois la même formalité : le dossier du rejeu précédent, dans SA copie, ne doit pas faire refuser le SIREN.
        if (valeurs.TryGetValue("Dossier RCS › SIREN", out var siren))
            await ExecuterSqlAsync(v3, "UPDATE rcs.Dossier SET DateRadiation = CONVERT(date, GETDATE()) WHERE Genre = 'Rcs' AND Siren = @s AND DateRadiation IS NULL", ("@s", siren));
        await ExecuterSqlAsync(v3, $"""
            DECLARE @action int = NULL;
            {(reprise ? "" : """
            INSERT INTO rcs.Action (NumeroArrivee, DateArrivee, CodeProcessus, EtatAction)
            VALUES (CONCAT(RIGHT(YEAR(@arrivee), 2), 'r', RIGHT(@numero, 6)), @arrivee, @code, @etat);
            SET @action = SCOPE_IDENTITY();
            """)}
            INSERT INTO rcs.Demande (NumeroDemande, Nom, Etat, CodeFonction, CreeLe, NumeroLiaison, EstArriveeSaisie, Libelle, LibelleEcran)
            VALUES (@numero, @nom, 'Q', @code, @creation, @liaison, 1, @libelle, @ecran);
            DECLARE @demande int = SCOPE_IDENTITY();
            INSERT INTO rcs.DemandeObjet (IdDemande, Nature, Role, IdAction) SELECT @demande, 'Action', 'Principal', @action WHERE @action IS NOT NULL;
            INSERT INTO rcs.DemandeObjet (IdDemande, Nature, Role, IdDossier) SELECT @demande, 'Dossier', 'Principal', @cible WHERE @cible IS NOT NULL;
            """, ("@numero", numero), ("@creation", DateTime.Today - (_jourSource - Convert.ToDateTime(d["DMND_DATE_CREATION"], CultureInfo.InvariantCulture).Date)),
            // Une demande dont l'agent avait corrige le type avant de la valider (MDEMANDE : CorrectionDemandeV2) porte son libelle et l'etat 2 : 285 des 285 immatriculations libellees depuis 2025.
            ("@libelle", d["DMND_LIBELLE"]), ("@ecran", d["DMND_LIBELLE_ECRAN"]), ("@etat", (d["DMND_ID_ACTRC"] is { } vraie && !reprise ? (string?)valeurs.GetValueOrDefault(EtatAction) : null) ?? "1"), ("@code", code), ("@nom", d["DMND_NOM"]), ("@liaison", d["DMND_NUM_LIAISON"]), ("@cible", cible),
            ("@arrivee", reprise ? DateTime.Now : DateTime.Parse(valeurs["Demande reçue › Date d'arrivée"], CultureInfo.InvariantCulture)));
        // La notification d'un autre greffe dont la demande est nee (DEMAT_NOTIF) : sa reference passe sur la facture.
        foreach (var n in await LireAsync(v2, "SELECT * FROM dbo.DEMAT_NOTIF WHERE DMTNTF_ID_DMND = @i", ("@i", d["DMND_ID_DMND"])))
            await ExecuterSqlAsync(v3, """
                INSERT INTO v2.DEMAT_NOTIF (DMTNTF_DATE_CREATION, DMTNTF_ETAT_TRAITEMENT, DMTNTF_ID_DMND, DMTNTF_CODE_GREFFE_EMETTEUR, DMTNTF_REFERENCE_FORMALITE, DMTNTF_TYPE_NOTIF, DMTNTF_SIREN, DMTNTF_TEXTE_MENTION)
                SELECT GETDATE(), '2', Id, @g, @r, @t, @s, @m FROM rcs.Demande WHERE NumeroDemande = @n
                """, ("@n", numero), ("@g", n["DMTNTF_CODE_GREFFE_EMETTEUR"]), ("@r", n["DMTNTF_REFERENCE_FORMALITE"]), ("@t", n["DMTNTF_TYPE_NOTIF"]), ("@s", n["DMTNTF_SIREN"]), ("@m", n["DMTNTF_TEXTE_MENTION"]));
        return numero;
    }

    // ------------------------------------------------------------------------------------------------ LA COMPARAISON

    private static Task<List<Dictionary<string, object?>>> LignesAsync(SqlConnection cn, string requete, string ordre, Dictionary<string, object?> demande) =>
        LireAsync(cn, $"SELECT {requete} ORDER BY {ordre}", ("@d", demande["DMND_ID_DMND"]), ("@s", demande["DMND_ID_DSRCS"]),
            ("@a", demande["DMND_ID_ACTRC"]), ("@b", demande.GetValueOrDefault("DMND_ID_ACTION_2")), ("@n", demande["DMND_NUM_DEMANDE"]));

    private static bool Ignoree(string c) => (c.Contains("_ID_", StringComparison.Ordinal) && !c.Contains("ID_ADRBS", StringComparison.Ordinal))
                                             || PoseesApres.Any(p => c.Contains(p, StringComparison.OrdinalIgnoreCase));

    private static string Jj(DateTime date) => date.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture);

    private static async Task<string> NormaliserAsync(SqlConnection cn, string schema, string colonne, object? valeur, DateTime jour)
    {
        if (colonne.Contains("ID_ADRBS", StringComparison.Ordinal))
        {
            if (valeur is null) return "";
            var a = (await LireAsync(cn, schema == "dbo" ? "SELECT ADRBS_CODE_POSTAL AS Cp, ADRBS_LOCALITE_POSTALE AS Ville, ADRBS_PAYS AS Pays FROM dbo.ADRESSE_BASE WHERE ADRBS_ID_ADRBS = @i"
                                                         : "SELECT CodePostal AS Cp, Localite AS Ville, Pays FROM rcs.Adresse WHERE Id = @i", ("@i", valeur))).FirstOrDefault();
            return a is null ? "?" : $"{T(a, "Cp")} {T(a, "Ville")}{(T(a, "Pays") is "" or "FRA" ? "" : " " + T(a, "Pays"))}".Trim();
        }
        var texte = valeur switch
        {
            null => "",
            DateTime t when t.Date == jour => "JOUR",
            // Une échéance comptée du jour (99 ans, 5 ans), ou une arrivée quelques jours avant lui.
            DateTime t when t.Date > jour && (t.Month, t.Day) == (jour.Month, jour.Day) => $"JOUR+{t.Year - jour.Year}ans",
            DateTime t when colonne.EndsWith("DATE_ARRIVEE", StringComparison.Ordinal) || colonne == "DMND_DATE_CREATION" => $"JOUR-{(jour - t.Date).Days}",
            DateTime t => t.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
            bool b => b ? "1" : "",
            double or float or decimal => Convert.ToDecimal(valeur, CultureInfo.InvariantCulture).ToString("0.####", CultureInfo.InvariantCulture),
            _ => Convert.ToString(valeur, CultureInfo.InvariantCulture)!.Trim(),
        };
        if (texte is "0" or "False") return "";
        // Le tarif change de periode (24-, puis 26- depuis le 02/03/2026) : le meme article.
        if (colonne == "ARTUT_CODE_ARTICLE" && texte.IndexOf('-') is 2) texte = texte[3..];
        // La copie de dev porte le code 9995 (INFO_GREFFE de RIG_DEV), le greffe qui a validé la formalité 3801 : le même greffe, le nôtre.
        if ((colonne.EndsWith("CODE_GREFFE", StringComparison.Ordinal) || colonne.EndsWith("CODE_GREFFE_2", StringComparison.Ordinal)) && texte is "9995" or "3801") return "NOTRE GREFFE";
        // La série des factures de la V3 a son préfixe provisoire (NUM-020, « V3- ») : une règle connue, pas un écart de ce geste.
        if (colonne.EndsWith("NUMERO_FACTURE", StringComparison.Ordinal) && texte.StartsWith("V3-", StringComparison.Ordinal)) texte = texte[3..];
        // Un texte peut citer le jour (« ... du 22/12/2026 »).
        texte = texte.Replace(jour.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture), "JOUR", StringComparison.Ordinal);
        var numero = new[] { "NUM_GESTION", "NUM_CHRONO", "NUM_DEPOT", "NUM_ARRIVEE", "NUM_DEMANDE", "NUM_MENTION", "LES_NUMEROS", "NUMERO_FACTURE", "NUM_INDICATIF", "NUM_RECOMMANDE", "NUM_PARAPHE", "NUM_PARA_CREES" }.Any(n => colonne.EndsWith(n, StringComparison.Ordinal));
        texte = texte.ReplaceLineEndings(" / ");
        // Le nom d'une demande de paraphe porte ses numeros (« ALPES MENUISERIE 2600123  2600124 »).
        if (colonne == "DMND_NOM") texte = Regex.Replace(texte, @"\b2\d{6}\b", "9999999");
        // Le numero d'une demande au Tresor (« 2026TPG0055 »).
        if (colonne == "DMND_NOM") texte = Regex.Replace(texte, @"\b\d{4}TPG\d{4}\b", "9999TPG9999");
        // La copie rejouee d'une demande recue porte « X » a la place de son « D ».
        if (colonne.EndsWith("NUM_DEMANDE", StringComparison.Ordinal) && texte.StartsWith('X')) texte = "D" + texte[1..];
        // Le numero de la demande dans les parametres d'une edition, celui du depot dans son libelle, le rang de l'evenement dans sa source.
        if (colonne is "DMNED_PARAMETRE_GENERATION" or "DMNED_LIBELLE_DOCUMENT") texte = Regex.Replace(Regex.Replace(texte, "\"[DX](\\d{10})\"", "\"D9999999999\""), @"\b([A-Z][A-Z0-9]*\d{4}/)\d+$", "${1}99999");
        return numero ? string.Concat(texte.Select(c => char.IsAsciiDigit(c) ? '9' : c)) : texte;
    }

    // ------------------------------------------------------------------------------------------------ LES LECTURES

    internal static async Task<List<Dictionary<string, object?>>> LireAsync(SqlConnection cn, string sql, params (string Nom, object? Valeur)[] p)
    {
        await using var cmd = new SqlCommand(SousNomsV2(sql), cn) { CommandTimeout = 120 };
        foreach (var (nom, valeur) in p) cmd.Parameters.AddWithValue(nom, valeur ?? DBNull.Value);
        await using var r = await cmd.ExecuteReaderAsync();
        var lignes = new List<Dictionary<string, object?>>();
        while (await r.ReadAsync())
        {
            var ligne = new Dictionary<string, object?>(StringComparer.OrdinalIgnoreCase);
            for (var i = 0; i < r.FieldCount; i++) ligne[r.GetName(i)] = r.IsDBNull(i) ? null : r.GetValue(i);
            lignes.Add(ligne);
        }
        return lignes;
    }

    private static async Task ExecuterSqlAsync(SqlConnection cn, string sql, params (string Nom, object? Valeur)[] p)
    {
        await using var cmd = new SqlCommand(SousNomsV2(sql), cn) { CommandTimeout = 120 };
        foreach (var (nom, valeur) in p) cmd.Parameters.AddWithValue(nom, valeur ?? DBNull.Value);
        await cmd.ExecuteNonQueryAsync();
    }

    private static async Task<Dictionary<string, object?>> AdresseAsync(SqlConnection v2, object? id) =>
        (await LireAsync(v2, "SELECT * FROM dbo.ADRESSE_BASE WHERE ADRBS_ID_ADRBS = @i", ("@i", id))).Single();

    private static readonly Dictionary<string, string> TypesVoie = [];
    // Au-dela des 70 caracteres d'une voie, le type s'abrege, comme le ferait l'agent a qui la V3 refuse la saisie (« ZA » pour « Zone d'Activité économique », 6867867).
    private static string Voie(Dictionary<string, object?> a)
    {
        string Ecrite(string type) => string.Join(" ", new[] { T(a, "ADRBS_NUM_VOIE"), T(a, "ADRBS_COMPLEMENT_NO"), type, T(a, "ADRBS_NOM_VOIE") }.Where(p => p.Length > 0));
        return Ecrite(TypesVoie.GetValueOrDefault(T(a, "ADRBS_TYPE_VOIE"), T(a, "ADRBS_TYPE_VOIE"))) is { Length: <= 70 } entiere ? entiere : Ecrite(T(a, "ADRBS_TYPE_VOIE"));
    }

    private static string T(Dictionary<string, object?> r, string colonne) => r.GetValueOrDefault(colonne) is { } v ? Convert.ToString(v, CultureInfo.InvariantCulture)!.Trim() : "";
    private static bool Vrai(object? v) => v is true || (v is not (null or bool) && Convert.ToString(v, CultureInfo.InvariantCulture)!.Trim() == "1");
    /// <summary>Le jour ou RIG v2 a valide la formalite rejouee : une date saisie egale a ce jour se resaisit egale au jour du rejeu.</summary>
    private static DateTime _jourSource;
    private static string Jour(object? v) => v is DateTime d ? Rejouee(d).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) : "";
    private static DateTime Rejouee(DateTime d) => d.Date == _jourSource ? DateTime.Today : d;
    private static string JourFr(object? v) => v is DateTime d ? Rejouee(d).ToString("dd/MM/yyyy", CultureInfo.InvariantCulture) : "";
}
