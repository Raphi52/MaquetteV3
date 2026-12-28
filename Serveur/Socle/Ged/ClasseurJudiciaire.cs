using System.Globalization;
using Microsoft.Data.SqlClient;
using RigV3.Contrats.Socle;
using RigV3.Serveur.Socle.Courriels;
using RigV3.Serveur.Socle.EcransGeneres;

namespace RigV3.Serveur.Socle.Ged;

/// <summary>
/// LES DOCUMENTS D'UNE AFFAIRE JUDICIAIRE (SED-010, lot 15 du plan-78e3a1ea, 21/12/2026) : les LIER aux decisions judiciaires de l'affaire et
/// les DIFFUSER par courriel. Le CLASSEMENT (nature, etat, motif de rejet, commentaire) est le geste « Modifier le document » de l'ecran
/// (Serveur/Socle/EcransMain/EcritureGedJud.cs), complete par ce lot de la nature.
///
/// SOURCE (ancien RIG, D:\RigApplication\Source\RIG\DLL\Processus\PROC_GEDJUD) :
///   - LIER : PROC_GED_LIER_DJ.cs (DoInitObject :24-75 -- les instances de l'entite : l'instance elle-meme ; d'une PC, ses instances, celles de
///     sa PC principale et de ses PC jointes ; d'une prevention, celles de ses preventions jointes ; d'une mesure, son instance liee -- puis
///     les decisions de chacune, par numero de role ; aucune : « Il n'y a aucune décision judicaire pour lier le document. ») et
///     ETP_DJ_LINK_DOC\OPE_DJ_LINK_DOC.cs (LierDocs :129-141 : le document lie prend le rang suivant parmi les documents de la decision ;
///     SuppLienDocs :148-178 et Reorder :190-196 : delier renumerote 1..n ; DoSauve :236-271 : VIDIGED_DJ = GUID du document, instance,
///     decision, rang) ;
///   - DIFFUSER : PROC_GEDJUD_EDITION\OPE_GED_EDITION.cs (VerifierDestinataires :312-397 -- « Un mail est requis », la liste des mails au plus
///     2 000 caracteres ; :64-67 « Ce destinataire ne dispose pas d'adresse mail » ; DoGenererLesEditions :482-581 -- par document, une copie
///     de son fichier dans GED_RIG (GedRig.CreateGedRig) ; par destinataire, une edition EMISSION_SIMPLE sans impression, envoyee par mail,
///     designation et adresse du destinataire, document = la copie, objet et texte du courriel, entite source de l'affaire ; le modele de
///     courriel choisi -- ult_cbb_modele_mail, :399-432 -- va dans DMNED_EMAIL_TYPE, :545-546) et DemandeEditionEmail.CreateDemandeEditionEmail
///     (Outils\DLL\RigMetier\Edition\DemandeEditionEmail.cs:242-269 : le courriel de l'edition, objet et texte de l'edition sinon du modele,
///     expediteur et copie du modele).
/// ECARTS NOMMES (docs\reconstruction\editions-ged.md) : la V3 ne cree pas la demande par entite que RIG v2 cree puis cloture (la trace est
/// le journal des gestes, comme les registres judiciaires) ; l'edition est EMISE (E) et son courriel prepare dans DEMANDE_EDITION_EMAIL, que
/// le passage de la file envoie (SED-008, lot 14) -- RIG v2 la pose en G et son tableau des editions l'emet ; les destinataires sont saisis
/// (RIG v2 propose aussi juges, mandataires, parties, experts, institutionnels et listes de distribution de l'affaire).
/// </summary>
internal static class ClasseurJudiciaire
{
    /// <summary>Le code d'entite source d'une edition (DMNED_CODE_ENTITE_SOURCE, OPE_GED_EDITION.cs:548-568) pour un type GED.</summary>
    internal static string EntiteSource(string type) => type == EntitesGed.ProcedureCollective ? "PROC_COLL" : type;

    /// <summary>Le document judiciaire <paramref name="numero"/> : son libelle, son GUID dans la GED judiciaire et son affaire ; null s'il n'est pas
    /// range ; Guid null s'il n'est pas dans la GED judiciaire.</summary>
    internal sealed record DocumentJudiciaire(int Id, string Numero, string Libelle, Guid? Guid, string? TypeEntite, int? IdEntite, string Extension,
                                              byte[]? Empreinte, string? BaseVidiged, Guid? GuidVidiged);

    internal static async Task<DocumentJudiciaire?> DocumentAsync(SqlConnection cn, SqlTransaction? tx, string numero, CancellationToken ct)
    {
        var index = await GedGreffe.TableAsync(cn, tx, "v2.VIDIGED_INDEX", ct);
        await using var cmd = new SqlCommand($"""
            SELECT d.Id, d.Numero, d.Libelle, {(index ? "j.VGIDX_GUID_DOCUMENT, j.VGIDX_TYPE_ENTITE, j.VGIDX_ID_ENTITE" : "CAST(NULL AS uniqueidentifier), CAST(NULL AS varchar(50)), CAST(NULL AS int)")},
                   d.TypeEntite, d.IdEntite, d.Extension, d.Empreinte, d.BaseVidiged, d.GuidVidiged
            FROM sed.DocumentGed AS d
            {(index ? """
                      OUTER APPLY (SELECT TOP (1) x.VGIDX_GUID_DOCUMENT, x.VGIDX_TYPE_ENTITE, x.VGIDX_ID_ENTITE FROM v2.VIDIGED_INDEX AS x
                                   WHERE x.VGIDX_GUID_DOCUMENT = TRY_CONVERT(uniqueidentifier, d.Numero) OR x.VGIDX_GUID_DOCUMENT = d.GuidVidiged
                                   ORDER BY x.VGIDX_ID_VGIDX) AS j
                      """ : "")}
            WHERE d.Numero = @n
            """, cn, tx);
        cmd.Parameters.AddWithValue("@n", numero.Trim());
        await using var r = await cmd.ExecuteReaderAsync(ct);
        if (!await r.ReadAsync(ct)) return null;
        // L'affaire de la GED judiciaire prime (celle que « Modifier le document » change dans RIG v2) ; sinon celle du rangement.
        var typeIndex = r.IsDBNull(4) ? null : GedGreffe.EntiteDeSource(r.GetString(4));
        return new DocumentJudiciaire(r.GetInt32(0), r.GetString(1), r.GetString(2), r.IsDBNull(3) ? null : r.GetGuid(3),
            typeIndex ?? (r.IsDBNull(6) ? null : r.GetString(6)), typeIndex is not null && !r.IsDBNull(5) ? r.GetInt32(5) : r.IsDBNull(7) ? null : r.GetInt32(7),
            r.GetString(8), r.IsDBNull(9) ? null : (byte[])r[9], r.IsDBNull(10) ? null : r.GetString(10), r.IsDBNull(11) ? null : r.GetGuid(11));
    }

    // ===================================================================== LIER

    /// <summary>Les instances dont l'affaire (<paramref name="type"/>, <paramref name="id"/>) peut lier ses documents aux decisions
    /// (PROC_GED_LIER_DJ.DoInitObject :34-66), en SQL : une liste d'identifiants d'instance.</summary>
    private static string? InstancesSql(string type) => type switch
    {
        EntitesGed.Instance => "SELECT i.INSTN_ID_INSTN FROM v2.INSTANCE AS i WHERE i.INSTN_ID_INSTN = @id",
        // pc.GetPCPrincipale.ListeInstances + chaque PC jointe + pc.ListeInstances (ProcedureCollective.cs:1594, :1811-1813, :1841).
        EntitesGed.ProcedureCollective => """
            SELECT i.INSTN_ID_INSTN FROM v2.INSTANCE AS i
            WHERE i.INSTN_ID_PRCLL = @id
               OR i.INSTN_ID_PRCLL IN (SELECT p.PRCLL_ID_PRCLL_PC_JOINTE FROM v2.PROCEDURE_COLLECTIVE AS p WHERE p.PRCLL_ID_PRCLL = @id)
               OR i.INSTN_ID_PRCLL IN (SELECT p.PRCLL_ID_PRCLL FROM v2.PROCEDURE_COLLECTIVE AS p WHERE p.PRCLL_ID_PRCLL_PC_JOINTE = @id)
            """,
        // prevention.ListePreventionsJointes : les preventions dont PREVE_ID_PREVE_JOINTE est elle (Prevention.cs:1748-1756) -- pas les siennes.
        EntitesGed.Prevention => """
            SELECT i.INSTN_ID_INSTN FROM v2.INSTANCE AS i
            WHERE i.INSTN_ID_PREVE IN (SELECT p.PREVE_ID_PREVE FROM v2.PREVENTION AS p WHERE p.PREVE_ID_PREVE_JOINTE = @id)
            """,
        EntitesGed.Mesure => "SELECT m.MSINS_ID_INSTN FROM v2.MESURE AS m WHERE m.MSINS_ID_MSINS = @id AND m.MSINS_ID_INSTN IS NOT NULL",
        _ => null,
    };

    /// <summary>
    /// SED-010 : les decisions auxquelles le document <paramref name="numero"/> peut etre lie (celles des instances de son affaire, par numero
    /// de role puis numero d'ordre), et son rang parmi les documents de chaque decision a laquelle il l'est deja.
    /// </summary>
    internal static async Task<DecisionsDuDocument?> DecisionsAsync(SqlConnection cn, SqlTransaction? tx, string numero, CancellationToken ct)
    {
        if (await DocumentAsync(cn, tx, numero, ct) is not { } d) return null;
        if (d.Guid is not { } guid || d.TypeEntite is null || d.IdEntite is null)
            return new DecisionsDuDocument(d.Numero, d.Libelle, [], "Ce document n'est pas classé dans la GED judiciaire d'une affaire : il ne se lie pas à une décision.");
        if (InstancesSql(d.TypeEntite) is not { } instances || !await GedGreffe.TableAsync(cn, tx, "v2.DECISION_JUDICIAIRE", ct)
            || !await GedGreffe.TableAsync(cn, tx, "v2.VIDIGED_DJ", ct))
            return new DecisionsDuDocument(d.Numero, d.Libelle, [], "Il n'y a aucune décision judicaire pour lier le document.");
        var typesDecision = await GedGreffe.TableAsync(cn, tx, "v2.TYPE_DECISION", ct);
        var decisions = new List<DecisionGed>();
        await using (var cmd = new SqlCommand($"""
            SELECT dj.DCJDC_ID_DCJDC, dj.DCJDC_ID_INSTN, ISNULL(i.INSTN_NUM_ROLE, ''),
                   {(typesDecision ? "ISNULL((SELECT TOP (1) t.R_TYPEDECISI_LIBELLE_ECRAN FROM v2.TYPE_DECISION AS t WHERE t.R_TYPEDECISI_VALEUR = dj.DCJDC_TYPE_DECISION), ISNULL(dj.DCJDC_TYPE_DECISION, ''))" : "ISNULL(dj.DCJDC_TYPE_DECISION, '')")},
                   dj.DCJDC_DATE, (SELECT TOP (1) l.VGDDJ_NUM_ORDRE FROM v2.VIDIGED_DJ AS l WHERE l.VGDDJ_ID_DCJDC = dj.DCJDC_ID_DCJDC AND l.VGDDJ_GUID_DOCUMENT = @guid),
                   (SELECT COUNT(*) FROM v2.VIDIGED_DJ AS l WHERE l.VGDDJ_ID_DCJDC = dj.DCJDC_ID_DCJDC AND l.VGDDJ_GUID_DOCUMENT = @guid)
            FROM v2.DECISION_JUDICIAIRE AS dj
            JOIN v2.INSTANCE AS i ON i.INSTN_ID_INSTN = dj.DCJDC_ID_INSTN
            WHERE dj.DCJDC_ID_INSTN IN ({instances})
            ORDER BY i.INSTN_NUM_ROLE, dj.DCJDC_NUM_ORDRE, dj.DCJDC_ID_DCJDC
            """, cn, tx))
        {
            cmd.Parameters.AddWithValue("@id", d.IdEntite.Value);
            cmd.Parameters.AddWithValue("@guid", guid);
            await using var r = await cmd.ExecuteReaderAsync(ct);
            while (await r.ReadAsync(ct))
                decisions.Add(new DecisionGed(r.GetInt32(0), r.GetInt32(1), r.GetString(2).Trim(), r.GetString(3).Trim(), r.IsDBNull(4) ? null : r.GetDateTime(4),
                    r.GetInt32(6) == 0 ? null : r.IsDBNull(5) ? 0 : Convert.ToInt32(r.GetValue(5), CultureInfo.InvariantCulture)));
        }
        return new DecisionsDuDocument(d.Numero, d.Libelle, [.. decisions], decisions.Count == 0 ? "Il n'y a aucune décision judicaire pour lier le document." : null);
    }

    /// <summary>
    /// SED-010 : lier le document aux decisions <paramref name="l"/>.Decisions (un ensemble : celles qui manquent sont deliees). Une decision
    /// nouvellement liee met le document au rang suivant parmi ses documents ; une decision deliee renumerote les siens 1..n. Refus, rien
    /// d'ecrit : document absent ou hors GED judiciaire, aucune decision liable, decision hors de l'affaire, aucune modification.
    /// </summary>
    internal static async Task<IssueGeste> LierAsync(GesteEnCours geste, LiensDocumentGed l, CancellationToken ct)
    {
        var (cn, tx) = (geste.Base, geste.Transaction);
        if (await DecisionsAsync(cn, tx, l.Numero ?? "", ct) is not { } lus) return IssueGeste.Refuser("Ce document n'est pas dans la GED du greffe : relisez la liste.");
        if (lus.Motif is { } motif) return IssueGeste.Refuser(motif);
        var doc = (await DocumentAsync(cn, tx, l.Numero!, ct))!;
        var voulues = (l.Decisions ?? []).Distinct().ToList();
        foreach (var hors in voulues.Where(v => lus.Decisions.All(x => x.Id != v)))
            return IssueGeste.Refuser($"La décision n° {hors} n'est pas une décision de l'affaire de ce document : elle ne se lie pas.");
        var avant = lus.Decisions.Where(x => x.Ordre is not null).Select(x => x.Id).ToList();
        var aLier = lus.Decisions.Where(x => voulues.Contains(x.Id) && x.Ordre is null).ToList();
        var aDelier = lus.Decisions.Where(x => !voulues.Contains(x.Id) && x.Ordre is not null).ToList();
        if (aLier.Count == 0 && aDelier.Count == 0) return IssueGeste.Refuser("Aucune modification à enregistrer.");

        foreach (var x in aDelier)
        {
            await geste.EcrireAsync("DELETE FROM v2.VIDIGED_DJ WHERE VGDDJ_ID_DCJDC = @d AND VGDDJ_GUID_DOCUMENT = @g", ct,
                new SqlParameter("@d", x.Id), new SqlParameter("@g", doc.Guid!.Value));
            // Reorder (OPE_DJ_LINK_DOC.cs:190-196) : les documents qui restent lies a la decision, 1..n dans leur ordre.
            await geste.EcrireAsync("""
                UPDATE v2.VIDIGED_DJ SET VGDDJ_NUM_ORDRE = n.Rang
                FROM (SELECT VGDDJ_ID_VGDDJ AS Id, ROW_NUMBER() OVER (ORDER BY VGDDJ_NUM_ORDRE, VGDDJ_ID_VGDDJ) AS Rang FROM v2.VIDIGED_DJ WHERE VGDDJ_ID_DCJDC = @d) AS n
                WHERE n.Id = v2.VIDIGED_DJ.VGDDJ_ID_VGDDJ
                """, ct, new SqlParameter("@d", x.Id));
        }
        foreach (var x in aLier)
        {
            int rang;
            await using (var r = await geste.LireAsync("SELECT ISNULL(MAX(VGDDJ_NUM_ORDRE), 0) + 1 FROM v2.VIDIGED_DJ WHERE VGDDJ_ID_DCJDC = @d", ct,
                             new SqlParameter("@d", x.Id)))
            {
                await r.ReadAsync(ct);
                rang = Convert.ToInt32(r.GetValue(0), CultureInfo.InvariantCulture);
            }
            await geste.InsererAsync("v2.VIDIGED_DJ", "VGDDJ_ID_VGDDJ", new Dictionary<string, object?>
            {
                ["VGDDJ_GUID_DOCUMENT"] = doc.Guid!.Value, ["VGDDJ_ID_INSTN"] = x.IdInstance, ["VGDDJ_ID_DCJDC"] = x.Id, ["VGDDJ_NUM_ORDRE"] = (short)rang,
            }, ct);
        }
        var apres = avant.Except(aDelier.Select(x => x.Id)).Concat(aLier.Select(x => x.Id)).ToList();
        var message = (aLier.Count > 0 ? $"Document lié à {aLier.Count} décision(s)" : "") + (aLier.Count > 0 && aDelier.Count > 0 ? ", " : "")
                      + (aDelier.Count > 0 ? $"{(aLier.Count > 0 ? "délié" : "Document délié")} de {aDelier.Count} décision(s)" : "") + ".";
        return IssueGeste.Ecrit(message, [doc.Numero],
            new TraceGeste(GedGreffe.Famille, GedGreffe.Borne($"le document « {doc.Libelle} »", 120), doc.Numero, "a modifie",
                new { Decisions = avant }, new { Decisions = apres }));
    }

    // ===================================================================== DIFFUSER

    /// <summary>Le code processus de RIG v2 (DMND_CODE_PROSS des 2 421 demandes de RIG_DEV).</summary>
    private const string CodeDiffusion = "GEDJUD_EDITION";

    /// <summary>
    /// La demande de l'affaire (<paramref name="type"/>, <paramref name="id"/>), validee : Instance, ProcedureCollective, Prevention ou Mesure.CreateDemande, une audience
    /// nommee de sa date (OPE_GED_EDITION.cs:490-506). RIG_DEV : 4285769 (instance : « role PC », affaire, 2J), 3884948 (PC : son numero, sans affaire).
    /// </summary>
    private static async Task<(SauvegardeInstanceV2.DemandeValidee? Demande, string? Refus)> DemandeDeLAffaireAsync(GesteEnCours geste, string type, int id, CancellationToken ct)
    {
        if (type == EntitesGed.Instance) return await DemandeInstanceAsync(geste, id, ct);
        async Task<(string A, string B, string C, string D)> LireAsync(string table, string colId, params string[] voulues)
        {
            var colonnes = await EditionsV2.ColonnesAsync(geste, table, ct);
            var v = new string[4];
            await using var r = await geste.LireAsync($"""
                SELECT {string.Join(", ", Enumerable.Range(0, 4).Select(i => i < voulues.Length && colonnes.Contains(voulues[i]) ? $"ISNULL(CONVERT(varchar(255), {voulues[i]}), '')" : "''"))}
                FROM {table} WHERE {colId} = @id
                """, ct, new SqlParameter("@id", id));
            var lue = await r.ReadAsync(ct);
            for (var i = 0; i < 4; i++) v[i] = lue ? r.GetString(i).Trim() : "";
            return (v[0], v[1], v[2], v[3]);
        }
        switch (type)
        {
            case EntitesGed.ProcedureCollective:
            {
                var (numero, nom, _, _) = await LireAsync("v2.PROCEDURE_COLLECTIVE", "PRCLL_ID_PRCLL", "PRCLL_NUM_PC", "PRCLL_NOM_AFFAIRE");
                return await SauvegardeInstanceV2.EcrireDemandeAsync(geste, CodeDiffusion, null, nom, numero, numero, [(DemandesRcs.Procedure, id)], ct);
            }
            case EntitesGed.Prevention:
            {
                var (numero, nom, _, _) = await LireAsync("v2.PREVENTION", "PREVE_ID_PREVE", "PREVE_NUM_PRV", "PREVE_NOM_AFFAIRE");
                return await SauvegardeInstanceV2.EcrireDemandeAsync(geste, CodeDiffusion, null, nom, numero, numero, [(DemandesRcs.Prevention, id)], ct);
            }
            case EntitesGed.Mesure:
            {
                var (numero, instance, _, _) = await LireAsync("v2.MESURE", "MSINS_ID_MSINS", "MSINS_NUM_MESURE", "MSINS_ID_INSTN");
                (string, int)[] dossiers = int.TryParse(instance, out var idInstance) ? [(DemandesRcs.Mesure, id), (DemandesRcs.Instance, idInstance)] : [(DemandesRcs.Mesure, id)];
                return await SauvegardeInstanceV2.EcrireDemandeAsync(geste, CodeDiffusion, null, null, numero, numero, dossiers, ct);
            }
            default:
            {
                var (_, heure, typeAudience, chambre) = await LireAsync("pcol.Audience", "Id", "DateAudience", "Heure", "TypeAudience", "Chambre");
                DateTime? jour;
                await using (var r = await geste.LireAsync("SELECT DateAudience FROM pcol.Audience WHERE Id = @id", ct, new SqlParameter("@id", id)))
                    jour = await r.ReadAsync(ct) && r[0] is not DBNull ? Convert.ToDateTime(r[0], CultureInfo.InvariantCulture) : null;
                var nom = $"{jour:dd/MM/yyyy} à {heure}- Type audience : {typeAudience}- Chambre : {chambre}";
                return await SauvegardeInstanceV2.EcrireDemandeAsync(geste, CodeDiffusion, null, nom, "", "", [], ct);
            }
        }
    }

    /// <summary>
    /// Les destinataires proposes pour les documents <paramref name="numeros"/> (OPE_GED_EDITION.DoChargerDonnees, :71-166) : par affaire, ses juges, mandataires, parties,
    /// participants d'une mesure et les institutionnels (les listes des editions d'evenement, EditionsEvenementV2) ; les listes de diffusion actives de l'agent ; puis les
    /// mandataires et juges actifs du greffe (ses deux cases « ajouter tous »). Seuls ceux qui ont une adresse : RIG v2 montre les autres et refuse de les cocher (:64-69).
    /// </summary>
    internal static async Task<DestinataireProposeGed[]> DestinatairesAsync(GesteEnCours geste, IReadOnlyList<string> numeros, CancellationToken ct)
    {
        var liste = new List<DestinataireProposeGed>();
        var vus = new HashSet<(string, string, string)>();
        void Ajouter(string groupe, string? nom, string? adresse)
        {
            var (n, a) = ((nom ?? "").Trim(), (adresse ?? "").Trim().Trim(';'));
            if (a.Length > 0 && vus.Add((groupe, n, a))) liste.Add(new DestinataireProposeGed(groupe, n.Length > 0 ? n : a, a));
        }
        async Task LireAsync(string groupe, string table, string select, string ordre, params string[] colonnes)
        {
            var presentes = await EditionsV2.ColonnesAsync(geste, table, ct);
            if (!colonnes.All(presentes.Contains)) return;
            await using var r = await geste.LireAsync($"{select} ORDER BY {ordre}", ct);
            while (await r.ReadAsync(ct)) Ajouter(groupe, r.IsDBNull(0) ? "" : r.GetString(0), r.IsDBNull(1) ? "" : r.GetString(1));
        }

        var affaires = new List<(string Type, int Id)>();
        foreach (var numero in numeros.Distinct(StringComparer.Ordinal))
            if (await DocumentAsync(geste.Base, geste.Transaction, numero, ct) is { TypeEntite: { } t, IdEntite: { } id } && !affaires.Contains((t, id))) affaires.Add((t, id));
        foreach (var (type, id) in affaires)
        {
            var instance = type == EntitesGed.Instance ? id : (int?)null;
            if (type == EntitesGed.Mesure)
            {
                await using (var r = await geste.LireAsync("SELECT MSINS_ID_INSTN FROM v2.MESURE WHERE MSINS_ID_MSINS = @id", ct, new SqlParameter("@id", id)))
                    instance = await r.ReadAsync(ct) && r[0] is int i ? i : null;
                await LireAsync(GroupesDestinatairesGed.Affaire, "v2.PARTICIPANT", $"""
                    SELECT CONVERT(varchar(255), CONCAT(PRTCP_CIVILITE + ' ', PRTCP_NOM)), CONVERT(varchar(1000), PRTCP_ADRESSE_MAIL) FROM v2.PARTICIPANT WHERE PRTCP_ID_MSINS = {id}
                    """, "PRTCP_ID_PRTCP", "PRTCP_CIVILITE", "PRTCP_NOM", "PRTCP_ADRESSE_MAIL", "PRTCP_ID_MSINS", "PRTCP_ID_PRTCP");
            }
            var acteurs = type switch
            {
                EntitesGed.ProcedureCollective => await EditionsEvenementV2.ListePcAsync(geste, id, ct),
                EntitesGed.Prevention => await EditionsEvenementV2.ListePreventionAsync(geste, id, ct),
                _ when instance is { } i => [.. await EditionsEvenementV2.ActeursInstanceAsync(geste, i, ct), .. await EditionsEvenementV2.DestinatairesInstanceAsync(geste, ct)],
                _ => await EditionsEvenementV2.DestinatairesInstanceAsync(geste, ct),
            };
            foreach (var a in acteurs) Ajouter(GroupesDestinatairesGed.Affaire, a.Libelle, a.Email);
        }
        foreach (var l in await ServiceCourriels.ListesVisiblesAsync(geste.Base, geste.Agent.CompteWindows, ct, transaction: geste.Transaction))
            if (l.Actif) Ajouter(GroupesDestinatairesGed.Listes, l.Libelle, l.Adresses);
        await LireAsync(GroupesDestinatairesGed.Mandataires, "v2.MANDATAIRE_PC",
            "SELECT CONVERT(varchar(255), CONCAT(MNDPC_CIVILITE + ' ', MNDPC_NOM)), CONVERT(varchar(1000), MNDPC_ADRESSE_MAIL) FROM v2.MANDATAIRE_PC WHERE MNDPC_ACTIF = 1", "MNDPC_NOM",
            "MNDPC_CIVILITE", "MNDPC_NOM", "MNDPC_ADRESSE_MAIL", "MNDPC_ACTIF");
        await LireAsync(GroupesDestinatairesGed.Juges, "v2.JUGE",
            "SELECT CONVERT(varchar(255), CONCAT(JUG_CIVILITE + ' ', JUG_PRENOM + ' ', JUG_NOM)), CONVERT(varchar(1000), JUG_ADRESSE_MAIL) FROM v2.JUGE WHERE JUG_ACTIF = 1", "JUG_NOM",
            "JUG_CIVILITE", "JUG_PRENOM", "JUG_NOM", "JUG_ADRESSE_MAIL", "JUG_ACTIF");
        return [.. liste];
    }

    /// <summary>La plus longue liste de mails (VerifierDestinataires, OPE_GED_EDITION.cs:385-390).</summary>
    public const int LongueurMaxMails = 2000;

    /// <summary>Le refus d'une diffusion sans modele : le courriel n'aurait pas d'expediteur, et son envoi echouerait avec le message de RIG v2
    /// (EnvoiDesDocuments, « Certains champs nécessaires à l'envoi du mail ne sont pas renseignés. »).</summary>
    public static readonly string SansModele = $"{MessagesEnvoiDocuments.ChampsManquants} Choisissez un modèle de courriel : il donne l'expéditeur.";

    /// <summary>Les modeles de courriel du greffe (soc.ModeleMessage, la reprise d'EMAIL_MODEL), hors ceux reserves a Amitel, par code.</summary>
    internal static async Task<ModeleCourrielGed[]> ModelesAsync(SqlConnection cn, CancellationToken ct)
    {
        var modeles = new List<ModeleCourrielGed>();
        await using var cmd = new SqlCommand("""
            SELECT Type, ISNULL(NULLIF(LTRIM(RTRIM(LibelleEcran)), ''), Type), Sujet, Corps FROM soc.ModeleMessage WHERE ReserveAmitel = 0 ORDER BY Type
            """, cn);
        await using var r = await cmd.ExecuteReaderAsync(ct);
        while (await r.ReadAsync(ct)) modeles.Add(new ModeleCourrielGed(r.GetString(0).Trim(), r.GetString(1).Trim(), r.GetString(2), r.GetString(3)));
        return [.. modeles];
    }

    /// <summary>Les types de copie conforme que la diffusion propose, celui par defaut marque.</summary>
    internal static async Task<CopieConformeGed[]> CopiesConformesAsync(SqlConnection cn, CancellationToken ct)
    {
        var (types, defaut) = await TamponCopieConforme.TypesAsync(cn, null, ct);
        return [.. types.Select(t => new CopieConformeGed(t.Valeur, t.Libelle, string.Equals(t.Valeur, defaut, StringComparison.OrdinalIgnoreCase)))];
    }

    /// <summary>
    /// La demande d'une instance (Instance.CreateDemande, Instance.cs:4697-4716) : son role, puis le numero de sa PC, de chacune de ses mesures et de sa
    /// prevention -- sans le repertoire general ; un seul sequenceur, 2J, celui de l'instance.
    /// </summary>
    private static async Task<(SauvegardeInstanceV2.DemandeValidee? Demande, string? Refus)> DemandeInstanceAsync(GesteEnCours geste, int id, CancellationToken ct)
    {
        string? role = null, nom = null, pc = null, prevention = null;
        int? affaire = null;
        await using (var r = await geste.LireAsync("""
            SELECT i.INSTN_NUM_ROLE, i.INSTN_NOM_COURANT, i.INSTN_ID_AFFRE, p.PRCLL_NUM_PC, v.PREVE_NUM_PRV
            FROM v2.INSTANCE AS i LEFT JOIN v2.PROCEDURE_COLLECTIVE AS p ON p.PRCLL_ID_PRCLL = i.INSTN_ID_PRCLL LEFT JOIN v2.PREVENTION AS v ON v.PREVE_ID_PREVE = i.INSTN_ID_PREVE
            WHERE i.INSTN_ID_INSTN = @i
            """, ct, new SqlParameter("@i", id)))
            if (await r.ReadAsync(ct))
            {
                string? T(int i) => r.IsDBNull(i) ? null : r.GetString(i).Trim();
                (role, nom, affaire, pc, prevention) = (T(0) ?? "", T(1), r.IsDBNull(2) ? null : r.GetInt32(2), T(3), T(4));
            }
        if (role is null) return (null, $"L'instance {id} du document n'existe plus.");
        var numeros = new List<string?> { role, pc };
        await using (var r = await geste.LireAsync("SELECT MSINS_NUM_MESURE FROM v2.MESURE WHERE MSINS_ID_INSTN = @i ORDER BY MSINS_ID_MSINS", ct, new SqlParameter("@i", id)))
            while (await r.ReadAsync(ct)) numeros.Add(r.IsDBNull(0) ? null : r.GetString(0).Trim());
        numeros.Add(prevention);
        return await SauvegardeInstanceV2.EcrireDemandeAsync(geste, CodeDiffusion, affaire, nom, role, string.Join(" ", numeros.Where(n => !string.IsNullOrEmpty(n))), [(DemandesRcs.Instance, id)], ct);
    }

    /// <summary>Le libelle de l'entite source d'une edition (DMNED_LIBELLE_SOURCE), tel que RIG v2 l'ecrit.</summary>
    private static string? LibelleSource(string type) => type switch
    {
        EntitesGed.Instance => "Instance",
        EntitesGed.ProcedureCollective => "Procédure Collective",
        EntitesGed.Prevention => "Prévention",
        EntitesGed.Mesure => "Mesure",
        _ => null,
    };

    /// <summary>
    /// SED-010 : diffuser les documents <paramref name="d"/>.Documents par courriel. Par document, une copie de son fichier dans GED_RIG ; par
    /// destinataire, une edition d'emission simple (sans impression, envoyee par courriel, designation et adresse, objet et texte, entite
    /// source de l'affaire) emise, et son courriel prepare (v2.DEMANDE_EDITION_EMAIL) que le passage de la file envoie. Refus, rien d'ecrit :
    /// aucun document, aucun destinataire ou adresse, adresse invalide, liste trop longue, document absent, sans affaire ou illisible.
    /// </summary>
    internal static async Task<IssueGeste> DiffuserAsync(GesteEnCours geste, DiffusionGed d, CancellationToken ct)
    {
        var (cn, tx) = (geste.Base, geste.Transaction);
        var numeros = (d.Documents ?? []).Select(n => (n ?? "").Trim()).Where(n => n.Length > 0).Distinct(StringComparer.Ordinal).ToList();
        if (numeros.Count == 0) return IssueGeste.Refuser("Choisissez au moins un document à envoyer.");
        var destinataires = (d.Destinataires ?? []).ToList();
        if (destinataires.Count == 0) return IssueGeste.Refuser("Un mail est requis");
        if (destinataires.FirstOrDefault(x => string.IsNullOrWhiteSpace(x.Adresse)) is { } sansAdresse)
            return IssueGeste.Refuser($"Ce destinataire ne dispose pas d'adresse mail{(string.IsNullOrWhiteSpace(sansAdresse.Designation) ? "" : $" : {sansAdresse.Designation.Trim()}")}");
        if (destinataires.FirstOrDefault(x => !ReglesCourriels.EstAdresse(x.Adresse.Trim())) is { } invalide)
            return IssueGeste.Refuser($"Le mail : '{invalide.Adresse.Trim()}' est incorrect");
        var liste = string.Join(";", destinataires.Select(x => x.Adresse.Trim())) + ";";
        if (liste.Length > LongueurMaxMails)
            return IssueGeste.Refuser($"La liste des mails est trop grande.{Environment.NewLine}Nombre de caractères : {liste.Length - 1}{Environment.NewLine}"
                                      + $"Nombre de caractères max autorisés : {LongueurMaxMails}");

        var documents = new List<(DocumentJudiciaire Doc, byte[] Archive, string NomFichier)>();
        foreach (var numero in numeros)
        {
            if (await DocumentAsync(cn, tx, numero, ct) is not { } doc) return IssueGeste.Refuser($"Le document {numero} n'est pas dans la GED du greffe : relisez la liste.");
            if (doc.TypeEntite is null || doc.IdEntite is null || !EntitesGed.Judiciaires.Contains(doc.TypeEntite))
                return IssueGeste.Refuser($"« {doc.Libelle} » n'est rattaché à aucune affaire judiciaire : il ne se diffuse pas d'ici.");
            var (trouve, archive, nomFichier) = await GedGreffe.ArchiveAsync(cn, tx, doc.Numero, ct);
            var examen = ControleStockage.Examiner(trouve, archive, nomFichier, doc.Extension, doc.Empreinte, doc.BaseVidiged, doc.GuidVidiged);
            if (examen.Nature is not null) return IssueGeste.Refuser($"« {doc.Libelle} » ne se diffuse pas : {examen.Detail}");
            documents.Add((doc, archive!, nomFichier));
        }

        // Le modele (DMNED_EMAIL_TYPE) : il donne l'expediteur, la copie, et l'objet ou le texte laisses vides (CreateDemandeEditionEmail).
        var code = (d.Modele ?? "").Trim();
        if (code.Length == 0) return IssueGeste.Refuser(SansModele);
        string sujetModele, corpsModele;
        string? copieModele;
        bool html;
        await using (var r = await geste.LireAsync("SELECT Sujet, Corps, Copie, CorpsHtml FROM soc.ModeleMessage WHERE Type = @t", ct, new SqlParameter("@t", code)))
        {
            if (!await r.ReadAsync(ct)) return IssueGeste.Refuser(MessagesEnvoiDocuments.ModeleInconnu(code));
            (sujetModele, corpsModele, copieModele, html) = (r.GetString(0), r.GetString(1), r.IsDBNull(2) ? null : r.GetString(2), r.GetBoolean(3));
        }
        // Le type de copie conforme (ult_cbb_copie_conforme, facultatif) : le tampon se pose a la lecture de chaque edition (TamponCopieConforme).
        var tampon = (d.CopieConforme ?? "").Trim();
        if (tampon.Length > 0 && !(await TamponCopieConforme.TypesAsync(cn, tx, ct)).Types.Exists(t => string.Equals(t.Valeur, tampon, StringComparison.OrdinalIgnoreCase)))
            return IssueGeste.Refuser($"Le type de copie conforme « {tampon} » n'existe pas au greffe : relisez la liste.");
        var objet = (d.Objet ?? "").Trim() is { Length: > 0 } o ? o : sujetModele;
        var texte = (d.Texte ?? "") is { Length: > 0 } t ? t : corpsModele;
        var login = geste.Agent.CompteWindows;
        var formatOrigine = (await EditionsV2.ColonnesAsync(geste, "v2.DEMANDE_EDITION_EMAIL", ct)).Contains("DMEEE_IS_ENVOI_MAIL_FORMAT_ORIGINE");
        var editions = new List<int>();
        // La demande du processus, sans nom ni dossier, ouverte avant celles des affaires et validee avec elles (Processus.demande : les 19 envois
        // de RIG_DEV rejoues par RigV3.Repetition rejouer-diffusion-judiciaire).
        if ((await EditionsV2.DemandeProcessusValideeAsync(geste, CodeDiffusion, null, ct)).Refus is { } refusProcessus) return IssueGeste.Refuser(refusProcessus);
        // Une demande GEDJUD_EDITION validee par affaire, dans l'ordre des documents (OPE_GED_EDITION.cs:488-507, cloturee :477-481).
        var demandes = new Dictionary<(string, int), int>();
        foreach (var (doc, archive, nomFichier) in documents)
        {
            var affaire = (doc.TypeEntite!, doc.IdEntite!.Value);
            if (!demandes.TryGetValue(affaire, out var idDemande))
            {
                var (creee, refusDemande) = await DemandeDeLAffaireAsync(geste, affaire.Item1, affaire.Item2, ct);
                if (creee is null) return IssueGeste.Refuser(refusDemande!);
                demandes[affaire] = idDemande = creee.Id;
            }
            // GedRig.CreateGedRig(gedDocument) (OPE_GED_EDITION.cs:520) : une copie du fichier, son propre numero, celui des editions.
            var copie = Guid.NewGuid().ToString("D").ToUpperInvariant();
            await CreationV2.InsererAsync(geste, "v2.GED_RIG", "GDRG_ID_GED_RIG", new Dictionary<string, object?>
            {
                ["GDRG_NUM_DOCUMENT"] = copie, ["GDRG_EXTENSION"] = doc.Extension, ["GDRG_FICHIER"] = archive,
                ["GDRG_NOM_FICHIER"] = nomFichier.Length > 0 ? nomFichier : null, ["GDRG_REFERENCE"] = GedGreffe.ReferenceEdition,
                ["GDRG_LOGIN_NT_ARCHIVAGE"] = GedGreffe.Borne(login, 35), ["GDRG_DATE_ARCHIVAGE"] = geste.Maintenant,
            }, ct);
            foreach (var dest in destinataires)
            {
                var adresse = dest.Adresse.Trim();
                var designation = string.IsNullOrWhiteSpace(dest.Designation) ? adresse : dest.Designation.Trim();
                var id = await EditionsV2.DemandeEditionAsync(geste, idDemande, EditionsV2.SansParametre(doc.Libelle, "EMISSION_SIMPLE"), doc.Libelle,
                    EntiteSource(doc.TypeEntite!), doc.IdEntite!.Value.ToString(CultureInfo.InvariantCulture), null, null, ct,
                    new Dictionary<string, object?>
                    {
                        // Un courriel (512) a une adresse libre, marque « envoye a la validation » (DemandeEdition.cs:3919) : les 71 editions rejouees de RIG_DEV.
                        ["DMNED_MODE_ENVOI"] = 512, ["DMNED_TYPE_DESTINATAIRE"] = "LIBRE", ["DMNED_MAIL_ENVOYE_VALIDATION"] = true, ["DMNED_LIBELLE_SOURCE"] = LibelleSource(doc.TypeEntite!),
                        ["DMNED_IMPRESSION"] = false, ["DMNED_ENVOI_PAR_MAIL"] = true, ["DMNED_DESIGNATION_DESTINATAIRE"] = GedGreffe.Borne(designation, 255),
                        ["DMNED_ADRESSE_MAIL_DESTINATAIRE"] = GedGreffe.Borne(adresse, 500), ["DMNED_PHASE_TRAITEMENT"] = "E",
                        ["DMNED_NUM_DOCUMENT_EDITION"] = copie, ["DMNED_CODE_PROCESSUS"] = null,
                        ["DMNED_EMAIL_SUJET"] = objet.Length > 0 ? objet : null, ["DMNED_EMAIL_CORPS"] = texte.Length > 0 ? texte : null,
                        ["DMNED_EMAIL_TYPE"] = code, ["DMNED_PARAMETRAGE_COPIE_CONFORME"] = tampon.Length > 0 ? tampon : null,
                    });
                // CreateDemandeEditionEmail (:242-269) : l'objet et le texte de l'edition, le type, la copie et le format du modele ; l'expediteur
                // laisse vide est celui du modele au moment de l'envoi (EnvoiDesDocuments.EnvoyerGroupeAsync).
                var ligne = new Dictionary<string, object?>
                {
                    ["DMEEE_ID_DMNED"] = id, ["DMEEE_TYPE"] = code, ["DMEEE_SUJET"] = objet.Length > 0 ? objet : doc.Libelle, ["DMEEE_CORPS"] = texte,
                    ["DMEEE_COPY_TO"] = copieModele, ["DMEEE_CORPS_HTML"] = html, ["DMEEE_TO"] = adresse, ["DMEEE_DATE_CREATION"] = geste.Maintenant,
                };
                if (formatOrigine) ligne["DMEEE_IS_ENVOI_MAIL_FORMAT_ORIGINE"] = false;
                await geste.InsererAsync("v2.DEMANDE_EDITION_EMAIL", "DMEEE_ID_DMEEE", ligne, ct);
                editions.Add(id);
            }
        }
        var message = $"{documents.Count} document(s) diffusé(s) à {destinataires.Count} destinataire(s) : {editions.Count} courriel(s) préparé(s), envoyés au prochain passage de la file.";
        return IssueGeste.Ecrit(message, [.. editions.Select(e => e.ToString(CultureInfo.InvariantCulture))],
            [.. documents.Select(x => new TraceGeste(GedGreffe.Famille, GedGreffe.Borne($"le document « {x.Doc.Libelle} »", 120), x.Doc.Numero, "a cree", null,
                new { Diffusion = destinataires.Select(dd => dd.Adresse.Trim()).ToArray(), Objet = objet, Modele = code, Editions = editions }))]);
    }
}
