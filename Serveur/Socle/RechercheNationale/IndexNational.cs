using System.Text;
using System.Text.Json;
using RigV3.Contrats.Socle;
using RigV3.RechercheNationale;

namespace RigV3.Serveur.Socle.RechercheNationale;

// ============================================================
// L'INDEX NATIONAL vu du serveur (plan-d1422f81, lot 2, 10/12/2026). Mode d'emploi : docs/recherche-nationale.md.
//
// La requete et la lecture des resultats sont celles du chargement et du banc du lot 1 (AnalyseurIndex.cs, lie au
// projet) : le serveur cherche exactement comme eux. Le filtre des droits (VisibiliteGreffes, lot 4) est pose dans la requete.
// L'index dit aussi quels greffes il porte (GreffesAsync) : les lignes et les colonnes de « qui voit quoi ».
//
// UN INDEX MUET N'EST PAS ZERO RESULTAT : moteur arrete, index absent, reponse en erreur ou trop lente levent
// IndexNationalInjoignable avec la cause, que la route rend en 503.
// ============================================================

/// <summary>L'index national ne repond pas, ou mal (503) : la cause est dans le message.</summary>
public sealed class IndexNationalInjoignable(string message, Exception? interne = null) : Exception(message, interne);

public sealed class IndexNational
{
    /// <summary>Cle de configuration : l'adresse du moteur OpenSearch.</summary>
    public const string CleAdresse = "RechercheNationale:Adresse";

    /// <summary>Le moteur du poste, monte par recherche-nationale.ps1 (publie sur 127.0.0.1 seulement).</summary>
    public const string AdresseParDefaut = "http://127.0.0.1:9200/";

    /// <summary>Au-dela, l'index est tenu pour muet : l'agent attend devant son ecran (index chaud : 10 a 40 ms).</summary>
    public static readonly TimeSpan Delai = TimeSpan.FromSeconds(10);

    // Sans proxy : celui du poste ne sait pas joindre 127.0.0.1 (mesure du lot 1).
    private readonly HttpClient http;

    /// <summary>Lit la configuration ; une adresse illisible arrete le demarrage du serveur.</summary>
    public IndexNational(IConfiguration configuration)
    {
        Adresse = LireAdresse(configuration[CleAdresse]);
        http = new HttpClient(new SocketsHttpHandler { UseProxy = false }) { BaseAddress = Adresse, Timeout = Delai };
    }

    /// <summary>Le moteur interroge.</summary>
    public Uri Adresse { get; }

    /// <summary>L'adresse configuree, ou <see cref="AdresseParDefaut"/> ; leve si elle n'est pas une adresse http(s).</summary>
    public static Uri LireAdresse(string? valeur)
    {
        var texte = string.IsNullOrWhiteSpace(valeur) ? AdresseParDefaut : valeur.Trim();
        if (!Uri.TryCreate(texte, UriKind.Absolute, out var adresse) || adresse.Scheme is not ("http" or "https"))
            throw new InvalidOperationException($"{CleAdresse} vaut « {texte} » : une adresse http(s) du moteur OpenSearch est attendue.");
        return texte.EndsWith('/') ? adresse : new Uri(texte + "/");
    }

    /// <summary>La fenetre de fiches demandee au moteur : tant de fiches par ligne voulue. Mesure du 10/12/2026 (lot 5) : sur
    /// les 25 recherches de reference et sur « saint », « sarl », « credit agricole », 5 fiches par ligne suffisent toujours
    /// pour remplir 20 lignes ; une fenetre trop courte est elargie (<see cref="FenetreMax"/>).</summary>
    public const int FichesParLigne = 5;

    /// <summary>La plus grande fenetre demandee : le moteur n'en rend pas plus (index.max_result_window, 10 000 par defaut).
    /// Les lignes dont la premiere fiche est au-dela sont hors d'atteinte : la page qui l'atteint dit qu'il n'y a pas de suite,
    /// et le total (<see cref="CompterAsync"/>) ce qui reste.</summary>
    public const int FenetreMax = 10_000;

    /// <summary>Une page de lignes : celles demandees, et s'il en reste apres que la route peut rendre.</summary>
    public sealed record Page(IReadOnlyList<FicheNationale> Lignes, bool Suite);

    /// <summary>LES LIGNES DE LA RECHERCHE (lot 5) : <paramref name="lignes"/> lignes a partir de la ligne
    /// <paramref name="depuis"/> pour <paramref name="texte"/>, chacune une SOCIETE (les fiches d'un greffe qui portent le meme
    /// SIREN, <see cref="AnalyseurIndex.SirenRegroupable"/>) ou une fiche sans SIREN, a la place de sa fiche la mieux placee :
    /// le classement du moteur ne bouge pas.
    ///
    /// LA TECHNIQUE (« demande elargie puis regroupement ») : le moteur rend une fenetre de fiches, filtree par
    /// <paramref name="visibles"/> (le filtre des droits, dans la requete, puis encore ici fiche par fiche AVANT tout
    /// regroupement : une fiche cachee n'entre dans aucune ligne ni aucun compte) ; elles sont regroupees dans l'ordre du
    /// moteur ; une fenetre qui ne donne pas assez de lignes et ne contient pas tout est redemandee 4 fois plus grande. Les
    /// comptes d'une societe sont ceux de la fenetre quand elle contient toutes les fiches du texte ; sinon une seconde
    /// requete (<see cref="AnalyseurIndex.RequeteComptes"/>, meme texte et meme filtre) les compte dans tout l'index.
    /// Ecarte : le « collapse » d'OpenSearch, qui ne regroupe que sur UN champ (le SIREN seul melerait les greffes et
    /// mettrait toutes les fiches sans SIREN dans un seul groupe) et coute une recherche par groupe (236 ms sur « saint »).
    ///
    /// LES PAGES SUIVANTES relisent la fenetre DEPUIS LE DEBUT : une societe prend la place de sa premiere fiche, et seules
    /// les fiches qui la precedent disent si elle est deja sortie sur une page d'avant. Les lignes 0 a k d'une fenetre sont
    /// donc celles de toutes les fenetres plus grandes : deux pages ne se chevauchent pas et ne laissent pas de trou. Une ligne
    /// de plus est demandee pour savoir s'il y a une suite.
    ///
    /// Leve <see cref="IndexNationalInjoignable"/> si l'index ne repond pas ou mal.</summary>
    public async Task<Page> ChercherAsync(string texte, int depuis, int lignes,
        IReadOnlyCollection<AnalyseurIndex.Visibilite> visibles, CancellationToken ct)
    {
        var voulues = depuis + lignes + 1;
        var fenetre = Math.Min(voulues * FichesParLigne, FenetreMax);
        while (true)
        {
            var lus = await PoserAsync(AnalyseurIndex.Requete(texte, fenetre, visibles), AnalyseurIndex.Lire, ct);
            // Le moteur a tout rendu : la fenetre contient toutes les fiches du texte.
            var complete = lus.Count < fenetre;
            var groupes = Regrouper(lus.Where(r => VisibiliteNationale.Laisse(visibles, r.Greffe, r.Type)));
            if (groupes.Count < voulues && !complete && fenetre < FenetreMax)
            {
                fenetre = Math.Min(fenetre * 4, FenetreMax);
                continue;
            }
            var gardes = groupes.Skip(depuis).Take(lignes).ToList();
            var sirens = gardes.Select(g => AnalyseurIndex.SirenRegroupable(g[0].Siren)).OfType<string>().Distinct().ToList();
            var comptes = complete || sirens.Count == 0 ? null
                : await PoserAsync(AnalyseurIndex.RequeteComptes(texte, visibles, sirens), AnalyseurIndex.LireComptes, ct);
            return new Page([.. gardes.Select(g => Ligne(g, comptes?.Where(c => VisibiliteNationale.Laisse(visibles, c.Greffe, c.Type)).ToList()))],
                groupes.Count > depuis + lignes);
        }
    }

    /// <summary>Le nombre de lignes de la recherche, toutes pages comprises (<see cref="AnalyseurIndex.RequeteTotal"/>, meme texte
    /// et meme filtre des droits). Leve <see cref="IndexNationalInjoignable"/> si l'index ne repond pas ou mal.</summary>
    public Task<AnalyseurIndex.Total> CompterAsync(string texte, IReadOnlyCollection<AnalyseurIndex.Visibilite> visibles, CancellationToken ct)
        => PoserAsync(AnalyseurIndex.RequeteTotal(texte, visibles), AnalyseurIndex.LireTotal, ct);

    /// <summary>Les fiches regroupees par greffe et SIREN (une fiche sans SIREN valable reste seule), chaque groupe a la place
    /// de sa premiere fiche, dans l'ordre recu.</summary>
    private static List<List<AnalyseurIndex.Resultat>> Regrouper(IEnumerable<AnalyseurIndex.Resultat> resultats)
    {
        var groupes = new List<List<AnalyseurIndex.Resultat>>();
        var parCle = new Dictionary<string, List<AnalyseurIndex.Resultat>>(StringComparer.Ordinal);
        foreach (var r in resultats)
        {
            if (AnalyseurIndex.SirenRegroupable(r.Siren) is not { } siren) { groupes.Add([r]); continue; }
            var cle = $"{r.Greffe}|{siren}";
            if (parCle.TryGetValue(cle, out var groupe)) { groupe.Add(r); continue; }
            parCle[cle] = groupe = [r];
            groupes.Add(groupe);
        }
        return groupes;
    }

    /// <summary>La ligne d'un groupe : les champs de sa tete (l'entreprise, sinon la fiche la mieux placee), la correspondance
    /// de sa fiche la mieux placee, ses comptes (ceux de <paramref name="comptes"/>, sinon ceux du groupe) et son detail.</summary>
    private static FicheNationale Ligne(List<AnalyseurIndex.Resultat> groupe, IReadOnlyList<AnalyseurIndex.Compte>? comptes)
    {
        var tete = groupe.FirstOrDefault(r => r.Type == AnalyseurIndex.Entreprise) ?? groupe[0];
        var autres = groupe.Where(r => !ReferenceEquals(r, tete)).ToList();
        if (AnalyseurIndex.SirenRegroupable(tete.Siren) is null) return Fiche(tete);   // une fiche sans SIREN : seule

        var parType = AnalyseurIndex.Types.ToDictionary(t => t, t => autres.Count(r => r.Type == t));
        var lus = comptes?.Where(c => c.Greffe == tete.Greffe && c.Siren == tete.Siren).ToList();
        if (lus is { Count: > 0 })
            foreach (var t in AnalyseurIndex.Types)
                parType[t] = Math.Max(parType[t], lus.Where(c => c.Type == t).Sum(c => c.Nombre) - (t == tete.Type ? 1 : 0));
        var detail = autres.OrderBy(r => Rang(r.Type)).Take(RoutesRechercheNationale.DetailMax).Select(Fiche).ToList();
        return Fiche(tete) with
        {
            Ville = tete.Ville ?? groupe.Select(r => r.Ville).FirstOrDefault(v => v is not null),
            Correspondance = groupe[0].Correspondance,
            Regroupe = [.. AnalyseurIndex.Types.Where(t => parType[t] > 0).Select(t => new CompteNational(t, parType[t]))],
            Detail = detail,
        };

        static int Rang(string type)
        {
            for (var i = 0; i < AnalyseurIndex.Types.Count; i++) if (AnalyseurIndex.Types[i] == type) return i;
            return int.MaxValue;
        }
        static FicheNationale Fiche(AnalyseurIndex.Resultat r)
            => new(r.Id, r.Greffe, r.Type, r.Libelle, r.Siren, r.Numero, r.Ville, r.Correspondance);
    }

    /// <summary>Les greffes que l'index porte (son champ « greffe »), dans l'ordre de leur nom : les lignes et les colonnes de
    /// « qui voit quoi » (lot 4). Leve <see cref="IndexNationalInjoignable"/> si l'index ne repond pas ou mal.</summary>
    public Task<IReadOnlyList<string>> GreffesAsync(CancellationToken ct)
        => PoserAsync("""{"size":0,"aggs":{"greffes":{"terms":{"field":"greffe","size":10000}}}}""",
            reponse => (IReadOnlyList<string>)[.. reponse.GetProperty("aggregations").GetProperty("greffes").GetProperty("buckets")
                .EnumerateArray().Select(b => b.GetProperty("key").GetString()!).Order(StringComparer.Ordinal)], ct);

    /// <summary>Pose <paramref name="requete"/> a l'index et lit sa reponse par <paramref name="lire"/> ; un moteur muet, un index
    /// absent ou une reponse illisible levent <see cref="IndexNationalInjoignable"/> avec la cause.</summary>
    private async Task<T> PoserAsync<T>(string requete, Func<JsonElement, T> lire, CancellationToken ct)
    {
        var moteur = $"le moteur de recherche {Adresse}";
        try
        {
            using var reponse = await http.PostAsync($"{AnalyseurIndex.Index}/_search",
                new StringContent(requete, Encoding.UTF8, "application/json"), ct);
            var corps = await reponse.Content.ReadAsStringAsync(ct);
            if (reponse.StatusCode == System.Net.HttpStatusCode.NotFound)
                throw new IndexNationalInjoignable(
                    $"Recherche nationale indisponible : l'index {AnalyseurIndex.Index} n'existe pas sur {moteur} (le charger : recherche-nationale.ps1).");
            if (!reponse.IsSuccessStatusCode)
                throw new IndexNationalInjoignable(
                    $"Recherche nationale indisponible : {moteur} a repondu HTTP {(int)reponse.StatusCode} ({corps[..Math.Min(corps.Length, 300)]}).");
            using var doc = JsonDocument.Parse(corps);
            return lire(doc.RootElement);
        }
        catch (HttpRequestException e)
        {
            throw new IndexNationalInjoignable($"Recherche nationale indisponible : {moteur} est injoignable ({e.Message}).", e);
        }
        catch (TaskCanceledException e) when (!ct.IsCancellationRequested)
        {
            throw new IndexNationalInjoignable(
                $"Recherche nationale indisponible : {moteur} n'a pas repondu en {Delai.TotalSeconds:0} s.", e);
        }
        catch (Exception e) when (e is JsonException or KeyNotFoundException)
        {
            throw new IndexNationalInjoignable($"Recherche nationale indisponible : reponse illisible de {moteur} ({e.Message}).", e);
        }
    }
}
