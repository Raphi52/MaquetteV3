using System.Globalization;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.Data.SqlClient;
using RigV3.Contrats.EcransGeneres;
using RigV3.Outils.Copie;

namespace RigV3.Repetition;

/// <summary>
/// DE VRAIS LOTS D'INS_M (Inscriptions en masse) REJOUES DANS LA V3, ET COMPARES A CE QUE RIG v2 A ECRIT (lot 11 du plan-9ec7f16d, 23/12/2026).
///
/// LE TIRAGE (<see cref="Lots"/>) : des FACTURATIONS au sort (la graine en donne toujours les memes), avec TOUS les lots de chacune -- la facture d'INS_M
/// regroupe plusieurs lots, elle ne se compare qu'entiere --, et les plus gros lots qui melent plusieurs types. Copies de RIG_DEV (SELECT seul) dans un jeu
/// a soi par CompleterCopie, comme « demandes-a-soi ».
///
/// LE REJEU (<see cref="LotsAsync"/>) : chaque lot revient « à traiter » dans la base V3, chaque inscription recoit la decision que l'agent avait prise dans RIG v2 (par la route des
/// gestes, comme l'ecran), le lot est valide puis toute sa facturation refaite ; chaque ligne ecrite est comparee, colonne par colonne, a celle de RIG v2 dans la copie. Compare a la
/// forme comme RejouerFormalite ; une date se compare a la date d'inscription (la date de travail) ou au jour du geste, selon ce qu'elle est.
/// </summary>
internal static partial class RejouerFormalite
{
    /// <summary>Les cas a copier : les lots tires, ce qu'ils ont recu, et tout ce que RIG v2 a ecrit en les validant et en les facturant.</summary>
    internal static CasCopie[] LotsAcopier(int factures, string graine, string? choisies = null)
    {
        if (graine.Any(c => !char.IsAsciiLetterOrDigit(c))) throw new ArgumentException("--graine : lettres et chiffres seulement");
        var tirees = $"""
            SELECT TOP ({factures.ToString(CultureInfo.InvariantCulture)}) t.D FROM (SELECT DISTINCT l.IMLOT_ID_DMND AS D FROM dbo.EDI_IM_LOT AS l
            WHERE l.IMLOT_ID_DMND IS NOT NULL AND l.IMLOT_NUMERO_FACTURE <> '' AND l.IMLOT_DATE_ARRIVEE >= '20250101') AS t ORDER BY HASHBYTES('SHA1', CONCAT('{graine}', t.D))
            """;
        // Les lots de dix inscriptions et plus, d'abord ceux qui melent les types, puis les etats.
        const string melanges = """
            SELECT TOP (4) l.IMLOT_ID_DMND FROM dbo.EDI_IM_LOT AS l JOIN dbo.EDI_IM_INSCRIPTION AS i ON i.IMINS_ID_IMLOT = l.IMLOT_ID_IMLOT
            WHERE l.IMLOT_ID_DMND IS NOT NULL AND l.IMLOT_NUMERO_FACTURE <> '' AND l.IMLOT_DATE_ARRIVEE >= '20250101' GROUP BY l.IMLOT_ID_DMND, l.IMLOT_ID_IMLOT HAVING COUNT(*) BETWEEN 10 AND 60
            ORDER BY COUNT(DISTINCT i.IMINS_TYPE_INSCRIPTION) DESC, COUNT(DISTINCT i.IMINS_ETAT_TRAITEMENT) DESC, l.IMLOT_ID_IMLOT DESC
            """;
        // --demandes : ces facturations-la, et elles seules (les lots dont le fichier recu est garde).
        var facturations = choisies is { Length: > 0 } nommees ? $"SELECT IMLOT_ID_DMND FROM dbo.EDI_IM_LOT WHERE IMLOT_ID_DMND IN ({string.Join(", ", nommees.Split(',').Select(d => int.Parse(d, CultureInfo.InvariantCulture)))})"
            : $"SELECT D FROM ({tirees}) AS a UNION SELECT IMLOT_ID_DMND FROM ({melanges}) AS b";
        var lots = $"SELECT IMLOT_ID_IMLOT FROM dbo.EDI_IM_LOT WHERE IMLOT_ID_DMND IN ({facturations})";
        var recues = $"SELECT IMINS_ID_IMINS FROM dbo.EDI_IM_INSCRIPTION WHERE IMINS_ID_IMLOT IN ({lots})";
        var debiteurs = $"SELECT IMDEB_ID_RPRTR FROM dbo.EDI_IM_DEBITEUR WHERE IMDEB_ID_IMINS IN ({recues}) AND IMDEB_ID_RPRTR IS NOT NULL";
        var inscriptions = $"SELECT IMINS_ID_INSCR FROM dbo.EDI_IM_INSCRIPTION WHERE IMINS_ID_IMLOT IN ({lots}) AND IMINS_ID_INSCR IS NOT NULL";
        // Les demandes : celle de la facturation, celle de chaque inscription, celle de chaque validation (elle ne se nomme que par le numero du lot).
        var demandes = $"{facturations} UNION SELECT IMINS_ID_DMND FROM dbo.EDI_IM_INSCRIPTION WHERE IMINS_ID_IMLOT IN ({lots}) AND IMINS_ID_DMND IS NOT NULL " +
                       $"UNION SELECT DMND_ID_DMND FROM dbo.DEMANDE WHERE DMND_CODE_PROSS = 'INS_M' AND DMND_LES_NUMEROS IN (SELECT IMLOT_NUMERO_EDI FROM dbo.EDI_IM_LOT WHERE IMLOT_ID_DMND IN ({facturations}))";
        var numeros = $"SELECT DMND_NUM_DEMANDE FROM dbo.DEMANDE WHERE DMND_ID_DMND IN ({facturations})";
        (string Table, string Filtre)[] tables =
        [
            ("EDI_IM_LOT", $"IMLOT_ID_IMLOT IN ({lots})"), ("EDI_IM_INSCRIPTION", $"IMINS_ID_IMLOT IN ({lots})"), ("EDI_IM_DEBITEUR", $"IMDEB_ID_IMINS IN ({recues})"),
            ("EDI_IM_ORIGINE", $"IMORI_ID_IMINS IN ({recues})"), ("EDI_IM_CREANCIER", $"IMCRN_ID_IMCRN IN (SELECT IMLOT_ID_IMCRN FROM dbo.EDI_IM_LOT WHERE IMLOT_ID_IMLOT IN ({lots}))"),
            ("ADRESSE_BASE", $"ADRBS_ID_ADRBS IN (SELECT IMDEB_ID_ADRBS FROM dbo.EDI_IM_DEBITEUR WHERE IMDEB_ID_IMINS IN ({recues}) UNION SELECT IMORI_ID_ADRBS FROM dbo.EDI_IM_ORIGINE WHERE IMORI_ID_IMINS IN ({recues}) " +
                             $"UNION SELECT c.IMCRN_ID_ADRBS FROM dbo.EDI_IM_CREANCIER AS c JOIN dbo.EDI_IM_LOT AS l ON l.IMLOT_ID_IMCRN = c.IMCRN_ID_IMCRN WHERE l.IMLOT_ID_IMLOT IN ({lots}))"),
            ("ENTREPRISE", $"ENTRP_ID_RPRTR IN ({debiteurs})"),
            // Les dossiers et les non-inscrits de ces entreprises, leurs etablissements : ce que l'ecran propose a l'agent.
            ("DOSSIER_RCS", $"DSSRC_ID_RPRTR IN ({debiteurs})"), ("NON_INSCRIT", $"NINSC_ID_RPRTR IN ({debiteurs})"),
            ("ETABLISSEMENT", $"ETBLS_ID_DSRCS IN (SELECT DSSRC_ID_DSRCS FROM dbo.DOSSIER_RCS WHERE DSSRC_ID_RPRTR IN ({debiteurs})) OR ETBLS_ID_NINSC IN (SELECT NINSC_ID_NINSC FROM dbo.NON_INSCRIT WHERE NINSC_ID_RPRTR IN ({debiteurs}))"),
            ("DEMANDE", $"DMND_ID_DMND IN ({demandes})"), ("LIGNE_RAPP_GENE", $"LRPGN_ID_DMND IN ({demandes})"), ("DOSSIER_DEMANDE", $"DSSDM_ID_DMND IN ({demandes})"),
            ("INSCRIPTION", $"INEDT_ID_INSCR IN ({inscriptions})"), ("FORMALITE_ENDETTEMENT", $"FMEDT_ID_INSCR IN ({inscriptions})"), ("CREANCIER", $"CREND_ID_INSCR IN ({inscriptions})"),
            ("DEBITEUR_END", $"DBEND_ID_INSCR IN ({inscriptions})"), ("BIEN_CONCERNE", $"BNCNC_ID_INSCR IN ({inscriptions})"), ("ZONE_NOTE", $"ZNNT_ID_INSCR IN ({inscriptions})"),
            ("DEMANDE_EDITION", $"DMNED_ID_DMND IN ({demandes})"), ("LIGNE_EDITION", $"LGEDT_ID_DMND IN ({demandes})"),
            ("EVENEMENT_ATTENDU", $"EVNAT_ID_DMND IN ({demandes})"), ("MOTIF_EVENEMENT", $"MTFEV_ID_EVNAT IN (SELECT EVNAT_ID_EVNAT FROM dbo.EVENEMENT_ATTENDU WHERE EVNAT_ID_DMND IN ({demandes}))"),
            ("FACTURE", $"FACTU_NUM_DEMANDE IN ({numeros})"), ("ARTICLE_UTILISE", $"ARTUT_NUM_DEMANDE IN ({numeros})"), ("INSCRIPTION_PARAMETRE", "1 = 1"),
            .. new[] { "ARTICLE", "ARTICLE_COMPOSITION", "ARTICLE_CORRESP", "ARTICLE_CORRESP_PERIODE", "ARTICLE_TVA", "ARTICLE_GROUPE" }.Select(t => (t, "1 = 1")),
        ];
        return [.. tables.Select(t => new CasCopie($"lots INS_M a rejouer : {t.Table}", t.Table, t.Filtre, 100_000))];
    }

    /// <summary>Une table que RIG v2 ecrit : la meme requete des deux cotes, « {s} » le schema ; ou, pour une fiche au modele V3, ses colonnes sous leur nom V2.</summary>
    private static (string Nom, string V2, string V3, string Ordre) Pareil(string nom, string filtre, string ordre) => (nom, $"SELECT * FROM dbo.{nom} WHERE {filtre} ORDER BY {ordre}", $"SELECT * FROM {Cote(nom)} WHERE {filtre} ORDER BY {ordre}", ordre);

    private static readonly (string Nom, string V2, string V3, string Ordre)[] TablesDemande =
    [
        Pareil("DEMANDE", "DMND_ID_DMND = @d", "DMND_ID_DMND"),
        Pareil("AFFAIRE", "AFFRE_ID_AFFRE = @affaire", "AFFRE_ID_AFFRE"), Pareil("ARRIVEE", "ARRV_ID_ARRV = @arrivee", "ARRV_ID_ARRV"),
        Pareil("LIGNE_RAPP_GENE", "LRPGN_ID_DMND = @d", "LRPGN_NUM_LIGNE"), Pareil("DOSSIER_DEMANDE", "DSSDM_ID_DMND = @d", "DSSDM_ID_DSSDM"),
        // Les editions du 30/11/2026 (« GenDoc tandem ») sont des copies d'essai posees apres coup dans RIG_DEV.
        Pareil("DEMANDE_EDITION", "DMNED_ID_DMND = @d AND ISNULL(DMNED_OBSERVATION, '') NOT LIKE 'GenDoc%'", "DMNED_LIBELLE_DOCUMENT, DMNED_ID_DMNED"),
        Pareil("EVENEMENT_ATTENDU", "EVNAT_ID_DMND = @d", "EVNAT_ID_EVNAT"),
        ("MOTIF_EVENEMENT", "SELECT m.* FROM dbo.MOTIF_EVENEMENT AS m JOIN dbo.EVENEMENT_ATTENDU ON EVNAT_ID_EVNAT = MTFEV_ID_EVNAT WHERE EVNAT_ID_DMND = @d", "SELECT m.* FROM v2.MOTIF_EVENEMENT AS m JOIN v2.EVENEMENT_ATTENDU ON EVNAT_ID_EVNAT = MTFEV_ID_EVNAT WHERE EVNAT_ID_DMND = @d", ""),
        ("INSCRIPTION", "SELECT * FROM dbo.INSCRIPTION WHERE INEDT_ID_INSCR = @i", """
            SELECT NumeroInscription AS INEDT_NUM_INSCRIPTION, TypeInscription AS INEDT_TYPE_INSCRIPTION, ParTransfert AS INEDT_PAR_TRANSFERT, DateInscription AS INEDT_DATE_INSCRIPTION, DatePeremption AS INEDT_DATE_PEREMPTION,
                DateEffet AS INEDT_DATE_EFFET, Renouvelable AS INEDT_RENOUVELABLE, EtatInfo AS INEDT_ETAT_INFO, DateDiffusion AS INEDT_DATE_DIFFUSION, EtatVax AS INEDT_ETAT_VAX, DateMaj AS INEDT_DATE_MAJ, NumeroRegistre AS INEDT_NUM_REGISTRE
            FROM rec.Inscription WHERE Id = @i
            """, ""),
        ("CREANCE_END", "SELECT c.* FROM dbo.CREANCE_END AS c JOIN dbo.INSCRIPTION ON INEDT_ID_CNEND = CNEND_ID_CNEND WHERE INEDT_ID_INSCR = @i", """
            SELECT c.LiquideEvaluee AS CNEND_LIQUIDE_EVALUEE, c.Monnaie AS CNEND_MONNAIE, c.MontantPrincipal AS CNEND_MONTANT_PRINCIPAL, c.TauxInteret AS CNEND_TAUX_INTERET, c.MontantAccessoires AS CNEND_MONTANT_ACCESSOIRES,
                c.MontantTotal AS CNEND_MONTANT_TOTAL, c.DateExpiration AS CNEND_DATE_EXPIRATION, c.Duree AS CNEND_DUREE, c.DateEcheance AS CNEND_DATE_ECHEANCE
            FROM rec.Creance AS c JOIN rec.Inscription AS i ON i.IdCreance = c.Id WHERE i.Id = @i
            """, ""),
        Pareil("FORMALITE_ENDETTEMENT", "FMEDT_ID_INSCR = @i", "FMEDT_ID_FMEDT"), Pareil("CREANCIER", "CREND_ID_INSCR = @i", "CREND_NUM_ORDRE"), Pareil("DEBITEUR_END", "DBEND_ID_INSCR = @i", "DBEND_NUM_ORDRE"),
        Pareil("BIEN_CONCERNE", "BNCNC_ID_INSCR = @i", "BNCNC_ID_BNCNC"), Pareil("ZONE_NOTE", "ZNNT_ID_INSCR = @i", "ZNNT_ID_ZNNT"),
        Pareil("EDI_IM_INSCRIPTION", "IMINS_ID_DMND = @d", "IMINS_ID_IMINS"),
        ("EDI_IM_DEBITEUR", "SELECT x.* FROM dbo.EDI_IM_DEBITEUR AS x JOIN dbo.EDI_IM_INSCRIPTION ON IMINS_ID_IMINS = IMDEB_ID_IMINS WHERE IMINS_ID_DMND = @d", "SELECT x.* FROM v2.EDI_IM_DEBITEUR AS x JOIN v2.EDI_IM_INSCRIPTION ON IMINS_ID_IMINS = IMDEB_ID_IMINS WHERE IMINS_ID_DMND = @d", ""),
        Pareil("FACTURE", "FACTU_NUM_DEMANDE = @n", "FACTU_NUMERO_FACTURE"), Pareil("ARTICLE_UTILISE", "ARTUT_NUM_DEMANDE = @n", "ARTUT_ID_ARTUT"),
        // Le lot est rouvert des deux cotes a l'etat « émis » de RIG v2 : l'envoi au concentrateur n'est pas un geste de cet ecran.
        ("EDI_IM_LOT", "SELECT IMLOT_NUMERO_EDI, IIF(IMLOT_ETAT_TRAITEMENT = 'E', 'F', IMLOT_ETAT_TRAITEMENT) AS IMLOT_ETAT_TRAITEMENT, IMLOT_DATE_ARRIVEE, IMLOT_NUMERO_FACTURE FROM dbo.EDI_IM_LOT WHERE IMLOT_ID_DMND = @d ORDER BY IMLOT_NUMERO_EDI",
            "SELECT IMLOT_NUMERO_EDI, IMLOT_ETAT_TRAITEMENT, IMLOT_DATE_ARRIVEE, (SELECT FACTU_NUMERO_FACTURE FROM v2.FACTURE WHERE FACTU_NUM_DEMANDE = @n) AS IMLOT_NUMERO_FACTURE FROM v2.EDI_IM_LOT WHERE IMLOT_ID_DMND = @d ORDER BY IMLOT_NUMERO_EDI", ""),
    ];

    /// <summary>Ce que l'edition devient une fois demandee (l'imprimante, la generation), et ce qu'un autre service pose : hors du geste.</summary>
    private static readonly string[] ApresLeGeste = ["DMNED_NUM_DOCUMENT", "DMNED_PHASE", "DMNED_IMPRIMANTE", "DMNED_NUM_GROUPE", "DMNED_DATE_PRE", "DMNED_INTERLOCUTEUR", "DMNED_UTILISATEUR", "DMNED_NB_TENTATIVES", "DMND_DATE_MODIFICATION",
        "LRPGN_SERVEUR_APPLI", "FMEDT_DATE_CREATION", "FACTU_NUMERO_GED", "FACTU_ID_UTLST"];

    private static string Periode(Dictionary<string, object?>? article) => article is null ? "" : T(article, "C").Split('-')[0];
    private static readonly SortedDictionary<string, int> _comparees = new(StringComparer.Ordinal);

    private static async Task<string> FormeAsync(SqlConnection cn, string schema, string colonne, object? valeur, DateTime inscription, DateTime geste)
    {
        if (valeur is DateTime t)
        {
            var compte = new[] { "DATE_INSCRIPTION", "DATE_PEREMPTION", "DATE_EFFET", "DATE_DIFFUSION", "DATE_FORMALITE", "DATE_TRANSMIS", "DATE_RADIATION", "MNMRG_DATE" }.Any(c => colonne.EndsWith(c, StringComparison.Ordinal));
            var reperes = compte ? inscription : geste;
            var mois = (t.Year - reperes.Year) * 12 + t.Month - reperes.Month;
            return t.Date == reperes ? "JOUR" : compte && reperes.AddMonths(mois) == t.Date ? $"JOUR+{mois}mois" : t.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        }
        if (colonne == "AFFRE_LIBELLE") return T(new() { ["T"] = valeur }, "T").Replace(geste.ToString("dd-MM-yyyy", CultureInfo.InvariantCulture), "JOUR", StringComparison.Ordinal);
        // Le texte d'une mention garde ses dates : seul le numero d'une inscription citee change d'un rejeu a l'autre.
        if (colonne == "MNMRG_TEXTE_MENTION") return System.Text.RegularExpressions.Regex.Replace(T(new() { ["T"] = valeur }, "T").ReplaceLineEndings(" "), @"\b\d{4}[A-Z]{1,2}\d{5,6}\b", "9999X999999");
        // Le dossier d'une demande de validation : une des inscriptions du lot, la derniere que RIG v2 lisait, sans ordre (Inscriptions.cls, Charger). Compare au lot.
        if (colonne == "DSSDM_VALEUR_SEQUENCEUR")
            return T((await LireAsync(cn, $"SELECT IMLOT_NUMERO_EDI AS L FROM {(schema == "dbo" ? "dbo" : "v2")}.EDI_IM_INSCRIPTION JOIN {(schema == "dbo" ? "dbo" : "v2")}.EDI_IM_LOT ON IMLOT_ID_IMLOT = IMINS_ID_IMLOT WHERE IMINS_ID_IMINS = TRY_CONVERT(int, @x)", ("@x", valeur))).FirstOrDefault() ?? [], "L");
        var texte = System.Text.RegularExpressions.Regex.Replace(await NormaliserAsync(cn, schema, colonne, valeur, geste), " {2,}", " ");
        // La V3 range un texte vide la ou RIG v2 range le meme vide : deja egal ; les numeros gardent leur forme.
        return new[] { "NUM_INSCRIPTION", "NUM_REGISTRE", "PARAMETRE_GENERATION" }.Any(c => colonne.EndsWith(c, StringComparison.Ordinal)) ? string.Concat(texte.Select(c => char.IsAsciiDigit(c) ? '9' : c)) : texte;
    }

    /// <summary>Compare les lignes de deux demandes ; rend le nombre d'ecarts.</summary>
    private static async Task<int> ComparerDemandeAsync(SqlConnection v2, SqlConnection v3, int demandeV2, int demandeV3, DateTime inscriptionV2, DateTime inscriptionV3, string titre, TextWriter sortie, Dictionary<string, int> parColonne,
        (string Nom, string V2, string V3, string Ordre)[]? tables = null, DateTime? validationV2 = null,
        Func<string, Dictionary<string, object?>, Dictionary<string, object?>, string, string, Task<bool>>? excuse = null, params string[] sauf)
    {
        async Task<(Dictionary<string, object?> Ligne, (string, object?)[] P)> Lue(SqlConnection cn, string schema, int id)
        {
            var d = (await LireAsync(cn, $"SELECT * FROM {schema}.DEMANDE WHERE DMND_ID_DMND = @d", ("@d", id))).Single();
            return (d, [("@d", id), ("@i", d["DMND_ID_INSCR"]), ("@n", d["DMND_NUM_DEMANDE"]), ("@affaire", d["DMND_ID_AFFRE"]), ("@arrivee", d["DMND_ID_ARRV"])]);
        }
        var (a, b) = (await Lue(v2, "dbo", demandeV2), await Lue(v3, "v2", demandeV3));
        var (jourV2, jourV3) = (validationV2 ?? ((DateTime)a.Ligne["DMND_DATE_CREATION"]!).Date, ((DateTime)b.Ligne["DMND_DATE_CREATION"]!).Date);
        // Une demande ou une inscription reprise APRES ce geste (un XINS, une radiation, un essai de l'editeur) ne montre plus ce que le geste avait ecrit.
        if (tables is null && (a.Ligne["DMND_DATE_MODIFICATION"] is DateTime m && m.Date != jourV2 || (await LireAsync(v2, "SELECT INEDT_DATE_MAJ AS M FROM dbo.INSCRIPTION WHERE INEDT_ID_INSCR = @i", a.P)).FirstOrDefault()?["M"] is DateTime maj && maj.Date > jourV2))
        {
            sortie.WriteLine($"  NON COMPAREE {titre} : reprise depuis dans RIG v2.");
            return -1;
        }
        var ecarts = 0;
        void Ecart(string colonne, string detail)
        {
            ecarts++;
            parColonne[colonne] = parColonne.GetValueOrDefault(colonne) + 1;
            if (parColonne[colonne] <= 3) sortie.WriteLine($"  ECART {titre} {colonne} : {detail}");
        }
        foreach (var t in tables ?? TablesDemande)
        {
            var (avant, apres) = (await LireAsync(v2, t.V2, a.P), await LireAsync(v3, t.V3, b.P));
            var autreTarif = false;
            if (t.Nom is "FACTURE" or "ARTICLE_UTILISE" && Periode((await LireAsync(v2, "SELECT TOP (1) ARTUT_CODE_ARTICLE AS C FROM dbo.ARTICLE_UTILISE WHERE ARTUT_NUM_DEMANDE = @n", a.P)).FirstOrDefault())
                != Periode((await LireAsync(v3, "SELECT TOP (1) ARTUT_CODE_ARTICLE AS C FROM v2.ARTICLE_UTILISE WHERE ARTUT_NUM_DEMANDE = @n", b.P)).FirstOrDefault()))
            {
                // Une facture au tarif d'avant (« 24-116 » ; « 26-116 » depuis mars 2026) : la V3 applique celui d'aujourd'hui. Le prix V3 se compare au prix que RIG v2 donne au MEME article aujourd'hui
                // (la table ARTICLE de RIG_DEV) ; les totaux de la facture en decoulent.
                autreTarif = true;
                foreach (var l in apres.Where(l => l.GetValueOrDefault("ARTUT_PRIX_UHT") is decimal prix && prix != 0))
                    if ((await LireAsync(v2, "SELECT TOP (1) ARTCL_PRIX_UHT AS P FROM dbo.ARTICLE WHERE ARTCL_CODE_ARTICLE_RIG = @c ORDER BY ARTCL_ID_ARTCL DESC", ("@c", l["ARTUT_CODE_ARTICLE"]))).SingleOrDefault()?["P"] is not { } attendu
                        || Convert.ToDecimal(attendu, CultureInfo.InvariantCulture) != Convert.ToDecimal(l["ARTUT_PRIX_UHT"], CultureInfo.InvariantCulture)) Ecart("ARTICLE_UTILISE.PRIX_EN_VIGUEUR", $"{l["ARTUT_CODE_ARTICLE"]} {l["ARTUT_PRIX_UHT"]}");
            }
            if (avant.Count != apres.Count) Ecart(t.Nom, $"{avant.Count} ligne(s) en V2, {apres.Count} en V3");
            _comparees[t.Nom] = _comparees.GetValueOrDefault(t.Nom) + Math.Min(avant.Count, apres.Count);
            for (var i = 0; i < Math.Min(avant.Count, apres.Count); i++)
                foreach (var c in avant[i].Keys.Where(c => apres[i].ContainsKey(c) && !Ignoree(c) && !sauf.Contains(c) && !(autreTarif && (c.Contains("MONTANT", StringComparison.Ordinal) || c.Contains("PRIX", StringComparison.Ordinal))) && !ApresLeGeste.Any(x => c.StartsWith(x, StringComparison.Ordinal))))
                {
                    if (tables is not null && avant[i][c] is DateTime memeV2 && apres[i][c] is DateTime memeV3 && memeV2 == memeV3) continue;
                    var (x, y) = (await FormeAsync(v2, "dbo", c, avant[i][c], inscriptionV2, jourV2), await FormeAsync(v3, "v3", c, apres[i][c], inscriptionV3, jourV3));
                    if (!string.Equals(x, y, StringComparison.OrdinalIgnoreCase) && !(excuse is not null && await excuse(c, avant[i], apres[i], x, y))) Ecart($"{t.Nom}.{c}", $"V2 « {x} », V3 « {y} »");
                }
        }
        return ecarts;
    }

    /// <summary>Rejoue les lots du jeu (toutes leurs facturations, au plus <paramref name="factures"/>) ; 0 sans ecart, 4 avec, 1 si la V3 refuse, 2 jeu inutilisable.</summary>
    internal static async Task<int> LotsAsync(string adresse, string fichier, int factures, string graine, TextWriter sortie, string? reception = null)
    {
        var jeu = JsonDocument.Parse(File.ReadAllText(fichier)).RootElement;
        var copie = new SqlConnectionStringBuilder(RigV3.Base.BaseJetable.ServeurDesBancs()) { InitialCatalog = jeu.GetProperty("copie").GetString()!, MultipleActiveResultSets = true };
        if (await OuvrirJeuAsync(fichier, sortie, copie.ConnectionString) is not { } bases) return 2;
        await using var v2 = bases.V2;
        await using var v3 = bases.V3;
        using var http = new HttpClient { BaseAddress = new Uri(adresse), Timeout = TimeSpan.FromMinutes(5) };
        http.DefaultRequestHeaders.Add("X-RigV3-Compte", bases.Compte);
        var json = new JsonSerializerOptions(JsonSerializerDefaults.Web);
        async Task<ResultatGeste> Jouer(string nom, string[] ids, Dictionary<string, string>? valeurs = null)
        {
            var r = await http.PostAsJsonAsync(RoutesEcransGeneres.GestesPour(bases.Greffe, "PROC_INS_M"), new GesteEcran(TypeGeste.Agir, ids, valeurs ?? []) { Nom = nom }, json);
            return r.IsSuccessStatusCode ? (await r.Content.ReadFromJsonAsync<ResultatGeste>(json))! : new ResultatGeste(false, $"{(int)r.StatusCode} {await r.Content.ReadAsStringAsync()}");
        }

        var tirees = await LireAsync(v2, $"""
            SELECT TOP ({factures.ToString(CultureInfo.InvariantCulture)}) t.D FROM (SELECT DISTINCT l.IMLOT_ID_DMND AS D FROM dbo.EDI_IM_LOT AS l JOIN dbo.DEMANDE ON DMND_ID_DMND = l.IMLOT_ID_DMND
            JOIN dbo.FACTURE ON FACTU_NUM_DEMANDE = DMND_NUM_DEMANDE WHERE DMND_DATE_CREATION >= '20250101') AS t ORDER BY HASHBYTES('SHA1', CONCAT(@g, t.D))
            """, ("@g", graine));
        var parColonne = new Dictionary<string, int>(StringComparer.Ordinal);
        var bilan = new Dictionary<string, (int Total, int Identiques)>(StringComparer.Ordinal);
        var (refus, trouvees, cherchees, reprises) = (0, 0, 0, 0);
        void Noter(string genre, int ecarts)
        {
            if (ecarts < 0) reprises++;
            else NoterUne(genre, ecarts == 0);
        }
        void NoterUne(string genre, bool identique) => bilan[genre] = (bilan.GetValueOrDefault(genre).Total + 1, bilan.GetValueOrDefault(genre).Identiques + (identique ? 1 : 0));
        var parType = new SortedDictionary<string, int>(StringComparer.Ordinal);
        foreach (var facturation in tirees.Select(t => (int)t["D"]!))
        {
            var lots = await LireAsync(v2, "SELECT * FROM dbo.EDI_IM_LOT WHERE IMLOT_ID_DMND = @d ORDER BY IMLOT_ID_IMLOT", ("@d", facturation));
            var ids = $"[{string.Join(',', lots.Select(l => l["IMLOT_ID_IMLOT"]))}]";
            (Dictionary<string, (int Id, int Adresse)> Inscriptions, Dictionary<string, int> Lots, bool Flux)? recu = null;
            if (reception is not null) recu = await RecevoirLotsAsync(v2, v3, lots, reception, sortie);
            else
            // Le lot tel que RIG v2 l'avait recu.
            await ExecuterSqlAsync(v3, """
                UPDATE v2.EDI_IM_DEBITEUR SET IMDEB_ID_RPRTR = NULL, IMDEB_ID_DBEND = NULL WHERE IMDEB_ID_IMINS IN (SELECT IMINS_ID_IMINS FROM v2.EDI_IM_INSCRIPTION WHERE IMINS_ID_IMLOT IN (SELECT CONVERT(int, value) FROM OPENJSON(@l)));
                UPDATE v2.EDI_IM_INSCRIPTION SET IMINS_ID_INSCR = NULL, IMINS_ID_DMND = NULL, IMINS_NUM_INSCRIPTION = NULL, IMINS_ETAT_TRAITEMENT = 'A', IMINS_MOTIF_REJET = NULL, IMINS_DATE_INSCRIPTION = NULL
                    WHERE IMINS_ID_IMLOT IN (SELECT CONVERT(int, value) FROM OPENJSON(@l));
                UPDATE v2.EDI_IM_LOT SET IMLOT_ETAT_TRAITEMENT = 'A', IMLOT_ID_UTLST = NULL, IMLOT_ID_DMND = NULL, IMLOT_NUMERO_FACTURE = NULL WHERE IMLOT_ID_IMLOT IN (SELECT CONVERT(int, value) FROM OPENJSON(@l));
                """, ("@l", ids));
            foreach (var lot in lots)
            {
                var numero = T(lot, "IMLOT_NUMERO_EDI");
                var recues = await LireAsync(v2, """
                    SELECT i.*, d.*, m.IMREJ_LIBELLE, (SELECT MAX(IMORI_ID_ADRBS) FROM dbo.EDI_IM_ORIGINE WHERE IMORI_ID_IMINS = i.IMINS_ID_IMINS) AS ADRESSE_RECUE FROM dbo.EDI_IM_INSCRIPTION AS i JOIN dbo.EDI_IM_DEBITEUR AS d ON d.IMDEB_ID_IMINS = i.IMINS_ID_IMINS AND d.IMDEB_NUM_ORDRE = 1
                    LEFT JOIN dbo.EDI_IM_MOTIF_REJET AS m ON m.IMREJ_VALEUR = TRY_CONVERT(numeric(18, 0), i.IMINS_MOTIF_REJET) WHERE i.IMINS_ID_IMLOT = @l ORDER BY i.IMINS_ID_IMINS
                    """, ("@l", lot["IMLOT_ID_IMLOT"]));
                if (recu is { } r3)
                {
                    lot["IMLOT_ID_IMLOT"] = r3.Lots[numero];
                    foreach (var i in recues)
                    {
                        var neuve = r3.Inscriptions[T(i, "IMINS_NUMERO_EDI")];
                        // L'agent avait garde l'adresse recue : c'est celle que la V3 vient d'ecrire. Une autre, choisie chez l'entreprise, garde son identifiant.
                        if (Equals(i["IMDEB_ID_ADRBS"], i["ADRESSE_RECUE"])) i["IMDEB_ID_ADRBS"] = neuve.Adresse;
                        i["IMINS_ID_IMINS"] = neuve.Id;
                    }
                }
                foreach (var i in recues)
                {
                    var id = "I" + T(i, "IMINS_ID_IMINS");
                    var accepte = T(i, "IMINS_ETAT_TRAITEMENT") == "V";
                    parType[$"{T(i, "IMINS_TYPE_INSCRIPTION")} {(accepte ? "acceptée" : "rejetée")}"] = parType.GetValueOrDefault($"{T(i, "IMINS_TYPE_INSCRIPTION")} {(accepte ? "acceptée" : "rejetée")}") + 1;
                    var saisie = new Dictionary<string, string>(StringComparer.Ordinal) { ["Décision › Décision"] = accepte ? "Acceptée" : "Rejetée", ["Décision › Publiable"] = Vrai(i["IMINS_COMMENTAIRE_PUBLIABLE"]) ? "oui" : "" };
                    if (T(i, "IMINS_TEXTE_COMMENTAIRE") is { Length: > 0 } commentaire) (saisie["Décision › Commentaire"], saisie["Décision › Date du commentaire"]) = (commentaire, Jour(i["IMINS_DATE_COMMENTAIRE"]));
                    if (!accepte) saisie["Décision › Motif de rejet"] = T(i, "IMINS_MOTIF_REJET");
                    else
                    {
                        // L'entreprise que l'agent avait retenue est-elle dans celles que l'ecran propose ? Prise dans la liste si oui.
                        var fiche = await http.GetFromJsonAsync<FicheEcran>(RoutesEcransGeneres.FichePour(bases.Greffe, "PROC_INS_M", id), json);
                        var proposees = fiche!.Sections.Single(s => s.Titre == "Entreprises trouvées").Champs[0].Lignes;
                        cherchees++;
                        string? choix = null;
                        foreach (var p in proposees)
                            if ((await LireAsync(v3, p[0][0] == 'D' ? "SELECT IdIdentite AS E FROM rcs.Dossier WHERE Id = @x" : "SELECT IdIdentite AS E FROM rcs.NonInscrit WHERE Id = @x", ("@x", int.Parse(p[0][1..], CultureInfo.InvariantCulture)))).FirstOrDefault()?["E"] is int e
                                && Equals(e, i["IMDEB_ID_RPRTR"])) { choix = p[0]; break; }
                        if (choix is not null) trouvees++;
                        saisie["Débiteur › Entreprise retenue"] = choix ?? "E" + T(i, "IMDEB_ID_RPRTR");
                        saisie["Débiteur › Adresse retenue"] = T(i, "IMDEB_ID_ADRBS");
                        foreach (var (champ, colonne) in new[] { ("SIREN", "NUM_SIREN"), ("Civilité", "CIVILITE"), ("Dénomination", "DENOMINATION"), ("Désignation", "DESIGNATION"), ("Patronyme", "PATRONYME"), ("Prénoms", "PRENOMS"),
                                     ("Nom d'usage", "NOM_CONJOINT"), ("Forme juridique", "FORME_JURIDIQUE_UTI"), ("Activité", "ACTIVITE") })
                            saisie["Débiteur › " + champ] = T(i, "IMDEB_" + colonne);
                    }
                    if (await Jouer("Enregistrer la décision", [id], saisie) is { Fait: false } r) { refus++; sortie.WriteLine($"  REFUS {numero} {T(i, "IMINS_NUMERO_EDI")} : {r.Message}"); }
                }
                var valide = await Jouer("Valider le lot dans RIG", ["L" + T(lot, "IMLOT_ID_IMLOT")]);
                if (!valide.Fait) { refus++; sortie.WriteLine($"  REFUS validation {numero} : {valide.Message}"); continue; }
                foreach (var i in recues)
                {
                    var neuve = (await LireAsync(v3, "SELECT IMINS_ID_DMND, IMINS_DATE_INSCRIPTION FROM v2.EDI_IM_INSCRIPTION WHERE IMINS_ID_IMINS = @i", ("@i", i["IMINS_ID_IMINS"]))).Single();
                    Noter("inscriptions", await ComparerDemandeAsync(v2, v3, (int)i["IMINS_ID_DMND"]!, (int)neuve["IMINS_ID_DMND"]!, ((DateTime)i["IMINS_DATE_INSCRIPTION"]!).Date, ((DateTime)neuve["IMINS_DATE_INSCRIPTION"]!).Date,
                        $"{numero}/{T(i, "IMINS_NUMERO_EDI")}", sortie, parColonne));
                }
                const string validation = "SELECT TOP (1) DMND_ID_DMND FROM {0}.DEMANDE WHERE DMND_CODE_PROSS = 'INS_M' AND DMND_LES_NUMEROS = @l AND DMND_NOM LIKE 'Validation%' ORDER BY DMND_ID_DMND DESC";
                if ((await LireAsync(v2, string.Format(CultureInfo.InvariantCulture, validation, "dbo"), ("@l", numero))).FirstOrDefault()?["DMND_ID_DMND"] is int globaleV2)
                    Noter("validations", await ComparerDemandeAsync(v2, v3, globaleV2, (int)(await LireAsync(v3, string.Format(CultureInfo.InvariantCulture, validation, "v2"), ("@l", numero))).Single()["DMND_ID_DMND"]!,
                        DateTime.MinValue, DateTime.MinValue, $"validation {numero}", sortie, parColonne));
            }
            var facture = await Jouer("Facturer les lots", [.. lots.Select(l => "L" + T(l, "IMLOT_ID_IMLOT"))]);
            if (!facture.Fait) { refus++; sortie.WriteLine($"  REFUS facturation {facturation} : {facture.Message}"); continue; }
            var demande = (int)(await LireAsync(v3, "SELECT IMLOT_ID_DMND FROM v2.EDI_IM_LOT WHERE IMLOT_ID_IMLOT = @l", ("@l", lots[0]["IMLOT_ID_IMLOT"]))).Single()["IMLOT_ID_DMND"]!;
            Noter("facturations", await ComparerDemandeAsync(v2, v3, facturation, demande, DateTime.MinValue, DateTime.MinValue, $"facture {facturation}", sortie, parColonne));
        }
        sortie.WriteLine($"{tirees.Count} facturations rejouees, {refus} refus de la V3 ; {string.Join(", ", parType.Select(t => $"{t.Value} {t.Key}"))}.");
        foreach (var (genre, (total, identiques)) in bilan) sortie.WriteLine($"  {genre} : {identiques} identiques sur {total}");
        sortie.WriteLine($"  non comparees (reprises depuis dans RIG v2) : {reprises}");
        sortie.WriteLine($"  lignes comparees : {string.Join(", ", _comparees.Where(c => c.Value > 0).Select(c => $"{c.Key} {c.Value}"))}");
        sortie.WriteLine($"  entreprise de l'agent dans la liste proposee : {trouvees} sur {cherchees}");
        foreach (var (colonne, n) in parColonne.OrderByDescending(p => p.Value)) sortie.WriteLine($"  {n,5} {colonne}");
        return refus > 0 ? 1 : parColonne.Count > 0 ? 4 : 0;
    }
}
