using System.Globalization;
using Microsoft.Data.SqlClient;
using RigV3.Contrats.EcransGeneres;
using RigV3.Serveur.Socle.Greffes;
using static RigV3.Serveur.Socle.EcransGeneres.LecteurProceduresCollectives;

namespace RigV3.Serveur.Socle.EcransGeneres;

/// <summary>
/// Les AUTRES CHAMPS DE L'ÉTAPE « Procédure collective » de PROC_MPC (lot 30 du plan-0b5d53ce, 08/12/2026) : ceux que la fiche ne modifiait pas
/// encore, dans v2.PROCEDURE_COLLECTIVE. Les dates de sauvegarde, de rétablissement professionnel et de traitement de sortie de crise sont lues ici
/// et écrites par EcrivainProceduresCollectives (elles recalculent le forfait, l'état et le type de la PC, comme la date d'ouverture).
///
/// SOURCE (ancien RIG) : ETP_PROCEDURE_COLLECTIVE, OPE_PROCEDURE_COLLECTIVE.cs (liens des champs :175-217 ; titres : OPE_PROCEDURE_COLLECTIVE.Designer.cs),
/// sauvée par ProcedureCollective.Sauve. Ce que RIG v2 en fait, et que la V3 refait :
///   - « Nom de l'affaire » (ultTBNomAffaire, MetierObligatoire, Designer:187) : obligatoire ;
///   - « Régime PC ouverture » et « Régime PC courant » (ULT_COMBO_REGIME_PC : table REGIME_PC, Outils.makeSqlStandard, seules les valeurs
///     R_REGIMEPC_UTILISABLE_SAISIE = 1 se choisissent) ; visibles seulement sur une PC ouverte (date de sauvegarde ou d'ouverture, de
///     rétablissement ou de sortie de crise : RefreshVisibleAndAffichage :514-531) ; un régime d'ouverture saisi sur une PC qui n'en avait aucun
///     devient aussi le régime courant si celui-ci reste vide (ultCBRegimePCOuverture_ChangementValeur :672-679) ;
///   - « Catégorie juridique » (ULT_COMBO_CATEGORIE_JURIDIQUE : CATEGORIE_JURIDIQUE, R_CATEGORIEJ_UTILISABLE_SAISIE = 1) ;
///   - « Inscrit au RM » et, s'il l'est, « Département immat. RM » (3 caractères, obligatoire, Designer:311-314), « N° au registre des métiers »
///     (10 caractères) et « RM dépendant » (DESTINATAIRE_INSTITUTIONNEL de type RM, DoChargerDonnees :125-126) ; décoché, les trois se vident
///     (ultChBInscritRM_ChangementValeur :646-653, DoPreparerSauvegarde :1065-1071) ;
///   - « Extérieure » : en lecture seule dès que la PC a un numéro (:243), donc toujours dans PROC_MPC ; la « Juridiction extérieure »
///     (JURIDICTION_EXTERIEURE, obligatoire) ne se saisit que sur une PC extérieure (:470, DoPreparerSauvegarde :1073-1075) ;
///   - « TCS » (PRCLL_TC_SPECIALISE) : visible aux seuls greffes 9999, 9995, 6901, 3801 et 3102 (:539) ;
///   - « Procédure d'insolvabilité » et sa « Modalité » (MODALITE_INSOLVABILITE, obligatoire si la case est cochée) ; décochée, une modalité absente
///     de la liste devient « 1 » (ultProcedureInsolvabilite_ChangementValeur :799-810) ;
///   - « Type de patrimoine EI » (TYPE_PATRIMOINE_EI) : visible sur une entreprise individuelle seulement (ProcedureCollective.IsEI :1461-1466 :
///     dossier RCS d'un inscrit personne physique, ou non-inscrit qui n'est pas une personne morale) ; obligatoire s'il était déjà renseigné (:543-544) ;
///   - « TAE », « Catégorie TAE » (CATEGORIE_TAE, obligatoire si TAE) et « Observations » (obligatoires, et seulement, pour une catégorie
///     R_CATTAE_AVEC_OBSERVATION) : visibles dans un greffe Tribunal des activités économiques (TYPE_GREFFE « TAE ») ou sur une PC déjà TAE ;
///     décocher TAE vide la catégorie et les observations, une catégorie sans observation vide les observations (_RefreshTAE :822-851).
///   « État de la PC » et « Type PC » ne se saisissent pas ici : ProcedureCollective.Sauve les recalcule à chaque sauvegarde (recupEtatPC, recupTypePC ;
///   EcrivainProceduresCollectives.EtatPc, TypePc) ; « Code acte saisine » et « Acte » ne sont visibles que dans le processus XPC (:233-237).
///
/// Une valeur de liste se saisit par son code (sa VALEUR) ; une case par « oui » (cochée) ou vide (décochée). Une saisie absente ne change rien. Tout
/// est contrôlé AVANT toute écriture : un refus met son champ en rouge (section « Procédure ») et n'écrit rien. UNE PRÉVENTION n'a pas ces champs.
/// </summary>
internal static class ChampsPcV2
{
    /// <summary>Les libellés de la section « Procédure » de la fiche, aux titres de RIG v2 (OPE_PROCEDURE_COLLECTIVE.Designer.cs).</summary>
    internal const string ChampSauvegarde = "Date de sauvegarde", ChampRetablissement = "Date de rétablissement professionnel",
                          ChampSortieCrise = "Date de traitement de sortie de crise", ChampNomAffaire = "Nom de l'affaire",
                          ChampRegimeOuverture = "Régime PC ouverture", ChampRegimeCourant = "Régime PC courant", ChampCategorieJuridique = "Catégorie juridique",
                          ChampInscritRm = "Inscrit au RM", ChampDepartementRm = "Département immat. RM", ChampNumRm = "N° au registre des métiers",
                          ChampRmDependant = "RM dépendant", ChampExterieure = "Extérieure", ChampJuridictionExterieure = "Juridiction extérieure",
                          ChampTcs = "TCS", ChampInsolvabilite = "Procédure d'insolvabilité", ChampModalite = "Modalité d'insolvabilité",
                          ChampPatrimoineEi = "Type de patrimoine EI", ChampTae = "TAE", ChampCategorieTae = "Catégorie TAE", ChampObservationTae = "Observations TAE";

    /// <summary>Les trois dates qu'EcrivainProceduresCollectives écrit avec la date d'ouverture (forfait, état, type, juges), comme clés de la fiche.</summary>
    internal static readonly string[] SaisiesDates =
        [GesteEcran.Cle(SectionProcedure, ChampSauvegarde), GesteEcran.Cle(SectionProcedure, ChampRetablissement), GesteEcran.Cle(SectionProcedure, ChampSortieCrise)];

    /// <summary>Les saisies écrites ici, comme clés « Procédure › Libellé » (GesteEcran.Cle). « Extérieure » en fait partie pour être refusée en rouge.</summary>
    internal static readonly string[] Saisies =
    [
        .. new[] { ChampNomAffaire, ChampRegimeOuverture, ChampRegimeCourant, ChampCategorieJuridique, ChampInscritRm, ChampDepartementRm, ChampNumRm,
                   ChampRmDependant, ChampExterieure, ChampJuridictionExterieure, ChampTcs, ChampInsolvabilite, ChampModalite, ChampPatrimoineEi, ChampTae,
                   ChampCategorieTae, ChampObservationTae }.Select(c => GesteEcran.Cle(SectionProcedure, c)),
    ];

    /// <summary>Les greffes où RIG v2 montre la case « TCS » (OPE_PROCEDURE_COLLECTIVE.cs:539).</summary>
    private static readonly string[] GreffesTcs = ["9999", "9995", "6901", "3801", "3102"];

    /// <summary>Les longueurs des colonnes de RIG_DEV (v2.PROCEDURE_COLLECTIVE, lues le 08/12/2026 sur la copie de dev) ; le département et le n° RM
    /// sont aussi bornés par l'écran (MetierMaxLength 3 et 10, Designer:312, :324).</summary>
    private const int LongueurDepartementRm = 3, LongueurNumRm = 10, LongueurObservationTae = 500;

    /// <summary>Les valeurs lues de la PC, et ce qui décide de la visibilité des champs dans RIG v2 (entreprise individuelle, greffe TAE, code du greffe).</summary>
    internal sealed record Lus(string NomAffaire, string? RegimeOuverture, string? RegimeCourant, string? CategorieJuridique, bool InscritRm,
                               string? DepartementRm, string? NumRm, string? RmDependant, bool Exterieur, string? JuridictionExterieure, bool Tcs,
                               bool Insolvabilite, string? Modalite, string? PatrimoineEi, bool Tae, string? CategorieTae, string? ObservationTae,
                               bool EstEi, bool GreffeTae, string? CodeGreffe)
    {
        /// <summary>« TCS » visible (OPE_PROCEDURE_COLLECTIVE.cs:539).</summary>
        public bool TcsVisible => CodeGreffe is { } g && GreffesTcs.Contains(g);

        /// <summary>« TAE » visible (_RefreshTAE :826 : greffe TAE, ou PC déjà TAE).</summary>
        public bool TaeVisible => GreffeTae || Tae;
    }

    /// <summary>Ce qui change : les colonnes et leurs valeurs nouvelles, et l'avant et l'après de chaque champ (la trace du journal).</summary>
    internal sealed record Prevue(Dictionary<string, object?> Colonnes, Dictionary<string, string> Avant, Dictionary<string, string> Apres);

    /// <summary>Les colonnes de la PC lues ici (RIG_DEV : toutes présentes).</summary>
    private const string Select = """
        SELECT p.PRCLL_NOM_AFFAIRE, p.PRCLL_REGIME_PC_OUV, p.PRCLL_REGIME_PC, p.PRCLL_CATEGORIE_JURIDIQUE, p.PRCLL_INSCRIT_REGISTRE_METIER,
               p.PRCLL_DEPARTEMENT_RM, p.PRCLL_NUM_RM, p.PRCLL_RM_DEPENDANT, p.PRCLL_EXTERIEUR, p.PRCLL_JURIDICTION_EXTERIEURE, p.PRCLL_TC_SPECIALISE,
               p.PRCLL_PROCEDURE_INSOLVABILITE, p.PRCLL_MODALITE_INSOLVABILITE, p.PRCLL_TYPE_PATRIMOINE_EI, p.PRCLL_TAE, p.PRCLL_CATEGORIE_TAE,
               p.PRCLL_OBSERVATION_TAE, /*ei*/ AS EstEi, /*greffe*/ AS CodeGreffe, /*type*/ AS TypeGreffe
        FROM v2.PROCEDURE_COLLECTIVE AS p WHERE p.PRCLL_ID_PRCLL = @id
        """;

    /// <summary>Les champs de la PC <paramref name="p"/> (null pour une prévention), lus dans la transaction du geste si <paramref name="tx"/> est donné.
    /// L'entreprise individuelle et le greffe se lisent dans les tables qui existent : sans elles, la PC n'est ni EI ni dans un greffe TAE.</summary>
    internal static async Task<Lus?> LireAsync(SqlConnection cn, SqlTransaction? tx, ProcedureLue p, CancellationToken ct)
    {
        if (!p.Pc) return null;
        // Les tables facultatives (absentes d'une base de banc) : OBJECT_ID et COL_LENGTH, lus d'abord.
        bool inscritPp = false, nonInscrit = false, dossier = false, nonInscritPc = false, greffe = false;
        const string Presence = """
            SELECT CASE WHEN OBJECT_ID(N'v2.INSCRIT_PP') IS NULL THEN 0 ELSE 1 END, CASE WHEN COL_LENGTH('v2.NON_INSCRIT', 'NINSC_PM') IS NULL THEN 0 ELSE 1 END,
                   CASE WHEN COL_LENGTH('v2.PROCEDURE_COLLECTIVE', 'PRCLL_ID_DSRCS') IS NULL THEN 0 ELSE 1 END,
                   CASE WHEN COL_LENGTH('v2.PROCEDURE_COLLECTIVE', 'PRCLL_ID_NINSC') IS NULL THEN 0 ELSE 1 END,
                   CASE WHEN COL_LENGTH('v2.INFO_GREFFE', 'CODE_GREFFE') IS NULL OR COL_LENGTH('v2.CODE_GREFFE', 'R_CODEGREFFE_TYPE_GREFFE') IS NULL THEN 0 ELSE 1 END
            """;
        LectureV2.ExigerLecture(Presence);
        await using (var t = new SqlCommand(Presence, cn, tx))
        await using (var r = await t.ExecuteReaderAsync(ct))
            if (await r.ReadAsync(ct))
                (inscritPp, nonInscrit, dossier, nonInscritPc, greffe) = (r.GetInt32(0) == 1, r.GetInt32(1) == 1, r.GetInt32(2) == 1, r.GetInt32(3) == 1, r.GetInt32(4) == 1);
        var ei = new List<string>();
        if (inscritPp && dossier) ei.Add("EXISTS (SELECT 1 FROM v2.INSCRIT_PP AS pp WHERE pp.INSPP_ID_DSRCS = p.PRCLL_ID_DSRCS)");
        if (nonInscrit && nonInscritPc) ei.Add("EXISTS (SELECT 1 FROM v2.NON_INSCRIT AS ni WHERE ni.NINSC_ID_NINSC = p.PRCLL_ID_NINSC AND ISNULL(ni.NINSC_PM, 0) = 0)");
        var sql = Select
            .Replace("/*ei*/", ei.Count == 0 ? "0" : $"CASE WHEN {string.Join(" OR ", ei)} THEN 1 ELSE 0 END")
            .Replace("/*greffe*/", greffe ? "(SELECT TOP (1) ig.CODE_GREFFE FROM v2.INFO_GREFFE AS ig)" : "CAST(NULL AS varchar(10))")
            .Replace("/*type*/", greffe ? "(SELECT TOP (1) cg.R_CODEGREFFE_TYPE_GREFFE FROM v2.INFO_GREFFE AS ig JOIN v2.CODE_GREFFE AS cg ON cg.R_CODEGREFFE_VALEUR = ig.CODE_GREFFE)"
                                        : "CAST(NULL AS varchar(10))");
        LectureV2.ExigerLecture(sql);
        await using var cmd = new SqlCommand(sql, cn, tx);
        cmd.Parameters.AddWithValue("@id", p.Id);
        await using var l = await cmd.ExecuteReaderAsync(ct);
        if (!await l.ReadAsync(ct)) return null;
        string? T(int i) => l.IsDBNull(i) ? null : Convert.ToString(l.GetValue(i), CultureInfo.InvariantCulture)!.Trim() is { Length: > 0 } s ? s : null;
        bool B(int i) => !l.IsDBNull(i) && Convert.ToBoolean(l.GetValue(i), CultureInfo.InvariantCulture);
        return new Lus(T(0) ?? "", T(1), T(2), T(3), B(4), T(5), T(6), T(7), B(8), T(9), B(10), B(11), T(12), T(13), B(14), T(15), T(16),
                       Convert.ToInt32(l.GetValue(17), CultureInfo.InvariantCulture) == 1, string.Equals(T(19), "TAE", StringComparison.OrdinalIgnoreCase), T(18));
    }

    /// <summary>Les champs de la fiche, à leurs valeurs lues, saisissables quand <paramref name="modifiable"/> (pas de verrou) et que RIG v2 les montre.</summary>
    internal static IEnumerable<ChampFiche> Champs(Lus l, ProcedureLue p, bool modifiable)
    {
        var ouverte = Ouverte(p);
        yield return new(ChampSauvegarde, FormeLigne.DateFiche(p.Sauvegarde)) { Modifiable = modifiable };
        yield return new(ChampRetablissement, FormeLigne.DateFiche(p.RetablissementProfessionnel)) { Modifiable = modifiable };
        yield return new(ChampSortieCrise, FormeLigne.DateFiche(p.SortieDeCrise)) { Modifiable = modifiable };
        yield return new(ChampNomAffaire, l.NomAffaire) { Modifiable = modifiable };
        yield return new(ChampRegimeOuverture, l.RegimeOuverture ?? "") { Modifiable = modifiable && ouverte };
        yield return new(ChampRegimeCourant, l.RegimeCourant ?? "") { Modifiable = modifiable && ouverte };
        yield return new(ChampCategorieJuridique, l.CategorieJuridique ?? "") { Modifiable = modifiable };
        yield return new(ChampInscritRm, FormeLigne.Case(l.InscritRm)) { Modifiable = modifiable };
        yield return new(ChampDepartementRm, l.DepartementRm ?? "") { Modifiable = modifiable };
        yield return new(ChampNumRm, l.NumRm ?? "") { Modifiable = modifiable };
        yield return new(ChampRmDependant, l.RmDependant ?? "") { Modifiable = modifiable };
        yield return new(ChampExterieure, FormeLigne.Case(l.Exterieur));
        yield return new(ChampJuridictionExterieure, l.JuridictionExterieure ?? "") { Modifiable = modifiable && l.Exterieur };
        yield return new(ChampTcs, FormeLigne.Case(l.Tcs)) { Modifiable = modifiable && l.TcsVisible };
        yield return new(ChampInsolvabilite, FormeLigne.Case(l.Insolvabilite)) { Modifiable = modifiable };
        yield return new(ChampModalite, l.Modalite ?? "") { Modifiable = modifiable };
        yield return new(ChampPatrimoineEi, l.PatrimoineEi ?? "") { Modifiable = modifiable && l.EstEi };
        yield return new(ChampTae, FormeLigne.Case(l.Tae)) { Modifiable = modifiable && l.TaeVisible };
        yield return new(ChampCategorieTae, l.CategorieTae ?? "") { Modifiable = modifiable && l.TaeVisible };
        yield return new(ChampObservationTae, l.ObservationTae ?? "") { Modifiable = modifiable && l.TaeVisible };
    }

    /// <summary>Une PC ouverte au sens de RefreshVisibleAndAffichage (:514-531) : une date de sauvegarde ou d'ouverture, de rétablissement ou de sortie
    /// de crise ; sinon les régimes ne s'affichent pas.</summary>
    internal static bool Ouverte(ProcedureLue p)
        => p.Sauvegarde is not null || p.Ouverture is not null || p.RetablissementProfessionnel is not null || p.SortieDeCrise is not null;

    /// <summary>Un refus qui met en rouge le champ « Procédure › Libellé » et son message.</summary>
    private static IssueGeste Rouge(string libelle, string message) => IssueGeste.Refuser(message, [IssueGeste.Champ(SectionProcedure, libelle, message)]);

    /// <summary>
    /// Les champs saisis, contrôlés AVANT toute écriture, sur la PC <paramref name="p"/> à ses dates nouvelles (un régime se saisit sur une PC que la
    /// même saisie ouvre). Null (sans refus) si rien ne change. Une prévention refuse toute saisie de ces champs.
    /// </summary>
    internal static async Task<(Prevue? Prevue, IssueGeste? Refus)> PreparerAsync(GesteEnCours geste, ProcedureLue p, Lus? l, CancellationToken ct)
    {
        string? Saisi(string libelle) => geste.Valeur(SectionProcedure, libelle)?.Trim();
        bool Touche(params string[] libelles) => libelles.Any(x => Saisi(x) is not null);
        if (l is null)
        {
            foreach (var cle in Saisies)
                if (geste.Demande.Valeurs.TryGetValue(cle, out var v) && v.Trim().Length > 0 && cle.Split(" › ", 2) is [_, var libelleSaisi])
                    return (null, Rouge(libelleSaisi, $"« {libelleSaisi} » ne concerne que les procédures collectives, pas {p.EnMots}."));
            return (null, null);
        }

        var colonnes = new Dictionary<string, object?>(StringComparer.Ordinal);
        var avant = new Dictionary<string, string>(StringComparer.Ordinal);
        var apres = new Dictionary<string, string>(StringComparer.Ordinal);
        void Changer(string libelle, string colonne, object? nouvelle, string avantTexte, string apresTexte)
        {
            colonnes[colonne] = nouvelle;
            avant[libelle] = avantTexte;
            apres[libelle] = apresTexte;
        }
        // Une case : « oui » la coche, une saisie vide la décoche, une autre saisie est refusée.
        (bool? Valeur, IssueGeste? Refus) Case(string libelle)
        {
            if (Saisi(libelle) is not { } s) return (null, null);
            if (s.Length > 0 && s != FormeLigne.Case(true)) return (null, Rouge(libelle, $"« {libelle} » : cochez la case, ou laissez-la vide ({s})."));
            return (s.Length > 0, null);
        }

        // « Extérieure » : en lecture seule dès que la PC a un numéro (OPE_PROCEDURE_COLLECTIVE.cs:243).
        var (exterieureSaisie, refusExterieure) = Case(ChampExterieure);
        if (refusExterieure is not null) return (null, refusExterieure);
        if (exterieureSaisie is { } ext && ext != l.Exterieur)
            return (null, Rouge(ChampExterieure, $"« {ChampExterieure} » ne se modifie pas : {p.EnMots} a un numéro, RIG v2 la laisse en lecture seule."));

        // Le nom de l'affaire, obligatoire (MetierObligatoire, Designer:187).
        if (Saisi(ChampNomAffaire) is { } nom)
        {
            if (nom.Length == 0) return (null, Rouge(ChampNomAffaire, $"« {ChampNomAffaire} » est obligatoire : saisissez le nom de l'affaire."));
            if (nom != l.NomAffaire) Changer(ChampNomAffaire, "PRCLL_NOM_AFFAIRE", nom, l.NomAffaire, nom);
        }

        // Les régimes (REGIME_PC), sur une PC ouverte seulement ; le régime d'ouverture d'une PC sans régime devient aussi le régime courant laissé vide.
        var regimeOuv = Saisi(ChampRegimeOuverture);
        var regimeCour = Saisi(ChampRegimeCourant);
        if ((regimeOuv is { Length: > 0 } || regimeCour is { Length: > 0 }) && !Ouverte(p))
            return (null, Rouge(regimeOuv is { Length: > 0 } ? ChampRegimeOuverture : ChampRegimeCourant,
                $"Le régime ne se saisit que sur une PC ouverte (date de sauvegarde, d'ouverture, de rétablissement professionnel ou de sortie de crise) : {p.EnMots} n'en a aucune."));
        var nouvOuv = regimeOuv is null ? l.RegimeOuverture : regimeOuv.Length == 0 ? null : regimeOuv;
        var nouvCour = regimeCour is null ? l.RegimeCourant : regimeCour.Length == 0 ? null : regimeCour;
        if (l.RegimeOuverture is null && l.RegimeCourant is null && nouvOuv is not null && nouvCour is null) nouvCour = nouvOuv;
        foreach (var (libelle, colonne, nouvelle, ancienne) in new[] { (ChampRegimeOuverture, "PRCLL_REGIME_PC_OUV", nouvOuv, l.RegimeOuverture),
                                                                        (ChampRegimeCourant, "PRCLL_REGIME_PC", nouvCour, l.RegimeCourant) })
        {
            if (nouvelle == ancienne) continue;
            if (nouvelle is not null && await RefusListeAsync(geste, "v2.REGIME_PC", "R_REGIMEPC", nouvelle, libelle, "un régime de PC", ct) is { } refus) return (null, refus);
            Changer(libelle, colonne, nouvelle, ancienne ?? "", nouvelle ?? "");
        }

        // La catégorie juridique (CATEGORIE_JURIDIQUE).
        if (Saisi(ChampCategorieJuridique) is { } cat)
        {
            var nouvelle = cat.Length == 0 ? null : cat;
            if (nouvelle != l.CategorieJuridique)
            {
                if (nouvelle is not null && await RefusListeAsync(geste, "v2.CATEGORIE_JURIDIQUE", "R_CATEGORIEJ", nouvelle, ChampCategorieJuridique, "une catégorie juridique", ct) is { } refus)
                    return (null, refus);
                Changer(ChampCategorieJuridique, "PRCLL_CATEGORIE_JURIDIQUE", nouvelle, l.CategorieJuridique ?? "", nouvelle ?? "");
            }
        }

        // Le registre des métiers (si l'agent y touche) : décoché, ses trois champs se vident ; coché, le département est obligatoire.
        var (inscritSaisi, refusRm) = Case(ChampInscritRm);
        if (refusRm is not null) return (null, refusRm);
        var inscrit = inscritSaisi ?? l.InscritRm;
        var dep = Saisi(ChampDepartementRm) is { } d ? (d.Length == 0 ? null : d) : l.DepartementRm;
        var num = Saisi(ChampNumRm) is { } n ? (n.Length == 0 ? null : n) : l.NumRm;
        var dependant = Saisi(ChampRmDependant) is { } rd ? (rd.Length == 0 ? null : rd) : l.RmDependant;
        if (!Touche(ChampInscritRm, ChampDepartementRm, ChampNumRm, ChampRmDependant)) { }
        else if (!inscrit)
        {
            foreach (var (libelle, saisie) in new[] { (ChampDepartementRm, Saisi(ChampDepartementRm)), (ChampNumRm, Saisi(ChampNumRm)), (ChampRmDependant, Saisi(ChampRmDependant)) })
                if (saisie is { Length: > 0 })
                    return (null, Rouge(libelle, $"« {libelle} » ne se saisit que pour une PC inscrite au registre des métiers : cochez « {ChampInscritRm} »."));
            // Décochée par cette saisie : les trois champs se vident (ultChBInscritRM_ChangementValeur, DoPreparerSauvegarde).
            if (l.InscritRm) (dep, num, dependant) = (null, null, null);
        }
        else
        {
            if (dep is null) return (null, Rouge(ChampDepartementRm, $"« {ChampDepartementRm} » est obligatoire pour une PC inscrite au registre des métiers."));
            if (dep.Length > LongueurDepartementRm) return (null, Rouge(ChampDepartementRm, $"« {ChampDepartementRm} » : {LongueurDepartementRm} caractères au plus ({dep})."));
            if (num is { Length: > LongueurNumRm }) return (null, Rouge(ChampNumRm, $"« {ChampNumRm} » : {LongueurNumRm} caractères au plus ({num})."));
            if (dependant is not null && dependant != l.RmDependant)
            {
                await using var r = await geste.LireAsync("SELECT TOP (1) 1 FROM v2.DESTINATAIRE_INSTITUTIONNEL WHERE DTINS_TYPE = 'RM' AND DTINS_CODE = @c", ct, new SqlParameter("@c", dependant));
                if (!await r.ReadAsync(ct))
                    return (null, Rouge(ChampRmDependant, $"« {dependant} » n'est pas un registre des métiers de la base du greffe (DESTINATAIRE_INSTITUTIONNEL de type RM)."));
            }
        }
        if (inscrit != l.InscritRm) Changer(ChampInscritRm, "PRCLL_INSCRIT_REGISTRE_METIER", inscrit, FormeLigne.Case(l.InscritRm), FormeLigne.Case(inscrit));
        if (dep != l.DepartementRm) Changer(ChampDepartementRm, "PRCLL_DEPARTEMENT_RM", dep, l.DepartementRm ?? "", dep ?? "");
        if (num != l.NumRm) Changer(ChampNumRm, "PRCLL_NUM_RM", num, l.NumRm ?? "", num ?? "");
        if (dependant != l.RmDependant) Changer(ChampRmDependant, "PRCLL_RM_DEPENDANT", dependant, l.RmDependant ?? "", dependant ?? "");

        // La juridiction extérieure : sur une PC extérieure seulement, obligatoire (JURIDICTION_EXTERIEURE).
        if (Saisi(ChampJuridictionExterieure) is { } jur)
        {
            if (!l.Exterieur && jur.Length > 0)
                return (null, Rouge(ChampJuridictionExterieure, $"« {ChampJuridictionExterieure} » ne se saisit que sur une PC extérieure : {p.EnMots} ne l'est pas."));
            if (l.Exterieur)
            {
                if (jur.Length == 0) return (null, Rouge(ChampJuridictionExterieure, $"« {ChampJuridictionExterieure} » est obligatoire pour une PC extérieure."));
                if (jur != l.JuridictionExterieure)
                {
                    if (await RefusListeAsync(geste, "v2.JURIDICTION_EXTERIEURE", "R_JURIDICTIO", jur, ChampJuridictionExterieure, "une juridiction extérieure", ct) is { } refus) return (null, refus);
                    Changer(ChampJuridictionExterieure, "PRCLL_JURIDICTION_EXTERIEURE", jur, l.JuridictionExterieure ?? "", jur);
                }
            }
        }

        // TCS : dans les seuls greffes où RIG v2 le montre.
        var (tcs, refusTcs) = Case(ChampTcs);
        if (refusTcs is not null) return (null, refusTcs);
        if (tcs is { } tcsNouveau && tcsNouveau != l.Tcs)
        {
            if (!l.TcsVisible)
                return (null, Rouge(ChampTcs, $"« {ChampTcs} » ne se saisit pas dans ce greffe : RIG v2 ne le montre qu'aux greffes {string.Join(", ", GreffesTcs)}."));
            Changer(ChampTcs, "PRCLL_TC_SPECIALISE", tcsNouveau, FormeLigne.Case(l.Tcs), FormeLigne.Case(tcsNouveau));
        }

        // La procédure d'insolvabilité et sa modalité (MODALITE_INSOLVABILITE), obligatoire si la case est cochée ; décochée, une modalité absente de
        // la liste devient « 1 ».
        var (insolvSaisie, refusInsolv) = Case(ChampInsolvabilite);
        if (refusInsolv is not null) return (null, refusInsolv);
        var insolvable = insolvSaisie ?? l.Insolvabilite;
        var modalite = Saisi(ChampModalite) is { } m ? (m.Length == 0 ? null : m) : l.Modalite;
        if (!Touche(ChampInsolvabilite, ChampModalite)) { }
        else if (insolvable)
        {
            if (modalite is null) return (null, Rouge(ChampModalite, $"« {ChampModalite} » est obligatoire pour une procédure d'insolvabilité."));
            // La valeur de MODALITE_INSOLVABILITE est un tinyint (RIG_DEV, lu le 08/12/2026), PRCLL_MODALITE_INSOLVABILITE un texte : un code qui n'est pas
            // un petit entier n'est pas dans la liste.
            if (modalite != l.Modalite && !byte.TryParse(modalite, NumberStyles.None, CultureInfo.InvariantCulture, out _))
                return (null, Rouge(ChampModalite, $"« {modalite} » n'est pas une modalité d'insolvabilité de la base du greffe (MODALITE_INSOLVABILITE)."));
            if (modalite != l.Modalite && await RefusListeAsync(geste, "v2.MODALITE_INSOLVABILITE", "R_MODALITE", byte.Parse(modalite, CultureInfo.InvariantCulture),
                    ChampModalite, "une modalité d'insolvabilité", ct) is { } refus)
                return (null, refus);
        }
        else
        {
            if (Saisi(ChampModalite) is { Length: > 0 })
                return (null, Rouge(ChampModalite, $"« {ChampModalite} » ne se saisit que pour une procédure d'insolvabilité : cochez « {ChampInsolvabilite} »."));
            if (insolvable != l.Insolvabilite
                && !(byte.TryParse(modalite, NumberStyles.None, CultureInfo.InvariantCulture, out var valeurModalite)
                     && await DansListeAsync(geste, "v2.MODALITE_INSOLVABILITE", "R_MODALITE", valeurModalite, ct)))
                modalite = "1";
        }
        if (insolvable != l.Insolvabilite)
            Changer(ChampInsolvabilite, "PRCLL_PROCEDURE_INSOLVABILITE", insolvable, FormeLigne.Case(l.Insolvabilite), FormeLigne.Case(insolvable));
        if (modalite != l.Modalite) Changer(ChampModalite, "PRCLL_MODALITE_INSOLVABILITE", modalite, l.Modalite ?? "", modalite ?? "");

        // Le type de patrimoine EI (TYPE_PATRIMOINE_EI) : sur une entreprise individuelle ; obligatoire s'il était déjà renseigné.
        if (Saisi(ChampPatrimoineEi) is { } pat)
        {
            var nouvelle = pat.Length == 0 ? null : pat;
            if (nouvelle != l.PatrimoineEi)
            {
                if (!l.EstEi)
                    return (null, Rouge(ChampPatrimoineEi, $"« {ChampPatrimoineEi} » ne se saisit que pour une entreprise individuelle : {p.EnMots} n'en est pas une."));
                if (nouvelle is null)
                    return (null, Rouge(ChampPatrimoineEi, $"« {ChampPatrimoineEi} » est obligatoire : il était renseigné ({l.PatrimoineEi})."));
                if (await RefusListeAsync(geste, "v2.TYPE_PATRIMOINE_EI", "R_TYPEPATEI", nouvelle, ChampPatrimoineEi, "un type de patrimoine EI", ct) is { } refus) return (null, refus);
                Changer(ChampPatrimoineEi, "PRCLL_TYPE_PATRIMOINE_EI", nouvelle, l.PatrimoineEi ?? "", nouvelle);
            }
        }

        // TAE, sa catégorie (CATEGORIE_TAE) et ses observations.
        var (taeSaisi, refusTae) = Case(ChampTae);
        if (refusTae is not null) return (null, refusTae);
        var saisiesTae = new[] { (ChampTae, taeSaisi is not null), (ChampCategorieTae, Saisi(ChampCategorieTae) is { Length: > 0 }),
                                 (ChampObservationTae, Saisi(ChampObservationTae) is { Length: > 0 }) };
        if (!l.TaeVisible && saisiesTae.FirstOrDefault(s => s.Item2 && (s.Item1 != ChampTae || taeSaisi == true)) is { Item2: true } horsTae)
            return (null, Rouge(horsTae.Item1, $"« {horsTae.Item1} » ne se saisit que dans un greffe Tribunal des activités économiques, ou sur une PC déjà TAE."));
        var tae = taeSaisi ?? l.Tae;
        var categorieTae = Saisi(ChampCategorieTae) is { } catTae ? (catTae.Length == 0 ? null : catTae) : l.CategorieTae;
        var observation = Saisi(ChampObservationTae) is { } ob ? (ob.Length == 0 ? null : ob) : l.ObservationTae;
        if (!Touche(ChampTae, ChampCategorieTae, ChampObservationTae)) { }
        else if (!tae)
        {
            if (Saisi(ChampCategorieTae) is { Length: > 0 } || Saisi(ChampObservationTae) is { Length: > 0 })
                return (null, Rouge(Saisi(ChampCategorieTae) is { Length: > 0 } ? ChampCategorieTae : ChampObservationTae,
                    $"La catégorie et les observations TAE ne se saisissent que pour une PC TAE : cochez « {ChampTae} »."));
            // Décochée par cette saisie : la catégorie et les observations se vident (_RefreshTAE :837-841).
            if (l.Tae) (categorieTae, observation) = (null, null);
        }
        else
        {
            if (categorieTae is null) return (null, Rouge(ChampCategorieTae, $"« {ChampCategorieTae} » est obligatoire pour une PC TAE."));
            bool? avecObservation = null;
            await using (var r = await geste.LireAsync("SELECT TOP (1) CAST(ISNULL(R_CATTAE_AVEC_OBSERVATION, 0) AS bit), CAST(ISNULL(R_CATTAE_UTILISABLE_SAISIE, 0) AS bit) FROM v2.CATEGORIE_TAE WHERE R_CATTAE_VALEUR = @c",
                             ct, new SqlParameter("@c", categorieTae)))
                if (await r.ReadAsync(ct))
                {
                    if (categorieTae != l.CategorieTae && !r.GetBoolean(1))
                        return (null, Rouge(ChampCategorieTae, $"« {categorieTae} » n'est plus utilisable en saisie (CATEGORIE_TAE) : choisissez une autre catégorie TAE."));
                    avecObservation = r.GetBoolean(0);
                }
            if (avecObservation is null) return (null, Rouge(ChampCategorieTae, $"« {categorieTae} » n'est pas une catégorie TAE de la base du greffe (CATEGORIE_TAE)."));
            if (avecObservation == true)
            {
                if (observation is null) return (null, Rouge(ChampObservationTae, $"« {ChampObservationTae} » est obligatoire pour la catégorie TAE {categorieTae}."));
                if (observation.Length > LongueurObservationTae)
                    return (null, Rouge(ChampObservationTae, $"« {ChampObservationTae} » : {LongueurObservationTae} caractères au plus ({observation.Length})."));
            }
            else
            {
                if (Saisi(ChampObservationTae) is { Length: > 0 })
                    return (null, Rouge(ChampObservationTae, $"La catégorie TAE {categorieTae} n'a pas d'observations : videz « {ChampObservationTae} »."));
                observation = null;
            }
        }
        if (tae != l.Tae) Changer(ChampTae, "PRCLL_TAE", tae, FormeLigne.Case(l.Tae), FormeLigne.Case(tae));
        if (categorieTae != l.CategorieTae) Changer(ChampCategorieTae, "PRCLL_CATEGORIE_TAE", categorieTae, l.CategorieTae ?? "", categorieTae ?? "");
        if (observation != l.ObservationTae) Changer(ChampObservationTae, "PRCLL_OBSERVATION_TAE", observation, l.ObservationTae ?? "", observation ?? "");

        return colonnes.Count == 0 ? (null, null) : (new Prevue(colonnes, avant, apres), null);
    }

    /// <summary>Une valeur de liste refusée (son champ en rouge) si la table de référence ne la porte pas, ou ne la laisse plus choisir
    /// (« {préfixe}_UTILISABLE_SAISIE » faux : Outils.makeSqlStandard, colonne SAISIE du combo). Null si elle est acceptée.</summary>
    private static async Task<IssueGeste?> RefusListeAsync(GesteEnCours geste, string table, string prefixe, object valeur, string libelle, string nature, CancellationToken ct)
    {
        await using var r = await geste.LireAsync($"SELECT TOP (1) CAST(ISNULL({prefixe}_UTILISABLE_SAISIE, 0) AS bit) FROM {table} WHERE {prefixe}_VALEUR = @v", ct,
            new SqlParameter("@v", valeur));
        if (!await r.ReadAsync(ct)) return Rouge(libelle, $"« {valeur} » n'est pas {nature} de la base du greffe ({table[3..]}).");
        return r.GetBoolean(0) ? null : Rouge(libelle, $"« {valeur} » n'est plus utilisable en saisie ({table[3..]}) : choisissez une autre valeur de la liste.");
    }

    /// <summary>La valeur est-elle dans la liste (ValeurExiste du combo) ?</summary>
    private static async Task<bool> DansListeAsync(GesteEnCours geste, string table, string prefixe, object valeur, CancellationToken ct)
    {
        await using var r = await geste.LireAsync($"SELECT TOP (1) 1 FROM {table} WHERE {prefixe}_VALEUR = @v", ct, new SqlParameter("@v", valeur));
        return await r.ReadAsync(ct);
    }

    /// <summary>Écrit les seules colonnes qui changent (dans la transaction du geste), AVANT la régénération des mots directeurs, qui lisent le nom
    /// de l'affaire.</summary>
    internal static async Task EcrireAsync(GesteEnCours geste, ProcedureLue p, Prevue prevue, CancellationToken ct)
    {
        var paires = prevue.Colonnes.ToList();
        await geste.EcrireAsync($"UPDATE v2.PROCEDURE_COLLECTIVE SET {string.Join(", ", paires.Select((kv, i) => $"{kv.Key} = @v{i}"))} WHERE PRCLL_ID_PRCLL = @id", ct,
            [.. paires.Select((kv, i) => new SqlParameter($"@v{i}", kv.Value ?? DBNull.Value)), new SqlParameter("@id", p.Id)]);
    }
}
