using Microsoft.Data.SqlClient;
using RigV3.Contrats.EcransMain;
using RigV3.Serveur.Socle.EcransGeneres;
using RigV3.Serveur.Socle.Greffes;

namespace RigV3.Serveur.Socle.EcransMain;

/// <summary>
/// « Documents dématérialisés » (PROC_DOC_DEMAT, web/src/ecrans/EcranDocDemat.tsx) : les pièces dématérialisées des demandes du
/// greffe, lues dans la base V3 (edi.PieceDepot, edi.TypePieceDepot, edi.DepotDemat, rcs.Demande).
/// LECTURE SEULE (LectureV2). Plan « RIG v3 100 % fonctionnel », lot 11, 27/11/2026, sur la marche du lot 17.
///
/// SOURCE (ancien RIG) : proc_doc_demat.md (le Détail OPE fait foi : « les tables VIDIGED_* n'apparaissent nulle part dans le
/// code de ce plugin », le modèle est RIG.METIER.DEMAT) :
///   - une pièce (DEMAT_CREFO_PJ) est rattachée à UN dépôt : une liasse du guichet, un dépôt d'actes ou, depuis la version 2026.6.6, une formalité
///     d'inscription reçue d'Infogreffe (ViewModelDocuments.Notify.cs:139-172 ; IdDematRsm, ViewModelDocuments.cs) ; le dépôt porte la demande ;
///   - son type est TYPE_PJ_CREFO (catégorie, ordre ; TypeActe et Libelle, les colonnes
///     AbrPieceLibelle et DisplayLibelle de l'arbre) ; sa date est DatePiece ;
///   - une pièce supprimée garde sa ligne (EstSupprimee, SupprimeeLe : « Restaurer » la remet, :112-137) : elle est
///     lue, marquée « Supprimée » ;
///   - l'ordre dans une démat : Ordre, que la validation réaffecte après le tri de RIG v2 (:104-110), puis l'identifiant ;
///     les dépôts, du plus récemment reçu (RecuLe) au plus ancien.
/// ÉCART NOMMÉ : RIG v2 ouvre les pièces d'UNE demande, reçue en paramètre (IdendifiantDemande, OPE_DOC_DEMAT.cs:67-75) ; l'écran
/// V3, ouvert depuis le menu, montre les pièces des démats les plus récentes (au plus le plafond), groupées par dossier.
/// </summary>
public static class LectureDocDemat
{
    /// <summary>Au plus autant de pièces (le plafond des écrans faits main).</summary>
    public const int Plafond = 500;

    private const string Requete = """
        SELECT TOP (@plafond) p.Id, x.Nature, x.NumeroDossier, p.NomFichier, p.DatePiece, p.EstSupprimee, p.EtatPortail, p.TypePiece, t.TypeActe, t.Libelle,
               d.NumeroIndicatif AS DMND_NUM_INDICATIF, d.NumeroDemande AS DMND_NUM_DEMANDE, d.Nom AS DMND_NOM, COUNT(*) OVER () AS Total
        FROM edi.PieceDepot AS p
        INNER JOIN edi.DepotDemat AS x ON x.Id = p.IdDepotDemat AND x.Nature IN (N'Liasse', N'Actes', N'Surete')
        LEFT JOIN edi.TypePieceDepot AS t ON t.Code = p.TypePiece
        LEFT JOIN rcs.Demande AS d ON d.Id = x.IdDemande
        ORDER BY x.RecuLe DESC, CASE x.Nature WHEN N'Liasse' THEN 0 WHEN N'Actes' THEN 1 ELSE 2 END, x.NumeroDossier DESC, p.Ordre, p.Id
        """;

    /// <summary>Les pièces dématérialisées, au plus <paramref name="plafond"/>.</summary>
    public static async Task<PiecesDematLues> LireAsync(SqlConnection baseGreffe, CancellationToken ct, int plafond = Plafond)
    {
        var lignes = new List<PieceDematLue>();
        var total = 0;
        await using var r = await LectureV2.LireAsync(baseGreffe, Requete, ct, new SqlParameter("@plafond", plafond));
        while (await r.ReadAsync(ct))
        {
            total = Convert.ToInt32(r["Total"], System.Globalization.CultureInfo.InvariantCulture);
            var indicatif = FormeLigne.Texte(r, "DMND_NUM_INDICATIF").Trim();
            var demande = FormeLigne.Texte(r, "DMND_NUM_DEMANDE").Trim();
            var demat = $"{(FormeLigne.Texte(r, "Nature") switch { "Liasse" => "Liasse CFE", "Actes" => "DAS", _ => "Inscription" })} {r["NumeroDossier"]}";
            var abrege = FormeLigne.Texte(r, "TypeActe").Trim();
            var libelle = FormeLigne.Texte(r, "Libelle").Trim();
            var type = FormeLigne.Texte(r, "TypePiece").Trim();
            lignes.Add(new PieceDematLue(
                Convert.ToInt32(r["Id"], System.Globalization.CultureInfo.InvariantCulture),
                // Le dossier de la demande (le numéro indicatif, comme « Dossiers verrouillés »), sinon le numéro de demande,
                // sinon la démat elle-même : une pièce n'est jamais rangée sous un dossier vide.
                indicatif.Length > 0 ? indicatif : demande.Length > 0 ? demande : demat,
                FormeLigne.Texte(r, "DMND_NOM").Trim(),
                demat,
                abrege.Length > 0 ? abrege : type,
                libelle.Length > 0 ? libelle : type,
                FormeLigne.DateDe(r, "DatePiece"),
                FormeLigne.Texte(r, "NomFichier").Trim(),
                r["EstSupprimee"] is true,
                FormeLigne.Texte(r, "EtatPortail").Trim()));
        }
        return new PiecesDematLues([.. lignes], total);
    }
}
