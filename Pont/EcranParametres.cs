using RigV3.Contrats.EcransMain;

namespace RigV3Desktop.Pont;

/// <summary>
/// Un scanner que l'ecran « Parametres » montre : son nom de pilote (<paramref name="Nom"/>, celui que l'agent retient), ce qui
/// s'affiche (<paramref name="Libelle"/>), son groupe, et pourquoi il ne marchera pas (<paramref name="Motif"/>, null s'il est
/// utilisable) : l'ecran le montre alors en rouge, la raison dessous, sans le laisser choisir.
/// </summary>
public sealed record ScannerPropose(string Nom, string Libelle, string Groupe, string? Motif);

/// <summary>
/// Ce que l'ecran « Parametres » affiche : les scanners, celui de l'agent (<paramref name="Choisi"/> : son choix dans la V3, sinon le
/// scanner que sa fiche RIG v2 tient deja ; vide s'il n'en a aucun),
/// d'ou vient la liste du greffe (<paramref name="Mode"/> et <paramref name="Message"/>, Pont/LectureEcranMain.cs) et pourquoi
/// Windows n'a pas rendu ceux du poste (<paramref name="EchecPoste"/>).
/// </summary>
public sealed record VueParametres(ScannerPropose[] Scanners, string Choisi, string Mode, string? Message, string? EchecPoste);

/// <summary>
/// Le choix fait : le scanner retenu pour l'agent (<paramref name="Choisi"/>) et, quand sa fiche RIG v2 n'a pas pu le prendre,
/// pourquoi (<paramref name="RigV2"/>, null s'il y est écrit ou sans serveur) : l'écran le dit, la numérisation de RIG v2
/// garde alors l'ancien.
/// </summary>
public sealed record ScannerChoisi(string Choisi, string? RigV2);

/// <summary>
/// Pont de l'ecran « Parametres » (web/src/ecrans/EcranParametres.tsx), ecran NEUF de la V3 (demande du 09/12/2026 : « ajoute une vue
/// settings » et y mettre le choix du scanner, ceux qui ne marcheront pas en rouge avec la raison). Il n'a pas de fiche dans RIG v2 :
/// la V2 reglait le scanner par defaut dans la fiche de l'agent (UTILISATEUR.UTLST_SCANNER_DEFAUT, OPE_EDITION_UTILISATEUR.cs:329),
/// ou ce choix est aussi ecrit (demande du 10/12/2026).
///
/// La liste reunit :
///   - les SCANNERS DU GREFFE, table SCANNER de RIG v2 (Serveur/Socle/EcransMain/LectureScanners.cs). En rouge : un scanner
///     DESACTIVE (la numerisation de RIG v2 ne propose que les actives, OPE_SCANNER.cs:141), un scanner dont l'adresse reseau, lue dans
///     son nom, ne repond pas au ping, un scanner que Windows voit en panne sur ce poste ;
///   - les scanners INSTALLES SUR CE POSTE (Pont/ScannersDuPoste.cs) que le greffe ne declare pas : en rouge, « inconnus de RIG »
///     -- RIG v2 ne numerise qu'avec un scanner de la table --, plus la panne que Windows leur voit.
/// Le scanner choisi est une preference de l'agent (AccueilEtat.Scanner), qui le suit d'un serveur RDS a l'autre ; il est aussi
/// ecrit dans sa fiche RIG v2 (UTLST_SCANNER_DEFAUT, <see cref="ChoisirAsync"/>), que la numerisation de RIG v2 relit. SANS serveur : les
/// scanners de demonstration (adresses de documentation 192.0.2.x, jamais pingees), marques « exemple » par l'ecran.
/// </summary>
public static class EcranParametres
{
    /// <summary>Le nom de l'ecran (menu, catalogue des ecrans).</summary>
    public const string NomEcran = "Paramètres";

    /// <summary>Le code de l'ecran (sans fiche V2 : MenuGestesCheck le range dans ses ecrans neufs).</summary>
    public const string Code = "PROC_PARAMETRES";

    public const string GroupeGreffe = "Scanners du greffe";
    public const string GroupePoste = "Installés sur ce poste";

    public const string MotifDesactive = "Désactivé dans les scanners du greffe : RIG ne numérise pas avec.";
    public const string MotifInconnu = "Inconnu de RIG pour ce greffe : installé sur ce poste seulement, il n'est pas déclaré dans les scanners du greffe.";

    /// <summary>La raison d'un scanner dont l'adresse ne repond pas.</summary>
    public static string MotifMuet(string adresse)
        => $"Ne répond pas sur le réseau ({adresse}) : scanner éteint, débranché ou hors du réseau du greffe.";

    [JSInvokable("EcranParametres.Scanners")]
    public static Task<VueParametres> Scanners()
        => ScannersAsync(ClientServeur.Actif, SessionAgent.CodeGreffe, ScannersDuPoste.LireAsync, ScannersDuPoste.JoignablesAsync,
                         AccueilEtat.Charger().Scanner, CancellationToken.None);

    /// <summary>Retient le scanner choisi (son nom de pilote), l'écrit dans la fiche RIG v2 de l'agent, et rend ce qui est retenu.</summary>
    [JSInvokable("EcranParametres.ChoisirScanner")]
    public static Task<ScannerChoisi> ChoisirScanner(string nom)
        => ChoisirAsync(ClientServeur.Actif, SessionAgent.CodeGreffe, nom, AccueilEtat.MemoriserScanner, () => AccueilEtat.Charger().Scanner,
                        CancellationToken.None);

    /// <summary>
    /// Le choix de <paramref name="nom"/> : retenu d'abord dans les préférences de l'agent (<paramref name="memoriser"/>, relu par
    /// <paramref name="relire"/>), puis écrit dans sa fiche RIG v2 par le serveur (UTLST_SCANNER_DEFAUT,
    /// Serveur/Socle/EcransMain/EcritureScannerDefaut.cs), pour que la numérisation de RIG v2 le prenne. Ce que RIG v2 n'a pas
    /// retenu est dit (<see cref="ScannerChoisi.RigV2"/>) sans défaire le choix. Sans serveur (démonstration), il n'y a pas de RIG v2.
    /// </summary>
    public static async Task<ScannerChoisi> ChoisirAsync(ClientServeur? serveur, string? greffe, string nom, Action<string> memoriser,
                                                         Func<string> relire, CancellationToken ct)
    {
        memoriser(nom);
        var choisi = relire();
        if (serveur is null) return new ScannerChoisi(choisi, null);
        var ecrit = await LectureEcransMain.LireAsync(serveur, greffe, "le scanner de votre fiche RIG v2", (s, g) =>
            s.EnvoyerAsync<ChoixScanner, ScannerDefautV2>(RoutesEcransMain.Pour(RoutesScanners.ScannerDefaut, g), new ChoixScanner(choisi), ct));
        return new ScannerChoisi(choisi, ecrit.Valeur is { } v
            ? v.Motif
            : $"{MotifRigV2NonEcrit} {ecrit.Message}");
    }

    /// <summary>Le début de l'avertissement quand le serveur n'a pas pu écrire dans RIG v2 (panne, refus, aucun greffe).</summary>
    public const string MotifRigV2NonEcrit = "RIG v2 n'a pas retenu ce scanner :";

    /// <summary>
    /// La vue : la liste du greffe <paramref name="greffe"/> lue sur <paramref name="serveur"/> (null : la demonstration), les scanners
    /// du poste lus par <paramref name="lirePoste"/>, les adresses pingees par <paramref name="pinger"/> (jamais en demonstration).
    /// <paramref name="choisi"/> : le scanner que l'agent a choisi dans la V3 ; vide, la vue montre choisi celui que sa fiche RIG v2
    /// tient deja (UTLST_SCANNER_DEFAUT, <see cref="ScannersGreffeLus.ScannerFicheV2"/>, demande du 10/12/2026), sans le retenir :
    /// il ne devient le choix de la V3 qu'au premier clic.
    /// </summary>
    public static async Task<VueParametres> ScannersAsync(ClientServeur? serveur, string? greffe,
        Func<CancellationToken, Task<LectureScannersPoste>> lirePoste,
        Func<IEnumerable<string>, CancellationToken, Task<IReadOnlyDictionary<string, bool>>> pinger,
        string choisi, CancellationToken ct)
    {
        var poste = lirePoste(ct);
        var lu = await LectureEcransMain.LireAsync(serveur, greffe, "les scanners", (s, g) =>
            s.LireAsync<ScannersGreffeLus>(RoutesEcransMain.Pour(RoutesScanners.Scanners, g)));
        var demo = lu.Mode == LectureEcransMain.Demo;
        var duGreffe = demo ? Demonstration : lu.Valeur?.Scanners;
        var adresses = (duGreffe ?? []).Select(s => ScannersDuPoste.AdresseDe(s.Nom)).OfType<string>();
        var joignables = demo ? JoignablesDemonstration : await pinger(adresses, ct);
        var surPoste = await poste;
        var affiche = string.IsNullOrWhiteSpace(choisi) ? lu.Valeur?.ScannerFicheV2 ?? "" : choisi;
        return new VueParametres(Assembler(duGreffe, surPoste.Scanners, joignables), affiche, lu.Mode, lu.Message, surPoste.Echec);
    }

    /// <summary>
    /// Les scanners a montrer : ceux du greffe (<paramref name="duGreffe"/> ; null quand la liste n'a pas pu etre lue), puis ceux du
    /// poste que le greffe ne declare pas. Dans chaque groupe, les utilisables d'abord, dans l'ordre lu, puis ceux en rouge.
    /// </summary>
    public static ScannerPropose[] Assembler(ScannerGreffeLu[]? duGreffe, ScannerPoste[] surPoste, IReadOnlyDictionary<string, bool> joignables)
    {
        var greffe = (duGreffe ?? []).Select(g =>
        {
            var motifs = new List<string>();
            if (!g.Actif) motifs.Add(MotifDesactive);
            if (ScannersDuPoste.AdresseDe(g.Nom) is { } a && joignables.TryGetValue(a, out var repond) && !repond) motifs.Add(MotifMuet(a));
            if (surPoste.FirstOrDefault(p => Correspond(g.Nom, p.Nom))?.Panne is { } panne) motifs.Add(panne);
            return new ScannerPropose(g.Nom, g.Libelle, GroupeGreffe, motifs.Count == 0 ? null : string.Join(" ", motifs));
        });
        // Sans la liste du greffe (base injoignable), rien ne dit qu'un scanner du poste lui est inconnu : seule sa panne est dite.
        var poste = surPoste.Where(p => !(duGreffe ?? []).Any(g => Correspond(g.Nom, p.Nom))).Select(p =>
        {
            string?[] motifs = [duGreffe is null ? null : MotifInconnu, p.Panne];
            var dits = motifs.OfType<string>().ToArray();
            return new ScannerPropose(p.Nom, p.Nom, GroupePoste, dits.Length == 0 ? null : string.Join(" ", dits));
        });
        return [.. Ranger(greffe), .. Ranger(poste)];
    }

    private static IEnumerable<ScannerPropose> Ranger(IEnumerable<ScannerPropose> groupe)
        => groupe.Select((s, i) => (s, i)).OrderBy(x => x.s.Motif is null ? 0 : 1).ThenBy(x => x.i).Select(x => x.s);

    /// <summary>
    /// Le scanner du greffe <paramref name="duGreffe"/> est le peripherique Windows <paramref name="duPoste"/> : memes noms, sans la
    /// casse ni le prefixe « WIA- » que RIG v2 met aux scanners WIA (table SCANNER de RIG_DEV : « WIA-HP LJ M125126 Scan Drv »), ou
    /// l'un contient l'autre -- la regle du scanner par defaut de RIG v2 (OPE_SCANNER.cs:178, « x.Contains(UTLST_SCANNER_DEFAUT) »).
    /// </summary>
    public static bool Correspond(string duGreffe, string duPoste)
    {
        static string Nu(string n)
        {
            var t = (n ?? "").Trim();
            return t.StartsWith("WIA-", StringComparison.OrdinalIgnoreCase) ? t[4..].Trim() : t;
        }
        var g = Nu(duGreffe);
        var p = Nu(duPoste);
        return g.Length > 0 && p.Length > 0
               && (g.Contains(p, StringComparison.OrdinalIgnoreCase) || p.Contains(g, StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>Les scanners de la demonstration : un de chaque etat (pret, muet sur le reseau, desactive).</summary>
    public static readonly ScannerGreffeLu[] Demonstration =
    [
        new("DR-S150 ACCUEIL:192.0.2.10", "Accueil — Canon DR-S150", true),
        new("DR-S350NW RCS:192.0.2.11", "Service RCS — Canon DR-S350NW", true),
        new("DR-S150 JUDICIAIRE:192.0.2.12", "Judiciaire — Canon DR-S150", true),
        new("Xerox WIA - Xerox AltaLink C8130", "Copieur du 1er étage", false),
    ];

    /// <summary>Ce que les adresses de la demonstration « repondent » : le scanner du service RCS est muet.</summary>
    private static readonly IReadOnlyDictionary<string, bool> JoignablesDemonstration = new Dictionary<string, bool>
    {
        ["192.0.2.10"] = true, ["192.0.2.11"] = false, ["192.0.2.12"] = true,
    };
}
