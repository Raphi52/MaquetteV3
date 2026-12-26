// Le serveur de la V3 de RIG. Tout le montage est dans ServeurRig.cs : le banc
// tests/ServeurCheck demarre exactement le meme serveur, en memoire.
//
//   dotnet run --project Serveur/RigV3.Serveur.csproj --urls http://127.0.0.1:5080
//   (base : variable ConnectionStrings__RigV3 ; voir docs/reconstruction/architecture.md)
//
// SOC-010 : sur les sites (Amitel, Antilles, Reunion, Polynesie), il tourne en service
// Windows (paquet du site : Outils/Livraison/paquet-serveur.ps1). UseWindowsService
// repond au gestionnaire de services (demarrage, arret) et pose le dossier de l'exe comme
// racine du contenu ; lance hors service (dotnet run, bancs), il ne change rien.

// Pose dans <Racine>\versions\<version>, il lit aussi <Racine>\reglages-site.json : les reglages
// du site survivent aux mises a jour (Socle/Exploitation/ReglagesDuSite.cs).

using Microsoft.Extensions.Logging.EventLog;
using RigV3.Serveur.Socle.Exploitation;

RigV3.Serveur.ServeurRig.Construire(args, b =>
{
    b.Host.UseWindowsService(o => o.ServiceName = "RigV3Serveur");
    // Au journal des evenements Windows, rien de ce que le journal technique ecrit deja, masque (JournalErreurs.cs) : un message de SQL Server cite la valeur fautive,
    // donc un nom. Y restent les pannes de demarrage (hote) et le repli du journal technique quand la base commune ne repond pas.
    b.Logging.AddFilter<EventLogLoggerProvider>("RigV3", LogLevel.None);
    b.Logging.AddFilter<EventLogLoggerProvider>(typeof(RigV3.Serveur.Socle.Supervision.JournalErreurs).FullName, LogLevel.Warning);
    ReglagesDuSite.Brancher(b.Configuration, ReglagesDuSite.Chemin(AppContext.BaseDirectory));
}).Run();
