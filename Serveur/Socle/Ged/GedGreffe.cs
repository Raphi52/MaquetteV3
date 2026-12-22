using System.Globalization;
using System.IO.Compression;
using Microsoft.Data.SqlClient;
using RigV3.Contrats.Socle;
using RigV3.Serveur.Socle.EcransGeneres;

namespace RigV3.Serveur.Socle.Ged;

/// <summary>
/// LA GED DU GREFFE (SED-009, lot 15 du plan-78e3a1ea, 21/12/2026, fil chef conv-892) : ranger chaque document produit ou recu, et le
/// retrouver. Le fichier est dans v2.GED_RIG (l'archive ZIP de RIG v2), son rangement dans sed.DocumentGed (Base/migrations/
/// SED-009_ged-greffe.sql : l'affaire, l'origine, la reference, l'empreinte), son classement judiciaire dans v2.VIDIGED_INDEX.
///
/// SOURCE (ancien RIG, D:\RigApplication\Source) :
///   - le fichier : GedRig.CreateGedRig (Outils\DLL\RigMetier\Divers\GedRig.cs) -- une archive ZIP du fichier, GDRG_NUM_DOCUMENT un GUID,
///     GDRG_REFERENCE la colonne qui le reference ; le moteur commun du lot 1 fait de meme (MoteurEditions.RangerAsync) ;
///   - le classement judiciaire d'un document ajoute : « Modifier le document » en mode ajout (RIG\DLL\Processus\PROC_GEDJUD\PROC_GED_MODIF\
///     ETP_GED_MODIF\ETP_GED_MODIF.cs) -- la nature par defaut du greffe (VIDIGED_PARAMETRAGE de type PARAM_DEFAUT, libelle NATURE_DOC, :168),
///     l'entite liee, la date de reception, VGIDX_ORIGINE = « GEDJUDInsertionManuelle » (:463), le nombre de pages et l'extension
///     (:535-536), puis l'historique « Insertion » (VidigedHisto.CreateVidigedHisto, :592) ;
///   - les entites : enumEntite (OPE_RECHERCHE_DOC.cs:26) et la table de chacune (son numero, :417-487).
/// ECARTS NOMMES (docs\reconstruction\editions-ged.md) : le fichier d'un document ajoute va dans la base du greffe (GED_RIG) et non dans
/// VidiGED (RigVidiged.ArchiverDocument, :540-545), absent de la V3 ; un document PRODUIT pour une affaire judiciaire est classe dans la GED
/// judiciaire des sa production (RIG v2 ne l'y met qu'une fois archive ou numerise) ; le libelle d'un document recu est celui que l'agent
/// donne (RIG v2 le reconstruit : numero - nature - deposant - date, :465-473).
/// </summary>
internal static class GedGreffe
{
    /// <summary>Le nom des gestes de la GED au journal.</summary>
    public const string Ecran = "GED du greffe";

    /// <summary>La famille du journal (SED-009_ged-greffe.sql).</summary>
    public const string Famille = "document-ged";

    /// <summary>La reference d'un document produit par le moteur commun (GDRG_REFERENCE de RIG v2 pour le document d'une edition).</summary>
    public const string ReferenceEdition = "DEMANDE_EDITION.DMNED_NUM_DOCUMENT_EDITION";

    /// <summary>La reference d'un document de la GED judiciaire (son index VIDIGED_INDEX).</summary>
    public const string ReferenceIndex = "VIDIGED_INDEX.VGIDX_GUID_DOCUMENT";

    /// <summary>VGIDX_ORIGINE d'un document ajoute par un agent (ETP_GED_MODIF.cs:463).</summary>
    public const string OrigineInsertion = "GEDJUDInsertionManuelle";

    /// <summary>VGIDX_ORIGINE d'un document produit par le moteur commun : une valeur de la V3 (RIG v2 n'indexe pas un document produit).</summary>
    public const string OrigineProduction = "RIGv3Edition";

    /// <summary>La base VidiGED d'un document de la GED judiciaire (RIGVIDIGED.eBaseVidiged.JUDICIAIRE).</summary>
    public const string BaseJudiciaire = "JUDICIAIRE";

    /// <summary>Le plus gros fichier qu'un agent depose (20 Mo).</summary>
    public const int TailleMax = 20 * 1024 * 1024;

    /// <summary>L'etat d'un document classe par la V3 : « Validé », celui de tous les documents de la GED judiciaire de RIG_DEV (lu le
    /// 21/12/2026 : 1 747 sur 1 761, les 14 autres rejetes).</summary>
    public const string EtatValide = "V";

    /// <summary>La table d'une entite d'affaire, sa cle et la colonne de son numero (OPE_RECHERCHE_DOC.cs:417-487 ; le dossier RCS : rec).</summary>
    internal sealed record TableEntite(string Type, string Table, string Id, string Numero);

    internal static readonly TableEntite[] Tables =
    [
        new(EntitesGed.Instance, "v2.INSTANCE", "INSTN_ID_INSTN", "INSTN_NUM_ROLE"),
        new(EntitesGed.ProcedureCollective, "v2.PROCEDURE_COLLECTIVE", "PRCLL_ID_PRCLL", "PRCLL_NUM_PC"),
        new(EntitesGed.Prevention, "v2.PREVENTION", "PREVE_ID_PREVE", "PREVE_NUM_PRV"),
        new(EntitesGed.Mesure, "v2.MESURE", "MSINS_ID_MSINS", "MSINS_NUM_MESURE"),
        new(EntitesGed.DossierRcs, "rec.DossierRcs", "Id", "NumeroGestion"),
    ];

    /// <summary>Le type d'entite d'une edition (DMNED_CODE_ENTITE_SOURCE, ExtracteursEdition) dans la GED ; null : aucune affaire.</summary>
    internal static string? EntiteDeSource(string? code) => (code ?? "").Trim().ToUpperInvariant() switch
    {
        "INSTANCE" => EntitesGed.Instance,
        "PROC_COLL" or "PROCEDURE_COLLECTIVE" => EntitesGed.ProcedureCollective,
        "PREVENTION" => EntitesGed.Prevention,
        "MESURE" => EntitesGed.Mesure,
        "AUDIENCE" => EntitesGed.Audience,
        "DOSSIER_RCS" => EntitesGed.DossierRcs,
        _ => null,
    };

    /// <summary>L'expression SQL du type GED d'un code d'entite de RIG v2 (<paramref name="colonne"/>) : la meme regle qu'<see cref="EntiteDeSource"/>,
    /// pour la reprise ; RIG_DEV ecrit aussi « Procedure_collective ».</summary>
    internal static string EntiteSql(string colonne) => $"""
        CASE UPPER(LTRIM(RTRIM({colonne}))) WHEN 'INSTANCE' THEN 'INSTANCE' WHEN 'PROC_COLL' THEN 'PROCEDURE_COLLECTIVE'
            WHEN 'PROCEDURE_COLLECTIVE' THEN 'PROCEDURE_COLLECTIVE' WHEN 'PREVENTION' THEN 'PREVENTION' WHEN 'MESURE' THEN 'MESURE'
            WHEN 'AUDIENCE' THEN 'AUDIENCE' WHEN 'DOSSIER_RCS' THEN 'DOSSIER_RCS' END
        """;

    // ===================================================================== RANGER

    /// <summary>
    /// Range le document <paramref name="numero"/> de v2.GED_RIG (deja ecrit dans la transaction de <paramref name="geste"/>) : sa ligne de
    /// sed.DocumentGed, avec la taille et l'empreinte SHA-256 de l'archive telle qu'elle est rangee. Rend son identifiant ; null si GED_RIG n'a
    /// pas ce document ou s'il est deja range.
    /// </summary>
    internal static async Task<int?> RangerAsync(GesteEnCours geste, string numero, string libelle, int? pages, string origine, string? reference,
        int? idSource, string? typeEntite, int? idEntite, DateTime date, CancellationToken ct)
    {
        await using var cmd = new SqlCommand("""
            INSERT INTO sed.DocumentGed (Numero, Libelle, Extension, Pages, Taille, Empreinte, Origine, Reference, IdSource, TypeEntite, IdEntite,
                                         DateDocument, RangeLe, RangePar)
            OUTPUT inserted.Id
            SELECT TOP (1) g.GDRG_NUM_DOCUMENT, LEFT(@libelle, 255), LOWER(LTRIM(RTRIM(g.GDRG_EXTENSION))), @pages, DATALENGTH(g.GDRG_FICHIER),
                   HASHBYTES('SHA2_256', CONVERT(varbinary(max), g.GDRG_FICHIER)), @origine, @reference, @source, @type, @entite, @date, @le, @par
            FROM v2.GED_RIG AS g
            WHERE g.GDRG_NUM_DOCUMENT = @numero AND NOT EXISTS (SELECT 1 FROM sed.DocumentGed AS d WHERE d.Numero = g.GDRG_NUM_DOCUMENT)
            ORDER BY g.GDRG_ID_GED_RIG DESC
            """, geste.Base, geste.Transaction);
        cmd.Parameters.AddWithValue("@numero", numero);
        cmd.Parameters.AddWithValue("@libelle", libelle.Trim().Length > 0 ? libelle.Trim() : "(sans libellé)");
        cmd.Parameters.AddWithValue("@pages", (object?)pages ?? DBNull.Value);
        cmd.Parameters.AddWithValue("@origine", origine);
        cmd.Parameters.AddWithValue("@reference", (object?)reference ?? DBNull.Value);
        cmd.Parameters.AddWithValue("@source", (object?)idSource ?? DBNull.Value);
        cmd.Parameters.AddWithValue("@type", (object?)typeEntite ?? DBNull.Value);
        cmd.Parameters.AddWithValue("@entite", (object?)idEntite ?? DBNull.Value);
        cmd.Parameters.AddWithValue("@date", date);
        cmd.Parameters.AddWithValue("@le", geste.Maintenant);
        cmd.Parameters.AddWithValue("@par", Borne(geste.Agent.CompteWindows, 80));
        return await cmd.ExecuteScalarAsync(ct) is int id ? id : null;
    }

    /// <summary>
    /// SED-009 : le document que le moteur commun vient de produire pour l'edition <paramref name="idEdition"/> (MoteurEditions.ProduireUneAsync),
    /// range dans la meme transaction -- une production annulee ne range rien. L'affaire est l'entite source de l'edition ; une affaire
    /// judiciaire classe aussi le document dans la GED judiciaire (<see cref="ClasserAsync"/>).
    /// </summary>
    internal static async Task RangerProduitAsync(GesteEnCours geste, int idEdition, string libelle, string entiteSource, string idSource, string numero,
        int pages, int tailleFichier, CancellationToken ct)
    {
        var type = EntiteDeSource(entiteSource);
        int? idEntite = type is not null && int.TryParse(idSource.Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out var e) ? e : null;
        if (idEntite is null) type = null;
        if (await RangerAsync(geste, numero, libelle, pages, OriginesGed.Produit, ReferenceEdition, idEdition, type, idEntite, geste.Maintenant, ct) is null)
            throw new InvalidOperationException($"Le document {numero} de l'édition {idEdition} n'est pas dans GED_RIG : il ne se range pas.");
        if (type is not null && idEntite is { } entite && EntitesGed.Judiciaires.Contains(type))
            await ClasserAsync(geste, numero, libelle, "pdf", pages, tailleFichier, type, entite, null, OrigineProduction, ct);
    }

    /// <summary>
    /// Classe le document <paramref name="numero"/> dans la GED judiciaire : sa ligne de v2.VIDIGED_INDEX (le GUID du document, l'entite, la
    /// nature -- celle du greffe par defaut --, l'etat « Validé », la date de reception, l'extension, les pages, la taille et l'origine) et
    /// l'historique « Insertion » (ETP_GED_MODIF.cs:592). Rend l'identifiant de l'index ; null si la base n'a pas la GED judiciaire.
    /// </summary>
    internal static async Task<int?> ClasserAsync(GesteEnCours geste, string numero, string libelle, string extension, int? pages, int? taille,
        string typeEntite, int idEntite, string? nature, string origine, CancellationToken ct)
    {
        if (!await TableAsync(geste.Base, geste.Transaction, "v2.VIDIGED_INDEX", ct)) return null;
        var guid = Guid.Parse(numero);
        var parametrage = await TableAsync(geste.Base, geste.Transaction, "v2.VIDIGED_PARAMETRAGE", ct);
        if (string.IsNullOrWhiteSpace(nature) && parametrage)
            nature = await ScalaireAsync(geste.Base, geste.Transaction, """
                SELECT TOP (1) VGPRM_CODE FROM v2.VIDIGED_PARAMETRAGE WHERE VGPRM_TYPE = 'PARAM_DEFAUT' AND VGPRM_LIBELLE = 'NATURE_DOC' ORDER BY VGPRM_ID_VGPRM
                """, ct) as string;
        var colonnes = await EditionsV2.ColonnesAsync(geste, "v2.VIDIGED_INDEX", ct);
        // VGIDX_GUID_DOSSIER (NOT NULL dans RIG_DEV) : le dossier VidiGED du greffe, le meme pour tous ses documents (un seul dans RIG_DEV).
        Guid? dossier = null;
        if (colonnes.Contains("VGIDX_GUID_DOSSIER"))
            dossier = await ScalaireAsync(geste.Base, geste.Transaction,
                "SELECT TOP (1) VGIDX_GUID_DOSSIER FROM v2.VIDIGED_INDEX WHERE VGIDX_GUID_DOSSIER IS NOT NULL GROUP BY VGIDX_GUID_DOSSIER ORDER BY COUNT(*) DESC", ct) as Guid?
                ?? Guid.NewGuid();
        var valeurs = new Dictionary<string, object?>
        {
            ["VGIDX_LIBELLE"] = Borne(libelle, 200), ["VGIDX_EXTENSION"] = Borne(extension, 10), ["VGIDX_DATE_RECEPTION"] = geste.Maintenant,
            ["VGIDX_NATURE_DOC"] = string.IsNullOrWhiteSpace(nature) ? null : nature.Trim(), ["VGIDX_ID_ENTITE"] = idEntite,
            ["VGIDX_TYPE_ENTITE"] = typeEntite, ["VGIDX_GUID_DOSSIER"] = dossier, ["VGIDX_GUID_DOCUMENT"] = guid, ["VGIDX_ETAT"] = EtatValide,
            ["VGIDX_NB_PAGES"] = pages, ["VGIDX_TAILLE"] = taille, ["VGIDX_ORIGINE"] = origine,
        };
        var id = await geste.InsererAsync("v2.VIDIGED_INDEX", "VGIDX_ID_VGIDX",
            valeurs.Where(v => colonnes.Contains(v.Key)).ToDictionary(v => v.Key, v => v.Value), ct);
        await HistoriqueAsync(geste, guid, "Insertion", ct);
        return id;
    }

    /// <summary>Une ligne de v2.VIDIGED_HISTO (VidigedHisto.CreateVidigedHisto : le GUID du document, le login, l'instant, l'action), si la
    /// base a la table.</summary>
    internal static async Task HistoriqueAsync(GesteEnCours geste, Guid guid, string action, CancellationToken ct)
    {
        if (!await TableAsync(geste.Base, geste.Transaction, "v2.VIDIGED_HISTO", ct)) return;
        await geste.InsererAsync("v2.VIDIGED_HISTO", "VGHIS_ID_VGHIS", new Dictionary<string, object?>
        {
            ["VGHIS_GUID_DOCUMENT"] = guid, ["VGHIS_LOGIN"] = Borne(geste.Agent.CompteWindows, 50), ["VGHIS_DATE"] = geste.Maintenant,
            ["VGHIS_ACTION"] = Borne(action, 200),
        }, ct);
    }

    /// <summary>Les types qu'un agent depose, et le debut de leur contenu (la meme regle que les pieces jointes du classeur,
    /// Metier/ArbreGed.cs PiecesJointes, plus le TIFF des scans).</summary>
    private static readonly (string Extension, byte[][] Signatures)[] TypesDeposes =
    [
        ("pdf", ["%PDF"u8.ToArray()]),
        ("jpg", [[0xFF, 0xD8, 0xFF]]),
        ("jpeg", [[0xFF, 0xD8, 0xFF]]),
        ("png", [[0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A]]),
        ("tif", [[0x49, 0x49, 0x2A, 0x00], [0x4D, 0x4D, 0x00, 0x2A]]),
        ("tiff", [[0x49, 0x49, 0x2A, 0x00], [0x4D, 0x4D, 0x00, 0x2A]]),
    ];

    /// <summary>Pourquoi le fichier <paramref name="nom"/> ne se depose pas ; null s'il se depose.</summary>
    internal static string? RefusFichier(string nom, byte[]? contenu)
    {
        var extension = Path.GetExtension(nom ?? "").TrimStart('.').ToLowerInvariant();
        var type = TypesDeposes.FirstOrDefault(t => t.Extension == extension);
        if (type.Extension is null) return $"« {nom} » n'est pas rangé : seuls les PDF, les images JPG ou PNG et les scans TIFF sont acceptés.";
        if (contenu is null || contenu.Length == 0) return $"« {nom} » est vide : il n'est pas rangé.";
        if (contenu.Length > TailleMax) return $"« {nom} » dépasse {TailleMax / 1024 / 1024} Mo : il n'est pas rangé.";
        if (!type.Signatures.Any(s => contenu.AsSpan().StartsWith(s)))
            return $"« {nom} » n'est pas un vrai {(extension is "jpeg" ? "JPG" : extension is "tif" or "tiff" ? "TIFF" : extension.ToUpperInvariant())} : il n'est pas rangé.";
        return null;
    }

    /// <summary>
    /// SED-009 : ranger un document RECU pour une affaire -- son fichier dans v2.GED_RIG (une archive ZIP, comme RIG v2), son rangement
    /// (origine RECU), et pour une affaire judiciaire son classement (nature choisie ou celle du greffe, origine « GEDJUDInsertionManuelle »).
    /// Refus, rien d'ecrit : type, contenu ou taille refuses, affaire inconnue, nature hors de la liste.
    /// </summary>
    internal static async Task<IssueGeste> DeposerAsync(GesteEnCours geste, DepotDocumentGed d, CancellationToken ct)
    {
        var nom = Path.GetFileName(d.Nom ?? "");
        if (RefusFichier(nom, d.Contenu) is { } refus) return IssueGeste.Refuser(refus);
        var type = (d.TypeEntite ?? "").Trim().ToUpperInvariant();
        if (Tables.FirstOrDefault(t => t.Type == type) is not { } table)
            return IssueGeste.Refuser($"« {d.TypeEntite} » n'est pas une affaire où ranger un document ({string.Join(", ", Tables.Select(t => t.Type))}).");
        var numeroAffaire = await NumeroAffaireAsync(geste.Base, geste.Transaction, table, d.IdEntite, ct);
        if (numeroAffaire is null) return IssueGeste.Refuser($"Aucune affaire {type} n° {d.IdEntite} dans la base du greffe : rien n'est rangé.");
        var judiciaire = EntitesGed.Judiciaires.Contains(type);
        var nature = (d.Nature ?? "").Trim();
        if (judiciaire && nature.Length > 0 && await TableAsync(geste.Base, geste.Transaction, "v2.VIDIGED_PARAMETRAGE", ct)
            && Convert.ToInt32(await ScalaireAsync(geste.Base, geste.Transaction,
                   "SELECT COUNT(*) FROM v2.VIDIGED_PARAMETRAGE WHERE VGPRM_TYPE = 'NATURE_DOC' AND VGPRM_CODE = @n", ct, new SqlParameter("@n", nature)),
                   CultureInfo.InvariantCulture) == 0)
            return IssueGeste.Refuser($"« {nature} » n'est pas une nature de document de la liste (paramétrage de la GED, type NATURE_DOC).");

        var extension = Path.GetExtension(nom).TrimStart('.').ToLowerInvariant();
        var libelle = (d.Libelle ?? "").Trim() is { Length: > 0 } l ? l : Path.GetFileNameWithoutExtension(nom).Trim();
        var numero = Guid.NewGuid().ToString("D").ToUpperInvariant();
        var archive = Archive($"{numero}.{extension}", d.Contenu);
        var pages = extension == "pdf" ? ControleStockage.PagesPdf(d.Contenu) : 1;
        var login = geste.Agent.CompteWindows;
        await CreationV2.InsererAsync(geste, "v2.GED_RIG", "GDRG_ID_GED_RIG", new Dictionary<string, object?>
        {
            ["GDRG_NUM_DOCUMENT"] = numero, ["GDRG_EXTENSION"] = extension, ["GDRG_FICHIER"] = archive, ["GDRG_NOM_FICHIER"] = $"{numero}.{extension}",
            ["GDRG_REFERENCE"] = judiciaire ? ReferenceIndex : null, ["GDRG_LOGIN_NT_ARCHIVAGE"] = Borne(login, 35), ["GDRG_DATE_ARCHIVAGE"] = geste.Maintenant,
        }, ct);
        int? index = judiciaire ? await ClasserAsync(geste, numero, libelle, extension, pages, d.Contenu.Length, type, d.IdEntite, nature, OrigineInsertion, ct) : null;
        var id = await RangerAsync(geste, numero, libelle, pages, OriginesGed.Recu, index is null ? null : ReferenceIndex, index, type, d.IdEntite,
                                   geste.Maintenant, ct);
        var objet = $"le document « {libelle} » de l'affaire {numeroAffaire}";
        return IssueGeste.Ecrit($"« {libelle} » est rangé dans la GED de l'affaire {numeroAffaire}.", [numero],
            new TraceGeste(Famille, Borne(objet, 120), numero, "a cree", null,
                new { Numero = numero, Libelle = libelle, Affaire = $"{type} {d.IdEntite}", Origine = OriginesGed.Recu, Index = index, Rangement = id }));
    }

    /// <summary>Une archive ZIP du fichier <paramref name="nom"/>, comme GedRig.CreateGedRig et le moteur commun.</summary>
    internal static byte[] Archive(string nom, byte[] fichier)
    {
        using var memoire = new MemoryStream();
        using (var zip = new ZipArchive(memoire, ZipArchiveMode.Create, leaveOpen: true))
        using (var entree = zip.CreateEntry(nom, CompressionLevel.Optimal).Open())
            entree.Write(fichier);
        return memoire.ToArray();
    }

    // ===================================================================== RETROUVER

    /// <summary>Le numero de l'affaire (<paramref name="table"/>, <paramref name="id"/>) ; null si elle n'est pas dans la base (ou sa table).</summary>
    internal static async Task<string?> NumeroAffaireAsync(SqlConnection cn, SqlTransaction? tx, TableEntite table, int id, CancellationToken ct)
    {
        if (!await TableAsync(cn, tx, table.Table, ct)) return null;
        var valeur = await ScalaireAsync(cn, tx, $"SELECT TOP (1) ISNULL(CONVERT(varchar(40), {table.Numero}), '') FROM {table.Table} WHERE {table.Id} = @id", ct,
                                         new SqlParameter("@id", id));
        return valeur is string s ? (s.Trim().Length > 0 ? s.Trim() : $"{table.Type} {id}") : null;
    }

    /// <summary>Les criteres de « retrouver » : une affaire (type et id, ou son numero), une source (reference et ligne), un numero.</summary>
    internal sealed record Criteres(string? Type, int? IdEntite, string? Affaire, string? Reference, int? Source, string? Numero);

    /// <summary>
    /// SED-009 : retrouver les documents ranges, les plus recents d'abord (au plus <paramref name="plafond"/>) : d'une affaire (son type et son
    /// id, ou son numero dans chacune des tables d'affaire), d'une source (la colonne qui le reference et sa ligne), ou un numero. Chaque
    /// document dit son affaire, s'il est encore dans VidiGED, et sa nature et son etat dans la GED judiciaire.
    /// </summary>
    internal static async Task<DocumentsGed> DocumentsAsync(SqlConnection cn, Criteres c, int plafond, CancellationToken ct)
    {
        var presentes = new List<TableEntite>();
        foreach (var t in Tables) if (await TableAsync(cn, null, t.Table, ct)) presentes.Add(t);
        var index = await TableAsync(cn, null, "v2.VIDIGED_INDEX", ct);
        var parametrage = index && await TableAsync(cn, null, "v2.VIDIGED_PARAMETRAGE", ct);

        var numeroAffaire = presentes.Count == 0 ? "CAST(NULL AS varchar(40))"
            : "CASE d.TypeEntite " + string.Concat(presentes.Select(t =>
                  $"WHEN '{t.Type}' THEN (SELECT TOP (1) CONVERT(varchar(40), e.{t.Numero}) FROM {t.Table} AS e WHERE e.{t.Id} = d.IdEntite) ")) + "END";
        var filtres = new List<string>();
        var parametres = new List<SqlParameter> { new("@plafond", plafond) };
        if (!string.IsNullOrWhiteSpace(c.Type)) { filtres.Add("d.TypeEntite = @type"); parametres.Add(new("@type", c.Type.Trim().ToUpperInvariant())); }
        if (c.IdEntite is { } idEntite) { filtres.Add("d.IdEntite = @entite"); parametres.Add(new("@entite", idEntite)); }
        if (!string.IsNullOrWhiteSpace(c.Affaire))
        {
            var ou = presentes.Select(t =>
                $"(d.TypeEntite = '{t.Type}' AND d.IdEntite IN (SELECT e.{t.Id} FROM {t.Table} AS e WHERE LTRIM(RTRIM(CONVERT(varchar(40), e.{t.Numero}))) = @affaire))").ToList();
            filtres.Add(ou.Count == 0 ? "1 = 0" : "(" + string.Join(" OR ", ou) + ")");
            parametres.Add(new("@affaire", c.Affaire.Trim()));
        }
        if (!string.IsNullOrWhiteSpace(c.Reference)) { filtres.Add("d.Reference = @reference"); parametres.Add(new("@reference", c.Reference.Trim())); }
        if (c.Source is { } source) { filtres.Add("d.IdSource = @source"); parametres.Add(new("@source", source)); }
        if (!string.IsNullOrWhiteSpace(c.Numero)) { filtres.Add("d.Numero = @numero"); parametres.Add(new("@numero", c.Numero.Trim())); }

        var judiciaire = index
            ? $"""
              OUTER APPLY (SELECT TOP (1) x.VGIDX_ETAT, x.VGIDX_NATURE_DOC{(parametrage
                  ? ", (SELECT TOP (1) p.VGPRM_LIBELLE FROM v2.VIDIGED_PARAMETRAGE AS p WHERE p.VGPRM_TYPE = 'NATURE_DOC' AND p.VGPRM_CODE = x.VGIDX_NATURE_DOC) AS Nature, (SELECT TOP (1) p.VGPRM_LIBELLE FROM v2.VIDIGED_PARAMETRAGE AS p WHERE p.VGPRM_TYPE = 'ETAT' AND p.VGPRM_CODE = x.VGIDX_ETAT) AS Etat"
                  : ", CAST(NULL AS varchar(100)) AS Nature, CAST(NULL AS varchar(100)) AS Etat")}
                           FROM v2.VIDIGED_INDEX AS x
                           WHERE x.VGIDX_GUID_DOCUMENT = TRY_CONVERT(uniqueidentifier, d.Numero) OR x.VGIDX_GUID_DOCUMENT = d.GuidVidiged
                           ORDER BY x.VGIDX_ID_VGIDX) AS j
              """
            : "OUTER APPLY (SELECT CAST(NULL AS varchar(3)) AS VGIDX_ETAT, CAST(NULL AS varchar(50)) AS VGIDX_NATURE_DOC, CAST(NULL AS varchar(100)) AS Nature, CAST(NULL AS varchar(100)) AS Etat) AS j";
        var sql = $"""
            SELECT TOP (@plafond) d.Id, d.Numero, d.Libelle, d.Extension, d.Pages, d.Taille, d.Origine, d.Reference, d.IdSource, d.TypeEntite, d.IdEntite,
                   {numeroAffaire} AS Affaire, d.DateDocument, d.RangeLe, d.RangePar, d.BaseVidiged, j.VGIDX_NATURE_DOC, j.Nature, j.VGIDX_ETAT, j.Etat,
                   COUNT(*) OVER () AS Total
            FROM sed.DocumentGed AS d
            {judiciaire}
            {(filtres.Count == 0 ? "" : "WHERE " + string.Join(" AND ", filtres))}
            ORDER BY d.DateDocument DESC, d.Id DESC
            """;
        var documents = new List<DocumentGed>();
        var total = 0;
        await using var cmd = new SqlCommand(sql, cn);
        cmd.Parameters.AddRange([.. parametres]);
        await using var r = await cmd.ExecuteReaderAsync(ct);
        while (await r.ReadAsync(ct))
        {
            total = r.GetInt32(r.GetOrdinal("Total"));
            string Texte(string c) => r[c] is DBNull ? "" : Convert.ToString(r[c], CultureInfo.InvariantCulture)!.Trim();
            int? Entier(string c) => r[c] is DBNull ? null : Convert.ToInt32(r[c], CultureInfo.InvariantCulture);
            documents.Add(new DocumentGed(r.GetInt32(0), Texte("Numero"), Texte("Libelle"), Texte("Extension"), Entier("Pages"), Entier("Taille"),
                Texte("Origine"), r["Reference"] as string, Entier("IdSource"), r["TypeEntite"] as string, Entier("IdEntite"), Texte("Affaire"),
                (DateTime)r["DateDocument"], (DateTime)r["RangeLe"], Texte("RangePar"), r["BaseVidiged"] is not DBNull,
                Texte("Nature") is { Length: > 0 } n ? n : Texte("VGIDX_NATURE_DOC"), Texte("Etat") is { Length: > 0 } e ? e : Texte("VGIDX_ETAT")));
        }
        return new DocumentsGed([.. documents], total);
    }

    /// <summary>
    /// SED-009 : le fichier du document <paramref name="numero"/>, tel qu'il est range : le fichier de son archive (FichierGed.Extraire), s'il est
    /// present, intact (meme empreinte qu'au rangement) et lisible (<see cref="ControleStockage.Examiner"/>, la regle du controle du stockage) ;
    /// sinon le motif, et aucun contenu.
    /// </summary>
    internal static async Task<FichierGedLu?> FichierAsync(SqlConnection cn, string numero, CancellationToken ct)
    {
        string libelle, extension;
        byte[]? empreinte;
        string? baseVidiged;
        Guid? guidVidiged;
        await using (var cmd = new SqlCommand("SELECT Libelle, Extension, Empreinte, BaseVidiged, GuidVidiged FROM sed.DocumentGed WHERE Numero = @n", cn))
        {
            cmd.Parameters.AddWithValue("@n", numero);
            await using var r = await cmd.ExecuteReaderAsync(ct);
            if (!await r.ReadAsync(ct)) return null;
            (libelle, extension) = (r.GetString(0), r.GetString(1));
            empreinte = r["Empreinte"] as byte[];
            baseVidiged = r["BaseVidiged"] as string;
            guidVidiged = r["GuidVidiged"] as Guid?;
        }
        var nom = $"{libelle}.{extension}";
        var (trouve, archive, nomFichier) = await ArchiveAsync(cn, null, numero, ct);
        var examen = ControleStockage.Examiner(trouve, archive, nomFichier, extension, empreinte, baseVidiged, guidVidiged);
        if (examen.Fichier is not { } fichier) return new FichierGedLu(nom, null, null, 0, examen.Detail);
        return new FichierGedLu(nom, FichierGed.Type(fichier) ?? TypeMime(extension), fichier, examen.Pages);
    }

    /// <summary>L'archive du document <paramref name="numero"/> dans v2.GED_RIG : trouvee ou non, ses octets (null : la ligne n'a pas de fichier)
    /// et le nom du fichier qu'elle porte.</summary>
    internal static async Task<(bool Trouve, byte[]? Archive, string NomFichier)> ArchiveAsync(SqlConnection cn, SqlTransaction? tx, string numero, CancellationToken ct)
    {
        await using var cmd = new SqlCommand("""
            SELECT TOP (1) CONVERT(varbinary(max), GDRG_FICHIER), ISNULL(GDRG_NOM_FICHIER, '') FROM v2.GED_RIG WHERE GDRG_NUM_DOCUMENT = @n ORDER BY GDRG_ID_GED_RIG DESC
            """, cn, tx);
        cmd.Parameters.AddWithValue("@n", numero);
        await using var r = await cmd.ExecuteReaderAsync(ct);
        if (!await r.ReadAsync(ct)) return (false, null, "");
        return (true, r[0] as byte[], r.GetString(1));
    }

    private static string? TypeMime(string extension) => extension.ToLowerInvariant() switch
    {
        "doc" => "application/msword",
        "docx" => "application/vnd.openxmlformats-officedocument.wordprocessingml.document",
        "rtf" => "application/rtf",
        "html" or "htm" => "text/html",
        "xml" => "application/xml",
        _ => null,
    };

    // ===================================================================== REPRENDRE LA GED DE RIG v2

    /// <summary>
    /// SED-009 : la GED que RIG v2 a laissee dans la base du greffe, rangee dans celle de la V3, une fois (un document deja range n'est pas
    /// repris deux fois) et par tranches de <paramref name="plafond"/> :
    ///   1. le document de chaque edition (DEMANDE_EDITION.DMNED_NUM_DOCUMENT_EDITION -> GED_RIG) : l'affaire est l'entite source de l'edition ;
    ///   2. chaque document de la GED judiciaire (VIDIGED_INDEX) : son fichier est celui d'une ligne GED_RIG qui le copie de VidiGED
    ///      (GDRG_GUID_VIDIGED, GedRig.CreateGedRigFromVidiged) s'il y en a une avec son fichier, sinon il reste dans VidiGED (base JUDICIAIRE,
    ///      son GUID) -- le controle du stockage le nomme.
    /// Un document d'edition dont GED_RIG n'a que la reference (le fichier parti dans VidiGED) garde sa base et son GUID VidiGED.
    /// </summary>
    internal static async Task<IssueGeste> ReprendreAsync(GesteEnCours geste, int plafond, CancellationToken ct)
    {
        plafond = Math.Clamp(plafond, 1, 100000);
        var (cn, tx) = (geste.Base, geste.Transaction);
        int editions = 0, index = 0;
        if (await TableAsync(cn, tx, "v2.DEMANDE_EDITION", ct) && await TableAsync(cn, tx, "v2.GED_RIG", ct))
        {
            var pages = (await EditionsV2.ColonnesAsync(geste, "v2.GED_RIG", ct)).Contains("GDRG_NB_PAGE") ? "g.GDRG_NB_PAGE" : "CAST(NULL AS int)";
            var vidiged = (await EditionsV2.ColonnesAsync(geste, "v2.GED_RIG", ct)).Contains("GDRG_GUID_VIDIGED");
            var dateCreation = (await EditionsV2.ColonnesAsync(geste, "v2.DEMANDE_EDITION", ct)).Contains("DMNED_DATE_CREATION") ? "e.DMNED_DATE_CREATION" : "NULL";
            editions = await ExecuterAsync(cn, tx, $"""
                INSERT INTO sed.DocumentGed (Numero, Libelle, Extension, Pages, Taille, Empreinte, Origine, Reference, IdSource, TypeEntite, IdEntite,
                                             DateDocument, RangeLe, RangePar, BaseVidiged, GuidVidiged)
                SELECT TOP (@plafond) g.GDRG_NUM_DOCUMENT, LEFT(ISNULL(NULLIF(LTRIM(RTRIM(e.DMNED_LIBELLE_DOCUMENT)), ''), '(sans libellé)'), 255),
                       LOWER(LTRIM(RTRIM(g.GDRG_EXTENSION))), {pages}, DATALENGTH(g.GDRG_FICHIER), HASHBYTES('SHA2_256', CONVERT(varbinary(max), g.GDRG_FICHIER)),
                       'REPRIS', 'DEMANDE_EDITION.DMNED_NUM_DOCUMENT_EDITION', e.DMNED_ID_DMNED, s.TypeEntite,
                       CASE WHEN s.TypeEntite IS NULL THEN NULL ELSE TRY_CONVERT(int, e.DMNED_VALEUR_ID_SOURCE) END,
                       COALESCE({dateCreation}, g.GDRG_DATE_ARCHIVAGE), @le, @par,
                       {(vidiged ? "CASE WHEN g.GDRG_FICHIER IS NULL AND g.GDRG_GUID_VIDIGED IS NOT NULL THEN ISNULL(g.GDRG_BASE_VIDIGED, '') END, CASE WHEN g.GDRG_FICHIER IS NULL THEN g.GDRG_GUID_VIDIGED END" : "NULL, NULL")}
                FROM (SELECT e.*, ROW_NUMBER() OVER (PARTITION BY e.DMNED_NUM_DOCUMENT_EDITION ORDER BY e.DMNED_ID_DMNED) AS Rang
                      FROM v2.DEMANDE_EDITION AS e WHERE e.DMNED_NUM_DOCUMENT_EDITION IS NOT NULL) AS e
                CROSS APPLY (SELECT TOP (1) * FROM v2.GED_RIG AS g WHERE g.GDRG_NUM_DOCUMENT = e.DMNED_NUM_DOCUMENT_EDITION ORDER BY g.GDRG_ID_GED_RIG DESC) AS g
                CROSS APPLY (SELECT {EntiteSql("e.DMNED_CODE_ENTITE_SOURCE")} AS TypeEntite) AS s
                WHERE e.Rang = 1 AND NOT EXISTS (SELECT 1 FROM sed.DocumentGed AS d WHERE d.Numero = g.GDRG_NUM_DOCUMENT)
                ORDER BY e.DMNED_ID_DMNED
                """, ct, new SqlParameter("@plafond", plafond), new SqlParameter("@le", geste.Maintenant), new SqlParameter("@par", Borne(geste.Agent.CompteWindows, 80)));
        }
        if (editions < plafond && await TableAsync(cn, tx, "v2.VIDIGED_INDEX", ct))
        {
            var x = await EditionsV2.ColonnesAsync(geste, "v2.VIDIGED_INDEX", ct);
            string Col(string c, string defaut) => x.Contains(c) ? "x." + c : defaut;
            var gedVidiged = await TableAsync(cn, tx, "v2.GED_RIG", ct) && (await EditionsV2.ColonnesAsync(geste, "v2.GED_RIG", ct)).Contains("GDRG_GUID_VIDIGED");
            var copie = gedVidiged
                ? "OUTER APPLY (SELECT TOP (1) g.GDRG_NUM_DOCUMENT, g.GDRG_FICHIER FROM v2.GED_RIG AS g WHERE g.GDRG_GUID_VIDIGED = x.VGIDX_GUID_DOCUMENT AND g.GDRG_FICHIER IS NOT NULL AND NOT EXISTS (SELECT 1 FROM sed.DocumentGed AS d2 WHERE d2.Numero = g.GDRG_NUM_DOCUMENT) ORDER BY g.GDRG_ID_GED_RIG DESC) AS g"
                : "OUTER APPLY (SELECT CAST(NULL AS varchar(40)) AS GDRG_NUM_DOCUMENT, CAST(NULL AS varbinary(max)) AS GDRG_FICHIER) AS g";
            // Un GUID indexe deux fois (ou deux index sur la meme copie) donnerait deux fois le meme numero dans la meme instruction : la
            // contrainte UQ_DocumentGed_Numero ferait echouer toute la reprise. Le premier index (le plus ancien) est range, les autres le
            // retrouvent ensuite par son GUID (NOT EXISTS). RIG_DEV n'en a aucun (lu le 21/12/2026), un autre greffe peut en avoir.
            index = await ExecuterAsync(cn, tx, $"""
                INSERT INTO sed.DocumentGed (Numero, Libelle, Extension, Pages, Taille, Empreinte, Origine, Reference, IdSource, TypeEntite, IdEntite,
                                             DateDocument, RangeLe, RangePar, BaseVidiged, GuidVidiged)
                SELECT TOP (@plafond) r.Numero, r.Libelle, r.Extension, r.Pages, r.Taille, r.Empreinte, 'REPRIS', 'VIDIGED_INDEX.VGIDX_GUID_DOCUMENT',
                       r.IdIndex, r.TypeEntite, r.IdEntite, r.DateDocument, @le, @par, r.BaseVidiged, r.GuidVidiged
                FROM (SELECT COALESCE(g.GDRG_NUM_DOCUMENT, CONVERT(varchar(36), x.VGIDX_GUID_DOCUMENT)) AS Numero,
                             LEFT(ISNULL(NULLIF(LTRIM(RTRIM({Col("VGIDX_LIBELLE", "NULL")})), ''), '(sans libellé)'), 255) AS Libelle,
                             LOWER(LTRIM(RTRIM(ISNULL({Col("VGIDX_EXTENSION", "NULL")}, '')))) AS Extension, {Col("VGIDX_NB_PAGES", "NULL")} AS Pages,
                             DATALENGTH(g.GDRG_FICHIER) AS Taille, HASHBYTES('SHA2_256', CONVERT(varbinary(max), g.GDRG_FICHIER)) AS Empreinte,
                             x.VGIDX_ID_VGIDX AS IdIndex, {EntiteSql("x.VGIDX_TYPE_ENTITE")} AS TypeEntite, x.VGIDX_ID_ENTITE AS IdEntite,
                             ISNULL({Col("VGIDX_DATE_RECEPTION", "NULL")}, @le) AS DateDocument,
                             CASE WHEN g.GDRG_NUM_DOCUMENT IS NULL THEN @base END AS BaseVidiged, x.VGIDX_GUID_DOCUMENT AS GuidVidiged,
                             ROW_NUMBER() OVER (PARTITION BY COALESCE(g.GDRG_NUM_DOCUMENT, CONVERT(varchar(36), x.VGIDX_GUID_DOCUMENT))
                                                ORDER BY x.VGIDX_ID_VGIDX) AS Rang
                      FROM v2.VIDIGED_INDEX AS x
                      {copie}
                      WHERE x.VGIDX_GUID_DOCUMENT IS NOT NULL
                        AND NOT EXISTS (SELECT 1 FROM sed.DocumentGed AS d
                                        WHERE d.GuidVidiged = x.VGIDX_GUID_DOCUMENT OR d.Numero = CONVERT(varchar(36), x.VGIDX_GUID_DOCUMENT))) AS r
                WHERE r.Rang = 1
                ORDER BY r.IdIndex
                """, ct, new SqlParameter("@plafond", plafond - editions), new SqlParameter("@le", geste.Maintenant),
                new SqlParameter("@par", Borne(geste.Agent.CompteWindows, 80)), new SqlParameter("@base", BaseJudiciaire));
        }
        var reste = await ResteAReprendreAsync(cn, tx, ct);
        if (editions + index == 0)
            return IssueGeste.Refuser(reste == 0 ? "La GED de RIG v2 est déjà rangée dans celle de RIG v3 : rien à reprendre."
                                                 : $"{reste} document(s) de RIG v2 restent à reprendre, mais aucun ne l'a été.");
        var message = $"{editions + index} document(s) de RIG v2 rangé(s) dans la GED de RIG v3 ({editions} d'éditions, {index} de la GED judiciaire)."
                      + (reste > 0 ? $" Il en reste {reste} : relancez la reprise." : "");
        return IssueGeste.Ecrit(message, [],
            new TraceGeste(Famille, "la reprise de la GED de RIG v2", null, "a cree", null, new { Editions = editions, Judiciaire = index, Reste = reste }));
    }

    /// <summary>Les documents de RIG v2 pas encore ranges (les deux sources de <see cref="ReprendreAsync"/>).</summary>
    internal static async Task<int> ResteAReprendreAsync(SqlConnection cn, SqlTransaction? tx, CancellationToken ct)
    {
        var reste = 0;
        if (await TableAsync(cn, tx, "v2.DEMANDE_EDITION", ct) && await TableAsync(cn, tx, "v2.GED_RIG", ct))
            reste += Convert.ToInt32(await ScalaireAsync(cn, tx, """
                SELECT COUNT(DISTINCT e.DMNED_NUM_DOCUMENT_EDITION) FROM v2.DEMANDE_EDITION AS e
                WHERE EXISTS (SELECT 1 FROM v2.GED_RIG AS g WHERE g.GDRG_NUM_DOCUMENT = e.DMNED_NUM_DOCUMENT_EDITION)
                  AND NOT EXISTS (SELECT 1 FROM sed.DocumentGed AS d WHERE d.Numero = e.DMNED_NUM_DOCUMENT_EDITION)
                """, ct), CultureInfo.InvariantCulture);
        if (await TableAsync(cn, tx, "v2.VIDIGED_INDEX", ct))
            reste += Convert.ToInt32(await ScalaireAsync(cn, tx, """
                SELECT COUNT(*) FROM v2.VIDIGED_INDEX AS x WHERE x.VGIDX_GUID_DOCUMENT IS NOT NULL
                  AND NOT EXISTS (SELECT 1 FROM sed.DocumentGed AS d WHERE d.GuidVidiged = x.VGIDX_GUID_DOCUMENT OR d.Numero = CONVERT(varchar(36), x.VGIDX_GUID_DOCUMENT))
                """, ct), CultureInfo.InvariantCulture);
        return reste;
    }

    // ===================================================================== OUTILS

    internal static async Task<bool> TableAsync(SqlConnection cn, SqlTransaction? tx, string table, CancellationToken ct)
        => await ScalaireAsync(cn, tx, "SELECT OBJECT_ID(@t)", ct, new SqlParameter("@t", table)) is int;

    internal static async Task<object?> ScalaireAsync(SqlConnection cn, SqlTransaction? tx, string sql, CancellationToken ct, params SqlParameter[] p)
    {
        await using var cmd = new SqlCommand(sql, cn, tx) { CommandTimeout = 300 };
        cmd.Parameters.AddRange(p);
        var valeur = await cmd.ExecuteScalarAsync(ct);
        return valeur is DBNull ? null : valeur;
    }

    internal static async Task<int> ExecuterAsync(SqlConnection cn, SqlTransaction? tx, string sql, CancellationToken ct, params SqlParameter[] p)
    {
        await using var cmd = new SqlCommand(sql, cn, tx) { CommandTimeout = 600 };
        cmd.Parameters.AddRange(p);
        return await cmd.ExecuteNonQueryAsync(ct);
    }

    internal static string Borne(string texte, int longueur) => texte.Length > longueur ? texte[..longueur] : texte;
}
