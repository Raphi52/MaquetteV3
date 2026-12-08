using System.Text.Json;
using System.Text.Json.Nodes;

namespace RigV3.Serveur.Socle.EcransGeneres;

// LA SOUS-LISTE SAISIE d'une fiche (TypeChamp.SousListe, Pont/EcransGeneres/Descripteur.cs ; lot 21 du plan-0b5d53ce, 07/12/2026) : les contacts
// d'un client (frmClient.frm, lvwContacts). Sa valeur est le JSON de ses lignes, lu et écrit ici pour la fiche (LecteurEcran) et pour le geste
// (EcrivainEcran) : une ligne porte son « Id » dans la base (absent pour une ligne neuve) et une propriété par colonne, au libellé du descripteur.
// Une cellule vide vaut « » : le JSON ne porte jamais de null.

/// <summary>Une ligne d'une sous-liste : son identifiant dans la base (null : ligne neuve) et ses cellules, par libellé de colonne.</summary>
public sealed record LigneSousListe(int? Id, IReadOnlyDictionary<string, string> Cellules)
{
    /// <summary>La cellule de la colonne <paramref name="colonne"/>, sans blancs ; « » si elle est vide ou absente.</summary>
    public string Cellule(string colonne) => Cellules.TryGetValue(colonne, out var valeur) ? valeur.Trim() : "";
}

/// <summary>Le JSON d'une sous-liste saisie : la valeur d'un champ de type SousListe (TypeChamp, Pont/EcransGeneres/Descripteur.cs).</summary>
public static class SousListeEcran
{
    /// <summary>La valeur de fiche d'une sous-liste : ses lignes, dans leur ordre, au JSON que l'écran édite.</summary>
    public static string Ecrire(IEnumerable<LigneSousListe> lignes, IReadOnlyList<string> colonnes)
    {
        var tableau = new JsonArray();
        foreach (var ligne in lignes)
        {
            var objet = new JsonObject();
            if (ligne.Id is { } id) objet["Id"] = id;
            foreach (var colonne in colonnes) objet[colonne] = ligne.Cellule(colonne);
            tableau.Add(objet);
        }
        return tableau.ToJsonString();
    }

    /// <summary>Les lignes d'une valeur saisie ; null si elle ne se lit pas (un tableau d'objets, un « Id » entier, des cellules en texte).
    /// Une colonne absente d'une ligne vaut « ». Le geste qui reçoit null se refuse : rien ne se devine.</summary>
    public static IReadOnlyList<LigneSousListe>? Lire(string valeur, IReadOnlyList<string> colonnes)
    {
        try
        {
            using var document = JsonDocument.Parse(valeur);
            if (document.RootElement.ValueKind != JsonValueKind.Array) return null;
            var lignes = new List<LigneSousListe>();
            foreach (var element in document.RootElement.EnumerateArray())
            {
                if (element.ValueKind != JsonValueKind.Object) return null;
                int? id = null;
                if (element.TryGetProperty("Id", out var idElement))
                {
                    if (idElement.ValueKind != JsonValueKind.Number || !idElement.TryGetInt32(out var idLu)) return null;
                    id = idLu;
                }
                var cellules = new Dictionary<string, string>(StringComparer.Ordinal);
                foreach (var colonne in colonnes)
                {
                    if (!element.TryGetProperty(colonne, out var cellule)) { cellules[colonne] = ""; continue; }
                    if (cellule.ValueKind is not (JsonValueKind.String or JsonValueKind.Null)) return null;
                    cellules[colonne] = cellule.GetString() ?? "";
                }
                lignes.Add(new LigneSousListe(id, cellules));
            }
            return lignes;
        }
        catch (JsonException)
        {
            return null;
        }
    }
}
