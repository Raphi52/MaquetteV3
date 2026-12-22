using System.Globalization;
using System.Text.Json;
using Microsoft.Data.SqlClient;
using RigV3.Contrats.EcransGeneres;
using RigV3.Contrats.Socle;
using RigV3.Serveur.Recopie;
using RigV3.Serveur.Socle.Greffes;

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
/// L'AGENT QUI LIT (ILectureDeLAgent, lot 16 du plan-0b5d53ce, 04/12/2026) :
///   - un agent d'Amitel voit toutes les requetes, desactivees comprises, de tous les greffes (Requete.GetRequetes(null, false) et
///     GetRequetesByDomaine(domaine, null), OPE_REQUETE.cs:299-303), avec la liste des greffes de chacune (ultVisibilityGreffes) ;
///   - SES FAVORIS : sa preference FavorisRequetes (soc.Preference ; _DoChargerFavoris, :115-126), dans leur ordre. Une requete favorite porte « (★) » apres son nom
///     (_DoChargerRequetes, :307-310) ; le critere « Favoris » = Oui montre ses seuls favoris, « ★ » et le libelle garde, dans leur ordre,
///     sans les requetes desactivees pour un agent du greffe (« Afficher vos requêtes favorites », _LoadFavoris, :127-140).
///   Les favoris s'ajoutent et se retirent par EcrivainRequetesMetier.
/// fix-ok: extension, pas un correctif (lot 16, 04/12/2026) -- cause mesuree du manque : la route des lignes (ModuleEcransGeneres.cs:32-53
/// avant ce lot) n'avait ni HttpContext ni ServiceDroits, un lecteur ne pouvait donc pas savoir quel agent lit ; RIG_DEV n'a aucun
/// « ProcRequetes_Fav_ » (lu le 04/12/2026), la forme vient du code de RIG v2 (OPE_REQUETE.cs:141-159, ParametreUtilisateur.cs:62-68).
/// </summary>
internal sealed class LecteurRequetesMetier : IRechercheEcran, ILectureDeLAgent
{
    public string Procedure => "PROC_REQUETES";

    internal const string Preparees = "Requêtes préparées", ACriteres = "Requêtes à critères";
    internal const string CritereRequete = "Requête", CritereDomaine = "Domaine", CritereFavoris = "Favoris";

    /// <summary>_PUCE_FAVORIS et _PUCE_DESACTIVEE (OPE_REQUETE.cs:15-16).</summary>
    internal const string PuceFavori = "★", PuceDesactivee = "🚫";

    /// <summary>Le prefixe des favoris d'un agent dans PARAMETRE_UTILISATEUR (OPE_REQUETE.cs:118, :156).</summary>

    public IReadOnlyCollection<string> Criteres { get; } = [CritereRequete, CritereDomaine, CritereFavoris];

    public Task<LignesLues> LireAsync(SqlConnection baseGreffe, DateTime aujourdhui, int plafond, CancellationToken ct)
        => Lire(baseGreffe, null, null, Lecteur.DuGreffe, plafond, ct);

    public Task<LignesLues> ChercherAsync(SqlConnection baseGreffe, RechercheEcran recherche, DateTime aujourdhui, int plafond, CancellationToken ct)
        => Lire(baseGreffe, Nom(recherche), recherche.Critere(CritereDomaine), Lecteur.DuGreffe, plafond, ct);

    public async Task<LignesLues> LireAsync(SqlConnection baseGreffe, Comptes.Appelant agent, RechercheEcran recherche, DateTime aujourdhui,
                                            int plafond, CancellationToken ct)
    {
        var lecteur = new Lecteur(agent.EstAmitel, await FavorisAsync(baseGreffe, agent.CompteWindows, ct),
                                  string.Equals(recherche.Critere(CritereFavoris)?.Trim(), "Oui", StringComparison.OrdinalIgnoreCase));
        return await Lire(baseGreffe, Nom(recherche), recherche.Critere(CritereDomaine), lecteur, plafond, ct);
    }

    /// <summary>Ce que la liste sait de l'agent : d'Amitel ou non, ses favoris (id, libelle garde, dans leur ordre), et s'il ne veut qu'eux.</summary>
    private sealed record Lecteur(bool Amitel, IReadOnlyList<(int Id, string Libelle)> Favoris, bool SeulementFavoris)
    {
        public static readonly Lecteur DuGreffe = new(false, [], false);
    }

    private static string? Nom(RechercheEcran recherche)
        => recherche.Critere(CritereRequete) ?? (string.IsNullOrWhiteSpace(recherche.Texte) ? null : recherche.Texte.Trim());

    /// <summary>
    /// Les favoris de l'agent (_DoChargerFavoris, OPE_REQUETE.cs:115-126), dans leur ordre : sa preference <see cref="NomsPreferences.FavorisRequetes"/>, une
    /// liste JSON la ou RIG v2 avait un parametre « ProcRequetes_Fav_NN » par favori. Une requete citee deux fois ne compte qu'une fois.
    /// </summary>
    internal static async Task<IReadOnlyList<(int Id, string Libelle)>> FavorisAsync(SqlConnection baseGreffe, string compte, CancellationToken ct)
    {
        await using var r = await LectureV2.LireAsync(baseGreffe, """
            SELECT p.Valeur FROM soc.Preference AS p JOIN soc.Compte AS c ON c.Id = p.IdCompte WHERE c.CompteWindows = @c AND p.Nom = @nom
            """, ct, new SqlParameter("@c", compte), new SqlParameter("@nom", NomsPreferences.FavorisRequetes));
        return await r.ReadAsync(ct) ? Favoris(r.GetString(0)) : [];
    }

    /// <summary>La valeur de la preference, lue et ecrite : <see cref="FavoriRequete"/>, en JSON aux noms de l'ecran (« id », « libelle »).</summary>
    internal static IReadOnlyList<(int Id, string Libelle)> Favoris(string valeur)
        => [.. (JsonSerializer.Deserialize<FavoriRequete[]>(valeur, JsonSerializerOptions.Web) ?? []).DistinctBy(f => f.Id).Select(f => (f.Id, f.Libelle))];

    internal static string EnJson(IEnumerable<(int Id, string Libelle)> favoris)
    {
        return JsonSerializer.Serialize(favoris.Select(f => new FavoriRequete(f.Id, f.Libelle)), JsonSerializerOptions.Web);
    }

    private static async Task<LignesLues> Lire(SqlConnection baseGreffe, string? nom, string? domaine, Lecteur lecteur, int plafond,
                                               CancellationToken ct)
    {
        // Un agent d'Amitel : tous les greffes, desactivees comprises (OPE_REQUETE.cs:299-303) ; un agent du greffe : son greffe, actives
        // seules sauf par un domaine.
        var greffe = lecteur.Amitel ? null : await LectureCommune.GreffeAsync(baseGreffe, ct);
        var catalogue = await LectureCommune.RequetesAsync(baseGreffe, greffe, activesSeules: domaine is null && !lecteur.Amitel, domaine, ct);
        List<(LigneCommune Requete, string? Favori)> retenues;
        if (lecteur.SeulementFavoris)
        {
            // _LoadFavoris (:127-140) : les favoris dans leur ordre, chacun une requete du catalogue (Requete.GetRequete), sans les
            // desactivees pour un agent du greffe.
            var parId = (await LectureCommune.RequetesAsync(baseGreffe, null, false, domaine, ct)).ToDictionary(r => r.Entier("REQ_ID_REQ")!.Value);
            retenues = [.. lecteur.Favoris
                .Where(f => parId.ContainsKey(f.Id) && (lecteur.Amitel || !parId[f.Id].Vrai("REQ_DESACTIVEE")))
                .Select(f => (parId[f.Id], (string?)f.Libelle))];
        }
        else
            retenues = [.. catalogue.Select(r => (r, lecteur.Favoris.Any(f => f.Id == r.Entier("REQ_ID_REQ")) ? (string?)"" : null))];
        var liste = retenues
            .Where(x => nom is null || (x.Requete.Texte("REQ_NOM") ?? "").Contains(nom, StringComparison.CurrentCultureIgnoreCase)
                        || x.Requete.Entier("REQ_ID_REQ")?.ToString(CultureInfo.InvariantCulture) == nom)
            .ToList();
        var lignes = new List<LigneLue>();
        foreach (var (r, favori) in liste.Take(plafond))
        {
            var id = r.Entier("REQ_ID_REQ")!.Value;
            var criteres = (await LectureCommune.CriteresRequeteAsync(baseGreffe, id, ct)).Where(EstUneValeur).ToList();
            lignes.Add(Ligne(r, criteres, favori, lecteur.Amitel));
        }
        return new LignesLues(lignes, liste.Count);
    }

    /// <summary>Un critere qui porte une valeur (pas un « Separateur », OPE_CRITERES.cs:336-342).</summary>
    internal static bool EstUneValeur(LigneCommune critere)
        => !string.Equals(critere.Texte("REQCRIT_TYPE_DATA")?.Trim(), "Separateur", StringComparison.OrdinalIgnoreCase);

    /// <summary>La valeur par defaut d'un critere est posee (REQCRIT_DEFAULT_VALUE non vide) : le formulaire de la V2 l'affiche deja.</summary>
    internal static bool AUnDefaut(LigneCommune critere) => !string.IsNullOrWhiteSpace(critere.Texte("REQCRIT_DEFAULT_VALUE"));

    /// <summary>Une requete a l'ecran. <paramref name="favori"/> : null hors des favoris ; vide, favorite dans la liste (« nom (★) »,
    /// :307-310) ; sinon le libelle garde du favori, « ★libellé » parmi les seuls favoris, « 🚫 » devant si desactivee (:131-134). Un agent
    /// d'Amitel voit aussi les greffes de la requete (ultVisibilityGreffes).</summary>
    private static LigneLue Ligne(LigneCommune r, IReadOnlyList<LigneCommune> criteres, string? favori, bool amitel)
    {
        var nom = r.Texte("REQ_NOM")?.Trim() ?? "";
        var desactivee = r.Vrai("REQ_DESACTIVEE");
        var affiche = favori switch
        {
            null => nom,
            "" => $"{nom} ({PuceFavori})",
            _ => (desactivee ? PuceDesactivee : "") + PuceFavori + favori,
        };
        var greffes = r.Texte("REQ_CODE_GREFFE")?.Trim();
        var domaine = r.Texte("REQ_DOMAINE")?.Trim() ?? "";
        var libelles = string.Join(", ", criteres.Select(c => c.Texte("REQCRIT_LIBELLE")?.Trim()));
        var pret = criteres.All(AUnDefaut);
        var precisions = FormeLigne.Joindre(
            domaine.Length > 0 ? $"domaine {domaine}" : "sans domaine",
            criteres.Count == 0 ? "sans critère" : $"{criteres.Count} critère{(criteres.Count > 1 ? "s" : "")} : {libelles}",
            desactivee ? "désactivée" : null,
            favori is null ? null : "favorite",
            amitel ? $"greffes : {(string.IsNullOrEmpty(greffes) ? "tous" : greffes)}" : null);
        return new LigneLue(nom, precisions, criteres.Count == 0 ? Preparees : ACriteres, pret ? "Validee" : "AFaire", [])
        {
            Id = r.Entier("REQ_ID_REQ")!.Value.ToString(CultureInfo.InvariantCulture),
            Valeurs = [affiche, domaine, libelles, r.Texte("REQ_DESCRIPTION")?.Trim() ?? ""],
        };
    }
}
