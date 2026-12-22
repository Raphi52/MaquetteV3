using System.Text;

namespace RigV3.Temoins;

/// <summary>
/// La part des routes de lecture que les temoins couvrent. Une route est COUVERTE quand une de ses reponses au moins est une lecture reussie
/// (moins de 400) qui rend des DONNEES ; reussie mais toujours vide (Reponse.Vide), elle est comptee a part : sa comparaison ne prouve presque
/// rien. La route des listes d'ecrans generes et celle de leurs fiches se comptent aussi ecran par ecran : 149 lecteurs derriere une adresse.
/// </summary>
public static class Couverture
{
    public sealed record Ligne(string Route, bool Lecture, string? Raison, int Appels, int Reussies, int Pleines)
    {
        public string Etat => !Lecture ? "écriture" : Pleines > 0 ? "couverte" : Reussies > 0 ? "toujours vide" : "non couverte";
    }

    /// <summary>Chaque route que le serveur publie, puis (<paramref name="ecrans"/>) chaque ecran genere.</summary>
    public static IReadOnlyList<Ligne> Lignes(FichierTemoins t, bool ecrans)
    {
        static Ligne Compter(string route, bool lecture, string? raison, IEnumerable<Reponse> reponses)
        {
            var siennes = reponses.ToList();
            return new(route, lecture, raison, siennes.Count, siennes.Count(r => r.Statut < 400), siennes.Count(r => r.Statut < 400 && !r.Vide));
        }
        var parModele = t.Reponses.ToLookup(r => r.Modele);
        var lignes = t.EnTete.Routes.Select(r => Compter(r.Modele, r.Lecture, r.Raison, parModele[r.Modele])).ToList();
        if (ecrans) lignes.AddRange(t.Reponses.Where(r => r.Modele is Decouverte.RouteLignes or Decouverte.RouteFiche).GroupBy(r => r.Route)
                                     .OrderBy(g => g.Key, StringComparer.Ordinal).Select(g => Compter(g.Key, true, null, g)));
        return lignes;
    }

    public static string Phrase(FichierTemoins t)
    {
        var lectures = Lignes(t, ecrans: false).Where(l => l.Lecture).ToList();
        var ecrans = Lignes(t, ecrans: true).Where(l => l.Route.EndsWith("/lignes", StringComparison.Ordinal) && l.Route != Decouverte.RouteLignes).ToList();
        int Compte(IEnumerable<Ligne> l, string etat) => l.Count(x => x.Etat == etat);
        return $"{Compte(lectures, "couverte")} routes de lecture couvertes sur {lectures.Count} ({Compte(lectures, "toujours vide")} toujours vides, {Compte(lectures, "non couverte")} non couvertes) ; " +
               $"{Compte(ecrans, "couverte")} listes d'écrans générés couvertes sur {ecrans.Count} ({Compte(ecrans, "toujours vide")} toujours vides) ; " +
               $"{t.Reponses.Count} réponses, dont {t.Reponses.Count(r => r.Vide)} vides et {t.Reponses.Count(r => r.Statut >= 400)} en erreur dans le témoin.";
    }

    /// <summary>routes.tsv : chaque route du serveur et chaque ecran genere, sans aucune donnee du greffe.</summary>
    public static string Tableau(FichierTemoins t)
    {
        var s = new StringBuilder("route\tétat\tappels\tréussis\tavec données\traison\n");
        foreach (var l in Lignes(t, ecrans: true))
            s.Append($"{l.Route}\t{l.Etat}\t{l.Appels}\t{l.Reussies}\t{l.Pleines}\t" +
                     $"{(l.Etat is "écriture" or "couverte" ? "" : l.Raison ?? (l.Appels == 0 ? "aucun appel" : l.Reussies == 0 ? "toutes ses réponses sont en erreur" : "aucune donnée dans la base figée"))}\n");
        return s.ToString();
    }
}
