using System.Globalization;
using Microsoft.Data.SqlClient;
using RigV3.Contrats.EcransGeneres;
using RigV3.Serveur.Socle.Greffes;

namespace RigV3.Serveur.Socle.EcransGeneres;

/// <summary>
/// « Procédure collective » (PROC_MPC) : les procedures collectives et
/// les preventions du greffe, une recherche par numero, instance liee et debiteur, et la FICHE (en lecture) d'une PC ou d'une
/// prevention. Mode d'emploi : LecteurEcran.cs. Plan « RIG v3 100 % fonctionnel », lot 3, 26/11/2026.
///
/// SOURCE (ancien RIG) : PROC_MPC (D:\RigApplication\Source\RIG\DLL\Processus\PROC_MPC, fiche proc_mpc.md) modifie une PC
/// (mode MPC) ou une prevention (mode MODPR, FORM_MODPR).
///
/// FILTRE DE LA LISTE : ce que la recherche de MPC propose, ses deux modes reunis : « Instance=*;ProcedureCollective=* »
/// (PROC_MPC.Designer.cs:453) et « Instance=JRPR, JRMC;Prevention=* » (PROC_MPC.cs:74) -- toutes les PC et toutes les
/// preventions (une instance choisie mene a sa PC ou a sa prevention, PROC_MPC.cs:145-151 : la ligne est la PC ou la
/// prevention). ORDRE : PC puis preventions, numero decroissant.
///
/// GROUPES (descripteur) : « Procédure collective (PC) » / « Prévention (PRV) ».
///
/// REGLE D'ETAT :
///   - « Verrouillée » (EnAttente) : une autre demande tient la PC (sequenceur 2P, ProcedureCollective.cs:23) ou la prevention
///     (2R, Prevention.cs:23) -- le verrou que MPC pose a la selection (PROC_MPC.cs:141-151), lu par VerrouDemandeV2 ;
///   - « Modifiée » (Validee) : une demande MPC ou MODPR validee (V) sur la PC ou la prevention (DOSSIER_DEMANDE 2P / 2R), ou
///     un geste « a modifie » de cet ecran au journal des gestes de la V3 (soc.Journal, IdObjet = l'Id de la ligne) ;
///   - « À modifier » (AFaire) sinon. « En cours » : la demande en cours EST le verrou. « Notification refusée » (une
///     notification dematerialisee refusee, PROC_MPC.cs DoValider) n'a pas de ligne : la V3 ne lit pas DEMAT_NOTIF ici.
///
/// RECHERCHE (IRechercheEcran) : « Numéro de PC ou de prévention » (PRCLL_NUM_PC / PREVE_NUM_PRV), « Instance liée » (le numero
/// de role d'une instance rattachee, INSTN_ID_PRCLL / INSTN_ID_PREVE), « Débiteur » (le nom de l'affaire, PRCLL_NOM_AFFAIRE /
/// PREVE_NOM_AFFAIRE) ; le champ de recherche cherche le numero OU le nom.
///
/// FICHE (IFicheEcran) : Entité judiciaire (numero, instance liee), Procédure (dates cles, date d'ouverture, date de cessation
/// des paiements, mode) et Facturation (les champs de l'etape de RIG v2, lot 30). Lecture seule, motif a l'appui : tenue par une
/// autre demande (RIG v2 n'entre pas en saisie, PROC_MPC.cs:141-151 ; message OPE_SELECT_ENTITE_JUDICIAIRE.cs:122). Une PC FACTUREE
/// (ProcedureLue.Facturable) s'ouvre en saisie : son etape Facturation se remplit (articles, client au compte de la PC).
/// Lot 48 du plan-0b5d53ce (10/12/2026) : les sections « Dirigeants » (DirigeantsPcV2), « Instances liées » (la ligne cochee ouvre l'instance dans
/// PROC_MJUD) et « Notification » (la notification recue d'un autre greffe, PC seulement) ; les tableaux dont une ligne se coche (ChampFiche.Choix).
///
/// GESTES : EcrivainProceduresCollectives.cs, pour ce que RIG v2 modifie : la date, la modification FACTUREE ou TARIFEE d'une PC, l'ajout d'un
/// evenement (survenu, a venir, annonce BODACC), d'une note, des chiffres (devise comprise), des elements d'actif, des organes (ajout, fin de
/// mission, personne, mission, suppression) et les informations de diffusion de la PC (lot 30 du plan-0b5d53ce, 07/12/2026). fix-ok: mesure le 26/11/2026 -- le
/// premier jet disait toute modification de PC facturee ; PROC_MPC.cs:482-503 ne facture qu'une PC hors forfait dont le reglage
/// MPC_TYPE_FACTURATION_* vaut F ou T, jamais une PC au forfait ni une prevention (RIG_DEV : 10 272 PC au forfait sur 28 423,
/// 2 338 preventions, les deux reglages a « F »).
/// </summary>
internal sealed class LecteurProceduresCollectives : IRechercheEcran, IFicheEcran
{
    public string Procedure => "PROC_MPC";

    /// <summary>Les groupes du descripteur, au mot pres.</summary>
    internal const string Pc = "Procédure collective (PC)", Prv = "Prévention (PRV)";

    /// <summary>Les criteres du descripteur cherches dans la base.</summary>
    internal const string CritereNumero = "Numéro de PC ou de prévention", CritereInstance = "Instance liée", CritereDebiteur = "Débiteur";

    /// <summary>Les sections et champs de la fiche, aux titres et libelles du descripteur (ModifierAffaire.cs).</summary>
    internal const string SectionEntite = "Entité judiciaire", SectionProcedure = "Procédure", SectionFacturation = "Facturation";

    internal const string ChampNumero = "Numéro de PC", ChampInstance = "Instance liée", ChampDates = "Dates clés", ChampMode = "Mode (PC ou prévention)",
                          ChampOuverture = "Date d'ouverture", ChampCessation = "Date de cessation des paiements",
                          ChampForfait = "PC facturée au forfait";

    /// <summary>La ligne d'information de l'étape Facturation : facturée ou non, et pourquoi (PROC_MPC.cs:382-386, :482-503).</summary>
    internal const string ChampFacturation = "Facturation de la modification";

    /// <summary>Le tiers payeur de la FACTURE (lot 30, 07/12/2026) : le choix de l'étape Facturation (RIG v2 : combo « Tiers-payeur »,
    /// OPE_FACTURE_INFOS.cs:53-70, défaut = celui de la PC ; liste = payeurs principaux + « * DEBITEUR * », ULT_COMBO_PAYEUR.cs:16-17).
    /// Un abrégé saisi ; vide : celui de la PC. Distinct du « Payeur » de l'encaissement (FacturationV2.ChampPayeur). La fiche le porte en
    /// saisie (section Facturation) : sans lui, l'écran ne le proposait pas (« Non lu dans la base par la V3 », 08/12/2026).</summary>
    internal const string ChampTiersPayeurFacture = "Tiers-payeur de la facture";

    /// <summary>La section « Événements » de la fiche : un évènement survenu (son code, sa date ; un code « avec BODACC » ajoute son annonce, comme
    /// RIG v2, OPE_EVENEMENT.cs:579-589) et les évènements à venir, une ligne par évènement (« code jj/mm/aaaa », au plus tard le). Lot 30.</summary>
    internal const string SectionEvenements = "Événements", ChampEvenementSurvenu = "Code de l'évènement survenu",
                          ChampDateEvenement = "Date de l'évènement survenu", ChampEvenementsAVenir = "Évènements à venir";

    /// <summary>L'auteur et le texte de l'évènement survenu ajouté (ULTAuteur, ULTTBTexteEvePro : OPE_EVENEMENT.cs:245-250) ; vides, le texte du code. Lot 38 du plan-9ec7f16d.</summary>
    internal const string ChampAuteurSurvenu = "Auteur de l'évènement survenu", ChampTexteSurvenu = "Texte de l'évènement survenu";

    /// <summary>Le tableau « Événements de la procédure » de la section Événements : les évènements survenus et à venir de la PC ou de la prévention
    /// (v2.EVENEMENT_PROCEDURE, EVNPR_ID_PRCLL / EVNPR_ID_PREVE), ceux que la saisie ajoute (EcrireSurvenuAsync, EcrireAVenirAsync). Repris du commit
    /// a5d2531e (lignée autowin/lot30-mpc-7539), que cette lignée n'avait pas reçu : sans cette section, l'écran ne proposait ni l'évènement
    /// survenu ni les évènements à venir que l'écrivain enregistre (« Non lu dans la base par la V3 », capture du 08/12/2026).</summary>
    internal const string ChampEvenementsProcedure = "Événements de la procédure";

    /// <summary>La section « Notes » de la fiche : les notes de la PC ou de la prévention (NOTE_PROCEDURE, NTPRC_ID_PRCLL / NTPRC_ID_PREVE), listées
    /// ici ; une note se modifie ou se supprime par son n° (RIG v2 : OPE_NOTE.cs:108-130, renumerotation 1..n), une nouvelle s'ajoute à la suite
    /// (NoteProcedure.Sauve, NOTE_PROCEDURE.cs:120). Lot 30 du plan-0b5d53ce, 07/12/2026.</summary>
    internal const string SectionNotes = "Notes", ChampNotesExistantes = "Notes existantes", ChampNumNote = "N° de la note",
                          ChampDateNote = "Date de la note", ChampOrigineNote = "Origine de la note", ChampTexteNote = "Texte de la note",
                          ChampSupprimerNote = "Supprimer la note";

    /// <summary>Une note de la PC ou de la prevention, dans son ordre (NTPRC_NUM_ORDRE) : son n° est sa place dans la liste.</summary>
    internal sealed record NoteProcedureLue(int Id, DateTime? Date, string Origine, string Texte);

    /// <summary>La section « Instances liées » (lot 48 du 10/12/2026) : les instances de la PC ou de la prévention (INSTN_ID_PRCLL / INSTN_ID_PREVE ; RIG v2 :
    /// EtapeListeInstanceByPc, PROC_MPC.cs:355-356). La ligne COCHÉE ouvre sa fiche « Instance judiciaire » (PROC_MJUD), où se modifient ses parties,
    /// appels d'affaire, décision, chef de demande, réponse du défendeur, évènements, note et coffre-fort : les étapes que RIG v2 montre quand MPC s'ouvre
    /// sur une instance (PROC_MPC.cs:194-306) sont celles de MJUD, écrites par EcrivainInstanceJudiciaire et EtapesInstanceV2.</summary>
    internal const string SectionInstancesLiees = "Instances liées", ChampInstances = "Instances de la procédure", ChampInstanceAOuvrir = "Instance à ouvrir";

    /// <summary>La section « Notification » (lot 48 du 10/12/2026) : la notification reçue d'un autre greffe que la modification traite (RIG v2 : ETP_NOTIF_JUD_INFO,
    /// OPE_NOTIF_JUD_INFO.cs ; PROC_MPC lancé de VNOTIF avec idDematNotif, OPE_NOTIFS_RECUES.cs:212-234 ; acceptée ou refusée, PROC_MPC.cs:905-913).</summary>
    internal const string SectionNotification = "Notification", ChampNumeroNotification = "N° de la notification reçue", ChampDecisionNotification = "Notification",
                          ChampMotifRejet = "Motif du rejet";

    /// <summary>Une instance de la PC ou de la prévention : son id, son n° de rôle, son nom courant, son code affaire, son enrôlement, et son groupe de la
    /// liste MJUD, par le type de son numéro de rôle (LecteurInstanceJudiciaire.GroupeDe : « Juge-commissaire » pour un rôle JRJC...).</summary>
    internal sealed record InstanceDeLaPc(int Id, string Role, string Nom, string CodeAffaire, DateTime? Enrolement, string Groupe)
    {
        /// <summary>Ce que la ligne cochée donne (sa première cellule) : le n° de rôle, ou l'id d'une instance sans rôle.</summary>
        public string Choix => Role.Length > 0 ? Role : Id.ToString(CultureInfo.InvariantCulture);
    }

    /// <summary>Les instances de la PC (INSTN_ID_PRCLL) ou de la prévention (INSTN_ID_PREVE), dans l'ordre de leur création.</summary>
    internal static async Task<IReadOnlyList<InstanceDeLaPc>> InstancesLieesAsync(SqlConnection cn, SqlTransaction? tx, ProcedureLue p, CancellationToken ct)
    {
        var sql = $"""
            SELECT i.INSTN_ID_INSTN, ISNULL(RTRIM(i.INSTN_NUM_ROLE), '') AS Role, ISNULL(RTRIM(i.INSTN_NOM_COURANT), '') AS Nom,
                   ISNULL(RTRIM(i.INSTN_CODE_AFFAIRE), '') AS CodeAffaire, i.INSTN_DATE_ENROLEMENT AS Enrolement,
                   ISNULL(RTRIM(ca.R_CODEAFFAIR_TYPE_NUM_ROLE), '') AS TypeRole
            FROM v2.INSTANCE AS i
            LEFT JOIN v2.CODE_AFFAIRE AS ca ON ca.R_CODEAFFAIR_VALEUR = i.INSTN_CODE_AFFAIRE
            WHERE i.INSTN_ID_{(p.Pc ? "PRCLL" : "PREVE")} = @id ORDER BY i.INSTN_ID_INSTN
            """;
        LectureV2.ExigerLecture(sql);
        var liste = new List<InstanceDeLaPc>();
        await using var cmd = new SqlCommand(sql, cn, tx);
        cmd.Parameters.AddWithValue("@id", p.Id);
        await using var r = await cmd.ExecuteReaderAsync(ct);
        while (await r.ReadAsync(ct))
            liste.Add(new(r.GetInt32(0), FormeLigne.Texte(r, "Role"), FormeLigne.Texte(r, "Nom"), FormeLigne.Texte(r, "CodeAffaire"),
                FormeLigne.DateDe(r, "Enrolement"), LecteurInstanceJudiciaire.GroupeDe(FormeLigne.Texte(r, "TypeRole"))));
        return liste;
    }

    /// <summary>La section « Chiffres économiques » de la fiche (lot 30 du plan-0b5d53ce, 07/12/2026) : les chiffres de la PC ou de la prévention, une
    /// ligne de v2.CHIFFRES_PC (CHFPC_ID_PRCLL ou CHFPC_ID_PREVE). Libellés : OPE_CHIFFRES_PC.Designer.cs:114-298 ; colonnes : OPE_CHIFFRES_PC.cs:85-108.
    /// La liste « Autre chiffre » (OPE_AUTRE_CHIFFRE, v2.AUTRE_CHIFFRE) est dans la même section : son tableau et ses saisies (AutresChiffresPcV2.cs, lot 48 du
    /// 10/12/2026). La devise l'est aussi (type Texte, ci-dessous).</summary>
    internal const string SectionChiffres = "Chiffres économiques";

    /// <summary>Comment un chiffre se saisit et se lit : un entier (Ult_Int, OPE_CHIFFRES_PC.Designer.cs:26-47 ; smallint pour l'âge, BASE CHIFFRES_PC.cs:153),
    /// un montant (Ult_Montant pour le CA ; les totaux, Ult_Text, sont des colonnes money : OPE_CHIFFRES_PC.Designer.cs:46), une case (bit : « oui » ou vide).</summary>
    internal enum TypeChiffre { Entier, Montant, Case, Texte }

    /// <summary>Un chiffre : son libellé de RIG v2 (le champ de la fiche), sa colonne de v2.CHIFFRES_PC, son type.</summary>
    internal sealed record ChiffreChamp(string Libelle, string Colonne, TypeChiffre Type);

    /// <summary>Les chiffres de l'étape ETP_CHIFFRES_PC que la fiche lit et écrit (correspondance champ → colonne : OPE_CHIFFRES_PC.cs:83-108).</summary>
    internal static readonly ChiffreChamp[] Chiffres =
    [
        new("Salariés à l'ouverture", "CHFPC_SALARIES_OUVERTURE", TypeChiffre.Entier),
        new("Salariés repris (plan ou liquidation)", "CHFPC_SALARIES_PLAN", TypeChiffre.Entier),
        new("CA en K€", "CHFPC_CHIFFRE_AFFAIRE", TypeChiffre.Montant),
        new("Age de l'entreprise", "CHFPC_AGE_ENTREPRISE", TypeChiffre.Entier),
        new("Nombre de créances", "CHFPC_NB_CREANCES", TypeChiffre.Entier),
        new("Total actif déclaré", "CHFPC_ACTIF_DECLARE", TypeChiffre.Montant),
        new("Total actif vérifié", "CHFPC_ACTIF_VERIFIE", TypeChiffre.Montant),
        new("Total passif déclaré", "CHFPC_DECLARE_TOTAL", TypeChiffre.Montant),
        new("Total passif vérifié", "CHFPC_VERIFIE_TOTAL", TypeChiffre.Montant),
        new("Passif superprivil. déclaré", "CHFPC_DECLARE_SUPERPRIVI", TypeChiffre.Montant),
        new("Passif superprivil. vérifié", "CHFPC_VERIFIE_SUPERPRIVI", TypeChiffre.Montant),
        new("Passif privilégié déclaré", "CHFPC_DECLARE_PRIVI", TypeChiffre.Montant),
        new("Passif privilégié vérifié", "CHFPC_VERIFIE_PRIVI", TypeChiffre.Montant),
        new("Passif chirographaire déclaré", "CHFPC_DECLARE_CHIRO", TypeChiffre.Montant),
        new("Passif chirographaire vérifié", "CHFPC_VERIFIE_CHIRO", TypeChiffre.Montant),
        new("Poursuite de l'activité", "CHFPC_POURSUITE_ACTIVITE", TypeChiffre.Case),
        new("Comité d'entreprise", "CHFPC_COMITE_ENTREPRISE", TypeChiffre.Case),
        new("Comité des créanciers", "CHFPC_COMITE_CREANCIER", TypeChiffre.Case),
        new("Délégué du personnel", "CHFPC_DELEGUES_PERSONNEL", TypeChiffre.Case),
        new("Débiteur demande la LJ", "CHFPC_DEMANDE_LJ", TypeChiffre.Case),
        // La devise (ComboDevise, OPE_CHIFFRES_PC.Designer.cs:190-197 ; CHFPC_MONNAIE varchar(3), BASE CHIFFRES_PC.cs:76) : une saisie de 3 lettres
        // au plus. RIG v2 ne contrôle pas son existence (MetierValeurInexistanteErreur = false) : la V3 ne la contrôle pas non plus.
        new("Devise", "CHFPC_MONNAIE", TypeChiffre.Texte),
    ];

    /// <summary>La ligne de v2.CHIFFRES_PC de la PC ou de la prévention : son identifiant (CHFPC_ID_CHFFP) et ses valeurs, par colonne de <see cref="Chiffres"/>
    /// (null si vide).</summary>
    internal sealed record ChiffresLus(int Id, IReadOnlyDictionary<string, object?> Valeurs);

    private static readonly CultureInfo Francais = CultureInfo.GetCultureInfo("fr-FR");

    /// <summary>Les codes sequenceurs de RIG v2 (ProcedureCollective.cs:23, Prevention.cs:23).</summary>
    internal const string SequenceurPc = "2P", SequenceurPrevention = "2R";

    public IReadOnlyCollection<string> Criteres { get; } = [CritereNumero, CritereInstance, CritereDebiteur];

    // Le type en clair : le libelle ecran de TYPE_PC (ProcedureCollective.cs:2608-2612, TYPE_PC.GetTYPE_PC) ou de TYPE_PRV ; le
    // code si la table n'a pas la valeur (RIG_DEV en a d'anciennes : « 4 », « 11 »...).
    private const string Affaires = """
        SELECT 'P' AS Lettre, '2P' AS Sequenceur, p.PRCLL_ID_PRCLL AS Id, p.PRCLL_NUM_PC AS Numero, p.PRCLL_NOM_AFFAIRE AS Nom,
               COALESCE(tpc.R_TYPEPC_LIBELLE_ECRAN, p.PRCLL_TYPE_PC) AS Type, p.PRCLL_DATE_OUVERTURE AS Ouverture
        FROM v2.PROCEDURE_COLLECTIVE AS p
        LEFT JOIN v2.TYPE_PC AS tpc ON tpc.R_TYPEPC_VALEUR = p.PRCLL_TYPE_PC
        UNION ALL
        SELECT 'R', '2R', r.PREVE_ID_PREVE, r.PREVE_NUM_PRV, r.PREVE_NOM_AFFAIRE,
               COALESCE(tpr.R_TYPEPRV_LIBELLE_ECRAN, r.PREVE_TYPE_PRV), r.PREVE_DATE_OUVERTURE
        FROM v2.PREVENTION AS r
        LEFT JOIN v2.TYPE_PRV AS tpr ON tpr.R_TYPEPRV_VALEUR = r.PREVE_TYPE_PRV
        """;

    private const string Requete = $"""
        SELECT TOP (@plafond) a.Lettre, a.Id, a.Numero, a.Nom, a.Type, a.Ouverture, v.DMND_NUM_DEMANDE AS Verrou,
               CASE WHEN EXISTS (SELECT 1 FROM v2.DEMANDE AS d JOIN v2.DOSSIER_DEMANDE AS dd ON dd.DSSDM_ID_DMND = d.DMND_ID_DMND
                                 WHERE dd.DSSDM_CODE_SEQUENCEUR = a.Sequenceur AND dd.DSSDM_VALEUR_SEQUENCEUR = CONVERT(varchar(100), a.Id)
                                   AND d.DMND_CODE_PROSS IN ('MPC', 'MODPR') AND d.DMND_ETAT_DEMANDE = 'V')
                      OR EXISTS (SELECT 1 FROM soc.Journal AS j
                                 WHERE j.Ecran = @ecran AND j.Verbe = 'a modifie' AND j.IdObjet = a.Lettre + '-' + CONVERT(varchar(40), a.Id))
                    THEN 1 ELSE 0 END AS Modifiee,
               COUNT(*) OVER () AS Total
        FROM ({Affaires}) AS a
        OUTER APPLY (SELECT TOP (1) d.DMND_NUM_DEMANDE FROM v2.DEMANDE AS d
                     JOIN v2.DOSSIER_DEMANDE AS dd ON dd.DSSDM_ID_DMND = d.DMND_ID_DMND
                     WHERE dd.DSSDM_CODE_SEQUENCEUR = a.Sequenceur AND dd.DSSDM_VALEUR_SEQUENCEUR = CONVERT(varchar(100), a.Id)
                       AND (d.DMND_EN_COURS = 1 OR d.DMND_ETAT_DEMANDE IN ('W', 'I', 'N'))
                     ORDER BY d.DMND_ID_DMND) AS v
        WHERE 1 = 1 /*recherche*/
        ORDER BY a.Lettre, a.Numero DESC, a.Id DESC
        """;

    // Une instance rattachee a la PC ou a la prevention a (INSTN_ID_PRCLL / INSTN_ID_PREVE).
    private const string InstanceLiee = """
        EXISTS (SELECT 1 FROM v2.INSTANCE AS il WHERE il.INSTN_NUM_ROLE LIKE @instance
                AND ((a.Lettre = 'P' AND il.INSTN_ID_PRCLL = a.Id) OR (a.Lettre = 'R' AND il.INSTN_ID_PREVE = a.Id)))
        """;

    public Task<LignesLues> LireAsync(SqlConnection baseGreffe, DateTime aujourdhui, int plafond, CancellationToken ct)
        => LectureEcran.LireAsync(baseGreffe, Requete.Replace("/*recherche*/", ""), Ligne, ct,
            new SqlParameter("@plafond", plafond), new SqlParameter("@ecran", EcrivainProceduresCollectives.NomEcran));

    public Task<LignesLues> ChercherAsync(SqlConnection baseGreffe, RechercheEcran recherche, DateTime aujourdhui, int plafond, CancellationToken ct)
    {
        var parametres = new List<SqlParameter> { new("@plafond", plafond), new("@ecran", EcrivainProceduresCollectives.NomEcran) };
        var filtres = new List<string>();
        string Numero(string v) => FormeLigne.Contient(v.Replace(" ", "", StringComparison.Ordinal));
        if (!string.IsNullOrWhiteSpace(recherche.Texte))
        {
            filtres.Add("(a.Numero LIKE @texteNumero OR a.Nom LIKE @texteNom)");
            parametres.Add(new SqlParameter("@texteNumero", Numero(recherche.Texte)));
            parametres.Add(new SqlParameter("@texteNom", FormeLigne.Contient(recherche.Texte)));
        }
        if (recherche.Critere(CritereNumero) is { } numero)
        {
            filtres.Add("a.Numero LIKE @numero");
            parametres.Add(new SqlParameter("@numero", Numero(numero)));
        }
        if (recherche.Critere(CritereInstance) is { } instance)
        {
            filtres.Add(InstanceLiee);
            parametres.Add(new SqlParameter("@instance", Numero(instance)));
        }
        if (recherche.Critere(CritereDebiteur) is { } debiteur)
        {
            filtres.Add("a.Nom LIKE @debiteur");
            parametres.Add(new SqlParameter("@debiteur", FormeLigne.Contient(debiteur)));
        }
        var sql = Requete.Replace("/*recherche*/", filtres.Count == 0 ? "" : " AND " + string.Join(" AND ", filtres));
        return LectureEcran.LireAsync(baseGreffe, sql, Ligne, ct, [.. parametres]);
    }

    private static LigneLue Ligne(SqlDataReader r)
    {
        var pc = FormeLigne.Texte(r, "Lettre") == "P";
        var numero = FormeLigne.Texte(r, "Numero");
        var verrou = FormeLigne.Texte(r, "Verrou");
        var modifiee = Convert.ToInt32(r["Modifiee"], CultureInfo.InvariantCulture) == 1;
        var ouverture = FormeLigne.DateDe(r, "Ouverture");
        var precisions = FormeLigne.Joindre(
            numero.Length > 0 ? $"{(pc ? "PC" : "Prévention")} {numero}" : null, FormeLigne.Texte(r, "Type"),
            ouverture is null ? null : $"ouverte le {FormeLigne.Date(ouverture)}",
            verrou.Length > 0 ? $"bloquée par la demande {verrou}" : null);
        var nom = FormeLigne.Texte(r, "Nom") is { Length: > 0 } n ? n : $"{(pc ? "PC" : "Prévention")} n° {(numero.Length > 0 ? numero : FormeLigne.Texte(r, "Id"))}";
        return new LigneLue(nom, precisions, pc ? Pc : Prv, verrou.Length > 0 ? "EnAttente" : modifiee ? "Validee" : "AFaire", [])
        {
            Id = $"{(pc ? 'P' : 'R')}-{FormeLigne.Texte(r, "Id")}",
        };
    }

    // ------------------------------------------------------------------ LA FICHE

    /// <summary>
    /// La PC ou la prevention, telle que la fiche et l'ecrivain la lisent : ses dates, ce qui decide de la facturation de sa
    /// modification (PROC_MPC.cs:482-503), ce que les controles de RIG v2 lisent (OPE_PROCEDURE_COLLECTIVE.cs:867-872,
    /// OPE_PREVENTION.cs:410-417) et ce que la sauvegarde d'une PC recalcule (ProcedureCollective.cs:2950-2981).
    /// </summary>
    internal sealed record ProcedureLue(bool Pc, int Id, string Numero, string Nom, string Instance, DateTime? Creation,
                                        DateTime? Ouverture, DateTime? Cessation, DateTime? Solution, DateTime? Cloture)
    {
        /// <summary>« la PC 2026P00012 » / « la prévention 2026V00007 », pour les messages et le journal.</summary>
        public string EnMots => $"{(Pc ? "la PC" : "la prévention")} {(Numero.Length > 0 ? Numero : $"n° {Id}")}";

        public bool AuForfait { get; init; }
        public bool ClientEnCompte { get; init; }
        /// <summary>PRCLL_NUMERO_SOURCE : la source de la PC que son edition Facture porte (DMNED_VALEUR_ID_SOURCE, ProcedureCollective.cs:230 et
        /// OPE_FACTU_GESTCOM.cs, GenererEditionFacture :1555-1575) ; vide si la PC n'en a pas.</summary>
        // fix-ok: cause mesuree au banc du 07/12/2026 -- PRCLL_NUMERO_SOURCE n'etait pas lu par FichePc : l'edition ne pouvait pas porter la
        // source de la PC (banc Apres/PROC_MPC.gestes, bloc 16, controle source-PC).
        public string NumeroSource { get; init; } = "";

        /// <summary>Les informations de diffusion de la PC (lot 30 du 07/12/2026, DiffusionPcV2.cs) : non diffusable, informations complémentaires (Minitel),
        /// nom du débiteur principal. Une prévention ne les porte pas.</summary>
        public bool NonDiffusable { get; init; }
        public string InfoMinitel { get; init; } = "";
        public string NomDebiteurPrincipal { get; init; } = "";
        public string? Facturation { get; init; }
        public bool AvecAdresse { get; init; }
        public bool AvecEntreprise { get; init; }

        /// <summary>Le compte client de la PC (PRCLL_ID_CLIEN) : le client propose par l'etape Facturation (PROC_MPC.cs:474-478).</summary>
        public int? IdClient { get; init; }

        // Ce que ProcedureCollective.Sauve recalcule (PC seulement) : null = colonne NULL (le isNull de RIG v2).
        public string? EtatPc { get; init; }
        public string? TypePc { get; init; }
        public string? CodeCloture { get; init; }
        public string? CodeSolution { get; init; }
        public string? CodeSolution2 { get; init; }
        public DateTime? RetablissementProfessionnel { get; init; }
        public DateTime? Sauvegarde { get; init; }
        public DateTime? SortieDeCrise { get; init; }
        /// <summary>PRCLL_DATE_SOLUTION_2 : la seconde solution, que recupForfaitPC et MAJForfait lisent (ProcedureCollective.cs:3310-3352).</summary>
        public DateTime? Solution2 { get; init; }

        /// <summary>Le reglage qui decide de la facturation d'une PC hors forfait, selon son client (PROC_MPC.cs:485-491).</summary>
        public string ReglageFacturation => ClientEnCompte ? "MPC_TYPE_FACTURATION_CLIENT_EN_COMPTE" : "MPC_TYPE_FACTURATION_CLIENT_DIVERS";

        /// <summary>
        /// Sa modification est FACTUREE dans RIG v2 : une PC hors forfait dont le reglage vaut « F » ou « T » (PROC_MPC.cs:482-500,
        /// MetierFacture = true). Une PC au forfait (:483-484) et une prevention (:501-502) ne le sont jamais.
        /// </summary>
        public bool Facturable => Pc && !AuForfait && Facturation is "F" or "T";

        /// <summary>Sa modification est TARIFEE (reglage « T » : le mode par defaut de l'etape est « Tarifer », OPE_FACTU_GESTCOM.cs:887-897 ;
        /// OPE_FACTURE_MODE.cs:33-44) : ses articles restent sur le compte de la PC, sans numero de facture ; une facture ulterieure les
        /// reprend (OPE_FACTU_GESTCOM.cs:1012-1017).</summary>
        public bool Tarifee => Pc && !AuForfait && Facturation == "T";

        /// <summary>Ce que la fiche affiche pour une modification facturable : facturee ou tarifee au compte de la PC, avec son reglage.</summary>
        public string InfoFacturable => Tarifee
            ? $"Tarifée au compte de la PC ({ReglageFacturation} = « T ») : ses articles restent sur le compte, sans facture."
            : $"Facturée au compte de la PC ({ReglageFacturation} = « F »).";

        /// <summary>Pourquoi sa modification n'est pas facturee, sans point final ; null si elle l'est.</summary>
        public string? PourquoiPasFacturee => Facturable ? null
            : !Pc ? "une prévention n'est jamais facturée à la modification (PROC_MPC.cs:501-502)"
            : AuForfait ? "la PC est au forfait (PROC_MPC.cs:483-484)"
            : $"le réglage {ReglageFacturation} vaut « {Facturation ?? "vide"} » (PROC_MPC.cs:482-500)";

        /// <summary>Le champ de la section Procedure que RIG v2 laisse modifier sans facture ni forfait recalcule : la date
        /// de cessation des paiements d'une PC (OPE_PROCEDURE_COLLECTIVE.cs:202), la date d'ouverture d'une prevention
        /// (OPE_PREVENTION.cs:86).</summary>
        public string ChampModifiable => Pc ? ChampCessation : ChampOuverture;
    }

    // Lu sur la PC : son client (rec.Client, reprise REC-013 de CLIENT) et le reglage du greffe (soc.Reglage, reprise SOC-003 de
    // PARAMETRAGE) qui decident de la facturation, comme PROC_MPC.cs:482-500.
    private const string FichePc = """
        SELECT p.PRCLL_NUM_PC AS Numero, p.PRCLL_NOM_AFFAIRE AS Nom, p.PRCLL_DATE_CREATION AS Creation, p.PRCLL_DATE_OUVERTURE AS Ouverture,
               p.PRCLL_DATE_CESS_PAIEMENT AS Cessation, p.PRCLL_DATE_SOLUTION AS Solution, p.PRCLL_DATE_SOLUTION_2 AS Solution2, p.PRCLL_DATE_CLOTURE AS Cloture,
               p.PRCLL_FORFAIT_FACTURE AS Forfait, c.Type AS TypeClient, p.PRCLL_ID_CLIEN AS IdClient, p.PRCLL_NUMERO_SOURCE AS NumeroSource,
               (SELECT rg.Valeur FROM soc.Reglage AS rg
                WHERE rg.Code = CASE WHEN c.Type = 'C' THEN 'MPC_TYPE_FACTURATION_CLIENT_EN_COMPTE' ELSE 'MPC_TYPE_FACTURATION_CLIENT_DIVERS' END) AS Facturation,
               p.PRCLL_NON_DIFFUSABLE AS NonDiffusable, p.PRCLL_DIFFUSION_MINITEL AS InfoMinitel, p.PRCLL_NOM_DEBITEUR_PRINCIPAL AS NomDebiteur,
               CASE WHEN p.PRCLL_ID_ADRBS IS NULL THEN 0 ELSE 1 END AS AvecAdresse,
               CASE WHEN p.PRCLL_ID_RPRTR IS NULL THEN 0 ELSE 1 END AS AvecEntreprise,
               p.PRCLL_ETAT_PC AS EtatPc, p.PRCLL_TYPE_PC AS TypePc, p.PRCLL_CODE_CLOTURE AS CodeCloture,
               p.PRCLL_CODE_SOLUTION AS CodeSolution, p.PRCLL_CODE_SOLUTION_2 AS CodeSolution2,
               p.PRCLL_DATE_RETABL_PROF AS Retablissement, p.PRCLL_DATE_SAUVEGARDE AS Sauvegarde,
               p.PRCLL_DATE_TRAITEMENT_SORTIE_CRISE AS SortieDeCrise,
               (SELECT TOP (1) il.INSTN_NUM_ROLE FROM v2.INSTANCE AS il WHERE il.INSTN_ID_PRCLL = p.PRCLL_ID_PRCLL ORDER BY il.INSTN_ID_INSTN) AS Instance
        FROM v2.PROCEDURE_COLLECTIVE AS p /*verrou*/
        LEFT JOIN rec.Client AS c ON c.Id = p.PRCLL_ID_CLIEN
        WHERE p.PRCLL_ID_PRCLL = @id
        """;

    private const string FichePrevention = """
        SELECT r.PREVE_NUM_PRV AS Numero, r.PREVE_NOM_AFFAIRE AS Nom, r.PREVE_DATE_CREATION AS Creation, r.PREVE_DATE_OUVERTURE AS Ouverture,
               r.PREVE_DATE_CESS_PAIEMENT AS Cessation, r.PREVE_DATE_SOLUTION AS Solution, r.PREVE_DATE_CLOTURE AS Cloture,
               CASE WHEN r.PREVE_ID_ADRBS IS NULL THEN 0 ELSE 1 END AS AvecAdresse,
               CASE WHEN r.PREVE_ID_DSRCS IS NULL AND r.PREVE_ID_NINSC IS NULL THEN 0 ELSE 1 END AS AvecEntreprise,
               (SELECT TOP (1) il.INSTN_NUM_ROLE FROM v2.INSTANCE AS il WHERE il.INSTN_ID_PREVE = r.PREVE_ID_PREVE ORDER BY il.INSTN_ID_INSTN) AS Instance
        FROM v2.PREVENTION AS r /*verrou*/
        WHERE r.PREVE_ID_PREVE = @id
        """;

    /// <summary>La PC ou la prevention <paramref name="id"/> (« P-12 », « R-7 », comme LigneLue.Id), lue sur <paramref name="cn"/>
    /// (dans la transaction d'un geste si <paramref name="tx"/>, verrouillee en ecriture jusqu'a sa fin) ; null si absente.</summary>
    internal static async Task<ProcedureLue?> LireProcedureAsync(SqlConnection cn, SqlTransaction? tx, string id, CancellationToken ct)
    {
        if (id.Length < 3 || id[1] != '-' || id[0] is not ('P' or 'R')
            || !int.TryParse(id[2..], NumberStyles.None, CultureInfo.InvariantCulture, out var n)) return null;
        var pc = id[0] == 'P';
        var sql = (pc ? FichePc : FichePrevention).Replace("/*verrou*/", tx is null ? "" : "WITH (UPDLOCK, HOLDLOCK)");
        LectureV2.ExigerLecture(sql);
        await using var cmd = new SqlCommand(sql, cn, tx);
        cmd.Parameters.AddWithValue("@id", n);
        await using var r = await cmd.ExecuteReaderAsync(ct);
        if (!await r.ReadAsync(ct)) return null;
        string? Code(string colonne) => r[colonne] is DBNull ? null : Convert.ToString(r[colonne], CultureInfo.InvariantCulture);
        var lue = new ProcedureLue(pc, n, FormeLigne.Texte(r, "Numero"), FormeLigne.Texte(r, "Nom"), FormeLigne.Texte(r, "Instance"),
            FormeLigne.DateDe(r, "Creation"), FormeLigne.DateDe(r, "Ouverture"), FormeLigne.DateDe(r, "Cessation"),
            FormeLigne.DateDe(r, "Solution"), FormeLigne.DateDe(r, "Cloture"))
        {
            AvecAdresse = Convert.ToInt32(r["AvecAdresse"], CultureInfo.InvariantCulture) == 1,
            AvecEntreprise = Convert.ToInt32(r["AvecEntreprise"], CultureInfo.InvariantCulture) == 1,
        };
        return !pc ? lue : lue with
        {
            AuForfait = r["Forfait"] is true,
            ClientEnCompte = FormeLigne.Texte(r, "TypeClient") == "C",
            NumeroSource = FormeLigne.Texte(r, "NumeroSource"),
            NonDiffusable = r["NonDiffusable"] is true,
            InfoMinitel = FormeLigne.Texte(r, "InfoMinitel"),
            NomDebiteurPrincipal = FormeLigne.Texte(r, "NomDebiteur"),
            IdClient = r["IdClient"] is int idClient ? idClient : null,
            Facturation = Code("Facturation"),
            EtatPc = Code("EtatPc"), TypePc = Code("TypePc"),
            CodeCloture = Code("CodeCloture"), CodeSolution = Code("CodeSolution"), CodeSolution2 = Code("CodeSolution2"),
            RetablissementProfessionnel = FormeLigne.DateDe(r, "Retablissement"), Sauvegarde = FormeLigne.DateDe(r, "Sauvegarde"),
            SortieDeCrise = FormeLigne.DateDe(r, "SortieDeCrise"),
            Solution2 = FormeLigne.DateDe(r, "Solution2"),
        };
    }

    /// <summary>Les notes de la PC ou de la prevention, dans leur ordre (NOTE_PROCEDURE, NTPRC_NUM_ORDRE puis Id) : la liste de la fiche, et la
    /// cible d'une modification ou d'une suppression par son n° (le lecteur de l'instance, LecteurInstanceJudiciaire.NotesAsync, pour la PC).</summary>
    internal static async Task<IReadOnlyList<NoteProcedureLue>> NotesProcedureAsync(SqlConnection cn, SqlTransaction? tx, ProcedureLue p, CancellationToken ct)
    {
        var porteur = p.Pc ? "NTPRC_ID_PRCLL" : "NTPRC_ID_PREVE";
        var sql = $"""
            SELECT NTPRC_ID_NTPRC, NTPRC_DATE, NTPRC_ORIGINE_NOTE, NTPRC_TEXTE_NOTE FROM v2.NOTE_PROCEDURE
            WHERE {porteur} = @id ORDER BY NTPRC_NUM_ORDRE, NTPRC_ID_NTPRC
            """;
        LectureV2.ExigerLecture(sql);
        var notes = new List<NoteProcedureLue>();
        await using var cmd = new SqlCommand(sql, cn, tx);
        cmd.Parameters.AddWithValue("@id", p.Id);
        await using var r = await cmd.ExecuteReaderAsync(ct);
        while (await r.ReadAsync(ct))
            notes.Add(new(r.GetInt32(0), FormeLigne.DateDe(r, "NTPRC_DATE"), FormeLigne.Texte(r, "NTPRC_ORIGINE_NOTE"), FormeLigne.Texte(r, "NTPRC_TEXTE_NOTE")));
        return notes;
    }

    /// <summary>La ligne de v2.CHIFFRES_PC de la PC (CHFPC_ID_PRCLL) ou de la prévention (CHFPC_ID_PREVE), lue dans la transaction du geste si elle y est ;
    /// null si elle n'existe pas : RIG v2 n'en crée une qu'à la première saisie (ProcedureCollective.cs:3156, « isChanged »).</summary>
    internal static async Task<ChiffresLus?> ChiffresAsync(SqlConnection cn, SqlTransaction? tx, ProcedureLue p, CancellationToken ct)
    {
        var porteur = p.Pc ? "CHFPC_ID_PRCLL" : "CHFPC_ID_PREVE";
        var sql = $"SELECT TOP (1) CHFPC_ID_CHFFP, {string.Join(", ", Chiffres.Select(c => c.Colonne))} FROM v2.CHIFFRES_PC WHERE {porteur} = @id ORDER BY CHFPC_ID_CHFFP";
        LectureV2.ExigerLecture(sql);
        await using var cmd = new SqlCommand(sql, cn, tx);
        cmd.Parameters.AddWithValue("@id", p.Id);
        await using var r = await cmd.ExecuteReaderAsync(ct);
        if (!await r.ReadAsync(ct)) return null;
        var valeurs = Chiffres.ToDictionary(c => c.Colonne, c => r[c.Colonne] is DBNull ? null : r[c.Colonne]);
        return new(r.GetInt32(0), valeurs);
    }

    /// <summary>Un chiffre tel que la fiche le montre : un entier, un montant en francais (« 1250,5 »), une case (« oui » ou vide) ; vide si rien n'est lu.</summary>
    internal static string ChiffreAffiche(ChiffreChamp c, object? valeur) => (c.Type, valeur) switch
    {
        (_, null) => "",
        (TypeChiffre.Case, _) => FormeLigne.Case(valeur is true),
        (TypeChiffre.Entier, _) => Convert.ToInt64(valeur, CultureInfo.InvariantCulture).ToString(CultureInfo.InvariantCulture),
        (TypeChiffre.Texte, _) => Convert.ToString(valeur, CultureInfo.InvariantCulture) ?? "",
        _ => Convert.ToDecimal(valeur, CultureInfo.InvariantCulture).ToString("0.##", Francais),
    };

    public async Task<FicheEcran?> LireFicheAsync(SqlConnection baseGreffe, string id, DateTime maintenant, CancellationToken ct)
    {
        if (await LireProcedureAsync(baseGreffe, null, id, ct) is not { } p) return null;
        // Tenue par une autre demande (PROC_MPC.cs:141-151) : lecture seule, avec le motif. Une PC facturee s'ouvre en saisie (lot 30).
        var motif = await VerrouDemandeV2.MotifAsync(baseGreffe, null, p.Pc ? "Procédure collective" : "Prévention",
                                                     p.Pc ? SequenceurPc : SequenceurPrevention, p.Id.ToString(CultureInfo.InvariantCulture), ct);
        // Les champs de l'etape Facturation (PROC_MPC.cs:382-386) : saisissables seulement si la modification est facturee.
        var facturable = motif is null && p.Facturable;
        ChampFiche Saisie(string libelle) => new(libelle, "") { Modifiable = facturable };
        // fix-ok: cause lue le 08/12/2026 -- la date d'ouverture d'une PC (que l'écrivain modifie depuis le lot 30, forfait recalculé) restait en lecture
        // seule sur la fiche : seule la date « modifiable » (la cessation, pour une PC) s'y saisissait.
        ChampFiche Date(string libelle, DateTime? valeur)
            => new(libelle, FormeLigne.DateFiche(valeur)) { Modifiable = motif is null && (libelle == p.ChampModifiable || (p.Pc && libelle == ChampOuverture)) };
        // Les autres champs de l'étape PC (lot 30 du 08/12/2026, ChampsPcV2.cs) : une prévention ne les a pas.
        var champsPc = await ChampsPcV2.LireAsync(baseGreffe, null, p, ct);
        // La date d'ouverture et celle de cessation ont leur champ ; le tableau garde les autres dates cles.
        string[][] dates = [["Création", FormeLigne.Date(p.Creation)], ["Solution", FormeLigne.Date(p.Solution)], ["Clôture", FormeLigne.Date(p.Cloture)]];
        var chiffres = await ChiffresAsync(baseGreffe, null, p, ct);
        // La suite et l'historique d'état (lot 30 du 08/12/2026, SuitePcV2.cs) : la prévention a sa suite, pas d'historique d'état.
        var suite = await SuitePcV2.LireAsync(baseGreffe, null, p, ct);
        var histo = await SuitePcV2.LireHistoAsync(baseGreffe, null, p, ct);
        return new FicheEcran(Procedure, id, p.Nom.Length > 0 ? p.Nom : $"{(p.Pc ? "PC" : "Prévention")} n° {p.Numero}",
        [
            new SectionFiche(SectionEntite, [new(ChampNumero, p.Numero), new(ChampInstance, p.Instance)]),
            new SectionFiche(SectionProcedure,
            [
                new(ChampDates, "") { Colonnes = ["Date", "Valeur"], Lignes = dates },
                Date(ChampOuverture, p.Ouverture), Date(ChampCessation, p.Cessation),
                .. (p.Pc ? new ChampFiche[] { new(ChampForfait, FormeLigne.Case(p.AuForfait)) { Modifiable = motif is null } } : Array.Empty<ChampFiche>()),
                new(ChampMode, p.Pc ? "PC" : "Prévention"),
                .. (champsPc is null ? Array.Empty<ChampFiche>() : ChampsPcV2.Champs(champsPc, p, motif is null).ToArray()),
            ]),
            new SectionFiche(SuitePcV2.Section, [.. SuitePcV2.Champs(suite, p, motif is null)]),
            new SectionFiche(SuitePcV2.SectionHisto,
            [
                new(SuitePcV2.ChampHisto, "") { Colonnes = ["N°", "Date", "État"], Lignes = SuitePcV2.Lignes(histo) },
                new(SuitePcV2.ChampEtatAjoute, "") { Modifiable = motif is null && p.Pc },
                new(SuitePcV2.ChampDateEtat, "") { Modifiable = motif is null && p.Pc },
                new(SuitePcV2.ChampNumEtat, "") { Modifiable = motif is null && p.Pc },
            ]),
            // Les organes (lot 30 du plan-0b5d53ce, 07/12/2026) : juges et mandataires de la PC ou de la prévention (OrganesEtapePcV2.cs), lus en tableau ;
            // un ajout et une fin de mission se saisissent en lignes (DepotsPcV2.OrganesAsync, la grille de RIG v2).
            new SectionFiche(OrganesEtapePcV2.Section,
            [
                new(OrganesEtapePcV2.ChampOrganes, "") { Colonnes = ["N°", "Fonction", "Abrégé", "Mission", "Date de début", "Fin de mission", "Date de fin"],
                    Lignes = OrganesEtapePcV2.Lignes(await OrganesEtapePcV2.LireAsync(baseGreffe, null, p, ct)) },
                new(OrganesEtapePcV2.ChampAjouter, "") { Modifiable = motif is null },
                new(OrganesEtapePcV2.ChampTerminer, "") { Modifiable = motif is null },
                new(OrganesEtapePcV2.ChampDate, "") { Modifiable = motif is null },
                // La modification d'un organe déjà saisi (lot 30 du 07/12/2026) : son n° (son rang dans le tableau), la personne qui le remplace, la mission
                // d'un administrateur, ses dates et sa réouverture, ou sa suppression (OrganesEtapePcV2.cs).
                new(OrganesEtapePcV2.ChampNumeroOrgane, "") { Modifiable = motif is null },
                new(OrganesEtapePcV2.ChampNouvelAbrege, "") { Modifiable = motif is null },
                new(OrganesEtapePcV2.ChampNouvelleMission, "") { Modifiable = motif is null },
                new(OrganesEtapePcV2.ChampNouvelleDateDebut, "") { Modifiable = motif is null },
                new(OrganesEtapePcV2.ChampNouvelleDateFin, "") { Modifiable = motif is null },
                new(OrganesEtapePcV2.ChampReouvrir, FormeLigne.Case(false)) { Modifiable = motif is null },
                new(OrganesEtapePcV2.ChampEffacerDebut, FormeLigne.Case(false)) { Modifiable = motif is null },
                new(OrganesEtapePcV2.ChampSupprimerOrgane, FormeLigne.Case(false)) { Modifiable = motif is null },
            ]),
            // L'intervenant de la PC (lot 30, 07/12/2026) : le tableau des intervenants du répertoire et leurs saisies (IntervenantsPcV2.cs). Une prévention n'en a pas.
            new SectionFiche(IntervenantsPcV2.Section,
            [
                new(IntervenantsPcV2.ChampIntervenants, "") { Colonnes = ["N°", "Fonction", "Abrégé", "Nom", "Date de début", "Date de fin"],
                    Lignes = IntervenantsPcV2.Lignes(await IntervenantsPcV2.LireAsync(baseGreffe, null, p, ct)),
                    // La ligne COCHÉE désigne l'intervenant à modifier ou supprimer (Choix, lot 48 du 10/12/2026) ; une prévention n'en a pas à choisir.
                    Choix = p.Pc ? IntervenantsPcV2.ChampNumero : null },
                new(IntervenantsPcV2.ChampAjouter, "") { Modifiable = motif is null && p.Pc },
                new(IntervenantsPcV2.ChampFonction, "") { Modifiable = motif is null && p.Pc },
                new(IntervenantsPcV2.ChampNumero, "") { Modifiable = motif is null && p.Pc },
                new(IntervenantsPcV2.ChampNouvelleFonction, "") { Modifiable = motif is null && p.Pc },
                new(IntervenantsPcV2.ChampSupprimer, FormeLigne.Case(false)) { Modifiable = motif is null && p.Pc },
            ]),
            // Les instances liées (lot 48 du 10/12/2026) : la ligne COCHÉE ouvre la fiche « Instance judiciaire » de l'instance (PROC_MJUD), où ses étapes se
            // modifient comme dans RIG v2 (PROC_MPC.cs:194-306) ; EcrivainProceduresCollectives rend l'ouverture (IssueGeste.OuvrirEcran).
            new SectionFiche(SectionInstancesLiees,
            [
                new(ChampInstances, "") { Colonnes = ["N° de rôle", "Nom courant", "Code affaire", "Enrôlement"],
                    Lignes = [.. (await InstancesLieesAsync(baseGreffe, null, p, ct)).Select(i => new[] { i.Choix, i.Nom, i.CodeAffaire, FormeLigne.Date(i.Enrolement) })],
                    Choix = ChampInstanceAOuvrir },
                new(ChampInstanceAOuvrir, "") { Modifiable = motif is null },
            ]),
            // Les évènements (lot 30) : ceux de la PC ou de la prévention, et les saisies de l'évènement survenu (code, date) et des évènements à venir.
            // fix-ok: cause mesurée le 08/12/2026 (capture de la fiche 2026RJ0233) : le lecteur ne rendait ni cette section ni « Tiers-payeur de la facture »,
            // que l'écrivain lit ; l'écran les montrait « Non lu dans la base par la V3 », sans saisie. Le banc ne contrôle que fiche ⊆ descripteur.
            new SectionFiche(SectionEvenements,
            [
                // Le n° d'un évènement est son rang dans ce tableau (les survenus d'abord, puis par date) : la modification et la suppression le visent
                // (EvenementsSaisisPcV2.cs, lot 30 du 08/12/2026).
                // La ligne COCHÉE désigne l'évènement à modifier ou supprimer (Choix, lot 48 du 10/12/2026) : son n° remplit EvenementsSaisisPcV2.ChampNumero.
                new(ChampEvenementsProcedure, "") { Colonnes = ["N°", "Code", "Nature", "Date"], Lignes = await EvenementsSaisisPcV2.LignesAsync(baseGreffe, p, ct),
                    Choix = EvenementsSaisisPcV2.ChampNumero },
                new(ChampEvenementSurvenu, "") { Modifiable = motif is null },
                new(ChampDateEvenement, "") { Modifiable = motif is null },
                new(ChampAuteurSurvenu, "") { Modifiable = motif is null },
                new(ChampTexteSurvenu, "") { Modifiable = motif is null },
                new(AutresEvenementsPcV2.Champ, "") { Modifiable = motif is null },
                new(MentionsOfficeV2.ChampTexte, "") { Modifiable = motif is null },
                new(DepotsInstanceV2.ChampDestinatairesEditions, "") { Modifiable = motif is null },
                new(DepotsInstanceV2.ChampPiece, "") { Modifiable = motif is null },
                new(DepotsInstanceV2.ChampDestinatairesPiece, "") { Modifiable = motif is null },
                new(DepotsPcV2.ChampJournal, "") { Modifiable = motif is null },
                new(DepotsPcV2.ChampTexteJal, "") { Modifiable = motif is null },
                new(ChampEvenementsAVenir, "") { Modifiable = motif is null },
                // Le dépôt de l'évènement survenu ajouté (lot 30 du 09/12/2026, OPE_DEPOT) : la catégorie quand le code n'en impose pas, le certificat,
                // le déposant de la pièce numérisée (les champs du dépôt d'un évènement PC, DepotsPcV2).
                new(DepotsPcV2.ChampCategorie, "") { Modifiable = motif is null },
                new(DepotsPcV2.ChampSansCertificat, FormeLigne.Case(false)) { Modifiable = motif is null },
                new(DepotsPcV2.ChampDeposant, "") { Modifiable = motif is null },
                new(DepotsInstanceV2.ChampDestinatairesCertificat, "") { Modifiable = motif is null },
                new(EvenementsSaisisPcV2.ChampNumero, "") { Modifiable = motif is null },
                new(EvenementsSaisisPcV2.ChampNouvelleDate, "") { Modifiable = motif is null },
                new(EvenementsSaisisPcV2.ChampRecalculer, FormeLigne.Case(false)) { Modifiable = motif is null },
                new(EvenementsSaisisPcV2.ChampSupprimer, FormeLigne.Case(false)) { Modifiable = motif is null },
                new(EvenementsSaisisPcV2.ChampSupprimerLies, FormeLigne.Case(false)) { Modifiable = motif is null },
                new(EvenementsSaisisPcV2.ChampNouvelleDateDepot, "") { Modifiable = motif is null },
                new(EvenementsSaisisPcV2.ChampNouvelleCategorieDepot, "") { Modifiable = motif is null },
                // Le passage d'un à venir en survenu ou en expiré, la réédition d'un survenu (lot 30b du 09/12/2026, EvenementsSaisisPcV2.cs).
                new(EvenementsSaisisPcV2.ChampSurvenuLe, "") { Modifiable = motif is null },
                new(EvenementsSaisisPcV2.ChampExpire, FormeLigne.Case(false)) { Modifiable = motif is null },
                new(EvenementsSaisisPcV2.ChampReediter, FormeLigne.Case(false)) { Modifiable = motif is null },
            ]),
            // Le casier judiciaire de l'évènement survenu (lot 30b du 09/12/2026, CasierEvenementPcV2.cs ; RIG v2 : OPE_CASIER_JUDICIAIRE) : vide, la V3 reprend
            // le casier proposé par RIG v2 ; chaque champ saisi le remplace.
            new SectionFiche(CasierEvenementPcV2.Section,
            [
                new(CasierEvenementPcV2.ChampSexe, "") { Modifiable = motif is null }, new(CasierEvenementPcV2.ChampPatronyme, "") { Modifiable = motif is null },
                new(CasierEvenementPcV2.ChampNomUsage, "") { Modifiable = motif is null }, new(CasierEvenementPcV2.ChampPrenoms, "") { Modifiable = motif is null },
                new(CasierEvenementPcV2.ChampNaissance, "") { Modifiable = motif is null }, new(CasierEvenementPcV2.ChampLieu, "") { Modifiable = motif is null },
                new(CasierEvenementPcV2.ChampArrondissement, "") { Modifiable = motif is null }, new(CasierEvenementPcV2.ChampDepartement, "") { Modifiable = motif is null },
                new(CasierEvenementPcV2.ChampPays, "") { Modifiable = motif is null }, new(CasierEvenementPcV2.ChampNationalite, "") { Modifiable = motif is null },
                new(CasierEvenementPcV2.ChampNomPere, "") { Modifiable = motif is null }, new(CasierEvenementPcV2.ChampPrenomsPere, "") { Modifiable = motif is null },
                new(CasierEvenementPcV2.ChampNomMere, "") { Modifiable = motif is null }, new(CasierEvenementPcV2.ChampPrenomsMere, "") { Modifiable = motif is null },
            ]),
            // Le courrier judiciaire (lot 30, 09/12/2026 ; CourrierJudiciairePcV2.cs, RIG v2 : ETP_COURRIER_RECLAMATION) : les modèles proposés pour la PC ou
            // la prévention, puis le courrier choisi et son destinataire.
            new SectionFiche(CourrierJudiciairePcV2.Section,
            [
                new(CourrierJudiciairePcV2.ChampModeles, "") { Colonnes = ["Code", "Courrier", "Destinataire"], Lignes = await CourrierJudiciairePcV2.LignesAsync(baseGreffe, p, ct) },
                new(CourrierJudiciairePcV2.ChampCourrier, "") { Modifiable = motif is null },
                new(CourrierJudiciairePcV2.ChampDestinataire, "") { Modifiable = motif is null },
                // Le destinataire « AUTRE » (lot 30b du 09/12/2026 ; OPE_COURRIER_RECLAMATION.cs:214-218, :331-358).
                new(CourrierJudiciairePcV2.ChampDesignationAutre, "") { Modifiable = motif is null },
                new(CourrierJudiciairePcV2.ChampAdresseAutre, "") { Modifiable = motif is null },
                new(CourrierJudiciairePcV2.ChampCourrielAutre, "") { Modifiable = motif is null },
                new(CourrierJudiciairePcV2.ChampAutresCourriers, "") { Modifiable = motif is null },
                new(PiecesAffaireV2.ChampPieces, "") { Colonnes = ["N°", "Pièce", "Nature", "Reçue le"], Lignes = await PiecesAffaireV2.LignesAsync(baseGreffe, new(null, p.Pc ? p.Id : null, p.Pc ? null : p.Id), ct) },
                new(PiecesAffaireV2.ChampAEnvoyer, "") { Modifiable = motif is null },
            ]),
            // Les établissements de la PC ou de la prévention (lot 30 du 08/12/2026 ; lot 48 du 10/12/2026 : tous les champs de l'étape, l'ajout, l'effacement) :
            // le tableau, dont la ligne COCHÉE désigne l'établissement à modifier (Choix), puis ses saisies (EtablissementsPcV2.cs ; RIG v2 : ETP_ETABLISSEMENT_PC).
            new SectionFiche(EtablissementsPcV2.Section,
            [
                new(EtablissementsPcV2.ChampEtablissements, "") { Colonnes = EtablissementsPcV2.Colonnes,
                    Lignes = EtablissementsPcV2.Lignes(await EtablissementsPcV2.LireAsync(baseGreffe, null, p, ct)), Choix = EtablissementsPcV2.ChampNumero },
                .. new[] { EtablissementsPcV2.ChampNumero, EtablissementsPcV2.ChampAjouter, EtablissementsPcV2.ChampTypeAdresse, EtablissementsPcV2.ChampAdresse,
                           EtablissementsPcV2.ChampCommercial, EtablissementsPcV2.ChampDebut, EtablissementsPcV2.ChampFin, EtablissementsPcV2.ChampSalaries,
                           EtablissementsPcV2.ChampNic, EtablissementsPcV2.ChampEnseigne, EtablissementsPcV2.ChampSigle, EtablissementsPcV2.ChampNomCommercial,
                           EtablissementsPcV2.ChampActivite, EtablissementsPcV2.ChampNaf, EtablissementsPcV2.ChampOrigineFonds, EtablissementsPcV2.ChampTexteOrigine,
                           EtablissementsPcV2.ChampModeExploitation, EtablissementsPcV2.ChampTexteExploitation, EtablissementsPcV2.ChampCodeGreffe,
                           EtablissementsPcV2.ChampGestionHr, EtablissementsPcV2.ChampEffacer }
                    .Select(c => new ChampFiche(c, c == EtablissementsPcV2.ChampAjouter ? FormeLigne.Case(false) : "") { Modifiable = motif is null }),
            ]),
            // Les dirigeants de la PC ou de la prévention (lot 48 du 10/12/2026 ; DirigeantsPcV2.cs, RIG v2 : ETP_DIRIGEANTS_PC) : la ligne COCHÉE désigne le
            // dirigeant à réécrire ou supprimer ; « Dirigeants à ajouter », un par ligne.
            new SectionFiche(DirigeantsPcV2.Section,
            [
                new(DirigeantsPcV2.ChampTableau, "") { Colonnes = DirigeantsPcV2.Colonnes,
                    Lignes = DirigeantsPcV2.Lignes(await DirigeantsPcV2.LireAsync(baseGreffe, null, p, ct)), Choix = DirigeantsPcV2.ChampCode },
                new(DirigeantsPcV2.ChampCode, "") { Modifiable = motif is null },
                new(DirigeantsPcV2.ChampNouvelleSaisie, "") { Modifiable = motif is null },
                new(DirigeantsPcV2.ChampSupprimer, FormeLigne.Case(false)) { Modifiable = motif is null },
                new(DirigeantsPcV2.ChampAjouts, "") { Modifiable = motif is null },
            ]),
            // Les chiffres (lot 30) : une ligne de v2.CHIFFRES_PC ; vides tant qu'elle n'existe pas. Modifiables comme le reste de la fiche (motif absent).
            new SectionFiche(SectionChiffres,
            [
                .. Chiffres.Select(c => new ChampFiche(c.Libelle, ChiffreAffiche(c, chiffres?.Valeurs.GetValueOrDefault(c.Colonne))) { Modifiable = motif is null }),
                // La liste « Autre chiffre » (lot 48 du 10/12/2026, AutresChiffresPcV2.cs ; OPE_AUTRE_CHIFFRE) : la ligne COCHÉE désigne l'autre chiffre à modifier
                // ou supprimer ; sans ligne cochée, les saisies ajoutent un autre chiffre.
                new(AutresChiffresPcV2.ChampTableau, "") { Colonnes = AutresChiffresPcV2.Colonnes,
                    Lignes = AutresChiffresPcV2.Lignes(await AutresChiffresPcV2.LireAsync(baseGreffe, null, p, ct)), Choix = AutresChiffresPcV2.ChampNumero },
                .. AutresChiffresPcV2.Champs.Select(c => new ChampFiche(c, c == AutresChiffresPcV2.ChampSupprimer ? FormeLigne.Case(false) : "") { Modifiable = motif is null }),
            ]),
            new SectionFiche(SectionNotes,
            [
                new(ChampNotesExistantes, "")
                {
                    Colonnes = ["N°", "Date", "Origine", "Texte"],
                    Lignes = [.. (await NotesProcedureAsync(baseGreffe, null, p, ct)).Select((x, k) => new[]
                        { (k + 1).ToString(CultureInfo.InvariantCulture), FormeLigne.Date(x.Date), x.Origine, x.Texte })],
                },
                // Une note à la fois (comme la note de l'instance, LecteurInstanceJudiciaire.cs) : n° vide pour en ajouter une, son n° pour la modifier ou la supprimer.
                .. new[] { ChampNumNote, ChampDateNote, ChampOrigineNote, ChampTexteNote, ChampSupprimerNote }
                    .Select(c => new ChampFiche(c, c == ChampSupprimerNote ? FormeLigne.Case(false) : "") { Modifiable = motif is null }),
            ]),
            // Les éléments d'actif de la PC (lot 30 du plan-0b5d53ce, 07/12/2026) : une ligne de v2.ELEMENT_ACTIF par élément, ses saisies une à la fois
            // (ElementsActifsPcV2.cs ; RIG v2 : ETP_ELEMENTS_ACTIFS, PROC_MPC.cs:332-336). Une prévention n'en a pas : rien n'est modifiable.
            new SectionFiche(ElementsActifsPcV2.Section,
            [
                new(ElementsActifsPcV2.ChampTableau, "") { Colonnes = ["N°", "Date limite de l'offre"], Lignes = ElementsActifsPcV2.Lignes(await ElementsActifsPcV2.LireAsync(baseGreffe, null, p, ct)) },
                new(ElementsActifsPcV2.ChampNumero, "") { Modifiable = motif is null && p.Pc },
                new(ElementsActifsPcV2.ChampDate, "") { Modifiable = motif is null && p.Pc },
                new(ElementsActifsPcV2.ChampSupprimer, FormeLigne.Case(false)) { Modifiable = motif is null && p.Pc },
            ]),
            // Les informations de diffusion de la PC (lot 30 du 07/12/2026 ; DiffusionPcV2.cs, RIG v2 : OPE_PROCEDURE_COLLECTIVE.cs:179-205). Une prévention
            // ne les porte pas : rien n'y est modifiable.
            new SectionFiche(DiffusionPcV2.Section,
            [
                new(DiffusionPcV2.ChampNonDiffusable, FormeLigne.Case(p.NonDiffusable)) { Modifiable = motif is null && p.Pc },
                new(DiffusionPcV2.ChampMinitel, p.InfoMinitel) { Modifiable = motif is null && p.Pc },
                new(DiffusionPcV2.ChampNomDebiteur, p.NomDebiteurPrincipal) { Modifiable = motif is null && p.Pc },
            ]),
            // La notification reçue d'un autre greffe (lot 48 du 10/12/2026 ; RIG v2 : ETP_NOTIF_JUD_INFO, en mode MPC seulement, PROC_MPC.cs:375-379) : son n°,
            // acceptée ou refusée (le motif du rejet exigé), traitée par EcrivainProceduresCollectives.
            new SectionFiche(SectionNotification,
            [
                new(ChampNumeroNotification, "") { Modifiable = motif is null && p.Pc },
                new(ChampDecisionNotification, "") { Modifiable = motif is null && p.Pc },
                new(ChampMotifRejet, "") { Modifiable = motif is null && p.Pc },
            ]),
            new SectionFiche(SectionFacturation,
            [
                new(ChampFacturation, p.Facturable ? p.InfoFacturable : $"Non facturée : {p.PourquoiPasFacturee}."),
                Saisie(FacturationV2.ChampModeFacturation), Saisie(FacturationV2.ChampClient), Saisie(FacturationV2.ChampExpedition),
                Saisie(FacturationV2.ChampRienAFacturer), Saisie(FacturationV2.ChampImpressionFacture), Saisie(ChampTiersPayeurFacture), Saisie(FacturationV2.ChampArticles), Saisie(FacturationV2.ChampMode), Saisie(FacturationV2.ChampMontant),
                Saisie(FacturationV2.ChampBanque), Saisie(FacturationV2.ChampPayeur), Saisie(FacturationV2.ChampRecu),
            ]),
        ])
        {
            LectureSeule = motif is not null,
            Motif = motif,
        };
    }
}
