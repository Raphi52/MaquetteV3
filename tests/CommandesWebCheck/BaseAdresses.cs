using System.Globalization;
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
        await using var cn = await OuvrirAsync();
        await using var cmd = new SqlCommand(sql, cn);
        return await cmd.ExecuteScalarAsync();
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
            CREATE TABLE v2.COMMANDE_WEB (
                CMDWB_ID_CMDWB int PRIMARY KEY, CMDWB_ID_DMND int, CMDWB_CODE_GREFFE varchar(4) NOT NULL,
                CMDWB_ORIGINE varchar(3) NOT NULL, CMDWB_REFERENCE_COMMANDE varchar(100) NOT NULL, CMDWB_DATE_COMMANDE datetime NOT NULL,
                CMDWB_FAMILLE tinyint NOT NULL, CMDWB_FLUX varbinary(max), CMDWB_NOM_REQUERANT varchar(255),
                CMDWB_ID_ADRBS int, CMDWB_ID_ADRBS_CORRIGEE int, CMDWB_ETAT char(1) NOT NULL,
                CMDWB_ID_UTLST int, CMDWB_DATE_MODIFICATION datetime NOT NULL);
            CREATE TABLE v2.PAYS (R_PAYS_VALEUR varchar(3) PRIMARY KEY, R_PAYS_CODE_PAYS_2C varchar(2),
                R_PAYS_LIBELLE_ECRAN varchar(80), R_PAYS_UTILISABLE_SAISIE bit, R_PAYS_CEE bit);
            INSERT v2.PAYS VALUES ('FRA','FR','France',1,1), ('CHE','CH','Suisse',1,0), ('ZZZ','ZZ','Inactif',0,0);
            CREATE TABLE v2.TYPE_VOIE (R_TYPEVOIE_VALEUR varchar(4) PRIMARY KEY, R_TYPEVOIE_LIBELLE_ECRAN varchar(40));
            INSERT v2.TYPE_VOIE VALUES ('R','Rue');
            INSERT rec.Adresse (NumeroVoie,TypeVoie,NomVoie,CodePostal,Localite,CodeInsee,Pays,EtatInfo)
                VALUES ('18','R','EDI','38000','GRENOBLE','38185','FRA','1');
            INSERT v2.COMMANDE_WEB VALUES (1,101,'9321','IG','REF1','20261001',2,@flux,'NOM EDI',SCOPE_IDENTITY(),NULL,'A',NULL,GETDATE());
            SELECT Id FROM soc.Compte WHERE CompteWindows = 'banc.livraison';
            """, cn);
        cmd.Parameters.AddWithValue("@flux", Encoding.UTF8.GetBytes("""
            <documentParIdentifiantCommande><coordonneesLivraison><adresseLigne1>NOM FLUX</adresseLigne1>
            <adresseLigne2>ETAGE 1</adresseLigne2><adresseLigne3>2 RUE DU FLUX</adresseLigne3>
            <codePostal>38000</codePostal><bureauDistributeur>GRENOBLE</bureauDistributeur>
            <codePays>FR</codePays><adresseEmail>test@example.invalid</adresseEmail></coordonneesLivraison></documentParIdentifiantCommande>
            """));
        var id = (int)(await cmd.ExecuteScalarAsync())!;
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
            CREATE TABLE v2.COMMUNE (R_COMMUNE_CODE_POSTAL varchar(5), R_COMMUNE_COMMUNE varchar(70),
                R_COMMUNE_LOCALITE_POSTALE varchar(70), R_COMMUNE_CODE_INSEE varchar(6), R_COMMUNE_CODE_PERIME bit);
            INSERT v2.COMMUNE VALUES ('38000','GRENOBLE',NULL,'38185',0),('38000','AUTRE',NULL,'38999',0),
                ('38000','PERIMEE',NULL,'38180',1),('38100','GRENOBLE',NULL,'38185',0);
            INSERT rec.Adresse (NumeroVoie,TypeVoie,NomVoie,CodePostal,Localite,CodeInsee,Pays,EtatInfo) VALUES
                ('3','R','DE LA LIBERTÉ','38000','GRENOBLE','38185','FRA','1'),
                ('4','R','DE LA LIBERTÉ','38000','GRENOBLE','38185','FRA','1'),
                ('8','R','LIBERTE AUTRE','38000','AUTRE','38999','FRA','1');
            """);
        await using var cn = await db.OuvrirAsync();
        var original = (byte[])(await db.Sql("SELECT CMDWB_FLUX FROM v2.COMMANDE_WEB"))!;
        Task<AdresseCommandeLue?> Lire(string greffe = g) => AdressesCommandesWeb.LireAsync(cn, db.Agent, greffe, 1, default);
        var communes = await AdressesCommandesWeb.LocalitesAsync(cn, db.Agent, g, new("38000"), default);
        exiger(communes.Length == 2 && communes.All(c => c.CodePostal == "38000"), "localités du seul code postal demandé");
        var voies = await AdressesCommandesWeb.VoiesAsync(cn, db.Agent, g, new("38000","38185","12 bis liberte"), default);
        exiger(voies is [{ Saisie: "12 bis Rue DE LA LIBERTÉ" }], "voie de la commune, accent, numéro conservé et doublon écarté");
        exiger((await AdressesCommandesWeb.VoiesAsync(cn, db.Agent, g, new("38000","38185","12 bis Rue de la liberte"), default)).Length == 0,
            "voie déjà choisie, aucune nouvelle proposition");
        exiger((await AdressesCommandesWeb.VoiesAsync(cn, db.Agent, g, new("38200","38185","liberte"), default)).Length == 0,
            "aucune suggestion sur commune et code incompatibles");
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
            && await db.Sql("SELECT COUNT(*) FROM rec.Adresse") is 5, "retour au flux sans détruire la correction");
        var relu = (byte[])(await db.Sql("SELECT CMDWB_FLUX FROM v2.COMMANDE_WEB"))!;
        exiger(original.SequenceEqual(relu) &&
            await db.Sql("SELECT NomVoie FROM rec.Adresse JOIN v2.COMMANDE_WEB ON Id=CMDWB_ID_ADRBS WHERE CMDWB_NOM_REQUERANT='NOM EDI'") is "EDI",
            "flux identique octet par octet et adresse EDI intacte");
        await db.Sql("UPDATE v2.COMMANDE_WEB SET CMDWB_ETAT='T'");
        exiger((await Sauver(avant,adresse with { Voie=null, CodePostal=null, Pays="CHE" })).Fait &&
            (await Lire())!.Destinataire.CodePays == "CH", "boîte postale étrangère sans code français, état T");
        var etranger = (await Lire())!;
        await db.Sql("UPDATE v2.COMMANDE_WEB SET CMDWB_ETAT='V'");
        exiger((await Lire()) is { Modifiable:false } && !(await Sauver(etranger,adresse)).Fait && !(await Sauver(etranger,null)).Fait,
            "après traitement ni correction ni retour");
    }
}
