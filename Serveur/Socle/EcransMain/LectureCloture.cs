// fix-ok: pas un correctif -- lot 11 du plan-f4fb097f (28/11/2026) : la grille lit « Dernier courrier envoyé » (le geste du courrier
// aux débiteurs, EcritureCloture.cs, l'écrit) et partage son filtre AExaminer avec ce geste ; trois retouches d'un même ajout.
// fix-ok: pas un correctif -- lot 22 du plan-f4fb097f (28/11/2026) : l'écart mesuré est l'en-tête « NON REPRIS » d'EcritureCloture.EnrolerAsync
// (huissier de la grille refusé) : la grille lit l'huissier de chaque PC et le répertoire des huissiers, l'onglet relit l'huissier de la
// convocation ; retouches d'un même ajout.
using System.Data;
using System.Globalization;
using Microsoft.Data.SqlClient;
using RigV3.Contrats.EcransMain;
using RigV3.Serveur.Socle.EcransGeneres;
using RigV3.Serveur.Socle.Greffes;

namespace RigV3.Serveur.Socle.EcransMain;

/// <summary>
/// « Clôture » (PROC_CLOT, web/src/ecrans/EcranCloture.tsx) : les procédures collectives dont l'examen de clôture approche,
/// lues dans la base V3 du greffe (pcol.ProcedureCollective, pcol.Evenement, pcol.MandataireDesigne, pcol.Instance ;
/// rcs.Dossier). LECTURE SEULE (LectureV2). Plan « RIG v3 100 % fonctionnel », lot 20, 27/11/2026, marche du lot 17.
///
/// SOURCE (ancien RIG) : D:\RigApplication\Source\RIG\DLL\Processus\PROC_CLOT\PROC_CLOT\1-4-5 Selection PC\OPE_SELECT_PC.cs,
/// LoadDGVProcedures (:414-516) -- la grille « Sélection PC » :
///   - FILTRES (:441-454) : une PC du greffe (PRCLL_EXTERIEUR = 0), pas encore clôturée (PRCLL_CODE_CLOTURE IS NULL), qui a un
///     évènement « 4CLO… » FUTUR (EVNPR_SURVENU = 0, EVNPR_DELAI_EXPIRE = 0) dont la limite ISNULL(DATE_MAXI, DATE_MINI,
///     DATE_FIXE) est ENTRE la date de début et la date de fin, ou AVANT la date de fin sans début ; et AUCUNE instance de clôture
///     (INSTN_CODE_AFFAIRE parmi les réglages CLOT_CODE_AFFAIRE_SO, CLOT_CODE_AFFAIRE, CLOT_CODE_AFFAIRE_AV2006 :
///     ParamCLOT_AllCodeAffaire, PROC_CLOT.cs:45-65 ; un réglage absent n'ajoute aucun code). La V2 exige une date de fin
///     (ultToolRecherche grisé sans elle, :98) ; ici, sans date de fin, aucune borne de date.
///   - ORDRE : PRCLL_NUM_PC (:454).
///   - COLONNES : N° PC et nom de l'affaire (:528-532) ; la limite d'examen = la date maxi, mini ou fixe de l'évènement 4CLO futur
///     de PLUS GRANDE date (:672-676, « prendre la plus grande date si plusieurs EP ») ; « Forfait » = PRCLL_FORFAIT_FACTURE
///     (:686), jamais facturé (OPE_SELECT_PC.cs:2006) ; les liquidateurs en mission (ListeMandatairesPC_PCFiltre("LIQ"),
///     :525-542, :624-626) -- sans liquidateur, la V2 montre la PC, bloquée (« Pas de liquidateur présent… », :534).
///   - Le dossier ouvert par le clic : celui de la PC (PRCLL_ID_DSRCS, fiche rcs.Dossier).
///   - « Dernier courrier envoyé » (:678-682) : la plus grande date des évènements de la PC au code du mode de clôture
///     (ParamCLOT_CodeEvePro, PROC_CLOT.cs:208-247) -- celui du courrier aux débiteurs (CLOT_EVE_PRO_INCITR, :232), le seul mode que
///     l'écran V3 joue (EcritureCloture.cs, lot 11 du plan du parcours complet, 28/11/2026).
///   - « Huissier » (:641-664) : le PREMIER huissier de la PC (INTERVENANT_PC « HUI », son nom de destinataire,
///     IntervenantPC.NomDestinataire) ; et la liste du champ « Huissier si vide dans la liste du haut » de la grille d'enrôlement
///     (:399-407) : les huissiers du répertoire (INTERVENANT_PC_REPER de profession « HUI »), lot 22 du plan du parcours complet.
///     Une base sans ces tables (un banc) n'a ni huissier ni liste.
/// NON LU : chambre, date et heure d'audience, type de classement -- ce sont les choix de l'agent dans la grille d'enrôlement
/// (OPE_SELECT_PC.cs:827, RechercheAudienceCabinet :1398), pas des données de la base ; les dirigeants (ListeDirigeantsPC) ;
/// l'étape « Enrôlement / requête » (OPE_ENROLEMENT_REQUETE, mode 2-3).
/// </summary>
public static class LectureCloture
{
    /// <summary>Au plus autant de procédures (le plafond des écrans faits main).</summary>
    public const int Plafond = RoutesEcransMain.Plafond;

    /// <summary>Les codes d'affaire des instances de clôture (ParamCLOT_AllCodeAffaire, PROC_CLOT.cs:49, :54, :59).</summary>
    internal static readonly LectureReglage CodeAffaireSo = new("CLOT_CODE_AFFAIRE_SO", "", "PROC_CLOT.cs:49");
    internal static readonly LectureReglage CodeAffaire = new("CLOT_CODE_AFFAIRE", "", "PROC_CLOT.cs:54");
    internal static readonly LectureReglage CodeAffaireAv2006 = new("CLOT_CODE_AFFAIRE_AV2006", "", "PROC_CLOT.cs:59");

    /// <summary>La limite d'un évènement : ISNULL(EVNPR_DATE_MAXI, ISNULL(EVNPR_DATE_MINI, EVNPR_DATE_FIXE)) (:447).</summary>
    internal const string Limite = "ISNULL(e.DateMaximale, ISNULL(e.DateMinimale, e.DateFixe))";

    /// <summary>Un évènement 4CLO futur de la PC p (:446).</summary>
    internal const string Evenement4Clo = """
        e.IdProcedure = p.Id AND e.TypeEvenement LIKE '4CLO%' AND e.EstSurvenu = 0 AND e.EstDelaiExpire = 0
        """;

    /// <summary>Une PC de la grille, sans borne de date (:441-454) : du greffe, non clôturée, un 4CLO futur, aucune instance de clôture
    /// (@code1 à @code3) -- aussi le contrôle du courrier aux débiteurs (EcritureCloture.cs) sur les PC cochées.</summary>
    internal static readonly string AExaminer = $"""
        p.EstExterieure = 0 AND p.MotifCloture IS NULL
          AND EXISTS (SELECT 1 FROM pcol.Evenement AS e WHERE {Evenement4Clo})
          AND NOT EXISTS (SELECT 1 FROM pcol.Instance AS i
                          WHERE i.IdProcedure = p.Id AND i.TypeAffaire IN (@code1, @code2, @code3))
        """;

    // « Dernier courrier envoyé » (:678-682) : la plus grande date des évènements de la PC au code du courrier aux débiteurs
    // (@courrier, réglage CLOT_EVE_PRO_INCITR : le seul mode de clôture que l'écran V3 joue, EcritureCloture.cs). « Huissier » :
    // l'expression du premier huissier de la PC (HuissierPc).
    private static string Requete(string huissier) => $"""
        SELECT TOP (@plafond) p.Id AS PRCLL_ID_PRCLL, p.NumeroProcedure AS PRCLL_NUM_PC, p.NomAffaire AS PRCLL_NOM_AFFAIRE, p.EstAuForfait AS PRCLL_FORFAIT_FACTURE, d.NumeroGestion,
               lim.Limite, {OrganesPc.MandatairesEnFonction("p", "'LIQ'")} AS Liquidateurs, {OrganesPc.Juges("p", "JC", false)} AS JugesCommissaires,
               {OrganesPc.Juges("p", "JCT", false)} AS JugesSuppleants, COUNT(*) OVER () AS Total,
               (SELECT MAX(c.DateEvenement) FROM pcol.Evenement AS c
                WHERE c.IdProcedure = p.Id AND c.TypeEvenement = @courrier) AS DernierCourrier,
               {huissier} AS Huissier
        FROM pcol.ProcedureCollective AS p
        CROSS APPLY (SELECT TOP (1) {Limite} AS Limite FROM pcol.Evenement AS e
                     WHERE {Evenement4Clo} ORDER BY e.DateEvenement DESC, e.Id DESC) AS lim
        LEFT JOIN rcs.Dossier AS d ON d.Id = p.IdDossier AND d.Genre = N'Rcs'
        WHERE {AExaminer}
          AND EXISTS (SELECT 1 FROM pcol.Evenement AS e
                      WHERE {Evenement4Clo}
                        AND (@au IS NULL OR (@du IS NULL AND {Limite} < @au) OR (@du IS NOT NULL AND {Limite} BETWEEN @du AND @au)))
        ORDER BY p.NumeroProcedure, p.Id
        """;

    /// <summary>Le code de l'évènement du courrier aux débiteurs (ParamCLOT_CodeEvePro, mode 5 : PROC_CLOT.cs:232).</summary>
    internal static readonly LectureReglage CodeCourrier = new(EcritureCloture.ReglageEvenement, "", "PROC_CLOT.cs:232");

    /// <summary>Les procédures à examiner pour <paramref name="recherche"/>, au plus <paramref name="plafond"/>.</summary>
    public static async Task<AffairesClotureLues> LireAsync(SqlConnection baseGreffe, RechercheCloture recherche, CancellationToken ct,
                                                           int plafond = Plafond)
    {
        // Un réglage absent ou vide n'apporte aucun code : NULL ne vaut jamais un code d'affaire.
        async Task<SqlParameter> Code(string nom, LectureReglage r)
            => new(nom, SqlDbType.VarChar, 40) { Value = await r.LireTexteAsync(baseGreffe, ct) is { Length: > 0 } c ? c.Trim() : DBNull.Value };
        object Jour(DateOnly? d) => d is { } v ? v.ToDateTime(TimeOnly.MinValue) : DBNull.Value;
        var lignes = new List<AffaireClotureLue>();
        var total = 0;
        var colonnes = await ColonnesAsync(baseGreffe, ct, "pcol.IntervenantProcedure", "rcs.IntervenantHabituel", "ref.Civilite");
        await using (var r = await LectureV2.LireAsync(baseGreffe, Requete(HuissierPc(colonnes, "p")), ct,
            new SqlParameter("@plafond", SqlDbType.Int) { Value = plafond },
            new SqlParameter("@du", SqlDbType.DateTime) { Value = Jour(recherche.Du) },
            new SqlParameter("@au", SqlDbType.DateTime) { Value = Jour(recherche.Au) },
            await Code("@code1", CodeAffaireSo), await Code("@code2", CodeAffaire), await Code("@code3", CodeAffaireAv2006),
            await Code("@courrier", CodeCourrier)))
            while (await r.ReadAsync(ct))
            {
                total = Convert.ToInt32(r["Total"], CultureInfo.InvariantCulture);
                lignes.Add(new AffaireClotureLue(Convert.ToInt32(r["PRCLL_ID_PRCLL"], CultureInfo.InvariantCulture),
                    FormeLigne.Texte(r, "PRCLL_NUM_PC").Trim(), FormeLigne.Texte(r, "PRCLL_NOM_AFFAIRE").Trim(),
                    FormeLigne.Texte(r, "NumeroGestion").Trim(), FormeLigne.DateDe(r, "Limite"), r["PRCLL_FORFAIT_FACTURE"] is true,
                    FormeLigne.Texte(r, "Liquidateurs").Trim(), FormeLigne.DateDe(r, "DernierCourrier"), FormeLigne.Texte(r, "Huissier").Trim(),
                    // La colonne « Juges commissaires » de RIG v2 2026.6.6 (OPE_SELECT_PC, colJCT) : les JC en mission, puis les JCT.
                    [.. new[] { "JugesCommissaires", "JugesSuppleants" }.SelectMany(c => FormeLigne.Texte(r, c).Split('/',
                        StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))]));
            }
        var huissiers = new List<HuissierRepertorie>();
        if (RepertoireLisible(colonnes))
            await using (var r = await LectureV2.LireAsync(baseGreffe, $"""
                SELECT h.Id,
                       {NomDestinataire(colonnes, "h.Civilite", "h.Denomination", Colonne(colonnes, "rcs.IntervenantHabituel", "h", "ComplementDenomination"))} AS Nom
                FROM rcs.IntervenantHabituel AS h WHERE h.QualificationProfession = 'HUI' ORDER BY Nom, h.Id
                """, ct))
                while (await r.ReadAsync(ct))
                    huissiers.Add(new HuissierRepertorie(Convert.ToInt32(r["Id"], CultureInfo.InvariantCulture), FormeLigne.Texte(r, "Nom")));
        return new AffairesClotureLues([.. lignes], total, [.. huissiers]);
    }

    // ================================================================ LES HUISSIERS (grille d'enrôlement, lot 22)

    /// <summary>Les colonnes (« table.colonne ») des <paramref name="tables"/> dans la base du greffe : une base de banc n'en porte qu'une
    /// partie, une base de greffe toutes (RIG_DEV).</summary>
    internal static async Task<HashSet<string>> ColonnesAsync(SqlConnection baseGreffe, CancellationToken ct, params string[] tables)
    {
        var colonnes = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var table in tables)
        {
            await using var r = await LectureV2.LireAsync(baseGreffe, "SELECT name FROM sys.columns WHERE object_id = OBJECT_ID(@t)", ct,
                new SqlParameter("@t", table));
            while (await r.ReadAsync(ct)) colonnes.Add($"{table}.{r.GetString(0)}");
        }
        return colonnes;
    }

    /// <summary>La colonne <paramref name="colonne"/> de l'alias <paramref name="alias"/> si <paramref name="table"/> la porte, NULL sinon.</summary>
    internal static string Colonne(HashSet<string> colonnes, string table, string alias, string colonne)
        => colonnes.Contains($"{table}.{colonne}") ? $"{alias}.{colonne}" : "CAST(NULL AS varchar(1))";

    /// <summary>Le répertoire des huissiers se lit : INTERVENANT_PC_REPER porte son identifiant, sa civilité, son nom et sa profession.</summary>
    internal static bool RepertoireLisible(HashSet<string> colonnes)
        => new[] { "Id", "Civilite", "Denomination", "QualificationProfession" }.All(c => colonnes.Contains($"rcs.IntervenantHabituel.{c}"));

    /// <summary>
    /// NomDestinataire d'un intervenant (IntervenantPC.cs:28-45, IntervenantPCReper.cs:48-62) : PM et ND, le nom et son complément ; sinon
    /// l'abrégé d'édition de la civilité (ref.Civilite, à défaut la civilité elle-même), le nom et son complément ; sans blancs autour.
    /// </summary>
    internal static string NomDestinataire(HashSet<string> colonnes, string civilite, string nom, string complement)
    {
        var abrege = colonnes.Contains("ref.Civilite.LibelleAbrege") && colonnes.Contains("ref.Civilite.Code")
            ? $"(SELECT TOP (1) c.LibelleAbrege FROM ref.Civilite AS c WHERE c.Code = {civilite})" : "CAST(NULL AS varchar(5))";
        return $"""
            LTRIM(RTRIM(CASE WHEN {civilite} IN ('PM', 'ND') THEN '' ELSE ISNULL({abrege}, ISNULL({civilite}, '')) + ' ' END
                        + ISNULL({nom}, '') + ' ' + ISNULL({complement}, '')))
            """;
    }

    /// <summary>Le premier huissier de la PC d'alias <paramref name="pc"/> (ProcColl.ListeIntervenantsPCFiltre("HUI").FirstOrDefault(),
    /// OPE_SELECT_PC.cs:644) : son nom de destinataire ; vide sans huissier, ou si la base n'a pas INTERVENANT_PC.</summary>
    internal static string HuissierPc(HashSet<string> colonnes, string pc)
    {
        if (!new[] { "IdProcedure", "Civilite", "Denomination", "FonctionOrgane" }.All(c => colonnes.Contains($"pcol.IntervenantProcedure.{c}")))
            return "CAST('' AS varchar(1))";
        return $"""
            ISNULL((SELECT TOP (1) {NomDestinataire(colonnes, "h.Civilite", "h.Denomination", Colonne(colonnes, "pcol.IntervenantProcedure", "h", "ComplementDenomination"))}
                    FROM pcol.IntervenantProcedure AS h WHERE h.IdProcedure = {pc}.Id AND h.FonctionOrgane = 'HUI'
                    ORDER BY {OrdreHuissiers(colonnes)}), '')
            """;
    }

    /// <summary>L'ordre des huissiers d'une PC (alias h) : leur numéro d'ordre s'il existe, puis leur identifiant.</summary>
    internal static string OrdreHuissiers(HashSet<string> colonnes)
        => colonnes.Contains("pcol.IntervenantProcedure.Ordre") ? "h.Ordre, h.Id" : "h.Id";

    // ================================================================ LES ENRÔLEMENTS (onglet « Enrôlement / requête »)

    /// <summary>Les évènements de convocation des trois modes d'enrôlement (ParamCLOT_AllCodeEvePro, PROC_CLOT.cs:165-203).</summary>
    internal static readonly LectureReglage ConvocationRequete = new("CLOT_EVE_PRO_CONV", "", "PROC_CLOT.cs:172");
    internal static readonly LectureReglage ConvocationLrar = new("CLOT_EVE_PRO_CONVSO_LRAR", "", "PROC_CLOT.cs:178");
    internal static readonly LectureReglage ConvocationHuissier = new("CLOT_EVE_PRO_CONVSO_HUI", "", "PROC_CLOT.cs:183");

    /// <summary>La date de livraison de la clôture (ParamCLOT_DateLivraisonCLOT, PROC_CLOT.cs:257-266) : les instances enrôlées avant elle ne sont pas à convoquer.</summary>
    internal static readonly LectureReglage DateLivraison = new("CLOT_DATE_LIV", "", "PROC_CLOT.cs:259");

    /// <summary>
    /// Le filtre du mode « Convocations à imprimer » (OPE_RESULTATS.cs:546-600, liste lue à sa ligne 588) : une instance SUR REQUÊTE (CLOT_CODE_AFFAIRE
    /// et _AV2006, @code2 et @code3), enrôlée depuis la date de livraison (@liv), sans évènement de convocation (CLOT_EVE_PRO_CONV, @conv1), et NON
    /// JUGÉE ET TERMINÉE : RIG v2 (Instance.cs:1662, JugéeEtTerminée) n'exclut une instance qu'à partir de DEUX décisions hors expertise et hors
    /// avant dire droit (DCJDC_AVANT_DIRE_DROIT = '1'). Une seule décision ne sort pas l'instance de la liste.
    /// </summary>
    internal const string FiltreConvocations = """
          AND i.TypeAffaire IN (@code2, @code3)
          AND i.DateEnrolement >= @liv
          AND NOT EXISTS (SELECT 1 FROM pcol.Evenement AS c WHERE c.IdInstance = i.Id AND c.TypeEvenement IN (@conv1))
          AND (SELECT COUNT(*) FROM pcol.Decision AS dj
               LEFT JOIN pcol.TypeDecision AS td ON td.Code = dj.TypeDecision
               WHERE dj.IdInstance = i.Id AND ISNULL(td.AExpertise, 0) = 0
                 AND ISNULL(dj.AvantDireDroit, '') <> '1') <= 1
        """;

    /// <summary>
    /// La date de livraison lue : absente, pas de borne (1753, le plus petit jour SQL) ; présente mais illisible, une ERREUR (RIG v2 lève à sa lecture).
    /// </summary>
    internal static async Task<(DateTime Date, string? Erreur)> DateLivraisonAsync(SqlConnection baseGreffe, CancellationToken ct)
        => Livraison(await DateLivraison.LireTexteAsync(baseGreffe, ct));

    /// <summary>La date de livraison lue dans le texte de son réglage (vide = pas de borne) ; <c>Erreur</c> si le texte n'est pas une date.</summary>
    internal static (DateTime Date, string? Erreur) Livraison(string texte)
    {
        texte = texte.Trim();
        if (texte.Length == 0) return (new DateTime(1753, 1, 1), null);
        return DateTime.TryParse(texte, CultureInfo.GetCultureInfo("fr-FR"), DateTimeStyles.None, out var date)
            ? (date.Date, null)
            : (DateTime.MinValue, $"Le réglage CLOT_DATE_LIV « {texte} » n'est pas une date : les convocations à imprimer ne peuvent pas être lues.");
    }

    /// <summary>
    /// Les instances de clôture enrôlées : celles des codes d'affaire de clôture (@code1 à @code3, ParamCLOT_AllCodeAffaire), sur une PC,
    /// dont l'enrôlement est entre @du et @au (sans borne : toutes), les plus récentes d'abord. Les colonnes de l'étape « Résultats » de
    /// RIG v2 (OPE_RESULTATS.cs:267-299) : n° de PC et de rôle, acte de saisine (son libellé), premier demandeur, premier défendeur
    /// (« [n] » devant s'il y en a plusieurs, :278), l'audience du premier appel (:284) ; et ce que l'enrôlement sur saisine d'office pose
    /// (EcritureCloture.EnrolerAsync) : le classement et l'heure de l'appel, la dernière convocation survenue de l'instance, le 4CLO survenu
    /// de la PC. La V2 ne liste à cette étape que les enrôlements sur requête ; la V3 y montre les trois codes, pour relire aussi ceux sur
    /// saisine d'office. <paramref name="huissier"/> : l'huissier de la convocation (<see cref="HuissierConvocation"/>).
    /// </summary>
    private static string RequeteEnrolements(string huissier, string filtre) => $"""
        SELECT TOP (@plafond) i.Id AS INSTN_ID_INSTN, i.NumeroRole AS INSTN_NUM_ROLE, i.NumeroRepertoire AS INSTN_NUM_REP_GENERAL, p.Id AS PRCLL_ID_PRCLL, p.NumeroProcedure AS PRCLL_NUM_PC, i.DateEnrolement AS INSTN_DATE_ENROLEMENT,
               ISNULL(ap.Libelle, ISNULL(i.TypeActeProcedure, '')) AS Acte, dem.Designation AS Demandeur,
               CASE WHEN def.Nombre > 1 THEN '[' + CONVERT(varchar(10), def.Nombre) + '] ' ELSE '' END + ISNULL(def.Designation, '') AS Defendeur,
               app.DateAudience, app.Heure, app.Chambre, app.TypeClassement, app.HeureAppel,
               conv.TypeEvenement AS Convocation, conv.DateEvenement AS DateConvocation, {huissier} AS HuissierConvocation,
               (SELECT MAX(e.DateEvenement) FROM pcol.Evenement AS e
                WHERE e.IdProcedure = p.Id AND e.TypeEvenement LIKE '4CLO%' AND e.EstSurvenu = 1) AS ExamenSurvenu,
               COUNT(*) OVER () AS Total
        FROM pcol.Instance AS i
        JOIN pcol.ProcedureCollective AS p ON p.Id = i.IdProcedure
        LEFT JOIN pcol.TypeActeProcedure AS ap ON ap.Code = i.TypeActeProcedure
        OUTER APPLY (SELECT TOP (1) pr.Denomination AS Designation FROM pcol.PartieNommee AS pr
                     WHERE pr.IdInstance = i.Id AND pr.QualitePartie LIKE 'D%' ORDER BY pr.Ordre, pr.Id) AS dem
        OUTER APPLY (SELECT TOP (1) pr.Denomination AS Designation, COUNT(*) OVER () AS Nombre FROM pcol.PartieNommee AS pr
                     WHERE pr.IdInstance = i.Id AND pr.QualitePartie LIKE 'F%' ORDER BY pr.Ordre, pr.Id) AS def
        OUTER APPLY (SELECT TOP (1) a.DateAudience, a.Heure, a.Chambre, aa.TypeClassement, aa.HeureAppel
                     FROM pcol.AppelAffaire AS aa LEFT JOIN pcol.Audience AS a ON a.Id = aa.IdAudience
                     WHERE aa.IdInstance = i.Id ORDER BY aa.NumeroOrdre, aa.Id) AS app
        OUTER APPLY (SELECT TOP (1) e.Id, e.TypeEvenement, e.DateEvenement FROM pcol.Evenement AS e
                     WHERE e.IdInstance = i.Id AND e.EstSurvenu = 1 AND e.TypeEvenement IN (@conv1, @conv2, @conv3)
                     ORDER BY e.DateEvenement DESC, e.Id DESC) AS conv
        WHERE i.TypeAffaire IN (@code1, @code2, @code3)
          AND (@du IS NULL OR i.DateEnrolement >= @du) AND (@au IS NULL OR i.DateEnrolement < DATEADD(day, 1, @au))
          {filtre}
        ORDER BY i.DateEnrolement DESC, i.Id DESC
        """;

    /// <summary>Les instances de clôture enrôlées (<see cref="RequeteEnrolements"/>), au plus <paramref name="plafond"/>.</summary>
    public static Task<EnrolementsClotureLus> EnrolementsAsync(SqlConnection baseGreffe, RechercheCloture recherche, CancellationToken ct,
                                                              int plafond = Plafond)
        => LireAsync(baseGreffe, recherche, ct, plafond, "", new DateTime(1753, 1, 1));

    // fix-ok: ajout, pas un correctif -- lot 25 (plan-0b5d53ce, 04/12/2026) : le mode 3 « Convocations à imprimer » n'existait pas (NON REPRIS
    // de EcritureCloture, modes 2 à 4 confiés au lot 25 ; mesuré par grep : aucune route de convocation dans RoutesCloture) ; la lecture de
    // l'onglet « Enrôlement / requête » est factorisée (LireAsync) pour servir aussi ces convocations.
    /// <summary>
    /// Les instances À IMPRIMER EN CONVOCATION (mode 3 de RIG v2, OPE_RESULTATS.cs:546-600 ; route <see cref="RoutesCloture.ConvocationsAImprimer"/>) :
    /// <see cref="FiltreConvocations"/> sur la lecture de l'onglet. Vide si le réglage CLOT_EVE_PRO_CONV n'est pas posé (aucun évènement à compter).
    /// </summary>
    public static async Task<(EnrolementsClotureLus? Lus, string? Erreur)> ConvocationsAImprimerAsync(SqlConnection baseGreffe, CancellationToken ct,
                                                                                                    int plafond = Plafond)
    {
        if (await ConvocationRequete.LireTexteAsync(baseGreffe, ct) is not { Length: > 0 }) return (new EnrolementsClotureLus([], 0), null);
        var (livraison, erreur) = await DateLivraisonAsync(baseGreffe, ct);
        if (erreur is not null) return (null, erreur);
        return (await LireAsync(baseGreffe, new RechercheCloture(null, null), ct, plafond, FiltreConvocations, livraison), null);
    }

    /// <summary>La lecture commune de l'onglet et des convocations : <paramref name="filtre"/> s'ajoute à la requête (<see cref="RequeteEnrolements"/>).</summary>
    private static async Task<EnrolementsClotureLus> LireAsync(SqlConnection baseGreffe, RechercheCloture recherche, CancellationToken ct, int plafond,
                                                              string filtre, DateTime livraison)
    {
        async Task<SqlParameter> Code(string nom, LectureReglage r)
            => new(nom, SqlDbType.VarChar, 40) { Value = await r.LireTexteAsync(baseGreffe, ct) is { Length: > 0 } c ? c.Trim() : DBNull.Value };
        object Jour(DateOnly? d) => d is { } v ? v.ToDateTime(TimeOnly.MinValue) : DBNull.Value;
        var lignes = new List<EnrolementClotureLu>();
        var total = 0;
        var colonnes = await ColonnesAsync(baseGreffe, ct, "pcol.Evenement", "v2.DEMANDE_EDITION");
        await using var r = await LectureV2.LireAsync(baseGreffe, RequeteEnrolements(HuissierConvocation(colonnes), filtre), ct,
            new SqlParameter("@plafond", SqlDbType.Int) { Value = plafond },
            new SqlParameter("@du", SqlDbType.DateTime) { Value = Jour(recherche.Du) },
            new SqlParameter("@au", SqlDbType.DateTime) { Value = Jour(recherche.Au) },
            await Code("@code1", CodeAffaireSo), await Code("@code2", CodeAffaire), await Code("@code3", CodeAffaireAv2006),
            await Code("@conv1", ConvocationRequete), await Code("@conv2", ConvocationLrar), await Code("@conv3", ConvocationHuissier),
            new SqlParameter("@liv", SqlDbType.DateTime) { Value = livraison });
        while (await r.ReadAsync(ct))
        {
            total = Convert.ToInt32(r["Total"], CultureInfo.InvariantCulture);
            string T(string c) => FormeLigne.Texte(r, c).Trim();
            lignes.Add(new EnrolementClotureLu(Convert.ToInt32(r["INSTN_ID_INSTN"], CultureInfo.InvariantCulture), T("INSTN_NUM_ROLE"),
                T("INSTN_NUM_REP_GENERAL"), Convert.ToInt32(r["PRCLL_ID_PRCLL"], CultureInfo.InvariantCulture), T("PRCLL_NUM_PC"), T("Demandeur"),
                T("Defendeur"), T("Acte"), FormeLigne.DateDe(r, "INSTN_DATE_ENROLEMENT"), FormeLigne.DateDe(r, "DateAudience"), T("Heure"),
                T("Chambre"), T("TypeClassement"), T("HeureAppel"), T("Convocation"), FormeLigne.DateDe(r, "DateConvocation"),
                FormeLigne.DateDe(r, "ExamenSurvenu"), T("HuissierConvocation")));
        }
        return new EnrolementsClotureLus([.. lignes], total);
    }

    /// <summary>L'huissier de la convocation <c>conv</c> : le destinataire « HUI » de la première de ses éditions qui le vise (l'huissier
    /// de la PC, ou celui choisi dans la grille d'enrôlement : EcritureCloture.EnrolerAsync, OPE_SELECT_PC.cs:1926-1962) ; vide sinon, ou
    /// si la base ne porte pas ces colonnes.</summary>
    private static string HuissierConvocation(HashSet<string> colonnes)
        => new[] { "pcol.Evenement.NumeroSource", "v2.DEMANDE_EDITION.DMNED_VALEUR_ID_SOURCE",
                   "v2.DEMANDE_EDITION.DMNED_CODE_ENTITE_DESTINATAIRE", "v2.DEMANDE_EDITION.DMNED_DESIGNATION_DESTINATAIRE" }.All(colonnes.Contains)
            ? """
              (SELECT TOP (1) de.DMNED_DESIGNATION_DESTINATAIRE FROM v2.DEMANDE_EDITION AS de
               JOIN pcol.Evenement AS ev ON ev.NumeroSource = de.DMNED_VALEUR_ID_SOURCE
               WHERE ev.Id = conv.Id AND de.DMNED_CODE_ENTITE_DESTINATAIRE = 'HUI' ORDER BY de.DMNED_ID_DMNED)
              """
            : "CAST('' AS varchar(1))";
}
