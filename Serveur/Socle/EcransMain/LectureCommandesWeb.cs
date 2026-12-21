using System.Data;
using System.Globalization;
using System.Text.Json;
using System.Xml;
using System.Xml.Linq;
using Microsoft.Data.SqlClient;
using RigV3.Contrats.EcransMain;
using RigV3.Serveur.Socle.EcransGeneres;
using RigV3.Serveur.Socle.Greffes;

namespace RigV3.Serveur.Socle.EcransMain;

/// <summary>
/// « Commandes web » (PROC_COMMANDES_WEB, web/src/ecrans/EcranCommandesWeb.tsx) : les commandes d'états d'endettement, de
/// certificats de non-faillite et de non-opposition reçues par le web, lues dans la base V3 du greffe (v2.COMMANDE_WEB
/// recopiée). LECTURE SEULE (LectureV2). Plan « RIG v3 100 % fonctionnel », lot 20, 27/11/2026, marche du lot 17.
///
/// SOURCE : PAS D'ECRAN RIG v2. La V2 traitait ces commandes depuis les réquisitions (PROC_REQUI, fiche 275) ; l'écran et la
/// table COMMANDE_WEB sont ceux de NéoRIG (D:\RIG-V3, lu sans y toucher), dont la maquette recopie les règles
/// (Metier/TraitementCommandes.cs) :
///   - la liste : la recherche CommandesWebSearch (RIG.Application\Rcs\CommandesWeb\CommandesWebSearch.cs:22-24), triée par
///     DateCommande, sans autre critère à l'ouverture ; une famille hors de FamilleCommandeWeb (2, 5, 11, 12, 13 :
///     RIG.Domain\Rcs\CommandesWeb\FamilleCommandeWeb.cs:12-19) est écartée (CommandeWebRepository.cs:86) ;
///   - l'état (CMDWB_ETAT : A, T, V, R, S -- EtatCommandeWeb.cs:25-40) et l'origine (CMDWB_ORIGINE : SL, IG, MAN --
///     OrigineCommandeWeb.cs:16-28) sont rendus tels quels, le pont les traduit ;
///   - LE FLUX XML de la commande (CMDWB_FLUX, lot 19 du plan « RIG v3 complet », 28/11/2026) : lu comme NéoRIG
///     (<see cref="FluxCommandeWeb"/>, CommandeWebRepository.cs:121-177) -- la dénomination reçue en colonne, sinon celle du flux
///     (:151) ; les types d'inscription commandés traduits par le référentiel TYPE_INSCRIPTION, en UNE requête (TraduireAsync
///     :196-225 : le code reçu est R_TYPEINSCRI_PARIS, un code qui couvre deux types les montre ensemble, un code inconnu reste
///     visible tel quel) ; la livraison, la référence client, les numéros de gestion et d'affaire. Une base sans la colonne
///     CMDWB_FLUX (une table créée par un banc) se lit sans flux ; une base sans TYPE_INSCRIPTION montre les codes reçus.
/// NON LU : l'adresse e-mail du flux -- elle sert l'envoi des documents par courriel (IEnvoiEditionParMail de NéoRIG, un service
/// externe) que la V3 ne fait pas ; l'adresse du débiteur et le sous-type ; les lots d'envoi.
/// LA DEMANDE de la commande (CMDWB_ID_DMND, 1824-creer-commande-web.sql:27) : son numéro et le numéro de gestion qu'elle porte,
/// posé par « Valider » (EcritureCommandesWeb.cs, lot 7 du plan « RIG v3 complet ») -- le dossier auquel la commande validée est
/// rattachée -- et, pour une commande VALIDÉE, les éditions posées dans la file pour cette demande (DEMANDE_EDITION, lot 19 : « Ce
/// qui a été envoyé », comme le Tableau des éditions de RIG v2 les montre). Le rapprochement (chercher le débiteur) est la recherche
/// de « Réquisitions » (LectureEntreprisesRequi.cs), appelée par le pont. Validée sur un NON-INSCRIT (EcritureCommandesWeb.cs), la demande
/// n'a pas de dossier et porte son numéro : son nom vient de NON_INSCRIT.
/// LE GREFFE À QUI LA COMMANDE EST ADRESSÉE (demande du 17/12/2026, conv-2688) : le codeGreffe de son flux, que NéoRIG ne lit pas. Mesuré le
/// 17/12/2026 sur RIG_DEV (greffe 3801) : toute commande reçue en porte un ; des 3 263 à traiter, 2 484 sont adressées à un autre greffe, et
/// presque aucune de celles-là n'a de dossier ici, alors que 750 des 779 adressées à 3801 en ont un (<see cref="AutresGreffesAsync"/>).
/// </summary>
// fix-ok: pas un correctif a l'aveugle -- lot 19 (plan-f4fb097f), fichier ecrit en plusieurs passes. Cause mesuree : capture
// lot7\commandes-web-8 « Aucun type d'inscription n'a été reçu » alors que le flux CMDWB_FLUX de RIG_DEV en porte (commande 252,
// 60924-UCRID : 28 typePrivilege, lus le 28/11/2026) -- la lecture ne prenait pas la colonne ; une base de banc peut ne pas avoir
// CMDWB_FLUX ni toutes les colonnes de DEMANDE_EDITION (d'ou les sondes de colonnes).
// fix-ok: pas un correctif a l'aveugle -- lot 4 du plan-e1519f1d (03/12/2026), la lecture de l'ecran (LireTableauAsync) ecrite en plusieurs
// retouches ; cause mesuree : l'ecran lisait SELECT TOP (500) ... ORDER BY CMDWB_DATE_COMMANDE tous etats confondus, et RIG_DEV complet porte
// 3 490 commandes (3 337 A, 92 V, 14 R, 47 S, relu sur SQL-DEV le 03/12/2026) : tuiles, statistiques et « Validée » comptes sur les 500 plus
// anciennes. Banc tests/CommandesWebCheck/BaseVolume.cs.
public static class LectureCommandesWeb
{
    /// <summary>Le greffe de la ligne est obligatoire. Le destinataire du flux, lorsqu'il est précisé,
    /// doit être ce greffe ou un ancien code fusionné chez lui. L'absence de libellé dans le tableau
    /// (code inconnu ou d'essai, voir AutresGreffesAsync) ne prouve aucun rattachement.</summary>
    internal static async Task<(CommandeWebLue? Ligne, bool DestinataireConfirme)> LirePourConsultationAsync(
        SqlConnection cn, string greffe, int id, CancellationToken ct)
    {
        var b = await SonderAsync(cn, ct);
        const string filtre = "c.CMDWB_ID_CMDWB = @id AND c.CMDWB_CODE_GREFFE = @greffe";
        var (lues, _) = await LireLignesAsync(cn, Requete(b, filtre, "c.CMDWB_ID_CMDWB", false),
            ct, new SqlParameter("@id", SqlDbType.Int) { Value = id }, new SqlParameter("@greffe", greffe));
        if (lues.Count != 1) return (null, false);
        var (ligne, flux, _) = lues[0];
        if (flux.Illisible) return (ligne, false);
        if (flux.CodeGreffe is not { } code || code == greffe) return (ligne, true);
        if (!b.AnciensGreffes) return (ligne, false);
        await using var ancien = await LectureV2.LireAsync(cn,
            "SELECT 1 FROM v2.ANCIEN_CODE_GREFFE WHERE ANCIEN_CODE = @code AND NOUVEAU_CODE = @greffe",
            ct, new SqlParameter("@code", code), new SqlParameter("@greffe", greffe));
        return (ligne, await ancien.ReadAsync(ct));
    }

    /// <summary>Au plus autant de commandes (le plafond des écrans faits main).</summary>
    public const int Plafond = RoutesEcransMain.Plafond;

    private const string Familles = "(2, 5, 11, 12, 13)";

    /// <summary>Ce que la base porte : la colonne du flux, le référentiel des types, l'agent de la demande, le journal des gestes (les
    /// passages de l'automate), le dossier retenu par la demande et sa fiche (son nom). Une base de banc peut n'avoir ni l'un ni
    /// l'autre.</summary>
    private const string Sonde = """
        SELECT COL_LENGTH('v2.COMMANDE_WEB', 'CMDWB_FLUX') AS Flux, OBJECT_ID('v2.TYPE_INSCRIPTION') AS Types,
               COL_LENGTH('v2.COMMANDE_WEB', 'CMDWB_ID_ADRBS_CORRIGEE') AS Correction,
               COL_LENGTH('v2.DEMANDE', 'DMND_NOM_UTILISATEUR') AS Agent, OBJECT_ID('soc.Journal') AS Journal,
               CASE WHEN COL_LENGTH('v2.DEMANDE', 'DMND_ID_DSRCS') IS NOT NULL AND OBJECT_ID('rec.DossierRcs') IS NOT NULL
                         AND OBJECT_ID('rec.Entreprise') IS NOT NULL THEN 1 END AS Dossier,
               OBJECT_ID('v2.NON_INSCRIT') AS NonInscrits,
               CASE WHEN COL_LENGTH('v2.CODE_GREFFE', 'R_CODEGREFFE_VILLE') IS NOT NULL AND COL_LENGTH('v2.CODE_GREFFE', 'R_CODEGREFFE_ETAT') IS NOT NULL
                    THEN 1 END AS Greffes, OBJECT_ID('v2.ANCIEN_CODE_GREFFE') AS AnciensGreffes
        """;

    /// <summary>Le nom du dossier retenu par la demande (DMND_ID_DSRCS, posé par « Valider ») : celui de la recherche du débiteur
    /// (LectureEntreprisesRequi.Nom, la dénomination ou le patronyme et le prénom).</summary>
    private const string JointureDossier = """
        LEFT JOIN rec.DossierRcs AS s ON s.Id = d.DMND_ID_DSRCS
        LEFT JOIN rec.Entreprise AS e ON e.Id = s.IdEntreprise
        """;

    /// <summary>Le non-inscrit retenu par une demande sans dossier RCS : celui dont elle porte le numéro (EcritureCommandesWeb.ValiderAsync).</summary>
    private const string JointureNonInscrit = $"""
        OUTER APPLY (SELECT TOP (1) {LectureEntreprisesRequi.Nom} AS Nom FROM {LectureEntreprisesRequi.FicheNonInscrit} AS i JOIN rec.Entreprise AS e ON e.Id = i.IdEntreprise
                     WHERE d.DMND_ID_DSRCS IS NULL AND i.NumeroGestion = d.DMND_NUM_INDICATIF ORDER BY i.Id DESC) AS ni
        """;

    private const string EnAttenteEnvoi = "c.CMDWB_ETAT='V' AND EXISTS (SELECT 1 FROM rec.EditionCommandeWeb a WHERE a.IdCommande=c.CMDWB_ID_CMDWB AND a.IdDemande=c.CMDWB_ID_DMND)";

    /// <summary>Ce que la sonde a trouvé dans la base.</summary>
    private sealed record Portee(bool Flux, bool Types, bool Agent, bool Journal, bool Dossier, bool NonInscrits, bool Greffes, bool AnciensGreffes, bool Correction);

    /// <summary>Les commandes de la base qui répondent à <paramref name="filtre"/> (une condition sur <c>c</c>), dans l'ordre
    /// <paramref name="ordre"/>, au plus @plafond quand <paramref name="plafonnee"/> ; Total : toutes celles du filtre.</summary>
    private static string Requete(Portee b, string filtre, string ordre, bool plafonnee) => $"""
        SELECT {(plafonnee ? "TOP (@plafond) " : "")}c.CMDWB_ID_CMDWB, c.CMDWB_REFERENCE_COMMANDE, c.CMDWB_NUMERO_SUIVI, c.CMDWB_DATE_COMMANDE, c.CMDWB_FAMILLE,
               c.CMDWB_TYPE_PRODUIT, c.CMDWB_ORIGINE, c.CMDWB_SIREN, c.CMDWB_DENOMINATION, c.CMDWB_NOM_REQUERANT, c.CMDWB_ETAT,
               c.CMDWB_MOTIF, c.CMDWB_DATE_TRAITEMENT, d.DMND_NUM_DEMANDE AS NumeroDemande, d.DMND_NUM_INDICATIF AS DossierDemande,
               c.CMDWB_ID_DMND, {(b.Flux ? "c.CMDWB_FLUX" : "CAST(NULL AS varbinary(max)) AS CMDWB_FLUX")},
               {(b.Correction ? "adr.Id AS Correction, adr.NumeroVoie, adr.ComplementNumero, adr.TypeVoie, adr.NomVoie, adr.PreAdresse, adr.SuiteAdresse, adr.BoitePostale, adr.CodePostal, adr.Localite, adr.Pays" : "NULL AS Correction")},
               CASE WHEN {EnAttenteEnvoi} THEN 1 ELSE 0 END AS EnAttenteEnvoi,
               {(b.Agent ? "d.DMND_NOM_UTILISATEUR" : "CAST(NULL AS varchar(255))")} AS ValideePar,
               {(b.Dossier ? LectureEntreprisesRequi.Nom : "CAST(NULL AS varchar(255))")} AS NomDossier,
               {(b.Dossier && b.NonInscrits ? "ni.Nom" : "CAST(NULL AS varchar(255))")} AS NomNonInscrit, COUNT(*) OVER () AS Total
        FROM v2.COMMANDE_WEB AS c
        LEFT JOIN v2.DEMANDE AS d ON d.DMND_ID_DMND = c.CMDWB_ID_DMND
        {(b.Correction ? "LEFT JOIN rec.Adresse adr ON adr.Id=c.CMDWB_ID_ADRBS_CORRIGEE AND c.CMDWB_CODE_GREFFE=@greffe" : "")}
        {(b.Dossier ? JointureDossier : "")}
        {(b.Dossier && b.NonInscrits ? JointureNonInscrit : "")}
        WHERE c.CMDWB_FAMILLE IN {Familles} AND ({filtre})
        ORDER BY {ordre}
        """;

    /// <summary>
    /// LE TABLEAU d'une commande (TableauxCommandesWeb) : la règle de TraitementCommandes.Tableau (Metier/TraitementCommandes.cs), en SQL --
    /// une saisie au guichet (MAN) dans « Commandes manuelles » quel que soit son état, une commande reçue en attente (T) ou validée (V) dans le
    /// sien, toute autre (à traiter, rejetée) dans « À traiter ». tests/CommandesWebCheck/BaseVolume.cs compare les deux sur toutes les paires.
    /// </summary>
    private const string TableauSql = $"""
        CASE WHEN c.CMDWB_ORIGINE = 'MAN' THEN '{TableauxCommandesWeb.Manuelles}' WHEN c.CMDWB_ETAT = 'T' THEN '{TableauxCommandesWeb.EnAttente}'
             WHEN c.CMDWB_ETAT = 'V' THEN '{TableauxCommandesWeb.Validee}' ELSE '{TableauxCommandesWeb.ATraiter}' END
        """;

    /// <summary>L'ordre d'un tableau (TraitementCommandes.Ordonner) : une file de travail, la plus ancienne d'abord ; « Validée », la plus
    /// récemment traitée d'abord ; « Commandes manuelles », la plus récemment saisie d'abord.</summary>
    private static string Ordre(string tableau) => tableau switch
    {
        TableauxCommandesWeb.Validee => "COALESCE(c.CMDWB_DATE_TRAITEMENT, c.CMDWB_DATE_COMMANDE) DESC, c.CMDWB_ID_CMDWB DESC",
        TableauxCommandesWeb.Manuelles => "c.CMDWB_DATE_COMMANDE DESC, c.CMDWB_ID_CMDWB DESC",
        _ => "c.CMDWB_DATE_COMMANDE, c.CMDWB_ID_CMDWB",
    };

    /// <summary>Un nom de tableau connu (<see cref="TableauxCommandesWeb"/>).</summary>
    public static bool TableauConnu(string? tableau) => tableau is TableauxCommandesWeb.ATraiter or TableauxCommandesWeb.EnAttente
                                                        or TableauxCommandesWeb.Validee or TableauxCommandesWeb.Manuelles;

    /// <summary>Le dernier passage de l'automate sur chaque commande, réduit à ce que l'écran compte : réussi, ou raté avec sa raison et ses
    /// candidats (0, 1, 2 pour « plusieurs » : TraitementCommandes.CauseAutomate ne distingue pas plus).</summary>
    private const string PassagesComptes = $"""
        SELECT x.IdObjet, x.Reussi,
               CASE WHEN x.Reussi = 1 THEN N'' ELSE ISNULL(JSON_VALUE(x.Apres, '$.raison'), N'') END AS Raison,
               CASE WHEN x.Reussi = 1 THEN 0 WHEN x.Candidats IS NULL OR x.Candidats = 0 THEN 0 WHEN x.Candidats = 1 THEN 1 ELSE 2 END AS Candidats
        FROM (SELECT d.IdObjet, d.Apres, CAST(CASE WHEN JSON_VALUE(d.Apres, '$.reussi') = 'true' THEN 1 ELSE 0 END AS bit) AS Reussi,
                     TRY_CAST(JSON_VALUE(d.Apres, '$.candidats') AS int) AS Candidats
              FROM ({AutomateCommandesWeb.DerniersPassages}) AS d
              WHERE d.Apres IS NOT NULL) AS x
        """;

    /// <summary>Les éditions de la demande des commandes validées, dans l'ordre où elles ont été posées. Une colonne que la table
    /// d'un banc n'a pas se lit vide (<paramref name="colonnes"/> : celles de la base).</summary>
    private static string RequeteEditions(IReadOnlySet<string> colonnes, bool mails, bool pseudo)
    {
        string C(string nom) => colonnes.Contains(nom) ? $"e.{nom}" : $"NULL AS {nom}";
        // « AUTRES INSCRIPTIONS » : la pseudo-variable est celle de la DEMANDE (EcritureCommandesWeb), seule l'édition de l'état
        // (source CMD_ETAT_END) l'imprime -- la lettre de la même demande ne la porte pas.
        // fix-ok: la lecture des éditions ne relisait pas PSEUDO_VARIABLE (banc CommandesWebCheck rouge, « lecture LOT2_ETAT_END_RSM= » sur ALPHA).
        var autres = pseudo && colonnes.Contains("DMNED_CODE_ENTITE_SOURCE")
            ? "CASE WHEN e.DMNED_CODE_ENTITE_SOURCE = 'CMD_ETAT_END' THEN (SELECT TOP (1) p.PSDVR_VALEUR_VARIABLE FROM v2.PSEUDO_VARIABLE AS p "
              + $"WHERE p.PSDVR_ID_DEMANDE = e.DMNED_ID_DMND AND p.PSDVR_NOM_VARIABLE = '{EnvoisCommandesWeb.AutresInscriptions}') END"
            : "NULL";
        return $"""
            SELECT e.DMNED_ID_DMND, {C("DMNED_LIBELLE_DOCUMENT")}, {C("DMNED_CODE_MAQUETTE")}, {C("DMNED_TYPE_PAPIER")},
                   {C("DMNED_NOMBRE_EXEMPLAIRE")}, {C("DMNED_PHASE_TRAITEMENT")}, {C("DMNED_IMPRIMANTE")}, {C("DMNED_EMAIL_TYPE")},
                   {C("DMNED_ADRESSE_MAIL_DESTINATAIRE")}, {autres} AS AutresInscriptions,
                   {(mails ? "(SELECT COUNT(*) FROM v2.DEMANDE_EDITION_EMAIL AS m WHERE m.DMEEE_ID_DMNED = e.DMNED_ID_DMNED)" : "0")} AS Mails
            FROM v2.DEMANDE_EDITION AS e
            WHERE e.DMNED_ID_DMND IN (SELECT CAST(j.value AS int) FROM OPENJSON(@demandes) AS j)
            ORDER BY e.DMNED_ID_DMND, e.DMNED_ID_DMNED
            """;
    }

    /// <summary>Les commandes reçues, au plus <paramref name="plafond"/>, les plus anciennes d'abord ; <paramref name="etat"/> : celles de cet
    /// état seulement (l'automate lit toutes les commandes à traiter, « A », quel que soit l'historique du greffe). Avec elles, le dernier
    /// passage de l'automate sur chacune (AutomateCommandesWeb.LirePassagesAsync), aucun sans journal des gestes. L'écran ne lit pas ici :
    /// <see cref="LireTableauAsync"/>.</summary>
    public static async Task<CommandesWebLues> LireAsync(SqlConnection baseGreffe, CancellationToken ct, int plafond = Plafond,
                                                       string? etat = null, string? greffe = null)
    {
        var b = await SonderAsync(baseGreffe, ct);
        var filtre = "(@etat IS NULL OR c.CMDWB_ETAT = @etat)" + (greffe is null ? "" : " AND c.CMDWB_CODE_GREFFE = @greffe");
        var (lues, total) = await LireLignesAsync(baseGreffe, Requete(b, filtre, Ordre(TableauxCommandesWeb.ATraiter), true), ct,
                                                  new SqlParameter("@plafond", SqlDbType.Int) { Value = plafond },
                                                  new SqlParameter("@greffe", SqlDbType.VarChar, 10) { Value = (object?)greffe ?? DBNull.Value },
                                                  new SqlParameter("@etat", SqlDbType.Char, 1) { Value = (object?)etat ?? DBNull.Value });
        var autres = greffe is not null && b.Flux && b.Greffes ? await AutresGreffesAsync(baseGreffe, b, greffe, ct) : null;
        var lignes = await CompleterAsync(baseGreffe, b, lues, ct, autres);
        return new CommandesWebLues(lignes, total, await PassagesAsync(baseGreffe, b, lignes, ct));
    }

    /// <summary>
    /// CE QUE L'ÉCRAN MONTRE pour <paramref name="r"/> (plan « Commandes web : automate de traitement + écrans réussies / ratées / manuelles »,
    /// lot 4, 03/12/2026) -- RIG_DEV porte 3 490 commandes : l'écran qui en lisait les 500 plus anciennes, tous états confondus, comptait faux
    /// et ne montrait pas les dernières validées.
    ///   - LES COMPTES de toute la base aux critères de la recherche et de la loupe (sauf le tableau et la famille, que l'écran choisit parmi
    ///     eux) : un COUNT groupé par tableau, famille, état, et dernier passage de l'automate (réussi ; raté, sa raison et ses candidats) --
    ///     les tuiles, les étiquettes, leur petit texte et les statistiques en sont tirés, jamais de lignes plafonnées ;
    ///   - LES LIGNES du tableau demandé, à sa famille et à ces critères, dans l'ordre du tableau, au plus <see cref="Plafond"/> ; Total : toutes
    ///     les siennes (l'écran dit « les 500 premières sur N », la loupe atteint les autres) ;
    ///   - LES ENVELOPPES : les commandes de même référence que ces lignes, dans tout tableau (le détail montre ses membres et les ouvre), et la
    ///     commande ouverte si elle n'est pas parmi les lignes, avec <c>OuverteRetenue</c> : le filtre la garde-t-il ?
    /// LA LOUPE se lit comme NéoRIG (LectureSaisieCommandesWeb.cs, EfSearchExecutor.cs, LikePattern.cs de D:\RIG-V3, origin/dev lu le
    /// 03/12/2026) : chaque terme exigé, comparé sans casse ni accents (SQL_Latin1_General_CP1_CI_AI) dans la dénomination reçue en colonne, le
    /// n° de commande et le n° de suivi ; le texte exact, bordé d'espaces, mot à mot avec un seul caractère qui n'est ni lettre ni chiffre entre
    /// deux mots ; le SIREN égal. LIMITE CONNUE, celle de NéoRIG (commandes-web-loupe-saisie-unique.md) : la dénomination que seul le flux XML
    /// porte n'est pas cherchée (RIG_DEV, 03/12/2026 : aucune des 1 719 commandes sans dénomination en colonne n'en a une dans son flux).
    /// </summary>
    /// <param name="greffe">Le code de ce greffe : une commande adressée à un autre le dit (<see cref="CommandeWebLue.AutreGreffe"/>).</param>
    public static async Task<CommandesWebLues> LireTableauAsync(SqlConnection baseGreffe, RechercheCommandesWeb r, string greffe,
        CancellationToken ct, bool corrections = false)
    {
        var b = await SonderAsync(baseGreffe, ct);
        // La liste historique reste accessible à l'agent admis. Seul PROC_COMMANDES_WEB
        // sur le greffe de la ligne donne accès à l'adresse corrigée.
        if (!corrections) b = b with { Correction = false };
        var criteres = new CriteresSql(r);
        var autresGreffes = b.Flux && b.Greffes ? await AutresGreffesAsync(baseGreffe, b, greffe, ct) : [];
        var parGreffe = autresGreffes.Count > 0;

        var comptes = new List<CompteCommandesWebLu>();
        await using (var lu = await LectureV2.LireAsync(baseGreffe, $"""
                         SELECT {TableauSql} AS Tableau, c.CMDWB_FAMILLE AS Famille, c.CMDWB_ETAT AS Etat,
                                {(b.Journal ? "p.Reussi, ISNULL(p.Raison, N'') AS Raison, ISNULL(p.Candidats, 0) AS Candidats"
                                            : "CAST(NULL AS bit) AS Reussi, N'' AS Raison, 0 AS Candidats")}, {(parGreffe ? "g.Code" : "''")} AS CodeGreffe, COUNT(*) AS Nombre
                         FROM v2.COMMANDE_WEB AS c
                         {(b.Journal ? $"LEFT JOIN ({PassagesComptes}) AS p ON p.IdObjet = CAST(c.CMDWB_ID_CMDWB AS varchar(40))" : "")}
                         {(parGreffe ? CodeGreffeSql : "")}
                         WHERE c.CMDWB_FAMILLE IN {Familles} AND {criteres.Communs}
                         GROUP BY {TableauSql}, c.CMDWB_FAMILLE, c.CMDWB_ETAT{(parGreffe ? ", g.Code" : "")}{(b.Journal ? ", p.Reussi, p.Raison, p.Candidats" : "")}
                         """, ct, criteres.Parametres(journal: b.Journal)))
        {
            while (await lu.ReadAsync(ct))
                comptes.Add(new CompteCommandesWebLu(lu.GetString(0), Convert.ToInt32(lu["Famille"], CultureInfo.InvariantCulture),
                    FormeLigne.Texte(lu, "Etat").Trim(), lu["Reussi"] is DBNull ? null : Convert.ToBoolean(lu["Reussi"], CultureInfo.InvariantCulture),
                    FormeLigne.Texte(lu, "Raison"), Convert.ToInt32(lu["Candidats"], CultureInfo.InvariantCulture),
                    Convert.ToInt32(lu["Nombre"], CultureInfo.InvariantCulture), autresGreffes.ContainsKey(FormeLigne.Texte(lu, "CodeGreffe").Trim())));
        }

        var (lues, total) = await LireLignesAsync(baseGreffe, Requete(b, criteres.DuTableau, Ordre(r.Tableau), true), ct,
                                                  [.. criteres.Parametres(), new SqlParameter("@plafond", SqlDbType.Int) { Value = Plafond },
                                                   new SqlParameter("@greffe", SqlDbType.VarChar, 10) { Value = greffe }]);
        var ids = lues.Select(l => l.Ligne.Id).ToHashSet();
        bool? ouverteRetenue = null;
        if (r.Ouverte is { } ouverte && !(ouverteRetenue = ids.Contains(ouverte)).Value)
        {
            await using var garde = await LectureV2.LireAsync(baseGreffe,
                $"SELECT COUNT(*) FROM v2.COMMANDE_WEB AS c WHERE c.CMDWB_ID_CMDWB = @ouverte AND c.CMDWB_FAMILLE IN {Familles} AND {criteres.DuTableau}", ct,
                [.. criteres.Parametres(), new SqlParameter("@ouverte", SqlDbType.Int) { Value = ouverte }]);
            ouverteRetenue = await garde.ReadAsync(ct) && garde.GetInt32(0) > 0;
        }
        var references = lues.Select(l => l.Ligne.Reference).Where(x => x.Length > 0).Distinct(StringComparer.Ordinal).ToArray();
        // En deux temps : les identifiants des commandes de ces references (et de l'ouverte), puis les seules qui manquent. Les references
        // sont typees comme la colonne (varchar) et les lignes deja lues ecartees ici : comparees en nvarchar(max), ou ecartees par une
        // anti-jointure sur la liste, elles faisaient lire chaque commande contre chaque element (721 puis 150 ms sur 3 490 commandes,
        // sys.dm_exec_query_stats du 03/12/2026 ; 5 ms ainsi).
        // La commande ouverte s'y ajoute ici, pas dans le filtre : un « OU » sur elle y refaisait la comparaison commande par commande.
        var manquantes = new List<int>();
        if (references.Length > 0)
        {
            await using var enveloppes = await LectureV2.LireAsync(baseGreffe, $"""
                SELECT c.CMDWB_ID_CMDWB FROM v2.COMMANDE_WEB AS c
                WHERE c.CMDWB_FAMILLE IN {Familles}
                  AND c.CMDWB_REFERENCE_COMMANDE IN (SELECT j.Reference FROM OPENJSON(@references) WITH (Reference varchar(100) '$') AS j)
                """, ct, new SqlParameter("@references", SqlDbType.NVarChar, -1) { Value = JsonSerializer.Serialize(references) });
            while (await enveloppes.ReadAsync(ct))
                if (!ids.Contains(enveloppes.GetInt32(0))) manquantes.Add(enveloppes.GetInt32(0));
        }
        if (r.Ouverte is { } lue && !ids.Contains(lue) && !manquantes.Contains(lue)) manquantes.Add(lue);
        var autres = manquantes.Count == 0 ? [] : (await LireLignesAsync(baseGreffe, Requete(b,
                "c.CMDWB_ID_CMDWB IN (SELECT j.Id FROM OPENJSON(@manquantes) WITH (Id int '$') AS j)", "c.CMDWB_ID_CMDWB", false), ct,
            new SqlParameter("@manquantes", SqlDbType.NVarChar, -1) { Value = JsonSerializer.Serialize(manquantes) },
            new SqlParameter("@greffe", SqlDbType.VarChar, 10) { Value = greffe })).Lues;

        var toutes = await CompleterAsync(baseGreffe, b, [.. lues, .. autres], ct, autresGreffes);
        return new CommandesWebLues([.. toutes.Take(lues.Count)], total, await PassagesAsync(baseGreffe, b, toutes, ct), [.. comptes],
                                    [.. toutes.Skip(lues.Count)], ouverteRetenue);
    }

    /// <summary>La sonde de la base : ce qu'elle porte (une base de banc peut n'avoir ni flux, ni référentiel, ni journal).</summary>
    private static async Task<Portee> SonderAsync(SqlConnection baseGreffe, CancellationToken ct)
    {
        await using var s = await LectureV2.LireAsync(baseGreffe, Sonde, ct);
        await s.ReadAsync(ct);
        return new Portee(s["Flux"] is not DBNull, s["Types"] is not DBNull, s["Agent"] is not DBNull, s["Journal"] is not DBNull, s["Dossier"] is not DBNull,
                          s["NonInscrits"] is not DBNull, s["Greffes"] is not DBNull, s["AnciensGreffes"] is not DBNull, s["Correction"] is not DBNull);
    }

    /// <summary>Les lignes de <paramref name="requete"/> (<see cref="Requete"/>), leur flux et leur demande ; le Total de la requête.</summary>
    private static async Task<(List<(CommandeWebLue Ligne, FluxCommandeWeb Flux, int? Demande)> Lues, int Total)> LireLignesAsync(
        SqlConnection baseGreffe, string requete, CancellationToken ct, params SqlParameter[] parametres)
    {
        var lues = new List<(CommandeWebLue Ligne, FluxCommandeWeb Flux, int? Demande)>();
        var total = 0;
        await using var r = await LectureV2.LireAsync(baseGreffe, requete, ct, parametres);
        while (await r.ReadAsync(ct))
        {
            total = Convert.ToInt32(r["Total"], CultureInfo.InvariantCulture);
            string T(string c) => FormeLigne.Texte(r, c).Trim();
            var flux = FluxCommandeWeb.Lire(r["CMDWB_FLUX"] as byte[]);
            var denomination = T("CMDWB_DENOMINATION") is { Length: > 0 } recue ? recue : flux.Denomination ?? "";
            lues.Add((new CommandeWebLue(Convert.ToInt32(r["CMDWB_ID_CMDWB"], CultureInfo.InvariantCulture), T("CMDWB_REFERENCE_COMMANDE"),
                T("CMDWB_NUMERO_SUIVI"), FormeLigne.DateDe(r, "CMDWB_DATE_COMMANDE"), Convert.ToInt32(r["CMDWB_FAMILLE"], CultureInfo.InvariantCulture),
                T("CMDWB_TYPE_PRODUIT"), T("CMDWB_ORIGINE"), T("CMDWB_SIREN"), denomination, T("CMDWB_NOM_REQUERANT"),
                T("CMDWB_ETAT"), T("CMDWB_MOTIF"), FormeLigne.DateDe(r, "CMDWB_DATE_TRAITEMENT"), T("NumeroDemande"), T("DossierDemande"),
                Livraison: r["Correction"] is int ? AdressesCommandesWeb.LivraisonCorrigee(r, flux, null).Livraison : [.. flux.Livraison],
                EnAttenteEnvoi: r.GetInt32(r.GetOrdinal("EnAttenteEnvoi")) == 1, ReferenceClient: flux.ReferenceClient ?? "", NumeroGestion: flux.NumeroGestion ?? "",
                NumeroAffaire: flux.NumeroAffaire ?? "", FluxIllisible: flux.Illisible, Email: flux.EmailLivraison ?? "",
                ValideePar: T("ValideePar"), NomDossier: T("NomNonInscrit") is { Length: > 0 } nonInscrit ? nonInscrit : T("NomDossier"),
                DossierNonInscrit: T("NomNonInscrit").Length > 0, AdresseEntreprise: flux.AdresseEntreprise, ProduitDuFlux: flux.TypeProduit),
                flux, r["CMDWB_ID_DMND"] is DBNull ? null : Convert.ToInt32(r["CMDWB_ID_DMND"], CultureInfo.InvariantCulture)));
        }
        return (lues, total);
    }

    /// <summary>Les lignes lues avec leurs types d'inscription traduits, pour une validée les éditions de sa demande et, quand l'appelant donne
    /// les <paramref name="autresGreffes"/>, celui à qui une commande est adressée si c'est l'un d'eux.</summary>
    private static async Task<CommandeWebLue[]> CompleterAsync(SqlConnection baseGreffe, Portee b,
                                                              List<(CommandeWebLue Ligne, FluxCommandeWeb Flux, int? Demande)> lues, CancellationToken ct,
                                                              IReadOnlyDictionary<string, string>? autresGreffes = null)
    {
        var referentiel = b.Types && lues.Any(l => l.Flux.TypesPrivilege.Count > 0) ? await ReferentielAsync(baseGreffe, ct) : [];
        var demandes = lues.Where(l => l.Ligne.Etat == "V" && l.Demande is not null).Select(l => l.Demande!.Value).Distinct().ToArray();
        var editions = demandes.Length > 0 ? await EditionsAsync(baseGreffe, demandes, ct) : new Dictionary<int, List<EditionCommandeLue>>();
        return [.. lues.Select(l => l.Ligne with
        {
            Types = [.. l.Flux.TypesPrivilege.Select(code => Traduire(code, referentiel))],
            AutreGreffe = l.Flux.CodeGreffe is { } code ? autresGreffes?.GetValueOrDefault(code) ?? "" : "",
            Livraison = l.Flux.CodeGreffe is { } destination && autresGreffes?.ContainsKey(destination) == true
                ? [.. l.Flux.Livraison] : l.Ligne.Livraison,
            Editions = l.Ligne.Etat == "V" && l.Demande is { } d && editions.TryGetValue(d, out var e) ? [.. e] : [],
        })];
    }

    /// <summary>Le codeGreffe du flux (g.Code), lu SANS l'analyser comme du XML, pour les comptes de toute la base : les quatre caractères de la
    /// première balise sans préfixe, ceux que lit <see cref="FluxCommandeWeb"/>, cherchés dans le début du flux (il précède l'objet commandé) ;
    /// vide sans elle, et pour une commande validée, que les raisons des ratées ne comptent pas. Mesuré sur les 3 490 commandes de RIG_DEV le
    /// 17/12/2026 : le flux entier, trois fois par commande, ajoutait 100 à 200 ms à chaque lecture.</summary>
    private const string CodeGreffeSql = """
        CROSS APPLY (SELECT CASE WHEN c.CMDWB_ETAT <> 'V' THEN CAST(SUBSTRING(c.CMDWB_FLUX, 1, 8000) AS varchar(8000)) END AS Debut) AS x
        CROSS APPLY (SELECT CASE WHEN CHARINDEX('<codeGreffe>', x.Debut) > 0 THEN SUBSTRING(x.Debut, CHARINDEX('<codeGreffe>', x.Debut) + 12, 4) ELSE '' END AS Code) AS g
        """;

    /// <summary>
    /// Les AUTRES greffes du référentiel (CODE_GREFFE), par code, sous le nom que l'écran montre : « Toulon (8305) ». N'y sont pas, pour ne
    /// jamais dire à tort qu'une commande est ailleurs : ce greffe, ses anciens codes (ANCIEN_CODE_GREFFE : les greffes fusionnés dans le sien) et
    /// les greffes d'essai (état « 0 » : 9995 DEV, 9999 RECETTE). Un code inconnu du référentiel n'y est pas non plus.
    /// </summary>
    private static async Task<Dictionary<string, string>> AutresGreffesAsync(SqlConnection baseGreffe, Portee b, string greffe, CancellationToken ct)
    {
        var autres = new Dictionary<string, string>(StringComparer.Ordinal);
        await using var r = await LectureV2.LireAsync(baseGreffe, $"""
            SELECT g.R_CODEGREFFE_VALEUR AS Code, COALESCE(NULLIF(LTRIM(RTRIM(g.R_CODEGREFFE_VILLE)), ''), g.R_CODEGREFFE_LIBELLE_ECRAN) AS Ville
            FROM v2.CODE_GREFFE AS g
            WHERE g.R_CODEGREFFE_VALEUR <> @greffe AND ISNULL(g.R_CODEGREFFE_ETAT, '') <> '0'
              {(b.AnciensGreffes ? "AND NOT EXISTS (SELECT 1 FROM v2.ANCIEN_CODE_GREFFE AS a WHERE a.ANCIEN_CODE = g.R_CODEGREFFE_VALEUR AND a.NOUVEAU_CODE = @greffe)" : "")}
            """, ct, new SqlParameter("@greffe", SqlDbType.VarChar, 10) { Value = greffe });
        while (await r.ReadAsync(ct))
        {
            var code = FormeLigne.Texte(r, "Code").Trim();
            autres[code] = $"{FormeLigne.Texte(r, "Ville").Trim()} ({code})";
        }
        return autres;
    }

    /// <summary>Le dernier passage de l'automate sur chacune des <paramref name="lignes"/> qui en a un ; aucun sans journal des gestes.</summary>
    private static async Task<PassageAutomateLu[]> PassagesAsync(SqlConnection baseGreffe, Portee b, CommandeWebLue[] lignes, CancellationToken ct)
    {
        if (!b.Journal || lignes.Length == 0) return [];
        var lus = lignes.Select(l => l.Id).ToHashSet();
        return [.. (await AutomateCommandesWeb.LirePassagesAsync(baseGreffe, ct)).Where(p => lus.Contains(p.Commande))
                    .Select(p => new PassageAutomateLu(p.Commande, p.InstantUtc, p.Reussi, p.Raison, p.Candidats))];
    }

    /// <summary>
    /// Les critères de l'écran en SQL : <see cref="Communs"/> -- la période de commande, le SIREN et le n° de commande contenus, les validées en
    /// attente d'envoi, les termes de la loupe -- et <see cref="DuTableau"/>, avec en plus la famille et le tableau. Chaque requête reçoit SES
    /// paramètres (<see cref="Parametres"/> : un SqlParameter n'appartient qu'à une commande).
    /// </summary>
    private sealed class CriteresSql
    {
        /// <summary>La comparaison de la loupe de NéoRIG (EfSearchExecutor.CollationSansAccent).</summary>
        private const string SansAccent = "COLLATE SQL_Latin1_General_CP1_CI_AI";

        /// <summary>Le séparateur du texte exact (LikePattern.Phrase de NéoRIG) : un caractère qui n'est ni lettre ni chiffre.</summary>
        private const string Separateur = "[^0-9A-Za-z]";

        private readonly List<string> conditions = [];
        private readonly List<(string Nom, SqlDbType Type, int Taille, object Valeur)> valeurs = [];

        public CriteresSql(RechercheCommandesWeb r)
        {
            if (r.Du is { } du) Poser("c.CMDWB_DATE_COMMANDE >= @du", "@du", SqlDbType.DateTime, 0, du.Date);
            if (r.Au is { } au && au.Date < DateTime.MaxValue.Date) Poser("c.CMDWB_DATE_COMMANDE < @au", "@au", SqlDbType.DateTime, 0, au.Date.AddDays(1));
            var siren = new string([.. (r.Siren ?? "").Where(char.IsAsciiDigit)]);
            if (siren.Length > 0) Poser("REPLACE(c.CMDWB_SIREN, ' ', '') LIKE @siren", "@siren", SqlDbType.VarChar, 40, $"%{siren}%");
            if ((r.Reference ?? "").Trim() is { Length: > 0 } reference)
                Poser("c.CMDWB_REFERENCE_COMMANDE LIKE @reference", "@reference", SqlDbType.NVarChar, 400, Contient(reference));
            if (r.EnAttenteEnvoi) conditions.Add(EnAttenteEnvoi);
            var rang = 0;
            foreach (var t in r.Termes ?? [])
            {
                var nom = $"@t{rang++}";
                string Champs(string champ) => $"c.CMDWB_DENOMINATION {champ} OR c.CMDWB_REFERENCE_COMMANDE {champ} OR c.CMDWB_NUMERO_SUIVI {champ}";
                switch (t.Sorte)
                {
                    case "Siren":
                        Poser($"REPLACE(c.CMDWB_SIREN, ' ', '') = {nom}", nom, SqlDbType.VarChar, 40, t.Texte);
                        break;
                    case "Exact":
                        var mots = t.Texte.Split(' ', StringSplitOptions.RemoveEmptyEntries);
                        if (mots.Length == 0) break;
                        var motif = $"%{Separateur}{string.Join(Separateur, mots.Select(Echapper))}{Separateur}%";
                        Poser($"((' ' + c.CMDWB_DENOMINATION + ' ') {SansAccent} LIKE {nom} OR (' ' + c.CMDWB_REFERENCE_COMMANDE + ' ') {SansAccent} LIKE {nom} "
                              + $"OR (' ' + c.CMDWB_NUMERO_SUIVI + ' ') {SansAccent} LIKE {nom})", nom, SqlDbType.NVarChar, 400, motif);
                        break;
                    case "Contient":
                        Poser($"({Champs($"{SansAccent} LIKE {nom}")}{(t.AussiSiren ? $" OR REPLACE(c.CMDWB_SIREN, ' ', '') LIKE {nom}" : "")})",
                              nom, SqlDbType.NVarChar, 400, Contient(t.Texte));
                        break;
                    default:
                        throw new ArgumentException($"Critère de la loupe inconnu : « {t.Sorte} ».", nameof(r));
                }
            }
            Communs = conditions.Count == 0 ? "1 = 1" : string.Join(" AND ", conditions);
            DuTableau = $"{Communs} AND {TableauSql} = @tableau{(r.Famille is null ? "" : " AND c.CMDWB_FAMILLE = @famille")}";
            valeurs.Add(("@tableau", SqlDbType.VarChar, 20, r.Tableau));
            if (r.Famille is { } famille) valeurs.Add(("@famille", SqlDbType.Int, 0, famille));
        }

        /// <summary>Les critères sauf le tableau et la famille.</summary>
        public string Communs { get; }

        /// <summary>Les critères du tableau demandé, à sa famille.</summary>
        public string DuTableau { get; }

        /// <summary>Des paramètres neufs pour une requête ; <paramref name="journal"/> : avec l'écran des passages de l'automate.</summary>
        public SqlParameter[] Parametres(bool journal = false)
            => [.. valeurs.Select(v => new SqlParameter(v.Nom, v.Type) { Size = v.Taille, Value = v.Valeur }),
                .. journal ? [new SqlParameter("@ecran", SqlDbType.NVarChar, 80) { Value = AutomateCommandesWeb.Ecran }] : Array.Empty<SqlParameter>()];

        private void Poser(string condition, string nom, SqlDbType type, int taille, object valeur)
        {
            conditions.Add(condition);
            valeurs.Add((nom, type, taille, valeur));
        }

        private static string Contient(string texte) => $"%{Echapper(texte)}%";

        /// <summary>Les jokers de LIKE neutralisés par classe de caractères (LikePattern.Escape de NéoRIG), le crochet d'abord.</summary>
        private static string Echapper(string texte)
            => texte.Replace("[", "[[]", StringComparison.Ordinal).Replace("%", "[%]", StringComparison.Ordinal).Replace("_", "[_]", StringComparison.Ordinal);
    }

    /// <summary>Le référentiel TYPE_INSCRIPTION : (code reçu, code RIG, libellé d'écran), une requête.</summary>
    private static async Task<List<(string Paris, string Valeur, string Libelle)>> ReferentielAsync(SqlConnection baseGreffe, CancellationToken ct)
    {
        var lignes = new List<(string, string, string)>();
        await using var r = await LectureV2.LireAsync(baseGreffe, """
            SELECT R_TYPEINSCRI_PARIS, R_TYPEINSCRI_VALEUR, R_TYPEINSCRI_LIBELLE_ECRAN FROM v2.TYPE_INSCRIPTION WHERE R_TYPEINSCRI_PARIS IS NOT NULL
            """, ct);
        while (await r.ReadAsync(ct))
            lignes.Add((FormeLigne.Texte(r, "R_TYPEINSCRI_PARIS").Trim(), FormeLigne.Texte(r, "R_TYPEINSCRI_VALEUR").Trim(),
                        FormeLigne.Texte(r, "R_TYPEINSCRI_LIBELLE_ECRAN").Trim()));
        return lignes;
    }

    /// <summary>TraduireAsync (CommandeWebRepository.cs:196-225) : un code reçu, ses codes RIG (par valeur) et leur libellé joint
    /// par « / » ; sans équivalent, le code seul.</summary>
    internal static TypeInscriptionLu Traduire(string code, IReadOnlyList<(string Paris, string Valeur, string Libelle)> referentiel)
    {
        var correspondances = referentiel.Where(t => t.Paris == code).OrderBy(t => t.Valeur, StringComparer.Ordinal).ToList();
        return correspondances.Count == 0
            ? new TypeInscriptionLu(code, [], code)
            : new TypeInscriptionLu(code, [.. correspondances.Select(t => t.Valeur)],
                                    string.Join(" / ", correspondances.Select(t => t.Libelle.Length > 0 ? t.Libelle : t.Valeur)));
    }

    /// <summary>Les éditions des <paramref name="demandes"/> (celles des commandes validées lues), par demande ; aucune sans la file des
    /// éditions (une base de banc).</summary>
    private static async Task<Dictionary<int, List<EditionCommandeLue>>> EditionsAsync(SqlConnection baseGreffe, int[] demandes, CancellationToken ct)
    {
        var parDemande = new Dictionary<int, List<EditionCommandeLue>>();
        var colonnes = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        await using (var c = await LectureV2.LireAsync(baseGreffe, "SELECT name FROM sys.columns WHERE object_id = OBJECT_ID('v2.DEMANDE_EDITION')", ct))
            while (await c.ReadAsync(ct)) colonnes.Add(c.GetString(0));
        if (!colonnes.Contains("DMNED_ID_DMND") || !colonnes.Contains("DMNED_ID_DMNED")) return parDemande;
        var mails = await LectureV2.ValeurAsync(baseGreffe, "SELECT CASE WHEN OBJECT_ID('v2.DEMANDE_EDITION_EMAIL') IS NULL THEN 0 ELSE 1 END", ct) is 1;
        var pseudo = await LectureV2.ValeurAsync(baseGreffe, "SELECT CASE WHEN OBJECT_ID('v2.PSEUDO_VARIABLE') IS NULL THEN 0 ELSE 1 END", ct) is 1;
        await using var r = await LectureV2.LireAsync(baseGreffe, RequeteEditions(colonnes, mails, pseudo), ct,
                                                      new SqlParameter("@demandes", SqlDbType.NVarChar, -1) { Value = JsonSerializer.Serialize(demandes) });
        while (await r.ReadAsync(ct))
        {
            var demande = Convert.ToInt32(r["DMNED_ID_DMND"], CultureInfo.InvariantCulture);
            if (!parDemande.TryGetValue(demande, out var liste)) parDemande[demande] = liste = [];
            liste.Add(new EditionCommandeLue(FormeLigne.Texte(r, "DMNED_LIBELLE_DOCUMENT").Trim(), FormeLigne.Texte(r, "DMNED_CODE_MAQUETTE").Trim(),
                FormeLigne.Texte(r, "DMNED_TYPE_PAPIER").Trim(),
                r["DMNED_NOMBRE_EXEMPLAIRE"] is DBNull ? 1 : Convert.ToInt32(r["DMNED_NOMBRE_EXEMPLAIRE"], CultureInfo.InvariantCulture),
                FormeLigne.Texte(r, "DMNED_PHASE_TRAITEMENT").Trim(), FormeLigne.Texte(r, "DMNED_IMPRIMANTE").Trim(),
                FormeLigne.Texte(r, "DMNED_EMAIL_TYPE").Trim(), FormeLigne.Texte(r, "DMNED_ADRESSE_MAIL_DESTINATAIRE").Trim(),
                Convert.ToInt32(r["Mails"], CultureInfo.InvariantCulture), FormeLigne.Texte(r, "AutresInscriptions").Trim()));
        }
        return parDemande;
    }
}

/// <summary>
/// Ce que la V3 lit dans le flux XML d'une commande web (<c>documentParIdentifiantCommande</c>, CMDWB_FLUX) : le FluxCommandeWeb
/// de l'écran de NéoRIG (src\RIG.Infrastructure\Persistence\Repositories\CommandeWebRepository.cs:236-330, ses tests
/// tests\RIG.Infrastructure.Tests\Persistence\FluxCommandeWebTests.cs) ; l'e-mail de la livraison, pour le mail de rejet. Lecture par NOM LOCAL des éléments (le flux
/// porte un espace de noms ou non selon son émetteur) ; un flux absent (saisie au guichet) ou mal formé rend un contenu vide --
/// <see cref="Illisible"/> dit le second, pour que l'écran ne montre pas des champs vides sans dire pourquoi. Pas de DTD.
/// </summary>
internal sealed record FluxCommandeWeb
{
    public string? ReferenceClient { get; init; }

    /// <summary>Les lignes 1 à 4 de la livraison non vides, puis « code postal ville ».</summary>
    public IReadOnlyList<string> Livraison { get; init; } = [];

    /// <summary>Les lignes 1 à 4 de la livraison non vides, sans la ville ; le code postal et la localité (bureauDistributeur) : le
    /// destinataire des éditions (DestinataireLivraison.Depuis de NéoRIG).</summary>
    public IReadOnlyList<string> LignesLivraison { get; init; } = [];
    public string? CodePostalLivraison { get; init; }
    public string? LocaliteLivraison { get; init; }

    public string? NumeroGestion { get; init; }
    public string? NumeroAffaire { get; init; }
    public string? Denomination { get; init; }

    /// <summary>Le greffe à qui la commande est adressée (codeGreffe de l'objet commandé : « 8305 ») ; nul quand le flux n'en dit rien.</summary>
    public string? CodeGreffe { get; init; }

    /// <summary>Les codes typePrivilege reçus, sans blancs, sans doublon, dans l'ordre du flux.</summary>
    public IReadOnlyList<string> TypesPrivilege { get; init; } = [];

    // fix-ok: pas un correctif -- lot 1 du plan-d8defb72 ajoute ces quatre champs en trois retouches (proprietes, lecture, element) ;
    // cause de depart mesuree : le flux V3 ne lisait ni le produit, ni le SIREN commande, ni le requerant, ni son adresse electronique.
    // Ce que le mail de rejet à Infogreffe affiche, lu dans le flux comme NotificationRejetCommandeWebRebus.cs:40-51 de NéoRIG (lot 1 du
    // plan « Commandes web : parité complète avec NéoRIG à jour », RejetCommandesWeb.cs) : le produit commandé, le SIREN de l'objet
    // commandé, le requérant (ligne 1 de la livraison) et son adresse électronique (FluxCommandeWeb.cs:41-61 de NéoRIG).
    public string? TypeProduit { get; init; }
    public string? SirenDocument { get; init; }
    public string? NomRequerant { get; init; }
    public string? EmailLivraison { get; init; }

    /// <summary>L'adresse de l'ENTREPRISE visée (adresseRequisition : adresse, codePostal, bureauDistributeur), lue comme
    /// CommandeWebRepository.cs:284 et :315-317 de NéoRIG, jamais la livraison : celle du non-inscrit que l'agent crée
    /// (CreationNonInscritCommandesWeb.cs). Null quand le flux n'a pas d'élément adresseRequisition.</summary>
    public AdresseEntreprise? AdresseEntreprise { get; init; }

    public bool Illisible { get; init; }

    public static FluxCommandeWeb Lire(byte[]? flux)
    {
        if (flux is null || flux.Length == 0) return new FluxCommandeWeb();
        XDocument document;
        try
        {
            using var lecteur = XmlReader.Create(new MemoryStream(flux), new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit });
            document = XDocument.Load(lecteur);
        }
        catch (XmlException)
        {
            return new FluxCommandeWeb { Illisible = true };
        }

        var livraison = Premier(document, "coordonneesLivraison");
        var identifiant = Premier(document, "identifiantDocument");
        var (codePostal, localite) = (Texte(livraison, "codePostal"), Texte(livraison, "bureauDistributeur"));
        var derniere = string.Join(" ", new[] { codePostal, localite }.Where(m => !string.IsNullOrWhiteSpace(m)));
        string[] lignes =
        [
            .. new[] { Texte(livraison, "adresseLigne1"), Texte(livraison, "adresseLigne2"), Texte(livraison, "adresseLigne3"),
                       Texte(livraison, "adresseLigne4") }.Where(l => !string.IsNullOrWhiteSpace(l)).Select(l => l!),
        ];
        var requisition = Premier(document, "adresseRequisition");
        var entreprise = new AdresseEntreprise(Texte(requisition, "adresse"), Texte(requisition, "codePostal"), Texte(requisition, "bureauDistributeur"));
        return new FluxCommandeWeb
        {
            ReferenceClient = Texte(document.Root, "referenceClient"),
            Livraison = derniere.Length > 0 ? [.. lignes, derniere] : lignes,
            LignesLivraison = lignes,
            CodePostalLivraison = codePostal,
            LocaliteLivraison = localite,
            NumeroGestion = Texte(document.Root, "numeroGestion"),
            NumeroAffaire = Texte(document.Root, "numeroAffaire"),
            Denomination = Texte(document.Root, "nomDenoRequisition"),
            TypeProduit = Texte(identifiant, "typeDeProduit"),
            SirenDocument = Texte(identifiant, "siren"),
            CodeGreffe = Texte(identifiant, "codeGreffe"),
            NomRequerant = Texte(livraison, "adresseLigne1"),
            EmailLivraison = Texte(livraison, "adresseEmail"),
            AdresseEntreprise = entreprise.EstVide ? null : entreprise,
            TypesPrivilege =
            [
                .. document.Descendants().Where(e => e.Name.LocalName == "typePrivilege").Select(e => e.Value.Trim())
                    .Where(v => v.Length > 0).Distinct(StringComparer.Ordinal),
            ],
        };
    }

    private static XElement? Premier(XContainer? parent, string nom) => parent?.Descendants().FirstOrDefault(e => e.Name.LocalName == nom);

    private static string? Texte(XContainer? parent, string nom)
    {
        var valeur = Premier(parent, nom)?.Value;
        return string.IsNullOrWhiteSpace(valeur) ? null : valeur.Trim();
    }
}
