using System.Globalization;
using RigV3.Bancs;
using System.IO;
using System.Text;
using Microsoft.Data.SqlClient;
using RigV3.Base;
using RigV3.Contrats.EcransGeneres;
using RigV3.Contrats.EcransMain;
using RigV3.Serveur.Numerotation.Compteur;
using RigV3.Serveur.Socle.Comptes;
using RigV3.Serveur.Socle.EcransGeneres;
using RigV3.Serveur.Socle.EcransMain;

// Même geste, transaction et journal que GesteFaitMain. Aucune connexion sortante.
internal sealed class BaseLivraison(string connexion, Appelant agent)
{
    internal const string Greffe = "9321";
    internal Appelant Agent => agent;
    internal async Task<SqlConnection> OuvrirAsync()
    {
        var cn = new SqlConnection(connexion);
        await cn.OpenAsync();
        return cn;
    }

    internal async Task<object?> Sql(string sql)
    {
        object? lu = null;
        await LiensDuJeu.PoserAsync(connexion, sql, async () => lu = await JouerAsync(sql));
        return lu;
    }

    private async Task<object?> JouerAsync(string sql)
    {
        await using var cn = await OuvrirAsync();
        await using var cmd = new SqlCommand(sql, cn);
        return await cmd.ExecuteScalarAsync();
    }

    // RigV3Desktop daf4571d, LectureCommandesWeb.cs:561-586. Seul l'objet commandé change de greffe.
    private static byte[] Flux(string? greffe) => Encoding.UTF8.GetBytes($"""
        <documentParIdentifiantCommande><identifiantDocument>{(greffe is null ? "" : $"<codeGreffe>{greffe}</codeGreffe>")}</identifiantDocument>
        <coordonneesLivraison><adresseLigne1>NOM FLUX</adresseLigne1>
        <adresseLigne2>ETAGE 1</adresseLigne2><adresseLigne3>2 RUE DU FLUX</adresseLigne3>
        <codePostal>38000</codePostal><bureauDistributeur>GRENOBLE</bureauDistributeur>
        <codePays>FR</codePays><adresseEmail>test@example.invalid</adresseEmail></coordonneesLivraison></documentParIdentifiantCommande>
        """);

    internal async Task AdresserAsync(int id, string? greffe)
    {
        await using var cn = await OuvrirAsync();
        await using var cmd = new SqlCommand("UPDATE jeu.CommandeWebV2 SET CMDWB_FLUX=@flux WHERE CMDWB_ID_CMDWB=@id", cn);
        cmd.Parameters.AddWithValue("@flux", Flux(greffe));
        cmd.Parameters.AddWithValue("@id", id);
        if (await cmd.ExecuteNonQueryAsync() != 1) throw new InvalidOperationException("Commande de test introuvable.");
    }

    internal async Task<ResultatGeste> Jouer(int id, Func<GesteEnCours, CancellationToken, Task<IssueGeste>> action,
        Dictionary<string, string>? choix = null, Appelant? auteur = null)
    {
        await using var cn = await OuvrirAsync();
        return await EcrivainsEcrans.JouerAsync(EcritureCommandesWeb.Ecran, nameof(BaseLivraison), action, cn,
            new GesteEcran(TypeGeste.Decider, [id.ToString(CultureInfo.InvariantCulture)], choix ?? []),
            auteur ?? agent, DateTime.Now, new DistributeurNumeros(), default);
    }

    // ReglesLuesParLaV3.cs:564-580,1576-1579 et BaseDocuments.cs:119-133 (c0cf8be3).
    internal static async Task<BaseLivraison> CreerAsync(BaseJetable b, string racine)
    {
        await Migrateur.AppliquerAsync(b.Connexion, Path.Combine(racine, "Base", "migrations"));
        await using var cn = new SqlConnection(b.Connexion);
        await cn.OpenAsync();
        await using var cmd = new SqlCommand("""
            INSERT soc.Service (CodeGreffe, Abrege, Nom) VALUES ('9321','LIV','Livraison');
            INSERT soc.Compte (IdV2, CompteWindows, Nom, Prenom, Abrege, Civilite, CodeGreffe, IdService, Desactive)
                SELECT 3210001,'banc.livraison','BANC','TEST','LIV','M.','9321',Id,0 FROM soc.Service WHERE Abrege = 'LIV';
            INSERT soc.Role (Nom, Libelle) VALUES ('BANC_LIV','Livraison');
            INSERT soc.CompteRole (IdCompte, Role) SELECT Id,'BANC_LIV' FROM soc.Compte WHERE CompteWindows = 'banc.livraison';
            INSERT soc.Fonction (Code,Libelle,TypeV2) VALUES ('PROC_COMMANDES_WEB','Commandes web','V3');
            INSERT soc.RoleFonction (Role,Fonction) VALUES ('BANC_LIV','PROC_COMMANDES_WEB');
            -- RigV3Desktop daf4571d, BaseNonInscrits.cs:61-66,148-163.
            
            INSERT INTO ref.Greffe (Code, Libelle, Ville, Etat) VALUES ('9321','Banc','Banc','1'),('9317','Ancien','Ancien','1'),
                ('8305','Toulon','Toulon','1'),('9999','Recette','.','0');
            
            -- Le greffe nouveau d'une fusion doit exister (ref.AncienCodeGreffe.NouveauCode -> ref.Greffe, REF-001) : inactif, hors des listes.
            INSERT INTO ref.Greffe (Code, Etat) SELECT '9322', '0' WHERE NOT EXISTS (SELECT 1 FROM ref.Greffe WHERE Code = '9322');
            INSERT INTO ref.AncienCodeGreffe (Code, NouveauCode) VALUES ('9317','9321'),('8305','9322');
            
            INSERT INTO ref.Pays (Code, CodeDeuxLettres, Libelle, EstActif, EstCee) VALUES ('FRA','FR','France',1,1), ('CHE','CH','Suisse',1,0), ('ZZZ','ZZ','Inactif',0,0);
            
            INSERT INTO ref.TypeVoie (Code, Libelle) VALUES ('R','Rue');
            INSERT INTO ref.TypeVoie (Code) SELECT v.c FROM (VALUES ('R')) AS v (c) WHERE NOT EXISTS (SELECT 1 FROM ref.TypeVoie WHERE Code = v.c);
            INSERT INTO ref.Pays (Code) SELECT v.c FROM (VALUES ('FRA')) AS v (c) WHERE NOT EXISTS (SELECT 1 FROM ref.Pays WHERE Code = v.c);
            INSERT rcs.Adresse (NumeroVoie, TypeVoie, NomVoie, CodePostal, Localite, CodeInsee, Pays)
                VALUES ('18', 'R', 'EDI', '38000', 'GRENOBLE', '38185', 'FRA');
            INSERT INTO jeu.CommandeWebV2 (CMDWB_ID_CMDWB, CMDWB_ID_DMND, CMDWB_CODE_GREFFE, CMDWB_ORIGINE, CMDWB_REFERENCE_COMMANDE, CMDWB_DATE_COMMANDE, CMDWB_FAMILLE, CMDWB_FLUX,
                CMDWB_NOM_REQUERANT, CMDWB_ID_ADRBS, CMDWB_ID_ADRBS_CORRIGEE, CMDWB_ETAT, CMDWB_ID_UTLST, CMDWB_DATE_MODIFICATION)
                VALUES (1,101,'9321','IG','REF1','20261001',2,@flux,'NOM EDI',SCOPE_IDENTITY(),NULL,'A',NULL,GETDATE());
            SELECT Id FROM soc.Compte WHERE CompteWindows = 'banc.livraison';
            """, cn);
        cmd.Parameters.AddWithValue("@flux", Flux(Greffe));
        var id = 0;
        await LiensDuJeu.PoserAsync(b.Connexion, cmd.CommandText, async () => id = (int)(await cmd.ExecuteScalarAsync())!);
        return new(b.Connexion, new Appelant(id, "banc.livraison", "TEST", false, false, false));
    }
}

internal static class BancAdresses
{
    public static async Task JouerAsync(Action<bool, string> exiger, string racine)
    {
        await using var b = await BaseJetable.CreerAsync("CwAdresses");
        var db = await BaseLivraison.CreerAsync(b, racine);
        const string g = BaseLivraison.Greffe;
        await db.Sql("""
            
            INSERT INTO ref.Commune (CodePostal, Nom, LocalitePostale, CodeInsee, EstPerime) VALUES ('38000','GRENOBLE',NULL,'38185',0),('38000','AUTRE',NULL,'38999',0),
                ('38000','PERIMEE',NULL,'38180',1),('38100','GRENOBLE',NULL,'38185',0);
            INSERT INTO ref.TypeVoie (Code) SELECT v.c FROM (VALUES ('R')) AS v (c) WHERE NOT EXISTS (SELECT 1 FROM ref.TypeVoie WHERE Code = v.c);
            INSERT INTO ref.Pays (Code) SELECT v.c FROM (VALUES ('FRA')) AS v (c) WHERE NOT EXISTS (SELECT 1 FROM ref.Pays WHERE Code = v.c);
            INSERT rcs.Adresse (NumeroVoie, TypeVoie, NomVoie, CodePostal, Localite, CodeInsee, Pays) VALUES
                ('3', 'R', 'DE LA LIBERTÉ', '38000', 'GRENOBLE', '38185', 'FRA'),
                ('4', 'R', 'DE LA LIBERTÉ', '38000', 'GRENOBLE', '38185', 'FRA'),
                ('8', 'R', 'LIBERTE AUTRE', '38000', 'AUTRE', '38999', 'FRA');
            """);
        await using var cn = await db.OuvrirAsync();
        var original = (byte[])(await db.Sql("SELECT CMDWB_FLUX FROM jeu.CommandeWebV2"))!;
        Task<AdresseCommandeLue?> Lire(string greffe = g) => AdressesCommandesWeb.LireAsync(cn, db.Agent, greffe, 1, default);
        var communes = await AdressesCommandesWeb.LocalitesAsync(cn, db.Agent, g, new("38000"), default);
        exiger(communes.Length == 2 && communes.All(c => c.CodePostal == "38000"), "localités du seul code postal demandé");
        var voies = await AdressesCommandesWeb.VoiesAsync(cn, db.Agent, g, new("38000","38185","12 bis liberte"), default);
        exiger(voies is [{ Saisie: "12 bis Rue DE LA LIBERTÉ" }], "voie de la commune, accent, numéro conservé et doublon écarté");
        exiger((await AdressesCommandesWeb.VoiesAsync(cn, db.Agent, g, new("38000","38185","12 bis Rue de la liberte"), default)).Length == 0,
            "voie déjà choisie, aucune nouvelle proposition");
        exiger((await AdressesCommandesWeb.VoiesAsync(cn, db.Agent, g, new("38200","38185","liberte"), default)).Length == 0,
            "aucune suggestion sur commune et code incompatibles");
        // NéoRIG 75b5223b3, ReferentielPostalRepository.cs:23-52. Seule la source postale est simulée.
        await db.Sql("""
            CREATE PROCEDURE dbo.RigChargerCodePostal @codePostal varchar(5), @codeGreffeRessort char(4) AS
            SELECT * FROM (VALUES ('VILLE POSTALE (38000)','VILLE POSTALE','38186'),('AUTRE (38100)','AUTRE','38187'))
                AS v(Libelle, Localite, CodeInsee) WHERE @codePostal='38000' AND @codeGreffeRessort IS NULL
            """);
        exiger(await AdressesCommandesWeb.LocalitesAsync(cn,db.Agent,g,new("38000"),default)
            is [{ CodePostal:"38000", Localite:"VILLE POSTALE", CodeInsee:"38186" }],
            "procédure postale, seule localité du code demandé, absente des communes locales");
        await db.Sql("""
            CREATE PROCEDURE dbo.RigChargerVoieDeLaCommune @codeINSEE varchar(6) AS
            SELECT Mot, Genre, Nom, Libelle FROM (VALUES
                (0,'','','',''), (1,'PLACE','PL','DES ÉTOILES','PLACE DES ÉTOILES'),
                (2,'ÉTOILE','R','DE L ÉTOILE','RUE DE L ÉTOILE')) AS v(Ordre,Mot,Genre,Nom,Libelle)
            WHERE @codeINSEE='38186' ORDER BY Ordre
            """);
        Task<VoieCommande[]> Proposer(string code, string saisie) =>
            AdressesCommandesWeb.VoiesAsync(cn,db.Agent,g,new("38000",code,saisie),default);
        exiger(await Proposer("38186","7B etoile") is [{ Saisie:"7B RUE DE L ÉTOILE" }, { Saisie:"7B PLACE DES ÉTOILES" }]
            && await db.Sql("SELECT COUNT(*) FROM rcs.Adresse WHERE CodeInsee='38186'") is 0,
            "voie jamais saisie au greffe, mot directeur prioritaire et numéro conservé");
        exiger(await Proposer("38187","etoile") is [] && await Proposer("38186","7B rue de l etoile") is []
            && await AdressesCommandesWeb.LocalitesAsync(cn,db.Agent,g,new("38000","CHE"),default) is [],
            "référentiel postal filtré par commune, voie déjà choisie et pays");
        var avant = (await Lire())!;
        exiger(avant is { Corrigee: false, Modifiable: true, Nom: "NOM EDI", Adresse.Voie: "18 rue EDI" }
            && avant.Destinataire.Lignes.SequenceEqual(["NOM FLUX","ETAGE 1","2 RUE DU FLUX"]), "fiche EDI distincte du destinataire du flux");
        var adresse = new AdresseLivraison("BAT B","7 voie hors liste","LES PRES","42","38001","HORS LISTE","FRA");
        Task<ResultatGeste> Sauver(AdresseCommandeLue lue, AdresseLivraison? a, string greffe = g, Appelant? agent = null)
            => db.Jouer(1,(geste,ct) => AdressesCommandesWeb.CorrigerAsync(geste,greffe,new(1,lue.IdCorrection,a),ct), auteur:agent);
        exiger(await Lire("9300") is null && !(await Sauver(avant, adresse, "9300")).Fait &&
            !(await Sauver(avant, adresse, agent: db.Agent with { CompteWindows = "usurpe" })).Fait, "greffe et identité vérifiés");
        await db.Sql("DELETE FROM soc.RoleFonction WHERE Role='BANC_LIV'");
        exiger(await Lire() is null && !(await Sauver(avant,adresse)).Fait, "droit retiré, lecture et correction refusées");
        await db.Sql("INSERT soc.RoleFonction (Role,Fonction) VALUES ('BANC_LIV','PROC_COMMANDES_WEB')");
        exiger(!(await Sauver(avant,adresse with { CodePostal = "38" })).Fait &&
            !(await Sauver(avant,adresse with { Pays = "ZZZ" })).Fait, "code français incomplet et pays désactivé refusés");
        exiger((await Sauver(avant,adresse)).Fait, "correction hors référentiel enregistrée");
        var apres = (await Lire())!;
        exiger(apres.Corrigee && apres.Adresse == adresse && apres.Destinataire.Lignes.SequenceEqual(
            ["NOM FLUX","BAT B","7 voie hors liste","LES PRES BP 42"]) && apres.Destinataire is { CodePostal:"38001", Localite:"HORS LISTE",
            CodePays:"FR", Email:"test@example.invalid" }, "correction relue, nom et mail reçus conservés");
        exiger(!(await Sauver(avant, adresse)).Fait, "correction périmée refusée");
        exiger((await Sauver(apres,null)).Fait && (await Lire())!.Destinataire.Lignes.SequenceEqual(avant.Destinataire.Lignes)
            && await db.Sql("SELECT COUNT(*) FROM rcs.Adresse") is 5, "retour au flux sans détruire la correction");
        var relu = (byte[])(await db.Sql("SELECT CMDWB_FLUX FROM jeu.CommandeWebV2"))!;
        exiger(original.SequenceEqual(relu) &&
            await db.Sql("SELECT NomVoie FROM rcs.Adresse JOIN jeu.CommandeWebV2 ON Id=CMDWB_ID_ADRBS WHERE CMDWB_NOM_REQUERANT='NOM EDI'") is "EDI",
            "flux identique octet par octet et adresse EDI intacte");
        await db.Sql("UPDATE jeu.CommandeWebV2 SET CMDWB_ETAT='T'");
        exiger((await Sauver(avant,adresse with { Voie=null, CodePostal=null, Pays="CHE" })).Fait &&
            (await Lire())!.Destinataire.CodePays == "CH", "boîte postale étrangère sans code français, état T");
        var etranger = (await Lire())!;
        await db.Sql("UPDATE jeu.CommandeWebV2 SET CMDWB_ETAT='V'");
        exiger((await Lire()) is { Modifiable:false } && !(await Sauver(etranger,adresse)).Fait && !(await Sauver(etranger,null)).Fait,
            "après traitement ni correction ni retour");
        await db.Sql("UPDATE jeu.CommandeWebV2 SET CMDWB_ETAT='A'");
        await db.AdresserAsync(1,"8305");
        var refusCorrection = await Sauver(etranger,adresse);
        var refusRetour = await Sauver(etranger,null);
        exiger(await Lire() is null && !refusCorrection.Fait && !refusRetour.Fait &&
            (int?)await db.Sql("SELECT CMDWB_ID_ADRBS_CORRIGEE FROM jeu.CommandeWebV2") == etranger.IdCorrection,
            "ligne du greffe, flux destiné à un autre greffe actif après lecture, aucune correction ni révocation");
        foreach (var code in new string?[] { "9317", "9999", "4242", null })
        {
            await db.AdresserAsync(1,code);
            var lue = await Lire();
            exiger(lue is not null && (await Sauver(lue, lue.Corrigee ? null : adresse)).Fait,
                $"greffe du flux fusionné, essai, inconnu ou absent accepté ({code ?? "sans code"})");
        }
        // Décision d'Arthur Lepley (conv-2956) : pas de correction tant qu'un autre membre du pli est validé.
        await db.Sql("""
            INSERT INTO jeu.CommandeWebV2 (CMDWB_ID_CMDWB, CMDWB_ID_DMND, CMDWB_CODE_GREFFE, CMDWB_ORIGINE, CMDWB_REFERENCE_COMMANDE, CMDWB_DATE_COMMANDE, CMDWB_FAMILLE, CMDWB_FLUX,
                CMDWB_NOM_REQUERANT, CMDWB_ID_ADRBS, CMDWB_ID_ADRBS_CORRIGEE, CMDWB_ETAT, CMDWB_ID_UTLST, CMDWB_DATE_MODIFICATION)
                SELECT 2,102,'9321','IG','REF1','20261001',2,CMDWB_FLUX,'NOM EDI',CMDWB_ID_ADRBS,NULL,'V',NULL,GETDATE()
                FROM jeu.CommandeWebV2 WHERE CMDWB_ID_CMDWB=1;
            INSERT INTO jeu.CommandeWebV2 (CMDWB_ID_CMDWB, CMDWB_ID_DMND, CMDWB_CODE_GREFFE, CMDWB_ORIGINE, CMDWB_REFERENCE_COMMANDE, CMDWB_DATE_COMMANDE, CMDWB_FAMILLE, CMDWB_FLUX,
                CMDWB_NOM_REQUERANT, CMDWB_ID_ADRBS, CMDWB_ID_ADRBS_CORRIGEE, CMDWB_ETAT, CMDWB_ID_UTLST, CMDWB_DATE_MODIFICATION)
                SELECT 3,103,'9321','IG','REF2','20261001',2,CMDWB_FLUX,'NOM EDI',CMDWB_ID_ADRBS,NULL,'V',NULL,GETDATE()
                FROM jeu.CommandeWebV2 WHERE CMDWB_ID_CMDWB=1;
            """);
        var pli = (await Lire())!;
        var autre = pli.Corrigee ? null : adresse;
        var refusPli = await Sauver(pli, autre);
        exiger(!refusPli.Fait && refusPli.Message.Contains("deux adresses", StringComparison.Ordinal) &&
            (int?)await db.Sql("SELECT CMDWB_ID_ADRBS_CORRIGEE FROM jeu.CommandeWebV2 WHERE CMDWB_ID_CMDWB=1") == pli.IdCorrection,
            "autre commande du pli validée, correction refusée et adresse inchangée");
        await db.Sql("UPDATE jeu.CommandeWebV2 SET CMDWB_ETAT='A' WHERE CMDWB_ID_CMDWB=2");
        exiger((await Sauver(pli, autre)).Fait, "pli sans autre commande validée, commande d'un autre pli validée ignorée");
    }
}
