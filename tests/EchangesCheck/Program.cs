using System.Diagnostics;
using RigV3.Bancs;
using System.Globalization;
using System.Text;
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

// Banc des ECHANGES de la V3 avec l'exterieur (lot 3 du plan-72560f4a, 19/12/2026) : les AVIS RCS POUR LA BANQUE DE FRANCE
// (EDI « BDF_RCS ») refaits par le serveur V3 (Serveur/Socle/Echanges), compares au code de RIG v2 joue sur les MEMES donnees.
//
//   1. le TEMOIN V2 (OracleV2/) est construit depuis les sources de RIG v2 : EdiBanqueFranceAvisRCSEdiSortant.cs et
//      EdiBanqueFrance.cs tels quels, sous .NET Framework 4.8 comme en production, sur un socle minimal qui ne remplace que la
//      plomberie (OracleV2/SocleV2.cs, voir son en-tete) ;
//   2. deux mondes de bases jetables, remplis des memes lignes : la V2 (base EDI + une base RIG par greffe, schema dbo, types
//      de RIG_DEV et de EDI_GREFFE_2025) et la V3 (base commune + une base V3 par greffe, migrations du depot) ;
//   3. le temoin V2 extrait et construit ; la V3 fait de meme PAR SON PLANIFICATEUR (charges dues a 20 h et 20 h 05, puis le
//      traitement de fond), comme le serveur la nuit ;
//   4. comparaison, 0 ecart attendu : le fichier (nom, octets, etat, partenaire), chaque flux (etat, greffe, ligne, reference,
//      octets, fichier, erreur), chaque avis des deux greffes (etat, numero et date de transmission) ; puis ce que le fichier
//      doit etre, sans la V2 (entetes de 350, Windows-1252, SIREN remplace) ; le fichier depose dans le dossier de sortie ;
//   5. un second passage des deux cotes ne refait rien ; la reprise de la numerotation, la fenetre horaire et l'activation par
//      greffe, chaque refus avec son jumeau accepte ; aucun appel reseau dans le code de l'echange.
// Il faut le SQL Server de developpement (docker compose up -d) et les sources de RIG v2 (tests/Communs/SourcesV2.cs,
// variable RIGV2_SOURCES) : sans elles, le banc est ROUGE (la comparaison est sa raison d'etre).

var racine = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "../../../../../"));
var migrations = Path.Combine(racine, "Base", "migrations");
var sourcesV2 = RigV3.Bancs.SourcesV2.Dossier;
Console.WriteLine(RigV3.Bancs.SourcesV2.DuDossier);
var echecs = new List<string>();
void Exiger(bool ok, string quoi)
{
    Console.WriteLine((ok ? "OK   " : "ECHEC") + " : " + quoi);
    if (!ok) echecs.Add(quoi);
}
int Fin()
{
    Console.WriteLine(echecs.Count == 0 ? "EchangesCheck : VERT" : $"EchangesCheck : ROUGE ({echecs.Count} echec(s))");
    return echecs.Count == 0 ? 0 : 1;
}
// tests.ps1 lance sans arguments. Sur un poste sans copie autorisée, limiter explicitement
// le passage aux sections entièrement synthétiques, sans changer les contrôles du banc complet.
var synthetique = args.Length == 0 && Environment.GetEnvironmentVariable("RIGV3_ECHANGES_SYNTHETIQUES") == "1";
// « --liasses [n] » : n liasses de l'INPI de chaque type, tirées au sort dans RIG_DEV (lot 15 du plan-9ec7f16d, InpiLiasses.cs).
if (args is ["--liasses", ..]) { await BancDemat.FormalitesAsync(racine, sourcesV2, Exiger, args.Length > 1 ? int.Parse(args[1]) : 20); return Fin(); }
// « --actes [n] » : les actes deposes a l'INPI, n tires au sort (lot 15, DematActes.cs).
if (args is ["--actes", ..]) { await BancDemat.FormalitesAsync(racine, sourcesV2, Exiger, actes: args.Length > 1 ? int.Parse(args[1]) : 20); return Fin(); }
// « --connecteur » : l'API de l'INPI contre une doublure locale (lot 15, InpiConnecteur.cs).
// « --reponses [n] » : validations, refus et réclamations à l'INPI, n vraies de chaque sorte (lot 15, InpiReponses.cs).
if (args is ["--reponses", ..]) { await BancDemat.ReponsesAsync(racine, Exiger, args.Length > 1 ? int.Parse(args[1]) : 20); return Fin(); }
// « --regent [n] » : la liasse REGENT émise, n vraies par évènement ; « --regent-refus » : toutes depuis le 01/07/2025 (lot 15, LiassesRegent.cs).
if (args is ["--regent", ..] or ["--regent-refus"]) { await BancDemat.RegentAsync(racine, Exiger, args.Length > 1 ? int.Parse(args[1]) : 20, args[0] == "--regent-refus"); return Fin(); }
// « --inscriptions [n] » : les inscriptions transmises à l'INPI avec le PDF de leur liasse, n vraies de chaque nature (lot 15, InpiInscriptions.cs).
if (args is ["--inscriptions", ..]) { await BancDemat.InscriptionsAsync(racine, Exiger, args.Length > 1 ? int.Parse(args[1]) : 20); return Fin(); }
// « --office » : les mentions, radiations et levées d'office envoyées à l'INPI ; toutes les vraies de 3801 avec RIGV3_FORMALITES_REFERENCE=RIG_DEV (lot 15, InpiOffice.cs).
if (args is ["--office"]) { await BancDemat.OfficeAsync(racine, Exiger); return Fin(); }
// Lot 6 du plan-30d57fd7 : inscriptions et surveillances reçues par fichier, dépôts rangés en GED, chiffres clés d'Infogreffe ; les vrais avec RIGV3_FORMALITES_REFERENCE=RIG_DEV.
// « --recus-fabriques » : les mêmes sur des fichiers fabriqués, toujours joués.
if (args is ["--recus-fabriques"]) { await BancDemat.RecusFabriquesAsync(racine, Exiger); return Fin(); }
if (args is ["--inscriptions-recues"]) { await BancDemat.InscriptionsRecuesAsync(racine, Exiger); return Fin(); }
if (args is ["--envoi-experian", ..]) { await BancDemat.EnvoiExperianAsync(racine, sourcesV2, Exiger, args.Length > 1 ? int.Parse(args[1]) : 240); return Fin(); }   // lot 28 du plan-30d57fd7 (EnvoiExperian.cs)
if (args is ["--reponse-surveillances", ..]) { await BancDemat.ReponseSurveillancesAsync(racine, sourcesV2, Exiger, args.Length > 1 ? int.Parse(args[1]) : 120); return Fin(); }   // lot 17 du plan-30d57fd7
// « --observatoire » : les chiffres mensuels du Conseil national des greffes contre RIG v2, six mois de 3801 et deux de Lyon et Saint-Étienne ; « --observatoire-temoin » : RIG v2 seul, base éteinte (lot 17, ObservatoireActivite.cs).
if (args is ["--observatoire" or "--observatoire-temoin"]) { await BancDemat.ObservatoireAsync(racine, sourcesV2, Exiger, args[0] == "--observatoire-temoin"); return Fin(); }
// « --renvoi » : chaque écriture du serveur sur ces tables est dans la liste, avec la règle de RIG v2 ; sans base (lot 29, RenvoiRegistre.cs).
if (args is ["--renvoi"]) { BancDemat.Renvoi(racine, Exiger); return Fin(); }
// « --interjct [extraction] [n] » : l'activité judiciaire envoyée à l'interconnexion des juridictions, n vrais cas de chaque extraction contre RIG v2 (lot 18, InterJuridictions.cs).
if (args is ["--interjct", ..]) { await BancDemat.InterJuridictionsAsync(racine, sourcesV2, Exiger, args.ElementAtOrDefault(1), int.Parse(args.ElementAtOrDefault(2) ?? "60")); return Fin(); }
// « --maritime » : les hypothèques maritimes au portail des sûretés mobilières, contre le code de RIG v2 et une doublure ; les envois gardés avec RIGV3_FORMALITES_REFERENCE=RIG_DEV (lot 19 du plan-30d57fd7, HypothequesMaritimes.cs).
if (args is ["--maritime"]) { await BancDemat.HypothequesMaritimesAsync(racine, sourcesV2, Exiger); return Fin(); }
if (args is ["--archivage-depots"]) { await BancDemat.ArchivageDepotsAsync(racine, Exiger); return Fin(); }
if (args is ["--chiffres-cles"]) { await BancDemat.ChiffresClesAsync(racine, Exiger); return Fin(); }
// « --portail » : le portail des divergences lu et répondu, contre une doublure ; toutes les vraies réponses de 3801 avec RIGV3_FORMALITES_REFERENCE=RIG_DEV (lot 15, DivergencesPortail.cs).
if (args is ["--portail"]) { await BancDemat.PortailAsync(racine, Exiger); return Fin(); }
// « --decisions » : accepter ou refuser un signalement du portail, toutes les vraies décisions de 3801 (lot 32, DivergencesDecisions.cs).
if (args is ["--decisions"]) { await BancDemat.DecisionsAsync(racine, Exiger); return Fin(); }
if (args is ["--connecteur"]) { await BancDemat.ConnecteurAsync(racine, Exiger); return Fin(); }
// « --demandes-controle [n] » : la demande de contrôle d'une pièce au lecteur d'Amitel, n vraies comparées à ce que RIG v2 a demandé (lot 31, DemandesControle.cs).
if (args is ["--demandes-controle", ..]) { await BancDemat.DemandesControleAsync(racine, sourcesV2, Exiger, args.Length > 1 ? int.Parse(args[1]) : 20); return Fin(); }
// « --notifications-judiciaires [n] » : nos notifications judiciaires et nos réponses, n de chaque contre le code de RIG v2, 0 pour toutes (lot 31, NotificationsJudiciairesEmises.cs).
if (args is ["--notifications-judiciaires", ..]) { await BancDemat.NotificationsJudiciairesAsync(racine, sourcesV2, Exiger, args.Length > 1 ? int.Parse(args[1]) : 20); return Fin(); }
if (args is ["--notifications"]) { await BancDemat.FormalitesAsync(racine, sourcesV2, Exiger, notifications: true); return Fin(); }
// « --divergences » : les divergences signalées au portail des bénéficiaires effectifs (lot 15, DivergencesBeneficiaires.cs).
if (args is ["--divergences", ..]) { await BancDemat.FormalitesAsync(racine, sourcesV2, Exiger, divergences: args.Length > 1 ? int.Parse(args[1]) : 40); return Fin(); }
// « --coffre » : la lecture du coffre-fort où les mandataires déposent, contre une doublure locale, comparée au code de RIG v2 (lot 31, CoffreMandataires.cs).
if (args is ["--coffre"]) { await BancDemat.CoffreAsync(racine, sourcesV2, Exiger); return Fin(); }
if (args is ["--mandataires"]) { await BancDemat.FormalitesAsync(racine, sourcesV2, Exiger, mandataires: true); return Fin(); }
if (args is ["--inpi-retours"]) { await BancDemat.FormalitesAsync(racine, sourcesV2, Exiger, retours: true); return Fin(); }
if (args is ["--demat"]) { await BancDemat.JouerAsync(racine, Exiger); return Fin(); }
if (args is ["--formalites"]) { await BancDemat.FormalitesAsync(racine, sourcesV2, Exiger); return Fin(); }
if (!synthetique && args.Length == 0) await BancDemat.FormalitesAsync(racine, sourcesV2, Exiger);
// Le reste du lot 15, avec ses seuls jeux fabriqués tant que RIGV3_FORMALITES_REFERENCE n'est pas posé : une commande chacun pour les vrais cas.
if (!synthetique && args.Length == 0)
{
    BancDemat.Renvoi(racine, Exiger);
    await BancDemat.ConnecteurAsync(racine, Exiger);
    await BancDemat.CoffreAsync(racine, sourcesV2, Exiger);
    await BancDemat.ReponsesAsync(racine, Exiger, 20);
    await BancDemat.RegentAsync(racine, Exiger, 20, refus: false);
    await BancDemat.InscriptionsAsync(racine, Exiger, 20);
    await BancDemat.OfficeAsync(racine, Exiger);
    await BancDemat.PortailAsync(racine, Exiger);
    await BancDemat.RecusFabriquesAsync(racine, Exiger);
    await BancDemat.HypothequesMaritimesAsync(racine, sourcesV2, Exiger);
    await BancDemat.FormalitesAsync(racine, sourcesV2, Exiger, retours: true);
    await BancDemat.FormalitesAsync(racine, sourcesV2, Exiger, notifications: true);
    await BancDemat.FormalitesAsync(racine, sourcesV2, Exiger, mandataires: true);
    await BancDemat.FormalitesAsync(racine, sourcesV2, Exiger, divergences: 40);
}
if (synthetique) Console.WriteLine("Sélection synthétique uniquement : Banque de France, migration BODACC et retours LRAR.");
if (args is ["--bodacc-migration"]) { await BancBodacc.MigrationAsync(racine, sourcesV2, Exiger); return Fin(); }
// « --bodacc » : la seule section BODACC (lot 6 du plan-e9308773, Bodacc.cs), pour la rejouer sans les autres.
if (args is ["--bodacc"]) { await BancBodacc.JouerAsync(racine, sourcesV2, Path.Combine(racine, "tests", "EchangesCheck", "OracleV2"), Exiger); return Fin(); }
// Lot 14 du plan-9ec7f16d : Banque de France hors avis RCS, transport, retours BODACC, chacun seul.
if (args is ["--bdf"]) { await BancBanqueDeFrance.JouerAsync(racine, sourcesV2, Exiger); return Fin(); }
if (args is ["--transport"]) { await BancTransport.JouerAsync(racine, Exiger); return Fin(); }
if (args is ["--retours"]) { await BancRetoursBodacc.JouerAsync(racine, sourcesV2, Exiger); return Fin(); }
if (args is ["--tirage"]) { await BancTirageBodacc.JouerAsync(racine, sourcesV2, Exiger); return Fin(); }
// « --redaction [n] » : les avis que la V3 rédige depuis les données (lot 28 du plan-9ec7f16d, BodaccRedaction.cs) ; avec RIGV3_BODACC_REFERENCE=RIG_DEV, toutes les annonces depuis 2025, ou n par famille.
if (args is ["--redaction", ..]) { await BancRedactionBodacc.JouerAsync(racine, Exiger, args.Length > 1 ? int.Parse(args[1]) : 0); return Fin(); }
// « --bordereaux [graine] » : de vrais bordereaux du registre, refaits par l'écran « Envois au BODACC » (lot 26 du plan-30d57fd7, BodaccBordereauxReels.cs).
if (args is ["--bordereaux", ..]) { await BancRedactionBodacc.BordereauxAsync(racine, Exiger, args.ElementAtOrDefault(1) ?? "lot26"); return Fin(); }
if (args is ["--kbis-ecarts"]) { await BancKbisEcarts.JouerAsync(racine, sourcesV2, Exiger); return Fin(); }   // lot 39 du plan-9ec7f16d
if (args is ["--plieuse"]) { await BancEnvoiLrar.JouerAsync(Exiger); return Fin(); }
// « --lrar-reel [graine] » : de vrais plis de RIG_DEV tires au sort (LrarReel.cs, lot 3 du plan-30d57fd7).
if (args is ["--lrar-reel", ..]) { await BancLrar.ReelAsync(racine, sourcesV2, Path.Combine(racine, "tests", "EchangesCheck", "OracleV2"), Exiger, args.ElementAtOrDefault(1)); return Fin(); }
if (args is ["--lrar-circuit", ..]) return await BancLrar.CircuitAsync(args[1..]);   // le circuit dans la vraie application (LrarCircuit.cs)
if (args is ["--gagi", ..]) { await BancLrar.GagiAsync(racine, Exiger, args.ElementAtOrDefault(1)); return Fin(); }   // vrais fichiers des greffes GAGI (LrarGagi.cs)
if (args is ["--lrar"]) { await BancLrar.JouerAsync(racine, sourcesV2, Path.Combine(racine, "tests", "EchangesCheck", "OracleV2"), Exiger); return Fin(); }
// « --inpi » : la seule section INPI (lot 7 du plan-e9308773, Inpi.cs), pour la rejouer sans les autres.
if (args is ["--judiciaire", "deposer", var ou, var base3]) { await BancJudiciaire.DeposerAsync(ou, base3, Exiger); return Fin(); }
// « --bris » : les notifications des registres européens ; « --bris-temoin » : leur lecture et leurs réponses contre le code de RIG v2, sans base (lot 19 du plan-30d57fd7, RegistresEuropeens.cs).
if (args is ["--bris"]) { await BancJudiciaire.JouerAsync(racine, sourcesV2, Exiger, "bris"); return Fin(); }
if (args is ["--bris-temoin"]) { await BancJudiciaire.TemoinBrisAsync(racine, sourcesV2, Exiger); return Fin(); }
// « --cfec » : le coffre-fort électronique (lot 20 du plan-30d57fd7, CoffreFort.cs).
if (args is ["--cfec"]) { await BancJudiciaire.JouerAsync(racine, sourcesV2, Exiger, "cfec"); return Fin(); }
if (args is ["--judiciaire", ..]) { await BancJudiciaire.JouerAsync(racine, sourcesV2, Exiger, args.ElementAtOrDefault(1), int.Parse(args.ElementAtOrDefault(2) ?? (args.ElementAtOrDefault(1) == "casier" ? "300" : "20"))); return Fin(); }   // lot 17 du plan-9ec7f16d
if (args is ["--inpi"]) { await BancInpi.JouerAsync(racine, sourcesV2, Path.Combine(racine, "tests", "EchangesCheck", "OracleV2"), Exiger); return Fin(); }

// « --infogreffe » : les dossiers transmis a Infogreffe et ses retours (lot 16 du plan-9ec7f16d, Infogreffe.cs).
if (args is ["--infogreffe", ..]) { await BancInfogreffe.JouerAsync(racine, Exiger, args.ElementAtOrDefault(1)); return Fin(); }

const int DernierFichierV2 = 13405718;   // MAX(FICSOR_ID_FICSOR) de EDI_GREFFE_2025 (SQL-DEV\DEV), lu le 19/12/2026
const string G1 = "3801", G2 = "6901", Inactif = "7501";
var paris = TimeZoneInfo.FindSystemTimeZoneById("Romance Standard Time");

// --- 0. Les sources de RIG v2 et le temoin.
var sourceV2 = Path.Combine(sourcesV2, @"Edi\DLL\EdiMetier\EdiBanqueFrance\EdiBanqueFranceAvisRCSEdiSortant.cs");
Exiger(File.Exists(sourceV2), $"sources de RIG v2 presentes ({sourceV2} ; RIGV2_SOURCES pour un autre dossier)");
if (!File.Exists(sourceV2)) return Fin();
var dossierTemoin = Path.Combine(racine, "tests", "EchangesCheck", "OracleV2");
var sortieTemoin = Path.Combine(racine, "tests", "EchangesCheck", "binverif", "oracle") + Path.DirectorySeparatorChar;
var (codeConstruction, journalConstruction) = await Lancer("dotnet", ["build", Path.Combine(dossierTemoin, "OracleV2.proj"), "--nologo", "-v:q",
                                                                      $"-p:OutputPath={sortieTemoin}", $"-p:SourcesV2={sourcesV2}"]);
var exeTemoin = Path.Combine(sortieTemoin, "OracleV2.exe");
Exiger(codeConstruction == 0 && File.Exists(exeTemoin),
    $"le temoin V2 se construit depuis les sources V2 non modifiees (net48){(codeConstruction == 0 ? "" : " : " + Dernieres(journalConstruction))}");
if (codeConstruction != 0) return Fin();

// --- 1. Les bases jetables des deux mondes.
var serveurBancs = BaseJetable.ServeurDesBancs();
var instance = new SqlConnectionStringBuilder(serveurBancs).DataSource;
var authentification = new SqlConnectionStringBuilder(serveurBancs);
authentification.Remove("Data Source");
await using var v2Edi = await BaseJetable.CreerAsync("EchangesV2Edi");
await using var v2G1 = await BaseJetable.CreerAsync("EchangesV2G" + G1);
await using var v2G2 = await BaseJetable.CreerAsync("EchangesV2G" + G2);
await using var commune = await BaseJetable.CreerAsync("EchangesV3Commune");
await using var v3G1 = await BaseJetable.CreerAsync("EchangesV3G" + G1);
await using var v3G2 = await BaseJetable.CreerAsync("EchangesV3G" + G2);
foreach (var b in new[] { commune, v3G1, v3G2 }) await Migrateur.AppliquerAsync(b.Connexion, migrations);
Console.WriteLine($"Bases : {v2Edi.Nom}, {v2G1.Nom}, {v2G2.Nom} (V2) ; {commune.Nom}, {v3G1.Nom}, {v3G2.Nom} (V3)");

// Les tables de la V2, aux types lus le 19/12/2026 dans INFORMATION_SCHEMA.COLUMNS de RIG_DEV (EDI_BDF_RCS, DOSSIER_RCS) et
// de EDI_GREFFE_2025 (FLUX_SORTANT, FICHIER_SORTANT) ; seules les colonnes que l'echange lit ou ecrit. FICHIER_SORTANT
// continue la numerotation de la base EDI reelle ; la V3 la reprend par FluxSortants.ReprendreNumerotationAsync.
const string TableAvis = """
    CREATE TABLE {0}.EDI_BDF_RCS (DBDRC_NUM_GESTION char(10) NOT NULL, DBDRC_NUM_SIREN char(9) NULL, DBDRC_CODE_PROCESSUS varchar(40) NOT NULL,
        DBDRC_ETAT varchar(2) NOT NULL, DBDRC_ID_TRANSMISSION int NULL, DBDRC_AVIS varchar(max) NULL, DBDRC_ID_DBDRC int NOT NULL PRIMARY KEY,
        DBDRC_DATE_ENVOI datetime NULL);
    """;
await Sql(v2Edi.Connexion, $"""
    CREATE TABLE dbo.FLUX_SORTANT (FLUSOR_ID_FLUSOR int IDENTITY(1, 1) NOT NULL PRIMARY KEY, FLUSOR_CODE_EDI varchar(20) NOT NULL,
        FLUSOR_CODE_GREFFE char(4) NOT NULL, FLUSOR_ETAT int NOT NULL, FLUSOR_FLUX varbinary(max) NULL, FLUSOR_FLUX_TYPE varchar(3) NULL,
        FLUSOR_RIG_ID int NULL, FLUSOR_REFERENCE varchar(1024) NULL, FLUSOR_ID_FICSOR int NULL, FLUSOR_DATE_CREATION datetime NOT NULL,
        FLUSOR_DATE_FICHIER datetime NULL, FLUSOR_ERREUR varchar(max) NULL);
    CREATE TABLE dbo.FICHIER_SORTANT (FICSOR_ID_FICSOR int IDENTITY({DernierFichierV2 + 1}, 1) NOT NULL PRIMARY KEY, FICSOR_CODE_EDI varchar(20) NOT NULL,
        FICSOR_ETAT int NOT NULL, FICSOR_FICHIER varbinary(max) NULL, FICSOR_NOM_FICHIER varchar(128) NULL, FICSOR_FICHIER_TYPE varchar(3) NULL,
        FICSOR_DATE_CREATION datetime NOT NULL, FICSOR_ERREUR varchar(max) NULL, FICSOR_IDF_CFT varchar(128) NULL);
    """);
foreach (var b in new[] { v2G1, v2G2 })
    await Sql(b.Connexion, string.Format(CultureInfo.InvariantCulture, TableAvis, "dbo") + """
        CREATE TABLE dbo.DOSSIER_RCS (DSSRC_ID_DSRCS int IDENTITY(1, 1) NOT NULL PRIMARY KEY, DSSRC_NUM_GESTION varchar(10) NOT NULL,
            DSSRC_SIREN varchar(9) NULL, DSSRC_SIREN_PROVISOIRE bit NOT NULL);
        """);
foreach (var b in new[] { v3G1, v3G2 }) await LiensDuJeu.DemandesAsync(b.Connexion);   // l'avis y est jeu.AvisRegistreV2

// --- 2. Les memes donnees des deux cotes. Un avis : lignes de 350 caracteres separees par CRLF, avec ou sans CRLF final (la V2
// le retire), « #NUSIREN# » a remplacer, des caracteres de Windows-1252 hors Latin-1 (€, œ, Œ) : 230 613 avis de RIG_DEV sur
// 271 546 ont un caractere hors ASCII. Chaque refus a son jumeau accepte :
//   380101 accepte  <> 380102 dossier sans SIREN, 380103 SIREN provisoire, 380106 dossier absent ;
//   380101 « 2 »    <> 380104 « 3 » (deja envoye), 380105 « 2Z » ;
//   380101 a un flux d'un essai precedent en erreur (« 6 », pas dans un fichier) : il est REPRIS, pas double.
static string L(string ligne) => ligne.PadRight(350);
static string Avis(string schema) => schema == "dbo" ? "dbo.EDI_BDF_RCS" : "jeu.AvisRegistreV2";
var avis = new (string Greffe, int Id, string Gestion, string Processus, string Etat, string? Texte, int? Transmission, DateTime? Envoi)[]
{
    (G1, 380101, "2021B00101", "MB1", "2",
        L("10380121B00101ND#NUSIREN#   MODIF  SOCIÉTÉ DES ÉTABLISSEMENTS MÜLLER & FILS") + "\r\n" + L("20380121B00101  12 RUE DE LA RÉPUBLIQUE 38000 GRENOBLE   CAPITAL 15 000 €") + "\r\n", null, null),
    (G1, 380102, "2021B00102", "MB1", "2", L("10380121B00102ND#NUSIREN#   MODIF  SANS SIREN") + "\r\n", null, null),
    (G1, 380103, "2021B00103", "MB1", "2", L("10380121B00103ND#NUSIREN#   MODIF  SIREN PROVISOIRE") + "\r\n", null, null),
    (G1, 380104, "2021B00101", "B1_C", "3", L("10380121B00101NA900000017   INSAI  DÉJÀ ENVOYÉ") + "\r\n", 13405000, new DateTime(2026, 3, 24, 20, 1, 9)),
    (G1, 380105, "2021B00101", "MB1", "2Z", L("10380121B00101ND#NUSIREN#   RETENU") + "\r\n", null, null),
    (G1, 380106, "2021B00199", "MB1", "2", L("10380121B00199ND#NUSIREN#   SANS DOSSIER") + "\r\n", null, null),
    (G1, 380107, "2021A00107", "RA1", "2", L("10380121A00107NA900000025   RAPM   ÉPICERIE FINE L'ŒUF D'OR"), null, null),
    (G2, 690101, "2019B01234", "D1", "2",
        L("10690119B01234ND#NUSIREN#   DPER   CŒUR DE LYON SARL") + "\r\n" + L("30690119B01234  DIRIGEANT : FRANÇOISE BŒUF") + "\r\n" + L("40690119B01234  #NUSIREN# CAPITAL 1 000 000 € ŒUVRES") + "\r\n", null, null),
    (G2, 690102, "2020B04567", "MD1", "2", L("10690120B04567ND#NUSIREN#   MODIF  HÔTEL DU PARC") + "\r\n\r\n", null, null),
};
var dossiers = new (string Greffe, string Gestion, string? Siren, bool Provisoire)[]
{
    (G1, "2021B00101", "900000017", false), (G1, "2021B00102", null, false), (G1, "2021B00103", "900000033", true),
    (G1, "2021A00107", "900000025", false), (G2, "2019B01234", "900000041", false), (G2, "2020B04567", "900000058", false),
};
// Flux deja la dans la base EDI : l'essai en erreur de 380101 (repris), un flux d'un greffe inactif et un flux d'un autre EDI
// (jumeaux de ceux qui partent : meme etat « extrait », pas dans le fichier).
var veille = new DateTime(2026, 12, 18, 20, 0, 3);
var fluxAnciens = new (string Edi, string Greffe, int Etat, string Texte, int RigId, string? Erreur)[]
{
    ("BDF_RCS", G1, EtatsFluxSortant.ErreurExtraction, "ESSAI DE LA VEILLE", 380101, "Erreur d'extraction de la veille"),
    ("BDF_RCS", Inactif, EtatsFluxSortant.Extrait, "AVIS D'UN GREFFE INACTIF", 750101, null),
    ("BDF_JUD", G1, EtatsFluxSortant.Extrait, "AVIS JUDICIAIRE", 380199, null),
};

foreach (var (monde, b1, b2, schema) in new[] { ("V2", v2G1, v2G2, "dbo"), ("V3", v3G1, v3G2, "jeu") })
{
    foreach (var a in avis)
        await Sql((a.Greffe == G1 ? b1 : b2).Connexion, $"""
            INSERT INTO {Avis(schema)} (DBDRC_ID_DBDRC, DBDRC_NUM_GESTION, DBDRC_CODE_PROCESSUS, DBDRC_ETAT, DBDRC_AVIS, DBDRC_ID_TRANSMISSION, DBDRC_DATE_ENVOI)
            VALUES (@id, @g, @p, @e, @a, @t, @d);
            """, ("@id", a.Id), ("@g", a.Gestion), ("@p", a.Processus), ("@e", a.Etat), ("@a", a.Texte), ("@t", a.Transmission), ("@d", a.Envoi));
    foreach (var d in dossiers)
        await Sql((d.Greffe == G1 ? b1 : b2).Connexion, monde == "V2"
            ? "INSERT INTO dbo.DOSSIER_RCS (DSSRC_NUM_GESTION, DSSRC_SIREN, DSSRC_SIREN_PROVISOIRE) VALUES (@g, @s, @p);"
            : """
              INSERT INTO rcs.Dossier (TypeRcs, NumeroGestion, Siren, DateImmatriculation, MotifImmatriculation, EstSansActivite, ModifieLe, EtatDossier, EstSirenProvisoire, EstAccre, EstAutoEntrepreneur, EstEirl, EstAutoEntrepreneurRegularise)
              VALUES ('B', @g, @s, '20210301', 'C', 0, SYSDATETIME(), '1', @p, 0, 0, 0, 0);
              """, ("@g", d.Gestion), ("@s", d.Siren), ("@p", d.Provisoire));
}
foreach (var f in fluxAnciens)
{
    var octets = FluxSortants.Ansi.GetBytes(f.Texte);
    await Sql(v2Edi.Connexion, """
        INSERT INTO dbo.FLUX_SORTANT (FLUSOR_CODE_EDI, FLUSOR_CODE_GREFFE, FLUSOR_ETAT, FLUSOR_FLUX, FLUSOR_FLUX_TYPE, FLUSOR_RIG_ID, FLUSOR_REFERENCE, FLUSOR_DATE_CREATION, FLUSOR_ERREUR)
        VALUES (@edi, @g, @e, @f, 'TXT', @r, 'ancien', @d, @err);
        """, ("@edi", f.Edi), ("@g", f.Greffe), ("@e", f.Etat), ("@f", octets), ("@r", f.RigId), ("@d", veille), ("@err", f.Erreur));
    await Sql(commune.Connexion, """
        INSERT INTO edi.FluxSortant (CodeEdi, CodeGreffe, Etat, Flux, Type, RigId, Reference, CreeLe, Erreur)
        VALUES (@edi, @g, @e, @f, 'TXT', @r, 'ancien', @d, @err);
        """, ("@edi", f.Edi), ("@g", f.Greffe), ("@e", f.Etat), ("@f", octets), ("@r", f.RigId), ("@d", veille), ("@err", f.Erreur));
}

// Le catalogue V3 : les deux greffes actifs (bases V3 creees) et un greffe que l'echange ne vise pas.
foreach (var (code, nomBase) in new[] { (G1, v3G1.Nom), (G2, v3G2.Nom), (Inactif, BaseJetable.Prefixe + "inexistante") })
    await Sql(commune.Connexion, """
        INSERT INTO soc.Greffe (CodeGreffe, Nom, Serveur, BaseV2, BaseV3, BaseV3CreeeLe, EstBeta, EstOutreMer, Fuseau, ModifiePar, ModifieLe)
        VALUES (@c, @n, @s, @v2, @v3, SYSDATETIME(), 0, 0, 'Romance Standard Time', 'banc', SYSDATETIME());
        """, ("@c", code), ("@n", "Greffe " + code + " du banc"), ("@s", instance), ("@v2", "RIG_BANC_" + code), ("@v3", nomBase));

var dossierSortie = Path.Combine(Path.GetTempPath(), "EchangesCheck_" + Guid.NewGuid().ToString("N")[..8]);
var tmpTemoin = Path.Combine(Path.GetTempPath(), "EchangesCheck_V2_" + Guid.NewGuid().ToString("N")[..8]);
Directory.CreateDirectory(tmpTemoin);
IConfiguration Config(params (string Cle, string? Valeur)[] cles)
{
    var valeurs = new Dictionary<string, string?> { [CatalogueGreffes.CleAuthentification] = authentification.ConnectionString };
    foreach (var (cle, valeur) in cles) valeurs[cle] = valeur;
    return new ConfigurationBuilder().AddInMemoryCollection(valeurs).Build();
}
var configuration = Config((EnvoiAvisRcsBanqueDeFrance.CleGreffes, $"{G1},{G2}"), (EnvoiAvisRcsBanqueDeFrance.CleDossierSortie, dossierSortie));
var baseCommune = new BaseRig(commune.Connexion);
var catalogue = new CatalogueGreffes(baseCommune, configuration);
var journal = new JournalErreurs(baseCommune, NullLogger<JournalErreurs>.Instance);
var envoi = new EnvoiAvisRcsBanqueDeFrance(catalogue, baseCommune, journal, new ReglagesSupervision(), configuration,
                                           NullLogger<EnvoiAvisRcsBanqueDeFrance>.Instance);
await using (var cn = await baseCommune.OuvrirAsync())
    await FluxSortants.ReprendreNumerotationAsync(cn, DernierFichierV2, CancellationToken.None);

// --- 3. Le soir, des deux cotes.
// Le temoin tourne sur System.Data.SqlClient (.NET Framework, comme la V2) : il ne lit pas certains mots de la chaine que
// Microsoft.Data.SqlClient ecrit (« Trust Server Certificate ») ; on lui donne une chaine a l'ancienne.
static string PourV2(string connexion)
{
    var b = new SqlConnectionStringBuilder(connexion);
    return $"Data Source={b.DataSource};Initial Catalog={b.InitialCatalog};"
         + (b.IntegratedSecurity ? "Integrated Security=True;" : $"User ID={b.UserID};Password={b.Password};") + "Encrypt=True;TrustServerCertificate=True";
}
string[] ArgumentsTemoin() => ["--edi", PourV2(v2Edi.Connexion), "--greffe", $"{G1}={PourV2(v2G1.Connexion)}", "--greffe", $"{G2}={PourV2(v2G2.Connexion)}",
                               "--actifs", $"{G1},{G2}", "--idf", AvisRcsBanqueDeFrance.IdfCftParDefaut, "--tmp", tmpTemoin];
var (codeV2, sortieV2) = await Lancer(exeTemoin, ArgumentsTemoin());
Exiger(codeV2 == 0 && sortieV2.Contains("extraits=4 fichiers=1"),
    $"le code V2 extrait 4 avis et construit 1 fichier ({Resume(sortieV2)})");

DateTime Utc(int h, int m) => TimeZoneInfo.ConvertTimeToUtc(DateTime.SpecifyKind(DateTime.Today.AddHours(h).AddMinutes(m), DateTimeKind.Unspecified), paris);
var fiches = (await catalogue.ListerAsync()).ToDictionary(f => f.Code);
async Task<string> Dues(string code, int h, int m) => string.Join(",", await envoi.ChargesDuesAsync(fiches[code], Utc(h, m), CancellationToken.None));
Exiger(await Dues(G1, 19, 59) == "" && await Dues(G1, 20, 0) == EnvoiAvisRcsBanqueDeFrance.ChargeExtraire,
    "planification : rien a 19:59 heure du greffe ; a 20:00 (heure de la V2), « extraire » est du pour un greffe qui a des avis a envoyer");
Exiger(await Dues(Inactif, 20, 0) == "" && !envoi.EstActif(Inactif) && envoi.EstActif(G1),
    $"planification : un greffe hors de {EnvoiAvisRcsBanqueDeFrance.CleGreffes} n'a rien de du (sa V2 envoie encore) ; jumeau : {G1} est actif");
var element = 0L;
async Task Traiter(string greffe, string charge)
    => await envoi.TraiterAsync(new ElementFile(++element, EnvoiAvisRcsBanqueDeFrance.NomTraitement, greffe, charge, 0), CancellationToken.None);
await Traiter(G1, EnvoiAvisRcsBanqueDeFrance.ChargeExtraire);
await Traiter(G2, EnvoiAvisRcsBanqueDeFrance.ChargeExtraire);
Exiger(await Dues(G1, 20, 4) == "" && await Dues(G1, 20, 5) == EnvoiAvisRcsBanqueDeFrance.ChargeConstruire
       && await Dues(G1, 5, 59) == EnvoiAvisRcsBanqueDeFrance.ChargeConstruire && await Dues(G1, 6, 0) == "",
    "planification : apres l'extraction, « construire » est du de 20:05 a 05:59 (rattrapage de la nuit), pas a 20:04 ni a 06:00 ; plus d'« extraire »");
await Traiter(G1, EnvoiAvisRcsBanqueDeFrance.ChargeConstruire);
await Traiter(G2, EnvoiAvisRcsBanqueDeFrance.ChargeConstruire);   // le passage de l'autre greffe ne trouve plus rien
Exiger(await Dues(G1, 20, 30) == "" && await Dues(G2, 20, 30) == "", "planification : une fois le fichier construit, plus rien n'est du");
var erreursJournal = await Lignes(commune.Connexion, "SELECT Message FROM soc.ErreurTechnique WHERE Programme = 'traitement " + EnvoiAvisRcsBanqueDeFrance.NomTraitement + "';");
Exiger(erreursJournal.Count == 0, $"aucune erreur au journal technique pour ces donnees ({string.Join(" | ", erreursJournal)})");

// --- 4. Comparaison des deux mondes.
const string FichiersV2 = "SELECT FICSOR_ID_FICSOR, FICSOR_CODE_EDI, FICSOR_ETAT, FICSOR_NOM_FICHIER, FICSOR_FICHIER_TYPE, FICSOR_IDF_CFT, FICSOR_ERREUR, FICSOR_FICHIER FROM dbo.FICHIER_SORTANT ORDER BY 1;";
const string FichiersV3 = "SELECT Id, CodeEdi, Etat, Nom, Type, IdfCft, Erreur, Contenu FROM edi.FichierSortant ORDER BY 1;";
const string FluxV2 = """
    SELECT FLUSOR_ID_FLUSOR, FLUSOR_CODE_EDI, RTRIM(FLUSOR_CODE_GREFFE), FLUSOR_ETAT, FLUSOR_RIG_ID, FLUSOR_REFERENCE, FLUSOR_FLUX_TYPE, FLUSOR_FLUX,
           FLUSOR_ID_FICSOR, FLUSOR_DATE_FICHIER, FLUSOR_ERREUR, CASE WHEN FLUSOR_DATE_CREATION > @veille THEN 'du soir' ELSE 'ancien' END
    FROM dbo.FLUX_SORTANT ORDER BY 1;
    """;
const string FluxV3 = """
    SELECT Id, CodeEdi, CodeGreffe, Etat, RigId, Reference, Type, Flux, IdFichier, FichierLe, Erreur, CASE WHEN CreeLe > @veille THEN 'du soir' ELSE 'ancien' END
    FROM edi.FluxSortant ORDER BY 1;
    """;
var dateFichierV2 = (DateTime?)await Scalaire(v2Edi.Connexion, "SELECT MAX(FLUSOR_DATE_FICHIER) FROM dbo.FLUX_SORTANT;");
var dateFichierV3 = (DateTime?)await Scalaire(commune.Connexion, "SELECT MAX(FichierLe) FROM edi.FluxSortant;");
async Task<List<string>> AvisApres(string connexion, string schema, DateTime? dateFichier)
    => [.. (await Lignes(connexion, $"SELECT DBDRC_ID_DBDRC, DBDRC_ETAT, DBDRC_ID_TRANSMISSION, DBDRC_DATE_ENVOI FROM {Avis(schema)} ORDER BY 1;", dateFichier))];

async Task<(List<string> V2, List<string> V3)> Mondes() => (
    [.. await Lignes(v2Edi.Connexion, FichiersV2), .. await Lignes(v2Edi.Connexion, FluxV2, dateFichierV2, ("@veille", veille)),
     .. await AvisApres(v2G1.Connexion, "dbo", dateFichierV2), .. await AvisApres(v2G2.Connexion, "dbo", dateFichierV2)],
    [.. await Lignes(commune.Connexion, FichiersV3), .. await Lignes(commune.Connexion, FluxV3, dateFichierV3, ("@veille", veille)),
     .. await AvisApres(v3G1.Connexion, "jeu", dateFichierV3), .. await AvisApres(v3G2.Connexion, "jeu", dateFichierV3)]);
var (mondeV2, mondeV3) = await Mondes();
var ecarts = Ecarts(mondeV2, mondeV3);
Exiger(mondeV2.Count == 1 + 6 + 9 && ecarts.Count == 0,
    $"V3 = V2 sur les memes donnees, 0 ecart : 1 fichier, 6 flux, 9 avis compares colonne a colonne, octets compris ({mondeV2.Count} lignes ; " +
    $"{(ecarts.Count == 0 ? "aucun ecart" : string.Join(" || ", ecarts.Take(4)))})");
foreach (var ligne in mondeV3) Console.WriteLine("      " + (ligne.Length > 220 ? ligne[..220] + "…" : ligne));

// Ce que le fichier doit etre, sans la V2 : si le temoin et la V3 avaient tort ensemble, ces controles le diraient.
var contenu = (byte[]?)await Scalaire(commune.Connexion, "SELECT Contenu FROM edi.FichierSortant;") ?? [];
var nom = (string?)await Scalaire(commune.Connexion, "SELECT Nom FROM edi.FichierSortant;");
var texte = FluxSortants.Ansi.GetString(contenu);
var lignes = texte.Split("\r\n");
var chrono = (DernierFichierV2 + 1).ToString("0000000000", CultureInfo.InvariantCulture) + "1";
Exiger(nom == $"BDF_RCS_{chrono}.txt", $"le fichier continue la numerotation de la V2 : {nom} (dernier fichier V2 : {DernierFichierV2})");
string[] attendues =
[
    ("01" + DateTime.Today.ToString("yyyyMMdd", CultureInfo.InvariantCulture) + chrono).PadRight(350),
    "05380104".PadRight(350), .. avis[0].Texte!.Replace("#NUSIREN#", "900000017").TrimEnd('\r', '\n').Split("\r\n"), avis[6].Texte!, "950002".PadRight(350),
    "05690104".PadRight(350), .. avis[7].Texte!.Replace("#NUSIREN#", "900000041").TrimEnd('\r', '\n').Split("\r\n"),
    avis[8].Texte!.Replace("#NUSIREN#", "900000058").TrimEnd('\r', '\n'), "950002".PadRight(350),
    "9900020004".PadRight(350), "",
];
Exiger(lignes.SequenceEqual(attendues),
    "le fichier attendu, ligne a ligne : entete 01 + date + numero, 05 + greffe + 04, les avis SIREN remplace, 95 + nombre, 99 + greffes + avis, lignes d'entete de 350, CRLF");
Exiger(contenu.Contains((byte)0x80) && contenu.Contains((byte)0x8C) && contenu.Contains((byte)0xC9) && !contenu.Contains((byte)0xC3)
       && !texte.Contains("#NUSIREN#") && texte.Contains("ŒUF D'OR"),
    "Windows-1252 comme la V2 (€ = 0x80, Œ = 0x8C, É = 0xC9 ; aucun octet UTF-8) ; plus aucun « #NUSIREN# »");
var depose = Path.Combine(dossierSortie, nom ?? "?");
Exiger(File.Exists(depose) && File.ReadAllBytes(depose).SequenceEqual(contenu) && Directory.GetFiles(dossierSortie).Length == 1
       && (string?)await Scalaire(commune.Connexion, "SELECT Chemin FROM edi.FichierSortant;") == depose,
    $"le fichier est depose tel quel dans le dossier de sortie ({depose}), seul, sans reste provisoire ; rien n'est envoye");

// --- 5. Un second soir sans avis nouveau, des deux cotes : rien a extraire, aucun fichier.
var (codeV2Bis, sortieV2Bis) = await Lancer(exeTemoin, ArgumentsTemoin());
await Traiter(G1, EnvoiAvisRcsBanqueDeFrance.ChargeExtraire);
await Traiter(G1, EnvoiAvisRcsBanqueDeFrance.ChargeConstruire);
var (mondeV2Bis, mondeV3Bis) = await Mondes();
Exiger(codeV2Bis == 0 && sortieV2Bis.Contains("extraits=0 fichiers=0") && Ecarts(mondeV2Bis, mondeV3Bis).Count == 0
       && mondeV3Bis.SequenceEqual(mondeV3) && Directory.GetFiles(dossierSortie).Length == 1,
    $"second passage : la V2 ne refait rien ({Resume(sortieV2Bis)}), la V3 non plus, les deux mondes restent egaux");

// La reprise de la numerotation : jamais en arriere ; en avant, le prochain fichier porte le numero V2 + 1.
await using (var cn = await baseCommune.OuvrirAsync())
{
    await FluxSortants.ReprendreNumerotationAsync(cn, 100, CancellationToken.None);
    var apresBas = Convert.ToInt64(await Scalaire(commune.Connexion, "SELECT IDENT_CURRENT('edi.FichierSortant');"));
    await FluxSortants.ReprendreNumerotationAsync(cn, DernierFichierV2 + 500, CancellationToken.None);
    var apresHaut = Convert.ToInt64(await Scalaire(commune.Connexion, "SELECT IDENT_CURRENT('edi.FichierSortant');"));
    Exiger(apresBas == DernierFichierV2 + 1 && apresHaut == DernierFichierV2 + 500,
        $"reprise : un numero V2 plus bas que la V3 ne recule rien ({apresBas}) ; jumeau, un numero plus haut est repris ({apresHaut}, prochain fichier {DernierFichierV2 + 501})");
}

// Les reglages : un greffe actif sans dossier de sortie arrete le serveur au demarrage, avec la cle a remplir.
var sansDossier = Essayer(() => new EnvoiAvisRcsBanqueDeFrance(catalogue, baseCommune, journal, new ReglagesSupervision(),
    Config((EnvoiAvisRcsBanqueDeFrance.CleGreffes, "*")), NullLogger<EnvoiAvisRcsBanqueDeFrance>.Instance));
var parDefaut = new EnvoiAvisRcsBanqueDeFrance(catalogue, baseCommune, journal, new ReglagesSupervision(), Config(), NullLogger<EnvoiAvisRcsBanqueDeFrance>.Instance);
var tous = new EnvoiAvisRcsBanqueDeFrance(catalogue, baseCommune, journal, new ReglagesSupervision(),
    Config((EnvoiAvisRcsBanqueDeFrance.CleGreffes, "*"), (EnvoiAvisRcsBanqueDeFrance.CleDossierSortie, dossierSortie)), NullLogger<EnvoiAvisRcsBanqueDeFrance>.Instance);
Exiger(sansDossier is InvalidOperationException e1 && e1.Message.Contains(EnvoiAvisRcsBanqueDeFrance.CleDossierSortie)
       && !parDefaut.EstActif(G1) && (await parDefaut.ChargesDuesAsync(fiches[G1], Utc(20, 0), CancellationToken.None)).Count == 0
       && tous.EstActif(Inactif),
    "reglages : actif sans dossier de sortie = refus au demarrage ; jumeaux : sans reglage, aucun greffe n'est actif (rien ne part) ; « * » les active tous");

// Aucun appel reseau dans l'echange : la V3 ecrit en base et dans un dossier, la V2 temoin n'envoie rien (CFT : etape suivante).
// Une seule porte vers l'exterieur, demandee par le lot 15 du plan-9ec7f16d : l'API de l'INPI (InpiConnecteur.cs), fermee par defaut. Sa section (ConnecteurAsync) exige zero appel
// sans reglage. Le lot 31 en ajoute une seconde, le coffre-fort des mandataires (CoffreMandataires.cs), fermee par defaut elle aussi ; CoffreAsync exige le meme zero appel.
// Le lot 6 du plan-30d57fd7 en ajoute une troisieme, en lecture seule : le registre public des gels des avoirs (GelAvoirsRecu.cs), fermee par defaut ; EteintsAsync exige qu'eteint il ne fasse rien.
// Le lot 32 du plan-9ec7f16d en ajoute une quatrieme, en lecture seule : la declaration des beneficiaires chez Infogreffe (DeclarationsDibe.cs), fermee par defaut ; DibeAsync exige le meme zero appel.
// Le lot 29 du plan-9ec7f16d en ajoute une cinquieme, en lecture seule : l'annuaire des comptes du Tribunal digital (AnnuaireIdenum.cs), fermee par defaut ; JudiciaireAnnuaire.cs exige zero appel sans reglage.
// Le lot 30 du plan-9ec7f16d en ajoute une sixieme, en lecture seule : l'EUID demande a Infogreffe (InfogreffeEuid.cs), fermee par defaut ; EuidAsync (« --infogreffe euid ») exige qu'eteinte elle n'existe pas.
// Le lot 40 du plan-9ec7f16d en ajoute une septieme, en lecture seule : l'annuaire des avocats par CNBF, chez Infogreffe (AnnuaireCnbf.cs), fermee par defaut ; JudiciaireAnnuaire.cs exige zero appel sans reglage.
// Tout autre fichier qui en ouvrirait une rougit ici.
var reseau = new Regex(@"\b(HttpClient|WebRequest|WebClient|SmtpClient|TcpClient|Socket|FtpWebRequest|Process\.Start)\b");
var fautifs = Directory.GetFiles(Path.Combine(racine, "Serveur", "Socle", "Echanges"), "*.cs")
    .Concat(Directory.GetFiles(dossierTemoin, "*.cs")).Append(sourceV2)
    .Where(f => Path.GetFileName(f) is not ("InpiConnecteur.cs" or "CoffreMandataires.cs" or "GelAvoirsRecu.cs" or "DeclarationsDibe.cs" or "AnnuaireIdenum.cs" or "AnnuaireCnbf.cs" or "InfogreffeEuid.cs") && reseau.IsMatch(File.ReadAllText(f))).Select(Path.GetFileName).ToList();
Exiger(fautifs.Count == 0, $"aucun appel reseau dans Serveur/Socle/Echanges hors du connecteur de l'INPI, du coffre-fort des mandataires, du registre des gels, de la declaration et de l'EUID d'Infogreffe et des deux annuaires du Tribunal digital, le temoin ni le code V2 joue ({string.Join(", ", fautifs)})");

if (!synthetique) await BancDemat.JouerAsync(racine, Exiger);   // lot 8 du plan-e9308773 : depots dematerialises (Demat.cs)

try { Directory.Delete(dossierSortie, true); Directory.Delete(tmpTemoin, true); }
catch (IOException e) { Console.WriteLine("Nettoyage incomplet : " + e.Message); }

if (synthetique) await BancBodacc.MigrationAsync(racine, sourcesV2, Exiger);
// --- 6. Les retours La Poste des LRAR Premium (lot 5 du plan-e9308773) : leur section, tests\EchangesCheck\Lrar.cs.
await BancLrar.JouerAsync(racine, sourcesV2, dossierTemoin, Exiger);
if (synthetique) return Fin();
await BancLrar.ReelAsync(racine, sourcesV2, dossierTemoin, Exiger, complet: false);
await BancLrar.GagiAsync(racine, Exiger);
await BancEnvoiLrar.JouerAsync(Exiger);

// --- 7. Les annonces BODACC (lot 6 du plan-e9308773) : leur section, tests\EchangesCheck\Bodacc.cs.
await BancBodacc.JouerAsync(racine, sourcesV2, dossierTemoin, Exiger);

// Lot 14 du plan-9ec7f16d : BanqueDeFrance.cs, Transport.cs, BodaccRetours.cs.
await BancBanqueDeFrance.JouerAsync(racine, sourcesV2, Exiger);
await BancTransport.JouerAsync(racine, Exiger);
await BancRetoursBodacc.JouerAsync(racine, sourcesV2, Exiger);
await BancTirageBodacc.JouerAsync(racine, sourcesV2, Exiger);
await BancRedactionBodacc.JouerAsync(racine, Exiger);   // lot 28 du plan-9ec7f16d

// --- 8. La transmission des depots a l'INPI (lot 7 du plan-e9308773) : sa section, tests\EchangesCheck\Inpi.cs.
await BancInpi.JouerAsync(racine, sourcesV2, dossierTemoin, Exiger);
await BancInfogreffe.JouerAsync(racine, Exiger);

// --- 9. Les echanges judiciaires (lot 17 du plan-9ec7f16d) : leur section, tests\EchangesCheck\Judiciaire.cs.
await BancJudiciaire.JouerAsync(racine, sourcesV2, Exiger);
return Fin();

// ------------------------------------------------------------------------------------------------------------------------
Task Sql(string connexion, string sql, params (string Nom, object? Valeur)[] p) => LiensDuJeu.PoserAsync(connexion, sql, () => Jouer(connexion, sql, p));
async Task Jouer(string connexion, string sql, params (string Nom, object? Valeur)[] p)
{
    await using var cn = new SqlConnection(connexion);
    await cn.OpenAsync();
    await using var cmd = new SqlCommand(sql, cn);
    foreach (var (n, v) in p) cmd.Parameters.AddWithValue(n, v ?? DBNull.Value);
    await cmd.ExecuteNonQueryAsync();
}

async Task<object?> Scalaire(string connexion, string sql)
{
    await using var cn = new SqlConnection(connexion);
    await cn.OpenAsync();
    await using var cmd = new SqlCommand(sql, cn);
    var v = await cmd.ExecuteScalarAsync();
    return v is DBNull ? null : v;
}

// Les lignes d'une requete en texte : octets en hexadecimal, dates a la milliseconde ; la date du fichier de SON monde s'ecrit
// « {date du fichier} » (les deux mondes ne tournent pas a la meme milliseconde), a 4 ms pres :
// la vue jeu.* rend la date de l'avis en datetime de RIG v2 (pas de 3,33 ms), le flux garde la sienne en datetime2(3).
async Task<List<string>> Lignes(string connexion, string sql, DateTime? dateFichier = null, params (string Nom, object Valeur)[] p)
{
    var lues = new List<string>();
    await using var cn = new SqlConnection(connexion);
    await cn.OpenAsync();
    await using var cmd = new SqlCommand(sql, cn);
    foreach (var (n, v) in p) cmd.Parameters.AddWithValue(n, v);
    await using var r = await cmd.ExecuteReaderAsync();
    while (await r.ReadAsync())
    {
        var cellules = new string[r.FieldCount];
        for (var i = 0; i < r.FieldCount; i++)
            cellules[i] = r.IsDBNull(i) ? "NULL" : r.GetValue(i) switch
            {
                byte[] o => "0x" + Convert.ToHexString(o),
                DateTime d when dateFichier is { } le && Math.Abs((d - le).TotalMilliseconds) < 4 => "{date du fichier}",
                DateTime d => d.ToString("yyyy-MM-dd HH:mm:ss.fff", CultureInfo.InvariantCulture),
                var v => Convert.ToString(v, CultureInfo.InvariantCulture) ?? "",
            };
        lues.Add(string.Join(" | ", cellules));
    }
    return lues;
}

static List<string> Ecarts(List<string> v2, List<string> v3)
{
    var ecarts = new List<string>();
    for (var i = 0; i < Math.Max(v2.Count, v3.Count); i++)
    {
        var a = i < v2.Count ? v2[i] : "(absente)";
        var b = i < v3.Count ? v3[i] : "(absente)";
        if (a != b) ecarts.Add($"ligne {i + 1} : V2 « {Court(a)} » / V3 « {Court(b)} »");
    }
    return ecarts;
    static string Court(string t) => t.Length > 160 ? t[..160] + "…" : t;
}

static async Task<(int Code, string Sortie)> Lancer(string exe, IEnumerable<string> arguments)
{
    var info = new ProcessStartInfo(exe) { RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false };
    foreach (var a in arguments) info.ArgumentList.Add(a);
    using var p = Process.Start(info)!;
    var sortie = p.StandardOutput.ReadToEndAsync();
    var erreur = p.StandardError.ReadToEndAsync();
    await p.WaitForExitAsync();
    return (p.ExitCode, await sortie + await erreur);
}

// La ligne de resultat du temoin, ou son echec (le message, sans la pile), et ce qu'il a journalise.
static string Resume(string sortie)
{
    var lignes = sortie.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
    return string.Join(" / ", lignes.Where(l => l.StartsWith("extraits=") || l.StartsWith("ECHEC") || l.StartsWith("LOG")).Take(4));
}

static string Dernieres(string sortie)
    => string.Join(" / ", sortie.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).TakeLast(3));

static Exception? Essayer(Action action)
{
    try { action(); return null; }
    catch (InvalidOperationException e) { return e; }
}
