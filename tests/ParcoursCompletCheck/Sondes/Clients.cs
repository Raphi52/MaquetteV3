using RigV3Desktop.Pont;

namespace ParcoursCompletCheck;

/// <summary>
/// « Clients » (PROC_GCLIENT, Pont/EcranClientsBase.cs) : « Nouveau » client de la liste de RIG v2 (FORM_GCLIENT.cs:24-28, la fiche client
/// ouverte vide puis « Valider » : PROC_FCLIENT.DoSauveBeforeEtape, Client.Sauve ; écriture : Serveur/Socle/EcransMain/EcritureClients.cs),
/// joué par le pont (CreerAsync) puis relu par le pont : la liste des clients en compte (ClientsAsync) le montre, à ses valeurs. Comparé à un
/// SELECT : la fiche partagée rec.Client et le premier solde à 0 que RIG v2 donne à un client en compte neuf (Client.cs:534-560). Le jumeau
/// refusé : un second client au même abrégé (« Veuillez choisir un abrégé différent. », OPE_IDENTIFICATION.cs:179).
///
/// LE JEU : la structure comptable commune (JeuComptable : l'agent sonde.compta12 a un identifiant RIG v2, que le premier solde porte).
/// Lot 12 du plan « RIG v3 complet, mesuré par le banc du parcours complet » (28/11/2026).
/// </summary>
public sealed class SondeClients : ISondeEcran
{
    private const string Abrege = "S12NOUV";

    public string Code => "PROC_GCLIENT";

    public string? Jeu => JeuSonde.EnDeuxTemps(JeuComptable.Structure, JeuComptable.Donnees);

    public async Task<PreuveSonde> GesteAsync(ContexteSonde c)
    {
        var client = c.ClientDe(JeuComptable.Agent);
        var saisie = new ClientSaisi(Abrege: Abrege, Nom: "CLIENT CREE PAR LA SONDE", Compte: "41142003", EtatCompte: "A", Groupe: "CL",
                                     Mail: "sonde12@greffe.example", TelPrincipal: "0322000012", ModePaiement: "CH", ReleveFacture: true);
        var r = await EcranClients.CreerAsync(client, c.Greffe, saisie);
        // fix-ok: le diagnostic temporaire de cette sonde (corps de la reponse, SQL direct) a mesure la cause du 500 le 28/11/2026 :
        // KeyNotFoundException dans EcritureClients.cs (« ??= » sur un dictionnaire) ; il est retire.
        if (!r.Fait || r.Ids is not [var id]) return new(false, false, $"Nouveau client {Abrege} : refusé « {r.Message} »");
        var jumeau = await EcranClients.CreerAsync(client, c.Greffe, saisie with { Compte = "41142004" });

        var relus = await EcranClients.ClientsAsync(client, c.Greffe);
        var lu = relus.Clients.FirstOrDefault(x => x.Abrege == Abrege);
        var nom = await c.Valeur($"SELECT Nom FROM rec.Client WHERE Id = {id}");
        var compte = await c.Valeur($"SELECT NumeroCompte FROM rec.Client WHERE Id = {id}");
        var solde = await c.Valeur($"SELECT COUNT(*) FROM v2.CLIENT_SOLDE WHERE CLISO_ID_CLIEN = {id} AND CLISO_MONTANT = 0 AND CLISO_ID_UTLST = 4200001");
        var edi = await c.Valeur($"SELECT EtatEdi FROM rec.Client WHERE Id = {id}");
        var preuve = $"client n°{id} relu par le pont : {(lu is null ? "absent de la liste" : $"{lu.Abrege}, {lu.Nom}, compte {lu.Compte}, {lu.Statut}, {lu.Type}")} ; " +
                     $"SELECT : nom « {nom} », compte {compte}, {solde} premier solde à 0, transmission Infogreffe « {edi} » ; même abrégé refusé « {jumeau.Message} »";
        return relus.Mode == "serveur" && lu is { Nom: "CLIENT CREE PAR LA SONDE", Compte: "41142003", Statut: "Actif", Type: "En compte" } && lu.Id.ToString() == id
               && nom == "CLIENT CREE PAR LA SONDE" && compte == "41142003" && solde == "1" && edi == "1" && !jumeau.Fait
               && jumeau.Message == "Veuillez choisir un abrégé différent."
            ? new(true, true, $"Nouveau client fait (« {r.Message} ») : {preuve}")
            : new(true, false, $"Nouveau client rendu fait, mais relu faux : {preuve}");
    }
}
