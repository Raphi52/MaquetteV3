using System.Data;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using Microsoft.Data.SqlClient;
using RigV3.Contrats.Socle;

namespace RigV3.Serveur.Socle.Demandes;

/// <summary>
/// Une demande lue dans la base V3 du greffe (v2.DEMANDE, copie telle quelle de RIG v2), avec ce que ses ecrans montrent : le libelle
/// de son etat (v2.ETAT_DEMANDE), de son traitement (soc.Fonction) et son agent (soc.Compte par IdV2 = DMND_ID_UTLST).
/// </summary>
internal sealed record DemandeLue(int Id, string Numero, string Nom, string Libelle, string LibelleEcran, string Dossier, string Liaison,
                                  string Processus, string ProcessusLibelle, string Etat, string EtatLibelle, bool EnCours, int? IdAgent,
                                  string Agent, int? IdAffaire, bool Inhibee, DateTime? Creation, DateTime? Validation, DateTime? Modification)
{
    /// <summary>Les champs que « Corriger » (XDEMANDE) montre en plus.</summary>
    public ChampsCorrection Correction { get; init; } = new("", "", false, false, false, false, "");

    /// <summary>L'action au registre de la demande et sa date d'arrivee (rcs.Action) ; null sans action.</summary>
    public int? IdAction { get; init; }
    public DateTime? ArriveeRegistre { get; init; }

    /// <summary>Les evenements attendus de la demande (EvenementsAttendusV2.LireAsync).</summary>
    public EvenementAttendu[] Evenements { get; init; } = [];

    /// <summary>« par l'utilisateur NOM Prenom » de RIG v2 (Demande.LibelleUtilisateurEnCours, Demande.cs:181-192) ; vide hors en cours.</summary>
    public string EnCoursPar => EnCours && Agent.Length > 0 ? $" par l'utilisateur {Agent}" : "";

    /// <summary>
    /// L'empreinte de la version lue : ce que la correction compare pour refuser une demande modifiee depuis (ULT_CTRMDMODIF.cs, fiche 2274).
    /// RIG v2 compare DMND_DATE_MODIFICATION, qu'ecrit son declencheur T_DEMANDE_VALIDATION ; la base V3 n'a pas ce declencheur et ses
    /// autres ecrivains ne datent pas tous leur geste : l'empreinte porte donc aussi les valeurs que la fiche montre.
    /// </summary>
    public string Empreinte
    {
        get
        {
            var texte = string.Join("\u001f", Nom, Libelle, LibelleEcran, Dossier, Liaison, Processus, Etat, EnCours ? "1" : "0",
                                    Correction.ToString(), IdAgent?.ToString(CultureInfo.InvariantCulture) ?? "", IdAffaire?.ToString(CultureInfo.InvariantCulture) ?? "",
                                    Modification?.Ticks.ToString(CultureInfo.InvariantCulture) ?? "", ArriveeRegistre?.Ticks.ToString(CultureInfo.InvariantCulture) ?? "",
                                    EvenementsAttendusV2.Texte(Evenements));
            return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(texte)))[..20];
        }
    }
}

/// <summary>
/// LES LECTURES DU TRAITEMENT D'UNE DEMANDE (TRA-001, TRA-002) : la fiche a corriger, le rapport general, le controle d'activite.
/// Sources V2 : en-tete de Contrats/Socle/Demandes.cs ; mode d'emploi : docs/reconstruction/transverse-demandes.md.
/// </summary>
internal static class LectureDemande
{
    /// <summary>Les etats d'ou une demande se traite (Demande.IsExecutable, Demande.cs:217-238) : Q, W, A, N, R, I.</summary>
    internal static readonly IReadOnlySet<string> EtatsExecutables = new HashSet<string>(StringComparer.Ordinal) { "Q", "W", "A", "N", "R", "I" };

    /// <summary>
    /// Les etats permis a la correction (ULT_CTRETADMD.cls, SQLEtatDemande, cas « M » de MDEMANDE), l'etat initial compris :
    /// I -> I, Q, T, X ; Q -> Q, T, X ; une demande liee a un encaissement ou a une formalite dematerialisee (<paramref name="bloque"/>)
    /// n'est plus terminee ni supprimee (I -> I, Q ; Q -> Q, « fiche 14807 ») ; R -> R, V ; A -> A, Q ; tout autre etat ne change pas.
    /// </summary>
    internal static IReadOnlyList<string> EtatsPermis(string initial, bool bloque) => initial switch
    {
        "I" => bloque ? ["I", "Q"] : ["I", "Q", "T", "X"],
        "Q" => bloque ? ["Q"] : ["Q", "T", "X"],
        "R" => ["R", "V"],
        "A" => ["A", "Q"],
        _ => [initial],
    };

    /// <summary>Les etats que l'agent peut choisir : par « Corriger » (XDEMANDE, CorrectionDemandeV2.EtatsPermis) ou par « Modifier ».</summary>
    internal static async Task<IReadOnlyList<string>> EtatsPermisAsync(SqlConnection cn, SqlTransaction? tx, DemandeLue d, bool correction,
                                                                       IEnumerable<string> tous, CancellationToken ct)
    {
        if (!correction) return EtatsPermis(d.Etat, await BloqueeAsync(cn, tx, d.Id, ct));
        var (liee, inpi) = await CorrectionDemandeV2.LiensAsync(cn, tx, d, ct);
        return CorrectionDemandeV2.EtatsPermis(d.Etat, liee, inpi, tous);
    }

    /// <summary>Le traitement ne se change que pour une demande arrivee ou qualifiee (ULT_CTRETADMD.ChangementFocus, booLectureSeule).</summary>
    internal static bool ProcessusModifiable(string etat) => etat is "A" or "Q";

    /// <summary>La demande <paramref name="numero"/>, verrouillee en ecriture (<paramref name="verrou"/>) dans la transaction ; null si absente.</summary>
    internal static async Task<DemandeLue?> LireAsync(SqlConnection cn, SqlTransaction? tx, string numero, bool verrou, CancellationToken ct)
    {
        await using var cmd = new SqlCommand($"""
            SELECT d.Id AS DMND_ID_DMND, d.NumeroDemande AS DMND_NUM_DEMANDE, d.Nom AS DMND_NOM, d.Libelle AS DMND_LIBELLE, d.LibelleEcran AS DMND_LIBELLE_ECRAN, d.NumeroIndicatif AS DMND_NUM_INDICATIF, d.NumeroLiaison AS DMND_NUM_LIAISON,
                   d.CodeFonction AS DMND_CODE_PROSS, f.Libelle AS ProcessusLibelle, d.Etat AS DMND_ETAT_DEMANDE, e.Libelle AS EtatLibelle,
                   d.EstEnCours AS DMND_EN_COURS, d.IdCompte AS DMND_ID_UTLST, u.Nom AS AgentNom, u.Prenom AS AgentPrenom, d.IdAffaire AS DMND_ID_AFFRE, d.EstBloquee AS DMND_INHIBEE,
                   d.CreeLe AS DMND_DATE_CREATION, d.ValideeLe AS DMND_DATE_VALIDATION, d.ModifieeLe AS DMND_DATE_MODIFICATION, d.Numeros AS DMND_LES_NUMEROS, d.NomAgent AS DMND_NOM_UTILISATEUR,
                   d.EstArriveeSaisie AS DMND_ARRIVEE_SAISIE, d.EstEditee AS DMND_EDITION, d.MotifBlocage AS DMND_TEXTE_INHIBITEUR, a.Id AS IdAction, a.DateArrivee
            FROM rcs.DemandeLiee AS d {(verrou ? "WITH (UPDLOCK, ROWLOCK)" : "")}
            LEFT JOIN rcs.Action AS a ON a.Id = d.IdAction
            LEFT JOIN {DemandesRcs.Etats} AS e ON e.Code = d.Etat
            LEFT JOIN soc.Fonction AS f ON f.Code = d.CodeFonction
            OUTER APPLY (SELECT TOP (1) c.Nom, c.Prenom FROM soc.Compte AS c WHERE c.IdV2 = d.IdCompte ORDER BY c.Id) AS u
            WHERE d.NumeroDemande = @numero
            """, cn, tx);
        cmd.Parameters.Add(new SqlParameter("@numero", SqlDbType.NVarChar, 11) { Value = numero.Trim() });
        await using var r = await cmd.ExecuteReaderAsync(ct);
        if (!await r.ReadAsync(ct)) return null;
        var lue = Lue(r);
        await r.CloseAsync();
        return lue with { Evenements = await EvenementsAttendusV2.LireAsync(cn, tx, lue.Id, ct) };
    }

    private static DemandeLue Lue(SqlDataReader r)
    {
        var etat = Texte(r, "DMND_ETAT_DEMANDE");
        var code = Texte(r, "DMND_CODE_PROSS");
        return new DemandeLue(
            Convert.ToInt32(r["DMND_ID_DMND"], CultureInfo.InvariantCulture), Texte(r, "DMND_NUM_DEMANDE"), Texte(r, "DMND_NOM"),
            Texte(r, "DMND_LIBELLE"), Texte(r, "DMND_LIBELLE_ECRAN"), Texte(r, "DMND_NUM_INDICATIF"), Texte(r, "DMND_NUM_LIAISON"),
            code, Texte(r, "ProcessusLibelle") is { Length: > 0 } libelle ? libelle : code,
            etat, Texte(r, "EtatLibelle") is { Length: > 0 } etatLibelle ? etatLibelle : etat,
            r["DMND_EN_COURS"] is true, r["DMND_ID_UTLST"] as int?, Agent(Texte(r, "AgentNom"), Texte(r, "AgentPrenom")),
            r["DMND_ID_AFFRE"] as int?, r["DMND_INHIBEE"] is true,
            r["DMND_DATE_CREATION"] as DateTime?, r["DMND_DATE_VALIDATION"] as DateTime?, r["DMND_DATE_MODIFICATION"] as DateTime?)
        {
            IdAction = r["IdAction"] as int?,
            ArriveeRegistre = r["DateArrivee"] as DateTime?,
            Correction = new ChampsCorrection(Texte(r, "DMND_LES_NUMEROS"), Texte(r, "DMND_NOM_UTILISATEUR"), r["DMND_ARRIVEE_SAISIE"] is true,
                r["DMND_EDITION"] is true, r["DMND_EN_COURS"] is true, r["DMND_INHIBEE"] is true, Texte(r, "DMND_TEXTE_INHIBITEUR")),
        };
    }

    /// <summary>
    /// La demande est-elle liee a un encaissement qui n'est qu'a elle, ou a une formalite dematerialisee ? (ULT_CTRETADMD.cls :
    /// ExisteEncaissement, ExisteDemat). Une table ou une colonne que la base n'a pas ne compte pas.
    /// </summary>
    internal static async Task<bool> BloqueeAsync(SqlConnection cn, SqlTransaction? tx, int idDemande, CancellationToken ct)
    {
        var conditions = new List<string>();
        if (await ColonnesAsync(cn, tx, "v2.ENCAISSEMENT", ct) is { } enc && enc.Contains("ENCMT_ID_ENCMT")
            && await ColonnesAsync(cn, tx, "v2.VENTILATION", ct) is { } ven && ven.Contains("VENTI_ID_ENCMT") && ven.Contains("VENTI_ID_AFFRE"))
            // Un encaissement ventile sur l'affaire de la demande, qui ne concerne qu'elle (nbEncaiss < 2).
            conditions.Add("""
                EXISTS (SELECT 1 FROM v2.ENCAISSEMENT AS en JOIN v2.VENTILATION AS ve ON ve.VENTI_ID_ENCMT = en.ENCMT_ID_ENCMT
                        JOIN rcs.Demande AS dm ON dm.IdAffaire = ve.VENTI_ID_AFFRE
                        WHERE dm.Id = @id
                          AND (SELECT COUNT(*) FROM rcs.Demande AS d2 JOIN v2.VENTILATION AS v2v ON v2v.VENTI_ID_AFFRE = d2.IdAffaire
                               WHERE v2v.VENTI_ID_ENCMT = en.ENCMT_ID_ENCMT) < 2)
                """);
        foreach (var (table, colonnes, condition) in Demats)
            if (await ColonnesAsync(cn, tx, table, ct) is { } c && colonnes.All(c.Contains))
                conditions.Add($"EXISTS (SELECT 1 FROM {table} WHERE {condition})");
        if (conditions.Count == 0) return false;
        await using var cmd = new SqlCommand($"SELECT CASE WHEN {string.Join(" OR ", conditions)} THEN 1 ELSE 0 END", cn, tx);
        cmd.Parameters.AddWithValue("@id", idDemande);
        return Convert.ToInt32(await cmd.ExecuteScalarAsync(ct), CultureInfo.InvariantCulture) == 1;
    }

    /// <summary>Les formalites dematerialisees d'ExisteDemat (ULT_CTRETADMD.cls), au mot pres.</summary>
    private static readonly (string Table, string[] Colonnes, string Condition)[] Demats =
    [
        ("v2.DEMAT_LIASSE_CFE", ["DMTLCF_ORIGINE", "DMTLCF_ID_DMND", "DMTLCF_ID_DMND_PJ"],
            "DMTLCF_ORIGINE <> 'ARRIVEE' AND (DMTLCF_ID_DMND = @id OR DMTLCF_ID_DMND_PJ = @id)"),
        ("v2.DEMAT_DAS", ["DMTDAS_CODE_EMETTEUR", "DMTDAS_ID_DMND", "DMTDAS_ID_DMND_PJ"],
            "DMTDAS_CODE_EMETTEUR <> 'ARRIVEE' AND (DMTDAS_ID_DMND = @id OR DMTDAS_ID_DMND_PJ = @id)"),
        ("v2.DEMAT_DCA", ["DMTDCA_ID_DMND"], "DMTDCA_ID_DMND = @id"),
        ("v2.DEMAT_TRIBUNAL_DIGITAL_CREFO", ["DTDCREFO_ID_DMND"], "DTDCREFO_ID_DMND = @id"),
        ("v2.DEMAT_CFEC_AJMJ", ["CFECAJ_ID_DMND"], "CFECAJ_ID_DMND = @id"),
    ];

    /// <summary>La fiche que « Modifier une demande » montre, avec les etats permis et le droit de corriger de l'agent.</summary>
    internal static async Task<FicheDemande> FicheAsync(SqlConnection cn, SqlTransaction? tx, DemandeLue d, bool peutCorriger, bool correction, CancellationToken ct)
    {
        var libelles = await EtatsAsync(cn, tx, ct);
        var permis = await EtatsPermisAsync(cn, tx, d, correction, libelles.Keys, ct);
        bool saisieGardee;
        await using (var cmd = new SqlCommand("SELECT COUNT(*) FROM tra.Interruption WHERE IdDemande = @id", cn, tx))
        {
            cmd.Parameters.AddWithValue("@id", d.Id);
            saisieGardee = Convert.ToInt32(await cmd.ExecuteScalarAsync(ct), CultureInfo.InvariantCulture) > 0;
        }
        return new FicheDemande(d.Numero, d.Nom, d.Libelle, d.LibelleEcran, d.Dossier, d.Liaison, d.Processus, d.ProcessusLibelle, d.Etat,
            d.EtatLibelle, d.EnCours, d.EnCoursPar, d.Agent, d.Creation, d.Validation,
            [.. permis.Select(v => new EtatPossible(v, libelles.GetValueOrDefault(v, v)))], ProcessusModifiable(d.Etat), peutCorriger,
            d.Empreinte, saisieGardee)
        {
            Correction = correction ? d.Correction : null,
            Modification = correction ? null : await EvenementsAttendusV2.ComplementAsync(cn, tx, d, ct),
        };
    }

    /// <summary>Les etats de RIG v2 : valeur -> libelle de l'ecran (v2.ETAT_DEMANDE).</summary>
    internal static async Task<Dictionary<string, string>> EtatsAsync(SqlConnection cn, SqlTransaction? tx, CancellationToken ct)
    {
        var etats = new Dictionary<string, string>(StringComparer.Ordinal);
        await using var cmd = new SqlCommand($"SELECT Code, Libelle FROM {DemandesRcs.Etats}", cn, tx);
        await using var r = await cmd.ExecuteReaderAsync(ct);
        while (await r.ReadAsync(ct)) etats[Texte(r, "Code")] = Texte(r, "Libelle");
        return etats;
    }

    /// <summary>
    /// LE RAPPORT GENERAL de la demande (RAP_DEM, operation AFF_RAPP) : ses lignes LIGNE_RAPP_GENE dans l'ordre des numeros -- numero,
    /// « Le » (date effective), etat en sortie (son libelle), debut et fin de saisie, « Serveur/Utilisateur », l'agent.
    /// </summary>
    internal static async Task<HistoriqueDemande> HistoriqueAsync(SqlConnection cn, DemandeLue d, CancellationToken ct)
    {
        var lignes = new List<LigneHistorique>();
        await using var cmd = new SqlCommand($"""
            SELECT l.LRPGN_NUM_LIGNE, l.LRPGN_DATE_EFFECTIVE, l.LRPGN_ETAT_DEMANDE_SORTIE, e.Libelle AS EtatLibelle,
                   l.LRPGN_HEURE_DEBUT_SAISIE, l.LRPGN_HEURE_FIN, l.LRPGN_SERVEUR_APPLI, u.Nom AS AgentNom, u.Prenom AS AgentPrenom
            FROM v2.LIGNE_RAPP_GENE AS l
            LEFT JOIN {DemandesRcs.Etats} AS e ON e.Code = l.LRPGN_ETAT_DEMANDE_SORTIE
            OUTER APPLY (SELECT TOP (1) c.Nom, c.Prenom FROM soc.Compte AS c WHERE c.IdV2 = l.LRPGN_ID_UTLST ORDER BY c.Id) AS u
            WHERE l.LRPGN_ID_DMND = @id
            ORDER BY l.LRPGN_NUM_LIGNE, l.LRPGN_ID_LRPGN
            """, cn);
        cmd.Parameters.AddWithValue("@id", d.Id);
        await using var r = await cmd.ExecuteReaderAsync(ct);
        while (await r.ReadAsync(ct))
        {
            var sortie = Texte(r, "LRPGN_ETAT_DEMANDE_SORTIE");
            lignes.Add(new LigneHistorique(Convert.ToInt32(r["LRPGN_NUM_LIGNE"], CultureInfo.InvariantCulture), r["LRPGN_DATE_EFFECTIVE"] as DateTime?,
                sortie, sortie.Length == 0 ? "" : Texte(r, "EtatLibelle") is { Length: > 0 } l ? l : sortie,
                r["LRPGN_HEURE_DEBUT_SAISIE"] as DateTime?, r["LRPGN_HEURE_FIN"] as DateTime?, Texte(r, "LRPGN_SERVEUR_APPLI"),
                Agent(Texte(r, "AgentNom"), Texte(r, "AgentPrenom"))));
        }
        return new HistoriqueDemande(d.Numero, d.Nom, d.EtatLibelle, [.. lignes]);
    }

    /// <summary>
    /// LE CONTROLE D'ACTIVITE (CTRLACT : ULT_NBACTIVITE.cls compte, ULT_CTRLACT.cls liste) : les sessions (LIGNE_RAPP_GENE) dont la date
    /// effective est dans la periode, de l'agent (compare par NOM et PRENOM), du traitement, de l'etat de la demande, du service de
    /// l'agent et du dossier choisis ; par agent puis heure de debut. Au-dela de <see cref="RoutesSocleDemandes.PlafondActivite"/>, le
    /// nombre seul (RIG v2 cache alors le bouton qui liste). Le dossier : son numero exact (RIG v2 cherche aussi les numeros
    /// « compatibles », RecupererListeNumerosCompatibles : non repris, dit dans transverse-demandes.md).
    /// </summary>
    internal static async Task<ActiviteAgents> ActiviteAsync(SqlConnection cn, RechercheActivite q, CancellationToken ct)
    {
        var agents = new List<ChoixActivite>();
        var services = new List<ChoixActivite>();
        await using (var cmd = new SqlCommand("""
            SELECT CompteWindows, Nom, Prenom FROM soc.Compte WHERE IdV2 IS NOT NULL ORDER BY Nom, Prenom, CompteWindows;
            SELECT Id, Nom FROM soc.Service ORDER BY Nom, Id;
            """, cn))
        await using (var r = await cmd.ExecuteReaderAsync(ct))
        {
            while (await r.ReadAsync(ct)) agents.Add(new ChoixActivite(Texte(r, "CompteWindows"), Agent(Texte(r, "Nom"), Texte(r, "Prenom"))));
            await r.NextResultAsync(ct);
            while (await r.ReadAsync(ct)) services.Add(new ChoixActivite(Convert.ToString(r["Id"], CultureInfo.InvariantCulture)!, Texte(r, "Nom")));
        }
        var libellesEtats = await EtatsAsync(cn, null, ct);
        ChoixActivite[] etats = [.. libellesEtats.OrderBy(e => e.Key, StringComparer.Ordinal).Select(e => new ChoixActivite(e.Key, e.Value))];
        ActiviteAgents Sans(string message) => new(0, [], message, [.. agents], [.. services], etats);

        // La periode est obligatoire (PARCTRL : #PERIODEDEBUT, #PERIODEFIN ; sans elle, RIG v2 ne construit aucune requete).
        if (q.Du is not { } du || q.Au is not { } au) return Sans("Saisissez la période de contrôle : du … au ….");
        if (au < du) return Sans($"La période de contrôle va à l'envers : du {du:dd/MM/yyyy} au {au:dd/MM/yyyy}.");

        var where = new StringBuilder("l.LRPGN_DATE_EFFECTIVE >= @du AND l.LRPGN_DATE_EFFECTIVE < @lendemain");
        var p = new List<SqlParameter>
        {
            new("@du", SqlDbType.DateTime) { Value = du.ToDateTime(TimeOnly.MinValue) },
            new("@lendemain", SqlDbType.DateTime) { Value = au.AddDays(1).ToDateTime(TimeOnly.MinValue) },
        };
        if (!string.IsNullOrWhiteSpace(q.Agent))
        {
            // RIG v2 compare le NOM et le PRENOM de l'utilisateur choisi (deux fiches d'une meme personne comptent ensemble).
            where.Append(" AND c.Nom = (SELECT TOP (1) Nom FROM soc.Compte WHERE CompteWindows = @agent)" +
                         " AND ISNULL(c.Prenom, '') = (SELECT TOP (1) ISNULL(Prenom, '') FROM soc.Compte WHERE CompteWindows = @agent)");
            p.Add(new SqlParameter("@agent", SqlDbType.VarChar, 35) { Value = q.Agent.Trim() });
        }
        if (!string.IsNullOrWhiteSpace(q.Processus))
        {
            where.Append(" AND d.CodeFonction = @processus");
            p.Add(new SqlParameter("@processus", SqlDbType.VarChar, 40) { Value = q.Processus.Trim() });
        }
        if (!string.IsNullOrWhiteSpace(q.Etat))
        {
            where.Append(" AND d.Etat = @etat");
            p.Add(new SqlParameter("@etat", SqlDbType.VarChar, 1) { Value = q.Etat.Trim() });
        }
        if (q.Service is { } service)
        {
            where.Append(" AND c.IdService = @service");
            p.Add(new SqlParameter("@service", SqlDbType.Int) { Value = service });
        }
        if (!string.IsNullOrWhiteSpace(q.Dossier))
        {
            where.Append(" AND d.NumeroIndicatif = @dossier");
            p.Add(new SqlParameter("@dossier", SqlDbType.VarChar, 14) { Value = q.Dossier.Trim() });
        }
        // INNER JOIN UTILISATEUR de RIG v2 : une ligne sans agent connu n'est pas une activite d'agent.
        var depuis = $"""
            FROM rcs.Demande AS d JOIN v2.LIGNE_RAPP_GENE AS l ON l.LRPGN_ID_DMND = d.Id
            CROSS APPLY (SELECT TOP (1) k.Nom, k.Prenom, k.IdService FROM soc.Compte AS k WHERE k.IdV2 = l.LRPGN_ID_UTLST ORDER BY k.Id) AS c
            WHERE {where}
            """;
        int nombre;
        await using (var cmd = new SqlCommand("SELECT COUNT(*) " + depuis, cn) { CommandTimeout = 120 })
        {
            cmd.Parameters.AddRange([.. p.Select(Copie)]);
            nombre = Convert.ToInt32(await cmd.ExecuteScalarAsync(ct), CultureInfo.InvariantCulture);
        }
        if (nombre > RoutesSocleDemandes.PlafondActivite)
            return Sans($"{nombre} sessions trouvées : au-delà de {RoutesSocleDemandes.PlafondActivite}, resserrez les critères (période, agent, traitement).")
                   with { Nombre = nombre };
        var lignes = new List<LigneActivite>();
        await using (var cmd = new SqlCommand($"""
            SELECT c.Nom, c.Prenom, l.LRPGN_HEURE_DEBUT_SAISIE, l.LRPGN_HEURE_FIN, d.NumeroDemande, d.CodeFonction, d.Etat,
                   d.NumeroIndicatif, l.LRPGN_SERVEUR_APPLI
            {depuis}
            ORDER BY c.Nom, l.LRPGN_HEURE_DEBUT_SAISIE, l.LRPGN_ID_LRPGN
            """, cn) { CommandTimeout = 120 })
        {
            cmd.Parameters.AddRange([.. p.Select(Copie)]);
            await using var r = await cmd.ExecuteReaderAsync(ct);
            while (await r.ReadAsync(ct))
            {
                var etat = Texte(r, "Etat");
                lignes.Add(new LigneActivite(Agent(Texte(r, "Nom"), Texte(r, "Prenom")), r["LRPGN_HEURE_DEBUT_SAISIE"] as DateTime?,
                    r["LRPGN_HEURE_FIN"] as DateTime?, Texte(r, "NumeroDemande"), Texte(r, "CodeFonction"), etat,
                    libellesEtats.GetValueOrDefault(etat, etat), Texte(r, "NumeroIndicatif"), Texte(r, "LRPGN_SERVEUR_APPLI")));
            }
        }
        return new ActiviteAgents(nombre, [.. lignes], nombre == 0 ? "Aucune activité sur cette période avec ces critères." : null,
                                  [.. agents], [.. services], etats);
    }

    private static SqlParameter Copie(SqlParameter p) => new(p.ParameterName, p.SqlDbType, p.Size) { Value = p.Value };

    /// <summary>Les colonnes de <paramref name="table"/> (vide si elle n'existe pas).</summary>
    internal static async Task<HashSet<string>> ColonnesAsync(SqlConnection cn, SqlTransaction? tx, string table, CancellationToken ct)
    {
        var colonnes = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        await using var cmd = new SqlCommand("SELECT name FROM sys.columns WHERE object_id = OBJECT_ID(@t)", cn, tx);
        cmd.Parameters.AddWithValue("@t", table);
        await using var r = await cmd.ExecuteReaderAsync(ct);
        while (await r.ReadAsync(ct)) colonnes.Add(r.GetString(0));
        return colonnes;
    }

    /// <summary>« NOM Prenom » (UTLST_NOM + ' ' + UTLST_PRENOM de RIG v2), sans les morceaux absents.</summary>
    internal static string Agent(string nom, string prenom) => string.Join(" ", new[] { nom, prenom }.Where(m => m.Length > 0));

    internal static string Texte(SqlDataReader r, string colonne)
        => r[colonne] is string s ? s.Trim() : r[colonne] is DBNull ? "" : Convert.ToString(r[colonne], CultureInfo.InvariantCulture)?.Trim() ?? "";
}
