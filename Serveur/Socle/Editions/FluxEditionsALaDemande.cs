using System.Globalization;
using System.Text.RegularExpressions;
using System.Xml;
using Microsoft.Data.SqlClient;

namespace RigV3.Serveur.Socle.Editions;

/// <summary>
/// LES DONNEES DES EDITIONS A LA DEMANDE (lot 24 du plan-9ec7f16d, 23/12/2026), extraites de la base V3 : les registres du RCS (REGR), le certificat de parution au BODACC, sa lettre
/// d'envoi et sa liste (BODCP, LBODCP), les listes de retour du casier judiciaire (TRCJNRET). Modeles « lot 1 » du greffe (<see cref="ModelesLotUn"/>).
/// Les champs de RIG v2 : la definition des processus VB6 (LCHRORC, PDAS, ABODCP, EFORMA1 ; `RigV3.Repetition modele-processus`) et leurs ULT (VB6\Bin Ult), ou le greffon C# qui ecrit le
/// fichier « .mot » (EdiMetier\EdiBodacc\BodaccEdiEntrant.cs, EdiCasierJudiciaire\CasierJudiciaireEdiEntrant.cs). Ne sont ecrits que les champs que les modeles impriment.
/// CE QUE L'EDITION COUVRE est dans ses parametres (DMNED_PARAMETRE_GENERATION), pas dans SELECTION et ELEMENT_ID, que la V3 ne reprend pas : REGISTRE (rcs.RegistreAuthentique), DU et AU
/// (jours inclus) ou DU_NUMERO et AU_NUMERO, BODACC, CASIERS.
/// </summary>
internal static partial class FluxEditionsRcs
{
    /// <summary>Les parametres d'une edition a la demande.</summary>
    internal const string ParamRegistre = "REGISTRE", ParamDu = "DU", ParamAu = "AU", ParamDuNumero = "DU_NUMERO", ParamAuNumero = "AU_NUMERO", ParamBodacc = "BODACC", ParamCasiers = "CASIERS", ParamEtat = "ETAT", ParamSans = "SANS";

    private const string SirenAttendu = "Numéro de SIREN en cours d'attribution";

    /// <summary>Les donnees de l'edition <paramref name="e"/> ; null : ses entites manquent, le document n'est pas fabrique.</summary>
    internal static async Task<XmlDocument?> ALaDemandeAsync(SqlConnection cn, ModelesLotUn.Edition e, CancellationToken ct)
    {
        var p = MoteurModelesHtml.ListeParametres(await ScalaireAsync(cn, "SELECT CONVERT(nvarchar(max), DMNED_PARAMETRE_GENERATION) FROM v2.DEMANDE_EDITION WHERE DMNED_ID_DMNED = @p", e.Id, ct));
        var flux = new FluxXml(e.Maquette);
        var fait = e.Maquette switch
        {
            "LCHRORC_1_IMP" or "LCHRORC_3_IMP" => await ChronologiqueAsync(flux, cn, p, ct),
            "CORRINT_1_IMP" => await CorrectionsInternesAsync(flux, cn, p, ct),
            "PDAS_1_IMP" => await DepotsAsync(flux, cn, p, comptes: false, ct),
            "PDCA_1_IMP" => await DepotsAsync(flux, cn, p, comptes: true, ct),
            "LRDADF_1_IMP" => await ArriveesFormalitesAsync(flux, cn, p, ct),
            "ABODCP_1_IMP" => await CertificatParutionAsync(flux, cn, p, ct),
            "EFORMA1_1_IMP" => await LettreDEnvoiAsync(flux, cn, e, ct),
            "ECOURRIER_1_IMP" => await CourrierVideAsync(flux, cn, e, p, ct),
            "LBODCP_1_IMP" => await ListeParutionsAsync(flux, cn, p, ct),
            "ACJNREPONS_1_IMP" or "ACJNREJET_1_IMP" or "ACSCJN_1_IMP" => await RetourCasierAsync(flux, cn, e.Maquette, p, ct),
            "LENTREE_2_IMP" => await RegistreEndettementAsync(flux, cn, p, ct),
            "ACJNETAT_1_IMP" => await CasiersParEtatAsync(flux, cn, p, ct),
            "ARRME_1_IMP" => await RegistreRequisitionsAsync(flux, cn, p, ct),
            _ => false,
        };
        return fait ? flux.Document : null;
    }

    internal static async Task<List<Dictionary<string, object?>>> LignesAsync(SqlConnection cn, string sql, CancellationToken ct, params (string Nom, object? Valeur)[] parametres)
    {
        await using var cmd = new SqlCommand(sql, cn) { CommandTimeout = 120 };
        foreach (var (nom, valeur) in parametres) cmd.Parameters.AddWithValue(nom, valeur ?? DBNull.Value);
        var lues = new List<Dictionary<string, object?>>();
        await using var r = await cmd.ExecuteReaderAsync(ct);
        while (await r.ReadAsync(ct)) lues.Add(Enumerable.Range(0, r.FieldCount).ToDictionary(r.GetName, i => r.IsDBNull(i) ? null : r.GetValue(i)));
        return lues;
    }

    private static string Jour(object? date) => date is DateTime d ? d.ToString("dd/MM/yyyy", FluxModelesHtml.Fr) : "";

    private static DateTime? Date(IReadOnlyDictionary<string, string> p, string cle)
        => DateTime.TryParseExact(p.GetValueOrDefault(cle), "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var d) ? d : null;

    /// <summary>Les identifiants d'un parametre (« 12,34 ») ; rien d'autre que des nombres.</summary>
    private static int[] Identifiants(IReadOnlyDictionary<string, string> p, string cle)
        => [.. (p.GetValueOrDefault(cle) ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries).Select(x => int.TryParse(x, NumberStyles.None, CultureInfo.InvariantCulture, out var i) ? i : 0).Where(i => i > 0)];

    /// <summary>§PHRASE : les morceaux separes d'un blanc, jamais deux de suite.</summary>
    private static string Phrase(params string[] morceaux) => Regex.Replace(string.Join(' ', morceaux), " {2,}", " ").Trim();

    // ------------------------------------------------------------------------------------------------------------- LES REGISTRES DU RCS (REGR)

    /// <summary>LCHRORC : une formalite par ligne, au numero chronologique croissant (RCHROTRI), sans les dossiers « AC », « I1 » et « I2 » (RCHRO_C1). Le registre certifie : ses formalites
    /// rattachees (ULT_R9CREG), son numero et ses bornes (ULT_TITCERTREG).</summary>
    private static async Task<bool> ChronologiqueAsync(FluxXml flux, SqlConnection cn, IReadOnlyDictionary<string, string> p, CancellationToken ct)
    {
        int? registre = Identifiants(p, ParamRegistre) is [var unique] ? unique : null;
        if (registre is null && Date(p, ParamDu) is null && string.IsNullOrEmpty(p.GetValueOrDefault(ParamDuNumero))) return false;
        var formalites = await LignesAsync(cn, $"""
            SELECT i.DateFormalite, i.TypeInscription, i.NumeroChrono, u.Util, pp.Patronyme, pp.Prenoms, pm.Denomination,
                   fj.AbregeFrancais AS Forme, d.NumeroGestion, d.Siren, c.NumeroLiaison AS Liaison, a.CodeProcessus, COALESCE(m1.B, m2.B, m3.B) AS Bodacc, COALESCE(m1.I, m2.I, m3.I) AS Inpi, COALESCE(m1.E, m2.E, m3.E) AS Emol
            FROM rcs.InscriptionRegistre AS i JOIN rcs.Action AS a ON a.IdInscriptionRegistre = i.Id JOIN rcs.Dossier AS d ON d.Id = a.IdDossier
            LEFT JOIN rcs.InscritPhysique AS pp ON pp.IdDossier = d.Id
            LEFT JOIN rcs.InscritMoral AS pm ON pm.IdDossier = d.Id
            LEFT JOIN ref.FormeJuridique AS fj ON fj.Code = pm.FormeJuridique
            LEFT JOIN rcs.PassageCfe AS c ON c.Id = a.IdPassageCfe
            OUTER APPLY (SELECT TOP (1) LEFT(COALESCE(NULLIF(k.Initiales, ''), LEFT(k.Prenom, 1) + LEFT(k.Nom, 1)), 3) AS Util FROM rcs.DemandeLiee AS x JOIN soc.Compte AS k ON k.Id = x.IdCompte
                         WHERE x.IdAction = a.Id AND x.CodeFonction = a.CodeProcessus ORDER BY x.Id) AS u
            OUTER APPLY (SELECT SUM(y.ARTUT_MONTANT_BODACC) AS B, SUM(y.ARTUT_MONTANT_INPI) AS I, SUM(y.ARTUT_PRIX_UHT * y.ARTUT_QUANTITE) AS E
                         FROM rcs.DemandeLiee AS x JOIN v2.ARTICLE_UTILISE AS y ON y.ARTUT_NUM_DEMANDE = x.NumeroDemande WHERE x.IdAction = a.Id) AS m1
            OUTER APPLY (SELECT SUM(y.ARTUT_MONTANT_BODACC) AS B, SUM(y.ARTUT_MONTANT_INPI) AS I, SUM(y.ARTUT_PRIX_UHT * y.ARTUT_QUANTITE) AS E
                         FROM v2.INSTANCE AS n JOIN rcs.Demande AS x ON x.IdAffaire = n.INSTN_ID_AFFRE JOIN v2.FACTURE AS f ON f.FACTU_NUM_DEMANDE = x.NumeroDemande
                         JOIN v2.ARTICLE_UTILISE AS y ON y.ARTUT_NUMERO_FACTURE = f.FACTU_NUMERO_FACTURE WHERE n.INSTN_ID_INSTN = a.IdInstance) AS m2
            OUTER APPLY (SELECT SUM(y.ARTUT_MONTANT_BODACC) AS B, SUM(y.ARTUT_MONTANT_INPI) AS I, SUM(y.ARTUT_PRIX_UHT * y.ARTUT_QUANTITE) AS E
                         FROM rcs.DemandeLiee AS x JOIN v2.ARTICLE_UTILISE AS y ON y.ARTUT_ID_AFFRE = x.IdAffaire
                         WHERE x.IdAction = a.Id AND pm.FormeJuridique IS NOT NULL AND y.ARTUT_ID_TITRE_LIE NOT IN
                               (SELECT z.ARTUT_ID_ARTUT FROM v2.ARTICLE_UTILISE AS z WHERE z.ARTUT_CODE_ARTICLE LIKE '%BEN%' AND z.ARTUT_ID_AFFRE = x.IdAffaire)) AS m3
            WHERE ISNULL(d.TypeRcs, '') NOT IN ('AC', 'I1', 'I2')
              AND {(registre is not null ? "i.IdRegistreAuthentique = @registre" : Date(p, ParamDu) is not null ? "i.DateFormalite >= @du AND i.DateFormalite < DATEADD(day, 1, @au)" : "i.NumeroChrono BETWEEN @n1 AND @n2")}
            ORDER BY i.NumeroChrono, a.Id
            """, ct, ("@registre", registre), ("@du", Date(p, ParamDu)), ("@au", Date(p, ParamAu)), ("@n1", p.GetValueOrDefault(ParamDuNumero)), ("@n2", p.GetValueOrDefault(ParamAuNumero)));
        string Montant(object? m) => m is null ? "" : Convert.ToDecimal(m, CultureInfo.InvariantCulture).ToString("0.00", FluxModelesHtml.Fr);
        string Total(string c) => formalites.Sum(f => f[c] is { } m ? Convert.ToDecimal(m, CultureInfo.InvariantCulture) : 0m).ToString("0.00", FluxModelesHtml.Fr);
        var etape = flux.Etape("données registre chronologique", false);
        etape.Operation("titres").Ult("Mt total BODACC", Total("Bodacc")).Ult("Mt Total INPI", Total("Inpi")).Ult("Mt Total Emol", Total("Emol"));
        if (registre is { } id)
        {
            var r = await FluxModelesHtml.LigneAsync(cn, "SELECT Numero, Du, Au FROM rcs.RegistreAuthentique WHERE Id = @i", ct, ("@i", id));
            if (r is null) return false;
            string Instant(string c) => r[c] is DateTime d ? d.ToString("dd/MM/yyyy HH:mm:ss", FluxModelesHtml.Fr) : "";
            etape.Operation("Certireg").Ult("NumRegistre", FluxModelesHtml.Texte(r["Numero"]).Trim()).Ult("DateDebut", Instant("Du")).Ult("DateFin", Instant("Au"));
        }
        foreach (var f in formalites)
        {
            string V(string c) => FluxModelesHtml.Texte(f[c]).Trim();
            etape.Operation("données du registre").Ult("date formalité", Jour(f["DateFormalite"])).Ult("Type Formalite", V("TypeInscription")).Ult("N° chronologique RCS", V("NumeroChrono")).Ult("Util", V("Util"))
                .Ult("patronyme", V("Patronyme")).Ult("prénoms de l'état civil", V("Prenoms")).Ult("dénomination d'usage", V("Denomination")).Ult("Récup forme juridique", V("Forme"))
                .Ult("N° de gestion en cours", V("NumeroGestion")).Ult("LSIREN", V("Siren")).Ult("N° SIREN", SirenFormate(V("Siren")) is { Length: > 0 } s ? s : SirenAttendu).Ult("N° liaison", V("Liaison"))
                .Ult("code formalité", V("CodeProcessus")).Ult("mt BODACC", Montant(f["Bodacc"])).Ult("mt INPI", Montant(f["Inpi"])).Ult("mt Emol", Montant(f["Emol"]));
        }
        return true;
    }

    /// <summary>PDAS : un proces-verbal par depot d'actes (categories A, P, D, E et F : la condition 6RDAS_1 de RIG v2 ; pas les comptes), au numero de depot croissant, avec ses actes et ce qu'ils constatent.
    /// PDCA : les depots de comptes (categorie B, 6RDCA_1), avec la date de cloture de leur exercice.</summary>
    private static async Task<bool> DepotsAsync(FluxXml flux, SqlConnection cn, IReadOnlyDictionary<string, string> p, bool comptes, CancellationToken ct)
    {
        var collecte = comptes ? "Collecte des données" : "Collecte des donnees PDAS";
        var parDates = Date(p, ParamDu) is not null;
        if (!parDates && string.IsNullOrEmpty(p.GetValueOrDefault(ParamDuNumero))) return false;
        var depots = await LignesAsync(cn, $"""
            SELECT d.Id, d.DateDepot, d.NumeroDepot, a.Id AS IdAction, a.IdDossier, a.IdNonInscrit, s.NumeroGestion, s.Siren, pm.Denomination, fj.LibelleDeveloppe AS Forme,
                   pp.Patronyme, pp.Prenoms, pp.NomUsage, siege.IdAdresse,
                   x.DateCloture, ni.Numero AS NumeroNi, ni.Denomination AS DenominationNi, siegeNi.IdAdresse AS IdAdresseNi
            FROM rcs.Depot AS d JOIN rcs.Action AS a ON a.IdDepot = d.Id LEFT JOIN rcs.Dossier AS s ON s.Id = a.IdDossier
            LEFT JOIN rcs.InscritMoral AS pm ON pm.IdDossier = s.Id
            LEFT JOIN ref.FormeJuridique AS fj ON fj.Code = pm.FormeJuridique
            LEFT JOIN rcs.InscritPhysique AS pp ON pp.IdDossier = s.Id
            OUTER APPLY (SELECT TOP (1) x.IdAdresse FROM rcs.Etablissement AS x WHERE x.IdDossier = s.Id AND x.TypeAdresse IN ('SPM', 'EPP', 'APA') ORDER BY x.Id) AS siege
            LEFT JOIN rcs.NonInscrit AS ni ON ni.IdDossier = a.IdNonInscrit LEFT JOIN rcs.Exercice AS x ON x.Id = d.IdExercice
            OUTER APPLY (SELECT TOP (1) x.IdAdresse FROM rcs.Etablissement AS x WHERE x.IdDossier = ni.IdDossier ORDER BY x.Id) AS siegeNi
            WHERE d.CategorieDepot IN ({(comptes ? "'B'" : "'A', 'P', 'D', 'E', 'F'")}) AND {(parDates ? "d.DateDepot >= @du AND d.DateDepot < DATEADD(day, 1, @au)" : "d.NumeroDepot BETWEEN @n1 AND @n2")}
            ORDER BY d.NumeroDepot, a.Id
            """, ct, ("@du", Date(p, ParamDu)), ("@au", Date(p, ParamAu)), ("@n1", p.GetValueOrDefault(ParamDuNumero)), ("@n2", p.GetValueOrDefault(ParamAuNumero)));
        if (depots.Count == 0) flux.Etape(collecte, false);
        foreach (var d in depots)
        {
            string V(string c) => FluxModelesHtml.Texte(d[c]).Trim();
            var etape = flux.Etape(collecte, false);
            etape.Operation("référence dépôt d'acte").Ult("date du dépôt", Jour(d["DateDepot"])).Ult("N° de dépôt d'acte", V("NumeroDepot"));
            if (d["IdDossier"] is int)
            {
                var siren = V("Siren");
                etape.Operation("Editer l'identité de la socitété").Ult("N° de gestion en cours", V("NumeroGestion")).Ult("'N° SIREN'", siren.Length > 0 ? "- N° SIREN :" : "").Ult("N° SIREN", siren.Length > 0 ? SirenFormate(siren) : "")
                    .Ult("dénomination", V("Denomination")).Ult("forme juridique utilisée", V("Forme")).Ult("patronyme", V("Patronyme")).Ult("prénoms", V("Prenoms"))
                    .Ult("annoncer nom d'usage", V("NomUsage").Length > 0 ? " Nom d'usage :" : "").Ult("nom usage", V("NomUsage"))
                    .Ult("adresse siège", d["IdAdresse"] is int siege ? await EtiquetteAsync(cn, siege, ct) : "");
            }
            if (!comptes) etape.Operation("éditer identité non inscrit").Ult("N°non inscrit", V("NumeroNi")).Ult("dénomination", V("DenominationNi")).Ult("adresse siège", d["IdAdresseNi"] is int ni ? await EtiquetteAsync(cn, ni, ct) : "");
            foreach (var a in await LignesAsync(cn, """
                SELECT t.LibelleDeveloppe AS Piece, a.TypeActe AS Code, a.Nombre FROM rcs.ActeDepose AS a LEFT JOIN rcs.TypeActe AS t ON t.Code = a.TypeActe WHERE a.IdDepot = @d ORDER BY a.Ordre, a.Id
                """, ct, ("@d", d["Id"])))
                etape.Operation("editer les actes déposés").Ult("'A été reçu en dépôt :'", FluxModelesHtml.Texte(a["Code"]).Trim().Length > 0 ? "A été reçu en dépôt :" : "")
                    .Ult("abrégé de la pièce", FluxModelesHtml.Texte(a["Piece"])).Ult("nombre d'exemplaires", Exemplaires(a["Nombre"]))
                    .Ult("§ date cloture", comptes && Jour(d["DateCloture"]) is { Length: > 0 } cloture ? $"(date de clôture : {cloture})" : "");
            foreach (var o in await LignesAsync(cn, """
                SELECT e.Texte, t.LibelleDeveloppe AS Libelle FROM rcs.EvenementRegistre AS e LEFT JOIN rcs.TypeEvenementRegistre AS t ON t.Code = e.TypeEvenement WHERE e.IdAction = @a ORDER BY e.Ordre, e.Id
                """, ct, ("@a", d["IdAction"])))
            {
                // 0PRECNUL : le libelle du code quand l'evenement n'a pas de texte.
                var texte = FluxModelesHtml.Texte(o["Texte"]).Trim();
                var sansTexte = texte is "" or "Néant";
                etape.Operation("l'objet du dépot").Ult("évènement", sansTexte ? FluxModelesHtml.Texte(o["Libelle"]) : "").Ult("TEXTE_EVENEMENT", sansTexte ? "" : texte);
            }
        }
        return true;
    }

    /// <summary>ULT_7NEXEMP.</summary>
    private static string Exemplaires(object? nombre) => int.TryParse(FluxModelesHtml.Texte(nombre).Trim(), out var n) ? n > 1 ? $"({n} exemplaires)" : n == 1 ? "(1 exemplaire)" : "" : "(1 exemplaire)";

    // ------------------------------------------------------------------------------------------------------------- LA PARUTION AU BODACC (BODCP, LBODCP)

    /// <summary>ABODCP : l'avis paru, tel qu'il a ete envoye (BODACC_RCS_XML et son detail : le precedent proprietaire « PPRO », les autres acquereurs « ACQ »).</summary>
    private static async Task<bool> CertificatParutionAsync(FluxXml flux, SqlConnection cn, IReadOnlyDictionary<string, string> p, CancellationToken ct)
    {
        if (Identifiants(p, ParamBodacc) is not [var id] || await FluxModelesHtml.LigneAsync(cn, """
                SELECT b.BDCCR_TYPE_BODACC, b.BDCCR_DATE_PUBLICITE, b.BDCCR_NUM_PARUTION, x.*, fj.LibelleExhaustif AS Forme, prec.BDCCR_DATE_PUBLICITE AS DatePrec, prec.BDCCR_NUM_PARUTION AS NumeroPrec
                FROM v2.BODACC AS b JOIN v2.BODACC_RCS_XML AS x ON x.BDCRCX_ID_BDCRC = b.BDCCR_ID_BDCRC LEFT JOIN ref.FormeJuridique AS fj ON fj.Code = x.BDCRCX_FORME_JURIDIQUE_UTI
                LEFT JOIN v2.BODACC AS prec ON prec.BDCCR_ID_BDCRC = b.BDCCR_ID_PREC_BOD WHERE b.BDCCR_ID_BDCRC = @b
                """, ct, ("@b", id)) is not { } b) return false;
        string V(string c) => FluxModelesHtml.Texte(b[c]).Trim();
        string X(string c) => V("BDCRCX_" + c);
        static string Si(string valeur, string titre) => valeur.Length > 0 ? titre : "";
        static string NomUsage(string nom) => Si(nom, "- nom d'usage :");
        var etape = flux.Etape("Certificat de parution au Bodacc", false);
        etape.Operation("BODACC Prec").Ult("Bodacc precedent", V("NumeroPrec").Length > 0 ? $"n° {V("NumeroPrec")} du {Jour(b["DatePrec"])} et rectificatif" : "");
        var (origine, activite, oppositions, creances) = (X("ORIGINE_FONDS"), X("ACTIVITE_DECLAREE"), X("OPPOSITIONS"), X("DECLARATION_CREANCES"));
        var adresse = b["BDCRCX_ID_ADRBS_EP"] is int idAdresse ? await AdresseBodaccAsync(cn, idAdresse, ct) : "";
        etape.Operation("Editer le Bodacc").Ult("Numéro de parution", V("BDCCR_NUM_PARUTION")).Ult("Date de parution", Jour(b["BDCCR_DATE_PUBLICITE"])).Ult("LF", "|").Ult("Origine du fonds", origine)
            .Ult("phrase_carac", Si(origine, "dont les caractéristiques sont reprises ci-après.")).Ult("Titre nouveau", Si(origine, "|NOUVEAU PROPRIETAIRE :"))
            .Ult("Désignation", Si(origine, Phrase(X("DENOMINATION_USAGE"), V("Forme"), X("PRENOMS_ETAT_CIVIL"), X("PATRONYME"), NomUsage(X("NOM_USAGE")), X("NOM_USAGE"))))
            .Ult("Titre activité", Si(activite, "|ACTIVITE :")).Ult("Activité", activite).Ult("Titre adresse", Si(adresse, "||ADRESSE :")).Ult("Adresse établissement", adresse)
            .Ult("Titre déclaration", Si(creances, "||DECLARATION DE CREANCES :")).Ult("Déclaration de créances", creances)
            .Ult("Titre oppositions", Si(oppositions, "||DOMICILE ELU POUR LES OPPOSITIONS :")).Ult("Oppositions", oppositions).Ult("Titre commentaire", "|COMMENTAIRE :")
            // ULT_0DESCBOD : le texte de l'annonce, s'il nomme l'ancien proprietaire (ou une annonce A0107).
            .Ult("Descriptif", V("BDCCR_TYPE_BODACC") == "A0107" || X("DESCRIPTIF").Contains("ancien ", StringComparison.Ordinal) ? X("DESCRIPTIF") : "");
        foreach (var d in await LignesAsync(cn, "SELECT * FROM v2.BODACC_RCS_XML_DET WHERE BDCRCXD_ID_BDCRCX = @x AND BDCRCXD_TYPE_DETAIL IN ('PPRO', 'ACQ') ORDER BY BDCRCXD_ID_BDCRCXD", ct, ("@x", b["BDCRCX_ID_BDCRCX"])))
        {
            string D(string c) => FluxModelesHtml.Texte(d["BDCRCXD_" + c]).Trim();
            if (D("TYPE_DETAIL") == "ACQ") etape.Operation("Editer autres acquéreurs").Ult("LF", "|").Ult("Désignation ACQ", Phrase(D("PRENOMS"), D("PATRONYME"), D("DENOMINATION_USAGE")));
            else if (Phrase(D("PRENOMS"), D("PATRONYME"), NomUsage(D("NOM_USAGE")), D("NOM_USAGE"), D("DENOMINATION_USAGE")) is { Length: > 0 } precedent)
                etape.Operation("Editer précédent propriétaire").Ult("Titre précédent", "|PRECEDENT PROPRIETAIRE :").Ult("Désignation PPRO", precedent);
        }
        EtapePiedGreffe(flux, await GreffeAsync(cn, ct));
        return true;
    }

    /// <summary>§ADRESGR : les trois lignes du greffe, en pied de page.</summary>
    private static void EtapePiedGreffe(FluxXml flux, Greffe g) => flux.Etape("adresse greffe", false).Operation("Adresse greffe").Ult("adresse greffe", Regex.Replace(g.AdresseGreffe, @"\|{2,}", "|"))
        .Ult("adresse greffe DCA", Regex.Replace(g.AdresseDca, " {2,}", " ").Trim());

    /// <summary>clsBodaccXMLAdresse.TexteAdresse (ULT_BODCPADR) : l'adresse de l'annonce sur une ligne, le type de voie en clair, la commune telle quelle.</summary>
    private static async Task<string> AdresseBodaccAsync(SqlConnection cn, int id, CancellationToken ct)
    {
        if (await FluxModelesHtml.LigneAsync(cn, "SELECT a.*, t.Libelle AS LibelleVoie FROM rcs.Adresse AS a LEFT JOIN ref.TypeVoie AS t ON t.Code = a.TypeVoie WHERE a.Id = @i", ct, ("@i", id)) is not { } a) return "";
        string V(string c) => FluxModelesHtml.Texte(a[c]).Trim();
        return Phrase(V("PreAdresse"), V("NumeroVoie"), V("ComplementNumero"), V("LibelleVoie"), V("NomVoie"), V("SuiteAdresse"), V("BoitePostale").Length > 0 ? "BP " + V("BoitePostale") : "", V("CodePostal"), V("Localite"), V("Cedex").Length > 0 ? "Cedex " + V("Cedex") : "");
    }

    /// <summary>LBODCP (BodaccEdiEntrant._CreerFichierMotLBODCP) : une ligne par annonce parue, dans l'ordre du parametre.</summary>
    private static async Task<bool> ListeParutionsAsync(FluxXml flux, SqlConnection cn, IReadOnlyDictionary<string, string> p, CancellationToken ct)
    {
        foreach (var id in Identifiants(p, ParamBodacc))
            if (await FluxModelesHtml.LigneAsync(cn, """
                    SELECT TOP (1) b.BDCCR_NUM_BORDEREAU, b.BDCCR_DATE_PUBLICITE, a.IdDossier, a.IdNonInscrit, s.NumeroGestion, n.Numero AS NumeroNi
                    FROM v2.BODACC AS b JOIN rcs.Action AS a ON a.IdAnnonceBodacc = b.BDCCR_ID_BDCRC LEFT JOIN rcs.Dossier AS s ON s.Id = a.IdDossier LEFT JOIN rcs.NonInscrit AS n ON n.IdDossier = a.IdNonInscrit
                    WHERE b.BDCCR_ID_BDCRC = @b
                    """, ct, ("@b", id)) is { } b)
                flux.Etape("parution", false).Operation("parution").Ult("denomination", await DesignationAsync(cn, null, b["IdDossier"] as int?, b["IdNonInscrit"] as int?, ct))
                    .Ult("num gestion", FluxModelesHtml.Texte(b["NumeroNi"]).Trim() is { Length: > 0 } ni ? ni : FluxModelesHtml.Texte(b["NumeroGestion"]).Trim())
                    .Ult("num bordereau", FluxModelesHtml.Texte(b["BDCCR_NUM_BORDEREAU"]).Trim()).Ult("date parution", Jour(b["BDCCR_DATE_PUBLICITE"]));
        return true;
    }

    /// <summary>La designation d'un dossier (DossierRCS.Designation, donc DesignationAvecCivilite : Divers\Metier.cs:326-350) ou d'un non-inscrit (NonInscrit.Designation, NonInscrit.cs:288) : la denomination d'une
    /// societe ; pour une personne, sa civilite (abregee pour un dossier, son code pour un non-inscrit), son nom d'usage, son prenom, et « né(e) » suivi du patronyme s'il differe.</summary>
    internal static async Task<string> DesignationAsync(SqlConnection cn, SqlTransaction? tx, int? dossier, int? nonInscrit, CancellationToken ct)
    {
        const string ne = "CASE WHEN c.EstSexeMasculin = 1 THEN N' né ' WHEN c.EstSexeFeminin = 1 THEN N' née ' ELSE N' né(e) ' END";
        await using var cmd = new SqlCommand(nonInscrit is not null
            ? $"""
              SELECT TOP (1) CASE WHEN n.EstMorale = 1 THEN n.Denomination
                          ELSE CONCAT(n.Civilite, ' ', n.NomUsage, ' ', n.Prenoms, CASE WHEN ISNULL(n.Patronyme, '') <> ISNULL(n.NomUsage, '') THEN CONCAT({ne}, n.Patronyme) END) END
              FROM rcs.NonInscrit AS n LEFT JOIN ref.Civilite AS c ON c.Code = n.Civilite WHERE n.IdDossier = @i
              """
            : $"""
              SELECT TOP (1) COALESCE(NULLIF(RTRIM(CONVERT(nvarchar(max), pm.Denomination)), ''),
                          CONCAT(c.LibelleAbrege + ' ', COALESCE(NULLIF(pp.NomUsage, ''), pp.Patronyme), ' ', COALESCE(NULLIF(pp.Prenom, ''), pp.Prenoms),
                                 CASE WHEN NULLIF(pp.NomUsage, '') <> NULLIF(pp.Patronyme, '') THEN CONCAT({ne}, pp.Patronyme) END))
              FROM rcs.Dossier AS d LEFT JOIN rcs.InscritMoral AS pm ON pm.IdDossier = d.Id LEFT JOIN rcs.InscritPhysique AS pp ON pp.IdDossier = d.Id LEFT JOIN ref.Civilite AS c ON c.Code = pp.Civilite WHERE d.Id = @i
              """, cn, tx);
        cmd.Parameters.AddWithValue("@i", (object?)(nonInscrit ?? dossier) ?? DBNull.Value);
        return FluxModelesHtml.Texte(await cmd.ExecuteScalarAsync(ct)).Trim();
    }

    /// <summary>EFORMA1 : la lettre qui accompagne les documents d'une demande ; ses pieces jointes sont les autres lignes d'edition de la demande.</summary>
    private static async Task<bool> LettreDEnvoiAsync(FluxXml flux, SqlConnection cn, ModelesLotUn.Edition e, CancellationToken ct)
    {
        if (await DemandeAsync(cn, MoteurModelesHtml.Edition.Neuve(e.Maquette, "", "", "", "", "", "", default) with { IdDemande = e.IdDemande }, ct) is not { } d || await DossierAsync(cn, d.IdDossier, ct) is not { } dossier) return false;
        var g = await GreffeAsync(cn, ct);
        var q = await FluxModelesHtml.LigneAsync(cn, """
            SELECT d.NumeroLiaison AS DMND_NUM_LIAISON, i.NumeroChrono, k.Prenom, k.Nom, k.Abrege, s.EstSirenProvisoire, x.INFDS_REFERENCES_CLIENT, x.INFDS_CIVILITE, x.INFDS_ALATTENTION, x.INFDS_BLOC_ADRESSE
            FROM rcs.DemandeLiee AS d LEFT JOIN rcs.Action AS a ON a.Id = d.IdAction LEFT JOIN rcs.InscriptionRegistre AS i ON i.Id = a.IdInscriptionRegistre LEFT JOIN soc.Compte AS k ON k.Id = d.IdCompte
            LEFT JOIN rcs.Dossier AS s ON s.Id = a.IdDossier LEFT JOIN v2.INFO_DESTINATAIRE AS x ON x.INFDS_ID_INFDS = @x WHERE d.Id = @d
            """, ct, ("@d", e.IdDemande), ("@x", e.IdDestinataire ?? 0));
        string V(string c) => FluxModelesHtml.Texte(q?[c]).Trim();
        var references = flux.Etape("références", false);
        references.Operation("références client").Ult("références client", V("INFDS_REFERENCES_CLIENT")).Ult("'non indiquées'", V("INFDS_REFERENCES_CLIENT").Length == 0 ? "non indiquées" : "")
            .Ult("adresse destinataire", V("INFDS_BLOC_ADRESSE").Replace("\r\n", "|", StringComparison.Ordinal));
        references.Operation("nos références").Ult("N° de demande", d.Numero).Ult("separateur/Liaison", V("DMND_NUM_LIAISON").Length > 0 ? "/" : "").Ult("N° de liaison", V("DMND_NUM_LIAISON"))
            .Ult("separateur/", V("NumeroChrono").Length > 0 ? "/" : "").Ult("N° chrono", V("NumeroChrono"));
        var pp = dossier.Pp ? await FluxModelesHtml.LigneAsync(cn, """
            SELECT TOP (1) c.LibelleDeveloppe AS Civilite, i.Prenoms, i.Patronyme FROM rcs.InscritPhysique AS i LEFT JOIN ref.Civilite AS c ON c.Code = i.Civilite WHERE i.IdDossier = @d
            """, ct, ("@d", dossier.Id)) : null;
        var siren = SirenFormate(dossier.Siren);
        references.Operation("références dossier").Ult("N° de gestion", dossier.NumeroGestion).Ult("separateur/", siren.Length > 0 ? "/" : "").Ult("N° SIREN", siren).Ult("RCS_VILLE", siren.Length > 0 ? "RCS " + g.Ville : "")
            .Ult("PM dénomination d'usage", dossier.Denomination).Ult("PP civilité", Capitale(FluxModelesHtml.Texte(pp?["Civilite"]))).Ult("PP prénoms", FluxModelesHtml.Texte(pp?["Prenoms"])).Ult("PP patronyme", FluxModelesHtml.Texte(pp?["Patronyme"]))
            .Ult("'Siren provisoire'", q?["EstSirenProvisoire"] is true ? "* Le numéro d'identification SIRENE a un caractère provisoire jusqu'à sa confirmation écrite par l'INSEE." : "");
        var interlocuteur = await GreffeEditions.ReglageAsync(cn, "INITIALES_POUR_INTERLOCUTEUR", ct) == "1" ? V("Abrege")
            : (V("Prenom").Length > 0 ? PremieresMajuscules(V("Prenom")) + " " : "") + V("Nom").ToUpper(FluxModelesHtml.Fr);
        references.Operation("interlocuteur").Ult("interlocuteur", interlocuteur);
        var attention = V("INFDS_ALATTENTION");
        var politesse = await FluxModelesHtml.LigneAsync(cn, "SELECT LibelleDeveloppe, PolitesseSimple FROM ref.Civilite WHERE Code = @c", ct, ("@c", attention.Length > 0 || V("INFDS_CIVILITE").Length == 0 ? "ND" : V("INFDS_CIVILITE")));
        var lettre = flux.Etape("texte lettre", false);
        lettre.Operation("à l'att. de, vocatif et politesse").Ult("civilité", attention.Length > 0 || FluxModelesHtml.Texte(politesse?["LibelleDeveloppe"]) is not { Length: > 0 } vocatif ? "" : Capitale(vocatif) + ",")
            .Ult("'A l'attention de'", attention.Length > 0 ? "A l'attention de" : "").Ult("à l'attention de", attention).Ult("formule politesse", FluxModelesHtml.Texte(politesse?["PolitesseSimple"]));
        lettre.Operation("objet de l'envoi").Ult("objet envoi", $"Votre demande {(await DeCategorieAsync(cn, d, ct)).ToLower(FluxModelesHtml.Fr)} a été régularisée par les services du greffe. Vous trouverez sous ce pli :");
        foreach (var l in await LignesAsync(cn, """
            SELECT LGEDT_CODE_MODELE_DOC AS Code, LGEDT_NOMBRE AS Nombre FROM v2.LIGNE_EDITION WHERE LGEDT_ID_DMND = @d AND LGEDT_CODE_MODELE_DOC NOT LIKE 'EFORMA1%' ORDER BY LGEDT_NUM_ORDRE, LGEDT_ID_LGEDT
            """, ct, ("@d", e.IdDemande)))
            lettre.Operation("pièce jointe").Ult("code modèle document", ModelesLotUn.ALaDemande.GetValueOrDefault(FluxModelesHtml.Texte(l["Code"]).Trim(), "")).Ult("nombre d'exemplaires", Exemplaires(l["Nombre"]));
        flux.Etape("cas spéciaux RCS", false);
        EtapePiedGreffe(flux, g);
        return true;
    }

    // ------------------------------------------------------------------------------------------------------------- LE COURRIER VIDE (COURRIER)

    /// <summary>ECOURRIER_1 : le courrier d'un dossier RCS dont l'agent ecrit le corps dans Word. La ville et la date, le greffier, la formule et le sceau y sont, sauf ceux qu'il a
    /// decoches (<see cref="ParamSans"/>). L'adresse est celle du dossier (RCHDS1, §PHRASE).</summary>
    private static async Task<bool> CourrierVideAsync(FluxXml flux, SqlConnection cn, ModelesLotUn.Edition e, IReadOnlyDictionary<string, string> p, CancellationToken ct)
    {
        var q = await FluxModelesHtml.LigneAsync(cn, """
            SELECT d.IdDossier AS IdDossier, k.Prenom, k.Nom, k.Abrege, x.INFDS_REFERENCES_CLIENT FROM rcs.DemandeLiee AS d LEFT JOIN soc.Compte AS k ON k.Id = d.IdCompte
            LEFT JOIN v2.INFO_DESTINATAIRE AS x ON x.INFDS_ID_INFDS = @x WHERE d.Id = @d
            """, ct, ("@d", e.IdDemande), ("@x", e.IdDestinataire ?? 0));
        if (q is null || await DossierAsync(cn, q["IdDossier"] as int?, ct) is not { } dossier) return false;
        string V(string c) => FluxModelesHtml.Texte(q[c]).Trim();
        var g = await GreffeAsync(cn, ct);
        var pp = dossier.Pp ? await FluxModelesHtml.LigneAsync(cn, """
            SELECT TOP (1) i.Civilite AS Code, c.LibelleDeveloppe AS Civilite, i.Prenoms, i.Patronyme, i.NomUsage, i.Prenom FROM rcs.InscritPhysique AS i LEFT JOIN ref.Civilite AS c ON c.Code = i.Civilite WHERE i.IdDossier = @d
            """, ct, ("@d", dossier.Id)) : null;
        string P(string c) => FluxModelesHtml.Texte(pp?[c]).Trim();
        var siren = SirenFormate(dossier.Siren);
        var references = flux.Etape("références", false);
        references.Operation("références client").Ult("références client", V("INFDS_REFERENCES_CLIENT")).Ult("'non indiquées'", V("INFDS_REFERENCES_CLIENT").Length == 0 ? "non indiquées" : "");
        references.Operation("références dossier").Ult("N° SIREN", siren).Ult("RCS_VILLE", siren.Length > 0 ? "RCS " + g.Ville : "").Ult("N° de gestion", dossier.NumeroGestion)
            .Ult("PM dénomination d'usage", dossier.Denomination).Ult("PP civilité", Capitale(P("Civilite"))).Ult("PP prénoms", P("Prenoms")).Ult("PP patronyme", P("Patronyme"));
        var interlocuteur = await GreffeEditions.ReglageAsync(cn, "INITIALES_POUR_INTERLOCUTEUR", ct) == "1" ? V("Abrege")
            : (V("Prenom").Length > 0 ? PremieresMajuscules(V("Prenom")) + " " : "") + V("Nom").ToUpper(FluxModelesHtml.Fr);
        references.Operation("interlocuteur").Ult("'Votre interlocuteur :'", "Interlocuteur :").Ult("interlocuteur", interlocuteur);
        var nom = dossier.Pp ? Phrase(P("Code"), P("NomUsage"), P("Prenom")) : dossier.Denomination;
        var adresse = await AdresseEtiquetteAsync(cn, dossier.Id, "EstSupprime = 0 AND TypeAdresse IN ('EPP', 'SPM', 'HRP', 'HRM', 'APA')", false, ct);
        var politesse = await ScalaireTexteAsync(cn, "SELECT TOP (1) PolitesseSimple FROM ref.Civilite WHERE Code = @c", ct, ("@c", dossier.Pp && P("Code").Length > 0 ? P("Code") : "PM"));
        var sans = (p.GetValueOrDefault(ParamSans) ?? "").Split(',');
        string Si(string element, string valeur) => sans.Contains(element) ? "" : valeur;
        flux.Etape("Courrier vide", false).Operation("Courrier vide").Ult("adresse destinataire", nom + "|" + adresse).Ult("Ville, le date", Si("villeDate", "(VilleMin), le (Date)"))
            .Ult("Le Greffier du Tribunal...", Si("greffier", "Le Greffier du Tribunal de Commerce (De NomMin)")).Ult("Politesse simplifiée", Si("politesse", politesse)).Ult("Sceau", Si("sceau", "(Sceau)"));
        flux.Etape("Adresse du greffe en cours", false).Operation("Adresse greffe").Ult("adresse greffe", Regex.Replace(g.AdresseGreffe, @"\|{2,}", "|"));
        return true;
    }

    private static async Task<string> ScalaireTexteAsync(SqlConnection cn, string sql, CancellationToken ct, params (string Nom, object? Valeur)[] p)
        => FluxModelesHtml.Texte((await FluxModelesHtml.LigneAsync(cn, sql, ct, p))?.Values.FirstOrDefault()).Trim();

    // ------------------------------------------------------------------------------------------------------------- LE RETOUR DU CASIER JUDICIAIRE (TRCJNRET)

    /// <summary>Les trois listes de CasierJudiciaireEdiEntrant : les reponses (ACJNREPONS), les rejets (ACJNREJET), les bulletins « néant » des agents commerciaux (ACSCJN).
    /// Ce que RIG v2 lit dans le flux recu du casier national, la V3 le lit dans la demande de casier qu'il a mise a jour (rcs.DemandeCasier).</summary>
    private static async Task<bool> RetourCasierAsync(FluxXml flux, SqlConnection cn, string maquette, IReadOnlyDictionary<string, string> p, CancellationToken ct)
    {
        var ids = Identifiants(p, ParamCasiers);
        if (ids.Length == 0) return false;
        var greffe = await GreffeEditions.CodeGreffeAsync(cn, ct);
        var casiers = (await LignesAsync(cn, $"""
            SELECT c.*, d.NumeroGestion FROM rcs.DemandeCasierNommee AS c LEFT JOIN rcs.Action AS a ON a.Id = c.IdAction LEFT JOIN rcs.Dossier AS d ON d.Id = a.IdDossier WHERE c.Id IN ({string.Join(", ", ids)})
            """, ct)).ToDictionary(c => (int)c["Id"]!);
        var etapeAc = maquette == "ACSCJN_1_IMP" ? flux.Etape("AC sans casier", false) : null;
        foreach (var c in ids.Where(casiers.ContainsKey).Select(i => casiers[i]))
        {
            string V(string col) => FluxModelesHtml.Texte(c[col]).Trim();
            var gestion = FluxModelesHtml.Texte(c["NumeroGestion"]).Trim();
            switch (maquette)
            {
                case "ACJNREPONS_1_IMP":
                    flux.Etape("réponses du CJN", false).Operation("réponses du casier").Ult("identifiant", gestion).Ult("num chrono", V("Numero")).Ult("patronyme", V("Patronyme")).Ult("prénoms", V("Prenoms"))
                        .Ult("date retour CJN", Jour(c["RecueLe"])).Ult("libelle état_cjn", V("Etat") == CasierNeant ? "casier \"néant\"" : "casier \"à communiquer juge");
                    break;
                case "ACJNREJET_1_IMP":
                    flux.Etape("demandes rejetees", false).Operation("demandes rejetees").Ult("identifiant", gestion).Ult("patronyme", V("Patronyme")).Ult("prénoms", V("Prenoms"))
                        .Ult("date réception rejet", Jour(c["RejeteeLe"])).Ult("code rejet", V("LibelleRejet"));
                    break;
                default:
                    BulletinCasier(etapeAc!, V, new Dictionary<string, string>
                    {
                        ["NumChrono"] = V("Numero"), ["NomPatronymique"] = V("Patronyme"), ["Prenoms"] = V("Prenoms"), ["NomUsageOuEpouse"] = V("NomUsage"), ["NomPere"] = V("NomPere"), ["PrenomPere"] = V("PrenomsPere"),
                        ["NomMere"] = V("NomMere"), ["PrenomMere"] = V("PrenomsMere"),
                    }, Jour(c["DateNaissance"]), $"{greffe}-{V("Id")}-{V("NumeroTransmission")}".TrimEnd('-'), "NEANT");
                    break;
            }
        }
        return true;
    }

    /// <summary>Les bulletins des reponses recues (_RemplirMotCasier, RIG v2 2026.6.5) : l'etat civil est celui du flux, le lieu de naissance celui du casier ; « À COMMUNIQUER JUGE » ou « NEANT ».</summary>
    internal static async Task<XmlDocument> BulletinsCasierAsync(SqlConnection cn, string greffe, IReadOnlyList<(int Id, IReadOnlyDictionary<string, string> Flux)> reponses, CancellationToken ct)
    {
        var flux = new FluxXml("ACSCJN_1_IMP");
        var etape = flux.Etape("AC sans casier", false);
        var casiers = (await LignesAsync(cn, $"SELECT * FROM rcs.DemandeCasierNommee WHERE Id IN ({string.Join(", ", reponses.Select(r => r.Id))})", ct)).ToDictionary(c => (int)c["Id"]!);
        foreach (var (id, f) in reponses)
            BulletinCasier(etape, col => FluxModelesHtml.Texte(casiers[id][col]).Trim(), f,
                DateTime.TryParse(f["DateNaissance"], CultureInfo.InvariantCulture, DateTimeStyles.None, out var ne) && ne.Year > 1800 ? Jour(ne) : "", $"{greffe}-{id}-{f["idFlusor"]}", f["Reponse"] == "1" ? "À COMMUNIQUER JUGE" : "NEANT");
        return flux.Document;
    }

    private static void BulletinCasier(FluxXml.Noeud etape, Func<string, string> V, IReadOnlyDictionary<string, string> f, string naissance, string reference, string reponse)
        => etape.Operation("Identité de l'agent commercial").Ult("Identifiant AC", f["NumChrono"]).Ult("'nom'", "Nom :").Ult("patronyme", f["NomPatronymique"]).Ult("'prénom'", "Prénom :").Ult("prénoms", f["Prenoms"])
            .Ult("'nom d'usage'", "Nom d'usage :").Ult("nom d'usage", f["NomUsageOuEpouse"]).Ult("'date naissance'", "Né").Ult("'date naissance'", "née").Ult("'le'", "le").Ult("date naissance", naissance)
            .Ult("'lieu naissance'", "à").Ult("lieu de naissance", V("LieuNaissance")).Ult("arrondissement", V("ArrondissementNaissance")).Ult("département", V("DepartementNaissance")).Ult("pays", V("PaysNaissance"))
            .Ult("'nom père'", "Nom père :").Ult("nom du père", f["NomPere"]).Ult("'prénom père'", "Prénom père :").Ult("prénoms du père", f["PrenomPere"])
            .Ult("'nom mère'", "Nom mère :").Ult("nom de la mère", f["NomMere"]).Ult("'prénom mère'", "Prénom mère :").Ult("prénoms de la mère", f["PrenomMere"])
            .Ult("'service'", "Service :").Ult("service", "REGISTRE DU COMMERCE (INSCRIPTION)").Ult("'référence'", "V/Réf :").Ult("'motif'", "Motif :")
            .Ult("Référence casier", reference).Ult("néant", reponse);

    // ------------------------------------------------------------------------------------------------------------- LE REGISTRE GENERAL DE L'ENDETTEMENT (REGE)

    /// <summary>LENTREE_2 : une ligne par formalite de surete de la periode (inscription, mention, radiation), dans l'ordre ou le greffe les a faites. RIG v2 ne remplit le numero et le montant de l'inscription
    /// que pour la formalite d'inscription elle-meme ; ses creanciers et debiteurs sortent, selon la nature, d'une des trois operations du modele.</summary>
    private static async Task<bool> RegistreEndettementAsync(FluxXml flux, SqlConnection cn, IReadOnlyDictionary<string, string> p, CancellationToken ct)
    {
        if (Date(p, ParamDu) is not { } du || Date(p, ParamAu) is not { } au) return false;
        flux.Etape("registre des entrées", false).Operation("appel des ID sélectionnés").Ult("nom_registre", "REGISTRE GENERAL").Ult("libelle_ecran", $"DU {Jour(du)} AU {Jour(au)}");
        const string periode = "f.DateFormalite >= @du AND f.DateFormalite <= @au";
        var parties = (await LignesAsync(cn, $"""
            SELECT p.IdSurete, p.Qualite, p.Civilite, p.Designation, p.Denomination, p.IdAdresse, fj.AbregeFrancais AS Forme
            FROM rcs.PartieSureteNommee AS p LEFT JOIN ref.FormeJuridique AS fj ON fj.Code = p.FormeJuridique
            WHERE p.Qualite IN (N'Creancier', N'Debiteur') AND p.IdSurete IN (SELECT f.IdSurete FROM rcs.FormaliteSurete AS f WHERE {periode}) ORDER BY p.IdSurete, p.Ordre, p.Id
            """, ct, ("@du", du), ("@au", au))).ToLookup(x => ((int)x["IdSurete"]!, FluxModelesHtml.Texte(x["Qualite"])));
        foreach (var f in await LignesAsync(cn, $"""
            SELECT f.IdSurete, f.Nature, f.NumeroRegistre, f.DateFormalite, f.DateEffet, f.Texte, s.NumeroInscription, s.MontantTotal, s.Monnaie, t.LibelleEdition, t.LibelleDeveloppe
            FROM rcs.FormaliteSurete AS f JOIN rcs.Surete AS s ON s.Id = f.IdSurete LEFT JOIN rcs.TypeSurete AS t ON t.Code = s.TypeSurete WHERE {periode} ORDER BY f.Id
            """, ct, ("@du", du), ("@au", au)))
        {
            string V(string c) => FluxModelesHtml.Texte(f[c]).Trim();
            var (mention, radiation) = (V("Nature") == "Mention", V("Nature") == "Radiation");
            var inscription = !mention && !radiation;
            var etape = flux.Etape("collecte des données", false);
            etape.Operation("données du registre").Ult("Num reg", V("NumeroRegistre")).Ult("Numreg mma", mention ? V("NumeroRegistre") : "").Ult("Date for", Jour(f["DateFormalite"]))
                .Ult("N°INS", inscription ? V("NumeroInscription") : "")
                .Ult("nat formalite", mention ? "MENTION EN MARGE/ " + V("LibelleDeveloppe") : radiation ? "RADIATION TOTALE/ " + V("LibelleDeveloppe") : "INSCRIPTION/ " + V("LibelleEdition"))
                .Ult("montant", inscription && f["MontantTotal"] is decimal m ? MontantMnc(m) : "").Ult("monnaie", inscription ? V("Monnaie") : "")
                .Ult("'txtmention'", mention ? "|Mention : " : "").Ult("'txtrad'", radiation ? "|Radiation : " : "").Ult("date mention", mention ? Jour(f["DateEffet"]) : "").Ult("mention", mention ? V("Texte") : "")
                .Ult("Date rad", radiation ? Jour(f["DateEffet"]) : "").Ult("Texte Radiation", radiation ? V("Texte") : "");
            foreach (var c in parties[((int)f["IdSurete"]!, "Creancier")])
            {
                var (nom, civilite) = (FluxModelesHtml.Texte(c["Denomination"]).Trim(), FluxModelesHtml.Texte(c["Civilite"]).Trim());
                if (inscription) etape.Operation("identité créancier").Ult("nom du créancier", nom);
                else if (mention) etape.Operation("creancier MMA").Ult("civilité mma", civilite).Ult("nom du créancier mma", nom);
                else etape.Operation("edition données créancier rad.tot.").Ult("civilité rtt", civilite).Ult("nom du créancier/rrt", nom);
            }
            foreach (var d in parties[((int)f["IdSurete"]!, "Debiteur")])
            {
                var (operation, designation, denomination, forme, adresse) = inscription ? ("identité débiteur", "désignation du débiteur", "dénomination", "forme juridique", "ETIQUETTE D'ADRESSE")
                    : mention ? ("debiteur MMA", "désignation /mm", @"dénomination\mm", "forme juridique/mm", "adresse /mm") : ("edition données débiteur rad.tot.", "désignation rrt", "dénomination rrt", "forme juridique rtt", "adresse rrt");
                etape.Operation(operation).Ult(designation, FluxModelesHtml.Texte(d["Designation"]).Trim()).Ult(denomination, FluxModelesHtml.Texte(d["Denomination"]).Trim()).Ult(forme, FluxModelesHtml.Texte(d["Forme"]).Trim())
                    .Ult(adresse, d["IdAdresse"] is int a ? await EtiquetteAsync(cn, a, ct) : "");
            }
        }
        return true;
    }

    // ------------------------------------------------------------------------------------------------------------- LES CASIERS PAR ETAT (VCJNETAT)

    /// <summary>ACJNETAT : les casiers retenus au moment du geste (CASIERS), avec leur identifiant (dossier et rang, sinon la demande d'immatriculation de l'agent commercial) et leurs motifs de rejet.</summary>
    private static async Task<bool> CasiersParEtatAsync(FluxXml flux, SqlConnection cn, IReadOnlyDictionary<string, string> p, CancellationToken ct)
    {
        var ids = Identifiants(p, ParamCasiers);
        if (ids.Length == 0) return false;
        flux.Etape("Id selection casier / ETAT", false).Operation("ID selectionnes").Ult("etat_cjn", EtatsCasier.GetValueOrDefault(p.GetValueOrDefault(ParamEtat) ?? "", ""));
        var motifs = (await LignesAsync(cn, "SELECT Code, LibelleEdition FROM rcs.MotifRejetCasier", ct)).ToDictionary(m => FluxModelesHtml.Texte(m["Code"]).Trim(), m => FluxModelesHtml.Texte(m["LibelleEdition"]).Trim());
        foreach (var c in await LignesAsync(cn, $"""
            SELECT c.*, d.NumeroGestion, iac.NumeroDemande AS DemandeIac FROM rcs.DemandeCasierNommee AS c LEFT JOIN rcs.Action AS a ON a.Id = c.IdAction LEFT JOIN rcs.Dossier AS d ON d.Id = a.IdDossier
            OUTER APPLY (SELECT TOP (1) x.NumeroDemande FROM rcs.DemandeLiee AS x WHERE x.IdAction = a.Id AND x.CodeFonction = 'IAC' ORDER BY x.Id) AS iac
            WHERE c.Id IN ({string.Join(", ", ids)}) ORDER BY c.Id
            """, ct))
        {
            string V(string col) => FluxModelesHtml.Texte(c[col]).Trim();
            flux.Etape("Casier / ETAT_CJN", false).Operation("casier judiciaire").Ult("identifiant", V("NumeroGestion").Length > 0 ? $"{V("NumeroGestion")}/{V("Ordre")}" : V("DemandeIac"))
                .Ult("patronyme", V("Patronyme")).Ult("prénoms", V("Prenoms")).Ult("date d'envoi", Jour(c["EnvoyeeLe"])).Ult("date retour", Jour(c["RecueLe"])).Ult("date rejet", Jour(c["RejeteeLe"]))
                .Ult("code rejet", MotifsRejet(V("CodesRejet"), motifs));
        }
        return true;
    }

    /// <summary>R0CODANO : les codes se suivent deux caracteres par deux, « 00 » pour rien.</summary>
    private static string MotifsRejet(string codes, Dictionary<string, string> motifs)
    {
        if (codes.Length == 0) return "";
        var connus = codes.Chunk(2).Select(c => new string(c)).Where(c => c != "00").Select(c => motifs.GetValueOrDefault(c, "")).Where(l => l.Length > 0).ToList();
        return connus.Count > 0 ? string.Join("|", connus) : codes.Trim('0').Length == 0 ? "" : $"Code(s) rejet(s) inconnu(s) : {codes}";
    }

    /// <summary>R_ETATCJN_EXHAUSTIF_EDIT de RIG v2 : l'etat, tel que la liste l'ecrit.</summary>
    private static readonly Dictionary<string, string> EtatsCasier = new()
    {
        ["0"] = "à envoyer par la poste", ["1"] = "à envoyer au CJN", ["2"] = "rejet casier (à corriger)", ["3"] = "à recevoir par courrier", ["4"] = "consulter le parquet", ["5"] = "en attente d'une réponse",
        ["6"] = "modification en cours", ["7"] = "radiation en cours", ["8"] = "reçus : néant", ["9"] = "terminer, à archiver",
    };

    /// <summary>ETAT_CJN de RIG v2 (CasierJudiciaireEtat) : « 8 » pas de casier, « 3 » a communiquer au juge, « 2 » rejet a corriger.</summary>
    internal const string CasierNeant = "8", CasierACommuniquer = "3", CasierRejete = "2";
}
