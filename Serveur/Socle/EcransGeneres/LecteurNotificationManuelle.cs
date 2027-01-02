using Microsoft.Data.SqlClient;
using RigV3.Contrats.EcransGeneres;

namespace RigV3.Serveur.Socle.EcransGeneres;

/// <summary>
/// « Notification à un autre greffe » (PROC_NOTIF ; lot 32 du plan-30d57fd7, 02/01/2027) : les notifications saisies à la main, les plus récentes en tête ; et, pour la saisie, les
/// formalités du dossier qui peuvent se notifier et les listes de codes. L'écriture : EcrivainNotificationManuelle.cs.
/// </summary>
internal sealed class LecteurNotificationManuelle : IChoixEcran
{
    public string Procedure => "PROC_NOTIF";

    private const string Requete = """
        SELECT TOP (@plafond) d.Id, d.NumeroDemande, d.Etat, c.CreeLe, s.NumeroGestion, ISNULL(RTRIM(e.Denomination), RTRIM(CONCAT(e.Patronyme, ' ', e.Prenoms))) AS Designation, i.NumeroChrono, f.NumeroFacture,
               n.CodeGreffe, COALESCE(NULLIF(RTRIM(g.Libelle), ''), n.CodeGreffe) AS Greffe, COALESCE(NULLIF(RTRIM(t.Libelle), ''), n.TypeNotification) AS TypeNotification, COUNT(*) OVER () AS Total
        FROM rcs.DemandeLiee AS d
        LEFT JOIN rcs.Dossier AS s ON s.Id = d.IdDossier LEFT JOIN rcs.Identite AS e ON e.Id = s.IdIdentite
        LEFT JOIN rcs.Action AS a ON a.Id = d.IdAction LEFT JOIN rcs.InscriptionRegistre AS i ON i.Id = a.IdInscriptionRegistre
        -- Une notification reprise de RIG v2 ne dit pas sa demande : la derniere de la formalite.
        OUTER APPLY (SELECT TOP (1) x.CodeGreffe, x.TypeNotification FROM edi.NotificationGreffe AS x
                     WHERE x.Domaine = N'Rcs' AND (x.IdDemande = d.Id OR x.IdDemande IS NULL AND x.IdAction = d.IdAction) ORDER BY CASE WHEN x.IdDemande = d.Id THEN 0 ELSE 1 END, x.Id DESC) AS n
        LEFT JOIN ref.Greffe AS g ON g.Code = n.CodeGreffe LEFT JOIN edi.TypeNotification AS t ON t.Code = n.TypeNotification
        OUTER APPLY (SELECT TOP (1) y.NumeroFacture FROM fac.Facture AS y WHERE y.NumeroDemande = d.NumeroDemande) AS f
        CROSS APPLY (SELECT y.CreeLe FROM rcs.Demande AS y WHERE y.Id = d.Id) AS c
        WHERE d.CodeFonction = 'NOTIF' AND d.Etat <> 'X'
        ORDER BY c.CreeLe DESC, d.Id DESC
        """;

    public Task<LignesLues> LireAsync(SqlConnection baseGreffe, DateTime aujourdhui, int plafond, CancellationToken ct)
        => LectureEcran.LireAsync(baseGreffe, Requete, r =>
        {
            string T(string c) => FormeLigne.Texte(r, c).Trim();
            var faite = T("Etat") is "V" or "T";
            return new LigneLue(T("Designation") is { Length: > 0 } nom ? nom : $"Demande {T("NumeroDemande")}",
                FormeLigne.Joindre(T("NumeroGestion") is { Length: > 0 } g ? $"dossier {FormeLigne.NumeroGestion(g)}" : null, T("CodeGreffe").Length > 0 ? $"greffe de {T("Greffe")} ({T("CodeGreffe")})" : null,
                    T("TypeNotification") is { Length: > 0 } t ? t : null, T("NumeroChrono") is { Length: > 0 } n ? $"formalité {n}" : null, T("NumeroFacture") is { Length: > 0 } f ? $"facture {f}" : null,
                    $"{(faite ? "notifiée" : "saisie")} le {FormeLigne.Date(FormeLigne.DateDe(r, "CreeLe"))}"),
                faite ? "Notifiées" : "À reprendre", faite ? "Validee" : "EnCours", faite ? [0, 1, 2] : [0]) { Id = T("Id") };
        }, ct, new SqlParameter("@plafond", plafond));

    public async Task<ChoixEcran> LireChoixAsync(SqlConnection baseGreffe, string demande, string dossier, CancellationToken ct)
    {
        var listes = new Dictionary<string, CodeAChoisir[]>
        {
            ["greffes"] = await InscritsDuDossier.CodesAsync(baseGreffe, "SELECT Code, COALESCE(NULLIF(RTRIM(Libelle), ''), Code) FROM ref.Greffe WHERE EstActif = 1 ORDER BY 2", ct),
            ["typesNotification"] = await InscritsDuDossier.CodesAsync(baseGreffe, "SELECT Code, Libelle FROM edi.TypeNotification WHERE EstActif = 1 ORDER BY 2", ct),
            ["typesDestinataire"] = [.. EvenementsNotifiables.Destinataires.Select(d => new CodeAChoisir(d.Code, d.Libelle))],
            ["evenementsNotifies"] = [.. EvenementsNotifiables.Annonces.OrderBy(a => a.Value, StringComparer.CurrentCulture).Select(a => new CodeAChoisir(a.Key, a.Value))],
        };
        if (await InscritsDuDossier.DossierAsync(baseGreffe, "", dossier, ct) is not { } trouve) return await InscritsDuDossier.SansDossierAsync(baseGreffe, "", dossier, listes, ct);
        listes["formalites"] = await FormalitesAsync(baseGreffe, trouve.Id, ct);
        return new ChoixEcran(trouve.Nom, new Dictionary<string, InscritAuDossier[]>(), listes)
        {
            Motif = listes["formalites"].Length == 0 ? "Aucune formalité de ce dossier ne se notifie à un autre greffe." : null,
        };
    }

    /// <summary>Les formalités inscrites du dossier dont un évènement au moins se notifie, la plus récente en tête : leur n° chronologique, leur date, leurs évènements.</summary>
    private static async Task<CodeAChoisir[]> FormalitesAsync(SqlConnection cn, int dossier, CancellationToken ct)
    {
        await using var cmd = new SqlCommand($"""
            SELECT i.NumeroChrono, i.DateFormalite, STRING_AGG(CONVERT(nvarchar(max), COALESCE(NULLIF(RTRIM(t.Libelle), ''), e.TypeEvenement)), N', ') WITHIN GROUP (ORDER BY e.Ordre) AS Evenements
            FROM rcs.Action AS a JOIN rcs.InscriptionRegistre AS i ON i.Id = a.IdInscriptionRegistre JOIN rcs.EvenementRegistre AS e ON e.IdAction = a.Id JOIN rcs.TypeEvenementRegistre AS t ON t.Code = e.TypeEvenement
            WHERE a.IdDossier = @d GROUP BY a.Id, i.NumeroChrono, i.DateFormalite
            HAVING MAX(CASE WHEN e.TypeEvenement IN ({EvenementsNotifiables.CodesSql}) THEN 1 ELSE 0 END) = 1 ORDER BY i.DateFormalite DESC, a.Id DESC
            """, cn);
        cmd.Parameters.AddWithValue("@d", dossier);
        await using var r = await cmd.ExecuteReaderAsync(ct);
        var liste = new List<CodeAChoisir>();
        while (await r.ReadAsync(ct)) liste.Add(new CodeAChoisir(r.GetString(0).Trim(), $"{FormeLigne.Date(r.GetDateTime(1))} · {r.GetString(2)}"));
        return [.. liste.DistinctBy(f => f.Code)];
    }
}

/// <summary>
/// Ce qu'une notification au registre peut annoncer. SOURCES dans RIG v2, tables que la base V3 ne reprend pas (RIG_DEV, relevées le 02/01/2027) : TYPE_NOTIF_EVENEMENT (les annonces et
/// leur libellé) ; CODE_EVENEMENT_RCS (pour chaque évènement du registre, l'annonce qu'il provoque) ; ULT_9NOTIFXMAN.cls (les trois qualités du greffe destinataire).
/// </summary>
internal static class EvenementsNotifiables
{
    internal static readonly (string Code, string Libelle)[] Destinataires = [("SIE", "Greffe du siège"), ("SEC", "Greffe d'un établissement secondaire"), ("ASI", "Greffe de l'ancien siège")];

    /// <summary>Les libellés de TYPE_NOTIF_EVENEMENT, « uniquement » en moins.</summary>
    internal static readonly IReadOnlyDictionary<string, string> Annonces = new Dictionary<string, string>
    {
        ["DEI"] = "Déclaration du statut EIRL", ["DEN"] = "Changement de dénomination (personne morale)", ["DI1"] = "Dissolution amiable de la société", ["DI2"] = "Dissolution de la société à l'arrivée de son terme",
        ["FJU"] = "Changement de forme juridique (personne morale)", ["IMS"] = "Immatriculation secondaire", ["ISA"] = "Immatriculation secondaire avec mise en activité de la société", ["MEI"] = "Modification de la dénomination de l'EIRL",
        ["NOM"] = "Changement de nom ou de prénom (personne physique)", ["PLU"] = "La société à associé unique devient une société à plusieurs associés", ["PSE"] = "Modification du pseudonyme", ["RAF"] = "Radiation principale suite à fusion",
        ["RAP"] = "Radiation principale", ["RAS"] = "Radiation secondaire", ["REI"] = "Renonciation au statut EIRL", ["RUE"] = "Changement de dénomination de la rue", ["SIG"] = "Changement de sigle (personne morale)",
        ["TEF"] = "Transfert du premier établissement en France", ["TEM"] = "Transfert de l'entreprise avec maintien dans l'ancien greffe (personne physique)", ["TES"] = "Transfert de l'entreprise sans maintien dans l'ancien greffe (personne physique)",
        ["TPE"] = "Transfert de l'établissement principal", ["TRE"] = "Transfert de l'entreprise (personne physique)", ["TRS"] = "Transfert de siège (personne morale)", ["TSE"] = "Transfert d'un établissement secondaire",
        ["TSM"] = "Transfert de siège avec maintien dans l'ancien greffe (personne morale)", ["TSS"] = "Transfert de siège sans maintien dans l'ancien greffe (personne morale)", ["UNI"] = "La société est réduite à un associé unique",
    };

    // Une annonce vide : l'évènement se notifie, mais aucune des 27 annonces ne lui va seule ; l'agent choisit.
    private static readonly IReadOnlyDictionary<string, string> ParEvenement = Table(
        ("DEN", "DENO"), ("DI1", "DISS"), ("DI2", "MOTER"), ("FJU", "FORM GAEAR"), ("IMS", "AACT2 ISACA ISACB ISACD ISCRA ISCRB ISCRC ISCRD ISDIB ISEIR ISLGA ISLGB"), ("ISA", "IEPAB IEPCB IEPCD IEPDI IEPLG"),
        ("NOM", "NOM NOPA NUSA PRENO"), ("PSE", "PSEU"), ("RAP", "RADI RAPM RGEIE"), ("RAS", "RADI2 RAPM2"), ("RAF", "RAFU RASCI"), ("UNI", "RLUNI"), ("PLU", "UNIRL"), ("RUE", "RUETP RUETS"), ("SIG", "SIGL"),
        ("TPE", "TEPMH TEPPM"), ("TEF", "TETET"), ("TSE", "TETSH"), ("TRE", "TSPP"), ("TRS", "TSSEP TSSM"), ("TES", "ITRAA ITRCA ITRLA SEPRP"), ("TSS", "ITRAB ITRAD ITRCB ITRCC ITRCD ITRLB ITRPB SEPR"),
        ("", "CESM2 RTUPA RORJ ROIA ROSS ROREG RO26 RO411 RO412 RO42 RO421 RO422 RO42X RO43 RO442 ROBE ROBED RMROF MORAP MORBD MORBE MORBI MORCE MORDI MORNR MOSV2"));

    /// <summary>
    /// L'annonce proposée pour cet évènement du registre ; vide : à choisir ; null : l'évènement ne se notifie pas. Un transfert se dit selon le greffe prévenu (RIG_DEV, les notifications
    /// à la main de 2025-2026) : à l'ancien siège « sans maintien », ou « avec maintien » pour les types MTM et PTM ; au greffe d'un secondaire, « transfert de siège » tout court.
    /// </summary>
    internal static string? Annonce(string evenement, string destinataire, string type)
        => !ParEvenement.TryGetValue(evenement.Trim(), out var a) ? null
            : a is not ("TSS" or "TES") ? a
            : destinataire == "SEC" ? a == "TSS" ? "TRS" : "TRE"
            : type is "MTM" or "PTM" ? a == "TSS" ? "TSM" : "TEM" : a;

    /// <summary>« 'DENO', 'DISS'… » : des constantes de ce fichier, jamais une saisie.</summary>
    internal static string CodesSql { get; } = string.Join(", ", ParEvenement.Keys.Select(c => $"'{c}'"));

    private static Dictionary<string, string> Table(params (string Annonce, string Evenements)[] lignes)
        => lignes.SelectMany(l => l.Evenements.Split(' ').Select(e => (e, l.Annonce))).ToDictionary(x => x.e, x => x.Annonce);
}
