using System.Text.Json;
using RigV3.Base;
using RigV3.Contrats.EcransGeneres;
using RigV3.Contrats.EcransMain;
using RigV3.Serveur.Socle.EcransMain;

internal static class BancEnveloppes
{
    // Colonnes du circuit réel de validation. BaseDocuments.cs:119-190 et ReglesRec001.cs:29 (c0cf8be3).
    private const string Jeu = """
        CREATE TABLE v2.AFFAIRE (AFFRE_ID_AFFRE int IDENTITY PRIMARY KEY, AFFRE_DATE_CREATION datetime);
        CREATE TABLE v2.DEMANDE (DMND_ID_DMND int IDENTITY(1000,1) PRIMARY KEY, DMND_NUM_DEMANDE varchar(11) NOT NULL,
            DMND_NOM varchar(255), DMND_NOM_UTILISATEUR varchar(255), DMND_ID_UTLST int, DMND_NUM_INDICATIF varchar(14),
            DMND_ETAT_DEMANDE char(1) NOT NULL, DMND_EN_COURS bit NOT NULL, DMND_CODE_PROSS varchar(40), DMND_ID_AFFRE int,
            DMND_DATE_CREATION datetime, DMND_ID_DSRCS int, DMND_ID_AUTRE int, DMND_ID_DMND_MERE int);
        CREATE TABLE v2.PARAMETRE_EDITION (PRMED_CODE varchar(40) PRIMARY KEY, PRMED_LIBELLE varchar(100),
            PRMED_RECTO_VERSO bit, PRMED_CODE_PROCESSUS varchar(40), PRMED_CODE_MAQUETTE varchar(40),
            PRMED_TYPE_GENERATION varchar(15), PRMED_TYPE_PAPIER varchar(10));
        INSERT v2.PARAMETRE_EDITION VALUES ('LOT2_ETAT_END_RSM','Etat',1,'ETAT_ENDETTEMENT','LOT2_ETAT_END_RSM','FUSION_RIG','SECURISE');
        CREATE TABLE v2.CODE_MODELE_DOC (R_CODEMODELE_VALEUR varchar(50) PRIMARY KEY, R_CODEMODELE_LIBELLE_ECRAN varchar(35));
        CREATE TABLE v2.INFO_DESTINATAIRE (INFDS_ID_INFDS int IDENTITY PRIMARY KEY, INFDS_TRANSMISSION varchar(3),
            INFDS_NOM_DESTINATAIRE varchar(255), INFDS_BLOC_ADRESSE varchar(800), INFDS_CODE_POSTAL varchar(9), INFDS_LOCALITE_POSTALE varchar(35));
        CREATE TABLE v2.LIGNE_EDITION (LGEDT_ID_LGEDT int IDENTITY PRIMARY KEY, LGEDT_ID_DMND int,
            LGEDT_CODE_MODELE_DOC varchar(50), LGEDT_TRANSMISSION varchar(3), LGEDT_NUM_ORDRE smallint, LGEDT_NOMBRE smallint,
            LGEDT_ETAT_EDT char(1), LGEDT_ETAT char(1), LGEDT_ETAT_TRS char(1), LGEDT_SCEAU varchar(100),
            LGEDT_IMP_BAC varchar(20), LGEDT_DESTINATION_PHYSIQUE varchar(255), LGEDT_RECTO_VERSO bit, LGEDT_ID_INFDS int, LGEDT_ID_UTLST int);
        CREATE TABLE v2.DEMANDE_EDITION (DMNED_ID_DMNED int IDENTITY PRIMARY KEY, DMNED_ID_DMND int NOT NULL,
            DMNED_DATE_CREATION datetime, DMNED_PHASE_TRAITEMENT varchar(10), DMNED_LIBELLE_DOCUMENT varchar(255),
            DMNED_CODE_MAQUETTE varchar(40), DMNED_TYPE_PAPIER varchar(10), DMNED_NOMBRE_EXEMPLAIRE smallint,
            DMNED_ID_LGEDT int, DMNED_CODE_PROCESSUS varchar(40), DMNED_TYPE_GENERATION varchar(32),
            DMNED_PARAMETRE_GENERATION varchar(max), DMNED_CODE_ENTITE_SOURCE varchar(16), DMNED_VALEUR_ID_SOURCE varchar(40),
            DMNED_LIBELLE_SOURCE varchar(max), DMNED_LES_NUMEROS varchar(128), DMNED_DESIGNATION_DESTINATAIRE varchar(255),
            DMNED_BLOC_ADRESSE_DESTINATAIRE varchar(800), DMNED_IMPRIMANTE varchar(255), DMNED_LOT varchar(255),
            DMNED_NUM_GROUPE varchar(40), DMNED_IMPRESSION bit, DMNED_EMAIL_TYPE varchar(40), DMNED_ADRESSE_MAIL_DESTINATAIRE varchar(1000));
        CREATE TABLE v2.COMMANDE_ETAT_ENDETTEMENT (CMDEND_ID_CMDEND int IDENTITY PRIMARY KEY, CMDEND_ID_ENTRP int,
            CMDEND_ID_DMND int NOT NULL, CMDEND_TYPE_INS_CMND varchar(max), CMDEND_KBIS bit NOT NULL, CMDEND_ETAT_TRAITEMENT varchar(2),
            CMDEND_ORIGINE varchar(50), CMDEND_ID_DBEND int, CMDEND_ID_ADRBS_CONCERNANT int, CMDEND_CERTIF_NON_FAILLITE bit NOT NULL);
        CREATE TABLE v2.LOT (LOT_NOM varchar(255) PRIMARY KEY, LOT_NOM_IMPRIMANTE varchar(255));
        -- BaseDocuments.cs:158-163,193-195. Aucune relève de la file sur cette base jetable.
        CREATE TABLE v2.DEMANDE_EDITION_EMAIL (DMEEE_ID_DMEEE int IDENTITY PRIMARY KEY, DMEEE_ID_DMNED int NOT NULL,
            DMEEE_TYPE varchar(40) NOT NULL, DMEEE_SUJET varchar(200) NOT NULL, DMEEE_CORPS varchar(4000) NOT NULL,
            DMEEE_FROM varchar(200), DMEEE_COPY_TO varchar(max), DMEEE_CORPS_HTML bit NOT NULL, DMEEE_TO varchar(max),
            DMEEE_DATE_CREATION datetime NOT NULL, DMEEE_DATE_ENVOI datetime, DMEEE_IS_ENVOI_MAIL_FORMAT_ORIGINE bit NOT NULL);
        INSERT soc.ModeleMessage (Type,Sujet,Corps,CorpsHtml,Lot1,UtilisableEnSaisie)
            VALUES ('RCS','Etat','Test',0,1,1), ('RCS_LETTRE','Lettre','Test',0,1,1);
        INSERT v2.LOT VALUES ('FILE_BANC','IMP_TEST');
        CREATE TABLE v2.GROUPE_IMPRESSION (GPIMP_NUM_GROUPE varchar(40) PRIMARY KEY, GPIMP_NOM_LOT varchar(255),
            GPIMP_DATE_DEBUT datetime, GPIMP_DATE_FIN datetime, GPIMP_NOM_IMPRIMANTE varchar(255), GPIMP_PHASE_TRAITEMENT varchar(10));
        INSERT num.Compteur (Type, Annee, Structure, CodageAnnee, Lettre, TailleChrono, Debut) VALUES ('DMD',YEAR(GETDATE()),'LAQC',2,'D',5,1);
        INSERT soc.Reglage (Code, Libelle, Valeur) VALUES ('NOM_FICHIER_SIGNATURE','Signature','Signature'),
            ('REQUI_EDITION','Edition REQUI','1'),('REQUI_FILE_AMITEL','File Amitel','FILE_BANC');
        INSERT INTO ref.FormeJuridique (Code) SELECT 'RL' WHERE NOT EXISTS (SELECT 1 FROM ref.FormeJuridique WHERE Code='RL');
        INSERT rcs.Personne (Nature) VALUES ('Morale');
        INSERT rcs.Identite (IdPersonne,SirenDeclare,Denomination,FormeJuridique) VALUES (SCOPE_IDENTITY(),'418000001','ENTREPRISE TEST','RL');
        INSERT rec.DossierRcs (IdEntreprise,TypeRcs,NumeroGestion,Siren,DateImmatriculation,MotifImmatriculation,
            ProvisoirementSans,CompteurMaj,DateMaj,EtatDossier,EtatInfo,InscritRegistreMetiers,ModificationInterne,
            SirenProvisoire,Accre,AutoEntrepreneur,Eirl,AutoEntrepreneurRegularise)
            VALUES (SCOPE_IDENTITY(),'B1','2019B18001','418000001','20190312','C',0,0,'20190312','A','C',0,0,0,0,0,0,0);
        UPDATE v2.COMMANDE_WEB SET CMDWB_ETAT='V';
        INSERT v2.COMMANDE_WEB
            SELECT n,100+n,g,o,ref,'20261001',2,CMDWB_FLUX,NULL,NULL,NULL,etat,NULL,GETDATE()
            FROM v2.COMMANDE_WEB CROSS JOIN (VALUES
                (2,'9321','IG','REF1','V'),(3,'9321','IG','REF1','A'),(4,'9321','IG','REF1','T'),
                (5,'9321','IG','REF1','R'),(6,'9321','IG','REF1','V'),(7,'9321','IG','REF1','V'),
                (8,'9321','SL','REF1','V'),(9,'9322','IG','REF1','V'),(10,'9321','IG','ref1','V'),
                (11,'9321','MAN','REF1','V')) t(n,g,o,ref,etat);
        SET IDENTITY_INSERT v2.DEMANDE ON;
        INSERT v2.DEMANDE (DMND_ID_DMND,DMND_NUM_DEMANDE,DMND_ETAT_DEMANDE,DMND_EN_COURS,DMND_CODE_PROSS,DMND_ID_DSRCS,DMND_NUM_INDICATIF)
            SELECT CMDWB_ID_DMND,CONCAT('D',CMDWB_ID_DMND),'V',0,'CMD_WEB',d.Id,d.NumeroGestion
            FROM v2.COMMANDE_WEB CROSS JOIN rec.DossierRcs d;
        SET IDENTITY_INSERT v2.DEMANDE OFF;
        INSERT v2.DEMANDE_EDITION (DMNED_ID_DMND,DMNED_CODE_MAQUETTE) VALUES (106,'EXISTANTE');
        """;

    public static async Task JouerAsync(Action<bool, string> exiger, string racine)
    {
        await using var b = await BaseJetable.CreerAsync("CwEnveloppes");
        var db = await BaseLivraison.CreerAsync(b,racine);
        const string g = BaseLivraison.Greffe;
        await db.AdresserAsync(1,"9317");
        var correction = new AdresseLivraison("BAT B","7 voie hors liste","LES PRES","42","38001","HORS LISTE","FRA");
        exiger((await db.Jouer(1,(geste,ct) => AdressesCommandesWeb.CorrigerAsync(geste,g,new(1,null,correction),ct))).Fait,
            "adresse corrigée avant validation pour le greffe fusionné");
        await db.Sql(Jeu);
        await db.AdresserAsync(2,"9999");
        await db.AdresserAsync(3,"4242");
        await db.AdresserAsync(4,null);
        Task<ResultatGeste> Envoyer(int id, string greffe = g, bool auto = false)
            => db.Jouer(id,(geste,ct) => EcritureCommandesWeb.EnvoyerEnveloppeAsync(geste,greffe,new(id),ct,attendreLeGroupe:auto));
        exiger(!(await Envoyer(1)).Fait && !(await Envoyer(11)).Fait, "sans choix validés ou au guichet, aucune mise en file");
        foreach (var id in new[] { 1, 2, 8, 10 })
        {
            var choix = new Dictionary<string, string>
            {
                [RoutesTraitementCommandesWeb.ChampTypes] = "N,V",
                [RoutesTraitementCommandesWeb.ChampQuantite] = id == 1 ? "2" : "1",
                [RoutesEnvoisCommandesWeb.ChampEnvois] = JsonSerializer.Serialize(new EnvoiDocument[]
                {
                    new(EcritureCommandesWeb.MaquetteLettre, "Lettre", "RCS_LETTRE", $"lettre{id}@example.invalid"),
                    new(EcritureCommandesWeb.MaquetteEtatEndettement, "Etat", "RCS", $"piece{id}@example.invalid")
                })
            };
            var memorise = await db.Jouer(id, (geste,ct) => EcritureCommandesWeb.RetenirEditionAsync(geste,g,id,100+id,ct), choix);
            exiger(memorise.Fait, $"pièces retenues pour {id} ({memorise.Message})");
        }
        await using var cn = await db.OuvrirAsync();
        Task<EnveloppeCommandeLue?> Lire() => EcritureCommandesWeb.LireEnveloppeAsync(cn,db.Agent,g,1,default);
        exiger(await Lire() is { Nombre:7, EditionsEnFile:1, Membres:[1,2,3,4,5,6,7], RestentATraiter:2, Pretes:2, SansPieces:1, PeutEnvoyer:true },
            "proposition relue, commande déjà éditée exclue et pièces inconnues distinguées");
        exiger(!(await Envoyer(1,auto:true)).Fait, "l'envoi automatique attend la fin des traitements");
        exiger(!(await db.Jouer(1,(geste,ct) => EcritureCommandesWeb.EnvoyerEnveloppeAsync(geste,g,new(2),ct))).Fait,
            "identifiant différent du geste refusé");
        exiger(!(await Envoyer(1,"9322")).Fait && !(await Envoyer(9)).Fait, "greffe autre que la commande ou le compte refusé");
        await db.Sql("UPDATE soc.Compte SET Desactive=1");
        exiger(!(await Envoyer(1)).Fait,"compte désactivé refusé");
        await db.Sql("UPDATE soc.Compte SET Desactive=0");
        await db.Sql("UPDATE soc.Reglage SET Valeur='ABSENTE', AuteurModif='BANC', DateModif=GETDATE() WHERE Code='REQUI_FILE_AMITEL'");
        exiger(!(await Envoyer(1)).Fait && await db.Sql("SELECT COUNT(*) FROM v2.DEMANDE") is 11 &&
            await db.Sql("SELECT COUNT(*) FROM v2.DEMANDE_EDITION") is 1, "file absente, aucune demande mère ni édition partielle");
        await db.Sql("UPDATE soc.Reglage SET Valeur='FILE_BANC', AuteurModif='BANC', DateModif=GETDATE() WHERE Code='REQUI_FILE_AMITEL'");
        var resultats = await Task.WhenAll(Envoyer(1), Envoyer(2));
        exiger(resultats.Count(x => x.Fait) == 1 && resultats.Single(x => x.Fait) is { Avertissement:true, Ids:["1","2"] } ok &&
            ok.Message.Contains("en file", StringComparison.OrdinalIgnoreCase) && ok.Message.Contains("7"),
            "deux appels concurrents, une seule mise en file : " + string.Join(" / ", resultats.Select(x => x.Message)));
        exiger(await Lire() is { Pretes:0, EditionsEnFile:3, PeutEnvoyer:false, SansPieces:1, RestentATraiter:2 }, "statut relu après mise en file");
        exiger(!(await Envoyer(2)).Fait && await db.Sql("SELECT COUNT(*) FROM v2.DEMANDE_EDITION") is 4,
            "répétition sans duplication de la lettre ni des deux pièces");
        exiger(await db.Sql("""
            SELECT COUNT(*) FROM v2.DEMANDE d JOIN v2.DEMANDE_EDITION e ON e.DMNED_ID_DMND=d.DMND_ID_DMND_MERE
            WHERE e.DMNED_CODE_MAQUETTE='EFORMA1_3_IMP' AND d.DMND_ID_DMND IN (101,102)
            """) is 2 && await db.Sql("SELECT COUNT(*) FROM v2.DEMANDE WHERE DMND_ID_DMND_MERE IS NOT NULL") is 2,
            "une lettre sur la demande mère des deux seules commandes prêtes");
        // RigV3Desktop daf4571d, EcritureCommandesWeb.cs:486-497,511-524,535-537.
        exiger(await db.Sql("""
            SELECT COUNT(*) FROM v2.DEMANDE_EDITION e
            JOIN v2.LIGNE_EDITION l ON l.LGEDT_ID_LGEDT=e.DMNED_ID_LGEDT
            JOIN v2.INFO_DESTINATAIRE i ON i.INFDS_ID_INFDS=l.LGEDT_ID_INFDS
            WHERE e.DMNED_CODE_MAQUETTE='EFORMA1_3_IMP' AND e.DMNED_DESIGNATION_DESTINATAIRE='NOM FLUX'
              AND e.DMNED_BLOC_ADRESSE_DESTINATAIRE='NOM FLUX|BAT B|7 voie hors liste|LES PRES BP 42|38001 HORS LISTE'
              AND i.INFDS_BLOC_ADRESSE=e.DMNED_BLOC_ADRESSE_DESTINATAIRE
              AND i.INFDS_CODE_POSTAL='38001' AND i.INFDS_LOCALITE_POSTALE='HORS LISTE'
            """) is 1, "adresse corrigée inscrite sur la lettre du groupe et sa fiche destinataire");
        exiger(await db.Sql("""
            SELECT COUNT(*) FROM v2.DEMANDE_EDITION WHERE DMNED_CODE_MAQUETTE='LOT2_ETAT_END_RSM'
              AND DMNED_LOT='FILE_BANC' AND DMNED_NUM_GROUPE IS NOT NULL
              AND ((DMNED_ID_DMND=101 AND DMNED_NOMBRE_EXEMPLAIRE=2
                    AND DMNED_BLOC_ADRESSE_DESTINATAIRE='NOM FLUX|BAT B|7 voie hors liste|LES PRES BP 42|38001 HORS LISTE')
                OR (DMNED_ID_DMND=102 AND DMNED_NOMBRE_EXEMPLAIRE=1
                    AND DMNED_BLOC_ADRESSE_DESTINATAIRE='NOM FLUX|ETAGE 1|2 RUE DU FLUX|38000 GRENOBLE'))
            """) is 2 && await db.Sql("SELECT COUNT(*) FROM v2.GROUPE_IMPRESSION") is 1,
            "pièces, destinataire, quantités et groupe d'impression relus en base");
        exiger(await db.Sql("""
            SELECT COUNT(*) FROM v2.DEMANDE_EDITION_EMAIL WHERE DMEEE_DATE_ENVOI IS NULL
            AND DMEEE_TO IN ('lettre1@example.invalid','piece1@example.invalid','piece2@example.invalid')
            """) is 3 && await db.Sql("SELECT COUNT(*) FROM v2.DEMANDE_EDITION_EMAIL") is 3,
            "courriels de la seule lettre et des deux pièces en file, aucune date d'expédition");
        exiger(await db.Sql("SELECT COUNT(*) FROM v2.COMMANDE_WEB WHERE CMDWB_ETAT IN ('A','T','R')") is 3 &&
            await db.Sql("SELECT COUNT(*) FROM rec.EditionCommandeWeb WHERE IdCommande IN (8,10)") is 2,
            "ouverte, en attente, rejetée, autre origine et autre casse préservées");

        // Les deux pièces restent à envoyer. Le deuxième flux change entre la lecture et l'envoi du premier.
        await db.Sql("UPDATE v2.COMMANDE_WEB SET CMDWB_ORIGINE='IG', CMDWB_REFERENCE_COMMANDE='REF2' WHERE CMDWB_ID_CMDWB IN (8,10)");
        exiger(await EcritureCommandesWeb.LireEnveloppeAsync(cn,db.Agent,g,8,default) is { Pretes:2, PeutEnvoyer:true },
            "second pli prêt avant changement du flux");
        await db.AdresserAsync(10,"8305");
        var parLePremier = await Envoyer(8);
        var parLeSecond = await Envoyer(10,auto:true);
        exiger(!parLePremier.Fait && !parLeSecond.Fait &&
            await EcritureCommandesWeb.LireEnveloppeAsync(cn,db.Agent,g,8,default) is null,
            "conflit ligne et flux du second membre, pli refusé par les deux entrées, y compris en automatique");
        exiger(await db.Sql("SELECT COUNT(*) FROM v2.DEMANDE") is 12 &&
            await db.Sql("SELECT COUNT(*) FROM v2.DEMANDE_EDITION") is 4 &&
            await db.Sql("SELECT COUNT(*) FROM v2.DEMANDE_EDITION_EMAIL") is 3 &&
            await db.Sql("SELECT COUNT(*) FROM v2.DEMANDE WHERE DMND_ID_DMND IN (108,110) AND DMND_ID_DMND_MERE IS NULL") is 2 &&
            await db.Sql("SELECT COUNT(*) FROM rec.EditionCommandeWeb WHERE IdCommande IN (8,10)") is 2,
            "aucune mise en file indue, aucun rattachement, les deux choix restent intacts");
        await db.AdresserAsync(7,"8305");
        var retenue = await db.Jouer(7,(geste,ct) => EcritureCommandesWeb.RetenirEditionAsync(geste,g,7,107,ct),
            new() { [RoutesTraitementCommandesWeb.ChampTypes]="N,V", [RoutesTraitementCommandesWeb.ChampQuantite]="1" });
        exiger(!retenue.Fait && await db.Sql("SELECT COUNT(*) FROM rec.EditionCommandeWeb WHERE IdCommande=7") is 0,
            "aucune pièce retenue pour le flux d'un autre greffe actif");
    }
}
