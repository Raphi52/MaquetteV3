using System.Globalization;
using System.Text;

namespace RigV3.Outils.Copie;

/// <summary>
/// LE RAPPORT DE LA COPIE : ce qui a ete lu, comment, et la forme de la base refaite. Il ne contient AUCUNE valeur des
/// bases : des noms de tables et de colonnes, des nombres, des messages d'erreur du serveur.
/// </summary>
public sealed class Rapport
{
    public string Source { get; set; } = "";
    public string Copie { get; set; } = "";
    public DateTime Debut { get; set; }
    public DateTime Fin { get; set; }
    public string? Accord { get; set; }
    public int RequetesSource { get; set; }
    public long? EcrituresSourceAvant { get; set; }
    public long? EcrituresSourceApres { get; set; }
    public long? MaxLignes { get; set; }
    /// <summary>Copie reduite fermee sur ses cles etrangeres (Fermeture.cs) : ses cles sont posees avec verification.</summary>
    public bool Fermee { get; set; }
    public int ToursFermeture { get; set; }
    public long DureeFermetureMs { get; set; }
    /// <summary>Cles etrangeres entre tables copiees que la fermeture a suivies.</summary>
    public int LiensFermes { get; set; }
    /// <summary>Lignes parentes ajoutees par la fermeture, par table (en plus des N premieres).</summary>
    public List<(string Table, long Lignes)> AjoutsFermeture { get; } = [];
    /// <summary>Copie elargie (OptionsCopie.Elargir) : les lignes ajoutees par chaque cas choisi.</summary>
    public List<(string Nom, string Table, long Lignes)> Cas { get; } = [];
    /// <summary>Copie elargie : les lignes enfants ajoutees par chaque lien enfant.</summary>
    public List<(string Lien, string Table, long Lignes)> Enfants { get; } = [];
    /// <summary>Copie reduite : les tables copiees en entier (OptionsCopie.TablesEntieres).</summary>
    public List<string> TablesEntieres { get; } = [];
    public List<(string Table, long Lignes)> Volumes { get; } = [];
    public List<string> IndexCrees { get; } = [];
    public List<string> ClesVerifiees { get; } = [];
    public List<string> ClesNonVerifiees { get; } = [];
    public List<string> ModulesCrees { get; } = [];
    public List<string> Ignores { get; } = [];
    public List<string> Anomalies { get; } = [];

    public string EnMarkdown()
    {
        var sb = new StringBuilder();
        var fr = CultureInfo.GetCultureInfo("fr-FR");
        string N(long n) => n.ToString("N0", fr);
        sb.AppendLine("# Copie d'une base V2 — rapport").AppendLine();
        sb.AppendLine($"- Source : `{Source}` (lue en lecture seule)");
        sb.AppendLine($"- Copie : `{Copie}`");
        sb.AppendLine($"- Début : {Debut:yyyy-MM-dd HH:mm:ss}, fin : {Fin:yyyy-MM-dd HH:mm:ss} ({(Fin - Debut).TotalSeconds:0} s)");
        sb.AppendLine("- **Copie en clair** : valeurs et documents de la source recopiés tels quels (vrais noms, vrais documents)");
        sb.AppendLine($"- Accord : {(Accord is null ? "source sur ce poste, pas d'accord requis" : $"donné pour `{Accord}`")}");
        if (MaxLignes is { } m)
            sb.AppendLine(Fermee
                ? $"- Copie RÉDUITE : les {N(m)} premières lignes de chaque table, puis FERMÉE sur ses clés étrangères ({LiensFermes} clés suivies) : " +
                  $"{N(AjoutsFermeture.Sum(a => a.Lignes))} lignes parentes ajoutées dans {AjoutsFermeture.Count} tables, en {ToursFermeture} tours, " +
                  $"{DureeFermetureMs / 1000.0:0.0} s ; clés étrangères posées AVEC vérification"
                : $"- Copie RÉDUITE : au plus {N(m)} lignes par table, NON fermée sur ses clés (clés étrangères posées sans vérification)");
        if (TablesEntieres.Count > 0)
            sb.AppendLine($"- Tables copiées EN ENTIER malgré la réduction ({TablesEntieres.Count}) : {string.Join(", ", TablesEntieres)}");
        sb.AppendLine();

        sb.AppendLine("## Lecture seule de la source").AppendLine();
        sb.AppendLine($"- {RequetesSource} requêtes jouées sur la source, toutes passées par la porte de lecture V2 (`LectureV2.ExigerLecture` : un SELECT seul, ni INTO ni point-virgule), connexion `ApplicationIntent=ReadOnly`.");
        sb.AppendLine(EcrituresSourceAvant is { } av && EcrituresSourceApres is { } ap
            ? $"- Écritures recensées par le serveur sur la base source (`sys.dm_db_index_usage_stats`, `user_updates`) : {N(av)} avant, {N(ap)} après{(av == ap ? " — aucune pendant la copie." : " — DES ÉCRITURES ONT EU LIEU pendant la copie (d'autres sessions écrivent-elles sur cette base ?).")}"
            : "- Écritures du serveur source : non lisibles (droit `VIEW SERVER STATE` absent) ; la garantie reste la porte de lecture.");
        sb.AppendLine();

        sb.AppendLine("## Volumes").AppendLine();
        sb.AppendLine("| Table | Lignes copiées |").AppendLine("|---|---:|");
        foreach (var (t, n) in Volumes) sb.AppendLine($"| {t} | {N(n)} |");
        sb.AppendLine();
        if (Fermee)
        {
            sb.AppendLine("Dont lignes parentes ajoutées par la fermeture sur les clés étrangères :").AppendLine();
            sb.AppendLine("| Table | Lignes ajoutées |").AppendLine("|---|---:|");
            foreach (var (t, n) in AjoutsFermeture) sb.AppendLine($"| {t} | {N(n)} |");
            sb.AppendLine();
        }
        if (Cas.Count > 0 || Enfants.Count > 0)
        {
            sb.AppendLine("Dont lignes de l'élargissement (cas choisis, puis lignes enfants des lignes copiées) :").AppendLine();
            sb.AppendLine("| Cas ou lien enfant | Table | Lignes ajoutées |").AppendLine("|---|---|---:|");
            foreach (var (nom, t, n) in Cas) sb.AppendLine($"| cas « {nom} » | {t} | {N(n)} |");
            foreach (var (lien, t, n) in Enfants) sb.AppendLine($"| enfants {lien} | {t} | {N(n)} |");
            sb.AppendLine();
        }

        sb.AppendLine("## Forme de la base").AppendLine();
        sb.AppendLine($"- {IndexCrees.Count} index et clés primaires refaits.");
        sb.AppendLine($"- {ClesVerifiees.Count} clés étrangères refaites ET vérifiées sur les données copiées (les liens tiennent) ; {ClesNonVerifiees.Count} posées sans vérification.");
        foreach (var c in ClesNonVerifiees) sb.AppendLine($"  - {c}");
        sb.AppendLine($"- {ModulesCrees.Count} vues, fonctions, procédures et déclencheurs refaits.");
        foreach (var i in Ignores) sb.AppendLine($"- Non refait : {i}");
        sb.AppendLine();

        sb.AppendLine("## Anomalies").AppendLine();
        if (Anomalies.Count == 0) sb.AppendLine("Aucune.");
        foreach (var a in Anomalies) sb.AppendLine($"- {a}");
        return sb.ToString();
    }
}
