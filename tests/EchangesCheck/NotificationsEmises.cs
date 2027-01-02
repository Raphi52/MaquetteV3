using System.IO.Compression;
using System.Text;
using System.Xml.Linq;
using Microsoft.Data.SqlClient;
using RigV3.Bancs;
using RigV3.Serveur.Socle.Echanges;

// LES NOTIFICATIONS JUDICIAIRES, LES RÉPONSES ET L'ÉMISSION (lot 15 du plan-9ec7f16d) : suite de « EchangesCheck --notifications ». Les cas réels viennent
// de RIG_DEV et d'EDI_GREFFE_2025, en lecture seule ; le XML émis par la V3 est comparé élément par élément à celui que RIG v2 a envoyé.
internal static partial class BancDemat
{
    private static byte[] ZipReponse(string identifiant, string statut, string greffe = Greffe, string? rejet = null)
    {
        using var m = new MemoryStream();
        using (var zip = new ZipArchive(m, ZipArchiveMode.Create, true))
        {
            void Ecrire(string nom, byte[] o) { using var s = zip.CreateEntry(nom).Open(); s.Write(o); }
            Ecrire("reponse.xml", Encoding.UTF8.GetBytes(new XElement("NI_ARREP", new XElement("version", "V2013.01"), new XElement("dateHeureGenerationXml", "2026-02-10T10:11:12"), new XElement("notification",
                new XElement("identificationNotification", new XElement("codeGreffeEmetteur", greffe), new XElement("identifiant", identifiant), new XElement("codeGreffeDestinataire", "6901")),
                new XElement("statutNotification", statut), rejet is null ? null : new XElement("LibelleRejet", rejet),
                new XElement("documentJoint", new XElement("typeDocument", "KB"), new XElement("nomFichier", "k.pdf")))).ToString()));
            Ecrire("k.pdf", Pdf("k.pdf"));
        }
        return m.ToArray();
    }

    private static async Task ImporterAsync(string cn, string table, string filtre)
    {
        await Sql(cn, $"DELETE FROM {LiensDuJeu.CibleDe("v2." + table)} WHERE {filtre}");
        // L'inscription, la procedure, la facture (et leur client) et l'encaissement d'une notification reelle viennent apres elle, ou pas du tout.
        await Sql(cn, "DECLARE @s nvarchar(max) = (SELECT STRING_AGG(CONVERT(nvarchar(max), N'ALTER TABLE ' + QUOTENAME(SCHEMA_NAME(schema_id)) + N'.' + QUOTENAME(name) + N' NOCHECK CONSTRAINT ALL'), N';') FROM sys.tables WHERE schema_id IN (SCHEMA_ID('edi'), SCHEMA_ID('pcol'), SCHEMA_ID('fac'), SCHEMA_ID('rcs'))); EXEC (@s);");
        await CopierLignes(RigDev, cn, "dbo." + table, filtre, "v2." + table);
    }

    /// <summary>L'inscription d'une notification émise par RIG v2, telle que la reprise la donne à la V3 : action, chrono, dossier, inscrit, adresses.</summary>
    private static async Task InscriptionReelleAsync(string cn, int action)
    {
        var a = (await Lignes(RigDev, $"""
            SELECT a.ACTRC_ID_DSRCS dossier, a.ACTRC_ID_PSSCF passage, i.INSRC_ID_INSRC inscription, i.INSRC_NUM_CHRONO chrono, i.INSRC_DATE_FORMALITE le, d.DSSRC_NUM_GESTION gestion, d.DSSRC_SIREN siren, RTRIM(d.DSSRC_TYPE_RCS) type
            FROM dbo.ACTION_RCS a JOIN dbo.DOSSIER_RCS d ON d.DSSRC_ID_DSRCS = a.ACTRC_ID_DSRCS LEFT JOIN dbo.INSCRIPTION_RCS i ON i.INSRC_ID_INSRC = a.ACTRC_ID_INSRC WHERE a.ACTRC_ID_ACTRC = {action}
            """)).Single();
        var pp = (await Lignes(RigDev, $"SELECT * FROM dbo.INSCRIT_PP WHERE INSPP_ID_DSRCS = {a["dossier"]}")).FirstOrDefault();
        await Sql(cn, """
            ALTER TABLE edi.NotificationGreffe NOCHECK CONSTRAINT ALL; ALTER TABLE rcs.Action NOCHECK CONSTRAINT ALL; ALTER TABLE rcs.InscriptionRegistre NOCHECK CONSTRAINT ALL; ALTER TABLE rcs.Dossier NOCHECK CONSTRAINT ALL; ALTER TABLE rcs.Adresse NOCHECK CONSTRAINT ALL;
            DECLARE @identite int = NULL;
            IF @patronyme IS NOT NULL
            BEGIN
                INSERT INTO rcs.Personne (Nature) VALUES (N'Physique');
                INSERT INTO rcs.Identite (IdPersonne, Patronyme) VALUES (SCOPE_IDENTITY(), @patronyme);
                SET @identite = SCOPE_IDENTITY();
            END
            DELETE FROM rcs.Action WHERE Id = @action;
            DELETE FROM rcs.InscriptionRegistre WHERE Id = @inscription;
            UPDATE rcs.Dossier SET NumeroGestion = CONCAT('Z', Id) WHERE NumeroGestion = @gestion AND Id <> @dossier;
            IF NOT EXISTS (SELECT 1 FROM rcs.Dossier WHERE Id = @dossier)
            BEGIN
                SET IDENTITY_INSERT rcs.Dossier ON;
                INSERT INTO rcs.Dossier (Id, IdIdentite, TypeRcs, NumeroGestion, Siren, DateImmatriculation, MotifImmatriculation, ModifieLe, EtatDossier) VALUES (@dossier, @identite, @type, @gestion, @siren, '20250101', '1', '20250101', '1');
                SET IDENTITY_INSERT rcs.Dossier OFF;
            END
            IF @inscription IS NOT NULL
            BEGIN
                SET IDENTITY_INSERT rcs.InscriptionRegistre ON;
                INSERT INTO rcs.InscriptionRegistre (Id, NumeroChrono, TypeInscription, DateFormalite) VALUES (@inscription, @chrono, 'MODIF', @le);
                SET IDENTITY_INSERT rcs.InscriptionRegistre OFF;
            END
            SET IDENTITY_INSERT rcs.Action ON;
            INSERT INTO rcs.Action (Id, IdDossier, IdInscriptionRegistre, IdPassageCfe, CodeProcessus, EtatAction) VALUES (@action, @dossier, @inscription, @passage, 'MY', '1');
            SET IDENTITY_INSERT rcs.Action OFF;
            """, ("@action", action), ("@dossier", a["dossier"]), ("@inscription", a["inscription"]), ("@passage", a["passage"]), ("@chrono", a["chrono"]?.ToString()?.Trim()), ("@le", a["le"]),
            ("@gestion", a["gestion"]!.ToString()!.Trim()), ("@siren", a["siren"]?.ToString()?.Trim()), ("@type", a["type"]), ("@patronyme", pp?["INSPP_PATRONYME"]?.ToString()?.Trim()));
        await Sql(cn, $"ALTER TABLE rcs.Etablissement NOCHECK CONSTRAINT ALL; DELETE FROM rcs.Etablissement WHERE IdDossier = {a["dossier"]}");
        foreach (var e in await Lignes(RigDev, $"SELECT ETBLS_NUM_ORDRE ordre, RTRIM(ETBLS_TYPE_ADRESSE) type, ETBLS_ID_ADRBS adresse, ETBLS_SUPPRIME supprime, RTRIM(ETBLS_CODE_GREFFE) greffe FROM dbo.ETABLISSEMENT WHERE ETBLS_ID_DSRCS = {a["dossier"]} ORDER BY ETBLS_ID_ETBLS"))
            await Sql(cn, "INSERT INTO rcs.Etablissement (IdDossier, Ordre, TypeAdresse, IdAdresse, EstSupprime, CodeGreffe) VALUES (@d, @o, @t, @a, @s, @g)",
                ("@d", a["dossier"]), ("@o", e["ordre"]), ("@t", e["type"]), ("@a", e["adresse"]), ("@s", e["supprime"]), ("@g", e["greffe"]));
        var pm = (await Lignes(RigDev, $"SELECT * FROM dbo.INSCRIT_PM WHERE INSPM_ID_DSRCS = {a["dossier"]}")).FirstOrDefault();
        await PoserInscritAsync(cn, a["dossier"]!, pm?["INSPM_DENOMINATION_USAGE"], pm?["INSPM_SIGLE"], pm?["INSPM_FORME_JURIDIQUE_UTI"], pp?["INSPP_PATRONYME"], pp?["INSPP_PRENOMS_ETAT_CIVIL"],
            pp?["INSPP_PRENOM_USAGE"], pp?["INSPP_NOM_USAGE"], pp?["INSPP_PSEUDONYME"]);
        await AdressesAsync(cn, $"SELECT ETBLS_ID_ADRBS id FROM dbo.ETABLISSEMENT WHERE ETBLS_ID_DSRCS = {a["dossier"]}");
    }

    private static async Task AdressesAsync(string cn, string sql)
    {
        foreach (var l in await Lignes(RigDev, $"SELECT * FROM dbo.ADRESSE_BASE WHERE ADRBS_ID_ADRBS IN ({sql.Replace(" id FROM", " FROM")})"))
            await Sql(cn, """
                DELETE FROM rcs.Adresse WHERE Id = @id;
                SET IDENTITY_INSERT rcs.Adresse ON;
                INSERT INTO rcs.Adresse (Id, NumeroVoie, ComplementNumero, TypeVoie, NomVoie, CodePostal, Localite, Pays, PreAdresse, SuiteAdresse, BoitePostale, Cedex, CodeInsee)
                VALUES (@id, @num, @comp, @type, @nom, @cp, @loc, @pays, @pre, @suite, @bp, @cedex, @insee);
                SET IDENTITY_INSERT rcs.Adresse OFF;
                """, ("@id", l["ADRBS_ID_ADRBS"]), ("@num", l["ADRBS_NUM_VOIE"]), ("@comp", l["ADRBS_COMPLEMENT_NO"]), ("@type", l["ADRBS_TYPE_VOIE"]), ("@nom", l["ADRBS_NOM_VOIE"]), ("@cp", l["ADRBS_CODE_POSTAL"]),
                ("@loc", l["ADRBS_LOCALITE_POSTALE"]), ("@pays", l["ADRBS_PAYS"]), ("@pre", l["ADRBS_PRE_ADRESSE"]), ("@suite", l["ADRBS_SUITE_ADRESSE"]), ("@bp", l["ADRBS_BOITE_POSTALE"]), ("@cedex", l["ADRBS_CEDEX"]), ("@insee", l["ADRBS_CODE_INSEE"]));
    }

    private static Task EmettreAsync(string edi, int flux, string codeEdi, int rig) => Sql(edi, """
        IF NOT EXISTS (SELECT 1 FROM edi.FluxSortant WHERE Id = @f)
        BEGIN
            SET IDENTITY_INSERT edi.FluxSortant ON;
            INSERT INTO edi.FluxSortant (Id, CodeEdi, CodeGreffe, Etat, Type, RigId, CreeLe) VALUES (@f, @e, '3801', 2, 'XML', @r, '20260101');
            SET IDENTITY_INSERT edi.FluxSortant OFF;
        END
        """, ("@f", flux), ("@e", codeEdi), ("@r", rig));

    /// <summary>Le jeu fabriqué : préparer, attendre une pièce, ne pas recommencer, recevoir la réponse de l'autre greffe.</summary>
    private static async Task EmissionAsync(string cn, string edi, SqlConnection commune, SqlConnection greffe, Func<string, byte[], string?, Task<string>> jouer, Action<bool, string> exiger)
    {
        var sortie = Directory.CreateTempSubdirectory("Notifications-").FullName;
        async Task<string> Preparer() => string.Join(" ", await NotificationsEmises.PreparerAsync(greffe, commune, async ct => { var c = new SqlConnection(edi); await c.OpenAsync(ct); return c; }, Greffe,
            new("0007", "0031"), sortie, 0, () => new DateTime(2026, 2, 10, 9, 8, 7), default, _ => Task.FromResult<byte[]?>(Pdf("kbis"))));
        exiger(await Preparer() == "" && Directory.GetFiles(sortie).Length == 0, "émission : rien « à envoyer », rien de préparé");
        // La structure recopiée n'a pas les valeurs par défaut de RIG v2 : les cases à cocher du jeu fabriqué valent 0.
        await Sql(cn, """
            DECLARE @sql nvarchar(max) = N'';
            SELECT @sql += N'ALTER TABLE ' + OBJECT_SCHEMA_NAME(c.object_id) + N'.' + OBJECT_NAME(c.object_id) + N' ADD DEFAULT 0 FOR [' + c.name + N'];' FROM sys.columns c
            WHERE c.object_id IN (OBJECT_ID('jeu.DemandeEditionV2'), OBJECT_ID('v2.GED_RIG')) AND c.is_nullable = 0 AND c.is_identity = 0 AND c.default_object_id = 0 AND TYPE_NAME(c.system_type_id) IN ('bit', 'int', 'smallint', 'tinyint');
            EXEC (@sql);
            """);
        await PoserInscritAsync(cn, (await Scalaire(cn, "SELECT TOP (1) Id FROM rcs.Dossier WHERE Siren = '123456789'"))!, "ESSAI");
        await Sql(cn, """
            ALTER TABLE rcs.Action NOCHECK CONSTRAINT ALL; ALTER TABLE rcs.InscriptionRegistre NOCHECK CONSTRAINT ALL; ALTER TABLE rcs.Adresse NOCHECK CONSTRAINT ALL;
            DECLARE @d int = (SELECT TOP (1) Id FROM rcs.Dossier WHERE Siren = '123456789'), @dmnd int = (SELECT TOP (1) DMND_ID_DMND FROM jeu.DemandeV2 WHERE DMND_CODE_PROSS = 'RY');
            SET IDENTITY_INSERT rcs.Adresse ON; INSERT INTO rcs.Adresse (Id, NumeroVoie, ComplementNumero, NomVoie, Localite, CodePostal, CodeInsee) VALUES (990001, '4', 'bis', 'DU TEST', 'GRENOBLE', '38000', '38185'); SET IDENTITY_INSERT rcs.Adresse OFF;
            ALTER TABLE rcs.Etablissement NOCHECK CONSTRAINT ALL; INSERT INTO rcs.Etablissement (IdDossier, TypeAdresse, IdAdresse, Ordre) VALUES (@d, 'SPM', 990001, 1);
            SET IDENTITY_INSERT rcs.InscriptionRegistre ON; INSERT INTO rcs.InscriptionRegistre (Id, NumeroChrono, TypeInscription, DateFormalite) VALUES (990001, '4242', 'MODIF', '20260209'); SET IDENTITY_INSERT rcs.InscriptionRegistre OFF;
            SET IDENTITY_INSERT rcs.PassageCfe ON; INSERT INTO rcs.PassageCfe (Id, CentreFormalites) VALUES (77, 'G'); SET IDENTITY_INSERT rcs.PassageCfe OFF;
            SET IDENTITY_INSERT rcs.Action ON; INSERT INTO rcs.Action (Id, IdDossier, IdInscriptionRegistre, IdPassageCfe, CodeProcessus, EtatAction) VALUES (990001, @d, 990001, 77, 'MB1B1', '1'); SET IDENTITY_INSERT rcs.Action OFF;
            UPDATE jeu.Demande SET IdAction = 990001 WHERE Id = @dmnd;
            INSERT INTO v2.NOTIFICATION_RCS_XML (NTFXML_ID_NTFXML, NTFXML_ID_ACTRC, NTFXML_CODE_GREFFE, NTFXML_TYPE_DESTINATAIRE, NTFXML_ETAT_TRAITMENT, NTFXML_DATE_GENERATION, NTFXML_TEXTE_MENTION, NTFXML_TYPE_NOTIFICATION) VALUES (990001, 990001, '9101', 'ASI', '2', '20260209', 'mention', 'TSS');
            INSERT INTO v2.TYPE_NOTIFICATION_RCS_XML (TYPNXL_ID_NTFXML, TYPNXL_TYPE_NOTIFICATION_EDI, TYPNXL_DATE_EFFET, TYPNXL_SORT_ACTIVITE) VALUES (990001, 'TSS', '20260201', 'R');
            """);
        exiger((await Preparer()).Contains("lettre") && Directory.GetFiles(sortie).Length == 0 && (int)(await Scalaire(edi, "SELECT COUNT(*) FROM edi.FluxSortant"))! == 0, "émission : sans sa lettre, la notification attend et le dit");
        await Sql(cn, """
            INSERT INTO v2.GED_RIG (GDRG_NUM_DOCUMENT, GDRG_NOM_FICHIER, GDRG_EXTENSION, GDRG_FICHIER, GDRG_LOGIN_NT_ARCHIVAGE, GDRG_DATE_ARCHIVAGE) VALUES ('lettre', 'l.pdf', 'pdf', @pdf, 'essai', '20260209');
            INSERT INTO jeu.DemandeEditionV2 (DMNED_ID_DMND, DMNED_CODE_MAQUETTE, DMNED_NUM_DOCUMENT_EDITION, DMNED_MEDIA, DMNED_ETAT_EMISSION, DMNED_PHASE_TRAITEMENT, DMNED_UTILISATEUR, DMNED_TYPE_GENERATION, DMNED_INTERLOCUTEUR, DMNED_LIBELLE_DOCUMENT)
                SELECT DMND_ID_DMND, 'ANOTIF_1_IMP', 'lettre', '', '', 'E', '', '', '', 'Notification' FROM jeu.DemandeV2 WHERE DMND_ID_ACTRC = 990001;
            -- Une notification saisie à la main vise une formalité ancienne : la première demande de l'inscription n'a pas la lettre, celle que la notification nomme l'a (lot 32 du plan-30d57fd7).
            INSERT INTO jeu.Demande (Id, NumeroDemande, Etat, CodeFonction, CreeLe, EstEnCours, IdAction) VALUES (990032, 'D0000000032', 'V', 'MB1', '20260101', 0, 990001);
            UPDATE edi.NotificationGreffe SET IdDemande = (SELECT TOP (1) DMND_ID_DMND FROM jeu.DemandeV2 WHERE DMND_CODE_PROSS = 'RY' AND DMND_ID_ACTRC = 990001) WHERE Identifiant = 990001;
            """, ("@pdf", Pdf("lettre")));
        var erreur = await Preparer();
        var zips = Directory.GetFiles(sortie);
        exiger(erreur == "" && zips.Length == 1 && Path.GetFileName(zips[0]) == "C0007A0031L000001D20260210H090807TNOTIFPNIGD.zip", "émission : un seul zip, au nom Extelia de RIG v2 " + erreur + string.Join(" ", zips.Select(Path.GetFileName)));
        using (var zip = ZipFile.OpenRead(zips[0]))
        {
            var x = XElement.Load(zip.Entries.Single(e => e.Name.EndsWith(".xml")).Open());
            exiger(zip.Entries.Count == 3 && x.Descendants("nomFichier").All(n => zip.GetEntry(n.Value) is not null) && x.Descendants("codeGreffeDestinataire").Single().Value == "7801"
                && x.Descendants("complementNumeroVoie").Single().Value == "B", "le zip porte le XML, le Kbis et la lettre qu'il nomme ; Évry à son code d'échange");
        }
        exiger(await Preparer() == "" && Directory.GetFiles(sortie).Length == 1 && (string)(await Scalaire(cn, "SELECT RTRIM(NTFXML_ETAT_TRAITMENT) FROM v2.NOTIFICATION_RCS_XML"))! == "2",
            "émission : pas de second zip, et la ligne reste « à envoyer » tant que rien n'est parti");
        var flux = (await Scalaire(edi, "SELECT Id FROM edi.FluxSortant"))!.ToString()!;
        exiger(await jouer("inconnue.zip", ZipReponse("987654", "T"), NotificationsReponses.Reception) == "" && (int)(await Scalaire(edi, "SELECT COUNT(*) FROM edi.FluxEntrant WHERE CodeEdi LIKE '%REP%' AND Etat = 7"))! == 1,
            "réponse à une notification que la V3 n'a pas émise : gardée en erreur");
        var refusee = await jouer("refus.zip", ZipReponse(flux, "R", rejet: "dossier clos"), NotificationsReponses.Reception);
        exiger(refusee == ""
            && (int)(await Scalaire(cn, "SELECT COUNT(*) FROM v2.NOTIFICATION_RCS_XML WHERE NTFXML_ETAT_TRAITMENT = '5' AND NTFXML_LIBELLE_REJET = 'dossier clos' AND NTFXML_ID_ENCMT = -1"))! == 1
            && (int)(await Scalaire(cn, "SELECT COUNT(*) FROM jeu.ReponseNotificationRecueV2 c JOIN jeu.FichierReponseV2 f ON f.DTCTFIC_ID_DMTCT = c.DMTCT_ID_DMTCT WHERE c.DMTCT_ID_PSSCF = 77 AND c.DMTCT_ARCHIVAGE_ETAT = '1'"))! == 1,
            "réponse « refusée » : la notification le porte, avec le motif, sans encaissement ; sa pièce est rangée " + refusee);
        await Sql(edi, "UPDATE edi.FluxEntrant SET Etat = 1 WHERE CodeEdi = 'NOTIFICATIONS_REPRCS' AND Etat = 2");
        await NotificationsGreffes.IntegrerAsync(commune, greffe, Greffe, sortie, new(), default);
        exiger((int)(await Scalaire(cn, "SELECT COUNT(*) FROM jeu.ReponseNotificationRecueV2"))! == 1, "coupure entre les deux bases : la réponse n'est pas rangée deux fois");
        // Notre réponse à une notification reçue.
        await Sql(cn, "UPDATE jeu.NotificationRecueV2 SET DMTNTF_ETAT_TRAITEMENT = '2', DMTNTF_MOTIF_REJET = 'illisible' WHERE DMTNTF_ID_DMND = (SELECT DMND_ID_DMND FROM jeu.DemandeV2 WHERE DMND_ID_ACTRC = 990001); UPDATE jeu.DemandeV2 SET DMND_ETAT_DEMANDE = 'O' WHERE DMND_ID_ACTRC = 990001");
        erreur = await Preparer();
        var rep = Directory.GetFiles(sortie, "*TARREPPNIGD.zip");
        exiger(erreur == "" && rep.Length == 1, "notre réponse : un zip de réponse " + erreur);
        if (rep.Length == 1)
        {
            using var zip = ZipFile.OpenRead(rep[0]);
            var x = XElement.Load(zip.Entries.Single(e => e.Name.EndsWith(".xml")).Open());
            exiger(x.Name == "NI_ARREP" && x.Descendants("statutNotification").Single().Value == "R" && x.Descendants("LibelleRejet").Single().Value == "illisible" && x.Descendants("codeGreffeEmetteur").Single().Value == "7801",
                "notre réponse « refusée » : statut, motif, greffe d'origine");
        }
        Directory.Delete(sortie, true);
    }

    private static XDocument Lue(object x) => XDocument.Load(new MemoryStream((byte[])x));

    private static async Task JudiciairesReellesAsync(string cn, string edi, SqlConnection greffe, Func<string, byte[], string?, Task<string>> jouer, Action<bool, string> exiger)
    {
        var cas = await Lignes(EdiDev, "SELECT FLUENT_ID_FLUENT id, FLUENT_RIG_ID rig, FLUENT_REFERENCE r, FLUENT_FLUX x FROM dbo.FLUX_ENTRANT WHERE FLUENT_CODE_EDI='NOTIFICATIONS_JUD' AND FLUENT_CODE_GREFFE='3801' AND FLUENT_FLUX IS NOT NULL AND FLUENT_ETAT=2 ORDER BY FLUENT_ID_FLUENT");
        var ecarts = 0;
        foreach (var c in cas)
        {
            var v2 = (await Lignes(RigDev, $"SELECT * FROM dbo.DEMAT_NOTIF WHERE DMTNTF_ID_DMTNTF = {c["rig"]}")).Single();
            await Sql(cn, "UPDATE rcs.Dossier SET DateRadiation = '20260101' WHERE DateRadiation IS NULL");
            if (v2["DMTNTF_NUM_GESTION"] is string gestion)
                await Sql(cn, "UPDATE rcs.Dossier SET DateRadiation = NULL WHERE NumeroGestion = @g; IF @@ROWCOUNT = 0 INSERT INTO rcs.Dossier (TypeRcs, NumeroGestion, Siren, DateImmatriculation, MotifImmatriculation, ModifieLe, EtatDossier) VALUES ('B2', @g, @s, '20200101', '1', '20250101', '1')", ("@g", gestion.Trim()), ("@s", v2["DMTNTF_SIREN"]));
            var refus = await jouer($"jud-{c["id"]}.zip", ZipNotifications([.. Lue(c["x"]!).Root!.Elements("notification")]), null);
            var v3 = (await Lignes(cn, "SELECT TOP (1) * FROM jeu.NotificationRecueV2 ORDER BY DMTNTF_ID_DMTNTF DESC")).Single();
            var reference = (string)(await Scalaire(edi, "SELECT TOP (1) Reference FROM edi.FluxEntrant WHERE CodeEdi='NOTIFICATIONS_JUD' ORDER BY Id DESC"))!;
            static string? Net(object? v) => v?.ToString()?.ReplaceLineEndings("\n").Trim() is { Length: > 0 } t ? t : null;
            static string SansGed(string r) => string.Join(" / ", r.Split(" / ").Where(p => !p.StartsWith("VIDIGED")));
            var champs = new[] { "DMTNTF_CODE_IDENTIFIANT", "DMTNTF_SIREN", "DMTNTF_NUM_GESTION", "DMTNTF_CODE_GREFFE_EMETTEUR", "DMTNTF_IDENTIFIANT", "DMTNTF_REFERENCE_FORMALITE", "DMTNTF_TYPE_NOTIF", "DMTNTF_TEXTE_MENTION" }.Where(k => Net(v2[k]) != Net(v3[k])).ToList();
            if (refus != "") champs.Add(refus);
            if (SansGed((string)c["r"]!) != SansGed(reference)) champs.Add("référence");
            if (champs.Count > 0) { ecarts++; Console.WriteLine($"  écart judiciaire {c["rig"]} : {string.Join(", ", champs)}"); }
        }
        exiger(cas.Count > 0 && ecarts <= cas.Count / 10, $"notifications judiciaires réelles : {cas.Count - ecarts}/{cas.Count} comme RIG v2");
    }

    private static async Task ReponsesReellesAsync(string cn, string edi, Func<string, byte[], string?, Task<string>> jouer, Action<bool, string> exiger)
    {
        var cas = await Lignes(EdiDev, """
            SELECT e.FLUENT_ID_FLUENT id, e.FLUENT_RIG_ID rig, e.FLUENT_ID_FLUSOR emis, e.FLUENT_CODE_EDI edi, e.FLUENT_REFERENCE r, e.FLUENT_FLUX x, s.FLUSOR_RIG_ID notif FROM dbo.FLUX_ENTRANT e JOIN dbo.FLUX_SORTANT s ON s.FLUSOR_ID_FLUSOR = e.FLUENT_ID_FLUSOR
            WHERE e.FLUENT_CODE_EDI IN ('NOTIFICATIONS_REPRCS', 'NOTIFICATIONS_REPJUD') AND e.FLUENT_CODE_GREFFE='3801' AND e.FLUENT_FLUX IS NOT NULL AND e.FLUENT_ETAT=2 ORDER BY e.FLUENT_ID_FLUENT
            """);
        var ecarts = 0;
        foreach (var c in cas)
        {
            var (jud, notif) = ((string)c["edi"]! == "NOTIFICATIONS_REPJUD", Convert.ToInt32(c["notif"]));
            var (table, prefixe) = jud ? ("NOTIFICATION_JUD_XML", "NTFJUDXML") : ("NOTIFICATION_RCS_XML", "NTFXML");
            await ImporterAsync(cn, table, $"{prefixe}_ID_{prefixe} = {notif}");
            var v2 = (await Lignes(cn, $"SELECT * FROM v2.{table} WHERE {prefixe}_ID_{prefixe} = {notif}")).Single();
            await Sql(cn, $"UPDATE v2.{table} SET {prefixe}_ETAT_TRAITMENT = '3', {prefixe}_DATE_TRAITEMENT = NULL WHERE {prefixe}_ID_{prefixe} = {notif}");
            if (jud) await ImporterAsync(cn, "PROCEDURE_COLLECTIVE", $"PRCLL_ID_PRCLL = {v2["NTFJUDXML_ID_PRCLL"]}");
            else await InscriptionReelleAsync(cn, Convert.ToInt32(v2["NTFXML_ID_ACTRC"]));
            await EmettreAsync(edi, Convert.ToInt32(c["emis"]), jud ? "NOTIFICATIONS_JUD" : "NOTIFICATIONS_RCS", notif);
            using var m = new MemoryStream();
            using (var zip = new ZipArchive(m, ZipArchiveMode.Create, true))
            {
                void Ecrire(string nom, byte[] o) { using var s = zip.CreateEntry(nom).Open(); s.Write(o); }
                Ecrire("reponse.xml", (byte[])c["x"]!);
                foreach (var nom in Lue(c["x"]!).Descendants("nomFichier").Select(e => e.Value).Distinct()) Ecrire(nom, Pdf(nom));
            }
            var refus = await jouer($"rep-{c["id"]}.zip", m.ToArray(), NotificationsReponses.Reception);
            var v3 = (await Lignes(cn, $"SELECT * FROM v2.{table} WHERE {prefixe}_ID_{prefixe} = {notif}")).Single();
            var reference = await Scalaire(edi, $"SELECT TOP (1) Reference FROM edi.FluxEntrant WHERE CodeEdi='{c["edi"]}' ORDER BY Id DESC") as string;
            // Une notification peut avoir été validée puis clôturée (10) depuis ; l'état d'arrivée est celui que dit la réponse.
            var champs = new List<string>();
            if (refus != "") champs.Add(refus);
            if (!Equals(v2[prefixe + "_DATE_TRAITEMENT"], v3[prefixe + "_DATE_TRAITEMENT"])) champs.Add("date de traitement");
            if (v2[prefixe + "_ETAT_TRAITMENT"]?.ToString()?.Trim() is not "10" and var etat && etat != v3[prefixe + "_ETAT_TRAITMENT"]?.ToString()?.Trim()) champs.Add("état");
            if (((string)c["r"]!).Trim() != reference?.Trim()) champs.Add("référence");
            if (champs.Count > 0) { ecarts++; Console.WriteLine($"  écart réponse {c["id"]} ({c["edi"]}) : {string.Join(", ", champs)}"); }
        }
        exiger(cas.Count > 0 && ecarts <= cas.Count / 10, $"réponses réelles des autres greffes : {cas.Count - ecarts}/{cas.Count} comme RIG v2");
    }

    private static async Task EmisesReellesAsync(string cn, string edi, SqlConnection commune, SqlConnection greffe, Action<bool, string> exiger)
    {
        // Les nomenclatures du XML : code Infogreffe du pays et de la forme juridique.
        await Sql(cn, "ALTER TABLE rcs.Demande NOCHECK CONSTRAINT ALL; ALTER TABLE rcs.DemandeObjet NOCHECK CONSTRAINT ALL");
        var cas = await Lignes(EdiDev, """
            SELECT FLUSOR_ID_FLUSOR id, FLUSOR_CODE_EDI edi, FLUSOR_RIG_ID rig, FLUSOR_REFERENCE r, FLUSOR_FLUX x FROM dbo.FLUX_SORTANT
            WHERE FLUSOR_CODE_EDI IN ('NOTIFICATIONS_RCS', 'NOTIFICATIONS_REPRCS') AND FLUSOR_CODE_GREFFE='3801' AND FLUSOR_ID_FLUSOR > 181000000 AND FLUSOR_FLUX IS NOT NULL ORDER BY FLUSOR_ID_FLUSOR
            """);
        var ecarts = 0;
        foreach (var c in cas)
        {
            var (rig, reponse) = (Convert.ToInt32(c["rig"]), (string)c["edi"]! == "NOTIFICATIONS_REPRCS");
            var attendu = Lue(c["x"]!).Root!;
            var pieces = attendu.Descendants("documentJoint").Select(d => (d.Element("typeDocument")!.Value, d.Element("nomFichier")!.Value)).ToList();
            XElement obtenu; ParametresV2 reference;
            if (reponse)
            {
                await ImporterAsync(cn, "DEMAT_NOTIF", $"DMTNTF_ID_DMTNTF = {rig}");
                var demande = (await Lignes(RigDev, $"SELECT d.DMND_ID_DMND id, RTRIM(d.DMND_NUM_DEMANDE) num FROM dbo.DEMAT_NOTIF n JOIN dbo.DEMANDE d ON d.DMND_ID_DMND = n.DMTNTF_ID_DMND WHERE n.DMTNTF_ID_DMTNTF = {rig}")).Single();
                await ImporterAsync(cn, "DEMANDE", $"DMND_ID_DMND = {demande["id"]}");
                await ImporterAsync(cn, "FACTURE", $"FACTU_NUM_DEMANDE = '{demande["num"]}'");
                await Sql(edi, "DELETE p FROM edi.PieceJointeEntrant p JOIN edi.FluxEntrant f ON f.Id = p.IdFlux WHERE f.CodeEdi = 'NOTIFICATIONS_RCS' AND f.RigId = @r; DELETE FROM edi.FluxEntrant WHERE CodeEdi = 'NOTIFICATIONS_RCS' AND RigId = @r; INSERT INTO edi.FluxEntrant (CodeEdi, CodeGreffe, Etat, RigId, CreeLe, Flux) VALUES ('NOTIFICATIONS_RCS', '3801', 2, @r, '20260101', @x)",
                    ("@r", rig), ("@x", await Scalaire(EdiDev, $"SELECT TOP (1) FLUENT_FLUX FROM dbo.FLUX_ENTRANT WHERE FLUENT_CODE_EDI='NOTIFICATIONS_RCS' AND FLUENT_CODE_GREFFE='3801' AND FLUENT_RIG_ID = {rig}")));
                (obtenu, reference) = await NotificationsEmises.ReponseAsync(greffe, commune, null, Greffe, rig, attendu.Descendants("statutNotification").Single().Value == "R", pieces, default);
            }
            else
            {
                await ImporterAsync(cn, "NOTIFICATION_RCS_XML", $"NTFXML_ID_NTFXML = {rig}");
                var n = (await Lignes(RigDev, $"SELECT NTFXML_ID_ACTRC a, NTFXML_ID_NTXMDT m, NTFXML_ID_NTXDT d FROM dbo.NOTIFICATION_RCS_XML WHERE NTFXML_ID_NTFXML = {rig}")).Single();
                await InscriptionReelleAsync(cn, Convert.ToInt32(n["a"]));
                await ImporterAsync(cn, "TYPE_NOTIFICATION_RCS_XML", $"TYPNXL_ID_NTFXML = {rig}");
                await ImporterAsync(cn, "DEMANDE", $"DMND_ID_ACTRC = {n["a"]}");
                await AdressesAsync(cn, $"SELECT TYPNXL_ID_ADRBS_ETAB_ORIGINE FROM dbo.TYPE_NOTIFICATION_RCS_XML WHERE TYPNXL_ID_NTFXML = {rig} UNION SELECT NTXMDT_ID_ADRBS FROM dbo.NOTIFICATION_RCS_XML_MANDATAIRE WHERE NTXMDT_ID_NTXMDT = {n["m"] ?? 0}");
                // Son mandataire et sa description, que l'import fond dans sa ligne.
                var m = (await Lignes(RigDev, $"SELECT * FROM dbo.NOTIFICATION_RCS_XML_MANDATAIRE WHERE NTXMDT_ID_NTXMDT = {n["m"] ?? 0}")).FirstOrDefault();
                await Sql(cn, "UPDATE edi.NotificationGreffe SET Commentaire = @c, Mandataire = @m, CiviliteMandataire = @ci, NomMandataire = @nom, PrenomMandataire = @pre, IdAdresseMandataire = @adr, DestinatairePaiement = @pai WHERE Domaine = N'Rcs' AND Identifiant = @id",
                    ("@c", await Scalaire(RigDev, $"SELECT NTXDT_DESCRIPTIF FROM dbo.NOTIFICATION_RCS_XML_DETAIL WHERE NTXDT_ID_NTXDT = {n["d"] ?? 0}")), ("@id", rig), ("@m", m?["NTXMDT_NOM_MANDATAIRE"]), ("@ci", m?["NTXMDT_CIVILITE"]), ("@nom", m?["NTXMDT_NOM"]),
                    ("@pre", m?["NTXMDT_PRENOM"]), ("@adr", m?["NTXMDT_ID_ADRBS"]), ("@pai", m?["NTXMDT_DESTINATAIRE_PAIEMENT"]));
                (obtenu, reference) = await NotificationsEmises.NotificationAsync(greffe, Greffe, rig, Convert.ToInt32(c["id"]), pieces, default);
            }
            var entier = NotificationsEmises.Enveloppe(attendu.Name.LocalName, new("0007", "0031"), DateTime.Parse(attendu.Element("dateHeureGenerationXml")!.Value), obtenu);
            // Chaque feuille dans l'ordre : chemin et valeur. Le nom de l'élément seul est écrit, jamais la valeur (données de personnes).
            static List<(string Chemin, string Valeur)> Feuilles(XElement e) => [.. e.DescendantsAndSelf().Where(x => !x.HasElements).Select(x => (string.Join("/", x.AncestorsAndSelf().Reverse().Skip(1).Select(a => a.Name.LocalName)), x.Value.ReplaceLineEndings("\n").Trim()))];
            var (a1, b1) = (Feuilles(attendu), Feuilles(entier));
            var champs = a1.Except(b1).Select(x => "RIG v2 seul " + x.Chemin).Concat(b1.Except(a1).Select(x => "V3 seule " + x.Chemin)).Distinct().ToList();
            if (champs.Count == 0 && !a1.SequenceEqual(b1)) champs.Add("ordre des éléments");
            var temoin = new ParametresV2((string)c["r"]!);
            champs.AddRange(new[] { "GreffeDesti", "Statut", "IdGroupNotif", "Deno", "NumGestion", "Siren", "NumForma" }.Where(k => (temoin.Lire(k) ?? "").Trim() != (reference.Lire(k) ?? "").Trim()).Select(k => "réf. " + k));
            if (champs.Count > 0) { ecarts++; Console.WriteLine($"  écart {(reponse ? "réponse émise" : "notification émise")} {c["id"]} : {string.Join(", ", champs)}"); }
        }
        exiger(cas.Count > 0 && ecarts <= cas.Count / 10, $"notifications et réponses émises : {cas.Count - ecarts}/{cas.Count} XML identiques à ceux de RIG v2 (tous ceux encore gardés)");
    }
}
