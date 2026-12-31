using System.Globalization;
using System.Text.RegularExpressions;
using Microsoft.Data.SqlClient;
using RigV3.Contrats.EcransGeneres;

namespace RigV3.Serveur.Socle.EcransGeneres;

/// <summary>
/// « Relances des surveillances » (PROC_RSURV) et « Injonctions des surveillances » (PROC_ISURV) : les dossiers que la recherche de RIG v2 propose, surveillance par
/// surveillance, a cocher. Lot 10 du plan-9ec7f16d, 23/12/2026. Les gestes : EcrivainRelancesSurveillances.cs, EcrivainInjonctionsSurveillances.cs.
///
/// SOURCE (RIG v2) : SURVEILLANCES\PROC_RSURV et PROC_ISURV (onglets « Criteres », puis « Dossiers a relancer » ou « a enjoindre ») ; la recherche : RechercheSurveillancesV2 ;
/// l'etat de chaque ligne : ListeSurveillancesV2 (TreeViewDossiersRCS.LoadDossierRCS).
///
/// LES SURVEILLANCES : celles de la console (visibles, d'un groupe actif), sauf « sans relance » a la relance, et seulement les gestions a injonction a l'injonction. RIG v2 ouvre
/// l'ecran sur les surveillances cochees dans la console ; ici, le critere « Surveillance » en choisit une (« SDCA »), et sans lui elles sont toutes lues, dans l'ordre de la
/// console, jusqu'au plafond de la liste.
/// ETATS : « À relancer » (coche d'office dans RIG v2), « À vérifier » (decoche d'office, cochable : une marche faite, le dossier est trouve), « Bloqué » (en rouge, non cochable).
/// ID : « <surveillance>:<id du dossier> » : un meme dossier peut etre a relancer pour deux surveillances.
/// RECHERCHE : « Surveillance », « Numéro de gestion ou SIREN » (les criteres de l'ecran, OPE_DOSSIER), et le texte (nom, numero, SIREN). « Comptes clos depuis » : la date
/// de cloture que SRCAP exige (OPE_SRCAP), a la recherche comme a la relance ; sans elle, SRCAP ne propose aucun dossier. Pour SDCA, elle borne les exercices (« clos du »).
/// </summary>
internal abstract partial class LecteurSurveillancesDossiers(string procedure, string processus) : IRechercheEcran
{
    internal const string CritereSurveillance = "Surveillance", CritereDossier = "Numéro de gestion ou SIREN", CritereCloture = "Comptes clos depuis";

    public string Procedure => procedure;

    public IReadOnlyCollection<string> Criteres { get; } = processus == RechercheSurveillancesV2.Relance ? [CritereSurveillance, CritereDossier, CritereCloture] : [CritereSurveillance, CritereDossier];

    /// <summary>Les surveillances de la console que l'ecran de <paramref name="processus"/> traite.</summary>
    internal static bool Traite(ListeSurveillancesV2.Surveillance s, string processus)
        => processus == RechercheSurveillancesV2.Injonction ? s.Gestion == EcrivainConsoleSurveillances.GestionInjonction : !s.SansRelance;

    public Task<LignesLues> LireAsync(SqlConnection baseGreffe, DateTime aujourdhui, int plafond, CancellationToken ct)
        => ChercherAsync(baseGreffe, new RechercheEcran(null, new Dictionary<string, string>()), aujourdhui, plafond, ct);

    public async Task<LignesLues> ChercherAsync(SqlConnection baseGreffe, RechercheEcran recherche, DateTime aujourdhui, int plafond, CancellationToken ct)
    {
        var surveillances = (await ListeSurveillancesV2.SurveillancesAsync(RechercheSurveillancesV2.Dans(baseGreffe), ct)).Where(s => Traite(s, processus)).ToList();
        if (recherche.Critere(CritereSurveillance) is { } voulue)
            surveillances = surveillances.Where(s => s.Nature.Equals(voulue, StringComparison.OrdinalIgnoreCase) || s.Libelle.Contains(voulue, StringComparison.OrdinalIgnoreCase)).ToList();
        static string Serre(string? s) => (s ?? "").Replace(" ", "", StringComparison.Ordinal);
        // Plusieurs numeros colles d'un tableur : l'import de fichier de RIG v2 (FichierImportSurveillance.cs, #1277). Un seul se cherche par son debut, comme avant.
        var liste = Numeros(recherche.Critere(CritereDossier));
        var numero = liste.Count > 0 ? "" : Serre(recherche.Critere(CritereDossier));
        var texte = recherche.Texte?.Trim() ?? "";
        bool Repond(ListeSurveillancesV2.Ligne l) =>
            (liste.Count == 0 || liste.Contains(Serre(l.Siren)) || liste.Contains(l.Trouve.NumeroGestion.Trim())) && (numero.Length == 0 || l.Trouve.NumeroGestion.Contains(numero, StringComparison.OrdinalIgnoreCase) || Serre(l.Siren).Contains(numero, StringComparison.Ordinal))
            && (texte.Length == 0 || l.Nom.Contains(texte, StringComparison.CurrentCultureIgnoreCase) || l.Trouve.NumeroGestion.Contains(Serre(texte), StringComparison.OrdinalIgnoreCase)
                || Serre(l.Siren).Contains(Serre(texte), StringComparison.Ordinal) || l.Surveillance.Nature.Equals(texte, StringComparison.OrdinalIgnoreCase));
        var depuis = AudiencesV2.Date(recherche.Critere(CritereCloture) ?? "");
        var filtree = liste.Count > 0 || numero.Length > 0 || texte.Length > 0;

        var lignes = new List<LigneLue>();
        var total = 0;
        foreach (var s in surveillances)
        {
            // Un filtre s'applique aux dossiers trouves : la recherche les rend alors tous (le plafond du groupe), et la liste se coupe ensuite.
            var reste = plafond - lignes.Count;
            if (reste <= 0) break;
            var trouvees = await ListeSurveillancesV2.LireAsync(baseGreffe, null, aujourdhui, s, processus, filtree ? s.NbMax : Math.Min(reste, s.NbMax), ct, depuis);
            var retenues = trouvees.Lignes.Where(Repond).ToList();
            total += filtree ? retenues.Count : trouvees.Total;
            lignes.AddRange(retenues.Take(reste).Select(l => Ligne(l, trouvees.Relance)));
        }
        return new LignesLues(lignes, Math.Max(total, lignes.Count));
    }

    /// <summary>
    /// Les numeros d'une liste collee d'un tableur (un par ligne ou separes : le champ change les retours a la ligne en espaces) ; vide s'il y en a moins de deux. Un SIRET vaut son SIREN, saisi avec
    /// ou sans espaces, points et tirets, et un zero de tete perdu par le tableur revient (8 ou 13 chiffres) : FichierImportSurveillance._GetSiren.
    /// </summary>
    internal static HashSet<string> Numeros(string? texte)
    {
        var lus = NumeroColle().Matches(texte ?? "").Select(m => string.Concat(m.Value.Where(char.IsAsciiLetterOrDigit)))
            .Select(v => !v.All(char.IsAsciiDigit) ? v : v.Length switch { 8 => "0" + v, 13 => "0" + v[..8], _ => v[..9] }).ToHashSet(StringComparer.OrdinalIgnoreCase);
        return lus.Count < 2 ? [] : lus;
    }

    /// <summary>Un numero de gestion (2021 B 00001), un SIRET, un SIREN, ou l'un des deux sans son zero de tete.</summary>
    [GeneratedRegex(@"\b(?:\d{4} ?[A-Za-z] ?\d{1,5}|\d{3}[ .-]?\d{3}[ .-]?\d{3}(?:[ .-]?\d{5})?|\d{8}|\d{13})\b")]
    private static partial Regex NumeroColle();

    private LigneLue Ligne(ListeSurveillancesV2.Ligne l, int relance)
    {
        var etat = l.Blocage.Length > 0 ? "Rejetee" : l.Avertissement.Length > 0 ? "EnCours" : "AFaire";
        var quoi = processus == RechercheSurveillancesV2.Injonction ? "injonction" : $"relance {relance.ToString(CultureInfo.InvariantCulture)}";
        return new LigneLue(FormeLigne.Joindre(l.Nom, FormeLigne.NumeroGestion(l.Trouve.NumeroGestion)),
            FormeLigne.Joindre($"{l.Surveillance.Nature} {quoi}", l.Surveillance.Libelle, l.Siren is null ? null : $"SIREN {FormeLigne.Siren(l.Siren)}",
                l.Trouve.Exercices.Count > 0 ? $"{l.Trouve.Exercices.Count} exercice{(l.Trouve.Exercices.Count > 1 ? "s" : "")}" : null, l.Avertissement.Length > 0 ? l.Avertissement : null),
            l.Surveillance.Groupe, etat, etat == "EnCours" ? [0] : [])
        { Id = l.Id, Erreur = l.Blocage.Length > 0 ? l.Blocage : null };
    }

    /// <summary>
    /// Les lignes cochees d'un geste, relues dans sa transaction par la MEME recherche : groupe par groupe, surveillance par surveillance. Une ligne qui n'est plus dans la
    /// recherche, ou bloquee, passe en rouge avec son motif et rien n'est ecrit.
    /// </summary>
    internal static async Task<(List<(ListeSurveillancesV2.Liste Liste, List<ListeSurveillancesV2.Ligne> Cochees)>? Lots, IssueGeste? Refus)> CocheesAsync(GesteEnCours geste, string processus, CancellationToken ct)
    {
        var ids = geste.Demande.Ids.Distinct(StringComparer.Ordinal).ToList();
        if (ids.Count == 0) return (null, IssueGeste.Refuser("Vous devez sélectionner au moins un dossier à traiter."));
        if (ids.Count > EcrivainRelancesComptesAnnuels.RelancesMax) return (null, IssueGeste.Refuser(EcrivainRelancesComptesAnnuels.MessageVolume));
        var surveillances = (await ListeSurveillancesV2.SurveillancesAsync(geste.LireAsync, ct)).Where(s => Traite(s, processus)).ToDictionary(s => s.Nature, StringComparer.Ordinal);
        var fautives = new List<ChampEnErreur>();
        var lots = new List<(ListeSurveillancesV2.Liste, List<ListeSurveillancesV2.Ligne>)>();
        foreach (var parNature in ids.GroupBy(id => id.Contains(':') ? id[..id.LastIndexOf(':')] : id, StringComparer.Ordinal))
        {
            if (!surveillances.TryGetValue(parNature.Key, out var s))
            {
                fautives.AddRange(parNature.Select(id => IssueGeste.Ligne(id, EcrivainConsoleSurveillances.Inconnue(parNature.Key))));
                continue;
            }
            // Toute la recherche, sans le plafond de la liste : un dossier coche au-dela des premiers y est encore.
            var demandes = parNature.Select(id => int.TryParse(id[(id.LastIndexOf(':') + 1)..], NumberStyles.None, CultureInfo.InvariantCulture, out var n) ? n : 0).ToHashSet();
            var liste = await ListeSurveillancesV2.LireAsync(geste.Base, geste.Transaction, geste.Maintenant, s, processus, 999_999, ct,
                AudiencesV2.Date(geste.Demande.Valeurs.GetValueOrDefault(CritereCloture) ?? ""), demandes);
            if (liste.Refus is not null && liste.Lignes.Count == 0) { fautives.AddRange(parNature.Select(id => IssueGeste.Ligne(id, liste.Refus))); continue; }
            var parId = liste.Lignes.ToDictionary(l => l.Id, StringComparer.Ordinal);
            var cochees = new List<ListeSurveillancesV2.Ligne>();
            foreach (var id in parNature)
                if (!parId.TryGetValue(id, out var l)) fautives.Add(IssueGeste.Ligne(id, $"Ce dossier n'est plus à {(processus == RechercheSurveillancesV2.Injonction ? "enjoindre" : "relancer")} pour la surveillance {s.Nature} : la recherche de RIG v2 ne le propose plus."));
                else if (l.Blocage.Length > 0) fautives.Add(IssueGeste.Ligne(id, $"{l.Nom} : {l.Blocage}"));
                else cochees.Add(l);
            // Dans l'ordre de la liste (le numero de gestion), pas celui des coches : les numeros de demande se suivent comme dans RIG v2.
            var rang = liste.Lignes.Select((l, i) => (l.Id, i)).ToDictionary(x => x.Id, x => x.i, StringComparer.Ordinal);
            lots.Add((liste, [.. cochees.OrderBy(l => rang[l.Id])]));
        }
        return fautives.Count > 0 ? (null, IssueGeste.Refuser([.. fautives])) : (lots, null);
    }
}

/// <summary>« Relances des surveillances » (<see cref="LecteurSurveillancesDossiers"/>).</summary>
internal sealed class LecteurRelancesSurveillances() : LecteurSurveillancesDossiers("PROC_RSURV", RechercheSurveillancesV2.Relance);

/// <summary>« Injonctions des surveillances » (<see cref="LecteurSurveillancesDossiers"/>).</summary>
internal sealed class LecteurInjonctionsSurveillances() : LecteurSurveillancesDossiers("PROC_ISURV", RechercheSurveillancesV2.Injonction);
