using System.Globalization;
using Microsoft.Data.SqlClient;
using RigV3.Contrats.EcransGeneres;

namespace RigV3.Serveur.Socle.EcransGeneres;

/// <summary>
/// CE QU'UNE SUPPRESSION EMPORTE, ET CE QUI L'EMPÊCHE (lot 10 du plan-30d57fd7, 31/12/2026). Une seule règle pour une affaire, une procédure, une prévention, une mesure : on part de la ligne à
/// supprimer et on suit, une à une, les VRAIES clés de la base (<c>sys.foreign_keys</c>). Chaque clé suivie est nommée dans <see cref="Liens"/>, avec ce qu'il advient des lignes : effacées, gardées
/// sans le lien, ou refusant la suppression. Une ligne trouvée par une clé qui n'y est pas nommée REFUSE la suppression : une table neuve n'est jamais effacée ni détachée en silence.
///
/// Le même plan sert à la fiche (ce qui disparaît, ce qui reste, ce qui l'empêche) et au geste, qui le refait dans sa transaction. Chaque ligne effacée ou détachée est d'abord rangée entière dans
/// <c>soc.LigneSupprimee</c> (<see cref="GesteEnCours.RangerSupprimeeAsync"/>) : la suppression garde l'ancienne valeur.
/// </summary>
internal static class SuppressionEnCascade
{
    internal enum Sort { Effacer, Detacher, Refuser }

    /// <param name="Element">Ce que l'agent lit : « Parties », « Décisions ».</param>
    /// <param name="Suite">Ce que deviennent les lignes gardées ; vide pour les autres.</param>
    internal sealed record Regle(Sort Sort, string Element, string Suite = "");

    private static Regle Efface(string element) => new(Sort.Effacer, element);
    private static Regle Garde(string element, string suite) => new(Sort.Detacher, element, suite);
    private static Regle Refuse(string element) => new(Sort.Refuser, element);

    private const string Demandes = "rcs.DemandeObjet";
    private static readonly Regle LienDeDemande = new(Sort.Effacer, "Demandes du guichet", "Gardées, sans lien");

    /// <summary>Les clés suivies, « table.colonne ». Les instances, puis ce qu'elles portent ; la procédure ; la prévention ; la mesure.</summary>
    internal static readonly IReadOnlyDictionary<string, Regle> Liens = new Dictionary<string, Regle>(StringComparer.OrdinalIgnoreCase)
    {
        ["pcol.Partie.IdInstance"] = Efface("Parties"),
        ["pcol.Representation.IdPartie"] = Efface("Avocats et représentants"),
        ["pcol.EtapeCalendrier.IdInstance"] = Efface("Étapes du calendrier"),
        ["pcol.AppelAffaire.IdInstance"] = Efface("Appels à l'audience"),
        ["pcol.InstanceMagistrat.IdInstance"] = Efface("Magistrats chargés"),
        ["pcol.ReponseDefendeur.IdInstance"] = Efface("Réponses du défendeur"),
        ["pcol.ChefDemande.IdInstance"] = Efface("Chefs de demande"),
        ["pcol.ChefDecision.IdChefDemande"] = Efface("Chefs de décision"),
        ["pcol.Decision.IdInstance"] = Efface("Décisions"),
        ["pcol.VoieRecours.IdDecision"] = Efface("Voies de recours"),
        ["pcol.Annotation.IdDecision"] = Efface("Annotations"),
        ["pcol.DestinataireDecision.IdDecision"] = Efface("Destinataires de décision"),
        ["pcol.ChangementJuge.IdDecision"] = Efface("Changements de juge"),
        ["pcol.Occultation.IdDecision"] = Efface("Occultations"),
        ["pcol.MotOcculte.IdOccultation"] = Efface("Mots occultés"),
        ["pcol.Decision.IdAppelDelibere"] = Garde("Décisions d'une autre affaire", "Gardées, sans l'audience de délibéré"),
        ["pcol.Decision.IdAppelPrononce"] = Garde("Décisions d'une autre affaire", "Gardées, sans l'audience de prononcé"),
        ["pcol.Mesure.IdInstance"] = Refuse("Mesures"),
        ["pcol.Mesure.IdDecision"] = Refuse("Mesures"),
        ["pcol.ParticipantMesure.IdMesure"] = Efface("Participants"),
        ["pcol.Note.IdInstance"] = Efface("Notes"),
        ["pcol.Note.IdDecision"] = Efface("Notes"),
        ["pcol.Evenement.IdInstance"] = Efface("Événements"),
        ["pcol.EvenementEnAttente.IdEvenementInstance"] = Efface("Événements en attente de l'audience"),
        ["pcol.EvenementEnAttente.IdEvenementProcedure"] = Efface("Événements en attente de l'audience"),
        ["pcol.EvenementEnAttente.IdAppelDelibere"] = Efface("Événements en attente de l'audience"),
        ["pcol.EvenementEnAttente.IdAppelPrononce"] = Efface("Événements en attente de l'audience"),
        ["rcs.Relance.IdInstance"] = Garde("Relances de surveillance", "Gardées, sans lien avec l'affaire"),
        ["pcol.Instance.IdInstancePrincipale"] = Refuse("Affaires jointes"),
        ["pcol.DepotProcedure.IdEvenement"] = Refuse("Dépôts"),
        ["fac.LigneDemandeTresor.IdDecision"] = Refuse("Demande au Trésor"),
        ["fac.LigneDemandeTresor.IdInstance"] = Refuse("Demande au Trésor"),
        ["fac.LigneFacture.IdInstance"] = Garde("Lignes de facture", "Gardées, sans lien avec l'affaire"),
        ["rcs.DemandeCasier.IdEvenement"] = Refuse("Demandes de casier judiciaire"),
        ["rcs.Action.IdInstance"] = Efface("Actions au registre"),
        ["rcs.Note.IdAction"] = Garde("Notes du registre", "Gardées, sans l'action"),
        ["rcs.Divergence.IdAction"] = Garde("Divergences", "Gardées, sans l'action"),
        ["rcs.EvenementRegistre.IdAction"] = Refuse("Événements du registre"),
        ["rcs.Mention.IdAction"] = Refuse("Mentions au registre"),
        ["rcs.DemandeCasier.IdAction"] = Refuse("Demandes de casier judiciaire"),
        ["rcs.SaisineJuge.IdAction"] = Refuse("Saisines du juge"),
        ["rcs.Dirigeant.IdAction"] = Refuse("Dirigeants inscrits"),
        ["rcs.Exercice.IdDiligence"] = Garde("Exercices", "Reviennent à la surveillance des dépôts"),

        ["pcol.ActeurProcedure.IdProcedure"] = Efface("Acteurs"),
        ["pcol.OrganeProcedure.IdProcedure"] = Efface("Organes"),
        ["pcol.EtablissementProcedure.IdProcedure"] = Efface("Établissements"),
        ["pcol.EtablissementProcedure.IdDebiteurEtendu"] = Efface("Établissements"),
        ["pcol.DebiteurEtendu.IdProcedure"] = Efface("Débiteurs étendus"),
        ["pcol.ActeurProcedure.IdDebiteurEtendu"] = Efface("Acteurs"),
        ["pcol.ChiffresProcedure.IdProcedure"] = Efface("Chiffres"),
        ["pcol.AutreChiffre.IdChiffresProcedure"] = Efface("Autres chiffres"),
        ["pcol.ElementActif.IdProcedure"] = Efface("Éléments d'actif"),
        ["pcol.HistoriqueEtat.IdProcedure"] = Efface("Historique des états"),
        ["pcol.Creance.IdProcedure"] = Efface("Créances"),
        ["pcol.Note.IdProcedure"] = Efface("Notes"),
        ["pcol.Instance.IdCreance"] = Refuse("Affaires nées d'une créance"),
        ["pcol.Instance.IdProcedure"] = Refuse("Affaires de la procédure"),
        ["pcol.Evenement.IdProcedure"] = Refuse("Événements"),
        ["pcol.ProcedureCollective.IdProcedureJointe"] = Refuse("Procédures jointes"),
        ["pcol.ChangementJuge.IdProcedure"] = Refuse("Changements de juge"),
        ["fac.LigneDemandeTresor.IdProcedure"] = Refuse("Demande au Trésor"),

        ["pcol.ActeurProcedure.IdPrevention"] = Efface("Acteurs"),
        ["pcol.OrganeProcedure.IdPrevention"] = Efface("Organes"),
        ["pcol.EtablissementProcedure.IdPrevention"] = Efface("Établissements"),
        ["pcol.ChiffresProcedure.IdPrevention"] = Efface("Chiffres"),
        ["pcol.Note.IdPrevention"] = Efface("Notes"),
        ["pcol.Instance.IdPrevention"] = Refuse("Affaires de la prévention"),
        ["pcol.Evenement.IdPrevention"] = Refuse("Événements"),
        ["pcol.Prevention.IdPreventionJointe"] = Refuse("Préventions jointes"),

        ["pcol.OperationMesure.IdMesure"] = Refuse("Écritures au compte de la mesure"),
        ["pcol.Evenement.IdMesure"] = Refuse("Événements"),
        ["pcol.AppelAffaire.IdMesure"] = Refuse("Appels à l'audience"),
    };

    /// <summary>Les tables dont une ligne se range avant d'être effacée ou détachée (<see cref="GesteEnCours.RangerSupprimeeAsync"/>).</summary>
    internal static readonly IReadOnlySet<string> TablesRangees = Liens.Where(l => l.Value.Sort != Sort.Refuser).Select(l => l.Key[..l.Key.LastIndexOf('.')])
        .Concat(["pcol.Instance", "pcol.ProcedureCollective", "pcol.Prevention", "pcol.Mesure", "pcol.DossierJudiciaire", "rcs.Demande", "rcs.Diligence", "rcs.Relance", "rcs.Exercice", "rcs.ParametreDiligence"])
        .ToHashSet(StringComparer.OrdinalIgnoreCase);

    internal sealed record Etape(string Table, string Element, string Suite, int[] Ids);
    internal sealed record Detachement(string Table, string Colonne, string Element, string Suite, int[] Ids);

    /// <param name="Effacees">Dans l'ordre où elles s'effacent : ce qui désigne une ligne part avant elle.</param>
    /// <param name="Refus">L'élément qui empêche la suppression, et combien de lignes.</param>
    internal sealed record Plan(IReadOnlyList<Etape> Effacees, IReadOnlyList<Detachement> Detachees, IReadOnlyList<(string Element, int Nombre)> Refus)
    {
        /// <summary>Le tableau « Ce qui disparaît » : l'élément et son nombre, sans les liens des demandes (elles restent).</summary>
        internal IEnumerable<string[]> Disparait => Effacees.Reverse().Where(e => e.Suite.Length == 0 && e.Element.Length > 0).GroupBy(e => e.Element)
            .Select(g => new[] { g.Key, g.Sum(e => e.Ids.Length).ToString(CultureInfo.InvariantCulture) });
    }

    internal delegate Task<SqlDataReader> Lire(string sql, params SqlParameter[] parametres);

    private const string DansLaListe = "(SELECT CAST(value AS int) FROM STRING_SPLIT(@ids, ','))";
    private static SqlParameter Liste(IEnumerable<int> ids) => new("@ids", System.Data.SqlDbType.VarChar, -1) { Value = string.Join(',', ids) };

    /// <summary>Le plan de suppression de la ligne <paramref name="id"/> de <paramref name="table"/> et des <paramref name="aussi"/> qui partent avec elle (leur nom dans « Ce qui disparaît »).</summary>
    internal static async Task<Plan> PreparerAsync(Lire lire, string table, int id, CancellationToken ct, params (string Table, int Id, string Element)[] aussi)
    {
        var cles = new List<(string Table, string Colonne, string Cible)>();
        await using (var r = await lire("""
            SELECT s.name + '.' + t.name AS Origine, c.name AS Colonne, rs.name + '.' + rt.name AS Cible
            FROM sys.foreign_key_columns AS k JOIN sys.tables AS t ON t.object_id = k.parent_object_id JOIN sys.schemas AS s ON s.schema_id = t.schema_id
            JOIN sys.columns AS c ON c.object_id = k.parent_object_id AND c.column_id = k.parent_column_id
            JOIN sys.tables AS rt ON rt.object_id = k.referenced_object_id JOIN sys.schemas AS rs ON rs.schema_id = rt.schema_id
            JOIN sys.columns AS rc ON rc.object_id = k.referenced_object_id AND rc.column_id = k.referenced_column_id WHERE rc.name = 'Id'
            """))
            while (await r.ReadAsync(ct)) cles.Add((r.GetString(0), r.GetString(1), r.GetString(2)));

        var condamnees = new Dictionary<string, HashSet<int>>(StringComparer.OrdinalIgnoreCase);
        var elements = new Dictionary<string, Regle>(StringComparer.OrdinalIgnoreCase);
        var liees = new List<(string Table, string Colonne, Regle Regle, int Id)>();
        var file = new Queue<(string Table, int[] Ids)>();
        void Condamner(string t, IEnumerable<int> ids)
        {
            if (!condamnees.TryGetValue(t, out var deja)) condamnees[t] = deja = [];
            if (ids.Where(deja.Add).ToArray() is { Length: > 0 } neuves) file.Enqueue((t, neuves));
        }
        Condamner(table, [id]);
        foreach (var (t, i, element) in aussi)
        {
            elements.TryAdd(t, Efface(element));
            Condamner(t, [i]);
        }
        while (file.TryDequeue(out var lot))
            foreach (var (origine, colonne, _) in cles.Where(c => c.Cible.Equals(lot.Table, StringComparison.OrdinalIgnoreCase)))
            {
                var trouvees = new List<int>();
                await using (var r = await lire($"SELECT Id FROM {origine} WHERE {colonne} IN {DansLaListe}", Liste(lot.Ids)))
                    while (await r.ReadAsync(ct)) trouvees.Add(r.GetInt32(0));
                if (trouvees.Count == 0) continue;
                var regle = origine.Equals(Demandes, StringComparison.OrdinalIgnoreCase) ? LienDeDemande : Liens.GetValueOrDefault($"{origine}.{colonne}") ?? Refuse($"Lignes de {origine}");
                if (regle.Sort != Sort.Effacer) { liees.AddRange(trouvees.Select(i => (origine, colonne, regle, i))); continue; }
                elements.TryAdd(origine, regle);
                Condamner(origine, trouvees);
            }

        // Une ligne refusee ou detachee par une cle, et effacee par une autre, est effacee : seules restent celles que rien n'emporte.
        var survivantes = liees.Where(l => !(condamnees.TryGetValue(l.Table, out var c) && c.Contains(l.Id))).ToList();
        return new Plan(
            [.. Ordonner(condamnees, cles).Select(t => new Etape(t, elements.GetValueOrDefault(t)?.Element ?? "", elements.GetValueOrDefault(t)?.Suite ?? "", [.. condamnees[t]]))],
            [.. survivantes.Where(l => l.Regle.Sort == Sort.Detacher).GroupBy(l => (l.Table, l.Colonne)).Select(g => new Detachement(g.Key.Table, g.Key.Colonne, g.First().Regle.Element, g.First().Regle.Suite, [.. g.Select(l => l.Id).Distinct()]))],
            [.. survivantes.Where(l => l.Regle.Sort == Sort.Refuser).GroupBy(l => l.Regle.Element).Select(g => (g.Key, g.Select(l => (l.Table, l.Id)).Distinct().Count()))]);
    }

    /// <summary>Ce qui désigne une table passe avant elle. Une boucle entre deux tables n'existe pas dans le modèle : elle arrêterait tout.</summary>
    private static IEnumerable<string> Ordonner(Dictionary<string, HashSet<int>> condamnees, List<(string Table, string Colonne, string Cible)> cles)
    {
        var reste = condamnees.Keys.ToHashSet(StringComparer.OrdinalIgnoreCase);
        while (reste.Count > 0)
        {
            var libre = reste.FirstOrDefault(t => !cles.Any(c => c.Cible.Equals(t, StringComparison.OrdinalIgnoreCase) && !c.Table.Equals(t, StringComparison.OrdinalIgnoreCase) && reste.Contains(c.Table)))
                ?? throw new InvalidOperationException($"Suppression : les tables {string.Join(", ", reste)} se désignent en boucle.");
            reste.Remove(libre);
            yield return libre;
        }
    }

    /// <summary>Instance.DeleteCascade efface chaque ligne sans enregistrer l'affaire : ses audiences ne repartent pas le soir.</summary>
    private const string Effacees = "Instance.cs:4255-4590 : ce qui s'efface n'est pas enregistré";

    /// <summary>Range puis efface tout ce que le plan condamne ; détache le reste.</summary>
    internal static async Task AppliquerAsync(GesteEnCours geste, Plan plan, CancellationToken ct)
    {
        if (plan.Refus.Count > 0) throw new InvalidOperationException($"Suppression refusée : {string.Join(", ", plan.Refus.Select(r => r.Element))}.");
        foreach (var d in plan.Detachees)
        {
            foreach (var ligne in d.Ids) await geste.RangerSupprimeeAsync(d.Table, ligne, ct);
            await geste.EcrireAsync($"UPDATE {d.Table} SET {d.Colonne} = NULL WHERE Id IN {DansLaListe}", ct, Liste(d.Ids));
        }
        foreach (var e in plan.Effacees)
        {
            if (!e.Table.Equals(Demandes, StringComparison.OrdinalIgnoreCase)) foreach (var ligne in e.Ids) await geste.RangerSupprimeeAsync(e.Table, ligne, ct);
            var effacees = await geste.EcrireSansRenvoiAsync(Effacees, $"DELETE FROM {e.Table} WHERE Id IN {DansLaListe}", ct, Liste(e.Ids));
            if (effacees != e.Ids.Length) throw new InvalidOperationException($"Suppression : {effacees} ligne(s) de {e.Table} effacée(s) au lieu de {e.Ids.Length}.");
        }
    }
}
