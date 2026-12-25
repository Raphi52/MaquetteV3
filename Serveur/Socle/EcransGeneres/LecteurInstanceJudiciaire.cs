using System.Globalization;
using Microsoft.Data.SqlClient;
using RigV3.Contrats.EcransGeneres;
using RigV3.Serveur.Socle.Greffes;

namespace RigV3.Serveur.Socle.EcransGeneres;

/// <summary>
/// « Instance judiciaire » (PROC_MJUD) : les instances
/// judiciaires du greffe, une recherche par numero de role et nom courant, et la FICHE d'une instance par sections. Modes
/// d'emploi : LecteurEcran.cs (lecture), EcrivainInstanceJudiciaire.cs (enregistrer). Plan « RIG v3 100 % fonctionnel »,
/// lot 2, 26/11/2026 : l'ecran pilote du socle fonctionnel.
///
/// SOURCE (ancien RIG) : PROC_MJUD (D:\RigApplication\Source\RIG\DLL\Processus\PROC_MJUD, fiche proc_mjud.md) modifie UNE
/// instance existante (MetierCreateAffaire = false, PROC_MJUD.Designer.cs:322), choisie par l'etape de recherche d'instance.
///
/// FILTRE DE LA LISTE : la recherche d'instance de MJUD ne propose que les numeros de role
/// « Instance=JROP, JRIP, JRCT, JRPC, JRREF, JRJC, JRORC, JRDD » (PROC_MJUD.Designer.cs:271, MetierParamNumMetiers), que la
/// recherche lit comme « CODE_AFFAIRE.R_CODEAFFAIR_TYPE_NUM_ROLE in (...) » (RigOcxRecherche\ClassesRecherche\
/// RechercheInstance.cs:150-154, jointure CODE_AFFAIRE sur INSTN_CODE_AFFAIRE). JRPR et JRMC (prevention, MAH/CON) sont le
/// mode MODIPR, pas MJUD (PROC_MJUD.cs:50-52). ORDRE : « order by instn_num_role desc » (FormRechercheInstance.cs:633).
///
/// RECHERCHE (IRechercheEcran) : les criteres « Numéro de rôle » et « Nom courant » du descripteur sont les deux premiers de
/// la recherche V2 (FormRechercheInstance.cs:425-426, txtNumRole et txtNomCourant). La V2 les cherche dans l'index des mots
/// directeurs (RIG_MOTS_DIRECTEUR_PCINST.MDPCI_MOTS, codes NR et NI : Mots.cs:602-613, RechercheInstance.cs:236), tire de ces
/// colonnes ; la V3 cherche dans les colonnes elles-memes, INSTN_NUM_ROLE et INSTN_NOM_COURANT (LIKE, sans casse, blancs du
/// numero retires comme FormateNumRole, FormRechercheInstance.cs:996). Le champ de recherche cherche l'un OU l'autre.
///
/// GROUPES (descripteur), un par METIER (plan-2e5c5f29, lot 1, 21/12/2026), par le type du numero de role de l'instance
/// (CODE_AFFAIRE.R_CODEAFFAIR_TYPE_NUM_ROLE, <see cref="GroupeDuType"/>) : « Juge-commissaire » (JRJC), « Ordonnances présidentielles »
/// (JROP), « Contentieux » (JRCT, JRORC, JRDD), « Référés » (JRREF), « Injonctions de payer » (JRIP), « Instances de PC » (JRPC). Ils
/// remplacent « Au fond » / « En référé » : sur les 15 964 demandes MJUD validees depuis le 01/01/2025 (RIG_DEV), 43 % sont des ordonnances
/// du juge-commissaire et 26 % des ordonnances presidentielles, faites a la chaine -- deux metiers que « Au fond » melait au contentieux.
/// LE PLAFOND VAUT PAR GROUPE (LecteurEcran.cs, point 5 ; LignesLues.TotalParGroupe) : dans l'ordre de RIG v2 (role decroissant), les 200
/// premieres instances de RIG_DEV sont 110 referes, 71 OP et 19 ORC, sans aucun role JC (mesure du 21/12/2026) -- un groupe long masquait
/// les autres, et l'ecran ouvert sur « Juge-commissaire » par le menu (Pont/MenuAccueil.cs) aurait ete vide. Cout mesure sur RIG_DEV
/// (489 000 instances) : 0,95 s au lieu de 0,04 s, le rang et le total de chaque groupe se calculant sur toutes les instances de MJUD.
///
/// REGLE D'ETAT :
///   - « Verrouillée » (EnAttente) : une autre demande tient l'instance (VerrouDemandeV2, sequenceur 2J) -- la V2 n'entre
///     pas en saisie (PROC_MJUD.cs:126-133) ;
///   - « Modifiée » (Validee) : une demande MJUD de la V2 validee sur l'instance (DOSSIER_DEMANDE 2J, DMND_CODE_PROSS MJUD,
///     MODIPR ou MJUD_TRIDIG -- les trois codes du processus, proc_mjud.md:6 --, DMND_ETAT_DEMANDE V), ou un geste
///     « a modifie » de cet ecran au journal des gestes de la V3 (soc.Journal) ;
///   - « À modifier » (AFaire) : toute autre. « En cours » n'a pas de ligne : une demande en cours sur l'instance est le
///     verrou lui-meme.
///
/// FICHE (IFicheEcran) : les sections du descripteur -- Instance (OPE_INSTANCE, l'etape « Instance » de MJUD), puis les six sous-listes
/// saisissables d'EtapesInstanceV2 (lot 42 du plan-0b5d53ce, 09/12/2026 : Parties, Appels d'affaire, Décision judiciaire, Chef de demande,
/// Calendrier de procédure, Événements -- chacune sa liste puis les champs d'un element), Note sur l'instance (NOTE_PROCEDURE : 188 811
/// notes d'instance dans RIG_DEV le 04/12/2026) et Réponse du défendeur (REPONSE_DEFENDEUR, 43 825), puis Facturation. PartiesAsync,
/// DecisionsAsync et EvenementsAsync restent ici pour la fiche d'audience (FichesAudienceV2), en lecture. La fiche dit aussi les sections dont
/// le metier de l'instance se sert, mesurees (LES SECTIONS UTILES PAR METIER) : l'ecran replie les autres sous « Autres étapes ».
/// </summary>
// fix-ok: ajout, pas un correctif a l'aveugle (lot 16 du plan-0b5d53ce, 04/12/2026) -- cause mesuree : l'objection du juge (2 des 20 etapes
// de PROC_MJUD faites) ; la note et la reponse du defendeur n'etaient ni lues ni saisissables, banc Apres\PROC_MJUD.gestes blocs 4 a 14
// rouges (« ne se modifie pas sur l'instance ») avant cet ajout.
internal sealed class LecteurInstanceJudiciaire : IRechercheEcran, IFicheEcran
{
    public string Procedure => "PROC_MJUD";

    /// <summary>Les groupes du descripteur, au mot pres (Pont/EcransGeneres/ModifierAffaire.cs), dans son ordre.</summary>
    internal const string JugeCommissaire = "Juge-commissaire", OrdonnancesPresidentielles = "Ordonnances présidentielles",
                          Contentieux = "Contentieux", Referes = "Référés", InjonctionsDePayer = "Injonctions de payer", InstancesDePc = "Instances de PC";
    internal static readonly string[] Groupes = [JugeCommissaire, OrdonnancesPresidentielles, Contentieux, Referes, InjonctionsDePayer, InstancesDePc];

    /// <summary>Le groupe de chaque type de numero de role de MJUD (PROC_MJUD.Designer.cs:271 ; NUMERO_METIER : JRORC et JRDD sont des roles
    /// du contentieux, sans demande MJUD depuis 2025 dans RIG_DEV).</summary>
    internal static readonly IReadOnlyDictionary<string, string> GroupeDuType = new Dictionary<string, string>(StringComparer.Ordinal)
    {
        ["JRJC"] = JugeCommissaire, ["JROP"] = OrdonnancesPresidentielles, ["JRCT"] = Contentieux, ["JRORC"] = Contentieux, ["JRDD"] = Contentieux,
        ["JRREF"] = Referes, ["JRIP"] = InjonctionsDePayer, ["JRPC"] = InstancesDePc,
    };

    /// <summary>Le groupe d'une instance par le type de son numero de role. Un type hors de MJUD -- une instance sans code affaire, liee a une
    /// PC et ouverte par sa fiche (EcrivainProceduresCollectives) -- va au contentieux, le groupe des instances au fond.</summary>
    internal static string GroupeDe(string? typeRole) => GroupeDuType.GetValueOrDefault((typeRole ?? "").Trim(), Contentieux);

    // ------------------------------------------------------------------ LES SECTIONS UTILES PAR METIER
    //
    // La fiche montre d'abord les sections dont le metier de l'instance se sert, et replie les autres sous « Autres étapes »
    // (FicheEcran.SectionsUtiles, web/src/ecrans/formes/FicheSommaire.tsx) ; aucune n'est retiree (plan-2e5c5f29, lot 2, 21/12/2026).
    // Regle : une section touchee par moins de 5 % des MJUD d'un type est repliee pour ce type ; « Instance », l'objet lui-meme, reste en tete.
    //
    // MESURE (RIG_DEV en lecture seule : sqlcmd -S SQL-DEV\DEV -d RIG_DEV -E -C, le 21/12/2026). Les demandes, leur instance et son type :
    //   SELECT d.DMND_ID_DMND id, d.DMND_NUM_DEMANDE num, CAST(d.DMND_DATE_CREATION AS date) du, CAST(d.DMND_DATE_VALIDATION AS date) au,
    //          d.DMND_FACTURE fact, i.INSTN_ID_INSTN instn, CAST(i.INSTN_DATE_ENROLEMENT AS date) enrol, ca.R_CODEAFFAIR_TYPE_NUM_ROLE typ INTO #m
    //   FROM DEMANDE d JOIN DOSSIER_DEMANDE j ON j.DSSDM_ID_DMND = d.DMND_ID_DMND AND j.DSSDM_CODE_SEQUENCEUR = '2J'
    //   JOIN INSTANCE i ON i.INSTN_ID_INSTN = TRY_CONVERT(int, j.DSSDM_VALEUR_SEQUENCEUR) JOIN CODE_AFFAIRE ca ON ca.R_CODEAFFAIR_VALEUR = i.INSTN_CODE_AFFAIRE
    //   WHERE d.DMND_CODE_PROSS = 'MJUD' AND d.DMND_ETAT_DEMANDE = 'V' AND d.DMND_DATE_VALIDATION >= '20250101'
    //   -- 15 935 des 15 964 demandes (les 29 autres : l'instance de leur dossier 2J n'existe plus) ; JRORC et JRDD : aucune.
    // Une demande TOUCHE une section quand (dossiers par DOSSIER_DEMANDE.DSSDM_ID_DMND, editions par DEMANDE_EDITION.DMNED_ID_DMND = id) :
    //   - Décision judiciaire : un dossier 2W, ou une DECISION_JUDICIAIRE creee sur l'instance pendant la demande (horloge, ci-dessous) ;
    //   - Événements : un dossier 2V, une edition de source EVT_PROC, ou un EVENEMENT_PROCEDURE cree pendant la demande ;
    //   - Facturation : fact = 1, ou une FACTURE de FACTU_NUM_DEMANDE = num ;
    //   - Courrier : une edition de source INSTANCE autre que la facture (DMNED_CODE_MAQUETTE FACT_3_IMP) et la lettre de reclamation ;
    //   - Réclamation ou refus : une edition MJUD_RECL% (et aucune MJUD en reclamation depuis 2025 : etats V 15 964, Q 76, X 28, I 2) ;
    //   - Tribunal digital : une ligne DEMAT_TRIBUNAL_DIGITAL_CREFO de la demande (DTDCREFO_ID_DMND = id) ;
    //   - Note sur l'instance : une NOTE_PROCEDURE de l'instance datee (NTPRC_DATE) entre du et au, ou creee pendant la demande ;
    //   - Parties, Appels d'affaire, Chef de demande, Calendrier de procédure (ETAPE_CALENDRIER), Réponse du défendeur : une ligne de
    //     l'instance creee pendant la demande ; pour Parties, aussi une ADRESSE_BASE neuve d'une partie (un changement d'adresse en insere une) ;
    //   - Coffre-fort : jamais, RIG v2 n'y ecrit rien (EtapesInstanceV2.CoffreFortAsync).
    // « Creee pendant la demande » : ces tables n'ont ni date de creation ni demande, et AUDIT ne suit que FACTURE, ENCAISSEMENT, VENTILATION
    // et ARTICLE_UTILISE. Une HORLOGE date chaque ligne par la plus recente date d'enrolement des instances des lignes d'id inferieur ou egal
    // de la meme table (les id croissent avec le temps, une instance est enrolee avant ses lignes) :
    //   SELECT t.<ID_INSTN> instn, CAST(MAX(a.ne) OVER (ORDER BY t.<ID> ROWS UNBOUNDED PRECEDING) AS date) h FROM <TABLE> t
    //   LEFT JOIN (SELECT INSTN_ID_INSTN instn, CASE WHEN INSTN_DATE_ENROLEMENT > GETDATE() THEN NULL ELSE INSTN_DATE_ENROLEMENT END ne FROM INSTANCE) a ON a.instn = t.<ID_INSTN>
    //   -- touchee : EXISTS (une ligne de l'instance de la demande, h BETWEEN du AND au AND h > enrol)
    // C'est une borne basse : des 1 161 evenements lies par 2V a ces MJUD, aucun n'a son horloge apres sa demande, 954 (82 %) le jour meme, 86
    // de 1 a 3 jours avant. « h > enrol » ecarte les lignes de l'enrolement. Controle en JC : les chefs touches sont des codes de dispositif
    // (30J0 dans 2 060 demandes, DAC 748, DEB 184, ABD 167, DEF2 164), crees le jour de la MJUD, seule demande de l'instance ce jour-la.
    // LIMITE : modifier une partie, un appel ou un chef deja la (hors adresse) ne laisse aucune trace datee ; ces parts sont des minimums.
    //
    // RESULTAT (% des MJUD du type ; « Instance » toujours montree, « Coffre-fort » 0) :
    //            n      Décision Événements Parties Appels Chefs Calendrier Réponses Notes Facturation Courrier Réclamation Tribunal
    //   JRJC   6 850      93,5      5,1      0,1     1,5   55,9     0,0       0,0     0,7      0,0       0,0       0,0        0,0
    //   JROP   4 171      57,2     16,6      0,3     1,8    0,0     0,0       0,0     8,2     54,1       0,0       0,0        0,0
    //   JRCT   2 774      10,6     42,3      2,8    19,2    2,5     0,1       0,0     0,3     12,4       6,8       0,0        0,0
    //   JRREF    942       9,6     74,1      1,5     7,6   26,6     0,0       0,0     0,3      1,6       2,2       0,0        0,0
    //   JRIP     916      41,8     35,3      0,0     0,0    0,8     0,0       0,0     0,0      0,1       2,5       0,0        0,0
    //   JRPC     282      14,2     50,4      1,8    20,6    8,2     0,4       0,0     0,0      7,4       9,9       0,0        0,0
    // Avec une fenetre large [du - 3 jours, au] (le retard de l'horloge), aucune section ne change de cote du seuil (la plus proche : Chef de
    // demande en JRCT, 4,0 %). Les editions portant une nature de document du tribunal digital (DMNED_TRIBUNAL_DIGITAL_NATURE_DOC) : 4,9 % en
    // JROP au plus, sous le seuil aussi. Les modeles les plus edites : JRJC 3801_ORDO_JC1_DR (3 786 demandes) et 3801_ORDO_JC1 (2 491), de
    // la decision ; JROP FACT_3_IMP (1 621, la facture) puis G38DCAORDRETDEP (944) et G38DBEORDRETNPAI (207), de la decision.
    // L'HYPOTHESE DU PLAN CORRIGEE : le juge-commissaire se sert du Chef de demande (55,9 %), pas de la Note (0,7 %) ; les ordonnances
    // presidentielles de la Note (8,2 %), pas du Courrier (0,0 % : leurs editions sont la decision et la facture) ; les injonctions de payer
    // ne touchent pas les Parties (0,0 %) ; le litige (contentieux, referes, PC) se sert des evenements, appels et decisions, peu des parties
    // (moins de 3,1 %).

    /// <summary>Le seuil : une section touchee par moins de 5 % des MJUD d'un type se replie pour ce type.</summary>
    internal const double SeuilUtile = 5.0;

    /// <summary>La part (%) des MJUD du groupe qui touche chaque section repliable, dans l'ordre du descripteur (la mesure ci-dessus) : le
    /// type mesure de chaque groupe -- JRCT pour « Contentieux », JRORC et JRDD n'ayant aucune demande.</summary>
    internal static readonly IReadOnlyDictionary<string, (string Section, double Part)[]> PartParSection =
        new Dictionary<string, (string, double)[]>(StringComparer.Ordinal)
        {
            [JugeCommissaire] = Parts(decision: 93.5, evenements: 5.1, parties: 0.1, appels: 1.5, chefs: 55.9, calendrier: 0.0, reponses: 0.0, notes: 0.7,
                                      facturation: 0.0, courrier: 0.0, reclamation: 0.0, tribunal: 0.0),
            [OrdonnancesPresidentielles] = Parts(decision: 57.2, evenements: 16.6, parties: 0.3, appels: 1.8, chefs: 0.0, calendrier: 0.0, reponses: 0.0,
                                                 notes: 8.2, facturation: 54.1, courrier: 0.0, reclamation: 0.0, tribunal: 0.0),
            [Contentieux] = Parts(decision: 10.6, evenements: 42.3, parties: 2.8, appels: 19.2, chefs: 2.5, calendrier: 0.1, reponses: 0.0, notes: 0.3,
                                  facturation: 12.4, courrier: 6.8, reclamation: 0.0, tribunal: 0.0),
            [Referes] = Parts(decision: 9.6, evenements: 74.1, parties: 1.5, appels: 7.6, chefs: 26.6, calendrier: 0.0, reponses: 0.0, notes: 0.3,
                              facturation: 1.6, courrier: 2.2, reclamation: 0.0, tribunal: 0.0),
            [InjonctionsDePayer] = Parts(decision: 41.8, evenements: 35.3, parties: 0.0, appels: 0.0, chefs: 0.8, calendrier: 0.0, reponses: 0.0, notes: 0.0,
                                         facturation: 0.1, courrier: 2.5, reclamation: 0.0, tribunal: 0.0),
            [InstancesDePc] = Parts(decision: 14.2, evenements: 50.4, parties: 1.8, appels: 20.6, chefs: 8.2, calendrier: 0.4, reponses: 0.0, notes: 0.0,
                                    facturation: 7.4, courrier: 9.9, reclamation: 0.0, tribunal: 0.0),
        };

    private static (string, double)[] Parts(double decision, double evenements, double parties, double appels, double chefs, double calendrier,
                                            double reponses, double notes, double facturation, double courrier, double reclamation, double tribunal) =>
    [
        (EtapesMjudV2.EtapeTribunalDigital, tribunal), (EtapesInstanceV2.SectionParties, parties), (EtapesInstanceV2.SectionAppels, appels),
        (EtapesInstanceV2.SectionDecision, decision), (EtapesInstanceV2.SectionChef, chefs), (EtapesInstanceV2.SectionCalendrier, calendrier),
        (SectionReponse, reponses), (EtapesInstanceV2.SectionEvenements, evenements), (FacturationV2.Etape, facturation),
        (EtapesInstanceV2.SectionCoffreFort, 0.0), (CourrierJudiciairePcV2.Section, courrier), (ReclamationRefusV2.Etape, reclamation), (SectionNote, notes),
    ];

    /// <summary>Les sections utiles d'une instance du <paramref name="groupe"/> (FicheEcran.SectionsUtiles) : « Instance », puis celles que
    /// <see cref="SeuilUtile"/> % au moins de ses MJUD touchent.</summary>
    internal static string[] SectionsUtilesDe(string groupe) =>
        [SectionInstance, .. PartParSection[groupe].Where(p => p.Part >= SeuilUtile).Select(p => p.Section)];

    /// <summary>Les criteres du descripteur cherches dans la base.</summary>
    internal const string CritereRole = "Numéro de rôle", CritereNom = "Nom courant";

    /// <summary>Les sections et champs de la fiche, aux titres et libelles du descripteur (ModifierAffaire.cs).</summary>
    internal const string SectionInstance = "Instance", SectionParties = "Parties", SectionAppels = "Appels d'affaire",
                          SectionDecision = "Décision et chef de demande", SectionEvenements = "Événements",
                          SectionNote = "Note sur l'instance", SectionReponse = "Réponse du défendeur";

    /// <summary>
    /// L'etape « Note sur l'instance » de MJUD (ETP_NOTE_INSTANCE, PROC_MJUD.Designer.cs:81-88 ; OPE_NOTE_INSTANCE : Date, Origine -- 100
    /// caracteres, OPE_NOTE_INSTANCE.Designer.cs:72-83 --, Texte) : la liste des notes, puis UNE note a ajouter (n° vide), modifier ou
    /// supprimer (son n°). Lot 16 du plan-0b5d53ce, 04/12/2026 : EcrivainInstanceJudiciaire.cs.
    /// </summary>
    internal const string ChampNotes = "Notes", ChampNumNote = "N° de la note", ChampDateNote = "Date de la note",
                          ChampOrigineNote = "Origine de la note", ChampTexteNote = "Texte de la note", ChampSupprimerNote = "Supprimer la note";
    internal static readonly string[] ChampsNote = [ChampNumNote, ChampDateNote, ChampOrigineNote, ChampTexteNote, ChampSupprimerNote];

    /// <summary>
    /// L'etape « Réponse du défendeur » de MJUD (ETP_REPONSE_DEFENDEUR, PROC_MJUD.Designer.cs:128-134 ; OPE_REPONSE_DEFENDEUR : Code --
    /// CODE_REPONSE -- et Arguments, obligatoires, OPE_REPONSE_DEFENDEUR.Designer.cs:72, :91) : la liste des reponses, puis UNE reponse a
    /// ajouter (n° vide), modifier ou supprimer (son n°). Lot 16 du plan-0b5d53ce, 04/12/2026.
    /// </summary>
    internal const string ChampReponses = "Réponses", ChampNumReponse = "N° de la réponse", ChampCodeReponse = "Code réponse",
                          ChampArguments = "Arguments", ChampSupprimerReponse = "Supprimer la réponse";
    internal static readonly string[] ChampsReponse = [ChampNumReponse, ChampCodeReponse, ChampArguments, ChampSupprimerReponse];

    /// <summary>Une note de l'instance (NOTE_PROCEDURE) ; son n° est son rang dans l'ordre NTPRC_NUM_ORDRE.</summary>
    internal sealed record NoteLue(int Id, DateTime? Date, string Origine, string Texte);

    /// <summary>Une reponse du defendeur (REPONSE_DEFENDEUR) ; son n° est son rang dans l'ordre de creation (RPNDF_ID_RPNDF,
    /// ReponseDefendeur.GetListReponseDefendeurByInstance, ReponseDefendeur.cs:92, sans ORDER BY : l'ordre de la cle).</summary>
    internal sealed record ReponseLue(int Id, string Code, string Arguments);

    /// <summary>Les notes de l'instance, dans l'ordre de RIG v2 (NoteProcedure.cs:152 : ORDER BY NTPRC_NUM_ORDRE) ; aucune si la base
    /// n'a pas la table.</summary>
    internal static async Task<IReadOnlyList<NoteLue>> NotesAsync(SqlConnection cn, SqlTransaction? tx, int id, CancellationToken ct)
    {
        var notes = new List<NoteLue>();
        if (!await TableAsync(cn, tx, "v2.NOTE_PROCEDURE", ct)) return notes;
        const string sql = """
            SELECT NTPRC_ID_NTPRC, NTPRC_DATE, NTPRC_ORIGINE_NOTE, NTPRC_TEXTE_NOTE FROM v2.NOTE_PROCEDURE
            WHERE NTPRC_ID_INSTN = @id ORDER BY NTPRC_NUM_ORDRE, NTPRC_ID_NTPRC
            """;
        LectureV2.ExigerLecture(sql);
        await using var cmd = new SqlCommand(sql, cn, tx);
        cmd.Parameters.AddWithValue("@id", id);
        await using var r = await cmd.ExecuteReaderAsync(ct);
        while (await r.ReadAsync(ct))
            notes.Add(new(r.GetInt32(0), FormeLigne.DateDe(r, "NTPRC_DATE"), FormeLigne.Texte(r, "NTPRC_ORIGINE_NOTE"), FormeLigne.Texte(r, "NTPRC_TEXTE_NOTE")));
        return notes;
    }

    /// <summary>Les reponses du defendeur de l'instance, dans l'ordre de leur cle ; aucune si la base n'a pas la table.</summary>
    internal static async Task<IReadOnlyList<ReponseLue>> ReponsesAsync(SqlConnection cn, SqlTransaction? tx, int id, CancellationToken ct)
    {
        var reponses = new List<ReponseLue>();
        if (!await TableAsync(cn, tx, "v2.REPONSE_DEFENDEUR", ct)) return reponses;
        const string sql = """
            SELECT RPNDF_ID_RPNDF, RPNDF_CODE_REPONSE, RPNDF_ARGUMENT_DEFENSE FROM v2.REPONSE_DEFENDEUR
            WHERE RPNDF_ID_INSTN = @id ORDER BY RPNDF_ID_RPNDF
            """;
        LectureV2.ExigerLecture(sql);
        await using var cmd = new SqlCommand(sql, cn, tx);
        cmd.Parameters.AddWithValue("@id", id);
        await using var r = await cmd.ExecuteReaderAsync(ct);
        while (await r.ReadAsync(ct))
            reponses.Add(new(r.GetInt32(0), FormeLigne.Texte(r, "RPNDF_CODE_REPONSE"), FormeLigne.Texte(r, "RPNDF_ARGUMENT_DEFENSE")));
        return reponses;
    }

    private static async Task<bool> TableAsync(SqlConnection cn, SqlTransaction? tx, string table, CancellationToken ct)
    {
        await using var cmd = new SqlCommand("SELECT OBJECT_ID(@t)", cn, tx);
        cmd.Parameters.AddWithValue("@t", table);
        return await cmd.ExecuteScalarAsync(ct) is not (null or DBNull);
    }

    internal const string ChampRole = "Numéro de rôle", ChampNom = "Nom courant", ChampCodeAffaire = "Code affaire",
                          ChampNature = "Nature affaire", ChampActe = "Acte de saisine", ChampDateActe = "Date de l'acte",
                          ChampSaisine = "Saisine tribunal", ChampEnrolement = "Enrôlement",
                          ChampDelivrance = "Délivrance de l'acte de saisine", ChampIpEuropeenne = "IP Européenne",
                          ChampNote = "Note sur l'affaire";

    /// <summary>
    /// Les champs de l'etape « Facturation » de MJUD (EtapeFacturation, type de facturation « MJUD », PROC_MJUD.cs:265), au mot pres du
    /// descripteur : ceux de FacturationV2 sans frais de refus ni de reclamation, et sans le mode -- RIG v2 n'ouvre cette etape que
    /// lance avec « Facturer=1 » (une surveillance : ULT_1BTMJUD.cs:40 ; un DCA : PROC_DCA.cs:2087), mode « Facturer » impose
    /// (SetModeFacturation("F", true), PROC_MJUD.cs:82-85). Vides, rien n'est facture (lot 16 du plan-0b5d53ce, 04/12/2026).
    /// </summary>
    internal static readonly string[] ChampsFacturation =
        [FacturationV2.ChampClient, FacturationV2.ChampExpedition, FacturationV2.ChampArticles, FacturationV2.ChampMode,
         FacturationV2.ChampMontant, FacturationV2.ChampTitre, FacturationV2.ChampBanque, FacturationV2.ChampPayeur, FacturationV2.ChampModeFacturation, FacturationV2.ChampImpressionFacture];

    public IReadOnlyCollection<string> Criteres { get; } = [CritereRole, CritereNom];

    // Les types de numero de role de MJUD (PROC_MJUD.Designer.cs:271).
    private const string TypesMjud = "('JROP', 'JRIP', 'JRCT', 'JRPC', 'JRREF', 'JRJC', 'JRORC', 'JRDD')";

    // Le rang du groupe d'une instance dans la requete, par la meme table (GroupeDuType) : la partition du plafond par groupe.
    private static readonly string RangGroupe = "CASE ca.R_CODEAFFAIR_TYPE_NUM_ROLE "
        + string.Concat(GroupeDuType.Select(g => $"WHEN '{g.Key}' THEN {Array.IndexOf(Groupes, g.Value)} "))
        + $"ELSE {Array.IndexOf(Groupes, Contentieux)} END";

    // Les instances retenues d'abord (le rang dans leur groupe et le total du groupe), puis, pour elles seules, le verrou
    // (VerrouDemandeV2, Demande.cs:1290-1297) et la modification deja faite, ligne par ligne.
    private static readonly string Requete = $$"""
        SELECT i.INSTN_ID_INSTN, i.INSTN_NUM_ROLE, i.INSTN_NOM_COURANT, i.INSTN_DATE_ENROLEMENT,
               l.R_CODEAFFAIR_TYPE_NUM_ROLE, na.R_NATUREAFFA_LIBELLE_ECRAN, v.DMND_NUM_DEMANDE AS Verrou,
               CASE WHEN EXISTS (SELECT 1 FROM v2.DEMANDE AS d JOIN v2.DOSSIER_DEMANDE AS dd ON dd.DSSDM_ID_DMND = d.DMND_ID_DMND
                                 WHERE dd.DSSDM_CODE_SEQUENCEUR = '{{VerrouDemandeV2.SequenceurInstance}}'
                                   AND dd.DSSDM_VALEUR_SEQUENCEUR = CONVERT(varchar(100), i.INSTN_ID_INSTN)
                                   AND d.DMND_CODE_PROSS IN ('MJUD', 'MODIPR', 'MJUD_TRIDIG') AND d.DMND_ETAT_DEMANDE = 'V')
                      OR EXISTS (SELECT 1 FROM soc.Journal AS j
                                 WHERE j.Ecran = @ecran AND j.Verbe = 'a modifie' AND j.IdObjet = CONVERT(varchar(40), i.INSTN_ID_INSTN))
                    THEN 1 ELSE 0 END AS Modifiee,
               l.TotalGroupe
        FROM (SELECT i.INSTN_ID_INSTN, ca.R_CODEAFFAIR_TYPE_NUM_ROLE,
                     ROW_NUMBER() OVER (PARTITION BY {{RangGroupe}} ORDER BY i.INSTN_NUM_ROLE DESC, i.INSTN_ID_INSTN DESC) AS Rang,
                     COUNT(*) OVER (PARTITION BY {{RangGroupe}}) AS TotalGroupe
              FROM v2.INSTANCE AS i
              JOIN v2.CODE_AFFAIRE AS ca ON ca.R_CODEAFFAIR_VALEUR = i.INSTN_CODE_AFFAIRE
              WHERE ca.R_CODEAFFAIR_TYPE_NUM_ROLE IN {{TypesMjud}} /*recherche*/) AS l
        JOIN v2.INSTANCE AS i ON i.INSTN_ID_INSTN = l.INSTN_ID_INSTN
        LEFT JOIN v2.NATURE_AFFAIRE AS na ON na.R_NATUREAFFA_VALEUR = i.INSTN_NATURE_AFFAIRE
        OUTER APPLY (SELECT TOP (1) d.DMND_NUM_DEMANDE FROM v2.DEMANDE AS d
                     JOIN v2.DOSSIER_DEMANDE AS dd ON dd.DSSDM_ID_DMND = d.DMND_ID_DMND
                     WHERE dd.DSSDM_CODE_SEQUENCEUR = '{{VerrouDemandeV2.SequenceurInstance}}'
                       AND dd.DSSDM_VALEUR_SEQUENCEUR = CONVERT(varchar(100), i.INSTN_ID_INSTN)
                       AND (d.DMND_EN_COURS = 1 OR d.DMND_ETAT_DEMANDE IN ('W', 'I', 'N'))
                     ORDER BY d.DMND_ID_DMND) AS v
        WHERE l.Rang <= @plafond
        ORDER BY i.INSTN_NUM_ROLE DESC, i.INSTN_ID_INSTN DESC
        """;

    public Task<LignesLues> LireAsync(SqlConnection baseGreffe, DateTime aujourdhui, int plafond, CancellationToken ct)
        => LireParGroupeAsync(baseGreffe, Requete.Replace("/*recherche*/", ""), ct,
            new SqlParameter("@plafond", plafond), new SqlParameter("@ecran", EcrivainInstanceJudiciaire.NomEcran));

    /// <summary>Les lignes et le total de CHAQUE groupe (LignesLues.TotalParGroupe) ; Total en est la somme.</summary>
    private static async Task<LignesLues> LireParGroupeAsync(SqlConnection baseGreffe, string sql, CancellationToken ct, params SqlParameter[] parametres)
    {
        var lignes = new List<LigneLue>();
        var totaux = new Dictionary<string, int>(StringComparer.Ordinal);
        await using var r = await LectureV2.LireAsync(baseGreffe, sql, ct, parametres);
        while (await r.ReadAsync(ct))
        {
            var ligne = Ligne(r);
            totaux[ligne.Groupe] = Convert.ToInt32(r["TotalGroupe"], CultureInfo.InvariantCulture);
            lignes.Add(ligne);
        }
        return new LignesLues(lignes, totaux.Values.Sum()) { TotalParGroupe = totaux };
    }

    public Task<LignesLues> ChercherAsync(SqlConnection baseGreffe, RechercheEcran recherche, DateTime aujourdhui, int plafond, CancellationToken ct)
    {
        var parametres = new List<SqlParameter> { new("@plafond", plafond), new("@ecran", EcrivainInstanceJudiciaire.NomEcran) };
        var filtres = new List<string>();
        // Le numero de role sans ses blancs (FormateNumRole) ; le nom courant tel quel. LIKE sans casse (collation du greffe).
        string Role(string v) => FormeLigne.Contient(v.Replace(" ", "", StringComparison.Ordinal));
        if (!string.IsNullOrWhiteSpace(recherche.Texte))
        {
            filtres.Add("(i.INSTN_NUM_ROLE LIKE @texteRole OR i.INSTN_NOM_COURANT LIKE @texteNom)");
            parametres.Add(new SqlParameter("@texteRole", Role(recherche.Texte)));
            parametres.Add(new SqlParameter("@texteNom", FormeLigne.Contient(recherche.Texte)));
        }
        if (recherche.Critere(CritereRole) is { } role)
        {
            filtres.Add("i.INSTN_NUM_ROLE LIKE @role");
            parametres.Add(new SqlParameter("@role", Role(role)));
        }
        if (recherche.Critere(CritereNom) is { } nom)
        {
            filtres.Add("i.INSTN_NOM_COURANT LIKE @nom");
            parametres.Add(new SqlParameter("@nom", FormeLigne.Contient(nom)));
        }
        var sql = Requete.Replace("/*recherche*/", filtres.Count == 0 ? "" : " AND " + string.Join(" AND ", filtres));
        return LireParGroupeAsync(baseGreffe, sql, ct, [.. parametres]);
    }

    private static LigneLue Ligne(SqlDataReader r)
    {
        var role = FormeLigne.Texte(r, "INSTN_NUM_ROLE");
        var nomCourant = FormeLigne.Texte(r, "INSTN_NOM_COURANT");
        var verrou = FormeLigne.Texte(r, "Verrou");
        var modifiee = Convert.ToInt32(r["Modifiee"], CultureInfo.InvariantCulture) == 1;
        var etat = verrou.Length > 0 ? "EnAttente" : modifiee ? "Validee" : "AFaire";
        var enrolement = FormeLigne.DateDe(r, "INSTN_DATE_ENROLEMENT");
        var precisions = FormeLigne.Joindre(
            role.Length > 0 ? $"Rôle {role}" : null,
            FormeLigne.Texte(r, "R_NATUREAFFA_LIBELLE_ECRAN"),
            enrolement is null ? null : $"enrôlée le {FormeLigne.Date(enrolement)}",
            verrou.Length > 0 ? $"bloquée par la demande {verrou}" : null);
        var groupe = GroupeDe(FormeLigne.Texte(r, "R_CODEAFFAIR_TYPE_NUM_ROLE"));
        var nom = nomCourant.Length > 0 ? nomCourant : $"Instance n° {(role.Length > 0 ? role : FormeLigne.Texte(r, "INSTN_ID_INSTN"))}";
        return new LigneLue(nom, precisions, groupe, etat, []) { Id = FormeLigne.Texte(r, "INSTN_ID_INSTN") };
    }

    // ------------------------------------------------------------------ LA FICHE

    /// <summary>L'instance et ce que l'ecrivain doit savoir d'elle : ses valeurs et ce qui s'y modifie.</summary>
    internal sealed record InstanceLue(int Id, string Role, string NomCourant, string TypeInstance, string CodeAffaire, string Nature,
                                       string Acte, bool Assignation, DateTime? DateActe, DateTime? Saisine, DateTime? Enrolement,
                                       string Delivrance, bool IpEuropeenne, string? Note, int NbAppels, DateTime? DateActeDefendeurs)
    {
        /// <summary>Le type du numero de role (CODE_AFFAIRE.R_CODEAFFAIR_TYPE_NUM_ROLE) : le metier de l'instance (<see cref="GroupeDe"/>).</summary>
        public string TypeRole { get; init; } = "";

        /// <summary>
        /// Les champs que la V2 laisse saisir sur CETTE instance en modification (OPE_INSTANCE.MAJControleSuivantLesCas) :
        ///   - Saisine tribunal : toujours (Designer :180, obligatoire) ;
        ///   - Date de l'acte : si l'acte de saisine n'est pas une assignation (ultDateActe.Visible =
        ///     instance.bDateActeASaisirInInstance, OPE_INSTANCE.cs:1704 ; Instance.cs:3343-3346 ; Assignation = ISO « 01 »,
        ///     CODE_ACTE_PROCE.cs:39-43) ;
        ///   - Note sur l'affaire : types 07, 09, JC et 08 (OPE_INSTANCE.cs:1717, :1741) ; type RP si une note existe deja ou si
        ///     l'instance a un appel d'affaire (:1707-1708 ; les deux autres conditions, IsOPdePC et le code affaire INJDCA ou
        ///     INJRBE, ne sont pas reprises : la note n'y est pas modifiable dans la V3) ;
        ///   - IP Européenne : type IP (chkIPEuropeenne.Visible = true, :1746).
        /// Jamais modifiables en modification : code affaire, nature, acte de saisine (MetierReadOnly, :1681-1685), enrolement
        /// (DateEnrolement.MetierReadOnly, OPE_INSTANCE.Designer.cs:147), delivrance (non reprise : elle suit l'acte).
        /// </summary>
        public IReadOnlySet<string> Modifiables
        {
            get
            {
                var m = new HashSet<string>(StringComparer.Ordinal) { ChampSaisine };
                if (!Assignation) m.Add(ChampDateActe);
                if (TypeInstance is "07" or "09" or "JC" or "08" || (TypeInstance == "RP" && (Note is not null || NbAppels > 0))) m.Add(ChampNote);
                if (TypeInstance == "IP") m.Add(ChampIpEuropeenne);
                return m;
            }
        }

        /// <summary>Le code affaire seul (la fiche le lit « code · libellé »).</summary>
        public string CodeAffaireBrut => CodeAffaire.Split(" · ", 2)[0].Trim();

        /// <summary>La date de l'acte que la V2 controle : celle des defendeurs pour une assignation (la plus ancienne de leurs
        /// actes, Instance.GetDateActeAssignation, Instance.cs:3878-3890), sinon celle de l'instance (OPE_INSTANCE.cs:1326-1331).</summary>
        public DateTime? DateActeControlee(DateTime? dateActe) => Assignation ? DateActeDefendeurs : dateActe;
    }

    /// <summary>L'instance <paramref name="id"/>, lue sur <paramref name="cn"/> (dans la transaction d'un geste si
    /// <paramref name="tx"/>, verrouillee en ecriture jusqu'a sa fin) ; null si elle n'existe pas ou n'est pas de MJUD.</summary>
    internal static async Task<InstanceLue?> LireInstanceAsync(SqlConnection cn, SqlTransaction? tx, int id, CancellationToken ct)
    {
        var sql = $"""
            SELECT i.INSTN_ID_INSTN, i.INSTN_NUM_ROLE, i.INSTN_NOM_COURANT, i.INSTN_TYPE_INSTANCE, i.INSTN_CODE_AFFAIRE,
                   ca.R_CODEAFFAIR_LIBELLE_ECRAN, ca.R_CODEAFFAIR_TYPE_NUM_ROLE, na.R_NATUREAFFA_LIBELLE_ECRAN, ac.R_CODEACTEPR_LIBELLE_ECRAN, ac.R_CODEACTEPR_ISO,
                   i.INSTN_DATE_ACTE, i.INSTN_DATE_SAISINE_GREFFE, i.INSTN_DATE_ENROLEMENT, dl.R_DELIVRANCE_LIBELLE_ECRAN,
                   i.INSTN_IP_EUROPEENNE, i.INSTN_NOTE_AUDIENCE,
                   (SELECT COUNT(*) FROM pcol.AppelAffaire AS a WHERE a.IdInstance = i.INSTN_ID_INSTN) AS NbAppels,
                   (SELECT MIN(p.PRT_DATE_ACTE) FROM v2.PARTIE AS p WHERE p.PRT_ID_INSTN = i.INSTN_ID_INSTN AND p.PRT_QUALIF_PARTIE LIKE 'F%') AS ActeDefendeurs
            FROM v2.INSTANCE AS i {(tx is null ? "" : "WITH (UPDLOCK, HOLDLOCK)")}
            JOIN v2.CODE_AFFAIRE AS ca ON ca.R_CODEAFFAIR_VALEUR = i.INSTN_CODE_AFFAIRE
            LEFT JOIN v2.NATURE_AFFAIRE AS na ON na.R_NATUREAFFA_VALEUR = i.INSTN_NATURE_AFFAIRE
            LEFT JOIN v2.CODE_ACTE_PROCE AS ac ON ac.R_CODEACTEPR_VALEUR = i.INSTN_CODE_ACTE_PROCE
            LEFT JOIN v2.DELIVRANCE AS dl ON dl.R_DELIVRANCE_VALEUR = i.INSTN_DELIVRANCE
            WHERE i.INSTN_ID_INSTN = @id AND ca.R_CODEAFFAIR_TYPE_NUM_ROLE IN {TypesMjud}
            """;
        LectureV2.ExigerLecture(sql);
        await using var cmd = new SqlCommand(sql, cn, tx);
        cmd.Parameters.AddWithValue("@id", id);
        await using var r = await cmd.ExecuteReaderAsync(ct);
        if (!await r.ReadAsync(ct)) return null;
        var iso = FormeLigne.Texte(r, "R_CODEACTEPR_ISO");
        return new InstanceLue(
            id, FormeLigne.Texte(r, "INSTN_NUM_ROLE"), FormeLigne.Texte(r, "INSTN_NOM_COURANT"), FormeLigne.Texte(r, "INSTN_TYPE_INSTANCE"),
            FormeLigne.Joindre(FormeLigne.Texte(r, "INSTN_CODE_AFFAIRE"), FormeLigne.Texte(r, "R_CODEAFFAIR_LIBELLE_ECRAN")),
            FormeLigne.Texte(r, "R_NATUREAFFA_LIBELLE_ECRAN"), FormeLigne.Texte(r, "R_CODEACTEPR_LIBELLE_ECRAN"),
            Assignation: iso == "01",
            FormeLigne.DateDe(r, "INSTN_DATE_ACTE"), FormeLigne.DateDe(r, "INSTN_DATE_SAISINE_GREFFE"), FormeLigne.DateDe(r, "INSTN_DATE_ENROLEMENT"),
            FormeLigne.Texte(r, "R_DELIVRANCE_LIBELLE_ECRAN"), r["INSTN_IP_EUROPEENNE"] is true,
            r["INSTN_NOTE_AUDIENCE"] is string note ? note : null,
            Convert.ToInt32(r["NbAppels"], CultureInfo.InvariantCulture), FormeLigne.DateDe(r, "ActeDefendeurs"))
        {
            TypeRole = FormeLigne.Texte(r, "R_CODEAFFAIR_TYPE_NUM_ROLE"),
        };
    }

    /// <summary>D'ou l'agent a ouvert la fiche : sa procedure (la demande sera MPC), vide depuis la liste des instances.</summary>
    internal const string ChampOuverteDepuis = "Ouverte depuis la procédure";

    private static async Task<string> ProcedureDeAsync(SqlConnection cn, int instance, CancellationToken ct)
    {
        const string sql = """
            SELECT COALESCE(p.PRCLL_NUM_PC, r.PREVE_NUM_PRV, '') FROM v2.INSTANCE AS i LEFT JOIN v2.PROCEDURE_COLLECTIVE AS p ON p.PRCLL_ID_PRCLL = i.INSTN_ID_PRCLL
            LEFT JOIN v2.PREVENTION AS r ON r.PREVE_ID_PREVE = i.INSTN_ID_PREVE WHERE i.INSTN_ID_INSTN = @i
            """;
        LectureV2.ExigerLecture(sql);
        await using var cmd = new SqlCommand(sql, cn);
        cmd.Parameters.AddWithValue("@i", instance);
        return await cmd.ExecuteScalarAsync(ct) is string { Length: > 0 } numero ? $"{numero.Trim()} : cette modification s'enregistre au nom de la procédure" : "";
    }

    public async Task<FicheEcran?> LireFicheAsync(SqlConnection baseGreffe, string id, DateTime maintenant, CancellationToken ct)
    {
        // « 491548@MPC » : l'instance ouverte depuis sa procedure ; sa demande sera celle de la procedure (EcrivainInstanceJudiciaire.MarqueProcedure).
        if (!EcrivainInstanceJudiciaire.DeLaProcedure(id, out var n, out var parProcedure)) return null;
        if (await LireInstanceAsync(baseGreffe, null, n, ct) is not { } i) return null;
        var verrou = await VerrouDemandeV2.MotifAsync(baseGreffe, null, "Instance", VerrouDemandeV2.SequenceurInstance, n.ToString(CultureInfo.InvariantCulture), ct);
        // La demande MJUD reclamee de l'instance la verrouille (RIG v2) ; seule l'etape « Réclamation ou refus » reste saisissable, pour la
        // reprendre (lot 42 du plan-0b5d53ce, EtapesMjudV2).
        var reprise = verrou is null ? null : await EtapesMjudV2.DemandeReclameeAsync(baseGreffe, null, n, ct);
        var modifiables = verrou is null ? i.Modifiables : new HashSet<string>();
        var mjud = (await EtapesMjudV2.InstanceAsync(baseGreffe, null, n, ct))!;
        ChampFiche Champ(string libelle, string valeur) => new(libelle, valeur) { Modifiable = modifiables.Contains(libelle) };

        var instance = new SectionFiche(SectionInstance,
        [
            Champ(ChampRole, i.Role), Champ(ChampNom, i.NomCourant), Champ(ChampCodeAffaire, i.CodeAffaire), Champ(ChampNature, i.Nature),
            Champ(ChampActe, i.Acte), Champ(ChampDateActe, FormeLigne.DateFiche(i.DateActe)), Champ(ChampSaisine, FormeLigne.DateFiche(i.Saisine)),
            Champ(ChampEnrolement, FormeLigne.DateFiche(i.Enrolement)), Champ(ChampDelivrance, i.Delivrance),
            Champ(ChampIpEuropeenne, FormeLigne.Case(i.IpEuropeenne)), Champ(ChampNote, i.Note ?? ""),
            new(ChampOuverteDepuis, parProcedure ? await ProcedureDeAsync(baseGreffe, n, ct) : ""),
        ]);
        // Les six sous-listes saisissables (lot 42 du plan-0b5d53ce) : EtapesInstanceV2.SectionsAsync.
        var etapes = await EtapesInstanceV2.SectionsAsync(baseGreffe, new EtapesInstanceV2.Cible(n, i.Role, i.TypeInstance, i.CodeAffaireBrut, Xaff: false),
                                                          maintenant, verrou is null, ct);
        return new FicheEcran(Procedure, id, i.NomCourant.Length > 0 ? i.NomCourant : $"Instance n° {i.Role}",
            // L'etape « Tribunal digital » (lot 60 du plan-0b5d53ce ; ETP_TRIBUNAL_DIGITAL) : les formalites de l'instance et la reponse.
            [instance, await EtapesMjudV2.SectionTribunalAsync(baseGreffe, mjud, verrou is null, ct), .. etapes,
             await EtapesInstanceV2.CoffreFortAsync(baseGreffe, i.Role, ct),
             new SectionFiche(SectionNote,
             [
                 new(ChampNotes, "")
                 {
                     Colonnes = ["N°", "Date", "Origine", "Texte"],
                     Lignes = [.. (await NotesAsync(baseGreffe, null, n, ct)).Select((x, k) => new[]
                         { (k + 1).ToString(CultureInfo.InvariantCulture), FormeLigne.Date(x.Date), x.Origine, x.Texte })],
                 },
                 .. ChampsSaisis(ChampsNote, ChampSupprimerNote, verrou is null),
             ]),
             new SectionFiche(SectionReponse,
             [
                 new(ChampReponses, "")
                 {
                     Colonnes = ["N°", "Code", "Arguments"],
                     Lignes = [.. (await ReponsesAsync(baseGreffe, null, n, ct)).Select((x, k) => new[]
                         { (k + 1).ToString(CultureInfo.InvariantCulture), x.Code, x.Arguments })],
                 },
                 .. ChampsSaisis(ChampsReponse, ChampSupprimerReponse, verrou is null),
             ]),
             new SectionFiche(FacturationV2.Etape, [.. ChampsFacturation.Select(c => new ChampFiche(c, "") { Modifiable = verrou is null })]),
             // Le courrier divers (lot 42 ; ETP_COURRIER_RECLAMATION) : les modeles proposes pour l'instance, le courrier et son destinataire.
             new SectionFiche(CourrierJudiciairePcV2.Section,
             [
                 new(CourrierJudiciairePcV2.ChampModeles, "") { Colonnes = ["Code", "Courrier", "Destinataire"], Lignes = await EtapesMjudV2.LignesModelesAsync(baseGreffe, mjud, ct) },
                 .. new[] { CourrierJudiciairePcV2.ChampCourrier, CourrierJudiciairePcV2.ChampDestinataire, CourrierJudiciairePcV2.ChampDesignationAutre,
                            CourrierJudiciairePcV2.ChampAdresseAutre, CourrierJudiciairePcV2.ChampCourrielAutre, CourrierJudiciairePcV2.ChampAutresCourriers }
                     .Select(c => new ChampFiche(c, "") { Modifiable = verrou is null }),
                 new(PiecesAffaireV2.ChampPieces, "") { Colonnes = ["N°", "Pièce", "Nature", "Reçue le"], Lignes = await PiecesAffaireV2.LignesAsync(baseGreffe, await PiecesAffaireV2.DeLInstanceAsync(baseGreffe, null, n, ct), ct) },
                 new(PiecesAffaireV2.ChampAEnvoyer, "") { Modifiable = verrou is null },
             ]),
             // La reclamation (lot 42 ; ETP_RECLAM_REFUS) : « Réclamer » et son motif ; la date de reception pour reprendre la demande reclamee.
             new SectionFiche(ReclamationRefusV2.Etape,
             [
                 new(EtapesMjudV2.ChampDemandeReclamee, reprise is null ? "" : $"{verrou} — saisissez la date de réception de la réponse pour la valider, ou réclamez à nouveau"),
                 .. new[] { ReclamationRefusV2.ChampDecision, ReclamationRefusV2.ChampCodeMotif, ReclamationRefusV2.ChampMotif,
                            ReclamationRefusV2.ChampMontantManquant, ReclamationRefusV2.ChampDateReception }
                     .Select(c => new ChampFiche(c, "") { Modifiable = verrou is null || reprise is not null }),
                 new(EtapesMjudV2.ChampRecommande, FormeLigne.Case(false)) { Modifiable = verrou is null || reprise is not null },
             ])])
        {
            LectureSeule = verrou is not null && reprise is null,
            Motif = verrou,
            // Le metier de l'instance montre ses sections d'abord, les autres se replient (LES SECTIONS UTILES PAR METIER, plus haut). Une
            // demande reclamee a reprendre ne se reprend que dans « Réclamation ou refus », seule section saisissable : elle reste montree.
            SectionsUtiles = reprise is null ? SectionsUtilesDe(GroupeDe(i.TypeRole)) : [.. SectionsUtilesDe(GroupeDe(i.TypeRole)), ReclamationRefusV2.Etape],
        };
    }

    /// <summary>Les champs d'une note ou d'une reponse a saisir, vides ; la case « Supprimer » lue « non » (la fiche n'envoie que ce qui
    /// change).</summary>
    private static IEnumerable<ChampFiche> ChampsSaisis(string[] champs, string caseSupprimer, bool modifiable) =>
        champs.Select(c => new ChampFiche(c, c == caseSupprimer ? FormeLigne.Case(false) : "") { Modifiable = modifiable });

    /// <summary>Les lignes d'une sous-liste (Tableau) : une requete, une cellule par colonne.</summary>
    private static async Task<string[][]> LignesAsync(SqlConnection cn, string sql, int id, Func<SqlDataReader, string[]> ligne, CancellationToken ct)
    {
        var lignes = new List<string[]>();
        await using var r = await LectureV2.LireAsync(cn, sql, ct, new SqlParameter("@id", id));
        while (await r.ReadAsync(ct)) lignes.Add(ligne(r));
        return [.. lignes];
    }

    // PARTIES : demandeurs PRT_QUALIF_PARTIE 'D%', defendeurs 'F%', intervenants 'I%', par PRT_NUM_ORDRE ; la designation comme
    // la recherche V2 l'ecrit : civilite (sauf PM et ND) puis designation (FormRechercheInstance.cs:318-333).
    private static readonly string[] ColonnesParties = ["Désignation", "SIREN", "Présentation"];

    internal static async Task<SectionFiche> PartiesAsync(SqlConnection cn, int id, CancellationToken ct)
    {
        var toutes = await LignesAsync(cn, """
            SELECT LEFT(p.PRT_QUALIF_PARTIE, 1) AS Qualite, p.PRT_CIVILITE, p.PRT_DESIGNATION, p.PRT_NOM, p.PRT_SIREN, p.PRT_MODE_PRESENTATION
            FROM v2.PARTIE AS p WHERE p.PRT_ID_INSTN = @id ORDER BY p.PRT_NUM_ORDRE, p.PRT_ID_PRT
            """, id, r =>
        {
            var civilite = FormeLigne.Texte(r, "PRT_CIVILITE");
            var designation = FormeLigne.Texte(r, "PRT_DESIGNATION") is { Length: > 0 } d ? d : FormeLigne.Texte(r, "PRT_NOM");
            var nom = civilite is "" or "PM" or "ND" ? designation : $"{civilite} {designation}";
            return [FormeLigne.Texte(r, "Qualite"), nom, FormeLigne.Siren(FormeLigne.Texte(r, "PRT_SIREN")), FormeLigne.Texte(r, "PRT_MODE_PRESENTATION")];
        }, ct);
        ChampFiche Liste(string libelle, string qualite) => new(libelle, "")
        {
            Colonnes = ColonnesParties,
            Lignes = [.. toutes.Where(l => l[0] == qualite).Select(l => l[1..])],
        };
        return new SectionFiche(SectionParties, [Liste("Demandeurs", "D"), Liste("Défendeurs", "F"), Liste("Intervenants", "I")]);
    }

    // DECISIONS : la date rendue, sinon prevue, et le type avec son libelle (FormRechercheInstance.cs:336-337), par ordre.
    internal static async Task<SectionFiche> DecisionsAsync(SqlConnection cn, int id, CancellationToken ct)
        => new(SectionDecision,
        [
            new("Décisions judiciaires", "")
            {
                Colonnes = ["Date", "Type de décision"],
                Lignes = await LignesAsync(cn, """
                    SELECT ISNULL(d.DCJDC_DATE, d.DCJDC_DATE_PREVUE) AS Quand, d.DCJDC_TYPE_DECISION, t.R_TYPEDECISI_LIBELLE_ECRAN
                    FROM v2.DECISION_JUDICIAIRE AS d LEFT JOIN v2.TYPE_DECISION AS t ON t.R_TYPEDECISI_VALEUR = d.DCJDC_TYPE_DECISION
                    WHERE d.DCJDC_ID_INSTN = @id ORDER BY d.DCJDC_NUM_ORDRE, d.DCJDC_ID_DCJDC
                    """, id, r => [FormeLigne.Date(FormeLigne.DateDe(r, "Quand")),
                                   FormeLigne.Joindre(FormeLigne.Texte(r, "DCJDC_TYPE_DECISION"), FormeLigne.Texte(r, "R_TYPEDECISI_LIBELLE_ECRAN"))], ct),
            },
        ]);

    // EVENEMENTS : survenus (EVNPR_SURVENU = 1) ; futurs ET expires ensemble (survenu 0, PROC_MJUD.cs:259-260), par
    // EVNPR_NUM_ORDRE (Instance.cs:513-538) ; la date, l'evenement et son libelle (CODE_EVE_PRO).
    internal static async Task<SectionFiche> EvenementsAsync(SqlConnection cn, int id, CancellationToken ct)
    {
        var tous = await LignesAsync(cn, """
            SELECT e.EVNPR_SURVENU, e.EVNPR_DELAI_EXPIRE, e.EVNPR_DATE, e.EVNPR_CODE_EVE_PRO, c.R_CODEEVEPRO_LIBELLE_ECRAN
            FROM v2.EVENEMENT_PROCEDURE AS e LEFT JOIN v2.CODE_EVE_PRO AS c ON c.R_CODEEVEPRO_VALEUR = e.EVNPR_CODE_EVE_PRO
            WHERE e.EVNPR_ID_INSTN = @id ORDER BY e.EVNPR_NUM_ORDRE, e.EVNPR_ID_EVNPR
            """, id, r => [r["EVNPR_SURVENU"] is true ? "1" : "0", r["EVNPR_DELAI_EXPIRE"] is true ? "expiré" : "",
                           FormeLigne.Date(FormeLigne.DateDe(r, "EVNPR_DATE")),
                           FormeLigne.Joindre(FormeLigne.Texte(r, "EVNPR_CODE_EVE_PRO"), FormeLigne.Texte(r, "R_CODEEVEPRO_LIBELLE_ECRAN"))], ct);
        return new SectionFiche(SectionEvenements,
        [
            new("Événements survenus", "") { Colonnes = ["Date", "Événement"], Lignes = [.. tous.Where(e => e[0] == "1").Select(e => new[] { e[2], e[3] })] },
            new("Événements futurs", "") { Colonnes = ["Date", "Événement", "Délai"], Lignes = [.. tous.Where(e => e[0] == "0").Select(e => new[] { e[2], e[3], e[1] })] },
        ]);
    }
}
