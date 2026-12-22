using System.Globalization;
using Microsoft.Data.SqlClient;
using RigV3.Contrats.EcransGeneres;
using RigV3.Serveur.Socle.Greffes;

namespace RigV3.Serveur.Socle.EcransGeneres;

/// <summary>
/// « Changer le juge-commissaire » (PROC_CHM) : les procedures collectives ou un juge
/// a remplacer est en mission, et ce que RIG v2 en dit avant de les traiter. Mode d'emploi : LecteurEcran.cs. Plan « RIG v3 100 %
/// fonctionnel », lot 4, 26/11/2026. AUCUN ECRIVAIN : voir plus bas.
///
/// SOURCE (ancien RIG) : PROC_CHJCM (repertoire PROC_CHM ; le Detail OPE de proc_chm.md fait foi). La recherche est
/// MetierChangementJuge._GetChangementJuges (MetierChangementJuge.cs:183-262) : PROCEDURE_COLLECTIVE INNER JOIN ETRE_JUGE_COMM INNER
/// JOIN CLIENT, ou le juge a remplacer tient la fonction (titulaire : 'JCT','JC' ; suppleant : 'JCS', :190-200), ETJCM_FIN_MISSION =
/// 0 ; « autre juge » facultatif dans l'autre fonction (:203-205) ; ORDER BY PRCLL_NUM_PC ; une ligne par PC (:261-264). RIG v2 exige
/// le juge (_VerifierSaisieCritereRecherche, OPE_RECHERCHE_CHJCM.cs:99-104) : sans lui, la V3 montre la meme recherche pour tout
/// juge titulaire (la fonction par defaut, OPE_CRITERE.cs:68). CLIENT est reprise en rec.Client (REC-013), ses adresses en
/// rec.ClientAdresse.
///
/// CRITERES (IRechercheEcran) : « Juge à remplacer » et « Juge de l'autre fonction » (nom, prenom ou abrege : les combos de juges
/// de RIG v2), « Statut titulaire ou suppléant » (« titulaire » par defaut ; « suppléant »).
/// GROUPES : « Au forfait » / « Hors forfait » (PRCLL_FORFAIT_FACTURE : une PC au forfait echappe aux controles du client et ne se
/// facture jamais, ChangementJugeCommissairePc.cs:201, Ordonnance.cs:136).
/// REGLE D'ETAT (ChangementJugeCommissairePc.UpdateErreursMetier, :191-232 ; une ligne en erreur ne se coche pas,
/// DataGridViewChangementJuge.cs:273-280) :
///   - « Bloquée » (Rejetee) : une erreur de haut niveau -- le juge a remplacer present plusieurs fois dans la PC, PC exterieure,
///     et hors forfait : client pas en compte de PC, en sommeil, bloque ou inactif, pas un client en compte, sans adresse ;
///   - « Changement en attente » (EnAttente) : un changement de juge deja en attente pour le juge a remplacer
///     (ETRE_JUGE_COMM_EN_ATTENTE sans ordonnance signee, :225 ; sans juge choisi : pour tout juge de la PC) ;
///   - « À traiter » (AFaire) sinon.
/// FICHE (IFicheEcran) : « Juges et mandataires » (les juges en mission et les mandataires MDJ, RDC, LQJ, LIQ, MJ en mission,
/// :303-338) et « Contrôles » (les erreurs ci-dessus, au mot pres) ; et les trois etapes de saisie de l'ecran, lues en base (lot 17 du
/// plan « RIG v3 complet », 28/11/2026 -- elles disaient « Non lu ») :
///   - « Paramètres » : les reglages CHJCM_CODE_AFFAIRE et CHJCM_MODE_FACTU (PARAMETRAGE de RIG v2, repris dans soc.Reglage ;
///     ChangementJugeParametres.cs:16-17, affiches par OPE_PARAMETRE_CHJCM.cs:87-97), le mode par le libelle de son bouton
///     (OPE_PARAMETRE_CHJCM.Designer.cs:118-123 : F « Facturer », T « Tarifer ») ;
///   - « Nouveau juge » et « Décision », pour une PC dont un changement de juge est EN ATTENTE (ETRE_JUGE_COMM_EN_ATTENTE sans
///     ordonnance signee) : ce que ce changement a saisi -- le nouveau juge (ETJCMA_ID_JUG_NOUVEAU), la date de l'acte de l'ordonnance
///     (INSTN_DATE_ACTE), sa decision (type, date prevue, juge, nature et deposant GED : DECISION_JUDICIAIRE, ecrite par
///     EcrivainChangementJuge.cs comme PROC_CHJCM._Sauver) ;
///   - sinon, ce que l'ecran de RIG v2 presaisit : aucun nouveau juge (ChangementJugeSaisies.cs:29), la date de l'acte du jour (:73),
///     le type de decision seulement si le code affaire du parametrage n'en permet qu'UN (CODE_AFFAIRE.GetLstCodesTypesDecisionsPossible,
///     TableRef\CODE_AFFAIRE.cs:159-185 et ConstructionRegEx :220-241 ; OPE_DECISION_JUDICIAIRE.cs:156-165) avec la nature et le
///     deposant GED de ce type (:182-190), ni date prevue ni juge de la decision.
///   Les juges sont nommes par leur abrege, comme les listes de RIG v2 et la saisie qu'EcrivainChangementJuge accepte.
///   NON RENDU : « Ordonnances et résumé » -- le rapport de suivi est construit en memoire a la validation (ChangementJugeRapport,
///   archive en Excel hors de la base, PROC_CHJCM._GenererRapport).
///
/// LE GESTE : EcrivainChangementJuge.cs (lot 6 du plan « RIG v3 complet ») -- l'ordonnance du president par PC et le changement en
/// attente.
/// </summary>
// fix-ok: mesure le 28/11/2026 (EcransGeneresBaseCheck, PROC_CHM.gestes blocs 5 et 6 rouges : « Paramètres › Code affaire ... (lue :
// absent) ») -- la fiche ne rendait que « Juges et mandataires » et « Contrôles » : les trois etapes de saisie restaient « Non lu ».
internal sealed class LecteurChangementJuge : IRechercheEcran, IFicheEcran
{
    public string Procedure => "PROC_CHM";

    internal const string AuForfait = "Au forfait", HorsForfait = "Hors forfait";

    internal const string CritereJuge = "Juge à remplacer", CritereStatut = "Statut titulaire ou suppléant", CritereAutre = "Juge de l'autre fonction";

    internal const string SectionOrganes = "Juges et mandataires", SectionControles = "Contrôles";

    internal const string ChampOrganes = "Organes de la PC", ChampErreurs = "Erreurs de RIG v2";

    public IReadOnlyCollection<string> Criteres { get; } = [CritereJuge, CritereStatut, CritereAutre];

    private const string FonctionsTitulaire = "('JCT', 'JC')", FonctionsSuppleant = "('JCS')";

    private const string JugeCherche = "(j.JUG_NOM LIKE {0} OR j.JUG_PRENOM LIKE {0} OR j.JUG_ABREGE LIKE {0})";

    // Une ligne par PC. Le juge a remplacer present plusieurs fois (:195) : un juge de la fonction recherchee, cherche, qui a
    // plusieurs lignes en mission dans la PC (toutes fonctions, la liste JugesCommissaire de :303-317).
    private static string Requete(string fonctions, string juge, string filtres) => $"""
        SELECT TOP (@plafond) p.PRCLL_ID_PRCLL AS Id, p.PRCLL_NUM_PC AS NumPc, p.PRCLL_NOM_AFFAIRE AS Nom, p.PRCLL_EXTERIEUR AS Exterieur,
               p.PRCLL_FORFAIT_FACTURE AS Forfait, c.Type AS TypeClient, c.Statut AS StatutClient, c.EstComptePc,
               (SELECT COUNT(*) FROM rec.ClientAdresse AS ca WHERE ca.IdClient = c.Id) AS AdressesClient,
               {OrganesPc.Juges("p", "JCT", justeNom: false)} AS Jct, {OrganesPc.Juges("p", "JCS", justeNom: false)} AS Jcs,
               CASE WHEN EXISTS (SELECT 1 FROM v2.ETRE_JUGE_COMM AS ej JOIN v2.JUGE AS j ON j.JUG_ID_JUG = ej.ETJCM_ID_JUG
                                 WHERE ej.ETJCM_ID_PRCLL = p.PRCLL_ID_PRCLL AND ej.ETJCM_FIN_MISSION = 0 AND ej.ETJCM_FONCTION_PC IN {fonctions} {juge}
                                   AND (SELECT COUNT(*) FROM v2.ETRE_JUGE_COMM AS e2 WHERE e2.ETJCM_ID_PRCLL = p.PRCLL_ID_PRCLL
                                        AND e2.ETJCM_FIN_MISSION = 0 AND e2.ETJCM_ID_JUG = ej.ETJCM_ID_JUG) > 1) THEN 1 ELSE 0 END AS JugeEnDouble,
               CASE WHEN EXISTS (SELECT 1 FROM v2.ETRE_JUGE_COMM_EN_ATTENTE AS a JOIN v2.ETRE_JUGE_COMM AS ej ON ej.ETJCM_ID_JUG = a.ETJCMA_ID_JUG_A_REMPLACER
                                 JOIN v2.JUGE AS j ON j.JUG_ID_JUG = ej.ETJCM_ID_JUG
                                 WHERE a.ETJCMA_ID_PRCLL = p.PRCLL_ID_PRCLL AND a.ETJCMA_DATE_ORDOSIGN IS NULL AND ej.ETJCM_ID_PRCLL = p.PRCLL_ID_PRCLL
                                   AND ej.ETJCM_FIN_MISSION = 0 AND ej.ETJCM_FONCTION_PC IN {fonctions} {juge}) THEN 1 ELSE 0 END AS EnAttente,
               COUNT(*) OVER () AS Total
        FROM v2.PROCEDURE_COLLECTIVE AS p
        JOIN rec.Client AS c ON c.Id = p.PRCLL_ID_CLIEN
        WHERE EXISTS (SELECT 1 FROM v2.ETRE_JUGE_COMM AS ej JOIN v2.JUGE AS j ON j.JUG_ID_JUG = ej.ETJCM_ID_JUG
                      WHERE ej.ETJCM_ID_PRCLL = p.PRCLL_ID_PRCLL AND ej.ETJCM_FIN_MISSION = 0 AND ej.ETJCM_FONCTION_PC IN {fonctions} {juge})
          {filtres}
        ORDER BY p.PRCLL_NUM_PC, p.PRCLL_ID_PRCLL
        """;

    public Task<LignesLues> LireAsync(SqlConnection baseGreffe, DateTime aujourdhui, int plafond, CancellationToken ct)
        => LectureEcran.LireAsync(baseGreffe, Requete(FonctionsTitulaire, "", ""), Ligne, ct, new SqlParameter("@plafond", plafond));

    /// <summary>Pour l'ecrivain (EcrivainChangementJuge.cs) : la ligne de la PC @id dans la recherche du juge @juge (son id) dans la
    /// fonction titulaire ou suppleante, aux colonnes de la liste (ErreursBloquantes, EnAttente).</summary>
    internal static string RequetePc(bool suppleant)
        => Requete(suppleant ? FonctionsSuppleant : FonctionsTitulaire, "AND j.JUG_ID_JUG = @juge", "AND p.PRCLL_ID_PRCLL = @id")
            .Replace("TOP (@plafond)", "TOP (1)", StringComparison.Ordinal);

    /// <summary>Les fonctions du juge a remplacer (:190-200) : titulaire 'JCT', 'JC' ; suppleant 'JCS'.</summary>
    internal static string Fonctions(bool suppleant) => suppleant ? FonctionsSuppleant : FonctionsTitulaire;

    public Task<LignesLues> ChercherAsync(SqlConnection baseGreffe, RechercheEcran recherche, DateTime aujourdhui, int plafond, CancellationToken ct)
    {
        var suppleant = recherche.Critere(CritereStatut) is { } statut && statut.StartsWith("supp", StringComparison.OrdinalIgnoreCase);
        var parametres = new List<SqlParameter> { new("@plafond", plafond) };
        var juge = "";
        var filtres = new List<string>();
        if (recherche.Critere(CritereJuge) is { } aRemplacer)
        {
            juge = "AND " + string.Format(CultureInfo.InvariantCulture, JugeCherche, "@juge");
            parametres.Add(new SqlParameter("@juge", FormeLigne.Contient(aRemplacer)));
        }
        if (recherche.Critere(CritereAutre) is { } autre)
        {
            // « andAutreJuge » (:203-205), comparaison « égal » : l'autre juge tient l'AUTRE fonction dans la PC.
            filtres.Add($"""
                EXISTS (SELECT 1 FROM v2.ETRE_JUGE_COMM AS ea JOIN v2.JUGE AS j ON j.JUG_ID_JUG = ea.ETJCM_ID_JUG
                        WHERE ea.ETJCM_ID_PRCLL = p.PRCLL_ID_PRCLL AND ea.ETJCM_FIN_MISSION = 0
                          AND ea.ETJCM_FONCTION_PC IN {(suppleant ? FonctionsTitulaire : FonctionsSuppleant)}
                          AND {string.Format(CultureInfo.InvariantCulture, JugeCherche, "@autre")})
                """);
            parametres.Add(new SqlParameter("@autre", FormeLigne.Contient(autre)));
        }
        if (!string.IsNullOrWhiteSpace(recherche.Texte))
        {
            filtres.Add("(p.PRCLL_NUM_PC LIKE @texteNumero OR p.PRCLL_NOM_AFFAIRE LIKE @texteNom)");
            parametres.Add(new SqlParameter("@texteNumero", FormeLigne.Contient(recherche.Texte.Replace(" ", "", StringComparison.Ordinal))));
            parametres.Add(new SqlParameter("@texteNom", FormeLigne.Contient(recherche.Texte)));
        }
        var sql = Requete(suppleant ? FonctionsSuppleant : FonctionsTitulaire, juge, string.Concat(filtres.Select(f => " AND " + f)));
        return LectureEcran.LireAsync(baseGreffe, sql, Ligne, ct, [.. parametres]);
    }

    /// <summary>Les erreurs de haut niveau de UpdateErreursMetier (ChangementJugeCommissairePc.cs:195-221), au mot pres.</summary>
    internal static List<string> ErreursBloquantes(SqlDataReader r)
    {
        var erreurs = new List<string>();
        if (Convert.ToInt32(r["JugeEnDouble"], CultureInfo.InvariantCulture) == 1) erreurs.Add("Le juge à remplacer est présent plusieurs fois dans la PC");
        if (r["Exterieur"] is true) erreurs.Add("La PC est extérieure");
        if (r["Forfait"] is not true)
        {
            if (r["EstComptePc"] is true)
            {
                var statut = FormeLigne.Texte(r, "StatutClient");
                if (statut != "A")
                    erreurs.Add(statut == "S" ? "Le client de la PC est en sommeil" : statut == "B" ? "Le client de la PC est en bloqué" : "Le client de la PC n'est pas actif");
                if (FormeLigne.Texte(r, "TypeClient") != "C") erreurs.Add("Le type du client de la PC n'est pas un client en compte");
                if (Convert.ToInt32(r["AdressesClient"], CultureInfo.InvariantCulture) == 0) erreurs.Add("Le client de la PC n'a pas d'adresse");
            }
            else erreurs.Add("Le client n'est pas un client en compte de PC");
        }
        return erreurs;
    }

    /// <summary>L'erreur de bas niveau (:225), au mot pres.</summary>
    internal const string ErreurEnAttente = "Il y a déjà un changement de juge en attente dans la PC pour le juge à remplacer";

    private static LigneLue Ligne(SqlDataReader r)
    {
        var numero = FormeLigne.Texte(r, "NumPc");
        var id = FormeLigne.Texte(r, "Id");
        var erreurs = ErreursBloquantes(r);
        var enAttente = Convert.ToInt32(r["EnAttente"], CultureInfo.InvariantCulture) == 1;
        var jct = FormeLigne.Texte(r, "Jct");
        var jcs = FormeLigne.Texte(r, "Jcs");
        var precisions = FormeLigne.Joindre(numero.Length > 0 ? $"PC {numero}" : null,
            jct.Length > 0 ? $"titulaire {jct}" : null, jcs.Length > 0 ? $"suppléant {jcs}" : null,
            erreurs.FirstOrDefault() ?? (enAttente ? "changement de juge déjà en attente" : null));
        var nom = FormeLigne.Texte(r, "Nom") is { Length: > 0 } n ? n : $"PC n° {(numero.Length > 0 ? numero : id)}";
        return new LigneLue(nom, precisions, r["Forfait"] is true ? AuForfait : HorsForfait,
                            erreurs.Count > 0 ? "Rejetee" : enAttente ? "EnAttente" : "AFaire", []) { Id = id };
    }

    // Les juges et les mandataires en mission de la PC (requeteSqlJugePc et requeteSqlMandataire, :229-249).
    private const string Organes = """
        SELECT ej.ETJCM_FONCTION_PC AS Fonction, LTRIM(RTRIM(ISNULL(j.JUG_NOM, '') + ' ' + ISNULL(j.JUG_PRENOM, ''))) AS Nom, ej.ETJCM_ID_ETJCM AS Ordre, 1 AS Rang
        FROM v2.ETRE_JUGE_COMM AS ej JOIN v2.JUGE AS j ON j.JUG_ID_JUG = ej.ETJCM_ID_JUG
        WHERE ej.ETJCM_ID_PRCLL = @id AND ej.ETJCM_FIN_MISSION = 0
        UNION ALL
        SELECT g.GRRPC_FONCTION_PC, mp.MNDPC_NOM + ISNULL(' ' + mp.MNDPC_COMPLEMENT_NOM, ''), g.GRRPC_ID_GRRPC, 2
        FROM v2.GERER_PC AS g JOIN v2.MANDATAIRE_PC AS mp ON mp.MNDPC_ID_MNDPC = g.GRRPC_ID_MNDPC
        WHERE g.GRRPC_ID_PRCLL = @id AND g.GRRPC_FONCTION_PC IN ('MDJ', 'RDC', 'LQJ', 'LIQ', 'MJ') AND g.GRRPC_FIN_MISSION = 0
        ORDER BY Rang, Ordre
        """;

    public async Task<FicheEcran?> LireFicheAsync(SqlConnection baseGreffe, string id, DateTime maintenant, CancellationToken ct)
    {
        if (!int.TryParse(id, NumberStyles.None, CultureInfo.InvariantCulture, out var n)) return null;
        string nom;
        var erreurs = new List<string>();
        // La ligne de la PC, lue par la requete de la liste restreinte a elle, pour tout juge-commissaire (titulaire ou suppleant :
        // la ligne ouverte peut venir d'une recherche de suppleant).
        var sql = Requete("('JCT', 'JC', 'JCS')", "", "AND p.PRCLL_ID_PRCLL = @id").Replace("TOP (@plafond)", "TOP (1)");
        await using (var r = await LectureV2.LireAsync(baseGreffe, sql, ct, new SqlParameter("@id", n)))
        {
            if (!await r.ReadAsync(ct)) return null;
            nom = FormeLigne.Texte(r, "Nom") is { Length: > 0 } x ? x : $"PC n° {FormeLigne.Texte(r, "NumPc")}";
            erreurs.AddRange(ErreursBloquantes(r));
            if (Convert.ToInt32(r["EnAttente"], CultureInfo.InvariantCulture) == 1) erreurs.Insert(0, ErreurEnAttente);
        }
        var organes = new List<string[]>();
        await using (var r = await LectureV2.LireAsync(baseGreffe, Organes, ct, new SqlParameter("@id", n)))
            while (await r.ReadAsync(ct)) organes.Add([FormeLigne.Texte(r, "Fonction"), FormeLigne.Texte(r, "Nom")]);
        return new FicheEcran(Procedure, id, nom,
        [
            .. await SaisieAsync(baseGreffe, n, maintenant, ct),
            new SectionFiche(SectionOrganes, [new(ChampOrganes, "") { Colonnes = ["Fonction", "Nom"], Lignes = [.. organes] }]),
            new SectionFiche(SectionControles, [new(ChampErreurs, "")
            {
                Colonnes = ["Erreur"], Lignes = erreurs.Count == 0 ? [["Aucune : la PC peut être traitée."]] : [.. erreurs.Select(e => new[] { e })],
            }]),
        ]);
    }

    // Le changement en attente le plus recent de la PC (sans ordonnance signee) : ce qu'il a saisi (en tete du fichier, FICHE).
    private const string EnAttente = """
        SELECT TOP (1) n.JUG_ABREGE AS Nouveau, i.INSTN_DATE_ACTE, d.DCJDC_TYPE_DECISION, d.DCJDC_DATE_PREVUE, jd.JUG_ABREGE AS JugeDecision, gd.Abrege AS GreffierDecision,
               d.DCJDC_NATURE_DOC_GED, d.DCJDC_NOM_DEPOSANT_GED
        FROM v2.ETRE_JUGE_COMM_EN_ATTENTE AS a
        JOIN v2.JUGE AS n ON n.JUG_ID_JUG = a.ETJCMA_ID_JUG_NOUVEAU
        LEFT JOIN v2.DECISION_JUDICIAIRE AS d ON d.DCJDC_ID_DCJDC = a.ETJCMA_ID_DCJDC
        LEFT JOIN v2.INSTANCE AS i ON i.INSTN_ID_INSTN = d.DCJDC_ID_INSTN
        LEFT JOIN v2.JUGE AS jd ON jd.JUG_ID_JUG = d.DCJDC_ID_JUG
        LEFT JOIN ref.GreffierAssermente AS gd ON gd.Id = d.DCJDC_ID_GRASS
        WHERE a.ETJCMA_ID_PRCLL = @id AND a.ETJCMA_DATE_ORDOSIGN IS NULL
        ORDER BY a.ETJCMA_DATE_CREATION DESC, a.ETJCMA_ID_ETJCMA DESC
        """;

    /// <summary>« Paramètres », « Nouveau juge » et « Décision » de la PC <paramref name="pc"/> (en tete du fichier, FICHE).</summary>
    private static async Task<SectionFiche[]> SaisieAsync(SqlConnection cn, int pc, DateTime maintenant, CancellationToken ct)
    {
        var reglages = new Dictionary<string, string>(StringComparer.Ordinal);
        await using (var r = await LectureV2.LireAsync(cn, "SELECT Code, Valeur FROM soc.Reglage WHERE Code IN (@code, @mode)", ct,
                         new SqlParameter("@code", EcrivainChangementJuge.ParamCodeAffaire), new SqlParameter("@mode", EcrivainChangementJuge.ParamModeFactu)))
            while (await r.ReadAsync(ct)) reglages[FormeLigne.Texte(r, "Code")] = FormeLigne.Texte(r, "Valeur");
        var code = reglages.GetValueOrDefault(EcrivainChangementJuge.ParamCodeAffaire) ?? "";
        var mode = reglages.GetValueOrDefault(EcrivainChangementJuge.ParamModeFactu) ?? "";
        var parametres = new SectionFiche(EcrivainChangementJuge.SectionParametres,
        [
            new(EcrivainChangementJuge.ChampCodeAffaire, code),
            new(EcrivainChangementJuge.ChampModeFacturation, mode switch { "F" => "Facturer", "T" => "Tarifer", _ => mode }),
        ]);
        string nouveau = "", dateActe = FormeLigne.DateFiche(maintenant.Date), type = "", datePrevue = "", juge = "", greffier = "", nature = "", deposant = "";
        var attente = false;
        await using (var r = await LectureV2.LireAsync(cn, EnAttente, ct, new SqlParameter("@id", pc)))
            if (await r.ReadAsync(ct))
            {
                attente = true;
                nouveau = FormeLigne.Texte(r, "Nouveau");
                dateActe = FormeLigne.DateFiche(FormeLigne.DateDe(r, "INSTN_DATE_ACTE"));
                type = FormeLigne.Texte(r, "DCJDC_TYPE_DECISION");
                datePrevue = FormeLigne.DateFiche(FormeLigne.DateDe(r, "DCJDC_DATE_PREVUE"));
                juge = FormeLigne.Texte(r, "JugeDecision");
                greffier = FormeLigne.Texte(r, "GreffierDecision");
                nature = FormeLigne.Texte(r, "DCJDC_NATURE_DOC_GED");
                deposant = FormeLigne.Texte(r, "DCJDC_NOM_DEPOSANT_GED");
            }
        if (!attente && await TypePresaisiAsync(cn, code, ct) is { } presaisi) (type, nature, deposant) = presaisi;
        return
        [
            parametres,
            new SectionFiche(EcrivainChangementJuge.SectionNouveauJuge,
                [new(EcrivainChangementJuge.ChampNouveauJuge, nouveau), new(EcrivainChangementJuge.ChampDateActe, dateActe)]),
            new SectionFiche(EcrivainChangementJuge.SectionDecision,
            [
                new(EcrivainChangementJuge.ChampTypeDecision, type), new(EcrivainChangementJuge.ChampDatePrevue, datePrevue),
                new(EcrivainChangementJuge.ChampJugeDecision, juge), new(EcrivainChangementJuge.ChampGreffierDecision, greffier), new(EcrivainChangementJuge.ChampNatureGed, nature),
                new(EcrivainChangementJuge.ChampDeposantGed, deposant),
            ]),
        ];
    }

    /// <summary>Le type de decision que RIG v2 presaisit pour le code affaire <paramref name="code"/>, avec sa nature et son deposant
    /// GED : le seul type que le code permet (OPE_DECISION_JUDICIAIRE.cs:156-165, :182-190) ; null s'il en permet plusieurs ou aucun,
    /// ou si le code n'existe pas (la V2 ne remplit alors pas la liste).</summary>
    private static async Task<(string Type, string Nature, string Deposant)?> TypePresaisiAsync(SqlConnection cn, string code, CancellationToken ct)
    {
        string oui, non;
        await using (var r = await LectureV2.LireAsync(cn, """
            SELECT R_CODEAFFAIR_TYPE_DECISION_OUI, R_CODEAFFAIR_TYPE_DECISION_NON FROM v2.CODE_AFFAIRE WHERE R_CODEAFFAIR_VALEUR = @code
            """, ct, new SqlParameter("@code", code)))
        {
            if (!await r.ReadAsync(ct)) return null;
            oui = FormeLigne.Texte(r, "R_CODEAFFAIR_TYPE_DECISION_OUI");
            non = FormeLigne.Texte(r, "R_CODEAFFAIR_TYPE_DECISION_NON");
        }
        var permis = TypesDecision(oui);
        var exclus = TypesDecision(non);
        var possibles = new List<(string, string, string)>();
        await using (var r = await LectureV2.LireAsync(cn, """
            SELECT R_TYPEDECISI_VALEUR, R_TYPEDECISI_NATURE_DOC_GED, R_TYPEDECISI_NOM_DEPOSANT_GED FROM v2.TYPE_DECISION
            """, ct))
            while (await r.ReadAsync(ct))
            {
                var valeur = FormeLigne.Texte(r, "R_TYPEDECISI_VALEUR");
                if ((permis is null || permis.IsMatch(valeur)) && (exclus is null || !exclus.IsMatch(valeur)))
                    possibles.Add((valeur, FormeLigne.Texte(r, "R_TYPEDECISI_NATURE_DOC_GED"), FormeLigne.Texte(r, "R_TYPEDECISI_NOM_DEPOSANT_GED")));
            }
        return possibles.Count == 1 ? possibles[0] : null;
    }

    /// <summary>ConstructionRegEx (TableRef\CODE_AFFAIRE.cs:220-241), au caractere pres : les valeurs separees par « ; », chacune
    /// exacte, ou a « * » (remplace par « . » puis suivi de « *$ ») ; sans casse ; null pour une liste vide.</summary>
    internal static System.Text.RegularExpressions.Regex? TypesDecision(string liste)
    {
        var motif = string.Join("|", liste.Split(';').Where(s => s.Trim().Length > 0)
            .Select(s => s.Contains('*', StringComparison.Ordinal) ? "(^" + s.Replace('*', '.') + "*$)" : "(^" + s + "$)"));
        return motif.Length == 0 ? null : new System.Text.RegularExpressions.Regex(motif, System.Text.RegularExpressions.RegexOptions.IgnoreCase);
    }
}
