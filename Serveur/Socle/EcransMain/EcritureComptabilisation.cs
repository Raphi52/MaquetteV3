using System.Globalization;
using Microsoft.Data.SqlClient;
using RigV3.Contrats.EcransGeneres;
using RigV3.Contrats.EcransMain;
using RigV3.Serveur.Socle.EcransGeneres;

namespace RigV3.Serveur.Socle.EcransMain;

/// <summary>
/// « Comptabilisation » (PROC_COMPTABILISATION, écran fait main web/src/ecrans/EcranComptabilisation.tsx) : le geste « Comptabiliser »
/// les FACTURES des journées cochées -- figer leurs écritures (FACTU_DATE_COMPTABILISATION). Joué par la route POST
/// RoutesComptabilisation.Comptabiliser (ModuleComptabilisation.cs) dans la transaction et le journal des gestes du socle
/// (EcrivainsEcrans.JouerAsync) : écritures v2.* seulement. Plan « RIG v3 complet, mesuré par le banc du parcours complet », lot 12,
/// 28/11/2026 ; la lecture : LectureComptabilisation.cs (ses règles d'arbre sont reprises ici pour refuser ce que RIG v2 ne laisse pas
/// cocher).
///
/// SOURCE (ancien RIG, D:\RigApplication\Source) :
///   - PROC_COMPTABILISATION\OPE_COMPTABILISATION.sauve (:253-347) : pour chaque journée dont le nœud des factures est coché,
///     Comptabilisation.ComptabiliserFacturesJour puis Facture.UpdateDateCompta (:271-290), et, la journée faite, les deux demandes
///     closes « Comptabilisation des factures de la journée du : jj/mm/aaaa » (« des journées : …, » au-delà d'une) et
///     « Comptabilisation des encaissements » au code du processus (:316-337 ; la liste des journées d'encaissements n'y est jamais
///     remplie, d'où ce libellé seul) ;
///   - RigMetier\Facture\Facture.cs, UpdateDateCompta (:573-580) : FACTU_DATE_COMPTABILISATION = maintenant pour les factures CRÉÉES ce
///     jour et pas encore comptabilisées ;
///   - RigMetier\Facture\Comptabilisation.cs, ComptabiliserFacturesJour (:24-104) : AUCUN transfert en comptabilité quand le réglage
///     EXPRESSO_TYPE_COMPTA n'est pas « EXPRESSO » (défaut « EXPRESSO »), quand le greffe n'utilise pas la trésorerie
///     (GRPAR_COMPTA_TRESO_USED, DEFAULT 1) ou que sa comptabilité n'est ni SELARL ni TVAFACT, ou que le TTC du jour est nul ;
///   - les cases que RIG v2 ne laisse pas cocher (TreeView\TreeViewJoursCompta.cs, CheckNodeParent :366-390) : les factures d'une
///     journée qui a des affaires en cours (NbAffaire &gt; 0) ; l'arbre vide sur une facture sans demande (le message d'ANOMALIE,
///     OPE_COMPTABILISATION.cs:186-193, :489-501) ; EXPRESSO_FIGERFACTAUTO à « 0 » : cocher la journée ne coche pas ses factures
///     (:380-382) -- le nœud des factures se coche seul, ce que ce geste fait.
/// NON REPRIS (refusés, nommés au compte rendu du lot 12) : le TRANSFERT en comptabilité (Compta_Ligne_Ecriture, :45-101) quand il est dû,
/// et le LETTRAGE (EXPRESSO_LETTRAGE_ENABLED à « 1 », Lettrage.LettrerAffaire / LettrerClientCompte / LettrerFacture, :276-288) : le geste
/// est alors refusé, rien n'est figé. Les nœuds d'encaissements (remis, PV, REG : ComptabiliserRemis, ComptabiliserEncaissSpecial) ne
/// sont pas offerts par ce geste.
/// TRACE : famille « facture », « a valide », une ligne par journée.
/// </summary>
public static class EcritureComptabilisation
{
    /// <summary>Le nom de l'écran au journal des gestes.</summary>
    public const string Ecran = "Comptabilisation";

    /// <summary>Le code du processus de RIG v2 (Processus.MetierCodeProcessus de PROC_COMPTABILISATION), celui des demandes écrites.</summary>
    public const string CodeProcessus = "COMPTABILISATION";

    /// <summary>Les gestes écrits : tout autre type est refusé par la route (rien d'écrit).</summary>
    public static readonly IReadOnlyCollection<TypeGeste> Gestes = [TypeGeste.Confirmer];

    private static readonly CultureInfo Francais = CultureInfo.GetCultureInfo("fr-FR");

    /// <summary>Comptabilise les factures des journées « aaaa-mm-jj » du geste (Ids), de la plus ancienne à la plus récente.</summary>
    public static async Task<IssueGeste> JouerAsync(GesteEnCours geste, CancellationToken ct)
    {
        var jours = new SortedSet<DateTime>();
        foreach (var id in geste.Demande.Ids)
        {
            if (!DateTime.TryParseExact(id, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var jour))
                return IssueGeste.Refuser($"Journée illisible : « {id} » (aaaa-mm-jj attendu).");
            jours.Add(jour.Date);
        }
        // « Aucune case n'a été cochée » (OPE_COMPTABILISATION.cs:341-344).
        if (jours.Count == 0) return IssueGeste.Refuser("Aucune case n'a été cochée");

        // L'arbre vide de RIG v2 : une facture non comptabilisée sans demande bloque tout (:186-193).
        await using (var r = await geste.LireAsync("""
            SELECT COUNT(*) FROM v2.FACTURE AS f LEFT JOIN v2.DEMANDE AS d ON d.DMND_NUM_DEMANDE = f.FACTU_NUM_DEMANDE
            WHERE f.FACTU_DATE_COMPTABILISATION IS NULL AND d.DMND_NUM_DEMANDE IS NULL
            """, ct))
            if (await r.ReadAsync(ct) && r.GetInt32(0) is var sansDemande && sansDemande > 0)
                return IssueGeste.Refuser($"ANOMALIE : {sansDemande} facture(s) ne sont rattachées à aucune demande. Merci de contacter Amitel.");

        if (await ReglageAsync(geste, "EXPRESSO_LETTRAGE_ENABLED", ct) is "1")
            return IssueGeste.Refuser("Le lettrage est activé dans ce greffe (EXPRESSO_LETTRAGE_ENABLED) : la V3 ne lettre pas encore les factures " +
                                      "qu'elle comptabilise. Rien n'est comptabilisé ; comptabilisez ces journées dans RIG v2.");
        var transfertPossible = (await ReglageAsync(geste, "EXPRESSO_TYPE_COMPTA", ct) ?? "EXPRESSO") == "EXPRESSO" && await TresorerieSelarlOuTvaAsync(geste, ct);

        var traces = new List<TraceGeste>();
        var faites = new List<DateTime>();
        var total = 0;
        foreach (var jour in jours)
        {
            int nombre, enCours;
            decimal ttc;
            await using (var r = await geste.LireAsync("""
                SELECT COUNT(*) AS Nombre, ISNULL(SUM(f.FACTU_MONTANT_TTC), 0) AS Ttc,
                       SUM(CASE WHEN a.AFFRE_ID_UTLST_EN_COURS > 0 THEN 1 ELSE 0 END) AS EnCours
                FROM v2.FACTURE AS f WITH (UPDLOCK)
                LEFT JOIN v2.DEMANDE AS d ON d.DMND_NUM_DEMANDE = f.FACTU_NUM_DEMANDE
                LEFT JOIN v2.AFFAIRE AS a ON a.AFFRE_ID_AFFRE = d.DMND_ID_AFFRE
                WHERE f.FACTU_DATE_CREATION >= @jour AND f.FACTU_DATE_CREATION < DATEADD(day, 1, @jour) AND f.FACTU_DATE_COMPTABILISATION IS NULL
                """, ct, new SqlParameter("@jour", jour)))
            {
                await r.ReadAsync(ct);
                nombre = r.GetInt32(0);
                ttc = Convert.ToDecimal(r.GetValue(1), CultureInfo.InvariantCulture);
                enCours = r.IsDBNull(2) ? 0 : r.GetInt32(2);
            }
            var libelleJour = jour.ToString("dd/MM/yyyy", Francais);
            if (nombre == 0) return IssueGeste.Refuser($"Aucune facture à comptabiliser le {libelleJour}.");
            if (enCours > 0)
                return IssueGeste.Refuser($"Les factures du {libelleJour} ne se comptabilisent pas : {enCours} affaire(s) sont en cours de traitement " +
                                          "(RIG v2 décoche ce nœud). Rien n'est comptabilisé.");
            if (transfertPossible && ttc != 0)
                return IssueGeste.Refuser($"Les factures du {libelleJour} doivent être transférées en comptabilité (trésorerie du greffe) : la V3 ne " +
                                          "fait pas encore ce transfert (Compta_Ligne_Ecriture). Rien n'est comptabilisé ; comptabilisez cette journée dans RIG v2.");

            var figees = await geste.EcrireAsync("""
                UPDATE v2.FACTURE SET FACTU_DATE_COMPTABILISATION = @maintenant
                WHERE FACTU_DATE_CREATION >= @jour AND FACTU_DATE_CREATION < DATEADD(day, 1, @jour) AND FACTU_DATE_COMPTABILISATION IS NULL
                """, ct, new SqlParameter("@maintenant", geste.Maintenant), new SqlParameter("@jour", jour));
            faites.Add(jour);
            total += figees;

            // Les deux demandes de RIG v2, la journée faite (:316-337).
            var message = "Comptabilisation des factures" + (faites.Count == 1
                ? " de la journée du : " + faites[0].ToString("dd/MM/yyyy", Francais)
                : " des journées : " + string.Concat(faites.Select(d => d.ToString("dd/MM/yyyy", Francais) + ", ")));
            var (demande, refus) = await DemandeClotureeV2.EcrireAsync(geste, CodeProcessus, message, null, ct);
            if (demande is null) return IssueGeste.Refuser(refus!);
            var (demandeEnc, refusEnc) = await DemandeClotureeV2.EcrireAsync(geste, CodeProcessus, "Comptabilisation des encaissements", null, ct);
            if (demandeEnc is null) return IssueGeste.Refuser(refusEnc!);

            traces.Add(new TraceGeste("facture", $"les factures de la journée du {libelleJour}", jour.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
                "a valide", null, new { Journee = libelleJour, Factures = figees, MontantTtc = ttc, Demande = demande.Numero }));
        }
        return IssueGeste.Ecrit($"{total} facture(s) comptabilisée(s) sur {faites.Count} journée(s).",
            [.. faites.Select(d => d.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture))], [.. traces]);
    }

    /// <summary>Un réglage du greffe (PARAMETRAGE de RIG v2, repris dans soc.Reglage) ; null s'il est absent.</summary>
    private static async Task<string?> ReglageAsync(GesteEnCours geste, string code, CancellationToken ct)
    {
        await using var r = await geste.LireAsync("SELECT Valeur FROM soc.Reglage WHERE Code = @c", ct, new SqlParameter("@c", code));
        return await r.ReadAsync(ct) && r["Valeur"] is string v ? v.Trim() : null;
    }

    /// <summary>ComptabiliserFacturesJour (:30-31) : le greffe utilise la trésorerie (GRPAR_COMPTA_TRESO_USED, DEFAULT 1) ET sa comptabilité
    /// est SELARL ou TVAFACT (GRPAR_COMPTA_TYPE_COMPTA) ; les colonnes de GREFFE_PARAMETRE sont dans soc.ParametreGreffe (SOC-003).</summary>
    private static async Task<bool> TresorerieSelarlOuTvaAsync(GesteEnCours geste, CancellationToken ct)
        => await DemandeClotureeV2.TresorerieAsync(geste, ct)
           && Convert.ToString(await DemandeClotureeV2.ParametreGreffeAsync(geste, "GRPAR_COMPTA_TYPE_COMPTA", ct), CultureInfo.InvariantCulture)?.Trim()
               is "SELARL" or "TVAFACT";
}
