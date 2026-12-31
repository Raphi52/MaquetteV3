using System.Globalization;
using Microsoft.Data.SqlClient;
using RigV3.Contrats.EcransGeneres;
using RigV3.Contrats.EcransMain;
using RigV3.Serveur.Socle.EcransMain;
using RigV3.Serveur.Socle.Editions;

namespace RigV3.Serveur.Socle.EcransGeneres;

/// <summary>
/// LES LIGNES DE « État d'endettement », « Registre des réquisitions » et « Statistiques des nantissements » (lot 8 du plan-502d009e, 30/12/2026 ; descripteurs : Pont/EcransGeneres/EtatsEndettement.cs).
/// SOURCES (ancien RIG) : la recherche de PROC_REQUI (LectureEntreprisesRequi.cs) ; RRME et STATNANTI, processus VB6 1337 et 1562, dont le calcul est dans Editions/FluxEtatEndettement.cs.
/// ÉTATS (règle écrite) : un débiteur sans inscription en vigueur -> AFaire, avec -> EnCours, radié -> Validee ; un état délivré facturé -> Validee, tarifé sans facture -> EnCours, sinon AFaire ;
///   un type sans inscription dans la période -> AFaire, moins qu'un an avant -> EnCours, autant ou plus -> Validee.
/// </summary>
internal sealed class LecteurEtatEndettement : IRechercheEcran
{
    public string Procedure => "PROC_ETATEND";
    public IReadOnlyCollection<string> Criteres { get; } = [];

    internal const string AvecInscriptions = "En vigueur", Neant = "Aucune inscription en vigueur";

    /// <summary>Rien avant une recherche : l'écran invite à chercher un débiteur (DescripteurEcran.Invite).</summary>
    public Task<LignesLues> LireAsync(SqlConnection baseGreffe, DateTime aujourdhui, int plafond, CancellationToken ct) => Task.FromResult(new LignesLues([], 0));

    public async Task<LignesLues> ChercherAsync(SqlConnection baseGreffe, RechercheEcran recherche, DateTime aujourdhui, int plafond, CancellationToken ct)
    {
        var texte = recherche.Texte?.Trim() ?? "";
        if (texte.Length == 0) return new LignesLues([], 0);
        // Un numéro (SIREN, gestion, non-inscrit) commence par un chiffre et n'a pas d'autre mot ; tout le reste est un nom.
        var numero = CriteresConsultation.Numero(texte);
        var estNumero = numero.Length >= 6 && char.IsDigit(numero[0]) && numero.Count(char.IsDigit) >= numero.Length - 2;
        var trouvees = await LectureEntreprisesRequi.LireAsync(baseGreffe, new RechercheEntreprises(estNumero ? "" : texte, estNumero ? numero : "", "", "", "", "", InclureRadies: true, plafond, NonInscrits: true, Moteur: true), ct);
        return new LignesLues([.. trouvees.Lignes.Where(e => e.Designation.Length > 0).Take(plafond).Select(Ligne)], trouvees.Total);
    }

    // fix-ok: deux HYDROKARST identiques à l'écran (30/12/2026) : « non inscrit » n'était que dans les précisions ; les villes, lues dans les précisions, passaient pour des natures (facettes.ts, naturesDe).
    private static LigneLue Ligne(EntrepriseLue e)
    {
        return new LigneLue(e.NonInscrit ? $"{e.Designation} — non inscrit au registre" : e.Designation, FormeLigne.Joindre(e.Siren.Length > 0 ? $"SIREN {FormeLigne.Siren(e.Siren)}" : "", e.NonInscrit ? $"non inscrit {e.Gestion}" : e.Gestion, e.Ville, e.Radie ? "radiée" : "",
            e.NbInscriptions switch { 0 => "", 1 => "1 inscription", var n => $"{n} inscriptions" }),
            e.NbInscriptions > 0 ? AvecInscriptions : Neant, e.Radie ? "Validee" : e.NbInscriptions > 0 ? "EnCours" : "AFaire", e.NbInscriptions > 0 ? [0] : [])
        { Id = Id(e.NonInscrit, e.Id), Filtres = new Dictionary<string, string> { ["Registre"] = e.NonInscrit ? "Non inscrit au registre" : "Inscrit au registre", ["Ville"] = e.Ville } };
    }

    private static string Id(bool nonInscrit, int id) => (nonInscrit ? "N" : "D") + id.ToString(CultureInfo.InvariantCulture);

    /// <summary>« D123 » (dossier) ou « N45 » (non-inscrit), relu ; null s'il ne se lit pas.</summary>
    internal static (bool NonInscrit, int Id)? Lire(string id)
        => id.Length > 1 && id[0] is 'D' or 'N' && int.TryParse(id.AsSpan(1), NumberStyles.None, CultureInfo.InvariantCulture, out var n) ? (id[0] == 'N', n) : null;
}

/// <summary>La période d'un écran : « du|au » ; une seule date suffit, vide elle est celle du libellé.</summary>
internal static class PeriodeEcran
{
    /// <param name="parDefaut">Le début d'une période vide, au jour d'une date (« ce mois », « cette année »).</param>
    internal static (DateTime Du, DateTime Au, string? Refus) Lire(string? saisie, DateTime aujourdhui, Func<DateTime, DateTime> parDefaut)
    {
        var morceaux = (saisie ?? "").Split('|');
        var (duTexte, auTexte) = (morceaux[0].Trim(), morceaux.Length > 1 ? morceaux[1].Trim() : "");
        var (du, au) = (CriteresConsultation.Date(duTexte), CriteresConsultation.Date(auTexte));
        if (duTexte.Length > 0 && du is null || auTexte.Length > 0 && au is null) return (aujourdhui.Date, aujourdhui.Date, "Cette date n'est pas valide.");
        var fin = au ?? (du > aujourdhui.Date ? du.Value : aujourdhui.Date);
        var debut = du ?? parDefaut(fin);
        return (debut, fin, debut > fin ? "La date de fin est avant la date de début." : null);
    }

    internal static DateTime Mois(DateTime d) => new(d.Year, d.Month, 1);
    internal static DateTime Annee(DateTime d) => new(d.Year, 1, 1);
    internal static string Jour(DateTime d) => d.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture);
}

/// <summary>« Registre des réquisitions » (PROC_RRME) : les états d'endettement délivrés dans la période.</summary>
internal sealed class LecteurRegistreRequisitions : IRechercheEcran
{
    internal const string Periode = "Période (ce mois par défaut)", Groupe = "États d'endettement";
    public string Procedure => "PROC_RRME";
    public IReadOnlyCollection<string> Criteres { get; } = [Periode];

    public Task<LignesLues> LireAsync(SqlConnection baseGreffe, DateTime aujourdhui, int plafond, CancellationToken ct)
        => ChercherAsync(baseGreffe, new RechercheEcran(null, new Dictionary<string, string>()), aujourdhui, plafond, ct);

    public async Task<LignesLues> ChercherAsync(SqlConnection baseGreffe, RechercheEcran recherche, DateTime aujourdhui, int plafond, CancellationToken ct)
    {
        var (du, au, refus) = PeriodeEcran.Lire(recherche.Critere(Periode), aujourdhui, PeriodeEcran.Mois);
        if (refus is not null) return new LignesLues([], 0);
        var lignes = (await EtatsEndettement.RegistreAsync(baseGreffe, du, au, ct)).Select(Ligne);
        if (recherche.Texte?.Trim() is { Length: > 0 } texte)
            lignes = lignes.Where(l => l.Valeurs.Any(v => CultureInfo.InvariantCulture.CompareInfo.IndexOf(v, texte, CompareOptions.IgnoreCase | CompareOptions.IgnoreNonSpace) >= 0));
        var toutes = lignes.ToList();
        return new LignesLues([.. toutes.Take(plafond)], toutes.Count);
    }

    /// <summary>Une cellule vide passait pour un défaut de l'écran : RIG_DEV a 36 états sans commande sur 13 633 (30/12/2026), et un état peut survivre à sa demande.</summary>
    private static string Dit(string valeur, string sinon) => valeur.Length > 0 ? valeur : sinon;

    private static LigneLue Ligne(EtatsEndettement.Etat e)
        => new(e.Debiteur, FormeLigne.Joindre(e.Demande.Length > 0 ? $"demande {e.Demande}" : "demande absente de la base", e.Client), Groupe, e.Facture.Length > 0 ? "Validee" : e.Article.Length > 0 ? "EnCours" : "AFaire", [])
        {
            Id = e.Cle,
            Valeurs = [e.Le.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture), Dit(e.Demande, "Absente de la base"), e.Facture, e.Client, e.Debiteur, Dit(e.Descriptif.Replace("|", ", "), "Non précisé")],
        };
}

/// <summary>« Statistiques des nantissements » (PROC_STATNANTI) : une ligne par type d'inscription.</summary>
internal sealed class LecteurStatistiquesNantissements : IRechercheEcran
{
    internal const string Periode = "Période (cette année par défaut)", Groupe = "Types d'inscription", Complet = "État complet (toutes les inscriptions)";
    public string Procedure => "PROC_STATNANTI";
    public IReadOnlyCollection<string> Criteres { get; } = [Periode];

    public Task<LignesLues> LireAsync(SqlConnection baseGreffe, DateTime aujourdhui, int plafond, CancellationToken ct)
        => ChercherAsync(baseGreffe, new RechercheEcran(null, new Dictionary<string, string>()), aujourdhui, plafond, ct);

    public async Task<LignesLues> ChercherAsync(SqlConnection baseGreffe, RechercheEcran recherche, DateTime aujourdhui, int plafond, CancellationToken ct)
    {
        var (du, au, refus) = PeriodeEcran.Lire(recherche.Critere(Periode), aujourdhui, PeriodeEcran.Annee);
        if (refus is not null) return new LignesLues([], 0);
        var s = await EtatsEndettement.StatistiquesAsync(baseGreffe, du, au, ct);
        var lignes = s.Types.Append(EtatsEndettement.Complet).Select(t => Ligne(s, t, t == EtatsEndettement.Complet ? Complet : EtatsEndettement.Libelle(t)))
            .OrderBy(l => l.Id == EtatsEndettement.Complet).ThenBy(l => l.Nom, StringComparer.Create(FluxModelesHtml.Fr, true)).ToList();
        if (recherche.Texte?.Trim() is { Length: > 0 } texte)
            lignes = [.. lignes.Where(l => CultureInfo.InvariantCulture.CompareInfo.IndexOf(l.Nom, texte, CompareOptions.IgnoreCase | CompareOptions.IgnoreNonSpace) >= 0)];
        return new LignesLues([.. lignes.Take(plafond)], lignes.Count);
    }

    private static LigneLue Ligne(EtatsEndettement.Statistiques s, string type, string nom)
    {
        static string N(int n) => n.ToString(CultureInfo.InvariantCulture);
        static string Evolution(int n, int avant) => EtatsEndettement.Evolution(n, avant).Replace("%", " %", StringComparison.Ordinal);
        var (n, avant, radiations) = (s.Inscriptions.De(type), s.UnAnAvant.De(type), s.Radiations.De(type));
        return new LigneLue(nom, n > 1 ? $"{n} inscriptions" : n == 1 ? "1 inscription" : "aucune inscription", Groupe, n == 0 ? "AFaire" : n < avant ? "EnCours" : "Validee", [])
        {
            Id = type,
            Valeurs = [nom, N(n), N(avant), Evolution(n, avant), N(s.Mentions.De(type)), N(radiations), Evolution(radiations, s.RadiationsUnAnAvant.De(type)),
                .. EtatsEndettement.Actes.Select(a => N(s.RadiationsParActe[a].De(type))), N(s.EtatsDelivres.De(type))],
        };
    }
}
