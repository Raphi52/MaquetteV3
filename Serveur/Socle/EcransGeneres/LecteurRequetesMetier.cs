using System.Globalization;
using Microsoft.Data.SqlClient;
using RigV3.Contrats.EcransGeneres;
using RigV3.Serveur.Recopie;

namespace RigV3.Serveur.Socle.EcransGeneres;

/// <summary>
/// « Requêtes métier » (PROC_REQUETES, forme Etat) : le catalogue des requetes preparees que le greffe voit, lu dans la table REQUETE de
/// COMMUN_RIG reprise au schema commun de la base du greffe (Base\migrations\REC-001_base-commune.sql, lot 3 du plan « Copie de dev de
/// RIG v3 enrichie »). Mode d'emploi : LecteurEcran.cs ; le geste « Exécuter » : EcrivainRequetesMetier.cs. Lot 4 du meme plan, 29/11/2026.
///
/// SOURCE (ancien RIG) : D:\RigApplication\Source\RIG\DLL\Processus\PROC_REQUETES\OPE_REQUETE.cs, _DoChargerRequetes (:285-303) :
///   - un agent du greffe (pas d'Amitel) voit les requetes de son greffe, ACTIVES seules : Requete.GetRequetes(CodeGreffe, true) ;
///   - avec un DOMAINE choisi, Requete.GetRequetesByDomaine(domaine, CodeGreffe), qui ne filtre PAS les desactivees (la V2 les montre alors
///     avec « (🚫) ») ;
///   - les deux par LectureCommune.RequetesAsync (Serveur\Recopie\LectureCommune.cs : REQ_CODE_GREFFE vide ou qui contient le greffe, tri
///     par nom), le greffe de la base etant celui de la reprise (LectureCommune.GreffeAsync) ;
///   - les criteres d'une requete : REQUETE_CRITERE, par numero d'ordre (LectureCommune.CriteresRequeteAsync) ; un critere de type
///     « Separateur » n'est qu'un trait dans le formulaire (OPE_CRITERES.cs:336-342), pas une valeur ;
///   - la recherche : le nom de la requete (la liste deroulante de la V2 se filtre en tapant son nom) et le domaine. Le catalogue d'un greffe
///     tient en quelques dizaines de requetes : le nom se compare sur les requetes deja filtrees par la base (greffe, actives, domaine).
/// GROUPES (choix de la V3, la V2 n'en a pas) : sans critere -> « Requêtes préparées » ; au moins un critere -> « Requêtes à critères ».
/// ETAT : chaque critere est OBLIGATOIRE dans la V2 (MetierObligatoire, OPE_CRITERES.cs:243, :260, :282, :307, :326) et pre-rempli par sa
/// valeur par defaut (REQCRIT_DEFAULT_VALUE, :246-247, :262-263, :284, :309, :328) : tous les criteres ont une valeur par defaut (ou aucun
/// critere) -> Validee « Prête à exécuter » ; un critere sans valeur par defaut -> AFaire « Critères à saisir ». En cours n'existe pas : une
/// requete s'execute d'un clic.
/// NON REPRIS (nommes a l'ecran, dans le descripteur) : ce qu'un agent d'Amitel voit en plus (toutes les requetes, desactivees comprises,
/// OPE_REQUETE.cs:301-303, et leur liste de greffes « ultVisibilityGreffes ») -- la liste ne connait pas l'agent qui la lit ; les FAVORIS
/// (parametres utilisateur « ProcRequetes_Fav_NN », :116-160).
/// </summary>
internal sealed class LecteurRequetesMetier : IRechercheEcran
{
    public string Procedure => "PROC_REQUETES";

    internal const string Preparees = "Requêtes préparées", ACriteres = "Requêtes à critères";
    internal const string CritereRequete = "Requête", CritereDomaine = "Domaine";

    public IReadOnlyCollection<string> Criteres { get; } = [CritereRequete, CritereDomaine];

    public Task<LignesLues> LireAsync(SqlConnection baseGreffe, DateTime aujourdhui, int plafond, CancellationToken ct)
        => Lire(baseGreffe, null, null, plafond, ct);

    public Task<LignesLues> ChercherAsync(SqlConnection baseGreffe, RechercheEcran recherche, DateTime aujourdhui, int plafond, CancellationToken ct)
        => Lire(baseGreffe, recherche.Critere(CritereRequete) ?? (string.IsNullOrWhiteSpace(recherche.Texte) ? null : recherche.Texte.Trim()),
                recherche.Critere(CritereDomaine), plafond, ct);

    private static async Task<LignesLues> Lire(SqlConnection baseGreffe, string? nom, string? domaine, int plafond, CancellationToken ct)
    {
        var greffe = await LectureCommune.GreffeAsync(baseGreffe, ct);
        var requetes = (await LectureCommune.RequetesAsync(baseGreffe, greffe, activesSeules: domaine is null, domaine, ct))
            .Where(r => nom is null || (r.Texte("REQ_NOM") ?? "").Contains(nom, StringComparison.CurrentCultureIgnoreCase)
                        || r.Entier("REQ_ID_REQ")?.ToString(CultureInfo.InvariantCulture) == nom)
            .ToList();
        var lignes = new List<LigneLue>();
        foreach (var r in requetes.Take(plafond))
        {
            var id = r.Entier("REQ_ID_REQ")!.Value;
            var criteres = (await LectureCommune.CriteresRequeteAsync(baseGreffe, id, ct)).Where(EstUneValeur).ToList();
            lignes.Add(Ligne(r, criteres));
        }
        return new LignesLues(lignes, requetes.Count);
    }

    /// <summary>Un critere qui porte une valeur (pas un « Separateur », OPE_CRITERES.cs:336-342).</summary>
    internal static bool EstUneValeur(LigneCommune critere)
        => !string.Equals(critere.Texte("REQCRIT_TYPE_DATA")?.Trim(), "Separateur", StringComparison.OrdinalIgnoreCase);

    /// <summary>La valeur par defaut d'un critere est posee (REQCRIT_DEFAULT_VALUE non vide) : le formulaire de la V2 l'affiche deja.</summary>
    internal static bool AUnDefaut(LigneCommune critere) => !string.IsNullOrWhiteSpace(critere.Texte("REQCRIT_DEFAULT_VALUE"));

    private static LigneLue Ligne(LigneCommune r, IReadOnlyList<LigneCommune> criteres)
    {
        var nom = r.Texte("REQ_NOM")?.Trim() ?? "";
        var domaine = r.Texte("REQ_DOMAINE")?.Trim() ?? "";
        var libelles = string.Join(", ", criteres.Select(c => c.Texte("REQCRIT_LIBELLE")?.Trim()));
        var pret = criteres.All(AUnDefaut);
        var precisions = FormeLigne.Joindre(
            domaine.Length > 0 ? $"domaine {domaine}" : "sans domaine",
            criteres.Count == 0 ? "sans critère" : $"{criteres.Count} critère{(criteres.Count > 1 ? "s" : "")} : {libelles}",
            r.Vrai("REQ_DESACTIVEE") ? "désactivée" : null);
        return new LigneLue(nom, precisions, criteres.Count == 0 ? Preparees : ACriteres, pret ? "Validee" : "AFaire", [])
        {
            Id = r.Entier("REQ_ID_REQ")!.Value.ToString(CultureInfo.InvariantCulture),
            Valeurs = [nom, domaine, libelles, r.Texte("REQ_DESCRIPTION")?.Trim() ?? ""],
        };
    }
}
