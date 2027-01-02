using System.Reflection;
using System.Text.RegularExpressions;
using Microsoft.Data.SqlClient;
using RigV3.Contrats.EcransGeneres;
using RigV3.Contrats.Numerotation;
using RigV3.Serveur.Numerotation.Compteur;
using RigV3.Serveur.Socle.Comptes;
using RigV3.Serveur.Socle.Greffes;
using RigV3.Serveur.Socle.Preferences;

namespace RigV3.Serveur.Socle.EcransGeneres;

// ============================================================
// LES GESTES DES ECRANS GENERES, ECRITS DANS LA BASE DU GREFFE (plan « RIG v3 100 % fonctionnel », lot 2, 26/11/2026).
//
// Un ecran genere (Pont/EcransGeneres/) a une FORME (Fiche, Saisie, Referentiel, File, Operation, Audience...) ; ses
// gestes partent de l'ecran (web/src/ecrans/formes/), passent par le pont (Pont/EcranGenere.cs, EcranGenere.Geste) et la
// route POST RoutesEcransGeneres.Gestes (ModuleEcransGeneres), et arrivent ICI, a l'ecrivain de la procedure. Sans
// ecrivain, rien n'est ecrit et l'ecran le dit : « Demonstration : rien n'est enregistre ».
//
// MODE D'EMPLOI -- BRANCHER LES GESTES D'UN ECRAN = AJOUTER UN FICHIER, ICI, ET RIEN D'AUTRE :
//   1. creer Serveur/Socle/EcransGeneres/Ecrivain<Sujet>.cs, une classe (internal sealed suffit) qui implemente
//      IEcrivainEcran, avec un constructeur sans parametre. ModuleEcransGeneres la trouve par reflexion au demarrage
//      (EcrivainsEcrans.Decouvrir) : aucune liste a completer, ni ici, ni dans le pont, ni dans l'ecran. Deux ecrivains
//      pour la meme procedure arretent le demarrage en se nommant ;
//   2. Procedure = le code du descripteur (« PROC_MJUD ») ; Ecran = le nom que le journal des gestes porte
//      (« Instance judiciaire ») ; Gestes = les types de geste qu'il sait ecrire (TypeGeste : Enregistrer pour une Fiche,
//      Creer pour une Saisie, Ajouter/Modifier/Supprimer pour un Referentiel, Agir pour une File, Confirmer pour une
//      Operation, Decider pour une Audience). Un type absent = « Demonstration » a l'ecran, rien d'ecrit ;
//   3. JouerAsync recoit le geste en cours (GesteEnCours) : la base V3 du greffe DEJA ouverte, et UNE transaction
//      ouverte par le socle. L'ecrivain lit par geste.LireAsync / ValeurAsync et ecrit par geste.EcrireAsync, qui
//      REFUSE toute ecriture hors des tables de l'ancien RIG recopiees (v2.*), des fiches reprises (rec.*) et des tables
//      des bases communes V2 reprises dans la base du greffe (commun.*, Base\migrations\REC-001_base-commune.sql : la file
//      PaperCut, les travaux d'impression... que leurs ecrans RIG v2 ecrivent) et des tables des domaines passes au modele neuf (ref.*,
//      les referentiels ; rcs.*, lot 5 : les diligences et relances ; pcol.*, lot 6 :
//      les audiences et leurs roles ; chaque
//      domaine migre ajoute son schema a SchemasEcrits) : jamais soc.*, jamais une autre base. Un UPDATE nomme sa table (« UPDATE pcol.Instance SET ... »), sans alias.
//      Une ligne NEUVE passe par geste.InsererAsync (une table de ces schemas, rend son identifiant : l'IDENTITY de la base ; MAX + 1 sous
//      verrou dans une ancienne table qui n'en a pas, jamais dans une table du modele neuf). Un NUMERO (role, depot, PC, demande...) passe par
//      geste.AttribuerNumeroAsync, et un numero rendu par geste.RestituerNumeroAsync : les programmes num.Attribuer et
//      num.Restituer de la base V3 (Base\migrations\NUM-001_compteurs.sql), les SEULS appels de programme permis, dans la
//      transaction du geste (Serveur/Numerotation/Compteur/DistributeurNumeros.cs) -- un geste annule ne consomme aucun
//      numero (plan « RIG v3 100 % fonctionnel », lot 5, 26/11/2026). Aucun EXEC libre. Un ecran RIG v2 qui ecrit SON reglage
//      (PARAMETRAGE, repris dans soc.Reglage) passe par geste.ModifierReglageAsync : la valeur d'un reglage existant, par l'ecriture
//      de la route des reglages (Serveur/Socle/Greffes/EcritureReglage.cs : reglage existant, 1 000 caracteres au plus), au nom de
//      l'agent admis, sans le droit de modifier le greffe que seule la route exige (lot 14, 27/11/2026, refus du chef) ;
//   4. les CONTROLES de RIG v2 passent AVANT toute ecriture, chacun cite (fichier:ligne du code V2 ou fiche
//      proc_<code>.md), son message AU MOT PRES de la V2. Un controle qui refuse rend IssueGeste.Refuser(message) : le
//      socle annule la transaction, RIEN n'est ecrit, l'ecran affiche le message. L'objet verrouille par RIG v2
//      (VerrouDemandeV2.MotifAsync, relu DANS la transaction) est un refus comme un autre.
//      CHAMPS EN ROUGE (lot 1 du plan-0b5d53ce, 03/12/2026) : ce que l'agent doit corriger se rend CHAMP PAR CHAMP --
//      IssueGeste.Refuser(IssueGeste.Champ(section, libelle, message), ...) pour un champ saisi, IssueGeste.Ligne(id, message)
//      pour une ligne cochee (File). Joue TOUS les controles de champ avant de refuser : l'ecran met chaque champ en rouge avec
//      son message (ResultatGeste.Erreurs). « Vérifier » (GesteEcran.Verifier) joue ces memes controles sans rien ecrire : le
//      socle arrete l'ecrivain a sa PREMIERE ecriture (EcrireAsync, InsererAsync, AttribuerNumeroAsync, RestituerNumeroAsync,
//      ModifierReglageAsync) -- d'ou la regle : aucun controle apres une ecriture ;
//   5. un geste reussi rend IssueGeste.Ecrit(message, traces) : au moins UNE trace (TraceGeste : famille de
//      soc.FamilleJournal, l'objet en mots, son id, le verbe du journal, avant, apres). Le socle l'ecrit au journal des
//      gestes (Serveur/Socle/Comptes/JournalGestes.cs) au nom de l'agent, DANS la meme transaction, puis valide : un
//      geste ecrit est trace, un geste annule ne l'est pas. Sans trace, le socle annule et leve (faute du lot) ;
//   6. ce que RIG v2 ecrit en plus de la valeur (date de mise a jour, etat de transmission...) s'ecrit aussi, cite ; ce
//      que la V3 ne reprend pas (une demande V2, une edition, un service externe) se NOMME dans le commentaire en tete
//      de l'ecrivain, jamais en silence ;
//   7. le banc tests/EcransGeneresBaseCheck trouve tout ecrivain et le joue par ses jeux : <PROCEDURE>.gestes dans
//      tests/EcransGeneresBaseCheck/Jeux/ (format en tete du Program.cs du banc) -- un geste, puis les lignes relues,
//      ou le refus attendu et les lignes inchangees. Un ecrivain sans jeu .gestes rend le banc rouge.
//   8. PAR LOT (lot 2 du plan-0b5d53ce, 03/12/2026) : RIEN a ajouter. La route POST RoutesEcransGeneres.Lots joue le MEME ecrivain
//      ligne par ligne (EcrivainsEcrans.JouerLotAsync), chaque ligne dans sa transaction, avec les valeurs communes du lot et les
//      siennes : un controle ecrit pour le geste unitaire vaut pour chaque ligne du lot, ses champs en rouge sur la ligne. D'ou la
//      regle : un ecrivain ne lit que SON geste (GesteEnCours), jamais un etat garde d'une ligne a l'autre.
//   9. LE DROIT DE L'ECRAN (lot 20 du plan-78e3a1ea, 20/12/2026) : donner a la procedure sa fonction RIG v2 dans DroitsDesGestes.cs,
//      citee (chemin:ligne de la V2, ou « menu »), ou la ranger dans DroitsDesGestes.SansFonctionV2 avec la raison. Sinon la route refuse
//      tous ses gestes (403) et le banc tests/SocleDroitsGestesCheck la nomme.
//
// Le droit : la route exige un agent admis dans le greffe (PolitiquesSocle.AgentAdmis), comme la lecture, l'identifie dans la base du
// greffe (ServiceDroits.AppelantAsync) pour le journal, puis exige la fonction RIG v2 de l'ecran (DroitsDesGestes.cs, ServiceDroits.VerifierAsync) :
// sans elle, 403 et le motif de la V2, l'ecrivain n'est pas joue -- rien d'ecrit, rien au journal, pas meme « Vérifier ». La lecture
// des lignes et des fiches n'exige encore que l'agent admis (reserve de LecteurEcran.cs).
// ============================================================

/// <summary>L'ecrivain des gestes d'UNE procedure (un fichier par procedure, trouve par reflexion).</summary>
public interface IEcrivainEcran
{
    /// <summary>Le code de la procedure du menu, celui de son descripteur (« PROC_MJUD »).</summary>
    string Procedure { get; }

    /// <summary>Le nom de l'ecran au journal des gestes (« Instance judiciaire »).</summary>
    string Ecran { get; }

    /// <summary>Les types de geste que cet ecrivain ecrit ; tout autre est une demonstration.</summary>
    IReadOnlyCollection<TypeGeste> Gestes { get; }

    /// <summary>Joue <paramref name="geste"/> : controles de RIG v2, puis ecriture dans la transaction du geste.</summary>
    Task<IssueGeste> JouerAsync(GesteEnCours geste, CancellationToken ct);
}

/// <summary>Une ligne du journal des gestes (soc.Journal) : ce que le geste a fait, en mots, avec avant et apres.</summary>
/// <param name="Famille">Une famille de soc.FamilleJournal (« affaire », « dossier », « reglage »...).</param>
/// <param name="Objet">L'objet, en mots (« l'instance 2026J00201 »).</param>
/// <param name="IdObjet">Son identifiant dans la base (l'id V2).</param>
/// <param name="Verbe">Un verbe du journal (JournalGestes.Verbes : « a modifie », « a cree »...).</param>
/// <param name="Avant">Les valeurs avant le geste (null pour une creation).</param>
/// <param name="Apres">Les valeurs apres le geste (null pour une suppression).</param>
public sealed record TraceGeste(string Famille, string Objet, string? IdObjet, string Verbe, object? Avant, object? Apres);

/// <summary>Ce qu'un ecrivain rend : ecrit (avec ses traces), ou refuse (rien d'ecrit).</summary>
public abstract record IssueGeste
{
    private IssueGeste() { }

    /// <summary>Ecrit : le message de l'ecran et les lignes du journal (au moins une) ; <see cref="Fichier"/> : le fichier que RIG v2
    /// ecrit sur le poste pour ce geste (un export), rendu a l'ecran (ResultatGeste.Fichier).</summary>
    public sealed record Fait(string Message, TraceGeste[] Traces, string[] Ids) : IssueGeste
    {
        public FichierGeste? Fichier { get; init; }

        /// <summary>Vrai : ecrit, mais une suite n'a pas abouti -- l'ecran le dit en avertissement (ResultatGeste.Avertissement).</summary>
        public bool Avertissement { get; init; }

        /// <summary>Les editions mises dans la file par le geste (ResultatGeste.Editions ; EditionsV2.DuGesteAsync les lit).</summary>
        public EditionGeste[] Editions { get; init; } = [];

        /// <summary>L'ecran que l'ecran ouvre apres le geste, comme RIG v2 ouvre un autre processus depuis une ligne (ResultatGeste.Ouvrir ;
        /// <see cref="OuvrirEcran"/>). Lot 19 du plan-0b5d53ce.</summary>
        public OuvertureEcran? Ouvrir { get; init; }

        /// <summary>La saisie que l'ecran enchaine (ResultatGeste.Suivante).</summary>
        public SaisieSuivante? Suivante { get; init; }

        /// <summary>Les lignes cochees que le geste N'A PAS ecrites, chacune en rouge avec son message (ResultatGeste.Erreurs, par Id), alors
        /// que les autres sont ecrites dans la meme transaction : une ligne refusee n'empeche plus les autres (File « Agir », lot 18 du
        /// plan-0b5d53ce, comme la route /lots). Vide : toutes les lignes sont ecrites, ou le geste n'a pas de ligne refusee.</summary>
        public ChampEnErreur[] Erreurs { get; init; } = [];
    }

    /// <summary>Refuse par un controle de RIG v2 : son message ; le socle annule la transaction. <see cref="Erreurs"/> : ce que l'agent doit
    /// corriger, champ par champ ou ligne par ligne (ResultatGeste.Erreurs) ; vide pour un refus sans champ.</summary>
    public sealed record Refus(string Motif) : IssueGeste
    {
        public ChampEnErreur[] Erreurs { get; init; } = [];

        /// <summary>Ce que RIG v2 pre-remplit pour les champs restes vides (ResultatGeste.Propositions).</summary>
        public IReadOnlyDictionary<string, string> Propositions { get; init; } = new Dictionary<string, string>();

        /// <summary>Ce que le refus REMPLACE dans les champs saisis (ResultatGeste.Remplacements, « Compléter » : le numéro proposé).</summary>
        public IReadOnlyDictionary<string, string> Remplacements { get; init; } = new Dictionary<string, string>();
    }

    /// <summary>Un controle de RIG v2 refuse : <paramref name="motif"/>, au mot pres de la V2.</summary>
    public static IssueGeste Refuser(string motif) => new Refus(motif);

    /// <summary>Des controles de RIG v2 refusent des champs ou des lignes : chacun en rouge a l'ecran avec son message ; le motif les
    /// resume (le message seul s'il n'y en a qu'un).</summary>
    public static IssueGeste Refuser(params ChampEnErreur[] erreurs)
        => erreurs.Length == 0
            ? throw new ArgumentException("Un refus champ par champ nomme au moins un champ.", nameof(erreurs))
            : new Refus(erreurs.Length == 1 ? erreurs[0].Message : string.Join(" ; ", erreurs.Select(e => e.Message.TrimEnd('.'))) + ".") { Erreurs = erreurs };

    /// <summary>Le meme refus, avec le motif <paramref name="motif"/> ecrit par l'ecrivain.</summary>
    public static IssueGeste Refuser(string motif, IReadOnlyCollection<ChampEnErreur> erreurs) => new Refus(motif) { Erreurs = [.. erreurs] };

    /// <summary>Le champ <paramref name="libelle"/> de la section <paramref name="section"/> est a corriger : <paramref name="message"/>.</summary>
    public static ChampEnErreur Champ(string section, string libelle, string message) => new(GesteEcran.Cle(section, libelle), message);

    /// <summary>La ligne cochee <paramref name="id"/> (LigneLue.Id) est a corriger : <paramref name="message"/>.</summary>
    public static ChampEnErreur Ligne(string id, string message) => new("", message) { Id = id };

    /// <summary>Le geste est ecrit sur <paramref name="ids"/> ; <paramref name="traces"/> vont au journal des gestes.</summary>
    public static IssueGeste Ecrit(string message, string[] ids, params TraceGeste[] traces) => new Fait(message, traces, ids);

    /// <summary>Le geste OUVRE l'ecran <paramref name="ouverture"/> sur sa fiche (« Envoyer au VGED » : la GED du depot,
    /// Processus.Executer(eCodeProcessus.VGED, depotRcs) de RIG v2) : rien d'ecrit hors du journal des gestes, ou <paramref name="trace"/> garde
    /// l'ouverture (« a ouvert »).</summary>
    public static IssueGeste OuvrirEcran(string message, string[] ids, OuvertureEcran ouverture, TraceGeste trace)
        => new Fait(message, [trace], ids) { Ouvrir = ouverture };
}

/// <summary>
/// Le geste en cours, tel que le socle le donne a l'ecrivain : la base V3 du greffe ouverte, la transaction du geste, la
/// demande de l'ecran, l'agent et l'instant. Lire et ecrire passent par ici (mode d'emploi, point 3).
/// </summary>
public sealed partial class GesteEnCours(SqlConnection baseGreffe, SqlTransaction transaction, GesteEcran demande, Appelant agent, DateTime maintenant,
                                         DistributeurNumeros numeros)
{
    /// <summary>La base V3 du greffe de l'adresse (jamais une autre).</summary>
    public SqlConnection Base { get; } = baseGreffe;

    /// <summary>La transaction du geste : le socle la valide (geste ecrit) ou l'annule (refus, erreur).</summary>
    public SqlTransaction Transaction { get; } = transaction;

    /// <summary>Ce que l'ecran demande.</summary>
    public GesteEcran Demande { get; } = demande;

    /// <summary>L'agent qui joue le geste, admis dans le greffe.</summary>
    public Appelant Agent { get; } = agent;

    /// <summary>L'instant du geste (le DateTime.Now de la V2) : fixe par un banc.</summary>
    public DateTime Maintenant { get; } = maintenant;

    /// <summary>« Vérifier » (<see cref="GesteEcran.Verifier"/>) : la premiere ecriture arrete l'ecrivain, ses controles etant passes.</summary>
    private void ArreterSiVerification()
    {
        if (Demande.Verifier) throw new ControlesPasses();
    }

    // fix-ok: extension, cause mesuree au controle final du lot 3 (03/12/2026) -- un « Vérifier » qui passe rendait le seul message fixe de
    // ControlesPasses (catch de JouerAsync) : les articles que FacturationV2 calcule avant d'ecrire n'atteignaient pas l'ecran, le champ
    // « Facturation › Articles » restait vide jusqu'a « Créer » (capture lot3\capture4.png relue par le juge).
    private readonly Dictionary<string, string> _propositions = new(StringComparer.Ordinal);
    private readonly List<string> _calculs = [];

    /// <summary>« Vérifier » : une valeur que l'ecrivain CALCULE avant d'ecrire pour le champ <paramref name="libelle"/> de
    /// <paramref name="section"/> -- les articles du tableau de facturation de RIG v2, le client qu'il propose. Rendue avec un « Vérifier » dont
    /// les controles passent (ResultatGeste.Propositions) : l'ecran la pose dans le champ s'il est vide, l'agent la modifie avant « Créer ».
    /// Lot 3 du plan-0b5d53ce (03/12/2026).</summary>
    public void Proposer(string section, string libelle, string valeur) => _propositions[GesteEcran.Cle(section, libelle)] = valeur;

    /// <summary>« Vérifier » : une phrase sur ce que l'ecrivain a calcule (le total de la facture, son client), ajoutee au message d'un
    /// « Vérifier » dont les controles passent.</summary>
    public void Calculer(string phrase) => _calculs.Add(phrase);

    /// <summary>Ce que l'ecrivain a propose et calcule avant sa premiere ecriture (<see cref="Proposer"/>, <see cref="Calculer"/>).</summary>
    internal (IReadOnlyDictionary<string, string> Propositions, IReadOnlyList<string> Calculs) Calcule => (_propositions, _calculs);

    // fix-ok: extension du socle (lot 55 du plan-0b5d53ce, 12/12/2026), pas un correctif -- cause mesuree : RIG v2 envoie a la validation
    // des courriels que la V3 taisait (« simule ») faute de les demander depuis un geste : le changement de date d'un pli a la hotline
    // judiciaire (RigGreffe.SendMail, OPE_RETOURLRAR_RECEPTION.cs:920-927) ; le socle des courriels (ServiceCourriels) n'etait pas joignable.
    private readonly List<Courriels.CourrielCompose> _courriels = [];

    /// <summary>Un courriel a envoyer APRES la validation du geste, comme RIG v2 l'envoie a la sienne (RigGreffe.SendMail, en direct) : par
    /// le socle des courriels (ServiceCourriels.EnvoyerComposeAsync ; hors production, deposé dans la boite de depot) ; jamais pour un geste
    /// refuse ou un « Vérifier ». Ce que devient l'envoi s'ajoute au message du geste.</summary>
    public void EnvoyerApres(Courriels.CourrielCompose courriel) => _courriels.Add(courriel);

    /// <summary>Les courriels demandes par <see cref="EnvoyerApres"/>, dans l'ordre.</summary>
    internal IReadOnlyList<Courriels.CourrielCompose> CourrielsApres => _courriels;

    /// <summary>La valeur SAISIE du champ <paramref name="libelle"/> de la section <paramref name="section"/> ; null si
    /// l'ecran ne l'envoie pas (une Fiche n'envoie que ce qui change).</summary>
    public string? Valeur(string section, string libelle)
        => Demande.Valeurs.TryGetValue(GesteEcran.Cle(section, libelle), out var v) ? v : null;

    /// <summary>Le meme geste (base, transaction, agent, instant, numerotation) pour la demande <paramref name="autre"/> : un ecrivain y joue
    /// le geste d'un AUTRE ecran dans SA transaction, comme RIG v2 ouvre un processus en fenetre modale (l'audience que l'enrolement au
    /// fond cree : EcrivainSuiviIp -> EcritureAudiences). « Vérifier » passe a la demande deleguee. Lot 9 du plan-0b5d53ce (03/12/2026).</summary>
    public GesteEnCours Pour(GesteEcran autre) => new(Base, Transaction, autre with { Verifier = Demande.Verifier }, Agent, Maintenant, numeros);

    /// <summary>Une lecture (un SELECT seul) dans la transaction du geste.</summary>
    public async Task<SqlDataReader> LireAsync(string sql, CancellationToken ct, params SqlParameter[] parametres)
    {
        LectureV2.ExigerLecture(sql);
        var cmd = new SqlCommand(sql, Base, Transaction) { CommandTimeout = 120 };
        cmd.Parameters.AddRange(parametres);
        return await cmd.ExecuteReaderAsync(ct);
    }

    private readonly Dictionary<string, HashSet<string>> _colonnes = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// Les colonnes de <paramref name="table"/> dans la base du greffe (une base de banc n'en porte qu'une partie), lues une fois par geste : aucun geste ne change une table.
    /// fix-ok: cause mesuree (lot 37 du plan-9ec7f16d, 24/12/2026) -- un lot de 149 contestations depassait 5 minutes : 74 000 lectures de sys.columns pour 64 creances.
    /// Rend une copie : l'appelant peut la changer.
    /// </summary>
    internal async Task<HashSet<string>> ColonnesAsync(string table, CancellationToken ct)
    {
        if (!_colonnes.TryGetValue(table, out var lues))
        {
            lues = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            await using var r = await LireAsync("SELECT name FROM sys.columns WHERE object_id = OBJECT_ID(@table)", ct, new SqlParameter("@table", table));
            while (await r.ReadAsync(ct)) lues.Add(r.GetString(0));
            _colonnes[table] = lues;
        }
        return new HashSet<string>(lues, StringComparer.OrdinalIgnoreCase);
    }

    /// <summary>Les adresses deja mises en bloc par ce geste (EditionsEvenement.BlocAdresseAsync, EditionsEvenementV2.BoiteInterneAsync), par identifiant : chaque evenement d'un lot relisait celles de
    /// tous les creanciers de la procedure. Videes des qu'une adresse est modifiee ou supprimee.</summary>
    internal Dictionary<int, string> AdressesEnBloc { get; } = [];
    internal Dictionary<int, bool> BoitesInternes { get; } = [];
    internal Dictionary<int, string> PaysDesAdresses { get; } = [];

    /// <summary>Les acteurs d'une procedure (EditionsEvenementV2.ListePcAsync), gardes d'une piece a l'autre par un geste qui DIT ne pas les changer ; null : relus a chaque fois.
    /// L'integration d'un lot de contestations le pose : elle ne touche ni les organes, ni les dirigeants, ni les creanciers admis. A vider si le geste en ajoute un.</summary>
    internal Dictionary<int, List<EditionsEvenementV2.Destinataire>>? ActeursDePc { get; set; }

    /// <summary>
    /// Une ecriture (INSERT, UPDATE, DELETE, MERGE) dans la transaction du geste ; rend le nombre de lignes touchees.
    /// Leve si une table ecrite n'est pas dans un schema de <see cref="SchemasEcrits"/> (mode d'emploi, point 3).
    /// Ce qu'elle change dans une audience, une affaire ou une procedure repart le soir (<see cref="RemiseAEnvoyer"/>) : l'ecran n'a rien a faire.
    /// </summary>
    public async Task<int> EcrireAsync(string sql, CancellationToken ct, params SqlParameter[] parametres)
    {
        Preparer(sql);
        return await RemiseAEnvoyer.JouerAsync(this, sql, parametres, ct);
    }

    /// <summary>La meme ecriture, pour ce que RIG v2 ecrit SANS enregistrer l'affaire : elle ne la remet pas a envoyer. <paramref name="regleV2"/> dit ou RIG v2 le fait (fichier:ligne) ;
    /// chaque appel est dans docs/reconstruction/couverture-v2/ecritures-renvoyees.md.</summary>
    internal async Task<int> EcrireSansRenvoiAsync(string regleV2, string sql, CancellationToken ct, params SqlParameter[] parametres)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(regleV2);
        Preparer(sql);
        await using var cmd = new SqlCommand(sql, Base, Transaction) { CommandTimeout = 120 };
        cmd.Parameters.AddRange(parametres);
        return await cmd.ExecuteNonQueryAsync(ct);
    }

    private void Preparer(string sql)
    {
        ExigerEcritureV2(sql);
        ArreterSiVerification();
        if (sql.Contains("rcs.Adresse", StringComparison.OrdinalIgnoreCase)) { AdressesEnBloc.Clear(); BoitesInternes.Clear(); PaysDesAdresses.Clear(); }
    }

    /// <summary>
    /// Ajoute UNE ligne a <paramref name="table"/> (un schema de <see cref="SchemasEcrits"/>) avec <paramref name="valeurs"/> (colonne -> valeur, null =
    /// NULL) et rend son identifiant <paramref name="colonneId"/>. La base V3 du greffe recopie l'IDENTITY de RIG_DEV sur les
    /// cles des tables V2 (INSTANCE, PARTIE, PROCEDURE_COLLECTIVE...) : la base donne l'id, comme a la V2. Une ANCIENNE table (v2, rec) qui
    /// n'en a pas (DEMANDE dans RIG_DEV, ou les tables que creent les jeux des bancs) recoit MAX + 1, lu sous verrou (UPDLOCK,
    /// HOLDLOCK) dans la transaction du geste : deux gestes au meme instant passent l'un apres l'autre. Une table du MODELE NEUF sans
    /// IDENTITY est refusee : MAX + 1 y redonnerait le numero d'une ligne supprimee (regles.md R13).
    /// </summary>
    public async Task<int> InsererAsync(string table, string colonneId, IReadOnlyDictionary<string, object?> valeurs, CancellationToken ct)
    {
        if (!TableEcrite().IsMatch(table) || !Identifiant().IsMatch(colonneId) || valeurs.Keys.Any(c => !Identifiant().IsMatch(c)))
            throw new InvalidOperationException($"Geste refusé par le socle : insertion illisible dans « {table} » ({colonneId}, {string.Join(", ", valeurs.Keys)}).");
        ArreterSiVerification();
        if (Echanges.DepotsDemat.De(table) is { } vue) return await InsererDepotAsync(vue, valeurs, ct);
        await RemiseAEnvoyer.AvantInsertionAsync(this, table, valeurs, ct);
        valeurs = await RemiseAEnvoyer.DaterAsync(this, table, valeurs, ct);
        await using (var lu = await LireAsync("SELECT COLUMNPROPERTY(OBJECT_ID(@t), @c, 'IsIdentity')", ct,
                         new SqlParameter("@t", table), new SqlParameter("@c", colonneId)))
        {
            if (!await lu.ReadAsync(ct) || lu.IsDBNull(0))
                throw new InvalidOperationException($"Geste refusé par le socle : la colonne {table}.{colonneId} n'existe pas dans la base du greffe.");
            if (lu.GetInt32(0) == 1)
            {
                await lu.CloseAsync();
                return Convert.ToInt32(await Scalaire(
                    $"INSERT INTO {table} ({string.Join(", ", valeurs.Keys)}) OUTPUT inserted.{colonneId} VALUES ({Marques(valeurs)})", valeurs, ct),
                    System.Globalization.CultureInfo.InvariantCulture);
            }
        }
        // Un prolongement un-a-un (rcs.DossierMorale) porte la cle de sa table : l'ecrivain la donne, elle n'est pas un numero neuf (regles.md § 2).
        if (!AncienneTable().IsMatch(table) && valeurs.GetValueOrDefault(colonneId) is int donnee)
        {
            await Scalaire($"INSERT INTO {table} ({string.Join(", ", valeurs.Keys)}) VALUES ({Marques(valeurs)})", valeurs, ct);
            return donnee;
        }
        if (!AncienneTable().IsMatch(table))
            throw new InvalidOperationException($"Geste refusé par le socle : {table}.{colonneId} n'est pas une colonne IDENTITY ; MAX + 1 redonnerait le numéro d'une ligne supprimée (regles.md R13).");
        int id;
        await using (var max = await LireAsync($"SELECT ISNULL(MAX({colonneId}), 0) + 1 FROM {table} WITH (UPDLOCK, HOLDLOCK)", ct))
        {
            await max.ReadAsync(ct);
            id = Convert.ToInt32(max.GetValue(0), System.Globalization.CultureInfo.InvariantCulture);
        }
        var avecId = new Dictionary<string, object?>(valeurs) { [colonneId] = id };
        await Scalaire($"INSERT INTO {table} ({string.Join(", ", avecId.Keys)}) VALUES ({Marques(avecId)})", avecId, ct);
        return id;
    }

    /// <summary>Un depot dematerialise, donne par les colonnes de sa vue : sa ligne, ce qui est propre a sa nature, puis un contenu par texte recu (un contenu vide n'a pas de ligne).</summary>
    private async Task<int> InsererDepotAsync(Echanges.DepotsDemat.Vue vue, IReadOnlyDictionary<string, object?> valeurs, CancellationToken ct)
    {
        bool Propre(string c) => vue.ColonnesPropres?.Contains(c) == true;
        var tronc = valeurs.Where(v => !Propre(v.Key) && !Echanges.DepotsDemat.Contenus.Contains(v.Key)).ToDictionary(v => v.Key, v => v.Value);
        tronc["Nature"] = vue.Nature;
        var id = await InsererAsync(vue.Table, "Id", tronc, ct);
        if (vue.Propre is { } propre)
            await InsererAsync(propre, vue.Porteur, new Dictionary<string, object?>(valeurs.Where(v => Propre(v.Key))) { [vue.Porteur] = id }, ct);
        foreach (var (nature, contenu) in valeurs.Where(v => Echanges.DepotsDemat.Contenus.Contains(v.Key) && v.Value is not (null or DBNull)))
            await InsererAsync("edi.DepotContenu", "Id", new Dictionary<string, object?>
            {
                [vue.Porteur] = id, ["Nature"] = nature, [nature == Echanges.DepotsDemat.Flux ? "Binaire" : "Texte"] = contenu,
            }, ct);
        return id;
    }

    private static string Marques(IReadOnlyDictionary<string, object?> valeurs) => string.Join(", ", valeurs.Keys.Select(c => "@" + c));

    private async Task<object?> Scalaire(string sql, IReadOnlyDictionary<string, object?> valeurs, CancellationToken ct)
    {
        ExigerEcritureV2(sql);
        await using var cmd = new SqlCommand(sql, Base, Transaction) { CommandTimeout = 120 };
        foreach (var (colonne, valeur) in valeurs) cmd.Parameters.AddWithValue("@" + colonne, valeur ?? DBNull.Value);
        return await cmd.ExecuteScalarAsync(ct);
    }

    /// <summary>
    /// Le numero suivant de la serie <see cref="DemandeNumero.Type"/> (num.Attribuer de la base V3, NUM-001), DANS la
    /// transaction du geste, au nom de l'agent : un geste refuse ou annule ne consomme aucun numero (NUM-001 CA03). Un code
    /// autre que <see cref="CodesNumerotation.Ok"/> (type inconnu, serie pleine) est rendu tel quel : a l'ecrivain d'en faire
    /// un refus lisible (son message est <see cref="NumeroAttribue.Message"/>).
    /// </summary>
    // fix-ok: mesure le 26/11/2026 (lot 5) -- ExigerEcritureV2 refuse EXEC (MotDeStructure), donc aucun geste ne pouvait
    // numeroter (EcrivainSuppressionInstance.cs refusait la case « Libérer » pour cette raison) ; et la base de dev porte
    // l'IDENTITY de pcol.Instance alors que les jeux des bancs la creent sans : InsererAsync sert
    // les deux. Ces deux entrees typees sont la seule porte, pas un EXEC libre.
    public Task<NumeroAttribue> AttribuerNumeroAsync(DemandeNumero demande, CancellationToken ct)
    {
        ArreterSiVerification();
        return numeros.AttribuerAsync(Base, Transaction, demande, Agent.CompteWindows, null, ct);
    }

    /// <summary>Rendre un numero donne (num.Restituer, NUM-004), dans la transaction du geste, au nom de l'agent.</summary>
    public Task<ResultatRestitution> RestituerNumeroAsync(DemandeRestitution demande, CancellationToken ct)
    {
        ArreterSiVerification();
        return numeros.RestituerAsync(Base, Transaction, demande, Agent.CompteWindows, null, ct);
    }

    /// <summary>
    /// Modifier la VALEUR du reglage <paramref name="code"/> du greffe (soc.Reglage, la reprise de PARAMETRAGE), comme l'ecran RIG v2
    /// qui ecrit SON reglage (ETP_PARAM_IP.DoSauveAfterOperation : IP_CODE_CHEF). La seule porte d'un geste vers soc.* : l'ecriture de
    /// la route des reglages (<see cref="EcritureReglage.ModifierAsync"/> -- reglage existant, 1 000 caracteres au plus, auteur = le nom
    /// de l'agent, date), dans la transaction du geste. Ni creation ni suppression de reglage. Le droit est celui de tout geste, l'agent
    /// admis : PROC_PARAM_IP et PROC_PARAMEXPRESSO ne controlent aucun droit dans la V2 (refus du chef, 27/11/2026) ; le droit de
    /// modifier le greffe reste a la route « Reglages du greffe ». Rend <see cref="ReglageEcrit"/> : Absent et TropLong sont des refus a
    /// rendre ; Modifie porte la ligne du journal (Trace) que l'ecrivain rend a son socle.
    /// </summary>
    // fix-ok: pas un correctif -- lot 14 (27/11/2026, ordre du chef msg-cab1a60f) : soc.Reglage s'ouvre aux gestes par cette entree
    // typee seule ; ExigerEcritureV2 refuse toujours soc.* (le banc EcransGeneresBaseCheck le verifie).
    public async Task<ReglageEcrit> ModifierReglageAsync(string code, string valeur, CancellationToken ct)
    {
        ArreterSiVerification();
        return await EcritureReglage.ModifierAsync(Base, Transaction, await AuteurReglage.DeLAgentAsync(Base, Transaction, Agent, ct), code, valeur, ct);
    }

    /// <summary>Range la ligne <paramref name="id"/> de <paramref name="table"/> dans les lignes supprimees (soc.LigneSupprimee : son contenu entier, l'agent, l'instant) avant que
    /// le geste la retire -- ce que RIG v2 fait d'une audience (AUDIENCE_CABINET_SUPPRIMEE), d'un depot et de ses actes (DEPOT_RCS_HISTO, ACTE_DEPOSE_HISTO), d'une inscription et de ce qu'elle porte (Inscription.Delete). Une porte d'un geste vers soc.*, qui n'ouvre que ce rangement.</summary>
    public async Task RangerSupprimeeAsync(string table, int id, CancellationToken ct)
    {
        ArreterSiVerification();
        if (table is not ("pcol.Audience" or "edi.Edition" or "rcs.Depot" or "rcs.ActeDepose") && !SuretesRcs.TablesSupprimees.Contains(table) && !SuppressionEnCascade.TablesRangees.Contains(table)) throw new InvalidOperationException($"Aucune ligne supprimée ne se range pour {table}.");
        await using var ranger = new SqlCommand($"""
            INSERT INTO soc.LigneSupprimee (TableV3, IdLigne, Contenu, SupprimeePar, SupprimeeLe)
            SELECT @t, a.Id, (SELECT x.* FROM {table} AS x WHERE x.Id = a.Id FOR JSON PATH, WITHOUT_ARRAY_WRAPPER), @par, @le FROM {table} AS a WHERE a.Id = @id
            """, Base, Transaction);
        ranger.Parameters.AddWithValue("@t", table);
        ranger.Parameters.AddWithValue("@id", id);
        ranger.Parameters.AddWithValue("@par", Agent.CompteWindows);
        ranger.Parameters.AddWithValue("@le", Maintenant);
        await ranger.ExecuteNonQueryAsync(ct);
    }

    /// <summary>Retire de soc.LigneSupprimee la ligne <paramref name="rangee"/>, que le geste vient de remettre dans <paramref name="table"/>.</summary>
    public async Task OublierSupprimeeAsync(string table, int rangee, CancellationToken ct)
    {
        ArreterSiVerification();
        await using var oublier = new SqlCommand("DELETE FROM soc.LigneSupprimee WHERE Id = @id AND TableV3 = @t", Base, Transaction);
        oublier.Parameters.AddWithValue("@id", rangee);
        oublier.Parameters.AddWithValue("@t", table);
        await oublier.ExecuteNonQueryAsync(ct);
    }

    /// <summary>Ecrit une preference de l'agent du geste (soc.Preference, valeur JSON), dans la transaction du geste : les requetes favorites. La troisieme
    /// porte d'un geste vers soc.*, et elle n'ouvre que les preferences de l'agent lui-meme.</summary>
    public async Task EcrirePreferenceAsync(string nom, string valeurJson, CancellationToken ct)
    {
        ArreterSiVerification();
        await ServicePreferences.EcrireUneAsync(Base, Transaction, Agent.Id, nom, valeurJson, null, ct);
    }

    /// <summary>
    /// Modifier la VALEUR du parametre <paramref name="colonne"/> du greffe (soc.ParametreGreffe, la reprise de la ligne GREFFE_PARAMETRE de
    /// RIG v2, SOC-003), comme l'outil PARAM d'Expresso l'ecrit (FrmGreffeParametre.frm, cmdValider_Click : « UPDATE GREFFE_PARAMETRE
    /// SET … »). La seconde porte d'un geste vers soc.*, sur le modele de <see cref="ModifierReglageAsync"/> : un parametre EXISTANT (ni
    /// creation ni suppression), dans la transaction du geste, auteur (le nom de l'agent) et date poses ; la valeur, deja convertie par
    /// l'ecrivain au type de sa colonne V2 (TypeV2). Rend null si la colonne n'est pas dans la base du greffe ; sinon la valeur d'avant et
    /// la ligne du journal (famille « reglage », « a modifie ») que l'ecrivain rend a son socle.
    /// </summary>
    // fix-ok: pas un correctif -- lot 15 du plan-0b5d53ce (04/12/2026, conv-2364) : « Paramètres du greffe » (PROC_PARAM) ecrit
    // soc.ParametreGreffe, que la V3 lit deja (EcrivainDepotsBeneficiaires, DemandeClotureeV2, GuichetCommandesWeb) ; ExigerEcritureV2 refuse
    // toujours soc.* (banc EcransGeneresBaseCheck, section 3c) : cette entree typee est la seule ouverte.
    public async Task<(object? Avant, TraceGeste Trace)?> ModifierParametreGreffeAsync(string colonne, object? valeur, CancellationToken ct)
    {
        ArreterSiVerification();
        object? avant;
        string typeV2;
        await using (var lire = new SqlCommand("SELECT Valeur, TypeV2 FROM soc.ParametreGreffe WITH (UPDLOCK) WHERE Colonne = @c", Base, Transaction))
        {
            lire.Parameters.Add(new SqlParameter("@c", System.Data.SqlDbType.NVarChar, 128) { Value = colonne });
            await using var r = await lire.ExecuteReaderAsync(ct);
            if (!await r.ReadAsync(ct)) return null;
            avant = r.IsDBNull(0) ? null : r.GetValue(0);
            typeV2 = r.GetString(1).Trim().ToLowerInvariant();
        }
        // La valeur garde le type de sa colonne V2 dans le sql_variant (celui que la reprise a pose, RepriseReglages.cs) : une liste fermee.
        var type = typeV2 switch
        {
            "varchar" or "char" or "text" => "varchar(8000)", "nvarchar" or "nchar" or "ntext" => "nvarchar(4000)",
            "money" or "smallmoney" or "bit" or "int" or "smallint" or "tinyint" or "bigint" or "datetime" or "float" or "real" => typeV2,
            "decimal" or "numeric" => "decimal(19, 4)", _ => null,
        };
        var auteur = await AuteurReglage.DeLAgentAsync(Base, Transaction, Agent, ct);
        await using (var ecrire = new SqlCommand($"UPDATE soc.ParametreGreffe SET Valeur = {(type is null ? "@v" : $"CAST(@v AS {type})")}, AuteurModif = @a, DateModif = @d WHERE Colonne = @c", Base, Transaction))
        {
            ecrire.Parameters.Add(new SqlParameter("@v", System.Data.SqlDbType.Variant) { Value = valeur ?? DBNull.Value });
            ecrire.Parameters.Add(new SqlParameter("@a", System.Data.SqlDbType.NVarChar, 50) { Value = auteur.Length > 50 ? auteur[..50] : auteur });
            ecrire.Parameters.Add(new SqlParameter("@d", System.Data.SqlDbType.DateTime2) { Value = Maintenant });
            ecrire.Parameters.Add(new SqlParameter("@c", System.Data.SqlDbType.NVarChar, 128) { Value = colonne });
            await ecrire.ExecuteNonQueryAsync(ct);
        }
        return (avant, new TraceGeste("reglage", $"le paramètre du greffe {colonne}", colonne, "a modifie", new { Valeur = avant }, new { Valeur = valeur }));
    }

    /// <summary>Un menu de comptabilite (Expresso) a donner ou retirer : la fonction de la V3 qui le porte (soc.Fonction) et le detail du droit
    /// (le menu de RIG v2, « menu GESTCOMM », comme la reprise l'ecrit : RepriseDroits.cs).</summary>
    public sealed record MenuComptabilite(string Fonction, string Detail, bool Ajouter);

    /// <summary>
    /// Donner ou retirer a un compte des droits DIRECTS de comptabilite (soc.CompteFonction, origine « comptabilite ») : les menus d'Expresso que
    /// l'outil DROITS (GESTDROITSEXP) de RIG v2 coche (Source\VB6\Exe\Rig\RIG_Factu_Expresso\frmDroitsGestion.frm, cmdValider_Click :613-627 :
    /// « DELETE FROM EXPRESSO_DROITS WHERE EXPDR_ID_UTLST = … » puis un « INSERT INTO EXPRESSO_DROITS » par menu coche). La V3 tient ces droits
    /// dans soc.CompteFonction (SOC-002) ; la recopie les ecrit dans EXPRESSO_DROITS de la V2 (Serveur/Recopie/DroitsRecopies.cs, etape 5), par
    /// le declencheur soc.TR_CompteFonction_FileRecopie. La troisieme porte d'un geste vers soc.*, aux regles de ServiceComptes.RoleAsync (SOC-005) :
    /// le compte est gerable par l'agent (hors Amitel, ni un compte Amitel ni un administrateur : OPE_EDITION_UTILISATEUR.cs:301), chaque fonction
    /// lui est attribuable (Appelant.Voit) et passe par les menus (pas FONCVB6 : RepriseDroits.EstFonctionVb6) ; une ligne du journal des droits
    /// par menu (« menu CODE ») et, si une fonction touche la comptabilite, l'evenement 130. L'ecrivain controle AVANT, en champs rouges ; ici une
    /// regle violee leve (la transaction du geste est annulee, rien n'est ecrit a moitie).
    /// </summary>
    // fix-ok: pas un correctif -- lot 15 du plan-0b5d53ce (04/12/2026, conv-2364) : « Droits Expresso » (PROC_GESTDROITSEXP) ; ExigerEcritureV2
    // refuse soc.* et « Aucun ecran ne donne encore un droit direct » (docs/reconstruction/socle-droits.md, ecart 6) : cette entree typee le donne.
    public async Task ChangerMenusComptabiliteAsync(int idCompte, IReadOnlyList<MenuComptabilite> menus, string ecran, CancellationToken ct)
    {
        ArreterSiVerification();
        string compte;
        await using (var lire = new SqlCommand("SELECT CompteWindows, EstAmitel, EstAdministrateur FROM soc.Compte WITH (UPDLOCK) WHERE Id = @id", Base, Transaction))
        {
            lire.Parameters.Add(new SqlParameter("@id", System.Data.SqlDbType.Int) { Value = idCompte });
            await using var r = await lire.ExecuteReaderAsync(ct);
            if (!await r.ReadAsync(ct)) throw new InvalidOperationException($"Geste refusé par le socle : le compte {idCompte} n'existe pas dans la base du greffe.");
            compte = r.GetString(0);
            if (!Agent.EstAmitel && (r.GetBoolean(1) || r.GetBoolean(2)))
                throw new InvalidOperationException($"Geste refusé par le socle : le compte {compte} n'est pas gérable par {Agent.CompteWindows}.");
        }
        var comptabilite = new List<string>();
        foreach (var m in menus)
        {
            await using (var lire = new SqlCommand("SELECT TypeV2, Comptabilite, ReserveAmitel, ReserveAdministrateur FROM soc.Fonction WHERE Code = @f", Base, Transaction))
            {
                lire.Parameters.Add(new SqlParameter("@f", System.Data.SqlDbType.NVarChar, 40) { Value = m.Fonction });
                await using var r = await lire.ExecuteReaderAsync(ct);
                if (!await r.ReadAsync(ct)) throw new InvalidOperationException($"Geste refusé par le socle : la fonction {m.Fonction} n'existe pas (soc.Fonction).");
                if (RepriseDroits.EstFonctionVb6(r.GetString(0)))
                    throw new InvalidOperationException($"Geste refusé par le socle : {m.Fonction} est une fonction de l'ancien système, aucun menu de comptabilité ne la donne.");
                if (!Agent.Voit(r.GetBoolean(2), r.GetBoolean(3)))
                    throw new InvalidOperationException($"Geste refusé par le socle : la fonction {m.Fonction} n'est pas attribuable par {Agent.CompteWindows}.");
                if (r.GetBoolean(1)) comptabilite.Add(m.Fonction);
            }
            await using (var ecrire = new SqlCommand(m.Ajouter
                ? """
                  INSERT INTO soc.CompteFonction (IdCompte, Fonction, Origine, Detail)
                  SELECT @id, @f, 'comptabilite', @d WHERE NOT EXISTS (SELECT 1 FROM soc.CompteFonction WHERE IdCompte = @id AND Fonction = @f AND Origine = 'comptabilite');
                  """
                : "DELETE FROM soc.CompteFonction WHERE IdCompte = @id AND Fonction = @f AND Origine = 'comptabilite';", Base, Transaction))
            {
                ecrire.Parameters.Add(new SqlParameter("@id", System.Data.SqlDbType.Int) { Value = idCompte });
                ecrire.Parameters.Add(new SqlParameter("@f", System.Data.SqlDbType.NVarChar, 40) { Value = m.Fonction });
                ecrire.Parameters.Add(new SqlParameter("@d", System.Data.SqlDbType.NVarChar, 80) { Value = m.Detail.Length > 80 ? m.Detail[..80] : m.Detail });
                if (await ecrire.ExecuteNonQueryAsync(ct) != 1)
                    throw new InvalidOperationException($"Geste refusé par le socle : le compte {compte} {(m.Ajouter ? "a déjà" : "n'a pas")} le droit direct « {m.Fonction} ».");
            }
            var role = $"menu {m.Fonction}";
            await JournalGestes.EcrireDroitAsync(Base, Transaction, Agent, ecran, idCompte, compte, role.Length > 40 ? role[..40] : role, m.Ajouter, ct);
        }
        if (comptabilite.Count > 0)
        {
            var ajouts = menus.Where(m => m.Ajouter && comptabilite.Contains(m.Fonction)).Select(m => m.Fonction).ToArray();
            var retraits = menus.Where(m => !m.Ajouter && comptabilite.Contains(m.Fonction)).Select(m => m.Fonction).ToArray();
            await JournalGestes.EcrireEvenementAsync(Base, Transaction, 130, "Habilitation d'utilisateur/Gestion des droits",
                $"Menus de comptabilité du compte {compte} changés par {Agent.NomAffiche}" +
                (ajouts.Length > 0 ? $" ; ajout : {string.Join(", ", ajouts)}" : "") + (retraits.Length > 0 ? $" ; retrait : {string.Join(", ", retraits)}" : ""), Agent, ct);
        }
    }

    /// <summary>Les schemas qu'un ecrivain d'ecran ecrit : l'ancien RIG recopie (v2), les fiches reprises (rec), les bases communes V2
    /// reprises (commun), et les domaines passes au modele neuf (ref, lot 4 du plan-ed72ac5b ; rcs, lot 5 : diligences et relances ; pcol,
    /// lot 6 : audiences et roles ; doc, lot 26 : pieces ; fac, lot 22 : banques et tresor). Jamais soc, num, dbo.</summary>
    public static readonly IReadOnlyList<string> SchemasEcrits = ["v2", "rec", "commun", "ref", "rcs", "pcol", "doc", "fac", "edi"];

    /// <summary>Leve si <paramref name="sql"/> ecrit ailleurs que dans un schema de <see cref="SchemasEcrits"/>, ou change la structure de la base.</summary>
    // fix-ok: pas un correctif -- lot 6 du plan-a07e514f (29/11/2026) : « Imprimer », « Vider » (PROC_PAPERCUT) et « Relancer »,
    // « Supprimer » (PROC_SUIVI_IMPRESSION) ecrivent commun.PAPERCUT et commun.TRAVAIL_IMPRESSION, que cette garde refusait (mesure :
    // banc du parcours, « aucun ecrivain ») ; soc.* et dbo.* restent refuses (banc EcransGeneresBaseCheck, section 3c).
    public static void ExigerEcritureV2(string sql)
    {
        if (MotDeStructure().IsMatch(sql))
            throw new InvalidOperationException($"Geste refusé par le socle : une écriture ne change pas la structure de la base (« {Couper(sql)} »).");
        var cibles = Cible().Matches(sql).Select(m => m.Groups["table"].Value.Replace("[", "").Replace("]", "")).ToList();
        if (cibles.Count == 0)
            throw new InvalidOperationException($"Geste refusé par le socle : aucune table écrite reconnue (INSERT INTO, UPDATE, DELETE FROM, MERGE INTO) dans « {Couper(sql)} ».");
        var interdites = cibles.Where(t => !SchemasEcrits.Any(s => t.StartsWith(s + ".", StringComparison.OrdinalIgnoreCase))).ToList();
        if (interdites.Count > 0)
            throw new InvalidOperationException($"Geste refusé par le socle : un écran généré n'écrit que {string.Join(", ", SchemasEcrits.Select(s => s + ".*"))} de la base du greffe (écrit : {string.Join(", ", interdites)}).");
    }

    [GeneratedRegex(@"^(v2|rec|commun|ref|rcs|pcol|doc|fac|edi)\.[A-Za-z0-9_]+$", RegexOptions.CultureInvariant)]
    private static partial Regex TableEcrite();

    /// <summary>La copie de la V2, sa recopie et la base commune : les tables d'avant le modele neuf.</summary>
    [GeneratedRegex(@"^(v2|rec|commun)\.", RegexOptions.CultureInvariant)]
    private static partial Regex AncienneTable();

    [GeneratedRegex(@"^[A-Za-z0-9_]+$", RegexOptions.CultureInvariant)]
    private static partial Regex Identifiant();

    // « UPDATE SET » (la branche WHEN MATCHED d'un MERGE) n'est pas une table : sa cible est celle du MERGE INTO.
    [GeneratedRegex(@"\b(?:INSERT\s+INTO|UPDATE(?!\s+SET\b)|DELETE\s+FROM|MERGE\s+INTO)\s+(?<table>[\[\]\w]+(?:\.[\[\]\w]+)*)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex Cible();

    [GeneratedRegex(@"\b(CREATE|ALTER|DROP|TRUNCATE|EXEC|EXECUTE|GRANT|DENY|REVOKE|USE)\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex MotDeStructure();

    private static string Couper(string s) => s.Length <= 80 ? s : s[..80] + "…";
}

/// <summary>Un geste « Vérifier » arrive a sa premiere ecriture : ses controles sont passes, le socle annule tout (EcrivainsEcrans.JouerAsync).
/// Pas une <see cref="InvalidOperationException"/> : un ecrivain en attrape (EcrivainRequetesMetier.cs:149).</summary>
// fix-ok: pas un correctif -- lot 1 du plan-0b5d53ce (03/12/2026), lu avant l'ajout : IssueGeste.Refus ne portait que Motif (un refus = une
// phrase, aucun champ a mettre en rouge) et aucun geste ne jouait ses controles sans ecrire. Ajouts : Refus.Erreurs, Champ/Ligne, « Vérifier ».
internal sealed class ControlesPasses() : Exception("Vérification : les contrôles passent, rien n'est écrit.");

/// <summary>Les ecrivains trouves dans le serveur, par procedure.</summary>
public sealed class EcrivainsEcrans(IReadOnlyDictionary<string, IEcrivainEcran> parProcedure)
{
    /// <summary>Les ecrivains par code de procedure.</summary>
    public IReadOnlyDictionary<string, IEcrivainEcran> ParProcedure { get; } = parProcedure;

    /// <summary>Toute classe concrete de <paramref name="assemblage"/> qui implemente <see cref="IEcrivainEcran"/>. Deux
    /// ecrivains pour la meme procedure levent en se nommant (comme deux lecteurs, LecteursEcrans.Decouvrir).</summary>
    public static EcrivainsEcrans Decouvrir(Assembly assemblage)
    {
        var parProcedure = new Dictionary<string, IEcrivainEcran>(StringComparer.Ordinal);
        foreach (var type in assemblage.GetTypes()
                     .Where(t => t is { IsClass: true, IsAbstract: false } && typeof(IEcrivainEcran).IsAssignableFrom(t))
                     .OrderBy(t => t.FullName, StringComparer.Ordinal))
        {
            var ecrivain = (IEcrivainEcran)(Activator.CreateInstance(type, nonPublic: true)
                ?? throw new InvalidOperationException($"Écrivain {type.FullName} : impossible de le créer."));
            if (!parProcedure.TryAdd(ecrivain.Procedure, ecrivain))
                throw new InvalidOperationException(
                    $"Procédure {ecrivain.Procedure} écrite par deux écrivains : {parProcedure[ecrivain.Procedure].GetType().FullName} et {type.FullName}.");
        }
        return new EcrivainsEcrans(parProcedure);
    }

    /// <summary>
    /// Joue <paramref name="demande"/> par <paramref name="ecrivain"/> sur <paramref name="baseGreffe"/> (deja ouverte), en
    /// UNE transaction : refus -> annulee, rien d'ecrit ; ecrit -> les traces au journal des gestes au nom de
    /// <paramref name="agent"/>, puis validee. La route et le banc passent tous deux par ici.
    /// </summary>
    public static Task<ResultatGeste> JouerAsync(IEcrivainEcran ecrivain, SqlConnection baseGreffe, GesteEcran demande, Appelant agent,
                                                 DateTime maintenant, DistributeurNumeros numeros, CancellationToken ct,
                                                 Func<Courriels.CourrielCompose, CancellationToken, Task<string>>? courriels = null)
        => JouerAsync(ecrivain.Ecran, ecrivain.GetType().Name, ecrivain.JouerAsync, baseGreffe, demande, agent, maintenant, numeros, ct, courriels);

    /// <summary>
    /// Joue un LOT (<see cref="LotGestes"/>) par <paramref name="ecrivain"/> : chaque ligne est le geste unitaire de cette ligne
    /// (<see cref="LotGestes.GesteDe"/>), joue par <see cref="JouerAsync(IEcrivainEcran, SqlConnection, GesteEcran, Appelant, DateTime, DistributeurNumeros, CancellationToken)"/>
    /// dans SA transaction, au journal des gestes s'il est ecrit, a l'instant <paramref name="maintenant"/> de la ligne. Une ligne refusee ou en
    /// erreur n'annule pas les autres : les lignes deja ecrites le restent, et le resultat de CHAQUE ligne est rendu dans l'ordre du lot.
    /// Une erreur imprevue d'une ligne (base, ecrivain) devient le refus de cette ligne -- sa transaction est annulee par JouerAsync -- et
    /// passe a <paramref name="signaler"/> : la lever perdrait le resultat des lignes deja ecrites, que l'ecran renverrait alors une seconde
    /// fois. L'annulation de la requete arrete le lot. Lot 2 du plan-0b5d53ce (03/12/2026).
    /// </summary>
    public static async Task<ResultatLot> JouerLotAsync(IEcrivainEcran ecrivain, SqlConnection baseGreffe, LotGestes lot, Appelant agent,
                                                        Func<DateTime> maintenant, DistributeurNumeros numeros, Action<LigneLot, Exception> signaler,
                                                        CancellationToken ct, Func<Courriels.CourrielCompose, CancellationToken, Task<string>>? courriels = null)
    {
        var resultats = new List<ResultatLigneLot>(lot.Lignes.Length);
        // Un identifiant commun a toutes les lignes (GesteEcran.Lot) : celui du pont, sinon un pour cet envoi (plan-0b5d53ce, lot 8).
        if (string.IsNullOrWhiteSpace(lot.Identifiant)) lot = lot with { Identifiant = Guid.NewGuid().ToString("N") };
        // La fin du lot (GesteEcran.FinDuLot, lot 52 du plan-0b5d53ce) : sur la derniere ligne d'un envoi qui ferme le lot, si toutes celles d'avant sont
        // ecrites -- une ligne refusee reste a corriger, et sa revalidation fermera le lot.
        var precedentesEcrites = true;
        for (var k = 0; k < lot.Lignes.Length; k++)
        {
            var ligne = lot.Lignes[k];
            ct.ThrowIfCancellationRequested();
            ResultatGeste resultat;
            try
            {
                var geste = lot.GesteDe(ligne) with { FinDuLot = lot.Fin && precedentesEcrites && k == lot.Lignes.Length - 1 };
                resultat = await JouerAsync(ecrivain, baseGreffe, geste, agent, maintenant(), numeros, ct, courriels);
            }
            catch (Exception e) when (e is not OperationCanceledException)
            {
                signaler(ligne, e);
                resultat = new ResultatGeste(false, $"Rien n'est enregistré pour cette ligne : le serveur a rencontré une erreur ({e.Message}).");
            }
            precedentesEcrites &= lot.Verifier ? resultat.ControlesPasses : resultat.Fait;
            resultats.Add(new ResultatLigneLot(ligne.Cle, resultat));
        }
        return new ResultatLot([.. resultats]);
    }

    /// <summary>
    /// La meme chose pour le geste d'un ECRAN FAIT MAIN (Serveur/Socle/EcransMain/Ecriture&lt;Ecran&gt;.cs), qui n'a pas de
    /// descripteur genere et n'est donc pas un <see cref="IEcrivainEcran"/> trouve par reflexion : <paramref name="jouer"/> recoit
    /// le meme <see cref="GesteEnCours"/> (memes gardes d'ecriture), dans la meme transaction, et ses traces vont au meme journal des
    /// gestes sous le nom d'ecran <paramref name="ecran"/> (plan « RIG v3 100 % fonctionnel », lot 15, 27/11/2026 : les parametres
    /// d'edition de « Edition des maquettes »). <paramref name="auteur"/> nomme le code fautif dans une erreur du mode d'emploi.
    /// </summary>
    public static async Task<ResultatGeste> JouerAsync(string ecran, string auteur, Func<GesteEnCours, CancellationToken, Task<IssueGeste>> jouer,
                                                       SqlConnection baseGreffe, GesteEcran demande, Appelant agent, DateTime maintenant,
                                                       DistributeurNumeros numeros, CancellationToken ct,
                                                       Func<Courriels.CourrielCompose, CancellationToken, Task<string>>? courriels = null)
    {
        await using var tx = (SqlTransaction)await baseGreffe.BeginTransactionAsync(ct);
        IssueGeste issue;
        var enCours = new GesteEnCours(baseGreffe, tx, demande, agent, maintenant, numeros);
        try
        {
            issue = await jouer(enCours, ct);
            // « Vérifier » : un ecrivain qui rend son geste sans avoir rien ecrit (un export) a passe ses controles, comme celui qui
            // arrive a sa premiere ecriture (ControlesPasses) ; ni journal, ni fichier, ni validation.
            if (demande.Verifier && issue is IssueGeste.Fait) throw new ControlesPasses();
            if (issue is IssueGeste.Fait fait)
            {
                if (fait.Traces.Length == 0)
                    throw new InvalidOperationException($"Écrivain {auteur} : un geste écrit sans trace au journal des gestes (mode d'emploi, point 5).");
                foreach (var t in fait.Traces)
                {
                    if (!JournalGestes.Verbes.ContainsKey(t.Verbe))
                        throw new InvalidOperationException($"Écrivain {auteur} : verbe « {t.Verbe} » absent du journal des gestes ({string.Join(", ", JournalGestes.Verbes.Keys)}).");
                    await JournalGestes.EcrireAsync(baseGreffe, tx, agent, ecran, t.Famille, t.Objet, t.IdObjet, t.Verbe, t.Avant, t.Apres, ct);
                }
            }
        }
        catch (ControlesPasses passes) when (demande.Verifier)
        {
            await tx.RollbackAsync(CancellationToken.None);
            var (propositions, calculs) = enCours.Calcule;
            return new ResultatGeste(false, string.Join(" ", [passes.Message, .. calculs])) { ControlesPasses = true, Propositions = propositions };
        }
        catch (SqlException e) when (e.Number == TexteTropLong.Erreur)
        {
            await tx.RollbackAsync(CancellationToken.None);
            if (await TexteTropLong.ChampAsync(baseGreffe, demande, e, ct) is not { } tropLong) throw;
            return new ResultatGeste(false, tropLong.Message) { Erreurs = [tropLong] };
        }
        catch
        {
            await tx.RollbackAsync(CancellationToken.None);
            throw;
        }
        switch (issue)
        {
            case IssueGeste.Fait f:
                await tx.CommitAsync(ct);
                // Les editions qui s'ouvrent (un document produit, un etat que la V3 affiche) portent « Visualiser » (lot 47 du plan-0b5d53ce).
                var editions = await VisualisablesApresValidationAsync(baseGreffe, f.Editions, auteur, ct);
                // Les courriels du geste, apres la validation (GesteEnCours.EnvoyerApres) : ce qu'ils deviennent suit le message.
                var message = f.Message;
                foreach (var c in enCours.CourrielsApres)
                    message += " " + (courriels is null ? $"Courriel « {c.Sujet} » : non envoyé, aucun service de courriels ici." : await courriels(c, ct));
                return new ResultatGeste(true, message) { Ids = f.Ids, Fichier = f.Fichier, Avertissement = f.Avertissement, Editions = editions, Ouvrir = f.Ouvrir, Erreurs = f.Erreurs, Suivante = f.Suivante };
            case IssueGeste.Refus r:
                await tx.RollbackAsync(CancellationToken.None);
                return new ResultatGeste(false, r.Motif) { Erreurs = r.Erreurs, Propositions = r.Propositions, Remplacements = r.Remplacements };
            default:
                await tx.RollbackAsync(CancellationToken.None);
                throw new InvalidOperationException($"Écrivain {auteur} : issue inconnue {issue.GetType().Name}.");
        }
    }

    /// <summary>Le journal technique du serveur (SOC-017 CA03 : une erreur interceptee n'est jamais avalee en silence), pose par
    /// ModuleEcransGeneres.Brancher ; null dans un banc qui joue les ecrivains sans serveur.</summary>
    public static ILogger? Journal { get; set; }

    /// <summary>
    /// <see cref="EditionsV2.VisualisablesAsync"/> pour un geste DEJA VALIDE : une panne a cet endroit (une famille d'editions qui ne sait pas
    /// dire si elle fabrique son document, une base a qui manque une colonne) laisse les editions sans « Visualiser » et s'ecrit au journal
    /// technique ; elle ne fait jamais repondre que le geste a echoue -- le pont dirait « Rien n'est enregistré » d'un geste enregistre.
    /// </summary>
    // fix-ok: cause mesuree le 19/12/2026 (lot 11 du plan-e9308773) -- PROC_DCA « Créer » rendait 500 au parcours complet : l'exception de
    // BordereauNumerisation.FabricablesAsync (« Invalid column name 'PRMED_VILLE_MAJ' ») partait d'ici, apres tx.CommitAsync.
    private static async Task<EditionGeste[]> VisualisablesApresValidationAsync(SqlConnection baseGreffe, EditionGeste[] editions, string auteur,
                                                                                CancellationToken ct)
    {
        try
        {
            return await EditionsV2.VisualisablesAsync(baseGreffe, editions, ct);
        }
        catch (Exception e) when (e is not OperationCanceledException)
        {
            Journal?.LogError(e, "Geste enregistre par {Ecrivain}, mais ses éditions {Editions} n'ont pas pu dire si elles s'ouvrent : « Visualiser » n'y est pas offert.",
                auteur, string.Join(", ", editions.Select(x => x.IdEdition)));
            return editions;
        }
    }
}
