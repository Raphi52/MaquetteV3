using RigV3.Contrats.Socle;
using RigV3.RechercheNationale;

namespace RigV3.Serveur.Socle.RechercheNationale;

// ============================================================
// LES NOMS DES GREFFES DANS L'INDEX, et le filtre « qui voit quoi » vu de la sortie du serveur (plan-d1422f81, lot 2,
// 10/12/2026). Mode d'emploi : docs/recherche-nationale.md.
//
// Le greffe qui cherche est celui de la SESSION de l'agent (le {greffe} de l'adresse, ou l'agent est admis). Ce qu'il voit
// est regle dans la base commune (VisibiliteGreffes, lot 4), qui a remplace la configuration RechercheNationale:Visibilite
// du lot 2 ; la prevention n'est jamais dans l'index (lot 1). Le serveur applique ; l'ecran ne recoit que le resultat.
//
// LES NOMS. Dans l'index, un greffe porte le nom de sa base sans « RIG_ » (RIG_AMIENS -> AMIENS). Celui du greffe de la
// session se lit donc dans la base V2 de sa fiche au catalogue, sauf si la configuration le nomme
// (RechercheNationale:NomDansIndex:<code>) : une copie de dev porte un autre nom de base que la base qu'elle copie.
// ============================================================

public sealed class VisibiliteNationale
{
    /// <summary>Section : <c>RechercheNationale:NomDansIndex:&lt;code au catalogue&gt; = &lt;nom dans l'index&gt;</c>.</summary>
    public const string CleNomDansIndex = "RechercheNationale:NomDansIndex";

    private readonly Dictionary<string, string> noms = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>Lit les noms dans l'index que la configuration donne aux greffes du catalogue.</summary>
    public VisibiliteNationale(IConfiguration configuration)
    {
        foreach (var code in configuration.GetSection(CleNomDansIndex).GetChildren())
            if (!string.IsNullOrWhiteSpace(code.Value)) noms[code.Key.Trim()] = code.Value.Trim().ToUpperInvariant();
    }

    /// <summary>Le nom dans l'index du greffe <paramref name="fiche"/> du catalogue : celui de la configuration, sinon sa base
    /// V2 sans « RIG_ » (la regle du chargement).</summary>
    public string NomDansIndex(FicheGreffe fiche)
    {
        if (noms.TryGetValue(fiche.Code, out var nom)) return nom;
        var baseV2 = fiche.BaseV2.Trim();
        return (baseV2.StartsWith("RIG_", StringComparison.OrdinalIgnoreCase) ? baseV2[4..] : baseV2).ToUpperInvariant();
    }

    /// <summary>Vrai si <paramref name="visibles"/> laisse voir une fiche de ce greffe et de ce type.</summary>
    public static bool Laisse(IEnumerable<AnalyseurIndex.Visibilite> visibles, string greffe, string type)
        => visibles.Any(v => v.Greffe == greffe && (v.Types is null || v.Types.Contains(type)));

    /// <summary>La forme rendue a l'ecran : chaque greffe visible et ses types, en toutes lettres.</summary>
    public static GreffeVisible PourEcran(AnalyseurIndex.Visibilite v) => new(v.Greffe, [.. v.Types ?? AnalyseurIndex.Types]);
}
