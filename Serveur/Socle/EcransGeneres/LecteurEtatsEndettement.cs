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

    /// <summary>Sans recherche : les débiteurs des dernières inscriptions, un clic suffit pour l'état de celui qu'on vient d'inscrire.</summary>
    private const int Derniers = 60;

    public Task<LignesLues> LireAsync(SqlConnection baseGreffe, DateTime aujourdhui, int plafond, CancellationToken ct)
        => ChercherAsync(baseGreffe, new RechercheEcran(null, new Dictionary<string, string>()), aujourdhui, plafond, ct);

    public async Task<LignesLues> ChercherAsync(SqlConnection baseGreffe, RechercheEcran recherche, DateTime aujourdhui, int plafond, CancellationToken ct)
    {
        var texte = recherche.Texte?.Trim() ?? "";
        IReadOnlyList<EntrepriseLue> lues;
        int total;
        if (texte.Length == 0)
        {
            lues = await LectureEntreprisesRequi.LireParIdsAsync(baseGreffe, await DerniersAsync(baseGreffe, aujourdhui, ct), ct);
            total = lues.Count;
        }
        else
        {
            // Un numéro (SIREN, gestion, non-inscrit) commence par un chiffre et n'a pas d'autre mot ; tout le reste est un nom.
            var numero = CriteresConsultation.Numero(texte);
            var estNumero = numero.Length >= 6 && char.IsDigit(numero[0]) && numero.Count(char.IsDigit) >= numero.Length - 2;
            var trouvees = await LectureEntreprisesRequi.LireAsync(baseGreffe, new RechercheEntreprises(estNumero ? "" : texte, estNumero ? numero : "", "", "", "", "", InclureRadies: true, plafond, NonInscrits: true, Moteur: true), ct);
            (lues, total) = (trouvees.Lignes, trouvees.Total);
        }
        var gardees = lues.Where(e => e.Designation.Length > 0).ToList();
        return new LignesLues([.. gardees.Take(plafond).Select(Ligne)], total);
    }

    private static LigneLue Ligne(EntrepriseLue e)
    {
        return new LigneLue(e.Designation, FormeLigne.Joindre(e.Siren.Length > 0 ? $"SIREN {FormeLigne.Siren(e.Siren)}" : "", e.NonInscrit ? $"non inscrit {e.Gestion}" : e.Gestion, e.Ville, e.Radie ? "radiée" : "",
            e.NbInscriptions switch { 0 => "", 1 => "1 inscription", var n => $"{n} inscriptions" }),
            e.NbInscriptions > 0 ? AvecInscriptions : Neant, e.Radie ? "Validee" : e.NbInscriptions > 0 ? "EnCours" : "AFaire", e.NbInscriptions > 0 ? [0] : [])
        { Id = Id(e.NonInscrit, e.Id) };
    }

    private static string Id(bool nonInscrit, int id) => (nonInscrit ? "N" : "D") + id.ToString(CultureInfo.InvariantCulture);

    /// <summary>« D123 » (dossier) ou « N45 » (non-inscrit), relu ; null s'il ne se lit pas.</summary>
    internal static (bool NonInscrit, int Id)? Lire(string id)
        => id.Length > 1 && id[0] is 'D' or 'N' && int.TryParse(id.AsSpan(1), NumberStyles.None, CultureInfo.InvariantCulture, out var n) ? (id[0] == 'N', n) : null;

    private static async Task<List<(bool, int)>> DerniersAsync(SqlConnection cn, DateTime aujourdhui, CancellationToken ct)
    {
        var avecNonInscrits = await LectureEntreprisesRequi.AvecNonInscritsAsync(cn, ct);
        var lues = await FluxEditionsRcs.LignesAsync(cn, $"""
            SELECT TOP ({Derniers}) f.NonInscrit, f.Id, MAX(p.Le) AS Le, MAX(p.Id) AS Dernier
            FROM (SELECT TOP (300) b.Id, b.IdIdentite, s.DateInscription AS Le FROM rcs.Surete AS s JOIN rcs.PartieSurete AS b ON b.IdSurete = s.Id AND b.Qualite = N'Debiteur' AND b.IdIdentite IS NOT NULL
                  WHERE s.DateInscription <= @jour ORDER BY s.DateInscription DESC, b.Id DESC) AS p
            CROSS APPLY (SELECT TOP (1) x.NonInscrit, x.Id FROM (SELECT 0 AS NonInscrit, d.Id FROM rcs.Dossier AS d WHERE d.Genre = 'Rcs' AND {PersonnesRcs.MemePersonne("d.IdIdentite", "p.IdIdentite")}
                {(avecNonInscrits ? $"UNION ALL SELECT 1, n.Id FROM rcs.NonInscrit AS n WHERE {PersonnesRcs.MemePersonne("n.IdIdentite", "p.IdIdentite")}" : "")}) AS x ORDER BY x.NonInscrit, x.Id DESC) AS f
            GROUP BY f.NonInscrit, f.Id ORDER BY MAX(p.Le) DESC, MAX(p.Id) DESC
            """, ct, ("@jour", aujourdhui.Date));
        return [.. lues.Select(l => ((int)l["NonInscrit"]! == 1, (int)l["Id"]!))];
    }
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

    private static LigneLue Ligne(EtatsEndettement.Etat e)
        => new(e.Debiteur, FormeLigne.Joindre(e.Demande.Length > 0 ? $"demande {e.Demande}" : "", e.Client), Groupe, e.Facture.Length > 0 ? "Validee" : e.Article.Length > 0 ? "EnCours" : "AFaire", [])
        {
            Id = e.Cle,
            Valeurs = [e.Le.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture), e.Demande, e.Facture, e.Client, e.Debiteur, e.Descriptif.Replace("|", ", ")],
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
        var (n, avant, radiations) = (s.Inscriptions.De(type), s.UnAnAvant.De(type), s.Radiations.De(type));
        return new LigneLue(nom, n > 1 ? $"{n} inscriptions" : n == 1 ? "1 inscription" : "aucune inscription", Groupe, n == 0 ? "AFaire" : n < avant ? "EnCours" : "Validee", [])
        {
            Id = type,
            Valeurs = [nom, N(n), N(avant), EtatsEndettement.Evolution(n, avant), N(s.Mentions.De(type)), N(radiations), EtatsEndettement.Evolution(radiations, s.RadiationsUnAnAvant.De(type)),
                .. EtatsEndettement.Actes.Select(a => N(s.RadiationsParActe[a].De(type))), N(s.EtatsDelivres.De(type))],
        };
    }
}
