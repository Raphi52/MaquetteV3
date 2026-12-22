using System.Globalization;
using Microsoft.Data.SqlClient;
using RigV3.Contrats.EcransGeneres;
using RigV3.Contrats.Socle;
using RigV3.Serveur.Socle.Demandes;
using RigV3.Serveur.Socle.EcransGeneres;
using RigV3.Serveur.Socle.Editions;

namespace RigV3.Serveur.Socle.Recommandes;

/// <summary>
/// TRA-012 : TRAITER UN COURRIER REVENU PARCE QUE LE DESTINATAIRE N'HABITE PLUS A L'ADRESSE (NPAI), lot 8 du plan-78e3a1ea (20/12/2026). Mode
/// d'emploi : docs/reconstruction/transverse-recommandes.md. L'ecran PROC_TRAITEMENTNPAI de la V3 (plan « RIG v3 100 % fonctionnel », lot 16)
/// a ete retire le 03/12/2026 avec son code (4beff5fb) ; il ne savait qu'annuler une action restee en cours. Ce lot reprend le TRAITEMENT.
///
/// SOURCE (ancien RIG) : RCS\Exe\PROC_TraitementNpai\FrmProcTraitementNpai.cs.
///   - LE FLASH (tbNumCode_KeyDown, :349-366) : le code du courrier revenu donne sa demande ; la V3 prend le numero de la demande, ou le numero
///     du recommande revenu (sa demande d'edition, DMNED_NUM_LRAR). La formalite s'affiche comme _ChargerFormalite (:370-457) : « Demande n°X
///     (date) nom », « Processus CODE - libelle » (MODELE_PROCESSUS), et le traitement deja fait, en rouge : « Traitement NPAI déja effectué :
///     <action> - demande n° X (date) » quand un parametre DiriLS=, SiegeLR=, SiegeMof= ou Enreg= de la demande designe une demande qui existe.
///   - LES ACTIONS (_AfficherBoutonsAction, :570-692) : aucune sans dossier RCS, ni sur un courrier deja traite, ni sur un dossier radie ou
///     cesse (DSSRC_DATE_RADIATION, DSSRC_DATE_CESSATION) ;
///   - « Enregistrement du NPAI » (_Enregistrement, :976-1001, validerEnreg :1507-1526) : « Création d'une demande permettant de tracer la
///     réception du NPAI, sans édition ni modification du dossier » -- la demande NPAI du dossier, nommee « NPAI de la demande n°: X -
///     <designation> », validee ;
///   - « LRAR au siège de la société » (affichageSiegeLR, :1255-1268, validerSiegeLR :1528-1637) : la demande NPAI « NPAI - LRAR -
///     <designation> » et une lettre recommandee AVEC accuse de reception au siege du dossier (numero GenererLR(true)), editee ;
///   - dans les deux cas, la demande NPAI porte « typeNPAI=<action> » (et l'exercice LstIdExer de la demande flashee, parametreDemandeTypeNpai,
///     :2152-2170) et la demande flashee recoit « <action>=<id de la demande NPAI> » (notifierAncienneDemande, :2173-2181) : c'est ce lien qui
///     dit ensuite « deja traite ». RIG_DEV : 1 056 demandes NPAI SiegeLR, 1 563 DiriLS, aucune Enreg (lu le 20/12/2026).
/// ECARTS NOMMES (a valider) : la V3 propose les deux actions a tout dossier vivant ; RIG v2 les filtre par la surveillance du courrier
/// (TYPE_DOCUMENTS_SURVEILLANCE : NPAI_R1_LSSS... selon l'etat de la relance) -- la demande NPAI reprend l'action RCS de la demande flashee
/// (DMND_ID_ACTRC) quand elle en a une, comme validerEnreg le fait pour une surveillance. Le renvoi en LRAR produit l'imprime LRAR La Poste
/// (JLRAR, moteur commun du lot 1) ; RIG v2 editait l'imprime du lot 1 RCS (ILRAR_2_IMP), un courrier d'accompagnement (CNPAI_2_IMP, en
/// NPAI_NB_EX_COURRIER exemplaires) et une copie de la relance, que la V3 ne produit pas. NON REPRIS : la lettre simple aux dirigeants
/// (DiriLS), la mention et la radiation d'office (SiegeMof, SiegeRof : des formalites du registre), le flash du code DataMatrix.
/// </summary>
// fix-ok: cause mesuree (banc TRA-012 CA03, 20/12/2026) -- la demande NPAI creee par le socle (CreationV2.CreerDemandeAsync) n'avait pas de date de
// validation, et « Traitement NPAI déja effectué ... () » sortait sans date : la date est posee ici comme Cloturer("V") de RIG v2.
internal static class CourriersRevenus
{
    /// <summary>Le nom d'ecran du journal des gestes : le processus de RIG v2.</summary>
    internal const string Ecran = "PROC_TRAITEMENTNPAI";

    /// <summary>Le code processus de la demande NPAI (Demande.CreateDemande(..., "NPAI", ...)).</summary>
    internal const string CodeProcessus = "NPAI";

    /// <summary>Les actions de RIG v2, cles de typeNPAI et de la note posee sur la demande flashee (getLibelleTypeNpai, :2215-2234 ; SiegeRof :
    /// le libelle de son bouton).</summary>
    internal static readonly IReadOnlyDictionary<string, string> Actions = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
    {
        ["DiriLS"] = "Lettre simple aux dirigeants", [RoutesRecommandes.ActionLrarSiege] = "LRAR au siège de la société",
        ["SiegeMof"] = "Mention d'Office de cessation", ["SiegeRof"] = "Formalité de radiation d'office",
        [RoutesRecommandes.ActionEnregistrer] = "Enregistrement du NPAI",
    };

    /// <summary>Les notes qui disent « deja traite » (_ChargerFormalite, :426-452 : SiegeRof n'y est pas).</summary>
    private static readonly string[] NotesTraite = ["DiriLS", RoutesRecommandes.ActionLrarSiege, "SiegeMof", RoutesRecommandes.ActionEnregistrer];

    /// <summary>Le courrier flashe : sa demande et son dossier RCS (null sans dossier).</summary>
    internal sealed record Courrier(int Id, string Numero, string Nom, string Processus, string LibelleProcessus, DateTime? Validation, string TexteParametre,
                                    int? IdActionRcs, Dossier? Dossier);

    /// <summary>Le dossier RCS du courrier : son numero de gestion, sa designation, son siege (lignes d'adresse ; vide sans adresse) et sa fin.</summary>
    internal sealed record Dossier(int Id, string NumeroGestion, string Designation, string DesignationAvecCivilite, string[] Siege, DateTime? Radiation,
                                   DateTime? Cessation);

    /// <summary>Le courrier <paramref name="saisi"/> (numero de demande, ou numero du recommande revenu) ; null s'il est inconnu.</summary>
    internal static async Task<Courrier?> TrouverAsync(SqlConnection cn, SqlTransaction? tx, string? saisi, CancellationToken ct)
    {
        var code = (saisi ?? "").Replace(" ", "", StringComparison.Ordinal).Trim();
        if (code.Length == 0) return null;
        var actionRcs = await ColonneAsync(cn, tx, "v2.DEMANDE", "DMND_ID_ACTRC");
        int? idDemande = null;
        await using (var cmd = new SqlCommand("""
            SELECT TOP (1) d.DMND_ID_DMND FROM v2.DEMANDE AS d WHERE d.DMND_NUM_DEMANDE = @c
            UNION ALL
            SELECT TOP (1) de.DMNED_ID_DMND FROM v2.DEMANDE_EDITION AS de WHERE de.DMNED_NUM_LRAR = @c AND de.DMNED_ID_DMND IS NOT NULL
            """, cn, tx))
        {
            cmd.Parameters.AddWithValue("@c", code);
            if (await cmd.ExecuteScalarAsync(ct) is int id) idDemande = id;
        }
        if (idDemande is null) return null;
        await using var lecture = new SqlCommand($"""
            SELECT d.DMND_ID_DMND, ISNULL(d.DMND_NUM_DEMANDE, ''), ISNULL(d.DMND_NOM, ''), ISNULL(d.DMND_CODE_PROSS, ''), d.DMND_DATE_VALIDATION,
                   ISNULL(d.DMND_TEXTE_PARAMETRE, ''), {(actionRcs ? "d.DMND_ID_ACTRC" : "CONVERT(int, NULL)")},
                   ISNULL((SELECT TOP (1) m.MDPRC_LIBELLE FROM v2.MODELE_PROCESSUS AS m WHERE m.MDPRC_CODE_PROSS = d.DMND_CODE_PROSS ORDER BY m.MDPRC_ID_MDPRC), ''),
                   s.Id, s.NumeroGestion, e.Civilite, e.Denomination, e.Prenom, s.DateRadiation, s.DateCessation,
                   a.NumeroVoie, a.ComplementNumero, a.TypeVoie, a.NomVoie, a.SuiteAdresse, a.CodePostal, a.Localite
            FROM v2.DEMANDE AS d
            LEFT JOIN rec.DossierRcs AS s ON s.Id = d.DMND_ID_DSRCS
            LEFT JOIN rec.Entreprise AS e ON e.Id = s.IdEntreprise
            LEFT JOIN rec.Adresse AS a ON a.Id = e.IdAdresse
            WHERE d.DMND_ID_DMND = @id
            """, cn, tx);
        lecture.Parameters.AddWithValue("@id", idDemande.Value);
        await using var r = await lecture.ExecuteReaderAsync(ct);
        if (!await r.ReadAsync(ct)) return null;
        string S(int i) => r.IsDBNull(i) ? "" : Convert.ToString(r.GetValue(i), CultureInfo.InvariantCulture)!.Trim();
        Dossier? dossier = null;
        if (!r.IsDBNull(8))
        {
            var designation = string.Join(" ", new[] { S(12), S(11) }.Where(x => x.Length > 0));
            var siege = new[]
            {
                string.Join(" ", new[] { S(15), S(16), S(17), S(18) }.Where(x => x.Length > 0)), S(19),
                string.Join(" ", new[] { S(20), S(21) }.Where(x => x.Length > 0)),
            }.Where(x => x.Length > 0).ToArray();
            dossier = new Dossier(r.GetInt32(8), S(9), designation, string.Join(" ", new[] { S(10), designation }.Where(x => x.Length > 0)), siege,
                                  r.IsDBNull(13) ? null : r.GetDateTime(13), r.IsDBNull(14) ? null : r.GetDateTime(14));
        }
        return new Courrier(r.GetInt32(0), S(1), S(2), S(3), S(7), r.IsDBNull(4) ? null : r.GetDateTime(4), S(5),
                            r.IsDBNull(6) ? null : Convert.ToInt32(r.GetValue(6), CultureInfo.InvariantCulture), dossier);
    }

    /// <summary>Le traitement NPAI deja fait sur <paramref name="c"/> (en tete), dans les mots de RIG v2 ; null s'il n'y en a pas.</summary>
    internal static async Task<string?> DejaTraiteAsync(SqlConnection cn, SqlTransaction? tx, Courrier c, CancellationToken ct)
    {
        foreach (var (cle, valeur) in Parametres(c.TexteParametre))
        {
            if (!NotesTraite.Contains(cle, StringComparer.OrdinalIgnoreCase) || !int.TryParse(valeur, NumberStyles.None, CultureInfo.InvariantCulture, out var id))
                continue;
            await using var cmd = new SqlCommand("SELECT DMND_NUM_DEMANDE, DMND_DATE_VALIDATION FROM v2.DEMANDE WHERE DMND_ID_DMND = @id", cn, tx);
            cmd.Parameters.AddWithValue("@id", id);
            await using var r = await cmd.ExecuteReaderAsync(ct);
            if (await r.ReadAsync(ct))
                return $"Traitement NPAI déja effectué : {Actions[cle]} - demande n° {Convert.ToString(r.GetValue(0), CultureInfo.InvariantCulture)?.Trim()} "
                       + $"({(r.IsDBNull(1) ? "" : r.GetDateTime(1).ToString("dd/MM/yyyy", CultureInfo.InvariantCulture))})";
        }
        return null;
    }

    /// <summary>Ce que l'ecran montre du courrier <paramref name="c"/> : la formalite, le dossier, le traitement deja fait, les actions proposees
    /// (en tete) ou pourquoi il n'y en a pas.</summary>
    internal static async Task<CourrierRevenu> DecrireAsync(SqlConnection cn, SqlTransaction? tx, Courrier c, CancellationToken ct)
    {
        var deja = await DejaTraiteAsync(cn, tx, c, ct);
        var (actions, sansAction) = Proposees(c, deja);
        var formalite = $"Demande n°{c.Numero} ({(c.Validation is { } v ? v.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture) : "")}) {c.Nom}".TrimEnd()
                        + (c.Processus.Length > 0 ? $"\nProcessus {c.Processus}{(c.LibelleProcessus.Length > 0 ? " - " + c.LibelleProcessus : "")}" : "");
        if (c.Processus == CodeProcessus && Parametres(c.TexteParametre).TryGetValue("typeNPAI", out var type) && Actions.TryGetValue(type, out var libelle))
            formalite += $" - {libelle}";
        return new CourrierRevenu(c.Id, c.Numero, formalite,
            c.Dossier is { } d ? $"{d.DesignationAvecCivilite} — n° de gestion {d.NumeroGestion}" : null,
            c.Dossier is { Siege.Length: > 0 } s ? string.Join(", ", s.Siege) : null, deja, actions, sansAction);
    }

    /// <summary>Les actions proposees sur <paramref name="c"/> (en tete), ou pourquoi aucune.</summary>
    private static (string[] Actions, string? SansAction) Proposees(Courrier c, string? deja)
    {
        if (c.Dossier is not { } d) return ([], "Ce courrier n'est rattaché à aucun dossier RCS : RIG v2 n'y propose aucune action NPAI.");
        if (deja is not null) return ([], deja);
        if (d.Radiation is { } radie) return ([], $"Le dossier {d.NumeroGestion} est radié depuis le {radie:dd/MM/yyyy} : RIG v2 ne propose aucune action NPAI.");
        if (d.Cessation is { } cesse) return ([], $"Le dossier {d.NumeroGestion} a cessé son activité le {cesse:dd/MM/yyyy} : RIG v2 ne propose aucune action NPAI.");
        return d.Siege.Length > 0
            ? ([RoutesRecommandes.ActionEnregistrer, RoutesRecommandes.ActionLrarSiege], null)
            : ([RoutesRecommandes.ActionEnregistrer], null);
    }

    /// <summary>
    /// MENE l'action <paramref name="t"/> sur le courrier revenu, dans la transaction de <paramref name="geste"/> (en tete) : la demande NPAI
    /// validee du dossier, la note sur la demande flashee, et pour le renvoi en LRAR la lettre et son imprime. Refus : rien d'ecrit.
    /// </summary>
    internal static async Task<IssueGeste> TraiterAsync(GesteEnCours geste, string codeGreffe, TraitementNpai t, CancellationToken ct)
    {
        if (await TrouverAsync(geste.Base, geste.Transaction, t.Courrier, ct) is not { } c)
            return IssueGeste.Refuser($"Courrier revenu introuvable dans la base du greffe : « {t.Courrier} » n'est ni un numéro de demande ni un numéro de recommandé.");
        var action = Actions.Keys.FirstOrDefault(k => string.Equals(k, t.Action?.Trim(), StringComparison.OrdinalIgnoreCase));
        var (proposees, sansAction) = Proposees(c, await DejaTraiteAsync(geste.Base, geste.Transaction, c, ct));
        if (action is null || !proposees.Contains(action))
            return IssueGeste.Refuser(sansAction ?? (action is null
                ? $"Action NPAI inconnue : « {t.Action} » ({string.Join(", ", proposees.Select(p => $"{p} = {Actions[p]}"))})."
                : $"« {Actions[action]} » n'est pas reprise par RIG v3 (actions proposées : {string.Join(", ", proposees.Select(p => Actions[p]))})."));
        var d = c.Dossier!;

        var nom = action == RoutesRecommandes.ActionLrarSiege ? $"NPAI - LRAR - {d.Designation}" : $"NPAI de la demande n°: {c.Numero} - {d.Designation}";
        var (npai, refus) = await DemandesDuGreffe.CreerAsync(geste, CodeProcessus, "V", nom, d.NumeroGestion, ct);
        if (npai is null) return IssueGeste.Refuser(refus!);
        // parametreDemandeTypeNpai (:2152-2170) : l'action, et l'exercice de la demande flashee quand elle en porte une liste.
        var parametres = new List<(string, string)> { ("typeNPAI", action) };
        if (Parametres(c.TexteParametre).TryGetValue("LstIdExer", out var exercices) && exercices.Contains(',', StringComparison.Ordinal))
            parametres.Add(("LstIdExer", exercices));
        var actionRcs = c.IdActionRcs is not null && await ColonneAsync(geste.Base, geste.Transaction, "v2.DEMANDE", "DMND_ID_ACTRC");
        // La date de validation : _newDemande.Cloturer("V") de RIG v2 la pose ; la demande creee par le socle (CreationV2.CreerDemandeAsync) ne
        // la porte pas, meme validee -- c'est elle que « Traitement NPAI déja effectué ... (date) » affiche ensuite.
        await geste.EcrireAsync($"""
            UPDATE v2.DEMANDE SET DMND_ID_DSRCS = @dossier, DMND_TEXTE_PARAMETRE = @p, DMND_DATE_VALIDATION = @maintenant{(actionRcs ? ", DMND_ID_ACTRC = @action" : "")}
            WHERE DMND_ID_DMND = @id
            """, ct, new SqlParameter("@dossier", d.Id), new SqlParameter("@p", Ecrire(parametres)), new SqlParameter("@maintenant", geste.Maintenant),
            new SqlParameter("@action", (object?)c.IdActionRcs ?? DBNull.Value), new SqlParameter("@id", npai.Id));
        // notifierAncienneDemande (:2173-2181) : la demande flashee porte l'action et l'id de la demande NPAI.
        var notes = Parametres(c.TexteParametre).Select(p => (p.Key, p.Value)).Where(p => !string.Equals(p.Key, action, StringComparison.OrdinalIgnoreCase)).ToList();
        notes.Add((action, npai.Id.ToString(CultureInfo.InvariantCulture)));
        await geste.EcrireAsync("UPDATE v2.DEMANDE SET DMND_TEXTE_PARAMETRE = @p WHERE DMND_ID_DMND = @id", ct,
            new SqlParameter("@p", Ecrire(notes)), new SqlParameter("@id", c.Id));

        var traces = new List<TraceGeste>
        {
            new("demande", $"la demande NPAI {npai.Numero} ({Actions[action]}) du dossier {d.NumeroGestion}", npai.Id.ToString(CultureInfo.InvariantCulture),
                "a cree", null, new { Action = action, Courrier = c.Numero, Dossier = d.NumeroGestion, ActionRcs = actionRcs ? c.IdActionRcs : null }),
            new("demande", $"la demande {c.Numero} (courrier revenu NPAI)", c.Id.ToString(CultureInfo.InvariantCulture), "a modifie",
                new { Parametres = c.TexteParametre }, new { Parametres = Ecrire(notes) }),
        };
        if (action != RoutesRecommandes.ActionLrarSiege)
            return new IssueGeste.Fait($"NPAI enregistré : demande {npai.Numero} sur le dossier {d.NumeroGestion}, sans édition ni modification du dossier "
                                       + $"(la demande {c.Numero} est notée traitée).", [.. traces], [npai.Id.ToString(CultureInfo.InvariantCulture)]);

        var (lettre, refusLettre) = await LettresRecommandees.EcrireLettreAsync(geste, codeGreffe, true, npai.Id, npai.Numero, d.DesignationAvecCivilite,
                                                                              d.Siege, d.NumeroGestion, ct);
        if (lettre is null) return IssueGeste.Refuser(refusLettre!);
        traces.AddRange(lettre.Traces);
        return new IssueGeste.Fait($"Courrier renvoyé en LRAR au siège : n° {BordereauLrar.Identifiant(lettre.Numero)}, imprimé produit "
                                   + $"(demande NPAI {npai.Numero} ; la demande {c.Numero} est notée traitée).", [.. traces],
                                   [npai.Id.ToString(CultureInfo.InvariantCulture), EditionsV2.Texte(lettre.IdEdition)])
        {
            Editions = [lettre.Edition],
        };
    }

    /// <summary>Les parametres d'une demande V2, « cle=valeur;cle=valeur », lus comme AmiSystem.ListeParametre (ListeParametre.cs:209-245) :
    /// separateur « ; », cle sans casse, la derniere valeur d'une cle repetee, dans l'ordre de premiere apparition.</summary>
    internal static IReadOnlyDictionary<string, string> Parametres(string texte)
    {
        var parametres = new OrderedDictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var morceau in texte.Split(';', StringSplitOptions.RemoveEmptyEntries))
            if (morceau.Trim().Split('=', 2) is [var cle, var valeur])
                parametres[cle] = valeur;
        return parametres;
    }

    /// <summary>Les parametres ecrits comme RIG v2 les ecrit (« IDDemandeSDCA=4807861;IDUtilisateur=173;SiegeLR=4838663 », RIG_DEV).</summary>
    private static string Ecrire(IEnumerable<(string Cle, string Valeur)> parametres) => string.Join(";", parametres.Select(p => $"{p.Cle}={p.Valeur}"));

    private static async Task<bool> ColonneAsync(SqlConnection cn, SqlTransaction? tx, string table, string colonne)
    {
        await using var cmd = new SqlCommand("SELECT COUNT(*) FROM sys.columns WHERE object_id = OBJECT_ID(@t) AND name = @c", cn, tx);
        cmd.Parameters.AddWithValue("@t", table);
        cmd.Parameters.AddWithValue("@c", colonne);
        return Convert.ToInt32(await cmd.ExecuteScalarAsync(), CultureInfo.InvariantCulture) == 1;
    }
}
