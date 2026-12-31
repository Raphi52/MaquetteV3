using System.Text.RegularExpressions;
using RigV3Desktop.Pont.EcransGeneres;

namespace RigV3Desktop.Pont;

/// <summary>Ce qu'est l'affaire ouverte, pour savoir quels ecrans la reconnaissent a son numero.</summary>
[Flags]
public enum NatureDossier
{
    Aucune = 0,
    /// <summary>Un dossier du registre : son numero de gestion (« 2022B00004 »).</summary>
    Rcs = 1,
    /// <summary>Une instance : son numero de role (« 2023F00065 »).</summary>
    Instance = 2,
    /// <summary>Une procedure collective : son numero (« 2023RJ0021 »).</summary>
    ProcedureCollective = 4,
    /// <summary>Une inscription d'endettement (« 2024G000001 »).</summary>
    Inscription = 8,
}

// ============================================================
// QUELS ECRANS S'OUVRENT SUR LE DOSSIER D'OU L'ON VIENT (conv-3132, 23/12/2026 : « que la vue du dossier soit centrale et pouvoir faire
// toutes les actions depuis cette vue »).
//
// Depuis la page d'un dossier, chaque ecran du greffe s'ouvre (Pont/PlanTravailToutesActions.cs). Celui qui sait designer un dossier par
// son numero arrive SUR lui : sa recherche porte le numero, ou le champ « Numéro de gestion » / « N° de PC » de sa saisie est rempli. Les
// autres (le plan comptable, la composition d'une audience) s'ouvrent entiers, avec le meme retour au dossier.
//
// Rien n'est liste ici : la regle lit ce que l'ecran PROMET a l'agent dans son descripteur -- l'indication de son champ de recherche, les
// criteres du registre, les champs de sa saisie. Un ecran neuf y entre donc de lui-meme. Mesure le 23/12/2026 sur la copie de dev (route des lignes,
// les 128 ecrans generes cherches par quatre vrais numeros) : 2022B00004 et 1995B00907 trouvent leurs beneficiaires, chiffres, diligences,
// Kbis ; 2023RJ0021 ses creances, son compte PC, son juge ; 2023F00065 son instance. Une promesse que la base ne tient pas (aucune ligne)
// laisse le numero dans le champ de recherche, que l'agent efface.
// ============================================================

/// <summary>Ce que chaque ecran sait faire d'un dossier (regle ci-dessus).</summary>
public static partial class EcranSurDossier
{
    /// <summary>La nature d'une affaire d'apres le type que porte sa page : « RCS » et « JUD » (demonstration), « PC », « Instance » et
    /// « Inscription » (greffe, TypeDeLAffaire). Une affaire « JUD » de la demonstration peut etre une instance ou une procedure.</summary>
    public static NatureDossier NatureDe(string type) => type switch
    {
        DomaineGed.Rcs => NatureDossier.Rcs,
        "PC" => NatureDossier.ProcedureCollective,
        "Instance" => NatureDossier.Instance,
        "Inscription" => NatureDossier.Inscription,
        DomaineGed.Judiciaire => NatureDossier.Instance | NatureDossier.ProcedureCollective,
        _ => NatureDossier.Aucune,
    };

    /// <summary>L'ecran <paramref name="code"/> s'ouvre-t-il SUR une affaire de cette nature ?</summary>
    public static bool Vise(string code, NatureDossier nature)
    {
        if (nature == NatureDossier.Aucune) return false;
        // Un ecran fait main de la barre d'actions recoit l'affaire (web/src/plan/Aiguillage.tsx) : le catalogue dit pour quels types.
        if (ActionsDossier.Catalogue.Any(a => a.Ecran == code && VautPour(a, nature))) return true;
        return CatalogueGenere.Descripteur(code) is { } d && Vise(d, nature);
    }

    /// <summary>L'action <paramref name="a"/> de la barre vaut-elle pour une affaire de cette nature ? Une inscription n'est ni au registre ni au
    /// role : seulement ce qui vaut pour toute affaire (ses factures, son BODACC).</summary>
    public static bool VautPour(ActionDossier a, NatureDossier nature)
        => (nature.HasFlag(NatureDossier.Rcs) && a.Types.Contains(DomaineGed.Rcs))
           || ((nature & (NatureDossier.Instance | NatureDossier.ProcedureCollective)) != 0 && a.Types.Contains(DomaineGed.Judiciaire))
           || (nature.HasFlag(NatureDossier.Inscription) && a.Types.Contains(DomaineGed.Rcs) && a.Types.Contains(DomaineGed.Judiciaire));

    private static bool Vise(DescripteurEcran d, NatureDossier nature)
    {
        // Une saisie : le champ qui designe le dossier. « Immatriculation d'une société » demande un SIREN neuf : elle n'ouvre pas sur un dossier.
        if (d.Forme == FormeEcran.Saisie) return Champ(d, nature) is not null;
        // Une audience se choisit par sa date et sa chambre : le numero d'une affaire n'en montre aucune.
        if (d.Forme == FormeEcran.Audience) return false;
        // La comptabilite tient des comptes et des factures : elle connait les affaires et les PC, pas les dossiers du registre. Au tribunal, le
        // champ de recherche seul fait foi : le numero y est pose, et un critere (« Instance liée » d'une PC) n'est pas lu avec lui.
        if (nature.HasFlag(NatureDossier.Rcs) && MenuAccueil.VerbeDe(d.Code)?.Teinte != "compta"
            && (DossierRcs().IsMatch(d.Recherche) || d.Criteres.Any(c => DossierRcs().IsMatch(c)))) return true;
        if (nature.HasFlag(NatureDossier.Instance) && NumeroDeRole().IsMatch(d.Recherche)) return true;
        if (nature.HasFlag(NatureDossier.ProcedureCollective) && ProcedureCollective().IsMatch(d.Recherche)) return true;
        return nature.HasFlag(NatureDossier.Inscription) && NumeroDInscription().IsMatch(d.Recherche);
    }

    /// <summary>Le champ de sa saisie (cle « Etape › Libelle ») ou l'ecran <paramref name="code"/> attend le numero du dossier ; null s'il
    /// n'en a pas, ou si ce n'est pas une saisie.</summary>
    public static string? Champ(string code, NatureDossier nature)
        => CatalogueGenere.Descripteur(code) is { Forme: FormeEcran.Saisie } d ? Champ(d, nature) : null;

    private static string? Champ(DescripteurEcran d, NatureDossier nature)
    {
        // Le champ le dit, ou la consigne de son etape quand il y est seul (« Entreprise » : « Le dossier RCS par son numéro de gestion… »).
        // Le « Numéro de gestion » du précédent exploitant est celui d'un AUTRE dossier : sans ce filtre, une immatriculation s'ouvrait sur un dossier (31/12/2026).
        string? Trouver(Regex libelle, string consigne) => d.Marches.Where(m => m.Titre != "Précédent exploitant")
            .SelectMany(m => m.Champs.Where(c => libelle.IsMatch(c.Libelle) || (m.Champs.Length == 1 && m.Consigne.Contains(consigne, StringComparison.OrdinalIgnoreCase)))
                                     .Select(c => $"{m.Titre} › {c.Libelle}")).FirstOrDefault();
        return (nature.HasFlag(NatureDossier.Rcs) ? Trouver(ChampGestion(), "par son numéro de gestion") : null)
               ?? (nature.HasFlag(NatureDossier.ProcedureCollective) ? Trouver(ChampProcedure(), "par son numéro de procédure") : null);
    }

    [GeneratedRegex(@"dossier RCS|\bdossier ou\b|\bun dossier\b|(numéro|n°) (de )?dossier|gestion|\bSIREN\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex DossierRcs();

    [GeneratedRegex(@"\brôle\b|\br[ôo]les?\b|\binstance\b|(numéro|n°) d'affaire\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex NumeroDeRole();

    [GeneratedRegex(@"\b(une|numéro de|n° de|n°|compte) PC\b|\bde PC\b|procédure collective|\bune procédure\b|(numéro|n°) de (la )?procédure", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex ProcedureCollective();

    [GeneratedRegex(@"\binscription\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex NumeroDInscription();

    [GeneratedRegex(@"^(numéro|n°) de gestion( ou .+)?$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex ChampGestion();

    [GeneratedRegex(@"^(numéro|n°) (de )?(la )?(PC|procédure)( collective)?( ou .+)?$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex ChampProcedure();
}
