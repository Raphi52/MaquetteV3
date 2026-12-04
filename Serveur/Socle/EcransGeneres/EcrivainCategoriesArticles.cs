using Microsoft.Data.SqlClient;
using RigV3.Contrats.EcransGeneres;
using static RigV3.Serveur.Socle.EcransGeneres.LecteurCategoriesArticles;

namespace RigV3.Serveur.Socle.EcransGeneres;

/// <summary>
/// « Catégories d'articles » (PROC_ARTCAT) : AJOUTER, MODIFIER (renommer) et SUPPRIMER une categorie d'articles. Mode d'emploi : EcrivainEcran.cs ;
/// les lignes : LecteurCategoriesArticles.cs. Lot 15 du plan-0b5d53ce (04/12/2026, conv-2364), Expresso 1/6.
///
/// SOURCE (ancien RIG) : Source\VB6\Exe\Rig\RIG_Factu_Expresso\frmArticleCatGestion.frm, cmdAction_Click (:196-279) ; l'ecriture :
/// Bin Client Serveur Local\RIG_CliSerL_FactMet\ARTICLE_CATEGORIE.cls (Insertion :77-125 « INSERT INTO ARTICLE_CATEGORIE (ARTCA_LIBELLE) »,
/// MiseAJour :158-162 « Update ARTICLE_CATEGORIE SET ARTCA_LIBELLE = … WHERE ARTCA_ID_ARTCA = … », Suppression :200 « DELETE ARTICLE_CATEGORIE
/// WHERE ARTCA_ID_ARTCA = … »). Controles, au mot pres, EN ROUGE :
///   un libelle vide : « Vous devez saisir le nom d'une catégorie. » (:214-217) ;
///   un libelle deja porte, sans casse ni blancs de bord (VerifieUnicite, :565-619) : « Une catégorie ayant le même libellé existe déjà dans la
///   base de données. » -- la V2 compare aussi a la categorie modifiee elle-meme ; la V3 l'exclut (renommer « Rcs » en « RCS » n'est pas un
///   doublon) ;
///   50 caracteres au plus (ARTCA_LIBELLE varchar(50) de RIG_DEV) ;
///   supprimer une categorie qu'un article porte, par ARTCL_ID_ARTCA ou par sa ventilation (EtatSupprimable, ARTICLE_CATEGORIE.cls:253-275) :
///   « Impossible de supprimer cette catégorie car elle est associé à un ou plusieurs articles. » (:752-756), la ligne en rouge.
/// LE LIBELLE ECRIT : la premiere lettre en majuscule, le reste en minuscules (« UCase(Left(txtNomCategorie, 1)) & LCase(Mid$(txtNomCategorie,
///   2)) », :211-212), sans blancs de bord. La V2 n'ecrit aucune demande pour cet outil.
/// TRACE : famille « reglage », « a cree », « a modifie » ou « a supprime ».
/// </summary>
internal sealed class EcrivainCategoriesArticles : IEcrivainEcran
{
    public string Procedure => "PROC_ARTCAT";
    public string Ecran => "Catégories d'articles";
    public IReadOnlyCollection<TypeGeste> Gestes { get; } = [TypeGeste.Ajouter, TypeGeste.Modifier, TypeGeste.Supprimer];

    internal const string LibelleVide = "Vous devez saisir le nom d'une catégorie.";
    internal const string Doublon = "Une catégorie ayant le même libellé existe déjà dans la base de données.";
    internal const string Associee = "Impossible de supprimer cette catégorie car elle est associé à un ou plusieurs articles.";

    public async Task<IssueGeste> JouerAsync(GesteEnCours geste, CancellationToken ct)
    {
        if (!await LecteurArticles.TableAsync(geste.Base, geste.Transaction, "v2.ARTICLE_CATEGORIE", ct))
            return IssueGeste.Refuser("La base du greffe n'a pas de catégories d'articles (ARTICLE_CATEGORIE).");
        if (geste.Demande.Type == TypeGeste.Ajouter) return await AjouterAsync(geste, ct);
        var id = geste.Demande.Ids.FirstOrDefault() ?? "";
        if (CriteresConsultation.Entier(id) is not { } n || await LibelleAsync(geste, n, ct) is not { } actuel)
            return IssueGeste.Refuser($"Catégorie introuvable dans la base du greffe ({id}).");
        return geste.Demande.Type == TypeGeste.Supprimer ? await SupprimerAsync(geste, n, id, actuel, ct) : await ModifierAsync(geste, n, id, actuel, ct);
    }

    private static async Task<IssueGeste> AjouterAsync(GesteEnCours geste, CancellationToken ct)
    {
        var (libelle, refus) = await LibelleSaisiAsync(geste, null, ct);
        if (refus is not null) return IssueGeste.Refuser(refus);
        var nouveau = await geste.InsererAsync("v2.ARTICLE_CATEGORIE", "ARTCA_ID_ARTCA", new Dictionary<string, object?> { ["ARTCA_LIBELLE"] = libelle }, ct);
        var id = nouveau.ToString(System.Globalization.CultureInfo.InvariantCulture);
        return IssueGeste.Ecrit($"Catégorie « {libelle} » créée.", [id],
            new TraceGeste("reglage", $"la catégorie d'articles {libelle}", id, "a cree", null, new { Libelle = libelle }));
    }

    private static async Task<IssueGeste> ModifierAsync(GesteEnCours geste, int n, string id, string actuel, CancellationToken ct)
    {
        if (!geste.Demande.Valeurs.ContainsKey(ColLibelle)) return IssueGeste.Refuser("Rien à enregistrer : seul le libellé d'une catégorie se modifie.");
        var (libelle, refus) = await LibelleSaisiAsync(geste, n, ct);
        if (refus is not null) return IssueGeste.Refuser(refus);
        if (libelle == actuel) return IssueGeste.Refuser($"Rien à enregistrer : la catégorie s'appelle déjà « {actuel} ».");
        await geste.EcrireAsync("UPDATE v2.ARTICLE_CATEGORIE SET ARTCA_LIBELLE = @l WHERE ARTCA_ID_ARTCA = @id", ct,
            new SqlParameter("@l", libelle), new SqlParameter("@id", n));
        return IssueGeste.Ecrit($"Catégorie « {actuel} » renommée « {libelle} ».", [id],
            new TraceGeste("reglage", $"la catégorie d'articles {libelle}", id, "a modifie", new { Libelle = actuel }, new { Libelle = libelle }));
    }

    private static async Task<IssueGeste> SupprimerAsync(GesteEnCours geste, int n, string id, string actuel, CancellationToken ct)
    {
        var ventilation = await LecteurArticles.TableAsync(geste.Base, geste.Transaction, "v2.ARTICLE_VENTIL_CATEGORIE", ct);
        int portee;
        await using (var r = await geste.LireAsync($"""
            SELECT (SELECT COUNT(*) FROM v2.ARTICLE WHERE ARTCL_ID_ARTCA = @id)
                 + {(ventilation ? "(SELECT COUNT(*) FROM v2.ARTICLE_VENTIL_CATEGORIE WHERE X_ARTVC_ID_ARTCA = @id)" : "0")}
            """, ct, new SqlParameter("@id", n)))
        {
            await r.ReadAsync(ct);
            portee = r.GetInt32(0);
        }
        if (portee > 0) return IssueGeste.Refuser(IssueGeste.Ligne(id, Associee));
        await geste.EcrireAsync("DELETE FROM v2.ARTICLE_CATEGORIE WHERE ARTCA_ID_ARTCA = @id", ct, new SqlParameter("@id", n));
        return IssueGeste.Ecrit($"Catégorie « {actuel} » supprimée.", [id],
            new TraceGeste("reglage", $"la catégorie d'articles {actuel}", id, "a supprime", new { Libelle = actuel }, null));
    }

    /// <summary>Le libelle saisi, controle (vide, 50 caracteres, doublon hors <paramref name="sauf"/>) et mis en forme comme la V2.</summary>
    private static async Task<(string Libelle, ChampEnErreur? Refus)> LibelleSaisiAsync(GesteEnCours geste, int? sauf, CancellationToken ct)
    {
        var saisi = (geste.Demande.Valeurs.TryGetValue(ColLibelle, out var v) ? v : "").Trim();
        if (saisi.Length == 0) return ("", new ChampEnErreur(ColLibelle, LibelleVide));
        if (saisi.Length > 50) return ("", new ChampEnErreur(ColLibelle, $"« {ColLibelle} » : 50 caractères au plus (ARTCA_LIBELLE), la saisie en a {saisi.Length}."));
        await using (var r = await geste.LireAsync("""
            SELECT COUNT(*) FROM v2.ARTICLE_CATEGORIE WHERE UPPER(LTRIM(RTRIM(ARTCA_LIBELLE))) = UPPER(@l) AND (@sauf IS NULL OR ARTCA_ID_ARTCA <> @sauf)
            """, ct, new SqlParameter("@l", saisi), new SqlParameter("@sauf", (object?)sauf ?? DBNull.Value)))
        {
            await r.ReadAsync(ct);
            if (r.GetInt32(0) > 0) return ("", new ChampEnErreur(ColLibelle, Doublon));
        }
        return (char.ToUpperInvariant(saisi[0]) + saisi[1..].ToLowerInvariant(), null);
    }

    private static async Task<string?> LibelleAsync(GesteEnCours geste, int id, CancellationToken ct)
    {
        await using var r = await geste.LireAsync("SELECT ISNULL(ARTCA_LIBELLE, '') FROM v2.ARTICLE_CATEGORIE WHERE ARTCA_ID_ARTCA = @id", ct, new SqlParameter("@id", id));
        return await r.ReadAsync(ct) ? r.GetString(0).Trim() : null;
    }
}
