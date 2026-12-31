using System.Globalization;
using Microsoft.Data.SqlClient;
using RigV3.Contrats.EcransGeneres;
using RigV3.Serveur.Socle.EcransMain;
using static RigV3.Serveur.Socle.EcransGeneres.LecteurArticles;

namespace RigV3.Serveur.Socle.EcransGeneres;

/// <summary>
/// LES CHARGES d'un article (Bodacc « BO », INPI « IN », débours « DE »), lot 24 du plan-30d57fd7, 31/12/2026. SOURCE (RIG v2, tag 2026.6.6) :
/// PROC_ARTICLE. Une charge a une identification, un prix et une date : ni catégorie, ni charge liée, ni période, ni nomenclature
/// (ETP_DONNEES_COMMUNES.cs:69-79). CREATION : son groupe, donc sa TVA, est le premier groupe de son type, sinon refus (AffecterGroupeCharge,
/// PROC_ARTICLE.cs:596-615). MODIFICATION (ChargeNecessiteNouvelleVersion et VerifierVersionCharge, :44-56, :298-315) : la DATE décide --
/// inchangée, la version est réécrite ; ressaisie avec un prix ou un libellé changé, une NOUVELLE version du même code naît, l'ancienne reste, et
/// chaque article qui portait l'ancienne porte aussi la nouvelle (SauveNouvelleVersionCharge, :571-590) ; seule, ou passée, elle est refusée.
/// SUPPRESSION : la version ouverte seule, si aucun article ne la porte (DoCountUsage, OPE_DONNEES_SPECIFIQUES.cs:508-542).
/// </summary>
internal sealed partial class EcrivainArticles
{
    internal const string DateSeule = "La date d'application d'une charge ne peut pas être modifiée seule : modifiez aussi le prix ou le libellé, ou rétablissez la date.";
    internal const string VersionPassee = "Une nouvelle date d'application crée une nouvelle version de la charge : elle ne peut pas être passée.";
    private const string ChargeSansCharge = "Une charge ne porte pas elle-même de charges liées.";

    private static async Task<IssueGeste> ModifierChargeAsync(GesteEnCours geste, ArticleLu a, CancellationToken ct)
    {
        var erreurs = new List<ChampEnErreur>();
        if (Cellule(geste, ColCode) is { } code && code.Trim() != a.Code)
            erreurs.Add(new(ColCode, $"Le code d'une charge existante ne se modifie pas : ses versions partagent « {a.Code} »."));
        if (Cellule(geste, ColType) is { } type && CodeType(type) != a.Type)
            erreurs.Add(new(ColType, "On ne change pas le type d'un article existant (RIG v2 : le type est en lecture seule hors création)."));
        if (Cellule(geste, ColCharges)?.Trim() is { Length: > 0 }) erreurs.Add(new(ColCharges, ChargeSansCharge));
        var application = a.Application;
        if (Cellule(geste, ColPeriode) is { } periode && periode.Trim() != Periode(a.Application))
        {
            if (DateSaisie(periode) is { } lue) application = lue;
            else erreurs.Add(new(ColPeriode, $"« {ColPeriode} » : date d'application illisible ({periode})."));
        }
        var libelle = Cellule(geste, ColLibelle)?.Trim() ?? a.Libelle;
        if (libelle.Length == 0) erreurs.Add(new(ColLibelle, LibelleVide));
        var prix = a.Prix;
        if (Cellule(geste, ColPrix) is { } saisie && saisie.Trim() != CriteresConsultation.MontantFiche(a.Prix))
        {
            if (CriteresConsultation.Montant(saisie) is not { } lu) erreurs.Add(new(ColPrix, $"« {ColPrix} » : montant illisible ({saisie})."));
            else prix = decimal.Round(lu, 2);
        }
        var statut = a.Statut == "S" ? "S" : "A";
        if (geste.Valeur(SecStatut, ChActif) is { } actif)
        {
            if (CriteresConsultation.OuiNon(actif.Length == 0 ? "non" : actif) is { } coche) statut = coche ? "A" : "S";
            else erreurs.Add(IssueGeste.Champ(SecStatut, ChActif, $"« {ChActif} » est une case : « oui » ou vide, pas « {actif} »."));
        }
        var complement = geste.Valeur(SecIdentification, ChLibelleCompl)?.Trim() ?? a.LibelleCompl;
        if (complement.Length > 255) erreurs.Add(IssueGeste.Champ(SecIdentification, ChLibelleCompl, $"« {ChLibelleCompl} » : 255 caractères au plus."));

        var contenu = prix != a.Prix || libelle != a.Libelle.Trim();
        var nouvelle = application.Date != a.Application.Date;
        if (nouvelle && !contenu) erreurs.Add(new(ColPeriode, DateSeule));
        else if (nouvelle && application.Date < geste.Maintenant.Date) erreurs.Add(new(ColPeriode, VersionPassee));
        if (erreurs.Count > 0) return IssueGeste.Refuser([.. erreurs]);
        if (!contenu && statut == (a.Statut == "S" ? "S" : "A") && complement == a.LibelleCompl)
            return IssueGeste.Refuser("Rien à enregistrer : la fenêtre de l'article garde les valeurs de la base.");

        var cible = a.Id;
        var liens = 0;
        if (nouvelle)
        {
            cible = await CloneAsync(geste, a.Id, a.Code, geste.Agent.Id, ct);
            liens = await geste.EcrireAsync("""
                INSERT INTO fac.ArticleComposant (IdArticle, IdArticleCompris, Quantite, Ordre)
                SELECT IdArticle, @nouvelle, Quantite, Ordre FROM fac.ArticleComposant WHERE IdArticleCompris = @ancienne
                """, ct, new SqlParameter("@nouvelle", cible), new SqlParameter("@ancienne", a.Id));
        }
        await geste.EcrireAsync("""
            UPDATE fac.Article SET Libelle = @libelle, LibelleComplementaire = @compl, PrixUnitaire = @prix, DateApplication = @application, Statut = @statut,
                   CreeLe = @m, IdCompte = @agent WHERE Id = @id
            """, ct, new SqlParameter("@libelle", libelle), new SqlParameter("@compl", complement.Length > 0 ? complement : DBNull.Value), new SqlParameter("@prix", prix),
            new SqlParameter("@application", application), new SqlParameter("@statut", statut), new SqlParameter("@m", geste.Maintenant),
            new SqlParameter("@agent", geste.Agent.Id), new SqlParameter("@id", cible));
        var demande = nouvelle ? $"Nouvelle version de la charge {a.Code} au {application.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture)}" : $"Modification de l'article {a.Code}";
        if ((await DemandeClotureeV2.EcrireAsync(geste, CodeProcessus, demande, null, ct)).Refus is { } refus) return IssueGeste.Refuser(refus);
        var id = cible.ToString(CultureInfo.InvariantCulture);
        var trace = new TraceGeste("reglage", $"la charge {a.Code}", id, nouvelle ? "a cree" : "a modifie",
            new { a.Libelle, Prix = CriteresConsultation.MontantFiche(a.Prix), Application = FormeLigne.Date(a.Application), a.Statut },
            new { Libelle = libelle, Prix = CriteresConsultation.MontantFiche(prix), Application = FormeLigne.Date(application), Statut = statut });
        return IssueGeste.Ecrit(nouvelle
            ? $"Nouvelle version de la charge {a.Code} : {CriteresConsultation.Euros(prix)}, {Periode(application)}, portée par {liens} article{(liens > 1 ? "s" : "")}. La version du {FormeLigne.Date(a.Application)} est gardée."
            : $"Charge {a.Code} modifiée : {libelle}, {CriteresConsultation.Euros(prix)}, {Periode(application)}{(statut == "S" ? ", en sommeil" : "")}.", [id], trace);
    }

    /// <summary>Le groupe d'une charge neuve : le premier groupe de son type (AffecterGroupeCharge) ; null s'il n'y en a pas.</summary>
    private static async Task<int?> GroupeChargeAsync(GesteEnCours geste, string type, CancellationToken ct)
    {
        await using var r = await geste.LireAsync("SELECT TOP (1) Id FROM fac.GroupeArticle WHERE TypeArticle = @t ORDER BY Id", ct, new SqlParameter("@t", type));
        return await r.ReadAsync(ct) ? r.GetInt32(0) : null;
    }

    private static async Task<IssueGeste> SupprimerChargeAsync(GesteEnCours geste, ArticleLu a, CancellationToken ct)
    {
        var id = a.Id.ToString(CultureInfo.InvariantCulture);
        await using (var r = await geste.LireAsync("SELECT COUNT(DISTINCT IdArticle) FROM fac.ArticleComposant WHERE IdArticleCompris = @id", ct, new SqlParameter("@id", a.Id)))
            if (await r.ReadAsync(ct) && r.GetInt32(0) is var n and > 0)
                return IssueGeste.Refuser(IssueGeste.Ligne(id, $"La charge {a.Code} ne se supprime pas : charge liée à {n} article{(n > 1 ? "s" : "")}."));
        await SupprimerVersionAsync(geste, a.Id, ct);
        if ((await DemandeClotureeV2.EcrireAsync(geste, CodeProcessus, $"Suppression de l'article {a.Code}", null, ct)).Refus is { } refus) return IssueGeste.Refuser(refus);
        return IssueGeste.Ecrit($"Version du {FormeLigne.Date(a.Application)} de la charge {a.Code} supprimée.", [id],
            new TraceGeste("reglage", $"la charge {a.Code}", id, "a supprime", new { a.Code, a.Libelle, Application = FormeLigne.Date(a.Application) }, null));
    }
}
