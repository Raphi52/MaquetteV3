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
/// juge titulaire (la fonction par defaut, OPE_CRITERE.cs:68). CLIENT est reprise en fac.ClientNomme (REC-013), ses adresses en
/// fac.AdresseDeClient.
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

    private const string JugeCherche = "(j.Patronyme LIKE {0} OR j.Prenom LIKE {0} OR j.Abrege LIKE {0})";

    // Une ligne par PC. Le juge a remplacer present plusieurs fois (:195) : un juge de la fonction recherchee, cherche, qui a
    // plusieurs lignes en mission dans la PC (toutes fonctions, la liste JugesCommissaire de :303-317).
    private static string Requete(string fonctions, string juge, string filtres) => $"""
        SELECT TOP (@plafond) p.Id AS Id, p.NumeroProcedure AS NumPc, p.NomAffaire AS Nom, p.EstExterieure AS Exterieur,
               p.EstAuForfait AS Forfait, c.Type AS TypeClient, c.Statut AS StatutClient, c.EstComptePc,
               (SELECT COUNT(*) FROM fac.AdresseDeClient AS ca WHERE ca.IdClient = c.Id) AS AdressesClient,
               {OrganesPc.Juges("p", "JCT", justeNom: false)} AS Jct, {OrganesPc.Juges("p", "JCS", justeNom: false)} AS Jcs,
               CASE WHEN EXISTS (SELECT 1 FROM pcol.JugeDesigne AS ej JOIN pcol.Juge AS j ON j.Id = ej.IdMagistrat
                                 WHERE ej.IdProcedure = p.Id AND ej.EstMissionTerminee = 0 AND ej.FonctionOrgane IN {fonctions} {juge}
                                   AND (SELECT COUNT(*) FROM pcol.JugeDesigne AS e2 WHERE e2.IdProcedure = p.Id
                                        AND e2.EstMissionTerminee = 0 AND e2.IdMagistrat = ej.IdMagistrat) > 1) THEN 1 ELSE 0 END AS JugeEnDouble,
               CASE WHEN EXISTS (SELECT 1 FROM pcol.ChangementJuge AS a JOIN pcol.JugeDesigne AS ej ON ej.IdMagistrat = a.IdMagistratAncien
                                 JOIN pcol.Juge AS j ON j.Id = ej.IdMagistrat
                                 WHERE a.IdProcedure = p.Id AND a.SigneLe IS NULL AND ej.IdProcedure = p.Id
                                   AND ej.EstMissionTerminee = 0 AND ej.FonctionOrgane IN {fonctions} {juge}) THEN 1 ELSE 0 END AS EnAttente,
               COUNT(*) OVER () AS Total
        FROM pcol.ProcedureCollective AS p
        JOIN fac.ClientNomme AS c ON c.Id = p.IdClient
        WHERE EXISTS (SELECT 1 FROM pcol.JugeDesigne AS ej JOIN pcol.Juge AS j ON j.Id = ej.IdMagistrat
                      WHERE ej.IdProcedure = p.Id AND ej.EstMissionTerminee = 0 AND ej.FonctionOrgane IN {fonctions} {juge})
          {filtres}
        ORDER BY p.NumeroProcedure, p.Id
        """;

    public Task<LignesLues> LireAsync(SqlConnection baseGreffe, DateTime aujourdhui, int plafond, CancellationToken ct)
        => LectureEcran.LireAsync(baseGreffe, Requete(FonctionsTitulaire, "", ""), Ligne, ct, new SqlParameter("@plafond", plafond));

    /// <summary>Pour l'ecrivain (EcrivainChangementJuge.cs) : la ligne de la PC @id dans la recherche du juge @juge (son id) dans la
    /// fonction titulaire ou suppleante, aux colonnes de la liste (ErreursBloquantes, EnAttente).</summary>
    internal static string RequetePc(bool suppleant)
        => Requete(suppleant ? FonctionsSuppleant : FonctionsTitulaire, "AND j.Id = @juge", "AND p.Id = @id")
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
                EXISTS (SELECT 1 FROM pcol.JugeDesigne AS ea JOIN pcol.Juge AS j ON j.Id = ea.IdMagistrat
                        WHERE ea.IdProcedure = p.Id AND ea.EstMissionTerminee = 0
                          AND ea.FonctionOrgane IN {(suppleant ? FonctionsTitulaire : FonctionsSuppleant)}
                          AND {string.Format(CultureInfo.InvariantCulture, JugeCherche, "@autre")})
                """);
            parametres.Add(new SqlParameter("@autre", FormeLigne.Contient(autre)));
        }
        if (!string.IsNullOrWhiteSpace(recherche.Texte))
        {
            filtres.Add("(p.NumeroProcedure LIKE @texteNumero OR p.NomAffaire LIKE @texteNom)");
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
        SELECT ej.FonctionOrgane AS Fonction, LTRIM(RTRIM(ISNULL(j.Patronyme, '') + ' ' + ISNULL(j.Prenom, ''))) AS Nom, ej.Id AS Ordre, 1 AS Rang
        FROM pcol.JugeDesigne AS ej JOIN pcol.Juge AS j ON j.Id = ej.IdMagistrat
        WHERE ej.IdProcedure = @id AND ej.EstMissionTerminee = 0
        UNION ALL
        SELECT g.FonctionOrgane, mp.Denomination + ISNULL(' ' + mp.ComplementDenomination, ''), g.Id, 2
        FROM pcol.MandataireDesigne AS g JOIN pcol.MandataireNomme AS mp ON mp.Id = g.IdMandataireJudiciaire
        WHERE g.IdProcedure = @id AND g.FonctionOrgane IN ('MDJ', 'RDC', 'LQJ', 'LIQ', 'MJ') AND g.EstMissionTerminee = 0
        ORDER BY Rang, Ordre
        """;

    public async Task<FicheEcran?> LireFicheAsync(SqlConnection baseGreffe, string id, DateTime maintenant, CancellationToken ct)
    {
        if (!int.TryParse(id, NumberStyles.None, CultureInfo.InvariantCulture, out var n)) return null;
        string nom;
        var erreurs = new List<string>();
        // La ligne de la PC, lue par la requete de la liste restreinte a elle, pour tout juge-commissaire (titulaire ou suppleant :
        // la ligne ouverte peut venir d'une recherche de suppleant).
        var sql = Requete("('JCT', 'JC', 'JCS')", "", "AND p.Id = @id").Replace("TOP (@plafond)", "TOP (1)");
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
        SELECT TOP (1) n.Abrege AS Nouveau, i.DateActe AS INSTN_DATE_ACTE, d.TypeDecision AS DCJDC_TYPE_DECISION, d.DatePrevue AS DCJDC_DATE_PREVUE, jd.Abrege AS JugeDecision, gd.Abrege AS GreffierDecision,
               d.NaturePiece AS DCJDC_NATURE_DOC_GED, d.NomDeposant AS DCJDC_NOM_DEPOSANT_GED
        FROM pcol.ChangementJuge AS a
        JOIN pcol.Juge AS n ON n.Id = a.IdMagistratNouveau
        LEFT JOIN pcol.Decision AS d ON d.Id = a.IdDecision
        LEFT JOIN pcol.Instance AS i ON i.Id = d.IdInstance
        LEFT JOIN pcol.Juge AS jd ON jd.Id = d.IdJuge
        LEFT JOIN ref.GreffierAssermente AS gd ON gd.Id = d.IdGreffierAssermente
        WHERE a.IdProcedure = @id AND a.SigneLe IS NULL
        ORDER BY a.CreeLe DESC, a.Id DESC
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
            SELECT DecisionsAdmises AS R_CODEAFFAIR_TYPE_DECISION_OUI, DecisionsExclues AS R_CODEAFFAIR_TYPE_DECISION_NON FROM pcol.TypeAffaire WHERE Code = @code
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
            SELECT Code AS R_TYPEDECISI_VALEUR, NaturePiece AS R_TYPEDECISI_NATURE_DOC_GED, NomDeposant AS R_TYPEDECISI_NOM_DEPOSANT_GED FROM pcol.TypeDecision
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
