using System.Globalization;
using Microsoft.Data.SqlClient;
using RigV3.Contrats.EcransGeneres;
using RigV3.Contrats.EcransMain;
using RigV3.Serveur.Numerotation.Compteur;
using RigV3.Serveur.Socle.EcransGeneres;
using RigV3.Serveur.Socle.EcransMain;
using RigV3.Serveur.Socle.Comptes;

// Section « COFFRE-FORT », le bouton « TRANSMETTRE » (Serveur\Socle\EcransMain\TransmissionCoffreFort.cs), lot 20 du plan-30d57fd7 : cinquante pieces numerisees deposees depuis 2024 par ce bouton de
// RIG v2, TIREES AU SORT (graine « lot20 »), et les douze decisions que RIG_DEV en garde. DEMAT_CFEC vide, la V3 doit les proposer, a leurs destinataires, puis creer les memes depots.
internal static partial class BancJudiciaire
{
    private static async Task TransmettreCfecAsync(Banc b, Action<bool, string> Exiger)
    {
        var vrais = await Lire(b.Rig, $"SELECT TOP (50) * FROM DEMAT_CFEC WHERE CFEC_TYPE_ENTITE = 'EVENEMENT_PROCEDURE' AND CFEC_DATE_CREATION >= '20240101' ORDER BY {TirageCfec("CFEC_ID_CFEC")}");
        vrais.AddRange(await Lire(b.Rig, "SELECT * FROM DEMAT_CFEC WHERE CFEC_TYPE_ENTITE = 'DECISION_JUDICIAIRE' AND CFEC_DATE_CREATION >= '20240101'"));
        string Ids(string type) => string.Join(",", vrais.Where(l => (string)l["CFEC_TYPE_ENTITE"]! == type).Select(l => l["CFEC_ID_ENTITE"]).Distinct());
        var (evenements, decisions) = (Ids("EVENEMENT_PROCEDURE"), Ids("DECISION_JUDICIAIRE"));
        await Lire(b.Greffe, "DELETE FROM v2.DEMAT_CFEC; DELETE FROM jeu.EvenementV2; DELETE FROM v2.DECISION_JUDICIAIRE; DELETE FROM v2.VIDIGED_INDEX; DELETE FROM v2.DEMANDE_EDITION; DELETE FROM soc.Reglage WHERE Code = 'COFFRE_FORT_DATE_ENVOI'; INSERT INTO soc.Reglage (Code, Libelle, Valeur) VALUES ('COFFRE_FORT_DATE_ENVOI', '', 'Jan  1 2023 12:00AM')");
        await Copier(b, "SELECT * FROM dbo.CODE_EVE_PRO", "v2.CODE_EVE_PRO");
        await Copier(b, $"SELECT * FROM dbo.EVENEMENT_PROCEDURE WHERE EVNPR_ID_EVNPR IN ({evenements})", "jeu.EvenementV2");
        await Copier(b, $"SELECT * FROM dbo.DECISION_JUDICIAIRE WHERE DCJDC_ID_DCJDC IN ({decisions})", "v2.DECISION_JUDICIAIRE");
        await Copier(b, $"SELECT * FROM dbo.VIDIGED_INDEX WHERE VGIDX_ID_EVNPR IN ({evenements}) OR VGIDX_ID_DCJDC IN ({decisions})", "v2.VIDIGED_INDEX");
        // Les copies éditées APRÈS le geste de l'agent (10/07/2024 à 9 h 30) n'existaient pas quand RIG v2 a choisi la dernière : elles ne sont pas rejouées.
        await Copier(b, $"SELECT * FROM dbo.DEMANDE_EDITION WHERE DMNED_DATE_CREATION < '20240710 09:30' AND DMNED_CODE_ENTITE_SOURCE IN ('reda_deci_jud', 'DECISION_JUD') AND DMNED_VALEUR_ID_SOURCE IN ({string.Join(",", decisions.Split(',').Select(d => $"'{d}'"))})", "v2.DEMANDE_EDITION");
        await Copier(b, $"SELECT * FROM dbo.GERER_PC WHERE GRRPC_ID_MNDPC IS NOT NULL AND GRRPC_ID_PRCLL IN (SELECT INSTN_ID_PRCLL FROM dbo.INSTANCE JOIN dbo.DECISION_JUDICIAIRE ON DCJDC_ID_INSTN = INSTN_ID_INSTN WHERE DCJDC_ID_DCJDC IN ({decisions})"
            + $" UNION SELECT EVNPR_ID_PRCLL FROM dbo.EVENEMENT_PROCEDURE WHERE EVNPR_ID_EVNPR IN ({evenements}))", "v2.GERER_PC");

        static string Cle(Dictionary<string, object?> l) => string.Create(CultureInfo.InvariantCulture, $"{l["CFEC_TYPE_ENTITE"]}|{l["CFEC_ID_ENTITE"]}|{l["CFEC_TYPE_DE_DESTINATAIRE"]}|{l["CFEC_ID_DESTINATAIRE"] ?? 0}");
        var liste = await TransmissionCoffreFort.LireAsync(b.Greffe, null, null, DateTime.Now, default, 1000);
        var proposees = liste.Lignes.ToDictionary(l => l.Cle, StringComparer.Ordinal);
        var manquent = vrais.Where(l => !proposees.ContainsKey(Cle(l))).ToList();
        var deTrop = liste.Lignes.Where(l => !vrais.Exists(v => Cle(v) == l.Cle)).ToList();
        Exiger(liste.Du == new DateTime(2023, 1, 1) && vrais.Count >= 60 && manquent.Count <= vrais.Count / 10,
            $"« À transmettre » propose {vrais.Count - manquent.Count}/{vrais.Count} dépôts que des agents ont transmis par ce bouton ({vrais.Count - 12} pièces numérisées tirées au sort, 12 décisions rédigées), et {deTrop.Count} de plus"
            + (manquent.Count == 0 ? "" : " ; absents : " + string.Join(" ; ", manquent.Take(8).Select(l => $"{l["CFEC_ID_CFEC"]} {l["CFEC_TYPE_DE_DESTINATAIRE"]}"))) + (deTrop.Count == 0 ? "" : " ; de plus : " + string.Join(" ; ", deTrop.Take(8).Select(l => l.Cle + (l.Erreur.Length > 0 ? $" ({l.Erreur})" : "")))));
        Exiger(liste.Lignes.Count(l => l.Cle.StartsWith("EVEN", StringComparison.Ordinal)) == vrais.Count(l => (string)l["CFEC_TYPE_ENTITE"]! == "EVENEMENT_PROCEDURE"), "une pièce numérisée n'est proposée qu'à ceux que son évènement désigne");

        async Task<IssueGeste> Transmettre(params string[] cles)
        {
            await using var tx = (SqlTransaction)await b.Greffe.BeginTransactionAsync();
            var geste = new GesteEnCours(b.Greffe, tx, new GesteEcran(TypeGeste.Agir, cles, new Dictionary<string, string>()) { Nom = RoutesCoffreFort.Transmettre }, new Appelant(1, "banc.essai", "banc", false, false, false), DateTime.Now, new DistributeurNumeros());
            var issue = await TransmissionCoffreFort.JouerAsync(geste, default);
            if (issue is IssueGeste.Refus) await tx.RollbackAsync(); else await tx.CommitAsync();
            return issue;
        }
        var dus = vrais.Where(l => proposees.TryGetValue(Cle(l), out var p) && p.Erreur.Length == 0).ToList();
        var fait = await Transmettre([.. dus.Select(Cle)]);
        var crees = (await Lire(b.Greffe, "SELECT * FROM v2.DEMAT_CFEC")).ToDictionary(Cle, StringComparer.Ordinal);
        string[] colonnes = ["CFEC_GUID_DOCUMENT", "CFEC_NATURE_DOC", "CFEC_NUM_ENTITE", "CFEC_DESCRIPTION", "CFEC_CODE_DESTINATAIRE", "CFEC_NOM_DOCUMENT_DS_COFFRE", "CFEC_DOC_PRIORITAIRE", "CFEC_DATE_DOCUMENT", "CFEC_ID_EVENEMENT_PROCEDURE", "CFEC_ID_DECISION_JUDICIAIRE", "CFEC_ID_MANDATAIRE_PC"];
        var ecarts = dus.Select(l => (Id: l["CFEC_ID_CFEC"], Colonnes: crees.TryGetValue(Cle(l), out var c) ? colonnes.Where(n => Convert.ToString(l[n], CultureInfo.InvariantCulture) != Convert.ToString(c[n], CultureInfo.InvariantCulture)).ToList() : ["pas créé"])).Where(e => e.Colonnes.Count > 0).ToList();
        Exiger(fait is IssueGeste.Fait && crees.Count == dus.Count && crees.Values.All(c => (string)c["CFEC_ETAT"]! == "2" && (string)c["CFEC_USER_TRAITEMENT_RIG"]! == "banc.essai") && ecarts.Count <= dus.Count / 10,
            $"« Transmettre » crée {dus.Count - ecarts.Count}/{dus.Count} dépôts égaux à ceux de RIG v2, colonne à colonne" + (ecarts.Count == 0 ? "" : " ; écarts : " + string.Join(" ; ", ecarts.Take(10).Select(e => $"{e.Id} {string.Join(", ", e.Colonnes)}"))) + (fait is IssueGeste.Refus r ? " ; refusé : " + r.Motif : ""));
        var reglage = (string)(await Lire(b.Greffe, "SELECT Valeur v FROM soc.Reglage WHERE Code = 'COFFRE_FORT_DATE_ENVOI'"))[0]["v"]!;
        var attendu = (string)(await Lire(b.Rig, "SELECT CONVERT(varchar(1000), CONVERT(datetime, CONVERT(date, GETDATE()))) v"))[0]["v"]!;
        Exiger(reglage == attendu && TransmissionCoffreFort.Date(reglage) == DateTime.Today && (int)(await Lire(b.Greffe, "SELECT COUNT(*) n FROM v2.DEMANDE_EDITION WHERE DMNED_LIBELLE_DOCUMENT LIKE 'Transmission EP_DJ le %'"))[0]["n"]! == 1,
            "la date de la transmission est gardée comme RIG v2 l'écrit, et le compte rendu est dans la file des éditions");

        var reste = await TransmissionCoffreFort.LireAsync(b.Greffe, new DateTime(2023, 1, 1), null, DateTime.Now, default, 1000);
        var encore = await Transmettre(Cle(dus[0]));
        await Lire(b.Greffe, "DELETE FROM v2.DEMAT_CFEC; UPDATE v2.VIDIGED_INDEX SET VGIDX_GUID_DOCUMENT = NULL WHERE VGIDX_ID_EVNPR = @e", ("@e", dus[0]["CFEC_ID_ENTITE"]));
        var sansPiece = await Transmettre(Cle(dus[0]), Cle(dus[1]));
        Exiger(!reste.Lignes.Any(l => crees.ContainsKey(l.Cle)) && encore is IssueGeste.Refus { Motif: var m1 } && m1.Contains("déjà transmis", StringComparison.Ordinal) && sansPiece is IssueGeste.Refus { Motif: var m2 } && m2.Contains("Document non numérisé", StringComparison.Ordinal)
               && (int)(await Lire(b.Greffe, "SELECT COUNT(*) n FROM v2.DEMAT_CFEC"))[0]["n"]! == 0, "un document transmis quitte la liste et ne repart pas ; un seul document sans pièce, et aucun n'est transmis");
    }
}
