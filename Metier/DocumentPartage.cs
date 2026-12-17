namespace RigV3Desktop;

/// <summary>
/// Ou en est le document d'une piece lue dans la base d'un greffe (Pont/DossierDuGreffePieces.cs) : son vrai fichier, ou ce qui se dit
/// a sa place. Une piece de la demonstration n'en a pas : son apercu est le texte du jeu.
/// </summary>
/// <param name="Etat">« lecture », « affiche » (<paramref name="Adresse"/>), « externe » (un format que la page n'affiche pas),
/// « web » (publie sur un site), « absent » ou « panne ».</param>
/// <param name="Adresse">L'adresse du fichier que la page affiche ; vide sinon.</param>
/// <param name="Bouton">Le geste qui l'ouvre ailleurs, ou relit ; null s'il n'y en a pas.</param>
public sealed record DocumentPiece(string Etat, string Titre, string Texte, string Adresse = "", string? Bouton = null);

/// <summary>Ce qu'une fenetre detachee affiche : sa piece et ce que le
/// formulaire a renseigne dessus. Un emplacement par fenetre ouverte.</summary>
public sealed class DocumentDetache
{
    public NoeudGed? Piece { get; internal set; }

    public IReadOnlyList<(string Libelle, string Valeur)> Valeurs { get; internal set; }
        = new List<(string, string)>();

    /// <summary>
    /// Les pieces du dossier entre lesquelles CETTE fenetre navigue, rangees comme
    /// l'arbre de la fenetre principale (demande du 03/12/2026 : la fenetre sortie
    /// porte sur le cote la liste des pieces). Vide pour un document recu du serveur
    /// (SOC-013), qui n'a pas de dossier : la fenetre n'affiche alors pas de liste.
    /// </summary>
    public IReadOnlyList<GroupeSommaire> Sommaire { get; private set; } = [];

    /// <summary>Ce que le formulaire porte sur une piece : la session de l'affaire
    /// le calcule au moment ou la fenetre change de piece.</summary>
    private Func<NoeudGed, IReadOnlyList<(string Libelle, string Valeur)>>? _valeursDe;

    /// <summary>Le vrai document d'une piece du greffe ; null sur la demonstration (la session de l'affaire le tient).</summary>
    private Func<NoeudGed, DocumentPiece?>? _documentDe;

    /// <summary>Fait lire le document d'une piece du greffe : sa fenetre est prevenue quand il arrive.</summary>
    private Action<NoeudGed>? _lire;

    /// <summary>Ou en est le document de la piece affichee ; null s'il n'est pas celui d'un greffe.</summary>
    public DocumentPiece? Document => Piece is { } p ? _documentDe?.Invoke(p) : null;

    internal void PoserDocuments(Func<NoeudGed, DocumentPiece?> documentDe, Action<NoeudGed> lire)
    {
        _documentDe = documentDe;
        _lire = lire;
    }

    /// <summary>Les pieces du sommaire, dans l'ordre : leur rang ici est la cle que la page renvoie.</summary>
    public IReadOnlyList<NoeudGed> PiecesDuSommaire()
        => Sommaire.SelectMany(g => g.Pieces).Select(p => p.Piece).ToList();

    internal void PoserSommaire(IReadOnlyList<GroupeSommaire> sommaire,
                                Func<NoeudGed, IReadOnlyList<(string Libelle, string Valeur)>> valeursDe)
    {
        Sommaire = sommaire;
        _valeursDe = valeursDe;
    }

    /// <summary>
    /// La fenetre ouvre la piece de cle <paramref name="cle"/> (son rang dans
    /// <see cref="PiecesDuSommaire"/>). Faux, et rien ne change, pour une cle hors du sommaire.
    /// </summary>
    public bool Choisir(int cle)
    {
        var pieces = PiecesDuSommaire();
        if (cle < 0 || cle >= pieces.Count) return false;
        Piece = pieces[cle];
        Valeurs = _valeursDe?.Invoke(Piece) ?? [];
        _lire?.Invoke(Piece);
        Prevenir();
        return true;
    }

    public event Action? Change;

    internal void Prevenir() => Change?.Invoke();
}

/// <summary>Une piece du sommaire de la fenetre detachee, sous le libelle que l'arbre lui montre
/// (un element renomme garde son nouveau nom).</summary>
public sealed record PieceSommaire(NoeudGed Piece, string Libelle);

/// <summary>Un groupe du sommaire : les pieces d'une rubrique (« Pieces jointes »), ou celles
/// posees directement sous le domaine (<paramref name="Titre"/> vide, « hors rubrique »).</summary>
/// <param name="Teinte">La couleur de la rubrique dans le classeur (1 a 8, --rig-groupe-N) ; 0 hors rubrique.</param>
public sealed record GroupeSommaire(string Domaine, string Titre, IReadOnlyList<PieceSommaire> Pieces, int Teinte = 0);

/// <summary>
/// Passe-plat entre la vue de l'affaire et les FENETRES DETACHEES du document.
///
/// Chaque fenetre porte son propre arbre de composants Blazor : elles ne
/// partagent AUCUN etat de page. Ce service, enregistre une seule fois pour
/// l'application, garde UN EMPLACEMENT PAR FENETRE (clef = rang d'ouverture :
/// 1re fenetre, 2e...) afin que PLUSIEURS documents puissent etre sortis en
/// meme temps -- avant le 14/09/2026 il n'y avait qu'une piece pour tout le
/// monde, donc N fenetres montraient N fois le meme document.
/// </summary>
public sealed class DocumentPartage
{
    private readonly Dictionary<int, DocumentDetache> _emplacements = new();

    /// <summary>L'emplacement de la fenetre de ce rang, cree au besoin.</summary>
    public DocumentDetache Emplacement(int rang)
    {
        if (!_emplacements.TryGetValue(rang, out var e))
        {
            e = new DocumentDetache();
            _emplacements[rang] = e;
        }
        return e;
    }

    /// <summary>Le plus petit rang libre : la 1re fenetre fermee est reprise
    /// avant d'en ouvrir une de plus, sinon la position memorisee du rang 1
    /// ne resservirait jamais.</summary>
    public int RangLibre(IEnumerable<int> occupes)
    {
        var pris = new HashSet<int>(occupes);
        var rang = 1;
        while (pris.Contains(rang)) rang++;
        return rang;
    }

    public void Publier(int rang, NoeudGed? piece, IReadOnlyList<(string Libelle, string Valeur)> valeurs)
    {
        var e = Emplacement(rang);
        e.Piece = piece;
        e.Valeurs = valeurs;
        e.Prevenir();
    }

    /// <summary>Donne a la fenetre de ce rang la liste des pieces entre lesquelles elle navigue.</summary>
    public void PoserSommaire(int rang, IReadOnlyList<GroupeSommaire> sommaire,
                              Func<NoeudGed, IReadOnlyList<(string Libelle, string Valeur)>> valeursDe)
    {
        var e = Emplacement(rang);
        e.PoserSommaire(sommaire, valeursDe);
        e.Prevenir();
    }

    public void Liberer(int rang) => _emplacements.Remove(rang);

    /// <summary>
    /// Le contenu d'une page de l'apercu. La maquette n'a pas de fichier PDF :
    /// le texte de demonstration de la piece est decoupe en pages. Vit ICI
    /// parce que DEUX vues l'affichent : la 3e zone de VDossier et la fenetre
    /// detachee -- une seconde copie aurait derive.
    /// </summary>
    public static string TextePage(NoeudGed n, int feuille)
    {
        if (n.Apercu.Length == 0)
            return n.Libelle + "\n\n(page " + feuille + " - document numerise, " + n.Origine + ")";
        var lignes = n.Apercu.Replace("\r\n", "\n").Split('\n');
        var debut = (feuille - 1) * LignesParPage;
        if (debut >= lignes.Length)
            return "(page " + feuille + " - suite du document)";
        return string.Join("\n", lignes.Skip(debut).Take(LignesParPage));
    }

    /// <summary>Les lignes d'une page de l'apercu texte.</summary>
    public const int LignesParPage = 18;

    /// <summary>Les pages qu'un texte d'apercu occupe : celles que <see cref="TextePage"/> remplit.</summary>
    public static int PagesDuTexte(string apercu)
        => Math.Max(1, (apercu.Replace("\r\n", "\n").Split('\n').Length + LignesParPage - 1) / LignesParPage);
}
