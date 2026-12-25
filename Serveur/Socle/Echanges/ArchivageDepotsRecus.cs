using System.Globalization;
using System.Security.Cryptography;
using Microsoft.Data.SqlClient;
using PdfSharp.Drawing;
using PdfSharp.Pdf;
using PdfSharp.Pdf.IO;
using RigV3.Contrats.EcransGeneres;
using RigV3.Contrats.Socle;
using RigV3.Serveur.Recopie;
using RigV3.Serveur.Socle.Comptes;
using RigV3.Serveur.Socle.EcransGeneres;
using RigV3.Serveur.Socle.Ged;
using RigV3.Serveur.Socle.Greffes;
using RigV3.Serveur.Socle.Supervision;

namespace RigV3.Serveur.Socle.Echanges;

/// <summary>
/// LES DÉPÔTS REÇUS EN LIGNE, RANGÉS DANS LA GED DU DOSSIER (lot 6 du plan-30d57fd7, 25/12/2026). RIG v2 : Edi\DLL\EdiMetier\EdiArchivageGedDemat, une tâche par nature.
/// Une fois la demande validée (« V »), les PDF reçus quittent le dossier de travail pour la GED, et l'acte, la liasse ou l'inscription portent leur référence :
///   - GED_DCA, comptes annuels (Metier\ArchivageDca.cs) : le bilan, la déclaration de confidentialité ou de publication simplifiée, le compte de résultat (fusionné au rapport du
///     commissaire), la présentation simplifiée, chacun sur SON acte déposé ; le document de synthèse sur le dépôt ;
///   - GED_DAS et les actes d'une liasse (Metier\ArchivageActe.cs, ArchivagePjsDas.cs) : une pièce par acte ; les pièces sans acte, réunies, sur le dépôt ;
///   - GED_FORMA, liasses (Metier\ArchivageLiasse.cs) : feuillet 1, feuillet 2 ou bénéficiaires, justificatifs, sur le passage au centre de formalités ;
///   - GED_NOTIF (Metier\ArchivageNotif.cs) : une notification d'un autre greffe, sur le passage de la formalité qu'elle a ouverte : un bordereau « modification d'office » et les pièces reçues ;
///   - GED_NOTIF_CT (Metier\ArchivageNotifCT.cs) : la réponse d'un greffe à une notification émise, en annexe du passage ;
///   - ARCHIVAGE_BDX_INS_M (Metier\ArchivageBordereauInscription.cs) : le bordereau d'une inscription reçue en masse, sur sa formalité.
/// L'état du dépôt passe de « 1 » (à archiver) à « 2 » (archivé, daté), ou à « 6 » (erreur) : rien d'autre n'est alors écrit. Un dépôt archivé n'est plus dû : le rejouer ne fait rien.
///
/// LA PAGE DE GARDE. RIG v2 met devant le bilan, l'acte, le feuillet 2, les bénéficiaires et le bordereau une feuille de numérisation, et le dit (ACTDP_PAGE_GARDE) ; les envois à l'INPI et
/// à Infogreffe la retirent. La V3 la pose aussi, donc le nombre de pages est celui de RIG v2 et les envois ne changent pas ; elle est simple (greffe, dossier, dépôt, pièce, sans sceau ni
/// code-barres : le code-barres sert au numériseur du papier, or rien n'est numérisé ici).
///
/// LA PIÈCE D'UN ACTE. RIG v2 garde le lien (ACTDP_ID_DMCOPJ), que la base V3 n'a pas. Il se retrouve par la nature de l'acte et son rang parmi les pièces reçues de cette nature
/// (TYPE_PJ_CREFO.R_TYPEPJCREF_ABREGE_PIECE) : 42 345 des 42 633 actes reçus depuis 2025 ont la nature de leur pièce (RIG_DEV, 25/12/2026). L'agent peut avoir changé la nature d'un acte :
/// s'il reste un seul acte et une seule pièce, ils vont ensemble ; au-delà le dépôt s'arrête et le dit.
///
/// NON REPRIS : les occultations d'adresse (dépôt « B… ») : RIG v2 les exclut de sa tâche des actes et une seule sur 150 a été archivée depuis 2025 ; la purge du dossier de travail est
/// faite après l'enregistrement, et seulement si « Echanges:Archivage:Purger » vaut « oui ».
/// </summary>
public static class ArchivageDepotsRecus
{
    public const string Dca = "GED_DCA", Actes = "GED_DAS", Liasses = "GED_FORMA", Bordereaux = "ARCHIVAGE_BDX_INS_M", Notifications = "GED_NOTIF", ReponsesNotifications = "GED_NOTIF_CT";
    public static readonly string[] Natures = [Dca, Actes, Liasses, Bordereaux, Notifications, ReponsesNotifications];

    static ArchivageDepotsRecus() => PdfSharp.Fonts.GlobalFontSettings.UseWindowsFontsUnderWindows = true;   // avant toute police (DocumentPdf.cs)

    public const string EtatAArchiver = "1", EtatArchive = "2", EtatErreur = "6";

    /// <summary>Le nom que RIG v2 écrit comme source de l'archivage.</summary>
    private const string Archiveur = "EdiArchivageGedDemat";

    private const string BaseDepot = "DEPOT", BaseFormalite = "FORMALITE", BaseInscription = "INSCRIPTION";

    // Les sélections de RIG v2 : _DematsDcaAArchiver, _DematsDasAArchiver, _IdsDematLiasseCfeAArchiver, et les formalités à archiver.
    private static string Dus(string nature) => nature switch
    {
        Dca => $"""
            SELECT x.DMTDCA_ID_DMTDCA FROM v2.DEMAT_DCA AS x JOIN v2.DEMANDE AS d ON d.DMND_ID_DMND = x.DMTDCA_ID_DMND AND d.DMND_ETAT_DEMANDE = 'V'
            WHERE x.DMTDCA_ARCHIVAGE_ETAT = '{EtatAArchiver}' ORDER BY 1
            """,
        Actes => $"""
            SELECT x.DMTDAS_ID_DMTDAS FROM v2.DEMAT_DAS AS x JOIN v2.DEMANDE AS d ON d.DMND_ID_DMND = x.DMTDAS_ID_DMND AND d.DMND_ETAT_DEMANDE = 'V'
            JOIN rcs.Action AS a ON a.Id = d.DMND_ID_ACTRC
            WHERE x.DMTDAS_ARCHIVAGE_ETAT = '{EtatAArchiver}' AND x.DMTDAS_NUMERO_NATIONAL_INPI NOT LIKE 'B%'
              AND EXISTS (SELECT 1 FROM v2.DEMAT_CREFO_PJ AS p WHERE p.DMCOPJ_ID_DMTDAS = x.DMTDAS_ID_DMTDAS AND p.DMCOPJ_SUPPRIME = 0)
              AND EXISTS (SELECT 1 FROM rcs.ActeDepose AS t WHERE t.IdDepot = a.IdDepot)
            ORDER BY 1
            """,
        Liasses => $"""
            SELECT x.DMTLCF_ID_DMTLCF FROM v2.DEMAT_LIASSE_CFE AS x JOIN v2.DEMANDE AS d ON d.DMND_ID_DMND = x.DMTLCF_ID_DMND AND d.DMND_ETAT_DEMANDE = 'V'
            JOIN rcs.Action AS a ON a.Id = d.DMND_ID_ACTRC JOIN v2.PASSAGE_CFE AS c ON c.PSSGC_ID_PSSCF = a.IdPassageCfe
            WHERE x.DMTLCF_ARCHIVAGE_ETAT = '{EtatAArchiver}'
              AND EXISTS (SELECT 1 FROM v2.DEMAT_CREFO_PJ AS p WHERE p.DMCOPJ_ID_DMTLCF = x.DMTLCF_ID_DMTLCF AND p.DMCOPJ_SUPPRIME = 0)
            ORDER BY 1
            """,
        // RIG v2 pose « 1 » et le passage à la validation de la demande (ULT_9GEDNOTIF). Ici la demande validée suffit : depuis 2024, les 2 547 notifications RCS de demandes « V » de RIG_DEV
        // sont archivées, toutes sur le passage de l'inscription de leur demande ; aucune autre ne l'est.
        Notifications => $"""
            SELECT x.DMTNTF_ID_DMTNTF FROM v2.DEMAT_NOTIF AS x JOIN v2.DEMANDE AS d ON d.DMND_ID_DMND = x.DMTNTF_ID_DMND AND d.DMND_ETAT_DEMANDE = 'V' JOIN rcs.Action AS a ON a.Id = d.DMND_ID_ACTRC
            WHERE x.DMTNTF_TYPE_NOTIF = 'RCS' AND ISNULL(x.DMTNTF_ARCHIVAGE_ETAT, '{EtatAArchiver}') = '{EtatAArchiver}' AND ISNULL(x.DMTNTF_ID_PSSCF, a.IdPassageCfe) IS NOT NULL ORDER BY 1
            """,
        ReponsesNotifications => $"SELECT DMTCT_ID_DMTCT FROM v2.DEMAT_NOTIF_CT WHERE DMTCT_ARCHIVAGE_ETAT = '{EtatAArchiver}' AND DMTCT_ID_PSSCF IS NOT NULL ORDER BY 1",
        // Un bordereau que le moteur d'éditions n'a pas encore produit attend le passage suivant.
        Bordereaux => $"""
            SELECT f.FMEDT_ID_FMEDT FROM v2.FORMALITE_ENDETTEMENT AS f
            WHERE f.FMEDT_VIDI_ARCHIVAGE_ETAT = {EtatAArchiver} AND EXISTS (SELECT 1 FROM v2.EDI_IM_INSCRIPTION AS i JOIN v2.DEMANDE_EDITION AS e ON e.DMNED_CODE_ENTITE_SOURCE = 'IM_INSCR'
                AND e.DMNED_VALEUR_ID_SOURCE = CONVERT(varchar(12), i.IMINS_ID_IMINS) AND e.DMNED_CODE_MAQUETTE LIKE 'IM[_]BORD[_]INS%' AND e.DMNED_NUM_DOCUMENT_EDITION IS NOT NULL
                WHERE i.IMINS_ID_INSCR = f.FMEDT_ID_INSCR)
            ORDER BY 1
            """,
        _ => throw new ArgumentException($"Nature inconnue : « {nature} ».", nameof(nature)),
    };

    public static async Task<IReadOnlyList<int>> AArchiverAsync(SqlConnection baseGreffe, string nature, CancellationToken ct)
    {
        var ids = new List<int>();
        await using var cmd = new SqlCommand(Dus(nature), baseGreffe);
        await using var r = await cmd.ExecuteReaderAsync(ct);
        while (await r.ReadAsync(ct)) ids.Add(r.GetInt32(0));
        return ids;
    }

    private static (string Table, string Etat, string Date, string Id) Suivi(string nature) => nature switch
    {
        Dca => ("v2.DEMAT_DCA", "DMTDCA_ARCHIVAGE_ETAT", "DMTDCA_DATE_ARCHIVAGE", "DMTDCA_ID_DMTDCA"),
        Actes => ("v2.DEMAT_DAS", "DMTDAS_ARCHIVAGE_ETAT", "DMTDAS_DATE_ARCHIVAGE", "DMTDAS_ID_DMTDAS"),
        Liasses => ("v2.DEMAT_LIASSE_CFE", "DMTLCF_ARCHIVAGE_ETAT", "DMTLCF_DATE_ARCHIVAGE", "DMTLCF_ID_DMTLCF"),
        Notifications => ("v2.DEMAT_NOTIF", "DMTNTF_ARCHIVAGE_ETAT", "DMTNTF_DATE_ARCHIVAGE", "DMTNTF_ID_DMTNTF"),
        ReponsesNotifications => ("v2.DEMAT_NOTIF_CT", "DMTCT_ARCHIVAGE_ETAT", "DMTCT_DATE_ARCHIVAGE", "DMTCT_ID_DMTCT"),
        _ => ("v2.FORMALITE_ENDETTEMENT", "FMEDT_VIDI_ARCHIVAGE_ETAT", "FMEDT_VIDI_DATE_ARCHIVAGE", "FMEDT_ID_FMEDT"),
    };

    /// <summary>Range tous les dépôts dus de cette nature, chacun dans SA transaction ; rend les erreurs. <paramref name="racine"/> : le dossier des pièces reçues (DematReception).</summary>
    public static async Task<IReadOnlyList<string>> ArchiverAsync(SqlConnection baseGreffe, string greffe, string nature, string racine, bool purger, Func<DateTime> maintenant, CancellationToken ct)
    {
        var erreurs = new List<string>();
        var (table, etat, date, cle) = Suivi(nature);
        foreach (var id in await AArchiverAsync(baseGreffe, nature, ct))
        {
            ct.ThrowIfCancellationRequested();
            string? erreur = null;
            var dossier = nature switch
            {
                Dca => Path.Combine(racine, greffe, Dix(id)),
                Actes => Path.Combine(racine, greffe, DematActes.Code, Dix(id)),
                Liasses => Path.Combine(racine, greffe, InpiFormalites.Code, Dix(id)),
                Notifications => Path.Combine(racine, greffe, NotificationsGreffes.Reception, Dix(id)),
                ReponsesNotifications => Path.Combine(racine, greffe, NotificationsReponses.PiecesRcs, Dix(id)),
                _ => null,
            };
            await using (var tx = (SqlTransaction)await baseGreffe.BeginTransactionAsync(ct))
            {
                var g = new GesteEnCours(baseGreffe, tx, new GesteEcran(TypeGeste.Creer, [], new Dictionary<string, string>()),
                    new Appelant(0, DematComptesAnnuels.AgentEdi, DematComptesAnnuels.AgentEdi, false, false, false), maintenant(), null!);
                try
                {
                    // Un autre serveur vient peut-être de le ranger : l'état se relit sous verrou.
                    await using (var r = await g.LireAsync($"SELECT 1 FROM {table} WITH (UPDLOCK, ROWLOCK) WHERE {cle} = @id AND ISNULL({etat}, '{EtatAArchiver}') = '{EtatAArchiver}'", ct, new SqlParameter("@id", id)))
                        if (!await r.ReadAsync(ct)) continue;
                    var rangement = new Rangement(g, greffe, dossier ?? "");
                    switch (nature)
                    {
                        case Dca: await DcaAsync(rangement, id, ct); break;
                        case Actes: await ActesAsync(rangement, id, false, ct); break;
                        case Liasses: await LiasseAsync(rangement, id, ct); break;
                        case Notifications: await NotificationAsync(rangement, id, ct); break;
                        case ReponsesNotifications: await ReponseNotificationAsync(rangement, id, ct); break;
                        default: await BordereauAsync(rangement, id, ct); break;
                    }
                    await g.EcrireAsync($"UPDATE {table} SET {etat} = '{EtatArchive}', {date} = @le WHERE {cle} = @id", ct, new SqlParameter("@le", g.Maintenant), new SqlParameter("@id", id));
                    await tx.CommitAsync(ct);
                }
                catch (Exception e) when (e is SqlException or InvalidDataException or IOException or UnauthorizedAccessException or InvalidOperationException or PdfReaderException or FormatException)
                {
                    erreur = e.Message;
                    if (tx.Connection is not null) await tx.RollbackAsync(CancellationToken.None);
                }
            }
            if (erreur is not null)
            {
                erreurs.Add($"{nature} {id} : {erreur}");
                await using var cmd = new SqlCommand($"UPDATE {table} SET {etat} = '{EtatErreur}' WHERE {cle} = @id AND ISNULL({etat}, '{EtatAArchiver}') = '{EtatAArchiver}'", baseGreffe);
                cmd.Parameters.AddWithValue("@id", id);
                await cmd.ExecuteNonQueryAsync(ct);
            }
            // Les pièces sont en GED et la transaction est validée : le dossier de travail peut partir. Un fichier tenu ouvert se dit, le rangement reste acquis.
            else if (purger && dossier is not null && Directory.Exists(dossier))
                try { Directory.Delete(dossier, recursive: true); }
                catch (Exception e) when (e is IOException or UnauthorizedAccessException) { erreurs.Add($"{nature} {id} : rangé, mais le dossier de travail n'a pas pu être effacé ({e.Message})."); }
        }
        return erreurs;
    }

    public const string Purge = "PURGE_DEMAT_GED";

    // Les dossiers de travail de RIG v2 et leurs délais par défaut, en mois, après un refus (_GetDelaiConservationRefus).
    private static readonly (string Dossier, string Table, string Id, string Demande, int MoisRefus)[] Purgeables =
    [
        ("", "v2.DEMAT_DCA", "DMTDCA_ID_DMTDCA", "DMTDCA_ID_DMND", 6), (DematActes.Code, "v2.DEMAT_DAS", "DMTDAS_ID_DMTDAS", "DMTDAS_ID_DMND", 12),
        (InpiFormalites.Code, "v2.DEMAT_LIASSE_CFE", "DMTLCF_ID_DMTLCF", "DMTLCF_ID_DMND", 12), (NotificationsGreffes.Reception, "v2.DEMAT_NOTIF", "DMTNTF_ID_DMTNTF", "DMTNTF_ID_DMND", 6),
    ];

    /// <summary>
    /// Les dossiers de travail qui ne servent plus (EdiPurgeGedDematDirectoriesEdiSortant.cs) : vides, demande refusée depuis 6 ou 12 mois, demande terminée depuis 3 mois. Un dossier sans dépôt en base
    /// ou dont la demande vit encore reste. Un dépôt archivé part à son archivage, pas ici.
    /// </summary>
    public static async Task<IReadOnlyList<string>> APurgerAsync(SqlConnection baseGreffe, string greffe, string racine, DateTime maintenant, CancellationToken ct)
    {
        var partir = new List<string>();
        foreach (var (dossier, table, cle, demande, mois) in Purgeables)
        {
            var chemin = Path.Combine(racine, greffe, dossier);
            if (!Directory.Exists(chemin)) continue;
            var presents = Directory.EnumerateDirectories(chemin).Where(d => Path.GetFileName(d) is { Length: 10 } n && n.All(char.IsAsciiDigit)).ToList();
            if (presents.Count == 0) continue;
            var perimes = new HashSet<int>();
            await using (var cmd = new SqlCommand($"""
                SELECT x.{cle} FROM {table} AS x JOIN v2.DEMANDE AS d ON d.DMND_ID_DMND = x.{demande}
                WHERE d.DMND_ETAT_DEMANDE = 'O' AND d.DMND_DATE_MODIFICATION < @refus OR d.DMND_ETAT_DEMANDE = 'T' AND d.DMND_DATE_MODIFICATION < @terminee
                """, baseGreffe))
            {
                cmd.Parameters.AddWithValue("@refus", maintenant.AddMonths(-mois));
                cmd.Parameters.AddWithValue("@terminee", maintenant.AddMonths(-3));
                await using var r = await cmd.ExecuteReaderAsync(ct);
                while (await r.ReadAsync(ct)) perimes.Add(r.GetInt32(0));
            }
            // Vide : un dossier du jour attend peut-être ses pièces.
            partir.AddRange(presents.Where(d => long.Parse(Path.GetFileName(d), CultureInfo.InvariantCulture) is var id && id <= int.MaxValue && perimes.Contains((int)id)
                || !Directory.EnumerateFileSystemEntries(d).Any() && Directory.GetLastWriteTime(d) < maintenant.AddDays(-1)));
        }
        return partir;
    }

    public static async Task<IReadOnlyList<string>> PurgerAsync(SqlConnection baseGreffe, string greffe, string racine, DateTime maintenant, CancellationToken ct)
    {
        var erreurs = new List<string>();
        foreach (var dossier in await APurgerAsync(baseGreffe, greffe, racine, maintenant, ct))
            try { Directory.Delete(dossier, recursive: true); }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { erreurs.Add($"{Purge} : {dossier} n'a pas pu être effacé ({e.Message})."); }
        return erreurs;
    }

    private static string Dix(int id) => id.ToString("D10", CultureInfo.InvariantCulture);

    /// <summary>Un document rangé : sa référence, ses pages, sa taille et son empreinte, tels que RIG v2 les pose.</summary>
    private sealed record Piece(Guid Guid, int Pages, int Taille, string Md5);

    private sealed class Rangement(GesteEnCours g, string greffe, string dossier)
    {
        public GesteEnCours Geste => g;
        public string Greffe => greffe;

        /// <summary>Un fichier du dossier de travail ; son nom vient de la base, il n'en sort jamais.</summary>
        public byte[] Lire(string nom)
        {
            var chemin = Path.Combine(dossier, nom);
            if (Path.GetFileName(nom) != nom) throw new InvalidDataException($"Le nom de fichier « {nom} » est refusé.");
            if (!Directory.Exists(dossier)) throw new InvalidDataException($"Le répertoire de la démat est inexistant ou inaccessible ({dossier}).");
            if (!File.Exists(chemin)) throw new InvalidDataException($"Le fichier « {chemin} » est inaccessible ou introuvable.");
            var pdf = File.ReadAllBytes(chemin);
            if (pdf.Length == 0) throw new InvalidDataException($"Le fichier « {chemin} » est vide.");
            return pdf;
        }

        /// <summary>L'archive de RIG v2 dans v2.GED_RIG, retrouvée par son identifiant, et sa ligne dans la GED du dossier.</summary>
        public async Task<Piece> RangerAsync(IReadOnlyList<byte[]> pdfs, string baseGed, string libelle, string reference, int idSource, int? dossierRcs, DateTime? date, CancellationToken ct)
        {
            var pdf = pdfs.Count == 1 ? pdfs[0] : DematComptesAnnuels.AssemblerPdf(pdfs);
            int pages;
            using (var lu = PdfReader.Open(new MemoryStream(pdf), PdfDocumentOpenMode.Import)) pages = lu.PageCount;
            if (pages == 0) throw new InvalidDataException($"« {libelle} » : aucune page.");
            var guid = Guid.NewGuid();
            var numero = guid.ToString("D").ToUpperInvariant();
            await CreationV2.InsererAsync(g, "v2.GED_RIG", "GDRG_ID_GED_RIG", new Dictionary<string, object?>
            {
                ["GDRG_NUM_DOCUMENT"] = numero, ["GDRG_GUID_VIDIGED"] = guid, ["GDRG_BASE_VIDIGED"] = baseGed, ["GDRG_EXTENSION"] = "pdf", ["GDRG_NOM_FICHIER"] = numero + ".pdf",
                ["GDRG_FICHIER"] = GedGreffe.Archive(numero + ".pdf", pdf), ["GDRG_REFERENCE"] = reference, ["GDRG_LOGIN_NT_ARCHIVAGE"] = g.Agent.CompteWindows, ["GDRG_DATE_ARCHIVAGE"] = g.Maintenant,
            }, ct);
            if (await GedGreffe.RangerAsync(g, numero, libelle, pages, OriginesGed.Recu, reference, idSource, dossierRcs is null ? null : EntitesGed.DossierRcs, dossierRcs, date ?? g.Maintenant, ct) is null)
                throw new InvalidOperationException($"« {libelle} » n'est pas rangé dans la GED du greffe.");
            return new(guid, pages, pdf.Length, Convert.ToHexString(MD5.HashData(pdf)));
        }
    }

    private static async Task<Dictionary<string, object?>?> LigneAsync(GesteEnCours g, string sql, CancellationToken ct, params SqlParameter[] p) => (await LignesAsync(g, sql, ct, p)).FirstOrDefault();

    private static async Task<List<Dictionary<string, object?>>> LignesAsync(GesteEnCours g, string sql, CancellationToken ct, params SqlParameter[] p)
    {
        var lignes = new List<Dictionary<string, object?>>();
        await using var r = await g.LireAsync(sql, ct, p);
        while (await r.ReadAsync(ct))
            lignes.Add(Enumerable.Range(0, r.FieldCount).ToDictionary(r.GetName, i => r.IsDBNull(i) ? null : r.GetValue(i)));
        return lignes;
    }

    private static string T(object? v) => Convert.ToString(v, CultureInfo.InvariantCulture)?.Trim() ?? "";

    /// <summary>La page de garde : une page A4, un titre et ses lignes.</summary>
    internal static byte[] Garde(string titre, params (string Libelle, string Valeur)[] lignes)
    {
        using var doc = new PdfDocument();
        var page = doc.AddPage();
        page.Width = XUnit.FromMillimeter(210);
        page.Height = XUnit.FromMillimeter(297);
        using (var gfx = XGraphics.FromPdfPage(page))
        {
            var (gras, corps) = (new XFont("Arial", 14, XFontStyleEx.Bold), new XFont("Arial", 11));
            gfx.DrawString(titre, gras, XBrushes.Black, 60, 100);
            var y = 140.0;
            foreach (var (libelle, valeur) in lignes.Where(l => l.Valeur.Length > 0))
            {
                gfx.DrawString(libelle, corps, XBrushes.Black, 60, y);
                gfx.DrawString(valeur, corps, XBrushes.Black, 220, y);
                y += 20;
            }
        }
        using var m = new MemoryStream();
        doc.Save(m);
        return m.ToArray();
    }

    private const string ColonnesDepot = "p.Id AS Depot, p.NumeroDepot, p.DateDepot, a.IdDossier, o.NumeroGestion, o.Siren";

    private static byte[] GardeDepot(Rangement r, Dictionary<string, object?> d, string piece) => Garde("Dépôt reçu par voie électronique",
        ("Greffe", r.Greffe), ("Gestion", T(d["NumeroGestion"])), ("SIREN", T(d["Siren"])), ("Dépôt", T(d["NumeroDepot"])),
        ("Date du dépôt", d["DateDepot"] is DateTime le ? le.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture) : ""), ("Pièce", piece));

    /// <summary>La pièce d'un acte déposé (_UpdateRigArchivage de ArchivageDca et ArchivageActe) : à délivrer, à transmettre à Infogreffe et à l'INPI, à saisir.</summary>
    private static Task ActeRangeAsync(GesteEnCours g, int acte, Piece p, string numeroGed, bool garde, CancellationToken ct) => g.EcrireAsync("""
        UPDATE rcs.ActeDepose SET GuidDocument = @guid, NombrePages = @pages, TailleDocument = @taille, EmpreinteMd5 = @md5, EstCommandable = 1, EtatInfogreffe = '1', EtatInpi = '1',
               NumeroGed = @ged, EstImageATransferer = 1, AvecPageGarde = @garde,
               SaisieBilanTermineeLe = CASE WHEN @garde = 1 THEN NULL ELSE SaisieBilanTermineeLe END, CodeRejetBilan = CASE WHEN @garde = 1 THEN NULL ELSE CodeRejetBilan END
        WHERE Id = @id
        """, ct, new SqlParameter("@guid", p.Guid), new SqlParameter("@pages", p.Pages), new SqlParameter("@taille", p.Taille), new SqlParameter("@md5", p.Md5), new SqlParameter("@ged", numeroGed),
        new SqlParameter("@garde", garde), new SqlParameter("@id", acte));

    private static Task DepotRangeAsync(GesteEnCours g, int depot, Piece p, CancellationToken ct)
        => g.EcrireAsync("UPDATE rcs.Depot SET GuidBordereauMandataire = @guid, NombrePages = @pages WHERE Id = @id", ct, new SqlParameter("@guid", p.Guid), new SqlParameter("@pages", p.Pages), new SqlParameter("@id", depot));

    // ===================================================================== LES COMPTES ANNUELS (ArchivageDca.Archiver)

    private static async Task DcaAsync(Rangement r, int id, CancellationToken ct)
    {
        var g = r.Geste;
        var x = await LigneAsync(g, """
            SELECT DMTDCA_NOM_FICHIER, DMTDCA_NOM_FICHIER_DECLA_CONFI, DMTDCA_NOM_FICHIER_RESULTAT_CONFI, DMTDCA_NOM_FICHIER_PRESENTATION_SIMPLIFIEE, DMTDCA_NOM_FICHIER_RAPPORT_CAC,
                   DMTDCA_NOM_FICHIER_BORDEREAU_MANDATAIRE FROM v2.DEMAT_DCA WHERE DMTDCA_ID_DMTDCA = @id
            """, ct, new SqlParameter("@id", id)) ?? throw new InvalidDataException("Dépôt introuvable.");
        string Nom(string suffixe) => T(x["DMTDCA_NOM_FICHIER" + suffixe]);
        var depots = await LignesAsync(g, $"""
            SELECT DISTINCT {ColonnesDepot}, p.EstConfidentiel, p.EstResultatConfidentiel, p.EstPresentationSimplifiee
            FROM rcs.Depot AS p JOIN rcs.Action AS a ON a.IdDepot = p.Id JOIN rcs.Dossier AS o ON o.Id = a.IdDossier
            WHERE p.IdDepotDemat = @id AND p.IdExercice IS NOT NULL AND EXISTS (SELECT 1 FROM rcs.ActeDepose AS t WHERE t.IdDepot = p.Id) ORDER BY p.Id
            """, ct, new SqlParameter("@id", id));
        if (depots.Count == 0) throw new InvalidDataException("Rien n'est à archiver pour ce dépôt de comptes annuels.");
        // Le rapport du commissaire absent du dossier ne bloque pas, comme RIG v2 ; le réglage DESACTIVER_CAC l'ignore.
        var cac = Nom("_RAPPORT_CAC");
        if (cac.Length > 0 && await LigneAsync(g, "SELECT Valeur FROM soc.Reglage WHERE Code = 'DESACTIVER_CAC'", ct) is { } reglage && T(reglage["Valeur"]).ToLowerInvariant() is "1" or "true" or "oui") cac = "";

        foreach (var d in depots)
        {
            var (confidentiel, resultat, simplifiee) = (d["EstConfidentiel"] is true, d["EstResultatConfidentiel"] is true, d["EstPresentationSimplifiee"] is true);
            var actes = new Dictionary<string, (int Id, string Libelle)>();
            foreach (var a in await LignesAsync(g, """
                SELECT t.Id, RTRIM(t.TypeActe) AS TypeActe, COALESCE(NULLIF(RTRIM(n.LibelleDeveloppe), ''), RTRIM(t.TypeActe), '') AS Libelle
                FROM rcs.ActeDepose AS t LEFT JOIN rcs.TypeActe AS n ON n.Code = t.TypeActe WHERE t.IdDepot = @d ORDER BY t.Ordre, t.Id
                """, ct, new SqlParameter("@d", d["Depot"])))
                actes.TryAdd(T(a["TypeActe"]), ((int)a["Id"]!, T(a["Libelle"])));
            (int Id, string Libelle) Acte(string code, string absent) => actes.TryGetValue(code, out var a) ? a
                : throw new InvalidDataException($"{absent} Ajoutez l'acte au dépôt, puis relancez l'archivage.");

            var nomBilan = Nom("") is { Length: > 0 } b ? b : Nom("_PRESENTATION_SIMPLIFIEE");
            if (nomBilan.Length == 0) throw new InvalidDataException("Aucun nom de fichier Bilan renseigné : numérisez le dépôt à la main.");
            var bilan = Acte("BILA", "L'acte du bilan est manquant.");
            var aRanger = new List<(int Id, string Libelle, char Lettre, bool Garde, List<byte[]> Pdf)> { (bilan.Id, bilan.Libelle, 'X', true, [GardeDepot(r, d, bilan.Libelle), r.Lire(nomBilan)]) };
            if (resultat)
            {
                if (Nom("_RESULTAT_CONFI").Length == 0) throw new InvalidDataException("Le nom du fichier du compte de résultat confidentiel est manquant.");
                var a = Acte("RESUL", "Il s'agit d'un bilan avec compte de résultat confidentiel mais le compte de résultat est manquant.");
                List<byte[]> pdf = [r.Lire(Nom("_RESULTAT_CONFI"))];
                if (cac.Length > 0 && Fichier(r, cac) is { } rapport) pdf.Add(rapport);
                aRanger.Add((a.Id, a.Libelle, 'F', false, pdf));
            }
            if (confidentiel || resultat || simplifiee)
            {
                if (Nom("_DECLA_CONFI").Length == 0) throw new InvalidDataException("Le nom du fichier de la déclaration de confidentialité est manquant.");
                var a = simplifiee ? Acte("SIMPL", "L'acte de déclaration de publication simplifiée est manquant.") : Acte("CONFI", "L'acte de déclaration de confidentialité est manquant.");
                aRanger.Add((a.Id, a.Libelle, 'O', false, [r.Lire(Nom("_DECLA_CONFI"))]));
            }
            if (simplifiee)
            {
                if (Nom("_PRESENTATION_SIMPLIFIEE").Length == 0) throw new InvalidDataException("Le nom du fichier de la présentation simplifiée est manquant.");
                var a = Acte("BILAS", "L'acte de présentation simplifiée est manquant.");
                aRanger.Add((a.Id, a.Libelle, 'X', false, [r.Lire(Nom("_PRESENTATION_SIMPLIFIEE"))]));
            }
            foreach (var a in aRanger)
            {
                var piece = await r.RangerAsync(a.Pdf, BaseDepot, a.Libelle, "ACTE_DEPOSE.ACTDP_GUID_VIDIGED", a.Id, d["IdDossier"] as int?, d["DateDepot"] as DateTime?, ct);
                await ActeRangeAsync(g, a.Id, piece, $"{r.Greffe}{a.Lettre}{a.Id:D8}", a.Garde, ct);
            }
            if (Nom("_BORDEREAU_MANDATAIRE") is { Length: > 0 } synthese)
                await DepotRangeAsync(g, (int)d["Depot"]!, await r.RangerAsync([r.Lire(synthese)], BaseDepot, "Document de synthèse du dépôt", "DEPOT_RCS.DPTRC_GUID_VIDIGED_BordereauMandataire",
                    (int)d["Depot"]!, d["IdDossier"] as int?, d["DateDepot"] as DateTime?, ct), ct);
        }
    }

    private static byte[]? Fichier(Rangement r, string nom)
    {
        try { return r.Lire(nom); }
        catch (InvalidDataException) { return null; }
    }

    // ===================================================================== LES PIÈCES REÇUES (DEMAT_CREFO_PJ)

    private sealed record PieceRecue(int Id, string Type, string Categorie, string Abrege, int? OrdreDuType, string Nom, string? Ged);

    private static async Task<List<PieceRecue>> PiecesAsync(GesteEnCours g, int id, bool liasse, CancellationToken ct)
    {
        var pieces = (await LignesAsync(g, $"""
            SELECT p.DMCOPJ_ID_DMCOPJ, RTRIM(p.DMCOPJ_TYPE_PJ_CREFO) AS Type, RTRIM(t.R_TYPEPJCREF_CATEG_PJ) AS Categorie, RTRIM(t.R_TYPEPJCREF_ABREGE_PIECE) AS Abrege, t.R_TYPEPJCREF_NUM_ORDRE AS OrdreDuType,
                   p.DMCOPJ_NOM_FICHIER, p.DMCOPJ_GUID_GED_RIG
            FROM v2.DEMAT_CREFO_PJ AS p LEFT JOIN v2.TYPE_PJ_CREFO AS t ON t.R_TYPEPJCREF_VALEUR = p.DMCOPJ_TYPE_PJ_CREFO
            WHERE p.{(liasse ? "DMCOPJ_ID_DMTLCF" : "DMCOPJ_ID_DMTDAS")} = @id AND p.DMCOPJ_SUPPRIME = 0 ORDER BY p.DMCOPJ_NUM_ORDRE, p.DMCOPJ_ID_DMCOPJ
            """, ct, new SqlParameter("@id", id)))
            .Select(l => new PieceRecue((int)l["DMCOPJ_ID_DMCOPJ"]!, T(l["Type"]), T(l["Categorie"]), T(l["Abrege"]), l["OrdreDuType"] is { } o ? Convert.ToInt32(o, CultureInfo.InvariantCulture) : null,
                T(l["DMCOPJ_NOM_FICHIER"]), T(l["DMCOPJ_GUID_GED_RIG"]) is { Length: > 0 } ged ? ged : null)).ToList();
        if (pieces.Count(p => p.Type == "A-QUALIFIER") is > 0 and var n) throw new InvalidDataException($"Archivage impossible car il reste {n} PJ en « A-QUALIFIER ».");
        return pieces;
    }

    /// <summary>DocumentGed.SetFullFilePathName : une pièce est dans le dossier de travail, ou déjà dans GED_RIG (DMCOPJ_GUID_GED_RIG).</summary>
    private static async Task<byte[]> ContenuAsync(Rangement r, PieceRecue p, CancellationToken ct) => p.Ged is null ? r.Lire(p.Nom) : await DocumentGedAsync(r.Geste, p.Ged, ct);

    private static async Task<byte[]> DocumentGedAsync(GesteEnCours g, string numero, CancellationToken ct)
    {
        var d = await LigneAsync(g, """
            SELECT TOP (1) GDRG_NOM_FICHIER, GDRG_FICHIER, CONVERT(varbinary(max), GDRG_FICHIER_PDF) AS Pdf FROM v2.GED_RIG WHERE GDRG_NUM_DOCUMENT = @n ORDER BY GDRG_ID_GED_RIG DESC
            """, ct, new SqlParameter("@n", numero)) ?? throw new InvalidDataException($"Le document {numero} est absent de la GED du greffe.");
        var pdf = d["GDRG_FICHIER"] is byte[] archive ? FichierGed.Extraire(archive, T(d["GDRG_NOM_FICHIER"]), out _) : null;
        if (pdf is null || !pdf.AsSpan().StartsWith("%PDF-"u8)) pdf = d["Pdf"] as byte[];
        return pdf is not null && pdf.AsSpan().StartsWith("%PDF-"u8) ? pdf : throw new InvalidDataException($"Le document {numero} de la GED n'est pas un PDF.");
    }

    // ===================================================================== LES ACTES (ArchivageActe, ArchivagePjsDas)

    private static async Task ActesAsync(Rangement r, int id, bool liasse, CancellationToken ct)
    {
        var g = r.Geste;
        var pieces = await PiecesAsync(g, id, liasse, ct);
        var d = await LigneAsync(g, $"""
            SELECT {ColonnesDepot} FROM {(liasse ? "v2.DEMAT_LIASSE_CFE AS x JOIN v2.DEMANDE AS q ON q.DMND_ID_DMND = x.DMTLCF_ID_DMND" : "v2.DEMAT_DAS AS x JOIN v2.DEMANDE AS q ON q.DMND_ID_DMND = x.DMTDAS_ID_DMND")}
            JOIN rcs.Action AS a ON a.Id = q.DMND_ID_ACTRC JOIN rcs.Depot AS p ON p.Id = a.IdDepot JOIN rcs.Dossier AS o ON o.Id = a.IdDossier
            WHERE x.{(liasse ? "DMTLCF_ID_DMTLCF" : "DMTDAS_ID_DMTDAS")} = @id
            """, ct, new SqlParameter("@id", id));
        if (d is null) return;   // une liasse sans dépôt d'actes
        var actes = await LignesAsync(g, """
            SELECT t.Id, RTRIM(t.TypeActe) AS TypeActe, t.GuidDocument, t.EstSansDocument, COALESCE(NULLIF(RTRIM(t.Description), ''), NULLIF(RTRIM(n.LibelleDeveloppe), ''), RTRIM(t.TypeActe), '') AS Libelle
            FROM rcs.ActeDepose AS t LEFT JOIN rcs.TypeActe AS n ON n.Code = t.TypeActe WHERE t.IdDepot = @d ORDER BY t.Ordre, t.Id
            """, ct, new SqlParameter("@d", d["Depot"]));
        var restantes = pieces.Where(p => p.Abrege.Length > 0).ToList();
        var liees = new Dictionary<int, PieceRecue>();
        foreach (var a in actes)
            if (restantes.Find(p => string.Equals(p.Abrege, T(a["TypeActe"]), StringComparison.OrdinalIgnoreCase)) is { } p)
            {
                liees[(int)a["Id"]!] = p;
                restantes.Remove(p);
            }
        // L'agent a changé la nature d'un acte en saisissant : s'il reste UN acte à ranger et UNE pièce, c'est la sienne ; au-delà, rien ne le dit. Un acte sans aucune pièce restante
        // n'en a pas reçu : il se numérise à la main et n'arrête rien, comme dans RIG v2.
        var orphelins = actes.Where(a => !liees.ContainsKey((int)a["Id"]!) && a["GuidDocument"] is not Guid && a["EstSansDocument"] is not true).ToList();
        if (orphelins.Count == 1 && restantes.Count == 1)
        {
            liees[(int)orphelins[0]["Id"]!] = restantes[0];
            orphelins.Clear();
        }
        if (orphelins.Count > 0 && restantes.Count > 0)
            throw new InvalidDataException($"L'acte « {T(orphelins[0]["Libelle"])} » n'a aucune pièce reçue de sa nature ({T(orphelins[0]["TypeActe"])}) : numérisez-le ou qualifiez sa pièce.");
        var ranges = 0;
        foreach (var a in actes.Where(a => a["GuidDocument"] is not Guid))   // un acte déjà archivé est ignoré, comme RIG v2
        {
            var acte = (int)a["Id"]!;
            if (!liees.TryGetValue(acte, out var piece)) continue;
            var range = await r.RangerAsync([GardeDepot(r, d, T(a["Libelle"])), await ContenuAsync(r, piece, ct)], BaseDepot, T(a["Libelle"]), "ACTE_DEPOSE.ACTDP_GUID_VIDIGED", acte, d["IdDossier"] as int?,
                d["DateDepot"] as DateTime?, ct);
            await ActeRangeAsync(g, acte, range, $"{r.Greffe}X{acte:D8}", true, ct);
            ranges++;
        }
        if (liasse) return;   // les pièces d'une liasse sans acte sont ses justificatifs
        var autres = pieces.Except(liees.Values).ToList();
        if (ranges == 0 && autres.Count == 0) throw new InvalidDataException("Rien n'est à archiver pour ce dépôt d'actes.");
        if (autres.Count == 0) return;
        var pdf = new List<byte[]>();
        foreach (var p in autres) pdf.Add(await ContenuAsync(r, p, ct));
        await DepotRangeAsync(g, (int)d["Depot"]!, await r.RangerAsync(pdf, BaseDepot, "Pièces non diffusables", "DEPOT_RCS.DPTRC_GUID_VIDIGED_BordereauMandataire", (int)d["Depot"]!, d["IdDossier"] as int?,
            d["DateDepot"] as DateTime?, ct), ct);
    }

    // ===================================================================== LES LIASSES (ArchivageLiasse)

    private static async Task LiasseAsync(Rangement r, int id, CancellationToken ct)
    {
        var g = r.Geste;
        await ActesAsync(r, id, true, ct);
        var pieces = await PiecesAsync(g, id, true, ct);
        const string Champs = """
            c.PSSGC_ID_PSSCF, c.PSSGC_TYPE_LIASSE_CFE, c.PSSGC_NUM_LIAISON, c.PSSGC_ENVOI_LIASSE1_ETAT, c.PSSGC_VIDI_GUID_LIASSE1, c.PSSGC_VIDI_GUID_PJ, a.IdDossier, o.NumeroGestion, o.Siren, i.DateFormalite, q.DMND_NUM_DEMANDE
            """;
        Task<Dictionary<string, object?>?> Passage(string action) => LigneAsync(g, $"""
            SELECT {Champs} FROM v2.DEMAT_LIASSE_CFE AS x JOIN v2.DEMANDE AS q ON q.DMND_ID_DMND = x.DMTLCF_ID_DMND JOIN rcs.Action AS a ON a.Id = {action}
            JOIN rcs.InscriptionRegistre AS i ON i.Id = a.IdInscriptionRegistre JOIN rcs.Dossier AS o ON o.Id = a.IdDossier JOIN v2.PASSAGE_CFE AS c ON c.PSSGC_ID_PSSCF = a.IdPassageCfe
            WHERE x.DMTLCF_ID_DMTLCF = @id
            """, ct, new SqlParameter("@id", id));
        var principal = await Passage("q.DMND_ID_ACTRC");
        if (principal is null) return;   // sans inscription au registre, RIG v2 n'archive que les actes
        // La déclaration des bénéficiaires faite avec la formalité a son propre passage (DMND_ID_ACTION_2).
        var beneficiaires = await Passage("ISNULL(q.DMND_ID_ACTION_2, q.DMND_ID_ACTRC)");

        async Task Ranger(Dictionary<string, object?>? c, List<PieceRecue> choisies, string suffixe, string libelle, bool garde)
        {
            if (c is null || choisies.Count == 0) return;
            if (T(c["PSSGC_TYPE_LIASSE_CFE"]).Length == 0) throw new InvalidDataException($"Le type de liasse est vide ({T(c["NumeroGestion"])} / {T(c["DMND_NUM_DEMANDE"])}).");
            var pdf = new List<byte[]>();
            if (garde)
                pdf.Add(Garde("Formalité reçue par voie électronique", ("Greffe", r.Greffe), ("Gestion", T(c["NumeroGestion"])), ("SIREN", T(c["Siren"])), ("Liaison", T(c["PSSGC_NUM_LIAISON"])),
                    ("Demande", T(c["DMND_NUM_DEMANDE"])), ("Formalité du", c["DateFormalite"] is DateTime le ? le.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture) : ""), ("Pièce", libelle)));
            foreach (var p in choisies) pdf.Add(await ContenuAsync(r, p, ct));
            var passage = (int)c["PSSGC_ID_PSSCF"]!;
            var piece = await r.RangerAsync(pdf, BaseFormalite, libelle, $"PASSAGE_CFE.PSSGC_VIDI_GUID_{suffixe}", passage, c["IdDossier"] as int?, c["DateFormalite"] as DateTime?, ct);
            await g.EcrireAsync($"""
                UPDATE v2.PASSAGE_CFE SET PSSGC_VIDI_GUID_{suffixe} = @guid, PSSGC_VIDI_TAILLE_{suffixe} = @taille, PSSGC_VIDI_NB_PAGE_{suffixe} = @pages, PSSGC_VIDI_DATE_ARCHIVAGE = @le, PSSGC_IS_DEMAT = 0
                    {(suffixe == "LIASSE1" ? ", PSSGC_ENVOI_LIASSE1_ETAT = 1" : "")} WHERE PSSGC_ID_PSSCF = @id
                """, ct, new SqlParameter("@guid", piece.Guid), new SqlParameter("@taille", piece.Taille), new SqlParameter("@pages", piece.Pages), new SqlParameter("@le", g.Maintenant), new SqlParameter("@id", passage));
        }

        // Le feuillet 1 ; à défaut de son premier type, le premier type du feuillet 2 (GetLiassesToArchive, :153-166).
        var remplace = !pieces.Any(p => p is { Categorie: "1-LIASSE1", OrdreDuType: 1 });
        if (T(principal["PSSGC_ENVOI_LIASSE1_ETAT"]) != "10" && T(principal["PSSGC_VIDI_GUID_LIASSE1"]).Length == 0)
            await Ranger(principal, [.. pieces.Where(p => p.Categorie == "1-LIASSE1" || remplace && p is { Categorie: "1-LIASSE2", OrdreDuType: 1 })], "LIASSE1", "Liasse n°1", false);
        await Ranger(principal, [.. pieces.Where(p => p.Categorie == "1-LIASSE2")], "LIASSE", "Liasse n°2", true);
        await Ranger(beneficiaires, [.. pieces.Where(p => p.Categorie == "1-LIASSEBE")], "LIASSE", "Bénéficiaires effectifs", true);
        if (T(principal["PSSGC_VIDI_GUID_PJ"]).Length == 0)
            await Ranger(principal, [.. pieces.Where(p => p.Categorie == "3-JUSTIF")], "PJ", "Justificatifs", false);
    }

    // ===================================================================== LES NOTIFICATIONS DES AUTRES GREFFES (ArchivageNotif, ArchivageNotifCT)

    private static async Task<List<byte[]>> FichiersNotifAsync(Rangement r, string sql, int id, CancellationToken ct)
    {
        var pdf = new List<byte[]>();
        foreach (var f in await LignesAsync(r.Geste, sql, ct, new SqlParameter("@id", id)))
        {
            var nom = T(f["Nom"]);
            if (!nom.EndsWith(".pdf", StringComparison.OrdinalIgnoreCase)) throw new InvalidDataException($"Type de fichier non géré ({nom})");
            pdf.Add(r.Lire(nom));
        }
        return pdf;
    }

    /// <summary>Le bordereau de la modification d'office sur PSSGC_*_LIASSE, les pièces reçues (courrier puis Kbis) sur PSSGC_*_PJ. Sans pièce, le bordereau seul.</summary>
    private static async Task NotificationAsync(Rangement r, int id, CancellationToken ct)
    {
        var g = r.Geste;
        var c = await LigneAsync(g, """
            SELECT c.PSSGC_ID_PSSCF, c.PSSGC_NUM_LIAISON, c.PSSGC_TYPE_LIASSE_CFE, a.Id AS IdAction, a.IdDossier, a.DateArrivee, o.NumeroGestion, o.Siren, i.DateFormalite, i.NumeroChrono,
                COALESCE(m.Denomination, CONCAT_WS(' ', RTRIM(p.Civilite), RTRIM(COALESCE(p.NomUsage, p.Patronyme)), RTRIM(p.Prenom))) AS Nom
            FROM v2.DEMAT_NOTIF AS x JOIN v2.DEMANDE AS d ON d.DMND_ID_DMND = x.DMTNTF_ID_DMND JOIN rcs.Action AS a ON a.Id = d.DMND_ID_ACTRC
            JOIN v2.PASSAGE_CFE AS c ON c.PSSGC_ID_PSSCF = ISNULL(x.DMTNTF_ID_PSSCF, a.IdPassageCfe) JOIN rcs.Dossier AS o ON o.Id = a.IdDossier JOIN rcs.InscriptionRegistre AS i ON i.Id = a.IdInscriptionRegistre
            OUTER APPLY (SELECT TOP (1) z.Denomination FROM rcs.InscritMoral AS z WHERE z.IdDossier = o.Id) AS m OUTER APPLY (SELECT TOP (1) z.* FROM rcs.InscritPhysique AS z WHERE z.IdDossier = o.Id) AS p
            WHERE x.DMTNTF_ID_DMTNTF = @id
            """, ct, new SqlParameter("@id", id)) ?? throw new InvalidDataException("Le passage de la formalité ouverte par la notification est introuvable.");
        var dit = $"({T(c["NumeroGestion"])} / {T(c["PSSGC_NUM_LIAISON"])})";
        if (T(c["PSSGC_NUM_LIAISON"]).Length == 0) throw new InvalidDataException($"Le numéro de liaison est vide {dit}.");
        if (T(c["PSSGC_TYPE_LIASSE_CFE"]).Length == 0) throw new InvalidDataException($"Le type de liasse est vide {dit}.");
        if (T(c["NumeroChrono"]).Length == 0) throw new InvalidDataException($"Le numéro chrono est vide {dit}.");
        if (c["DateFormalite"] is not DateTime formalite) throw new InvalidDataException($"La date de la formalité est vide {dit}.");
        var (passage, dossier) = ((int)c["PSSGC_ID_PSSCF"]!, c["IdDossier"] as int?);
        var mentions = (await LignesAsync(g, "SELECT t.LibelleDeveloppe AS Texte FROM rcs.EvenementRegistre AS e JOIN rcs.TypeEvenementRegistre AS t ON t.Code = e.TypeEvenement WHERE e.IdAction = @a ORDER BY e.Ordre, e.Id",
            ct, new SqlParameter("@a", c["IdAction"]))).Select(l => T(l["Texte"])).Where(t => t.Length > 0);
        var bordereau = Garde("Modification d'office au registre du commerce et des sociétés",
            [("Greffe", r.Greffe), ("N° de liaison", T(c["PSSGC_NUM_LIAISON"])), ("N° de chrono", T(c["NumeroChrono"])), ("Dossier", $"{T(c["Siren"])} — {T(c["NumeroGestion"])}"), ("Personne", T(c["Nom"])),
             ("Formalité du", Jour(formalite)), ("En date du", c["DateArrivee"] is DateTime arrivee ? Jour(arrivee) : "???"), .. mentions.SelectMany((m, i) => Plier(m, 62).Select((l, j) => (i + j == 0 ? "Objet" : j == 0 ? "—" : " ", l)))]);

        async Task Ranger(IReadOnlyList<byte[]> pdf, string suffixe, string libelle)
        {
            var piece = await r.RangerAsync(pdf, BaseFormalite, libelle, $"PASSAGE_CFE.PSSGC_VIDI_GUID_{suffixe}", passage, dossier, formalite, ct);
            await g.EcrireAsync($"""
                UPDATE v2.PASSAGE_CFE SET PSSGC_VIDI_GUID_{suffixe} = @guid, PSSGC_VIDI_TAILLE_{suffixe} = @taille, PSSGC_VIDI_NB_PAGE_{suffixe} = @pages, PSSGC_VIDI_DATE_ARCHIVAGE = @le, PSSGC_IS_DEMAT = 1
                WHERE PSSGC_ID_PSSCF = @id
                """, ct, new SqlParameter("@guid", piece.Guid), new SqlParameter("@taille", piece.Taille), new SqlParameter("@pages", piece.Pages), new SqlParameter("@le", g.Maintenant), new SqlParameter("@id", passage));
        }

        var recues = await FichiersNotifAsync(r, "SELECT DTNFIC_NOM_FICHIER AS Nom FROM v2.DEMAT_NOTIF_FICHIERS WHERE DTNFIC_ID_DMTNTF = @id ORDER BY DTNFIC_TYPE_DOCUMENT DESC, DTNFIC_ID_DTNFIC", id, ct);
        await Ranger([bordereau], "LIASSE", "Bordereau de modification d'office");
        if (recues.Count > 0) await Ranger(recues, "PJ", "Notification reçue");
        // « 2 » : validée dans RIG, la réponse au greffe émetteur peut partir (ULT_9GEDNOTIF, NotificationsEmises.cs).
        await g.EcrireAsync("UPDATE v2.DEMAT_NOTIF SET DMTNTF_ID_PSSCF = @p, DMTNTF_ETAT_TRAITEMENT = CASE DMTNTF_ETAT_TRAITEMENT WHEN '1' THEN '2' ELSE DMTNTF_ETAT_TRAITEMENT END, DMTNTF_DATE_TRAITEMENT_RIG = ISNULL(DMTNTF_DATE_TRAITEMENT_RIG, @le) WHERE DMTNTF_ID_DMTNTF = @id", ct,
            new SqlParameter("@p", passage), new SqlParameter("@le", g.Maintenant), new SqlParameter("@id", id));
    }

    private static string Jour(DateTime d) => d.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture);

    /// <summary>Un texte coupé aux espaces, pour tenir dans la largeur de la page.</summary>
    private static IEnumerable<string> Plier(string texte, int large)
    {
        var ligne = "";
        foreach (var mot in texte.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries))
        {
            if (ligne.Length > 0 && ligne.Length + 1 + mot.Length > large) { yield return ligne; ligne = ""; }
            ligne += (ligne.Length > 0 ? " " : "") + mot;
        }
        if (ligne.Length > 0) yield return ligne;
    }

    /// <summary>Les pièces de la réponse (courrier, facture, Kbis), réunies en une annexe du passage.</summary>
    private static async Task ReponseNotificationAsync(Rangement r, int id, CancellationToken ct)
    {
        var g = r.Geste;
        var c = await LigneAsync(g, """
            SELECT TOP (1) x.DMTCT_ID_PSSCF, RTRIM(x.DMTCT_GREFFE_EMETTEUR) AS Emetteur, a.IdDossier FROM v2.DEMAT_NOTIF_CT AS x JOIN rcs.Action AS a ON a.IdPassageCfe = x.DMTCT_ID_PSSCF
            WHERE x.DMTCT_ID_DMTCT = @id ORDER BY a.Id
            """, ct, new SqlParameter("@id", id)) ?? throw new InvalidDataException("L'inscription de la notification d'origine est introuvable.");
        var libelle = $"Pièce jointe ({T(c["Emetteur"])})";
        var recues = await FichiersNotifAsync(r, "SELECT DTCTFIC_NOM_FICHIER AS Nom FROM v2.DEMAT_NOTIF_CT_FICHIERS WHERE DTCTFIC_ID_DMTCT = @id ORDER BY DTCTFIC_TYPE_DOCUMENT, DTCTFIC_ID_DTCTFIC", id, ct);
        var annexe = await g.InsererAsync("v2.PASSAGE_CFE_GED_ANNEXES", "PSSDT_ID_PSSDT", new Dictionary<string, object?>
        {
            ["PSSDT_ID_PSSCF"] = c["DMTCT_ID_PSSCF"], ["PSSDT_IS_DEMAT"] = true, ["PSSDT_DATE_CREATION"] = g.Maintenant, ["PSSDT_NOM_UTILISATEUR_CREATION"] = g.Agent.CompteWindows,
            ["PSSDT_LIBELLE_PIECE"] = libelle, ["PSSDT_DATE_PIECE"] = g.Maintenant, ["PSSDT_VIDI_DATE_ARCHIVAGE"] = g.Maintenant, ["PSSDT_VIDI_EXTENTION"] = ".pdf",
        }, ct);
        if (recues.Count == 0) return;
        var piece = await r.RangerAsync(recues, BaseFormalite, libelle, "PASSAGE_CFE_GED_ANNEXES.PSSDT_VIDI_GUID", annexe, c["IdDossier"] as int?, g.Maintenant, ct);
        await g.EcrireAsync("UPDATE v2.PASSAGE_CFE_GED_ANNEXES SET PSSDT_VIDI_GUID = @guid, PSSDT_VIDI_TAILLE_DOC = @taille, PSSDT_VIDI_NB_PAGE = @pages WHERE PSSDT_ID_PSSDT = @id", ct,
            new SqlParameter("@guid", piece.Guid), new SqlParameter("@taille", piece.Taille), new SqlParameter("@pages", piece.Pages), new SqlParameter("@id", annexe));
    }

    // ===================================================================== LES BORDEREAUX D'INSCRIPTION (ArchivageBordereauInscription)

    private static async Task BordereauAsync(Rangement r, int id, CancellationToken ct)
    {
        var g = r.Geste;
        var d = await LigneAsync(g, """
            SELECT TOP (1) e.DMNED_NUM_DOCUMENT_EDITION, i.NumeroInscription, i.TypeInscription, i.DateInscription
            FROM v2.FORMALITE_ENDETTEMENT AS f JOIN rec.Inscription AS i ON i.Id = f.FMEDT_ID_INSCR JOIN v2.EDI_IM_INSCRIPTION AS m ON m.IMINS_ID_INSCR = i.Id
            JOIN v2.DEMANDE_EDITION AS e ON e.DMNED_CODE_ENTITE_SOURCE = 'IM_INSCR' AND e.DMNED_VALEUR_ID_SOURCE = CONVERT(varchar(12), m.IMINS_ID_IMINS) AND e.DMNED_CODE_MAQUETTE LIKE 'IM[_]BORD[_]INS%'
            WHERE f.FMEDT_ID_FMEDT = @id AND e.DMNED_NUM_DOCUMENT_EDITION IS NOT NULL ORDER BY e.DMNED_ID_DMNED DESC
            """, ct, new SqlParameter("@id", id)) ?? throw new InvalidDataException("Le bordereau de l'inscription est introuvable.");
        var le = d["DateInscription"] as DateTime?;
        var (numero, type, jour) = (T(d["NumeroInscription"]), T(d["TypeInscription"]), le?.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture) ?? "");
        var piece = await r.RangerAsync([Garde("Inscription reçue par voie électronique", ("Greffe", r.Greffe), ("Inscription", numero), ("Nature", type), ("Date", jour)),
            await DocumentGedAsync(g, T(d["DMNED_NUM_DOCUMENT_EDITION"]), ct)], BaseInscription, $"Inscription : {numero} ({type}) du {jour}", "FORMALITE_ENDETTEMENT.FMEDT_VIDI_GUID", id, null, le, ct);
        await g.EcrireAsync("""
            UPDATE v2.FORMALITE_ENDETTEMENT SET FMEDT_VIDI_GUID = @guid, FMEDT_VIDI_TAILLE_DOC = @taille, FMEDT_VIDI_NB_PAGE = @pages, FMEDT_VIDI_EXTENSION = '.PDF', FMEDT_VIDI_SOURCE = @source
            WHERE FMEDT_ID_FMEDT = @id
            """, ct, new SqlParameter("@guid", piece.Guid), new SqlParameter("@taille", piece.Taille), new SqlParameter("@pages", piece.Pages), new SqlParameter("@source", Archiveur), new SqlParameter("@id", id));
    }
}

/// <summary>
/// Le passage de l'archivage (la tâche EdiSortantExtraireRig de RIG v2) : éteint tant que « Echanges:Archivage:Greffes » est vide. Rien ne sort du greffe. « Echanges:Archivage:Purger » = « oui »
/// efface le dossier de travail d'un dépôt une fois ses pièces en GED (le paramètre PurgeFichiers de RIG v2).
/// </summary>
public sealed class EchangeArchivageDepots(CatalogueGreffes catalogue, BaseRig commune, JournalErreurs journal, ReglagesSupervision supervision, IConfiguration configuration, TimeProvider? horloge = null)
    : EchangePlanifie(catalogue, commune, journal, supervision, configuration, CleGreffes, horloge)
{
    public const string CleGreffes = "Echanges:Archivage:Greffes", ClePurger = "Echanges:Archivage:Purger", NomTraitement = "echanges-archivage-depots";

    public override string Nom => NomTraitement;

    private bool AvecPurge => Configuration[ClePurger]?.Trim().ToLowerInvariant() == "oui";

    protected override async Task<IReadOnlyList<string>> DuesAsync(FicheGreffe greffe, SqlConnection cn, DateTime local, CancellationToken ct)
    {
        await using var baseGreffe = await Catalogue.OuvrirBaseV3Async(greffe.Code, ct);
        var dues = new List<string>();
        foreach (var nature in ArchivageDepotsRecus.Natures)
            if ((await ArchivageDepotsRecus.AArchiverAsync(baseGreffe, nature, ct)).Count > 0) dues.Add(nature);
        // La purge parcourt tous les dossiers de travail : une fois par semaine chez RIG v2, le samedi vers 6 h.
        if (AvecPurge && local is { DayOfWeek: DayOfWeek.Saturday, Hour: 6 } && (await ArchivageDepotsRecus.APurgerAsync(baseGreffe, greffe.Code, Dossier(DematReception.CleDossierPieces)!, Maintenant(), ct)).Count > 0)
            dues.Add(ArchivageDepotsRecus.Purge);
        return dues;
    }

    protected override async Task<IReadOnlyList<string>> JouerAsync(string greffe, string charge, SqlConnection cn, CancellationToken ct)
    {
        if (charge != ArchivageDepotsRecus.Purge && !ArchivageDepotsRecus.Natures.Contains(charge)) throw ChargeInconnue(charge);
        await using var baseGreffe = await Catalogue.OuvrirBaseV3Async(greffe, ct);
        if (charge == ArchivageDepotsRecus.Purge)
            return AvecPurge ? await ArchivageDepotsRecus.PurgerAsync(baseGreffe, greffe, Dossier(DematReception.CleDossierPieces)!, Maintenant(), ct) : [];
        return await ArchivageDepotsRecus.ArchiverAsync(baseGreffe, greffe, charge, Dossier(DematReception.CleDossierPieces)!, AvecPurge, Maintenant, ct);
    }
}
