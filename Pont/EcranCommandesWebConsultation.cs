using System.Net.Http;
using System.Text.Json;
using RigV3.Contrats.EcransGeneres;
using RigV3.Contrats.EcransMain;

namespace RigV3Desktop.Pont;

public sealed partial class SessionCommandesWeb
{
    internal string? GreffeConsultation { get; init; }
    internal CommandeWebLue[] CommandesLues { get; private set; } = [];

    internal ConsultationCommandeWeb? Consultation(int id, string source)
        => Selection?.Id == id && CommandesLues.FirstOrDefault(c => c.Id == id) is { } c
            ? new(id, c.Reference, c.NumeroSuivi, c.Etat, c.Siren, source) : null;
}

public static partial class EcranCommandesWeb
{
    [JSInvokable("EcranCommandesWeb.Consulter")]
    public static Task<DocumentFiche> Consulter(string session, int id, string source)
        => ConsulterAsync(ClientServeur.Actif, SessionAgent.CodeGreffe, session, id, source);

    public static async Task<DocumentFiche> ConsulterAsync(ClientServeur? serveur, string? greffe, string session, int id, string source)
    {
        static DocumentFiche Refus(string motif) => new("", [], motif);
        var s = Sessions.Lire(session);
        if (serveur is null || string.IsNullOrWhiteSpace(greffe) || !s.LueEnBase || greffe != s.GreffeConsultation)
            return Refus("Consultation indisponible. Rouvrez les commandes sur le serveur du greffe.");

        // Le verrou protège la sélection, jamais l'attente du PDF : l'agent peut changer de commande.
        ConsultationCommandeWeb? demande;
        await s.Verrou.WaitAsync();
        try { demande = s.Consultation(id, source); }
        finally { s.Verrou.Release(); }
        if (demande is null) return Refus("Sélectionnez de nouveau la commande à consulter.");
        try
        {
            var doc = await serveur.EnvoyerAsync<ConsultationCommandeWeb, DocumentEdition>(
                RoutesEcransMain.Pour(ConsultationCommandeWeb.Route, greffe), demande);
            return doc is { Type: "application/pdf", Contenu: { Length: > 0 } pdf }
                ? new DocumentFiche(doc.Type, [pdf]) : Refus(doc.Motif ?? "Aucun PDF reçu. Réessayez la consultation.");
        }
        catch (ErreurServeur e) when (e.Corps is { Length: > 0 } corps && MotifRefus(corps) is { } motif)
        {
            return Refus(motif);
        }
        catch (Exception e) when (e is ErreurServeur or HttpRequestException or TaskCanceledException or JsonException)
        {
            return Refus("Consultation indisponible. Vérifiez la connexion au serveur du greffe puis réessayez.");
        }
    }
}
