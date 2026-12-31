using System.Globalization;
using Microsoft.Data.SqlClient;
using RigV3.Contrats.EcransGeneres;

namespace RigV3.Serveur.Socle.EcransGeneres;

/// <summary>
/// UNE INSCRIPTION SUR UN BATEAU : l'étape « Bateau » de la saisie (PROC_CINS), à la place du bien concerné. Lot 7 du plan-502d009e, 30/12/2026.
///
/// SOURCE : OPEG_INSCRIPTION._InitVisibility (l'étape suit les réglages EtatBateau, un navire, et EtatBateauHF, un bateau fluvial) ; OPEG_BATEAU.cs, OPE_BATEAU_HF.cs ; Inscription.Sauve
/// (Inscription.cs:1691-1830 : l'inscription porte la DERNIÈRE fiche du bateau, chaque débiteur sa part de copropriété) ; PROC_CINS.cs:217-256 (« Commander un état d'endettement » du navire).
///   - hypothèque maritime (Q) et saisie d'un navire (SM) : un navire, par son numéro d'enregistrement ; hypothèque fluviale (H), saisie (SF) et propriété d'un bateau (JF) : un bateau fluvial, par
///     son immatriculation ;
///   - la commande de l'état du navire : en attente, sur le numéro d'enregistrement, pour le type de l'inscription, facturée avec elle.
/// ÉCARTS : RIG v2 saisit la fiche du bateau dans l'inscription ; ici elle se choisit et se tient dans « Bateaux et navires » (EcrivainBateaux.cs). RIG v2 fait cliquer le copropriétaire grevé ; ici
/// le débiteur est reconnu par son SIREN, sinon par son nom.
/// L'ENVOI À LA BLOCKCHAIN des hypothèques maritimes reste ÉTEINT, et rien ne part d'ici vers un tiers : dans un greffe dont le réglage IsBlockchain vaut 1 (aucun dans RIG_DEV), la saisie note
/// seulement que l'inscription est à envoyer (EtatMaritimeV2) ; l'envoi lui-même est un autre traitement, sans greffe d'office (Echanges/HypothequesMaritimes.cs).
/// </summary>
internal sealed partial class EcrivainInscriptionsEndettement
{
    /// <summary>L'étape et ses champs, au mot près du descripteur.</summary>
    internal const string SectionBateau = "Bateau", ChampBateau = "Numéro du bateau", ChampEtatNavire = "Commander l'état des inscriptions du navire";

    /// <summary>Les types d'inscription qui portent sur un bateau ; ceux d'un navire (en mer), les autres étant fluviaux.</summary>
    internal static readonly HashSet<string> TypesBateau = new(StringComparer.Ordinal) { "H", "Q", "SF", "SM", "JF" }, TypesNavire = new(StringComparer.Ordinal) { "Q", "SM" };

    private sealed record PartLue(int Id, string Nom, string Siren, decimal Part);

    private sealed record BateauSaisi(int Id, string Numero, string Nom, bool CommanderEtat, IReadOnlyList<PartLue> Parts);

    /// <summary>Le bateau de l'inscription : la dernière fiche du numéro saisi, de la nature que le type demande. Null : aucun saisi (la règle du type le dit alors obligatoire).</summary>
    private static async Task<BateauSaisi?> LireBateauAsync(GesteEnCours geste, string? type, List<ChampEnErreur> erreurs, CancellationToken ct)
    {
        var numero = CreationV2.Saisi(geste, SectionBateau, ChampBateau).Replace(" ", "", StringComparison.Ordinal).ToUpperInvariant();
        if (numero.Length == 0 || type is null || !TypesBateau.Contains(type)) return null;
        var navire = TypesNavire.Contains(type);
        (int Id, string Nom)? lu = null;
        await using (var r = await geste.LireAsync($"""
            SELECT TOP (1) b.Id, b.Nom FROM rcs.Navire AS b WHERE b.{(navire ? "NumeroEnregistrement" : "Abrege")} = @n AND {LecteurBateaux.EstNavire("b")} = @navire
            ORDER BY CASE WHEN b.EstDerniere = 1 THEN 0 ELSE 1 END, b.Id DESC
            """, ct, new SqlParameter("@n", numero), new SqlParameter("@navire", navire ? 1 : 0)))
            if (await r.ReadAsync(ct)) lu = (r.GetInt32(0), FormeLigne.Texte(r, "Nom"));
        if (lu is not { } bateau)
        {
            erreurs.Add(IssueGeste.Champ(SectionBateau, ChampBateau, $"Aucun {(navire ? "navire ne porte le numéro d'enregistrement" : "bateau fluvial ne porte l'immatriculation")} {numero} : " +
                                                                     "créez sa fiche dans « Bateaux et navires »."));
            return null;
        }
        var parts = new List<PartLue>();
        await using (var r = await geste.LireAsync("""
            SELECT c.Id, c.Part, COALESCE(NULLIF(i.Denomination, ''), CONCAT(i.Patronyme, ' ', i.Prenoms)) AS Nom, i.SirenDeclare FROM rcs.CoproprieteNavire AS c JOIN rcs.Identite AS i ON i.Id = c.IdIdentite
            WHERE c.IdNavire = @b ORDER BY c.Id
            """, ct, new SqlParameter("@b", bateau.Id)))
            while (await r.ReadAsync(ct)) parts.Add(new(r.GetInt32(0), FormeLigne.Texte(r, "Nom"), FormeLigne.Texte(r, "SirenDeclare"), r.GetDecimal(1)));
        return new(bateau.Id, numero, bateau.Nom, navire && Coche(CreationV2.Saisi(geste, SectionBateau, ChampEtatNavire)), parts);
    }

    /// <summary>La part de copropriété d'un débiteur : par le SIREN quand les deux en ont un, sinon par le nom.</summary>
    private static PartLue? PartDe(BateauSaisi? bateau, DossierDebiteur d)
    {
        static string Plat(string nom) => string.Concat(nom.Normalize(System.Text.NormalizationForm.FormD).Where(char.IsLetterOrDigit)).ToUpperInvariant();
        var nom = Plat(d.Denomination.Length > 0 ? d.Denomination : $"{d.Patronyme} {d.Prenom}");
        return bateau?.Parts.FirstOrDefault(p => p.Siren.Length > 0 && d.Siren.Length > 0 ? p.Siren == d.Siren : Plat(p.Nom) == nom);
    }

    /// <summary>Ce que l'agent doit vérifier d'une inscription sur un navire en copropriété : la part que ses débiteurs en tiennent. RIG v2 ne refuse ni l'un ni l'autre.</summary>
    private static IEnumerable<string> AvisBateau(BateauSaisi? bateau, IEnumerable<DossierDebiteur> debiteurs)
    {
        if (bateau is not { Parts.Count: > 0 }) yield break;
        var greves = debiteurs.Select(d => PartDe(bateau, d)).OfType<PartLue>().DistinctBy(p => p.Id).ToList();
        if (greves.Count == 0) yield return $"Aucun débiteur n'est copropriétaire du navire {bateau.Nom} : {string.Join(", ", bateau.Parts.Select(p => p.Nom.Trim()))}.";
        else if (greves.Sum(p => p.Part) is var part && part < 100) yield return $"L'inscription ne grève que {FicheBateau.Nombre(part)} % du navire {bateau.Nom} : la part de {string.Join(" et de ", greves.Select(p => p.Nom.Trim()))}.";
    }

    /// <summary>La commande de l'état du navire (PROC_CINS.cs:217-256) : en attente, comme celle d'un débiteur ; la validation de la date de fraîcheur l'édite (EtatsEndettementLiberes).</summary>
    private static async Task<TraceGeste> CommanderEtatNavireAsync(GesteEnCours geste, BateauSaisi bateau, int demande, int inscription, string type, string? facture, CancellationToken ct)
    {
        var id = await geste.InsererAsync("rcs.CommandeEtatSurete", "Id", new Dictionary<string, object?>
        {
            ["IdDemande"] = demande, ["TypesSurete"] = type, ["AvecKbis"] = false, ["AvecCertificatNonFaillite"] = false, ["Etat"] = EtatEnAttente, ["Objet"] = "Navire",
            ["NumeroNavire"] = bateau.Numero, ["IdSurete"] = inscription, ["NumeroFacture"] = facture,
        }, ct);
        return new TraceGeste("dossier", $"la commande de l'état des inscriptions du navire {bateau.Nom}", id.ToString(CultureInfo.InvariantCulture), "a cree", null,
            new { Navire = bateau.Numero, Facture = facture, Etat = "En attente" });
    }
}
