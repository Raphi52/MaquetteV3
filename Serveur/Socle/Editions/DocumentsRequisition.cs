using System.Globalization;
using System.Text.RegularExpressions;
using Microsoft.Data.SqlClient;
using RigV3.Serveur.Socle.EcransGeneres;

namespace RigV3.Serveur.Socle.Editions;

/// <summary>
/// LES DOCUMENTS D'UNE REQUISITION (processus REQUI ; lot 12 du plan-9ec7f16d, 23/12/2026) : des editions « lot 1 » (<see cref="ModelesLotUn"/>), chacune avec son propre
/// processus du moteur C++, celui de son code (LigneEdition.CodeProc : « ACNF_1_IMP » -> ACNF). Leurs etapes, operations et zones ne sont pas dans les sources mais
/// dans la base (M_ETAPE, M_OPERATION, M_ULT : « RigV3.Repetition modele-processus --codes ACNF »), leurs regles dans Source\VB6\Bin Ult\ULT_*.cls :
///   - ACNF_1_IMP, le certificat de non-faillite : l'identite et l'adresse du dossier (ULT_7IDENTPP, ULT_7ADRCNF), la date que la commande porte (pseudo-variable DATE_CERTIFICAT) ;
///   - EFORMA1_3_IMP, la lettre d'envoi : les references, l'interlocuteur, la politesse, comme les lettres de reclamation (FluxReclamations.cs) ;
///   - LDAS_1_IMP, la liste des depots d'actes du dossier, evenements compris (ULT_TRIACT les range par date de depot) ;
///   - DASL_1_IMP, le bordereau des actes commandes (ULT_CLGED : ceux de la pseudo-variable ACTES, que RIG v2 recopie sur la ligne d'edition) ;
///   - CDAS_1_IMP, le certificat de depot d'actes (ULT_7LABELRS, ULT_IDENTPERS, ULT_0EVNRCS) ;
///   - 7CNO_2_IMP et 7CNO_3_IMP, les certificats de non-opposition a une reduction de capital ou a une fusion (ULT_7CNOINFOS.cs).
/// </summary>
internal static partial class FluxEditionsRcs
{
    /// <summary>Les donnees d'un document de requisition ; faux : une de ses entites manque, ou la V3 ne reprend pas ce processus.</summary>
    private static async Task<bool> RequisitionAsync(FluxXml flux, SqlConnection cn, ModelesLotUn.Edition e, string processus, Dictionary<string, object?> d, DateTime maintenant, CancellationToken ct)
    {
        var dossier = await DossierAsync(cn, d["IdDossier"] as int?, ct);
        var g = await GreffeAsync(cn, ct);
        var dest = await DestinataireLotUnAsync(cn, e, ct);
        switch (processus)
        {
            case "ACNF" when dossier is not null:
                var identite = flux.Etape("Identité", false);
                await IdentiteDuDossierAsync(identite, cn, dossier, g, ct);
                identite.Operation("références client").Ult("adresse destinataire", (dest is not null ? FluxModelesHtml.Texte(dest["Bloc"]) : e.Designation + "|" + e.BlocAdresse).Replace("\r\n", "|", StringComparison.Ordinal));
                flux.Etape("édition Non Inscrit", false).Operation("édition Non Inscrit").Ult("date certificat", await VariableDeLaDemandeAsync(cn, e.IdDemande, "DATE_CERTIFICAT", ct));
                break;
            case "EFORMA1":
                await ReferencesLotUnAsync(flux, cn, e, d, dossier, dest, g, ct);
                await PolitesseLotUnAsync(flux, cn, dest, ct);
                break;
            case "LDAS" when dossier is not null:
                await ListeDesDepotsAsync(flux, cn, dossier, ct);
                break;
            case "DASL":
                await ReferencesLotUnAsync(flux, cn, e, d, dossier, dest, g, ct, bordereau: true);
                if (!await ActesCommandesAsync(flux, cn, e, ct)) return false;
                break;
            case "CDAS" when dossier is not null:
                if (!await CertificatDesActesAsync(flux, cn, d, dossier, dest, e, g, ct)) return false;
                break;
            case "7CNO" when dossier is not null:
                await IdentiteDuDossierAsync(flux.Etape("Informations Dossier", false), cn, dossier, g, ct);
                await NonOppositionAsync(flux, cn, e, dossier, dest, maintenant, ct);
                break;
            default: return false;
        }
        await AdresseLotUnAsync(flux, cn, g, false, ct);
        return true;
    }

    /// <summary>L'operation « références dossier » : le SIREN et sa ville, le numero de gestion, la personne morale ou physique, son adresse.</summary>
    private static async Task IdentiteDuDossierAsync(FluxXml.Noeud etape, SqlConnection cn, Dossier dossier, Greffe g, CancellationToken ct)
    {
        var siren = SirenFormate(dossier.Siren) is { Length: > 0 } sf ? sf : dossier.Siren;
        // ULT_7GRF2S : le registre du dossier, puis la ville du greffe.
        var registre = dossier.TypeRcs switch { "I1" or "I2" => "RSEIRL ", "AC" => "RSAC ", _ => "RCS " };
        var pp = dossier.Pp ? await FluxModelesHtml.LigneAsync(cn, """
            SELECT TOP (1) c.LibelleDeveloppe AS Civilite, i.NomUsage AS Nom, i.Prenoms, i.Patronyme
            FROM rcs.InscritPhysique AS i LEFT JOIN ref.Civilite AS c ON c.Code = i.Civilite WHERE i.IdDossier = @d
            """, ct, ("@d", dossier.Id)) : null;
        string P(string c) => FluxModelesHtml.Texte(pp?[c]).Trim();
        // ULT_7IDENTPP : le nom d'usage, puis « né(e) » et le patronyme quand ils different.
        var identite = pp is null ? "" : $"{Capitale(P("Civilite"))} {P("Nom")} {P("Prenoms")}" + (P("Patronyme") == P("Nom") ? "" : $" né(e) {P("Patronyme")}");
        etape.Operation("références dossier").Ult("N° SIREN", siren).Ult("RCS_VILLE", siren.Length > 0 ? registre + g.Ville : "").Ult("N° de gestion", dossier.NumeroGestion)
            .Ult("PM dénomination d'usage", dossier.Denomination).Ult("Identité d'une PP", identite).Ult("adresse ligne", await AdresseDuCertificatAsync(cn, dossier, g, ct))
            .Ult("adresse", await AdresseEtiquetteAsync(cn, dossier.Id, "ETBLS_SUPPRIME = 0 AND ISNULL(ETBLS_TYPE_ADRESSE, '') NOT IN ('ASM', 'AHRM')", true, ct));
    }

    /// <summary>
    /// ULT_7ADRCNF : l'adresse sur une ligne. Un dossier principal ou d'agent commercial : son siege (SPM), son etablissement (EPP) ou l'adresse de l'agent (APA) ; celui d'une societe dont
    /// le siege est a l'etranger : son etablissement principal (EPM). Un dossier secondaire : le siege hors ressort (HRM, HRP), puis l'etablissement secondaire du greffe (ESM), a defaut
    /// le premier etablissement complementaire (EC).
    /// </summary>
    private static async Task<string> AdresseDuCertificatAsync(SqlConnection cn, Dossier dossier, Greffe g, CancellationToken ct)
    {
        async Task<string> Etablissement(string filtre, string ordre = "ETBLS_ID_ETBLS")
            => int.TryParse(await ScalaireAsync(cn, $"SELECT TOP (1) ETBLS_ID_ADRBS FROM v2.ETABLISSEMENT WHERE ETBLS_ID_DSRCS = @p AND ETBLS_SUPPRIME = 0 AND {filtre} ORDER BY {ordre}", dossier.Id, ct), out var id)
                ? (await AdresseMultiLignesAsync(cn, id, ct, " ")).Replace('|', ' ') : "";
        if (dossier.TypeRcs == "AC" || dossier.TypeRcs.EndsWith('1'))
        {
            var siege = await FluxModelesHtml.LigneAsync(cn, """
                SELECT TOP (1) f.SiegeEtranger, a.Pays FROM rcs.InscritMoral AS i LEFT JOIN ref.FormeJuridique AS f ON f.Code = i.FormeJuridique
                LEFT JOIN v2.ETABLISSEMENT AS e ON e.ETBLS_ID_DSRCS = i.IdDossier AND e.ETBLS_TYPE_ADRESSE = 'SPM' AND e.ETBLS_SUPPRIME = 0
                LEFT JOIN rcs.Adresse AS a ON a.Id = e.ETBLS_ID_ADRBS WHERE i.IdDossier = @d
                """, ct, ("@d", dossier.Id));
            var (etranger, pays) = (FluxModelesHtml.Texte(siege?["SiegeEtranger"]).Trim(), FluxModelesHtml.Texte(siege?["Pays"]).Trim());
            return await Etablissement(etranger == "1" || etranger == "2" && pays is not ("FRA" or "") ? "ETBLS_TYPE_ADRESSE = 'EPM'" : "ETBLS_TYPE_ADRESSE IN ('SPM', 'EPP', 'APA')");
        }
        var principal = await Etablissement("ETBLS_TYPE_ADRESSE IN ('HRM', 'HRP')");
        var secondaire = await Etablissement($"ETBLS_TYPE_ADRESSE = 'ESM' AND (ETBLS_CODE_GREFFE IS NULL OR ETBLS_CODE_GREFFE = '{g.Code.Replace("'", "''", StringComparison.Ordinal)}')");
        if (secondaire.Length == 0) secondaire = await Etablissement("ETBLS_TYPE_ADRESSE = 'EC'", "ETBLS_NUM_ORDRE");
        return secondaire.Length > 0 ? principal + "|" + secondaire : principal;
    }

    /// <summary>ULT_ETIQUETTE, sur deux lignes : l'adresse du premier etablissement du dossier que retient <paramref name="filtre"/> ; <paramref name="pays"/> : « -FRANCE- » a la suite.</summary>
    private static async Task<string> AdresseEtiquetteAsync(SqlConnection cn, int idDossier, string filtre, bool pays, CancellationToken ct)
    {
        if (!int.TryParse(await ScalaireAsync(cn, $"SELECT TOP (1) ETBLS_ID_ADRBS FROM v2.ETABLISSEMENT WHERE ETBLS_ID_DSRCS = @p AND {filtre} ORDER BY ETBLS_ID_ETBLS", idDossier, ct), out var id)
            || await FluxModelesHtml.LigneAsync(cn, """
                SELECT a.*, t.Libelle AS LibelleVoie, p.Libelle AS LibellePays FROM rcs.Adresse AS a LEFT JOIN ref.TypeVoie AS t ON t.Code = a.TypeVoie LEFT JOIN ref.Pays AS p ON p.Code = a.Pays WHERE a.Id = @i
                """, ct, ("@i", id)) is not { } a) return "";
        string V(string c) => FluxModelesHtml.Texte(a[c]);
        static string Avec(string prefixe, string v) => v.Trim().Length > 0 ? prefixe + v : "";
        var voie = string.Join(' ', V("PreAdresse"), V("NumeroVoie"), V("ComplementNumero"), V("LibelleVoie").ToLower(FluxModelesHtml.Fr), MotsEnCapitale(V("NomVoie")), V("SuiteAdresse"), Avec("BP ", V("BoitePostale").ToUpper(FluxModelesHtml.Fr)));
        var ville = string.Join(' ', V("CodePostal").ToUpper(FluxModelesHtml.Fr), MotsEnCapitale(V("Localite")), Avec("Cedex ", V("Cedex")), Avec("Div. terri. ", V("DivisionTerritoriale")), pays ? $"-{V("LibellePays").ToUpper(FluxModelesHtml.Fr)}-" : "");
        return Regex.Replace(voie + " |" + ville, " {2,}", " ").Trim();
    }

    /// <summary>La derniere valeur d'une pseudo-variable de la demande (v2.PSEUDO_VARIABLE), que la commande a ecrite (EcritureDocumentsRequi).</summary>
    private static Task<string> VariableDeLaDemandeAsync(SqlConnection cn, int idDemande, string nom, CancellationToken ct)
        => ScalaireAsync(cn, $"SELECT TOP (1) PSDVR_VALEUR_VARIABLE FROM v2.PSEUDO_VARIABLE WHERE PSDVR_ID_DEMANDE = @p AND PSDVR_NOM_VARIABLE = '{nom}' ORDER BY PSDVR_CPT DESC", idDemande, ct);

    /// <summary>LDAS : le dossier, puis chaque depot d'actes (categorie A), le plus ancien d'abord, avec ses pieces et ses evenements.</summary>
    private static async Task ListeDesDepotsAsync(FluxXml flux, SqlConnection cn, Dossier dossier, CancellationToken ct)
    {
        var pp = dossier.Pp ? await FluxModelesHtml.LigneAsync(cn, "SELECT TOP (1) Prenoms, Patronyme FROM rcs.InscritPhysique WHERE IdDossier = @d", ct, ("@d", dossier.Id)) : null;
        flux.Etape("éditer infos sur société et dossier", false).Operation("édition infos sur société et dossie").Ult("N° de gestion en cours", dossier.NumeroGestion).Ult("N° SIREN", dossier.Siren)
            .Ult("dénomination d'usage", dossier.Denomination).Ult("prénoms de l'état civil", FluxModelesHtml.Texte(pp?["Prenoms"])).Ult("patronyme", FluxModelesHtml.Texte(pp?["Patronyme"]))
            .Ult("adresse", await AdresseEtiquetteAsync(cn, dossier.Id, "1 = 1", false, ct));
        var depots = new List<(int Action, int? Depot, string Numero, DateTime? Date)>();
        await using (var cmd = new SqlCommand("""
            SELECT a.Id, CASE WHEN UPPER(p.CategorieDepot) = 'A' THEN p.Id END AS Depot, p.NumeroDepot, p.DateDepot FROM rcs.Action AS a LEFT JOIN rcs.Depot AS p ON p.Id = a.IdDepot
            WHERE a.IdDossier = @d ORDER BY a.Id
            """, cn))
        {
            cmd.Parameters.AddWithValue("@d", dossier.Id);
            await using var r = await cmd.ExecuteReaderAsync(ct);
            while (await r.ReadAsync(ct)) depots.Add((r.GetInt32(0), r[1] as int?, FluxModelesHtml.Texte(r[2]), r[3] as DateTime?));
        }
        // Le tri d'ULT_TRIACT ne compare que des dates : les depots dates se rangent entre eux, une action sans depot garde sa place.
        var ranges = new Queue<(int, int?, string, DateTime?)>(depots.Where(x => x.Date is not null).OrderBy(x => x.Date).Select(x => (x.Action, x.Depot, x.Numero, x.Date)));
        foreach (var (action, depot, numero, date) in depots.Select(x => x.Date is null ? x : ranges.Dequeue()))
        {
            var etape = flux.Etape("édition liste dépôt d'actes", false);
            // ULT_TRIACT ignore les autres actions du dossier (comptes, inscriptions...), mais leur etape reste : chacune laisse une ligne blanche dans la liste, a sa date.
            if (depot is null) { etape.Operation("édition infos sur dépôt d'acte").Ult("'Dépôt n°'", "\u00A0"); continue; }
            etape.Operation("édition infos sur dépôt d'acte").Ult("'Dépôt n°'", "|Dépôt N°").Ult("'en date du'", "en date du").Ult("'A été reçu en dépôt'", "| A été reçu en dépôt :")
                .Ult("'évènement'", "|Concernant les évènements :").Ult("date formalité", FluxModelesHtml.Texte(date)).Ult("N° dépôt RCS", numero);
            await using (var cmd = new SqlCommand("""
                SELECT ISNULL(t.LibelleDeveloppe, c.TypeActe), c.Nombre, c.NombrePages FROM rcs.ActeDepose AS c LEFT JOIN rcs.TypeActe AS t ON t.Code = c.TypeActe WHERE c.IdDepot = @d ORDER BY c.Ordre, c.Id
                """, cn))
            {
                cmd.Parameters.AddWithValue("@d", depot.Value);
                await using var r = await cmd.ExecuteReaderAsync(ct);
                while (await r.ReadAsync(ct))
                {
                    var (nombre, pages) = (FluxModelesHtml.Texte(r[1]).Trim(), FluxModelesHtml.Texte(r[2]).Trim() is "0" ? "" : FluxModelesHtml.Texte(r[2]).Trim());
                    etape.Operation("éditer infos sur l'acte déposé").Ult("'Mise en page'", "|     -").Ult("abrégé de la pièce", FluxModelesHtml.Texte(r[0])).Ult("pages", pages)
                        .Ult("'nombre de pages'", pages.Length > 0 ? "page(s)" : "").Ult("nombre d'exemplaires", nombre.Length == 0 ? "" : Exemplaires(nombre));
                }
            }
            await using (var cmd = new SqlCommand("""
                SELECT ISNULL(t.LibelleDeveloppe, v.TypeEvenement) FROM rcs.EvenementRegistre AS v LEFT JOIN rcs.TypeEvenementRegistre AS t ON t.Code = v.TypeEvenement
                WHERE v.IdAction = @a AND ISNULL(v.TypeEvenement, '') <> 'DCA' ORDER BY v.Ordre, v.Id
                """, cn))
            {
                cmd.Parameters.AddWithValue("@a", action);
                await using var r = await cmd.ExecuteReaderAsync(ct);
                while (await r.ReadAsync(ct)) etape.Operation("edite la liste des évènements").Ult("code évènement RCS", FluxModelesHtml.Texte(r[0]));
            }
        }
    }

    /// <summary>DASL, ULT_CLGED : une ligne de titres, puis les actes commandes (« 457637*NUM_BC#1|457640*NUM_BC#1| » : l'acte, sa nature, sa quantite), par numero de depot. Faux : la demande
    /// n'en nomme plus aucun (RIG v2 efface ses pseudo-variables, la ligne d'edition garde la liste).</summary>
    private static async Task<bool> ActesCommandesAsync(FluxXml flux, SqlConnection cn, ModelesLotUn.Edition e, CancellationToken ct)
    {
        var liste = await VariableDeLaDemandeAsync(cn, e.IdDemande, "ACTES", ct);
        if (liste.Length == 0) liste = await ScalaireAsync(cn, "SELECT TOP (1) LGEDT_PERSONNALISATION FROM v2.LIGNE_EDITION WHERE LGEDT_ID_DMND = @p AND LGEDT_CODE_MODELE_DOC = 'DASL_1_IMP'", e.IdDemande, ct);
        var quantites = new Dictionary<int, string>();
        // RIG v2 ne lit que le premier chiffre de la quantite.
        foreach (Match m in Regex.Matches(liste, @"(\d+)\*[^#|]*#(\d)")) quantites.TryAdd(int.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture), m.Groups[2].Value);
        if (quantites.Count == 0) return false;
        var etape = flux.Etape("liste des depots", false);
        void Ligne(string date, string libelle, string numero, string cloture, string quantite, string ged)
            => etape.Operation("Creation des libelles de depots").Ult("DATE", date).Ult("LIBELLE", libelle).Ult("NUM DEPOT", numero).Ult("DATE CLOTURE", cloture).Ult("QUANTITE", quantite).Ult("ID_GED", ged);
        Ligne("Date de dépôt", "Libellé", "Numéro de dépôt", "Date de clôture", "Quantité", "N° GED");
        await using var cmd = new SqlCommand($"""
            SELECT a.Id, p.DateDepot, t.LibelleDeveloppe, p.NumeroDepot, x.DateCloture, a.NumeroGed FROM rcs.ActeDepose AS a JOIN rcs.Depot AS p ON p.Id = a.IdDepot JOIN rcs.TypeActe AS t ON t.Code = a.TypeActe
            LEFT JOIN rcs.Exercice AS x ON x.Id = p.IdExercice WHERE a.Id IN ({string.Join(", ", quantites.Keys)}) ORDER BY p.NumeroDepot, p.DateDepot DESC
            """, cn);
        await using var r = await cmd.ExecuteReaderAsync(ct);
        while (await r.ReadAsync(ct))
            Ligne(FluxModelesHtml.Texte(r[1]), FluxModelesHtml.Texte(r[2]), FluxModelesHtml.Texte(r[3]), FluxModelesHtml.Texte(r[4]), quantites[r.GetInt32(0)], FluxModelesHtml.Texte(r[5]));
        return true;
    }

    /// <summary>CDAS : le destinataire, le depot de la demande, la societe et son siege, les pieces, puis les evenements. Faux : la demande n'a pas de depot, ou un depot saisi piece par piece
    /// (SAISIE_SIMPLIFIEE = 0, l'etape « actes ns » de RIG v2, ou chaque piece porte ses propres evenements) : aucun de ces certificats ne s'est trouve pour le prouver.</summary>
    private static async Task<bool> CertificatDesActesAsync(FluxXml flux, SqlConnection cn, Dictionary<string, object?> d, Dossier dossier, Dictionary<string, object?>? dest, ModelesLotUn.Edition e, Greffe g, CancellationToken ct)
    {
        if (d["DMND_ID_ACTRC"] is not int action
            || await FluxModelesHtml.LigneAsync(cn, "SELECT p.Id, p.NumeroDepot, p.DateDepot, p.EstSaisieSimplifiee FROM rcs.Action AS a JOIN rcs.Depot AS p ON p.Id = a.IdDepot WHERE a.Id = @a", ct, ("@a", action)) is not { } depot
            || depot["EstSaisieSimplifiee"] is not true) return false;
        var references = FluxModelesHtml.Texte(dest?["Refs"]).Trim();
        var etape = flux.Etape("le dépôt", false);
        etape.Operation("références du dépôt").Ult("N° du dépôt", FluxModelesHtml.Texte(depot["NumeroDepot"])).Ult("date du dépôt", FluxModelesHtml.Texte(depot["DateDepot"])).Ult("date d'arrivée", FluxModelesHtml.Texte(d["DateArrivee"]));
        etape.Operation("références destinataire").Ult("'Vos références :'", references.Length > 0 ? "Vos références :" : "").Ult("références client", references)
            .Ult("adresse destinataire", (dest is not null ? FluxModelesHtml.Texte(dest["Bloc"]) : e.Designation + "|" + e.BlocAdresse).Replace("\r\n", "|", StringComparison.Ordinal));

        var siren = SirenFormate(dossier.Siren) is { Length: > 0 } sf ? sf : dossier.Siren;
        var (registre, libelle) = dossier.TypeRcs switch
        {
            "I1" or "I2" => ("RSEIRL ", "registre spécial des entrepreneurs individuels à responsabilité limitée de"),
            "AC" => ("RSAC ", "registre spécial des agents commerciaux de"),
            "A1" or "A2" => ("RCS ", "registre du commerce et des sociétés de l'entreprise"),
            _ => ("RCS ", "registre du commerce et des sociétés de la société"),
        };
        var pp = dossier.Pp ? await FluxModelesHtml.LigneAsync(cn, "SELECT TOP (1) Patronyme, Prenoms, NomUsage AS Usage FROM rcs.InscritPhysique WHERE IdDossier = @d", ct, ("@d", dossier.Id)) : null;
        string P(string c) => FluxModelesHtml.Texte(pp?[c]).Trim();
        var societe = flux.Etape("la société", false);
        societe.Operation("identité PM").Ult("N° de gestion en cours", dossier.NumeroGestion).Ult("N° SIREN", siren).Ult("RCS_VILLE", siren.Length > 0 ? registre + g.Ville : "").Ult("Libellé registre", libelle)
            .Ult("identité", pp is null ? $"{dossier.Denomination} - {dossier.FormeJuridique}" : $"{P("Patronyme")} {P("Prenoms")}" + (P("Usage").Length > 0 ? ", nom d'usage : " + P("Usage") : ""));
        societe.Operation("adresse du siège social").Ult("adresse", await AdresseEtiquetteAsync(cn, dossier.Id, "ETBLS_SUPPRIME = 0 AND ETBLS_TYPE_ADRESSE IN ('SPM', 'EPP', 'APA', 'NQS')", true, ct));

        var actes = flux.Etape("les actes", false);
        await using (var cmd = new SqlCommand("""
            SELECT c.Description, ISNULL(t.LibelleDeveloppe, c.TypeActe), c.Nombre FROM rcs.ActeDepose AS c LEFT JOIN rcs.TypeActe AS t ON t.Code = c.TypeActe WHERE c.IdDepot = @d ORDER BY c.Ordre, c.Id
            """, cn))
        {
            cmd.Parameters.AddWithValue("@d", (int)depot["Id"]!);
            await using var r = await cmd.ExecuteReaderAsync(ct);
            // 0PRECNUL : la description de la piece quand elle en a une, sinon son type.
            while (await r.ReadAsync(ct))
                actes.Operation("actes déposés").Ult("description de la pièce", FluxModelesHtml.Texte(r[0])).Ult("abrégé de la pièce", FluxModelesHtml.Texte(r[0]).Length > 0 ? "" : FluxModelesHtml.Texte(r[1]))
                    .Ult("nombre d'exemplaires", Exemplaires(FluxModelesHtml.Texte(r[2]).Trim()));
        }
        var evenements = new List<(string Texte, string Code, string Libelle)>();
        await using (var cmd = new SqlCommand("""
            SELECT v.Texte, v.TypeEvenement, ISNULL(t.LibelleDeveloppe, v.TypeEvenement) FROM rcs.EvenementRegistre AS v LEFT JOIN rcs.TypeEvenementRegistre AS t ON t.Code = v.TypeEvenement WHERE v.IdAction = @a ORDER BY v.Ordre, v.Id
            """, cn))
        {
            cmd.Parameters.AddWithValue("@a", action);
            await using var r = await cmd.ExecuteReaderAsync(ct);
            while (await r.ReadAsync(ct)) evenements.Add((FluxModelesHtml.Texte(r[0]), FluxModelesHtml.Texte(r[1]).Trim(), FluxModelesHtml.Texte(r[2])));
        }
        // 0EVNRCS : pas d'annonce sans evenement, ni pour le seul evenement « . ».
        var objet = flux.Etape("l'objet", false);
        objet.Operation("annoncer un champ").Ult("'annoncer évènement'", evenements.Count > 1 || evenements is [{ Code: not ("" or ".") }] ? "Concernant les évènements RCS suivants :" : "");
        foreach (var (texte, _, nom) in evenements) objet.Operation("l'objet du dépot").Ult("TEXTE_EVENEMENT", texte).Ult("évènement", texte.Length > 0 ? "" : nom);
        return true;
    }

    /// <summary>ULT_7NEXEMP : « (1 exemplaire) », « (2 exemplaires) » ; une quantite qui n'est pas un nombre vaut un.</summary>
    private static string Exemplaires(string nombre)
        => !int.TryParse(nombre, NumberStyles.Integer, CultureInfo.InvariantCulture, out var n) || n == 1 ? "(1 exemplaire)" : n > 1 ? $"({n.ToString(CultureInfo.InvariantCulture)} exemplaires)" : "";

    /// <summary>ULT_7CNOINFOS : la veille ouvree, le depot de la derniere reduction de capital (rcap), l'annonce au BODACC de la derniere fusion (pfu…, pscis, apaf).</summary>
    private static async Task NonOppositionAsync(FluxXml flux, SqlConnection cn, ModelesLotUn.Edition e, Dossier dossier, Dictionary<string, object?>? dest, DateTime maintenant, CancellationToken ct)
    {
        var veille = maintenant.AddDays(-1);
        while (veille.DayOfWeek is DayOfWeek.Saturday or DayOfWeek.Sunday) veille = veille.AddDays(-1);
        var reduction = await FluxModelesHtml.LigneAsync(cn, """
            SELECT TOP (1) p.NumeroDepot, p.DateDepot FROM rcs.Action AS a JOIN rcs.Depot AS p ON p.Id = a.IdDepot JOIN rcs.EvenementRegistre AS v ON v.IdAction = a.Id
            WHERE v.TypeEvenement = 'rcap' AND a.IdDossier = @d ORDER BY p.DateDepot DESC
            """, ct, ("@d", dossier.Id));
        // RIG v2 ne cherche l'annonce d'une fusion que si ce certificat est la PREMIERE ligne d'edition de sa demande (LignesEditions[0]).
        var premiere = await ScalaireAsync(cn, "SELECT TOP (1) LGEDT_CODE_MODELE_DOC FROM v2.LIGNE_EDITION WHERE LGEDT_ID_DMND = @p ORDER BY LGEDT_NUM_ORDRE, LGEDT_ID_LGEDT", e.IdDemande, ct);
        var fusion = premiere.Trim() != "7CNO_3_IMP" ? null : await FluxModelesHtml.LigneAsync(cn, """
            SELECT TOP (1) x.BDCRCX_DESCRIPTIF AS Avis, b.BDCCR_DATE_PUBLICITE AS Publiee, b.BDCCR_NUM_PARUTION AS Parution
            FROM rcs.Action AS a JOIN rcs.Depot AS p ON p.Id = a.IdDepot JOIN rcs.EvenementRegistre AS v ON v.IdAction = a.Id
            JOIN v2.BODACC AS b ON b.BDCCR_ID_BDCRC = a.IdAnnonceBodacc JOIN v2.BODACC_RCS_XML AS x ON x.BDCRCX_ID_BDCRC = b.BDCCR_ID_BDCRC
            WHERE (v.TypeEvenement LIKE 'pfu%' OR v.TypeEvenement IN ('pscis', 'apaf')) AND a.IdDossier = @d ORDER BY p.DateDepot DESC
            """, ct, ("@d", dossier.Id));
        var references = FluxModelesHtml.Texte(dest?["Refs"]);
        flux.Etape("Données spécifiques pour CNO", false).Operation("Données spécifiques CNO").Ult("DateJourVeille", FluxModelesHtml.Texte(veille)).Ult("RefClient", references.Length > 0 ? "Vos réf : " + references : "")
            .Ult("DateReductionCapital", FluxModelesHtml.Texte(reduction?["DateDepot"])).Ult("NUM_DEPOT", FluxModelesHtml.Texte(reduction?["NumeroDepot"])).Ult("AvisBODACC", FluxModelesHtml.Texte(fusion?["Avis"]))
            .Ult("BODACC_DATE_PUBLICITE", FluxModelesHtml.Texte(fusion?["Publiee"])).Ult("BODACC_NUM_PARUTION", FluxModelesHtml.Texte(fusion?["Parution"]));
    }
}
