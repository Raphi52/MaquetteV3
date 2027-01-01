using System.Globalization;
using Microsoft.Data.SqlClient;
using RigV3.Contrats.EcransGeneres;
using static RigV3.Serveur.Socle.EcransGeneres.LecteurSuppressions;

namespace RigV3.Serveur.Socle.EcransGeneres;

/// <summary>
/// LE GESTE DE « SUPPRIMER UNE AFFAIRE, UNE PROCÉDURE… » (PROC_XXAFF ; lot 10 du plan-30d57fd7, 31/12/2026). Un seul geste pour XXAFF, XXAFFPR, XXPC, XXPRV, XXMESURE et XXSURV :
/// l'examen de la fiche est refait dans la transaction (LecteurSuppressions.cs), une raison l'arrête ; le droit exigé est celui du processus de RIG v2 qui supprimait cet objet ;
/// chaque ligne effacée est d'abord rangée entière (soc.LigneSupprimee) ; les numéros reviennent à leur série si la case est cochée ; une demande validée au code de RIG v2 et le journal en gardent la trace, avec le motif.
///
/// UNE PIÈCE COMPTABLE ne s'efface jamais : une affaire facturée ou provisionnée est refusée, une demande facturée garde son état, et aucune table de factures ou d'encaissements n'est dans la cascade.
/// NON REPRIS : le courriel que RIG v2 envoie à chaque suppression d'affaire (OPE_INSTANCE_LIBERER_NUM_METIER.cs:112-156, un envoi à un tiers).
/// </summary>
internal sealed class EcrivainSuppressions : IEcrivainEcran
{
    public string Procedure => "PROC_XXAFF";
    public string Ecran => "Supprimer une affaire, une procédure…";
    public IReadOnlyCollection<TypeGeste> Gestes { get; } = [TypeGeste.Confirmer];

    public async Task<IssueGeste> JouerAsync(GesteEnCours geste, CancellationToken ct)
    {
        if (geste.Demande.Ids is not [var ligne]) return IssueGeste.Refuser("Une suppression se fait une par une : choisissez une seule ligne.");
        if (ObjetsSupprimables.De(ligne) is not var (sorte, id)) return IssueGeste.Refuser("Cet objet n'est pas à la liste.");
        Task<SqlDataReader> Lire(string sql, params SqlParameter[] p) => geste.LireAsync(sql, ct, p);
        if (await VerrouDemandeV2.MotifAsync(geste.Base, geste.Transaction, sorte.Mot, sorte.Nature, id.ToString(CultureInfo.InvariantCulture), ct) is { } verrou) return IssueGeste.Refuser(verrou);
        if (await sorte.ExaminerAsync(Lire, id, ct) is not { } examen) return IssueGeste.Refuser("Cet objet n'existe plus : la liste a changé.");
        if (!await EditionsEtatsV2.ProcessusAutoriseAsync(geste, examen.Processus, ct)) return IssueGeste.Refuser(EditionsEtatsV2.NonAutorise(examen.Processus));
        if (examen.Raisons.Count > 0) return IssueGeste.Refuser($"{examen.Quoi} ne peut pas être supprimée. {string.Join(" ", examen.Raisons)}");
        var motif = geste.Valeur(Section, ChampMotif)?.Trim() ?? "";
        if (motif.Length == 0) return IssueGeste.Refuser(IssueGeste.Champ(Section, ChampMotif, "Dites pourquoi vous supprimez : le motif reste au journal."));
        var liberer = examen.Numeros.Count > 0 && (geste.Valeur(Section, ChampLiberer) is not { } choix || DemandeInscriptionV2.Coche(choix));   // cochée d'office : la page n'envoie que ce que l'agent change
        var numeros = string.Join(", ", examen.Numeros.Select(n => n.Numero));
        geste.Calculer($"{examen.Quoi} sera supprimée, avec tout ce qui est dit dans « Ce qui disparaît ».{(examen.Numeros.Count == 0 ? "" : liberer ? $" Seront libérés : {numeros}." : $" Attention, vous avez choisi de ne pas libérer : {numeros}.")}");

        var (demande, refus) = await SauvegardeInstanceV2.EcrireDemandeAsync(geste, examen.Processus, examen.Demande.Affaire, examen.Demande.Nom, examen.Demande.Indicatif, examen.Demande.Numeros, [], ct);
        if (demande is null) return IssueGeste.Refuser(refus!);
        examen.Trace = demande.Numero;
        var anciennes = await EffacerAnciennesAsync(geste, sorte, id, examen.Plan!, Lire, ct);
        await sorte.AvantAsync(geste, id, examen, ct);
        await SuppressionEnCascade.AppliquerAsync(geste, examen.Plan!, ct);
        if (examen.DossierJudiciaire is { } dossier)
        {
            await geste.RangerSupprimeeAsync("pcol.DossierJudiciaire", dossier, ct);
            await geste.EcrireAsync("DELETE FROM pcol.DossierJudiciaire WHERE Id = @d", ct, new SqlParameter("@d", dossier));
        }
        var rendus = new List<string>();
        if (liberer)
            foreach (var (serie, numero) in examen.Numeros)
                rendus.Add(await EcrivainCorrections.RendreAsync(geste, serie, numero, examen.Explication, examen.Annee, ct));
        else if (examen.Numeros.Count > 0) rendus.Add($"{numeros} gardé{(examen.Numeros.Count > 1 ? "s" : "")}");
        return IssueGeste.Ecrit($"{examen.Quoi} est supprimée{(rendus.Count > 0 ? $" ; {string.Join(", ", rendus)}" : "")} ; demande {demande.Numero} validée.", [demande.Id.ToString(CultureInfo.InvariantCulture)],
            new TraceGeste("affaire", char.ToLowerInvariant(examen.Quoi[0]) + examen.Quoi[1..], id.ToString(CultureInfo.InvariantCulture), "a supprime",
                new { examen.Numero, examen.Nom, Caracteristiques = examen.Caracteristiques.Where(c => c[1].Length > 0).Select(c => $"{c[0]} : {c[1]}").ToArray(), Contenu = examen.Disparait.Select(l => $"{l[0]} : {l[1]}").ToArray(), AnciennesLignes = anciennes },
                new { Motif = motif, Numeros = rendus, Demande = demande.Numero }));
    }

    /// <summary>Les rangées que l'ancienne organisation garde encore sur l'objet : lues entières pour le journal, puis effacées, ou détachées.</summary>
    private static async Task<Dictionary<string, string>> EffacerAnciennesAsync(GesteEnCours geste, ObjetSupprimable sorte, int id, SuppressionEnCascade.Plan plan, SuppressionEnCascade.Lire lire, CancellationToken ct)
    {
        var lignes = new Dictionary<string, string>();
        if (sorte.Anciennes.Count == 0) return lignes;
        var presentes = await ObjetSupprimable.AnciennesTablesAsync(lire, ct);
        // Le document signé suit la décision, pas l'affaire : celle qui part avec sa mesure (XXMESURE) le détache aussi (DecisionJudiciaire.Sauve, DecisionJudiciaire.cs:1618-1624).
        var decisions = string.Join(',', plan.Effacees.Where(e => e.Table == "pcol.Decision").SelectMany(e => e.Ids).DefaultIfEmpty(0));
        foreach (var (table, colonne, mise) in sorte.Anciennes.Where(a => presentes.Contains(a.Table)))
        {
            var ou = mise is null ? $"{colonne} = @id" : $"{colonne} IN ({decisions})";
            string? contenu;
            await using (var r = await lire($"SELECT (SELECT * FROM {table} WHERE {ou} FOR JSON PATH) AS Contenu", new SqlParameter("@id", id))) contenu = await r.ReadAsync(ct) ? r[0] as string : null;
            if (contenu is null) continue;
            lignes[table] = contenu;
            await geste.EcrireAsync(mise is null ? $"DELETE FROM {table} WHERE {ou}" : $"UPDATE {table} SET {mise} WHERE {ou}", ct, new SqlParameter("@id", id));
        }
        return lignes;
    }
}
