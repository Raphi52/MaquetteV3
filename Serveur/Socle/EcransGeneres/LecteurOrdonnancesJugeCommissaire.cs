using System.Globalization;
using Microsoft.Data.SqlClient;
using RigV3.Contrats.EcransGeneres;

namespace RigV3.Serveur.Socle.EcransGeneres;

/// <summary>
/// « Ordonnances du juge-commissaire » (PROC_ORDOJC, ecran neuf, lot 3 du plan-2e5c5f29) : les contestations de creance dont l'ordonnance reste
/// a rendre. Mode d'emploi : LecteurEcran.cs ; le geste : EcrivainOrdonnancesJugeCommissaire.cs, dont l'en-tete porte les constats (a), (b), (c)
/// et leurs requetes RIG_DEV.
///
/// LA REGLE « A RENDRE » (constat (a)) : une instance dont le code affaire est de type de role JRJC, nee d'une creance transitoire
/// (INSTN_ID_CRTRA : l'integration d'une contestation, IntegrationCreances.cs:191-236), et qui n'a AUCUNE decision judiciaire. RIG_DEV, instances
/// KCC7 enrolees depuis 2025 : 4 868 avec decision (dont 4 864 avec exactement un chef de demande), 341 sans decision et sans chef -- celles-ci ;
/// une instance JRJC sans transitoire (requete au juge-commissaire : JCREV, JCVTEM...) ne recoit presque jamais son ordonnance par MJUD (20 MJUD
/// depuis 2025) : hors de cette liste. Chaque refus a son jumeau au banc (Apres/PROC_ORDOJC.sql).
/// L'ETAT : « À rendre » (AFaire) quand l'audience du dernier appel (le cabinet du juge-commissaire) est passee ou du jour, ou sans appel ;
/// « Cabinet à venir » (EnCours) quand elle est apres aujourd'hui -- RIG v2 laisse rendre avant (697 des 6 320 MJUD KCC7 depuis 2025) ;
/// « Rendue » (Validee) : l'instance a une decision posee AUJOURD'HUI par une MJUD (dossier 2W de sa demande, constat (b)) -- la serie du jour
/// reste sous les yeux, rien ne s'y coche (un geste ne vise que l'a faire et l'en cours, commun.tsx gesteVaut).
/// LE GROUPE : le ressort que fixe le montant declare (CRTRA_TOTAL_DECLARE) -- 5 000 EUR au plus : dernier ressort ; plus, ou sans montant :
/// premier ressort (constat (c) ; art. R. 721-6 du code de commerce).
/// L'ORDRE : l'etat (a rendre, cabinet a venir, rendue), puis le juge-commissaire du cabinet, le cabinet le plus recent, la PC, le role -- les
/// lignes d'une PC se suivent, et celles d'un juge ; les anciennes contestations restees sans decision passent apres le travail du jour (RIG_DEV :
/// 551 contestations JRJC sans decision, dont 339 enrolees depuis 2025 et 212 avant 2020, 56 de celles-ci sans appel).
/// LA RECHERCHE (« groupées par PC ou par juge-commissaire ») : le texte cherche le role, le creancier, le debiteur et le numero de PC ; le
/// critere « Procédure collective » isole une PC (son numero ou son debiteur), « Juge-commissaire du cabinet » un juge (son abrege ou son nom).
/// Ce sont des filtres de la V3 sur la liste, sans equivalent dans RIG v2 (qui ouvre une instance a la fois) ; la regle « a rendre » reste.
/// LES FILTRES (lot 5 du plan-2e5c5f29, 22/12/2026) : chaque ligne donne a ces deux criteres sa PC et son juge (<see cref="FiltresDe"/>) --
/// leur colonne les offre, sous le champ --, et sa nature d'instance a « Nature » (au filtre seul : les precisions ne la redisent pas). Sans
/// eux, l'ecran prenait tout morceau sans chiffre de la ligne pour une nature : « ISERE DECOUPE », « juge-commissaire ROZAND », « sans
/// cabinet », « créance sans montant déclaré ». RIG_DEV (22/12/2026) : les 538 contestations JRJC sans decision sont toutes « JC : contestation
/// sur état créances » (CEC) -- une nature que toutes les lignes portent ne trie rien, sa colonne ne se montre pas ; l'integration pose
/// JCCREANR « JC : Non réponse à contestation de créance » a un defaut de reponse (ContestationsCreancesV2), et la colonne les separe.
/// </summary>
internal sealed class LecteurOrdonnancesJugeCommissaire : IRechercheEcran
{
    public string Procedure => EcrivainOrdonnancesJugeCommissaire.Code;

    /// <summary>Les criteres du descripteur, au mot pres.</summary>
    internal const string CriterePc = "Procédure collective", CritereJuge = "Juge-commissaire du cabinet";

    public IReadOnlyCollection<string> Criteres { get; } = [CriterePc, CritereJuge];

    internal const string DernierRessort = "Dernier ressort (5 000 € et moins)", PremierRessort = "Premier ressort (plus de 5 000 €)";

    /// <summary>Le taux du dernier ressort (art. R. 721-6 du code de commerce) ; RIG_DEV : 6 300 decisions KCC7 sur 6 300 le suivent.</summary>
    internal const decimal TauxDernierRessort = 5000m;

    /// <summary>
    /// Les instances de la regle (voir l'en-tete), et ce que la ligne en montre. @aujourdhui : le jour (le banc le fixe). La meme regle sert au
    /// geste (EcrivainOrdonnancesJugeCommissaire.HorsDeLaRegleAsync), sur UNE instance.
    /// </summary>
    internal const string Requete = """
        SELECT i.INSTN_ID_INSTN, i.INSTN_NUM_ROLE, i.INSTN_NOM_COURANT, pc.PRCLL_NUM_PC, t.CRTRA_NOM_CR, t.CRTRA_TOTAL_DECLARE,
               COALESCE(NULLIF(LTRIM(RTRIM(t.CRTRA_NOM_DEBITEUR)), ''),
                        (SELECT TOP (1) p.PRT_DESIGNATION FROM v2.PARTIE AS p WHERE p.PRT_ID_INSTN = i.INSTN_ID_INSTN AND p.PRT_QUALIF_PARTIE LIKE 'F%'
                         ORDER BY p.PRT_ID_PRT)) AS Debiteur,
               cab.DateAudience AS Cabinet, COALESCE(NULLIF(LTRIM(RTRIM(j.JUG_ABREGE)), ''), j.JUG_NOM) AS JugeCabinet,
               na.R_NATUREAFFA_LIBELLE_ECRAN AS Nature, rendue.DCJDC_TYPE_DECISION AS TypeRendu
        FROM v2.INSTANCE AS i
        JOIN v2.CODE_AFFAIRE AS ca ON ca.R_CODEAFFAIR_VALEUR = i.INSTN_CODE_AFFAIRE
        JOIN v2.CREANCE_TRANSITOIRE AS t ON t.CRTRA_ID_CRTRA = i.INSTN_ID_CRTRA
        LEFT JOIN v2.NATURE_AFFAIRE AS na ON na.R_NATUREAFFA_VALEUR = i.INSTN_NATURE_AFFAIRE
        LEFT JOIN v2.PROCEDURE_COLLECTIVE AS pc ON pc.PRCLL_ID_PRCLL = i.INSTN_ID_PRCLL
        OUTER APPLY (SELECT TOP (1) a.DateAudience, a.IdJuge FROM pcol.AppelAffaire AS ap JOIN pcol.Audience AS a ON a.Id = ap.IdAudience
                     WHERE ap.IdInstance = i.INSTN_ID_INSTN ORDER BY a.DateAudience DESC, a.Heure DESC, a.Id DESC) AS cab
        LEFT JOIN v2.JUGE AS j ON j.JUG_ID_JUG = cab.IdJuge
        OUTER APPLY (SELECT TOP (1) d.DCJDC_TYPE_DECISION FROM v2.DECISION_JUDICIAIRE AS d
                     JOIN v2.DOSSIER_DEMANDE AS w ON w.DSSDM_CODE_SEQUENCEUR = '2W' AND w.DSSDM_VALEUR_SEQUENCEUR = CONVERT(varchar(20), d.DCJDC_ID_DCJDC)
                     JOIN v2.DEMANDE AS dm ON dm.DMND_ID_DMND = w.DSSDM_ID_DMND
                     WHERE d.DCJDC_ID_INSTN = i.INSTN_ID_INSTN AND dm.DMND_CODE_PROSS = 'MJUD' AND dm.DMND_ETAT_DEMANDE = 'V'
                       AND dm.DMND_DATE_CREATION >= @aujourdhui) AS rendue
        WHERE ca.R_CODEAFFAIR_TYPE_NUM_ROLE = 'JRJC'
          AND (rendue.DCJDC_TYPE_DECISION IS NOT NULL
               OR NOT EXISTS (SELECT 1 FROM v2.DECISION_JUDICIAIRE AS d WHERE d.DCJDC_ID_INSTN = i.INSTN_ID_INSTN))
        """;

    public Task<LignesLues> LireAsync(SqlConnection baseGreffe, DateTime aujourdhui, int plafond, CancellationToken ct)
        => ChercherAsync(baseGreffe, new RechercheEcran(null, new Dictionary<string, string>()), aujourdhui, plafond, ct);

    public async Task<LignesLues> ChercherAsync(SqlConnection baseGreffe, RechercheEcran recherche, DateTime aujourdhui, int plafond, CancellationToken ct)
    {
        var filtres = new List<string>();
        var parametres = new List<SqlParameter> { new("@plafond", plafond), new("@aujourdhui", aujourdhui.Date) };
        if (recherche.Texte?.Trim() is { Length: > 0 } texte)
        {
            filtres.Add("(x.INSTN_NUM_ROLE LIKE @texte OR x.CRTRA_NOM_CR LIKE @texte OR x.INSTN_NOM_COURANT LIKE @texte OR x.Debiteur LIKE @texte OR x.PRCLL_NUM_PC LIKE @texte)");
            parametres.Add(new("@texte", FormeLigne.Contient(texte)));
        }
        if (recherche.Critere(CriterePc) is { } pc)
        {
            filtres.Add("(x.PRCLL_NUM_PC LIKE @pc OR x.Debiteur LIKE @pc)");
            parametres.Add(new("@pc", FormeLigne.Contient(pc)));
        }
        if (recherche.Critere(CritereJuge) is { } juge)
        {
            filtres.Add("x.JugeCabinet LIKE @juge");
            parametres.Add(new("@juge", FormeLigne.Contient(juge)));
        }
        return await LectureEcran.LireAsync(baseGreffe, $"""
            SELECT TOP (@plafond) x.*, COUNT(*) OVER () AS Total FROM ({Requete}) AS x
            {(filtres.Count == 0 ? "" : "WHERE " + string.Join(" AND ", filtres))}
            ORDER BY CASE WHEN x.TypeRendu IS NOT NULL THEN 2 WHEN x.Cabinet >= DATEADD(day, 1, @aujourdhui) THEN 1 ELSE 0 END,
                     CASE WHEN x.JugeCabinet IS NULL THEN 1 ELSE 0 END, x.JugeCabinet, x.Cabinet DESC, x.PRCLL_NUM_PC, x.INSTN_NUM_ROLE
            """, r => Ligne(r, aujourdhui), ct, [.. parametres]);
    }

    private static LigneLue Ligne(SqlDataReader r, DateTime aujourdhui)
    {
        var role = FormeLigne.Texte(r, "INSTN_NUM_ROLE");
        var creancier = FormeLigne.Texte(r, "CRTRA_NOM_CR");
        decimal? montant = r["CRTRA_TOTAL_DECLARE"] is DBNull ? null : Convert.ToDecimal(r["CRTRA_TOTAL_DECLARE"], CultureInfo.InvariantCulture);
        var cabinet = FormeLigne.DateDe(r, "Cabinet");
        var juge = FormeLigne.Texte(r, "JugeCabinet");
        var rendue = FormeLigne.Texte(r, "TypeRendu");
        var pc = FormeLigne.Texte(r, "PRCLL_NUM_PC");
        var debiteur = FormeLigne.Texte(r, "Debiteur").Trim();
        var nature = FormeLigne.Texte(r, "Nature").Trim();
        var etat = rendue.Length > 0 ? "Validee" : cabinet is { } c && c.Date > aujourdhui.Date ? "EnCours" : "AFaire";
        var precisions = FormeLigne.Joindre($"Rôle {role}", pc.Length > 0 ? $"PC {pc}" : null, debiteur,
            montant is null ? "créance sans montant déclaré" : $"{CriteresConsultation.Euros(montant)} déclarés",
            cabinet is null ? "sans cabinet" : $"cabinet du {FormeLigne.Date(cabinet)}", juge.Length > 0 ? $"juge-commissaire {juge}" : null,
            rendue.Length > 0 ? $"{rendue} rendue aujourd'hui" : null);
        return new LigneLue(creancier.Length > 0 ? creancier : FormeLigne.Texte(r, "INSTN_NOM_COURANT"), precisions, GroupeDe(montant), etat, [])
        {
            Id = Convert.ToInt32(r["INSTN_ID_INSTN"], CultureInfo.InvariantCulture).ToString(CultureInfo.InvariantCulture),
            Filtres = FiltresDe(debiteur.Length > 0 ? debiteur : pc, juge.Length > 0 ? juge : cabinet is null ? "sans cabinet" : "", nature),
        };
    }

    /// <summary>
    /// Ce que la ligne donne aux filtres de la barre (LigneLue.Filtres ; LES FILTRES, en-tete) : la PC -- son debiteur, sinon son numero -- dans
    /// <see cref="CriterePc"/>, le juge-commissaire du cabinet -- ou « sans cabinet » -- dans <see cref="CritereJuge"/>, et la nature de
    /// l'instance pour seule « Nature » : le montant et le cabinet ne la sont pas (lot 5 du plan-2e5c5f29 : ils remplissaient « Nature »,
    /// les deux filtres restaient vides). Une valeur vide n'est pas donnee.
    /// </summary>
    internal static IReadOnlyDictionary<string, string> FiltresDe(string pc, string juge, string nature)
        => new[] { (CriterePc, pc), (CritereJuge, juge), (LigneLue.NatureFiltre, nature) }
            .Where(f => f.Item2.Length > 0).ToDictionary(f => f.Item1, f => f.Item2, StringComparer.Ordinal);

    /// <summary>Le ressort que fixe le montant declare (voir l'en-tete, le groupe).</summary>
    internal static string GroupeDe(decimal? montantDeclare) => montantDeclare is { } m && m <= TauxDernierRessort ? DernierRessort : PremierRessort;
}
