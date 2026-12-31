using System.Globalization;
using Microsoft.Data.SqlClient;
using RigV3.Contrats.EcransGeneres;

namespace RigV3.Serveur.Socle.EcransGeneres;

/// <summary>
/// LE NAVIRE D'UNE HYPOTHÈQUE MARITIME (type Q), saisi avec l'inscription : lot 19 du plan-30d57fd7, 30/12/2026.
/// SOURCE : OPEG_BATEAU et OPE_COPROPRIETE (Rig_Etape_Endettement) ; Bateau.Sauve (Bateau.cs:268-325) : chaque inscription écrit une fiche neuve du navire, l'ancienne de même numéro n'est plus la dernière.
/// Les parts des copropriétaires font 100 (OPEG_BATEAU.cs:221-232) ; un débiteur seul, sans liste, détient tout.
/// NON REPRIS ICI : l'interrogation du registre national des navires (service externe) et les bateaux de rivière (types H et SF), au lot 7 du plan-502d009e.
/// </summary>
internal sealed partial class EcrivainInscriptionsEndettement
{
    internal const string SectionNavire = "Navire", ChampNomNavire = "Nom du navire", ChampEnregistrement = "N° d'enregistrement", ChampPort = "Port", ChampRegistre = "Registre", ChampDomaine = "Domaine de commerce",
                          ChampCoproprietaires = "Copropriétaires", ColRangDebiteur = "Débiteur n°", ColPart = "Part (%)", ColGerant = "Gérant", ColDepuis = "Depuis le";

    /// <summary>Les colonnes de la liste des copropriétaires : un débiteur de l'inscription par son rang (1 : le premier), ou une autre personne par son nom.</summary>
    internal static readonly string[] ColonnesCoproprietaires = [ColRangDebiteur, ColNom, ColCivilite, ColPrenoms, ColSiren, ColPart, ColGerant, ColDepuis];

    /// <summary>Les autres textes du navire : leur champ, leur colonne de rcs.Navire et leur longueur.</summary>
    internal static readonly (string Champ, string Colonne, int Taille)[] TextesNavire =
    [
        (ChampNomNavire, "Nom", 70), (ChampEnregistrement, "NumeroEnregistrement", 6), ("N° de matricule en douane", "NumeroMatriculeDouane", 5), ("N° OMI", "NumeroOmi", 7),
        ("N° de coque (CIN, HIN ou WIN)", "NumeroCoque", 15), (ChampRegistre, "Registre", 50), ("Nationalité", "Nationalite", 15), ("Gardien", "NomGardien", 70),
    ];

    internal static readonly (string Champ, string Colonne)[] MesuresNavire = [("Longueur", "Longueur"), ("Jauge", "Jauge")];

    private sealed record CoproprietaireSaisi(int? Debiteur, string Civilite, string Nom, string Prenoms, string Siren, decimal Part, bool Gerant, DateTime? Depuis);

    private sealed record NavireSaisi(Dictionary<string, object?> Colonnes, IReadOnlyList<CoproprietaireSaisi> Coproprietaires);

    /// <summary>Le navire et ses copropriétaires, lus et contrôlés avant toute écriture ; null : aucun navire à écrire (un autre type, une réclamation, un refus).</summary>
    private static async Task<NavireSaisi?> LireNavireAsync(GesteEnCours geste, string? type, bool decision, int debiteurs, List<ChampEnErreur> erreurs, CancellationToken ct)
    {
        if (type != EtatMaritimeV2.Type || decision) return null;
        string S(string champ) => CreationV2.Saisi(geste, SectionNavire, champ);
        void Rouge(string champ, string message) => erreurs.Add(IssueGeste.Champ(SectionNavire, champ, message));
        var colonnes = new Dictionary<string, object?>(StringComparer.Ordinal) { ["EstNavire"] = true, ["EstDerniere"] = true };
        foreach (var (champ, colonne, taille) in TextesNavire)
        {
            if (S(champ).Length > taille) Rouge(champ, $"« {champ} » : {taille} caractères au plus.");
            colonnes[colonne] = Vide(S(champ));
        }
        // L'abrégé d'un navire est son numéro d'enregistrement (OPEG_BATEAU).
        colonnes["Abrege"] = S(ChampEnregistrement);
        foreach (var (champ, colonne) in MesuresNavire)
            if (S(champ) is { Length: > 0 } texte)
            {
                if (Nombre(texte) is { } mesure) colonnes[colonne] = mesure;
                else Rouge(champ, $"« {champ} » : {texte} n'est pas un nombre.");
            }
        foreach (var (champ, colonne, liste) in new[] { (ChampPort, "Port", ListeDeCodes.QuartierMaritime), (ChampDomaine, "DomaineCommerce", "TYPE_DOMAINE_COMMERCE_NAVIRE") })
            if (S(champ).Split(" · ", 2)[0].Trim().ToUpperInvariant() is { Length: > 0 } code)
            {
                if (await DepotsPcV2.ValeurInconnueAsync(geste, ListeDeCodes.DeFermee(liste), code, ct)) Rouge(champ, $"« {champ} » : {code} n'est pas un code de la liste.");
                else colonnes[colonne] = code;
            }

        var coproprietaires = new List<CoproprietaireSaisi>();
        var rangs = new HashSet<int>();
        foreach (var l in LignesSaisies(geste, SectionNavire, ChampCoproprietaires, erreurs))
        {
            void Refus(string message) => Rouge(ChampCoproprietaires, $"Ligne {l.Rang} : {message}");
            int? rang = null;
            if (l[ColRangDebiteur].Length > 0)
            {
                if (int.TryParse(l[ColRangDebiteur], NumberStyles.None, CultureInfo.InvariantCulture, out var n) && n >= 1 && n <= debiteurs) rang = n;
                else Refus($"« {ColRangDebiteur} » : l'inscription n'a pas de débiteur {l[ColRangDebiteur]}.");
                if (rang is { } r && !rangs.Add(r)) Refus($"le débiteur {r} est déjà copropriétaire.");
                if (l[ColNom].Length > 0) Refus($"un débiteur est déjà nommé : videz « {ColNom} ».");
            }
            else if (l[ColNom].Length == 0) Refus($"donnez le « {ColRangDebiteur} » de l'inscription, ou le nom du copropriétaire.");
            var civilite = await CiviliteAsync(geste, ColCivilite, l[ColCivilite], Refus, ct);
            if (rang is null) ControlerPersonne(civilite, ColPrenoms, l[ColPrenoms], (_, m) => Refus(m));
            if (l[ColSiren].Length > 0 && (l[ColSiren].Length != 9 || !l[ColSiren].All(char.IsAsciiDigit))) Refus($"« {ColSiren} » : 9 chiffres ({l[ColSiren]}).");
            var part = Nombre(l[ColPart]);
            if (part is not > 0 or > 100) Refus($"« {ColPart} » : un nombre entre 0 et 100.");
            DateTime? depuis = null;
            if (l[ColDepuis].Length > 0 && (depuis = DateSaisie(l[ColDepuis])) is null) Refus($"« {ColDepuis} » : date illisible ({l[ColDepuis]}).");
            coproprietaires.Add(new(rang, civilite, l[ColNom], l[ColPrenoms], l[ColSiren], part ?? 0, Coche(l[ColGerant]), depuis));
        }
        if (coproprietaires.Count == 0)
        {
            if (debiteurs > 1) Rouge(ChampCoproprietaires, "L'inscription a plusieurs débiteurs : donnez la part de chaque copropriétaire du navire.");
            coproprietaires.Add(new(1, "", "", "", "", 100, false, null));
        }
        else if (coproprietaires.Sum(c => c.Part) is var somme && somme != 100)
            Rouge(ChampCoproprietaires, $"La somme des parts est différente de 100 ({somme.ToString("0.######", CultureInfo.GetCultureInfo("fr-FR"))})");
        return new(colonnes, coproprietaires);
    }

    private static decimal? Nombre(string texte)
        => decimal.TryParse(texte.Replace(" ", "", StringComparison.Ordinal).Replace(',', '.'), NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var n) ? n : null;

    /// <summary>La fiche neuve du navire ; celle qui portait son numéro n'est plus la dernière.</summary>
    private static async Task<int> EcrireNavireAsync(GesteEnCours geste, NavireSaisi n, CancellationToken ct)
    {
        await geste.EcrireAsync("UPDATE rcs.Navire SET EstDerniere = 0 WHERE NumeroEnregistrement = @n AND EstDerniere = 1", ct, new SqlParameter("@n", n.Colonnes["NumeroEnregistrement"]));
        return await geste.InsererAsync("rcs.Navire", "Id", n.Colonnes, ct);
    }

    /// <summary>Les copropriétaires du navire ; un débiteur garde le lien vers sa part, que l'envoi au portail donne avec lui.</summary>
    private static async Task EcrireCoproprietairesAsync(GesteEnCours geste, int idNavire, NavireSaisi n, IReadOnlyList<int> partiesDebiteurs, CancellationToken ct)
    {
        foreach (var c in n.Coproprietaires)
        {
            int identite;
            int? adresse = null;
            if (c.Debiteur is { } rang)
                await using (var r = await geste.LireAsync("SELECT IdIdentite, IdAdresse FROM rcs.PartieSurete WHERE Id = @p", ct, new SqlParameter("@p", partiesDebiteurs[rang - 1])))
                {
                    await r.ReadAsync(ct);
                    (identite, adresse) = (r.GetInt32(0), r.IsDBNull(1) ? null : r.GetInt32(1));
                }
            else
            {
                var physique = EstPhysique(c.Civilite);
                identite = await PersonnesRcs.CreerAsync(geste, physique ? PersonnesRcs.Physique : PersonnesRcs.Morale, new Dictionary<string, object?>
                {
                    ["Civilite"] = physique ? c.Civilite : "PM", ["Denomination"] = physique ? null : c.Nom, ["Patronyme"] = physique ? c.Nom : null, ["Prenoms"] = Vide(c.Prenoms), ["SirenDeclare"] = Vide(c.Siren),
                }, ct, entreprise: false);
            }
            var id = await geste.InsererAsync("rcs.CoproprieteNavire", "Id", new Dictionary<string, object?>
            {
                ["IdNavire"] = idNavire, ["IdIdentite"] = identite, ["IdAdresse"] = adresse, ["Part"] = c.Part, ["EstGerant"] = c.Gerant, ["DateDebut"] = c.Depuis,
            }, ct);
            if (c.Debiteur is { } debiteur)
                await geste.EcrireAsync("UPDATE rcs.PartieSurete SET IdCoproprieteNavire = @c WHERE Id = @p", ct, new SqlParameter("@c", id), new SqlParameter("@p", partiesDebiteurs[debiteur - 1]));
        }
    }
}
