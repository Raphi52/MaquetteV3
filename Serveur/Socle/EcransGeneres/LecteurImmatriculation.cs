using Microsoft.Data.SqlClient;
using RigV3.Contrats.EcransGeneres;

namespace RigV3.Serveur.Socle.EcransGeneres;

/// <summary>
/// « Immatriculation d'une société » (PROC_IMMAT, processus B1_C de RIG v2) : les demandes d'immatriculation principale de société par
/// création du greffe, arrivées au guichet ou venues du guichet unique (INPI). Mode d'emploi des lecteurs : LecteurEcran.cs. Plan-0b5d53ce,
/// lot 11 (03/12/2026).
///
/// SOURCE (ancien RIG) : la formalite est une DEMANDE (v2.DEMANDE, DMND_CODE_PROSS = « B1_C », categorie 842 de RIG_DEV) que le moteur VB6
/// saisit (ULT_E_RCS_INIT.cls:76-213 : la demande est l'entree du processus). Lu dans RIG_DEV le 03/12/2026 : 50 440 demandes B1_C, etats
/// V 47 964, O 1 797, T 616, Q 43, N 18, I et X 1 ; une demande du guichet unique porte son numero de liaison INPI (DMND_NUM_LIAISON
/// « J0022… », repris dans son nom : « A PLUS DANS LE BUS J00228162442 »). Validee, elle porte son dossier (DMND_ID_DSRCS -> rec.DossierRcs ->
/// rec.Entreprise) et son numero de gestion (DMND_NUM_INDICATIF).
///
/// FILTRES : le code B1_C ; une demande supprimee (X) n'est pas une ligne. Ordre : ce qui reste a faire (arrivee, qualifiee, reservee),
/// puis ce qui est commence, les reclamations, enfin ce qui est clos ; dans chaque bloc, la plus recente en tete.
///
/// REGLE D'ETAT (DMND_ETAT_DEMANDE -> etats du descripteur, Pont/EcransGeneres/Formalites.cs ; marches 0 a 8 obligatoires) :
///   A, Q, R      -> AFaire « À saisir » : aucune marche ;
///   I, autre     -> EnCours « En cours » : la demande (0), le dossier (1) s'il est deja rattache ;
///   N, W         -> EnAttente « Réclamation » : la demande et la reclamation (0, 10) -- « en réclamation » ou « en attente » ;
///   V, T         -> Validee « Immatriculée » : toutes les marches obligatoires (0 a 8) ;
///   O            -> Rejetee « Refusée » : la demande et le refus (0, 10).
/// </summary>
internal sealed class LecteurImmatriculation : ILecteurEcran
{
    public string Procedure => "PROC_IMMAT";

    /// <summary>Le code processus de RIG v2 que cet ecran saisit.</summary>
    internal const string CodeProcessus = "B1_C";

    // fix-ok: mesuré le 04/12/2026 -- la liste ne montrait que WHERE DMND_CODE_PROSS = 'B1_C' ; la demande de transfert 7035361 de l'extrait RIG_DEV
    // (DMND_CODE_PROSS = B1_T, MODELE_PROCESSUS 964) n'apparaissait donc jamais. Le code B1_T est lu ici, la requête le retient.
    /// <summary>Le code processus de RIG v2 d'une immatriculation par transfert (MODELE_PROCESSUS 964, « Immatriculation principale société commerciale avec transfert »).</summary>
    internal const string CodeTransfert = "B1_T";

    /// <summary>Les groupes du descripteur, au mot pres.</summary>
    internal const string Guichet = "Guichet", GuichetUnique = "Guichet unique (INPI)";

    private const string Requete = """
        SELECT TOP (@plafond)
               d.DMND_ID_DMND, d.DMND_NUM_DEMANDE, d.DMND_NOM, d.DMND_ETAT_DEMANDE, d.DMND_NUM_LIAISON, d.DMND_DATE_CREATION,
               d.DMND_DATE_VALIDATION, d.DMND_CODE_PROSS, s.NumeroGestion, s.Siren, s.DateImmatriculation, e.Denomination,
               COUNT(*) OVER () AS Total
        FROM v2.DEMANDE AS d
        LEFT JOIN rec.DossierRcs AS s ON s.Id = d.DMND_ID_DSRCS
        LEFT JOIN rec.Entreprise AS e ON e.Id = s.IdEntreprise
        WHERE d.DMND_CODE_PROSS IN ('B1_C', 'B1_T') AND d.DMND_ETAT_DEMANDE <> 'X'
        ORDER BY CASE WHEN d.DMND_ETAT_DEMANDE IN ('A', 'Q', 'R') THEN 0
                      WHEN d.DMND_ETAT_DEMANDE IN ('N', 'W') THEN 2
                      WHEN d.DMND_ETAT_DEMANDE IN ('V', 'T', 'O') THEN 3
                      ELSE 1 END,
                 d.DMND_DATE_CREATION DESC, d.DMND_ID_DMND DESC
        """;

    public Task<LignesLues> LireAsync(SqlConnection baseGreffe, DateTime aujourdhui, int plafond, CancellationToken ct)
        => LectureEcran.LireAsync(baseGreffe, Requete, Ligne, ct, new SqlParameter("@plafond", plafond));

    /// <summary>Les marches obligatoires d'une B1_C du descripteur (0 a 10 sauf la marche « Transfert » 4 : de « Demande reçue » a « Facturation »,
    /// « Éditions » exclue, « Bénéficiaires effectifs » compris).</summary>
    internal static readonly int[] Obligatoires = [0, 1, 2, 3, 5, 6, 7, 8, 9, 10];

    /// <summary>La marche « Transfert depuis un autre ressort » du descripteur (B1_T) : obligatoire pour un transfert, rien pour une création.</summary>
    internal const int MarcheTransfert = 4;

    /// <summary>Les marches obligatoires d'une B1_T : celles d'une B1_C, plus la marche « Transfert ».</summary>
    internal static readonly int[] ObligatoiresTransfert = [0, 1, 2, 3, 4, 5, 6, 7, 8, 9, 10];

    /// <summary>La marche « Réclamation ou refus » du descripteur.</summary>
    internal const int MarcheReclamation = 12;

    private static LigneLue Ligne(SqlDataReader r)
    {
        var etatV2 = FormeLigne.Texte(r, "DMND_ETAT_DEMANDE");
        var avecDossier = FormeLigne.Texte(r, "NumeroGestion").Length > 0;
        var transfert = FormeLigne.Texte(r, "DMND_CODE_PROSS") == CodeTransfert;
        var (etat, faites) = Etat(etatV2, avecDossier, transfert);
        var gestion = FormeLigne.NumeroGestion(FormeLigne.Texte(r, "NumeroGestion"));
        var liaison = FormeLigne.Texte(r, "DMND_NUM_LIAISON");
        var creee = FormeLigne.DateDe(r, "DMND_DATE_CREATION");
        var close = FormeLigne.DateDe(r, "DMND_DATE_VALIDATION") ?? creee;
        var quand = etat switch
        {
            "Validee" => $"immatriculée le {FormeLigne.Date(FormeLigne.DateDe(r, "DateImmatriculation") ?? close)}",
            "EnAttente" => etatV2 == "W" ? "en attente" : "en réclamation",
            "Rejetee" => $"refusée le {FormeLigne.Date(close)}",
            _ => creee is null ? "" : $"reçue le {FormeLigne.Date(creee)}",
        };
        var siren = FormeLigne.Siren(FormeLigne.Texte(r, "Siren"));
        var precisions = FormeLigne.Joindre(
            gestion.Length > 0 ? $"Dossier {gestion}" : $"Demande {FormeLigne.Texte(r, "DMND_NUM_DEMANDE")}",
            transfert ? "transfert depuis un autre ressort" : null,
            siren.Length > 0 ? $"SIREN {siren}" : null, quand);
        var nom = FormeLigne.Texte(r, "Denomination") is { Length: > 0 } denomination ? denomination
                : FormeLigne.Texte(r, "DMND_NOM") is { Length: > 0 } nomDemande ? nomDemande
                : $"Demande {FormeLigne.Texte(r, "DMND_NUM_DEMANDE")}";
        return new LigneLue(nom, precisions, Origine(liaison), etat, faites) { Id = FormeLigne.Texte(r, "DMND_ID_DMND") };
    }

    /// <summary>Le groupe : une demande du guichet unique porte le numero de liaison INPI (« J… »).</summary>
    internal static string Origine(string liaison) => liaison.StartsWith('J') ? GuichetUnique : Guichet;

    /// <summary>La regle d'etat (en tete du fichier). Une B1_T validee a sa marche « Transfert » faite en plus des obligatoires.</summary>
    internal static (string Etat, int[] Faites) Etat(string etatV2, bool avecDossier, bool transfert = false) => etatV2 switch
    {
        "A" or "Q" or "R" => ("AFaire", []),
        "V" or "T" => ("Validee", transfert ? ObligatoiresTransfert : Obligatoires),
        "N" or "W" => ("EnAttente", [0, MarcheReclamation]),
        "O" => ("Rejetee", [0, MarcheReclamation]),
        _ => ("EnCours", avecDossier ? [0, 1] : [0]),
    };
}
