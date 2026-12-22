using System.Globalization;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.Data.SqlClient;
using RigV3.Base;
using RigV3.Contrats.EcransGeneres;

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
internal static class RejouerFormalite
{
    private const string Source = "Server=SQL-DEV\\DEV;Database=RIG_DEV;Integrated Security=True;TrustServerCertificate=True;ApplicationIntent=ReadOnly;Application Name=RigV3.RejouerFormalite";

    private static readonly string[] PoseesApres =
    [
        "ETAT_TRANSMISSION", "DATE_MODIF_FLAG_TRANS", "GUID", "GED", "INPI_ETAT", "INFOGREFFE", "EDI_", "VIDI", "ARCHIV", "ENVOI_CJN", "RETOUR_CJN", "ETAT_CJN", "RECEP_REJET", "CODE_REJET", "NUMERO_SOURCE",
        "COM_INSEE", "ARROND", "NUMERISE", "NBR_PAGES", "DEMAT", "EMPREINTE", "PAGE_GARDE", "COMPTABILISATION", "SIGN_", "FLUX_XML", "DATE_CREA_XML", "ETAT_XML", "BORDEREAU", "DATE_ENVOI", "DATE_PUBLICITE", "ETAT_ELECT", "BDCCR_NUM_FACTURE", "NUMERO_ANNONCE", "DATE_FACTURE", "MONTANT_FACTURE", "DEVISE_FACTURE", "INFOG_ETAT",
        "CSRJD_DATE_HEURE_CREATION", "ARRIVEE_SAISIE", "FOCUS",
        "ETAT_BODACC", "PARUTION", "NOM_UTILISATEUR", "UTLST", "NOM_FILE", "DESTINATION_PHYSIQUE", "DATE_EDT", "DATE_TRANSMISSION", "ETAT_TRS", "ETAT_EDT", "DATE_TVA", "TRANSFERER", "TRANSFERE",
        "URL_ANNONCE", "IDENTIFIANT_CLIENT", "DESIGNATION_FACTURATION", "ADRESSE_FACTURATION", "POSTAL_FACTURATION", "POSTALE_FACTURATION", "REFERENCES_CLIENT", "NOM_DOMAINE",
        // Le rang d'un acte est son rang de saisie : les champs dates de l'ecran V3 passent avant sa grille.
        "ACTDP_NUM_ORDRE",
        // Le client facture est un client du jeu, pas celui de la formalite : son adresse n'est pas la sienne.
        "FACTU_ID_ADRBS",
    ];

    /// <summary>Une table comparee : son nom V2, le FROM ... WHERE de chaque cote (@d = la demande, @s = le dossier, @a et @b = les deux actions), l'ordre des lignes.</summary>
    private sealed record Table(string Nom, string V2, string V3, string Ordre);

    private static Table Meme(string nom, string filtre, string ordre) => new(nom, $"* FROM dbo.{nom} WHERE {filtre}", $"* FROM v2.{nom} WHERE {filtre}", ordre);

    private static readonly Table[] Tables =
    [
        Meme("DEMANDE", "DMND_ID_DMND = @d", "DMND_ID_DMND"),
        new("DOSSIER_RCS", "* FROM dbo.DOSSIER_RCS WHERE DSSRC_ID_DSRCS = @s", """
            TypeRcs AS DSSRC_TYPE_RCS, NumeroGestion AS DSSRC_NUM_GESTION, Siren AS DSSRC_SIREN, DateImmatriculation AS DSSRC_DATE_IMMAT, MotifImmatriculation AS DSSRC_MOTIF_IMMAT,
            DateMaj AS DSSRC_DATE_MAJ, EtatDossier AS DSSRC_ETAT_DOSSIER, EtatInfo AS DSSRC_ETAT_INFO, EtatVax AS DSSRC_ETAT_VAX, DateMajInfogreffe AS DSSRC_DATE_MAJ_INFOG,
            DateMajIntergreffe AS DSSRC_DATE_MAJ_INTERG, DateMajCaducite AS DSSRC_DATE_MAJ_CADUCITE, AutoEntrepreneur AS DSSRC_AUTO_ENTREPRENEUR, Eirl AS DSSRC_EIRL,
            DatePremiereImmatriculation AS DSSRC_DATE_PREMIERE_IMMATRICULATION, DateRadiation AS DSSRC_DATE_RADIATION FROM rec.DossierRcs WHERE Id = @s
            """, "DSSRC_NUM_GESTION"),
        Meme("INSCRIT_PP", "INSPP_ID_DSRCS = @s", "INSPP_ID_INSPP"),
        Meme("INSCRIT_PM", "INSPM_ID_DSRCS = @s", "INSPM_ID_INSPM"),
        Meme("CAPITAL", "CPTL_ID_INSPM IN (SELECT INSPM_ID_INSPM FROM {0}.INSCRIT_PM WHERE INSPM_ID_DSRCS = @s)", "CPTL_ID_CPTL"),
        new("ACTION_RCS", "* FROM dbo.ACTION_RCS WHERE ACTRC_ID_ACTRC IN (@a, @b)", """
            Id AS ACTRC_ID_ACTRC, NumeroArrivee AS ACTRC_NUM_ARRIVEE, DateArrivee AS ACTRC_DATE_ARRIVEE, CodeProcessus AS ACTRC_CODE_PROSS, EtatInfo AS ACTRC_ETAT_INFO,
            EtatAction AS ACTRC_ETAT_ACTION, SurNotification AS ACTRC_SUR_NOTIFICATION FROM rec.ActionRegistre WHERE Id IN (@a, @b)
            """, "ACTRC_ID_ACTRC"),
        Meme("EVENEMENT_RCS", "EVNRC_ID_ACTRC IN (@a, @b)", "EVNRC_NUM_ORDRE"),
        new("INSCRIPTION_RCS", "* FROM dbo.INSCRIPTION_RCS WHERE INSRC_ID_INSRC IN (SELECT ACTRC_ID_INSRC FROM dbo.ACTION_RCS WHERE ACTRC_ID_ACTRC IN (@a, @b))",
            "* FROM v2.INSCRIPTION_RCS WHERE INSRC_ID_INSRC IN (SELECT IdInscriptionRegistre FROM rec.ActionRegistre WHERE Id IN (@a, @b))", "INSRC_ID_INSRC"),
        new("DEPOT_RCS", "* FROM dbo.DEPOT_RCS WHERE DPTRC_ID_DPTRC IN (SELECT ACTRC_ID_DPTRC FROM dbo.ACTION_RCS WHERE ACTRC_ID_ACTRC = @a)",
            "* FROM v2.DEPOT_RCS WHERE DPTRC_ID_DPTRC IN (SELECT IdDepot FROM rec.ActionRegistre WHERE Id = @a)", "DPTRC_ID_DPTRC"),
        new("ACTE_DEPOSE", "* FROM dbo.ACTE_DEPOSE WHERE ACTDP_ID_DPTRC IN (SELECT ACTRC_ID_DPTRC FROM dbo.ACTION_RCS WHERE ACTRC_ID_ACTRC = @a)",
            "* FROM v2.ACTE_DEPOSE WHERE ACTDP_ID_DPTRC IN (SELECT IdDepot FROM rec.ActionRegistre WHERE Id = @a)", "ACTDP_ABREGE_PIECE"),
        Meme("MENTION_OBSERVATION", "MNTOB_ID_ACTRC IN (@a, @b)", "MNTOB_NUM_ORDRE"),
        new("OBSERVATION_RCS", "OBSRC_TEXTE_MENTION FROM dbo.OBSERVATION_RCS JOIN dbo.MENTION_OBSERVATION ON MNTOB_ID_OBSRC = OBSRC_ID_OBSRC WHERE MNTOB_ID_ACTRC IN (@a, @b)",
            "OBSRC_TEXTE_MENTION FROM v2.OBSERVATION_RCS JOIN v2.MENTION_OBSERVATION ON MNTOB_ID_OBSRC = OBSRC_ID_OBSRC WHERE MNTOB_ID_ACTRC IN (@a, @b)", "MNTOB_NUM_ORDRE"),
        Meme("ETABLISSEMENT", "ETBLS_ID_DSRCS = @s", "ETBLS_TYPE_ADRESSE"),
        Meme("ACTIVITE", "ACTVT_ID_DSRCS = @s", "ACTVT_ID_ACTVT"),
        new("ACTIVITE", "* FROM dbo.ACTIVITE WHERE ACTVT_ID_ACTVT IN (SELECT ETBLS_ID_ACTVT FROM dbo.ETABLISSEMENT WHERE ETBLS_ID_DSRCS = @s)",
            "* FROM v2.ACTIVITE WHERE ACTVT_ID_ACTVT IN (SELECT ETBLS_ID_ACTVT FROM v2.ETABLISSEMENT WHERE ETBLS_ID_DSRCS = @s)", "ACTVT_ID_ACTVT"),
        Meme("DIRIGEANT", "DRGNT_ID_DSRCS = @s", "DRGNT_NUM_ORDRE"),
        Meme("DIRIGEANT_PP", "DRGPP_ID_DRGNT IN (SELECT DRGNT_ID_DRGNT FROM {0}.DIRIGEANT WHERE DRGNT_ID_DSRCS = @s)", "DRGPP_PATRONYME, DRGPP_PRENOMS_ETAT_CIVIL"),
        Meme("BENEFICIAIRE_EFFECTIF", "BENEF_ID_DSRCS = @s", "BENEF_ID_BENEF"),
        Meme("BEN_EFFEC_MODAL_CTRL", "BENMC_ID_BENEF IN (SELECT BENEF_ID_BENEF FROM {0}.BENEFICIAIRE_EFFECTIF WHERE BENEF_ID_DSRCS = @s)", "BENMC_ID_BENMC"),
        Meme("CASIER_JUDICIAIRE", "CSRJD_ID_ACTRC = @a", "CSRJD_NUM_ORDRE"),
        Meme("EXERCICE", "EXRCC_ID_DSRCS = @s", "EXRCC_NUM_ORDRE"),
        new("BODACC", "* FROM dbo.BODACC WHERE BDCCR_ID_BDCRC IN (SELECT ACTRC_ID_BDCRC FROM dbo.ACTION_RCS WHERE ACTRC_ID_ACTRC = @a)",
            "* FROM v2.BODACC WHERE BDCCR_ID_BDCRC IN (SELECT IdAnnonceBodacc FROM rec.ActionRegistre WHERE Id = @a)", "BDCCR_ID_BDCRC"),
        new("BODACC_RCS_XML", "* FROM dbo.BODACC_RCS_XML WHERE BDCRCX_ID_BDCRC IN (SELECT ACTRC_ID_BDCRC FROM dbo.ACTION_RCS WHERE ACTRC_ID_ACTRC = @a)",
            "* FROM v2.BODACC_RCS_XML WHERE BDCRCX_ID_BDCRC IN (SELECT IdAnnonceBodacc FROM rec.ActionRegistre WHERE Id = @a)", "BDCRCX_ID_BDCRCX"),
        Meme("FACTURE", "FACTU_NUM_DEMANDE = @n", "FACTU_NUMERO_FACTURE"),
        Meme("ARTICLE_UTILISE", "ARTUT_NUM_DEMANDE = @n", "ARTUT_ID_ARTUT"),
        Meme("LIGNE_EDITION", "LGEDT_ID_DMND = @d AND LGEDT_CODE_MODELE_DOC NOT LIKE 'ARECLA%'", "LGEDT_NUM_ORDRE, LGEDT_CODE_MODELE_DOC"),
    ];

    /// <summary>L'ecran V3 qui saisit chaque code processus de RIG v2.</summary>
    private static string? Ecran(string code) => code switch
    {
        "B1_C" or "B1_T" or "D1" or "D1_T" => "PROC_IMMAT",
        "A1_C" or "A1_T" or "I1" => "PROC_IMMATPP",
        "IAC" => "PROC_IMMATAC",
        "B2" => "PROC_IMMATSEC",
        "REPRIPM" or "REPRIPM2" or "REPRIPP" => "PROC_REPRIPM",
        _ => null,
    };

    /// <summary>Rend 0 sans ecart, 4 avec, 1 si la V3 refuse la saisie, 2 pour une demande ou un jeu inutilisable.</summary>
    internal static async Task<int> ExecuterAsync(int idDemande, string adresse, string fichier, TextWriter sortie, string? source = null)
    {
        if (!File.Exists(fichier) || Path.GetFullPath(fichier).Equals(Path.GetFullPath(PreparationDonneesDev.FichierParDefaut), StringComparison.OrdinalIgnoreCase))
        {
            sortie.WriteLine($"Refuse : --fichier doit nommer un jeu de dev A SOI (RIGV3_DONNEES_DEV), pas celui de tous ({PreparationDonneesDev.FichierParDefaut}).");
            return 2;
        }
        var jeu = JsonDocument.Parse(File.ReadAllText(fichier)).RootElement;
        string J(string nom) => jeu.GetProperty(nom).GetString()!;
        // Le SQL Server des bancs de ce poste (RIGV3_SQL) : celui du jeu, et local.
        var chaine = new SqlConnectionStringBuilder(BaseJetable.ServeurDesBancs());
        if (!BaseJetable.EstServeurLocal(chaine.ConnectionString) || chaine.DataSource != J("serveur"))
        {
            sortie.WriteLine($"Refuse : le jeu est sur {J("serveur")}, RIGV3_SQL vise {chaine.DataSource} (un SQL Server de ce poste).");
            return 2;
        }
        chaine.InitialCatalog = J("baseV3");
        await using var v2 = new SqlConnection(source ?? Source);
        await v2.OpenAsync();
        await using var v3 = new SqlConnection(chaine.ConnectionString);
        await v3.OpenAsync();

        var d = (await LireAsync(v2, "SELECT * FROM dbo.DEMANDE WHERE DMND_ID_DMND = @d", ("@d", idDemande))).SingleOrDefault();
        if (d is null || T(d, "DMND_ETAT_DEMANDE") != "V" || Ecran(T(d, "DMND_CODE_PROSS")) is not { } ecran)
        {
            sortie.WriteLine($"Refuse : la demande {idDemande} n'est pas une immatriculation ni une reprise validee.");
            return 2;
        }
        var code = T(d, "DMND_CODE_PROSS");
        var dossier = Convert.ToInt32(d["DMND_ID_DSRCS"], CultureInfo.InvariantCulture);
        foreach (var t in await LireAsync(v3, "SELECT Code, Libelle FROM ref.TypeVoie")) TypesVoie[T(t, "Code")] = T(t, "Libelle");
        _jourSource = Convert.ToDateTime(d["DMND_DATE_VALIDATION"], CultureInfo.InvariantCulture).Date;
        var valeurs = await SaisieAsync(v2, v3, d, dossier, code);
        var numero = await PoserDemandeAsync(v3, d, code, dossier, valeurs);
        valeurs["Demande reçue › N° de la demande"] = numero;
        foreach (var vide in valeurs.Where(v => v.Value.Length == 0).Select(v => v.Key).ToList()) valeurs.Remove(vide);

        using var http = new HttpClient { BaseAddress = new Uri(adresse), Timeout = TimeSpan.FromMinutes(3) };
        http.DefaultRequestHeaders.Add("X-RigV3-Compte", J("compte"));
        var json = new JsonSerializerOptions(JsonSerializerDefaults.Web);
        var reponse = await http.PostAsJsonAsync(RoutesEcransGeneres.GestesPour(J("greffe"), ecran), new GesteEcran(TypeGeste.Creer, [], valeurs), json);
        var texte = await reponse.Content.ReadAsStringAsync();
        sortie.WriteLine($"{code} {idDemande} -> {ecran}, demande {numero} : {(int)reponse.StatusCode}");
        sortie.WriteLine("  " + texte);
        var ecrite = (await LireAsync(v3, "SELECT * FROM v2.DEMANDE WHERE DMND_NUM_DEMANDE = @n", ("@n", numero))).Single();
        if (!reponse.IsSuccessStatusCode || T(ecrite, "DMND_ETAT_DEMANDE") != "V") { sortie.WriteLine("  REFUSEE par la V3 : rien a comparer."); return 1; }

        var ecarts = 0;
        foreach (var t in Tables)
        {
            // Une reprise ne touche que la demande, les dates du dossier et les editions : son dossier n'est pas le meme des deux cotes.
            if (code.StartsWith("REPRI", StringComparison.Ordinal) && t.Nom is not ("DEMANDE" or "DOSSIER_RCS" or "FACTURE" or "ARTICLE_UTILISE" or "LIGNE_EDITION")) continue;
            var avant = await LignesAsync(v2, "dbo", t.V2, t.Ordre, d);
            var apres = await LignesAsync(v3, "v2", t.V3, t.Ordre, ecrite);
            var (jourV2, jourV3) = (Convert.ToDateTime(d["DMND_DATE_VALIDATION"]).Date, Convert.ToDateTime(ecrite["DMND_DATE_VALIDATION"]).Date);
            if (avant.Count != apres.Count) { ecarts++; sortie.WriteLine($"  ECART {t.Nom} : {avant.Count} ligne(s) en V2, {apres.Count} en V3"); }
            for (var i = 0; i < Math.Min(avant.Count, apres.Count); i++)
                foreach (var colonne in avant[i].Keys.Where(c => apres[i].ContainsKey(c) && !Ignoree(c)
                                                                         && !(code.StartsWith("REPRI", StringComparison.Ordinal) && t.Nom == "DOSSIER_RCS" && !c.StartsWith("DSSRC_DATE_MAJ", StringComparison.Ordinal))
                                                                         && !(code.StartsWith("REPRI", StringComparison.Ordinal) && c is "DMND_NUM_INDICATIF" or "DMND_LES_NUMEROS")))
                {
                    var (x, y) = (await NormaliserAsync(v2, "dbo", colonne, avant[i][colonne], jourV2), await NormaliserAsync(v3, "v3", colonne, apres[i][colonne], jourV3));
                    if (string.Equals(x, y, StringComparison.OrdinalIgnoreCase)) continue;
                    ecarts++;
                    sortie.WriteLine($"  ECART {t.Nom}[{i + 1}].{colonne} : V2 « {x} », V3 « {y} »");
                }
            if (avant.Count > 0) sortie.WriteLine($"  {t.Nom} : {avant.Count} ligne(s) comparee(s)");
        }
        sortie.WriteLine($"  {code} {idDemande} : {ecarts} ecart(s)");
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
        var etabs = await Q("SELECT * FROM dbo.ETABLISSEMENT WHERE ETBLS_ID_DSRCS = @s ORDER BY ETBLS_ID_ETBLS");
        Dictionary<string, object?>? Etab(params string[] types) => etabs.FirstOrDefault(e => types.Contains(T(e, "ETBLS_TYPE_ADRESSE")));
        var articles = (await Q("SELECT ARTUT_CODE_ARTICLE FROM dbo.ARTICLE_UTILISE WHERE ARTUT_NUM_DEMANDE = @n")).Select(a => T(a, "ARTUT_CODE_ARTICLE")).ToList();
        // Arrivée autant de jours avant la validation que dans RIG v2 : la V3 valide aujourd'hui.
        s["Demande reçue › Date d'arrivée"] = Jour(DateTime.Today - (Convert.ToDateTime(d["DMND_DATE_VALIDATION"], CultureInfo.InvariantCulture).Date - ((DateTime)action["ACTRC_DATE_ARRIVEE"]!).Date));
        s["Dossier RCS › SIREN"] = T(rcs, "DSSRC_SIREN");
        var transfert = code.EndsWith("_T", StringComparison.Ordinal);
        if (transfert)
        {
            const string e = "Transfert depuis un autre ressort › ";
            var (ancienSiege, ancienPrincipal) = (Etab("ASM", "AEPP")!, Etab("AEPM", "AEPP"));
            s[e + "Greffe d'origine"] = T(ancienSiege, "ETBLS_CODE_GREFFE");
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
            if (code != "A1_T")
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
            """)).Select(m => new Dictionary<string, string> { ["Mention"] = T(m, "MNTOB_CODE_MENTION"), ["Texte"] = T(m, "OBSRC_TEXTE_MENTION"),
                ["Diffusée sur l'extrait (oui ou non)"] = Vrai(m["MNTOB_DIFFUSABLE"]) ? "oui" : "non" }).ToList());
        if (evenements.Overlaps(["CSACB", "CSACD"])) s["Siège et établissement › Société sans activité"] = "true";
        if (evenements.Contains("OCDOM")) s["Dirigeants › Domiciles des dirigeants confidentiels"] = "true";
        if (evenements.Contains("ACONJ")) s[(code == "IAC" ? "Agent commercial › " : "Commerçant › ") + "Conjoint commun en biens informé"] = "true";
        var principal = Etab("EPM", "EPP", "APA", "EC", "ESM", "EPAM") ?? Etab("SPM")!;
        var activite = (await Q("SELECT a.* FROM dbo.ACTIVITE AS a JOIN dbo.ETABLISSEMENT AS e ON e.ETBLS_ID_ACTVT = a.ACTVT_ID_ACTVT WHERE e.ETBLS_ID_DSRCS = @s")).FirstOrDefault() ?? [];
        var objet = (await Q("SELECT * FROM dbo.ACTIVITE WHERE ACTVT_ID_DSRCS = @s")).FirstOrDefault() is { } o ? T(o, "ACTVT_ACTIVITE_DECLAREE") : "";
        s["Activité › Activité déclarée"] = objet.Length > 0 ? objet : T(activite, "ACTVT_ACTIVITE_DECLAREE");
        if (objet.Length > 0 && activite.Count > 0 && objet != T(activite, "ACTVT_ACTIVITE_DECLAREE") && code is "B1_C" or "B1_T" or "D1" or "D1_T")
            s["Activité › Activité de l'établissement, si différente"] = T(activite, "ACTVT_ACTIVITE_DECLAREE");
        s["Activité › Code NAF"] = T(activite, "ACTVT_CODE_NAF") is { Length: > 0 } naf ? naf
            : (await Q("SELECT * FROM dbo.ACTIVITE WHERE ACTVT_ID_DSRCS = @s")).FirstOrDefault() is { } ad ? T(ad, "ACTVT_CODE_NAF") : "";
        var section = code == "B2" ? "Établissement secondaire" : code is "B1_C" or "B1_T" or "D1" or "D1_T" ? "Siège et établissement" : "Établissement principal";
        var adresse = await AdresseAsync(v2, (Etab("SPM") ?? principal)["ETBLS_ID_ADRBS"]);
        (s[section + " › N° de voie"], s[section + " › Type de voie"], s[section + " › Voie"]) = (T(adresse, "ADRBS_NUM_VOIE"), T(adresse, "ADRBS_TYPE_VOIE"), T(adresse, "ADRBS_NOM_VOIE"));
        s[section + " › Complément d'adresse"] = T(adresse, "ADRBS_SUITE_ADRESSE");
        s[section + " › Code postal"] = T(adresse, "ADRBS_CODE_POSTAL");
        s[section + " › Commune"] = T(adresse, "ADRBS_LOCALITE_POSTALE");
        s[section + " › Date de début d'activité"] = Jour(principal["ETBLS_DATE_DEBUT"]
            ?? (await Q("SELECT TOP (1) EVNRC_DATE_EFFET FROM dbo.EVENEMENT_RCS WHERE EVNRC_ID_ACTRC = @a ORDER BY EVNRC_NUM_ORDRE")).FirstOrDefault()?["EVNRC_DATE_EFFET"]);
        s[section + " › Enseigne"] = T(principal, "ETBLS_ENSEIGNE");
        if (code != "B2")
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
        if (code != "B2" && Vrai(activite.GetValueOrDefault("ACTVT_ACTIVITE_AMBULANTE"))) s["Activité › Activité ambulante"] = "true";
        s["Activité › Nature de l'activité"] = T(activite, "ACTVT_NATURE_ACTIVITES");

        if (section == "Établissement principal")
        {
            if ((await LireAsync(v2, "SELECT ACTDP_DATE FROM dbo.ACTE_DEPOSE WHERE ACTDP_ID_DPTRC = @p AND ACTDP_ABREGE_PIECE = 'ACONJ'", ("@p", action["ACTRC_ID_DPTRC"]))).FirstOrDefault() is { } conjoint)
                s[(code == "IAC" ? "Agent commercial › " : "Commerçant › ") + "Attestation d'information du conjoint, date"] = Jour(conjoint["ACTDP_DATE"]);
            var pp = (await Q("SELECT * FROM dbo.INSCRIT_PP WHERE INSPP_ID_DSRCS = @s")).Single();
            var etape = code == "IAC" ? "Agent commercial › " : "Commerçant › ";
            if (code == "A1_C") s["Dossier RCS › Motif"] = T(rcs, "DSSRC_MOTIF_IMMAT") == "2" ? "Reprise après cessation" : "Nouveau commerçant";
            s["Dossier RCS › Micro-entrepreneur"] = T(rcs, "DSSRC_AUTO_ENTREPRENEUR") is "1" or "True" ? "true" : "";
            Identite(s, etape, pp, "INSPP");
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
            if (code == "B2")
            {
                var siege = Etab("HRM")!;
                var hr = await AdresseAsync(v2, siege["ETBLS_ID_ADRBS"]);
                const string e = "Immatriculation principale › ";
                (s[e + "Greffe de l'immatriculation principale"], s[e + "Siège — voie"], s[e + "Siège — code postal"], s[e + "Siège — commune"]) =
                    (T(siege, "ETBLS_CODE_GREFFE"), Voie(hr), T(hr, "ADRBS_CODE_POSTAL"), T(hr, "ADRBS_LOCALITE_POSTALE"));
                s["Établissement secondaire › Nom commercial"] = T(principal, "ETBLS_NOM_COMMERCIAL");
            }
            else await SocieteAsync(v2, s, pm, principal, dossier, action);
        }
        // Un client du jeu, actif, sans compte (une demande de l'INPI ne se facture pas a un client en compte).
        s["Facturation › Client à facturer"] = T((await LireAsync(v3, """
            SELECT TOP (1) c.Abrege FROM rec.Client AS c WHERE c.Statut = 'A' AND c.Type = 'D' AND NULLIF(c.Abrege, '') IS NOT NULL
              AND EXISTS (SELECT 1 FROM rec.ClientAdresse AS a WHERE a.IdClient = c.Id AND a.ParDefaut = 1) ORDER BY c.Id DESC
            """)).Single(), "Abrege");
        return s;
    }

    private static async Task SocieteAsync(SqlConnection v2, Dictionary<string, string> s, Dictionary<string, object?> pm, Dictionary<string, object?> principal, int dossier,
                                           Dictionary<string, object?> action)
    {
        Task<List<Dictionary<string, object?>>> Q(string sql) => LireAsync(v2, sql, ("@s", dossier), ("@i", pm["INSPM_ID_INSPM"]), ("@p", action["ACTRC_ID_DPTRC"]));
        s["Entreprise › Nom commercial"] = T(principal, "ETBLS_NOM_COMMERCIAL");
        s["Entreprise › Annonce BODACC"] = T(pm, "INSPM_BODACC_PUBLIER");
        s["Entreprise › Économie sociale et solidaire"] = Vrai(pm["INSPM_ECO_SOCI_SOLI"]) ? "true" : "";
        s["Entreprise › Durée en années"] = T(pm, "INSPM_DUREE");
        if ((await Q("SELECT * FROM dbo.CAPITAL WHERE CPTL_ID_INSPM = @i")).FirstOrDefault() is { } capital)
        {
            s["Entreprise › Capital"] = T(capital, "CPTL_MONTANT");
            s["Entreprise › Monnaie"] = T(capital, "CPTL_MONNAIE");
            s["Entreprise › Capital minimum statutaire"] = T(capital, "CPTL_MINIMUM_STATUTAIRE");
            s["Entreprise › Capital variable"] = Vrai(capital["CPTL_VARIABLE"]) ? "true" : "";
        }
        var autresActes = new List<Dictionary<string, string>>();
        foreach (var acte in await Q("SELECT * FROM dbo.ACTE_DEPOSE WHERE ACTDP_ID_DPTRC = @p"))
            if (T(acte, "ACTDP_ABREGE_PIECE") switch { "STC" or "STMJ" => "Date des statuts", "BANQ" => "Date de l'attestation de dépôt des fonds",
                    "LSOU" => "Date de la liste des souscripteurs", "LSSA" => "Date de la liste des sièges antérieurs", _ => null } is { } champ)
                s.TryAdd("Actes déposés › " + champ, Jour(acte["ACTDP_DATE"]));
            else autresActes.Add(new() { ["Pièce"] = T(acte, "ACTDP_ABREGE_PIECE"), ["Date de l'acte"] = JourFr(acte["ACTDP_DATE"]) });
        s["Actes déposés › Type de statuts"] = T(pm, "INSPM_CHOIX_STATUTS");
        s["Actes déposés › Autres actes"] = Grille(autresActes);
        if ((await Q("SELECT * FROM dbo.EXERCICE WHERE EXRCC_ID_DSRCS = @s AND EXRCC_NUM_ORDRE = 1")).FirstOrDefault() is { } exercice)
            s["Premier exercice › Date de clôture"] = Jour(exercice["EXRCC_DATE_CLOTURE"]);
        var (autres, morales, rangs) = (new List<Dictionary<string, string>>(), new List<Dictionary<string, string>>(), new Dictionary<object, int>());
        foreach (var dirigeant in await Q("SELECT * FROM dbo.DIRIGEANT WHERE DRGNT_ID_DSRCS = @s ORDER BY DRGNT_NUM_ORDRE"))
        {
            var fonction = T(dirigeant, "DRGNT_FONCTION_DIRIGEANT");
            var a = await AdresseAsync(v2, dirigeant["DRGNT_ID_ADRBS"]);
            if (Vrai(dirigeant["DRGNT_PERSONNE_PHYSIQUE"]))
            {
                var pp = (await LireAsync(v2, "SELECT * FROM dbo.DIRIGEANT_PP WHERE DRGPP_ID_DRGNT = @x", ("@x", dirigeant["DRGNT_ID_DRGNT"]))).Single();
                var ligne = new Dictionary<string, string> { ["Fonction"] = fonction };
                Identite(ligne, "", pp, "DRGPP");
                Parents(ligne, "", (await LireAsync(v2, "SELECT * FROM dbo.CASIER_JUDICIAIRE WHERE CSRJD_ID_ACTRC = @a AND CSRJD_PATRONYME = @n AND CSRJD_PRENOMS_ETAT_CIVIL = @p",
                    ("@a", action["ACTRC_ID_ACTRC"]), ("@n", pp["DRGPP_PATRONYME"]), ("@p", pp["DRGPP_PRENOMS_ETAT_CIVIL"]))).FirstOrDefault());
                (ligne["Domicile — voie"], ligne["Domicile — code postal"], ligne["Domicile — commune"]) = (Voie(a), T(a, "ADRBS_CODE_POSTAL"), T(a, "ADRBS_LOCALITE_POSTALE"));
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
                (ligne["Voie"], ligne["Code postal"], ligne["Commune"]) = (Voie(a), T(a, "ADRBS_CODE_POSTAL"), T(a, "ADRBS_LOCALITE_POSTALE"));
            }
            (ligne["% du capital"], ligne["% des droits de vote"]) = (T(b, "BENMC_CAPITAL_PCT_TOTAL"), T(b, "BENMC_DROITVOTE_PCT_TOTAL"));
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

    /// <summary>Les parents, que la demande de casier judiciaire porte pour une personne née à l'étranger.</summary>
    private static void Parents(Dictionary<string, string> s, string etape, Dictionary<string, object?>? casier)
    {
        if (casier is null) return;
        (s[etape + "Prénoms du père"], s[etape + "Nom de la mère"], s[etape + "Prénoms de la mère"]) =
            (T(casier, "CSRJD_PRENOMS_PERE"), T(casier, "CSRJD_NOM_MERE"), T(casier, "CSRJD_PRENOMS_MERE"));
    }

    private static string Grille(List<Dictionary<string, string>> lignes) =>
        lignes.Count == 0 ? "" : JsonSerializer.Serialize(lignes.Select(l => l.Where(c => c.Value.Length > 0).ToDictionary(c => c.Key, c => c.Value)),
            new JsonSerializerOptions { Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping });

    // ------------------------------------------------------------------------------------------------ LA DEMANDE RECUE, dans le jeu a soi

    /// <summary>La demande telle qu'elle arrive : son code, son etat Q, sa liaison INPI et son action (un numero d'arrivee), comme avant la validation de RIG v2 ;
    /// pour une reprise, le dossier du meme type que la copie porte deja.</summary>
    private static async Task<string> PoserDemandeAsync(SqlConnection v3, Dictionary<string, object?> d, string code, int dossier, Dictionary<string, string> valeurs)
    {
        var numero = "D99" + (DateTime.Now.Ticks / 1_000_000 % 100_000_000).ToString("00000000", CultureInfo.InvariantCulture);
        var reprise = code.StartsWith("REPRI", StringComparison.Ordinal);
        int? cible = null;
        if (reprise)
        {
            var types = code == "REPRIPP" ? "'A1', 'I1'" : code == "REPRIPM" ? "'B1', 'C1', 'D1'" : "'B2', 'C2', 'D2'";
            cible = Convert.ToInt32((await LireAsync(v3, $"SELECT TOP (1) Id FROM rec.DossierRcs WHERE TypeRcs IN ({types}) AND DateRadiation IS NULL ORDER BY CASE WHEN Id = @s THEN 0 ELSE 1 END, Id DESC",
                ("@s", dossier))).Single()["Id"], CultureInfo.InvariantCulture);
        }
        // Rejouer deux fois la même formalité : le dossier du rejeu précédent, dans SA copie, ne doit pas faire refuser le SIREN.
        if (valeurs.TryGetValue("Dossier RCS › SIREN", out var siren))
            await ExecuterSqlAsync(v3, "UPDATE rec.DossierRcs SET DateRadiation = CONVERT(date, GETDATE()) WHERE Siren = @s AND DateRadiation IS NULL", ("@s", siren));
        await ExecuterSqlAsync(v3, $"""
            DECLARE @action int = NULL;
            {(reprise ? "" : """
            INSERT INTO rec.ActionRegistre (NumeroArrivee, DateArrivee, CodeProcessus, EtatInfo, EtatAction, SurNotification)
            VALUES (CONCAT(RIGHT(YEAR(@arrivee), 2), 'r', RIGHT(@numero, 6)), @arrivee, @code, '1', '1', 0);
            SET @action = SCOPE_IDENTITY();
            """)}
            INSERT INTO v2.DEMANDE (DMND_NUM_DEMANDE, DMND_NOM, DMND_ETAT_DEMANDE, DMND_CODE_PROSS, DMND_DATE_CREATION, DMND_NUM_LIAISON, DMND_ID_ACTRC, DMND_ID_DSRCS,
                DMND_EN_COURS, DMND_FOCUS, DMND_ARRIVEE_SAISIE, DMND_EDITION, DMND_INHIBEE, DMND_FACTURE)
            VALUES (@numero, @nom, 'Q', @code, @arrivee, @liaison, @action, @cible, 0, 0, 1, 0, 0, 0)
            """, ("@numero", numero), ("@code", code), ("@nom", d["DMND_NOM"]), ("@liaison", d["DMND_NUM_LIAISON"]), ("@cible", cible),
            ("@arrivee", reprise ? DateTime.Now : DateTime.Parse(valeurs["Demande reçue › Date d'arrivée"], CultureInfo.InvariantCulture)));
        return numero;
    }

    // ------------------------------------------------------------------------------------------------ LA COMPARAISON

    private static Task<List<Dictionary<string, object?>>> LignesAsync(SqlConnection cn, string schema, string requete, string ordre, Dictionary<string, object?> demande) =>
        LireAsync(cn, $"SELECT {requete.Replace("{0}", schema, StringComparison.Ordinal)} ORDER BY {ordre}", ("@d", demande["DMND_ID_DMND"]), ("@s", demande["DMND_ID_DSRCS"]),
            ("@a", demande["DMND_ID_ACTRC"]), ("@b", demande.GetValueOrDefault("DMND_ID_ACTION_2")), ("@n", demande["DMND_NUM_DEMANDE"]));

    private static bool Ignoree(string c) => (c.Contains("_ID_", StringComparison.Ordinal) && !c.Contains("ID_ADRBS", StringComparison.Ordinal))
                                             || PoseesApres.Any(p => c.Contains(p, StringComparison.OrdinalIgnoreCase));

    private static async Task<string> NormaliserAsync(SqlConnection cn, string schema, string colonne, object? valeur, DateTime jour)
    {
        if (colonne.Contains("ID_ADRBS", StringComparison.Ordinal))
        {
            if (valeur is null) return "";
            var a = (await LireAsync(cn, schema == "dbo" ? "SELECT ADRBS_CODE_POSTAL AS Cp, ADRBS_LOCALITE_POSTALE AS Ville FROM dbo.ADRESSE_BASE WHERE ADRBS_ID_ADRBS = @i"
                                                         : "SELECT CodePostal AS Cp, Localite AS Ville FROM rcs.Adresse WHERE Id = @i", ("@i", valeur))).FirstOrDefault();
            return a is null ? "?" : $"{T(a, "Cp")} {T(a, "Ville")}";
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
        var numero = new[] { "NUM_GESTION", "NUM_CHRONO", "NUM_DEPOT", "NUM_ARRIVEE", "NUM_DEMANDE", "NUM_MENTION", "LES_NUMEROS", "NUMERO_FACTURE", "NUM_INDICATIF" }.Any(n => colonne.EndsWith(n, StringComparison.Ordinal));
        texte = texte.ReplaceLineEndings(" / ");
        return numero ? string.Concat(texte.Select(c => char.IsAsciiDigit(c) ? '9' : c)) : texte;
    }

    // ------------------------------------------------------------------------------------------------ LES LECTURES

    private static async Task<List<Dictionary<string, object?>>> LireAsync(SqlConnection cn, string sql, params (string Nom, object? Valeur)[] p)
    {
        await using var cmd = new SqlCommand(sql, cn) { CommandTimeout = 120 };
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
        await using var cmd = new SqlCommand(sql, cn) { CommandTimeout = 120 };
        foreach (var (nom, valeur) in p) cmd.Parameters.AddWithValue(nom, valeur ?? DBNull.Value);
        await cmd.ExecuteNonQueryAsync();
    }

    private static async Task<Dictionary<string, object?>> AdresseAsync(SqlConnection v2, object? id) =>
        (await LireAsync(v2, "SELECT * FROM dbo.ADRESSE_BASE WHERE ADRBS_ID_ADRBS = @i", ("@i", id))).Single();

    private static readonly Dictionary<string, string> TypesVoie = [];
    private static string Voie(Dictionary<string, object?> a) =>
        string.Join(" ", new[] { T(a, "ADRBS_NUM_VOIE"), TypesVoie.GetValueOrDefault(T(a, "ADRBS_TYPE_VOIE"), T(a, "ADRBS_TYPE_VOIE")), T(a, "ADRBS_NOM_VOIE") }.Where(p => p.Length > 0));

    private static string T(Dictionary<string, object?> r, string colonne) => r.GetValueOrDefault(colonne) is { } v ? Convert.ToString(v, CultureInfo.InvariantCulture)!.Trim() : "";
    private static bool Vrai(object? v) => v is true || (v is not (null or bool) && Convert.ToString(v, CultureInfo.InvariantCulture)!.Trim() == "1");
    /// <summary>Le jour ou RIG v2 a valide la formalite rejouee : une date saisie egale a ce jour se resaisit egale au jour du rejeu.</summary>
    private static DateTime _jourSource;
    private static string Jour(object? v) => v is DateTime d ? Rejouee(d).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) : "";
    private static DateTime Rejouee(DateTime d) => d.Date == _jourSource ? DateTime.Today : d;
    private static string JourFr(object? v) => v is DateTime d ? Rejouee(d).ToString("dd/MM/yyyy", CultureInfo.InvariantCulture) : "";
}
