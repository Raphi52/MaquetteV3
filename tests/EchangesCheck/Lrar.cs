// Section 6 du banc des ECHANGES : les RETOURS LA POSTE des LRAR Premium (lot 5 du plan-e9308773, 19/12/2026), refaits par le
// serveur V3 (Serveur\Socle\Echanges\LrarRetours.cs) et compares au code de RIG v2 joue sur les MEMES donnees.
//
//   1. le TEMOIN V2 (OracleV2\OracleLrar.proj) est construit depuis les sources de RIG v2 : CmdPlieuseRetourLaPosteEdiEntrant.cs,
//      SuiviEnveloppe.cs, RemboursementEnveloppe.cs, LrarInfo.cs, LrarDemat.cs et eTypeReceptionLrar.cs tels quels, sous
//      .NET Framework 4.8, sur un socle qui ne remplace que la plomberie (OracleV2\SocleLrar.cs) ;
//   2. deux mondes de bases jetables remplis des memes lignes : la V2 (COMMUN_RIG, base EDI, une base RIG par greffe, schema
//      dbo) et la V3 (le centre d'impression, lu seulement ; la base commune et une base V3 par greffe, migrations du depot) ;
//   3. le TRI : la V3 ecrit ses flux POSTE_STATUTS (quatre reglages du filtre des codes, pages de 3) ; ils sont compares a la
//      liste attendue, ecrite a la main depuis CmdPlieuseRetourLaPosteEdiSortant.cs (le tri V2 n'est pas joue : il ecrit
//      SVE_IS_NEW dans COMMUN_RIG et envoie des statuts aux sites GAGI) ; les memes flux sont donnes au monde V2 ;
//   4. l'INTEGRATION : le temoin V2 et la V3 integrent ; comparaison, 0 ecart attendu : chaque flux (etat, erreur), chaque
//      LRAR_INFOS (toutes colonnes), chaque LRAR_DEMAT (toutes colonnes, la date de creation « maintenant » masquee) ; puis
//      les valeurs attendues de chaque cas, sans la V2 ;
//   5. quatre passages de parametres (delai 0, negatif, nul, enorme, absent ; « ignorer » absent ou nul), un second passage
//      par la tache planifiee, une coupure en plein passage, les reglages, le centre d'impression injoignable ; la base du
//      centre d'impression de la V3 ne change JAMAIS (somme de controle avant et apres chaque appel de la V3).
// LE JEU EST FABRIQUE depuis le code V2, pas tire de la production : la COMMUN_RIG de SQL-DEV\DEV n'a pas ces tables
// (Serveur\Recopie\RepriseCommune.cs:40) et la base EDI_GREFFE_2025 n'est pas lisible par le banc. Types des tables du greffe :
// INFORMATION_SCHEMA de RIG_DEV (LRAR_INFOS, LRAR_DEMAT, lu le 19/12/2026) ; tables de COMMUN_RIG : classes generees de la V2
// (RigTools\SQL\COMMON\*.cs, RigPlieuse\SQL\IMP_ENVELOPPE.cs) ; tables des surveillances : les seules colonnes jointes.
using System.Data;
using RigV3.Bancs;
using System.Diagnostics;
using System.Globalization;
using System.Text.RegularExpressions;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using RigV3.Base;
using RigV3.Contrats.Socle;
using RigV3.Serveur;
using RigV3.Serveur.Socle.Echanges;
using RigV3.Serveur.Socle.Greffes;
using RigV3.Serveur.Socle.Supervision;

internal static partial class BancLrar
{
    private const string G1 = "3801", G2 = "6901", Autre = "7501", PasCree = "7502";
    private const string Delai = RetoursLrar.ParametreDelai, Ignorer = RetoursLrar.ParametreIgnorer, Conserves = RetoursLrar.ParametreCodesConserves;

    // Les tables du centre d'impression et du greffe des deux mondes, communes aux sections 6 et 6 bis (LrarReel.cs).
    private const string TablesCentre = """
        CREATE TABLE dbo.IMP_ENVELOPPE (IENV_ID_IMP_ENVELOPPE int NOT NULL PRIMARY KEY, IENV_CODEGREFFE varchar(5) NULL, IENV_NUM_DEMANDE varchar(20) NULL,
            IENV_DATAMATRIX_TIMBRE varchar(80) NULL, IENV_TYPE_TIMBRE varchar(20) NULL, IENV_CIP_ID_PLI varchar(14) NULL, IENV_DELETED bit NOT NULL,
            IENV_DATE_AFFRANCHISSEMENT datetime NULL, IENV_DATE_DISTRIBUTION datetime NULL,
            -- Le suivi du centre (LrarSuivi.cs), que la tache planifiee lit apres les statuts. Sans nombre de feuilles, une enveloppe n'est pas suivie.
            IENV_DATE_CREATION datetime NULL, IENV_DATE_IMPRESSION datetime NULL, IENV_NB_FEUILLE int NULL, IENV_CIP_TYPE_ENVOI char(1) NULL,
            IENV_CIP_DATE_HEURE_RETOUR_ANNONCE_DEPOT datetime NULL, IENV_PRIX_AFFRANCHISSEMENT money NULL, IENV_POIDS int NULL, IENV_ETAT char(1) NULL);
        CREATE TABLE dbo.IMP_FICHIER (IFIC_ID_IMP_FICHIER int IDENTITY(1, 1) NOT NULL PRIMARY KEY, IFIC_ID_IMP_ENVELOPPE int NOT NULL, IFIC_CODE_GREFFE varchar(5) NULL,
            IFIC_FICHIER_TYPE_FICHIER_RIG varchar(30) NULL, IFIC_FICHIER_ID int NULL, IFIC_NUM_ORDRE int NULL);
        CREATE TABLE dbo.SUIVI_ENVELOPPE (SVE_ID_SUIVI_ENVELOPPE int IDENTITY(1, 1) NOT NULL PRIMARY KEY, SVE_IENV_ID_IMP_ENVELOPPE int NULL,
            SVE_DATE_DEPOT datetime NULL, SVE_CODE_STATUT varchar(40) NOT NULL, SVE_DATE_HEURE_CHANGEMENT_STATUT datetime NULL,
            SVE_SITE_CHANGEMENT_STATUT varchar(30) NOT NULL, SVE_DATE_HEURE_ENREGISTREMENT_AMITEL datetime NULL, SVE_IS_NEW bit NULL);
        CREATE TABLE dbo.SUIVI_ENVELOPPE_CODE_STATUT (SVECS_CODE_STATUT varchar(40) NOT NULL PRIMARY KEY, SVECS_DESCRIPTION_STATUT varchar(200) NOT NULL,
            SVECS_FAMILLE_STATUT varchar(50) NULL, SVECS_TYPE_DATE_RIG varchar(20) NULL);
        CREATE TABLE dbo.REMBOURSEMENT_ENVELOPPE (RMB_ID_RMB int IDENTITY(1, 1) NOT NULL PRIMARY KEY, RMB_CODEGREFFE varchar(5) NOT NULL,
            RMB_DATE_REMBOURSEMENT_LA_POSTE datetime NULL, RMB_ID_IMP_ENVELOPPE int NULL);
        CREATE TABLE dbo.RIG_PARAMETRE (PARAM_ID int IDENTITY(1, 1) NOT NULL PRIMARY KEY, PARAM_NOM varchar(80) NOT NULL, PARAM_CODE_GREFFE varchar(40) NULL,
            PARAM_VALEUR_STRING varchar(1000) NULL, PARAM_VALEUR_INT int NULL, PARAM_VALEUR_BOOL bit NULL);
        """;

    // Le suivi d'une lettre : des tables de RIG v2 ; dans la V3, edi.LettreRecommandee et edi.StatutRecommande (EDI-024), lues et posees sous ces memes noms par les vues du jeu (LiensDuJeu.Recommandes.cs).
    private const string LettresV2 = """
        CREATE TABLE dbo.LRAR_INFOS (LRARI_NUM_LRAR varchar(13) NOT NULL PRIMARY KEY, LRARI_DATE_RECEPTION datetime NULL, LRARI_TYPE varchar(15) NOT NULL,
            LRARI_DATE_RECEPTION_NPAI_X datetime NULL, LRARI_DATE_NON_RECLAMEE_X datetime NULL, LRARI_DATE_PAS_ENVOYE_X datetime NULL,
            -- RIG_DEV, sys.default_constraints : CreateLrarInfo ne renseigne pas ce champ au renvoi.
            LRARI_DATE_REFUSE_X datetime NULL, LRARI_TYPE_DATE varchar(20) NULL, LRARI_SLN_CITATION bit NOT NULL DEFAULT (0), LRARI_ID_ENVELOPPE int NULL,
            LRARI_SMARTDATA varchar(80) NULL, LRARI_ID_PLI_CIP char(14) NULL, LRARI_MODE_TRAITEMENT varchar(40) NULL, LRARI_DATE_VALIDATION_RIG datetime NULL,
            LRARI_UTIL_MODIF varchar(max) NULL, LRARI_NUM_LRAR_RENVOYE varchar(13) NULL);
        CREATE TABLE dbo.LRAR_DEMAT (LRDMT_ID_LRDMT int IDENTITY(1, 1) NOT NULL PRIMARY KEY, LRDMT_DATE_DEPOT datetime NOT NULL, LRDMT_CODE_STATUT varchar(40) NOT NULL,
            LRDMT_DATE_HEURE_CHANGEMENT_STATUT datetime NOT NULL, LRDMT_SITE_CHANGEMENT_STATUT varchar(30) NOT NULL,
            LRDMT_DATE_HEURE_ENREGISTREMENT_AMITEL datetime NOT NULL, LRDMT_DATE_HEURE_CREA_RIG datetime NOT NULL, LRDMT_ETAT_TRAITEMENT int NOT NULL,
            LRDMT_DATE_TRAITEMENT datetime NULL, LRDMT_LIBELLE_ERREUR varchar(max) NULL, LRDMT_NUM_LRAR varchar(13) NULL);
        """;

    private const string TablesGreffe = """
        CREATE TABLE dbo.DEMANDE_EDITION (DMNED_ID_DMNED int NOT NULL PRIMARY KEY, DMNED_NUM_LRAR varchar(13) NULL, DMNED_VALEUR_ID_SOURCE int NULL,
            DMNED_CODE_ENTITE_SOURCE varchar(20) NULL, DMNED_ID_DMND int NULL,
            DMNED_PLIEUSE_DATE_IMPRESSION datetime NULL, DMNED_PLIEUSE_DATE_AFFRANCHISSEMENT datetime NULL, DMNED_PLIEUSE_DATE_REMISE datetime NULL);
        CREATE TABLE dbo.LIGNE_EDITION (LGEDT_ID_LGEDT int NOT NULL PRIMARY KEY, LGEDT_PLIEUSE_DATE_IMPRESSION datetime NULL,
            LGEDT_PLIEUSE_DATE_AFFRANCHISSEMENT datetime NULL, LGEDT_PLIEUSE_DATE_REMISE datetime NULL,
            LGEDT_PLIEUSE_PRIX_AFFRANCHISSEMENT money NULL, LGEDT_PLIEUSE_POIDS int NULL, LGEDT_PLIEUSE_NB_FEUILLE int NULL);
        CREATE TABLE dbo.GROUPE_IMPRESSION (GPIMP_NUM_GROUPE varchar(40), GPIMP_NOM_LOT varchar(50), GPIMP_PHASE_TRAITEMENT char(1),
            GPIMP_DATE_DEBUT datetime, GPIMP_DATE_FIN datetime);
        """;

    private sealed record Monde(string Nom, string Commun, string Edi, string BaseG1, string BaseG2, string Schema)
    {
        public string Base(string greffe) => greffe == G1 ? BaseG1 : BaseG2;
        public bool EstV2 => Schema == "dbo";
        public string Lettres => EstV2 ? "dbo.LRAR_INFOS" : "jeu.LettreSuivieV2";
        public string Statuts => EstV2 ? "dbo.LRAR_DEMAT" : "jeu.StatutRecommandeV2";
    }

    private sealed record Parametre(string Nom, string? Greffe, int? Entier, bool? Booleen, string? Texte);

    public static async Task JouerAsync(string racine, string sourcesV2, string dossierTemoin, Action<bool, string> exiger)
    {
        var ct = CancellationToken.None;
        var cas = new SortedSet<string>(StringComparer.Ordinal);
        void Exiger(bool ok, string quoi, params string[] couverts) { exiger(ok, "LRAR : " + quoi); if (ok) foreach (var c in couverts) cas.Add(c); }

        // --- 6.0 Le temoin V2.
        var sourceEntrant = Path.Combine(sourcesV2, @"Edi\DLL\EdiMetier\EdiPlieuse\CmdPlieuseRetourLaPosteEdiEntrant.cs");
        var sortieTemoin = Path.Combine(racine, "tests", "EchangesCheck", "binverif", "oracle-lrar") + Path.DirectorySeparatorChar;
        ExtraireReception(sourcesV2, sortieTemoin);
        var (codeConstruction, journalConstruction) = await Lancer("dotnet", ["build", Path.Combine(dossierTemoin, "OracleLrar.proj"), "--nologo", "-v:q",
                                                                              $"-p:OutputPath={sortieTemoin}", $"-p:SourcesV2={sourcesV2}"]);
        var exeTemoin = Path.Combine(sortieTemoin, "OracleLrar.exe");
        Exiger(codeConstruction == 0 && File.Exists(exeTemoin) && File.Exists(sourceEntrant),
            $"le temoin V2 des retours La Poste se construit depuis les sources V2 non modifiees (net48){(codeConstruction == 0 ? "" : " : " + (journalConstruction.Split('\n').FirstOrDefault(l => l.Contains("error ", StringComparison.OrdinalIgnoreCase))?.Trim() ?? Dernieres(journalConstruction)))}");
        if (codeConstruction != 0) return;

        // --- 6.1 Les bases jetables des deux mondes.
        var migrations = Path.Combine(racine, "Base", "migrations");
        await using var v2Commun = await BaseJetable.CreerAsync("LrarV2Commun");
        await using var v2Edi = await BaseJetable.CreerAsync("LrarV2Edi");
        await using var v2G1 = await BaseJetable.CreerAsync("LrarV2G" + G1);
        await using var v2G2 = await BaseJetable.CreerAsync("LrarV2G" + G2);
        await using var v3Plieuse = await BaseJetable.CreerAsync("LrarV3Plieuse");
        await using var v3Commune = await BaseJetable.CreerAsync("LrarV3Commune");
        await using var v3G1 = await BaseJetable.CreerAsync("LrarV3G" + G1);
        await using var v3G2 = await BaseJetable.CreerAsync("LrarV3G" + G2);
        foreach (var b in new[] { v3Commune, v3G1, v3G2 }) { await Migrateur.AppliquerAsync(b.Connexion, migrations); await LiensDuJeu.DemandesAsync(b.Connexion); await Jouer(b.Connexion, TypesDeRetour); }
        var mv2 = new Monde("V2", v2Commun.Connexion, v2Edi.Connexion, v2G1.Connexion, v2G2.Connexion, "dbo");
        var mv3 = new Monde("V3", v3Plieuse.Connexion, v3Commune.Connexion, v3G1.Connexion, v3G2.Connexion, "v2");
        Monde[] mondes = [mv2, mv3];

        // Les diligences, relances et reglages des natures : tables V2 (dbo) de RIG v2 ; dans la V3, rcs.* de la migration RCS-001 (lot 5 du
        // plan-ed72ac5b, modele neuf), remplies plus bas.
        const string DiligencesV2 = """
            CREATE TABLE dbo.RELANCE_RCS (RLCRC_ID_RLCRC int NOT NULL PRIMARY KEY, RLCRC_ID_INSTN int NULL, RLCRC_ID_DLGRC int NULL);
            CREATE TABLE dbo.DILIGENCE_RCS (DLGRC_ID_DLGRC int NOT NULL PRIMARY KEY, DLGRC_ID_ACTRC int NULL, DLGRC_NATURE_DILIGENCE varchar(10));
            CREATE TABLE dbo.NATURE_DILIGENCE_PARAM (NADIP_ID_NADIP int IDENTITY PRIMARY KEY,NADIP_NATURE_DILIGENCE varchar(10),
                NADIP_CODE_PARAM varchar(80), NADIP_TYPE_PARAM varchar(40), NADIP_NUM_ORDRE int, NADIP_VALEUR_PARAM varchar(100));
            """;
        foreach (var c in new[] { v2Commun.Connexion, v3Plieuse.Connexion }) await Sql(c, TablesCentre);
        await Sql(v2Edi.Connexion, """
            CREATE TABLE dbo.FLUX_ENTRANT (FLUENT_ID_FLUENT int IDENTITY(1, 1) NOT NULL PRIMARY KEY, FLUENT_CODE_EDI varchar(20) NOT NULL, FLUENT_CODE_GREFFE char(4) NOT NULL,
                FLUENT_ETAT int NOT NULL, FLUENT_FLUX varbinary(max) NULL, FLUENT_FLUX_TYPE varchar(3) NULL, FLUENT_RIG_ID int NULL, FLUENT_REFERENCE varchar(1024) NULL,
                FLUENT_DATE_CREATION datetime NOT NULL, FLUENT_DATE_RIG datetime NULL, FLUENT_ERREUR varchar(max) NULL);
            """);
        foreach (var m in mondes.Where(m => m.EstV2))
            foreach (var g in new[] { G1, G2 })
                await Sql(m.Base(g), TablesGreffe + LettresV2 + DiligencesV2 + "CREATE TABLE dbo.INSTANCE (INSTN_ID_INSTN int NOT NULL PRIMARY KEY); CREATE TABLE dbo.EVENEMENT_PROCEDURE (EVNPR_ID_EVNPR int NOT NULL PRIMARY KEY, EVNPR_NUMERO_SOURCE int NULL, EVNPR_ID_INSTN int NULL); "
                      + "CREATE TABLE dbo.ACTION_RCS (ACTRC_ID_ACTRC int NOT NULL PRIMARY KEY, ACTRC_ID_DSRCS int NULL); CREATE TABLE dbo.DOSSIER_RCS (DSSRC_ID_DSRCS int NOT NULL PRIMARY KEY); "
                      + "CREATE TABLE dbo.DEMANDE (DMND_ID_DMND int NOT NULL PRIMARY KEY, DMND_ID_ACTRC int NULL, DMND_ID_DSRCS int NULL, DMND_TEXTE_PARAMETRE varchar(max) NULL);");
        Console.WriteLine($"LRAR : bases {v2Commun.Nom}, {v2Edi.Nom}, {v2G1.Nom}, {v2G2.Nom} (V2) ; {v3Plieuse.Nom}, {v3Commune.Nom}, {v3G1.Nom}, {v3G2.Nom} (V3)");

        // --- 6.2 Le jeu, le meme des deux cotes. Dates relatives a T (le debut du banc) ; le delai de validation est de 48 h, les
        // statuts sont dates a 30 min au moins du seuil (les deux mondes ne tournent pas a la meme seconde).
        var now = DateTime.Now;
        var t = new DateTime(now.Year, now.Month, now.Day, now.Hour, now.Minute, 0);
        DateTime Il(double heures) => t.AddHours(-heures);
        var depuis = t.Date.AddDays(-30);
        var jourD = Il(144).Date;
        static string Num(int env) => "EDT" + env.ToString("D10", CultureInfo.InvariantCulture);
        static string Cip(int env) => "CIP" + env.ToString("D11", CultureInfo.InvariantCulture);

        string[][] codes =
        [
            ["LIVCFM", "Distribué", "RECEPTION"], ["RENATT", "Avisé, en instance", "NON_RECLAME"], ["AMIREC_LR_PLI_PERDU", "Pli perdu", "PLI_PERDU"],
            ["PCHCFM", "Pris en charge", ""], ["POCDSP", "Preuve de dépôt disponible", ""], ["PODDSP", "Avis de réception disponible", ""],
            ["LIVREO", "Livraison réorientée", ""], ["AMIREC_LR_PLI_A_REMBOURSER", "Pli à rembourser", ""], ["AMISUI_DEPOT", "Dépôt Amitel", ""],
            ["AMISUI_SUPPRESSION_PLI_LR_CIP", "Suppression du pli", ""], ["CFM", "Code fabrique du banc", ""],
        ];
        foreach (var c in codes)
            foreach (var cn in new[] { v2Commun.Connexion, v3Plieuse.Connexion })
                await Sql(cn, "INSERT INTO dbo.SUIVI_ENVELOPPE_CODE_STATUT (SVECS_CODE_STATUT, SVECS_DESCRIPTION_STATUT, SVECS_TYPE_DATE_RIG) VALUES (@c, @d, @t);",
                    ("@c", c[0]), ("@d", c[1]), ("@t", c[2] == "" ? null : c[2]));

        async Task Enveloppe(int id, string? greffe, string typeTimbre = "LR", bool supprimee = false, bool avecTimbre = true, DateTime? affranchissement = null)
        {
            foreach (var cn in new[] { v2Commun.Connexion, v3Plieuse.Connexion })
                await Sql(cn, """
                    INSERT INTO dbo.IMP_ENVELOPPE (IENV_ID_IMP_ENVELOPPE, IENV_CODEGREFFE, IENV_NUM_DEMANDE, IENV_DATAMATRIX_TIMBRE, IENV_TYPE_TIMBRE, IENV_CIP_ID_PLI, IENV_DELETED, IENV_DATE_AFFRANCHISSEMENT)
                    VALUES (@id, @g, @d, @t, @tt, @cip, @s, @affranchissement);
                    """, ("@id", id), ("@g", greffe), ("@d", "D" + id), ("@t", avecTimbre ? "DM" + id : null), ("@tt", typeTimbre),
                    ("@cip", avecTimbre ? Cip(id) : null), ("@s", supprimee),
                    ("@affranchissement", affranchissement));
        }
        async Task Statut(int id, int env, string code, double heures, DateTime? depot = null, DateTime? enregistre = null)
        {
            var le = Il(heures);
            foreach (var cn in new[] { v2Commun.Connexion, v3Plieuse.Connexion })
                await Sql(cn, """
                    SET IDENTITY_INSERT dbo.SUIVI_ENVELOPPE ON;
                    INSERT INTO dbo.SUIVI_ENVELOPPE (SVE_ID_SUIVI_ENVELOPPE, SVE_IENV_ID_IMP_ENVELOPPE, SVE_DATE_DEPOT, SVE_CODE_STATUT, SVE_DATE_HEURE_CHANGEMENT_STATUT,
                        SVE_SITE_CHANGEMENT_STATUT, SVE_DATE_HEURE_ENREGISTREMENT_AMITEL, SVE_IS_NEW) VALUES (@id, @e, @d, @c, @le, 'PIC ROISSY', @en, 0);
                    SET IDENTITY_INSERT dbo.SUIVI_ENVELOPPE OFF;
                    """, ("@id", id), ("@e", env), ("@d", depot ?? le.Date.AddDays(-1)), ("@c", code), ("@le", le), ("@en", enregistre ?? le.AddHours(1)));
        }
        async Task Lettre(string greffe, int env, DateTime? date = null, string? type = null, string? timbre = null, string? cip = null, string? mode = null)
        {
            foreach (var m in mondes)
                await Sql(m.Base(greffe), $"""
                    INSERT INTO {m.Lettres} (LRARI_NUM_LRAR, LRARI_DATE_RECEPTION, LRARI_TYPE, LRARI_TYPE_DATE, LRARI_SLN_CITATION, LRARI_ID_ENVELOPPE,
                        LRARI_SMARTDATA, LRARI_ID_PLI_CIP, LRARI_MODE_TRAITEMENT) VALUES (@n, @d, 'CIPREMIUM_LRAR', @t, 0, @e, @s, @c, @m);
                    """, ("@n", Num(env)), ("@d", date), ("@t", type), ("@e", env), ("@s", timbre), ("@c", cip), ("@m", mode));
        }
        async Task DematExistant(string greffe, int env, string code, DateTime depot, DateTime changement)
        {
            foreach (var m in mondes)
                await Sql(m.Base(greffe), $"""
                    INSERT INTO {m.Statuts} (LRDMT_DATE_DEPOT, LRDMT_CODE_STATUT, LRDMT_DATE_HEURE_CHANGEMENT_STATUT, LRDMT_SITE_CHANGEMENT_STATUT,
                        LRDMT_DATE_HEURE_ENREGISTREMENT_AMITEL, LRDMT_DATE_HEURE_CREA_RIG, LRDMT_ETAT_TRAITEMENT, LRDMT_NUM_LRAR) VALUES (@d, @c, @ch, 'PIC ROISSY', @en, @en, 1, @n);
                    """, ("@d", depot), ("@c", code), ("@ch", changement), ("@en", changement.AddHours(1)), ("@n", Num(env)));
        }
        async Task Parametres(params Parametre[] lignes)
        {
            foreach (var m in mondes)
                foreach (var (cn, table) in m.EstV2 ? new[] { (m.Commun, "dbo.RIG_PARAMETRE") } : new[] { (m.BaseG1, "commun.RIG_PARAMETRE"), (m.BaseG2, "commun.RIG_PARAMETRE") })
                {
                    await Sql(cn, $"DELETE FROM {table} WHERE PARAM_NOM IN (@a, @b, @c);", ("@a", Delai), ("@b", Ignorer), ("@c", Conserves));
                    foreach (var p in lignes)
                        await Sql(cn, $"INSERT INTO {table} (PARAM_NOM, PARAM_CODE_GREFFE, PARAM_VALEUR_INT, PARAM_VALEUR_BOOL, PARAM_VALEUR_STRING) VALUES (@n, @g, @i, @b, @s);",
                            ("@n", p.Nom), ("@g", p.Greffe), ("@i", p.Entier), ("@b", p.Booleen), ("@s", p.Texte));
                }
        }

        // Enveloppes, lettres, statuts : un cas par ligne (a..l = branches du cadrage, 1..21 = cas limites).
        // La preuve de dépôt de 1001 exige le timbre recommandé et la date du dépôt du statut 101.
        await Enveloppe(1001, G1, "3", affranchissement: Il(120).Date.AddDays(-1));
        foreach (var e in new[] { 1002, 1003, 1004, 1006, 1007, 1008, 1009, 1010, 1011, 1012, 1013, 1014, 1015, 1016, 1017, 1022, 1023, 1024 }) await Enveloppe(e, G1);
        await Enveloppe(1020, G1, typeTimbre: "0");             // l : lettre simple
        await Enveloppe(1021, G1, supprimee: true);             // l : enveloppe supprimee
        await Enveloppe(1025, G1, avecTimbre: false);           // h : ni timbre ni pli CIP
        await Enveloppe(2001, G2);
        await Enveloppe(2005, G2);
        await Enveloppe(7001, Autre);                           // 3 : greffe non actif
        foreach (var e in new[] { 1001, 1002, 1004, 1006, 1008, 1009, 1011, 1012, 1013, 1014, 1015, 1016, 1017, 1020, 1021, 1025 }) await Lettre(G1, e);
        await Lettre(G1, 1003, timbre: "");                     // vide : un timbre vide est nul
        await Lettre(G1, 1007, Il(240), "RECEPTION", "PRESET", null, "INDEFINI");   // g, h
        await Lettre(G1, 1010, mode: "INDEFINI");               // i : INDEFINI devient SURV
        await Lettre(G1, 1024, Il(480), "RECEPTION", "DM1024", Cip(1024), "INDEFINI"); // 20 : deja integree par la V2
        await Lettre(G2, 2001);
        await Lettre(G2, 2005);
        await DematExistant(G1, 1008, "POCDSP", jourD, Il(144));
        await DematExistant(G1, 1008, "POCDSP", jourD, Il(144));   // 19 : un doublon deja la (385 groupes dans RIG_DEV)
        await DematExistant(G1, 1024, "LIVCFM", Il(528).Date, Il(480));
        await DematExistant(G1, 1024, "POCDSP", Il(528).Date, Il(528));

        await Statut(101, 1001, "PCHCFM", 120);                 // e : sans type de date
        await Statut(102, 1001, "LIVCFM", 72);                  // b, 21
        await Statut(103, 1002, "LIVCFM", 47.5);                // a, 16 : 30 min avant le seuil
        await Statut(104, 1003, "LIVCFM", 48.5);                // b, 16 : 30 min apres le seuil
        await Statut(105, 1004, "LIVCFM", 72);                  // c : statut posterieur, ignorer = faux
        await Statut(106, 1004, "RENATT", 49);
        await Statut(107, 1006, "LIVCFM", 72);                  // 17 : posterieurs ignores
        await Statut(108, 1006, "PODDSP", 48);
        await Statut(109, 1006, "AMISUI_DEPOT", 48);
        await Statut(110, 1006, "LIVREO", 48);
        await Statut(111, 1006, "PCHCFM", 72);                  // 17 : meme instant
        await Statut(112, 1006, "livreo", 47);                  // 12 : minuscules
        await Statut(113, 1006, "AARCFM", 46);                  // 17 : un acheminement tardif ne contredit pas la remise (V2 ae2c2f5fe, demande 2060)
        await Statut(201, 2005, "LIVCFM", 72);                  // d : statut posterieur, ignorer = vrai
        await Statut(202, 2005, "RENATT", 49);
        await Statut(203, 2001, "LIVCFM", 72);
        await Statut(301, 1007, "LIVCFM", 72);                  // g, h
        await Statut(302, 1008, "POCDSP", 96, jourD.AddHours(14.5));   // f, 19 : date de depot avec heure
        await Statut(303, 1008, "POCDSP", 95, jourD);           // f, 19
        await Statut(304, 1008, "POCDSP", 94, jourD.AddDays(-1));      // jumeau : autre date de depot
        await Statut(305, 1009, "AMIREC_LR_PLI_PERDU", 72);     // i : SURV par la 1re requete ; pli perdu
        await Statut(306, 1010, "PCHCFM", 72);                  // i : 2e requete
        await Statut(307, 1011, "PCHCFM", 72);                  // i : 3e requete
        await Statut(308, 1012, RetoursLrar.StatutRemboursement, 72);  // k
        foreach (var (id, env) in new[] { (309, 1013), (310, 1014), (311, 1015), (312, 1016), (313, 1017) }) await Statut(id, env, "LIVCFM", 72);   // j, 5, 6, 7
        await Statut(314, 1020, "LIVCFM", 72);                  // l
        await Statut(315, 1021, "LIVCFM", 72);                  // l
        await Statut(316, 1021, "AMISUI_SUPPRESSION_PLI_LR_CIP", 70);  // l
        await Statut(317, 1022, "LIVCFM", 72);                  // l : enveloppe sans lettre
        await Statut(318, 1023, "LIVCFM", 960);                 // enregistre avant Echanges:Lrar:Depuis
        await Statut(319, 7001, "LIVCFM", 72);                  // 3
        await Statut(320, 1024, "LIVCFM", 480, Il(528).Date);   // 20
        await Statut(321, 1024, "POCDSP", 528, Il(528).Date);   // 20
        await Statut(322, 1025, "PCHCFM", 72);                  // h
        await Statut(323, 1025, "CFM", 96);                     // 12 : contenu dans « LIVCFM »

        // Les surveillances de 1009, 1010, 1011 (LrarInfo.cs:202-255) ; 1001 a un evenement sans relance (jumeau : pas SURV).
        // La 3e requete lit « IdDiligenceRcs=72 » en coupant son dernier chiffre (len(CHARINDEX(...)) = 1) : elle trouve la diligence 7.
        foreach (var m in mondes)
        {
            var s = m.Schema;
            var diligences = m.EstV2
                ? "INSERT INTO dbo.RELANCE_RCS VALUES (1, 50, 70), (2, NULL, 71), (3, NULL, 7); " +
                  "INSERT INTO dbo.DILIGENCE_RCS VALUES (70, NULL, 'SDCA'), (71, 300, 'SDBE'), (7, NULL, 'SDBE'), (72, NULL, 'SDBE');"
                : "INSERT INTO rcs.NatureDiligence (Code) VALUES ('SDCA'), ('SDBE'); INSERT INTO rcs.TypeRelance (Code) VALUES ('S'); " +
                  "SET IDENTITY_INSERT rcs.Diligence ON; INSERT INTO rcs.Diligence (Id, IdActionRcs, NatureDiligence) VALUES (70, NULL, 'SDCA'), (71, 300, 'SDBE'), (7, NULL, 'SDBE'), (72, NULL, 'SDBE'); SET IDENTITY_INSERT rcs.Diligence OFF; " +
                  "SET IDENTITY_INSERT rcs.Relance ON; INSERT INTO rcs.Relance (Id, IdInstance, IdDiligence, NumeroOrdre, DateRelance, TypeRelance) " +
                  "VALUES (1, 50, 70, 1, '20260101', 'S'), (2, NULL, 71, 1, '20260101', 'S'), (3, NULL, 7, 1, '20260101', 'S'); SET IDENTITY_INSERT rcs.Relance OFF;";
            await Sql(m.BaseG1, $"""
                INSERT INTO {LiensDuJeu.CibleDe(s + ".DEMANDE_EDITION")} (DMNED_ID_DMNED, DMNED_NUM_LRAR, DMNED_VALEUR_ID_SOURCE, DMNED_CODE_ENTITE_SOURCE, DMNED_ID_DMND) VALUES (1, '{Num(1009)}', 900, 'EVT_PROC', NULL), (2, '{Num(1010)}', NULL, NULL, 1000), (3, '{Num(1011)}', NULL, NULL, 1001),
                    (4, '{Num(1001)}', 901, 'EVT_PROC', NULL);
                INSERT INTO {LiensDuJeu.CibleDe(s + ".EVENEMENT_PROCEDURE")} (EVNPR_ID_EVNPR, EVNPR_NUMERO_SOURCE, EVNPR_ID_INSTN) VALUES (1, 900, 50), (2, 901, 51);
                INSERT INTO {LiensDuJeu.CibleDe(s + ".INSTANCE")} (INSTN_ID_INSTN) VALUES (50), (51);
                {diligences}
                {(m.EstV2 ? "ALTER TABLE dbo.DEMANDE_EDITION ADD DMNED_LOT varchar(50),DMNED_NUM_GROUPE varchar(40),DMNED_MODE_ENVOI int,DMNED_ID_DSRCS int;" : "")}
                INSERT INTO {LiensDuJeu.CibleDe(s + ".DEMANDE")} (DMND_ID_DMND, DMND_ID_ACTRC, DMND_ID_DSRCS, DMND_TEXTE_PARAMETRE) VALUES (1000, 300, NULL, NULL), (1001, NULL, 400, 'IdDiligenceRcs=72');
                """);
            await Sql(m.BaseG1, m.EstV2
                ? "INSERT INTO dbo.ACTION_RCS VALUES (300, 400); INSERT INTO dbo.DOSSIER_RCS VALUES (400);"
                : """
                  SET IDENTITY_INSERT rcs.Dossier ON;
                  INSERT INTO rcs.Dossier (Id, TypeRcs, NumeroGestion, DateImmatriculation, MotifImmatriculation, EstSansActivite, ModifieLe, EtatDossier, EstSirenProvisoire, EstAccre, EstAutoEntrepreneur, EstEirl, EstAutoEntrepreneurRegularise)
                  VALUES (400, 'B', '2021B00400', '20210301', 'C', 0, SYSDATETIME(), '1', 0, 0, 0, 0, 0);
                  SET IDENTITY_INSERT rcs.Dossier OFF;
                  SET IDENTITY_INSERT rcs.Action ON;
                  INSERT INTO rcs.Action (Id, IdDossier, CodeProcessus, EtatAction) VALUES (300, 400, 'MB1', '1');
                  SET IDENTITY_INSERT rcs.Action OFF;
                  """);
        }
        Parametre[] parametresNominaux = [new(Delai, null, 48, null, null), new(Delai, "9999", 0, null, null), new(Ignorer, G1, null, false, null), new(Ignorer, G2, null, true, null)];
        await Parametres(parametresNominaux);
        var lettresInitiales = new Dictionary<int, string> { [1024] = await LettreTexte(mv3, G1, 1024), [-1024] = string.Join(" ; ", await DematTexte(mv3, G1, 1024)) };

        // La base du centre d'impression de la V3 ne doit jamais changer : somme de controle avant et apres chaque appel.
        var ecrituresCentre = new List<string>();
        async Task<string> Somme() => string.Join("|", await Lignes(v3Plieuse.Connexion, """
            SELECT (SELECT COUNT(*) FROM dbo.SUIVI_ENVELOPPE), (SELECT CHECKSUM_AGG(BINARY_CHECKSUM(*)) FROM dbo.SUIVI_ENVELOPPE),
                   (SELECT COUNT(*) FROM dbo.IMP_ENVELOPPE), (SELECT CHECKSUM_AGG(BINARY_CHECKSUM(*)) FROM dbo.IMP_ENVELOPPE),
                   (SELECT CHECKSUM_AGG(BINARY_CHECKSUM(*)) FROM dbo.SUIVI_ENVELOPPE_CODE_STATUT), (SELECT COUNT(*) FROM dbo.REMBOURSEMENT_ENVELOPPE),
                   (SELECT CHECKSUM_AGG(BINARY_CHECKSUM(*)) FROM dbo.REMBOURSEMENT_ENVELOPPE),
                   (SELECT CHECKSUM_AGG(BINARY_CHECKSUM(*)) FROM dbo.RIG_PARAMETRE);
            """));
        async Task<T> SansEcrireLeCentre<T>(string quoi, Func<Task<T>> appel)
        {
            var avant = await Somme();
            var r = await appel();
            if (await Somme() != avant) ecrituresCentre.Add(quoi);
            return r;
        }
        async Task<SqlConnection> Ouvrir(string cn) { var c = new SqlConnection(cn); await c.OpenAsync(ct); return c; }
        Task<(int Lus, int Extraits, int Introuvables)> ExtraireV3(string greffe, int page) => SansEcrireLeCentre("tri " + greffe, async () =>
        {
            await using var plieuse = await RetoursLrar.OuvrirPlieuseAsync(v3Plieuse.Connexion, ct);
            await using var commune = await Ouvrir(v3Commune.Connexion);
            await using var bg = await Ouvrir(mv3.Base(greffe));
            return await RetoursLrar.ExtraireAsync(plieuse, commune, bg, greffe, depuis, DateTime.Now, ct, page);
        });
        Task<(int Integres, int EnAttente, int EnErreur, int RemboursementsNonRepris, List<string> Erreurs, List<string> PlisPerdus)> IntegrerV3(string greffe)
            => SansEcrireLeCentre("integration " + greffe, async () =>
            {
                await using var plieuse = await RetoursLrar.OuvrirPlieuseAsync(v3Plieuse.Connexion, ct);
                await using var commune = await Ouvrir(v3Commune.Connexion);
                await using var bg = await Ouvrir(mv3.Base(greffe));
                return await RetoursLrar.IntegrerAsync(plieuse, commune, bg, greffe, () => DateTime.Now, ct);
            });
        string[] ArgumentsTemoin() => ["--commun", PourV2(v2Commun.Connexion), "--edi", PourV2(v2Edi.Connexion), "--greffe", $"{G1}={PourV2(v2G1.Connexion)}",
                                       "--greffe", $"{G2}={PourV2(v2G2.Connexion)}", "--actifs", $"{G1},{G2}"];

        // --- 6.3 Le tri par la V3, compare a la liste attendue ; quatre reglages du filtre des codes.
        async Task<List<string>> FluxV3(string greffe) => await Lignes(v3Commune.Connexion,
            "SELECT RigId, Etat, ISNULL(Erreur, '') FROM edi.FluxEntrant WHERE CodeEdi = @e AND CodeGreffe = @g ORDER BY RigId;", ("@e", RetoursLrar.CodeEdi), ("@g", greffe));
        static string Introuvable(int id) => $"{id} | 7 | Le LRAR avec l'id suivi enveloppe {id} est introuvable dans le greffe {G1}";
        List<string> Attendus(IEnumerable<int> extraits, bool avecIntrouvable)
            => [.. extraits.Select(i => $"{i} | 1 | ").Concat(avecIntrouvable ? new[] { Introuvable(317) } : Array.Empty<string>()).OrderBy(l => int.Parse(l.Split(' ')[0], CultureInfo.InvariantCulture))];
        int[] tousG1 = [101, 102, 103, 104, 105, 106, 107, 108, 109, 110, 111, 112, 113, 301, 302, 303, 304, 305, 306, 307, 308, 309, 310, 311, 312, 313, 320, 321, 322, 323];
        int[] tousG2 = [201, 202, 203];
        var variantes = new (string Nom, Parametre? Filtre, int Page, int[] G1, bool Introuvable, int[] G2, string Cas)[]
        {
            ("« LIVCFM,PODDSP »", new(Conserves, null, null, null, "LIVCFM,PODDSP"), 1000, [102, 103, 104, 105, 107, 108, 301, 309, 310, 311, 312, 313, 320, 323], true, [201, 203], "12"),
            ("present mais nul", new(Conserves, null, null, null, null), 1000, [], false, [], "10"),
            ("« * »", new(Conserves, null, null, null, "*"), 1000, tousG1, true, tousG2, "l"),
            ("absent, pages de 3 statuts", null, 3, tousG1, true, tousG2, "9"),
        };
        foreach (var v in variantes)
        {
            await Sql(v3Commune.Connexion, "DELETE FROM edi.FluxEntrant WHERE CodeEdi = @e;", ("@e", RetoursLrar.CodeEdi));
            await Parametres([.. parametresNominaux, .. v.Filtre is null ? Array.Empty<Parametre>() : [v.Filtre]]);
            var b1 = await ExtraireV3(G1, v.Page);
            var b2 = await ExtraireV3(G2, v.Page);
            var ecartsG1 = Ecarts(Attendus(v.G1, v.Introuvable), await FluxV3(G1));
            var ecartsG2 = Ecarts(Attendus(v.G2, false), await FluxV3(G2));
            Exiger(ecartsG1.Count == 0 && ecartsG2.Count == 0 && b1.Extraits == v.G1.Length && b2.Extraits == v.G2.Length,
                $"tri, codes conserves {v.Nom} : {b1.Extraits + b2.Extraits} flux extraits, {b1.Introuvables} sans lettre -- la liste attendue, ni plus ni moins "
                + $"(lettre simple 314, enveloppe supprimee 315, suppression 316, avant Depuis 318, autre greffe 319 ecartes){Liste(ecartsG1.Concat(ecartsG2))}", v.Cas, "l", "3");
        }
        var reference = (string?)await Scalaire(v3Commune.Connexion, "SELECT Reference FROM edi.FluxEntrant WHERE RigId = 101;");
        var lusAvant = await FluxV3(G1);
        var bis = await ExtraireV3(G1, 1000);
        Exiger(reference == "E0000001001 D1001 " + Cip(1001) && bis.Extraits == 0 && bis.Introuvables == 0 && bis.Lus > 0 && (await FluxV3(G1)).SequenceEqual(lusAvant),
            $"tri : reference du flux « E<enveloppe sur 10> <demande> <pli CIP> » ({reference}) ; un second tri relit {bis.Lus} statuts et n'ecrit rien (memoire edi.FluxEntrant)", "19", "18");

        // Les flux de la V3 deviennent ceux du monde V2 (memes identifiants) ; leurs dates de creation sont etalees d'une seconde
        // par flux : l'ordre d'integration (par date de creation) est le meme des deux cotes.
        var baseFlux = t.AddDays(-1);
        await Sql(v3Commune.Connexion, "UPDATE edi.FluxEntrant SET CreeLe = DATEADD(SECOND, Id, @b) WHERE CodeEdi = @e;", ("@b", baseFlux), ("@e", RetoursLrar.CodeEdi));
        foreach (var l in await Lignes(v3Commune.Connexion, "SELECT Id FROM edi.FluxEntrant WHERE CodeEdi = @e ORDER BY Id;", ("@e", RetoursLrar.CodeEdi)))
            await CopierFlux(int.Parse(l, CultureInfo.InvariantCulture));
        async Task CopierFlux(int id) => await Sql(v2Edi.Connexion, """
            SET IDENTITY_INSERT dbo.FLUX_ENTRANT ON;
            INSERT INTO dbo.FLUX_ENTRANT (FLUENT_ID_FLUENT, FLUENT_CODE_EDI, FLUENT_CODE_GREFFE, FLUENT_ETAT, FLUENT_FLUX_TYPE, FLUENT_RIG_ID, FLUENT_REFERENCE, FLUENT_DATE_CREATION, FLUENT_ERREUR, FLUENT_FLUX)
            SELECT Id, CodeEdi, CodeGreffe, Etat, Type, RigId, Reference, CreeLe, Erreur, Flux FROM [
            """ + new SqlConnectionStringBuilder(v3Commune.Connexion).InitialCatalog + "].edi.FluxEntrant WHERE Id = @id; SET IDENTITY_INSERT dbo.FLUX_ENTRANT OFF;", ("@id", id));
        async Task<int> InjecterFlux(int rigId, string greffe, int env)
        {
            await Sql(v3Commune.Connexion, """
                INSERT INTO edi.FluxEntrant (CodeEdi, CodeGreffe, Etat, Type, RigId, Reference, CreeLe) VALUES (@e, @g, 1, 'XML', @r, @ref, @b);
                UPDATE edi.FluxEntrant SET CreeLe = DATEADD(SECOND, Id, @b) WHERE Id = SCOPE_IDENTITY();
                """, ("@e", RetoursLrar.CodeEdi), ("@g", greffe), ("@r", rigId), ("@ref", $"E{env:D10} D{env} {Cip(env)}"), ("@b", baseFlux));
            var id = Convert.ToInt32(await Scalaire(v3Commune.Connexion, "SELECT MAX(Id) FROM edi.FluxEntrant;"), CultureInfo.InvariantCulture);
            await CopierFlux(id);
            return id;
        }

        // Ce qui change entre le tri et l'integration (les deux mondes) : j, 5, 6, 7.
        foreach (var m in mondes)
        {
            await Sql(m.Commun, "DELETE FROM dbo.SUIVI_ENVELOPPE WHERE SVE_ID_SUIVI_ENVELOPPE = 309;");
            await Sql(m.Commun, "DELETE FROM dbo.IMP_ENVELOPPE WHERE IENV_ID_IMP_ENVELOPPE = 1014;");
            await Sql(m.Commun, "UPDATE dbo.IMP_ENVELOPPE SET IENV_CODEGREFFE = NULL WHERE IENV_ID_IMP_ENVELOPPE = 1015;");
            await Sql(m.Commun, "UPDATE dbo.IMP_ENVELOPPE SET IENV_CODEGREFFE = @g WHERE IENV_ID_IMP_ENVELOPPE = 1016;", ("@g", G2));
            await Sql(m.BaseG1, $"UPDATE {m.Lettres} SET LRARI_ID_ENVELOPPE = NULL WHERE LRARI_NUM_LRAR = @n;", ("@n", Num(1017)));
        }

        // --- 6.4 L'integration, des deux cotes, puis la comparaison.
        async Task<List<string>> Photo(Monde m)
        {
            var l = new List<string>();
            l.AddRange((await Lignes(m.Edi, m.EstV2
                ? "SELECT FLUENT_ID_FLUENT, RTRIM(FLUENT_CODE_GREFFE), FLUENT_ETAT, FLUENT_RIG_ID, FLUENT_REFERENCE, FLUENT_ERREUR, CASE WHEN FLUENT_DATE_RIG IS NULL THEN '-' ELSE '{date}' END FROM dbo.FLUX_ENTRANT ORDER BY 1;"
                : "SELECT Id, CodeGreffe, Etat, RigId, Reference, Erreur, CASE WHEN IntegreLe IS NULL THEN '-' ELSE '{date}' END FROM edi.FluxEntrant WHERE CodeEdi = 'POSTE_STATUTS' ORDER BY Id;"))
                .Select(x => "flux " + x));
            foreach (var g in new[] { G1, G2 })
            {
                l.AddRange((await Lignes(m.Base(g), $"SELECT * FROM {m.Lettres} ORDER BY LRARI_NUM_LRAR;")).Select(x => g + " lettre " + x));
                l.AddRange((await Lignes(m.Base(g), $"""
                    SELECT LRDMT_ID_LRDMT, LRDMT_DATE_DEPOT, LRDMT_CODE_STATUT, LRDMT_DATE_HEURE_CHANGEMENT_STATUT, LRDMT_SITE_CHANGEMENT_STATUT,
                           LRDMT_DATE_HEURE_ENREGISTREMENT_AMITEL, CASE WHEN LRDMT_DATE_HEURE_CREA_RIG >= @t THEN '{"{maintenant}"}' ELSE CONVERT(varchar(23), LRDMT_DATE_HEURE_CREA_RIG, 121) END,
                           LRDMT_ETAT_TRAITEMENT, LRDMT_DATE_TRAITEMENT, LRDMT_LIBELLE_ERREUR, LRDMT_NUM_LRAR
                    FROM {m.Statuts} ORDER BY 1;
                    """, ("@t", t))).Select(x => g + " demat " + x));
            }
            return l;
        }
        async Task<(List<string> V2, List<string> V3, List<string> Ecarts, string Temoin)> Passage(string nom)
        {
            var (code, sortie) = await Lancer(exeTemoin, ArgumentsTemoin());
            var p1 = await IntegrerV3(G1);
            var p2 = await IntegrerV3(G2);
            dernierBilan = (p1.Integres + p2.Integres, p1.EnAttente + p2.EnAttente, p1.EnErreur + p2.EnErreur, p1.RemboursementsNonRepris + p2.RemboursementsNonRepris,
                            [.. p1.PlisPerdus, .. p2.PlisPerdus]);
            var a = await Photo(mv2);
            var b = await Photo(mv3);
            var resume = code == 0 ? string.Join(" / ", sortie.Split('\n').Select(x => x.Trim()).Where(x => x.StartsWith("integres=", StringComparison.Ordinal))) : "ECHEC " + Dernieres(sortie);
            Console.WriteLine($"LRAR : passage {nom} -- temoin V2 : {resume} ; V3 : {dernierBilan.Integres} integres, {dernierBilan.EnAttente} en attente, {dernierBilan.EnErreur} en erreur");
            return (a, b, Ecarts(a, b), code == 0 ? resume : "ECHEC " + Dernieres(sortie));
        }
        var (photoV2, photoV3, ecarts, temoin) = await Passage("principal");
        Exiger(ecarts.Count == 0 && photoV3.Count > 60 && temoin.StartsWith("integres=", StringComparison.Ordinal),
            $"V3 = V2 sur les memes flux, 0 ecart : {photoV3.Count} lignes comparees colonne a colonne (flux, LRAR_INFOS, LRAR_DEMAT des deux greffes){Liste(ecarts)}");
        if (ecarts.Count > 0) foreach (var l in photoV3) Console.WriteLine("      " + l);

        // Ce que la V3 doit avoir ecrit, sans la V2 : si le temoin et la V3 avaient tort ensemble, ces controles le diraient.
        string D(double h) => Il(h).ToString("yyyy-MM-dd HH:mm:ss.fff", CultureInfo.InvariantCulture);
        async Task Lettres(string quoi, string[] couverts, params (string Greffe, int Env, string Attendu)[] attendus)
        {
            var faux = new List<string>();
            foreach (var (g, e, a) in attendus) { var lu = await LettreTexte(mv3, g, e); if (lu != a) faux.Add($"{Num(e)} : « {lu} » au lieu de « {a} »"); }
            Exiger(faux.Count == 0, quoi + Liste(faux), couverts);
        }
        async Task Demats(string quoi, string[] couverts, params (string Greffe, int Env, string Attendu)[] attendus)
        {
            var faux = new List<string>();
            foreach (var (g, e, a) in attendus) { var lu = string.Join(",", await DematTexte(mv3, g, e)); if (lu != a) faux.Add($"{Num(e)} : « {lu} » au lieu de « {a} »"); }
            Exiger(faux.Count == 0, quoi + Liste(faux), couverts);
        }
        async Task<string> EtatFlux(int rigId) => string.Join(" ; ", await Lignes(v3Commune.Connexion,
            "SELECT CONVERT(varchar(10), Etat) + ' ' + ISNULL(Erreur, '') FROM edi.FluxEntrant WHERE RigId = @r;", ("@r", rigId)));
        async Task<string> IdFlux(int rigId) => Convert.ToString(await Scalaire(v3Commune.Connexion, "SELECT Id FROM edi.FluxEntrant WHERE RigId = @r;", ("@r", rigId)), CultureInfo.InvariantCulture)!;

        await Lettres("lettres validees : date et type du statut, timbre et pli CIP de l'enveloppe, mode INDEFINI", ["b", "21", "16", "c", "d", "17", "vide"],
            (G1, 1001, $"{D(72)} | RECEPTION | DM1001 | {Cip(1001)} | INDEFINI"), (G1, 1003, $"{D(48.5)} | RECEPTION | DM1003 | {Cip(1003)} | INDEFINI"),
            (G1, 1004, $"{D(49)} | NON_RECLAME | DM1004 | {Cip(1004)} | INDEFINI"), (G2, 2005, $"{D(49)} | NON_RECLAME | DM2005 | {Cip(2005)} | INDEFINI"),
            (G1, 1006, $"{D(72)} | RECEPTION | DM1006 | {Cip(1006)} | INDEFINI"), (G2, 2001, $"{D(72)} | RECEPTION | DM2001 | {Cip(2001)} | INDEFINI"));
        Exiger(await LettreTexte(mv3, G1, 1002) == "NULL | NULL | NULL | NULL | NULL" && await EtatFlux(103) == "1 ",
            "delai pas encore passe (47 h 30) : rien n'est ecrit sur la lettre, pas meme son mode ; le flux reste a traiter", "a", "16");
        await Lettres("lettre deja datee : date intacte, timbre garde, pli CIP complete ; enveloppe sans timbre : rien a completer", ["g", "h"],
            (G1, 1007, $"{D(240)} | RECEPTION | PRESET | {Cip(1007)} | INDEFINI"), (G1, 1025, "NULL | NULL | NULL | NULL | INDEFINI"));
        await Lettres("mode SURV par chacune des trois requetes (la 3e coupe le dernier chiffre de l'identifiant, comme la V2) ; jumeau : un evenement sans relance reste INDEFINI",
            ["i"], (G1, 1009, $"{D(72)} | PLI_PERDU | DM1009 | {Cip(1009)} | SURV"), (G1, 1010, $"NULL | NULL | DM1010 | {Cip(1010)} | SURV"),
            (G1, 1011, $"NULL | NULL | DM1011 | {Cip(1011)} | SURV"));
        await Demats("une ligne LRAR_DEMAT par statut integre ; statut posterieur et « ignorer » vrai : aucune ; sans type de date : la ligne seule", ["c", "d", "e", "17", "12"],
            (G1, 1001, "PCHCFM,LIVCFM"), (G1, 1004, "LIVCFM,RENATT"), (G2, 2005, "RENATT"), (G1, 1006, "LIVCFM,PODDSP,AMISUI_DEPOT,LIVREO,PCHCFM,livreo,AARCFM"),
            (G1, 1025, "PCHCFM,CFM"), (G1, 1012, RetoursLrar.StatutRemboursement));
        await Demats("doublon (meme code, meme date de depot -- l'heure du depot est oubliee --, meme numero) : aucune ligne de plus ; jumeau, une autre date de depot en ajoute une",
            ["f", "19"], (G1, 1008, "POCDSP,POCDSP,POCDSP"));
        var depots1008 = await Lignes(v3G1.Connexion, "SELECT LRDMT_DATE_DEPOT FROM jeu.StatutRecommandeV2 WHERE LRDMT_NUM_LRAR = @n ORDER BY LRDMT_ID_LRDMT;", ("@n", Num(1008)));
        Exiger(depots1008.Count == 3 && depots1008[2] == jourD.AddDays(-1).ToString("yyyy-MM-dd HH:mm:ss.fff", CultureInfo.InvariantCulture),
            $"la ligne ajoutee porte la date de depot du statut, sans heure ({string.Join(", ", depots1008)})", "f");
        var ref1014 = $"E0000001014 D1014 {Cip(1014)}";
        var erreursAttendues = new (int RigId, string Erreur, string Cas)[]
        {
            (309, RetoursLrar.MessageReferenceNulle, "5"),
            (310, $"Enveloppe introuvable : 310 - {ref1014} {await IdFlux(310)} {G1}", "6"),
            (311, $"Greffe inconnu dans l'enveloppe 1015 Enveloppe introuvable : 311 - E0000001015 D1015 {Cip(1015)} {await IdFlux(311)} {G1}", "6"),
            (312, $"Enveloppe d'un autre greffe : {G2} <> {G1}", "6"),
            (313, $"Pas de numéro de recommandé dans ce cas : 313 - E0000001017 D1017 {Cip(1017)} {await IdFlux(313)} {G1}", "7"),
        };
        foreach (var (rig, erreur, c) in erreursAttendues)
            Exiger(await EtatFlux(rig) == "7 " + erreur, $"erreur du flux du statut {rig} : « {erreur} » (lu : « {await EtatFlux(rig)} »)", "j", c);
        var touteErreur = string.Join(" ", await Lignes(v3Commune.Connexion, "SELECT ISNULL(Erreur, '') FROM edi.FluxEntrant;"));
        Exiger(!touteErreur.Contains("Lrar info nul", StringComparison.Ordinal), "« Lrar info nul » n'est jamais produit (GetLrarInfoByIdEnveloppe ne rend jamais null)", "7");
        async Task<List<string>> RemboursementsV2() => await Lignes(v2Commun.Connexion, $"""
            SELECT r.RMB_CODEGREFFE,r.RMB_ID_IMP_ENVELOPPE,i.LRARI_NUM_LRAR,r.RMB_DATE_REMBOURSEMENT_LA_POSTE
            FROM dbo.REMBOURSEMENT_ENVELOPPE r JOIN [{v2G1.Nom}].dbo.LRAR_INFOS i ON i.LRARI_ID_ENVELOPPE=r.RMB_ID_IMP_ENVELOPPE
            ORDER BY r.RMB_ID_IMP_ENVELOPPE
            """);
        Task<List<string>> RemboursementsV3() => Lignes(mv3.BaseG1, """
            SELECT CodeGreffe,IdEnveloppe,Numero,DateStatut FROM edi.DemandeLrar
            WHERE Nature='Remboursement' ORDER BY IdEnveloppe
            """);
        var remboursementsV2 = await RemboursementsV2();
        var remboursementsV3 = Convert.ToInt32(await Scalaire(v3Plieuse.Connexion, "SELECT COUNT(*) FROM dbo.REMBOURSEMENT_ENVELOPPE;"), CultureInfo.InvariantCulture);
        Exiger(remboursementsV2.SequenceEqual([$"{G1} | 1012 | {Num(1012)} | {D(72)}"])
            && (await RemboursementsV3()).SequenceEqual(remboursementsV2) && remboursementsV3 == 0 && dernierBilan.Remboursements == 1,
            "remboursement 1012 : greffe, enveloppe, numéro et date du statut V2 dans une seule demande locale, centre intact", "k");
        Exiger(dernierBilan.PlisPerdus.Count == 0 &&
               (int)(await Scalaire(mv3.BaseG1, "SELECT COUNT(*) FROM edi.DemandeLrar WHERE Nature='Renvoi'"))! == 0,
            "pli de surveillance 1009 perdu : sans autorisation, aucune demande de renvoi", "i");
        Exiger(await Scalaire(mv2.BaseG1, "SELECT COUNT(*) FROM dbo.LRAR_INFOS WHERE LRARI_ID_ENVELOPPE=1009 AND LRARI_TYPE_DATE='PLI_PERDU' AND LRARI_NUM_LRAR_RENVOYE IS NULL") is 1,
            "le témoin V2 refuse aussi le renvoi 1009 sans autorisation");
        Exiger(await LettreTexte(mv3, G1, 1024) == lettresInitiales[1024] && string.Join(" ; ", await DematTexte(mv3, G1, 1024)) == lettresInitiales[-1024]
               && await EtatFlux(320) == "2 " && await EtatFlux(321) == "2 ",
            "bascule : des statuts deja integres par la V2 sont relus par la V3, integres, et la lettre comme ses lignes LRAR_DEMAT restent telles quelles", "20");

        // --- 6.5 Les parametres, un passage chacun (le temoin garde le delai le temps de son processus, Entrant :17-27).
        async Task PassageParametres(string nom, string[] couverts, Parametre[] parametres, Func<Task> donnees, Func<Task<string?>> verifier)
        {
            await Parametres(parametres);
            await donnees();
            var (_, b, e, tem) = await Passage(nom);
            var faux = await verifier();
            Exiger(e.Count == 0 && faux is null && tem.StartsWith("integres=", StringComparison.Ordinal),
                $"parametres {nom} : V3 = V2 ({b.Count} lignes, {e.Count} ecart) et {faux ?? "les valeurs attendues"}{Liste(e)}", couverts);
        }
        async Task Cas(int env, string greffe, params (int Id, string Code, double Heures)[] statuts)
        {
            await Enveloppe(env, greffe);
            foreach (var (id, code, h) in statuts) { await Statut(id, env, code, h); await InjecterFlux(id, greffe, env); }
        }
        async Task<string?> Attendu(params (bool Ok, string Quoi)[] controles) { await Task.CompletedTask; return controles.FirstOrDefault(c => !c.Ok).Quoi; }

        await PassageParametres("delai 0 (3801) et -5 (6901)", ["13", "14"],
            [new(Delai, G1, 0, null, null), new(Delai, G2, -5, null, null), new(Ignorer, G1, null, false, null), new(Ignorer, G2, null, true, null)],
            async () => { await Lettre(G1, 1101); await Cas(1101, G1, (401, "LIVCFM", 1)); await Lettre(G2, 2101); await Cas(2101, G2, (402, "PCHCFM", 72));
                          await Lettre(G2, 2102, Il(100), "RECEPTION", "DM2102", Cip(2102), "INDEFINI"); await Cas(2102, G2, (403, "PCHCFM", 72)); },
            async () => await Attendu(
                ((await LettreTexte(mv3, G1, 1101)).StartsWith(D(1), StringComparison.Ordinal), "delai 0 : un statut d'il y a 1 h est valide"),
                (await EtatFlux(402) == "7 Le délai de validation du lrar premium est incorrecte : " + G2, "delai negatif : le flux est en erreur, meme sans type de date"),
                (await EtatFlux(403) == "2 ", "jumeau : une lettre deja datee ne lit pas le delai"),
                ((await LettreTexte(mv3, G1, 1002)).StartsWith(D(47.5), StringComparison.Ordinal), "le statut en attente (103) passe avec un delai de 0")));
        await PassageParametres("delai nul (3801) et enorme (6901)", ["14", "15"],
            [new(Delai, G1, null, null, null), new(Delai, G2, int.MaxValue, null, null), new(Ignorer, G1, null, false, null), new(Ignorer, G2, null, true, null)],
            async () => { await Lettre(G1, 1201); await Cas(1201, G1, (501, "PCHCFM", 72)); await Lettre(G2, 2201); await Cas(2201, G2, (502, "LIVCFM", 72)); },
            async () => await Attendu(
                (await EtatFlux(501) == "7 Le délai de validation du lrar premium est incorrecte : " + G1, "delai de valeur nulle (lue -1) : erreur"),
                (await EtatFlux(502) == "1 " && await LettreTexte(mv3, G2, 2201) == "NULL | NULL | NULL | NULL | NULL", "delai enorme : jamais passe, le flux reste a traiter, sans erreur")));
        await PassageParametres("delai absent (3801), « ignorer » absent (6901)", ["8"],
            [new(Delai, G2, 48, null, null), new(Ignorer, G1, null, false, null)],
            async () => { await Lettre(G1, 1301); await Cas(1301, G1, (601, "LIVCFM", 72));
                          await Lettre(G1, 1302, Il(100), "RECEPTION", "DM1302", Cip(1302), "INDEFINI"); await Cas(1302, G1, (602, "PCHCFM", 72));
                          await Lettre(G2, 2301); await Cas(2301, G2, (603, "LIVCFM", 72), (604, "RENATT", 49)); },
            async () => await Attendu(
                (await EtatFlux(601) == $"7 Le parametre ({Delai}) n'existe pas", "delai absent : « Le parametre (…) n'existe pas »"),
                (await EtatFlux(602) == "2 ", "jumeau : lettre deja datee, le delai n'est pas lu"),
                (await EtatFlux(603) == $"7 Le parametre ({Ignorer}) n'existe pas", "« ignorer » absent : erreur sur le statut qui a un posterieur"),
                (await EtatFlux(604) == "2 " && (await LettreTexte(mv3, G2, 2301)).StartsWith(D(49), StringComparison.Ordinal), "jumeau : sans posterieur, « ignorer » n'est pas lu")));
        await PassageParametres("« ignorer » de valeur nulle (3801)", ["11"],
            [new(Delai, null, 48, null, null), new(Ignorer, G1, null, null, null), new(Ignorer, G2, null, true, null)],
            async () => { await Lettre(G1, 1401); await Cas(1401, G1, (701, "LIVCFM", 72), (702, "RENATT", 49)); },
            async () => await Attendu(
                (string.Join(",", await DematTexte(mv3, G1, 1401)) == "LIVCFM,RENATT", "« ignorer » nul = faux : la ligne du statut ignore est ecrite")));

        // --- 6.6 La tache planifiee : reglages, second passage, coupure, centre d'impression injoignable.
        var serveurBancs = BaseJetable.ServeurDesBancs();
        var instance = new SqlConnectionStringBuilder(serveurBancs).DataSource;
        var authentification = new SqlConnectionStringBuilder(serveurBancs);
        authentification.Remove("Data Source");
        foreach (var (code, nomBase) in new[] { (G1, v3G1.Nom), (G2, v3G2.Nom), (Autre, BaseJetable.Prefixe + "inexistante") })
            await Sql(v3Commune.Connexion, """
                INSERT INTO soc.Greffe (CodeGreffe, Nom, Serveur, BaseV2, BaseV3, BaseV3CreeeLe, EstBeta, EstOutreMer, Fuseau, ModifiePar, ModifieLe)
                VALUES (@c, @n, @s, @v2, @v3, SYSDATETIME(), 0, 0, 'Romance Standard Time', 'banc', SYSDATETIME());
                """, ("@c", code), ("@n", "Greffe " + code + " du banc"), ("@s", instance), ("@v2", "RIG_BANC_" + code), ("@v3", nomBase));
        await Sql(v3Commune.Connexion, """
            INSERT INTO soc.Greffe (CodeGreffe, Nom, Serveur, BaseV2, BaseV3, BaseV3CreeeLe, EstBeta, EstOutreMer, Fuseau, ModifiePar, ModifieLe)
            VALUES (@c, 'Greffe du banc sans base V3', @s, 'RIG_BANC_7502', @v3, NULL, 0, 0, 'Romance Standard Time', 'banc', SYSDATETIME());
            """, ("@c", PasCree), ("@s", instance), ("@v3", BaseJetable.Prefixe + "pas_creee"));
        IConfiguration Config(params (string Cle, string? Valeur)[] cles)
        {
            var valeurs = new Dictionary<string, string?> { [CatalogueGreffes.CleAuthentification] = authentification.ConnectionString };
            foreach (var (cle, valeur) in cles) valeurs[cle] = valeur;
            return new ConfigurationBuilder().AddInMemoryCollection(valeurs).Build();
        }
        var baseCommune = new BaseRig(v3Commune.Connexion);
        var journal = new JournalErreurs(baseCommune, NullLogger<JournalErreurs>.Instance);
        RetoursLrarLaPoste Tache(IConfiguration c) => new(new CatalogueGreffes(baseCommune, c), baseCommune, journal, new ReglagesSupervision(), c, NullLogger<RetoursLrarLaPoste>.Instance);
        var jour = depuis.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        var tache = Tache(Config((RetoursLrarLaPoste.CleGreffes, $" {G1} , ,{G2}"), (RetoursLrarLaPoste.CleBasePlieuse, v3Plieuse.Connexion), (RetoursLrarLaPoste.CleDepuis, jour)));
        var fiches = (await new CatalogueGreffes(baseCommune, Config()).ListerAsync()).ToDictionary(f => f.Code);
        async Task<string> Dues(RetoursLrarLaPoste x, string code) => string.Join(",", await x.ChargesDuesAsync(fiches[code], DateTime.UtcNow, ct));
        var element = 0L;
        Task Traiter(RetoursLrarLaPoste x, string greffe) => SansEcrireLeCentre("tache " + greffe, async () =>
        {
            await x.TraiterAsync(new ElementFile(++element, RetoursLrarLaPoste.NomTraitement, greffe, RetoursLrarLaPoste.ChargeRetours, 0), ct);
            return 0;
        });
        async Task<int> Journal() => Convert.ToInt32(await Scalaire(v3Commune.Connexion, "SELECT COUNT(*) FROM soc.ErreurTechnique WHERE Programme = @p;",
            ("@p", "traitement " + RetoursLrarLaPoste.NomTraitement)), CultureInfo.InvariantCulture);
        Exiger(tache.EstActif(G1) && tache.EstActif(G2) && !tache.EstActif(Autre) && await Dues(tache, G1) == RetoursLrarLaPoste.ChargeRetours && await Dues(tache, Autre) == "",
            $"reglages : « {G1} , ,{G2} » active {G1} et {G2} (espaces et vides ignores) ; {Autre} n'a rien de du ; « retours » est du pour un greffe actif", "3");

        // Second passage : la V2 relit sa base EDI, la V3 passe par sa tache (tri + integration) : rien ne change.
        var (codeBis, sortieBis) = await Lancer(exeTemoin, ArgumentsTemoin());
        var avantV3 = await Photo(mv3);
        var journalAvant = await Journal();
        await Traiter(tache, G1);
        await Traiter(tache, G2);
        var (apresV2, apresV3) = (await Photo(mv2), await Photo(mv3));
        Exiger(codeBis == 0 && Ecarts(apresV2, apresV3).Count == 0 && apresV3.SequenceEqual(avantV3) && await Journal() == journalAvant,
            $"second passage (la V3 par sa tache planifiee) : rien a refaire, les deux mondes restent egaux, rien au journal{Liste(Ecarts(apresV2, apresV3))}", "19", "4");

        // Coupure : le flux du statut 102 a ete integre mais pas note (arret entre la base du greffe et la base commune).
        async Task ReprendreStatut(int rigId)
        {
            await Sql(mv3.Edi, "UPDATE edi.FluxEntrant SET Etat=1, IntegreLe=NULL WHERE CodeEdi='POSTE_STATUTS' AND RigId=@id", ("@id", rigId));
            await Sql(mv2.Edi, "UPDATE dbo.FLUX_ENTRANT SET FLUENT_ETAT=1, FLUENT_DATE_RIG=NULL WHERE FLUENT_CODE_EDI='POSTE_STATUTS' AND FLUENT_RIG_ID=@id", ("@id", rigId));
        }
        await ReprendreStatut(102);
        await Lancer(exeTemoin, ArgumentsTemoin());
        await Traiter(tache, G1);
        var (coupeV2, coupeV3) = (await Photo(mv2), await Photo(mv3));
        Exiger(Ecarts(coupeV2, coupeV3).Count == 0 && coupeV3.SequenceEqual(avantV3),
            "coupure en plein passage : le flux repris est integre une seconde fois sans rien doubler (ni ligne LRAR_DEMAT ni date), comme la V2", "18");

        // Le centre d'impression ne repond pas : erreur au journal, rien n'est note traite ; jumeau : il repond, le passage se fait.
        var injoignable = new SqlConnectionStringBuilder(v3Plieuse.Connexion) { InitialCatalog = BaseJetable.Prefixe + "inexistante", ConnectTimeout = 5 }.ConnectionString;
        await Lettre(G1, 1501);
        await Enveloppe(1501, G1);
        await Statut(801, 1501, "PCHCFM", 72);
        var journalCoupure = await Journal();
        await Traiter(Tache(Config((RetoursLrarLaPoste.CleGreffes, G1), (RetoursLrarLaPoste.CleBasePlieuse, injoignable), (RetoursLrarLaPoste.CleDepuis, jour))), G1);
        var fluxSans = await EtatFlux(801);
        var journalApres = await Journal();
        await Traiter(tache, G1);
        Exiger(journalApres == journalCoupure + 1 && fluxSans == "" && await EtatFlux(801) == "2 ",
            $"centre d'impression injoignable : une erreur au journal ({journalApres - journalCoupure}), aucun flux ; jumeau : joignable, le statut 801 est integre ({await EtatFlux(801)})", "4");

        // Les reglages : vides, rien ; un greffe sans centre d'impression ou sans jour de reprise arrete le serveur au demarrage.
        var parDefaut = Tache(Config());
        var fluxAvant = Convert.ToInt32(await Scalaire(v3Commune.Connexion, "SELECT COUNT(*) FROM edi.FluxEntrant;"), CultureInfo.InvariantCulture);
        await Traiter(parDefaut, G1);
        var sansCentre = Essayer(() => Tache(Config((RetoursLrarLaPoste.CleGreffes, G1), (RetoursLrarLaPoste.CleDepuis, jour))));
        var sansJour = Essayer(() => Tache(Config((RetoursLrarLaPoste.CleGreffes, G1), (RetoursLrarLaPoste.CleBasePlieuse, v3Plieuse.Connexion))));
        var tous = Tache(Config((RetoursLrarLaPoste.CleGreffes, "*"), (RetoursLrarLaPoste.CleBasePlieuse, v3Plieuse.Connexion), (RetoursLrarLaPoste.CleDepuis, jour)));
        Exiger(!parDefaut.EstActif(G1) && await Dues(parDefaut, G1) == "" && Convert.ToInt32(await Scalaire(v3Commune.Connexion, "SELECT COUNT(*) FROM edi.FluxEntrant;"), CultureInfo.InvariantCulture) == fluxAvant,
            "reglages vides (defaut) : aucun greffe actif, rien de du, une charge deposee quand meme ne lit ni n'ecrit rien", "1");
        Exiger(sansCentre is InvalidOperationException e1 && e1.Message.Contains(RetoursLrarLaPoste.CleBasePlieuse, StringComparison.Ordinal)
               && e1.Message.Contains(RetoursLrarLaPoste.CleGreffes, StringComparison.Ordinal)
               && sansJour is InvalidOperationException e2 && e2.Message.Contains(RetoursLrarLaPoste.CleDepuis, StringComparison.Ordinal) && tous.EstActif(Autre),
            "reglages : un greffe actif sans centre d'impression, ou sans jour de reprise, refuse au demarrage en nommant la cle ; jumeau : tout donne (« * »), il demarre et active tout", "2", "3");

        // Cas limite 3 : un greffe NOMME dans Echanges:Lrar:Greffes mais sans base est saute, avec une ligne au journal. Base injoignable
        // (7501) : sa charge echoue au journal, rien n'est ecrit. Base V3 pas creee (7502) : la tache le refuse au planificateur, qui
        // l'ecrit au journal une fois par pause (PlanificateurNocturne.cs:94-101). Jumeaux : par « * », un greffe dont la base n'est pas
        // encore creee est saute sans bruit ; un greffe nomme qui a sa base reste du.
        var nommes = Tache(Config((RetoursLrarLaPoste.CleGreffes, $"{G1},{Autre},{PasCree}"), (RetoursLrarLaPoste.CleBasePlieuse, v3Plieuse.Connexion),
                                  (RetoursLrarLaPoste.CleDepuis, jour)));
        var journalNommes = await Journal();
        await Traiter(nommes, Autre);
        var journalInjoignable = await Journal() - journalNommes;
        var fluxAutre = Convert.ToInt32(await Scalaire(v3Commune.Connexion, "SELECT COUNT(*) FROM edi.FluxEntrant WHERE CodeGreffe = @g;", ("@g", Autre)), CultureInfo.InvariantCulture);
        var pasCreee = await EssayerAsync(() => nommes.ChargesDuesAsync(fiches[PasCree], DateTime.UtcNow, ct));
        Exiger(journalInjoignable == 1 && fluxAutre == 0 && pasCreee is InvalidOperationException e3 && e3.Message.Contains(PasCree, StringComparison.Ordinal)
               && e3.Message.Contains(RetoursLrarLaPoste.CleGreffes, StringComparison.Ordinal) && await Dues(tous, PasCree) == ""
               && await Dues(nommes, G1) == RetoursLrarLaPoste.ChargeRetours,
            $"reglages : un greffe nomme sans base est saute avec une ligne au journal -- base injoignable ({Autre}) : {journalInjoignable} erreur, aucun flux ; "
            + $"base pas creee ({PasCree}) : refus au planificateur (« {pasCreee?.Message} ») ; jumeaux : par « * » il est saute sans bruit, {G1} reste du", "3");

        await Parametres(parametresNominaux);
        await PreuvesAsync(mv2, mv3, t, exeTemoin, ArgumentsTemoin(), CopierFlux, Somme, exiger);

        // LrarInfo.RenvoyerPliPerdu:274-323 : la V2 numérote déjà le clone. Le greffe V3
        // garde son projet local, sans produire de numéro postal ni d'envoi.
        await Lettre(G1, 1601);
        await Cas(1601, G1, (880, "AMIREC_LR_PLI_PERDU", 72));
        await Lettre(G1, 1602);
        await Cas(1602, G1, (881, "AMIREC_LR_PLI_PERDU", 72)); // hors surveillance
        await Lettre(G1, 1603);
        await Cas(1603, G1, (882, RetoursLrar.StatutRemboursement, 72));
        await Lettre(G1, 1604);
        await Cas(1604, G1, (883, "LIVCFM", 72)); // surveillance, sans perte
        // V2 ae2c2f5fe : 1605 est deja le troisieme renvoi (1606 -> 1607 -> 1608 -> 1605) : plus de renvoi, le greffe est prevenu une fois.
        await Lettre(G1, 1605);
        await Cas(1605, G1, (884, "AMIREC_LR_PLI_PERDU", 72));
        foreach (var e in new[] { 1606, 1607, 1608 }) await Lettre(G1, e, Il(400), "PLI_PERDU", "DM" + e, Cip(e), "SURV");
        foreach (var m in mondes)
            await Sql(m.BaseG1, $"""
                UPDATE {m.Lettres} SET LRARI_NUM_LRAR_RENVOYE=CASE LRARI_ID_ENVELOPPE WHEN 1606 THEN @b WHEN 1607 THEN @c ELSE @fin END WHERE LRARI_ID_ENVELOPPE IN (1606,1607,1608);
                INSERT INTO {LiensDuJeu.CibleDe(m.Schema + ".DEMANDE_EDITION")} (DMNED_ID_DMNED,DMNED_NUM_LRAR,DMNED_VALEUR_ID_SOURCE,DMNED_CODE_ENTITE_SOURCE,DMNED_LOT,DMNED_NUM_GROUPE,DMNED_MODE_ENVOI,DMNED_ID_DSRCS)
                VALUES (8,@fin,900,'EVT_PROC','AMIJUD','G1',64,{(m.EstV2 ? "400" : "NULL")});
                """, ("@b", Num(1607)), ("@c", Num(1608)), ("@fin", Num(1605)));
        foreach (var m in mondes)
            await Sql(m.Commun, """
                INSERT dbo.REMBOURSEMENT_ENVELOPPE (RMB_CODEGREFFE,RMB_ID_IMP_ENVELOPPE,RMB_DATE_REMBOURSEMENT_LA_POSTE)
                VALUES (@g,1603,@date)
                """, ("@g", G1), ("@date", Il(96)));
        // Même événement du centre, même flux après perte de la réponse.
        await ReprendreStatut(308);
        await Sql(mv2.BaseG1, """
            CREATE TABLE dbo.CloneEdition (Id int IDENTITY(2000,1) PRIMARY KEY, SourceId int, Numero varchar(13),
                ModeEnvoi int, Groupe varchar(40), Dossier int, Phase char(1));
            """);
        foreach (var m in mondes)
            await Sql(m.BaseG1, $"""
                {(m.EstV2
                    ? "INSERT INTO dbo.NATURE_DILIGENCE_PARAM (NADIP_NATURE_DILIGENCE,NADIP_CODE_PARAM,NADIP_TYPE_PARAM,NADIP_VALEUR_PARAM) VALUES ('SDCA','RenvoiPliPerduAutomatique','Maquette','1');"
                    : "INSERT INTO rcs.ReglageDiligence (Niveau, NatureDiligence, Nom, TypeParametre, Valeur) VALUES ('Nature', 'SDCA', 'RenvoiPliPerduAutomatique', 'Maquette', '1');")}
                INSERT INTO {LiensDuJeu.CibleDe(m.Schema + ".DEMANDE_EDITION")} (DMNED_ID_DMNED,DMNED_NUM_LRAR,DMNED_VALEUR_ID_SOURCE,DMNED_CODE_ENTITE_SOURCE,DMNED_ID_DMND,
                    DMNED_LOT,DMNED_NUM_GROUPE,DMNED_MODE_ENVOI,DMNED_ID_DSRCS) VALUES (5,@n,900,'EVT_PROC',NULL,'AMIJUD','G1',64,{(m.EstV2 ? "400" : "NULL")}),
                    (6,@n,900,'EVT_PROC',NULL,'AMIJUD','G1',65,{(m.EstV2 ? "401" : "NULL")}), (7,@autre,900,'EVT_PROC',NULL,'AMIJUD','G1',64,{(m.EstV2 ? "400" : "NULL")});
                INSERT INTO {LiensDuJeu.CibleDe(m.Schema + ".GROUPE_IMPRESSION")} (GPIMP_NUM_GROUPE, GPIMP_NOM_LOT, GPIMP_PHASE_TRAITEMENT, GPIMP_DATE_DEBUT, GPIMP_DATE_FIN) VALUES ('G2','AMIJUD','I',GETDATE(),NULL);
                """, ("@n", Num(1601)), ("@autre", Num(1604)));
        var (codeRenvoi, sortieRenvoi) = await Lancer(exeTemoin, ArgumentsTemoin());
        var renvoi = await IntegrerV3(G1);
        var clones = await Lignes(mv2.BaseG1, """
            SELECT c.SourceId,c.ModeEnvoi,c.Groupe,c.Dossier,c.Phase FROM dbo.CloneEdition c
            JOIN dbo.LRAR_INFOS i ON i.LRARI_NUM_LRAR_RENVOYE=c.Numero WHERE i.LRARI_NUM_LRAR=@n ORDER BY c.SourceId
            """, ("@n", Num(1601)));
        var projets = await Lignes(mv3.BaseG1, """
            SELECT e.SourceId,e.ModeEnvoi,e.Groupe,e.Dossier,e.Phase FROM edi.DemandeLrar r
            JOIN jeu.LettreSuivieV2 i ON i.LRARI_NUM_LRAR=r.Numero
            CROSS APPLY OPENJSON(r.Editions) WITH (SourceId int,ModeEnvoi int,Groupe varchar(40),Dossier int,Phase char(1)) e
            WHERE r.Nature='Renvoi' AND r.IdEnveloppe=1601 AND r.Numero=@n AND i.LRARI_NUM_LRAR_RENVOYE IS NULL
              AND r.CodeGreffe=@g AND r.IdDiligence=70 AND r.DateStatut=@date ORDER BY e.SourceId
            """, ("@n", Num(1601)), ("@g", G1), ("@date", Il(72)));
        var statutV2 = await Lignes(mv2.Edi, "SELECT FLUENT_ETAT,FLUENT_ERREUR FROM dbo.FLUX_ENTRANT WHERE FLUENT_RIG_ID IN (308,880,881,882,883) AND FLUENT_CODE_EDI='POSTE_STATUTS'");
        Exiger(codeRenvoi == 0 && statutV2.Count == 5 && statutV2.All(s => s == "2 | NULL")
            && await Scalaire(mv3.Edi, "SELECT COUNT(*) FROM edi.FluxEntrant WHERE RigId IN (308,880,881,882,883) AND CodeEdi='POSTE_STATUTS' AND Etat=2 AND Erreur IS NULL") is 5,
            "les cinq flux de décision sont intégrés dans les deux mondes, aucun refus déduit d'un échec du témoin");
        Exiger((await RemboursementsV2()).SequenceEqual([.. remboursementsV2, $"{G1} | 1603 | {Num(1603)} | {D(96)}"])
            && (await RemboursementsV3()).SequenceEqual(remboursementsV2) && renvoi.RemboursementsNonRepris == 0,
            "remboursement rejoué (1012) ou déjà pris par le centre (1603) : ni doublon ni remplacement de la date initiale");
        Exiger(await Scalaire(mv2.BaseG1, "SELECT COUNT(*) FROM dbo.LRAR_INFOS WHERE LRARI_ID_ENVELOPPE IN (1602,1604) AND LRARI_NUM_LRAR_RENVOYE IS NULL") is 2
            && await Scalaire(mv2.BaseG1, "SELECT COUNT(*) FROM dbo.CloneEdition") is 2
            && await Scalaire(mv3.BaseG1, "SELECT COUNT(*) FROM edi.DemandeLrar WHERE IdEnveloppe IN (1602,1604)") is 0,
            "hors surveillance ou sans perte : aucun renvoi dans les deux mondes");
        // DMNED_ID_DSRCS : le code V2 joué la lit sans accepter de vide ; elle est vide dans toutes les demandes de RIG v2, la V3 ne la reprend pas.
        // La V2 numérote le clone. En V3 seul le projet existe, même si le flux est réintégré après la transaction du greffe.
        await Sql(mv3.Edi, "UPDATE edi.FluxEntrant SET Etat=1, IntegreLe=NULL WHERE CodeEdi='POSTE_STATUTS' AND RigId=880");
        var relanceRenvoi = await IntegrerV3(G1);
        Exiger(codeRenvoi == 0 && renvoi.PlisPerdus.SequenceEqual([Num(1601)]) && clones.SequenceEqual(["5 | 64 | G2 | 400 | P", "6 | 65 | G2 | 401 | P"])
               && projets.SequenceEqual(["5 | 64 | G2 | NULL | P", "6 | 65 | G2 | NULL | P"]) && relanceRenvoi.PlisPerdus.Count == 0 && await EtatFlux(880) == "2 "
               && await Scalaire(mv3.BaseG1, "SELECT COUNT(*) FROM edi.DemandeLrar") is 2
               && await Scalaire(mv3.BaseG1, "SELECT COUNT(*) FROM jeu.DemandeEditionV2") is 8
               && await Scalaire(mv3.BaseG2, "SELECT COUNT(*) FROM edi.DemandeLrar") is 0,
            $"pli perdu 1601 autorisé : projet unique conforme au clone V2, sans émission. Statut V2 [{string.Join(", ", statutV2)}], " +
            $"clones [{string.Join(", ", clones)}], projets [{string.Join(", ", projets)}], renvois {renvoi.PlisPerdus.Count} puis {relanceRenvoi.PlisPerdus.Count}. " +
            $"{string.Join(", ", renvoi.Erreurs)}{(codeRenvoi == 0 ? "" : Dernieres(sortieRenvoi))}", "i");

        var alerteV2 = sortieRenvoi.Split('\n').Select(l => l.Trim()).Where(l => l.StartsWith("ALERTE", StringComparison.Ordinal)).ToList();
        var alertesV3 = renvoi.Erreurs.Concat(relanceRenvoi.Erreurs).Where(e => e.Contains("Pli perdu non renvoyé", StringComparison.Ordinal)).ToList();
        Exiger(alerteV2.SequenceEqual([$"ALERTE Pli perdu non renvoyé (3 renvois déjà effectués) - LRAR {Num(1605)}"]) && alertesV3.Count == 1
               && alertesV3[0].Contains(Num(1605), StringComparison.Ordinal) && alertesV3[0].Contains("3 fois", StringComparison.Ordinal)
               && await LettreTexte(mv2, G1, 1605) == await LettreTexte(mv3, G1, 1605) && await Scalaire(mv3.BaseG1, "SELECT COUNT(*) FROM edi.DemandeLrar WHERE IdEnveloppe=1605") is 0,
            $"pli perdu 1605 déjà renvoyé trois fois : ni renvoi ni doublon, une seule alerte dans chaque monde (V2 [{string.Join(", ", alerteV2)}] ; V3 [{string.Join(", ", alertesV3)}])", "i");

        // --- 6.7 Ce qui vaut pour tout le passage.
        Exiger(ecrituresCentre.Count == 0, $"la base du centre d'impression de la V3 n'a jamais change (somme de controle avant et apres chaque appel) ; connexion en lecture seule{Liste(ecrituresCentre)}");
        var reseau = new Regex(@"\b(HttpClient|WebRequest|WebClient|SmtpClient|TcpClient|Socket|FtpWebRequest|Process\.Start)\b");
        var fautifs = new[] { Path.Combine(racine, "Serveur", "Socle", "Echanges", "LrarRetours.cs"), Path.Combine(dossierTemoin, "SocleLrar.cs"),
                              Path.Combine(racine, "Serveur", "Socle", "Echanges", "LrarPreuves.cs"), Path.Combine(sortieTemoin, "ReceptionV2.g.cs"),
                              Path.Combine(dossierTemoin, "ProgrammeLrar.cs"), sourceEntrant }
            .Where(f => reseau.IsMatch(File.ReadAllText(f))).Select(Path.GetFileName).ToList();
        Exiger(fautifs.Count == 0, $"aucun appel reseau dans les retours V3, le temoin ni le code V2 joue ({string.Join(", ", fautifs)})");
        string[] attendus = ["a", "b", "c", "d", "e", "f", "g", "h", "i", "j", "k", "l", "1", "2", "3", "4", "5", "6", "7", "8", "9", "10", "11", "12", "13", "14", "15",
                             "16", "17", "18", "19", "20", "21", "vide"];
        var manquants = attendus.Where(c => !cas.Contains(c)).ToList();
        Exiger(manquants.Count == 0, $"chaque branche (a..l) et chaque cas limite (1..21) a au moins un cas vert ({cas.Count} couverts{(manquants.Count == 0 ? "" : " ; manquent : " + string.Join(", ", manquants))})");
    }

    private static (int Integres, int EnAttente, int EnErreur, int Remboursements, List<string> PlisPerdus) dernierBilan = (0, 0, 0, 0, []);

    // ------------------------------------------------------------------------------------------------------------------------
    private static async Task<string> LettreTexte(Monde m, string greffe, int env) => string.Join(" | ", await Lignes(m.Base(greffe), $"""
        SELECT ISNULL(CONVERT(varchar(23), LRARI_DATE_RECEPTION, 121), 'NULL') + ' | ' + ISNULL(LRARI_TYPE_DATE, 'NULL') + ' | ' + ISNULL(LRARI_SMARTDATA, 'NULL') + ' | '
             + ISNULL(RTRIM(LRARI_ID_PLI_CIP), 'NULL') + ' | ' + ISNULL(LRARI_MODE_TRAITEMENT, 'NULL')
        FROM {m.Lettres} WHERE LRARI_NUM_LRAR = @n;
        """, ("@n", "EDT" + env.ToString("D10", CultureInfo.InvariantCulture))));

    private static async Task<List<string>> DematTexte(Monde m, string greffe, int env) => await Lignes(m.Base(greffe),
        $"SELECT LRDMT_CODE_STATUT FROM {m.Statuts} WHERE LRDMT_NUM_LRAR = @n ORDER BY LRDMT_ID_LRDMT;", ("@n", "EDT" + env.ToString("D10", CultureInfo.InvariantCulture)));

    private static string Liste(IEnumerable<string> ecarts)
    {
        var l = ecarts.ToList();
        return l.Count == 0 ? "" : " -- " + string.Join(" || ", l.Take(5)) + (l.Count > 5 ? $" (+{l.Count - 5})" : "");
    }

    // Les retours que l'integration date (PARAM_LRAR_INFOS de RIG v2) : une lettre ne porte qu'un type de la liste.
    private const string TypesDeRetour = "INSERT INTO edi.TypeRetourRecommande (Code, Libelle) SELECT c, c FROM (VALUES (N'RECEPTION'), (N'NON_RECLAME'), (N'PLI_PERDU'), (N'NPAI'), (N'REFUSE')) AS v (c) WHERE OBJECT_ID(N'edi.TypeRetourRecommande') IS NOT NULL;";

    private static Task Sql(string connexion, string sql, params (string Nom, object? Valeur)[] p) => LiensDuJeu.PoserAsync(connexion, sql, () => Jouer(connexion, sql, p));
    private static async Task Jouer(string connexion, string sql, params (string Nom, object? Valeur)[] p)
    {
        await using var cn = new SqlConnection(connexion);
        await cn.OpenAsync();
        await using var cmd = new SqlCommand(sql, cn);
        foreach (var (n, v) in p) cmd.Parameters.AddWithValue(n, v ?? DBNull.Value);
        await cmd.ExecuteNonQueryAsync();
    }

    private static async Task<object?> Scalaire(string connexion, string sql, params (string Nom, object? Valeur)[] p)
    {
        await using var cn = new SqlConnection(connexion);
        await cn.OpenAsync();
        await using var cmd = new SqlCommand(sql, cn);
        foreach (var (n, v) in p) cmd.Parameters.AddWithValue(n, v ?? DBNull.Value);
        var v2 = await cmd.ExecuteScalarAsync();
        return v2 is DBNull ? null : v2;
    }

    /// <summary>Les lignes d'une requete en texte : colonnes separees par « | », dates a la milliseconde, NULL ecrit tel.</summary>
    private static async Task<List<string>> Lignes(string connexion, string sql, params (string Nom, object? Valeur)[] p)
    {
        var lues = new List<string>();
        await using var cn = new SqlConnection(connexion);
        await cn.OpenAsync();
        await using var cmd = new SqlCommand(sql, cn);
        foreach (var (n, v) in p) cmd.Parameters.AddWithValue(n, v ?? DBNull.Value);
        await using var r = await cmd.ExecuteReaderAsync();
        while (await r.ReadAsync())
        {
            var cellules = new string[r.FieldCount];
            for (var i = 0; i < r.FieldCount; i++)
                cellules[i] = r.IsDBNull(i) ? "NULL" : r.GetValue(i) switch
                {
                    DateTime d => d.ToString("yyyy-MM-dd HH:mm:ss.fff", CultureInfo.InvariantCulture),
                    var v => Convert.ToString(v, CultureInfo.InvariantCulture) ?? "",
                };
            lues.Add(string.Join(" | ", cellules));
        }
        return lues;
    }

    private static List<string> Ecarts(List<string> v2, List<string> v3)
    {
        var ecarts = new List<string>();
        for (var i = 0; i < Math.Max(v2.Count, v3.Count); i++)
        {
            var a = i < v2.Count ? v2[i] : "(absente)";
            var b = i < v3.Count ? v3[i] : "(absente)";
            if (a != b) ecarts.Add($"ligne {i + 1} : V2 « {Court(a)} » / V3 « {Court(b)} »");
        }
        return ecarts;
        static string Court(string t) => t.Length > 200 ? t[..200] + "…" : t;
    }

    private static async Task<(int Code, string Sortie)> Lancer(string exe, IEnumerable<string> arguments)
    {
        var info = new ProcessStartInfo(exe) { RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false };
        foreach (var a in arguments) info.ArgumentList.Add(a);
        using var p = Process.Start(info)!;
        var sortie = p.StandardOutput.ReadToEndAsync();
        var erreur = p.StandardError.ReadToEndAsync();
        await p.WaitForExitAsync();
        return (p.ExitCode, await sortie + await erreur);
    }

    /// <summary>Le temoin tourne sur System.Data.SqlClient (.NET Framework) : une chaine de connexion a l'ancienne.</summary>
    private static string PourV2(string connexion)
    {
        var b = new SqlConnectionStringBuilder(connexion);
        return $"Data Source={b.DataSource};Initial Catalog={b.InitialCatalog};"
             + (b.IntegratedSecurity ? "Integrated Security=True;" : $"User ID={b.UserID};Password={b.Password};") + "Encrypt=True;TrustServerCertificate=True";
    }

    private static string Dernieres(string sortie)
        => string.Join(" / ", sortie.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).TakeLast(3));

    private static async Task<Exception?> EssayerAsync(Func<Task> action)
    {
        try { await action(); return null; }
        catch (InvalidOperationException e) { return e; }
    }

    private static Exception? Essayer(Action action)
    {
        try { action(); return null; }
        catch (InvalidOperationException e) { return e; }
    }
}
