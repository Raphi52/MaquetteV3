using System.Globalization;
using Microsoft.Data.SqlClient;
using RigV3.Contrats.EcransGeneres;
using RigV3.Serveur.Socle.EcransGeneres;
using RigV3.Serveur.Socle.Editions;

namespace RigV3.Serveur.Socle.Recommandes;

/// <summary>
/// TRA-010 : EDITER LE BORDEREAU DES LETTRES RECOMMANDEES A REMETTRE A LA POSTE (lot 8 du plan-78e3a1ea, 20/12/2026). Mode d'emploi :
/// docs/reconstruction/transverse-recommandes.md.
///
/// LE DOCUMENT est celui d'origin (BordereauLrar.cs, plan-72560f4a lot 4 : la maquette BordLRAR.rpt de RIG v2 refaite en PDF, comparee mot a
/// mot au bordereau 4431521 de RIG_DEV par le banc EditionsCheck), repris TEL QUEL : decision du chef du 20/12/2026 (« TRA-010 existe deja cote
/// origin : complete-le, sans le refaire ni deplacer son code ») et du lot 22 (« Serveur\Socle\Editions porte 2 moteurs : n'en retirez ni ne
/// raccordez aucun »). Le moteur commun du lot 1 ne le produirait pas : BORD_LRAR est un etat Crystal (FUSION_CRYSTAL), pas une maquette Word.
/// CE QUE CE LOT AJOUTE : le CHOIX DES PLIS a remettre et le geste qui range le bordereau.
///
/// SOURCE (ancien RIG) : RIG\DLL\Processus\PROC_BORDLRAR (MetierProcBordlrar.cs:226-250 : DEMANDE_EDITION jointe a LRAR_INFOS, les plis dont
/// DMNED_DATE_PRE_EMISSION tombe dans la periode ; la grille DataGridViewResultatBordereau, tout coche par defaut, OPE_BORDLRAR_RESULTAT.cs:
/// 112-125 ; seuls les plis coches vont au bordereau, :48) et PROC_BORDLR pour ses deux controles, au mot pres (PROC_BORDLR.DoVerifier,
/// :60-65) : aucun pli, « Validation inutile vous n'avez rien a éditer. Cliquez sur le bouton Quitter. » ; 1 000 plis ou plus,
/// « Impossible  de lancer l'édition nombre de recommandé supérieur à 1000. » (double espace compris).
/// LES PLIS DU JOUR, avec accuse de reception (LRARI_TYPE « LRAR », DMNED_RESUME = 0 comme la requete du bordereau) : ceux que RIG v2 a emis ce
/// jour-la (DMNED_DATE_PRE_EMISSION), et -- ECART NOMME, a valider -- ceux dont la V3 a produit l'imprime ce jour-la sans les avoir encore
/// emis (document pose, DMNED_DATE_PRE_EMISSION vide, cree ce jour) : la V3 n'imprime pas encore (lot 13), sans eux un recommande saisi dans la
/// V3 n'irait sur aucun bordereau.
/// ECRIT (le geste, apres la fabrication) : une demande d'edition du parametre BORD_LRAR (CreateDemandeEditionByParametreGeneration ; absent,
/// RIG v2 n'edite rien -- la V3 refuse et le dit), son PDF range dans GED_RIG (EditionsV2.RangerPdfAsync) et attache, a la phase « prête à
/// imprimer » ; la trace porte les plis du bordereau. NON REPRIS : le bordereau des lettres SIMPLES (BORD_LR) -- le document d'origin
/// n'imprime que l'accuse de reception.
/// </summary>
internal static class BordereauxRecommandes
{
    /// <summary>Le nom d'ecran du journal des gestes : le processus de RIG v2.</summary>
    internal const string Ecran = "PROC_BORDLRAR";

    /// <summary>Le parametre d'edition du bordereau (PARAMETRE_EDITION de RIG_DEV : « BORDEREAU DE LETTRES RECOMMANDEES AVEC AR »).</summary>
    internal const string Parametre = "BORD_LRAR";

    /// <summary>Les messages de RIG v2, au mot pres (en tete).</summary>
    internal const string RienAEditer = "Validation inutile vous n'avez rien a éditer. Cliquez sur le bouton Quitter.";
    internal const string TropDePlis = "Impossible  de lancer l'édition nombre de recommandé supérieur à 1000.";

    /// <summary>Le refus sans parametre BORD_LRAR dans le greffe.</summary>
    internal const string SansParametre =
        "Le bordereau n'est pas édité : le réglage d'édition BORD_LRAR n'existe pas dans ce greffe, et RIG v2 ne crée alors aucune édition.";

    /// <summary>Le seuil de RIG v2 (« >= 1000 », PROC_BORDLR.cs:64).</summary>
    internal const int PlisRefuses = 1000;

    /// <summary>Les plis avec accuse de reception a remettre a La Poste le jour <paramref name="jour"/> (en tete), dans l'ordre de leurs
    /// editions ; avec <paramref name="choisis"/>, ceux-la seulement. Une lecture, hors geste.</summary>
    internal static async Task<List<BordereauLrar.Pli>> PlisAsync(SqlConnection cn, DateTime jour, IReadOnlyCollection<int>? choisis, CancellationToken ct)
    {
        var plis = new List<BordereauLrar.Pli>();
        var filtre = choisis is { Count: > 0 } ? $" AND de.DMNED_ID_DMNED IN ({string.Join(", ", choisis.Select(i => i.ToString(CultureInfo.InvariantCulture)))})" : "";
        await using var cmd = new SqlCommand($"""
            SELECT TOP ({PlisRefuses + 1}) de.DMNED_ID_DMNED, l.Numero AS LRARI_NUM_LRAR, ISNULL(de.DMNED_DESIGNATION_DESTINATAIRE, ''),
                   ISNULL(CONVERT(varchar(5000), de.DMNED_BLOC_ADRESSE_DESTINATAIRE), '')
            FROM v2.DEMANDE_EDITION AS de
            INNER JOIN edi.LettreRecommandee AS l ON l.Numero = de.DMNED_NUM_LRAR
            WHERE l.TypeLettre = 'LRAR' AND ISNULL(de.DMNED_RESUME, 0) = 0
              AND (   (de.DMNED_DATE_PRE_EMISSION >= @du AND de.DMNED_DATE_PRE_EMISSION < @au)
                   OR (de.DMNED_DATE_PRE_EMISSION IS NULL AND de.DMNED_NUM_DOCUMENT_EDITION IS NOT NULL
                       AND de.DMNED_DATE_CREATION >= @du AND de.DMNED_DATE_CREATION < @au)){filtre}
            ORDER BY de.DMNED_ID_DMNED
            """, cn);
        cmd.Parameters.AddWithValue("@du", jour.Date);
        cmd.Parameters.AddWithValue("@au", jour.Date.AddDays(1));
        await using var r = await cmd.ExecuteReaderAsync(ct);
        while (await r.ReadAsync(ct))
            plis.Add(new BordereauLrar.Pli(r.GetInt32(0), r.GetString(1).Trim(), r.GetString(2).Trim(), r.GetString(3).Trim()));
        return plis;
    }

    /// <summary>Les controles de RIG v2 sur les plis (en tete) ; null s'ils passent.</summary>
    internal static string? Refus(IReadOnlyCollection<BordereauLrar.Pli> plis)
        => plis.Count == 0 ? RienAEditer : plis.Count >= PlisRefuses ? TropDePlis : null;

    /// <summary>
    /// RANGE le bordereau <paramref name="pdf"/> des <paramref name="plis"/> du jour <paramref name="jour"/> dans la transaction de
    /// <paramref name="geste"/> : l'edition BORD_LRAR, son document dans la GED, sa trace. Refus sans parametre : rien d'ecrit.
    /// </summary>
    internal static async Task<IssueGeste> RangerAsync(GesteEnCours geste, DateTime jour, IReadOnlyList<BordereauLrar.Pli> plis, byte[] pdf, int pages,
                                                     CancellationToken ct)
    {
        if (Refus(plis) is { } refus) return IssueGeste.Refuser(refus);
        if (await EditionsV2.ParametreAsync(geste, Parametre, ct) is not { } parametre
            || await EditionsV2.RepriseParametreAsync(geste, Parametre, ct) is not { } reprise)
            return IssueGeste.Refuser(SansParametre);
        var numero = await EditionsV2.RangerPdfAsync(geste, pdf, ct);
        // La phase d'un document produit (MoteurEditions : « G » s'il s'affiche avant impression, « P » s'il s'imprime, sinon « E »).
        bool Oui(string colonne) => reprise.Valeurs.TryGetValue(colonne, out var v) && v is not null && Convert.ToBoolean(v, CultureInfo.InvariantCulture);
        var phase = Oui("DMNED_AFF_AVANT_IMPRESSION") ? "G" : Oui("DMNED_IMPRESSION") ? "P" : "E";
        var libelle = $"{reprise.Libelle} du {jour:dd/MM/yyyy}";
        var autres = new Dictionary<string, object?>(reprise.Valeurs, StringComparer.OrdinalIgnoreCase)
        {
            ["DMNED_NUM_DOCUMENT_EDITION"] = numero, ["DMNED_PHASE_TRAITEMENT"] = phase,
            ["DMNED_DESIGNATION_DESTINATAIRE"] = "La Poste", ["DMNED_LIBELLE_SOURCE"] = libelle,
        };
        var id = await EditionsV2.DemandeEditionAsync(geste, null, parametre, libelle, null, null, null, null, ct, autres);
        var idTexte = EditionsV2.Texte(id);
        var trace = new TraceGeste("demande", $"le bordereau des recommandés du {jour:dd/MM/yyyy} ({plis.Count} pli{(plis.Count > 1 ? "s" : "")})", idTexte,
            "a cree", null, new { Jour = jour.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture), Document = numero, Pages = pages,
                                  Plis = plis.Select(p => p.NumeroRecommande).ToArray() });
        return new IssueGeste.Fait($"Bordereau du {jour:dd/MM/yyyy} produit : {plis.Count} lettre{(plis.Count > 1 ? "s" : "")} recommandée{(plis.Count > 1 ? "s" : "")} "
                                   + $"avec AR, {pages} page{(pages > 1 ? "s" : "")}.", [trace], [idTexte])
        {
            Editions = [new EditionGeste(libelle, "La Poste", "", EditionsV2.Phase(phase)) { IdEdition = id, Produite = true }],
        };
    }
}
