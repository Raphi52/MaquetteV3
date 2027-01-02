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
/// REJOUER LES VRAIES DEMANDES DU GUICHET DE RIG v2 DANS LA V3 (lot 7 du plan-9ec7f16d, 23/12/2026) : l'avoir (AVOIR), la lettre recommandee d'un dossier (LRAR). Comme rejouer-formalite, dans un jeu a soi
/// (demandes-a-soi --affaires) : ce que la demande a laisse est mis de cote, son geste est joue par la route du serveur, et chaque ligne ecrite est comparee a
/// celle de RIG v2, colonne par colonne. Ici le client facture est le vrai : sa designation et son adresse se comparent aussi.
/// LA NOTE compte les lignes identiques sur les lignes comparees (une ligne absente ou en trop est fausse) ; chaque ecart est ecrit, aucun n'est excuse ici.
/// </summary>
internal static partial class RejouerFormalite
{
    /// <summary>Ce que les services de RIG v2 posent apres le geste (edition, comptabilite, transmission), l'agent et son poste, et la cle d'un document.</summary>
    private static readonly string[] ApresLeGuichet =
    [
        "UTLST", "NOM_UTILISATEUR", "GED", "VIDI", "ARCHIV", "COMPTABILISATION", "DATE_EDT", "DATE_TRANSMISSION", "ETAT_TRS", "ETAT_EDT", "LGEDT_TRAITEE", "LGEDT_EN_COURS", "SESSIONID", "PLIEUSE",
        // Un depot du coffre-fort : l'envoi a Experian, la numerisation, l'emission des editions, et les identifiants tires au hasard.
        "EXPERIAN", "CFECAJV_DATE_TRAITEMENT", "CFECAJV_DEMAT_ETAT", "NUMERO_SOURCE", "VALEUR_SEQUENCEUR", "VALEUR_ID_SOURCE", "NUM_DOCUMENT_", "PHASE_TRAITEMENT", "ETAT_EMISSION", "PRE_GENERATION", "PRE_EMISSION", "INTERLOCUTEUR",
        // L'imprimante et l'apercu choisis par l'agent ; le mode d'envoi et le groupe, calcules par le service (la V3 laisse le mode vide : EcrivainEditionsAttente.cs).
        "DMNED_IMPRIMANTE", "AFF_AVANT_IMPRESSION", "MODE_ENVOI", "DMNED_NUM_GROUPE",
        "DESTINATION_PHYSIQUE", "NUM_DIAGNOSTIQUE", "INFO_DIAGNOSTIQUE", "TENTATIVE", "NIVEAU_RELANCE", "SIGN_", "ARTUT_DATE_TVA", "DATE_DEMANDE_TPG",
        // Pose quand le lot du destinataire part (LrarEnvoi.cs ; dans RIG v2 le service d'edition), jamais par le geste.
        "LOT_TRANSMIS",
    ];

    /// <summary>Les dates que le geste pose sur un document recu au coffre-fort.</summary>
    private static readonly string[] PoseesParLeGeste = ["DMND_DATE_VALIDATION", "DMND_DATE_MODIFICATION", "CFECAJ_DATE_TRAITEMENT_RIG", "CFECAJV_DATE_CREATION", "FACTU_DATE_CREATION", "ARTUT_DATE_CREATION", "DMNED_DATE_CREATION"];

    private static readonly Table[] TablesAvoir =
    [
        Meme("DEMANDE", "DMND_ID_DMND = @d", "DMND_ID_DMND"),
        Meme("FACTURE", "FACTU_NUM_DEMANDE = @n", "FACTU_NUMERO_FACTURE"),
        Meme("ARTICLE_UTILISE", "ARTUT_NUM_DEMANDE = @n", "ARTUT_CODE_ARTICLE, ARTUT_QUANTITE, ARTUT_PRIX_UHT, ARTUT_MONTANT_TTC, ARTUT_ID_ARTUT"),
        Meme("LIGNE_EDITION", "LGEDT_ID_DMND = @d", "LGEDT_NUM_ORDRE, LGEDT_CODE_MODELE_DOC"),
        Meme("EXPRIMER", "X_EXPRM_ID_DMND = @d", "X_EXPRM_ID_CLIEN"),
        // Les liens de la demande : l'arrivee est-elle celle de la facture annulee, la categorie est-elle la meme ?
        Meme("LIENS", "", "CATEGORIE") with { V2 = Liens("dbo"), V3 = Liens("v2") },
        Meme("INFO_DESTINATAIRE", "INFDS_ID_INFDS IN (SELECT LGEDT_ID_INFDS FROM {LIGNE_EDITION} WHERE LGEDT_ID_DMND = @d)", "INFDS_ID_INFDS"),
    ];

    private static readonly Table[] TablesLettre =
    [
        Meme("DEMANDE", "DMND_ID_DMND = @d", "DMND_ID_DMND"),
        Meme("ARRIVEE", "ARRV_ID_ARRV = (SELECT DMND_ID_ARRV FROM {DEMANDE} WHERE DMND_ID_DMND = @d)", "ARRV_ID_ARRV"),
        Meme("LETTRE_RECOMMANDEE", "LTREC_NUM_RECOMMANDE = (SELECT DMND_LES_NUMEROS FROM {DEMANDE} WHERE DMND_ID_DMND = @d)", "LTREC_ID_LTREC"),
        Meme("LIGNE_EDITION", "LGEDT_ID_DMND = @d", "LGEDT_NUM_ORDRE, LGEDT_CODE_MODELE_DOC"),
        Meme("INFO_DESTINATAIRE", "INFDS_ID_INFDS IN (SELECT LGEDT_ID_INFDS FROM {LIGNE_EDITION} WHERE LGEDT_ID_DMND = @d)", "INFDS_ID_INFDS"),
    ];

    private static readonly Table[] TablesParaphe =
    [
        Meme("DEMANDE", "DMND_ID_DMND = @d", "DMND_ID_DMND"),
        Meme("ARRIVEE", "ARRV_ID_ARRV = (SELECT DMND_ID_ARRV FROM {DEMANDE} WHERE DMND_ID_DMND = @d)", "ARRV_ID_ARRV"),
        Meme("LISTE_PARAPHES", "LSTPR_ID_LSTPR IN (SELECT PRPH_ID_LSTPR FROM {PARAPHE} WHERE PRPH_ID_DMND = @d)", "LSTPR_ID_LSTPR"),
        Meme("PARAPHE", "PRPH_ID_DMND = @d", "PRPH_ID_PRPH"),
        // L'adresse de l'entreprise en entier, pas seulement sa commune.
        Meme("ADRESSE", "", "VOIE") with
        {
            V2 = "DISTINCT CONCAT(a.ADRBS_NUM_VOIE, ' ', a.ADRBS_TYPE_VOIE, ' ', a.ADRBS_NOM_VOIE) AS VOIE, a.ADRBS_SUITE_ADRESSE AS SUITE, a.ADRBS_CODE_POSTAL AS CP, a.ADRBS_LOCALITE_POSTALE AS VILLE FROM dbo.PARAPHE AS p JOIN dbo.ADRESSE_BASE AS a ON a.ADRBS_ID_ADRBS = p.PRPH_ID_ADRBS WHERE p.PRPH_ID_DMND = @d",
            V3 = "DISTINCT CONCAT(a.NumeroVoie, ' ', a.TypeVoie, ' ', a.NomVoie) AS VOIE, a.SuiteAdresse AS SUITE, a.CodePostal AS CP, a.Localite AS VILLE FROM v2.PARAPHE AS p JOIN rcs.Adresse AS a ON a.Id = p.PRPH_ID_ADRBS WHERE p.PRPH_ID_DMND = @d",
        },
        Meme("EXPRIMER", "X_EXPRM_ID_DMND = @d", "X_EXPRM_ID_CLIEN"),
        Meme("FACTURE", "FACTU_NUM_DEMANDE = @n", "FACTU_NUMERO_FACTURE"),
        Meme("ARTICLE_UTILISE", "ARTUT_NUM_DEMANDE = @n", "CASE WHEN ARTUT_CODE_ARTICLE LIKE '__-%' THEN SUBSTRING(ARTUT_CODE_ARTICLE, 4, 20) ELSE ARTUT_CODE_ARTICLE END, ARTUT_ID_ARTUT"),
        Meme("LIGNE_EDITION", "LGEDT_ID_DMND = @d", "LGEDT_CODE_MODELE_DOC"),
        Meme("INFO_DESTINATAIRE", "INFDS_ID_INFDS IN (SELECT LGEDT_ID_INFDS FROM {LIGNE_EDITION} WHERE LGEDT_ID_DMND = @d)", "INFDS_ID_CLIEN, INFDS_ID_INFDS"),
    ];

    /// <summary>Le depot d'un document du coffre-fort (DOSSIER_DEMANDE « 2D ») : son evenement et ce qui part a la numerisation.</summary>
    private const string SonDepot = "(SELECT TRY_CONVERT(int, DSSDM_VALEUR_SEQUENCEUR) FROM {DOSSIER_DEMANDE} WHERE DSSDM_ID_DMND = @d AND DSSDM_CODE_SEQUENCEUR = '2D')";

    private static readonly Table[] TablesCoffre =
    [
        Meme("DEMANDE", "DMND_ID_DMND = @d", "DMND_ID_DMND"),
        Meme("DOSSIER_DEMANDE", "DSSDM_ID_DMND = @d", "DSSDM_CODE_SEQUENCEUR"),
        Meme("DEMAT_CFEC_AJMJ", "CFECAJ_ID_DMND = @d", "CFECAJ_ID_CFECAJ"),
        Meme("DEPOT_PC", "DPTPC_ID_DPTPC = " + SonDepot, "DPTPC_ID_DPTPC"),
        Meme("EVENEMENT_PROCEDURE", "EVNPR_ID_EVNPR = (SELECT DPTPC_ID_EVNPR FROM {DEPOT_PC} WHERE DPTPC_ID_DPTPC = " + SonDepot + ")", "EVNPR_ID_EVNPR"),
        Meme("DEMAT_CFEC_AJMJ_VIDIGED", "CFECAJV_ID_DPTPC = " + SonDepot, "CFECAJV_ID_CFECAJV"),
        Meme("FACTURE", "FACTU_NUM_DEMANDE = @n", "FACTU_NUMERO_FACTURE"),
        Meme("ARTICLE_UTILISE", "ARTUT_NUM_DEMANDE = @n", "CASE WHEN ARTUT_CODE_ARTICLE LIKE '__-%' THEN SUBSTRING(ARTUT_CODE_ARTICLE, 4, 20) ELSE ARTUT_CODE_ARTICLE END, ARTUT_ID_ARTUT"),
        Meme("DEMANDE_EDITION", "DMNED_ID_DMND = @d", "DMNED_CODE_MAQUETTE, DMNED_DESIGNATION_DESTINATAIRE"),
    ];

    /// <summary>Les demandes du guichet que cet outil rejoue : les droits que leur ecran V3 exige, les tables comparees.</summary>
    private static readonly Dictionary<string, (string[] Droits, Table[] Tables)> Guichets = new()
    {
        ["AVOIR"] = (["GCOM", "EXPAVOIR"], TablesAvoir), ["LRAR"] = (["LRAR"], TablesLettre), ["PARAPH"] = (["PARAPH"], TablesParaphe), ["DCOFFRE"] = (["DCOFFRE"], TablesCoffre),
        ["NOTIF"] = (["NOTIF"], TablesNotification), ["SSAC2A"] = (["SSAC2A"], TablesSansActivite),
    };

    private static string Liens(string s) => $"d.DMND_ID_CTGR AS CATEGORIE, CASE WHEN d.DMND_ID_ARRV = o.DMND_ID_ARRV THEN 1 ELSE 0 END AS MEME_ARRIVEE FROM {(s == "v2" ? "{DEMANDE}" : s + ".DEMANDE")} AS d " +
        $"JOIN {(s == "v2" ? "{FACTURE}" : s + ".FACTURE")} AS f ON EXISTS (SELECT 1 FROM {(s == "v2" ? "{ARTICLE_UTILISE}" : s + ".ARTICLE_UTILISE")} AS a WHERE a.ARTUT_NUM_DEMANDE = d.DMND_NUM_DEMANDE AND a.ARTUT_COMMENTAIRE = 'Avoir de la facture N° ' + f.FACTU_NUMERO_FACTURE) JOIN {(s == "v2" ? "{DEMANDE}" : s + ".DEMANDE")} AS o ON o.DMND_NUM_DEMANDE = f.FACTU_NUM_DEMANDE WHERE d.DMND_ID_DMND = @d";

    /// <summary>Rend 0 sans ecart, 4 avec, 1 si la V3 refuse, 2 pour une demande ou un jeu inutilisable.</summary>
    internal static async Task<int> GuichetAsync(IReadOnlyCollection<int> demandes, string adresse, string fichier, TextWriter sortie, string? source)
    {
        if (!File.Exists(fichier) || Path.GetFullPath(fichier).Equals(Path.GetFullPath(PreparationDonneesDev.FichierParDefaut), StringComparison.OrdinalIgnoreCase))
        {
            sortie.WriteLine("Refuse : --fichier doit nommer un jeu de dev A SOI (demandes-a-soi), pas celui de tous.");
            return 2;
        }
        var jeu = JsonDocument.Parse(await File.ReadAllTextAsync(fichier)).RootElement;
        string J(string nom) => jeu.GetProperty(nom).GetString()!;
        var chaine = new SqlConnectionStringBuilder(BaseJetable.ServeurDesBancs());
        if (!BaseJetable.EstServeurLocal(chaine.ConnectionString) || chaine.DataSource != J("serveur"))
        {
            sortie.WriteLine($"Refuse : le jeu est sur {J("serveur")}, RIGV3_SQL vise {chaine.DataSource} (un SQL Server de ce poste).");
            return 2;
        }
        // La base V2 comparee est la copie du jeu a soi : les demandes y sont entieres. LETTRE_RECOMMANDEE n'y est pas (sans cle primaire) : --source RIG_DEV, lue seulement.
        await using var v2 = new SqlConnection(source ?? new SqlConnectionStringBuilder(chaine.ConnectionString) { InitialCatalog = J("copie") }.ConnectionString);
        await v2.OpenAsync();
        await using var v3 = new SqlConnection(new SqlConnectionStringBuilder(chaine.ConnectionString) { InitialCatalog = J("baseV3") }.ConnectionString);
        await v3.OpenAsync();
        using var http = new HttpClient { BaseAddress = new Uri(adresse), Timeout = TimeSpan.FromMinutes(3) };
        // L'agent du rejeu : un agent du greffe qui a les droits de l'ecran, et combien de ceux qui ont fait ces demandes dans RIG v2 les auraient.
        var comptes = new Dictionary<string, List<string>>();
        foreach (var code in (await LireAsync(v2, $"SELECT DISTINCT DMND_CODE_PROSS AS c FROM dbo.DEMANDE WHERE DMND_ID_DMND IN ({string.Join(", ", demandes)})")).Select(x => T(x, "c")).Where(Guichets.ContainsKey))
        {
            var droits = Guichets[code].Droits;
            var agents = await LireAsync(v3, $"""
                SELECT c.CompteWindows AS n, STRING_AGG(d.Fonction, ' ') AS f FROM soc.Compte AS c JOIN (SELECT DISTINCT IdCompte, Fonction FROM soc.Droit WHERE Fonction IN ('{string.Join("', '", droits)}')) AS d ON d.IdCompte = c.Id
                WHERE c.Desactive = 0 AND c.IdService IS NOT NULL GROUP BY c.CompteWindows
                """);
            var complets = agents.Where(x => T(x, "f").Split(' ').Length == droits.Length).Select(x => T(x, "n")).ToList();
            var auteurs = (await LireAsync(v2, $"SELECT DISTINCT SUBSTRING(DMND_NOM_UTILISATEUR, CHARINDEX('/', DMND_NOM_UTILISATEUR) + 1, 100) AS n FROM dbo.DEMANDE WHERE DMND_CODE_PROSS = '{code}' AND DMND_ID_DMND IN ({string.Join(", ", demandes)})")).Select(x => T(x, "n")).ToList();
            var sans = auteurs.Where(x => !complets.Contains(x, StringComparer.OrdinalIgnoreCase)).ToList();
            sortie.WriteLine($"{code} : {complets.Count} comptes de la V3 ont {string.Join(" et ", droits)} ; les auteurs de ces demandes : {auteurs.Count - sans.Count} sur {auteurs.Count}{(sans.Count == 0 ? "" : $" (sans : {string.Join(", ", sans)})")}");
            if (complets.Count == 0) { sortie.WriteLine($"Refuse : aucun compte du jeu n'a {string.Join(" et ", droits)}."); return 2; }
            comptes[code] = complets;
        }

        var (pire, identiques, comparees, sansEcart, refusees) = (0, 0, 0, 0, 0);
        foreach (var id in demandes)
        {
            var d = (await LireAsync(v2, "SELECT * FROM dbo.DEMANDE WHERE DMND_ID_DMND = @d", ("@d", id))).SingleOrDefault();
            if (d is null || !comptes.TryGetValue(T(d, "DMND_CODE_PROSS"), out var complets)) { sortie.WriteLine($"{id} : absente du jeu, ou pas une demande du guichet que cet outil rejoue"); pire = Math.Max(pire, 2); continue; }
            var code = T(d, "DMND_CODE_PROSS");
            // Son auteur s'il a les droits dans la V3 : ce qu'il signe (l'auteur d'un paraphe) se compare aussi.
            var auteur = T(d, "DMND_NOM_UTILISATEUR").Split('/')[^1];
            var compte = complets.FirstOrDefault(c => c.Equals(auteur, StringComparison.OrdinalIgnoreCase)) ?? complets[0];
            http.DefaultRequestHeaders.Remove("X-RigV3-Compte");
            http.DefaultRequestHeaders.Add("X-RigV3-Compte", compte);
            var numero = code switch
            {
                "LRAR" => await JouerLettreAsync(v2, v3, http, J("greffe"), d, sortie),
                "PARAPH" => await JouerParapheAsync(v2, v3, http, J("greffe"), d, sortie),
                "NOTIF" => await JouerNotificationAsync(v2, v3, http, J("greffe"), d, sortie),
                "SSAC2A" => await JouerSansActiviteAsync(v2, v3, http, J("greffe"), d, sortie),
                "DCOFFRE" => await JouerCoffreAsync(v2, v3, http, J("greffe"), d, sortie),
                _ => await JouerAvoirAsync(v2, v3, http, J("greffe"), d, sortie),
            };
            if (numero is null) { refusees++; pire = Math.Max(pire, 1); continue; }
            var ecrite = (await LireAsync(v3, "SELECT * FROM {DEMANDE} WHERE DMND_NUM_DEMANDE = @n", ("@n", numero))).Single();
            var (bonnes, total) = await ComparerGuichetAsync(v2, v3, d, ecrite, Guichets[code].Tables, sortie);
            sortie.WriteLine($"  {T(d, "DMND_CODE_PROSS")} {id} : {bonnes} ligne(s) identique(s) sur {total}");
            (identiques, comparees) = (identiques + bonnes, comparees + total);
            if (bonnes == total) sansEcart++; else pire = Math.Max(pire, 4);
        }
        sortie.WriteLine(FormattableString.Invariant($"NOTE : {sansEcart} demande(s) sans ecart sur {demandes.Count}, {refusees} refusee(s) ; {identiques} ligne(s) identique(s) sur {comparees} ({(comparees == 0 ? 0 : 100m * identiques / comparees):0.0} %)"));
        return pire;
    }

    /// <summary>L'avoir de cette demande : l'ancien mis de cote (son nom le rattachait a la facture), « Faire un avoir total » ou « partiel » selon ce que RIG v2 a annule.</summary>
    private static async Task<string?> JouerAvoirAsync(SqlConnection v2, SqlConnection v3, HttpClient http, string greffe, Dictionary<string, object?> d, TextWriter sortie)
    {
        // Le nom de la demande a pu etre corrige par l'agent ensuite : ses articles, eux, nomment toujours la facture annulee.
        var (id, nom) = (Convert.ToInt32(d["DMND_ID_DMND"], CultureInfo.InvariantCulture), T((await LireAsync(v2, "SELECT TOP (1) ARTUT_COMMENTAIRE AS c FROM dbo.ARTICLE_UTILISE WHERE ARTUT_NUM_DEMANDE = @n AND ARTUT_COMMENTAIRE LIKE 'Avoir de la facture N° %'", ("@n", d["DMND_NUM_DEMANDE"]))).FirstOrDefault() ?? d, "c"));
        if (nom.Length == 0) nom = T(d, "DMND_NOM");
        if (AvoirDe().Match(nom) is not { Success: true } m) { sortie.WriteLine($"AVOIR {id} : « {nom} » ne nomme pas de facture"); return null; }
        var facture = m.Groups[1].Value;
        await ExecuterSqlAsync(v3, "UPDATE rcs.Demande SET Nom = CONCAT('Rejoue : ', Nom) WHERE Nom = @nom AND Id >= @d", ("@nom", nom), ("@d", id));
        // RIG v2 refuse un client en sommeil (FrmGestionGene.frm:3186-3197) : il etait donc actif ce jour-la ; mis en sommeil depuis (une procedure close), il l'est de nouveau ici.
        var reveil = await LireAsync(v3, "UPDATE fac.Client SET Statut = 'A' OUTPUT deleted.Abrege WHERE Statut <> 'A' AND Id = (SELECT IdClient FROM fac.Facture WHERE NumeroFacture = @f)", ("@f", facture));
        Task<List<Dictionary<string, object?>>> Articles(string filtre, object valeur) => LireAsync(v2, $"SELECT ARTUT_CODE_ARTICLE AS c, SUM(ABS(ARTUT_QUANTITE)) AS q FROM dbo.ARTICLE_UTILISE WHERE {filtre} = @v GROUP BY ARTUT_CODE_ARTICLE ORDER BY 1", ("@v", valeur));
        var (origine, annules) = (await Articles("ARTUT_NUMERO_FACTURE", facture), await Articles("ARTUT_NUM_DEMANDE", T(d, "DMND_NUM_DEMANDE")));
        string Texte(List<Dictionary<string, object?>> a) => string.Join("\n", a.Select(x => $"{T(x, "c")} x {T(x, "q")}"));
        var partiel = Texte(origine) != Texte(annules);
        var geste = new GesteEcran(TypeGeste.Agir, ["FACT" + facture], partiel ? new Dictionary<string, string> { ["Articles"] = Texte(annules) } : [])
            { Nom = partiel ? "Faire un avoir partiel" : "Faire un avoir total" };
        var reponse = await http.PostAsJsonAsync(RoutesEcransGeneres.GestesPour(greffe, "PROC_GCOM"), geste, new JsonSerializerOptions(JsonSerializerDefaults.Web));
        var texte = await reponse.Content.ReadAsStringAsync();
        var f = (await LireAsync(v2, "SELECT * FROM dbo.FACTURE WHERE FACTU_NUMERO_FACTURE = @n", ("@n", facture))).Single();
        sortie.WriteLine($"AVOIR {id} du {d["DMND_DATE_CREATION"]:dd/MM/yyyy HH:mm} par {T(d, "DMND_NOM_UTILISATEUR")}, facture {facture} du {f["FACTU_DATE_CREATION"]:dd/MM/yyyy} ({(partiel ? "partiel" : "total")}) : {(int)reponse.StatusCode}");
        // L'autre ecran de RIG v2 (Gestion commerciale, MenuFacture.cs) : lui seul n'ecrit pas EXPRIMER.
        if ((await LireAsync(v2, "SELECT 1 AS n FROM dbo.EXPRIMER WHERE X_EXPRM_ID_DMND = @d", ("@d", id))).Count == 0) sortie.WriteLine("  fait dans RIG v2 par la Gestion commerciale, pas par Expresso");
        sortie.WriteLine($"  origine : references « {T(f, "FACTU_REFERENCES_CLIENT")} », commentaire « {T(f, "FACTU_COMMENTAIRE")} », attention « {T(f, "FACTU_ALATTENTION")} », {T(f, "FACTU_LIGNE_ADRESSE_FACTURATION")} {T(f, "FACTU_CODE_POSTAL_FACTURATION")}, domaine « {T(f, "FACTU_DOMAINE_FACTURE")} »{(reveil.Count > 0 ? $" ; client {T(reveil[0], "Abrege")} en sommeil depuis, reactive dans ce jeu" : "")}");
        var ecrite = await LireAsync(v3, "SELECT DMND_NUM_DEMANDE AS n FROM {DEMANDE} WHERE DMND_NOM = @nom AND DMND_ID_DMND > @d AND DMND_DATE_CREATION >= DATEADD(minute, -5, GETDATE()) ORDER BY DMND_ID_DMND DESC", ("@nom", nom), ("@d", id));
        if (reponse.IsSuccessStatusCode && ecrite.Count > 0)
        {
            // Un commentaire que l'agent a tape sur l'avoir : le meme geste, « Modifier le commentaire ».
            var commentaire = T((await LireAsync(v2, "SELECT FACTU_COMMENTAIRE AS c FROM dbo.FACTURE WHERE FACTU_NUM_DEMANDE = @n", ("@n", d["DMND_NUM_DEMANDE"]))).Single(), "c");
            if (commentaire.Length > 0)
            {
                var neuve = T((await LireAsync(v3, "SELECT NumeroFacture AS n FROM fac.Facture WHERE NumeroDemande = @n", ("@n", ecrite[0]["n"]))).Single(), "n");
                var note = await http.PostAsJsonAsync(RoutesEcransGeneres.GestesPour(greffe, "PROC_GCOM"), new GesteEcran(TypeGeste.Agir, ["AVOI" + neuve], new Dictionary<string, string> { ["Nouveau commentaire"] = commentaire }) { Nom = "Modifier le commentaire" }, new JsonSerializerOptions(JsonSerializerDefaults.Web));
                sortie.WriteLine($"  commentaire de l'agent « {commentaire} » : {(int)note.StatusCode}{(note.IsSuccessStatusCode ? "" : " " + await note.Content.ReadAsStringAsync())}");
            }
            return T(ecrite[0], "n");
        }
        sortie.WriteLine("  REFUSE par la V3 : " + Regex.Unescape(texte));
        return null;
    }

    /// <summary>La lettre recommandee de cette demande : le destinataire et les references que l'agent a laisses, saisis sur le meme dossier.</summary>
    private static async Task<string?> JouerLettreAsync(SqlConnection v2, SqlConnection v3, HttpClient http, string greffe, Dictionary<string, object?> d, TextWriter sortie)
    {
        var id = Convert.ToInt32(d["DMND_ID_DMND"], CultureInfo.InvariantCulture);
        var l = (await LireAsync(v2, "SELECT * FROM dbo.LETTRE_RECOMMANDEE WHERE LTREC_NUM_RECOMMANDE = @n", ("@n", d["DMND_LES_NUMEROS"]))).SingleOrDefault();
        if (l is null) { sortie.WriteLine($"LRAR {id} : la source n'a pas sa LETTRE_RECOMMANDEE (--source RIG_DEV)"); return null; }
        var modeles = (await LireAsync(v2, "SELECT LGEDT_CODE_MODELE_DOC AS m FROM dbo.LIGNE_EDITION WHERE LGEDT_ID_DMND = @d", ("@d", id))).Select(x => T(x, "m")).ToList();
        var a = await AdresseAsync(v2, l["LTREC_ID_ADRBS"]);
        var adresse = new RigV3.Contrats.Socle.AdresseLettre(T(a, "ADRBS_NUM_VOIE"), T(a, "ADRBS_TYPE_VOIE").ToUpperInvariant(), T(a, "ADRBS_NOM_VOIE"), T(a, "ADRBS_SUITE_ADRESSE"), T(a, "ADRBS_CODE_POSTAL"), T(a, "ADRBS_LOCALITE_POSTALE"));
        var json = new JsonSerializerOptions(JsonSerializerDefaults.Web);
        var lu = await http.GetAsync(RigV3.Contrats.Socle.RoutesRecommandes.DossierPour(greffe, T(d, "DMND_NUM_INDICATIF")));
        if (!lu.IsSuccessStatusCode) { sortie.WriteLine($"LRAR {id} : dossier {T(d, "DMND_NUM_INDICATIF")} : {(int)lu.StatusCode} {await lu.Content.ReadAsStringAsync()}"); return null; }
        var p = (await lu.Content.ReadFromJsonAsync<RigV3.Contrats.Socle.DossierDeLettre>(json))!;
        var propose = p.Denomination == T(l, "LTREC_DENOMINATION") && p.Nom == T(l, "LTREC_NOM") && p.Prenom == T(l, "LTREC_PRENOM") && p.Civilite == T(l, "LTREC_CIVILITE") && p.Adresse == adresse;
        var saisie = new RigV3.Contrats.Socle.SaisieLettreDossier(T(d, "DMND_NUM_INDICATIF"), Vrai(l["LTREC_AVEC_ACCUSE_RECEPTION"]) ? "LRAR" : "LR", T(l, "LTREC_CIVILITE"), T(l, "LTREC_NOM"), T(l, "LTREC_PRENOM"),
            T(l, "LTREC_DENOMINATION"), T(l, "LTREC_COMPLEMENT_NOM"), adresse, T(l, "LTREC_REFERENCES_1"), T(l, "LTREC_REFERENCES_2"), T(l, "LTREC_REFERENCES_3"),
            modeles.Contains("ECOURRIER_3_IMP") ? "IMPOTS" : modeles.Contains("ECOURRIER_2_IMP") ? "NPAI" : "");
        var reponse = await http.PostAsJsonAsync(RigV3.Contrats.Socle.RoutesRecommandes.Pour(RigV3.Contrats.Socle.RoutesRecommandes.Dossier, greffe), saisie, json);
        var texte = Regex.Unescape(await reponse.Content.ReadAsStringAsync());
        sortie.WriteLine($"LRAR {id} du {d["DMND_DATE_CREATION"]:dd/MM/yyyy HH:mm}, dossier {T(d, "DMND_NUM_INDICATIF")} : {(int)reponse.StatusCode} ; destinataire propose {(propose ? "= celui de RIG v2" : $"AUTRE que celui de RIG v2 : « {p.Civilite} {p.Nom} {p.Prenom} {p.Denomination} », {p.Adresse} (RIG v2 : {adresse})")}");
        if (reponse.IsSuccessStatusCode && Regex.Match(texte, @"\(demande (\S+)\)") is { Success: true } m) return m.Groups[1].Value;
        sortie.WriteLine("  REFUSE par la V3 : " + texte);
        return null;
    }

    /// <summary>Le paraphe des livres de cette demande : la meme entreprise (par son dossier quand son siege est a l'adresse du paraphe, sinon saisie), les memes livres, le meme client.</summary>
    private static async Task<string?> JouerParapheAsync(SqlConnection v2, SqlConnection v3, HttpClient http, string greffe, Dictionary<string, object?> d, TextWriter sortie)
    {
        var id = Convert.ToInt32(d["DMND_ID_DMND"], CultureInfo.InvariantCulture);
        var livres = await LireAsync(v2, "SELECT * FROM dbo.PARAPHE WHERE PRPH_ID_DMND = @d ORDER BY PRPH_ID_PRPH", ("@d", id));
        if (livres.Count == 0) { sortie.WriteLine($"PARAPH {id} : aucun livre"); return null; }
        var designation = T(livres[0], "PRPH_DESIGNATION");
        var s = new Dictionary<string, string> { ["Entreprise › Désignation"] = designation };
        var dossier = (await LireAsync(v3, "SELECT TOP (1) s.NumeroGestion AS n FROM rcs.Etablissement AS e JOIN rcs.Dossier AS s ON s.Id = e.IdDossier WHERE e.IdAdresse = @a AND e.TypeAdresse = 'SPM' AND s.DateRadiation IS NULL", ("@a", livres[0]["PRPH_ID_ADRBS"]))).FirstOrDefault();
        if (dossier is not null) s["Entreprise › Dossier RCS"] = T(dossier, "n");
        else
        {
            var a = await AdresseAsync(v2, livres[0]["PRPH_ID_ADRBS"]);
            foreach (var (champ, colonne) in new[] { ("N° de voie", "ADRBS_NUM_VOIE"), ("Type de voie", "ADRBS_TYPE_VOIE"), ("Voie", "ADRBS_NOM_VOIE"), ("Complément d'adresse", "ADRBS_SUITE_ADRESSE"), ("Code postal", "ADRBS_CODE_POSTAL"), ("Commune", "ADRBS_LOCALITE_POSTALE") })
                s["Entreprise › " + champ] = T(a, colonne);
        }
        s["Livres › Livres à parapher"] = JsonSerializer.Serialize(livres.Select(l => new Dictionary<string, string>
            { ["Livre"] = T(l, "PRPH_LIBELLE"), ["Pages"] = T(l, "PRPH_NOMBRES_PAGES"), ["Premier numéro"] = T(l, "PRPH_NUMRO_PREMIERE"), ["Dernier numéro"] = T(l, "PRPH_NUMERO_DERNIERE") }));
        async Task<string> Client(object? c)
        {
            // Mis en sommeil depuis, il etait actif ce jour-la.
            await ExecuterSqlAsync(v3, "UPDATE fac.Client SET Statut = 'A' WHERE Id = @c AND Statut <> 'A'", ("@c", c));
            return T((await LireAsync(v3, "SELECT Abrege AS a FROM fac.ClientNomme WHERE Id = @c", ("@c", c))).FirstOrDefault() ?? d, "a");
        }
        // Le client de la demande (EXPRIMER) : celui de la facture a pu etre change ensuite par la Gestion commerciale.
        var choisi = (await LireAsync(v2, "SELECT X_EXPRM_ID_CLIEN AS c FROM dbo.EXPRIMER WHERE X_EXPRM_ID_DMND = @d", ("@d", id))).Single()["c"];
        s["Facturation › Client à facturer"] = await Client(choisi);
        var autre = (await LireAsync(v2, "SELECT TOP (1) i.INFDS_ID_CLIEN AS c FROM dbo.LIGNE_EDITION AS l JOIN dbo.INFO_DESTINATAIRE AS i ON i.INFDS_ID_INFDS = l.LGEDT_ID_INFDS WHERE l.LGEDT_ID_DMND = @d AND l.LGEDT_CODE_MODELE_DOC = 'EFORMA1_4_IMP' AND i.INFDS_ID_CLIEN <> @c", ("@d", id), ("@c", choisi))).FirstOrDefault();
        if (autre is not null) s["Facturation › Client d'expédition"] = await Client(autre["c"]);
        // Les articles que l'agent a ajoutes (affranchissement) : « Vérifier » propose, il complete.
        var ajoutes = (await LireAsync(v2, "SELECT ARTUT_CODE_ARTICLE AS c, ARTUT_QUANTITE AS q FROM dbo.ARTICLE_UTILISE WHERE ARTUT_NUM_DEMANDE = @n AND ARTUT_CODE_ARTICLE LIKE '80%' ORDER BY ARTUT_ID_ARTUT", ("@n", d["DMND_NUM_DEMANDE"]))).ToList();
        var json = new JsonSerializerOptions(JsonSerializerDefaults.Web);
        async Task<(int Code, string Texte)> Poster(TypeGeste type, bool verifier = false)
        {
            var r = await http.PostAsJsonAsync(RoutesEcransGeneres.GestesPour(greffe, "PROC_PARAPH"), new GesteEcran(type, [], s) { Verifier = verifier }, json);
            return ((int)r.StatusCode, await r.Content.ReadAsStringAsync());
        }
        if (ajoutes.Count > 0)
        {
            var verifie = JsonSerializer.Deserialize<ResultatGeste>((await Poster(TypeGeste.Creer, verifier: true)).Texte, json)!;
            s["Facturation › Articles"] = string.Join("\n", new[] { verifie.Propositions.GetValueOrDefault("Facturation › Articles", "") }.Concat(ajoutes.Select(x => $"{T(x, "c")} x {T(x, "q")}")));
        }
        var (code, brut) = await Poster(TypeGeste.Creer);
        var texte = Regex.Unescape(brut);
        sortie.WriteLine($"PARAPH {id} du {d["DMND_DATE_CREATION"]:dd/MM/yyyy HH:mm}, {livres.Count} livre(s), {(dossier is null ? "adresse saisie" : "dossier " + T(dossier, "n"))}{(ajoutes.Count > 0 ? ", articles ajoutes " + string.Join(", ", ajoutes.Select(x => T(x, "c"))) : "")}{(autre is null ? "" : ", client d'expedition")} : {code}");
        if (code < 300 && Regex.Match(texte, @", demande (D\d+) validée") is { Success: true } m) return m.Groups[1].Value;
        sortie.WriteLine("  REFUSE par la V3 : " + texte);
        return null;
    }

    /// <summary>Le document recu de cette demande, rejoue sur une copie qualifiee (« X2606100641 ») : la meme procedure, le meme evenement, le meme deposant.</summary>
    private static async Task<string?> JouerCoffreAsync(SqlConnection v2, SqlConnection v3, HttpClient http, string greffe, Dictionary<string, object?> d, TextWriter sortie)
    {
        var id = Convert.ToInt32(d["DMND_ID_DMND"], CultureInfo.InvariantCulture);
        var e = (await LireAsync(v2, "SELECT e.*, p.DPTPC_DATE FROM dbo.DOSSIER_DEMANDE AS s JOIN dbo.DEPOT_PC AS p ON p.DPTPC_ID_DPTPC = TRY_CONVERT(int, s.DSSDM_VALEUR_SEQUENCEUR) JOIN dbo.EVENEMENT_PROCEDURE AS e ON e.EVNPR_ID_EVNPR = p.DPTPC_ID_EVNPR WHERE s.DSSDM_ID_DMND = @d AND s.DSSDM_CODE_SEQUENCEUR = '2D'", ("@d", id))).SingleOrDefault();
        if (e is null) { sortie.WriteLine($"DCOFFRE {id} : le jeu n'a pas son depot et son evenement"); return null; }
        // Ce que le jeu n'a pas : la fiche du document et la procedure, avec ses organes et ses evenements d'alors.
        var apportees = 0;
        foreach (var (table, cle, filtre) in new[]
                 {
                     ("DEMAT_CFEC_AJMJ", "CFECAJ_ID_CFECAJ", "CFECAJ_ID_DMND = @d"), ("DEMAT_CFEC_AJMJ_TYPE_DEPOT", "CFECAJTD_VALEUR", "1 = 1"), ("PROCEDURE_COLLECTIVE", "PRCLL_ID_PRCLL", "PRCLL_ID_PRCLL = @p"),
                     ("GERER_PC", "GRRPC_ID_GRRPC", "GRRPC_ID_PRCLL = @p"), ("MANDATAIRE_PC", "MNDPC_ID_MNDPC", "MNDPC_ID_MNDPC IN (SELECT GRRPC_ID_MNDPC FROM dbo.GERER_PC WHERE GRRPC_ID_PRCLL = @p)"),
                     ("EVENEMENT_PROCEDURE", "EVNPR_ID_EVNPR", "EVNPR_ID_PRCLL = @p"), ("DIRIGEANT_PC", "DRGPC_ID_DRGPC", "DRGPC_ID_PRCLL = @p"),
                 })
            apportees += await ApporterAsync(v2, v3, table, cle, filtre, ("@d", id), ("@p", e["EVNPR_ID_PRCLL"]));
        foreach (var a in await LireAsync(v2, "SELECT a.* FROM dbo.ADRESSE_BASE AS a WHERE a.ADRBS_ID_ADRBS IN (SELECT DRGPC_ID_ADRBS FROM dbo.DIRIGEANT_PC WHERE DRGPC_ID_PRCLL = @p)", ("@p", e["EVNPR_ID_PRCLL"])))
            apportees += (await LireAsync(v3, """
                IF NOT EXISTS (SELECT 1 FROM rcs.Adresse WHERE Id = @i)
                BEGIN
                    SET IDENTITY_INSERT rcs.Adresse ON;
                    INSERT INTO rcs.Adresse (Id, NumeroVoie, ComplementNumero, TypeVoie, NomVoie, SuiteAdresse, CodePostal, Localite, Pays) VALUES (@i, @n, @b, @t, @v, @s, @c, @l, @y);
                    SET IDENTITY_INSERT rcs.Adresse OFF;
                    SELECT 1 AS n;
                END
                """, ("@i", a["ADRBS_ID_ADRBS"]), ("@n", a["ADRBS_NUM_VOIE"]), ("@b", a.GetValueOrDefault("ADRBS_COMPLEMENT_NO")), ("@t", a["ADRBS_TYPE_VOIE"]), ("@v", a["ADRBS_NOM_VOIE"]), ("@s", a["ADRBS_SUITE_ADRESSE"]),
                ("@c", a["ADRBS_CODE_POSTAL"]), ("@l", a["ADRBS_LOCALITE_POSTALE"]), ("@y", a["ADRBS_PAYS"]))).Count;
        if (apportees > 0) sortie.WriteLine($"  apporte au jeu : {apportees} ligne(s) de RIG_DEV");
        // La procedure telle qu'elle etait ce jour-la : sans cet evenement (l'original et les rejeux d'avant), et pas encore au forfait si RIG v2 l'a facturee.
        var articles = await LireAsync(v2, "SELECT ARTUT_CODE_ARTICLE AS c, ARTUT_QUANTITE AS q, ARTUT_COMMENTAIRE AS t FROM dbo.ARTICLE_UTILISE WHERE ARTUT_NUM_DEMANDE = @n ORDER BY ARTUT_ID_ARTUT", ("@n", d["DMND_NUM_DEMANDE"]));
        await ExecuterSqlAsync(v3, "DELETE FROM pcol.Evenement WHERE IdProcedure = @p AND Id >= @e AND TypeEvenement = @c AND DateEvenement = CONVERT(date, @j)", ("@p", e["EVNPR_ID_PRCLL"]), ("@e", e["EVNPR_ID_EVNPR"]), ("@c", e["EVNPR_CODE_EVE_PRO"]), ("@j", e["EVNPR_DATE"]));
        if (articles.Count > 0) await ExecuterSqlAsync(v3, "UPDATE pcol.ProcedureCollective SET EstAuForfait = 0 WHERE Id = @p", ("@p", e["EVNPR_ID_PRCLL"]));
        // Le deposant etait en mission ce jour-la ; sa mission a pu finir depuis.
        await ExecuterSqlAsync(v3, "UPDATE pcol.OrganeProcedure SET EstMissionTerminee = 0 WHERE IdProcedure = @p AND IdMandataireJudiciaire = @m", ("@p", e["EVNPR_ID_PRCLL"]), ("@m", e["EVNPR_ID_DEPOSANT_GED"]));
        // La demande telle qu'elle etait a l'arrivee du document : qualifiee, sans le nom de l'affaire ; sa fiche a traiter.
        var numero = "X" + T(d, "DMND_NUM_DEMANDE")[1..];
        // Un rejeu precedent a pris ce numero : sa demande et sa facture en changent.
        await ExecuterSqlAsync(v3, """
            DECLARE @z varchar(11) = (SELECT 'Z' + RIGHT(CONCAT('0000000000', Id), 10) FROM rcs.Demande WHERE NumeroDemande = @n);
            IF @z IS NOT NULL
            BEGIN
                UPDATE fac.Facture SET NumeroDemande = @z WHERE NumeroDemande = @n;
                UPDATE fac.LigneFacture SET NumeroDemande = @z WHERE NumeroDemande = @n;
                UPDATE rcs.Demande SET NumeroDemande = @z WHERE NumeroDemande = @n;
            END
            """, ("@n", numero));
        var nom = T(d, "DMND_NOM");
        var suite = nom.IndexOf(" : ", StringComparison.Ordinal);
        var neuve = await CopierLigneAsync(v3, "rcs.Demande", "Id", id, new() { ["NumeroDemande"] = numero, ["Etat"] = "Q", ["Nom"] = suite < 0 ? nom : nom[(suite + 3)..], ["ValideeLe"] = null, ["NumeroIndicatif"] = null, ["Numeros"] = null, ["EstFacturee"] = false, ["IdV2"] = null });
        var fiche = (await LireAsync(v3, "SELECT TOP (1) Id AS i FROM edi.DepotMandataire WHERE IdDemande = @d ORDER BY 1", ("@d", id))).Single()["i"];
        await CopierLigneAsync(v3, "edi.DepotDemat", "Id", fiche, new() { ["IdDemande"] = neuve, ["Etat"] = "1", ["Suite"] = null, ["TraiteLe"] = null, ["IdV2"] = null });
        var deposant = T((await LireAsync(v2, "SELECT TOP (1) RTRIM(g.GRRPC_FONCTION_PC) + ' ' + RTRIM(m.MNDPC_ABREGE) AS x FROM dbo.GERER_PC AS g JOIN dbo.MANDATAIRE_PC AS m ON m.MNDPC_ID_MNDPC = g.GRRPC_ID_MNDPC WHERE g.GRRPC_ID_PRCLL = @p AND g.GRRPC_ID_MNDPC = @m ORDER BY CASE WHEN g.GRRPC_FONCTION_PC = (SELECT TOP (1) DMNED_CODE_ENTITE_DESTINATAIRE FROM dbo.DEMANDE_EDITION WHERE DMNED_ID_DMND = @d AND DMNED_CODE_ENTITE_SOURCE = 'DEPOT_PC') THEN 0 ELSE 1 END, ISNULL(g.GRRPC_FIN_MISSION, 0), g.GRRPC_NUM_ORDRE", ("@d", id), ("@p", e["EVNPR_ID_PRCLL"]), ("@m", e["EVNPR_ID_DEPOSANT_GED"]))).FirstOrDefault() ?? d, "x");
        string Jour(object? t) => t is DateTime x ? x.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) : "";
        var s = new Dictionary<string, string>
        {
            ["Document reçu › N° de la demande"] = numero, ["Document reçu › Document consulté"] = "true", ["Document reçu › Date du dépôt"] = Jour(e["DPTPC_DATE"]),
            ["Procédure › Numéro de procédure"] = T(d, "DMND_NUM_INDICATIF"), ["Événement survenu › Code de l'événement"] = T(e, "EVNPR_CODE_EVE_PRO"), ["Événement survenu › Date"] = Jour(e["EVNPR_DATE"]),
            ["Événement survenu › Déposant de la pièce numérisée"] = deposant, ["Document reçu › Nature du document"] = T(e, "EVNPR_NATURE_DOC_GED"),
        };
        if ((await LireAsync(v2, "SELECT 1 AS n FROM dbo.FACTURE WHERE FACTU_NUM_DEMANDE = @n", ("@n", d["DMND_NUM_DEMANDE"]))).Count == 0) s["Facturation › Sans facture"] = "true";
        var json = new JsonSerializerOptions(JsonSerializerDefaults.Web);
        // Ce que l'ecran propose a l'ouverture du document (« Vérifier » avec le seul numero) : est-ce ce que l'agent a garde ?
        var ouvert = await http.PostAsJsonAsync(RoutesEcransGeneres.GestesPour(greffe, "PROC_DCOFFRE"), new GesteEcran(TypeGeste.Creer, [], new Dictionary<string, string> { ["Document reçu › N° de la demande"] = numero }) { Verifier = true }, json);
        var p = JsonSerializer.Deserialize<ResultatGeste>(await ouvert.Content.ReadAsStringAsync(), json)!.Propositions;
        string Pris(string cle) => p.GetValueOrDefault(cle, "") is var x && x == s[cle] ? "=" : $"« {x} » au lieu de « {s[cle]} »";
        // Les articles que l'evenement donne (« Vérifier ») : les memes codes ? L'agent, lui, a souvent mis son commentaire : le rejeu envoie ce qu'il a laisse.
        var verifie = await http.PostAsJsonAsync(RoutesEcransGeneres.GestesPour(greffe, "PROC_DCOFFRE"), new GesteEcran(TypeGeste.Creer, [], s) { Verifier = true }, json);
        string Codes(IEnumerable<string> codes) => string.Join(" ", codes.Select(c => c.Length > 3 && c[2] == '-' ? c[3..] : c).Order(StringComparer.Ordinal));
        var tableau = JsonSerializer.Deserialize<ResultatGeste>(await verifie.Content.ReadAsStringAsync(), json)!.Propositions.GetValueOrDefault("Facturation › Articles", "");
        var (donnes, gardes) = (Codes(tableau.Split('\n', StringSplitOptions.RemoveEmptyEntries).Select(l => l.Replace("↳", "", StringComparison.Ordinal).Trim().Split(' ')[0])), Codes(articles.Select(a => T(a, "c"))));
        if (articles.Count > 0 && donnes == gardes)
        {
            // Les memes articles : seul le commentaire de l'agent change (celui d'un titre ou d'un article, sur sa ligne).
            var dits = articles.Where(a => T(a, "t").Length > 0).ToDictionary(a => Codes([T(a, "c")]), a => T(a, "t"));
            s["Facturation › Articles"] = string.Join("\n", tableau.Split('\n', StringSplitOptions.RemoveEmptyEntries).Select(l =>
            {
                var sans = l.Split(" · commentaire : ")[0];
                return dits.TryGetValue(Codes([sans.Replace("↳", "", StringComparison.Ordinal).Trim().Split(' ')[0]]), out var dit) ? $"{sans} · commentaire : {dit}" : sans;
            }));
        }
        else if (articles.Count > 0)
            s["Facturation › Articles"] = string.Join("\n", articles.Select(a => $"{T(a, "c")} x {T(a, "q")}{(T(a, "t").Length > 0 ? " · commentaire : " + T(a, "t") : "")}"));
        var r = await http.PostAsJsonAsync(RoutesEcransGeneres.GestesPour(greffe, "PROC_DCOFFRE"), new GesteEcran(TypeGeste.Creer, [], s), json);
        sortie.WriteLine($"  articles proposes : {(donnes == gardes ? "ceux de RIG v2" : $"« {donnes} », RIG v2 « {gardes} »")}");
        sortie.WriteLine($"DCOFFRE {id} du {d["DMND_DATE_VALIDATION"]:dd/MM/yyyy HH:mm}, {T(d, "DMND_NUM_INDICATIF")}, {T(e, "EVNPR_CODE_EVE_PRO")}, deposant « {deposant} », piece {T(e, "EVNPR_AVEC_PIECE_NUMERISE")} {T(e, "EVNPR_NATURE_DOC_GED")} {T(e, "EVNPR_TYPE_DEPOSANT_GED")} : {(int)r.StatusCode} ; propose : procedure {Pris("Procédure › Numéro de procédure")}, evenement {Pris("Événement survenu › Code de l'événement")}, depot {Pris("Document reçu › Date du dépôt")}, deposant {Pris("Événement survenu › Déposant de la pièce numérisée")}");
        if (r.IsSuccessStatusCode) return numero;
        sortie.WriteLine("  REFUSE par la V3 : " + Regex.Unescape(await r.Content.ReadAsStringAsync()));
        return null;
    }

    /// <summary>Les lignes de RIG v2 que le jeu n'a pas, telles quelles (colonnes communes) ; rend leur nombre.</summary>
    private static async Task<int> ApporterAsync(SqlConnection v2, SqlConnection v3, string table, string cle, string filtre, params (string, object?)[] p)
    {
        var colonnes = (await LireAsync(v3, "SELECT name AS n FROM sys.columns WHERE object_id = OBJECT_ID(@t) AND is_computed = 0", ("@t", "v2." + table))).Select(x => T(x, "n")).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var identite = (await LireAsync(v3, "SELECT 1 AS n FROM sys.identity_columns WHERE object_id = OBJECT_ID(@t)", ("@t", "v2." + table))).Count > 0;
        var n = 0;
        var carte = Procedures.Tables.Concat<CarteTable>(Organes.Roles).Concat(DepotsDemat.Tables).FirstOrDefault(t => t.V2 == table);
        foreach (var l in await LireAsync(v2, $"SELECT * FROM dbo.{table} WHERE {filtre}", [.. p.Where(x => filtre.Contains(x.Item1, StringComparison.Ordinal))]))
        {
            if (carte is Organes.Role role) { n += await ApporterRoleAsync(v3, role, l); continue; }
            if (carte is DepotsDemat.Depot or { CleV2: "CFECAJTD_VALEUR" }) { n += await ApporterDuDepotAsync(v3, carte, l); continue; }
            if (carte is not null) { n += await ApporterAsync(v3, carte, l); continue; }
            var c = l.Where(x => colonnes.Contains(x.Key) && x.Value is not null).ToList();
            var sql = $"IF NOT EXISTS (SELECT 1 FROM v2.{table} WHERE {cle} = @cle) BEGIN {(identite ? $"SET IDENTITY_INSERT v2.{table} ON; " : "")}INSERT INTO v2.{table} ({string.Join(", ", c.Select(x => x.Key))}) VALUES ({string.Join(", ", c.Select((_, i) => "@c" + i))}); {(identite ? $"SET IDENTITY_INSERT v2.{table} OFF; " : "")}SELECT 1 AS n END";
            n += (await LireAsync(v3, sql, [("@cle", l[cle]), .. c.Select((x, i) => ("@c" + i, x.Value))])).Count;
        }
        return n;
    }

    /// <summary>Une ligne de RIG v2 dans sa table neuve, si elle n'y est pas : la procedure prend l'entreprise de son dossier, un code vide n'est pas un code.</summary>
    private static async Task<int> ApporterAsync(SqlConnection v3, CarteTable carte, Dictionary<string, object?> ligne)
    {
        var c = carte.Colonnes.Where(x => x.V3 != "IdCompte" && ligne.GetValueOrDefault(x.V2) is { } v && !(v is string s && s.Trim().Length == 0)).ToList();
        var (noms, valeurs) = (string.Join(", ", c.Select(x => x.V3)), string.Join(", ", c.Select((_, i) => "@c" + i)));
        if (carte == Procedures.Procedure) (noms, valeurs) = (noms + ", IdIdentite", valeurs + ", (SELECT IdIdentite FROM rcs.Dossier WHERE Id = @dossier)");
        return (await LireAsync(v3, $"""
            IF NOT EXISTS (SELECT 1 FROM {carte.Cible} WHERE Id = @cle)
            BEGIN
                SET IDENTITY_INSERT {carte.Cible} ON;
                INSERT INTO {carte.Cible} ({noms}) VALUES ({valeurs});
                SET IDENTITY_INSERT {carte.Cible} OFF;
                SELECT 1 AS n;
            END
            """, [("@cle", ligne[carte.CleV2]), ("@dossier", ligne.GetValueOrDefault("PRCLL_ID_DSRCS")), .. c.Select((x, i) => ("@c" + i, ligne[x.V2]))])).Count;
    }

    /// <summary>Un depot dematerialise de RIG v2 sans contenu, sous un numero neuf qui garde le sien en IdV2 ; ou un code de la liste des types de depot.</summary>
    private static async Task<int> ApporterDuDepotAsync(SqlConnection v3, CarteTable carte, Dictionary<string, object?> ligne)
    {
        var depot = carte as DepotsDemat.Depot;
        var c = carte.Colonnes.Where(x => (depot is null || x.V2 != carte.CleV2) && ligne.GetValueOrDefault(x.V2) is { } v && !(v is string s && s.Trim().Length == 0)).ToList();
        var (table, cle) = depot is null ? (carte.Cible, "Code") : (depot.Table, "IdV2");
        return (await LireAsync(v3, $"""
            IF NOT EXISTS (SELECT 1 FROM {table} WHERE {cle} = @cle{(depot is null ? "" : $" AND Nature = N'{depot.Nature}'")})
            BEGIN
                INSERT INTO {table} ({(depot is null ? "" : "Nature, IdV2, ")}{string.Join(", ", c.Select(x => x.V3))}) VALUES ({(depot is null ? "" : $"N'{depot.Nature}', @cle, ")}{string.Join(", ", c.Select((_, i) => "@c" + i))});
                SELECT 1 AS n;
            END
            """, [("@cle", ligne[carte.CleV2]), .. c.Select((x, i) => ("@c" + i, ligne[x.V2]))])).Count;
    }

    /// <summary>Un juge, un mandataire ou un organe nomme de RIG v2, s'il n'y est pas : sa ligne dans la table du role et, pour une personne, son identite. Seuls un parquetier et un mandataire nomme
    /// prennent un numero neuf, comme a l'import (ReglesOrganes).</summary>
    private static async Task<int> ApporterRoleAsync(SqlConnection v3, Organes.Role role, Dictionary<string, object?> ligne)
    {
        string[] duNom = ["Civilite", "Patronyme", "Prenom", "Denomination", "ComplementDenomination", "Siren"];
        var c = role.Colonnes.Where(x => x.V2 != role.CleV2 && ligne.GetValueOrDefault(x.V2) is { } v && !(v is string s && s.Trim().Length == 0)).Select((x, i) => (x.V2, x.V3, P: "@c" + i)).ToList();
        var (nom, propres) = (c.Where(x => duNom.Contains(x.V3)).ToList(), c.Where(x => !duNom.Contains(x.V3)).Select(x => (x.V3, x.P)).ToList());
        var (table, estPersonne, sorte) = ($"{role.Schema}.{role.Neuve}", role.Colonnes.Any(x => x.V3 == "Civilite"), role.Neuve == "MandataireJudiciaire" ? "" : $" AND TableV2 = N'{role.V2}'");
        var gardeLeNumero = role != Organes.Parquetier && role != Organes.MandataireDesigne;
        propres.Add(("IdV2", "@cle"));
        if (sorte.Length > 0) propres.Add(("TableV2", $"N'{role.V2}'"));
        if (estPersonne) propres.Add(("IdIdentite", "@identite"));
        if (role.Neuve == "Magistrat") propres.Add(("EstParquet", role == Organes.Parquetier ? "1" : "0"));
        if (gardeLeNumero) propres.Add(("Id", "@cle"));
        var identite = $"""
                INSERT INTO rcs.Personne (Nature, EstEntreprise) VALUES (N'{(role == Organes.Mandataire ? "Morale" : "Physique")}', 0);
                DECLARE @personne int = CAST(SCOPE_IDENTITY() AS int);
                INSERT INTO rcs.Identite (IdPersonne, EstCourante{string.Concat(nom.Select(x => ", " + (x.V3 == "Siren" ? "SirenDeclare" : x.V3)))}) VALUES (@personne, 1{string.Concat(nom.Select(x => ", " + x.P))});
                DECLARE @identite int = CAST(SCOPE_IDENTITY() AS int);
            """;
        return (await LireAsync(v3, $"""
            IF NOT EXISTS (SELECT 1 FROM {table} WHERE IdV2 = @cle{sorte})
            BEGIN
                {(estPersonne ? identite : "")}
                {(gardeLeNumero ? $"SET IDENTITY_INSERT {table} ON;" : "")}
                INSERT INTO {table} ({string.Join(", ", propres.Select(x => x.V3))}) VALUES ({string.Join(", ", propres.Select(x => x.P))});
                {(gardeLeNumero ? $"SET IDENTITY_INSERT {table} OFF;" : "")}
                SELECT 1 AS n;
            END
            """, [("@cle", ligne[role.CleV2]), .. c.Select(x => (x.P, ligne[x.V2]))])).Count;
    }

    /// <summary>Une ligne du jeu recopiee sous un identifiant neuf, avec ces valeurs a la place ; rend l'identifiant.</summary>
    private static async Task<int> CopierLigneAsync(SqlConnection v3, string table, string cle, object? id, Dictionary<string, object?> autres)
    {
        var colonnes = (await LireAsync(v3, "SELECT name AS n FROM sys.columns WHERE object_id = OBJECT_ID(@t) AND is_computed = 0 AND name <> @c ORDER BY column_id", ("@t", table), ("@c", cle))).Select(x => T(x, "n")).ToList();
        var identite = (await LireAsync(v3, "SELECT 1 AS n FROM sys.identity_columns WHERE object_id = OBJECT_ID(@t)", ("@t", table))).Count > 0;
        var p = autres.Select((a, i) => (Nom: "@p" + i, a.Key, a.Value)).ToList();
        var valeurs = string.Join(", ", colonnes.Select(c => p.FirstOrDefault(x => x.Key == c).Nom ?? c));
        var sql = $"INSERT INTO {table} ({(identite ? "" : cle + ", ")}{string.Join(", ", colonnes)}) OUTPUT inserted.{cle} AS i SELECT {(identite ? "" : $"(SELECT MAX({cle}) + 1 FROM {table}), ")}{valeurs} FROM {table} WHERE {cle} = @id";
        return Convert.ToInt32((await LireAsync(v3, sql, [("@id", id), .. p.Where(x => colonnes.Contains(x.Key)).Select(x => (x.Nom, x.Value))])).Single()["i"], CultureInfo.InvariantCulture);
    }

    /// <summary>Les articles d'une demande tarifee AVANT la periode en vigueur (24-, prix d'alors), a leur prix d'aujourd'hui lu dans la table ARTICLE de RIG v2 (jamais dans la V3) : la V3 facture au tarif
    /// du jour, RIG v2 le ferait aussi. Vide quand la demande est de la periode en vigueur (26-) : ses prix se comparent tels quels.</summary>
    private static async Task<List<(object? Id, decimal Prix, decimal Ttc)>> TarifDuJourAsync(SqlConnection v2, Dictionary<string, object?> d, TextWriter sortie)
    {
        var tarif = new List<(object? Id, decimal Prix, decimal Ttc)>();
        var articles = await LireAsync(v2, "SELECT ARTUT_ID_ARTUT AS i, ARTUT_CODE_ARTICLE AS c, ARTUT_QUANTITE AS q, ARTUT_PRIX_UHT AS p, ARTUT_TAUX_TVA AS t FROM dbo.ARTICLE_UTILISE WHERE ARTUT_NUM_DEMANDE = @n", ("@n", d["DMND_NUM_DEMANDE"]));
        if (articles.Any(a => T(a, "c").StartsWith("26-", StringComparison.Ordinal))) return tarif;
        foreach (var a in articles)
        {
            var ancien = Convert.ToDecimal(a["p"] ?? 0m, CultureInfo.InvariantCulture);
            var code = T(a, "c").StartsWith("24-", StringComparison.Ordinal) ? "26-" + T(a, "c")[3..] : T(a, "c");
            var lu = (await LireAsync(v2, "SELECT TOP (1) ARTCL_PRIX_UHT AS p FROM dbo.ARTICLE WHERE RTRIM(ARTCL_CODE_ARTICLE_RIG) = @c ORDER BY ARTCL_ID_ARTCL DESC", ("@c", code))).FirstOrDefault();
            var prix = Convert.ToDecimal(lu?["p"] ?? ancien, CultureInfo.InvariantCulture);
            tarif.Add((a["i"], prix, decimal.Round(prix * Convert.ToDecimal(a["q"], CultureInfo.InvariantCulture) * (1 + Convert.ToDecimal(a["t"] ?? 0m, CultureInfo.InvariantCulture) / 100), 2, MidpointRounding.AwayFromZero)));
            if (prix != ancien) sortie.WriteLine(FormattableString.Invariant($"  tarif : {T(a, "c")} a {ancien:0.00} en V2, compare au tarif du jour de RIG v2 ({code}, {prix:0.00})"));
        }
        return tarif;
    }

    /// <summary>Les montants d'une ligne de RIG v2, a ce tarif : l'article, puis la facture (la somme de ses articles).</summary>
    private static void ALaPeriodeDuJour(string table, List<Dictionary<string, object?>> lignes, List<(object? Id, decimal Prix, decimal Ttc)> tarif)
    {
        foreach (var l in lignes)
            if (table == "ARTICLE_UTILISE" && tarif.FirstOrDefault(a => Equals(a.Id, l["ARTUT_ID_ARTUT"])) is { Id: not null } a)
                (l["ARTUT_PRIX_UHT"], l["ARTUT_MONTANT_TTC"]) = (a.Prix, a.Ttc);
            else if (table == "FACTURE")
            {
                var ttc = tarif.Sum(x => x.Ttc);
                // 20 % : le seul taux des articles d'un paraphe, et d'une notification.
                (l["FACTU_MONTANT_TTC"], l["FACTU_MONTANT_TVA"]) = (ttc, tarif.Sum(x => decimal.Round(x.Ttc - x.Ttc / 1.2m, 2, MidpointRounding.AwayFromZero)));
            }
    }

    [GeneratedRegex(@"^Avoir de la facture N° (\S+)$")]
    private static partial Regex AvoirDe();

    /// <summary>Les lignes de chaque table, des deux cotes : combien sont identiques, sur combien.</summary>
    private static async Task<(int Identiques, int Total)> ComparerGuichetAsync(SqlConnection v2, SqlConnection v3, Dictionary<string, object?> d, Dictionary<string, object?> ecrite, Table[] tables, TextWriter sortie)
    {
        var (identiques, total) = (0, 0);
        // Le jour du geste : celui de la demande, ou de sa validation quand elle attendait l'agent (un document recu).
        DateTime Jour(Dictionary<string, object?> x) => ((DateTime)(T(d, "DMND_CODE_PROSS") == "DCOFFRE" ? x["DMND_DATE_VALIDATION"] : x["DMND_DATE_CREATION"])!).Date;
        var (jourV2, jourV3) = (Jour(d), Jour(ecrite));
        var tarif = T(d, "DMND_CODE_PROSS") is "PARAPH" or "NOTIF" ? await TarifDuJourAsync(v2, d, sortie) : [];
        foreach (var t in tables)
        {
            var (avant, apres) = (await LignesAsync(v2, t.V2, t.Ordre, d), await LignesAsync(v3, t.V3, t.Ordre, ecrite));
            if (tarif.Count > 0) ALaPeriodeDuJour(t.Nom, avant, tarif);
            total += Math.Max(avant.Count, apres.Count);
            if (avant.Count != apres.Count) sortie.WriteLine($"  ECART {t.Nom} : {avant.Count} ligne(s) en V2, {apres.Count} en V3");
            foreach (var l in avant.Skip(apres.Count)) sortie.WriteLine("    absente de la V3 : " + string.Join(" | ", l.Where(c => c.Value is not (null or false) && T(l, c.Key).Length > 0).Select(c => $"{c.Key}={T(l, c.Key).ReplaceLineEndings(" / ")}")));
            for (var i = 0; i < Math.Min(avant.Count, apres.Count); i++)
            {
                var juste = true;
                foreach (var colonne in avant[i].Keys.Where(c => apres[i].ContainsKey(c) && !(c.Contains("_ID_", StringComparison.Ordinal) && !c.Contains("ID_ADRBS", StringComparison.Ordinal))
                                                                 && !ApresLeGuichet.Any(p => c.Contains(p, StringComparison.OrdinalIgnoreCase))))
                {
                    // Un document recu garde SES dates (depot, evenement) : seules celles que le geste pose sont « le jour ».
                    var duGeste = T(d, "DMND_CODE_PROSS") != "DCOFFRE" || PoseesParLeGeste.Contains(colonne);
                    var (x, y) = (await NormaliserAsync(v2, "dbo", colonne, avant[i][colonne], duGeste ? jourV2 : DateTime.MinValue), await NormaliserAsync(v3, "v3", colonne, apres[i][colonne], duGeste ? jourV3 : DateTime.MinValue));
                    // Une relance : le lot et l'agent qu'elle cite sont des identifiants ; sa limite est a trois mois, jamais au meme nombre de jours.
                    if (colonne == "DMND_TEXTE_PARAMETRE") (x, y) = (Regex.Replace(x, @"(IDDemandeSDCA|IDUtilisateur)=\d+", "$1"), Regex.Replace(y, @"(IDDemandeSDCA|IDUtilisateur)=\d+", "$1"));
                    if (colonne == "RLCRC_DATE_LIMITE" && avant[i][colonne] is DateTime l2 && apres[i][colonne] is DateTime l3 && l2.Date == jourV2.AddMonths(3)) (x, y) = ("JOUR+3 mois", l3.Date == jourV3.AddMonths(3) ? "JOUR+3 mois" : y);
                    if (string.Equals(x, y, StringComparison.OrdinalIgnoreCase)) continue;
                    juste = false;
                    sortie.WriteLine($"  ECART {t.Nom}[{i + 1}].{colonne} : V2 « {x} », V3 « {y} »");
                }
                if (juste) identiques++;
            }
        }
        return (identiques, total);
    }
}
