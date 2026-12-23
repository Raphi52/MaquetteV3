using System.Globalization;
using Microsoft.Data.SqlClient;
using RigV3.Contrats.EcransGeneres;

namespace RigV3.Serveur.Socle.EcransGeneres;

/// <summary>
/// LES SUITES D'UN RÉSULTAT D'AUDIENCE que « Renvoyer » et « Saisir le résultat » ne reprenaient pas (lot 21 du plan-9ec7f16d, 23/12/2026) : le choix
/// entre deux audiences du même jour, le calendrier de procédure, la réponse aux demandes de renvoi des avocats (RPVA), la demande technique d'un
/// envoi de plusieurs affaires. SOURCE : PROC_RETAUD\PROC_MJUDS (PROC_MJUDS.cs, Etapes\ETP_RESULTAT\OPE_RESULTAT.cs, Etapes\ETP_RPVA).
/// </summary>
internal sealed partial class EcrivainRetourAudience
{
    /// <summary>Les paramètres du descripteur (Surveiller.cs), au mot près.</summary>
    internal const string ParametreAudience = "Audience choisie", ParametreCalendrier = "Calendrier de procédure", ParametrePoint = "Départ du calendrier",
                          ParametreEvenements = "Événements ajoutés";

    // ------------------------------------------------------------------ LA PROCHAINE AUDIENCE

    private sealed record AudienceDuJour(int Id, string Libelle, string Heure, string Type, string Admis);

    /// <summary>
    /// L'audience (ou le cabinet) du prochain appel. Une seule ce jour-là : elle. Plusieurs : celles que le code plumitif admet (OPE_RESULTAT.cs:745-775 :
    /// son type d'audience R_CODEPLUMIT_TYPE_AUD_CAB, puis les types de classement admis AUDNC_TYPE_CLASSEMENT_ADMIS) ; encore plusieurs : RIG v2 pose la
    /// date et l'agent choisit dans la liste -- ici « Audience choisie », son heure ou son numéro, que le refus énumère.
    /// </summary>
    private static async Task<(int Id, string Libelle, ChampEnErreur? Refus)> AudienceDuRenvoiAsync(GesteEnCours geste, DateTime jour, CodePlumitif code, string? chambre,
                                                                                                    string choix, CancellationToken ct)
    {
        var genre = code.AvecAudience == "1" ? "audience" : "cabinet";
        var pour = chambre is null ? "" : $" pour la chambre {chambre}";
        var toutes = new List<AudienceDuJour>();
        await using (var r = await geste.LireAsync($"""
            SELECT a.Id, {AudiencesV2.Libelle} AS Libelle, ISNULL(a.Heure, '') AS Heure, ISNULL(a.TypeAudience, '') AS Genre, ISNULL(a.TypesClassementAdmis, '') AS Admis
            FROM pcol.Audience AS a {AudiencesV2.Jointures}
            WHERE a.DateAudience >= @jour AND a.DateAudience < DATEADD(day, 1, @jour) AND a.EstAudience = @audience AND (@chambre IS NULL OR a.Chambre = @chambre)
            ORDER BY a.Heure, a.Id
            """, ct, new SqlParameter("@jour", jour), new SqlParameter("@audience", code.AvecAudience == "1"), new SqlParameter("@chambre", (object?)chambre ?? DBNull.Value)))
            while (await r.ReadAsync(ct))
                toutes.Add(new(r.GetInt32(0), FormeLigne.Texte(r, "Libelle"), FormeLigne.Texte(r, "Heure").Trim(), FormeLigne.Texte(r, "Genre").Trim(), FormeLigne.Texte(r, "Admis")));
        if (toutes.Count == 0)
            return (0, "", new(ParametreProchaine, $"Aucun{(genre == "audience" ? "e" : "")} {genre} le {FormeLigne.Date(jour)}{pour} dans la base du greffe."));
        string Nommee(AudienceDuJour a) => $"{(a.Heure.Length > 0 ? a.Heure : "sans heure")} (n° {a.Id.ToString(CultureInfo.InvariantCulture)}{(a.Type.Length > 0 ? $", {a.Type}" : "")})";
        if (choix.Length > 0)
        {
            var numero = choix.Replace("n°", "", StringComparison.OrdinalIgnoreCase).Trim();
            var heure = TimeSpan.TryParse(choix.Replace('h', ':').TrimEnd(':'), CultureInfo.InvariantCulture, out var h) && choix.Any(c => c is ':' or 'h') ? h : (TimeSpan?)null;
            var choisies = toutes.Where(a => heure is null ? a.Id.ToString(CultureInfo.InvariantCulture) == numero
                                             : TimeSpan.TryParse(a.Heure, CultureInfo.InvariantCulture, out var sienne) && sienne == heure).ToList();
            return choisies.Count == 1 ? (choisies[0].Id, choisies[0].Libelle, null)
                : (0, "", new(ParametreAudience, $"« {choix} » {(choisies.Count == 0 ? "ne désigne aucune" : "désigne plusieurs")} {genre}{(choisies.Count == 0 ? "" : "s")} du "
                                                 + $"{FormeLigne.Date(jour)}{pour} : {string.Join(" ; ", (choisies.Count == 0 ? toutes : choisies).Select(Nommee))}."));
        }
        var candidates = toutes;
        if (candidates.Count > 1 && code.TypeAudience is { } type && candidates.Where(a => a.Type == type).ToList() is { Count: > 0 } duType) candidates = duType;
        if (candidates.Count > 1 && code.TypeClassement is { } classement
            && candidates.Where(a => string.IsNullOrWhiteSpace(a.Admis) || a.Admis.Split(';').Contains(classement)).ToList() is { Count: > 0 } admises) candidates = admises;
        return candidates.Count == 1 ? (candidates[0].Id, candidates[0].Libelle, null)
            : (0, "", new(ParametreAudience, $"Plusieurs {genre}s le {FormeLigne.Date(jour)}{pour} : saisissez l'heure ou le numéro dans « {ParametreAudience} » — "
                                             + string.Join(" ; ", candidates.Select(Nommee)) + "."));
    }

    // ------------------------------------------------------------------ LE CALENDRIER DE PROCEDURE

    /// <summary>
    /// Le calendrier à créer sur l'instance, préparé avant toute écriture par l'étape commune (EtapesInstanceV2 : ses étapes datées, son appel, son
    /// événement de création) ; null : aucun. L'agent le saisit (KOUVSJ et CALSJ, demandes 7029192 et 7029181 de RIG_DEV) ; pour une affaire ouverte seule, un code
    /// qui l'impose (R_CODEPLUMIT_CALENDRIER = « 1 ») prend le seul calendrier utilisable en saisie (OPE_RESULTAT.cs:817-845). Une instance qui en a déjà un
    /// garde le sien (PROC_MJUDS.cs:1163-1174). Point de départ : l'audience, sauf saisie.
    /// </summary>
    private static async Task<(EtapesInstanceV2.Cible Cible, EtapesInstanceV2.Plan Plan)?> CalendrierAsync(GesteEnCours geste, Appel a, CodePlumitif code, string calendrier,
        string depart, bool seule, List<ChampEnErreur> erreurs, CancellationToken ct)
    {
        var impose = calendrier.Length == 0 && seule && code.Calendrier;
        if (calendrier.Length == 0 && !impose)
        {
            if (depart.Length > 0) erreurs.Add(new(ParametreCalendrier, $"« {ParametrePoint} » se rapporte au calendrier : saisissez aussi le « {ParametreCalendrier} »."));
            return null;
        }
        if (code.Delibere || code.Prononce || code.Repousse)
        {
            erreurs.Add(new(ParametreCalendrier, $"Le code plumitif « {code.Code} » n'ouvre pas le calendrier de procédure : RIG v2 le masque pour un délibéré ou un prononcé."));
            return null;
        }
        if (await RelancesRsurv.Scalaire(geste, """
                SELECT COUNT(*) FROM v2.INSTANCE AS i WHERE i.INSTN_ID_INSTN = @i
                  AND (i.INSTN_CALENDRIER IS NOT NULL OR EXISTS (SELECT 1 FROM v2.ETAPE_CALENDRIER AS e WHERE e.ETPCA_ID_INSTN = i.INSTN_ID_INSTN))
                """, ct, new SqlParameter("@i", a.IdInstance)) is not 0)
            return null;
        if (impose)
        {
            var utilisables = new List<string>();
            await using (var r = await geste.LireAsync("SELECT Code FROM ref.Calendrier WHERE EstActif = 1", ct))
                while (await r.ReadAsync(ct)) utilisables.Add(FormeLigne.Texte(r, "Code"));
            if (utilisables.Count != 1)
            {
                erreurs.Add(new(ParametreCalendrier, $"Le code plumitif « {code.Code} » demande un calendrier : saisissez-le ({string.Join(", ", utilisables)})."));
                return null;
            }
            calendrier = utilisables[0];
        }
        var cible = new EtapesInstanceV2.Cible(a.IdInstance, a.Role, a.TypeInstance.Trim(), "", Xaff: false);
        var saisie = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            [EtapesInstanceV2.ChampCalendrier] = calendrier,
            [EtapesInstanceV2.ChampPointDepart] = depart.Length > 0 ? depart : a.DateAudience?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) ?? "",
        };
        var lues = new List<ChampEnErreur>();
        var plan = await EtapesInstanceV2.PreparerAsync(geste, cible, new Dictionary<string, Dictionary<string, string>> { [EtapesInstanceV2.SectionCalendrier] = saisie }, lues, ct);
        erreurs.AddRange(lues.Select(e => e with { Champ = e.Champ.EndsWith(EtapesInstanceV2.ChampPointDepart, StringComparison.Ordinal) ? ParametrePoint : ParametreCalendrier }));
        return lues.Count > 0 ? null : (cible, plan);
    }

    // ------------------------------------------------------------------ LES DEMANDES DE RENVOI DES AVOCATS (RPVA)

    /// <summary>
    /// La réponse aux demandes de renvoi reçues des avocats pour cette affaire et cette audience, encore sans réponse (InstanceModificationManager.UpdateRPVA,
    /// PROC_MJUDS.cs:1599-1650 ; DematRPJCRen.GetListeDematRPJCRen et SetEtatTraitementRig) : un renvoi les accepte et leur donne la prochaine audience de
    /// l'instance ; un jugement sur le siège, une mise en délibéré ou un prononcé les rejette avec son motif ; un autre code ne répond pas. État « 2 »,
    /// traité par le greffe : ce que le programme d'échange enverrait. L'ENVOI RESTE ÉTEINT, la V3 n'a pas de programme d'échange avec les avocats.
    /// L'historique (DEMAT_RPJC_REN_HISTO) prend une ligne par réponse (DematRPJCRen.Sauve). Rend « acceptée » / « rejetée » par demande.
    /// </summary>
    private static async Task<List<TraceGeste>> RepondreRenvoisAsync(GesteEnCours geste, Appel a, CodePlumitif code, CancellationToken ct)
    {
        var traces = new List<TraceGeste>();
        if (code.Vide || a.DateAudience is not { } audience) return traces;
        (bool Accepte, string? Motif, string? Observation)? reponse =
            code.Renvoi ? (true, null, null)
            : code.Delibere && code.Prononce ? (false, "JUGEMENTSIEGE", null)
            : code.Delibere || code.Repousse ? (false, "MISEDELIBERE", null)
            : code.Prononce ? (false, "DIVERS", "jugement rendu") : null;
        if (reponse is not { } rep || !(await RelancesRsurv.ColonnesAsync(geste, "v2.DEMAT_RPJC_REN", ct)).Contains("RPJCR_ETAT_TRAITEMENT_RIG")) return traces;
        var demandes = new List<int>();
        await using (var r = await geste.LireAsync("""
            SELECT RPJCR_ID_RPJCR FROM v2.DEMAT_RPJC_REN WHERE RPJCR_NUMERO_AFFAIRE = @role AND RPJCR_DATE_AUDIENCE_INITIALE >= @jour
              AND RPJCR_DATE_AUDIENCE_INITIALE < DATEADD(day, 1, @jour) AND ISNULL(RPJCR_ETAT_TRAITEMENT_RIG, '') = '' ORDER BY RPJCR_ID_RPJCR
            """, ct, new SqlParameter("@role", a.Role), new SqlParameter("@jour", audience.Date)))
            while (await r.ReadAsync(ct)) demandes.Add(Convert.ToInt32(r[0], CultureInfo.InvariantCulture));
        if (demandes.Count == 0) return traces;
        (int Id, DateTime Date)? suivante = null;
        await using (var r = await geste.LireAsync("""
            SELECT TOP (1) au.Id, au.DateAudience FROM pcol.AppelAffaire AS aa JOIN pcol.Audience AS au ON au.Id = aa.IdAudience
            WHERE aa.IdInstance = @i AND au.DateAudience > @jour ORDER BY aa.NumeroOrdre
            """, ct, new SqlParameter("@i", a.IdInstance), new SqlParameter("@jour", geste.Maintenant.Date)))
            if (await r.ReadAsync(ct)) suivante = (r.GetInt32(0), FormeLigne.DateDe(r, "DateAudience")!.Value.Date);
        foreach (var id in demandes)
        {
            SqlParameter P(string nom, object? valeur, System.Data.SqlDbType type) => new(nom, type) { Value = valeur ?? DBNull.Value };
            var choisie = rep.Accepte ? suivante : null;
            var prononce = rep.Motif == "MISEDELIBERE" ? suivante?.Date : null;
            await geste.EcrireAsync("""
                UPDATE v2.DEMAT_RPJC_REN SET RPJCR_ETAT = '2', RPJCR_ETAT_TRAITEMENT_RIG = @etat, RPJCR_DATE_TRAITEMENT_RIG = @le, RPJCR_USER_TRAITEMENT_RIG = @agent, RPJCR_USER_EN_COURS = NULL,
                    RPJCR_CODE_REJET_RIG = @motif, RPJCR_MOTIF_REJET_RIG = @observation, RPJCR_ID_AUDIENCE_CHOISIE = @audience, RPJCR_DATE_PRONONCE_REJET_RIG = ISNULL(@prononce, RPJCR_DATE_PRONONCE_REJET_RIG)
                WHERE RPJCR_ID_RPJCR = @id
                """, ct, new SqlParameter("@etat", rep.Accepte ? "A" : "R"), new SqlParameter("@le", geste.Maintenant), new SqlParameter("@agent", geste.Agent.CompteWindows),
                P("@motif", rep.Motif, System.Data.SqlDbType.VarChar), P("@observation", rep.Observation, System.Data.SqlDbType.VarChar), P("@audience", choisie?.Id, System.Data.SqlDbType.Int),
                P("@prononce", prononce, System.Data.SqlDbType.DateTime), new SqlParameter("@id", id));
            await geste.InsererAsync("v2.DEMAT_RPJC_REN_HISTO", "RPJCRH_ID_RPJCRH", new Dictionary<string, object?>
            {
                ["RPJCRH_ID_RPJCR"] = id, ["RPJCRH_ETAT_TRAITEMENT_RIG"] = rep.Accepte ? "A" : "R", ["RPJCRH_DATE_TRAITEMENT_RIG"] = geste.Maintenant,
                ["RPJCRH_USER_TRAITEMENT_RIG"] = geste.Agent.CompteWindows, ["RPJCRH_DATE_RENVOI"] = choisie?.Date,
            }, ct);
            traces.Add(new("affaire", $"la demande de renvoi d'avocat {id} du rôle {a.Role}", id.ToString(CultureInfo.InvariantCulture), "a modifie", null,
                new { Reponse = rep.Accepte ? "acceptée" : "rejetée", rep.Motif, Audience = choisie is { } c ? FormeLigne.DateFiche(c.Date) : null, Envoi = "éteint" }));
        }
        return traces;
    }
}
