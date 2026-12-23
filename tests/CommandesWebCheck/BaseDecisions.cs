using System.Net;
using System.Net.Http;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using RigV3Desktop.Pont;
using Microsoft.Data.SqlClient;
using RigV3.Contrats.EcransGeneres;
using RigV3.Contrats.EcransMain;
using RigV3.Serveur.Socle.Comptes;
using RigV3.Serveur.Socle.EcransMain;

internal static partial class BancAutomate
{
    internal const string SchemaCertificats = """
        ALTER TABLE v2.PROCEDURE_COLLECTIVE ADD PRCLL_ID_DSRCS int, PRCLL_DATE_OUVERTURE datetime,
            PRCLL_NUMERO_SOURCE varchar(40), PRCLL_NUM_PC varchar(20);
        CREATE TABLE v2.ETABLISSEMENT (ETBLS_ID_ETBLS int PRIMARY KEY, ETBLS_ID_DSRCS int, ETBLS_ID_NINSC int,
            ETBLS_TYPE_ADRESSE varchar(5), ETBLS_SUPPRIME bit, ETBLS_ID_ADRBS int);
        
        INSERT INTO ref.TypeAdresse (Code, EstAncienEtablissement) VALUES ('SPM',0),('NQS',0),('EPM',0),('ASM',1);
        
        
        """;

    // Même greffe jetable et même serveur HTTP que la passe normale. Aucun service d'impression.
    private static async Task DecisionsAsync(string connexion, HttpClient http, ClientServeur client, Func<string, (string, object?)[], Task> executer,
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
        async Task<bool> Valider(int id, Dictionary<string, string> choix, bool verifier = false)
        {
            var reponse = await http.PostAsJsonAsync(RoutesEcransMain.Pour(RoutesTraitementCommandesWeb.Valider, Greffe),
                new GesteEcran(TypeGeste.Decider, [id.ToString()], choix) { Nom = "Valider", Verifier = verifier });
            if (reponse.StatusCode != HttpStatusCode.UnprocessableEntity) reponse.EnsureSuccessStatusCode();
            var resultat = (await reponse.Content.ReadFromJsonAsync<ResultatGeste>())!;
            return verifier ? resultat.ControlesPasses && !resultat.Fait : resultat.Fait;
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

        // NéoRIG 75b5223b3, CommandesWebViewModel.cs:2099-2161.
        await Ajouter(3190530, "CNF");
        await Ajouter(3190531, "CNF");
        var ecran = await EcranCommandesWeb.OuvrirAsync(client, Greffe);
        Task<VueCommandesWeb> Geste(string nom, object? v = null) =>
            EcranCommandesWeb.AgirAsync(client, Greffe, ecran.Session, nom, JsonSerializer.SerializeToElement(v));
        try
        {
            var premiere = Geste("Choisir", 3190530);
            var suivante = Geste("Choisir",3190402);
            await Task.WhenAll(premiere, suivante);
            exiger((await suivante).Panneau?.Id==3190402 && await Pieces(3190530)=="A|:", "changement de ligne pendant le rapprochement, aucune édition");
            await Geste("Choisir", 3190531);
            exiger(await Pieces(3190531)=="V|LETTRE_F:1,CERT_F:1", "faillite avérée à l'ouverture, un certificat et une lettre sans dialogue");
        }
        finally { EcranCommandesWeb.Fermer(ecran.Session); }

        // LE PROGRAMME FERME PUIS ROUVERT (plan-faba250a, lot 7) : une commande que son ouverture valide d'office ne l'est JAMAIS par la reprise.
        await Ajouter(3190539, "CNF");
        JsonElement Reprise(object saisie) => JsonSerializer.SerializeToElement(saisie, new JsonSerializerOptions(JsonSerializerDefaults.Web));
        var reprise = await EcranCommandesWeb.RouvrirAsync(client, Greffe, Reprise(new { rempli = new { commande = new { id = 3190539, bande = "MettreEnAttente", motif = "a relire" } },
            ou = new { commande = 3190539 } }));
        exiger(reprise.Panneau is { Id: 3190539, Pied.Bande.MotifSaisi: "a relire" } && await Pieces(3190539) == "A|:",
            $"reprise : rien n'est validé d'office ({await Pieces(3190539)}, « {reprise.Message?.Texte} »)");
        EcranCommandesWeb.Fermer(reprise.Session);
        await Sql("DELETE FROM v2.COMMANDE_WEB WHERE CMDWB_ID_CMDWB=3190539");

        await using var cn = new SqlConnection(connexion);
        await cn.OpenAsync();
        int idAgent = int.Parse(await valeur($"SELECT Id FROM soc.Compte WHERE IdV2={IdV2Agent}"));
        var agent = new Appelant(idAgent, Agent, "Banc", false, false, false);
        Task<DecisionCommandeWebLue> Lire(int id, Dictionary<string,string> choix)
            => DecisionsCommandesWeb.LireAsync(cn, agent, Greffe, id, choix, DateTime.Now, CancellationToken.None);
        async Task<string> Comptes() => await valeur("""
            SELECT CONCAT((SELECT COUNT(*) FROM v2.DEMANDE),'/',(SELECT COUNT(*) FROM v2.DEMANDE_EDITION),'/',
                (SELECT COUNT(*) FROM v2.LIGNE_EDITION),'/',(SELECT COUNT(*) FROM v2.EVENEMENT_PROCEDURE),'/',
                (SELECT COUNT(*) FROM soc.Journal))
            """);
        await Ajouter(3190502, "CNF");
        var choix = new Dictionary<string,string> { ["Dossier"]="3190005", ["Certificats"]="NonFaillite=3", ["CertificatDeFaillite"]="1" };
        await Regler("CMDWEB_FAILLITE_CONTROLE_MANUEL", "1");
        await Ajouter(3190532, "CNF");
        await Ajouter(3190533, "CNF");
        ecran = await EcranCommandesWeb.OuvrirAsync(client, Greffe);
        try
        {
            await Geste("Choisir",3190404);
            await Geste("Retenir","D3190001");
            var ouverte = (await Geste("Choisir",3190532)).Panneau;
            exiger(ouverte?.Decision is { Reserve:not null, Confirmation:null, Remplacement:"non-faillite" }
                && ouverte.Pied?.Blocage is null && await Pieces(3190532)=="A|:", "faillite avérée sous contrôle manuel, attente du geste");
            async Task<string?> Demander() => (await Geste("Decider","Valider")).Panneau?.Decision?.Confirmation;
            async Task RefuserAncien(string? accord, string motif)
            {
                var retour = await Geste("ConfirmerDecision",accord);
                exiger(accord is not null && retour.Message?.Severite=="avertissement"
                    && retour.Panneau?.Decision?.Confirmation is null && await Pieces(3190532)=="A|:" && await Pieces(3190533)=="A|:",
                    $"accord périmé après {motif} : aucune édition ({retour.Message?.Texte})");
            }
            var accord = await Demander();
            var annulation = await Geste("AnnulerDecision");
            exiger(annulation.Panneau?.Decision is { Confirmation:null, Reserve:not null } && await Pieces(3190532)=="A|:",
                "annulation sans écriture, réserve toujours visible");
            await RefuserAncien(accord,"annulation");
            accord = await Demander();
            await Geste("Choisir",3190533);
            await RefuserAncien(accord,"changement de commande");
            await Geste("Choisir",3190532);
            accord = await Demander();
            await Geste("Retenir","D3190001");
            await Geste("Retenir","D3190005");
            await RefuserAncien(accord,"aller-retour entre deux dossiers");
            accord = await Demander();
            await Geste("Compteur",new { cible="NonFaillite", sens="plus" });
            await RefuserAncien(accord,"changement de quantité");
            accord = await Demander();
            await Sql("UPDATE v2.PROCEDURE_COLLECTIVE SET PRCLL_NUMERO_SOURCE='SOURCE-MODIFIEE' WHERE PRCLL_ID_PRCLL=3191201");
            var perime = await Geste("ConfirmerDecision",accord);
            exiger(perime.Message?.Texte.Contains("ont changé")==true && await Pieces(3190532)=="A|:"
                && perime.Panneau?.Decision is { Confirmation:null, Reserve:not null }, "refus du serveur sur la procédure modifiée, nouvelle confirmation nécessaire");
            var confirme = await Geste("ConfirmerDecision",await Demander());
            exiger(await Pieces(3190532)=="V|LETTRE_F:2,CERT_F:2", $"choix confirmé, deux lettres et deux certificats ({confirme.Message?.Texte})");
            await Geste("ChoisirOnglet","Validee");
            var relue = (await Geste("Choisir",3190532)).Panneau;
            exiger(relue?.Traitee?.Envoyes is [ { Exemplaires:"2" }, { Document:"Certificat de faillite", Exemplaires:"2" } ]
                && relue.Pied is null, "réouverture en lecture seule, certificat substitué et lettre dans la file");
            var parAutomate = (await Geste("Choisir",3190501)).Panneau;
            exiger(parAutomate is { PassageReussi:true, Traitee.Envoyes.Length:2 }, "réouverture du résultat de l'automate et des pièces");
        }
        finally { EcranCommandesWeb.Fermer(ecran.Session); }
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
        await Ajouter(3190536, "CNF");
        ecran = await EcranCommandesWeb.OuvrirAsync(client, Greffe);
        try
        {
            var initial = (await Geste("Choisir",3190536)).Panneau?.Decision;
            var substitutionChoisie = (await Geste("CertificatDeFaillite",true)).Panneau?.Decision;
            var accord = (await Geste("Decider","Valider")).Panneau?.Decision?.Confirmation;
            exiger(initial is { Remplacement:null, Reserve:not null } && substitutionChoisie?.Remplacement=="non-faillite"
                && accord is not null && await Pieces(3190536)=="A|:", "deux procédures, même la faillite cochée attend l'accord");
            await Geste("CertificatDeFaillite",false);
            await Geste("CertificatDeFaillite",true);
            await Geste("ConfirmerDecision",accord);
            exiger(await Pieces(3190536)=="A|:", "décocher puis recocher la faillite annule la confirmation");
            accord = (await Geste("Decider","Valider")).Panneau?.Decision?.Confirmation;
            await Geste("ConfirmerDecision",accord);
            exiger(await Pieces(3190536)=="V|LETTRE_F:1,CERT_F:1", "substitution choisie puis confirmée, lettre et certificat uniques");
        }
        finally { EcranCommandesWeb.Fermer(ecran.Session); }
        await Sql("UPDATE v2.PROCEDURE_COLLECTIVE SET PRCLL_ID_RPRTR=3190004,PRCLL_ID_DSRCS=3190004 WHERE PRCLL_ID_PRCLL=3191202");

        Dictionary<string,string> negatif = new() { ["Dossier"]="3190001", ["Certificats"]="NonFaillite=1", ["CertificatDeFaillite"]="0" };
        // Le destinataire et la fiche entreprise restent à PARADOU. Seul l'établissement de la cible change.
        // Un même code postal dessert ici deux greffes. La commune du siège prime sur le code postal.
        await Sql("""
            UPDATE v2.ETABLISSEMENT SET ETBLS_SUPPRIME=1 WHERE ETBLS_ID_ETBLS=10;
            INSERT INTO v2.ETABLISSEMENT VALUES (11,3190003,NULL,'SPM',0,3190801);
            """);
        await VerifierReserveAdresse(3190516, "introuvable");
        await Sql("""
            INSERT INTO ref.Pays (Code) SELECT v.c FROM (VALUES ('FRA')) AS v (c) WHERE NOT EXISTS (SELECT 1 FROM ref.Pays WHERE Code = v.c);
            SET IDENTITY_INSERT rcs.Adresse ON;
            INSERT INTO rcs.Adresse (Id, NomVoie, CodePostal, Localite, Pays)
            VALUES (3190806, 'DU SIEGE', '13520', 'AILLEURS', 'FRA');
            SET IDENTITY_INSERT rcs.Adresse OFF;
            INSERT INTO ref.Commune (CodeInsee, Nom, LocalitePostale, CodePostal, CodeGreffe, EstPerime) VALUES ('13002','AILLEURS','AILLEURS','13520','9312',0);
            INSERT INTO v2.ETABLISSEMENT VALUES (3,3190001,NULL,'EPM',0,3190801),(12,3190001,NULL,'SPM',0,3190806);
            """);
        await VerifierReserveAdresse(3190517, "hors ressort", demenagement:true);
        // Une seule procédure non diffusable est fusionnable mais ne prouve pas une faillite.
        // La réserve sur le siège impose l'accord sur le choix précis, même pour la substitution.
        await Ajouter(3190519, "CNF", siren:"419000001");
        await Sql("""
            INSERT INTO v2.PROCEDURE_COLLECTIVE (PRCLL_ID_PRCLL,PRCLL_ID_RPRTR,PRCLL_ID_DSRCS,PRCLL_ETAT_PC,
                PRCLL_DATE_OUVERTURE,PRCLL_NUMERO_SOURCE,PRCLL_NON_DIFFUSABLE)
            VALUES (3191203,3190001,3190001,'N','20260505','SOURCE-RESERVE',0);
            """);
        var substitution = new Dictionary<string,string>(negatif) { ["CertificatDeFaillite"]="1" };
        var proposee = await Lire(3190519,substitution);
        substitution[ChampsDecisionCommandeWeb.Version] = proposee.Version;
        compte = await Comptes();
        exiger(proposee is { ConfirmationRequise:true, FaillitePossible:true, FailliteAveree:false, Refus:null }
            && (await Preparer(3190519)).Valeurs is null && !await Valider(3190519,substitution) && await Comptes()==compte,
            "choix de la faillite hors ressort : ni substitution automatique ni validation sans accord");
        var sansNegatif = new Dictionary<string,string>(substitution) { ["Certificats"]="NonFaillite=0" };
        var remplacement = await Lire(3190519,sansNegatif);
        sansNegatif[ChampsDecisionCommandeWeb.Version] = remplacement.Version;
        exiger(remplacement is { ConfirmationRequise:true, Refus:null }
            && remplacement.Pieces.Any(p => p is { Maquette:"CERT_F", Exemplaires:1 })
            && !await Valider(3190519,sansNegatif) && await Comptes()==compte,
            "substitution explicite à quantité nulle : accord toujours exigé pour la faillite hors ressort");
        substitution[ChampsDecisionCommandeWeb.Confirmation] = "1";
        exiger(!await Valider(3190519,new(substitution) { ["CertificatDeFaillite"]="0" }) && await Comptes()==compte
            && await Valider(3190519,substitution) && await Pieces(3190519)=="V|LETTRE_F:1,CERT_F:1",
            "choix de la faillite hors ressort : confirmation liée à la substitution, une lettre et un certificat");
        await Sql("""
            DELETE FROM v2.PROCEDURE_COLLECTIVE WHERE PRCLL_ID_PRCLL=3191203;
            UPDATE v2.ETABLISSEMENT SET ETBLS_SUPPRIME=1 WHERE ETBLS_ID_ETBLS IN (3,12);
            UPDATE v2.ETABLISSEMENT SET ETBLS_SUPPRIME=0 WHERE ETBLS_ID_ETBLS=10;
            """);

        async Task VerifierReserveAdresse(int id, string motif, bool demenagement = false)
        {
            await Ajouter(id, "CNF", siren:"419000001");
            var avantLecture = await Comptes();
            var lecture = await Lire(id, negatif);
            var preparation = await Preparer(id);
            exiger(lecture is { FailliteAveree:false, FaillitePossible:false, ConfirmationRequise:true, Refus:null }
                && lecture.Reserve?.Contains(motif, StringComparison.OrdinalIgnoreCase) == true
                && preparation.Valeurs is null && preparation.Manque == lecture.Reserve && await Comptes()==avantLecture,
                $"adresse {motif} : même réserve à blanc sans écriture ni faillite ({lecture.Reserve ?? "aucune réserve"})");
            await lancer();
            var passage = (await AutomateCommandesWeb.LirePassagesAsync(cn, CancellationToken.None)).LastOrDefault(p => p.Commande==id);
            var etat = await Pieces(id);
            exiger(passage is { Reussi:false } && passage.Raison == lecture.Reserve && etat=="A|:",
                $"adresse {motif} : automate bloqué, commande et éditions inchangées ({etat})");
            var avantAccord = await Comptes();
            var accord = new Dictionary<string,string>(negatif) { [ChampsDecisionCommandeWeb.Version]=lecture.Version };
            exiger(!await Valider(id, accord) && await Pieces(id)=="A|:" && await Comptes()==avantAccord,
                $"adresse {motif} : sans accord, aucune écriture de l'agent");
            accord[ChampsDecisionCommandeWeb.Confirmation] = "1";
            var sansChoix = new Dictionary<string,string>(accord);
            sansChoix.Remove("CertificatDeFaillite");
            exiger(!await Valider(id, sansChoix) && !await Valider(id,new(accord) { ["CertificatDeFaillite"]="1" })
                && await Comptes()==avantAccord, $"adresse {motif} : ni choix implicite ni faillite forcée");
            if (demenagement)
            {
                await Sql("UPDATE rcs.Adresse SET NomVoie='DU NOUVEAU SIEGE' WHERE Id=3190806");
                var relue = await Lire(id, negatif);
                exiger(relue.Reserve==lecture.Reserve && relue.Version!=lecture.Version && !await Valider(id, accord)
                    && await Comptes()==avantAccord && await Pieces(id)=="A|:",
                    "adresse modifiée, même ressort : accord périmé, aucune écriture");
                accord[ChampsDecisionCommandeWeb.Version] = relue.Version;
            }
            exiger(await Valider(id, accord) && !await Valider(id, accord)
                && await Pieces(id)=="V|EFORMA1_3_IMP:1,ACNF_1_IMP:1",
                $"adresse {motif} : choix confirmé, une lettre et un ACNF_1_IMP malgré la nouvelle tentative");
        }

        await Ajouter(3190518, "CNF", siren:"419000001");
        var local = await Lire(3190518, negatif);
        var temoin = new Dictionary<string,string>(negatif) { [ChampsDecisionCommandeWeb.Version]=local.Version };
        compte = await Comptes();
        exiger(!await Valider(3190518,negatif,verifier:true) && await Comptes()==compte,
            "même sans réserve, la non-faillite exige la version affichée");
        exiger(local is { ConfirmationRequise:false, Reserve:null, Refus:null } && await Valider(3190518,temoin,verifier:true)
            && await Pieces(3190518)=="A|:" && await Comptes()==compte, "adresse du siège dans le ressort : Vérifier passe sans écriture");
        await Sql("UPDATE rcs.Adresse SET Localite='LIEU DIT' WHERE Id=3190801");
        var incertain = await Lire(3190518,negatif);
        exiger(incertain is { ConfirmationRequise:true, FaillitePossible:false, Refus:null }
            && !await Valider(3190518,temoin,verifier:true), "deux greffes pour le code postal sans commune reconnue : aucun choix imposé");
        await Sql("UPDATE ref.Commune SET EstPerime=1 WHERE CodeGreffe='9312'");
        exiger((await Lire(3190518,negatif)) is { ConfirmationRequise:false, Refus:null },
            "code postal de la cible : repli sur le seul ressort actuel");
        await Sql("UPDATE rcs.Adresse SET Localite='PARADOU' WHERE Id=3190801");
        await Sql("DELETE FROM soc.RoleFonction WHERE Role='BANC_AUTOMATE' AND Fonction='PROC_COMMANDES_WEB'");
        using (var lectureInterdite = await http.PostAsJsonAsync(RoutesEcransMain.Pour(RoutesTraitementCommandesWeb.Preparer,Greffe),
                   new PreparationCommandesWeb([3190518])))
        {
            bool accepte = await Valider(3190518,temoin,verifier:true);
            exiger(lectureInterdite.StatusCode==HttpStatusCode.Forbidden && !accepte
                && (await Lire(3190518,negatif)) is { Refus:not null, Pieces.Length:0 }
                && (await lancer()).Statut == HttpStatusCode.Forbidden && await Comptes()==compte,
                $"droit retiré : préparation et validation refusées ({(int)lectureInterdite.StatusCode}, accepté={accepte})");
        }
        await Sql("INSERT INTO soc.RoleFonction (Role,Fonction) VALUES ('BANC_AUTOMATE','PROC_COMMANDES_WEB')");
        await Sql("UPDATE soc.Compte SET CodeGreffe='9312' WHERE CompteWindows=@a", ("@a",Agent));
        exiger(!await Valider(3190518,temoin,verifier:true) && await Comptes()==compte, "autre greffe de l'agent : validation refusée");
        await Sql("UPDATE soc.Compte SET CodeGreffe=@g WHERE CompteWindows=@a", ("@g",Greffe), ("@a",Agent));
        await Sql("UPDATE v2.COMMANDE_WEB SET CMDWB_CODE_GREFFE='9312' WHERE CMDWB_ID_CMDWB=3190518");
        exiger((await Preparer(3190518)).Valeurs is null && !await Valider(3190518,temoin,verifier:true)
            && await Comptes()==compte, "greffe de la ligne différent : préparation et validation refusées");
        await Sql("""
            UPDATE v2.COMMANDE_WEB SET CMDWB_CODE_GREFFE='9319' WHERE CMDWB_ID_CMDWB=3190518;
            
            INSERT INTO ref.Greffe (Code, Etat, Ville, Libelle) VALUES ('9312','1','Autre','Autre'),('9317','1','Ancien','Ancien'),('9999','0','Essai','Essai');
            
            -- Le greffe nouveau d'une fusion doit exister (ref.AncienCodeGreffe.NouveauCode -> ref.Greffe, REF-001) : inactif, hors des listes.
            INSERT INTO ref.Greffe (Code, Etat) SELECT '9319', '0' WHERE NOT EXISTS (SELECT 1 FROM ref.Greffe WHERE Code = '9319');
            INSERT INTO ref.AncienCodeGreffe (Code, NouveauCode) VALUES ('9317','9319');
            """);
        foreach (var code in new[] { "9312", "9317", "9999", "4242" })
        {
            var xml = Encoding.UTF8.GetString(Flux("IG-CERT-3190518","419000001")).Replace("ET-CP","CNF")
                .Replace("<siren>", $"<codeGreffe>{code}</codeGreffe><siren>");
            await Sql("UPDATE v2.COMMANDE_WEB SET CMDWB_FLUX=@x WHERE CMDWB_ID_CMDWB=3190518", ("@x",Encoding.UTF8.GetBytes(xml)));
            var controle = await Lire(3190518, negatif);
            temoin[ChampsDecisionCommandeWeb.Version] = controle.Version;
            bool permis = code != "9312";
            exiger(((await Preparer(3190518)).Valeurs is not null)==permis && await Valider(3190518,temoin,verifier:true)==permis
                && await Comptes()==compte && await Pieces(3190518)=="A|:",
                $"greffe du flux {code} : seul un autre greffe actif bloque la commande locale");
        }

        await Ajouter(3190503, "CNF", siren:"419000001");
        await Sql("UPDATE rcs.Dossier SET DateRadiation='20260901' WHERE Id=3190001");
        var radiation = await Lire(3190503, negatif);
        exiger(radiation is { FailliteAveree:false, FaillitePossible:false, ConfirmationRequise:true }
            && !await Valider(3190503, new(negatif) { ["CertificatDeFaillite"]="1", [ChampsDecisionCommandeWeb.Confirmation]="1",
                [ChampsDecisionCommandeWeb.Version]=radiation.Version }), "une radiation seule ne permet pas de confirmer une faillite");
        await Sql("UPDATE rcs.Dossier SET DateRadiation=NULL WHERE Id=3190001");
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
            CREATE TABLE v2.BODACC(BDCCR_ID_BDCRC int,BDCCR_DATE_PUBLICITE datetime);
            CREATE TABLE v2.BODACC_RCS_XML(BDCRCX_ID_BDCRC int);
            INSERT INTO v2.PASSAGE_CFE VALUES (1,DATEADD(day,-8,GETDATE())),(2,GETDATE()),(3,DATEADD(day,-30,GETDATE()));
            SET IDENTITY_INSERT rcs.Depot ON;
            INSERT INTO rcs.Depot (Id, NumeroDepot, DateDepot, CategorieDepot) VALUES (1,'DEP1',GETDATE(), 'A');
            SET IDENTITY_INSERT rcs.Depot OFF;
            INSERT INTO rcs.Action (IdDossier, IdPassageCfe, IdDepot, CodeProcessus, EtatAction)
                VALUES (3190001,1,1,'REQUI','3'),(3190003,2,NULL,'REQUI','3'),(3190001,3,NULL,'REQUI','3');
            INSERT INTO rcs.EvenementRegistre (IdAction, Ordre, TypeEvenement, DateEffet) SELECT Id,1,'RCAP',GETDATE() FROM rcs.Action WHERE IdPassageCfe=1;
            INSERT INTO v2.CODE_MODELE_DOC VALUES ('CNO_RC_TEST','Non-opposition'),('CNO_SANS_TEST','Sans opération');
            INSERT INTO soc.Reglage(Code,Libelle,Valeur) VALUES ('CERTIF_NON_OPPOSITION_DELAI_NB_JOURS','Seuil','9'),
                ('CMDWEB_MAQUETTE_CNO_RC','RC','CNO_RC_TEST'), ('CMDWEB_MAQUETTE_CNO_RC_SANS_OPERATION','RC sans opération','CNO_SANS_TEST');
            """);
        await Ajouter(3190505,"CNO-RC",13,"419000001");
        await Ajouter(3190534,"CNO-RC",13,"419000001");
        await Ajouter(3190535,"CNO-RC",13,"419000001");
        ecran = await EcranCommandesWeb.OuvrirAsync(client, Greffe);
        try
        {
            await Geste("Choisir",3190505);
            var panneau = (await Geste("Retenir","D3190001")).Panneau;
            exiger(panneau?.NonOpposition is { Quantite:2, Controle: { Issue:"Reserve", Seuil:9, Delai:"8 j < 9 j" } }
                && panneau.Pied?.Blocage is null && await Pieces(3190505)=="A|:",
                $"panneau : contrôle réel à 8 jours sur 9, deux exemplaires ({panneau?.Pied?.Blocage})");
            await Geste("Choisir",3190534);
            var accord = (await Geste("Decider","Valider")).Panneau?.Decision?.Confirmation;
            await Geste("ConfirmerDecision",accord);
            exiger(accord is not null && await Pieces(3190534)=="V|EFORMA1_3_IMP:1,CNO_RC_TEST:2", "CNO confirmé à l'écran, deux exemplaires et la lettre");
            await Geste("Choisir",3190535);
            var opposition = (await Geste("CertificatDOpposition", true)).Panneau?.Decision;
            accord = (await Geste("Decider","Valider")).Panneau?.Decision?.Confirmation;
            await Geste("ConfirmerDecision",accord);
            exiger(opposition is { Remplacement:"non-opposition", Pieces.Length:2 } && accord is not null
                && await Pieces(3190535)=="V|EFORMA1_3_IMP:1,CERT_O:2", "opposition confirmée à l'écran, deux remplacements et aucun CNO");
            await Geste("ChoisirOnglet","Validee");
            var file = (await Geste("Choisir",3190535)).Panneau?.Traitee?.Envoyes;
            exiger(file is [_, { Document:"Certificat d'opposition", Exemplaires:"2" }], "réouverture : opposition relue en file");
        }
        finally { EcranCommandesWeb.Fermer(ecran.Session); }
        Dictionary<string,string> cno = new() { ["Dossier"]="3190001", ["Quantite"]="2" };
        var tot = await Lire(3190505,cno);
        cno[ChampsDecisionCommandeWeb.Version] = tot.Version;
        exiger(tot is { Jours:8, Seuil:9, ConfirmationRequise:true, Refus:null } && !await Valider(3190505,cno)
            && (await Preparer(3190505)).Valeurs is null, $"J-1, dernière formalité de la bonne entreprise, réserve ({tot.Refus})");
        var travail = await DecisionsCommandesWeb.LireAsync(cn,agent,Greffe,3190505,cno,tot.DateTravail.AddDays(1).ToDateTime(TimeOnly.MinValue),CancellationToken.None);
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
        await Sql("UPDATE rcs.Action SET IdPassageCfe=NULL,IdDepot=NULL WHERE IdDossier=3190001");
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
            UPDATE rcs.Action SET IdAnnonceBodacc=2,IdPassageCfe=3 WHERE IdDossier=3190001;
            INSERT INTO rcs.EvenementRegistre (IdAction, Ordre, TypeEvenement, DateEffet) SELECT Id,2,'PFU',GETDATE() FROM rcs.Action WHERE IdDossier=3190001;
            """);
        Dictionary<string,string> fusion = new() { ["Dossier"]="3190001", ["Quantite"]="2" };
        var projets = await Lire(3190510,fusion);
        exiger(projets.Projets.Length==2 && projets.Refus is not null && !await Valider(3190510,fusion),
            $"deux projets de fusion : aucun choix imposé ({projets.Refus})");
        ecran = await EcranCommandesWeb.OuvrirAsync(client, Greffe);
        try
        {
            var refus = (await Geste("Choisir",3190510)).Panneau;
            await Geste("Decider","Valider");
            await Geste("FermerPanneau");
            var rouvert = (await Geste("Choisir",3190510)).Panneau;
            exiger(refus?.Decision is { Refus:not null, Projets.Length:2, Projet:"" } && rouvert?.Pied?.Blocage==refus.Decision.Refus
                && await Pieces(3190510)=="A|:", "fusion sans projet : refus maintenu à la réouverture");
            await Geste("ProjetFusion",projets.Projets.Last().Cle);
            var accord = (await Geste("Decider","Valider")).Panneau?.Decision?.Confirmation;
            await Geste("ProjetFusion",projets.Projets.First().Cle);
            await Geste("ConfirmerDecision",accord);
            exiger(accord is not null && await Pieces(3190510)=="A|:", "projet modifié, ancien accord sans effet");
        }
        finally { EcranCommandesWeb.Fermer(ecran.Session); }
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
            INSERT INTO rcs.EvenementRegistre (IdAction, Ordre, TypeEvenement, DateEffet) SELECT MIN(Id),3,'TUPA',GETDATE() FROM rcs.Action WHERE IdDossier=3190001;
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
            UPDATE v2.ETABLISSEMENT SET ETBLS_SUPPRIME=1 WHERE ETBLS_ID_ETBLS=10;
            INSERT INTO v2.ETABLISSEMENT VALUES (1,3190001,NULL,'APA',0,NULL),(2,3190001,NULL,'APA',0,NULL);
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

        // NéoRIG 75b5223b3, CommandesWebViewModel.cs:1156-1171 et DocumentsValidation.cs:396-433.
        // La radiation invalide la lecture précédente, mais seule la ligne de non-faillite porte la réserve.
        await Ajouter(3190520,"CNF",siren:"419000001");
        rcs.Remove(ChampsDecisionCommandeWeb.Version);
        var avantRadiation = await Lire(3190520,rcs);
        await Sql("UPDATE rcs.Dossier SET DateRadiation='20260901' WHERE Id=3190001");
        var apresRadiation = await Lire(3190520,rcs);
        compte = await Comptes();
        exiger(avantRadiation is { Refus:null, Reserve:null, ConfirmationRequise:false }
            && avantRadiation.Version!=apresRadiation.Version
            && !await Valider(3190520,new(rcs) { [ChampsDecisionCommandeWeb.Version]=avantRadiation.Version })
            && await Comptes()==compte && await Pieces(3190520)=="A|:",
            "non-RCS seul : la radiation invalide la version antérieure sans écriture");
        rcs[ChampsDecisionCommandeWeb.Version] = apresRadiation.Version;
        bool valideRcs = await Valider(3190520,rcs);
        var piecesRcs = await Pieces(3190520);
        exiger(apresRadiation is { Refus:null, Reserve:null, ConfirmationRequise:false, FailliteAveree:false }
            && valideRcs && piecesRcs=="V|EFORMA1_3_IMP:1,CETBNQ_1_IMP:2",
            $"non-RCS seul après radiation : sans accord ({apresRadiation.Reserve ?? "aucune réserve"}, {piecesRcs})");

        // Adresse dans le ressort pour isoler la seule réserve de radiation.
        await Sql("UPDATE v2.ETABLISSEMENT SET ETBLS_ID_ADRBS=3190801 WHERE ETBLS_ID_ETBLS=2");
        await Ajouter(3190521,"CNF",siren:"419000001");
        var mixte = new Dictionary<string,string>(rcs) { ["Certificats"]="NonFaillite=1;NonRcs=2" };
        var controleMixte = await Lire(3190521,mixte);
        mixte[ChampsDecisionCommandeWeb.Version] = controleMixte.Version;
        compte = await Comptes();
        exiger(controleMixte is { Refus:null, Reserve:"Dossier radié.", ConfirmationRequise:true, FaillitePossible:false }
            && !await Valider(3190521,mixte) && await Comptes()==compte && await Pieces(3190521)=="A|:",
            $"non-faillite et non-RCS : rien sans accord, même avec la bonne version ({controleMixte.Reserve})");
        mixte[ChampsDecisionCommandeWeb.Confirmation] = "1";
        exiger(await Valider(3190521,mixte) && !await Valider(3190521,mixte)
            && await Pieces(3190521)=="V|EFORMA1_3_IMP:1,ACNF_1_IMP:1,CETBNQ_1_IMP:2",
            "accord mixte après radiation : une lettre, une non-faillite et deux non-RCS, sans doublon");

        await Ajouter(3190542,"CNF",siren:"419000001");
        var retirer = new Dictionary<string,string>(mixte) {
            [ChampsDecisionCommandeWeb.Version] = (await Lire(3190542,mixte)).Version,
            [RoutesEnvoisCommandesWeb.ChampPieces] = System.Text.Json.JsonSerializer.Serialize(new[] {
                new ChoixPieceCommande(3190542,"ACNF_1_IMP",true) }) };
        exiger(await Valider(3190542,retirer) && await Pieces(3190542)=="V|EFORMA1_3_IMP:1,CETBNQ_1_IMP:2"
            && await valeur("""
                SELECT COUNT(*) FROM v2.LIGNE_EDITION l JOIN v2.COMMANDE_WEB c ON c.CMDWB_ID_DMND=l.LGEDT_ID_DMND
                WHERE c.CMDWB_ID_CMDWB=3190542 AND l.LGEDT_CODE_MODELE_DOC='ACNF_1_IMP'
                """)=="0", "retrait individuel de la non-faillite, aucune ligne ni pièce jointe, deux non-RCS conservés");

        await Ajouter(3190522,"CNF",siren:"419000001");
        await Sql("INSERT INTO v2.CODE_MODELE_DOC VALUES ('CNIRC_2_IMP','Non-inscription RSAC')");
        var rsac = new Dictionary<string,string>(negatif) { ["Certificats"]="NonFaillite=0;NonRsac=1" };
        var inscritRsac = await Lire(3190522,rsac);
        exiger(inscritRsac.Refus?.Contains("RSAC")==true && inscritRsac.Pieces.Length==0,
            "non-RSAC seul après radiation : les adresses APA et APE restent bloquantes");
        await Sql("UPDATE v2.ETABLISSEMENT SET ETBLS_SUPPRIME=1 WHERE ETBLS_ID_ETBLS IN (1,2)");
        var libreRsac = await Lire(3190522,rsac);
        compte = await Comptes();
        exiger(!await Valider(3190522,rsac,verifier:true) && !await Valider(3190522,rsac)
            && await Comptes()==compte && await Pieces(3190522)=="A|:",
            "non-RSAC seul : même sans réserve, vérification et validation exigent la version lue");
        rsac[ChampsDecisionCommandeWeb.Version] = libreRsac.Version;
        bool valideRsac = await Valider(3190522,rsac);
        var piecesRsac = await Pieces(3190522);
        exiger(libreRsac is { Refus:null, Reserve:null, ConfirmationRequise:false }
            && valideRsac && piecesRsac=="V|EFORMA1_3_IMP:1,CNIRC_2_IMP:1",
            $"non-RSAC seul après radiation : sans accord quand les adresses sont supprimées ({libreRsac.Reserve ?? "aucune réserve"}, {piecesRsac})");
    }
}
