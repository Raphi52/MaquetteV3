using Microsoft.Data.SqlClient;
using RigV3.Contrats.EcransGeneres;

namespace RigV3.Serveur.Socle.EcransGeneres;

/// <summary>
/// « Injonctions beneficiaires » (PROC_DBE_INJ) : les entreprises a enjoindre de declarer leurs beneficiaires effectifs
/// apres une relance restee sans effet, et les injonctions emises. Mode d'emploi des lecteurs : LecteurEcran.cs.
///
/// SOURCE (ancien RIG). La fiche proc_dbe_inj.md (Brain, reference/proc) nomme la classe : PROC_IDBE
/// (D:\RigApplication\Source\RIG\DLL\Processus\SURVEILLANCES\PROC_SRBE\PROC_SRBE\PROC_DBE_INJ\PROC_IDBE.cs). Enjoindre y
/// cree une instance et, sur la diligence SDBE du dossier, une relance de plus portant cette instance
/// (PROC_IDBE.cs:71 -> Outils\DLL\RigMetier\_Dossier\DossierRCS.cs:1821 CreerRelanceInjonctionDBE : auteur « 4 » juge,
/// RLCRC_ID_INSTN = l'instance ; le type est celui de la nature, « IDBE » sur RIG_DEV). Trois sortes de lignes :
///   « Relance restee sans effet » : la diligence SDBE en cours (« 1 ») dont la 1re relance est faite (etat relance
///       « 2 ») et sa date limite passee, sans injonction : la jointure de la recherche « relance N » de la V2
///       (Outils\DLL\RigMetier\Surveillances\NatureDiligence.parametre.cs:784-797 : DLGRC_ETAT_DILIGENCE = 1,
///       DLGRC_ETAT_RELANCE = 2, RLCRC_NUM_ORDRE = 1, RLCRC_DATE_LIMITE avant le jour, compare a la date seule : DBDate),
///       dossier non radie (DSSRC_DATE_RADIATION IS NULL, requete NATURE_DILIGENCE_PARAM SDBE / ISURV / 1). Le reglage
///       IgnorerExistenceRelance (« 1 » pour SDBE sur RIG_DEV) laisse la V2 enjoindre sans relance prealable : quand il vaut 1,
///       les dossiers sans diligence SDBE en cours s'ajoutent (« dossier:<id> », SansDiligenceSdbe plus bas), et l'ecrivain leur cree
///       la relance avant l'injonction (EcrivainInjonctionsBeneficiaires.cs, lot 7 du plan-0b5d53ce). Les exclusions de cette requete (societe cotee, forme juridique,
///       siege dans l'UE, depot ou formalite BEN, demandes DAS... en cours, injonction OPINJRBE) : ExclusionsIsurv (lot 8,
///       27/11/2026). Non reprise : l'enveloppe du moteur (criteres par defaut de la nature, NatureDiligence.parametre.cs:615-934),
///       que la relance 1 a deja passee pour creer la diligence ;
///   « Injonction a suivre » : la diligence SDBE qui porte une injonction (relance IDBE avec instance), en cours ou close ;
///   « Ordonnance a facturer » (EnCours « A facturer », Id « instance:<id> ») : une injonction dont le president a rendu l'ordonnance qui
///       la clot -- retrait du role (depot, NPAI) ou astreinte liquidee -- et que rien n'a encore facturee (la regle :
///       OrdonnancesPresidentV2.AFacturerSql) ; RIG v2 la facture par une MJUD, une a une ; « Facturer les ordonnances » les facture
///       en serie (lot 4 du plan-2e5c5f29, 22/12/2026), comme a l'ecran des injonctions comptes annuels. Lues apres les diligences et
///       avant les dossiers sans relance, que le plafond coupe d'abord.
/// La condition « relance restee sans effet » est ecrite une fois (RelanceSansEffet) : LecteurRelancesBeneficiaires
/// ecarte les memes diligences, une relance n'est qu'a un ecran.
/// Le dossier : DLGRC_ID_ACTRC -> rec.ActionRegistre -> rec.DossierRcs (Serveur/Recopie/FichesV3.cs).
///
/// REGLE D'ETAT :
///   relance restee sans effet          -> AFaire  « A enjoindre » : aucune marche ;
///   injonction, diligence en cours (1) -> Validee « Injonction emise » : entreprise, relance, injonction (0, 1, 2) ;
///   injonction, diligence close (8, 9) -> Validee « Injonction emise » : et le suivi (3), clos ;
///   ordonnance a facturer              -> EnCours « A facturer » : entreprise, relance, cabinet et decision (0, 1, 2).
/// Une injonction n'est jamais « en cours » : la V2 cree l'instance et la relance d'injonction d'un seul geste
/// (EcrivainInjonctionsBeneficiaires.cs, moteur InjonctionsIsurv.cs) ; cet etat porte donc l'ordonnance a facturer.
/// Ordre : a enjoindre, injonctions en cours, puis closes ; la plus recente en tete.
/// </summary>
internal sealed class LecteurInjonctionsBeneficiaires : ILecteurEcran
{
    public string Procedure => "PROC_DBE_INJ";

    /// <summary>Les groupes du descripteur, au mot pres.</summary>
    internal const string SansEffet = "Relance restée sans effet", ASuivre = "Injonction à suivre";

    private const string Injonction =
        "i.IdDiligence = g.Id AND i.TypeRelance = 'IDBE' AND i.IdInstance IS NOT NULL";

    /// <summary>
    /// Les exclusions de la requete de reglage NATURE_DILIGENCE_PARAM SDBE / ISURV / 1 (SqlSelect de RIG_DEV, relu le 27/11/2026),
    /// sur le dossier s : une inscription PM non cotee (INSPM_SOCI_COTEE 0) de forme juridique a declaration de beneficiaires
    /// (TypeBeneficiaire <> 0) ; pas de siege dans un pays de l'Union europeenne hors France ; aucun depot de categorie « N »
    /// avec acte, ni acte « BEN » ; aucune formalite d'un evenement BEN (R_CODEEVENEM_ISBENEF) ; aucune demande DAS, DASBEN,
    /// %[MR][BCD]1% qualifiee, en attente, interrompue ou en reclamation (Q, W, I, N) ; aucune instance OPINJRBE dont le dossier est
    /// partie. Les memes fragments que LecteurRelancesBeneficiaires.DossierARelancerSql (la requete RSURV les porte aussi).
    /// </summary>
    internal const string ExclusionsIsurv = """
        EXISTS (SELECT 1 FROM v2.INSCRIT_PM AS pm
                JOIN ref.FormeJuridique AS fj ON fj.Code = pm.INSPM_FORME_JURIDIQUE_UTI
                WHERE pm.INSPM_ID_DSRCS = s.Id AND pm.INSPM_SOCI_COTEE = 0 AND fj.TypeBeneficiaire <> 0)
                AND NOT EXISTS (SELECT 1 FROM v2.ETABLISSEMENT AS et
                                JOIN rec.Adresse AS ad ON ad.Id = et.ETBLS_ID_ADRBS AND ad.Pays <> 'FRA'
                                JOIN ref.Pays AS py ON py.Code = ad.Pays AND py.EstCee = 1
                                WHERE et.ETBLS_ID_DSRCS = s.Id AND et.ETBLS_TYPE_ADRESSE = 'SPM')
                AND NOT EXISTS (SELECT 1 FROM rec.ActionRegistre AS ab
                                JOIN v2.DEPOT_RCS AS dp ON dp.DPTRC_ID_DPTRC = ab.IdDepot
                                JOIN v2.ACTE_DEPOSE AS ac ON ac.ACTDP_ID_DPTRC = dp.DPTRC_ID_DPTRC
                                WHERE ab.IdDossier = s.Id AND (dp.DPTRC_CATEGORIE_DEPOT = 'N' OR ac.ACTDP_ABREGE_PIECE = 'BEN'))
                AND NOT EXISTS (SELECT 1 FROM v2.INSCRIPTION_RCS AS ir
                                JOIN rec.ActionRegistre AS ai ON ai.IdInscriptionRegistre = ir.INSRC_ID_INSRC
                                JOIN v2.EVENEMENT_RCS AS ev ON ev.EVNRC_ID_ACTRC = ai.Id
                                JOIN v2.CODE_EVENEMENT_RCS AS ce ON ce.R_CODEEVENEM_VALEUR = ev.EVNRC_CODE_EVENEMENT_RCS AND ce.R_CODEEVENEM_ISBENEF = 1
                                WHERE ai.IdDossier = s.Id)
                AND NOT EXISTS (SELECT 1 FROM v2.DEMANDE AS dq WHERE dq.DMND_ID_DSRCS = s.Id
                                AND (dq.DMND_CODE_PROSS IN ('DAS', 'DASBEN') OR dq.DMND_CODE_PROSS LIKE '%[MR][BCD]1%')
                                AND dq.DMND_ETAT_DEMANDE IN ('Q', 'W', 'I', 'N'))
                AND NOT EXISTS (SELECT 1 FROM v2.PARTIE AS pr JOIN v2.INSTANCE AS ij ON ij.INSTN_ID_INSTN = pr.PRT_ID_INSTN
                                WHERE pr.PRT_ID_DSRCS = s.Id AND ij.INSTN_NATURE_AFFAIRE = 'OPINJRBE')
        """;

    /// <summary>La relance restee sans effet (en tete du fichier), sur la diligence g et son dossier s, au jour
    /// @aujourdhui, que la recherche ISURV retient (ExclusionsIsurv). LecteurRelancesBeneficiaires l'ecarte avec la meme
    /// condition : une relance est a un seul ecran -- une relance echue sur un dossier que l'injonction ecarte (societe cotee...)
    /// y reste « Relancee ».</summary>
    internal const string RelanceSansEffet = $"""
        g.EtatDiligence = '1' AND g.EtatRelance = '2' AND s.DateRadiation IS NULL
                AND EXISTS (SELECT 1 FROM rcs.Relance AS r1 WHERE r1.IdDiligence = g.Id AND r1.NumeroOrdre = 1
                            AND r1.DateLimite < CAST(@aujourdhui AS date))
                AND NOT EXISTS (SELECT 1 FROM rcs.Relance AS i WHERE {Injonction})
                AND {ExclusionsIsurv}
        """;

    /// <summary>Le dossier s n'a aucune diligence SDBE en cours (la condition que IgnorerExistenceRelance leve, NatureDiligence.parametre.cs:784).</summary>
    internal const string SansDiligenceSdbe = """
        NOT EXISTS (SELECT 1 FROM rcs.Diligence AS gx JOIN rec.ActionRegistre AS ax ON ax.Id = gx.IdActionRcs
                    WHERE ax.IdDossier = s.Id AND gx.NatureDiligence = 'SDBE' AND gx.EtatDiligence = '1')
        """;

    // Lot 7 du plan-0b5d53ce : les dossiers SANS relance que la recherche d'injonction de RIG v2 propose quand le reglage
    // IgnorerExistenceRelance (SDBE / ISURV) vaut 1 -- Id « dossier:<id> », l'ecrivain leur cree la relance avant l'injonction.
    private const string SansRelance = $"""
        SELECT TOP (@plafond) CAST(0 AS bit) AS Injonction, CAST(NULL AS int) AS Id, CAST(NULL AS varchar(1)) AS EtatDiligence,
               CAST(NULL AS datetime) AS DateRegularisation, rb.Rappel AS DateRelance, CAST(NULL AS datetime) AS DateLimite,
               s.NumeroGestion, s.Siren, e.Denomination, s.Id AS IdDossier, COUNT(*) OVER () AS Total
        FROM rec.DossierRcs AS s
        LEFT JOIN rec.Entreprise AS e ON e.Id = s.IdEntreprise
        OUTER APPLY (SELECT MAX(dr.DMND_DATE_VALIDATION) AS Rappel FROM v2.DEMANDE AS dr
                     WHERE dr.DMND_ID_DSRCS = s.Id AND dr.DMND_CODE_PROSS IN ('SRBE', 'SRBE_RAPPEL', 'SRBE_OLD')) AS rb
        WHERE EXISTS (SELECT 1 FROM rcs.ParametreNatureDiligence AS np WHERE np.NatureDiligence = 'SDBE' AND np.CodeProcessus = 'ISURV'
                      AND np.NumeroOrdre IS NULL AND np.CodeParametre = 'IgnorerExistenceRelance' AND LTRIM(RTRIM(np.Valeur)) = '1')
              AND s.DateRadiation IS NULL AND {SansDiligenceSdbe} AND {ExclusionsIsurv}
        ORDER BY rb.Rappel DESC, s.NumeroGestion
        """;

    private const string Requete = $"""
        SELECT TOP (@plafond) CAST(CASE WHEN j.DateRelance IS NULL THEN 0 ELSE 1 END AS bit) AS Injonction,
               g.Id, g.EtatDiligence, g.DateRegularisation,
               COALESCE(j.DateRelance, r.DateRelance) AS DateRelance, r.DateLimite AS DateLimite,
               s.NumeroGestion, s.Siren, e.Denomination, COUNT(*) OVER () AS Total
        FROM rcs.Diligence AS g
        JOIN rec.ActionRegistre AS a ON a.Id = g.IdActionRcs
        JOIN rec.DossierRcs AS s ON s.Id = a.IdDossier
        LEFT JOIN rec.Entreprise AS e ON e.Id = s.IdEntreprise
        OUTER APPLY (SELECT TOP (1) i.DateRelance FROM rcs.Relance AS i WHERE {Injonction}
                     ORDER BY i.NumeroOrdre DESC, i.Id DESC) AS j
        OUTER APPLY (SELECT TOP (1) rn.DateRelance, rn.DateLimite FROM rcs.Relance AS rn
                     WHERE rn.IdDiligence = g.Id AND rn.NumeroOrdre = 1 ORDER BY rn.Id DESC) AS r
        WHERE g.NatureDiligence = 'SDBE' AND (j.DateRelance IS NOT NULL OR ({RelanceSansEffet}))
        ORDER BY CASE WHEN j.DateRelance IS NULL THEN 0 WHEN g.EtatDiligence = '1' THEN 1 ELSE 2 END,
                 DateRelance DESC, g.Id DESC
        """;

    // Lot 4 du plan-2e5c5f29 : les ordonnances SDBE a facturer (en tete du fichier), la plus recente en tete.
    private static readonly string OrdonnancesAFacturer = $"""
        SELECT TOP (@plafond) o.IdInstance, o.Role, o.TypeOrdonnance, o.DatePrevue, td.R_TYPEDECISI_LIBELLE_ECRAN AS LibelleOrdonnance,
               s.NumeroGestion, s.Siren, e.Denomination, COUNT(*) OVER () AS Total
        FROM ({OrdonnancesPresidentV2.AFacturerSql("SDBE", "IDBE")}) AS o
        JOIN rec.DossierRcs AS s ON s.Id = o.IdDossier
        LEFT JOIN rec.Entreprise AS e ON e.Id = s.IdEntreprise
        LEFT JOIN v2.TYPE_DECISION AS td ON td.R_TYPEDECISI_VALEUR = o.TypeOrdonnance
        ORDER BY o.DatePrevue DESC, o.IdInstance DESC
        """;

    public async Task<LignesLues> LireAsync(SqlConnection baseGreffe, DateTime aujourdhui, int plafond, CancellationToken ct)
    {
        var relances = await LectureEcran.LireAsync(baseGreffe, Requete, Ligne, ct,
            new SqlParameter("@plafond", plafond), new SqlParameter("@aujourdhui", System.Data.SqlDbType.DateTime) { Value = aujourdhui });
        // Les ordonnances a facturer puis les dossiers sans relance (IgnorerExistenceRelance), apres les diligences, dans la place qui
        // reste sous le plafond ; tous deux lisent les reglages de la nature (rcs.ParametreNatureDiligence).
        if (relances.Lignes.Count >= plafond || !await NatureParamAsync(baseGreffe, ct)) return relances;
        var ordonnances = await LectureEcran.LireAsync(baseGreffe, OrdonnancesAFacturer, LigneAFacturer, ct,
            new SqlParameter("@plafond", plafond - relances.Lignes.Count));
        relances = relances with { Lignes = [.. relances.Lignes, .. ordonnances.Lignes], Total = relances.Total + ordonnances.Total };
        if (relances.Lignes.Count >= plafond) return relances;
        var sans = await LectureEcran.LireAsync(baseGreffe, SansRelance, LigneSansRelance, ct, new SqlParameter("@plafond", plafond - relances.Lignes.Count));
        return relances with { Lignes = [.. relances.Lignes, .. sans.Lignes], Total = relances.Total + sans.Total };
    }

    private static async Task<bool> NatureParamAsync(SqlConnection baseGreffe, CancellationToken ct)
    {
        await using var cmd = new SqlCommand("SELECT CASE WHEN OBJECT_ID(N'rcs.ParametreNatureDiligence') IS NULL THEN 0 ELSE 1 END", baseGreffe);
        return Convert.ToInt32(await cmd.ExecuteScalarAsync(ct), System.Globalization.CultureInfo.InvariantCulture) == 1;
    }

    /// <summary>Une ordonnance a facturer (regle d'etat : EnCours « A facturer »).</summary>
    private static LigneLue LigneAFacturer(SqlDataReader r)
        => OrdonnancesPresidentV2.LigneAFacturer(r, FormeRelance.NomDossier(r), "DatePrevue", "IdInstance", "EnCours");

    private static LigneLue LigneSansRelance(SqlDataReader r)
    {
        var rappel = FormeLigne.DateDe(r, "DateRelance");
        var precisions = rappel is null ? "Sans relance enregistrée : la relance est créée avec l'injonction"
                                        : $"Rappel RBE du {FormeLigne.Date(rappel)} (ancien traitement) · sans relance enregistrée";
        return new LigneLue(FormeRelance.NomDossier(r), precisions, SansEffet, "AFaire", [])
            { Id = LecteurRelancesBeneficiaires.PrefixeDossier + Convert.ToString(r["IdDossier"], System.Globalization.CultureInfo.InvariantCulture) };
    }

    private static LigneLue Ligne(SqlDataReader r)
    {
        var injonction = r["Injonction"] is true;
        var etatDiligence = FormeLigne.Texte(r, "EtatDiligence");
        var (etat, faites) = Etat(injonction, etatDiligence);
        var date = FormeLigne.Date(FormeLigne.DateDe(r, "DateRelance"));
        var precisions = injonction
            ? FormeLigne.Joindre($"Injonction du {date}", etatDiligence switch
              {
                  "9" => $"régularisée le {FormeLigne.Date(FormeLigne.DateDe(r, "DateRegularisation"))}",
                  "8" => "close sans régularisation",
                  _ => null,
              })
            : $"Relance du {date} · délai expiré le {FormeLigne.Date(FormeLigne.DateDe(r, "DateLimite"))}";
        // Id = la diligence SDBE : l'injonction s'ecrit sur elle (EcrivainInjonctionsBeneficiaires, CreerRelanceInjonctionDBE).
        return new LigneLue(FormeRelance.NomDossier(r), precisions, injonction ? ASuivre : SansEffet, etat, faites)
            { Id = Convert.ToString(r["Id"], System.Globalization.CultureInfo.InvariantCulture) };
    }

    /// <summary>La regle d'etat (en tete du fichier) : etat du descripteur et marches franchies.</summary>
    internal static (string Etat, int[] Faites) Etat(bool injonction, string etatDiligence)
        => !injonction ? ("AFaire", [])
         : etatDiligence is "8" or "9" ? ("Validee", [0, 1, 2, 3])
         : ("Validee", [0, 1, 2]);
}
