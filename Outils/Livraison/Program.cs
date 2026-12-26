using System.Text.Json;
using Microsoft.Extensions.Configuration;
using RigV3.Livraison;
using RigV3.Serveur;
using RigV3.Serveur.Socle.Greffes;

// ============================================================
// L'OUTIL DE LIVRAISON DE LA V3 (SOC-009, SOC-010, SOC-012 ; lot 12 du plan, 2026-11-21).
// Mode d'emploi complet : docs/reconstruction/socle-exploitation.md.
//
//   RigV3.Livraison paquet  --sortie <dossier> [--version 2026.1.1] [--migrations <dossier>]
//       construit le paquet d'une version (livraison.json + migrations/), schema mesure sur une
//       base jetable du SQL Server LOCAL ; version par defaut : celle de Directory.Build.props.
//   RigV3.Livraison livrer  --paquet <dossier> --commune <chaine> --vague beta|metropole|outremer
//                           [--authentification <chaine sans serveur>] [--rapport <fichier.json>]
//   RigV3.Livraison ecart   (memes options que livrer) : le controle d'ecart seul, rien n'est ecrit.
//       --commune : la base commune V3 (catalogue des greffes) ; --authentification : comment
//       ouvrir les instances des greffes (defaut : session Windows, Greffes:Authentification).
//       Un greffe en ecart ou en echec garde sa version, les autres sont livres ; --arreter oui : s'arreter sur lui.
//   RigV3.Livraison commune --paquet <dossier> --commune <chaine> [--creer oui]
//       livre la base COMMUNE et y inscrit la version ; --creer oui : la cree d'abord si elle manque.
//   RigV3.Livraison catalogue --commune <chaine> --commun-v2 <chaine COMMUN_RIG>
//       remplit (ou met a jour) le catalogue des greffes depuis la base commune de RIG v2, lue seulement.
//   RigV3.Livraison creer   --commune <chaine> --greffe <code> --paquet <dossier>
//       cree la base V3 du greffe a cote de sa base RIG v2, y inscrit la version du paquet.
//   RigV3.Livraison droits  --commune <chaine> --compte <DOMAINE\compte> [--greffe a,b] [--poser oui]
//       les droits du compte de service : le role rigv3_serveur, rien d'autre ; sans --poser, controle seul.
//   RigV3.Livraison comptes-amitel --commune <chaine> --greffe <code d'un greffe passe> [--comptes a,b] : les comptes marques Amitel de ce greffe dans la base commune (supervision)
//   RigV3.Livraison controler --commune <chaine> [--greffe a,b] [--complete-heures 26] [--journal-minutes 30] [--disque-go 20] : sauvegardes en retard, disque plein (code 1)
//   RigV3.Livraison sauvegarder --commune <chaine> --type complete|journal --dossier <vu du SQL Server> [--greffe a,b]
//       la base commune et les bases V3 (toutes celles qui sont creees), relues apres ecriture ; dit la taille du journal.
//   RigV3.Livraison restaurer --commune <chaine> --greffe <code>|commune --heure 2026-12-26T10:15:00 [--vers <nom>] [--remplacer oui]
//       la base a cette heure (horloge du SQL Server), sous un AUTRE nom, chaines signees et compteurs controles ;
//       --remplacer oui : l'echange avec la base en service, gardee a cote.
//   RigV3.Livraison echanges --greffe <code> --racine <C:\RigV3Serveur> [--commune <chaine> --allumer a,b|tous] [--eteindre a,b|tous]
//       les echanges et traitements de ce greffe, allumes ou eteints (reglages-site.json) ; n'allume que pour un greffe passe.
//   RigV3.Livraison numerotation --commune <chaine> --dernier-fichier <FICSOR_ID_FICSOR> --dernier-flux <FLUSOR_ID_FLUSOR>
//       les envois de la V3 continuent la numerotation de la base EDI de RIG v2 (une fois, avant le premier envoi).
//   RigV3.Livraison traitements --serveur <http(s)://...> [--relancer <traitement>]
//       ce qui tourne seul, ses greffes, ses derniers passages, les alertes ; en relance un (comme EdiAdmin).
//   RigV3.Livraison accuse  --dossier <accuses> --ligne "NomFichier=...;CodeEdi=...;Infos=...;Id=...;Resultat=1"
//       ecrit l'accuse d'envoi que la V3 lit : ce que la procedure CFT lance a la place d'EdiResultatEnvoi.exe.
//   RigV3.Livraison sites   --commune <chaine> [--sites <sites.json>]
//       quel site sert chaque greffe, incoherences, et la prochaine fenetre de mise a jour de
//       chaque site (hors heures d'ouverture, heure locale de ses greffes).
//   RigV3.Livraison site    --site <nom> --sortie <dossier> [--sites <sites.json>]
//       ecrit appsettings.Production.json de la partie serveur du site (paquet-serveur.ps1).
//   RigV3.Livraison rds     --ecran <publication de RigV3Desktop> --racine <dossier RDS> [--lanceur <publication de Lanceur>]
//       pose une version de l'ecran a cote des autres sur un serveur RDS (et met le lanceur a jour).
//   RigV3.Livraison releve  --rds <rds.json> [--sites <sites.json>]
//       versions de chaque partie serveur et de chaque serveur RDS ; 1 si l'une s'ecarte.
// Code de sortie : 0 tout est fait et conforme ; 1 arret (ecart, echec) ; 2 commande mal formee.
// ============================================================

try
{
    if (args.Length == 0) return Aide();
    var options = Options(args[1..]);
    string Exiger(string cle) => options.TryGetValue(cle, out var v) ? v
        : throw new ArgumentException($"option --{cle} manquante (voir l'en-tete de Program.cs).");
    var sitesJson = options.GetValueOrDefault("sites") ?? Path.Combine(AppContext.BaseDirectory, Sites.NomFichier);

    switch (args[0])
    {
        case "paquet":
        {
            var version = options.GetValueOrDefault("version") ?? VersionDeLOutil();
            var migrations = options.GetValueOrDefault("migrations") ?? Path.Combine(AppContext.BaseDirectory, "migrations");
            var paquet = await PaquetLivraison.ConstruireAsync(migrations, Exiger("sortie"), version);
            Console.WriteLine($"Paquet {paquet.Version} : {paquet.Manifeste.Migrations.Count} migration(s), {paquet.Manifeste.Schema.Count} objet(s) " +
                              $"de schema, empreinte {paquet.Empreinte[..12]}, dans {paquet.Dossier}.");
            return 0;
        }
        case "livrer" or "ecart":
        {
            var paquet = PaquetLivraison.Lire(Exiger("paquet"));
            var livreur = new Livreur(Catalogue(Exiger("commune"), options.GetValueOrDefault("authentification")), Console.WriteLine);
            var rapport = await livreur.LivrerAsync(paquet, Vagues.Lire(Exiger("vague")), controleSeul: args[0] == "ecart", arreter: Oui(options, "arreter"));
            Console.WriteLine(rapport.Texte());
            if (options.TryGetValue("rapport", out var fichier))
                await File.WriteAllTextAsync(fichier, JsonSerializer.Serialize(rapport, new JsonSerializerOptions(JsonSerializerDefaults.Web) { WriteIndented = true }));
            return rapport.Reussie ? 0 : 1;
        }
        case "sites":
        {
            var sites = Sites.Lire(sitesJson);
            var catalogue = await Catalogue(Exiger("commune"), options.GetValueOrDefault("authentification")).ListerAsync();
            foreach (var a in sites.Repartir(catalogue))
                Console.WriteLine($"{a.Greffe,-6} {a.Nom,-28} {a.Instance,-18} {(a.EstOutreMer ? "outre-mer" : "metropole"),-10} -> {a.Site ?? "AUCUN SITE"}");
            foreach (var site in sites.Liste)
            {
                var fuseaux = sites.Fuseaux(site, catalogue);
                if (fuseaux.Count == 0) continue;
                var f = sites.ProchaineFenetre(fuseaux, DateTime.UtcNow);
                Console.WriteLine(f is { } fenetre
                    ? $"{site.Nom} : prochaine mise a jour possible du {fenetre.DebutUtc:dd/MM HH:mm} au {fenetre.FinUtc:dd/MM HH:mm} UTC ({string.Join(", ", fuseaux)})"
                    : $"{site.Nom} : AUCUNE fenetre hors heures d'ouverture dans les 8 jours ({string.Join(", ", fuseaux)})");
            }
            var incoherences = sites.Incoherences(catalogue);
            foreach (var i in incoherences) Console.WriteLine("INCOHERENCE " + i);
            return incoherences.Count == 0 ? 0 : 1;
        }
        case "site":
        {
            var site = Sites.Lire(sitesJson).Site(Exiger("site"));
            var sortie = Exiger("sortie");
            Directory.CreateDirectory(sortie);
            await File.WriteAllTextAsync(Path.Combine(sortie, "appsettings.Production.json"), Sites.ConfigurationServeur(site));
            Console.WriteLine($"appsettings.Production.json du site {site.Nom} ecrit dans {sortie}.");
            return 0;
        }
        case "rds":
        {
            // SOC-012 T01 : pose l'ecran (et le lanceur) sur un serveur RDS, depuis le poste d'exploitation
            // (--racine en \\RDS-01\c$\Program Files\RigV3), sans fermer les sessions ouvertes.
            var racine = Exiger("racine");
            var posee = RigV3.Lanceur.Installation.Poser(Exiger("ecran"), racine);
            Console.WriteLine($"Ecran {posee.Version} pose dans {posee.Dossier} : il sert au prochain lancement.");
            if (options.TryGetValue("lanceur", out var lanceur))
                foreach (var ancien in RigV3.Lanceur.Installation.PoserLanceur(lanceur, racine))
                    Console.WriteLine($"Lanceur tenu par une session, mis de cote : {ancien} (a effacer quand plus personne ne l'utilise).");
            return 0;
        }
        case "releve":
        {
            var lignes = await Releve.FaireAsync(Sites.Lire(sitesJson), Releve.LireRds(Exiger("rds")));
            Console.WriteLine(Releve.Texte(lignes));
            return lignes.All(l => l.Concorde) ? 0 : 1;
        }
        case "commune":
        {
            var paquet = PaquetLivraison.Lire(Exiger("paquet"));
            var commune = Exiger("commune");
            if (Oui(options, "creer"))
                Console.WriteLine(await Bases.CreerCommuneAsync(commune) ? "Base commune creee." : "La base commune existe deja.");
            var rapport = await new Livreur(Catalogue(commune, null), Console.WriteLine).LivrerCommuneAsync(paquet, commune);
            Console.WriteLine(rapport.Texte());
            return rapport.Reussie ? 0 : 1;
        }
        default:
            return await Exploitation.JouerAsync(args[0], Exiger, options, Catalogue, Console.Out) ?? Aide();
    }
}
catch (ArgumentException e)
{
    Console.Error.WriteLine(e.Message);
    return 2;
}
catch (Exception e) when (e is InvalidOperationException or RigV3.Base.ErreurMigration or Microsoft.Data.SqlClient.SqlException or HttpRequestException or RigV3.Serveur.Socle.Greffes.GreffeInconnu or RigV3.Serveur.Socle.Greffes.BaseGreffeInjoignable)
{
    Console.Error.WriteLine(e.Message);
    return 1;
}

static int Aide()
{
    Console.Error.WriteLine("RigV3.Livraison paquet|commune|catalogue|creer|livrer|ecart|droits|sauvegarder|controler|restaurer|echanges|numerotation|comptes-amitel|traitements|accuse|sites|site|rds|releve [--option valeur ...] : voir l'en-tete de Program.cs.");
    return 2;
}

static bool Oui(Dictionary<string, string> options, string cle) => options.GetValueOrDefault(cle) is "oui" or "1";

static Dictionary<string, string> Options(string[] morceaux)
{
    var options = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
    for (var i = 0; i < morceaux.Length; i++)
    {
        if (!morceaux[i].StartsWith("--") || i + 1 >= morceaux.Length)
            throw new ArgumentException($"option mal formee : « {morceaux[i]} » (attendu : --nom valeur).");
        options[morceaux[i][2..]] = morceaux[++i];
    }
    return options;
}

static CatalogueGreffes Catalogue(string commune, string? authentification)
{
    var configuration = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
    {
        [CatalogueGreffes.CleAuthentification] = authentification,
    }).Build();
    return new CatalogueGreffes(new BaseRig(commune), configuration);
}

static string VersionDeLOutil()
    => RigV3.Contrats.Socle.VersionV3.Normaliser(
        typeof(Livreur).Assembly.GetCustomAttributes(typeof(System.Reflection.AssemblyInformationalVersionAttribute), false)
            .OfType<System.Reflection.AssemblyInformationalVersionAttribute>().FirstOrDefault()?.InformationalVersion ?? "0.0.0");
