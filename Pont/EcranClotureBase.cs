// fix-ok: pas un correctif -- lot 11 du plan-f4fb097f (28/11/2026) : le geste « Courrier aux débiteurs » (mesuré au 28/11 : PROC_CLOT
// « geste non prouvé ») et ce qu'il relit (Id de la PC, dernier courrier) ; puis, refus du chef du 28/11 (« le courrier est secondaire »),
// le geste principal « Enrôlement sur saisine d'office » et sa relecture (records, doc, méthodes) : trois retouches d'un même ajout.
// fix-ok: pas un correctif -- lot 22 du plan-f4fb097f (28/11/2026) : écart mesuré, une seule audience pour toutes les PC et pas d'huissier à
// choisir (en-tête « NON REPRIS » d'EcritureCloture.EnrolerAsync) ; la grille d'enrôlement par liquidateur passe au serveur, l'huissier de
// la PC et la liste du répertoire en reviennent ; retouches d'un même ajout.
// fix-ok: pas un correctif -- lot 25 (plan-0b5d53ce, 04/12/2026) : AJOUT des routes « Convocations à imprimer » (mode 3) et « Liste préparatoire »
// (mode 4) et de leur aide AgirSurPcsAsync ; la relecture d'EnrolementsAsync passe par Instances (même forme, même lecture) ; aucun défaut corrigé.
using System.Globalization;
using RigV3.Contrats.EcransGeneres;
using RigV3.Contrats.EcransMain;

namespace RigV3Desktop.Pont;

/// <summary>Une ligne de l'ecran (web/src/ecrans/EcranCloture.tsx, LigneClot) ; dates aaaa-mm-jj ; vide = non lu.</summary>
/// <param name="AuForfait">PRCLL_FORFAIT_FACTURE ; null en demonstration (l'ecran garde ses forfaits d'exemple).</param>
/// <param name="Id">L'identifiant de la PC en base, que le courrier aux debiteurs envoie ; null en demonstration.</param>
/// <param name="Juges">Les juges-commissaires en mission ; null en demonstration.</param>
public sealed record LigneCloture(string Role, string Affaire, string Demandeur, string Defendeur, string Chambre, string Audience,
                                  string HeureAppel, string Classement, string LimiteExamen, bool AFacturer, string DernierCourrier,
                                  string Dossier, string NumPc, string HeureDebut, string Dirigeants, string Liquidateurs, string Forfait,
                                  string Huissier, string CodePostalVille, string ActeSaisine, string Depot, string Facturation,
                                  bool? AuForfait, int? Id = null, string[]? Juges = null);

/// <summary>Une instance de clôture enrôlée (onglet « Enrolement / requete », web/src/ecrans/EcranCloture.tsx, LigneEnrol) ; dates
/// aaaa-mm-jj, vide = non lu. Les colonnes de l'étape « Résultats » de RIG v2 (OPE_RESULTATS.cs:267-299) et ce que l'enrôlement a posé.</summary>
/// <param name="HuissierConvocation">L'huissier à qui une édition de la convocation est adressée (destinataire « HUI »), vide sinon.</param>
public sealed record LigneEnrolementCloture(int IdInstance, string Role, string Repertoire, int IdPc, string NumPc, string Demandeur,
                                            string Defendeur, string ActeSaisine, string Enrolement, string Audience, string HeureAudience,
                                            string Chambre, string Classement, string HeureAppel, string Convocation, string DateConvocation,
                                            string ExamenSurvenu, string HuissierConvocation = "");

/// <summary>
/// Une ligne de la GRILLE D'ENRÔLEMENT de RIG v2 (ultDGVEnrolement, OPE_SELECT_PC.cs:311-409), une par liquidateur des PC cochées
/// (web/src/ecrans/EcranCloture.tsx, LigneGrille) : <paramref name="Liquidateur"/> tel que la grille « Sélection PC » le nomme
/// (LigneCloture.Liquidateurs) ; la date (aaaa-mm-jj) et l'heure de son audience ; son type de classement (vide : CLOT_SO_TYPECLA) ; son heure
/// d'appel ; <paramref name="Huissier"/>, l'identifiant d'un huissier du répertoire pris pour ses PC sans huissier (vide : aucun).
/// </summary>
public sealed record LigneEnrolementSo(string Liquidateur, string? DateAudience, string? HeureAudience, string? Classement, string? HeureAppel,
                                       string? Huissier);

/// <summary>
/// La REQUÊTE d'une PC (mode 2 « Enrôlement sur requête » de RIG v2, OPE_ENROLEMENT_REQUETE.cs ; web/src/ecrans/EcranCloture.tsx, ChampsRequete) :
/// l'identifiant de la PC ; les champs de son instance (dates aaaa-mm-jj ; l'acte et la nature, leur code ; le demandeur : le numéro d'une partie
/// proposée, le n° de gestion d'un dossier RCS ou « civilité désignation ») ; son audience facultative ; les articles de sa facture (un par ligne) ;
/// <paramref name="NumPc"/>, le n° d'une PC saisi à la place de son identifiant (IdPc &lt;= 0 : une PC hors de la grille, la recherche de PC de RIG v2).
/// </summary>
public sealed record LigneRequeteCloture(int IdPc, string? Saisine, string? DateActe, string? Acte, string? Nature, string? Demandeur,
                                         string? DateAudience, string? HeureAudience, string? Classement, string? HeureAppel, string? Articles,
                                         string? NumPc = null);

/// <summary>Le résultat d'une requête du lot : sa PC et ce que son geste a donné (fait, ou refusé avec ses champs en rouge).</summary>
public sealed record ResultatRequeteCloture(int IdPc, ResultatGeste Resultat);

/// <summary>Le lot de requêtes : le résultat de chaque PC, dans l'ordre, puis celui du récapitulatif des enrôlements faits (null : aucun fait).</summary>
public sealed record LotRequetesCloture(ResultatRequeteCloture[] Lignes, ResultatGeste? Recapitulatif);

/// <summary>Les instances de clôture enrôlées lues, et d'où (Pont/LectureEcranMain.cs) ; vide en démonstration.</summary>
public sealed record VueEnrolementsCloture(string Mode, string? Message, LigneEnrolementCloture[] Lignes, int Total);

/// <summary>Ce que l'ecran Cloture affiche, et d'ou (Pont/LectureEcranMain.cs).</summary>
/// <param name="Aujourdhui">La date qui dit si une limite d'examen est depassee : la vraie en base, celle du jeu sinon.</param>
public sealed record VueCloture(string Mode, string? Message, LigneCloture[] Lignes, int Total, string Aujourdhui)
{
    /// <summary>Les huissiers du répertoire du greffe : la liste du champ « Huissier si vide dans la liste du haut » de la grille
    /// d'enrôlement (OPE_SELECT_PC.cs:407) ; vide sans serveur.</summary>
    public HuissierRepertorie[] Huissiers { get; init; } = [];
}

/// <summary>
/// L'entree de l'ecran « Cloture » (PROC_CLOT). Plan « RIG v3 100 % fonctionnel », lot 20 (27/11/2026), sur la marche du lot 17.
///
/// Branche au serveur, l'ecran montre les procedures collectives dont l'examen de cloture approche, lues dans la base du greffe
/// (Serveur/Socle/EcransMain/LectureCloture.cs : la requete de la grille « Selection PC » de RIG v2, ses filtres cites) ; les
/// dates Du / Au sont celles de RIG v2, sur la LIMITE d'examen. Ce que la base ne porte pas reste vide : chambre, audience,
/// heure et classement sont choisis par l'agent a l'enrolement dans RIG v2 (la grille d'enrolement, une ligne par liquidateur) ;
/// « Huissier » est le premier huissier de la PC (lot 22). « Dernier courrier » est celui du courrier
/// aux debiteurs (CLOT_EVE_PRO_INCITR, LectureCloture.cs). SANS serveur : mode « demo », aucune ligne (l'ecran garde ses
/// affaires d'exemple, marquees). En panne : le motif et aucune ligne.
///
/// LES GESTES (plan « RIG v3 complet, mesuré par le banc du parcours complet », lot 11, 28/11/2026), écrits par le serveur
/// (Serveur/Socle/EcransMain/EcritureCloture.cs) sur les PC cochees :
///   - le PRINCIPAL, l'« Enrôlement sur saisine d'office » (mode 1, celui que RIG v2 présélectionne depuis l'alerte, OPE_EXAMEN_CLOT.cs:
///     57-59 ; OPE_SELECT_PC.cs:1776-1899) -- <see cref="CreerEnrolementsAsync"/> : une instance de clôture par PC, son appel à l'audience
///     choisie pour le liquidateur, sa convocation, le 4CLO de la PC survenu ; relu par <see cref="EnrolementsAsync"/> (l'onglet
///     « Enrolement / requete ») ;
///   - le second, « Courrier aux debiteurs » (mode 5, OPE_SELECT_PC.cs:1761-1775) -- <see cref="EnvoyerCourrierDebiteursAsync"/>.
/// Sans serveur, rien n'est ecrit (« Démonstration »).
/// </summary>
public static partial class EcranCloture
{
    /// <summary>La phrase de RIG v2 pour une PC sans liquidateur, montree bloquee (OPE_SELECT_PC.cs:534).</summary>
    public const string SansLiquidateur = "Pas de liquidateur présent dans la procédure collective.";

    [JSInvokable("EcranCloture.Affaires")]
    public static Task<VueCloture> Affaires(string? du, string? au)
        => AffairesAsync(ClientServeur.Actif, SessionAgent.CodeGreffe, Jour(du), Jour(au));

    /// <summary>Les procedures du greffe <paramref name="greffe"/> (null serveur : la demonstration).</summary>
    public static async Task<VueCloture> AffairesAsync(ClientServeur? serveur, string? greffe, DateOnly? du, DateOnly? au)
    {
        var lu = await LectureEcransMain.LireAsync(serveur, greffe, "les procédures à clôturer", (s, g) =>
            s.EnvoyerAsync<RechercheCloture, AffairesClotureLues>(RoutesEcransMain.Pour(RoutesCloture.Affaires, g), new RechercheCloture(du, au)));
        if (lu.Mode == LectureEcransMain.Demo) return new VueCloture(lu.Mode, null, [], 0, DateDuJour());
        var aujourdhui = DateTime.Today.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        if (lu.Valeur is not { } v) return new VueCloture(lu.Mode, lu.Message, [], 0, aujourdhui);
        return new VueCloture(lu.Mode, null, [.. v.Lignes.Select(Ligne)], v.Total, aujourdhui) { Huissiers = v.Huissiers ?? [] };
    }

    /// <summary>« Courrier aux débiteurs » sur les PC <paramref name="ids"/> (les lignes cochees) ; <paramref name="facturer"/> : le bouton
    /// FACTURATION de RIG v2. Le resultat porte les PC traitees (Ids).</summary>
    [JSInvokable("EcranCloture.CourrierDebiteurs")]
    public static Task<ResultatGeste> CourrierDebiteurs(int[] ids, bool facturer)
        => EnvoyerCourrierDebiteursAsync(ClientServeur.Actif, SessionAgent.CodeGreffe, ids, facturer);

    /// <summary>Le geste sur <paramref name="serveur"/> et le greffe <paramref name="greffe"/> : sans eux, « Démonstration ».</summary>
    public static async Task<ResultatGeste> EnvoyerCourrierDebiteursAsync(ClientServeur? serveur, string? greffe, int[] ids, bool facturer)
    {
        if (serveur is null || string.IsNullOrWhiteSpace(greffe))
            return new ResultatGeste(false, $"{EcranGenere.Demonstration} : RIG n'est pas branché sur la base d'un greffe.") { SansEcrivain = true };
        return await EcranGenere.EnvoyerGesteAsync(serveur, greffe, RoutesEcransMain.Pour(RoutesCloture.CourrierDebiteurs, greffe),
            new GesteEcran(TypeGeste.Agir, [.. ids.Select(i => i.ToString(CultureInfo.InvariantCulture))],
                           new Dictionary<string, string> { [RoutesCloture.ChampFacturer] = facturer ? "oui" : "non" }) { Nom = "Courrier aux débiteurs" });
    }

    /// <summary>« Enrôlement sur saisine d'office » des PC <paramref name="ids"/> (les lignes cochees), selon la grille d'enrôlement
    /// <paramref name="lignes"/> -- une ligne par liquidateur : son audience, son classement, son heure d'appel, son huissier ;
    /// <paramref name="facturer"/> : le bouton FACTURATION de RIG v2. Le resultat porte les instances creees (Ids).</summary>
    [JSInvokable("EcranCloture.EnrolerSurSaisineOffice")]
    public static Task<ResultatGeste> EnrolerSurSaisineOffice(int[] ids, LigneEnrolementSo[] lignes, bool facturer)
        => CreerEnrolementsAsync(ClientServeur.Actif, SessionAgent.CodeGreffe, ids, lignes, facturer);

    /// <summary>Le geste sur <paramref name="serveur"/> et le greffe <paramref name="greffe"/> : sans eux, « Démonstration ». Chaque champ
    /// d'une ligne part sous la clé « liquidateur › champ » (RoutesCloture.EnrolementSo).</summary>
    public static async Task<ResultatGeste> CreerEnrolementsAsync(ClientServeur? serveur, string? greffe, int[] ids, LigneEnrolementSo[] lignes,
                                                                 bool facturer)
    {
        if (serveur is null || string.IsNullOrWhiteSpace(greffe))
            return new ResultatGeste(false, $"{EcranGenere.Demonstration} : RIG n'est pas branché sur la base d'un greffe.") { SansEcrivain = true };
        var valeurs = new Dictionary<string, string> { [RoutesCloture.ChampFacturer] = facturer ? "oui" : "non" };
        foreach (var l in lignes)
            foreach (var (champ, valeur) in new[] { (RoutesCloture.ChampDateAudience, l.DateAudience), (RoutesCloture.ChampHeureAudience, l.HeureAudience),
                                                    (RoutesCloture.ChampClassement, l.Classement), (RoutesCloture.ChampHeureAppel, l.HeureAppel),
                                                    (RoutesCloture.ChampHuissier, l.Huissier) })
                valeurs[GesteEcran.Cle(l.Liquidateur.Trim(), champ)] = valeur?.Trim() ?? "";
        return await EcranGenere.EnvoyerGesteAsync(serveur, greffe, RoutesEcransMain.Pour(RoutesCloture.EnrolementSo, greffe),
            new GesteEcran(TypeGeste.Creer, [.. ids.Select(i => i.ToString(CultureInfo.InvariantCulture))], valeurs) { Nom = "Enrôlement sur saisine d'office" });
    }

    /// <summary>« Enrôlement sur requête » (mode 2 de RIG v2) des requêtes <paramref name="lignes"/>, une par PC : <paramref name="facturer"/>, le
    /// bouton FACTURATION. Un geste par PC, chacun dans sa transaction (RIG v2 enregistre chaque requête seule, ValidationUnitaire) ; puis le
    /// récapitulatif des enrôlements faits (la validation globale, EditionsGlobales).</summary>
    [JSInvokable("EcranCloture.EnrolerSurRequete")]
    public static Task<LotRequetesCloture> EnrolerSurRequete(LigneRequeteCloture[] lignes, bool facturer)
        => EnrolerRequetesAsync(ClientServeur.Actif, SessionAgent.CodeGreffe, lignes, facturer);

    /// <summary>Le lot sur <paramref name="serveur"/> et le greffe <paramref name="greffe"/> : sans eux, « Démonstration » sur chaque ligne.
    /// Chaque champ part sous sa clé « Section › champ » (RoutesCloture.EnrolementRequete).</summary>
    public static async Task<LotRequetesCloture> EnrolerRequetesAsync(ClientServeur? serveur, string? greffe, LigneRequeteCloture[] lignes, bool facturer)
    {
        if (serveur is null || string.IsNullOrWhiteSpace(greffe))
            return new LotRequetesCloture([.. lignes.Select(l => new ResultatRequeteCloture(l.IdPc,
                new ResultatGeste(false, $"{EcranGenere.Demonstration} : RIG n'est pas branché sur la base d'un greffe.") { SansEcrivain = true }))], null);
        var resultats = new List<ResultatRequeteCloture>();
        foreach (var l in lignes)
        {
            var valeurs = new Dictionary<string, string> { [RoutesCloture.ChampFacturer] = facturer ? "oui" : "non" };
            foreach (var (section, champ, valeur) in new[]
                     {
                         (RoutesCloture.SectionRequete, RoutesCloture.ChampSaisine, l.Saisine), (RoutesCloture.SectionRequete, RoutesCloture.ChampDateActe, l.DateActe),
                         (RoutesCloture.SectionRequete, RoutesCloture.ChampActe, l.Acte), (RoutesCloture.SectionRequete, RoutesCloture.ChampNature, l.Nature),
                         (RoutesCloture.SectionRequete, RoutesCloture.ChampDemandeur, l.Demandeur),
                         (RoutesCloture.SectionAudience, RoutesCloture.ChampDateAudience, l.DateAudience),
                         (RoutesCloture.SectionAudience, RoutesCloture.ChampHeureAudience, l.HeureAudience),
                         (RoutesCloture.SectionAudience, RoutesCloture.ChampClassement, l.Classement),
                         (RoutesCloture.SectionAudience, RoutesCloture.ChampHeureAppel, l.HeureAppel),
                         // Les articles ne partent que facture demandée : sinon le texte saisi partirait sans être lu.
                         ("Facturation", "Articles", facturer ? l.Articles : null),
                     })
                if (!string.IsNullOrWhiteSpace(valeur)) valeurs[GesteEcran.Cle(section, champ)] = valeur.Trim();
            resultats.Add(new ResultatRequeteCloture(l.IdPc, await EcranGenere.EnvoyerGesteAsync(serveur, greffe,
                RoutesEcransMain.Pour(RoutesCloture.EnrolementRequete, greffe),
                new GesteEcran(TypeGeste.Creer, [l.IdPc > 0 ? l.IdPc.ToString(CultureInfo.InvariantCulture) : (l.NumPc ?? "").Trim()], valeurs)
                { Nom = "Enrôlement sur requête" })));
        }
        var instances = resultats.Where(r => r.Resultat.Fait).SelectMany(r => r.Resultat.Ids).ToArray();
        var recapitulatif = instances.Length == 0 ? null : await EcranGenere.EnvoyerGesteAsync(serveur, greffe,
            RoutesEcransMain.Pour(RoutesCloture.RecapitulatifRequetes, greffe),
            new GesteEcran(TypeGeste.Agir, instances, new Dictionary<string, string>()) { Nom = "Récapitulatif des enrôlements sur requête" });
        return new LotRequetesCloture([.. resultats], recapitulatif);
    }

    /// <summary>Les instances de clôture enrôlées (onglet « Enrolement / requete ») : <paramref name="du"/> et <paramref name="au"/> bornent
    /// la date d'enrôlement (aaaa-mm-jj ; vides : toutes).</summary>
    [JSInvokable("EcranCloture.Enrolements")]
    public static Task<VueEnrolementsCloture> Enrolements(string? du, string? au)
        => EnrolementsAsync(ClientServeur.Actif, SessionAgent.CodeGreffe, Jour(du), Jour(au));

    /// <summary>Les instances de clôture du greffe <paramref name="greffe"/> (null serveur : la demonstration, aucune ligne).</summary>
    public static async Task<VueEnrolementsCloture> EnrolementsAsync(ClientServeur? serveur, string? greffe, DateOnly? du, DateOnly? au)
    {
        var lu = await LectureEcransMain.LireAsync(serveur, greffe, "les instances de clôture enrôlées", (s, g) =>
            s.EnvoyerAsync<RechercheCloture, EnrolementsClotureLus>(RoutesEcransMain.Pour(RoutesCloture.Enrolements, g), new RechercheCloture(du, au)));
        if (lu.Valeur is not { } v) return new VueEnrolementsCloture(lu.Mode, lu.Mode == LectureEcransMain.Demo ? null : lu.Message, [], 0);
        return new VueEnrolementsCloture(lu.Mode, null, Instances(v.Lignes), v.Total);
    }

    /// <summary>Les instances « à imprimer en convocation » du greffe (mode « Convocations à imprimer » de RIG v2, OPE_RESULTATS.cs:546-600) :
    /// les instances sur requête, enrôlées depuis la livraison, sans convocation ni décision (LectureCloture.ConvocationsAImprimerAsync).</summary>
    [JSInvokable("EcranCloture.ConvocationsAImprimer")]
    public static Task<VueEnrolementsCloture> ConvocationsAImprimer()
        => ConvocationsAImprimerAsync(ClientServeur.Actif, SessionAgent.CodeGreffe);

    /// <summary>Les instances à imprimer en convocation du greffe <paramref name="greffe"/> (null serveur : la demonstration, aucune ligne).</summary>
    public static async Task<VueEnrolementsCloture> ConvocationsAImprimerAsync(ClientServeur? serveur, string? greffe)
    {
        var lu = await LectureEcransMain.LireAsync(serveur, greffe, "les convocations à imprimer", (s, g) =>
            s.EnvoyerAsync<object?, EnrolementsClotureLus>(RoutesEcransMain.Pour(RoutesCloture.ConvocationsAImprimer, g), null));
        if (lu.Valeur is not { } v) return new VueEnrolementsCloture(lu.Mode, lu.Mode == LectureEcransMain.Demo ? null : lu.Message, [], 0);
        return new VueEnrolementsCloture(lu.Mode, null, Instances(v.Lignes), v.Total);
    }

    /// <summary>« Convocations à imprimer » des instances <paramref name="ids"/> (les lignes cochées) : le mode 3 de RIG v2. Le résultat
    /// porte les instances imprimées et leur convocation (EcritureCloture.ConvoquerRequetesAsync).</summary>
    [JSInvokable("EcranCloture.ConvoquerRequetes")]
    public static Task<ResultatGeste> ConvoquerRequetes(int[] ids)
        => ConvoquerRequetesAsync(ClientServeur.Actif, SessionAgent.CodeGreffe, ids);

    /// <summary>Le geste sur <paramref name="serveur"/> et le greffe <paramref name="greffe"/> : sans eux, « Démonstration ».</summary>
    public static Task<ResultatGeste> ConvoquerRequetesAsync(ClientServeur? serveur, string? greffe, int[] ids)
        => AgirSurPcsAsync(serveur, greffe, RoutesCloture.ConvocationsRequete, ids, "Convocations à imprimer");

    /// <summary>« Liste préparatoire à l'enrôlement » des PC <paramref name="ids"/> (les lignes affichées) : le mode 4 de RIG v2, une édition à
    /// imprimer par liquidateur. Le résultat porte les listes écrites (EcritureCloture.ListePreparatoireAsync).</summary>
    [JSInvokable("EcranCloture.ListePreparatoire")]
    public static Task<ResultatGeste> ListePreparatoire(int[] ids)
        => ListePreparatoireAsync(ClientServeur.Actif, SessionAgent.CodeGreffe, ids);

    /// <summary>Le geste sur <paramref name="serveur"/> et le greffe <paramref name="greffe"/> : sans eux, « Démonstration ».</summary>
    public static Task<ResultatGeste> ListePreparatoireAsync(ClientServeur? serveur, string? greffe, int[] ids)
        => AgirSurPcsAsync(serveur, greffe, RoutesCloture.ListePreparatoire, ids, "Liste préparatoire à l'enrôlement");

    /// <summary>Un geste « Agir » sur les lignes <paramref name="ids"/>, à la route <paramref name="route"/> ; sans serveur, « Démonstration ».</summary>
    private static async Task<ResultatGeste> AgirSurPcsAsync(ClientServeur? serveur, string? greffe, string route, int[] ids, string nom)
    {
        if (serveur is null || string.IsNullOrWhiteSpace(greffe))
            return new ResultatGeste(false, $"{EcranGenere.Demonstration} : RIG n'est pas branché sur la base d'un greffe.") { SansEcrivain = true };
        return await EcranGenere.EnvoyerGesteAsync(serveur, greffe, RoutesEcransMain.Pour(route, greffe),
            new GesteEcran(TypeGeste.Agir, [.. ids.Select(i => i.ToString(CultureInfo.InvariantCulture))], new Dictionary<string, string>())
            { Nom = nom });
    }

    /// <summary>Les instances lues, à la forme de l'écran (dates aaaa-mm-jj, vide = non lu).</summary>
    private static LigneEnrolementCloture[] Instances(EnrolementClotureLu[] lignes)
    {
        static string J(DateTime? d) => d?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) ?? "";
        return [.. lignes.Select(e => new LigneEnrolementCloture(e.IdInstance, e.NumRole,
            e.NumRepGeneral, e.IdPc, e.NumPc, e.Demandeur, e.Defendeur, e.ActeSaisine, J(e.Enrolement), J(e.Audience), e.HeureAudience,
            e.Chambre, e.TypeClassement, e.HeureAppel, e.Convocation, J(e.DateConvocation), J(e.ExamenSurvenu), e.HuissierConvocation))];
    }

    private static LigneCloture Ligne(AffaireClotureLue a) => new(
        Role: a.NumPc, Affaire: a.NomAffaire, Demandeur: "", Defendeur: a.NomAffaire, Chambre: "", Audience: "", HeureAppel: "",
        Classement: "", LimiteExamen: a.LimiteExamen?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) ?? "",
        // Jamais de facture pour une PC au forfait (OPE_SELECT_PC.cs:2006). Le dernier courrier : jj/mm/aaaa, comme la grille V2 (:680).
        AFacturer: !a.AuForfait, DernierCourrier: a.DernierCourrier?.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture) ?? "",
        Dossier: a.Dossier, NumPc: a.NumPc, HeureDebut: "", Dirigeants: "",
        Liquidateurs: a.Liquidateurs.Length > 0 ? a.Liquidateurs : SansLiquidateur, Forfait: "", Huissier: a.Huissier, CodePostalVille: "",
        ActeSaisine: "", Depot: "", Facturation: "", AuForfait: a.AuForfait, Id: a.Id, Juges: a.Juges ?? []);

    private static DateOnly? Jour(string? iso)
        => DateOnly.TryParseExact(iso ?? "", "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var d) ? d : null;
}
