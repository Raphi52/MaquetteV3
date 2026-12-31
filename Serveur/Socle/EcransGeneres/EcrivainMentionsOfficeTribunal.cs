using System.Globalization;
using Microsoft.Data.SqlClient;
using RigV3.Contrats.EcransGeneres;
using RigV3.Serveur.Socle.EcransMain;

namespace RigV3.Serveur.Socle.EcransGeneres;

/// <summary>
/// « Mentions d'office du tribunal » (PROC_EDI_MOF) : inscrire au registre les mentions et radiations d'office qu'un évènement de procédure collective
/// demande. Lot 9 du plan-9ec7f16d, 23/12/2026. Lignes : LecteurMentionsOfficeTribunal.cs.
///
/// SOURCE (ancien RIG) : un évènement validé pose une ligne EDI_MOF (MentionsOfficeV2.EcrireAsync, déjà dans la V3). RIG v2 l'extrayait chaque jour à 16 h
/// en fichier XML (Edi\DLL\EdiMetier\EdiMofRofPc\EdiMofRofPcEdiSortant.cs), que son robot saisissait dans le processus EDI_MOF ou EDI_ROF du moteur
/// VB6 (étapes E_RCS_X, 1GDMN1, 1RDOSROX, 2RMOB_EDI, RM0_EDI_MR, 9POSTMOEDI). La V3 lit la ligne et écrit la formalité, sans fichier ni robot :
///   - LES LIGNES À PASSER (_MofRofPcAExtraire) : non générées, évènement non supprimé, date d'effet échue ; par numéro de gestion, date, id ;
///   - LE TYPE (ConstruireFichier) : « C » une mention (EDI_MOF) ; « R » une radiation (EDI_ROF), ou une mention si le dossier est déjà radié ;
///     « CR » une mention puis, si le dossier n'est pas radié, une radiation dont l'évènement est celui de la mention, « R » à la place de sa première
///     lettre s'il existe (MOIA -> ROIA), sinon RAUTR ;
///   - L'ÉVÈNEMENT ET LA MENTION (_CreerFichierXmlMOF) : ceux du code d'évènement de procédure (CODE_EVE_PRO), MOPC et OBSPC à défaut ; le texte de la ligne,
///     précédé de « Radiation suite au » pour une radiation ;
///   - CONTRÔLES (MofRofIntegrationMetier.Integrer ; ULT_0VEDIMOF.cls) : dossier trouvé, évènement trouvé, dossier de la procédure (débiteur, ou autre
///     débiteur), pas déjà inscrit pour CE dossier et cet évènement (les chronos déjà posés sur l'évènement) ;
///   - LA FORMALITÉ (FormaliteOfficeV2.CreerAsync) : action, inscription M ou R, évènement, passage CFE, mention, jugement et durée d'une interdiction ;
///   - LE DOSSIER : date de mise à jour, à envoyer à l'INPI (ULT_INPI_MODOF) ; une radiation : état 5, radié LE JOUR du traitement (55 radiations sur 55 dont
///     l'effet est antérieur, RIG_DEV depuis 2025), et l'action de fin sur le seul établissement référent (ULT_9IDACT_FIN.cs ; 663 sur 664), sans le fermer :
///     le portage C# de l'intégration (MofRofIntegrationMetier._FermerEtablissements) ferme les autres, mais son auteur l'y dit « à trancher » et aucune
///     radiation de RIG_DEV ne le montre ;
///   - LES ÉDITIONS, différées : l'extrait (KBISXML_1_PDF, rang 1) et le certificat (EDINSOFF_1_IMP d'une mention, EDINSOFF_2_IMP d'une radiation, rang 2). Le
///     nombre et le différé sont ceux que RIG v2 a écrits depuis 2025 (mention : 1 et 1, tout différé ; radiation : extrait immédiat, 2 certificats
///     différés), ou ceux des réglages EDIMOFROF_* du greffe quand il les a (créés le 30/06/2026), la clé « _MOF » ou « _ROF » d'abord ;
///   - L'ÉVÈNEMENT DE PROCÉDURE (ULT_9GEVPROC.cls) : enregistré, son chrono ajouté à la suite des autres ; la ligne EDI_MOF générée, à la date du jour.
/// LE PASSAGE AUTOMATIQUE de RIG v2, chaque jour à 16 h : Serveur\Socle\Echanges\MentionsOfficeAutomatiques.cs joue ce geste sur chaque ligne due.
/// NON REPRIS : la liasse XML du centre de formalités (EMISCFE), comme les autres formalités de la V3 ; les courriels d'erreur à la hotline (le refus est à l'écran).
/// </summary>
internal sealed class EcrivainMentionsOfficeTribunal : IEcrivainEcran
{
    public string Procedure => "PROC_EDI_MOF";
    public string Ecran => "Mentions d'office du tribunal";
    public IReadOnlyCollection<TypeGeste> Gestes { get; } = [TypeGeste.Agir];

    /// <summary>Le geste du descripteur, au mot près.</summary>
    internal const string Inscrire = "Inscrire au registre";

    internal const string Mention = "EDI_MOF", Radiation = "EDI_ROF";

    /// <summary>Les lignes qu'une mention d'office attend (EdiMofRofPcEdiSortant._MofRofPcAExtraire) ; l'alias est « m ».</summary>
    internal const string AInscrire = "ISNULL(m.EDIMOF_XML_GENERE, 0) = 0 AND ISNULL(m.EDIMOF_EP_SUPPRIME, 0) = 0 AND m.EDIMOF_DATE_EFFET <= @maintenant";

    internal sealed record Attente(int Id, string Gestion, string NumeroPc, int IdEvenement, string Code, DateTime Effet, string Type, string Texte,
        DateTime? Jugement, int? Mois);

    /// <summary>Une formalité à écrire : son processus, son évènement et sa mention au registre, son texte.</summary>
    internal sealed record AEcrire(string Processus, string Evenement, string Mention, string Texte)
    {
        /// <summary>L'inscription d'une radiation est de type R, même demandée pour un dossier déjà radié (EDI_MOF d'évènement ROIA : 77 sur 77 depuis 2025).</summary>
        public string Type { get; } = Processus == Radiation || Evenement.StartsWith("RO", StringComparison.Ordinal) || Evenement == "RAUTR" ? "R" : "M";
    }

    public async Task<IssueGeste> JouerAsync(GesteEnCours geste, CancellationToken ct)
    {
        if (geste.Demande.Nom != Inscrire) return IssueGeste.Refuser($"Geste inconnu de l'écran « {Ecran} » : {geste.Demande.Nom}.");
        var ids = geste.Demande.Ids.Select(i => int.TryParse(i, NumberStyles.None, CultureInfo.InvariantCulture, out var n) ? n : 0).Where(n => n > 0).Distinct().ToArray();
        if (ids.Length == 0) return IssueGeste.Refuser("Cochez au moins une mention à inscrire au registre.");

        var lignes = await AttentesAsync(geste, ids, ct);
        var erreurs = ids.Except(lignes.Select(l => l.Id)).Select(id => IssueGeste.Ligne(id.ToString(CultureInfo.InvariantCulture),
            "Cette mention n'attend plus : elle est déjà inscrite, son évènement est supprimé, ou sa date d'effet n'est pas arrivée.")).ToList();
        var (traces, faites, ecrites) = (new List<TraceGeste>(), new List<string>(), new List<string>());
        foreach (var ligne in lignes)
        {
            var cle = ligne.Id.ToString(CultureInfo.InvariantCulture);
            // Tous les contrôles de la ligne avant sa première écriture : une ligne refusée n'arrête pas les autres.
            var (dossier, evenement, motif) = await ControlerAsync(geste, ligne, ct);
            List<AEcrire> formalites = [];
            if (motif is null)
            {
                formalites = await FormalitesAsync(geste, ligne, await RadieAsync(geste, dossier!.Id, ct), ct);
                foreach (var f in formalites)
                    motif ??= await FormaliteOfficeV2.ControlerAsync(geste, f.Mention, f.Evenement, ct)
                              ?? (await DejaInscriteAsync(geste, f.Processus == Radiation ? evenement!.Value.Rof : evenement!.Value.Mof, dossier.Id, f.Type, ct)
                                  ? $"{(f.Processus == Radiation ? "Radiation" : "Mention")} d'office déjà inscrite au dossier {FormeLigne.NumeroGestion(ligne.Gestion)} pour cet évènement." : null);
            }
            if (motif is not null) { erreurs.Add(IssueGeste.Ligne(cle, motif)); continue; }

            foreach (var f in formalites)
            {
                var (message, trace, refus) = await EcrireAsync(geste, ligne, dossier!, f, ct);
                // Un numéro refusé (compteur absent ou plein) arrête tout : le socle annule la transaction.
                if (refus is not null) return IssueGeste.Refuser(refus);
                faites.Add(message!);
                traces.Add(trace!);
            }
            await geste.EcrireAsync("UPDATE v2.EDI_MOF SET EDIMOF_XML_GENERE = 1, EDIMOF_DATE_EXTRACTION = @m WHERE EDIMOF_ID_EDIMOF = @id", ct,
                new SqlParameter("@m", geste.Maintenant), new SqlParameter("@id", ligne.Id));
            ecrites.Add(cle);
        }
        if (ecrites.Count == 0) return IssueGeste.Refuser([.. erreurs]);
        var resume = $"{faites.Count} formalité{(faites.Count > 1 ? "s" : "")} d'office inscrite{(faites.Count > 1 ? "s" : "")} au registre : {string.Join(" ; ", faites)}.";
        if (erreurs.Count > 0) resume += $" {erreurs.Count} mention{(erreurs.Count > 1 ? "s" : "")} non inscrite{(erreurs.Count > 1 ? "s" : "")} : voir la ligne en rouge.";
        return new IssueGeste.Fait(resume, [.. traces], [.. ecrites]) { Erreurs = [.. erreurs], Avertissement = erreurs.Count > 0 };
    }

    /// <summary>Les lignes <paramref name="ids"/> qui attendent encore, dans l'ordre de RIG v2 : numéro de gestion, date d'effet, identifiant.</summary>
    internal static async Task<List<Attente>> AttentesAsync(GesteEnCours geste, int[] ids, CancellationToken ct)
    {
        var lignes = new List<Attente>();
        await using (var r = await geste.LireAsync($"""
            SELECT m.EDIMOF_ID_EDIMOF, m.EDIMOF_NUM_GESTION, m.EDIMOF_NUM_PC, m.EDIMOF_ID_EVEPRO, m.EDIMOF_CODE_EVE_PRO, m.EDIMOF_DATE_EFFET, m.EDIMOF_TYPE_MOF,
                   m.EDIMOF_TEXTE_MOF, m.EDIMOF_DATE_JUGEMENT, m.EDIMOF_DUREE_MENTION
            FROM v2.EDI_MOF AS m WITH (UPDLOCK) WHERE m.EDIMOF_ID_EDIMOF IN ({string.Join(", ", ids)}) AND {AInscrire}
            ORDER BY m.EDIMOF_NUM_GESTION, m.EDIMOF_DATE_EFFET, m.EDIMOF_ID_EDIMOF
            """, ct, new SqlParameter("@maintenant", geste.Maintenant)))
            while (await r.ReadAsync(ct))
                lignes.Add(new Attente(r.GetInt32(0), FormeLigne.Texte(r, "EDIMOF_NUM_GESTION"), FormeLigne.Texte(r, "EDIMOF_NUM_PC"), r.GetInt32(3),
                    FormeLigne.Texte(r, "EDIMOF_CODE_EVE_PRO"), FormeLigne.DateDe(r, "EDIMOF_DATE_EFFET") ?? geste.Maintenant.Date,
                    FormeLigne.Texte(r, "EDIMOF_TYPE_MOF"), r.GetString(7), FormeLigne.DateDe(r, "EDIMOF_DATE_JUGEMENT"),
                    int.TryParse(FormeLigne.Texte(r, "EDIMOF_DUREE_MENTION"), NumberStyles.None, CultureInfo.InvariantCulture, out var mois) && mois > 0 ? mois : null));
        return lignes;
    }

    /// <summary>Le dossier, l'évènement et la procédure de la ligne (MofRofIntegrationMetier.Integrer, 1, 2 et 2a) ; le motif du refus sinon.</summary>
    private static async Task<(FormaliteOfficeV2.Dossier? Dossier, (string Mof, string Rof)? Evenement, string? Motif)> ControlerAsync(GesteEnCours geste, Attente l, CancellationToken ct)
    {
        int? idDossier = null;
        await using (var r = await geste.LireAsync("SELECT TOP (1) Id FROM rcs.Dossier WHERE Genre = 'Rcs' AND NumeroGestion = @g ORDER BY Id", ct, new SqlParameter("@g", l.Gestion)))
            if (await r.ReadAsync(ct)) idDossier = r.GetInt32(0);
        if (idDossier is null || await FormaliteOfficeV2.DossierAsync(geste, idDossier.Value, ct) is not { } dossier)
            return (null, null, $"Dossier RCS introuvable pour le numéro de gestion « {l.Gestion} ».");
        int? procedure;
        (string, string) chronos;
        await using (var r = await geste.LireAsync("""
            SELECT IdProcedure AS EVNPR_ID_PRCLL, NumeroMention AS EVNPR_NUM_CHRONO_MOF, NumeroRadiation AS EVNPR_NUM_CHRONO_ROF FROM pcol.Evenement WITH (UPDLOCK) WHERE Id = @e
            """, ct, new SqlParameter("@e", l.IdEvenement)))
        {
            if (!await r.ReadAsync(ct)) return (null, null, $"L'évènement de procédure {l.IdEvenement} de la mention est introuvable.");
            procedure = r["EVNPR_ID_PRCLL"] as int?;
            chronos = (FormeLigne.Texte(r, "EVNPR_NUM_CHRONO_MOF"), FormeLigne.Texte(r, "EVNPR_NUM_CHRONO_ROF"));
        }
        if (procedure is { } pc)
            await using (var r = await geste.LireAsync("""
                SELECT 1 FROM pcol.ProcedureCollective WHERE Id = @p AND IdDossier = @d
                UNION ALL SELECT 1 FROM pcol.DebiteurEtendu WHERE IdProcedure = @p AND IdDossier = @d
                """, ct, new SqlParameter("@p", pc), new SqlParameter("@d", dossier.Id)))
                if (!await r.ReadAsync(ct))
                    return (null, null, $"Le dossier {FormeLigne.NumeroGestion(l.Gestion)} n'appartient pas à la procédure {l.NumeroPc} de l'évènement.");
        return (dossier, chronos, null);
    }

    private static async Task<bool> RadieAsync(GesteEnCours geste, int idDossier, CancellationToken ct)
    {
        await using var r = await geste.LireAsync("SELECT DateRadiation FROM rcs.Dossier WHERE Id = @d", ct, new SqlParameter("@d", idDossier));
        return await r.ReadAsync(ct) && FormeLigne.DateDe(r, "DateRadiation") is not null;
    }

    /// <summary>Les formalités d'une ligne : son type, l'évènement et la mention de son code (ConstruireFichier, _CreerFichierXmlMOF).</summary>
    internal static async Task<List<AEcrire>> FormalitesAsync(GesteEnCours geste, Attente l, bool radie, CancellationToken ct)
    {
        var (evenement, mention) = ("MOPC", "OBSPC");
        await using (var r = await geste.LireAsync("""
            SELECT TypeEvenementRegistre AS R_CODEEVEPRO_CODE_EVENEMENT_RCS, CodeMention AS R_CODEEVEPRO_CODE_MENTION FROM pcol.TypeEvenement WHERE Code = @c
            """, ct, new SqlParameter("@c", l.Code)))
            if (await r.ReadAsync(ct))
            {
                if (FormeLigne.Texte(r, "R_CODEEVEPRO_CODE_EVENEMENT_RCS").Trim() is { Length: > 0 } e) evenement = e;
                if (FormeLigne.Texte(r, "R_CODEEVEPRO_CODE_MENTION").Trim() is { Length: > 0 } m) mention = m;
            }
        var formalites = new List<AEcrire>();
        if (l.Type != "R" || radie) formalites.Add(new AEcrire(Mention, evenement, mention, l.Texte));
        if (radie || l.Type is not ("R" or "CR")) return formalites;
        if (l.Type == "CR")
        {
            var radiation = "R" + evenement[1..];
            evenement = await RelancesRsurv.Scalaire(geste, "SELECT COUNT(*) FROM rcs.TypeEvenementRegistre WHERE Code = @c", ct, new SqlParameter("@c", radiation)) is 0 ? "RAUTR" : radiation;
        }
        formalites.Add(new AEcrire(Radiation, evenement, mention, "Radiation suite au " + l.Texte));
        return formalites;
    }

    /// <summary>CE dossier a-t-il déjà son inscription pour cet évènement (MofRofIntegrationMetier._DossierDejaTraite) : un évènement de plusieurs débiteurs
    /// porte plusieurs chronos, « F26/009870;F26/009871 ».</summary>
    private static async Task<bool> DejaInscriteAsync(GesteEnCours geste, string chronos, int idDossier, string type, CancellationToken ct)
    {
        var liste = chronos.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        if (liste.Length == 0) return false;
        await using var r = await geste.LireAsync($"""
            SELECT TOP (1) 1 FROM rcs.InscriptionRegistre AS i JOIN rcs.Action AS a ON a.IdInscriptionRegistre = i.Id
            WHERE a.IdDossier = @d AND i.TypeInscription = @t AND i.NumeroChrono IN ({string.Join(", ", liste.Select((_, n) => $"@c{n}"))})
            """, ct, [new SqlParameter("@d", idDossier), new SqlParameter("@t", type), .. liste.Select((c, n) => new SqlParameter($"@c{n}", c))]);
        return await r.ReadAsync(ct);
    }

    private static async Task<(string? Message, TraceGeste? Trace, string? Refus)> EcrireAsync(GesteEnCours geste, Attente l, FormaliteOfficeV2.Dossier d, AEcrire a, CancellationToken ct)
    {
        var radiation = a.Processus == Radiation;
        var (idDemande, numero, refusDemande) = await RelancesRsurv.DemandeAsync(geste, d.Id, "EDI_" + a.Processus, l.Gestion, null, null, null, ct, a.Processus);
        if (idDemande is null) return (null, null, refusDemande);
        var (f, refus) = await FormaliteOfficeV2.CreerAsync(geste, new FormaliteOfficeV2.Parametres(idDemande.Value, a.Mention, new Dictionary<string, string>(), a.Processus,
            a.Type, a.Type == "R" || a.Mention is "MORAP" or "MORCE" or "MORDI" or "MORBE" or "MORBD" or "MORNR" or "MORBI", a.Evenement, l.Effet, true, FormaliteOfficeV2.Correspondance.Dossier)
        {
            // Le texte passe par la liasse XML : ses fins de ligne en ressortent en deux caractères.
            Texte = a.Texte.ReplaceLineEndings("\r\n"), DuMoteur = true, TexteAuCfe = true, Jugement = l.Jugement is { } jugement ? (jugement, l.Mois) : null,
        }, d, ct);
        if (f is null) return (null, null, refus);
        await FormaliteOfficeV2.NumerosDeLaDemandeAsync(geste, idDemande.Value, f.Chrono, ct);

        var jour = geste.Maintenant.Date;
        await geste.EcrireAsync($"UPDATE rcs.Dossier SET ModifieLe = @j, EtatInpi = 'AEnvoyer'{(radiation ? ", EtatDossier = '5', DateRadiation = @j" : "")} WHERE Id = @d", ct,
            new SqlParameter("@j", jour), new SqlParameter("@d", d.Id));
        if (radiation && await FormaliteOfficeV2.ReferentAsync(geste, d.Id, ct) is { } referent)
            await geste.EcrireAsync("UPDATE rcs.Etablissement SET IdActionFermeture = @a WHERE Id = @e", ct,
                new SqlParameter("@a", f.IdAction), new SqlParameter("@e", referent.IdEtablissement));

        var editions = await EditionsAsync(geste, idDemande.Value, radiation, ct);
        var colonne = radiation ? "NumeroRadiation" : "NumeroMention";
        // ULT_9GEVPROC : le chrono s'ajoute à ceux des autres débiteurs, dans la limite de la colonne.
        await geste.EcrireAsync($"""
            UPDATE pcol.Evenement SET EstMentionOffice = 1,
                   {colonne} = CASE WHEN ISNULL({colonne}, '') = '' THEN @c
                                    WHEN LEN({colonne}) + LEN(@c) + 1 <= COL_LENGTH('pcol.Evenement', '{colonne}') THEN {colonne} + ';' + @c ELSE {colonne} END
            WHERE Id = @e
            """, ct, new SqlParameter("@c", f.Chrono), new SqlParameter("@e", l.IdEvenement));

        var gestion = FormeLigne.NumeroGestion(d.Numero);
        return ($"{(radiation ? "radiation" : "mention")} d'office {f.Chrono} de {d.SansCivilite}, dossier {gestion} (demande {numero}, {string.Join(" et ", editions)})",
            new TraceGeste("dossier", $"la {(radiation ? "radiation" : "mention")} d'office du dossier {gestion}", d.Id.ToString(CultureInfo.InvariantCulture), "a cree", null,
                new { Demande = numero, Chrono = f.Chrono, Arrivee = f.Arrivee, Liaison = f.Liaison, Evenement = a.Evenement, a.Mention, Procedure = l.NumeroPc, Effet = FormeLigne.Date(l.Effet) }), null);
    }

    /// <summary>L'extrait et le certificat (_AjouterLignesEditions) : voir l'en-tête, « LES ÉDITIONS ».</summary>
    private static async Task<List<string>> EditionsAsync(GesteEnCours geste, int idDemande, bool radiation, CancellationToken ct)
    {
        async Task<string?> Reglage(string code) => (await FacturationV2.ReglageAsync(geste, $"EDIMOFROF_{code}_{(radiation ? "ROF" : "MOF")}", ct) ?? await FacturationV2.ReglageAsync(geste, $"EDIMOFROF_{code}", ct))
            is { Length: > 0 } v ? v : null;
        async Task<int> Entier(string code, int defaut) => int.TryParse(await Reglage(code), NumberStyles.Integer, CultureInfo.InvariantCulture, out var n) ? n : defaut;
        var ecrites = new List<string>();
        var kbis = await Entier("NB_EX_KBIS", 1);
        await LignesEditionV2.AjouterAsync(geste, idDemande, "KBISXML_1_PDF", 1, kbis <= 0 ? "BROUILLON" : await Reglage("IMPRIMANTE_KBIS") ?? "BROUILLON", "sceau-et-signature", ct,
            (short)Math.Max(1, kbis), "SB", rectoVerso: true, differe: await Entier("DIFFERE_KBIS", radiation ? 0 : 1) != 0);
        ecrites.Add("extrait Kbis");
        if (await Entier("NB_EX_CERTIF", radiation ? 2 : 1) is > 0 and var certificats)
        {
            await LignesEditionV2.AjouterAsync(geste, idDemande, radiation ? "EDINSOFF_2_IMP" : "EDINSOFF_1_IMP", 2, await Reglage("IMPRIMANTE_CERTIF"), "sceau-et-signature", ct,
                (short)certificats, differe: await Entier("DIFFERE_CERTIF", 1) != 0);
            ecrites.Add("certificat dans la file des éditions");
        }
        return ecrites;
    }
}
