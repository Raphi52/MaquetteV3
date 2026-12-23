using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;
using RigV3.Contrats.EcransMain;

namespace RigV3Desktop.Pont;

/// <summary>Le panier garde a la fermeture du programme (plan-faba250a, lot 7), ses clients et son envoi (ClientsEnvoi.cs, base du greffe).</summary>
public sealed record SaisieRequisitions(CommandeGardeeRequi[] Panier,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] ClientsGardes? Clients = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] FenetreClientGardee? Fenetre = null);

/// <summary>Une commande du panier : sa societe (l'identifiant de son dossier et de quoi la relire) et les articles que l'agent a changes
/// (<paramref name="Articles"/>, cles de SessionRequisitions.PoserArticle ; <paramref name="Inscriptions"/>, case -> quantite).</summary>
public sealed record CommandeGardeeRequi(string Id, string Siren, string Designation, Dictionary<string, string> Articles,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] Dictionary<string, int>? Inscriptions = null);

/// <summary>Ou en etait l'agent : ses criteres, le volet, la commande ouverte (son numero dans le panier), la recherche lancee ; la commande web
/// choisie est un exemple de la demonstration.</summary>
public sealed record OuRequisitions(CriteresRequi Criteres, string Volet, int? EnCours, bool NouvelleCommande, bool Cherche, string? CommandeWeb = null);

/// <summary>
/// La recherche des entreprises de « Réquisitions » (web/src/ecrans/EcranRequisitions.tsx), lue dans la base du greffe. Plan
/// « RIG v3 100 % fonctionnel », lot 6 (26/11/2026), sur la marche du lot 17 (Pont/LectureEcranMain.cs).
///
/// Avant le geste « Rechercher » (EcranRequisitions.AgirAsync), la session lit les dossiers de la base
/// (Serveur/Socle/EcransMain/LectureEntreprisesRequi.cs) par les criteres que la base cherche -- raison sociale, SIREN, numero
/// de voie, adresse, code postal, ville, « Inclure les supprimes » -- puis Rechercher() les range sous la meme limite que la V2.
/// Chaque dossier est le siege de l'entreprise, avec son nombre d'inscriptions et sa procedure collective lus par la regle de la
/// V2 (LectureEntreprisesRequi.cs). Ce que la base ne cherche pas est dit dans la note des resultats : le dirigeant et l'activite
/// (moteur RechercheDossier de RIG v2), la phonetique et les etablissements secondaires. Les controles de la V2
/// (raison sociale en chiffres, aucun critere) passent avant : rien n'est lu.
/// SANS serveur : la demonstration (JeuDemo.EntreprisesRequi). En panne : le motif et aucune ligne.
///
/// LA ZONE HAUTE DES COMMANDES WEB n'est montree que sur la demonstration (<see cref="ZoneCommandesWeb"/>, lot 7 du plan « RIG v3
/// complet », 28/11/2026) : le REQUI de RIG v2 n'en a pas -- aucune commande web dans D:\RigApplication\Source\RCS\Exe\PROC_REQUI ni
/// sous PROC_REQUI de la branche Feature/RCS/275_Refonte_Requi (git grep « CommandeWeb », « commande web » : rien) -- et les
/// commandes web de la base se traitent dans l'ecran « Commandes web » (LectureCommandesWeb.cs, EcritureCommandesWeb.cs).
/// </summary>
// fix-ok: cause mesuree -- refus du chef (capture requisitions-2, main bad949c) : branchee a la base, l'ecran montrait au-dessus des
// dossiers lus les commandes web de JeuDemo, marquees « exemple » ; la session ne savait pas a l'ouverture qu'un serveur etait branche.
public sealed partial class SessionRequisitions
{
    /// <summary>La zone haute des commandes web : vraie sur la demonstration seule (ouverte sans serveur).</summary>
    internal bool ZoneCommandesWeb { get; init; } = true;

    /// <summary>La note des resultats lus en base : ce que la recherche ne reprend pas de RIG v2.</summary>
    public const string NoteBase = "Base du greffe : les dossiers RCS et les non-inscrits dont la dénomination contient la raison sociale, au SIREN "
                                 + "et à l'adresse du siège saisis. Phonétique et établissements secondaires ne sont pas encore repris de RIG v2.";

    /// <summary>La note quand seuls le dirigeant ou l'activite sont saisis.</summary>
    public const string NoteNonCherches = "Le dirigeant et l'activité se cherchent par le moteur de recherche de RIG v2 : RIG v3 ne les "
                                        + "cherche pas encore. Saisissez une raison sociale, un SIREN ou une adresse.";

    /// <summary>Ajoutee a la note quand le dirigeant ou l'activite sont saisis avec un critere cherche.</summary>
    public const string NoteDirigeantIgnore = "Le dirigeant et l'activité saisis ne sont pas cherchés.";

    /// <summary>Les entreprises lues en base pour la recherche en cours ; null : la demonstration.</summary>
    private EntrepriseRequi[]? FondsBase;

    /// <summary>Le nombre de dossiers que la base a trouves (au-dela de la limite : recherche interrompue).</summary>
    private int TotalBase;

    private string ModeResultats = LectureEcransMain.Demo;
    private string? MessageResultats;

    /// <summary>Lit les entreprises de la recherche dans la base du greffe (null serveur : la demonstration).</summary>
    internal async Task ChargerDeLaBaseAsync(ClientServeur? serveur, string? greffe)
    {
        FondsBase = null;
        TotalBase = 0;
        ModeResultats = LectureEcransMain.Demo;
        MessageResultats = null;
        // Les controles de la V2 refusent avant toute lecture ; Rechercher() dit lesquels.
        if (serveur is null || RaisonSocialeInvalide || !AuMoinsUnCritere) return;

        var recherche = new RechercheEntreprises(CritRaisonSociale, CritSiren, CritNumVoie, CritAdresse, CritCodePostal, CritVille,
                                                 CritSupprCompris, Limite, NonInscrits: true);
        var lu = await LectureEcransMain.LireAsync(serveur, greffe, "les entreprises", (s, g) =>
            s.EnvoyerAsync<RechercheEntreprises, EntreprisesLues>(RoutesEcransMain.Pour(RoutesRequisitions.Entreprises, g), recherche));
        ModeResultats = lu.Mode;
        if (lu.Valeur is not { } v)
        {
            FondsBase = [];
            MessageResultats = lu.Message;
            return;
        }
        var cherchables = new[] { CritRaisonSociale, CritSiren, CritNumVoie, CritAdresse, CritCodePostal, CritVille }.Any(Filtre);
        FondsBase = [.. v.Lignes.Select(DeLaBase)];
        TotalBase = v.Total;
        MessageResultats = !cherchables ? NoteNonCherches
            : Filtre(CritDirigeant) || Filtre(CritActivite) ? NoteBase + " " + NoteDirigeantIgnore : NoteBase;
    }

    // ---- le panier garde a la fermeture du programme

    /// <summary>La saisie telle que la page l'a rendue, quand la base n'a pas pu etre relue : gardee, jamais perdue.</summary>
    private SaisieDeSession? EnAttente;

    /// <summary>Les articles, par la cle de <see cref="PoserArticle"/> : lus, et reposes par elle.</summary>
    private static readonly (string Champ, Func<CommandeRequi, string> Lire)[] Articles =
    [
        .. new (string, Func<CommandeRequi, int>)[]
        {
            (nameof(CommandeRequi.NbKBis), c => c.NbKBis), (nameof(CommandeRequi.NbHistorique), c => c.NbHistorique), (nameof(CommandeRequi.NbDAS), c => c.NbDAS),
            (nameof(CommandeRequi.NbCertifNonFaillite), c => c.NbCertifNonFaillite), (nameof(CommandeRequi.NbCertifNonRcs), c => c.NbCertifNonRcs),
            (nameof(CommandeRequi.NbCertifNonRsac), c => c.NbCertifNonRsac), (nameof(CommandeRequi.NbCertifNonOppo), c => c.NbCertifNonOppo),
            (nameof(CommandeRequi.NbNonOppoFusion), c => c.NbNonOppoFusion), (nameof(CommandeRequi.NbNonOppoTup), c => c.NbNonOppoTup),
            (nameof(CommandeRequi.NbNonOppoTupBodacc), c => c.NbNonOppoTupBodacc),
            (nameof(CommandeRequi.NbDjCopie), c => c.NbDjCopie), (nameof(CommandeRequi.NbDjExpedition), c => c.NbDjExpedition),
            (nameof(CommandeRequi.NbNavire), c => c.NbNavire), (nameof(CommandeRequi.NbBeInterne), c => c.NbBeInterne), (nameof(CommandeRequi.NbBeExterne), c => c.NbBeExterne),
        }.Select(a => (a.Item1, new Func<CommandeRequi, string>(c => a.Item2(c).ToString(CultureInfo.InvariantCulture)))),
        .. new (string, Func<CommandeRequi, DateTime>)[]
        {
            (nameof(CommandeRequi.DateCnf), c => c.DateCnf), (nameof(CommandeRequi.DateCnRcs), c => c.DateCnRcs), (nameof(CommandeRequi.DateCnRsac), c => c.DateCnRsac),
            (nameof(CommandeRequi.DateCnOppo), c => c.DateCnOppo), (nameof(CommandeRequi.DateTravail), c => c.DateTravail),
        }.Select(a => (a.Item1, new Func<CommandeRequi, string>(c => EnDate(a.Item2(c))))),
        (nameof(CommandeRequi.NomSci), c => c.NomSci), (nameof(CommandeRequi.NomRequi), c => c.NomRequi),
    ];

    /// <summary>Un panier commence est une saisie ; chercher n'en est pas une.</summary>
    private SaisieDeSession? SaisieEnCours()
    {
        // Une date laissee au jour propose n'est pas une saisie : rouverte un autre jour, la commande propose ce jour-la.
        static Dictionary<string, string> Changes(CommandeRequi c)
        {
            var neuve = new CommandeRequi(c.Jour);
            return Articles.Where(a => a.Lire(c) != a.Lire(neuve)).ToDictionary(a => a.Champ, a => a.Lire(c));
        }
        return Panier.Count == 0 ? EnAttente
            : new(new SaisieRequisitions([.. Panier.Select(c => new CommandeGardeeRequi(c.Societe.Id, c.Societe.Siren, c.Societe.Designation, Changes(c),
                        c.Inscriptions.Count == 0 ? null : c.Inscriptions.Order(StringComparer.Ordinal).ToDictionary(i => i, i => c.QteParInscription.GetValueOrDefault(i))))],
                      Envoi.Gardes, Envoi.FenetreGardee),
                  new OuRequisitions(CriteresSaisis(), Volet, CommandeEnCours?.NumCommande, ForcerNouvelleCommande, ARecherche, CommandeWebEnCours?.Numero));
    }

    private void PoserCriteres(CriteresRequi c)
    {
        (CritRaisonSociale, CritSiren, CritDirigeant, CritActivite) = (c.RaisonSociale, c.Siren, c.Dirigeant, c.Activite);
        (CritNumVoie, CritAdresse, CritCodePostal, CritVille) = (c.NumVoie, c.Adresse, c.CodePostal, c.Ville);
        (CritPhonetique, CritEtendre, CritTousEtb, CritSupprCompris, CritGuichet) = (c.Phonetique, c.Etendre, c.TousEtb, c.SupprCompris, c.Guichet);
        CritLimiteDossiers = c.LimiteDossiers;
    }

    /// <summary>
    /// Repose le panier garde. Chaque societe est RELUE par son dossier (radiee, en procedure collective : ses blocages sont ceux d'aujourd'hui) ;
    /// introuvable, elle est dite et sa commande n'est pas inventee. La base ne repond pas : la saisie attend, intacte. « Terminer » parti
    /// sans reponse a peut-etre ete ecrit : l'agent le lit, rien n'est rejoue.
    /// </summary>
    internal async Task ReprendreAsync(ClientServeur? serveur, string? greffe, JsonElement reprise)
    {
        var (saisie, ou, envoi) = SaisieDeSession.Lire<SaisieRequisitions, OuRequisitions>(reprise);
        var avis = new List<string>();
        var enBase = serveur is not null && !string.IsNullOrWhiteSpace(greffe);
        foreach (var garde in saisie.Panier)
        {
            var (societe, panne) = await RetrouverAsync(serveur, greffe, garde);
            if (panne is not null)
            {
                Panier.Clear();
                EnAttente = SaisieDeSession.Telle(reprise);
                Message = $"Votre panier est gardé, mais la base du greffe ne répond pas : rouvrez l'écran plus tard. {panne}";
                return;
            }
            if (societe is null)
            {
                avis.Add($"{garde.Designation} est introuvable : sa commande n'est pas reprise.");
                continue;
            }
            CommandeEnCours = new CommandeRequi(enBase ? DateTime.Today : JeuDemo.Aujourdhui) { NumCommande = Panier.Count + 1, Societe = societe };
            Panier.Add(CommandeEnCours);
            foreach (var (champ, valeur) in garde.Articles) PoserArticle(champ, valeur);
            foreach (var (cas, quantite) in garde.Inscriptions ?? [])
            {
                if (JeuDemo.CasesInscription.All(c => c.Libelle != cas)) continue;
                CommandeEnCours.Inscriptions.Add(cas);
                CommandeEnCours.QteParInscription[cas] = quantite;
            }
            GestionQteInscr();
            if (!CommandeEnCours.KBisPossible && CommandeEnCours.NbKBis > 0) avis.Add($"{societe.Designation} : le Kbis n'est plus possible, vérifiez ses articles.");
            if (!CommandeEnCours.CnfPossible && CommandeEnCours.NbCertifNonFaillite > 0)
                avis.Add($"{societe.Designation} : le certificat de non-faillite n'est plus possible, vérifiez ses articles.");
        }
        CommandeEnCours = null;
        if (enBase)
        {
            if (saisie.Clients is not null) Envoi = await ClientsEnvoi.ReprendreAsync(serveur!, greffe!, saisie.Clients, avis);
            if (saisie.Fenetre is not null) await Envoi.RouvrirFenetreAsync(serveur!, greffe!, saisie.Fenetre, DossierDesClients);
        }
        if (ou is not null)
        {
            PoserCriteres(ou.Criteres);
            if (ou.Cherche && Panier.Count > 0)
            {
                await ChargerDeLaBaseAsync(serveur, greffe);
                Rechercher();
            }
            Volet = ou.Volet;
            ForcerNouvelleCommande = ou.NouvelleCommande;
            CommandeWebEnCours = ZoneCommandesWeb ? CommandesWeb.FirstOrDefault(w => w.Numero == ou.CommandeWeb) : null;
            // Une commande non reprise a decale les numeros : aucune ne reste ouverte plutot qu'une autre.
            if (Panier.Count == saisie.Panier.Length) CommandeEnCours = Panier.FirstOrDefault(c => c.NumCommande == ou.EnCours);
        }
        // « Terminer » n'ecrit que ce qui vient de la base, meme si la derniere recherche n'a rien lu (TerminerEnBase).
        if (enBase) ModeResultats = "serveur";
        if (Volet == "articles" && CommandeEnCours is null) Volet = "panier";
        if (envoi is not null)
            avis.Insert(0, $"« {envoi} » était parti quand RIG s'est fermé : ce panier est peut-être déjà enregistré. Vérifiez avant de le terminer à nouveau.");
        Message = string.Join(" ", avis);
    }

    /// <summary>La societe d'une commande gardee, relue par son SIREN (ou son nom, sans SIREN) et reconnue a l'identifiant de son dossier ; le
    /// motif quand la base n'a pas repondu.</summary>
    private static async Task<(EntrepriseRequi? Societe, string? Panne)> RetrouverAsync(ClientServeur? serveur, string? greffe, CommandeGardeeRequi garde)
    {
        if (serveur is null || string.IsNullOrWhiteSpace(greffe)) return (JeuDemo.EntreprisesRequi.FirstOrDefault(e => e.Id == garde.Id), null);
        var siren = garde.Siren.Replace(" ", string.Empty);
        var lu = await LectureEcransMain.LireAsync(serveur, greffe, "les entreprises", (s, g) =>
            s.EnvoyerAsync<RechercheEntreprises, EntreprisesLues>(RoutesEcransMain.Pour(RoutesRequisitions.Entreprises, g),
                new RechercheEntreprises(siren.Length > 0 ? "" : garde.Designation, siren, "", "", "", "", InclureRadies: true, Limite: 500,
                    NonInscrits: garde.Id.StartsWith('N'))));
        return lu.Valeur is { } v ? (v.Lignes.Select(DeLaBase).FirstOrDefault(e => e.Id == garde.Id), null) : (null, lu.Message ?? "Lecture impossible.");
    }

    private static EntrepriseRequi DeLaBase(EntrepriseLue e)
    {
        var siren = e.Siren.Length == 9 ? $"{e.Siren[..3]} {e.Siren[3..6]} {e.Siren[6..]}" : e.Siren;
        var adresse = string.Join(", ", new[] { e.Adresse, $"{e.CodePostal} {e.Ville}".Trim() }.Where(x => x.Length > 0));
        var id = e.Id.ToString(CultureInfo.InvariantCulture);
        return new EntrepriseRequi(e.NonInscrit ? "N" + id : id, siren, e.Gestion, e.Designation, "Siege", adresse, e.Personne,
            NonInscrit: e.NonInscrit, e.NbInscriptions, e.Radie, e.ProcedureCollective, e.CodePostal, e.Ville, Dirigeant: "", Activite: "");
    }
}
