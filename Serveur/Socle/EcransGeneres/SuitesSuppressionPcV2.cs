using System.Globalization;
using Microsoft.Data.SqlClient;
using RigV3.Contrats.EcransGeneres;
using static RigV3.Serveur.Socle.EcransGeneres.LecteurProceduresCollectives;

namespace RigV3.Serveur.Socle.EcransGeneres;

/// <summary>
/// LES SUITES EDI DE LA SUPPRESSION D'UN ÉVÈNEMENT de la fiche PROC_MPC (lot 48 du plan-0b5d53ce, 10/12/2026 ; « RESTE AU LOT 30c » du lot 30) : ce que
/// RIG v2 écrit, à la sauvegarde de la PC ou de la prévention, pour chaque évènement supprimé (ListeEvenementsProcedureDoDelete, la cible et ses liés).
///
/// SOURCE (ancien RIG) :
///   - PC, l'ÉDITION de suppression des mentions (OPE_PROCEDURE_COLLECTIVE.cs:1013-1052, DoGenererLesEditions) : l'évènement a des mentions d'office
///     (EDI_MOF, EDIMOF_ID_EVEPRO) et la première est déjà générée (EDIMOF_XML_GENERE) -> une édition PRCS_SUPM sur la demande de la modification
///     (CreateDemandeEditionByParametreGeneration, DemandeEdition.cs:2665-2687), libellée « Suppr. EP CODE du jj/mm/aaaa donc suppr. mentions RCS »,
///     paramètres TEXTEBDF (le texte narratif), CODEEP, DATEEP, NUMMOF, NUMROF (EVNPR_NUM_CHRONO_MOF / _ROF), TYPEMENTION, NON_SUPPRESSIBLE « 1 »,
///     CODE_ENTITE_SOURCE « PROC_COLL », VALEUR_ENTITE_SOURCE (la source de la PC), LISTE_ENTITE_DESTINATION (la liste de la PC), non supprimable,
///     libellé source « CODE - jj/mm/aaaa (EP n° N) » (EditionLibelleSource, EvenementProcedure.cs:469-477) ; puis le tableau des éditions la découpe
///     par destinataire coché (EditionsEvenementV2.Decouper, comme les éditions d'un évènement) ;
///   - PC, à la sauvegarde (DoSauver, OPE_PROCEDURE_COLLECTIVE.cs:1121-1172), un évènement SURVENU dont le code de mention (CodeEveProMOF : le code « PP »
///     d'un code « NI » quand il existe, CODE_EVE_PRO.cs:121-129) a un type de mention :
///       . EDI_MOF.EDIMOF_EP_SUPPRIME = 1 de ses mentions, s'il en a, ou si le type est « S » et que le réglage MOF_SI_RADIE est absent ou « 1 », ou
///         que le dossier RCS de la PC est radié ;
///       . l'ANNULATION BANQUE DE FRANCE (EDI_BDF, action « A ») d'un code jugement BDF ni vide ni « 000 », PC non extérieure et numérotée : une ligne
///         pour la PC (son dossier RCS, sinon son non-inscrit) et une par autre débiteur (DEBITEUR_AUTRE) -- date d'insertion, n° de PC, date d'effet =
///         la date de l'évènement, date de cessation de la PC, code BDF, narratif = texte narratif + « » + DesignationAvecCivilite (Metier.cs:350 :
///         la dénomination d'usage d'un inscrit PM, sinon « Mme NOM Prénom née PATRONYME »), n° de gestion (« » sans dossier), type d'entité (M, P,
///         F), SIREN du dossier ou du non-inscrit, code de l'évènement. Un texte narratif vide : RIG v2 n'écrit rien et prévient la hotline par
///         courriel (SendMail) -- la V3 n'envoie pas de courriel, son message le dit à l'agent ;
///   - PC, chaque évènement supprimé, survenu ou non (SupprNotifEtbExt, ProcedureCollective.cs:6199-6240) : chaque NOTIFICATION_JUD_XML de l'évènement
///     reçoit sa notification de suppression -- une copie (NotificationJudXML.CopieNotifExistant, :168-196 : PC, dossier, non-inscrit, affaire, code
///     greffe, type de destinataire, code de l'évènement, texte narratif) sur la demande de la modification, état « 2 » (à envoyer, ETAT_TRAITMENT.cs:20),
///     date de génération et de suppression = maintenant, auteur = « NOM Prénom » de l'agent, l'évènement et la notification supprimés, type « PCS » ;
///     la notification existante est détachée de l'évènement (NTFJUDXML_ID_EVNPR vidé) ;
///   - PRÉVENTION (OPE_PREVENTION.cs:530-568) : EDIMOF_EP_SUPPRIME comme la PC, sans condition de survenu ni de réglage (parametrageMOF_SI_RADIE n'y est
///     jamais lu : nul, :28) ; ni édition ni notification. Son ANNULATION BDF n'est PAS écrite : la requête de RIG v2 colle le type d'entité sans guillemets
///     (« new DBString(...) + "," » au lieu de ToSQL(), :560 ; DBModel.ToString rend la valeur brute, RigTools\SQL\DBObject.cs:1011-1013) -- SQL Server
///     la refuse, l'exception est rattrapée et RIG v2 prévient la hotline : aucune ligne EDI_BDF « A » n'est posée pour une prévention. La V3 n'en pose pas
///     non plus et le dit dans son message.
/// Le refus de la suppression d'un évènement lié à une notification d'un greffe extérieur (EDIMOF_ID_DMTNTF, ETP_EVENEMENT.CanDelete) reste à
/// EvenementsSaisisPcV2 : il précède ces suites.
/// </summary>
internal static class SuitesSuppressionPcV2
{
    /// <summary>Le paramètre d'édition de la suppression des mentions d'un évènement supprimé (OPE_PROCEDURE_COLLECTIVE.cs:1029).</summary>
    internal const string ParametreSuppression = "PRCS_SUPM";

    /// <summary>Ce que la suppression de <see cref="Evenement"/> écrira, décidé avant toute écriture.</summary>
    /// <param name="Evenement">L'évènement supprimé.</param>
    /// <param name="Mentions">Ses lignes EDI_MOF.</param>
    /// <param name="MarquerMentions">Poser EDIMOF_EP_SUPPRIME = 1 sur ses mentions.</param>
    /// <param name="Edition">Poser l'édition PRCS_SUPM (PC, une mention déjà générée).</param>
    /// <param name="CodeBdf">Le code jugement BDF à annuler (EDI_BDF « A ») ; null : pas d'annulation.</param>
    /// <param name="Notifications">Les NOTIFICATION_JUD_XML de l'évènement (PC) à supprimer.</param>
    /// <param name="Avertissement">Ce que RIG v2 envoie à la hotline au lieu d'écrire (texte narratif vide, prévention) ; null sinon.</param>
    internal sealed record Suite(EvenementsSaisisPcV2.Evenement Evenement, int Mentions, bool MarquerMentions, bool Edition, string? CodeBdf,
        IReadOnlyList<int> Notifications, string? Avertissement)
    {
        public string TypeMention { get; init; } = "";
        public string Narratif { get; init; } = "";
        public string NumeroMof { get; init; } = "";
        public string NumeroRof { get; init; } = "";
        public short? NumeroOrdre { get; init; }

        /// <summary>Rien à écrire pour cet évènement.</summary>
        public bool Vide => !MarquerMentions && !Edition && CodeBdf is null && Notifications.Count == 0 && Avertissement is null;

        /// <summary>La suite porte une écriture rattachée à la demande de la modification (l'édition, les notifications de suppression).</summary>
        public bool AvecDemande => Edition || Notifications.Count > 0;
    }

    private static string Fr(DateTime d) => d.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture);

    /// <summary>
    /// Les suites de la suppression de <paramref name="e"/>, lues dans la transaction du geste AVANT toute écriture. Rend le refus (un texte, que
    /// l'appelant met en rouge sur « Supprimer l'évènement ») quand RIG v2 tomberait : l'édition PRCS_SUPM à poser sans son paramètre dans la base.
    /// </summary>
    internal static async Task<(Suite? Suite, string? Refus)> PreparerAsync(GesteEnCours geste, ProcedureLue p, EvenementsSaisisPcV2.Evenement e, CancellationToken ct)
    {
        var colMof = await EditionsV2.ColonnesAsync(geste, "v2.EDI_MOF", ct);
        var mentions = 0;
        var premiereGeneree = false;
        if (colMof.Contains("EDIMOF_ID_EVEPRO"))
            await using (var r = await geste.LireAsync($"""
                SELECT COUNT(*) OVER (), {(colMof.Contains("EDIMOF_XML_GENERE") ? "CONVERT(bit, ISNULL(EDIMOF_XML_GENERE, 0))" : "CAST(0 AS bit)")}
                FROM v2.EDI_MOF WHERE EDIMOF_ID_EVEPRO = @e ORDER BY EDIMOF_ID_EDIMOF
                """, ct, new SqlParameter("@e", e.Id)))
                if (await r.ReadAsync(ct)) (mentions, premiereGeneree) = (r.GetInt32(0), r.GetBoolean(1));

        // CodeEveProMOF : le code « PP » d'un code « NI » quand il existe ; null si le code n'est pas dans CODE_EVE_PRO.
        var colCode = await EditionsV2.ColonnesAsync(geste, "v2.CODE_EVE_PRO", ct);
        async Task<(string Type, string Bdf)?> CodeAsync(string valeur)
        {
            await using var r = await geste.LireAsync($"""
                SELECT {(colCode.Contains("R_CODEEVEPRO_TYPE_MENTION") ? "ISNULL(RTRIM(R_CODEEVEPRO_TYPE_MENTION), '')" : "''")},
                       {(colCode.Contains("R_CODEEVEPRO_CODE_JGT_BDF") ? "ISNULL(RTRIM(R_CODEEVEPRO_CODE_JGT_BDF), '')" : "''")}
                FROM v2.CODE_EVE_PRO WHERE R_CODEEVEPRO_VALEUR = @c
                """, ct, new SqlParameter("@c", valeur));
            return await r.ReadAsync(ct) ? (r.GetString(0), r.GetString(1)) : null;
        }
        var codeMof = await CodeAsync(e.Code);
        if (codeMof is not null && e.Code.EndsWith("NI", StringComparison.Ordinal) && await CodeAsync(e.Code[..^2] + "PP") is { } pp) codeMof = pp;
        var (type, bdf) = codeMof ?? ("", "");

        // Ce que l'édition et l'annulation lisent de l'évènement (colonnes absentes d'une base de banc : vides).
        var colEve = await EditionsV2.ColonnesAsync(geste, "v2.EVENEMENT_PROCEDURE", ct);
        string C(string nom, string type) => colEve.Contains(nom) ? nom : $"CAST(NULL AS {type}) AS {nom}";
        string narratif = "", numMof = "", numRof = "";
        short? numOrdre = null;
        await using (var r = await geste.LireAsync($"""
            SELECT {C("EVNPR_TEXTE_NARRATIF", "varchar(max)")}, {C("EVNPR_NUM_CHRONO_MOF", "varchar(20)")}, {C("EVNPR_NUM_CHRONO_ROF", "varchar(20)")},
                   {C("EVNPR_NUM_ORDRE", "smallint")}
            FROM v2.EVENEMENT_PROCEDURE WHERE EVNPR_ID_EVNPR = @e
            """, ct, new SqlParameter("@e", e.Id)))
            if (await r.ReadAsync(ct))
            {
                narratif = r["EVNPR_TEXTE_NARRATIF"] as string ?? "";
                numMof = Convert.ToString(r["EVNPR_NUM_CHRONO_MOF"] is DBNull ? "" : r["EVNPR_NUM_CHRONO_MOF"], CultureInfo.InvariantCulture) ?? "";
                numRof = Convert.ToString(r["EVNPR_NUM_CHRONO_ROF"] is DBNull ? "" : r["EVNPR_NUM_CHRONO_ROF"], CultureInfo.InvariantCulture) ?? "";
                numOrdre = r["EVNPR_NUM_ORDRE"] is DBNull ? null : Convert.ToInt16(r["EVNPR_NUM_ORDRE"], CultureInfo.InvariantCulture);
            }
        var narratifVide = narratif.Length == 0 || narratif == "\r\n";

        bool marquer, edition = false;
        string? codeBdf = null, avertissement = null;
        var notifications = new List<int>();
        if (p.Pc)
        {
            // Le type « S » : MOF_SI_RADIE absent ou « 1 », ou le dossier RCS de la PC radié (OPE_PROCEDURE_COLLECTIVE.cs:1131).
            var typeS = type == "S" && (await CreationPcV2.ParametreAsync(geste, MentionsOfficeV2.ReglageRadie, ct) is null or "1" || await DossierRadieAsync(geste, p.Id, ct));
            // L'édition (DoGenererLesEditions) : une mention dont la première est déjà générée, survenu ou non.
            edition = mentions > 0 && premiereGeneree;
            marquer = e.Survenu && codeMof is not null && type.Length > 0 && (mentions > 0 || typeS);
            if (e.Survenu && codeMof is not null && type.Length > 0 && bdf.Length > 0 && bdf != "000" && !await ExterieureAsync(geste, p.Id, ct))
            {
                if (narratifVide)
                    avertissement = $"l'annulation Banque de France de l'évènement {e.Code} n'est pas posée : son texte narratif est vide (RIG v2 prévient la hotline " +
                                    "judiciaire par courriel, OPE_PROCEDURE_COLLECTIVE.cs:1138-1150 ; signalez-le à Amitel)";
                else if (p.Numero.Length > 0) codeBdf = bdf;
            }
            var colNotif = await EditionsV2.ColonnesAsync(geste, "v2.NOTIFICATION_JUD_XML", ct);
            if (colNotif.Contains("NTFJUDXML_ID_EVNPR"))
                await using (var r = await geste.LireAsync("SELECT NTFJUDXML_ID_NTFJUDXML FROM v2.NOTIFICATION_JUD_XML WHERE NTFJUDXML_ID_EVNPR = @e ORDER BY NTFJUDXML_ID_NTFJUDXML",
                                 ct, new SqlParameter("@e", e.Id)))
                    while (await r.ReadAsync(ct)) notifications.Add(r.GetInt32(0));
        }
        else
        {
            marquer = mentions > 0 || (codeMof is not null && type == "S");
            if (!narratifVide && codeMof is not null && bdf.Length > 0 && bdf != "000")
                avertissement = $"RIG v2 ne pose pas l'annulation Banque de France de l'évènement {e.Code} d'une prévention (sa requête échoue, OPE_PREVENTION.cs:560) : " +
                                "la V3 non plus";
        }
        // Le réglage d'édition (sa liste de paramètres, PRMED_LISTE) : celui que l'écriture relit (EcrireAsync).
        if (edition && await EditionsEvenementV2.ReglageEditionAsync(geste, ParametreSuppression, ct) is null)
            return (null, $"L'évènement {e.Code}{(e.DateMontree is { } d ? " du " + Fr(d) : "")} a une mention d'office déjà générée : sa suppression pose le document " +
                          $"« {ParametreSuppression} » de suppression des mentions RCS, dont le paramètre d'édition n'est pas dans la base du greffe (PARAMETRE_EDITION). " +
                          "Rien n'est supprimé : faites compléter le paramétrage des éditions.");
        return (new Suite(e, mentions, marquer, edition, codeBdf, notifications, avertissement)
        {
            TypeMention = type, Narratif = narratif, NumeroMof = numMof, NumeroRof = numRof, NumeroOrdre = numOrdre,
        }, null);
    }

    /// <summary>Le dossier RCS de la PC est radié (DossierRCS.IsRadie, DossierRCS.cs:634 : sa date de radiation).</summary>
    private static async Task<bool> DossierRadieAsync(GesteEnCours geste, int idPc, CancellationToken ct)
        => await RelancesRsurv.Scalaire(geste, """
               SELECT COUNT(*) FROM v2.PROCEDURE_COLLECTIVE AS p JOIN rec.DossierRcs AS d ON d.Id = p.PRCLL_ID_DSRCS
               WHERE p.PRCLL_ID_PRCLL = @p AND d.DateRadiation IS NOT NULL
               """, ct, new SqlParameter("@p", idPc)) is int n && n > 0;

    /// <summary>La PC est extérieure (PRCLL_EXTERIEUR) ; une base sans la colonne : non.</summary>
    private static async Task<bool> ExterieureAsync(GesteEnCours geste, int idPc, CancellationToken ct)
        => (await EditionsV2.ColonnesAsync(geste, "v2.PROCEDURE_COLLECTIVE", ct)).Contains("PRCLL_EXTERIEUR")
           && await RelancesRsurv.Scalaire(geste, "SELECT CONVERT(int, ISNULL(PRCLL_EXTERIEUR, 0)) FROM v2.PROCEDURE_COLLECTIVE WHERE PRCLL_ID_PRCLL = @p", ct,
                  new SqlParameter("@p", idPc)) is int n && n == 1;

    /// <summary>
    /// Écrit les suites, dans la transaction du geste, AVANT la suppression des évènements (la notification existante se détache de l'évènement
    /// supprimé). <paramref name="demande"/> rend la demande de la modification, créée au premier besoin (l'édition, une notification) ; null quand
    /// elle est refusée : l'appelant rend alors son refus. Rend les traces, les morceaux du message, et faux si la demande a manqué.
    /// </summary>
    internal static async Task<(List<TraceGeste> Traces, List<string> Messages, bool Demande)> EcrireAsync(GesteEnCours geste, ProcedureLue p,
        IReadOnlyList<Suite> suites, Func<Task<(int Id, string? Numero)?>> demande, CancellationToken ct)
    {
        var traces = new List<TraceGeste>();
        var messages = new List<string>();
        (int Id, string? Numero)? laDemande = null;
        foreach (var s in suites.Where(x => !x.Vide))
        {
            var e = s.Evenement;
            if (s.AvecDemande && laDemande is null && (laDemande = await demande()) is null) return (traces, messages, false);

            // L'édition PRCS_SUPM (PC), découpée par destinataire coché de la liste de la PC (le tableau des éditions de RIG v2).
            if (s.Edition)
            {
                var reglage = await EditionsEvenementV2.ReglageEditionAsync(geste, ParametreSuppression, ct)
                              ?? throw new InvalidOperationException($"Le réglage d'édition {ParametreSuppression}, lu à la préparation, a disparu de la base du greffe.");
                var date = e.Date ?? DateTime.MinValue;
                var edition = new EditionsEvenementV2.Edition
                {
                    Parametres = new SortedDictionary<string, string>(reglage.Parametres, StringComparer.Ordinal)
                    {
                        ["TEXTEBDF"] = s.Narratif, ["CODEEP"] = e.Code, ["DATEEP"] = Fr(date), ["NUMMOF"] = s.NumeroMof, ["NUMROF"] = s.NumeroRof,
                        ["TYPEMENTION"] = s.TypeMention, ["NON_SUPPRESSIBLE"] = "1", ["CODE_ENTITE_SOURCE"] = "PROC_COLL", ["VALEUR_ENTITE_SOURCE"] = p.NumeroSource,
                    },
                    Destinataires = await EditionsEvenementV2.ListePcAsync(geste, p.Id, ct),
                    Impression = reglage.Impression,
                    LibelleImpose = $"Suppr. EP {e.Code} du {Fr(date)} donc suppr. mentions RCS",
                    LibelleSource = $"{e.Code}{(e.Date is { } d ? " - " + Fr(d) : "")} (EP n° {(s.NumeroOrdre ?? 0).ToString(CultureInfo.InvariantCulture)})",
                };
                edition.Colonnes["DMNED_IS_NON_SUPPRESSIBLE"] = true;
                // Le tableau des éditions met au document interne une édition sans destinataire coché (EditionsEvenement.CreerPcAsync).
                if (!edition.Destinataires.Any(x => x.ParDefaut == "1"))
                    if (edition.Destinataires.FirstOrDefault(x => x.EstDocumentInterne) is { } di) di.ParDefaut = "1";
                    else edition.Destinataires.Add(new EditionsEvenementV2.Destinataire { ParDefaut = "1" });
                var poses = new List<string>();
                foreach (var une in EditionsEvenementV2.Decouper([edition]))
                {
                    // CreateDemandeEditionByParametreGeneration puis SetParametre (DemandeEdition.cs:2665-2687, :3422-3429) : chaque parametre sur sa colonne,
                    // les autres (TEXTEBDF, CODEEP, DATEEP, NUMMOF, NUMROF, TYPEMENTION...) dans DMNED_PARAMETRE_GENERATION, que la maquette lit.
                    // fix-ok: cause mesuree le 10/12/2026 sur la copie de dev (DEMANDE_EDITION 4454409) -- EcrireParDestinataireAsync ne garde que
                    // HAS_OBSERVATION et NUM_DEMANDE dans DMNED_PARAMETRE_GENERATION : les parametres de RIG v2 etaient perdus.
                    var id = (await EditionsEvenementV2.DeposerAsync(geste, laDemande!.Value.Id, une, ct)).Id;
                    var a = une.Cible!.EstDocumentInterne ? EditionsEvenementV2.DocumentInterne : une.Cible.Libelle;
                    poses.Add(a);
                    traces.Add(new TraceGeste("demande", $"le document de suppression des mentions de l'évènement {e.Code}", id.ToString(CultureInfo.InvariantCulture),
                        "a cree", null, new Dictionary<string, string>(StringComparer.Ordinal) { ["Édition"] = ParametreSuppression, ["Destinataire"] = a }));
                }
                messages.Add($"le document de suppression des mentions RCS de l'évènement {e.Code} dans la liste des éditions ({string.Join(", ", poses)})");
            }

            // EDIMOF_EP_SUPPRIME (OPE_PROCEDURE_COLLECTIVE.cs:1131-1134 ; OPE_PREVENTION.cs:538-541).
            if (s.MarquerMentions)
            {
                var marquees = await geste.EcrireAsync("UPDATE v2.EDI_MOF SET EDIMOF_EP_SUPPRIME = 1 WHERE EDIMOF_ID_EVEPRO = @e", ct, new SqlParameter("@e", e.Id));
                if (marquees > 0)
                {
                    traces.Add(new TraceGeste("affaire", $"les mentions d'office de l'évènement {e.Code} de {p.EnMots}", e.Id.ToString(CultureInfo.InvariantCulture),
                        "a modifie", new Dictionary<string, string>(StringComparer.Ordinal) { ["EP supprimé"] = "non" },
                        new Dictionary<string, string>(StringComparer.Ordinal) { ["EP supprimé"] = "oui", ["Mentions"] = marquees.ToString(CultureInfo.InvariantCulture) }));
                    messages.Add($"{(marquees == 1 ? "sa mention d'office marquée" : $"ses {marquees} mentions d'office marquées")} « évènement supprimé » (EDI_MOF)");
                }
            }

            // L'annulation Banque de France (EDI_BDF « A ») : la PC, puis ses autres débiteurs (OPE_PROCEDURE_COLLECTIVE.cs:1151-1168).
            if (s.CodeBdf is { } codeBdf)
            {
                var lignes = await AnnulationsBdfAsync(geste, p, e, s, codeBdf, ct);
                var colonnes = await EditionsV2.ColonnesAsync(geste, "v2.EDI_BDF", ct);
                foreach (var ligne in lignes)
                {
                    var id = await CreationPcV2.InsererPresentesAsync(geste, "v2.EDI_BDF", "EDIBDF_ID_EDIBDF", colonnes, ligne, ct);
                    traces.Add(new TraceGeste("affaire", $"l'annulation Banque de France {e.Code} de {p.EnMots}", id.ToString(CultureInfo.InvariantCulture), "a cree", null,
                        new { Table = "EDI_BDF", Action = "A", Pc = p.Numero, Code = e.Code, Gestion = ligne["EDIBDF_NUM_GESTION"] }));
                }
                if (lignes.Count > 0) messages.Add($"son annulation Banque de France posée ({lignes.Count} ligne{(lignes.Count > 1 ? "s" : "")} EDI_BDF « A »)");
            }
            if (s.Avertissement is { } avertissement) messages.Add(avertissement);

            // Les notifications aux greffes des établissements extérieurs (SupprNotifEtbExt) : leur notification de suppression, puis le détachement.
            if (s.Notifications.Count > 0)
            {
                var colonnes = await EditionsV2.ColonnesAsync(geste, "v2.NOTIFICATION_JUD_XML", ct);
                var auteur = await AuteurAsync(geste, ct);
                var copiees = new[] { "NTFJUDXML_ID_PRCLL", "NTFJUDXML_ID_DSRCS", "NTFJUDXML_ID_NINSC", "NTFJUDXML_ID_AFFPA", "NTFJUDXML_CODE_GREFFE",
                                      "NTFJUDXML_TYPE_DESTINATAIRE", "NTFJUDXML_CODE_EVE_PRO", "NTFJUDXML_TEXTE_NARRATIF" }.Where(colonnes.Contains).ToList();
                foreach (var idNotif in s.Notifications)
                {
                    var ligne = new Dictionary<string, object?>(StringComparer.OrdinalIgnoreCase);
                    await using (var r = await geste.LireAsync($"SELECT {string.Join(", ", copiees)} FROM v2.NOTIFICATION_JUD_XML WHERE NTFJUDXML_ID_NTFJUDXML = @n", ct,
                                     new SqlParameter("@n", idNotif)))
                        if (await r.ReadAsync(ct))
                            foreach (var c in copiees) ligne[c] = r[c] is DBNull ? null : r[c];
                    ligne["NTFJUDXML_ID_DMND"] = laDemande!.Value.Id;
                    ligne["NTFJUDXML_ETAT_TRAITMENT"] = "2";
                    ligne["NTFJUDXML_DATE_GENERATION"] = geste.Maintenant;
                    ligne["NTFJUDXML_AUTEUR_SUPPRESSION"] = auteur;
                    ligne["NTFJUDXML_DATE_SUPRESSION"] = geste.Maintenant;
                    ligne["NTFJUDXML_ID_EVNPR_SUPPR"] = e.Id;
                    ligne["NTFJUDXML_ID_NTFJUDXML_SUPPR"] = idNotif;
                    ligne["NTFJUDXML_TYPE_NOTIFICATION"] = "PCS";
                    var idSuppr = await CreationPcV2.InsererPresentesAsync(geste, "v2.NOTIFICATION_JUD_XML", "NTFJUDXML_ID_NTFJUDXML", colonnes, ligne, ct);
                    await geste.EcrireAsync("UPDATE v2.NOTIFICATION_JUD_XML SET NTFJUDXML_ID_EVNPR = NULL WHERE NTFJUDXML_ID_NTFJUDXML = @n", ct, new SqlParameter("@n", idNotif));
                    traces.Add(new TraceGeste("affaire", $"la notification de suppression de l'évènement {e.Code} au greffe {ligne.GetValueOrDefault("NTFJUDXML_CODE_GREFFE")}",
                        idSuppr.ToString(CultureInfo.InvariantCulture), "a cree", null,
                        new { Table = "NOTIFICATION_JUD_XML", Type = "PCS", Supprimee = idNotif, Demande = laDemande.Value.Numero }));
                }
                messages.Add($"{(s.Notifications.Count == 1 ? "sa notification" : $"ses {s.Notifications.Count} notifications")} aux greffes extérieurs " +
                             "supprimée(s) (notification de suppression « PCS » à envoyer)");
            }
        }
        return (traces, messages, true);
    }

    /// <summary>« NOM Prénom » de l'agent (UTLST_NOM + " " + UTLST_PRENOM, ProcedureCollective.cs:6224), son compte V3 (soc.Compte) ; son nom affiché sans compte.</summary>
    private static async Task<string> AuteurAsync(GesteEnCours geste, CancellationToken ct)
    {
        await using var r = await geste.LireAsync("SELECT Nom, Prenom FROM soc.Compte WHERE CompteWindows = @c", ct, new SqlParameter("@c", geste.Agent.CompteWindows));
        var nom = await r.ReadAsync(ct) ? $"{FormeLigne.Texte(r, "Nom")} {FormeLigne.Texte(r, "Prenom")}".Trim() : "";
        return nom.Length > 0 ? nom : geste.Agent.NomAffiche;
    }

    /// <summary>Les lignes EDI_BDF « A » de l'évènement : la PC (son dossier RCS, sinon son non-inscrit), puis ses autres débiteurs (DEBITEUR_AUTRE).</summary>
    private static async Task<List<Dictionary<string, object?>>> AnnulationsBdfAsync(GesteEnCours geste, ProcedureLue p, EvenementsSaisisPcV2.Evenement e,
        Suite s, string codeBdf, CancellationToken ct)
    {
        int? dossier = null, nonInscrit = null;
        DateTime? cessation = null;
        await using (var r = await geste.LireAsync("SELECT PRCLL_ID_DSRCS, PRCLL_ID_NINSC, PRCLL_DATE_CESS_PAIEMENT FROM v2.PROCEDURE_COLLECTIVE WHERE PRCLL_ID_PRCLL = @p", ct,
                         new SqlParameter("@p", p.Id)))
            if (await r.ReadAsync(ct)) (dossier, nonInscrit, cessation) = (r["PRCLL_ID_DSRCS"] as int?, r["PRCLL_ID_NINSC"] as int?, FormeLigne.DateDe(r, "PRCLL_DATE_CESS_PAIEMENT"));
        var debiteurs = new List<(int? Dossier, int? NonInscrit)> { (dossier, nonInscrit) };
        var colAutres = await EditionsV2.ColonnesAsync(geste, "v2.DEBITEUR_AUTRE", ct);
        if (colAutres.Contains("DBTAT_ID_PRCLL"))
            await using (var r = await geste.LireAsync($"""
                SELECT DBTAT_ID_DSRCS, {(colAutres.Contains("DBTAT_ID_NINSC") ? "DBTAT_ID_NINSC" : "CAST(NULL AS int) AS DBTAT_ID_NINSC")} FROM v2.DEBITEUR_AUTRE
                WHERE DBTAT_ID_PRCLL = @p ORDER BY {(colAutres.Contains("DBTAT_NUM_ORDRE") ? "DBTAT_NUM_ORDRE, " : "")}DBTAT_ID_DBTAT
                """, ct, new SqlParameter("@p", p.Id)))
                while (await r.ReadAsync(ct)) debiteurs.Add((r["DBTAT_ID_DSRCS"] as int?, r["DBTAT_ID_NINSC"] as int?));
        var lignes = new List<Dictionary<string, object?>>();
        foreach (var (d, n) in debiteurs)
        {
            var (designation, gestion, typeEntite, siren) = await DebiteurAsync(geste, d, n, ct);
            lignes.Add(new Dictionary<string, object?>
            {
                ["EDIBDF_DATE_INSERTION_TABLE"] = geste.Maintenant, ["EDIBDF_NUM_PC"] = p.Numero, ["EDIBDF_CODE_ACTION"] = "A", ["EDIBDF_DATE_EFFET_JGT"] = e.Date,
                ["EDIBDF_DATE_CESS_PAIEMENT"] = cessation, ["EDIBDF_CODE_JGT_BDF"] = codeBdf, ["EDIBDF_NARRATIF_JGT"] = s.Narratif + " " + designation,
                // Le n° de gestion « '' » sans dossier (une chaîne vide en dur dans la requête) ; le type et le SIREN vides : NULL (DBString vide).
                ["EDIBDF_NUM_GESTION"] = gestion, ["EDIBDF_TYPE_ENTITE"] = typeEntite.Length == 0 ? null : typeEntite,
                ["EDIBDF_NUM_SIREN"] = siren.Length == 0 ? null : siren, ["EDIBDF_CODE_EVE_PRO_RIG"] = e.Code,
            });
        }
        return lignes;
    }

    /// <summary>
    /// Ce que l'annulation BDF lit d'un débiteur : DesignationAvecCivilite (le dossier RCS : la dénomination d'usage de son inscrit PM, sinon son inscrit PP ;
    /// le non-inscrit : sa dénomination s'il est PM, sinon sa personne), le n° de gestion du dossier, le type d'entité (M, P, F) et le SIREN du dossier ou
    /// du non-inscrit (DSSRC_SIREN, NINSC_NUM_SIREN).
    /// </summary>
    private static async Task<(string Designation, string Gestion, string Type, string Siren)> DebiteurAsync(GesteEnCours geste, int? dossier, int? nonInscrit,
        CancellationToken ct)
    {
        if (dossier is { } d)
        {
            string gestion = "", siren = "";
            await using (var r = await geste.LireAsync("SELECT ISNULL(RTRIM(NumeroGestion), ''), ISNULL(RTRIM(Siren), '') FROM rec.DossierRcs WHERE Id = @d", ct, new SqlParameter("@d", d)))
                if (await r.ReadAsync(ct)) (gestion, siren) = (r.GetString(0), r.GetString(1));
            if ((await EditionsV2.ColonnesAsync(geste, "v2.INSCRIT_PM", ct)).Contains("INSPM_ID_DSRCS"))
                await using (var r = await geste.LireAsync("SELECT TOP (1) INSPM_DENOMINATION_USAGE FROM v2.INSCRIT_PM WHERE INSPM_ID_DSRCS = @d ORDER BY INSPM_ID_INSPM", ct,
                                 new SqlParameter("@d", d)))
                    if (await r.ReadAsync(ct)) return (FormeLigne.Texte(r, "INSPM_DENOMINATION_USAGE"), gestion, "M", siren);
            var colPp = await EditionsV2.ColonnesAsync(geste, "v2.INSCRIT_PP", ct);
            if (colPp.Contains("INSPP_ID_DSRCS"))
            {
                string P(string c) => colPp.Contains(c) ? c : $"CAST(NULL AS varchar(10)) AS {c}";
                await using var r = await geste.LireAsync($"""
                    SELECT TOP (1) {P("INSPP_CIVILITE")}, {P("INSPP_NOM_USAGE")}, {P("INSPP_PATRONYME")}, {P("INSPP_PRENOM_USAGE")}, {P("INSPP_PRENOMS_ETAT_CIVIL")}
                    FROM v2.INSCRIT_PP WHERE INSPP_ID_DSRCS = @d ORDER BY INSPP_ID_INSPP
                    """, ct, new SqlParameter("@d", d));
                if (await r.ReadAsync(ct))
                {
                    var (civilite, usage, patronyme, prenomUsage, prenoms) = (FormeLigne.Texte(r, "INSPP_CIVILITE"), FormeLigne.Texte(r, "INSPP_NOM_USAGE"),
                        FormeLigne.Texte(r, "INSPP_PATRONYME"), FormeLigne.Texte(r, "INSPP_PRENOM_USAGE"), FormeLigne.Texte(r, "INSPP_PRENOMS_ETAT_CIVIL"));
                    await r.DisposeAsync();
                    return (await PersonneAsync(geste, civilite, usage, patronyme, prenomUsage.Length > 0 ? prenomUsage : prenoms, ct), gestion, "P", siren);
                }
            }
            return ("", gestion, "", siren);
        }
        if (nonInscrit is { } n)
        {
            var col = await EditionsV2.ColonnesAsync(geste, "v2.NON_INSCRIT", ct);
            string N(string c) => col.Contains(c) ? c : $"CAST(NULL AS varchar(10)) AS {c}";
            await using var r = await geste.LireAsync($"""
                SELECT {N("NINSC_PM")}, {N("NINSC_DENOMINATION")}, {N("NINSC_CIVILITE")}, {N("NINSC_NOM_USAGE")}, {N("NINSC_PATRONYME")}, {N("NINSC_PRENOMS")},
                       {N("NINSC_NUM_SIREN")}
                FROM v2.NON_INSCRIT WHERE NINSC_ID_NINSC = @n
                """, ct, new SqlParameter("@n", n));
            if (!await r.ReadAsync(ct)) return ("", "", "F", "");
            var siren = FormeLigne.Texte(r, "NINSC_NUM_SIREN").Trim();
            if (r["NINSC_PM"] is true) return (FormeLigne.Texte(r, "NINSC_DENOMINATION"), "", "F", siren);
            var (civilite, usage, patronyme, prenoms) = (FormeLigne.Texte(r, "NINSC_CIVILITE"), FormeLigne.Texte(r, "NINSC_NOM_USAGE"), FormeLigne.Texte(r, "NINSC_PATRONYME"),
                FormeLigne.Texte(r, "NINSC_PRENOMS"));
            await r.DisposeAsync();
            return (await PersonneAsync(geste, civilite, usage, patronyme, prenoms, ct), "", "F", siren);
        }
        return ("", "", "", "");
    }

    /// <summary>
    /// IPersonnePhysique.DesignationAvecCivilite (Metier.cs:324-350) : l'abrégé d'édition de la civilité (sauf PM et ND, CIVILITE.cs:63) puis le nom d'usage
    /// (sinon le patronyme), le prénom, et « né »/« née »/« né(e) » + le patronyme s'il diffère du nom d'usage (le sexe de la civilité).
    /// </summary>
    private static async Task<string> PersonneAsync(GesteEnCours geste, string civilite, string usage, string patronyme, string prenom, CancellationToken ct)
    {
        string? abrege = null;
        var ne = " né(e) ";
        var col = await EditionsV2.ColonnesAsync(geste, "v2.CIVILITE", ct);
        if (civilite.Length > 0 && col.Contains("R_CIVILITE_VALEUR"))
        {
            string V(string c, string type) => col.Contains(c) ? c : $"CAST(NULL AS {type}) AS {c}";
            await using var r = await geste.LireAsync($"""
                SELECT {V("R_CIVILITE_ABREGE_EDIT", "varchar(20)")}, {V("R_CIVILITE_SEXE_MASCULIN", "bit")}, {V("R_CIVILITE_SEXE_FEMININ", "bit")}
                FROM v2.CIVILITE WHERE R_CIVILITE_VALEUR = @c
                """, ct, new SqlParameter("@c", civilite));
            if (await r.ReadAsync(ct))
            {
                // Une civilité lue : son abrégé puis une espace, l'abrégé vide pour PM et ND (AbregeEdit, CIVILITE.cs:63).
                abrege = civilite is "PM" or "ND" ? "" : FormeLigne.Texte(r, "R_CIVILITE_ABREGE_EDIT");
                ne = r["R_CIVILITE_SEXE_MASCULIN"] is true ? " né " : r["R_CIVILITE_SEXE_FEMININ"] is true ? " née " : " né(e) ";
            }
        }
        var nomUsage = usage.Length > 0 ? usage : patronyme;
        var nomPatro = patronyme.Length > 0 ? patronyme : usage;
        var designation = (nomUsage + " " + prenom + (nomPatro != nomUsage ? ne + nomPatro : "")).Trim();
        return (abrege is null ? "" : abrege + " ") + designation;
    }
}
