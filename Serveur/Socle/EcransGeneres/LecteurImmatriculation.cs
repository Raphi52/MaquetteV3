using Microsoft.Data.SqlClient;
using RigV3.Contrats.EcransGeneres;

namespace RigV3.Serveur.Socle.EcransGeneres;

/// <summary>
/// « Immatriculation d'une société » (PROC_IMMAT, processus B1_C de RIG v2) : les demandes d'immatriculation principale de société par
/// création du greffe, arrivées au guichet ou venues du guichet unique (INPI). Mode d'emploi des lecteurs : LecteurEcran.cs. Plan-0b5d53ce,
/// lot 11 (03/12/2026).
///
/// SOURCE (ancien RIG) : la formalite est une DEMANDE (rcs.Demande, DMND_CODE_PROSS = « B1_C », categorie 842 de RIG_DEV) que le moteur VB6
/// saisit (ULT_E_RCS_INIT.cls:76-213 : la demande est l'entree du processus). Lu dans RIG_DEV le 03/12/2026 : 50 440 demandes B1_C, etats
/// V 47 964, O 1 797, T 616, Q 43, N 18, I et X 1 ; une demande du guichet unique porte son numero de liaison INPI (DMND_NUM_LIAISON
/// « J0022… », repris dans son nom : « A PLUS DANS LE BUS J00228162442 »). Validee, elle porte son dossier (DMND_ID_DSRCS -> rcs.Dossier ->
/// rcs.Identite) et son numero de gestion (DMND_NUM_INDICATIF).
///
/// FILTRES : les codes B1_C et B1_T (une immatriculation par transfert, lot 29), D1 et D1_T (une société civile, lot 3 du plan-9ec7f16d) ; une demande supprimee (X) n'est pas une ligne. Une
/// demande A1_C (commerçant) n'est pas une ligne ici : elle est celle de l'écran « Immatriculation d'un commerçant » (LecteurImmatriculationCommercant,
/// plus bas) ; saisie ici, son refus nomme cet écran (EcrivainImmatriculation.RefusCode).
/// Ordre : ce qui reste a faire (arrivee, qualifiee, reservee), puis ce qui est commence, les reclamations, enfin ce qui est clos ; dans
/// chaque bloc, la plus recente en tete.
///
/// REGLE D'ETAT (DMND_ETAT_DEMANDE -> etats du descripteur, Pont/EcransGeneres/Formalites.cs ; marches numerotees comme le descripteur :
/// la marche « Transfert » (4) n'est obligatoire que pour une B1_T) :
///   A, Q, R      -> AFaire « À saisir » : aucune marche ;
///   I, autre     -> EnCours « En cours » : la demande (0), le dossier (1) s'il est deja rattache ;
///   N, W         -> EnAttente « Réclamation » : la demande et la reclamation (0, 12) -- « en réclamation » ou « en attente » ;
///   V, T         -> Validee « Immatriculée » : toutes les marches obligatoires (0 a 10, 4 pour une B1_T) ;
///   O            -> Rejetee « Refusée » : la demande et le refus (0, 12).
/// </summary>
internal sealed class LecteurImmatriculation : ILecteurEcran
{
    public string Procedure => "PROC_IMMAT";

    /// <summary>Le code processus de RIG v2 que cet ecran saisit.</summary>
    internal const string CodeProcessus = "B1_C";

    // fix-ok: cause mesurée sur le banc (Jeux/PROC_IMMAT.sql, demande 1101014 « IMMAT11 UN TRANSFERT », code B1_T) : la requête ne retenait que
    // DMND_CODE_PROSS = 'B1_C' (Requete, ligne 45 avant ce lot), donc une demande de transfert n'apparaissait jamais dans la liste.
    /// <summary>Le code processus d'une immatriculation par transfert (B1_T, MODELE_PROCESSUS 964 : « Immatriculation principale société
    /// commerciale avec transfert »). Même demande du guichet unique, avec l'ancien ressort (marche « Transfert depuis un autre ressort »).
    /// Lu dans l'extrait RIG_DEV de la demande 7035361 (conv-687, 04/12/2026).</summary>
    internal const string CodeTransfert = "B1_T";

    /// <summary>Le code processus de l'immatriculation d'un commerçant (A1_C, MODELE_PROCESSUS 875 : « Immatriculation principale personne physique
    /// - création ») : son écran est « Immatriculation d'un commerçant » (<see cref="LecteurImmatriculationCommercant"/>).</summary>
    internal const string CodeCommercant = "A1_C";

    /// <summary>Le code processus d'une immatriculation secondaire de société (B2, MODELE_PROCESSUS 967, catégorie 847 « B2 Immatriculation secondaire
    /// d'une société commerciale ») : son écran est « Immatriculation secondaire d'une société » (<see cref="LecteurImmatriculationSecondaire"/>).
    /// Et celui de la transformation d'une immatriculation secondaire en principale (MB2B1, MODELE_PROCESSUS 1189, catégorie 1013 « Transformation
    /// d'un B2 en B1 ») : une ligne de cet écran, saisie comme un transfert (marche « Transfert depuis un autre ressort »). Lot 34, relevé RIG_DEV
    /// du 09/12/2026 : 427 B2 créées depuis 2025 (371 validées), 45 MB2B1 (35 validées), toutes venues du guichet unique sauf une B2.</summary>
    internal const string CodeSecondaire = "B2", CodeTransformation = "MB2B1";

    /// <summary>Lot 3 du plan-9ec7f16d (22/12/2026). La société civile, création et transfert (D1 et D1_T, MODELE_PROCESSUS 1012 et 1013) : des lignes de
    /// cet écran, saisies comme une B1_C et une B1_T. Le transfert d'un commerçant et l'EIRL d'un non-commerçant (A1_T et I1, modèles 877 et 1741) :
    /// des lignes de l'écran du commerçant. L'agent commercial (IAC, modèle 1077) : son écran (<see cref="LecteurImmatriculationAgent"/>).</summary>
    internal const string CodeCivile = "D1", CodeCivileTransfert = "D1_T", CodeCommercantTransfert = "A1_T", CodeEirl = "I1", CodeAgentCommercial = "IAC";

    /// <summary>Lot 11 du plan-30d57fd7 (30/12/2026). Une société ou un commerçant qui reprend un fonds : acheté ou apporté (B1_A, A1_A), loué (B1_L, A1_L ; A1_L aussi pour une donation), et leurs transferts
    /// (B1_TA, B1_TL). Et le groupement d'intérêt économique (C1) : des lignes des mêmes écrans (EcrivainImmatriculation.Fonds.cs).</summary>
    internal const string CodeAchat = "B1_A", CodeLocation = "B1_L", CodeTransfertAchat = "B1_TA", CodeTransfertLocation = "B1_TL", CodeGroupement = "C1", CodeCommercantAchat = "A1_A", CodeCommercantLocation = "A1_L";

    /// <summary>Les groupes du descripteur, au mot pres.</summary>
    internal const string Guichet = "Guichet", GuichetUnique = "Guichet unique (INPI)";

    private const string Requete = """
        SELECT TOP (@plafond)
               d.Id AS DMND_ID_DMND, d.NumeroDemande AS DMND_NUM_DEMANDE, d.Nom AS DMND_NOM, d.Etat AS DMND_ETAT_DEMANDE, d.NumeroLiaison AS DMND_NUM_LIAISON, d.CreeLe AS DMND_DATE_CREATION,
               d.ValideeLe AS DMND_DATE_VALIDATION, d.CodeFonction AS DMND_CODE_PROSS, s.NumeroGestion, s.Siren, s.DateImmatriculation, e.Denomination,
               COUNT(*) OVER () AS Total
        FROM rcs.DemandeLiee AS d
        LEFT JOIN rcs.Dossier AS s ON s.Id = d.IdDossier
        LEFT JOIN rcs.Identite AS e ON e.Id = s.IdIdentite
        WHERE d.CodeFonction IN ('B1_C', 'B1_T', 'MB2B1', 'D1', 'D1_T', 'B1_A', 'B1_L', 'B1_TA', 'B1_TL', 'C1') AND d.Etat <> 'X'
        ORDER BY CASE WHEN d.Etat IN ('A', 'Q', 'R') THEN 0
                      WHEN d.Etat IN ('N', 'W') THEN 2
                      WHEN d.Etat IN ('V', 'T', 'O') THEN 3
                      ELSE 1 END,
                 d.CreeLe DESC, d.Id DESC
        """;

    public Task<LignesLues> LireAsync(SqlConnection baseGreffe, DateTime aujourdhui, int plafond, CancellationToken ct)
        => LectureEcran.LireAsync(baseGreffe, Requete, Ligne, ct, new SqlParameter("@plafond", plafond));

    /// <summary>Les marches obligatoires d'une B1_C du descripteur (0 a 12 sauf « Fonds repris » 4, « Précédent exploitant » 5 et « Transfert » 6 : de « Demande reçue » a « Facturation »,
    /// « Éditions » exclue, « Bénéficiaires effectifs » compris).</summary>
    internal static readonly int[] Obligatoires = [0, 1, 2, 3, 7, 8, 9, 10, 11, 12];

    /// <summary>La marche « Transfert depuis un autre ressort » du descripteur (B1_T) : obligatoire pour un transfert, sans objet pour une création.</summary>
    internal const int MarcheTransfert = 6;

    /// <summary>Les marches obligatoires d'une B1_T : celles d'une B1_C, plus la marche « Transfert », sans « Bénéficiaires effectifs » (9) : au modèle
    /// B1_T, BEEFFECTIF est facultatif (RIG_DEV : 1 529 des 3 024 B1_T validées en portent une).</summary>
    internal static readonly int[] ObligatoiresTransfert = [0, 1, 2, 3, 6, 7, 8, 10, 11, 12];

    /// <summary>La marche « Premier exercice » : faite pour une société commerciale, pas annoncée faite pour une société civile (1 414 des 1 511 D1 de
    /// RIG_DEV n'ont pas d'exercice).</summary>
    internal const int MarcheExercice = 11;

    /// <summary>La marche « Réclamation ou refus » du descripteur (la 16e).</summary>
    internal const int MarcheReclamation = 15;

    private static LigneLue Ligne(SqlDataReader r)
    {
        var etatV2 = FormeLigne.Texte(r, "DMND_ETAT_DEMANDE");
        var avecDossier = FormeLigne.Texte(r, "NumeroGestion").Length > 0;
        var transformation = FormeLigne.Texte(r, "DMND_CODE_PROSS") == CodeTransformation;
        var transfert = transformation || FormeLigne.Texte(r, "DMND_CODE_PROSS") is CodeTransfert or CodeCivileTransfert or CodeTransfertAchat or CodeTransfertLocation;
        var civile = FormeLigne.Texte(r, "DMND_CODE_PROSS") is CodeCivile or CodeCivileTransfert;
        var (etat, faites) = Etat(etatV2, avecDossier, transfert, civile);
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
            civile ? "société civile" : null,
            transformation ? "transformation d'une immatriculation secondaire" : transfert ? "transfert depuis un autre ressort" : null,
            siren.Length > 0 ? $"SIREN {siren}" : null, quand);
        var nom = FormeLigne.Texte(r, "Denomination") is { Length: > 0 } denomination ? denomination
                : FormeLigne.Texte(r, "DMND_NOM") is { Length: > 0 } nomDemande ? nomDemande
                : $"Demande {FormeLigne.Texte(r, "DMND_NUM_DEMANDE")}";
        return new LigneLue(nom, precisions, Origine(liaison), etat, faites) { Id = FormeLigne.Texte(r, "DMND_ID_DMND") };
    }

    /// <summary>Le groupe : une demande du guichet unique porte le numero de liaison INPI (« J… »).</summary>
    internal static string Origine(string liaison) => liaison.StartsWith('J') ? GuichetUnique : Guichet;

    /// <summary>La regle d'etat (en tete du fichier). Une B1_T validee a sa marche « Transfert » faite en plus des obligatoires.</summary>
    internal static (string Etat, int[] Faites) Etat(string etatV2, bool avecDossier, bool transfert = false, bool civile = false) => etatV2 switch
    {
        "A" or "Q" or "R" => ("AFaire", []),
        "V" or "T" => ("Validee", [.. (transfert ? ObligatoiresTransfert : Obligatoires).Where(m => !civile || m != MarcheExercice)]),
        "N" or "W" => ("EnAttente", [0, MarcheReclamation]),
        "O" => ("Rejetee", [0, MarcheReclamation]),
        _ => ("EnCours", avecDossier ? [0, 1] : [0]),
    };
}

/// <summary>
/// « Immatriculation d'un commerçant » (PROC_IMMATPP, processus A1_C de RIG v2, lot 29 du plan-0b5d53ce, 08/12/2026) : les demandes
/// d'immatriculation principale d'une personne physique par création, arrivées au guichet ou venues du guichet unique (INPI). Même règle
/// d'ordre, de groupes et d'états que les sociétés (LecteurImmatriculation, plus haut), sur les marches de l'écran du commerçant
/// (Pont/EcransGeneres/Formalites.cs) : 0 « Demande reçue », 1 « Dossier RCS », 2 « Commerçant », 3 « Établissement principal »,
/// 4 « Transfert depuis un autre ressort » (une A1_T seulement), 5 « Activité », 6 « Facturation » (obligatoires), 7 « Éditions »,
/// 8 « Réclamation ou refus ». S'y ajoutent, au lot 3 du plan-9ec7f16d, les transferts (A1_T) et les EIRL (I1).
/// Lu dans RIG_DEV le 08/12/2026 (relevé du chef conv-687) : 5 648 A1_C créées depuis 2025 -- V 3 760, O 1 704, N 98, Q 84, I 2 ; une demande du
/// guichet unique porte son numéro de liaison (« Lais Zeghoubi J00261560692 », demande 7035488) ; validée, son dossier A1 et son entreprise
/// (désignation « ZEGHOUBI Lais »).
/// </summary>
internal sealed class LecteurImmatriculationCommercant() : LecteurDemandesFormalite("PROC_IMMATPP",
    [LecteurImmatriculation.CodeCommercant, LecteurImmatriculation.CodeCommercantTransfert, LecteurImmatriculation.CodeEirl, LecteurImmatriculation.CodeCommercantAchat, LecteurImmatriculation.CodeCommercantLocation], Obligatoires, MarcheReclamation, "immatriculé")
{
    /// <summary>Les marches obligatoires de l'écran du commerçant (0 à 8 sauf le fonds repris, 4 et 5, et le transfert, 6), la marche « Transfert depuis un autre ressort » (6), faite
    /// pour une A1_T seulement, et la marche « Réclamation ou refus » (10).</summary>
    internal static readonly int[] Obligatoires = [0, 1, 2, 3, 7, 8];
    internal const int MarcheTransfert = 6, MarcheReclamation = 10;

    protected override int[] Faites(string code) =>
        code == LecteurImmatriculation.CodeCommercantTransfert ? [.. Obligatoires.Append(MarcheTransfert).Order()] : Obligatoires;

    protected override string? Precision(string code) => code switch
    {
        LecteurImmatriculation.CodeCommercantTransfert => "transfert depuis un autre ressort",
        LecteurImmatriculation.CodeEirl => "EIRL",
        _ => null,
    };
}

/// <summary>
/// « Immatriculation d'un agent commercial » (PROC_IMMATAC, processus IAC de RIG v2, lot 3 du plan-9ec7f16d, 22/12/2026) : les demandes d'immatriculation
/// au registre spécial des agents commerciaux. Même règle que les commerçants, sur les marches de l'écran (Pont/EcransGeneres/FormalitesAgent.cs) :
/// 0 « Demande reçue », 1 « Dossier RCS », 2 « Agent commercial », 3 « Établissement principal », 4 « Activité », 5 « Facturation » (obligatoires),
/// 6 « Éditions », 7 « Réclamation ou refus ». Relevé RIG_DEV du 22/12/2026 : 624 IAC créées depuis 2025 -- V 422, O 174, N 11, Q 11, X 3, I 2, W 1.
/// </summary>
internal sealed class LecteurImmatriculationAgent() : LecteurDemandesFormalite("PROC_IMMATAC", [LecteurImmatriculation.CodeAgentCommercial], Obligatoires,
                                                                                MarcheReclamation, "immatriculé")
{
    internal static readonly int[] Obligatoires = [0, 1, 2, 3, 4, 5];
    internal const int MarcheReclamation = 7;
}

/// <summary>
/// « Immatriculation secondaire d'une société » (PROC_IMMATSEC, processus B2 de RIG v2, lot 34 du plan-0b5d53ce, 10/12/2026) : les demandes
/// d'immatriculation secondaire d'une société immatriculée dans un autre greffe (un établissement secondaire dans le ressort), arrivées au guichet
/// ou venues du guichet unique (INPI). Même règle que les commerçants, sur les marches de l'écran (Pont/EcransGeneres/Formalites.cs) : 0 « Demande
/// reçue », 1 « Dossier RCS », 2 « Entreprise », 3 « Immatriculation principale », 4 « Établissement secondaire », 5 « Activité », 6 « Facturation »
/// (obligatoires), 7 « Éditions », 8 « Réclamation ou refus ». Relevé RIG_DEV du 09/12/2026 (chef conv-687, lot34\q-b2-rigdev.txt) : 427 B2 créées
/// depuis 2025 -- V 371, O 51, Q 3, N 1, W 1 ; validée, son dossier B2 et son entreprise (D2608300552 : dossier 2026B00882, NOW CONNECTED).
/// </summary>
internal sealed class LecteurImmatriculationSecondaire() : LecteurDemandesFormalite("PROC_IMMATSEC", [LecteurImmatriculation.CodeSecondaire, "C2", "D2"], Obligatoires,
                                                                                     MarcheReclamation, "immatriculée")
{
    /// <summary>Les marches obligatoires de l'écran de l'immatriculation secondaire (0 à 6) et la marche « Réclamation ou refus » (8).</summary>
    internal static readonly int[] Obligatoires = [0, 1, 2, 3, 4, 5, 6];
    internal const int MarcheReclamation = 8;
}

/// <summary>Les demandes des formalités d'immatriculation (codes processus de RIG v2) d'un écran à elles : commerçant (A1_C, A1_T, I1), agent commercial
/// (IAC), immatriculation secondaire (B2). Ordre, groupes et états de LecteurImmatriculation ; une demande supprimée (X) n'est pas une ligne.</summary>
internal abstract class LecteurDemandesFormalite(string procedure, string[] codes, int[] obligatoires, int marcheReclamation, string immatricule) : ILecteurEcran
{
    public string Procedure => procedure;

    /// <summary>Les marches faites d'une demande validée de ce code ; les obligatoires, sauf un code qui a la sienne.</summary>
    protected virtual int[] Faites(string code) => obligatoires;

    /// <summary>Ce qui distingue ce code des autres du même écran ; null pour le cas courant.</summary>
    protected virtual string? Precision(string code) => null;

    /// <summary>Vrai : une demande validée l'est à SA date (une radiation), pas à celle de l'immatriculation du dossier.</summary>
    protected virtual bool DateDeLaDemande => false;

    private const string Requete = """
        SELECT TOP (@plafond)
               d.Id AS DMND_ID_DMND, d.NumeroDemande AS DMND_NUM_DEMANDE, d.Nom AS DMND_NOM, d.Etat AS DMND_ETAT_DEMANDE, d.NumeroLiaison AS DMND_NUM_LIAISON, d.CreeLe AS DMND_DATE_CREATION,
               d.ValideeLe AS DMND_DATE_VALIDATION, d.CodeFonction AS DMND_CODE_PROSS, s.NumeroGestion, s.Siren, s.DateImmatriculation, e.Denomination,
               COUNT(*) OVER () AS Total
        FROM rcs.DemandeLiee AS d
        LEFT JOIN rcs.Dossier AS s ON s.Id = d.IdDossier
        LEFT JOIN rcs.Identite AS e ON e.Id = s.IdIdentite
        WHERE d.CodeFonction IN (/*codes*/) AND d.Etat <> 'X'/*filtres*/
        ORDER BY CASE WHEN d.Etat IN ('A', 'Q', 'R') THEN 0
                      WHEN d.Etat IN ('N', 'W') THEN 2
                      WHEN d.Etat IN ('V', 'T', 'O') THEN 3
                      ELSE 1 END,
                 d.CreeLe DESC, d.Id DESC
        """;

    internal const string CritereDemande = "N° de la demande", CritereEntreprise = "Dénomination ou SIREN";

    public virtual Task<LignesLues> LireAsync(SqlConnection baseGreffe, DateTime aujourdhui, int plafond, CancellationToken ct) => LireAsync(baseGreffe, new FiltresRecherche(), plafond, ct);

    private Task<LignesLues> LireAsync(SqlConnection baseGreffe, FiltresRecherche f, int plafond, CancellationToken ct)
        => LectureEcran.LireAsync(baseGreffe, Requete.Replace("/*codes*/", string.Join(", ", codes.Select((_, i) => $"@code{i}")), StringComparison.Ordinal).Replace("/*filtres*/", f.Vide ? "" : f.EnSuite, StringComparison.Ordinal), Ligne, ct,
            [.. f.Parametres(new SqlParameter("@plafond", plafond)), .. codes.Select((c, i) => new SqlParameter($"@code{i}", c))]);

    /// <summary>La recherche dans toute la base, pour l'écran qui se déclare <see cref="IRechercheEcran"/> : le numéro de la demande, l'entreprise ou son numéro de gestion.</summary>
    protected Task<LignesLues> ChercherLesDemandesAsync(SqlConnection baseGreffe, RechercheEcran recherche, int plafond, CancellationToken ct)
    {
        var f = new FiltresRecherche();
        void Entreprise(string texte, string p) => f.Ajouter($"d.NumeroDemande = @{p} OR d.Nom LIKE @{p}c OR e.Denomination LIKE @{p}c OR s.Siren = @{p}n OR s.NumeroGestion = @{p}n",
            ("@" + p, texte.Trim()), ($"@{p}c", FormeLigne.Contient(texte)), ($"@{p}n", texte.Replace(" ", "", StringComparison.Ordinal)));
        if (!string.IsNullOrWhiteSpace(recherche.Texte)) Entreprise(recherche.Texte, "t");
        if (recherche.Critere(CritereDemande) is { } numero) f.Ajouter("d.NumeroDemande = @numero", ("@numero", numero.Trim()));
        if (recherche.Critere(CritereEntreprise) is { } entreprise) Entreprise(entreprise, "e");
        return LireAsync(baseGreffe, f, plafond, ct);
    }

    private LigneLue Ligne(SqlDataReader r)
    {
        var etatV2 = FormeLigne.Texte(r, "DMND_ETAT_DEMANDE");
        var avecDossier = FormeLigne.Texte(r, "NumeroGestion").Length > 0;
        var code = FormeLigne.Texte(r, "DMND_CODE_PROSS");
        var (etat, faites) = etatV2 switch
        {
            "A" or "Q" or "R" => ("AFaire", Array.Empty<int>()),
            "V" or "T" => ("Validee", Faites(code)),
            "N" or "W" => ("EnAttente", marcheReclamation == 0 ? [0] : [0, marcheReclamation]),
            "O" => ("Rejetee", marcheReclamation == 0 ? [0] : [0, marcheReclamation]),
            _ => ("EnCours", avecDossier ? [0, 1] : [0]),
        };
        var gestion = FormeLigne.NumeroGestion(FormeLigne.Texte(r, "NumeroGestion"));
        var creee = FormeLigne.DateDe(r, "DMND_DATE_CREATION");
        var close = FormeLigne.DateDe(r, "DMND_DATE_VALIDATION") ?? creee;
        var quand = etat switch
        {
            "Validee" => $"{immatricule} le {FormeLigne.Date((DateDeLaDemande ? null : FormeLigne.DateDe(r, "DateImmatriculation")) ?? close)}",
            "EnAttente" => etatV2 == "W" ? "en attente" : "en réclamation",
            "Rejetee" => $"refusée le {FormeLigne.Date(close)}",
            _ => creee is null ? "" : $"reçue le {FormeLigne.Date(creee)}",
        };
        var siren = FormeLigne.Siren(FormeLigne.Texte(r, "Siren"));
        var precisions = FormeLigne.Joindre(gestion.Length > 0 ? $"Dossier {gestion}" : $"Demande {FormeLigne.Texte(r, "DMND_NUM_DEMANDE")}",
            Precision(code), siren.Length > 0 ? $"SIREN {siren}" : null, quand);
        var nom = FormeLigne.Texte(r, "Denomination") is { Length: > 0 } designation ? designation
                : FormeLigne.Texte(r, "DMND_NOM") is { Length: > 0 } nomDemande ? nomDemande
                : $"Demande {FormeLigne.Texte(r, "DMND_NUM_DEMANDE")}";
        return new LigneLue(nom, precisions, LecteurImmatriculation.Origine(FormeLigne.Texte(r, "DMND_NUM_LIAISON")), etat, faites)
        { Id = FormeLigne.Texte(r, "DMND_ID_DMND") };
    }
}
