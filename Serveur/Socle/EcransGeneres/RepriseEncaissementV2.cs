using System.Globalization;
using Microsoft.Data.SqlClient;
using RigV3.Contrats.EcransGeneres;
using RigV3.Serveur.Socle.EcransMain;
using static RigV3.Serveur.Socle.EcransGeneres.ArbreGestionCommerciale;

namespace RigV3.Serveur.Socle.EcransGeneres;

/// <summary>
/// « Reprendre un encaissement » (« Gestion commerciale », lot 24 du plan-30d57fd7, 31/12/2026) : l'encaissement reçu sur une autre affaire passe
/// sur l'affaire et le client de la ligne visée. RIG v2 2026.6.6 : l'étape « Encaissement repris » de PROC_FACTURE, dont les règles sont dans
/// RigMetier\Facture\RepriseEncaissement.cs (Controler, Preparer, PreparerTropPercu) et Encaissement.cs (CreateRegularisation :104-140,
/// GetMontantTropPercu :155-169) :
///   - un seul encaissement sur l'affaire d'origine, une seule ventilation, une tarification terminée, un montant positif ;
///   - affaire d'origine SANS article : l'encaissement entier. Non comptabilisé, sa ventilation change d'affaire et de client ; comptabilisé,
///     deux régularisations du jour, sauf d'un client divers à un autre, où la ventilation est réaffectée ;
///   - affaire d'origine FACTURÉE : seul son trop-perçu (ventilé moins facturé), par deux régularisations ; l'encaissement d'origine reste.
/// La V3 en fait un geste de la gestion commerciale, où l'on voit l'affaire à payer, et non une étape de la facture.
/// </summary>
internal static class RepriseEncaissementV2
{
    internal const string Reprendre = "Reprendre un encaissement", ParamAffaire = "Affaire de l'encaissement";

    internal static async Task<IssueGeste> ReprendreAsync(GesteEnCours geste, CancellationToken ct)
    {
        var (visees, erreurs) = GestesGestionCommerciale.Trier(geste, Noeud.Affaire, Noeud.Demande, Noeud.Tarification, Noeud.Facture);
        if (visees.Count != 1)
            return IssueGeste.Refuser(visees.Count > 1 ? "Un encaissement se reprend sur une seule ligne : décochez les autres."
                : erreurs.Count == 1 ? erreurs[0].Message : "Cochez l'affaire, la demande, la tarification ou la facture qui reçoit l'encaissement.", erreurs);
        var (id, cle, type) = visees[0];
        var saisie = geste.Demande.Valeurs.GetValueOrDefault(ParamAffaire)?.Trim() ?? "";
        if (!int.TryParse(saisie, NumberStyles.None, CultureInfo.InvariantCulture, out var source))
            return IssueGeste.Refuser(new ChampEnErreur(ParamAffaire, saisie.Length == 0 ? "Saisissez le numéro de l'affaire qui a reçu l'encaissement."
                                                                                         : $"« {saisie} » n'est pas un numéro d'affaire."));
        var (affaire, client, refus) = await GestesGestionCommerciale.AffaireClientAsync(geste, type, cle, ct);
        if (refus is not null || affaire is not { } cible) return IssueGeste.Refuser(refus ?? "Cette ligne n'a pas d'affaire.");
        if (client is not { } idClient || await GestesGestionCommerciale.ClientAsync(geste, null, idClient, ct) is not { } clientCible)
            return IssueGeste.Refuser("Cette ligne n'a pas un client unique : cochez plutôt la facture ou la tarification à payer.");

        var (origine, ventilation, tropPercu, motif) = await ControlerAsync(geste, source, cible, ct);
        if (origine is null || ventilation is null) return IssueGeste.Refuser(new ChampEnErreur(ParamAffaire, motif!));

        var utilisateur = await DemandeClotureeV2.UtilisateurV2Async(geste, ct);
        var clientOrigine = ventilation.Client;
        var enAttente = false;
        // Un trop-perçu, ou un encaissement comptabilisé qui n'est pas entre deux clients divers : deux régularisations.
        var regulariser = tropPercu is not null;
        if (!regulariser && origine.Comptabilise is not null)
        {
            var clients = await EncaissementsExpresso.ClientsAnnulationAsync(geste, ct);
            if (clientOrigine is not null && clientOrigine == clients.Attente)
            {
                if (clients.Annulation is not { } annulation) return IssueGeste.Refuser("Le client « Client Divers Special ANNULATION » n'existe pas : rien n'est repris.");
                await geste.EcrireAsync("UPDATE v2.VENTILATION SET VENTI_ID_CLIEN = @c WHERE VENTI_ID_VENTI = @v", ct,
                    new SqlParameter("@c", annulation), new SqlParameter("@v", ventilation.Id));
                clientOrigine = annulation;
                enAttente = true;
            }
            regulariser = enAttente || await TypeClientAsync(geste, clientOrigine, ct) == "C" || await TypeClientAsync(geste, idClient, ct) == "C";
        }

        if (!regulariser)
        {
            await geste.EcrireAsync("UPDATE v2.VENTILATION SET VENTI_ID_AFFRE = @a, VENTI_ID_CLIEN = @c WHERE VENTI_ID_VENTI = @v", ct,
                new SqlParameter("@a", cible), new SqlParameter("@c", idClient), new SqlParameter("@v", ventilation.Id));
            return new IssueGeste.Fait($"Encaissement n° {origine.Id} de {CriteresConsultation.Euros(origine.Montant)} repris de l'affaire {source} sur l'affaire {cible}, client {clientCible.Abrege}.",
                [new TraceGeste("encaissement", $"l'encaissement n° {origine.Id}", origine.Id.ToString(CultureInfo.InvariantCulture), "a modifie",
                    new { Affaire = source, Client = ventilation.Client }, new { Geste = "reprise", Affaire = cible, Client = clientCible.Abrege })], [id]);
        }
        if (clientOrigine is not { } idOrigine) return IssueGeste.Refuser("Le client de l'encaissement d'origine est introuvable : rien n'est repris.");
        var montant = tropPercu ?? ventilation.Montant;
        // CreateRegularisation : date du jour, mode REG, titre, banque et payeur recopiés ; le commentaire du trop-perçu nomme l'affaire d'en face.
        var commentaire = origine.Mode == "REG" ? origine.Commentaire
            : $"Encaissement reçu en date du {(ventilation.Date ?? origine.Date).ToString("dd/MM/yyyy", CultureInfo.InvariantCulture)}, {(origine.Titre is { Length: > 0 } t ? ", N°" + t : "")}";
        async Task<int> EcrireAsync(decimal m, int surAffaire, int pourClient, string? texte)
        {
            var e = await GestesGestionCommerciale.InsererEncaissementAsync(geste, m, geste.Maintenant, "REG", origine.Titre, origine.Banque, origine.Payeur, texte,
                origine.Arrivee, utilisateur, ct);
            await GestesGestionCommerciale.InsererVentilationAsync(geste, e, surAffaire, pourClient, ventilation.Payeur, m, geste.Maintenant, ct);
            return e;
        }
        var retrait = await EcrireAsync(-montant, source, idOrigine, tropPercu is null ? commentaire : $"Repris sur l'affaire {cible}");
        var apport = await EcrireAsync(montant, cible, idClient, tropPercu is null ? commentaire : $"Repris depuis l'affaire {source}");
        TraceGeste Trace(int e, decimal m, int a) => new("encaissement", $"l'encaissement n° {e}", e.ToString(CultureInfo.InvariantCulture), "a cree", null,
            new { Geste = "reprise", Encaissement = origine.Id, Montant = m, Affaire = a });
        return new IssueGeste.Fait($"{(tropPercu is null ? $"Encaissement n° {origine.Id}" : $"Trop-perçu de l'encaissement n° {origine.Id}")} repris de l'affaire {source} sur l'affaire {cible}, " +
                                   $"client {clientCible.Abrege} : régularisations n° {retrait} ({CriteresConsultation.Euros(-montant)}) et n° {apport} ({CriteresConsultation.Euros(montant)}).",
            [Trace(retrait, -montant, source), Trace(apport, montant, cible)], [id]);
    }

    private sealed record VentilationReprise(int Id, int? Client, int? Payeur, decimal Montant, DateTime? Date);

    /// <summary>RepriseEncaissement.Controler : l'encaissement à reprendre et sa ventilation, le trop-perçu si l'affaire est facturée ; sinon le motif.</summary>
    private static async Task<(EncaissementsExpresso.Encaissement? Origine, VentilationReprise? Ventilation, decimal? TropPercu, string? Motif)> ControlerAsync(
        GesteEnCours geste, int source, int cible, CancellationToken ct)
    {
        var encaissements = new List<int>();
        await using (var r = await geste.LireAsync("""
            SELECT DISTINCT e.ENCMT_ID_ENCMT FROM v2.ENCAISSEMENT AS e INNER JOIN v2.VENTILATION AS v ON v.VENTI_ID_ENCMT = e.ENCMT_ID_ENCMT WHERE v.VENTI_ID_AFFRE = @a
            """, ct, new SqlParameter("@a", source)))
            while (await r.ReadAsync(ct)) encaissements.Add(r.GetInt32(0));
        if (encaissements.Count == 0) return (null, null, null, "Il n'y a pas de ventilation d'encaissement dans cette affaire.");
        if (encaissements.Count > 1) return (null, null, null, "Il y a plus d'un encaissement dans cette affaire.");
        if (source == cible) return (null, null, null, "Cette affaire est celle que vous facturez : son encaissement y est déjà.");

        int articles, nonFactures;
        await using (var r = await geste.LireAsync("""
            SELECT COUNT(*), ISNULL(SUM(CASE WHEN ISNULL(ARTUT_NUMERO_FACTURE, '') = '' THEN 1 ELSE 0 END), 0) FROM v2.ARTICLE_UTILISE WHERE ARTUT_ID_AFFRE = @a
            """, ct, new SqlParameter("@a", source)))
        {
            await r.ReadAsync(ct);
            (articles, nonFactures) = (r.GetInt32(0), r.GetInt32(1));
        }
        if (nonFactures > 0) return (null, null, null, "La tarification de cette affaire n'est pas terminée : au moins un article n'est pas encore facturé.");
        decimal? tropPercu = null;
        if (articles > 0)
        {
            // Le dû se lit sur le montant des FACTURES, jamais sur la somme des articles : la TVA est arrondie par facture.
            await using (var r = await geste.LireAsync("""
                SELECT CASE WHEN t.Facture < 0 THEN t.Ventile ELSE t.Ventile - t.Facture END
                FROM (SELECT ISNULL((SELECT SUM(VENTI_MONTANT) FROM v2.VENTILATION WHERE VENTI_ID_AFFRE = @a), 0) AS Ventile,
                             ISNULL((SELECT SUM(f.FACTU_MONTANT_TTC)
                                     FROM (SELECT DISTINCT ARTUT_NUMERO_FACTURE FROM v2.ARTICLE_UTILISE WHERE ARTUT_ID_AFFRE = @a AND ISNULL(ARTUT_NUMERO_FACTURE, '') <> '') AS n
                                     INNER JOIN v2.FACTURE AS f ON f.FACTU_NUMERO_FACTURE = n.ARTUT_NUMERO_FACTURE), 0) AS Facture) AS t
                """, ct, new SqlParameter("@a", source)))
            {
                await r.ReadAsync(ct);
                tropPercu = Math.Round(Convert.ToDecimal(r.GetValue(0), CultureInfo.InvariantCulture), 2, MidpointRounding.ToEven);
            }
            if (tropPercu <= 0)
                return (null, null, null, "Les articles tarifés sur cette demande consomment tout l'encaissement : il n'y a pas de trop-perçu à reprendre.");
        }
        if (await EncaissementsExpresso.LireAsync(geste, encaissements[0], ct) is not { } origine)
            return (null, null, null, "L'encaissement de cette affaire n'existe plus.");
        var ventilations = new List<VentilationReprise>();
        await using (var r = await geste.LireAsync("""
            SELECT VENTI_ID_VENTI, VENTI_ID_CLIEN, VENTI_ID_PYEUR, VENTI_MONTANT, VENTI_DATE_VENTILATION FROM v2.VENTILATION WITH (UPDLOCK, HOLDLOCK) WHERE VENTI_ID_ENCMT = @e
            """, ct, new SqlParameter("@e", origine.Id)))
            while (await r.ReadAsync(ct))
                ventilations.Add(new VentilationReprise(r.GetInt32(0), CriteresConsultation.EntierDe(r, "VENTI_ID_CLIEN"), CriteresConsultation.EntierDe(r, "VENTI_ID_PYEUR"),
                    CriteresConsultation.Decimal(r, "VENTI_MONTANT") ?? 0m, FormeLigne.DateDe(r, "VENTI_DATE_VENTILATION")));
        if (ventilations.Count > 1) return (null, null, null, "Cet encaissement est scindé en plusieurs ventilations.");
        if (origine.Montant <= 0 || ventilations.Count == 0 || ventilations[0].Montant <= 0)
            return (null, null, null, "Cet encaissement n'a pas de montant positif à reprendre.");
        return (origine, ventilations[0], tropPercu, null);
    }

    private static async Task<string?> TypeClientAsync(GesteEnCours geste, int? client, CancellationToken ct)
    {
        if (client is not { } id) return null;
        await using var r = await geste.LireAsync("SELECT RTRIM(Type) FROM fac.ClientNomme WHERE Id = @c", ct, new SqlParameter("@c", id));
        return await r.ReadAsync(ct) && !r.IsDBNull(0) ? r.GetString(0) : null;
    }
}
