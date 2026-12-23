using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;
using RigV3.Contrats.EcransMain;

namespace RigV3Desktop.Pont;

// LA COMMANDE PREPAREE SURVIT A LA FERMETURE DU PROGRAMME (plan-faba250a, lot 7 ; contrat : Pont/SessionsEcran.cs, SaisieDeSession).
// Gardes : des identifiants (la commande, le dossier, les clients) et ce que l'agent a choisi ou tape. A la reprise, tout le reste est RELU en
// base ; une commande traitee entre-temps est dite et ne se decide pas une seconde fois ; rien n'est valide tout seul.

/// <summary>Ce que l'agent a prepare : la commande ouverte, les dossiers retenus et les motifs commences sur d'autres, les saisies au guichet.</summary>
public sealed record SaisieCommandesWeb(
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] CommandeGardee? Commande = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] Dictionary<int, DossierGarde>? Dossiers = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] MotifGarde[]? Motifs = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] GuichetGarde? Guichet = null);

/// <summary>Un dossier retenu : sa cle (CleDossier, CleNonInscrit) et son numero, par lequel il est relu.</summary>
public sealed record DossierGarde(string Cle, string Numero);

public sealed record MotifGarde(int Commande, string Decision, string Motif);

/// <summary>Le choix de l'agent (types coches, quantites, certificats), en entier des qu'il y a touche.</summary>
public sealed record ChoixGarde(string[] Types, int Quantite, string[] SousTypes, int QuantiteCno, bool Opposition, Dictionary<string, int> Certificats, bool Faillite,
    string Projet = "", string Etablissement = "", string Publication = "");

/// <summary>Le Courriel d'un document : allume ou non, son modele, son adresse ; null : le defaut vaut.</summary>
public sealed record EnvoiGarde(bool? ParMail, string? Modele, string? Adresse);

/// <summary>Les coordonnees corrigees et pas encore enregistrees : les champs changes, et la correction en vigueur quand l'agent les a tapes.</summary>
public sealed record AdresseGardee(Dictionary<string, string> Champs, int? Correction = null);

/// <summary>La commande ouverte. <paramref name="Etat"/> : celui qu'elle avait, pour dire qu'il a change ; <paramref name="Saisie"/> : une
/// commande saisie au guichet en demonstration (type, denomination, SIREN, requerant), qui n'existe que dans la session.</summary>
public sealed record CommandeGardee(int Id,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Etat = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] DossierGarde? Dossier = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] ChoixGarde? Choix = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Bande = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Motif = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] AdresseGardee? Adresse = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] Dictionary<string, EnvoiGarde>? Envois = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Imprimante = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] ChoixPieceCommande[]? Pieces = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string[]? Saisie = null);

public sealed record ClientGarde(int Id, string Abrege);

/// <summary>« Client et envoi » d'une saisie au guichet.</summary>
public sealed record ClientsGardes(
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] ClientGarde? Facture, string ReferenceFacture, string AttentionFacture,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] ClientGarde? Destinataire, string ReferenceDestinataire, string AttentionDestinataire,
    bool DestinataireDifferent, bool RemiseAuGuichet, bool NonFacturable);

/// <summary>La fenetre de choix du client ouverte : pour qui, sa recherche, le nouveau client commence.</summary>
public sealed record FenetreClientGardee(string Role, string Recherche, Dictionary<string, string> Nouveau);

/// <summary>Une commande au guichet : son type s'il a change, son dossier, ses produits.</summary>
public sealed record CommandeGuichetGardee(
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Famille = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] DossierGarde? Dossier = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] ChoixGarde? Choix = null);

public sealed record GuichetGarde(
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] Dictionary<string, ClientsGardes>? Clients = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] Dictionary<int, CommandeGuichetGardee>? Commandes = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] FenetreClientGardee? Fenetre = null);

/// <summary>Ou en etait l'agent : le tableau, les criteres appliques, la commande ouverte et sa recherche de dossier.</summary>
public sealed record OuCommandesWeb(string Tableau, string Famille, DateTime? Du, DateTime? Au, string Siren, string Reference, bool EnAttenteEnvoi, string Texte,
    int? Commande, string RechSiren = "", string RechRaison = "");

public static partial class EcranCommandesWeb
{
    [JSInvokable("EcranCommandesWeb.Rouvrir")]
    public static Task<VueCommandesWeb> Rouvrir(JsonElement reprise) => RouvrirAsync(ClientServeur.Actif, SessionAgent.CodeGreffe, reprise);

    /// <summary>Rouvre l'ecran avec ce que l'agent preparait quand le programme s'est ferme : la base est relue, ses choix reposes dessus.</summary>
    public static async Task<VueCommandesWeb> RouvrirAsync(ClientServeur? serveur, string? greffe, JsonElement reprise)
    {
        var session = await SessionAsync(serveur, greffe);
        var (saisie, ou, _) = SaisieDeSession.Lire<SaisieCommandesWeb, OuCommandesWeb>(reprise);
        if (serveur is not null && !string.IsNullOrWhiteSpace(greffe))
        {
            if (ou is not null) session.PoserCriteres(ou);
            var lu = session.LueEnBase ? await LireAsync(serveur, greffe, session.Recherche(saisie.Commande?.Id ?? ou?.Commande)) : null;
            if (lu?.Valeur is null) session.Attendre(reprise, lu?.Message);
            else
            {
                session.Charger(lu.Valeur);
                await session.ReprendreAsync(serveur, greffe, saisie, ou);
                await session.ActualiserPliAsync(serveur, greffe);
            }
        }
        else session.ReprendreEnDemonstration(saisie, ou);
        return session.Vue(Sessions.Ouvrir(session));
    }

    /// <summary>Un dossier garde, relu par son numero (le champ du dossier) ; null s'il n'y est plus, ou le motif d'une panne.</summary>
    internal static async Task<(EntiteRapprochee? Entite, string? Panne)> RetrouverAsync(ClientServeur serveur, string greffe, CommandeRecue c, DossierGarde dossier)
    {
        var (entites, panne) = await ProposerAsync(serveur, greffe, new RecherchePropositions(c.Siren, c.Denomination, c.NumeroGestion, dossier.Numero));
        return (entites.FirstOrDefault(e => e.Cle == dossier.Cle), panne);
    }
}

public sealed partial class SessionCommandesWeb
{
    /// <summary>La saisie telle que la page l'a rendue, quand la base n'a pas pu etre relue : gardee, jamais perdue.</summary>
    private SaisieDeSession? EnAttente;

    /// <summary>Les commandes dont l'agent a retenu le dossier lui-meme : celui que l'ouverture retient seule n'est pas une saisie.</summary>
    private readonly HashSet<int> RetenuesParLAgent = [];

    /// <summary>L'agent a touche au choix de la commande ouverte.</summary>
    private bool choixTouche;

    /// <summary>Les champs de l'adresse tels que la base les a rendus : ce qui en differe est a l'agent.</summary>
    private Dictionary<string, string> AdresseLue = [];

    /// <summary>Le type qu'il a change sur une commande au guichet (la base garde celui de sa creation jusqu'a Valider).</summary>
    private readonly Dictionary<int, FamilleCommande> FamillesGuichet = [];

    private static readonly IReadOnlySet<string> GestesDuChoix = new HashSet<string>(StringComparer.Ordinal)
    {
        "CocherTous", "CocherType", "SousType", "CertificatDOpposition", "CertificatDeFaillite", "Compteur", "ProjetFusion", "PublicationTup", "Etablissement",
    };

    /// <summary>Avant chaque geste joue sur la session (<see cref="Agir"/>) : ce qui vient de l'agent, et non d'une regle.</summary>
    private void NoterGeste(string geste)
    {
        if (Selection is not { } c) return;
        if (GestesDuChoix.Contains(geste)) choixTouche = true;
        if (geste == "Retenir") RetenuesParLAgent.Add(c.Id);
    }

    /// <summary>La decision est prise sur cette commande : plus rien n'y est a finir, meme un motif commence pour l'autre decision.</summary>
    private void OublierPreparation(int id)
    {
        RetenuesParLAgent.Remove(id);
        foreach (var cle in MotifsCommences.Keys.Where(m => m.Commande == id).ToArray()) MotifsCommences.Remove(cle);
    }

    // ------------------------------------------------------------------------- ce qui est garde

    private SaisieDeSession? SaisieEnCours()
    {
        if (EnAttente is not null) return EnAttente;
        var commande = CommandeEnCours();
        var dossiers = Toutes.Where(c => c.Id != Selection?.Id && EnCours(c) && !EstGuichet(c) && RetenuesParLAgent.Contains(c.Id))
            .Select(c => (c.Id, Dossier: DossierGardeDe(c.CibleRetenue))).Where(d => d.Dossier is not null).ToDictionary(d => d.Id, d => d.Dossier!);
        var motifs = MotifsCommences.Select(m => new MotifGarde(m.Key.Commande, m.Key.Action.ToString(), m.Value)).ToArray();
        var guichet = GuichetEnCours();
        if (commande is null && dossiers.Count == 0 && motifs.Length == 0 && guichet is null) return null;
        return new(new SaisieCommandesWeb(commande, dossiers.Count == 0 ? null : dossiers, motifs.Length == 0 ? null : motifs, guichet),
            new OuCommandesWeb(OngletActif.ToString(), Appliques.Famille?.ToString() ?? "", Appliques.Du, Appliques.Au, Appliques.Siren, Appliques.Reference,
                Appliques.EnAttenteEnvoi, Appliques.Texte, Selection?.Id, Selection is null ? "" : RechSiren, Selection is null ? "" : RechRaison));
    }

    private DossierGarde? DossierGardeDe(string? cle) => Entite(cle) is { } e ? new(e.Cle, e.Gestion) : null;

    private CommandeGardee? CommandeEnCours()
    {
        if (Selection is not { EstTraitee: false } c) return null;
        if (!EnBase && c.Etat == EtatCommande.SaisieManuelle)
            return new(c.Id, Saisie: [c.Famille.ToString(), c.Denomination, c.Siren, c.Requerant]);
        var guichet = EstGuichet(c);   // son dossier et ses produits sont avec ceux de sa saisie (GuichetEnCours)
        var choix = guichet || !choixTouche || !SurCertificat(c) && MemeChoix(ChoixEnCours, ChoixCommande.ParDefaut(c)) ? null
            : Garder(ChoixEnCours) with { Projet = projet, Etablissement = etablissement, Publication = publication };
        var bande = BandeOuverte is not null && MotifSaisi.Trim().Length > 0;
        var adresse = !CoordonneesOuvertes ? [] : Adresse.Where(a => AdresseLue.GetValueOrDefault(a.Key, "") != a.Value).ToDictionary();
        var gardee = new CommandeGardee(c.Id, c.Etat.ToString(), Choix: choix, Bande: bande ? BandeOuverte.ToString() : null, Motif: bande ? MotifSaisi : null,
            Adresse: adresse.Count == 0 ? null : new(adresse, adresseLue?.IdCorrection),
            Envois: EnvoisLignes.Count == 0 ? null : EnvoisLignes.ToDictionary(e => e.Key, e => new EnvoiGarde(e.Value.ParMail, e.Value.Modele, e.Value.Adresse)),
            Imprimante: ImprimanteChoisie, Pieces: pieces.Count == 0 ? null : [.. pieces.Values]);
        // Le dossier retenu d'office par l'ouverture ne fait pas une saisie, mais les choix faits dessus ne se reposent pas sans lui.
        var rempli = gardee != new CommandeGardee(c.Id, c.Etat.ToString());
        if (!guichet && (rempli || RetenuesParLAgent.Contains(c.Id))) gardee = gardee with { Dossier = DossierGardeDe(c.CibleRetenue) };
        return rempli || gardee.Dossier is not null ? gardee : null;
    }

    private GuichetGarde? GuichetEnCours()
    {
        if (!EnBase) return null;
        var clients = SaisiesGuichet.ToDictionary(s => s.Key, s => Garder(s.Value)).Where(s => s.Value != Garder(new ClientsSaisie())).ToDictionary();
        var commandes = Toutes.Where(EstGuichet).ToDictionary(c => c.Id, c => new CommandeGuichetGardee(
                FamillesGuichet.TryGetValue(c.Id, out var famille) ? famille.ToString() : null, DossierGardeDe(CiblesGuichet.GetValueOrDefault(c.Id)),
                ChoixGuichet.TryGetValue(c.Id, out var choix) && !MemeChoix(choix, ChoixInitial()) ? Garder(choix) : null))
            .Where(c => c.Value != new CommandeGuichetGardee()).ToDictionary();
        var fenetre = ChoixClient is { } o && (o.Recherche.Trim().Length > 0 || o.Nouveau.Values.Any(v => v.Trim().Length > 0))
            ? new FenetreClientGardee(o.Role, o.Recherche, new(o.Nouveau)) : null;
        return clients.Count == 0 && commandes.Count == 0 && fenetre is null ? null
            : new(clients.Count == 0 ? null : clients, commandes.Count == 0 ? null : commandes, fenetre);
    }

    private static ClientsGardes Garder(ClientsSaisie s)
    {
        static ClientGarde? Client(ClientGuichetLu? c) => c is null ? null : new(c.Id, c.Abrege);
        return new(Client(s.Facture), s.ReferenceFacture, s.AttentionFacture, Client(s.Destinataire), s.ReferenceDestinataire, s.AttentionDestinataire,
                   s.DestinataireDifferent, s.RemiseAuGuichet, s.NonFacturable);
    }

    private static ChoixGarde Garder(ChoixCommande c) => new([.. c.TypesCoches.Order(StringComparer.Ordinal)], c.QuantiteInscriptions,
        [.. c.SousTypes.Order().Select(s => s.ToString())], c.QuantiteCno, c.CertificatDOpposition,
        c.Certificats.OrderBy(k => k.Key).ToDictionary(k => k.Key.ToString(), k => k.Value), c.CertificatDeFaillite);

    private static ChoixCommande Relire(ChoixGarde c)
    {
        var certificats = new Dictionary<CertificatFaillite, int>(ChoixInitial().Certificats);
        foreach (var (nom, quantite) in c.Certificats)
            if (Enum.TryParse<CertificatFaillite>(nom, out var certificat)) certificats[certificat] = quantite;
        return new(new HashSet<string>(c.Types, StringComparer.Ordinal), c.Quantite,
                   c.SousTypes.Select(s => Enum.TryParse<SousTypeCno>(s, out var st) ? st : (SousTypeCno?)null).OfType<SousTypeCno>().ToHashSet(),
                   c.QuantiteCno, c.Opposition, certificats, c.Faillite);
    }

    private static bool MemeChoix(ChoixCommande a, ChoixCommande b)
        => a.TypesCoches.SetEquals(b.TypesCoches) && a.QuantiteInscriptions == b.QuantiteInscriptions && a.SousTypes.SetEquals(b.SousTypes)
           && a.QuantiteCno == b.QuantiteCno && a.CertificatDOpposition == b.CertificatDOpposition && a.CertificatDeFaillite == b.CertificatDeFaillite
           && a.Certificats.All(c => b.Certificats.GetValueOrDefault(c.Key) == c.Value);

    // ------------------------------------------------------------------------- la reprise

    /// <summary>La base n'a pas repondu : rien n'est repose, rien n'est perdu.</summary>
    internal void Attendre(JsonElement reprise, string? motif)
    {
        EnAttente = SaisieDeSession.Telle(reprise);
        Message = ($"Ce que vous aviez préparé est gardé, mais la base du greffe ne répond pas : rouvrez l'écran plus tard. {motif}".Trim(), "avertissement");
    }

    internal void PoserCriteres(OuCommandesWeb ou)
    {
        FamilleChoisie = ou.Famille;
        (Du, Au, SirenCherche, ReferenceCherchee, EnAttenteEnvoi) = (ou.Du, ou.Au, ou.Siren, ou.Reference, ou.EnAttenteEnvoi);
        if (Enum.TryParse<TableauCommandes>(ou.Tableau, out var tableau)) PoserOnglet(tableau);
        FamilleCommande? famille = Enum.TryParse<FamilleCommande>(ou.Famille, out var f) ? f : null;
        Appliques = new CriteresCommandes(famille, OngletActif, Du, Au, SirenCherche, ReferenceCherchee, EnAttenteEnvoi, ou.Texte);
    }

    /// <summary>Une commande que l'agent preparait n'est plus a traiter : ce qui lui est dit.</summary>
    private static string DejaTraitee(CommandeRecue c)
        => $"La commande {c.Reference} a été {(c.Etat == EtatCommande.Rejetee ? "rejetée" : "validée")} entre-temps"
           + (string.IsNullOrWhiteSpace(c.ValideePar) ? "" : $" par {c.ValideePar.Trim()}") + " : ce que vous y prépariez n'est pas repris, rien ne part une seconde fois.";

    private void PoserMotifs(MotifGarde[]? motifs)
    {
        foreach (var m in motifs ?? [])
            if (Enum.TryParse<ActionCommande>(m.Decision, out var action) && Toutes.FirstOrDefault(c => c.Id == m.Commande)?.EstTraitee != true)
                MotifsCommences[(m.Commande, action)] = m.Motif;
    }

    /// <summary>La commande ouverte, relue : ouverte de nouveau, ou dite traitee, disparue ou mise en attente entre-temps.</summary>
    private CommandeRecue? Rouvrir(CommandeGardee? prepare, int? ouverte, List<string> avis)
    {
        if ((prepare?.Id ?? ouverte) is not { } id) return null;
        if (Toutes.FirstOrDefault(x => x.Id == id) is not { } c)
        {
            if (prepare is not null) avis.Add("La commande que vous prépariez n'existe plus : elle n'est pas reprise.");
            return null;
        }
        Choisir(c);
        ouverture = false;   // jamais de rattachement ni de validation d'office a la reprise (RattacherALOuverture)
        if (prepare is null) return c;
        if (c.EstTraitee)
        {
            avis.Add(DejaTraitee(c));
            return null;
        }
        if (prepare.Etat == nameof(EtatCommande.ATraiter) && c.Etat == EtatCommande.EnAttente)
            avis.Add($"La commande {c.Reference} a été mise en attente entre-temps{(c.Motif.Length > 0 ? $" (« {c.Motif} »)" : "")} : vérifiez avant de la valider.");
        return c;
    }

    private void RetenirRelu(CommandeRecue c, EntiteRapprochee e)
    {
        if (EnBase) Retenues[e.Cle] = e;
        c.CibleRetenue = e.Cle;
        RetenuesParLAgent.Add(c.Id);
    }

    private void PoserPreparation(CommandeRecue c, CommandeGardee p)
    {
        if (p.Bande is not null && Enum.TryParse<ActionCommande>(p.Bande, out var action)) (BandeOuverte, MotifSaisi) = (action, p.Motif ?? "");
        foreach (var (document, e) in p.Envois ?? []) EnvoisLignes[document] = new(e.ParMail, e.Modele, e.Adresse);
        ImprimanteChoisie = p.Imprimante;
        if (p.Pieces is null) return;
        ActualiserPieces(c, DocumentsEnCours(c));   // le contexte d'abord : change apres coup, il les effacerait
        foreach (var piece in p.Pieces) pieces[piece.Maquette] = piece;
    }

    private void PoserChoixGarde(ChoixGarde choix)
    {
        PoserChoix(Relire(choix));
        (projet, etablissement) = (choix.Projet, choix.Etablissement);
        if (choix.Publication.Length > 0) publication = choix.Publication;
        choixTouche = choixExplicite = true;
    }

    internal void ReprendreEnDemonstration(SaisieCommandesWeb saisie, OuCommandesWeb? ou)
    {
        var avis = new List<string>();
        if (ou is not null) PoserCriteres(ou);
        if (saisie.Commande?.Saisie is [var type, var nom, var siren, var requerant])
        {
            NouvelleCommande();
            ChoisirTypeSaisi(type);
            (Selection!.Denomination, Selection.Siren, Selection.Requerant) = (nom, siren, requerant);
            return;
        }
        Rafraichir();
        foreach (var (id, d) in saisie.Dossiers ?? [])
            if (Toutes.FirstOrDefault(x => x.Id == id) is { EstTraitee: false } autre && Entite(d.Cle) is { } e) RetenirRelu(autre, e);
        PoserMotifs(saisie.Motifs);
        if (Rouvrir(saisie.Commande, ou?.Commande, avis) is { } c && saisie.Commande is { } p)
        {
            if (Entite(p.Dossier?.Cle) is { } dossier) RetenirRelu(c, dossier);
            if (p.Choix is not null) PoserChoixGarde(p.Choix);
            PoserPreparation(c, p);
            if (p.Adresse is not null)
            {
                OuvrirCoordonnees();
                foreach (var (cle, valeur) in p.Adresse.Champs) if (Adresse.ContainsKey(cle)) Adresse[cle] = valeur;
            }
        }
        DireReprise(avis);
    }

    private void DireReprise(List<string> avis) => Message = avis.Count == 0 ? null : (string.Join(" ", avis), "avertissement");

    /// <summary>
    /// Repose sur les commandes RELUES en base ce que l'agent preparait. Les dossiers et les clients sont relus par leur numero ; introuvable,
    /// chacun est dit. Le controle de delivrance est refait sur la base du jour. Rien n'est ecrit : « Valider » reste son geste.
    /// </summary>
    internal async Task ReprendreAsync(ClientServeur serveur, string greffe, SaisieCommandesWeb saisie, OuCommandesWeb? ou)
    {
        var avis = new List<string>();
        async Task<EntiteRapprochee?> Dossier(CommandeRecue c, DossierGarde d)
        {
            if (Entite(d.Cle) is { } connu) return connu;
            var (relu, panne) = await EcranCommandesWeb.RetrouverAsync(serveur, greffe, c, d);
            if (relu is null) avis.Add($"Le dossier {d.Numero} retenu pour {c.Reference} n'a pas été retrouvé{(panne is null ? "" : $" ({panne})")} : cherchez-le à nouveau.");
            return relu;
        }

        PoserMotifs(saisie.Motifs);
        foreach (var (id, d) in saisie.Dossiers ?? [])
        {
            // Hors du tableau relu, elle a pu etre traitee : son dossier se rechercherait a son ouverture.
            if (Toutes.FirstOrDefault(x => x.Id == id) is not { } autre) continue;
            if (autre.EstTraitee) avis.Add(DejaTraitee(autre));
            else if (await Dossier(autre, d) is { } e) RetenirRelu(autre, e);
        }
        if (saisie.Guichet is not null) await ReprendreGuichetAsync(serveur, greffe, saisie.Guichet, Dossier, avis);

        var c = Rouvrir(saisie.Commande, ou?.Commande, avis);
        if (c is not null)
        {
            if (ou is not null && ou.Commande == c.Id) (RechSiren, RechRaison) = (ou.RechSiren, ou.RechRaison);
            RechercheDemandee = null;
            PoserRapprochement(await EcranCommandesWeb.RechercherAsync(serveur, greffe, RechSiren, RechRaison));
            var p = saisie.Commande;
            if (p?.Dossier is not null && await Dossier(c, p.Dossier) is { } dossier)
            {
                RetenirRelu(c, dossier);
                ChangerCible();
            }
            SuivreGuichet();
            // Le premier controle pose les choix d'office du dossier ; ceux de l'agent passent ensuite, et sont controles a leur tour.
            await ControlerAsync(serveur, greffe, "Reprendre");
            if (p?.Choix is not null)
            {
                PoserChoixGarde(p.Choix);
                await ControlerAsync(serveur, greffe, "SousType");
            }
            if (p is not null) PoserPreparation(c, p);
            if (p?.Adresse is not null) await ReprendreAdresseAsync(serveur, greffe, c, p.Adresse, avis);
            if (saisie.Guichet?.Fenetre is { } fenetre && EstGuichet(c))
            {
                ChoixClient = new ChoixClientOuvert(fenetre.Role) { Recherche = fenetre.Recherche };
                foreach (var (champ, valeur) in fenetre.Nouveau) ChoixClient.Nouveau[champ] = valeur;
                await ProposerAsync(serveur, greffe, c);
            }
        }
        DireReprise(avis);
    }

    private async Task ReprendreAdresseAsync(ClientServeur serveur, string greffe, CommandeRecue c, AdresseGardee gardee, List<string> avis)
    {
        await OuvrirAdresseAsync(serveur, greffe, c.Id);
        if (adresseLue is not { Modifiable: true } fiche)
        {
            avis.Add($"L'adresse corrigée de {c.Reference} n'a pas pu être reprise : {Message?.Texte ?? "elle ne se modifie plus."}");
            return;
        }
        foreach (var (cle, valeur) in gardee.Champs) if (Adresse.ContainsKey(cle)) Adresse[cle] = valeur;
        saisieAdresse = true;
        var localite = Adresse["Localite"];
        await ProposerAdresseAsync(serveur, greffe, "Ouverture");
        Adresse["Localite"] = localite;
        if (fiche.IdCorrection != gardee.Correction)
            avis.Add($"L'adresse de {c.Reference} a été corrigée entre-temps : relisez la vôtre avant de l'enregistrer.");
    }

    private async Task ReprendreGuichetAsync(ClientServeur serveur, string greffe, GuichetGarde guichet, Func<CommandeRecue, DossierGarde, Task<EntiteRapprochee?>> dossier,
                                             List<string> avis)
    {
        foreach (var (id, g) in guichet.Commandes ?? [])
        {
            if (Toutes.FirstOrDefault(x => x.Id == id) is not { } c || !EstGuichet(c))
            {
                avis.Add($"Une commande saisie au guichet (n° {id.ToString(CultureInfo.InvariantCulture)}) a été validée ou annulée entre-temps : elle n'est pas reprise.");
                continue;
            }
            if (Enum.TryParse<FamilleCommande>(g.Famille, out var famille)) c.Famille = FamillesGuichet[id] = famille;
            if (g.Choix is not null) ChoixGuichet[id] = Relire(g.Choix);
            if (g.Dossier is not null && await dossier(c, g.Dossier) is { } e)
            {
                Retenues[e.Cle] = e;
                c.CibleRetenue = CiblesGuichet[id] = e.Cle;
            }
        }
        async Task<ClientGuichetLu?> Client(ClientGarde? garde)
        {
            if (garde is null) return null;
            var lu = await LectureEcransMain.LireAsync(serveur, greffe, "le client retenu", (s, g) => s.LireAsync<ClientsGuichetLus>(
                RoutesEcransMain.Pour(RoutesGuichetCommandesWeb.Clients, g) + "?texte=" + Uri.EscapeDataString(garde.Abrege)));
            if (lu.Valeur?.Lignes.FirstOrDefault(l => l.Id == garde.Id) is { } client) return client;
            avis.Add($"Le client {garde.Abrege} n'a pas été retrouvé : choisissez-le à nouveau.");
            return null;
        }
        foreach (var (reference, s) in guichet.Clients ?? [])
        {
            if (!Toutes.Any(c => c.Reference == reference && EstGuichet(c))) continue;
            SaisiesGuichet[reference] = new ClientsSaisie
            {
                Facture = await Client(s.Facture), ReferenceFacture = s.ReferenceFacture, AttentionFacture = s.AttentionFacture,
                Destinataire = await Client(s.Destinataire), ReferenceDestinataire = s.ReferenceDestinataire, AttentionDestinataire = s.AttentionDestinataire,
                DestinataireDifferent = s.DestinataireDifferent, RemiseAuGuichet = s.RemiseAuGuichet, NonFacturable = s.NonFacturable,
            };
        }
    }
}
