using System.Globalization;
using Microsoft.Data.SqlClient;
using RigV3.Contrats.EcransGeneres;

namespace RigV3.Serveur.Socle.EcransGeneres;

// « REJETS SERPENT » (PROC_RSERP ; lot 28 du plan-30d57fd7, 01/01/2027) : ce qu'Experian a refusé des inscriptions transmises, à corriger puis à déclarer traité.
// SOURCE : RIG v2 2026.6.6, RIG\DLL\Processus\Inscriptions\PROC_RSERP\OPE_REJETS_SERPENT.cs. Les rejets sont rangés par Serveur/Socle/Echanges/RejetsExperian.cs (edi.RejetExperian) ; l'écran est décrit dans
// Pont/EcransGeneres/RejetsSerpent.cs. Deux écarts voulus : plusieurs rejets cochés se déclarent traités ensemble (un seul dans RIG v2), et quand l'inscription n'est pas identifiée, le sous-menu des cinquante
// dernières inscriptions du débiteur devient une saisie : une seule inscription s'ouvre d'office, plusieurs se nomment et l'agent donne la sienne.
internal sealed class LecteurRejetsSerpent : IRechercheEcran
{
    public string Procedure => EcrivainRejetsSerpent.Code;

    internal const string Identifiee = "Inscription identifiée", NonIdentifiee = "Inscription non identifiée";
    internal const string CritereInscription = "Numéro d'inscription", CritereSiren = "SIREN", CritereDenomination = "Dénomination", CritereTraites = "Afficher aussi les rejets traités";

    public IReadOnlyCollection<string> Criteres { get; } = [CritereInscription, CritereSiren, CritereDenomination, CritereTraites];

    private const string Requete = """
        SELECT TOP (@plafond) r.Id, r.EstTraite, r.CompteRenduLe, r.EnvoyeLe, r.NumeroEnvoi, r.TypeSegment, r.CodeRubrique, r.CodeErreur, r.LibelleErreur, r.TraiteLe, r.IdSurete,
               u.NumeroInscription, e.Denomination, e.SirenDeclare, CONCAT(c.Nom, ' ', c.Prenom) AS Agent, COUNT(*) OVER () AS Total
        FROM edi.RejetExperian AS r
        LEFT JOIN rcs.Surete AS u ON u.Id = r.IdSurete
        LEFT JOIN edi.SocieteSurveillee AS s ON s.Id = r.IdSocieteSurveillee
        LEFT JOIN rcs.Identite AS e ON e.Id = s.IdIdentite
        LEFT JOIN soc.Compte AS c ON c.Id = r.IdCompte
        WHERE 1 = 1 /*filtres*/
        ORDER BY r.CompteRenduLe DESC, r.Id DESC
        """;

    public Task<LignesLues> LireAsync(SqlConnection baseGreffe, DateTime aujourdhui, int plafond, CancellationToken ct)
        => ChercherAsync(baseGreffe, new RechercheEcran("", new Dictionary<string, string>()), aujourdhui, plafond, ct);

    public Task<LignesLues> ChercherAsync(SqlConnection baseGreffe, RechercheEcran recherche, DateTime aujourdhui, int plafond, CancellationToken ct)
    {
        // Les critères de RIG v2 (_GetClauseRecherche) : le numéro et la dénomination contiennent la saisie, le SIREN commence par elle, blancs ignorés.
        var f = new FiltresRecherche();
        if (CriteresConsultation.OuiNon(recherche.Critere(CritereTraites)) is not true) f.Ajouter("r.EstTraite = 0");
        static string CommencePar(string texte) => FormeLigne.Contient(texte.Replace(" ", "", StringComparison.Ordinal))[1..];
        if (!string.IsNullOrWhiteSpace(recherche.Texte))
            f.Ajouter("u.NumeroInscription LIKE @texte OR e.Denomination LIKE @texte OR e.SirenDeclare LIKE @texteSiren",
                ("@texte", FormeLigne.Contient(recherche.Texte.Trim())), ("@texteSiren", CommencePar(recherche.Texte)));
        if (recherche.Critere(CritereInscription) is { } numero && !string.IsNullOrWhiteSpace(numero)) f.Ajouter("u.NumeroInscription LIKE @numero", ("@numero", FormeLigne.Contient(numero.Trim())));
        if (recherche.Critere(CritereSiren) is { } siren && !string.IsNullOrWhiteSpace(siren)) f.Ajouter("e.SirenDeclare LIKE @siren", ("@siren", CommencePar(siren)));
        if (recherche.Critere(CritereDenomination) is { } nom && !string.IsNullOrWhiteSpace(nom)) f.Ajouter("e.Denomination LIKE @denomination", ("@denomination", FormeLigne.Contient(nom.Trim())));
        return LectureEcran.LireAsync(baseGreffe, Requete.Replace("/*filtres*/", f.EnSuite, StringComparison.Ordinal), Ligne, ct, f.Parametres(new SqlParameter("@plafond", plafond)));
    }

    private static LigneLue Ligne(SqlDataReader r)
    {
        var traite = (bool)r["EstTraite"];
        string inscription = FormeLigne.Texte(r, "NumeroInscription"), siren = FormeLigne.Texte(r, "SirenDeclare"), envoi = FormeLigne.Texte(r, "NumeroEnvoi");
        var rubrique = $"{FormeLigne.Texte(r, "TypeSegment")} {FormeLigne.Texte(r, "CodeRubrique")}".Trim();
        var traitePar = FormeLigne.Joindre(FormeLigne.Texte(r, "Denomination") is { Length: > 0 } nom ? nom : "Débiteur inconnu", inscription.Length > 0 ? $"inscription {inscription}" : null);
        return new LigneLue(traitePar, FormeLigne.Joindre(
                $"{FormeLigne.Texte(r, "CodeErreur")} - {FormeLigne.Texte(r, "LibelleErreur")}",
                rubrique.Length > 0 ? $"rubrique {rubrique}" : null,
                siren.Length > 0 ? $"SIREN {FormeLigne.Siren(siren)}" : null,
                FormeLigne.DateDe(r, "CompteRenduLe") is { } rendu ? $"compte rendu du {FormeLigne.Date(rendu)}" : null,
                FormeLigne.DateDe(r, "EnvoyeLe") is { } envoye ? $"envoi{(envoi.Length > 0 ? $" n° {envoi}" : "")} du {FormeLigne.Date(envoye)}" : null,
                traite ? $"traité le {FormeLigne.Date(FormeLigne.DateDe(r, "TraiteLe"))}{(FormeLigne.Texte(r, "Agent").Trim() is { Length: > 0 } agent ? $" par {agent}" : "")}" : null),
            r["IdSurete"] is DBNull ? NonIdentifiee : Identifiee, traite ? "Validee" : "AFaire", [])
        {
            Id = Convert.ToInt32(r["Id"], CultureInfo.InvariantCulture).ToString(CultureInfo.InvariantCulture),
        };
    }
}

/// <summary>Les gestes du menu de la ligne (_MenuRejetsOpening) : corriger l'inscription (XINS la remet à transmettre), ou l'une de celles du débiteur ; déclarer le rejet traité.</summary>
internal sealed class EcrivainRejetsSerpent : IEcrivainEcran
{
    internal const string Code = "PROC_RSERP", Corriger = "Corriger l'inscription", CorrigerDuDebiteur = "Corriger une inscription du débiteur", Declarer = "Déclarer le rejet traité", Saisie = "Inscription à corriger";

    /// <summary>NB_MAX_INSCRIPTIONS_DEBITEUR.</summary>
    private const int InscriptionsDuDebiteur = 50;

    public string Procedure => Code;
    public string Ecran => "Rejets Serpent";
    public IReadOnlyCollection<TypeGeste> Gestes { get; } = [TypeGeste.Agir];

    private sealed record Rejet(int Id, bool EstTraite, int? IdSurete, int? IdSociete, string Inscription);

    public async Task<IssueGeste> JouerAsync(GesteEnCours geste, CancellationToken ct)
    {
        var nom = geste.Demande.Nom;
        if (nom is not (Corriger or CorrigerDuDebiteur or Declarer)) return IssueGeste.Refuser($"Geste inconnu de l'écran « {Ecran} » : {nom}.");
        var ids = geste.Demande.Ids.Distinct(StringComparer.Ordinal).ToArray();
        if (ids.Length == 0) return IssueGeste.Refuser("Aucun rejet coché : rien n'est fait.");
        if (nom != Declarer && ids.Length > 1) return IssueGeste.Refuser("Une inscription se corrige à la fois : cochez un seul rejet.");

        var rejets = new List<Rejet>();
        var refus = new List<ChampEnErreur>();
        foreach (var id in ids)
        {
            var lu = int.TryParse(id, NumberStyles.None, CultureInfo.InvariantCulture, out var n) ? await LireAsync(geste, n, ct) : null;
            if (lu is null) refus.Add(IssueGeste.Ligne(id, $"Le rejet {id} est introuvable dans la base du greffe."));
            else if (nom == Declarer && lu.EstTraite) refus.Add(IssueGeste.Ligne(id, "Ce rejet avait déjà été déclaré traité."));
            else rejets.Add(lu);
        }
        if (rejets.Count == 0) return IssueGeste.Refuser([.. refus]);
        if (nom == Declarer) return await DeclarerAsync(geste, rejets, refus, ct);

        var rejet = rejets[0];
        if (rejet.IdSurete is { } surete) return Ouvrir(ids[0], surete, rejet.Inscription);
        if (nom == Corriger) return IssueGeste.Refuser(IssueGeste.Ligne(ids[0], $"Experian n'a pas permis d'identifier l'inscription de ce rejet : « {CorrigerDuDebiteur} » ouvre celles de son débiteur."));
        return await DuDebiteurAsync(geste, ids[0], rejet, ct);
    }

    private static async Task<Rejet?> LireAsync(GesteEnCours geste, int id, CancellationToken ct)
    {
        await using var r = await geste.LireAsync("SELECT r.EstTraite, r.IdSurete, r.IdSocieteSurveillee, u.NumeroInscription FROM edi.RejetExperian AS r LEFT JOIN rcs.Surete AS u ON u.Id = r.IdSurete WHERE r.Id = @id", ct, new SqlParameter("@id", id));
        return await r.ReadAsync(ct) ? new Rejet(id, (bool)r["EstTraite"], r["IdSurete"] as int?, r["IdSocieteSurveillee"] as int?, FormeLigne.Texte(r, "NumeroInscription")) : null;
    }

    /// <summary>_DeclarerTraite : l'état, la date et l'agent ; un rejet déclaré entre-temps par un collègue n'est pas récrit.</summary>
    private static async Task<IssueGeste> DeclarerAsync(GesteEnCours geste, List<Rejet> rejets, List<ChampEnErreur> refus, CancellationToken ct)
    {
        foreach (var r in rejets)
            await geste.EcrireAsync("UPDATE edi.RejetExperian SET EstTraite = 1, TraiteLe = @le, IdCompte = @compte WHERE Id = @id AND EstTraite = 0", ct,
                new SqlParameter("@le", geste.Maintenant), new SqlParameter("@compte", geste.Agent.Id), new SqlParameter("@id", r.Id));
        var message = rejets.Count > 1 ? $"{rejets.Count} rejets déclarés traités." : "Rejet déclaré traité.";
        if (refus.Count > 0) message += refus.Count > 1 ? $" {refus.Count} lignes refusées en rouge." : " 1 ligne refusée en rouge.";
        return new IssueGeste.Fait(message,
            [.. rejets.Select(r => new TraceGeste("inscription", $"le rejet Experian {r.Id}", (r.IdSurete ?? r.Id).ToString(CultureInfo.InvariantCulture), "a modifie",
                new Dictionary<string, string> { ["État"] = "À traiter" }, new Dictionary<string, string> { ["État"] = "Traité" }))],
            [.. rejets.Select(r => r.Id.ToString(CultureInfo.InvariantCulture))]) { Erreurs = [.. refus] };
    }

    /// <summary>_RemplirInscriptionsDebiteur : les cinquante dernières inscriptions du débiteur que ce numéro Experian désigne.</summary>
    private static async Task<IssueGeste> DuDebiteurAsync(GesteEnCours geste, string id, Rejet rejet, CancellationToken ct)
    {
        var siennes = new List<(int Id, string Numero)>();
        await using (var r = await geste.LireAsync($"""
            SELECT DISTINCT TOP ({InscriptionsDuDebiteur}) u.Id, u.NumeroInscription FROM edi.DebiteurExperian AS d JOIN rcs.PartieSurete AS p ON p.Id = d.IdPartieSurete JOIN rcs.Surete AS u ON u.Id = p.IdSurete
            WHERE d.IdSocieteSurveillee = @s ORDER BY u.NumeroInscription DESC
            """, ct, new SqlParameter("@s", (object?)rejet.IdSociete ?? DBNull.Value)))
            while (await r.ReadAsync(ct)) siennes.Add(((int)r["Id"], FormeLigne.Texte(r, "NumeroInscription")));
        if (siennes.Count == 0) return IssueGeste.Refuser(IssueGeste.Ligne(id, "Aucune inscription trouvée pour ce débiteur."));
        var saisie = (geste.Demande.Valeurs.GetValueOrDefault(Saisie) ?? "").Trim();
        if (siennes.Count == 1 && saisie.Length == 0) return Ouvrir(id, siennes[0].Id, siennes[0].Numero);
        var choisie = siennes.FirstOrDefault(x => x.Numero == saisie);
        if (choisie.Id != 0) return Ouvrir(id, choisie.Id, choisie.Numero);
        var liste = string.Join(", ", siennes.Select(x => x.Numero)) + (siennes.Count == InscriptionsDuDebiteur ? $" (les {InscriptionsDuDebiteur} dernières)" : "");
        return IssueGeste.Refuser([new ChampEnErreur(Saisie, saisie.Length == 0 ? $"Ce débiteur a plusieurs inscriptions, donnez celle à corriger : {liste}." : $"L'inscription {saisie} n'est pas de ce débiteur. Les siennes : {liste}.")]);
    }

    private static IssueGeste Ouvrir(string id, int idSurete, string numero)
    {
        var inscription = $"Inscription {numero}";
        return IssueGeste.OuvrirEcran($"{inscription} ouverte dans « Corriger une inscription » : corrigée, elle repart dans le prochain envoi à Experian.", [id],
            new OuvertureEcran("PROC_XINS", ListeInscriptions.GroupeInscriptions, $"I{idSurete.ToString(CultureInfo.InvariantCulture)}", inscription),
            new TraceGeste("inscription", $"l'inscription {numero}", idSurete.ToString(CultureInfo.InvariantCulture), "a ouvert", null, new Dictionary<string, string> { ["Écran ouvert"] = "Corriger une inscription" }));
    }
}
