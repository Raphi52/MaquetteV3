using System.Collections.Concurrent;
using System.Security.Cryptography;
using Microsoft.Extensions.DependencyInjection;
using RigV3.Serveur.Socle.Chaines;

namespace ParcoursCompletCheck;

/// <summary>
/// La clé de signature du banc : en mémoire, une par greffe, jamais dans le magasin de clés de la personne qui lance le banc (comme
/// CoffreMemoire de tests/SocleChainesCheck et CoffreMemoireBanc de tests/RecopieRetourCheck). Le banc l'inscrit AVANT les modules du
/// serveur (ServeurRig.Construire, réglages « avant ») : le TryAdd de ModuleChaines garde alors celle-ci ; les factures et les
/// encaissements que les sondes écrivent sont signés avec elle. Sortie le 03/12/2026 (conv-2336) de la sonde « Certification NF525 »
/// (Sondes/Chaines.cs), supprimée avec l'écran retiré de la V3.
/// </summary>
public sealed class CoffreMemoireBanc : ICoffreCles
{
    private readonly ConcurrentDictionary<string, ECDsa> cles = new(StringComparer.OrdinalIgnoreCase);

    public static void Inscrire(IServiceCollection services) => services.AddSingleton<ICoffreCles>(new CoffreMemoireBanc());

    public ECDsa CleDuGreffe(string codeGreffe) => cles.GetOrAdd(codeGreffe, _ => ECDsa.Create(ECCurve.NamedCurves.nistP256));

    public string Conteneur(string codeGreffe) => $"memoire du banc ParcoursCompletCheck ({codeGreffe})";
}
