using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Logging.Abstractions;
using RigV3.Bancs;
using RigV3.Base;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using RigV3.Contrats.Socle;
using RigV3.Serveur;
using RigV3.Serveur.Socle.Echanges;
using RigV3.Serveur.Socle.Supervision;

internal static class BancEnvoiLrar
{
    public static async Task JouerAsync(Action<bool, string> exiger)
    {
        const string greffe = "3801";
        await using var baseTest = await BaseJetable.CreerAsync("LrarPlieuse");
        await Migrateur.AppliquerAsync(baseTest.Connexion, Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "../../../../../Base/migrations")));
        var config = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["Echanges:LrarEnvoi:Greffe"] = greffe
        }).Build();
        var services = new ServiceCollection();
        services.AddLogging().AddSingleton<IConfiguration>(config).AddSingleton(new BaseRig(baseTest.Connexion));
        new ModuleEchanges().Inscrire(services, config);
        await using var constructeur = services.BuildServiceProvider();
        var import = constructeur.GetRequiredService<EnvoiLrar>();
        var fiche = new FicheGreffe(greffe, "Test", "", "", "", DateTime.UtcNow, false, false, null, null, null, false, "", DateTime.UtcNow);
        exiger((await import.ChargesDuesAsync(fiche, DateTime.UtcNow, default)).Count == 1,
            "LRAR : l'import local de la file est planifié pour le greffe de test activé");
        var ct = CancellationToken.None;
        var date = new DateTime(2026, 12, 21, 12, 0, 0);
        Task<EnvoiLrar.Bilan> Passer() => import.PasserAsync(date, ct);
        await using var cn = new SqlConnection(baseTest.Connexion);
        await cn.OpenAsync();
        async Task Sql(string sql, params (string Nom, object Valeur)[] valeurs)
        {
            await using var cmd = new SqlCommand(sql, cn);
            foreach (var (nom, valeur) in valeurs) cmd.Parameters.AddWithValue(nom, valeur);
            await cmd.ExecuteNonQueryAsync();
        }
        async Task<int> Nombre(string sql)
        {
            await using var cmd = new SqlCommand(sql, cn);
            return Convert.ToInt32(await cmd.ExecuteScalarAsync());
        }
        async Task<bool> Aucun() => await Nombre("""
            SELECT (SELECT COUNT(*) FROM dbo.IMP_ENVELOPPE)+(SELECT COUNT(*) FROM dbo.IMP_FICHIER)
              +(SELECT COUNT(*) FROM v2.LRAR_INFOS WHERE LRARI_ID_ENVELOPPE IS NOT NULL)
              +(SELECT COUNT(*) FROM v2.DEMANDE_EDITION WHERE DMNED_PHASE_TRAITEMENT='E')
              +(SELECT COUNT(*) FROM v2.LIGNE_EDITION WHERE LGEDT_ETAT_EDT='E')
            """) == 0;
        // Deux préparations ensemble, et une lettre validée entre les deux : la seconde la numérote pendant que la première remet ses plis au centre.
        // La numérotation écrivait v2.LRAR_INFOS puis v2.DEMANDE_EDITION, la remise prend les deux dans l'ordre inverse : SQL Server en tuait une
        // (interblocage 1205, vu une fois sur cinq le 25/12/2026, conv-3144). Chaque étape est retenue à son tour, le croisement est donc certain.
        async Task DeuxPreparationsAsync()
        {
            await Sql("""
                INSERT jeu.DemandeV2(DMND_ID_DMND,DMND_NUM_DEMANDE,DMND_CODE_PROSS,DMND_DATE_VALIDATION,DMND_ID_AFFRE,DMND_ID_DSRCS,DMND_ID_UTLST) VALUES(95,'D95','TEST','20200101',95,95,NULL),(96,'D96','TEST','20200101',96,96,NULL);
                INSERT v2.DEMANDE_EDITION VALUES(951,95,'AMIJUD','G','P',1,64,'TEST N','RUE N',NULL,'ENTETE','B',1,1,0,'NORMAL',NULL,NULL,NULL,NULL);
                """);
            async Task Attendent(int nombre, int? retenuesPar = null)
            {
                for (var essai = 0; essai < 300; essai++)
                {
                    if (await Nombre($"SELECT COUNT(*) FROM sys.dm_exec_requests WHERE database_id=DB_ID() AND blocking_session_id{(retenuesPar is { } session ? $"={session}" : "<>0")}") >= nombre) return;
                    await Task.Delay(100);
                }
                throw new InvalidOperationException($"LRAR : {nombre} préparation(s) attendue(s) en attente, jamais vue(s).");
            }
            async Task<SqlTransaction> Retenir(SqlConnection porte, string sql)
            {
                await porte.OpenAsync();
                var tx = (SqlTransaction)await porte.BeginTransactionAsync();
                await using var cmd = new SqlCommand(sql, porte, tx);
                await cmd.ExecuteNonQueryAsync();
                return tx;
            }
            await using var entree = new SqlConnection(baseTest.Connexion);
            await using var composition = new SqlConnection(baseTest.Connexion);
            await using var avantRemise = await Retenir(entree, "EXEC sys.sp_getapplock @Resource='IMPORT_PLIEUSE',@LockMode='Exclusive',@LockOwner='Transaction'");
            await using var pendantRemise = await Retenir(composition, "SELECT TOP (0) 1 FROM rec.AnnexeOrdonnance WITH (TABLOCKX,HOLDLOCK)");
            var premiere = Passer();
            await Attendent(1, entree.ServerProcessId);
            await Sql("INSERT v2.DEMANDE_EDITION VALUES(961,96,'AMIJUD',NULL,'C',1,64,'TEST O','RUE O',NULL,'ENTETE','B',1,1,0,'NORMAL',NULL,NULL,NULL,NULL)");
            await avantRemise.RollbackAsync();
            await Attendent(1, composition.ServerProcessId);
            var seconde = Passer();
            await Attendent(2);
            await pendantRemise.RollbackAsync();
            var lu = "";
            try { await Task.WhenAll(premiere, seconde); } catch (SqlException e) { lu = $"erreur {e.Number}"; }
            exiger(lu == "" && (await premiere).Recus + (await seconde).Recus == 1
                && await Nombre("SELECT COUNT(*) FROM v2.DEMANDE_EDITION JOIN v2.LRAR_INFOS ON LRARI_NUM_LRAR=DMNED_NUM_LRAR WHERE DMNED_ID_DMNED=951 AND DMNED_PHASE_TRAITEMENT='E' AND LRARI_ID_ENVELOPPE IS NOT NULL OR DMNED_ID_DMNED=961 AND DMNED_NUM_LRAR='EDT0000000961' AND LRARI_ID_ENVELOPPE IS NULL") == 2,
                $"LRAR : une lettre validée pendant la remise, deux préparations ensemble, aucun interblocage{(lu == "" ? "" : $" ({lu})")}");
        }
        var a = Pdf(3);
        var b = Pdf(1);
        await Sql(Tables);
        await LiensDuJeu.PoserAsync(baseTest.Connexion, () => Sql(Jeu, ("@a", a), ("@b", b)));
        await LiensDuJeu.DemandesDUnExtraitAsync(baseTest.Connexion);   // les demandes ajoutees ensuite (91 et suivantes) nomment des dossiers que le jeu n'a pas
        var inactif = new EnvoiLrar(new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            [RetoursLrarLaPoste.CleGreffes] = greffe, [RetoursLrarLaPoste.CleBasePlieuse] = baseTest.Connexion
        }).Build(), new BaseRig(baseTest.Connexion), NullLogger<EnvoiLrar>.Instance);
        exiger((await inactif.ChargesDuesAsync(fiche, date, ct)).Count == 0 && (await inactif.PasserAsync(date, ct)).Recus == 0 && await Aucun(),
            "LRAR : les réglages des retours seuls n'activent jamais l'envoi");
        config[EnvoiLrar.CleBase] = new SqlConnectionStringBuilder(baseTest.Connexion) { InitialCatalog = "COMMUN_RIG" }.ConnectionString;
        bool refuse = false;
        try { await Passer(); } catch (InvalidOperationException e) when (e.Message.Contains("jetable")) { refuse = true; }
        exiger(refuse && await Aucun(), "LRAR : refus d'une base hors simulation avant connexion");
        config[EnvoiLrar.CleBase] = baseTest.Connexion;
        exiger(EnvoiLrar.Seuil(date, 24) == date.AddDays(-3) && EnvoiLrar.Seuil(date, 0) == date.AddSeconds(-30)
            && EnvoiLrar.Seuil(new DateTime(2026, 5, 11, 12, 0, 0), 25) == new DateTime(2026, 5, 7, 11, 0, 0)
            && EnvoiLrar.Seuil(new DateTime(2026, 5, 26), 24) == new DateTime(2026, 5, 25)
            && Enumerable.Range(0, 366).All(i => (EnvoiLrar.Seuil(date.AddDays(i), 1) == date.AddDays(i).AddHours(-1))
                == AmiSystem.AmiDateTime.IsJourOuvre(date.AddDays(i))),
            "LRAR : reliquat horaire, week-end, 8 mai et Pentecôte, 366 jours comparés à AmiDateTime");
        await Sql("INSERT dbo.RIG_PARAMETRE VALUES('CI_PREMIUM_DESACTIVATION','3801',NULL,NULL,NULL,1)");
        exiger((await Passer()).Recus == 0 && await Aucun(), "LRAR : Premium désactivé");
        await Sql("UPDATE dbo.RIG_PARAMETRE SET PARAM_VALEUR_BOOL=0 WHERE PARAM_NOM='CI_PREMIUM_DESACTIVATION'");

        // Le témoin lit la file AVANT tout changement de phase. Le lot 1 est traité séparément.
        // fix-ok: la lettre simple 17 importée par la V2 n’a pas de LRAR_INFOS (Importation.cs:143).
        // Chercher son numéro avec Single échouait. On compare les 3 EDT et l’IFD et on vérifie 17 à part.
        var edt = TemoinPlieuse.Importer(cn, greffe, 2, "AMIJUD", "BLOC_ADRESSE_DESTINATAIRE");
        var ifd = TemoinPlieuse.Importer(cn, greffe, 1, "AMIDCA", "AFFAIRE_DOSSIER_RCS");
        exiger(edt.Length == 3 && ifd.Length == 1 && edt.Single(p => p.Numero == "EDT0000000011").Ids.SequenceEqual([11,12])
            && ifd.Single().Ids.SequenceEqual([21,11]), "LRAR : ImportEnveloppe V2, trois EDT, un IFD, six pièces dont deux de même id et de types différents");
        await Sql("UPDATE v2.GED_RIG SET GDRG_FICHIER=NULL WHERE GDRG_NUM_DOCUMENT='B'; UPDATE v2.GED_RIG SET GDRG_FICHIER_PDF=0x255044462D31 WHERE GDRG_NUM_DOCUMENT='A'");
        var ko = await Passer();
        exiger(ko.Recus == 0 && ko.Attente.Count == 4 && ko.Attente.Any(s => s.Contains("absent")) && ko.Attente.Any(s => s.Contains("illisible"))
            && await Aucun(), "LRAR : PDF manquant ou faux PDF avec signature, zéro pli, aucune phase avancée");
        await Sql("""
            UPDATE v2.GED_RIG SET GDRG_FICHIER_PDF=@a,GDRG_DATE_FICHIER_PDF='20191231' WHERE GDRG_NUM_DOCUMENT='A';
            UPDATE v2.GED_RIG SET GDRG_FICHIER=@b WHERE GDRG_NUM_DOCUMENT='B';
            UPDATE jeu.DemandeV2 SET DMND_DATE_VALIDATION='20261218 12:00' WHERE DMND_ID_DMND=3;
            """, ("@a", a), ("@b", b));
        exiger((await Passer()).Recus == 0 && await Aucun(), "LRAR : cache périmé, seconde pièce seule et délai exactement atteint restent en attente");
        await Sql("UPDATE v2.GED_RIG SET GDRG_DATE_FICHIER_PDF='20200102' WHERE GDRG_NUM_DOCUMENT='A'; UPDATE jeu.DemandeV2 SET DMND_CODE_PROSS='PRIORITE' WHERE DMND_ID_DMND=3");
        await Sql("""
            CREATE TRIGGER dbo.Tronquer ON dbo.IMP_FICHIER AFTER INSERT AS
            UPDATE f SET IFIC_FICHIER_PDF=0x01 FROM dbo.IMP_FICHIER f JOIN inserted i
                ON f.IFIC_ID_IMP_ENVELOPPE=i.IFIC_ID_IMP_ENVELOPPE AND f.IFIC_NUM_ORDRE=i.IFIC_NUM_ORDRE WHERE i.IFIC_NUM_ORDRE=1;
            """);
        bool tronque = false;
        try { await Passer(); } catch (InvalidOperationException e) when (e.Message.Contains("non confirmée")) { tronque = true; }
        exiger(tronque && await Aucun(), "LRAR : deuxième pièce altérée à réception, annulation intégrale");
        await Sql("DROP TRIGGER dbo.Tronquer");
        await Sql("""
            CREATE TRIGGER dbo.ChangerReference ON dbo.IMP_ENVELOPPE AFTER INSERT AS
            UPDATE e SET IENV_CIP_REF_CLIENT='AUTRE' FROM dbo.IMP_ENVELOPPE e JOIN inserted i
                ON e.IENV_ID_IMP_ENVELOPPE=i.IENV_ID_IMP_ENVELOPPE;
            """);
        bool referenceAlteree = false;
        try { await Passer(); } catch (InvalidOperationException e) when (e.Message.Contains("non confirmée")) { referenceAlteree = true; }
        exiger(referenceAlteree && await Aucun(), "LRAR : référence client modifiée au centre, aucune émission");
        await Sql("DROP TRIGGER dbo.ChangerReference");
        await Sql("CREATE TRIGGER v2.Panne ON v2.LRAR_INFOS AFTER INSERT AS THROW 51020,'Panne après réception',1;");
        bool panne = false;
        try { await Passer(); } catch (SqlException e) when (e.Number == 51020) { panne = true; }
        exiger(panne && await Aucun(), "LRAR : panne après réception avant rattachement du numéro, ni pli perdu ni état orphelin");
        await Sql("DROP TRIGGER v2.Panne");
        await Sql("UPDATE jeu.DemandeV2 SET DMND_CODE_PROSS='TEST',DMND_DATE_VALIDATION='20200101' WHERE DMND_ID_DMND=3");
        var passages = await Task.WhenAll(Passer(), Passer());
        exiger(passages.Sum(x => x.Recus) == 4 && passages.All(x => x.Attente.Count == 0)
            && await Nombre("SELECT COUNT(*) FROM dbo.IMP_ENVELOPPE") == 4 && await Nombre("SELECT COUNT(*) FROM dbo.IMP_FICHIER") == 6
            && (await Passer()).Recus == 0, "LRAR : deux imports concurrents après panne puis relance, exactement 4 plis et 6 pièces");
        foreach (var p in edt.Concat(ifd))
        {
            await using var cmd = new SqlCommand("""
                SELECT IENV_BLOC_ADRESSE,IENV_AJOUTER_FEUILLE_DE_GARDE_ADRESSE,IENV_TYPE_TIMBRE,IENV_CIP_TYPE_ENVOI,
                    IFIC_NUM_ORDRE,IFIC_FICHIER_ID,IFIC_FICHIER_PDF,IFIC_NB_PAGE,
                    CASE WHEN l.LGEDT_ID_LGEDT IS NULL THEN d.DMNED_PHASE_TRAITEMENT ELSE l.LGEDT_ETAT_EDT+l.LGEDT_ETAT END,
                    d.DMNED_NUM_LRAR, IFIC_FICHIER_TYPE_FICHIER_RIG, IENV_CIP_REF_CLIENT
                FROM v2.LRAR_INFOS JOIN dbo.IMP_ENVELOPPE ON LRARI_ID_ENVELOPPE=IENV_ID_IMP_ENVELOPPE
                JOIN dbo.IMP_FICHIER ON IFIC_ID_IMP_ENVELOPPE=IENV_ID_IMP_ENVELOPPE
                LEFT JOIN v2.DEMANDE_EDITION d ON IFIC_FICHIER_TYPE_FICHIER_RIG='DemandeEdition' AND DMNED_ID_DMNED=IFIC_FICHIER_ID
                LEFT JOIN v2.LIGNE_EDITION l ON IFIC_FICHIER_TYPE_FICHIER_RIG='LigneEdition' AND LGEDT_ID_LGEDT=IFIC_FICHIER_ID
                WHERE LRARI_NUM_LRAR=@n AND LRARI_TYPE='CIPREMIUM_LRAR' AND IENV_ID_IMP_FILE_DIFFEREE=7
                ORDER BY IFIC_NUM_ORDRE
                """, cn);
            cmd.Parameters.AddWithValue("@n", p.Numero);
            await using var r = await cmd.ExecuteReaderAsync();
            var ok = true;
            var lu = new List<string>();
            for (int j = 0; j < p.Ids.Length; j++)
            {
                var premierPdf = p.Ids[j] is 11 or 13;
                if (await r.ReadAsync()) lu.Add($"{r[0]} | {r[1]} | {r[2]} | {r[3]} | {r[4]} | {r[5]} | {((byte[])r[6]).Length} o | {r[7]} | {r[8]} | {r[9]} | {r[10]} | {r[11]} (V2 : {p.Adresse} | {p.Garde} | {p.Mode} | {p.Cip} | {j} | {p.Ids[j]} | {(premierPdf ? a : b).Length} o | {p.Etats[j]} | {p.Numeros[j]} | {p.Reference})"); else { ok = false; break; }
                ok &= r.GetString(0) == p.Adresse && r.GetBoolean(1) == p.Garde && r.GetString(2) == p.Mode.ToString()
                    && (r.GetString(3) == "1") == p.Cip && r.GetInt32(4) == j && r.GetInt32(5) == p.Ids[j]
                    && ((byte[])r[6]).SequenceEqual(premierPdf ? a : b) && r.GetInt32(7) == (premierPdf ? 3 : 1)
                    && r.GetString(8) == p.Etats[j] && (r[9] as string) == p.Numeros[j]
                    && r.GetString(10) == (p.Numero.StartsWith("EDT") ? "DemandeEdition" : "LigneEdition")
                    && (r[11] as string) == p.Reference;
            }
            exiger(ok && !await r.ReadAsync(), $"LRAR : V2/V3 {p.Numero}, adresse, garde, mode, pièces, états, contenu PDF et ordre{(ok ? "" : " : " + string.Join(" ; ", lu).ReplaceLineEndings(" / "))}");
        }
        exiger(await Nombre("""
            SELECT COUNT(*) FROM dbo.IMP_ENVELOPPE WHERE IENV_CIP_REF_CLIENT='REFTEST/XX' AND IENV_NB_FEUILLE=5 AND IENV_NB_PAGES=7
            """) == 1 && await Nombre("SELECT COUNT(*) FROM dbo.IMP_ENVELOPPE WHERE IENV_CIP_REF_CLIENT='EVTEST/XX'") == 1
            && await Nombre("SELECT COUNT(*) FROM dbo.IMP_ENVELOPPE WHERE IENV_CIP_REF_CLIENT='2020B00020/XX'") == 1
            && await Nombre("SELECT COUNT(*) FROM v2.INFO_DESTINATAIRE WHERE INFDS_LOT_TRANSMIS=1 AND INFDS_ID_INFDS=31") == 1
            && await Nombre("SELECT COUNT(*) FROM v2.GROUPE_IMPRESSION WHERE GPIMP_PHASE_TRAITEMENT='E'") == 1,
            "LRAR : référence, papier sécurisé recto verso, exemplaires, un groupe émis et destinataire transmis");
        await Sql("""
            INSERT dbo.SUIVI_ENVELOPPE (SVE_IENV_ID_IMP_ENVELOPPE,SVE_CODE_STATUT,SVE_DATE_HEURE_ENREGISTREMENT_AMITEL)
            SELECT IENV_ID_IMP_ENVELOPPE,'PCHCFM',@d FROM dbo.IMP_ENVELOPPE
            """, ("@d", date));
        await using (var lecture = await RetoursLrar.OuvrirPlieuseAsync(baseTest.Connexion, ct))
        {
            var retour = await RetoursLrar.ExtraireAsync(lecture, cn, cn, greffe, date, date, ct);
            var rejeu = await RetoursLrar.ExtraireAsync(lecture, cn, cn, greffe, date, date, ct);
            exiger(retour == (4, 4, 0) && rejeu == (4, 0, 0),
                "LRAR : les retours POSTE_STATUTS retrouvent les 4 plis reçus, aucun doublon au second passage");
        }
        await Sql("UPDATE v2.DEMANDE_EDITION SET DMNED_PHASE_TRAITEMENT='P',DMNED_NUM_GROUPE='G' WHERE DMNED_ID_DMNED=13");
        exiger((await Passer()).Recus == 0 && await Nombre("SELECT COUNT(*) FROM dbo.IMP_ENVELOPPE") == 4,
            "LRAR : remise en file d'une lettre déjà liée, aucun deuxième pli");
        await Sql("""
            UPDATE v2.DEMANDE_EDITION SET DMNED_PHASE_TRAITEMENT='E' WHERE DMNED_ID_DMNED=13;
            UPDATE v2.DEMANDE_EDITION SET DMNED_PHASE_TRAITEMENT='P',DMNED_CODE_MAQUETTE=NULL WHERE DMNED_ID_DMNED=15;
            """);
        exiger((await Passer()).Recus == 0 && await Nombre("SELECT COUNT(*) FROM v2.DEMANDE_EDITION WHERE DMNED_PHASE_TRAITEMENT='PZ'") == 0,
            "LRAR : la ligne PT interdit le transfert de la demande incomplète");
        await Sql("UPDATE v2.DEMANDE_EDITION SET DMNED_PHASE_TRAITEMENT='P' WHERE DMNED_ID_DMNED=16");
        exiger((await Passer()).Recus == 0 && await Nombre("SELECT COUNT(*) FROM v2.DEMANDE_EDITION WHERE DMNED_PHASE_TRAITEMENT='PZ'") == 2,
            "LRAR : sans code maquette, les deux lignes du destinataire passent en PZ");
        await Sql("""
            UPDATE v2.DEMANDE_EDITION SET DMNED_PHASE_TRAITEMENT='P',DMNED_CODE_MAQUETTE='ENTETE' WHERE DMNED_ID_DMNED IN (15,16);
            UPDATE dbo.RIG_PARAMETRE SET PARAM_VALEUR_TEXT='ID_DMNED' WHERE PARAM_VALEUR_STRING='AMIJUD';
            """);
        exiger(TemoinPlieuse.Importer(cn, greffe, 2, "AMIJUD", "ID_DMNED").Length == 2 && (await Passer()).Recus == 2,
            "LRAR : une fois corrigées, les mêmes lignes en ID_DMNED donnent deux plis comme en V2");
        exiger(await Nombre("SELECT COUNT(*) FROM v2.DEMANDE_EDITION WHERE DMNED_ID_DMNED IN (17,18) AND DMNED_PHASE_TRAITEMENT='P'") == 2,
            "LRAR : lettre simple et autre file intactes");
        // Deux demandes de la même affaire mais deux adresses : l'algorithme AFFAIRE_DOSSIER_RCS
        // garde celle du premier id. Le délai de processus prend le pas sur celui de la file.
        await Sql("""
            INSERT jeu.DemandeV2(DMND_ID_DMND,DMND_NUM_DEMANDE,DMND_CODE_PROSS,DMND_DATE_VALIDATION,DMND_ID_AFFRE,DMND_ID_DSRCS,DMND_ID_UTLST) VALUES(91,'D91','PRIORITE','20261221 11:00:00',91,91,NULL),(92,'D92','PRIORITE','20261221 11:00:00',91,91,NULL);
            INSERT v2.DEMANDE_EDITION VALUES
              (91,91,'AMIJUD','G','P',2,64,'TEST J','RUE J',NULL,'LETTRE','A',1,1,0,'NORMAL',NULL,NULL,NULL,NULL),
              (92,92,'AMIJUD','G','P',1,64,'TEST K','RUE K',NULL,'ENTETE',NULL,1,1,0,'NORMAL',NULL,NULL,NULL,NULL);
            UPDATE dbo.RIG_PARAMETRE SET PARAM_VALEUR_TEXT='AFFAIRE_DOSSIER_RCS' WHERE PARAM_VALEUR_STRING='AMIJUD';
            """);
        exiger((await Passer()) is { Recus: 0, Attente.Count: 0 }, "LRAR : délai du processus exactement atteint, aucun import");
        var apres = date.AddSeconds(1);
        exiger((await import.PasserAsync(apres, ct)) is { Recus: 0, Attente.Count: 1 }
            && await Nombre("SELECT COUNT(*) FROM v2.DEMANDE_EDITION WHERE DMNED_ID_DMNED IN (91,92) AND DMNED_PHASE_TRAITEMENT='P'") == 2,
            "LRAR : une seconde après le seuil, première pièce valide mais seconde absente, le pli entier attend");
        await Sql("""
            UPDATE v2.DEMANDE_EDITION SET DMNED_NUM_DOCUMENT_EDITION='B' WHERE DMNED_ID_DMNED=92;
            UPDATE jeu.DemandeV2 SET DMND_DATE_VALIDATION='20200101' WHERE DMND_ID_DMND IN (91,92);
            """);
        var affaire = TemoinPlieuse.Importer(cn, greffe, 2, "AMIJUD", "AFFAIRE_DOSSIER_RCS").Single();
        await import.TraiterAsync(new ElementFile(1, import.Nom, greffe, "import", 1), ct);
        exiger(affaire.Ids.SequenceEqual([91,92]) && affaire.Numero == "EDT0000000091" && affaire.Adresse == "91#|3801#|TEST J|RUE J"
            && await Nombre("""
                SELECT COUNT(*) FROM dbo.IMP_ENVELOPPE JOIN dbo.IMP_FICHIER ON IFIC_ID_IMP_ENVELOPPE=IENV_ID_IMP_ENVELOPPE
                JOIN v2.LRAR_INFOS ON LRARI_ID_ENVELOPPE=IENV_ID_IMP_ENVELOPPE WHERE LRARI_NUM_LRAR='EDT0000000091'
                  AND IENV_BLOC_ADRESSE='91#|3801#|TEST J|RUE J' AND IFIC_FICHIER_ID=91+IFIC_NUM_ORDRE
                """) == 2, "LRAR : le traitement planifié regroupe par affaire et dossier comme la V2");
        // Deux ordonnances validées le même jour pour la même personne : deux plis, jamais un seul (OPE_TABLOT2.cs:718-760). Le numéro sépare
        // les demandes et réunit les pièces d'un destinataire.
        await Sql("""
            INSERT jeu.DemandeV2(DMND_ID_DMND,DMND_NUM_DEMANDE,DMND_CODE_PROSS,DMND_DATE_VALIDATION,DMND_ID_AFFRE,DMND_ID_DSRCS,DMND_ID_UTLST) VALUES(93,'D93','TEST','20200101',93,93,NULL),(94,'D94','TEST','20200101',94,94,NULL);
            INSERT v2.DEMANDE_EDITION VALUES
              (931,93,'AMIJUD',NULL,'C',1,64,'TEST L','RUE L',NULL,'ENTETE',NULL,1,1,0,'NORMAL',NULL,NULL,NULL,NULL),
              (932,93,'AMIJUD',NULL,'C',2,64,'TEST L','RUE L',NULL,NULL,NULL,1,1,0,'NORMAL',NULL,NULL,NULL,NULL),
              (933,93,'AMIJUD',NULL,'C',3,64,'TEST M','RUE M',NULL,'ENTETE',NULL,1,1,0,'NORMAL',NULL,NULL,NULL,NULL),
              (941,94,'AMIJUD',NULL,'C',1,64,'TEST L','RUE L',NULL,'ENTETE',NULL,1,1,0,'NORMAL',NULL,NULL,NULL,NULL),
              (942,94,'AMIJUD',NULL,'C',2,8,'TEST L','RUE L',NULL,'ENTETE',NULL,1,1,0,'NORMAL',NULL,NULL,NULL,NULL);
            UPDATE dbo.RIG_PARAMETRE SET PARAM_VALEUR_TEXT='BLOC_ADRESSE_DESTINATAIRE' WHERE PARAM_VALEUR_STRING='AMIJUD';
            """);
        await RigV3.Serveur.Socle.Editions.CourrierLrar.NumeroterAsync(cn, greffe, ct);
        await RigV3.Serveur.Socle.Editions.CourrierLrar.NumeroterAsync(cn, greffe, ct);
        exiger(await Nombre("""
            SELECT COUNT(*) FROM (VALUES(931,'EDT0000000931'),(932,'EDT0000000931'),(933,'EDT0000000933'),(941,'EDT0000000941'),(942,NULL)) t(id,n)
            JOIN v2.DEMANDE_EDITION ON DMNED_ID_DMNED=id AND ISNULL(DMNED_NUM_LRAR,'')=ISNULL(n,'')
            """) == 5 && await Nombre("SELECT COUNT(*) FROM v2.LRAR_INFOS WHERE LRARI_NUM_LRAR IN ('EDT0000000931','EDT0000000933','EDT0000000941') AND LRARI_TYPE='CIPREMIUM_LRAR' AND LRARI_ID_ENVELOPPE IS NULL") == 3,
            "LRAR : un numéro par demande et par destinataire, partagé par ses pièces, posé une fois, jamais sur une lettre simple");
        await Sql("UPDATE v2.DEMANDE_EDITION SET DMNED_PHASE_TRAITEMENT='P',DMNED_NUM_GROUPE='G',DMNED_NUM_DOCUMENT_EDITION='B' WHERE DMNED_ID_DMNED BETWEEN 931 AND 942");
        var separes = TemoinPlieuse.Importer(cn, greffe, 2, "AMIJUD", "BLOC_ADRESSE_DESTINATAIRE");
        exiger((await Passer()).Recus == 3 && separes.Select(p => $"{p.Numero}:{string.Join('+', p.Ids)}").Order().SequenceEqual(["EDT0000000931:931+932", "EDT0000000933:933", "EDT0000000941:941"])
            && await Nombre("SELECT COUNT(*) FROM v2.LRAR_INFOS JOIN dbo.IMP_FICHIER ON IFIC_ID_IMP_ENVELOPPE=LRARI_ID_ENVELOPPE WHERE LRARI_NUM_LRAR='EDT0000000931' AND IFIC_FICHIER_ID IN (931,932)") == 2,
            "LRAR : deux ordonnances du même jour pour la même personne font deux plis, comme la V2");
        await DeuxPreparationsAsync();
        await Sql("UPDATE dbo.RIG_PARAMETRE SET PARAM_VALEUR_TEXT='AFFAIRE_DOSSIER_RCS' WHERE PARAM_VALEUR_STRING='AMIJUD'");
        // fix-ok: TOP(1) laissait 6 des 7 PDF AMIJUD de la copie enrichie sans comparaison.
        // Une pièce par recommandé, remise en P séparément des pièces historiques indisponibles.
        // Le test ne se connecte jamais à RIG_DEV.
        var chemin = Environment.GetEnvironmentVariable("RIGV3_DONNEES_DEV") ??
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "RigV3", "donnees-dev.json");
        using var description = System.Text.Json.JsonDocument.Parse(await File.ReadAllTextAsync(chemin));
        var dev = description.RootElement;
        var source = new SqlCommandBuilder().QuoteIdentifier(dev.GetProperty("baseV3").GetString()!);
        var copie = new SqlCommandBuilder().QuoteIdentifier(dev.GetProperty("copie").GetString()!);
        BaseJetable? proche = null;
        if (!string.Equals(dev.GetProperty("serveur").GetString(), cn.DataSource, StringComparison.OrdinalIgnoreCase))
        {
            // Le banc tourne sur un autre serveur que la copie de dev (un conteneur à soi) : les seules lignes utiles y sont recopiées, la copie est lue sans y écrire.
            proche = await BaseJetable.CreerAsync("LrarSource");
            string Vers(string champ) => new SqlConnectionStringBuilder(BaseJetable.ServeurDeveloppement) { DataSource = dev.GetProperty("serveur").GetString(), InitialCatalog = dev.GetProperty(champ).GetString() }.ConnectionString;
            foreach (var schema in new[] { "v2", "rcs", "soc" })
                await BancBodacc.Sql(proche.Connexion, $"CREATE SCHEMA {schema}");
            const string reels = "DMNED_LOT='AMIJUD' AND DMNED_MODE_ENVOI&64=64 AND DMNED_IMPRESSION=1 AND DMNED_NUM_LRAR IS NOT NULL AND DMNED_CODE_ENTITE_SOURCE='INSTANCE'";
            string De(string colonne) => $"IN (SELECT {colonne} FROM v2.DEMANDE_EDITION WHERE {reels})";
            foreach (var (champ, table, filtre) in new[]
            {
                ("baseV3", "v2.DEMANDE_EDITION", reels), ("baseV3", "v2.GED_RIG", "GDRG_NUM_DOCUMENT " + De("DMNED_NUM_DOCUMENT_EDITION")), ("baseV3", "rcs.DemandeLiee", "Id " + De("DMNED_ID_DMND")),
                ("baseV3", "v2.MAQUETTE", "MQTT_CODE_MAQUETTE " + De("DMNED_CODE_MAQUETTE")), ("baseV3", "v2.INSTANCE", "INSTN_NUMERO_SOURCE " + De("DMNED_VALEUR_ID_SOURCE")),
                ("baseV3", "soc.Compte", "1=1"), ("copie", "dbo.UTILISATEUR", "1=1")
            })
            {
                await BancBodacc.CopierStructure(Vers(champ), table, proche.Connexion, table);
                await BancBodacc.CopierLignes(Vers(champ), table, proche.Connexion, table, filtre);
            }
            source = copie = new SqlCommandBuilder().QuoteIdentifier(proche.Nom);
        }
        await using var aSupprimer = proche;
        await Sql($"""
            SELECT MIN(d.DMNED_ID_DMNED) id INTO #reference
            FROM {source}.v2.DEMANDE_EDITION d JOIN {source}.v2.GED_RIG g ON g.GDRG_NUM_DOCUMENT=d.DMNED_NUM_DOCUMENT_EDITION
            JOIN {source}.rcs.DemandeLiee m ON m.Id=d.DMNED_ID_DMND
            WHERE d.DMNED_LOT='AMIJUD' AND d.DMNED_MODE_ENVOI&64=64 AND d.DMNED_IMPRESSION=1
              AND d.DMNED_NUM_LRAR IS NOT NULL AND d.DMNED_CODE_MAQUETTE IS NOT NULL AND g.GDRG_FICHIER IS NOT NULL
              AND g.GDRG_EXTENSION IN ('pdf','.pdf') AND d.DMNED_CODE_ENTITE_SOURCE='INSTANCE'
            GROUP BY d.DMNED_NUM_LRAR;
            """);
        var attendus = await Nombre("SELECT COUNT(*) FROM #reference");
        if (attendus != 0)
        {
            await Sql($"""
                SELECT DISTINCT m.Id,m.NumeroDemande,m.CodeFonction,m.ValideeLe,m.IdAffaire,m.IdDossier,m.NumeroIndicatif,c.IdV2 AS Agent INTO #demandes
                FROM {source}.rcs.DemandeLiee m JOIN {source}.v2.DEMANDE_EDITION d ON m.Id=d.DMNED_ID_DMND JOIN #reference ON #reference.id=d.DMNED_ID_DMNED LEFT JOIN {source}.soc.Compte c ON c.Id=m.IdCompte;
                INSERT v2.DEMANDE_EDITION
                SELECT DMNED_ID_DMNED,DMNED_ID_DMND,DMNED_LOT,'G','P',DMNED_NUM_ORDRE_GROUPE,DMNED_MODE_ENVOI,
                   DMNED_DESIGNATION_DESTINATAIRE,DMNED_BLOC_ADRESSE_DESTINATAIRE,DMNED_NUM_LRAR,DMNED_CODE_MAQUETTE,DMNED_NUM_DOCUMENT_EDITION,
                   DMNED_IMPRESSION,DMNED_NOMBRE_EXEMPLAIRE,DMNED_RECTO_VERSO,DMNED_TYPE_PAPIER,DMNED_ID_DMNED_REEDITEE,
                   DMNED_CODE_ENTITE_SOURCE,DMNED_VALEUR_ID_SOURCE,DMNED_CODE_PROCESSUS
                FROM {source}.v2.DEMANDE_EDITION JOIN #reference ON id=DMNED_ID_DMNED;
                INSERT v2.LRAR_INFOS SELECT DMNED_NUM_LRAR,'CIPREMIUM_LRAR',0,NULL,NULL,NULL
                FROM v2.DEMANDE_EDITION JOIN #reference ON id=DMNED_ID_DMNED;
                INSERT v2.MAQUETTE SELECT DISTINCT MQTT_CODE_MAQUETTE,MQTT_ENTETE_FORMAT_PLIEUSE
                FROM {source}.v2.MAQUETTE JOIN {source}.v2.DEMANDE_EDITION ON DMNED_CODE_MAQUETTE=MQTT_CODE_MAQUETTE JOIN #reference ON id=DMNED_ID_DMNED;
                INSERT v2.INSTANCE SELECT DISTINCT INSTN_ID_INSTN,INSTN_NUM_ROLE,INSTN_NUMERO_SOURCE
                FROM {source}.v2.INSTANCE JOIN {source}.v2.DEMANDE_EDITION ON INSTN_NUMERO_SOURCE=DMNED_VALEUR_ID_SOURCE
                JOIN #reference ON id=DMNED_ID_DMNED;
                INSERT soc.Compte(IdV2,CompteWindows,Nom,Prenom,Abrege,Civilite)
                SELECT c.IdV2,CONCAT('test-',c.IdV2),c.Nom,c.Prenom,c.Abrege,'' FROM {source}.soc.Compte c
                WHERE c.IdV2 IN (SELECT Agent FROM #demandes) AND NOT EXISTS (SELECT 1 FROM soc.Compte a WHERE a.IdV2=c.IdV2);
                ALTER TABLE rcs.DemandeObjet NOCHECK CONSTRAINT ALL;
                INSERT jeu.DemandeV2(DMND_ID_DMND,DMND_NUM_DEMANDE,DMND_CODE_PROSS,DMND_DATE_VALIDATION,DMND_ID_AFFRE,DMND_ID_DSRCS,DMND_ID_UTLST,DMND_NUM_INDICATIF)
                SELECT Id,NumeroDemande,CodeFonction,ValideeLe,IdAffaire,IdDossier,Agent,NumeroIndicatif FROM #demandes;
                INSERT v2.UTILISATEUR SELECT c.UTLST_ID_UTLST,c.UTLST_INITIALES FROM {copie}.dbo.UTILISATEUR c
                WHERE c.UTLST_ID_UTLST IN (SELECT Agent FROM #demandes) AND NOT EXISTS (SELECT 1 FROM v2.UTILISATEUR u WHERE u.UTLST_ID_UTLST=c.UTLST_ID_UTLST);
                INSERT v2.GED_RIG SELECT GDRG_NUM_DOCUMENT,GDRG_FICHIER,GDRG_FICHIER_PDF,GDRG_NOM_FICHIER,GDRG_DATE_FICHIER_PDF,GDRG_DATE_ARCHIVAGE
                FROM {source}.v2.GED_RIG JOIN {source}.v2.DEMANDE_EDITION ON DMNED_NUM_DOCUMENT_EDITION=GDRG_NUM_DOCUMENT JOIN #reference ON id=DMNED_ID_DMNED;
                """);
            var temoins = TemoinPlieuse.Importer(cn, greffe, 2, "AMIJUD", "AFFAIRE_DOSSIER_RCS").ToDictionary(p => p.Ids.Single());
            var bilan = await Passer();
            await using var control = new SqlCommand("""
                SELECT GDRG_FICHIER, IFIC_FICHIER_PDF, IENV_BLOC_ADRESSE, IENV_AJOUTER_FEUILLE_DE_GARDE_ADRESSE,
                       DMNED_NUM_LRAR, DMNED_PHASE_TRAITEMENT, id, IENV_CIP_REF_CLIENT
                FROM #reference JOIN v2.DEMANDE_EDITION ON id=DMNED_ID_DMNED
                JOIN v2.GED_RIG ON DMNED_NUM_DOCUMENT_EDITION=GDRG_NUM_DOCUMENT
                JOIN v2.LRAR_INFOS ON LRARI_NUM_LRAR=DMNED_NUM_LRAR
                JOIN dbo.IMP_ENVELOPPE ON LRARI_ID_ENVELOPPE=IENV_ID_IMP_ENVELOPPE
                JOIN dbo.IMP_FICHIER ON IFIC_ID_IMP_ENVELOPPE=IENV_ID_IMP_ENVELOPPE AND IFIC_FICHIER_ID=id
                """, cn);
            await using var r = await control.ExecuteReaderAsync();
            long octets = 0;
            bool identiques = bilan.Recus == attendus && temoins.Count == attendus;
            while (await r.ReadAsync())
            {
                using var zip = new System.IO.Compression.ZipArchive(new MemoryStream((byte[])r[0]));
                using var entree = zip.Entries.Single().Open();
                using var contenu = new MemoryStream();
                await entree.CopyToAsync(contenu);
                octets += contenu.Length;
                identiques &= temoins.Remove(r.GetInt32(6), out var temoin) && ((byte[])r[1]).SequenceEqual(contenu.ToArray())
                    && r.GetString(2) == temoin.Adresse && r.GetBoolean(3) == temoin.Garde && r.GetString(4) == temoin.Numero
                    && r.GetString(5) == temoin.Etats.Single() && r.GetString(7) == temoin.Reference;
            }
            exiger(identiques && temoins.Count == 0,
                $"LRAR : {attendus} éditions AMIJUD de RIG_DEV isolées, {octets} octets, PDF, références, gardes, numéros et états comparés");
        }
        else Console.WriteLine("LRAR : aucun PDF AMIJUD d'instance archivé localement, comparaison limitée au jeu fabriqué.");
    }

    private static byte[] Pdf(int pages)
    {
        using var pdf = new PdfSharp.Pdf.PdfDocument();
        for (int i = 0; i < pages; i++) pdf.AddPage();
        using var flux = new MemoryStream();
        pdf.Save(flux, false);
        return flux.ToArray();
    }

    // Même base éphémère, deux schémas. La simulation ne fait partie d'aucune migration des greffes.
    private const string Tables = """
        CREATE TABLE v2.UTILISATEUR(UTLST_ID_UTLST int PRIMARY KEY,UTLST_INITIALES varchar(16));
        CREATE TABLE v2.INSTANCE(INSTN_ID_INSTN int PRIMARY KEY,INSTN_NUM_ROLE varchar(30),INSTN_NUMERO_SOURCE varchar(40));
        CREATE TABLE v2.EVENEMENT_PROCEDURE(EVNPR_ID_EVNPR int PRIMARY KEY,EVNPR_ID_INSTN int,EVNPR_NUMERO_SOURCE varchar(40));
        CREATE TABLE v2.GROUPE_IMPRESSION(GPIMP_NUM_GROUPE varchar(40) PRIMARY KEY,GPIMP_NOM_LOT varchar(255),GPIMP_PHASE_TRAITEMENT varchar(10));
        CREATE TABLE v2.DEMANDE_EDITION(DMNED_ID_DMNED int PRIMARY KEY, DMNED_ID_DMND int,DMNED_LOT varchar(255),
            DMNED_NUM_GROUPE varchar(40),DMNED_PHASE_TRAITEMENT varchar(10),DMNED_NUM_ORDRE_GROUPE int,DMNED_MODE_ENVOI int,
            DMNED_DESIGNATION_DESTINATAIRE varchar(300),DMNED_BLOC_ADRESSE_DESTINATAIRE varchar(max),
            DMNED_NUM_LRAR varchar(13),DMNED_CODE_MAQUETTE varchar(100),DMNED_NUM_DOCUMENT_EDITION varchar(40),
            DMNED_IMPRESSION bit,DMNED_NOMBRE_EXEMPLAIRE smallint,DMNED_RECTO_VERSO bit,DMNED_TYPE_PAPIER varchar(20),
            DMNED_ID_DMNED_REEDITEE int,DMNED_CODE_ENTITE_SOURCE varchar(50),DMNED_VALEUR_ID_SOURCE varchar(100),DMNED_CODE_PROCESSUS varchar(50),
            DMNED_TYPE_GENERATION AS CAST('FUSION_RIG' AS varchar(50)));   -- calculee : le jeu insere sans nommer ses colonnes
        CREATE TABLE v2.MAQUETTE(MQTT_CODE_MAQUETTE varchar(100) PRIMARY KEY,MQTT_ENTETE_FORMAT_PLIEUSE bit);
        CREATE TABLE v2.GED_RIG(GDRG_NUM_DOCUMENT varchar(40) PRIMARY KEY,GDRG_FICHIER image,GDRG_FICHIER_PDF image,
            GDRG_NOM_FICHIER varchar(100),GDRG_DATE_FICHIER_PDF datetime,GDRG_DATE_ARCHIVAGE datetime);
        CREATE TABLE v2.LRAR_INFOS(LRARI_NUM_LRAR varchar(13) PRIMARY KEY,LRARI_TYPE varchar(15),LRARI_SLN_CITATION bit NOT NULL,
            LRARI_ID_ENVELOPPE int,LRARI_SMARTDATA varchar(80),LRARI_ID_PLI_CIP char(14));
        CREATE TABLE v2.FILE_EDITION(FLEDT_ID_FLEDT int PRIMARY KEY,FLEDT_NOM_RIG varchar(30));
        CREATE TABLE v2.TRAITEMENT_EDITION(TRTED_ID_TRTED int PRIMARY KEY,TRTED_ID_FLEDT int,TRTED_FIN_TRANSMISSION bit);
        CREATE TABLE v2.INFO_DESTINATAIRE(INFDS_ID_INFDS int PRIMARY KEY,INFDS_ID_TRTED int,INFDS_MODE_ENVOI int,INFDS_LOT_TRANSMIS bit,
            INFDS_TYPE_ADRESSE char(1),INFDS_NOM_DESTINATAIRE varchar(255),INFDS_BLOC_ADRESSE varchar(500));
        CREATE TABLE v2.LIGNE_EDITION(LGEDT_ID_LGEDT int PRIMARY KEY,LGEDT_ID_DMND int,LGEDT_ID_INFDS int,LGEDT_CODE_MODELE_DOC varchar(50),
            LGEDT_NUM_GED_DOCUMENT varchar(40),LGEDT_NOMBRE smallint,LGEDT_RECTO_VERSO bit,LGEDT_IMP_BAC varchar(10),
            LGEDT_DIFFERE bit,LGEDT_NUM_ORDRE smallint,LGEDT_ETAT_EDT varchar(1),LGEDT_ETAT varchar(1),LGEDT_DATE_EDT datetime);
        """ + SchemaPlieuse.Tables + """
        INSERT dbo.RIG_PARAMETRE VALUES ('MISE_SOUS_PLI2','3801','AMIDCA',1,'AFFAIRE_DOSSIER_RCS',NULL);
        INSERT soc.Reglage(Code,Libelle,Valeur) VALUES('LRAR_PREMIUM_LOT1_ACTIF','','1'),('DELAI_AMIJUD','','24'),('DELAI_PRIORITE','','1');
        """;

    private const string Jeu = """
        INSERT soc.Compte(IdV2,CompteWindows,Nom,Prenom,Abrege,Civilite) VALUES(1,'test','XTest','XTest','ABREGE','');
        INSERT v2.UTILISATEUR VALUES(1,'XX');
        INSERT v2.INSTANCE VALUES(8,'REFTEST','INST-8'),(9,'EVTEST','INST-9');
        INSERT v2.EVENEMENT_PROCEDURE VALUES(1,9,'EV-1');
        INSERT v2.MAQUETTE VALUES('LETTRE',0),('ENTETE',1);
        INSERT v2.GROUPE_IMPRESSION VALUES('G','AMIJUD','I'),('Z','AUTRE','P');
        INSERT jeu.DemandeV2(DMND_ID_DMND,DMND_NUM_DEMANDE,DMND_CODE_PROSS,DMND_DATE_VALIDATION,DMND_ID_AFFRE,DMND_ID_DSRCS,DMND_ID_UTLST) VALUES (1,'D1','TEST','20200101',10,20,1),(2,'D2','TEST','20200101',10,20,1),
            (3,'D3','TEST','20200101',10,20,1),(4,'D4','TEST','20200101',10,20,1),(5,'D5','TEST','20200101',11,20,1),
            (6,'D6','TEST','20200101',12,20,1),(7,'D7','TEST','20200101',12,20,1),(8,'D8','TEST','20200101',13,20,1);
        -- La référence du pli de la demande 3, sans entité mère (V2 ddc54e7cd, DemandeEdition.cs:1124-1158) : son n° indicatif, blanc, est
        -- passé comme en V2 (IsNullOrWhiteSpace) ; c'est le n° de gestion de son dossier RCS 20 qui s'imprime, « 2020B00020/XX ».
        UPDATE jeu.DemandeV2 SET DMND_NUM_INDICATIF='   ' WHERE DMND_ID_DMND=3;
        SET IDENTITY_INSERT rcs.Personne ON;
        INSERT INTO rcs.Personne (Id, Nature) VALUES (20, 'Morale');
        SET IDENTITY_INSERT rcs.Personne OFF;
        SET IDENTITY_INSERT rcs.Identite ON;
        INSERT INTO rcs.Identite (IdPersonne, Id, SirenDeclare, Civilite, Denomination, FormeJuridique) VALUES
            (20, 20, '437000020', NULL, 'TEST B SARL', 'RL');
        SET IDENTITY_INSERT rcs.Identite OFF;
        SET IDENTITY_INSERT rcs.Dossier ON;
        INSERT INTO rcs.Dossier (Id, IdIdentite, TypeRcs, NumeroGestion, Siren, DateImmatriculation, MotifImmatriculation, EstSansActivite, ModifieLe, EtatDossier, EstSirenProvisoire, EstAccre, EstAutoEntrepreneur, EstEirl, EstAutoEntrepreneurRegularise)
        VALUES (20, 20, 'B1', '2020B00020', '437000020', '20200115', 'C', 0, '20200115', '1', 0, 0, 0, 0, 0);
        SET IDENTITY_INSERT rcs.Dossier OFF;
        INSERT v2.DEMANDE_EDITION VALUES
            (11,1,'AMIJUD','G','P',2,72,'TEST A','RUE A',NULL,'LETTRE','A',1,2,0,'SB',NULL,'INSTANCE','INST-8',NULL),
            (12,1,'AMIJUD','G','P',1,64,'TEST A','RUE A',NULL,'ENTETE','B',1,1,0,'NORMAL',NULL,NULL,NULL,NULL),
            (13,2,'AMIJUD','G','P',1,64,'TEST A','RUE A','EDT0000000099','ENTETE','A',1,1,0,'NORMAL',NULL,'EVT_PROC','EV-1',NULL),
            (14,3,'AMIJUD','G','P',1,64,'TEST B','RUE B',NULL,'ENTETE','B',1,1,0,'NORMAL',NULL,NULL,NULL,NULL),
            (15,4,'AMIJUD','G','P',1,64,'TEST C','RUE C',NULL,'ENTETE','A',1,1,0,'NORMAL',NULL,NULL,NULL,NULL),
            (16,4,'AMIJUD','G','PT',2,64,'TEST C','RUE C',NULL,'ENTETE','B',1,1,0,'NORMAL',NULL,NULL,NULL,NULL),
            (17,5,'AMIJUD','G','P',1,8,'TEST D','RUE D',NULL,'ENTETE','B',1,1,0,'NORMAL',NULL,NULL,NULL,NULL),
            (18,5,'AUTRE','Z','P',1,64,'TEST E','RUE E',NULL,'ENTETE','A',1,1,0,'NORMAL',NULL,NULL,NULL,NULL);
        INSERT v2.LRAR_INFOS VALUES('EDT0000000099','CIPREMIUM_LRAR',0,NULL,NULL,NULL);
        INSERT v2.FILE_EDITION VALUES(3,'AMIDCA');
        INSERT v2.TRAITEMENT_EDITION VALUES(1,3,0),(2,3,1);
        INSERT v2.INFO_DESTINATAIRE VALUES(31,1,64,0,NULL,'TEST F','TEST F|| RUE F '),(32,1,64,0,'M','TEST G','RUE G'),
            (33,2,64,0,'P','TEST H','RUE H'),(34,1,64,1,'P','TEST I','RUE I');
        INSERT v2.LIGNE_EDITION VALUES(11,6,31,'DCA','A',1,0,'NORMAL',1,2,'I','0',NULL),
            (21,6,31,'ANNEXE','B',1,0,'NORMAL',0,1,'I','0',NULL),(22,7,32,'DCA','A',1,0,'NORMAL',1,1,'I','0',NULL),
            (23,7,33,'DCA','B',1,0,'NORMAL',1,1,'I','0',NULL),(24,8,34,'DCA','B',1,0,'NORMAL',1,1,'I','0',NULL);
        INSERT v2.GED_RIG VALUES('A',NULL,@a,'a.pdf','20200102','20200101'),('B',@b,NULL,'b.pdf',NULL,'20200101');
        """;
}
