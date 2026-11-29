using System.Globalization;
using System.Text.Json;
using RigV3.Contrats.EcransGeneres;
using RigV3.Contrats.EcransMain;

namespace RigV3Desktop.Pont;

/// <summary>
/// L'ecran PROC_ACTUALITES BRANCHE SUR UN GREFFE (mode « serveur ») : lot 5 du plan « Copie de dev de RIG v3 enrichie »
/// (29/11/2026). Le lot 3 a repris les tables NEWS_RIG / NEWS_RIG_GREFFE de COMMUN_RIG dans le schema commun de la base du greffe.
/// La liste : celles que l'accueil du greffe montre ce jour (<see cref="ActualitesAsync"/>, Serveur/Socle/EcransMain/
/// LectureActualitesGreffe.cs) ; « Publier » = « Ajouter une actualite » de RIG v2 (<see cref="CreerAsync"/>) ; « Retirer » =
/// « Modifier une actualite » en decochant « Actualite activee » (<see cref="ModifierAsync"/>) : une nouvelle version inactive,
/// l'ancienne obsolete (Serveur/Socle/EcransMain/EcritureActualites.cs). Sans serveur : le fichier partage (Pont/EcranActualites.cs).
/// Fichier a part : tests/ActualitesCheck compile Pont/EcranActualites.cs seul, sans le client du serveur ni les contrats.
/// </summary>
public static partial class EcranActualites
{
    [JSInvokable("EcranActualites.Ouvrir")]
    public static Task<VueActualites> Ouvrir() => OuvrirAsync(ClientServeur.Actif, SessionAgent.CodeGreffe);

    /// <summary>Ouvre l'ecran sur <paramref name="serveur"/> et le greffe <paramref name="greffe"/> : les actualites de la base ; sans
    /// serveur, le fichier partage (la demonstration).</summary>
    public static async Task<VueActualites> OuvrirAsync(ClientServeur? serveur, string? greffe)
    {
        if (serveur is null) return Ouvrir(new DepotActualites());
        var session = new SessionActualites(serveur, greffe);
        await session.RechargerDeLaBaseAsync();
        return session.Vue(Sessions.Ouvrir(session));
    }

    /// <summary>Un geste de l'ecran ; « Publier » et « Retirer » d'une session branchee vont au serveur, puis la liste est relue.</summary>
    [JSInvokable("EcranActualites.Agir")]
    public static async Task<VueActualites> AgirAsync(string session, string geste, JsonElement valeur)
    {
        var s = Sessions.Lire(session);
        await s.AgirAsync(geste, valeur);
        return s.Vue(session);
    }

    /// <summary>Les actualites du greffe <paramref name="greffe"/> lues dans sa base (null serveur : « demo », rien de lu).</summary>
    public static Task<LectureEcranMain<ActualitesLues>> ActualitesAsync(ClientServeur? serveur, string? greffe)
        => LectureEcransMain.LireAsync(serveur, greffe, "les actualités du greffe", (s, g) =>
            s.LireAsync<ActualitesLues>(RoutesEcransMain.Pour(RoutesActualites.Actualites, g)));

    /// <summary>« Ajouter une actualite » : les <paramref name="valeurs"/> par cle <see cref="ChampsActualite"/>.</summary>
    public static Task<ResultatGeste> CreerAsync(ClientServeur? serveur, string? greffe, IReadOnlyDictionary<string, string> valeurs)
        => GesteAsync(serveur, greffe, new GesteEcran(TypeGeste.Creer, [], valeurs));

    /// <summary>« Modifier une actualite » <paramref name="id"/> : les champs changes seulement.</summary>
    public static Task<ResultatGeste> ModifierAsync(ClientServeur? serveur, string? greffe, int id, IReadOnlyDictionary<string, string> valeurs)
        => GesteAsync(serveur, greffe, new GesteEcran(TypeGeste.Modifier, [id.ToString(CultureInfo.InvariantCulture)], valeurs));

    private static async Task<ResultatGeste> GesteAsync(ClientServeur? serveur, string? greffe, GesteEcran geste)
    {
        if (serveur is null || string.IsNullOrWhiteSpace(greffe))
            return new ResultatGeste(false, $"{EcranGenere.Demonstration} : RIG n'est pas branché sur la base d'un greffe.") { SansEcrivain = true };
        return await EcranGenere.EnvoyerGesteAsync(serveur, greffe, RoutesEcransMain.Pour(RoutesActualites.Gestes, greffe), geste);
    }
}

/// <summary>La session de l'ecran branchee sur un greffe : la meme saisie, envoyee aux gestes de RIG v2.</summary>
public sealed partial class SessionActualites
{
    /// <summary>D'ou viennent les actualites d'une session branchee.</summary>
    public const string SourceBase =
        "Actualités du greffe lues dans sa base (tables NEWS_RIG et NEWS_RIG_GREFFE de RIG v2) : celles que l'accueil montre ce jour. " +
        "« Retirer » désactive l'actualité, comme « Modifier » de RIG v2 avec « Actualité activée » décochée. " +
        "Non repris de RIG v2 : la correction du texte d'une actualité par « Modifier », « Dupliquer » et, réservés à Amitel, " +
        "« Supprimer », « Versions suivantes » et « Versions précédentes ».";

    /// <summary>Les types qu'un greffe saisit dans RIG v2 (TypeNewsRig.cs:12-24, ListeTypeNewsGreffe :37-41) et Amitel en plus, avec la
    /// couleur V3 la plus proche et la description de la V2 en infobulle.</summary>
    private static readonly Dictionary<string, TypeActualiteVue> TypesV2 = new(StringComparer.Ordinal)
    {
        ["INCIDENT"] = new("INCIDENT", "Incident", "act-panne", "Signalement d'un dysfonctionnement de RIG ou au sein du greffe"),
        ["INFO"] = new("INFO", "Info", "act-info", "Information sur le fonctionnement de RIG ou sur des événements ponctuels au sein du greffe"),
        ["ALERTE"] = new("ALERTE", "Alerte", "act-fraude", "Alerte sur une information importante concernant Rig ou le greffe"),
        ["LETTRE_RIG"] = new("LETTRE_RIG", "Lettre RIG", "act-procedure", "Document regroupant toutes les évolutions et corrections de bug concernant d'une livraison"),
        ["LIVRAISON"] = new("LIVRAISON", "Livraison", "act-retabli", "Confirmation d'une livraison Rig"),
        ["LIVRAISON_ANNONCE"] = new("LIVRAISON_ANNONCE", "Annonce de livraison", "act-retabli", "Annonce d'une livraison Rig à venir"),
    };

    private readonly ClientServeur? Serveur;
    private readonly string? Greffe;

    // Ce que la base rend, son mode et son motif.
    private ActualiteLue[] LuesEnBase = [];
    private string[] TypesSaisis = [];
    private string Mode = LectureEcransMain.Demo;
    private string? MotifLecture;

    private bool Branchee => Serveur is not null;

    /// <summary>Une session branchee : saisie de RIG v2 (debut aujourd'hui, sans date de fin, ETP_SAISIE_NEWS.cs:67), type INFO.</summary>
    internal SessionActualites(ClientServeur serveur, string? greffe)
    {
        Serveur = serveur;
        Greffe = greffe;
        Type = "INFO";
        Auteur = string.Empty;
        Jours = 0;
    }

    partial void VueBranchee(string session, ref VueActualites? vue)
    {
        if (!Branchee) return;
        vue = new VueActualites(session, Titre, Message, Type, Auteur, Jours.ToString(CultureInfo.InvariantCulture),
            Mode == "serveur" && !string.IsNullOrWhiteSpace(Titre) && !string.IsNullOrWhiteSpace(Message),
            TypesSaisis.Select(t => TypesV2.GetValueOrDefault(t) ?? new TypeActualiteVue(t, t, "act-info", t)).ToArray(),
            Compte_rendu, StatutRendu, Greffe is null ? "" : $"Base du greffe {Greffe}",
            LuesEnBase.Select(LigneDeLaBase).ToArray(), SourceBase, Mode, MotifLecture);
    }

    /// <summary>Une actualite de la base, aux colonnes de l'ecran : type, libelle, description, auteur (le compte Windows que RIG v2
    /// ecrit), debut et fin (« — » sans fin).</summary>
    private static LigneActualite LigneDeLaBase(ActualiteLue a)
    {
        var type = TypesV2.GetValueOrDefault(a.Type);
        return new LigneActualite(type?.Filet ?? "act-info", type?.Libelle ?? a.Type, a.Libelle, a.Description, a.Auteur,
            a.DateDebut.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture),
            a.DateFin is { } fin ? fin.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture) : "—", false, a.Id, a.PourquoiPas);
    }

    /// <summary>Relit les actualites du greffe dans sa base (session branchee).</summary>
    internal async Task RechargerDeLaBaseAsync()
    {
        var lu = await EcranActualites.ActualitesAsync(Serveur, Greffe);
        Mode = lu.Mode;
        MotifLecture = lu.Message;
        LuesEnBase = lu.Valeur?.Lignes ?? [];
        TypesSaisis = lu.Valeur?.Types ?? [];
        if (lu.Valeur is { GreffeV2: null })
            MotifLecture = "La base de ce greffe n'a jamais reçu la reprise des bases communes (RigV3.Transfert commun) : aucune actualité à lire.";
    }

    /// <summary>Un geste ; branchee, « Publier » et « Retirer » sont joues par le serveur puis la liste est relue.</summary>
    internal async Task AgirAsync(string geste, JsonElement valeur)
    {
        if (!Branchee) { Agir(geste, valeur); return; }
        switch (geste)
        {
            case "Publier": await PublierEnBaseAsync(); break;
            case "Retirer": await RetirerEnBaseAsync(valeur.GetInt32()); break;
            // Le type de RIG v2 ne fixe pas de duree (sa saisie n'a qu'une date de fin, vide par defaut).
            case "ChoisirType": Type = Texte(valeur); break;
            default: Agir(geste, valeur); break;
        }
    }

    /// <summary>« Ajouter une actualite » de RIG v2 : libelle, description, type, debut aujourd'hui, fin dans <see cref="Jours"/> jours
    /// (0 : sans fin), activee.</summary>
    private async Task PublierEnBaseAsync()
    {
        var aujourdhui = DateTime.Today;
        var valeurs = new Dictionary<string, string>
        {
            [ChampsActualite.Type] = Type,
            [ChampsActualite.Libelle] = Titre.Trim(),
            [ChampsActualite.Description] = Message.Trim(),
            [ChampsActualite.Du] = aujourdhui.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
            [ChampsActualite.Au] = Jours > 0 ? aujourdhui.AddDays(Jours).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) : "",
            [ChampsActualite.Activee] = bool.TrueString,
        };
        var r = await EcranActualites.CreerAsync(Serveur, Greffe, valeurs);
        CompteRendu(r);
        if (r.Fait) { Titre = string.Empty; Message = string.Empty; }
        await RechargerDeLaBaseAsync();
    }

    /// <summary>« Modifier une actualite » de RIG v2, « Actualite activee » decochee : elle quitte l'accueil du greffe.</summary>
    private async Task RetirerEnBaseAsync(int rang)
    {
        if (rang < 0 || rang >= LuesEnBase.Length) return;
        var r = await EcranActualites.ModifierAsync(Serveur, Greffe, LuesEnBase[rang].Id,
            new Dictionary<string, string> { [ChampsActualite.Activee] = bool.FalseString });
        CompteRendu(r);
        await RechargerDeLaBaseAsync();
    }

    private void CompteRendu(ResultatGeste r)
    {
        Compte_rendu = r.Fait ? r.Message : $"Refusé : {r.Message}";
        StatutRendu = r.Fait ? "ok" : "alerte";
    }
}
