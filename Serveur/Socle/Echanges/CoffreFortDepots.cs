using System.Data;
using System.Globalization;
using System.IO.Compression;
using System.Text;
using System.Text.RegularExpressions;
using System.Xml;
using Microsoft.Data.SqlClient;
using PdfSharp.Pdf;
using PdfSharp.Pdf.IO;
using RigV3.Serveur.Numerotation.Compteur;
using RigV3.Serveur.Socle.EcransGeneres;

namespace RigV3.Serveur.Socle.Echanges;

/// <summary>
/// LE COFFRE-FORT ELECTRONIQUE (CFEC) : le greffe remet ordonnances, jugements, courriers et certificats de depot aux mandataires, au parquet, au Tresor.
/// Lot 20 du plan-30d57fd7. Les trois retours et le traitement planifie : CoffreFortRetours.cs ; l'ecran : EcransMain\LectureCoffreFort.cs, EcritureCoffreFort.cs.
///
/// SOURCES (RIG v2 2026.6.5) :
///   1. CREER : Outils\Exe\Batch\EditionLot2EnvoiCoffreFort\EnvoiCoffreFort.cs. Toute edition cochee « envoi au coffre » (DMNED_ENVOI_AU_COFFRE), emise (phase E),
///      devient un depot (DEMAT_CFEC, etat 2) ; les editions d'une meme demande, d'un meme destinataire et d'une meme nature n'en font qu'un (DEMAT_CFEC_DMNED).
///   2. ENVOYER : Edi\DLL\EdiMetier\EdiCoffreFort\CoffreFortEdiSortant.cs (choix, piece, reunion en ZIP), CoffreFortDepotDocXml.cs (le XML cfec_depot_documents).
/// CE QUE LA V3 FAIT AUTREMENT : la case a decocher est verifiee dans la meme transaction que l'ajout du depot : deux passages au meme instant ne creent pas deux depots.
/// NON REPRIS : la lettre d'accompagnement (VGPRM_PARAMETRE_EDITION_CFEC) d'une ordonnance numerisee d'une ancienne nature : le depot passe en erreur, avec ce motif.
/// </summary>
public static class DepotsCoffreFort
{
    public const string CodeEnvoi = "DEMAT_COFFRE_FORT", Plateforme = "CFEC", CodeNumTransmission = "DEDOCCFEC", Version = "V2017.01";
    public const string AEnvoyer = "2", Envoye = "3", Valide = "4", ErreurEnvoi = "8", Rejete = "9";
    private const string PhaseErreur = "EZ", Courrier = "COURRIER", NomInconnu = "nom affaire inconnu";
    /// <summary>EnvoiCoffreFort.cs : 500 demandes par passage ; FICHIER_SORTANT : 999 depots par fichier.</summary>
    private const int Demandes = 500, Paquet = 999;

    // ================================================================================================= 1. CREER

    private const string Dues = """
        FROM v2.DEMANDE_EDITION AS e WHERE e.DMNED_ENVOI_AU_COFFRE = 1 AND ISNULL(e.DMNED_ENVOI_PAR_MAIL, 0) = 0 AND e.DMNED_BATCH_POST_EDITION IS NULL AND e.DMNED_ID_DMND IS NOT NULL
          AND NOT EXISTS (SELECT 1 FROM v2.DEMANDE_EDITION AS x WHERE x.DMNED_ID_DMND = e.DMNED_ID_DMND AND x.DMNED_ENVOI_AU_COFFRE = 1 AND ISNULL(x.DMNED_PHASE_TRAITEMENT, '') <> 'E')
        """;

    private sealed record Edition(int Id, string Nature, string? Coffre, string Designation, string? Source, string? IdSource, string? Destinataire, string? IdDestinataire, string Libelle, DateTime? Generee, string? Agent)
    {
        public string? Role { get; init; }
    }

    /// <summary>EnvoiCoffreFort.EnvoyerCoffre : les depots des editions cochees. Rend ce qui n'a pas pu etre depose, a dire au journal.</summary>
    public static async Task<(int Crees, int Relances, IReadOnlyList<string> ADire)> CreerAsync(SqlConnection baseGreffe, string greffe, DistributeurNumeros numeros, Func<DateTime> maintenant, CancellationToken ct)
    {
        var (crees, relances, aDire) = (0, 0, new List<string>());
        foreach (var demande in await IdsAsync(baseGreffe, $"SELECT DISTINCT TOP ({Demandes}) e.DMNED_ID_DMND {Dues} ORDER BY e.DMNED_ID_DMND", ct))
        {
            var groupes = new List<List<Edition>>();
            await using (var tx = (SqlTransaction)await baseGreffe.BeginTransactionAsync(ct))
            {
                var geste = MessagesExtelia.Geste(baseGreffe, tx, maintenant(), numeros);
                var editions = new List<Edition>();
                await using (var r = await geste.LireAsync("""
                    SELECT DMNED_ID_DMNED, DMNED_CODE_CFECP, DMNED_NOM_COFFRE_FORT, DMNED_DESIGNATION_DESTINATAIRE, DMNED_CODE_ENTITE_SOURCE, DMNED_VALEUR_ID_SOURCE, DMNED_CODE_ENTITE_DESTINATAIRE,
                           DMNED_VALEUR_ID_DESTINATAIRE, DMNED_LIBELLE_DOCUMENT, DMNED_DATE_PRE_GENERATION, DMNED_UTILISATEUR
                    FROM v2.DEMANDE_EDITION WITH (UPDLOCK) WHERE DMNED_ID_DMND = @d AND DMNED_ENVOI_AU_COFFRE = 1 AND ISNULL(DMNED_ENVOI_PAR_MAIL, 0) = 0 AND DMNED_BATCH_POST_EDITION IS NULL AND DMNED_PHASE_TRAITEMENT = 'E'
                    ORDER BY DMNED_ID_DMNED
                    """, ct, new SqlParameter("@d", demande)))
                    while (await r.ReadAsync(ct))
                    {
                        string? T(int i) => (r[i] as string)?.Trim();
                        editions.Add(new(r.GetInt32(0), T(1) is { Length: > 0 } n ? n : Courrier, T(2), T(3) ?? "", T(4), T(5), T(6), T(7), r[8] as string ?? "", r[9] as DateTime?, T(10)));
                    }
                var cles = new Dictionary<string, List<Edition>>();
                foreach (var lue in editions)
                {
                    if (lue.Coffre is null)
                    {
                        await EnErreurAsync(geste, [lue], ct);
                        aDire.Add($"Coffre-fort : l'édition {lue.Id} du greffe {greffe} ne peut pas être envoyée au coffre (son destinataire n'a pas de coffre)");
                        continue;
                    }
                    // Deja deposee : le meme depot repart.
                    var repris = await geste.EcrireAsync("""
                        UPDATE c SET CFEC_ETAT = '2', CFEC_DATE_TRAITEMENT_RIG = @le, CFEC_USER_TRAITEMENT_RIG = ISNULL(@qui, c.CFEC_USER_TRAITEMENT_RIG)
                        FROM v2.DEMAT_CFEC AS c WHERE c.CFEC_NATURE_DOC = @n AND c.CFEC_ID_CFEC IN (SELECT l.DCNED_ID_CFEC FROM v2.DEMAT_CFEC_DMNED AS l WHERE l.DCNED_ID_DMNED = @e)
                        """, ct, new SqlParameter("@le", geste.Maintenant), new SqlParameter("@qui", (object?)lue.Agent ?? DBNull.Value), new SqlParameter("@n", lue.Nature), new SqlParameter("@e", lue.Id));
                    if (repris > 0)
                    {
                        await geste.EcrireAsync("UPDATE v2.DEMANDE_EDITION SET DMNED_ENVOI_AU_COFFRE = 0, DMNED_CODE_CFECP = @n WHERE DMNED_ID_DMNED = @e", ct, new SqlParameter("@n", lue.Nature), new SqlParameter("@e", lue.Id));
                        relances += repris;
                        continue;
                    }
                    var edition = lue with { Role = await RoleAsync(geste, lue.Source, lue.IdSource, ct) };
                    var cle = string.Join('-', edition.Role, edition.Coffre, edition.Nature, edition.Designation).ToLowerInvariant();
                    if (!cles.TryGetValue(cle, out var groupe)) { cles[cle] = groupe = []; groupes.Add(groupe); }
                    groupe.Add(edition);
                }
                await tx.CommitAsync(ct);
            }
            foreach (var groupe in groupes)
            {
                string? erreur = null;
                await using (var tx = (SqlTransaction)await baseGreffe.BeginTransactionAsync(ct))
                {
                    var geste = MessagesExtelia.Geste(baseGreffe, tx, maintenant(), numeros);
                    try
                    {
                        if (groupe[0].IdDestinataire is null) throw new InvalidOperationException("le destinataire n'est pas renseigné");
                        await DeposerAsync(geste, demande, groupe, ct);
                        await tx.CommitAsync(ct);
                        crees++;
                    }
                    catch (Exception e) when (e is SqlException or InvalidOperationException)
                    {
                        await tx.RollbackAsync(CancellationToken.None);
                        erreur = e.Message;
                    }
                }
                if (erreur is null) continue;
                await using (var tx = (SqlTransaction)await baseGreffe.BeginTransactionAsync(ct))
                {
                    await EnErreurAsync(MessagesExtelia.Geste(baseGreffe, tx, maintenant(), numeros), groupe, ct);
                    await tx.CommitAsync(ct);
                }
                aDire.Add($"Coffre-fort, greffe {greffe}, édition{(groupe.Count > 1 ? "s" : "")} {string.Join(", ", groupe.Select(e => e.Id))} : {erreur}");
            }
        }
        return (crees, relances, aDire);
    }

    /// <summary>_erreur : la case reste cochee, la phase « EZ » l'ecarte des passages suivants jusqu'a ce que l'agent reprenne l'edition.</summary>
    private static async Task EnErreurAsync(GesteEnCours geste, IEnumerable<Edition> editions, CancellationToken ct)
    {
        foreach (var e in editions)
            await geste.EcrireAsync("UPDATE v2.DEMANDE_EDITION SET DMNED_PHASE_TRAITEMENT = @p, DMNED_CODE_CFECP = @n WHERE DMNED_ID_DMNED = @e AND DMNED_ENVOI_AU_COFFRE = 1", ct,
                new SqlParameter("@p", PhaseErreur), new SqlParameter("@n", e.Nature), new SqlParameter("@e", e.Id));
    }

    private static async Task DeposerAsync(GesteEnCours geste, int demande, List<Edition> groupe, CancellationToken ct)
    {
        var e = groupe[0];
        string? indicatif;
        await using (var r = await geste.LireAsync("SELECT NumeroIndicatif FROM rcs.Demande WHERE Id = @d", ct, new SqlParameter("@d", demande)))
            indicatif = await r.ReadAsync(ct) ? (r[0] as string)?.Trim() : null;
        var numero = new[] { indicatif, e.Role, e.Source }.FirstOrDefault(n => !string.IsNullOrEmpty(n)) ?? "non renseigné";
        var (type, code, id) = Destinataire(e.Destinataire ?? "", e.IdDestinataire!);
        var depot = await geste.InsererAsync("v2.DEMAT_CFEC", "CFEC_ID_CFEC", new Dictionary<string, object?>
        {
            ["CFEC_DATE_CREATION"] = geste.Maintenant, ["CFEC_DATE_TRAITEMENT_RIG"] = geste.Maintenant, ["CFEC_USER_TRAITEMENT_RIG"] = e.Agent ?? MessagesExtelia.AgentEdi, ["CFEC_ETAT"] = AEnvoyer,
            ["CFEC_NATURE_DOC"] = e.Nature, ["CFEC_ID_ENTITE"] = e.Id, ["CFEC_TYPE_ENTITE"] = "EDITION", ["CFEC_NUM_ENTITE"] = FluxEntrants.Couper(numero, 50),
            ["CFEC_NOM_DOCUMENT_DS_COFFRE"] = FluxEntrants.Couper($"{numero} {e.Libelle} {(e.Generee ?? new DateTime(1800, 1, 1)).ToString("dd/MM/yyyy HH:mm:ss", CultureInfo.InvariantCulture)}", 255),
            ["CFEC_DOC_PRIORITAIRE"] = false, ["CFEC_DATE_DOCUMENT"] = e.Generee ?? geste.Maintenant, ["CFEC_TYPE_DE_DESTINATAIRE"] = type, ["CFEC_CODE_DESTINATAIRE"] = code, ["CFEC_ID_DESTINATAIRE"] = id,
        }, ct);
        foreach (var x in groupe)
        {
            await geste.InsererAsync("v2.DEMAT_CFEC_DMNED", "DCNED_ID_DCNED", new Dictionary<string, object?> { ["DCNED_ID_DMNED"] = x.Id, ["DCNED_ID_CFEC"] = depot }, ct);
            if (await geste.EcrireAsync("UPDATE v2.DEMANDE_EDITION SET DMNED_ENVOI_AU_COFFRE = 0, DMNED_CODE_CFECP = @n WHERE DMNED_ID_DMNED = @e AND DMNED_ENVOI_AU_COFFRE = 1", ct,
                    new SqlParameter("@n", x.Nature), new SqlParameter("@e", x.Id)) != 1)
                throw new InvalidOperationException($"l'édition {x.Id} vient d'être déposée ou retirée par un autre poste");
        }
    }

    /// <summary>DematCFEC.CreateDematCfec : le destinataire d'une edition, dit comme le coffre le connait.</summary>
    internal static (string Type, string? Code, int Id) Destinataire(string code, string valeur)
    {
        if (code.StartsWith("INST_", StringComparison.Ordinal)) return (valeur, null, 0);
        var type = code switch { "MAH" or "CON" => "MACO", "MDJ" or "MJ" or "RDC" or "LIQ" or "LQJ" => "MDJ", _ => code };
        return (type, valeur, int.TryParse(valeur, NumberStyles.Integer, CultureInfo.InvariantCulture, out var id) ? id : 0);
    }

    // ------------------------------------------------------------------------------------------------- l'affaire d'une edition

    private const string AffaireDEvenement = """
        SELECT TOP (1) CASE WHEN IdInstance IS NOT NULL THEN 'I' WHEN IdProcedure IS NOT NULL THEN 'C' WHEN IdPrevention IS NOT NULL THEN 'P' WHEN IdMesure IS NOT NULL THEN 'M' END,
               COALESCE(IdInstance, IdProcedure, IdPrevention, IdMesure) FROM pcol.Evenement WHERE Id = 
        """;

    /// <summary>L'affaire dont un evenement, une decision, un depot... est la piece ; null si rien n'est trouve. <paramref name="mere"/> : par EntiteMere.GetEntiteMere (l'identifiant d'abord, le
    /// numero source ensuite), sinon par DematCFEC.GetNOM_AFF (le numero source).</summary>
    private static async Task<(char Type, int Id)?> AffaireAsync(GesteEnCours geste, string code, string valeur, bool mere, CancellationToken ct)
    {
        int? n = int.TryParse(valeur, NumberStyles.Integer, CultureInfo.InvariantCulture, out var i) && i > 0 ? i : null;
        // La table designee par son identifiant (un entier) ou par son numero source.
        string Par(string choix, string table, string id, string source) => $"SELECT TOP (1) {choix} FROM {table} WHERE " + (mere && n is not null ? $"{id} = @n" : $"{source} = @v");
        var sql = code switch
        {
            "INSTANCE" => Par("'I', INSTN_ID_INSTN", "v2.INSTANCE", "INSTN_ID_INSTN", "INSTN_NUMERO_SOURCE"),
            "PROC_COLL" or "PROCEDURE_COLLECTIVE" => Par("'C', Id", "pcol.ProcedureCollective", "Id", "NumeroSource"),
            "PREVENTION" => Par("'P', PREVE_ID_PREVE", "v2.PREVENTION", "PREVE_ID_PREVE", "PREVE_NUMERO_SOURCE"),
            "MESURE" => Par("'M', MSINS_ID_MSINS", "v2.MESURE", "MSINS_ID_MSINS", "MSINS_NUMERO_SOURCE"),
            "DECI_JUDICIAIRE" => "SELECT TOP (1) 'I', DCJDC_ID_INSTN FROM v2.DECISION_JUDICIAIRE WHERE DCJDC_NUMERO_SOURCE = @v",
            "DECISION_JUD" or "REDA_DECI_JUD" => "SELECT 'I', DCJDC_ID_INSTN FROM v2.DECISION_JUDICIAIRE WHERE DCJDC_ID_DCJDC = @n",
            "PARTIE" when mere => "SELECT TOP (1) 'I', PRT_ID_INSTN FROM v2.PARTIE WHERE PRT_NUMERO_SOURCE = @v",
            "MDJ" when mere => "SELECT TOP (1) 'C', IdProcedure FROM pcol.MandataireDesigne WHERE IdMandataireJudiciaire = @n AND IdProcedure IS NOT NULL ORDER BY Id",
            "MAH" when mere => "SELECT TOP (1) 'P', IdPrevention FROM pcol.MandataireDesigne WHERE IdMandataireJudiciaire = @n AND IdPrevention IS NOT NULL ORDER BY Id",
            "ADJ" when mere => "SELECT TOP (1) 'C', d.IdProcedure FROM pcol.MandataireDesigne AS d JOIN pcol.MandataireNomme AS m ON m.Id = d.IdMandataireJudiciaire WHERE m.Abrege = @v AND d.IdProcedure IS NOT NULL ORDER BY d.Id",
            "CON" when mere => "SELECT TOP (1) 'P', d.IdPrevention FROM pcol.MandataireDesigne AS d JOIN pcol.MandataireNomme AS m ON m.Id = d.IdMandataireJudiciaire WHERE m.Abrege = @v AND d.IdPrevention IS NOT NULL ORDER BY d.Id",
            "EVT_PROC" => AffaireDEvenement + "(SELECT TOP (1) Id FROM pcol.Evenement WHERE NumeroSource = @v)",
            // La piece mere cherche un depot par son NUMERO : son numero source n'en trouve aucun, et l'edition n'a pas d'affaire.
            "DEPOT_PC" => AffaireDEvenement + $"(SELECT TOP (1) IdEvenement FROM pcol.DepotProcedure WHERE {(mere ? "NumeroDepot" : "NumeroSource")} = @v)",
            "BODACC" => AffaireDEvenement + $"({Par("BDCCR_ID_EVNPR", "v2.BODACC", "BDCCR_ID_BDCCR", "BDCCR_NUMERO_SOURCE")})",
            "PUBLICITE" => AffaireDEvenement + "(SELECT TOP (1) PBLCT_ID_EVNPR FROM v2.PUBLICITE WHERE PBLCT_NUMERO_SOURCE = @v)",
            "CJ" when mere => AffaireDEvenement + "(SELECT IdEvenement FROM rcs.DemandeCasier WHERE Id = @n)",
            _ => null,
        };
        if (code == "VIDIGED_INDEX")
        {
            int? evenement = null, decision = null, entite = null;
            string? type = null;
            await using (var r = await geste.LireAsync("SELECT VGIDX_ID_EVNPR, VGIDX_ID_DCJDC, VGIDX_TYPE_ENTITE, VGIDX_ID_ENTITE FROM v2.VIDIGED_INDEX WHERE VGIDX_ID_VGIDX = @n", ct, Entier("@n", n)))
                if (await r.ReadAsync(ct)) (evenement, decision, type, entite) = (r[0] as int?, r[1] as int?, (r[2] as string)?.Trim(), r[3] as int?);
            if (evenement is { } ev) return await CibleAsync(geste, AffaireDEvenement + "@n", "", ev, ct);
            if (decision is { } d) return await AffaireAsync(geste, "DECISION_JUD", d.ToString(CultureInfo.InvariantCulture), mere, ct);
            return entite is { } x ? type switch { "INSTANCE" => ('I', x), "PROCEDURE_COLLECTIVE" => ('C', x), "PREVENTION" => ('P', x), "MESURE" => ('M', x), _ => null } : null;
        }
        return sql is null ? null : await CibleAsync(geste, sql, valeur, n, ct);
    }

    private static async Task<(char Type, int Id)?> CibleAsync(GesteEnCours geste, string sql, string valeur, int? n, CancellationToken ct)
    {
        await using var r = await geste.LireAsync(sql, ct, new SqlParameter("@v", valeur), Entier("@n", n));
        return await r.ReadAsync(ct) && !r.IsDBNull(0) && !r.IsDBNull(1) ? (r.GetString(0)[0], r.GetInt32(1)) : null;
    }

    private static SqlParameter Entier(string nom, int? n) => new(nom, SqlDbType.Int) { Value = (object?)n ?? DBNull.Value };

    /// <summary>EntiteMere.NumeroRole : le numero de l'affaire de l'edition, vide si elle n'en designe aucune.</summary>
    private static async Task<string> RoleAsync(GesteEnCours geste, string? source, string? valeur, CancellationToken ct)
        => string.IsNullOrEmpty(source) || string.IsNullOrEmpty(valeur) || await AffaireAsync(geste, source, valeur, true, ct) is not { } a ? "" : (await NomEtRoleAsync(geste, a, ct))?.Role ?? "";

    private static async Task<(string Role, string? Nom)?> NomEtRoleAsync(GesteEnCours geste, (char Type, int Id) affaire, CancellationToken ct)
    {
        var sql = affaire.Type switch
        {
            'I' => "SELECT INSTN_NUM_ROLE, INSTN_NOM_COURANT FROM v2.INSTANCE WHERE INSTN_ID_INSTN = @id",
            'C' => "SELECT NumeroProcedure, NomAffaire FROM pcol.ProcedureCollective WHERE Id = @id",
            'P' => "SELECT PREVE_NUM_PRV, PREVE_NOM_AFFAIRE FROM v2.PREVENTION WHERE PREVE_ID_PREVE = @id",
            _ => "SELECT m.MSINS_NUM_MESURE, i.INSTN_NOM_COURANT FROM v2.MESURE AS m LEFT JOIN v2.INSTANCE AS i ON i.INSTN_ID_INSTN = m.MSINS_ID_INSTN WHERE m.MSINS_ID_MSINS = @id",
        };
        await using var r = await geste.LireAsync(sql, ct, new SqlParameter("@id", affaire.Id));
        return await r.ReadAsync(ct) ? ((r[0] as string)?.Trim() ?? "", (r[1] as string)?.Trim()) : null;
    }

    // ================================================================================================= 2. LE XML

    /// <summary>Un depot de DEMAT_CFEC.</summary>
    internal sealed record Depot(int Id, string Nature, int IdEntite, string TypeEntite, string Numero, string? Description, string TypeDestinataire, string? CodeDestinataire, int IdDestinataire, bool Prioritaire,
                                 DateTime Date, string? Document, int? Evenement, int? Decision, int? DecisionNumerisee, int? Audience);

    /// <summary>Ce que le XML dit d'un depot ; une valeur nulle n'y est pas ecrite.</summary>
    internal sealed record Contenu(string NomCoffre, string TypeDestinataire, string NomDocument, string Description, IReadOnlyList<(string Code, string Valeur)> Donnees, bool Prioritaire, string Reference);

    internal static async Task<Depot> LireAsync(GesteEnCours geste, int id, CancellationToken ct)
    {
        await using var r = await geste.LireAsync("""
            SELECT CFEC_NATURE_DOC, CFEC_ID_ENTITE, CFEC_TYPE_ENTITE, CFEC_NUM_ENTITE, CFEC_DESCRIPTION, CFEC_TYPE_DE_DESTINATAIRE, CFEC_CODE_DESTINATAIRE, CFEC_ID_DESTINATAIRE, CFEC_DOC_PRIORITAIRE, CFEC_DATE_DOCUMENT,
                   CONVERT(varchar(36), CFEC_GUID_DOCUMENT), CFEC_ID_EVENEMENT_PROCEDURE, CFEC_ID_DECISION_JUDICIAIRE, CFEC_ID_DECISION_JUDICIAIRE_NUMERISE, CFEC_ID_AUDIENCE_CABINET
            FROM v2.DEMAT_CFEC WHERE CFEC_ID_CFEC = @id
            """, ct, new SqlParameter("@id", id));
        if (!await r.ReadAsync(ct)) throw new InvalidOperationException($"Le dépôt {id} n'existe plus");
        string? T(int i) => (r[i] as string)?.Trim();
        return new(id, T(0) ?? "", r.GetInt32(1), T(2) ?? "", T(3) ?? "", T(4), T(5) ?? "", T(6), r[7] as int? ?? 0, r[8] is true, r.GetDateTime(9), T(10), r[11] as int?, r[12] as int?, r[13] as int?, r[14] as int?);
    }

    /// <summary>Le coffre du destinataire et la famille ou le portail le range (DematCFEC.NomCoffre, CoffreFortDepotDocXml : typeDeDestinataire).</summary>
    private static async Task<(string? Nom, string? Famille)> CoffreAsync(GesteEnCours geste, Depot d, CancellationToken ct)
    {
        var institution = d.IdDestinataire == 0 && string.IsNullOrEmpty(d.CodeDestinataire);
        var sql = institution ? "SELECT DTINS_NOM_COFFRE, DTINS_TYPE_COFFRE_EXPERIAN FROM v2.DESTINATAIRE_INSTITUTIONNEL WHERE DTINS_CODE = @t"
            : (d.IdDestinataire == 0 ? "SELECT (SELECT TOP (1) h.NomCoffre FROM pcol.IntervenantProcedure AS p JOIN rcs.IntervenantHabituel AS h ON h.Id = p.IdRepertoire WHERE p.NumeroSource = @c)"
                                     : "SELECT (SELECT NomCoffre FROM pcol.MandataireNomme WHERE Id = @i)")
              + (d.TypeDestinataire == "MACO" ? ", 'AJMJ'" : ", (SELECT TypeCoffre FROM pcol.FonctionOrgane WHERE Code = @t)");
        await using var r = await geste.LireAsync($"SELECT x.Nom, t.TP_CFEC_LIBELLE FROM ({sql}) AS x (Nom, Famille) LEFT JOIN v2.TYPE_CFEC AS t ON t.TP_CFEC_TYPE_COFFRE_EXPERIAN = x.Famille", ct,
            new SqlParameter("@t", d.TypeDestinataire), new SqlParameter("@c", (object?)d.CodeDestinataire ?? DBNull.Value), new SqlParameter("@i", d.IdDestinataire));
        return await r.ReadAsync(ct) ? ((r[0] as string)?.Trim(), (r[1] as string)?.Trim()) : (null, null);
    }

    private static async Task<object?[]?> LigneAsync(GesteEnCours geste, string sql, CancellationToken ct, params SqlParameter[] p)
    {
        await using var r = await geste.LireAsync(sql, ct, p);
        return await r.ReadAsync(ct) ? [.. Enumerable.Range(0, r.FieldCount).Select(i => r.IsDBNull(i) ? null : r.GetValue(i) is string s ? s.Trim() : r.GetValue(i))] : null;
    }

    private const string LigneInstance = "SELECT INSTN_ID_INSTN, INSTN_ID_PRCLL, INSTN_ID_PREVE, INSTN_NUM_ROLE, INSTN_NOM_COURANT, INSTN_NATURE_AFFAIRE FROM v2.INSTANCE WHERE ",
        LignePc = "SELECT Id, NumeroProcedure, NomAffaire FROM pcol.ProcedureCollective WHERE ", LignePrevention = "SELECT PREVE_ID_PREVE, PREVE_NUM_PRV, PREVE_NOM_AFFAIRE FROM v2.PREVENTION WHERE ";

    /// <summary>CoffreFortDepotDocXml : l'affaire du depot, son nom, ses donnees, dans l'ordre du XML.</summary>
    internal static async Task<Contenu> ContenuAsync(GesteEnCours geste, Depot d, CancellationToken ct)
    {
        var (nomCoffre, famille) = await CoffreAsync(geste, d, ct);
        var audience = d.TypeEntite is "AUDIENCE" or "CABINET";

        // L'affaire est cherchee par son numero : celle d'une procedure ou d'une prevention quand le role est une instance qui y est liee.
        object?[]? pc, prevention, instance = await LigneAsync(geste, LigneInstance + "INSTN_NUM_ROLE = @n", ct, new SqlParameter("@n", d.Numero));
        if (instance is not null)
            (prevention, pc) = (instance[2] is int p ? await LigneAsync(geste, LignePrevention + "PREVE_ID_PREVE = @i", ct, new SqlParameter("@i", p)) : null,
                                instance[1] is int c ? await LigneAsync(geste, LignePc + "Id = @i", ct, new SqlParameter("@i", c)) : null);
        else
            (prevention, pc) = (await LigneAsync(geste, LignePrevention + "PREVE_NUM_PRV = @n", ct, new SqlParameter("@n", d.Numero)), await LigneAsync(geste, LignePc + "NumeroProcedure = @n", ct, new SqlParameter("@n", d.Numero)));

        // La nature, telle que le coffre la connait, et s'il faut lui dire l'affaire.
        var nature = d.TypeEntite is "EDITION" or "MIGRATION" ? d.Nature
            : d.TypeEntite == "DECISION_JUDICIAIRE" || d.TypeEntite is not ("AUDIENCE" or "CABINET" or "EVENEMENT_PROCEDURE" or "DECISION_JUDICIAIRE_NUM") && d.Decision is not null
                ? (await LigneAsync(geste, "SELECT R_TYPEDECISI_TYPE_DECISION_COFFRE FROM v2.TYPE_DECISION WHERE R_TYPEDECISI_VALEUR = @n", ct, new SqlParameter("@n", d.Nature)))?[0] as string ?? ""
                : (await LigneAsync(geste, "SELECT TOP (1) VGPRM_EXPERIAN_COFFRE FROM v2.VIDIGED_PARAMETRAGE WHERE VGPRM_TYPE = 'NATURE_DOC' AND VGPRM_CODE = @n", ct, new SqlParameter("@n", d.Nature)))?[0] as string ?? "";
        var parametre = await LigneAsync(geste, "SELECT TOP (1) CFECP_LIBELLE, CFECP_NUM_AFFAIRE_OBLIGATOIRE FROM v2.DEMAT_CFEC_PARAMETRAGE WHERE CFECP_CODE = @n", ct, new SqlParameter("@n", nature));
        var libelle = parametre?[0] as string;

        var donnees = new List<(string, string)>();
        void Donnee(string code, string? valeur) { if (!string.IsNullOrEmpty(valeur)) donnees.Add((code, valeur)); }
        Donnee("TYPE_DOC", libelle);
        if (d.TypeEntite == "EDITION" || parametre?[1] is true)
        {
            var nom = await NomAffaireAsync(geste, d, ct);
            if (string.IsNullOrEmpty(nom)) nom = instance is not null ? instance[4] as string : prevention is not null ? prevention[2] as string : pc is not null ? pc[2] as string : NomInconnu;
            nom = Remplacer(nom ?? "").Replace('|', '-');
            if (Encoding.UTF8.GetByteCount(nom) - 255 is > 0 and var trop) nom = nom[..^Math.Min(trop, nom.Length)];
            Donnee("NOM_AFF", nom);
            Donnee("NUMERO_AFF", prevention?[1] is string { Length: > 0 } np ? np : pc?[1] is string { Length: > 0 } nc ? nc : d.Numero);
            Donnee("NUM_SIREN", await SirenAsync(geste, d.IdEntite, ct));
        }
        Donnee("ANNEE_REF", d.Date.Year.ToString(CultureInfo.InvariantCulture));
        if (!audience || d.Audience is not null)
        {
            var chiffres = await ChiffresAsync(geste, d, instance, ct);
            Donnee("CHIFF_AFF", chiffres?[0] is { } ca ? Math.Truncate(Convert.ToDecimal(ca, CultureInfo.InvariantCulture)).ToString(CultureInfo.InvariantCulture) : null);
            Donnee("EFFECT_ENT", chiffres?[1] is { } s ? Convert.ToString(s, CultureInfo.InvariantCulture) : null);
        }
        Donnee("TYPE_PROC", "Procédures Commerciales");

        var jour = d.Date.ToString("dd-MM-yyyy", CultureInfo.InvariantCulture);
        var description = audience ? $"{d.Description} le {d.Date.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture)}"
            : Remplacer(FluxEntrants.Couper($"{d.Numero} {d.Nature} {jour.Replace('-', '/')} {d.TypeDestinataire}", 500));
        var reference = $"{d.Numero} {d.TypeDestinataire} ({nomCoffre}) {d.Nature} {libelle}";
        return new(nomCoffre ?? throw new InvalidOperationException("Le destinataire n'a pas de coffre-fort électronique"), famille ?? "", await NomDocumentAsync(geste, d, nature, pc, prevention, instance, ct), description, donnees, d.Prioritaire, reference);
    }

    /// <summary>Le nom du document dans le coffre : l'affaire, la nature et, pour un certificat de depot seul, la categorie du depot ; 150 caracteres au plus.</summary>
    private static async Task<string> NomDocumentAsync(GesteEnCours geste, Depot d, string nature, object?[]? pc, object?[]? prevention, object?[]? instance, CancellationToken ct)
    {
        var affaire = instance is null ? null : (await LigneAsync(geste, "SELECT R_NATUREAFFA_LIBELLE_ECRAN FROM v2.NATURE_AFFAIRE WHERE R_NATUREAFFA_VALEUR = @v", ct, new SqlParameter("@v", instance[5] ?? DBNull.Value)))?[0] as string;
        string nom;
        if ((pc ?? prevention) is { } liee)
        {
            string? categorie = null;
            if (d.TypeEntite == "EDITION")
            {
                var editions = new List<(string?, string?)>();
                await using (var r = await geste.LireAsync("""
                    SELECT e.DMNED_CODE_ENTITE_SOURCE, e.DMNED_VALEUR_ID_SOURCE FROM v2.DEMAT_CFEC_DMNED AS l JOIN v2.DEMANDE_EDITION AS e ON e.DMNED_ID_DMNED = l.DCNED_ID_DMNED WHERE l.DCNED_ID_CFEC = @c
                    """, ct, new SqlParameter("@c", d.Id)))
                    while (await r.ReadAsync(ct)) editions.Add(((r[0] as string)?.Trim(), (r[1] as string)?.Trim()));
                if (editions is [("DEPOT_PC", { } source)])
                    categorie = (await LigneAsync(geste, "SELECT TOP (1) c.Libelle FROM pcol.DepotProcedure AS p JOIN rcs.CategorieDepot AS c ON c.Code = p.CategorieDepot WHERE p.NumeroSource = @s", ct, new SqlParameter("@s", source)))?[0] as string;
            }
            nom = $"{liee[1]}_{liee[2]}_{nature}{(string.IsNullOrEmpty(categorie) ? "" : "_" + categorie)}" + (instance is null ? $"_{d.TypeDestinataire}" : $"_{affaire}_{d.TypeDestinataire}-{instance[3]}");
        }
        else nom = instance is null ? "" : $"{instance[3]}_{instance[4]}_{nature}_{affaire}_{d.TypeDestinataire}";
        nom = Interdits(nom + ".pdf");
        if (nom.Length <= 150) return nom;
        // Le nom de l'affaire se raccourcit, pas la fin qui distingue deux depots.
        var fin = nom.LastIndexOf(instance is not null && (pc ?? prevention) is not null ? '_' : '.');
        var trop = nom.Length - 150;
        return fin >= trop ? nom.Remove(fin - trop, trop) : nom;
    }

    private static string Interdits(string nom)
        => Regex.Replace(Regex.Replace(nom, "[\\\\/:*?\"<>|]", "_").Replace("\r\n", " ").Replace('\r', ' '), "[\\[\\^\\]+]", "_").Replace('\n', ' ');

    private static string Remplacer(string texte) => string.Concat(texte.Select(c => c switch
    {
        '>' or '\'' or '"' => '_', '/' => '-', 'ô' => 'o', 'â' => 'a', 'û' => 'u', 'î' => 'i', 'ê' => 'e', ';' => ',', '!' or ':' => ' ', _ => c,
    }));

    /// <summary>DematCFEC.GetNOM_AFF ; vide : l'affaire du numero le remplace.</summary>
    private static async Task<string?> NomAffaireAsync(GesteEnCours geste, Depot d, CancellationToken ct)
    {
        if (d.TypeEntite == "EVENEMENT_PROCEDURE")
            return await CibleAsync(geste, AffaireDEvenement + "@n", "", d.IdEntite, ct) is { } a ? (await NomEtRoleAsync(geste, a, ct))?.Nom : null;
        if (d.TypeEntite != "EDITION")
            return await AffaireAsync(geste, "DECISION_JUD", d.IdEntite.ToString(CultureInfo.InvariantCulture), false, ct) is { } i ? (await NomEtRoleAsync(geste, i, ct))?.Nom : NomInconnu;
        var edition = await LigneAsync(geste, "SELECT DMNED_CODE_ENTITE_SOURCE, DMNED_VALEUR_ID_SOURCE FROM v2.DEMANDE_EDITION WHERE DMNED_ID_DMNED = @e", ct, new SqlParameter("@e", d.IdEntite));
        if (edition?[0] is not string code || edition[1] is not string valeur) return null;
        if (code == "AUDIENCE")
            return await LigneAsync(geste, "SELECT EstAudience, DateAudience, Heure FROM pcol.Audience WHERE Id = TRY_CONVERT(int, @v)", ct, new SqlParameter("@v", valeur)) is { } au
                ? $"{(au[0] is true ? "Audience" : "Cabinet")} du {au[1]:dd/MM/yyyy} à {au[2]}" : null;
        if (await AffaireAsync(geste, code, valeur, false, ct) is { } affaire && await NomEtRoleAsync(geste, affaire, ct) is { } lue) return lue.Nom;
        return code is "DECI_JUDICIAIRE" or "DECISION_JUD" or "INSTANCE" or "MESURE" or "PREVENTION" or "PROC_COLL" or "VIDIGED_INDEX" ? NomInconnu : null;
    }

    private const string PcDEvenement = "SELECT COALESCE(e.IdProcedure, i.INSTN_ID_PRCLL), COALESCE(e.IdPrevention, i.INSTN_ID_PREVE) FROM pcol.Evenement AS e LEFT JOIN v2.INSTANCE AS i ON i.INSTN_ID_INSTN = e.IdInstance WHERE e.Id = @e";

    /// <summary>GetSIREN prend l'entite du depot pour un evenement, MEME quand c'est une edition : le SIREN peut etre celui d'une autre affaire, dont l'evenement porte le numero de l'edition.
    /// C'est ce que le portail recoit de RIG v2 ; la V3 l'ecrit donc aussi (compare aux depots envoyes).</summary>
    private static async Task<string?> SirenAsync(GesteEnCours geste, int entite, CancellationToken ct)
    {
        if (await LigneAsync(geste, PcDEvenement, ct, new SqlParameter("@e", entite)) is not { } e) return null;
        if (e[0] is int pc)
            return (await LigneAsync(geste, """
                SELECT CASE WHEN d.Id IS NOT NULL THEN d.Siren ELSE n.Siren END FROM pcol.ProcedureCollective AS p LEFT JOIN rcs.Dossier AS d ON d.Id = p.IdDossier AND d.Genre = N'Rcs'
                LEFT JOIN rcs.NonInscrit AS n ON n.IdDossier = p.IdDossier WHERE p.Id = @id
                """, ct, new SqlParameter("@id", pc)))?[0] as string;
        return e[1] is int prevention ? (await LigneAsync(geste, """
            SELECT CASE WHEN d.Id IS NOT NULL THEN d.Siren ELSE n.Siren END FROM v2.PREVENTION AS p LEFT JOIN rcs.Dossier AS d ON d.Id = p.PREVE_ID_DSRCS LEFT JOIN rcs.NonInscrit AS n ON n.Id = p.PREVE_ID_NINSC WHERE p.PREVE_ID_PREVE = @id
            """, ct, new SqlParameter("@id", prevention)))?[0] as string : null;
    }

    /// <summary>Le chiffre d'affaires et l'effectif a l'ouverture, d'un depot qui designe sa decision ou son evenement (jamais une edition).</summary>
    private static async Task<object?[]?> ChiffresAsync(GesteEnCours geste, Depot d, object?[]? instance, CancellationToken ct)
    {
        var (pc, prevention) = ((object?)null, (object?)null);
        if (d.Decision is not null || d.DecisionNumerisee is not null) pc = instance?[1];
        else if (d.Evenement is { } e && await LigneAsync(geste, PcDEvenement, ct, new SqlParameter("@e", e)) is { } x) (pc, prevention) = (x[0], x[1]);
        if (pc is null && prevention is null) return null;
        return await LigneAsync(geste, $"SELECT TOP (1) CHFPC_CHIFFRE_AFFAIRE, CHFPC_SALARIES_OUVERTURE FROM v2.CHIFFRES_PC WHERE {(pc is null ? "CHFPC_ID_PREVE" : "CHFPC_ID_PRCLL")} = @id", ct, new SqlParameter("@id", pc ?? prevention));
    }

    /// <summary>L'element depot, sans l'entete du fichier ; <paramref name="fichier"/> : le nom de la piece jointe.</summary>
    private static void Ajouter(XmlNode racine, Contenu c, int identifiant, string emetteur, string fichier)
    {
        var depot = MessagesExtelia.Noeud(racine, "depot");
        var reference = MessagesExtelia.Noeud(depot, "referenceDepot");
        MessagesExtelia.Ajouter(reference, "emetteurDepot", emetteur);
        MessagesExtelia.Ajouter(reference, "identifiantDepot", identifiant.ToString(CultureInfo.InvariantCulture));
        var destinataire = MessagesExtelia.Noeud(depot, "destinataireDepot");
        MessagesExtelia.Ajouter(destinataire, "nomCoffreDestinataire", c.NomCoffre);
        MessagesExtelia.Ajouter(destinataire, "typeDeDestinataire", c.TypeDestinataire);
        var document = MessagesExtelia.Noeud(depot, "documentADeposer");
        MessagesExtelia.Ajouter(document, "fichierDocument", Remplacer(fichier));
        MessagesExtelia.Ajouter(document, "nomDocumentDansCoffre", c.NomDocument);
        foreach (var (code, valeur) in c.Donnees)
        {
            var donnee = MessagesExtelia.Noeud(document, "metadonneesDocument");
            MessagesExtelia.Ajouter(donnee, "codeMetadonnees", code);
            MessagesExtelia.Ajouter(donnee, "valeurMetadonnees", valeur);
        }
        MessagesExtelia.Ajouter(document, "description", c.Description);
        if (c.Prioritaire) MessagesExtelia.Noeud(document, "documentPrioritaire");
    }

    /// <summary>L'entete ; le fichier reuni nomme son schema, le flux d'un depot non, comme RIG v2.</summary>
    private static XmlDocument Entete(GreffeInfogreffe codes, string destinataire, DateTime le, bool reuni)
    {
        const string xsi = "http://www.w3.org/2001/XMLSchema-instance";
        var doc = new XmlDocument { XmlResolver = null };
        var racine = (XmlElement)MessagesExtelia.Noeud(doc, "CFEC_DEPOT_DOCUMENTS");
        racine.SetAttribute("xmlns:xsd", "http://www.w3.org/2001/XMLSchema");
        racine.SetAttribute("xmlns:xsi", xsi);
        if (reuni) racine.SetAttribute("noNamespaceSchemaLocation", xsi, "cfec_depot_documents.xsd");
        MessagesExtelia.Ajouter(racine, "version", Version);
        MessagesExtelia.Ajouter(racine, "emetteur", codes.CodeClient + codes.CodeAbonne);
        MessagesExtelia.Ajouter(racine, "destinataire", destinataire);
        MessagesExtelia.Ajouter(racine, "dateHeureGenerationXml", le);
        MessagesExtelia.Ajouter(racine, "commentaire", "***");
        return doc;
    }

    /// <summary>Aux octets de RIG v2 : une declaration sans encodage, retraits de deux espaces, UTF-8 sans marque.</summary>
    private static byte[] Octets(XmlDocument doc)
    {
        using var sortie = new MemoryStream();
        sortie.Write("<?xml version=\"1.0\"?>\r\n"u8);
        using (var w = XmlWriter.Create(sortie, new XmlWriterSettings { Encoding = new UTF8Encoding(false), Indent = true, IndentChars = "  ", NewLineChars = "\r\n", OmitXmlDeclaration = true })) doc.Save(w);
        return sortie.ToArray();
    }

    internal static byte[] Flux(Contenu c, int identifiant, GreffeInfogreffe codes, string destinataire, DateTime le, string fichier)
    {
        var doc = Entete(codes, destinataire, le, reuni: false);
        Ajouter(doc.DocumentElement!, c, identifiant, codes.CodeClient + codes.CodeAbonne, fichier);
        return Octets(doc);
    }

    /// <summary>Les depots de plusieurs flux, dans l'ordre, chacun avec le nom de sa piece dans l'archive.</summary>
    internal static byte[] Reunir(IEnumerable<(byte[] Flux, string Fichier)> flux, GreffeInfogreffe codes, string destinataire, DateTime le)
    {
        var doc = Entete(codes, destinataire, le, reuni: true);
        foreach (var (octets, fichier) in flux)
        {
            var depot = doc.DocumentElement!.AppendChild(doc.ImportNode(MessagesExtelia.Lire(octets).DocumentElement!.SelectSingleNode("depot")!, true))!;
            depot.SelectSingleNode("documentADeposer/fichierDocument")!.InnerText = fichier;
        }
        return Octets(doc);
    }

    // ================================================================================================= 3. LA PIECE

    private static async Task<byte[]> PdfAsync(GesteEnCours geste, string? numero, string? tampon, CancellationToken ct)
    {
        if (string.IsNullOrEmpty(numero)) throw new InvalidOperationException("Le dépôt n'a pas de document");
        // Une piece numerisee porte le numero que VidiGED lui a donne, une edition celui de la GED du greffe.
        var vidiged = (await geste.ColonnesAsync("v2.GED_RIG", ct)).Contains("GDRG_GUID_VIDIGED") ? " OR GDRG_GUID_VIDIGED = @d" : "";
        byte[]? archive, versionPdf;
        string nom;
        await using (var r = await geste.LireAsync($"""
            SELECT TOP (1) GDRG_FICHIER, GDRG_NOM_FICHIER, GDRG_FICHIER_PDF, CASE WHEN GDRG_DATE_FICHIER_PDF > GDRG_DATE_ARCHIVAGE THEN 1 ELSE 0 END FROM v2.GED_RIG WHERE GDRG_NUM_DOCUMENT = @d{vidiged}
            """, ct, new SqlParameter("@d", numero)))
        {
            if (!await r.ReadAsync(ct)) throw new InvalidOperationException($"Le document {numero} n'est pas dans la GED du greffe");
            (archive, nom, versionPdf) = (r[0] as byte[], r[1].ToString()!, r.GetInt32(3) == 1 ? r[2] as byte[] : null);
        }
        var pdf = await DocumentsTribunalDigital.PdfDuDocumentAsync(archive, nom, versionPdf, ct);
        if (string.IsNullOrEmpty(tampon)) return pdf;
        var (revetu, motif) = await TamponCopieConforme.AppliquerAsync(geste.Base, geste.Transaction, tampon, pdf, ct);
        return revetu ?? throw new InvalidOperationException(motif);
    }

    /// <summary>La piece du depot : toutes ses editions a la suite, la decision de la GED, ou la piece numerisee.</summary>
    private static async Task<byte[]> PieceAsync(GesteEnCours geste, Depot d, CancellationToken ct)
    {
        if (d.TypeEntite != "EDITION")
        {
            var decision = d.TypeEntite == "DECISION_JUDICIAIRE" || d.Decision is not null;
            var reglage = decision
                ? await LigneAsync(geste, "SELECT NULL, R_TYPEDECISI_PARAMETRE_EDITION_CFEC FROM v2.TYPE_DECISION WHERE R_TYPEDECISI_VALEUR = @n", ct, new SqlParameter("@n", d.Nature))
                : await LigneAsync(geste, "SELECT TOP (1) VGPRM_COPIE_CONFORME_CENTRALISATION, VGPRM_PARAMETRE_EDITION_CFEC FROM v2.VIDIGED_PARAMETRAGE WHERE VGPRM_TYPE = 'NATURE_DOC' AND VGPRM_CODE = @n", ct, new SqlParameter("@n", d.Nature));
            if (reglage?[1] is string { Length: > 0 } lettre) throw new InvalidOperationException($"La lettre d'accompagnement « {lettre} » n'a pas pu être générée");
            return await PdfAsync(geste, d.Document, reglage?[0] as string, ct);
        }
        var editions = new List<(string?, string?)>();
        await using (var r = await geste.LireAsync("""
            SELECT e.DMNED_NUM_DOCUMENT_EDITION, e.DMNED_PARAMETRAGE_COPIE_CONFORME FROM v2.DEMAT_CFEC_DMNED AS l JOIN v2.DEMANDE_EDITION AS e ON e.DMNED_ID_DMNED = l.DCNED_ID_DMNED WHERE l.DCNED_ID_CFEC = @c ORDER BY l.DCNED_ID_DCNED
            """, ct, new SqlParameter("@c", d.Id)))
            while (await r.ReadAsync(ct)) editions.Add(((r[0] as string)?.Trim(), (r[1] as string)?.Trim()));
        if (editions.Count == 0) throw new InvalidOperationException("Le dépôt n'a plus d'édition");
        var pdf = new List<byte[]>();
        foreach (var (document, tampon) in editions) pdf.Add(await PdfAsync(geste, document, tampon, ct));
        if (pdf.Count == 1) return pdf[0];
        using var tout = new PdfDocument();
        foreach (var octets in pdf)
        {
            using var source = PdfReader.Open(new MemoryStream(octets), PdfDocumentOpenMode.Import);
            foreach (var page in source.Pages) tout.AddPage(page);
        }
        using var sortie = new MemoryStream();
        tout.Save(sortie, false);
        return sortie.ToArray();
    }

    // ================================================================================================= 4. ENVOYER

    public static async Task<bool> DusAsync(SqlConnection commune, SqlConnection baseGreffe, string greffe, CancellationToken ct)
        => (await IdsAsync(baseGreffe, $"SELECT TOP (1) e.DMNED_ID_DMNED {Dues}", ct)).Count > 0
           || (await IdsAsync(baseGreffe, "SELECT TOP (1) CFEC_ID_CFEC FROM v2.DEMAT_CFEC WHERE CFEC_ETAT = '2'", ct)).Count > 0
           || (await IdsAsync(commune, "SELECT TOP (1) Id FROM edi.FluxSortant WHERE CodeEdi = @c AND CodeGreffe = @g AND Etat = @e", ct, ("@c", CodeEnvoi), ("@g", greffe), ("@e", EtatsFluxSortant.Extrait))).Count > 0;

    /// <summary>Construit et depose les fichiers dus. Rend une ligne par fichier et une par depot en erreur ; rien n'est envoye.</summary>
    public static async Task<IReadOnlyList<FichierTribunalDigital>> EnvoyerAsync(SqlConnection commune, Func<CancellationToken, Task<SqlConnection>> ouvrirCommune, SqlConnection baseGreffe, string greffe, GreffeInfogreffe codes,
        string destinataire, string dossierSchemas, string? idfCft, DistributeurNumeros numeros, string dossierSortie, Func<DateTime> maintenant, CancellationToken ct)
    {
        var resultats = new List<FichierTribunalDigital>();
        var schema = Path.Combine(dossierSchemas, "EdiCoffreFort", "cfec_depot_documents.xsd");
        foreach (var id in await IdsAsync(baseGreffe, $"SELECT TOP ({Paquet}) CFEC_ID_CFEC FROM v2.DEMAT_CFEC WHERE CFEC_ETAT = '2' ORDER BY CFEC_ID_CFEC", ct))
        {
            ct.ThrowIfCancellationRequested();
            var le = maintenant();
            await using var tx = (SqlTransaction)await commune.BeginTransactionAsync(ct);
            // Un envoi deja pret (une coupure entre les deux bases) est repris, jamais double ; celui qui etait en erreur est remplace.
            var pret = await IdsAsync(commune, "SELECT Id FROM edi.FluxSortant WITH (UPDLOCK) WHERE CodeEdi = @c AND CodeGreffe = @g AND RigId = @r AND Etat = @e", ct, tx, ("@c", CodeEnvoi), ("@g", greffe), ("@r", id), ("@e", EtatsFluxSortant.Extrait));
            var (numero, erreur) = (pret.FirstOrDefault(), (string?)null);
            if (pret.Count == 0)
            {
                await ExecuterAsync(commune, tx, "UPDATE edi.FluxSortant SET Etat = 0 WHERE CodeEdi = @c AND CodeGreffe = @g AND RigId = @r AND Etat IN (6, 7)", ct, ("@c", CodeEnvoi), ("@g", greffe), ("@r", id));
                numero = await FluxSortants.EcrireAsync(commune, tx, CodeEnvoi, greffe, id, EtatsFluxSortant.ErreurExtraction, null, "XML", null, null, le, ct);
                try
                {
                    Contenu contenu;
                    byte[] pdf;
                    await using (var lecture = (SqlTransaction)await baseGreffe.BeginTransactionAsync(ct))
                    {
                        var geste = MessagesExtelia.Geste(baseGreffe, lecture, le, numeros);
                        var depot = await LireAsync(geste, id, ct);
                        (contenu, pdf) = (await ContenuAsync(geste, depot, ct), await PieceAsync(geste, depot, ct));
                    }
                    var nom = NomPiece(codes, await DepotsInpi.GenererNumeroTransmissionAsync(ouvrirCommune, CodeNumTransmission, greffe, ct), le, 1, "pdf");
                    var octets = Flux(contenu, numero, codes, destinataire, le, nom);
                    if (MessagesExtelia.Valider(octets, schema) is { } invalide) throw new InvalidOperationException("Erreur lors de la vérification du Xsd, " + invalide);
                    await ExecuterAsync(commune, tx, """
                        UPDATE edi.FluxSortant SET Etat = @etat, Flux = @x, Reference = @ref, Erreur = NULL WHERE Id = @id;
                        INSERT INTO edi.PieceJointeSortant (IdFlux, Nom, Type, Contenu, CreeLe) VALUES (@id, @nom, 'PDF', @pdf, @le);
                        """, ct, ("@etat", EtatsFluxSortant.Extrait), ("@x", octets), ("@ref", FluxEntrants.Couper(contenu.Reference, FluxEntrants.LongueurReference)), ("@id", numero), ("@nom", nom), ("@pdf", pdf), ("@le", le));
                }
                catch (Exception e) when (e is InvalidOperationException or InvalidDataException or XmlException or PdfReaderException)
                {
                    erreur = e.Message;
                    await ExecuterAsync(commune, tx, "UPDATE edi.FluxSortant SET Erreur = @m WHERE Id = @id", ct, ("@m", "Erreur lors de la contruction du flux : " + erreur), ("@id", numero));
                }
            }
            // La base commune d'abord : une coupure entre les deux laisse le depot « a envoyer », et son flux deja pret est repris.
            await tx.CommitAsync(ct);
            await ExecuterAsync(baseGreffe, null, "UPDATE v2.DEMAT_CFEC SET CFEC_ETAT = @e, CFEC_IDENTIFIANT_DEPOT = ISNULL(@n, CFEC_IDENTIFIANT_DEPOT), CFEC_ERREUR = @m WHERE CFEC_ID_CFEC = @id AND CFEC_ETAT = '2'", ct,
                ("@e", erreur is null ? Envoye : ErreurEnvoi), ("@n", erreur is null ? numero.ToString(CultureInfo.InvariantCulture) : null), ("@m", erreur is null ? null : "Erreur extraction : " + erreur), ("@id", id));
            if (erreur is not null) resultats.Add(new(null, null, null, [id], $"Coffre-fort, dépôt {id} : {erreur}"));
        }

        while (true)
        {
            await using var tx = (SqlTransaction)await commune.BeginTransactionAsync(ct);
            var flux = (await FluxSortants.AReunirAsync(commune, tx, CodeEnvoi, [greffe], ct)).Take(Paquet).ToList();
            if (flux.Count == 0) return resultats;
            var le = maintenant();
            var numero = await DepotsInpi.GenererNumeroTransmissionAsync(ouvrirCommune, CodeNumTransmission, greffe, ct);
            using var ms = new MemoryStream();
            using (var zip = new ZipArchive(ms, ZipArchiveMode.Create, leaveOpen: true))
            {
                void Ranger(string nom, byte[] octets) { using var s = zip.CreateEntry(nom, CompressionLevel.Optimal).Open(); s.Write(octets); }
                var (sequence, reunis) = (2, new List<(byte[], string)>());
                foreach (var f in flux)
                {
                    await using var lire = Commande(commune, tx, "SELECT TOP (1) Contenu FROM edi.PieceJointeSortant WHERE IdFlux = @f ORDER BY Id", ("@f", f.Id));
                    var pdf = await lire.ExecuteScalarAsync(ct) as byte[] ?? throw new InvalidOperationException($"Coffre-fort : le document du flux {f.Id} n'est plus dans la base commune");
                    var nom = NomPiece(codes, numero, le, sequence++, "PDF");
                    reunis.Add((f.Flux, nom));
                    await ExecuterAsync(commune, tx, "UPDATE edi.PieceJointeSortant SET Nom = @n WHERE IdFlux = @f", ct, ("@n", nom), ("@f", f.Id));
                    Ranger(nom, pdf);
                }
                var technique = Reunir(reunis, codes, destinataire, le);
                if (MessagesExtelia.Valider(technique, schema) is { } invalide) throw new InvalidOperationException("Coffre-fort, fichier de dépôts : erreur lors de la vérification du Xsd, " + invalide);
                Ranger(DepotsInpi.NomExtelia(codes.CodeClient, codes.CodeAbonne, numero, le, "XMLTC", 1, Plateforme, "xml"), technique);
            }
            var idFichier = await FluxSortants.InscrireFichierAsync(commune, tx, CodeEnvoi, "ZIP", idfCft, le, ct);
            Directory.CreateDirectory(dossierSortie);
            var chemin = Path.Combine(dossierSortie, DepotsInpi.NomExtelia(codes.CodeClient, codes.CodeAbonne, numero, le, "DEDOC", -1, Plateforme, "zip"));
            await FluxSortants.FinirFichierAsync(commune, tx, idFichier, Path.GetFileName(chemin), ms.ToArray(), chemin, [.. flux.Select(f => f.Id)], le, ct);
            await File.WriteAllBytesAsync(chemin, ms.ToArray(), ct);
            await tx.CommitAsync(ct);
            resultats.Add(new(idFichier, Path.GetFileName(chemin), chemin, [.. flux.Select(f => f.RigId ?? 0)], null));
        }
    }

    internal static string NomPiece(GreffeInfogreffe codes, int numero, DateTime le, int sequence, string extension)
        => DepotsInpi.NomExtelia(codes.CodeClient, codes.CodeAbonne, numero, le, "PIJTE", sequence, Plateforme, extension);

    // ------------------------------------------------------------------------------------------------- la base

    internal static SqlCommand Commande(SqlConnection cn, SqlTransaction? tx, string sql, params (string Nom, object? Valeur)[] parametres)
    {
        var cmd = new SqlCommand(sql, cn, tx) { CommandTimeout = 120 };
        foreach (var (nom, valeur) in parametres) cmd.Parameters.AddWithValue(nom, valeur ?? DBNull.Value);
        return cmd;
    }

    internal static async Task<int> ExecuterAsync(SqlConnection cn, SqlTransaction? tx, string sql, CancellationToken ct, params (string, object?)[] parametres)
    {
        await using var cmd = Commande(cn, tx, sql, parametres);
        return await cmd.ExecuteNonQueryAsync(ct);
    }

    private static Task<List<int>> IdsAsync(SqlConnection cn, string sql, CancellationToken ct, params (string, object?)[] parametres) => IdsAsync(cn, sql, ct, null, parametres);

    private static async Task<List<int>> IdsAsync(SqlConnection cn, string sql, CancellationToken ct, SqlTransaction? tx, params (string, object?)[] parametres)
    {
        await using var cmd = Commande(cn, tx, sql, parametres);
        await using var r = await cmd.ExecuteReaderAsync(ct);
        var ids = new List<int>();
        while (await r.ReadAsync(ct)) ids.Add(r.GetInt32(0));
        return ids;
    }
}
