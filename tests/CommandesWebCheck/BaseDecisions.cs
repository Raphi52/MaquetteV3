using System.Net;
using System.Net.Http;
using System.Net.Http.Json;
using System.Text;
using Microsoft.Data.SqlClient;
using RigV3.Contrats.EcransGeneres;
using RigV3.Contrats.EcransMain;
using RigV3.Serveur.Socle.EcransMain;

internal static partial class BancAutomate
{
    internal const string SchemaCertificats = """
        ALTER TABLE v2.PROCEDURE_COLLECTIVE ADD PRCLL_ID_DSRCS int, PRCLL_DATE_OUVERTURE datetime,
            PRCLL_NUMERO_SOURCE varchar(40), PRCLL_NUM_PC varchar(20);
        CREATE TABLE v2.ETABLISSEMENT (ETBLS_ID_ETBLS int PRIMARY KEY, ETBLS_ID_DSRCS int, ETBLS_ID_NINSC int,
            ETBLS_TYPE_ADRESSE varchar(5), ETBLS_SUPPRIME bit);
        CREATE TABLE v2.MENTION_OBSERVATION (MNTOB_ID_DSRCS int,MNTOB_ID_OBSRC int,MNTOB_CODE_MENTION varchar(10),MNTOB_DIFFUSABLE bit);
        CREATE TABLE v2.CODE_MENTION (R_CODEMENTIO_VALEUR varchar(10), R_CODEMENTIO_TYPE_MENTION varchar(10));
        """;

    // Même greffe jetable et même serveur HTTP que la passe normale. Aucun service d'impression.
    private static async Task DecisionsAsync(string connexion, HttpClient http, Func<string, (string, object?)[], Task> executer,
        Func<string, Task<string>> valeur, Func<Task<(HttpStatusCode Statut, ResultatGeste? R)>> lancer,
        Action<bool, string> exiger)
    {
        Task Sql(string sql, params (string, object?)[] p) => executer(sql, p);
        Task Regler(string code, string v) => Sql("""
            UPDATE soc.Reglage SET Valeur=@v,AuteurModif=@agent,DateModif=SYSDATETIME() WHERE Code=@c
            """, ("@v",v), ("@agent",Agent), ("@c",code));
        Task Ajouter(int id, string produit, int famille = 5, string siren = "419000005", int quantite = 2)
        {
            var reference = $"IG-CERT-{id}";
            var xml = Encoding.UTF8.GetString(Flux(reference, siren)).Replace("ET-CP", produit)
                .Replace("<nbExemplaires>1", $"<nbExemplaires>{quantite}");
            return Sql("""
                INSERT INTO v2.COMMANDE_WEB (CMDWB_ID_CMDWB, CMDWB_ORIGINE, CMDWB_REFERENCE_COMMANDE, CMDWB_NUMERO_SUIVI,
                  CMDWB_DATE_COMMANDE, CMDWB_FAMILLE, CMDWB_TYPE_PRODUIT, CMDWB_SIREN, CMDWB_NB_EXEMPLAIRES, CMDWB_FLUX, CMDWB_ETAT, CMDWB_DATE_MODIFICATION)
                VALUES (@id,'IG',@r,@r,DATEADD(day,-2,GETDATE()),@f,@p,@s,@q,@x,'A',GETDATE())
                """, ("@id", id), ("@r", reference), ("@f", famille), ("@p", produit), ("@s", siren), ("@q",quantite), ("@x", Encoding.UTF8.GetBytes(xml)));
        }
        Task<string> Pieces(int id) => valeur($"""
            SELECT CONCAT(c.CMDWB_ETAT, '|', STRING_AGG(CONCAT(e.DMNED_CODE_MAQUETTE, ':', e.DMNED_NOMBRE_EXEMPLAIRE), ',')
                WITHIN GROUP (ORDER BY e.DMNED_ID_DMNED))
            FROM v2.COMMANDE_WEB c LEFT JOIN v2.DEMANDE_EDITION e ON c.CMDWB_ID_DMND=e.DMNED_ID_DMND
            WHERE c.CMDWB_ID_CMDWB={id} GROUP BY c.CMDWB_ETAT
            """);
        async Task<CommandePreparee> Preparer(int id)
        {
            var reponse = await http.PostAsJsonAsync(RoutesEcransMain.Pour(RoutesTraitementCommandesWeb.Preparer, Greffe),
                new PreparationCommandesWeb([id]));
            reponse.EnsureSuccessStatusCode();
            return (await reponse.Content.ReadFromJsonAsync<CommandesPreparees>())!.Commandes.Single();
        }
        async Task<bool> Valider(int id, Dictionary<string, string> choix)
        {
            var reponse = await http.PostAsJsonAsync(RoutesEcransMain.Pour(RoutesTraitementCommandesWeb.Valider, Greffe),
                new GesteEcran(TypeGeste.Decider, [id.ToString()], choix) { Nom = "Valider" });
            if (reponse.StatusCode != HttpStatusCode.UnprocessableEntity) reponse.EnsureSuccessStatusCode();
            return (await reponse.Content.ReadFromJsonAsync<ResultatGeste>())!.Fait;
        }
        await Sql("""
            ALTER TABLE v2.COMMANDE_WEB ADD CMDWB_NB_EXEMPLAIRES int;
            ALTER TABLE v2.PARAMETRE_EDITION ADD PRMED_CODE_ENTITE_SOURCE varchar(16), PRMED_LISTE varchar(max);
            ALTER TABLE v2.DEMANDE_EDITION ADD DMNED_AFF_AVANT_IMPRESSION bit;
            """);
        await Sql("""
            CREATE TABLE v2.CODE_EVE_PRO (R_CODEEVEPRO_VALEUR varchar(20), R_CODEEVEPRO_TYPE_EVE_PRO varchar(20));
            CREATE TABLE v2.EVENEMENT_PROCEDURE (EVNPR_ID_EVNPR int IDENTITY PRIMARY KEY, EVNPR_NUMERO_SOURCE varchar(40),
                EVNPR_ID_PRCLL int, EVNPR_NUM_ORDRE smallint, EVNPR_CODE_EVE_PRO varchar(20), EVNPR_TYPE_EVE_PRO varchar(20),
                EVNPR_DATE datetime, EVNPR_AUTEUR varchar(100), EVNPR_TEXTE varchar(255));
            INSERT INTO v2.PARAMETRE_EDITION VALUES
                ('F','Faillite',0,'REQUI','CERT_F','FUSION_RIG','SECURISE','PROC_COLL',NULL),
                ('LF','Lettre',0,'REQUI','LETTRE_F','FUSION_RIG','NORMAL','DOSSIER_RCS',NULL),
                ('O','Opposition',0,'REQUI','CERT_O','FUSION_RIG','SECURISE','DOSSIER_RCS',NULL);
            INSERT INTO soc.Reglage(Code,Libelle,Valeur) VALUES ('CMDWEB_MAQUETTE_CERTIFICAT_FAILLITE','Certificat','F'),
                ('CMDWEB_MAQUETTE_LETTRE_FAILLITE','Lettre','LF'), ('CMDWEB_MAQUETTE_CERTIFICAT_OPPOSITION','Opposition','O');
            """);
        await Sql("""
            UPDATE v2.PROCEDURE_COLLECTIVE SET PRCLL_ID_DSRCS=3190005, PRCLL_DATE_OUVERTURE='20260503',
              PRCLL_NUMERO_SOURCE='SOURCE-CIBLE', PRCLL_NUM_PC='PC-5' WHERE PRCLL_ID_PRCLL=3191201;
            """);
        await Ajouter(3190501, "CNF");
        var manuel = await Preparer(3190501);
        exiger(manuel.Valeurs is null && !await Valider(3190501, new() { ["Dossier"]="3190005", ["CertificatDeFaillite"]="1" })
            && await Pieces(3190501) == "A|:", "contrôle manuel par défaut, aucune substitution forcée");
        await Sql("INSERT INTO soc.Reglage(Code,Libelle,Valeur) VALUES ('CMDWEB_FAILLITE_CONTROLE_MANUEL','Manuel','0')");
        var avant = await valeur("SELECT COUNT(*) FROM soc.Journal");
        var auto = await Preparer(3190501);
        exiger(auto.Valeurs is not null && await Pieces(3190501) == "A|:" && avant == await valeur("SELECT COUNT(*) FROM soc.Journal"),
            $"préparation d'une faillite avérée à blanc ({auto.Manque})");
        var passe = await lancer();
        await lancer();
        var pieces = await Pieces(3190501);
        // NéoRIG 75b5223b3, DetailCommandeWebNode.cs:2049-2056 : même si le flux indique 2,
        // la non-faillite part à un exemplaire. DocumentsValidation.cs:406-433 le reporte sur la substitution.
        exiger(passe.R is { Fait:true } && pieces == "V|LETTRE_F:1,CERT_F:1" && await valeur("""
            SELECT COUNT(*) FROM v2.DEMANDE_EDITION WHERE DMNED_CODE_MAQUETTE='CERT_F' AND DMNED_CODE_ENTITE_SOURCE='PROC_COLL'
              AND DMNED_VALEUR_ID_SOURCE='SOURCE-CIBLE' AND DMNED_TYPE_GENERATION='FUSION_RIG' AND DMNED_AFF_AVANT_IMPRESSION=1
            """) == "1" && await valeur("SELECT COUNT(*) FROM v2.EVENEMENT_PROCEDURE WHERE EVNPR_CODE_EVE_PRO='CERTFAILL' AND EVNPR_ID_PRCLL=3191201") == "1",
            $"faillite autorisée, deux passes, une seule édition et un seul événement ({pieces}, {passe.R?.Message})");

        // Une lecture indépendante de l'écran : la route du panneau relève du lot 4.
        await using var cn = new SqlConnection(connexion);
        await cn.OpenAsync();
        Task<DecisionCommandeWebLue> Lire(int id, Dictionary<string,string> choix)
            => DecisionsCommandesWeb.LireAsync(cn, id, choix, DateTime.Now, CancellationToken.None);
        async Task<string> Comptes() => await valeur("""
            SELECT CONCAT((SELECT COUNT(*) FROM v2.DEMANDE),'/',(SELECT COUNT(*) FROM v2.DEMANDE_EDITION),'/',
                (SELECT COUNT(*) FROM v2.LIGNE_EDITION),'/',(SELECT COUNT(*) FROM v2.EVENEMENT_PROCEDURE),'/',
                (SELECT COUNT(*) FROM soc.Journal))
            """);
        await Ajouter(3190502, "CNF");
        var choix = new Dictionary<string,string> { ["Dossier"]="3190005", ["Certificats"]="NonFaillite=3", ["CertificatDeFaillite"]="1" };
        await Regler("CMDWEB_FAILLITE_CONTROLE_MANUEL", "1");
        var manuelle = await Lire(3190502, choix);
        choix[ChampsDecisionCommandeWeb.Version] = manuelle.Version;
        var compte = await Comptes();
        exiger(manuelle is { FailliteAveree:true, ConfirmationRequise:true, Refus:null } && !await Valider(3190502, choix)
            && await Comptes()==compte, $"mode manuel, même la bonne version n'autorise pas une validation sans accord ({manuelle.Refus})");
        choix[ChampsDecisionCommandeWeb.Confirmation] = "1";
        var implicite = new Dictionary<string, string>(choix);
        implicite.Remove("CertificatDeFaillite");
        exiger(!await Valider(3190502, implicite) && await Comptes()==compte && await Pieces(3190502)=="A|:",
            "la confirmation seule ne choisit pas la faillite à la place du greffier");
        await Sql("UPDATE v2.PROCEDURE_COLLECTIVE SET PRCLL_NUMERO_SOURCE='AUTRE-SOURCE' WHERE PRCLL_ID_PRCLL=3191201");
        exiger(!await Valider(3190502, choix) && await Comptes()==compte, "changement de procédure après confirmation refusé sans écriture");
        choix[ChampsDecisionCommandeWeb.Version] = (await Lire(3190502,choix)).Version;
        exiger(await Valider(3190502, choix) && await Pieces(3190502)=="V|LETTRE_F:3,CERT_F:3"
            && !await Valider(3190502, choix), "confirmation manuelle valable, trois exemplaires, double validation refusée");

        await Regler("CMDWEB_FAILLITE_CONTROLE_MANUEL", "0");
        await Ajouter(3190509, "CNF");
        await Sql("""
            INSERT INTO v2.PROCEDURE_COLLECTIVE (PRCLL_ID_PRCLL,PRCLL_ID_RPRTR,PRCLL_ID_DSRCS,PRCLL_ETAT_PC,
                PRCLL_DATE_OUVERTURE,PRCLL_NUMERO_SOURCE,PRCLL_NON_DIFFUSABLE)
            VALUES (3191202,3190005,3190005,'N','20260504','PLUS-RECENTE',0)
            """);
        var reserve = await Lire(3190509, choix);
        compte = await Comptes();
        choix[ChampsDecisionCommandeWeb.Version] = reserve.Version;
        choix.Remove(ChampsDecisionCommandeWeb.Confirmation);
        exiger(reserve is { FailliteAveree:false, FaillitePossible:true, ConfirmationRequise:true, Refus:null }
            && (await Preparer(3190509)).Valeurs is null && !await Valider(3190509, choix) && await Comptes()==compte,
            "deux procédures, la plus récente non diffusable : aucune faillite automatique ni acceptation implicite");
        choix[ChampsDecisionCommandeWeb.Confirmation] = "1";
        exiger(!await Valider(3190509, new(choix) { ["CertificatDeFaillite"]="0" }) && await Comptes()==compte
            && await Valider(3190509, choix) && await Pieces(3190509)=="V|LETTRE_F:3,CERT_F:3"
            && await valeur("SELECT COUNT(*) FROM v2.EVENEMENT_PROCEDURE WHERE EVNPR_ID_PRCLL=3191202")=="1",
            "réserve confirmée pour la faillite uniquement, procédure la plus récente");
        await Sql("UPDATE v2.PROCEDURE_COLLECTIVE SET PRCLL_ID_RPRTR=3190004,PRCLL_ID_DSRCS=3190004 WHERE PRCLL_ID_PRCLL=3191202");

        await Ajouter(3190503, "CNF", siren:"419000001");
        await Sql("UPDATE rec.DossierRcs SET DateRadiation='20260901' WHERE Id=3190001");
        Dictionary<string,string> negatif = new() { ["Dossier"]="3190001", ["Certificats"]="NonFaillite=1", ["CertificatDeFaillite"]="0" };
        var radiation = await Lire(3190503, negatif);
        exiger(radiation is { FailliteAveree:false, FaillitePossible:false, ConfirmationRequise:true }
            && !await Valider(3190503, new(negatif) { ["CertificatDeFaillite"]="1", [ChampsDecisionCommandeWeb.Confirmation]="1",
                [ChampsDecisionCommandeWeb.Version]=radiation.Version }), "une radiation seule ne permet pas de confirmer une faillite");
        await Sql("UPDATE rec.DossierRcs SET DateRadiation=NULL WHERE Id=3190001");
        await Ajouter(3190504, "CNF");
        // ProcedureDeLaCibleQuery.cs:24-33 cherche par dossier, même si le lien au répertoire est incohérent.
        // Surtout ne pas rétrograder vers la procédure plus ancienne qui, elle, est diffusable.
        await Sql("UPDATE v2.PROCEDURE_COLLECTIVE SET PRCLL_ID_DSRCS=3190005 WHERE PRCLL_ID_PRCLL=3191202");
        var incoherent = await Lire(3190504, choix);
        exiger(incoherent is { Refus:not null, FailliteAveree:false } && (await Preparer(3190504)).Valeurs is null
            && await Pieces(3190504)=="A|:", "procédure récente au répertoire incohérent : aucune reprise de la précédente");
        await Sql("UPDATE v2.PROCEDURE_COLLECTIVE SET PRCLL_ID_DSRCS=3190004 WHERE PRCLL_ID_PRCLL=3191202");
        await Sql("UPDATE v2.PROCEDURE_COLLECTIVE SET PRCLL_NUMERO_SOURCE=NULL WHERE PRCLL_ID_PRCLL=3191201");
        var sansSource = await Lire(3190504, choix);
        exiger(sansSource is { Refus:not null, FailliteAveree:false, FaillitePossible:false }
            && !await Valider(3190504, choix) && await Pieces(3190504)=="A|:", "numéro source absent : aucun certificat forcé");
        await Sql("UPDATE v2.PROCEDURE_COLLECTIVE SET PRCLL_NUMERO_SOURCE='SOURCE-CIBLE' WHERE PRCLL_ID_PRCLL=3191201");
        await Sql("UPDATE v2.PROCEDURE_COLLECTIVE SET PRCLL_NON_DIFFUSABLE=NULL WHERE PRCLL_ID_PRCLL=3191201");
        exiger((await Lire(3190504,choix)) is { Refus:not null, FailliteAveree:false }
            && (await Preparer(3190504)).Valeurs is null, "diffusion inconnue : ni faillite d'office ni négatif");
        await Sql("UPDATE v2.PROCEDURE_COLLECTIVE SET PRCLL_NON_DIFFUSABLE=0 WHERE PRCLL_ID_PRCLL=3191201");
        await Sql("UPDATE v2.COMMANDE_WEB SET CMDWB_SIREN='419000003' WHERE CMDWB_ID_CMDWB=3190504");
        var ecart = await Lire(3190504, choix);
        exiger(ecart is { FailliteAveree:false, ConfirmationRequise:true, Refus:null } && !await Valider(3190504, choix)
            && await Pieces(3190504)=="A|:", "SIREN divergent : réserve, impossible de réutiliser l'accord précédent");
        await Sql("UPDATE v2.COMMANDE_WEB SET CMDWB_SIREN='419000005' WHERE CMDWB_ID_CMDWB=3190504");
        await Sql("UPDATE v2.PROCEDURE_COLLECTIVE SET PRCLL_ID_DSRCS=3190003 WHERE PRCLL_ID_PRCLL=3191201");
        var autre = await Lire(3190504, choix);
        exiger(autre is { FailliteAveree:false, FaillitePossible:false, Refus:not null }, "procédure d'un autre dossier : aucune substitution");
        await Sql("UPDATE v2.PROCEDURE_COLLECTIVE SET PRCLL_ID_DSRCS=3190005 WHERE PRCLL_ID_PRCLL=3191201");
        await Regler("CMDWEB_MAQUETTE_CERTIFICAT_FAILLITE", "INCONNU");
        compte = await Comptes();
        var sansModele = await Lire(3190504, choix);
        exiger(sansModele.Refus?.Contains("INCONNU")==true && !await Valider(3190504, choix) && await Comptes()==compte
            && await Pieces(3190504)=="A|:", "maquette absente : commande, demandes, journal, événement et éditions inchangés");

        await Sql("""
            CREATE TABLE v2.PASSAGE_CFE(PSSGC_ID_PSSCF int PRIMARY KEY,PSSGC_DATE_CFE datetime);
            CREATE TABLE v2.DEPOT_RCS(DPTRC_ID_DPTRC int PRIMARY KEY,DPTRC_NUM_DEPOT varchar(20),DPTRC_DATE datetime);
            CREATE TABLE v2.EVENEMENT_RCS(EVNRC_ID_ACTRC int,EVNRC_NUM_ORDRE int,EVNRC_CODE_EVENEMENT_RCS varchar(10),EVNRC_DATE_EFFET datetime);
            CREATE TABLE v2.INSCRIPTION_RCS(INSRC_ID_INSRC int,INSRC_NUM_CHRONO varchar(30),INSRC_DATE_FORMALITE datetime);
            CREATE TABLE v2.BODACC(BDCCR_ID_BDCRC int,BDCCR_DATE_PUBLICITE datetime);
            CREATE TABLE v2.BODACC_RCS_XML(BDCRCX_ID_BDCRC int);
            INSERT INTO v2.PASSAGE_CFE VALUES (1,DATEADD(day,-8,GETDATE())),(2,GETDATE()),(3,DATEADD(day,-30,GETDATE()));
            INSERT INTO v2.DEPOT_RCS VALUES (1,'DEP1',GETDATE());
            INSERT INTO rec.ActionRegistre(IdDossier,IdPassageCfe,IdDepot,CodeProcessus,EtatInfo,EtatAction,SurNotification)
                VALUES (3190001,1,1,'REQUI','C','C',0),(3190003,2,NULL,'REQUI','C','C',0),(3190001,3,NULL,'REQUI','C','C',0);
            INSERT INTO v2.EVENEMENT_RCS SELECT Id,1,'RCAP',GETDATE() FROM rec.ActionRegistre WHERE IdPassageCfe=1;
            INSERT INTO v2.CODE_MODELE_DOC VALUES ('CNO_RC_TEST','Non-opposition'),('CNO_SANS_TEST','Sans opération');
            INSERT INTO soc.Reglage(Code,Libelle,Valeur) VALUES ('CERTIF_NON_OPPOSITION_DELAI_NB_JOURS','Seuil','9'),
                ('CMDWEB_MAQUETTE_CNO_RC','RC','CNO_RC_TEST'), ('CMDWEB_MAQUETTE_CNO_RC_SANS_OPERATION','RC sans opération','CNO_SANS_TEST');
            """);
        await Ajouter(3190505,"CNO-RC",13,"419000001");
        Dictionary<string,string> cno = new() { ["Dossier"]="3190001", ["Quantite"]="2" };
        var tot = await Lire(3190505,cno);
        cno[ChampsDecisionCommandeWeb.Version] = tot.Version;
        exiger(tot is { Jours:8, Seuil:9, ConfirmationRequise:true, Refus:null } && !await Valider(3190505,cno)
            && (await Preparer(3190505)).Valeurs is null, $"J-1, dernière formalité de la bonne entreprise, réserve ({tot.Refus})");
        var travail = await DecisionsCommandesWeb.LireAsync(cn,3190505,cno,tot.DateTravail.AddDays(1).ToDateTime(TimeOnly.MinValue),CancellationToken.None);
        exiger(travail is { Jours:9, Seuil:9, ConfirmationRequise:false, Refus:null } && travail.Version!=tot.Version,
            "le délai et la version suivent la date locale fournie au contrôle");
        await Sql("UPDATE v2.PASSAGE_CFE SET PSSGC_DATE_CFE=DATEADD(day,-9,GETDATE()) WHERE PSSGC_ID_PSSCF=1");
        cno[ChampsDecisionCommandeWeb.Confirmation] = "1";
        exiger(!await Valider(3190505,cno), "la confirmation d'un délai périmé est refusée");
        cno.Remove(ChampsDecisionCommandeWeb.Confirmation);
        var seuil = await Lire(3190505,cno);
        cno[ChampsDecisionCommandeWeb.Version] = seuil.Version;
        exiger(seuil is { Jours:9, ConfirmationRequise:false, Refus:null } && await Valider(3190505,cno)
            && await Pieces(3190505)=="V|EFORMA1_3_IMP:1,CNO_RC_TEST:2", $"au seuil, modèle et quantités du CNO ({seuil.Refus})");
        await Ajouter(3190506,"CNO-RC",13,"419000001");
        await Sql("UPDATE v2.PASSAGE_CFE SET PSSGC_DATE_CFE=DATEADD(day,-10,GETDATE()) WHERE PSSGC_ID_PSSCF=1");
        var apres = await Preparer(3190506);
        exiger(apres.Decision is { Jours:10, ConfirmationRequise:false } && apres.Valeurs?["Quantite"]=="2",
            $"J+1, contrôle rejoué à blanc ({apres.Manque})");
        await Ajouter(3190513,"CNO-RC",13,"419000001");
        var automatique = await Preparer(3190513);
        exiger(automatique.Valeurs is not null && await Valider(3190513,automatique.Valeurs)
            && await Pieces(3190513)=="V|EFORMA1_3_IMP:1,CNO_RC_TEST:2",
            "après le seuil, les valeurs préparées produisent les deux exemplaires commandés");
        await Sql("UPDATE rec.ActionRegistre SET IdPassageCfe=NULL,IdDepot=NULL WHERE IdDossier=3190001");
        var absent = await Lire(3190506,cno);
        cno[ChampsDecisionCommandeWeb.Version] = absent.Version;
        exiger(absent is { DerniereFormalite:null, Jours:null, ConfirmationRequise:true } && !await Valider(3190506,cno),
            "absence de formalité : aucune acceptation automatique");
        cno[ChampsDecisionCommandeWeb.Confirmation] = "1";
        exiger(await Valider(3190506,cno) && await Pieces(3190506)=="V|EFORMA1_3_IMP:1,CNO_SANS_TEST:2",
            "réserve confirmée, maquette sans opération");
        await Ajouter(3190507,"CNO-RC",13,"419000001");
        cno[ChampsDecisionCommandeWeb.Opposition] = "1";
        cno[ChampsDecisionCommandeWeb.Version] = (await Lire(3190507,cno)).Version;
        exiger(await Valider(3190507,cno) && await Pieces(3190507)=="V|EFORMA1_3_IMP:1,CERT_O:2",
            "opposition confirmée, remplace le CNO et garde la lettre");
        await Ajouter(3190508,"CNO-IP",13,"419000001");
        exiger(!await Valider(3190508,cno) && await Pieces(3190508)=="A|:", "CNO-IP hors écran, même avec opposition");

        await Ajouter(3190510,"CNO-FS",13,"419000001");
        await Sql("""
            INSERT INTO v2.CODE_MODELE_DOC VALUES ('FS_TEST','Fusion');
            INSERT INTO soc.Reglage(Code,Libelle,Valeur) VALUES ('CMDWEB_MAQUETTE_CNO_FS','Fusion','FS_TEST');
            INSERT INTO v2.BODACC VALUES (2,GETDATE());
            INSERT INTO v2.BODACC_RCS_XML VALUES (2);
            UPDATE rec.ActionRegistre SET IdAnnonceBodacc=2,IdPassageCfe=3 WHERE IdDossier=3190001;
            INSERT INTO v2.EVENEMENT_RCS SELECT Id,2,'PFU',GETDATE() FROM rec.ActionRegistre WHERE IdDossier=3190001;
            """);
        Dictionary<string,string> fusion = new() { ["Dossier"]="3190001", ["Quantite"]="2" };
        var projets = await Lire(3190510,fusion);
        exiger(projets.Projets.Length==2 && projets.Refus is not null && !await Valider(3190510,fusion),
            $"deux projets de fusion : aucun choix imposé ({projets.Refus})");
        fusion[ChampsDecisionCommandeWeb.Projet] = projets.Projets.Last().Cle;
        var projet = await Lire(3190510,fusion);
        fusion[ChampsDecisionCommandeWeb.Version] = projet.Version;
        fusion[ChampsDecisionCommandeWeb.Confirmation] = "1";
        exiger(projet.ConfirmationRequise && !await Valider(3190510,new(fusion) { [ChampsDecisionCommandeWeb.Projet]=projets.Projets.First().Cle })
            && await Valider(3190510,fusion) && await Pieces(3190510)=="V|EFORMA1_3_IMP:1,FS_TEST:2"
            && await valeur("SELECT COUNT(*) FROM v2.DEMANDE_EDITION WHERE DMNED_CODE_MAQUETTE='FS_TEST' AND DMNED_AFF_AVANT_IMPRESSION=1")=="1",
            "fusion : confirmation liée au projet, arrêt pour report avant impression");
        await Ajouter(3190511,"CNO-RC",13,"419000001");
        await Sql("UPDATE v2.COMMANDE_WEB SET CMDWB_DATE_COMMANDE=DATEADD(day,1,GETDATE()) WHERE CMDWB_ID_CMDWB=3190511");
        cno.Remove(ChampsDecisionCommandeWeb.Opposition);
        var futur = await Lire(3190511,cno);
        exiger(futur is { Refus:not null, Jours:30 } && !await Valider(3190511,cno) && await Pieces(3190511)=="A|:",
            "date de commande future : un refus ne se confirme pas");

        await Ajouter(3190514,"CNO-RC",13,"419000001");
        cno.Remove(ChampsDecisionCommandeWeb.Confirmation);
        cno[ChampsDecisionCommandeWeb.Version] = (await Lire(3190514,cno)).Version;
        await Sql("UPDATE v2.COMMANDE_WEB SET CMDWB_FAMILLE=2 WHERE CMDWB_ID_CMDWB=3190514");
        compte = await Comptes();
        exiger(!await Valider(3190514,new(cno) { ["Types"]="N" }) && await Comptes()==compte && await Pieces(3190514)=="A|:",
            "famille modifiée après contrôle : aucune validation comme état d'endettement");

        await Ajouter(3190515,"CNO-TUP",13,"419000001");
        await Sql("""
            CREATE TABLE v2.INSCRIT_PM(INSPM_ID_DSRCS int,INSPM_DISSO_JAL_DATE datetime,INSPM_JOURNAL_ANNONCES varchar(10));
            CREATE TABLE v2.JOURNAL_ANNONCES(R_JOURNALANN_VALEUR varchar(10));
            INSERT INTO v2.JOURNAL_ANNONCES VALUES ('JAL1');
            INSERT INTO v2.INSCRIT_PM VALUES (3190001,NULL,'JAL1');
            INSERT INTO v2.EVENEMENT_RCS SELECT MIN(Id),3,'TUPA',GETDATE() FROM rec.ActionRegistre WHERE IdDossier=3190001;
            INSERT INTO v2.CODE_MODELE_DOC VALUES ('TUP_TEST','Transmission');
            INSERT INTO soc.Reglage(Code,Libelle,Valeur) VALUES ('CMDWEB_MAQUETTE_CNO_TUP','TUP','TUP_TEST');
            """);
        Dictionary<string,string> tup = new() { ["Dossier"]="3190001", ["Quantite"]="2", [ChampsDecisionCommandeWeb.Publication]="JAL" };
        var jal = await Lire(3190515,tup);
        var bodacc = await Lire(3190515,new(tup) { [ChampsDecisionCommandeWeb.Publication]="BODACC" });
        tup[ChampsDecisionCommandeWeb.Version] = jal.Version;
        exiger(jal is { ConfirmationRequise:true, Refus:null } && jal.Pieces.Any(p => p.AvantImpression && p.Maquette=="TUP_TEST")
            && bodacc is { ConfirmationRequise:false, Refus:null } && bodacc.Version!=jal.Version && !await Valider(3190515,tup),
            $"TUP : publication au journal incomplète à confirmer, publication BODACC distincte ({jal.Refus}, {bodacc.Refus})");
        tup[ChampsDecisionCommandeWeb.Confirmation] = "1";
        exiger(await Valider(3190515,tup) && await Pieces(3190515)=="V|EFORMA1_3_IMP:1,TUP_TEST:2"
            && await valeur("SELECT COUNT(*) FROM v2.DEMANDE_EDITION WHERE DMNED_CODE_MAQUETTE='TUP_TEST' AND DMNED_AFF_AVANT_IMPRESSION=1")=="1",
            "TUP confirmée : deux exemplaires et relecture obligatoire avant impression");

        await Ajouter(3190512,"CNF",siren:"419000001");
        await Sql("""
            INSERT INTO v2.CODE_MODELE_DOC VALUES ('CETBNQ_1_IMP','Non-inscription établissement');
            INSERT INTO v2.ETABLISSEMENT VALUES (1,3190001,NULL,'APA',0),(2,3190001,NULL,'APA',0);
            """);
        Dictionary<string,string> rcs = new() { ["Dossier"]="3190001", ["Certificats"]="NonFaillite=0;NonRcs=2", ["CertificatDeFaillite"]="0" };
        var ferme = await Lire(3190512, new(rcs) { [ChampsDecisionCommandeWeb.Etablissement]="2" });
        exiger(ferme.Refus is not null && ferme.Pieces.Length == 0,
            "non-inscription RCS désactivée au greffe : un établissement choisi ne suffit pas");
        await Sql("INSERT INTO soc.Reglage(Code,Libelle,Valeur) VALUES ('CERTIF_NON_RCS_RSAC_ACTIF','Certificats RCS et RSAC','1')");
        exiger((await Lire(3190512,rcs)).Refus is not null, "aucun établissement imposé entre deux possibles");
        rcs[ChampsDecisionCommandeWeb.Etablissement] = "2";
        rcs[ChampsDecisionCommandeWeb.Version] = (await Lire(3190512,rcs)).Version;
        await Sql("UPDATE v2.ETABLISSEMENT SET ETBLS_TYPE_ADRESSE='APE' WHERE ETBLS_ID_ETBLS=2");
        exiger(!await Valider(3190512,rcs) && await Pieces(3190512)=="A|:", "établissement modifié après lecture, refus intégral");
        rcs[ChampsDecisionCommandeWeb.Version] = (await Lire(3190512,rcs)).Version;
        exiger(await Valider(3190512,rcs) && await Pieces(3190512)=="V|EFORMA1_3_IMP:1,CETBNQ_1_IMP:2"
            && await valeur("""
                SELECT p.PSDVR_VALEUR_VARIABLE FROM v2.PSEUDO_VARIABLE p JOIN v2.COMMANDE_WEB w ON w.CMDWB_ID_DMND=p.PSDVR_ID_DEMANDE
                WHERE w.CMDWB_ID_CMDWB=3190512 AND p.PSDVR_NOM_VARIABLE='ETBLS_PARUTION'
                """)=="2", "non-inscription RCS sur l'établissement choisi, deux exemplaires");
    }
}
