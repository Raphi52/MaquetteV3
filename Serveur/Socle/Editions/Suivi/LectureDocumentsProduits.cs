using System.Globalization;
using Microsoft.Data.SqlClient;
using RigV3.Contrats.Socle;
using RigV3.Serveur.Socle.EcransGeneres;
using RigV3.Serveur.Socle.Greffes;

namespace RigV3.Serveur.Socle.Editions.Suivi;

/// <summary>
/// SUIVRE LES DOCUMENTS PRODUITS (SED-003, lot 12 du plan-78e3a1ea) : la « File des éditions » de RIG v2 (RIG\EXE\Accueil\PROC_PoolEdition,
/// PoolEdition.cs), restreinte aux editions dont le document est produit -- celles qui attendent encore se suivent au panneau Editions de
/// la vue du dossier (LecteurEditionsAttente). LECTURE SEULE de la base du greffe.
///
/// SOURCES, fichier:ligne de PoolEdition.cs :
///   - les editions (edi.Edition, :345-516) et, case « Inclure les demandes supprimées » cochee (chkVoirAussi), les supprimees
///     (soc.LigneSupprimee, colonnes DMNES_, :666-672), « Supprime » a 1, leur auteur et leur date de suppression (:390-392) ;
///   - les criteres (_GetCriteresRecherche, :520-664) : le libelle (:532-536), le destinataire, sa designation ou son courriel (:537-555),
///     la date de creation du ... au ... (seule, le jour meme, :556-567), « Uniquement mes éditions » (DMNED_UTILISATEUR = le compte de
///     l'agent, :605-610) ; le numero (« Dossier (ou demande) » et « Id demande edition ») : celui de la demande, du dossier RCS ou de
///     l'edition ;
///   - la colonne « Réédition » (:1507-1514) : « Originale » sans DMNED_ID_DMNED_REEDITEE, sinon « Réédition » ; « Rééditée » en plus quand
///     une autre edition la designe (demande_edition_suivante, :479) ;
///   - « Supprimer une édition » grise (cmsPoolEdit_Opening, :974-1003) : une supprimee ne se supprime pas, elle se restaure ; pour les
///     autres, le motif est le verdict des sept regles d'IsEditionSupprimable (LecteurEditionsAttente.MotifsSuppressionAsync, au mot pres),
///     puis un courriel prepare (EcrivainEditionsAttente.CourrielPrepare : PoolEdition grise la ligne envoyee par courriel, :1000).
/// NON REPRIS (nomme) : la file differee, les jugements seuls, les courriels seuls, la date d'emission en critere, le spool d'impression
/// (le lot 13 du plan tient les files et les lots d'impression), la recherche plein texte des courriels (CONTAINS sur un index que la base
/// V3 n'a pas : un LIKE sur la designation et le courriel).
/// </summary>
internal static class LectureDocumentsProduits
{
    /// <summary>Le motif d'une edition dont la suppression ne se verifie pas (aucune demande : la regle de RIG v2 lit sa demande).</summary>
    internal const string SansDemande = "La suppression ne se vérifie pas : l'édition n'est rattachée à aucune demande de la base du greffe.";

    /// <summary>Les documents produits que <paramref name="c"/> cherche, au plus <paramref name="plafond"/>, les plus recents d'abord ;
    /// <paramref name="compte"/> : le compte Windows de l'agent (« Uniquement mes éditions »).</summary>
    internal static async Task<DocumentsProduits> LireAsync(SqlConnection cn, CriteresSuivi c, string compte, int plafond, CancellationToken ct)
    {
        var ged = await ColonnesAsync(cn, "v2.GED_RIG", ct);
        var parametres = new List<SqlParameter> { new("@plafond", plafond) };
        var filtre = Criteres(c, compte, parametres);

        var partie = Partie("e", "edi.Edition", ged, filtre, supprimee: false);
        if (c.AvecSupprimees) partie += "\n        UNION ALL\n" + Partie("s", Supprimees, ged, filtre, supprimee: true);
        var lus = new List<DocumentProduit>();
        var total = 0;
        await using (var r = await LectureV2.LireAsync(cn, $"""
            WITH t AS (
            {partie}
            )
            SELECT TOP (@plafond) t.*, COUNT(*) OVER () AS Total FROM t ORDER BY t.Creee DESC, t.Id DESC
            """, ct, [.. parametres]))
        {
            while (await r.ReadAsync(ct))
            {
                total = Convert.ToInt32(r["Total"], CultureInfo.InvariantCulture);
                string T(string colonne) => FormeLigne.Texte(r, colonne);
                int? N(string colonne) => r[colonne] is DBNull ? null : Convert.ToInt32(r[colonne], CultureInfo.InvariantCulture);
                var phase = T("Phase");
                int? reeditee = N("Reeditee"), reeditrice = N("Reeditrice");
                var estSupprimee = Convert.ToInt32(r["Supprimee"], CultureInfo.InvariantCulture) == 1;
                lus.Add(new DocumentProduit(Convert.ToInt32(r["Id"], CultureInfo.InvariantCulture), T("Demande"), T("Libelle"), T("Destinataire"),
                    phase, LecteurEditionsAttente.Libelles.GetValueOrDefault(phase, EditionsV2.Phase(phase)), FormeLigne.DateDe(r, "Creee"),
                    FormeLigne.DateDe(r, "Emise"), T("Utilisateur"), Reedition(reeditee, reeditrice), reeditee, reeditrice, N("Pages"),
                    TypeDe(T("Extension")), estSupprimee, estSupprimee ? T("Auteur") : null, estSupprimee ? FormeLigne.DateDe(r, "SupprimeeLe") : null,
                    null));
            }
        }

        // Le verdict de suppression des editions (les supprimees se restaurent) : celui du panneau, puis le courriel prepare.
        var actives = lus.Where(d => !d.Supprimee).Select(d => d.IdEdition).ToArray();
        var motifs = await LecteurEditionsAttente.MotifsSuppressionAsync(cn, actives, ct);
        var courriels = await AvecCourrielPrepareAsync(cn, actives, ct);
        // L'envoi par courriel de chaque document et ses gestes (SED-008, lot 14) : les memes regles que les gestes eux-memes.
        var envois = await EnvoiDocuments.CourrielsDesDocuments.LireAsync(cn, actives, ct);
        var documents = lus.Select(d => d.Supprimee ? d : d with
        {
            MotifNonSupprimable = motifs.TryGetValue(d.IdEdition, out var m) ? m ?? (courriels.Contains(d.IdEdition) ? EcrivainEditionsAttente.CourrielPrepare(d.Libelle) : null)
                                                                              : SansDemande,
            Courriel = envois.GetValueOrDefault(d.IdEdition),
        }).ToArray();
        return new DocumentsProduits(documents, total);
    }

    /// <summary>« Originale », « Réédition », et « Rééditée » quand une autre la reedite (PoolEdition.cs:1507-1514).</summary>
    internal static string Reedition(int? reeditee, int? reeditrice)
        => (reeditee is null ? "Originale" : "Réédition") + (reeditrice is > 0 ? " Rééditée" : "");

    /// <summary>Ce que la visionneuse ouvre, d'apres l'extension du document dans la GED (GDRG_EXTENSION) ; vide : un format qu'elle n'ouvre pas.</summary>
    internal static string TypeDe(string extension) => extension.Trim().TrimStart('.').ToLowerInvariant() switch
    {
        "pdf" => "application/pdf",
        "tif" or "tiff" => "image/tiff",
        "png" => "image/png",
        "jpg" or "jpeg" => "image/jpeg",
        "gif" => "image/gif",
        "bmp" => "image/bmp",
        _ => "",
    };

    /// <summary>Les editions supprimees, aux colonnes que <see cref="Partie"/> lit : leur ligne est gardee en JSON.</summary>
    private const string Supprimees = """
        (SELECT l.IdLigne AS Id, l.SupprimeePar, l.SupprimeeLe, x.* FROM soc.LigneSupprimee AS l
            CROSS APPLY OPENJSON(l.Contenu) WITH (IdDemande int, LibelleDocument nvarchar(255), NomDestinataire nvarchar(255), CourrielDestinataire nvarchar(1000), Etat nvarchar(10),
                CreeLe datetime2(3), PreEmiseLe datetime2(3), CreePar nvarchar(32), NumeroDocument nvarchar(40)) AS x
            WHERE l.TableV3 = N'edi.Edition')
        """;

    /// <summary>Les criteres, communs aux editions et aux supprimees : « {p} » est remplace par l'alias (Partie). Les valeurs passent en parametres.</summary>
    private static List<string> Criteres(CriteresSuivi c, string compte, List<SqlParameter> parametres)
    {
        var clauses = new List<string>();
        if (c.Numero?.Trim() is { Length: > 0 } numero)
        {
            parametres.Add(new SqlParameter("@numero", numero));
            var parId = int.TryParse(numero, NumberStyles.None, CultureInfo.InvariantCulture, out var id);
            if (parId) parametres.Add(new SqlParameter("@id", id));
            clauses.Add("(d.NumeroDemande = @numero {DOSSIER}" + (parId ? " OR {p}.Id = @id" : "") + ")");
        }
        if (c.Libelle?.Trim() is { Length: > 0 } libelle)
        {
            parametres.Add(new SqlParameter("@libelle", "%" + Echapper(libelle) + "%"));
            clauses.Add("{p}.LibelleDocument LIKE @libelle");
        }
        if (c.Destinataire?.Trim() is { Length: > 0 } destinataire)
        {
            parametres.Add(new SqlParameter("@destinataire", "%" + Echapper(destinataire) + "%"));
            clauses.Add("({p}.NomDestinataire LIKE @destinataire {COURRIEL})");
        }
        if (c.Du is { } du)
        {
            // Une seule date : ce jour-la (PoolEdition.cs:558-562).
            var au = c.Au is { } fin && fin >= du ? fin : du;
            parametres.Add(new SqlParameter("@du", du.ToDateTime(TimeOnly.MinValue)));
            parametres.Add(new SqlParameter("@au", au.AddDays(1).ToDateTime(TimeOnly.MinValue)));
            clauses.Add("{p}.CreeLe >= @du AND {p}.CreeLe < @au");
        }
        if (c.MesEditions)
        {
            parametres.Add(new SqlParameter("@compte", compte));
            clauses.Add("{p}.CreePar = @compte");
        }
        return clauses;
    }

    /// <summary>Un SELECT des documents d'une table : <paramref name="supprimee"/>, la table des supprimees (auteur et date de suppression).</summary>
    private static string Partie(string p, string table, HashSet<string> ged, List<string> filtre, bool supprimee)
    {
        var clauses = filtre.Select(f => f.Replace("{p}", p)
            .Replace("{DOSSIER}", "OR d.IdDossier IN (SELECT r.Id FROM rcs.Dossier AS r WHERE r.Genre = 'Rcs' AND r.NumeroGestion = @numero)")
            .Replace("{COURRIEL}", $"OR {p}.CourrielDestinataire LIKE @destinataire"));
        var reeditrice = supprimee ? "NULL" : "(SELECT MIN(n.Id) FROM edi.Edition AS n WHERE n.IdEditionRefaite = e.Id)";
        return $"""
                SELECT {p}.Id AS Id, ISNULL(d.NumeroDemande, '') AS Demande,
                       ISNULL({p}.LibelleDocument, '') AS Libelle, ISNULL({p}.NomDestinataire, '') AS Destinataire,
                       ISNULL({p}.Etat, '') AS Phase, {p}.CreeLe AS Creee, {p}.PreEmiseLe AS Emise,
                       ISNULL({p}.CreePar, '') AS Utilisateur, {(supprimee ? "NULL" : $"{p}.IdEditionRefaite")} AS Reeditee, {reeditrice} AS Reeditrice,
                       {(ged.Contains("GDRG_NB_PAGE") ? "g.GDRG_NB_PAGE" : "NULL")} AS Pages, ISNULL(g.GDRG_EXTENSION, '') AS Extension,
                       {(supprimee ? 1 : 0)} AS Supprimee, {(supprimee ? "s.SupprimeePar" : "NULL")} AS Auteur,
                       {(supprimee ? "s.SupprimeeLe" : "NULL")} AS SupprimeeLe
                FROM {table} AS {p}
                LEFT JOIN rcs.DemandeLiee AS d ON d.Id = {p}.IdDemande
                LEFT JOIN v2.GED_RIG AS g ON g.GDRG_NUM_DOCUMENT = {p}.NumeroDocument
                WHERE {string.Join(" AND ", [$"NULLIF({p}.NumeroDocument, '') IS NOT NULL", .. clauses])}
            """;
    }

    /// <summary>Un texte cherche dans un LIKE : ses jokers lus tels quels.</summary>
    private static string Echapper(string texte) => texte.Replace("[", "[[]", StringComparison.Ordinal).Replace("%", "[%]", StringComparison.Ordinal)
                                                         .Replace("_", "[_]", StringComparison.Ordinal);

    /// <summary>Les editions <paramref name="ids"/> qui ont un courriel prepare (soc.CourrielEnvoye).</summary>
    private static async Task<HashSet<int>> AvecCourrielPrepareAsync(SqlConnection cn, int[] ids, CancellationToken ct)
    {
        var avec = new HashSet<int>();
        if (ids.Length == 0) return avec;
        // Des entiers lus de la base : aucune saisie n'entre dans la clause.
        await using var r = await LectureV2.LireAsync(cn, $"""
            SELECT DISTINCT m.IdEdition FROM soc.CourrielEnvoye AS m
            WHERE m.IdEdition IN ({string.Join(", ", ids.Select(i => i.ToString(CultureInfo.InvariantCulture)))})
            """, ct);
        while (await r.ReadAsync(ct)) avec.Add(Convert.ToInt32(r.GetValue(0), CultureInfo.InvariantCulture));
        return avec;
    }

    /// <summary>Les colonnes de <paramref name="table"/> (« v2.X ») dans la base du greffe, en majuscules ; aucune si la table n'existe pas.</summary>
    internal static async Task<HashSet<string>> ColonnesAsync(SqlConnection cn, string table, CancellationToken ct)
    {
        var colonnes = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        await using var r = await LectureV2.LireAsync(cn, "SELECT c.name FROM sys.columns AS c WHERE c.object_id = OBJECT_ID(@table)", ct,
                                                      new SqlParameter("@table", table));
        while (await r.ReadAsync(ct)) colonnes.Add(r.GetString(0));
        return colonnes;
    }
}
