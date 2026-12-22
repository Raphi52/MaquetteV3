using System.Globalization;
using Microsoft.Data.SqlClient;
using RigV3.Contrats.EcransGeneres;
using RigV3.Contrats.Socle;
using RigV3.Serveur.Socle.EcransGeneres;

namespace RigV3.Serveur.Socle.Impression;

/// <summary>
/// SED-007 -- LIBERER SES IMPRESSIONS EN ATTENTE SUR L'IMPRIMANTE PARTAGEE DU GREFFE (lot 13 du plan-78e3a1ea). Quand le greffe a PaperCut, un
/// agent peut RETENIR ses impressions sur une imprimante partagee : elles attendent dans commun.PAPERCUT (ImprimeurGroupes) et ne sortent que
/// quand il les libere, devant l'imprimante.
///
/// SOURCES (ancien RIG) : la « File d'impression » (RIG\DLL\Processus\PROC_PAPERCUT, retiree du menu le 03/12/2026, ses regles reprises ici) et
/// Papercut (Outils\DLL\RigMetierService\RigTools\Papercut.cs) :
///   - PAPERCUT ACTIF : « Papercut n'est pas actif pour le moment. » quand le reglage PAPERCUT_ACTIF du greffe ne vaut pas 1 (FORM_PAPERCUT.cs:30-34) ;
///   - MES IMPRESSIONS : celles de l'agent sur une imprimante, avec un fichier, dans l'ordre (PPC_NUM_ORDRE, PPC_DATE_CREATION) ; en attente =
///     ni imprimee (PPC_DATE_IMPRESSION) ni ecartee (PPC_NE_PAS_IMPRIMER) (Papercut.GetPapercutByNomImpUser, :43-56 ; AImprimerDeNouveau, :9-16) ;
///     les imprimantes ou il retient : sa preference IMPRIMANTE_PAPERCUT_&lt;IMPRIMANTE&gt; (FORM_SKIN_ACCUEIL_PARAM._LoadParamPapercut, :280-300) ;
///   - LIBERER (FORM_PAPERCUT._Imprimer, :96-131) : le nom de l'imprimante et de l'agent requis (« Le nom de l'imprimante n'est pas défini. ») ;
///     une impression deja sortie dans la selection demande confirmation (« Un document déjà imprimé va l'être à nouveau, souhaitez-vous imprimer
///     quand même la sélection ? », :67-71) ; puis, pour TOUTES les impressions de l'agent sur cette imprimante, les choisies redeviennent a
///     imprimer (date d'impression videe) et les autres sont ecartees (PPC_NE_PAS_IMPRIMER) ; le service imprime alors celles a imprimer
///     (ClientImpression.ImprimePapercut -> PrintPapercut.exe) et pose leur date d'impression. Le travail est un « Impression papercut »
///     (ServiceImpression.svc.cs:83-104). La V3 imprime aussitot, sur l'imprimante physique (simulee en developpement : ImprimanteFichier).
/// CONTROLES AJOUTES PAR LA V3 (nommes) : aucune impression choisie (RIG v2 ne fait rien, sans le dire) ; une impression qui n'est pas a l'agent
/// sur cette imprimante (RIG v2 ne la lui montre pas).
/// </summary>
internal static class RetenuesPaperCut
{
    /// <summary>Le titre du travail de liberation (ServiceImpression.svc.cs:102).</summary>
    internal const string TitreTravail = "Impression papercut";

    /// <summary>Au plus autant d'impressions deja sorties relues (les en attente le sont toutes).</summary>
    internal const int Sorties = 50;

    // ------------------------------------------------------------------ lecture

    internal static async Task<ImpressionsEnAttente> LireAsync(SqlConnection cn, string compte, bool actif, bool estAmitel, CancellationToken ct)
    {
        if (!actif) return new ImpressionsEnAttente(false, MessagesImpression.PaperCutInactif, [], []);
        var impressions = new List<ImpressionEnAttente>();
        await using (var cmd = new SqlCommand("""
            SELECT PPC_ID_PPC, PPC_NOM_IMPRIMANTE, PPC_TITRE_LOT, PPC_TITRE, PPC_DATE_CREATION, PPC_NB_DOCUMENTS, PPC_NB_FEUILLES, PPC_DATE_IMPRESSION,
                   PPC_NE_PAS_IMPRIMER, CONVERT(bit, CASE WHEN PPC_DATE_IMPRESSION IS NULL AND PPC_NE_PAS_IMPRIMER = 0 THEN 1 ELSE 0 END) AS EnAttente
            FROM commun.PAPERCUT WHERE PPC_UTILISATEUR = @u AND PPC_FICHIER IS NOT NULL
            ORDER BY EnAttente DESC, PPC_NOM_IMPRIMANTE, PPC_NUM_ORDRE, PPC_DATE_CREATION
            """, cn))
        {
            cmd.Parameters.AddWithValue("@u", ImprimeurGroupes.Borne(compte, 35));
            await using var r = await cmd.ExecuteReaderAsync(ct);
            var sorties = 0;
            while (await r.ReadAsync(ct))
            {
                if (!r.GetBoolean(9) && ++sorties > Sorties) continue;
                impressions.Add(new ImpressionEnAttente(r.GetInt32(0), r.GetString(1).Trim(), r.GetString(2).Trim(), r.GetString(3).Trim(), r.GetDateTime(4),
                                                        r.GetInt32(5), r.GetInt32(6), r.IsDBNull(7) ? null : r.GetDateTime(7), r.GetBoolean(8)));
            }
        }
        // Les imprimantes partagees proposees : les imprimantes physiques des imprimantes d'edition du greffe (hors celles d'Amitel pour un agent du
        // greffe, _GetAllImprimantes :304-311), et celles ou l'agent a deja des impressions.
        var preferences = new Dictionary<string, string>(StringComparer.Ordinal);
        await using (var cmd = new SqlCommand("""
            SELECT p.Nom, p.Valeur FROM soc.Preference AS p JOIN soc.Compte AS c ON c.Id = p.IdCompte
            WHERE c.CompteWindows = @c AND p.Nom LIKE 'IMPRIMANTE[_]PAPERCUT[_]%'
            """, cn))
        {
            cmd.Parameters.AddWithValue("@c", compte);
            await using var r = await cmd.ExecuteReaderAsync(ct);
            while (await r.ReadAsync(ct)) preferences[r.GetString(0)] = r.GetString(1).Trim();
        }
        var physiques = new List<string>();
        await using (var cmd = new SqlCommand($"""
            SELECT DISTINCT LTRIM(RTRIM(IMPED_NOM_PHYSIQUE)) FROM v2.IMPRIMANTE_EDITION
            WHERE ISNULL(IMPED_NOM_PHYSIQUE, '') <> '' {(estAmitel ? "" : "AND ISNULL(IMPED_ONLY_AMITEL, 0) = 0")}
            """, cn))
        await using (var r = await cmd.ExecuteReaderAsync(ct))
            while (await r.ReadAsync(ct)) physiques.Add(r.GetString(0));
        foreach (var i in impressions) if (!physiques.Contains(i.Imprimante, StringComparer.OrdinalIgnoreCase)) physiques.Add(i.Imprimante);
        var imprimantes = physiques.OrderBy(p => p, StringComparer.OrdinalIgnoreCase)
            .Select(p => new ImprimantePartagee(p, Retient(preferences.GetValueOrDefault(ImprimeurGroupes.Borne(RoutesImpression.PreferenceRetenue(p), 60))),
                                                impressions.Count(i => i.Imprimante.Equals(ImprimeurGroupes.Borne(p, 32), StringComparison.OrdinalIgnoreCase)
                                                                       && i.Imprimee is null && !i.NePasImprimer)))
            .ToArray();
        return new ImpressionsEnAttente(true, null, imprimantes, [.. impressions]);
    }

    /// <summary>La valeur d'une preference de retenue : « 1 » (ou son JSON) retient.</summary>
    private static bool Retient(string? valeur) => valeur is "1" or "\"1\"" or "true";

    // ------------------------------------------------------------------ liberer

    private sealed record Retenu(int Id, string Titre, DateTime? Imprimee, int Documents, int Feuilles);

    internal static async Task<IssueGeste> LibererAsync(GesteEnCours geste, string codeGreffe, LiberationImpressions demande, ImprimeurGroupes.Contexte contexte,
                                                        CancellationToken ct)
    {
        if (!contexte.PaperCutActif) return IssueGeste.Refuser(MessagesImpression.PaperCutInactif);
        var imprimante = ImprimeurGroupes.Borne((demande.Imprimante ?? "").Trim(), 32);
        if (imprimante.Length == 0) return IssueGeste.Refuser(MessagesImpression.SansImprimante);
        var choisies = (demande.Ids ?? []).Distinct().ToHashSet();
        if (choisies.Count == 0) return IssueGeste.Refuser($"Aucune impression choisie sur « {imprimante} » : rien ne sort.");
        var compte = ImprimeurGroupes.Borne(geste.Agent.CompteWindows, 35);

        // Toutes les impressions de l'agent sur cette imprimante, deja sorties comprises (GetPapercutByNomImpUser(..., dontDejaImprimes: true)).
        var siennes = new List<Retenu>();
        await using (var r = await geste.LireAsync("""
            SELECT PPC_ID_PPC, PPC_TITRE, PPC_DATE_IMPRESSION, PPC_NB_DOCUMENTS, PPC_NB_FEUILLES FROM commun.PAPERCUT WITH (UPDLOCK, ROWLOCK)
            WHERE PPC_FICHIER IS NOT NULL AND PPC_UTILISATEUR = @u AND PPC_NOM_IMPRIMANTE = @i ORDER BY PPC_NUM_ORDRE, PPC_DATE_CREATION
            """, ct, new SqlParameter("@u", compte), new SqlParameter("@i", imprimante)))
            while (await r.ReadAsync(ct))
                siennes.Add(new Retenu(r.GetInt32(0), r.GetString(1).Trim(), r.IsDBNull(2) ? null : r.GetDateTime(2), r.GetInt32(3), r.GetInt32(4)));
        var etrangeres = choisies.Where(id => siennes.All(s => s.Id != id)).ToArray();
        if (etrangeres.Length > 0)
            return IssueGeste.Refuser($"L'impression n° {string.Join(", ", etrangeres)} n'est pas une des vôtres sur « {imprimante} » : rien ne sort.",
                                      [.. etrangeres.Select(id => IssueGeste.Ligne(id.ToString(CultureInfo.InvariantCulture), $"Pas une de vos impressions sur « {imprimante} »."))]);
        if (!demande.Reimprimer && siennes.Any(s => choisies.Contains(s.Id) && s.Imprimee is not null)) return IssueGeste.Refuser(MessagesImpression.DejaImprimee);

        // La selection : les choisies a imprimer (date videe), les autres ecartees.
        foreach (var s in siennes)
            await geste.EcrireAsync("""
                UPDATE commun.PAPERCUT SET PPC_NE_PAS_IMPRIMER = @ecartee, PPC_DATE_IMPRESSION = CASE WHEN @ecartee = 0 THEN NULL ELSE PPC_DATE_IMPRESSION END
                WHERE PPC_ID_PPC = @id
                """, ct, new SqlParameter("@ecartee", !choisies.Contains(s.Id)), new SqlParameter("@id", s.Id));

        // Le service : chaque impression a imprimer sort, dans l'ordre, et recoit sa date d'impression.
        var sorties = new List<string>();
        var aImprimer = siennes.Where(s => choisies.Contains(s.Id)).ToList();
        foreach (var s in aImprimer)
        {
            byte[] pdf;
            await using (var r = await geste.LireAsync("SELECT PPC_FICHIER FROM commun.PAPERCUT WHERE PPC_ID_PPC = @id", ct, new SqlParameter("@id", s.Id)))
            {
                await r.ReadAsync(ct);
                pdf = (byte[])r[0];
            }
            try { sorties.Add(await contexte.Imprimante.ImprimerAsync(imprimante, $"{TitreTravail} {s.Titre}", pdf, geste.Maintenant, ct)); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                return IssueGeste.Refuser($"L'imprimante « {imprimante} » n'a pas pris « {s.Titre} » : {ex.Message} Rien n'est marqué imprimé.");
            }
            await geste.EcrireAsync("UPDATE commun.PAPERCUT SET PPC_DATE_IMPRESSION = @d WHERE PPC_ID_PPC = @id", ct,
                new SqlParameter("@d", geste.Maintenant), new SqlParameter("@id", s.Id));
        }
        var travail = await geste.InsererAsync("commun.TRAVAIL_IMPRESSION", "TRVIMPR_ID", new Dictionary<string, object?>
        {
            ["TRVIMPR_DESCRIPTION_LOT"] = $"<DescriptionLotV3><ImpressionPapercut>true</ImpressionPapercut><NomImprimante>{System.Security.SecurityElement.Escape(imprimante)}</NomImprimante>"
                                         + $"<Papercut>{string.Join(",", aImprimer.Select(s => s.Id))}</Papercut>"
                                         + (sorties.Count > 0 ? $"<Sortie>{System.Security.SecurityElement.Escape(sorties[^1])}</Sortie>" : "") + "</DescriptionLotV3>",
            ["TRVIMPR_NOM_IMPRIMANTE"] = imprimante, ["TRVIMPR_DATE_SOUMISSION"] = geste.Maintenant, ["TRVIMPR_DATE_DEBUT_ETAPE"] = geste.Maintenant,
            ["TRVIMPR_DATE_FIN"] = geste.Maintenant, ["TRVIMPR_STATUS"] = ImprimeurGroupes.Reussie, ["TRVIMPR_NB_FICHIERS"] = aImprimer.Count,
            ["TRVIMPR_NB_FICHIERS_RECUPERES"] = aImprimer.Count, ["TRVIMPR_NB_PAGES"] = aImprimer.Sum(s => s.Feuilles),
            ["TRVIMPR_NB_FICHIERS_IMPRIMES"] = aImprimer.Count, ["TRVIMPR_TIMEOUT_ETAPE"] = false,
            ["TRVIMPR_MACHINE_SERVEUR"] = ImprimeurGroupes.Borne(Environment.MachineName, 20), ["TRVIMPR_UTILISATEUR"] = compte,
            ["TRVIMPR_CODE_GREFFE"] = ImprimeurGroupes.Borne(codeGreffe, 20), ["TRVIMPR_TITRE"] = TitreTravail, ["TRVIMPR_PROGRAMME_EMETTEUR"] = ImprimeurGroupes.Programme,
        }, ct);
        var ecartees = siennes.Count - aImprimer.Count;
        var traces = aImprimer.Select(s => new TraceGeste("demande", ImprimeurGroupes.Borne($"l'impression retenue « {s.Titre} »", 120),
                                                          s.Id.ToString(CultureInfo.InvariantCulture), "a modifie",
                                                          new { Imprimee = s.Imprimee }, new { Imprimee = geste.Maintenant, Imprimante = imprimante, Travail = travail }))
                              .ToArray();
        var n = aImprimer.Count;
        return IssueGeste.Ecrit($"{(n > 1 ? $"{n} impressions libérées" : $"« {aImprimer[0].Titre} » libérée")} sur « {imprimante} » ({contexte.Imprimante.Nature})."
                                + (ecartees == 0 ? "" : $" {ecartees} autre(s) impression(s) écartée(s) : elles ne sortiront pas."),
                                [.. aImprimer.Select(s => s.Id.ToString(CultureInfo.InvariantCulture))], traces);
    }
}
