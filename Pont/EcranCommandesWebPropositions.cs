using System.Net.Http;
using System.Text.Json;
using RigV3.Contrats.EcransMain;

namespace RigV3Desktop.Pont;

/// <summary>Une raison de croire ou non au dossier : son texte, et sa sorte (« pareil », « proche », « different »), qui la colore.</summary>
public sealed record IndiceCw(string Texte, string Sorte);

/// <summary>
/// Une ligne du champ du dossier : le dossier, sa <paramref name="Ressemblance"/> a la commande (0 a 100), son <paramref name="Niveau"/>
/// (« Très probable », « Probable », « À vérifier ») et ses raisons. <paramref name="Marque"/> : « Le plus probable » sur la premiere, quand
/// elle l'est vraiment ; « Le plus proche » sinon (Metier/VraisemblanceDossier.cs) ; nulle sur les autres. <paramref name="NonInscrit"/> : un
/// non-inscrit, pas un dossier RCS ; <paramref name="Gestion"/> est son numero.
/// </summary>
public sealed record PropositionCw(string Cle, string Gestion, string Designation, string Siren, string Adresse, int Ressemblance,
                                   string Niveau, IndiceCw[] Indices, string? Marque, bool NonInscrit = false);

/// <summary>
/// Le dossier mis face a la commande, et comment chaque ligne s'y relie : « pareil », « proche », « different », ou « absent » (la commande
/// ou le dossier n'en dit rien). <paramref name="ProcedureCollective"/> : elle bloque le certificat de non-faillite demande.
/// </summary>
public sealed record FaceCw(EntiteCw Dossier, string LienGestion, string LienSiren, string LienRaison, int Ressemblance, string Niveau,
                            string? Conseil, bool ProcedureCollective);

/// <summary>
/// « Créer le non-inscrit… » de l'encart « Que faire ? » : ce que sa confirmation montre -- la <paramref name="Denomination"/>, le
/// <paramref name="Siren"/> et l'<paramref name="Adresse"/> de l'entreprise lue dans le flux (« — » pour ce qui manque) ; <paramref name="Motif"/> :
/// pourquoi le bouton est desactive (le refus de NéoRIG sans adresse), nul quand il s'offre ; <paramref name="Ouverte"/> : la confirmation
/// est ouverte ; <paramref name="Refus"/> : le message de NéoRIG qui a refuse la derniere creation, nul sinon.
/// </summary>
public sealed record CreationNonInscritCw(string Denomination, string Siren, string Adresse, string? Motif, bool Ouverte, string? Refus);

public static partial class EcranCommandesWeb
{
    /// <summary>Les dossiers les plus vraisemblables lus par le serveur (RoutesCommandesWeb.Propositions), ou le motif d'une panne.</summary>
    private static async Task<(EntiteRapprochee[] Entites, string? Panne)> ProposerAsync(ClientServeur serveur, string greffe, RecherchePropositions r)
    {
        try
        {
            var lus = await serveur.EnvoyerAsync<RecherchePropositions, EntreprisesLues>(RoutesEcransMain.Pour(RoutesCommandesWeb.Propositions, greffe), r);
            return ([.. lus.Lignes.Select(SessionCommandesWeb.Entite)], null);
        }
        catch (Exception e) when (e is ErreurServeur or HttpRequestException or JsonException or TaskCanceledException)
        {
            return ([], $"Les dossiers proches n'ont pas pu être cherchés dans la base du greffe : {e.Message}");
        }
    }
}

/// <summary>
/// LE CHAMP DU DOSSIER ET LE FACE-A-FACE (demande du 17/12/2026, conv-2688 : « comparatif de pourquoi l'automate n'a pas validé, avec un
/// champ qui propose la valeur la plus probable »). La commande est comparee a UN dossier a la fois (<see cref="Face"/>) : celui que l'agent
/// prend dans le champ, sinon le retenu, sinon le plus vraisemblable. Le champ les propose tous, classes (Metier/VraisemblanceDossier.cs) :
/// ceux de la recherche du rapprochement et, quand elle ne trouve rien ou seulement des noms voisins au mauvais SIREN, ceux qui ressemblent a
/// la commande -- dossiers RCS et NON-INSCRITS ; l'agent tape, il cherche tout le greffe. Comparer ne retient rien : « Retenir » reste le geste qui rattache.
/// </summary>
public sealed partial class SessionCommandesWeb
{
    /// <summary>Les dossiers qui ressemblent a la commande, quand la recherche du rapprochement n'en trouve aucun.</summary>
    private EntiteRapprochee[] Proches = [];

    /// <summary>Le texte tape dans le champ, et les dossiers qu'il trouve ; vide : les propositions de la commande.</summary>
    private string TexteDossier = string.Empty;
    private EntiteRapprochee[] Tapes = [];

    /// <summary>La cle du dossier pris dans le champ pour etre compare ; vide : le plus vraisemblable.</summary>
    private string Comparee = string.Empty;

    private string? PannePropositions;

    /// <summary>La recherche de propositions qu'un geste demande, a lire en base par le pont ; null sinon.</summary>
    private RecherchePropositions? PropositionsDemandees;

    /// <summary>Les dossiers proposes depuis l'ouverture de la commande : « Retenir » les retrouve apres une autre saisie.</summary>
    private readonly Dictionary<string, EntiteRapprochee> Proposes = new(StringComparer.Ordinal);

    private void RemettrePropositions()
    {
        (Proches, Tapes, TexteDossier, Comparee, PannePropositions, PropositionsDemandees) = ([], [], string.Empty, string.Empty, null, null);
        Proposes.Clear();
        // En base, le rapprochement n'est pas encore lu : ses propositions suivent (PoserRapprochement).
        if (!EnBase) ChercherProches();
    }

    /// <summary>Une recherche du rapprochement vient de finir sans rien trouver, ou sans trouver le SIREN recu (« MIG » : trois noms voisins ; le
    /// bon peut etre un non-inscrit, qu'elle ne cherche pas) : les dossiers et les non-inscrits qui ressemblent a la commande.</summary>
    private void ChercherProches()
    {
        Proches = [];
        if (Selection is not { } c || !EnCours(c) || Resultat.Entites.Any(e => TraitementCommandes.SirenConcorde(c, e) != false)) return;
        if (EnBase) PropositionsDemandees = new RecherchePropositions(c.Siren, c.Denomination, c.NumeroGestion);
        else Proches = [.. TraitementCommandes.Entites.Where(e => VraisemblanceDossier.AProposer(TraitementCommandes.VraisemblanceDe(c, e)))];
    }

    /// <summary>« Proposer » : l'agent tape dans le champ du dossier ; un texte vide revient aux propositions de la commande.</summary>
    private void Proposer(string texte)
    {
        TexteDossier = texte.Trim();
        (Tapes, PannePropositions) = ([], null);
        if (TexteDossier.Length == 0 || Selection is not { } c) return;
        if (EnBase)
        {
            PropositionsDemandees = new RecherchePropositions(c.Siren, c.Denomination, c.NumeroGestion, TexteDossier);
            return;
        }
        var mots = TraitementCommandes.Normaliser(TexteDossier).Split(' ', StringSplitOptions.RemoveEmptyEntries);
        Tapes = [.. Classer(c, TraitementCommandes.Entites.Where(e =>
        {
            var lu = $" {TraitementCommandes.Normaliser($"{e.Designation} {e.Gestion} {string.Join(' ', e.Lignes.Select(l => l.Adresse))}")} {e.Siren}";
            return mots.All(m => lu.Contains(" " + m, StringComparison.Ordinal));
        })).Select(x => x.Entite)];
    }

    /// <summary>« Comparer » : le dossier pris dans le champ passe face a la commande ; rien n'est retenu.</summary>
    private void Comparer(EntiteRapprochee e) => (Comparee, TexteDossier, Tapes) = (e.Cle, string.Empty, []);

    /// <summary>La recherche de propositions demandee par le dernier geste, une seule fois.</summary>
    internal RecherchePropositions? PrendrePropositionsDemandees()
    {
        var r = PropositionsDemandees;
        PropositionsDemandees = null;
        return r;
    }

    /// <summary>Les dossiers proposes par le serveur, pour la commande (texte vide) ou pour ce que l'agent tape.</summary>
    internal void PoserPropositions(RecherchePropositions demande, EntiteRapprochee[] entites, string? panne)
    {
        PannePropositions = panne;
        if (demande.Texte.Length == 0) Proches = entites;
        else if (demande.Texte == TexteDossier) Tapes = entites;
        foreach (var e in entites) Proposes[e.Cle] = e;
    }

    /// <summary>Les dossiers de la commande, du plus au moins vraisemblable ; a ressemblance egale, l'actif puis le plus recent.</summary>
    private List<(EntiteRapprochee Entite, Vraisemblance V)> Classer(CommandeRecue c, IEnumerable<EntiteRapprochee> entites)
        => [.. entites.DistinctBy(e => e.Cle).Select(e => (Entite: e, V: TraitementCommandes.VraisemblanceDe(c, e)))
                      .OrderByDescending(x => x.V.Pourcent).ThenBy(x => x.Entite.Radie)];

    /// <summary>Le dossier mis face a la commande ; null quand rien ne lui ressemble.</summary>
    private EntiteRapprochee? Face(CommandeRecue c)
        => Entite(Comparee) ?? Entite(c.CibleRetenue) ?? Classer(c, Resultat.Entites.Concat(Proches)).FirstOrDefault().Entite;

    private FaceCw? VueFace(CommandeRecue c, Func<EntiteRapprochee, EntiteCw> vue)
    {
        if (Face(c) is not { } e) return null;
        var v = TraitementCommandes.VraisemblanceDe(c, e);
        var sirenProche = v.Indices.Any(i => i.Sorte == SorteIndice.Proche && i.Texte.StartsWith("SIREN", StringComparison.Ordinal));
        // « GAMMA AUTOMATE » et « GAMMA AUTOMATE SARL » : la raison sociale differe a la lettre, pas le nom (une forme sociale de plus).
        var nomProche = v.Indices.Any(i => i.Texte is "Nom proche" or "Même nom");
        return new FaceCw(vue(e), Lien(TraitementCommandes.GestionConcorde(c, e), proche: false),
                          Lien(TraitementCommandes.SirenConcorde(c, e), sirenProche), Lien(TraitementCommandes.RaisonConcorde(c, e), nomProche),
                          v.Pourcent, v.Niveau, v.Conseil, c.Famille == FamilleCommande.Faillite && e.ProcedureCollective);
    }

    private PropositionCw[] VuePropositions(CommandeRecue c)
    {
        // Ce que l'agent tape garde l'ordre du serveur (PropositionsCommandesWeb.cs) : son texte passe avant la ressemblance.
        var classes = TexteDossier.Length > 0 ? [.. Tapes.Select(e => (Entite: e, V: TraitementCommandes.VraisemblanceDe(c, e)))]
            : Classer(c, Resultat.Entites.Concat(Proches));
        return [.. classes.Select((x, i) => new PropositionCw(x.Entite.Cle, x.Entite.Gestion, x.Entite.Designation, TraitementCommandes.FormaterSiren(x.Entite.Siren),
            x.Entite.Lignes.Select(l => l.Adresse).FirstOrDefault(a => a.Length > 0) ?? "", x.V.Pourcent, x.V.Niveau, Indices(x.V),
            i > 0 ? null : x.V.Probable ? "Le plus probable" : TexteDossier.Length > 0 ? null : "Le plus proche", x.Entite.NonInscrit))];
    }

    private static IndiceCw[] Indices(Vraisemblance v) => [.. v.Indices.Select(i => new IndiceCw(i.Texte, SorteDe(i.Sorte)))];

    private static string SorteDe(SorteIndice s) => s switch { SorteIndice.Pareil => "pareil", SorteIndice.Proche => "proche", _ => "different" };

    /// <summary>Comment une ligne du face-a-face se relie : « pareil », « proche », « different », ou « absent » (rien a comparer).</summary>
    private static string Lien(bool? concorde, bool proche) => concorde switch { null => "absent", true => "pareil", _ => proche ? "proche" : "different" };

    /// <summary>
    /// POURQUOI l'automate n'a pas valide, en clair et pour CETTE commande, au-dessus du face-a-face : ce que la recherche a trouve, et ce qui
    /// manque ensuite. « L'automate n'a pas validé : » quand il est passe dessus et a echoue ; le constat seul sinon. Null : rien ne bloque ici.
    /// </summary>
    private string? Pourquoi(CommandeRecue c)
    {
        // Adressee a un autre greffe : c'est la raison, avant ce que la recherche a trouve ici.
        if (c.AutreGreffe.Length > 0)
            return $"Cette commande est adressée au {TraitementCommandes.GreffeDe(c.AutreGreffe)} : elle ne relève pas de ce greffe."
                   + (Resultat.Entites.Concat(Proches).FirstOrDefault(e => TraitementCommandes.SirenConcorde(c, e) == true) is { } ici
                       ? $" Un {(ici.NonInscrit ? "non-inscrit" : "dossier")} d'ici porte pourtant son SIREN : à vous de juger." : "");
        var nombre = Resultat.Entites.Count;
        // Un dossier retenu, meme pris ailleurs que dans la recherche, repond a la question du dossier.
        var dossier = Entite(c.CibleRetenue) ?? (nombre == 1 ? Resultat.Entites[0] : null);
        string? constat;
        // Un non-inscrit au SIREN recu, que la recherche de l'automate ne voit pas, meme quand elle a trouve un nom voisin.
        if (Entite(c.CibleRetenue) is null && NonInscritAuSiren(c) is { } nonInscrit)
            constat = $"aucun dossier RCS n'a le SIREN {TraitementCommandes.FormaterSiren(c.Siren)}, mais un non-inscrit l'a : {nonInscrit.Designation} ({nonInscrit.Gestion}).";
        // « MIG » (commande 61001-XBMMR de la copie de dev) : trois noms qui commencent pareil, aucun au SIREN recu. Ne pas y faire choisir.
        else if (dossier is null && nombre > 1)
            constat = Resultat.Entites.All(e => TraitementCommandes.SirenConcorde(c, e) == false)
                ? $"{nombre} dossiers ont un nom voisin, mais aucun n'a le SIREN {TraitementCommandes.FormaterSiren(c.Siren)} : le bon n'est sans doute pas dans ce greffe."
                : $"{nombre} dossiers répondent, un seul est attendu : c'est à vous de choisir.";
        // Ici, dossier nul = RienNeCorrespond(c) : les branches du dessus ont ote l'autre greffe, le non-inscrit au SIREN et les dossiers trouves.
        else if (dossier is null) constat = Introuvable(c);
        else if (c.Famille == FamilleCommande.Faillite && dossier.ProcedureCollective)
            constat = "le dossier est trouvé, mais une procédure collective y est ouverte : la non-faillite ne peut pas être certifiée.";
        else if (TraitementCommandes.Groupe(c.Famille) == FamilleCommande.NonOpposition && SousTypes.Count == 0)
            constat = TraitementCommandes.SousTypeDuProduit(c.TypeProduit) == SousTypeCno.InjonctionDePayer
                ? "le dossier est trouvé, mais la commande demande un CNO-IP : ce certificat relève du processus IP suivi, il ne se délivre pas ici."
                : "le dossier est trouvé, il manque le type de certificat : voyez l'étape suivante.";
        else constat = null;
        if (constat is null) return null;
        return Passages.GetValueOrDefault(c.Id) is { Reussi: false } ? "L'automate n'a pas validé : " + constat : char.ToUpperInvariant(constat[0]) + constat[1..];
    }

    private EntiteRapprochee? NonInscritAuSiren(CommandeRecue c) =>
        Proches.FirstOrDefault(e => e.NonInscrit && TraitementCommandes.SirenConcorde(c, e) == true);

    /// <summary>
    /// RIEN NE CORRESPOND a la commande : elle est de ce greffe, aucun dossier n'est retenu ni trouve par la recherche, aucun non-inscrit
    /// n'a son SIREN -- le constat <see cref="Introuvable"/> de <see cref="Pourquoi"/>. Mesure du 17/12/2026 (VraisemblanceDossier.cs) :
    /// 140 des 150 commandes que l'automate rate sont dans ce cas, la personne n'est pas au greffe. Pourquoi y arrive par ses branches (la
    /// note devant Introuvable) ; ce sont les memes conditions. UNE regle pour l'encart « Que faire ? » (RapprochementCw.RienNeCorrespond),
    /// la sortie du pied (<see cref="SortieDe"/>) et le motif propose a « Rejeter… ».
    /// </summary>
    private bool RienNeCorrespond(CommandeRecue c) =>
        c.AutreGreffe.Length == 0 && Entite(c.CibleRetenue) is null && Resultat.Entites.Count == 0 && NonInscritAuSiren(c) is null;

    /// <summary>
    /// Rien ne correspond a une commande EN COURS qui se rejette (pas une saisie au guichet, qui se valide ou s'annule :
    /// TraiterCommandeWebService.cs:422-425), et les deux recherches ont REPONDU : celle du dossier (un message accompagne toujours une
    /// reponse vide ; la recherche en attente ou en panne n'en a pas, ou le dit) et celle des propositions, qui voit les non-inscrits. Une
    /// recherche en panne ne dit pas que la personne n'est pas au greffe. Et aucune proposition PROBABLE : les propositions se cherchent
    /// toujours pour la commande (ChercherProches), meme quand l'agent a tape d'autres criteres dans la recherche -- un dossier au SIREN recu
    /// y reste, et la commande n'est alors pas « inconnue du greffe ». Demande du 18/12/2026 (conv-2765 : « des cases rouges »).
    /// </summary>
    private bool SansDossierConnu(CommandeRecue c) =>
        EnCours(c) && c.Etat != EtatCommande.SaisieManuelle && Resultat is { EnPanne: false, Message: not null } && PannePropositions is null
        && RienNeCorrespond(c) && !Proches.Any(e => TraitementCommandes.VraisemblanceDe(c, e).Probable);

    /// <summary>
    /// Ce que le pied dit A LA PLACE de la consigne quand Valider est ferme par la marche du dossier et que rien ne correspond : la SORTIE
    /// (« Créer le non-inscrit… » d'abord, RIG V2 a defaut, ou rejeter), au lieu de « Retenez le débiteur… » qu'aucun dossier ne permet de
    /// suivre ; sans adresse de l'entreprise, la creation ne s'offre pas et la phrase le dit. Pour l'ecran seul : Valider garde en bulle la
    /// regle de l'escalier, celle que l'automate note (tests/CommandesWebCheck, BaseAutomate.cs, E). Nulle sinon.
    /// </summary>
    private string? SortieDe(CommandeRecue c, string? blocage, Marche dossier, bool debiteur)
    {
        if (blocage is null || blocage != dossier.Manque || !SansDossierConnu(c)) return null;
        var qui = debiteur ? "Ce débiteur" : "Ce dossier";
        return MotifCreation(c) is null
            ? $"{qui} n'est pas connu du greffe : « Créer le non-inscrit… » le crée et le retient (refusé, créez-le dans RIG V2 puis « Je l'ai "
              + "créé : chercher à nouveau »), ou rejetez la commande."
            : $"{qui} n'est pas connu du greffe et la commande ne porte pas d'adresse d'entreprise : créez le non-inscrit dans RIG V2 puis "
              + "« Je l'ai créé : chercher à nouveau », ou rejetez la commande.";
    }

    /// <summary>
    /// Le motif PROPOSE a l'ouverture de « Rejeter… » quand rien ne correspond, sur le modele de la commande rejetee du jeu d'exemple
    /// (IG-90601 : « Aucune entreprise ne correspond au SIREN 999 888 777 de la commande. »). L'agent le relit, le change ou l'efface, et
    /// confirme lui-meme. Nul quand la commande ne porte ni SIREN ni nom, ou quand il depasserait la longueur admise (jamais tronque).
    /// </summary>
    private static string? MotifIntrouvable(CommandeRecue c)
    {
        var siren = TraitementCommandes.Chiffres(c.Siren);
        var nom = c.Denomination.Trim();
        var motif = siren.Length == 9 && !VraisemblanceDossier.SirenValide(siren)
            ? $"Le SIREN {TraitementCommandes.FormaterSiren(siren)} de la commande n'est pas valide (sa clé de contrôle ne correspond pas)."
            : siren.Length > 0 ? $"Aucune entreprise ne correspond au SIREN {TraitementCommandes.FormaterSiren(siren)} de la commande."
            : nom.Length > 0 ? $"Aucune entreprise ne correspond à « {nom} » dans ce greffe."
            : null;
        return motif is not null && motif.Length <= TraitementCommandes.LongueurMaxMotif ? motif : null;
    }

    // ================================================================ créer le non-inscrit

    // « CRÉER LE NON-INSCRIT… » (lot 3 du plan-0bad6f9f, 18/12/2026) : le premier bouton de l'encart « Que faire ? », comme « Créer NI » de
    // NéoRIG (ActionsNonInscritRapprochement.cs, lu sans y toucher : offert sans cible retenue, la recherche finie, l'adresse de l'entreprise
    // connue), mais APRES UNE CONFIRMATION qui montre ce qui sera cree : rien n'est ecrit sans « Créer ». En base, « Créer » part a la route du
    // lot 2 (RoutesTraitementCommandesWeb.CreerNonInscrit, EcranCommandesWebBase.cs) ; sans base, le non-inscrit est cree EN MEMOIRE. Cree ou
    // repris, il est RETENU comme par « Retenir » : l'encart s'efface, la phrase sous Valider suit l'escalier. Refuse, le message de NéoRIG
    // reste dans l'encart, dont « Copier pour RIG V2 » et « Je l'ai créé : chercher à nouveau » restent la sortie.
    // ECART NOMME : NéoRIG cree au clic, puis « Sélectionner le NI » le retient ; ici, la confirmation tient lieu des deux clics.

    /// <summary>La confirmation de « Créer le non-inscrit… » est ouverte sur la commande choisie.</summary>
    private bool CreationOuverte;

    /// <summary>Le message de NéoRIG qui a refuse la derniere creation de la commande choisie ; nul sinon.</summary>
    private string? RefusCreation;

    /// <summary>Les non-inscrits crees en memoire, sans base (cle « NI-cree-n ») : Entite(cle) les retrouve.</summary>
    private readonly List<EntiteRapprochee> CreesEnMemoire = [];

    /// <summary>Pourquoi « Créer le non-inscrit… » est desactive : sans adresse de l'entreprise dans le flux, le refus de NéoRIG
    /// (RegleCreationNonInscrit.cs:32-34) ; nul quand elle y est. La livraison n'en tient jamais lieu.</summary>
    private static string? MotifCreation(CommandeRecue c) => c.AdresseEntreprise is null or { EstVide: true } ? NonInscritCree.AdresseRequise : null;

    /// <summary>Ce que montre l'encart pour la creation ; nul sans encart (<see cref="SansDossierConnu"/> : la recherche a repondu, rien ne
    /// correspond, aucun dossier n'est retenu -- la regle meme qui offre « Créer NI » dans NéoRIG).</summary>
    private CreationNonInscritCw? VueCreation(CommandeRecue c)
        => SansDossierConnu(c)
            ? new CreationNonInscritCw(Tiret(c.Denomination.Trim()), Tiret(TraitementCommandes.FormaterSiren(TraitementCommandes.Chiffres(c.Siren))),
                                       Tiret(c.AdresseEntreprise?.EnUneLigne), MotifCreation(c), CreationOuverte && MotifCreation(c) is null, RefusCreation)
            : null;

    /// <summary>« Créer le non-inscrit… » : la confirmation s'ouvre. Sans adresse de l'entreprise, le bouton est desactive ; le geste qui
    /// arrive quand meme dit le refus de NéoRIG, rien ne s'ouvre.</summary>
    private void OuvrirCreationNonInscrit()
    {
        if (Selection is not { } c || !SansDossierConnu(c)) return;
        RefusCreation = null;
        if (MotifCreation(c) is { } motif) Message = (motif, "avertissement");
        else CreationOuverte = true;
    }

    /// <summary>La commande dont la confirmation est ouverte, et qui se cree : sinon null, et rien ne part (ni au serveur, ni en memoire).</summary>
    private CommandeRecue? ACreer() => Selection is { } c && CreationOuverte && SansDossierConnu(c) && MotifCreation(c) is null ? c : null;

    /// <summary>
    /// « Créer » de la confirmation, sans base : le non-inscrit est cree EN MEMOIRE (son numero, de l'annee de la date de travail, suit ceux
    /// deja crees dans la session), ou REPRIS quand un non-inscrit de l'exemple porte deja ce SIREN, puis retenu. En base, le geste part au
    /// serveur avant la session (EcranCommandesWebBase.cs) : arrive ici, il n'a pas de serveur, rien n'est ecrit.
    /// </summary>
    private void CreerNonInscrit()
    {
        if (ACreer() is not { } c) return;
        CreationOuverte = false;
        if (EnBase)
        {
            Message = (SansEcriture, "avertissement");
            return;
        }
        var siren = TraitementCommandes.Chiffres(c.Siren);
        if (siren.Length > 0 && TraitementCommandes.Entites.Concat(CreesEnMemoire)
                .FirstOrDefault(e => e.NonInscrit && TraitementCommandes.Chiffres(e.Siren) == siren) is { } existant)
        {
            RetenirCree(c, existant, new NonInscritCree(0, existant.Gestion, Repris: true, PersonneMoraleSupposee: false));
            return;
        }
        var rang = CreesEnMemoire.Count + 1;
        var numero = $"{TraitementCommandes.DateTravail.Year}NI{rang:00000}";
        var cree = new EntiteRapprochee($"NI-cree-{rang}", numero, c.Denomination.Trim(), siren, "PM", NonInscrit: true, Radie: false,
                                        ProcedureCollective: false, [new LigneEntite(TraitementCommandes.NatureSiege, c.AdresseEntreprise!.EnUneLigne, 0)]);
        CreesEnMemoire.Add(cree);
        RetenirCree(c, cree, new NonInscritCree(0, numero, Repris: false, PersonneMoraleSupposee: siren.Length == 0));
    }

    /// <summary>Le non-inscrit cree ou repris est retenu, comme par « Retenir », et le message le dit.</summary>
    private void RetenirCree(CommandeRecue c, EntiteRapprochee nonInscrit, NonInscritCree cree)
    {
        Retenir(nonInscrit);
        RefusCreation = null;
        Message = (MessageCreation(cree, TraitementCommandes.Groupe(c.Famille) == FamilleCommande.EtatEndettement), "succes");
    }

    /// <summary>Ce que l'agent lit apres « Créer » : le numero du non-inscrit, cree ou repris, et qu'il est retenu ; sans SIREN, la phrase
    /// de NéoRIG qui fait verifier la personne morale (MessageDeCreation, ActionsNonInscritRapprochement.cs).</summary>
    internal static string MessageCreation(NonInscritCree cree, bool debiteur)
    {
        var retenu = $"il est retenu comme {(debiteur ? "débiteur" : "dossier concerné")}.";
        return cree.Repris
            ? $"Non-inscrit {cree.Numero} repris : il existait déjà pour ce SIREN, rien n'a été créé ; {retenu}"
            : $"Non-inscrit {cree.Numero} créé : {retenu}" + (cree.PersonneMoraleSupposee ? " " + NonInscritCree.PersonneMoraleSupposeeAVerifier : "");
    }

    /// <summary>Rien au SIREN ni au nom recus ; « ni non-inscrit » seulement quand la recherche qui les lit a repondu.</summary>
    private string Introuvable(CommandeRecue c)
    {
        var ni = PannePropositions is null ? " ni non-inscrit" : "";
        var siren = TraitementCommandes.Chiffres(c.Siren);
        var nom = c.Denomination.Trim();
        if (siren.Length == 0 && nom.Length == 0) return "la commande ne porte ni SIREN ni nom.";
        if (siren.Length == 0) return $"aucun SIREN reçu, et aucun dossier{ni} du greffe ne s'appelle « {nom} ».";
        var numero = siren.Length == 9 && !VraisemblanceDossier.SirenValide(siren)
            ? $"le SIREN {TraitementCommandes.FormaterSiren(siren)} est faux (sa clé de contrôle ne correspond pas)"
            : $"le SIREN {TraitementCommandes.FormaterSiren(siren)} n'est dans aucun dossier{ni} du greffe";
        return numero + (nom.Length == 0 ? ", et la commande ne porte pas de nom." : $", et aucun dossier{ni} ne s'appelle « {nom} ».");
    }
}
