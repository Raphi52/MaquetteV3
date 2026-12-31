using System.Globalization;
using Microsoft.Data.SqlClient;
using RigV3.Serveur.Socle.EcransGeneres;

namespace RigV3.Serveur.Socle.Editions;

/// <summary>
/// LA LISTE DES CREANCES CONTESTEES (LOT2_CCREAN_LST_CONT, parametre d'edition CCREAN_LST_CONTEST ; lot 12 du plan-9ec7f16d, 23/12/2026) : le tableau Word joint a la convocation du
/// debiteur quand des contestations s'integrent. RIG v2 (Source\RIG\DLL\Processus\PROC_INTEGCREANCE\Edition des Créances\EditionCreances.cs) :
///   - LOT2_CreateDemandeEditionListeCreances (:1279-1300) : l'en-tete et le pied du greffe, puis une ligne par contestation, dans l'ordre de l'integration (CreanceAspose, :1303-1347) ;
///   - LOT2_TraiterContestations (:1169-1206) : une liste par convocation du debiteur (parametre d'edition dont le code porte CONV et DEB), si le reglage
///     ETCREA_EDITION_CONTEST_LISTE_CREANCES_DEBITEUR vaut 1 ; elle reprend de la convocation sa source, sa file, son imprimante, son papier, son envoi et son destinataire.
/// Le document sort ensuite de ce flux et de la maquette Word par <see cref="FusionAspose"/>.
/// </summary>
public static class ListeCreancesContestees
{
    public const string Parametre = "CCREAN_LST_CONTEST", Reglage = "ETCREA_EDITION_CONTEST_LISTE_CREANCES_DEBITEUR", Ligne = "CreanceAspose";

    /// <summary>CONST_CREANCES.MONEY_FORMAT, virgule decimale, « € » ; vide pour zero ou rien.</summary>
    private static string Montant(object v)
        => v is DBNull || Convert.ToDecimal(v, CultureInfo.InvariantCulture) is not (not 0m and var m) ? "" : string.Format(CultureInfo.InvariantCulture, "{0:### ### ### ##0.00}", m).Replace('.', ',') + " €";

    /// <summary>Le flux de la liste : une ligne par affaire de <paramref name="instances"/>, dans cet ordre.</summary>
    public static async Task<string> FluxAsync(SqlConnection cn, SqlTransaction? transaction, IReadOnlyList<int> instances, CancellationToken ct)
    {
        var greffe = await MoteurModelesHtml.GreffeAsync(cn, ct, transaction);
        var (entete, pied) = (greffe.GetValueOrDefault("TypeEtNomGreffeMaj", ""), greffe.GetValueOrDefault("AdresseMin", "").Replace("<BR>", " - ", StringComparison.Ordinal));
        var lignes = new List<IReadOnlyList<(string, string)>>();
        foreach (var id in instances)
        {
            await using var cmd = new SqlCommand("""
                SELECT i.NumeroRole AS INSTN_NUM_ROLE, t.TotalDeclare AS CRTRA_TOTAL_DECLARE, t.MontantRejete AS CRTRA_REJETE, t.Observations AS CRTRA_OBSERVATIONS, p.Civilite AS PRT_CIVILITE, p.Denomination AS PRT_DESIGNATION, c.LibelleAbrege AS Civilite,
                       a.*, tv.Libelle AS LibelleVoie, py.Libelle AS LibellePays
                FROM pcol.Instance AS i LEFT JOIN pcol.CreanceRecue AS t ON t.Id = i.IdCreanceTransitoire
                OUTER APPLY (SELECT TOP (1) x.Civilite, x.Denomination, x.IdAdresse FROM pcol.PartieNommee AS x WHERE x.IdInstance = i.Id AND x.QualitePartie = 'D' ORDER BY x.Ordre, x.Id) AS p
                LEFT JOIN ref.Civilite AS c ON c.Code = p.Civilite
                LEFT JOIN rcs.Adresse AS a ON a.Id = p.IdAdresse LEFT JOIN ref.TypeVoie AS tv ON tv.Code = a.TypeVoie LEFT JOIN ref.Pays AS py ON py.Code = a.Pays
                WHERE i.Id = @i
                """, cn, transaction);
            cmd.Parameters.AddWithValue("@i", id);
            await using var r = await cmd.ExecuteReaderAsync(ct);
            if (!await r.ReadAsync(ct)) continue;
            string V(string c) => FluxModelesHtml.Texte(r[c]);
            // Partie.NomDestinataireEditionINTCREA : la civilite abregee d'une personne, jamais PM ni ND.
            var nom = (V("PRT_CIVILITE").Trim() is "PM" or "ND" ? "" : V("Civilite") + " ") + V("PRT_DESIGNATION").Trim();
            var adresse = FluxEditionsRcs.AdresseMultiLignes(V, "|");
            lignes.Add(
            [
                ("Creancier", (nom + (adresse.Trim().Length > 0 ? "\r\n" + adresse : "")).ToUpper(FluxModelesHtml.Fr)), ("NumRole", V("INSTN_NUM_ROLE")),
                ("MontantTotal", Montant(r["CRTRA_TOTAL_DECLARE"])), ("MontantConteste", Montant(r["CRTRA_REJETE"])), ("Observations", V("CRTRA_OBSERVATIONS")),
            ]);
        }
        return EditionsV2.XmlListeAspose([("EntetePage", entete), ("PiedPage", pied)], lignes, Ligne);
    }

    /// <summary>Ce qu'une liste reprend de la convocation qu'elle accompagne.</summary>
    private static readonly string[] Reprises =
    [
        "DMNED_CODE_ENTITE_SOURCE", "DMNED_VALEUR_ID_SOURCE", "DMNED_MODE_ENVOI", "DMNED_IMPRESSION", "DMNED_IMPRIMANTE", "DMNED_LOT", "DMNED_TYPE_PAPIER", "DMNED_RECTO_VERSO", "DMNED_ENVOI_AU_COFFRE",
        "DMNED_CODE_CFECP", "DMNED_NOM_COFFRE_FORT", "DMNED_TRIBUNAL_DIGITAL_NATURE_DOC", "DMNED_TYPE_DESTINATAIRE", "DMNED_CODE_ENTITE_DESTINATAIRE", "DMNED_VALEUR_ID_DESTINATAIRE",
        "DMNED_DESIGNATION_DESTINATAIRE", "DMNED_BLOC_ADRESSE_DESTINATAIRE", "DMNED_ADRESSE_MAIL_DESTINATAIRE", "DMNED_LES_NUMEROS",
    ];

    /// <summary>Pose une liste par convocation du debiteur trouvee sur <paramref name="demandes"/> ; rend le nombre de listes, ou pourquoi il n'y en a pas (null : rien a dire).
    /// <paramref name="demandeDuLot"/> : la demande qui porte les listes, celle du lot (EditionCreances.cs:1298, _demandeProcessus) ; null : celle de la convocation.</summary>
    internal static async Task<(int Listes, string? Motif)> PoserAsync(GesteEnCours geste, IReadOnlyList<int> demandes, IReadOnlyList<int> instances, CancellationToken ct,
        int? demandeDuLot = null)
    {
        if ((await CreationPcV2.ParametreAsync(geste, Reglage, ct))?.Trim() != "1") return (0, null);
        var marques = demandes.Select((_, i) => $"@d{i}").ToArray();
        var convocations = new List<(int Demande, Dictionary<string, object?> Valeurs)>();
        var colonnes = Reprises.Intersect(await RelancesRsurv.ColonnesAsync(geste, "v2.DEMANDE_EDITION", ct), StringComparer.OrdinalIgnoreCase).ToList();
        await using (var r = await geste.LireAsync($"""
            SELECT DMNED_ID_DMND, {string.Join(", ", colonnes)} FROM v2.DEMANDE_EDITION AS e WHERE DMNED_ID_DMND IN ({string.Join(", ", marques)})
              AND EXISTS (SELECT 1 FROM v2.PARAMETRE_EDITION AS p WHERE p.PRMED_CODE_MAQUETTE = e.DMNED_CODE_MAQUETTE AND p.PRMED_CODE LIKE '%CONV%' AND p.PRMED_CODE LIKE '%DEB%') ORDER BY DMNED_ID_DMNED
            """, ct, [.. demandes.Select((d, i) => new SqlParameter(marques[i], d))]))
            while (await r.ReadAsync(ct))
                convocations.Add((r.GetInt32(0), colonnes.Where(c => r[c] is not DBNull).ToDictionary(c => c, c => (object?)r[c])));
        if (convocations.Count == 0) return (0, null);
        var numeroPc = "";
        await using (var r = await geste.LireAsync("SELECT p.NumeroProcedure AS PRCLL_NUM_PC FROM pcol.Instance AS i JOIN pcol.ProcedureCollective AS p ON p.Id = i.IdProcedure WHERE i.Id = @i", ct,
                         new SqlParameter("@i", instances[0])))
            if (await r.ReadAsync(ct)) numeroPc = FluxModelesHtml.Texte(r[0]);
        var flux = await FluxAsync(geste.Base, geste.Transaction, instances, ct);
        foreach (var (demande, valeurs) in convocations)
        {
            valeurs["DMNED_LIBELLE_SOURCE"] = numeroPc;
            if (await EditionsV2.DemandeEditionWordAsync(geste, demandeDuLot ?? demande, Parametre, ct, valeurs, flux) is { Refus: { } refus }) return (0, refus);
        }
        return (convocations.Count, null);
    }
}
