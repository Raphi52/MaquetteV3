using System.Globalization;
using Microsoft.Data.SqlClient;
using RigV3.Contrats.EcransGeneres;
using static RigV3.Serveur.Socle.EcransGeneres.LecteurCharges;

namespace RigV3.Serveur.Socle.EcransGeneres;

/// <summary>
/// « Charges » (PROC_ARTGESTION2) : CREER une charge, en ENREGISTRER une nouvelle version, la mettre EN SOMMEIL ou la REACTIVER, dans la
/// grille. Mode d'emploi : EcrivainEcran.cs ; les lignes : LecteurCharges.cs. Lot 15 du plan-0b5d53ce (04/12/2026, conv-2364), Expresso 1/6.
/// Les cellules arrivent par libelle de colonne ; ce que l'agent doit corriger revient EN ROUGE sur sa cellule.
///
/// SOURCE (ancien RIG) : Source\VB6\Exe\Rig\RIG_Factu_Expresso\frmCharges.frm (frmArticleCharge, ouvert par frmListeCharges.frm) et la classe
/// qu'il appelle, Source\VB6\Bin Client Serveur Local\RIG_CliSerL_FactMet\ARTICLE.cls.
/// CREER (cmdValider_Click puis ValideNewCharge, frmCharges.frm) : « Une charge avec le même code charge existe dans la base. »
///   (ChargementSQL du code) ; « La saisie d'un code charge est obligatoire. », « … d'un libellé charge … », « … d'un prix de vente … »,
///   « La sélection d'un groupe de charge est obligatoire. » (un groupe d'ARTICLE_GROUPE qui n'est pas PR, Form_Load), « La date
///   d'application choisie est antérieure à la date du jour. » -- tous joues avant de refuser. ECRITURE : ARTICLE.Insertion
///   (ARTICLE.cls:188-292) -- code RIG = code greffe = le code saisi, libelle, prix HT, date de creation = maintenant, le groupe et SON type,
///   la date d'application, l'agent (ARTCL_ID_UTLST), statut A, sans huissier ni regroupement.
/// MODIFIER (cmdValider_Click sur une charge lue) :
///   - la case « Active » changee : ValideStatut -> MajStatut -> ARTICLE.ChangeStatut (ARTICLE.cls:1125-1195) -- TOUTES les versions du
///     code passent A <-> S, la version lue porte l'agent et la date ; les autres changements sont ignores, et le message le dit (« Vous
///     avez changé le statut de la charge, toutes les autres modifications seront ignorées. ») ;
///   - une charge en sommeil sans changement de statut : « Vous n'avez pas modifié le statut de la Charge. » (m_blnAutorisationModif) ;
///   - sinon une NOUVELLE VERSION : libelle, prix ou groupe changes, date d'application a partir du jour (« La date d'application de la
///     charge est < à la date du jour. ») ; la date seule changee : « Mise à part la date d'application vous n'avez modifié aucune autres
///     données concernant cette charge. » ; rien de change : rien a enregistrer. ECRITURE : ARTICLE.MiseAJour (ARTICLE.cls:294-330) -- une
///     version inseree, puis m_RepercuterChargeModif (ARTICLE.cls:993-1062) : chaque article qui portait l'ancienne version porte aussi la
///     nouvelle (ARTICLE_COMPOSITION pere -> nouvelle charge), puis m_RecreerLienCategorie (ARTICLE.cls:946-991) : les categories de
///     ventilation de l'ancienne version recopiees sur la nouvelle (ARTICLE_VENTIL_CATEGORIE, si la base l'a).
/// NON REPRIS (nommes) : l'ECRASEMENT d'une version du meme jour (la V2 demande « Souhaitez-vous écraser la version précédente ? » et supprime
///   l'ancienne, ARTICLE.Suppression) -- la V3 refuse en rouge, une autre date d'application cree la version ; l'ARTCL_ID_ARTCA que
///   m_RecreerLienCategorie voudrait poser (sa requete ecrit le texte « rstRecordset!X_ARTVC_ID_ARTCA » en SQL : elle ne passe pas dans la
///   V2) ; le courriel d'erreur a Amitel (EnvoyerMailErreur). Les charges liees a un article se choisissent dans « Articles tarifaires ».
/// TRACE : famille « reglage », « a cree » / « a modifie », avant et apres.
/// </summary>
internal sealed class EcrivainCharges : IEcrivainEcran
{
    public string Procedure => "PROC_ARTGESTION2";
    public string Ecran => "Charges";
    public IReadOnlyCollection<TypeGeste> Gestes { get; } = [TypeGeste.Ajouter, TypeGeste.Modifier];

    internal const string CodeExiste = "Une charge avec le même code charge existe dans la base.";
    internal const string CodeVide = "La saisie d'un code charge est obligatoire.";
    internal const string LibelleVide = "La saisie d'un libellé charge est obligatoire.";
    internal const string PrixVide = "La saisie d'un prix de vente est obligatoire.";
    internal const string GroupeVide = "La sélection d'un groupe de charge est obligatoire.";
    internal const string DatePasseeCreation = "La date d'application choisie est antérieure à la date du jour.";
    internal const string DatePasseeVersion = "La date d'application de la charge est < à la date du jour.";
    internal const string DateSeule = "Mise à part la date d'application vous n'avez modifié aucune autres données concernant cette charge.";
    internal const string SommeilSansStatut = "Vous n'avez pas modifié le statut de la Charge.";

    public Task<IssueGeste> JouerAsync(GesteEnCours geste, CancellationToken ct)
        => geste.Demande.Type == TypeGeste.Ajouter ? CreerAsync(geste, ct) : ModifierAsync(geste, ct);

    private sealed record Charge(int Id, string Code, string Libelle, string Type, decimal Prix, DateTime Application, string Statut, int? IdGroupe, string Groupe);
    private sealed record Groupe(int Id, string Type, string Libelle);

    private static string? Cellule(GesteEnCours geste, string colonne) => geste.Demande.Valeurs.TryGetValue(colonne, out var v) ? v : null;

    private static async Task<IssueGeste> CreerAsync(GesteEnCours geste, CancellationToken ct)
    {
        var erreurs = new List<ChampEnErreur>();
        var code = Cellule(geste, ColCode)?.Trim() ?? "";
        if (code.Length == 0) erreurs.Add(new(ColCode, CodeVide));
        else if (code.Length > 18) erreurs.Add(new(ColCode, $"Le code d'une charge a 18 caractères au plus (ARTCL_CODE_ARTICLE_RIG) : « {code} »."));
        else if (await CodeExisteAsync(geste, code, ct)) erreurs.Add(new(ColCode, CodeExiste));
        var libelle = Cellule(geste, ColLibelle)?.Trim() ?? "";
        if (libelle.Length == 0) erreurs.Add(new(ColLibelle, LibelleVide));
        var prix = Prix(Cellule(geste, ColPrix), erreurs);
        var groupe = await GroupeAsync(geste, Cellule(geste, ColGroupe), erreurs, ct);
        var application = geste.Maintenant.Date;
        if (Cellule(geste, ColDate)?.Trim() is { Length: > 0 } date)
        {
            if (CriteresConsultation.Date(date) is not { } d) erreurs.Add(new(ColDate, $"Date d'application illisible : « {date} »."));
            else if (d.Date < geste.Maintenant.Date) erreurs.Add(new(ColDate, DatePasseeCreation));
            else application = d.Date;
        }
        if (erreurs.Count > 0) return IssueGeste.Refuser(erreurs.ToArray());

        var agent = await AgentV2Async(geste, ct);
        var id = await geste.InsererAsync("v2.ARTICLE", "ARTCL_ID_ARTCL", new Dictionary<string, object?>
        {
            ["ARTCL_CODE_ARTICLE_RIG"] = code, ["ARTCL_CODE_ARTICLE_GREFFE"] = code, ["ARTCL_LIBELLE"] = libelle, ["ARTCL_PRIX_UHT"] = prix!.Value,
            ["ARTCL_DATE_CREATION"] = geste.Maintenant, ["ARTCL_ID_ARTGR"] = groupe!.Id, ["ARTCL_DATE_APPLICATION"] = application, ["ARTCL_ID_UTLST"] = agent,
            ["ARTCL_TYPE_ARTICLE"] = groupe.Type, ["ARTCL_STATUT"] = "A", ["ARTCL_HUISSIER"] = false, ["ARTCL_REGROUPE_FACTURE"] = false,
        }, ct);
        var idTexte = id.ToString(CultureInfo.InvariantCulture);
        var trace = new TraceGeste("reglage", $"la charge {code}", idTexte, "a cree", null,
            new { Code = code, Libelle = libelle, Type = groupe.Type, Groupe = groupe.Libelle, PrixHt = CriteresConsultation.MontantFiche(prix), Application = FormeLigne.Date(application) });
        return IssueGeste.Ecrit($"Charge {code} créée : {libelle}, {CriteresConsultation.Euros(prix)} HT ({groupe.Libelle}), applicable depuis le {FormeLigne.Date(application)}.",
            [idTexte], trace);
    }

    private static async Task<IssueGeste> ModifierAsync(GesteEnCours geste, CancellationToken ct)
    {
        var idTexte = geste.Demande.Ids.FirstOrDefault() ?? "";
        if (CriteresConsultation.Entier(idTexte) is not { } n || await ChargeAsync(geste, n, ct) is not { } c)
            return IssueGeste.Refuser($"Charge introuvable dans la base du greffe ({idTexte}).");
        var erreurs = new List<ChampEnErreur>();
        if (Cellule(geste, ColCode) is { } code && code.Trim() != c.Code)
            erreurs.Add(new(ColCode, $"Le code d'une charge existante ne se modifie pas : « {c.Code} » (RIG v2 le recopie dans chaque version)."));

        // ValideStatut : la case « Active » changee l'emporte sur tout le reste (MajStatut).
        if (Cellule(geste, ColActive) is { } active && CriteresConsultation.OuiNon(active) is var coche && (coche ?? false) != (c.Statut == "A"))
        {
            if (erreurs.Count > 0) return IssueGeste.Refuser(erreurs.ToArray());
            var nouveau = c.Statut == "A" ? "S" : "A";
            var agentStatut = await AgentV2Async(geste, ct);
            await geste.EcrireAsync("UPDATE v2.ARTICLE SET ARTCL_STATUT = @statut WHERE ARTCL_CODE_ARTICLE_RIG = @code", ct,
                new SqlParameter("@statut", nouveau), new SqlParameter("@code", c.Code));
            await geste.EcrireAsync("UPDATE v2.ARTICLE SET ARTCL_DATE_CREATION = @maintenant, ARTCL_ID_UTLST = ISNULL(@agent, ARTCL_ID_UTLST) WHERE ARTCL_ID_ARTCL = @id", ct,
                new SqlParameter("@maintenant", geste.Maintenant), new SqlParameter("@agent", (object?)agentStatut ?? DBNull.Value), new SqlParameter("@id", c.Id));
            var autres = geste.Demande.Valeurs.Keys.Any(k => k is not (ColActive or ColCode));
            var traceStatut = new TraceGeste("reglage", $"la charge {c.Code}", idTexte, "a modifie", new { Statut = c.Statut }, new { Statut = nouveau });
            return IssueGeste.Ecrit($"Charge {c.Code} {(nouveau == "S" ? "mise en sommeil" : "réactivée")} (toutes ses versions)."
                + (autres ? " Vous avez changé le statut de la charge, toutes les autres modifications seront ignorées." : ""), [idTexte], traceStatut);
        }
        if (c.Statut == "S") erreurs.Add(new(ColActive, SommeilSansStatut));

        var libelle = Cellule(geste, ColLibelle)?.Trim() ?? c.Libelle;
        if (libelle.Length == 0) erreurs.Add(new(ColLibelle, LibelleVide));
        var prix = Cellule(geste, ColPrix) is { } p ? Prix(p, erreurs) : c.Prix;
        var groupe = Cellule(geste, ColGroupe) is { } g && g.Trim() != c.Groupe ? await GroupeAsync(geste, g, erreurs, ct)
            : c.IdGroupe is { } ig ? new Groupe(ig, c.Type, c.Groupe) : null;
        var application = c.Application.Date;
        if (Cellule(geste, ColDate)?.Trim() is { Length: > 0 } date)
        {
            if (CriteresConsultation.Date(date) is not { } d) erreurs.Add(new(ColDate, $"Date d'application illisible : « {date} »."));
            else application = d.Date;
        }
        var autreDonnee = libelle != c.Libelle || prix != c.Prix || (groupe?.Id ?? c.IdGroupe) != c.IdGroupe;
        if (erreurs.Count == 0)
        {
            if (application == c.Application.Date)
            {
                if (!autreDonnee) return IssueGeste.Refuser($"Rien à enregistrer : la charge {c.Code} garde ses valeurs.");
                erreurs.Add(new(ColDate, "Il existe déjà une version de cette charge avec la même date d'application. Choisissez une autre date d'application : l'écrasement de la version n'est pas repris par RIG v3."));
            }
            else if (application < geste.Maintenant.Date) erreurs.Add(new(ColDate, DatePasseeVersion));
            else if (!autreDonnee) erreurs.Add(new(ColDate, DateSeule));
        }
        if (erreurs.Count > 0) return IssueGeste.Refuser(erreurs.ToArray());

        var agent = await AgentV2Async(geste, ct);
        var id = await geste.InsererAsync("v2.ARTICLE", "ARTCL_ID_ARTCL", new Dictionary<string, object?>
        {
            ["ARTCL_CODE_ARTICLE_RIG"] = c.Code, ["ARTCL_CODE_ARTICLE_GREFFE"] = c.Code, ["ARTCL_LIBELLE"] = libelle, ["ARTCL_PRIX_UHT"] = prix!.Value,
            ["ARTCL_DATE_CREATION"] = geste.Maintenant, ["ARTCL_ID_ARTGR"] = groupe?.Id, ["ARTCL_DATE_APPLICATION"] = application, ["ARTCL_ID_UTLST"] = agent,
            ["ARTCL_TYPE_ARTICLE"] = groupe?.Type ?? c.Type, ["ARTCL_STATUT"] = "A", ["ARTCL_HUISSIER"] = false, ["ARTCL_REGROUPE_FACTURE"] = false,
        }, ct);
        // m_RepercuterChargeModif : chaque pere de l'ancienne version porte aussi la nouvelle.
        var peres = await geste.EcrireAsync("""
            INSERT INTO v2.ARTICLE_COMPOSITION (X_ARTCP_ID_ARTCL_PERE, X_ARTCP_ID_ARTCL_FILS)
            SELECT DISTINCT X_ARTCP_ID_ARTCL_PERE, @nouveau FROM v2.ARTICLE_COMPOSITION WHERE X_ARTCP_ID_ARTCL_FILS = @ancien
            """, ct, new SqlParameter("@nouveau", id), new SqlParameter("@ancien", c.Id));
        // m_RecreerLienCategorie : les categories de ventilation de l'ancienne version, si la base les a.
        bool ventilation;
        await using (var r = await geste.LireAsync("SELECT CASE WHEN OBJECT_ID(N'v2.ARTICLE_VENTIL_CATEGORIE') IS NULL THEN 0 ELSE 1 END", ct))
            ventilation = await r.ReadAsync(ct) && r.GetInt32(0) == 1;
        if (ventilation)
            await geste.EcrireAsync("""
                INSERT INTO v2.ARTICLE_VENTIL_CATEGORIE (X_ARTVC_ID_ARTCL, X_ARTVC_ID_ARTCA)
                SELECT @nouveau, X_ARTVC_ID_ARTCA FROM v2.ARTICLE_VENTIL_CATEGORIE WHERE X_ARTVC_ID_ARTCL = @ancien
                """, ct, new SqlParameter("@nouveau", id), new SqlParameter("@ancien", c.Id));
        var nouvelId = id.ToString(CultureInfo.InvariantCulture);
        var trace = new TraceGeste("reglage", $"la charge {c.Code}", nouvelId, "a modifie",
            new { Version = c.Id, Libelle = c.Libelle, PrixHt = CriteresConsultation.MontantFiche(c.Prix), Groupe = c.Groupe, Application = FormeLigne.Date(c.Application) },
            new { Version = id, Libelle = libelle, PrixHt = CriteresConsultation.MontantFiche(prix), Groupe = groupe?.Libelle ?? c.Groupe, Application = FormeLigne.Date(application), ArticlesLies = peres });
        return IssueGeste.Ecrit($"Charge {c.Code} : nouvelle version applicable depuis le {FormeLigne.Date(application)}, {libelle}, {CriteresConsultation.Euros(prix)} HT"
            + (peres switch { 0 => ".", 1 => " ; l'article de la version précédente la porte aussi.", _ => $" ; les {peres} articles de la version précédente la portent aussi." }),
            [nouvelId], trace);
    }

    /// <summary>Le prix de vente : obligatoire (« La saisie d'un prix de vente est obligatoire. »), des chiffres (txtPvCharge_KeyPress).</summary>
    private static decimal? Prix(string? saisie, List<ChampEnErreur> erreurs)
    {
        var texte = (saisie ?? "").Trim();
        if (texte.Length == 0) { erreurs.Add(new(ColPrix, PrixVide)); return null; }
        if (CriteresConsultation.Montant(texte) is not { } lu || lu < 0) { erreurs.Add(new(ColPrix, $"Le prix de vente se saisit en chiffres (RIG v2 refuse toute autre touche) : « {texte} ».")); return null; }
        return decimal.Round(lu, 2);
    }

    /// <summary>Le groupe coche (lvwGroupCharge) : un groupe d'ARTICLE_GROUPE qui n'est pas PR, par son libelle (ou son identifiant).</summary>
    private static async Task<Groupe?> GroupeAsync(GesteEnCours geste, string? saisie, List<ChampEnErreur> erreurs, CancellationToken ct)
    {
        var texte = (saisie ?? "").Trim();
        if (texte.Length == 0) { erreurs.Add(new(ColGroupe, GroupeVide)); return null; }
        await using var r = await geste.LireAsync("""
            SELECT TOP (1) ARTGR_ID_ARTGR, ARTGR_TYPE_ARTICLE, ARTGR_LIBELLE_GROUPE FROM v2.ARTICLE_GROUPE
            WHERE ARTGR_TYPE_ARTICLE <> 'PR' AND (ARTGR_LIBELLE_GROUPE = @g OR CAST(ARTGR_ID_ARTGR AS varchar(12)) = @g)
            ORDER BY ARTGR_ID_ARTGR
            """, ct, new SqlParameter("@g", texte));
        if (await r.ReadAsync(ct)) return new Groupe(r.GetInt32(0), FormeLigne.Texte(r, "ARTGR_TYPE_ARTICLE"), FormeLigne.Texte(r, "ARTGR_LIBELLE_GROUPE"));
        erreurs.Add(new(ColGroupe, $"« {texte} » n'est pas un groupe de charge du greffe (ARTICLE_GROUPE hors articles principaux) : {GroupeVide}"));
        return null;
    }

    private static async Task<bool> CodeExisteAsync(GesteEnCours geste, string code, CancellationToken ct)
    {
        await using var r = await geste.LireAsync("SELECT COUNT(*) FROM v2.ARTICLE WHERE ARTCL_CODE_ARTICLE_RIG = @code", ct, new SqlParameter("@code", code));
        await r.ReadAsync(ct);
        return r.GetInt32(0) > 0;
    }

    private static async Task<Charge?> ChargeAsync(GesteEnCours geste, int id, CancellationToken ct)
    {
        await using var r = await geste.LireAsync("""
            SELECT a.ARTCL_ID_ARTCL, a.ARTCL_CODE_ARTICLE_RIG, a.ARTCL_LIBELLE, a.ARTCL_TYPE_ARTICLE, a.ARTCL_PRIX_UHT, a.ARTCL_DATE_APPLICATION, a.ARTCL_STATUT,
                   a.ARTCL_ID_ARTGR, g.ARTGR_LIBELLE_GROUPE
            FROM v2.ARTICLE AS a WITH (UPDLOCK) LEFT JOIN v2.ARTICLE_GROUPE AS g ON g.ARTGR_ID_ARTGR = a.ARTCL_ID_ARTGR
            WHERE a.ARTCL_ID_ARTCL = @id AND a.ARTCL_TYPE_ARTICLE NOT IN ('PR', 'TI')
            """, ct, new SqlParameter("@id", id));
        if (!await r.ReadAsync(ct)) return null;
        return new Charge(r.GetInt32(0), FormeLigne.Texte(r, "ARTCL_CODE_ARTICLE_RIG"), FormeLigne.Texte(r, "ARTCL_LIBELLE"), FormeLigne.Texte(r, "ARTCL_TYPE_ARTICLE"),
            r.GetDecimal(4), r.GetDateTime(5), FormeLigne.Texte(r, "ARTCL_STATUT"), r.IsDBNull(7) ? null : r.GetInt32(7), FormeLigne.Texte(r, "ARTGR_LIBELLE_GROUPE"));
    }

    /// <summary>L'utilisateur RIG v2 de l'agent (soc.Compte.IdV2) : ARTCL_ID_UTLST = g_IdUtlst.</summary>
    private static async Task<int?> AgentV2Async(GesteEnCours geste, CancellationToken ct)
    {
        await using var r = await geste.LireAsync("SELECT IdV2 FROM soc.Compte WHERE CompteWindows = @c", ct, new SqlParameter("@c", geste.Agent.CompteWindows));
        return await r.ReadAsync(ct) && !r.IsDBNull(0) ? r.GetInt32(0) : null;
    }
}
