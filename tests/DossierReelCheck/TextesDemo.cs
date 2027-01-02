using System.Text.Json;
using System.Text.Json.Nodes;
using RigV3Desktop;
using RigV3Desktop.Pont;

// LE RELEVÉ DES TEXTES DE LA DÉMONSTRATION, et ceux qu'une page montre : ce qui prouve qu'une page d'un dossier du greffe n'en montre aucun.
// Sorti de Program.cs (plan-000b8029, lot 6) pour servir aussi au banc qui ouvre les tâches et les délais des agents sur la base de
// développement (tests/EcransMainBaseCheck/DossierJudiciaire.cs, qui compile ce fichier).

internal static partial class Programme
{
    // ================= Le relevé des textes =================

    /// <summary>Les sociétés du jeu de démonstration : leur nom ne peut figurer nulle part, même au milieu d'une phrase.</summary>
    internal static readonly string[] Societes = ["AMIENS", "TRANSNORD", "SCI DU PARC", "MARTIN EURL", "BATIPRO", "MOREAU", "NORD MARINE", "barreau-exemple", "GREFFE-01"];

    /// <summary>Les mots du CADRE de la page, les mêmes sur toute affaire : aucun n'est une donnée du jeu.</summary>
    internal static readonly HashSet<string> MotsDuCadre = new(StringComparer.Ordinal)
    {
        "", "RCS", "SIREN", "Type", "Adresse", "Sigle", "Cessation", "Forme juridique", "Nom commercial", "Dossier RCS", "Informations du dossier", "action", "dossier", "piece", "fiche-dossier",
        "date", "Cabinet", "Date d'immatriculation", "Capital social", "Code NAF", "Mode d'exploitation",
        "GESTION, DIRECTION, ADMINISTRATION, CONTROLE, ASSOCIES OU MEMBRES", "RENSEIGNEMENTS RELATIFS A L'ACTIVITE ET A L'ETABLISSEMENT PRINCIPAL", "IDENTIFICATION DE LA PERSONNE MORALE",
        // Un libelle de la table des modes d'exploitation de RIG v2 (code D), que le jeu a repris : la base le rend aussi.
        "Exploitation directe",
        // La branche des affaires judiciaires, au nom de RIG v2 (PROC_VDOSSIER\Nodes\Judiciaire\FolderJudiciaire.cs:52), sur la démonstration comme
        // sur une procédure collective du greffe (plan-000b8029, lot 6).
        "Judiciaire",
        // Le format d'une pièce, au-dessus de son aperçu : celui d'une pièce de VidiGED (LectureDossierJudiciaire.cs) comme d'une pièce du jeu.
        "PDF",
        // Les branches de l'arbre et les libellés de la fiche, écrits comme sur un dossier du greffe depuis que la démonstration porte ses accents (02/01/2027).
        "Désignation", "Civilité", "Création", "Société à responsabilité limitée", "Pièces jointes", "Dépôts d'actes", "Informations des dépôts", "Dépôts des comptes annuels", "Formalités",
        "Informations des formalités", "Inscriptions privilèges",
    };

    /// <summary>Les textes de la page qu'un agent lit : tout, sauf les identifiants, les largeurs, la barre d'actions et les réglages de saisie.</summary>
    internal static IEnumerable<string> Textes(DossierVue d)
    {
        var json = JsonSerializer.SerializeToNode(d, new JsonSerializerOptions(JsonSerializerDefaults.Web))!.AsObject();
        foreach (var cadre in new[] { "styleCorps", "actions", "triClasseur", "editionsSuggestions" }) json.Remove(cadre);
        return Feuilles(json, "").Where(x => x.Cle is not ("id" or "icone" or "horodatage" or "fraicheur" or "date" or "numero" or "derniere")).Select(x => x.Texte);
    }

    private static IEnumerable<(string Cle, string Texte)> Feuilles(JsonNode? n, string cle) => n switch
    {
        JsonObject o => o.SelectMany(p => Feuilles(p.Value, p.Key)),
        JsonArray a => a.SelectMany(x => Feuilles(x, cle)),
        JsonValue v when v.TryGetValue<string>(out var s) => [(cle, s.Trim())],
        _ => [],
    };

    /// <summary>Ce que la démonstration écrit : ses deux pages, tout son arbre (et le texte de ses pièces), ses éditions, ses fiches.</summary>
    internal static HashSet<string> TextesDeLaDemonstration(params DossierVue[] pages)
    {
        var arbre = ArbreDemo.Racine("2026B01067", "AMIENS BILLARDS", "109 678 235").Descendants().ToArray();
        var textes = pages.SelectMany(Textes)
            .Concat(arbre.SelectMany(n => new[] { n.Libelle, n.Origine, n.Apercu }))
            .Concat(ArbreDemo.Editions("2026B01067", "AMIENS BILLARDS").SelectMany(e => new[] { e.Destinataire, e.NomDocument, e.Imprimante }))
            .Concat(ArbreDemo.Imprimantes).Concat(JeuDemo.Comptes.Select(c => c.Nom)).Concat(JeuDemo.Demandes.SelectMany(x => new[] { x.Nom, x.Client, x.Siren, x.Utilisateur }))
            .Concat(JeuDemo.EntreprisesRequi.SelectMany(e => new[] { e.Designation, e.Adresse, e.Dirigeant, e.Activite }));
        return textes.Select(t => t.Trim()).Where(t => t.Length > 2 && !MotsDuCadre.Contains(t)).ToHashSet(StringComparer.Ordinal);
    }
}
