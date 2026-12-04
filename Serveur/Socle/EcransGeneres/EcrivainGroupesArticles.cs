using System.Globalization;
using Microsoft.Data.SqlClient;
using RigV3.Contrats.EcransGeneres;
using RigV3.Serveur.Socle.EcransMain;
using static RigV3.Serveur.Socle.EcransGeneres.LecteurGroupesArticles;

namespace RigV3.Serveur.Socle.EcransGeneres;

/// <summary>
/// « Groupes d'articles » (PROC_ARTGROUPE) : AJOUTER, MODIFIER et SUPPRIMER un groupe d'articles. Mode d'emploi : EcrivainEcran.cs ; les
/// lignes : LecteurGroupesArticles.cs. Lot 15 du plan-0b5d53ce (04/12/2026, conv-2364), Expresso 1/6.
///
/// SOURCE (ancien RIG) : Source\VB6\Exe\Rig\RIG_Factu_Expresso\frmGrArticle.frm (frmArticleGroupeGestion), cmdAction_Click (:491-616),
/// VerifieSaisieGroupe (:1030-1150), SupprimerGroupe (:950-1028) ; l'ecriture : Bin Client Serveur Local\RIG_CliSerL_FactMet\
/// ARTICLE_GROUPE.cls (Insertion :95-157 « INSERT INTO ARTICLE_GROUPE (ARTGR_LIBELLE_GROUPE, ARTGR_COMPTE_VENTE, ARTGR_LIBELLE_COMPTE_VENTE,
/// ARTGR_TYPE_ARTICLE, ARTGR_ID_ARTTV) », MiseAJour :159-207 « Update ARTICLE_GROUPE SET … WHERE ARTGR_ID_ARTGR = … », Suppression :209-245
/// « DELETE ARTICLE_GROUPE WHERE ARTGR_ID_ARTGR = … »). Longueurs : celles de la table (BaseDeDonnées\RigDatabase\dbo\Tables\
/// ARTICLE_GROUPE.sql : libelle 50, compte 10, intitule 35) et des champs (txtGroupe MaxLength 50, txtCpteGrp 10, txtNomCpteGrp 35).
/// AJOUTER (la ligne vide de la grille, « Créer ») -- controles, au mot pres, EN ROUGE sur leur colonne :
///   « Un groupe avec le même nom existe déjà dans la base. » (le libelle, sans casse ni blancs de bord, :1060-1072) ;
///   « Aucun groupe d'article n'a été saisie. » (:1077-1084) ; « Le choix d'un type d'article est obligatoire. » (:1086-1093) -- un type de
///   la liste (cboTypeGroupe : PR, BO, IN, DE, DS) ; « Le choix d'un Taux de TVA est obligatoire. » (:1095-1102) -- un code de la liste
///   (Form_Load :705-713 : avec la tresorerie de la comptabilite, GRPAR_COMPTA_TRESO_USED, seuls les taux d'un compte 4457… et le code
///   « OOOO » ; sinon tous) ; pour BO, DE et IN la V2 IMPOSE le dernier taux nul (cboTypeGroupe_Click :420-489, ARTICLE_TVA.GetTauxZeroValide
///   :369-410 « SELECT TOP 1 * FROM ARTICLE_TVA WHERE ARTTV_TAUX_TVA = '0' ORDER BY ARTTV_DATE_APPLICATION DESC ») et grise la liste : le code
///   vide le prend, un autre code est refuse ; le compte de vente : des chiffres seuls (txtCpteGrp_KeyPress :914-948, SaisieMontant sans
///   virgule ni signe).
/// MODIFIER (« Modifier ») : le libelle, le compte et son intitule (lvwDonnees_Click :809-813 grise le type et le code TVA d'un groupe
///   enregistre : les changer est refuse en rouge). La V2 ne cherche le doublon de libelle qu'a la creation ; la V3 le cherche aussi en
///   modification, hors le groupe lui-meme -- un controle de plus, l'exigence 3 du greffe (plan-0b5d53ce).
/// SUPPRIMER : refuse, la ligne en rouge, si un article porte le groupe (EtatSupprimable, ARTICLE_GROUPE.cls:247-290 « SELECT * FROM ARTICLE
///   WHERE ARTCL_ID_ARTGR = … ») : « Le groupe que vous voulez supprimer est déjà utilisé par des articles et ne peut donc être supprimé. »
/// Expresso n'ecrit aucune demande pour cet outil. Le groupe d'un article se choisit dans « Articles tarifaires » (« Groupe de TVA »).
/// TRACE : famille « reglage », « a cree », « a modifie » ou « a supprime ».
/// </summary>
internal sealed class EcrivainGroupesArticles : IEcrivainEcran
{
    public string Procedure => "PROC_ARTGROUPE";
    public string Ecran => "Groupes d'articles";
    public IReadOnlyCollection<TypeGeste> Gestes { get; } = [TypeGeste.Ajouter, TypeGeste.Modifier, TypeGeste.Supprimer];

    internal const string Doublon = "Un groupe avec le même nom existe déjà dans la base.";
    internal const string LibelleVide = "Aucun groupe d'article n'a été saisie.";
    internal const string TypeVide = "Le choix d'un type d'article est obligatoire.";
    internal const string TvaVide = "Le choix d'un Taux de TVA est obligatoire.";
    internal const string Utilise = "Le groupe que vous voulez supprimer est déjà utilisé par des articles et ne peut donc être supprimé.";

    private sealed record GroupeLu(int Id, string Libelle, string Type, int IdTva, string CodeTva, string Compte, string Intitule);

    public async Task<IssueGeste> JouerAsync(GesteEnCours geste, CancellationToken ct)
    {
        if (!await LecteurArticles.TableAsync(geste.Base, geste.Transaction, "v2.ARTICLE_GROUPE", ct))
            return IssueGeste.Refuser("La base du greffe n'a pas de groupes d'articles (ARTICLE_GROUPE).");
        if (geste.Demande.Type == TypeGeste.Ajouter) return await AjouterAsync(geste, ct);
        var id = geste.Demande.Ids.FirstOrDefault() ?? "";
        if (CriteresConsultation.Entier(id) is not { } n || await LireAsync(geste, n, ct) is not { } g)
            return IssueGeste.Refuser($"Groupe d'articles introuvable dans la base du greffe ({id}).");
        return geste.Demande.Type == TypeGeste.Supprimer ? await SupprimerAsync(geste, g, id, ct) : await ModifierAsync(geste, g, id, ct);
    }

    private static string? Cellule(GesteEnCours geste, string colonne) => geste.Demande.Valeurs.TryGetValue(colonne, out var v) ? v.Trim() : null;

    private static async Task<IssueGeste> AjouterAsync(GesteEnCours geste, CancellationToken ct)
    {
        var erreurs = new List<ChampEnErreur>();
        var libelle = await LibelleAsync(geste, Cellule(geste, ColGroupe) ?? "", null, erreurs, ct);
        // Le type : son code, ou le libelle de la liste qui commence par lui (« Left(cboTypeGroupe.Text, 2) », :530).
        var saisiType = Cellule(geste, ColType) ?? "";
        var type = Types.FirstOrDefault(t => saisiType.Equals(t.Code, StringComparison.OrdinalIgnoreCase)
                                             || saisiType.StartsWith(t.Code + " ", StringComparison.OrdinalIgnoreCase)).Code;
        if (saisiType.Length == 0) erreurs.Add(new(ColType, TypeVide));
        else if (type is null) erreurs.Add(new(ColType, $"« {saisiType} » n'est pas un type de la liste de RIG v2 ({string.Join(", ", Types.Select(t => $"{t.Code} {t.Libelle}"))})."));
        var tva = type is null ? null : await TvaAsync(geste, type, Cellule(geste, ColCodeTva) ?? "", erreurs, ct);
        var (compte, intitule) = Compte(geste, null, erreurs);
        if (erreurs.Count > 0) return IssueGeste.Refuser(erreurs.ToArray());

        var nouveau = await geste.InsererAsync("v2.ARTICLE_GROUPE", "ARTGR_ID_ARTGR", new Dictionary<string, object?>
        {
            ["ARTGR_LIBELLE_GROUPE"] = libelle, ["ARTGR_COMPTE_VENTE"] = compte, ["ARTGR_LIBELLE_COMPTE_VENTE"] = intitule,
            ["ARTGR_TYPE_ARTICLE"] = type, ["ARTGR_ID_ARTTV"] = tva!.Value.Id,
        }, ct);
        var id = nouveau.ToString(CultureInfo.InvariantCulture);
        return IssueGeste.Ecrit($"Groupe « {libelle} » créé : {TypeEnClair(type!)}, TVA {tva.Value.Code}.", [id],
            new TraceGeste("reglage", $"le groupe d'articles {libelle}", id, "a cree", null,
                new { Libelle = libelle, Type = type, CodeTva = tva.Value.Code, Compte = compte, Intitule = intitule }));
    }

    private static async Task<IssueGeste> ModifierAsync(GesteEnCours geste, GroupeLu g, string id, CancellationToken ct)
    {
        var erreurs = new List<ChampEnErreur>();
        // Le type et le code TVA d'un groupe enregistre sont grises (lvwDonnees_Click :809-813).
        if (Cellule(geste, ColType) is { } type && !type.Equals(g.Type, StringComparison.OrdinalIgnoreCase) && !type.Equals(TypeEnClair(g.Type), StringComparison.OrdinalIgnoreCase))
            erreurs.Add(new(ColType, "Le type d'un groupe enregistré ne se modifie pas : RIG v2 le grise. Créez un autre groupe."));
        if (Cellule(geste, ColCodeTva) is { } code && !code.Equals(g.CodeTva, StringComparison.OrdinalIgnoreCase))
            erreurs.Add(new(ColCodeTva, "Le taux de TVA d'un groupe enregistré ne se modifie pas : RIG v2 le grise. Créez un groupe avec le nouveau taux, puis choisissez-le dans la fiche de l'article (« Groupe de TVA »)."));
        var libelle = Cellule(geste, ColGroupe) is { } saisi ? await LibelleAsync(geste, saisi, g.Id, erreurs, ct) : g.Libelle;
        var (compte, intitule) = Compte(geste, g, erreurs);
        if (erreurs.Count > 0) return IssueGeste.Refuser(erreurs.ToArray());
        if (libelle == g.Libelle && compte == NullSiVide(g.Compte) && intitule == NullSiVide(g.Intitule))
            return IssueGeste.Refuser("Rien à enregistrer : le libellé, le compte et son intitulé gardent leurs valeurs.");
        // MiseAJour (:185-191) reecrit les cinq colonnes ; le type et le taux, inchanges.
        await geste.EcrireAsync("""
            UPDATE v2.ARTICLE_GROUPE SET ARTGR_LIBELLE_GROUPE = @l, ARTGR_COMPTE_VENTE = @c, ARTGR_LIBELLE_COMPTE_VENTE = @i, ARTGR_TYPE_ARTICLE = @t,
                ARTGR_ID_ARTTV = @tva WHERE ARTGR_ID_ARTGR = @id
            """, ct, new SqlParameter("@l", libelle), new SqlParameter("@c", (object?)compte ?? DBNull.Value), new SqlParameter("@i", (object?)intitule ?? DBNull.Value),
            new SqlParameter("@t", g.Type), new SqlParameter("@tva", g.IdTva), new SqlParameter("@id", g.Id));
        return IssueGeste.Ecrit($"Groupe « {libelle} » enregistré.", [id],
            new TraceGeste("reglage", $"le groupe d'articles {libelle}", id, "a modifie",
                new { g.Libelle, g.Compte, g.Intitule }, new { Libelle = libelle, Compte = compte, Intitule = intitule }));
    }

    private static async Task<IssueGeste> SupprimerAsync(GesteEnCours geste, GroupeLu g, string id, CancellationToken ct)
    {
        await using (var r = await geste.LireAsync("SELECT COUNT(*) FROM v2.ARTICLE WHERE ARTCL_ID_ARTGR = @id", ct, new SqlParameter("@id", g.Id)))
        {
            await r.ReadAsync(ct);
            if (r.GetInt32(0) > 0) return IssueGeste.Refuser(IssueGeste.Ligne(id, Utilise));
        }
        await geste.EcrireAsync("DELETE FROM v2.ARTICLE_GROUPE WHERE ARTGR_ID_ARTGR = @id", ct, new SqlParameter("@id", g.Id));
        return IssueGeste.Ecrit($"Groupe « {Nom(g.Id, g.Libelle)} » supprimé.", [id],
            new TraceGeste("reglage", $"le groupe d'articles {Nom(g.Id, g.Libelle)}", id, "a supprime", new { g.Libelle, g.Type, g.CodeTva }, null));
    }

    private static string? NullSiVide(string s) => s.Length == 0 ? null : s;

    /// <summary>Le libelle saisi : obligatoire, 50 caracteres, sans doublon (sans casse ni blancs de bord) hors <paramref name="sauf"/>.</summary>
    private static async Task<string> LibelleAsync(GesteEnCours geste, string saisi, int? sauf, List<ChampEnErreur> erreurs, CancellationToken ct)
    {
        if (saisi.Length == 0) { erreurs.Add(new(ColGroupe, LibelleVide)); return ""; }
        if (saisi.Length > 50) { erreurs.Add(new(ColGroupe, $"« {ColGroupe} » : 50 caractères au plus (ARTGR_LIBELLE_GROUPE), la saisie en a {saisi.Length}.")); return ""; }
        await using var r = await geste.LireAsync("""
            SELECT COUNT(*) FROM v2.ARTICLE_GROUPE WHERE UPPER(LTRIM(RTRIM(ARTGR_LIBELLE_GROUPE))) = UPPER(@l) AND (@sauf IS NULL OR ARTGR_ID_ARTGR <> @sauf)
            """, ct, new SqlParameter("@l", saisi), new SqlParameter("@sauf", (object?)sauf ?? DBNull.Value));
        await r.ReadAsync(ct);
        if (r.GetInt32(0) > 0) erreurs.Add(new(ColGroupe, Doublon));
        return saisi;
    }

    /// <summary>Le compte de vente (des chiffres, 10 au plus) et son intitule (35 au plus) ; vides : NULL. <paramref name="g"/> : les valeurs gardees.</summary>
    private static (string? Compte, string? Intitule) Compte(GesteEnCours geste, GroupeLu? g, List<ChampEnErreur> erreurs)
    {
        var compte = Cellule(geste, ColCompte) ?? g?.Compte ?? "";
        var intitule = Cellule(geste, ColIntitule) ?? g?.Intitule ?? "";
        if (compte.Length > 0 && !compte.All(char.IsAsciiDigit))
            erreurs.Add(new(ColCompte, $"« {ColCompte} » se saisit en chiffres (RIG v2 refuse toute autre touche) : « {compte} »."));
        else if (compte.Length > 10) erreurs.Add(new(ColCompte, $"« {ColCompte} » : 10 chiffres au plus (ARTGR_COMPTE_VENTE)."));
        if (intitule.Length > 35) erreurs.Add(new(ColIntitule, $"« {ColIntitule} » : 35 caractères au plus (ARTGR_LIBELLE_COMPTE_VENTE), la saisie en a {intitule.Length}."));
        return (NullSiVide(compte), NullSiVide(intitule));
    }

    /// <summary>Le taux du groupe : pour BO, DE et IN le dernier taux nul (impose), sinon le code saisi, pris dans la liste de Form_Load.</summary>
    private static async Task<(int Id, string Code)?> TvaAsync(GesteEnCours geste, string type, string saisi, List<ChampEnErreur> erreurs, CancellationToken ct)
    {
        if (type is "BO" or "DE" or "IN")
        {
            await using var r = await geste.LireAsync("SELECT TOP (1) ARTTV_ID_ARTTV, ARTTV_CODE FROM v2.ARTICLE_TVA WHERE ARTTV_TAUX_TVA = 0 ORDER BY ARTTV_DATE_APPLICATION DESC", ct);
            if (!await r.ReadAsync(ct)) { erreurs.Add(new(ColCodeTva, $"Le type {type} impose un taux de TVA à 0 % : la base du greffe n'en a aucun. Créez-le dans « Taux de TVA ».")); return null; }
            var zero = (r.GetInt32(0), r.GetString(1).Trim());
            if (saisi.Length > 0 && !saisi.Equals(zero.Item2, StringComparison.OrdinalIgnoreCase))
            {
                erreurs.Add(new(ColCodeTva, $"Le type {type} impose le dernier taux à 0 %, {zero.Item2} (RIG v2 le pose et grise la liste) : « {saisi} » ne se choisit pas."));
                return null;
            }
            return zero;
        }
        if (saisi.Length == 0) { erreurs.Add(new(ColCodeTva, TvaVide)); return null; }
        var tresorerie = await DemandeClotureeV2.TresorerieAsync(geste, ct);
        var proposes = new List<(int Id, string Code)>();
        await using (var r = await geste.LireAsync("""
            SELECT ARTTV_ID_ARTTV, ARTTV_CODE FROM v2.ARTICLE_TVA
            WHERE @tous = 1 OR LEFT(ISNULL(ARTTV_COMPTE, ''), 4) = '4457' OR ARTTV_CODE = 'OOOO'
            ORDER BY ARTTV_CODE
            """, ct, new SqlParameter("@tous", !tresorerie)))
            while (await r.ReadAsync(ct)) proposes.Add((r.GetInt32(0), r.GetString(1).Trim()));
        if (proposes.FirstOrDefault(p => p.Code.Equals(saisi, StringComparison.OrdinalIgnoreCase)) is { Code: not null } choisi) return choisi;
        erreurs.Add(new(ColCodeTva, $"« {saisi} » n'est pas un taux de TVA de la liste de RIG v2{(tresorerie ? " (un compte de TVA collectée 4457…, la trésorerie de la comptabilité étant utilisée)" : "")} : {(proposes.Count > 0 ? string.Join(", ", proposes.Select(p => p.Code)) : "aucun")}."));
        return null;
    }

    private static async Task<GroupeLu?> LireAsync(GesteEnCours geste, int id, CancellationToken ct)
    {
        await using var r = await geste.LireAsync("""
            SELECT g.ARTGR_ID_ARTGR, g.ARTGR_LIBELLE_GROUPE, g.ARTGR_TYPE_ARTICLE, g.ARTGR_ID_ARTTV, t.ARTTV_CODE, g.ARTGR_COMPTE_VENTE, g.ARTGR_LIBELLE_COMPTE_VENTE
            FROM v2.ARTICLE_GROUPE AS g WITH (UPDLOCK) LEFT JOIN v2.ARTICLE_TVA AS t ON t.ARTTV_ID_ARTTV = g.ARTGR_ID_ARTTV
            WHERE g.ARTGR_ID_ARTGR = @id
            """, ct, new SqlParameter("@id", id));
        if (!await r.ReadAsync(ct)) return null;
        return new GroupeLu(r.GetInt32(0), FormeLigne.Texte(r, "ARTGR_LIBELLE_GROUPE"), FormeLigne.Texte(r, "ARTGR_TYPE_ARTICLE"), r.GetInt32(3),
            FormeLigne.Texte(r, "ARTTV_CODE"), FormeLigne.Texte(r, "ARTGR_COMPTE_VENTE"), FormeLigne.Texte(r, "ARTGR_LIBELLE_COMPTE_VENTE"));
    }
}
