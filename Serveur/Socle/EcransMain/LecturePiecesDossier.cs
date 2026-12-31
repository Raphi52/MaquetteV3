using System.Data;
using System.Globalization;
using Microsoft.Data.SqlClient;
using RigV3.Contrats.EcransMain;
using RigV3.Serveur.Socle.EcransGeneres;
using RigV3.Serveur.Socle.Editions;
using RigV3.Serveur.Socle.Greffes;

namespace RigV3.Serveur.Socle.EcransMain;

/// <summary>
/// LES PIÈCES D'UN DOSSIER RCS, rangées comme la visionneuse de RIG v2. LECTURE SEULE (LectureV2) ; aucun fichier n'est lu ici.
///
/// SOURCE (ancien RIG). Deux visionneuses : PROC_VGED, « obsolète, remplacé par PROC_VDOSSIER » (Documentation\reference\proc\proc_vged.md),
/// et PROC_VDOSSIER, celle des greffes (ETP_VGED\OPE_VGED.cs, cité ci-dessous par méthode ; ses nœuds dans Nodes\). Les cinq rubriques, leurs
/// libellés et leur ordre sont ceux de PROC_VGED (_InitTreeview) ; PROC_VDOSSIER y ajoute les éditions et l'annonce du BODACC.
///   - DÉPÔTS (_RechercherDocActes, _RechercherDocBilans ; DossierRCS.DepotsActes, .Depots) : par rcs.Action, du plus récent au plus
///     ancien (date puis numéro). Comptes annuels : catégorie B, K, G, J ou P, ou dépôt rattaché à un exercice (FDDA 13837) ; tous les autres
///     sont des dépôts d'actes. Les actes, par ACTDP_NUM_ORDRE, avec leur « Pièce non diffusable » (bordereau du mandataire, de l'acte ou du
///     dépôt) et les pièces jointes de l'action typées ACTE ou BILAN (ACRGA_TYPE_PIECE). Libellé d'un acte (DocActeDepose.Libelle) :
///     ACTDP_DESCRIPTION, sinon le développé de son abrégé. Sans document : ACTDP_COMMANDABLE = 0 (IsNumerisable) ou ACTDP_SANS_DOCUMENT = 1.
///   - FORMALITÉS (_RechercherFormalites) : INSCRIPTION_RCS du dossier, par date décroissante ; la liasse du passage CFE (sauf EDI_MOF, EDI_ROF et
///     les demandes ROFSURV, MOFSURV, FDDA 15259), son feuillet 1, sa pièce non diffusable, ses annexes, l'annonce du BODACC quand elle a une
///     adresse, les éditions VB6 d'un modèle R_CODEMODELE_VDAS.
///   - INSCRIPTIONS (FolderInscriptions.FindInscriptions, .FindDocuments) : celles dont la personne du dossier est débitrice (rcs.PartieSurete),
///     par date décroissante ; la formalité d'endettement de l'inscription, de chaque mention en marge et de la radiation, et leurs annexes.
///     Leurs annexes à leur libellé (DocInscriptionGedAnnexe.Libelle, DocFormaliteEndettementGedAnnexe.Libelle).
///   - PIÈCES JOINTES D'UN DÉPÔT (DEPOT_RCS_GED_ANNEXES, RIG v2 2026.6.6) : dans la chemise du dépôt, voir RequeteJointesDepot.
///   - PIÈCES JOINTES (_RechercherPJ) : ACTION_RCS_GED_ANNEXES sans type, la plus récemment ajoutée d'abord.
///   - ÉDITIONS (_GetIEditionsVGED, _Algo2RechercheIEditionVGED, _AutresEditions) : DEMANDE_EDITION et LIGNE_EDITION des demandes du dossier (hors
///     inscriptions), de ses formalités et de ses inscriptions. La catégorie du traitement (soc.Fonction.CategorieGed) dit la rubrique ; dans la
///     rubrique, la demande dit le dépôt ou la formalité (son action, sinon le numéro de liaison du passage CFE). Le reste : « Réclamations »,
///     « Refus » ou « Éditions » de la rubrique, « Corrections du … » par demande ; « IGNORE » n'est pas montré ; une catégorie divers, dans un
///     dossier à son nom sous les pièces jointes. Libellé et date : DemandeEdition.cs, IEDITION_VGED.
///
/// ÉCARTS VOULUS, nommés : un dépôt de comptes sans acte reste montré (RIG v2 ne liste que les dépôts de comptes qui ont un acte) ; une pièce
/// sans date prend celle de son dépôt, de sa formalité ou de son inscription, et l'annonce du BODACC sa date de publicité (RIG v2 laisse vide, et
/// l'historique de la page ne range que des pièces datées) ; les documents de deux mentions d'une même inscription ne se mélangent plus, et une
/// annexe de formalité d'endettement suit FMEGA_ID_FMEDT (RIG v2 la cherche par son propre identifiant, FormaliteEndettement.cs:79) ; une édition
/// en réclamation n'est montrée qu'une fois. Le réglage VGED_AVEC_EDITIONS n'est pas suivi : la page montre toujours les éditions.
/// Non lu, nommé : les pièces des signalements BE (DIVERGENCE) ; les éditions que RIG v2 range là le sont sous « Signalements BE ».
///
/// INDEX : les clés primaires exceptées, sont cherchées ou jointes rcs.Dossier.NumeroGestion (comme LectureDossier), rcs.Action.IdDossier
/// et, dans v2 : ACTE_DEPOSE.ACTDP_ID_DPTRC, ACTION_RCS_GED_ANNEXES.ACRGA_ID_ACTRC, PASSAGE_CFE_GED_ANNEXES.PSSDT_ID_PSSCF, DEMANDE.DMND_ID_ACTRC,
/// .DMND_ID_DSRCS et .DMND_ID_INSCR, DEMANDE_EDITION.DMNED_ID_DMND, LIGNE_EDITION.LGEDT_ID_DMND, INSCRIPTION_GED_ANNEXES.INSGA_ID_INSCR, DEPOT_RCS_GED_ANNEXES.DPTGA_ID_DPTRC,
/// FORMALITE_ENDETTEMENT_GED_ANNEXES.FMEGA_ID_FMEDT ; rcs.PartieSurete (IdIdentite, Qualite) et rcs.FormaliteSurete.IdSurete.
/// </summary>
public static class LecturePiecesDossier
{
    private const string RequeteDossier = "SELECT TOP (1) s.Id, s.IdIdentite FROM rcs.Dossier AS s WHERE s.Genre = 'Rcs' AND s.NumeroGestion = @numero ORDER BY s.Id DESC";

    private const string RequeteDepots = """
        SELECT p.Id AS DPTRC_ID_DPTRC, a.Id AS IdAction, p.NumeroDepot AS DPTRC_NUM_DEPOT, p.DateDepot AS DPTRC_DATE, UPPER(p.CategorieDepot) AS Categorie, p.IdExercice AS DPTRC_ID_EXRCC,
               p.GuidBordereauMandataire AS DPTRC_GUID_VIDIGED_BordereauMandataire, p.NombrePages AS DPTRC_VIDI_NB_PAGE, p.EstConfidentiel AS DPTRC_DIFFUSABILITE_CONFIDENTIELLE, p.EstResultatConfidentiel AS DPTRC_RESULTAT_CONFIDENTIEL,
               p.EstPresentationSimplifiee AS DPTRC_PRESENTATION_SIMPLIFIEE, p.NumeroDepotAnnule AS DPTRC_NUM_DEPOT_ANNULE, p.NumeroDepotRemplace AS DPTRC_NUM_DEPOT_REMPLACE, x.DateCloture AS EXRCC_DATE_CLOTURE, x.Duree AS EXRCC_DUREE_EXERCICE, x.DateLimiteAssemblee AS EXRCC_DATE_LIMITE_AGO
        FROM rcs.Action AS a
        JOIN rcs.Depot AS p ON p.Id = a.IdDepot
        LEFT JOIN rcs.Exercice AS x ON x.Id = p.IdExercice
        WHERE a.IdDossier = @id
        ORDER BY p.DateDepot DESC, p.NumeroDepot DESC, p.Id DESC, a.Id
        """;

    private const string RequeteActes = """
        SELECT ad.IdDepot AS ACTDP_ID_DPTRC, ad.Id AS ACTDP_ID_ACDPS, ad.DateActe AS ACTDP_DATE, ad.NombrePages AS ACTDP_NBR_PAGES, ad.GuidDocument AS ACTDP_GUID_VIDIGED, ad.GuidBordereauMandataire AS ACTDP_GUID_VIDIGED_BordereauMandataire,
               COALESCE(NULLIF(LTRIM(RTRIM(ad.Description)), ''), NULLIF(LTRIM(RTRIM(ap.LibelleDeveloppe)), ''), ap.Libelle, ad.TypeActe) AS Libelle,
               CASE WHEN ad.EstCommandable = 0 OR ad.EstSansDocument = 1 THEN 1 ELSE 0 END AS SansDocument
        FROM rcs.ActeDepose AS ad
        LEFT JOIN rcs.TypeActe AS ap ON ap.Code = ad.TypeActe
        WHERE ad.IdDepot IN (SELECT a.IdDepot FROM rcs.Action AS a WHERE a.IdDossier = @id)
        ORDER BY ad.Ordre, ad.Id
        """;

    private const string RequeteJointes = """
        SELECT x.ACRGA_ID_ACRGA, x.ACRGA_ID_ACTRC, x.ACRGA_LIBELLE_PIECE, ISNULL(x.ACRGA_DATE_PIECE, x.ACRGA_DATE_CREATION) AS DatePiece, x.ACRGA_VIDI_GUID, x.ACRGA_VIDI_NB_PAGE,
               UPPER(LTRIM(RTRIM(ISNULL(x.ACRGA_TYPE_PIECE, '')))) AS TypePiece
        FROM v2.ACTION_RCS_GED_ANNEXES AS x
        WHERE x.ACRGA_ID_ACTRC IN (SELECT a.Id FROM rcs.Action AS a WHERE a.IdDossier = @id)
        ORDER BY CONVERT(date, x.ACRGA_DATE_CREATION) DESC, x.ACRGA_ID_ACRGA DESC
        """;

    /// <summary>Les pièces jointes d'un dépôt (DEPOT_RCS_GED_ANNEXES, RIG v2 2026.6.6) : celles de son type, la plus récemment ajoutée d'abord
    /// (OPE_VGED._RechercherPJBilan :2241 et _RechercherPJActe :2250, _OrderPiecesJointesAffichage :2992 ; DocPJDepot.Libelle et .DateCreation).</summary>
    private const string RequeteJointesDepot = """
        SELECT x.DPTGA_ID_DPTGA, x.DPTGA_ID_DPTRC, x.DPTGA_LIBELLE_PIECE, ISNULL(x.DPTGA_DATE_PIECE, x.DPTGA_DATE_CREATION) AS DatePiece, x.DPTGA_VIDI_GUID, x.DPTGA_VIDI_NB_PAGE,
               UPPER(LTRIM(RTRIM(ISNULL(x.DPTGA_TYPE_PIECE, '')))) AS TypePiece
        FROM v2.DEPOT_RCS_GED_ANNEXES AS x
        WHERE x.DPTGA_ID_DPTRC IN (SELECT a.IdDepot FROM rcs.Action AS a WHERE a.IdDossier = @id)
        ORDER BY CONVERT(date, ISNULL(x.DPTGA_DATE_CREATION, x.DPTGA_DATE_PIECE)) DESC, x.DPTGA_ID_DPTGA DESC
        """;

    // Nom, Mere : la premiere demande au traitement de l'action, et le traitement de sa demande mere ; Liaison : la premiere demande qui en a un.
    private const string RequeteFormalites = """
        SELECT i.Id AS INSRC_ID_INSRC, a.Id AS IdAction, a.CodeProcessus, i.NumeroChrono AS INSRC_NUM_CHRONO, i.DateFormalite AS INSRC_DATE_FORMALITE, c.Id AS IdPassage, c.NumeroLiaison, c.AncienNumeroLiaison,
               c.DateCfe, c.GuidLiasse, c.PagesLiasse, c.GuidFeuillet1, c.PagesFeuillet1, c.GuidPieces,
               c.PagesPieces, t.R_TYPELIASSE_LIBELLE_ECRAN, b.BDCCR_ID_BDCRC, b.BDCCR_URL_ANNONCE, b.BDCCR_DATE_PUBLICITE, d.Nom, d.Mere,
               (SELECT TOP (1) l.NumeroLiaison FROM rcs.DemandeLiee AS l WHERE l.IdAction = a.Id AND l.NumeroLiaison IS NOT NULL ORDER BY l.Id) AS Liaison
        FROM rcs.Action AS a
        JOIN rcs.InscriptionRegistre AS i ON i.Id = a.IdInscriptionRegistre
        LEFT JOIN rcs.PassageCfe AS c ON c.Id = a.IdPassageCfe
        LEFT JOIN v2.TYPE_LIASSE_CFE AS t ON t.R_TYPELIASSE_VALEUR = c.TypeLiasse
        LEFT JOIN v2.BODACC AS b ON b.BDCCR_ID_BDCRC = a.IdAnnonceBodacc
        OUTER APPLY (SELECT TOP (1) m.Nom AS Nom, mere.CodeFonction AS Mere FROM rcs.DemandeLiee AS m LEFT JOIN rcs.Demande AS mere ON mere.Id = m.IdDemandeMere
                     WHERE m.IdAction = a.Id AND m.CodeFonction = a.CodeProcessus ORDER BY m.Id) AS d
        WHERE a.IdDossier = @id
        ORDER BY i.DateFormalite DESC, i.NumeroChrono, i.Id, a.Id
        """;

    private const string RequeteAnnexesCfe = """
        SELECT x.PSSDT_ID_PSSDT, x.PSSDT_ID_PSSCF, x.PSSDT_LIBELLE_PIECE, x.PSSDT_DATE_PIECE, x.PSSDT_VIDI_GUID, x.PSSDT_VIDI_NB_PAGE
        FROM v2.PASSAGE_CFE_GED_ANNEXES AS x
        WHERE x.PSSDT_ID_PSSCF IN (SELECT a.IdPassageCfe FROM rcs.Action AS a WHERE a.IdDossier = @id AND a.IdInscriptionRegistre IS NOT NULL)
        ORDER BY x.PSSDT_ID_PSSDT
        """;

    private static readonly string DebiteurDe = $"(SELECT b.IdSurete FROM rcs.PartieSurete AS b WHERE b.Qualite = N'Debiteur' AND {PersonnesRcs.MemePersonne("b.IdIdentite", "@entreprise")})";

    private static readonly string RequeteInscriptions = $"""
        SELECT i.Id, i.NumeroInscription, i.DateInscription FROM rcs.Surete AS i
        WHERE i.Id IN {DebiteurDe}
        ORDER BY i.DateInscription DESC, i.Id DESC
        """;

    // Les formalites d'endettement : celle de l'inscription (Rang 0), de ses mentions en marge (1), de sa radiation (2). Objet : ce qu'elle vise.
    private static readonly string FormalitesEndettement = $"""
        SELECT f.Id, CASE f.Nature WHEN N'Inscription' THEN 0 WHEN N'Mention' THEN 1 ELSE 2 END AS Rang, f.IdSurete, CASE WHEN f.Nature = N'Inscription' THEN f.IdSurete ELSE f.Id END AS Objet,
               ISNULL(f.DateEffet, i.DateInscription) AS DateObjet, f.GuidDocument, f.PagesDocument, f.GuidPieces, f.PagesPieces
        FROM rcs.FormaliteSurete AS f JOIN rcs.Surete AS i ON i.Id = f.IdSurete
        WHERE f.IdSurete IN {DebiteurDe} AND f.DateFormalite IS NOT NULL
        """;

    private static readonly string RequeteAnnexesInscriptions = $"""
        SELECT x.INSGA_ID_INSGA AS Id, x.INSGA_ID_INSCR AS Objet, 0 AS DeFormalite, NULLIF(x.INSGA_LIBELLE_PIECE, '') AS Libelle, CONVERT(date, ISNULL(x.INSGA_DATE_CREATION, x.INSGA_DATE_PIECE)) AS Ajout, -x.INSGA_ID_INSGA AS Ordre, x.INSGA_DATE_PIECE AS DatePiece, x.INSGA_VIDI_GUID AS Guid, x.INSGA_VIDI_NB_PAGE AS Pages
        FROM v2.INSCRIPTION_GED_ANNEXES AS x
        WHERE x.INSGA_ID_INSCR IN {DebiteurDe}
        UNION ALL
        SELECT y.FMEGA_ID_FMEGA, y.FMEGA_ID_FMEDT, 1, NULLIF(y.FMEGA_LIBELLE_PIECE, ''), CONVERT(date, NULL), y.FMEGA_ID_FMEGA, y.FMEGA_DATE_PIECE, y.FMEGA_VIDI_GUID, y.FMEGA_VIDI_NB_PAGE
        FROM v2.FORMALITE_ENDETTEMENT_GED_ANNEXES AS y
        WHERE y.FMEGA_ID_FMEDT IN (SELECT n.Id FROM ({FormalitesEndettement}) AS n)
        ORDER BY DeFormalite, Ajout DESC, Ordre
        """;

    // Un document « lot 1 » que la V3 fabrique a sa ligne d'edition ET sa demande d'edition (EditionsALaDemande.PoserAsync) : une seule piece, celle qui s'ouvre (vu a l'ecran le 24/12/2026, lot 24).
    // Les demandes du dossier hors inscriptions, celles de ses formalites, celles de ses inscriptions. EnBase : le fichier est la, sans le lire
    // (une edition sans numero de document n'est pas encore produite, ou s'affiche par ApercuEtatV2 : le serveur le dit a l'ouverture).
    private static readonly string RequeteEditions = $"""
        WITH demandes AS (
            SELECT d.Id FROM rcs.DemandeLiee AS d WHERE d.IdDossier = @id AND d.IdSurete IS NULL
            UNION SELECT d.Id FROM rcs.DemandeLiee AS d WHERE d.IdAction IN (SELECT a.Id FROM rcs.Action AS a WHERE a.IdDossier = @id AND a.IdInscriptionRegistre IS NOT NULL)
            UNION SELECT d.Id FROM rcs.DemandeLiee AS d WHERE d.IdSurete IN {DebiteurDe})
        SELECT e.*, d.Id, d.NumeroDemande, d.IdAction AS DMND_ID_ACTRC, d.IdSurete AS DMND_ID_INSCR, d.NumeroLiaison AS DMND_NUM_LIAISON, d.Etat AS DMND_ETAT_DEMANDE, ISNULL(e.DateEdition, d.CreeLe) AS DateVged,
               f.CategorieGed, ISNULL(c.CTGVG_GROUPE, f.CategorieGed) AS Groupe, c.CTGVG_NOM_DOSSIER, f.Libelle AS Traitement
        FROM (SELECT x.DMNED_ID_DMND AS IdDemande, x.DMNED_ID_DMNED AS IdEdition, 0 AS Ligne, 0 AS Vdas, CONCAT(x.DMNED_LIBELLE_SOURCE, ' ', x.DMNED_LIBELLE_DOCUMENT) AS Libelle,
                     x.DMNED_DATE_PRE_GENERATION AS DateEdition, x.DMNED_DESIGNATION_DESTINATAIRE AS Destinataire, g.GDRG_EXTENSION AS Extension, g.GDRG_NB_PAGE AS Pages,
                     CASE WHEN x.DMNED_NUM_DOCUMENT_EDITION IS NULL OR g.GDRG_FICHIER IS NOT NULL OR g.GDRG_FICHIER_PDF IS NOT NULL THEN 1 ELSE 0 END AS EnBase, g.GDRG_GUID_VIDIGED AS Guid
              FROM v2.DEMANDE_EDITION AS x
              LEFT JOIN v2.GED_RIG AS g ON g.GDRG_NUM_DOCUMENT = x.DMNED_NUM_DOCUMENT_EDITION
              WHERE x.DMNED_ID_DMND IN (SELECT Id FROM demandes)
              UNION ALL
              SELECT y.LGEDT_ID_DMND, y.LGEDT_ID_LGEDT, 1, ISNULL(CONVERT(int, m.R_CODEMODELE_VDAS), 0),
                     CASE WHEN y.LGEDT_CODE_MODELE_DOC = 'MOF_PC' THEN 'Modification d''office PC' ELSE ISNULL(m.R_CODEMODELE_LIBELLE_ECRAN, y.LGEDT_CODE_MODELE_DOC) END,
                     y.LGEDT_DATE_EDT, n.INFDS_NOM_DESTINATAIRE, NULL, NULL, 0, y.LGEDT_VIDIGED_DOCUMENT_GUID
              FROM v2.LIGNE_EDITION AS y
              LEFT JOIN v2.CODE_MODELE_DOC AS m ON m.R_CODEMODELE_VALEUR = y.LGEDT_CODE_MODELE_DOC
              LEFT JOIN v2.INFO_DESTINATAIRE AS n ON n.INFDS_ID_INFDS = y.LGEDT_ID_INFDS
              WHERE y.LGEDT_ID_DMND IN (SELECT Id FROM demandes)
                AND NOT (y.LGEDT_CODE_MODELE_DOC IN ('{string.Join("', '", ModelesLotUn.ALaDemande.Keys)}')
                         AND EXISTS (SELECT 1 FROM v2.DEMANDE_EDITION AS z WHERE z.DMNED_ID_DMND = y.LGEDT_ID_DMND AND z.DMNED_CODE_MAQUETTE = y.LGEDT_CODE_MODELE_DOC))) AS e
        JOIN rcs.DemandeLiee AS d ON d.Id = e.IdDemande
        LEFT JOIN soc.Fonction AS f ON f.Code = d.CodeFonction
        LEFT JOIN v2.CATEGORIE_VGED AS c ON c.CTGVG_NOM_CAT_VGED = f.CategorieGed
        ORDER BY DateVged DESC, e.Ligne, e.IdEdition DESC
        """;

    /// <summary>Une rubrique, un dépôt, une formalité… pendant qu'on la remplit.</summary>
    /// <param name="origine">Ce que ses pièces disent d'elles : leur dépôt, leur formalité.</param>
    private sealed class Chemise(string cle, string libelle, DateTime? date = null, string origine = "", bool confidentielle = false)
    {
        private readonly List<Func<ElementLu>> _contenu = [];
        private readonly Dictionary<string, Chemise> _sousDossiers = new(StringComparer.OrdinalIgnoreCase);

        public bool Vide => _contenu.Count == 0;

        public Chemise Ranger(Chemise c)
        {
            _contenu.Add(c.Lu);
            return c;
        }

        /// <summary>Une pièce, à sa date, sinon à celle de la chemise.</summary>
        public void Ranger(string cleDeLaPiece, string titre, DateTime? du, DocumentLu document, string? origineDeLaPiece = null)
        {
            // Folder.IsConfidentiel de RIG v2 (Nodes\SubfolderDepotRCS.cs:40), et les pièces que leur libellé dit non diffusables.
            var protegee = confidentielle || titre is NonDiffusable or JustificatifNonDiffusable || titre.EndsWith(MentionNonDiffusable, StringComparison.Ordinal);
            var piece = new ElementLu(cleDeLaPiece, titre, du ?? date, origineDeLaPiece ?? origine, document with { Confidentiel = protegee }, []);
            _contenu.Add(() => piece);
        }

        /// <summary>Le sous-dossier de ce titre, créé à la première pièce qu'il range.</summary>
        public Chemise Sous(string cleCourte, string titre, DateTime? du = null)
        {
            if (!_sousDossiers.TryGetValue(cleCourte, out var c)) _sousDossiers[cleCourte] = c = Ranger(new Chemise(cle + "-" + cleCourte, titre, du));
            return c;
        }

        public ElementLu Lu() => new(cle, libelle, date, "", null, [.. _contenu.Select(f => f())]);
    }

    private sealed record Formalite(Chemise Chemise, int IdAction, string[] Liaisons);

    /// <summary>Les rubriques du dossier RCS <paramref name="numero"/> (blancs retirés) et leurs pièces ; null si aucun dossier ne le porte.</summary>
    public static async Task<ElementLu[]?> LireAsync(SqlConnection baseGreffe, string numero, CancellationToken ct)
    {
        (int Id, int? Entreprise)? dossier = null;
        await using (var r = await LectureV2.LireAsync(baseGreffe, RequeteDossier, ct, new SqlParameter("@numero", SqlDbType.VarChar) { Value = CriteresConsultation.Numero(numero) }))
            if (await r.ReadAsync(ct)) dossier = (Entier(r, "Id"), CriteresConsultation.EntierDe(r, "IdIdentite"));
        if (dossier is not var (id, entreprise)) return null;

        async Task PourChaque(string sql, Action<SqlDataReader> ligne)
        {
            await using var r = await LectureV2.LireAsync(baseGreffe, sql, ct, new SqlParameter("@id", id), new SqlParameter("@entreprise", (object?)entreprise ?? DBNull.Value));
            while (await r.ReadAsync(ct)) ligne(r);
        }

        var jointes = new Chemise("jointes", "Pièces jointes", origine: "Pièce jointe");
        var actes = new Chemise("actes", "Dépôts d'actes");
        var comptes = new Chemise("comptes", "Dépôts des comptes annuels");
        var formalites = new Chemise("formalites", "Formalités");
        var inscriptions = new Chemise("inscriptions", "Inscriptions privilèges");
        // Celles que PROC_VDOSSIER a en plus, montrées quand une édition s'y range.
        var signalements = new Chemise("signalements", "Signalements BE");
        var surveillances = new Chemise("surveillances", "Surveillances");
        var requisitions = new Chemise("requisitions", "Réquisitions");

        // ---- Les dépôts, leurs actes, les pièces jointes des actions.
        var depots = new Dictionary<int, Chemise>();
        var depotDeLAction = new Dictionary<int, Chemise>();
        var comptesDeposes = new HashSet<Chemise>();
        var bordereaux = new List<(Chemise Depot, int Id, int? Pages, Guid Guid)>();
        await PourChaque(RequeteDepots, r =>
        {
            var idDepot = Entier(r, "DPTRC_ID_DPTRC");
            if (!depots.TryGetValue(idDepot, out var depot))
            {
                var bilan = T(r, "Categorie") is "B" or "K" or "G" or "J" or "P" || CriteresConsultation.EntierDe(r, "DPTRC_ID_EXRCC") > 0;
                var du = FormeLigne.DateDe(r, "DPTRC_DATE");
                var origine = FormeLigne.Joindre($"Dépôt n°{T(r, "DPTRC_NUM_DEPOT")} du {FormeLigne.Date(du)}", MentionsDuDepot(r));
                depots[idDepot] = depot = (bilan ? comptes : actes).Ranger(new Chemise($"depot-{idDepot}", TitreDuDepot(r, bilan), du, origine,
                    CriteresConsultation.Vrai(r, "DPTRC_DIFFUSABILITE_CONFIDENTIELLE")));
                if (bilan) comptesDeposes.Add(depot);
                if (r["DPTRC_GUID_VIDIGED_BordereauMandataire"] is Guid gb) bordereaux.Add((depot, idDepot, CriteresConsultation.EntierDe(r, "DPTRC_VIDI_NB_PAGE"), gb));
            }
            depotDeLAction.TryAdd(Entier(r, "IdAction"), depot);
        });
        await PourChaque(RequeteActes, r =>
        {
            var depot = depots[Entier(r, "ACTDP_ID_DPTRC")];
            var (cle, du) = ($"acte-{Entier(r, "ACTDP_ID_ACDPS")}", FormeLigne.DateDe(r, "ACTDP_DATE"));
            depot.Ranger(cle, T(r, "Libelle"), du, Numerise(r, "ACTDP_GUID_VIDIGED", "ACTDP_NBR_PAGES", Entier(r, "SansDocument") == 1));
            if (r["ACTDP_GUID_VIDIGED_BordereauMandataire"] is Guid ga) depot.Ranger(cle + "-bordereau", NonDiffusable, du, new DocumentLu(EtatDocument.VidiGed, "pdf", Numerisee: ga));
        });
        foreach (var (depot, idDepot, pages, gb) in bordereaux) depot.Ranger($"depot-{idDepot}-bordereau", NonDiffusable, null, new DocumentLu(EtatDocument.VidiGed, "pdf", pages, Numerisee: gb));
        await PourChaque(RequeteJointes, r =>
        {
            var rangement = T(r, "TypePiece").Length > 0 ? depotDeLAction.GetValueOrDefault(Entier(r, "ACRGA_ID_ACTRC"), jointes) : jointes;
            rangement.Ranger($"jointe-{Entier(r, "ACRGA_ID_ACRGA")}", T(r, "ACRGA_LIBELLE_PIECE") is { Length: > 0 } l ? l : "Pièce sans nom", FormeLigne.DateDe(r, "DatePiece"),
                             Numerise(r, "ACRGA_VIDI_GUID", "ACRGA_VIDI_NB_PAGE"));
        });

        await PourChaque(RequeteJointesDepot, r =>
        {
            // Une chemise de comptes montre les pièces « BILAN », une chemise d'actes les pièces « ACTE » : l'autre type ne se voit pas (IsTypePiece).
            if (!depots.TryGetValue(Entier(r, "DPTGA_ID_DPTRC"), out var depot) || T(r, "TypePiece") != (comptesDeposes.Contains(depot) ? "BILAN" : "ACTE")) return;
            depot.Ranger($"jointe-depot-{Entier(r, "DPTGA_ID_DPTGA")}", T(r, "DPTGA_LIBELLE_PIECE") is { Length: > 0 } l ? l : "Pièce sans nom", FormeLigne.DateDe(r, "DatePiece"),
                         Numerise(r, "DPTGA_VIDI_GUID", "DPTGA_VIDI_NB_PAGE"));
        });

        // ---- Les formalités et les pièces de leur passage CFE.
        var lesFormalites = new Dictionary<int, Formalite>();
        var parPassage = new Dictionary<int, Chemise>();
        var annonces = new List<(Chemise Formalite, int Id, DateTime? Du, string Adresse)>();
        await PourChaque(RequeteFormalites, r =>
        {
            var idFormalite = Entier(r, "INSRC_ID_INSRC");
            if (lesFormalites.ContainsKey(idFormalite)) return;
            var (chrono, du, passage) = (T(r, "INSRC_NUM_CHRONO"), FormeLigne.DateDe(r, "INSRC_DATE_FORMALITE"), CriteresConsultation.EntierDe(r, "IdPassage"));
            // SubfolderFormalite._GetNumLiaison : celui du passage CFE, sinon celui d'une demande de l'action.
            var liaison = T(r, passage is null ? "Liaison" : "NumeroLiaison");
            var f = formalites.Ranger(new Chemise($"formalite-{idFormalite}", $"Formalité n°{chrono}" + (liaison.Length > 0 ? $" (n° liaison : {liaison})" : ""), du,
                                                  $"Formalité n°{chrono} du {FormeLigne.Date(du)}"));
            lesFormalites[idFormalite] = new Formalite(f, Entier(r, "IdAction"), [.. new[] { T(r, "NumeroLiaison"), T(r, "AncienNumeroLiaison") }.Where(l => l.Length > 0)]);
            if (passage is { } p)
            {
                var dateCfe = FormeLigne.DateDe(r, "DateCfe");
                if (LiasseMontree(T(r, "CodeProcessus"), T(r, "Nom"), T(r, "Mere")))
                    f.Ranger($"liasse-{p}", T(r, "R_TYPELIASSE_LIBELLE_ECRAN") is { Length: > 0 } type ? type : "Type de liasse inconnu", dateCfe,
                             Numerise(r, "GuidLiasse", "PagesLiasse"));
                if (r["GuidFeuillet1"] is Guid) f.Ranger($"liasse-{p}-feuillet1", "Feuillet n°1 de la liasse", dateCfe, Numerise(r, "GuidFeuillet1", "PagesFeuillet1"));
                if (r["GuidPieces"] is Guid) f.Ranger($"liasse-{p}-justificatif", JustificatifNonDiffusable, dateCfe, Numerise(r, "GuidPieces", "PagesPieces"));
                parPassage.TryAdd(p, f);
            }
            if (T(r, "BDCCR_URL_ANNONCE") is { Length: > 0 } adresse) annonces.Add((f, Entier(r, "BDCCR_ID_BDCRC"), FormeLigne.DateDe(r, "BDCCR_DATE_PUBLICITE"), adresse));
        });
        await PourChaque(RequeteAnnexesCfe, r =>
        {
            if (parPassage.TryGetValue(Entier(r, "PSSDT_ID_PSSCF"), out var f))
                f.Ranger($"annexe-{Entier(r, "PSSDT_ID_PSSDT")}", T(r, "PSSDT_LIBELLE_PIECE") + " (GED ANNEXE)", FormeLigne.DateDe(r, "PSSDT_DATE_PIECE"), Numerise(r, "PSSDT_VIDI_GUID", "PSSDT_VIDI_NB_PAGE"));
        });
        foreach (var (f, idAnnonce, du, adresse) in annonces) f.Ranger($"bodacc-{idAnnonce}", "Visualiser le bodacc", du, new DocumentLu(EtatDocument.Web, Adresse: adresse));

        // ---- Les inscriptions de son entreprise, leurs mentions en marge et leur radiation.
        var lesInscriptions = new Dictionary<int, Chemise>();
        await PourChaque(RequeteInscriptions, r =>
        {
            var (n, du) = (T(r, "NumeroInscription"), FormeLigne.DateDe(r, "DateInscription"));
            lesInscriptions[Entier(r, "Id")] = inscriptions.Ranger(new Chemise($"inscription-{Entier(r, "Id")}", $"Inscription n°{n}", du, $"Inscription n°{n} du {FormeLigne.Date(du)}"));
        });
        var annexes = new List<(int Objet, bool DeFormalite, int Id, string Libelle, DateTime? Du, DocumentLu Document)>();
        await PourChaque(RequeteAnnexesInscriptions, r
            => annexes.Add((Entier(r, "Objet"), Entier(r, "DeFormalite") == 1, Entier(r, "Id"), T(r, "Libelle"), FormeLigne.DateDe(r, "DatePiece"), Numerise(r, "Guid", "Pages"))));
        var visees = new HashSet<(int, int)>();
        await PourChaque(FormalitesEndettement + "\nORDER BY Rang, Objet, Id", r =>
        {
            var (f, rang, objet, du) = (Entier(r, "Id"), Entier(r, "Rang"), Entier(r, "Objet"), FormeLigne.DateDe(r, "DateObjet"));
            if (!visees.Add((rang, objet)) || !lesInscriptions.TryGetValue(Entier(r, "IdSurete"), out var chemise)) return;
            if (rang > 0)
            {
                var titre = (rang == 1 ? "Mention en marge du " : "Radiation du ") + FormeLigne.Date(du);
                chemise = chemise.Ranger(new Chemise((rang == 1 ? "mention-" : "radiation-") + objet, titre, du, titre));
            }
            chemise.Ranger($"endettement-{f}", "Formalité endettement", null, Numerise(r, "GuidDocument", "PagesDocument"));
            if (r["GuidPieces"] is Guid) chemise.Ranger($"endettement-{f}-justificatif", JustificatifNonDiffusable, null, Numerise(r, "GuidPieces", "PagesPieces"));
            foreach (var x in annexes.Where(x => x.DeFormalite ? x.Objet == f : rang == 0 && x.Objet == objet))
                chemise.Ranger((x.DeFormalite ? "annexe-endettement-" : "annexe-inscription-") + x.Id, x.Libelle.Length > 0 ? x.Libelle : x.DeFormalite ? "Annexe formalité endettement" : "Annexe inscription", x.Du, x.Document);
        });

        // ---- Les éditions, dans la rubrique de leur catégorie, au plus près de ce qui les a produites.
        await PourChaque(RequeteEditions, r =>
        {
            var (categorie, action, du) = (T(r, "CategorieGed"), CriteresConsultation.EntierDe(r, "DMND_ID_ACTRC") ?? 0, FormeLigne.DateDe(r, "DateVged"));
            Chemise Pres(Chemise? proche, Chemise rubrique) => proche is not null ? proche.Sous("editions", "Éditions")
                : T(r, "DMND_ETAT_DEMANDE") switch { "N" => rubrique.Sous("reclamations", "Réclamations"), "O" => rubrique.Sous("refus", "Refus"), _ => rubrique.Sous("editions", "Éditions") };
            Chemise rangement;
            switch (T(r, "Groupe"))
            {
                case "IGNORE": return;
                case "DEPOT_ACTES": rangement = Pres(depotDeLAction.GetValueOrDefault(action), actes); break;
                case "DEPOT_COMPTES_ANNUELS": rangement = Pres(depotDeLAction.GetValueOrDefault(action), comptes); break;
                case "FORMALITE":
                    var liaison = T(r, "DMND_NUM_LIAISON");
                    var f = (lesFormalites.Values.FirstOrDefault(x => x.IdAction == action) ?? lesFormalites.Values.FirstOrDefault(x => x.Liaisons.Contains(liaison)))?.Chemise;
                    rangement = f is not null && Entier(r, "Vdas") == 1 ? f
                        : f is null && categorie == "CORRECTIONS" ? formalites.Sous($"corrections-{Entier(r, "Id")}", $"Corrections du {FormeLigne.Date(du)}", du)
                        : Pres(f, formalites);
                    break;
                case "INSCRIPTION": rangement = Pres(lesInscriptions.GetValueOrDefault(CriteresConsultation.EntierDe(r, "DMND_ID_INSCR") ?? 0), inscriptions); break;
                case "SIGNALEMENTS_BE": rangement = signalements; break;
                case "SURVEILLANCE": rangement = surveillances.Sous(T(r, "Traitement"), T(r, "Traitement")); break;
                case "REQUISITION": rangement = requisitions; break;
                case "": rangement = Pres(null, jointes); break;
                default: rangement = jointes.Sous(categorie, T(r, "CTGVG_NOM_DOSSIER") is { Length: > 0 } nom ? nom : "Autres éditions"); break;
            }
            var destinataire = T(r, "Destinataire");
            rangement.Ranger((Entier(r, "Ligne") == 1 ? "ligne-" : "edition-") + Entier(r, "IdEdition"), T(r, "Libelle"), du, DocumentDeLEdition(r),
                             $"Édition{(destinataire.Length > 0 ? " pour " + destinataire : "")}, demande {T(r, "NumeroDemande")}");
        });

        // Une piece numerisee par RIG v2 s'ouvre si la GED de la base V3 en a le fichier (lot 1 du plan-e7d4ca9f, PiecesNumerisees).
        return await PiecesNumerisees.ResoudreAsync(baseGreffe,
            [.. new[] { jointes, actes, comptes, formalites, inscriptions }.Concat(new[] { signalements, surveillances, requisitions }.Where(c => !c.Vide)).Select(c => c.Lu())], ct);
    }

    /// <summary>DocBordereauMandataire.Libelle : « ce n'est pas forcément un bordereau mandataire ».</summary>
    private const string NonDiffusable = "Pièce non diffusable";

    /// <summary>DocPJDepot.MENTION_NON_DIFFUSABLE : ce que RIG v2 ajoute au nom d'une pièce jointe, seule trace de son choix.</summary>
    private const string MentionNonDiffusable = " (Pièce non diffusable)";

    private const string JustificatifNonDiffusable = "Pièce justificative non diffusable";

    /// <summary>La liasse diffusable d'une formalité : pas pour une modification ou une radiation d'office (FDDA 15259).</summary>
    private static bool LiasseMontree(string traitement, string nomDeLaDemande, string traitementDeLaMere)
        => traitement is not ("EDI_MOF" or "EDI_ROF") && !nomDeLaDemande.StartsWith("ROFSURV", StringComparison.Ordinal)
           && !nomDeLaDemande.StartsWith("MOFSURV", StringComparison.Ordinal) && !traitementDeLaMere.StartsWith("MOFSURV", StringComparison.Ordinal);

    /// <summary>SubfolderActes et SubfolderBilans : « Actes du dépôt n°… », « Bilans du dépôt n°… (date clôture : … sur 12 mois) », « Ordonnance n°… ».</summary>
    private static string TitreDuDepot(SqlDataReader r, bool bilan)
    {
        var numero = T(r, "DPTRC_NUM_DEPOT");
        if (!bilan) return $"Actes du dépôt n°{numero}";
        if (T(r, "Categorie") == "P") return $"Ordonnance n°{numero}" + (FormeLigne.DateDe(r, "EXRCC_DATE_LIMITE_AGO") is { } ago ? $" (date limite AGO : {FormeLigne.Date(ago)})" : "");
        var duree = T(r, "EXRCC_DUREE_EXERCICE");
        return $"Bilans du dépôt n°{numero}" + (FormeLigne.DateDe(r, "EXRCC_DATE_CLOTURE") is { } cloture
            ? $" (date clôture : {FormeLigne.Date(cloture)}{(duree.Length > 0 ? $" sur {duree} mois" : "")})" : "");
    }

    /// <summary>SubfolderDepotRCS.Informations : ce qu'un agent doit savoir du dépôt avant de le communiquer.</summary>
    private static string MentionsDuDepot(SqlDataReader r) => string.Join(", ", new[]
    {
        CriteresConsultation.Vrai(r, "DPTRC_DIFFUSABILITE_CONFIDENTIELLE") ? "document non diffusable" : "",
        CriteresConsultation.Vrai(r, "DPTRC_RESULTAT_CONFIDENTIEL") ? "compte de résultat confidentiel" : "",
        CriteresConsultation.Vrai(r, "DPTRC_PRESENTATION_SIMPLIFIEE") ? "présentation simplifiée" : "",
        T(r, "DPTRC_NUM_DEPOT_ANNULE") is { Length: > 0 } annule ? $"annule le {annule}" : "",
        T(r, "DPTRC_NUM_DEPOT_REMPLACE") is { Length: > 0 } remplace ? $"remplacé par le {remplace}" : "",
    }.Where(m => m.Length > 0));

    /// <summary>Le document d'une pièce que RIG v2 range dans VidiGED : il y est, ou pas encore, ou jamais.</summary>
    private static DocumentLu Numerise(SqlDataReader r, string guid, string pages, bool sansDocument = false)
    {
        var numerisee = r[guid] as Guid?;
        var etat = numerisee is not null ? EtatDocument.VidiGed : sansDocument ? EtatDocument.NonNumerisable : EtatDocument.NonNumerise;
        return new DocumentLu(etat, etat == EtatDocument.VidiGed ? "pdf" : "", CriteresConsultation.EntierDe(r, pages), Numerisee: numerisee);
    }

    private static DocumentLu DocumentDeLEdition(SqlDataReader r)
    {
        return DocumentDeLEdition(Entier(r, "EnBase") == 1, r["Guid"] as Guid?, T(r, "Extension"), CriteresConsultation.EntierDe(r, "Pages"), Entier(r, "IdEdition"));
    }

    /// <summary>Où est le document d'une édition : la même règle pour un dossier RCS et pour une affaire judiciaire (LectureDossierJudiciaire).</summary>
    internal static DocumentLu DocumentDeLEdition(bool enBase, Guid? numerisee, string extension, int? pages, int idEdition)
    {
        // Une edition dont la GED pointe une piece numerisee : sa route la lit dans la GED de la base V3 (EditionsV2.DocumentAsync).
        var etat = enBase ? EtatDocument.Base : numerisee is not null ? EtatDocument.VidiGed : EtatDocument.Absent;
        return new DocumentLu(etat, extension.ToLowerInvariant(), pages, etat == EtatDocument.Absent ? null : idEdition, Numerisee: etat == EtatDocument.VidiGed ? numerisee : null);
    }

    private static string T(SqlDataReader r, string colonne) => FormeLigne.Texte(r, colonne).Trim();

    private static int Entier(SqlDataReader r, string colonne) => Convert.ToInt32(r[colonne], CultureInfo.InvariantCulture);
}
