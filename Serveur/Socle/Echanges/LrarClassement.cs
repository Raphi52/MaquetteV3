using System.Globalization;
using Microsoft.Data.SqlClient;
using RigV3.Contrats.EcransGeneres;
using RigV3.Contrats.Socle;
using RigV3.Serveur.Numerotation.Compteur;
using RigV3.Serveur.Socle.Comptes;
using RigV3.Serveur.Socle.EcransGeneres;
using RigV3.Serveur.Socle.Ged;

namespace RigV3.Serveur.Socle.Echanges;

public static partial class RetoursLrar
{
    // LE CLASSEMENT DE L'ACCUSE NUMERIQUE DANS LE DOSSIER (lot 3 du plan-30d57fd7, 23/12/2026).
    // CmdPlieuseRetourLaPostePreuveDepotEtAREntrant.cs, branche ACCUSE_RECEPTION de IntegrerRig : le meme aiguillage, dans le meme ordre --
    //   1. une edition du pli vient d'une divergence (_IsDivergence) : la piece « ARN_LRAR » de la divergence ;
    //   2. la demande du pli porte une action RCS (IsActionRCS) : une annexe de l'action, « Avis de réception numérique La poste <pli CIP> » ;
    //   3. sinon la GED judiciaire (VIDIGED_INDEX) de l'affaire de l'edition (_SetDonneesGED, EntiteMere.GetEntiteMere).
    // La PREUVE DE DEPOT n'est pas classee : la V2 l'acquitte (_IntegrerEnveloppePreuveDepot n'est appelee nulle part) ; la V3 la garde dans
    // edi.PieceLrar, ou « Retour de notification démat » l'ouvre.
    // ECARTS NOMMES : le fichier va dans la GED du greffe (v2.GED_RIG, retrouve par son GUID) et non dans VidiGED ; une piece annexe
    // (« VIDIGED_INDEX ») se classe a l'affaire de cette piece, la V2 ecrirait le type « VIDIGED_INDEX », que sa GED judiciaire ne montre pas ;
    // deux editions de la meme divergence comptent pour une (la V2 laisse alors le flux en attente sans fin).

    private const string OrigineAvis = "EDI LA POSTE entrant", AgentPlieuse = "EdiPlieuse";

    private sealed record EditionDuPli(string Source, string Valeur, string Lot, string Destinataire, int? Demande);

    /// <summary>Range l'accuse dans le dossier, dans la transaction du retour ; une affaire introuvable met le flux en erreur, rien n'est ecrit.</summary>
    private static async Task ClasserAvisAsync(SqlConnection bg, SqlTransaction tx, int enveloppe, string numero, string? cip, string? numDemande,
        DateTime distribution, string nom, byte[] pdf, int pages, DateTime maintenant, CancellationToken ct)
    {
        var geste = new GesteEnCours(bg, tx, new GesteEcran(TypeGeste.Creer, [], new Dictionary<string, string>()),
            new Appelant(0, AgentPlieuse, AgentPlieuse, false, false, false), maintenant, new DistributeurNumeros());
        var editions = new List<EditionDuPli>();
        await using (var cmd = new SqlCommand("""
            SELECT DMNED_CODE_ENTITE_SOURCE, CONVERT(varchar(100), DMNED_VALEUR_ID_SOURCE), DMNED_LOT, DMNED_DESIGNATION_DESTINATAIRE, DMNED_ID_DMND
            FROM v2.DEMANDE_EDITION WHERE DMNED_NUM_LRAR = @n ORDER BY DMNED_ID_DMNED
            """, bg, tx))
        {
            cmd.Parameters.AddWithValue("@n", numero);
            await using var r = await cmd.ExecuteReaderAsync(ct);
            while (await r.ReadAsync(ct))
                editions.Add(new((Texte(r, 0) ?? "").Trim(), (Texte(r, 1) ?? "").Trim(), (Texte(r, 2) ?? "").Trim(), Texte(r, 3) ?? "", r.IsDBNull(4) ? null : r.GetInt32(4)));
        }
        int? demande = null, action = null, dossier = null;
        await using (var cmd = new SqlCommand("""
            SELECT TOP (1) d.DMND_ID_DMND, a.Id, a.IdDossier FROM v2.DEMANDE AS d LEFT JOIN rcs.Action AS a ON a.Id = d.DMND_ID_ACTRC
            WHERE d.DMND_NUM_DEMANDE = @d ORDER BY d.DMND_ID_DMND
            """, bg, tx))
        {
            cmd.Parameters.AddWithValue("@d", numDemande ?? "");
            await using var r = await cmd.ExecuteReaderAsync(ct);
            if (await r.ReadAsync(ct))
                (demande, action, dossier) = (r.GetInt32(0), r.IsDBNull(1) ? null : r.GetInt32(1), r.IsDBNull(2) ? null : r.GetInt32(2));
        }

        static bool Entier(string v, out int id) => int.TryParse(v, NumberStyles.Integer, CultureInfo.InvariantCulture, out id);
        var guid = Guid.NewGuid();
        var divergences = editions.Where(e => Entier(e.Valeur, out _) && (e.Source == "DIVERGENCE" || (e.Source == "DEMANDE" && e.Lot == "AMIDIVERGENCE"))).ToList();
        if (divergences.Count > 0)
        {
            var ids = new HashSet<int>();
            foreach (var e in divergences)
            {
                _ = Entier(e.Valeur, out var source);
                if (e.Source == "DIVERGENCE") ids.Add(source);
                else if (source == demande && action is { } a
                         && await GedGreffe.ScalaireAsync(bg, tx, "SELECT TOP (1) DIVER_ID_DIVER FROM v2.DIVERGENCE WHERE DIVER_ID_ACTRC = @a ORDER BY DIVER_ID_DIVER", ct,
                                                          new SqlParameter("@a", a)) is int id) ids.Add(id);
            }
            if (ids.Count != 1) throw new InvalidDataException($"Le pli porte {ids.Count} divergences : l'accusé ne se classe pas.");
            var divergence = ids.Single();
            if (await GedGreffe.ScalaireAsync(bg, tx, "SELECT DIVER_ID_DSRCS FROM v2.DIVERGENCE WHERE DIVER_ID_DIVER = @d", ct, new SqlParameter("@d", divergence)) is not int duDossier)
                throw new InvalidDataException($"Divergence {divergence} introuvable : l'accusé ne se classe pas.");
            var piece = await geste.InsererAsync("v2.DIVERGENCE_PJ", "DIVPJ_ID_DIVPJ", new Dictionary<string, object?>
            {
                ["DIVPJ_ID_DIVER"] = divergence, ["DIVPJ_NOM_FICHIER"] = nom, ["DIVPJ_DATE_CREATION"] = maintenant, ["DIVPJ_IS_DEMAT"] = false,
                ["DIVPJ_GUID"] = guid, ["DIVPJ_NB_PAGE"] = 1, ["DIVPJ_TAILLE"] = pdf.Length, ["DIVPJ_TYPE_PJ"] = "ARN_LRAR",
                ["DIVPJ_NUM_ORDRE"] = 1 + Convert.ToInt32(await GedGreffe.ScalaireAsync(bg, tx, "SELECT COUNT(*) FROM v2.DIVERGENCE_PJ WHERE DIVPJ_ID_DIVER = @d", ct,
                                                                                       new SqlParameter("@d", divergence)), CultureInfo.InvariantCulture),
            }, ct);
            await RangerFichierAsync(geste, guid, nom, pdf, pages, "DIVERGENCE_PJ.DIVPJ_GUID", piece, EntitesGed.DossierRcs, duDossier, distribution, ct);
            return;
        }
        if (action is { } idAction)
        {
            var libelle = "Avis de réception numérique La poste " + (cip ?? "");
            var annexe = await geste.InsererAsync("v2.ACTION_RCS_GED_ANNEXES", "ACRGA_ID_ACRGA", new Dictionary<string, object?>
            {
                ["ACRGA_ID_ACTRC"] = idAction, ["ACRGA_IS_DEMAT"] = false, ["ACRGA_DATE_CREATION"] = maintenant, ["ACRGA_NOM_UTILISATEUR_CREATION"] = AgentPlieuse,
                ["ACRGA_VIDI_EXTENTION"] = "pdf", ["ACRGA_VIDI_SOURCE"] = "EdiPlieuse", ["ACRGA_LIBELLE_PIECE"] = libelle, ["ACRGA_VIDI_GUID"] = guid,
                ["ACRGA_VIDI_NB_PAGE"] = pages, ["ACRGA_VIDI_TAILLE_DOC"] = pdf.Length,
            }, ct);
            await RangerFichierAsync(geste, guid, libelle, pdf, pages, "ACTION_RCS_GED_ANNEXES.ACRGA_VIDI_GUID", annexe, EntitesGed.DossierRcs, dossier, distribution, ct);
            return;
        }

        foreach (var e in editions)
        {
            if (await AffaireAsync(bg, tx, e.Source, e.Valeur, 0, ct) is not { } affaire) continue;
            // _SetDonneesGED : « <role>-LRAR-<destinataire>-<maintenant> <libelle du document> », coupe a 200, destinataire a 100.
            var deposant = GedGreffe.Borne(e.Destinataire, 100);
            var libelle = GedGreffe.Borne($"{affaire.Numero}-LRAR-{deposant}-{maintenant.ToString("dd/MM/yyyy HH:mm:ss", CultureInfo.InvariantCulture)} "
                                          + $"Avis de réception La Poste LRAR, enveloppe {enveloppe}", 200);
            var dossierVidiged = await GedGreffe.ScalaireAsync(bg, tx, """
                SELECT TOP (1) VGIDX_GUID_DOSSIER FROM v2.VIDIGED_INDEX WHERE VGIDX_GUID_DOSSIER IS NOT NULL GROUP BY VGIDX_GUID_DOSSIER ORDER BY COUNT(*) DESC
                """, ct) as Guid? ?? Guid.NewGuid();
            var index = await geste.InsererAsync("v2.VIDIGED_INDEX", "VGIDX_ID_VGIDX", new Dictionary<string, object?>
            {
                ["VGIDX_LIBELLE"] = libelle, ["VGIDX_EXTENSION"] = "pdf", ["VGIDX_DATE_RECEPTION"] = distribution, ["VGIDX_NATURE_DOC"] = "LRAR",
                ["VGIDX_NOM_DEPOSANT"] = deposant, ["VGIDX_TYPE_DEPOSANT"] = "AUTRE", ["VGIDX_ID_ENTITE"] = affaire.Id, ["VGIDX_TYPE_ENTITE"] = affaire.Type,
                ["VGIDX_GUID_DOSSIER"] = dossierVidiged, ["VGIDX_GUID_DOCUMENT"] = guid, ["VGIDX_ETAT"] = "V", ["VGIDX_NB_PAGES"] = 1,
                ["VGIDX_ORIGINE"] = OrigineAvis, ["VGIDX_NUM_LRAR"] = numero, ["VGIDX_TYPE_GED"] = "VIDIGED",
            }, ct);
            await RangerFichierAsync(geste, guid, libelle, pdf, pages, GedGreffe.ReferenceIndex, index, affaire.Type, affaire.Id, distribution, ct);
            await GedGreffe.HistoriqueAsync(geste, guid, "Insertion", ct);
            return;
        }
        throw new InvalidDataException("Non géré pour le moment. Entite mere manquante.");
    }

    /// <summary>Le PDF dans v2.GED_RIG (l'archive de RIG v2), retrouve par son GUID comme une piece numerisee, et son rangement (sed.DocumentGed).</summary>
    private static async Task RangerFichierAsync(GesteEnCours geste, Guid guid, string libelle, byte[] pdf, int pages, string reference, int idSource,
        string typeEntite, int? idEntite, DateTime date, CancellationToken ct)
    {
        var numero = guid.ToString("D").ToUpperInvariant();
        await CreationV2.InsererAsync(geste, "v2.GED_RIG", "GDRG_ID_GED_RIG", new Dictionary<string, object?>
        {
            ["GDRG_NUM_DOCUMENT"] = numero, ["GDRG_EXTENSION"] = "pdf", ["GDRG_FICHIER"] = GedGreffe.Archive(numero + ".pdf", pdf), ["GDRG_NOM_FICHIER"] = numero + ".pdf",
            ["GDRG_REFERENCE"] = reference, ["GDRG_LOGIN_NT_ARCHIVAGE"] = AgentPlieuse, ["GDRG_DATE_ARCHIVAGE"] = geste.Maintenant, ["GDRG_GUID_VIDIGED"] = guid,
        }, ct);
        if (await GedGreffe.RangerAsync(geste, numero, libelle, pages, OriginesGed.Recu, reference, idSource, idEntite is null ? null : typeEntite, idEntite, date, ct) is null)
            throw new InvalidOperationException("L'accusé n'est pas rangé dans la GED du greffe.");
    }

    // EntiteMere.GetEntiteMere (EntiteMere.cs:209-355) : l'affaire d'une edition, par sa source. Les sources qu'une LRAR Premium porte dans
    // RIG_DEV sont EVT_PROC, INSTANCE, VIDIGED_INDEX et DIVERGENCE (55 432 editions, 23/12/2026) ; les autres affaires et la decision suivent.
    private static async Task<(string Type, int Id, string Numero)?> AffaireAsync(SqlConnection bg, SqlTransaction tx, string source, string valeur, int tour, CancellationToken ct)
    {
        if (valeur.Length == 0 || tour > 2) return null;
        async Task<object?[]?> Ligne(string sql, object v)
        {
            await using var cmd = new SqlCommand(sql, bg, tx);
            cmd.Parameters.AddWithValue("@v", v);
            await using var r = await cmd.ExecuteReaderAsync(ct);
            if (!await r.ReadAsync(ct)) return null;
            var valeurs = new object[r.FieldCount];
            r.GetValues(valeurs);
            return [.. valeurs.Select(x => x is DBNull ? null : x)];
        }
        async Task<(string, int, string)?> Entite(string type, string table, string id, string numero, string? source, object v)
            => await Ligne($"SELECT TOP (1) {id}, CONVERT(varchar(40), {numero}) FROM {table} WHERE {(source ?? id)} = @v ORDER BY {id}", v) is [int cle, var n]
                ? (type, cle, (n as string)?.Trim() ?? "") : null;
        var entier = int.TryParse(valeur, NumberStyles.Integer, CultureInfo.InvariantCulture, out var cle) && cle > 0;
        Task<(string, int, string)?> ParSource(string type, string table, string id, string numero, string numSource)
            => entier ? Entite(type, table, id, numero, null, cle) : Entite(type, table, id, numero, numSource, valeur);
        Task<(string, int, string)?> Instance(object v) => Entite(EntitesGed.Instance, "v2.INSTANCE", "INSTN_ID_INSTN", "INSTN_NUM_ROLE", null, v);
        async Task<(string, int, string)?> Evenement(string colonne, object v)
            => await Ligne($"""
                SELECT TOP (1) EVNPR_ID_INSTN, EVNPR_ID_PRCLL, EVNPR_ID_MSINS, EVNPR_ID_PREVE FROM v2.EVENEMENT_PROCEDURE WHERE {colonne} = @v ORDER BY EVNPR_ID_EVNPR
                """, v) switch
            {
                [int i, ..] => await Instance(i),
                [_, int p, ..] => await Entite(EntitesGed.ProcedureCollective, "v2.PROCEDURE_COLLECTIVE", "PRCLL_ID_PRCLL", "PRCLL_NUM_PC", null, p),
                [_, _, int m, _] => await Entite(EntitesGed.Mesure, "v2.MESURE", "MSINS_ID_MSINS", "MSINS_NUM_MESURE", null, m),
                [_, _, _, int p] => await Entite(EntitesGed.Prevention, "v2.PREVENTION", "PREVE_ID_PREVE", "PREVE_NUM_PRV", null, p),
                _ => null,
            };
        switch (source)
        {
            case "INSTANCE": return await ParSource(EntitesGed.Instance, "v2.INSTANCE", "INSTN_ID_INSTN", "INSTN_NUM_ROLE", "INSTN_NUMERO_SOURCE");
            case "PROC_COLL" or "PROCEDURE_COLLECTIVE":
                return await ParSource(EntitesGed.ProcedureCollective, "v2.PROCEDURE_COLLECTIVE", "PRCLL_ID_PRCLL", "PRCLL_NUM_PC", "PRCLL_NUMERO_SOURCE");
            case "MESURE": return await ParSource(EntitesGed.Mesure, "v2.MESURE", "MSINS_ID_MSINS", "MSINS_NUM_MESURE", "MSINS_NUMERO_SOURCE");
            case "PREVENTION": return await ParSource(EntitesGed.Prevention, "v2.PREVENTION", "PREVE_ID_PREVE", "PREVE_NUM_PRV", "PREVE_NUMERO_SOURCE");
            case "EVT_PROC": return await Evenement("EVNPR_NUMERO_SOURCE", valeur);
            case "DECISION_JUD" or "REDA_DECI_JUD" when entier:
                return await Ligne("SELECT DCJDC_ID_INSTN FROM v2.DECISION_JUDICIAIRE WHERE DCJDC_ID_DCJDC = @v", cle) is [int d] ? await Instance(d) : null;
            case "VIDIGED_INDEX" when entier:
                if (await Ligne("SELECT VGIDX_ID_EVNPR, VGIDX_ID_DCJDC, VGIDX_TYPE_ENTITE, VGIDX_ID_ENTITE FROM v2.VIDIGED_INDEX WHERE VGIDX_ID_VGIDX = @v", cle) is not { } piece) return null;
                if (piece[0] is int evenement && await Evenement("EVNPR_ID_EVNPR", evenement) is { } parEvenement) return parEvenement;
                if (piece[1] is int decision && await AffaireAsync(bg, tx, "DECISION_JUD", decision.ToString(CultureInfo.InvariantCulture), tour + 1, ct) is { } parDecision) return parDecision;
                return await AffaireAsync(bg, tx, (piece[2] as string)?.Trim() ?? "", Convert.ToString(piece[3], CultureInfo.InvariantCulture) ?? "", tour + 1, ct);
            default: return null;
        }
    }
}
