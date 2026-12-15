using System.Globalization;
using System.Text.Json;
using RigV3.Contrats.EcransGeneres;

namespace RigV3.Serveur.Socle.EcransGeneres;

/// <summary>
/// UNE LISTE DE LIGNES SAISIE (TypeChamp.ListeEditable, socle du lot 21 du plan-0b5d53ce) lue par un ecrivain : le tableau JSON d'objets que
/// l'ecran envoie (une cle par titre de colonne, « id » pour une ligne deja enregistree : web/src/ecrans/formes/ListeEditable.tsx), et la
/// proposition qu'un ecrivain rend dans ce meme format (ResultatGeste.Propositions : une demande reprise remplit la grille).
///
/// Lot 56 du plan-0b5d53ce (12/12/2026) : les dirigeants, representants et beneficiaires effectifs d'une immatriculation et d'une
/// modification se saisissent en grille, plus en texte a syntaxe (« fonction ; nom ; ... »). EcrivainInscriptionsEndettement.cs et
/// EcrivainComptabiliteGenerale.cs portent encore chacun leur lecture privee de ces listes (meme forme) : a ramener ici a leur prochaine reprise.
/// </summary>
internal static class ListeSaisie
{
    /// <summary>Une ligne de la liste : son rang a l'ecran (1 = la premiere ligne non vide) et ses cellules, par titre de colonne (blancs retires).</summary>
    internal sealed record Ligne(int Rang, IReadOnlyDictionary<string, string> Cellules)
    {
        public string this[string colonne] => Cellules.TryGetValue(colonne, out var v) ? v.Trim() : "";

        /// <summary>Vrai si aucune des <paramref name="colonnes"/> n'est remplie.</summary>
        public bool Vide(params string[] colonnes) => colonnes.All(c => this[c].Length == 0);
    }

    /// <summary>Les lignes de <paramref name="texte"/>, la valeur du champ <paramref name="champ"/> de <paramref name="section"/> : une ligne toute
    /// vide (« Ajouter une ligne » sans saisie) ne compte pas. Une valeur qui n'est pas une liste de lignes met le champ en rouge.</summary>
    internal static List<Ligne> Lire(string texte, string section, string champ, List<ChampEnErreur> erreurs)
    {
        if (string.IsNullOrWhiteSpace(texte)) return [];
        List<Dictionary<string, JsonElement>>? lues;
        try { lues = JsonSerializer.Deserialize<List<Dictionary<string, JsonElement>>>(texte); }
        catch (JsonException)
        {
            erreurs.Add(IssueGeste.Champ(section, champ, $"« {champ} » est illisible : une liste de lignes est attendue (une ligne par personne, une colonne par donnée)."));
            return [];
        }
        var lignes = new List<Ligne>();
        foreach (var lue in lues ?? [])
        {
            var cellules = lue.Where(c => c.Key != "id")
                .ToDictionary(c => c.Key, c => c.Value.ValueKind == JsonValueKind.String ? c.Value.GetString() ?? "" : c.Value.ToString(), StringComparer.Ordinal);
            if (cellules.Values.Any(v => v.Trim().Length > 0)) lignes.Add(new Ligne(lignes.Count + 1, cellules));
        }
        return lignes;
    }

    /// <summary>La valeur d'une liste a proposer (une reprise) : le tableau JSON de <paramref name="lignes"/>, une cle par colonne remplie ; null sans ligne.</summary>
    internal static string? Ecrire(IEnumerable<IReadOnlyDictionary<string, string?>> lignes)
    {
        var objets = lignes.Select(l => l.Where(c => !string.IsNullOrWhiteSpace(c.Value)).ToDictionary(c => c.Key, c => c.Value!.Trim(), StringComparer.Ordinal))
                           .Where(l => l.Count > 0).ToList();
        return objets.Count == 0 ? null : JsonSerializer.Serialize(objets, Ecriture);
    }

    /// <summary>Le JSON d'une proposition, compact, ses accents et tirets tels quels (« Prénoms », « Siège — voie ») : la grille les relit sans
    /// différence, et la proposition reste lisible là où elle se compare au texte (jeux du banc).</summary>
    private static readonly JsonSerializerOptions Ecriture = new() { Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

    /// <summary>Une date d'une cellule : « aaaa-mm-jj » (le format des champs date de l'ecran) ou « jj/mm/aaaa » (celui que l'agent tape) ; null sinon.</summary>
    internal static DateTime? Date(string valeur)
        => CreationV2.Date(valeur.Trim())
           ?? (DateTime.TryParseExact(valeur.Trim(), "dd/MM/yyyy", CultureInfo.InvariantCulture, DateTimeStyles.None, out var d) ? d : null);
}
