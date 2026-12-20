using System.Globalization;
using Microsoft.Data.SqlClient;
using RigV3.Contrats.EcransGeneres;

namespace RigV3.Serveur.Socle.Editions;

/// <summary>
/// LE BORDEREAU DE NUMERISATION CDCA_2_IMP (19 470 demandes depuis 2025 dans RIG_DEV), fabrique par la V3 depuis sa base (lot 4 du plan-e9308773,
/// 19/12/2026). RIG v2 le pose a la validation d'un depot des comptes annuels quand le reglage DCA_IMP_BNUM vaut 1 (PROC_DCA.cs:1140-1158) : une
/// edition « DEPOT-ACTE » par exercice depose (processus CDCA) et une « DEPOT-MAND » (CDCA_LOT2). Son service d'edition la fabrique par le greffon
/// BORDEREAU (RigEditionLot2\Generation\PlugIn_G_BORDEREAU.cs) : la maquette .docx de la GED (MAQUETTE.MQTT_NUM_DOCUMENT de CDCA_2_IMP, une zone
/// « BordereauToEdit ») fusionnee par Aspose (_GenererBordereauNumerisation, _GetDataBordereau) :
///   - DEPOT-ACTE : un bordereau par acte depose du depot (ACTE_DEPOSE par ACTDP_NUM_ORDRE) mis bout a bout ; la piece = sa description et le
///     libelle de son abrege ; le DataMatrix « AB|G-{greffe}/T-DEPOT-ACTE/I-{ACTDP_ID_ACDPS} » ;
///   - DEPOT-MAND : un bordereau, piece « Bordereau du mandataire » / « Dépôt mandataire », DataMatrix « AB|G-{greffe}/T-DEPOT-MAND/I-{depot} » ;
///   - les champs communs : greffe (PARAM_EDITIONS : ville en majuscules, nom, « de » + nom ; CODE_GREFFE : les trois lignes de pied de page),
///     depot (numero, date, depot annule et remplace, publicite restreinte), dossier (gestion, SIREN, registre selon le type RCS, designation,
///     forme juridique, prenom et patronyme de l'entreprise, adresse complete de l'etablissement referent et son pays), exercice (cloture),
///     premier evenement RCS de l'action du depot, « Reçu par voie électronique » si un DEMAT_DCA porte la demande, image du sceau (reglage
///     KBIS_WEB_SIGNATURE : SCEAU, SCEAU_SEUL ou SIGNATURE de ELEMENT_FUSION).
/// La V3 lit les memes entites dans sa base (v2.DEMANDE, rec.ActionRegistre, v2.DEPOT_RCS, v2.ACTE_DEPOSE, v2.ABREGE_PIECE, v2.EXERCICE,
/// v2.EVENEMENT_RCS, rec.DossierRcs, v2.INSCRIT_PM / INSCRIT_PP, rec.Entreprise, v2.ETABLISSEMENT, rec.Adresse, v2.DEMAT_DCA) et fusionne la meme
/// maquette (<see cref="FusionDocx"/>, DataMatrix par <see cref="DataMatrix"/>). Banc : tests\EditionsCheck\DocumentsWord.cs.
/// NON REPRIS (null, RIG v2 reste necessaire) : le bordereau « ARRIVEE » d'une demande dematerialisee (aucune demande depuis 2025 dans RIG_DEV).
/// </summary>
public static class BordereauNumerisation
{
    public const string Maquette = "CDCA_2_IMP";

    /// <summary>Les donnees d'un bordereau : les champs de « BordereauToEdit » et la valeur du DataMatrix.</summary>
    public sealed record Bordereau(IReadOnlyDictionary<string, string> Champs, string DataMatrix);

    /// <summary>La demande et le type de document (DMNED_TYPE_DOCUMENT) d'une edition CDCA_2_IMP de la base V3.</summary>
    private static async Task<(int IdDemande, string Type)?> EditionAsync(SqlConnection cn, int idEdition, CancellationToken ct)
    {
        var e = await FluxModelesHtml.LigneAsync(cn, """
            SELECT DMNED_ID_DMND, ISNULL(DMNED_TYPE_DOCUMENT, '') AS TypeDocument FROM v2.DEMANDE_EDITION
            WHERE DMNED_ID_DMNED = @id AND DMNED_CODE_MAQUETTE = @m AND DMNED_ID_DMND IS NOT NULL
            """, ct, ("@id", idEdition), ("@m", Maquette));
        return e is null ? null : ((int)e["DMNED_ID_DMND"]!, ((string)e["TypeDocument"]!).Trim());
    }

    /// <summary>Les bordereaux « <paramref name="type"/> » (DEPOT-ACTE ou DEPOT-MAND) du depot de la demande <paramref name="idDemande"/>.</summary>
    public static async Task<IReadOnlyList<Bordereau>?> BordereauxAsync(SqlConnection cn, int idDemande, string type, CancellationToken ct)
    {
        if (type is not ("DEPOT-ACTE" or "DEPOT-MAND")) return null;
        var e = await FluxModelesHtml.LigneAsync(cn, """
            SELECT d.DMND_ID_DMND, d.DMND_ID_DSRCS, a.IdDepot, a.IdDossier
            FROM v2.DEMANDE AS d LEFT JOIN rec.ActionRegistre AS a ON a.Id = d.DMND_ID_ACTRC
            WHERE d.DMND_ID_DMND = @id
            """, ct, ("@id", idDemande));
        if (e is null || e["IdDepot"] is not int idDepot) return null;
        var idDossier = e["DMND_ID_DSRCS"] as int? ?? e["IdDossier"] as int?;
        if (idDossier is null) return null;
        var commun = await ChampsCommunsAsync(cn, idDemande, idDepot, idDossier.Value, ct);
        if (commun is null) return null;
        var greffe = await GreffeEditions.CodeGreffeAsync(cn, ct);
        var bordereaux = new List<Bordereau>();
        if (type == "DEPOT-MAND")
        {
            var champs = new Dictionary<string, string>(commun, StringComparer.OrdinalIgnoreCase)
            {
                ["DescriptionPiece"] = "Bordereau du mandataire",
                ["AbregePiece"] = "Dépôt mandataire",
            };
            var dm = $"AB|G-{greffe}/T-{type}/I-{idDepot.ToString(CultureInfo.InvariantCulture)}";
            champs["DatamatrixIDValeur"] = dm;
            bordereaux.Add(new Bordereau(champs, dm));
            return bordereaux;
        }
        await using var cmd = new SqlCommand("""
            SELECT a.ACTDP_ID_ACDPS, ISNULL(a.ACTDP_DESCRIPTION, ''), ISNULL(p.R_ABREGEPIEC_DEVELOPPE_EDIT, '')
            FROM v2.ACTE_DEPOSE AS a LEFT JOIN v2.ABREGE_PIECE AS p ON p.R_ABREGEPIEC_VALEUR = a.ACTDP_ABREGE_PIECE
            WHERE a.ACTDP_ID_DPTRC = @d ORDER BY a.ACTDP_NUM_ORDRE
            """, cn);
        cmd.Parameters.AddWithValue("@d", idDepot);
        await using var r = await cmd.ExecuteReaderAsync(ct);
        while (await r.ReadAsync(ct))
        {
            var dm = $"AB|G-{greffe}/T-{type}/I-{r.GetInt32(0).ToString(CultureInfo.InvariantCulture)}";
            bordereaux.Add(new Bordereau(new Dictionary<string, string>(commun, StringComparer.OrdinalIgnoreCase)
            {
                ["DescriptionPiece"] = r.GetString(1),
                ["AbregePiece"] = r.GetString(2),
                ["DatamatrixIDValeur"] = dm,
            }, dm));
        }
        // RIG v2 leve « Aucun bordereau n'a été généré » sur un depot sans acte (_GenererBordereauNumerisation) : pas de document.
        return bordereaux.Count == 0 ? null : bordereaux;
    }

    /// <summary>Le document Word de l'edition <paramref name="idEdition"/> : la maquette CDCA_2_IMP de la base V3 fusionnee avec chaque bordereau ;
    /// null si la V3 ne le fabrique pas.</summary>
    public static async Task<byte[]?> DocxAsync(SqlConnection cn, int idEdition, CancellationToken ct)
        => await EditionAsync(cn, idEdition, ct) is { } e ? await DocxAsync(cn, e.IdDemande, e.Type, ct) : null;

    /// <summary>Le document Word des bordereaux « <paramref name="type"/> » de la demande <paramref name="idDemande"/>.</summary>
    public static async Task<byte[]?> DocxAsync(SqlConnection cn, int idDemande, string type, CancellationToken ct)
    {
        if (await BordereauxAsync(cn, idDemande, type, ct) is not { } bordereaux || await MaquetteAsync(cn, ct) is not { } maquette) return null;
        var sceau = await SceauAsync(cn, ct);
        var copies = bordereaux.Select(b =>
        {
            var enr = new FusionDocx.Donnees();
            foreach (var (k, v) in b.Champs) enr.Avec(k, v);
            enr.Avec("DatamatrixID", new FusionDocx.Image(DataMatrix.Png(b.DataMatrix), "png", 142, 142));
            enr.Avec("Sceau", sceau);
            return new FusionDocx.Donnees().Avec("NomGreffe", b.Champs["NomGreffe"]).Avec("AdresseGreffe", b.Champs["AdresseGreffe"])
                .Zone("BordereauToEdit", [enr]);
        }).ToList();
        return FusionDocx.FusionnerCopies(maquette, copies);
    }

    /// <summary>« Visualiser » d'un bordereau que RIG v2 n'a pas produit (MaquettesV3.DocumentEditionAsync).</summary>
    public static async Task<DocumentEdition?> DocumentAsync(SqlConnection cn, int idEdition, CancellationToken ct)
    {
        var libelle = await FluxModelesHtml.LigneAsync(cn, """
            SELECT ISNULL(DMNED_LIBELLE_DOCUMENT, '') AS Libelle FROM v2.DEMANDE_EDITION
            WHERE DMNED_ID_DMNED = @id AND DMNED_CODE_MAQUETTE = @m AND DMNED_NUM_DOCUMENT_EDITION IS NULL
            """, ct, ("@id", idEdition), ("@m", Maquette));
        if (libelle is null || await DocxAsync(cn, idEdition, ct) is not { } docx) return null;
        var nom = MoteurModelesHtml.NomFichier(((string)libelle["Libelle"]!).Trim() is { Length: > 0 } l ? l : "Bordereau de numérisation");
        return new DocumentEdition(Path.ChangeExtension(nom, ".docx"), null, docx);
    }

    /// <summary>Parmi <paramref name="ids"/>, les bordereaux non produits que la V3 fabrique (MaquettesV3.FabricablesAsync) : une seule requete qui
    /// teste la PRESENCE de ce dont <see cref="DocxAsync(SqlConnection, int, CancellationToken)"/> a besoin pour ne pas rendre null -- la demande
    /// et l'action de son depot, le depot, le dossier, au moins un acte depose pour « DEPOT-ACTE », la maquette .docx dans la GED --, sans
    /// composer aucun champ. Elle est appelee apres la validation de chaque geste qui pose un bordereau (EditionsV2.VisualisablesAsync).</summary>
    // fix-ok: cause mesuree le 19/12/2026 (lot 11 du plan-e9308773 ; README de couverture-v2, « Ce que la repetition a trouve », point 4) --
    // cette fonction composait chaque bordereau (BordereauxAsync -> ChampsCommunsAsync -> GreffeAsync, lecture de v2.PARAM_EDITIONS.PRMED_VILLE_MAJ) :
    // sur une base sans cette colonne, l'exception levee APRES la validation de PROC_DCA « Créer » faisait repondre 500 (« Rien n'est enregistré »).
    public static async Task<IReadOnlyCollection<int>> FabricablesAsync(SqlConnection cn, IReadOnlyCollection<int> ids, CancellationToken ct)
    {
        var fabricables = new List<int>();
        if (ids.Count == 0) return fabricables;
        var marques = ids.Select((_, i) => $"@e{i}").ToArray();
        await using var cmd = new SqlCommand($"""
            SELECT de.DMNED_ID_DMNED FROM v2.DEMANDE_EDITION AS de
            JOIN v2.DEMANDE AS d ON d.DMND_ID_DMND = de.DMNED_ID_DMND
            JOIN rec.ActionRegistre AS a ON a.Id = d.DMND_ID_ACTRC
            JOIN v2.DEPOT_RCS AS p ON p.DPTRC_ID_DPTRC = a.IdDepot
            JOIN rec.DossierRcs AS ds ON ds.Id = ISNULL(d.DMND_ID_DSRCS, a.IdDossier)
            WHERE de.DMNED_ID_DMNED IN ({string.Join(", ", marques)}) AND de.DMNED_NUM_DOCUMENT_EDITION IS NULL AND de.DMNED_CODE_MAQUETTE = @m
              AND (de.DMNED_TYPE_DOCUMENT = 'DEPOT-MAND'
                   OR (de.DMNED_TYPE_DOCUMENT = 'DEPOT-ACTE' AND EXISTS (SELECT 1 FROM v2.ACTE_DEPOSE AS x WHERE x.ACTDP_ID_DPTRC = p.DPTRC_ID_DPTRC)))
              AND EXISTS (SELECT 1 FROM v2.MAQUETTE AS m JOIN v2.GED_RIG AS g ON g.GDRG_NUM_DOCUMENT = m.MQTT_NUM_DOCUMENT
                          WHERE m.MQTT_CODE_MAQUETTE = @m AND g.GDRG_FICHIER IS NOT NULL)
            """, cn);
        var n = 0;
        foreach (var id in ids) cmd.Parameters.AddWithValue(marques[n++], id);
        cmd.Parameters.AddWithValue("@m", Maquette);
        await using var r = await cmd.ExecuteReaderAsync(ct);
        while (await r.ReadAsync(ct)) fabricables.Add(r.GetInt32(0));
        return fabricables;
    }

    /// <summary>La maquette .docx de CDCA_2_IMP dans la base V3 (v2.MAQUETTE.MQTT_NUM_DOCUMENT, v2.GED_RIG) ; null sans elle.</summary>
    public static async Task<byte[]?> MaquetteAsync(SqlConnection cn, CancellationToken ct)
    {
        await using var cmd = new SqlCommand("""
            SELECT g.GDRG_FICHIER FROM v2.MAQUETTE AS m JOIN v2.GED_RIG AS g ON g.GDRG_NUM_DOCUMENT = m.MQTT_NUM_DOCUMENT WHERE m.MQTT_CODE_MAQUETTE = @m
            """, cn);
        cmd.Parameters.AddWithValue("@m", Maquette);
        if (await cmd.ExecuteScalarAsync(ct) is not byte[] fichier) return null;
        return Docx(fichier);
    }

    /// <summary>Le .docx d'un fichier de la GED : tel quel, ou la premiere entree .docx de son archive ZIP.</summary>
    internal static byte[]? Docx(byte[] fichier)
    {
        if (fichier is not [(byte)'P', (byte)'K', ..]) return null;
        using var zip = new System.IO.Compression.ZipArchive(new MemoryStream(fichier), System.IO.Compression.ZipArchiveMode.Read);
        if (zip.GetEntry("[Content_Types].xml") is not null) return fichier;
        var entree = zip.Entries.FirstOrDefault(x => x.Name.EndsWith(".docx", StringComparison.OrdinalIgnoreCase) && x.Length > 0);
        if (entree is null) return null;
        using var s = entree.Open();
        using var m = new MemoryStream();
        s.CopyTo(m);
        return m.ToArray();
    }

    /// <summary>L'image du sceau (_GetSceau) : reglage KBIS_WEB_SIGNATURE « SCEAU » seul -> SCEAU_SEUL, « SIGNATURE » seule -> SIGNATURE, sinon
    /// SCEAU ; null sans image.</summary>
    public static async Task<FusionDocx.Image?> SceauAsync(SqlConnection cn, CancellationToken ct)
    {
        var type = "SCEAU";
        if (await GreffeEditions.ReglageAsync(cn, "KBIS_WEB_SIGNATURE", ct) is { } reglage)
        {
            var v = reglage.ToUpperInvariant();
            type = v.Contains("SCEAU", StringComparison.Ordinal) && !v.Contains("SIGNATURE", StringComparison.Ordinal) ? "SCEAU_SEUL"
                 : !v.Contains("SCEAU", StringComparison.Ordinal) && v.Contains("SIGNATURE", StringComparison.Ordinal) ? "SIGNATURE" : "SCEAU";
        }
        var elements = await MoteurModelesHtml.ElementsAsync(cn, ct);
        return elements.TryGetValue(type, out var el) ? FusionDocx.Image.De(el.Octets) : null;
    }

    // ------------------------------------------------------------------------------------------------------------- LES CHAMPS COMMUNS

    private static async Task<Dictionary<string, string>?> ChampsCommunsAsync(SqlConnection cn, int idDemande, int idDepot, int idDossier,
                                                                               CancellationToken ct)
    {
        var depot = await FluxModelesHtml.LigneAsync(cn, """
            SELECT DPTRC_NUM_DEPOT, DPTRC_DATE, DPTRC_ID_EXRCC, DPTRC_NUM_DEPOT_ANNULE, ISNULL(DPTRC_DIFFUSABILITE_CONFIDENTIELLE, 0) AS Confidentielle,
                   ISNULL(DPTRC_RESULTAT_CONFIDENTIEL, 0) AS ResultatConfidentiel, ISNULL(DPTRC_PRESENTATION_SIMPLIFIEE, 0) AS Simplifiee
            FROM v2.DEPOT_RCS WHERE DPTRC_ID_DPTRC = @id
            """, ct, ("@id", idDepot));
        var dossier = await FluxModelesHtml.LigneAsync(cn, """
            SELECT ds.TypeRcs, ds.NumeroGestion, ds.Siren, en.Prenom, en.Patronyme, pm.INSPM_ID_INSPM, pm.INSPM_DENOMINATION_USAGE,
                   fj.R_FORMEJURID_LIBELLE_ECRAN AS FormeJuridique, ISNULL(fj.R_FORMEJURID_SIEGE_ETRANGER, 0) AS SiegeEtranger,
                   pp.INSPP_ID_INSPP, pp.INSPP_NOM_USAGE, pp.INSPP_PATRONYME, pp.INSPP_PRENOM_USAGE, pp.INSPP_PRENOMS_ETAT_CIVIL,
                   cv.R_CIVILITE_SEXE_MASCULIN AS Masculin, cv.R_CIVILITE_SEXE_FEMININ AS Feminin
            FROM rec.DossierRcs AS ds LEFT JOIN rec.Entreprise AS en ON en.Id = ds.IdEntreprise
            OUTER APPLY (SELECT TOP (1) * FROM v2.INSCRIT_PM AS x WHERE x.INSPM_ID_DSRCS = ds.Id) AS pm
            LEFT JOIN v2.FORME_JURIDIQUE_UTI AS fj ON fj.R_FORMEJURID_VALEUR = pm.INSPM_FORME_JURIDIQUE_UTI
            OUTER APPLY (SELECT TOP (1) * FROM v2.INSCRIT_PP AS y WHERE y.INSPP_ID_DSRCS = ds.Id) AS pp
            LEFT JOIN v2.CIVILITE AS cv ON cv.R_CIVILITE_VALEUR = pp.INSPP_CIVILITE
            WHERE ds.Id = @id
            """, ct, ("@id", idDossier));
        if (depot is null || dossier is null) return null;
        var g = await GreffeAsync(cn, ct);
        string T(Dictionary<string, object?> l, string c) => FluxModelesHtml.Texte(l[c]);
        static string Date(object? v) => v is DateTime d ? d.ToString("dd/MM/yyyy", FluxModelesHtml.Fr) : "";

        var champs = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            ["AdresseGreffe"] = g.Pied,
            ["NomGreffe"] = g.VilleMaj,
            ["NumDepot"] = T(depot, "DPTRC_NUM_DEPOT"),
            ["NumGestion"] = T(dossier, "NumeroGestion"),
            ["NumSiren"] = SirenFormate(T(dossier, "Siren")),
            ["RCSVille"] = " RCS " + g.NomMin,
            ["DateDepot"] = Date(depot["DPTRC_DATE"]),
            ["DeNomMin"] = g.DeNomMin,
            ["Prenoms"] = T(dossier, "Prenom"),
            ["NomUsage"] = T(dossier, "Patronyme"),
            ["DescriptionPiece"] = "",
            ["AbregePiece"] = "",
        };
        // DossierRCS.DesignationSansCivilite : la denomination de l'inscrit PM, sinon « nom prénom né(e) nom de naissance » de l'inscrit PP.
        var pm = dossier["INSPM_ID_INSPM"] is int;
        if (pm)
        {
            champs["DenominationPersonne"] = T(dossier, "INSPM_DENOMINATION_USAGE");
            champs["FormeJuridique"] = T(dossier, "FormeJuridique");
        }
        else if (dossier["INSPP_ID_INSPP"] is int)
        {
            var usage = dossier["INSPP_NOM_USAGE"] as string ?? T(dossier, "INSPP_PATRONYME");
            var naissance = dossier["INSPP_PATRONYME"] as string ?? T(dossier, "INSPP_NOM_USAGE");
            var prenom = dossier["INSPP_PRENOM_USAGE"] as string ?? T(dossier, "INSPP_PRENOMS_ETAT_CIVIL");
            var ne = dossier["Masculin"] is true ? " né " : dossier["Feminin"] is true ? " née " : " né(e) ";
            champs["DenominationPersonne"] = (usage + " " + prenom + (naissance != usage ? ne + naissance : "")).Trim();
        }
        else champs["DenominationPersonne"] = "";

        // L'etablissement referent (DossierRCS.EtablissementReferent) et son adresse complete sur une ligne, suivie du pays.
        var typeRcs = T(dossier, "TypeRcs").Trim();
        var type1 = typeRcs == "AC" || (typeRcs.Length > 1 && typeRcs[1] == '1');
        var siege = typeRcs != "AC" && pm && type1 && dossier["SiegeEtranger"] is not true;
        var adresse = await FluxModelesHtml.LigneAsync(cn, siege
            ? "SELECT TOP (1) ETBLS_ID_ADRBS FROM v2.ETABLISSEMENT WHERE ETBLS_TYPE_ADRESSE IN ('SPM', 'HRM') AND ETBLS_SUPPRIME = 0 AND ETBLS_ID_DSRCS = @id"
            : """
              SELECT TOP (1) ETBLS_ID_ADRBS FROM v2.ETABLISSEMENT
              WHERE ETBLS_TYPE_ADRESSE IN ('EPP', 'EPM', 'ESM', 'APA', 'EC', 'SPM') AND ETBLS_SUPPRIME = 0
                AND (ETBLS_CODE_GREFFE IS NULL OR ETBLS_CODE_GREFFE = (SELECT TOP (1) CODE_GREFFE_POURADRESSE FROM v2.INFO_GREFFE)) AND ETBLS_ID_DSRCS = @id
              ORDER BY CASE WHEN ETBLS_TYPE_ADRESSE IN ('EPP', 'EPM', 'ESM', 'APA') THEN 1 WHEN ETBLS_TYPE_ADRESSE = 'EC' THEN 2 ELSE 3 END, ETBLS_NUM_ORDRE
              """, ct, ("@id", idDossier));
        if (adresse?["ETBLS_ID_ADRBS"] is int idAdresse && await AdresseCompleteAsync(cn, idAdresse, ct) is { } complete) champs["Adresse"] = complete;

        var annule = T(depot, "DPTRC_NUM_DEPOT_ANNULE");
        if (annule.Length > 0)
        {
            var dateAnnule = await FluxModelesHtml.LigneAsync(cn, "SELECT TOP (1) DPTRC_DATE FROM v2.DEPOT_RCS WHERE DPTRC_NUM_DEPOT = @n", ct, ("@n", annule));
            champs["AnnuleRemplace"] = "{Ce dépôt annule et remplace le dépôt N° " + annule + " du " + Date(dateAnnule?["DPTRC_DATE"]) + " .}";
        }
        else champs["AnnuleRemplace"] = "";
        champs["DateCloture"] = depot["DPTRC_ID_EXRCC"] is int idExercice
            ? Date((await FluxModelesHtml.LigneAsync(cn, "SELECT EXRCC_DATE_CLOTURE FROM v2.EXERCICE WHERE EXRCC_ID_EXRCC = @id", ct, ("@id", idExercice)))?["EXRCC_DATE_CLOTURE"])
            : "";
        // depot.ActionRCS.EvenementsRcs.First() : l'action RCS du depot (ACTRC_ID_DPTRC), son premier evenement (EVNRC_NUM_ORDRE).
        var evenement = await FluxModelesHtml.LigneAsync(cn, """
            SELECT TOP (1) e.EVNRC_CODE_EVENEMENT_RCS FROM v2.EVENEMENT_RCS AS e
            WHERE e.EVNRC_ID_ACTRC = (SELECT TOP (1) a.Id FROM rec.ActionRegistre AS a WHERE a.IdDepot = @d)
            ORDER BY e.EVNRC_NUM_ORDRE
            """, ct, ("@d", idDepot));
        champs["CodeEvenementRCS"] = FluxModelesHtml.Texte(evenement?["EVNRC_CODE_EVENEMENT_RCS"]);
        champs["TexteDiffusion"] = depot["Confidentielle"] is true || depot["ResultatConfidentiel"] is true
            ? "Selon votre déclaration ce dépôt de comptes annuels aura une publicité restreinte en application de l'article L.232-25 du code de commerce."
            : depot["Simplifiee"] is true
                ? "Selon votre déclaration ce dépôt de comptes annuels aura une publicité restreinte en application de l'article L.232-25 alinéa 3 du code de commerce."
                : "";
        champs["LibelleRegistre"] = typeRcs switch
        {
            "I1" or "I2" => "registre spécial des entrepreneurs individuels à responsabilité limitée",
            "AC" => "registre spécial des agents commerciaux",
            "A1" or "A2" => "registre du commerce et des sociétés de l'entreprise",
            _ => "registre du commerce et des sociétés de la société",
        };
        var demat = await FluxModelesHtml.LigneAsync(cn, "SELECT TOP (1) DMTDCA_ID_DMTDCA FROM v2.DEMAT_DCA WHERE DMTDCA_ID_DMND = @d", ct, ("@d", idDemande));
        champs["RecuElectronique"] = demat is not null ? "Reçu par voie électronique" : "";
        return champs;
    }

    private sealed record Greffe(string VilleMaj, string NomMin, string DeNomMin, string Pied);

    /// <summary>RigGreffe.ParamEdition (PARAM_EDITIONS) et le pied de page de CODE_GREFFE du greffe des editions (INFO_GREFFE.CODE_GREFFE), « \n »
    /// entre ses trois lignes.</summary>
    private static async Task<Greffe> GreffeAsync(SqlConnection cn, CancellationToken ct)
    {
        var p = await FluxModelesHtml.LigneAsync(cn, "SELECT TOP (1) PRMED_VILLE_MAJ, PRMED_NOM_MIN, PRMED_DE_NOM_MIN FROM v2.PARAM_EDITIONS", ct);
        var code = await GreffeEditions.CodeGreffeAsync(cn, ct);
        var c = await FluxModelesHtml.LigneAsync(cn, """
            SELECT R_CODEGREFFE_LIGNE1_PIED_PAGE_DENOMINATION AS L1, R_CODEGREFFE_LIGNE2_PIED_PAGE_NOM_RCS_NUM_SIREN AS L2,
                   R_CODEGREFFE_LIGNE3_PIED_PAGE_TELEPHONE_SITE_INFOGREFFE AS L3
            FROM v2.CODE_GREFFE WHERE R_CODEGREFFE_VALEUR = @c
            """, ct, ("@c", code));
        string V(Dictionary<string, object?>? l, string col) => l is null ? "" : FluxModelesHtml.Texte(l[col]);
        return new Greffe(V(p, "PRMED_VILLE_MAJ"), V(p, "PRMED_NOM_MIN"), V(p, "PRMED_DE_NOM_MIN"), V(c, "L1") + "\n" + V(c, "L2") + "\n" + V(c, "L3"));
    }

    /// <summary>Siren.Format (RigMetier\Numerotation\Siren.cs:39-58) : les chiffres seuls, groupes par trois.</summary>
    internal static string SirenFormate(string siren)
    {
        var t = new string([.. siren.Where(char.IsAsciiDigit)]);
        return t.Length <= 3 ? t
             : t.Length <= 6 ? t[..3] + " " + t[3..]
             : t.Length < 9 ? t[..3] + " " + t[3..6] + " " + t[6..]
             : t[..3] + " " + t[3..6] + " " + t[6..9];
    }

    /// <summary>AdresseBase.AdresseComplete (ReturnAdresseCompleteMinouMaj(1, false), RigMetier\ADRESSE\AdresseBase.cs:918-1000) suivie d'une espace
    /// et du libelle du pays (PAYS.Libelle, France comprise) ; null si l'adresse n'existe pas.</summary>
    internal static async Task<string?> AdresseCompleteAsync(SqlConnection cn, int id, CancellationToken ct)
    {
        var a = await FluxModelesHtml.LigneAsync(cn, """
            SELECT ad.*, tv.R_TYPEVOIE_LIBELLE_ECRAN AS LibelleVoie, py.R_PAYS_LIBELLE_ECRAN AS LibellePays
            FROM rec.Adresse AS ad LEFT JOIN v2.TYPE_VOIE AS tv ON tv.R_TYPEVOIE_VALEUR = ad.TypeVoie LEFT JOIN v2.PAYS AS py ON py.R_PAYS_VALEUR = ad.Pays
            WHERE ad.Id = @id
            """, ct, ("@id", id));
        if (a is null) return null;
        string V(string c) => FluxModelesHtml.Texte(a[c]);
        var retour = "";
        var special = V("TypeSpecial") switch { "T" => "Toque", "C" => "Case", "B" => "Boîte Greffe", "O" => "Boîte Ordre", _ => "" };
        if (special != "") retour += (special + (V("ValeurSpecial") != "" ? " n° " + V("ValeurSpecial") : "")).Trim() + " ";
        if (V("PreAdresse") != "") retour += V("PreAdresse") + " ";
        var temp = (V("NumeroVoie") != "" ? V("NumeroVoie") + " " : "") + (V("ComplementNumero") != "" ? V("ComplementNumero") + " " : "")
                   + (V("LibelleVoie") != "" ? V("LibelleVoie") + " " : "") + V("NomVoie");
        if (temp != "") retour += temp.Trim() + " ";
        temp = (V("BoitePostale") != "" ? "BP " + V("BoitePostale") + " " : "") + V("SuiteAdresse");
        if (temp != "") retour += temp.Trim() + " ";
        temp = (V("CodePostal") != "" ? V("CodePostal") + " " : "") + (V("Localite") != "" ? V("Localite") + " " : "") + (V("Cedex") != "" ? "CEDEX " : "")
               + (V("Cedex") != "." ? V("Cedex") + " " : "");
        if (temp != "") retour += temp.Trim() + " ";
        if (V("Pays") is not ("" or "FRA")) retour += V("LibellePays");
        retour = retour.Trim();
        while (retour.Contains("  ", StringComparison.Ordinal)) retour = retour.Replace("  ", " ", StringComparison.Ordinal);
        return retour + " " + V("LibellePays");
    }
}
