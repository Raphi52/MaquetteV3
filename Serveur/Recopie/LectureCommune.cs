using System.Data;
using System.Globalization;
using Microsoft.Data.SqlClient;
using RigV3.Serveur.Socle.Greffes;

namespace RigV3.Serveur.Recopie;

// ============================================================
// LES LECTURES DES TABLES DES BASES COMMUNES, FILTREES COMME RIG v2 LES LIT (lot 3 du plan « Copie de dev de RIG v3 enrichie »,
// 29/11/2026). Les tables : schema commun de la base V3 du greffe (Base\migrations\REC-001_base-commune.sql), remplies par la
// reprise (RepriseCommune.cs) ou, sur le banc, par tests\EcransGeneresBaseCheck\Jeux\Communs\*.sql.
//
// POUR LES ECRANS (lots 4, 5 et 6 du plan) : un lecteur d'ecran (ILecteurEcran, Serveur\Socle\EcransGeneres) ou une lecture
// d'ecran fait main (Serveur\Socle\EcransMain) appelle ces methodes avec la base du greffe qu'il recoit :
//     var greffe = await LectureCommune.GreffeAsync(baseGreffe, ct);           // le greffe de la base (commun.Reprise)
//     var requetes = await LectureCommune.RequetesAsync(baseGreffe, greffe, activesSeules: true, domaine: null, ct);
// puis met chaque LigneCommune (colonnes de la V2, par leur nom) dans ses lignes. Ici, ni libelle d'ecran ni etat : les FILTRES
// et l'ORDRE de la V2, cites, et rien d'autre. Toutes les requetes passent par LectureV2 (un SELECT seul, ni WITH ni « ; »).
// Banc : tests\RepriseCommuneCheck (chaque filtre, chaque refus avec son jumeau, sur les jeux du banc des ecrans).
// ============================================================

/// <summary>Une ligne d'une table commune : ses colonnes de la V2, par leur nom (sans casse) ; NULL vaut null.</summary>
public sealed class LigneCommune(IReadOnlyDictionary<string, object?> valeurs)
{
    /// <summary>Chaque colonne lue et sa valeur (null pour NULL), au nom de la V2.</summary>
    public IReadOnlyDictionary<string, object?> Valeurs { get; } = valeurs;

    /// <summary>La valeur de <paramref name="colonne"/> ; une colonne que la lecture ne rend pas leve en se nommant.</summary>
    public object? this[string colonne]
        => Valeurs.TryGetValue(colonne, out var v) ? v : throw new KeyNotFoundException($"La lecture ne rend pas la colonne {colonne}.");

    public string? Texte(string colonne) => this[colonne] is { } v ? Convert.ToString(v, CultureInfo.InvariantCulture) : null;
    public int? Entier(string colonne) => this[colonne] is { } v ? Convert.ToInt32(v, CultureInfo.InvariantCulture) : null;
    public DateTime? Date(string colonne) => this[colonne] is DateTime d ? d : null;
    public bool Vrai(string colonne) => this[colonne] is true;
}

/// <summary>Les criteres de la file PaperCut (OPE_RECHERCHE.cs de PROC_PAPERCUT, _BuildWhere : 67-93).</summary>
/// <param name="Utilisateur">PPC_UTILISATEUR : la V2 met toujours le compte Windows de l'agent (AmiEnvironment.UserName, :28) ;
/// null = tous les agents.</param>
/// <param name="Imprimante">PPC_NOM_IMPRIMANTE (la V2 l'exige, :61-66) ; null = toutes celles du greffe.</param>
/// <param name="Du">PPC_DATE_CREATION : « between Du AND Au » avec Au, « > Du » sans (:72-79).</param>
/// <param name="NonImprimesSeuls">PPC_DATE_IMPRESSION IS NULL (case « seulement non imprimes », cochee hors mode avance, :36).</param>
/// <param name="Plafond">TOP de la V2 : 2000 par defaut, 100 en dessous de 11 (:35, :50-53).</param>
public sealed record CriteresFileImpression(string? Utilisateur = null, string? Imprimante = null, DateTime? Du = null, DateTime? Au = null,
                                            bool NonImprimesSeuls = true, int Plafond = 2000);

/// <summary>Les criteres du Suivi d'impression (OPE_RECHERCHE.cs de PROC_SUIVI_IMPRESSION, Rechercher : 100-164).</summary>
public sealed record CriteresSuiviImpression(bool EnErreur = false, string? Imprimante = null, string? Utilisateur = null,
                                             string? Programme = null, string? Titre = null, string? MachineEmettrice = null,
                                             string? Serveur = null, DateTime? Du = null, DateTime? Au = null, int Plafond = 200);

public static class LectureCommune
{
    /// <summary>
    /// Le greffe de cette base V3, tel que la reprise des bases communes l'a inscrit (commun.Reprise.CodeGreffe, dernier passage) ;
    /// null si la base n'a jamais recu de reprise commune. La base du greffe ne porte pas son code ailleurs
    /// (EditionsEvenement.cs:329), et la V2 filtre par lui (Common.CodeGreffeRig).
    /// </summary>
    public static async Task<string?> GreffeAsync(SqlConnection baseGreffe, CancellationToken ct = default)
        => await LectureV2.ValeurAsync(baseGreffe, "SELECT TOP (1) CodeGreffe FROM commun.Reprise ORDER BY ReprisLe DESC, Id DESC", ct) as string;

    // ------------------------------------------------------------ Requetes metier (PROC_REQUETES)

    /// <summary>
    /// Les requetes de COMMUN_RIG qu'un greffe voit (Requete.GetAllRequetes, Requete.cs:118-129) : celles sans greffe
    /// (REQ_CODE_GREFFE NULL) et celles dont la liste de greffes CONTIENT son code ; <paramref name="codeGreffe"/> null = toutes
    /// (un agent d'Amitel, OPE_REQUETE.cs:301-303). <paramref name="activesSeules"/> : REQ_DESACTIVEE = 0 (GetRequetes, :136-142 ;
    /// la V2 le met pour un agent qui n'est pas d'Amitel). <paramref name="domaine"/> : GetRequetesByDomaine (:150-167), un domaine
    /// demande parmi ceux de la requete ou l'inverse, separes par « ; », sans casse -- la V2 n'y filtre PAS les desactivees
    /// (OPE_REQUETE.cs:301). Triees par REQ_NOM (puis par identifiant, pour un ordre stable).
    /// </summary>
    public static async Task<IReadOnlyList<LigneCommune>> RequetesAsync(SqlConnection baseGreffe, string? codeGreffe, bool activesSeules,
                                                                        string? domaine, CancellationToken ct = default)
    {
        var lignes = await LireAsync(baseGreffe, """
            SELECT r.REQ_ID_REQ, r.REQ_CODE_GREFFE, r.REQ_NOM, r.REQ_DOMAINE, r.REQ_SQL, r.REQ_DESCRIPTION, r.REQ_DESACTIVEE,
                   r.REQ_DATE_CREATION, r.REQ_USER_CREATION
            FROM commun.REQUETE AS r
            WHERE (@g IS NULL OR r.REQ_CODE_GREFFE IS NULL OR CHARINDEX(@g, r.REQ_CODE_GREFFE COLLATE Latin1_General_BIN2) > 0)
              AND (@actives = 0 OR r.REQ_DESACTIVEE = 0)
            ORDER BY r.REQ_NOM, r.REQ_ID_REQ
            """, ct, Texte("@g", codeGreffe), new SqlParameter("@actives", SqlDbType.Bit) { Value = activesSeules });
        if (domaine is null) return lignes;
        var demandes = Domaines(domaine);
        return lignes.Where(l =>
        {
            var siens = Domaines(l.Texte("REQ_DOMAINE"));
            return demandes.Any(d => siens.Contains(d, StringComparer.OrdinalIgnoreCase))
                || siens.Any(d => demandes.Contains(d, StringComparer.OrdinalIgnoreCase))
                || string.Join(";", demandes).Equals(l.Texte("REQ_DOMAINE"), StringComparison.OrdinalIgnoreCase);
        }).ToList();
    }

    private static List<string> Domaines(string? s)
        => (s ?? "").Split(';', StringSplitOptions.RemoveEmptyEntries).Select(d => d.Trim()).ToList();

    /// <summary>Les criteres d'une requete (REQUETE_CRITERE de REQCRIT_REQUETE_ID), par REQCRIT_NUM_ORDRE puis identifiant.</summary>
    public static Task<IReadOnlyList<LigneCommune>> CriteresRequeteAsync(SqlConnection baseGreffe, int idRequete, CancellationToken ct = default)
        => LireAsync(baseGreffe, """
            SELECT c.REQCRIT_ID_REQCRIT, c.REQCRIT_REQUETE_ID, c.REQCRIT_NOM, c.REQCRIT_LIBELLE, c.REQCRIT_TYPE_DATA,
                   c.REQCRIT_DEFAULT_VALUE, c.REQCRIT_DESCRIPTION, c.REQCRIT_NUM_ORDRE
            FROM commun.REQUETE_CRITERE AS c WHERE c.REQCRIT_REQUETE_ID = @id
            ORDER BY c.REQCRIT_NUM_ORDRE, c.REQCRIT_ID_REQCRIT
            """, ct, new SqlParameter("@id", SqlDbType.Int) { Value = idRequete });

    // ------------------------------------------------------------ Bornes d'accueil (PROC_BORNE)

    /// <summary>
    /// Le journal des bornes (OPE_BORNE_LOG.cs:23-30) : les <paramref name="plafond"/> premieres lignes de BORNE_LOG_PARAMETRE
    /// (2000 dans la V2, :20), par BRNLP_BORNE_LOG_ID decroissant puis BRNLP_ID ; <paramref name="erreursSeules"/> : les essais dont
    /// une valeur contient « erreur » ou « impossible ». La V2 NE FILTRE PAS par greffe (tout COMMUN_RIG) : c'est
    /// <paramref name="codeGreffe"/> null. Un code ne garde que les essais dont BORNE_LOG.BRNLG_CODE_GREFFE est ce greffe (choix de
    /// la V3 pour un agent de greffe, nomme). Chaque ligne porte aussi BRNLG_FONCTION et BRNLG_CODE_GREFFE de son essai.
    /// </summary>
    public static Task<IReadOnlyList<LigneCommune>> JournalBornesAsync(SqlConnection baseGreffe, string? codeGreffe, bool erreursSeules,
                                                                       int plafond = 2000, CancellationToken ct = default)
        => LireAsync(baseGreffe, """
            SELECT TOP (@plafond) p.BRNLP_ID, p.BRNLP_BORNE_LOG_ID, p.BRNLP_NOM_PARAMETRE, p.BRNLP_VALEUR_PARAMETRE, p.BRNLP_DATE_CREATION,
                   l.BRNLG_FONCTION, l.BRNLG_CODE_GREFFE
            FROM commun.BORNE_LOG_PARAMETRE AS p
            LEFT JOIN commun.BORNE_LOG AS l ON l.BRNLG_ID = p.BRNLP_BORNE_LOG_ID
            WHERE (@erreurs = 0 OR p.BRNLP_BORNE_LOG_ID IN (SELECT e.BRNLP_BORNE_LOG_ID FROM commun.BORNE_LOG_PARAMETRE AS e
                                                            WHERE e.BRNLP_VALEUR_PARAMETRE LIKE '%erreur%'
                                                               OR e.BRNLP_VALEUR_PARAMETRE LIKE '%impossible%'))
              AND (@g IS NULL OR l.BRNLG_CODE_GREFFE = @g)
            ORDER BY p.BRNLP_BORNE_LOG_ID DESC, p.BRNLP_ID ASC
            """, ct, new SqlParameter("@plafond", SqlDbType.Int) { Value = plafond },
            new SqlParameter("@erreurs", SqlDbType.Bit) { Value = erreursSeules }, Texte("@g", codeGreffe));

    // ------------------------------------------------------------ Actualites (PROC_ACTUALITES)

    /// <summary>
    /// Les actualites d'un greffe a la date <paramref name="aujourdhui"/> (NewsRig.GetListeNewsNonObsoleteGreffe(code, date),
    /// NewsRig.cs:216-229, appelee par l'accueil, FORM_ACCUEIL.cs:2662) : non obsoletes, ET soit marquees du greffe dans
    /// NEWSR_CODE_GREFFE (l'ancien champ, sans condition de date ni d'activite), soit liees au greffe par NEWS_RIG_GREFFE, actives,
    /// commencees (NEWSR_DATE_DEBUT au plus tard ce jour a 0 h, ou vide) et non finies (NEWSR_DATE_FIN au moins ce jour a 0 h, ou
    /// vide) -- DBDate de la V2 : « convert(DateTime, 'yyyy-MM-dd 00:00:00', 102) », le jour sans l'heure (DBObject.cs:490) ; une
    /// actualite qui commence aujourd'hui a 8 h ne se montre donc que demain, comme en V2. Les deux SELECT de l'UNION de la V2 en un seul (les lignes sont uniques par
    /// leur cle). Triees par NEWSR_DATE_DEBUT decroissante puis NEWSR_ID_NEWS_ORIGINE (puis identifiant, pour un ordre stable).
    /// </summary>
    public static Task<IReadOnlyList<LigneCommune>> ActualitesAsync(SqlConnection baseGreffe, string codeGreffe, DateTime aujourdhui,
                                                                    CancellationToken ct = default)
        => LireAsync(baseGreffe, """
            SELECT n.NEWSR_ID_NEWS_RIG, n.NEWSR_ID_NEWS_ORIGINE, n.NEWSR_ORIGINE_NEWS, n.NEWSR_TYPE_NEWS, n.NEWSR_DATE_CREATION,
                   n.NEWSR_NOM_AUTEUR_CREATION, n.NEWSR_DATE_DEBUT, n.NEWSR_DATE_FIN, n.NEWSR_ACTIF, n.NEWSR_TITRE, n.NEWSR_DESCRIPTION,
                   n.NEWSR_LIEN, n.NEWSR_OBSOLETE, n.NEWSR_CODE_GREFFE, n.NEWSR_SERVICES_GREFFE
            FROM commun.NEWS_RIG AS n
            WHERE n.NEWSR_OBSOLETE = 0
              AND (n.NEWSR_CODE_GREFFE = @g
                   OR (n.NEWSR_ID_NEWS_RIG IN (SELECT ng.NEWSR_ID_NWSRG FROM commun.NEWS_RIG_GREFFE AS ng WHERE ng.NEWSR_CODE_GREFFE = @g)
                       AND n.NEWSR_ACTIF = 1
                       AND (n.NEWSR_DATE_FIN >= @jour OR n.NEWSR_DATE_FIN IS NULL)
                       AND (n.NEWSR_DATE_DEBUT <= @jour OR n.NEWSR_DATE_DEBUT IS NULL)))
            ORDER BY n.NEWSR_DATE_DEBUT DESC, n.NEWSR_ID_NEWS_ORIGINE, n.NEWSR_ID_NEWS_RIG
            """, ct, Texte("@g", codeGreffe), new SqlParameter("@jour", SqlDbType.DateTime) { Value = aujourdhui.Date });

    /// <summary>Les greffes d'une actualite (NEWS_RIG_GREFFE de NEWSR_ID_NWSRG, NewsRig.cs:251), par code.</summary>
    public static Task<IReadOnlyList<LigneCommune>> GreffesActualiteAsync(SqlConnection baseGreffe, int idActualite, CancellationToken ct = default)
        => LireAsync(baseGreffe, """
            SELECT g.NEWSR_ID_NEWSR, g.NEWSR_ID_NWSRG, g.NEWSR_CODE_GREFFE FROM commun.NEWS_RIG_GREFFE AS g
            WHERE g.NEWSR_ID_NWSRG = @id ORDER BY g.NEWSR_CODE_GREFFE, g.NEWSR_ID_NEWSR
            """, ct, new SqlParameter("@id", SqlDbType.Int) { Value = idActualite });

    // ------------------------------------------------------------ File d'impression PaperCut (PROC_PAPERCUT)

    /// <summary>
    /// La file PaperCut d'un greffe (OPE_RECHERCHE.cs de PROC_PAPERCUT, Rechercher et _BuildWhere : 49-93), filtres de
    /// <paramref name="criteres"/>, triee comme la file s'imprime (PPC_NUM_ORDRE puis PPC_DATE_CREATION, Papercut.cs:54 ; puis
    /// identifiant). LE GREFFE : la V2 borne la file aux imprimantes du greffe (IMPRIMANTE_WINDOWS.RIMPW_CODE_GREFFE, :30), table de
    /// COMMUN_RIG non reprise ; la V3 la borne aux travaux du greffe (PPC_ID_TRVIMPR -> TRAVAIL_IMPRESSION.TRVIMPR_CODE_GREFFE),
    /// d'ou vient chaque document de la file. Sans PPC_FICHIER (le document, lu a part : <see cref="DocumentPaperCutAsync"/>).
    /// </summary>
    public static Task<IReadOnlyList<LigneCommune>> FileImpressionAsync(SqlConnection baseGreffe, string codeGreffe, CriteresFileImpression criteres,
                                                                        CancellationToken ct = default)
        => LireAsync(baseGreffe, """
            SELECT TOP (@plafond) p.PPC_ID_PPC, p.PPC_ID_TRVIMPR, p.PPC_NUM_ORDRE, p.PPC_DATE_CREATION, p.PPC_UTILISATEUR,
                   p.PPC_NOM_IMPRIMANTE, p.PPC_DATE_IMPRESSION, p.PPC_TITRE_LOT, p.PPC_TITRE, p.PPC_NB_DOCUMENTS, p.PPC_NB_FEUILLES,
                   p.PPC_NE_PAS_IMPRIMER
            FROM commun.PAPERCUT AS p
            WHERE p.PPC_ID_TRVIMPR IN (SELECT t.TRVIMPR_ID FROM commun.TRAVAIL_IMPRESSION AS t WHERE t.TRVIMPR_CODE_GREFFE = @g)
              AND (@u IS NULL OR p.PPC_UTILISATEUR = @u)
              AND (@imp IS NULL OR p.PPC_NOM_IMPRIMANTE = @imp)
              AND (@du IS NULL OR (@au IS NULL AND p.PPC_DATE_CREATION > @du) OR (@au IS NOT NULL AND p.PPC_DATE_CREATION BETWEEN @du AND @au))
              AND (@nonImprimes = 0 OR p.PPC_DATE_IMPRESSION IS NULL)
            ORDER BY p.PPC_NUM_ORDRE, p.PPC_DATE_CREATION, p.PPC_ID_PPC
            """, ct, new SqlParameter("@plafond", SqlDbType.Int) { Value = criteres.Plafond > 10 ? criteres.Plafond : 100 },
            Texte("@g", codeGreffe), Texte("@u", criteres.Utilisateur), Texte("@imp", criteres.Imprimante),
            Date("@du", criteres.Du), Date("@au", criteres.Au),
            new SqlParameter("@nonImprimes", SqlDbType.Bit) { Value = criteres.NonImprimesSeuls });

    /// <summary>Le document d'une ligne PaperCut (PPC_FICHIER) ; null s'il n'y en a pas.</summary>
    public static async Task<byte[]?> DocumentPaperCutAsync(SqlConnection baseGreffe, int idPaperCut, CancellationToken ct = default)
    {
        await using var r = await LectureV2.LireAsync(baseGreffe, "SELECT p.PPC_FICHIER FROM commun.PAPERCUT AS p WHERE p.PPC_ID_PPC = @id", ct,
            new SqlParameter("@id", SqlDbType.Int) { Value = idPaperCut });
        return await r.ReadAsync(ct) && !r.IsDBNull(0) ? (byte[])r.GetValue(0) : null;
    }

    // ------------------------------------------------------------ Suivi d'impression (PROC_SUIVI_IMPRESSION)

    /// <summary>
    /// Les travaux du service d'impression (OPE_RECHERCHE.cs de PROC_SUIVI_IMPRESSION, Rechercher : 100-164, puis
    /// TravailImpressionBD.GetTravailImpression(top, where), :253) : <paramref name="codeGreffe"/> = TRVIMPR_CODE_GREFFE -- la V2
    /// l'impose a un agent qui n'est pas d'Amitel (ultCboGreffe = Processus.CodeGreffe, :58-61) ; null = tous les greffes (un agent
    /// d'Amitel sans greffe choisi). En erreur : statut hors des sept statuts d'un travail en cours ou reussi (:102-111). Du sans Au :
    /// « > Du » ; Au : « <= Au » (:113-124). Imprimante et utilisateur egaux ; programme, titre, machine emettrice et serveur
    /// CONTIENNENT le texte (LIKE %x%, :134-157). Plafond 200 (_TOP_MAX_DEFAUT, :17). Tries par TRVIMPR_DATE_SOUMISSION
    /// decroissante, le tri d'ouverture de la grille (OPE_RESULTAT.cs:51, :272), puis identifiant decroissant.
    /// NON REPRIS (nomme) : « Affichage » (erreurs apres le dernier reussi, jamais reussies : :166-198) et « Inclure file edition »,
    /// qui ne joue que dans ces deux affichages ; TRVIMPR_FULLTEXT (l'index plein texte, jamais montre).
    /// </summary>
    public static Task<IReadOnlyList<LigneCommune>> TravauxImpressionAsync(SqlConnection baseGreffe, string? codeGreffe, CriteresSuiviImpression c,
                                                                           CancellationToken ct = default)
        => LireAsync(baseGreffe, """
            SELECT TOP (@plafond) t.TRVIMPR_ID, t.TRVIMPR_DESCRIPTION_LOT, t.TRVIMPR_NOM_IMPRIMANTE, t.TRVIMPR_DATE_SOUMISSION,
                   t.TRVIMPR_DATE_DEBUT_ETAPE, t.TRVIMPR_DATE_FIN, t.TRVIMPR_STATUS, t.TRVIMPR_NB_FICHIERS, t.TRVIMPR_NB_FICHIERS_RECUPERES,
                   t.TRVIMPR_NB_PAGES, t.TRVIMPR_NB_FICHIERS_IMPRIMES, t.TRVIMPR_TIMEOUT_ETAPE, t.TRVIMPR_RAISON_ECHEC,
                   t.TRVIMPR_MACHINE_SERVEUR, t.TRVIMPR_MACHINE_EMETTRICE, t.TRVIMPR_UTILISATEUR, t.TRVIMPR_CODE_GREFFE, t.TRVIMPR_TITRE,
                   t.TRVIMPR_PROGRAMME_EMETTEUR
            FROM commun.TRAVAIL_IMPRESSION AS t
            WHERE (@g IS NULL OR t.TRVIMPR_CODE_GREFFE = @g)
              AND (@erreur = 0 OR t.TRVIMPR_STATUS NOT IN ('AttenteTraitement', 'Recuperation', 'RecuperationReussie', 'AttenteImpression',
                                                           'LancementImpression', 'Impression', 'ImpressionReussie'))
              AND (@du IS NULL OR t.TRVIMPR_DATE_SOUMISSION > @du)
              AND (@au IS NULL OR t.TRVIMPR_DATE_SOUMISSION <= @au)
              AND (@imp IS NULL OR t.TRVIMPR_NOM_IMPRIMANTE = @imp)
              AND (@u IS NULL OR t.TRVIMPR_UTILISATEUR = @u)
              AND (@prog IS NULL OR t.TRVIMPR_PROGRAMME_EMETTEUR LIKE @prog)
              AND (@titre IS NULL OR t.TRVIMPR_TITRE LIKE @titre)
              AND (@machine IS NULL OR t.TRVIMPR_MACHINE_EMETTRICE LIKE @machine)
              AND (@serveur IS NULL OR t.TRVIMPR_MACHINE_SERVEUR LIKE @serveur)
            ORDER BY t.TRVIMPR_DATE_SOUMISSION DESC, t.TRVIMPR_ID DESC
            """, ct, new SqlParameter("@plafond", SqlDbType.Int) { Value = c.Plafond > 0 ? c.Plafond : 200 },
            Texte("@g", codeGreffe), new SqlParameter("@erreur", SqlDbType.Bit) { Value = c.EnErreur },
            Date("@du", c.Du), Date("@au", c.Au), Texte("@imp", c.Imprimante), Texte("@u", c.Utilisateur),
            Texte("@prog", Contient(c.Programme)), Texte("@titre", Contient(c.Titre)), Texte("@machine", Contient(c.MachineEmettrice)),
            Texte("@serveur", Contient(c.Serveur)));

    // ------------------------------------------------------------ Controle des scans (PROC_CONTROLE_VIDIGED)

    /// <summary>
    /// Les controles VidiGED des greffes <paramref name="greffes"/> et des bases <paramref name="types"/> choisis
    /// (ControleVidigedBD.GetAllControlVidigedBD, ControleVidigedBD.cs:82-91, appelee par OPE_RESULTATS.cs:62) : CTRVD_GREFFE parmi
    /// les greffes ET CTRVD_TYPE parmi les bases, par CTRVD_KEY_CTRVD decroissant. Une liste vide ne rend rien (la V2 ne cherche
    /// rien sans greffe ni base, GetControlVidigedBDList, :101-103).
    /// </summary>
    public static Task<IReadOnlyList<LigneCommune>> ControlesVidigedAsync(SqlConnection baseGreffe, IReadOnlyCollection<string> greffes,
                                                                          IReadOnlyCollection<string> types, CancellationToken ct = default)
    {
        if (greffes.Count == 0 || types.Count == 0) return Task.FromResult<IReadOnlyList<LigneCommune>>([]);
        var (dansGreffes, pGreffes) = Parmi("@g", greffes);
        var (dansTypes, pTypes) = Parmi("@t", types);
        return LireAsync(baseGreffe, $"""
            SELECT c.CTRVD_KEY_CTRVD, c.CTRVD_GUID, c.CTRVD_GREFFE, c.CTRVD_TYPE, c.CTRVD_CD, c.CTRVD_ID_CD, c.CTRVD_DATE,
                   c.CTRVD_DATE_ARCHIVAGE, c.CTRVD_TAILLE, c.CTRVD_INFO
            FROM commun.CONTROLE_VIDIGED AS c
            WHERE c.CTRVD_GREFFE IN ({dansGreffes}) AND c.CTRVD_TYPE IN ({dansTypes})
            ORDER BY c.CTRVD_KEY_CTRVD DESC
            """, ct, [.. pGreffes, .. pTypes]);
    }

    /// <summary>Les controles en cours des greffes <paramref name="greffes"/> (CONTROLE_VIDIGED_EN_COURS, CTRVE_GREFFE), par
    /// identifiant ; une liste vide ne rend rien.</summary>
    public static Task<IReadOnlyList<LigneCommune>> ControlesEnCoursAsync(SqlConnection baseGreffe, IReadOnlyCollection<string> greffes,
                                                                          CancellationToken ct = default)
    {
        if (greffes.Count == 0) return Task.FromResult<IReadOnlyList<LigneCommune>>([]);
        var (dans, p) = Parmi("@g", greffes);
        return LireAsync(baseGreffe, $"""
            SELECT e.CTRVE_ID_CTRVE, e.CTRVE_GUID_BASE, e.CTRVE_GREFFE, e.CTRVE_TYPE, e.CTRVE_ID_DERNIER_TRAITEMENT, e.CTRVE_INFO
            FROM commun.CONTROLE_VIDIGED_EN_COURS AS e WHERE e.CTRVE_GREFFE IN ({dans}) ORDER BY e.CTRVE_ID_CTRVE
            """, ct, p);
    }

    // ------------------------------------------------------------ Aide du greffe (PROC_WIKI)

    /// <summary>
    /// Les articles de la base WIKI (SectionSearchResults.cs:540-640). La V2 ne filtre PAS par greffe : le wiki du support est le
    /// meme pour tous. <paramref name="archives"/> : WART_DATE_ARCHIVAGE renseignee, sinon vide (:541-546) ; <paramref name="domaine"/>
    /// : WART_ID_DOMAINE (:558-560) ; <paramref name="categorie"/> : l'article porte la categorie (INNER JOIN de la clause FROM,
    /// :627) ; <paramref name="texte"/> : le titre ou les mots-cles le CONTIENNENT (CONTAINS plein texte en V2, LIKE ici : pas d'index
    /// plein texte dans la base V3), ou, si c'est un nombre, la fiche Team ou l'identifiant valent ce nombre (:561-582). Chaque ligne
    /// porte aussi « domaine » (WDOM_LIBELLE) et « categories » (WCAT_LIBELLE par ordre alphabetique, separes par « , »). Tries par
    /// WART_ID_ARTICLE decroissant (:641), sans plafond (TOP 0 de la V2, :638). L'auteur (table UTILISATEUR de la base WIKI) n'est
    /// pas repris : WART_ID_UTLST est rendu.
    /// </summary>
    public static Task<IReadOnlyList<LigneCommune>> ArticlesWikiAsync(SqlConnection baseGreffe, bool archives, int? domaine, int? categorie,
                                                                      string? texte, CancellationToken ct = default)
    {
        var nombre = int.TryParse(texte?.Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out var n) ? n : (int?)null;
        return LireAsync(baseGreffe, """
            SELECT a.WART_ID_ARTICLE, a.WART_TITRE, a.WART_MOTS_CLES, a.WART_DATE_CREATION, a.WART_DATE_MODIFICATION, a.WART_FICHE_TEAM,
                   a.WART_ID_UTLST, a.WART_ID_DOMAINE, a.WART_ID_UTLST_EN_COURS, a.WART_DATE_ARCHIVAGE,
                   (SELECT d.WDOM_LIBELLE FROM commun.WIKI_DOMAINE AS d WHERE d.WDOM_ID_DOMAINE = a.WART_ID_DOMAINE) AS domaine,
                   (SELECT STRING_AGG(c.WCAT_LIBELLE, ', ') WITHIN GROUP (ORDER BY c.WCAT_LIBELLE)
                    FROM commun.WIKI_ARTICLE_CATEGORIE AS ac JOIN commun.WIKI_CATEGORIE AS c ON c.WCAT_ID_CATEGORIE = ac.WARTC_ID_CATEGORIE
                    WHERE ac.WARTC_ID_ARTICLE = a.WART_ID_ARTICLE) AS categories
            FROM commun.WIKI_ARTICLE AS a
            WHERE ((@archives = 1 AND a.WART_DATE_ARCHIVAGE IS NOT NULL) OR (@archives = 0 AND a.WART_DATE_ARCHIVAGE IS NULL))
              AND (@domaine IS NULL OR a.WART_ID_DOMAINE = @domaine)
              AND (@categorie IS NULL OR EXISTS (SELECT 1 FROM commun.WIKI_ARTICLE_CATEGORIE AS f
                                                 WHERE f.WARTC_ID_ARTICLE = a.WART_ID_ARTICLE AND f.WARTC_ID_CATEGORIE = @categorie))
              AND (@texte IS NULL OR a.WART_TITRE LIKE @texte OR a.WART_MOTS_CLES LIKE @texte
                   OR (@nombre IS NOT NULL AND (a.WART_FICHE_TEAM = @nombre OR a.WART_ID_ARTICLE = @nombre)))
            ORDER BY a.WART_ID_ARTICLE DESC
            """, ct, new SqlParameter("@archives", SqlDbType.Bit) { Value = archives }, Entier("@domaine", domaine),
            Entier("@categorie", categorie), Texte("@texte", Contient(texte)), Entier("@nombre", nombre));
    }

    // ------------------------------------------------------------ outils

    private static async Task<IReadOnlyList<LigneCommune>> LireAsync(SqlConnection cn, string sql, CancellationToken ct, params SqlParameter[] p)
    {
        var lignes = new List<LigneCommune>();
        await using var r = await LectureV2.LireAsync(cn, sql, ct, p);
        while (await r.ReadAsync(ct))
        {
            var valeurs = new Dictionary<string, object?>(r.FieldCount, StringComparer.OrdinalIgnoreCase);
            for (var i = 0; i < r.FieldCount; i++) valeurs[r.GetName(i)] = r.IsDBNull(i) ? null : r.GetValue(i);
            lignes.Add(new LigneCommune(valeurs));
        }
        return lignes;
    }

    /// <summary>« %texte% » pour un LIKE parametre (les jokers saisis valent comme en V2, qui concatene le texte) ; null si vide.</summary>
    private static string? Contient(string? texte) => string.IsNullOrWhiteSpace(texte) ? null : "%" + texte.Trim() + "%";

    private static SqlParameter Texte(string nom, string? v)
        => new(nom, SqlDbType.VarChar, 8000) { Value = (object?)v ?? DBNull.Value };

    private static SqlParameter Date(string nom, DateTime? v) => new(nom, SqlDbType.DateTime) { Value = (object?)v ?? DBNull.Value };

    private static SqlParameter Entier(string nom, int? v) => new(nom, SqlDbType.Int) { Value = (object?)v ?? DBNull.Value };

    private static (string Dans, SqlParameter[] Parametres) Parmi(string prefixe, IReadOnlyCollection<string> valeurs)
    {
        var p = valeurs.Select((v, i) => Texte($"{prefixe}{i}", v)).ToArray();
        return (string.Join(", ", p.Select(x => x.ParameterName)), p);
    }
}
