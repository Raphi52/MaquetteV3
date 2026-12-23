using Microsoft.Data.SqlClient;
using RigV3.Contrats.EcransGeneres;
using RigV3.Contrats.EcransMain;
using RigV3.Serveur.Numerotation.Compteur;
using RigV3.Serveur.Socle.EcransGeneres;
using RigV3.Serveur.Socle.EcransMain;

// ============================================================ 14. CHAQUE TYPE DE COMMANDE REÇU, JOUÉ EN ENTIER (CMD_WEB, lot 1 du plan-9ec7f16d, 22/12/2026)
// Les types produit de COMMANDE_WEB dans RIG_DEV depuis 2025, du plus fréquent au plus rare (22/12/2026) : ET-CP 1 079, FA-CF 1 511, ET-PT 421, ET-CN 71,
// CNO-FS 64, CNO-RC 59, CNO-TUP 48, ET-CREQ 37, CNO-IP 34, ET-PREQ 33, ET-PN 28. Sur la base V3 de la copie de dev et par un agent qui n'a que la fonction
// RIG v2 REQUI, chacun est OUVERT (lu par l'écran), MIS EN ATTENTE avec le motif de la pièce demandée (l'écran n'a pas d'autre régularisation), VALIDÉ puis
// REJETÉ, chaque geste dans une transaction TOUJOURS ANNULÉE. Les lignes écrites sont celles que les commandes du même type portent dans RIG_DEV. La copie
// n'a pas de CNO-FS ni de CNO-TUP à traiter : une CNO-RC y est validée sur le sous-type que l'agent choisit.
internal static class BancTypesRecus
{
    /// <summary>Les lignes d'une commande validée dans RIG_DEV : D2634900075 (ET-CP ; ET-PT, ET-CN... ont le même état), D2635100094 (FA-CF), D2633800059
    /// (CNO-FS), D2633700395 (CNO-RC) ; un CNO-TUP n'y a jamais été validé, il suit CNO-FS. Un certificat y porte ou non sa lettre selon la date
    /// (EFORMA1_3_IMP, 246 validations sur les 27 557 demandes) : la V3 la joint toujours, comme NéoRIG 75b5223b3.</summary>
    private static readonly Dictionary<string, string[]> Validees = new()
    {
        ["ET"] = ["DEM V 0 111 1", "LIG EFORMA1_3_IMP 1 1 NORMAL", "EDT EFORMA1_3_IMP REQUI DOSSIER_RCS 1 NORMAL RIG_LOT_UN",
                  "EDT LOT2_ETAT_END_RSM ETAT_ENDETTEMENT CMD_ETAT_END 1 SECURISE FUSION_RIG", "ETA N,J,A,B,V ENTREPRISE 4"],
        ["FA-CF"] = ["DEM V 0 111 1", "LIG EFORMA1_3_IMP 2 1 NORMAL", "LIG ACNF_1_IMP 1 1 SECURISE", "EDT EFORMA1_3_IMP REQUI DOSSIER_RCS 1 NORMAL RIG_LOT_UN",
                     "EDT ACNF_1_IMP REQUI DOSSIER_RCS 1 SECURISE RIG_LOT_UN"],
    };

    public static async Task JouerAsync(Action<bool, string> exiger, Action<string> note)
    {
        void Exiger(bool ok, string quoi) => exiger(ok, "types reçus sur la copie de dev : " + quoi);
        if (await BancRequisitions.OuvrirAsync() is not { } ouverte)
        {
            note("types reçus : pas de copie de dev joignable (.\\donnees-dev.ps1), rien n'est prouvé ici");
            return;
        }
        await using var cn = ouverte.Base;
        var (agent, greffe) = (ouverte.Agent, ouverte.Greffe);
        SqlTransaction tx = null!;
        async Task<List<object[]>> Lire(string sql, params (string, object)[] p)
        {
            await using var cmd = new SqlCommand(sql, cn, tx) { CommandTimeout = 120 };
            foreach (var (nom, valeur) in p) cmd.Parameters.AddWithValue(nom, valeur);
            await using var r = await cmd.ExecuteReaderAsync();
            var lues = new List<object[]>();
            while (await r.ReadAsync()) { var v = new object[r.FieldCount]; r.GetValues(v); lues.Add(v); }
            return lues;
        }
        var jour = DateTime.Now;
        GesteEnCours Geste(int id, Dictionary<string, string> valeurs)
            => new(cn, tx, new GesteEcran(TypeGeste.Decider, [id.ToString()], valeurs), agent, jour, new DistributeurNumeros());
        async Task Annulee(Func<Task> jouer)
        {
            tx = (SqlTransaction)await cn.BeginTransactionAsync();
            try { await jouer(); } finally { await tx.RollbackAsync(); await tx.DisposeAsync(); tx = null!; }
        }

        var dossiers = (await Lire("""
            SELECT TOP (400) s.Id FROM rcs.Dossier AS s JOIN rcs.Identite AS e ON e.Id = s.IdIdentite
            WHERE s.DateRadiation IS NULL AND e.IdAdresse IS NOT NULL AND e.Denomination <> '' ORDER BY s.Id DESC
            """)).Select(l => (int)l[0]).ToList();
        foreach (var (type, famille) in new[] { ("FA-CF", 5), ("ET-CP", 2), ("ET-PT", 2), ("ET-CN", 11), ("CNO-FS", 13), ("CNO-RC", 13), ("CNO-TUP", 13), ("ET-CREQ", 12), ("CNO-IP", 13), ("ET-PREQ", 12), ("ET-PN", 11) })
        {
            var absent = type is "CNO-FS" or "CNO-TUP";
            var commandes = await Lire("""
                SELECT TOP (1) c.CMDWB_ID_CMDWB, (SELECT TOP (1) s.Id FROM rcs.Dossier AS s WHERE s.Siren = c.CMDWB_SIREN AND c.CMDWB_SIREN <> '')
                FROM v2.COMMANDE_WEB AS c WHERE c.CMDWB_TYPE_PRODUIT = @p AND c.CMDWB_ETAT = 'A' AND c.CMDWB_ORIGINE <> 'MAN' AND c.CMDWB_CODE_GREFFE = @g
                ORDER BY (SELECT COUNT(*) FROM v2.COMMANDE_WEB AS v WHERE v.CMDWB_REFERENCE_COMMANDE = c.CMDWB_REFERENCE_COMMANDE AND v.CMDWB_ORIGINE = c.CMDWB_ORIGINE), 2 DESC, 1 DESC
                """, ("@p", absent ? "CNO-RC" : type), ("@g", greffe));
            // Une commande SEULE sous sa référence d'abord : les documents d'une enveloppe partagée attendent sa dernière commande (EnveloppesCommandesWeb.cs).
            if (commandes.Count == 0) { Exiger(false, $"{type} : aucune commande à traiter sur la copie"); continue; }
            var id = (int)commandes[0][0];
            var dossier = commandes[0][1] is int sien ? sien : dossiers[0];
            var lue = await EcranLitAsync(cn, id, greffe);
            async Task<string> Etat() => (string)(await Lire("SELECT CONCAT(CMDWB_ETAT, ' motif=', CMDWB_MOTIF, ' traitee=', IIF(CMDWB_DATE_TRAITEMENT IS NULL, 0, 1), ' agent=', IIF(CMDWB_ID_UTLST IS NULL, 0, 1)) FROM v2.COMMANDE_WEB WHERE CMDWB_ID_CMDWB = @id", ("@id", id)))[0][0];

            var (attente, rejet, validation) = ("", "", "");
            var lignes = new List<string>();
            string[] attendues = [];
            await Annulee(async () =>
            {
                var issue = await EcritureCommandesWeb.JouerAsync(Geste(id, new() { [RoutesTraitementCommandesWeb.ChampMotif] = "Pièce à fournir" }), default);
                attente = issue is IssueGeste.Fait ? await Etat() : "refus : " + (issue as IssueGeste.Refus)?.Motif;
            });
            await Annulee(async () =>
            {
                var issue = await RejetCommandesWeb.JouerAsync(Geste(id, new() { [RoutesTraitementCommandesWeb.ChampMotif] = "Débiteur inconnu" }), default);
                rejet = issue is IssueGeste.Fait ? await Etat() : "refus : " + (issue as IssueGeste.Refus)?.Motif;
            });
            var v = new Dictionary<string, string> { [RoutesTraitementCommandesWeb.ChampDossier] = dossier.ToString() };
            DecisionCommandeWebLue? controle = null;
            if (famille is 5 or 13)
            {
                if (famille == 5) v[RoutesTraitementCommandesWeb.ChampCertificats] = "NonFaillite=1;NonRcs=0;NonRsac=0";
                else v[ChampsDecisionCommandeWeb.SousTypes] = type;
                // L'agent lit le contrôle de délivrance (la route de l'écran, sans rien écrire), puis confirme ce choix-là : la version du contrôle.
                controle = await DecisionsCommandesWeb.LireAsync(cn, agent, greffe, id, v, jour, default);
                v[ChampsDecisionCommandeWeb.Version] = controle.Version;
                v[ChampsDecisionCommandeWeb.Confirmation] = "1";
                if (famille == 5) v[RoutesTraitementCommandesWeb.ChampCertificatDeFaillite] = "0";
                var certificats = controle.Pieces.Where(p => !p.Lettre).ToList();
                attendues = famille == 5 ? Validees[type]
                    : ["DEM V 0 111 1", $"LIG {EcritureCommandesWeb.MaquetteLettre} {certificats.Count + 1} 1 NORMAL", .. certificats.Select((p, n) => $"LIG {p.Maquette} {n + 1} {p.Exemplaires} SECURISE"),
                       $"EDT {EcritureCommandesWeb.MaquetteLettre} REQUI DOSSIER_RCS 1 NORMAL RIG_LOT_UN", .. certificats.Select(p => $"EDT {p.Maquette} REQUI DOSSIER_RCS {p.Exemplaires} SECURISE RIG_LOT_UN")];
            }
            else
            {
                (v[RoutesTraitementCommandesWeb.ChampTypes], v[RoutesTraitementCommandesWeb.ChampQuantite]) = ("N,J,A,B,V", "1");
                attendues = Validees["ET"];
            }
            await Annulee(async () =>
            {
                var issue = await EcritureCommandesWeb.ValiderAsync(Geste(id, v), greffe, default);
                if (issue is not IssueGeste.Fait fait) { validation = "refus : " + (issue as IssueGeste.Refus)?.Motif; return; }
                validation = await Etat() + (fait.Avertissement ? " AVERTISSEMENT " + fait.Message : "");
                lignes = [.. (await Lire("""
                    DECLARE @d int = (SELECT CMDWB_ID_DMND FROM v2.COMMANDE_WEB WHERE CMDWB_ID_CMDWB = @id);
                    SELECT l FROM (
                    SELECT 0 o, 0 i, CONCAT('DEM ', DMND_ETAT_DEMANDE, ' ', DMND_EN_COURS, ' ', IIF(DMND_ID_DSRCS IS NULL, 0, 1), IIF(DMND_ID_UTLST IS NULL, 0, 1), IIF(DMND_ID_ARRV IS NULL, 0, 1), ' ', IIF(DMND_CODE_PROSS = 'CMD_WEB', 1, 0)) l FROM v2.DEMANDE WHERE DMND_ID_DMND = @d
                    UNION ALL SELECT 1, LGEDT_ID_LGEDT, CONCAT('LIG ', LGEDT_CODE_MODELE_DOC, ' ', LGEDT_NUM_ORDRE, ' ', LGEDT_NOMBRE, ' ', LGEDT_IMP_BAC) FROM v2.LIGNE_EDITION WHERE LGEDT_ID_DMND = @d
                    UNION ALL SELECT 2, DMNED_ID_DMNED, CONCAT('EDT ', DMNED_CODE_MAQUETTE, ' ', DMNED_CODE_PROCESSUS, ' ', DMNED_CODE_ENTITE_SOURCE, ' ', DMNED_NOMBRE_EXEMPLAIRE, ' ', DMNED_TYPE_PAPIER, ' ', DMNED_TYPE_GENERATION) FROM v2.DEMANDE_EDITION WHERE DMNED_ID_DMND = @d
                    UNION ALL SELECT 3, CMDEND_ID_CMDEND, CONCAT('ETA ', CMDEND_TYPE_INS_CMND, ' ', CMDEND_ORIGINE, ' ', CMDEND_ETAT_TRAITEMENT) FROM v2.COMMANDE_ETAT_ENDETTEMENT WHERE CMDEND_ID_DMND = @d) t ORDER BY o, i
                    """, ("@id", id))).Select(l => (string)l[0])];
            });
            Exiger(lue, $"{type} : ouverte, lue par l'écran dans la base");
            Exiger(attente == "T motif=Pièce à fournir traitee=0 agent=1", $"{type} : la pièce demandée, mise en attente avec son motif (lu : {attente})");
            Exiger(rejet == "R motif=Débiteur inconnu traitee=1 agent=1", $"{type} : rejetée avec son motif, comme les 16 rejets de RIG_DEV (lu : {rejet})");
            // CNO-IP suit son propre processus (NéoRIG, « IP suivi ») : l'écran le refuse, au mot près, et le reste se valide.
            if (type == "CNO-IP") Exiger(validation == "refus : CNO-IP relève du processus IP suivi.", $"{type} : pas de validation ici, elle relève du processus IP suivi (lu : {validation})");
            else Exiger(validation == "V motif= traitee=1 agent=1" && lignes.SequenceEqual(attendues),
                $"{type} : validée{(controle?.Reserve is { } reserve ? $" (réserve confirmée : {reserve})" : "")}, {(famille == 13 ? "la lettre et les certificats du contrôle, au format de RIG_DEV" : "mêmes lignes que dans RIG_DEV")} ({string.Join(" | ", lignes)}){(validation.StartsWith("V motif= traitee=1") && lignes.SequenceEqual(attendues) ? "" : $" ; état {validation}, attendu {string.Join(" | ", attendues)}")}");
        }
    }

    /// <summary>L'écran ouvre la commande : la lecture de la liste, avec elle, la rend « à traiter ».</summary>
    private static async Task<bool> EcranLitAsync(SqlConnection cn, int id, string greffe)
        => (await LectureCommandesWeb.LireAsync(cn, default, int.MaxValue, "A", greffe)).Lignes.Any(c => c.Id == id && c.Etat == "A");
}
