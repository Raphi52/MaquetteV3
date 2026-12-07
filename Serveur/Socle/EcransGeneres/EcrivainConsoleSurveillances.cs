using System.Globalization;
using Microsoft.Data.SqlClient;
using RigV3.Contrats.EcransGeneres;

namespace RigV3.Serveur.Socle.EcransGeneres;

/// <summary>
/// « Console des surveillances » (PROC_SURV) : « Relances », « Injonctions » et « Radiations d'office » sur les surveillances cochees. La
/// liste : LecteurConsoleSurveillances.cs. Mode d'emploi : EcrivainEcran.cs. Lot 14 du plan-0b5d53ce (04/12/2026, conv-2360).
///
/// SOURCE (ancien RIG) : RIG\DLL\Processus\SURVEILLANCES\PROC_SURV. La console n'ecrit rien elle-meme : ses boutons ouvrent le moteur de la
/// surveillance cochee, avec son type et son groupe en parametre -- « Relances » RSURV, « Injonctions » ISURV, « Radiations d'office »
/// MOFSURV (SurveillancesDataGridView.cs:300-361, _ExecuteProcessus ; OPE_GROUPE_SURVEILLANCE.cs:75-103 pour les types coches d'un
/// groupe, PARAM_TYPE_SURVEILLANCES_CHECKED). Le moteur cherche les dossiers de la surveillance et les traite. La V3 JOUE ce traitement,
/// dans la transaction du geste, par l'ecrivain de l'ecran qui porte le moteur pour cette surveillance, sur les dossiers que sa recherche
/// propose -- les memes requetes, ecrites une fois dans leur lecteur :
///   - « Relances », SDCA : EcrivainRelancesComptesAnnuels (PROC_DCA_RELANCE) -- les dossiers de la relance 1
///     (LecteurRelancesComptesAnnuels.ExerciceRelance1Sql, criteres par defaut) et les diligences dont la relance suivante est due
///     (RelanceDueSql) ; SDBE : EcrivainRelancesBeneficiaires (PROC_DBE_RELANCE) -- les dossiers de la relance 1
///     (LecteurRelancesBeneficiaires.DossierARelancerSql) ;
///   - « Injonctions », SDCA : EcrivainInjonctionsComptesAnnuels (PROC_DCA_INJ) -- les dossiers dont un exercice est a enjoindre
///     (LecteurInjonctionsComptesAnnuels.ExerciceAEnjoindreSql) ; SDBE : EcrivainInjonctionsBeneficiaires (PROC_DBE_INJ) -- les
///     diligences dont la relance est restee sans effet (LecteurInjonctionsBeneficiaires.RelanceSansEffet). Les saisies de l'etape
///     « Cabinet et decision » (InjonctionsIsurv.cs) sont les Parametres de l'ecran, passees telles quelles ;
/// au plus NbRelancesMaxARechercher dossiers par surveillance (le parametre du groupe, NATURE_DILIGENCE_GROUPE_PARAM, 500 dans RIG_DEV ;
/// 500 sans lui), dans l'ordre de leur ecran. Ce que chaque ecrivain ecrit (diligences, relances, demandes, courriers, ordonnances,
/// factures...) et ses controles (1 500 relances au plus...) sont les siens ; son refus refuse le geste entier, rien n'est ecrit, sa
/// ligne passe en rouge avec son motif.
/// CONTROLES, sur chaque ligne cochee, avant toute ecriture (la ligne en rouge, IssueGeste.Ligne) :
///   1. une surveillance de la console (LecteurConsoleSurveillances.SurveillancesSql) ;
///   2. « Relances » : pas une surveillance sans relance (le bouton colButtonRelance est en lecture seule, SurveillancesDataGridView.cs
///      _AddSurveillance via OPE_SURVEILLANCES.cs:170-178) ; « Injonctions » : une gestion a injonction (seule INJ montre le bouton,
///      OPE_SURVEILLANCES.cs:44-52) ; « Radiations d'office » : une gestion relance et radiation (RELROF, :53-60), pas sans radiation ;
///   3. la surveillance a son ecran dans RIG v3 pour ce geste (ci-dessus) -- sinon la ligne le dit.
/// NON REPRIS, refuse en rouge sur sa ligne, sans rien ecrire. Cause commune : la requete de recherche d'une surveillance est une requete
/// de la base du greffe (NATURE_DILIGENCE_PARAM, SqlSelect, lue par RIG v2 a NatureDiligence.parametre.cs:876), ecrite en noms V2 (DOSSIER_RCS,
/// DSSRC_*, ACTION_RCS), alors que les fiches partagees sont en rec.* (REC-012 : rec.DossierRcs, rec.ActionRegistre). Son texte n'est ni dans
/// le depot ni dans la source de RIG v2 (recherche SAGREM : aucun fichier texte le porte) : seule la base du greffe (RIG_DEV) le detient. Sans cette population :
///   - la radiation d'office (MOFSURV, PROC_ROFSURV) : sa liste (RADIATION, repli sur la requete RSURV, NatureDiligence.parametre.cs:876-880)
///     et la mention d'office CES40 (Surveillances.cs:439-514) ;
///   - les relances des surveillances autres que SDCA et SDBE (SAGREM, SPERT, SDEADPM, SDIVBE47-1, S123-130, SSAC2A, SDUREE...) : le filtre de
///     RIG v2 (NatureDiligence.parametre.cs:870-1242) n'a de sens qu'avec cette population ; il n'est pas porte sans elle.
/// Restent aussi NON REPRIS : le parametrage (SURV_PARAM), le suivi (SUIVI_SURV, un export Excel) et la documentation (PDF) de la barre de la
/// console ; les « Notifications » (ORDOSIGN), « Citations » (GCONV), retours de citation (RSIG) et de cabinet (RETCAB), qui sont des ecrans a
/// eux ; le retour de notification (RNSURVDEMAT, a cote dans le menu : EcrivainRetourNotificationDemat.cs, NPAI).
/// LOT 31 du plan-0b5d53ce (decision du chef, msg-2b98936a et msg-684d8cfe du 07/12) : la radiation et les relances des 20 autres natures
/// (2 622 relances dans RIG_DEV depuis le 01/01/2025, PROC_RSURV.cs:75-180) restent a reprendre quand leur population sera lisible.
/// Injonctions : la console ne les ouvre que pour une gestion INJ (OPE_SURVEILLANCES.cs:44-52, SDCA et SDBE) ; une autre nature est refusee
/// « sans injonction ». L'injonction de payer n'est pas dans cette console (OPE_GROUPE_SURVEILLANCE.cs:89-112) : c'est l'ecran PROC_SURVIP.
/// </summary>
internal sealed class EcrivainConsoleSurveillances : IEcrivainEcran
{
    public string Procedure => "PROC_SURV";

    public string Ecran => "Console des surveillances";

    public IReadOnlyCollection<TypeGeste> Gestes { get; } = [TypeGeste.Agir];

    /// <summary>Les gestes du descripteur (Pont/EcransGeneres/Surveillances.cs), au mot pres.</summary>
    internal const string Relances = "Relances", Injonctions = "Injonctions", Radiations = "Radiations d'office";

    /// <summary>Les types de gestion (NATURE_DILIGENCE_GESTION.NDILGEST_TYPE_GESTION, eTypeGestionSurveillance).</summary>
    internal const string GestionInjonction = "INJ", GestionRelanceRadiation = "RELROF";

    internal const string AucuneLigne = "Cochez au moins une surveillance.";
    internal const int NbMaxParDefaut = 500;

    internal static string Inconnue(string nature) => $"« {nature} » n'est pas une surveillance de la console du greffe.";
    internal static string NonConcerne(string nature) => $"Non concerné : la surveillance {nature} n'a pas de relance.";
    internal static string SansInjonction(string nature) => $"La surveillance {nature} est une surveillance du greffe (relance et radiation d'office) : elle n'a pas d'injonction.";
    internal static string SansRadiation(string nature) => $"La surveillance {nature} n'a pas de radiation d'office.";
    internal static string RadiationNonReprise(string nature) => $"La radiation d'office de la surveillance {nature} n'est pas encore reprise : sa liste de dossiers est une requête de la base du greffe, à relire dans RIG_DEV, et sa mention d'office CES40 non plus. Rien n'est écrit pour elle : décochez la ligne.";

    /// <summary>Refus en rouge, ligne par ligne, sans rien écrire, de toute nature sans écran (SAGREM et SPERT compris, décision du chef,
    /// msg-684d8cfe) : sa recherche de dossiers est la requête de la base du greffe (NATURE_DILIGENCE_PARAM, SqlSelect), à relire dans RIG_DEV.
    /// Le filtre de RIG v2 (NatureDiligence.parametre.cs:870-1242) et ses tokens (:1183, :1193, :1203) ne sont pas portés sans cette requête.</summary>
    internal static string SansEcran(string geste, string nature)
        => $"« {geste} » de la surveillance {nature} n'est pas encore reprise : sa recherche de dossiers est une requête de la base du greffe, à relire dans RIG_DEV. Rien n'est écrit pour elle : décochez la ligne.";
    internal static string RienATraiter(string geste) => $"Aucun dossier à traiter pour « {geste} » sur les surveillances cochées : rien n'est enregistré.";

    private sealed record Surveillance(string Nature, string Gestion, bool SansRelance, bool SansRadiation, int NbMax);

    // Les dossiers que la recherche de l'ecran propose, par geste et nature (en tete) ; @nbMax, @aujourdhui, et les criteres de relance
    // par defaut (CriteresRelance.ParDefaut) pour les requetes SDCA.
    private const string RelancesSdca = $"""
        SELECT TOP (@nbMax) c.Id FROM (
            SELECT 0 AS Rang, s.Id AS Tri, '{LecteurRelancesComptesAnnuels.PrefixeDossier}' + CONVERT(varchar(12), s.Id) AS Id
            FROM rec.DossierRcs AS s
            WHERE EXISTS (SELECT 1 FROM v2.EXERCICE AS xd WHERE {LecteurRelancesComptesAnnuels.ExerciceRelance1Sql})
            UNION ALL
            SELECT 1, g.DLGRC_ID_DLGRC, CONVERT(varchar(12), g.DLGRC_ID_DLGRC)
            FROM v2.DILIGENCE_RCS AS g
            JOIN rec.ActionRegistre AS a ON a.Id = g.DLGRC_ID_ACTRC
            JOIN rec.DossierRcs AS s ON s.Id = a.IdDossier
            WHERE g.DLGRC_NATURE_DILIGENCE = 'SDCA'
              AND NOT EXISTS (SELECT 1 FROM v2.RELANCE_RCS AS i WHERE i.RLCRC_ID_DLGRC = g.DLGRC_ID_DLGRC
                              AND i.RLCRC_TYPE_RELANCE = 'IDCA' AND i.RLCRC_ID_INSTN IS NOT NULL)
              AND ({LecteurRelancesComptesAnnuels.RelanceDueSql}) IS NOT NULL
        ) AS c
        ORDER BY c.Rang, c.Tri
        """;

    private const string RelancesSdbe = $"""
        SELECT TOP (@nbMax) '{LecteurRelancesBeneficiaires.PrefixeDossier}' + CONVERT(varchar(12), s.Id) AS Id
        FROM rec.DossierRcs AS s
        WHERE {LecteurRelancesBeneficiaires.DossierARelancerSql}
        ORDER BY s.Id
        """;

    private const string InjonctionsSdca = $"""
        SELECT TOP (@nbMax) '{LecteurInjonctionsComptesAnnuels.PrefixeDossier}' + CONVERT(varchar(12), s.Id) AS Id
        FROM rec.DossierRcs AS s
        WHERE EXISTS (SELECT 1 FROM v2.EXERCICE AS xd WHERE {LecteurInjonctionsComptesAnnuels.ExerciceAEnjoindreSql})
        ORDER BY s.Id
        """;

    private const string InjonctionsSdbe = $"""
        SELECT TOP (@nbMax) CONVERT(varchar(12), g.DLGRC_ID_DLGRC) AS Id
        FROM v2.DILIGENCE_RCS AS g
        JOIN rec.ActionRegistre AS a ON a.Id = g.DLGRC_ID_ACTRC
        JOIN rec.DossierRcs AS s ON s.Id = a.IdDossier
        WHERE g.DLGRC_NATURE_DILIGENCE = 'SDBE' AND ({LecteurInjonctionsBeneficiaires.RelanceSansEffet})
        ORDER BY g.DLGRC_ID_DLGRC DESC
        """;

    public async Task<IssueGeste> JouerAsync(GesteEnCours geste, CancellationToken ct)
    {
        var nom = geste.Demande.Nom is { Length: > 0 } n ? n : Relances;
        if (nom is not (Relances or Injonctions or Radiations)) return IssueGeste.Refuser($"Geste « {nom} » inconnu de la console des surveillances.");
        var natures = geste.Demande.Ids.Distinct(StringComparer.Ordinal).ToArray();
        if (natures.Length == 0) return IssueGeste.Refuser(AucuneLigne);

        // 1 a 3. Les controles de chaque ligne cochee.
        var surveillances = await SurveillancesAsync(geste, ct);
        var erreurs = new List<ChampEnErreur>();
        var aTraiter = new List<(Surveillance S, IEcrivainEcran Ecrivain, string Requete)>();
        foreach (var nature in natures)
        {
            if (!surveillances.TryGetValue(nature, out var s)) { erreurs.Add(IssueGeste.Ligne(nature, Inconnue(nature))); continue; }
            var refus = nom switch
            {
                Relances when s.SansRelance => NonConcerne(nature),
                Injonctions when s.Gestion != GestionInjonction => SansInjonction(nature),
                Radiations when s.Gestion != GestionRelanceRadiation || s.SansRadiation || s.SansRelance => SansRadiation(nature),
                Radiations => RadiationNonReprise(nature),
                _ => null,
            };
            if (refus is not null) { erreurs.Add(IssueGeste.Ligne(nature, refus)); continue; }
            (IEcrivainEcran, string)? cible = (nom, nature) switch
            {
                (Relances, "SDCA") => (new EcrivainRelancesComptesAnnuels(), RelancesSdca),
                (Relances, "SDBE") => (new EcrivainRelancesBeneficiaires(), RelancesSdbe),
                (Injonctions, "SDCA") => (new EcrivainInjonctionsComptesAnnuels(), InjonctionsSdca),
                (Injonctions, "SDBE") => (new EcrivainInjonctionsBeneficiaires(), InjonctionsSdbe),
                _ => null,
            };
            if (cible is not { } c) { erreurs.Add(IssueGeste.Ligne(nature, SansEcran(nom, nature))); continue; }
            aTraiter.Add((s, c.Item1, c.Item2));
        }
        if (erreurs.Count > 0) return IssueGeste.Refuser([.. erreurs]);

        // Le traitement de chaque surveillance, par l'ecrivain de son ecran, sur les dossiers que sa recherche propose.
        var messages = new List<string>();
        var traces = new List<TraceGeste>();
        var editions = new List<EditionGeste>();
        var avertissement = false;
        foreach (var (s, ecrivain, requete) in aTraiter)
        {
            var ids = await CandidatsAsync(geste, requete, s.NbMax, ct);
            if (ids.Count == 0) { messages.Add($"{s.Nature} : aucun dossier à traiter."); continue; }
            var valeurs = nom == Injonctions ? geste.Demande.Valeurs : new Dictionary<string, string>(StringComparer.Ordinal);
            var issue = await ecrivain.JouerAsync(geste.Pour(new GesteEcran(TypeGeste.Agir, [.. ids], valeurs)), ct);
            switch (issue)
            {
                case IssueGeste.Refus r:
                    // Le refus de l'ecran de la surveillance : sa ligne en rouge avec son motif, et les saisies qu'il nomme (les Parametres).
                    var rouges = r.Erreurs.Where(e => e.Id is null && e.Champ.Length > 0 && !e.Champ.Contains('›')).ToList();
                    return IssueGeste.Refuser($"{s.Nature} : {r.Motif}", [IssueGeste.Ligne(s.Nature, $"{s.Nature} : {r.Motif}"), .. rouges]);
                case IssueGeste.Fait f:
                    messages.Add($"{s.Nature} ({ids.Count} dossier{(ids.Count > 1 ? "s" : "")} de sa recherche) : {f.Message}");
                    traces.AddRange(f.Traces);
                    editions.AddRange(f.Editions);
                    avertissement |= f.Avertissement;
                    break;
            }
        }
        if (traces.Count == 0) return IssueGeste.Refuser(RienATraiter(nom));
        return (IssueGeste.Fait)IssueGeste.Ecrit(string.Join(" ", messages), natures, [.. traces]) with
        { Editions = [.. editions], Avertissement = avertissement };
    }

    /// <summary>Les surveillances de la console du greffe (LecteurConsoleSurveillances.SurveillancesSql), par type.</summary>
    private static async Task<Dictionary<string, Surveillance>> SurveillancesAsync(GesteEnCours geste, CancellationToken ct)
    {
        var parNature = new Dictionary<string, Surveillance>(StringComparer.Ordinal);
        await using var r = await geste.LireAsync(LecteurConsoleSurveillances.SurveillancesSql, ct);
        while (await r.ReadAsync(ct))
            parNature[FormeLigne.Texte(r, "Nature")] = new Surveillance(FormeLigne.Texte(r, "Nature"), FormeLigne.Texte(r, "Gestion"),
                Convert.ToInt32(r["SansRelance"], CultureInfo.InvariantCulture) == 1, Convert.ToInt32(r["SansRadiation"], CultureInfo.InvariantCulture) == 1,
                r["NbMax"] is int max && max > 0 ? max : NbMaxParDefaut);
        return parNature;
    }

    private static async Task<List<string>> CandidatsAsync(GesteEnCours geste, string requete, int nbMax, CancellationToken ct)
    {
        var ids = new List<string>();
        await using var r = await geste.LireAsync(requete, ct,
            [new SqlParameter("@nbMax", nbMax), new SqlParameter("@aujourdhui", System.Data.SqlDbType.DateTime) { Value = geste.Maintenant.Date },
             .. CriteresRelance.ParDefaut.Parametres()]);
        while (await r.ReadAsync(ct)) ids.Add(r.GetString(0));
        return ids;
    }
}
