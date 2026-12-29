using System.Globalization;
using System.Text.Json;
using Microsoft.Data.SqlClient;
using RigV3.Contrats.Socle;
using RigV3.Serveur.Socle.EcransGeneres;

namespace RigV3.Serveur.Socle.Demandes;

/// <summary>
/// LES EVENEMENTS ATTENDUS D'UNE DEMANDE, etape 1DMDATT « élément attendu, motif et avis » de MDEMANDE (lot 2 du plan-30d57fd7, 23/12/2026).
///
/// SOURCES (RIG_DEV, MODELE_PROCESSUS 1223, operations DMDELTAT, DMDEVDET, DMDMOT ; les ULT dans D:\RigApplication\Source\VB6\Bin Ult) :
///   - DMDELTAT : le type (rcs.TypeReclamation, obligatoire), « état survenu », la date de transmission, le dossier attendu pour CDA et VDA, la demande attendue pour VDM et
///     VDA (ULT_FMENTION\ULT_R0EVA_1.cls) ; le traitement attendu et la date attendue y sont inactifs ;
///   - DMDEVDET : par suite donnee, la date de traitement et la suite se lisent, la date de reception de la regularisation se saisit ;
///   - DMDMOT : par motif, son code (ref.Motif, obligatoire) et son texte, d'office le libelle developpe du code (ULT_EHEURTIER_BASIC\ULT_3CDD.cls).
/// RELEVE (RIG_DEV, MDEMANDE validees depuis 2025) : 5 passages ont cree un evenement (262595, 252873, 252345, 242259 : RINFO, un motif de rang 1, ni date de
/// transmission ni suite) ; les 3 541 autres evenements relus existaient, crees par une reclamation ou un refus (ReclamationRefusV2).
/// </summary>
internal static class EvenementsAttendusV2
{
    private const string Table = "rcs.Reclamation", Motif = "rcs.ReclamationMotif";

    /// <summary>La forme comparee et gardee au journal des gestes.</summary>
    internal static string Texte(EvenementAttendu[] evenements) => evenements.Length == 0 ? "" : JsonSerializer.Serialize(evenements);

    internal static async Task<EvenementAttendu[]> LireAsync(SqlConnection cn, SqlTransaction? tx, int idDemande, CancellationToken ct)
    {
        await using var cmd = new SqlCommand($"""
            SELECT Id, TypeReclamation, EstSurvenue, TransmiseLe, DossierAttendu, DemandeAttendue
            FROM rcs.Reclamation WHERE IdDemande = @d ORDER BY Id;
            SELECT s.IdReclamation, s.Id, s.TraiteeLe, s.EtatDemande, e.Libelle, s.RecueLe
            FROM rcs.ReclamationSuite AS s JOIN rcs.Reclamation AS a ON a.Id = s.IdReclamation
            LEFT JOIN {DemandesRcs.Etats} AS e ON e.Code = s.EtatDemande
            WHERE a.IdDemande = @d ORDER BY s.Id;
            SELECT m.IdReclamation, m.Id, m.Motif, m.Texte
            FROM rcs.ReclamationMotif AS m JOIN rcs.Reclamation AS a ON a.Id = m.IdReclamation
            WHERE a.IdDemande = @d ORDER BY m.Ordre, m.Id;
            """, cn, tx);
        cmd.Parameters.AddWithValue("@d", idDemande);
        await using var r = await cmd.ExecuteReaderAsync(ct);
        var evenements = new List<EvenementAttendu>();
        while (await r.ReadAsync(ct))
            evenements.Add(new EvenementAttendu(r.GetInt32(0), LectureDemande.Texte(r, "TypeReclamation"), r["EstSurvenue"] is true, r["TransmiseLe"] as DateTime?,
                LectureDemande.Texte(r, "DossierAttendu"), LectureDemande.Texte(r, "DemandeAttendue"), [], []));
        var suites = new List<(int Evenement, SuiteAttendue Suite)>();
        await r.NextResultAsync(ct);
        while (await r.ReadAsync(ct))
            suites.Add((r.GetInt32(0), new SuiteAttendue(r.GetInt32(1), r["TraiteeLe"] as DateTime?,
                LectureDemande.Texte(r, "Libelle") is { Length: > 0 } l ? l : LectureDemande.Texte(r, "EtatDemande"), r["RecueLe"] as DateTime?)));
        var motifs = new List<(int Evenement, MotifAttendu Motif)>();
        await r.NextResultAsync(ct);
        while (await r.ReadAsync(ct))
            motifs.Add((r.GetInt32(0), new MotifAttendu(r.GetInt32(1), LectureDemande.Texte(r, "Motif"), LectureDemande.Texte(r, "Texte"))));
        return [.. evenements.Select(e => e with
        {
            Suites = [.. suites.Where(s => s.Evenement == e.Id).Select(s => s.Suite)], Motifs = [.. motifs.Where(m => m.Evenement == e.Id).Select(m => m.Motif)],
        })];
    }

    /// <summary>Ce que « Modifier » montre en plus de la fiche (<see cref="ComplementModification"/>).</summary>
    internal static async Task<ComplementModification> ComplementAsync(SqlConnection cn, SqlTransaction? tx, DemandeLue d, CancellationToken ct)
    {
        async Task<List<(string Valeur, string Libelle, string Texte)>> Liste(string sql)
        {
            await using var cmd = new SqlCommand(sql, cn, tx);
            await using var r = await cmd.ExecuteReaderAsync(ct);
            var lignes = new List<(string, string, string)>();
            while (await r.ReadAsync(ct)) lignes.Add((LectureDemande.Texte(r, "Valeur"), LectureDemande.Texte(r, "Libelle"), LectureDemande.Texte(r, "Texte")));
            return lignes;
        }
        var agents = (await Liste("SELECT Id AS Valeur, CONCAT(Nom, ' ', Prenom) AS Libelle, '' AS Texte FROM soc.Compte WHERE IdV2 IS NOT NULL ORDER BY 2, 1"));
        var types = await Liste("""
            SELECT Code AS Valeur, Libelle, '' AS Texte FROM rcs.TypeReclamation
            WHERE EstActif = 1 ORDER BY Libelle
            """);
        var motifs = await Liste("""
            SELECT Code AS Valeur, Libelle, LibelleDeveloppe AS Texte FROM ref.Motif
            WHERE EstActif = 1 ORDER BY Libelle
            """);
        var registre = d.IdAction is not null || (await CorrectionDemandeV2.ActiviteAsync(cn, tx, d.Processus, ct))?.Activite is "IMMAT" or "MODIF" or "RADIA" or "DACT" or "DCAT";
        return new ComplementModification(d.IdAgent, [.. agents.Select(a => new ChoixActivite(a.Valeur, a.Libelle.Trim()))], d.ArriveeRegistre, registre, d.Evenements,
            [.. types.Select(t => new ChoixActivite(t.Valeur, t.Libelle))], [.. motifs.Select(m => new MotifPossible(m.Valeur, m.Libelle, m.Texte))]);
    }

    /// <summary>
    /// Les evenements tels qu'ils resteront, controles : un evenement que l'agent n'envoie pas ne change pas ; une suite ne change que sa date de reception ; un dossier ou une
    /// demande attendus que le type n'admet pas restent ceux de la base ; un texte de motif vide prend le libelle developpe du code. Le refus, si un type ou un motif manque.
    /// </summary>
    internal static async Task<(EvenementAttendu[]? Evenements, string? Refus)> PreparerAsync(SqlConnection cn, SqlTransaction tx, EvenementAttendu[] lus, EvenementAttendu[] saisis,
                                                                                               CancellationToken ct)
    {
        async Task<string?> Developpe(string table, string cle, string texte, string code)
        {
            await using var cmd = new SqlCommand($"SELECT ISNULL({texte}, '') FROM {table} WHERE {cle} = @c", cn, tx);
            cmd.Parameters.Add(new SqlParameter("@c", System.Data.SqlDbType.VarChar, 10) { Value = code });
            return await cmd.ExecuteScalarAsync(ct) as string;
        }
        var prets = new List<EvenementAttendu>();
        foreach (var lu in lus) if (saisis.All(s => s.Id != lu.Id)) prets.Add(lu);
        foreach (var s in saisis)
        {
            var lu = s.Id is { } id ? lus.FirstOrDefault(e => e.Id == id) : null;
            if (s.Id is not null && lu is null) return (null, "Un évènement attendu a disparu de la demande depuis que vous l'avez ouverte. Rouvrez-la : rien n'est modifié.");
            var type = s.Type?.Trim() ?? "";
            if (type.Length == 0) return (null, "« Évènement attendu » : le type est obligatoire. Rien n'est modifié.");
            if (type != lu?.Type && await Developpe("rcs.TypeReclamation", "Code", "Libelle", type) is null)
                return (null, $"« Évènement attendu » : le type « {type} » n'existe pas dans ce greffe. Rien n'est modifié.");
            var motifs = new List<MotifAttendu>();
            foreach (var m in s.Motifs ?? [])
            {
                var avant = lu?.Motifs.FirstOrDefault(x => x.Id == m.Id && m.Id is not null);
                if (m.Id is not null && avant is null) return (null, "Un motif a disparu de la demande depuis que vous l'avez ouverte. Rouvrez-la : rien n'est modifié.");
                var code = m.Code?.Trim() ?? "";
                if (code.Length == 0) return (null, "« Type de motif » est obligatoire pour chaque motif. Rien n'est modifié.");
                var texte = m.Texte?.Trim() ?? "";
                if (code != avant?.Code || texte.Length == 0)
                {
                    if (await Developpe("ref.Motif", "Code", "LibelleDeveloppe", code) is not { } developpe)
                        return (null, $"Le motif « {code} » n'existe pas dans ce greffe. Rien n'est modifié.");
                    if (texte.Length == 0) texte = developpe.Trim();
                }
                motifs.Add(new MotifAttendu(m.Id, code, texte));
            }
            var suites = (lu?.Suites ?? []).Select(x => s.Suites?.FirstOrDefault(y => y.Id == x.Id) is { } saisie ? x with { Reception = saisie.Reception } : x);
            var (dossier, demande) = (type is "CDA" or "VDA" ? s.Dossier?.Trim() ?? "" : lu?.Dossier ?? "", type is "VDM" or "VDA" ? s.Demande?.Trim() ?? "" : lu?.Demande ?? "");
            if (dossier.Length > 10 || demande.Length > 10) return (null, "« Évènement attendu » : le numéro du dossier ou de la demande attendus tient sur 10 caractères. Rien n'est modifié.");
            prets.Add(new EvenementAttendu(s.Id, type, s.Survenu, s.Transmission, dossier, demande, [.. suites], [.. motifs]));
        }
        return ([.. prets.OrderBy(e => e.Id ?? int.MaxValue)], null);
    }

    internal static async Task EcrireAsync(GesteEnCours geste, int idDemande, EvenementAttendu[] avant, EvenementAttendu[] apres, CancellationToken ct)
    {
        static object Date(DateTime? d) => (object?)d ?? DBNull.Value;
        static object? Vide(string? s) => string.IsNullOrEmpty(s) ? null : s;
        foreach (var e in apres)
        {
            var lu = avant.FirstOrDefault(a => a.Id == e.Id && e.Id is not null);
            if (lu is not null && Texte([lu]) == Texte([e])) continue;
            int id;
            if (lu is null)
                id = await geste.InsererAsync(Table, "Id", new Dictionary<string, object?>
                {
                    ["IdDemande"] = idDemande, ["TypeReclamation"] = e.Type, ["EstSurvenue"] = e.Survenu, ["TransmiseLe"] = e.Transmission,
                    ["DossierAttendu"] = Vide(e.Dossier), ["DemandeAttendue"] = Vide(e.Demande),
                }, ct);
            else
            {
                id = lu.Id!.Value;
                await geste.EcrireAsync("""
                    UPDATE rcs.Reclamation SET TypeReclamation = @type, EstSurvenue = @survenu, TransmiseLe = @transmis,
                                                    DossierAttendu = NULLIF(@dossier, ''), DemandeAttendue = NULLIF(@demande, '')
                    WHERE Id = @id
                    """, ct, new SqlParameter("@type", e.Type), new SqlParameter("@survenu", e.Survenu), new SqlParameter("@transmis", System.Data.SqlDbType.DateTime2) { Value = Date(e.Transmission) },
                    new SqlParameter("@dossier", e.Dossier ?? ""), new SqlParameter("@demande", e.Demande ?? ""), new SqlParameter("@id", id));
                foreach (var s in e.Suites.Where(s => lu.Suites.First(x => x.Id == s.Id).Reception != s.Reception))
                    await geste.EcrireAsync("UPDATE rcs.ReclamationSuite SET RecueLe = @recue WHERE Id = @id", ct,
                        new SqlParameter("@recue", System.Data.SqlDbType.DateTime2) { Value = Date(s.Reception) }, new SqlParameter("@id", s.Id));
                foreach (var retire in lu.Motifs.Where(m => e.Motifs.All(x => x.Id != m.Id)))
                    await geste.EcrireAsync("DELETE FROM rcs.ReclamationMotif WHERE Id = @id", ct, new SqlParameter("@id", retire.Id!.Value));
            }
            foreach (var m in e.Motifs)
            {
                if (m.Id is { } idMotif)
                {
                    if (lu!.Motifs.First(x => x.Id == idMotif) != m)
                        await geste.EcrireAsync("UPDATE rcs.ReclamationMotif SET Motif = @code, Texte = NULLIF(@texte, '') WHERE Id = @id", ct,
                            new SqlParameter("@code", m.Code), new SqlParameter("@texte", m.Texte ?? ""), new SqlParameter("@id", idMotif));
                    continue;
                }
                short ordre;
                await using (var r = await geste.LireAsync("SELECT ISNULL(MAX(Ordre), 0) + 1 FROM rcs.ReclamationMotif WHERE IdReclamation = @e", ct, new SqlParameter("@e", id)))
                {
                    await r.ReadAsync(ct);
                    ordre = Convert.ToInt16(r.GetValue(0), CultureInfo.InvariantCulture);
                }
                await geste.InsererAsync(Motif, "Id", new Dictionary<string, object?>
                {
                    ["IdReclamation"] = id, ["Motif"] = m.Code, ["Ordre"] = ordre, ["Texte"] = Vide(m.Texte), ["EstLeve"] = false,
                }, ct);
            }
        }
    }
}
