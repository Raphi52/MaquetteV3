using System.IO;
using System.Text.RegularExpressions;

/// <summary>
/// AUCUNE DEMANDE VALIDEE SANS SA DATE (lot 37 du plan-9ec7f16d, 24/12/2026). Dans RIG v2, deux declencheurs de la base datent toute demande qui passe a l'etat « V »
/// (BaseDeDonnées\RigDatabase\dbo\Tables\DEMANDE.sql:189-234) ; la base V3 ne les a pas. Leur regle vit a un seul endroit : DemandesRcs.CreerAsync (creation) et
/// CreationV2.DaterValidationAsync (changement d'etat). Ce banc lit Serveur/ et refuse ce qui la contourne. Sans la date, la demande manque aux listes par date.
/// </summary>
internal static partial class ValidationDatee
{
    /// <summary>Les ecritures « = @etat » dont l'etat n'est jamais « V » : une reclamation, un refus, ou un flux recu qualifie.</summary>
    private static readonly Dictionary<string, string> JamaisValidees = new()
    {
        ["EcrivainComptesAnnuels.cs"] = "reclamation ou refus (N, W, O)",
        ["EcrivainImmatriculation.cs"] = "reclamation ou refus (N, W, O)",
        ["EcrivainModificationRcs.cs"] = "reclamation ou refus (N, W, O)",
        ["DematComptesAnnuels.cs"] = "flux recu, qualifie (Q)",
        ["InpiFormalites.cs"] = "flux recu, qualifie (Q)",
    };

    [GeneratedRegex("UPDATE\\s+(rcs\\.Demande|d)\\s+SET\\b(?<corps>(?:(?!\\bWHERE\\b)[^\"])*?Etat\\s*=\\s*(?<etat>'V'|@etat|CASE)[^\"]*)\"", RegexOptions.Singleline)]
    private static partial Regex Changement();

    [GeneratedRegex("geste\\.InsererAsync\\(\\s*\"rcs\\.Demande\"|INSERT\\s+(INTO\\s+)?rcs\\.Demande\\b(?!_)", RegexOptions.Singleline)]
    private static partial Regex CreationDirecte();

    /// <summary>Les ecritures fautives de ce texte : « ligne : pourquoi ».</summary>
    internal static List<string> Fautives(string nom, string texte)
    {
        var fautes = new List<string>();
        int Ligne(int position) => texte.AsSpan(0, position).Count('\n') + 1;
        foreach (Match m in Changement().Matches(texte))
        {
            var corps = m.Groups["corps"].Value;
            if (corps.Contains("ValideeLe", StringComparison.Ordinal)) continue;
            if (m.Groups["etat"].Value != "'V'" && JamaisValidees.ContainsKey(nom)) continue;
            // « CASE » qui ne rend jamais V (l'abandon d'une demande qualifiee).
            if (m.Groups["etat"].Value == "CASE" && !corps.Contains("@etat", StringComparison.Ordinal) && !corps.Contains("'V'", StringComparison.Ordinal)) continue;
            // La date suit dans la meme methode : l'appel commun dans les 900 caracteres.
            if (texte.Substring(m.Index, Math.Min(m.Length + 900, texte.Length - m.Index)).Contains("DaterValidationAsync(", StringComparison.Ordinal)) continue;
            fautes.Add($"{nom}:{Ligne(m.Index)} passe une demande a l'etat valide sans la dater (CreationV2.DaterValidationAsync)");
        }
        // La creation commune elle-meme ecrit la ligne.
        if (nom != "DemandesRcs.cs") foreach (Match m in CreationDirecte().Matches(texte))
            fautes.Add($"{nom}:{Ligne(m.Index)} cree une demande sans DemandesRcs.CreerAsync, qui date les demandes validees");
        return fautes;
    }

    internal static void Verifier(string racine, Action<bool, string> exiger)
    {
        var fichiers = Directory.EnumerateFiles(Path.Combine(racine, "Serveur", "Socle"), "*.cs", SearchOption.AllDirectories).ToList();
        var fautes = fichiers.SelectMany(f => Fautives(Path.GetFileName(f), File.ReadAllText(f))).ToList();
        exiger(fichiers.Count > 100 && fautes.Count == 0,
            $"aucune demande validee sans sa date dans Serveur/Socle ({fichiers.Count} fichiers lus){(fautes.Count > 0 ? " : " + string.Join(" ; ", fautes) : "")}");
        // Le banc voit bien les trois fautes qu'il cherche, et laisse passer l'ecriture datee.
        exiger(Fautives("X.cs", "\"UPDATE rcs.Demande SET Etat = 'V' WHERE Id = @id\"").Count == 1
               && Fautives("X.cs", "\"UPDATE rcs.Demande SET Etat = @etat WHERE Id = @id\"").Count == 1
               && Fautives("X.cs", "geste.InsererAsync(\"rcs.Demande\", \"Id\"").Count == 1
               && Fautives("DemandesRcs.cs", "geste.InsererAsync(\"rcs.Demande\", \"Id\"").Count == 0
               && Fautives("X.cs", "\"UPDATE rcs.Demande SET Etat = 'V', ValideeLe = @m WHERE Id = @id\"").Count == 0,
            "contre-epreuve : une validation sans date et une creation directe sont vues, une validation datee passe");
    }
}
