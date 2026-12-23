using System.Globalization;
using System.Text.Json;
using RigV3.Contrats.EcransGeneres;
using RigV3.Contrats.EcransMain;

namespace RigV3Desktop.Pont;

/// <summary>
/// L'ecran PROC_ACTUALITES BRANCHE SUR UN GREFFE (mode « serveur ») : lot 5 du plan « Copie de dev de RIG v3 enrichie »
/// (29/11/2026). Le lot 3 a repris les tables NEWS_RIG / NEWS_RIG_GREFFE de COMMUN_RIG dans le schema commun de la base du greffe.
/// La liste : celles que l'accueil du greffe montre ce jour (<see cref="ActualitesAsync"/>, Serveur/Socle/EcransMain/
/// LectureActualitesGreffe.cs) ; « Publier » = « Ajouter une actualite » de RIG v2 (<see cref="CreerAsync"/>) ; « Modifier » reprend
/// une actualite dans le formulaire, « Enregistrer » ecrit la correction (<see cref="ModifierAsync"/> : une nouvelle version, l'ancienne
/// obsolete) ; « Dupliquer » reprend sa copie, « Publier » l'ecrit (<see cref="CreerAsync"/> avec copieDe : une actualite neuve) ;
/// « Retirer » = « Modifier une actualite » en decochant « Actualite activee » : une nouvelle version inactive, l'ancienne obsolete
/// (Serveur/Socle/EcransMain/EcritureActualites.cs). Sans serveur : le fichier partage (Pont/EcranActualites.cs).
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

    [JSInvokable("EcranActualites.Rouvrir")]
    public static Task<VueActualites> Rouvrir(JsonElement reprise) => RouvrirAsync(ClientServeur.Actif, SessionAgent.CodeGreffe, reprise);

    /// <summary>Rouvre l'ecran avec l'actualite que l'agent ecrivait quand le programme s'est ferme : les actualites sont relues, son texte
    /// est repose dessus, rien n'est publie.</summary>
    public static async Task<VueActualites> RouvrirAsync(ClientServeur? serveur, string? greffe, JsonElement reprise)
    {
        if (serveur is null) return Rouvrir(new DepotActualites(), reprise);
        var session = new SessionActualites(serveur, greffe);
        await session.RechargerDeLaBaseAsync();
        session.Reposer(reprise);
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

    /// <summary>« Ajouter une actualite » : les <paramref name="valeurs"/> par cle <see cref="ChampsActualite"/> ; avec
    /// <paramref name="copieDe"/>, « Dupliquer... » cette actualite (une actualite neuve, partie de sa copie).</summary>
    public static Task<ResultatGeste> CreerAsync(ClientServeur? serveur, string? greffe, IReadOnlyDictionary<string, string> valeurs, int? copieDe = null)
        => GesteAsync(serveur, greffe, new GesteEcran(TypeGeste.Creer, copieDe is { } c ? [c.ToString(CultureInfo.InvariantCulture)] : [], valeurs));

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
        "« Modifier » la corrige comme RIG v2 (une nouvelle version, l'ancienne devient obsolète), « Dupliquer » en publie une copie " +
        "pour ce greffe, « Retirer » la désactive (« Modifier » avec « Actualité activée » décochée). " +
        "Non repris de RIG v2 : l'historique des versions déplié dans la liste et, réservés à Amitel, « Supprimer », " +
        "« Versions suivantes » et « Versions précédentes ».";

    /// <summary>Ce que le formulaire saisit (VueActualites.Edition).</summary>
    private const string Ajout = "ajout", Modification = "modification", Duplication = "duplication";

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

    // La saisie de RIG v2 au-dela du libelle, de la description et du type (OPE_SAISIE.Designer.cs:115-184) : « Du », « Au » (vide :
    // sans fin), le lien et « Actualite activee » -- reprise de l'actualite et renvoyee telle quelle : l'ecran n'a pas la case,
    // « Retirer » la decoche ; et ce qu'elle saisit : une actualite neuve, la modification d'une actualite (EnCours : son
    // identifiant) ou la copie d'une actualite (EnCours : l'actualite copiee).
    private string Du = string.Empty;
    private string Au = string.Empty;
    private string Lien = string.Empty;
    private bool Activee = true;
    private string Edition = Ajout;
    private int? EnCours;

    private bool Branchee => Serveur is not null;

    /// <summary>Une session branchee : saisie de RIG v2 (debut aujourd'hui, sans date de fin, ETP_SAISIE_NEWS.cs:67), type INFO.</summary>
    internal SessionActualites(ClientServeur serveur, string? greffe)
    {
        Serveur = serveur;
        Greffe = greffe;
        Auteur = string.Empty;
        Jours = 0;
        Vider();
    }

    partial void VueBranchee(string session, ref VueActualites? vue)
    {
        if (!Branchee) return;
        vue = new VueActualites(session, Titre, Message, Type, Auteur, Jours.ToString(CultureInfo.InvariantCulture),
            Mode == "serveur" && !string.IsNullOrWhiteSpace(Titre) && !string.IsNullOrWhiteSpace(Message),
            TypesSaisis.Select(t => TypesV2.GetValueOrDefault(t) ?? new TypeActualiteVue(t, t, "act-info", t)).ToArray(),
            Compte_rendu, StatutRendu, Greffe is null ? "" : $"Base du greffe {Greffe}",
            LuesEnBase.Select(LigneDeLaBase).ToArray(), SourceBase, Mode, MotifLecture, Edition, Du, Au, Lien, Activee);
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

    /// <summary>Un geste ; branchee, « Publier », « Enregistrer » et « Retirer » sont joues par le serveur puis la liste est relue.</summary>
    internal async Task AgirAsync(string geste, JsonElement valeur)
    {
        if (!Branchee) { Agir(geste, valeur); return; }
        if (geste is not ("Retirer" or "Publier" or "Enregistrer")) EnAttente = null;
        switch (geste)
        {
            // « Publier » enregistre une actualite neuve ou la copie en cours ; « Enregistrer », la modification en cours.
            case "Publier":
            case "Enregistrer": await EnregistrerEnBaseAsync(geste); break;
            case "Retirer": await RetirerEnBaseAsync(valeur.GetInt32()); break;
            case "Modifier": Reprendre(valeur.GetInt32(), Modification); break;
            case "Dupliquer": Reprendre(valeur.GetInt32(), Duplication); break;
            case "Annuler": Vider(); Compte_rendu = string.Empty; break;
            // Le type de RIG v2 ne fixe pas de duree (sa saisie n'a qu'une date de fin, vide par defaut).
            case "ChoisirType": Type = Texte(valeur); break;
            case "Du": Du = Texte(valeur).Trim(); break;
            case "Au": Au = Texte(valeur).Trim(); break;
            case "Lien": Lien = Texte(valeur); break;
            default: Agir(geste, valeur); break;
        }
    }

    /// <summary>La saisie d'une actualite neuve : celle de CreateNews(…, DateTime.Today, true, …) (ETP_SAISIE_NEWS.cs:67), type INFO.</summary>
    private void Vider()
    {
        Titre = string.Empty;
        Message = string.Empty;
        Type = "INFO";
        Du = DateTime.Today.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        Au = string.Empty;
        Lien = string.Empty;
        Activee = true;
        Edition = Ajout;
        EnCours = null;
        Departir();
    }

    // ---- ce que l'agent ecrit, garde a la fermeture du programme (Pont/EcranActualites.cs, SaisieActualite)

    partial void ChampsBranches(Dictionary<string, string> champs)
    {
        if (!Branchee) return;
        (champs["du"], champs["au"], champs["lien"]) = (Du, Au, Lien);
    }

    partial void PoserChampsBranches(IReadOnlyDictionary<string, string> champs)
    {
        if (!Branchee) return;
        (Du, Au, Lien) = (champs.GetValueOrDefault("du", Du), champs.GetValueOrDefault("au", Au), champs.GetValueOrDefault("lien", Lien));
    }

    partial void EditionBranchee(ref SaisieActualite saisie)
    {
        if (Branchee && Edition != Ajout) saisie = saisie with { Edition = Edition, Id = EnCours };
    }

    partial void TitresBranches(ref IEnumerable<string> titres)
    {
        if (Branchee) titres = LuesEnBase.Select(a => a.Libelle.Trim());
    }

    /// <summary>
    /// L'actualite que l'agent modifiait ou dupliquait est RELUE, ses corrections reposees dessus. Une version neuve ou un retrait fait
    /// entre-temps change son identifiant (« Modifier » de RIG v2) : l'ecran le dit et garde ses corrections dans une actualite neuve, qu'il
    /// ne publie pas sans la relire. La liste n'a pas pu etre lue : la saisie attend, intacte.
    /// </summary>
    partial void RetrouverBranchee(SaisieActualite saisie, ref string? avis, ref bool attendre)
    {
        if (!Branchee || saisie.Edition is not (Modification or Duplication) || saisie.Id is not { } id) return;
        if (Mode != "serveur")
        {
            (avis, attendre) = ("Votre saisie est gardée : rouvrez l'écran quand la base du greffe répond.", true);
            return;
        }
        var rang = Array.FindIndex(LuesEnBase, a => a.Id == id);
        if (rang >= 0 && (saisie.Edition == Duplication || LuesEnBase[rang].PourquoiPas.Length == 0)) Reprendre(rang, saisie.Edition);
        else avis = $"L'actualité {id} a été modifiée ou retirée entre-temps : vos corrections sont ici, dans une actualité neuve. Relisez la liste avant de publier.";
    }

    /// <summary>« Modifier... » ou « Dupliquer... » de RIG v2 (OPE_RESULTAT.ModifierNews / DupliquerNews) : le formulaire reprend
    /// l'actualite de la liste telle que la base la tient (ETP_SAISIE_NEWS.DoChargerDonnees, _CloneNewsRig).</summary>
    private void Reprendre(int rang, string edition)
    {
        if (rang < 0 || rang >= LuesEnBase.Length) return;
        var a = LuesEnBase[rang];
        // « Modifier... » se grise avec la raison de RIG v2 (OPE_RESULTAT._SelectionChanged :265-311) ; « Dupliquer... » est ouvert a tous.
        if (edition == Modification && a.PourquoiPas.Length > 0) { Compte_rendu = $"Refusé : {a.PourquoiPas}"; StatutRendu = "alerte"; return; }
        Titre = a.Libelle;
        Message = a.Description;
        // Un type que l'agent ne saisit pas (LETTRE_RIG pour un greffe, ETP_SAISIE_NEWS.cs:95-97, ou hors de la liste de RIG v2) : la
        // copie le laisse a choisir ; la modification le garde, le serveur ne controle qu'un type change.
        Type = edition == Duplication && !TypesSaisis.Contains(a.Type, StringComparer.Ordinal) ? string.Empty : a.Type;
        Du = a.DateDebut.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        Au = a.DateFin?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) ?? string.Empty;
        Lien = a.Lien;
        Activee = a.Activee;
        Edition = edition;
        EnCours = a.Id;
        Departir();
        Compte_rendu = edition == Modification
            ? $"Modification de l'actualité {a.Id} : corrigez-la puis « Enregistrer » (une nouvelle version remplacera celle-ci)."
            : $"Copie de l'actualité {a.Id} : corrigez-la puis « Publier » (une actualité neuve pour ce greffe).";
        StatutRendu = "ok";
    }

    /// <summary>« Ajouter une actualite », « Dupliquer... » ou « Modifier... » de RIG v2 : la saisie entiere (libelle, description,
    /// type, Du, Au, lien, activee), comme OPE_SAISIE la sauve.</summary>
    private async Task EnregistrerEnBaseAsync(string geste)
    {
        if (geste == "Enregistrer" && Edition != Modification)
        {
            Compte_rendu = "Refusé : choisissez « Modifier » sur une actualité de la liste avant d'enregistrer.";
            StatutRendu = "alerte";
            return;
        }
        var valeurs = new Dictionary<string, string>
        {
            [ChampsActualite.Type] = Type,
            [ChampsActualite.Libelle] = Titre.Trim(),
            [ChampsActualite.Description] = Message.Trim(),
            [ChampsActualite.Du] = Du,
            [ChampsActualite.Au] = Au,
            [ChampsActualite.Lien] = Lien.Trim(),
            [ChampsActualite.Activee] = Activee.ToString(),
        };
        var r = Edition == Modification
            ? await EcranActualites.ModifierAsync(Serveur, Greffe, EnCours!.Value, valeurs)
            : await EcranActualites.CreerAsync(Serveur, Greffe, valeurs, Edition == Duplication ? EnCours : null);
        CompteRendu(r);
        if (r.Fait) Vider();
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
