using System.Globalization;
using Microsoft.Data.SqlClient;
using RigV3.Contrats.EcransGeneres;

namespace RigV3.Serveur.Socle.EcransGeneres;

/// <summary>
/// « Transférer des inscriptions » (TRA_INS) : les inscriptions cochées d'un débiteur passent à une autre entreprise. Plan-502d009e, lot 5, 30/12/2026.
///
/// SOURCE : VB6\Bin Ult\ULT_SROYER\ULT_SROYER_INS\ULT_9TRA_INS.cls ; le modèle TRA_INS de RIG_DEV (entreprise de départ, entreprise d'arrivée, liste de ses inscriptions sans filtre, une case par ligne).
///   - seule l'ENTREPRISE du débiteur change (« update debiteur_end set dbend_id_rprtr ») ; le nom, le SIREN et l'adresse écrits sur l'inscription restent ;
///   - l'inscription est à redonner aux échanges (inedt_etat_vax = '0101') : V3, elle est modifiée du jour ;
///   - une inscription radiée ou périmée passe aussi ; aucune facture, aucune édition ;
///   - tout ou rien : tous les contrôles avant la première écriture, une seule transaction.
/// ÉCARTS : l'arrivée est une entreprise que la base connaît (RIG v2 savait en créer une non inscrite en chemin) ; elle est refusée quand elle est déjà débitrice de l'inscription (RIG v2 l'y mettait deux
/// fois) ; la demande TRA_INS porte un nom et les numéros transférés (RIG v2 la laissait sans nom : 32 sur 32 dans RIG_DEV).
/// </summary>
internal sealed class EcrivainTransfertInscriptions : IEcrivainEcran
{
    public string Procedure => "PROC_TRA_INS";
    public string Ecran => "Transférer des inscriptions";
    public IReadOnlyCollection<TypeGeste> Gestes { get; } = [TypeGeste.Confirmer];

    internal const string Processus = "TRA_INS", Section = "Transfert", ChampArrivee = "Débiteur d'arrivée";

    private sealed record Partie(string Cle, int Id, int IdPersonne, int IdInscription, string Numero, string Nom);

    private sealed record Arrivee(int IdIdentite, int IdPersonne, string Nom, string Gestion, string Siren)
    {
        public string Designation => Nom + (Gestion.Length > 0 ? $", n° de gestion {FormeLigne.NumeroGestion(Gestion)}" : "") + (Siren.Length > 0 ? $", SIREN {FormeLigne.Siren(Siren)}" : "");
    }

    public async Task<IssueGeste> JouerAsync(GesteEnCours geste, CancellationToken ct)
    {
        var parties = new List<Partie>();
        var erreurs = new List<ChampEnErreur>();
        foreach (var cle in geste.Demande.Ids.Distinct(StringComparer.Ordinal))
        {
            if (cle.Length > 1 && cle[0] == 'P' && int.TryParse(cle[1..], NumberStyles.None, CultureInfo.InvariantCulture, out var id) && await PartieAsync(geste, cle, id, ct) is { } p) parties.Add(p);
            else erreurs.Add(IssueGeste.Ligne(cle, "Cette inscription n'existe plus dans la base du greffe : relancez la recherche."));
        }
        if (erreurs.Count > 0) return IssueGeste.Refuser([.. erreurs]);
        if (parties.Count == 0) return IssueGeste.Refuser("Cochez au moins une inscription à transférer.");
        if (parties.Select(p => p.IdPersonne).Distinct().Count() > 1)
            return IssueGeste.Refuser($"Les inscriptions cochées sont à des débiteurs différents ({string.Join(", ", parties.DistinctBy(p => p.IdPersonne).Select(p => p.Nom))}) : cochez celles d'un seul débiteur.");

        var (arrivee, refus) = await ArriveeAsync(geste, CreationV2.Saisi(geste, Section, ChampArrivee), ct);
        if (arrivee is null) return IssueGeste.Refuser(IssueGeste.Champ(Section, ChampArrivee, refus!));
        if (arrivee.IdPersonne == parties[0].IdPersonne) return IssueGeste.Refuser(IssueGeste.Champ(Section, ChampArrivee, $"{arrivee.Designation} est déjà le débiteur de ces inscriptions : désignez-en un autre."));
        foreach (var p in parties)
            await using (var r = await geste.LireAsync($"SELECT TOP (1) 1 FROM {SuretesRcs.Parties} WHERE IdSurete = @i AND Qualite = N'{SuretesRcs.Debiteur}' AND IdPersonne = @p", ct,
                             new SqlParameter("@i", p.IdInscription), new SqlParameter("@p", arrivee.IdPersonne)))
                if (await r.ReadAsync(ct)) erreurs.Add(IssueGeste.Ligne(p.Cle, $"{arrivee.Nom} est déjà débiteur de l'inscription {p.Numero} : décochez-la."));
        if (erreurs.Count > 0) return IssueGeste.Refuser([.. erreurs]);
        var combien = parties.Count > 1 ? $"{parties.Count} inscriptions" : $"l'inscription {parties[0].Numero}";
        geste.Calculer($"Transfert de {combien} de {parties[0].Nom} à {arrivee.Designation}.");

        // ---------------------------------------------------------------- Écritures (aucun contrôle après).
        foreach (var p in parties)
        {
            await PersonnesRcs.TransfererRoleAsync(geste, SuretesRcs.Parties, p.Id, arrivee.IdIdentite, ct);
            await SuretesRcs.ToucherAsync(geste, p.IdInscription, ct);
        }
        var (demande, refusDemande) = await CreationV2.CreerDemandeAvecArriveeAsync(geste, Processus, "V", ct);
        if (demande is null) return IssueGeste.Refuser(refusDemande!);
        await geste.EcrireAsync("UPDATE rcs.Demande SET Nom = LEFT(@nom, 255), Numeros = LEFT(@numeros, 128), ValideeLe = @maintenant, EstEnCours = 0, EstArriveeSaisie = 1 WHERE Id = @id", ct,
            new SqlParameter("@nom", $"Transfert de {combien} de {parties[0].Nom} à {arrivee.Nom}"), new SqlParameter("@numeros", string.Join(",", parties.Select(p => p.Numero))),
            new SqlParameter("@maintenant", geste.Maintenant), new SqlParameter("@id", demande.Id));
        return IssueGeste.Ecrit($"{(parties.Count > 1 ? $"{parties.Count} inscriptions transférées" : $"Inscription {parties[0].Numero} transférée")} de {parties[0].Nom} à {arrivee.Designation} ; demande {demande.Numero} validée.",
            [.. parties.Select(p => p.Cle)],
            [.. parties.Select(p => new TraceGeste("dossier", $"l'inscription {p.Numero}", p.IdInscription.ToString(CultureInfo.InvariantCulture), "a modifie",
                new { Debiteur = p.Nom }, new { TransfereeA = arrivee.Designation, Demande = demande.Numero }))]);
    }

    private static async Task<Partie?> PartieAsync(GesteEnCours geste, string cle, int id, CancellationToken ct)
    {
        await using var r = await geste.LireAsync($"""
            SELECT b.IdPersonne, i.Id, i.NumeroInscription, {string.Format(CultureInfo.InvariantCulture, LecteurGestesInscriptions.NomPartie, "b")} AS Nom
            FROM rcs.PartieSurete AS p WITH (UPDLOCK, HOLDLOCK) JOIN {SuretesRcs.Parties} AS b ON b.Id = p.Id JOIN rcs.Surete AS i WITH (UPDLOCK) ON i.Id = p.IdSurete
            WHERE p.Id = @p AND p.Qualite = N'{SuretesRcs.Debiteur}'
            """, ct, new SqlParameter("@p", id));
        return await r.ReadAsync(ct) ? new Partie(cle, id, r.GetInt32(0), r.GetInt32(1), FormeLigne.Texte(r, "NumeroInscription"), FormeLigne.Texte(r, "Nom")) : null;
    }

    /// <summary>L'entreprise que l'agent désigne : son numéro de gestion ou son SIREN, sinon son nom exact ; un nom que plusieurs portent, ou approché, rend les entreprises à choisir.</summary>
    private static async Task<(Arrivee? Arrivee, string? Refus)> ArriveeAsync(GesteEnCours geste, string saisie, CancellationToken ct)
    {
        if (saisie.Length == 0) return (null, CreationV2.Obligatoire(ChampArrivee));
        var serre = saisie.Replace(" ", "", StringComparison.Ordinal);
        if (await LireAsync(geste, "(g.NumeroGestion = @v OR e.SirenDeclare = @v OR p.Siren = @v)", serre, ct) is { Count: > 0 } exactes)
            return exactes.Count == 1 ? (exactes[0], null) : (null, Plusieurs($"Plusieurs entreprises répondent à « {saisie} »", exactes));
        const string nom = "ISNULL(NULLIF(e.Denomination, ''), LTRIM(RTRIM(CONCAT(e.Patronyme, ' ', e.Prenom))))";
        var nommees = await LireAsync(geste, $"{nom} = @v", saisie, ct);
        if (nommees.Count == 1) return (nommees[0], null);
        if (nommees.Count > 1) return (null, Plusieurs($"Plusieurs entreprises se nomment « {saisie} »", nommees));
        var proches = saisie.Length < 3 ? [] : await LireAsync(geste, $"{nom} LIKE @v", FormeLigne.Contient(saisie), ct);
        return (null, proches.Count == 0 ? $"Aucune entreprise du greffe ne répond à « {saisie} » : donnez son numéro de gestion, son SIREN ou son nom exact." : Plusieurs($"Aucune entreprise ne se nomme exactement « {saisie} »", proches));
    }

    private static string Plusieurs(string constat, List<Arrivee> choix)
        => $"{constat} : donnez le numéro de gestion ou le SIREN de la bonne. {string.Join(" ; ", choix.Take(5).Select(a => a.Designation))}{(choix.Count > 5 ? " ; et d'autres" : "")}.";

    private static async Task<List<Arrivee>> LireAsync(GesteEnCours geste, string condition, string valeur, CancellationToken ct)
    {
        var trouvees = new List<Arrivee>();
        await using var r = await geste.LireAsync($"""
            SELECT TOP (6) e.Id, e.IdPersonne, ISNULL(NULLIF(e.Denomination, ''), LTRIM(RTRIM(CONCAT(e.Patronyme, ' ', e.Prenom)))) AS Nom, g.NumeroGestion, ISNULL(p.Siren, e.SirenDeclare) AS Siren
            FROM rcs.Personne AS p JOIN rcs.Identite AS e ON e.IdPersonne = p.Id AND e.EstCourante = 1
            OUTER APPLY (SELECT TOP (1) d.NumeroGestion FROM rcs.Dossier AS d JOIN rcs.Identite AS x ON x.Id = d.IdIdentite WHERE x.IdPersonne = p.Id AND d.Genre = 'Rcs'
                         ORDER BY CASE WHEN d.NumeroGestion = @v THEN 0 ELSE 1 END, d.Id DESC) AS g
            WHERE p.EstEntreprise = 1 AND {condition} ORDER BY Nom, p.Id
            """, ct, new SqlParameter("@v", valeur));
        while (await r.ReadAsync(ct)) trouvees.Add(new Arrivee(r.GetInt32(0), r.GetInt32(1), FormeLigne.Texte(r, "Nom"), FormeLigne.Texte(r, "NumeroGestion"), FormeLigne.Texte(r, "Siren")));
        return trouvees;
    }
}
