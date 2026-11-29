using System.Globalization;
using Microsoft.Data.SqlClient;
using RigV3.Contrats.EcransGeneres;

namespace RigV3.Serveur.Socle.EcransGeneres;

/// <summary>
/// « Aide du greffe » (PROC_WIKI, forme Document) : les gestes que RIG v2 offre sur un article du wiki -- « Archiver », « Remettre en
/// vigueur » et « Supprimer » -- ecrits dans les tables WIKI_* reprises au schema commun de la base du greffe (lues par LecteurAideGreffe.cs).
/// Mode d'emploi : EcrivainEcran.cs. Lot 4 du plan « Copie de dev de RIG v3 enrichie », 29/11/2026.
///
/// SOURCE (ancien RIG) : D:\RigApplication\Source\RIG\DLL\Processus\PROC_WIKI, menu de l'article dans la recherche (SectionSearchResults.cs:
/// 375-420, libelles de SectionSearchResults.Designer.cs:172-191) et dans sa page (SectionTitreArticle.cs:266-288) :
///   - LE DROIT : les trois gestes ne sont offerts qu'a un utilisateur d'Amitel (Wiki.Connexion.UserAllowToArchive / UserAllowToDelete =
///     IsUserAmitel, Wiki.cs:344-371) ; ailleurs le menu est grise, sans message -- la V3 refuse avec le sien (l'agent d'Amitel :
///     Appelant.EstAmitel) ;
///   - « Archiver » (offert a un article en vigueur, :387) : WikiArticle.ArchiverWikiArticle (RigMetierWiki\WikiArticle.cs:422-430) pose
///     WART_DATE_ARCHIVAGE = maintenant, rien d'autre (la classe ne touche pas WART_DATE_MODIFICATION) ;
///   - « Remettre en vigueur » (offert a un article archive, :388) : DesarchiverWikiArticle (:431-439), WART_DATE_ARCHIVAGE a NULL ;
///   - « Supprimer » (offert a un article archive, :386) : Wiki.SupprimerArticle (Wiki.cs:195-228) refuse un article verrouille par un
///     utilisateur (« Impossible car l'article est verrouillé par l'utilisateur '<prénom nom>'. », :199-201), puis, en une transaction, ses
///     categories (WIKI_ARTICLE_CATEGORIE), son fichier (WIKI_ARTICLE_FILE) et l'article. Sa double confirmation est celle de l'ecran.
/// CE QUE LA V3 CHANGE (nomme) : le nom de l'utilisateur qui verrouille vient de la table UTILISATEUR de la base WIKI, non reprise : le
/// refus le nomme par son numero ; un geste hors de l'etat qui l'offre (archiver une archive...) est refuse par un message de la V3, la V2
/// grisant le menu. NON REPRIS : « Editer » (le tableau de bord et son editeur Word/RTF, FORM_DASHBOARD), « Imprimer », « Envoyer par
/// courriel », « Télécharger » et « Copier le lien » (des gestes du poste, sans ecriture).
/// Trace : famille « reglage » (le wiki du support, un reglage commun), l'article, « a modifie » (archiver, remettre en vigueur) ou
/// « a supprime ».
/// </summary>
internal sealed class EcrivainAideGreffe : IEcrivainEcran
{
    public string Procedure => "PROC_WIKI";
    public string Ecran => "Aide du greffe";
    public IReadOnlyCollection<TypeGeste> Gestes { get; } = [TypeGeste.Agir];

    /// <summary>Les gestes du descripteur (Configurer.cs), les libelles du menu de la V2.</summary>
    internal const string Archiver = "Archiver", RemettreEnVigueur = "Remettre en vigueur", Supprimer = "Supprimer";

    internal static string ReserveAmitel(string geste) => $"« {geste} » est réservé à un agent d'Amitel : RIG v2 grise ce menu pour les autres.";

    internal static string Introuvable(string id) => $"Article introuvable ({id}) : relisez la liste.";

    internal const string DejaArchive = "L'article est déjà archivé : RIG v2 n'offre que « Remettre en vigueur » ou « Supprimer ».";

    internal const string EnVigueur = "L'article est en vigueur : RIG v2 n'offre « Remettre en vigueur » et « Supprimer » qu'à un article archivé.";

    /// <summary>Wiki.cs:199-201, l'utilisateur nomme par son numero (la table UTILISATEUR de la base WIKI n'est pas reprise).</summary>
    internal static string Verrouille(int utilisateur)
        => $"Impossible car l'article est verrouillé par l'utilisateur n° {utilisateur.ToString(CultureInfo.InvariantCulture)}.";

    public async Task<IssueGeste> JouerAsync(GesteEnCours geste, CancellationToken ct)
    {
        var nom = geste.Demande.Nom ?? "";
        if (nom is not (Archiver or RemettreEnVigueur or Supprimer))
            return IssueGeste.Refuser($"« {nom} » : ce geste n'existe pas dans « Aide du greffe ».");
        if (!geste.Agent.EstAmitel) return IssueGeste.Refuser(ReserveAmitel(nom));
        var ids = geste.Demande.Ids.Where(i => !string.IsNullOrWhiteSpace(i)).Distinct(StringComparer.Ordinal).ToArray();
        if (ids.Length != 1 || !int.TryParse(ids[0], NumberStyles.None, CultureInfo.InvariantCulture, out var id))
            return IssueGeste.Refuser(Introuvable(string.Join(", ", ids)));

        string titre;
        DateTime? archive;
        int? verrou;
        await using (var r = await geste.LireAsync("""
                         SELECT a.WART_TITRE, a.WART_DATE_ARCHIVAGE, a.WART_ID_UTLST_EN_COURS FROM commun.WIKI_ARTICLE AS a WITH (UPDLOCK)
                         WHERE a.WART_ID_ARTICLE = @id
                         """, ct, new SqlParameter("@id", id)))
        {
            if (!await r.ReadAsync(ct)) return IssueGeste.Refuser(Introuvable(ids[0]));
            titre = FormeLigne.Texte(r, "WART_TITRE");
            archive = FormeLigne.DateDe(r, "WART_DATE_ARCHIVAGE");
            verrou = r["WART_ID_UTLST_EN_COURS"] is int u ? u : null;
        }
        var objet = $"l'article d'aide « {(titre.Length <= 80 ? titre : titre[..80] + "…")} »";
        var parametre = new SqlParameter("@id", id);

        switch (nom)
        {
            case Archiver:
                if (archive is not null) return IssueGeste.Refuser(DejaArchive);
                await geste.EcrireAsync("UPDATE commun.WIKI_ARTICLE SET WART_DATE_ARCHIVAGE = @le WHERE WART_ID_ARTICLE = @id", ct,
                    parametre, new SqlParameter("@le", geste.Maintenant));
                return IssueGeste.Ecrit($"Article « {titre} » archivé.", [ids[0]],
                    new TraceGeste("reglage", objet, ids[0], "a modifie", new { Archive = (DateTime?)null }, new { Archive = geste.Maintenant }));

            case RemettreEnVigueur:
                if (archive is null) return IssueGeste.Refuser(EnVigueur);
                await geste.EcrireAsync("UPDATE commun.WIKI_ARTICLE SET WART_DATE_ARCHIVAGE = NULL WHERE WART_ID_ARTICLE = @id", ct, parametre);
                return IssueGeste.Ecrit($"Article « {titre} » remis en vigueur.", [ids[0]],
                    new TraceGeste("reglage", objet, ids[0], "a modifie", new { Archive = archive }, new { Archive = (DateTime?)null }));

            default:
                if (archive is null) return IssueGeste.Refuser(EnVigueur);
                if (verrou is { } utilisateur) return IssueGeste.Refuser(Verrouille(utilisateur));
                var categories = await geste.EcrireAsync("DELETE FROM commun.WIKI_ARTICLE_CATEGORIE WHERE WARTC_ID_ARTICLE = @id", ct, new SqlParameter("@id", id));
                var fichiers = await geste.EcrireAsync("DELETE FROM commun.WIKI_ARTICLE_FILE WHERE WARTF_ID_ARTICLE = @id", ct, new SqlParameter("@id", id));
                await geste.EcrireAsync("DELETE FROM commun.WIKI_ARTICLE WHERE WART_ID_ARTICLE = @id", ct, parametre);
                return IssueGeste.Ecrit($"Article « {titre} » supprimé.", [ids[0]],
                    new TraceGeste("reglage", objet, ids[0], "a supprime",
                        new { Titre = titre, Archive = archive, Categories = categories, Fichiers = fichiers }, null));
        }
    }
}
