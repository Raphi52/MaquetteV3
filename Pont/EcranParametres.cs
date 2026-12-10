using System.Collections.Concurrent;
using System.Net;
using System.Net.Sockets;
using RigV3.Contrats.EcransMain;
using RigV3.Contrats.Socle;

namespace RigV3Desktop.Pont;

/// <summary>
/// Une etape qu'un scanner ou une imprimante doit franchir avant de servir dans RIG (<see cref="EcranParametres.Etapes"/> : Reseau,
/// Pilote, Declare, Active), son etat (<see cref="EcranParametres.Ok"/>, <see cref="EcranParametres.Ko"/>,
/// <see cref="EcranParametres.Inconnu"/>) et ce qui l'explique, en mots d'agent.
/// </summary>
public sealed record EtapeAppareil(string Nom, string Etat, string Detail);

/// <summary>
/// Un scanner que l'ecran « Parametres » montre : son nom de pilote (<paramref name="Nom"/>, celui que l'agent retient), ce qui
/// s'affiche (<paramref name="Libelle"/>), son groupe, et pourquoi il ne marchera pas (<paramref name="Motif"/>, null s'il est
/// utilisable) : l'ecran le montre alors en rouge, la raison dessous, sans le laisser choisir. Ses quatre etapes
/// (<paramref name="Etapes"/>), le conseil pour la premiere qui manque (<paramref name="Suite"/>) et les gestes que l'ecran propose
/// (<paramref name="Gestes"/> : <see cref="EcranParametres.GesteTester"/>, <see cref="EcranParametres.GesteActiver"/>,
/// <see cref="EcranParametres.GesteInstaller"/>) ; son adresse reseau, lue dans son nom (<paramref name="Adresse"/>, null sans), que
/// « Installer le pilote » copie pour l'assistant de Canon.
/// </summary>
public sealed record ScannerPropose(string Nom, string Libelle, string Groupe, string? Motif, EtapeAppareil[]? Etapes = null, string? Suite = null,
                                    string[]? Gestes = null, string? Adresse = null);

/// <summary>
/// Ce que l'ecran « Parametres » affiche : les scanners, celui de l'agent (<paramref name="Choisi"/> : son choix dans la V3, sinon le
/// scanner que sa fiche RIG v2 tient deja ; vide s'il n'en a aucun),
/// d'ou vient la liste du greffe (<paramref name="Mode"/> et <paramref name="Message"/>, Pont/LectureEcranMain.cs) et pourquoi
/// Windows n'a pas rendu ceux du poste (<paramref name="EchecPoste"/>). <paramref name="Plages"/> : les plages d'adresses que la
/// recherche sur le reseau propose ; <paramref name="PeutActiver"/> : l'agent peut activer un scanner (agent d'Amitel).
/// </summary>
public sealed record VueParametres(ScannerPropose[] Scanners, string Choisi, string Mode, string? Message, string? EchecPoste, string Plages = "",
                                   bool PeutActiver = false);

/// <summary>
/// Le choix fait : le scanner retenu pour l'agent (<paramref name="Choisi"/>) et, quand sa fiche RIG v2 n'a pas pu le prendre,
/// pourquoi (<paramref name="RigV2"/>, null s'il y est écrit ou sans serveur) : l'écran le dit, la numérisation de RIG v2
/// garde alors l'ancien.
/// </summary>
public sealed record ScannerChoisi(string Choisi, string? RigV2);

/// <summary>Ce qu'un appareil doit franchir dans UN role, scanner ou imprimante : ses quatre etapes, le conseil, les gestes.</summary>
public sealed record RoleAppareil(EtapeAppareil[] Etapes, string? Suite, string[] Gestes);

/// <summary>
/// Un appareil que la recherche sur le reseau a trouve (ou que l'agent a teste par son adresse) : son adresse, son nom DNS, sa sorte
/// (RechercheReseau.Scanner, Imprimante, Multifonction, Autre), ce qui s'affiche, son modele, ce qu'il sert, ses quatre etapes, le
/// conseil pour la premiere qui manque, les gestes proposes et, s'il est deja un scanner du greffe, son nom de pilote
/// (<paramref name="NomGreffe"/>, celui que « Activer » vise). Une MULTIFONCTION porte en plus ses etapes de chaque role
/// (<paramref name="CommeScanner"/> : pilote TWAIN, scanners du greffe ; <paramref name="CommeImprimante"/> : file de Windows,
/// imprimantes du greffe) : l'ecran la montre dans ses deux onglets, avec les etapes de l'onglet (demande du 10/12/2026, choix 3).
/// </summary>
public sealed record AppareilPropose(string Adresse, string? NomReseau, string Sorte, string Libelle, string? Modele, string[] Services,
                                     EtapeAppareil[] Etapes, string? Suite, string[] Gestes, string? NomGreffe,
                                     RoleAppareil? CommeScanner = null, RoleAppareil? CommeImprimante = null);

/// <summary>
/// Ou en est la recherche : les plages parcourues, le nombre d'adresses a sonder et deja sondees, les scanners et imprimantes
/// trouves (avec ceux testes a la main), le nombre d'autres appareils ecartes (postes, serveurs), si elle est finie, et pourquoi
/// elle n'a pas pu partir (<paramref name="Echec"/>).
/// </summary>
public sealed record VueRecherche(string Plages, int Total, int Faites, AppareilPropose[] Appareils, int Autres, bool Finie, string? Echec);

/// <summary>
/// Ce que la recherche sait du greffe et du poste pour dire l'etape qui manque a un appareil trouve : les scanners du greffe, ses
/// imprimantes proposees et ecartees, les files d'impression de Windows, les sources des pilotes TWAIN, et si l'agent peut activer.
/// </summary>
public sealed record ContexteParc(ScannerGreffeLu[] Scanners, string[] Imprimantes, ImprimanteEcartee[] Ecartees, ImprimantePoste[] ImprimantesPoste,
                                  SourcesPilotes Pilotes, bool PeutActiver)
{
    public static readonly ContexteParc Vide = new([], [], [], [], SourcesPilotes.Aucune, false);
}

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
///
/// LES QUATRE ETAPES ET LA RECHERCHE SUR LE RESEAU (demande du 10/12/2026, option B : « plus bouton pour lancer un scan des scanners
/// et imprimantes ») : chaque scanner, et chaque appareil trouve, montre ou il en est -- RESEAU (il repond), PILOTE (une source du
/// pilote TWAIN pour son adresse sur ce poste ; pour une imprimante, une file de Windows vers son adresse), DECLARE (dans les scanners
/// ou les imprimantes du greffe), ACTIVE (active pour le greffe ; pour une imprimante, proposee aux agents) --, le conseil pour la
/// premiere etape qui manque, et le geste qui la franchit quand l'ecran le peut : « Tester » (un appareil muet), « Activer » (un
/// scanner desactive, agent d'Amitel seulement, RoutesScanners.Activer), « Installer le pilote » (une imprimante sans file Windows,
/// <see cref="InstallerImprimante"/>) et « Déclarer à RIG » (une imprimante installee que RIG ne connait pas, agent d'Amitel
/// seulement, <see cref="DeclarerImprimante"/>) ; pour un scanner (demande du 10/12/2026, « pareil pour les scanners »), « Installer
/// le pilote » (un Canon DR-S sans source du pilote pour son adresse : le pilote de Canon installe sans assistant et le scanner
/// enregistre, <see cref="InstallerScanner"/>) et
/// « Déclarer à RIG » (un scanner trouve dont le pilote a la source, que le greffe ne declare pas, agent d'Amitel seulement :
/// <see cref="DeclarerScanner"/>). La recherche (Pont/RechercheReseau.cs) tourne en fond ;
/// l'ecran relit <see cref="EtatRecherche"/> pour montrer les appareils au fur et a mesure.
/// </summary>
public static partial class EcranParametres
{
    /// <summary>La description d'une carte reseau d'imprimante, qui ne dit pas le modele (HP JetDirect : « HP ETHERNET MULTI-ENVIRONMENT »).</summary>
    [System.Text.RegularExpressions.GeneratedRegex("ETHERNET|MULTI-ENVIRONMENT", System.Text.RegularExpressions.RegexOptions.IgnoreCase)]
    private static partial System.Text.RegularExpressions.Regex CarteReseau();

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

    // ---------------------------------------------------------------- les etapes

    public const string Reseau = "Réseau", Pilote = "Pilote", Declare = "Déclaré", Active = "Activé";

    /// <summary>Les quatre etapes, dans l'ordre ou un appareil les franchit.</summary>
    public static readonly string[] Etapes = [Reseau, Pilote, Declare, Active];

    public const string Ok = "ok", Ko = "ko", Inconnu = "inconnu";

    /// <summary>Les gestes : retester un appareil muet, activer un scanner, installer la file Windows d'une imprimante
    /// (<see cref="InstallerImprimante"/>) ou le pilote Canon d'un scanner (<see cref="InstallerScanner"/>), declarer une imprimante
    /// (<see cref="DeclarerImprimante"/>) ou un scanner (<see cref="DeclarerScanner"/>) a RIG.</summary>
    public const string GesteTester = "tester", GesteActiver = "activer", GesteInstaller = "installer", GesteDeclarer = "declarer";

    /// <summary>Le conseil d'un Canon DR-S sans source du pilote pour son adresse : l'ecran installe le pilote de Canon, sans assistant.</summary>
    public static string ConseilInstallerScanner(string adresse)
        => $"« Installer le pilote » installe le pilote Canon sans assistant et enregistre le scanner {adresse} sur ce poste : Windows demande seulement l'accord d'un compte administrateur.";

    /// <summary>Le conseil d'un scanner trouve dont le pilote a la source, que RIG ne connait pas, quand l'agent peut le declarer.</summary>
    public const string ConseilDeclarerScanner
        = "« Déclarer à RIG » l'ajoute aux scanners du greffe sous le nom que lui donne son pilote, désactivé, comme la numérisation de RIG v2.";

    /// <summary>Le conseil d'une imprimante installee que RIG ne connait pas, quand l'agent peut la declarer (agent d'Amitel).</summary>
    public static string ConseilDeclarerImprimante(string file)
        => $"« Déclarer à RIG » l'ajoute aux imprimantes du greffe (RIG v2) sous le nom de sa file : {file}.";

    /// <summary>Le conseil d'une imprimante sans file Windows que l'ecran sait installer (elle imprime en direct, port 9100).</summary>
    public static string ConseilInstaller(string adresse)
        => $"« Installer le pilote » crée sa file dans Windows sur ce serveur, vers {adresse} : Windows demande un compte administrateur.";

    public const string ConseilMuet = "Allumez-le ou vérifiez son câble réseau, puis testez-le à nouveau.";
    public const string ConseilActiver = "Activez-le pour que les agents puissent le choisir.";
    public const string ConseilAmitel = "Un agent d'Amitel doit l'activer, comme dans « Gestion des scanners » de RIG v2.";
    public const string ConseilDeclarer = "Une fois son pilote installé, une première numérisation depuis ce serveur l'ajoute aux scanners du greffe (désactivé).";
    public const string PasDeclare = "Absent des scanners du greffe.";
    public const string SansPilote = "Aucun pilote TWAIN n'est installé sur ce poste.";

    public static string ConseilPilote(string adresse)
        => $"Installez le pilote du scanner sur ce serveur avec un compte administrateur de Windows : son assistant crée la source de {adresse}.";

    public static string SansSource(string adresse) => $"Aucune source du pilote TWAIN pour {adresse} sur ce poste.";

    /// <summary>
    /// Les etapes d'un scanner, son conseil et ses gestes. <paramref name="adresse"/> : son adresse (lue dans son nom, ou celle ou la
    /// recherche l'a trouve) ; <paramref name="repond"/> : null si elle n'a pas ete testee ; <paramref name="duPoste"/> : le
    /// peripherique Windows qui lui correspond ; <paramref name="duGreffe"/> : sa ligne dans SCANNER, null s'il n'y est pas ;
    /// <paramref name="modele"/> : son modele lu sur le reseau (un scanner trouve), qui dit, avec son nom au greffe, si l'ecran a
    /// l'installation de son pilote (<see cref="InstallationScanner.Famille"/>).
    /// Ses gestes : « Tester » s'il est muet ; sinon « Installer le pilote » quand l'etape PILOTE bloque et que l'ecran a l'installation
    /// de son pilote, « Déclarer à RIG » quand DECLARE bloque, que la source de son pilote existe et que l'agent le peut (agent
    /// d'Amitel) ; « Activer » un scanner desactive (agent d'Amitel).
    /// </summary>
    public static (EtapeAppareil[] Etapes, string? Suite, string[] Gestes) EtapesScanner(string? adresse, bool? repond, ScannerPoste? duPoste,
        ScannerGreffeLu? duGreffe, SourcesPilotes pilotes, bool peutActiver, string? modele = null)
    {
        var reseau = adresse is null ? new EtapeAppareil(Reseau, Inconnu, "Aucune adresse dans son nom : rien à tester.")
            : repond is null ? new EtapeAppareil(Reseau, Inconnu, $"Non testé ({adresse}).")
            : repond.Value ? new EtapeAppareil(Reseau, Ok, $"Répond ({adresse}).")
            : new EtapeAppareil(Reseau, Ko, MotifMuet(adresse));
        var pilote = duPoste is not null
                ? duPoste.Panne is { } panne ? new EtapeAppareil(Pilote, Ko, panne) : new EtapeAppareil(Pilote, Ok, $"Windows le connaît sur ce poste ({duPoste.Nom}).")
            : adresse is null ? new EtapeAppareil(Pilote, Inconnu, "Son pilote TWAIN ne se vérifie pas d'ici : il ne se charge que dans un programme 32 bits.")
            : pilotes.Adresses.Contains(adresse) ? new EtapeAppareil(Pilote, Ok, $"Une source du pilote TWAIN existe pour {adresse} sur ce poste.")
            : new EtapeAppareil(Pilote, Ko, pilotes.Lisible ? SansSource(adresse) : SansPilote);
        var declare = duGreffe is not null
            ? new EtapeAppareil(Declare, Ok, $"Déclaré au greffe sous « {duGreffe.Libelle} ».")
            : new EtapeAppareil(Declare, Ko, PasDeclare);
        var active = duGreffe is null ? new EtapeAppareil(Active, Ko, "Pas encore déclaré.")
            : duGreffe.Actif ? new EtapeAppareil(Active, Ok, "Activé : les agents peuvent le choisir.")
            : new EtapeAppareil(Active, Ko, MotifDesactive);

        EtapeAppareil[] etapes = [reseau, pilote, declare, active];
        var bloque = etapes.FirstOrDefault(e => e.Etat == Ko);
        var installable = adresse is not null && duPoste is null && InstallationScanner.Famille(duGreffe?.Nom, modele) is not null;
        var declarable = adresse is not null && duGreffe is null && pilote.Etat == Ok && peutActiver;
        var suite = bloque switch
        {
            null => null,
            { Nom: Reseau } => ConseilMuet,
            { Nom: Pilote } when installable => ConseilInstallerScanner(adresse!),
            { Nom: Pilote } when adresse is not null && duPoste is null => ConseilPilote(adresse),
            { Nom: Pilote } => "Réinstallez son pilote sur ce serveur avec un compte administrateur de Windows.",
            { Nom: Declare } when declarable => ConseilDeclarerScanner,
            { Nom: Declare } => ConseilDeclarer,
            _ => peutActiver ? ConseilActiver : ConseilAmitel,
        };
        var gestes = new List<string>();
        if (reseau.Etat == Ko) gestes.Add(GesteTester);
        else if (bloque?.Nom == Pilote && installable) gestes.Add(GesteInstaller);
        else if (bloque?.Nom == Declare && declarable) gestes.Add(GesteDeclarer);
        if (duGreffe is { Actif: false } && peutActiver) gestes.Add(GesteActiver);
        return (etapes, suite, [.. gestes]);
    }

    /// <summary>
    /// Les etapes d'une imprimante trouvee a <paramref name="adresse"/> : sa file de Windows (<paramref name="file"/>, null si aucune
    /// ne mene a cette adresse), puis ce que RIG en sait -- le nom de la file dans les imprimantes du greffe, proposee ou ecartee.
    /// <paramref name="installable"/> : l'ecran sait creer sa file (<see cref="GesteInstaller"/>), le conseil le dit ; de meme pour la
    /// declarer a RIG (<see cref="GesteDeclarer"/>), quand l'agent le peut (<see cref="ContexteParc.PeutActiver"/> : agent d'Amitel).
    /// </summary>
    public static (EtapeAppareil[] Etapes, string? Suite) EtapesImprimante(string adresse, bool repond, ImprimantePoste? file, ContexteParc c,
                                                                          bool installable = false)
    {
        bool Meme(string nom) => file is not null
                                 && (string.Equals(nom, file.Nom, StringComparison.OrdinalIgnoreCase) || string.Equals(nom, file.NomCourt, StringComparison.OrdinalIgnoreCase));
        var proposee = c.Imprimantes.FirstOrDefault(Meme);
        var ecartee = c.Ecartees.FirstOrDefault(e => Meme(e.Nom));
        var reseau = repond ? new EtapeAppareil(Reseau, Ok, $"Répond ({adresse}).") : new EtapeAppareil(Reseau, Ko, $"Ne répond pas sur le réseau ({adresse}).");
        var pilote = file is null ? new EtapeAppareil(Pilote, Ko, "Pas installée sur ce poste : Windows n'a aucune file vers cette adresse.")
            : file.Panne is { } panne ? new EtapeAppareil(Pilote, Ko, $"Installée sur ce poste ({file.Nom}), mais Windows la dit : {panne}.")
            : new EtapeAppareil(Pilote, Ok, $"Installée sur ce poste : {file.Nom}.");
        var declare = proposee is not null || ecartee is not null
            ? new EtapeAppareil(Declare, Ok, $"Connue de RIG sous « {proposee ?? ecartee!.Nom} ».")
            : new EtapeAppareil(Declare, Ko, file is null ? "RIG connaît une imprimante par le nom de sa file Windows : installez-la d'abord."
                                                          : "Inconnue de RIG pour ce greffe.");
        var active = proposee is not null ? new EtapeAppareil(Active, Ok, "Proposée aux agents dans le panneau des éditions.")
            : ecartee is not null ? new EtapeAppareil(Active, Ko, ecartee.Motif)
            : new EtapeAppareil(Active, Ko, "Pas encore déclarée.");
        EtapeAppareil[] etapes = [reseau, pilote, declare, active];
        var suite = etapes.FirstOrDefault(e => e.Etat == Ko) switch
        {
            null => null,
            { Nom: Reseau } => "Allumez-la ou vérifiez son câble réseau, puis testez-la à nouveau.",
            { Nom: Pilote } when file is null && installable => ConseilInstaller(adresse),
            { Nom: Pilote } when file is null => $"Installez-la dans Windows sur ce serveur, par son adresse {adresse}, avec un compte administrateur.",
            { Nom: Pilote } => "Vérifiez l'imprimante, puis sa file dans Windows.",
            { Nom: Declare } when c.PeutActiver => ConseilDeclarerImprimante(file!.Nom),
            { Nom: Declare } => $"Déclarez-la dans les imprimantes du greffe (RIG v2) sous le nom de sa file : {file!.Nom}.",
            { Etat: _ } e => e.Detail,
        };
        return (etapes, suite);
    }

    /// <summary>Un nom DNS sans son domaine (« amitelplieuse11.intranet.com » -> « amitelplieuse11 ») ; null sans nom.</summary>
    public static string? NomCourt(string? nomReseau) => nomReseau?.Split('.')[0] is { Length: > 0 } c ? c : null;

    /// <summary>La file de Windows qui mene a <paramref name="adresse"/> : son port porte l'adresse ou le nom DNS de l'appareil.</summary>
    public static ImprimantePoste? FileVers(string adresse, string? nomReseau, IEnumerable<ImprimantePoste> files)
    {
        var court = NomCourt(nomReseau);
        return files.FirstOrDefault(f => f.Port is { Length: > 0 } port
            && (ScannersDuPoste.AdresseDe(port) == adresse
                || (court is { Length: > 0 } && (string.Equals(port, nomReseau, StringComparison.OrdinalIgnoreCase)
                                                  || string.Equals(port, court, StringComparison.OrdinalIgnoreCase)))));
    }

    /// <summary>Ce que l'ecran montre d'une adresse sondee, d'apres le greffe et le poste (<paramref name="c"/>).</summary>
    public static AppareilPropose Decrire(SondeAdresse s, ContexteParc c)
    {
        var r = RechercheReseau.Reconnaitre(s);
        var duGreffe = c.Scanners.FirstOrDefault(g => ScannersDuPoste.AdresseDe(g.Nom) == s.Adresse);
        var scanner = duGreffe is not null || r.Sorte is RechercheReseau.Scanner;
        var sorte = duGreffe is not null && r.Sorte is RechercheReseau.Imprimante or RechercheReseau.Multifonction ? RechercheReseau.Multifonction
            : duGreffe is not null ? RechercheReseau.Scanner
            : r.Sorte;
        // Son modele (« HP Color LaserJet MFP M477fdn »), sauf la description generique d'une carte reseau (« HP ETHERNET
        // MULTI-ENVIRONMENT ») : alors le nom que l'informatique lui a donne (DNS, sans le domaine : « amitelplieuse11 »). Mesure sur le
        // reseau d'Amitel le 10/12/2026 : un nom DNS automatique (« hp508140d824c9 ») dit moins que le modele.
        var modele = r.Modele is { } m && !CarteReseau().IsMatch(m) ? m : null;
        var libelle = duGreffe?.Libelle ?? modele ?? NomCourt(s.NomReseau) ?? r.Modele ?? s.Adresse;
        if (sorte is RechercheReseau.Multifonction)
        {
            // Ses deux roles ; ses etapes principales restent celles d'avant (scanner s'il est un scanner du greffe, imprimante sinon).
            var (se, ss, sg) = EtapesScanner(s.Adresse, s.Presente, null, duGreffe, c.Pilotes, c.PeutActiver, r.Modele);
            var commeScanner = new RoleAppareil(se, ss, sg);
            var commeImprimante = RoleImprimante(s, c);
            var principal = scanner ? commeScanner : commeImprimante;
            return new(s.Adresse, s.NomReseau, sorte, libelle, r.Modele, r.Services, principal.Etapes, principal.Suite, principal.Gestes,
                       duGreffe?.Nom, commeScanner, commeImprimante);
        }
        if (scanner)
        {
            var (etapes, suite, gestes) = EtapesScanner(s.Adresse, s.Presente, null, duGreffe, c.Pilotes, c.PeutActiver, r.Modele);
            return new(s.Adresse, s.NomReseau, sorte, libelle, r.Modele, r.Services, etapes, suite, gestes, duGreffe?.Nom);
        }
        if (sorte is RechercheReseau.Imprimante or RechercheReseau.Multifonction)
        {
            var role = RoleImprimante(s, c);
            return new(s.Adresse, s.NomReseau, sorte, libelle, r.Modele, r.Services, role.Etapes, role.Suite, role.Gestes, null);
        }
        EtapeAppareil[] seul = [s.Presente ? new(Reseau, Ok, $"Répond ({s.Adresse}).") : new(Reseau, Ko, $"Ne répond pas sur le réseau ({s.Adresse}).")];
        var pourquoi = s.Presente
            ? "Ni scanner ni imprimante reconnus à cette adresse" + (s.TitreWeb is { } t ? $" (sa page web : « {t} »)." : ".")
            : "Rien ne répond à cette adresse : appareil éteint, débranché ou hors du réseau de ce poste.";
        return new(s.Adresse, s.NomReseau, sorte, libelle, r.Modele, r.Services, seul, pourquoi, s.Presente ? [] : [GesteTester], null);
    }

    /// <summary>
    /// Une adresse comme imprimante : ses etapes, son conseil et ses gestes -- « Tester » si elle est muette, « Installer le pilote »
    /// si aucune file de Windows ne mene a elle et qu'elle imprime en direct (port 9100 : le port TCP/IP standard que
    /// <see cref="InstallationImprimante"/> cree ; une imprimante IPP ou LPD seule s'installe a la main), « Déclarer à RIG » si sa
    /// file existe, que RIG ne la connait pas et que l'agent est d'Amitel.
    /// </summary>
    public static RoleAppareil RoleImprimante(SondeAdresse s, ContexteParc c)
    {
        var file = FileVers(s.Adresse, s.NomReseau, c.ImprimantesPoste);
        var installable = s.Presente && file is null && s.PortsOuverts.Contains(RechercheReseau.PortRaw);
        var (etapes, suite) = EtapesImprimante(s.Adresse, s.Presente, file, c, installable);
        var declarable = file is not null && c.PeutActiver && etapes[2].Etat == Ko;
        return new(etapes, suite, !s.Presente ? [GesteTester] : installable ? [GesteInstaller] : declarable ? [GesteDeclarer] : []);
    }

    // ---------------------------------------------------------------- la liste des scanners

    [JSInvokable("EcranParametres.Scanners")]
    public static Task<VueParametres> Scanners()
        => ScannersAsync(ClientServeur.Actif, SessionAgent.CodeGreffe, ScannersDuPoste.LireAsync, ScannersDuPoste.JoignablesAsync,
                         AccueilEtat.Charger().Scanner, CancellationToken.None, () => ScannersDuPoste.LireSourcesPilotes(),
                         RechercheReseau.CartesDuPoste);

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
    /// il ne devient le choix de la V3 qu'au premier clic. <paramref name="lirePilotes"/> : les sources des pilotes TWAIN du poste
    /// (aucune par defaut) ; <paramref name="cartes"/> : les cartes reseau du poste, dont la recherche propose les plages.
    /// </summary>
    public static async Task<VueParametres> ScannersAsync(ClientServeur? serveur, string? greffe,
        Func<CancellationToken, Task<LectureScannersPoste>> lirePoste,
        Func<IEnumerable<string>, CancellationToken, Task<IReadOnlyDictionary<string, bool>>> pinger,
        string choisi, CancellationToken ct, Func<SourcesPilotes>? lirePilotes = null, Func<(IPAddress, int)[]>? cartes = null)
    {
        var poste = lirePoste(ct);
        var lu = await LectureEcransMain.LireAsync(serveur, greffe, "les scanners", (s, g) =>
            s.LireAsync<ScannersGreffeLus>(RoutesEcransMain.Pour(RoutesScanners.Scanners, g)));
        var demo = lu.Mode == LectureEcransMain.Demo;
        var duGreffe = demo ? Demonstration : lu.Valeur?.Scanners;
        var adresses = (duGreffe ?? []).Select(s => ScannersDuPoste.AdresseDe(s.Nom)).OfType<string>().ToArray();
        var joignables = demo ? JoignablesDemonstration : await pinger(adresses, ct);
        var pilotes = demo ? PilotesDemonstration : lirePilotes is null ? SourcesPilotes.Aucune : await Task.Run(lirePilotes, ct);
        var surPoste = await poste;
        var affiche = string.IsNullOrWhiteSpace(choisi) ? lu.Valeur?.ScannerFicheV2 ?? "" : choisi;
        var peutActiver = lu.Valeur?.PeutActiver == true;
        var plages = RechercheReseau.PlagesProposees(cartes?.Invoke() ?? [], demo ? Array.Empty<string>() : adresses);
        return new VueParametres(Assembler(duGreffe, surPoste.Scanners, joignables, pilotes, peutActiver), affiche, lu.Mode, lu.Message, surPoste.Echec,
                                 string.Join(", ", plages), peutActiver);
    }

    /// <summary>
    /// Les scanners a montrer : ceux du greffe (<paramref name="duGreffe"/> ; null quand la liste n'a pas pu etre lue), puis ceux du
    /// poste que le greffe ne declare pas. Dans chaque groupe, les utilisables d'abord, dans l'ordre lu, puis ceux en rouge. Chacun
    /// avec ses quatre etapes (<see cref="EtapesScanner"/>).
    /// </summary>
    public static ScannerPropose[] Assembler(ScannerGreffeLu[]? duGreffe, ScannerPoste[] surPoste, IReadOnlyDictionary<string, bool> joignables,
                                             SourcesPilotes? pilotes = null, bool peutActiver = false)
    {
        pilotes ??= SourcesPilotes.Aucune;
        var greffe = (duGreffe ?? []).Select(g =>
        {
            var motifs = new List<string>();
            if (!g.Actif) motifs.Add(MotifDesactive);
            var a = ScannersDuPoste.AdresseDe(g.Nom);
            bool? repond = a is not null && joignables.TryGetValue(a, out var r) ? r : null;
            if (a is not null && repond == false) motifs.Add(MotifMuet(a));
            var duPoste = surPoste.FirstOrDefault(p => Correspond(g.Nom, p.Nom));
            if (duPoste?.Panne is { } panne) motifs.Add(panne);
            var (etapes, suite, gestes) = EtapesScanner(a, repond, duPoste, g, pilotes, peutActiver);
            return new ScannerPropose(g.Nom, g.Libelle, GroupeGreffe, motifs.Count == 0 ? null : string.Join(" ", motifs), etapes, suite, gestes, a);
        });
        // Sans la liste du greffe (base injoignable), rien ne dit qu'un scanner du poste lui est inconnu : seule sa panne est dite.
        var poste = surPoste.Where(p => !(duGreffe ?? []).Any(g => Correspond(g.Nom, p.Nom))).Select(p =>
        {
            string?[] motifs = [duGreffe is null ? null : MotifInconnu, p.Panne];
            var dits = motifs.OfType<string>().ToArray();
            var adresse = ScannersDuPoste.AdresseDe(p.Nom);
            var (etapes, suite, gestes) = EtapesScanner(adresse, null, p, null, pilotes, peutActiver);
            return new ScannerPropose(p.Nom, p.Nom, GroupePoste, dits.Length == 0 ? null : string.Join(" ", dits), etapes,
                                      duGreffe is null ? null : suite, gestes, adresse);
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

    // ---------------------------------------------------------------- activer un scanner

    /// <summary>Active un scanner du greffe (agent d'Amitel) ; l'ecran relit ensuite la liste.</summary>
    [JSInvokable("EcranParametres.ActiverScanner")]
    public static Task<ScannerActive> ActiverScanner(string nom) => ActiverAsync(ClientServeur.Actif, SessionAgent.CodeGreffe, nom, CancellationToken.None);

    /// <summary>
    /// Demande au serveur d'activer <paramref name="nom"/> (Serveur/Socle/EcransMain/EcritureActivationScanner.cs) ; un refus, une panne ou
    /// la demonstration rendent le motif, rien n'est active.
    /// </summary>
    public static async Task<ScannerActive> ActiverAsync(ClientServeur? serveur, string? greffe, string nom, CancellationToken ct)
    {
        if (serveur is null) return new(false, "Démonstration : aucun greffe où l'activer.");
        var lu = await LectureEcransMain.LireAsync(serveur, greffe, "l'activation du scanner", (s, g) =>
            s.EnvoyerAsync<ActivationScanner, ScannerActive>(RoutesEcransMain.Pour(RoutesScanners.Activer, g), new ActivationScanner(nom), ct));
        return lu.Valeur ?? new(false, lu.Message);
    }

    // ---------------------------------------------------------------- la recherche sur le reseau

    /// <summary>
    /// Une recherche : ses plages, ses adresses, ce que le greffe et le poste en savent (<see cref="Contexte"/>, lu au depart), et ce
    /// qu'elle a trouve. Une seule a la fois (<see cref="EnCours"/>) : en lancer une autre arrete la precedente.
    /// </summary>
    public sealed class Recherche(string plages, int total, ContexteParc contexte)
    {
        private readonly ConcurrentDictionary<string, SondeAdresse> trouvees = new(StringComparer.Ordinal);
        private readonly ConcurrentDictionary<string, bool> testees = new(StringComparer.Ordinal);
        private int faites;
        private volatile bool finie;

        public CancellationTokenSource Arret { get; } = new();
        public ContexteParc Contexte { get; set; } = contexte;

        /// <summary>Parcourt les adresses par <paramref name="sonder"/> (RechercheReseau.SonderAsync en vrai, un faux au banc).</summary>
        public async Task ExecuterAsync(IEnumerable<IPAddress> adresses, Func<IPAddress, CancellationToken, Task<SondeAdresse>> sonder, int parallelisme = 128)
        {
            try
            {
                await RechercheReseau.ParcourirAsync(adresses, sonder, s => trouvees[s.Adresse] = s, () => Interlocked.Increment(ref faites),
                                                     parallelisme, Arret.Token);
            }
            catch (OperationCanceledException) { }
            finally { finie = true; }
        }

        /// <summary>Ajoute un appareil teste a la main (gardé dans la liste meme s'il n'est ni scanner ni imprimante).</summary>
        public void Ajouter(SondeAdresse s)
        {
            trouvees[s.Adresse] = s;
            testees[s.Adresse] = true;
        }

        /// <summary>Marque finie une recherche qui n'a rien parcouru (un test a la main seul).</summary>
        public void Terminer() => finie = true;

        /// <summary>Ce que la recherche a trouve a <paramref name="adresse"/> ; null si elle n'y a rien trouve.</summary>
        public SondeAdresse? Sonde(string adresse) => trouvees.GetValueOrDefault(adresse);

        public VueRecherche Vue()
        {
            var decrits = trouvees.Values.Select(s => (Appareil: Decrire(s, Contexte), Testee: testees.ContainsKey(s.Adresse))).ToArray();
            var montres = decrits.Where(d => d.Appareil.Sorte != RechercheReseau.Autre || d.Testee).Select(d => d.Appareil)
                .OrderBy(a => Array.IndexOf(OrdreSortes, a.Sorte))
                .ThenBy(a => IPAddress.TryParse(a.Adresse, out var ip) ? RechercheReseau.EnNombre(ip) : uint.MaxValue)
                .ToArray();
            return new(plages, total, Math.Min(Volatile.Read(ref faites), total), montres, decrits.Length - montres.Length, finie, null);
        }
    }

    private static readonly string[] OrdreSortes = [RechercheReseau.Scanner, RechercheReseau.Multifonction, RechercheReseau.Imprimante, RechercheReseau.Autre];

    private static readonly object Verrou = new();

    /// <summary>La recherche en cours ou la derniere faite (null avant la premiere).</summary>
    public static Recherche? EnCours { get; private set; }

    /// <summary>
    /// Lance la recherche sur <paramref name="plages"/> (texte de l'agent : « 172.20.4.0/22, 172.20.5.10-60 »), en fond ; rend tout de
    /// suite son etat (ou pourquoi elle ne part pas). L'ecran relit ensuite <see cref="EtatRecherche"/>.
    /// </summary>
    [JSInvokable("EcranParametres.LancerRecherche")]
    public static async Task<VueRecherche> LancerRecherche(string plages)
    {
        var (lues, erreurs) = RechercheReseau.LirePlages(plages);
        if (erreurs.Length > 0) return new(plages, 0, 0, [], 0, true, string.Join(" ", erreurs));
        var adresses = RechercheReseau.Adresses(lues);
        var contexte = await LireContexteAsync(ClientServeur.Actif, SessionAgent.CodeGreffe, CancellationToken.None);
        var recherche = new Recherche(string.Join(", ", lues.Select(p => p.Texte)), adresses.Length, contexte);
        lock (Verrou)
        {
            EnCours?.Arret.Cancel();
            EnCours = recherche;
        }
        _ = Task.Run(() => recherche.ExecuterAsync(adresses, (a, ct) => RechercheReseau.SonderAsync(a, ct), RechercheReseau.Parallelisme));
        return recherche.Vue();
    }

    /// <summary>Ou en est la recherche (vide avant la premiere).</summary>
    [JSInvokable("EcranParametres.EtatRecherche")]
    public static VueRecherche EtatRecherche() => EnCours?.Vue() ?? new("", 0, 0, [], 0, true, null);

    /// <summary>
    /// Teste UNE adresse ecrite par l'agent (une IPv4 ou un nom DNS) : elle rejoint la liste des appareils trouves, avec ses etapes,
    /// meme si elle n'est ni scanner ni imprimante (« Ajouter par adresse »).
    /// </summary>
    [JSInvokable("EcranParametres.TesterAdresse")]
    public static async Task<VueRecherche> TesterAdresse(string adresse)
    {
        var ip = await ResoudreAsync(adresse);
        if (ip is null)
            return (EnCours?.Vue() ?? new("", 0, 0, [], 0, true, null)) with { Echec = $"« {adresse.Trim()} » : ni une adresse IPv4, ni un nom que le DNS connaît." };
        var sonde = await RechercheReseau.SonderAsync(ip, CancellationToken.None);
        Recherche recherche;
        lock (Verrou)
        {
            if (EnCours is null)
            {
                EnCours = new Recherche("", 0, ContexteParc.Vide);
                EnCours.Terminer();
            }
            recherche = EnCours;
        }
        if (ReferenceEquals(recherche.Contexte, ContexteParc.Vide))
            recherche.Contexte = await LireContexteAsync(ClientServeur.Actif, SessionAgent.CodeGreffe, CancellationToken.None);
        recherche.Ajouter(sonde);
        return recherche.Vue();
    }

    /// <summary>
    /// « Installer le pilote » d'une imprimante trouvee : sa file dans Windows (Pont/InstallationImprimante.cs), puis la liste relue avec
    /// les files du poste -- son etape PILOTE passe au vert si Windows l'a creee. Ce que Windows n'a pas fait est rendu dans
    /// <see cref="VueRecherche.Echec"/>.
    /// </summary>
    [JSInvokable("EcranParametres.InstallerImprimante")]
    public static Task<VueRecherche> InstallerImprimante(string adresse)
        => InstallerAsync(EnCours, adresse, (a, n, p) => InstallationImprimante.InstallerAsync(a, n, p),
                          () => LireContexteAsync(ClientServeur.Actif, SessionAgent.CodeGreffe, CancellationToken.None),
                          InstallationImprimante.PilotesInstalles);

    /// <summary>
    /// L'installation de l'imprimante a <paramref name="adresse"/> trouvee par <paramref name="recherche"/> : le pilote choisi d'apres
    /// son modele et ceux du poste (<paramref name="pilotesInstalles"/>), le nom de sa file d'apres ce que l'ecran affiche, l'installation
    /// par <paramref name="installer"/>, puis le contexte relu par <paramref name="relire"/>.
    /// </summary>
    public static async Task<VueRecherche> InstallerAsync(Recherche? recherche, string adresse, Func<string, string, string, Task<ImprimanteInstallee>> installer,
                                                          Func<Task<ContexteParc>> relire, Func<string[]> pilotesInstalles)
    {
        if (recherche?.Sonde(adresse) is not { } sonde)
            return (recherche?.Vue() ?? new("", 0, 0, [], 0, true, null)) with { Echec = $"{adresse} n'est plus dans la liste : testez-la à nouveau." };
        var decrit = Decrire(sonde, recherche.Contexte);
        var pilote = InstallationImprimante.ChoisirPilote(decrit.Modele, pilotesInstalles());
        var nom = InstallationImprimante.NomDeFile(decrit.Libelle, adresse, recherche.Contexte.ImprimantesPoste.Select(f => f.NomCourt));
        var fait = await installer(adresse, nom, pilote);
        recherche.Contexte = await relire();
        var vue = recherche.Vue();
        return fait.Installee ? vue : vue with { Echec = fait.Motif };
    }

    /// <summary>
    /// « Déclarer à RIG » une imprimante trouvee : sa file Windows ajoutee aux imprimantes du greffe par le serveur
    /// (Serveur/Socle/EcransMain/EcritureDeclarationImprimante.cs), puis la liste relue -- son etape DECLARE passe au vert. Un refus est
    /// rendu dans <see cref="VueRecherche.Echec"/>.
    /// </summary>
    [JSInvokable("EcranParametres.DeclarerImprimante")]
    public static Task<VueRecherche> DeclarerImprimante(string adresse)
        => DeclarerAsync(EnCours, adresse, nom => DemanderDeclarationAsync(ClientServeur.Actif, SessionAgent.CodeGreffe, nom, CancellationToken.None),
                         () => LireContexteAsync(ClientServeur.Actif, SessionAgent.CodeGreffe, CancellationToken.None));

    /// <summary>
    /// La declaration de l'imprimante a <paramref name="adresse"/> trouvee par <paramref name="recherche"/> : le nom de sa file Windows
    /// (<see cref="FileVers"/>) envoye a <paramref name="declarer"/>, puis le contexte relu par <paramref name="relire"/>.
    /// </summary>
    public static async Task<VueRecherche> DeclarerAsync(Recherche? recherche, string adresse, Func<string, Task<ImprimanteDeclaree>> declarer,
                                                         Func<Task<ContexteParc>> relire)
    {
        if (recherche?.Sonde(adresse) is not { } sonde)
            return (recherche?.Vue() ?? new("", 0, 0, [], 0, true, null)) with { Echec = $"{adresse} n'est plus dans la liste : testez-la à nouveau." };
        if (FileVers(adresse, sonde.NomReseau, recherche.Contexte.ImprimantesPoste) is not { } file)
            return recherche.Vue() with { Echec = $"Aucune file Windows ne mène à {adresse} : installez son pilote d'abord." };
        var fait = await declarer(file.Nom);
        recherche.Contexte = await relire();
        var vue = recherche.Vue();
        return fait.Declaree ? vue : vue with { Echec = fait.Motif };
    }

    /// <summary>Demande au serveur de declarer la file <paramref name="nom"/> ; un refus, une panne ou la demonstration rendent le motif.</summary>
    public static async Task<ImprimanteDeclaree> DemanderDeclarationAsync(ClientServeur? serveur, string? greffe, string nom, CancellationToken ct)
    {
        if (serveur is null) return new(false, "Démonstration : aucun greffe où la déclarer.");
        var lu = await LectureEcransMain.LireAsync(serveur, greffe, "la déclaration de l'imprimante", (s, g) =>
            s.EnvoyerAsync<DeclarationImprimante, ImprimanteDeclaree>(RoutesEcransMain.Pour(RoutesScanners.DeclarerImprimante, g), new DeclarationImprimante(nom), ct));
        return lu.Valeur ?? new(false, lu.Message);
    }

    /// <summary>
    /// « Installer le pilote » d'un scanner : le pilote de Canon pour son modele, installe sans assistant en administrateur, et le
    /// scanner enregistre par son adresse (Pont/InstallationScanner.cs). <paramref name="nom"/> : son nom au greffe, ou son modele lu sur
    /// le reseau. La reponse vient une fois la source du scanner creee : l'etape PILOTE passe au vert a la relecture
    /// (<see cref="RelireRecherche"/>).
    /// </summary>
    [JSInvokable("EcranParametres.InstallerScanner")]
    public static Task<ScannerInstalle> InstallerScanner(string nom, string adresse) => InstallationScanner.InstallerAsync(nom, adresse);

    /// <summary>
    /// « Déclarer à RIG » un scanner trouve : le nom que son pilote TWAIN lui donne (Pont/SourcesTwain.cs) ajoute aux scanners du greffe
    /// par le serveur (Serveur/Socle/EcransMain/EcritureDeclarationScanner.cs), puis la liste relue -- son etape DECLARE passe au vert,
    /// « Activer » vient ensuite. Un refus est rendu dans <see cref="VueRecherche.Echec"/>.
    /// </summary>
    [JSInvokable("EcranParametres.DeclarerScanner")]
    public static Task<VueRecherche> DeclarerScanner(string adresse)
        => DeclarerScannerAsync(EnCours, adresse, () => SourcesTwain.LireAsync(CancellationToken.None),
                                nom => DemanderDeclarationScannerAsync(ClientServeur.Actif, SessionAgent.CodeGreffe, nom, CancellationToken.None),
                                () => LireContexteAsync(ClientServeur.Actif, SessionAgent.CodeGreffe, CancellationToken.None));

    /// <summary>
    /// La declaration du scanner a <paramref name="adresse"/> trouve par <paramref name="recherche"/> : les noms des sources TWAIN lus
    /// par <paramref name="lireSources"/>, celui qui porte son adresse envoye a <paramref name="declarer"/>, puis le contexte relu par
    /// <paramref name="relire"/>.
    /// </summary>
    public static async Task<VueRecherche> DeclarerScannerAsync(Recherche? recherche, string adresse, Func<Task<LectureSourcesTwain>> lireSources,
                                                                Func<string, Task<ScannerDeclare>> declarer, Func<Task<ContexteParc>> relire)
    {
        if (recherche?.Sonde(adresse) is null)
            return (recherche?.Vue() ?? new("", 0, 0, [], 0, true, null)) with { Echec = $"{adresse} n'est plus dans la liste : testez-la à nouveau." };
        var sources = await lireSources();
        if (sources.Echec is { } echec) return recherche.Vue() with { Echec = $"Le nom que son pilote lui donne ne se lit pas : {echec}" };
        if (SourcesTwain.NomPour(adresse, sources.Noms) is not { } nom)
            return recherche.Vue() with { Echec = $"Aucun pilote de ce poste ne nomme un scanner à {adresse} : installez son pilote d'abord." };
        var fait = await declarer(nom);
        recherche.Contexte = await relire();
        var vue = recherche.Vue();
        return fait.Declare ? vue : vue with { Echec = fait.Motif };
    }

    /// <summary>Demande au serveur de declarer le scanner <paramref name="nom"/> ; un refus, une panne ou la demonstration rendent le motif.</summary>
    public static async Task<ScannerDeclare> DemanderDeclarationScannerAsync(ClientServeur? serveur, string? greffe, string nom, CancellationToken ct)
    {
        if (serveur is null) return new(false, "Démonstration : aucun greffe où le déclarer.");
        var lu = await LectureEcransMain.LireAsync(serveur, greffe, "la déclaration du scanner", (s, g) =>
            s.EnvoyerAsync<DeclarationScanner, ScannerDeclare>(RoutesEcransMain.Pour(RoutesScanners.DeclarerScanner, g), new DeclarationScanner(nom), ct));
        return lu.Valeur ?? new(false, lu.Message);
    }

    /// <summary>
    /// Relit ce que la recherche sait du greffe et du poste (« Relire la liste ») : un pilote installe ou une imprimante declaree a la
    /// main depuis la recherche se voit sans la relancer. Sans recherche, la vue vide.
    /// </summary>
    [JSInvokable("EcranParametres.RelireRecherche")]
    public static async Task<VueRecherche> RelireRecherche()
    {
        if (EnCours is not { } recherche) return new("", 0, 0, [], 0, true, null);
        recherche.Contexte = await LireContexteAsync(ClientServeur.Actif, SessionAgent.CodeGreffe, CancellationToken.None);
        return recherche.Vue();
    }

    /// <summary>L'adresse IPv4 d'un texte : elle-meme, ou la premiere que le DNS donne a ce nom (1,5 s au plus) ; null sinon.</summary>
    public static async Task<IPAddress?> ResoudreAsync(string texte)
    {
        var t = (texte ?? "").Trim();
        if (t.Length == 0) return null;
        if (RechercheReseau.LirePlage(t, out _) is { Nombre: 1 } seule) return RechercheReseau.EnAdresse(seule.Debut);
        if (t.Any(char.IsWhiteSpace) || t.Contains('/')) return null;
        try
        {
            var dns = Dns.GetHostAddressesAsync(t, AddressFamily.InterNetwork);
            if (await Task.WhenAny(dns, Task.Delay(1500)) != dns) return null;
            return (await dns).FirstOrDefault();
        }
        catch (SocketException) { return null; }
        catch (ArgumentException) { return null; }
    }

    /// <summary>
    /// Ce que la recherche sait au depart : les scanners et imprimantes du greffe (la route des scanners ; la demonstration sans
    /// serveur), les files d'impression et les sources des pilotes TWAIN du poste.
    /// </summary>
    public static async Task<ContexteParc> LireContexteAsync(ClientServeur? serveur, string? greffe, CancellationToken ct)
    {
        var imprimantes = ImprimantesDuPoste.LireAsync(ct);
        var pilotes = Task.Run(() => ScannersDuPoste.LireSourcesPilotes(), ct);
        var lu = await LectureEcransMain.LireAsync(serveur, greffe, "les scanners", (s, g) =>
            s.LireAsync<ScannersGreffeLus>(RoutesEcransMain.Pour(RoutesScanners.Scanners, g)));
        var v = lu.Valeur;
        var scanners = lu.Mode == LectureEcransMain.Demo ? Demonstration : v?.Scanners ?? [];
        return new(scanners, v?.Imprimantes ?? [], v?.ImprimantesEcartees ?? [], (await imprimantes).Imprimantes, await pilotes, v?.PeutActiver == true);
    }

    // ---------------------------------------------------------------- la demonstration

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

    /// <summary>Les sources de pilote de la demonstration : l'accueil et le judiciaire ont la leur, le service RCS non.</summary>
    private static readonly SourcesPilotes PilotesDemonstration = new(true, new HashSet<string> { "192.0.2.10", "192.0.2.12" });
}
