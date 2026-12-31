using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;

namespace RigV3Desktop;

/// <summary>Un theme d'affichage : son code (valeur de <c>data-rig-theme</c>,
/// un bloc de rig-charte.css), son libelle dans la liste des reglages, et son
/// fond de page (<c>--rig-fond</c>), que la fenetre WPF reprend autour du
/// WebView. CharteCheck verifie que chaque fond suit la feuille.</summary>
public sealed record ThemeRig(string Code, string Libelle, string Fond);

/// <summary>
/// Les themes proposes dans Reglages &gt; Affichage. Une seule liste fait foi :
/// la liste deroulante, le fond de la fenetre et le banc CharteCheck la lisent,
/// et chaque entree a son bloc <c>[data-rig-theme="code"]</c> dans rig-charte.css.
/// Violet, orange et argile viennent des maquettes jointes le 18/11/2026 ; les
/// quatre roses, du /draft « theme girly rose » du 11/12/2026 (conv-2474) ; les
/// vingt tableaux vivants, de la demande du 17/12/2026 (conv-2681).
/// </summary>
public static class ThemesRig
{
    public const string Defaut = "clair";

    public static readonly IReadOnlyList<ThemeRig> Tous =
    [
        // Les neuf matieres portent le nom de leur fond, comme les tableaux (21/12/2026). Avant : Clair, Sombre,
        // Violet pilules, Noir et orange, Argile et corail, Barbie, Petale poudre, Rose et noir, Nuit framboise.
        new("clair",     "Marbre blanc",     "#EEF0F4"),
        new("sombre",    "Soie bleu nuit",   "#1E1E1E"),
        new("violet",    "Encre bleue",      "#F3F4F8"),
        new("orange",    "Prairie",          "#EFEFF0"),
        new("argile",    "Papier découpé",   "#E6E1DB"),
        new("barbie",    "Lagon rose",       "#FFF0F7"),
        new("petale",    "Marbre rose",      "#FAF1F2"),
        new("rosenoir",  "Encre rose",       "#F6EFF0"),
        new("framboise", "Soie framboise",   "#221A1F"),

        // Les vingt tableaux vivants (17/12/2026, conv-2681) : dix de jour, dix de nuit. Leur fond est calcule (npm run charte).
        new("sakura",    "Cerisier",        "#FCF4F6"),
        new("glycine",   "Glycine",         "#F9F5FC"),
        new("nuages",    "Mer de nuages",   "#FFF4EE"),
        new("dunes",     "Dunes",           "#FFF2E7"),
        new("glacier",   "Glacier",         "#EFF9FB"),
        new("nympheas",  "Nymphéas",        "#F5F4FA"),
        new("fresque",   "Fresque",         "#FBF7EE"),
        new("porcelaine", "Porcelaine",     "#F8F9FC"),
        new("kintsugi",  "Kintsugi",        "#F2F8F2"),
        new("paravent",  "Paravent d'or",   "#FDF5DF"),
        new("laque",     "Laque et nacre",  "#15110E"),
        new("bouquet",   "Nature morte",    "#151719"),
        new("paon",      "Plumes de paon",  "#0B1C1E"),
        new("amethyste", "Améthyste",       "#1D112C"),
        new("automne",   "Érables",         "#210F0C"),
        new("foret",     "Forêt ancienne",  "#101E14"),
        new("vague",     "Vague",           "#092122"),
        new("abysses",   "Abysses",         "#09182C"),
        new("aurore",    "Aurore boréale",  "#0C1B21"),
        new("etoiles",   "Voie lactée",     "#12152A"),
    ];

    /// <summary>Le theme d'un code ; un code inconnu ou vide rend le clair.</summary>
    public static ThemeRig De(string? code)
        => Tous.FirstOrDefault(t => t.Code == code) ?? Tous[0];
}

/// <summary>Pose d'une tuile sur la grille de l'accueil (12 colonnes).</summary>
public sealed class PoseTuile
{
    public int Colonne { get; set; } = 1;
    public int Ligne { get; set; } = 1;
    public int Largeur { get; set; } = 4;
    public int Hauteur { get; set; } = 2;
    public bool Visible { get; set; } = true;

    /// <summary>
    /// Rang d'empilement : la DERNIERE tuile manipulee passe devant les
    /// autres. Sans lui, deux tuiles qui se chevauchent s'empilent dans
    /// l'ordre du code et celle qu'on vient de bouger peut se retrouver
    /// dessous.
    /// </summary>
    public int Ordre { get; set; }
}

/// <summary>Un widget posé : sa place en cases, (0, 0) en haut à gauche, L colonnes sur H lignes.</summary>
public sealed record PlaceWidget(string Id, int X, int Y, int L, int H);

/// <summary>Ce que l'agent a rangé et noté, retenu dans accueil.json et dans ses préférences (AccueilEtat.Grille).</summary>
public sealed class GrilleAccueil
{
    public const int Colonnes = 12, Lignes = 6, Mini = 2;

    /// <summary>Les widgets de la page (web/src/accueil/nouveau/contenus.tsx).</summary>
    public static readonly IReadOnlyList<string> Widgets =
        ["taches", "delais", "audiences", "ordonnances", "collegues", "arrivees", "actualites", "note", "performance", "favoris", "equipe", "alertes"];

    public static readonly IReadOnlyList<string> Metiers = ["formalites", "tribunal", "comptabilite", "responsable"];

    /// <summary>Vide : l'agent n'a rien choisi, son service décide (WidgetsAccueil.MetierPropose).</summary>
    public string Metier { get; set; } = string.Empty;
    public List<PlaceWidget> Places { get; set; } = [];
    public string Note { get; set; } = string.Empty;
    /// <summary>Le jour et l'heure du rappel, « 2026-12-17T16:00 » ; vide sans rappel.</summary>
    public string Rappel { get; set; } = string.Empty;
    /// <summary>Le jour des tâches cochées : le lendemain, elles reviennent toutes.</summary>
    public string JourCoche { get; set; } = string.Empty;
    public List<string> Cochees { get; set; } = [];

    /// <summary>Le pense-bête est une note, pas un document.</summary>
    public const int NoteAuPlus = 2000;

    public string[] CocheesLe(DateTime jour) => JourCoche == Jour(jour) ? [.. Cochees] : [];

    public void Cocher(string tache, DateTime jour)
    {
        if (JourCoche != Jour(jour)) { JourCoche = Jour(jour); Cochees.Clear(); }
        if (!Cochees.Remove(tache)) Cochees.Add(tache);
    }

    /// <summary>Retient la grille reçue de la page. Elle est vérifiée ici aussi : une grille abîmée ne s'écrit jamais.</summary>
    public void Poser(string metier, IReadOnlyList<PlaceWidget> places)
    {
        if (!Metiers.Contains(metier)) throw new InvalidOperationException($"Grille de départ inconnue : {metier}.");
        for (var i = 0; i < places.Count; i++)
        {
            var p = places[i];
            if (!Widgets.Contains(p.Id)) throw new InvalidOperationException($"Widget inconnu de l'accueil : {p.Id}.");
            if (p.X < 0 || p.Y < 0 || p.L < Mini || p.H < Mini || p.X + p.L > Colonnes || p.Y + p.H > Lignes)
                throw new InvalidOperationException($"Le widget {p.Id} sort de la grille.");
            for (var j = 0; j < i; j++)
            {
                var q = places[j];
                if (q.Id == p.Id || (p.X < q.X + q.L && q.X < p.X + p.L && p.Y < q.Y + q.H && q.Y < p.Y + p.H))
                    throw new InvalidOperationException($"Les widgets {q.Id} et {p.Id} se chevauchent.");
            }
        }
        Metier = metier;
        Places = [.. places];
    }

    public void Noter(string note, string rappel)
    {
        if (rappel.Length > 0 && !DateTime.TryParseExact(rappel, "yyyy-MM-ddTHH:mm", CultureInfo.InvariantCulture, DateTimeStyles.None, out _))
            throw new InvalidOperationException($"Rappel illisible : {rappel}.");
        Note = note.Length > NoteAuPlus ? note[..NoteAuPlus] : note;
        Rappel = rappel;
    }

    private static string Jour(DateTime d) => d.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
}

/// <summary>Ou se pose une fenetre detachee : coin haut-gauche et taille,
/// en pixels d'ecran.</summary>
public sealed class PoseFenetre
{
    public double Gauche { get; set; }
    public double Haut { get; set; }
    public double Largeur { get; set; }
    public double Hauteur { get; set; }

    /// <summary>
    /// La fenetre etait AGRANDIE quand on l'a fermee (demande du 08/12/2026 : « faut que ca se souvienne si je
    /// l'ai maximisee »). Gauche/Haut/Largeur/Hauteur gardent alors sa place NORMALE, posee sur l'ecran ou elle
    /// etait agrandie : elle s'y rouvre agrandie, et y revient a sa taille normale quand on la restaure.
    /// Absent d'un accueil.json plus ancien : faux, la fenetre se rouvre a sa taille normale comme avant.
    /// </summary>
    public bool Agrandie { get; set; }
}

/// <summary>Une ouverture d affaire, horodatee a l instant du clic.</summary>
public sealed class ConsultationAffaire
{
    public string Numero { get; set; } = string.Empty;
    public string Objet { get; set; } = string.Empty;
    public string Siren { get; set; } = string.Empty;
    public string Type { get; set; } = "RCS";
    public string Statut { get; set; } = "neutre";
    public DateTime Quand { get; set; }

    /// <summary>« il y a 4 min », « hier 15:20 » — lu, pas calcule a l ecran.</summary>
    public string Depuis
    {
        get
        {
            var ecart = DateTime.Now - Quand;
            if (ecart.TotalMinutes < 1) return "a l instant";
            if (ecart.TotalMinutes < 60) return $"il y a {(int)ecart.TotalMinutes} min";
            if (ecart.TotalHours < 24) return $"il y a {(int)ecart.TotalHours} h";
            if (ecart.TotalDays < 2) return $"hier {Quand:HH:mm}";
            return Quand.ToString("dd/MM/yyyy HH:mm");
        }
    }
}

/// <summary>Un dossier RCS ouvert depuis l ecran « Ouvrir un dossier ».</summary>
public sealed class DossierOuvert
{
    public string Numero { get; set; } = string.Empty;
    public string Siren { get; set; } = string.Empty;
    public string Denomination { get; set; } = string.Empty;
    public string Forme { get; set; } = string.Empty;
    public DateTime Immatriculation { get; set; }
    public decimal Capital { get; set; }
    public string Monnaie { get; set; } = "EUR";
    public string Origine { get; set; } = string.Empty;
    public string Statut { get; set; } = "action";

    /// <summary>Le code du greffe dont la base a rendu ce dossier RCS (recherche de la palette avec le serveur,
    /// Metier/AffairesOuvertes.cs, OuvrirDeLaBase) ; vide : un dossier ne de la demonstration. <see cref="Origine"/> est
    /// la porte d'entree saisie a l'ouverture (guichet unique, greffe), pas la provenance du dossier.</summary>
    public string Greffe { get; set; } = string.Empty;

    /// <summary>Le libelle sous lequel l affaire apparait dans la recherche.</summary>
    public string Objet => "Immatriculation - " + Denomination;
}

/// <summary>
/// Ce que l'accueil doit retenir d'une session a l'autre : ou sont posees
/// les tuiles, lesquelles sont allumees, et quelles alertes sont ecoutees.
/// Un fichier JSON dans le profil utilisateur suffit : rien ici n'a besoin
/// de la base.
/// </summary>
public sealed class AccueilEtat
{
    /// <summary>Les dossiers RCS ouverts pendant les sessions precedentes, du
    /// plus recent au plus ancien.</summary>
    public List<DossierOuvert> DossiersOuverts { get; set; } = new();

    /// <summary>
    /// Le theme d'affichage choisi (code de <see cref="ThemesRig"/>), conserve
    /// d'une session a l'autre : le greffier qui travaille en clair ne doit pas
    /// rebasculer a chaque ouverture. Demande du 17/09/2026 : le CLAIR est le
    /// theme par defaut. Depuis le 18/11/2026 le choix porte sur plus de deux
    /// themes : un code inconnu (fichier abime, theme retire) retombe sur le
    /// clair au lieu de laisser la page sans couleurs.
    /// </summary>
    public string Theme
    {
        get => theme;
        set => theme = ThemesRig.De(value).Code;
    }
    private string theme = ThemesRig.Defaut;

    /// <summary>Les codes de <see cref="Panneaux"/>. « theme » (Selon le theme) : fonces, a la teinte du theme ; « clair » :
    /// blancs ; « sombre » : noirs ; « verre » : la surface du theme, translucide.</summary>
    public static readonly IReadOnlyList<string> MatieresPanneaux = ["theme", "clair", "sombre", "verre"];

    /// <summary>Les panneaux d'un profil neuf : clairs, comme son theme (<see cref="ThemesRig.Defaut"/>).</summary>
    public const string PanneauxParDefaut = "clair";

    /// <summary>
    /// La matiere des panneaux du nouvel accueil (widgets, dock, recherche, menus), choisie A COTE du theme
    /// (19/12/2026, conv-2845) : un theme sombre peut avoir des panneaux clairs, un tableau des panneaux de verre.
    /// Un code inconnu retombe sur <see cref="PanneauxParDefaut"/>.
    /// </summary>
    public string Panneaux
    {
        get => panneaux;
        set => panneaux = MatieresPanneaux.Contains(value) ? value : PanneauxParDefaut;
    }
    private string panneaux = PanneauxParDefaut;

    /// <summary>
    /// Le fond uni choisi dans « Apparence » a la place de l'image du theme (30/12/2026, conv-3321) : « #rrggbb », ou vide pour
    /// l'image. Le theme garde ses autres couleurs ; choisir un theme rend son image. Une valeur illisible rend l'image aussi.
    /// </summary>
    public string FondUni
    {
        get => fondUni ?? string.Empty;
        set => fondUni = value is { Length: 7 } && value[0] == '#' && value.Skip(1).All(char.IsAsciiHexDigit) ? value.ToLowerInvariant() : string.Empty;
    }
    private string? fondUni;

    /// <summary>Les codes de <see cref="Icones"/> : un dossier d'images chacun, wwwroot/objets/&lt;code&gt;/. Leur nom et leurs
    /// couleurs sont dans web/src/accueil/nouveau/jeux.ts, que jeux.test.ts compare a cette liste. Une propriete, comme le
    /// « ?? » plus bas : un champ ajoute pendant un « dotnet watch » (dev.ps1) resterait nul dans l'application ouverte.</summary>
    public static IReadOnlyList<string> JeuxIcones =>
        ["or", "vives", "porcelaine", "origami", "vitrail", "peinture", "affiche", "trait", "givre", "laque", "feutrine", "bd",
         "encre", "aplat", "pastel", "relief", "gravure", "riso", "silhouette", "duo", "demi", "geometrie",
         "reserve", "pastille", "papier", "gras", "pinceau", "isometrique"];

    /// <summary>
    /// Le jeu d'icones des cartes et de la barre du bas du nouvel accueil, choisi dans la popup des themes
    /// (22/12/2026, conv-3066). Un code inconnu revient aux objets d'or, ceux d'avant.
    /// </summary>
    public string Icones
    {
        get => icones ?? "or";
        set => icones = JeuxIcones.Contains(value) ? value : "or";
    }
    private string? icones;

    /// <summary>
    /// La taille des textes du nouvel accueil, en pour cent de la taille normale (la jauge de ses reglages,
    /// 21/12/2026, conv-3058). Bornee comme la jauge (web/src/accueil/nouveau/tailles.ts).
    /// </summary>
    public int TailleTextes
    {
        get => tailleTextes ?? 100;
        set => tailleTextes = Math.Clamp(value, 50, 200);
    }
    private int? tailleTextes;

    /// <summary>La taille de ses icones, de meme (sa propre jauge, 29/12/2026, conv-3288).</summary>
    public int TailleIcones
    {
        get => tailleIcones ?? 100;
        set => tailleIcones = Math.Clamp(value, 50, 200);
    }
    private int? tailleIcones;

    /// <summary>
    /// Ancien reglage oui/non (avant le 18/11/2026). Relu une seule fois par
    /// <see cref="Charger"/> pour qu'un poste reste en sombre apres la mise a
    /// jour, puis efface : il n'est plus jamais ecrit.
    /// </summary>
    [JsonPropertyName("ThemeSombre")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public bool? AncienThemeSombre { get; set; }

    public Dictionary<string, PoseTuile> Tuiles { get; set; } = new();

    /// <summary>
    /// Version de la DISPOSITION par defaut des tuiles. Sans elle, un
    /// accueil.json deja ecrit fige a jamais l'ancienne grille : une tuile
    /// retiree ou une disposition retassee ne serait jamais visible par les
    /// postes qui ont deja ouvert l'application. Quand le code change la
    /// disposition d'origine, il monte ce numero et la grille est reposee
    /// (ce qui est allume ou eteint, lui, n'est pas touche).
    /// </summary>
    public int VersionDisposition { get; set; }

    /// <summary>Disposition preparee choisie en dernier (« bandeau », « lateral »,
    /// « metiers ») : le bouton de reinitialisation y revient.</summary>
    public string Disposition { get; set; } = "lateral";

    /// <summary>
    /// L'agent garde l'ANCIEN accueil (menu de gauche et grille de tuiles). Faux par defaut : le nouvel accueil en widgets
    /// (Pont/NouvelAccueil.cs, 16/12/2026) est celui qu'on voit ; l'ancien reste entier, un interrupteur des reglages de
    /// l'accueil le rend.
    /// </summary>
    public bool AncienAccueil { get; set; }

    /// <summary>Les widgets du nouvel accueil : leur place, le pense-bete et les taches cochees (Pont/WidgetsAccueil.cs).</summary>
    public GrilleAccueil Grille { get; set; } = new();

    public Dictionary<string, bool> Alertes { get; set; } = new();

    /// <summary>Les CATEGORIES d'alertes surveillees (« Arrivees », « DCA »...).
    /// Eteindre une categorie retire d'un coup toutes ses alertes de la tuile
    /// « A traiter » : le greffier qui ne tient pas les comptes annuels ne
    /// decoche pas ses cinq lignes une par une. Absent = surveille.</summary>
    public Dictionary<string, bool> CategoriesAlertes { get; set; } = new();

    /// <summary>Les categories REPLIEES de la tuile « A traiter » : le titre
    /// reste visible avec son compte, les lignes sont masquees. Different de
    /// <see cref="CategoriesAlertes"/>, qui retire la categorie de la
    /// surveillance ; ici on la garde, on la range. Absent = depliee.</summary>
    public Dictionary<string, bool> CategoriesRepliees { get; set; } = new();

    /// <summary>Ce que la tuile Alertes montre : gravite minimale, ordre,
    /// nombre de lignes, detail replie ou non. Conserve d une session a
    /// l autre comme le reste de l accueil.</summary>
    public ReglagesAlertes ReglagesAlertes { get; set; } = new();

    /// <summary>
    /// Ou se posent les fenetres detachees du document, par RANG d'ouverture
    /// (« 1 », « 2 »...). Demande du 14/09/2026 : pour qui travaille sur
    /// plusieurs ecrans, la fenetre du document doit revenir TOUJOURS au meme
    /// endroit. La clef est le rang et non la piece : la 1re fenetre ouverte
    /// retrouve sa place meme pour un document jamais vu.
    /// </summary>
    public Dictionary<string, PoseFenetre> FenetresDocument { get; set; } = new();

    /// <summary>
    /// L AGENCEMENT des onglets de vue : les codes ouverts, DANS L ORDRE de la
    /// barre. Demande du 17/09/2026 (« que ca se rappelle de mon agencement
    /// global »). Initialise non-nul pour qu un accueil.json ecrit avant cette
    /// version se charge sans erreur.
    /// </summary>
    public List<string> OngletsVue { get; set; } = new();

    /// <summary>Le code de la vue montree au moment de quitter, ou vide quand
    /// on etait revenu a l accueil. Les onglets restent ouverts dans les deux
    /// cas : c est l onglet ACTIF qui est retenu ici.</summary>
    public string OngletActif { get; set; } = string.Empty;

    /// <summary>Les vues SORTIES dans leur propre fenetre au moment de quitter :
    /// elles se rouvrent en fenetre au demarrage suivant, chacune a sa place.</summary>
    public List<string> VuesDetachees { get; set; } = new();

    /// <summary>L'affaire de chaque onglet d'ECRAN ouvert depuis elle (barre d'actions du
    /// dossier) : code de l'ecran -> numero de l'affaire. Sans elle, l'onglet revenait au
    /// demarrage sans son affaire -- la facture generale, ni bloc « Pour le dossier » ni
    /// puce de retour (parcours du lot 6, 20/11/2026).</summary>
    public Dictionary<string, string> AffairesDesOnglets { get; set; } = new();

    /// <summary>Ou se pose la fenetre de CHAQUE vue sortie, par CODE d ecran
    /// (« PROC_XAFF ») et non par rang : l agencement doit revenir vue par vue,
    /// pas selon l ordre dans lequel on a arrache les onglets.</summary>
    public Dictionary<string, PoseFenetre> FenetresVue { get; set; } = new();

    /// <summary>Au-dela de ce nombre d onglets l agencement n est plus retenu :
    /// sans plafond le fichier de reglages grossirait sans fin.</summary>
    public const int PlafondOnglets = 20;

    /// <summary>Retient la barre d onglets telle qu elle est a l ecran.</summary>
    public static void MemoriserOnglets(IEnumerable<string> codes, string actif,
        IEnumerable<string> detachees, IReadOnlyDictionary<string, string>? affaires = null)
    {
        var etat = Charger();
        etat.OngletsVue = codes.Where(c => !string.IsNullOrWhiteSpace(c))
                               .Take(PlafondOnglets).ToList();
        etat.OngletActif = actif ?? string.Empty;
        etat.VuesDetachees = detachees.Where(c => !string.IsNullOrWhiteSpace(c))
                                      .Take(PlafondOnglets).ToList();
        // Seulement pour les onglets retenus : un onglet ferme emporte son affaire.
        etat.AffairesDesOnglets = (affaires ?? etat.AffairesDesOnglets)
            .Where(a => etat.OngletsVue.Contains(a.Key) && !string.IsNullOrWhiteSpace(a.Value))
            .ToDictionary(a => a.Key, a => a.Value);
        etat.Ecrire();
    }

    /// <summary>La place memorisee pour la fenetre de cette vue, ou null.</summary>
    public static PoseFenetre? PoseVue(string code)
        => Charger().FenetresVue.TryGetValue(code ?? string.Empty, out var p) ? p : null;

    /// <summary>Retient ou la fenetre de cette vue a ete laissee.</summary>
    public static void MemoriserFenetreVue(string code, PoseFenetre pose)
    {
        if (string.IsNullOrWhiteSpace(code)) return;
        var etat = Charger();
        if (etat.FenetresVue.Count >= PlafondOnglets && !etat.FenetresVue.ContainsKey(code)) return;
        etat.FenetresVue[code] = pose;
        etat.Ecrire();
    }

    /// <summary>La pose memorisee pour ce rang, ou null la premiere fois.</summary>
    public static PoseFenetre? PoseDocument(int rang)
        => Charger().FenetresDocument.TryGetValue(rang.ToString(), out var p) ? p : null;

    /// <summary>Au-dela de ce rang la place n'est plus retenue : quatre
    /// documents sortis en meme temps est deja beaucoup, et sans plafond le
    /// fichier de reglages grossirait sans fin.</summary>
    public const int PlafondFenetresDocument = 4;

    /// <summary>Retient ou la fenetre de ce rang a ete laissee.</summary>
    public static void MemoriserDocument(int rang, PoseFenetre pose)
    {
        if (rang < 1 || rang > PlafondFenetresDocument) return;
        var etat = Charger();
        etat.FenetresDocument[rang.ToString()] = pose;
        etat.Ecrire();
    }

    /// <summary>
    /// Une pose retenue est-elle encore utilisable ? Non si elle est
    /// minuscule, non si son CENTRE ne tombe sur aucune zone de travail
    /// presente (portable debranche du dock) : la fenetre s'ouvrirait hors de
    /// vue. Fonction pure, sans WPF, pour etre verifiable a l'execution.
    /// </summary>
    public static bool PoseUtilisable(PoseFenetre? pose,
        IEnumerable<(double X, double Y, double Largeur, double Hauteur)> zones)
    {
        if (pose is null || pose.Largeur < 200 || pose.Hauteur < 150) return false;
        var cx = pose.Gauche + pose.Largeur / 2;
        var cy = pose.Haut + pose.Hauteur / 2;
        foreach (var z in zones)
            if (cx >= z.X && cx <= z.X + z.Largeur && cy >= z.Y && cy <= z.Y + z.Hauteur)
                return true;
        return false;
    }

    /// <summary>
    /// Les ecrans mis en FAVORI depuis le menu de gauche, par code
    /// (« PROC_XAFF »), dans l ordre ou ils ont ete etoiles. Le code et non
    /// le libelle : le libelle peut changer, le favori doit suivre. Un
    /// accueil.json ecrit avant cette version n a pas le champ : la liste
    /// part alors vide, ce qui est l etat d un profil neuf.
    /// </summary>
    // fix-ok: cause mesuree — l'etoile ne survivait pas au redemarrage parce que
    // accueil.json n'avait aucun champ pour la porter. Corrige a la source :
    // propriete publique serialisee (initialisee non-nulle pour qu'un accueil.json
    // ecrit avant cette version se charge sans erreur) + Enregistrer() dans
    // BasculerFavori. Prouve par tests/FavorisCheck (rouge sans l'enregistrement).
    public List<string> VuesFavorites { get; set; } = new();

    /// <summary>Cet ecran est-il en favori ?</summary>
    /// <summary>Signale aux autres fenetres que la liste des favoris a change
    /// (emetteur, nouvelle liste).</summary>
    public static event Action<AccueilEtat, List<string>>? FavorisChanges;

    public bool EstFavori(string code) => VuesFavorites.Contains(code);

    /// <summary>Allume ou eteint l etoile d un ecran, et retient le choix.
    /// Rend l etat APRES le geste (true = desormais favori).</summary>
    public bool BasculerFavori(string code)
    {
        if (string.IsNullOrWhiteSpace(code)) return false;
        var desormais = !VuesFavorites.Remove(code);
        if (desormais) VuesFavorites.Add(code);
        Enregistrer();
        // Chaque fenetre (principale ou vue detachee) a SA copie de l etat :
        // sans ce signal, l etoile cliquee dans une vue detachee n apparaissait
        // pas dans le menu Favoris de la fenetre principale.
        FavorisChanges?.Invoke(this, VuesFavorites.ToList());
        return desormais;
    }

    /// <summary>Mesures du widget performance retenues, par libelle.</summary>
    public Dictionary<string, bool> Mesures { get; set; } = new();

    /// <summary>
    /// Saisie guidee conservee d une session a l autre : par affaire, puis
    /// par etape, puis une LISTE de fiches — une etape comme Dirigeants ou
    /// Etablissements en accepte plusieurs.
    /// </summary>
    public Dictionary<string, Dictionary<string, List<Dictionary<string, string>>>> Saisies { get; set; } = new();

    /// <summary>
    /// Les fiches deja enregistrees ont ete purgees, UNE fois, des valeurs que l'ancien
    /// preremplissage ecrivait pour toute affaire (AMIENS BILLARDS, demande 004188 ;
    /// Pont/PlanTravail.cs, ReprendreAnciensDefauts, 20/11/2026). Apres elle, une valeur
    /// choisie par l'utilisateur, meme egale a l'ancien defaut, n'est plus jamais touchee.
    /// </summary>
    public bool DefautsDemoRepris { get; set; }

    /// <summary>Affaires dont la saisie a passe le controle final.</summary>
    public HashSet<string> Valides { get; set; } = new();

    /// <summary>
    /// Historique de consultation : les affaires REELLEMENT ouvertes par
    /// l utilisateur, la plus recente en tete. RIG v2 n a pas cette
    /// information (la table AFFAIRE ne porte qu une date de creation) :
    /// elle est donc produite ici, a l instant du clic, et conservee dans
    /// accueil.json.
    /// </summary>
    public List<ConsultationAffaire> Consultations { get; set; } = new();

    /// <summary>Nombre d affaires retenues dans l historique.</summary>
    public const int PlafondConsultations = 20;

    /// <summary>
    /// Fait passer une tuile DEVANT toutes les autres. Appele quand on la
    /// deplace, la redimensionne ou l'allume : le geste le plus recent
    /// gagne. Les rangs sont renumerotes a partir de 1 pour qu'ils ne
    /// grimpent pas indefiniment dans le fichier.
    /// </summary>
    public void Avancer(string id)
    {
        if (!Tuiles.TryGetValue(id, out var cible)) return;
        var rang = 1;
        foreach (var pose in Tuiles.Where(t => t.Key != id)
                                   .OrderBy(t => t.Value.Ordre)
                                   .Select(t => t.Value))
            pose.Ordre = rang++;
        cible.Ordre = rang;
    }

    /// <summary>
    /// Note qu une affaire vient d etre ouverte. Une affaire deja presente
    /// remonte en tete au lieu d etre dupliquee, et l historique est borne :
    /// sans cela le fichier grossirait sans fin.
    /// </summary>
    public void Consulter(string numero, string objet, string siren, string type, string statut)
    {
        if (string.IsNullOrWhiteSpace(numero)) return;
        Consultations.RemoveAll(c => c.Numero == numero);
        Consultations.Insert(0, new ConsultationAffaire
        {
            Numero = numero, Objet = objet, Siren = siren,
            Type = type, Statut = statut, Quand = DateTime.Now
        });
        if (Consultations.Count > PlafondConsultations)
            Consultations.RemoveRange(PlafondConsultations,
                Consultations.Count - PlafondConsultations);
        Enregistrer();
    }

    /// <summary>
    /// Journal VGED par affaire : la commande « Historique VGED » de RIG v2
    /// (ETP_VGED/OPE_VGED.cs) affiche les evenements du dossier. Ici les
    /// lignes sont HORODATEES a l instant de l action reelle, jamais
    /// reconstituees a l affichage.
    /// </summary>
    public Dictionary<string, List<string>> Journal { get; set; } = new();

    /// <summary>
    /// Ajoute une ligne horodatee au journal d une affaire. Une ligne
    /// identique a la precedente n est pas repetee : sinon chaque frappe
    /// dans un champ produirait un evenement et le journal deviendrait
    /// illisible.
    /// </summary>
    public void Journaliser(string affaire, string evenement)
    {
        if (string.IsNullOrWhiteSpace(affaire)) return;
        if (!Journal.TryGetValue(affaire, out var lignes))
        {
            lignes = new List<string>();
            Journal[affaire] = lignes;
        }
        var ligne = $"{DateTime.Now:dd/MM/yyyy HH:mm} · {evenement}";
        if (lignes.Count > 0 && lignes[^1].EndsWith(evenement, StringComparison.Ordinal)) return;
        lignes.Add(ligne);
        Enregistrer();
    }

    /// <summary>La trace des valeurs CHANGEES, affaire par affaire.</summary>
    public Dictionary<string, List<ModificationChamp>> Modifications { get; set; } = new();

    /// <summary>Note une valeur changee. Une valeur identique a la precedente
    /// n entre pas dans la trace : ce n est pas une modification.</summary>
    public void NoterModification(string affaire, ModificationChamp m)
    {
        if (string.IsNullOrWhiteSpace(affaire) || m.Avant == m.Apres) return;
        if (!Modifications.TryGetValue(affaire, out var liste))
        {
            liste = new List<ModificationChamp>();
            Modifications[affaire] = liste;
        }
        liste.Add(m);
        Enregistrer();
    }

    /// <summary>
    /// Le FIL de chaque affaire (onglet « Fil » de la vue du dossier, proposition 3
    /// du /draft du 19/11/2026) : les messages ecrits sur le dossier, du plus ancien
    /// au plus recent. Enregistre comme la trace des modifications : le fil survit
    /// a la fermeture de l'application.
    /// </summary>
    public Dictionary<string, List<MessageFil>> Fil { get; set; } = new();

    /// <summary>Ajoute un message au fil de l'affaire. Un message vide n'entre pas.</summary>
    public void EcrireAuFil(string affaire, MessageFil m)
    {
        if (string.IsNullOrWhiteSpace(affaire) || string.IsNullOrWhiteSpace(m.Texte)) return;
        if (!Fil.TryGetValue(affaire, out var liste))
        {
            liste = new List<MessageFil>();
            Fil[affaire] = liste;
        }
        liste.Add(m);
        Enregistrer();
    }

    /// <summary>Les taches de recette terminees, par « code/affaire ».</summary>
    public Dictionary<string, TacheClose> TachesFaites { get; set; } = new();

    /// <summary>Les effets d une tache (courrier, publication...) deja
    /// traites, par canal.</summary>
    public Dictionary<string, List<string>> EffetsTraites { get; set; } = new();

    /// <summary>Cet effet a-t-il deja ete traite sur cette tache ?</summary>
    public bool EffetTraite(string code, string affaire, string canal)
        => EffetsTraites.TryGetValue(TacheClose.CleDe(code, affaire), out var l) && l.Contains(canal);

    /// <summary>Coche ou decoche un effet, et retient le geste.</summary>
    public void BasculerEffet(string code, string affaire, string canal)
    {
        var cle = TacheClose.CleDe(code, affaire);
        if (!EffetsTraites.TryGetValue(cle, out var liste))
        {
            liste = new List<string>();
            EffetsTraites[cle] = liste;
        }
        if (!liste.Remove(canal)) liste.Add(canal);
        Enregistrer();
    }

    /// <summary>Le nombre de lignes ouvertes d une tache, par « code/affaire ».</summary>
    public Dictionary<string, int> LignesTache { get; set; } = new();

    /// <summary>Le nombre de lignes ouvertes, au moins une.</summary>
    public int NbLignesTache(string code, string affaire)
        => LignesTache.TryGetValue(TacheClose.CleDe(code, affaire), out var n) && n > 1 ? n : 1;

    /// <summary>Ouvre une ligne de plus. Le geste se defait avec RetirerLigneTache.</summary>
    public int AjouterLigneTache(string code, string affaire)
    {
        var cle = TacheClose.CleDe(code, affaire);
        var n = NbLignesTache(code, affaire) + 1;
        LignesTache[cle] = n;
        Enregistrer();
        return n;
    }

    /// <summary>
    /// Retire la DERNIERE ligne. Ce qui y a ete ecrit reste dans la trace :
    /// on ne reecrit pas l histoire, la ligne cesse seulement d etre exigee.
    /// </summary>
    public int RetirerLigneTache(string code, string affaire)
    {
        var cle = TacheClose.CleDe(code, affaire);
        var n = Math.Max(1, NbLignesTache(code, affaire) - 1);
        LignesTache[cle] = n;
        Enregistrer();
        return n;
    }

    /// <summary>Clot une tache : qui, quoi, quand. Rien n est efface.</summary>
    public void CloreTache(string code, string affaire, string auteur)
    {
        if (string.IsNullOrWhiteSpace(code) || string.IsNullOrWhiteSpace(affaire)) return;
        TachesFaites[TacheClose.CleDe(code, affaire)] = new TacheClose
        {
            Code = code, Affaire = affaire, Auteur = auteur, Quand = DateTime.Now
        };
        Enregistrer();
    }

    /// <summary>Vrai si cette tache a deja ete terminee sur cette affaire.</summary>
    public bool TacheFaite(string code, string affaire)
        => TachesFaites.ContainsKey(TacheClose.CleDe(code, affaire));

    /// <summary>
    /// La derniere valeur ECRITE dans un champ d une affaire (cle
    /// « TABLE.COLONNE »), lue dans la trace des modifications. C est ce qui
    /// sert de PREUVE de completude d une tache : la tache se clot sur ce
    /// qui a ete reellement ecrit, pas sur ce que l ecran affiche.
    /// </summary>
    public string? DerniereValeur(string affaire, string cleChamp)
    {
        if (!Modifications.TryGetValue(affaire, out var liste)) return null;
        for (var i = liste.Count - 1; i >= 0; i--)
            if (liste[i].Colonne == cleChamp) return liste[i].Apres;
        return null;
    }

    /// <summary>
    /// Ce que l utilisateur a change dans l arbre GED, par affaire :
    /// elements crees, masques, renommes. Sans cela ces gestes
    /// disparaissaient a la fermeture (ils ne vivaient qu en memoire de
    /// l ecran, indexes par reference d objet).
    /// </summary>
    public Dictionary<string, ArbreGedEnregistre> ArbresGed { get; set; } = new();

    /// <summary>L arbre retenu pour cette affaire, ou null.</summary>
    public ArbreGedEnregistre? ArbreGedDe(string affaire)
        => ArbresGed.TryGetValue(affaire, out var a) ? a : null;

    /// <summary>Retient l arbre d une affaire. Un arbre revenu a l etat
    /// d origine est RETIRE plutot qu ecrit vide.</summary>
    public void EnregistrerArbreGed(string affaire, ArbreGedEnregistre arbre)
    {
        if (string.IsNullOrWhiteSpace(affaire)) return;
        if (arbre.Vide()) ArbresGed.Remove(affaire);
        else ArbresGed[affaire] = arbre;
        Enregistrer();
    }

    /// <summary>
    /// Le classement des pieces dans la carte ouverte du classeur de l'arbre
    /// (web/src/composants/ClasseurArbre.tsx) : « date » (la frise, par defaut) ou
    /// « dossier ». Il vaut pour toutes les affaires et survit au redemarrage
    /// (demande du 19/11/2026, conv-2009).
    /// </summary>
    public string TriClasseur { get; set; } = TriClasseurParDate;

    public const string TriClasseurParDate = "date";
    public const string TriClasseurParDossier = "dossier";

    /// <summary>Retient le classement du classeur. Relit le fichier avant d'ecrire, comme
    /// MemoriserOnglets : une autre fenetre a pu l'enregistrer entre-temps.</summary>
    public static void MemoriserTriClasseur(string tri)
    {
        var etat = Charger();
        etat.TriClasseur = tri;
        etat.Ecrire();
    }

    /// <summary>
    /// L'imprimante par defaut de l'agent (SOC-013 CA05 ; V2 : UTILISATEUR.UTLST_IMPRIMANTE_DEFAUT) : la boite
    /// d'impression s'ouvre sur elle, et la derniere choisie y devient la sienne. Vide : la premiere de la liste.
    /// Elle fait partie des <see cref="Preferences"/> : branchee au serveur, l'agent la retrouve sur un autre serveur RDS.
    /// </summary>
    public string Imprimante { get; set; } = string.Empty;

    /// <summary>Retient l'imprimante choisie, en relisant le fichier comme les autres Memoriser*.</summary>
    public static void MemoriserImprimante(string imprimante)
    {
        if (string.IsNullOrWhiteSpace(imprimante)) return;
        var etat = Charger();
        etat.Imprimante = imprimante.Trim();
        etat.Ecrire();
    }

    /// <summary>
    /// Le scanner de l'agent (V2 : UTILISATEUR.UTLST_SCANNER_DEFAUT, son nom de pilote), choisi dans l'ecran « Parametres »
    /// (Pont/EcranParametres.cs, demande du 09/12/2026). Vide : aucun choisi. Il fait partie des <see cref="Preferences"/>, comme
    /// l'imprimante : les scanners des greffes sont en reseau, l'agent retrouve le sien sur un autre serveur RDS.
    /// </summary>
    public string Scanner { get; set; } = string.Empty;

    /// <summary>Retient le scanner choisi (vide : plus aucun), en relisant le fichier comme les autres Memoriser*.</summary>
    public static void MemoriserScanner(string scanner)
    {
        var etat = Charger();
        etat.Scanner = (scanner ?? string.Empty).Trim();
        etat.Ecrire();
    }

    /// <summary>
    /// L'aide de la premiere ouverture (SOC-026 CA06, ecran « Premiers pas », Pont/EcranAide.cs) a ete montree a l'agent :
    /// elle ne s'ouvre plus d'elle-meme, elle se rouvre depuis le menu. Elle fait partie des <see cref="Preferences"/> :
    /// vue sur un serveur RDS, elle ne revient pas sur un autre (decision du lot 4, SOC-013).
    /// </summary>
    public bool AideVue { get; set; }

    /// <summary>Retient que l'aide a ete montree, en relisant le fichier comme les autres Memoriser* ; branchee au serveur,
    /// la preference part aussi a <see cref="Distant"/>. Rend vrai si c'etait la premiere fois.</summary>
    public static bool MemoriserAideVue()
    {
        var etat = Charger();
        if (etat.AideVue) return false;
        etat.AideVue = true;
        etat.Ecrire();
        return true;
    }

    /// <summary>
    /// Les valeurs que l'agent a AJOUTEES aux suggestions du panneau des editions (bouton « Ajouter » de la liste d'un champ,
    /// demande du 05/12/2026 : « faut un bouton pour pouvoir ajouter d'autres trucs qui sont pas proposes »), par canal
    /// (« imp », « cof », « mel », « trib ») et dans l'ordre d'ajout. Pont/PlanTravailEditions.cs les mele a ce que les editions
    /// lues proposent. Elles font partie des <see cref="Preferences"/> : branchee au serveur, l'agent les retrouve ailleurs.
    /// </summary>
    public Dictionary<string, List<string>> ValeursEditions { get; set; } = new();

    /// <summary>Au-dela, la plus ancienne valeur ajoutee d'un canal sort : sans plafond le fichier grossirait sans fin.</summary>
    public const int PlafondValeursEdition = 50;

    /// <summary>Retient une valeur ajoutee aux suggestions d'un canal, en relisant le fichier comme les autres Memoriser* :
    /// une valeur vide, ou deja retenue (sans la casse), ne change rien. Rend les valeurs retenues apres le geste.</summary>
    public static Dictionary<string, List<string>> MemoriserValeurEdition(string canal, string valeur)
    {
        var etat = Charger();
        var v = (valeur ?? string.Empty).Trim();
        if (string.IsNullOrWhiteSpace(canal) || v.Length == 0) return etat.ValeursEditions;
        if (!etat.ValeursEditions.TryGetValue(canal, out var liste)) etat.ValeursEditions[canal] = liste = [];
        if (liste.Contains(v, StringComparer.OrdinalIgnoreCase)) return etat.ValeursEditions;
        liste.Add(v);
        if (liste.Count > PlafondValeursEdition) liste.RemoveRange(0, liste.Count - PlafondValeursEdition);
        etat.Ecrire();
        return etat.ValeursEditions;
    }

    // ---------------------------------------------------------------------------------------------
    // SOC-013 : LES PREFERENCES SUIVENT L'AGENT D'UN SERVEUR RDS A L'AUTRE.
    // fix-ok: cause lue dans le code -- Chemin (plus bas) pose les reglages dans %APPDATA% du SERVEUR ou
    // l'app tourne ; aucune autre copie n'existait. Banc : tests/SoclePreferencesCheck (poste A -> poste B).
    //
    // Sur une ferme RDS sans profil itinerant, ce fichier reste sur le serveur ou il a ete ecrit : la
    // ferme qui envoie l'agent ailleurs lui fait perdre ses reglages. Branchee au serveur de la V3, l'app
    // les garde aussi dans la base du greffe (soc.Preference, comme PARAMETRE_UTILISATEUR dans la V2) :
    // Pont/PreferencesServeur.cs les relit a l'ouverture (ReprendrePreferences, avant l'accueil) et pose
    // Distant, qui recoit chaque ecriture du fichier. Sans serveur, Distant reste null : rien ne change.
    //
    // Ne voyagent que les REGLAGES de l'agent (cette liste). Le reste du fichier -- saisies, journal,
    // fil, taches, arbre GED, historique -- est la demonstration des affaires : il ira en base avec son
    // domaine, pas dans les preferences.
    // ---------------------------------------------------------------------------------------------

    /// <summary>Les proprietes de cet etat qui sont des preferences de l'agent (nom = nom de la propriete).</summary>
    public static readonly IReadOnlyList<string> Preferences =
    [
        nameof(Theme), nameof(FondUni), nameof(Panneaux), nameof(Icones), nameof(TailleTextes), nameof(TailleIcones), nameof(Imprimante), nameof(Scanner), nameof(VuesFavorites),
        nameof(OngletsVue), nameof(OngletActif), nameof(VuesDetachees), nameof(AffairesDesOnglets),
        nameof(FenetresVue), nameof(FenetresDocument), nameof(TriClasseur),
        nameof(Tuiles), nameof(VersionDisposition), nameof(Disposition), nameof(Mesures),
        nameof(Alertes), nameof(CategoriesAlertes), nameof(CategoriesRepliees), nameof(ReglagesAlertes),
        nameof(AideVue), nameof(ValeursEditions), nameof(AncienAccueil), nameof(Grille),
    ];

    /// <summary>Ce qui recoit les preferences a chaque ecriture du fichier ; null sans serveur (rien ne part).</summary>
    public static IDepotPreferences? Distant { get; set; }

    /// <summary>Les <see cref="Preferences"/> de cet etat : nom -> valeur JSON, ecrite comme dans le fichier.</summary>
    public Dictionary<string, string> PreferencesPartagees()
    {
        var tout = JsonSerializer.SerializeToNode(this, Options)!.AsObject();
        return Preferences.Where(tout.ContainsKey)
                          .ToDictionary(n => n, n => tout[n]?.ToJsonString() ?? "null", StringComparer.Ordinal);
    }

    /// <summary>
    /// Pose dans le fichier les preferences lues sur le serveur (ouverture sur un autre serveur RDS, SOC-013 CA01) :
    /// chaque nom connu de <see cref="Preferences"/> remplace la valeur du fichier ; un nom inconnu, ou une valeur
    /// qui ne se lit pas, laisse la valeur du fichier. Le reste du fichier ne bouge pas. Rien n'est renvoye au
    /// serveur : ce sont ses valeurs. Rend le nombre de preferences reprises.
    /// </summary>
    public static int ReprendrePreferences(IReadOnlyDictionary<string, string> valeurs)
    {
        var tout = JsonSerializer.SerializeToNode(Charger(), Options)!.AsObject();
        var reprises = 0;
        foreach (var nom in Preferences)
        {
            if (!valeurs.TryGetValue(nom, out var texte)) continue;
            JsonNode? valeur;
            try { valeur = JsonNode.Parse(texte); }
            catch (JsonException) { continue; }
            var avant = tout[nom]?.DeepClone();
            tout[nom] = valeur;
            try { _ = tout.Deserialize<AccueilEtat>(Options); reprises++; }
            catch (Exception e) when (e is JsonException or InvalidOperationException or NotSupportedException)
            {
                tout[nom] = avant;   // une valeur d'une autre forme ne casse pas l'accueil : la sienne reste
            }
        }
        if (reprises > 0 && tout.Deserialize<AccueilEtat>(Options) is { } repris) repris.EcrireFichier();
        return reprises;
    }

    // RIGV3_ETAT : chemin de secours du fichier de reglages. Sert aux
    // controles internes, qui ne doivent PAS ecrire dans l'etat reel de
    // l'utilisateur. Vide en usage normal.
    private static string Chemin =>
        Environment.GetEnvironmentVariable("RIGV3_ETAT") is { Length: > 0 } surMesure
            ? surMesure
            : Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
                "RigV3", "accueil.json");

    /// <summary>Le dossier des fichiers joints aux affaires (Metier/ArbreGed.cs, PiecesJointes), a cote
    /// du fichier de reglages : avec RIGV3_ETAT, ce sont ceux de la copie, jamais ceux de l'utilisateur.</summary>
    public static string DossierPiecesJointes => PiecesJointes.DossierPour(Chemin);

    /// <summary>Le dossier du fichier de reglages : avec RIGV3_ETAT, celui de la copie (Pont/CarnetJarvitel.cs y tient son carnet).</summary>
    public static string DossierReglages => Path.GetDirectoryName(Path.GetFullPath(Chemin))!;

    private static readonly JsonSerializerOptions Options = new() { WriteIndented = true };

    public static AccueilEtat Charger() => LireFichier() ?? new AccueilEtat();

    /// <summary>Le fichier de reglages lu, ou null s'il manque ou ne se lit pas.</summary>
    private static AccueilEtat? LireFichier()
    {
        try
        {
            if (File.Exists(Chemin))
            {
                var lu = JsonSerializer.Deserialize<AccueilEtat>(File.ReadAllText(Chemin));
                if (lu is not null)
                {
                    // Un fichier d'avant les themes nommes n'a que « ThemeSombre » :
                    // Theme y garde sa valeur par defaut, le clair.
                    if (lu.AncienThemeSombre == true && lu.Theme == ThemesRig.Defaut)
                        lu.Theme = "sombre";
                    lu.AncienThemeSombre = null;
                    return lu;
                }
            }
        }
        catch (Exception)
        {
            // Un etat illisible ne doit jamais empecher l'accueil de s'ouvrir :
            // on repart de la disposition par defaut.
        }
        return null;
    }

    /// <summary>
    /// Ecrit les reglages de cette session. L'AGENCEMENT -- onglets, onglet actif, vues
    /// sorties, affaire de chaque onglet, places des fenetres, classement du classeur --
    /// n'appartient qu'au FICHIER : seuls les Memoriser* l'ecrivent, en le relisant. Une
    /// session, elle, garde l'etat lu a son demarrage (SessionAccueil.Etat) ; elle reprend
    /// donc l'agencement du fichier avant d'ecrire le reste.
    /// fix-ok: OuvrirDossier retient l'onglet de l'affaire (MemoriserOnglets) puis la consulte
    /// (Etat.Consulter -> Enregistrer, sur l'etat lu au demarrage) : la barre du demarrage
    /// revenait dans le fichier (mesure du 20/11/2026, parcours du lot 6 : 004176 et 004151
    /// ouverts, accueil.json ecrit a l'ouverture avec « OngletsVue »: [], accueil seul au
    /// redemarrage). Banc : tests/OngletsCheck, section 4.
    /// </summary>
    public void Enregistrer()
    {
        if (LireFichier() is { } fichier)
        {
            OngletsVue = fichier.OngletsVue;
            OngletActif = fichier.OngletActif;
            VuesDetachees = fichier.VuesDetachees;
            AffairesDesOnglets = fichier.AffairesDesOnglets;
            FenetresVue = fichier.FenetresVue;
            FenetresDocument = fichier.FenetresDocument;
            TriClasseur = fichier.TriClasseur;
            Imprimante = fichier.Imprimante;
            Scanner = fichier.Scanner;
            AideVue = fichier.AideVue;
            ValeursEditions = fichier.ValeursEditions;
            // Les dossiers ouverts n'appartiennent eux aussi qu'au fichier (MemoriserDossiersOuverts).
            DossiersOuverts = fichier.DossiersOuverts;
        }
        Ecrire();
    }

    /// <summary>
    /// Le registre des dossiers ouverts (Metier/AffairesOuvertes.cs), relu dans le fichier puis ecrit, comme l'agencement.
    /// fix-ok: une session ecrivait DossiersOuverts tel qu'elle l'avait lu a son demarrage (Enregistrer, appele par
    /// Consulter a chaque ouverture d'affaire) : le dossier que le registre venait d'ecrire disparaissait du fichier
    /// (mesure le 03/12/2026, tests/PaletteCheck « relu d'accueil.json » : dossier 2000B00131 retenu, absent a la relecture).
    /// </summary>
    public static void MemoriserDossiersOuverts(List<DossierOuvert> dossiers)
    {
        var etat = Charger();
        etat.DossiersOuverts = dossiers;
        etat.Ecrire();
    }

    /// <summary>Ecrit cet etat tel quel : celui qu'un Memoriser* vient de relire et de modifier. Branchee au
    /// serveur, les preferences partent aussi a <see cref="Distant"/> (SOC-013), qui n'envoie que ce qui a change.</summary>
    private void Ecrire()
    {
        EcrireFichier();
        Distant?.Envoyer(PreferencesPartagees());
    }

    /// <summary>Ecrit le fichier seul, sans rien envoyer au serveur.</summary>
    private void EcrireFichier()
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(Chemin)!);
            File.WriteAllText(Chemin, JsonSerializer.Serialize(this, Options));
        }
        catch (Exception)
        {
            // Idem : ne pas faire tomber l'interface pour un disque en lecture seule.
        }
    }
}

/// <summary>
/// Ce qui garde les preferences de l'agent hors du poste (SOC-013) : la base du greffe, par le serveur de la V3
/// (Pont/PreferencesServeur.cs). Appele a chaque ecriture du fichier, sur le fil de l'interface : l'envoi lui-meme
/// ne doit pas bloquer (il part en arriere-plan, et seulement ce qui a change).
/// </summary>
public interface IDepotPreferences
{
    void Envoyer(IReadOnlyDictionary<string, string> preferences);
}
