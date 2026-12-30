using RigV3.Contrats.EcransGeneres;

namespace RigV3.Serveur.Socle.EcransGeneres;

/// <summary>LA REGLE D'UNE VALEUR CHOISIE, APPLIQUEE A UNE SAISIE (<see cref="RegleDeSaisie"/>) : ce qui est montre, ce qui est exige, et les refus de l'ecrivain. Le meme calcul que la page
/// (web/src/ecrans/formes/etapesSelon.ts) ; rien ici n'est propre a un ecran.</summary>
public static class ReglesDeSaisie
{
    private static string Etape(string cle) => cle.Split(" › ", 2)[0];
    private static bool EstEtape(string cle) => !cle.Contains(" › ", StringComparison.Ordinal);

    private static string Valeur(string? saisie)
    {
        var v = (saisie ?? "").Split(" · ", 2)[0].Trim();
        return v is "[]" ? "" : v is "true" or "1" or "Oui" ? "oui" : v;
    }

    private static bool Tenue(ConditionDeSaisie c, Func<string, string?> lu)
        => c.Valeurs.Length == 0 ? Valeur(lu(c.Champ)).Length > 0 : c.Valeurs.Contains(Valeur(lu(c.Champ)), StringComparer.OrdinalIgnoreCase);

    /// <summary>L'etat d'une etape ou d'un champ pour ces valeurs ; Facultatif quand la regle n'en dit rien. Un champ d'une etape masquee est masque.</summary>
    public static string Etat(RegleDeSaisie regle, string cle, Func<string, string?> lu)
    {
        var propre = EtatPropre(regle, cle, lu);
        if (EstEtape(cle) || propre == RegleDeChamp.Masque) return propre;
        var etape = EtatPropre(regle, Etape(cle), lu);
        if (etape == RegleDeChamp.Masque) return RegleDeChamp.Masque;
        if (propre != RegleDeChamp.Obligatoire || etape == RegleDeChamp.Obligatoire) return propre;
        // Une etape facultative que l'agent n'a pas commencee n'exige rien.
        return regle.Champs.Keys.Any(c => !EstEtape(c) && Etape(c) == Etape(cle) && Valeur(lu(c)).Length > 0) ? propre : RegleDeChamp.Facultatif;
    }

    private static string EtatPropre(RegleDeSaisie regle, string cle, Func<string, string?> lu)
    {
        if (!regle.Champs.TryGetValue(cle, out var r)) return RegleDeChamp.Facultatif;
        if (r.Etat == RegleDeChamp.Masque || (r.MontreSi is { } montre && !Tenue(montre, lu))) return RegleDeChamp.Masque;
        var exige = r.Etat == RegleDeChamp.Obligatoire || (r.ExigeSi is { } si && Tenue(si, lu));
        return exige && !r.SaufSi.Any(c => Valeur(lu(c)).Length > 0) ? RegleDeChamp.Obligatoire : RegleDeChamp.Facultatif;
    }

    /// <summary>Ajoute a <paramref name="erreurs"/> ce que la regle refuse et que l'ecrivain n'a pas deja dit : un champ ou une etape exiges et vides, une saisie dans une etape ou un champ
    /// que cette valeur ne montre pas (un seul refus par etape masquee).</summary>
    public static void Controler(RegleDeSaisie regle, Func<string, string?> lu, List<ChampEnErreur> erreurs)
    {
        bool Dit(string cle) => erreurs.Any(e => e.Champ == cle);
        bool EtapeDite(string etape) => erreurs.Any(e => e.Champ == etape || e.Champ.StartsWith(etape + " › ", StringComparison.Ordinal));
        var pour = $"pour « {regle.Libelle} »";
        foreach (var etape in regle.Champs.Keys.Select(Etape).Distinct().ToArray())
        {
            var champs = regle.Champs.Keys.Where(c => !EstEtape(c) && Etape(c) == etape).ToArray();
            var remplis = champs.Where(c => Valeur(lu(c)).Length > 0).ToArray();
            var etat = Etat(regle, etape, lu);
            if (etat == RegleDeChamp.Masque)
            {
                if (remplis.Length > 0 && !EtapeDite(etape))
                    erreurs.Add(new ChampEnErreur(remplis[0], $"L'étape « {etape} » ne sert pas {pour} avec les choix faits : videz ses champs."));
                continue;
            }
            foreach (var champ in champs.Where(c => !Dit(c)))
            {
                var libelle = champ[(etape.Length + 3)..];
                var e = Etat(regle, champ, lu);
                if (e == RegleDeChamp.Masque && remplis.Contains(champ))
                    erreurs.Add(new ChampEnErreur(champ, $"« {libelle} » ne sert pas {pour} avec les choix faits : videz ce champ."));
                else if (e == RegleDeChamp.Obligatoire && !remplis.Contains(champ))
                    erreurs.Add(new ChampEnErreur(champ, $"« {libelle} » est obligatoire {pour}."));
            }
            // Une etape exigee sans champ exige : l'un de ses champs, au choix. Rien si cette valeur n'en montre aucun.
            if (etat == RegleDeChamp.Obligatoire && remplis.Length == 0 && !EtapeDite(etape)
                && champs.FirstOrDefault(c => Etat(regle, c, lu) != RegleDeChamp.Masque) is { } premier)
                erreurs.Add(new ChampEnErreur(premier, $"L'étape « {etape} » est obligatoire {pour} : remplissez au moins un de ses champs."));
        }
    }
}
