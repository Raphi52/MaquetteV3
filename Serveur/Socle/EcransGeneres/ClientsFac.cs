using System.Globalization;
using Microsoft.Data.SqlClient;

namespace RigV3.Serveur.Socle.EcransGeneres;

/// <summary>
/// LES CLIENTS ET LES PAYEURS (lot 23 du plan-ed72ac5b, 31/12/2026 ; FAC-005, docs/reconstruction/modele-v3/facturation.md) : le seul endroit qui CREE, renomme, change d'adresse ou
/// supprime un client ou un payeur. Les valeurs portent les noms des colonnes des vues qu'on lit (fac.ClientNomme, fac.AdresseDeClient, fac.PayeurNomme).
///
/// Le nom d'un client est une identite (<see cref="PersonnesRcs"/>) et son adresse une ligne de rcs.Adresse : ni l'un ni l'autre ne se modifie en place, un changement en ajoute une.
/// Une colonne qui n'est qu'au compte (le statut, le seuil, le courriel) s'ecrit directement dans fac.Client.
/// </summary>
internal static class ClientsFac
{
    private const string Clients = "fac.ClientNomme", Payeurs = "fac.PayeurNomme";

    /// <summary>Le nom d'une colonne de la vue dans sa table, quand il differe. Une colonne du nom prend celui de rcs.Identite.</summary>
    private static readonly Dictionary<string, string> DansLaTable = new(StringComparer.Ordinal)
    {
        ["Nom"] = "Denomination", ["Libelle"] = "Denomination", ["Type"] = "TypeClient", ["Groupe"] = "GroupeClient", ["AssujettiTva"] = "EstAssujettiTva", ["ReleveFacture"] = "AvecReleveFacture",
        ["Email"] = "Courriel", ["DateDerniereModification"] = "ModifieLe", ["IdCompteRattachement"] = "IdCompte",
    };

    /// <summary>Les colonnes du nom, telles que les vues les rendent.</summary>
    private static readonly string[] NomClient = ["Civilite", "Nom", "Prenom", "Siren", "DateNaissance"], NomPayeur = ["Libelle"];

    /// <summary>Le texte d'une adresse de client ou de payeur, en lignes, comme les vues le rendent.</summary>
    private static readonly string[] Texte = ["LigneAdresse", "SuiteAdresse", "CodePostal", "Localite", "Pays"];

    // ---------------------------------------------------------------- les clients

    /// <summary>Un client neuf et son nom. Rend son identifiant.</summary>
    public static Task<int> CreerAsync(GesteEnCours geste, IReadOnlyDictionary<string, object?> valeurs, CancellationToken ct)
        => PersonnesRcs.AjouterRoleAsync(geste, Clients, Traduire(valeurs), ct);

    /// <summary>Change les colonnes donnees d'un client. Un nom identique a celui qu'il porte n'ajoute pas d'identite.</summary>
    public static Task ChangerAsync(GesteEnCours geste, int id, IReadOnlyDictionary<string, object?> valeurs, CancellationToken ct) => ChangerAsync(geste, Clients, NomClient, id, valeurs, ct);

    /// <summary>Supprime un client, ses adresses, ses contacts et ses soldes. Ce qui le nommait encore ne nomme plus personne : RIG v2 y laissait un numero sans client, que l'import vide de meme.</summary>
    public static async Task SupprimerAsync(GesteEnCours geste, int id, CancellationToken ct)
    {
        foreach (var (table, colonne) in Citent)
            await geste.EcrireAsync($"UPDATE {table} SET {colonne} = NULL WHERE {colonne} = @c", ct, new SqlParameter("@c", id));
        foreach (var table in new[] { "fac.ClientAdresse", "fac.ClientContact", "fac.SoldeClient" })
            await geste.EcrireAsync($"DELETE FROM {table} WHERE IdClient = @c", ct, new SqlParameter("@c", id));
        await geste.EcrireAsync("DELETE FROM fac.Client WHERE Id = @c", ct, new SqlParameter("@c", id));
    }

    /// <summary>Tout ce qui nomme un client par une cle etrangere, hors ses propres lignes (FAC-005).</summary>
    private static readonly (string Table, string Colonne)[] Citent =
    [
        ("rcs.Affaire", "IdClient"), ("rcs.Demande", "IdClient"), ("rcs.Demande", "IdClientExpedition"), ("rcs.Repertoire", "IdClient"), ("pcol.Mandataire", "IdClient"), ("pcol.Partie", "IdClient"),
        ("pcol.Prevention", "IdClient"), ("pcol.ProcedureCollective", "IdClient"), ("fac.Payeur", "IdClient"),
    ];

    // ---------------------------------------------------------------- leurs adresses

    /// <summary>Une adresse de plus pour un client : <paramref name="valeurs"/> aux noms de fac.AdresseDeClient. « IdAdresse » : l'adresse partagee, gardee si elle dit la meme chose.</summary>
    public static async Task<int> AdresserAsync(GesteEnCours geste, int idClient, IReadOnlyDictionary<string, object?> valeurs, CancellationToken ct)
        => await geste.InsererAsync("fac.ClientAdresse", "Id", new Dictionary<string, object?>
        {
            ["IdClient"] = idClient, ["IdAdresse"] = await AdresseAsync(geste, valeurs, ct), ["TypeAdresse"] = valeurs.GetValueOrDefault("TypeAdresse"),
            ["EstParDefaut"] = valeurs.GetValueOrDefault("ParDefaut") is true,
        }, ct);

    /// <summary>L'adresse <paramref name="ligne"/> (fac.ClientAdresse.Id) d'un client change : les colonnes absentes de <paramref name="valeurs"/> restent.</summary>
    public static async Task ChangerAdresseAsync(GesteEnCours geste, int ligne, IReadOnlyDictionary<string, object?> valeurs, CancellationToken ct)
    {
        if (await AdresseChangeeAsync(geste, "fac.AdresseDeClient", ligne, valeurs, ct) is { } adresse)
            await geste.EcrireAsync("UPDATE fac.ClientAdresse SET IdAdresse = @a WHERE Id = @id", ct, new SqlParameter("@a", adresse), new SqlParameter("@id", ligne));
    }

    // ---------------------------------------------------------------- les payeurs

    /// <summary>Un payeur neuf, son nom et son adresse. Rend son identifiant.</summary>
    public static async Task<int> CreerPayeurAsync(GesteEnCours geste, IReadOnlyDictionary<string, object?> valeurs, CancellationToken ct)
        => await PersonnesRcs.AjouterRoleAsync(geste, Payeurs, new Dictionary<string, object?>(Traduire(SansTexte(valeurs)))
        {
            ["IdAdresse"] = Ecrite(valeurs) ? await AdresseAsync(geste, valeurs, ct) : null, ["CreeLe"] = geste.Maintenant,
        }, ct);

    /// <summary>Change les colonnes donnees d'un payeur ; son adresse est ecrite a cote, une ligne de plus si elle change.</summary>
    public static async Task ChangerPayeurAsync(GesteEnCours geste, int id, IReadOnlyDictionary<string, object?> valeurs, CancellationToken ct)
    {
        var changees = new Dictionary<string, object?>(SansTexte(valeurs));
        if (await AdresseChangeeAsync(geste, Payeurs, id, valeurs, ct) is { } adresse) changees["IdAdresse"] = adresse;
        await ChangerAsync(geste, Payeurs, NomPayeur, id, changees, ct);
    }

    // ---------------------------------------------------------------- en commun

    private static async Task ChangerAsync(GesteEnCours geste, string vue, string[] nom, int id, IReadOnlyDictionary<string, object?> valeurs, CancellationToken ct)
    {
        var changees = new Dictionary<string, object?>(valeurs);
        if (nom.Any(valeurs.ContainsKey))
            await using (var r = await geste.LireAsync($"SELECT {string.Join(", ", nom)} FROM {vue} WHERE Id = @id", ct, new SqlParameter("@id", id)))
            {
                if (!await r.ReadAsync(ct)) throw new InvalidOperationException($"{vue} {id.ToString(CultureInfo.InvariantCulture)} introuvable.");
                if (nom.Where(valeurs.ContainsKey).All(c => Equals(Vide(r.IsDBNull(r.GetOrdinal(c)) ? null : r[c]), Vide(valeurs[c]))))
                    foreach (var c in nom) changees.Remove(c);
            }
        await PersonnesRcs.ChangerRoleAsync(geste, vue, id, Traduire(changees), ct);
    }

    /// <summary>L'adresse neuve d'une ligne dont le texte change ; null : elle ne change pas.</summary>
    private static async Task<int?> AdresseChangeeAsync(GesteEnCours geste, string vue, int ligne, IReadOnlyDictionary<string, object?> valeurs, CancellationToken ct)
    {
        string[] lues = vue == Payeurs ? [.. Texte.Where(c => c != "Pays")] : Texte;
        var avant = new Dictionary<string, object?>();
        await using (var r = await geste.LireAsync($"SELECT {string.Join(", ", lues)} FROM {vue} WHERE Id = @id", ct, new SqlParameter("@id", ligne)))
        {
            if (!await r.ReadAsync(ct)) throw new InvalidOperationException($"{vue} {ligne.ToString(CultureInfo.InvariantCulture)} introuvable.");
            for (var i = 0; i < lues.Length; i++) avant[lues[i]] = r.IsDBNull(i) ? null : r.GetValue(i);
        }
        var apres = new Dictionary<string, object?>(avant);
        foreach (var c in Texte.Where(valeurs.ContainsKey)) apres[c] = valeurs[c];
        if (valeurs.GetValueOrDefault("IdAdresse") is int partagee) apres["IdAdresse"] = partagee;
        else if (lues.All(c => Equals(Vide(avant[c]), Vide(apres[c])))) return null;
        return await AdresseAsync(geste, apres, ct);
    }

    /// <summary>La ligne de rcs.Adresse qui dit ce texte : l'adresse partagee donnee (« IdAdresse ») si elle dit la meme chose, sinon une ligne neuve.</summary>
    private static async Task<int> AdresseAsync(GesteEnCours geste, IReadOnlyDictionary<string, object?> valeurs, CancellationToken ct)
    {
        if (valeurs.GetValueOrDefault("IdAdresse") is int partagee)
        {
            var dite = await CreationPcV2.AdresseClientAsync(geste, partagee, ct);
            if (Texte.Where(valeurs.ContainsKey).All(c => Equals(Vide(dite[c]), Vide(valeurs[c])))) return partagee;
        }
        return await geste.InsererAsync("rcs.Adresse", "Id", new Dictionary<string, object?>
        {
            ["NomVoie"] = Vide(valeurs.GetValueOrDefault("LigneAdresse")) is string ligne && ligne != "." ? ligne : null, ["SuiteAdresse"] = Vide(valeurs.GetValueOrDefault("SuiteAdresse")),
            ["CodePostal"] = Vide(valeurs.GetValueOrDefault("CodePostal")), ["Localite"] = Vide(valeurs.GetValueOrDefault("Localite")), ["Pays"] = Vide(valeurs.GetValueOrDefault("Pays")),
        }, ct);
    }

    private static bool Ecrite(IReadOnlyDictionary<string, object?> valeurs) => Texte.Any(c => c != "Pays" && Vide(valeurs.GetValueOrDefault(c)) is not null);

    private static Dictionary<string, object?> SansTexte(IReadOnlyDictionary<string, object?> valeurs)
        => valeurs.Where(v => !Texte.Contains(v.Key, StringComparer.Ordinal) && v.Key != "IdAdresse").ToDictionary(v => v.Key, v => v.Value);

    /// <summary>Aux noms des tables. Un groupe, un mode de paiement ou une civilite vide n'en est pas un (cles etrangeres) ; un oui ou non que RIG v2 laissait vide est un non.</summary>
    private static Dictionary<string, object?> Traduire(IReadOnlyDictionary<string, object?> valeurs)
        => valeurs.ToDictionary(v => DansLaTable.GetValueOrDefault(v.Key, v.Key), v => v.Key switch
        {
            "Groupe" or "ModePaiement" or "Civilite" or "Siren" or "Prenom" => Vide(v.Value),
            "AssujettiTva" or "ReleveFacture" or "EstComptePc" or "EstCompteWeb" => v.Value ?? false,
            _ => v.Value,
        });

    private static object? Vide(object? valeur) => valeur is null or DBNull ? null : valeur is string s ? s.Trim() is { Length: > 0 } t ? t : null : valeur;
}
