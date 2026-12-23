using System.Globalization;
using System.Net.Http;
using System.Text.Json;
using RigV3.Contrats.EcransGeneres;
using RigV3.Contrats.EcransMain;
using RigV3.Contrats.Socle;

namespace RigV3Desktop.Pont;

/// <summary>
/// L'ouverture de l'ecran « Commandes web » sur la base du greffe (PROC_COMMANDES_WEB). Plan « RIG v3 100 % fonctionnel », lot 20
/// (27/11/2026), sur la marche du lot 17 ; gestes ecrits et recherche du debiteur : plan « RIG v3 complet », lot 7 (28/11/2026).
///
/// Branche au serveur, la session part des commandes de la base (v2.COMMANDE_WEB, Serveur/Socle/EcransMain/LectureCommandesWeb.cs)
/// au lieu de TraitementCommandes.JeuDemoCommandes() ; les regles de l'ecran (onglets, recherche, escalier) ne changent pas.
/// SANS serveur : la demonstration, comme avant (tests/CommandesWebCheck la joue). En panne : AUCUNE commande et le motif.
/// </summary>
public static partial class EcranCommandesWeb
{
    /// <summary>Ouvre une session sur les commandes du greffe <paramref name="greffe"/> (null serveur : la demonstration).</summary>
    public static async Task<VueCommandesWeb> OuvrirAsync(ClientServeur? serveur, string? greffe)
    {
        var session = await SessionAsync(serveur, greffe);
        return session.Vue(Sessions.Ouvrir(session));
    }

    /// <summary>La session de l'ecran : les commandes du greffe <paramref name="greffe"/>, ou la demonstration sans serveur.</summary>
    private static async Task<SessionCommandesWeb> SessionAsync(ClientServeur? serveur, string? greffe)
    {
        var lu = await LireAsync(serveur, greffe, SessionCommandesWeb.Recherche(TraitementCommandes.CriteresParDefaut(), null));
        if (lu.Mode == LectureEcransMain.Demo) return new SessionCommandesWeb();
        var session = new SessionCommandesWeb([], lu.Mode, lu.Message) { GreffeConsultation = greffe };
        if (lu.Valeur is { } v) session.Charger(v);
        if (serveur is not null && greffe is not null)
        {
            await PoserEnvoisAsync(serveur, greffe, session);
            session.AutomateAllume = await LireAutomateAsync(serveur, greffe);
        }
        return session;
    }

    /// <summary>Ce que l'ecran montre pour <paramref name="recherche"/> (RoutesCommandesWeb.Tableau, LectureCommandesWeb.LireTableauAsync) :
    /// les lignes du tableau de la tuile et les comptes de toute la base.</summary>
    internal static Task<LectureEcranMain<CommandesWebLues>> LireAsync(ClientServeur? serveur, string? greffe, RechercheCommandesWeb recherche)
        => LectureEcransMain.LireAsync(serveur, greffe, "les commandes web", (s, g) =>
            s.EnvoyerAsync<RechercheCommandesWeb, CommandesWebLues>(RoutesEcransMain.Pour(RoutesCommandesWeb.Tableau, g), recherche));

    /// <summary>
    /// Un geste de l'ecran sur <paramref name="serveur"/> (null : la demonstration). Commandes lues en base : « Decider » Mettre en
    /// attente, Valider et Rejeter s'ECRIVENT par le serveur (Serveur/Socle/EcransMain/EcritureCommandesWeb.cs et RejetCommandesWeb.cs,
    /// regles de NéoRIG) puis la liste est RELUE de la base ; le rapprochement que demande un geste (choisir une commande, relancer la recherche) est cherche dans la
    /// base (<see cref="RechercherAsync"/>) ; tout autre geste se joue sur la session (Agir), ceux qui ecrivent encore y refusent
    /// (<see cref="SessionCommandesWeb.SansEcriture"/>). Plan « RIG v3 complet, mesuré par le banc du parcours complet », lot 7.
    /// </summary>
    // fix-ok: pas un correctif -- lot 7 (plan-f4fb097f) ajoute le geste ecrit par le serveur ; mesure de depart : banc
    // ParcoursCompletCheck, PROC_COMMANDES_WEB rouge « geste non prouvé » et v2.COMMANDE_WEB absente de la base du banc (28/11/2026).
    // Refus du chef (main bad949c) : Valider n'etait pas ecrit, le debiteur pas cherche en base (capture commandes-web-3).
    // fix-ok: pas un correctif -- lot 1 du plan-d8defb72 (03/12/2026) branche Rejeter (RejetEnBase, route, SansEcriture et commentaires
    // en plusieurs retouches) ; cause de depart mesuree : « Decider Rejeter » en base rendait SansEcriture, rien n'etait envoye.
    // fix-ok: pas un correctif -- lot 3 du plan-d8defb72 (03/12/2026) branche la saisie au guichet (GuichetAsync, SuivreGuichet, Charger,
    // Recue) et la recherche par elements (RechercheParElements) en plusieurs retouches ; cause de depart mesuree : NouvelleCommande,
    // EnregistrerSaisie et AnnulerSaisie rendaient SansEcriture en base, et la raison sociale etait cherchee d'un bloc (LIKE '%texte%').
    public static async Task<VueCommandesWeb> AgirAsync(ClientServeur? serveur, string? greffe, string session, string geste, JsonElement valeur)
    {
        var s = Sessions.Lire(session);
        // Les gestes d'une session passent l'un apres l'autre, dans leur ordre d'arrivee : le fil de la fenetre lance le suivant sans
        // attendre la fin du precedent (Pont/PageWeb.cs, BeginInvoke), et deux relectures croisees laisseraient a l'ecran les lignes
        // d'une frappe deja depassee.
        Interlocked.Increment(ref s.GestesEnAttente);
        await s.Verrou.WaitAsync();
        Interlocked.Decrement(ref s.GestesEnAttente);
        try
        {
            await AgirSeulAsync(serveur, greffe, session, s, geste, valeur);
            if (serveur is not null && greffe is not null) await s.ActualiserPliAsync(serveur, greffe);
            return s.Vue(session);
        }
        finally { s.Verrou.Release(); }
    }

    private static async Task AgirSeulAsync(ClientServeur? serveur, string? greffe, string session, SessionCommandesWeb s,
                                                             string geste, JsonElement valeur)
    {
        var branche = serveur is not null && !string.IsNullOrWhiteSpace(greffe);
        if (s.IntercepterDecision(geste, valeur, out var confirme)) return;
        if (branche && geste == "Edition" && await s.AgirPieceAsync(serveur!,greffe!,valeur)) return;
        if (branche && await s.LivraisonAsync(serveur!, greffe!, geste, valeur)) return;
        if (branche && geste == "LancerAutomate")
        {
            var (etat, refus, eteint) = await LancerAutomateAsync(serveur!, greffe!);
            s.AutomateLance(etat, refus, eteint);
            return;
        }
        if (branche && geste == "BasculerAutomate")
        {
            var (allume, refus) = await PoserAutomateAsync(serveur!, greffe!, valeur.ValueKind == JsonValueKind.True);
            s.AutomateBascule(allume, refus);
            return;
        }
        // « Relire » : une ecriture faite HORS de l'ecran -- par Jarvitel, confirmee par l'agent (lot 8 du plan « Jarvitel agit dans RIG »,
        // web/src/ecrans/EcranCommandesWeb.tsx) -- : la base est relue pour l'onglet, les criteres et la commande ouverte de l'ecran, qui
        // restent les siens. Sans base, rien a relire.
        if (geste == "Relire")
        {
            if (branche && s.LueEnBase)
            {
                var relue = await LireAsync(serveur, greffe, s.Recherche());
                s.Recharger(relue.Valeur, relue.Message, fermerSiExclue: false);
                await s.ControlerAsync(serveur!, greffe!, geste);
            }
            return;
        }
        if (branche && geste == "SuivreAutomate")
        {
            if (!s.SuitAutomate) return;
            var (etat, panne) = await EtatAutomateAsync(serveur!, greffe!);
            var relue = etat is { EnCours: true } ? null : await LireAsync(serveur, greffe, s.Recherche());
            s.SuivreAutomate(etat, panne, relue?.Valeur, relue?.Message);
            return;
        }
        // « Créer » de la confirmation de « Créer le non-inscrit… » (lot 3 du plan-0bad6f9f) : la route du lot 2 cree ou reprend le non-inscrit
        // (CreationNonInscritCommandesWeb.cs), il est relu par son numero, puis retenu (EcranCommandesWebPropositions.cs).
        if (branche && s.CreationEnBase(geste) is { } creation)
        {
            var r = await EcranGenere.EnvoyerGesteAsync(serveur!, greffe!, RoutesEcransMain.Pour(RoutesTraitementCommandesWeb.CreerNonInscrit, greffe!), creation);
            var cree = r.Fait ? NonInscritCree.Lire(r.Ids) : null;
            var relu = cree is not null && s.RelectureNonInscrit(cree.Numero) is { } relecture ? await ProposerAsync(serveur!, greffe!, relecture) : default;
            s.ApresCreation(r, cree, relu.Entites ?? []);
            await s.ControlerAsync(serveur!, greffe!, geste);
            return;
        }
        // La saisie au guichet (lot 3 du plan-d8defb72) : ses gestes passent par le serveur (EcranCommandesWebGuichet.cs).
        var guichet = branche && await s.GuichetAsync(serveur!, greffe!, geste, valeur);
        var (route, demande) = !branche || guichet ? (null, null)
            : s.MiseEnAttenteEnBase(geste, valeur) is { } attente ? (RoutesTraitementCommandesWeb.MettreEnAttente, attente)
            : s.ValidationEnBase(geste, valeur, confirme) is { } validation ? (RoutesTraitementCommandesWeb.Valider, validation)
            : s.RejetEnBase(geste, valeur) is { } rejet ? (RoutesTraitementCommandesWeb.Rejeter, rejet)
            : ((string?)null, (GesteEcran?)null);
        if (route is not null && demande is not null)
        {
            var r = await EcranGenere.EnvoyerGesteAsync(serveur!, greffe!, RoutesEcransMain.Pour(route, greffe!), demande);
            var relu = r.Fait ? await LireAsync(serveur, greffe, s.Recherche()) : null;
            s.ApresGeste(r, relu?.Valeur, relu?.Message);
        }
        else if (!guichet) s.Agir(geste, valeur);
        // Le tableau, sa famille ou la recherche ont change : la base est relue pour eux (lot 4 du plan-e1519f1d). La pilule et l'etiquette
        // ferment le detail de la commande qu'elles excluent. Un geste deja suivi d'un autre (une frappe rapide dans la pilule) ne relit
        // pas : l'ecran n'applique que la reponse du dernier (web/src/session.tsx), qui relira pour les criteres de ce moment.
        if (branche && s.ARelire && Volatile.Read(ref s.GestesEnAttente) == 0)
        {
            var relue = await LireAsync(serveur, greffe, s.Recherche());
            s.Recharger(relue.Valeur, relue.Message, fermerSiExclue: geste is "FiltrerRapide" or "ChoisirFamille");
        }
        if (branche) await RapprocherEtControlerAsync(serveur!, greffe!, session, s, geste);
        // Les dossiers proches (aucun trouve), ou ceux que l'agent tape dans le champ : une frappe deja suivie d'une autre ne se cherche pas.
        if (branche && s.PrendrePropositionsDemandees() is { } proposees && (proposees.Texte.Length == 0 || Volatile.Read(ref s.GestesEnAttente) == 0))
        {
            var (entites, panne) = await ProposerAsync(serveur!, greffe!, proposees);
            s.PoserPropositions(proposees, entites, panne);
        }
        s.SuivreGuichet();
    }

    private static async Task RapprocherEtControlerAsync(ClientServeur serveur, string greffe, string session, SessionCommandesWeb s, string geste)
    {
        while (true)
        {
            if (s.PrendreRechercheDemandee() is { } cherche)
                s.PoserRapprochement(await RechercherAsync(serveur, greffe, cherche.Siren, cherche.Raison));
            var rattachee = s.RattacherALOuverture();
            await s.ControlerAsync(serveur, greffe, geste);
            if (!rattachee || !s.FailliteDOffice || s.ValidationEnBase("Decider", JsonSerializer.SerializeToElement("Valider")) is not { } validation) return;
            // Une fermeture de l'écran oublie sa session, même pendant la lecture du dossier.
            if (Sessions.Lire(session) != s || Volatile.Read(ref s.GestesEnAttente) != 0) return;
            var resultat = await EcranGenere.EnvoyerGesteAsync(serveur, greffe,
                RoutesEcransMain.Pour(RoutesTraitementCommandesWeb.Valider, greffe), validation);
            var relue = resultat.Fait ? await LireAsync(serveur, greffe, s.Recherche()) : null;
            s.ApresGeste(resultat, relue?.Valeur, relue?.Message);
            geste = "Decider";
            if (!resultat.Fait)
            {
                await s.ControlerAsync(serveur, greffe, geste);
                return;
            }
        }
    }

    /// <summary>
    /// « Lancer l'automate » : une passe de l'automate des commandes web sur le greffe, LANCEE par le serveur
    /// (RoutesTraitementCommandesWeb.LancerAutomate, sans corps ; Serveur/Socle/EcransMain/AutomateCommandesWeb.cs), qui repond aussitot
    /// sans l'attendre : son etat (en cours ; <c>Lancee</c> faux quand une passe tournait deja), ou son refus (422 : eteint pour ce
    /// greffe, <c>Eteint</c>), ou le motif d'une panne. La passe ne depend plus du delai d'attente de l'application (ClientServeur, 30 s) : elle en
    /// prenait 0,2 par commande, et l'abandon de la requete l'annulait (mesure sur la copie de dev, 03/12/2026).
    /// </summary>
    private static async Task<(EtatAutomateLu? Etat, string? Refus, bool Eteint)> LancerAutomateAsync(ClientServeur serveur, string greffe)
    {
        try
        {
            return (await serveur.EnvoyerAsync<object?, EtatAutomateLu>(RoutesEcransMain.Pour(RoutesTraitementCommandesWeb.LancerAutomate, greffe), null),
                    null, false);
        }
        // 422 : la route ne refuse ainsi que l'automate eteint (RoutesTraitementCommandesWeb.LancerAutomate).
        catch (ErreurServeur e) when (e.CodeHttp == 422)
        {
            return (null, null, true);
        }
        catch (Exception e) when (e is ErreurServeur or HttpRequestException or JsonException or TaskCanceledException)
        {
            return (null, $"L'automate n'a pas été lancé : {e.Message}", false);
        }
    }

    /// <summary>La route du reglage qui allume l'automate (RoutesTraitementCommandesWeb.ReglageAutomate) : celle des reglages du greffe,
    /// la meme que lit et ecrit tout reglage -- aucune route propre a l'ecran.</summary>
    private static string RouteReglageAutomate(string greffe)
        => RoutesGreffes.Pour(RoutesGreffes.Reglage, greffe, RoutesTraitementCommandesWeb.ReglageAutomate);

    /// <summary>Allume : le reglage lu vaut « 1 », la regle de l'automate (AutomateCommandesWeb.AllumeAsync).</summary>
    private static bool Allume(ReglageGreffe r) => r.Valeur?.Trim() == RoutesTraitementCommandesWeb.AutomateAllume;

    /// <summary>L'interrupteur « Automate » a l'ouverture : le reglage du greffe lu par la route des reglages (GET), qui le rend a sa
    /// valeur par defaut tant qu'il n'a pas de ligne (Serveur/Socle/Greffes/ReglagesV3.cs) ; null s'il n'a pas pu etre lu -- l'ecran
    /// ne montre alors pas d'interrupteur, et « Lancer l'automate » dit encore s'il est eteint.</summary>
    private static async Task<bool?> LireAutomateAsync(ClientServeur serveur, string greffe)
    {
        try { return Allume(await serveur.LireAsync<ReglageGreffe>(RouteReglageAutomate(greffe))); }
        catch (Exception e) when (e is ErreurServeur or HttpRequestException or JsonException or TaskCanceledException) { return null; }
    }

    /// <summary>
    /// L'interrupteur « Automate » bascule : le reglage du greffe est ECRIT par la route des reglages (PUT, celle de tout reglage :
    /// auteur, date et geste au journal ; la premiere ecriture cree sa ligne), puis relu dans sa reponse. Refuse (le droit de
    /// modifier le greffe, ServiceDroits.PeutModifierLeGreffe) ou en panne : rien n'a change, et le motif du serveur.
    /// </summary>
    private static async Task<(bool? Allume, string? Refus)> PoserAutomateAsync(ClientServeur serveur, string greffe, bool allumer)
    {
        var valeur = allumer ? RoutesTraitementCommandesWeb.AutomateAllume : RoutesTraitementCommandesWeb.AutomateEteint;
        try
        {
            return (Allume(await serveur.ModifierAsync<SaisieReglage, ReglageGreffe>(RouteReglageAutomate(greffe),
                                                                                       new SaisieReglage(valeur, EcranDuJournal))), null);
        }
        catch (ErreurServeur e) when (e.Corps is { Length: > 0 } corps && MotifRefus(corps) is { } motif)
        {
            return (null, $"L'automate n'a pas été {(allumer ? "allumé" : "éteint")} : {motif}");
        }
        catch (Exception e) when (e is ErreurServeur or HttpRequestException or JsonException or TaskCanceledException)
        {
            return (null, $"L'automate n'a pas été {(allumer ? "allumé" : "éteint")} : {e.Message}");
        }
    }

    /// <summary>Le motif d'un refus de la route des reglages (RefusGreffe) ; null pour un corps qui n'en porte pas.</summary>
    private static string? MotifRefus(string corps)
    {
        try { return JsonSerializer.Deserialize<RefusGreffe>(corps, JsonWeb)?.Motif; }
        catch (JsonException) { return null; }
    }

    /// <summary>L'ecran que le journal des gestes note pour la bascule de l'interrupteur (SaisieReglage.Ecran), le nom que le serveur
    /// donne a cet ecran pour ses autres gestes (EcritureCommandesWeb.Ecran).</summary>
    private const string EcranDuJournal = "Commandes web";

    /// <summary>L'etat de l'automate sur le greffe (RoutesTraitementCommandesWeb.Automate), relu pendant la passe que l'ecran suit ; ou le
    /// motif d'une panne de lecture.</summary>
    private static async Task<(EtatAutomateLu? Etat, string? Panne)> EtatAutomateAsync(ClientServeur serveur, string greffe)
    {
        try
        {
            return (await serveur.LireAsync<EtatAutomateLu>(RoutesEcransMain.Pour(RoutesTraitementCommandesWeb.Automate, greffe)), null);
        }
        catch (Exception e) when (e is ErreurServeur or HttpRequestException or JsonException or TaskCanceledException)
        {
            return (null, e.Message);
        }
    }

    private static readonly JsonSerializerOptions JsonWeb = new(JsonSerializerDefaults.Web);

    /// <summary>
    /// LA RECHERCHE DU DEBITEUR (ou du dossier concerne) DANS LA BASE DU GREFFE : celle de « Réquisitions », le REQUI de RIG v2
    /// (Serveur/Socle/EcransMain/LectureEntreprisesRequi.cs, OPE_REQUI_RECHERCHE.cs:140-256 de la branche 275), que NéoRIG reprend pour
    /// son rapprochement (CibleRattachementRepository.cs:19-23, « Entonnoir du REQUI V2 (CriteresEntreprise) : SIREN, puis
    /// dénomination »). L'ordre et les messages sont ceux de l'ecran (TraitementCommandes.Rechercher, Rapprochement_* de NéoRIG) : le
    /// SIREN d'abord, puis la raison sociale ; les dossiers radies sont montres (marques), comme NéoRIG (EstRadie). NON REPRIS, nommes
    /// par LectureEntreprisesRequi.cs : les non-inscrits (le champ du dossier les cherche, lui : PropositionsCommandesWeb.cs), les
    /// etablissements secondaires, la phonetique et les mots directeurs.
    /// LA RECHERCHE PAR ELEMENTS (lot 3 du plan-d8defb72 ; PR 1951 de NéoRIG, US 2571 : SearchSyntax.cs, ElementsCase.cs) : dans la raison
    /// sociale, « + » separe des elements tous exiges, dans n'importe quel ordre ; dans un element, chaque mot est exige (contenu, casse et
    /// accents neutres), et un texte entre guillemets est exige EXACT -- ses mots entiers, dans l'ordre, cote a cote (un seul caractere qui
    /// n'est ni lettre ni chiffre entre deux). Le SIREN, un identifiant, ne se decoupe pas : ses guillemets et ses « + » sont retires
    /// (SearchSyntax.AsData), comme des donnees recues. <see cref="RechercheParElements"/>.
    /// </summary>
    internal static async Task<ResultatRapprochement> RechercherAsync(ClientServeur serveur, string greffe, string siren, string raison)
    {
        var brut = RechercheParElements.SansSyntaxe(siren);
        var chiffres = TraitementCommandes.Chiffres(brut);
        string? message = null;
        if (brut.Length > 0 && (chiffres.Length != brut.Replace(" ", "").Length || chiffres.Length > 9))
            message = $"« {brut} » n'est pas un SIREN (9 chiffres au plus) : il n'est pas utilisé.";
        else if (chiffres.Length > 0)
        {
            var (parSiren, panne) = await LireEntreprisesAsync(serveur, greffe, "", chiffres);
            if (panne is not null) return new([], panne, EnPanne: true);
            if (parSiren.Length > 0) return new(parSiren, null);
            message = $"Aucun dossier pour le SIREN {TraitementCommandes.FormaterSiren(chiffres)} : recherche par raison sociale.";
        }
        var elements = RechercheParElements.Elements(raison);
        if (elements.Count == 0)
            return new([], message ?? "Saisissez un SIREN, une raison sociale ou une adresse (voie ou ville), puis lancez la recherche.");
        // Tous les elements portent sur la meme case (la raison sociale) : la base est lue UNE fois, par le mot le plus long de la saisie
        // (le plus selectif), puis chaque terme de chaque element filtre la liste. Lire chaque element a part et croiser les listes
        // perdait les dossiers coupes par la limite d'un mot frequent (« + sarl » : mesure sur la copie de dev le 03/12/2026, SARL ALPINS
        // PRIMEURS absente des 50 premieres « SARL »). LIMITE CONNUE : cette lecture reste plafonnee a LimiteElements (500) ; un mot long
        // mais frequent peut encore couper la liste avant le filtre des autres termes.
        var termes = elements.SelectMany(e => e).ToList();
        var cherche = termes.SelectMany(t => TraitementCommandes.Normaliser(t.Texte).Split(' ', StringSplitOptions.RemoveEmptyEntries))
                            .OrderByDescending(m => m.Length).FirstOrDefault() ?? "";
        var simple = termes is [{ Exact: false } seul] && !seul.Texte.Contains(' ');
        EntiteRapprochee[] lus = [];
        if (cherche.Length > 0)
        {
            var (lu, panneNom) = await LireEntreprisesAsync(serveur, greffe, cherche, "", simple ? SessionCommandesWeb.LimiteRapprochement : LimiteElements);
            if (panneNom is not null) return new([], panneNom, EnPanne: true);
            lus = lu;
        }
        EntiteRapprochee[] parNom = [.. lus.Where(e => termes.All(t => RechercheParElements.Repond(e.Designation, t))).Take(SessionCommandesWeb.LimiteRapprochement)];
        return new(parNom, parNom.Length == 0 ? TraitementCommandes.AucunNeCorrespond : message);
    }

    /// <summary>La limite d'une recherche filtree ensuite par d'autres termes : le plafond de OPE_REQUI_RECHERCHE (LectureEntreprisesRequi.LimiteMax).</summary>
    private const int LimiteElements = 500;

    private static async Task<(EntiteRapprochee[] Entites, string? Panne)> LireEntreprisesAsync(ClientServeur serveur, string greffe, string raison,
                                                                                               string siren, int limite = SessionCommandesWeb.LimiteRapprochement)
    {
        var recherche = new RechercheEntreprises(raison, siren, "", "", "", "", InclureRadies: true, Limite: limite);
        var lu = await LectureEcransMain.LireAsync(serveur, greffe, "le débiteur", (s, g) =>
            s.EnvoyerAsync<RechercheEntreprises, EntreprisesLues>(RoutesEcransMain.Pour(RoutesRequisitions.Entreprises, g), recherche));
        return lu.Valeur is { } v ? ([.. v.Lignes.Select(SessionCommandesWeb.Entite)], null)
                                  : ([], $"La recherche du débiteur n'a pas pu être lue dans la base du greffe : {lu.Message}");
    }
}

/// <summary>
/// Ce que la session fait d'une commande LUE EN BASE (mode « serveur »).
///
/// LA LECTURE : une ligne de COMMANDE_WEB devient une CommandeRecue -- famille, etat et origine traduits comme NeoRIG
/// (FamilleCommandeWeb.cs:12-19, EtatCommandeWeb.cs:35-40, OrigineCommandeWeb.cs:16-28). Du FLUX XML de la commande (lu par le
/// serveur, LectureCommandesWeb.cs, lot 19 du plan « RIG v3 complet ») : les types d'inscription commandes, traduits en cases comme
/// le panneau de NeoRIG (DetailCommandeWebNode.cs:1224-1244, CasesTypeInscription.CasePour : <see cref="CasePour"/>) et pre-coches ;
/// les types sans case sont dits (« Types reçus sans case correspondante »), un flux illisible aussi ; l'adresse de livraison, la
/// reference client, les numeros de gestion et d'affaire, l'e-mail (l'adresse par defaut du mail des documents, lot 2 du plan-d8defb72).
/// NON LU : le sous-type.
/// Une commande validee montre le dossier auquel sa demande la rattache (<see cref="Rattachements"/>) et les EDITIONS posees dans la
/// file pour cette demande (« Ce qui a été envoyé »).
///
/// LE RAPPROCHEMENT est cherche dans la base (EcranCommandesWeb.RechercherAsync) : <see cref="Choisir"/> et
/// <see cref="RelancerRapprochement"/> le DEMANDENT (<see cref="PrendreRechercheDemandee"/>), le pont le pose
/// (<see cref="PoserRapprochement"/>). Un dossier trouve est une <see cref="EntiteRapprochee"/> (<see cref="Entite(EntrepriseLue)"/>),
/// retenu par sa cle <see cref="CleDossier"/>.
///
/// METTRE EN ATTENTE et VALIDER s'ecrivent dans la base (lot 7 du plan « RIG v3 complet », 28/11/2026) : le serveur les ecrit
/// (EcritureCommandesWeb.cs), la liste est relue. Valider part quand l'escalier est fait (le dossier retenu, le choix, l'edition) ;
/// sinon la marche qui manque ferme le geste, rien n'est envoye. REJETER aussi (lot 1 du plan « Commandes web : parité complète avec
/// NéoRIG à jour », 03/12/2026) : le serveur l'ecrit puis previent Infogreffe par courriel (RejetCommandesWeb.cs), son message dit si le
/// courriel est parti. LA SAISIE AU GUICHET aussi (lot 3 du meme plan, EcranCommandesWebGuichet.cs) : creee, annulee, validee avec ses
/// clients et sa facture par le serveur (GuichetCommandesWeb.cs). LES AUTRES GESTES QUI ECRIVENT (<see cref="GestesQuiEcrivent"/>) REFUSENT
/// si le geste arrive à la session sans être passé par sa route d'écriture.
/// </summary>
// fix-ok: pas un correctif a l'aveugle -- lot 19 (plan-f4fb097f), ecrit en plusieurs passes. Causes mesurees sur les captures du
// lot 7 : commandes-web-8, « Valider 0 / 3 » et « Aucun type d'inscription n'a été reçu » (TypesRecus jamais rempli en base : le flux
// n'etait pas lu) ; commandes-web-7, « Aucun document n'a été édité » (Envoyes jamais rempli en base, aucune edition posee).
public sealed partial class SessionCommandesWeb
{
    /// <summary>Les gestes qui modifient une commande (Agir) : refuses quand les commandes viennent de la base, sauf Mettre en
    /// attente, Valider et Rejeter (« Decider »), envoyes au serveur par EcranCommandesWeb.AgirAsync.</summary>
    internal static readonly IReadOnlySet<string> GestesQuiEcrivent = new HashSet<string>(StringComparer.Ordinal)
    {
        "Decider", "EnvoyerSansAttendre", "NouvelleCommande", "EnregistrerSaisie", "AnnulerSaisie", "EnregistrerAdresse", "RevenirAdresseRecue",
        // La saisie au guichet en base (lot 3 du plan-d8defb72) : envoyes au serveur AVANT la session (GuichetAsync) ; arrives ici, sans
        // serveur, ils refusent comme les autres. « Enregistrer la saisie » n'existe plus en base : la validation ecrit les informations saisies.
        "AjouterCommande", "OuvrirChoixClient", "ChercherClient", "RetenirInteresse", "RetenirDirigeant", "CreerClient",
        "ConfirmerAnnulerSaisie", "RetirerCommande",
    };

    /// <summary>La limite de dossiers d'une recherche du rapprochement : le plancher de OPE_REQUI_RECHERCHE
    /// (LectureEntreprisesRequi.LimiteMin).</summary>
    internal const int LimiteRapprochement = 50;

    /// <summary>
    /// La date de travail montree (recherche, types, certificats) : celle du jeu de demonstration sans serveur
    /// (TraitementCommandes.DateTravail), la date du jour quand les commandes viennent de la base.
    /// </summary>
    private string DateDeTravail
        => (EnBase ? DateOnly.FromDateTime(DateTime.Today) : TraitementCommandes.DateTravail).ToString("dd/MM/yyyy");

    /// <summary>Aucune écriture locale de substitution dans une session du serveur.</summary>
    public const string SansEcriture = "Rien n'est enregistré. Ce geste doit être effectué par le serveur de la commande.";

    /// <summary>L'etape « Types d'inscription commandés » en base, quand le flux XML de la commande n'en porte aucun (la regle commune a
    /// l'ecran et a l'automate du serveur : Metier/EscalierCommande.cs).</summary>
    public const string SansTypesRecus = EscalierCommande.SansTypesRecus;

    /// <summary>L'etape « Types d'inscription commandés » en base, quand le flux XML de la commande est mal forme.</summary>
    public const string FluxIllisible = EscalierCommande.FluxIllisible;

    /// <summary>CasesTypeInscription.CasePour : la case simple qui couvre le code RIG recu ; null sans case (Metier/EscalierCommande.cs,
    /// commune a l'automate du serveur).</summary>
    internal static string? CasePour(string code) => EscalierCommande.CasePour(code);

    /// <summary>Les types lus dans le flux de chaque commande en base (son identifiant) : leurs codes RIG font la valeur « Types » de
    /// Valider (CasesTypeInscription.TypesEdites : les types recus dont la case est restee cochee).</summary>
    private readonly Dictionary<int, TypeInscriptionLu[]> TypesLus = [];

    /// <summary>Les libelles des types recus sans case, par commande ; les commandes au flux illisible.</summary>
    private readonly Dictionary<int, string[]> TypesSansCase = [];
    private readonly HashSet<int> FluxIllisibles = [];

    /// <summary>Le dossier retenu (sa cle) a valider, en base ; vide sinon.</summary>
    private readonly Dictionary<string, EntiteRapprochee> Retenues = new(StringComparer.Ordinal);

    /// <summary>Le dossier et la demande d'une commande lue en base (le numero de sa demande, le n° de gestion qu'elle porte, le nom du
    /// dossier retenu) ; NonInscrit : c'est un non-inscrit, et son numero.</summary>
    private readonly Dictionary<int, (string Demande, string Dossier, string Nom, bool NonInscrit)> Rattachements = [];

    /// <summary>Le dernier passage de l'automate sur chaque commande lue en base qui en a un (soc.Journal, lu par le serveur) : les
    /// statistiques, les reussies et la raison des ratees ; vide en demonstration.</summary>
    private readonly Dictionary<int, PassageAutomateLu> Passages = [];

    /// <summary>L'ecran suit la passe de l'automate qu'il a lancee : il dit « passe en cours » et relit son etat (« SuivreAutomate »)
    /// jusqu'a sa fin.</summary>
    internal bool SuitAutomate { get; private set; }

    /// <summary>L'interrupteur « Automate » a cote de « Lancer l'automate » : le reglage du greffe lu a l'ouverture, puis tel que
    /// l'ecran l'a ecrit ou que le refus d'une passe l'a appris ; null sans base, ou illisible -- pas d'interrupteur.</summary>
    internal bool? AutomateAllume { get; set; }

    /// <summary>« Lancer l'automate » refuse (422) : l'automate est eteint pour ce greffe, et l'ecran dit ou l'allumer.</summary>
    public const string AutomateEteint =
        "L'automate est éteint pour ce greffe : aucune commande n'a été traitée. Pour l'allumer, basculez l'interrupteur « Automate » juste à côté de « Lancer l'automate ».";

    /// <summary>L'interrupteur vient d'allumer l'automate.</summary>
    public const string AutomateAllumeMessage =
        "Automate allumé pour ce greffe : « Lancer l'automate » et sa passe régulière valident seuls les commandes qui passent.";

    /// <summary>L'interrupteur vient d'eteindre l'automate.</summary>
    public const string AutomateEteintMessage =
        "Automate éteint pour ce greffe : il ne traite plus aucune commande, ni par « Lancer l'automate », ni par sa passe régulière.";

    /// <summary>« Lancer l'automate » : la passe est lancee, l'ecran la suit.</summary>
    public const string PasseLancee =
        "Passe de l'automate en cours sur le serveur : les tuiles et les statistiques seront relues à sa fin.";

    /// <summary>« Lancer l'automate » pendant une passe (la passe reguliere, ou lancee d'un autre poste) : aucune seconde n'est lancee.</summary>
    public const string PasseDejaEnCours =
        "Une passe de l'automate est déjà en cours sur ce greffe : aucune autre n'est lancée. Les tuiles et les statistiques seront relues à sa fin.";

    /// <summary>« Lancer l'automate » sans base : rien a traiter.</summary>
    public const string SansAutomate =
        "L'automate traite les commandes de la base du greffe : sans serveur, ces commandes d'exemple ne lui sont pas confiées.";

    /// <summary>La recherche du rapprochement qu'un geste demande, a lire en base par le pont ; null sinon.</summary>
    private (string Siren, string Raison)? RechercheDemandee;

    /// <summary>La cle d'un dossier RCS de la base dans le rapprochement.</summary>
    public static string CleDossier(int id) => "D" + id.ToString(CultureInfo.InvariantCulture);

    /// <summary>La cle d'un non-inscrit de la base : son identifiant n'est pas celui d'un dossier RCS.</summary>
    public static string CleNonInscrit(int id) => "N" + id.ToString(CultureInfo.InvariantCulture);

    /// <summary>L'identifiant en base du dossier RCS ou du non-inscrit retenu (le nombre de sa cle) ; null pour une entite de la
    /// demonstration.</summary>
    private static int? IdEnBase(EntiteRapprochee e)
        => e.Cle.StartsWith(e.NonInscrit ? 'N' : 'D') && int.TryParse(e.Cle[1..], NumberStyles.None, CultureInfo.InvariantCulture, out var id) ? id : null;

    /// <summary>Un dossier RCS ou un non-inscrit de la base (LectureEntreprisesRequi) en entite du rapprochement : son adresse, ses
    /// inscriptions, sa procedure collective et sa radiation lus par les regles de RIG v2.</summary>
    internal static EntiteRapprochee Entite(EntrepriseLue e)
    {
        var adresse = string.Join(", ", new[] { e.Adresse, $"{e.CodePostal} {e.Ville}".Trim() }.Where(x => x.Length > 0));
        return new EntiteRapprochee(e.NonInscrit ? CleNonInscrit(e.Id) : CleDossier(e.Id), e.Gestion, e.Designation, e.Siren, e.Personne, e.NonInscrit, e.Radie,
                                    e.ProcedureCollective, [new LigneEntite(TraitementCommandes.NatureSiege, adresse, e.NbInscriptions)]);
    }

    /// <summary>L'entite de cle <paramref name="cle"/> : en base, celle de la recherche ou deja retenue ; sinon la demonstration, et les
    /// non-inscrits qu'elle a crees en memoire (« Créer le non-inscrit… », EcranCommandesWebPropositions.cs).</summary>
    private EntiteRapprochee? Entite(string? cle)
    {
        if (!EnBase) return TraitementCommandes.Entite(cle) ?? CreesEnMemoire.FirstOrDefault(e => e.Cle == cle);
        if (string.IsNullOrEmpty(cle)) return null;
        return Resultat.Entites.FirstOrDefault(e => e.Cle == cle) ?? Proposes.GetValueOrDefault(cle) ?? Retenues.GetValueOrDefault(cle);
    }

    /// <summary>Les comptes de toute la base aux criteres lus (LectureCommandesWeb.LireTableauAsync) ; null sans eux.</summary>
    private CompteCommandesWebLu[]? ComptesLus;

    /// <summary>Les lignes du tableau lu, dans son ordre (les enveloppes sont aussi dans <see cref="Toutes"/>) ; null sans elles.</summary>
    private int[]? IdsDuTableau;

    /// <summary>Les criteres de la derniere lecture en base : quand l'ecran en change (tuile, etiquette, recherche), il relit.</summary>
    private CriteresCommandes? CriteresLus;

    /// <summary>Un geste a la fois sur la session (EcranCommandesWeb.AgirAsync) ; combien attendent leur tour.</summary>
    internal readonly SemaphoreSlim Verrou = new(1, 1);
    internal int GestesEnAttente;

    /// <summary>En base, les criteres ont change depuis la derniere lecture : le pont relit (EcranCommandesWeb.AgirAsync).</summary>
    internal bool ARelire => EnBase && CriteresLus is not null && CriteresLus != Appliques;

    /// <summary>Les commandes de la session viennent de la base (une ecriture faite ailleurs se relit, geste « Relire ») ; faux en
    /// demonstration.</summary>
    internal bool LueEnBase => EnBase;

    /// <summary>Les comptes du serveur en comptes de l'ecran ; null sans base.</summary>
    private List<Compte>? ComptesEnBase() => EnBase && ComptesLus is { } lus
        ? [.. lus.Select(l => new Compte(Enum.Parse<TableauCommandes>(l.Tableau), FamilleDe(l.Famille), EtatDe(l.Etat), l.Reussi, l.Raison,
                                         l.Candidats, l.Nombre, l.AutreGreffe))]
        : null;

    /// <summary>Les lignes du tableau lu par le serveur, dans son ordre ; null sans base.</summary>
    private List<CommandeRecue>? OrdreEnBase()
    {
        if (!EnBase || IdsDuTableau is not { } ids) return null;
        var parId = Toutes.ToDictionary(c => c.Id);
        return [.. ids.Select(id => parId.GetValueOrDefault(id)).OfType<CommandeRecue>()];
    }

    /// <summary>
    /// Ce que l'ecran demande au serveur (RoutesCommandesWeb.Tableau) pour les criteres appliques : le tableau de sa tuile, son etiquette,
    /// la recherche et les criteres de la loupe (lus par Metier/RechercheParElements.cs, une seule lecture de la syntaxe) ; la commande ouverte,
    /// pour qu'elle reste lue et que le serveur dise si le filtre la garde.
    /// </summary>
    internal RechercheCommandesWeb Recherche(int? ouverte = null) => Recherche(Appliques, ouverte ?? Selection?.Id);

    internal static RechercheCommandesWeb Recherche(CriteresCommandes c, int? ouverte)
        => new((c.Tableau ?? TableauCommandes.ATraiter).ToString(), c.Famille is { } f ? int.Parse(CodeFamille(f), CultureInfo.InvariantCulture) : null,
               c.Du, c.Au, c.Siren, c.Reference, [.. RechercheParElements.Criteres(c.Texte).Select(Terme)], c.EnAttenteEnvoi, ouverte);

    /// <summary>Un critere de la loupe pour le serveur : le texte exact en ses mots, sans casse ni accents.</summary>
    private static TermeCommandesWeb Terme(CritereLoupe c) => c.Sorte == SorteCritere.Exact
        ? new(nameof(SorteCritere.Exact), string.Join(' ', RechercheParElements.MotsExacts(c.Texte)))
        : new(c.Sorte.ToString(), c.Texte, c.AussiSiren);

    /// <summary>
    /// La relecture pour de nouveaux criteres : les commandes relues remplacent celles de la session, le dossier retenu sur une commande
    /// encore a traiter reste retenu (rien n'est ecrit tant qu'elle n'est pas validee) ; la commande ouverte le reste, sauf quand
    /// <paramref name="fermerSiExclue"/> (la pilule, l'etiquette) et que le filtre l'exclut de son tableau -- son detail se ferme.
    /// Relue sans succes : le message le dit, la session garde ses lignes et relira au geste suivant.
    /// </summary>
    internal void Recharger(CommandesWebLues? lues, string? motif, bool fermerSiExclue)
    {
        if (lues is null)
        {
            Message = ($"La liste n'a pas pu être relue : {motif}", "avertissement");
            return;
        }
        var cibles = Toutes.Where(c => c.CibleRetenue.Length > 0 && !c.EstTraitee).ToDictionary(c => c.Id, c => c.CibleRetenue);
        var ouverte = Selection?.Id;
        Charger(lues);
        foreach (var c in Toutes.Where(c => !c.EstTraitee && cibles.ContainsKey(c.Id))) c.CibleRetenue = cibles[c.Id];
        if (ouverte is not { } id) return;
        if (Toutes.FirstOrDefault(c => c.Id == id) is { } relue && !(fermerSiExclue && lues.OuverteRetenue == false)) Selection = relue;
        else FermerPanneau();
    }

    /// <summary>Les commandes lues en base remplacent celles de la session, avec la demande et le dossier de chacune : les lignes du
    /// tableau, puis leurs enveloppes ; les comptes de la base et les criteres de cette lecture.</summary>
    internal void Charger(CommandesWebLues lues)
    {
        commandeDuPli = null;
        CommandeWebLue[] lignes = [.. lues.Lignes, .. lues.Enveloppes ?? []];
        CommandesLues = lignes;
        Toutes.Clear();
        Toutes.AddRange(lignes.Select(Commande));
        ComptesLus = lues.Comptes;
        IdsDuTableau = lues.Comptes is null ? null : [.. lues.Lignes.Select(l => l.Id)];
        CriteresLus = Appliques;
        Rattachements.Clear();
        TypesLus.Clear();
        TypesSansCase.Clear();
        FluxIllisibles.Clear();
        Passages.Clear();
        foreach (var p in lues.Passages ?? []) Passages[p.Commande] = p;
        // Une commande au guichet garde le dossier retenu a l'ecran jusqu'a sa validation (EcranCommandesWebGuichet.cs).
        foreach (var c in Toutes.Where(c => CiblesGuichet.ContainsKey(c.Id))) c.CibleRetenue = CiblesGuichet[c.Id];
        // ... et le type que l'agent lui a choisi : la base garde celui de sa creation jusqu'a Valider.
        foreach (var c in Toutes.Where(EstGuichet)) if (FamillesGuichet.TryGetValue(c.Id, out var famille)) c.Famille = famille;
        foreach (var c in lignes)
        {
            Rattachements[c.Id] = (c.NumeroDemande, c.DossierDemande, c.NomDossier, c.DossierNonInscrit);
            TypesLus[c.Id] = c.Types ?? [];
            // Inscriptions_NonReconnus (DetailCommandeWebNode.cs:1238-1243, :1292-1295) : un type recu dont aucun code n'a de case.
            if ((c.Types ?? []).Where(t => !t.CodesRig.Any(code => CasePour(code) is not null)).Select(t => t.Libelle).ToArray()
                is { Length: > 0 } sansCase)
                TypesSansCase[c.Id] = sansCase;
            if (c.FluxIllisible) FluxIllisibles.Add(c.Id);
        }
        Rafraichir();
    }

    /// <summary>La recherche demandee par le dernier geste, une seule fois.</summary>
    internal (string Siren, string Raison)? PrendreRechercheDemandee()
    {
        var r = RechercheDemandee;
        RechercheDemandee = null;
        return r;
    }

    /// <summary>Le rapprochement lu en base pour la commande ouverte.</summary>
    internal void PoserRapprochement(ResultatRapprochement r)
    {
        Resultat = r;
        ChercherProches();
    }

    /// <summary>Le geste du serveur quand <paramref name="geste"/> met en attente la commande ouverte d'une session lue en base ;
    /// null pour tout autre geste (il se joue sur la session).</summary>
    internal GesteEcran? MiseEnAttenteEnBase(string geste, JsonElement valeur)
        => EnBase && Action(geste, valeur) == ActionCommande.MettreEnAttente && Selection is { } c
            ? new GesteEcran(TypeGeste.Decider, [c.Id.ToString(CultureInfo.InvariantCulture)],
                             new Dictionary<string, string> { [RoutesTraitementCommandesWeb.ChampMotif] = MotifSaisi }) { Nom = "Mettre en attente" }
            : null;

    /// <summary>
    /// La confirmation de la bande ouverte est-elle fermée ? En démonstration, tant que la décision est refusée (TraitementCommandes.Refus :
    /// le motif manque pour un rejet). En base, celle du REJET suit le bouton « Rejeter… », comme dans NéoRIG (CommandesWebViewModel.cs:3028
    /// et :3042, TransitionsCommandeWeb.EstAutorisee : une commande à traiter ou en attente, sans regarder le motif) : sans motif, le serveur
    /// refuse avec le message de NéoRIG (<see cref="RejetEnBase"/>).
    /// </summary>
    private bool ConfirmationFermee(CommandeRecue c, ActionCommande bande)
        => EnBase && bande == ActionCommande.Rejeter
            ? c.Etat is not (EtatCommande.ATraiter or EtatCommande.EnAttente)
            : TraitementCommandes.Refus(c, bande, MotifSaisi) is not null;

    /// <summary>
    /// Le geste du serveur quand <paramref name="geste"/> REJETTE la commande ouverte d'une session lue en base, avec le motif saisi ;
    /// null pour tout autre geste. Sans motif, il part aussi, comme l'écran de NéoRIG appelle son service (CommandesWebViewModel.cs:2340-2342) :
    /// le serveur le refuse avec le message de NéoRIG (RejetCommandesWeb.MotifRejetRequis), rien n'est écrit. Lot 1 du plan « Commandes
    /// web : parité complète avec NéoRIG à jour ».
    /// </summary>
    internal GesteEcran? RejetEnBase(string geste, JsonElement valeur)
        => EnBase && Action(geste, valeur) == ActionCommande.Rejeter && Selection is { } c
            ? new GesteEcran(TypeGeste.Decider, [c.Id.ToString(CultureInfo.InvariantCulture)],
                             new Dictionary<string, string> { [RoutesTraitementCommandesWeb.ChampMotif] = MotifSaisi }) { Nom = "Rejeter" }
            : null;

    /// <summary>Le geste du serveur quand <paramref name="geste"/> est « Créer » de la confirmation ouverte sur une commande lue en base qui se
    /// cree (EcranCommandesWebPropositions.cs, ACreer) ; null sinon -- rien ne part.</summary>
    internal GesteEcran? CreationEnBase(string geste)
        => EnBase && geste == "CreerNonInscrit" && ACreer() is { } c
            ? new GesteEcran(TypeGeste.Creer, [c.Id.ToString(CultureInfo.InvariantCulture)], new Dictionary<string, string>()) { Nom = "Créer le non-inscrit" }
            : null;

    /// <summary>La recherche qui relit le non-inscrit cree ou repris par son numero : celle du champ du dossier (RoutesCommandesWeb.Propositions),
    /// comme « Sélectionner le NI » de NéoRIG le cherche par son numero (ActionsNonInscritRapprochement.cs) ; null sans commande choisie.</summary>
    internal RecherchePropositions? RelectureNonInscrit(string numero)
        => Selection is { } c ? new RecherchePropositions(c.Siren, c.Denomination, c.NumeroGestion, numero) : null;

    /// <summary>
    /// Apres « Créer » en base : refuse, le message de NéoRIG reste dans l'encart, rien n'est retenu ; cree ou repris, le non-inscrit relu par
    /// sa cle dans <paramref name="relus"/> est retenu -- absent de la relecture, celui que la commande decrit (sa denomination, son SIREN,
    /// l'adresse de l'entreprise de son flux : ce que la route a ecrit) --, et l'agent lit les phrases de NéoRIG, les constantes que la route
    /// rend elle aussi (NonInscritCree, le contrat commun : le pont ne voit pas Serveur/), la creation suivie de celle qui la retient
    /// (EcranCommandesWebPropositions.cs, MessageCreation).
    /// </summary>
    internal void ApresCreation(ResultatGeste r, NonInscritCree? cree, EntiteRapprochee[] relus)
    {
        CreationOuverte = false;
        if (Selection is not { } c) return;
        if (cree is null)
        {
            // Fait sans dire quel non-inscrit (une reponse hors contrat) : rien n'est retenu au hasard.
            RefusCreation = r.Fait ? $"{r.Message} Le serveur n'a pas dit quel non-inscrit : cherchez-le à nouveau." : r.Message;
            return;
        }
        var cle = CleNonInscrit(cree.Id);
        var nonInscrit = relus.FirstOrDefault(e => e.Cle == cle)
            ?? new EntiteRapprochee(cle, cree.Numero, c.Denomination.Trim(), TraitementCommandes.Chiffres(c.Siren), "PM", NonInscrit: true, Radie: false,
                                    ProcedureCollective: false, [new LigneEntite(TraitementCommandes.NatureSiege, c.AdresseEntreprise?.EnUneLigne ?? "", 0)]);
        RetenirCree(nonInscrit, cree);
    }

    /// <summary>
    /// Le geste du serveur quand <paramref name="geste"/> valide la commande ouverte d'une session lue en base ET que son escalier
    /// est fait (un dossier RCS ou un non-inscrit retenu, le choix, l'edition) ; null sinon -- Agir dit alors la marche qui manque, rien n'est envoye.
    /// </summary>
    internal GesteEcran? ValidationEnBase(string geste, JsonElement valeur, bool confirme = false)
        => EnBase && (confirme || Action(geste, valeur) == ActionCommande.Valider) && Selection is { } c
           && (!SurCertificat(c) || decision?.ConfirmationRequise == confirme)
           && BlocageValider(c, DocumentsEnCours(c)) is null && Entite(c.CibleRetenue) is { } cible && IdEnBase(cible) is { } id
            ? new GesteEcran(TypeGeste.Decider, [c.Id.ToString(CultureInfo.InvariantCulture)], ValeursValidation(c, cible, id, confirme)) { Nom = "Valider" }
            : null;

    /// <summary>
    /// Ce que Valider envoie : le dossier (ou le non-inscrit) retenu, et LE CHOIX dont le serveur compose les documents a editer (lot 19 du plan, comme
    /// l'ecran de NeoRIG passe ses documents a TraiterCommandeWebService.ValiderAsync) -- un etat d'endettement : les codes RIG des types
    /// recus dont la case est restee cochee (CasesTypeInscription.TypesEdites, CasesTypeInscription.cs:79-104) et la quantite ;
    /// pour les certificats, le choix contrôlé et sa version.
    /// </summary>
    private Dictionary<string, string> ValeursValidation(CommandeRecue c, EntiteRapprochee cible, int id, bool confirme)
    {
        var valeurs = Cible(cible, id);
        switch (TraitementCommandes.Groupe(c.Famille))
        {
            case FamilleCommande.EtatEndettement:
                valeurs[RoutesTraitementCommandesWeb.ChampTypes] = string.Join(",", (TypesLus.GetValueOrDefault(c.Id) ?? [])
                    .SelectMany(t => t.CodesRig).Where(code => CasePour(code) is { } k && TypesCoches.Contains(k)).Distinct(StringComparer.OrdinalIgnoreCase));
                valeurs[RoutesTraitementCommandesWeb.ChampQuantite] = QuantiteInscriptions.ToString(CultureInfo.InvariantCulture);
                break;
            case FamilleCommande.Faillite:
            case FamilleCommande.NonOpposition:
                AjouterChoix(c, valeurs);
                valeurs[ChampsDecisionCommandeWeb.Version] = decision!.Version;
                if (confirme) valeurs[ChampsDecisionCommandeWeb.Confirmation] = "1";
                break;
        }
        AjouterEnvois(valeurs, c);
        return valeurs;
    }

    private static ActionCommande? Action(string geste, JsonElement valeur)
        => geste == "Decider" && valeur.ValueKind == JsonValueKind.String && Enum.TryParse<ActionCommande>(valeur.GetString(), out var a) ? a : null;

    /// <summary>
    /// Apres un geste ecrit par le serveur : refuse, son message (la bande reste ouverte, le motif saisi aussi) ; fait, les commandes
    /// <paramref name="relues"/> dans la base remplacent celles de la session et la suivante s'ouvre, comme Decider en demonstration.
    /// Fait mais pas relu : le message le dit (<paramref name="motifLecture"/>).
    /// </summary>
    internal void ApresGeste(ResultatGeste r, CommandesWebLues? relues, string? motifLecture)
    {
        if (!r.Fait || Selection is not { } c)
        {
            Message = (r.Message, "avertissement");
            return;
        }
        var suivante = TraitementCommandes.Suivante(Ordre, c);
        OublierPreparation(c.Id);
        BandeOuverte = null;
        MotifSaisi = string.Empty;
        Selection = null;
        if (relues is null)
        {
            Message = ($"{r.Message} La liste n'a pas pu être relue : {motifLecture}", "avertissement");
            return;
        }
        Charger(relues);
        var texte = r.Message;
        if (suivante is not null && Ordre.FirstOrDefault(x => x.Id == suivante.Id) is { } prochaine) Choisir(prochaine);
        else texte = $"{texte} C'était la dernière commande de la liste.";
        // Fait, mais ses documents non édités ou leur mail non demandé : avertissement (CommandesWebViewModel.cs:2377-2383, :2416-2427).
        Message = (texte, r.Avertissement ? "avertissement" : "succes");
    }

    /// <summary>Apres « Lancer l'automate » : lancee (ou deja en cours), l'ecran suit la passe et dit qu'elle est en cours ; refusee
    /// parce qu'il est eteint (<paramref name="eteint"/>), l'ecran le dit, avec l'interrupteur qui l'allume, et l'interrupteur se
    /// remet sur « éteint » (un autre poste a pu l'eteindre) ; en panne, <paramref name="refus"/>.</summary>
    internal void AutomateLance(EtatAutomateLu? etat, string? refus, bool eteint = false)
    {
        if (eteint)
        {
            AutomateAllume = false;
            Message = (AutomateEteint, "avertissement");
            return;
        }
        if (etat is not { EnCours: true })
        {
            Message = (refus ?? etat?.Bilan ?? string.Empty, "avertissement");
            return;
        }
        SuitAutomate = true;
        Message = (etat.Lancee ? PasseLancee : PasseDejaEnCours, "info");
    }

    /// <summary>Apres la bascule de l'interrupteur : le reglage relu dans la reponse du serveur, et ce qu'il change ; refusee ou en
    /// panne (<paramref name="refus"/>), l'interrupteur garde sa position et l'ecran dit pourquoi.</summary>
    internal void AutomateBascule(bool? allume, string? refus)
    {
        if (allume is not { } a)
        {
            Message = (refus ?? "L'état de l'automate n'a pas pu être relu.", "avertissement");
            return;
        }
        AutomateAllume = a;
        Message = (a ? AutomateAllumeMessage : AutomateEteintMessage, a ? "succes" : "info");
    }

    /// <summary>
    /// L'etat relu de la passe suivie : encore en cours, rien ne change ; finie (ou son etat illisible, <paramref name="panne"/>), l'ecran
    /// cesse de la suivre, les commandes et les passages RELUS dans la base remplacent ceux de la session (tuiles, statistiques et tableau
    /// suivent) et le bilan de la passe s'affiche (avertissement si une commande n'a pas pu etre traitee, ou si la passe s'est arretee).
    /// La commande ouverte se ferme : elle a pu etre validee par la passe.
    /// </summary>
    internal void SuivreAutomate(EtatAutomateLu? etat, string? panne, CommandesWebLues? relues, string? motifLecture)
    {
        if (etat is { EnCours: true }) return;
        SuitAutomate = false;
        FermerPanneau();
        var (bilan, avertissement) = etat is { Bilan: { } b }
            ? (b, etat.Avertissement)
            : ($"L'état de la passe de l'automate n'a pas pu être lu ({panne ?? "aucun bilan"}) : la liste est relue de la base.", true);
        if (relues is null)
        {
            Message = ($"{bilan} La liste n'a pas pu être relue : {motifLecture}", "avertissement");
            return;
        }
        Charger(relues);
        Message = (bilan, avertissement ? "avertissement" : "succes");
    }

    /// <summary>Le debiteur d'une commande : son nom recu ; recue sans (un certificat commande par son seul SIREN) et validee en base, le
    /// nom du dossier que la validation a retenu.</summary>
    private string DebiteurDe(CommandeRecue c)
        => string.IsNullOrWhiteSpace(c.Denomination) && Rattachements.TryGetValue(c.Id, out var r) ? r.Nom : c.Denomination;

    /// <summary>La ligne « Rattachée au dossier … » (ou « au non-inscrit … ») d'une commande validee lue en base ; null sinon.</summary>
    private string? RattachementDe(CommandeRecue c)
        => EnBase && c.Etat == EtatCommande.Validee && Rattachements.TryGetValue(c.Id, out var r) && r.Dossier.Length > 0
            ? $"Rattachée au {(r.NonInscrit ? "non-inscrit" : "dossier")} {r.Dossier} · demande n° {r.Demande}" : null;

    /// <summary>L'etape « Type de certificat de non-opposition » et le cadre du controle, tant qu'aucun type n'est coche.</summary>
    public const string SansTypeCoche = EscalierCommande.SansTypeCoche;

    /// <summary>Le dossier retenu n'a pas encore de contrôle exploitable.</summary>
    public const string SansControleDelivrance = EscalierCommande.SansControleDelivrance;

    /// <summary>Une commande de la base, en CommandeRecue (les regles de l'ecran) : ses types recus en cases, ses editions de la file
    /// en documents envoyes.</summary>
    internal static CommandeRecue Commande(CommandeWebLue c)
    {
        var commande = Recue(c);
        commande.Envoyes.AddRange((c.Editions ?? []).Select(Envoye));
        return commande;
    }

    /// <summary>Une edition de la file (DEMANDE_EDITION) en document « Ce qui a été envoyé » : son libelle, son bac (le papier),
    /// ses exemplaires, et sa phase -- C, creee : elle attend le service d'edition de RIG v2.</summary>
    internal static DocumentEdite Envoye(EditionCommandeLue e)
        => new(e.Document.Length > 0 ? e.Document : e.Maquette, e.Papier == "SECURISE" ? "Sécurisé" : "Normal", e.Exemplaires,
               (e.Phase == "C" ? "file des éditions · en attente du service d'édition" : $"file des éditions · phase {e.Phase}")
               + (e.Imprimante.Length > 0 ? $" · imprimante {e.Imprimante}" : "")
               // Le mail du document (lot 2) : son modèle et son adresse, et s'il attend RIG v2 (une ligne DEMANDE_EDITION_EMAIL).
               + (e.ModeleMail.Length > 0 ? $" · par mail à {e.AdresseMail} (modèle {e.ModeleMail}{(e.Mails > 0 ? ", à envoyer par RIG v2" : ", mail non demandé")})" : "")
               // L'état d'endettement qui imprimera « AUTRES INSCRIPTIONS » (EditionEtatEndettementRequi.cs:185-193), relu en base.
               + (e.AutresInscriptions.Length > 0 ? $" · avec la mention « {e.AutresInscriptions} »" : ""));

    /// <summary>La famille d'un code CMDWB_FAMILLE (FamilleCommandeWeb.cs:12-19 de NeoRIG).</summary>
    private static FamilleCommande FamilleDe(int code) => code switch
    {
        5 => FamilleCommande.Faillite,
        11 => FamilleCommande.EtatEndettementNonInscrit,
        12 => FamilleCommande.EtatEndettementRequisition,
        13 => FamilleCommande.NonOpposition,
        _ => FamilleCommande.EtatEndettement,
    };

    /// <summary>L'etat d'une lettre CMDWB_ETAT (EtatCommandeWeb.cs:35-40 de NeoRIG) : S, la saisie au guichet pas encore enregistree
    /// (SaisirCommandeManuelleService : « la commande naît à l'état SaisieManuelle »).</summary>
    private static EtatCommande EtatDe(string lettre) => lettre switch
    {
        "T" => EtatCommande.EnAttente,
        "V" => EtatCommande.Validee,
        "R" => EtatCommande.Rejetee,
        "S" => EtatCommande.SaisieManuelle,
        _ => EtatCommande.ATraiter,
    };

    private static CommandeRecue Recue(CommandeWebLue c) => new()
    {
        Id = c.Id,
        Reference = c.Reference,
        NumeroSuivi = c.NumeroSuivi,
        Date = c.DateCommande ?? DateTime.MinValue,
        Famille = FamilleDe(c.Famille),
        Origine = c.Origine switch { "IG" => OrigineCommande.Infogreffe, "MAN" => OrigineCommande.Guichet, _ => OrigineCommande.SiteLocal },
        Etat = EtatDe(c.Etat),
        Denomination = c.Denomination,
        Siren = c.Siren,
        Requerant = c.Requerant,
        Motif = c.Motif,
        // Les cases des types recus, une fois chacune, dans l'ordre du flux ; au guichet, rien n'est recu : toutes les cases s'offrent
        // (le panneau du REQUI, CasesTypeInscription.Toutes), aucune cochee (EcranCommandesWebGuichet.cs, ChoixInitial).
        TypesRecus = c.Origine == "MAN" ? EscalierCommande.Cases()
            : [.. (c.Types ?? []).SelectMany(t => t.CodesRig).Select(CasePour).OfType<string>().Distinct(StringComparer.Ordinal)],
        AdresseLivraison = c.Livraison ?? [],
        EnvoiGroupeEnAttente = c.EnAttenteEnvoi,
        ReferenceClient = c.ReferenceClient,
        NumeroGestion = c.NumeroGestion,
        TypeProduit = c.TypeProduit,
        // DetailCommandeWebNode.cs:1783-1804 (NéoRIG 75b5223b3) : précocher le type reçu.
        // Sans flux concordant, le code de la ligne reste une proposition (FaceType).
        SousType = c.Famille == 13 && string.Equals(c.ProduitDuFlux, c.TypeProduit, StringComparison.OrdinalIgnoreCase)
            ? TraitementCommandes.SousTypeDuProduit(c.TypeProduit) : null,
        NumeroAffaire = c.NumeroAffaire,
        Email = c.Email,
        DateTraitement = c.DateTraitement,
        ValideePar = c.ValideePar,
        AutreGreffe = c.AutreGreffe,
        AdresseEntreprise = c.AdresseEntreprise,
    };
}
