using System.Globalization;
using System.Text.Json;
using RigV3.Contrats.EcransGeneres;
using RigV3.Contrats.EcransMain;

namespace RigV3Desktop.Pont;

/// <summary>
/// LES CLIENTS ET L'ENVOI D'UNE COMMANDE DE DOCUMENTS : le client facturé, le destinataire, les trois cases de l'envoi (« Autre destinataire »,
/// « Remise au guichet », « Non facturable ») et la fenêtre de choix du client (web/src/ecrans/commandesWeb/ChoixClient.tsx). La saisie au guichet des
/// Commandes web (NéoRIG : ClientRetenuNode, ChoixClientDialogue) et « Réquisitions » (RIG v2 : frmGestionImprimante.cs) partagent cet état et ses
/// gestes ; les lectures et les écritures sont celles des routes RoutesGuichetCommandesWeb (Serveur : GuichetCommandesWeb.cs).
/// Sorti d'EcranCommandesWebGuichet.cs, sans changement de règle, au lot 1 du plan-9ec7f16d (22/12/2026).
/// </summary>
internal sealed class ClientsEnvoi
{
    private ClientGuichetLu? Facture, Destinataire;
    private string ReferenceFacture = "", AttentionFacture = "", ReferenceDestinataire = "", AttentionDestinataire = "";
    private Fenetre? Choix;

    public bool DestinataireDifferent { get; private set; }
    public bool RemiseAuGuichet { get; set; }
    public bool NonFacturable { get; private set; }

    /// <summary>Le nom du client qui paie, null tant qu'aucun n'est retenu.</summary>
    public string? NomFacture => Facture?.Nom;

    /// <summary>La fenêtre de choix ouverte : pour quel rôle, ce qu'elle a lu, ce qui y est saisi.</summary>
    private sealed class Fenetre(string role)
    {
        public string Role { get; } = role;
        public PropositionsGuichetLues? Propositions;
        public string? MotifPropositions;
        public string Recherche = "";
        public ClientGuichetLu[] Trouves = [];
        public string? MessageRecherche;
        public int? Selection;
        public string? Erreur;
        public readonly Dictionary<string, string> Nouveau = new(StringComparer.Ordinal);
    }

    /// <summary>Les champs du nouveau client divers, dans l'ordre de la fenêtre.</summary>
    private static readonly string[] ChampsNouveau =
    [
        RoutesGuichetCommandesWeb.ChampCivilite, RoutesGuichetCommandesWeb.ChampNom, RoutesGuichetCommandesWeb.ChampPrenom,
        RoutesGuichetCommandesWeb.ChampVoie, RoutesGuichetCommandesWeb.ChampComplement, RoutesGuichetCommandesWeb.ChampCodePostal,
        RoutesGuichetCommandesWeb.ChampVille,
    ];

    public void Fermer() => Choix = null;

    /// <summary>Ce que le serveur reçoit.</summary>
    public ClientsGuichet Envoyes => new(
        Facture is { } f ? new ClientChoisiGuichet(f.Id, ReferenceFacture, AttentionFacture) : null,
        Destinataire is { } d ? new ClientChoisiGuichet(d.Id, ReferenceDestinataire, AttentionDestinataire) : null,
        DestinataireDifferent, NonFacturable, RemiseAuGuichet);

    /// <summary>Les gestes qui ne passent pas par le serveur ; faux pour tout autre geste.</summary>
    public bool Agir(string geste, JsonElement valeur)
    {
        switch (geste)
        {
            case "GuichetCase":
                var coche = valeur.TryGetProperty("coche", out var p) && p.ValueKind == JsonValueKind.True;
                switch (Texte(valeur, "cle"))
                {
                    case nameof(DestinataireDifferent): DestinataireDifferent = coche; break;
                    case nameof(RemiseAuGuichet): RemiseAuGuichet = coche; break;
                    case nameof(NonFacturable): NonFacturable = coche; break;
                    default: throw new ArgumentException($"Case inconnue de la saisie au guichet : « {Texte(valeur, "cle")} ».");
                }
                return true;
            case "GuichetTexte":
                var texte = Texte(valeur, "valeur");
                switch (Texte(valeur, "champ"))
                {
                    case nameof(ReferenceFacture): ReferenceFacture = texte; break;
                    case nameof(AttentionFacture): AttentionFacture = texte; break;
                    case nameof(ReferenceDestinataire): ReferenceDestinataire = texte; break;
                    case nameof(AttentionDestinataire): AttentionDestinataire = texte; break;
                    case "Recherche" when Choix is not null: Choix.Recherche = texte; break;
                    case var champ when Choix is not null && ChampsNouveau.Contains(champ): Choix.Nouveau[champ] = texte; break;
                    default: throw new ArgumentException($"Champ inconnu de la saisie au guichet : « {Texte(valeur, "champ")} ».");
                }
                return true;
            case "FermerChoixClient":
                Fermer();
                return true;
            case "SelectionnerClient" when Choix is not null:
                Choix.Selection = valeur.GetInt32();
                return true;
            case "RetenirClientSelectionne" when Choix is not null:
                // Le double-clic sur une ligne la retient d'un geste (ChoixClientDialogue : double-clic = retenir).
                if (valeur.ValueKind == JsonValueKind.Number) Choix.Selection = valeur.GetInt32();
                if (Choix.Trouves.FirstOrDefault(t => t.Id == Choix.Selection) is { } choisi) Retenir(choisi);
                return true;
            default:
                return false;
        }
    }

    private void Retenir(ClientGuichetLu client)
    {
        if (Choix!.Role == "Destinataire") Destinataire = client;
        else Facture = client;
        Fermer();
    }

    /// <summary>Les gestes de la fenêtre qui passent par le serveur, pour le dossier RCS de la commande ; <c>Retenu</c> : le message d'un client
    /// repris ou créé.</summary>
    public async Task<(bool Joue, string? Retenu)> AgirAsync(ClientServeur serveur, string greffe, string geste, JsonElement valeur, int? dossier)
    {
        switch (geste)
        {
            case "OuvrirChoixClient":
                Choix = new Fenetre(Texte(valeur) == "Destinataire" ? "Destinataire" : "Facture");
                await ProposerAsync(serveur, greffe, dossier);
                return (true, null);
            case "ChercherClient" when Choix is not null:
                var lu = await LectureEcransMain.LireAsync(serveur, greffe, "les clients", (s, g) => s.LireAsync<ClientsGuichetLus>(
                    RoutesEcransMain.Pour(RoutesGuichetCommandesWeb.Clients, g) + "?texte=" + Uri.EscapeDataString(Choix.Recherche.Trim())));
                Choix.Trouves = lu.Valeur?.Lignes ?? [];
                Choix.MessageRecherche = lu.Valeur is { } v ? v.Message : $"Les clients n'ont pas pu être lus dans la base du greffe : {lu.Message}";
                Choix.Selection = null;
                return (true, null);
            case "RetenirInteresse" or "RetenirDirigeant" when Choix is not null:
                return (true, await RetenirAsync(serveur, greffe, new Dictionary<string, string>
                {
                    [RoutesGuichetCommandesWeb.ChampMode] = geste == "RetenirInteresse" ? "Interesse" : "Dirigeant",
                    [RoutesGuichetCommandesWeb.ChampDossier] = dossier?.ToString(CultureInfo.InvariantCulture) ?? "",
                }));
            case "CreerClient" when Choix is not null:
                var valeurs = ChampsNouveau.ToDictionary(ch => ch, ch => Choix.Nouveau.GetValueOrDefault(ch, ""));
                valeurs[RoutesGuichetCommandesWeb.ChampMode] = "Nouveau";
                return (true, await RetenirAsync(serveur, greffe, valeurs));
            default:
                return (false, null);
        }
    }

    /// <summary>L'intéressé et le dirigeant du dossier, et les civilités, lus pour la fenêtre de choix (ChoisirClientGuichetService.ProposerAsync).</summary>
    private async Task ProposerAsync(ClientServeur serveur, string greffe, int? dossier)
    {
        var lu = await LectureEcransMain.LireAsync(serveur, greffe, "les personnes de la commande", (s, g) => s.LireAsync<PropositionsGuichetLues>(
            RoutesEcransMain.Pour(RoutesGuichetCommandesWeb.Propositions, g) + (dossier is { } d ? "?dossier=" + d.ToString(CultureInfo.InvariantCulture) : "")));
        Choix!.Propositions = lu.Valeur;
        Choix.MotifPropositions = lu.Valeur is null ? $"Les personnes de la commande n'ont pas pu être lues : {lu.Message}" : null;
    }

    /// <summary>L'intéressé, le dirigeant ou le nouveau client retenu : le serveur le reprend ou le crée (client divers), puis il est relu
    /// par son abrégé et devient le client du rôle ; un refus reste dans la fenêtre, avec son message (NéoRIG : la fenêtre reste ouverte).</summary>
    private async Task<string?> RetenirAsync(ClientServeur serveur, string greffe, Dictionary<string, string> valeurs)
    {
        var r = await EcranGenere.EnvoyerGesteAsync(serveur, greffe, RoutesEcransMain.Pour(RoutesGuichetCommandesWeb.ChoisirClient, greffe),
            new GesteEcran(TypeGeste.Agir, [], valeurs) { Nom = "Retenir le client" });
        if (!r.Fait || r.Ids is not [var idTexte, var abrege, ..] || !int.TryParse(idTexte, NumberStyles.None, CultureInfo.InvariantCulture, out var id))
        {
            Choix!.Erreur = r.Message;
            return null;
        }
        var lu = await LectureEcransMain.LireAsync(serveur, greffe, "le client retenu", (s, g) => s.LireAsync<ClientsGuichetLus>(
            RoutesEcransMain.Pour(RoutesGuichetCommandesWeb.Clients, g) + "?texte=" + Uri.EscapeDataString(abrege)));
        Retenir(lu.Valeur?.Lignes.FirstOrDefault(l => l.Id == id)
                ?? new ClientGuichetLu(id, abrege, valeurs.GetValueOrDefault(RoutesGuichetCommandesWeb.ChampNom, abrege), null, false, false));
        return r.Message;
    }

    // ------------------------------------------------------------------------- garde a la fermeture du programme (plan-faba250a)

    private static readonly ClientsGardes RienDeChoisi = new(null, "", "", null, "", "", false, false, false);

    /// <summary>Les clients et l'envoi a garder ; null tant que l'agent n'y a rien mis.</summary>
    public ClientsGardes? Gardes
    {
        get
        {
            static ClientGarde? Client(ClientGuichetLu? c) => c is null ? null : new(c.Id, c.Abrege);
            var gardes = new ClientsGardes(Client(Facture), ReferenceFacture, AttentionFacture, Client(Destinataire), ReferenceDestinataire, AttentionDestinataire,
                                           DestinataireDifferent, RemiseAuGuichet, NonFacturable);
            return gardes == RienDeChoisi ? null : gardes;
        }
    }

    /// <summary>La fenetre de choix ouverte, si l'agent y a tape quelque chose.</summary>
    public FenetreClientGardee? FenetreGardee
        => Choix is { } o && (o.Recherche.Trim().Length > 0 || o.Nouveau.Values.Any(v => v.Trim().Length > 0)) ? new(o.Role, o.Recherche, new(o.Nouveau)) : null;

    /// <summary>Repose les clients gardes. Chacun est RELU par son abrege et reconnu a son identifiant ; introuvable, il est dit (<paramref name="avis"/>).</summary>
    public static async Task<ClientsEnvoi> ReprendreAsync(ClientServeur serveur, string greffe, ClientsGardes gardes, List<string> avis)
    {
        async Task<ClientGuichetLu?> Client(ClientGarde? garde)
        {
            if (garde is null) return null;
            var lu = await LectureEcransMain.LireAsync(serveur, greffe, "le client retenu", (s, g) => s.LireAsync<ClientsGuichetLus>(
                RoutesEcransMain.Pour(RoutesGuichetCommandesWeb.Clients, g) + "?texte=" + Uri.EscapeDataString(garde.Abrege)));
            if (lu.Valeur?.Lignes.FirstOrDefault(l => l.Id == garde.Id) is { } client) return client;
            avis.Add($"Le client {garde.Abrege} n'a pas été retrouvé : choisissez-le à nouveau.");
            return null;
        }
        return new ClientsEnvoi
        {
            Facture = await Client(gardes.Facture), ReferenceFacture = gardes.ReferenceFacture, AttentionFacture = gardes.AttentionFacture,
            Destinataire = await Client(gardes.Destinataire), ReferenceDestinataire = gardes.ReferenceDestinataire, AttentionDestinataire = gardes.AttentionDestinataire,
            DestinataireDifferent = gardes.DestinataireDifferent, RemiseAuGuichet = gardes.RemiseAuGuichet, NonFacturable = gardes.NonFacturable,
        };
    }

    /// <summary>Rouvre la fenetre de choix gardee, avec les personnes du dossier relues.</summary>
    public async Task RouvrirFenetreAsync(ClientServeur serveur, string greffe, FenetreClientGardee gardee, int? dossier)
    {
        Choix = new Fenetre(gardee.Role) { Recherche = gardee.Recherche };
        foreach (var (champ, valeur) in gardee.Nouveau) Choix.Nouveau[champ] = valeur;
        await ProposerAsync(serveur, greffe, dossier);
    }

    // ------------------------------------------------------------------------- la vue

    public ClientRetenuCw? VueFacture => Vue(Facture, ReferenceFacture, AttentionFacture);
    public ClientRetenuCw? VueDestinataire => Vue(Destinataire, ReferenceDestinataire, AttentionDestinataire);
    public ChoixClientCw? VueChoix => Choix is { } o ? Vue(o) : null;

    private static ClientRetenuCw? Vue(ClientGuichetLu? c, string reference, string attention)
        => c is null ? null : new ClientRetenuCw(c.Id, c.Nom, c.Abrege, c.Adresse, c.Toque, c.EnCompte, reference, attention);

    private static ChoixClientCw Vue(Fenetre o)
    {
        var p = o.Propositions;
        PersonneCw? Personne(PersonneGuichetLue? x) => x is null ? null : new PersonneCw(x.Nom, x.Adresse);
        return new ChoixClientCw(o.Role, o.Role == "Destinataire" ? "Client destinataire des documents" : "Client à facturer",
            Personne(p?.Interesse), Personne(p?.Dirigeant),
            o.MotifPropositions ?? (p?.Interesse is null ? "Retenez d'abord le dossier ou le non-inscrit de la commande : il sera proposé comme client." : null),
            p?.Interesse is not null && p.Dirigeant is null ? "Aucun dirigeant à proposer : non-inscrit, personne physique ou dossier sans dirigeant." : null,
            o.Recherche, [.. o.Trouves.Select(t => new ClientTrouveCw(t.Id, t.Nom, t.Abrege, t.EnCompte ? "Client en compte" : "Client divers", t.Adresse ?? "",
                                                                       t.Id == o.Selection))],
            o.MessageRecherche, [new OptionCw("PM", "Personne morale"), .. (p?.Civilites ?? []).Where(c => c.Valeur != "PM").Select(c => new OptionCw(c.Valeur, c.Libelle))],
            new NouveauClientCw(o.Nouveau.GetValueOrDefault(RoutesGuichetCommandesWeb.ChampCivilite, "PM"), o.Nouveau.GetValueOrDefault(RoutesGuichetCommandesWeb.ChampNom, ""),
                                o.Nouveau.GetValueOrDefault(RoutesGuichetCommandesWeb.ChampPrenom, ""), o.Nouveau.GetValueOrDefault(RoutesGuichetCommandesWeb.ChampVoie, ""),
                                o.Nouveau.GetValueOrDefault(RoutesGuichetCommandesWeb.ChampComplement, ""), o.Nouveau.GetValueOrDefault(RoutesGuichetCommandesWeb.ChampCodePostal, ""),
                                o.Nouveau.GetValueOrDefault(RoutesGuichetCommandesWeb.ChampVille, "")),
            o.Erreur);
    }

    private static string Texte(JsonElement v) => v.ValueKind == JsonValueKind.String ? v.GetString()! : v.ToString();
    private static string Texte(JsonElement v, string propriete) =>
        v.TryGetProperty(propriete, out var p) && p.ValueKind != JsonValueKind.Null ? Texte(p) : "";
}
