using System.Globalization;
using System.Text.Json.Nodes;
using System.Xml.Linq;
using Microsoft.Data.SqlClient;
using RigV3.Serveur.Socle.EcransGeneres;
using RigV3.Serveur.Socle.EcransMain;

namespace RigV3.Serveur.Socle.AnalyseDepots;

/// <summary>
/// CE QUE DIT LA BASE pour UN flux DEMAT_DCA, assemble en LECTURE SEULE : la ligne v2.DEMAT_DCA (ce que le flux declare, ses fichiers,
/// son JSON INPI DMTDCA_XMLT), sa demande (v2.DEMANDE), le dossier RCS (rec.DossierRcs, rec.Entreprise, v2.INSCRIT_PM, v2.CAPITAL,
/// v2.ACTIVITE), ses dirigeants (v2.DIRIGEANT) et ses exercices (v2.EXERCICE et le dernier depot de chacun, v2.DEPOT_RCS).
///
/// Les requetes reprennent celles qui lisent deja ces tables, sans en inventer :
///   - le flux et sa demande : la jointure de EcrivainComptesAnnuels.DematAsync (EcrivainComptesAnnuels.cs:1055-1070 : v2.DEMANDE JOIN
///     v2.DEMAT_DCA ON DMTDCA_ID_DMND = DMND_ID_DMND), ici par l'identifiant du flux ; l'INPI = DMTDCA_DEPOT_EMETTEUR « INPI »
///     (DematDCA.IsInpi) ; « m.* » plutot qu'une liste : une colonne absente d'une base de greffe plus ancienne est vide (Rangee) ;
///   - le dossier : la requete de LectureDossier.cs (inscrit PM, capital, activite, forme), le dossier par son id, sinon par son numero,
///     sinon le DERNIER de ce SIREN (MetierTypeNumeros « Siren=LAST », EcrivainComptesAnnuels.ParSirenAsync) ;
///   - les dirigeants : les jointures de LectureExtraitKbis.RequeteDirigeants (dirigeants non supprimes, dans l'ordre de RIG v2) ;
///   - les exercices : ceux du geste (EcrivainComptesAnnuels.cs « Les exercices du dossier ») et le dernier depot DCA / DCACO de chacun
///     (EcrivainComptesAnnuels.DernierDepotAsync), HORS le depot fait par ce flux lui-meme (DPTRC_ID_DMTDCA) : un flux deja valide ne se
///     compte pas comme un depot anterieur de son propre exercice ; et HORS les depots dates APRES l'arrivee du flux (DMTDCA_DATE_CREATION,
///     lot 8) : un depot posterieur n'en fait pas un doublon -- c'est l'autre qui le serait. Mesure : flux 89201 de RIG_DEV, bloque a tort
///     en dca-1.1.0 par un depot du 03/12/2026 que seule la copie V3 de dev porte, un mois apres l'arrivee du flux.
/// Toutes passent par LectureV2 (ExigerLecture refuse tout ordre qui ecrit) ; <see cref="Requetes"/> les expose au banc, qui le verifie.
///
/// Le meme enregistrement se lit d'un JSON (dossiers d'essai du banc tests/AnalyseDcaCheck/Dossiers) : proprietes init, sans constructeur.
/// </summary>
public sealed record DossierDca
{
    public required FluxDca Flux { get; init; }
    public FluxInpi Inpi { get; init; } = FluxInpi.Absent("pas de JSON INPI dans le flux (DMTDCA_XMLT vide)");
    public DemandeDca? Demande { get; init; }
    public DossierRcsDca? Dossier { get; init; }
    public IReadOnlyList<DirigeantDca> Dirigeants { get; init; } = [];
    public IReadOnlyList<ExerciceDca> Exercices { get; init; } = [];

    /// <summary>
    /// La date de cloture du depot et d'ou elle vient : DMTDCA_DATE_CLOTURE si la ligne du flux la porte -- RIG v2 ne la pose que pour les
    /// anciens flux XBRL (EdiDematDCA\DematDCADemande.cs:128), jamais pour un flux INPI ou CREFO (FluxGeneriqueDca._CreerInpiDematDca,
    /// :697-730 ; flux 89220 de la copie de dev : colonne vide) --, sinon le JSON INPI (comptesAnnuels.dateCloture, puis
    /// dateFinExerciceComptable) : le meme repli que RIG v2 (PROC_DCA.cs:1687-1688, « if (dateCloture == null) dateCloture =
    /// FluxDca.dateCloture »). Une methode et non une propriete : elle ne se serialise pas avec le dossier.
    /// </summary>
    public (DateTime? Date, Source Source) Cloture()
    {
        if (Flux.DateCloture is { } flux) return (flux.Date, Source.DeChamp(ChampFlux("DMTDCA_DATE_CLOTURE")));
        if (Inpi.Lu && Inpi.DateCloture is { } c) return (c.Date, Source.DeChamp(ChampInpi("annualAccount.content.comptesAnnuels.dateCloture")));
        if (Inpi.Lu && Inpi.DateFin is { } f) return (f.Date, Source.DeChamp(ChampInpi("annualAccount.content.comptesAnnuels.dateFinExerciceComptable")));
        return (null, Source.DeChamp(ChampFlux("DMTDCA_DATE_CLOTURE")));
    }

    /// <summary>Le nom complet d'une colonne du flux, pour une preuve : « v2.DEMAT_DCA.DMTDCA_CODE_IDENTIFIANT (flux 89220) ».</summary>
    public string ChampFlux(string colonne) => $"v2.DEMAT_DCA.{colonne} (flux {Flux.IdFlux})";

    /// <summary>Un champ du JSON INPI du flux, pour une preuve.</summary>
    public string ChampInpi(string chemin) => $"JSON INPI du flux {Flux.IdFlux} (v2.DEMAT_DCA.DMTDCA_XMLT) : {chemin}";

    /// <summary>Un champ du dossier RCS, pour une preuve : « v2.INSCRIT_PM.INSPM_EXPIRATION_PM (dossier 2019B00123) ».</summary>
    public string ChampDossier(string champ) => $"{champ} (dossier {Dossier?.NumeroGestion ?? "introuvable"})";

    // ------------------------------------------------------------------------------------------------------------------------------
    // LA LECTURE EN BASE
    // ------------------------------------------------------------------------------------------------------------------------------

    private const string RequeteFlux = """
        SELECT m.*, d.DMND_ID_DMND, d.DMND_CODE_PROSS, d.DMND_ETAT_DEMANDE, d.DMND_ID_DSRCS, d.DMND_NOM
        FROM v2.DEMAT_DCA AS m LEFT JOIN v2.DEMANDE AS d ON d.DMND_ID_DMND = m.DMTDCA_ID_DMND
        WHERE m.DMTDCA_ID_DMTDCA = @flux
        """;

    private static readonly string RequeteDossier = $"""
        SELECT TOP (1) s.Id, s.NumeroGestion, s.TypeRcs, s.Siren, s.DateImmatriculation, s.DateRadiation,
               {LecteurKbisInterne.Designation} AS NomEntreprise, e.CodeNaf AS NafEntreprise,
               COALESCE(NULLIF(pm.INSPM_FORME_JURIDIQUE_UTI, ''), e.FormeJuridique) AS CodeForme, fj.R_FORMEJURID_LIBELLE_ECRAN AS Forme,
               pm.INSPM_ID_INSPM, pm.INSPM_DENOMINATION_USAGE, pm.INSPM_DENOMINATION_STATUT, pm.INSPM_EXPIRATION_PM, pm.INSPM_ABSENCE_DUREE,
               pm.INSPM_CLOTURE_STATUTAIRE, pm.INSPM_ASSOCIE_UNIQUE, pm.INSPM_DENOMINATION_USAGE_ANC, pm.INSPM_SIGLE, pm.INSPM_NOM_COMMERCIAL, cp.CPTL_MONTANT, cp.CPTL_VARIABLE, mo.R_MONNAIE_LIBELLE_1MAJ AS Monnaie,
               ac.ACTVT_ACTIVITE_DECLAREE, ac.ACTVT_CODE_NAF
        FROM rec.DossierRcs AS s
        LEFT JOIN rec.Entreprise AS e ON e.Id = s.IdEntreprise
        OUTER APPLY (SELECT TOP (1) p.* FROM v2.INSCRIT_PM AS p WHERE p.INSPM_ID_DSRCS = s.Id ORDER BY p.INSPM_ID_INSPM DESC) AS pm
        OUTER APPLY (SELECT TOP (1) c.* FROM v2.CAPITAL AS c WHERE c.CPTL_ID_INSPM = pm.INSPM_ID_INSPM ORDER BY c.CPTL_DATE_EFFET DESC, c.CPTL_ID_CPTL DESC) AS cp
        OUTER APPLY (SELECT TOP (1) t.* FROM v2.ACTIVITE AS t WHERE t.ACTVT_ID_DSRCS = s.Id ORDER BY t.ACTVT_ID_ACTVT) AS ac
        LEFT JOIN v2.MONNAIE AS mo ON mo.R_MONNAIE_VALEUR = cp.CPTL_MONNAIE
        LEFT JOIN v2.FORME_JURIDIQUE_UTI AS fj ON fj.R_FORMEJURID_VALEUR = COALESCE(NULLIF(pm.INSPM_FORME_JURIDIQUE_UTI, ''), e.FormeJuridique)
        WHERE /*critere*/
        ORDER BY s.Id DESC
        """;

    private const string ParId = "s.Id = @cle", ParNumero = "s.NumeroGestion = @cle", ParSiren = "REPLACE(s.Siren, ' ', '') = @cle";

    private const string RequeteDirigeants = """
        SELECT d.DRGNT_ID_DRGNT, d.DRGNT_NUM_ORDRE, fct.R_FONCTIONDI_DEVELOPPE_EDIT AS Fonction, pp.DRGPP_PATRONYME AS Patronyme,
               pp.DRGPP_NOM_USAGE AS NomUsage, pp.DRGPP_PRENOMS_ETAT_CIVIL AS Prenoms, pm.DRGPM_DENOMINATION_USAGE AS Denomination
        FROM v2.DIRIGEANT AS d
        LEFT JOIN v2.DIRIGEANT_PP AS pp ON pp.DRGPP_ID_DRGNT = d.DRGNT_ID_DRGNT
        LEFT JOIN v2.DIRIGEANT_PM AS pm ON pm.DRGPM_ID_DRGNT = d.DRGNT_ID_DRGNT
        LEFT JOIN v2.FONCTION_DIRIGEANT AS fct ON fct.R_FONCTIONDI_VALEUR = d.DRGNT_FONCTION_DIRIGEANT
        WHERE d.DRGNT_ID_DSRCS = @dossier AND d.DRGNT_SUPPRIME = 0
        ORDER BY d.DRGNT_NUM_ORDRE, d.DRGNT_ID_DRGNT
        """;

    private const string RequeteExercices = """
        SELECT e.EXRCC_ID_EXRCC, e.EXRCC_DATE_CLOTURE, CONVERT(bit, ISNULL(e.EXRCC_DEPOSE, 0)) AS Depose, e.EXRCC_TYPE_EXERCICE,
               e.EXRCC_DUREE_EXERCICE, dp.DPTRC_NUM_DEPOT, dp.DPTRC_DATE, dp.Confidentiel, dp.Resultat, dp.Evenement
        FROM v2.EXERCICE AS e
        OUTER APPLY (SELECT TOP (1) p.DPTRC_NUM_DEPOT, p.DPTRC_DATE,
                            CONVERT(bit, ISNULL(p.DPTRC_DIFFUSABILITE_CONFIDENTIELLE, 0)) AS Confidentiel,
                            CONVERT(bit, ISNULL(p.DPTRC_RESULTAT_CONFIDENTIEL, 0)) AS Resultat, ev.EVNRC_CODE_EVENEMENT_RCS AS Evenement
                     FROM v2.DEPOT_RCS AS p
                     JOIN rec.ActionRegistre AS a ON a.IdDepot = p.DPTRC_ID_DPTRC
                     JOIN v2.EVENEMENT_RCS AS ev ON ev.EVNRC_ID_ACTRC = a.Id AND ev.EVNRC_CODE_EVENEMENT_RCS IN ('DCA', 'DCACO')
                     WHERE p.DPTRC_ID_EXRCC = e.EXRCC_ID_EXRCC AND ISNULL(p.DPTRC_ID_DMTDCA, 0) <> @flux
                       AND (@arrivee IS NULL OR p.DPTRC_DATE <= @arrivee)
                     ORDER BY p.DPTRC_DATE DESC, p.DPTRC_ID_DPTRC DESC) AS dp
        WHERE e.EXRCC_ID_DSRCS = @dossier
        ORDER BY e.EXRCC_DATE_CLOTURE, e.EXRCC_ID_EXRCC
        """;

    /// <summary>Les trois tables V3 que lit la requete du dossier et des exercices, et ce qu'elles sont dans une base RIG v2 : leur table
    /// d'origine sous les noms de colonnes que leur donne la recopie (Serveur/Recopie/FichesV3.cs : fiches DOSSIER_RCS et ENTREPRISE de
    /// REC-012, ACTION_RCS de REC-015), seulement les colonnes lues ici.</summary>
    private static readonly (string V3, string RigV2)[] TablesV3 =
    [
        ("rec.DossierRcs AS s", "(SELECT DSSRC_ID_DSRCS AS Id, DSSRC_ID_RPRTR AS IdEntreprise, DSSRC_TYPE_RCS AS TypeRcs, DSSRC_NUM_GESTION AS NumeroGestion, " +
                                "DSSRC_SIREN AS Siren, DSSRC_DATE_IMMAT AS DateImmatriculation, DSSRC_DATE_RADIATION AS DateRadiation FROM dbo.DOSSIER_RCS) AS s"),
        ("rec.Entreprise AS e", "(SELECT ENTRP_ID_RPRTR AS Id, ENTRP_DESIGNATION AS Denomination, ENTRP_PATRONYME AS Patronyme, ENTRP_PRENOM AS Prenom, " +
                                "ENTRP_CODE_NAF AS CodeNaf, ENTRP_FORME_JURIDIQUE_UTI AS FormeJuridique FROM dbo.ENTREPRISE) AS e"),
        ("rec.ActionRegistre AS a", "(SELECT ACTRC_ID_ACTRC AS Id, ACTRC_ID_DPTRC AS IdDepot FROM dbo.ACTION_RCS) AS a"),
    ];

    /// <summary>
    /// La requete <paramref name="requete"/> (ecrite pour une base V3) telle qu'elle part dans le schema <paramref name="schema"/> : pour
    /// une base RIG v2, les tables v2.* sont les dbo.* de meme nom et les tables V3 leurs tables d'origine (<see cref="TablesV3"/>). Leve si
    /// une table V3 reste sans equivalent : une requete ajoutee ici sans sa table d'origine ne part pas dans RIG v2 a moitie traduite.
    /// </summary>
    internal static string Sql(string requete, SchemaDca schema)
    {
        if (schema == SchemaDca.V3) return requete;
        var s = TablesV3.Aggregate(requete, (q, t) => q.Replace(t.V3, t.RigV2, StringComparison.Ordinal)).Replace("v2.", "dbo.", StringComparison.Ordinal);
        return s.Contains("rec.", StringComparison.Ordinal)
            ? throw new InvalidOperationException($"DossierDca : une table V3 (rec.*) n'a pas d'équivalent dans une base RIG v2 (TablesV3) :\n{s}")
            : s;
    }

    private static IEnumerable<string> RequetesV3 =>
        [RequeteFlux, .. new[] { ParId, ParNumero, ParSiren }.Select(c => RequeteDossier.Replace("/*critere*/", c)), RequeteDirigeants, RequeteExercices];

    /// <summary>Toutes les requetes de la lecture, telles qu'elles partent dans les deux schemas : le banc verifie que chacune est une
    /// lecture pure.</summary>
    public static IReadOnlyList<string> Requetes { get; } = [.. RequetesV3, .. RequetesV3.Select(q => Sql(q, SchemaDca.RigV2))];

    /// <summary>
    /// Le flux <paramref name="idFlux"/> de la base du greffe <paramref name="baseGreffe"/> -- une base V3 (rec.* et les tables v2.*), ou,
    /// avec <paramref name="schema"/> = <see cref="SchemaDca.RigV2"/>, une base RIG v2 (tables dbo.*). Null si aucune ligne DEMAT_DCA ne
    /// porte cet identifiant (cadrage : « flux introuvable »). Une erreur SQL remonte telle quelle : le moteur la rend en « analyse
    /// impossible : raison ».
    /// </summary>
    public static async Task<DossierDca?> LireAsync(SqlConnection baseGreffe, int idFlux, CancellationToken ct, SchemaDca schema = SchemaDca.V3)
    {
        Task<List<Rangee>> Lire(string requete, params SqlParameter[] p) => Rangee.ToutesAsync(baseGreffe, Sql(requete, schema), ct, p);
        if ((await Lire(RequeteFlux, new SqlParameter("@flux", idFlux))).FirstOrDefault() is not { } f) return null;
        var flux = FluxDca.De(f);
        var demande = f.N("DMND_ID_DMND") is { } idDemande
            ? new DemandeDca { Id = idDemande, CodeProcessus = f.T("DMND_CODE_PROSS"), Etat = f.T("DMND_ETAT_DEMANDE"), IdDossier = f.N("DMND_ID_DSRCS"), Nom = f.T("DMND_NOM") }
            : null;

        // Le dossier : celui de la demande, sinon le numero du flux, sinon le dernier de son SIREN.
        Rangee? d = null;
        foreach (var (critere, cle) in new (string, object?)[] { (ParId, demande?.IdDossier), (ParNumero, Vide(flux.NumeroGestion)), (ParSiren, Vide(flux.Siren)) })
        {
            if (cle is null) continue;
            d = (await Lire(RequeteDossier.Replace("/*critere*/", critere), new SqlParameter("@cle", cle))).FirstOrDefault();
            if (d is not null) break;
        }
        var dossier = d is null ? null : DossierRcsDca.De(d);
        var dirigeants = new List<DirigeantDca>();
        var exercices = new List<ExerciceDca>();
        if (dossier is not null)
        {
            foreach (var r in await Lire(RequeteDirigeants, new SqlParameter("@dossier", dossier.Id)))
                dirigeants.Add(new DirigeantDca
                {
                    Nom = r.T("Denomination") is { Length: > 0 } pm ? pm : $"{(r.T("NomUsage") is { Length: > 0 } u ? u : r.T("Patronyme"))} {r.T("Prenoms")}".Trim(),
                    Fonction = r.T("Fonction"),
                });
            var arrivee = new SqlParameter("@arrivee", System.Data.SqlDbType.DateTime) { Value = (object?)flux.DateCreation ?? DBNull.Value };
            foreach (var r in await Lire(RequeteExercices, new SqlParameter("@dossier", dossier.Id), new SqlParameter("@flux", idFlux), arrivee))
                exercices.Add(new ExerciceDca
                {
                    Id = r.N("EXRCC_ID_EXRCC") ?? 0, DateCloture = r.D("EXRCC_DATE_CLOTURE")?.Date, Depose = r.B("Depose"), Type = r.T("EXRCC_TYPE_EXERCICE"),
                    DureeMois = r.N("EXRCC_DUREE_EXERCICE"),
                    AutreDepot = r.T("DPTRC_NUM_DEPOT") is { Length: > 0 } num
                        ? new DepotExercice { Numero = num, Date = r.D("DPTRC_DATE"), Confidentiel = r.B("Confidentiel"), ResultatConfidentiel = r.B("Resultat"), Evenement = r.T("Evenement") }
                        : null,
                });
        }
        return new DossierDca { Flux = flux, Inpi = FluxInpi.Lire(f.T("DMTDCA_XMLT")), Demande = demande, Dossier = dossier, Dirigeants = dirigeants, Exercices = exercices };
    }

    private static string? Vide(string? s) => string.IsNullOrWhiteSpace(s) ? null : s.Replace(" ", "", StringComparison.Ordinal);
}

/// <summary>
/// OU <see cref="DossierDca.LireAsync"/> LIT (le reglage de schema). <see cref="V3"/> : la base V3 d'un greffe -- rec.* et les tables de
/// RIG v2 sous le schema v2 --, le cas du serveur. <see cref="RigV2"/> : une base RIG v2 elle-meme (RIG_DEV, tables dbo.*), pour le banc de
/// fiabilite qui mesure le moteur sur des depots que la copie V3 de dev n'a pas (lot 8 du plan-d1e0a60a). Lecture seule dans les deux cas.
/// </summary>
public enum SchemaDca { V3, RigV2 }

/// <summary>Ce que la ligne v2.DEMAT_DCA declare (colonnes DMTDCA_*).</summary>
public sealed record FluxDca
{
    public int IdFlux { get; init; }
    public int? IdDemande { get; init; }
    /// <summary>DMTDCA_ORIGINE : INPI_DCA, CREFO_DCA, CREFO, DEMAT_DCA...</summary>
    public string Origine { get; init; } = "";
    /// <summary>DMTDCA_DEPOT_EMETTEUR : « INPI » pour un flux de l'INPI (DematDCA.IsInpi).</summary>
    public string Emetteur { get; init; } = "";
    /// <summary>DMTDCA_CODE_IDENTIFIANT : le SIREN declare par le flux.</summary>
    public string Siren { get; init; } = "";
    public string NumeroGestion { get; init; } = "";
    /// <summary>DMTDCA_RAISON_SOCIALE (50 caracteres au plus : RIG v2 la tronque, FluxGeneriqueDca.cs:707).</summary>
    public string RaisonSociale { get; init; } = "";
    public string FormeJuridique { get; init; } = "";
    /// <summary>DMTDCA_TYPE_COMPTE : « DCACO » pour des comptes consolides.</summary>
    public string TypeCompte { get; init; } = "";
    public string Millesime { get; init; } = "";
    /// <summary>DMTDCA_EXERCICE_DUREE, en mois.</summary>
    public int? DureeMois { get; init; }
    public DateTime? DateCloture { get; init; }
    public DateTime? DateCreation { get; init; }
    public bool Confidentialite { get; init; }
    public bool ResultatConfidentiel { get; init; }
    public bool PresentationSimplifiee { get; init; }
    public bool DispenseAnnexes { get; init; }
    /// <summary>Les fichiers que la ligne declare (DMTDCA_NOM_FICHIER*), colonne par colonne ; un nom vide n'y est pas.</summary>
    public IReadOnlyList<FichierDeclare> Fichiers { get; init; } = [];

    public bool Inpi => Emetteur.Trim().Equals("INPI", StringComparison.OrdinalIgnoreCase);

    internal static readonly string[] ColonnesFichiers =
        ["DMTDCA_NOM_FICHIER", "DMTDCA_NOM_FICHIER_DECLA_CONFI", "DMTDCA_NOM_FICHIER_RESULTAT_CONFI", "DMTDCA_NOM_FICHIER_PRESENTATION_SIMPLIFIEE",
         "DMTDCA_NOM_FICHIER_RAPPORT_CAC", "DMTDCA_NOM_FICHIER_BORDEREAU_MANDATAIRE"];

    internal static FluxDca De(Rangee f) => new()
    {
        IdFlux = f.N("DMTDCA_ID_DMTDCA") ?? 0, IdDemande = f.N("DMTDCA_ID_DMND"), Origine = f.T("DMTDCA_ORIGINE"), Emetteur = f.T("DMTDCA_DEPOT_EMETTEUR"),
        Siren = f.T("DMTDCA_CODE_IDENTIFIANT"), NumeroGestion = f.T("DMTDCA_NUM_GESTION"), RaisonSociale = f.T("DMTDCA_RAISON_SOCIALE"),
        FormeJuridique = f.T("DMTDCA_FORME_JURIDIQUE"), TypeCompte = f.T("DMTDCA_TYPE_COMPTE"), Millesime = f.T("DMTDCA_EXERCICE_MILLESIME"),
        DureeMois = f.N("DMTDCA_EXERCICE_DUREE"), DateCloture = f.D("DMTDCA_DATE_CLOTURE")?.Date, DateCreation = f.D("DMTDCA_DATE_CREATION"),
        Confidentialite = f.B("DMTDCA_CONFIDENTIALITE"), ResultatConfidentiel = f.B("DMTDCA_RESULTAT_CONFI"),
        PresentationSimplifiee = f.B("DMTDCA_PRESENTATION_SIMPLIFIEE"), DispenseAnnexes = f.B("DMTDCA_DISPENSE_ANNEXE"),
        Fichiers = [.. ColonnesFichiers.Where(c => f.T(c).Length > 0).Select(c => new FichierDeclare(c, f.T(c)))],
    };
}

/// <summary>Un fichier que la ligne v2.DEMAT_DCA declare : sa colonne et son nom.</summary>
public sealed record FichierDeclare(string Colonne, string Nom);

/// <summary>
/// Ce que le JSON INPI du flux declare (DMTDCA_XMLT : l'objet InpiDca.DcaInpi serialise en XML par AmiSerialisation, FluxGeneriqueDca.cs:725,
/// dont « JsonComplet » porte le JSON recu de l'INPI ; RigServiceWeb\InpiDca.Json.cs). <see cref="Lu"/> faux : pas de JSON INPI (flux CREFO,
/// colonne vide) ou illisible, <see cref="Raison"/> dit lequel.
/// </summary>
public sealed record FluxInpi
{
    public bool Lu { get; init; }
    public string? Raison { get; init; }
    public string Siren { get; init; } = "";
    /// <summary>annualAccount.companyName.</summary>
    public string Denomination { get; init; } = "";
    public DateTime? DateCloture { get; init; }
    public DateTime? DateDebut { get; init; }
    public DateTime? DateFin { get; init; }
    /// <summary>comptesAnnuels.niveauConfidentialite : 0 aucune, 1 comptes confidentiels (micro), 2 resultat confidentiel (petite),
    /// 3 presentation simplifiee (moyenne), 4 resultat et rapport du commissaire confidentiels (IADca.eNiveauConfidentialite ;
    /// FluxGeneriqueDca.cs:1368-1460).</summary>
    public int? NiveauConfidentialite { get; init; }
    public bool? BilanConfidentiel { get; init; }
    public bool? ResultatConfidentiel { get; init; }
    public bool? DepotSimplifie { get; init; }
    public int? NbSalaries { get; init; }
    public bool? InterventionCac { get; init; }
    public bool? ComptesConsolides { get; init; }
    public bool? DispenseAnnexes { get; init; }
    public bool? DepotRectificatif { get; init; }
    /// <summary>comptesAnnuels.nouveauDepot : le depot « annule et remplace » un depot de l'exercice. RIG v2 en fait son « redepose »
    /// (FluxGeneriqueDca.cs:989-990) et selectionne alors l'exercice deja depose sans alerte (PROC_DCA.cs:1690-1707).</summary>
    public bool? NouveauDepot { get; init; }
    /// <summary>comptesAnnuels.depotModeExpert, et les cases du mode expert (modeExpert.confidentialityStatement : comptes confidentiels,
    /// confidentialityIncomeStatement : compte de resultat confidentiel, depotSimplifie) : en mode expert, l'INPI n'envoie PAS compteBilan ni
    /// compteResultat -- 22 588 des 22 724 depots DCADEMAT tranches de RIG_DEV depuis 2025 (lot 8) --, les cases sont ici.</summary>
    public bool? ModeExpert { get; init; }
    public bool? ExpertBilanConfidentiel { get; init; }
    public bool? ExpertResultatConfidentiel { get; init; }
    public bool? ExpertDepotSimplifie { get; init; }

    public static FluxInpi Absent(string raison) => new() { Lu = false, Raison = raison };

    /// <summary>Lit DMTDCA_XMLT : le XML de DcaInpi (son JsonComplet s'il est rempli, sinon ses elements), ou un JSON brut.</summary>
    public static FluxInpi Lire(string? xmlt)
    {
        if (string.IsNullOrWhiteSpace(xmlt)) return Absent("pas de JSON INPI dans le flux (DMTDCA_XMLT vide : flux CREFO ou ancien)");
        try
        {
            var texte = xmlt.Trim();
            if (texte.StartsWith('<'))
            {
                var xml = XDocument.Parse(texte);
                var complet = xml.Descendants().FirstOrDefault(e => e.Name.LocalName == "JsonComplet")?.Value;
                if (!string.IsNullOrWhiteSpace(complet) && JsonNode.Parse(complet) is JsonObject j) return DeJson(j);
                return De(chemin => Element(xml.Root, chemin));
            }
            return JsonNode.Parse(texte) is JsonObject json ? DeJson(json) : Absent("DMTDCA_XMLT n'est ni du XML ni un objet JSON");
        }
        catch (Exception ex) when (ex is System.Xml.XmlException or System.Text.Json.JsonException)
        {
            return Absent($"DMTDCA_XMLT illisible : {ex.Message}");
        }
    }

    /// <summary>L'objet du JSON INPI qui porte « annualAccount » (a la racine, ou plus bas).</summary>
    private static FluxInpi DeJson(JsonObject racine)
    {
        JsonNode? Chercher(JsonNode? n)
        {
            if (n is JsonObject o)
            {
                if (o["annualAccount"] is JsonObject) return o;
                foreach (var (_, v) in o) if (Chercher(v) is { } t) return t;
            }
            else if (n is JsonArray a) foreach (var v in a) if (Chercher(v) is { } t) return t;
            return null;
        }
        var porteur = Chercher(racine) ?? racine;
        return De(chemin =>
        {
            JsonNode? n = porteur;
            foreach (var p in chemin.Split('.')) n = n is JsonObject o ? o[p] : null;
            return n is JsonValue v ? (v.TryGetValue<string>(out var s) ? s : v.ToJsonString()) : null;
        });
    }

    private static string? Element(XElement? racine, string chemin)
    {
        var e = racine;
        foreach (var p in chemin.Split('.')) e = e?.Elements().FirstOrDefault(x => x.Name.LocalName == p);
        return e is { HasElements: false } ? e.Value : null;
    }

    private static FluxInpi De(Func<string, string?> lire)
    {
        const string Ca = "annualAccount.content.comptesAnnuels.";
        string T(string c) => lire(c)?.Trim() ?? "";
        bool? B(string c) => lire(c)?.Trim().ToLowerInvariant() switch { "true" or "1" => true, "false" or "0" => false, _ => null };
        int? N(string c) => int.TryParse(lire(c), NumberStyles.Integer, CultureInfo.InvariantCulture, out var n) ? n : null;
        DateTime? D(string c) => Date(lire(c));
        var siren = T("annualAccount.siren");
        if (siren.Length == 0 && T("annualAccount.companyName").Length == 0)
            return Absent("le JSON INPI du flux n'a pas de « annualAccount » (siren, companyName)");
        return new FluxInpi
        {
            Lu = true, Siren = siren, Denomination = T("annualAccount.companyName"),
            DateCloture = D(Ca + "dateCloture"), DateDebut = D(Ca + "dateDebutExerciceComptable"), DateFin = D(Ca + "dateFinExerciceComptable"),
            NiveauConfidentialite = N(Ca + "niveauConfidentialite"), BilanConfidentiel = B(Ca + "compteBilan.confidentiel"),
            ResultatConfidentiel = B(Ca + "compteResultat.confidentiel"), DepotSimplifie = B(Ca + "depotSimplifie"), NbSalaries = N(Ca + "nbSalarie"),
            InterventionCac = B(Ca + "interventionCAC"), ComptesConsolides = B(Ca + "comptesConsolides"), DispenseAnnexes = B(Ca + "dispenseDepotAnnexes"),
            DepotRectificatif = B(Ca + "modeExpert.depotRectificatif"), NouveauDepot = B(Ca + "nouveauDepot"), ModeExpert = B(Ca + "depotModeExpert"),
            ExpertBilanConfidentiel = B(Ca + "modeExpert.confidentialityStatement"), ExpertResultatConfidentiel = B(Ca + "modeExpert.confidentialityIncomeStatement"),
            ExpertDepotSimplifie = B(Ca + "modeExpert.depotSimplifie"),
        };
    }

    /// <summary>Une date du JSON INPI : « 2024-12-31 », « 2024-12-31T00:00:00 », ou « 31/12/2024 ».</summary>
    internal static DateTime? Date(string? s)
    {
        if (string.IsNullOrWhiteSpace(s)) return null;
        s = s.Trim();
        if (DateTime.TryParseExact(s, ["yyyy-MM-dd", "dd/MM/yyyy", "yyyyMMdd"], CultureInfo.InvariantCulture, DateTimeStyles.None, out var d)) return d.Date;
        return DateTime.TryParse(s, CultureInfo.InvariantCulture, DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal, out d) ? d.Date : null;
    }
}

/// <summary>La demande du flux (v2.DEMANDE) : son code processus (DCADEMAT), son etat (Q qualifiee, I interrompue, N reclamee, V validee...).</summary>
public sealed record DemandeDca
{
    public int Id { get; init; }
    public string CodeProcessus { get; init; } = "";
    public string Etat { get; init; } = "";
    public int? IdDossier { get; init; }
    public string Nom { get; init; } = "";
}

/// <summary>Le dossier RCS du flux : identite, forme, duree, cloture statutaire, capital, activite.</summary>
public sealed record DossierRcsDca
{
    public int Id { get; init; }
    public string NumeroGestion { get; init; } = "";
    public string Siren { get; init; } = "";
    public string TypeRcs { get; init; } = "";
    /// <summary>INSPM_DENOMINATION_STATUT (la denomination sociale), sinon la designation (LecteurKbisInterne.Designation).</summary>
    public string Denomination { get; init; } = "";
    /// <summary>INSPM_DENOMINATION_USAGE.</summary>
    public string DenominationUsage { get; init; } = "";
    public string CodeForme { get; init; } = "";
    public string Forme { get; init; } = "";
    public DateTime? DateImmatriculation { get; init; }
    public DateTime? DateRadiation { get; init; }
    /// <summary>INSPM_EXPIRATION_PM : la date de fin de la societe.</summary>
    public DateTime? DateFinSociete { get; init; }
    /// <summary>INSPM_ABSENCE_DUREE.</summary>
    public bool SansDuree { get; init; }
    /// <summary>INSPM_CLOTURE_STATUTAIRE, « jjmm ».</summary>
    public string ClotureStatutaire { get; init; } = "";
    /// <summary>INSPM_ASSOCIE_UNIQUE : la societe n'a qu'un associe (EURL, SASU) ; ses comptes sont approuves par decision de l'associe
    /// unique (C. com. L.223-31, L.227-9), ce que lit le controle mention_associe_unique (QuestionsDca.cs).</summary>
    public bool AssocieUnique { get; init; }
    /// <summary>INSPM_DENOMINATION_USAGE_ANC : l'ancienne denomination (avant un changement inscrit). L'INPI peut encore porter l'ancienne
    /// (flux 66279, 68058, 70142 et 71466 de RIG_DEV, valides par le greffier) : verification_denomination l'accepte.</summary>
    public string DenominationAncienne { get; init; } = "";
    /// <summary>INSPM_SIGLE et INSPM_NOM_COMMERCIAL (comme LectureDossier.cs) : d'autres noms sous lesquels la societe se declare.</summary>
    public string Sigle { get; init; } = "";
    public string NomCommercial { get; init; } = "";
    public decimal? Capital { get; init; }
    public bool CapitalVariable { get; init; }
    public string Monnaie { get; init; } = "";
    /// <summary>ACTVT_ACTIVITE_DECLAREE (la premiere activite du dossier, comme LectureDossier.cs).</summary>
    public string Activite { get; init; } = "";
    /// <summary>ACTVT_CODE_NAF, sinon rec.Entreprise.CodeNaf.</summary>
    public string CodeNaf { get; init; } = "";

    internal static DossierRcsDca De(Rangee d) => new()
    {
        Id = d.N("Id") ?? 0, NumeroGestion = d.T("NumeroGestion"), Siren = d.T("Siren").Replace(" ", "", StringComparison.Ordinal), TypeRcs = d.T("TypeRcs"),
        Denomination = d.T("INSPM_DENOMINATION_STATUT") is { Length: > 0 } statut ? statut : d.T("NomEntreprise"),
        DenominationUsage = d.T("INSPM_DENOMINATION_USAGE"), CodeForme = d.T("CodeForme"), Forme = d.T("Forme"),
        DateImmatriculation = d.D("DateImmatriculation")?.Date, DateRadiation = d.D("DateRadiation")?.Date, DateFinSociete = d.D("INSPM_EXPIRATION_PM")?.Date,
        SansDuree = d.B("INSPM_ABSENCE_DUREE"), ClotureStatutaire = d.T("INSPM_CLOTURE_STATUTAIRE"), AssocieUnique = d.B("INSPM_ASSOCIE_UNIQUE"),
        DenominationAncienne = d.T("INSPM_DENOMINATION_USAGE_ANC"), Sigle = d.T("INSPM_SIGLE"), NomCommercial = d.T("INSPM_NOM_COMMERCIAL"),
        Capital = d.M("CPTL_MONTANT"),
        CapitalVariable = d.B("CPTL_VARIABLE"), Monnaie = d.T("Monnaie"), Activite = d.T("ACTVT_ACTIVITE_DECLAREE"),
        CodeNaf = d.T("ACTVT_CODE_NAF") is { Length: > 0 } naf ? naf : d.T("NafEntreprise"),
    };
}

/// <summary>Un dirigeant non supprime du dossier : son nom (ou la denomination d'une personne morale) et sa fonction.</summary>
public sealed record DirigeantDca
{
    public string Nom { get; init; } = "";
    public string Fonction { get; init; } = "";
}

/// <summary>Un exercice du dossier (v2.EXERCICE) et le dernier depot DCA / DCACO fait par un AUTRE flux ou au guichet, au plus tard a
/// l'arrivee du flux analyse.</summary>
public sealed record ExerciceDca
{
    public int Id { get; init; }
    public DateTime? DateCloture { get; init; }
    public bool Depose { get; init; }
    /// <summary>EXRCC_TYPE_EXERCICE : « 1 » le premier exercice du dossier.</summary>
    public string Type { get; init; } = "";
    public int? DureeMois { get; init; }
    public DepotExercice? AutreDepot { get; init; }
}

/// <summary>Un depot des comptes d'un exercice (v2.DEPOT_RCS) : son numero, sa date, ses confidentialites, son evenement (DCA ou DCACO).</summary>
public sealed record DepotExercice
{
    public string Numero { get; init; } = "";
    public DateTime? Date { get; init; }
    public bool Confidentiel { get; init; }
    public bool ResultatConfidentiel { get; init; }
    public string Evenement { get; init; } = "";
}
