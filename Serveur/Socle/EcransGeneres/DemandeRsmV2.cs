using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.Data.SqlClient;
using RigV3.Contrats.EcransGeneres;
using RigV3.Serveur.Socle.EcransMain;
using static RigV3.Serveur.Socle.EcransGeneres.EcrivainInscriptionsEndettement;

namespace RigV3.Serveur.Socle.EcransGeneres;

/// <summary>
/// UNE DEMANDE REÇUE D'INFOGREFFE (flux RSM) dans « Radier », « Renouveler » et « Mentions en marge ». Lot 23 du plan-30d57fd7, 31/12/2026 ; « Saisir une inscription » avait déjà la sienne
/// (EcrivainInscriptionsEndettement.LireDemandeRsmAsync), dont celle-ci reprend les actes projetés, le compte du déclarant et la réponse.
///
/// SOURCE (RIG v2, Release/2026.6.6) : PROC_RADINS.cs, PROC_REN.cs et PROC_MMA.cs (régions « RSM »), PROC_INSCRIPTION_GENERIQUE.cs:505-790, RigMetier\RCS\Demat\DematRsm.cs.
///   - LA DEMANDE : celle que l'agent rouvre dans « Demandes », ou celle dont il saisit le numéro sur l'inscription choisie. L'inscription choisie l'emporte sur le numéro transmis (le bordereau
///     peut le porter faux, PROC_MMA.VisualiserPiecesSiInscriptionASaisir) : la V3 la compare et le DIT, sans refuser ;
///   - LES MOTIFS d'une réclamation, d'une attente ou d'un refus sont ceux qu'Infogreffe sait lire (_SetTypeMotifRSM) ;
///   - LA VALIDATION est refusée tant qu'une pièce reste à qualifier (DoVerifier) ; une mention ou un renouvellement l'est aussi quand une pièce d'acte ne se reprend pas (PROC_MMA.cs:228-252,
///     PROC_REN.cs:585-615), une radiation l'ignore (PROC_RADINS._ReconcilierActesRsm) ; un renouvellement d'un type à un seul acte refuse l'acte de trop ;
///   - LE CLIENT À FACTURER est d'office le compte du déclarant ; LE NOM de la demande garde le numéro d'Infogreffe (_ConserverNumInfogreffeDansNomDemande) ;
///   - LA RÉPONSE à Infogreffe et l'archivage des pièces suivent l'écriture (PorterDecisionRsmAsync ; DMTRSM_ARCHIVAGE_ETAT « 1 »).
/// </summary>
internal static class DemandeRsmV2
{
    /// <summary>La formalité reçue : sa demande, son numéro d'Infogreffe, le type d'inscription qu'elle nomme (vide : aucun), le numéro d'inscription transmis.</summary>
    internal sealed record Formalite(DemandeRsm Demande, string NumeroInfogreffe, string Type, string NumeroVise);

    /// <summary>La formalité que chaque écran reprend (DMTRSM_TYPE_FORMALITE).</summary>
    private static readonly Dictionary<string, (string Type, string Quoi)> Formalites = new(StringComparer.Ordinal)
    {
        [EcrivainRadiationInscription.Processus] = ("FORMALITE_RAD_RSM", "une radiation"),
        [EcrivainRenouvellementInscription.Processus] = ("FORMALITE_REN_RSM", "un renouvellement"),
        ["MMA"] = ("FORMALITE_MOD_RSM", "une mention en marge"),
    };

    private static IssueGeste Rouge(string message) => IssueGeste.Refuser(IssueGeste.Champ(LecteurMentionsEnMarge.SectionDecision, ChampDemandeRsm, message));

    /// <summary>La demande décidée, avec la formalité reçue qu'elle porte : celle de la demande rouverte, ou celle dont l'agent a saisi le numéro. Sans formalité, la demande telle quelle.</summary>
    internal static async Task<(EcrivainMentionsEnMarge.Demande? Demande, IssueGeste? Refus)> LireAsync(GesteEnCours geste, EcrivainMentionsEnMarge.Demande d, CancellationToken ct)
    {
        var numero = CreationV2.Saisi(geste, LecteurMentionsEnMarge.SectionDecision, ChampDemandeRsm);
        if (!await DemandeClotureeV2.TableAsync(geste, "v2.DEMAT_RSM", ct))
            return numero.Length == 0 ? (d, null) : (null, Rouge("La base du greffe n'a pas la table des formalités RSM (DEMAT_RSM) : aucune formalité n'y est reçue."));
        if (d.Id == 0 && numero.Length == 0) return (d, null);
        if (d.Id != 0 && numero.Length > 0 && numero != d.Numero) return (null, Rouge($"La demande {d.Numero} est déjà ouverte : videz ce champ, ou choisissez l'inscription dans la liste pour reprendre {numero}."));
        var attendue = Formalites[d.Processus];
        int id, idDemat;
        string code, etat, type, categorie, json, uuid, infogreffe;
        await using (var r = await geste.LireAsync("""
            SELECT TOP (1) d.Id, RTRIM(d.CodeFonction) AS Code, RTRIM(d.Etat) AS Etat, d.NumeroDemande, m.DMTRSM_ID_DMTRSM, m.DMTRSM_TYPE_FORMALITE, m.DMTRSM_CATEGORIE_SURETE,
                   m.DMTRSM_JSON_FORMALITE, m.DMTRSM_UUID_FORMALITE, m.DMTRSM_NUM_INFOGREFFE
            FROM rcs.Demande AS d WITH (UPDLOCK, HOLDLOCK) LEFT JOIN v2.DEMAT_RSM AS m ON m.DMTRSM_ID_DMND = d.Id
            WHERE (@id <> 0 AND d.Id = @id) OR (@id = 0 AND d.NumeroDemande = @n) ORDER BY m.DMTRSM_ID_DMTRSM DESC
            """, ct, new SqlParameter("@id", d.Id), new SqlParameter("@n", numero)))
        {
            if (!await r.ReadAsync(ct)) return (null, Rouge($"Aucune demande ne porte le numéro {numero}."));
            (id, code, etat, idDemat) = (r.GetInt32(0), FormeLigne.Texte(r, "Code"), FormeLigne.Texte(r, "Etat"), r["DMTRSM_ID_DMTRSM"] is int x ? x : 0);
            (type, categorie, json) = (FormeLigne.Texte(r, "DMTRSM_TYPE_FORMALITE").Trim(), FormeLigne.Texte(r, "DMTRSM_CATEGORIE_SURETE").Trim(), FormeLigne.Texte(r, "DMTRSM_JSON_FORMALITE"));
            (uuid, infogreffe) = (FormeLigne.Texte(r, "DMTRSM_UUID_FORMALITE").Trim(), FormeLigne.Texte(r, "DMTRSM_NUM_INFOGREFFE").Trim());
        }
        // Une demande rouverte que l'agent avait saisie lui-même n'a pas de formalité : elle se traite comme avant.
        if (idDemat == 0) return d.Id != 0 ? (d, null) : (null, Rouge($"La demande {numero} n'a pas été reçue par le flux RSM (aucune ligne DEMAT_RSM)."));
        if (d.Id == 0)
        {
            if (code != d.Processus || !string.Equals(type, attendue.Type, StringComparison.OrdinalIgnoreCase))
                return (null, Rouge($"La demande {numero} ne demande pas {attendue.Quoi} : ouvrez-la dans son écran (processus {code})."));
            if (etat is "V" or "T" or "O" or "X")
                return (null, Rouge($"La demande {numero} est déjà {(etat == "O" ? "refusée" : etat == "X" ? "supprimée" : "validée")} : sa formalité RSM est traitée."));
            d = d with { Id = id, Numero = numero, Etat = etat, LibelleEtat = "Reçue d'Infogreffe" };
        }
        var typeRig = "";
        if (categorie.Length > 0)
            await using (var r = await geste.LireAsync("SELECT TOP (1) Code FROM rcs.TypeSurete WHERE CodeNational = @c", ct, new SqlParameter("@c", categorie)))
                if (await r.ReadAsync(ct)) typeRig = r.GetString(0).Trim();
        return (d with { Rsm = new Formalite(new DemandeRsm(id, d.Numero, idDemat, [], await CompteDeclarantAsync(geste, json, ct), uuid), infogreffe, typeRig, NumeroVise(json)) }, null);
    }

    /// <summary>Le numéro de l'inscription que la formalité vise (body.bordereau.numero_inscription_initiale, IfgRsm.Json.cs) ; vide s'il manque ou si le JSON est illisible.</summary>
    private static string NumeroVise(string json)
    {
        try
        {
            return json.Length > 0 && JsonNode.Parse(json)?["body"]?["bordereau"]?["numero_inscription_initiale"] is JsonValue v && v.TryGetValue<string>(out var n) ? n.Trim() : "";
        }
        catch (Exception e) when (e is JsonException or InvalidOperationException) { return ""; }
    }

    /// <summary>Les pièces à qualifier de la formalité (DematCrefoPJ.IsAQualifier : sans type, ou d'une catégorie qui n'est ni une liasse, ni un acte, ni un justificatif) ; null : aucune.</summary>
    internal static async Task<string?> AQualifierAsync(GesteEnCours geste, int idDemat, CancellationToken ct)
    {
        if (!await DemandeClotureeV2.TableAsync(geste, "v2.DEMAT_CREFO_PJ", ct)) return null;
        await using var r = await geste.LireAsync("""
            SELECT COUNT(*) FROM v2.DEMAT_CREFO_PJ AS p LEFT JOIN v2.TYPE_PJ_CREFO AS t ON t.R_TYPEPJCREF_VALEUR = p.DMCOPJ_TYPE_PJ_CREFO
            WHERE p.DMCOPJ_ID_DMTRSM = @d AND ISNULL(p.DMCOPJ_SUPPRIME, 0) = 0
              AND ISNULL(UPPER(RTRIM(t.R_TYPEPJCREF_CATEG_PJ)), '') NOT IN ('1-LIASSE1', '1-LIASSE2', '1-LIASSEBE', '2-ACTE', '3-JUSTIF')
            """, ct, new SqlParameter("@d", idDemat));
        await r.ReadAsync(ct);
        var n = r.GetInt32(0);
        return n == 0 ? null : $"Il reste {(n == 1 ? "une pièce" : $"{n} pièces")} à qualifier dans la visualisation des pièces.";
    }

    /// <summary>
    /// Les actes que les pièces reçues apportent à une VALIDATION, ou le refus de RIG v2. Une radiation les juge sur le type de la formalité et passe les autres ; une mention et un
    /// renouvellement les jugent sur le type de l'inscription, <paramref name="type"/>, et refusent la première qui ne se reprend pas.
    /// </summary>
    /// <param name="sujet">« La mention », « Le renouvellement » ; null pour une radiation.</param>
    /// <param name="designee">« désignée », « renouvelée ».</param>
    internal static async Task<(IReadOnlyList<ActeSaisi> Actes, IssueGeste? Refus)> ActesAsync(GesteEnCours geste, EcrivainMentionsEnMarge.Demande d, string type, DateTime date, string? sujet, string designee, CancellationToken ct)
    {
        if (d.Rsm is not { } f) return ([], null);
        if (await AQualifierAsync(geste, f.Demande.IdDemat, ct) is { } aQualifier) return ([], Rouge(aQualifier));
        var (actes, ecartees) = await ActesDesPiecesAsync(geste, f.Demande.IdDemat, sujet is null && f.Type.Length > 0 ? f.Type : type, radiation: sujet is null, ct);
        if (sujet is null) return (actes, null);
        if (actes.Count > 0 && await ParametreAsync(geste, type, "EtatActeEnd", date, ct) is not ("1" or "2" or "3" or "4"))
        {
            ecartees.AddRange(actes.Select(a => $"pièce {a.IdPiece} : le type d'inscription {type} ne porte pas d'actes"));
            actes.Clear();
        }
        if (ecartees.Count == 0) return (actes, null);
        var message = $"{sujet} ne peut pas reprendre {ecartees.Count} pièce(s) d'acte reçue(s) : {string.Join(" ; ", ecartees)}. ";
        return ([], Rouge(message + (f.Type.Length > 0 && !string.Equals(f.Type, type, StringComparison.OrdinalIgnoreCase)
            ? $"La formalité concerne le type d'inscription {f.Type} et l'inscription {designee} est de type {type} : " +
              (designee == "désignée" ? "vérifiez l'inscription désignée. Sinon, requalifiez" : "requalifiez") + " les pièces dans la visualisation des pièces ou réclamez la formalité."
            : "Requalifiez-les dans la visualisation des pièces avant de valider.")));
    }

    /// <summary>Le refus d'un renouvellement qui porterait plus d'un acte alors que son type n'en admet qu'un (PROC_REN.DoVerifier) ; null : il passe.</summary>
    internal static async Task<IssueGeste?> UnSeulActeAsync(GesteEnCours geste, IReadOnlyList<ActeSaisi> actes, int idInscription, string type, DateTime date, CancellationToken ct)
    {
        if (actes.Count == 0 || await ParametreAsync(geste, type, "EtatActeEnd", date, ct) is "3" or "4") return null;
        await using var r = await geste.LireAsync("""
            SELECT COUNT(*) FROM rcs.ActeSurete AS a LEFT JOIN rcs.FormaliteSurete AS f ON f.Id = a.IdFormalite WHERE a.IdSurete = @i AND a.TypeActe IS NOT NULL AND ISNULL(f.Nature, N'') NOT IN (N'Radiation', N'Mention')
            """, ct, new SqlParameter("@i", idInscription));
        await r.ReadAsync(ct);
        var nombre = r.GetInt32(0) + actes.Count;
        return nombre <= 1 ? null : Rouge($"Le type d'inscription {type} n'admet qu'un acte et l'inscription renouvelée en porterait {nombre}, dont au moins un issu des pièces reçues. " +
            "Requalifiez la pièce dans la visualisation des pièces, en justificatif ou en pièce à qualifier pour réclamer la formalité : supprimer un acte recopié ne suffit pas.");
    }

    /// <summary>Le nom de la demande, le numéro d'Infogreffe en tête s'il n'y est pas (_ConserverNumInfogreffeDansNomDemande).</summary>
    internal static string Nom(EcrivainMentionsEnMarge.Demande d, string nom)
    {
        if (d.Rsm is not { NumeroInfogreffe: { Length: > 0 } numero } || nom.Contains(numero, StringComparison.Ordinal)) return nom;
        nom = nom.Trim().Length == 0 ? numero : $"{numero} - {nom}";
        return nom.Length > 255 ? nom[..255] : nom;
    }

    /// <summary>La demande reçue rejoint l'inscription que l'agent a choisie : son lien, son numéro indicatif, son nom. Rien sans formalité.</summary>
    internal static async Task RattacherAsync(GesteEnCours geste, EcrivainMentionsEnMarge.Demande d, CancellationToken ct)
    {
        if (d.Rsm is null) return;
        await geste.EcrireAsync("UPDATE rcs.Demande SET Nom = LEFT(@nom, 255), NumeroIndicatif = LEFT(@numero, 14) WHERE Id = @id", ct, new SqlParameter("@nom", Nom(d, d.Nom)),
            new SqlParameter("@numero", d.NumeroInscription), new SqlParameter("@id", d.Id));
        await DemandesRcs.LierAsync(geste, d.Id, ct, ("IdSurete", d.IdInscription));
    }

    /// <summary>La décision part à Infogreffe : à la validation, les pièces passent d'abord en attente d'archivage. Rend ce que le message en dit, « ; » compris ; vide sans formalité.</summary>
    /// <param name="etat">V, O, N ou W.</param>
    /// <param name="detail">Le détail de la décision qui vient de s'écrire ; null : le dernier de la demande.</param>
    internal static async Task<string> RepondreAsync(GesteEnCours geste, EcrivainMentionsEnMarge.Demande d, string etat, int? detail, CancellationToken ct)
    {
        if (d.Rsm is not { } f) return "";
        if (etat == "V")
            await geste.EcrireAsync("UPDATE v2.DEMAT_RSM SET DMTRSM_ARCHIVAGE_ETAT = '1' WHERE DMTRSM_ID_DMTRSM = @id AND DMTRSM_ARCHIVAGE_ETAT IS NULL", ct, new SqlParameter("@id", f.Demande.IdDemat));
        var issue = await PorterDecisionRsmAsync(geste, f.Demande, etat, detail ?? await DernierDetailAsync(geste, d.Id, ct), ct);
        return $" ; formalité RSM {d.Numero} : {issue}" + (f.NumeroVise.Length > 0 && f.NumeroVise != d.NumeroInscription ? $" ; Infogreffe visait l'inscription {f.NumeroVise}" : "");
    }
}
