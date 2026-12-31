using System.Globalization;
using Microsoft.Data.SqlClient;

namespace RigV3.Serveur.Socle.EcransGeneres;

/// <summary>
/// La dernière relance d'une surveillance du registre (XXSURV, et XXSDCA que RIG v2 a remplacé par lui ; lot 10 du plan-30d57fd7, 31/12/2026). La ligne est l'ACTION de surveillance : elle porte ses
/// diligences et la demande du courrier ; on supprime sa relance la plus récente, sur toutes les diligences qu'elle a touchées ce jour-là (un courrier par dossier, une diligence par exercice).
///
/// SOURCE : PROC_XXSURV\Demandes\OPE_DEMANDES_SURVEILLANCES.cs:66-137, Controls\NodeDemande.cs:58-103, DiligenceRcs.SaveOrDeleteWithRelanceRcs. La première relance emporte sa diligence, et l'action quand
/// elle n'en porte plus ; une relance suivante remet la diligence et ses exercices à la relance d'avant. La demande du courrier reste, son nom dit la suppression ; ses courriers s'effacent si aucun n'est parti.
///
/// ÉCARTS : RIG v2 part de la demande et accepte une demande dont il ne retrouve pas la relance (« Suppression de 0 demande(s) ») : ici seule une relance qui existe se choisit. Une diligence régularisée ou une
/// relance dépassée ne sont pas proposées, RIG v2 les refuse. Le pli déjà remis à la plieuse n'est pas retiré de la base commune de l'éditeur : son courrier est gardé.
/// </summary>
internal sealed class RelanceSupprimable : ObjetSupprimable
{
    internal override string Prefixe => "REL";
    internal override string Groupe => "Relances";
    internal override string Mot => "Relance";
    internal override string Nature => DemandesRcs.Action;
    internal override string Table => "rcs.Relance";
    internal override string Source => """
        SELECT v.IdActionRcs AS Id, s.NumeroGestion AS Numero, e.Denomination AS Nom, CONCAT(N'relance ', v.NumeroOrdre, N' · ', ISNULL(n.Libelle, v.NatureDiligence)) AS [Precision], v.DateRelance AS Jour
        FROM (SELECT g.IdActionRcs, g.NatureDiligence, r.NumeroOrdre, r.DateRelance, ROW_NUMBER() OVER (PARTITION BY g.IdActionRcs ORDER BY r.DateRelance DESC, r.Id DESC) AS Rang
              FROM rcs.Relance AS r JOIN rcs.Diligence AS g ON g.Id = r.IdDiligence WHERE g.EtatDiligence = '1' AND g.IdActionRcs IS NOT NULL) AS v
        JOIN rcs.Action AS a ON a.Id = v.IdActionRcs JOIN rcs.Dossier AS s ON s.Id = a.IdDossier LEFT JOIN rcs.Identite AS e ON e.Id = s.IdIdentite
        LEFT JOIN rcs.NatureDiligence AS n ON n.Code = v.NatureDiligence WHERE v.Rang = 1
        """;

    private const string Comptes = "SDCA";

    /// <summary>Une relance de la vague : sa diligence, et ce qui la relie au reste.</summary>
    private sealed record Relance(int Id, int Diligence, int Ordre, DateTime Jour, string Nature, int? Parametre, int? Instance);

    private static async Task<List<Relance>> VagueAsync(SuppressionEnCascade.Lire lire, int action, CancellationToken ct)
    {
        var toutes = new List<Relance>();
        await using var r = await lire("""
            SELECT r.Id, r.IdDiligence, r.NumeroOrdre, r.DateRelance, r.IdInstance, g.NatureDiligence, g.IdParametreDiligence
            FROM rcs.Relance AS r JOIN rcs.Diligence AS g ON g.Id = r.IdDiligence WHERE g.IdActionRcs = @id AND g.EtatDiligence = '1' ORDER BY r.DateRelance DESC, r.Id DESC
            """, Id(action));
        while (await r.ReadAsync(ct))
            toutes.Add(new Relance(r.GetInt32(0), r.GetInt32(1), r.GetInt16(2), r.GetDateTime(3), FormeLigne.Texte(r, "NatureDiligence"), r["IdParametreDiligence"] as int?, r["IdInstance"] as int?));
        return toutes.Count == 0 ? toutes : [.. toutes.Where(x => x.Ordre == toutes[0].Ordre && x.Jour.Date == toutes[0].Jour.Date)];
    }

    /// <summary>Les demandes du courrier : celle de la relance, par son action et son rang ; pour une injonction, celle qui a ouvert l'affaire.</summary>
    private static string DemandesDuCourrier(IReadOnlyList<Relance> vague) => $"""
        (SELECT x.IdDemande FROM rcs.DemandeObjet AS x JOIN rcs.Demande AS q ON q.Id = x.IdDemande WHERE x.IdAction = @id AND q.Parametre LIKE CONCAT('%NumRelance={vague[0].Ordre.ToString(CultureInfo.InvariantCulture)}', CHAR(59), '%')
         UNION SELECT MIN(x.IdDemande) FROM rcs.DemandeObjet AS x WHERE x.IdInstance IN ({string.Join(',', vague.Select(v => v.Instance ?? 0).Distinct())}) GROUP BY x.IdInstance)
        """;

    internal override async Task<ExamenSuppression?> ExaminerAsync(SuppressionEnCascade.Lire lire, int id, CancellationToken ct)
    {
        if (await VagueAsync(lire, id, ct) is not { Count: > 0 } vague) return null;
        var (ordre, jour) = (vague[0].Ordre, vague[0].Jour);
        var diligences = string.Join(',', vague.Select(v => v.Diligence).Distinct());
        string gestion, nom, nature;
        await using (var r = await lire("""
            SELECT s.NumeroGestion, e.Denomination, ISNULL(n.Libelle, n.Code) AS Nature FROM rcs.Action AS a JOIN rcs.Dossier AS s ON s.Id = a.IdDossier LEFT JOIN rcs.Identite AS e ON e.Id = s.IdIdentite
            LEFT JOIN rcs.NatureDiligence AS n ON n.Code = @nature WHERE a.Id = @id
            """, Id(id), new SqlParameter("@nature", vague[0].Nature)))
        {
            if (!await r.ReadAsync(ct)) return null;
            (gestion, nom, nature) = (FormeLigne.Texte(r, "NumeroGestion"), FormeLigne.Texte(r, "Denomination"), FormeLigne.Texte(r, "Nature"));
        }
        if (nature.Length == 0) nature = vague[0].Nature;
        var e = new ExamenSuppression("XXSURV", $"La relance {ordre} du dossier {gestion}", gestion, nom) { Ouverture = jour };
        e.Caracteristiques.AddRange([["Dossier", gestion], ["Surveillance", nature], ["Relance", $"{ordre}, du {FormeLigne.Date(jour)}"]]);

        // Les demandes du courrier, nommées comme RIG v2 nomme la sienne.
        var demandes = new List<string>();
        await using (var r = await lire($"SELECT d.Id, d.NumeroDemande, d.Nom FROM rcs.Demande AS d WHERE d.Id IN {DemandesDuCourrier(vague)} ORDER BY d.Id", Id(id)))
            while (await r.ReadAsync(ct))
            {
                demandes.Add(FormeLigne.Texte(r, "NumeroDemande"));
                e.Reste.Add([FormeLigne.Joindre($"Demande {demandes[^1]}", FormeLigne.Texte(r, "Nom")), "Gardée, son nom dira qu'elle est supprimée. Ses courriers s'effacent si aucun n'est parti"]);
            }
        e.Demande = ($"Suppression de {demandes.Count} demande(s) de relance(s) lié(s) à la demande {(demandes.Count > 0 ? demandes[0] : "")}.", "", "", null);

        await using (var r = await lire($"SELECT x.DateCloture FROM rcs.Exercice AS x WHERE x.IdDiligence IN ({diligences}) ORDER BY x.DateCloture"))
            while (await r.ReadAsync(ct))
                e.Reste.Add([$"Exercice clos le {FormeLigne.Date(FormeLigne.DateDe(r, "DateCloture"))}", ordre == 1 ? "Revient à la surveillance des dépôts" : $"Revient à la relance {ordre - 1}"]);
        await using (var r = await lire($"SELECT i.NumeroRole FROM pcol.Instance AS i WHERE i.Id IN ({string.Join(',', vague.Select(v => v.Instance ?? 0))})"))
            while (await r.ReadAsync(ct)) e.Reste.Add([$"Affaire {FormeLigne.Texte(r, "NumeroRole")}", "Gardée : si elle est aussi à tort, supprimez-la dans cet écran"]);

        var aussi = vague.Skip(1).Select(v => ("rcs.Relance", v.Id, "Relances du même courrier")).ToList();
        if (ordre == 1)
        {
            aussi.AddRange(vague.Select(v => ("rcs.Diligence", v.Diligence, "Diligences")).Distinct());
            await using (var r = await lire($"""
                SELECT p.Id FROM rcs.ParametreDiligence AS p WHERE p.Id IN (SELECT g.IdParametreDiligence FROM rcs.Diligence AS g WHERE g.Id IN ({diligences}))
                  AND NOT EXISTS (SELECT 1 FROM rcs.Diligence AS g WHERE g.IdParametreDiligence = p.Id AND g.Id NOT IN ({diligences}))
                """))
                while (await r.ReadAsync(ct)) aussi.Add(("rcs.ParametreDiligence", r.GetInt32(0), "Réglages de la diligence"));
            await using var seule = await lire($"SELECT 1 FROM rcs.Diligence WHERE IdActionRcs = @id AND Id NOT IN ({diligences})", Id(id));
            if (!await seule.ReadAsync(ct)) aussi.Add(("rcs.Action", id, "Actions au registre"));
        }
        else e.Reste.Add(["Diligence de surveillance", $"Revient à la relance {ordre - 1}"]);
        var plan = await SuppressionEnCascade.PreparerAsync(lire, Table, vague[0].Id, ct, [.. aussi]);
        // Les exercices changent d'état en plus de perdre leur lien : AvantAsync les range et les écrit.
        e.Plan = plan with { Detachees = [.. plan.Detachees.Where(d => d.Table != "rcs.Exercice")] };
        e.CompleterRaisons();
        return e;
    }

    internal override async Task AvantAsync(GesteEnCours geste, int id, ExamenSuppression examen, CancellationToken ct)
    {
        SuppressionEnCascade.Lire lire = (sql, p) => geste.LireAsync(sql, ct, p);
        var vague = await VagueAsync(lire, id, ct);
        var ordre = vague[0].Ordre;

        foreach (var diligence in vague.Select(v => v.Diligence).Distinct())
        {
            var comptes = vague[0].Nature == Comptes;
            foreach (var exercice in ordre == 1 || comptes ? await IdsAsync(lire, "SELECT Id FROM rcs.Exercice WHERE IdDiligence = @id", ct, Id(diligence)) : [])
            {
                await geste.RangerSupprimeeAsync("rcs.Exercice", exercice, ct);
                // SaveOrDeleteWithRelanceRcs : la première relance rend l'exercice à la surveillance (« 00 »), une suivante lui rend l'état et la date de celle d'avant.
                await geste.EcrireAsync(ordre == 1
                    ? "UPDATE rcs.Exercice SET EtatDca = '00', DateRelance = NULL, IdDiligence = NULL WHERE Id = @id"
                    : "UPDATE rcs.Exercice SET EtatDca = @etat, DateRelance = (SELECT MAX(r.DateRelance) FROM rcs.Relance AS r WHERE r.IdDiligence = @diligence AND r.NumeroOrdre = @avant) WHERE Id = @id", ct,
                    Id(exercice), new SqlParameter("@etat", string.Concat(Etat(ordre), Etat(ordre))), new SqlParameter("@diligence", diligence), new SqlParameter("@avant", ordre - 1));
            }
            if (ordre == 1) continue;
            await geste.RangerSupprimeeAsync("rcs.Diligence", diligence, ct);
            await geste.EcrireAsync($"UPDATE rcs.Diligence SET EtatRelance = @etat{(comptes ? ", EtatEdi = '1'" : "")} WHERE Id = @id", ct, Id(diligence), new SqlParameter("@etat", Etat(ordre)));
        }

        foreach (var demande in await IdsAsync(lire, $"SELECT d.Id FROM rcs.Demande AS d WHERE d.Id IN {DemandesDuCourrier(vague)}", ct, Id(id)))
        {
            await geste.EcrireAsync("UPDATE rcs.Demande SET Nom = LEFT(CONCAT(Nom, N' supprimée par XXSURV ', @trace), 255), ModifieeLe = @le WHERE Id = @id", ct,
                Id(demande), new SqlParameter("@trace", examen.Trace), new SqlParameter("@le", geste.Maintenant));
            // L'action effacée emporte ce lien elle-même (SuppressionEnCascade) ; gardée, elle le perd ici.
            if (!examen.Plan!.Effacees.Any(e => e.Table == "rcs.Action"))
                await geste.EcrireAsync("DELETE FROM rcs.DemandeObjet WHERE IdDemande = @id AND IdAction = @action", ct, Id(demande), new SqlParameter("@action", id));
            await EffacerCourriersAsync(geste, lire, demande, ct);
        }
    }

    private static string Etat(int ordre) => ((ordre - 1) * 2).ToString(CultureInfo.InvariantCulture);

    /// <summary>Les courriers de la demande s'effacent tous, ou aucun : un seul déjà émis, ou qui ne se supprime pas, les garde. Gardés, ceux qui attendent l'impression ne s'impriment plus.</summary>
    private static async Task EffacerCourriersAsync(GesteEnCours geste, SuppressionEnCascade.Lire lire, int demande, CancellationToken ct)
    {
        var colonnes = await EditionsV2.ColonnesAsync(geste, "v2.DEMANDE_EDITION", ct);
        if (!colonnes.Contains("DMNED_ID_DMND")) return;
        var editions = new List<(int Id, bool Partie)>();
        await using (var r = await lire("SELECT DMNED_ID_DMNED, CASE WHEN DMNED_PHASE_TRAITEMENT LIKE 'E%' THEN 1 ELSE 0 END FROM v2.DEMANDE_EDITION WHERE DMNED_ID_DMND = @id", Id(demande)))
            while (await r.ReadAsync(ct)) editions.Add((r.GetInt32(0), r.GetInt32(1) == 1));
        if (editions.Count == 0) return;
        var motifs = await LecteurEditionsAttente.MotifsSuppressionAsync(geste, [.. editions.Select(x => x.Id)], ct);
        if (editions.TrueForAll(x => !x.Partie && motifs.TryGetValue(x.Id, out var motif) && motif is null))
            foreach (var (edition, _) in editions) await EcrivainEditionsAttente.SupprimerAsync(geste, edition, colonnes, ct);
        else await geste.EcrireAsync("UPDATE v2.DEMANDE_EDITION SET DMNED_IMPRESSION = 0 WHERE DMNED_ID_DMND = @id AND DMNED_PHASE_TRAITEMENT = 'P' AND DMNED_IMPRESSION = 1", ct, Id(demande));
    }

    private static async Task<List<int>> IdsAsync(SuppressionEnCascade.Lire lire, string sql, CancellationToken ct, params SqlParameter[] parametres)
    {
        var ids = new List<int>();
        await using var r = await lire(sql, parametres);
        while (await r.ReadAsync(ct)) ids.Add(r.GetInt32(0));
        return ids;
    }
}
