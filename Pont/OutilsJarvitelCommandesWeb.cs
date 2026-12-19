using System.ComponentModel;
using System.Globalization;
using RigV3.Contrats.EcransGeneres;
using RigV3.Contrats.EcransMain;

namespace RigV3Desktop.Pont;

// ============================================================
// LES OUTILS DES COMMANDES WEB DE JARVITEL (lot 2 du plan « Jarvitel agit dans RIG », 18/12/2026) : lire les commandes du jour, en
// examiner une, les traiter comme l'automate, en mettre une en attente ou la rejeter -- AU NOM DE L'AGENT, par les routes de l'écran
// « Commandes web » (PROC_COMMANDES_WEB) et rien d'autre :
//   commandes-web-du-jour            lecture : RoutesCommandesWeb.Tableau (les lignes « À traiter » et les comptes des tuiles)
//   commandes-web-examiner           lecture : la commande (Tableau, commande ouverte), ses propositions (RoutesCommandesWeb.Propositions)
//                                    et ce qui ferme Valider (RoutesTraitementCommandesWeb.Preparer)
//   commandes-web-traiter            ecriture : Preparer = RoutesTraitementCommandesWeb.Preparer, LA MEME preparation que l'automate
//                                    (Serveur/Socle/EcransMain/AutomateCommandesWeb.cs, PreparerAsync), rien n'est ecrit ; Executer = le geste
//                                    Valider de l'ecran (RoutesTraitementCommandesWeb.Valider), une commande apres l'autre
//   commandes-web-mettre-en-attente  ecriture : le geste « Mettre en attente » de l'ecran ; Preparer = ses controles locaux puis LE MEME
//                                    geste en « Vérifier » (le serveur controle et annule, lot 8), Executer = le geste sans « Vérifier »
//   commandes-web-rejeter            ecriture : le geste « Rejeter » de l'ecran (le serveur previent Infogreffe par le meme courriel,
//                                    apres un rejet ecrit seulement) ; Preparer et Executer comme la mise en attente
// Les noms ont des tirets et non des points : le catalogue n'accepte que [a-z0-9-] (Pont/OutilJarvitel.cs, NomValide).
// L'automate n'est ni lance ni lu : son reglage allume ou eteint ne change rien a ces outils, et rien n'est ecrit a son nom.
// ============================================================

/// <summary>Une commande web, telle que Jarvitel la decrit.</summary>
/// <param name="Id">Son identifiant : ce que les autres outils attendent (une reference peut porter plusieurs commandes).</param>
/// <param name="Recue">Sa date de commande, jj/mm/aaaa.</param>
/// <param name="Rapprochement">Ce que le dernier passage de l'automate a trouve (un dossier, aucun, plusieurs), ou qu'il ne l'a pas encore
/// examinee : « commandes-web-traiter » rapproche a nouveau, en direct.</param>
/// <param name="Raison">Pourquoi l'automate l'a laissee a traiter, mot pour mot ; null sans passage rate.</param>
/// <param name="AutreGreffe">Le greffe a qui elle est adressee quand ce n'est pas celui-ci ; null sinon.</param>
public sealed record CommandeWebJarvitel(int Id, string Reference, string Recue, string Origine, string Famille, string Denomination, string Siren,
                                         string Rapprochement, string? Raison, string? AutreGreffe);

/// <summary>Le nombre de commandes d'une tuile de l'ecran (« Mise en attente », « Validée », « Commandes manuelles »).</summary>
public sealed record TuileCommandesWebJarvitel(string Tuile, int Nombre);

/// <summary>Ce que rend « commandes-web-du-jour ».</summary>
/// <param name="Jour">Le jour vise, jj/mm/aaaa.</param>
/// <param name="ATraiter">Les commandes a traiter recues jusqu'a ce jour inclus (le stock).</param>
/// <param name="RecuesCeJour">Celles recues ce jour-la : une PARTIE des commandes du jour, pas « les commandes du jour » (voir <see cref="ParametresDuJour"/>).</param>
/// <param name="PlusAnciennes">Celles recues avant.</param>
/// <param name="Commandes">Les commandes listees, la plus ancienne d'abord (au plus les 500 de l'ecran).</param>
public sealed record CommandesWebDuJour(string Jour, int ATraiter, int RecuesCeJour, int PlusAnciennes, CommandeWebJarvitel[] Commandes,
                                       TuileCommandesWebJarvitel[] AutresTuiles, string Resume);

/// <summary>Un dossier RCS ou un non-inscrit qu'on peut rattacher a une commande.</summary>
/// <param name="Cle">Ce que « commandes-web-traiter » (rattachements) et « commandes-web-examiner » (dossier) attendent : « D… » pour un
/// dossier RCS, « N… » pour un non-inscrit.</param>
public sealed record DossierJarvitel(string Cle, string Gestion, string Designation, string Siren, string Adresse, bool NonInscrit, bool Radie,
                                     bool ProcedureCollective);

/// <summary>Ce que Valider ferait de la commande, prepare comme l'automate (rien n'est ecrit).</summary>
/// <param name="SeValide">Rien ne manque : « commandes-web-traiter » la validerait.</param>
/// <param name="Manque">Ce qui ferme Valider, mot pour mot ; null quand elle se valide.</param>
/// <param name="Marches">Les marches de l'escalier de l'ecran, chacune avec ce qui lui manque.</param>
/// <param name="Dossier">Le dossier retenu ; null sans rattachement unique.</param>
/// <param name="Choisi">Le dossier vient du parametre « dossier », pas du rapprochement direct.</param>
/// <param name="Candidats">Les dossiers trouves par le rapprochement direct (1 pour un dossier choisi).</param>
/// <param name="Documents">Les documents delivres (hors lettre d'accompagnement).</param>
/// <param name="Envoi">Comment ils partent : au courrier, et par mail quand le greffe les envoie d'office.</param>
public sealed record PreparationJarvitel(bool SeValide, string? Manque, MarcheValider[] Marches, DossierJarvitel? Dossier, bool Choisi, int Candidats,
                                         string[] Documents, string Envoi);

/// <summary>Ce que rend « commandes-web-examiner ».</summary>
/// <param name="Etat">à traiter, en attente, validée, rejetée.</param>
/// <param name="Types">Les types d'inscription commandes (etat d'endettement), tels que l'ecran les affiche.</param>
/// <param name="Propositions">Les dossiers les plus vraisemblables (ou ceux de la recherche), le plus vraisemblable d'abord.</param>
/// <param name="Valider">Ce que Valider ferait, prepare comme l'automate.</param>
public sealed record CommandeExamineeJarvitel(CommandeWebJarvitel Commande, string Etat, string Requerant, string Email, string[] Types,
                                              string? Motif, DossierJarvitel[] Propositions, PreparationJarvitel Valider, string Resume);

/// <summary>Une commande validee par « commandes-web-traiter », et le message du serveur.</summary>
/// <param name="Avertissement">Validee, mais ses documents n'ont pas ete edites ou son mail pas demande (le message dit quoi faire).</param>
public sealed record ValidationJarvitel(int Commande, string Reference, string Dossier, string Message, bool Avertissement);

/// <summary>Une commande que le serveur a refuse de valider, et son motif.</summary>
public sealed record RefusJarvitel(int Commande, string Reference, string Motif);

/// <summary>Le bilan de « commandes-web-traiter », une fois l'agent d'accord.</summary>
public sealed record BilanTraitementJarvitel(ValidationJarvitel[] Validees, RefusJarvitel[] Refusees, string Resume);

/// <summary>Le dossier choisi pour une commande (tire de « commandes-web-examiner »).</summary>
public sealed record RattachementJarvitel(
    [Description("l'identifiant de la commande")] int Commande,
    [Description("la clé du dossier : « D… » (dossier RCS) ou « N… » (non-inscrit), donnée par commandes-web-examiner")] string Dossier);

public sealed record ParametresDuJour(
    [Description("le jour, AAAA-MM-JJ ; absent = aujourd'hui")] DateOnly? Date = null,
    [Description("faux (défaut) = les commandes du jour, c'est-à-dire tout le stock à traiter reçu jusqu'à ce jour inclus ; vrai = seulement "
                 + "celles reçues ce jour-là, quand l'agent le dit (« reçues aujourd'hui »)")]
    bool SeulementRecuesCeJour = false);

public sealed record ParametresExaminer(
    [Description("l'identifiant de la commande (« id » rendu par commandes-web-du-jour)")] int Commande,
    [Description("facultatif : la clé d'un dossier (« D… » ou « N… », donnée dans « propositions ») pour voir si Valider s'ouvre en l'y rattachant")]
    string? Dossier = null,
    [Description("facultatif : des mots pour chercher d'autres dossiers (nom, SIREN, n° de gestion, ville), comme le champ du dossier de l'écran")]
    string? Recherche = null);

public sealed record ParametresTraiter(
    [Description("les identifiants des commandes (« id » de commandes-web-du-jour) ; absent = toutes les commandes à traiter reçues jusqu'à aujourd'hui, comme l'automate")]
    int[]? Commandes = null,
    [Description("sans « commandes » : faux (défaut) = les commandes du jour, tout le stock à traiter reçu jusqu'à aujourd'hui (ce que « traite "
                 + "les commandes web du jour » demande) ; vrai = seulement celles reçues aujourd'hui, quand l'agent le dit (« reçues aujourd'hui »)")]
    bool SeulementRecuesAujourdhui = false,
    [Description("les dossiers choisis, à la place du rapprochement direct : [{\"commande\": 123, \"dossier\": \"D456\"}] ; une commande nommée ici est préparée même absente de « commandes »")]
    RattachementJarvitel[]? Rattachements = null);

public sealed record ParametresMettreEnAttente(
    [Description("l'identifiant de la commande (« id » de commandes-web-du-jour)")] int Commande,
    [Description("facultatif : le motif de la mise en attente, 500 caractères au plus")] string? Motif = null);

public sealed record ParametresRejeter(
    [Description("l'identifiant de la commande (« id » de commandes-web-du-jour)")] int Commande,
    [Description("le motif du rejet, obligatoire, 500 caractères au plus : il est communiqué au demandeur (Infogreffe le reçoit par courriel)")]
    string Motif);

public static class OutilsJarvitelCommandesWeb
{
    /// <summary>Le serveur de l'agent : <see cref="ClientServeur.Actif"/>. Le banc CommandesWebCheck y pose son serveur en memoire :
    /// <see cref="ClientServeur.Actif"/> se lit UNE fois par processus, et ce banc l'a deja lu nul (sa section 5, en demonstration).</summary>
    internal static Func<ClientServeur?> Serveur { get; set; } = () => ClientServeur.Actif;

    /// <summary>Les commandes preparees par appel de la route : une passe dure jusqu'a 0,2 s par commande (mesure de l'automate, 03/12/2026),
    /// 25 restent loin du delai d'attente de l'application (30 s).</summary>
    private const int ParAppel = 25;

    /// <summary>La longueur de CMDWB_MOTIF (TransitionsCommandeWeb.LongueurMaxMotif) : le serveur refuse au-dela.</summary>
    private const int MotifMax = TraitementCommandes.LongueurMaxMotif;

    /// <summary>La derniere ligne de la carte d'une mise en attente ou d'un rejet : le serveur a joue le geste en « Vérifier ».</summary>
    public const string VerifiePar = "Contrôles de RIG v2 vérifiés par le serveur : rien n'est écrit avant votre accord.";

    /// <summary>RejetCommandesWeb.MotifRejetRequis du serveur, au mot pres (Serveur/Socle/EcransMain/RejetCommandesWeb.cs:63).</summary>
    public const string MotifRejetRequis = "Indiquez le motif du rejet : il est communiqué au demandeur.";

    private static readonly CultureInfo Francais = CultureInfo.GetCultureInfo("fr-FR");

    // ------------------------------------------------------------------------------------------------------------- les outils

    [OutilJarvitel("commandes-web-du-jour", Description = "Les commandes web du jour du greffe : tout le stock à traiter reçu jusqu'à aujourd'hui inclus "
        + "(ou un autre jour), dont combien reçues ce jour-là et combien plus anciennes, avec référence, origine, famille, dénomination, SIREN et rapprochement ; et les comptes des autres tuiles.")]
    public static Task<CommandesWebDuJour> DuJour(ParametresDuJour parametres)
    {
        var (serveur, greffe) = Branche();
        return DuJourAsync(serveur, greffe, parametres);
    }

    [OutilJarvitel("commandes-web-examiner", Description = "Une commande web : son détail, les dossiers qu'on peut lui rattacher (propositions, avec leur clé) "
        + "et ce qui ferme Valider, préparé comme l'automate. Rien n'est écrit.")]
    public static Task<CommandeExamineeJarvitel> Examiner(ParametresExaminer parametres)
    {
        var (serveur, greffe) = Branche();
        return ExaminerAsync(serveur, greffe, parametres);
    }

    [OutilJarvitel("commandes-web-traiter", Description = "Traite des commandes web comme l'automate (rapprochement direct unique ou dossier choisi, choix "
        + "par défaut, règle de Valider) : la carte montre « je valide » et « à voir » ; une fois l'agent d'accord, Valider est joué à son nom, "
        + "une commande après l'autre.", Ecriture = true, Executer = nameof(ExecuterTraitementAsync))]
    public static Task<PlanEcriture> Traiter(ParametresTraiter parametres)
    {
        var (serveur, greffe) = Branche();
        return PreparerTraitementAsync(serveur, greffe, parametres);
    }

    [OutilJarvitel("commandes-web-mettre-en-attente", Description = "Met une commande web à traiter en attente, avec un motif facultatif, comme le "
        + "bouton de l'écran.", Ecriture = true, Executer = nameof(ExecuterMiseEnAttenteAsync))]
    public static Task<PlanEcriture> MettreEnAttente(ParametresMettreEnAttente parametres)
    {
        var (serveur, greffe) = Branche();
        return PreparerMiseEnAttenteAsync(serveur, greffe, parametres);
    }

    [OutilJarvitel("commandes-web-rejeter", Description = "Rejette une commande web à traiter ou en attente, avec son motif (obligatoire) : Infogreffe en "
        + "est prévenu par le même courriel qu'à l'écran.", Ecriture = true, Executer = nameof(ExecuterRejetAsync))]
    public static Task<PlanEcriture> Rejeter(ParametresRejeter parametres)
    {
        var (serveur, greffe) = Branche();
        return PreparerRejetAsync(serveur, greffe, parametres);
    }

    // ------------------------------------------------------------------------------------------------------------- les lectures

    internal static async Task<CommandesWebDuJour> DuJourAsync(ClientServeur serveur, string greffe, ParametresDuJour p)
    {
        var jour = (p.Date ?? DateOnly.FromDateTime(DateTime.Now)).ToDateTime(TimeOnly.MinValue);
        var stock = await TableauAsync(serveur, greffe, new RechercheCommandesWeb(TableauxCommandesWeb.ATraiter, Au: jour));
        var duJour = await TableauAsync(serveur, greffe, new RechercheCommandesWeb(TableauxCommandesWeb.ATraiter, Du: jour, Au: jour));
        int AValider(CommandesWebLues lu) => (lu.Comptes ?? []).Where(c => c.Tableau == TableauxCommandesWeb.ATraiter && c.Etat == "A").Sum(c => c.Nombre);
        var (aTraiter, duJourCompte) = (AValider(stock), AValider(duJour));
        var lues = p.SeulementRecuesCeJour ? duJour : stock;
        var commandes = lues.Lignes.Where(c => c.Etat == "A").Select(c => Decrire(c, lues.Passages)).ToArray();
        var tuiles = (stock.Comptes ?? []).Where(c => c.Tableau != TableauxCommandesWeb.ATraiter)
            .GroupBy(c => c.Tableau).Select(g => new TuileCommandesWebJarvitel(Tuile(g.Key), g.Sum(c => c.Nombre)))
            .ToList();
        foreach (var t in new[] { TableauxCommandesWeb.EnAttente, TableauxCommandesWeb.Validee, TableauxCommandesWeb.Manuelles })
            if (tuiles.All(x => x.Tuile != Tuile(t))) tuiles.Add(new TuileCommandesWebJarvitel(Tuile(t), 0));
        var ordre = new[] { TableauxCommandesWeb.EnAttente, TableauxCommandesWeb.Validee, TableauxCommandesWeb.Manuelles }.Select(Tuile).ToList();
        tuiles = [.. tuiles.OrderBy(t => ordre.IndexOf(t.Tuile))];

        var date = jour.ToString("dd/MM/yyyy", Francais);
        var attendues = p.SeulementRecuesCeJour ? duJourCompte : aTraiter;
        // Jamais « N du jour » pour les seules reçues ce jour-là : Jarvitel y lisait « les commandes du jour » de l'agent (voir ResteDuStockAsync).
        var resume = $"Les commandes web du jour : {aTraiter} à traiter reçue(s) jusqu'au {date} inclus, dont {duJourCompte} reçue(s) ce jour-là et "
                     + $"{aTraiter - duJourCompte} plus ancienne(s)."
                     + (commandes.Length < attendues ? $" Listées : les {commandes.Length} plus anciennes sur {attendues}." : "")
                     + " Autres tuiles : " + string.Join(", ", tuiles.Select(t => $"{t.Tuile} {t.Nombre}")) + ".";
        return new CommandesWebDuJour(date, aTraiter, duJourCompte, aTraiter - duJourCompte, commandes, [.. tuiles], resume);
    }

    internal static async Task<CommandeExamineeJarvitel> ExaminerAsync(ClientServeur serveur, string greffe, ParametresExaminer p)
    {
        var (c, passages) = await CommandeAsync(serveur, greffe, p.Commande);
        var proposees = await serveur.EnvoyerAsync<RecherchePropositions, EntreprisesLues>(RoutesEcransMain.Pour(RoutesCommandesWeb.Propositions, greffe),
            new RecherchePropositions(c.Siren, c.Denomination, c.NumeroGestion, (p.Recherche ?? "").Trim()));
        RattachementCommandeWeb[] rattachement = p.Dossier is { } cle ? [Rattachement(p.Commande, cle)] : [];
        var preparee = (await PreparerAsync(serveur, greffe, [p.Commande], rattachement)).Commandes.Single();
        var valider = Decrire(preparee, c);
        var resume = valider.SeValide
            ? $"{Nom(c)} se valide sur le dossier {Libelle(valider.Dossier)} : {DocumentsEnClair(preparee)} ; envoi {valider.Envoi}."
            : $"{Nom(c)} ne se valide pas encore : {valider.Manque}";
        return new CommandeExamineeJarvitel(Decrire(c, passages), Etat(c.Etat), c.Requerant, c.Email, [.. (c.Types ?? []).Select(t => t.Libelle)],
            c.Motif.Length > 0 ? c.Motif : null, [.. proposees.Lignes.Select(e => Decrire(e))], valider, resume);
    }

    // ------------------------------------------------------------------------------------------------------------- traiter

    /// <summary>Ce que l'execution de « commandes-web-traiter » relit : le serveur et le greffe de l'agent, et les commandes a valider.</summary>
    private sealed record TraitementPrepare(ClientServeur Serveur, string Greffe, CommandeAValider[] Commandes);

    private sealed record CommandeAValider(int Commande, string Reference, string Dossier, Dictionary<string, string> Valeurs);

    internal static async Task<PlanEcriture> PreparerTraitementAsync(ClientServeur serveur, string greffe, ParametresTraiter p)
    {
        var rattachements = (p.Rattachements ?? []).Select(r => Rattachement(r.Commande, r.Dossier)).ToArray();
        // Les commandes nommees, sinon le stock « À traiter » de l'ecran (la plus ancienne d'abord) ; et celles des rattachements.
        var aujourdhui = DateTime.Today;
        var lu = await TableauAsync(serveur, greffe, p.Commandes is { Length: > 0 }
            ? new RechercheCommandesWeb(TableauxCommandesWeb.ATraiter)
            : new RechercheCommandesWeb(TableauxCommandesWeb.ATraiter, Du: p.SeulementRecuesAujourdhui ? aujourdhui : null, Au: aujourdhui));
        int[] ids = p.Commandes is { Length: > 0 } nommees ? nommees : [.. lu.Lignes.Where(c => c.Etat == "A").Select(c => c.Id)];
        ids = [.. ids.Concat(rattachements.Select(r => r.Commande)).Distinct()];
        if (ids.Length == 0) return new PlanEcriture("Aucune commande web à traiter : rien n'est écrit.", []);

        var preparees = (await PreparerAsync(serveur, greffe, ids, rattachements)).Commandes;
        // Les references et denominations, pour des phrases de greffier (la preparation ne rend que la reference).
        var lues = await CommandesAsync(serveur, greffe, ids, lu);
        string Qui(CommandePreparee c) => lues.TryGetValue(c.Commande, out var l) ? Nom(l) : $"La commande {c.Commande}";

        var aValider = preparees.Where(c => c.Manque is null && c.Valeurs is not null && c.Dossier is not null).ToArray();
        var aVoir = preparees.Where(c => !aValider.Contains(c)).ToArray();
        var lignesValider = aValider.Select(c =>
            $"Je valide {Qui(c)} sur le dossier {Libelle(Decrire(c.Dossier!))}{(c.Choisi ? " (choisi)" : "")} : {DocumentsEnClair(c)} ; envoi "
            + $"{Envoi(c, lues.GetValueOrDefault(c.Commande)?.Email ?? "")}.").ToArray();
        var lignesAVoir = aVoir.Select(c => $"À voir {Qui(c)} : {c.Manque}").ToArray();
        var agent = SessionAgent.NomAgent ?? "l'agent connecté";
        var reste = await ResteDuStockAsync(serveur, greffe, ids, lues);
        if (aValider.Length == 0)
            return new PlanEcriture($"Rien à valider : {aVoir.Length} commande(s) à voir, rien n'est écrit.{reste}\n" + string.Join("\n", lignesAVoir), []);

        var resume = $"Valider {aValider.Length} commande(s) web au nom de {agent}"
                     + (aVoir.Length > 0 ? $" ; {aVoir.Length} à voir, rien n'y est écrit." : ".") + reste;
        var donnees = new TraitementPrepare(serveur, greffe,
            [.. aValider.Select(c => new CommandeAValider(c.Commande, lues.GetValueOrDefault(c.Commande)?.Reference ?? c.Reference,
                                                          c.Dossier!.Gestion, c.Valeurs!))]);
        return new PlanEcriture(resume, [.. lignesValider, .. lignesAVoir], donnees);
    }

    /// <summary>
    /// Ce qui reste du stock à traiter HORS de la demande (« Hors de cette demande, 149 autre(s) commande(s) du jour restent à traiter :
    /// 0 reçue(s) aujourd'hui, 149 plus ancienne(s). ») ; vide quand la demande le couvre.
    /// fix-ok: parcours du lot 4 (18/12/2026) : à « traite les commandes web du jour », Jarvitel n'a préparé, six fois sur six (conv-2822 à
    /// conv-2828), que les commandes reçues le jour même (« seulementDuJour » ou leurs id), et sa réponse taisait les 149 plus anciennes du
    /// stock (décision du plan : « du jour » = le stock, la réponse dit combien reçues aujourd'hui et combien plus anciennes). La sortie des
    /// outils appelait « du jour » ces seules reçues ce jour-là (« 4 du jour, 149 plus ancienne(s) », champ « duJour », paramètre
    /// « seulementDuJour ») : le même mot que l'agent pour le stock. Ce vocabulaire est donc « reçues ce jour-là » partout (avec le sens de
    /// greffe de ChatJarvitel.SensDeGreffe, trois parcours sur trois lisent ensuite le stock : conv-2830 à conv-2832), et la carte dit
    /// d'elle-même ce qui reste : le résultat, refusé ou exécuté, le porte à Autowin (retirée, CommandesWebCheck section 12 rougit).
    /// </summary>
    private static async Task<string> ResteDuStockAsync(ClientServeur serveur, string greffe, int[] ids, Dictionary<int, CommandeWebLue> lues)
    {
        var stock = await DuJourAsync(serveur, greffe, new ParametresDuJour());
        var aujourdhui = DateTime.Today;
        var prises = ids.Select(id => lues.GetValueOrDefault(id)).Where(c => c is { Etat: "A" } && c.DateCommande?.Date <= aujourdhui).ToArray();
        var recues = Math.Max(0, stock.RecuesCeJour - prises.Count(c => c!.DateCommande!.Value.Date == aujourdhui));
        var anciennes = Math.Max(0, stock.PlusAnciennes - prises.Count(c => c!.DateCommande!.Value.Date < aujourdhui));
        return recues + anciennes == 0 ? ""
            : $" Hors de cette demande, {recues + anciennes} autre(s) commande(s) du jour restent à traiter : {recues} reçue(s) aujourd'hui, "
              + $"{anciennes} plus ancienne(s).";
    }

    /// <summary>Valider, au nom de l'agent, chaque commande que la carte montrait « je valide », une apres l'autre : la meme ecriture que
    /// l'ecran (EcranGenere.EnvoyerGesteAsync sur RoutesTraitementCommandesWeb.Valider). Un refus du serveur n'arrete pas les suivantes.</summary>
    private static async Task<BilanTraitementJarvitel> ExecuterTraitementAsync(PlanEcriture plan)
    {
        var t = (TraitementPrepare)plan.Donnees!;
        var route = RoutesEcransMain.Pour(RoutesTraitementCommandesWeb.Valider, t.Greffe);
        var validees = new List<ValidationJarvitel>();
        var refusees = new List<RefusJarvitel>();
        foreach (var c in t.Commandes)
        {
            var r = await EcranGenere.EnvoyerGesteAsync(t.Serveur, t.Greffe, route,
                new GesteEcran(TypeGeste.Decider, [c.Commande.ToString(CultureInfo.InvariantCulture)], c.Valeurs) { Nom = "Valider" });
            if (r.Fait) validees.Add(new ValidationJarvitel(c.Commande, c.Reference, c.Dossier, r.Message, r.Avertissement));
            else refusees.Add(new RefusJarvitel(c.Commande, c.Reference, r.Message));
        }
        var avertis = validees.Count(v => v.Avertissement);
        var resume = $"{validees.Count} commande(s) validée(s)"
                     + (avertis > 0 ? $" (dont {avertis} sans ses documents ou son mail : voir leur message)" : "")
                     + $", {refusees.Count} refusée(s) par le serveur"
                     + (refusees.Count > 0 ? " : " + string.Join(" ; ", refusees.Select(r => $"{r.Reference} — {r.Motif}")) : "") + ".";
        return new BilanTraitementJarvitel([.. validees], [.. refusees], resume);
    }

    // ------------------------------------------------------------------------------------------------------------- attente et rejet

    /// <summary>Un geste de l'ecran prepare : ou il part, ce qu'il porte (tel que le serveur l'a verifie), et la commande qu'il vise.</summary>
    private sealed record GestePrepare(ClientServeur Serveur, string Greffe, string Route, GesteEcran Geste, int Commande, string Reference);

    internal static async Task<PlanEcriture> PreparerMiseEnAttenteAsync(ClientServeur serveur, string greffe, ParametresMettreEnAttente p)
    {
        var (c, _) = await CommandeAsync(serveur, greffe, p.Commande);
        var motif = (p.Motif ?? "").Trim();
        Verifier(c, motif, attente: true);
        return await VerifierParLeServeurAsync(c, new GestePrepare(serveur, greffe, RoutesTraitementCommandesWeb.MettreEnAttente,
                                                   Geste("Mettre en attente", c.Id, motif), c.Id, c.Reference),
            $"Mettre en attente {Nom(c)}",
            [$"Mettre en attente {Nom(c)} ({EscalierCommande.LibelleFamille(c.Famille)}, reçue le {Jour(c.DateCommande)}).",
             motif.Length > 0 ? $"Motif : « {motif} »." : "Sans motif."]);
    }

    internal static async Task<PlanEcriture> PreparerRejetAsync(ClientServeur serveur, string greffe, ParametresRejeter p)
    {
        var (c, _) = await CommandeAsync(serveur, greffe, p.Commande);
        var motif = (p.Motif ?? "").Trim();
        Verifier(c, motif, attente: false);
        return await VerifierParLeServeurAsync(c, new GestePrepare(serveur, greffe, RoutesTraitementCommandesWeb.Rejeter,
                                                   Geste("Rejeter", c.Id, motif), c.Id, c.Reference),
            $"Rejeter {Nom(c)}",
            [$"Rejeter {Nom(c)} ({EscalierCommande.LibelleFamille(c.Famille)}, reçue le {Jour(c.DateCommande)}).",
             $"Motif : « {motif} ».",
             "Le demandeur en est prévenu : Infogreffe reçoit le motif par courriel, comme depuis l'écran."]);
    }

    /// <summary>Le geste « Decider » de l'ecran sur une commande, avec son motif (ce que Pont/EcranCommandesWebBase.cs envoie).</summary>
    private static GesteEcran Geste(string nom, int commande, string motif)
        => new(TypeGeste.Decider, [commande.ToString(CultureInfo.InvariantCulture)],
               new Dictionary<string, string> { [RoutesTraitementCommandesWeb.ChampMotif] = motif }) { Nom = nom };

    /// <summary>
    /// Le second controle de Preparer (decision du lot 6, comme Pont/OutilsJarvitelEcransMain.cs) : le geste part avec « Vérifier »
    /// (GesteEcran.Verifier). Le serveur joue les controles de RIG v2 sur la base du moment (EcrivainsEcrans.JouerAsync) et annule avant
    /// d'ecrire : rien en base, rien au journal, aucun courriel (celui du rejet ne part qu'apres un geste fait, GesteFaitMain.Publier).
    /// Refuse -- la commande traitee entre-temps sur un autre poste, l'agent inconnu du greffe -- : l'erreur de l'outil porte son motif,
    /// aucune carte. Passe : la carte, et le geste verifie pour l'execution.
    /// </summary>
    private static async Task<PlanEcriture> VerifierParLeServeurAsync(CommandeWebLue c, GestePrepare g, string resume, string[] lignes)
    {
        var r = await EcranGenere.EnvoyerGesteAsync(g.Serveur, g.Greffe, RoutesEcransMain.Pour(g.Route, g.Greffe), g.Geste with { Verifier = true });
        if (!r.ControlesPasses) throw new InvalidOperationException($"{Nom(c)} : {r.Message}");
        return new PlanEcriture(resume, [.. lignes, VerifiePar], g);
    }

    private static Task<object> ExecuterMiseEnAttenteAsync(PlanEcriture plan) => JouerAsync((GestePrepare)plan.Donnees!);

    private static Task<object> ExecuterRejetAsync(PlanEcriture plan) => JouerAsync((GestePrepare)plan.Donnees!);

    /// <summary>Executer, apres le « Confirmer » de l'agent : le geste verifie, tel quel, sans « Vérifier » (EcranGenere.EnvoyerGesteAsync,
    /// comme Pont/EcranCommandesWebBase.cs) ; un refus du serveur leve avec son message : rien n'est ecrit, Autowin le lit.</summary>
    private static async Task<object> JouerAsync(GestePrepare g)
    {
        var r = await EcranGenere.EnvoyerGesteAsync(g.Serveur, g.Greffe, RoutesEcransMain.Pour(g.Route, g.Greffe), g.Geste);
        if (!r.Fait) throw new InvalidOperationException(r.Message);
        return new { commande = g.Commande, reference = g.Reference, message = r.Message, avertissement = r.Avertissement };
    }

    /// <summary>Les controles de l'ecran avant d'ouvrir la confirmation (le serveur refait les siens) : une commande a traiter se met en
    /// attente ; a traiter ou en attente, elle se rejette, avec un motif ; jamais une saisie au guichet ; le motif tient dans sa colonne.</summary>
    private static void Verifier(CommandeWebLue c, string motif, bool attente)
    {
        if (c.Origine == "MAN")
            throw new InvalidOperationException($"{Nom(c)} est une saisie au guichet : elle se traite dans son ensemble, à l'écran Commandes web.");
        if (attente && c.Etat == "T") throw new InvalidOperationException($"{Nom(c)} est déjà en attente : validez-la ou rejetez-la.");
        if (c.Etat != "A" && (attente || c.Etat != "T"))
            throw new InvalidOperationException($"{Nom(c)} n'est plus à traiter : elle est {Etat(c.Etat)}.");
        if (!attente && motif.Length == 0) throw new ArgumentException(MotifRejetRequis);
        if (motif.Length > MotifMax) throw new ArgumentException($"Le motif ne peut pas dépasser {MotifMax} caractères ({motif.Length}).");
    }

    // ------------------------------------------------------------------------------------------------------------- le serveur

    private static (ClientServeur Serveur, string Greffe) Branche()
        => (Serveur() ?? throw new InvalidOperationException(
                "Aucun serveur de RIG n'est branché : l'application montre la démonstration, elle n'a pas de commandes web du greffe."),
            SessionAgent.CodeGreffe ?? throw new InvalidOperationException("Aucun greffe n'est ouvert dans l'application de l'agent."));

    private static Task<CommandesWebLues> TableauAsync(ClientServeur serveur, string greffe, RechercheCommandesWeb recherche)
        => serveur.EnvoyerAsync<RechercheCommandesWeb, CommandesWebLues>(RoutesEcransMain.Pour(RoutesCommandesWeb.Tableau, greffe), recherche);

    /// <summary>La preparation de l'automate (RoutesTraitementCommandesWeb.Preparer), par appels de <see cref="ParAppel"/> commandes.</summary>
    private static async Task<CommandesPreparees> PreparerAsync(ClientServeur serveur, string greffe, int[] ids, RattachementCommandeWeb[] rattachements)
    {
        var route = RoutesEcransMain.Pour(RoutesTraitementCommandesWeb.Preparer, greffe);
        var preparees = new List<CommandePreparee>();
        string? imprimante = null;
        foreach (var lot in ids.Chunk(ParAppel))
        {
            var lus = await serveur.EnvoyerAsync<PreparationCommandesWeb, CommandesPreparees>(route,
                new PreparationCommandesWeb(lot, [.. rattachements.Where(r => lot.Contains(r.Commande))]));
            preparees.AddRange(lus.Commandes);
            imprimante = lus.Imprimante;
        }
        return new CommandesPreparees([.. preparees], imprimante);
    }

    /// <summary>Une commande par son identifiant, quel que soit son tableau : la commande « ouverte » du tableau de l'ecran.</summary>
    private static async Task<(CommandeWebLue Commande, PassageAutomateLu[]? Passages)> CommandeAsync(ClientServeur serveur, string greffe, int id)
    {
        var lu = await TableauAsync(serveur, greffe, new RechercheCommandesWeb(TableauxCommandesWeb.ATraiter, Ouverte: id));
        var c = lu.Lignes.Concat(lu.Enveloppes ?? []).FirstOrDefault(x => x.Id == id)
                ?? throw new ArgumentException($"Aucune commande web {id} dans le greffe {greffe} : commandes-web-du-jour donne les identifiants.");
        return (c, lu.Passages);
    }

    /// <summary>Les commandes <paramref name="ids"/> lues pour leurs phrases : celles du tableau <paramref name="lu"/> deja lu, puis les
    /// autres une par une.</summary>
    private static async Task<Dictionary<int, CommandeWebLue>> CommandesAsync(ClientServeur serveur, string greffe, int[] ids, CommandesWebLues lu)
    {
        var lues = lu.Lignes.Where(c => ids.Contains(c.Id)).ToDictionary(c => c.Id);
        foreach (var id in ids.Where(i => !lues.ContainsKey(i)))
        {
            try { lues[id] = (await CommandeAsync(serveur, greffe, id)).Commande; }
            catch (ArgumentException) { /* Inconnue : le serveur l'a deja dit dans sa preparation (HorsDeLaPasse). */ }
        }
        return lues;
    }

    private static RattachementCommandeWeb Rattachement(int commande, string cle)
    {
        var c = (cle ?? "").Trim().ToUpperInvariant();
        if (c.Length > 1 && c[0] is 'D' or 'N' && int.TryParse(c[1..], NumberStyles.None, CultureInfo.InvariantCulture, out var id))
            return new RattachementCommandeWeb(commande, id, NonInscrit: c[0] == 'N');
        throw new ArgumentException($"Dossier « {cle} » illisible pour la commande {commande} : une clé « D… » (dossier RCS) ou « N… » (non-inscrit), "
                                    + "donnée par commandes-web-examiner.");
    }

    // ------------------------------------------------------------------------------------------------------------- en clair

    private static CommandeWebJarvitel Decrire(CommandeWebLue c, PassageAutomateLu[]? passages)
    {
        var passage = passages?.LastOrDefault(x => x.Commande == c.Id);
        var rapprochement = passage switch
        {
            null => "pas encore examinée par l'automate",
            { Candidats: 0 } => "aucun dossier trouvé au dernier passage de l'automate",
            { Candidats: 1 } => "un dossier trouvé au dernier passage de l'automate",
            { Candidats: var n } => $"{n} dossiers possibles au dernier passage de l'automate",
        };
        return new CommandeWebJarvitel(c.Id, c.Reference, Jour(c.DateCommande), Origine(c.Origine), EscalierCommande.LibelleFamille(c.Famille),
                                       c.Denomination, c.Siren, rapprochement, passage is { Reussi: false } ? passage.Raison : null,
                                       c.AutreGreffe.Length > 0 ? c.AutreGreffe : null);
    }

    private static DossierJarvitel Decrire(EntrepriseLue e)
        => new(e.NonInscrit ? SessionCommandesWeb.CleNonInscrit(e.Id) : SessionCommandesWeb.CleDossier(e.Id), e.Gestion, e.Designation, e.Siren,
               string.Join(", ", new[] { e.Adresse, $"{e.CodePostal} {e.Ville}".Trim() }.Where(x => x.Length > 0)), e.NonInscrit, e.Radie,
               e.ProcedureCollective);

    private static PreparationJarvitel Decrire(CommandePreparee p, CommandeWebLue c)
        => new(p.Manque is null && p.Valeurs is not null, p.Manque, p.Marches, p.Dossier is { } d ? Decrire(d) : null, p.Choisi, p.Candidats,
               p.Documents, p.Manque is null ? Envoi(p, c.Email) : "");

    private static string Libelle(DossierJarvitel? d) => d is null ? "" : $"{d.Gestion} {d.Designation}".Trim();

    private static string Nom(CommandeWebLue c)
        => $"{(c.Reference.Length > 0 ? c.Reference : $"La commande {c.Id}")} ({(c.Denomination.Length > 0 ? c.Denomination + ", " : "")}commande {c.Id})";

    private static string DocumentsEnClair(CommandePreparee p)
        => string.Join(", ", p.Documents.Select(d => d == EscalierCommande.DocumentEtat && p.Types.Length > 0 ? $"{d} (types {string.Join(", ", p.Types)})" : d))
           + ", 1 exemplaire";

    private static string Envoi(CommandePreparee p, string email)
        => "au courrier" + (p.Envois.Length == 0 ? "" : $", et par mail à {email.Trim()} ({string.Join(", ", p.Envois.Select(e => $"{e.Document}, modèle {e.Modele}"))})");

    private static string Tuile(string tableau)
        => Enum.TryParse<TableauCommandes>(tableau, out var t) ? TraitementCommandes.Libelle(t) : tableau;

    private static string Jour(DateTime? d) => d?.ToString("dd/MM/yyyy", Francais) ?? "?";

    private static string Origine(string origine) => origine switch
    {
        "IG" => "Infogreffe",
        "SL" => "site local",
        "MAN" => "guichet",
        _ => origine,
    };

    private static string Etat(string etat) => etat switch
    {
        "A" => "à traiter",
        "T" => "en attente",
        "V" => "validée",
        "R" => "rejetée",
        "S" => "saisie au guichet",
        _ => etat,
    };
}
