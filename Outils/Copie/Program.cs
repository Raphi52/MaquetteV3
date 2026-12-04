using System.Globalization;
using Microsoft.Data.SqlClient;

namespace RigV3.Outils.Copie;

// L'OUTIL DE COPIE D'UNE BASE V2, en ligne de commande. La copie est EN CLAIR : valeurs et documents de la source recopies
// tels quels (vrais noms, vrais documents).
//
//   dotnet run --project Outils/Copie -- copier --source "<chaine V2>" --cible "<chaine copie>" --rapport <fichier.md>
//                                               [--accord <BASE>] [--tables A,B] [--max-lignes N]
//
//   --source   la base V2 (Database=… obligatoire), LUE SEULEMENT
//   --cible    la copie : serveur de CE poste seulement (docker compose up -d) ; base absente ou vide
//   --accord   source hors de ce poste : son nom de base, l'accord donne pour CETTE base
//
// Code de sortie : 0 = fait, 1 = refus ou echec, 2 = mauvais usage.
public static class Programme
{
    public static Task<int> Main(string[] args) => ExecuterAsync(args, Console.Out, Console.Error);

    public static async Task<int> ExecuterAsync(string[] args, TextWriter sortie, TextWriter erreurs)
    {
        if (args.Length == 0 || args[0] != "copier")
        {
            erreurs.WriteLine("Commande attendue : copier (voir l'en-tete de Program.cs).");
            return 2;
        }
        var o = new Dictionary<string, string>(StringComparer.Ordinal);
        for (var i = 1; i < args.Length; i++)
        {
            if (!args[i].StartsWith("--", StringComparison.Ordinal) || i + 1 >= args.Length)
            {
                erreurs.WriteLine($"Argument inattendu : {args[i]}");
                return 2;
            }
            o[args[i][2..]] = args[++i];
        }
        string? Opt(string n) => o.GetValueOrDefault(n);
        if (Opt("source") is not { } source || Opt("cible") is not { } cible)
        {
            erreurs.WriteLine("--source et --cible sont obligatoires.");
            return 2;
        }
        if (Opt("rapport") is not { } fichier) { erreurs.WriteLine("--rapport <fichier.md> est obligatoire : une copie sans rapport ne se livre pas."); return 2; }

        try
        {
            var rapport = await CopieV2.CopierAsync(new OptionsCopie
            {
                Source = source,
                Cible = cible,
                Accord = Opt("accord"),
                Tables = Opt("tables")?.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries),
                MaxLignes = Opt("max-lignes") is { } m ? long.Parse(m, CultureInfo.InvariantCulture) : null,
                FichierRapport = fichier,
                Journal = sortie,
            });
            sortie.WriteLine($"Copie faite : {rapport.Volumes.Count} tables, {rapport.Anomalies.Count} anomalie(s). Rapport : {fichier}");
            return rapport.Anomalies.Count == 0 ? 0 : 1;
        }
        catch (Exception e) when (e is RefusCopie or InvalidOperationException or ArgumentException or SqlException or IOException)
        {
            erreurs.WriteLine($"Refus ou echec : {e.Message}");
            return 1;
        }
    }
}
