using Microsoft.Data.SqlClient;
using RigV3.Contrats.EcransMain;
using RigV3.Serveur.Recopie;

namespace RigV3.Serveur.Socle.EcransMain;

/// <summary>
/// « Actualités » (PROC_ACTUALITES, web/src/ecrans/EcranActualites.tsx) : les actualités du greffe, lues dans les tables communes de la
/// base du greffe (commun.NEWS_RIG / NEWS_RIG_GREFFE, reprises de COMMUN_RIG) par LectureCommune.ActualitesAsync -- le filtre de
/// NewsRig.GetListeNewsNonObsoleteGreffe(code, date) que l'accueil de RIG v2 applique (FORM_ACCUEIL.cs:2662) : ce que les agents du
/// greffe voient ce jour. Le greffe : celui de la base (LectureCommune.GreffeAsync, commun.Reprise). Lot 5 du plan « Copie de dev de
/// RIG v3 enrichie » (29/11/2026).
///
/// SOURCE (ancien RIG, D:\RigApplication\Source) : RIG\EXE\Accueil\PROC_RigClientNewsRig (le menu « Actualités » de RIG v2,
/// PROC_NEWS) ; sa grille (ETP_RECHERCHE\OPE_RESULTAT.cs:94-195) et la règle du bouton « Modifier » (_SelectionChanged :265-311) :
///   - une version obsolète ne se modifie pas (la lecture n'en rend aucune) ;
///   - un agent de greffe : ni LETTRE_RIG ni livraison (« géré uniquement par Amitel »), et seulement une actualité liée à son SEUL
///     greffe (NEWS_RIG_GREFFE) -- sinon « appartient à un autre greffe » ;
///   - un agent d'Amitel : LETTRE_RIG et livraisons toujours ; une autre actualité, pas si elle appartient à un greffe (IsFromGreffe :
///     liée à un seul greffe d'exploitation, NewsRig.cs:73-75 -- la V3 n'a pas la liste des greffes d'exploitation de RIG v2 : elle
///     tient pour d'exploitation tout greffe lié).
/// NON REPRIS (nommé) : les critères de la recherche de PROC_NEWS (type, état, dates, greffes : OPE_RECHERCHE.cs:85-122) -- l'écran V3
/// montre la liste publiée de l'accueil, actives et à date ; la liste « Amitel » de toutes les actualités (GetListeNewsNonObsoleteAmitel).
/// </summary>
public static class LectureActualitesGreffe
{
    /// <summary>Les types qu'un greffe saisit (TypeNewsRig.ListeTypeNewsGreffe, TypeNewsRig.cs:37-41).</summary>
    public static readonly string[] TypesGreffe = ["INCIDENT", "INFO", "ALERTE"];

    /// <summary>Les types qu'Amitel saisit (TypeNewsRig.ListeTypeNewsAmitel, :42-49).</summary>
    public static readonly string[] TypesAmitel = ["LETTRE_RIG", "INCIDENT", "INFO", "ALERTE", "LIVRAISON", "LIVRAISON_ANNONCE"];

    /// <summary>Une livraison (NewsRig.IsTypeLivraison, :78-82) : modifiée sur place, sans nouvelle version.</summary>
    public static bool EstLivraison(string? type) => type is "LIVRAISON" or "LIVRAISON_ANNONCE";

    /// <summary>Les actualités du greffe de <paramref name="baseGreffe"/> au jour <paramref name="aujourdhui"/>, vues par un agent
    /// d'Amitel ou non (<paramref name="estAmitel"/>).</summary>
    public static async Task<ActualitesLues> LireAsync(SqlConnection baseGreffe, DateTime aujourdhui, bool estAmitel, CancellationToken ct)
    {
        var types = estAmitel ? TypesAmitel : TypesGreffe;
        var greffe = await LectureCommune.GreffeAsync(baseGreffe, ct);
        if (greffe is null) return new ActualitesLues(null, [], types);
        var lignes = new List<ActualiteLue>();
        foreach (var n in await LectureCommune.ActualitesAsync(baseGreffe, greffe, aujourdhui, ct))
        {
            var id = n.Entier("NEWSR_ID_NEWS_RIG")!.Value;
            var greffes = (await LectureCommune.GreffesActualiteAsync(baseGreffe, id, ct))
                .Select(g => g.Texte("NEWSR_CODE_GREFFE") ?? "").ToArray();
            var type = n.Texte("NEWSR_TYPE_NEWS") ?? "";
            var pourquoi = PourquoiNonModifiable(type, greffes, greffe, estAmitel);
            lignes.Add(new ActualiteLue(id, n.Entier("NEWSR_ID_NEWS_ORIGINE"), n.Texte("NEWSR_ORIGINE_NEWS") ?? "", type,
                n.Date("NEWSR_DATE_CREATION")!.Value, n.Texte("NEWSR_NOM_AUTEUR_CREATION") ?? "", n.Date("NEWSR_DATE_DEBUT")!.Value,
                n.Date("NEWSR_DATE_FIN"), n.Vrai("NEWSR_ACTIF"), n.Texte("NEWSR_TITRE") ?? "", n.Texte("NEWSR_DESCRIPTION") ?? "",
                n.Texte("NEWSR_LIEN") ?? "", greffes, pourquoi is null, pourquoi ?? ""));
        }
        return new ActualitesLues(greffe, [.. lignes], types);
    }

    /// <summary>
    /// Pourquoi l'agent ne peut pas modifier cette actualité, au mot de RIG v2 (OPE_RESULTAT.cs:276-305) ; null s'il le peut.
    /// <paramref name="greffes"/> : ses greffes (NEWS_RIG_GREFFE) ; <paramref name="greffeAgent"/> : le greffe de l'agent (Common.CodeGreffeRig).
    /// </summary>
    public static string? PourquoiNonModifiable(string type, IReadOnlyList<string> greffes, string greffeAgent, bool estAmitel)
    {
        var amitelSeul = type == "LETTRE_RIG" || EstLivraison(type);
        if (estAmitel)
            return amitelSeul || greffes.Count != 1 ? null : "Vous ne pouvez pas modifier une actualité appartenant à un greffe.";
        if (amitelSeul) return "Vous ne pouvez pas modifier ce type d'actualité car géré uniquement par Amitel.";
        return greffes.Count == 1 && greffes[0] == greffeAgent ? null
            : "Vous ne pouvez pas modifier une actualité car celle-ci appartient à un autre greffe.";
    }
}
