using System.Globalization;
using System.Text.Json;
using RigV3.Contrats.EcransGeneres;
using RigV3.Contrats.EcransMain;

namespace RigV3Desktop.Pont;

// ---------------------------------------------------------------- la vue de la saisie au guichet (web/src/ecrans/commandesWeb/ChoixClient.tsx)

/// <summary>Le client retenu (ClientRetenuNode de NéoRIG) : nom, abrégé, adresse par défaut, servi par toque ou boîte (sans frais postaux),
/// client en compte ou divers ; la référence et le « à l'attention de » propres à son rôle.</summary>
public sealed record ClientRetenuCw(int Id, string Nom, string Abrege, string? Adresse, bool Toque, bool EnCompte, string Reference, string Attention);

/// <summary>Un client trouvé dans la fenêtre de choix ; <c>Selectionne</c> : la ligne choisie.</summary>
public sealed record ClientTrouveCw(int Id, string Nom, string Abrege, string Type, string Adresse, bool Selectionne);

/// <summary>Une personne de la commande proposée comme client ; sans adresse, elle ne peut pas être retenue.</summary>
public sealed record PersonneCw(string Nom, string? Adresse);

/// <summary>La saisie du nouveau client divers.</summary>
public sealed record NouveauClientCw(string Civilite, string Nom, string Prenom, string Voie, string Complement, string CodePostal, string Ville);

/// <summary>
/// La fenêtre de choix du client (ChoixClientDialogue de NéoRIG) : pour le facturé ou le destinataire, les personnes de la commande
/// (<c>SansPersonne</c> : pourquoi il n'y en a pas), la recherche d'un client existant, le nouveau client divers, le message d'un refus.
/// </summary>
public sealed record ChoixClientCw(string Role, string Titre, PersonneCw? Interesse, PersonneCw? Dirigeant, string? SansPersonne, string? SansDirigeant,
                                   string Recherche, ClientTrouveCw[] Trouves, string? MessageRecherche, OptionCw[] Civilites, NouveauClientCw Nouveau,
                                   string? Erreur);

/// <summary>Une commande de la saisie (« Commandes en cours ») : son dossier, ses produits, celle qui est affichée.</summary>
public sealed record CommandeSaisieCw(int Id, string Dossier, string Produits, bool Affichee);

/// <summary>
/// La carte « Client et envoi » d'une commande au guichet lue en base (lot 3 du plan « Commandes web : parité complète avec NéoRIG à
/// jour ») : le type de la commande, les commandes de la saisie, le client facturé et le destinataire, les trois cases de l'envoi, le libellé
/// de Valider (« Valider la commande », « Valider les N commandes ») et la fenêtre de choix ouverte.
/// </summary>
public sealed record GuichetCw(string Famille, OptionCw[] Familles, CommandeSaisieCw[] Commandes, ClientRetenuCw? Facture, ClientRetenuCw? Destinataire,
                               bool DestinataireDifferent, bool RemiseAuGuichet, bool NonFacturable, string Valider, ChoixClientCw? Choix,
                               string? Annulation);

/// <summary>
/// LA SAISIE AU GUICHET BRANCHÉE À LA BASE (lot 3 du plan « Commandes web : parité complète avec NéoRIG à jour », 03/12/2026), comme
/// l'écran de NéoRIG à jour (CommandesWebViewModel.cs, ClientRetenuNode.cs, ChoixClientDialogue.cs) :
///   - « Nouvelle commande » crée la commande au guichet « à saisir » et sa demande REQUI (serveur : GuichetCommandesWeb.CreerAsync) ;
///     « Ajouter une commande » en crée une autre sous la même référence et la même REQUI (« Valider cmd. » du REQUI, PR 1548 et 1951) ;
///     « Annuler la commande » demande confirmation puis supprime TOUTE la saisie, les autres commandes d'abord (AnnulerAsync) ; « Retirer »
///     ne supprime qu'une commande d'une saisie qui en compte plusieurs (RetirerAsync). Chaque commande porte UN dossier, retenu dans la recherche
///     (la recherche par éléments : EcranCommandesWeb.RechercherAsync), et ses produits (types, certificats) ; ils restent en mémoire, par
///     commande, jusqu'à la validation, comme le panier de NéoRIG (DossierDeSaisie) ;
///   - la carte « Client et envoi » : le client facturé et, « Autre destinataire » cochée, le destinataire, chacun choisi dans la fenêtre
///     de choix (l'intéressé, le dirigeant, un client existant, un nouveau client divers, écrits dès qu'ils sont retenus comme en V2) ;
///     « Remise au guichet », « Non facturable » ;
///   - « Valider » valide toute la saisie d'un seul geste (GuichetCommandesWeb.ValiderAsync : commandes, REQUI, une LPLURI par dossier,
///     clients, facture) ; un refus du serveur garde tout à l'écran ; validée, la liste est relue et le panneau se ferme.
/// La V3 n'a pas d'« Enregistrer la saisie » en base : NéoRIG à jour non plus (la validation écrit les informations saisies).
/// </summary>
public sealed partial class SessionCommandesWeb
{
    /// <summary>Les clients et l'envoi d'une saisie (SaisieClientsCommandeManuelle), par référence MAN.</summary>
    private sealed class ClientsSaisie
    {
        public ClientGuichetLu? Facture, Destinataire;
        public string ReferenceFacture = "", AttentionFacture = "", ReferenceDestinataire = "", AttentionDestinataire = "";
        public bool DestinataireDifferent, RemiseAuGuichet, NonFacturable;
    }

    /// <summary>La fenêtre de choix ouverte : pour quel rôle, ce qu'elle a lu, ce qui y est saisi.</summary>
    private sealed class ChoixClientOuvert(string role)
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

    private readonly Dictionary<string, ClientsSaisie> SaisiesGuichet = new(StringComparer.Ordinal);
    private readonly Dictionary<int, ChoixCommande> ChoixGuichet = [];
    private readonly Dictionary<int, string> CiblesGuichet = [];
    private int? GuichetAffiche;
    private ChoixClientOuvert? ChoixClient;

    /// <summary>Les champs du nouveau client divers, dans l'ordre de la fenêtre.</summary>
    private static readonly string[] ChampsNouveau =
    [
        RoutesGuichetCommandesWeb.ChampCivilite, RoutesGuichetCommandesWeb.ChampNom, RoutesGuichetCommandesWeb.ChampPrenom,
        RoutesGuichetCommandesWeb.ChampVoie, RoutesGuichetCommandesWeb.ChampComplement, RoutesGuichetCommandesWeb.ChampCodePostal,
        RoutesGuichetCommandesWeb.ChampVille,
    ];

    /// <summary>La commande dont « Annuler la commande » attend la confirmation (AnnulerSaisie_Question), null sinon.</summary>
    private int? AnnulationDemandee;

    /// <summary>Une commande au guichet pas encore traitée, lue en base : elle a sa carte « Client et envoi ».</summary>
    private bool EstGuichet(CommandeRecue c) => EnBase && c.Origine == OrigineCommande.Guichet && !c.EstTraitee;

    /// <summary>Les commandes de la saisie de <paramref name="c"/> : même référence MAN, pas encore traitées.</summary>
    private List<CommandeRecue> SaisieDe(CommandeRecue c)
        => [.. Toutes.Where(x => x.Origine == OrigineCommande.Guichet && !x.EstTraitee && x.Reference == c.Reference).OrderBy(x => x.Id)];

    private ClientsSaisie Clients(CommandeRecue c)
    {
        if (!SaisiesGuichet.TryGetValue(c.Reference, out var clients)) SaisiesGuichet[c.Reference] = clients = new ClientsSaisie();
        return clients;
    }

    /// <summary>Les gestes de la carte qui ne passent pas par le serveur ; faux pour tout autre geste.</summary>
    private bool AgirGuichet(string geste, JsonElement valeur)
    {
        if (!EnBase || Selection is not { } c || !EstGuichet(c)) return false;
        var clients = Clients(c);
        switch (geste)
        {
            case "GuichetCase":
                var coche = Coche(valeur);
                switch (Texte(valeur, "cle"))
                {
                    case nameof(ClientsSaisie.DestinataireDifferent): clients.DestinataireDifferent = coche; break;
                    case nameof(ClientsSaisie.RemiseAuGuichet): clients.RemiseAuGuichet = coche; break;
                    case nameof(ClientsSaisie.NonFacturable): clients.NonFacturable = coche; break;
                    default: throw new ArgumentException($"Case inconnue de la saisie au guichet : « {Texte(valeur, "cle")} ».");
                }
                return true;
            case "GuichetTexte":
                var texte = Texte(valeur, "valeur");
                switch (Texte(valeur, "champ"))
                {
                    case nameof(ClientsSaisie.ReferenceFacture): clients.ReferenceFacture = texte; break;
                    case nameof(ClientsSaisie.AttentionFacture): clients.AttentionFacture = texte; break;
                    case nameof(ClientsSaisie.ReferenceDestinataire): clients.ReferenceDestinataire = texte; break;
                    case nameof(ClientsSaisie.AttentionDestinataire): clients.AttentionDestinataire = texte; break;
                    case "Recherche" when ChoixClient is not null: ChoixClient.Recherche = texte; break;
                    case var champ when ChoixClient is not null && ChampsNouveau.Contains(champ): ChoixClient.Nouveau[champ] = texte; break;
                    default: throw new ArgumentException($"Champ inconnu de la saisie au guichet : « {Texte(valeur, "champ")} ».");
                }
                return true;
            case "FermerChoixClient":
                ChoixClient = null;
                return true;
            case "GarderSaisie":
                // « Garder la commande » (AnnulerSaisie_Garder) : rien n'est supprimé.
                AnnulationDemandee = null;
                return true;
            case "SelectionnerClient" when ChoixClient is not null:
                ChoixClient.Selection = valeur.GetInt32();
                return true;
            case "RetenirClientSelectionne" when ChoixClient is not null:
                // Le double-clic sur une ligne la retient d'un geste (ChoixClientDialogue : double-clic = retenir).
                if (valeur.ValueKind == JsonValueKind.Number) ChoixClient.Selection = valeur.GetInt32();
                if (ChoixClient.Trouves.FirstOrDefault(t => t.Id == ChoixClient.Selection) is not { } choisi) return true;
                RetenirClient(clients, ChoixClient.Role, choisi);
                ChoixClient = null;
                return true;
            default:
                return false;
        }
    }

    private static void RetenirClient(ClientsSaisie clients, string role, ClientGuichetLu client)
    {
        if (role == "Destinataire") clients.Destinataire = client;
        else clients.Facture = client;
    }

    // ------------------------------------------------------------------------- les gestes qui passent par le serveur

    /// <summary>
    /// Un geste de la saisie au guichet joué par le serveur (créer, ajouter, annuler, valider ; lire et retenir un client) ; faux pour tout
    /// autre geste, qui suit son chemin. Rien n'est joué sans serveur : ces gestes n'existent qu'en base.
    /// </summary>
    internal async Task<bool> GuichetAsync(ClientServeur serveur, string greffe, string geste, JsonElement valeur)
    {
        if (!EnBase) return false;
        if (geste == "NouvelleCommande") { await CreerAsync(serveur, greffe, groupement: null, FamilleCommande.EtatEndettement); return true; }
        if (Selection is not { } c || !EstGuichet(c)) return false;
        switch (geste)
        {
            case "AjouterCommande": await CreerAsync(serveur, greffe, c.Reference, c.Famille); return true;
            // NéoRIG demande d'abord confirmation (CommandesWebViewModel.cs:1412-1417) : rien n'est envoyé avant « Annuler la commande ».
            case "AnnulerSaisie": AnnulationDemandee = c.Id; return true;
            case "ConfirmerAnnulerSaisie":
                if (AnnulationDemandee == c.Id) await AnnulerAsync(serveur, greffe, c);
                return true;
            case "RetirerCommande": await RetirerAsync(serveur, greffe, c, valeur.GetInt32()); return true;
            case "Decider" when valeur.ValueKind == JsonValueKind.String && valeur.GetString() == nameof(ActionCommande.Valider):
                await ValiderAsync(serveur, greffe, c);
                return true;
            case "OuvrirChoixClient":
                ChoixClient = new ChoixClientOuvert(Texte(valeur) == "Destinataire" ? "Destinataire" : "Facture");
                await ProposerAsync(serveur, greffe, c);
                return true;
            case "ChercherClient" when ChoixClient is not null:
                var lu = await LectureEcransMain.LireAsync(serveur, greffe, "les clients", (s, g) => s.LireAsync<ClientsGuichetLus>(
                    RoutesEcransMain.Pour(RoutesGuichetCommandesWeb.Clients, g) + "?texte=" + Uri.EscapeDataString(ChoixClient.Recherche.Trim())));
                ChoixClient.Trouves = lu.Valeur?.Lignes ?? [];
                ChoixClient.MessageRecherche = lu.Valeur is { } v ? v.Message : $"Les clients n'ont pas pu être lus dans la base du greffe : {lu.Message}";
                ChoixClient.Selection = null;
                return true;
            case "RetenirInteresse" or "RetenirDirigeant" when ChoixClient is not null:
                await RetenirAsync(serveur, greffe, c, new Dictionary<string, string>
                {
                    [RoutesGuichetCommandesWeb.ChampMode] = geste == "RetenirInteresse" ? "Interesse" : "Dirigeant",
                    [RoutesGuichetCommandesWeb.ChampDossier] = DossierDe(c)?.ToString(CultureInfo.InvariantCulture) ?? "",
                });
                return true;
            case "CreerClient" when ChoixClient is not null:
                var valeurs = ChampsNouveau.ToDictionary(ch => ch, ch => ChoixClient.Nouveau.GetValueOrDefault(ch, ""));
                valeurs[RoutesGuichetCommandesWeb.ChampMode] = "Nouveau";
                await RetenirAsync(serveur, greffe, c, valeurs);
                return true;
            default:
                return false;
        }
    }

    /// <summary>L'identifiant du dossier RCS retenu pour la commande (sa clé « D&lt;id&gt; »), null sinon.</summary>
    private int? DossierDe(CommandeRecue c)
        => Entite(c.CibleRetenue) is { NonInscrit: false } e ? IdEnBase(e) : null;

    /// <summary>Une commande au guichet rattachée à un non-inscrit (que le champ du dossier propose) : le serveur ne valide pas encore une
    /// saisie sur lui (GuichetCommandesWeb.cs) ; l'écran le dit, au lieu de réclamer un produit déjà coché.</summary>
    public const string GuichetSansNonInscrit = "RIG v3 ne valide pas encore une saisie au guichet sur un non-inscrit. Validez-la dans RIG v2.";

    private static string CodeFamille(FamilleCommande f) => f switch
    {
        FamilleCommande.Faillite => "5",
        FamilleCommande.EtatEndettementNonInscrit => "11",
        FamilleCommande.EtatEndettementRequisition => "12",
        FamilleCommande.NonOpposition => "13",
        _ => "2",
    };

    /// <summary>« Nouvelle commande » (sans groupement) ou « Ajouter une commande » (sous la référence de la saisie) : le serveur la crée,
    /// la liste est relue et la commande créée s'ouvre sous « Saisie manuelle ».</summary>
    private async Task CreerAsync(ClientServeur serveur, string greffe, string? groupement, FamilleCommande famille)
    {
        var valeurs = new Dictionary<string, string> { [RoutesGuichetCommandesWeb.ChampFamille] = CodeFamille(famille) };
        if (groupement is not null) valeurs[RoutesGuichetCommandesWeb.ChampGroupement] = groupement;
        var r = await EcranGenere.EnvoyerGesteAsync(serveur, greffe, RoutesEcransMain.Pour(RoutesGuichetCommandesWeb.Creer, greffe),
            new GesteEcran(TypeGeste.Creer, [], valeurs) { Nom = groupement is null ? "Nouvelle commande" : "Ajouter une commande" });
        if (!r.Fait)
        {
            Message = (r.Message, "avertissement");
            return;
        }
        GarderGuichet();
        int? creeeId = int.TryParse(r.Ids.FirstOrDefault(), NumberStyles.None, CultureInfo.InvariantCulture, out var id) ? id : null;
        // Relue avec la commande creee : elle n'est pas dans le tableau montre (« Commandes manuelles » le sera ensuite, relu a son tour).
        if (!await RelireAsync(serveur, greffe, r.Message, creeeId)) return;
        if (creeeId is not null && Toutes.FirstOrDefault(x => x.Id == creeeId) is { } creee)
        {
            PoserOnglet(TableauCommandes.Manuelles);
            Rafraichir();
            Choisir(creee);
        }
        Message = (r.Message, "info");
    }

    // fix-ok: objection du contrôle final du lot 3 (03/12/2026), mesurée : « Annuler la commande » agissait au premier clic et ne supprimait
    // que la commande affichée (ancien AnnulerAsync), les autres restaient « à saisir » avec leur REQUI ouverte ; NéoRIG confirme puis
    // supprime toute la saisie (CommandesWebViewModel.cs:1410-1423). Banc : BaseGuichet.cs, section 9 (confirmation, Garder, Retirer).
    /// <summary>
    /// « Annuler la commande », confirmée (AnnulerSaisieManuelleAsync, CommandesWebViewModel.cs:1410-1466) : TOUTE la saisie est supprimée par
    /// le serveur -- les autres commandes d'abord, puis l'affichée, car la REQUI ne s'abandonne qu'avec la dernière commande qui la porte
    /// (:1420-1421, AbandonnerCommandesCreeesAsync :1915-1923). Une autre commande qui ne part pas est dite sans arrêter l'annulation
    /// (AbandonnerCommandeAsync :1926-1933) ; la liste est relue, « Commande {0} annulée. » (SaisieManuelle_Annulee).
    /// </summary>
    private async Task AnnulerAsync(ClientServeur serveur, string greffe, CommandeRecue c)
    {
        AnnulationDemandee = null;
        GarderGuichet();
        string? echecAutre = null;
        var supprimees = 0;
        foreach (var autre in SaisieDe(c).Where(x => x.Id != c.Id))
        {
            var ra = await SupprimerAsync(serveur, greffe, autre.Id);
            if (!ra.Fait) { echecAutre ??= ra.Message; continue; }
            Oublier(autre.Id);
            supprimees++;
        }
        var r = await SupprimerAsync(serveur, greffe, c.Id);
        if (r.Fait)
        {
            Oublier(c.Id);
            SaisiesGuichet.Remove(c.Reference);
            Selection = null;
            ChoixClient = null;
        }
        var message = echecAutre is null ? r.Message : $"{r.Message} {echecAutre}";
        if (!r.Fait && supprimees == 0)
        {
            Message = (message, "avertissement");
            return;
        }
        if (await RelireAsync(serveur, greffe, message)) Message = (message, r.Fait && echecAutre is null ? "succes" : "avertissement");
    }

    /// <summary>
    /// « Retirer » une commande de la saisie (RetirerDossierAsync, CommandesWebViewModel.cs:1581-1602 ; Dossier_ListeAide : « Suppr la
    /// retire ») : le serveur la supprime, la saisie garde les autres et leur REQUI ; retirée l'affichée, la suivante de la liste s'ouvre.
    /// Rien n'est dit d'un retrait réussi, comme NéoRIG ; un refus l'est. Une saisie d'une seule commande ne se retire pas : elle s'annule.
    /// </summary>
    private async Task RetirerAsync(ClientServeur serveur, string greffe, CommandeRecue affichee, int id)
    {
        var saisie = SaisieDe(affichee);
        var rang = saisie.FindIndex(x => x.Id == id);
        if (rang < 0 || saisie.Count < 2) return;
        GarderGuichet();
        var r = await SupprimerAsync(serveur, greffe, id);
        if (!r.Fait)
        {
            Message = (r.Message, "avertissement");
            return;
        }
        Oublier(id);
        var restantes = saisie.Where(x => x.Id != id).ToList();
        var ouvrir = id == affichee.Id ? restantes[Math.Min(rang, restantes.Count - 1)].Id : affichee.Id;
        if (!await RelireAsync(serveur, greffe, r.Message, ouvrir)) return;
        if (Selection?.Id != ouvrir && Toutes.FirstOrDefault(x => x.Id == ouvrir) is { } suivante) Choisir(suivante);
        Message = null;
    }

    /// <summary>Une commande au guichet supprimée par le serveur (GuichetCommandesWeb.AnnulerAsync : refusée si elle est traitée).</summary>
    private static Task<ResultatGeste> SupprimerAsync(ClientServeur serveur, string greffe, int id)
        => EcranGenere.EnvoyerGesteAsync(serveur, greffe, RoutesEcransMain.Pour(RoutesGuichetCommandesWeb.Annuler, greffe),
            new GesteEcran(TypeGeste.Supprimer, [id.ToString(CultureInfo.InvariantCulture)], new Dictionary<string, string>()) { Nom = "Annuler la commande" });

    /// <summary>Oublie le dossier et les produits gardés en mémoire d'une commande supprimée.</summary>
    private void Oublier(int id)
    {
        ChoixGuichet.Remove(id);
        CiblesGuichet.Remove(id);
        FamillesGuichet.Remove(id);
        OublierPreparation(id);
    }

    /// <summary>
    /// « Valider » une commande au guichet : toute sa saisie part au serveur (CommandesWebViewModel.ValiderSaisieAsync) -- chaque commande
    /// avec son dossier et ses produits, les clients, le requérant (le client facturé). Une commande de la saisie qui ne peut pas partir est
    /// dite (Dossier_Refuse) et s'ouvre, rien n'est envoyé. Validée : la liste relue, le panneau fermé, le message du serveur.
    /// </summary>
    private async Task ValiderAsync(ClientServeur serveur, string greffe, CommandeRecue affichee)
    {
        GarderGuichet();
        var dossiers = new List<DossierGuichet>();
        foreach (var c in SaisieDe(affichee))
        {
            var choix = c.Id == affichee.Id ? ChoixEnCours : ChoixGuichet.GetValueOrDefault(c.Id) ?? ChoixInitial();
            if (c.Id != affichee.Id && CiblesGuichet.TryGetValue(c.Id, out var cle)) c.CibleRetenue = cle;
            // Dossier_Refuse (CommandesWebViewModel.cs:1712-1719) : la marche qui manque, sinon Dossier_CocherProduits ; la commande s'ouvre.
            var manque = Marches(c, choix, DocumentsEnCours(c, choix)).Select(m => m.Manque).FirstOrDefault(m => m is not null);
            var (dossier, cible) = (DossierDe(c), Entite(c.CibleRetenue));
            if (manque is not null || dossier is null || cible is null)
            {
                var libelle = LibelleDossier(c);
                if (c.Id != affichee.Id) ChoisirSurSaTuile(c);
                Message = ($"Le dossier « {libelle} » ne peut pas partir : {manque ?? (cible is { NonInscrit: true } ? GuichetSansNonInscrit : "cochez au moins un produit (types d'inscription, CNO ou certificats).")}",
                           "avertissement");
                return;
            }
            dossiers.Add(Dossier(c, choix, cible, dossier.Value));
        }
        var clients = Clients(affichee);
        var envoyes = new ClientsGuichet(
            clients.Facture is { } f ? new ClientChoisiGuichet(f.Id, clients.ReferenceFacture, clients.AttentionFacture) : null,
            clients.Destinataire is { } d ? new ClientChoisiGuichet(d.Id, clients.ReferenceDestinataire, clients.AttentionDestinataire) : null,
            clients.DestinataireDifferent, clients.NonFacturable, clients.RemiseAuGuichet);
        // « Le requérant est le client qui paie » (DetailCommandeWebNode.cs:1401-1403) : sans client facturé, celui déjà sur la commande.
        var requerant = clients.Facture?.Nom ?? affichee.Requerant ?? "";
        var json = new JsonSerializerOptions(JsonSerializerDefaults.Web);
        var r = await EcranGenere.EnvoyerGesteAsync(serveur, greffe, RoutesEcransMain.Pour(RoutesGuichetCommandesWeb.Valider, greffe),
            new GesteEcran(TypeGeste.Decider, [affichee.Id.ToString(CultureInfo.InvariantCulture)], new Dictionary<string, string>
            {
                [RoutesGuichetCommandesWeb.ChampDossiers] = JsonSerializer.Serialize(dossiers, json),
                [RoutesGuichetCommandesWeb.ChampClients] = JsonSerializer.Serialize(envoyes, json),
                [RoutesGuichetCommandesWeb.ChampRequerant] = requerant,
            }) { Nom = "Valider" });
        if (!r.Fait)
        {
            // Rien n'est écrit : la saisie reste à l'écran, à corriger puis à valider de nouveau.
            Message = (r.Message, "avertissement");
            return;
        }
        foreach (var c in SaisieDe(affichee))
        {
            Oublier(c.Id);
        }
        SaisiesGuichet.Remove(affichee.Reference);
        Selection = null;
        ChoixClient = null;
        GuichetAffiche = null;
        if (await RelireAsync(serveur, greffe, r.Message)) Message = (r.Message, r.Avertissement ? "avertissement" : "succes");
    }

    /// <summary>Le dossier d'une commande de la saisie, tel que le serveur le valide (DossierSaisi de NéoRIG) : les codes RIG des types cochés
    /// (CasesTypeInscription, Metier/EscalierCommande.cs : CodesRigDes), la quantité, chaque certificat (zéro quand il est bloqué sur le dossier).</summary>
    private DossierGuichet Dossier(CommandeRecue c, ChoixCommande choix, EntiteRapprochee cible, int dossier)
    {
        var types = TraitementCommandes.Groupe(c.Famille) == FamilleCommande.EtatEndettement
            ? EscalierCommande.CodesRigDes(choix.TypesCoches)
            : [];
        var certificats = TraitementCommandes.Groupe(c.Famille) == FamilleCommande.Faillite
            ? choix.Certificats.ToDictionary(kv => kv.Key.ToString(), kv => TraitementCommandes.MotifBlocage(kv.Key, cible) is not null ? 0 : kv.Value)
            : [];
        return new DossierGuichet(c.Id, dossier, cible.Designation, TraitementCommandes.Chiffres(cible.Siren), int.Parse(CodeFamille(c.Famille), CultureInfo.InvariantCulture),
                                  types, choix.QuantiteInscriptions, certificats);
    }

    /// <summary>L'intéressé et le dirigeant du dossier retenu, et les civilités, lus pour la fenêtre de choix (ChoisirClientGuichetService.ProposerAsync).</summary>
    private async Task ProposerAsync(ClientServeur serveur, string greffe, CommandeRecue c)
    {
        var dossier = DossierDe(c);
        var lu = await LectureEcransMain.LireAsync(serveur, greffe, "les personnes de la commande", (s, g) => s.LireAsync<PropositionsGuichetLues>(
            RoutesEcransMain.Pour(RoutesGuichetCommandesWeb.Propositions, g) + (dossier is { } d ? "?dossier=" + d.ToString(CultureInfo.InvariantCulture) : "")));
        ChoixClient!.Propositions = lu.Valeur;
        ChoixClient.MotifPropositions = lu.Valeur is null ? $"Les personnes de la commande n'ont pas pu être lues : {lu.Message}" : null;
    }

    /// <summary>L'intéressé, le dirigeant ou le nouveau client retenu : le serveur le reprend ou le crée (client divers), puis il est relu
    /// par son abrégé et devient le client du rôle ; un refus reste dans la fenêtre, avec son message (NéoRIG : la fenêtre reste ouverte).</summary>
    private async Task RetenirAsync(ClientServeur serveur, string greffe, CommandeRecue c, Dictionary<string, string> valeurs)
    {
        var r = await EcranGenere.EnvoyerGesteAsync(serveur, greffe, RoutesEcransMain.Pour(RoutesGuichetCommandesWeb.ChoisirClient, greffe),
            new GesteEcran(TypeGeste.Agir, [], valeurs) { Nom = "Retenir le client" });
        if (!r.Fait || r.Ids is not [var idTexte, var abrege, ..] || !int.TryParse(idTexte, NumberStyles.None, CultureInfo.InvariantCulture, out var id))
        {
            ChoixClient!.Erreur = r.Message;
            return;
        }
        var lu = await LectureEcransMain.LireAsync(serveur, greffe, "le client retenu", (s, g) => s.LireAsync<ClientsGuichetLus>(
            RoutesEcransMain.Pour(RoutesGuichetCommandesWeb.Clients, g) + "?texte=" + Uri.EscapeDataString(abrege)));
        var client = lu.Valeur?.Lignes.FirstOrDefault(l => l.Id == id) ?? new ClientGuichetLu(id, abrege, valeurs.GetValueOrDefault(RoutesGuichetCommandesWeb.ChampNom, abrege), null, false, false);
        RetenirClient(Clients(c), ChoixClient!.Role, client);
        ChoixClient = null;
        Message = (r.Message, "succes");
    }

    /// <summary>La liste relue de la base après un geste écrit, avec la commande ouverte ou <paramref name="ouvrir"/> même hors du tableau
    /// montré ; faux (et le message le dit) si elle n'a pas pu l'être.</summary>
    private async Task<bool> RelireAsync(ClientServeur serveur, string greffe, string fait, int? ouvrir = null)
    {
        var relu = await EcranCommandesWeb.LireAsync(serveur, greffe, Recherche(ouvrir));
        if (relu.Valeur is not { } v)
        {
            Message = ($"{fait} La liste n'a pas pu être relue : {relu.Message}", "avertissement");
            return false;
        }
        var ouverte = Selection?.Id;
        Charger(v);
        Selection = ouverte is { } id ? Toutes.FirstOrDefault(x => x.Id == id) : null;
        return true;
    }

    // ------------------------------------------------------------------------- les produits de chaque commande, en mémoire

    /// <summary>Le choix d'une commande au guichet qu'on ouvre la première fois : rien de coché, comme les dossiers suivants du REQUI
    /// (« les suivants partent de cases vides », commandes-web-guichet-ecarts-requi-v2.md:121).</summary>
    private static ChoixCommande ChoixInitial()
        => new(new HashSet<string>(StringComparer.Ordinal), 1, new HashSet<SousTypeCno>(), 1, false,
               new Dictionary<CertificatFaillite, int> { [CertificatFaillite.NonFaillite] = 0, [CertificatFaillite.NonRcs] = 0, [CertificatFaillite.NonRsac] = 0 },
               false);

    /// <summary>Ce qu'une commande montrera à l'ouverture (l'avancement « 2/3 » de la liste) : au guichet, ses produits gardés ou des cases
    /// vides ; sinon les types reçus pré-cochés (ChoixCommande.ParDefaut).</summary>
    private ChoixCommande ChoixAOuvrir(CommandeRecue c)
        => EstGuichet(c) ? ChoixGuichet.GetValueOrDefault(c.Id) ?? ChoixInitial() : ChoixCommande.ParDefaut(c);

    private void PoserChoix(ChoixCommande choix)
    {
        TypesCoches.Clear();
        TypesCoches.UnionWith(choix.TypesCoches);
        QuantiteInscriptions = choix.QuantiteInscriptions;
        SousTypes.Clear();
        SousTypes.UnionWith(choix.SousTypes);
        QuantiteCno = choix.QuantiteCno;
        CertificatDOpposition = choix.CertificatDOpposition;
        Certificats.Clear();
        foreach (var (cert, quantite) in choix.Certificats) Certificats[cert] = quantite;
        CertificatDeFaillite = choix.CertificatDeFaillite;
    }

    /// <summary>Garde le choix et le dossier de la commande au guichet affichée (avant un geste qui relit la liste).</summary>
    private void GarderGuichet()
    {
        if (Selection is not { } c || !EstGuichet(c) || GuichetAffiche != c.Id) return;
        ChoixGuichet[c.Id] = new ChoixCommande(new HashSet<string>(TypesCoches, StringComparer.Ordinal), QuantiteInscriptions, new HashSet<SousTypeCno>(SousTypes),
                                               QuantiteCno, CertificatDOpposition, new Dictionary<CertificatFaillite, int>(Certificats), CertificatDeFaillite);
        if (c.CibleRetenue is { Length: > 0 } cle) CiblesGuichet[c.Id] = cle;
    }

    /// <summary>
    /// Après chaque geste (EcranCommandesWeb.AgirAsync) : une commande au guichet qu'on vient d'ouvrir retrouve son dossier et ses produits
    /// (ou part de cases vides la première fois) ; celle qui reste ouverte garde ce que l'agent vient de faire.
    /// </summary>
    internal void SuivreGuichet()
    {
        // Une autre commande ouverte : la question « Annuler la commande » ne la vise pas, elle se referme.
        if (AnnulationDemandee != Selection?.Id) AnnulationDemandee = null;
        if (Selection is not { } c || !EstGuichet(c))
        {
            if (Selection is null) ChoixClient = null;
            GuichetAffiche = null;
            return;
        }
        if (GuichetAffiche != c.Id)
        {
            if (CiblesGuichet.TryGetValue(c.Id, out var cle)) c.CibleRetenue = cle;
            PoserChoix(ChoixGuichet.GetValueOrDefault(c.Id) ?? ChoixInitial());
            if (ChoixClient is not null && GuichetAffiche is not null) ChoixClient = null;
            GuichetAffiche = c.Id;
        }
        GarderGuichet();
    }

    // ------------------------------------------------------------------------- la vue

    private string LibelleDossier(CommandeRecue c)
        => Entite(c.CibleRetenue ?? CiblesGuichet.GetValueOrDefault(c.Id)) is { } e ? $"{e.Designation} · {TraitementCommandes.FormaterSiren(e.Siren)}"
           : $"{c.Reference} (commande n° {c.Id.ToString(CultureInfo.InvariantCulture)}) : aucun dossier";

    /// <summary>Saisie_ProduitTypes de NéoRIG : ce que la commande commande, en une ligne.</summary>
    private string Produits(CommandeRecue c)
    {
        var choix = c.Id == Selection?.Id ? ChoixEnCours : ChoixGuichet.GetValueOrDefault(c.Id) ?? ChoixInitial();
        return TraitementCommandes.Groupe(c.Famille) switch
        {
            FamilleCommande.Faillite => ResumeCertificats(choix) is { Length: > 0 } r ? r : "aucun certificat",
            FamilleCommande.NonOpposition => ResumeNonOpposition(choix),
            _ => TypesCochesCommandes(c, choix) == 0 ? "aucun type coché"
                 : TousTypesCoches(TraitementCommandes.CasesCommandees(c)) && c.Id == Selection?.Id ? $"État d'endettement : état complet · Qté {choix.QuantiteInscriptions}"
                 : $"État d'endettement : {ResumeTypes(c, choix)}",
        };
    }

    private static ClientRetenuCw? VueClient(ClientGuichetLu? c, string reference, string attention)
        => c is null ? null : new ClientRetenuCw(c.Id, c.Nom, c.Abrege, c.Adresse, c.Toque, c.EnCompte, reference, attention);

    /// <summary>La carte « Client et envoi » de la commande au guichet ouverte ; null pour toute autre commande.</summary>
    internal GuichetCw? VueGuichet(CommandeRecue c)
    {
        if (!EstGuichet(c)) return null;
        var clients = Clients(c);
        var saisie = SaisieDe(c);
        var choix = ChoixClient is { } o ? VueChoix(o) : null;
        return new GuichetCw(c.Famille.ToString(), Familles(),
            [.. saisie.Select(x => new CommandeSaisieCw(x.Id, LibelleDossier(x), Produits(x), x.Id == c.Id))],
            VueClient(clients.Facture, clients.ReferenceFacture, clients.AttentionFacture),
            VueClient(clients.Destinataire, clients.ReferenceDestinataire, clients.AttentionDestinataire),
            clients.DestinataireDifferent, clients.RemiseAuGuichet, clients.NonFacturable,
            saisie.Count <= 1 ? "Valider la commande" : $"Valider les {saisie.Count.ToString(CultureInfo.InvariantCulture)} commandes", choix,
            // AnnulerSaisie_Question (Libelles.resx de NéoRIG), au mot près.
            AnnulationDemandee == c.Id ? $"La commande {c.Reference} et tout ce qui a été saisi seront supprimés. Continuer ?" : null);
    }

    private static ChoixClientCw VueChoix(ChoixClientOuvert o)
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
}
