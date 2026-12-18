using System.Globalization;
using System.Text.Json;

namespace RigV3.Contrats.Socle;

/// <summary>
/// Les adresses de L'ANALYSE DES DEPOTS DE COMPTES ANNUELS DEMATERIALISES (DCA) et de l'avis du greffier (plan-d1e0a60a, lot 4 ; cadrage :
/// docs/analyse-dca/cadrage.md). Le serveur les publie (Serveur/Socle/AnalyseDepots/ModuleAnalyseDepots.cs), l'ecran DCA les appelle.
///
/// Chaque adresse porte le greffe (<c>{greffe}</c>) : les analyses vivent dans la base V3 de CE greffe, a cote de son v2.DEMAT_DCA. Toutes
/// exigent un agent admis du greffe (401, 403, 404 greffe absent du catalogue, 503 base muette). Un refus porte son motif
/// (<see cref="RefusGreffe"/>) : 400 identifiant absent, non numerique ou negatif ; 404 flux ou analyse introuvable.
/// </summary>
public static class RoutesAnalyseDepots
{
    /// <summary>
    /// POST : lance l'analyse du flux v2.DEMAT_DCA <c>{flux}</c> (<see cref="AnalyseDuFlux"/>). 202 quand une analyse part (etat « EnCours » :
    /// relire par GET jusqu'a « Finie » ou « Impossible ») ; 200 quand une analyse du flux est deja en cours (une seule a la fois), ou quand
    /// la derniere est finie, de la version du moteur du serveur et toujours a jour : elle est rendue telle quelle, sans doublon.
    /// « ?forcer=true » relance quand meme (pas pendant une analyse en cours).
    /// GET : la derniere analyse du flux, et si elle est perimee (<see cref="AnalyseEnregistree.Perimee"/>) ; Analyse nulle si le flux n'a
    /// jamais ete analyse.
    /// </summary>
    public const string Flux = "/socle/{greffe}/analyses-depots/{flux?}";

    /// <summary>POST <see cref="AvisEnvoye"/> : l'avis de l'agent sur un controle d'une analyse ; rend l'analyse et ses avis
    /// (<see cref="AnalyseDuFlux"/>). 400 : controle inconnu de l'analyse, analyse perimee ou remplacee par une plus recente.</summary>
    public const string Avis = "/socle/{greffe}/analyses-depots/avis";

    /// <summary>L'adresse <see cref="Flux"/> du flux <paramref name="flux"/> dans le greffe <paramref name="greffe"/>.</summary>
    public static string PourFlux(string greffe, int flux)
        => Flux.Replace("{greffe}", Uri.EscapeDataString(greffe)).Replace("{flux?}", flux.ToString(CultureInfo.InvariantCulture));

    /// <summary>L'adresse <see cref="Avis"/> du greffe <paramref name="greffe"/>.</summary>
    public static string PourAvis(string greffe) => Avis.Replace("{greffe}", Uri.EscapeDataString(greffe));
}

/// <summary>Le flux <paramref name="IdFlux"/> et sa derniere analyse (nulle : jamais analyse).</summary>
public sealed record AnalyseDuFlux(int IdFlux, AnalyseEnregistree? Analyse);

/// <summary>
/// UNE analyse enregistree (table soc.AnalyseDepot).
///   - <paramref name="Etat"/> : « EnCours », « Finie » ou « Impossible » (alors <paramref name="Raison"/> dit pourquoi : « pièces introuvables
///     (chemin) : ... », « erreur du moteur : ... », « analyse interrompue : ... ») ;
///   - <paramref name="Synthese"/> (analyse finie) : « PretAValider », « AReviser » ou « AReclamer » (alors <paramref name="TexteReclamation"/>) ;
///   - <paramref name="Resultats"/> : le detail des controles tel que la version du moteur l'a ecrit -- un tableau de ResultatControle
///     (Serveur/Socle/AnalyseDepots/Modele.cs : id, libelle, theme, verdict, preuve, raison, motifReclamation, etage), nul en cours ;
///   - <paramref name="Perimee"/> : vrai si le flux a change depuis le lancement (sa ligne v2.DEMAT_DCA ou ses pieces), ou si une analyse
///     plus recente du flux existe ; faux s'il est verifie inchange ; nul si les pieces n'ont pas pu etre verifiees (partage injoignable).
///     <paramref name="RaisonPerimee"/> dit lequel ;
///   - <paramref name="Avis"/> : l'avis qui fait foi sur chaque controle (le dernier donne).
/// </summary>
public sealed record AnalyseEnregistree(int Id, int IdFlux, string VersionMoteur, string Etat, string? Raison, string? Synthese,
                                        string? TexteReclamation, JsonElement? Resultats, string LanceePar, DateTime DebutLe, DateTime? FinLe,
                                        bool? Perimee, string? RaisonPerimee, IReadOnlyList<AvisControle> Avis);

/// <summary>L'avis qui fait foi sur un controle ; <paramref name="Remplaces"/> : le nombre d'avis precedents sur ce controle, gardes en base.</summary>
public sealed record AvisControle(string Controle, bool DAccord, string? Commentaire, string Agent, string NomAgent, DateTime DonneLe, int Remplaces);

/// <summary>L'avis envoye par l'ecran : l'analyse, le controle (son id), d'accord ou pas, un commentaire facultatif (1 000 caracteres au plus).</summary>
public sealed record AvisEnvoye(int IdAnalyse, string? Controle, bool? DAccord, string? Commentaire);
