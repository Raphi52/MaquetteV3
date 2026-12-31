namespace RigV3.Contrats.EcransGeneres;

// Les lignes d'un ECRAN GENERE lues dans la base du greffe (plan « ecrans retrouves branches sur la base », lot 1,
// 24/11/2026). L'ecran est decrit par un descripteur (Pont/EcransGeneres/) ; ses lignes viennent du lecteur de SA
// procedure, cote serveur (Serveur/Socle/EcransGeneres/, un fichier par procedure : mode d'emploi en tete de
// LecteurEcran.cs). L'ecran les recoit par Pont/EcranGenere.cs.
//
// Depuis le socle fonctionnel (plan « RIG v3 100 % fonctionnel », lot 2, 26/11/2026) la meme adresse CHERCHE par criteres
// (texte et criteres de la fiche RIG v2, en parametres d'adresse), une fiche se lit en entier (FicheEcran.cs) et les
// gestes s'ecrivent (GesteEcran.cs).

/// <summary>
/// Les adresses d'un ecran genere. {greffe} = le code du greffe ouvert : l'agent y est juge dans la base V3 de CE
/// greffe, qui est aussi la base lue et ecrite (401 sans session, 403 compte refuse, 404 greffe inconnu, 503 base muette,
/// sans repli). {procedure} = le code de la procedure du menu (« PROC_DCA »).
/// </summary>
public static class RoutesEcransGeneres
{
    /// <summary>GET : les lignes de la procedure (<see cref="LignesEcran"/>). Parametres d'adresse facultatifs :
    /// <see cref="ParamTexte"/> (le champ de recherche) et <see cref="ParamCritere"/>, repete, « Libelle=valeur » (un critere
    /// de la fiche RIG v2, au libelle du descripteur).</summary>
    public const string Lignes = "/ecrans-generes/{greffe}/{procedure}/lignes";

    /// <summary>GET : UNE fiche de la procedure (<see cref="FicheEcran"/>), {id} = <see cref="LigneLue.Id"/>. 404 : la
    /// procedure ne lit pas de fiche, ou rien ne porte cet identifiant.</summary>
    public const string Fiche = "/ecrans-generes/{greffe}/{procedure}/fiches/{id}";

    /// <summary>GET : ce qui est inscrit au dossier d'une saisie et ses listes de codes (<see cref="ChoixEcran"/>). Parametres d'adresse facultatifs : « demande » (son numero) et « dossier »
    /// (le numero de gestion). 404 : la procedure n'en a pas.</summary>
    public const string Choix = "/ecrans-generes/{greffe}/{procedure}/choix";

    /// <summary>L'adresse des choix de la procedure, pour la demande et le dossier saisis.</summary>
    public static string ChoixPour(string greffe, string procedure, string? demande, string? dossier)
        => $"{Remplir(Choix, greffe, procedure)}?demande={Uri.EscapeDataString(demande ?? "")}&dossier={Uri.EscapeDataString(dossier ?? "")}";

    /// <summary>POST <see cref="GesteEcran"/> : un geste, ecrit dans la base du greffe en une transaction
    /// (<see cref="ResultatGeste"/>). 200 fait ou sans ecrivain (Demonstration), 422 refuse par un controle de RIG v2
    /// (rien n'est ecrit).</summary>
    public const string Gestes = "/ecrans-generes/{greffe}/{procedure}/gestes";

    /// <summary>POST <see cref="LotGestes"/> : le meme geste sur chaque ligne d'un lot, chacune dans sa transaction (<see cref="ResultatLot"/>,
    /// une ligne par ligne). 200 meme si des lignes sont refusees (chacune dit le sien) ; 400 : un lot vide, plus de
    /// <see cref="LotGestes.Plafond"/> lignes ou deux lignes de meme repere, rien n'est joue.</summary>
    public const string Lots = "/ecrans-generes/{greffe}/{procedure}/lots";

    /// <summary>GET : les editions de la demande {id} (<see cref="EditionGeste"/>[], le tableau des editions de RIG v2 d'une demande deja
    /// validee). Lot 5 du plan-0b5d53ce.</summary>
    public const string EditionsDemande = "/ecrans-generes/{greffe}/demandes/{id}/editions";

    /// <summary>GET : le document produit de l'edition {id} (<see cref="DocumentEdition"/>) ; 404 si l'edition n'existe pas. Lot 5 du
    /// plan-0b5d53ce. Un document que la V3 fabrique y est range en GED au premier appel (lot 5 du plan-e7d4ca9f).
    /// POST : la minute REDA que le Word du poste a assemblee (<see cref="DocumentEdition"/>), rangee en GED et liee a l'edition ; rend le
    /// document range, 400 avec le motif sinon.</summary>
    public const string DocumentEdition = "/ecrans-generes/{greffe}/editions/{id}/document";

    /// <summary>GET : le fichier de la piece numerisee {guid} (<see cref="DocumentEdition"/>), lu dans la GED de la base V3 ou la reprise
    /// des pieces numerisees de RIG v2 l'a copie ; 404 si elle n'y est pas. Lot 1 du plan-e7d4ca9f.</summary>
    public const string DocumentNumerisee = "/ecrans-generes/{greffe}/pieces-numerisees/{guid}/document";

    /// <summary>L'adresse du fichier de la piece numerisee <paramref name="guid"/>.</summary>
    public static string DocumentNumeriseePour(string greffe, Guid guid)
        => DocumentNumerisee.Replace("{greffe}", Uri.EscapeDataString(greffe)).Replace("{guid}", guid.ToString("D"));

    /// <summary>Le document que la demande <c>{demande}</c> a recu au coffre-fort du greffe (PROC_DCOFFRE), lu dans la GED de la base V3.</summary>
    public const string DocumentCoffre = "/ecrans-generes/{greffe}/coffre-fort/{demande}/document";

    public static string DocumentCoffrePour(string greffe, string demande)
        => DocumentCoffre.Replace("{greffe}", Uri.EscapeDataString(greffe)).Replace("{demande}", Uri.EscapeDataString(demande));

    public const string PieceLrar = "/ecrans-generes/{greffe}/retours-demat/{id}/pieces/{nature}";

    public static string PieceLrarPour(string greffe, string id, string nature)
        => PieceLrar.Replace("{greffe}", Uri.EscapeDataString(greffe)).Replace("{id}", Uri.EscapeDataString(id))
                    .Replace("{nature}", Uri.EscapeDataString(nature));

    /// <summary>L'adresse des editions de la demande <paramref name="id"/>.</summary>
    public static string EditionsDemandePour(string greffe, int id)
        => EditionsDemande.Replace("{greffe}", Uri.EscapeDataString(greffe)).Replace("{id}", id.ToString(System.Globalization.CultureInfo.InvariantCulture));

    /// <summary>L'adresse du document produit de l'edition <paramref name="id"/>.</summary>
    public static string DocumentEditionPour(string greffe, int id)
        => DocumentEdition.Replace("{greffe}", Uri.EscapeDataString(greffe)).Replace("{id}", id.ToString(System.Globalization.CultureInfo.InvariantCulture));

    /// <summary>Le nom du parametre d'adresse du champ de recherche.</summary>
    public const string ParamTexte = "texte";

    /// <summary>Le nom du parametre d'adresse d'un critere, repete : « Libelle=valeur ».</summary>
    public const string ParamCritere = "critere";

    /// <summary>L'adresse des lignes du greffe <paramref name="greffe"/> et de la procedure <paramref name="procedure"/>,
    /// cherchees par <paramref name="recherche"/> s'il y en a une.</summary>
    public static string Pour(string greffe, string procedure, RechercheEcran? recherche = null)
    {
        var adresse = Remplir(Lignes, greffe, procedure);
        if (recherche is null || recherche.Vide) return adresse;
        var parametres = new List<string>();
        if (!string.IsNullOrWhiteSpace(recherche.Texte)) parametres.Add($"{ParamTexte}={Uri.EscapeDataString(recherche.Texte.Trim())}");
        foreach (var (libelle, valeur) in recherche.Criteres.Where(c => !string.IsNullOrWhiteSpace(c.Value)).OrderBy(c => c.Key, StringComparer.Ordinal))
            parametres.Add($"{ParamCritere}={Uri.EscapeDataString($"{libelle}={valeur.Trim()}")}");
        return $"{adresse}?{string.Join("&", parametres)}";
    }

    /// <summary>L'adresse de la fiche <paramref name="id"/>.</summary>
    public static string FichePour(string greffe, string procedure, string id)
        => Remplir(Fiche, greffe, procedure).Replace("{id}", Uri.EscapeDataString(id));

    /// <summary>L'adresse des gestes de la procedure.</summary>
    public static string GestesPour(string greffe, string procedure) => Remplir(Gestes, greffe, procedure);

    /// <summary>L'adresse des gestes par lot de la procedure.</summary>
    public static string LotsPour(string greffe, string procedure) => Remplir(Lots, greffe, procedure);

    private static string Remplir(string route, string greffe, string procedure)
        => route.Replace("{greffe}", Uri.EscapeDataString(greffe)).Replace("{procedure}", Uri.EscapeDataString(procedure));
}

/// <summary>Une recherche : le texte du champ de recherche et les criteres remplis (au libelle du descripteur).</summary>
public sealed record RechercheEcran(string? Texte, IReadOnlyDictionary<string, string> Criteres)
{
    /// <summary>Aucun texte, aucun critere rempli : la liste de travail sans filtre.</summary>
    public bool Vide => string.IsNullOrWhiteSpace(Texte) && Criteres.Values.All(string.IsNullOrWhiteSpace);

    /// <summary>La valeur du critere <paramref name="libelle"/>, sans blancs ; null s'il n'est pas rempli.</summary>
    public string? Critere(string libelle)
        => Criteres.TryGetValue(libelle, out var v) && !string.IsNullOrWhiteSpace(v) ? v.Trim() : null;

    /// <summary>La recherche des parametres d'adresse (<see cref="RoutesEcransGeneres.ParamTexte"/>,
    /// <see cref="RoutesEcransGeneres.ParamCritere"/> « Libelle=valeur »). Un critere sans « = » est ignore.</summary>
    public static RechercheEcran Lire(string? texte, IEnumerable<string>? criteres)
    {
        var parLibelle = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var c in criteres ?? [])
        {
            var i = c.IndexOf('=', StringComparison.Ordinal);
            if (i > 0) parLibelle[c[..i]] = c[(i + 1)..];
        }
        return new RechercheEcran(texte, parLibelle);
    }
}

/// <summary>Une ligne de l'ecran, telle que la mise en page l'affiche (les noms de LigneEcran du descripteur).</summary>
/// <param name="Nom">Ce qui la nomme : la denomination et le SIREN ou le numero de gestion.</param>
/// <param name="Precisions">Ce qui la distingue (exercice, dates, origine...).</param>
/// <param name="Groupe">Un des groupes du descripteur de la procedure, au mot pres.</param>
/// <param name="Etat">Un des etats du descripteur (AFaire, EnCours, Validee, EnAttente, Rejetee...).</param>
/// <param name="Faites">Les rangs des marches deja franchies (a partir de 0), selon la regle de l'etat.</param>
public sealed record LigneLue(string Nom, string Precisions, string Groupe, string Etat, int[] Faites)
{
    /// <summary>Natures des PDF disponibles pour ce retour dématérialisé. Les octets restent au greffe jusqu'au clic.</summary>
    public string[]? PiecesLrar { get; init; }

    /// <summary>L'identifiant de l'objet de la ligne dans la base du greffe (l'id V2 : « 4711 ») : la cle de sa fiche
    /// (<see cref="RoutesEcransGeneres.Fiche"/>) et des gestes qui le visent. Null : la ligne ne s'ouvre pas et ne porte
    /// aucun geste ecrit (un lecteur d'avant le socle fonctionnel).</summary>
    public string? Id { get; init; }

    /// <summary>Les cellules, dans l'ordre des colonnes du descripteur (Referentiel, Etat) ; vide sinon.</summary>
    public string[] Valeurs { get; init; } = [];

    /// <summary>Ce que l'agent doit corriger sur la ligne avant son geste : les erreurs metier que RIG v2 calcule a la lecture de sa liste,
    /// au mot pres (« Pas de juge ; Date prévue vide », SignJudDecision.UpdateErreursMetier) ; null sinon. L'ecran met la ligne en rouge
    /// avec ce message, et elle ne se coche pas (CanSignature, SignJudDecision.cs:345-357). Lot 1 du plan-0b5d53ce (03/12/2026).</summary>
    public string? Erreur { get; init; }

    /// <summary>Ce que la ligne APPORTE a une saisie quand l'agent la coche (mode « Par lot » d'une Saisie, web/src/ecrans/formes/
    /// SaisieParLot.tsx) : par cle « Section › Libelle » (GesteEcran.Cle), au format de saisie -- le numero de gestion « 2026B00601 » et le
    /// SIREN du dossier d'un depot, son origine. Vide : l'ecran lit le numero que la ligne montre. Lot 19 du plan-0b5d53ce (04/12/2026) : le
    /// DCA ne montre que le SIREN, cocher ses dossiers n'apportait pas leur numero de gestion.</summary>
    public IReadOnlyDictionary<string, string> Saisies { get; init; } = new Dictionary<string, string>();

    /// <summary>Le bouton « Validation rapide » d'une ligne ouverte dans la saisie (un DCA reclame) : la cle du champ que l'ecran envoie avec le
    /// geste. Null : pas de bouton. Lot 23 du plan-30d57fd7 (31/12/2026).</summary>
    public string? Rapide { get; init; }

    /// <summary>Les valeurs qu'une saisie de la ligne (DescripteurEcran.SaisiesDeLigne, de type Liste) offre sur CETTE ligne, par libelle : les beneficiaires du dossier d'un signalement de
    /// divergence. Vide : les valeurs du descripteur. Lot 32 du plan-9ec7f16d (25/12/2026).</summary>
    public IReadOnlyDictionary<string, string[]> Choix { get; init; } = new Dictionary<string, string[]>();

    /// <summary>Ce que la ligne donne aux filtres de l'ecran, par colonne (web/src/ecrans/formes/facettes.ts) : sa valeur pour un critere du
    /// descripteur, au libelle pres (sa colonne la montre sous le champ du critere), ou sa <see cref="NatureFiltre"/>. Vide : l'ecran lit ses
    /// natures dans les precisions (les morceaux sans chiffre). Lot 5 du plan-2e5c5f29 (22/12/2026) : la PC et le juge-commissaire d'une
    /// contestation (PROC_ORDOJC) tombaient en « Nature », leurs filtres restaient vides.</summary>
    public IReadOnlyDictionary<string, string> Filtres { get; init; } = new Dictionary<string, string>();

    /// <summary>La colonne « Nature » des <see cref="Filtres"/>.</summary>
    public const string NatureFiltre = "Nature";
}

/// <summary>La reponse de <see cref="RoutesEcransGeneres.Lignes"/>.</summary>
/// <param name="Procedure">Le code demande.</param>
/// <param name="Branchee">Faux : aucun lecteur pour cette procedure (l'ecran garde ses lignes d'exemple).</param>
/// <param name="Lignes">Au plus <see cref="Plafond"/> lignes, dans l'ordre d'affichage.</param>
/// <param name="Total">Le nombre de lignes de la base qui repondent aux filtres (au-dela du plafond compris).</param>
/// <param name="Plafond">Le nombre maximal de lignes rendues.</param>
public sealed record LignesEcran(string Procedure, bool Branchee, LigneLue[] Lignes, int Total, int Plafond)
{
    /// <summary>Vrai : la recherche demandee a ete appliquee DANS la base (le lecteur cherche par criteres) ; l'ecran ne
    /// refiltre pas ces lignes. Faux : lignes sans recherche, l'ecran filtre ce qu'il a.</summary>
    public bool Cherchee { get; init; }

    /// <summary>Vrai : le lecteur de la procedure sait chercher dans la base (IRechercheEcran) ; l'ecran y envoie sa
    /// recherche (<see cref="RoutesEcransGeneres.ParamTexte"/>, <see cref="RoutesEcransGeneres.ParamCritere"/>).</summary>
    public bool Chercheur { get; init; }

    /// <summary>Les criteres du descripteur que ce lecteur applique dans la base (IRechercheEcran.Criteres) ; vide s'il ne cherche pas.
    /// Une file (FormeFile.tsx) ne montre QUE ceux-la : un critere que la base n'applique pas n'y serait qu'un champ sans effet (lot 10
    /// du plan-0b5d53ce, 03/12/2026).</summary>
    public string[] CriteresCherches { get; init; } = [];

    /// <summary>Le total de CHAQUE groupe dans la base, quand le plafond vaut par groupe (des registres distincts) :
    /// <see cref="Total"/> en est la somme. Null : un plafond pour toute la procedure.</summary>
    public Dictionary<string, int>? TotalParGroupe { get; init; }
}
