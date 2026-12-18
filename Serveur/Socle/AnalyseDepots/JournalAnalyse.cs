using Microsoft.Extensions.Logging;

namespace RigV3.Serveur.Socle.AnalyseDepots;

/// <summary>
/// LE JOURNAL TECHNIQUE DU MOTEUR D'ANALYSE (SOC-017 CA03 : aucune exception interceptee ne se perd en silence). Le moteur ne leve jamais
/// (decision 3 du plan-d1e0a60a : un echec rend « analyse impossible : raison » ou « je ne sais pas »), mais chaque exception interceptee est
/// ECRITE ici, avec son type et sa pile, pour qu'Amitel la retrouve sans aller sur le serveur. Le raison rendue a l'agent reste ecrite a part.
/// Fixe une fois par <see cref="ModuleAnalyseDepots.Composer"/> ; sans journal (bancs du moteur seul), les ecritures sont sans effet.
/// Jamais le contenu d'une piece : seulement le message de l'exception et le nom de la piece ou du controle.
/// </summary>
internal static class JournalAnalyse
{
    public static ILogger? Journal { get; set; }
}
