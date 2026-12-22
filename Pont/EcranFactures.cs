using RigV3.Contrats.EcransMain;

namespace RigV3Desktop.Pont;

/// <summary>La demande RCS d'une affaire, ce qu'une facture en reprend : son numero et l'abrege de son client (colonnes Numero et
/// Client de JeuDemo.Demandes) ; branche sur la base (lot 12), aussi le nom, l'adresse et le solde DU du client de sa facture (le
/// solde de RIG v2 change de signe : positif = ce que le client doit, la convention de l'ecran), le numero de sa facture, SES
/// articles (v2.ARTICLE_UTILISE ; null en demonstration : l'ecran garde son tarif d'exemple), et d'ou vient la demande. Lue dans la
/// base, la synthese de RIG v2 pour le client de sa facture (DemandeDuDossier) : ce qui est deja encaisse sur l'affaire et le TTC de
/// ses autres factures sur l'affaire -- l'ecran en tire « Encaisse » et le reste (null hors base).</summary>
public sealed record DemandeFacturee(string Numero, string Client, string? Nom = null, string? Adresse = null, decimal? Solde = null,
                                     string Mode = LectureEcransMain.Demo, string? Message = null, string Facture = "",
                                     ArticleDeFacture[]? Articles = null, decimal? Encaisse = null, decimal? AutresFactures = null)
{
    public SaisieFacture? Brouillon { get; init; }
}

/// <summary>État de la vue entre deux fenêtres de la même session, jamais transmis au serveur.</summary>
public sealed record SaisieFacture(string Texte, double Montant, string[] Selection, string? Ouverte, string[] Retires, bool Focus);

/// <summary>
/// Pont de l'ecran PROC_FACTURE (web/src/ecrans/EcranFactures.tsx).
///
/// L'ecran lit deux choses : la date du jour, valeur de depart de la date d'encaissement, et -- ouvert depuis la page d'une affaire --
/// la demande de cette affaire. Ses fiches clients, son tarif et ses tiers payeurs etaient declares dans le .razor lui-meme : ils
/// l'ont suivi dans le .tsx (voir web/README.md, « ce qui passe par le pont »).
///
/// BRANCHE SUR LA BASE (plan « RIG v3 100 % fonctionnel », lot 12, 27/11/2026 ; marche du lot 17, Pont/LectureEcranMain.cs) : avec
/// un serveur, la date du jour est celle du poste (RIG v2 : DateTime.Today), et la demande du dossier se lit dans la base du greffe
/// (Serveur/Socle/EcransMain/LectureFactures.cs : la premiere demande du dossier, le client et les articles de sa facture, ou de sa
/// tarification). Sans serveur, la demonstration (JeuDemo), inchangee. En panne : une demande vide qui porte le motif, jamais celle de
/// la demonstration. Avec un serveur, un dossier sans demande, ou l'ecran ouvert depuis l'accueil, rend une demande VIDE en mode
/// « serveur » : la facture vide de RIG v2 (PROC_FACTURE.cs:400-424, CreateEmptyFacture), jamais la demonstration.
/// « Valider » la facture d'une demande tarifée s'ecrit par le serveur (Facturer, lot 12 du plan « RIG v3 complet, mesuré par le banc
/// du parcours complet », 28/11/2026 : EcritureFactures.cs).
/// </summary>
public static class EcranFactures
{
    /// <summary>La date du jour au format d'un &lt;input type="date"&gt; (aaaa-mm-jj) : celle du poste avec un serveur, sinon
    /// JeuDemo.Aujourdhui.</summary>
    [JSInvokable("EcranFactures.DateDuJour")]
    public static string DateDuJour() => DateDuJour(ClientServeur.Actif, DateTime.Today);

    /// <summary>La date de depart : <paramref name="aujourdhui"/> avec un serveur, la date de la demonstration sans.</summary>
    public static string DateDuJour(ClientServeur? serveur, DateTime aujourdhui) =>
        (serveur is null ? JeuDemo.Aujourdhui : aujourdhui).ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture);

    /// <summary>
    /// La demande de l'affaire <paramref name="dossier"/>, null si elle n'en a pas (une affaire purement judiciaire, un dossier de
    /// test) : la facture ouverte pour elle reprend son numero et son client au lieu de ceux de la facture de demonstration. Sans
    /// serveur, meme recherche que l'ouverture d'une affaire par son numero (DossierDeNumero, Pont/PlanTravail.cs) : la premiere
    /// demande portee par ce dossier.
    /// </summary>
    [JSInvokable("EcranFactures.DemandeDe")]
    public static async Task<DemandeFacturee?> DemandeDe(string? dossier)
    {
        var session = Session;
        var greffe = SessionAgent.CodeGreffe;
        var demande = await DemandeDeAsync(ClientServeur.Actif, greffe, dossier);
        if (session is null || !ReferenceEquals(session, Session) || !Saisies.TryGetValue(session, out var saisies)
            || !saisies.TryGetValue(new(greffe, dossier, demande?.Numero ?? "", demande?.Facture ?? ""), out var brouillon))
            return demande;
        return (demande ?? new DemandeFacturee("", "")) with { Brouillon = brouillon };
    }

    // Une nouvelle WebView ne partage pas les états React. L'identité de session, détenue par le poste,
    // cloisonne les fenêtres et libère les brouillons quand l'agent quitte sa session.
    private sealed record Cle(string? Greffe, string? Dossier, string Demande, string Facture);
    private static readonly object Demo = new();
    private static object? Session => ClientServeur.Actif is null ? Demo : SessionAgent.Identite;
    private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<object, Dictionary<Cle, SaisieFacture>> Saisies = new();

    [JSInvokable("EcranFactures.Memoriser")]
    public static void Memoriser(string? dossier, string demande, string facture, SaisieFacture saisie)
    {
        if (Session is not { } session) return;
        Saisies.GetOrCreateValue(session)[new(SessionAgent.CodeGreffe, dossier, demande, facture)] = saisie;
    }

    /// <summary>« Repartir à vide » (web/src/plan/Procedure.tsx) : la saisie mémorisée de cette demande ne revient plus.</summary>
    [JSInvokable("EcranFactures.Oublier")]
    public static void Oublier(string? dossier, string demande, string facture)
    {
        if (Session is { } session && Saisies.TryGetValue(session, out var saisies))
            saisies.Remove(new(SessionAgent.CodeGreffe, dossier, demande, facture));
    }

    /// <summary>
    /// « Valider » la facture de la demande tarifée <paramref name="demande"/> (son numéro, celui de <see cref="DemandeDeAsync"/>) :
    /// numérotée, ses articles rattachés et ses montants, écrits par le serveur (Serveur/Socle/EcransMain/EcritureFactures.cs, plan
    /// « RIG v3 complet, mesuré par le banc du parcours complet », lot 12, 28/11/2026) ; le résultat porte le numéro de la facture (Ids).
    /// Sans serveur : « Démonstration », rien d'écrit.
    /// </summary>
    [JSInvokable("EcranFactures.Facturer")]
    public static Task<RigV3.Contrats.EcransGeneres.ResultatGeste> Facturer(string demande)
        => ValiderFactureAsync(ClientServeur.Actif, SessionAgent.CodeGreffe, demande);

    /// <summary>Le geste sur <paramref name="serveur"/> et le greffe <paramref name="greffe"/>.</summary>
    public static async Task<RigV3.Contrats.EcransGeneres.ResultatGeste> ValiderFactureAsync(ClientServeur? serveur, string? greffe, string demande)
    {
        if (serveur is null || string.IsNullOrWhiteSpace(greffe))
            return new RigV3.Contrats.EcransGeneres.ResultatGeste(false, $"{EcranGenere.Demonstration} : RIG n'est pas branché sur la base d'un greffe.") { SansEcrivain = true };
        return await EcranGenere.EnvoyerGesteAsync(serveur, greffe, RoutesEcransMain.Pour(RoutesFactures.Facturer, greffe),
            new RigV3.Contrats.EcransGeneres.GesteEcran(RigV3.Contrats.EcransGeneres.TypeGeste.Creer, [],
                new Dictionary<string, string> { [RoutesFactures.ChampDemande] = demande?.Trim() ?? "" }));
    }

    /// <summary>La demande du dossier <paramref name="dossier"/> du greffe <paramref name="greffe"/> (null serveur : la demonstration ;
    /// dossier vide, l'ecran ouvert depuis l'accueil).</summary>
    public static async Task<DemandeFacturee?> DemandeDeAsync(ClientServeur? serveur, string? greffe, string? dossier)
    {
        if (string.IsNullOrWhiteSpace(dossier))
        {
            // Depuis l'accueil, RIG v2 ouvre une facture vide sur une nouvelle demande (PROC_FACTURE.cs:400-424) : rien a lire ; le
            // greffe ouvert dit seulement si l'ecran est sur la base (meme regle qu'EcranEncaissements.DepartAsync).
            if (serveur is null) return null;
            return string.IsNullOrWhiteSpace(greffe)
                ? new DemandeFacturee("", "", Mode: "sans-greffe", Message: "Aucun greffe n'est ouvert dans cette session : la facture se lit dans la base du greffe choisi à l'ouverture de RIG.")
                : new DemandeFacturee("", "", Mode: "serveur", Articles: []);
        }
        var lu = await LectureEcransMain.LireAsync(serveur, greffe, "la demande du dossier", (s, g) =>
            s.LireAsync<DemandeDuDossierLue>(RoutesEcransMain.Pour(RoutesFactures.Demande, g).Replace("{dossier}", Uri.EscapeDataString(dossier.Trim()), StringComparison.Ordinal)));
        if (lu.Mode == LectureEcransMain.Demo)
            return JeuDemo.Demandes.FirstOrDefault(d => d.Dossier == dossier) is { } d ? new DemandeFacturee(d.Numero, d.Client) : null;
        if (lu.Valeur is not { } v) return new DemandeFacturee("", "", Mode: lu.Mode, Message: lu.Message, Articles: []);
        return v.Demande is { } x
            ? new DemandeFacturee(x.Numero, x.Abrege, x.Nom, x.Adresse, x.Solde is { } s ? -s : null, lu.Mode, null, x.Facture, x.Articles ?? [],
                                  x.Encaisse, x.AutresFactures)
            : new DemandeFacturee("", "", Mode: lu.Mode, Articles: []);
    }
}
