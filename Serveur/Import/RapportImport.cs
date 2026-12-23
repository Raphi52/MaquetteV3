using System.Text;

namespace RigV3.Serveur.Import;

/// <summary>Une table neuve ecrite (ou relue, en controle seul : Lues = Ecrites = ses lignes importees).</summary>
public sealed record TableImportee(string Domaine, string TableV3, long Lues, long Ecrites, long Rejetees, long DureeMs)
{
    /// <summary>Les lignes V2 que la V3 connaissait deja : ni reecrites, ni controlees (<see cref="LignesEnPlace"/>).</summary>
    public long DejaLa { get; init; }

    /// <summary>Les lignes V2 qui visent une ligne supprimee dans la V3 : elles n'entrent pas.</summary>
    public long Ecartees { get; init; }

    internal string EnClair => (DejaLa > 0 ? $"{DejaLa} deja la, " : "") + $"{Ecrites} ecrites, {Rejetees} rejetees" + (Ecartees > 0 ? $", {Ecartees} ecartee(s) : {LignesEnPlace.Suit}" : "");
}

/// <summary>Une ligne V2 non ecrite, et pourquoi.</summary>
public sealed record Rejet(string TableV3, string? IdV2, string Motif);

/// <summary>Un ecart du controle : <paramref name="Controle"/> (« lignes », « somme MontantTtc », « numeros NumeroFacture »,
/// « liens IdClient ») n'est pas egal entre la V2 et la V3.</summary>
public sealed record Ecart(string Domaine, string TableV3, string Controle, string? ValeurV2, string? ValeurV3, string Detail)
{
    public string Texte => $"{TableV3} — {Controle} : {Detail}";
}

/// <summary>Un domaine du passage, et ce qu'il est devenu.</summary>
/// <param name="Etat">Fini, Ecart (refuse sur un ecart : rien n'est garde), Refuse, Interrompu, NonTente (un domaine d'avant a echoue).</param>
public sealed record DomaineImporte(string Domaine, string Etat, string? Motif, int Controles);

/// <summary>La base V2 lue, dans son instantane : de quoi dire qu'elle l'a ete, meme sans domaine a importer.</summary>
public sealed record ApercuV2(int Tables, long Lignes);

/// <summary>
/// Ce qu'un passage de l'import a fait. <see cref="CodeSortie"/> : 0 fini sans ecart ; 1 ecart (import refuse, rien n'est garde du
/// domaine) ; 2 refuse avant toute ecriture ; 4 interrompu sur un incident (rien n'est garde du domaine en cours, relancer).
/// </summary>
/// <param name="IdImport">La ligne d'imp.Import ; null : rien n'a ete journalise (journal absent, ou rien a faire pour donnees-dev).</param>
/// <param name="Declares">Les domaines declares (regles trouvees), importes ou non.</param>
public sealed record RapportImport(
    int? IdImport, string Mode, string Etat, string? Motif, string BaseV2, string BaseV3, string? Instantane, DateTime? InstantaneLe,
    long DureeMs, IReadOnlyList<string> Declares, IReadOnlyList<DomaineImporte> Domaines, IReadOnlyList<TableImportee> Tables,
    IReadOnlyList<Ecart> Ecarts, IReadOnlyList<Rejet> Rejets, ApercuV2? V2)
{
    public int CodeSortie => Etat switch { "Fini" => 0, "Ecart" => 1, "Refuse" => 2, _ => 4 };

    /// <summary>Le rapport lisible, imprime par l'outil apres le suivi.</summary>
    public string Texte()
    {
        var s = new StringBuilder();
        s.AppendLine($"{(Mode == "Import" ? "IMPORT A SENS UNIQUE" : "CONTROLE DES ECARTS (controle seul)")} — base V2 {BaseV2} -> base V3 {BaseV3}");
        s.AppendLine($"Journal : {(IdImport is { } id ? $"imp.Import n° {id}" : "aucune ligne")} ; etat {Etat}{(Motif is null ? "" : $" : {Motif}")} ; {DureeMs} ms");
        if (Instantane is not null) s.AppendLine($"Lu dans l'instantane {Instantane} du {InstantaneLe:yyyy-MM-dd HH:mm:ss}");
        if (V2 is { } v2) s.AppendLine($"Base V2 : {v2.Tables} tables, {v2.Lignes} lignes");
        s.AppendLine($"Domaines declares (Serveur/Import, IReglesImport) : {(Declares.Count == 0 ? "aucun" : string.Join(", ", Declares))}");
        foreach (var d in Domaines)
        {
            s.AppendLine($"Domaine {d.Domaine} : {d.Etat}{(d.Motif is null ? "" : $" — {d.Motif}")}");
            foreach (var t in Tables.Where(t => t.Domaine == d.Domaine))
                s.AppendLine(Mode == "Import"
                    ? $"  {t.TableV3,-36} {t.Lues,10} lues {t.Ecrites,10} ecrites {t.Rejetees,8} rejetees {t.DureeMs,8} ms{(t.DejaLa > 0 ? $" ({t.DejaLa} deja la)" : "")}"
                    : $"  {t.TableV3,-36} {t.Ecrites,10} lignes importees");
            if (d.Controles > 0)
                s.AppendLine($"  controles : {d.Controles}, ecarts : {Ecarts.Count(e => e.Domaine == d.Domaine)}");
        }
        if (Ecarts.Count > 0)
        {
            s.AppendLine($"ECARTS ({Ecarts.Count}) — un ecart = import refuse :");
            foreach (var e in Ecarts) s.AppendLine("  " + e.Texte);
        }
        if (Rejets.Count > 0)
        {
            s.AppendLine($"REJETS ({Rejets.Count}{(Rejets.Count >= 20 ? ", les 20 premiers" : "")}) :");
            foreach (var r in Rejets.Take(20)) s.AppendLine($"  {r.TableV3} IdV2 {r.IdV2 ?? "(vide)"} : {r.Motif}");
        }
        s.Append($"Code de sortie : {CodeSortie} ({CodeSortie switch
        {
            0 => "fini, aucun ecart",
            1 => "ecart : import refuse, rien n'est garde du domaine",
            2 => "refuse avant toute ecriture",
            _ => "interrompu sur un incident : rien n'est garde du domaine en cours, relancer",
        }})");
        return s.ToString();
    }
}
