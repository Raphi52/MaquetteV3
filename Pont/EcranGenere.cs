using System.Net.Http;   // HttpRequestException : un projet WPF n'importe pas System.Net.Http d'office.
using System.Text.Json;
using RigV3.Contrats.EcransGeneres;
using RigV3.Contrats.Socle;
using RigV3Desktop.Pont.EcransGeneres;

namespace RigV3Desktop.Pont;

/// <summary>Les lignes que l'ecran genere affiche.</summary>
/// <param name="Mode">« base » : les lignes viennent de la base du greffe ; « exemple » : aucune ligne de la base (sans
/// serveur, sans greffe, ou sans lecteur) ; « erreur » : le serveur n'a pas rendu les lignes, les exemples restent, avec
/// le motif.</param>
/// <param name="Message">Ce que l'ecran dit au-dessus de la liste (motif, plafond atteint) ; null sinon.</param>
/// <param name="Greffe">Le greffe lu ; null sans serveur ou sans greffe.</param>
/// <param name="Lignes">Les lignes, dans l'ordre d'affichage.</param>
/// <param name="Exemples">Les groupes dont les lignes sont des EXEMPLES du descripteur (noms fictifs) : l'ecran les
/// marque « exemple ».</param>
/// <param name="Vides">L'ecran BRANCHE sur la base mais sans aucune ligne (le titre de la procedure) : l'ecran le dit,
/// avec « Aucune ligne dans la base du greffe », au lieu de montrer une liste muette.</param>
public sealed record VueLignesEcran(string Mode, string? Message, string? Greffe, LigneEcran[] Lignes, string[] Exemples, string[] Vides)
{
    /// <summary>Les groupes dont les lignes ont ete CHERCHEES dans la base (la recherche demandee y est appliquee) :
    /// l'ecran ne les refiltre pas. Vide sans recherche, ou quand aucun lecteur ne cherche.</summary>
    public string[] Cherchees { get; init; } = [];

    /// <summary>Vrai : au moins une procedure de l'ecran cherche dans la base ; l'ecran y envoie sa recherche
    /// (EcranGenere.Chercher). Faux : l'ecran filtre les lignes qu'il a.</summary>
    public bool Recherche { get; init; }

    /// <summary>Les criteres du descripteur que la base applique (LignesEcran.CriteresCherches) : une file ne montre que ceux-la.</summary>
    public string[] CriteresCherches { get; init; } = [];

    /// <summary>Les groupes dont les lignes s'arretent au plafond du serveur (la base en a plus : Message dit combien). Un
    /// geste sur « les lignes affichees » n'y porte pas sur tout le groupe : FormeEtat refuse d'imprimer une liste coupee
    /// (RIG v2 imprime le registre entier, OPE_RESULTATS.cs:65-73 ; lot 6 du plan « RIG v3 100 % fonctionnel »). Quand le
    /// lecteur plafonne chaque groupe (LignesEcran.TotalParGroupe), seuls les groupes coupes y sont.</summary>
    public string[] Plafonnees { get; init; } = [];
}

/// <summary>La fiche d'une ligne, telle que l'ecran l'ouvre.</summary>
/// <param name="Mode">« base » : lue dans la base du greffe (<paramref name="Fiche"/>) ; « exemple » : rien a lire (ligne
/// d'exemple, sans serveur, ou procedure sans lecteur de fiche), l'ecran garde ses champs vides ; « erreur » : le serveur
/// n'a pas rendu la fiche, avec le motif.</param>
/// <param name="Message">Pourquoi la fiche n'est pas lue ; null si elle l'est.</param>
/// <param name="Fiche">La fiche lue ; null hors du mode « base ».</param>
public sealed record VueFicheEcran(string Mode, string? Message, FicheEcran? Fiche);

/// <summary>Le dossier qu'une ligne de liste designe par son SIREN (EcranGenere.Dossier).</summary>
/// <param name="Numero">Son numero de gestion, tel que la base l'ecrit (« 2000B00131 ») ; null : aucun dossier trouve.</param>
/// <param name="Message">Pourquoi rien ne s'ouvre ; null si le dossier est trouve.</param>
public sealed record DossierDeLigne(string? Numero, string? Message);

/// <summary>
/// Pont des ecrans generes (web/src/ecrans/EcranGenere.tsx et ses formes). Le descripteur (Pont/EcransGeneres/) donne la
/// mise en page et des lignes d'exemple ; les vraies lignes, la fiche d'une ligne et les gestes viennent du serveur,
/// procedure par procedure (RoutesEcransGeneres : lecteurs, Serveur/Socle/EcransGeneres/LecteurEcran.cs ; ecrivains,
/// EcrivainEcran.cs). Rien a ajouter ici pour brancher un ecran de plus : une procedure sans lecteur garde ses exemples,
/// marques comme tels ; sans ecrivain, un geste dit « Demonstration : rien n'est enregistre ».
/// Le greffe : celui de la session (<see cref="SessionAgent.CodeGreffe"/>). Modele : Pont/EcranManquants.cs.
/// La phrase <see cref="Demonstration"/>, que les ecrans faits main disent aussi : Pont/EcranGenereDemonstration.cs.
/// </summary>
public static partial class EcranGenere
{
    [JSInvokable("EcranGenere.Lignes")]
    public static Task<VueLignesEcran> Lignes(string code) => LignesAsync(ClientServeur.Actif, SessionAgent.CodeGreffe, code);

    /// <summary>Les lignes cherchees : le texte du champ de recherche et les criteres remplis (au libelle du descripteur).</summary>
    [JSInvokable("EcranGenere.Chercher")]
    public static Task<VueLignesEcran> Chercher(string code, string? texte, Dictionary<string, string>? criteres)
        => LignesAsync(ClientServeur.Actif, SessionAgent.CodeGreffe, code, new RechercheEcran(texte, criteres ?? []));

    /// <summary>La fiche de la ligne <paramref name="id"/> (<paramref name="groupe"/> : son groupe, que la page envoie avec elle).</summary>
    [JSInvokable("EcranGenere.Fiche")]
    public static Task<VueFicheEcran> Fiche(string code, string groupe, string? id)
        => FicheAsync(ClientServeur.Actif, SessionAgent.CodeGreffe, code, groupe, id);

    /// <summary>Le numero de gestion du dossier RCS au SIREN <paramref name="siren"/> : la ligne d'une file ne montre que le SIREN de son
    /// entreprise, la page ouvre son dossier par ce numero (geste « ouvrirNumero »). Voir <see cref="DossierAsync"/>.</summary>
    [JSInvokable("EcranGenere.Dossier")]
    public static Task<DossierDeLigne> Dossier(string siren) => DossierAsync(ClientServeur.Actif, SessionAgent.CodeGreffe, siren);

    /// <summary>
    /// LE DOSSIER D'UNE LIGNE DE LISTE (conv-3050, 21/12/2026 : « une liste et on consulte et c tout ? ») : le SIREN cherche dans la base
    /// comme Ctrl K le cherche (<see cref="SessionPlanTravail.DossiersRcsAsync"/>, l'ecran « Dossier RCS ») ; le dossier vivant d'abord, un
    /// radie s'il n'y a que lui. Aucun dossier, sans serveur ou serveur en panne : le motif, rien ne s'ouvre.
    /// </summary>
    public static async Task<DossierDeLigne> DossierAsync(ClientServeur? serveur, string? greffe, string siren)
    {
        if (serveur is null || string.IsNullOrWhiteSpace(greffe)) return new(null, "Sans serveur : le dossier ne se cherche pas dans la base du greffe.");
        try
        {
            var lus = await SessionPlanTravail.DossiersRcsAsync(serveur, greffe, siren.Replace(" ", "", StringComparison.Ordinal));
            var lu = lus.FirstOrDefault(d => !d.Radie) ?? lus.FirstOrDefault();
            return lu is not null ? new(lu.Numero, null) : new(null, $"Aucun dossier RCS au SIREN {siren} dans la base du greffe {greffe}.");
        }
        catch (Exception e) when (e is ErreurServeur or HttpRequestException or TaskCanceledException)
        {
            return new(null, Motif(e, serveur, greffe));
        }
    }

    /// <summary>Un geste de l'ecran sur les lignes <paramref name="ids"/> du groupe <paramref name="groupe"/>.</summary>
    [JSInvokable("EcranGenere.Geste")]
    public static Task<ResultatGeste> Geste(string code, string groupe, TypeGeste type, string? nom, string[] ids, Dictionary<string, string> valeurs)
        => GesteAsync(ClientServeur.Actif, SessionAgent.CodeGreffe, code, groupe, new GesteEcran(type, ids, valeurs) { Nom = nom });

    /// <summary>« Vérifier » le geste : l'ecrivain joue ses controles, rien n'est ecrit (<see cref="GesteEcran.Verifier"/>) ; ses erreurs,
    /// ou <see cref="ResultatGeste.ControlesPasses"/>. Memes gardes que <see cref="Geste"/> (sans serveur, ligne d'exemple : « Demonstration »).</summary>
    [JSInvokable("EcranGenere.Verifier")]
    public static Task<ResultatGeste> Verifier(string code, string groupe, TypeGeste type, string? nom, string[] ids, Dictionary<string, string> valeurs)
        => GesteAsync(ClientServeur.Actif, SessionAgent.CodeGreffe, code, groupe, new GesteEcran(type, ids, valeurs) { Nom = nom, Verifier = true });

    /// <summary>Le geste <paramref name="type"/> PAR LOT : une ligne de la grille par objet, les valeurs <paramref name="communes"/> saisies une
    /// fois, celles de chaque ligne ; « Vérifier » si <paramref name="verifier"/>. <paramref name="identifiant"/> : celui du lot que l'ecran tient
    /// d'un envoi a l'autre (une ligne corrigee puis revalidee reste du lot, SaisieParLot.tsx ; null : un lot neuf) ; <paramref name="fin"/> : cet
    /// envoi ferme le lot (<see cref="LotGestes.Fin"/>). Le resultat de chaque ligne (<see cref="LotAsync"/>).</summary>
    [JSInvokable("EcranGenere.Lot")]
    public static Task<ResultatLot> Lot(string code, string groupe, TypeGeste type, string? nom, Dictionary<string, string> communes,
                                        LigneLot[] lignes, bool verifier, string? identifiant, bool fin)
        => LotAsync(ClientServeur.Actif, SessionAgent.CodeGreffe, code, groupe,
                    new LotGestes(type, communes, lignes) { Nom = nom, Verifier = verifier, Identifiant = IdentifiantLot(identifiant), Fin = fin });

    // fix-ok: correction (lot 52 du plan-0b5d53ce, 12/12/2026, refus du chef) -- cause lue : ici, Guid.NewGuid() a CHAQUE clic sur « Valider le lot » ;
    // une ligne rouge corrigee puis revalidee recevait un autre identifiant, donc une autre demande mere et des frais jamais factures (D2634600047,
    // copie de dev). L'identifiant vient de l'ecran ; un identifiant illisible (vide, trop long, autre chose que lettres, chiffres et tirets) en
    // fait un neuf, comme avant.
    /// <summary>L'identifiant de lot que l'ecran envoie, s'il est lisible (1 a 64 lettres, chiffres ou tirets) ; sinon un neuf.</summary>
    internal static string IdentifiantLot(string? identifiant)
        => identifiant is { Length: > 0 and <= 64 } && identifiant.All(c => char.IsAsciiLetterOrDigit(c) || c == '-')
            ? identifiant : Guid.NewGuid().ToString("N");

    /// <summary>
    /// Joue <paramref name="lot"/> pour la procedure de l'ecran (lot 2 du plan-0b5d53ce) : le serveur joue l'ecrivain de la saisie unitaire
    /// ligne par ligne, chacune dans sa transaction (RoutesEcransGeneres.Lots). Envoye par paquets de <see cref="LotGestes.Plafond"/> lignes,
    /// l'un apres l'autre : le resultat de chaque paquet est connu avant le suivant. Sans serveur, sans greffe, ou un ecran qui n'accepte pas
    /// le lot : rien n'est ecrit, chaque ligne le dit. Un paquet que le serveur refuse avant de le jouer (sa reponse, 4xx/5xx) : rien d'ecrit
    /// pour ses lignes ni pour les suivantes. Un paquet sans reponse (serveur muet, delai) : ses lignes ont PU etre ecrites -- chacune le
    /// dit, et le lot s'arrete la. Jamais un faux succes.
    /// </summary>
    public static async Task<ResultatLot> LotAsync(ClientServeur? serveur, string? greffe, string code, string groupe, LotGestes lot)
    {
        var p = Descripteur(code);
        ResultatLot Toutes(IEnumerable<LigneLot> lignes, ResultatGeste r) => new([.. lignes.Select(l => new ResultatLigneLot(l.Cle, r))]);
        if (serveur is null || string.IsNullOrWhiteSpace(greffe))
            return Toutes(lot.Lignes, new ResultatGeste(false, $"{Demonstration} : RIG n'est pas branché sur la base d'un greffe.") { SansEcrivain = true });
        // Une Saisie (lot 2) et une Audience : ses affaires cochees, une par ligne (FormeAudience.tsx, lot 16 du plan-0b5d53ce).
        if (!p.ParLot || p.Forme is not (FormeEcran.Saisie or FormeEcran.Audience))
            return Toutes(lot.Lignes, new ResultatGeste(false, $"« {p.Titre} » ne se traite pas par lot : rien n'est enregistré."));

        var rendues = new List<ResultatLigneLot>(lot.Lignes.Length);
        for (var debut = 0; debut < lot.Lignes.Length; debut += LotGestes.Plafond)
        {
            var fin = Math.Min(debut + LotGestes.Plafond, lot.Lignes.Length);
            // Seul le DERNIER paquet ferme le lot, et seulement si toutes les lignes des paquets d'avant sont ecrites (GesteEcran.FinDuLot).
            var ferme = lot.Fin && fin == lot.Lignes.Length && rendues.All(r => lot.Verifier ? r.Resultat.ControlesPasses : r.Resultat.Fait);
            var paquet = lot with { Lignes = lot.Lignes[debut..fin], Fin = ferme };
            var restantes = lot.Lignes[debut..];
            try
            {
                rendues.AddRange((await serveur.EnvoyerAsync<LotGestes, ResultatLot>(RoutesEcransGeneres.LotsPour(greffe, p.Code), paquet,
                    delai: ClientServeur.DelaiDuGeste(paquet.Lignes.Length))).Lignes);
            }
            catch (ErreurServeur e)
            {
                var motif = e.CodeHttp == 400 ? MotifDuRefus(e) ?? $"le serveur a refusé le lot ({e.CodeHttp})." : Motif(e, serveur, greffe);
                rendues.AddRange(Toutes(restantes, new ResultatGeste(false, $"Rien n'est enregistré : {motif}")).Lignes);
                break;
            }
            catch (Exception e) when (e is HttpRequestException or TaskCanceledException)
            {
                rendues.AddRange(Toutes(paquet.Lignes, new ResultatGeste(false,
                    $"Résultat inconnu : {MotifInconnu(e, serveur, greffe)} Cette ligne a pu être écrite : relisez la liste avant de la relancer.")).Lignes);
                rendues.AddRange(Toutes(restantes[paquet.Lignes.Length..], new ResultatGeste(false,
                    "Rien n'est enregistré : le lot s'est arrêté au paquet précédent, sans réponse du serveur.")).Lignes);
                break;
            }
        }
        return new ResultatLot([.. rendues]);
    }

    /// <summary>Les lignes de l'ecran <paramref name="code"/> lues sur <paramref name="serveur"/> pour le greffe
    /// <paramref name="greffe"/> (serveur null : la demonstration, les exemples), cherchees par <paramref name="recherche"/>.</summary>
    public static async Task<VueLignesEcran> LignesAsync(ClientServeur? serveur, string? greffe, string code, RechercheEcran? recherche = null)
    {
        var d = Descripteur(code);
        if (serveur is null) return Exemples(d, "exemple", null, null);
        if (string.IsNullOrWhiteSpace(greffe))
            return Exemples(d, "exemple", null, "Aucun greffe n'est ouvert dans cette session : les lignes se lisent dans la base du greffe choisi à l'ouverture de RIG.");

        LignesEcran l;
        try
        {
            l = await serveur.LireAsync<LignesEcran>(RoutesEcransGeneres.Pour(greffe, d.Code, recherche));
        }
        catch (Exception e) when (e is ErreurServeur or HttpRequestException or TaskCanceledException)
        {
            return Exemples(d, "erreur", greffe, Motif(e, serveur, greffe));
        }
        string[] cherchees = l.Cherchee ? [.. d.Groupes] : [];
        // Sans lecteur, l'ecran garde ses lignes d'exemple, tous ses groupes marques « exemple ».
        if (!l.Branchee) return Exemples(d, "exemple", greffe, null) with { Cherchees = cherchees, Recherche = l.Chercheur };

        LigneEcran[] lignes = [.. l.Lignes.Select(x => new LigneEcran(x.Nom, x.Precisions, x.Groupe, x.Etat, x.Faites)
            { Id = x.Id, Valeurs = x.Valeurs, Erreur = x.Erreur, Saisies = x.Saisies, Choix = x.Choix, Filtres = x.Filtres, PiecesLrar = x.PiecesLrar, Rapide = x.Rapide })];
        var vide = l.Total == 0 && lignes.Length == 0;
        var plafonds = new List<string>();
        var plafonnees = new List<string>();
        if (!vide && l.TotalParGroupe is { } parGroupe)
        {
            // Un plafond par groupe (des registres distincts) : seul le groupe dont la base a plus de lignes est coupe.
            foreach (var g in d.Groupes)
            {
                var lus = l.Lignes.Count(x => x.Groupe == g);
                if (parGroupe.GetValueOrDefault(g) <= lus) continue;
                plafonds.Add($"{g} : les {lus} premières lignes sur {parGroupe[g]}");
                plafonnees.Add(g);
            }
        }
        else if (!vide && l.Total > l.Lignes.Length)
        {
            plafonds.Add($"Les {l.Lignes.Length} premières lignes sur {l.Total}");
            plafonnees.AddRange(d.Groupes);
        }
        return new VueLignesEcran("base", plafonds.Count == 0 ? null : string.Join(" ; ", plafonds) + ".", greffe,
                                  lignes, [], vide ? [d.Titre] : [])
               { Cherchees = cherchees, Recherche = l.Chercheur, CriteresCherches = l.CriteresCherches, Plafonnees = [.. plafonnees] };
    }

    /// <summary>La fiche <paramref name="id"/> de l'ecran <paramref name="code"/> (<paramref name="groupe"/> : le groupe de la ligne).</summary>
    public static async Task<VueFicheEcran> FicheAsync(ClientServeur? serveur, string? greffe, string code, string groupe, string? id)
    {
        var p = Descripteur(code);
        if (string.IsNullOrWhiteSpace(id)) return new("exemple", "Ligne d'exemple : aucune fiche dans la base du greffe.", null);
        if (serveur is null || string.IsNullOrWhiteSpace(greffe)) return new("exemple", "Sans serveur : la fiche ne se lit pas.", null);
        try
        {
            return new("base", null, await serveur.LireAsync<FicheEcran>(RoutesEcransGeneres.FichePour(greffe, p.Code, id)));
        }
        catch (ErreurServeur e) when (e.CodeHttp == 404)
        {
            return new("exemple", MotifDuRefus(e) ?? $"{p.Titre} ne lit pas encore de fiche dans la base du greffe.", null);
        }
        catch (Exception e) when (e is ErreurServeur or HttpRequestException or TaskCanceledException)
        {
            return new("erreur", Motif(e, serveur, greffe), null);
        }
    }

    /// <summary>Ce qui est inscrit au dossier de la saisie, et ses listes de codes (Contrats/EcransGeneres/ChoixEcran.cs). Sans serveur ou en panne : rien a choisir, le motif, et la saisie reste libre.</summary>
    [JSInvokable("EcranGenere.Choix")]
    public static async Task<ChoixEcran> Choix(string code, string? demande, string? dossier)
    {
        var (serveur, greffe) = (ClientServeur.Actif, SessionAgent.CodeGreffe);
        ChoixEcran Rien(string motif) => new(null, new Dictionary<string, InscritAuDossier[]>(), new Dictionary<string, CodeAChoisir[]>()) { Motif = motif };
        if (serveur is null || string.IsNullOrWhiteSpace(greffe)) return Rien("Sans serveur : les personnes inscrites ne se lisent pas.");
        try { return await serveur.LireAsync<ChoixEcran>(RoutesEcransGeneres.ChoixPour(greffe, Descripteur(code).Code, demande, dossier)); }
        catch (Exception e) when (e is ErreurServeur or HttpRequestException or TaskCanceledException) { return Rien(Motif(e, serveur, greffe)); }
    }

    /// <summary>
    /// Joue <paramref name="geste"/> pour la procedure de l'ecran (<paramref name="groupe"/> : le groupe des lignes). Sans serveur, sans greffe, sur
    /// une ligne d'exemple (sans identifiant) ou sans ecrivain : rien n'est ecrit, SansEcrivain (l'ecran dit
    /// « Demonstration »). Un controle de RIG v2 qui refuse (422) : son message. Jamais un faux succes.
    /// </summary>
    public static async Task<ResultatGeste> GesteAsync(ClientServeur? serveur, string? greffe, string code, string groupe, GesteEcran geste)
    {
        var p = Descripteur(code);
        if (serveur is null || string.IsNullOrWhiteSpace(greffe))
            return new ResultatGeste(false, $"{Demonstration} : RIG n'est pas branché sur la base d'un greffe.") { SansEcrivain = true };
        var creation = geste.Type is TypeGeste.Creer or TypeGeste.Ajouter;
        // Un ETAT sans ligne s'edite quand meme : RIG v2 l'imprime sur ses parametres, vide (« Aucun enregistrement »), et l'ecrivain relit ou
        // refuse lui-meme. Une ligne d'exemple, elle, porte un identifiant blanc : toujours la demonstration.
        // fix-ok: cause mesuree (ParcoursCompletCheck du 26/12/2026, 10 ecrans d'Etat) -- « Démonstration : une ligne d'exemple n'existe pas » sur
        // une base branchee dont l'etat n'a aucune ligne pour la periode.
        var sansLigne = geste.Ids.Length == 0 && p.Forme != FormeEcran.Etat;
        if (!creation && (sansLigne || geste.Ids.Any(string.IsNullOrWhiteSpace)))
            return new ResultatGeste(false, $"{Demonstration} : une ligne d'exemple n'existe pas dans la base du greffe.") { SansEcrivain = true };
        return await EnvoyerGesteAsync(serveur, greffe, RoutesEcransGeneres.GestesPour(greffe, p.Code), geste);
    }

    /// <summary>
    /// Envoie <paramref name="geste"/> à la route <paramref name="route"/> du serveur : ce qu'il rend, le refus de RIG v2 (422) tel quel,
    /// ou le motif d'une panne, jamais un faux succès. Aussi pour un écran fait main qui écrit par le même socle (Pont/EcranMaquettesEdition.cs).
    /// </summary>
    internal static async Task<ResultatGeste> EnvoyerGesteAsync(ClientServeur serveur, string greffe, string route, GesteEcran geste,
                                                               bool propagerPanne = false)
    {
        try
        {
            return await serveur.EnvoyerAsync<GesteEcran, ResultatGeste>(route, geste, delai: ClientServeur.DelaiDuGeste(geste.Ids.Length));
        }
        catch (ErreurServeur e) when (e.CodeHttp == 422 && Lire<ResultatGeste>(e.Corps) is { } refus)
        {
            return refus;
        }
        // Une réponse perdue après validation du paiement ne permet pas de conclure à son échec : l'appelant la traite (propagerPanne).
        catch (Exception e) when (!propagerPanne && e is (ErreurServeur or HttpRequestException or TaskCanceledException))
        {
            // fix-ok: cause mesuree (lot 17 du plan-5c192605, captures pub-resultat.png puis pub-suite.png du 20/12/2026) -- « Traiter les
            // publicités » sur 5 lignes : TaskCanceledException apres 30 s, l'ecran disait « Rien n'est enregistré », et la liste relue deux
            // minutes plus tard n'en avait plus que 173 sur 178 : le serveur avait ecrit. Une reponse perdue n'est jamais un refus.
            return ResultatInconnu(e)
                ? new ResultatGeste(false, $"Résultat inconnu : {MotifInconnu(e, serveur, greffe)} {AVerifier}") { Avertissement = true }
                : new ResultatGeste(false, $"Rien n'est enregistré : {Motif(e, serveur, greffe)}");
        }
    }

    /// <summary>Ce que l'ecran dit apres une reponse perdue (<see cref="ResultatInconnu"/>) : il relit la liste, l'agent la verifie.</summary>
    public const string AVerifier = "Le geste a pu être enregistré avant la coupure : la liste est relue, vérifiez-la avant de recommencer.";

    /// <summary>
    /// Vrai : la panne <paramref name="e"/> est arrivee APRES que la demande a pu etre jouee -- le serveur a pu ecrire, comme pour un paquet
    /// sans reponse de <see cref="LotAsync"/>. Le delai depasse (TaskCanceledException : <see cref="ClientServeur.DelaiDuGeste"/>, le serveur
    /// continue), une connexion coupee en cours de reponse, une reponse 2xx illisible, et un 500/502/504 (une exception apres la validation
    /// rend 500 : EcrivainEcran.cs, VisualisablesApresValidationAsync). Faux quand rien n'a pu etre joue : la connexion jamais etablie (nom,
    /// connexion, TLS, mandataire), ou un refus du serveur avant toute ecriture (4xx, 503 « base muette »). Aucune nouvelle tentative
    /// automatique : seul l'agent relance, apres avoir relu la liste (le serveur refuse alors une ligne deja traitee).
    /// </summary>
    internal static bool ResultatInconnu(Exception e) => e switch
    {
        TaskCanceledException => true,
        HttpRequestException h => h.HttpRequestError is not (HttpRequestError.NameResolutionError or HttpRequestError.ConnectionError
                                                             or HttpRequestError.SecureConnectionError or HttpRequestError.ProxyTunnelError),
        ErreurServeur s => s.CodeHttp is (>= 200 and < 300) or 500 or 502 or 504,
        _ => false,
    };

    private static DescripteurEcran Descripteur(string code)
        => CatalogueGenere.Descripteur(code)
           ?? throw new ArgumentException($"{code} n'a pas de descripteur d'écran généré (Pont/EcransGeneres/).", nameof(code));

    /// <summary>Les lignes d'exemple du descripteur, tous ses groupes marques « exemple ».</summary>
    private static VueLignesEcran Exemples(DescripteurEcran d, string mode, string? greffe, string? message)
        => new(mode, message, greffe, d.Lignes, d.Groupes, []);

    /// <summary>Le motif d'une reponse perdue : jamais « Réessayez », le geste a pu etre ecrit et l'agent le ferait deux fois.</summary>
    private static string MotifInconnu(Exception e, ClientServeur serveur, string greffe)
        => e is ErreurServeur ? Motif(e, serveur, greffe) : "Le serveur de RIG n'a pas répondu à temps.";

    /// <summary>Pourquoi le serveur n'a pas repondu, en mots d'agent.</summary>
    private static string Motif(Exception e, ClientServeur serveur, string greffe)
    {
        if (e is not ErreurServeur s)
            return LectureEcransMain.ServeurMuet;
        return s.CodeHttp switch
        {
            // 403 avec un motif : le refus de RIG v2 pour la fonction de l'écran (DroitsDesGestes.cs, lot 20 du plan-78e3a1ea), dit tel quel.
            403 when MotifDuRefus(s) is { } refus => refus,
            401 or 403 => $"Vous n'avez pas accès aux données du greffe {greffe}.",
            // 404 : le greffe absent du catalogue (le corps le dit : RefusGreffe), ou un serveur d'avant cette route.
            404 => MotifDuRefus(s) ?? "Le serveur de RIG ne sait pas encore lire ces lignes : il date d'avant cette fonction, il faut le relancer.",
            503 => MotifDuRefus(s) ?? $"La base du greffe {greffe} ne répond pas. Réessayez dans un instant ou appelez l'assistance d'Amitel.",
            _ => $"Le serveur de RIG n'a pas rendu les lignes ({s.CodeHttp}).",
        };
    }

    /// <summary>Le motif d'un refus (corps { motif : ... } : greffe inconnu, base muette, fiche absente) ; null sinon.</summary>
    private static string? MotifDuRefus(ErreurServeur e) => Lire<RefusGreffe>(e.Corps)?.Motif;

    private static T? Lire<T>(string? corps) where T : class
    {
        if (string.IsNullOrWhiteSpace(corps)) return null;
        try { return JsonSerializer.Deserialize<T>(corps, new JsonSerializerOptions(JsonSerializerDefaults.Web)); }
        catch (JsonException) { return null; }
    }
}
