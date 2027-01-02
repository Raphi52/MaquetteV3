using System.Data;
using Microsoft.Data.SqlClient;

namespace RigV3.Serveur.Socle.EcransGeneres;

/// <summary>
/// LES DEMANDES DU GUICHET EN ÉCRITURE (lot 19 du plan-ed72ac5b, 25/12/2026 ; RCS-014, docs/reconstruction/modele-v3/guichet.md). Une demande se LIT avec ce qu'elle concerne dans la vue
/// <c>rcs.DemandeLiee</c>, une ligne par demande. Elle s'ÉCRIT en trois tables : <c>rcs.Demande</c>, chaque chose qu'elle concerne dans <c>rcs.DemandeObjet</c> (une ligne, une vraie clé), la demande dont
/// elle est née ou qui la bloque dans <c>rcs.LienDemande</c>. Les deux dernières ne s'écrivent que par ici : une nature et un rôle par demande, jamais deux.
/// </summary>
internal static class DemandesRcs
{
    /// <summary>Les sortes d'objets (rcs.DemandeObjet.Nature) que les écrans et les éditions nomment.</summary>
    internal const string Dossier = "Dossier", NonInscrit = "NonInscrit", Action = "Action", Surete = "Surete", FormaliteSurete = "FormaliteSurete", DemandeCasier = "DemandeCasier", Entreprise = "Entreprise",
        DemandeVisee = "Demande", Instance = "Instance", Procedure = "Procedure", Prevention = "Prevention", Evenement = "Evenement", Decision = "Decision", Mesure = "Mesure", DepotProcedure = "DepotProcedure",
        AnnonceBodacc = "AnnonceBodacc", AnnonceJournal = "AnnonceJournal", Enrolement = "Enrolement", InscriptionRecue = "InscriptionRecue", Encaissement = "Encaissement";

    /// <summary>Où s'écrit une colonne de <c>rcs.DemandeLiee</c> qui n'est pas une colonne de la demande : la nature de l'objet, son rôle, et sa colonne dans <c>rcs.DemandeObjet</c>.</summary>
    private static readonly IReadOnlyDictionary<string, (string Nature, string Role, string Colonne)> Objets = new Dictionary<string, (string, string, string)>(StringComparer.Ordinal)
    {
        ["IdDossier"] = (Dossier, "Principal", "IdDossier"), ["IdNonInscrit"] = (NonInscrit, "Principal", "IdDossier"), ["IdAction"] = (Action, "Principal", "IdAction"),
        ["IdActionSecondaire"] = (Action, "Secondaire", "IdAction"), ["IdSurete"] = (Surete, "Principal", "IdSurete"), ["IdFormaliteSurete"] = (FormaliteSurete, "Principal", "IdFormaliteSurete"),
        ["IdDemandeCasier"] = (DemandeCasier, "Principal", "IdDemandeCasier"), ["IdEntreprise"] = (Entreprise, "Principal", "IdIdentite"), ["IdDemandeVisee"] = (DemandeVisee, "Principal", "IdDemandeVisee"),
    };

    /// <summary>De même pour la demande dont elle est née, et celle qui la bloque (<c>rcs.LienDemande.Nature</c>).</summary>
    private static readonly IReadOnlyDictionary<string, string> Liens = new Dictionary<string, string>(StringComparer.Ordinal) { ["IdDemandeMere"] = "Fille", ["IdDemandeBloquante"] = "Bloquante" };

    /// <summary>La colonne d'une sorte d'objet judiciaire ou reçu, que la vue ne rend pas : elle se lit dans <c>rcs.DemandeObjet</c>.</summary>
    internal static string ColonneDe(string nature) => nature switch
    {
        Dossier or NonInscrit => "IdDossier",
        Entreprise => "IdIdentite",
        DemandeVisee => "IdDemandeVisee",
        Instance or Procedure or Prevention or Evenement or Decision or Mesure or DepotProcedure or AnnonceBodacc or AnnonceJournal or Enrolement or InscriptionRecue or Encaissement
            or Action or Surete or FormaliteSurete or DemandeCasier => "Id" + nature,
        _ => throw new ArgumentException($"« {nature} » n'est pas une sorte d'objet d'une demande (rcs.DemandeObjet).", nameof(nature)),
    };

    /// <summary>
    /// Une demande neuve, avec ce qu'elle concerne : <paramref name="valeurs"/>, les colonnes de <c>rcs.DemandeLiee</c>. Une demande née validée est datée (RIG v2 le faisait par un déclencheur,
    /// T_DEMANDE_VALIDATION_INS) ; sans agent dit, elle est a celui du geste. Rend son identifiant.
    /// </summary>
    internal static async Task<int> CreerAsync(GesteEnCours geste, IReadOnlyDictionary<string, object?> valeurs, CancellationToken ct)
    {
        var propres = valeurs.Where(v => !Objets.ContainsKey(v.Key) && !Liens.ContainsKey(v.Key)).ToDictionary(v => v.Key, v => v.Value, StringComparer.Ordinal);
        if (propres.GetValueOrDefault("Etat") is "V" && propres.GetValueOrDefault("ValideeLe") is null or DBNull) propres["ValideeLe"] = geste.Maintenant;
        if (propres.GetValueOrDefault("IdCompte") is null or DBNull) propres["IdCompte"] = await CompteAsync(geste, ct);
        var id = await geste.InsererAsync("rcs.Demande", "Id", propres, ct);
        foreach (var (colonne, valeur) in valeurs)
            if (valeur is not (null or DBNull) && !propres.ContainsKey(colonne)) await LierAsync(geste, id, ct, (colonne, Convert.ToInt32(valeur, System.Globalization.CultureInfo.InvariantCulture)));
        return id;
    }

    /// <summary>Le compte de l'agent du geste (soc.Compte) ; null s'il n'en a pas dans ce greffe (un automate sans compte).</summary>
    internal static async Task<int?> CompteAsync(GesteEnCours geste, CancellationToken ct)
    {
        await using var r = await geste.LireAsync("SELECT TOP (1) Id FROM soc.Compte WHERE CompteWindows = @c ORDER BY Id", ct, new SqlParameter("@c", geste.Agent.CompteWindows));
        return await r.ReadAsync(ct) ? r.GetInt32(0) : null;
    }

    /// <summary>Ce que la demande concerne, ou la demande dont elle est née : chaque <paramref name="objets"/>, une colonne de <c>rcs.DemandeLiee</c> et sa valeur ; null retire le lien.</summary>
    internal static async Task LierAsync(GesteEnCours geste, int idDemande, CancellationToken ct, params (string Colonne, int? Valeur)[] objets)
    {
        foreach (var (colonne, valeur) in objets)
            await geste.EcrireAsync(Lier(colonne, "@valeur", "@demande"), ct, new SqlParameter("@valeur", SqlDbType.Int) { Value = (object?)valeur ?? DBNull.Value }, new SqlParameter("@demande", idDemande));
    }

    /// <summary>
    /// Le même lien, en SQL, à la suite de l'UPDATE de la demande et avec ses paramètres. Ne compte pas dans les lignes écrites : un geste qui vérifie qu'il a changé UNE demande le garde.
    /// </summary>
    /// <param name="colonne">Une colonne de <c>rcs.DemandeLiee</c>.</param>
    /// <param name="valeur">L'expression SQL de l'objet (« @dossier ») ; NULL retire le lien.</param>
    /// <param name="demande">L'expression SQL de la demande.</param>
    /// <param name="garder">Une valeur absente laisse le lien tel qu'il est (« ISNULL(@dossier, l'ancien) »).</param>
    internal static string Lier(string colonne, string valeur, string demande = "@id", bool garder = false)
    {
        var (table, cle, cible, ajout, ajoutees) = Liens.TryGetValue(colonne, out var nature)
            ? ("rcs.LienDemande", $"IdDemande = {demande} AND Nature = N'{nature}'", "IdDemandeOrigine", "Nature", $"N'{nature}'")
            : Objets.TryGetValue(colonne, out var o) ? ("rcs.DemandeObjet", $"IdDemande = {demande} AND Nature = N'{o.Nature}' AND Role = N'{o.Role}'", o.Colonne, "Nature, Role", $"N'{o.Nature}', N'{o.Role}'")
            : throw new ArgumentException($"« {colonne} » n'est pas un objet ni un lien d'une demande (rcs.DemandeLiee).", nameof(colonne));
        return $"""

            SET NOCOUNT ON;
            DELETE FROM {table} WHERE {cle} AND {(garder ? $"({valeur}) <> {cible}" : $"(({valeur}) IS NULL OR ({valeur}) <> {cible})")};
            INSERT INTO {table} (IdDemande, {ajout}, {cible}) SELECT {demande}, {ajoutees}, lie.Id FROM (SELECT {valeur} AS Id) AS lie WHERE lie.Id IS NOT NULL AND NOT EXISTS (SELECT 1 FROM {table} WHERE {cle});
            SET NOCOUNT OFF;
            """;
    }

    /// <summary>Un objet que la vue ne rend pas (l'instance, la procédure, l'événement d'une demande judiciaire), ou un objet de plus que ses éditions nomment. Déjà là : sa valeur est remplacée.</summary>
    internal static async Task AjouterObjetAsync(GesteEnCours geste, int idDemande, string nature, int valeur, CancellationToken ct)
    {
        var colonne = ColonneDe(nature);
        await geste.EcrireAsync($"DELETE FROM rcs.DemandeObjet WHERE IdDemande = @d AND Nature = @n AND Role = N'Principal' AND {colonne} <> @v", ct, new SqlParameter("@d", idDemande), new SqlParameter("@n", nature), new SqlParameter("@v", valeur));
        await geste.EcrireAsync($"""
            INSERT INTO rcs.DemandeObjet (IdDemande, Nature, Role, {colonne}) SELECT @d, @n, N'Principal', @v WHERE NOT EXISTS (SELECT 1 FROM rcs.DemandeObjet WHERE IdDemande = @d AND Nature = @n AND Role = N'Principal')
            """, ct, new SqlParameter("@d", idDemande), new SqlParameter("@n", nature), new SqlParameter("@v", valeur));
    }

    /// <summary>
    /// Supprime des événements de procédure ; les demandes qui les nommaient restent, sans eux. DOSSIER_DEMANDE de RIG v2 n'avait pas de clé étrangère : la ligne y restait, sur un événement disparu.
    /// Les mentions demandees au registre restent aussi, sans lui : EDI_MOF de RIG v2 gardait le numero d'un evenement disparu.
    /// Tout autre lien (annonce, publicité, casier, dépôt, événement en attente) refuse la suppression, comme les clés de RIG v2.
    /// </summary>
    /// <param name="condition">Les événements : « IdInstance = @id », « Id = @id ».</param>
    internal static async Task SupprimerEvenementsAsync(GesteEnCours geste, string condition, int id, CancellationToken ct)
    {
        await geste.EcrireAsync($"DELETE FROM rcs.DemandeObjet WHERE IdEvenement IN (SELECT Id FROM pcol.Evenement WHERE {condition})", ct, new SqlParameter("@id", id));
        await geste.EcrireAsync($"UPDATE edi.MentionTransmise SET IdEvenement = NULL WHERE IdEvenement IN (SELECT Id FROM pcol.Evenement WHERE {condition})", ct, new SqlParameter("@id", id));
        await geste.EcrireAsync($"DELETE FROM pcol.Evenement WHERE {condition}", ct, new SqlParameter("@id", id));
    }

    /// <summary>
    /// Supprime une instance, ses notes et les réponses du défendeur, une fois ses parties, ses décisions et ses événements effacés ; les demandes qui la nommaient restent, sans elle, comme pour un événement.
    /// Tout autre lien (appel, relance, formalité, instance jointe) refuse la suppression.
    /// </summary>
    internal static async Task SupprimerInstanceAsync(GesteEnCours geste, int id, CancellationToken ct)
    {
        await SupprimerDecisionsAsync(geste, id, ct);
        await geste.EcrireAsync("DELETE FROM pcol.ChefDecision WHERE IdChefDemande IN (SELECT Id FROM pcol.ChefDemande WHERE IdInstance = @id)", ct, new SqlParameter("@id", id));
        foreach (var table in new[] { "rcs.DemandeObjet", "pcol.Note", "pcol.ReponseDefendeur", "pcol.ChefDemande" }) await geste.EcrireAsync($"DELETE FROM {table} WHERE IdInstance = @id", ct, new SqlParameter("@id", id));
        await geste.EcrireAsync("DELETE FROM pcol.Instance WHERE Id = @id", ct, new SqlParameter("@id", id));
    }

    /// <summary>Une affaire qui s'efface n'est pas enregistrée : RIG v2 retire ses lignes une à une, et ne renvoie ses audiences que dans XXINS (Instance.cs:4590, LecteurSuppressions).</summary>
    internal const string AffaireEffacee = "l'affaire s'efface, elle n'est pas enregistrée (frmCreanceControle.frm:592-660, frmPCTPG.frm:1192-1283)";

    /// <summary>Supprime les décisions d'une instance, avec ce qui ne tient qu'à elles : recours, annotations, destinataires, changement de juge ordonné, liens de demande.</summary>
    internal static async Task SupprimerDecisionsAsync(GesteEnCours geste, int idInstance, CancellationToken ct)
    {
        foreach (var table in new[] { "pcol.VoieRecours", "pcol.Annotation", "pcol.DestinataireDecision", "pcol.ChangementJuge", "rcs.DemandeObjet" })
            await geste.EcrireAsync($"DELETE FROM {table} WHERE IdDecision IN (SELECT Id FROM pcol.Decision WHERE IdInstance = @id)", ct, new SqlParameter("@id", idInstance));
        await geste.EcrireSansRenvoiAsync(AffaireEffacee, "DELETE FROM pcol.Decision WHERE IdInstance = @id", ct, new SqlParameter("@id", idInstance));
    }

    /// <summary>Le type d'une demande : celui dont <paramref name="reference"/> est le code de traitement, le plus ancien s'il y en a plusieurs. Aucun : elle garde le sien.</summary>
    internal static Task<int> TyperAsync(GesteEnCours geste, int idDemande, string reference, CancellationToken ct)
        => geste.EcrireAsync("UPDATE rcs.Demande SET IdTypeDemande = ISNULL((SELECT TOP (1) t.Id FROM rcs.TypeDemande AS t WHERE t.Reference = @r ORDER BY t.Id), IdTypeDemande) WHERE Id = @d", ct,
            new SqlParameter("@r", reference), new SqlParameter("@d", idDemande));

    /// <summary>Le client pour qui la demande est faite. Une demande qui en a déjà un autre le garde (RIG v2 : une seule ligne d'EXPRIMER par demande).</summary>
    internal static Task<int> DemandeurAsync(GesteEnCours geste, int idDemande, int client, CancellationToken ct)
        => geste.EcrireAsync("UPDATE rcs.Demande SET IdClient = @c WHERE Id = @d AND IdClient IS NULL", ct, new SqlParameter("@c", client), new SqlParameter("@d", idDemande));

    /// <summary>Le même, avec sa référence et la personne à qui l'adresser : remplacées s'il est déjà le client de la demande.</summary>
    internal static Task<int> DemandeurAsync(GesteEnCours geste, int idDemande, int client, string? reference, string? attention, CancellationToken ct)
        => geste.EcrireAsync("UPDATE rcs.Demande SET IdClient = @c, ReferenceClient = @r, AttentionClient = @a WHERE Id = @d AND (IdClient IS NULL OR IdClient = @c)", ct,
            new SqlParameter("@c", client), new SqlParameter("@r", (object?)reference ?? DBNull.Value), new SqlParameter("@a", (object?)attention ?? DBNull.Value), new SqlParameter("@d", idDemande));

    /// <summary>En SQL : une demande de l'affaire <paramref name="affaire"/> relève d'un de ces services (le domaine de son type : ADM, LEGAL, RCS...).</summary>
    internal static string DUnService(string affaire, IEnumerable<string> services)
        => "EXISTS (SELECT 1 FROM rcs.Demande AS ds INNER JOIN rcs.TypeDemande AS ca ON ca.Reference = ds.CodeFonction INNER JOIN rcs.TypeDemande AS cb ON cb.Id = ca.IdDomaine " +
           $"WHERE ds.IdAffaire = {affaire} AND cb.Reference IN ({string.Join(", ", services.Select(s => $"N'{s}'"))}))";

    /// <summary>L'objet d'une ligne de <c>rcs.DemandeObjet</c>, quelle que soit sa sorte.</summary>
    internal const string Valeur = "COALESCE(IdInstance, IdProcedure, IdPrevention, IdEvenement, IdDecision, IdMesure, IdDepotProcedure, IdAnnonceBodacc, IdAnnonceJournal, IdEnrolement, IdInscriptionRecue, IdEncaissement, IdDossier, " +
        "IdAction, IdSurete, IdFormaliteSurete, IdDemandeCasier, IdIdentite, IdDemandeVisee)";

    /// <summary>Les sortes d'objets qu'une demande en cours verrouille : celles que RIG v2 rangeait dans DOSSIER_DEMANDE.</summary>
    internal const string Verrouillables = "N'Instance', N'Procedure', N'Prevention', N'Evenement', N'Decision', N'Mesure', N'DepotProcedure', N'AnnonceBodacc', N'AnnonceJournal', N'Enrolement', N'InscriptionRecue', N'Encaissement'";

    /// <summary>Le même, d'un identifiant porté en texte (la valeur d'un champ d'écran, d'une source d'édition).</summary>
    internal static Task AjouterObjetAsync(GesteEnCours geste, int idDemande, string nature, string valeur, CancellationToken ct)
        => AjouterObjetAsync(geste, idDemande, nature, int.Parse(valeur, System.Globalization.CultureInfo.InvariantCulture), ct);

    /// <summary>L'état d'une demande et son libellé (« V », « Validée ») : une source SQL aux colonnes Code et Libelle.</summary>
    internal const string Etats =
        "(SELECT v.Code, v.Libelle FROM (VALUES (N'A', N'Arrivée'), (N'I', N'Interrompue'), (N'N', N'Réclamation'), (N'O', N'Refus'), (N'Q', N'Qualifiée'), (N'R', N'Réservée'), (N'T', N'Terminée'), (N'V', N'Validée'), (N'W', N'En attente'), (N'X', N'Supprimé')) AS v (Code, Libelle))";
}
