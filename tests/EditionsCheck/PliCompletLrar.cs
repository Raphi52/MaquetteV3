using Microsoft.Data.SqlClient;
using RigV3.Contrats.EcransGeneres;
using RigV3.Serveur.Socle.Echanges;
using RigV3.Serveur.Socle.EcransGeneres;
using RigV3.Serveur.Socle.Editions;
using static RigV3.Serveur.Socle.EcransGeneres.EcrivainOrdonnancesASigner;
using Edition = RigV3.Serveur.Socle.EcransGeneres.EditionsEvenementV2.Edition;

internal static partial class Programme
{
    private static void CompositionOrdonnance()
    {
        foreach (var mode in new[] { 64, 8 })
        {
            var lettre = new Edition
            {
                Impression = true, Lot = "AMIJUD", Cible = new() { Code = "PART_D", Valeur = "D", Libelle = "TEST" },
                Parametres = new() { ["CODE_MAQUETTE"] = Notification, ["CODE_PROCESSUS"] = "EDIT_EPI",
                    ["TYPE_DOCUMENT"] = "NOTIF", ["MODE_ENVOI"] = mode == 64 ? "LRAR" : "SIMPLE" }
            };
            lettre.Colonnes["DMNED_MODE_ENVOI"] = mode;
            var facture = new Edition { Impression = true, TypeGeneration = "RIG_LOT_UN" };
            facture.Colonnes["DMNED_CODE_MAQUETTE"] = Facture.Maquette;
            var x = new Intercalage(new(new(1, Guid.NewGuid(), "pdf", "Test", ""), null, "NORMAL", "NORMAL", null,
                true, false, new("TEST", false, facture), null, null, new Dictionary<(string Genre, string Valeur), DateTime>(), DateTime.Today, true), null);
            var ordre = Ordonner([lettre], [new('D', "D", "", "", true)], new(), x);
            Exiger(ordre.Count == 3 && ordre[0] == lettre && x.Ged.ContainsKey(ordre[1]) && ordre[2] == facture
                && ordre.All(e => Equals(e.Colonnes.GetValueOrDefault("DMNED_MODE_ENVOI"), mode))
                && Equals(ordre[1].Colonnes["DMNED_PHASE_TRAITEMENT"], mode == 64 ? "C" : "E")
                && x.Notifications.Count == (mode == 64 ? 2 : 0),
                $"ORDOSIGN synthétique, mode {mode} : lettre, scan, facture dans cet ordre, scan en {(mode == 64 ? "C" : "E")}");
        }
        var pdf = ScanEssai();
        foreach (var contenu in new byte[]?[] { null, "%PDF-illisible"u8.ToArray(), pdf })
        {
            var pages = 0;
            try { pages = Plieuse.Ouvrir(null, "", contenu, true).Pages; }
            catch (InvalidDataException) when (contenu != pdf) { pages = -1; }
            Exiger(pages == (contenu == pdf ? 4 : -1), $"ORDOSIGN synthétique : contrôle du scan {(contenu == null ? "absent" : contenu == pdf ? "de 4 pages" : "illisible")}");
        }
        var file = new EnvoiLrar.FileImport("AMIJUD", 2, "BLOC_ADRESSE_DESTINATAIRE", 1, null, false);
        var notification = new EnvoiLrar.Piece(1, 1, "TEST", "ORDOSIGN", DateTime.Today, 1, 0, file.Nom, null,
            "TEST", "ADRESSE", 64, Notification, "A", 1, true, "NORMAL", true, null, 0, 0, "REF", "EDIT_EPI");
        var scan = notification with { Id = 2, Modele = null, Document = "B", ProcessusEdition = "" };
        var note = notification with { Id = 3, Modele = Facture.Maquette, Document = "C", RectoVerso = false, ProcessusEdition = "FACT" };
        var complet = EnvoiLrar.Grouper([notification, scan, note], file, "3801").Single();
        complet.VerifierLien(1, 2);
        complet.VerifierLien(1, 3);
        Exiger(complet.Adresse == "1#|3801#|TEST|ADRESSE" && complet.Pieces.SequenceEqual([notification, scan, note]),
            "ORDOSIGN synthétique : un groupe, adresse préfixée, lettre puis scan puis facture");
        void Refus(EnvoiLrar.Pli pli, string motif)
        {
            var refuse = false;
            try { pli.VerifierLien(1, 2); }
            catch (InvalidDataException) { refuse = true; }
            Exiger(refuse, $"ORDOSIGN synthétique : refus du groupe ({motif})");
        }
        Refus(EnvoiLrar.Grouper([notification, note], file, "3801").Single(), "scan manquant");
        Refus(EnvoiLrar.Grouper([scan, notification, note], file, "3801").Single(), "scan avant la lettre");
        var separes = EnvoiLrar.Grouper([notification, scan with { Adresse = "AUTRE" }, note], file, "3801").ToList();
        Exiger(separes.Count == 2, "ORDOSIGN synthétique : adresses différentes séparées");
        foreach (var pli in separes) Refus(pli, "adresse différente");
    }

    private static byte[] ScanEssai() => PdfEssaiReda("TEST-ORDO-1", "TEST-ORDO-2", "TEST-ORDO-3", "TEST-ORDO-4");

    // RIG_DEV en lecture seule. Les octets de référence ne vont jamais dans la base de simulation.
    private static async Task<byte[]> TemoinOrdonnanceAsync(SqlConnection v2)
    {
        await using var cmd = new SqlCommand("""
            SELECT e.DMNED_ID_DMNED, e.DMNED_CODE_MAQUETTE, e.DMNED_CODE_ENTITE_SOURCE, e.DMNED_RECTO_VERSO,
                   g.GDRG_NB_PAGE, g.GDRG_NUM_DOCUMENT, e.DMNED_PARAMETRAGE_COPIE_CONFORME, x.VGIDX_NB_PAGES,
                   IIF(e.DMNED_DESIGNATION_DESTINATAIRE=l.DMNED_DESIGNATION_DESTINATAIRE
                       AND e.DMNED_BLOC_ADRESSE_DESTINATAIRE=l.DMNED_BLOC_ADRESSE_DESTINATAIRE,1,0),
                   (SELECT COUNT(*) FROM dbo.GED_RIG s WHERE s.GDRG_GUID_VIDIGED=x.VGIDX_GUID_DOCUMENT
                    AND (s.GDRG_FICHIER IS NOT NULL OR s.GDRG_FICHIER_PDF IS NOT NULL)),
                   IIF(EXISTS (SELECT 1 FROM dbo.DEMANDE d JOIN dbo.FACTURE f ON f.FACTU_NUM_DEMANDE=d.DMND_NUM_DEMANDE
                           WHERE d.DMND_ID_DMND=7023433 AND d.DMND_ID_AFFRE=m.DMND_ID_AFFRE
                             AND CONVERT(xml,e.DMNED_PARAMETRE_GENERATION).value('(/PARAMETRES/@NUM_DEMANDE)[1]', 'varchar(40)')=d.DMND_NUM_DEMANDE),1,0)
            FROM dbo.DEMANDE_EDITION l JOIN dbo.LRAR_INFOS p ON p.LRARI_NUM_LRAR=l.DMNED_NUM_LRAR
            JOIN dbo.DEMANDE m ON m.DMND_ID_DMND=l.DMNED_ID_DMND
            JOIN dbo.DEMANDE_EDITION e ON e.DMNED_NUM_LRAR=p.LRARI_NUM_LRAR AND e.DMNED_NUM_GROUPE=l.DMNED_NUM_GROUPE
              AND e.DMNED_ID_DMND=l.DMNED_ID_DMND
            JOIN dbo.GED_RIG g ON g.GDRG_NUM_DOCUMENT=e.DMNED_NUM_DOCUMENT_EDITION
            LEFT JOIN dbo.VIDIGED_INDEX x ON x.VGIDX_GUID_DOCUMENT=g.GDRG_GUID_VIDIGED AND x.VGIDX_ID_VGIDX=278395
              AND x.VGIDX_ID_VGIDX=TRY_CONVERT(int,e.DMNED_VALEUR_ID_SOURCE) AND x.VGIDX_ID_DCJDC=449812
            WHERE l.DMNED_ID_DMNED=@id AND p.LRARI_NUM_LRAR='EDT0004427122' AND p.LRARI_TYPE='CIPREMIUM_LRAR'
              AND p.LRARI_ID_ENVELOPPE IS NOT NULL AND m.DMND_CODE_PROSS='ORDOSIGN' AND m.DMND_ID_DMND=7024535
              AND e.DMNED_IMPRESSION=1 AND e.DMNED_MODE_ENVOI=64 AND e.DMNED_LOT='AMIJUD' AND e.DMNED_PHASE_TRAITEMENT='E'
              AND e.DMNED_ID_DMNED_REEDITEE IS NULL AND e.DMNED_NOMBRE_EXEMPLAIRE=1
            ORDER BY e.DMNED_ID_DMNED
            """, v2);
        cmd.Parameters.AddWithValue("@id", LettrePremium);
        string numero;
        await using (var r = await cmd.ExecuteReaderAsync())
        {
            Exiger(await r.ReadAsync() && r.GetInt32(0) == LettrePremium && r.GetString(1) == Notification
                && r.GetBoolean(3) && r.GetInt32(4) == 1, "RIG_DEV 4427122 : notification, 1 page, enveloppe Premium");
            Exiger(await r.ReadAsync() && r.GetInt32(0) == 4427123 && r.GetString(2) == "VIDIGED_INDEX"
                && r.GetBoolean(3) && r.GetInt32(4) == 4 && r.GetString(6) == "COPIE_CONFORME"
                && r.GetInt32(7) == 4 && r.GetInt32(8) == 1, "RIG_DEV 4427123 : décision 449812, index 278395, 4 pages, même adresse");
            Console.WriteLine($"PARTIEL : {r.GetInt32(9)} archive(s) du scan avec octets dans RIG_DEV. Essai V3 sur 4 pages fictives.");
            Exiger(await r.ReadAsync() && r.GetInt32(0) == 4427124 && r.GetString(1) == Facture.Maquette && !r.GetBoolean(3)
                && r.GetInt32(4) == 1 && r.GetInt32(8) == 1 && r.GetInt32(10) == 1, "RIG_DEV 4427124 : facture de la demande 7023433, 1 page, même adresse");
            numero = r.GetString(5);
            Exiger(!await r.ReadAsync(), "RIG_DEV : trois éditions imprimées, copie 4447745 exclue");
        }
        var pdf = await DocumentV2Async(v2, numero) ?? throw new InvalidDataException("Facture témoin absente.");
        var champs = ChampsFacture(MotsPdf(pdf), false);
        Exiger(Plieuse.VerifierPdf(pdf) == 1 && champs.Count == 11 && champs.All(c => c.Valeur != "(absent)"),
            "RIG_DEV 4427124 : PDF de la facture rouvert, 11 champs lus hors coupon");
        return pdf;
    }

    private static async Task PliCompletAsync(SqlConnection cn, string connexion, EnvoiLrar envoi,
        MoteurModelesHtml.Edition e, Edition modele, string demande, string numeros, byte[] docV2, byte[] factureV2)
    {
        // Seuls l'index, l'événement et la facture de l'affaire migrée alimentent le dépôt.
        // fix-ok: la facture n'est pas celle de la demande ORDOSIGN, mais de la demande MPC antérieure.
        await using var sources = new SqlCommand("""
            SELECT x.VGIDX_GUID_DOCUMENT, x.VGIDX_ID_VGIDX, x.VGIDX_NB_PAGES, i.INSTN_NUMERO_SOURCE,
                   origine.DMND_NUM_DEMANDE, CONCAT(i.INSTN_NUM_ROLE+'/',UPPER(LEFT(u.Prenom,1)+LEFT(u.Nom,1))),
                   (SELECT COUNT(*) FROM v2.ARTICLE_UTILISE a WHERE a.ARTUT_NUMERO_FACTURE=f.FACTU_NUMERO_FACTURE)
            FROM v2.DEMANDE l JOIN v2.DEMANDE origine ON origine.DMND_ID_AFFRE=l.DMND_ID_AFFRE
            JOIN v2.FACTURE f ON f.FACTU_NUM_DEMANDE=origine.DMND_NUM_DEMANDE
            JOIN v2.EVENEMENT_PROCEDURE ev ON ev.EVNPR_NUMERO_SOURCE=@source
            JOIN v2.INSTANCE i ON i.INSTN_ID_INSTN=ev.EVNPR_ID_INSTN
            JOIN v2.DECISION_JUDICIAIRE d ON d.DCJDC_ID_INSTN=i.INSTN_ID_INSTN
            JOIN v2.VIDIGED_INDEX x ON x.VGIDX_ID_DCJDC=d.DCJDC_ID_DCJDC
            LEFT JOIN soc.Compte u ON u.IdV2=l.DMND_ID_UTLST
            WHERE l.DMND_ID_DMND=@id AND x.VGIDX_ID_VGIDX=278395 AND origine.DMND_ID_DMND=7023433
            """, cn);
        sources.Parameters.AddWithValue("@source", e.IdSource);
        sources.Parameters.AddWithValue("@id", e.IdDemande!.Value);
        await using var r = await sources.ExecuteReaderAsync();
        if (!await r.ReadAsync()) throw new InvalidDataException("Copie V3 à compléter : index 278395 ou facture de la demande 7023433 manquants.");
        var piece = new PieceOrdonnance(r.GetInt32(1), r.GetGuid(0), "pdf", "Ordonnance numérisée", "");
        var instance = r[3].ToString()!;
        var origine = r.GetString(4);
        var reference = r.GetString(5);
        Exiger(r.GetInt32(2) == 4 && r.GetInt32(6) == 8 && reference.Contains('/') && !await r.ReadAsync(),
            "ORDOSIGN V3 : une décision, scan de 4 pages, 8 articles de facture, référence du rôle");
        await r.CloseAsync();

        async Task<List<int>> Deposer(string nom)
        {
            await using var tx = (SqlTransaction)await cn.BeginTransactionAsync();
            var geste = new GesteEnCours(cn, tx, new GesteEcran(TypeGeste.Agir, ["449812"], new Dictionary<string, string>()) { Nom = nom },
                new(1, "test", "test", false, false, false), e.Creation, new());
            var facture = new Edition
            {
                Impression = true, TypeGeneration = "RIG_LOT_UN", LibelleImpose = "Facture",
                Parametres = new() { ["CODE_ENTITE_SOURCE"] = "INSTANCE", ["VALEUR_ENTITE_SOURCE"] = instance }
            };
            facture.Colonnes["DMNED_CODE_MAQUETTE"] = Facture.Maquette;
            facture.Colonnes["DMNED_CODE_PROCESSUS"] = "FACT";
            var x = new Intercalage(new(piece, "COPIE_CONFORME", "NORMAL", "NORMAL", null, true, false,
                new(origine, false, facture), null, null, new Dictionary<(string Genre, string Valeur), DateTime>(), e.Creation, true), null);
            var lettre = modele.Copie();
            var ordre = await ComposerAsync(geste, [lettre], [new('D', lettre.Cible!.Valeur, "", "", true)], new(), x, default);
            var ids = await DeposerEditionsAsync(geste, e.IdDemande.Value, demande, numeros, ordre, x, default);
            await tx.CommitAsync();
            return ids;
        }

        async Task Sql(string sql, params SqlParameter[] p)
        {
            await using var cmd = new SqlCommand(sql, cn);
            cmd.Parameters.AddRange(p);
            await cmd.ExecuteNonQueryAsync();
        }
        async Task<int> Nombre(string sql)
        {
            await using var cmd = new SqlCommand(sql, cn);
            return Convert.ToInt32(await cmd.ExecuteScalarAsync());
        }
        var ids = await Deposer(Signer);
        var passage = e.Creation.AddMonths(1);
        Exiger(ids.Count == 3 && await Nombre("""
            SELECT COUNT(*) FROM v2.DEMANDE_EDITION WHERE DMNED_PHASE_TRAITEMENT='C' AND DMNED_MODE_ENVOI=64
                AND DMNED_LOT='AMIJUD' AND (SELECT COUNT(*) FROM rec.AnnexeOrdonnance)=2
            """) == 3, "ORDOSIGN V3 : trois éditions liées avant production");
        async Task Refus(string motif)
        {
            var b = await envoi.PasserAsync(passage, default);
            Exiger(b.Recus == 0 && b.Attente.Any(a => a.Contains(motif, StringComparison.OrdinalIgnoreCase))
                && await Nombre("""
                    SELECT (SELECT COUNT(*) FROM dbo.IMP_ENVELOPPE)+(SELECT COUNT(*) FROM dbo.IMP_FICHIER)
                         +(SELECT COUNT(*) FROM v2.LRAR_INFOS WHERE LRARI_ID_ENVELOPPE IS NOT NULL)+(SELECT COUNT(*) FROM v2.DEMANDE_EDITION WHERE DMNED_PHASE_TRAITEMENT='E')
                    """) == 0, $"Pli synthétique refusé ({motif}), aucun fichier remis");
        }
        await Refus("scan judiciaire absent");
        var scan = ScanEssai();
        await Sql("""
            INSERT v2.GED_RIG(GDRG_NUM_DOCUMENT,GDRG_GUID_VIDIGED,GDRG_BASE_VIDIGED,GDRG_EXTENSION,GDRG_DATE_ARCHIVAGE,
                GDRG_NOM_FICHIER,GDRG_FICHIER_PDF,GDRG_DATE_FICHIER_PDF,GDRG_LOGIN_NT_ARCHIVAGE,GDRG_VIDIGED_X)
            VALUES(CONVERT(varchar(40),NEWID()),@guid,'JUDICIAIRE','pdf',@jour,'test.pdf',@pdf,DATEADD(second,1,@jour),'test',0)
            """,new("@guid",piece.Guid),new("@jour",e.Creation),new("@pdf","%PDF-invalide"u8.ToArray()));
        await Refus("PDF illisible");
        await Sql("UPDATE v2.GED_RIG SET GDRG_FICHIER_PDF=@pdf WHERE GDRG_NOM_FICHIER='test.pdf'", new SqlParameter("@pdf", PdfEssaiReda("TRONQUE")));
        await Refus("pagination");
        await Sql("UPDATE v2.GED_RIG SET GDRG_FICHIER_PDF=@pdf WHERE GDRG_NOM_FICHIER='test.pdf'", new SqlParameter("@pdf", scan));
        var pret = await envoi.PasserAsync(e.Creation, default);
        Exiger(pret is { Recus: 0, Attente.Count: 0 }, "Pli synthétique : préparé avant échéance");
        var pdf = new List<byte[]>();
        await using (var lecture = new SqlConnection(connexion))
        {
            await lecture.OpenAsync();
            await using var cmd = new SqlCommand("""
                SELECT e.DMNED_ID_DMNED, g.GDRG_FICHIER_PDF, g.GDRG_NB_PAGE, g.GDRG_NUM_DOCUMENT
                FROM v2.DEMANDE_EDITION e JOIN v2.GED_RIG g ON g.GDRG_NUM_DOCUMENT=e.DMNED_NUM_DOCUMENT_EDITION
                WHERE e.DMNED_PHASE_TRAITEMENT='P' AND g.GDRG_DATE_FICHIER_PDF>g.GDRG_DATE_ARCHIVAGE
                ORDER BY e.DMNED_ID_DMNED
                """, lecture);
            var liens = new HashSet<string>();
            await using var archive = await cmd.ExecuteReaderAsync();
            while (await archive.ReadAsync())
            {
                var contenu = (byte[])archive[1];
                var pages = Plieuse.VerifierPdf(contenu);
                Exiger(archive.GetInt32(0) == ids[pdf.Count] && liens.Add(archive.GetString(3))
                    && pages == archive.GetInt32(2) && pages == (pdf.Count == 1 ? 4 : 1),
                    $"Pli synthétique : archive {pdf.Count+1} rouverte, {pages} page(s)");
                pdf.Add(contenu);
            }
        }
        if (pdf.Count != 3) throw new InvalidDataException("Trois archives attendues.");
        ComparerPdfLrar(LettrePremium, await CourrierLrar.PdfAsync(docV2, default), pdf[0]);
        Exiger(pdf[1].SequenceEqual(scan), "Pli synthétique : quatre pages fictives inchangées");
        var champs = ChampsFacture(MotsPdf(factureV2), false);
        var produits = ChampsFacture(MotsPdf(pdf[2]), false);
        var ecarts = champs.Except(produits).Concat(produits.Except(champs)).Select(c => c.Champ).Distinct();
        Exiger(champs.SequenceEqual(produits), $"Facture 4427124 : {champs.Count} champs hors coupon, écarts [{string.Join(", ", ecarts)}]");
        await Sql($"UPDATE v2.DEMANDE_EDITION SET DMNED_BLOC_ADRESSE_DESTINATAIRE='TEST' WHERE DMNED_ID_DMNED={ids[1]}");
        await Refus("incomplète");
        await Sql($"UPDATE v2.DEMANDE_EDITION SET DMNED_BLOC_ADRESSE_DESTINATAIRE=@adresse WHERE DMNED_ID_DMNED={ids[1]}",
            new SqlParameter("@adresse", e.BlocAdresse));
        await Sql("""
            CREATE TRIGGER v2.RefusRemise ON v2.DEMANDE_EDITION AFTER UPDATE AS
            IF EXISTS (SELECT 1 FROM inserted WHERE DMNED_PHASE_TRAITEMENT='E' AND DMNED_CODE_MAQUETTE='FACT_3_IMP')
                THROW 51005,'Panne au dernier fichier du pli',1;
            """);
        var panne = false;
        try { await envoi.PasserAsync(passage, default); }
        catch (SqlException ex) when (ex.Number == 51005) { panne = true; }
        // Le numéro du pli, celui de sa lettre, est posé avant la mise sous pli (OPE_TABLOT2.cs:740-760) ; seule la remise lui donne son enveloppe.
        Exiger(panne && await Nombre($"""
            SELECT COUNT(*) FROM v2.DEMANDE_EDITION WHERE DMNED_PHASE_TRAITEMENT='P' AND DMNED_NUM_LRAR='EDT{ids[0]:D10}'
             AND NOT EXISTS (SELECT 1 FROM dbo.IMP_ENVELOPPE) AND NOT EXISTS (SELECT 1 FROM dbo.IMP_FICHIER)
             AND NOT EXISTS (SELECT 1 FROM v2.LRAR_INFOS WHERE LRARI_ID_ENVELOPPE IS NOT NULL)
            """) == 3, "Pli synthétique : panne au dernier fichier, trois éditions prêtes, aucune remise");
        await Sql("DROP TRIGGER v2.RefusRemise");
        var avant = await Deposer(Reediter);
        var bilan = await Task.WhenAll(envoi.PasserAsync(passage, default), envoi.PasserAsync(passage, default));
        var apres = await Deposer(Reediter);
        var relance = await envoi.PasserAsync(passage, default);
        Exiger(bilan.Sum(b => b.Recus) == 1 && bilan.All(b => b.Attente.Count == 0) && relance is { Recus: 0, Attente.Count: 0 }
            && await Nombre($"SELECT COUNT(*) FROM v2.DEMANDE_EDITION WHERE DMNED_ID_DMNED IN ({string.Join(",", avant.Concat(apres))}) AND DMNED_LOT IS NULL AND DMNED_NUM_LRAR IS NULL") == 6,
            "Pli synthétique : deux passages concurrents, deux rééditions, relance, une remise");
        await using var remise = new SqlCommand("""
            SELECT f.IFIC_FICHIER_ID, f.IFIC_NUM_ORDRE, f.IFIC_NB_PAGE, f.IFIC_RECTO_VERSO, f.IFIC_FICHIER_PDF,
                   p.IENV_BLOC_ADRESSE, p.IENV_CIP_REF_CLIENT, p.IENV_NUM_DEMANDE
            FROM dbo.IMP_FICHIER f JOIN dbo.IMP_ENVELOPPE p ON p.IENV_ID_IMP_ENVELOPPE=f.IFIC_ID_IMP_ENVELOPPE
            JOIN v2.LRAR_INFOS l ON l.LRARI_ID_ENVELOPPE=p.IENV_ID_IMP_ENVELOPPE
            JOIN v2.DEMANDE_EDITION e ON e.DMNED_ID_DMNED=f.IFIC_FICHIER_ID AND e.DMNED_NUM_LRAR=l.LRARI_NUM_LRAR
            WHERE e.DMNED_PHASE_TRAITEMENT='E' AND l.LRARI_NUM_LRAR=@numero AND l.LRARI_TYPE='CIPREMIUM_LRAR'
              AND p.IENV_NB_PAGES=6 AND p.IENV_NB_FEUILLE=4 AND p.IENV_AJOUTER_FEUILLE_DE_GARDE_ADRESSE=0
              AND p.IENV_CODE_PROSS='ORDOSIGN' AND p.IENV_NOM_FILE_RIG='AMIJUD' AND p.IENV_CODEGREFFE='3801'
              AND (SELECT COUNT(*) FROM dbo.IMP_ENVELOPPE)=1 AND (SELECT COUNT(*) FROM dbo.IMP_FICHIER)=3
              AND (SELECT COUNT(*) FROM v2.LRAR_INFOS)=1 ORDER BY f.IFIC_NUM_ORDRE
            """, cn);
        remise.Parameters.AddWithValue("@numero", $"EDT{ids[0]:D10}");
        await using var pli = await remise.ExecuteReaderAsync();
        for (int i = 0; i < 3; i++)
            Exiger(await pli.ReadAsync() && pli.GetInt32(0) == ids[i] && pli.GetInt32(1) == i && pli.GetInt32(2) == (i == 1 ? 4 : 1)
                && pli.GetBoolean(3) == (i < 2) && ((byte[])pli[4]).SequenceEqual(pdf[i])
                && pli.GetString(5) == $"{ids[0]}#|3801#|{e.Designation.TrimEnd()}|{e.BlocAdresse.TrimEnd()}"
                && pli.GetString(6) == reference && pli.GetString(7) == demande,
                $"Pli synthétique : fichier {i+1}, adresse, référence, ordre, pagination, PDF identique à l'archive");
    }
}
