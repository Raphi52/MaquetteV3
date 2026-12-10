using RigV3.Contrats.Socle;
using RigV3.RechercheNationale;

namespace RigV3.Serveur.Socle.RechercheNationale;

// ============================================================
// QUI VOIT QUOI dans la recherche nationale (plan-d1422f81, decision du chef du 10/12/2026). Mode d'emploi :
// docs/recherche-nationale.md.
//
// Le greffe qui cherche est celui de la SESSION de l'agent (le {greffe} de l'adresse, ou l'agent est admis). Il voit :
//  - son propre greffe, en entier ;
//  - chaque greffe que la configuration lui ouvre, par paire « greffe qui cherche -> greffe vu », pour tous les types de
//    fiche (« * ») ou pour certains (« entreprise,dirigeant ») ;
//  - rien d'autre : sans reglage, aucun autre greffe.
// La prevention n'est jamais dans l'index (lot 1). Le serveur applique ; l'ecran ne recoit que le resultat.
// Source : la configuration du serveur, que le lot 4 remplacera par les reglages.
//
// LES NOMS. Dans l'index, un greffe porte le nom de sa base sans « RIG_ » (RIG_AMIENS -> AMIENS). Celui du greffe de la
// session se lit donc dans la base V2 de sa fiche au catalogue, sauf si la configuration le nomme
// (RechercheNationale:NomDansIndex:<code>) : une copie de dev porte un autre nom de base que la base qu'elle copie.
// ============================================================

public sealed class VisibiliteNationale
{
    /// <summary>Section : <c>RechercheNationale:Visibilite:&lt;greffe qui cherche&gt;:&lt;greffe vu&gt; = * | type,type</c>.</summary>
    public const string CleVisibilite = "RechercheNationale:Visibilite";

    /// <summary>Section : <c>RechercheNationale:NomDansIndex:&lt;code au catalogue&gt; = &lt;nom dans l'index&gt;</c>.</summary>
    public const string CleNomDansIndex = "RechercheNationale:NomDansIndex";

    /// <summary>La valeur qui ouvre tous les types de fiche d'un greffe.</summary>
    public const string TousLesTypes = "*";

    private readonly Dictionary<string, List<AnalyseurIndex.Visibilite>> ouverts = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, string> noms = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>Lit la configuration ; un type inconnu ou une paire vide arrete le demarrage du serveur, en la nommant.</summary>
    public VisibiliteNationale(IConfiguration configuration)
    {
        foreach (var code in configuration.GetSection(CleNomDansIndex).GetChildren())
            if (!string.IsNullOrWhiteSpace(code.Value)) noms[code.Key.Trim()] = code.Value.Trim().ToUpperInvariant();

        foreach (var cherche in configuration.GetSection(CleVisibilite).GetChildren())
        {
            var liste = new List<AnalyseurIndex.Visibilite>();
            foreach (var vu in cherche.GetChildren().OrderBy(v => v.Key, StringComparer.OrdinalIgnoreCase))
            {
                var cle = $"{CleVisibilite}:{cherche.Key}:{vu.Key}";
                var valeur = vu.Value?.Trim() ?? "";
                if (valeur == TousLesTypes) { liste.Add(new(vu.Key.Trim().ToUpperInvariant())); continue; }
                var types = valeur.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                    .Select(t => t.ToLowerInvariant()).Distinct().ToList();
                if (types.Count == 0)
                    throw new InvalidOperationException($"{cle} est vide : « {TousLesTypes} » ou des types de fiche ({string.Join(", ", AnalyseurIndex.Types)}) sont attendus.");
                if (types.FirstOrDefault(t => !AnalyseurIndex.Types.Contains(t)) is { } inconnu)
                    throw new InvalidOperationException($"{cle} nomme le type « {inconnu} » : types connus {string.Join(", ", AnalyseurIndex.Types)}, ou « {TousLesTypes} ».");
                liste.Add(new(vu.Key.Trim().ToUpperInvariant(), [.. AnalyseurIndex.Types.Where(types.Contains)]));
            }
            ouverts[cherche.Key.Trim()] = liste;
        }
    }

    /// <summary>Le nom dans l'index du greffe <paramref name="fiche"/> du catalogue : celui de la configuration, sinon sa base
    /// V2 sans « RIG_ » (la regle du chargement).</summary>
    public string NomDansIndex(FicheGreffe fiche)
    {
        if (noms.TryGetValue(fiche.Code, out var nom)) return nom;
        var baseV2 = fiche.BaseV2.Trim();
        return (baseV2.StartsWith("RIG_", StringComparison.OrdinalIgnoreCase) ? baseV2[4..] : baseV2).ToUpperInvariant();
    }

    /// <summary>Ce que voit le greffe nomme <paramref name="greffe"/> dans l'index : lui-meme en entier d'abord, puis les
    /// greffes que la configuration lui ouvre, dans l'ordre de leur nom.</summary>
    public IReadOnlyList<AnalyseurIndex.Visibilite> Pour(string greffe)
    {
        var visibles = new List<AnalyseurIndex.Visibilite> { new(greffe) };
        if (ouverts.TryGetValue(greffe, out var autres))
            visibles.AddRange(autres.Where(v => !string.Equals(v.Greffe, greffe, StringComparison.OrdinalIgnoreCase)));
        return visibles;
    }

    /// <summary>Vrai si <paramref name="visibles"/> laisse voir une fiche de ce greffe et de ce type.</summary>
    public static bool Laisse(IEnumerable<AnalyseurIndex.Visibilite> visibles, string greffe, string type)
        => visibles.Any(v => v.Greffe == greffe && (v.Types is null || v.Types.Contains(type)));

    /// <summary>La forme rendue a l'ecran : chaque greffe visible et ses types, en toutes lettres.</summary>
    public static GreffeVisible PourEcran(AnalyseurIndex.Visibilite v) => new(v.Greffe, [.. v.Types ?? AnalyseurIndex.Types]);
}
