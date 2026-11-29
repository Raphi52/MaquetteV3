using RigV3Desktop.Pont;

namespace ParcoursCompletCheck;

/// <summary>
/// « Comptabilisation » (PROC_COMPTABILISATION, Pont/EcranComptabilisation.cs + EcranComptabilisationBase.cs) : « Comptabiliser » les
/// factures d'une journée -- figer leurs écritures (OPE_COMPTABILISATION.sauve, Facture.UpdateDateCompta de RIG v2 ; écriture :
/// Serveur/Socle/EcransMain/EcritureComptabilisation.cs), joué par le pont (ValiderFacturesAsync) puis relu par le pont : la journée sort
/// de l'arbre des journées à comptabiliser (JourneesAsync). Montants comparés à un SELECT : le nombre et le TTC des factures de la journée
/// avant le geste égalent ceux que l'arbre montrait, et toutes portent ensuite leur date de comptabilisation ; les deux demandes closes de
/// RIG v2 sont écrites. Le jumeau refusé : la même journée une seconde fois (« Aucune facture à comptabiliser »).
///
/// LE JEU : la structure comptable commune (JeuComptable), le client S12COMPTA, l'affaire 4200301, sa demande S12C0000001 et deux factures
/// non comptabilisées du 12/03/2015 (une journée qu'aucun autre jeu n'emploie) : 75,00 et 25,00. Lot 12 du plan « RIG v3 complet, mesuré par
/// le banc du parcours complet » (28/11/2026).
/// </summary>
public sealed class SondeComptabilisation : ISondeEcran
{
    private const string Journee = "2015-03-12";

    public string Code => "PROC_COMPTABILISATION";

    /// <summary>La pause de la preuve en image (JeuComptable.PauseCaptureAsync) : les factures orphelines rattachées à leur demande (l'arbre
    /// n'est plus bloqué), AVANT le geste -- la journée du 12/03/2015 est à comptabiliser depuis le bouton de l'écran.</summary>
    public const string VariablePause = "RIGV3_SONDE_COMPTA_PAUSE";

    public string? Jeu => JeuSonde.EnDeuxTemps(JeuComptable.Structure, JeuComptable.Donnees + $"""
        INSERT INTO v2.AFFAIRE (AFFRE_ID_AFFRE, AFFRE_DATE_CREATION, AFFRE_LIBELLE) VALUES (4200301, '20150312', 'SONDE 12 COMPTABILISATION');
        INSERT INTO v2.DEMANDE (DMND_ID_DMND, DMND_NUM_DEMANDE, DMND_ETAT_DEMANDE, DMND_CODE_PROSS, DMND_DATE_CREATION, DMND_ID_AFFRE, DMND_NUM_INDICATIF, DMND_NOM)
        VALUES (4200301, 'S12C0000001', 'V', 'IMM', '20150312', 4200301, 'S12-COMPTA', 'SONDE 12 COMPTABILISATION');
        INSERT INTO v2.FACTURE (FACTU_NUMERO_FACTURE, FACTU_NUM_DEMANDE, FACTU_MONTANT_TTC, FACTU_MONTANT_TVA, FACTU_DATE_CREATION, FACTU_ID_CLIEN,
                                FACTU_DESIGNATION_FACTURATION, FACTU_DATE_COMPTABILISATION)
        VALUES ('S12-CPT-0001', 'S12C0000001', 75.00, 12.50, '20150312 10:15', {JeuComptable.Client}, 'PM CLIENT SONDE COMPTA', NULL),
               ('S12-CPT-0002', 'S12C0000001', 25.00, 0, '20150312 16:40', {JeuComptable.Client}, 'PM CLIENT SONDE COMPTA', NULL);
        """);

    public async Task<PreuveSonde> GesteAsync(ContexteSonde c)
    {
        var client = c.ClientDe(JeuComptable.Agent);
        // fix-ok: mesure au banc le 28/11/2026 (parcours-complet.md de cette copie) : « ANOMALIE : 6 facture(s) ne sont rattachées à aucune
        // demande » -- F12R001, F12R002, F12V005 (PROC_RELCLI.sql:42, :97), L13F001, L13F003, L13F011 (PROC_JVENTE.sql:37).
        // Les factures SANS DEMANDE des jeux des écrans générés (PROC_RELCLI.sql, PROC_JVENTE.sql : leur FACTU_NUM_DEMANDE ne nomme aucune
        // demande ; RIG v2 n'en crée pas, Facture.CreateFacture prend toujours la demande en cours) bloquent tout l'arbre, comme dans RIG v2
        // (OPE_COMPTABILISATION.cs:186-193). La règle est d'abord PROUVÉE (le geste refusé, le message d'ANOMALIE), puis chaque facture
        // orpheline reçoit sa demande (sans affaire : sa journée n'entre pas dans l'arbre) -- maintenant, pas dans le Jeu, pour ne rien
        // changer aux écrans mesurés avant celui-ci.
        var orphelines = await c.Valeur("""
            SELECT COUNT(*) FROM v2.FACTURE AS f LEFT JOIN v2.DEMANDE AS d ON d.DMND_NUM_DEMANDE = f.FACTU_NUM_DEMANDE
            WHERE f.FACTU_DATE_COMPTABILISATION IS NULL AND d.DMND_NUM_DEMANDE IS NULL
            """);
        var refusAnomalie = "aucune facture sans demande";
        if (orphelines != "0")
        {
            var bloque = await EcranComptabilisation.ValiderFacturesAsync(client, c.Greffe, [Journee]);
            if (bloque.Fait || !bloque.Message.StartsWith("ANOMALIE : ", StringComparison.Ordinal))
                return new(false, false, $"{orphelines} facture(s) sans demande : le geste devait être refusé (ANOMALIE), il a rendu « {bloque.Message} »");
            refusAnomalie = $"{orphelines} facture(s) sans demande, geste refusé « {bloque.Message} »";
            await c.Sql("""
                INSERT INTO v2.DEMANDE (DMND_ID_DMND, DMND_NUM_DEMANDE, DMND_ETAT_DEMANDE, DMND_CODE_PROSS, DMND_DATE_CREATION, DMND_NOM)
                SELECT 4200400 + ROW_NUMBER() OVER (ORDER BY x.Numero), x.Numero, 'V', 'FACTURE', x.Creation, 'Demande de la facture ' + x.Facture
                FROM (SELECT f.FACTU_NUM_DEMANDE AS Numero, MIN(f.FACTU_DATE_CREATION) AS Creation, MIN(f.FACTU_NUMERO_FACTURE) AS Facture
                      FROM v2.FACTURE AS f LEFT JOIN v2.DEMANDE AS d ON d.DMND_NUM_DEMANDE = f.FACTU_NUM_DEMANDE
                      WHERE f.FACTU_DATE_COMPTABILISATION IS NULL AND d.DMND_NUM_DEMANDE IS NULL
                      GROUP BY f.FACTU_NUM_DEMANDE) AS x;
                """);
        }
        await JeuComptable.PauseCaptureAsync(c, VariablePause, $"journee={Journee}");
        var avant = await EcranComptabilisation.JourneesAsync(client, c.Greffe);
        if (avant.Mode != "serveur" || avant.Anomalie is { } anomalie)
            return new(false, false, $"l'arbre des journées ne se lit pas par le pont ({avant.Mode}{(avant.Anomalie is null ? "" : " — " + avant.Anomalie)} {avant.Message})");
        if (avant.Journees.FirstOrDefault(j => j.Date == Journee) is not { } journee)
            return new(false, false, $"la journée du {Journee} n'est pas dans l'arbre lu par le pont ({avant.Journees.Length} journée(s))");
        var nombre = await c.Valeur($"SELECT COUNT(*) FROM v2.FACTURE WHERE FACTU_DATE_CREATION >= '{Journee}' AND FACTU_DATE_CREATION < DATEADD(day, 1, '{Journee}') AND FACTU_DATE_COMPTABILISATION IS NULL");
        var ttc = await c.Valeur($"SELECT CAST(SUM(FACTU_MONTANT_TTC) * 100 AS bigint) FROM v2.FACTURE WHERE FACTU_DATE_CREATION >= '{Journee}' AND FACTU_DATE_CREATION < DATEADD(day, 1, '{Journee}') AND FACTU_DATE_COMPTABILISATION IS NULL");
        var demandesAvant = await c.Valeur("SELECT COUNT(*) FROM v2.DEMANDE WHERE DMND_CODE_PROSS = 'COMPTABILISATION' AND DMND_ETAT_DEMANDE = 'V'");

        var r = await EcranComptabilisation.ValiderFacturesAsync(client, c.Greffe, [Journee]);
        if (!r.Fait) return new(false, false, $"Comptabiliser les factures du {Journee} : refusé « {r.Message} »");

        var relu = await EcranComptabilisation.JourneesAsync(client, c.Greffe);
        var restantes = await c.Valeur($"SELECT COUNT(*) FROM v2.FACTURE WHERE FACTU_DATE_CREATION >= '{Journee}' AND FACTU_DATE_CREATION < DATEADD(day, 1, '{Journee}') AND FACTU_DATE_COMPTABILISATION IS NULL");
        var figees = await c.Valeur("SELECT COUNT(*) FROM v2.FACTURE WHERE FACTU_NUMERO_FACTURE IN ('S12-CPT-0001', 'S12-CPT-0002') AND FACTU_DATE_COMPTABILISATION IS NOT NULL");
        var demandes = await c.Valeur("SELECT COUNT(*) FROM v2.DEMANDE WHERE DMND_CODE_PROSS = 'COMPTABILISATION' AND DMND_ETAT_DEMANDE = 'V' AND DMND_NOM IN " +
                                      "('Comptabilisation des factures de la journée du : 12/03/2015', 'Comptabilisation des encaissements')");
        var jumeau = await EcranComptabilisation.ValiderFacturesAsync(client, c.Greffe, [Journee]);
        var preuve = $"{refusAnomalie} ; arbre avant : {journee.NbFactures} facture(s), {journee.MontantTotalTTC} centimes (SELECT : {nombre}, {ttc}) ; après : journée " +
                     $"{(relu.Journees.Any(j => j.Date == Journee) ? "encore là" : "sortie de l'arbre")}, {restantes} facture(s) non comptabilisée(s), {figees} figée(s) ; " +
                     $"{demandes} demande(s) closes (avant : {demandesAvant}) ; seconde fois refusée « {jumeau.Message} »";
        return relu.Mode == "serveur" && !relu.Journees.Any(j => j.Date == Journee) && journee.NbFactures.ToString() == nombre && journee.MontantTotalTTC.ToString() == ttc
               && nombre == "2" && restantes == "0" && figees == "2" && demandes == "2" && !jumeau.Fait
            ? new(true, true, $"Comptabiliser les factures fait (« {r.Message} ») : {preuve}")
            : new(true, false, $"Comptabiliser rendu fait, mais relu faux : {preuve}");
    }
}
