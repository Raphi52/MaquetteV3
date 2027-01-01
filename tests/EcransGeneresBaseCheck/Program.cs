using System.IO;
using System.Net;
using System.Net.Http;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using RigV3.Bancs;
using RigV3.Base;
using RigV3.Contrats.EcransGeneres;
using RigV3.Contrats.Socle;
using RigV3.Serveur;
using RigV3.Serveur.Socle.EcransGeneres;
using RigV3.Serveur.Socle.EcransMain;
using RigV3.Serveur.Socle.Editions;
using RigV3.Serveur.Socle.Greffes;
using RigV3Desktop.Pont;
using RigV3Desktop.Pont.EcransGeneres;

// Banc des ECRANS GENERES BRANCHES SUR LA BASE (plan « ecrans retrouves branches sur la base », lot 1, 24/11/2026).
// Ce que la compilation ne dit pas, et que ce banc verifie sur des bases jetables :
//   1. les LECTEURS (Serveur/Socle/EcransGeneres/) sur des lignes controlees : les filtres de l'ancien RIG (chaque
//      refus a son jumeau accepte), la regle d'etat, l'ordre, le plafond et le total ;
//   2. la ROUTE par le vrai serveur en memoire : agent admis dans le greffe, 401 / 404 / 503 sans repli, procedure
//      sans lecteur = Branchee faux ;
//   3. le PONT (Pont/EcranGenere.cs) contre ce serveur : vraies lignes, exemples sans serveur ou sans greffe, ecran
//      procedure branchee sans ligne, motif d'une panne ; et, apres les jeux (3b), les depots et les radiations d'office en « base » ;
//   4. TOUT lecteur trouve (ceux des lots suivants compris) contre le DESCRIPTEUR de sa procedure : groupes et etats
//      au mot pres ; pour une Saisie (seule forme a etapes), rangs de marches et regle des etapes (AFaire aucune
//      marche, EnCours au moins une, Validee toutes les obligatoires) ; et au moins une ligne sur le banc.
//
// BRANCHER UN ECRAN DE PLUS (lots suivants) : son lecteur (un fichier, mode d'emploi en tete de LecteurEcran.cs), et
// dans tests/EcransGeneresBaseCheck/Jeux/ deux fichiers neufs, aucune ligne de ce Program.cs a modifier :
//   - <PROCEDURE>.sql : ses lignes controlees. Le banc joue chaque jeu sur la base du greffe, avec le parametre
//     @aujourdhui (la date du jour du banc). Un jeu cree ses tables v2.* s'il les trouve absentes
//     (IF OBJECT_ID(N'v2.X') IS NULL CREATE TABLE ...) et leur ajoute les colonnes qui lui manquent
//     (IF COL_LENGTH('v2.X', 'COL') IS NULL ALTER TABLE ...) : les types sont ceux de RIG_DEV, cites. Identifiants
//     de dossier, d'entreprise et d'action : a partir de 100000 x le rang du lot, pour ne pas croiser un autre jeu ;
//   - <PROCEDURE>.attendu : les lignes que le lecteur doit rendre, DANS L'ORDRE, une par ligne, au format
//     « Nom | Precisions | Groupe | Etat | [faites] » (celui des ECHEC de ce banc). Une date relative au jour du banc
//     s'ecrit {J-5}, {M-16} ou {A+1} (jours, mois, annees), le premier ou le dernier jour d'un mois {D-1}, {F-1} ; les
//     lignes vides et celles qui commencent par # sont ignorees : y dire pourquoi chaque refus est refuse. Chaque refus a
//     son jumeau accepte (meme borne, autre cote). Les CELLULES d'une ligne (LigneLue.Valeurs, Referentiel et Etat) se
//     controlent en ajoutant « | valeurs: a ; b ; c » a la ligne attendue ; sans ce champ, elles ne sont pas comparees. Ce que l'agent
//     doit corriger sur la ligne (LigneLue.Erreur, la ligne rouge ; lot 1 du plan-0b5d53ce) : « | erreur: <message> » en fin de ligne,
//     « | erreur: aucune » pour une ligne sans erreur (son jumeau) ; sans ce champ, il n'est pas compare.
//     Un ecran que RIG v2 ouvre sur sa recherche, sans liste, a un .attendu sans ligne (le refus) et un .recherches (le jumeau).
// Puis la section 4 controle tout lecteur contre son descripteur (sur les lignes de ses recherches s'il s'ouvre vide).
//
// LE SOCLE FONCTIONNEL (plan « RIG v3 100 % fonctionnel », lot 2, 26/11/2026) : la recherche, la fiche et les GESTES. Le
// banc trouve aussi les ECRIVAINS (EcrivainEcran.cs) et les joue par la route POST, au nom de l'agent du banc :
//   5. le socle : la garde d'ecriture (v2.*, rec.*, commun.* et ref.* seulement), la route des gestes (401, 404, sans ecrivain =
//      Demonstration), le pont (geste, fiche, recherche) ;
//   6. pour BRANCHER LES GESTES D'UN ECRAN, a cote de ses jeux de lecture, deux fichiers neufs (aucune ligne d'ici) :
//      - <PROCEDURE>.gestes (obligatoire pour tout ecrivain) : des BLOCS separes par une ligne « --- », joues dans l'ordre,
//        APRES tous les .sql et .attendu. Dans un bloc (# et lignes vides ignores) :
//          geste: <TypeGeste> [<nom du geste>]      Enregistrer, Creer, Ajouter, Modifier, Supprimer, Agir Relancer...
//          ids: <id>,<id>                           les LigneLue.Id vises (vide pour Creer / Ajouter) ; « {LIGNE n} » : l'Id de la n-ieme
//                                                   ligne lue juste avant le geste (lot 24 : une demande au Tresor datee a la seconde)
//          valeur: <cle> = <valeur>                 une par valeur saisie ; cle « Section › Libelle » ou colonne
//                                                   (lot 3 du plan-0b5d53ce) : repetee pour une meme cle, ses lignes forment une valeur de
//                                                   plusieurs lignes (une zone de texte), jointes par une fin de ligne
//          resultat: fait | refuse | sans-ecrivain | verifie   (verifie : un « Vérifier » dont les controles passent, rien d'ecrit)
//          message: <texte exact>                   ce que l'ecran affichera (le message de RIG v2 pour un refus)
//          contient: <morceau>                      facultatif, repetable : un morceau que le message porte (un message qui cite un
//                                                   numero de demande date du jour ne se fige pas ; lot 10 du plan-0b5d53ce)
//          erreur: <cle> = <message>                facultatif, repetable (lot 1 du plan-0b5d53ce) : un champ que le refus met en
//          erreur: ligne <id> = <message>             rouge (ResultatGeste.Erreurs, cle « Section › Libelle »), ou une ligne cochee ;
//                                                   presentes, elles sont TOUTES comparees, dans l'ordre
//          verifier: oui                            facultatif : le geste est un « Vérifier » (GesteEcran.Verifier) -- les controles
//                                                   de l'ecrivain, rien d'ecrit (verifie comme un refus : lignes et journal inchanges)
//          proposition: <cle> = <ligne>             facultatif, repetable (lot 3 du plan-0b5d53ce) : ce qu'un « Vérifier » pose dans le
//                                                   champ <cle> (ResultatGeste.Propositions), une ligne de sa valeur par entree ; presentes,
//                                                   TOUTES les propositions rendues sont comparees (cles et lignes, dans l'ordre) ;
//                                                   « proposition: aucune » (lot 25) : le refus ne doit rien proposer (son jumeau)
//          ouvre: <code> = <groupe> › <id> › <nom>  facultatif (lot 19 du plan-0b5d53ce) : l'ecran que le geste fait ouvrir et sa fiche
//                                                   (ResultatGeste.Ouvrir, « Envoyer au VGED ») ; absent, le geste n'en ouvre AUCUN
//          lignes:                                  facultatif (fait) : puis TOUTES les lignes relues, format .attendu
//          fiche: <id>                              facultatif : puis des « Section › Libelle = valeur » que la fiche relue porte ;
//                                                   la ligne n d'une sous-liste (Tableau) : « Section › Libelle › n = cellule | cellule »
//          controle: <SELECT d'une valeur> => <attendu>   facultatif : ce que RIG v2 ecrit en plus (dates, etats...)
//          fichier: <nom>                           facultatif (fait) : le fichier que le geste rend pour le poste (ResultatGeste.
//                                                   Fichier, un export de RIG v2), puis ses lignes non vides, sans les blancs de fin
//                                                   (lot 16 du plan-f4fb097f : « exportListeExcel_<type>.sql » des Listes Excel) ;
//                                                   un classeur .xlsx (Fichier.EnBase64, lot 21 : l'Export Excel) : ses lignes
//                                                   relues dans le zip, format en tete de ClasseurLu.cs
//          reglage: <CODE> = <valeur>               facultatif, repetable (lot 5 du plan-0b5d53ce) : le reglage du greffe
//                                                   (soc.Reglage, cree par le .sql du jeu) pose avant le geste et garde ensuite
//          agent: <compte Windows>                  facultatif : le bloc est joue au nom de ce compte (cree par le .sql du jeu,
//                                                   admis dans le greffe) au lieu de l'agent du banc -- un geste que la V2 reserve a
//                                                   un utilisateur Amitel
//        Un refus est verifie SANS ECRITURE : lignes relues identiques, journal des gestes inchange. Un geste fait ajoute au
//        moins une ligne au journal des gestes. Chaque refus a son jumeau accepte, dit en commentaire ;
//      - <PROCEDURE>.recherches (pour un lecteur qui cherche, IRechercheEcran) : des blocs « texte: », « critere: <Libelle> =
//        <valeur> » (repetable), puis « lignes: » et les lignes attendues, format .attendu (aucune : la recherche ne rend rien).
//        Jouees apres les .attendu, avant les .gestes ;
//   7. section 4 : tout ecrivain a un descripteur, un jeu .gestes, et des types de geste de sa forme ; tout lecteur qui
//      cherche declare des criteres du descripteur (ses Criteres, ou les Parametres d'une Audience : la date, la chambre
//      que l'ecran envoie) ; toute fiche lue (les trois premieres lignes qui portent un Id) a des sections et des champs du
//      descripteur (ses Sections, ou son Resultat pour une Operation), et n'a de champ modifiable que si la procedure a un
//      ecrivain qui l'enregistre (Enregistrer pour une Fiche, Modifier pour un Referentiel, dont la grille saisit les
//      colonnes de meme libelle).
//
// Il lui faut le SQL Server de developpement : « docker compose up -d » a la racine du depot.

var racine = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "../../../../../"));
var echecs = new List<string>();
void Exiger(bool ok, string quoi)
{
    Console.WriteLine((ok ? "OK   " : "ECHEC") + " : " + quoi);
    if (!ok) echecs.Add(quoi);
}
var jour = DateTime.Today;
string D(DateTime d) => FormeLigne.Date(d);

// ============================================================ 0. LES BASES, LE GREFFE, L'AGENT

await using var commune = await BaseJetable.CreerAsync("EcrGenCommune");
await using var greffe = await BaseJetable.CreerAsync("EcrGenGreffe");
await Migrateur.AppliquerAsync(commune.Connexion, Path.Combine(racine, "Base", "migrations"));
await Migrateur.AppliquerAsync(greffe.Connexion, Path.Combine(racine, "Base", "migrations"));
const string Greffe = "9201", GreffeMuet = "9203", GreffeAbsent = "9299", Agent = "banc.ecrans";
// La fin de ligne d'un fichier que RIG v2 ecrit sur le poste (StreamWriter.WriteLine sous Windows) : « fichier: » des .gestes (6).
const string Fdl = "\r\n";

async Task Executer(string connexion, string sql, params (string Nom, object? Valeur)[] p)
{
    await using var cn = new SqlConnection(connexion);
    await cn.OpenAsync();
    // Un jeu se compile en entier avant sa premiere ligne : 30 secondes ne suffisent pas toujours quand d'autres bancs jouent sur le meme serveur (PROC_MB1.sql).
    await using var cmd = new SqlCommand(sql, cn) { CommandTimeout = 180 };
    foreach (var (nom, valeur) in p) cmd.Parameters.AddWithValue(nom, valeur ?? DBNull.Value);
    await cmd.ExecuteNonQueryAsync();
}
Task Sql(string sql, params (string Nom, object? Valeur)[] p) => Executer(greffe.Connexion, sql, p);

// Les listes de codes que la base exige (cles etrangeres), avant la premiere ligne qui les porte.
await Sql(File.ReadAllText(Path.Combine(racine, "tests", "EcransGeneresBaseCheck", "ListesDeCodes.sql")));
// Les jeux posent leurs lignes dans l'ordre qui les arrange : les cles du registre sont suspendues jusqu'au dernier, puis relues (LiensDuJeu, plus bas).
await LiensDuJeu.SuspendreAsync(greffe.Connexion);

await Sql("""
    INSERT INTO soc.Service (CodeGreffe, Abrege, Nom) VALUES (@g, 'ECR', N'Ecrans generes');
    INSERT INTO soc.Role (Nom, Libelle) VALUES ('BANC', 'Banc EcransGeneresBase');
    INSERT INTO soc.Compte (CompteWindows, Nom, Prenom, Abrege, Civilite, CodeGreffe, IdService, Desactive)
    SELECT @a, 'BANC', 'Ecrans', 'BANCECR', 'M.', @g, Id, 0 FROM soc.Service;
    INSERT INTO soc.CompteRole (IdCompte, Role) SELECT Id, 'BANC' FROM soc.Compte;
    """, ("@g", Greffe), ("@a", Agent));
var serveurBancs = new SqlConnectionStringBuilder(BaseJetable.ServeurDesBancs());
var authentification = new SqlConnectionStringBuilder(serveurBancs.ConnectionString);
authentification.Remove("Data Source");   // le serveur et la base viennent du catalogue
foreach (var (code, nomBase) in new[] { (Greffe, greffe.Nom), (GreffeMuet, $"{BaseJetable.Prefixe}inexistante_{Guid.NewGuid():N}") })
    await Executer(commune.Connexion,
        "INSERT INTO soc.Greffe (CodeGreffe, Nom, Serveur, BaseV2, BaseV3, EstBeta, EstOutreMer, Fuseau, ModifiePar, ModifieLe) " +
        "VALUES (@c, @n, @s, @v2, @v3, 0, 0, 'Romance Standard Time', 'banc', SYSDATETIME());",
        ("@c", code), ("@n", $"Greffe {code} du banc"), ("@s", serveurBancs.DataSource), ("@v2", "RIG_BANC_" + code), ("@v3", nomBase));

// Les tables V2 lues par les deux premiers lecteurs : les colonnes qu'ils lisent, aux types de RIG_DEV
// (INFORMATION_SCHEMA.COLUMNS de SQL-DEV\DEV, lu le 24/11/2026). DOSSIER_RCS, ENTREPRISE et ACTION_RCS sont les
// fiches rec.* des migrations (Serveur/Recopie/FichesV3.cs).
await Sql("""
    CREATE TABLE v2.DEMAT_DCA (DMTDCA_ID_DMTDCA int NOT NULL PRIMARY KEY, DMTDCA_ID_DMND int NULL, DMTDCA_ORIGINE varchar(10) NOT NULL,
                               DMTDCA_CONFIDENTIALITE bit NULL, DMTDCA_RESULTAT_CONFI bit NULL, DMTDCA_PRESENTATION_SIMPLIFIEE bit NULL, DMTDCA_XML nvarchar(max) NULL, DMTDCA_XML_PAIEMENT nvarchar(max) NULL,
        DMTDCA_EXERCICE_MILLESIME varchar(4) NULL, DMTDCA_DATE_CLOTURE datetime NULL);
    """);

// Un dossier du registre et son entreprise (meme identifiant), un numero de gestion « 2001B000nn ».
async Task Dossier(int id, string nom, string? siren = null, string typeRcs = "B1", bool provisoirementSans = false,
                   DateTime? radiation = null, string? pc = null, DateTime? cessation = null, DateTime? maj = null)
    => await Sql("""
        SET IDENTITY_INSERT rcs.Personne ON;
        INSERT INTO rcs.Personne (Id, Nature) VALUES (@id, 'Morale');
        SET IDENTITY_INSERT rcs.Personne OFF;
        SET IDENTITY_INSERT rcs.Identite ON;
        INSERT INTO rcs.Identite (IdPersonne, Id, SirenDeclare, Civilite, Denomination) VALUES (@id, @id, @siren, NULL, @nom);
        SET IDENTITY_INSERT rcs.Identite OFF;
        SET IDENTITY_INSERT rcs.Dossier ON;
        INSERT INTO rcs.Dossier (Id, IdIdentite, TypeRcs, NumeroGestion, Siren, DateImmatriculation, MotifImmatriculation, EstSansActivite, ModifieLe, EtatDossier, EstSirenProvisoire, EstAccre, EstAutoEntrepreneur, EstEirl, EstAutoEntrepreneurRegularise, DateCessation, DateRadiation, ProcedureCollective)
        VALUES (@id, @id, @type, @gestion, @siren, '20010101', 'C', @sans, @maj, '1', 0, 0, 0, 0, 0, @cess, @rad, @pc);
        SET IDENTITY_INSERT rcs.Dossier OFF;
        """, ("@id", id), ("@nom", nom), ("@siren", siren), ("@type", typeRcs), ("@gestion", $"2001B{id:00000}"), ("@sans", provisoirementSans),
        ("@maj", maj ?? jour.AddYears(-5)), ("@cess", cessation), ("@rad", radiation), ("@pc", pc));
async Task Action(int id, int dossier, int? depot = null)
    => await Sql("""
        SET IDENTITY_INSERT rcs.Action ON;
        INSERT INTO rcs.Action (Id, IdDossier, IdDepot, CodeProcessus, EtatAction)
        VALUES (@id, @d, @p, 'BANC', '2');
        SET IDENTITY_INSERT rcs.Action OFF;
        """, ("@id", id), ("@d", dossier), ("@p", depot));
async Task Demande(int id, string code, string etat, int? dossier, DateTime? creee, DateTime? validee = null, int? action = null)
    => await Sql("INSERT INTO jeu.Demande (Id, IdDossier, IdAction, NumeroDemande, Etat, CodeFonction, CreeLe, ValideeLe) VALUES (@id, @d, @a, @n, @e, @c, @cr, @va);",
        ("@id", id), ("@d", dossier), ("@a", action), ("@n", $"26{id:000000000}"), ("@e", etat), ("@c", code), ("@cr", creee), ("@va", validee));
async Task Pm(int dossier, DateTime? expiration = null, DateTime? formaliteDissolution = null, DateTime? proroDissolution = null)
    => await Sql("INSERT INTO jeu.InscritMoral (IdDossier, DateExpiration, DateFormaliteDissolution, DateFinProrogation) VALUES (@d, @e, @f, @p);",
        ("@d", dossier), ("@e", expiration), ("@f", formaliteDissolution), ("@p", proroDissolution));
var numeroRelance = 0;
async Task Relance(int dossier, string nature, DateTime relance, DateTime? limite, string etatDiligence = "1", string etatRelance = "2", short ordre = 1)
{
    var n = ++numeroRelance;
    await Action(9000 + n, dossier);
    // rcs.Relance.TypeRelance est obligatoire (NOT NULL en V2, RELANCE_RCS.sql) : « S », la relance simple que les ecrans ecrivent.
    await Sql("SET IDENTITY_INSERT rcs.Diligence ON; INSERT INTO rcs.Diligence (Id, IdActionRcs, NatureDiligence, EtatDiligence, EtatRelance) VALUES (@n, @a, @nat, @ed, @er); SET IDENTITY_INSERT rcs.Diligence OFF; " +
              "SET IDENTITY_INSERT rcs.Relance ON; INSERT INTO rcs.Relance (Id, IdDiligence, NumeroOrdre, DateRelance, DateLimite, TypeRelance) VALUES (@n, @n, @o, @r, @l, 'S'); SET IDENTITY_INSERT rcs.Relance OFF;",
        ("@n", n), ("@a", 9000 + n), ("@nat", nature), ("@ed", etatDiligence), ("@er", etatRelance), ("@o", ordre), ("@r", relance), ("@l", limite));
}

var lecteurs = LecteursEcrans.Decouvrir(typeof(ServeurRig).Assembly);
async Task<LignesLues> Lire(string procedure, int plafond = 200, DateTime? aujourdhui = null)
{
    await using var cn = new SqlConnection(greffe.Connexion);
    await cn.OpenAsync();
    return await lecteurs.ParProcedure[procedure].LireAsync(cn, aujourdhui ?? jour, plafond, CancellationToken.None);
}
string Texte(LigneLue l) => Blocs.Texte(l.Nom, l.Precisions, l.Groupe, l.Etat, l.Faites);
// Une date relative au jour du banc ({J-5}, {M-16}, {A+1} : jours, mois, annees), dans une ligne attendue d'un .attendu ou
// d'un bloc « lignes: » d'un .gestes (lot 8 : une relance relue porte sa date et sa date limite).
// fix-ok: lu le 26/11/2026 (lot 8) -- les lignes « lignes: » d'un .gestes etaient comparees brutes (Comparer(apres,
// bloc.Lignes)), sans le remplacement {J-n} que seuls les .attendu recevaient : une ligne datee ne pouvait pas y etre ecrite.
// fix-ok: mesure le 26/11/2026 (lot 8, PROC_IPSUIVI.recherches) -- meme defaut pour les lignes d'un .recherches (bloc et route) :
// une IP trouvee par son numero porte les dates de ses actes ; elles recoivent maintenant le meme remplacement.
// {D-1} / {F-1} : le premier / le dernier jour du mois M-1 (lot 9 : la periode par defaut de RIG v2, « le mois precedent
// complet », PROC_STATCA OPE_RECHERCHE.cs:37-58, ne s'ecrivait pas en jours relatifs, qui changent avec le jour du mois).
string Dates(string ligne) => Blocs.Dates(ligne, jour);   // tests/EcransGeneresBaseCheck/Blocs.cs, partage avec ParcoursCompletCheck

// Une ligne attendue qui finit par « | valeurs: a ; b » compare AUSSI les cellules de la ligne lue (LigneLue.Valeurs) :
// lot 9 -- les chiffres d'un Etat (PROC_STATCA) sont dans ses cellules, que Texte ne montre pas ; sans ce champ, rien ne change.
// fix-ok: mesure le 27/11/2026 (lot 9) -- Texte (plus haut) ne porte pas les cellules : aucun jeu ne pouvait voir un chiffre faux
// d'un Etat. Le stock de PROC_STATCA fausse expres (B + C - D) sort ROUGE au bloc 1 de PROC_STATCA.recherches, qui compare ses
// « valeurs: », puis vert une fois le calcul remis. Trois
// retouches de ce fichier pour une seule cause : l'en-tete (format), Dates ({D-1}/{F-1}), et la route des recherches (sans « valeurs: »).
const string ChampValeurs = " | valeurs: ";
// « | erreur: <message> » (lot 1 du plan-0b5d53ce) : ce que l'agent doit corriger sur la ligne (LigneLue.Erreur), apres les cellules.
const string ChampErreur = " | erreur: ";
void Comparer(IReadOnlyList<LigneLue> lues, string[] attendues, string quoi)
{
    var obtenues = lues.Select((l, k) => (k < attendues.Length && attendues[k].Contains(ChampValeurs) ? Texte(l) + ChampValeurs + string.Join(" ; ", l.Valeurs) : Texte(l))
        + (k < attendues.Length && attendues[k].Contains(ChampErreur) ? ChampErreur + (l.Erreur ?? "aucune") : "")).ToArray();
    var ok = obtenues.SequenceEqual(attendues);
    Exiger(ok, quoi);
    if (!ok)
    {
        Console.WriteLine("      attendu :"); foreach (var a in attendues) Console.WriteLine("        " + a);
        Console.WriteLine("      obtenu  :"); foreach (var o in obtenues) Console.WriteLine("        " + o);
    }
}

// ============================================================ 1a. COMPTES ANNUELS (PROC_DCA)

Exiger(lecteurs.ParProcedure.ContainsKey("PROC_DCA") && lecteurs.ParProcedure.ContainsKey("PROC_VJUD"),
    $"les lecteurs sont trouves par reflexion, sans liste : {string.Join(", ", lecteurs.ParProcedure.Keys.Order())}");

await Dossier(1, "ALPHA BANC SARL", "412000001");
await Dossier(2, "BETA BANC SAS", "412000002");
await Dossier(3, "GAMMA BANC SARL", "412000003");
await Dossier(4, "DELTA BANC SAS", "412000004");
await Dossier(5, "EPSILON BANC SARL", null);          // sans SIREN : le numero de gestion le nomme
await Dossier(6, "ZETA BANC SAS", "412000006");
await Dossier(9, "IOTA BANC SARL", "412000009");
await Sql("""
    SET IDENTITY_INSERT rcs.Exercice ON;
    INSERT INTO rcs.Exercice (Id, DateCloture, IdDossier, Ordre, TypeExercice, EtatDca) VALUES (703, '20241231', 3, 1, '2', '00');
    SET IDENTITY_INSERT rcs.Exercice OFF;
    SET IDENTITY_INSERT rcs.Depot ON;
    INSERT INTO rcs.Depot (Id, IdExercice, NumeroDepot, DateDepot, CategorieDepot) VALUES (603, 703, 'D603', '20260101', 'A');
    SET IDENTITY_INSERT rcs.Depot OFF;
    """);
await Action(503, 3, depot: 603);
await Demande(101, "DCA", "Q", 1, jour.AddDays(-2));                                   // a faire
await Demande(110, "DCA", "A", null, jour.AddDays(-1));                                // arrivee, sans dossier
await Demande(102, "DCA", "I", 2, jour.AddDays(-5));                                   // interrompue
await Demande(109, "DCA", "S", 9, jour.AddDays(-6));                                   // code hors ETAT_DEMANDE (vu sur RIG_DEV)
await Demande(105, "DCADEMAT", "N", 5, jour.AddDays(-15), jour.AddDays(-12));          // reclamation
await Demande(103, "DCA", "V", 3, jour.AddDays(-30), jour.AddDays(-20), action: 503);  // valide, exercice par le depot
await Demande(104, "DCADEMAT", "V", 4, jour.AddDays(-10), jour.AddDays(-8));           // valide, flux INPI
await Demande(106, "DCA", "O", 6, jour.AddDays(-40));                                  // refus
await Demande(107, "DCA", "X", 1, jour.AddDays(-1));                                   // supprimee : pas de ligne
await Demande(108, "ROF", "Q", 1, jour.AddDays(-1));                                   // autre procedure : pas de ligne
await Sql("INSERT INTO v2.DEMAT_DCA (DMTDCA_ID_DMTDCA, DMTDCA_ID_DMND, DMTDCA_ORIGINE, DMTDCA_EXERCICE_MILLESIME, DMTDCA_DATE_CLOTURE) VALUES (1, 104, 'INPI_DCA', '2025', '20251231'), (2, 105, 'CREFO_DCA', '2025', NULL);");

const string Guichet = "Guichet", Demat = "Dématérialisé (INPI, CREFO)";
var dca = await Lire("PROC_DCA");
Comparer(dca.Lignes,
[
    $"Demande n° 26000000110 | reçu le {D(jour.AddDays(-1))} | {Guichet} | AFaire | []",
    $"ALPHA BANC SARL · SIREN 412 000 001 | reçu le {D(jour.AddDays(-2))} | {Guichet} | AFaire | []",
    $"BETA BANC SAS · SIREN 412 000 002 | reçu le {D(jour.AddDays(-5))} | {Guichet} | EnCours | [0]",
    $"IOTA BANC SARL · SIREN 412 000 009 | reçu le {D(jour.AddDays(-6))} · état « S » de l'ancien RIG | {Guichet} | EnCours | [0]",
    $"EPSILON BANC SARL · 2001 B 00005 | Flux CREFO · Exercice 2025 · réclamation du {D(jour.AddDays(-12))} | {Demat} | EnAttente | [0,1,4]",
    $"DELTA BANC SAS · SIREN 412 000 004 | Flux INPI · Exercice 2025 clos le 31/12/2025 · déposé le {D(jour.AddDays(-8))} | {Demat} | Validee | [0,1,2,3]",
    $"GAMMA BANC SARL · SIREN 412 000 003 | Exercice clos le 31/12/2024 · déposé le {D(jour.AddDays(-20))} | {Guichet} | Validee | [0,1,3]",
    $"ZETA BANC SAS · SIREN 412 000 006 | refusé le {D(jour.AddDays(-40))} | {Guichet} | Rejetee | [0,1,4]",
], "PROC_DCA : demandes DCA et DCADEMAT, etat par Etat, a faire d'abord puis commence, reclamation, clos ; " +
   "supprimee (X) et autre procedure ecartees ; exercice par le depot (guichet) ou le flux (dematerialise)");
Exiger(dca.Total == 8, $"PROC_DCA : total = 8 lignes de la base ({dca.Total})");
var dcaPlafond = await Lire("PROC_DCA", plafond: 3);
Exiger(dcaPlafond.Lignes.Count == 3 && dcaPlafond.Total == 8 && dcaPlafond.Lignes[0].Nom.StartsWith("Demande n°"),
    $"PROC_DCA : plafond 3 -> les 3 premieres lignes, total 8 garde ({dcaPlafond.Lignes.Count} lignes, total {dcaPlafond.Total})");

// ============================================================ 1b. LES DOSSIERS DES SURVEILLANCES DU REGISTRE
// Les dossiers que « Radiations d'office » (PROC_ROFSURVEILLANCES) surveillait. L'ecran est retire de la V3 le 03/12/2026, mais ses
// dossiers restent dans la base du banc : d'autres ecrans les lisent (« Diligences RCS », PROC_MDIL.attendu, leurs relances).

// S123-124 : terme passe de 15 mois, sans MOTER diffusable, non radie, sans procedure collective.
await Dossier(11, "BANC ROF 11"); await Pm(11, expiration: jour.AddMonths(-16));                       // retenu
await Dossier(12, "BANC ROF 12"); await Pm(12, expiration: jour.AddMonths(-14));                       // 14 mois : pas encore
await Dossier(13, "BANC ROF 13"); await Pm(13, expiration: jour.AddMonths(-20));
await Sql("INSERT INTO rcs.Mention (IdDossier, TypeMention, EstDiffusable, Ordre) VALUES (13, 'MOTER', 1, 1), (14, 'MOTER', 0, 1);");
await Dossier(14, "BANC ROF 14"); await Pm(14, expiration: jour.AddMonths(-20));                       // MOTER non diffusable : retenu
await Dossier(15, "BANC ROF 15", radiation: jour.AddMonths(-1)); await Pm(15, expiration: jour.AddMonths(-20));
await Dossier(16, "BANC ROF 16"); await Pm(16, expiration: jour.AddMonths(-20)); await Demande(116, "ROF", "Q", 16, jour.AddDays(-3));
await Dossier(17, "BANC ROF 17"); await Pm(17, expiration: jour.AddMonths(-20)); await Demande(117, "ROF", "V", 17, jour.AddDays(-2), jour.AddDays(-2));
await Dossier(18, "BANC ROF 18"); await Pm(18, expiration: jour.AddMonths(-20)); await Demande(118, "ROF", "X", 18, jour.AddDays(-2));
await Sql("""
    INSERT INTO jeu.MotifClotureV2 (R_CODECLOTUR_VALEUR, R_CODECLOTUR_SURVEILLANCE_RCS) VALUES ('CLNO', 0), ('CLOK', 1);
    INSERT INTO jeu.ProcedureCollectiveV2 (PRCLL_ID_DSRCS, PRCLL_CODE_SOLUTION, PRCLL_CODE_CLOTURE) VALUES (19, NULL, 'CLNO'), (20, NULL, 'CLOK'), (22, NULL, NULL);
    """);
await Dossier(19, "BANC ROF 19"); await Pm(19, expiration: jour.AddMonths(-20));                       // cloture qui exclut
await Dossier(20, "BANC ROF 20"); await Pm(20, expiration: jour.AddMonths(-20));                       // cloture qui laisse surveiller : retenu
await Dossier(21, "BANC ROF 21", pc: "RJ"); await Pm(21, expiration: jour.AddMonths(-20));            // DSSRC_PROCEDURE_PC
await Dossier(22, "BANC ROF 22"); await Pm(22, expiration: jour.AddMonths(-20));                       // procedure sans code : exclut
// S123-131 : dissous depuis plus de 3 ans (ou fin de prorogation de plus de 3 ans).
await Dossier(31, "BANC ROF 31"); await Pm(31, formaliteDissolution: jour.AddYears(-4)); await Action(1031, 31);
await Dossier(32, "BANC ROF 32"); await Pm(32, formaliteDissolution: jour.AddYears(-4)); await Relance(32, "S123-131", jour.AddDays(-20), jour.AddDays(10));
await Dossier(33, "BANC ROF 33"); await Pm(33, formaliteDissolution: jour.AddYears(-2)); await Action(1033, 33);
await Dossier(34, "BANC ROF 34", typeRcs: "A2"); await Pm(34, formaliteDissolution: jour.AddYears(-4)); await Action(1034, 34);
await Dossier(35, "BANC ROF 35"); await Pm(35, formaliteDissolution: jour.AddYears(-4)); await Relance(35, "S123-131", jour.AddDays(-60), jour.AddDays(-5));
await Dossier(36, "BANC ROF 36"); await Pm(36, formaliteDissolution: jour.AddYears(-10), proroDissolution: jour.AddYears(-2)); await Action(1036, 36);
await Dossier(37, "BANC ROF 37"); await Pm(37, formaliteDissolution: jour.AddYears(-1), proroDissolution: jour.AddYears(-4)); await Action(1037, 37);
// SSAC2A : provisoirement sans activite, ni cessation ni dissolution, premiere relance expiree.
await Dossier(41, "BANC ROF 41", provisoirementSans: true, maj: jour.AddDays(-1)); await Pm(41); await Relance(41, "SSAC2A", jour.AddDays(-90), jour.AddDays(-10));
await Dossier(42, "BANC ROF 42", provisoirementSans: true); await Pm(42); await Relance(42, "SSAC2A", jour.AddDays(-30), jour.AddDays(5));
await Dossier(43, "BANC ROF 43"); await Pm(43); await Relance(43, "SSAC2A", jour.AddDays(-90), jour.AddDays(-10));
await Dossier(44, "BANC ROF 44", provisoirementSans: true); await Pm(44); await Relance(44, "SSAC2A", jour.AddDays(-90), jour.AddDays(-10), ordre: 2);
await Dossier(45, "BANC ROF 45", provisoirementSans: true, cessation: jour.AddYears(-1)); await Pm(45); await Relance(45, "SSAC2A", jour.AddDays(-90), jour.AddDays(-10));

// ============================================================ 2. LA ROUTE, PAR LE VRAI SERVEUR EN MEMOIRE

// La BASE DES ECHANGES (EDI_GREFFE) que « Afficher le détail de la commande » d'« Actes web non transmis » lit en lecture seule
// (EcrivainActesWebNonTransmis.cs, lot 6 du plan-0b5d53ce), reglee au serveur ci-dessous (Recopie:BaseEchanges, ModuleHistorique.cs) :
// FLUX_ENTRANT, les colonnes que le geste lit (Edi\DLL\EdiBase\EDIGREFFE\FLUX_ENTRANT.cs : FLUENT_FLUX varbinary(max) NULL), et la
// commande du flux 5001 de l'acte 200111 (PROC_ACTREJ_CMD_WEB.sql) au format que RIG v2 y range (CmdWebEdiEntrant.cs:108-121 :
// documentParIdentifiantCommande ; AmiSerialisation.SerializeObjetToString(this, false, true, true) : sans xsi/xsd, avec l'en-tete de
// version, indentee, UTF-8 sans BOM ; une ligne d'adresse vide comme XmlSerializer l'ecrit). Le flux 5005 (acte 200115) n'y est pas.
const string CommandeWebBanc = """
    <?xml version="1.0" encoding="utf-8"?>
    <documentParIdentifiantCommande>
      <identifiantCommande>
        <referenceCommande>CMD-BANC-5001</referenceCommande>
        <dateHeureCommande>2026-12-03T10:00:00</dateHeureCommande>
        <typeMedia>WEB</typeMedia>
      </identifiantCommande>
      <referenceClient>REF CLIENT</referenceClient>
      <identificationClient>CLIENT-BANC-42</identificationClient>
      <nbDocumentsParGreffe>1</nbDocumentsParGreffe>
      <nbDocumentsTotal>1</nbDocumentsTotal>
      <coordonneesLivraison>
        <adresseLigne1>Société Acheteuse</adresseLigne1>
        <adresseLigne2>12 rue des Dépôts</adresseLigne2>
        <adresseLigne3 />
        <codePostal>75001</codePostal>
        <bureauDistributeur>PARIS</bureauDistributeur>
        <codePays>FR</codePays>
        <adresseEmail>commande@exemple.fr</adresseEmail>
      </coordonneesLivraison>
    </documentParIdentifiantCommande>
    """;
await using var echanges = await BaseJetable.CreerAsync("EcrGenEchanges");
await Executer(echanges.Connexion, """
    CREATE TABLE dbo.FLUX_ENTRANT (FLUENT_ID_FLUENT int NOT NULL PRIMARY KEY, FLUENT_CODE_GREFFE char(4) NOT NULL, FLUENT_FLUX varbinary(max) NULL);
    INSERT INTO dbo.FLUX_ENTRANT (FLUENT_ID_FLUENT, FLUENT_CODE_GREFFE, FLUENT_FLUX) VALUES (5001, @g, @x);
    """, ("@g", Greffe), ("@x", new System.Text.UTF8Encoding(false).GetBytes(CommandeWebBanc)));

// Le flux 5002 de l'acte 200112 est, lui, une commande que la V3 a recue (edi.FluxEntrant) : « Annuler » l'annule et prepare le refus d'Infogreffe.
await Executer(commune.Connexion, """
    SET IDENTITY_INSERT edi.FluxEntrant ON;
    INSERT INTO edi.FluxEntrant (Id, CodeEdi, CodeGreffe, Etat, Flux, Type, Reference, CreeLe) VALUES (5002, 'CMD_WEB', @g, 1, @x, 'XML', 'CMD-BANC-5002', GETDATE());
    SET IDENTITY_INSERT edi.FluxEntrant OFF;
    """, ("@g", Greffe), ("@x", new System.Text.UTF8Encoding(false).GetBytes("<documentParIdentifiantCommande><identifiantCommande><referenceCommande>CMD-BANC-5002</referenceCommande><dateHeureCommande>2026-12-03T10:00:00</dateHeureCommande></identifiantCommande><document><identifiantSuiviCommande>SUIVI-5002</identifiantSuiviCommande></document></documentParIdentifiantCommande>")));

await using var app = ServeurRig.Construire(["--environment", "Development"], s =>
{
    foreach (var (cle, valeur) in new[] { ("CodeNumTransmission", "1"), ("TypeFichier", "RECOM"), ("Plateforme", "COWE"), ("Version", "1.0"), ("CodeDestinataire", "90010000"), (Greffe + ":CodeClient", "9001"), (Greffe + ":CodeAbonne", "9002"), (Greffe + ":CodeGreffeExtelia", Greffe) })
        s.Configuration["Echanges:Infogreffe:" + cle] = valeur;
    s.WebHost.UseTestServer();
    s.Logging.SetMinimumLevel(LogLevel.Warning);
    s.Configuration["ConnectionStrings:RigV3"] = commune.Connexion;
    s.Configuration[CatalogueGreffes.CleAuthentification] = authentification.ConnectionString;
    s.Configuration["Recopie:BaseEchanges"] = echanges.Connexion; // ModuleHistorique.ReglageEchanges (interne au serveur)
});
await app.StartAsync();
var http = app.GetTestClient();
http.DefaultRequestHeaders.Add(RoutesIdentite.EnTeteCompte, Agent);
var json = new JsonSerializerOptions(JsonSerializerDefaults.Web);

var parRoute = await http.GetFromJsonAsync<LignesEcran>(RoutesEcransGeneres.Pour(Greffe, "PROC_DCA"), json);
Exiger(parRoute is { Branchee: true, Total: 8, Plafond: 200 } && parRoute.Lignes.Select(Texte).SequenceEqual(dca.Lignes.Select(Texte)),
    $"route {RoutesEcransGeneres.Pour(Greffe, "PROC_DCA")} : les lignes du lecteur, Branchee, total et plafond ({parRoute?.Lignes.Length} lignes)");
var sansLecteur = await http.GetFromJsonAsync<LignesEcran>(RoutesEcransGeneres.Pour(Greffe, "PROC_SANS_LECTEUR"), json);
Exiger(sansLecteur is { Branchee: false, Total: 0 } && sansLecteur.Lignes.Length == 0,
    "route : une procedure sans lecteur rend 200 Branchee = faux, sans ligne (l'ecran garde ses exemples)");
var anonyme = app.GetTestClient();
var sansSession = await anonyme.GetAsync(RoutesEcransGeneres.Pour(Greffe, "PROC_DCA"));
Exiger(sansSession.StatusCode == HttpStatusCode.Unauthorized, $"route : sans session -> 401 ({(int)sansSession.StatusCode})");
var absent = await http.GetAsync(RoutesEcransGeneres.Pour(GreffeAbsent, "PROC_DCA"));
var muet = await http.GetAsync(RoutesEcransGeneres.Pour(GreffeMuet, "PROC_DCA"));
Exiger(absent.StatusCode == HttpStatusCode.NotFound && muet.StatusCode == HttpStatusCode.ServiceUnavailable,
    $"route : greffe absent du catalogue -> 404 ({(int)absent.StatusCode}), base muette -> 503 ({(int)muet.StatusCode}), sans repli");
Exiger(ServeurRig.Decouvrir(typeof(ServeurRig).Assembly).Any(m => m.GetType().Name == "ModuleEcransGeneres"),
    "le module des ecrans generes est trouve par reflexion, sans toucher Serveur/ServeurRig.cs");

// ============================================================ 3. LE PONT (Pont/EcranGenere.cs) CONTRE CE SERVEUR

Environment.SetEnvironmentVariable(ClientServeur.VariableCompte, Agent);
ClientServeur client;
try { client = new ClientServeur(new Uri("http://localhost/"), app.GetTestServer().CreateHandler()); }
finally { Environment.SetEnvironmentVariable(ClientServeur.VariableCompte, null); }
var descripteurDca = CatalogueGenere.Descripteur("PROC_DCA")!;
var nomsExemple = CatalogueGenere.Tous.SelectMany(d => d.Lignes).Select(l => l.Nom).ToHashSet();

var demo = await EcranGenere.LignesAsync(null, null, "PROC_DCA");
Exiger(demo.Mode == "exemple" && demo.Message is null && demo.Lignes.SequenceEqual(descripteurDca.Lignes) && demo.Exemples.SequenceEqual(descripteurDca.Groupes),
    "pont sans serveur : les lignes d'exemple du descripteur, tous ses groupes marques « exemple »");
var sansGreffe = await EcranGenere.LignesAsync(client, null, "PROC_DCA");
Exiger(sansGreffe.Mode == "exemple" && sansGreffe.Message?.Contains("Aucun greffe") == true,
    $"pont sans greffe ouvert : les exemples, et pourquoi ({sansGreffe.Message})");
var base_ = await EcranGenere.LignesAsync(client, Greffe, "PROC_DCA");
Exiger(base_.Mode == "base" && base_.Greffe == Greffe && base_.Exemples.Length == 0 && base_.Message is null
       && base_.Lignes.Select(l => l.Nom).SequenceEqual(dca.Lignes.Select(l => l.Nom)) && !base_.Lignes.Any(l => nomsExemple.Contains(l.Nom)),
    $"pont branche : les {base_.Lignes.Length} lignes de la base, aucun nom fictif d'un descripteur, aucun groupe en exemple");
// Une procedure BRANCHEE mais sans aucune ligne (la copie de dev n'en garde que 200 par table) ne passe pas en exemple : la
// vue la porte dans Vides, l'ecran le dit avec « Aucune ligne ». Serveur factice : DCA branche et vide.
using var videHandler = new RepondeurVide(descripteurDca.Code);
var clientVide = new ClientServeur(new Uri("http://localhost/"), videHandler);
var dcaVide = await EcranGenere.LignesAsync(clientVide, Greffe, descripteurDca.Code);
Exiger(dcaVide is { Mode: "base", Lignes.Length: 0, Exemples.Length: 0 } && dcaVide.Vides.SequenceEqual([descripteurDca.Titre]),
    $"pont, procedure branchee SANS ligne : « {descripteurDca.Titre} » est dans Vides, aucun exemple (mode {dcaVide.Mode}, vides : {string.Join(", ", dcaVide.Vides)})");
Exiger(base_.Vides.Length == 0, "pont : une procedure qui a des lignes n'est jamais dans Vides");
// Une liste COUPEE au plafond du serveur (la base a plus de lignes) : le pont en nomme les groupes dans Plafonnees, et
// FormeEtat refuse alors d'imprimer -- RIG v2 imprime le registre entier (OPE_RESULTATS.cs:65-73 ; lot 6 du plan-676a4b19).
using var plafondHandler = new RepondeurPlafond();
var coupee = await EcranGenere.LignesAsync(new ClientServeur(new Uri("http://localhost/"), plafondHandler), Greffe, "PROC_VJUD");
Exiger(coupee.Mode == "base" && coupee.Plafonnees.SequenceEqual(CatalogueGenere.Descripteur("PROC_VJUD")!.Groupes)
       && coupee.Message == "Les 1 premières lignes sur 1194.",
    $"pont, liste coupee au plafond : tous les groupes de la procedure dans Plafonnees, le message dit combien ({string.Join(", ", coupee.Plafonnees)} ; {coupee.Message})");
Exiger(base_.Plafonnees.Length == 0, "pont : une liste complete n'a aucun groupe coupe");
// Un lecteur qui plafonne CHAQUE groupe (LignesEcran.TotalParGroupe : les trois groupes de PROC_VJUD) : seul le groupe dont la
// base a plus de lignes est coupe -- un groupe complet reste imprimable a cote (controle final du lot 6, 26/11/2026).
using var parGroupeHandler = new RepondeurPlafond(new Dictionary<string, int>
    { ["Instance"] = 1194, ["Procédure collective"] = 1, ["Prévention"] = 0 });
var coupeeParGroupe = await EcranGenere.LignesAsync(new ClientServeur(new Uri("http://localhost/"), parGroupeHandler), Greffe, "PROC_VJUD");
Exiger(coupeeParGroupe.Mode == "base" && coupeeParGroupe.Plafonnees.SequenceEqual(["Instance"])
       && coupeeParGroupe.Message == "Instance : les 1 premières lignes sur 1194.",
    $"pont, plafond par groupe : seul le registre coupe est dans Plafonnees, le message le nomme ({string.Join(", ", coupeeParGroupe.Plafonnees)} ; {coupeeParGroupe.Message})");
var panne = await EcranGenere.LignesAsync(client, GreffeAbsent, "PROC_DCA");
Exiger(panne.Mode == "erreur" && panne.Lignes.SequenceEqual(descripteurDca.Lignes) && panne.Message?.Contains(GreffeAbsent) == true,
    $"pont, greffe absent (404) : les exemples restent, marques, avec le motif du serveur ({panne.Message})");

// ============================================================ 3b. LES JEUX DES LOTS SUIVANTS
// Un fichier par procedure (voir l'en-tete), joues APRES les sections 2 et 3 : leurs lignes ne doivent pas changer
// ce que la route et le pont lisent des lignes de PROC_DCA posees plus haut.
// La complétion d'un numéro de facture saisi court (frmRelFacImp, CmdCharger_Click, ModGeneral.bas m_AutoCreeNumFactu ; lot 21 du
// plan-0b5d53ce, 07/12/2026) : un calcul pur, sans base. Un numéro de 9 caractères ou plus, ou avec « / », reste tel quel.
foreach (var (saisie, attendu) in new[] { ("650", "26-000650"), ("26-650", "26-000650"), ("1-5;650", "21-000005;26-000650"),
                                          ("26FA123", "2026FA0000123"), ("26-000650", "26-000650"), ("F21/12", "F21/12") })
{
    var rendu = RigV3.Serveur.Socle.EcransGeneres.CompletionNumeroFacture.Completer(saisie, 2026);
    Exiger(rendu == attendu, $"complétion de la saisie « {saisie} » : « {attendu} » attendu (rendu « {rendu} »)");
}
// D'abord les tables des BASES COMMUNES de la V2 (schema commun, Base/migrations/REC-001_base-commune.sql ; lot 3 du plan
// « Copie de dev de RIG v3 enrichie ») : Jeux/Communs/<PROCEDURE>.sql, que plusieurs ecrans lisent par
// Serveur/Recopie/LectureCommune.cs. Ni .attendu ni lecteur exiges ici : ces lectures sont prouvees par tests/RepriseCommuneCheck
// sur ces memes fichiers ; l'ecran qui les montre ajoute ses <PROCEDURE>.sql (meme vide) et .attendu dans Jeux/, comme tout jeu.
foreach (var jeu in Directory.GetFiles(Path.Combine(racine, "tests", "EcransGeneresBaseCheck", "Jeux", "Communs"), "*.sql").Order(StringComparer.Ordinal))
{
    try { await Sql(File.ReadAllText(jeu), ("@aujourdhui", jour)); Exiger(true, $"jeu commun {Path.GetFileName(jeu)} joue"); }
    catch (SqlException e) { Exiger(false, $"jeu commun {Path.GetFileName(jeu)} : {e.Message}"); }
}
var jeux = Directory.Exists(Path.Combine(racine, "tests", "EcransGeneresBaseCheck", "Jeux"))
    ? Directory.GetFiles(Path.Combine(racine, "tests", "EcransGeneresBaseCheck", "Jeux"), "*.sql").Order(StringComparer.Ordinal).ToArray()
    : [];
// Jeux/Retires : les jeux des ecrans RETIRES de la V3 le 03/12/2026 (Pont/MenuAccueil.cs, Retires). Leur ecran n'est plus, mais
// leurs tables et leurs lignes restent celles de la base du banc : les jeux des ecrans gardes les lisent ou les modifient (tables
// creees par l'un, completees par l'autre). Ils sont joues A LEUR PLACE dans l'ordre des noms, comme avant, sans .attendu.
var retires = Path.Combine(racine, "tests", "EcransGeneresBaseCheck", "Jeux", "Retires");
var aJouer = jeux.Concat(Directory.Exists(retires) ? Directory.GetFiles(retires, "*.sql") : [])
    .OrderBy(Path.GetFileName, StringComparer.Ordinal).ToArray();
foreach (var jeu in aJouer)
{
    try { await Sql(File.ReadAllText(jeu), ("@aujourdhui", jour)); Exiger(true, $"jeu {Path.GetFileName(jeu)} joue"); }
    catch (SqlException e) { Exiger(false, $"jeu {Path.GetFileName(jeu)} : {e.Message}"); }
}
try { await LiensDuJeu.RetablirAsync(greffe.Connexion); Exiger(true, "les jeux tiennent les cles etrangeres du registre (schema rcs)"); }
catch (SqlException e)
{
    Exiger(false, $"une ligne des jeux contredit une cle etrangere du registre : {e.Message}");
    // SQL Server s'arrete a la premiere cle contredite : toutes sont nommees ici, chacune faisant tomber les jeux joues apres elle.
    await using var cn = new SqlConnection(greffe.Connexion);
    await cn.OpenAsync();
    await using var verifier = new SqlCommand("DBCC CHECKCONSTRAINTS WITH ALL_CONSTRAINTS", cn) { CommandTimeout = 0 };
    await using var r = await verifier.ExecuteReaderAsync();
    while (await r.ReadAsync())
        if (r[0].ToString() is { } t && (t.Contains("[rcs]", StringComparison.Ordinal) || t.Contains("[pcol]", StringComparison.Ordinal))) Console.WriteLine($"    {t} {r[1]} : {r[2]}");
}
// Les lignes attendues de chaque jeu (<PROCEDURE>.attendu), lues apres TOUS les jeux : un jeu ne doit pas faire entrer
// ses lignes dans l'ecran d'un autre. Un jeu sans .attendu, ou un .attendu sans lecteur, est une faute du lot.
foreach (var jeu in jeux)
{
    var code = Path.GetFileNameWithoutExtension(jeu);
    var fichier = Path.ChangeExtension(jeu, ".attendu");
    if (!File.Exists(fichier)) { Exiger(false, $"jeu {code} : {Path.GetFileName(fichier)} absent (les lignes que son lecteur doit rendre)"); continue; }
    if (!lecteurs.ParProcedure.ContainsKey(code)) { Exiger(false, $"jeu {code} : aucun lecteur pour cette procedure"); continue; }
    var attendues = Blocs.Fichier(fichier, jour)
        .Where(l => l.Trim() is { Length: > 0 } t && !t.StartsWith('#'))
        .Select(l => Dates(l.Trim()))
        .ToArray();
    // « Journée du jj-mm-aaaa » : dans l'ordre des dates du jour. {J-30} passe avant ou apres {D-1+5} selon le quantieme du mois.
    if (code == "PROC_FIGER_EXP")
        attendues = [.. attendues.OrderBy(l => DateTime.ParseExact(l.AsSpan("Journée du ".Length, 10), "dd-MM-yyyy", System.Globalization.CultureInfo.InvariantCulture))];
    // « # jour: 1999-12-31 » : le jour de cette lecture. Un ecran par periode (« cette annee ») verrait sinon les dates fixes des autres jeux, et changerait au 1er janvier.
    var lues = await Lire(code, aujourdhui: File.ReadLines(fichier).FirstOrDefault(l => l.StartsWith("# jour: ", StringComparison.Ordinal)) is { } l ? DateTime.Parse(l[8..], System.Globalization.CultureInfo.InvariantCulture) : null);
    Comparer(lues.Lignes, attendues, $"{code} : les lignes de {Path.GetFileName(fichier)}, dans l'ordre");
    Exiger(lues.Total == attendues.Length, $"{code} : total = {attendues.Length} lignes attendues ({lues.Total})");
}
// UN PLAFOND PAR GROUPE (LignesEcran.TotalParGroupe) : les lecteurs qui plafonnent chaque groupe a part (« Editions differees »,
// « Suivi dematerialisation ») rendent, au plafond 1, la premiere ligne de chaque groupe et le total de chacun. (Les exemples
// d'avant, « Registres judiciaires » et « Tables de reference », sont retires de la V3 le 03/12/2026.) « Modifier une instance » (PROC_MJUD)
// aussi depuis ses groupes par metier (plan-2e5c5f29, lot 1) : dans l'ordre de RIG v2, les referes masquaient les roles JC.
foreach (var code in new[] { "PROC_EDT_DIFF", "PROC_SDEMATJUD", "PROC_MJUD" })
{
    var complets = await Lire(code);
    var plafond1 = await Lire(code, plafond: 1);
    var parGroupe = complets.Lignes.GroupBy(l => l.Groupe).ToDictionary(g => g.Key, g => g.Count());
    Exiger(parGroupe.Count > 1
           && plafond1.Lignes.Select(Texte).SequenceEqual(complets.Lignes.GroupBy(l => l.Groupe).Select(g => Texte(g.First())))
           && plafond1.TotalParGroupe is { } totaux && parGroupe.All(p => totaux.GetValueOrDefault(p.Key) == p.Value),
        $"{code}, plafond 1 : la premiere ligne de chaque groupe et le total de chacun ({string.Join(", ", plafond1.Lignes.Select(l => l.Groupe))} ; " +
        $"totaux {string.Join(", ", plafond1.TotalParGroupe?.Select(x => $"{x.Key} {x.Value}") ?? [])})");
}

// Les depots au registre (DCA, DAS, DASBEN), lus APRES les jeux : leurs lecteurs lisent des
// colonnes que seuls leurs jeux ajoutent aux tables du banc.
// fix-ok: mesure le 25/11/2026 (lot 1, plan-f7ba4de2) et le 26/11/2026 (lot 5, plan-676a4b19) -- avant les jeux, ces lecteurs
// echouaient (SQL 207, colonne inconnue). Ils etaient lus par leurs ecrans reunis, retires le 02/12/2026.
var depots = new Dictionary<string, string>(StringComparer.Ordinal);
foreach (var code in new[] { "PROC_DCA", "PROC_DAS", "PROC_DASBEN" })
{
    var lues = (await Lire(code)).Lignes.Count;
    var vue = await EcranGenere.LignesAsync(client, Greffe, code);
    depots[code] = vue.Mode == "base" && vue.Exemples.Length == 0 && vue.Message is null && vue.Lignes.Length == lues
        ? "" : $"{code} : mode {vue.Mode}, {vue.Lignes.Length} lignes pour {lues} lues, exemples {string.Join(", ", vue.Exemples)}";
}
Exiger(depots.Values.All(d => d.Length == 0),
    "pont, depots au registre (DCA, DAS, DASBEN) : mode base, aucun exemple, chacun a les lignes de son lecteur"
    + string.Concat(depots.Values.Where(d => d.Length > 0).Select(d => " -- " + d)));

// ============================================================ 3c. LE SOCLE FONCTIONNEL : RECHERCHES, GESTES (en-tete, 5 et 6)

// La garde d'ecriture : seules v2.*, rec.*, commun.*, ref.* (REF-001, lot 4 du plan-ed72ac5b), rcs.* (lot 5) et pcol.* (PCOL-001, lot 6) de la
// base du greffe (chaque refus a son
// jumeau accepte).
bool Ecrit(string sql) { try { GesteEnCours.ExigerEcritureV2(sql); return true; } catch (InvalidOperationException) { return false; } }
Exiger(Ecrit("UPDATE v2.PREVENTION SET PREVE_NUM_ROLE = @n WHERE PREVE_ID_PREVE = @id") && !Ecrit("UPDATE soc.Compte SET Nom = @n WHERE Id = @id")
       && Ecrit("INSERT INTO rcs.Dossier (Id) VALUES (@id)") && !Ecrit("DELETE FROM dbo.INSTANCE WHERE INSTN_ID_INSTN = @id")
       && Ecrit("DELETE FROM commun.PAPERCUT WHERE PPC_ID_PPC = @id") && !Ecrit("DELETE FROM dbo.PAPERCUT WHERE PPC_ID_PPC = @id")
       && Ecrit("MERGE INTO v2.PREVENTION AS p USING (SELECT 1 AS x) AS s ON 1 = 0 WHEN MATCHED THEN UPDATE SET PREVE_NUM_ROLE = @n;")
       && Ecrit("UPDATE ref.GreffierAssermente SET Fax = @v WHERE Id = @id") && !Ecrit("UPDATE imp.Import SET Etat = @e WHERE Id = @id")
       && Ecrit("UPDATE pcol.AppelAffaire SET HeureAppel = @h WHERE Id = @id") && !Ecrit("UPDATE pcolx.AppelAffaire SET HeureAppel = @h WHERE Id = @id")
       && !Ecrit("DROP TABLE pcol.Instance") && !Ecrit("SELECT 1"),
    "socle : un ecrivain n'ecrit que v2.*, rec.*, commun.*, ref.* et pcol.* (UPDATE v2 / rec / ref / pcol et DELETE commun acceptes, soc, imp, pcolx et dbo refuses, MERGE v2 accepte, DROP et SELECT refuses)");

var ecrivains = EcrivainsEcrans.Decouvrir(typeof(ServeurRig).Assembly);
Exiger(ecrivains.ParProcedure.ContainsKey("PROC_MJUD"),
    $"les ecrivains sont trouves par reflexion, sans liste : {string.Join(", ", ecrivains.ParProcedure.Keys.Order())}");

// La route des gestes : sans session 401, greffe absent 404, procedure sans ecrivain = Demonstration (rien d'ecrit).
var gesteVide = new GesteEcran(TypeGeste.Agir, ["1"], new Dictionary<string, string>()) { Nom = "Relancer" };
var gesteAnonyme = await anonyme.PostAsJsonAsync(RoutesEcransGeneres.GestesPour(Greffe, "PROC_MJUD"), gesteVide, json);
var gesteAbsent = await http.PostAsJsonAsync(RoutesEcransGeneres.GestesPour(GreffeAbsent, "PROC_MJUD"), gesteVide, json);
var sansEcrivain = await (await http.PostAsJsonAsync(RoutesEcransGeneres.GestesPour(Greffe, "PROC_SANS_ECRIVAIN"), gesteVide, json))
    .Content.ReadFromJsonAsync<ResultatGeste>(json);
var typeAbsent = await (await http.PostAsJsonAsync(RoutesEcransGeneres.GestesPour(Greffe, "PROC_MJUD"), gesteVide, json))
    .Content.ReadFromJsonAsync<ResultatGeste>(json);
Exiger(gesteAnonyme.StatusCode == HttpStatusCode.Unauthorized && gesteAbsent.StatusCode == HttpStatusCode.NotFound
       && sansEcrivain is { Fait: false, SansEcrivain: true } && typeAbsent is { Fait: false, SansEcrivain: true },
    $"route des gestes : sans session 401 ({(int)gesteAnonyme.StatusCode}), greffe absent 404 ({(int)gesteAbsent.StatusCode}), " +
    $"sans ecrivain ou geste non ecrit = Demonstration ({sansEcrivain?.Message} / {typeAbsent?.Message})");

var dossierJeux = Path.Combine(racine, "tests", "EcransGeneresBaseCheck", "Jeux");
async Task<string> Valeur(string sql)
{
    await using var cn = new SqlConnection(greffe.Connexion);
    await cn.OpenAsync();
    await using var cmd = new SqlCommand(sql, cn);
    return Convert.ToString(await cmd.ExecuteScalarAsync(), System.Globalization.CultureInfo.InvariantCulture) ?? "";
}

// Le compte REEL de l'alerte 223 (REPRIPM a valider) : la fonction du serveur, pas une copie de sa requete.
async Task<int> NombreAlerte223()
{
    await using var cn = new SqlConnection(greffe.Connexion);
    await cn.OpenAsync();
    return await LectureAlertes.CompterAsync(cn, LectureAlertes.Requetes.Single(r => r.Code == 223).Depuis, CancellationToken.None);
}

// Les listes et les regles de l'endettement selon le type (ChoixEndettement.cs, lot 1 du plan-502d009e), sur les jeux poses.
await ChoixEndettement.Controler(http, Greffe, json, Exiger);

// Les RECHERCHES (<PROCEDURE>.recherches), avant les gestes.
foreach (var fichier in Directory.GetFiles(dossierJeux, "*.recherches").Order(StringComparer.Ordinal))
{
    var code = Path.GetFileNameWithoutExtension(fichier);
    if (lecteurs.ParProcedure.GetValueOrDefault(code) is not IRechercheEcran chercheur)
    {
        Exiger(false, $"jeu {code}.recherches : aucun lecteur qui cherche (IRechercheEcran) pour cette procedure");
        continue;
    }
    var rang = 0;
    foreach (var bloc in Blocs.Lire(Blocs.Fichier(fichier, jour)))
    {
        rang++;
        var recherche = new RechercheEcran(bloc.Texte, bloc.Criteres);
        await using var cn = new SqlConnection(greffe.Connexion);
        await cn.OpenAsync();
        var lues = await chercheur.ChercherAsync(cn, recherche, jour, 200, CancellationToken.None);
        Comparer(lues.Lignes, [.. (bloc.Lignes ?? []).Select(Dates)], $"{code}.recherches bloc {rang} (texte « {bloc.Texte} », criteres {string.Join(", ", bloc.Criteres.Select(c => $"{c.Key} = {c.Value}"))})");
        Exiger(lues.Total == (bloc.Lignes?.Count ?? 0), $"{code}.recherches bloc {rang} : total = {bloc.Lignes?.Count ?? 0} ({lues.Total})");
    }
    // La meme recherche par la route : Cherchee, Chercheur ; sans recherche : Chercheur seul.
    var premier = Blocs.Lire(Blocs.Fichier(fichier, jour)).First();
    var parRouteCherchee = await http.GetFromJsonAsync<LignesEcran>(RoutesEcransGeneres.Pour(Greffe, code, new RechercheEcran(premier.Texte, premier.Criteres)), json);
    var parRouteSans = await http.GetFromJsonAsync<LignesEcran>(RoutesEcransGeneres.Pour(Greffe, code), json);
    // Par la route, les lignes seules (sans le champ « valeurs: », que Comparer controle au bloc 1 ci-dessus).
    Exiger(parRouteCherchee is { Cherchee: true, Chercheur: true } && parRouteCherchee.Lignes.Select(Texte).SequenceEqual((premier.Lignes ?? [])
               .Select(a => Dates(a.Contains(ChampValeurs) ? a[..a.IndexOf(ChampValeurs, StringComparison.Ordinal)] : a)))
           && parRouteSans is { Cherchee: false, Chercheur: true },
        $"{code} : la recherche passe par la route (texte et criteres en parametres d'adresse), Cherchee ; sans recherche, la liste de travail");
    // Les criteres que la base applique, rendus par la route : une file (FormeFile.tsx) ne montre que ceux-la (lot 10 du plan-0b5d53ce).
    Exiger(parRouteSans!.CriteresCherches.SequenceEqual(chercheur.Criteres) && parRouteCherchee!.CriteresCherches.SequenceEqual(chercheur.Criteres),
        $"{code} : la route rend les criteres cherches du lecteur ({string.Join(", ", chercheur.Criteres)}), pas « {string.Join(", ", parRouteSans!.CriteresCherches)} »");
}

// Chaque texte et chaque critere de chaque lecteur qui cherche, seul, avec un nombre puis une date : un filtre dont la requete ne tient plus (une colonne
// renommee dans la liste, pas dans le filtre) ne se voyait qu'aux TemoinsCheck (PROC_RELCPTEPC et PROC_RECAPPCPYEUR, 30/12/2026). Un refus du lecteur est permis, pas une erreur SQL.
{
    var (essais, fautes) = (0, new List<string>());
    await using var cn = new SqlConnection(greffe.Connexion);
    await cn.OpenAsync();
    foreach (var (code, lecteur) in lecteurs.ParProcedure.OrderBy(l => l.Key, StringComparer.Ordinal))
        if (lecteur is IRechercheEcran chercheur)
            foreach (var critere in chercheur.Criteres.Prepend(null))
                foreach (var valeur in new[] { "1", "15/01/2026" })
                    try
                    {
                        essais++;
                        await chercheur.ChercherAsync(cn, critere is null ? new RechercheEcran(valeur, new Dictionary<string, string>()) : new RechercheEcran(null, new Dictionary<string, string> { [critere] = valeur }), jour, 200, CancellationToken.None);
                    }
                    catch (SqlException e) { fautes.Add($"{code}, {critere ?? "texte"} = {valeur} : {e.Message.Split('\n')[0].Trim()}"); }
                    catch (Exception e) when (e is not SqlException) { }
    Exiger(essais > 0 && fautes.Count == 0, $"chaque texte et chaque critere cherche sans erreur SQL ({essais} recherches){string.Concat(fautes.Select(f => "\n        " + f))}");
}

// Lot 20 du plan-78e3a1ea (20/12/2026) : la route exige en plus la fonction RIG v2 de l'ecran (DroitsDesGestes.cs). Le role BANC la recoit
// ici, dans la base du banc, apres les jeux (un jeu .sql qui a deja pose une fonction garde la sienne) et avant la garde (ParcoursCompletCheck joue les gestes sur la base gardee) ; banc.l4.sansdroit reste sans fonction.
await Sql(DroitsDesEcrans([.. DroitsDesGestes.ParProcedure.Keys]));
// La premiere fonction de chaque ecran (celle que nomme le refus) au role BANC, au catalogue (soc.Fonction) si aucun jeu ne l'y a mise.
static string DroitsDesEcrans(params string[] procedures) => string.Join("\n", procedures
    .Where(DroitsDesGestes.ParProcedure.ContainsKey).Select(p => DroitsDesGestes.ParProcedure[p].Fonctions[0]).Distinct(StringComparer.Ordinal)
    .Select(f => $"IF NOT EXISTS (SELECT 1 FROM soc.Fonction WHERE Code = '{f}') INSERT INTO soc.Fonction (Code, Libelle, TypeV2) VALUES ('{f}', '{f}', 'DLL');\n" +
                 $"IF NOT EXISTS (SELECT 1 FROM soc.RoleFonction WHERE Role = 'BANC' AND Fonction = '{f}') INSERT INTO soc.RoleFonction (Role, Fonction) VALUES ('BANC', '{f}');"));

// PREUVE A L'ECRAN SUR LES JEUX (plan-676a4b19, lot 11, accord du chef du 27/11/2026 : « une copie jetable, servie par ton propre
// serveur ») : RIGV3_BANC_GARDER = un chemin de fichier. Les jeux sont joues, leurs gestes PAS encore : le banc y ecrit sa base
// commune, son greffe et son agent, puis attend que ce fichier disparaisse. Un serveur lance a part sur cette base commune
// (ConnectionStrings__RigV3) sert alors a l'application les lignes des jeux, pour y jouer un geste a l'ecran. Le fichier supprime,
// le banc s'arrete (code 3, gestes et section 4 non joues) et SUPPRIME ses bases (await using). Sans la variable : rien ne change.
// RIGV3_BANC_GARDER_AVANT=<PROCEDURE> (lot 29 du plan-0b5d53ce) : la garde se prend AVANT les gestes de ce jeu, dans la boucle des gestes
// (plus bas), et non ici : les jeux et les gestes qui le precedent sont joues comme dans le banc complet.
// La garde se prend JUSTE AVANT les gestes (plus bas, « GARDE »), apres les donnees que les gestes lisent : la GED VidiGED reprise dans
// v2.GED_RIG avec sa colonne GDRG_DATE_FICHIER_PDF, et les pieces LRAR des plis. Prise ici (avant le 21/12/2026), elle laissait au parcours
// une GED sans cette colonne : « Appliquer les traitements » de PROC_SURVIP y rendait 500 (SqlException « Invalid column name
// 'GDRG_DATE_FICHIER_PDF' », PiecesNumerisees.cs:31, lue depuis d00eac77 ; lot 26 du plan-78e3a1ea).
var gardeAvant = Environment.GetEnvironmentVariable("RIGV3_BANC_GARDER_AVANT");

// LE TITRE EXECUTOIRE (lot 20 du plan-0b5d53ce, Serveur/Socle/EcransGeneres/TitreExecutoireV2.cs) : la base VidiGED JUDICIAIRE du greffe
// et le fichier .bin de son support, tels que RIG v2 les lit (RigMetierService\Vidiged\VidiGedReadOnly.cs:57-111 : CD, FORMAT_DOCUMENT,
// DOCUMENT, CODE_FORMAT_DOCUMENT ; le document a OFFSET + 71 du fichier, sur LONGUEUR - 1 octets). Les documents des VIDIGED_INDEX de
// PROC_SURVIP.sql : 1801997 (IP 1801401) un PDF de 2 pages dont le datamatrix finit a 560 points -- la formule tient dessous ; 1801999
// (IP 1801704) le meme, datamatrix a 3170 sur 3508 (l'echelle d'un scan, comme RIG_DEV) -- la place manque, la page est reduite ; 1801998
// (IP 1801410) une image TIFF -- refus. Ni texte ni police : une page scannee (des barres grises pour les lignes, un carre noir pour le
// datamatrix). Le catalogue dbo.VIDIGED_BASE de la base commune de RIG v2 (posee ici dans la meme base ; la V3 n'en garde pas les mots de passe, SOC-118) pointe cette base avec le compte du banc et son mot de passe chiffre comme
// RigStringTools.RigCrypter (RigTools\TOOLS\RigStringTools.cs:69-77, cle CLE_CRYPTAGE_VIDIGED, RigVidiged.cs:18) -- recode ici pour que le
// dechiffrement de la V3 soit controle par une ecriture independante ; deux lignes pieges, un autre greffe et une autre base, pointent
// un serveur qui n'existe pas : les lire ferait refuser le titre.
// Un nom court : VIDB_NOMBASE_BD fait 40 caracteres (VIDIGED_BASE.cs:64), le nom d'une base jetable en ajoute 36 au sien.
// fix-ok: mesure le 04/12/2026 (lot 20) -- « EcrGenVidiged » donnait une base de 49 caracteres : erreur SQL 2628 « String or binary
// data would be truncated ... column 'VIDB_NOMBASE_BD' » a l'insertion du catalogue ; « Vg » tient dans les 40 caracteres de RIG v2.
await using var vidiged = await BaseJetable.CreerAsync("Vg");
var supportVidiged = Path.Combine(Path.GetTempPath(), $"vidiged-banc-{Guid.NewGuid():N}.bin");
{
    static byte[] Scan(double finDatamatrix, double hauteurDocument)
    {
        using var doc = new PdfSharp.Pdf.PdfDocument();
        for (var n = 1; n <= 2; n++)
        {
            var page = doc.AddPage();
            page.Width = PdfSharp.Drawing.XUnit.FromPoint(595);
            page.Height = PdfSharp.Drawing.XUnit.FromPoint(842);
            using var gfx = PdfSharp.Drawing.XGraphics.FromPdfPage(page);
            var echelle = 842 / hauteurDocument;
            gfx.DrawRectangle(PdfSharp.Drawing.XBrushes.DarkGray, 60, 50, 300, 14);              // l'en-tete du greffe
            for (var y = 110.0; y < (n == 1 ? finDatamatrix * echelle - 60 : 400); y += 18)        // les lignes de l'ordonnance
                gfx.DrawRectangle(PdfSharp.Drawing.XBrushes.Gray, 60, y, y % 54 == 2 ? 380 : 470, 7);
            if (n == 1) gfx.DrawRectangle(PdfSharp.Drawing.XBrushes.Black, 60, finDatamatrix * echelle - 40, 40, 40);  // le datamatrix de fin
        }
        using var flux = new MemoryStream();
        doc.Save(flux, false);
        return flux.ToArray();
    }
    var documentsVidiged = new (int Id, string Guid, byte[] Octets, string Source, string Format)[]
    {
        (1, "B20A0000-0000-4000-8000-000001801997", Scan(560, 842), "ordonnance 2026IP81401.pdf", "PDF"),
        (2, "B20A0000-0000-4000-8000-000001801999", Scan(3170, 3508), "ordonnance 2026IP81704.pdf", "PDF"),
        (3, "B20A0000-0000-4000-8000-000001801998", [0x49, 0x49, 0x2A, 0x00, 0x08, 0x00, 0x00, 0x00, 0x00, 0x00], "ordonnance 2026IP81410.tif", "TIF"),
        // La copie executoire du premier demandeur a la signature (PROC_ORDOSIGN.sql, 2000148 ; lot 20, 3e passage).
        (4, "B20A0000-0000-4000-8000-000002000148", Scan(560, 842), "ordonnance 2026OS20148.pdf", "PDF"),
    };
    using var support = new MemoryStream();
    support.Write(new byte[71]);                                                                 // l'en-tete du support (OFFSET + 71)
    var places = new List<(int Offset, int Longueur)>();
    foreach (var d in documentsVidiged)
    {
        places.Add(((int)support.Position - 71, d.Octets.Length + 1));                          // LONGUEUR - 1 octets lus
        support.Write(d.Octets);
        support.WriteByte(0);
    }
    await File.WriteAllBytesAsync(supportVidiged, support.ToArray());
    await Executer(vidiged.Connexion, """
        CREATE TABLE dbo.CD (ID_CD int NOT NULL PRIMARY KEY, CHEMIN varchar(260) NOT NULL);
        CREATE TABLE dbo.CODE_FORMAT_DOCUMENT (CODE_FORMAT_DOCUMENT varchar(10) NOT NULL PRIMARY KEY, EXTENSION varchar(10) NOT NULL);
        CREATE TABLE dbo.[DOCUMENT] (ID_DOC int NOT NULL PRIMARY KEY, GUID varchar(40) NOT NULL, TITRE varchar(200) NULL, DATE_CREATION datetime NULL,
            NOM_DOC_SOURCE varchar(260) NULL, DATE_SUPPRESSION datetime NULL);
        CREATE TABLE dbo.FORMAT_DOCUMENT (ID_DOC int NOT NULL, ID_CD int NOT NULL, CODE_FORMAT_DOCUMENT varchar(10) NOT NULL, COMPRESSION bit NOT NULL,
            OFFSET int NOT NULL, LONGUEUR int NOT NULL);
        INSERT INTO dbo.CODE_FORMAT_DOCUMENT VALUES ('PDF', '.pdf'), ('TIF', '.tif');
        """);
    await Executer(vidiged.Connexion, "INSERT INTO dbo.CD VALUES (1, @c)", ("@c", supportVidiged));
    foreach (var (d, place) in documentsVidiged.Zip(places))
        await Executer(vidiged.Connexion, """
            INSERT INTO dbo.[DOCUMENT] VALUES (@id, @g, @s, GETDATE(), @s, NULL);
            INSERT INTO dbo.FORMAT_DOCUMENT VALUES (@id, 1, @f, 0, @o, @l);
            """, ("@id", d.Id), ("@g", d.Guid.ToLowerInvariant()), ("@s", d.Source), ("@f", d.Format), ("@o", place.Offset), ("@l", place.Longueur));
    var vcs = new SqlConnectionStringBuilder(vidiged.Connexion);
    static string Crypter(string s) => string.Concat(s.Select((c, i) => ((int)(c ^ "Az5y2b9u3j4q4z1d54f5"[i % 20])).ToString("X2")));
    await Executer(vidiged.Connexion, """
        CREATE TABLE dbo.VIDIGED_BASE (VIDB_ID_VIDB int IDENTITY(1,1) NOT NULL PRIMARY KEY, VIDB_CODE_GREFFE varchar(16) NOT NULL, VIDB_NOM varchar(50) NOT NULL,
            VIDB_NOMBASE_BD varchar(40) NOT NULL, VIDB_SERVEUR_BD varchar(40) NOT NULL, VIDB_USER_BD varchar(20) NOT NULL, VIDB_PWD_BD varchar(40) NOT NULL,
            VIDB_WRITABLE bit NOT NULL, VIDB_USER_DIRECT varchar(20) NULL, VIDB_PWD_DIRECT varchar(40) NULL);
        INSERT INTO dbo.VIDIGED_BASE (VIDB_CODE_GREFFE, VIDB_NOM, VIDB_NOMBASE_BD, VIDB_SERVEUR_BD, VIDB_USER_BD, VIDB_PWD_BD, VIDB_WRITABLE,
            VIDB_USER_DIRECT, VIDB_PWD_DIRECT) VALUES
            ('7501', 'JUDICIAIRE', 'VIDIGED_AUTRE_GREFFE', '0.0.0.0,1', 'piege', 'piege', 0, 'piege', 'piege'),
            (@g, 'DEPOT', 'VIDIGED_DEPOT', '0.0.0.0,1', 'piege', 'piege', 0, 'piege', 'piege'),
            (@g, 'JUDICIAIRE', @b, @s, @u, @p, 0, @u, @p);
        """, ("@g", Greffe), ("@b", vcs.InitialCatalog), ("@s", vcs.DataSource), ("@u", vcs.UserID), ("@p", Crypter(vcs.Password)));

    // La V3 ne lit plus VidiGED au geste (lot 1 du plan-e7d4ca9f) : la reprise des pieces numerisees copie ces documents dans v2.GED_RIG
    // de la base V3, puis le catalogue est rendu INJOIGNABLE -- un geste qui relirait VidiGED refuserait le titre (base injoignable),
    // ou le perdrait (document absent). Les quatre documents sont relus dans la GED de la V3 et compares octet par octet a ceux de VidiGED.
    // La GED reduite des jeux (PROC_DCA_RELANCE.sql) n'a pas la date du cache PDF que la table de la V3 porte (Serveur/Recopie/
    // ReglesLuesParLaV3.cs, GED_RIG) et que PiecesNumerisees lit, comme FichierGed.
    await Sql("IF COL_LENGTH('v2.GED_RIG', 'GDRG_DATE_FICHIER_PDF') IS NULL ALTER TABLE v2.GED_RIG ADD GDRG_DATE_FICHIER_PDF datetime NULL;");
    await using (var cnReprise = new SqlConnection(greffe.Connexion))
    {
        await cnReprise.OpenAsync();
        await using var cnCommunRig = new SqlConnection(vidiged.Connexion);
        await cnCommunRig.OpenAsync();
        var reprise = await RigV3.Serveur.Import.ImportPiecesNumerisees.ReprendreAsync(cnReprise, cnCommunRig, Greffe, CancellationToken.None);
        var relus = new List<string>();
        foreach (var d in documentsVidiged)
            if ((await PiecesNumerisees.LireAsync(cnReprise, null, Guid.Parse(d.Guid), CancellationToken.None)).Fichier is { } f && f.AsSpan().SequenceEqual(d.Octets))
                relus.Add(d.Guid);
        Exiger(reprise.Ajoutees >= documentsVidiged.Length && relus.Count == documentsVidiged.Length,
            $"reprise des pieces numerisees : les {documentsVidiged.Length} documents de VidiGED sont dans la GED de la base V3, identiques octet par octet " +
            $"({reprise.Ajoutees} copiees, {relus.Count} identiques ; refus : {string.Join(" ; ", reprise.Refus)})");
    }
    await Executer(vidiged.Connexion, "UPDATE dbo.VIDIGED_BASE SET VIDB_SERVEUR_BD = '0.0.0.0,1', VIDB_PWD_DIRECT = 'piege' WHERE VIDB_CODE_GREFFE = @g;", ("@g", Greffe));
}

// Les GESTES (<PROCEDURE>.gestes), joues par la route POST, dans l'ordre, au nom de l'agent du banc : admis, ni Amitel ni administrateur
// (section 0). Lot 14 (27/11/2026, refus du chef) : un geste n'exige que l'agent admis (EcrivainEcran.cs, « Le droit »), meme celui
// qui ecrit un reglage. Un bloc « agent: » (en-tete, 6) est joue au nom d'un autre compte : rendre Amitel l'agent du banc changerait
// tous les autres jeux, or la V2 reserve certains gestes a l'equipe Amitel -- leur jumeau accepte.
// Le code est celui que le lot 14 avait pose puis retire faute d'usage (git show ae2c532^:tests/EcransGeneresBaseCheck/Program.cs).
var clientsParAgent = new Dictionary<string, HttpClient>(StringComparer.OrdinalIgnoreCase);
// Retour démat : le compte de lecture est distinct de celui qui valide les gestes.
// Les deux documents de test sont relus via le serveur et le pont utilisés par l'écran.
{
    const string pli = "2C1400000005:1400425";
    byte[] DocumentPli(string titre)
    {
        using var pdf = new DocumentPdf(titre, "Simulation LRAR");
        pdf.NouvellePage();
        pdf.Texte(50, 70, titre, DocumentPdf.Police(24, true));
        pdf.Texte(50, 120, "2C1400000005  —  Enveloppe 1400425  —  Test", DocumentPdf.Police(16));
        return pdf.Enregistrer();
    }
    var depot = DocumentPli("Preuve de dépôt");
    var avis = DocumentPli("Avis de réception");
    await Sql("""
        UPDATE v2.LRAR_INFOS SET LRARI_ID_ENVELOPPE=1400425 WHERE LRARI_NUM_LRAR='2C1400000005';
        UPDATE v2.LRAR_INFOS SET LRARI_ID_ENVELOPPE=1400426 WHERE LRARI_NUM_LRAR='2C1400000006';
        INSERT edi.PieceLrar (IdEnveloppe,Nature,Numero,IdFlux,Nom,DatePiece,Contenu) VALUES
          (1400425,'PreuveDepot','2C1400000005',11,'depot.pdf','20261211',@d),
          (1400425,'AvisReception','2C1400000005',12,'ar.pdf','20261215',@a),
          (1400999,'AvisReception','2C1400000006',13,'autre.pdf','20261215',@a);
        """, ("@d", depot), ("@a", avis));
    Environment.SetEnvironmentVariable(ClientServeur.VariableCompte, "banc.amitel.l16");
    ClientServeur lecteurPlis;
    try { lecteurPlis = new ClientServeur(new Uri("http://localhost/"), app.GetTestServer().CreateHandler()); }
    finally { Environment.SetEnvironmentVariable(ClientServeur.VariableCompte, null); }
    var retours = await EcranGenere.LignesAsync(lecteurPlis, Greffe, "PROC_RNSURVDEMAT");
    Exiger(retours.Mode == "base" && retours.Lignes.SingleOrDefault(l => l.Id == pli)?.PiecesLrar is ["PreuveDepot", "AvisReception"]
        && retours.Lignes.Any(l => l.Id == "2C1400000006:1400426" && l.PiecesLrar == null),
        "LRAR : les deux PDF sont proposés uniquement sur le pli dont numéro et enveloppe concordent");
    foreach (var (nature, original) in new[] { ("PreuveDepot", depot), ("AvisReception", avis) })
    {
        var lu = await EcranGenere.PieceLrarAsync(lecteurPlis, Greffe, pli, nature);
        Exiger(lu is { Type: "application/pdf", Pages: [var pdf] } && pdf.SequenceEqual(original),
            $"LRAR : {nature}, {original.Length} octets rouverts par le second compte");
    }
    string Adresse(string id, string g = Greffe) => RoutesEcransGeneres.PieceLrarPour(g, id, "AvisReception");
    Exiger((await anonyme.GetAsync(Adresse(pli))).StatusCode == HttpStatusCode.Unauthorized
        && (await ClientDe("banc.inconnu").GetAsync(Adresse(pli))).StatusCode == HttpStatusCode.Forbidden
        && (await http.GetAsync(Adresse(pli, GreffeAbsent))).StatusCode == HttpStatusCode.NotFound
        && (await http.GetAsync(Adresse("2C1400000005:1400426"))).StatusCode == HttpStatusCode.NotFound
        && (await http.GetAsync(Adresse("2C1400000006:1400426"))).StatusCode == HttpStatusCode.NotFound,
        "LRAR : refus sans session, compte non admis, greffe absent, diligence ou enveloppe d'un autre pli");
}
HttpClient ClientDe(string? agent)
{
    if (agent is null) return http;
    if (!clientsParAgent.TryGetValue(agent, out var client))
    {
        client = app.GetTestClient();
        client.DefaultRequestHeaders.Add(RoutesIdentite.EnTeteCompte, agent);
        clientsParAgent[agent] = client;
    }
    return client;
}
// GARDE (RIGV3_BANC_GARDER sans RIGV3_BANC_GARDER_AVANT) : jeux et donnees des gestes poses, aucun geste joue.
if (string.IsNullOrEmpty(gardeAvant) && Environment.GetEnvironmentVariable("RIGV3_BANC_GARDER") is { Length: > 0 } garde)
{
    await File.WriteAllTextAsync(garde, $"commune={commune.Nom}\ngreffe={Greffe}\nbase={greffe.Nom}\nagent={Agent}\n");
    Console.WriteLine($"Bases gardees pour une preuve a l'ecran (commune {commune.Nom}) : supprimer {garde} pour les rendre.");
    while (File.Exists(garde)) await Task.Delay(1000);
    return 3;
}
// Jeux/Apres/<PROCEDURE>.gestes (lot 16 du plan-0b5d53ce, 04/12/2026) : des blocs joues APRES tous les autres .gestes, pour un geste qui
// ecrit une facture ou une demande de plus -- elles decaleraient les numeros que les jeux suivants attendent (la facture de la citation,
// PROC_GCONV : mesure, V3-26-000040 pris a PROC_IMMAT et les demandes de PROC_INTEGCREANCE, PROC_IPE, PROC_MESIN decalees).
// fix-ok: mesure au banc du 04/12/2026 -- 23 echecs de numeros dans IMMAT, INTEGCREANCE, IPE, IPSUIVI et MESIN quand la citation facturee
// etait jouee dans Jeux/PROC_GCONV.gestes ; la meme, jouee ici apres les autres, ne decale rien.
var dossierApres = Path.Combine(dossierJeux, "Apres");
// MISE AU POINT (lot 11 du plan-9ec7f16d) : RIGV3_BANC_SEUL=PROC_A,PROC_B ne joue que les gestes de ces ecrans, puis s'arrete en code 3 : jamais
// un vert du banc (les numeros des autres jeux ne sont pas controles), mais quelques minutes au lieu de la suite entiere.
var seuls = (Environment.GetEnvironmentVariable("RIGV3_BANC_SEUL") ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
foreach (var fichier in Directory.GetFiles(dossierJeux, "*.gestes").Order(StringComparer.Ordinal)
             .Concat(Directory.Exists(dossierApres) ? Directory.GetFiles(dossierApres, "*.gestes").Order(StringComparer.Ordinal) : [])
             .Where(f => seuls.Length == 0 || seuls.Contains(Path.GetFileNameWithoutExtension(f))))
{
    var code = Path.GetFileNameWithoutExtension(fichier);
    // RIGV3_BANC_GARDER_AVANT (lot 29, 07/12/2026) : les gestes de ce jeu ne sont PAS joues ; la base est gardee ici, comme plus haut. Une
    // partie du parcours (ParcoursCompletCheck, « immat ») la sert, et y joue cette procedure bloc par bloc, a l'etat exact de ce banc : ses
    // numeros de dossier, d'arrivee et de facture viennent de la sequence entiere qui la precede.
    var fichierGardeAvant = Environment.GetEnvironmentVariable("RIGV3_BANC_GARDER");
    if (!string.IsNullOrEmpty(gardeAvant) && code == gardeAvant && !string.IsNullOrEmpty(fichierGardeAvant))
    {
        await File.WriteAllTextAsync(fichierGardeAvant, $"commune={commune.Nom}\ngreffe={Greffe}\nbase={greffe.Nom}\nagent={Agent}\n");
        Console.WriteLine($"Bases gardees avant les gestes de {code} (commune {commune.Nom}) : supprimer {fichierGardeAvant} pour les rendre.");
        while (File.Exists(fichierGardeAvant)) await Task.Delay(1000);
        return 3;
    }
    if (!ecrivains.ParProcedure.ContainsKey(code)) { Exiger(false, $"jeu {code}.gestes : aucun ecrivain pour cette procedure"); continue; }
    // Jeux/Apres/<PROCEDURE>.sql (lot 49 du plan-0b5d53ce, 12/12/2026) : les donnees d'un jeu Apres, posees JUSTE AVANT ses gestes. Un .sql de
    // Jeux/ est joue avant TOUS les gestes : l'article de l'evenement d'une injonction facturee (CEP_ARTICLE) y ferait facturer chaque
    // injonction des jeux ordinaires et decalerait les numeros de facture que les jeux suivants attendent (en-tete de Jeux/Apres, ci-dessus).
    if (Path.GetDirectoryName(fichier) == dossierApres && Path.ChangeExtension(fichier, ".sql") is var sqlApres && File.Exists(sqlApres))
    {
        try { await LiensDuJeu.PoserAsync(greffe.Connexion, () => Sql(File.ReadAllText(sqlApres), ("@aujourdhui", jour))); Exiger(true, $"jeu Apres/{Path.GetFileName(sqlApres)} joue"); }
        catch (SqlException e) { Exiger(false, $"jeu Apres/{Path.GetFileName(sqlApres)} : {e.Message}"); continue; }
        if (code == "PROC_RSURV") { await using var cnListe = new SqlConnection(greffe.Connexion); await cnListe.OpenAsync(); await ListeColleeSurveillances.Controler(cnListe, jour, Exiger); }
    }
    var rang = 0;
    foreach (var bloc in Blocs.Lire(Blocs.Fichier(fichier, jour)))
    {
        rang++;
        var quoi = $"{Path.GetRelativePath(dossierJeux, fichier)} bloc {rang} ({bloc.Geste?.Type} {string.Join(",", bloc.Geste?.Ids ?? [])})";
        if (bloc.Geste is null || bloc.Resultat is null) { Exiger(false, $"{quoi} : « geste: » et « resultat: » sont obligatoires"); continue; }
        // « reglage: » (lot 5 du plan-0b5d53ce) : le reglage du greffe pose avant le geste, garde ensuite (en-tete, 6).
        foreach (var (reglage, valeurReglage) in bloc.Reglages)
            await Sql("UPDATE soc.Reglage SET Valeur = @v, AuteurModif = 'banc', DateModif = SYSDATETIME() WHERE Code = @c", ("@v", valeurReglage), ("@c", reglage));
        var lues = (await Lire(code)).Lignes;
        var avant = lues.Select(Texte).ToArray();
        var journalAvant = await Valeur("SELECT COUNT(*) FROM soc.Journal");
        // Les identifiants du geste portent, comme les lignes attendues, les dates relatives au jour du banc ({R+0:iso} : la reference des delibéres).
        // « {LIGNE n} » (lot 24 du plan-0b5d53ce) : l'Id de la n-ieme ligne lue ci-dessus, pour une ligne dont l'Id n'est connu qu'au banc (la demande
        // au Tresor que le jeu precedent a datee a la seconde, PROC_PCTPG). Hors bornes : l'Id reste tel quel, et le geste le refuse.
        // Sur un écran qui s'ouvre sur sa recherche (une File dont les paramètres cherchent : « Créances intégrées d'une PC »), la n-ième ligne
        // que les valeurs du geste trouvent, comme l'écran qui relit la liste de ses paramètres avant le geste (lot 24, suite).
        var luesIds = lues;
        if (bloc.Geste!.Ids.Any(i => i.StartsWith("{LIGNE ", StringComparison.Ordinal)) && bloc.Geste.Valeurs.Count > 0
            && lecteurs.ParProcedure[code] is IRechercheEcran chercheur)
        {
            await using var cnIds = new SqlConnection(greffe.Connexion);
            await cnIds.OpenAsync();
            luesIds = (await chercheur.ChercherAsync(cnIds, new RechercheEcran(null, bloc.Geste.Valeurs), jour, 200, CancellationToken.None)).Lignes;
        }
        string IdLigne(string id) => System.Text.RegularExpressions.Regex.Match(id, @"^\{LIGNE (\d+)\}$") is { Success: true } m && int.Parse(m.Groups[1].Value) is var n && n >= 1 && n <= luesIds.Count
            ? luesIds[n - 1].Id ?? id : id;
        var gesteEnvoye = Blocs.AuJour(bloc.Geste!, jour);
        gesteEnvoye = gesteEnvoye with { Ids = gesteEnvoye.Ids.Select(IdLigne).ToArray() };
        var reponse = await ClientDe(bloc.Agent).PostAsJsonAsync(RoutesEcransGeneres.GestesPour(Greffe, code), gesteEnvoye, json);
        // Lot 20 du plan-78e3a1ea : l'agent sans la fonction de l'ecran est refuse PAR LA ROUTE, avant l'ecrivain (403, { motif }) ; le bloc
        // qui attend ce refus (son message nomme la fonction de l'ecran, DroitsDesGestes.cs) l'attend en 403, tout autre refus en 422.
        var r = reponse.StatusCode == HttpStatusCode.Forbidden
            ? new ResultatGeste(false, (await reponse.Content.ReadFromJsonAsync<RefusGreffe>(json))?.Motif ?? "")
            : await reponse.Content.ReadFromJsonAsync<ResultatGeste>(json);
        var obtenu = r is null ? "illisible" : r.SansEcrivain ? "sans-ecrivain" : r.Fait ? "fait" : r.ControlesPasses ? "verifie" : "refuse";
        var refusDuDroit = DroitsDesGestes.ParProcedure.TryGetValue(code, out var droitEcran) && bloc.Message == DroitsDesGestes.NonAutorise(droitEcran.Fonctions[0]);
        var statut = obtenu == "refuse" ? (refusDuDroit ? HttpStatusCode.Forbidden : HttpStatusCode.UnprocessableEntity) : HttpStatusCode.OK;
        // Le message attendu porte, comme les lignes, les dates relatives au jour du banc ({J-20}) : le tableau recapitulatif du suivi des
        // IP (EcrivainSuiviIp) cite la date de l'IP, posee relativement au jour par son jeu (lot 9 du plan-0b5d53ce). Les morceaux
        // « contient: » aussi : « demande D{QUANTIEME} » d'un jeu de Jeux/Apres, dont le rang de la demande suit les jeux joues avant (lot 16).
        Exiger(obtenu == bloc.Resultat && reponse.StatusCode == statut && (bloc.Message is null || r?.Message == Dates(bloc.Message))
               && bloc.Contient.All(m => r?.Message?.Contains(Dates(m), StringComparison.Ordinal) == true),
            $"{quoi} : {bloc.Resultat} « {bloc.Message ?? string.Join(" … ", bloc.Contient)} » (obtenu {obtenu} {(int)reponse.StatusCode} « {r?.Message} »)");
        if (bloc.Erreurs.Count > 0)
        {
            // Les champs et lignes en rouge (lot 1 du plan-0b5d53ce) : tous, dans l'ordre de l'ecrivain.
            var rendues = (r?.Erreurs ?? []).Select(e => e.Id is null ? $"{e.Champ} = {e.Message}" : $"ligne {e.Id} = {e.Message}").ToArray();
            var attendues = bloc.Erreurs.Select(e => e.Id is null ? $"{e.Champ} = {e.Message}" : $"ligne {e.Id} = {e.Message}").ToArray();
            Exiger(rendues.SequenceEqual(attendues),
                $"{quoi} : les erreurs en rouge « {string.Join(" / ", attendues)} » (rendues : « {string.Join(" / ", rendues)} »)");
        }
        if (bloc.Propositions.Count > 0 || bloc.PropositionsAucune)
        {
            // Ce que « Vérifier » pose dans les champs (lot 3 du plan-0b5d53ce) : chaque cle, chacune de ses lignes, dans l'ordre.
            // « proposition: aucune » (lot 25) : rien ne doit etre rendu.
            var rendues = (r?.Propositions ?? new Dictionary<string, string>()).SelectMany(p => p.Value.Split('\n').Select(l => $"{p.Key} = {l}")).ToArray();
            // fix-ok: lot 47 du plan-0b5d53ce (11/12/2026) -- un article propose porte la date d'une reclamation faite le jour du banc
            // (« commentaire : le {J} », ReclamationRefusAFacturer) : les propositions attendues recoivent les dates relatives, comme les lignes.
            var attendues = bloc.Propositions.Select(p => $"{p.Cle} = {Dates(p.Ligne)}").ToArray();
            Exiger(rendues.SequenceEqual(attendues),
                $"{quoi} : les propositions « {string.Join(" / ", attendues)} » (rendues : « {string.Join(" / ", rendues)} »)");
        }
        if (bloc.Remplacements.Count > 0 || bloc.RemplacementsAucun)
        {
            // « remplace: » (lot 21 du plan-0b5d53ce, 07/12/2026) : ce que le refus REMPLACE dans les champs saisis (ResultatGeste.Remplacements,
            // « Compléter »). « remplace: aucun » : rien ne doit etre remplace.
            var rendus = (r?.Remplacements ?? new Dictionary<string, string>()).Select(p => $"{p.Key} = {p.Value}").ToArray();
            var attendus = bloc.Remplacements.Select(p => $"{p.Cle} = {p.Valeur}").ToArray();
            Exiger(rendus.SequenceEqual(attendus),
                $"{quoi} : les remplacements « {string.Join(" / ", attendus)} » (rendus : « {string.Join(" / ", rendus)} »)");
        }
        // L'ecran que le geste ouvre (lot 19 du plan-0b5d53ce) : celui du bloc, ou aucun.
        var ecranOuvert = r?.Ouvrir is { } ouvertRendu ? $"{ouvertRendu.Code} = {ouvertRendu.Groupe} › {ouvertRendu.Id} › {ouvertRendu.Nom}" : "aucun";
        var ecranAttendu = bloc.Ouvre is { } ouvertAttendu ? $"{ouvertAttendu.Code} = {ouvertAttendu.Fiche}" : "aucun";
        // « › ? › » : la demande que le geste vient de creer, dont le numero depend des autres jeux (lot 3 du plan-502d009e).
        Exiger(ecranOuvert == ecranAttendu || ecranAttendu.Split(" › ? › ") is [var avantId, var apresId] && System.Text.RegularExpressions.Regex.IsMatch(ecranOuvert, $@"^{System.Text.RegularExpressions.Regex.Escape(avantId)} › \d+ › {System.Text.RegularExpressions.Regex.Escape(apresId)}$"),
            $"{quoi} : l'ecran ouvert « {ecranAttendu} » (rendu « {ecranOuvert} »)");
        if (bloc.Fichier is { } nomFichier)
        {
            // Le fichier rendu : son nom, une fin de ligne au bout (le WriteLine de RIG v2), ses lignes non vides sans les blancs de fin.
            // Un fichier en base64 (un classeur .xlsx, lot 21) : ses lignes relues dans le zip par ClasseurLu.cs.
            var contenu = r?.Fichier?.Contenu ?? "";
            var classeur = r?.Fichier is { EnBase64: true } ? ClasseurLu.Lignes(Convert.FromBase64String(contenu)) : null;
            var lignesFichier = classeur ?? contenu.Split(Fdl).Select(x => x.TrimEnd()).Where(x => x.Length > 0).ToArray();
            Exiger(r?.Fichier?.Nom == nomFichier && (classeur is not null || contenu.EndsWith(Fdl, StringComparison.Ordinal)) && lignesFichier.SequenceEqual(bloc.LignesFichier),
                $"{quoi} : le fichier rendu « {nomFichier} », {bloc.LignesFichier.Count} lignes (rendu « {r?.Fichier?.Nom ?? "aucun"} » : {string.Join(" / ", lignesFichier)})");
        }
        // fix-ok: extension, pas un correctif (lot 18 du plan-0b5d53ce, 05/12/2026) -- cause mesuree : aucune cle du banc ne relisait le document
        // que le geste range en GED (« fichier: » ne lit que ce que le geste rend au poste) ; « document: » (Blocs.cs) le fait, ici.
        if (bloc.Document is { } nomDocument)
        {
            // Le document Word que le geste a rangé en GED (EcrivainListeDeliberes.RangerAsync) : l'edition rendue (Ids[0]) porte son numero
            // (DMNED_NUM_DOCUMENT_EDITION) ; l'archive de la GED porte le .docx, relu en lignes par DocumentWordLu.cs, sans le code qui l'écrit.
            byte[]? archive = null;
            if (r?.Ids?.FirstOrDefault() is { } idEdition)
            {
                await using var cn = new SqlConnection(greffe.Connexion);
                await cn.OpenAsync();
                await using var cmd = new SqlCommand("""
                    SELECT TOP (1) g.GDRG_FICHIER FROM v2.GED_RIG AS g
                    JOIN v2.DEMANDE_EDITION AS e ON e.DMNED_NUM_DOCUMENT_EDITION = g.GDRG_NUM_DOCUMENT
                    WHERE e.DMNED_ID_DMNED = @id
                    """, cn);
                cmd.Parameters.AddWithValue("@id", int.Parse(idEdition));
                archive = await cmd.ExecuteScalarAsync() as byte[];
            }
            var lignesDocument = Array.Empty<string>();
            var entree = "aucune";
            if (archive is not null) lignesDocument = DocumentWordLu.Lignes(archive, out entree);
            Exiger(archive is not null && entree == Dates(nomDocument) && lignesDocument.SequenceEqual(bloc.LignesDocument.Select(Dates)),
                $"{quoi} : le document « {Dates(nomDocument)} » range en GED, {bloc.LignesDocument.Count} lignes attendues (lu « {entree} » : {string.Join(" / ", lignesDocument)})");
        }
        var apres = (await Lire(code)).Lignes;
        var journalApres = await Valeur("SELECT COUNT(*) FROM soc.Journal");
        if (bloc.Resultat == "fait")
        {
            Exiger(int.Parse(journalApres) > int.Parse(journalAvant), $"{quoi} : trace au journal des gestes ({journalAvant} -> {journalApres})");
            if (bloc.Lignes is not null) Comparer(apres, [.. bloc.Lignes.Select(Dates)], $"{quoi} : les lignes relues dans la base apres le geste");
        }
        else
            Exiger(journalApres == journalAvant && apres.Select(Texte).SequenceEqual(avant),
                $"{quoi} : {bloc.Resultat}, RIEN d'ecrit (lignes relues identiques, journal des gestes inchange : {journalAvant} -> {journalApres})");
        // Le recapitulatif rendu au poste (lot 18) : son nom commence par « Injonctions traitées le », son contenu RTF porte les morceaux attendus.
        foreach (var morceau in bloc.FichierContient)
            Exiger(r?.Fichier is { } fichierRendu && fichierRendu.Nom.StartsWith("Injonctions traitées le ", StringComparison.Ordinal)
                   && fichierRendu.Contenu.Contains(morceau, StringComparison.Ordinal),
                $"{quoi} : le fichier rendu au poste (« {r?.Fichier?.Nom ?? "aucun"} ») porte « {morceau} »");
        // La derniere liste SRBE, ou des creances contestees (lot 12 du plan-9ec7f16d), rangee en GED (lot 18, EditionsV2.FluxAsync) : son archive ZIP porte un XML (EditionsV2.XmlListeAspose) qui contient les morceaux attendus.
        foreach (var morceau in bloc.FluxListeContient)
        {
            byte[]? archive;
            await using (var cn = new SqlConnection(greffe.Connexion))
            {
                await cn.OpenAsync();
                await using var cmd = new SqlCommand("""
                    SELECT TOP (1) g.GDRG_FICHIER FROM v2.GED_RIG AS g
                    JOIN v2.DEMANDE_EDITION AS e ON e.DMNED_NUM_DOCUMENT_FLUX = g.GDRG_NUM_DOCUMENT
                    JOIN rcs.DemandeLiee AS d ON d.Id = e.DMNED_ID_DMND
                    WHERE e.DMNED_TYPE_GENERATION = 'FUSION_ASPOSE' AND (e.DMNED_CODE_MAQUETTE = 'LOT2_CCREAN_LST_CONT' OR (d.CodeFonction = 'SRBE' AND d.IdDossier IS NULL))
                    ORDER BY e.DMNED_ID_DMNED DESC
                    """, cn);
                archive = await cmd.ExecuteScalarAsync() as byte[];
            }
            var xmlLu = "";
            if (archive is not null)
            {
                using var zip = new System.IO.Compression.ZipArchive(new MemoryStream(archive));
                if (zip.Entries.Count == 1)
                {
                    using var lecteur = new StreamReader(zip.Entries[0].Open(), System.Text.Encoding.Latin1);
                    xmlLu = lecteur.ReadToEnd();
                }
            }
            // fix-ok: libellé corrigé (lot 18) -- cause mesurée : le texte d'échec « ne porte pas » s'imprimait en « OK » (Exiger imprime le libellé dans les deux issues, Program.cs:106-109).
            Exiger(xmlLu.Contains(morceau, StringComparison.Ordinal),
                $"{quoi} : la liste rangée en GED doit porter « {morceau} » (archive : {(archive is null ? "aucune" : archive.Length + " octets")}, XML lu : {xmlLu.Length} caractères)");
        }
        if (bloc.Fiche is { } ficheId)
        {
            await using var cn = new SqlConnection(greffe.Connexion);
            await cn.OpenAsync();
            var fiche = lecteurs.ParProcedure.GetValueOrDefault(code) is IFicheEcran f ? await f.LireFicheAsync(cn, ficheId, DateTime.Now, CancellationToken.None) : null;
            foreach (var (cle, attendue) in bloc.ValeursFiche)
            {
                var lue = fiche?.Sections.SelectMany(s => s.Champs.SelectMany(c => c.Lignes
                        .Select((l, i) => (Cle: $"{GesteEcran.Cle(s.Titre, c.Libelle)} › {i + 1}", Valeur: string.Join(" | ", l)))
                        .Prepend((Cle: GesteEcran.Cle(s.Titre, c.Libelle), c.Valeur))))
                    .FirstOrDefault(c => c.Cle == cle).Valeur;
                Exiger(lue == attendue, $"{quoi} : la fiche {ficheId} relue porte « {cle} » = « {attendue} » (lue : « {lue ?? "absent"} »)");
            }
        }
        foreach (var (sql, attendue) in bloc.Controles)
        {
            // Un controle que la base refuse (une colonne qui n'existe plus) est un echec nomme, pas la fin du banc : les blocs suivants se lisent aussi.
            string lue;
            try { lue = await Valeur(Dates(sql)); } catch (SqlException e) { lue = "la base refuse ce controle : " + e.Message; }
            Exiger(lue == attendue, $"{quoi} : controle « {sql} » = {attendue} (lu : {lue})");
        }
    }
}
// L'hypotheque maritime, de l'ecran a ses trois envois (lot 19 du plan-30d57fd7) : ici en mise au point, sinon tout a la fin (elle prend un numero de demande).
Task JouerChaineMaritimeAsync() => ChaineMaritime.JouerAsync(racine, Greffe, greffe.Connexion, commune.Connexion,
    async (code, geste) => await (await http.PostAsJsonAsync(RoutesEcransGeneres.GestesPour(Greffe, code), geste, json)).Content.ReadFromJsonAsync<ResultatGeste>(json), Exiger);
if (seuls.Contains("PROC_CINS")) { await JouerChaineMaritimeAsync(); await JouerLotInscriptionsAsync(); }
if (seuls.Contains("PROC_DEP")) await JouerDepotPreventionAsync();
if (seuls.Length == 0 || seuls.Contains("PROC_GCOM")) await JouerFactureAffaireNeuveAsync();
if (seuls.Length > 0)
{
    Console.WriteLine($"MISE AU POINT : seuls les gestes de {string.Join(", ", seuls)} sont joues, {echecs.Count} echec(s) -- pas un vert du banc.");
    return 3;
}

// fix-ok: extension, pas un correctif (lot 18 du plan-0b5d53ce, 04/12/2026) -- cause mesuree : aucun banc ne prouvait l'acheminement vers COMMUN_RIG ;
// la recopie ne va que vers la base V2 du greffe (Base\migrations\REC-002_recopie.sql:28-29), jamais vers COMMUN_RIG, et la file n'existait pas.
// LA FILE DES MESSAGES BATCH ACHEMINEE VERS COMMUN_RIG (lot 18 du plan-0b5d53ce, MessagesBatchV2.cs ; REC-014) : les deux messages « Regeneration
// KBIS de 1314001 » que PROC_BE.gestes (blocs 18 et 20) a poses dans la file du greffe partent dans dbo.AMIMESSAGE d'une COMMUN_RIG jetable, avec
// les colonnes AMIMS_* de RIG v2 (RigTools\SQL\COMMON\AMIMESSAGE.cs). Un message que la base commune refuse (« REFUSE banc », une contrainte) compte
// un essai ; au troisieme il est mis de cote et le message suivant part. Un passage refait ne double rien (la marque AMIMS_PROGRAMME_APPELANT).
{
    await using var communRig = await BaseJetable.CreerAsync("EcrGenCommunRig");
    await Executer(communRig.Connexion, """
        CREATE TABLE dbo.AMIMESSAGE (AMIMS_ID_AMIMS bigint IDENTITY(1,1) NOT NULL PRIMARY KEY, AMIMS_CODEGREFFE varchar(20) NOT NULL,
            AMIMS_TYPE varchar(40) NOT NULL, AMIMS_ETAT varchar(40) NOT NULL, AMIMS_LIBELLE varchar(200) NULL, AMIMS_PROGRAMME_EXEC varchar(100) NULL,
            AMIMS_PARAMETRES varchar(1000) NULL, AMIMS_PROGRAMME_APPELANT varchar(100) NULL, AMIMS_DATE_CREATION datetime NULL,
            AMIMS_DATE_SOUHAITEE datetime NULL, AMIMS_SERVEUR_TRAITEMENT varchar(100) NULL, AMIMS_SERVEUR_SOURCE varchar(100) NULL,
            AMIMS_PRIORITE int NOT NULL, AMIMS_FICHIER_ATTENDRE varchar(200) NULL, AMIMS_GROUPE_ATTENDRE varchar(200) NULL,
            AMIMS_GROUPE_BLOQUER varchar(200) NULL, AMIMS_TIMEOUT int NULL, AMIMS_UTILISATEUR varchar(200) NULL,
            AMIMS_CODE_DERNIERE_ERREUR int NOT NULL, AMIMS_TEXTE_DERNIERE_ERREUR varchar(1000) NULL, AMIMS_PID int NULL, AMIMS_RAM int NULL,
            AMIMS_CPU int NULL, AMIMS_DATE_DEBUT datetime NULL, AMIMS_DATE_DUREE time NULL, AMIMS_FULLTEXT varchar(max) NULL, AMIMS_PROCESSUS varchar(40) NULL);
        ALTER TABLE dbo.AMIMESSAGE ADD CONSTRAINT CK_AMIMESSAGE_banc CHECK (AMIMS_LIBELLE <> 'REFUSE banc');
        """);
    async Task<string?> ValeurDe(string connexion, string sql)
    {
        await using var cn = new SqlConnection(connexion);
        await cn.OpenAsync();
        await using var cmd = new SqlCommand(sql, cn);
        return (await cmd.ExecuteScalarAsync())?.ToString();
    }
    const string Kbis = "Regeneration KBIS de 1314001";
    // La file du greffe est PARTAGÉE par les autres jeux du banc (les messages Kbis des reprises REPRIPM y attendent aussi) : le passage
    // envoie donc tout ce qui attend déjà, dans l'ordre, puis s'arrête sur le refus. On mesure ce qui attend AVANT d'ajouter les siens.
    var attendaient = int.Parse(await Valeur("SELECT CAST(COUNT(*) AS varchar(10)) FROM rec.FileMessageBatch WHERE Etat = 'en attente'"));
    await Sql("""
        INSERT INTO rec.FileMessageBatch (CodeGreffe, Libelle, Programme, Parametres, Priorite, TimeOut, Auteur)
        VALUES ('9201', 'REFUSE banc', 'KBisXML2PDF', 'travail=KBIS', 1, 600, 'banc.ecrans'),
               ('9201', 'Regeneration KBIS de 1314002', 'KBisXML2PDF', 'CodeGreffe=9201;IdDossier=1314002;travail=KBIS', 1, 600, 'banc.ecrans');
        """);
    var passe1 = await MessagesBatchV2.AcheminerAsync(greffe.Connexion, communRig.Connexion, 100, CancellationToken.None);
    Exiger(passe1.Envoyes == attendaient && passe1.MisesDeCote == 0 && passe1.Erreur is not null,
        $"acheminement, 1er passage : les {attendaient} messages en tête de file partent (dont les 2 du Kbis de 1314001), la base commune refuse « REFUSE banc » (envoyes {passe1.Envoyes}, mises de cote {passe1.MisesDeCote}, erreur {(passe1.Erreur is null ? "aucune" : "refus")})");
    var ligne = await ValeurDe(communRig.Connexion, $"SELECT CONCAT(AMIMS_CODEGREFFE, '|', AMIMS_TYPE, '|', AMIMS_ETAT, '|', AMIMS_LIBELLE, '|', AMIMS_PROGRAMME_EXEC, '|', AMIMS_PARAMETRES, '|', AMIMS_PRIORITE, '|', AMIMS_TIMEOUT, '|', AMIMS_UTILISATEUR, '|', AMIMS_SERVEUR_SOURCE, '|', AMIMS_CODE_DERNIERE_ERREUR, '|', CASE WHEN AMIMS_PROGRAMME_APPELANT LIKE 'RigV3:9201:%' THEN 'marque' ELSE 'sans marque' END) FROM dbo.AMIMESSAGE WHERE AMIMS_LIBELLE = '{Kbis}' ORDER BY AMIMS_ID_AMIMS");
    Exiger(ligne == "9201|BATCH|NonTraite|Regeneration KBIS de 1314001|KBisXML2PDF|CodeGreffe=9201;IdDossier=1314001;travail=KBIS|1|600|banc.ecrans|RIG v3|0|marque",
        $"acheminement : le message du Kbis est dans COMMUN_RIG.dbo.AMIMESSAGE comme RIG v2 le pose (type BATCH, NonTraite, KBisXML2PDF, parametres, priorite 1, timeout 600, agent, marque) : « {ligne} »");
    Exiger(await ValeurDe(communRig.Connexion, $"SELECT CAST(COUNT(*) AS varchar(3)) FROM dbo.AMIMESSAGE WHERE AMIMS_LIBELLE = '{Kbis}'") == "2",
        "acheminement : les 2 messages du Kbis de 1314001 (ajout et suppression) sont recopies, un seul par geste");
    Exiger(await Valeur("SELECT CAST(COUNT(*) AS varchar(10)) FROM rec.FileMessageBatch WHERE Etat = 'envoye' AND IdCommun IS NOT NULL") == passe1.Envoyes.ToString(),
        "acheminement : chaque message envoye porte l'identifiant de sa ligne dans COMMUN_RIG (IdCommun)");
    // La base commune refuse « REFUSE banc » : 1 essai au 1er passage (ci-dessus), 2 au 2e (il reste en tete, rien ne le depasse), le 3e le met
    // de cote et le message suivant part.
    var passe2 = await MessagesBatchV2.AcheminerAsync(greffe.Connexion, communRig.Connexion, 100, CancellationToken.None);
    Exiger(passe2.Envoyes == 0 && passe2.Erreur is not null && passe2.MisesDeCote == 0
           && await Valeur("SELECT CAST(Essais AS varchar(3)) FROM rec.FileMessageBatch WHERE Libelle = 'REFUSE banc'") == "2"
           && await Valeur("SELECT Etat FROM rec.FileMessageBatch WHERE Libelle = 'REFUSE banc'") == "en attente",
        "acheminement, 2e passage : « REFUSE banc » a 2 essais, toujours en tete de file, le message suivant attend derriere lui");
    var passe3 = await MessagesBatchV2.AcheminerAsync(greffe.Connexion, communRig.Connexion, 100, CancellationToken.None);
    Exiger(passe3.Envoyes == 1 && passe3.MisesDeCote == 1 && passe3.Erreur is null
           && await Valeur("SELECT Etat FROM rec.FileMessageBatch WHERE Libelle = 'REFUSE banc'") == "mise de cote"
           && await Valeur("SELECT Etat FROM rec.FileMessageBatch WHERE Libelle = 'Regeneration KBIS de 1314002'") == "envoye",
        $"acheminement, 3e passage : « REFUSE banc » est mis de cote au troisieme essai, et le message suivant part (envoyes {passe3.Envoyes}, mises {passe3.MisesDeCote})");
    // Un passage refait apres un arret : la ligne de l'ajout repasse « en attente » ; sa marque la retrouve dans COMMUN_RIG, elle est seulement
    // rendue envoyee, rien n'est ajoute, et la ligne mise de cote ne repart pas (ni n'essaie plus).
    await Sql($"UPDATE rec.FileMessageBatch SET Etat = 'en attente' WHERE Libelle = '{Kbis}' AND Id = (SELECT MIN(Id) FROM rec.FileMessageBatch WHERE Libelle = '{Kbis}')");
    var refait = await MessagesBatchV2.AcheminerAsync(greffe.Connexion, communRig.Connexion, 100, CancellationToken.None);
    Exiger(refait.Envoyes == 1 && refait.MisesDeCote == 0 && refait.Erreur is null
           && await ValeurDe(communRig.Connexion, $"SELECT CAST(COUNT(*) AS varchar(3)) FROM dbo.AMIMESSAGE WHERE AMIMS_LIBELLE = '{Kbis}'") == "2"
           && await Valeur("SELECT CAST(Essais AS varchar(3)) FROM rec.FileMessageBatch WHERE Libelle = 'REFUSE banc'") == "3",
        $"acheminement refait : la marque retrouve le message deja pose (rendu envoye), rien n'est ajoute a COMMUN_RIG, la ligne mise de cote n'essaie plus (envoyes {refait.Envoyes})");
    var passe4 = await MessagesBatchV2.AcheminerAsync(greffe.Connexion, communRig.Connexion, 100, CancellationToken.None);
    Exiger(passe4.Envoyes == 0 && passe4.MisesDeCote == 0 && passe4.Erreur is null,
        "acheminement, file vide : rien ne reste en attente, une ligne mise de cote ne repart pas");
}
// LA LISTE LUE AU NOM DE L'AGENT (ILectureDeLAgent, lot 16 du plan-0b5d53ce, 04/12/2026) : « Requêtes métier » par la ROUTE des lignes, que
// les .attendu ne lisent pas (Lire lit sans appelant). Apres PROC_REQUETES.gestes, l'agent du banc a deux favoris, 300002 puis 300001 :
// marques « (★) » dans la liste de son greffe (_DoChargerRequetes, OPE_REQUETE.cs:307-310), seuls et dans leur ordre avec « Favoris »
// (_LoadFavoris, :127-140). Jumeaux : l'agent d'Amitel (sans favori) voit en plus la desactivee 300004 et 300003 d'un autre greffe
// (:299-303), que l'agent du greffe ne voit pas.
// fix-ok: ajout d'un controle, pas un correctif -- cause mesuree : Lire (plus haut) appelle ILecteurEcran.LireAsync sans appelant, donc
// aucun .attendu ni bloc « lignes: » ne passe par la liste de l'agent ; ce bloc la lit par la route, comme l'ecran.
{
    async Task<string[]> Requetes(string? agent, params string[] criteres)
    {
        var lues = await ClientDe(agent).GetFromJsonAsync<LignesEcran>(RoutesEcransGeneres.Pour(Greffe, "PROC_REQUETES",
            new RechercheEcran(null, criteres.Select(c => c.Split(" = ", 2)).ToDictionary(p => p[0], p => p[1]))), json);
        return [.. (lues?.Lignes ?? []).Select(l => l.Valeurs.FirstOrDefault() ?? "")];
    }
    var duGreffe = await Requetes(null);
    Exiger(duGreffe.Contains("Bilans deposes (★)") && duGreffe.Contains("Affaires ouvertes du jour (★)") && duGreffe.Contains("Affaires du banc lot 4"),
        $"PROC_REQUETES par la route : les favoris de l'agent marques « (★) », les autres non (lu : {string.Join(" ; ", duGreffe)})");
    var favoris = await Requetes(null, "Favoris = oui");
    Exiger(favoris.SequenceEqual(["★Bilans deposes", "★Affaires ouvertes du jour"]),
        $"PROC_REQUETES par la route, « Favoris » coche : les deux favoris, dans leur ordre (lu : {string.Join(" ; ", favoris)})");
    var amitel = await Requetes("banc.amitel.l16");
    Exiger(amitel.Length == duGreffe.Length + 2 && !amitel.Any(n => n.Contains('★')),
        $"PROC_REQUETES par la route, agent d'Amitel : deux requetes de plus (la desactivee, l'autre greffe), aucun favori ({duGreffe.Length} -> {amitel.Length} : {string.Join(" ; ", amitel)})");
}

// « Actes web non transmis », « Afficher le détail de la commande » (EcrivainActesWebNonTransmis.cs, controle 3 ; lot 6 du plan-0b5d53ce) :
// trois refus que les .gestes ne peuvent pas poser, joues ICI apres eux sur l'acte 200111 (PROC_ACTREJ_CMD_WEB.gestes, dernier bloc
// accepte). Le XML du flux 5001 dans la base des echanges est remplace par un XML illisible, puis par un XML qui n'est pas une commande
// (la racine du fichier recu, COWE_DEMANDE_COMMANDE, et non la commande unitaire que CmdWebEdiEntrant.cs:108-121 range) : refus, rien
// d'ecrit, journal inchange. Puis l'ecrivain NON regle (celui que le banc a trouve lui-meme, sans la configuration du serveur) : refus
// « non reglee ». Jumeau accepte : la commande remise, le meme geste par la route lit la commande.
{
    const string ProcedureWeb = "PROC_ACTREJ_CMD_WEB", DetailWeb = "Afficher le détail de la commande";
    var gesteDetail = new GesteEcran(TypeGeste.Agir, ["200111"], new Dictionary<string, string>()) { Nom = DetailWeb };
    async Task<(HttpStatusCode Statut, ResultatGeste? R)> Detail()
    {
        var reponse = await http.PostAsJsonAsync(RoutesEcransGeneres.GestesPour(Greffe, ProcedureWeb), gesteDetail, json);
        return (reponse.StatusCode, await reponse.Content.ReadFromJsonAsync<ResultatGeste>(json));
    }
    Task Flux(byte[] xml) => Executer(echanges.Connexion, "UPDATE dbo.FLUX_ENTRANT SET FLUENT_FLUX = @x WHERE FLUENT_ID_FLUENT = 5001", ("@x", xml));
    var journalAvantWeb = await Valeur("SELECT COUNT(*) FROM soc.Journal");
    await Flux(System.Text.Encoding.UTF8.GetBytes("<documentParIdentifiantCommande><identifiantCommande>"));
    var (statutIllisible, illisible) = await Detail();
    await Flux(System.Text.Encoding.UTF8.GetBytes("<?xml version=\"1.0\" encoding=\"utf-8\"?><COWE_DEMANDE_COMMANDE><version>1</version></COWE_DEMANDE_COMMANDE>"));
    var (statutAutre, autre) = await Detail();
    await Flux(new System.Text.UTF8Encoding(false).GetBytes(CommandeWebBanc));
    ResultatGeste nonRegle;
    await using (var cn = new SqlConnection(greffe.Connexion))
    {
        await cn.OpenAsync();
        var idAgent = int.Parse(await Valeur($"SELECT Id FROM soc.Compte WHERE CompteWindows = '{Agent}'"));
        nonRegle = await EcrivainsEcrans.JouerAsync(ecrivains.ParProcedure[ProcedureWeb], cn, gesteDetail,
            new RigV3.Serveur.Socle.Comptes.Appelant(idAgent, Agent, "Banc", false, false, false), DateTime.Now,
            new RigV3.Serveur.Numerotation.Compteur.DistributeurNumeros(), CancellationToken.None);
    }
    var journalRefusWeb = await Valeur("SELECT COUNT(*) FROM soc.Journal");
    var (statutLu, lu) = await Detail();
    Exiger(statutIllisible == HttpStatusCode.UnprocessableEntity
           && illisible?.Message.StartsWith("La commande du flux entrant 5001 ne se lit pas : son XML est illisible (", StringComparison.Ordinal) == true
           && statutAutre == HttpStatusCode.UnprocessableEntity
           && autre?.Message == "La commande du flux entrant 5001 ne se lit pas : son XML n'est pas une commande web (documentParIdentifiantCommande)."
           && nonRegle is { Fait: false }
           && nonRegle.Message == "Détail de la commande non lu : la base des échanges n'est pas réglée sur ce serveur (Recopie:BaseEchanges)."
           && journalRefusWeb == journalAvantWeb,
        $"{ProcedureWeb}, {DetailWeb} : XML illisible, XML qui n'est pas une commande, base des echanges non reglee -- trois refus, aucune trace "
        + $"({journalAvantWeb} -> {journalRefusWeb} ; « {illisible?.Message} » / « {autre?.Message} » / « {nonRegle.Message} »)");
    Exiger(statutLu == HttpStatusCode.OK && lu is { Fait: true }
           && lu.Message == "Détails de la commande (flux n° 5001) — Référence commande web : CMD-BANC-5001 ; Identification client : CLIENT-BANC-42 ; "
                            + "E-mail : commande@exemple.fr ; Adresse livraison : Société Acheteuse, 12 rue des Dépôts, 75001 PARIS FR."
           && int.Parse(await Valeur("SELECT COUNT(*) FROM soc.Journal")) == int.Parse(journalRefusWeb) + 1,
        $"{ProcedureWeb}, {DetailWeb}, jumeau : la commande remise se lit par la route, une trace « a ouvert » ({(int)statutLu} « {lu?.Message} »)");
}

// « Annuler » de l'acte 200112 (PROC_ACTREJ_CMD_WEB.gestes) a annule son flux et prepare le refus, dans la base commune.
{
    await using var cn = new SqlConnection(commune.Connexion);
    await cn.OpenAsync();
    await using var cmd = new SqlCommand("""
        SELECT CONCAT((SELECT CONCAT(Etat, '|', LEFT(Erreur, 32)) FROM edi.FluxEntrant WHERE Id = 5002), '|',
                      (SELECT STRING_AGG(CONCAT(Etat, '|', Reference, '|', CASE WHEN CONVERT(varchar(max), Flux) LIKE '%>KO<%' THEN 'KO' ELSE '' END), ';') FROM edi.FluxSortant WHERE CodeEdi = 'CMD_WEB' AND RigId = 5002))
        """, cn);
    var annulee = (string)(await cmd.ExecuteScalarAsync())!;
    Exiger(annulee == "0|Motif d'annulation : Annulé par |1|CMD-BANC-5002 (SUIVI-5002)|KO", $"PROC_ACTREJ_CMD_WEB, Annuler : le flux est annule, un refus attend Infogreffe ({annulee})");
}

// Le PONT (Pont/EcranGenere.cs) : un geste sans serveur est une demonstration ; sur une ligne d'« Instance judiciaire »
// (PROC_MJUD), la fiche, la recherche et un refus de RIG v2 passent par lui.
var corriger = CatalogueGenere.Descripteur("PROC_MJUD")!;
var titreMjud = corriger.Titre;
var gesteDemo = await EcranGenere.GesteAsync(null, null, corriger.Code, titreMjud,
    new GesteEcran(TypeGeste.Enregistrer, ["1200001"], new Dictionary<string, string> { ["Instance › Saisine tribunal"] = "2026-01-14" }));
var gesteExemple = await EcranGenere.GesteAsync(client, Greffe, corriger.Code, titreMjud,
    new GesteEcran(TypeGeste.Enregistrer, [""], new Dictionary<string, string>()));
var gesteVerrou = await EcranGenere.GesteAsync(client, Greffe, corriger.Code, titreMjud,
    new GesteEcran(TypeGeste.Enregistrer, ["1200002"], new Dictionary<string, string> { ["Instance › Saisine tribunal"] = "2026-01-12" }));
Exiger(gesteDemo is { Fait: false, SansEcrivain: true } && gesteDemo.Message.StartsWith(EcranGenere.Demonstration, StringComparison.Ordinal)
       && gesteExemple is { Fait: false, SansEcrivain: true }
       && gesteVerrou is { Fait: false, SansEcrivain: false } && gesteVerrou.Message.StartsWith("Instance bloquée (26012000002)", StringComparison.Ordinal),
    $"pont, gestes : sans serveur « {gesteDemo.Message} » ; ligne d'exemple « {gesteExemple.Message} » ; instance verrouillee : « {gesteVerrou.Message} »");
var ficheParPont = await EcranGenere.FicheAsync(client, Greffe, corriger.Code, titreMjud, "1200001");
var ficheVerrouParPont = await EcranGenere.FicheAsync(client, Greffe, corriger.Code, titreMjud, "1200002");
// fix-ok: mesure le 26/11/2026 (lot 3) -- ce controle visait PROC_MPC, qui a depuis son lecteur de fiche : il prend la
// premiere procedure qui n'en a pas, quel que soit le lot qui branche les autres.
var sansFiche = CatalogueGenere.Tous.First(d => lecteurs.ParProcedure.GetValueOrDefault(d.Code) is not IFicheEcran);
var ficheExemple = await EcranGenere.FicheAsync(client, Greffe, sansFiche.Code, sansFiche.Titre, "1");
Exiger(ficheParPont is { Mode: "base", Fiche: { LectureSeule: false } } && ficheParPont.Fiche.Nom == "ALPHA BANC c/ BETA BANC"
       && ficheVerrouParPont.Fiche is { LectureSeule: true, Motif: { } motif } && motif.StartsWith("Instance bloquée", StringComparison.Ordinal)
       && ficheExemple.Mode == "exemple",
    $"pont, fiches : une instance lue dans la base ({ficheParPont.Mode}), une verrouillee en lecture seule avec le message de RIG v2 " +
    $"({ficheVerrouParPont.Fiche?.Motif}), une procedure sans lecteur de fiche en exemple ({ficheExemple.Message})");
// LES SECTIONS UTILES PAR METIER (plan-2e5c5f29, lot 2, 21/12/2026) : la fiche d'une instance dit les sections dont son metier se sert
// (FicheEcran.SectionsUtiles), l'ecran replie les autres sous « Autres étapes » (FicheSommaire.tsx). Les listes ATTENDUES sont celles de la
// mesure sur RIG_DEV (en tete de LecteurInstanceJudiciaire.cs, « LES SECTIONS UTILES PAR METIER » : 5 % des MJUD du type au moins) : une
// section utile d'un type que le code replierait (seuil, part ou table changes) fait echouer ce controle ; une section sous le seuil montree
// aussi (jumeau). Chaque groupe est lu par la route, sur une fiche reelle : la liste de son groupe, toutes ses sections lues (aucune retiree).
var utilesAttendues = new Dictionary<string, string[]>
{
    ["Juge-commissaire"] = ["Instance", "Décision judiciaire", "Chef de demande", "Événements"],
    ["Ordonnances présidentielles"] = ["Instance", "Décision judiciaire", "Événements", "Facturation", "Note sur l'instance"],
    ["Contentieux"] = ["Instance", "Appels d'affaire", "Décision judiciaire", "Événements", "Facturation", "Courrier"],
    ["Référés"] = ["Instance", "Appels d'affaire", "Décision judiciaire", "Chef de demande", "Événements"],
    ["Injonctions de payer"] = ["Instance", "Décision judiciaire", "Événements"],
    ["Instances de PC"] = ["Instance", "Appels d'affaire", "Décision judiciaire", "Chef de demande", "Événements", "Facturation", "Courrier"],
};
var titresMjud = corriger.Sections.Select(s => s.Titre).ToHashSet(StringComparer.Ordinal);
const string EtapeReclamation = "Réclamation ou refus";
Exiger(utilesAttendues.Keys.ToHashSet().SetEquals(corriger.Groupes) && utilesAttendues.Values.All(v => v.All(titresMjud.Contains)) && titresMjud.Contains(EtapeReclamation),
    $"« {titreMjud} » : une liste attendue par groupe du descripteur ({string.Join(", ", corriger.Groupes)}), aux titres de ses sections");
// Une instance par groupe : celles des jeux -- 1200001 contentieux, 1200007 injonction, 1200002 refere (verrouillee : la liste ne depend pas
// du verrou), 1400301 PC et 1400306 OP (Jeux/Retires/PROC_JOIN.sql) -- et, aucun jeu n'ayant de role JC, 1200009, une copie de 1200001 sur un
// code affaire JRJC, posee pour ce controle et retiree apres. 1200008 : une demande MJUD reclamee la tient, elle ne se reprend que dans
// « Réclamation ou refus », qui reste montree (jumeau : 1200001, sans reclamation, la replie).
await Sql("""
    INSERT INTO jeu.TypeAffaireV2 (R_CODEAFFAIR_VALEUR, R_CODEAFFAIR_LIBELLE_ECRAN, R_CODEAFFAIR_TYPE_NUM_ROLE, R_CODEAFFAIR_TYPE_INSTANCE)
    VALUES ('JC12', 'Juge-commissaire du banc', 'JRJC', 'JC');
    INSERT INTO jeu.InstanceV2 (INSTN_ID_INSTN, INSTN_NUM_ROLE, INSTN_NOM_COURANT, INSTN_CODE_AFFAIRE, INSTN_NATURE_AFFAIRE, INSTN_CODE_ACTE_PROCE,
        INSTN_DATE_ACTE, INSTN_DATE_SAISINE_GREFFE, INSTN_DATE_ENROLEMENT, INSTN_DELIVRANCE, INSTN_IP_EUROPEENNE, INSTN_NOTE_AUDIENCE,
        INSTN_TYPE_INSTANCE, INSTN_TOP_EXPERIAN, INSTN_DATE_MAJ_INFOG, INSTN_NUMERO_SOURCE)
    SELECT 1200009, '2026JC12009', 'OMEGA BANC (JC)', 'JC12', INSTN_NATURE_AFFAIRE, INSTN_CODE_ACTE_PROCE, INSTN_DATE_ACTE, INSTN_DATE_SAISINE_GREFFE,
           INSTN_DATE_ENROLEMENT, INSTN_DELIVRANCE, INSTN_IP_EUROPEENNE, NULL, 'JC', INSTN_TOP_EXPERIAN, NULL, NULL
    FROM jeu.InstanceV2 WHERE INSTN_ID_INSTN = 1200001;
    """);
var fichesDesGroupes = new List<(string Id, string Groupe, FicheEcran? Fiche)>();
try
{
    foreach (var (id, groupe) in new[] { ("1200009", "Juge-commissaire"), ("1400306", "Ordonnances présidentielles"), ("1200001", "Contentieux"),
                                         ("1200002", "Référés"), ("1200007", "Injonctions de payer"), ("1400301", "Instances de PC"), ("1200008", "Contentieux") })
        fichesDesGroupes.Add((id, groupe, await http.GetFromJsonAsync<FicheEcran>(RoutesEcransGeneres.FichePour(Greffe, corriger.Code, id), json)));
}
finally
{
    await Sql("DELETE FROM jeu.InstanceV2 WHERE INSTN_ID_INSTN = 1200009; DELETE FROM jeu.TypeAffaireV2 WHERE R_CODEAFFAIR_VALEUR = 'JC12';");
}
foreach (var (id, groupe, lue) in fichesDesGroupes)
{
    var utiles = lue?.SectionsUtiles ?? [];
    string[] attendues = id == "1200008" ? [.. utilesAttendues[groupe], EtapeReclamation] : utilesAttendues[groupe];
    var replieesATort = attendues.Where(t => !utiles.Contains(t)).ToList();
    var montreesATort = utiles.Where(t => !attendues.Contains(t)).ToList();
    Exiger(lue?.SectionsUtiles is not null && replieesATort.Count == 0 && montreesATort.Count == 0 && utiles.Distinct().Count() == utiles.Length
           && lue.Sections.Select(s => s.Titre).ToHashSet().SetEquals(titresMjud),
        $"« {titreMjud} », fiche {id} ({groupe}) par la route : sections utiles {(lue?.SectionsUtiles is null ? "absentes" : string.Join(", ", utiles))} ; " +
        $"repliees a tort : {(replieesATort.Count == 0 ? "aucune" : string.Join(", ", replieesATort))} ; montrees sous le seuil : " +
        $"{(montreesATort.Count == 0 ? "aucune" : string.Join(", ", montreesATort))} ; les {lue?.Sections.Length} sections de la fiche lues, aucune retiree");
}
Exiger(ficheParPont.Fiche?.SectionsUtiles is { } utilesParPont && utilesParPont.ToHashSet().SetEquals(utilesAttendues["Contentieux"]),
    $"pont, « {titreMjud} » : la fiche 1200001 garde ses sections utiles a travers le pont ({string.Join(", ", ficheParPont.Fiche?.SectionsUtiles ?? ["aucune"])})");
var chercheeParPont = await EcranGenere.LignesAsync(client, Greffe, corriger.Code, new RechercheEcran("12003", new Dictionary<string, string>()));
Exiger(lecteurs.ParProcedure.GetValueOrDefault(corriger.Code) is IRechercheEcran
       && chercheeParPont.Recherche && chercheeParPont.Cherchees.SequenceEqual(corriger.Groupes)
       && chercheeParPont.Lignes.Select(l => l.Nom).SequenceEqual(["EPSILON BANC"]) && chercheeParPont.Lignes.All(l => l.Id is not null),
    $"pont, « {titreMjud} » : la recherche part dans la base, tous ses groupes cherches ({string.Join(", ", chercheeParPont.Cherchees)}), " +
    $"les lignes trouvees portent leur Id ({string.Join(", ", chercheeParPont.Lignes.Select(l => l.Nom))})");

// LES EDITIONS D'UNE DEMANDE ET LEUR DOCUMENT PRODUIT (lot 5 du plan-0b5d53ce, decision du chef ; RoutesEcransGeneres.EditionsDemande et
// .DocumentEdition, EditionsV2.DeLaDemandeAsync et .DocumentAsync) : le DCA d'ALPHA (PROC_DCA.gestes bloc 11) relu ; sa facture recoit le
// document « L6-PDF-01 » de la GED du banc (PROC_PDF.sql), comme le service d'edition de RIG v2 l'y poserait : elle est produite et
// s'ouvre en PDF ; sa lettre d'envoi, non produite, le dit (jumeau).
var demandeAlpha = int.Parse(await Valeur("SELECT TOP (1) Id FROM rcs.DemandeLiee WHERE IdDossier = 2601001 AND CodeFonction = 'DCA' AND Etat = 'V' ORDER BY Id"));
var factureAlpha = int.Parse(await Valeur($"SELECT TOP (1) DMNED_ID_DMNED FROM v2.DEMANDE_EDITION WHERE DMNED_ID_DMND = {demandeAlpha} AND DMNED_LIBELLE_DOCUMENT = 'Facture'"));
var envoiAlpha = int.Parse(await Valeur($"SELECT TOP (1) DMNED_ID_DMNED FROM v2.DEMANDE_EDITION WHERE DMNED_ID_DMND = {demandeAlpha} AND DMNED_LIBELLE_DOCUMENT <> 'Facture' ORDER BY DMNED_ID_DMNED"));
await Sql($"UPDATE v2.DEMANDE_EDITION SET DMNED_NUM_DOCUMENT_EDITION = 'L6-PDF-01' WHERE DMNED_ID_DMNED = {factureAlpha}");
// Le lien vers la ligne d'edition et le parametre de celle-ci, que lit un document produit (ModelesLotUn.EditionAsync, ActeNumerise.ActesAsync) : les tables reduites des jeux ne les ont pas, RIG v2 si.
await Sql("IF COL_LENGTH('v2.DEMANDE_EDITION', 'DMNED_ID_LGEDT') IS NULL ALTER TABLE v2.DEMANDE_EDITION ADD DMNED_ID_LGEDT int NULL; IF COL_LENGTH('v2.LIGNE_EDITION', 'LGEDT_TEXTE_PARAMETRE') IS NULL ALTER TABLE v2.LIGNE_EDITION ADD LGEDT_TEXTE_PARAMETRE varchar(max) NULL;");
var editionsAlpha = await http.GetFromJsonAsync<EditionGeste[]>(RoutesEcransGeneres.EditionsDemandePour(Greffe, demandeAlpha), json) ?? [];
var docFacture = await http.GetFromJsonAsync<DocumentEdition>(RoutesEcransGeneres.DocumentEditionPour(Greffe, factureAlpha), json);
var docEnvoi = await http.GetFromJsonAsync<DocumentEdition>(RoutesEcransGeneres.DocumentEditionPour(Greffe, envoiAlpha), json);
var editionInconnue = await http.GetAsync(RoutesEcransGeneres.DocumentEditionPour(Greffe, 999999999));
Exiger(editionsAlpha.Length >= 3 && editionsAlpha.Count(e => e.Produite) == 1 && editionsAlpha.Single(e => e.Produite).IdEdition == factureAlpha
       && docFacture is { Type: "application/pdf", Contenu.Length: > 0, Motif: null, Nom: "jugement-annexe.pdf" }
       && docEnvoi is { Contenu: null, Motif: "Le document n'est pas encore produit : le service d'édition de RIG v2 le produira (l'édition est « à générer »)." }
       && editionInconnue.StatusCode == HttpStatusCode.NotFound,
    $"Editions de la demande DCA d'ALPHA ({editionsAlpha.Length}, produites : {string.Join(", ", editionsAlpha.Where(e => e.Produite).Select(e => e.Document))}) ; " +
    $"la facture s'ouvre ({docFacture?.Type} {docFacture?.Nom} {docFacture?.Contenu?.Length} octets) ; la lettre d'envoi « {docEnvoi?.Motif} » ; " +
    $"edition inconnue {(int)editionInconnue.StatusCode}");
// Le PONT ouvre le document comme RIG v2 (EcranGenere.OuvrirEditionAsync ; RigAffichageDoc, Document.cs:559) : la lettre d'envoi d'ALPHA
// recoit un Word .doc de la GED du banc (« L5-DOC-01 », en-tete OLE D0 CF 11 E0, celui d'un .doc) -- il n'est pas montre dans l'appli, il est
// ECRIT sur le poste et confie a Windows (Word) ; la fausse ouverture du banc recoit le chemin, le fichier ecrit porte les octets de la GED.
// Jumeau : la facture, un PDF, s'affiche dans l'appli et n'ouvre rien sur le poste.
await Sql("""
    INSERT INTO v2.GED_RIG (GDRG_NUM_DOCUMENT, GDRG_EXTENSION, GDRG_FICHIER, GDRG_FICHIER_PDF, GDRG_LOGIN_NT_ARCHIVAGE, GDRG_DATE_ARCHIVAGE, GDRG_NOM_FICHIER)
    VALUES ('L5-DOC-01', 'doc', 0xD0CF11E0A1B11AE1000000000000000042414E43, NULL, 'banc', '20261203', 'lettre-envoi.doc')
    """);
await Sql($"UPDATE v2.DEMANDE_EDITION SET DMNED_NUM_DOCUMENT_EDITION = 'L5-DOC-01' WHERE DMNED_ID_DMNED = {envoiAlpha}");
var ouvertsParWindows = new List<string>();
var wordParPont = await EcranGenere.OuvrirEditionAsync(client, Greffe, envoiAlpha, ouvertsParWindows.Add);
var pdfParPontEdition = await EcranGenere.OuvrirEditionAsync(client, Greffe, factureAlpha, ouvertsParWindows.Add);
byte[] octetsDoc = [0xD0, 0xCF, 0x11, 0xE0, 0xA1, 0xB1, 0x1A, 0xE1, 0, 0, 0, 0, 0, 0, 0, 0, 0x42, 0x41, 0x4E, 0x43];
var docEcrit = ouvertsParWindows is [var cheminDoc] && File.Exists(cheminDoc) ? await File.ReadAllBytesAsync(cheminDoc) : null;
Exiger(wordParPont is { Mode: "word", Document: null } && wordParPont.Message!.Contains("lettre-envoi.doc", StringComparison.Ordinal)
       && ouvertsParWindows is [var ouvert] && ouvert.EndsWith($"{envoiAlpha}-lettre-envoi.doc", StringComparison.Ordinal)
       && docEcrit is not null && docEcrit.SequenceEqual(octetsDoc)
       && pdfParPontEdition is { Mode: "pdf", Document: { Type: "application/pdf", Pages: [_] } },
    $"pont, ouvrir une édition : le .doc « {wordParPont.Mode} » ({wordParPont.Message}), ouvert par Windows : {string.Join(", ", ouvertsParWindows)} " +
    $"({docEcrit?.Length} octets écrits) ; la facture « {pdfParPontEdition.Mode} » ({pdfParPontEdition.Document?.Type})");
foreach (var fichierOuvert in ouvertsParWindows) File.Delete(fichierOuvert);

await Sql($"UPDATE v2.DEMANDE_EDITION SET DMNED_NUM_DOCUMENT_EDITION = NULL WHERE DMNED_ID_DMNED IN ({factureAlpha}, {envoiAlpha})");
await Sql("DELETE FROM v2.GED_RIG WHERE GDRG_NUM_DOCUMENT = 'L5-DOC-01'");

// LE TITRE EXECUTOIRE RANGE EN GED (lot 20 du plan-0b5d53ce) : celui de 1801401 (PROC_SURVIP.gestes, bloc 5) et celui de 1801704
// (PROC_IPSUIVI.gestes, bloc 29b), relus dans GED_RIG par leur edition (source VIDIGED_INDEX) : l'archive ZIP de GedRig.ZipFile, un PDF
// de 2 pages comme l'ordonnance scannee, dont la page de l'ordonnance porte le sceau (une image, que le scan n'a pas) et l'autre aucune.
// RIGV3_BANC_TITRES=<dossier> y depose ces PDF pour les regarder (la capture du lot 20).
// Et la copie executoire du premier demandeur de 2000148 (PROC_ORDOSIGN.gestes, dernier bloc ; lot 20, 3e passage) : meme titre, meme
// GED ; sa piece numerisee au defendeur a la meme source mais pointe VidiGED sans fichier -- d'ou le filtre sur le libelle du titre.
// fix-ok: lot 20, 3e passage -- cause mesuree : la signature pose maintenant une piece numerisee (source VIDIGED_INDEX, GED sans fichier)
// a cote du titre ; sans le filtre, TOP (1) pouvait relire la piece et non le titre.
foreach (var (piece, ip) in new[] { (1801997, "2026IP81401"), (1801999, "2026IP81704"), (2000148, "2026OS20148") })
{
    byte[]? archiveTitre = null;
    await using (var cn = new SqlConnection(greffe.Connexion))
    {
        await cn.OpenAsync();
        await using var cmd = new SqlCommand("""
            SELECT TOP (1) g.GDRG_FICHIER FROM v2.GED_RIG AS g JOIN v2.DEMANDE_EDITION AS x ON x.DMNED_NUM_DOCUMENT_EDITION = g.GDRG_NUM_DOCUMENT
            WHERE x.DMNED_CODE_ENTITE_SOURCE = 'VIDIGED_INDEX' AND x.DMNED_VALEUR_ID_SOURCE = @p AND x.DMNED_LIBELLE_DOCUMENT LIKE N'Titre exécutoire%'
            """, cn);
        cmd.Parameters.AddWithValue("@p", piece.ToString(System.Globalization.CultureInfo.InvariantCulture));
        archiveTitre = await cmd.ExecuteScalarAsync() as byte[];
    }
    byte[]? pdfTitre = null;
    if (archiveTitre is not null)
    {
        using var zip = new System.IO.Compression.ZipArchive(new MemoryStream(archiveTitre));
        if (zip.Entries.Count == 1 && zip.Entries[0].Name.EndsWith(".pdf", StringComparison.Ordinal))
        {
            using var entree = zip.Entries[0].Open();
            using var copie = new MemoryStream();
            entree.CopyTo(copie);
            pdfTitre = copie.ToArray();
        }
    }
    int Images(PdfSharp.Pdf.PdfPage p) => p.Resources.Elements.GetDictionary("/XObject") is { } x
        ? x.Elements.Values.Count(v => (v as PdfSharp.Pdf.Advanced.PdfReference)?.Value is PdfSharp.Pdf.PdfDictionary d && d.Elements.GetName("/Subtype") == "/Image") : 0;
    var (pages, imagesOrdo, imagesAutre) = (0, 0, -1);
    if (pdfTitre is not null)
    {
        using var lu = PdfSharp.Pdf.IO.PdfReader.Open(new MemoryStream(pdfTitre), PdfSharp.Pdf.IO.PdfDocumentOpenMode.Import);
        (pages, imagesOrdo, imagesAutre) = (lu.PageCount, Images(lu.Pages[0]), lu.PageCount > 1 ? Images(lu.Pages[1]) : -1);
        if (Environment.GetEnvironmentVariable("RIGV3_BANC_TITRES") is { Length: > 0 } dossierTitres)
        {
            Directory.CreateDirectory(dossierTitres);
            await File.WriteAllBytesAsync(Path.Combine(dossierTitres, $"titre-executoire-{ip}.pdf"), pdfTitre);
        }
    }
    Exiger(pdfTitre is not null && pdfTitre.AsSpan().StartsWith("%PDF"u8) && pages == 2 && imagesOrdo == 1 && imagesAutre == 0,
        $"titre executoire de l'IP {ip} (VIDIGED_INDEX {piece}) : un PDF en GED dans son archive ZIP ({pdfTitre?.Length ?? 0} octets), " +
        $"{pages} pages comme l'ordonnance, le sceau sur la page de l'ordonnance ({imagesOrdo} image) et rien sur l'autre ({imagesAutre})");
}
File.Delete(supportVidiged);

// LES ARTICLES DU CERTIFICAT DE NON-OPPOSITION, COMPTES SUR LES DESTINATAIRES (lot 20 du plan-0b5d53ce ; EcrivainSuiviIp) : le nombre
// (NombreArticles = GetNombreArticles, EvenementProcedure.cs:2497-2584) et la condition sur les acteurs (EditionsEvenementV2.Condition,
// « AC » : AnalyseCondition :3670-3684, :3886-3920), internes au serveur : appeles par reflexion, sur une liste de destinataires posee ici
// (deux demandeurs dont un aussi en postulant, un defendeur, le Tresor, un delegue du personnel). Chaque refus a son jumeau.
{
    var serveurAsm = typeof(RigV3.Serveur.Socle.EcransMain.EcritureFactures).Assembly;
    const System.Reflection.BindingFlags Interne = System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static;
    var editionsType = serveurAsm.GetType("RigV3.Serveur.Socle.EcransGeneres.EditionsEvenementV2", throwOnError: true)!;
    var destType = editionsType.GetNestedType("Destinataire", System.Reflection.BindingFlags.NonPublic)!;
    var instType = editionsType.GetNestedType("Instance", System.Reflection.BindingFlags.NonPublic)!;
    var liste = (System.Collections.IList)Activator.CreateInstance(typeof(List<>).MakeGenericType(destType))!;
    foreach (var (code, libelle, adresse) in new[] { ("PART_D", "CREANCIER UN", "1 rue A"), ("PART_D", "CREANCIER DEUX", "2 rue B"),
                 ("PART_AVD", "CREANCIER UN", "1 rue A"), ("PART_F", "DEBITEUR", "3 rue C"), ("INST_TRESOR", "TRESOR", "4 rue D"), ("DELP", "DELEGUE", "5 rue E") })
    {
        var d = Activator.CreateInstance(destType, nonPublic: true)!;
        destType.GetProperty("Code")!.SetValue(d, code);
        destType.GetProperty("Libelle")!.SetValue(d, libelle);
        destType.GetProperty("Adresse")!.SetValue(d, adresse);
        liste.Add(d);
    }
    var nombre = serveurAsm.GetType("RigV3.Serveur.Socle.EcransGeneres.EcrivainSuiviIp", throwOnError: true)!.GetMethod("NombreArticles", Interne)!;
    var attendus = new (string Nombre, int Attendu, string Pourquoi)[]
    {
        ("1", 1, "un entier"), ("D", 2, "deux demandeurs"), ("AVD", 1, "un postulant sinon la partie"),
        ("D+AVD", 2, "CREANCIER UN deja compte comme demandeur (EntitesAjoutées)"), ("D-F", 1, "moins le defendeur"),
        ("TRESOR", 1, "un type d'institutionnel : INST_TRESOR"), ("CSE", 1, "CSE absent : le DELP"), ("F-3", 0, "jamais moins de 0"),
        ("CR25", 0, "sans creance au-dela de 25"), ("1+CR25", 1, "le reste compte"),
    };
    foreach (var (n, attendu, pourquoi) in attendus)
    {
        var lu = (int)nombre.Invoke(null, [n, liste, new HashSet<string>(StringComparer.Ordinal) { "TRESOR" }, 0])!;
        Exiger(lu == attendu, $"articles du certificat : nombre « {n} » = {attendu} ({pourquoi}) -- lu {lu}");
    }
    foreach (var (creances, attendu) in new[] { (25, 0), (26, 1), (35, 10), (36, 10) })
    {
        var lu = (int)nombre.Invoke(null, ["CR25", liste, new HashSet<string>(StringComparer.Ordinal), creances])!;
        Exiger(lu == attendu, $"articles du certificat : « CR25 » avec {creances} creances = {attendu} -- lu {lu}");
    }
    var condition = editionsType.GetMethod("Condition", Interne, [typeof(string), instType, typeof(IReadOnlyCollection<string>)])!;
    var inst = Activator.CreateInstance(instType, 1801701, "2026IP81701", null, null, null, null)!;
    foreach (var (c, acteurs, attendu) in new (string, string[], bool?)[]
             {
                 ("+ACLIQ", ["LQJ"], true), ("+ACLIQ", ["MDJ"], false), ("-ACMDJ", ["RDC"], false), ("-ACMDJ", ["LIQ"], true),
                 ("+ACCSE", ["DELP"], true), ("+ACCSE", [], false), ("+TF701", ["LIQ"], null),
             })
    {
        var lu = (bool?)condition.Invoke(null, [c, inst, acteurs]);
        Exiger(lu == attendu, $"articles du certificat : condition « {c} » avec les acteurs [{string.Join(", ", acteurs)}] = {attendu?.ToString() ?? "non lue"} -- lu {lu?.ToString() ?? "non lue"}");
    }
}

// ============================================================ 3d. LE MODE PAR LOT (lot 2 du plan-0b5d53ce, 03/12/2026)
// Une Saisie se joue aussi PAR LOT : la route POST RoutesEcransGeneres.Lots joue l'ECRIVAIN DE LA SAISIE UNITAIRE ligne par ligne, chacune
// dans sa transaction (EcrivainsEcrans.JouerLotAsync). Sur « Comptes annuels » (PROC_DCA), apres ses .gestes, l'exercice du 31/12/2023 que
// les dossiers du jeu n'ont pas : (a) la route refuse un lot illisible (vide, trop long, deux reperes egaux) -- jumeau : un lot au plafond
// passe -- et dit « sans ecrivain » ligne par ligne ; (b) « Vérifier » le lot rend, ligne par ligne, ce que le geste unitaire « Vérifier »
// rend (le meme ecrivain) et n'ecrit rien ; (c) « Valider le lot » ecrit les lignes acceptees ; la ligne refusee, au MILIEU, n'ecrit rien et
// n'annule pas celle d'avant ; (d) corrigee et relancee seule, elle s'ecrit ; (e) une ligne dont l'ecrivain LEVE est annulee seule, les
// autres gardent leur resultat ; (f) le pont envoie un lot plus long que le plafond par paquets, et rend chaque ligne dans l'ordre.
{
    const string CleNumero = "Dossier RCS › Numéro de gestion";
    var communesDca = new Dictionary<string, string> { ["Exercices › Date de clôture"] = "2023-12-31", ["Exercices › Date d'arrivée"] = "2026-11-02" };
    LigneLot LigneDca(string cle, string numero) => new(cle, [], new Dictionary<string, string> { [CleNumero] = numero });
    var lotDca = new LotGestes(TypeGeste.Creer, communesDca, [LigneDca("L1", "2001B26001"), LigneDca("L2", "2001B26099"), LigneDca("L3", "2001B26003")]);
    const string Introuvable = "Aucun dossier RCS ne porte le numéro « 2001B26099 » dans la base du greffe.";
    const string Deposes2023 = "SELECT COUNT(*) FROM rcs.Exercice WHERE DateCloture = '20231231' AND EstDepose = 1";
    const string DemandesDca = "SELECT COUNT(*) FROM rcs.DemandeLiee WHERE CodeFonction = 'DCA'";
    async Task<(HttpStatusCode Statut, ResultatLot? R)> JouerLot(LotGestes lot, string code = "PROC_DCA")
    {
        var reponse = await http.PostAsJsonAsync(RoutesEcransGeneres.LotsPour(Greffe, code), lot, json);
        return (reponse.StatusCode, reponse.IsSuccessStatusCode ? await reponse.Content.ReadFromJsonAsync<ResultatLot>(json) : null);
    }
    static string Resume(ResultatGeste? r) => r is null ? "illisible"
        : $"{(r.SansEcrivain ? "sans-ecrivain" : r.Fait ? "fait" : r.ControlesPasses ? "verifie" : "refuse")} « {r.Message} »"
          + (r.Erreurs.Length == 0 ? "" : $" [{string.Join(" / ", r.Erreurs.Select(e => $"{e.Champ} = {e.Message}"))}]");
    static string Lignes(ResultatLot? r) => r is null ? "illisible" : string.Join(" | ", r.Lignes.Select(l => $"{l.Cle} {Resume(l.Resultat)}"));

    // (a) La route : sans session 401 ; vide, au-dela du plafond, deux reperes egaux : 400, rien joue ; jumeau : un lot AU plafond, 200,
    // une ligne rendue par ligne envoyee. Sans ecrivain : chaque ligne le dit.
    var journalAvantLot = await Valeur("SELECT COUNT(*) FROM soc.Journal");
    var lotAnonyme = await anonyme.PostAsJsonAsync(RoutesEcransGeneres.LotsPour(Greffe, "PROC_DCA"), lotDca, json);
    var (statutVide, _) = await JouerLot(lotDca with { Lignes = [] });
    var (statutTrop, _) = await JouerLot(lotDca with { Lignes = [.. Enumerable.Range(1, LotGestes.Plafond + 1).Select(i => LigneDca($"T{i}", "2001B26099"))] });
    var (statutDouble, _) = await JouerLot(lotDca with { Lignes = [LigneDca("L1", "2001B26099"), LigneDca("L1", "2001B26098")] });
    var (statutPlein, plein) = await JouerLot(lotDca with { Lignes = [.. Enumerable.Range(1, LotGestes.Plafond).Select(i => LigneDca($"P{i}", "2001B26099"))] });
    var (statutSans, sans) = await JouerLot(lotDca, "PROC_SANS_ECRIVAIN");
    Exiger(lotAnonyme.StatusCode == HttpStatusCode.Unauthorized && statutVide == HttpStatusCode.BadRequest && statutTrop == HttpStatusCode.BadRequest
           && statutDouble == HttpStatusCode.BadRequest && statutPlein == HttpStatusCode.OK && plein?.Lignes.Length == LotGestes.Plafond
           && plein.Lignes.All(l => l.Resultat is { Fait: false, Message: Introuvable }) && statutSans == HttpStatusCode.OK
           && sans?.Lignes.Select(l => l.Cle).SequenceEqual(["L1", "L2", "L3"]) == true && sans.Lignes.All(l => l.Resultat.SansEcrivain)
           && await Valeur("SELECT COUNT(*) FROM soc.Journal") == journalAvantLot,
        $"route du lot : sans session {(int)lotAnonyme.StatusCode}, vide {(int)statutVide}, {LotGestes.Plafond + 1} lignes {(int)statutTrop}, reperes egaux " +
        $"{(int)statutDouble} ; jumeau {LotGestes.Plafond} lignes {(int)statutPlein} ({plein?.Lignes.Length} rendues) ; sans ecrivain : {Lignes(sans)}");

    // (b) « Vérifier » le lot = le geste unitaire « Vérifier » de chaque ligne, par le meme ecrivain ; rien d'ecrit.
    var demandesAvantLot = await Valeur(DemandesDca);
    var (statutVerif, verif) = await JouerLot(lotDca with { Verifier = true });
    var unitaires = new List<ResultatGeste?>();
    foreach (var l in lotDca.Lignes)
        unitaires.Add(await (await http.PostAsJsonAsync(RoutesEcransGeneres.GestesPour(Greffe, "PROC_DCA"), lotDca.GesteDe(l) with { Verifier = true }, json))
            .Content.ReadFromJsonAsync<ResultatGeste>(json));
    Exiger(statutVerif == HttpStatusCode.OK && verif?.Lignes.Select(l => l.Cle).SequenceEqual(["L1", "L2", "L3"]) == true
           && verif.Lignes.Select(l => Resume(l.Resultat)).SequenceEqual(unitaires.Select(Resume))
           && verif.Lignes[0].Resultat.ControlesPasses && verif.Lignes[2].Resultat.ControlesPasses
           && verif.Lignes[1].Resultat is { Fait: false, ControlesPasses: false, Message: Introuvable }
           && await Valeur(DemandesDca) == demandesAvantLot && await Valeur(Deposes2023) == "0"
           && await Valeur("SELECT COUNT(*) FROM soc.Journal") == journalAvantLot,
        $"PROC_DCA, « Vérifier » le lot : chaque ligne rend ce que rend son geste unitaire (le meme ecrivain), rien d'ecrit -- {Lignes(verif)}");

    // (c) « Valider le lot » : L1 et L3 ecrites, L2 refusee au milieu sans rien ecrire ni annuler L1.
    var (statutLot, ecrit) = await JouerLot(lotDca);
    Exiger(statutLot == HttpStatusCode.OK && ecrit?.Lignes is [{ Cle: "L1", Resultat.Fait: true }, { Cle: "L2", Resultat: { Fait: false, Message: Introuvable } }, { Cle: "L3", Resultat.Fait: true }]
           && int.Parse(await Valeur(DemandesDca)) == int.Parse(demandesAvantLot) + 2 && await Valeur(Deposes2023) == "2"
           && await Valeur("SELECT COUNT(*) FROM rcs.Exercice WHERE DateCloture = '20231231' AND IdDossier = 2601001 AND EstDepose = 1") == "1"
           && int.Parse(await Valeur("SELECT COUNT(*) FROM soc.Journal")) >= int.Parse(journalAvantLot) + 2,
        $"PROC_DCA, « Valider le lot » : deux depots ecrits (demandes DCA {demandesAvantLot} -> {await Valeur(DemandesDca)}, exercices du 31/12/2023 " +
        $"deposes : {await Valeur(Deposes2023)}), la ligne refusee au milieu n'ecrit rien et n'annule pas la premiere -- {Lignes(ecrit)}");

    // (d) La ligne refusee, corrigee (un dossier qui existe), relancee SEULE : elle s'ecrit.
    var (statutRelance, relance) = await JouerLot(lotDca with { Lignes = [LigneDca("L2", "2001B26005")] });
    Exiger(statutRelance == HttpStatusCode.OK && relance?.Lignes is [{ Cle: "L2", Resultat.Fait: true }] && await Valeur(Deposes2023) == "3",
        $"PROC_DCA, la ligne refusee corrigee puis relancee seule s'ecrit -- {Lignes(relance)}");

    // (e) Une ligne dont l'ecrivain LEVE (base, ecrivain) : sa transaction est annulee (son ecriture n'est pas restee), elle est signalee, et
    // les lignes d'avant et d'apres gardent leur resultat ecrit.
    await using (var cn = new SqlConnection(greffe.Connexion))
    {
        await cn.OpenAsync();
        var idAgent = int.Parse(await Valeur($"SELECT Id FROM soc.Compte WHERE CompteWindows = '{Agent}'"));
        var signalees = new List<string>();
        var journalAvantCasse = await Valeur("SELECT COUNT(*) FROM soc.Journal");
        var casse = await EcrivainsEcrans.JouerLotAsync(new EcrivainQuiCasse(), cn,
            new LotGestes(TypeGeste.Creer, new Dictionary<string, string>(),
                [new("A", [], new Dictionary<string, string>()), new("B", [], new Dictionary<string, string> { ["casse"] = "oui" }),
                 new("C", [], new Dictionary<string, string>())]),
            new RigV3.Serveur.Socle.Comptes.Appelant(idAgent, Agent, "Banc", false, false, false), () => DateTime.Now,
            new RigV3.Serveur.Numerotation.Compteur.DistributeurNumeros(), (l, e) => signalees.Add($"{l.Cle} : {e.Message}"), CancellationToken.None);
        Exiger(casse.Lignes is [{ Cle: "A", Resultat.Fait: true }, { Cle: "B", Resultat: { Fait: false } b }, { Cle: "C", Resultat.Fait: true }]
               && b.Message == "Rien n'est enregistré pour cette ligne : le serveur a rencontré une erreur (panne du banc)."
               && signalees.SequenceEqual(["B : panne du banc"])
               && await Valeur($"SELECT EtatDca FROM rcs.Exercice WHERE Id = {EcrivainQuiCasse.Exercice}") == "00"
               && int.Parse(await Valeur("SELECT COUNT(*) FROM soc.Journal")) == int.Parse(journalAvantCasse) + 2,
            $"lot, une ligne dont l'ecrivain leve : annulee seule (son ecriture n'est pas restee), signalee, les autres ecrites -- {Lignes(casse)}");
    }

    // (g) Le mode par lot de l'IMMATRICULATION (PROC_IMMAT, lot 29 du plan-0b5d53ce, 05/12/2026) : trois demandes qui ne s'immatriculent pas
    // (B1_T au transfert, A1_C pas encore repris, une demande deja validee) jouees en lot. Chaque ligne rend ce que rend son geste unitaire
    // « Verifier » ; « Valider le lot » refuse les trois, chacune par son nom sur sa ligne, et n'ecrit rien (ni journal, ni facture). Une creation
    // qui s'ecrit par lot n'est pas prouvee ici : son ecriture est celle du geste unitaire (PROC_IMMAT.gestes, blocs 8 et 10).
    {
        const string CleDemandeImmat = "Demande reçue › N° de la demande";
        var communesImmat = new Dictionary<string, string> { ["Facturation › Client à facturer"] = "L11DEPOT" };
        LigneLot LigneImmat(string cle, string numero) => new(cle, [], new Dictionary<string, string> { [CleDemandeImmat] = numero });
        var lotImmat = new LotGestes(TypeGeste.Creer, communesImmat,
            [LigneImmat("L1", "D2611001014"), LigneImmat("L2", "D2611001007"), LigneImmat("L3", "D2611001003")]);
        var journalAvantImmat = await Valeur("SELECT COUNT(*) FROM soc.Journal");
        var facturesAvantImmat = await Valeur("SELECT COUNT(*) FROM v2.FACTURE");
        var (statutVerifImmat, verifImmat) = await JouerLot(lotImmat with { Verifier = true }, "PROC_IMMAT");
        var unitairesImmat = new List<ResultatGeste?>();
        foreach (var l in lotImmat.Lignes)
            unitairesImmat.Add(await (await http.PostAsJsonAsync(RoutesEcransGeneres.GestesPour(Greffe, "PROC_IMMAT"), lotImmat.GesteDe(l) with { Verifier = true }, json))
                .Content.ReadFromJsonAsync<ResultatGeste>(json));
        Exiger(statutVerifImmat == HttpStatusCode.OK && verifImmat?.Lignes.Select(l => l.Cle).SequenceEqual(["L1", "L2", "L3"]) == true
               && verifImmat.Lignes.Select(l => Resume(l.Resultat)).SequenceEqual(unitairesImmat.Select(Resume))
               && verifImmat.Lignes.All(l => l.Resultat is { Fait: false })
               && await Valeur("SELECT COUNT(*) FROM soc.Journal") == journalAvantImmat && await Valeur("SELECT COUNT(*) FROM v2.FACTURE") == facturesAvantImmat,
            $"PROC_IMMAT, « Vérifier » le lot : chaque ligne rend ce que rend son geste unitaire, rien d'écrit -- {Lignes(verifImmat)}");

        var (statutEcritImmat, ecritImmat) = await JouerLot(lotImmat, "PROC_IMMAT");
        Exiger(statutEcritImmat == HttpStatusCode.OK && ecritImmat?.Lignes.Select(l => l.Cle).SequenceEqual(["L1", "L2", "L3"]) == true
               && ecritImmat.Lignes.All(l => l.Resultat is { Fait: false })
               && ecritImmat.Lignes.Select(l => Resume(l.Resultat)).SequenceEqual(verifImmat!.Lignes.Select(l => Resume(l.Resultat)))
               && await Valeur("SELECT COUNT(*) FROM soc.Journal") == journalAvantImmat && await Valeur("SELECT COUNT(*) FROM v2.FACTURE") == facturesAvantImmat,
            $"PROC_IMMAT, « Valider le lot » : trois refus, chacun nommé sur sa ligne, rien d'écrit (journal et factures inchangés) -- {Lignes(ecritImmat)}");
    }

    // (f-bis) Le mode par lot de la REPRISE (PROC_REPRIPM, lot 35 du plan-0b5d53ce, 08/12/2026) : trois demandes de reprise jouees en lot.
    // L1 (D2600731, a valider, dossier B1 2018B70006) passe : « Verifier » la rend sans rien ecrire, « Valider le lot » la reprend. L2 (D2600706,
    // dossier A1) et L3 (D2600702, deja validee) sont refusees, chacune sur son champ rouge. Une transaction par ligne : seule L1 ecrit.
    {
        const string CleDemandeReprise = "Demande reçue › N° de la demande";
        LigneLot LigneReprise(string cle, string numero) => new(cle, [], new Dictionary<string, string> { [CleDemandeReprise] = numero });
        var lotReprise = new LotGestes(TypeGeste.Creer, new Dictionary<string, string> { ["Éditions › Sans lettre d'envoi"] = "true" },
            [LigneReprise("L1", "D2600731"), LigneReprise("L2", "D2600706"), LigneReprise("L3", "D2600702")]);
        // Cochées dans la liste, les trois lignes apportent au lot le numéro de LEUR demande (LigneLue.Saisies, lot 19) : sans lui, la ligne du lot
        // restait vide (l'écran ne reconnaît ni « D2600731 » ni « 2018 B 70006 » comme un numéro à reprendre).
        var listeReprises = await http.GetFromJsonAsync<LignesEcran>(RoutesEcransGeneres.Pour(Greffe, "PROC_REPRIPM"), json);
        string Apporte(string demande) => listeReprises?.Lignes.SingleOrDefault(l => l.Precisions.Contains($"Demande {demande} ", StringComparison.Ordinal))
            ?.Saisies.GetValueOrDefault(CleDemandeReprise) ?? "(rien)";
        Exiger(Apporte("D2600731") == "D2600731" && Apporte("D2600706") == "D2600706" && Apporte("D2600702") == "D2600702",
            $"PROC_REPRIPM : chaque ligne de la liste apporte au lot le numéro de sa demande (D2600731 -> {Apporte("D2600731")}, D2600706 -> {Apporte("D2600706")}, D2600702 -> {Apporte("D2600702")})");
        var journalAvantReprise = await Valeur("SELECT COUNT(*) FROM soc.Journal");
        var (statutVerifReprise, verifReprise) = await JouerLot(lotReprise with { Verifier = true }, "PROC_REPRIPM");
        Exiger(statutVerifReprise == HttpStatusCode.OK && verifReprise?.Lignes.Select(l => l.Cle).SequenceEqual(["L1", "L2", "L3"]) == true
               && verifReprise.Lignes[0].Resultat is { Fait: false, ControlesPasses: true }
               && verifReprise.Lignes[1].Resultat is { Fait: false, ControlesPasses: false }
               && verifReprise.Lignes[2].Resultat is { Fait: false, ControlesPasses: false }
               && await Valeur("SELECT COUNT(*) FROM soc.Journal") == journalAvantReprise
               && await Valeur("SELECT Etat FROM rcs.DemandeLiee WHERE NumeroDemande = 'D2600731'") == "Q",
            $"PROC_REPRIPM par lot, « Vérifier » : {Lignes(verifReprise)} -- rien d'écrit");

        var alerteAvantLot = await NombreAlerte223();
        var (statutEcritReprise, ecritReprise) = await JouerLot(lotReprise, "PROC_REPRIPM");
        var refusL2 = ecritReprise?.Lignes[1].Resultat;
        var refusL3 = ecritReprise?.Lignes[2].Resultat;
        Exiger(statutEcritReprise == HttpStatusCode.OK && ecritReprise?.Lignes.Select(l => l.Cle).SequenceEqual(["L1", "L2", "L3"]) == true
               && ecritReprise.Lignes[0].Resultat is { Fait: true }
               && refusL2 is { Fait: false } && refusL2.Erreurs.Any(e => e.Champ == "Dossier RCS › Numéro de gestion")
               && refusL3 is { Fait: false } && refusL3.Erreurs.Any(e => e.Champ == "Demande reçue › N° de la demande")
               && await Valeur("SELECT Etat FROM rcs.DemandeLiee WHERE NumeroDemande = 'D2600731'") == "V"
               && await Valeur("SELECT Etat FROM rcs.DemandeLiee WHERE NumeroDemande = 'D2600706'") == "Q"
               && int.Parse(await Valeur("SELECT COUNT(*) FROM soc.Journal")) > int.Parse(journalAvantReprise),
            $"PROC_REPRIPM par lot, « Valider le lot » : {Lignes(ecritReprise)} -- seule L1 ecrite, journal {journalAvantReprise} -> {await Valeur("SELECT COUNT(*) FROM soc.Journal")}");
        // L'alerte 223 (REPRIPM a valider) ne compte, comme RIG v2, que les reprises qui ont un historique RBE : D2600707, que le lot ne touche
        // pas. Aucune des trois lignes du lot n'en a un. La case « Sans lettre d'envoi », cochee au lot,
        // retire la lettre EFORMA1_1_IMP de cette reprise (le jeu PROC_REPRIPM.gestes, bloc 1, la garde avec sa lettre).
        var alerteApresLot = await NombreAlerte223();
        Exiger(alerteAvantLot == 1 && alerteApresLot == 1,
            $"alerte 223 (REPRIPM à valider) : {alerteAvantLot} -> {alerteApresLot} ; seule D2600707, qui a un historique RBE, y compte avant et après le lot");
        Exiger(await Valeur("SELECT COUNT(*) FROM v2.LIGNE_EDITION AS l JOIN rcs.DemandeLiee AS d ON d.Id = l.LGEDT_ID_DMND WHERE d.NumeroDemande = 'D2600731' AND l.LGEDT_CODE_MODELE_DOC = 'EFORMA1_1_IMP'") == "0",
            "la case « Sans lettre d'envoi » du lot retire la lettre EFORMA1_1_IMP de la reprise D2600731");
    }

    // (f) Le pont : un lot plus long que le plafond part par paquets, chaque ligne rendue dans l'ordre ; sans serveur, chaque ligne dit la
    // demonstration ; un ecran qui n'est pas une Saisie ne se traite pas par lot. Les lignes paires : ALPHA, facturable (son depot de (c) a
    // un client), sur un exercice 2022 qu'elle n'a pas -- pas DELTA, que la facture d'un depot (lot 3) refuse faute de client.
    var longLot = new LotGestes(TypeGeste.Creer, new Dictionary<string, string>(communesDca) { ["Exercices › Date de clôture"] = "2022-12-31" },
        [.. Enumerable.Range(1, LotGestes.Plafond + 2).Select(i => LigneDca($"P{i}", i % 2 == 0 ? "2001B26099" : "2001B26001"))]) { Verifier = true };
    var parPont = await EcranGenere.LotAsync(client, Greffe, "PROC_DCA", "Guichet", longLot);
    var sansServeur = await EcranGenere.LotAsync(null, Greffe, "PROC_DCA", "Guichet", lotDca);
    var pasUneSaisie = await EcranGenere.LotAsync(client, Greffe, corriger.Code, corriger.Groupes[0], lotDca);
    Exiger(parPont.Lignes.Select(l => l.Cle).SequenceEqual(longLot.Lignes.Select(l => l.Cle))
           && parPont.Lignes.Where((_, i) => i % 2 == 1).All(l => l.Resultat.Message == Introuvable)
           && parPont.Lignes.Where((_, i) => i % 2 == 0).All(l => l.Resultat is { Fait: false, ControlesPasses: true })
           && sansServeur.Lignes.All(l => l.Resultat.SansEcrivain)
           && pasUneSaisie.Lignes.All(l => l.Resultat is { Fait: false, SansEcrivain: false } r && r.Message.EndsWith("ne se traite pas par lot : rien n'est enregistré.", StringComparison.Ordinal)),
        $"pont, lot de {longLot.Lignes.Length} lignes en paquets de {LotGestes.Plafond} : {parPont.Lignes.Length} resultats dans l'ordre " +
        $"({string.Join(" / ", parPont.Lignes.Select(l => Resume(l.Resultat)).Distinct())}) ; sans serveur : {Lignes(sansServeur)} ; « {corriger.Titre} » ({corriger.Forme}) : {Resume(pasUneSaisie.Lignes[0].Resultat)}");

    // (g) UNE demande de lot pour tout le lot (« Dépôts PC en masse », decision du chef, option b, lot 8 du plan-0b5d53ce ; PROC_DEPPCM.cs:41-60) :
    // un lot de 3 lignes dont la 1re refusee = 1 demande de lot, 1 liste LDEPPCM, 2 demandes filles rattachees, les 2 numeros de PC au libelle
    // source de la liste ; un 2e paquet du MEME lot (meme identifiant) s'y rattache encore ; jumeau : un AUTRE lot a sa demande de lot a lui.
    LigneLot LignePc(string cle, string numero, string date) => new(cle, [], new Dictionary<string, string>
        { ["Numéro de PC › Numéro de PC"] = numero, ["Événement › Code événement"] = "D15SAI", ["Événement › Date"] = date });
    const string LotsDeppcm = "SELECT COUNT(*) FROM rcs.DemandeLiee WHERE CodeFonction = 'DEPPCM' AND IdDemandeMere IS NULL";
    const string DernierLot = """
        SELECT CONCAT((SELECT COUNT(*) FROM rcs.DemandeLiee AS f WHERE f.IdDemandeMere = m.Id), '|',
                      (SELECT COUNT(*) FROM v2.DEMANDE_EDITION AS e WHERE e.DMNED_ID_DMND = m.Id), '|',
                      (SELECT MAX(e.DMNED_LIBELLE_SOURCE) FROM v2.DEMANDE_EDITION AS e WHERE e.DMNED_ID_DMND = m.Id AND e.DMNED_LIBELLE_DOCUMENT = 'Liste des dépôts PC crées'))
        FROM rcs.DemandeLiee AS m WHERE m.Id = (SELECT MAX(Id) FROM rcs.DemandeLiee WHERE CodeFonction = 'DEPPCM' AND IdDemandeMere IS NULL)
        """;
    // Les parametres de generation de la liste (PROC_DEPPCM.cs:41-84) : GreffeNom (TYPE_GREFFE + PARAM_EDITIONS de PROC_DEP.sql), HAS_OBSERVATION,
    // NUM_DEMANDE = la demande du lot, SQL = la requete des depots du lot (chaque ligne ecrite y ajoute son numero source), TitreEtat.
    const string ParametresLot = """
        SELECT CONCAT(CASE WHEN g.p LIKE '<PARAMETRES GreffeNom="Greffe du Tribunal de Commerce du Banc" HAS_OBSERVATION="0" NUM_DEMANDE="'
                                         + RTRIM(m.NumeroDemande) + '" SQL="select %' THEN 'tete' ELSE 'tete ' + ISNULL(g.p, '?') END, '|',
                      (SELECT COUNT(*) FROM jeu.DepotProcedureV2 AS dp WHERE CHARINDEX('''' + dp.DPTPC_NUMERO_SOURCE + '''', g.p) > 0), '|',
                      CASE WHEN g.p LIKE '%where %DPTPC_NUMERO_SOURCE% in (''%'', ''%'', ''%'')" TitreEtat="Liste des dépôts PC créés" />' THEN 'titre' ELSE 'titre?' END)
        FROM rcs.DemandeLiee AS m
        CROSS APPLY (SELECT MAX(e.DMNED_PARAMETRE_GENERATION) AS p FROM v2.DEMANDE_EDITION AS e
                     WHERE e.DMNED_ID_DMND = m.Id AND e.DMNED_LIBELLE_DOCUMENT = 'Liste des dépôts PC crées') AS g
        WHERE m.Id = (SELECT MAX(Id) FROM rcs.DemandeLiee WHERE CodeFonction = 'DEPPCM' AND IdDemandeMere IS NULL)
        """;
    var lotsAvant = int.Parse(await Valeur(LotsDeppcm));
    var lotPc = new LotGestes(TypeGeste.Creer, new Dictionary<string, string>(),
        [LignePc("M1", "1990P99999", "2026-11-05"), LignePc("M2", "1990P14102", "2026-11-05"), LignePc("M3", "1990P14102", "2026-11-06")])
        { Identifiant = "banc-lot-deppcm-1" };
    var (statutPc, ecritPc) = await JouerLot(lotPc, "PROC_DEPPCM");
    var lotsApres = int.Parse(await Valeur(LotsDeppcm));
    var leLot = await Valeur(DernierLot);
    var (statutPaquet2, paquet2) = await JouerLot(lotPc with { Lignes = [LignePc("M4", "1990P14102", "2026-11-08")] }, "PROC_DEPPCM");
    var leLotPaquet2 = await Valeur(DernierLot);
    var parametresLot = await Valeur(ParametresLot);
    var lotsPaquet2 = int.Parse(await Valeur(LotsDeppcm));
    var (statutAutre, autre) = await JouerLot(lotPc with { Identifiant = "banc-lot-deppcm-2", Lignes = [LignePc("N1", "1990P14102", "2026-11-10")] }, "PROC_DEPPCM");
    var leLotAutre = await Valeur(DernierLot);
    Exiger(statutPc == HttpStatusCode.OK && ecritPc?.Lignes is [{ Cle: "M1", Resultat.Fait: false }, { Cle: "M2", Resultat.Fait: true }, { Cle: "M3", Resultat.Fait: true }]
           && ecritPc.Lignes[0].Resultat.Message == "Aucune procédure collective ne porte le numéro « 1990P99999 » dans la base du greffe."
           && lotsApres == lotsAvant + 1 && leLot == "2|1|1990P14102, 1990P14102"
           && ecritPc.Lignes[2].Resultat.Message.Contains("rattaché à la demande du lot", StringComparison.Ordinal)
           && statutPaquet2 == HttpStatusCode.OK && paquet2?.Lignes is [{ Resultat.Fait: true }] && lotsPaquet2 == lotsApres
           && leLotPaquet2 == "3|1|1990P14102, 1990P14102, 1990P14102" && parametresLot == "tete|3|titre"
           && statutAutre == HttpStatusCode.OK && autre?.Lignes is [{ Resultat.Fait: true }] && int.Parse(await Valeur(LotsDeppcm)) == lotsApres + 1
           && leLotAutre == "1|1|1990P14102",
        $"PROC_DEPPCM par lot : 3 lignes dont 1 refusee -> demandes de lot {lotsAvant} -> {lotsApres}, filles|editions|libelle de la liste du lot = {leLot} ; " +
        $"2e paquet du meme lot : {leLotPaquet2} (lots {lotsPaquet2}), parametres de la liste {parametresLot} ; autre lot : {leLotAutre} -- {Lignes(ecritPc)} | {Lignes(paquet2)} | {Lignes(autre)}");
}

// ============================================================ 3d-bis. LA FICHE « PROCEDURE COLLECTIVE » PAR LOT (lot 30 du plan-0b5d53ce, 07/12/2026)
// La fiche se modifie aussi PAR LOT (route POST RoutesEcransGeneres.Lots, meme ecrivain, une transaction par ligne, valeurs communes du lot
// et valeurs propres a la ligne) : (a) un lot melé : deux PC au forfait refusees (sans adresse, sans entreprise : champ en rouge sur leur
// ligne), la PC au forfait complete ecrite, la PC facturee ecrite avec ses articles SUR SA LIGNE -- chaque ligne a son resultat, et un refus
// n'annule pas les autres ; (b) « Vérifier » le MEME lot (date autre) : ses controles passent ligne par ligne, rien n'est ecrit.
{
    const string CleDateMpc = "Procédure › Date de cessation des paiements", CleArticlesMpc = "Facturation › Articles";
    const string AdresseMpc = "L'adresse de la PC n'est pas renseignée. Veuillez saisir au moins un établissement avec une adresse.";
    LigneLot LigneMpc(string cle, string id, Dictionary<string, string>? valeurs = null) => new(cle, [id], valeurs ?? new Dictionary<string, string>());
    async Task<(HttpStatusCode Statut, ResultatLot? R)> JouerLotMpc(LotGestes lot)
    {
        var reponse = await http.PostAsJsonAsync(RoutesEcransGeneres.LotsPour(Greffe, "PROC_MPC"), lot, json);
        return (reponse.StatusCode, reponse.IsSuccessStatusCode ? await reponse.Content.ReadFromJsonAsync<ResultatLot>(json) : null);
    }
    static string ResumeMpc(ResultatGeste r) => r.SansEcrivain ? "sans-ecrivain" : r.Fait ? "fait" : r.ControlesPasses ? "verifie" : "refuse";
    static string LignesMpc(ResultatLot? r) => r is null ? "illisible" : string.Join(" | ", r.Lignes.Select(l => $"{l.Cle} {ResumeMpc(l.Resultat)} « {l.Resultat.Message} »"
        + string.Concat(l.Resultat.Erreurs.Select(e => $" [{e.Champ} = {e.Message}]"))));
    const string Date = "2026-02-25";
    var communesMpc = new Dictionary<string, string> { [CleDateMpc] = Date };
    var lotMpc = new LotGestes(TypeGeste.Enregistrer, communesMpc,
    [
        LigneMpc("A", "P-1316104"),                                                       // au forfait, sans adresse : refuse
        LigneMpc("B", "P-1316106", new Dictionary<string, string> { ["Chiffres économiques › Nombre de créances"] = "5" }), // au forfait, complete : ecrit, avec son chiffre propre (lot 30)
        LigneMpc("D", "P-1316102", new Dictionary<string, string> { [CleArticlesMpc] = "21-42" }), // hors forfait, facturee : ecrite, sa facture
    ]);
    // Les factures du client 1316601 AVANT le lot : les blocs 50 a 53 de Apres/PROC_MPC.gestes (tiers payeur de la facture) en ajoutent, joues avant
    // cette section. Le lot doit en ecrire UNE de plus : la regle est « avant + 1 », pas un nombre fixe.
    var facturesAvantLot = await Valeur("SELECT COUNT(*) FROM v2.FACTURE WHERE FACTU_ID_CLIEN = 1316601");
    var (statutMpc, ecritMpc) = await JouerLotMpc(lotMpc);
    var dateA = await Valeur("SELECT ISNULL(CONVERT(varchar(8), PRCLL_DATE_CESS_PAIEMENT, 112), '-') FROM jeu.ProcedureCollectiveV2 WHERE PRCLL_ID_PRCLL = 1316104");
    var dateB = await Valeur("SELECT ISNULL(CONVERT(varchar(8), PRCLL_DATE_CESS_PAIEMENT, 112), '-') FROM jeu.ProcedureCollectiveV2 WHERE PRCLL_ID_PRCLL = 1316106");
    var dateD = await Valeur("SELECT ISNULL(CONVERT(varchar(8), PRCLL_DATE_CESS_PAIEMENT, 112), '-') FROM jeu.ProcedureCollectiveV2 WHERE PRCLL_ID_PRCLL = 1316102");
    var facturesD = await Valeur("SELECT COUNT(*) FROM v2.FACTURE WHERE FACTU_ID_CLIEN = 1316601");
    Exiger(statutMpc == HttpStatusCode.OK && ecritMpc?.Lignes is [{ Cle: "A", Resultat.Fait: false }, { Cle: "B", Resultat.Fait: true }, { Cle: "D", Resultat.Fait: true }]
           && ecritMpc.Lignes[0].Resultat.Message == AdresseMpc
           && ecritMpc.Lignes[0].Resultat.Erreurs is [{ Champ: "Établissements de la PC › Nouvelle adresse", Message: AdresseMpc }]
           && ecritMpc.Lignes[2].Resultat.Message.Contains("pour le client MPCDIV", StringComparison.Ordinal)
           && dateA == "-" && dateB == "20260225" && dateD == "20260225" && facturesD == (int.Parse(facturesAvantLot) + 1).ToString()
           && await Valeur("SELECT ISNULL(CONVERT(varchar(10), CHFPC_NB_CREANCES), '-') FROM jeu.ChiffresProcedureV2 WHERE CHFPC_ID_PRCLL = 1316106") == "5",
        $"PC par lot (le jeu pose les valeurs communes « {Date} ») : {LignesMpc(ecritMpc)} ; cessations relues A {dateA}, B {dateB}, D {dateD} ; " +
        $"factures au compte MPCDIV : {facturesD} (avant le lot : {facturesAvantLot})");

    // (b) « Vérifier » le meme lot, une AUTRE date : ses controles passent ligne par ligne, et rien n'est ecrit (B reste au 25/02).
    var (statutVerif, verif) = await JouerLotMpc(new LotGestes(TypeGeste.Enregistrer, new Dictionary<string, string> { [CleDateMpc] = "2026-02-26" },
        lotMpc.Lignes) { Verifier = true });
    var dateBVerif = await Valeur("SELECT ISNULL(CONVERT(varchar(8), PRCLL_DATE_CESS_PAIEMENT, 112), '-') FROM jeu.ProcedureCollectiveV2 WHERE PRCLL_ID_PRCLL = 1316106");
    var facturesVerif = await Valeur("SELECT COUNT(*) FROM v2.FACTURE WHERE FACTU_ID_CLIEN = 1316601");
    Exiger(statutVerif == HttpStatusCode.OK && verif?.Lignes is [{ Cle: "A", Resultat.Fait: false }, { Cle: "B", Resultat.ControlesPasses: true, Resultat.Fait: false }, { Cle: "D", Resultat.ControlesPasses: true, Resultat.Fait: false }]
           && dateBVerif == "20260225" && facturesVerif == facturesD,
        $"PC par lot, « Vérifier » : {LignesMpc(verif)} ; cessation de B relue {dateBVerif} (rien d'ecrit), factures MPCDIV {facturesVerif} (inchangees : {facturesD})");
}

// ============================================================ 3e. LA FACTURE DU COURRIER AUX DEBITEURS DE LA CLOTURE (lot 8 du plan-0b5d53ce)
// fix-ok: mesure le 03/12/2026 (lot 8) -- le controle de l'article lisait v2.LIGNE_FACTURE, que ni RIG v2 ni la V3 n'ecrivent (le banc a
// leve « Invalid object name 'v2.LIGNE_FACTURE' ») : les articles factures sont dans v2.ARTICLE_UTILISE (ARTUT_NUMERO_FACTURE,
// EcritureFactures.cs) ; puis le message du refus sans client, rendu propre a l'ecran de la cloture (il n'a pas de champ client).
// « Clôture » (PROC_CLOT, ecran fait main, EcritureCloture.JouerAsync joue par le socle comme sa route) : FACTURATION enfoncé, chaque PC hors
// forfait est facturee sur sa demande CLOT (GenererFacture, OPE_SELECT_PC.cs:2352-2398) : les articles « P » de l'evenement (D15CLO : 26-2,
// hors forfait), au compte PC de la procedure (CHMCPT, son tiers payeur DEBITEUR deja cree par PROC_DEP.gestes, reutilise). Refus : une PC
// hors forfait SANS client, rien d'ecrit ; jumeau : la meme sans FACTURATION, ecrite sans facture.
{
    await Sql("""
        INSERT INTO soc.Reglage (Code, Libelle, Valeur) VALUES ('CLOT_EVE_PRO_INCITR', 'CLOT : évènement du courrier aux débiteurs', 'D15CLO');
        INSERT INTO jeu.TypeEvenementV2 (R_CODEEVEPRO_VALEUR, R_CODEEVEPRO_LIBELLE_ECRAN, R_CODEEVEPRO_TYPE_EVE_PRO) VALUES ('D15CLO', 'Courrier aux débiteurs du banc', 'C');
        INSERT INTO pcol.TypeEvenement (Code, EstActif) SELECT t.c, 0 FROM (VALUES ('D15CLO')) AS t (c) WHERE NOT EXISTS (SELECT 1 FROM pcol.TypeEvenement AS x WHERE x.Code = t.c);
        SET IDENTITY_INSERT fac.ArticleParEvenement ON;
        INSERT INTO fac.ArticleParEvenement (Id, TypeEvenement, Famille, CodeArticle, Nombre, Condition, Ordre)
            VALUES (1519951, 'D15CLO', 'P', '26-2', '1', '+HF', 1);
        SET IDENTITY_INSERT fac.ArticleParEvenement OFF;
        INSERT INTO jeu.ProcedureCollectiveV2 (PRCLL_ID_PRCLL, PRCLL_NUM_PC, PRCLL_NOM_AFFAIRE, PRCLL_FORFAIT_FACTURE, PRCLL_EXTERIEUR, PRCLL_ID_CLIEN,
            PRCLL_CODE_SOLUTION, PRCLL_DATE_SOLUTION, PRCLL_CODE_CLOTURE) VALUES
            (1519901, '1990P15199', 'CLOT FACTUREE', 0, 0, 1400601, 'S14', '20260115', NULL),
            (1519902, '1990P15198', 'CLOT SANS CLIENT', 0, 0, NULL, 'S14', '20260115', NULL);
        INSERT INTO jeu.EvenementV2 (EVNPR_ID_EVNPR, EVNPR_ID_PRCLL, EVNPR_CODE_EVE_PRO, EVNPR_DATE, EVNPR_SURVENU, EVNPR_DELAI_EXPIRE, EVNPR_DATE_MAXI)
            VALUES (1519911, 1519901, '4CLO', '20260115', 0, 0, DATEADD(DAY, 10, GETDATE())), (1519912, 1519902, '4CLO', '20260115', 0, 0, DATEADD(DAY, 10, GETDATE()));
        """);
    await using var cn = new SqlConnection(greffe.Connexion);
    await cn.OpenAsync();
    var idAgent = int.Parse(await Valeur($"SELECT Id FROM soc.Compte WHERE CompteWindows = '{Agent}'"));
    var agent = new RigV3.Serveur.Socle.Comptes.Appelant(idAgent, Agent, "Banc", false, false, false);
    Task<ResultatGeste> Courrier(int pc, bool facturer) => EcrivainsEcrans.JouerAsync(RigV3.Serveur.Socle.EcransMain.EcritureCloture.Ecran, "EcritureCloture",
        RigV3.Serveur.Socle.EcransMain.EcritureCloture.JouerAsync, cn,
        new GesteEcran(TypeGeste.Agir, [pc.ToString(System.Globalization.CultureInfo.InvariantCulture)],
            new Dictionary<string, string> { [RigV3.Contrats.EcransMain.RoutesCloture.ChampFacturer] = facturer ? "oui" : "non" }) { Nom = "Courrier aux débiteurs" },
        agent, DateTime.Now, new RigV3.Serveur.Numerotation.Compteur.DistributeurNumeros(), CancellationToken.None);
    const string DemandesClot = "SELECT COUNT(*) FROM rcs.DemandeLiee WHERE CodeFonction = 'CLOT'";
    const string FactureClot = """
        SELECT CONCAT(COUNT(*), '|', MAX(f.FACTU_ID_CLIEN), '|', MAX(d.NumeroIndicatif), '|', (SELECT COUNT(*) FROM fac.PayeurNomme WHERE IdClient = 1400601))
        FROM v2.FACTURE AS f JOIN rcs.DemandeLiee AS d ON d.NumeroDemande = f.FACTU_NUM_DEMANDE WHERE d.CodeFonction = 'CLOT'
        """;
    var clotAvant = int.Parse(await Valeur(DemandesClot));
    var sansClient = await Courrier(1519902, facturer: true);
    var clotApresRefus = int.Parse(await Valeur(DemandesClot));
    var sansFacture = await Courrier(1519902, facturer: false);
    var factureAvant = await Valeur(FactureClot);
    var facturee = await Courrier(1519901, facturer: true);
    var factureApres = await Valeur(FactureClot);
    var article = await Valeur("""
        SELECT MAX(RTRIM(a.ARTUT_CODE_ARTICLE)) FROM v2.ARTICLE_UTILISE AS a JOIN v2.FACTURE AS f ON f.FACTU_NUMERO_FACTURE = a.ARTUT_NUMERO_FACTURE
        JOIN rcs.DemandeLiee AS d ON d.NumeroDemande = f.FACTU_NUM_DEMANDE WHERE d.CodeFonction = 'CLOT'
        """);
    // Les deux courriers ecrits : chaque demande a son lien 2P (la PC) ET son lien 2V a SON evenement D15CLO (le second DOSSIER_DEMANDE
    // des demandes 4201573 et 4201574 de RIG_DEV, lu le 03/12/2026).
    var liens = await Valeur("""
        SELECT CONCAT(COUNT(DISTINCT d.Id), '|', COUNT(v.IdObjet))
        FROM rcs.DemandeLiee AS d JOIN jeu.DemandeObjet AS p ON p.IdDemande = d.Id AND p.Nature = 'Procedure'
        LEFT JOIN jeu.DemandeObjet AS v ON v.IdDemande = d.Id AND v.Nature = 'Evenement'
            AND EXISTS (SELECT 1 FROM jeu.EvenementV2 AS e WHERE CONVERT(varchar(20), e.EVNPR_ID_EVNPR) = v.Valeur
                        AND e.EVNPR_CODE_EVE_PRO = 'D15CLO' AND CONVERT(varchar(20), e.EVNPR_ID_PRCLL) = p.Valeur)
        WHERE d.CodeFonction = 'CLOT' AND p.Valeur IN ('1519901', '1519902')
        """);
    Exiger(sansClient is { Fait: false } && sansClient.Message.StartsWith("La PC n°1990P15198, facture : ", StringComparison.Ordinal)
           && sansClient.Message.Contains("n'a pas de client (compte PC) ; renseignez son compte PC", StringComparison.Ordinal) && clotApresRefus == clotAvant
           && sansFacture is { Fait: true } && !sansFacture.Message.Contains("facture", StringComparison.OrdinalIgnoreCase)
           && factureAvant.StartsWith("0|", StringComparison.Ordinal)
           && facturee is { Fait: true } && facturee.Message.Contains("PC 1990P15199 : facture n°", StringComparison.Ordinal)
           && factureApres == "1|1400601|1990P15199|1" && article == "26-2" && liens == "2|2",
        $"Clôture, courrier aux débiteurs facturé : sans client {sansClient.Message} (demandes CLOT {clotAvant} -> {clotApresRefus}) ; jumeau sans " +
        $"FACTURATION : {sansFacture.Message} ; facturé : {facturee.Message} ; facture|client|PC|payeurs = {factureAvant} -> {factureApres}, article {article} ; " +
        $"demandes|liens 2V a leur evenement = {liens}");
}

// ============================================================ 3f. LA MENTION D'OFFICE ET L'ENVOI BANQUE DE FRANCE D'UN DEPOT PC (lot 8 du plan-0b5d53ce)
// fix-ok: mesure le 03/12/2026 (lot 8) -- l'inscrit pose ici est retire a la fin ; un refus revient en HTTP non 2xx avec son ResultatGeste (lu « illisible ») : le corps est lu quel que soit le statut.
// « Dépôts d'événement PC » (PROC_DEP, MentionsOfficeV2 ; OPE_EVENEMENT RefreshAffichageMOF_BDF et ValidationSauver) sur deux PC posees
// ICI, apres les jeux (aucune liste relue n'en change) : 1519961 (1990P15196, non exterieure, ouverte le 01/11/2026, cessation 15/10/2026,
// dossier 1990B16101 et entreprise de PROC_NPC.sql, inscrit PM « NPC ALPHA SAS », liquidateur ABMDJ et son adresse) ; 1519962 (1990P15195,
// le meme dossier, SANS date). D15MOF (PROC_DEP.sql) : le texte calcule (tribunal du greffe, date, developpe, « Liquidateur judiciaire : »
// et l'adresse BODACC, cessation), la mention EDI_MOF du dossier, l'envoi EDI_BDF (code LJ1, action C, narratif + « Dénomination de
// l'entreprise : », type M, SIREN de l'entreprise, cessation). Refus, en rouge et sans rien ecrire : la PC sans date (« PC non ouverte ») ;
// D15MOFPA (texte a completer) ; jumeau de ce dernier : son texte saisi. L'inscrit PM et le SIREN poses ici sont retires a la fin.
{
    await Sql("""
        INSERT INTO jeu.InscritMoral (IdDossier, Denomination) VALUES (1516101, 'NPC ALPHA SAS');
        UPDATE rcs.Identite SET SirenDeclare = '516101000' WHERE Id = 1516101;
        INSERT INTO jeu.ProcedureCollectiveV2 (PRCLL_ID_PRCLL, PRCLL_NUM_PC, PRCLL_NOM_AFFAIRE, PRCLL_FORFAIT_FACTURE, PRCLL_EXTERIEUR, PRCLL_ID_CLIEN,
            PRCLL_ID_DSRCS, PRCLL_ID_RPRTR, PRCLL_DATE_OUVERTURE, PRCLL_DATE_CESS_PAIEMENT) VALUES
            (1519961, '1990P15196', 'NPC ALPHA SAS', 0, 0, 1400601, 1516101, 1516101, '20261101', '20261015'),
            (1519962, '1990P15195', 'NPC ALPHA SAS', 0, 0, 1400601, 1516101, 1516101, NULL, NULL);
        INSERT INTO jeu.MandataireDesigneV2 (GRRPC_ID_GRRPC, GRRPC_ID_MNDPC, GRRPC_ID_PRCLL, GRRPC_NUM_ORDRE, GRRPC_FONCTION_PC, GRRPC_FIN_MISSION) VALUES
            (1519981, 1516371, 1519961, 1, 'LIQ', 0);
        """);
    async Task<ResultatGeste?> Deposer(string pc, string code, string date, string? texte = null)
    {
        var valeurs = new Dictionary<string, string>
        {
            ["Procédure › Numéro de procédure"] = pc, ["Événement survenu › Code de l'événement"] = code, ["Événement survenu › Date"] = date,
        };
        if (texte is not null) valeurs["Événement survenu › Texte de la mention d'office"] = texte;
        var reponse = await http.PostAsJsonAsync(RoutesEcransGeneres.GestesPour(Greffe, "PROC_DEP"), new GesteEcran(TypeGeste.Creer, [], valeurs), json);
        return await reponse.Content.ReadFromJsonAsync<ResultatGeste>(json);
    }
    static string Lu(ResultatGeste? r) => r is null ? "illisible" : $"{(r.Fait ? "fait" : "refuse")} « {r.Message} »"
        + (r.Erreurs.Length == 0 ? "" : $" [{string.Join(" / ", r.Erreurs.Select(e => $"{e.Champ} = {e.Message}"))}]");
    const string Evenements = "SELECT COUNT(*) FROM jeu.EvenementV2 WHERE EVNPR_ID_PRCLL IN (1519961, 1519962)";
    const string Ouverte = "La procédure collective n'est pas ouverte or l'évènement doit générer une MOF, un envoi BDF ou une notification PC par EDI ce qui " +
                           "nécessite une procédure ouverte. Veuillez saisir une date d'ouverture, de sauvegarde, de rétablissement professionnel ou de " +
                           "traitement de sortie de crise dans la PC ou supprimer l'évènement.";
    const string ChampTexte = "Événement survenu › Texte de la mention d'office";
    var evenementsAvant = await Valeur(Evenements);
    var nonOuverte = await Deposer("1990P15195", "D15MOF", "2026-11-10");
    var aCompleter = await Deposer("1990P15196", "D15MOFPA", "2026-11-10");
    var evenementsApresRefus = await Valeur(Evenements);
    var mof = await Deposer("1990P15196", "D15MOF", "2026-11-10");
    const string TexteMof = "Jugement du Tribunal de Commerce du Banc en date du 10/11/2026 prononçant la liquidation judiciaire du banc - Liquidateur " +
                            "judiciaire : Maître MANDATAIRE NPC 3 Rue des Mandataires 38000 Grenoble - Date de cessation des paiements : 15/10/2026";
    var narratif = await Valeur("SELECT MAX(EVNPR_TEXTE_NARRATIF) FROM jeu.EvenementV2 WHERE EVNPR_ID_PRCLL = 1519961 AND EVNPR_CODE_EVE_PRO = 'D15MOF'");
    var ligneMof = await Valeur("""
        SELECT CONCAT(COUNT(*), '|', MAX(m.EDIMOF_NUM_GESTION), '|', MAX(m.EDIMOF_TYPE_MOF), '|', MAX(CONVERT(varchar(8), m.EDIMOF_DATE_EFFET, 112)), '|',
                      MAX(CONVERT(int, m.EDIMOF_XML_GENERE)), '|', MAX(CASE WHEN m.EDIMOF_TEXTE_MOF = e.EVNPR_TEXTE_NARRATIF THEN 'texte' ELSE 'autre' END))
        FROM v2.EDI_MOF AS m JOIN jeu.EvenementV2 AS e ON e.EVNPR_ID_EVNPR = m.EDIMOF_ID_EVEPRO WHERE m.EDIMOF_NUM_PC = '1990P15196' AND m.EDIMOF_CODE_EVE_PRO = 'D15MOF'
        """);
    var ligneBdf = await Valeur("""
        SELECT CONCAT(COUNT(*), '|', MAX(EDIBDF_CODE_JGT_BDF), '|', MAX(EDIBDF_CODE_ACTION), '|', MAX(EDIBDF_TYPE_ENTITE), '|', MAX(EDIBDF_NUM_SIREN), '|',
                      MAX(EDIBDF_NUM_GESTION), '|', MAX(CONVERT(varchar(8), EDIBDF_DATE_EFFET_JGT, 112)), '|', MAX(CONVERT(varchar(8), EDIBDF_DATE_CESS_PAIEMENT, 112)), '|',
                      MAX(EDIBDF_CODE_EVE_PRO_RIG), '|', MAX(REPLACE(SUBSTRING(EDIBDF_NARRATIF_JGT, CHARINDEX(CHAR(13), EDIBDF_NARRATIF_JGT), 200), CHAR(13) + CHAR(10), ' ¶ ')))
        FROM v2.EDI_BDF WHERE EDIBDF_NUM_PC = '1990P15196' AND EDIBDF_CODE_EVE_PRO_RIG = 'D15MOF'
        """);
    const string TexteSaisi = "Jugement du Tribunal de Commerce du Banc en date du 12/11/2026 autorisant la poursuite d'activité jusqu'au 12/05/2027.";
    var saisi = await Deposer("1990P15196", "D15MOFPA", "2026-11-12", TexteSaisi);
    var ligneSaisie = await Valeur("SELECT MAX(EDIMOF_TEXTE_MOF) FROM v2.EDI_MOF WHERE EDIMOF_NUM_PC = '1990P15196' AND EDIMOF_CODE_EVE_PRO = 'D15MOFPA'");
    await Sql("DELETE FROM rcs.DossierMorale WHERE IdDossier = 1516101; UPDATE rcs.Identite SET SirenDeclare = NULL WHERE Id = 1516101;");
    Exiger(nonOuverte is { Fait: false } && nonOuverte.Message == Ouverte && nonOuverte.Erreurs is [{ Champ: ChampTexte, Message: Ouverte }]
           && aCompleter is { Fait: false } && aCompleter.Message.StartsWith("Vous devez saisir les informations manquantes dans le texte de la mention d'office (texte " +
                                                                             "calculé : « VEUILLEZ COMPLETER LES INFORMATIONS SUIVANTES ET REVALORISER : Date de poursuite activité ¶ ", StringComparison.Ordinal)
           && aCompleter.Erreurs is [{ Champ: ChampTexte }] && evenementsApresRefus == evenementsAvant
           && mof is { Fait: true } && mof.Message.Contains("mention d'office au RCS posée sur 1990B16101 ; envoi Banque de France posé (1 ligne)", StringComparison.Ordinal)
           && narratif == TexteMof && ligneMof == "1|1990B16101|C|20261110|0|texte"
           && ligneBdf == "1|LJ1|C|M|516101000|1990B16101|20261110|20261015|D15MOF| ¶ Dénomination de l'entreprise : NPC ALPHA SAS"
           && saisi is { Fait: true } && ligneSaisie == TexteSaisi,
        $"PROC_DEP, mention d'office et envoi BDF : PC sans date {Lu(nonOuverte)} ; à compléter {Lu(aCompleter)} (événements {evenementsAvant} -> " +
        $"{evenementsApresRefus}) ; D15MOF {Lu(mof)} -- texte « {narratif} », EDI_MOF {ligneMof}, EDI_BDF {ligneBdf} ; texte saisi {Lu(saisi)} -> « {ligneSaisie} »");
}

// ============================================================ 3g. LE DEPOT SUR UNE PREVENTION (PROC_DEPPRV, DEPPR ; lot 8 du plan-0b5d53ce)
// « Factures » ouvert depuis l'accueil (PROC_FACTURE.cs:400-424, :646-668 ; lot 24 du plan-30d57fd7) : la facture dans une affaire neuve, par la route de
// l'écran (RoutesFactures.Facturer). Refusés, rien d'écrit : sans client, sans article, un article inconnu. Jumeau accepté : le même, complet.
async Task JouerFactureAffaireNeuveAsync()
{
    async Task<ResultatGeste?> Creer(string client, string articles, string sansImpression = "Non", string references = "", string attention = "")
        => await (await http.PostAsJsonAsync(RigV3.Contrats.EcransMain.RoutesEcransMain.Pour(RigV3.Contrats.EcransMain.RoutesFactures.Facturer, Greffe),
            new GesteEcran(TypeGeste.Creer, [], new Dictionary<string, string>
            {
                [RigV3.Contrats.EcransMain.RoutesFactures.ChampClient] = client, [RigV3.Contrats.EcransMain.RoutesFactures.ChampArticles] = articles,
                [RigV3.Contrats.EcransMain.RoutesFactures.ChampSansImpression] = sansImpression,
                [RigV3.Contrats.EcransMain.RoutesFactures.ChampReferences] = references, [RigV3.Contrats.EcransMain.RoutesFactures.ChampAttention] = attention,
            }), json)).Content.ReadFromJsonAsync<ResultatGeste>(json);
    const string Compte = "SELECT CONCAT((SELECT COUNT(*) FROM v2.FACTURE), '|', (SELECT COUNT(*) FROM rcs.Affaire), '|', (SELECT COUNT(*) FROM v2.DEMANDE_EDITION))";
    var avant = await Valeur(Compte);
    var sansClient = await Creer("", "26-2");
    var sansArticle = await Creer("L22CLIA", "");
    var inconnu = await Creer("L22CLIA", "ZZ-INCONNU");
    var tropLong = await Creer("L22CLIA", "26-2", references: new string('r', 101));
    Exiger(sansClient is { Fait: false } && sansClient.Erreurs.Any(e => e.Champ == "Client à facturer") && sansArticle is { Fait: false } && sansArticle.Erreurs.Any(e => e.Champ == "Articles")
           && inconnu is { Fait: false } && inconnu.Erreurs.Any(e => e.Champ == "Articles") && tropLong is { Fait: false } && await Valeur(Compte) == avant,
        $"facture d'une affaire neuve, refus sans rien ecrire : « {sansClient?.Message} » ; « {sansArticle?.Message} » ; « {inconnu?.Message} » ; « {tropLong?.Message} »");
    foreach (var (sansImpression, imprimee, references, attention) in new[] { ("Non", "1", new string('r', 100), "Service comptable"), ("Oui", "0", "", "") })
    {
        var fait = await Creer("L22CLIA", "26-2 x 3 · Article du banc", sansImpression, references, attention);
        var numero = fait?.Ids.FirstOrDefault() ?? "";
        var ecrit = await Valeur($"""
            SELECT CONCAT(d.CodeFonction, '|', d.Etat, '|', d.Nom, '|', CAST(d.EstFacturee AS int), '|', CASE WHEN d.IdArrivee IS NULL THEN 'sans' ELSE 'avec' END, ' arrivee|',
                   REPLACE(a.Libelle, CONVERT(char(10), GETDATE(), 105), 'JOUR'), '|', a.IdClient, '|', f.FACTU_ID_CLIEN, '|',
                   (SELECT STRING_AGG(CONCAT(u.ARTUT_CODE_ARTICLE, ' x ', u.ARTUT_QUANTITE), ',') FROM v2.ARTICLE_UTILISE AS u WHERE u.ARTUT_NUMERO_FACTURE = f.FACTU_NUMERO_FACTURE), '|',
                   (SELECT STRING_AGG(CONCAT(e.DMNED_CODE_ENTITE_SOURCE, ' ', e.DMNED_VALEUR_ID_SOURCE, ' ', e.DMNED_TYPE_DESTINATAIRE, ' ', CAST(e.DMNED_IMPRESSION AS int), ' ', CAST(e.DMNED_RECTO_VERSO AS int), ' ',
                           CASE WHEN e.DMNED_VALEUR_ID_DESTINATAIRE = CAST(e.DMNED_ID_INFDS AS varchar(20)) THEN 'adressee' ELSE 'sans destinataire' END), ',') FROM v2.DEMANDE_EDITION AS e WHERE e.DMNED_ID_DMND = d.Id), '|',
                   f.FACTU_REFERENCES_CLIENT, '|', f.FACTU_ALATTENTION)
            FROM v2.FACTURE AS f INNER JOIN rcs.Demande AS d ON d.NumeroDemande = f.FACTU_NUM_DEMANDE INNER JOIN rcs.Affaire AS a ON a.Id = d.IdAffaire
            WHERE f.FACTU_NUMERO_FACTURE = '{numero.Replace("'", "''")}'
            """);
        Exiger(fait is { Fait: true } && ecrit == $"FACT|V|GCOM ALPHA Anne|0|avec arrivee|Affaire créée le JOUR||2260201|26-2 x 3|FACTURE Facture à numéroter LIBRE {imprimee} 1 adressee|{references}|{attention}",
            $"facture d'une affaire neuve, impression {imprimee} : « {fait?.Message} » ; lu : {ecrit}");
    }
}

// « Dépôts d'événement PC » (PROC_DEP) sur une PREVENTION posee ICI, apres les jeux (aucune liste relue n'en change) : 1519971 (1990V15197,
// ouverte le 01/10/2026, compte prevention 1400601 de PROC_CHM.sql). RIG v2 : PROC_DEPPRV.cs (meme ETP_EVENEMENT, depot obligatoire, :38-42 ;
// facture DEPPR au compte prevention, :88-101), OPE_DEPOT.cs:254-256 (certificat DEPOT_PRV « Certificat de dépôt Prévention - n° »),
// EvenementProcedure.HF (:3989 : une prevention est hors forfait). Codes poses ici : D15PRV (categorie S5P, serie JD15R, certificat d'office ;
// article 26-2 « +HF »), D15PRVX (article a condition « +PM », que la V3 ne lit pas sur une prevention), D15PRVB (avec BODACC, que la V3 ne
// redige pas pour une prevention). Refus en rouge, rien d'ecrit : D15PRVB (le code), D15PRVX (Facturation › Articles), un texte de mention
// saisi (une prevention n'a pas de mention d'office, OPE_EVENEMENT.cs:1876). Jumeau accepte : D15PRV.
// En fonction pour jouer aussi en mise au point avec RIGV3_BANC_SEUL=PROC_DEP (comme la chaine maritime).
async Task JouerDepotPreventionAsync()
{
    await Sql("""
        INSERT INTO jeu.PreventionV2 (PREVE_ID_PREVE, PREVE_NUM_PRV, PREVE_NOM_AFFAIRE, PREVE_DATE_OUVERTURE, PREVE_ID_CLIEN) VALUES
            (1519971, '1990V15197', 'PRV DEPOT BANC', '20261001', 1400601);
        INSERT INTO jeu.TypeEvenementV2 (R_CODEEVEPRO_VALEUR, R_CODEEVEPRO_LIBELLE_ECRAN, R_CODEEVEPRO_TYPE_EVE_PRO, R_CODEEVEPRO_CATEGORIE_DEPOT,
            R_CODEEVEPRO_AVEC_DEPOT_PC, R_CODEEVEPRO_AVEC_PIECE_NUMERISE_PCPRV, R_CODEEVEPRO_DEVELOPPE_EDIT) VALUES
            ('D15PRV', 'Rapport du conciliateur du banc', '1', 'S5P', 1, 0, 'rapport du conciliateur du banc'),
            ('D15PRVX', 'Rapport à condition PM', '1', 'S5P', 1, 0, 'rapport à condition'),
            ('D15PRVB', 'Rapport avec BODACC', '1', 'S5P', 1, 0, 'rapport avec annonce');
        UPDATE jeu.TypeEvenementV2 SET R_CODEEVEPRO_AVEC_BODACC = 1 WHERE R_CODEEVEPRO_VALEUR = 'D15PRVB';
        INSERT INTO rcs.CategorieDepot (Code, TypeNumeroDepot, AvecCertificatDepot) VALUES ('S5P', 'JD15R', 1);
        INSERT INTO num.Compteur (Type, Annee, Structure, CodageAnnee, Lettre, TailleChrono, Debut) VALUES ('JD15R', 2026, 'LC', 4, 'DR15', 5, 1);
        INSERT INTO pcol.TypeEvenement (Code, EstActif) SELECT t.c, 0 FROM (VALUES ('D15PRV'), ('D15PRVX')) AS t (c) WHERE NOT EXISTS (SELECT 1 FROM pcol.TypeEvenement AS x WHERE x.Code = t.c);
        SET IDENTITY_INSERT fac.ArticleParEvenement ON;
        INSERT INTO fac.ArticleParEvenement (Id, TypeEvenement, Famille, CodeArticle, Nombre, Condition, Ordre) VALUES
            (1519991, 'D15PRV', 'P', '26-2', '1', '+HF', 1), (1519992, 'D15PRVX', 'P', '26-2', '1', '+PM', 1);
        SET IDENTITY_INSERT fac.ArticleParEvenement OFF;
        INSERT INTO v2.PARAMETRE_EDITION (PRMED_CODE, PRMED_LIBELLE, PRMED_CODE_MAQUETTE, PRMED_CODE_PROCESSUS, PRMED_TYPE_GENERATION) VALUES
            ('DEPOT_PRV', 'certificat de dépôt Prévention', '3801_DEPOT_PRV', 'EDIT_DEPOT', 'FUSION_RIG');
        """);
    async Task<ResultatGeste?> DeposerPrv(string code, string date, string? texte = null)
    {
        var valeurs = new Dictionary<string, string>
        {
            ["Procédure › Numéro de procédure"] = "1990V15197", ["Événement survenu › Code de l'événement"] = code, ["Événement survenu › Date"] = date,
        };
        if (texte is not null) valeurs["Événement survenu › Texte de la mention d'office"] = texte;
        var reponse = await http.PostAsJsonAsync(RoutesEcransGeneres.GestesPour(Greffe, "PROC_DEP"), new GesteEcran(TypeGeste.Creer, [], valeurs), json);
        return await reponse.Content.ReadFromJsonAsync<ResultatGeste>(json);
    }
    static string LuPrv(ResultatGeste? r) => r is null ? "illisible" : $"{(r.Fait ? "fait" : "refuse")} « {r.Message} »"
        + (r.Erreurs.Length == 0 ? "" : $" [{string.Join(" / ", r.Erreurs.Select(e => $"{e.Champ} = {e.Message}"))}]");
    const string EvenementsPrv = "SELECT COUNT(*) FROM jeu.EvenementV2 WHERE EVNPR_ID_PREVE = 1519971";
    var avant = await Valeur(EvenementsPrv);
    var bodacc = await DeposerPrv("D15PRVB", "2026-11-12");
    var conditionPm = await DeposerPrv("D15PRVX", "2026-11-12");
    var texteMention = await DeposerPrv("D15PRV", "2026-11-12", "Un texte de mention");
    var apresRefus = await Valeur(EvenementsPrv);
    var depot = await DeposerPrv("D15PRV", "2026-11-12");
    var demandePrv = await Valeur("""
        -- Deux liens comme RIG v2 : la prevention, et le depot que cite le certificat (66 DEPPR sur 67 depuis juin 2025, RIG_DEV).
        SELECT CONCAT(d.Etat, '|', RTRIM(d.NumeroIndicatif), '|', (SELECT STRING_AGG(dd.Nature, ',') WITHIN GROUP (ORDER BY dd.Nature) FROM jeu.DemandeObjet AS dd WHERE dd.IdDemande = d.Id),
                      '|', CONVERT(int, d.EstFacturee))
        FROM rcs.DemandeLiee AS d WHERE d.CodeFonction = 'DEPPR' AND d.NumeroIndicatif = '1990V15197'
        """);
    var evenementPrv = await Valeur("""
        SELECT CONCAT(e.EVNPR_CODE_EVE_PRO, '|', ISNULL(CONVERT(varchar(10), e.EVNPR_ID_PRCLL), '-'), '|', e.EVNPR_ID_PREVE, '|', p.DPTPC_NUM_DEPOT, '|',
                      p.DPTPC_CATEGORIE_DEPOT, '|', e.EVNPR_TEXTE)
        FROM jeu.DepotProcedureV2 AS p JOIN jeu.EvenementV2 AS e ON e.EVNPR_ID_EVNPR = p.DPTPC_ID_EVNPR WHERE e.EVNPR_ID_PREVE = 1519971
        """);
    var facturePrv = await Valeur("""
        SELECT CONCAT(f.FACTU_ID_CLIEN, '|', a.ARTUT_CODE_ARTICLE, ' x', a.ARTUT_QUANTITE, '|', a.ARTUT_COMMENTAIRE)
        FROM v2.FACTURE AS f JOIN rcs.DemandeLiee AS d ON d.NumeroDemande = f.FACTU_NUM_DEMANDE
        JOIN v2.ARTICLE_UTILISE AS a ON a.ARTUT_NUMERO_FACTURE = f.FACTU_NUMERO_FACTURE WHERE d.CodeFonction = 'DEPPR' AND d.NumeroIndicatif = '1990V15197'
        """);
    var certificatPrv = await Valeur("""
        SELECT CONCAT(e.DMNED_LIBELLE_DOCUMENT, '|', e.DMNED_CODE_ENTITE_SOURCE, '|', CONVERT(int, e.DMNED_ENVOI_AU_COFFRE), '|',
                      -- Le destinataire tel que RIG v2 l'enregistre (aucun certificat PC de RIG_DEV ne garde LISTE_ENTITE_DESTINATION) : le document interne.
                      CASE WHEN e.DMNED_PARAMETRE_GENERATION LIKE '<PARAMETRES HAS_OBSERVATION="0" NUM_DEMANDE="%" />' AND e.DMNED_TYPE_DESTINATAIRE = 'ENTITE'
                                AND e.DMNED_DESIGNATION_DESTINATAIRE = 'Document interne' AND e.DMNED_CODE_ENTITE_DESTINATAIRE IS NULL THEN 'interne' ELSE '?' END)
        FROM jeu.DepotProcedureV2 AS p JOIN v2.DEMANDE_EDITION AS e ON e.DMNED_VALEUR_ID_SOURCE = p.DPTPC_NUMERO_SOURCE WHERE p.DPTPC_NUM_DEPOT = 'DR1500001'
        """);
    const string ChampCode = "Événement survenu › Code de l'événement", ChampArticles = "Facturation › Articles",
                 ChampTexteMof = "Événement survenu › Texte de la mention d'office";
    Exiger(bodacc is { Fait: false } && bodacc.Erreurs is [{ Champ: ChampCode }] && bodacc.Message.Contains("ne rédige pas l'annonce d'un événement de prévention", StringComparison.Ordinal)
           && conditionPm is { Fait: false } && conditionPm.Erreurs is [{ Champ: ChampArticles }] && conditionPm.Message.Contains("« +PM »", StringComparison.Ordinal)
           && texteMention is { Fait: false } && texteMention.Erreurs is [{ Champ: ChampTexteMof }] && apresRefus == avant
           && depot is { Fait: true } && depot.Message.StartsWith("Dépôt DR1500001 enregistré dans la base du greffe sur la prévention 1990V15197 (D15PRV du 12/11/2026)", StringComparison.Ordinal)
           && depot.Message.Contains("certificat de dépôt Prévention - DR1500001 dans la file des éditions", StringComparison.Ordinal)
           && demandePrv == "V|1990V15197|DepotProcedure,Prevention|1"
           && evenementPrv == "D15PRV|-|1519971|DR1500001|S5P|Le 12/11/2026, rapport du conciliateur du banc"
           && facturePrv == "1400601|26-2 x1|1990V15197 PRV DEPOT BANC"
           && certificatPrv == "Certificat de dépôt Prévention - DR1500001|DEPOT_PC|0|interne",
        $"PROC_DEP sur une prevention : BODACC {LuPrv(bodacc)} ; condition +PM {LuPrv(conditionPm)} ; texte de mention {LuPrv(texteMention)} (evenements " +
        $"{avant} -> {apresRefus}) ; D15PRV {LuPrv(depot)} -- demande {demandePrv}, evenement {evenementPrv}, facture {facturePrv}, certificat {certificatPrv}");
}
await JouerDepotPreventionAsync();
{
    // (h) Une AUDIENCE par lot (lot 16 du plan-0b5d53ce, web/src/ecrans/formes/FormeAudience.tsx) : les audiences cochees de la preparation
    // d'audience partent une par ligne par le pont, chacune dans sa transaction, « Recalculer » en valeur commune -- l'audience absente
    // refusee SEULE, en rouge avec son message (la ligne), les deux autres renumerotees et tracees. Jumeau du refus : PROC_PREAUD.gestes,
    // bloc 1 (la meme audience absente, geste unitaire).
    var lotAudience = new LotGestes(TypeGeste.Decider, new Dictionary<string, string> { ["Recalculer les n° d'appel"] = "oui" },
        [new("A1", ["1703120"], new Dictionary<string, string>()), new("A2", ["1703999"], new Dictionary<string, string>()),
         new("A3", ["1703121"], new Dictionary<string, string>())]) { Nom = "Valider" };
    var journalAvantAudience = int.Parse(await Valeur("SELECT COUNT(*) FROM soc.Journal"));
    var parAudience = await EcranGenere.LotAsync(client, Greffe, "PROC_PREAUD", "Audiences", lotAudience);
    var journalApresAudience = int.Parse(await Valeur("SELECT COUNT(*) FROM soc.Journal"));
    Exiger(parAudience.Lignes is [{ Cle: "A1", Resultat.Fait: true }, { Cle: "A2", Resultat: { Fait: false } absente }, { Cle: "A3", Resultat.Fait: true }]
           && absente.Erreurs is [{ Id: "1703999", Message: "L'audience « 1703999 » n'est pas dans la base du greffe." }]
           && journalApresAudience == journalAvantAudience + 2,
        $"audience par lot (Preparation d'audience, par le pont) : une ligne refusee seule, les autres ecrites -- {string.Join(" | ", parAudience.Lignes.Select(l => $"{l.Cle} {(l.Resultat.Fait ? "fait" : "refuse")} {l.Resultat.Message}"))} ; " +
        $"journal {journalAvantAudience} -> {journalApresAudience}");
}

// ============================================================ 3e. LE REÇU DE L'ENCAISSEMENT D'UN DEPOT, ECRIT (lot 19 du plan-0b5d53ce, 04/12/2026)
// « Éditer un reçu » (OPE_FACTU_ENCAISS chkRecu ; PROC_FACTURE.cs:303-321) : le depot du bloc 59 de PROC_DCA.gestes (ZETA, exercice clos le
// 31/12/2023, client L3CPT, especes L12ESP), cette fois ECRIT. Joue ICI, apres tous les .gestes : un depot de plus parmi eux decalerait les
// numeros (factures, arrivees) de tous les jeux suivants. Le refus (reçu sans encaissement) est le bloc 58, son « Vérifier » le bloc 59.
// Attendu, compare au reçu 4448370 de RIG_DEV ecrit par RIG v2 (lu le 04/12/2026) : « Reçu de provision », maquette LOT2_RECU, processus
// EDIT_RECU, FUSION_RIG, IMPR, source ENCAISSEMENT et GUID de l'encaissement, destinataire ENCMT_DESIGNATION_PAYEUR, bloc « ligne|code postal
// localite », et l'adresse du reçu posee sur l'encaissement (ENCMT_RECU_ID_ADRBS : l'adresse de base 2603504 de L3CPT).
{
    const string Recus = "SELECT COUNT(*) FROM v2.DEMANDE_EDITION WHERE DMNED_CODE_ENTITE_SOURCE = 'ENCAISSEMENT'";
    const string DemandesZeta = "SELECT COUNT(*) FROM rcs.DemandeLiee WHERE IdDossier = 2601006 AND CodeFonction = 'DCA'";
    var recusAvant = await Valeur(Recus);
    var demandesZetaAvant = await Valeur(DemandesZeta);
    var journalAvantRecu = await Valeur("SELECT COUNT(*) FROM soc.Journal");
    var gesteRecu = new GesteEcran(TypeGeste.Creer, [], new Dictionary<string, string>
    {
        [GesteEcran.Cle("Dossier RCS", "Numéro de gestion")] = "2001B26006",
        [GesteEcran.Cle("Exercices", "Date de clôture")] = "2023-12-31",
        [GesteEcran.Cle("Exercices", "Date d'arrivée")] = "2026-11-04",
        [GesteEcran.Cle("Facturation", "Client à facturer")] = "L3CPT",
        [GesteEcran.Cle("Facturation", "Mode de paiement")] = "L12ESP",
        [GesteEcran.Cle("Facturation", "Éditer un reçu")] = "oui",
    });
    var reponseRecu = await http.PostAsJsonAsync(RoutesEcransGeneres.GestesPour(Greffe, "PROC_DCA"), gesteRecu, json);
    var recu = await reponseRecu.Content.ReadFromJsonAsync<ResultatGeste>(json);
    var demandeRecu = await Valeur("SELECT TOP (1) Id FROM rcs.DemandeLiee WHERE IdDossier = 2601006 AND CodeFonction = 'DCA' ORDER BY Id DESC");
    var lu = await Valeur($"""
        SELECT CONCAT(m.DMNED_LIBELLE_DOCUMENT, '|', m.DMNED_CODE_MAQUETTE, '|', m.DMNED_CODE_PROCESSUS, '|', m.DMNED_TYPE_GENERATION, '|', m.DMNED_MEDIA,
                      '|', m.DMNED_DESIGNATION_DESTINATAIRE, '|', REPLACE(m.DMNED_BLOC_ADRESSE_DESTINATAIRE, '|', ' / '), '|', e.ENCMT_RECU_ID_ADRBS,
                      '|', IIF(m.DMNED_VALEUR_ID_SOURCE = e.ENCMT_GUID, 'guid de l encaissement', 'autre source'),
                      '|', IIF(m.DMNED_ID_DMND = d.Id, 'demande du depot', 'autre demande'))
        FROM rcs.DemandeLiee AS d
        JOIN v2.VENTILATION AS v ON v.VENTI_ID_AFFRE = d.IdAffaire
        JOIN v2.ENCAISSEMENT AS e ON e.ENCMT_ID_ENCMT = v.VENTI_ID_ENCMT
        JOIN v2.DEMANDE_EDITION AS m ON m.DMNED_CODE_ENTITE_SOURCE = 'ENCAISSEMENT' AND m.DMNED_VALEUR_ID_SOURCE = e.ENCMT_GUID
        WHERE d.Id = {demandeRecu}
        """);
    const string RecuAttendu = "Reçu de provision|LOT2_RECU|EDIT_RECU|FUSION_RIG|IMPR|CABINET DU BANC LOT3|4 place du Compte / 38000 GRENOBLE|2603504|guid de l encaissement|demande du depot";
    Exiger(reponseRecu.StatusCode == HttpStatusCode.OK && recu is { Fait: true } && recu.Message.Contains("(L12ESP), son reçu dans la file des éditions", StringComparison.Ordinal)
           && int.Parse(await Valeur(DemandesZeta)) == int.Parse(demandesZetaAvant) + 1
           && recusAvant == "0" && await Valeur(Recus) == "1" && lu == RecuAttendu
           && int.Parse(await Valeur("SELECT COUNT(*) FROM soc.Journal")) > int.Parse(journalAvantRecu),
        $"PROC_DCA, « Éditer un reçu » ecrit : {(int)reponseRecu.StatusCode} « {recu?.Message} » ; reçus d'encaissement {recusAvant} -> {await Valeur(Recus)} ; " +
        $"le reçu de la demande {demandeRecu} : « {lu} » (attendu « {RecuAttendu} »)");
}

// ============================================================ 3h. LE CAS SELARL DU GREFFE 5902, JOUE DE BOUT EN BOUT (lot 23 du plan-0b5d53ce, 11/12/2026)
// « Comptabilisation des journées » (PROC_FIGER_EXP) d'un greffe 5902 en trésorerie : FrmComptabilisation.frm LancerCompta (:259-263) passe
// GererCasSpecialSELARL (:293-420) avant chaque journée, sur g_CodeGreffe (InfoConnection.CodeClient, ModGeneral.bas:196) ; la V3 lit le code
// du greffe par BodaccV2.CodeGreffeAsync (commun.Reprise). Le banc n'a qu'un greffe (9201), et sa liste de journées, que tous les jeux
// partagent, ne se comptabilise que dans l'ordre (m_verifierCompta) : le 01/02/2000 de PROC_FIGER_EXP y reste bloqué. Le cas se joue donc sur
// un GREFFE 5902 À PART : une base jetable de plus, inscrite au catalogue, aux tables v2.* du banc (structure seule, SELECT TOP (0) INTO), en
// trésorerie SELARL avec les comptes de transfert de RIG_DEV (GREFFE_PARAMETRE de la copie de dev du 04/12/2026 : TRESO_USED 1, TYPE_COMPTA
// SELARL, émoluments 70600000/70600003, TVA 44580000, BODACC 70640000, INPI 70650000, autres 70660000, journal TVA, collectif 41100000 ; les
// journaux OD et TVA au compteur GENERAL).
// Le 02/03/2026, quatre affaires facturées 30,00 € chacune (25,00 € HT) :
//   5902301 client divers, 160,01 € ventilés et 60,00 € facturés avant le 16/04/2020 : trop-perçu 100,01 -> la pièce OD 41100000 C 100,01,
//           70600000 D 83,34 (Round(100,01 / 1,2 ; 2)), 44581000 D 16,67, « Transfert auto. (SELARL) », « Affaire 5902301 », modifiable ;
//   5902302 client divers, 50,00 € ventilés et 80,00 € facturés avant : solde négatif (:344), pas de pièce ;
//   5902303 client divers, trop-perçu, mais déjà facturé le 10/01/2021, après le passage (NOT EXISTS, :334-336) : pas de pièce ;
//   5902304 client EN COMPTE (CLIEN_TYPE « C », :333), trop-perçu : pas de pièce.
// Le refus : l'exercice 2026 clôturé (:303-318) -- la journée en rouge, rien d'écrit (ÉCART NOMMÉ, EcrivainComptabilisationJournees : RIG v2
// comptabilise quand même la journée, sans la pièce). Jumeau : l'exercice ouvert, la journée comptabilisée, la pièce SELARL puis celle des
// factures du jour (COMPTABILISATION.cls m_TransfererFactureEnCompta), aux numéros suivants du compteur GENERAL.
// RIG_DEV n'a aucune ligne « Transfert auto. (SELARL) » (copie de dev du 04/12/2026 : 0 ligne, RIG_DEV n'est pas le greffe 5902) : la pièce
// attendue est celle du code de RIG v2 (:342-402), de la forme de toute pièce de PIECE.Insertion.
{
    const string Greffe5902 = "5902";
    await using var selarl = await BaseJetable.CreerAsync("EcrGenSelarl");
    await Migrateur.AppliquerAsync(selarl.Connexion, Path.Combine(racine, "Base", "migrations"));
    await Executer(commune.Connexion,
        "INSERT INTO soc.Greffe (CodeGreffe, Nom, Serveur, BaseV2, BaseV3, EstBeta, EstOutreMer, Fuseau, ModifiePar, ModifieLe) " +
        "VALUES (@c, @n, @s, @v2, @v3, 0, 0, 'Romance Standard Time', 'banc', SYSDATETIME());",
        ("@c", Greffe5902), ("@n", "Greffe 5902 du banc (SELARL)"), ("@s", serveurBancs.DataSource), ("@v2", "RIG_BANC_" + Greffe5902), ("@v3", selarl.Nom));
    // Le greffe reste au catalogue (SOC-007 : un greffe ne s'en retire pas), sa base supprimée à la fin du bloc -- comme le greffe muet (9203).
    {
        Task S(string sql, params (string Nom, object? Valeur)[] p) => Executer(selarl.Connexion, sql, p);
        async Task<string> V(string sql)
        {
            await using var cn = new SqlConnection(selarl.Connexion);
            await cn.OpenAsync();
            await using var cmd = new SqlCommand(sql, cn);
            return Convert.ToString(await cmd.ExecuteScalarAsync(), System.Globalization.CultureInfo.InvariantCulture) ?? "";
        }
        // L'agent du banc, admis dans ce greffe (section 0) ; son utilisateur RIG v2 (IdV2, g_IdUtlst) signe les lignes (fac.LigneEcriture.IdCompte).
        await S("""
            INSERT INTO soc.Service (CodeGreffe, Abrege, Nom) VALUES (@g, 'ECR', N'Ecrans generes');
            INSERT INTO soc.Role (Nom, Libelle) VALUES ('BANC', 'Banc EcransGeneresBase');
            INSERT INTO soc.Compte (IdV2, CompteWindows, Nom, Prenom, Abrege, Civilite, CodeGreffe, IdService, Desactive)
            SELECT 59099, @a, 'BANC', 'Ecrans', 'BANCECR', 'M.', @g, Id, 0 FROM soc.Service;
            INSERT INTO soc.CompteRole (IdCompte, Role) SELECT Id, 'BANC' FROM soc.Compte;
            """, ("@g", Greffe5902), ("@a", Agent));
        await S(DroitsDesEcrans("PROC_FIGER_EXP"));   // la fonction de l'ecran (lot 20 du plan-78e3a1ea, DroitsDesGestes.cs)
        // Les tables v2.* que la comptabilisation lit et écrit : celles du banc, structure seule.
        string[] tablesV2 = ["FACTURE", "ENCAISSEMENT", "AFFAIRE", "VENTILATION", "ARTICLE_UTILISE", "FILE_TRAITEMENT"];
        await Sql($"""
            DECLARE @sql nvarchar(max) = N'';
            SELECT @sql += N'SELECT TOP (0) * INTO [{selarl.Nom}].v2.' + QUOTENAME(t.name) + N' FROM v2.' + QUOTENAME(t.name) + N';'
            FROM sys.tables AS t WHERE t.schema_id = SCHEMA_ID('v2') AND t.name IN ({string.Join(", ", tablesV2.Select(t => $"'{t}'"))})
              AND OBJECT_ID(N'[{selarl.Nom}].v2.' + QUOTENAME(t.name)) IS NULL;
            EXEC sp_executesql @sql;
            """);
        await LiensDuJeu.PoserAsync(selarl.Connexion, () => S("""
            INSERT INTO commun.Reprise (TableV2, Source, CodeGreffe, Lues, Ecrites, Issue, Detail, Auteur)
            VALUES ('GREFFE_PARAMETRE', N'RIG_BANC_5902', @g, 1, 1, 'reprise', NULL, N'banc lot 23');
            INSERT INTO soc.ParametreGreffe (Colonne, Valeur, TypeV2) VALUES
                ('GRPAR_COMPTA_TRESO_USED', CAST(CAST(1 AS bit) AS sql_variant), 'bit'),
                ('GRPAR_COMPTA_TYPE_COMPTA', CAST(CAST('SELARL' AS varchar(20)) AS sql_variant), 'varchar'),
                ('GRPAR_COMPTA_EMOL_HT_196', CAST(CAST('70600000' AS varchar(8)) AS sql_variant), 'varchar'),
                ('GRPAR_COMPTA_EMOL_HT_20', CAST(CAST('70600003' AS varchar(8)) AS sql_variant), 'varchar'),
                ('GRPAR_COMPTA_TVA_ATTENTE', CAST(CAST('44580000' AS varchar(8)) AS sql_variant), 'varchar'),
                ('GRPAR_COMPTA_DEB_BODACC', CAST(CAST('70640000' AS varchar(8)) AS sql_variant), 'varchar'),
                ('GRPAR_COMPTA_DEB_INPI', CAST(CAST('70650000' AS varchar(8)) AS sql_variant), 'varchar'),
                ('GRPAR_COMPTA_DEB_AUTRE_EXO', CAST(CAST('70660000' AS varchar(8)) AS sql_variant), 'varchar'),
                ('GRPAR_COMPTA_JOURNAL_ECRITURE_AUTO_TVA', CAST(CAST('TVA' AS varchar(8)) AS sql_variant), 'varchar'),
                ('GRPAR_COMPTE_COLLECTIF_CLT', CAST(CAST('41100000' AS varchar(8)) AS sql_variant), 'varchar');
            INSERT INTO jeu.Client (Id, Abrege, NumeroCompte, Nom, Type, Statut, EstComptePc, EstCompteWeb) VALUES
                (5902201, 'S23DIV', '411S23DIV', 'SELARL CLIENT DIVERS', 'D', 'A', 0, 0),
                (5902202, 'S23CPT', '411S23CPT', 'SELARL CLIENT EN COMPTE', 'C', 'A', 0, 0);
            INSERT INTO fac.ExerciceComptable (Code, DateOuverture, DateCloture, EtatComptable) VALUES
                ('E2026', '20260101', '20261231', 'Clôturé');
            INSERT INTO fac.JournalComptable (Code, CodeCompteur, Libelle, CreeLe) VALUES
                ('OD', 'GENERAL', 'OPERATIONS DIVERSES', '20190101'), ('TVA', 'GENERAL', 'TVA', '20190101');
            INSERT INTO fac.CompteurPiece (CodeCompteur, CodeExercice, DernierNumero) VALUES ('GENERAL', 'E2026', 41);
            INSERT INTO jeu.Affaire (Id, CreeLe, Libelle, IdCompteEnCours) VALUES
                (5902301, '20190510', 'SELARL TROP PERCU', NULL), (5902302, '20190601', 'SELARL SOLDE NEGATIF', NULL),
                (5902303, '20190701', 'SELARL DEJA FACTUREE', NULL), (5902304, '20190801', 'SELARL CLIENT EN COMPTE', NULL);
            INSERT INTO jeu.Demande (Id, NumeroDemande, Etat, CodeFonction, IdAffaire) VALUES
                (5902311, 'D59SL0001', 'V', 'XSL23', 5902301), (5902312, 'D59SL0002', 'V', 'XSL23', 5902301),
                (5902321, 'D59SL0003', 'V', 'XSL23', 5902302), (5902322, 'D59SL0004', 'V', 'XSL23', 5902302),
                (5902331, 'D59SL0005', 'V', 'XSL23', 5902303), (5902332, 'D59SL0006', 'V', 'XSL23', 5902303),
                (5902342, 'D59SL0007', 'V', 'XSL23', 5902304);
            INSERT INTO v2.FACTURE (FACTU_NUMERO_FACTURE, FACTU_NUM_DEMANDE, FACTU_ID_CLIEN, FACTU_MONTANT_TTC, FACTU_DATE_CREATION, FACTU_DATE_COMPTABILISATION,
                                    FACTU_NIVEAU_RELANCE) VALUES
                ('19-SL23-001', 'D59SL0001', 5902201, 60.00, '20190510 10:00', '20190511', 0), ('26-SL23-001', 'D59SL0002', 5902201, 30.00, '20260302 10:00', NULL, 0),
                ('19-SL23-002', 'D59SL0003', 5902201, 80.00, '20190601 10:00', '20190602', 0), ('26-SL23-002', 'D59SL0004', 5902201, 30.00, '20260302 11:00', NULL, 0),
                ('21-SL23-003', 'D59SL0005', 5902201, 25.00, '20210110 10:00', '20210111', 0), ('26-SL23-003', 'D59SL0006', 5902201, 30.00, '20260302 12:00', NULL, 0),
                ('26-SL23-004', 'D59SL0007', 5902202, 30.00, '20260302 13:00', NULL, 0);
            INSERT INTO v2.ARTICLE_UTILISE (ARTUT_ID_ARTUT, ARTUT_ID_AFFRE, ARTUT_MONTANT_TTC, ARTUT_ID_CLIEN, ARTUT_CODE_ARTICLE, ARTUT_PRIX_UHT, ARTUT_QUANTITE,
                                            ARTUT_DATE_CREATION, ARTUT_NUMERO_FACTURE, ARTUT_NUM_DEMANDE, ARTUT_MONTANT_INPI, ARTUT_MONTANT_BODACC, ARTUT_MONTANT_AUTRE) VALUES
                (5902401, 5902303, 25.00, 5902201, '26-2', 20.83, 1, '20210110', '21-SL23-003', 'D59SL0005', 0, 0, 0),
                (5902402, 5902301, 30.00, 5902201, '26-2', 25.00, 1, '20260302', '26-SL23-001', 'D59SL0002', 0, 0, 0),
                (5902403, 5902302, 30.00, 5902201, '26-2', 25.00, 1, '20260302', '26-SL23-002', 'D59SL0004', 0, 0, 0),
                (5902404, 5902303, 30.00, 5902201, '26-2', 25.00, 1, '20260302', '26-SL23-003', 'D59SL0006', 0, 0, 0),
                (5902405, 5902304, 30.00, 5902202, '26-2', 25.00, 1, '20260302', '26-SL23-004', 'D59SL0007', 0, 0, 0);
            INSERT INTO v2.VENTILATION (VENTI_ID_VENTI, VENTI_ID_PYEUR, VENTI_ID_ENCMT, VENTI_ID_AFFRE, VENTI_ID_CLIEN, VENTI_MONTANT, VENTI_DATE_VENTILATION) VALUES
                (5902501, NULL, NULL, 5902301, 5902201, 160.01, '20190510'), (5902502, NULL, NULL, 5902302, 5902201, 50.00, '20190601'),
                (5902503, NULL, NULL, 5902303, 5902201, 100.00, '20190701'), (5902504, NULL, NULL, 5902304, 5902202, 100.00, '20190801');
            """, ("@g", Greffe5902)));
        const string LignesSelarl = """
            SELECT ISNULL(STRING_AGG(CONCAT(CodeJournal, '|', CodeExercice, '|', NumeroPiece, '|', NumeroCompte, '|',
                       CAST(Debit AS decimal(12, 2)), '|', CAST(Credit AS decimal(12, 2)), '|', CAST(EstModifiable AS int), '|', Reference, '|',
                       CONVERT(char(10), DateComptable, 23), '|', c.IdV2, '|', IIF(PointeLe IS NULL, 'non pointee', 'pointee')), ' / ')
                       WITHIN GROUP (ORDER BY NumeroCompte), '')
            FROM fac.LigneEcriture AS l LEFT JOIN soc.Compte AS c ON c.Id = l.IdCompte WHERE l.Libelle = 'Transfert auto. (SELARL)'
            """;
        const string LignesFactures = """
            SELECT ISNULL(STRING_AGG(CONCAT(CodeJournal, '|', NumeroPiece, '|', NumeroCompte, '|', CAST(Debit AS decimal(12, 2)), '|',
                       CAST(Credit AS decimal(12, 2)), '|', CAST(EstModifiable AS int), '|', Reference), ' / ') WITHIN GROUP (ORDER BY NumeroCompte), '')
            FROM fac.LigneEcriture WHERE Libelle = 'Transfert auto. factures du 02/03/2026'
            """;
        const string Ecritures = "SELECT COUNT(*) FROM fac.LigneEcriture";
        const string FacturesDuJour = "SELECT COUNT(*) FROM v2.FACTURE WHERE FACTU_NUMERO_FACTURE LIKE '26-SL23-%' AND FACTU_DATE_COMPTABILISATION IS NOT NULL";
        const string Journal = "SELECT COUNT(*) FROM soc.Journal";
        var gesteJour = new GesteEcran(TypeGeste.Agir, ["2026-03-02"], new Dictionary<string, string>()) { Nom = "Comptabiliser" };

        // Le refus : aucun exercice OUVERT au 02/03/2026.
        var journalAvantRefus = await V(Journal);
        var reponseRefus = await http.PostAsJsonAsync(RoutesEcransGeneres.GestesPour(Greffe5902, "PROC_FIGER_EXP"), gesteJour, json);
        var refus = await reponseRefus.Content.ReadFromJsonAsync<ResultatGeste>(json);
        const string MessageRefus = "Aucun exercice ouvert n'a pu être trouvé au 02/03/2026. Le traitement est interrompu. Veuillez vérifier ou ouvrir l'exercice correspondant.";
        var (ecrituresRefus, facturesRefus, journalRefus) = (await V(Ecritures), await V(FacturesDuJour), await V(Journal));
        Exiger(reponseRefus.StatusCode == HttpStatusCode.UnprocessableEntity && refus is { Fait: false } && refus.Message == MessageRefus
               && refus.Erreurs is [{ Id: "2026-03-02", Message: MessageRefus }] && ecrituresRefus == "0" && facturesRefus == "0" && journalRefus == journalAvantRefus,
            $"PROC_FIGER_EXP, greffe 5902 en SELARL, exercice 2026 clôturé : {(int)reponseRefus.StatusCode} « {refus?.Message} » " +
            $"(erreurs {string.Join(" ; ", refus?.Erreurs.Select(e => $"{e.Id} = {e.Message}") ?? [])}) ; écritures {ecrituresRefus}, factures du jour " +
            $"comptabilisées {facturesRefus}, journal des gestes {journalAvantRefus} -> {journalRefus} (attendu : refusé, rien d'écrit)");

        // Le jumeau : l'exercice ouvert.
        await S("UPDATE fac.ExerciceComptable SET EtatComptable = 'Ouvert' WHERE Code = 'E2026'");
        var journalAvant = await V(Journal);
        var reponse = await http.PostAsJsonAsync(RoutesEcransGeneres.GestesPour(Greffe5902, "PROC_FIGER_EXP"), gesteJour, json);
        var fait = await reponse.Content.ReadFromJsonAsync<ResultatGeste>(json);
        const string MessageFait = "Comptabilisé : journée du 02-03-2026 : 4 factures, 0 encaissement, pièce n° 43 au journal TVA, transfert SELARL : pièce n° 42 au journal OD.";
        const string SelarlAttendu = "OD|E2026|42|41100000|0.00|100.01|1|Affaire 5902301|2026-03-02|59099|non pointee / " +
                                     "OD|E2026|42|44581000|16.67|0.00|1|Affaire 5902301|2026-03-02|59099|non pointee / " +
                                     "OD|E2026|42|70600000|83.34|0.00|1|Affaire 5902301|2026-03-02|59099|non pointee";
        const string FacturesAttendu = "TVA|43|41100000|120.00|0.00|0|TTC facturé / TVA|43|44580000|0.00|20.00|0|TVA facturée / " +
                                       "TVA|43|70600003|0.00|100.00|0| Emoluments facturés02/03/2026";
        var (selarlLu, facturesLu, factures, compteur, journalApres) =
            (await V(LignesSelarl), await V(LignesFactures), await V(FacturesDuJour),
             await V("SELECT DernierNumero FROM fac.CompteurPiece WHERE CodeCompteur = 'GENERAL' AND CodeExercice = 'E2026'"), await V(Journal));
        Exiger(reponse.StatusCode == HttpStatusCode.OK && fait is { Fait: true } && fait.Message == MessageFait && selarlLu == SelarlAttendu
               && facturesLu == FacturesAttendu && factures == "4" && compteur == "43" && int.Parse(journalApres) > int.Parse(journalAvant),
            $"PROC_FIGER_EXP, greffe 5902 en SELARL, exercice ouvert : {(int)reponse.StatusCode} « {fait?.Message} » ; pièce SELARL « {selarlLu} » " +
            $"(attendu « {SelarlAttendu} ») ; pièce des factures « {facturesLu} » (attendu « {FacturesAttendu} ») ; factures du jour comptabilisées {factures}/4, " +
            $"compteur GENERAL {compteur} (attendu 43), journal des gestes {journalAvant} -> {journalApres}");
    }
}

// ============================================================ 3i. LES ORDONNANCES DU JUGE-COMMISSAIRE, LA LISTE APRES LA SERIE (lot 3 du plan-2e5c5f29, 21/12/2026)
// La regle « a rendre » de LecteurOrdonnancesJugeCommissaire (constat (a)), relue apres Apres/PROC_ORDOJC.gestes : chaque refus a son jumeau.
// Les contestations du jeu (Apres/PROC_ORDOJC.sql) : 41, 42, 43 rendues aujourd'hui (Rendue) ; 44 refusee (verrou), toujours a rendre ; 45 rendue ;
// 46 sans creance transitoire et 47 deja decidee (avant aujourd'hui, sans MJUD) ABSENTES, jumeaux 41 ; 48 cabinet passe (À rendre), jumeau 49
// cabinet a venir (Cabinet à venir) ; 43 a 5 000,00 EUR declares en dernier ressort, jumeau 45 a 5 000,01 EUR en premier ressort. L'ordre : l'etat
// (a rendre, cabinet a venir, rendue), le juge du cabinet, le cabinet le plus recent (45 au cabinet a venir avant 41-43), la PC (L3PC0010 avant
// L3PC0011), le role. Les contestations integrees par Apres/PROC_INTEGCREANCE.gestes y sont aussi : non comparees.
{
    var ordojc = (await Lire("PROC_ORDOJC")).Lignes.Where(l => l.Id?.StartsWith("12950", StringComparison.Ordinal) == true).ToList();
    string Court(LigneLue l) => $"{l.Id}:{(l.Groupe == "Dernier ressort (5 000 € et moins)" ? "dernier" : l.Groupe == "Premier ressort (plus de 5 000 €)" ? "premier" : l.Groupe)}:{l.Etat}";
    var lu = string.Join(" / ", ordojc.Select(Court));
    const string Attendu = "1295044:dernier:AFaire / 1295048:dernier:AFaire / 1295049:dernier:EnCours / 1295045:premier:Validee / " +
                           "1295041:dernier:Validee / 1295042:dernier:Validee / 1295043:dernier:Validee";
    Exiger(lu == Attendu, $"PROC_ORDOJC, la liste apres la serie : {lu} (attendu {Attendu})");
    var precision41 = ordojc.FirstOrDefault(l => l.Id == "1295041")?.Precisions ?? "";
    var attendu41 = $"Rôle L3JC00041 · PC L3PC0010 · DEBITEUR LOT B3 · 1 200,00 € déclarés · cabinet du {D(jour.AddDays(-7))} · juge-commissaire JCB3 · " +
                    "OJC.DR rendue aujourd'hui";
    Exiger(precision41 == attendu41 && ordojc.FirstOrDefault(l => l.Id == "1295041")?.Nom == "CREANCIER UN B3",
        $"PROC_ORDOJC, la ligne de 1295041 nomme son creancier, son role, sa PC, son debiteur, sa creance, son cabinet et son juge : « {precision41} »");
    // Les filtres de la ligne (lot 5 du plan-2e5c5f29, LecteurOrdonnancesJugeCommissaire.FiltresDe) : sa PC (le debiteur) et son juge du cabinet
    // dans les criteres qui les nomment, sa nature d'instance seule en « Nature » -- ni le montant ni le cabinet. Entree qui fait echouer ce
    // controle si la correction est fausse : la ligne d'avant, sans filtres (l'ecran rangeait PC, juge et « sans cabinet » en « Nature »).
    // Jumeau : 1295049, un defaut de reponse (JCCREANR), dont la nature differe.
    string Filtres(string id) => string.Join(" ; ", (ordojc.FirstOrDefault(l => l.Id == id)?.Filtres ?? new Dictionary<string, string>())
        .OrderBy(f => f.Key, StringComparer.Ordinal).Select(f => $"{f.Key} = {f.Value}"));
    var filtresLus = $"{Filtres("1295041")} / {Filtres("1295049")}";
    const string FiltresAttendus = "Juge-commissaire du cabinet = JCB3 ; Nature = JC : contestation sur état créances ; Procédure collective = DEBITEUR LOT B3 / " +
                                   "Juge-commissaire du cabinet = JCB3 ; Nature = JC : Non réponse à contestation de créance ; Procédure collective = AUTRE DEBITEUR B3";
    Exiger(filtresLus == FiltresAttendus, $"PROC_ORDOJC, les filtres des lignes 1295041 et 1295049 : « {filtresLus} » (attendu « {FiltresAttendus} »)");
    // La recherche (« groupées par PC ou par juge-commissaire ») : une PC, un juge du cabinet, un texte -- chacun avec son jumeau.
    async Task<string> ChercherOrdojc(string? texte, params (string Critere, string Valeur)[] criteres)
    {
        await using var cn = new SqlConnection(greffe.Connexion);
        await cn.OpenAsync();
        var lues = await ((IRechercheEcran)lecteurs.ParProcedure["PROC_ORDOJC"]).ChercherAsync(cn,
            new RechercheEcran(texte, criteres.ToDictionary(c => c.Critere, c => c.Valeur)), jour, 200, CancellationToken.None);
        return string.Join(",", lues.Lignes.Where(l => l.Id?.StartsWith("12950", StringComparison.Ordinal) == true).Select(l => l.Id)) + $" ({lues.Total})";
    }
    var (pc11, pc10, jcb3, autreJuge, huit) = (await ChercherOrdojc(null, ("Procédure collective", "L3PC0011")),
        await ChercherOrdojc(null, ("Procédure collective", "DEBITEUR LOT")), await ChercherOrdojc(null, ("Juge-commissaire du cabinet", "JCB3")),
        await ChercherOrdojc(null, ("Juge-commissaire du cabinet", "JUGEABSENT")), await ChercherOrdojc("CREANCIER HUIT"));
    Exiger(pc11 == "1295048,1295049,1295045 (3)" && pc10 == "1295044,1295041,1295042,1295043 (4)" && jcb3.StartsWith("1295044,1295048,1295049,1295045,1295041,1295042,1295043 (", StringComparison.Ordinal)
           && autreJuge == " (0)" && huit == "1295048 (1)",
        $"PROC_ORDOJC, la recherche : PC L3PC0011 {pc11} ; debiteur « DEBITEUR LOT » {pc10} ; juge JCB3 {jcb3} ; jumeau juge inconnu {autreJuge} ; texte « CREANCIER HUIT » {huit}");
}

// ============================================================ 4. TOUT LECTEUR CONTRE LE DESCRIPTEUR DE SA PROCEDURE

foreach (var (code, lecteur) in lecteurs.ParProcedure.OrderBy(p => p.Key, StringComparer.Ordinal))
{
    var d = CatalogueGenere.Descripteur(code);
    Exiger(d is not null, $"{code} : son lecteur ({lecteur.GetType().Name}) lit une procedure qui a son descripteur");
    if (d is null) continue;
    LignesLues lues;
    try { lues = await Lire(code); }
    catch (SqlException e)
    {
        Exiger(false, $"{code} : le lecteur echoue sur le banc ({e.Message}) -- ajouter son jeu tests/EcransGeneresBaseCheck/Jeux/{code}.sql");
        continue;
    }
    // Un ecran que RIG v2 ouvre sur sa recherche, sans liste (son .attendu n'a aucune ligne : PROC_VDOSSIER, PROC_VJUD,
    // PROC_VCHIFFRES), s'essaie sur les lignes de ses recherches (<PROCEDURE>.recherches). fix-ok: controle final du lot 6
    // (27/11/2026) -- exiger une ligne a l'ouverture avait fait inventer a trois lecteurs une liste de depart sans source V2.
    var fichierRecherches = Path.Combine(dossierJeux, code + ".recherches");
    if (lues.Lignes.Count == 0 && lecteur is IRechercheEcran ouvreSurRecherche && File.Exists(fichierRecherches))
    {
        var trouvees = new List<LigneLue>();
        foreach (var bloc in Blocs.Lire(Blocs.Fichier(fichierRecherches, jour)))
        {
            await using var cnRecherche = new SqlConnection(greffe.Connexion);
            await cnRecherche.OpenAsync();
            trouvees.AddRange((await ouvreSurRecherche.ChercherAsync(cnRecherche, new RechercheEcran(bloc.Texte, bloc.Criteres), jour, 200,
                CancellationToken.None)).Lignes);
        }
        lues = new LignesLues([.. trouvees.DistinctBy(Texte)], trouvees.DistinctBy(Texte).Count());
    }
    Exiger(lues.Lignes.Count > 0, $"{code} : au moins une ligne sur le banc ({lues.Lignes.Count}) -- sinon le lecteur n'est pas essaye");
    var etats = d.Etats.Select(e => e.Code).ToHashSet();
    // Les Faites ne comptent que les ETAPES d'une Saisie, seule forme qui en garde (lot 1 du plan « RIG v3 100 %
    // fonctionnel », 25/11/2026) : les sections d'une autre forme ne se franchissent pas, aucune forme ne lit Faites --
    // la meme regle qu'EcransGeneresCheck. Mesure : la recherche retiree des sections de PROC_VTRID, son lecteur
    // (Faites [0, 1, 3], comptes sur l'ancien escalier) sortait ici en rouge sans que l'ecran change.
    var etapes = d.Marches.Length > 0;
    var obligatoires = d.Marches.Select((m, k) => (m, k)).Where(x => x.m.Obligatoire).Select(x => x.k).ToArray();
    var fautes = lues.Lignes.Where(l =>
            !d.Groupes.Contains(l.Groupe) || !etats.Contains(l.Etat)
            || (etapes && (l.Faites.Distinct().Count() != l.Faites.Length || l.Faites.Any(k => k < 0 || k >= d.Marches.Length)
                           || (l.Etat == "AFaire" && l.Faites.Length > 0) || (l.Etat == "EnCours" && l.Faites.Length == 0)
                           || (l.Etat == "Validee" && obligatoires.Except(l.Faites).Any()))))
        .Select(Texte).ToList();
    Exiger(fautes.Count == 0, $"{code} : chaque ligne a un groupe et un etat du descripteur, des marches de l'ecran, et suit la regle " +
        $"AFaire / EnCours / Validee ({lues.Lignes.Count} lignes{(fautes.Count > 0 ? " ; fautives : " + string.Join(" // ", fautes) : "")})");
    var couverts = lues.Lignes.Select(l => l.Etat).Distinct().Order().ToArray();
    Console.WriteLine($"NOTE : {code} : etats couverts par le banc : {string.Join(", ", couverts)}");

    // Le socle fonctionnel (en-tete, 7) : les criteres cherches sont ceux que l'ecran envoie (les criteres, ou les
    // parametres d'une audience : FormeAudience, useRecherche) ; une fiche lue a ses sections et ses champs (le resultat
    // d'une operation compris), et n'a de champ modifiable que si un ecrivain l'enregistre (Enregistrer ou Modifier).
    if (lecteur is IRechercheEcran chercheur)
    {
        var envoyes = d.Criteres.Concat(d.Forme == FormeEcran.Audience ? d.Parametres.Select(p => p.Libelle) : []).ToArray();
        Exiger(chercheur.Criteres.All(envoyes.Contains),
            $"{code} : les criteres cherches dans la base ({string.Join(", ", chercheur.Criteres)}) sont ceux que l'ecran envoie ({string.Join(", ", envoyes)})");
    }
    if (lecteur is IFicheEcran fiches)
    {
        var avecId = lues.Lignes.Where(l => l.Id is not null).Take(3).ToList();
        Exiger(avecId.Count > 0, $"{code} : lit des fiches, et ses lignes du banc portent leur Id ({avecId.Count})");
        var gestes = ecrivains.ParProcedure.GetValueOrDefault(code)?.Gestes ?? [];
        var enregistre = gestes.Contains(TypeGeste.Enregistrer) || gestes.Contains(TypeGeste.Modifier)
                         || (d.FicheAuxConsequences && gestes.Contains(TypeGeste.Confirmer));   // la fiche d'une operation, saisie a « Conséquences »
        var sectionsLues = d.Sections.Concat(d.Resultat).ToArray();
        foreach (var l in avecId)
        {
            await using var cn = new SqlConnection(greffe.Connexion);
            await cn.OpenAsync();
            var f = await fiches.LireFicheAsync(cn, l.Id!, DateTime.Now, CancellationToken.None);
            var horsDescripteur = f?.Sections.SelectMany(s => sectionsLues.FirstOrDefault(x => x.Titre == s.Titre) is { } section
                    ? s.Champs.Where(c => section.Champs.FirstOrDefault(x => x.Libelle == c.Libelle) is not { } champ
                                          || (champ.Type == TypeChamp.Tableau) != (c.Colonnes.Length > 0)
                                          || (c.Modifiable && (!enregistre || champ.Type == TypeChamp.Tableau)))
                               .Select(c => $"{s.Titre} › {c.Libelle}")
                    : [$"section « {s.Titre} »"]).ToList();
            Exiger(f is not null && horsDescripteur!.Count == 0,
                $"{code} : la fiche {l.Id} ({l.Nom}) a les sections et champs du descripteur, ses sous-listes en colonnes, et un " +
                $"champ modifiable seulement s'il s'enregistre{(horsDescripteur is { Count: > 0 } ? " ; fautifs : " + string.Join(", ", horsDescripteur) : "")}");
        }
    }
}

// Tout ECRIVAIN : un descripteur d'une procedure, un jeu .gestes, et des gestes de sa forme (en-tete, 7).
// Un Referentiel joue aussi Agir : les gestes de ligne que sa fiche nomme, au menu de la ligne (« Dupliquer » un document
// ocerise, FormeReferentiel.tsx, lot 11).
var GestesDeLaForme = new Dictionary<FormeEcran, TypeGeste[]>
{
    [FormeEcran.Fiche] = [TypeGeste.Enregistrer], [FormeEcran.Saisie] = [TypeGeste.Creer],
    [FormeEcran.Referentiel] = [TypeGeste.Ajouter, TypeGeste.Modifier, TypeGeste.Supprimer, TypeGeste.Agir], [FormeEcran.File] = [TypeGeste.Agir],
    [FormeEcran.Consultation] = [TypeGeste.Agir], [FormeEcran.Etat] = [TypeGeste.Agir],
    [FormeEcran.Operation] = [TypeGeste.Confirmer], [FormeEcran.Audience] = [TypeGeste.Decider],
};
foreach (var (code, ecrivain) in ecrivains.ParProcedure.OrderBy(p => p.Key, StringComparer.Ordinal))
{
    var d = CatalogueGenere.Descripteur(code);
    // Une File qui AJOUTE sans ligne cochee (DescripteurEcran.GesteAjout : « Importer un nouveau fichier » de PROC_INTEGCREANCE, lot 8 du
    // plan-0b5d53ce) joue aussi Ajouter ; sans GesteAjout, une File qui l'ecrirait reste refusee ici.
    Exiger(d is not null && ecrivain.Gestes.Count > 0
           && ecrivain.Gestes.All(g => GestesDeLaForme[d.Forme].Contains(g) || (d.Forme == FormeEcran.File && d.GesteAjout is not null && g == TypeGeste.Ajouter)),
        $"{code} : son ecrivain ({ecrivain.GetType().Name}) ecrit une procedure qui a son descripteur, des gestes de sa forme " +
        $"{d?.Forme} ({string.Join(", ", ecrivain.Gestes)})");
    // Un jeu de Jeux/Apres en est un : la boucle des gestes le joue (plus haut). fix-ok: cause mesuree au lot 3 du plan-2e5c5f29 (21/12/2026) --
    // cette regle datait d'avant Jeux/Apres (lot 16 du plan-0b5d53ce) ; PROC_ORDOJC, qui ecrit des demandes MJUD et ne se joue donc qu'apres
    // les autres jeux, y sortait rouge sans que rien ne manque.
    Exiger(File.Exists(Path.Combine(dossierJeux, code + ".gestes")) || File.Exists(Path.Combine(dossierApres, code + ".gestes")),
        $"{code} : son ecrivain a son jeu tests/EcransGeneresBaseCheck/Jeux/{code}.gestes ou Jeux/Apres/{code}.gestes (en-tete, 6)");
}

// ============================================================ 6. L'APERCU KBIS D'UN VRAI DOSSIER (PROC_XEX, lot 13)
// Pont/ApercuKbisDossier.cs contre ce serveur : la fiche de 2300601 (PROC_XEX.sql) devient l'extrait de Pont/ApercuKbis.cs, mise en
// forme comprise (capital N2 fr, dates jj/mm/aaaa, greffe de l'en-tete par le code greffe du siege) ; sans serveur, aucun extrait.
{
    var kbis = await ApercuKbisDossier.DossierAsync(client, Greffe, "PROC_XEX", "Dossiers RCS", "2300601");
    string Ligne(string titre) => kbis.Kbis?.Sections.SelectMany(s => s.Lignes).FirstOrDefault(l => l.Titre == titre)?.Libelle ?? "absente";
    Exiger(kbis is { Mode: "base", Kbis: { GreffeLibelle: "Greffe du Tribunal de Commerce de Grenoble", VilleRcs: "GRENOBLE", Gestion: "2013B60001" } }
           && Ligne("Immatriculation au RCS, numero") == "523 006 010 R.C.S. GRENOBLE" && Ligne("Date d'immatriculation") == "01/01/2013"
           && Ligne("Forme juridique") == "Société à responsabilité limitée" && Ligne("Capital social") == "15 000,50 EUR (variable)"
           && Ligne("Adresse du siege") == "12 RUE DU BANC KBIS 38000 GRENOBLE" && Ligne("Qualite") == "Président"
           && Ligne("Activite(s) exercee(s)") == "Édition de logiciels" && Ligne("Code NAF") == "5829C" && Ligne("Origine du fonds ou de l'activite") == "Création",
        $"apercu Kbis PROC_XEX : la fiche du dossier 2300601 mise en extrait par Pont/ApercuKbis.cs (greffe {kbis.Kbis?.GreffeLibelle}, capital "
        + $"« {Ligne("Capital social")} », forme « {Ligne("Forme juridique")} », adresse « {Ligne("Adresse du siege")} »)");
    var sansSiege = await ApercuKbisDossier.DossierAsync(client, Greffe, "PROC_XEX", "Dossiers RCS", "2300602");
    Exiger(sansSiege.Kbis is { VilleRcs: var ville } && ville == RigV3Desktop.Greffes.Trouver(Greffe).Ville
           && !sansSiege.Kbis.Sections.Any(s => s.Titre.StartsWith("GESTION", StringComparison.Ordinal)),
        $"apercu Kbis PROC_XEX, jumeau sans siege ni dirigeant : le greffe de la session, aucune section de direction ({sansSiege.Kbis?.VilleRcs})");
    // Une personne physique n'y est plus presentee comme une societe (plan-000b8029, lot 9) ; la personne morale de 2300601 prime sur son ancien exploitant.
    var physique = await ApercuKbisDossier.DossierAsync(client, Greffe, "PROC_XEX", "Dossiers RCS", "2300603");
    Exiger(physique.Kbis?.Sections[0] is { Titre: "IDENTIFICATION DE LA PERSONNE PHYSIQUE", Lignes: var identite } && identite.Any(l => l is { Titre: "Nom, prenoms", Libelle: "KBIS INTERNE Gamma" })
           && !identite.Any(l => l.Titre.StartsWith("Denomination", StringComparison.Ordinal)) && kbis.Kbis!.Sections[0].Titre == "IDENTIFICATION DE LA PERSONNE MORALE",
        $"apercu Kbis PROC_XEX d'une personne physique : son nom, ni denomination ni capital ({physique.Kbis?.Sections.FirstOrDefault()?.Titre})");
    Exiger((await ApercuKbisDossier.DossierAsync(null, null, "PROC_XEX", "Dossiers RCS", "2300601")) is { Mode: "exemple", Kbis: null, Message: not null },
        "apercu Kbis PROC_XEX sans serveur : aucun extrait, le motif");
}

// ============================================================ 7. LES EDITIONS EN ATTENTE D'UNE AFFAIRE (plan-8b84ee34, lot 1, 03/12/2026)
// Serveur/Socle/EcransGeneres/LecteurEditionsAttente.cs (tableau phases x canaux de RIG v2 en tete) par sa route GET, au nom de l'agent
// du banc. Joue APRES tous les ecrans : ses demandes d'edition en attente n'entrent dans aucune liste comparee plus haut (File des
// editions, Editions differees). Colonnes ajoutees si un jeu ne les a pas posees, types de RIG v2 (DEMANDE_EDITION.sql:9-70,
// DEMANDE_EDITION_TRIBUNAL_DIGITAL.sql:2-5).
// fix-ok: pas un correctif -- section neuve du lot 1 (plan-8b84ee34) ; la seconde retouche vient de Comparer, qui ne prend que des
// LigneLue des ecrans generes (lu plus haut, sa signature) : les editions en attente se comparent en texte, sur place.
{
    await Sql("""
        IF COL_LENGTH('v2.DEMANDE_EDITION', 'DMNED_BLOC_ADRESSE_DESTINATAIRE') IS NULL ALTER TABLE v2.DEMANDE_EDITION ADD DMNED_BLOC_ADRESSE_DESTINATAIRE varchar(max) NULL;
        IF COL_LENGTH('v2.DEMANDE_EDITION', 'DMNED_TYPE_PAPIER') IS NULL ALTER TABLE v2.DEMANDE_EDITION ADD DMNED_TYPE_PAPIER varchar(10) NULL;
        IF COL_LENGTH('v2.DEMANDE_EDITION', 'DMNED_NOMBRE_EXEMPLAIRE') IS NULL ALTER TABLE v2.DEMANDE_EDITION ADD DMNED_NOMBRE_EXEMPLAIRE smallint NULL;
        IF COL_LENGTH('v2.DEMANDE_EDITION', 'DMNED_IMPRIMANTE') IS NULL ALTER TABLE v2.DEMANDE_EDITION ADD DMNED_IMPRIMANTE varchar(255) NULL;
        IF COL_LENGTH('v2.DEMANDE_EDITION', 'DMNED_ENVOI_AU_COFFRE') IS NULL ALTER TABLE v2.DEMANDE_EDITION ADD DMNED_ENVOI_AU_COFFRE bit NULL;
        IF COL_LENGTH('v2.DEMANDE_EDITION', 'DMNED_NOM_COFFRE_FORT') IS NULL ALTER TABLE v2.DEMANDE_EDITION ADD DMNED_NOM_COFFRE_FORT varchar(max) NULL;
        IF COL_LENGTH('v2.DEMANDE_EDITION', 'DMNED_CODE_CFECP') IS NULL ALTER TABLE v2.DEMANDE_EDITION ADD DMNED_CODE_CFECP varchar(50) NULL;
        IF COL_LENGTH('v2.DEMANDE_EDITION', 'DMNED_ENVOI_PAR_MAIL') IS NULL ALTER TABLE v2.DEMANDE_EDITION ADD DMNED_ENVOI_PAR_MAIL bit NOT NULL DEFAULT (0);
        IF COL_LENGTH('v2.DEMANDE_EDITION', 'DMNED_ADRESSE_MAIL_DESTINATAIRE') IS NULL ALTER TABLE v2.DEMANDE_EDITION ADD DMNED_ADRESSE_MAIL_DESTINATAIRE varchar(1000) NULL;
        IF COL_LENGTH('v2.DEMANDE_EDITION', 'DMNED_TRIBUNAL_DIGITAL_NATURE_DOC') IS NULL ALTER TABLE v2.DEMANDE_EDITION ADD DMNED_TRIBUNAL_DIGITAL_NATURE_DOC varchar(50) NULL;
        IF OBJECT_ID(N'v2.DEMANDE_EDITION_TRIBUNAL_DIGITAL') IS NULL CREATE TABLE v2.DEMANDE_EDITION_TRIBUNAL_DIGITAL (DETD_ID_DETD int NOT NULL PRIMARY KEY);
        IF COL_LENGTH('v2.DEMANDE_EDITION_TRIBUNAL_DIGITAL', 'DETD_ID_DMNED') IS NULL ALTER TABLE v2.DEMANDE_EDITION_TRIBUNAL_DIGITAL ADD DETD_ID_DMNED int NULL;
        IF COL_LENGTH('v2.DEMANDE_EDITION_TRIBUNAL_DIGITAL', 'DETD_SIREN') IS NULL ALTER TABLE v2.DEMANDE_EDITION_TRIBUNAL_DIGITAL ADD DETD_SIREN varchar(9) NULL;
        IF COL_LENGTH('v2.DEMANDE_EDITION_TRIBUNAL_DIGITAL', 'DETD_IDENUM_ID') IS NULL ALTER TABLE v2.DEMANDE_EDITION_TRIBUNAL_DIGITAL ADD DETD_IDENUM_ID varchar(36) NULL;
        -- Les quatre cases NOT NULL que PROC_REGJUD.sql pose sans defaut, comme la base V3 (PROC_RETOURLRAR.sql:58-59) : ecrites a 0.
        IF COL_LENGTH('v2.DEMANDE_EDITION', 'DMNED_HAS_NUMLRAR') IS NULL ALTER TABLE v2.DEMANDE_EDITION ADD DMNED_HAS_NUMLRAR bit NOT NULL DEFAULT (0);
        IF COL_LENGTH('v2.DEMANDE_EDITION', 'DMNED_IS_NON_SUPPRESSIBLE') IS NULL ALTER TABLE v2.DEMANDE_EDITION ADD DMNED_IS_NON_SUPPRESSIBLE bit NOT NULL DEFAULT (0);
        IF COL_LENGTH('v2.DEMANDE_EDITION', 'DMNED_HAS_NUMLR') IS NULL ALTER TABLE v2.DEMANDE_EDITION ADD DMNED_HAS_NUMLR bit NOT NULL DEFAULT (0);
        IF COL_LENGTH('v2.DEMANDE_EDITION', 'DMNED_MASQUER_COFFRE_FORT') IS NULL ALTER TABLE v2.DEMANDE_EDITION ADD DMNED_MASQUER_COFFRE_FORT bit NOT NULL DEFAULT (0);
        """);
    // L'affaire (2001B88001), une AUTRE affaire du greffe (2001B88002), et un piege : une demande sans dossier dont l'indicatif est le
    // numero d'une affaire de demonstration (004151, FondsDemo de Pont/PlanTravail.cs).
    await Dossier(88001, "BANC EDITIONS ATTENTE SARL", "488000001");
    await Dossier(88002, "BANC EDITIONS AUTRE SAS", "488000002");
    await Sql("""
        INSERT INTO jeu.Demande (Id, IdDossier, NumeroDemande, Etat, CodeFonction, NumeroIndicatif) VALUES
            (4100011, 88001, '26004100011', 'V', 'MPC', '2001B88001'), (4100012, 88001, '26004100012', 'V', 'DCA', '2001B88001'),
            (4100021, 88002, '26004100021', 'V', 'MPC', '2001B88002'), (4100031, NULL, '26004100031', 'V', 'MPC', '004151');
        INSERT INTO v2.GROUPE_IMPRESSION (GPIMP_NUM_GROUPE, GPIMP_NOM_LOT, GPIMP_DATE_DEBUT, GPIMP_NOM_IMPRIMANTE, GPIMP_PHASE_TRAITEMENT)
            VALUES ('BANC-EA-G1', 'AMI_BANC_EA', @j, 'IMP-LOT-EA', 'I');
        INSERT INTO v2.DEMANDE_EDITION (DMNED_ID_DMNED, DMNED_ID_DMND, DMNED_PHASE_TRAITEMENT, DMNED_LIBELLE_DOCUMENT, DMNED_DESIGNATION_DESTINATAIRE,
            DMNED_BLOC_ADRESSE_DESTINATAIRE, DMNED_TYPE_PAPIER, DMNED_LOT, DMNED_NUM_GROUPE, DMNED_IMPRESSION, DMNED_NOMBRE_EXEMPLAIRE, DMNED_IMPRIMANTE,
            DMNED_ENVOI_AU_COFFRE, DMNED_NOM_COFFRE_FORT, DMNED_CODE_CFECP, DMNED_ENVOI_PAR_MAIL, DMNED_ADRESSE_MAIL_DESTINATAIRE,
            DMNED_TRIBUNAL_DIGITAL_NATURE_DOC, DMNED_HAS_NUMLRAR, DMNED_IS_NON_SUPPRESSIBLE, DMNED_HAS_NUMLR, DMNED_MASQUER_COFFRE_FORT) VALUES
            (4100101, 4100011, 'C',  'Publicité Procureur', 'MONSIEUR LE PROCUREUR', 'TRIBUNAL JUDICIAIRE 38000 GRENOBLE', 'NORMAL', NULL, NULL,
             1, 2, 'IMP-GREFFE-01', 0, NULL, NULL, 1, 'parquet@banc.example', 'JUGEMENT', 0, 0, 0, 0),
            (4100102, 4100011, 'P',  'Publicité Trésor', 'DIRECTION DES FINANCES PUBLIQUES', 'POLE FISCAL 38000 GRENOBLE', 'NORMAL', 'AMI_BANC_EA',
             'BANC-EA-G1', 1, 1, 'IMP-AUTRE', 1, '3801_GRENOBLE_DDFIP', 'COURRIER', 0, NULL, NULL, 0, 0, 0, 0),
            (4100103, 4100012, 'GT', 'Lettre de relance', 'GREFFE BANC', '', 'ENTETE', NULL, NULL, 1, NULL, NULL, 0, NULL, NULL, 0, NULL, NULL, 0, 0, 0, 0),
            (4100104, 4100012, 'IZ', 'Injonction', 'GREFFE BANC', '', 'NORMAL', NULL, NULL, 0, 1, NULL, 0, NULL, NULL, 0, NULL, NULL, 0, 0, 0, 0),
            (4100105, 4100012, 'E',  'Lettre émise', 'GREFFE BANC', '', 'NORMAL', NULL, NULL, 1, 1, NULL, 0, NULL, NULL, 0, NULL, NULL, 0, 0, 0, 0),
            (4100106, 4100012, 'EZ', 'Courriel en erreur', 'GREFFE BANC', '', 'NORMAL', NULL, NULL, 0, 1, NULL, 0, NULL, NULL, 1, 'x@banc.example', NULL, 0, 0, 0, 0),
            (4100201, 4100021, 'C',  'Autre affaire', 'AUTRE DESTINATAIRE', '', 'NORMAL', NULL, NULL, 1, 1, NULL, 0, NULL, NULL, 0, NULL, NULL, 0, 0, 0, 0),
            (4100301, 4100031, 'C',  'Piège démonstration', 'DESTINATAIRE DEMO', '', 'NORMAL', NULL, NULL, 1, 1, NULL, 0, NULL, NULL, 0, NULL, NULL, 0, 0, 0, 0);
        INSERT INTO v2.DEMANDE_EDITION_TRIBUNAL_DIGITAL (DETD_ID_DETD, DETD_ID_DMNED, DETD_SIREN, DETD_IDENUM_ID) VALUES (4100901, 4100101, '130000001', NULL);
        """, ("@j", jour));
    // Les imprimantes que le tableau des editions de RIG v2 accepte (LecteurEditionsAttente.ImprimantesAsync) : PostScript ACTIVES, puis
    // d'edition ; une imprimante d'edition qui reprend, casse a part, une PostScript (imp-ps-ea-01) ne s'y lit qu'une fois. Tables aux
    // types de RIG_DEV, creees si absentes comme Jeux/Retires/PROC_IMP_WIN.sql:7-14 ; les jeux d'ecran en ont deja pose d'autres
    // (« Banc lot 6 ... », « Imprimante Amitel ») : le controle porte sur l'ordre relatif des siennes, pas sur la liste entiere.
    await Sql("""
        IF OBJECT_ID(N'v2.IMPRIMANTE_PS') IS NULL
            CREATE TABLE v2.IMPRIMANTE_PS (R_IMPRIMANTE_VALEUR varchar(50) NOT NULL PRIMARY KEY, R_IMPRIMANTE_LIBELLE_ECRAN varchar(50) NULL,
                R_IMPRIMANTE_SYNONYME varchar(50) NULL, R_IMPRIMANTE_ETAT varchar(1) NOT NULL, R_IMPRIMANTE_UTILISABLE_SAISIE bit NOT NULL DEFAULT 0,
                R_IMPRIMANTE_CONFIG_TYPE bit NOT NULL DEFAULT 0, R_IMPRIMANTE_EMPLACEMENT_IMP varchar(100) NULL DEFAULT '',
                R_IMPRIMANTE_DIFFEREE bit NOT NULL DEFAULT 0, R_IMPRIMANTE_ACTIVATION bit NOT NULL DEFAULT 0);
        IF OBJECT_ID(N'v2.IMPRIMANTE_EDITION') IS NULL
            CREATE TABLE v2.IMPRIMANTE_EDITION (IMPED_NOM_LOGIQUE varchar(255) NOT NULL PRIMARY KEY, IMPED_NOM_PHYSIQUE varchar(255) NULL,
                IMPED_ONLY_AMITEL bit NOT NULL DEFAULT 0);
        INSERT INTO v2.IMPRIMANTE_PS (R_IMPRIMANTE_VALEUR, R_IMPRIMANTE_ETAT, R_IMPRIMANTE_ACTIVATION) VALUES
            ('IMP-PS-EA-01', '0', 1), ('IMP-PS-EA-02', '0', 1), ('IMP-PS-EA-INACTIVE', '0', 0);
        INSERT INTO v2.IMPRIMANTE_EDITION (IMPED_NOM_LOGIQUE, IMPED_NOM_PHYSIQUE, IMPED_ONLY_AMITEL) VALUES ('IMP-EDITION-EA', 'PHYS-EA', 0), ('imp-ps-ea-01', 'PHYS-EA', 0),
            ('IMP-EDITION-EA-AMITEL', 'PHYS-EA', 1);
        """);
    // Les coffres-forts que le greffe connait (LecteurEditionsAttente.CoffresFortsAsync) : un coffre que DEUX destinataires institutionnels
    // et un mandataire designent (casse a part) n'est lu qu'une fois, avec ses trois titulaires ; un destinataire au nom de coffre blanc
    // n'en donne aucun. Tables aux colonnes de RIG_DEV, creees ou completees comme les jeux (PROC_DCA_INJ.sql:116-120, PROC_NPC.sql:213-216).
    await Sql("""
        IF OBJECT_ID(N'v2.DESTINATAIRE_INSTITUTIONNEL') IS NULL
            CREATE TABLE v2.DESTINATAIRE_INSTITUTIONNEL (DTINS_CODE varchar(10) NOT NULL PRIMARY KEY, DTINS_LIBELLE varchar(100) NOT NULL);
        IF COL_LENGTH('v2.DESTINATAIRE_INSTITUTIONNEL', 'DTINS_NOM_COFFRE') IS NULL ALTER TABLE v2.DESTINATAIRE_INSTITUTIONNEL ADD DTINS_NOM_COFFRE varchar(100) NULL;
        IF COL_LENGTH('v2.DESTINATAIRE_INSTITUTIONNEL', 'DTINS_TYPE') IS NULL ALTER TABLE v2.DESTINATAIRE_INSTITUTIONNEL ADD DTINS_TYPE varchar(10) NULL;
        IF COL_LENGTH('v2.DESTINATAIRE_INSTITUTIONNEL', 'DTINS_ACTIF') IS NULL ALTER TABLE v2.DESTINATAIRE_INSTITUTIONNEL ADD DTINS_ACTIF bit NULL;
        """);
    await Sql("""
        INSERT INTO v2.DESTINATAIRE_INSTITUTIONNEL (DTINS_CODE, DTINS_LIBELLE, DTINS_TYPE, DTINS_NOM_COFFRE, DTINS_ACTIF) VALUES
            ('EACOF1', 'DDFIP BANC EA', 'A', 'COFFRE-EA-DDFIP', 1), ('EACOF2', 'TRESOR BANC EA', 'A', 'coffre-ea-ddfip', 1),
            ('EACOF3', 'SANS COFFRE EA', 'A', '  ', 1);
        INSERT INTO jeu.MandataireNommeV2 (MNDPC_ID_MNDPC, MNDPC_CIVILITE, MNDPC_NOM, MNDPC_COMPLEMENT_NOM, MNDPC_NOM_COFFRE) VALUES
            (4100991, 'ME', 'MANDATAIRE  EA', NULL, 'COFFRE-EA-DDFIP'), (4100992, 'ME', 'ETUDE EA', 'ET ASSOCIES', 'COFFRE-EA-ETUDE');
        """);

    async Task<(HttpStatusCode Code, EditionsAttenteLues? Lues)> EditionsAttente(string numero, string siren, HttpClient? par = null)
    {
        var reponse = await (par ?? http).GetAsync(RoutesEditionsAttente.Pour(Greffe, numero, siren));
        return (reponse.StatusCode, reponse.IsSuccessStatusCode ? await reponse.Content.ReadFromJsonAsync<EditionsAttenteLues>(json) : null);
    }
    static string Canal(CanalAttente c) => $"{(c.Coche ? "oui" : "non")} « {c.Cible} » {c.Nature} {(c.Modifiable ? "modifiable" : "fige")}";
    static string Edition(EditionAttenteLue e)
        => $"{e.Id} | {e.Phase} {e.LibellePhase}{(e.EnCours ? " (en cours)" : "")} | dem {e.NumeroDemande} {e.Processus} | {e.Destinataire.Designation} / "
           + $"{e.Destinataire.BlocAdresse} / {e.Destinataire.TypePapier} | {e.Document} | lot « {e.Lot} » groupe « {e.Groupe} » | impression "
           + $"{(e.Impression.Coche ? "oui" : "non")} x{e.Impression.Exemplaires?.ToString() ?? "?"} sur « {e.Impression.Imprimante} » "
           + $"{(e.Impression.Modifiable ? "modifiable" : "fige")}, imprimante {(e.Impression.ImprimanteModifiable ? "modifiable" : "figee")} | "
           + $"coffre {Canal(e.CoffreFort)} | courriel {Canal(e.Courriel)} | tribunal {Canal(e.TribunalDigital)}";

    // L'affaire, SIREN espace comme a l'ecran : ses quatre demandes d'edition en attente, par demande puis destinataire. La C (rien de
    // groupe : imprimante modifiable), la P (groupee : l'imprimante DU GROUPE, figee ; coffre coche), la GT (en cours : rien de
    // modifiable), l'IZ (en erreur : modifiable, reprise). REFUS (jumeaux de la meme demande 4100012) : la E et l'EZ, emises.
    var (codeAffaire, affaire) = await EditionsAttente("2001B88001", "488 000 001");
    Exiger(codeAffaire == HttpStatusCode.OK && affaire is { Rattachee: true, Total: 4, Motif: null }, $"editions en attente : l'affaire 2001B88001 est rattachee ({(int)codeAffaire}, {affaire?.Total} lignes)");
    string[] lignesAttente =
    [
        "4100102 | P 4 - Impression | dem 26004100011 MPC | DIRECTION DES FINANCES PUBLIQUES / POLE FISCAL 38000 GRENOBLE / NORMAL | Publicité Trésor | "
        + "lot « AMI_BANC_EA » groupe « BANC-EA-G1 » | impression oui x1 sur « IMP-LOT-EA » modifiable, imprimante figee | "
        + "coffre oui « 3801_GRENOBLE_DDFIP » COURRIER modifiable | courriel non «  »  modifiable | tribunal non «  »  modifiable",
        "4100101 | C 2 - Création | dem 26004100011 MPC | MONSIEUR LE PROCUREUR / TRIBUNAL JUDICIAIRE 38000 GRENOBLE / NORMAL | Publicité Procureur | "
        + "lot «  » groupe «  » | impression oui x2 sur « IMP-GREFFE-01 » modifiable, imprimante modifiable | "
        + "coffre non «  »  modifiable | courriel oui « parquet@banc.example »  modifiable | tribunal oui « 130000001 » JUGEMENT modifiable",
        "4100103 | GT 3 - Génération en cours... (en cours) | dem 26004100012 DCA | GREFFE BANC /  / ENTETE | Lettre de relance | "
        + "lot «  » groupe «  » | impression oui x? sur «  » fige, imprimante figee | coffre non «  »  fige | courriel non «  »  fige | tribunal non «  »  fige",
        "4100104 | IZ 1 - ERREUR en Initialisation !!! | dem 26004100012 DCA | GREFFE BANC /  / NORMAL | Injonction | "
        + "lot «  » groupe «  » | impression non x1 sur «  » modifiable, imprimante modifiable | "
        + "coffre non «  »  modifiable | courriel non «  »  modifiable | tribunal non «  »  modifiable",
    ];
    var lignesLues = affaire?.Lignes.Select(Edition).ToArray() ?? [];
    Exiger(lignesLues.SequenceEqual(lignesAttente),
        "editions en attente de 2001B88001 : phases C, P, GT, IZ dans l'ordre des demandes puis des destinataires, canaux, cibles et ce qui est modifiable");
    if (!lignesLues.SequenceEqual(lignesAttente))
    {
        Console.WriteLine("      attendu :"); foreach (var a in lignesAttente) Console.WriteLine("        " + a);
        Console.WriteLine("      obtenu  :"); foreach (var o in lignesLues) Console.WriteLine("        " + o);
    }
    var ids = affaire?.Lignes.Select(e => e.Id).ToHashSet() ?? [];
    Exiger(!ids.Contains(4100105) && !ids.Contains(4100106), "editions en attente : refus des emises E et EZ de la meme demande (jumelles de la GT et de l'IZ)");
    Exiger(!ids.Contains(4100201) && !ids.Contains(4100301), "editions en attente : refus de l'edition d'une autre affaire et du piege de demonstration");
    var imprimantesLues = affaire?.Imprimantes ?? [];
    int Place(string imprimante) => Array.IndexOf(imprimantesLues, imprimante);
    Exiger(Place("IMP-PS-EA-01") >= 0 && Place("IMP-PS-EA-01") < Place("IMP-PS-EA-02") && Place("IMP-PS-EA-02") < Place("IMP-EDITION-EA")
           && !imprimantesLues.Contains("IMP-PS-EA-INACTIVE")
           && imprimantesLues.Length == imprimantesLues.Distinct(StringComparer.OrdinalIgnoreCase).Count(),
        $"editions en attente : les imprimantes du greffe, PostScript actives puis d'edition, sans l'inactive ni le doublon de casse ({string.Join(", ", imprimantesLues)})");
    // Les ECARTEES (demande du 09/12/2026) : montrees en rouge avec leur raison au lieu d'etre tues -- la PostScript desactivee, et
    // l'imprimante reservee a Amitel pour l'agent du banc, qui n'est pas d'Amitel ; aucune ne reste proposee. Puis le meme agent, marque
    // d'Amitel : la reservee lui est proposee, plus ecartee (RIG v2 ne la cache qu'aux autres, TreeviewEditions.cs:646).
    string Ecartees(EditionsAttenteLues? lues) => string.Join(" ; ", (lues?.ImprimantesEcartees ?? []).Select(e => $"{e.Nom} = {e.Motif}"));
    var ecarteesLues = affaire?.ImprimantesEcartees ?? [];
    Exiger(ecarteesLues.Any(e => e.Nom == "IMP-PS-EA-INACTIVE" && e.Motif.StartsWith("Désactivée dans les imprimantes du greffe", StringComparison.Ordinal))
           && ecarteesLues.Any(e => e.Nom == "IMP-EDITION-EA-AMITEL" && e.Motif.StartsWith("Réservée aux postes Amitel", StringComparison.Ordinal))
           && !imprimantesLues.Contains("IMP-EDITION-EA-AMITEL")
           && !ecarteesLues.Any(e => imprimantesLues.Contains(e.Nom, StringComparer.OrdinalIgnoreCase)),
        $"editions en attente : l'inactive et la reservee a Amitel sont montrees ecartees avec leur raison, pas proposees ({Ecartees(affaire)})");
    await Sql("UPDATE soc.Compte SET EstAmitel = 1 WHERE CompteWindows = @a", ("@a", Agent));
    var (_, affaireAmitel) = await EditionsAttente("2001B88001", "488000001");
    await Sql("UPDATE soc.Compte SET EstAmitel = 0 WHERE CompteWindows = @a", ("@a", Agent));
    Exiger((affaireAmitel?.Imprimantes ?? []).Contains("IMP-EDITION-EA-AMITEL")
           && !(affaireAmitel?.ImprimantesEcartees ?? []).Any(e => e.Nom == "IMP-EDITION-EA-AMITEL")
           && (affaireAmitel?.ImprimantesEcartees ?? []).Any(e => e.Nom == "IMP-PS-EA-INACTIVE"),
        $"editions en attente : un agent d'Amitel se voit proposer l'imprimante reservee a Amitel, l'inactive reste ecartee ({Ecartees(affaireAmitel)})");
    var coffresLus = affaire?.CoffresForts ?? [];
    var coffreDdfip = coffresLus.Where(c => c.Nom.Equals("COFFRE-EA-DDFIP", StringComparison.OrdinalIgnoreCase)).ToArray();
    var coffreEtude = coffresLus.FirstOrDefault(c => c.Nom == "COFFRE-EA-ETUDE");
    Exiger(coffreDdfip is [{ Titulaires: ["DDFIP BANC EA", "TRESOR BANC EA", "ME MANDATAIRE EA"] }]
           && coffreEtude is { Titulaires: ["ME ETUDE EA ET ASSOCIES"] }
           && coffresLus.All(c => c.Nom.Trim().Length > 0)
           && coffresLus.Select(c => c.Nom).SequenceEqual(coffresLus.Select(c => c.Nom).Order(StringComparer.OrdinalIgnoreCase)),
        "editions en attente : les coffres-forts du greffe, un par nom (casse a part) avec ses titulaires institutionnels puis mandataires, "
        + $"sans nom blanc, par nom ({string.Join(" ; ", coffresLus.Select(c => $"{c.Nom} = {string.Join(" / ", c.Titulaires)}"))})");

    // L'AUTRE affaire : la sienne seule (le jumeau accepte de 4100201, refusee plus haut).
    var (_, autre) = await EditionsAttente("2001B88002", "488000002");
    Exiger(autre is { Rattachee: true, Total: 1 } && autre.Lignes.Single().Id == 4100201,
        $"editions en attente : l'autre affaire 2001B88002 a la sienne, 4100201, seule ({string.Join(", ", autre?.Lignes.Select(e => e.Id) ?? [])})");

    // UN NUMERO DE DEMONSTRATION (004151, SIREN de TRANSNORD SA dans FondsDemo) : rattache a rien, malgre la demande 4100031 qui porte
    // ce numero en indicatif avec une edition en attente. Et le jumeau du SIREN : le bon numero, un autre SIREN (celui d'AMIENS BILLARDS).
    var (codeDemo, affaireDemo) = await EditionsAttente("004151", "318 552 007");
    Exiger(codeDemo == HttpStatusCode.OK && affaireDemo is { Rattachee: false, Total: 0, Lignes.Length: 0, Motif: not null, Imprimantes: null },
        $"editions en attente : le numero de demonstration 004151 n'est rattache a rien ({(int)codeDemo}, « {affaireDemo?.Motif} »)");
    var (_, mauvaisSiren) = await EditionsAttente("2001B88001", "109 678 235");
    Exiger(mauvaisSiren is { Rattachee: false, Lignes.Length: 0 }, "editions en attente : le bon numero avec un autre SIREN n'est rattache a rien");
    var (sansSessionEditions, _) = await EditionsAttente("2001B88001", "488000001", anonyme);
    Exiger(sansSessionEditions == HttpStatusCode.Unauthorized, $"editions en attente : sans session -> 401 ({(int)sansSessionEditions})");

    // ------------------------------------------------------------ 7b. CE QUI SE RETIRE, CE QUI S'AJOUTE (plan-b3b4f134, lot 2, 05/12/2026)
    // LecteurEditionsAttente.cs, en-tete « CE QU'ON PEUT AJOUTER, CE QU'ON PEUT RETIRER » : [SUP] les sept regles de RIG v2 dans leur ordre
    // puis la phase ; [REP] et [INS] les destinataires ; [DOC] les documents. Chaque refus a son jumeau accepte ; les messages sont ecrits
    // ici en toutes lettres (le lecteur est interne au serveur), au mot pres de CanDeleteDemandeEdition (DemandeEdition.cs:4463-4499).
    // Colonnes aux types de RIG_DEV (SQL-DEV\DEV, lues le 05/12/2026), ajoutees si un jeu ne les a pas posees.
    // fix-ok: pas un correctif -- section neuve du lot 2 du plan-b3b4f134.
    await Sql("""
        IF COL_LENGTH('v2.DEMANDE_EDITION', 'DMNED_NUM_DOCUMENT_EDITION') IS NULL ALTER TABLE v2.DEMANDE_EDITION ADD DMNED_NUM_DOCUMENT_EDITION varchar(40) NULL;
        IF COL_LENGTH('v2.DEMANDE_EDITION', 'DMNED_TYPE_DOCUMENT') IS NULL ALTER TABLE v2.DEMANDE_EDITION ADD DMNED_TYPE_DOCUMENT varchar(15) NULL;
        IF COL_LENGTH('v2.DEMANDE_EDITION', 'DMNED_CODE_ENTITE_SOURCE') IS NULL ALTER TABLE v2.DEMANDE_EDITION ADD DMNED_CODE_ENTITE_SOURCE varchar(16) NULL;
        IF COL_LENGTH('v2.DEMANDE_EDITION', 'DMNED_VALEUR_ID_SOURCE') IS NULL ALTER TABLE v2.DEMANDE_EDITION ADD DMNED_VALEUR_ID_SOURCE varchar(40) NULL;
        IF COL_LENGTH('v2.DEMANDE_EDITION', 'DMNED_NUM_LRAR') IS NULL ALTER TABLE v2.DEMANDE_EDITION ADD DMNED_NUM_LRAR varchar(13) NULL;
        IF COL_LENGTH('v2.DEMANDE_EDITION', 'DMNED_ID_EMAIL_ENVOYE') IS NULL ALTER TABLE v2.DEMANDE_EDITION ADD DMNED_ID_EMAIL_ENVOYE int NULL;
        IF COL_LENGTH('v2.DEMANDE_EDITION', 'DMNED_ID_DMNED_REEDITEE') IS NULL ALTER TABLE v2.DEMANDE_EDITION ADD DMNED_ID_DMNED_REEDITEE int NULL;
        IF COL_LENGTH('v2.DEMANDE_EDITION', 'DMNED_CODE_ENTITE_DESTINATAIRE') IS NULL ALTER TABLE v2.DEMANDE_EDITION ADD DMNED_CODE_ENTITE_DESTINATAIRE varchar(16) NULL;
        IF COL_LENGTH('v2.DEMANDE_EDITION', 'DMNED_VALEUR_ID_DESTINATAIRE') IS NULL ALTER TABLE v2.DEMANDE_EDITION ADD DMNED_VALEUR_ID_DESTINATAIRE varchar(40) NULL;
        IF OBJECT_ID(N'v2.LRAR_INFOS') IS NULL
            CREATE TABLE v2.LRAR_INFOS (LRARI_NUM_LRAR varchar(13) NOT NULL PRIMARY KEY, LRARI_DATE_RECEPTION datetime NULL,
                LRARI_TYPE varchar(15) NOT NULL, LRARI_TYPE_DATE varchar(20) NULL, LRARI_NUM_LRAR_RENVOYE varchar(13) NULL);
        IF COL_LENGTH('v2.DESTINATAIRE_INSTITUTIONNEL', 'DTINS_BLOC_ADRESSE') IS NULL ALTER TABLE v2.DESTINATAIRE_INSTITUTIONNEL ADD DTINS_BLOC_ADRESSE varchar(150) NULL;
        IF COL_LENGTH('v2.DESTINATAIRE_INSTITUTIONNEL', 'DTINS_ADRESSE_MAIL') IS NULL ALTER TABLE v2.DESTINATAIRE_INSTITUTIONNEL ADD DTINS_ADRESSE_MAIL varchar(1000) NULL;
        IF COL_LENGTH('v2.DESTINATAIRE_INSTITUTIONNEL', 'DTINS_DATE_DEMARRAGE_COFFRE') IS NULL ALTER TABLE v2.DESTINATAIRE_INSTITUTIONNEL ADD DTINS_DATE_DEMARRAGE_COFFRE datetime NULL;
        IF OBJECT_ID(N'v2.PARAMETRE_EDITION') IS NULL
            CREATE TABLE v2.PARAMETRE_EDITION (PRMED_CODE varchar(40) NOT NULL PRIMARY KEY, PRMED_LIBELLE varchar(100) NOT NULL);
        IF COL_LENGTH('v2.PARAMETRE_EDITION', 'PRMED_AFFICHER') IS NULL ALTER TABLE v2.PARAMETRE_EDITION ADD PRMED_AFFICHER bit NOT NULL DEFAULT (0);
        IF COL_LENGTH('v2.PARAMETRE_EDITION', 'PRMED_LISTE') IS NULL ALTER TABLE v2.PARAMETRE_EDITION ADD PRMED_LISTE varchar(4000) NOT NULL DEFAULT '';
        IF COL_LENGTH('v2.PARAMETRE_EDITION', 'PRMED_CODE_ENTITE_SOURCE') IS NULL ALTER TABLE v2.PARAMETRE_EDITION ADD PRMED_CODE_ENTITE_SOURCE varchar(16) NULL;
        """);
    EditionAttenteLue? Lue(EditionsAttenteLues? lues, int id) => lues?.Lignes.FirstOrDefault(e => e.Id == id);
    static string Verdict(EditionAttenteLue e) => $"{e.Id} : " + (e.Supprimable ? "supprimable" : $"refus « {e.MotifNonSupprimable} »");

    // ECART (c) DE L'EN-TETE, D'ABORD : le banc n'a pas encore v2.DEMAT_GEIDE_DDE_EDITION (aucun jeu ne la cree), ni
    // v2.DEMAT_CFEC.CFEC_GUID_DOCUMENT (PROC_SUPP_ACTEUR_JUD.sql cree la table sans elle). La regle qui ne se verifie pas refuse la
    // suppression et nomme ce qui manque, dans l'ordre des regles : l'IZ 4100104, qu'aucune regle ne retient (son jumeau accepte, plus
    // bas), ne se retire pas faute de table -- jamais une suppression que RIG v2 refuserait, faute de donnees.
    Exiger(await Valeur("""
        SELECT CONCAT(CASE WHEN OBJECT_ID(N'v2.DEMAT_GEIDE_DDE_EDITION') IS NULL THEN 'sans' ELSE 'avec' END, ' ',
                      CASE WHEN COL_LENGTH('v2.DEMAT_CFEC', 'CFEC_GUID_DOCUMENT') IS NULL THEN 'sans' ELSE 'avec' END)
        """) == "sans sans",
        "editions en attente, suppression : le banc part sans v2.DEMAT_GEIDE_DDE_EDITION ni CFEC_GUID_DOCUMENT (un jeu qui les pose deplace ce controle)");
    var (_, sansGeide) = await EditionsAttente("2001B88001", "488000001");
    Exiger(Lue(sansGeide, 4100104) is { Supprimable: false } izSansGeide
           && izSansGeide.MotifNonSupprimable == "La suppression ne se vérifie pas : RIG v2 refuse de retirer une édition centralisée sur Infogreffe, "
                                                 + "et la base du greffe n'a pas v2.DEMAT_GEIDE_DDE_EDITION.GEIDEDE_ID_DMNED."
           && sansGeide!.Lignes.All(e => !e.Supprimable),
        $"editions en attente, suppression : sans la table de la regle 1 (Infogreffe), rien ne se retire et le motif la nomme ({Lue(sansGeide, 4100104)?.MotifNonSupprimable})");
    await Sql("""
        CREATE TABLE v2.DEMAT_GEIDE_DDE_EDITION (GEIDEDE_ID_GEIDEDE int IDENTITY NOT NULL PRIMARY KEY, GEIDEDE_ID_DMNED int NOT NULL);
        """);
    var (_, sansGuidCoffre) = await EditionsAttente("2001B88001", "488000001");
    Exiger(Lue(sansGuidCoffre, 4100104)?.MotifNonSupprimable == "La suppression ne se vérifie pas : RIG v2 refuse de retirer une édition déposée dans un "
                                                                 + "coffre-fort, et la base du greffe n'a pas v2.DEMAT_CFEC.CFEC_GUID_DOCUMENT."
           && Lue(sansGuidCoffre, 4100101)?.MotifNonSupprimable == Lue(sansGuidCoffre, 4100104)?.MotifNonSupprimable,
        $"editions en attente, suppression : la regle 1 posee, la 2 (coffre) ne se verifie pas et vient AVANT la 6 (tribunal) de 4100101 ({Lue(sansGuidCoffre, 4100101)?.MotifNonSupprimable})");
    await Sql("ALTER TABLE v2.DEMAT_CFEC ADD CFEC_GUID_DOCUMENT uniqueidentifier NULL;");

    // L'AFFAIRE 2001B88001 de la section 7, tables posees : la C a sa ligne Tribunal digital (regle 6), la P sa case coffre (regle 5), la
    // GT est en cours (la phase), l'IZ se retire (jumeau accepte des trois).
    var (_, avecTables) = await EditionsAttente("2001B88001", "488000001");
    string[] verdicts88001 =
    [
        "4100101 : refus « Vous ne pouvez pas supprimer cette édition car elle a été envoyé au tribunal digital. »",
        "4100102 : refus « Vous ne pouvez pas supprimer cette édition car elle a été déposée dans un coffre-fort. »",
        "4100103 : refus « Vous ne pouvez pas supprimer cette édition : le service d'édition de RIG v2 la traite en ce moment (« 3 - Génération en cours... »). »",
        "4100104 : supprimable",
    ];
    var verdictsLus88001 = avecTables?.Lignes.OrderBy(e => e.Id).Select(Verdict).ToArray() ?? [];
    Exiger(verdictsLus88001.SequenceEqual(verdicts88001),
        "editions en attente, suppression : 2001B88001 -- tribunal (6), coffre coche (5), en cours (phase), l'IZ supprimable");
    if (!verdictsLus88001.SequenceEqual(verdicts88001)) foreach (var o in verdictsLus88001) Console.WriteLine("        obtenu : " + o);

    // UNE AFFAIRE PAR REGLE (2001B88003) : trois demandes ; la 4100043 n'a qu'une edition emise (ses destinataires ne sont pas lus, [REP]).
    // Les documents (DMNED_NUM_DOCUMENT_EDITION) : G1 porte par la seule 4100403 et depose au coffre ; G2 porte par 4100404 ET 4100405,
    // depose (jumeau : plus d'une edition) ; G3 de 4100402, non depose (jumeau) ; « PAS-UN-GUID » (4100407, ecart (a) : ni erreur ni refus).
    await Dossier(88003, "BANC EDITIONS SUPPRESSION SARL", "488000003");
    const string G1 = "0E5A0001-0000-0000-0000-000000000001", G2 = "0E5A0002-0000-0000-0000-000000000002", G3 = "0E5A0003-0000-0000-0000-000000000003";
    await Sql("""
        INSERT INTO jeu.Demande (Id, IdDossier, NumeroDemande, Etat, CodeFonction, NumeroIndicatif) VALUES
            (4100041, 88003, '26004100041', 'V', 'MPC', '2001B88003'), (4100042, 88003, '26004100042', 'V', 'DCA', '2001B88003'),
            (4100043, 88003, '26004100043', 'V', 'MPC', '2001B88003');
        INSERT INTO v2.DEMANDE_EDITION (DMNED_ID_DMNED, DMNED_ID_DMND, DMNED_PHASE_TRAITEMENT, DMNED_LIBELLE_DOCUMENT, DMNED_DESIGNATION_DESTINATAIRE,
            DMNED_BLOC_ADRESSE_DESTINATAIRE, DMNED_TYPE_PAPIER, DMNED_IMPRESSION, DMNED_NOMBRE_EXEMPLAIRE, DMNED_ENVOI_AU_COFFRE, DMNED_NOM_COFFRE_FORT,
            DMNED_CODE_CFECP, DMNED_ENVOI_PAR_MAIL, DMNED_ADRESSE_MAIL_DESTINATAIRE, DMNED_HAS_NUMLRAR, DMNED_IS_NON_SUPPRESSIBLE, DMNED_HAS_NUMLR,
            DMNED_MASQUER_COFFRE_FORT, DMNED_NUM_DOCUMENT_EDITION, DMNED_TYPE_DOCUMENT, DMNED_CODE_ENTITE_SOURCE, DMNED_VALEUR_ID_SOURCE,
            DMNED_NUM_LRAR, DMNED_ID_EMAIL_ENVOYE, DMNED_ID_DMNED_REEDITEE, DMNED_CODE_ENTITE_DESTINATAIRE, DMNED_VALEUR_ID_DESTINATAIRE) VALUES
            (4100401, 4100041, 'C',  'Infogreffe', 'GREFFE BANC SUP', '', 'NORMAL', 1, 1, 0, NULL, NULL, 0, NULL, 0, 0, 0, 0,
             NULL, NULL, 'DOSSIER_RCS', '88003', NULL, NULL, NULL, NULL, NULL),
            (4100402, 4100041, 'C',  'Document non déposé', 'GREFFE BANC SUP', '', 'NORMAL', 1, 1, 0, NULL, NULL, 0, NULL, 0, 0, 0, 0,
             @g3, NULL, 'DOSSIER_RCS', '88003', NULL, NULL, NULL, NULL, NULL),
            (4100403, 4100041, 'C',  'Déposé seul', 'SARL BANC SUPPRESSION', '1 RUE DU BANC 38000 GRENOBLE', 'NORMAL', 1, 1, 0, 'COFFRE-SUP', NULL,
             0, 'sarl@banc.example', 0, 0, 0, 0, @g1, NULL, 'DOSSIER_RCS', '88003', NULL, NULL, NULL, 'PART_F', 'V-SARL'),
            (4100404, 4100041, 'C',  'Déposé à deux', 'SARL BANC SUPPRESSION', '2 RUE DU BANC 38000 GRENOBLE', 'NORMAL', 1, 1, 0, 'COFFRE-SUP', NULL,
             0, 'sarl@banc.example', 0, 0, 0, 0, @g2, NULL, 'DOSSIER_RCS', '88003', NULL, NULL, NULL, 'PART_F', 'V-SARL'),
            (4100405, 4100041, 'C',  'Déposé à deux', 'SARL BANC SUPPRESSION', '1 RUE DU BANC 38000 GRENOBLE', 'NORMAL', 1, 1, 0, 'COFFRE-SUP', NULL,
             0, 'sarl@banc.example', 0, 0, 0, 0, @g2, NULL, 'DOSSIER_RCS', '88003', NULL, NULL, NULL, 'PART_F', 'V-SARL'),
            (4100407, 4100041, 'C',  'Document illisible', 'GREFFE BANC SUP', '', 'NORMAL', 1, 1, 0, NULL, NULL, 0, NULL, 0, 0, 0, 0,
             'PAS-UN-GUID', NULL, 'DOSSIER_RCS', '88003', NULL, NULL, NULL, NULL, NULL),
            (4100408, 4100041, 'C',  'Minute seule', 'GREFFE BANC SUP', '', 'NORMAL', 1, 1, 0, NULL, NULL, 0, NULL, 0, 0, 0, 0,
             NULL, 'JGTM', 'DOSSIER_RCS', 'MIN-SEULE', NULL, NULL, NULL, NULL, NULL),
            (4100409, 4100041, 'C',  'Minute à deux', 'GREFFE BANC SUP', '', 'NORMAL', 1, 1, 0, NULL, NULL, 0, NULL, 0, 0, 0, 0,
             NULL, 'JGTM', 'DOSSIER_RCS', 'MIN-DEUX', NULL, NULL, NULL, NULL, NULL),
            (4100410, 4100042, 'E',  'Minute à deux, émise', 'DESTINATAIRE EMISE INCLUSE', '', 'NORMAL', 1, 1, 0, NULL, NULL, 0, NULL, 0, 0, 0, 0,
             NULL, 'JGTM', 'DOSSIER_RCS', 'MIN-DEUX', NULL, NULL, NULL, NULL, NULL),
            (4100411, 4100041, 'C',  'Minute en minuscules', 'GREFFE BANC SUP', '', 'NORMAL', 1, 1, 0, NULL, NULL, 0, NULL, 0, 0, 0, 0,
             NULL, 'jgtm', 'DOSSIER_RCS', 'MIN-CASSE', NULL, NULL, NULL, NULL, NULL),
            (4100412, 4100041, 'C',  'Recommandé scanné', 'GREFFE BANC SUP', '', 'NORMAL', 1, 1, 0, NULL, NULL, 0, NULL, 0, 0, 0, 0,
             NULL, NULL, 'DOSSIER_RCS', '88003', 'EA00000000001', NULL, NULL, NULL, NULL),
            (4100413, 4100041, 'C',  'Recommandé non envoyé', 'GREFFE BANC SUP', '', 'NORMAL', 1, 1, 0, NULL, NULL, 0, NULL, 0, 0, 0, 0,
             NULL, NULL, 'DOSSIER_RCS', '88003', 'EA00000000002', NULL, NULL, NULL, NULL),
            (4100414, 4100041, 'C',  'Recommandé sans retour', 'GREFFE BANC SUP', '', 'NORMAL', 1, 1, 0, NULL, NULL, 0, NULL, 0, 0, 0, 0,
             NULL, NULL, 'DOSSIER_RCS', '88003', 'EA00000000003', NULL, NULL, NULL, NULL),
            (4100415, 4100041, 'C',  'Nature et coffre', 'GREFFE BANC SUP', '', 'NORMAL', 1, 1, 0, 'COFFRE-EA-DDFIP', 'COURRIER', 0, NULL, 0, 0, 0, 0,
             NULL, NULL, 'DOSSIER_RCS', '88003', NULL, NULL, NULL, NULL, NULL),
            (4100416, 4100041, 'C',  'Nature sans coffre', 'GREFFE BANC SUP', '', 'NORMAL', 1, 1, 0, NULL, 'COURRIER', 0, NULL, 0, 0, 0, 0,
             NULL, NULL, 'DOSSIER_RCS', '88003', NULL, NULL, NULL, NULL, NULL),
            (4100417, 4100041, 'C',  'Courriel envoyé', 'GREFFE BANC SUP', '', 'NORMAL', 1, 1, 0, NULL, NULL, 0, NULL, 0, 0, 0, 0,
             NULL, NULL, 'DOSSIER_RCS', '88003', NULL, 77, NULL, NULL, NULL),
            (4100418, 4100042, 'PT', 'Impression en cours', 'Document interne', '', 'NORMAL', 1, 1, 0, NULL, NULL, 0, NULL, 0, 0, 0, 0,
             NULL, NULL, 'DOSSIER_RCS', '88003', NULL, NULL, NULL, NULL, NULL),
            (4100419, 4100042, 'PZ', 'Impression en erreur', '', '', 'NORMAL', 1, 1, 0, NULL, NULL, 0, NULL, 0, 0, 0, 0,
             NULL, NULL, 'DOSSIER_RCS', '88003', NULL, NULL, NULL, NULL, NULL),
            (4100420, 4100042, 'C',  'Infogreffe et courriel', 'GREFFE BANC SUP', '', 'NORMAL', 1, 1, 0, NULL, NULL, 0, NULL, 0, 0, 0, 0,
             NULL, NULL, NULL, NULL, NULL, 78, NULL, NULL, NULL),
            (4100421, 4100041, 'E',  'Rééditée', 'REEDITEE EXCLUE', '', 'NORMAL', 1, 1, 0, NULL, NULL, 0, NULL, 0, 0, 0, 0,
             NULL, NULL, 'DOSSIER_RCS', '88003', NULL, NULL, 4100403, NULL, NULL),
            (4100431, 4100043, 'E',  'Demande sans attente', 'DEMANDE SANS ATTENTE', '', 'NORMAL', 1, 1, 0, NULL, NULL, 0, NULL, 0, 0, 0, 0,
             NULL, NULL, 'INSTANCE', '88003', NULL, NULL, NULL, NULL, NULL);
        INSERT INTO v2.DEMAT_GEIDE_DDE_EDITION (GEIDEDE_ID_DMNED) VALUES (4100401), (4100420);
        INSERT INTO v2.DEMAT_CFEC (CFEC_ID_CFEC, CFEC_GUID_DOCUMENT) VALUES (4100951, @g1), (4100952, @g2);
        INSERT INTO v2.LRAR_INFOS (LRARI_NUM_LRAR, LRARI_DATE_RECEPTION, LRARI_TYPE, LRARI_TYPE_DATE) VALUES
            ('EA00000000001', '20261201', 'LRAR', 'RECEPTION'), ('EA00000000002', '20261202', 'LRAR', 'PAS_ENVOYE'),
            ('EA00000000003', NULL, 'LRAR', NULL);
        """, ("@g1", G1), ("@g2", G2), ("@g3", G3));   // en texte : un VALUES a plusieurs lignes type la colonne par la plus forte valeur

    // [SUP] : une edition par regle et son jumeau. Regle 1 : 4100401 (jumeau 4100402) ; 2 : 4100403 (jumeaux 4100404, 4100405, 4100402,
    // 4100407) ; 3 : 4100408 (jumeaux 4100409 -- une autre minute de sa source, EMISE, compte -- et 4100411, « jgtm » en minuscules) ; 4 :
    // 4100412 (jumeaux 4100413 PAS_ENVOYE, 4100414 sans type de retour) ; 5 : 4100415 nature ET coffre sans case (jumeau 4100416, nature
    // seule) ; 7 : 4100417 ; la phase : 4100418 en cours (jumeau 4100419 en erreur) ; l'ORDRE : 4100420, Infogreffe (1) ET courriel (7).
    var (_, parRegle) = await EditionsAttente("2001B88003", "488 000 003");
    const string Depose = "refus « Vous ne pouvez pas supprimer cette édition car elle a été déposée dans un coffre-fort. »",
                 Centralise = "refus « Vous ne pouvez pas supprimer cette édition car elle a été centralisée sur Infogreffe. »";
    string[] verdicts88003 =
    [
        "4100401 : " + Centralise, "4100402 : supprimable", "4100403 : " + Depose, "4100404 : supprimable", "4100405 : supprimable",
        "4100407 : supprimable",
        "4100408 : refus « Vous ne pouvez pas supprimer la minute de cette décision car c'est la seule que vous avez éditée. »",
        "4100409 : supprimable", "4100411 : supprimable",
        "4100412 : refus « Vous ne pouvez pas supprimer ce recommandé car il a été scanné : RECEPTION le 01/12/2026 »",
        "4100413 : supprimable", "4100414 : supprimable", "4100415 : " + Depose, "4100416 : supprimable",
        "4100417 : refus « Vous ne pouvez pas supprimer cette édition. »",
        "4100418 : refus « Vous ne pouvez pas supprimer cette édition : le service d'édition de RIG v2 la traite en ce moment (« 4 - Impression en cours... »). »",
        "4100419 : supprimable", "4100420 : " + Centralise,
    ];
    var verdictsLus88003 = parRegle?.Lignes.OrderBy(e => e.Id).Select(Verdict).ToArray() ?? [];
    Exiger(parRegle is { Rattachee: true, Total: 18 } && verdictsLus88003.SequenceEqual(verdicts88003),
        $"editions en attente, suppression : 2001B88003 -- chaque regle de RIG v2 et son jumeau, l'ordre des regles, la phase ({parRegle?.Total} lignes)");
    if (!verdictsLus88003.SequenceEqual(verdicts88003))
    {
        Console.WriteLine("      attendu :"); foreach (var a in verdicts88003) Console.WriteLine("        " + a);
        Console.WriteLine("      obtenu  :"); foreach (var o in verdictsLus88003) Console.WriteLine("        " + o);
    }

    // [REP] LES DESTINATAIRES DES DEMANDES DE L'AFFAIRE : le document interne d'abord (4100418 « Document interne », 4100419 sans
    // designation, y sont ramenes), puis un par designation, adresse, courriel, coffre, code et valeur, par designation. Le destinataire
    // d'une edition EMISE d'une demande lue en est (4100410) ; REFUS : celui d'une reeditee (4100421), d'une demande sans edition en attente
    // (4100431), d'une autre affaire (4100201) ; 4100405 est 4100403 (meme tout), 4100404 en differe par l'adresse, 4100415 par le coffre.
    // [INS] puis les institutionnels ACTIFS par type et libelle (EAINS2 inactif : refuse), le coffre d'EAINS3 vide tant qu'il n'a pas
    // demarre (jumeau EAINS4, demarre).
    await Sql("""
        INSERT INTO v2.DESTINATAIRE_INSTITUTIONNEL (DTINS_CODE, DTINS_LIBELLE, DTINS_TYPE, DTINS_BLOC_ADRESSE, DTINS_ADRESSE_MAIL, DTINS_NOM_COFFRE,
            DTINS_DATE_DEMARRAGE_COFFRE, DTINS_ACTIF) VALUES
            ('EAINS1', 'PROCUREUR BANC EA', 'PROC', 'PARQUET 38000 GRENOBLE', 'parquet@banc.example', 'COFFRE-PARQUET', NULL, 1),
            ('EAINS2', 'ANCIEN PROCUREUR EA', 'PROC', 'PARQUET 38000 GRENOBLE', NULL, NULL, NULL, 0),
            ('EAINS3', 'ETUDE FUTURE EA', 'AJMJ', NULL, NULL, 'COFFRE-FUTUR', DATEADD(day, 30, @j), 1),
            ('EAINS4', 'ETUDE DEMARREE EA', 'AJMJ', NULL, NULL, 'COFFRE-DEMARRE', DATEADD(day, -30, @j), 1);
        """, ("@j", jour));
    var (_, proposables) = await EditionsAttente("2001B88003", "488000003");
    static string Proposable(DestinataireProposable d)
        => $"{d.Id} | {(d.Institutionnel ? "institutionnel" : "source")} | {d.Designation} | {d.BlocAdresse} | {d.Courriel} | {d.NomCoffre} | "
           + $"{d.Type} | {d.CodeEntite} | {d.ValeurId}";
    var destinataires = proposables?.DestinatairesProposables ?? [];
    string[] sourceAttendue =
    [
        "DOCUMENT_INTERNE | source | Document interne |  |  |  |  |  | ",
        "DEMANDE_EDITION_4100410 | source | DESTINATAIRE EMISE INCLUSE |  |  |  |  |  | ",
        "DEMANDE_EDITION_4100401 | source | GREFFE BANC SUP |  |  |  |  |  | ",
        "DEMANDE_EDITION_4100415 | source | GREFFE BANC SUP |  |  | COFFRE-EA-DDFIP |  |  | ",
        "DEMANDE_EDITION_4100403 | source | SARL BANC SUPPRESSION | 1 RUE DU BANC 38000 GRENOBLE | sarl@banc.example | COFFRE-SUP |  | PART_F | V-SARL",
        "DEMANDE_EDITION_4100404 | source | SARL BANC SUPPRESSION | 2 RUE DU BANC 38000 GRENOBLE | sarl@banc.example | COFFRE-SUP |  | PART_F | V-SARL",
    ];
    var sourceLue = destinataires.Where(d => !d.Institutionnel).Select(Proposable).ToArray();
    Exiger(sourceLue.SequenceEqual(sourceAttendue),
        "editions en attente, destinataires proposables : ceux des demandes de l'affaire, document interne d'abord, un par destinataire, par designation");
    if (!sourceLue.SequenceEqual(sourceAttendue)) foreach (var o in sourceLue) Console.WriteLine("        obtenu : " + o);
    var institutionnels = destinataires.Where(d => d.Institutionnel).Select(Proposable).ToArray();
    int Rang(string code) => Array.FindIndex(institutionnels, d => d.StartsWith($"DESTINATAIRE_INSTITUTIONNEL_{code} |", StringComparison.Ordinal));
    Exiger(destinataires.SkipWhile(d => !d.Institutionnel).All(d => d.Institutionnel)
           && Rang("EAINS4") >= 0 && Rang("EAINS4") < Rang("EAINS3") && Rang("EAINS3") < Rang("EAINS1") && Rang("EAINS2") < 0
           && institutionnels.Contains("DESTINATAIRE_INSTITUTIONNEL_EAINS1 | institutionnel | PROCUREUR BANC EA | PARQUET 38000 GRENOBLE | "
                                       + "parquet@banc.example | COFFRE-PARQUET | PROC | INST_PROC | EAINS1")
           && institutionnels.Contains("DESTINATAIRE_INSTITUTIONNEL_EAINS3 | institutionnel | ETUDE FUTURE EA |  |  |  | AJMJ | INST_AJMJ | EAINS3")
           && institutionnels.Contains("DESTINATAIRE_INSTITUTIONNEL_EAINS4 | institutionnel | ETUDE DEMARREE EA |  |  | COFFRE-DEMARRE | AJMJ | INST_AJMJ | EAINS4"),
        "editions en attente, destinataires proposables : PUIS les institutionnels actifs par type et libelle (l'inactif refuse), le coffre "
        + $"vide tant qu'il n'a pas demarre ({string.Join(" ; ", institutionnels.Where(i => i.Contains(" EA |", StringComparison.Ordinal)))})");

    // [DOC] LES DOCUMENTS : les parametres FUSION_RIG affiches de la source des editions (DOSSIER_RCS, casse ignoree ; 4100420 n'a pas de
    // source : ceux qui n'en ont pas), par code. REFUS : masque (EA_DOC_CACHE), d'une autre generation (EA_DOC_CRYSTAL), d'une autre source
    // (EA_DOC_AUTRE ; INSTANCE n'est que la source de 4100431, d'une demande qui n'est pas lue). Jumeau de l'affaire : 2001B88001, dont les
    // editions n'ont pas de source, n'a que les documents sans source.
    await Sql("""
        INSERT INTO v2.PARAMETRE_EDITION (PRMED_CODE, PRMED_LIBELLE, PRMED_AFFICHER, PRMED_LISTE, PRMED_CODE_ENTITE_SOURCE) VALUES
            ('EA_DOC_B', 'Courrier banc B', 1, '<PARAMETRES CODE_ENTITE_SOURCE="DOSSIER_RCS" TYPE_GENERATION="FUSION_RIG" />', 'DOSSIER_RCS'),
            ('EA_DOC_A', 'Courrier banc A', 1, '<PARAMETRES TYPE_GENERATION="FUSION_RIG" CODE_ENTITE_SOURCE="dossier_rcs" />', 'dossier_rcs'),
            ('EA_DOC_SANS', 'Courrier banc sans source', 1, '<PARAMETRES TYPE_GENERATION="FUSION_RIG" />', NULL),
            ('EA_DOC_CACHE', 'Courrier banc masqué', 0, '<PARAMETRES TYPE_GENERATION="FUSION_RIG" />', 'DOSSIER_RCS'),
            ('EA_DOC_CRYSTAL', 'Courrier banc Crystal', 1, '<PARAMETRES TYPE_GENERATION="FUSION_CRYSTAL" />', 'DOSSIER_RCS'),
            ('EA_DOC_AUTRE', 'Courrier banc instance', 1, '<PARAMETRES TYPE_GENERATION="FUSION_RIG" />', 'INSTANCE');
        """);
    var (_, avecDocuments) = await EditionsAttente("2001B88003", "488000003");
    var documents = avecDocuments?.DocumentsProposables ?? [];
    int RangDoc(DocumentProposable[] liste, string code) => Array.FindIndex(liste, d => d.Code == code);
    Exiger(RangDoc(documents, "EA_DOC_A") >= 0 && RangDoc(documents, "EA_DOC_A") < RangDoc(documents, "EA_DOC_B") && RangDoc(documents, "EA_DOC_SANS") >= 0
           && documents.Single(d => d.Code == "EA_DOC_B") is { Libelle: "Courrier banc B", Source: "DOSSIER_RCS" }
           && RangDoc(documents, "EA_DOC_CACHE") < 0 && RangDoc(documents, "EA_DOC_CRYSTAL") < 0 && RangDoc(documents, "EA_DOC_AUTRE") < 0
           && documents.All(d => d.Source.ToUpperInvariant() is "DOSSIER_RCS" or ""),
        $"editions en attente, documents proposables : FUSION_RIG affiches de la source, par code ({string.Join(", ", documents.Select(d => d.Code))})");
    var (_, documents88001) = await EditionsAttente("2001B88001", "488000001");
    Exiger(documents88001?.DocumentsProposables is { } sansSource && RangDoc(sansSource, "EA_DOC_SANS") >= 0
           && RangDoc(sansSource, "EA_DOC_A") < 0 && RangDoc(sansSource, "EA_DOC_B") < 0 && sansSource.All(d => d.Source.Length == 0),
        $"editions en attente, documents proposables : 2001B88001, sans source, n'a que les documents sans source ({string.Join(", ", documents88001?.DocumentsProposables?.Select(d => d.Code) ?? [])})");

    // Rattachee a rien : ni destinataire ni document proposable (le numero de demonstration, lu plus haut).
    Exiger(affaireDemo is { DestinatairesProposables: null, DocumentsProposables: null },
        "editions en attente : une affaire rattachee a rien n'a ni destinataire ni document proposable");
}

// ============================================================ 8. ENREGISTRER LES CHANGEMENTS SUR LES EDITIONS EN ATTENTE (plan-8b84ee34, lot 2)
// Serveur/Socle/EcransGeneres/EcrivainEditionsAttente.cs (controles et sources RIG v2 en tete) par sa route POST, sur les editions de la
// section 7 ; messages attendus ecrits en toutes lettres (l'ecrivain est interne au serveur). Les REFUS d'abord, sur les donnees d'origine : chacun rend son message sur sa ligne, et RIEN ne bouge (editions, lignes Tribunal
// digital, groupes, journal des gestes). Puis les jumeaux acceptes : colonnes changees seules, aucune ligne inseree, une trace par edition.
{
    // Le modele de courriel (DMNED_EMAIL_TYPE, DEMANDE_EDITION.sql:51) de l'edition au courriel ; un lot direct (v2.LOT, jeu PROC_EDT_DIFF).
    await Sql("""
        IF COL_LENGTH('v2.DEMANDE_EDITION', 'DMNED_EMAIL_TYPE') IS NULL ALTER TABLE v2.DEMANDE_EDITION ADD DMNED_EMAIL_TYPE varchar(40) NULL;
        """);
    await Sql("""
        UPDATE v2.DEMANDE_EDITION SET DMNED_EMAIL_TYPE = 'BANC_MODELE' WHERE DMNED_ID_DMNED = 4100101;
        INSERT INTO v2.LOT (LOT_NOM, LOT_ACTIF, LOT_DIRECT) VALUES ('DIRECT_BANC_EA', 1, 1);
        """);
    const string Numero = "2001B88001", SirenAffaire = "488 000 001";
    async Task<(HttpStatusCode Code, ResultatGeste? R)> Enregistrer(string numero, string siren, params ChangementEditionAttente[] changements)
    {
        var reponse = await http.PostAsJsonAsync(RoutesEditionsAttente.EnregistrerPour(Greffe), new ChangementsEditionsAttente(numero, siren, changements), json);
        return (reponse.StatusCode, reponse.StatusCode is HttpStatusCode.OK or HttpStatusCode.UnprocessableEntity
            ? await reponse.Content.ReadFromJsonAsync<ResultatGeste>(json) : null);
    }
    // Ce qu'une ecriture changerait : les canaux de chaque edition du banc, le nombre de lignes des trois tables, le journal des gestes.
    Task<string> Edition(int id) => Valeur($"""
        SELECT CONCAT(DMNED_ID_DMNED, '|', DMNED_PHASE_TRAITEMENT, '|imp ', CONVERT(int, DMNED_IMPRESSION), ' x', DMNED_NOMBRE_EXEMPLAIRE, ' « ',
                      DMNED_IMPRIMANTE, ' » lot « ', DMNED_LOT, ' » groupe « ', DMNED_NUM_GROUPE, ' »|coffre ', CONVERT(int, DMNED_ENVOI_AU_COFFRE),
                      ' « ', DMNED_NOM_COFFRE_FORT, ' »|mel ', CONVERT(int, DMNED_ENVOI_PAR_MAIL), ' « ', DMNED_ADRESSE_MAIL_DESTINATAIRE, ' »')
        FROM v2.DEMANDE_EDITION WHERE DMNED_ID_DMNED = {id}
        """);
    Task<string> Etat() => Valeur("""
        SELECT CONCAT((SELECT STRING_AGG(CONCAT(DMNED_ID_DMNED, DMNED_PHASE_TRAITEMENT, CONVERT(int, DMNED_IMPRESSION), DMNED_NOMBRE_EXEMPLAIRE,
                       DMNED_IMPRIMANTE, DMNED_LOT, DMNED_NUM_GROUPE, CONVERT(int, DMNED_ENVOI_AU_COFFRE), DMNED_NOM_COFFRE_FORT,
                       CONVERT(int, DMNED_ENVOI_PAR_MAIL), DMNED_ADRESSE_MAIL_DESTINATAIRE), ';') WITHIN GROUP (ORDER BY DMNED_ID_DMNED)
                       FROM v2.DEMANDE_EDITION WHERE DMNED_ID_DMNED BETWEEN 4100100 AND 4100399),
                      ' / ', (SELECT COUNT(*) FROM v2.DEMANDE_EDITION), ' / ', (SELECT COUNT(*) FROM v2.DEMANDE_EDITION_TRIBUNAL_DIGITAL),
                      ' / ', (SELECT COUNT(*) FROM v2.GROUPE_IMPRESSION), ' / ', (SELECT COUNT(*) FROM soc.Journal))
        """);
    async Task Refuse(string quoi, string numero, string siren, int? id, string champ, string message, params ChangementEditionAttente[] changements)
    {
        var avant = await Etat();
        var (code, r) = await Enregistrer(numero, siren, changements);
        var erreurs = r?.Erreurs.Select(e => $"{e.Id}|{e.Champ}|{e.Message}").ToArray() ?? [];
        var attendues = id is null ? [] : new[] { $"{id}|{champ}|{message}" };
        var apres = await Etat();
        Exiger(code == HttpStatusCode.UnprocessableEntity && r is { Fait: false } && r.Message == message && erreurs.SequenceEqual(attendues) && apres == avant,
            $"editions en attente, refus {quoi} : 422 « {message} »{(id is null ? "" : $" sur la ligne {id} {champ}")}, RIEN d'ecrit "
            + $"(obtenu {(int)code} « {r?.Message} » [{string.Join(" / ", erreurs)}], base {(apres == avant ? "inchangee" : "CHANGEE")})");
    }
    ChangementEditionAttente Ch(int id) => new(id);

    // LES QUATRE JUMEAUX DU CRITERE, puis les autres controles. Chacun nomme l'edition et son motif.
    await Refuse("demande emise (E)", Numero, SirenAffaire, 4100105, "", "L'édition « Lettre émise » n'est plus en attente (phase « 5 - Emise / Terminée ») : rien n'y est modifiable.",
                 Ch(4100105) with { Exemplaires = 2 });
    await Refuse("demande emise en erreur (EZ)", Numero, SirenAffaire, 4100106, "", "L'édition « Courriel en erreur » n'est plus en attente (phase « 5 - ERREUR ») : rien n'y est modifiable.",
                 Ch(4100106) with { Courriel = false });
    await Refuse("edition d'une autre affaire", Numero, SirenAffaire, 4100201, "", "L'édition 4100201 n'est pas une édition de l'affaire 2001B88001 : rien n'y est modifié.",
                 Ch(4100201) with { Exemplaires = 2 });
    await Refuse("courriel incorrect", Numero, SirenAffaire, 4100101, ColonnesEditionAttente.Courriel, "Le courriel (parquet@banc) n'est pas correct.",
                 Ch(4100101) with { AdresseCourriel = "parquet@banc" });
    // Cas 4 (demande du 10/12/2026, conv-2444) : la regle commune (AdresseCourriel) reste celle de RIG v2, ni accent ni apostrophe.
    await Refuse("courriel accentue (cas 4)", Numero, SirenAffaire, 4100101, ColonnesEditionAttente.Courriel, "Le courriel (élodie@banc.example) n'est pas correct.",
                 Ch(4100101) with { AdresseCourriel = "parquet@banc.example; élodie@banc.example" });
    await Refuse("courriel avec apostrophe (cas 4)", Numero, SirenAffaire, 4100101, ColonnesEditionAttente.Courriel, "Le courriel (o'brien@banc.example) n'est pas correct.",
                 Ch(4100101) with { AdresseCourriel = "o'brien@banc.example" });
    await Refuse("canal non modifiable (imprimante d'une edition groupee, P)", Numero, SirenAffaire, 4100102, ColonnesEditionAttente.Impression,
                 "L'édition « Publicité Trésor » est déjà dans le groupe d'impression BANC-EA-G1 : elle s'imprime sur l'imprimante et dans le lot du groupe, qui ne se changent plus.", Ch(4100102) with { Imprimante = "IMP-AUTRE-02" });
    await Refuse("canal non modifiable (edition en cours, GT)", Numero, SirenAffaire, 4100103, "", "L'édition « Lettre de relance » est en cours de traitement par la chaîne d'édition de RIG v2 (phase « 3 - Génération en cours... ») : rien n'y est modifiable.",
                 Ch(4100103) with { Exemplaires = 2 });
    await Refuse("Tribunal digital a cocher, annuaire eteint", Numero, SirenAffaire, 4100104, ColonnesEditionAttente.TribunalDigital,
                 TribunalDigitalEdition.SansAnnuaire, Ch(4100104) with { TribunalDigital = true });
    await Refuse("courriel coche sans adresse", Numero, SirenAffaire, 4100104, ColonnesEditionAttente.Courriel, "L'envoi par courriel nécessite un courriel valide et le type de message à envoyer. Le courriel  n'est pas correct.",
                 Ch(4100104) with { Courriel = true });
    await Refuse("courriel sans modele", Numero, SirenAffaire, 4100104, ColonnesEditionAttente.Courriel, "L'envoi par courriel nécessite le type de message à envoyer. Le modèle de courriel  n'est pas correct.",
                 Ch(4100104) with { Courriel = true, AdresseCourriel = "greffe@banc.example" });
    await Refuse("exemplaires a 0", Numero, SirenAffaire, 4100101, ColonnesEditionAttente.Impression, "Attention, le nombre d'exemplaire d'une édition doit être positif",
                 Ch(4100101) with { Exemplaires = 0 });
    await Refuse("impression sans imprimante ni file differee", Numero, SirenAffaire, 4100104, ColonnesEditionAttente.Impression,
                 "Vous n'avez pas sélectionné de file différée ni d'imprimante.", Ch(4100104) with { Impression = true });
    await Refuse("file differee sans lot ouvert", Numero, SirenAffaire, 4100104, ColonnesEditionAttente.Impression,
                 "Aucun lot « LOT_FERME_BANC » ouvert dans les éditions différées : l'édition « Injonction » ne peut pas y être rangée (rien n'est créé ici).", Ch(4100104) with { Impression = true, Lot = "LOT_FERME_BANC" });
    await Refuse("affaire de demonstration (004151)", "004151", "318 552 007", null, "",
                 "Aucun dossier RCS de la base du greffe ne porte le numéro de gestion « 004151 » avec le SIREN « 318552007 » : l'affaire n'est rattachée à aucune demande d'édition.", Ch(4100301) with { Exemplaires = 2 });
    await Refuse("envoi mixte (un changement valide, une edition emise)", Numero, SirenAffaire, 4100105, "",
                 "L'édition « Lettre émise » n'est plus en attente (phase « 5 - Emise / Terminée ») : rien n'y est modifiable.", Ch(4100101) with { Exemplaires = 3 }, Ch(4100105) with { Exemplaires = 2 });
    await Refuse("aucun changement (la valeur de la base renvoyee)", Numero, SirenAffaire, null, "", "Aucun changement : rien n'est enregistré.",
                 Ch(4100101) with { Exemplaires = 2, Imprimante = "IMP-GREFFE-01", Courriel = true, TribunalDigital = true });
    var anonymeEcrit = await anonyme.PostAsJsonAsync(RoutesEditionsAttente.EnregistrerPour(Greffe),
                                                     new ChangementsEditionsAttente(Numero, SirenAffaire, [Ch(4100101) with { Exemplaires = 3 }]), json);
    Exiger(anonymeEcrit.StatusCode == HttpStatusCode.Unauthorized, $"editions en attente, ecriture sans session -> 401 ({(int)anonymeEcrit.StatusCode})");

    // LES JUMEAUX ACCEPTES, en un envoi : 4100101 (C, hors groupe : exemplaires, imprimante, coffre, adresses -- une adresse nommee, RegEx.Email),
    // 4100102 (P groupee : decochee, elle passe E et reste dans son groupe ; son imprimante renvoyee telle que lue n'est pas un changement),
    // 4100104 (IZ : a imprimer dans le lot AMI_BANC_EA, elle rejoint son groupe en cours BANC-EA-G1).
    var comptes = await Valeur("""
        SELECT CONCAT((SELECT COUNT(*) FROM v2.DEMANDE_EDITION), ' / ', (SELECT COUNT(*) FROM v2.DEMANDE_EDITION_TRIBUNAL_DIGITAL), ' / ',
                      (SELECT COUNT(*) FROM v2.GROUPE_IMPRESSION))
        """);
    var journalAvant = int.Parse(await Valeur("SELECT COUNT(*) FROM soc.Journal"));
    var intactAvant = await Valeur("SELECT CONCAT(DMNED_LIBELLE_DOCUMENT, DMNED_DESIGNATION_DESTINATAIRE, DMNED_EMAIL_TYPE, DMNED_ID_DMND) FROM v2.DEMANDE_EDITION WHERE DMNED_ID_DMNED = 4100101");
    var (codeFait, fait) = await Enregistrer(Numero, SirenAffaire,
        Ch(4100101) with { Exemplaires = 3, Imprimante = "IMP-GREFFE-02", CoffreFort = true, NomCoffreFort = "3801_GRENOBLE_PARQUET",
                           // Cas 1, 2 et 3 (conv-2444) : espaces autour du « ; », « ; » final, adresse nommee ; la base garde l'adresse nettoyee.
                           Courriel = true, AdresseCourriel = "parquet@banc.example ; Greffe <greffe@banc.example>;", TribunalDigital = true },
        Ch(4100102) with { Impression = false, Imprimante = "IMP-LOT-EA" },
        Ch(4100104) with { Impression = true, Lot = "AMI_BANC_EA" });
    Exiger(codeFait == HttpStatusCode.OK && fait is { Fait: true, Message: "3 éditions enregistrées." }
           && (fait.Ids ?? []).SequenceEqual(["4100101", "4100102", "4100104"]),
        $"editions en attente, enregistrement : 200, 3 editions ecrites ({(int)codeFait} « {fait?.Message} » [{string.Join(", ", fait?.Ids ?? [])}])");
    string[] ecrites =
    [
        "4100101|C|imp 1 x3 « IMP-GREFFE-02 » lot «  » groupe «  »|coffre 1 « 3801_GRENOBLE_PARQUET »|mel 1 « parquet@banc.example;Greffe <greffe@banc.example> »",
        "4100102|E|imp 0 x1 « IMP-AUTRE » lot « AMI_BANC_EA » groupe « BANC-EA-G1 »|coffre 1 « 3801_GRENOBLE_DDFIP »|mel 0 «  »",
        "4100104|IZ|imp 1 x1 «  » lot « AMI_BANC_EA » groupe « BANC-EA-G1 »|coffre 0 «  »|mel 0 «  »",
    ];
    var relues = new[] { await Edition(4100101), await Edition(4100102), await Edition(4100104) };
    Exiger(relues.SequenceEqual(ecrites), "editions en attente, enregistrement : les colonnes changees relues dans la base, et elles seules");
    if (!relues.SequenceEqual(ecrites))
    {
        Console.WriteLine("      attendu :"); foreach (var a in ecrites) Console.WriteLine("        " + a);
        Console.WriteLine("      obtenu  :"); foreach (var o in relues) Console.WriteLine("        " + o);
    }
    // L'adresse enregistree, renvoyee avec des espaces (cas 1) ou un « ; » final (cas 2) : la meme une fois nettoyee, ce n'est pas un changement.
    await Refuse("aucun changement (cas 1 : espaces autour du « ; »)", Numero, SirenAffaire, null, "", "Aucun changement : rien n'est enregistré.",
                 Ch(4100101) with { AdresseCourriel = "parquet@banc.example ; Greffe <greffe@banc.example>" });
    await Refuse("aucun changement (cas 2 : « ; » final)", Numero, SirenAffaire, null, "", "Aucun changement : rien n'est enregistré.",
                 Ch(4100101) with { AdresseCourriel = "parquet@banc.example;Greffe <greffe@banc.example>;" });
    Exiger(await Valeur("""
               SELECT CONCAT((SELECT COUNT(*) FROM v2.DEMANDE_EDITION), ' / ', (SELECT COUNT(*) FROM v2.DEMANDE_EDITION_TRIBUNAL_DIGITAL), ' / ',
                             (SELECT COUNT(*) FROM v2.GROUPE_IMPRESSION))
               """) == comptes
           && await Valeur("SELECT CONCAT(DMNED_LIBELLE_DOCUMENT, DMNED_DESIGNATION_DESTINATAIRE, DMNED_EMAIL_TYPE, DMNED_ID_DMND) FROM v2.DEMANDE_EDITION WHERE DMNED_ID_DMNED = 4100101") == intactAvant
           && await Valeur("SELECT CONCAT(DETD_ID_DMNED, DETD_SIREN) FROM v2.DEMANDE_EDITION_TRIBUNAL_DIGITAL WHERE DETD_ID_DETD = 4100901") == "4100101130000001",
        $"editions en attente, enregistrement : rien d'insere (editions / Tribunal digital / groupes : {comptes}), le reste de la ligne et sa ligne Tribunal digital intacts");
    var traces = await Valeur("""
        SELECT STRING_AGG(CONCAT(IdObjet, ' ', Famille, ' ', Verbe, ' ', Ecran, ' : ', Objet), ' / ') WITHIN GROUP (ORDER BY IdObjet)
        FROM soc.Journal WHERE IdObjet IN ('4100101', '4100102', '4100104') AND Famille = 'demande'
        """);
    Exiger(int.Parse(await Valeur("SELECT COUNT(*) FROM soc.Journal")) == journalAvant + 3
           && traces == "4100101 demande a modifie Éditions de l'affaire : l'édition « Publicité Procureur » pour MONSIEUR LE PROCUREUR / "
                      + "4100102 demande a modifie Éditions de l'affaire : l'édition « Publicité Trésor » pour DIRECTION DES FINANCES PUBLIQUES / "
                      + "4100104 demande a modifie Éditions de l'affaire : l'édition « Injonction » pour GREFFE BANC",
        $"editions en attente, enregistrement : une trace « demande », « a modifie » par edition ({traces})");
    var trace102 = await Valeur("SELECT CONCAT(Avant, ' -> ', Apres) FROM soc.Journal WHERE IdObjet = '4100102' AND Famille = 'demande'");
    Exiger(trace102.Contains("Impression", StringComparison.Ordinal) && trace102.Contains("4 - Impression", StringComparison.Ordinal)
           && trace102.Contains("5 - Emise", StringComparison.Ordinal) && !trace102.Contains("Imprimante", StringComparison.Ordinal),
        $"editions en attente, trace de 4100102 : l'impression et la phase P -> E avant et apres, pas l'imprimante renvoyee inchangee ({trace102})");

    // Le jumeau accepte de « autre affaire » : la meme edition 4100201, par SON affaire ; dans un lot direct, elle ne rejoint aucun groupe.
    var (codeAutre, autreFait) = await Enregistrer("2001B88002", "488000002", Ch(4100201) with { Exemplaires = 2, Lot = "DIRECT_BANC_EA" });
    Exiger(codeAutre == HttpStatusCode.OK && autreFait is { Fait: true }
           && await Edition(4100201) == "4100201|C|imp 1 x2 «  » lot « DIRECT_BANC_EA » groupe «  »|coffre 0 «  »|mel 0 «  »",
        $"editions en attente, l'edition 4100201 par son affaire 2001B88002 : ecrite, lot direct sans groupe ({(int)codeAutre} « {autreFait?.Message} », {await Edition(4100201)})");

    // LE MODELE DE COURRIEL (cas 5, demande du 10/12/2026, conv-2444) : la lecture rend les modeles du greffe (v2.EMAIL_MODEL, sans ceux
    // reserves a Amitel pour un agent du greffe, TreeviewEditions._GetMails) et celui de chaque edition (Courriel.Nature) ; l'ecriture
    // accepte un modele du greffe, refuse un modele inconnu ou vide sur un courriel coche. Colonnes de RIG v2 (EMAIL_MODEL.sql,
    // DEMANDE_EDITION.sql), ajoutees si les jeux ne les ont pas posees ; l'INSERT dans un second lot (colonnes ajoutees par ALTER).
    await Sql("""
        IF OBJECT_ID(N'v2.EMAIL_MODEL') IS NULL CREATE TABLE v2.EMAIL_MODEL (EMAILMOD_TYPE varchar(50) NOT NULL PRIMARY KEY);
        IF COL_LENGTH('v2.EMAIL_MODEL', 'EMAILMOD_LIBELLE_ECRAN') IS NULL ALTER TABLE v2.EMAIL_MODEL ADD EMAILMOD_LIBELLE_ECRAN varchar(100) NULL;
        IF COL_LENGTH('v2.EMAIL_MODEL', 'EMAILMOD_ONLY_AMITEL') IS NULL ALTER TABLE v2.EMAIL_MODEL ADD EMAILMOD_ONLY_AMITEL bit NOT NULL DEFAULT (0);
        IF COL_LENGTH('v2.DEMANDE_EDITION', 'DMNED_EMAIL_SUJET') IS NULL ALTER TABLE v2.DEMANDE_EDITION ADD DMNED_EMAIL_SUJET varchar(200) NULL;
        IF COL_LENGTH('v2.DEMANDE_EDITION', 'DMNED_EMAIL_CORPS') IS NULL ALTER TABLE v2.DEMANDE_EDITION ADD DMNED_EMAIL_CORPS varchar(max) NULL;
        """);
    await Sql("""
        INSERT INTO v2.EMAIL_MODEL (EMAILMOD_TYPE, EMAILMOD_LIBELLE_ECRAN, EMAILMOD_ONLY_AMITEL) VALUES
            ('BANC_MODELE', 'Modèle du banc', 0), ('BANC_AUTRE', 'Autre modèle du banc', 0), ('BANC_AMITEL', 'Réservé Amitel', 1);
        UPDATE v2.DEMANDE_EDITION SET DMNED_EMAIL_SUJET = 'Ancien sujet', DMNED_EMAIL_CORPS = 'Ancien corps' WHERE DMNED_ID_DMNED = 4100101;
        """);
    static string Modeles(EditionsAttenteLues? lues) => string.Join(" ; ", (lues?.ModelesCourriel ?? []).Select(m => $"{m.Type} = {m.Libelle}"));
    async Task<EditionsAttenteLues?> LuesAffaire()
    {
        var reponse = await http.GetAsync(RoutesEditionsAttente.Pour(Greffe, Numero, SirenAffaire));
        return reponse.IsSuccessStatusCode ? await reponse.Content.ReadFromJsonAsync<EditionsAttenteLues>(json) : null;
    }
    var avecModeles = await LuesAffaire();
    var modelesLus = (avecModeles?.ModelesCourriel ?? []).Where(m => m.Type.StartsWith("BANC_", StringComparison.Ordinal)).Select(m => $"{m.Type} = {m.Libelle}");
    Exiger(modelesLus.SequenceEqual(["BANC_AUTRE = Autre modèle du banc", "BANC_MODELE = Modèle du banc"])
           && avecModeles?.Lignes.FirstOrDefault(l => l.Id == 4100101)?.Courriel.Nature == "BANC_MODELE",
        $"editions en attente, modele de courriel : les modeles du greffe par type, sans celui reserve a Amitel, et celui de 4100101 ({Modeles(avecModeles)} ; "
        + $"4100101 « {avecModeles?.Lignes.FirstOrDefault(l => l.Id == 4100101)?.Courriel.Nature} »)");
    await Sql("UPDATE soc.Compte SET EstAmitel = 1 WHERE CompteWindows = @a", ("@a", Agent));
    var modelesAmitel = await LuesAffaire();
    await Sql("UPDATE soc.Compte SET EstAmitel = 0 WHERE CompteWindows = @a", ("@a", Agent));
    Exiger((modelesAmitel?.ModelesCourriel ?? []).Any(m => m.Type == "BANC_AMITEL"),
        $"editions en attente, modele de courriel : un agent d'Amitel se voit proposer le modele reserve a Amitel ({Modeles(modelesAmitel)})");

    await Refuse("modele de courriel inconnu", Numero, SirenAffaire, 4100101, ColonnesEditionAttente.Courriel,
                 "Le modèle de courriel « INCONNU_BANC » n'existe pas dans les modèles du greffe.", Ch(4100101) with { ModeleCourriel = "INCONNU_BANC" });
    await Refuse("modele de courriel retire d'un courriel coche", Numero, SirenAffaire, 4100101, ColonnesEditionAttente.Courriel,
                 "L'envoi par courriel nécessite le type de message à envoyer. Le modèle de courriel  n'est pas correct.", Ch(4100101) with { ModeleCourriel = "" });
    await Refuse("aucun changement (le modele de la base renvoye)", Numero, SirenAffaire, null, "", "Aucun changement : rien n'est enregistré.",
                 Ch(4100101) with { ModeleCourriel = "BANC_MODELE" });
    // Les jumeaux acceptes, en un envoi : 4100101 change de modele (son ancien sujet et son ancien corps sont effaces, le batch d'envoi prend
    // ceux du nouveau modele, EditionLot2EnvoieMail.cs:113-114) ; 4100104, refusee plus haut faute de modele, part au courriel avec le sien.
    var (codeModele, faitModele) = await Enregistrer(Numero, SirenAffaire, Ch(4100101) with { ModeleCourriel = "BANC_AUTRE" },
        Ch(4100104) with { Courriel = true, AdresseCourriel = "greffe@banc.example", ModeleCourriel = "BANC_MODELE" });
    var modelesEcrits = await Valeur("""
        SELECT STRING_AGG(CONCAT(DMNED_ID_DMNED, ' ', DMNED_EMAIL_TYPE, ' « ', DMNED_EMAIL_SUJET, ' » « ', DMNED_EMAIL_CORPS, ' » mel ',
                              CONVERT(int, DMNED_ENVOI_PAR_MAIL), ' ', DMNED_ADRESSE_MAIL_DESTINATAIRE), ' / ') WITHIN GROUP (ORDER BY DMNED_ID_DMNED)
        FROM v2.DEMANDE_EDITION WHERE DMNED_ID_DMNED IN (4100101, 4100104)
        """);
    var traceModele = await Valeur("SELECT TOP (1) CONCAT(Avant, ' -> ', Apres) FROM soc.Journal WHERE IdObjet = '4100101' AND Famille = 'demande' ORDER BY Id DESC");
    Exiger(codeModele == HttpStatusCode.OK && faitModele is { Fait: true }
           && modelesEcrits == "4100101 BANC_AUTRE «  » «  » mel 1 parquet@banc.example;Greffe <greffe@banc.example> / 4100104 BANC_MODELE «  » «  » mel 1 greffe@banc.example"
           && traceModele.Contains("BANC_MODELE", StringComparison.Ordinal) && traceModele.Contains("BANC_AUTRE", StringComparison.Ordinal),
        $"editions en attente, modele de courriel choisi : ecrit, sujet et corps de l'ancien modele effaces, trace avant et apres "
        + $"({(int)codeModele} « {faitModele?.Message} » [{string.Join(" / ", faitModele?.Erreurs.Select(e => e.Message) ?? [])}] ; {modelesEcrits} ; {traceModele})");

    // LE MODE D'ENVOI POSTAL (plan-b3a40c25 lot 3). LECTURE : le masque DMNED_MODE_ENVOI traduit comme RIG v2 le lit (_GetModeEnvoi,
    // DemandeEditionPourServices.cs:203-230, bits :89-100) -- LRAR (64) avant LR (1024), un masque negatif (« pose probleme si -1 », :322) ou
    // NULL en lettre simple. Valeurs de RIG_DEV (mesure du 10/12/2026 : NULL, 8, 0, 64, -1, 520, 512, 576, 256, 136), plus 1024 et 1088 que
    // RIG v2 pose depuis le parametre d'edition (DemandeEdition.cs:4158-4171). Colonne int NULL comme dans RIG_DEV.
    // ECRITURE : RIG v2 ne change pas le mode d'une edition deja en file (en-tete de EcrivainEditionsAttente.cs, MODE D'ENVOI) -- un autre
    // mode est refuse, le masque reste ; le mode lu renvoye n'est pas un changement ; jumeau accepte : renvoye avec un autre changement.
    await Sql("IF COL_LENGTH('v2.DEMANDE_EDITION', 'DMNED_MODE_ENVOI') IS NULL ALTER TABLE v2.DEMANDE_EDITION ADD DMNED_MODE_ENVOI int NULL;");
    (int? Masque, string Attendu)[] modesBanc =
        [(64, "lrar"), (1024, "lr"), (1088, "lrar"), (576, "lrar"), (8, "simple"), (520, "simple"), (0, "simple"), (-1, "simple"), (null, "simple")];
    var modesObtenus = new List<string>();
    foreach (var (masque, _) in modesBanc)
    {
        await Sql("UPDATE v2.DEMANDE_EDITION SET DMNED_MODE_ENVOI = @m WHERE DMNED_ID_DMNED = 4100101", ("@m", masque));
        var lu = (await LuesAffaire())?.Lignes.FirstOrDefault(l => l.Id == 4100101)?.Impression.ModeEnvoi ?? "illisible";
        modesObtenus.Add($"{masque?.ToString(System.Globalization.CultureInfo.InvariantCulture) ?? "NULL"} -> {lu}");
    }
    var modesAttendus = modesBanc.Select(m => $"{m.Masque?.ToString(System.Globalization.CultureInfo.InvariantCulture) ?? "NULL"} -> {m.Attendu}");
    Exiger(modesObtenus.SequenceEqual(modesAttendus),
        $"editions en attente, mode d'envoi lu du masque de RIG v2 : 64 en lrar, 1024 en lr, LRAR avant LR, -1, NULL et le reste en simple ({string.Join(" ; ", modesObtenus)})");
    await Sql("UPDATE v2.DEMANDE_EDITION SET DMNED_MODE_ENVOI = 64 WHERE DMNED_ID_DMNED = 4100101");
    Task<string> MasqueBanc() => Valeur("SELECT ISNULL(CONVERT(varchar(11), DMNED_MODE_ENVOI), 'NULL') FROM v2.DEMANDE_EDITION WHERE DMNED_ID_DMNED = 4100101");
    await Refuse("mode d'envoi change sur une edition en file (LRAR -> LR)", Numero, SirenAffaire, 4100101, ColonnesEditionAttente.Impression,
                 "Le mode d'envoi (Simple, LR, LRAR) ne se change pas sur une édition déjà en file : RIG v2 le pose à la création de l'édition.",
                 Ch(4100101) with { ModeEnvoi = "lr" });
    var masqueApresRefus = await MasqueBanc();
    await Refuse("aucun changement (le mode d'envoi de la base renvoye)", Numero, SirenAffaire, null, "", "Aucun changement : rien n'est enregistré.",
                 Ch(4100101) with { ModeEnvoi = "lrar" });
    var (codeMode, faitMode) = await Enregistrer(Numero, SirenAffaire, Ch(4100101) with { ModeEnvoi = "lrar", Exemplaires = 4 });
    var apresJumeauMode = await Valeur("SELECT CONCAT(DMNED_MODE_ENVOI, ' x', DMNED_NOMBRE_EXEMPLAIRE) FROM v2.DEMANDE_EDITION WHERE DMNED_ID_DMNED = 4100101");
    Exiger(masqueApresRefus == "64" && codeMode == HttpStatusCode.OK && faitMode is { Fait: true } && apresJumeauMode == "64 x4",
        $"editions en attente, mode d'envoi : le refus laisse le masque ({masqueApresRefus}) ; jumeau, le mode lu renvoye avec 4 exemplaires "
        + $"est enregistre sans toucher au masque ({(int)codeMode} « {faitMode?.Message} » ; {apresJumeauMode})");
    await Sql("UPDATE v2.DEMANDE_EDITION SET DMNED_MODE_ENVOI = NULL, DMNED_NOMBRE_EXEMPLAIRE = 3 WHERE DMNED_ID_DMNED = 4100101");
    // La suite (section 9) part des editions telles que les jumeaux d'origine les laissent.
    await Sql("""
        UPDATE v2.DEMANDE_EDITION SET DMNED_EMAIL_TYPE = 'BANC_MODELE' WHERE DMNED_ID_DMNED = 4100101;
        UPDATE v2.DEMANDE_EDITION SET DMNED_EMAIL_TYPE = NULL, DMNED_ENVOI_PAR_MAIL = 0, DMNED_ADRESSE_MAIL_DESTINATAIRE = NULL WHERE DMNED_ID_DMNED = 4100104;
        """);
}

// ============================================================ 9. AJOUTER ET RETIRER UN DESTINATAIRE (plan-b3b4f134, lot 3, 05/12/2026)
// Serveur/Socle/EcransGeneres/EcrivainEditionsAttente.cs (en-tete : [AJ] et [RET]) par sa route POST, sur les editions des sections 7, 7b et
// 8 telles qu'elles les laissent ; messages ecrits en toutes lettres. Les REFUS d'abord : chacun rend son motif sur l'ajout (ajout:<rang>)
// ou sur l'edition, et RIEN ne bouge (editions, copies des supprimees, historique, evenements, journal des gestes). Puis les jumeaux
// acceptes : la demande d'edition creee, relue par la route GET ; l'edition retiree, absente de la relecture, sa copie dans
// v2.DEMANDE_EDITION_SUPPRIMEE, son historique et ses evenements effaces, la reeditee qui la designait detachee. Tables de la suppression
// aux types de RIG v2 (BaseDeDonnées\RigDatabase\dbo\Tables), creees si absentes ; l'historique porte la cle etrangere de RIG v2 vers
// DEMANDE_EDITION : l'edition ne s'efface qu'apres lui.
{
    await Sql("""
        IF OBJECT_ID(N'v2.DEMANDE_EDITION_SUPPRIMEE') IS NULL
            CREATE TABLE v2.DEMANDE_EDITION_SUPPRIMEE (DMNES_ID_DMNES int IDENTITY (1, 1) NOT NULL PRIMARY KEY, DMNES_ID_DMNED int NOT NULL,
                DMNES_ID_DMND int NULL, DMNES_PHASE_TRAITEMENT varchar(10) NOT NULL, DMNES_ETAT_EMISSION varchar(5) NOT NULL,
                DMNES_LIBELLE_DOCUMENT varchar(255) NOT NULL, DMNES_DESIGNATION_DESTINATAIRE varchar(255) NULL,
                DMNES_AUTEUR_SUPPRESSION varchar(100) NULL, DMNES_DATE_SUPPRESSION datetime NULL);
        IF OBJECT_ID(N'v2.DEMANDE_EDITION_HISTO') IS NULL
            CREATE TABLE v2.DEMANDE_EDITION_HISTO (DMNEH_ID_DMNEH int IDENTITY (1, 1) NOT NULL PRIMARY KEY,
                DMNEH_ID_DMNED int NOT NULL CONSTRAINT FK_BANC_DEMANDE_EDITION_HISTO FOREIGN KEY REFERENCES v2.DEMANDE_EDITION (DMNED_ID_DMNED));
        IF OBJECT_ID(N'v2.JOURNAL_EVENEMENT') IS NULL
            CREATE TABLE v2.JOURNAL_EVENEMENT (JREVT_ID_JREVT int IDENTITY (1, 1) NOT NULL PRIMARY KEY, JREVT_NOM_TABLE varchar(255) NULL,
                JREVT_CHAMP_CLE varchar(255) NULL, JREVT_VALEUR_CLE varchar(255) NULL, JREVT_LIBELLE_EVENEMENT varchar(3000) NULL);
        IF OBJECT_ID(N'v2.DEMANDE_EDITION_EMAIL') IS NULL
            CREATE TABLE v2.DEMANDE_EDITION_EMAIL (DMEEE_ID_DMEEE int IDENTITY (1, 1) NOT NULL PRIMARY KEY, DMEEE_ID_DMNED int NOT NULL);
        """);
    // 4100414 (88003, supprimable en 7b) se retirera : son historique, son evenement, et la reeditee 4100422 qui la designe. Jumeaux qui
    // restent : l'historique et l'evenement de 4100413, qui a un courriel prepare (refusee).
    await Sql("""
        INSERT INTO v2.DEMANDE_EDITION_HISTO (DMNEH_ID_DMNED) VALUES (4100414), (4100413);
        INSERT INTO v2.JOURNAL_EVENEMENT (JREVT_NOM_TABLE, JREVT_CHAMP_CLE, JREVT_VALEUR_CLE, JREVT_LIBELLE_EVENEMENT) VALUES
            ('DEMANDE_EDITION', 'DMNED_ID_DMNED', '4100414', 'Banc : evenement de l''edition retiree'),
            ('DEMANDE_EDITION', 'DMNED_ID_DMNED', '4100413', 'Banc : evenement d''une edition qui reste');
        INSERT INTO v2.DEMANDE_EDITION_EMAIL (DMEEE_ID_DMNED) VALUES (4100413);
        INSERT INTO v2.DEMANDE_EDITION (DMNED_ID_DMNED, DMNED_ID_DMND, DMNED_PHASE_TRAITEMENT, DMNED_LIBELLE_DOCUMENT, DMNED_DESIGNATION_DESTINATAIRE,
            DMNED_BLOC_ADRESSE_DESTINATAIRE, DMNED_TYPE_PAPIER, DMNED_IMPRESSION, DMNED_NOMBRE_EXEMPLAIRE, DMNED_ENVOI_AU_COFFRE, DMNED_NOM_COFFRE_FORT,
            DMNED_CODE_CFECP, DMNED_ENVOI_PAR_MAIL, DMNED_ADRESSE_MAIL_DESTINATAIRE, DMNED_HAS_NUMLRAR, DMNED_IS_NON_SUPPRESSIBLE, DMNED_HAS_NUMLR,
            DMNED_MASQUER_COFFRE_FORT, DMNED_NUM_DOCUMENT_EDITION, DMNED_TYPE_DOCUMENT, DMNED_CODE_ENTITE_SOURCE, DMNED_VALEUR_ID_SOURCE,
            DMNED_NUM_LRAR, DMNED_ID_EMAIL_ENVOYE, DMNED_ID_DMNED_REEDITEE, DMNED_CODE_ENTITE_DESTINATAIRE, DMNED_VALEUR_ID_DESTINATAIRE) VALUES
            (4100422, 4100041, 'E', 'Rééditée de 4100414', 'REEDITEE DE 4100414', '', 'NORMAL', 1, 1, 0, NULL, NULL, 0, NULL, 0, 0, 0, 0,
             NULL, NULL, 'DOSSIER_RCS', '88003', NULL, NULL, 4100414, NULL, NULL);
        """);
    const string N1 = "2001B88001", S1 = "488000001", N3 = "2001B88003", S3 = "488 000 003";
    async Task<(HttpStatusCode Code, ResultatGeste? R)> EnvoyerEA(string numero, string siren, ChangementEditionAttente[] changements,
                                                                  AjoutEditionAttente[]? ajouts = null, int[]? suppressions = null)
    {
        var reponse = await http.PostAsJsonAsync(RoutesEditionsAttente.EnregistrerPour(Greffe),
                                                 new ChangementsEditionsAttente(numero, siren, changements, ajouts, suppressions), json);
        return (reponse.StatusCode, reponse.StatusCode is HttpStatusCode.OK or HttpStatusCode.UnprocessableEntity
            ? await reponse.Content.ReadFromJsonAsync<ResultatGeste>(json) : null);
    }
    async Task<EditionsAttenteLues?> LuesEA(string numero, string siren)
    {
        var reponse = await http.GetAsync(RoutesEditionsAttente.Pour(Greffe, numero, siren));
        return reponse.IsSuccessStatusCode ? await reponse.Content.ReadFromJsonAsync<EditionsAttenteLues>(json) : null;
    }
    // Ce qu'un envoi changerait : les editions du banc, les tables de la suppression, le journal des gestes.
    Task<string> EtatEA() => Valeur("""
        SELECT CONCAT((SELECT COUNT(*) FROM v2.DEMANDE_EDITION), ' / ',
                      (SELECT STRING_AGG(CONCAT(DMNED_ID_DMNED, DMNED_PHASE_TRAITEMENT, DMNED_NOMBRE_EXEMPLAIRE, CONVERT(int, DMNED_IMPRESSION),
                                                DMNED_DESIGNATION_DESTINATAIRE, DMNED_ID_DMNED_REEDITEE), ';') WITHIN GROUP (ORDER BY DMNED_ID_DMNED)
                       FROM v2.DEMANDE_EDITION WHERE DMNED_ID_DMNED BETWEEN 4100100 AND 4100499), ' / ',
                      (SELECT COUNT(*) FROM v2.DEMANDE_EDITION_SUPPRIMEE), ' / ', (SELECT COUNT(*) FROM v2.DEMANDE_EDITION_HISTO), ' / ',
                      (SELECT COUNT(*) FROM v2.JOURNAL_EVENEMENT), ' / ', (SELECT COUNT(*) FROM soc.Journal))
        """);
    async Task RefuseEA(string quoi, string numero, string siren, string[] attendues, ChangementEditionAttente[] changements,
                        AjoutEditionAttente[]? ajouts = null, int[]? suppressions = null, string? motif = null)
    {
        var avant = await EtatEA();
        var (code, r) = await EnvoyerEA(numero, siren, changements, ajouts, suppressions);
        var erreurs = r?.Erreurs.Select(e => $"{e.Id}|{e.Champ}|{e.Message}").ToArray() ?? [];
        var apres = await EtatEA();
        Exiger(code == HttpStatusCode.UnprocessableEntity && r is { Fait: false } && (motif is null || r.Message == motif)
               && erreurs.SequenceEqual(attendues) && apres == avant,
            $"editions en attente, refus {quoi} : 422 [{string.Join(" / ", attendues)}]{(motif is null ? "" : $" « {motif} »")}, RIEN d'ecrit "
            + $"(obtenu {(int)code} « {r?.Message} » [{string.Join(" / ", erreurs)}], base {(apres == avant ? "inchangee" : "CHANGEE")})");
    }
    static string LigneEA(EditionAttenteLue e)
        => $"{e.Destinataire.Designation} | {e.Document} | {e.Phase} | dem {e.NumeroDemande} | imp {(e.Impression.Coche ? 1 : 0)} x{e.Impression.Exemplaires} "
           + $"« {e.Impression.Imprimante} » | coffre {(e.CoffreFort.Coche ? 1 : 0)} « {e.CoffreFort.Cible} » | mel {(e.Courriel.Coche ? 1 : 0)} "
           + $"« {e.Courriel.Cible} » | td {(e.TribunalDigital.Coche ? 1 : 0)}";
    ChangementEditionAttente[] aucun = [];
    // Les identifiants des destinataires proposables (contrat, DestinataireProposable.Id ; le lecteur est interne au serveur).
    const string ProcureurEA = "DESTINATAIRE_INSTITUTIONNEL_EAINS1", EtudeEA = "DESTINATAIRE_INSTITUTIONNEL_EAINS4", InterneEA = "DOCUMENT_INTERNE";

    // RETIRER -- les refus de RIG v2 (lus par la lecture, au mot pres) et de la phase ; chacun a son jumeau accepte plus bas (4100414).
    await RefuseEA("suppression d'une edition deposee au coffre (regle 2)", N3, S3,
        ["4100403||Vous ne pouvez pas supprimer cette édition car elle a été déposée dans un coffre-fort."], aucun, suppressions: [4100403]);
    await RefuseEA("suppression d'une edition emise (E)", N3, S3,
        ["4100410||L'édition « Minute à deux, émise » n'est plus en attente (phase « 5 - Emise / Terminée ») : elle ne se retire plus."], aucun, suppressions: [4100410]);
    await RefuseEA("suppression d'une edition en cours (PT)", N3, S3,
        ["4100418||Vous ne pouvez pas supprimer cette édition : le service d'édition de RIG v2 la traite en ce moment (« 4 - Impression en cours... »)."],
        aucun, suppressions: [4100418]);
    await RefuseEA("suppression d'une edition d'une autre affaire", N1, S1,
        ["4100403||L'édition 4100403 n'est pas une édition de l'affaire 2001B88001 : rien n'y est modifié."], aucun, suppressions: [4100403]);
    await RefuseEA("suppression d'une edition au courriel prepare (DemandeEdition.Delete la garde)", N3, S3,
        ["4100413||RIG v2 ne retire pas l'édition « Recommandé non envoyé » : un courriel y est préparé, et il en garde la trace."], aucun, suppressions: [4100413]);
    await RefuseEA("suppression demandee deux fois", N3, S3, [], aucun, suppressions: [4100414, 4100414],
        motif: "L'édition 4100414 est retirée deux fois dans le même envoi : rien n'est enregistré.");
    await RefuseEA("edition changee et retiree", N3, S3, [], [new ChangementEditionAttente(4100414) { Exemplaires = 2 }], suppressions: [4100414],
        motif: "L'édition 4100414 est changée et retirée dans le même envoi : rien n'est enregistré.");

    // AJOUTER -- chaque refus et son jumeau accepte plus bas (EAINS1 et le document EA_DOC_SANS sur 4100101).
    await RefuseEA("ajout d'un destinataire non proposable (institutionnel inactif)", N1, S1,
        ["ajout:0||« DESTINATAIRE_INSTITUTIONNEL_EAINS2 » n'est pas un destinataire qu'on peut ajouter aux éditions de l'affaire 2001B88001 : rien n'est ajouté."],
        aucun, [new("DESTINATAIRE_INSTITUTIONNEL_EAINS2", 4100101)]);
    await RefuseEA("ajout sur une edition d'une autre affaire, puis sur une emise", N1, S1,
        ["ajout:0||L'édition 4100201 n'est pas une édition en attente de l'affaire 2001B88001 : aucun destinataire n'y est ajouté.",
         "ajout:1||L'édition 4100102 n'est pas une édition en attente de l'affaire 2001B88001 : aucun destinataire n'y est ajouté."],
        aucun, [new(ProcureurEA, 4100201), new(ProcureurEA, 4100102)]);
    await RefuseEA("ajout d'un document d'une autre source", N3, S3,
        ["ajout:0||Le document « EA_DOC_SANS » ne s'envoie pas depuis la source « DOSSIER_RCS » : rien n'est ajouté."],
        aucun, [new(InterneEA, 4100402, "EA_DOC_SANS")]);
    await RefuseEA("ajout sur un modele a imprimer sans imprimante ni file differee", N3, S3,
        ["ajout:0|Impression|Vous n'avez pas sélectionné de file différée ni d'imprimante."], aucun, [new(InterneEA, 4100402)]);
    await RefuseEA("ajout d'un destinataire qui a deja ce document", N1, S1, ["ajout:0||Cette édition existe déjà."],
        aucun, [new("DEMANDE_EDITION_4100101", 4100101)]);
    await RefuseEA("le meme ajout deux fois dans l'envoi", N1, S1, ["ajout:1||Cette édition existe déjà."], aucun, [new(EtudeEA, 4100101), new(EtudeEA, 4100101)]);

    // L'ENVOI MIXTE : un changement, un ajout et un retrait valides, et un retrait refuse -- le premier refus annule tout.
    await RefuseEA("envoi mixte (changement, ajout et retrait valides, un retrait d'une edition emise)", N1, S1,
        ["4100102||L'édition « Publicité Trésor » n'est plus en attente (phase « 5 - Emise / Terminée ») : elle ne se retire plus."],
        [new ChangementEditionAttente(4100101) { Exemplaires = 5 }], [new(ProcureurEA, 4100101)], [4100104, 4100102]);

    // AJOUTS ACCEPTES (2001B88001) : la copie de 4100101 pour le procureur institutionnel (son coffre, son courriel decoche), et le document
    // EA_DOC_SANS (de la source de 4100101, aucune) au document interne, sur la demande de 4100101 et avec ses reglages d'impression.
    var journalAjout = int.Parse(await Valeur("SELECT COUNT(*) FROM soc.Journal"));
    var editionsAvant = int.Parse(await Valeur("SELECT COUNT(*) FROM v2.DEMANDE_EDITION"));
    var modeleAvant = await Valeur("SELECT CONCAT(DMNED_DESIGNATION_DESTINATAIRE, DMNED_NOMBRE_EXEMPLAIRE, DMNED_EMAIL_TYPE, CONVERT(int, DMNED_ENVOI_PAR_MAIL)) FROM v2.DEMANDE_EDITION WHERE DMNED_ID_DMNED = 4100101");
    var (codeAjout, ajout) = await EnvoyerEA(N1, S1, aucun, [new(ProcureurEA, 4100101), new(InterneEA, 4100101, "EA_DOC_SANS")]);
    var creees = (ajout?.Ids ?? []).Select(int.Parse).ToArray();
    Exiger(codeAjout == HttpStatusCode.OK && ajout is { Fait: true, Message: "2 éditions ajoutées." } && creees.Length == 2 && creees.All(i => i > 0)
           && int.Parse(await Valeur("SELECT COUNT(*) FROM v2.DEMANDE_EDITION")) == editionsAvant + 2,
        $"editions en attente, ajout : 200, deux demandes d'edition creees ({(int)codeAjout} « {ajout?.Message} » [{string.Join(", ", creees)}])");
    var relu = await LuesEA(N1, S1);
    string[] ajoutees =
    [
        "PROCUREUR BANC EA | Publicité Procureur | C | dem 26004100011 | imp 1 x3 « IMP-GREFFE-02 » | coffre 1 « COFFRE-PARQUET » | mel 0 « parquet@banc.example » | td 0",
        "Document interne | Courrier banc sans source | C | dem 26004100011 | imp 1 x3 « IMP-GREFFE-02 » | coffre 0 «  » | mel 0 «  » | td 0",
    ];
    var relues = creees.Select(i => relu?.Lignes.FirstOrDefault(l => l.Id == i) is { } l ? LigneEA(l) : $"{i} absente").ToArray();
    Exiger(relues.SequenceEqual(ajoutees),
        "editions en attente, ajout : les deux editions relues par la route GET -- fiche du destinataire, document, demande et reglages du modele, phase C");
    if (!relues.SequenceEqual(ajoutees))
    {
        Console.WriteLine("      attendu :"); foreach (var a in ajoutees) Console.WriteLine("        " + a);
        Console.WriteLine("      obtenu  :"); foreach (var o in relues) Console.WriteLine("        " + o);
    }
    var base1 = creees.Length == 2 ? await Valeur($"""
        SELECT CONCAT(DMNED_ID_DMND, '|', DMNED_CODE_ENTITE_DESTINATAIRE, '|', DMNED_VALEUR_ID_DESTINATAIRE, '|', DMNED_EMAIL_TYPE, '|',
                      (SELECT COUNT(*) FROM v2.DEMANDE_EDITION_TRIBUNAL_DIGITAL WHERE DETD_ID_DMNED = {creees[0]}))
        FROM v2.DEMANDE_EDITION WHERE DMNED_ID_DMNED = {creees[0]}
        """) : "";
    Exiger(base1 == "4100011|INST_PROC|EAINS1||0"
           && relu?.Lignes.FirstOrDefault(l => creees.Length == 2 && l.Id == creees[1]) is { Supprimable: true }
           && await Valeur("SELECT CONCAT(DMNED_DESIGNATION_DESTINATAIRE, DMNED_NOMBRE_EXEMPLAIRE, DMNED_EMAIL_TYPE, CONVERT(int, DMNED_ENVOI_PAR_MAIL)) FROM v2.DEMANDE_EDITION WHERE DMNED_ID_DMNED = 4100101") == modeleAvant,
        $"editions en attente, ajout : l'institutionnel par son code d'entite et sa valeur, sans modele de courriel ni ligne Tribunal digital ; le document interne se retire ; le modele 4100101 intact ({base1})");
    var tracesAjout = await Valeur($"""
        SELECT STRING_AGG(CONCAT(Famille, ' ', Verbe, ' : ', Objet), ' / ') WITHIN GROUP (ORDER BY Id) FROM soc.Journal
        WHERE Verbe = 'a cree' AND IdObjet IN ('{string.Join("', '", creees)}')
        """);
    Exiger(int.Parse(await Valeur("SELECT COUNT(*) FROM soc.Journal")) == journalAjout + 2
           && tracesAjout == "demande a cree : l'édition « Publicité Procureur » pour PROCUREUR BANC EA / "
                           + "demande a cree : l'édition « Courrier banc sans source » pour Document interne",
        $"editions en attente, ajout : une trace « demande », « a cree » par edition ({tracesAjout})");
    // Le jumeau accepte du doublon : la meme edition, une fois creee, ne se recree pas.
    await RefuseEA("ajout du meme destinataire au meme document, une fois cree", N1, S1, ["ajout:0||Cette édition existe déjà."], aucun, [new(ProcureurEA, 4100101)]);

    // SUPPRESSION ACCEPTEE (2001B88003) : 4100414, supprimable en 7b -- absente de la relecture, sa copie dans les supprimees (etat « E »
    // faute d'etat d'emission), son historique et son evenement effaces (ceux de 4100413 restent), la reeditee 4100422 detachee.
    var journalRetrait = int.Parse(await Valeur("SELECT COUNT(*) FROM soc.Journal"));
    var (codeRetrait, retrait) = await EnvoyerEA(N3, S3, aucun, suppressions: [4100414]);
    Exiger(codeRetrait == HttpStatusCode.OK && retrait is { Fait: true, Message: "1 édition retirée." } && (retrait.Ids ?? []).SequenceEqual(["4100414"]),
        $"editions en attente, suppression : 200, 4100414 retiree ({(int)codeRetrait} « {retrait?.Message} »)");
    var apresRetrait = await LuesEA(N3, S3);
    Exiger(apresRetrait is { Total: 17 } && apresRetrait.Lignes.All(l => l.Id != 4100414) && apresRetrait.Lignes.Any(l => l.Id == 4100413),
        $"editions en attente, suppression : la relecture n'a plus 4100414, et garde 4100413 ({apresRetrait?.Total} lignes)");
    var effets = await Valeur("""
        SELECT CONCAT((SELECT COUNT(*) FROM v2.DEMANDE_EDITION WHERE DMNED_ID_DMNED = 4100414), ' | ',
                      (SELECT CONCAT(DMNES_ID_DMND, ' ', DMNES_PHASE_TRAITEMENT, ' ', DMNES_ETAT_EMISSION, ' ', DMNES_LIBELLE_DOCUMENT, ' ',
                                     CASE WHEN LEN(DMNES_AUTEUR_SUPPRESSION) > 0 AND DMNES_DATE_SUPPRESSION IS NOT NULL THEN 'auteur et date' ELSE 'SANS' END)
                       FROM v2.DEMANDE_EDITION_SUPPRIMEE WHERE DMNES_ID_DMNED = 4100414), ' | ',
                      (SELECT STRING_AGG(CONVERT(varchar(10), DMNEH_ID_DMNED), ',') FROM v2.DEMANDE_EDITION_HISTO), ' | ',
                      (SELECT STRING_AGG(JREVT_VALEUR_CLE, ',') FROM v2.JOURNAL_EVENEMENT), ' | ',
                      (SELECT CONCAT('reeditee ', ISNULL(CONVERT(varchar(10), DMNED_ID_DMNED_REEDITEE), 'detachee')) FROM v2.DEMANDE_EDITION WHERE DMNED_ID_DMNED = 4100422))
        """);
    Exiger(effets == "0 | 4100041 C E Recommandé sans retour auteur et date | 4100413 | 4100413 | reeditee detachee",
        $"editions en attente, suppression : l'edition effacee, sa copie dans v2.DEMANDE_EDITION_SUPPRIMEE, historique et evenement effaces, reeditee detachee ({effets})");
    var traceRetrait = await Valeur("SELECT CONCAT(Famille, ' ', Verbe, ' : ', Objet) FROM soc.Journal WHERE IdObjet = '4100414' AND Verbe = 'a supprime'");
    Exiger(int.Parse(await Valeur("SELECT COUNT(*) FROM soc.Journal")) == journalRetrait + 1
           && traceRetrait == "demande a supprime : l'édition « Recommandé sans retour » pour GREFFE BANC SUP",
        $"editions en attente, suppression : une trace « demande », « a supprime » ({traceRetrait})");

    // AJOUT ET RETRAIT DANS LE MEME ENVOI (2001B88001) : l'etude institutionnelle sur 4100101, et 4100104 (supprimable en 7b) retiree.
    var (codeMixte, mixte) = await EnvoyerEA(N1, S1, aucun, [new(EtudeEA, 4100101)], [4100104]);
    var apresMixte = await LuesEA(N1, S1);
    Exiger(codeMixte == HttpStatusCode.OK && mixte is { Fait: true, Message: "1 édition ajoutée, 1 édition retirée." }
           && apresMixte is not null && apresMixte.Lignes.All(l => l.Id != 4100104)
           && apresMixte.Lignes.Any(l => l.Destinataire.Designation == "ETUDE DEMARREE EA" && l.Document == "Publicité Procureur"),
        $"editions en attente, ajout et retrait en un envoi : ecrits ensemble ({(int)codeMixte} « {mixte?.Message} »)");
}

// ============================================================ 3h. LE LOT D'INSCRIPTIONS D'ENDETTEMENT (PROC_CINS, lot 28 du plan-0b5d53ce, 05/12/2026 ; repris au lot 52, 12/12/2026)
// Une saisie PAR LOT d'inscriptions (RIG v2 : PROC_CINSM, une demande MÈRE CINSM et UNE facture pour le lot, PROC_CINSM.cs:382-438) : la 1re ligne
// écrite crée la mère, chaque ligne est une demande CINS rattachée à elle (IdDemandeMere), ses frais sont TARIFÉS sur la mère, et la DERNIÈRE ligne
// du lot (GesteEcran.FinDuLot : rien ne reste à corriger) écrit la facture unique, ses articles REGROUPÉS comme RIG v2 (PROC_CINSM.cs:520-605 ;
// RIG_DEV 26-018510, mère D2607900743 : 26-PNIG3 x 3, 26-95C x 3). Trois envois du MÊME lot (même identifiant), par la route POST /lots :
//   1er envoi : L1 crée la mère ; L2 vise un autre client (refusée au champ) ; L3 ; L4 et L5 avec les frais d'envoi (un seul 801). L2 refusée : l'envoi ne
//               ferme pas le lot, AUCUNE facture.
//   2e envoi  : L2 CORRIGÉE (le client du lot) : écrite dans la même mère, elle ferme le lot -- la facture unique, ses 5 inscriptions en UN titre 24-PNLM
//               x 5 (« |N° <inscription> : <débiteur> » de chacune), sa composition 24-121-1 x 5 (TTC recalculé sur la quantité) et l'envoi 801 : 3 articles.
//   3e envoi  : L7 arrive après la facture (refusée, rien n'est écrit).
// fix-ok: correction (lot 52, 12/12/2026, refus du chef) -- cause mesurée : une ligne rouge corrigée puis revalidée partait dans une NOUVELLE mère
// (Pont/EcranGenere.cs:89, un identifiant par clic) ou était refusée « déjà facturé » (la case « Facturer le lot » facturait avant elle) ; et la facture
// portait une ligne d'article par inscription. Défaut réinjecté (FinDuLot sans la garde des lignes refusées, EcrivainEcran.JouerLotAsync) : rouge.
// Joué ici, et en mise au point avec RIGV3_BANC_SEUL=PROC_CINS (comme la chaîne maritime).
await JouerLotInscriptionsAsync();
async Task JouerLotInscriptionsAsync()
{
    var communesCins = new Dictionary<string, string>
    {
        ["Débiteur › Numéro de gestion"] = "2013B13301", ["Inscription › Type d'inscription"] = "L · Location",
        ["Inscription › Date d'inscription"] = "2025-06-12", ["Créancier › Nom du créancier"] = "PEAC (FRANCE)",
        ["Créancier › Adresse du créancier"] = "29 rue du Louvre", ["Créancier › Code postal"] = "75002", ["Créancier › Ville"] = "Paris",
        ["Créance › Montant total"] = "1000", ["Facturation › Client à facturer"] = "L3CPT",
    };
    const string Envoi = "Facturation › Facturer les frais postaux";
    var identifiantLot = "lot52-" + Guid.NewGuid().ToString("N");
    LigneLot Ligne(string cle, Dictionary<string, string>? valeurs = null) => new(cle, [], valeurs ?? new Dictionary<string, string>());
    static string ResumeCins(ResultatGeste r) => (r.Fait ? "fait" : "refusé") + $" « {r.Message} »"
        + (r.Erreurs.Length == 0 ? "" : $" [{string.Join(" / ", r.Erreurs.Select(e => $"{e.Champ} = {e.Message}"))}]");
    async Task<(bool Ok, ResultatLigneLot[]? Lignes, string Detail)> EnvoyerCins(params LigneLot[] lignes)
    {
        var reponse = await http.PostAsJsonAsync(RoutesEcransGeneres.LotsPour(Greffe, "PROC_CINS"),
            new LotGestes(TypeGeste.Creer, communesCins, lignes) { Identifiant = identifiantLot }, json);
        var rendu = reponse.IsSuccessStatusCode ? (await reponse.Content.ReadFromJsonAsync<ResultatLot>(json))?.Lignes : null;
        return (reponse.IsSuccessStatusCode, rendu, rendu is null ? $"illisible ({(int)reponse.StatusCode})" : string.Join(" | ", rendu.Select(l => $"{l.Cle} {ResumeCins(l.Resultat)}")));
    }
    var cinsAvant = await Valeur("SELECT COUNT(*) FROM rcs.DemandeLiee WHERE CodeFonction = 'CINS'");

    var envoi1 = await EnvoyerCins(Ligne("L1"), Ligne("L2", new() { ["Facturation › Client à facturer"] = "L11DEPOT" }), Ligne("L3"),
                                   Ligne("L4", new() { [Envoi] = "true" }), Ligne("L5", new() { [Envoi] = "true" }));
    var idMere = int.TryParse(await Valeur($"SELECT TOP (1) JSON_VALUE(Apres, '$.idDemandeLot') FROM soc.Journal WHERE JSON_VALUE(Apres, '$.identifiantLot') = '{identifiantLot}'"), out var lueMere) ? lueMere : 0;
    var numeroMere = await Valeur($"SELECT NumeroDemande FROM rcs.DemandeLiee WHERE Id = {idMere}");
    var facturesApres1 = await Valeur($"SELECT COUNT(*) FROM v2.FACTURE WHERE FACTU_NUM_DEMANDE = '{numeroMere}'");
    var envoi2 = await EnvoyerCins(Ligne("L2"));
    var envoi3 = await EnvoyerCins(Ligne("L7"));

    // Ce que le lot a écrit, relu en base : la mère (son identifiant de lot est au journal), son nom, ses filles, sa facture et ses articles regroupés.
    var nomMere = await Valeur($"SELECT Nom FROM rcs.DemandeLiee WHERE Id = {idMere}");
    var meres = await Valeur($"SELECT COUNT(*) FROM soc.Journal WHERE JSON_VALUE(Apres, '$.identifiantLot') = '{identifiantLot}'");
    var filles = await Valeur($"SELECT COUNT(*) FROM rcs.DemandeLiee WHERE IdDemandeMere = {idMere}");
    var numeros = (await Valeur($"SELECT STRING_AGG(NumeroIndicatif, ',') WITHIN GROUP (ORDER BY Id) FROM rcs.DemandeLiee WHERE IdDemandeMere = {idMere}")).Split(',');
    var factures = await Valeur($"SELECT COUNT(*) FROM v2.FACTURE WHERE FACTU_NUM_DEMANDE = '{numeroMere}'");
    var facture = await Valeur($"SELECT TOP (1) FACTU_NUMERO_FACTURE FROM v2.FACTURE WHERE FACTU_NUM_DEMANDE = '{numeroMere}'");
    var articles = await Valeur($"SELECT COUNT(*) FROM v2.ARTICLE_UTILISE WHERE ARTUT_NUM_DEMANDE = '{numeroMere}' AND ARTUT_NUMERO_FACTURE = '{facture}'");
    var nonFactures = await Valeur($"SELECT COUNT(*) FROM v2.ARTICLE_UTILISE WHERE ARTUT_NUM_DEMANDE = '{numeroMere}' AND NULLIF(ARTUT_NUMERO_FACTURE, '') IS NULL");
    var envois = await Valeur($"SELECT COUNT(*) FROM v2.ARTICLE_UTILISE WHERE ARTUT_NUM_DEMANDE = '{numeroMere}' AND ARTUT_CODE_ARTICLE IN ('801', '802')");
    // Le titre de la location (24-PNLM) une fois, sa quantité 5 et le n° de chaque inscription ; sa composition (24-121-1) une fois, liée à lui, quantité 5,
    // son TTC recalculé sur la quantité (pas la somme de cinq TTC arrondis).
    var titre = await Valeur($"SELECT CONCAT(COUNT(*), '|', MAX(ARTUT_QUANTITE), '|', MAX(ARTUT_ID_ARTUT)) FROM v2.ARTICLE_UTILISE WHERE ARTUT_NUM_DEMANDE = '{numeroMere}' AND ARTUT_CODE_ARTICLE = '24-PNLM'");
    var commentaireTitre = await Valeur($"SELECT MAX(ARTUT_COMMENTAIRE) FROM v2.ARTICLE_UTILISE WHERE ARTUT_NUM_DEMANDE = '{numeroMere}' AND ARTUT_CODE_ARTICLE = '24-PNLM'");
    var composition = await Valeur($"""
        SELECT CONCAT(COUNT(*), '|', MAX(c.ARTUT_QUANTITE), '|', SUM(CASE WHEN c.ARTUT_ID_TITRE_LIE = t.ARTUT_ID_ARTUT THEN 1 ELSE 0 END), '|',
                      SUM(CASE WHEN ABS(c.ARTUT_MONTANT_TTC - (ROUND(c.ARTUT_PRIX_UHT * c.ARTUT_QUANTITE * (1 + CAST(c.ARTUT_TAUX_TVA AS decimal(9, 4)) / 100), 2)
                          + ISNULL(c.ARTUT_MONTANT_BODACC, 0) + ISNULL(c.ARTUT_MONTANT_INPI, 0) + ISNULL(c.ARTUT_MONTANT_AUTRE, 0))) < 0.005 THEN 1 ELSE 0 END))
        FROM v2.ARTICLE_UTILISE AS c JOIN v2.ARTICLE_UTILISE AS t ON t.ARTUT_NUM_DEMANDE = c.ARTUT_NUM_DEMANDE AND t.ARTUT_CODE_ARTICLE = '24-PNLM'
        WHERE c.ARTUT_NUM_DEMANDE = '{numeroMere}' AND c.ARTUT_CODE_ARTICLE = '24-121-1'
        """);
    var facturesDesFilles = await Valeur($"SELECT COUNT(*) FROM v2.FACTURE AS f JOIN rcs.DemandeLiee AS d ON d.NumeroDemande = f.FACTU_NUM_DEMANDE WHERE d.IdDemandeMere = {idMere}");
    var cinsApres = await Valeur("SELECT COUNT(*) FROM rcs.DemandeLiee WHERE CodeFonction = 'CINS'");
    // Le commentaire de RIG v2 (PROC_CINSM.cs:537-546, « - » entre les inscriptions sans le réglage CINS_FACT_DEBITEURS) : « |N° <n> : <débiteur sur 20> ».
    var debiteur20 = commentaireTitre.Split(" - ")[0].Split(" : ", 2) is [_, var d] ? d : "?";
    var commentaireAttendu = string.Join(" - ", numeros.Select(n => $"|N° {n} : {debiteur20}"));
    var l1 = envoi1.Lignes;
    Exiger(envoi1.Ok && envoi2.Ok && envoi3.Ok && l1 is { Length: 5 } && idMere > 0 && meres == "1"
           && l1[0].Resultat.Fait && !l1[1].Resultat.Fait
           && l1[1].Resultat.Erreurs.Any(e => e.Message.Contains("Ce lot est facturé au client CABINET DU BANC LOT3 ; cette ligne vise FORMALITES DU BANC.", StringComparison.Ordinal))
           && l1[2].Resultat.Fait && l1[3].Resultat.Fait && l1[4].Resultat.Fait
           && l1[4].Resultat.Message.Contains("se fera à sa dernière ligne écrite", StringComparison.Ordinal) && facturesApres1 == "0"
           && envoi2.Lignes is [{ Resultat: { Fait: true } r2 }] && r2.Message.Contains("facture unique du lot", StringComparison.Ordinal) && r2.Message.Contains(" pour CABINET DU BANC LOT3, ses frais", StringComparison.Ordinal)
           // Contrôle final du plan-502d009e : ces messages nomment le client et ne citent aucun code, ni client ni article.
           && !l1.Select(x => x.Resultat.Message).Append(r2.Message).Any(m => m.Contains("L3CPT", StringComparison.Ordinal) || m.Contains("24-PNLM", StringComparison.Ordinal) || m.Contains("24-121-1", StringComparison.Ordinal))
           && r2.Message.Contains(", articles identiques regroupés", StringComparison.Ordinal)
           && envoi3.Lignes is [{ Resultat: { Fait: false } r3 }] && r3.Message.Contains("déjà facturé", StringComparison.Ordinal)
           && nomMere.StartsWith("Inscriptions en masse du ", StringComparison.Ordinal)
           && filles == "5" && numeros.Length == 5 && factures == "1" && facturesDesFilles == "0" && nonFactures == "0" && envois == "1" && articles == "3"
           && titre.StartsWith("1|5|", StringComparison.Ordinal) && composition == "1|5|1|1" && commentaireTitre == commentaireAttendu
           && int.Parse(cinsApres, System.Globalization.CultureInfo.InvariantCulture) == int.Parse(cinsAvant, System.Globalization.CultureInfo.InvariantCulture) + 5,
        $"PROC_CINS, un lot en 3 envois (même identifiant) : mère {idMere} (CINSM {numeroMere}, « {nomMere} », {meres} au journal), 5 filles ({filles} : {string.Join(",", numeros)}), " +
        $"factures après le 1er envoi {facturesApres1}, puis 1 facture n° {facture} ({factures}) avec {articles} articles (titre nb|qté|id {titre}, composition " +
        $"nb|qté|liée|TTC recalculé {composition}, envois {envois}, non facturés {nonFactures}), commentaire « {commentaireTitre} » (attendu « {commentaireAttendu} »), " +
        $"0 facture par fille ({facturesDesFilles}), CINS {cinsAvant} -> {cinsApres} -- 1er : {envoi1.Detail} -- 2e : {envoi2.Detail} -- 3e : {envoi3.Detail}");
}

// ============================================================ 3i. LE LOT D'IMMATRICULATIONS (PROC_IMMAT, lot 29 du plan-0b5d53ce, 07/12/2026)
// Une saisie PAR LOT (la route /lots joue l'ECRIVAIN de la saisie unitaire, ligne par ligne, chacune dans sa transaction) : trois demandes, trois
// refus, chacun rendu sur SA ligne avec son champ « N° de la demande » en rouge, et rien d'écrit. L1 : un commerçant (A1_C, refus nommé) ;
// L2 : une demande déjà validée (D2611001003, jeu PROC_IMMAT, bloc « déjà validée ») ; L3 : un numéro qui n'existe pas.
// fix-ok: extension, pas un correctif (lot 29, 07/12/2026) -- cause mesurée : aucun cas du banc ne joue un lot PROC_IMMAT (RoutesEcransGeneres.LotsPour
// ne vise que PROC_DCA et PROC_CINS) ; ce bloc prouve la route par lot de l'immatriculation et ses refus champ par champ.
{
    const string CleDemandeImmat = "Demande reçue › N° de la demande";
    LigneLot LigneImmat(string cle, string numero) => new(cle, [], new Dictionary<string, string> { [CleDemandeImmat] = numero });
    var lotImmat = new LotGestes(TypeGeste.Creer, new Dictionary<string, string>(),
        [LigneImmat("L1", "D2611001007"), LigneImmat("L2", "D2611001003"), LigneImmat("L3", "D2699999999")]);
    var demandesAvantImmat = await Valeur("SELECT COUNT(*) FROM rcs.DemandeLiee");
    var reponseImmat = await http.PostAsJsonAsync(RoutesEcransGeneres.LotsPour(Greffe, "PROC_IMMAT"), lotImmat, json);
    var lignesImmat = reponseImmat.IsSuccessStatusCode ? (await reponseImmat.Content.ReadFromJsonAsync<ResultatLot>(json))?.Lignes : null;
    var demandesApresImmat = await Valeur("SELECT COUNT(*) FROM rcs.DemandeLiee");
    static bool RefusSurChamp(ResultatGeste r, string message) =>
        r.Erreurs.Any(e => e.Champ == CleDemandeImmat && e.Message.Contains(message, StringComparison.Ordinal));
    var detailImmat = lignesImmat is null ? "illisible"
        : string.Join(" | ", lignesImmat.Select(l => $"{l.Cle} {(l.Resultat.Fait ? "fait" : "refusé")} « {l.Resultat.Message} » [{string.Join(" / ", l.Resultat.Erreurs.Select(e => $"{e.Champ} = {e.Message}"))}]"));
    Exiger(reponseImmat.IsSuccessStatusCode && lignesImmat is { Length: 3 }
           && !lignesImmat[0].Resultat.Fait && RefusSurChamp(lignesImmat[0].Resultat, "est l'immatriculation d'un commerçant (A1_C)")
           && !lignesImmat[1].Resultat.Fait && RefusSurChamp(lignesImmat[1].Resultat, "est déjà validée : son dossier est immatriculé.")
           && !lignesImmat[2].Resultat.Fait && RefusSurChamp(lignesImmat[2].Resultat, "Aucune demande ne porte le numéro « D2699999999 »")
           && demandesApresImmat == demandesAvantImmat,
        $"PROC_IMMAT, un lot de 3 lignes (A1_C, déjà validée, numéro inconnu) : chaque refus sur sa ligne, champ rouge, rien d'écrit " +
        $"(demandes {demandesAvantImmat} -> {demandesApresImmat}) -- {detailImmat}");
}

// ============================================================ 3j. LES DIRIGEANTS D'UN DEPOT PC, PAR LOT (PROC_DEP, lot 37 du plan-0b5d53ce, 09/12/2026)
// La saisie des dirigeants (ETP_DIRIGEANTS_PC, DepotsPcV2.DirigeantsAsync) par la route /lots : L1 ajoute un dirigeant a CHM DELTA (1990P14104,
// apres les blocs de Jeux/Apres/PROC_DEP.gestes : HOLDING DURAND seul, ordre 1) et s'ecrit, numerote 2 ; L2 saisit une fonction inconnue :
// refusee sur SA ligne, la cellule « Organes et dirigeants › Dirigeants » en rouge, rien d'ecrit pour elle. L3 (lot 4 du plan-ed72ac5b, 21/12/2026) :
// une civilite inconnue, refusee de meme -- la liste est lue dans ref.Civilite (ListeDeCodes) ; lue sous son ancien nom de colonne, le controle
// ne refusait plus rien. Jumeau accepte : L1 (MR).
// fix-ok: extension, pas un correctif (lot 37, 09/12/2026) -- cause mesuree : aucun cas du banc ne jouait un lot PROC_DEP ; ce bloc prouve la
// saisie des dirigeants par lot et son refus champ par champ.
{
    const string CleDirigeants = "Organes et dirigeants › Dirigeants";
    LigneLot LigneDepot(string cle, string date, string dirigeant) => new(cle, [], new Dictionary<string, string>
    {
        ["Procédure › Numéro de procédure"] = "1990P14104", ["Événement survenu › Code de l'événement"] = "D15BAL",
        ["Événement survenu › Date"] = date, [CleDirigeants] = dirigeant,
    });
    var lotDep = new LotGestes(TypeGeste.Creer, new Dictionary<string, string>(),
        [LigneDepot("L1", "2026-11-28", "GER18 ; MR ; MARTIN ; Paul ; naissance=02/02/1980 ; lieu=GRENOBLE"), LigneDepot("L2", "2026-11-29", "ZZZ ; MR ; BLANC ; Luc"),
         LigneDepot("L3", "2026-11-30", "GER18 ; ZZ ; NOIR ; Max")]);
    const string EvenementsL3 = "SELECT COUNT(*) FROM jeu.EvenementV2 WHERE EVNPR_ID_PRCLL = 1400104 AND CONVERT(date, EVNPR_DATE) = '20261130'";
    var evenementL3Avant = await Valeur(EvenementsL3);
    var dirigeantsAvant = await Valeur("SELECT COUNT(*) FROM jeu.DirigeantProcedureV2 WHERE DRGPC_ID_PRCLL = 1400104");
    var reponseDep = await http.PostAsJsonAsync(RoutesEcransGeneres.LotsPour(Greffe, "PROC_DEP"), lotDep, json);
    var lignesDep = reponseDep.IsSuccessStatusCode ? (await reponseDep.Content.ReadFromJsonAsync<ResultatLot>(json))?.Lignes : null;
    var dirigeantsApres = await Valeur("""
        SELECT STRING_AGG(CONCAT(DRGPC_NUM_ORDRE, ':', ISNULL(DRGPC_PATRONYME, DRGPC_DENOMINATION), ':', DRGPC_DEPARTEMENT_NAISS), ',') WITHIN GROUP (ORDER BY DRGPC_NUM_ORDRE)
        FROM jeu.DirigeantProcedureV2 WHERE DRGPC_ID_PRCLL = 1400104
        """);
    var evenementL2 = await Valeur("SELECT COUNT(*) FROM jeu.EvenementV2 WHERE EVNPR_ID_PRCLL = 1400104 AND CONVERT(date, EVNPR_DATE) = '20261129'");
    var evenementL3 = await Valeur(EvenementsL3);
    var detailDep = lignesDep is null ? "illisible"
        : string.Join(" | ", lignesDep.Select(l => $"{l.Cle} {(l.Resultat.Fait ? "fait" : "refusé")} « {l.Resultat.Message} » [{string.Join(" / ", l.Resultat.Erreurs.Select(e => $"{e.Champ} = {e.Message}"))}]"));
    Exiger(reponseDep.IsSuccessStatusCode && lignesDep is { Length: 3 }
           && lignesDep[0].Resultat.Fait && lignesDep[0].Resultat.Message.Contains("dirigeant ajouté : GER18 MARTIN Paul", StringComparison.Ordinal)
           && !lignesDep[1].Resultat.Fait
           && lignesDep[1].Resultat.Erreurs.Any(e => e.Champ == CleDirigeants && e.Message.Contains("« ZZZ » n'est pas une fonction de dirigeant", StringComparison.Ordinal))
           && !lignesDep[2].Resultat.Fait
           && lignesDep[2].Resultat.Erreurs.Any(e => e.Champ == CleDirigeants && e.Message.Contains("« ZZ » n'est pas une civilité", StringComparison.Ordinal))
           && dirigeantsAvant == "1" && dirigeantsApres == "1:HOLDING DURAND:,2:MARTIN:38" && evenementL2 == "0" && evenementL3 == evenementL3Avant,
        $"PROC_DEP, un lot de 3 lignes (un dirigeant ajouté, une fonction inconnue, une civilité inconnue) : L1 écrite (dirigeants {dirigeantsAvant} -> " +
        $"{dirigeantsApres}), L2 et L3 refusées sur leur cellule, leurs dépôts non écrits ({evenementL2} ; {evenementL3Avant} -> {evenementL3}) -- {detailDep}");
}

// ============================================================ 3k. LES BALISES DE LA PC, TOUTES REMPLIES (PROC_DEP, lot 37 du plan-0b5d53ce, 09/12/2026)
// GetValeurTagMOF (Outils\DLL\RigMetier\JUDICIAIRE\EvenementProcedure.cs:4162-4366, :4597-4636) : aucun code avec depot PC de RIG_DEV ne porte
// ces balises (lu le 09/12/2026 sur la copie de dev : seuls 6CONFU, 6EXTEN et 6EXTENLJ en ont, sans categorie de depot). Joue en DERNIER : CHM
// DELTA (1400104) recoit ici regime, PC jointe (CHM BETA) et lien, inscription au RM, categorie juridique, adresse, etablissement, deux debiteurs
// etendus et un non-inscrit personne physique a patrimoine EI ; les blocs d'avant l'ont lue sans eux (D15BAL : leurs balises vides). D15TOUT
// porte les quatorze balises qu'un depot peut remplir (<NOMDEBETENDUAVECTYPEJONC> ne lit que les debiteurs que l'evenement ajoute : D15BALJ).
// fix-ok: extension, pas un correctif (lot 37, 09/12/2026) -- cause mesuree : le banc ne prouvait la valeur que de <DIRIGEANTPC>, <RCS>,
// <NOMGREFFE> et <ACTIVITEPC> ; les autres n'y passaient que vides.
{
    await Sql("""
        INSERT INTO jeu.RegimeProcedureV2 (R_REGIMEPC_VALEUR, R_REGIMEPC_DEVELOPPE_EDIT) VALUES ('Z', 'régime général du banc');
        INSERT INTO jeu.LienProcedureV2 (R_LIENPRINCI_VALEUR, R_LIENPRINCI_LIBELLE_ECRAN, R_LIENPRINCI_DEVELOPPE_EDIT) VALUES ('L15', 'Filiale du banc', 'filiale du banc');
        INSERT INTO ref.CategorieJuridique (Code, LibelleDeveloppe) VALUES ('C15TT', 'entrepreneur individuel du banc');
        INSERT INTO rcs.TypePatrimoine (Code, TexteDeLoi) VALUES ('P15', 'patrimoine professionnel du banc (article L. 526-22)');
        INSERT INTO jeu.NonInscrit (Id, EstMorale, Siren) VALUES (1515370, 0, '515370123');
        INSERT INTO rcs.Adresse (NumeroVoie, NomVoie, CodePostal, Localite, Pays) VALUES ('12', 'RUE DE LA PAIX', '38000', 'GRENOBLE', 'FRA');
        UPDATE jeu.ProcedureCollectiveV2 SET PRCLL_REGIME_PC = 'Z', PRCLL_ID_PRCLL_PC_JOINTE = 1400102, PRCLL_LIEN_PRINCIPALE = 'L15',
            PRCLL_INSCRIT_REGISTRE_METIER = 1, PRCLL_NUM_RM = NULL, PRCLL_CATEGORIE_JURIDIQUE = 'C15TT', PRCLL_ID_ADRBS = SCOPE_IDENTITY(),
            PRCLL_TYPE_PATRIMOINE_EI = 'P15', PRCLL_ID_NINSC = 1515370
        WHERE PRCLL_ID_PRCLL = 1400104;
        INSERT INTO jeu.EtablissementProcedureV2 (ETBPC_ID_ETBPC, ETBPC_ID_PRCLL, ETBPC_NUM_ORDRE, ETBPC_TYPE_ADRESSE, ETBPC_ACTIVITE) VALUES
            (1515371, 1400104, 1, 'SIE', 'Vente de matériel du banc');
        INSERT INTO jeu.DebiteurEtenduV2 (DBTAT_ID_DBTAT, DBTAT_ID_PRCLL, DBTAT_ID_RPRTR, DBTAT_NUM_ORDRE, DBTAT_NOM_DEBITEUR, DBTAT_ID_ADRBS,
            DBTAT_DATE_EXTENSION, DBTAT_LIEN_PRINCIPALE, DBTAT_INSCRIT_REGISTRE_METIER) VALUES
            (1515372, 1400104, 1, 1, 'DEBITEUR UN', 1, '20261101', 'L15', 0), (1515373, 1400104, 1, 2, 'DEBITEUR DEUX', 1, '20261101', 'L15', 0);
        INSERT INTO jeu.TypeEvenementV2 (R_CODEEVEPRO_VALEUR, R_CODEEVEPRO_LIBELLE_ECRAN, R_CODEEVEPRO_TYPE_EVE_PRO, R_CODEEVEPRO_CATEGORIE_DEPOT,
            R_CODEEVEPRO_AVEC_DEPOT_PC, R_CODEEVEPRO_AVEC_PIECE_NUMERISE_PCPRV, R_CODEEVEPRO_DEVELOPPE_EDIT, R_CODEEVEPRO_TYPE_MENTION, R_CODEEVEPRO_CODE_JGT_BDF,
            R_CODEEVEPRO_MASQUE_NARRATIF) VALUES
            ('D15TOUT', 'Dépôt du banc, toutes les balises', '1', 'S5N', 1, 0, 'dépôt du banc', NULL, NULL,
             'R=<REGIMEPC> | J=<NOMPCJOINTE> | L=<LIENPCJOINTE> | RM=<RM> | RCS=<RCS> | CJ=<DEVCATJUR> | D=<DIRIGEANTPC> | ACT=<ACTIVITEPC> | G=<NOMGREFFE> | DE=<NOMDEBETENDU> | EI=<PATRIMOINEEI> | EI2=<,PATRIMOINEEI,> | AL=<ADRESSELIGNEPC> | AM=<ADRESSEPC>');
        """);
    var lotTout = new LotGestes(TypeGeste.Creer, new Dictionary<string, string>(),
        [new LigneLot("L1", [], new Dictionary<string, string>
        {
            ["Procédure › Numéro de procédure"] = "1990P14104", ["Événement survenu › Code de l'événement"] = "D15TOUT", ["Événement survenu › Date"] = "2026-11-30",
        })]);
    var reponseTout = await http.PostAsJsonAsync(RoutesEcransGeneres.LotsPour(Greffe, "PROC_DEP"), lotTout, json);
    var ligneTout = reponseTout.IsSuccessStatusCode ? (await reponseTout.Content.ReadFromJsonAsync<ResultatLot>(json))?.Lignes.FirstOrDefault() : null;
    var texteTout = await Valeur("SELECT EVNPR_TEXTE_NARRATIF FROM jeu.EvenementV2 WHERE EVNPR_ID_PRCLL = 1400104 AND EVNPR_CODE_EVE_PRO = 'D15TOUT'");
    const string Attendu = "R=régime général du banc | J=CHM BETA | L=filiale du banc | RM=515 370 123 RM BANC | RCS=non inscrit au RCS BANC | " +
                           "CJ=entrepreneur individuel du banc | D=HOLDING DURAND | ACT=Vente de matériel du banc | G=Greffe du Tribunal de Commerce du Banc | " +
                           "DE=DEBITEUR UN et DEBITEUR DEUX | EI= patrimoine professionnel du banc (article L. 526-22) | " +
                           "EI2=, patrimoine professionnel du banc (article L. 526-22), | AL=12 RUE DE LA PAIX 38000 GRENOBLE | AM=12 RUE DE LA PAIX\r\n38000 GRENOBLE";
    Exiger(ligneTout is { Resultat.Fait: true } && texteTout == Attendu,
        $"PROC_DEP, les balises de la PC toutes remplies (D15TOUT sur CHM DELTA) : {(ligneTout is null ? "illisible" : $"{(ligneTout.Resultat.Fait ? "fait" : "refusé")} « {ligneTout.Resultat.Message} »")} ; " +
        $"texte « {texteTout.Replace("\r\n", "\\r\\n", StringComparison.Ordinal)} »");
}

// ============================================================ 10. LES MAINS DE JARVITEL SUR LES ECRANS GENERES (Jarvitel.cs, lot 5 du plan-a1f4ec4b)
// Apres tous les jeux et la section 3d : son mode de paiement L5JV et son lot de comptes annuels au 31/12/2022 ne croisent aucun autre bloc.
// Le client « sans ecrivain » : le meme serveur, au nom du meme agent, dont les gestes partent a la route de PROC_SANS_ECRIVAIN.
Environment.SetEnvironmentVariable(ClientServeur.VariableCompte, Agent);
ClientServeur clientSansEcrivain;
try { clientSansEcrivain = new ClientServeur(new Uri("http://localhost/"), new GestesSansEcrivain(app.GetTestServer().CreateHandler())); }
finally { Environment.SetEnvironmentVariable(ClientServeur.VariableCompte, null); }
await new BancJarvitelEcrans(Exiger, greffe.Connexion, client, Greffe, Agent, racine,
                             lecteurs.ParProcedure.ContainsKey,
                             (code, type) => ecrivains.ParProcedure.TryGetValue(code, out var e) && e.Gestes.Contains(Enum.Parse<TypeGeste>(type)),
                             clientSansEcrivain).JouerAsync();

await JouerChaineMaritimeAsync();
await app.StopAsync();
Console.WriteLine();
Console.WriteLine(echecs.Count == 0 ? "EcransGeneresBaseCheck : VERT" : $"EcransGeneresBaseCheck : ROUGE ({echecs.Count} echec(s))");
return echecs.Count == 0 ? 0 : 1;

/// <summary>Un serveur factice : la procedure <c>vide</c> est branchee et sans ligne, toute autre n'a pas de lecteur.</summary>
/// <summary>Un serveur factice qui rend UNE ligne sur 1194 (liste coupee au plafond) pour toute procedure ; avec
/// <paramref name="parGroupe"/>, une ligne au repertoire general et une aux IP, et le total de chaque groupe.</summary>
sealed class RepondeurPlafond(Dictionary<string, int>? parGroupe = null) : HttpMessageHandler
{
    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage requete, CancellationToken jeton)
    {
        var code = requete.RequestUri!.AbsolutePath.Split('/')[^2];
        var corps = parGroupe is null
            ? new LignesEcran(code, true, [new LigneLue("2026J00001", "", "Registre Général", "Validee", []) { Id = "G-1" }], 1194, 1)
            : new LignesEcran(code, true, [new LigneLue("2026J00001", "", "Instance", "Validee", []) { Id = "G-1" },
                                           new LigneLue("2026P00007", "", "Procédure collective", "Validee", []) { Id = "I-7" }],
                              parGroupe.Values.Sum(), 1) { TotalParGroupe = parGroupe };
        return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = JsonContent.Create(corps, options: new JsonSerializerOptions(JsonSerializerDefaults.Web)) });
    }
}

sealed class RepondeurVide(string vide) : HttpMessageHandler
{
    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage requete, CancellationToken jeton)
    {
        var code = requete.RequestUri!.AbsolutePath.Split('/')[^2];
        var corps = new LignesEcran(code, code == vide, [], 0, 200);
        return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = JsonContent.Create(corps, options: new JsonSerializerOptions(JsonSerializerDefaults.Web)) });
    }
}

/// <summary>Un ecrivain du banc pour le mode par lot (section 3d, e) : une ligne « casse » ECRIT puis leve (sa transaction doit etre annulee) ;
/// toute autre ecrit et rend une trace au journal des gestes.</summary>
sealed class EcrivainQuiCasse : IEcrivainEcran
{
    /// <summary>L'exercice d'ALPHA du jeu PROC_DCA (etat info « 1 ») que la ligne qui casse modifie avant de lever.</summary>
    public const int Exercice = 2601102;
    public string Procedure => "BANC_LOT";
    public string Ecran => "Banc du lot";
    public IReadOnlyCollection<TypeGeste> Gestes { get; } = [TypeGeste.Creer];

    public async Task<IssueGeste> JouerAsync(GesteEnCours geste, CancellationToken ct)
    {
        if (geste.Demande.Valeurs.ContainsKey("casse"))
        {
            await geste.EcrireAsync($"UPDATE rcs.Exercice SET EtatDca = '66' WHERE Id = {Exercice}", ct);
            throw new InvalidOperationException("panne du banc");
        }
        await geste.EcrireAsync($"UPDATE rcs.Exercice SET EtatDca = EtatDca WHERE Id = {Exercice}", ct);
        return IssueGeste.Ecrit("Ecrit par le banc.", [], new TraceGeste("dossier", "le banc du lot", null, "a modifie", null, null));
    }
}
