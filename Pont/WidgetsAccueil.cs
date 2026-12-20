using System.Globalization;
using RigV3.Contrats.EcransMain;

namespace RigV3Desktop.Pont;

// ============================================================
// LES WIDGETS DU NOUVEL ACCUEIL (/draft conv-2689, 17/12/2026, version « Les voisins s'écartent ») : ce que chacun montre,
// et la grille de l'agent. Le rendu et le rangement sont dans web/src/accueil/nouveau/ (Widgets.tsx, grille.ts).
//
// Six widgets lisent la base du greffe. Cinq par les lectures des écrans qui existent déjà : délais (Demandes), audiences
// (Créer une audience), ordonnances à signer, dossiers ouverts par un collègue (Dossiers verrouillés), arrivées (Arrivée
// du courrier) ; les tâches de l'agent ont la leur (Serveur/Socle/EcransMain/LectureTaches.cs). Sans serveur, chacun montre
// la démonstration, marquée « exemple » ; en panne, le motif.
// Les autres (actualités, performance, favoris, équipe) viennent de ce que SessionAccueil tient déjà.
// ============================================================

/// <summary>Une ligne d'un widget.</summary>
/// <param name="Repere">Ce qui se lit à droite : « +4 j », « 14 h », « 18 déc. ».</param>
/// <param name="Gravite">3 en retard, 2 presse, 1 à faire, 0 passé ou sans objet.</param>
/// <param name="Numero">Le dossier qu'un clic ouvre ; null : le clic ouvre <paramref name="Ecran"/>.</param>
/// <param name="Heure">L'heure d'une audience du jour (10,25 = 10 h 15), pour la poser sur la journée.</param>
/// <param name="Nombre">Combien d'arrivées sur ce mode.</param>
/// <param name="Id">Ce qui reconnaît une tâche d'un jour à l'autre, pour la cocher ; vide pour les autres widgets.</param>
/// <param name="Ecran">L'écran d'une ligne sans dossier ; null : celui du widget.</param>
public sealed record LigneWidget(string Nom, string Detail, string Repere = "", int Gravite = 1, string? Numero = null, double? Heure = null, int Nombre = 0, string Id = "", string? Ecran = null);

/// <summary>Ce que montre un widget lu dans la base.</summary>
/// <param name="Mode">« serveur », « demo » (exemple), « lecture » (pas encore lu) ; tout autre mode est une panne, dite par <paramref name="Message"/>.</param>
/// <param name="Ecran">L'écran qu'ouvre son titre.</param>
public sealed record ListeWidget(string Mode, string? Message, string Ecran, int Total, LigneWidget[] Lignes)
{
    /// <summary>Les arrivées heure par heure, de 0 h à 23 h ; vide pour les autres widgets.</summary>
    public int[] Heures { get; init; } = [];
}

/// <summary>Les six lectures. Une lecture null : le profil de l'agent n'a pas cet écran, le widget ne lui est pas proposé.</summary>
public sealed record LecturesWidgets(ListeWidget? Taches, ListeWidget? Delais, ListeWidget? Audiences, ListeWidget? Ordonnances, ListeWidget? Collegues, ListeWidget? Arrivees);

/// <summary>Les widgets de l'accueil : la grille de l'agent, ses notes, et ce que la base du greffe leur donne.</summary>
/// <param name="Metier">La grille de départ choisie, ou celle que propose le service de l'agent.</param>
/// <param name="Grille">Les widgets posés ; vide tant que l'agent n'a rien rangé : la page montre la grille de départ.</param>
/// <param name="Rappel">Le jour et l'heure du rappel du pense-bête, « 2026-12-17T16:00 » ; vide sans rappel.</param>
/// <param name="Cochees">Les tâches cochées aujourd'hui.</param>
public sealed record WidgetsVue(string Metier, PlaceWidget[] Grille, string Note, string Rappel, string[] Cochees, LecturesWidgets Lectures);

/// <summary>Les lectures des widgets : quand les relancer, et ce qu'elles ont rendu.</summary>
public sealed class WidgetsAccueil
{
    /// <summary>L'accueil resté à l'écran relit toutes les deux minutes ; y revenir relit tout de suite, sauf s'il vient de lire.</summary>
    public static readonly TimeSpan Periode = TimeSpan.FromMinutes(2), Frais = TimeSpan.FromSeconds(15);

    /// <summary>D'où viennent les lectures : l'écran est-il permis au profil, et qui est l'agent. Un banc y branche la sienne.</summary>
    public Func<Func<string, bool>, string, Task<LecturesWidgets>> Source { get; init; } =
        (permis, agent) =>
        {
            // Figer la session avant de quitter le fil de la fenetre. La preparation des six requetes
            // (et en demonstration le calcul complet des listes) precede le premier await effectif.
            var serveur = ClientServeur.Actif;
            var greffe = SessionAgent.CodeGreffe;
            return Task.Run(() => LireAsync(serveur, greffe, permis, agent));
        };

    /// <summary>La dernière lecture est arrivée : l'accueil se redessine.</summary>
    public event Action? Change;

    /// <summary>La lecture en cours, ou la dernière finie.</summary>
    public Task Releve { get; private set; } = Task.CompletedTask;

    public LecturesWidgets Lectures { get; private set; } = EnAttente();

    private static LecturesWidgets EnAttente() => new(EnLecture("PROC_DEMANDE"), EnLecture("PROC_DEMANDE"), EnLecture("PROC_AUDIENCE"), EnLecture("PROC_ORDOSIGN"), EnLecture("PROC_VERROUS"), EnLecture("PROC_ARRIVEE"));

    private DateTime lue = DateTime.MinValue;
    private bool montre;
    private int versionAgent;

    private static ListeWidget EnLecture(string ecran) => new("lecture", null, ecran, 0, []);

    /// <summary>Un autre agent (login de démonstration) : ce qui a été lu n'est plus à lui.</summary>
    public void Oublier()
    {
        versionAgent++;
        lue = DateTime.MinValue;
        Releve = Task.CompletedTask;
        Lectures = EnAttente();
    }

    /// <summary>L'accueil se dessine, <paramref name="visible"/> ou sous un écran ouvert. Caché, il ne lit rien.</summary>
    public void Montrer(bool visible, Func<string, bool> permis, string agent)
    {
        var revient = visible && !montre;
        montre = visible;
        if (!visible || !Releve.IsCompleted || DateTime.UtcNow - lue < (revient ? Frais : Periode)) return;
        lue = DateTime.UtcNow;
        Releve = RelireAsync(permis, agent, versionAgent);
    }

    private async Task RelireAsync(Func<string, bool> permis, string agent, int version)
    {
        var lecture = Source(permis, agent);
        var redessiner = !lecture.IsCompleted;
        var resultat = await lecture;
        if (version != versionAgent) return;
        Lectures = resultat;
        if (redessiner) Change?.Invoke();
    }

    /// <summary>La grille de départ d'un agent, d'après le service de sa fiche RIG ; la plus complète pour qui n'en a pas (Amitel).</summary>
    public static string MetierPropose(string? service, CompteRig demonstration)
    {
        if (service is null)
        {
            return demonstration.PeutValider ? "responsable"
                : demonstration.Domaines.Contains(DomaineGed.Rcs) ? "formalites"
                : demonstration.Domaines.Contains(DomaineGed.Judiciaire) ? "tribunal" : "comptabilite";
        }
        bool Est(string mot) => service.Contains(mot, StringComparison.OrdinalIgnoreCase);
        return Est("compta") ? "comptabilite" : Est("greffier") ? "responsable" : Est("registre") || Est("endettement") ? "formalites" : "tribunal";
    }

    // ================= Les lectures =================

    /// <summary>Les six lectures ensemble. Chacune dit sa propre panne : une liste muette n'éteint pas les autres.</summary>
    public static async Task<LecturesWidgets> LireAsync(ClientServeur? serveur, string? greffe, Func<string, bool> permis, string agent)
    {
        var maintenant = serveur is null ? JeuDemo.Aujourdhui : DateTime.Today;
        Task<ListeWidget>? Si(string ecran, Func<Task<ListeWidget>> lire) => permis(ecran) ? lire() : null;
        var (taches, delais, audiences, ordonnances, collegues, arrivees) = (
            Si("PROC_DEMANDE", () => TachesAsync(serveur, greffe, agent, maintenant)), Si("PROC_DEMANDE", () => DelaisAsync(serveur, greffe, maintenant)), Si("PROC_AUDIENCE", () => AudiencesAsync(serveur, greffe, maintenant)),
            Si("PROC_ORDOSIGN", () => OrdonnancesAsync(serveur, greffe, maintenant)), Si("PROC_VERROUS", () => ColleguesAsync(serveur, greffe, agent, maintenant)),
            Si("PROC_ARRIVEE", () => ArriveesAsync(serveur, greffe, maintenant)));
        static async Task<ListeWidget?> Fin(Task<ListeWidget>? t) => t is null ? null : await t;
        return new LecturesWidgets(await Fin(taches), await Fin(delais), await Fin(audiences), await Fin(ordonnances), await Fin(collegues), await Fin(arrivees));
    }

    /// <summary>Les demandes qui attendent CET agent, la plus pressante d'abord ; puis celles que personne n'a prises.</summary>
    private static async Task<ListeWidget> TachesAsync(ClientServeur? serveur, string? greffe, string agent, DateTime jour)
    {
        var lu = await LectureEcransMain.LireAsync(serveur, greffe, "vos tâches", (s, g) => s.LireAsync<TachesLues>(RoutesEcransMain.Pour(RoutesTaches.Taches, g)));
        var v = lu.Mode != LectureEcransMain.Demo ? lu.Valeur : new TachesLues(
            [.. JeuDemo.Demandes.Where(d => d.EnCours && d.Utilisateur == agent).OrderBy(d => d.Creation2).Select(d => { var (nom, type) = Separer(d.Nom); return new TacheLue(d.Numero, nom, d.Dossier, d.Traitement, type, GestesTache.Traiter, d.Creation2); })],
            JeuDemo.Demandes.Count(d => d.EnCours && d.Utilisateur == agent));
        if (v is null) return new ListeWidget(lu.Mode, lu.Message, "PROC_DEMANDE", 0, []);

        int Age(DateTime depuis) => Math.Max(0, (int)(jour.Date - depuis.Date).TotalDays);
        LigneWidget[] lignes = [.. v.Lignes.Select(t =>
        {
            var age = Age(t.Depuis);
            var (verbe, gravite) = t.Geste switch
            {
                GestesTache.Relancer => ("À relancer", 3), GestesTache.Reprendre => ("À reprendre", 2), GestesTache.Terminer => ("À terminer", 2),
                GestesTache.Prendre => ("À prendre", age > JeuDemo.DelaiLegalJours ? 2 : 1),
                _ => ("À traiter", JeuDemo.DelaiLegalJours - age is < 0 ? 3 : JeuDemo.DelaiLegalJours - age < 2 ? 2 : 1)
            };
            return (Geste: t.Geste, age, Ligne: new LigneWidget(NomOuDossier(t.Nom, t.Dossier), t.TraitementLibelle.Length > 0 ? $"{verbe} : {t.TraitementLibelle}" : verbe, age == 0 ? "ce jour" : $"{age} j", gravite,
                t.Dossier.Length > 0 ? t.Dossier : null, Id: t.Demande, Ecran: t.Traitement == CommandesWeb ? "PROC_COMMANDES_WEB" : null));
        }).OrderBy(x => x.Geste == GestesTache.Prendre).ThenByDescending(x => x.Ligne.Gravite).ThenByDescending(x => x.age).Select(x => x.Ligne)];
        return new ListeWidget(lu.Mode, null, "PROC_DEMANDE", v.Total, lignes);
    }

    /// <summary>RIG v2 nomme certaines demandes de leurs seuls numéros (« D2632800086;D2632800087 ») : le dossier en dit plus.</summary>
    private static string NomOuDossier(string nom, string dossier)
        => dossier.Length > 0 && nom.Trim().All(c => c is 'D' or ';' or ' ' || char.IsAsciiDigit(c)) ? $"Dossier {dossier}" : nom;

    /// <summary>Les états d'une demande que le greffe doit encore traiter (libellés de ETAT_DEMANDE, EcranDemandes). Une réclamation
    /// attend le déclarant, pas le greffe.</summary>
    private static readonly string[] EtatsATraiter = ["Arrivée", "Qualifiée", "Interrompue", "En attente"];

    /// <summary>Au-delà, une demande restée ouverte est un oubli, pas un délai à tenir.</summary>
    private const int JoursRegardes = 90;

    /// <summary>Les commandes web ont leur file et leur écran (« Commandes web ») : mesurées sur la copie de RIG_DEV, elles
    /// faisaient 97 demandes ouvertes sur 106 et cachaient les formalités.</summary>
    private const string CommandesWeb = "CMD_WEB";

    /// <summary>Les demandes à traiter, la plus en retard d'abord. La date limite est celle que l'accueil compte déjà : la création
    /// et le délai légal (JeuDemo.DelaiLegalJours), le même pour toutes les demandes.</summary>
    private static async Task<ListeWidget> DelaisAsync(ClientServeur? serveur, string? greffe, DateTime jour)
    {
        static LigneWidget Ligne(string nom, string type, string dossier, int age)
        {
            var reste = JeuDemo.DelaiLegalJours - age;
            return new LigneWidget(nom, type, reste < 0 ? $"+{-reste} j" : reste == 0 ? "ce soir" : $"{reste} j", reste < 0 ? 3 : reste < 2 ? 2 : 1, dossier.Length > 0 ? dossier : null);
        }
        var lu = await LectureEcransMain.LireAsync(serveur, greffe, "les demandes à traiter", (s, g) =>
            s.EnvoyerAsync<RechercheDemandes, DemandesLues>(RoutesEcransMain.Pour(RoutesEcransMain.Demandes, g),
                new RechercheDemandes(null, null, null, DateOnly.FromDateTime(jour.AddDays(-JoursRegardes)), DateOnly.FromDateTime(jour), EtatsATraiter, false, RoutesEcransMain.Plafond)));
        if (lu.Mode == LectureEcransMain.Demo)
        {
            LigneWidget[] exemple = [.. JeuDemo.Demandes.Where(d => d.EnCours).OrderBy(d => d.Creation2).Select(d => { var (nom, type) = Separer(d.Nom); return Ligne(nom, type, d.Dossier, JeuDemo.JoursDepuis(d)); })];
            return new ListeWidget(lu.Mode, null, "PROC_DEMANDE", exemple.Length, exemple);
        }
        LigneWidget[] lignes = [.. (lu.Valeur?.Lignes ?? []).Where(d => d.Creation is not null && d.Traitement != CommandesWeb).OrderBy(d => d.Creation)
            .Select(d => Ligne(NomOuDossier(d.Nom, d.Dossier), d.TraitementLibelle, d.Dossier, (int)(jour - d.Creation!.Value.Date).TotalDays))];
        return new ListeWidget(lu.Mode, lu.Message, "PROC_DEMANDE", lignes.Length, lignes);
    }

    /// <summary>Les audiences du jour, puis les suivantes : sans audience aujourd'hui, le widget dit quand est la prochaine. Total : celles du jour.</summary>
    private static async Task<ListeWidget> AudiencesAsync(ClientServeur? serveur, string? greffe, DateTime jour)
    {
        var v = await EcranAudiences.VueAsync(serveur, greffe);
        LigneWidget[] lignes = [.. v.Lignes.Select(a =>
        {
            var date = DateTime.TryParseExact(a.Date, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var d) ? d : jour;
            var heure = TimeOnly.TryParse(a.Heure, CultureInfo.InvariantCulture, out var h) ? h : (TimeOnly?)null;
            var chambre = a.Chambre.Length > 0 && char.IsDigit(a.Chambre[0]) ? a.Chambre + " chambre" : a.Chambre;
            var ici = date.Date == jour.Date;
            string?[] detail = [ici || heure is null ? null : EnHeure(heure.Value), chambre.Length > 0 ? chambre : null, a.NbAffaires == 0 ? null : a.NbAffaires == 1 ? "1 affaire" : $"{a.NbAffaires} affaires"];
            return new LigneWidget(Objet(a.Type), string.Join(", ", detail.Where(x => x is not null)), ici ? heure is null ? "" : EnHeure(heure.Value) : QuandEst(date, jour),
                                   ici ? 2 : 1, Heure: ici ? heure?.ToTimeSpan().TotalHours : null);
        })];
        return new ListeWidget(v.Mode, v.Message, "PROC_AUDIENCE", v.Lignes.Count(a => a.Date == jour.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)), lignes);
    }

    /// <summary>Les ordonnances pas encore signées, la date prévue la plus ancienne d'abord (LecteurOrdonnancesASigner.cs).</summary>
    private static async Task<ListeWidget> OrdonnancesAsync(ClientServeur? serveur, string? greffe, DateTime jour)
    {
        var v = await EcranGenere.LignesAsync(serveur, greffe, "PROC_ORDOSIGN");
        LigneWidget[] lignes = [.. v.Lignes.Where(l => l.Etat != "Validee").Select(l =>
        {
            var bouts = l.Precisions.Split(" · ", StringSplitOptions.TrimEntries);
            DateTime? prevue = bouts.FirstOrDefault(b => b.StartsWith("prévue le ", StringComparison.Ordinal)) is { } p
                && DateTime.TryParseExact(p["prévue le ".Length..], "dd/MM/yyyy", CultureInfo.InvariantCulture, DateTimeStyles.None, out var d) ? d : null;
            var objet = bouts.FirstOrDefault(b => !b.StartsWith("Rôle ", StringComparison.Ordinal) && !b.StartsWith("prévue le ", StringComparison.Ordinal) && b != "non numérisée") ?? l.Groupe;
            // « Juge commissaire # GARAGE VIALLE » : RIG v2 écrit le demandeur, puis la société. C'est elle qu'on cherche des yeux.
            var i = l.Nom.IndexOf(" # ", StringComparison.Ordinal);
            return (Prevue: prevue, Ligne: new LigneWidget(i < 0 ? l.Nom : l.Nom[(i + 3)..], i < 0 ? objet : $"{objet}, {l.Nom[..i]}",
                prevue is { } q ? QuandEst(q, jour) : "", prevue is null ? 1 : prevue < jour.Date ? 3 : prevue == jour.Date ? 2 : 1));
        }).OrderBy(x => x.Prevue ?? DateTime.MaxValue).Select(x => x.Ligne)];
        // Les modes de l'écran généré, dits comme ceux des écrans faits main (LectureEcranMain.cs).
        return new ListeWidget(v.Mode switch { "base" => "serveur", "exemple" => LectureEcransMain.Demo, _ => v.Mode }, v.Mode == "erreur" ? v.Message : null, "PROC_ORDOSIGN", v.Mode == "erreur" ? 0 : lignes.Length, v.Mode == "erreur" ? [] : lignes);
    }

    /// <summary>Les dossiers qu'un autre tient, le plus ancien d'abord.</summary>
    private static async Task<ListeWidget> ColleguesAsync(ClientServeur? serveur, string? greffe, string agent, DateTime jour)
    {
        var v = await EcranVerrous.VerrouillesAsync(serveur, greffe, agent, moiCompris: false, jour);
        return new ListeWidget(v.Mode, v.Message, "PROC_VERROUS", v.Lignes.Length, [.. v.Lignes.Select(l =>
            new LigneWidget(Separer(l.Nom).Nom, l.Utilisateur, l.Age == 0 ? "ce jour" : $"{l.Age} j", 0, l.Dossier.Length > 0 ? l.Dossier : null))]);
    }

    /// <summary>Les arrivées du jour : heure par heure, et par mode (poste, accueil, télétransmission).</summary>
    private static async Task<ListeWidget> ArriveesAsync(ClientServeur? serveur, string? greffe, DateTime jour)
    {
        var date = DateOnly.FromDateTime(jour);
        var lu = await EcranArrivee.LireAsync(serveur, greffe, "les arrivées du jour", new RechercheArrivees(null, null, null, null, null, date, date, false, false, RoutesEcransMain.Plafond));
        (DateTime? Instant, string Mode)[] arrivees = lu.Mode == LectureEcransMain.Demo
            ? [.. JeuDemo.Arrivees.Where(a => a.Instant.Date == jour.Date).Select(a => ((DateTime?)a.Instant, a.ModeLisible))]
            : [.. (lu.Valeur?.Lignes ?? []).Select(a => (a.Instant, a.ModeLibelle))];
        var heures = new int[24];
        foreach (var a in arrivees) if (a.Instant is { } i) heures[i.Hour]++;
        return new ListeWidget(lu.Mode, lu.Message, "PROC_ARRIVEE", lu.Valeur?.Total ?? arrivees.Length,
            [.. arrivees.GroupBy(a => a.Mode).OrderByDescending(g => g.Count()).Select(g => new LigneWidget(g.Key, "", Nombre: g.Count()))]) { Heures = heures };
    }

    // ================= Les mots =================

    private static readonly CultureInfo Francais = CultureInfo.GetCultureInfo("fr-FR");

    /// <summary>« Modification - SCI DU PARC » : la société, puis l'objet. Sans tiret, tout est le nom.</summary>
    private static (string Nom, string Objet) Separer(string nom)
    {
        var i = nom.IndexOf(" - ", StringComparison.Ordinal);
        return i < 0 ? (nom, "") : (nom[(i + 3)..].Trim(), nom[..i].Trim());
    }

    /// <summary>« 14 h », « 10 h 15 ».</summary>
    private static string EnHeure(TimeOnly h) => h.Minute == 0 ? $"{h.Hour} h" : $"{h.Hour} h {h.Minute:00}";

    /// <summary>« hier », « ce jour », « demain », sinon « 18 déc. », et l'année quand ce n'est pas la bonne.</summary>
    private static string QuandEst(DateTime date, DateTime jour) => (date.Date - jour.Date).TotalDays switch
    {
        0 => "ce jour", 1 => "demain", -1 => "hier",
        _ => date.ToString(date.Year == jour.Year || Math.Abs((date - jour).TotalDays) < 180 ? "d MMM" : "MMM yyyy", Francais)
    };

    /// <summary>« Audience de plaidoirie » se lit « Plaidoirie » sous le titre « Audiences du jour ».</summary>
    private static string Objet(string type)
    {
        var mots = type.Trim();
        foreach (var debut in (string[])["Audience de la ", "Audience de l'", "Audience du ", "Audience de ", "Audience d'"])
            if (mots.StartsWith(debut, StringComparison.OrdinalIgnoreCase) && mots.Length > debut.Length) { mots = mots[debut.Length..]; break; }
        return mots.Length == 0 ? "Audience" : char.ToUpper(mots[0], Francais) + mots[1..];
    }
}
