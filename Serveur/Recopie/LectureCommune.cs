using System.Data;
using System.Globalization;
using Microsoft.Data.SqlClient;
using RigV3.Serveur.Socle.Echanges;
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

public static class LectureCommune
{
    /// <summary>
    /// Le greffe de cette base V3, tel que la reprise des bases communes l'a inscrit (commun.Reprise.CodeGreffe, dernier passage) ;
    /// null si la base n'a jamais recu de reprise commune. La base du greffe ne porte pas son code ailleurs
    /// (EditionsEvenement.cs:329), et la V2 filtre par lui (Common.CodeGreffeRig).
    /// </summary>
    public static async Task<string?> GreffeAsync(SqlConnection baseGreffe, CancellationToken ct = default)
        => await LectureV2.ValeurAsync(baseGreffe, "SELECT TOP (1) CodeGreffe FROM commun.Reprise ORDER BY ReprisLe DESC, Id DESC", ct) as string;

    // REC-016. Meme priorite que RetoursLrar et DepotsInpi : greffe, puis commun, puis PARAM_ID.
    // Seul le filtre des statuts est facultatif et exclusivement commun. Le greffe vide est un
    // repli LRAR, pas INPI. La projection a lieu dans SQL, avant que les valeurs sortent de la source.
    internal const string FiltreEchanges = $"""
        PARAM_NOM IN ('{RetoursLrar.ParametreDelai}', '{RetoursLrar.ParametreIgnorer}',
                      '{DepotsInpi.ParametreVersement}', '{DepotsInpi.ParametreVersementLiasses}', '{RetoursLrar.ParametreCodesConserves}')
        AND (PARAM_CODE_GREFFE IS NULL
            OR (PARAM_CODE_GREFFE = @g AND PARAM_NOM <> '{RetoursLrar.ParametreCodesConserves}')
            OR (PARAM_CODE_GREFFE = '' AND PARAM_NOM NOT IN ('{DepotsInpi.ParametreVersement}', '{DepotsInpi.ParametreVersementLiasses}')))
        """;

    /// <summary>Controle sur la V3 seule, y compris apres mise hors ligne des sources.</summary>
    public static Task<DataTable> ParametresEchangesAsync(SqlConnection baseGreffe, string greffe, CancellationToken ct = default)
        => LireEchangesAsync(baseGreffe, greffe, source: false, null, ct);

    internal static async Task<DataTable> LireEchangesAsync(SqlConnection cn, string greffe, bool source, SqlTransaction? tx, CancellationToken ct)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(greffe);
        await using var cmd = new SqlCommand($"""
            SELECT PARAM_ID, PARAM_NOM, PARAM_CODE_GREFFE,
                   CASE WHEN PARAM_NOM IN ('{RetoursLrar.ParametreDelai}', '{DepotsInpi.ParametreVersement}', '{DepotsInpi.ParametreVersementLiasses}') THEN PARAM_VALEUR_INT END AS PARAM_VALEUR_INT,
                   CASE WHEN PARAM_NOM = '{RetoursLrar.ParametreIgnorer}' THEN PARAM_VALEUR_BOOL END AS PARAM_VALEUR_BOOL,
                   CASE WHEN PARAM_NOM = '{RetoursLrar.ParametreCodesConserves}' THEN PARAM_VALEUR_STRING END AS PARAM_VALEUR_STRING
            FROM (
                SELECT PARAM_ID, PARAM_NOM, PARAM_CODE_GREFFE, PARAM_VALEUR_INT, PARAM_VALEUR_BOOL, PARAM_VALEUR_STRING,
                       ROW_NUMBER() OVER (PARTITION BY PARAM_NOM ORDER BY CASE WHEN PARAM_CODE_GREFFE = @g THEN 0 ELSE 1 END, PARAM_ID) AS rang
                FROM {(source ? "dbo" : "commun")}.RIG_PARAMETRE
                WHERE {FiltreEchanges}
            ) p WHERE rang = 1 ORDER BY PARAM_ID
            """, cn, tx);
        cmd.Parameters.Add(new SqlParameter("@g", SqlDbType.VarChar, 40) { Value = greffe });
        await using var lecteur = await cmd.ExecuteReaderAsync(ct);
        var lignes = new DataTable("RIG_PARAMETRE");
        lignes.Load(lecteur);
        var parNom = lignes.AsEnumerable().ToDictionary(r => ((string)r["PARAM_NOM"]).TrimEnd(' '), StringComparer.OrdinalIgnoreCase);
        void Exiger(string nom, string colonne)
        {
            if (!parNom.TryGetValue(nom, out var ligne) || ligne.IsNull(colonne))
                throw new InvalidOperationException($"RIG_PARAMETRE : {nom} absent ou sans valeur pour le greffe {greffe}.");
        }
        Exiger(RetoursLrar.ParametreDelai, "PARAM_VALEUR_INT");
        Exiger(RetoursLrar.ParametreIgnorer, "PARAM_VALEUR_BOOL");
        Exiger(DepotsInpi.ParametreVersement, "PARAM_VALEUR_INT");
        if ((int)parNom[RetoursLrar.ParametreDelai]["PARAM_VALEUR_INT"] < 0)
            throw new InvalidOperationException($"RIG_PARAMETRE : {RetoursLrar.ParametreDelai} negatif pour le greffe {greffe}.");
        if (parNom.TryGetValue(RetoursLrar.ParametreCodesConserves, out var filtre)
            && filtre["PARAM_VALEUR_STRING"] is string codes && codes is not ("" or "*")
            && codes.Split([',', ';'], StringSplitOptions.TrimEntries).Any(c => c.Length is 0 or > 40
                || c.Any(x => !char.IsAsciiLetterUpper(x) && !char.IsAsciiDigit(x) && x != '_')))
            throw new InvalidOperationException($"RIG_PARAMETRE : {RetoursLrar.ParametreCodesConserves} invalide pour le greffe {greffe}.");
        return lignes;
    }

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
            """, ct, Texte("@g", codeGreffe), new SqlParameter("@jour", SqlDbType.DateTime2) { Value = aujourdhui.Date });

    /// <summary>Les greffes d'une actualite (NEWS_RIG_GREFFE de NEWSR_ID_NWSRG, NewsRig.cs:251), par code.</summary>
    public static Task<IReadOnlyList<LigneCommune>> GreffesActualiteAsync(SqlConnection baseGreffe, int idActualite, CancellationToken ct = default)
        => LireAsync(baseGreffe, """
            SELECT g.NEWSR_ID_NEWSR, g.NEWSR_ID_NWSRG, g.NEWSR_CODE_GREFFE FROM commun.NEWS_RIG_GREFFE AS g
            WHERE g.NEWSR_ID_NWSRG = @id ORDER BY g.NEWSR_CODE_GREFFE, g.NEWSR_ID_NEWSR
            """, ct, new SqlParameter("@id", SqlDbType.Int) { Value = idActualite });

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

    private static SqlParameter Texte(string nom, string? v)
        => new(nom, SqlDbType.NVarChar, 4000) { Value = (object?)v ?? DBNull.Value };

    private static (string Dans, SqlParameter[] Parametres) Parmi(string prefixe, IReadOnlyCollection<string> valeurs)
    {
        var p = valeurs.Select((v, i) => Texte($"{prefixe}{i}", v)).ToArray();
        return (string.Join(", ", p.Select(x => x.ParameterName)), p);
    }
}
