using System.Globalization;
using System.Text.Json;
using RigV3.Contrats.EcransMain;

namespace RigV3Desktop.Pont;

/// <summary>Le bandeau du MODE TACHE.</summary>
/// <param name="Caches">Les champs que la tache masque (523 - les siens).</param>
public sealed record TacheFicheVue(string Code, string Titre, bool TousChamps, int Caches);

/// <summary>Le bandeau du VERROU KBIS.</summary>
/// <param name="Attente">Champs soumis a validation pour ce dossier (quand EnAttente).</param>
/// <param name="Brouillon">Champs modifies dans la demande en cours (quand EnEdition).</param>
/// <param name="DuGreffe">La demande et son destinataire viennent du serveur du greffe.</param>
public sealed record VerrouFicheVue(bool EnAttente, int Attente, bool EnEdition, int Brouillon, bool DuGreffe = false,
    bool PeutDemander = false, DemandeDossier? Demande = null, string Message = "", string Erreur = "")
{
    /// <summary>Ce que l'agent lit d'une modification gardee : revenue, corrigee entre-temps, ou empechee ; null sinon.</summary>
    public string? Reprise { get; init; }
}

/// <summary>Une etape de la frise a jauges.</summary>
/// <param name="Etat">complet, encours, partiel ou vide (suffixe de la classe rig-frise__pas--).</param>
/// <param name="Bloquants">Les obligatoires encore vides : « N requis » remplace « remplis / total ».</param>
/// <param name="Jauge">Largeur du filet de progression, en % entier (remplis * 100 / total).</param>
public sealed record PasFriseVue(int Index, string Titre, int Blocs, int Remplis, int Total,
                                 string Etat, bool Courant, int Bloquants, int Jauge);

/// <summary>La frise des etapes (affichee quand il y en a plus d'une, hors mode tache).</summary>
public sealed record FriseFicheVue(int Page, bool PrecedentInactif, bool SuivantInactif, PasFriseVue[] Pas);

/// <summary>Les trois vues de remplissage et le bouton de saisie guidee (hors mode tache).</summary>
/// <param name="Choix">0 renseignes, 1 a saisir, 2 tous (VueRemplie, VueVide, VueTout).</param>
/// <param name="GuidePossible">Faux sur un dossier du greffe en lecture seule : la saisie guidee n'a alors rien a ecrire.</param>
public sealed record RemplissageVue(int Choix, int Remplis, int ASaisir, int Total, bool AucunChamp, bool Guide, bool GuidePossible);

/// <summary>La SAISIE GUIDEE : un champ a la fois, au clavier.</summary>
/// <param name="Vide">L'etape n'a aucun champ a saisir.</param>
/// <param name="Rang">Le rang du champ courant, a partir de 1 (« champ 3 / 116 »).</param>
/// <param name="Avance">Largeur de la part qui avance, en % entier.</param>
/// <param name="Focus">Change chaque fois que le champ doit reprendre le focus (RendreFocus du .razor).</param>
public sealed record GuideVue(bool Vide, int Rang, int Total, int NbRequis, bool Requis, int PartRequis,
                              int Avance, string Etape, string Section, string Libelle, string Cle,
                              string Valeur, string Suivant, int Focus);

/// <summary>Un champ du formulaire. <paramref name="C"/> : son rang dans sa section (pour le geste « saisir »).</summary>
/// <param name="TitreColonne">L'infobulle de la cle : la COLONNE REELLE de la base quand elle est resolue.</param>
public sealed record ChampFicheVue(int C, string Libelle, string Processus, string Cle, string Valeur,
                                   string TitreColonne, bool Protege = false);

/// <summary>Un bloc repliable (une table v2). <paramref name="S"/> : son rang dans Sections.</summary>
/// <param name="Lignes">Les lignes de la base qu'il montre, chacune nommee ; vide sur la demonstration, pour une table sans ligne, et quand la
/// seule ligne decrit le dossier lui-meme (<paramref name="Champs"/> la porte).</param>
/// <param name="NbLignes">Combien la table en a pour ce dossier : un filtre peut n'en montrer qu'une partie.</param>
public sealed record SectionFicheVue(int S, string Titre, string Table, ChampFicheVue[] Champs, LigneFicheVue[] Lignes, int NbLignes);

/// <summary>Une ligne de la base : un dirigeant, un etablissement. <paramref name="L"/> : sa cle (pour le geste « saisir »).</summary>
/// <param name="Rang">A partir de 1, dans l'ordre du bloc : il ne change pas quand un filtre en cache.</param>
public sealed record LigneFicheVue(int L, int Rang, string Nom, ChampFicheVue[] Champs);

/// <summary>Ce que la fiche affiche.</summary>
/// <param name="Rappels">Les rappels que le DERNIER geste leve (toutAffiche, champModifie) ; vide hors geste.</param>
/// <param name="DuGreffe">Les valeurs sont celles de la base du greffe, pas la demonstration.</param>
/// <param name="Lignes">Les lignes lues dans la base, tous blocs confondus : le meme champ revient dans chacune.</param>
/// <param name="Absents">Les blocs et les champs que la base de ce greffe n'a pas : ils ne sont pas « a saisir ».</param>
public sealed record VueFiche(string Session, string Domaine, int Champs, int Etapes, int Blocs, string Titre,
                              string Numero, string Sources, TacheFicheVue? Tache, VerrouFicheVue? Verrou, string Filtre,
                              FriseFicheVue? Frise, RemplissageVue? Remplissage, GuideVue? Guide,
                              bool LectureSeule, SectionFicheVue[] Sections, string[] Rappels, bool DuGreffe, int Lignes,
                              string[] Absents);

/// <summary>Les parametres de la coquille, a chaque rendu de l'accueil.</summary>
public sealed record ParametresFiche(string Numero, string Domaine, string Titre, SectionInfoDossier[] Sections,
                                     string[] Sources, RecetteTache? Recette, int LigneCourante,
                                     AccueilEtat? Etat, bool Verrou)
{
    /// <summary>Un dossier du greffe : ce que sa base a rendu (Pont/DossierDuGreffeInformations.cs) ; null sur la demonstration.</summary>
    public InformationsDossierLues? Lues { get; init; }
    public CircuitDossier? Circuit { get; init; }
    public Func<GesteDossier, Task<InformationsDossierDemande>>? Transmettre { get; init; }
    /// <summary>L'affaire et la branche sous lesquelles la modification commencee est gardee (Pont/PlanTravailSaisies.cs) ; null : elle ne l'est pas.</summary>
    public string? ContexteSaisie { get; init; }
}

/// <summary>
/// Pont de « Informations du dossier » (web/src/composants/FicheInformationsDossier.tsx).
///
/// Ecran A SESSION, ouverte par la COQUILLE (Components/FicheInformationsDossier.razor) :
/// la fiche ecrit dans l'etat VIVANT de l'accueil (AccueilEtat : trace des
/// modifications), un objet qui ne traverse pas vers JavaScript. La
/// coquille ouvre la session avec ses parametres (<see cref="Ouvrir"/>), les lui
/// repasse a chaque rendu (<see cref="Parametrer"/>), et la ferme quand la fiche
/// quitte l'ecran. React lit la vue et remonte chaque geste par les deux methodes
/// [JSInvokable] ; les rappels que le geste leve (ChampModifie, ToutAffiche)
/// reviennent dans la vue, et React les remonte a la coquille.
/// </summary>
public static class FicheInformationsDossier
{
    internal static readonly SessionsEcran<SessionFicheInformationsDossier> Sessions = new();

    /// <summary>Appele par la coquille a son premier rendu.</summary>
    public static string Ouvrir(ParametresFiche parametres)
        => Sessions.Ouvrir(new SessionFicheInformationsDossier(parametres));

    /// <summary>
    /// Appele par la coquille a chaque rendu de l'accueil. Rend vrai si ce que la
    /// fiche affiche a pu changer depuis la derniere vue servie (un parametre, ou
    /// la trace du dossier ecrite ailleurs) : la coquille le signale alors a React.
    /// </summary>
    public static bool Parametrer(string session, ParametresFiche parametres)
        => Sessions.Lire(session).Parametrer(parametres);

    [JSInvokable("FicheInformationsDossier.Vue")]
    public static VueFiche Vue(string session) => Sessions.Lire(session).Vue(session, []);

    [JSInvokable("FicheInformationsDossier.Agir")]
    public static async Task<VueFiche> AgirAsync(string session, string geste, JsonElement valeur)
    {
        var s = Sessions.Lire(session);
        if (!s.GesteServeur(geste)) return Agir(session, geste, valeur);
        await s.TransmettreAsync(geste);
        return s.Vue(session, []);
    }

    public static VueFiche Agir(string session, string geste, JsonElement valeur)
    {
        var s = Sessions.Lire(session);
        var rappels = s.Agir(geste, valeur);
        return s.Vue(session, rappels);
    }

    /// <summary>Une frappe dans une case que l'agent n'a pas encore quittee : retenue et gardee, sans redessiner la fiche sous ses doigts.
    /// Le geste « saisir », en la quittant, dira la meme chose.</summary>
    [JSInvokable("FicheInformationsDossier.Frapper")]
    public static void Frapper(string session, string cle, string valeur) => Sessions.Trouver(session)?.Frapper(cle, valeur);

    /// <summary>Appele par la coquille quand la fiche quitte l'ecran.</summary>
    public static void Fermer(string session) => Sessions.Fermer(session);
}

/// <summary>
/// L'etat de la fiche : le @code de FicheInformationsDossier.razor, DEPLACE TEL QUEL
/// (memes membres, memes noms, memes regles). Metier/ et AccueilEtat ne sont pas
/// modifies. Seuls changent les points de contact avec Blazor : un EventCallback
/// devient un rappel note dans la vue, et RendreFocus devient un compteur que
/// React suit pour rendre le focus au champ guide.
/// </summary>
public sealed class SessionFicheInformationsDossier
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    // ---- Parametres de la coquille (les [Parameter] du .razor) ----
    private string Numero = "";
    private string Domaine = "Dossier RCS";
    private string Titre = InformationsDossier.LibelleNoeud;
    private SectionInfoDossier[] Sections = InformationsDossier.Sections;
    private string[] Sources = InformationsDossier.ProcessusSources;

    /// <summary>La tache en cours : elle restreint la fiche a ses seuls champs.</summary>
    private RecetteTache? Recette;

    /// <summary>La ligne saisie quand la tache en compte plusieurs (dirigeant 1, 2, 3...).</summary>
    private int LigneCourante = 1;

    /// <summary>Etat persistant : porte l'historique des modifications.</summary>
    private AccueilEtat? Etat;

    /// <summary>Verrou KBIS : actif pour « Informations du dossier » seulement.</summary>
    private bool Verrou;

    /// <summary>Les valeurs lues dans la base du greffe ; null sur la demonstration, dont rien ne change.</summary>
    private InformationsDossierLues? Lues;
    private ParametresFiche Parametres = null!;
    private bool Transmission;
    private string Erreur = "";
    private CircuitDossier? Circuit => Parametres.Circuit;
    private bool PeutDemander => Parametres.Transmettre is not null && Circuit is { Attente: null, Modifiables.Length: > 0 };
    private bool Autorise(string cle) => Lues is null || Circuit?.Modifiables.Contains(cle) == true;

    /// <summary>Un bloc a l'ecran : une section, et la ligne de la base qu'il montre -- null sur la demonstration, et pour une table sans
    /// ligne dans ce dossier. 33 dirigeants font 33 blocs d'une meme section.</summary>
    private sealed record BlocFiche(SectionInfoDossier Modele, LigneInformationsLue? Ligne, int Rang)
    {
        public string Table => Modele.Table;
        public ChampInfoDossier[] Champs => Modele.Champs;
        public string Titre => Ligne is { Nom.Length: > 0 } l ? $"{Modele.Titre} > {l.Nom}" : Modele.Titre;
    }

    private BlocFiche[] Blocs = [];

    /// <summary>Les rappels leves par le geste en cours (les EventCallback du .razor).</summary>
    private readonly List<string> Rappels = new();

    /// <summary>Ce dont dependait la derniere vue servie (voir <see cref="Parametrer"/>).</summary>
    private Empreinte? Servie;

    internal SessionFicheInformationsDossier(ParametresFiche p)
    {
        Poser(p);
        Reprendre();
    }

    private void Poser(ParametresFiche p)
    {
        Numero = p.Numero;
        Domaine = p.Domaine;
        Titre = p.Titre;
        Sections = p.Sections;
        Sources = p.Sources;
        Recette = p.Recette;
        LigneCourante = p.LigneCourante;
        Etat = p.Etat;
        Parametres = p;
        Verrou = p.Verrou || p.Lues is not null;
        Lues = p.Lues;
        Blocs = [.. Sections.SelectMany(s => Lues?.Blocs.FirstOrDefault(b => b.Table == s.Table)?.Lignes is { Length: > 0 } lignes
            ? lignes.Select((l, i) => new BlocFiche(s, l, i + 1)) : [new BlocFiche(s, null, 0)])];
    }

    internal bool Parametrer(ParametresFiche p)
    {
        // Un rafraîchissement ne doit pas rebâtir en silence une proposition à partir de valeurs plus récentes : ce qui est modifié est reposé
        // sur la fiche relue, et l'agent lit ce qui a changé dessous (Reprendre).
        var pendant = EnEdition && Lues is not null && (Lues.Id != p.Lues?.Id || Circuit?.Version != p.Circuit?.Version
            || p.Circuit?.Attente is not null || p.Transmettre is null);
        var deCote = pendant && EnSaisie && p.ContexteSaisie is not null;
        if (pendant)
        {
            Garder();
            AnnulerEdition();
            if (!deCote) Erreur = "Le dossier ou les droits ont changé. Relisez la fiche avant de recommencer.";
        }
        Poser(p);
        if (!EnEdition) Reprendre(deCote);
        return Servie != Empreindre();
    }

    /// <summary>
    /// Tout ce que la vue lit HORS de la session : les parametres (par identite
    /// pour les objets, comme Blazor les recevait) et la trace du dossier, que
    /// d'autres ecrans ecrivent aussi (proposition d'un flux EDI).
    /// </summary>
    private sealed record Empreinte(string Numero, string Domaine, string Titre, object Sections, object Sources,
                                    RecetteTache? Recette, int LigneCourante, AccueilEtat? Etat, bool Verrou,
                                    object? Trace, int Ecritures, object? Lues, CircuitDossier? Circuit, string? Reprise);

    private Empreinte Empreindre()
    {
        List<ModificationChamp>? trace = null;
        Etat?.Modifications.TryGetValue(Numero, out trace);
        return new Empreinte(Numero, Domaine, Titre, Sections, Sources, Recette, LigneCourante, Etat, Verrou,
                             trace, trace?.Count ?? -1, Lues, Circuit, Reprise);
    }

    /// <summary>Le nombre d'etapes REELLEMENT couvertes par ces sections : la
    /// fiche sert aussi les formalites et les depots, dont les tables ne sont
    /// pas dans le regroupement du dossier (elles tiennent alors en une).</summary>
    private int NombreEtapes
        => Sections.Select(s => EtapesInfoDossier.Rang(s.Table)).Distinct().Count();

    /// <summary>
    /// La cle sous laquelle ce champ est ECRIT dans la trace. Un champ
    /// repetable de la tache courante porte son rang de ligne ; tous les
    /// autres gardent « TABLE.COLONNE » -- rien ne change hors tache.
    /// </summary>
    private string CleDuChamp(BlocFiche bloc, ChampInfoDossier c)
    {
        // Un dossier du greffe : la ligne par sa cle dans la base. Deux dirigeants du meme nom restent deux lignes, et une relecture ne decale rien.
        if (bloc.Ligne is { } ligne) return $"{bloc.Table}[{ligne.Id}].{c.Colonne}";
        var champ = Recette?.Champs.FirstOrDefault(
            x => x.Table == bloc.Table && x.Colonne == c.Colonne);
        return champ is { Repetable: true }
            ? RecetteTache.Cle(champ, LigneCourante)
            : $"{bloc.Table}.{c.Colonne}";
    }

    /// <summary>
    /// Ce que le champ AFFICHE. Le dictionnaire local ne connait que ce qui a
    /// ete tape dans CETTE vue : a la reouverture d'une affaire, ou quand une
    /// valeur a ete ecrite ailleurs (proposition d'un flux EDI), il est vide
    /// et le champ paraissait vierge alors que la trace portait deja la
    /// valeur -- la tache se disait complete devant un formulaire blanc. La
    /// trace fait donc foi des que la vue n'a rien de plus recent.
    /// </summary>
    private string ValeurAffichee(string cle)
        => Valeurs.TryGetValue(cle, out var v) ? v
           : Etat?.DerniereValeur(Numero, cle) ?? string.Empty;

    /// <summary>La valeur EN VIGUEUR d'un champ. Sur un dossier du greffe, celle de la base et elle seule : ce que ce poste a retenu du meme
    /// numero du temps ou sa page montrait la demonstration n'y revient pas. La demande en cours (Brouillon) part d'elle.</summary>
    private string ValeurEnVigueur(BlocFiche bloc, ChampInfoDossier c)
        => Lues is null ? ValeurAffichee(CleDuChamp(bloc, c)) : bloc.Ligne?.Valeurs.GetValueOrDefault(c.Colonne) ?? string.Empty;

    // La trace nomme la LIGNE : « ... > Dirigeants (Dirigeant 2) ». Sans
    // cela, trois nominations le meme jour produisaient trois lignes
    // d'historique impossibles a distinguer.
    private void Modifier(BlocFiche bloc, ChampInfoDossier c, string cle, string apres)
    {
        var avant = ValeurAffichee(cle);
        Valeurs[cle] = apres;
        var ou = $"{Titre} > {bloc.Titre}";
        if (Recette is not null && cle.Contains('[') && Recette.ARepetition)
            ou += $" ({Recette.LibelleLigne} {LigneCourante})";
        Etat?.NoterModification(Numero, new ModificationChamp(DateTime.Now, Environment.UserName,
            ou, c.Libelle, cle, avant, apres));
        // La vue qui porte la tache doit recompter ses champs renseignes :
        // sans ce signal, le bouton « Terminer la tache » resterait grise.
        Rappels.Add("champModifie");
    }

    private bool EnEdition;
    // Brouillon de la demande : la valeur en vigueur n'est PAS ecrasee tant
    // qu'un responsable n'a pas valide (hors maquette).
    private readonly Dictionary<string, string> Brouillon = new();
    // Demandes en attente par dossier, pour la session de l'application : elles
    // survivent au changement de noeud (la fiche est recreee).
    private static readonly Dictionary<string, int> Attentes = new();
    // La file locale reste propre à la démonstration.
    internal bool GesteServeur(string geste) => Lues is not null && geste is "envoyerDemande" or "validerDemande" or "refuserDemande";

    internal async Task TransmettreAsync(string geste)
    {
        if (Transmission || Lues is null || Parametres.Transmettre is not { } poster || Circuit is not { } circuit)
            throw new InvalidOperationException("Transmission de la demande indisponible.");
        GesteDossier demande;
        if (geste == "envoyerDemande")
        {
            if (!EnEdition || Brouillon.Count == 0 || !PeutDemander)
                throw new InvalidOperationException("Une demande modifiée est nécessaire.");
            demande = new(Lues.Id, circuit.Version, [.. Brouillon.Select(x => new CorrectionDossier(x.Key, Origines[x.Key], x.Value))]);
        }
        else
        {
            if (circuit.Attente is not { PeutDecider: true } attente)
                throw new InvalidOperationException("Seul le responsable destinataire peut décider.");
            demande = new(Lues.Id, circuit.Version, [], attente.Id, geste == "validerDemande");
        }
        Transmission = true;
        try
        {
            var reponse = await poster(demande);
            if (reponse.Informations?.Id != demande.Dossier || reponse.Circuit is null
                || (demande.Demande is null) != (reponse.Circuit.Attente is not null))
                throw new InvalidOperationException("La réponse du greffe ne confirme pas le geste.");
            AnnulerEdition();
            Garder(toutDeSuite: true);
            Poser(Parametres with { Lues = reponse.Informations, Circuit = reponse.Circuit });
            Erreur = "";
        }
        catch (ErreurServeur erreur)
        {
            Erreur = "Geste non confirmé par le greffe. Relisez la fiche.";
            if (erreur.Corps is { } corps && erreur.CodeHttp is 403 or 404 or 409 or 422)
            {
                using var json = JsonDocument.Parse(corps);
                if (json.RootElement.TryGetProperty("motif", out var motif)) Erreur = motif.GetString() ?? Erreur;
            }
        }
        catch (Exception e) when (e is System.Net.Http.HttpRequestException or OperationCanceledException)
        {
            Erreur = "Serveur indisponible. Geste non confirmé, relisez la fiche.";
        }
        finally { Transmission = false; }
    }

    private readonly Dictionary<string, string> Origines = new();

    private void Saisir(BlocFiche bloc, ChampInfoDossier c, string cle, string apres)
    {
        if (!Verrou) { Modifier(bloc, c, cle, apres); return; }
        if (!EnEdition) return;
        if (!Autorise(cle)) throw new InvalidOperationException("Ce champ est protégé.");
        var avant = ValeurEnVigueur(bloc, c);
        if (apres == avant) Brouillon.Remove(cle);
        else { Brouillon[cle] = apres; Origines[cle] = avant; }
    }

    /// <summary>Des champs sont modifies et pas encore envoyes.</summary>
    internal bool EnSaisie => EnEdition && Brouillon.Count > 0;

    // ---- LA MODIFICATION GARDEE (plan-faba250a, lot 8, 22/12/2026) : elle revient apres une fermeture du programme, un plantage ou un
    // autre serveur RDS. Seuls les champs CHANGES le sont, avec la valeur qu'ils remplacaient : ils se reposent sur la fiche relue.
    private sealed record ChampGarde(string Avant, string Apres);
    private sealed record FicheGardee(Dictionary<string, ChampGarde> Champs, int Page, int Remplissage);

    /// <summary>Ce qui est garde vient de cette session : elle seule l'efface en finissant. Une modification empechee attend.</summary>
    private bool Gardee;
    private string? Reprise;
    /// <summary>Une modification gardee n'a pas pu etre reposee : elle est retentee a chaque relecture.</summary>
    private bool Empechee;

    private void Garder(bool toutDeSuite = false)
    {
        if (Parametres.ContexteSaisie is not { } contexte || (!EnSaisie && !Gardee)) return;
        SaisieTenue.Garder(SaisieTenue.Fiche, contexte, EnSaisie
            ? new FicheGardee(Brouillon.ToDictionary(x => x.Key, x => new ChampGarde(Origines[x.Key], x.Value)), Page, Remplissage) : null, toutDeSuite);
        Gardee = EnSaisie;
        if (!EnSaisie) Reprise = null;
    }

    /// <summary>« Repartir à vide », ou « Annuler » : plus rien n'est garde, meme une modification empechee.</summary>
    private void Oublier()
    {
        AnnulerEdition();
        (Gardee, Empechee, Reprise) = (false, false, null);
        if (Parametres.ContexteSaisie is { } contexte) SaisieTenue.Garder<FicheGardee>(SaisieTenue.Fiche, contexte, null);
    }

    internal void Frapper(string cle, string valeur)
    {
        if (!EnEdition || Transmission || Situer(cle) is not var (bloc, champ) || !Autorise(cle)) return;
        Saisir(bloc, champ, cle, valeur);
        Garder();
    }

    private (BlocFiche Bloc, ChampInfoDossier Champ)? Situer(string cle)
        => Blocs.SelectMany(b => b.Champs.Select(c => ((BlocFiche, ChampInfoDossier)?)(b, c))).FirstOrDefault(x => CleDuChamp(x!.Value.Item1, x.Value.Item2) == cle);

    /// <summary>« Dirigeants > Date d'entrée (« 05/01/2022 ») », meme si la ligne n'est plus la.</summary>
    private string Nommer(string cle, string valeur)
    {
        var section = Sections.FirstOrDefault(s => s.Table == cle[..cle.IndexOfAny(['[', '.'])]);
        var champ = section?.Champs.FirstOrDefault(c => c.Colonne == cle[(cle.LastIndexOf('.') + 1)..]);
        return champ is null ? cle : $"{section!.Titre} > {champ.Libelle} (« {valeur} »)";
    }

    /// <summary>Repose ce qui est garde sur la fiche telle qu'elle vient d'etre lue. <paramref name="pendant"/> : la base a change sous une
    /// modification en cours, le programme n'a pas ete ferme.</summary>
    private void Reprendre(bool pendant = false)
    {
        if (!Verrou || Parametres.ContexteSaisie is not { } contexte) return;
        if (SaisieTenue.Reprendre<FicheGardee>(SaisieTenue.Fiche, contexte) is not var (gardee, le))
        {
            if (Empechee) (Empechee, Reprise) = (false, null);
            return;
        }
        Empechee = true;
        if (gardee is null) { Reprise = SaisieTenue.Illisible(le); return; }
        var quoi = $"Votre modification {SaisieTenue.Du(le)}";
        if (Lues is null ? Attentes.ContainsKey(Numero) : !PeutDemander)
        {
            var raison = Circuit?.Attente is { } d ? $"la demande n° {d.Id} de {d.Auteur} n’est pas encore validée"
                : Circuit?.Message is { Length: > 0 } m ? m.TrimEnd('.') : "l’affaire ne se modifie pas pour l’instant";
            Reprise = $"{quoi} ({gardee.Champs.Count} champ(s)) attend : {raison}. Elle reviendra ici dès que l’affaire se modifiera.";
            return;
        }
        var phrases = new List<string>();
        foreach (var (cle, garde) in gardee.Champs)
        {
            if (Situer(cle) is not var (bloc, champ)) { phrases.Add($"{Nommer(cle, garde.Apres)} n’existe plus dans ce dossier."); continue; }
            if (!Autorise(cle)) { phrases.Add($"{Nommer(cle, garde.Apres)} ne se modifie plus."); continue; }
            var lue = ValeurEnVigueur(bloc, champ);
            if (lue == garde.Apres) { phrases.Add($"{Nommer(cle, garde.Apres)} y est déjà."); continue; }
            if (lue != garde.Avant)
                phrases.Add($"{Nommer(cle, garde.Apres)} a changé entre-temps : « {garde.Avant} » est devenu « {lue} ». Vérifiez avant d’envoyer.");
            Brouillon[cle] = garde.Apres;
            Origines[cle] = lue;
        }
        if (Brouillon.Count > 0)
        {
            (EnEdition, Gardee, Empechee) = (true, true, false);
            if (!pendant) (Page, Remplissage) = (gardee.Page, gardee.Remplissage);
            phrases.Insert(0, pendant ? "Le dossier a été relu pendant votre modification, qui est gardée." : $"{quoi} est revenue, elle n’est pas encore envoyée.");
        }
        else phrases.Insert(0, $"{quoi} n’a pas pu être reposée.");
        Reprise = string.Join(" ", phrases);
    }

    private void AnnulerEdition() { Brouillon.Clear(); Origines.Clear(); EnEdition = false; Guide = false; Erreur = ""; }

    private void EnvoyerDemande()
    {
        if (Lues is not null || !EnEdition || Brouillon.Count == 0) throw new InvalidOperationException("Demande locale impossible.");
        Attentes[Numero] = Brouillon.Count;
        AnnulerEdition();
    }

    private string Filtre = "";
    private readonly Dictionary<string, string> Valeurs = new();

    /// <summary>Les blocs qui ont au moins un champ retenu par le filtre. Une ligne de la base dont RIEN n'est renseigne reste nommee
    /// parmi les renseignees : elle existe, et disparaitrait sans un mot.</summary>
    private (BlocFiche Section, ChampInfoDossier[] Champs)[] SectionsVisibles()
        => Blocs.Select(s => (Section: s, Champs: s.Champs.Where(c => Garde(s, c)).ToArray()))
                .Where(x => x.Champs.Length > 0 || x.Section.Ligne is not null && Filtre.Length == 0 && Remplissage == VueRemplie)
                .ToArray();

    private int Page;

    /// <summary>La SAISIE GUIDEE : un champ a la fois, au clavier.</summary>
    private bool Guide;
    private int PasGuide;
    private string SaisieGuide = string.Empty;
    /// <summary>RendreFocus du .razor : chaque increment rend le focus au champ guide.</summary>
    private int Focus;

    /// <summary>La saisie guidee ecrit ; un dossier du greffe en lecture seule ne s'ecrit pas, elle y attend « Demander une modification ».</summary>
    private bool GuidePossible => Lues is null || EnEdition;

    private void BasculerGuide()
    {
        Guide = !Guide && GuidePossible;
        PasGuide = 0;
        SaisieGuide = string.Empty;
        if (Guide) Focus++;
    }

    /// <summary>Tous les champs de l'etape, a plat, dans l'ordre des blocs.</summary>
    private (BlocFiche Section, ChampInfoDossier Champ)[] ChampsGuide(EtapeInfoDossier etape)
        => Blocs.Where(s => etape.Tables.Contains(s.Table))
                .SelectMany(s => s.Champs.Where(c => GardeTache(s, c) && Autorise(CleDuChamp(s, c)))
                                         .Select(c => (Section: s, Champ: c)))
                .OrderByDescending(x => EstRequisActif(x.Section, x.Champ))
                .ToArray();

    /// <summary>Vrai quand ce bloc porte deja au moins une valeur. Un bloc
    /// VIERGE ne reclame pas ses obligatoires : sinon un dossier personne
    /// morale exigerait un patronyme d'inscrit personne physique, et un
    /// dossier sans dirigeant une fonction de dirigeant.</summary>
    private bool BlocEntame(BlocFiche s)
        => s.Champs.Any(c => EstRempli(s, c));

    /// <summary>Un champ obligatoire QUI S'APPLIQUE a ce dossier : la colonne
    /// est NOT NULL en base (ChampsRequisDossier), elle n'est pas ecrite par
    /// le systeme, et son bloc est actif.</summary>
    private bool EstRequisActif(BlocFiche s, ChampInfoDossier c)
        => ChampsRequisDossier.EstRequis(s.Table, c.Colonne)
           && (!ChampsRequisDossier.BlocConditionnel(s.Table) || BlocEntame(s));

    /// <summary>Les obligatoires encore VIDES d'une etape : ce qui bloque.</summary>
    private int RequisManquants((BlocFiche Section, ChampInfoDossier[] Champs)[] blocs)
        => blocs.Sum(b => b.Section.Champs.Count(
               c => EstRequisActif(b.Section, c) && !EstRempli(b.Section, c)));

    /// <summary>La touche frappee dans le champ guide (ce que KeyboardEventArgs portait).</summary>
    private sealed record Touche(string Key, bool ShiftKey, string Saisie);

    /// <summary>Entree passe au suivant, Maj+Entree revient, Echap sort.</summary>
    private void ClavierGuide(Touche ev, BlocFiche s, ChampInfoDossier c, string cle, int total)
    {
        if (ev.Key == "Escape") { BasculerGuide(); return; }
        if (ev.Key != "Enter") return;
        if (ev.ShiftKey) { PasGuide = Math.Max(0, PasGuide - 1); SaisieGuide = string.Empty; Focus++; return; }
        ValiderGuide(s, c, cle, total);
    }

    /// <summary>Ecrit la valeur tapee (si elle a change) puis avance d'un champ.</summary>
    private void ValiderGuide(BlocFiche s, ChampInfoDossier c, string cle, int total)
    {
        // Un dossier du greffe : la valeur va dans la demande, comme tapee dans la fiche.
        if (Lues is not null && SaisieGuide.Length > 0) Saisir(s, c, cle, SaisieGuide);
        else if (SaisieGuide.Length > 0 && SaisieGuide != ValeurAffichee(cle))
            Modifier(s, c, cle, SaisieGuide);
        SaisieGuide = string.Empty;
        PasGuide = Math.Min(total - 1, PasGuide + 1);
        Focus++;
    }

    /// <summary>Les trois vues de remplissage (voir .rig-infos__vue).</summary>
    public const int VueRemplie = 0;
    public const int VueVide = 1;
    public const int VueTout = 2;

    /// <summary>La vue courante. On ouvre sur les champs RENSEIGNES : afficher
    /// d'emblee les 523 champs (dont ~480 vides) etait le vrai defaut de cette
    /// fiche -- un mur de cases avant toute lecture.</summary>
    private int Remplissage = VueRemplie;

    /// <summary>Vrai quand ce champ porte deja une valeur (vue ou trace).</summary>
    private bool EstRempli(BlocFiche s, ChampInfoDossier c)
        => ValeurEnVigueur(s, c).Length > 0;

    /// <summary>Avancement d'une etape : champs renseignes sur total.</summary>
    private (int Remplis, int Total) Avancement((BlocFiche Section, ChampInfoDossier[] Champs)[] blocs)
    {
        var total = 0; var remplis = 0;
        foreach (var b in blocs)
            foreach (var c in b.Section.Champs)
            {
                total++;
                if (EstRempli(b.Section, c)) remplis++;
            }
        return (remplis, total);
    }

    // Sur un dossier du greffe, un champ compte une fois PAR LIGNE : ce que l'ecran montre, case pour case.
    private int NombreTotal => Blocs.Sum(s => s.Champs.Length);
    private int NombreRemplis => Blocs.Sum(s => s.Champs.Count(c => EstRempli(s, c)));

    /// <summary>Vrai quand l'utilisateur a rouvert la fiche entiere depuis la tache.</summary>
    private bool TousChamps;

    /// <summary>Un clic sur « Afficher tous les champs » : il se COMPTE (rappel
    /// ToutAffiche, mesure de qualite de la recette -- chaque clic dit qu'elle est
    /// incomplete).</summary>
    private void BasculerTousChamps()
    {
        TousChamps = !TousChamps;
        Page = 0;
        if (TousChamps) Rappels.Add("toutAffiche");
    }

    private bool Garde(BlocFiche s, ChampInfoDossier c)
        => GardeTache(s, c)
           && GardeRemplissage(s, c)
           && (Filtre.Length == 0
               || c.Libelle.Contains(Filtre, StringComparison.OrdinalIgnoreCase)
               || c.Colonne.Contains(Filtre, StringComparison.OrdinalIgnoreCase)
               || GardeValeur(s, c));

    /// <summary>Sur un dossier du greffe, le filtre cherche aussi CE QUI A ETE LU : une valeur (« 804054021 » comme « 804 054 021 »), et le nom
    /// d'une ligne, qui rend alors ce qu'elle a de renseigne (« faucher » : ses deux mandats).</summary>
    private bool GardeValeur(BlocFiche s, ChampInfoDossier c)
        => s.Ligne is { } ligne && ValeurEnVigueur(s, c) is { Length: > 0 } valeur
           && (Porte(ligne.Nom) || Porte(valeur) || Porte(valeur.Replace(" ", "", StringComparison.Ordinal)));

    private bool Porte(string texte)
        => CultureInfo.GetCultureInfo("fr-FR").CompareInfo.IndexOf(texte, Filtre, CompareOptions.IgnoreCase | CompareOptions.IgnoreNonSpace) >= 0;

    /// <summary>La vue de remplissage retenue. Le mode tache et un filtre texte
    /// la neutralisent : on cherche alors un champ PRECIS, rempli ou non.</summary>
    private bool GardeRemplissage(BlocFiche s, ChampInfoDossier c)
        => ModeTache || Filtre.Length > 0 || Remplissage == VueTout
           || (Remplissage == VueRemplie) == EstRempli(s, c);

    /// <summary>Vrai quand la fiche est restreinte aux champs de la tache.</summary>
    private bool ModeTache => Recette is not null && !TousChamps;

    private bool GardeTache(BlocFiche s, ChampInfoDossier c)
        => Recette is null || TousChamps || Recette.GardeChamp(s.Table, c.Colonne);

    // ------------------------------------------------------------------
    // Le balisage du .razor, en donnees : ce qui etait calcule pendant le
    // rendu (groupes d'etapes, page bornee, champ guide courant) l'est ici,
    // dans le meme ordre.
    // ------------------------------------------------------------------

    private sealed record Rendu(
        (BlocFiche Section, ChampInfoDossier[] Champs)[] Visibles,
        (EtapeInfoDossier Etape, (BlocFiche Section, ChampInfoDossier[] Champs)[] Blocs)[] Groupes,
        int Page,
        (BlocFiche Section, ChampInfoDossier[] Champs)[] Affichees);

    /// <summary>
    /// ETAPES NOMMEES (EtapesInfoDossier) : les 31 tables v2 sont regroupees en
    /// six etapes metier. On affiche UNE etape a la fois -- mais TOUS ses blocs
    /// empiles. Un filtre actif montre tout ce qui correspond, toutes etapes
    /// confondues ; en mode tache, les champs demandes tiennent ENSEMBLE.
    /// </summary>
    private Rendu Calculer()
    {
        var visibles = SectionsVisibles();
        var groupes = visibles
            .GroupBy(v => EtapesInfoDossier.Rang(v.Section.Table))
            .OrderBy(g => g.Key)
            .Select(g => (Etape: EtapesInfoDossier.Etapes[g.Key], Blocs: g.ToArray()))
            .ToArray();
        var page = Math.Clamp(Page, 0, Math.Max(0, groupes.Length - 1));
        var etalees = Filtre.Length > 0 || ModeTache;
        var affichees = etalees || groupes.Length == 0
            ? visibles
            : groupes[page].Blocs;
        return new Rendu(visibles, groupes, page, affichees);
    }

    /// <summary>Le champ guide courant, tel que le .razor le calculait au rendu.</summary>
    private (BlocFiche Section, ChampInfoDossier Champ)[] PasDuGuide(Rendu r)
        => ChampsGuide(r.Groupes[r.Page].Etape);

    private bool GuideAffiche(Rendu r) => Guide && GuidePossible && !ModeTache && r.Groupes.Length > 0;

    internal VueFiche Vue(string session, string[] rappels)
    {
        Servie = Empreindre();
        var r = Calculer();

        // MODE TACHE : la recette declare les champs a modifier ; la fiche ne
        // montre qu'eux. Le bouton rouvre les 523 champs SANS fermer la tache.
        var tache = Recette is null ? null
            : new TacheFicheVue(Recette.Code, Recette.Titre, TousChamps,
                                Sections.Sum(x => x.Champs.Length) - Recette.Champs.Length);

        // VERROU KBIS (maquette du 18/09/2026, agent SANS droits).
        var verrou = !Verrou ? null
            : Lues is null ? new VerrouFicheVue(Attentes.ContainsKey(Numero), Attentes.GetValueOrDefault(Numero), EnEdition, Brouillon.Count) { Reprise = Reprise }
            : new VerrouFicheVue(Circuit?.Attente is not null, Circuit?.Attente?.Corrections.Length ?? 0, EnEdition, Brouillon.Count,
                true, PeutDemander, Circuit?.Attente, Circuit?.Message ?? "Circuit de validation indisponible.", Erreur) { Reprise = Reprise };

        // FRISE A JAUGES, la meme que l'ecran de saisie d'une formalite.
        FriseFicheVue? frise = null;
        if (r.Groupes.Length > 1 && !ModeTache)
        {
            var pas = new PasFriseVue[r.Groupes.Length];
            for (var i = 0; i < r.Groupes.Length; i++)
            {
                var g = r.Groupes[i];
                // Un dossier du greffe : l'etape entiere, quelle que soit la vue. « Renseignes » cache les blocs vides, la jauge les compte.
                var (remplis, total) = Avancement(Lues is null ? g.Blocs
                    : [.. Blocs.Where(b => g.Etape.Tables.Contains(b.Table)).Select(b => (b, b.Champs))]);
                var courant = i == r.Page && Filtre.Length == 0;
                var etat = total > 0 && remplis == total ? "complet"
                         : courant ? "encours"
                         : remplis > 0 ? "partiel" : "vide";
                pas[i] = new PasFriseVue(i, g.Etape.Titre, g.Blocs.DistinctBy(b => b.Section.Table).Count(), remplis, total, etat, courant,
                                         RequisManquants(g.Blocs), total == 0 ? 0 : remplis * 100 / total);
            }
            frise = new FriseFicheVue(r.Page, r.Page == 0 || Filtre.Length > 0,
                                      r.Page == r.Groupes.Length - 1 || Filtre.Length > 0, pas);
        }

        // Le VIDE est un choix, plus un mur : par defaut on ne montre que les
        // champs RENSEIGNES (41 sur 523 dans un dossier courant).
        var remplissage = ModeTache ? null
            : new RemplissageVue(Remplissage, NombreRemplis, NombreTotal - NombreRemplis, NombreTotal,
                                 r.Visibles.Length == 0, Guide && GuidePossible, GuidePossible);

        GuideVue? guide = null;
        SectionFicheVue[] sections = [];
        if (GuideAffiche(r))
        {
            var pas = PasDuGuide(r);
            var i = Math.Clamp(PasGuide, 0, Math.Max(0, pas.Length - 1));
            if (pas.Length == 0)
            {
                guide = new GuideVue(true, 0, 0, 0, false, 0, 0, "", "", "", "", "", "", Focus);
            }
            else
            {
                var courant = pas[i];
                var cleG = CleDuChamp(courant.Section, courant.Champ);
                var suivant = i + 1 < pas.Length ? pas[i + 1].Champ.Libelle : "fin de l'étape";
                // PARCOURS REQUIS D'ABORD : ChampsGuide met en tete les champs
                // obligatoires. La jauge se coupe donc en deux : segment ROUGE
                // tant qu'on est dans les obligatoires, gris pour les facultatifs.
                var nbRequis = pas.Count(x => EstRequisActif(x.Section, x.Champ));
                var courantRequis = EstRequisActif(courant.Section, courant.Champ);
                guide = new GuideVue(false, i + 1, pas.Length, nbRequis, courantRequis, nbRequis * 100 / pas.Length,
                                     (i + 1) * 100 / pas.Length, r.Groupes[r.Page].Etape.Titre,
                                     courant.Section.Titre, courant.Champ.Libelle, cleG,
                                     Brouillon.TryGetValue(cleG, out var demandee) ? demandee : ValeurEnVigueur(courant.Section, courant.Champ),
                                     suivant, Focus);
            }
        }
        else
        {
            ChampFicheVue[] Champs(BlocFiche bloc, ChampInfoDossier[] champs) => champs.Select(c =>
            {
                // Un champ REPETABLE de la tache porte le rang de la ligne
                // saisie : sans lui, le 2e dirigeant ecraserait le 1er.
                var cle = CleDuChamp(bloc, c);
                // En infobulle, la COLONNE REELLE de la base -- « INSPP_PATRONYME »
                // et non « PATRONYME » (ColonnesRig).
                var reelle = ColonnesRig.Resoudre(bloc.Table, c.Colonne);
                return new ChampFicheVue(
                    Array.IndexOf(bloc.Champs, c), c.Libelle, c.Processus, cle,
                    Verrou && Brouillon.TryGetValue(cle, out var prop) ? prop : ValeurEnVigueur(bloc, c),
                    reelle.Resolue ? $"En base : {reelle}" : cle, !Autorise(cle));
            }).ToArray();
            sections = r.Affichees.GroupBy(vu => vu.Section.Modele).Select(g =>
            {
                var nombre = Blocs.Count(b => b.Modele == g.Key && b.Ligne is not null);
                // Une ligne sans nom est la seule de son bloc : elle decrit le dossier, ses champs sont ceux du bloc.
                var nommees = g.Where(vu => vu.Section.Ligne is { Nom.Length: > 0 }).ToArray();
                return new SectionFicheVue(Array.IndexOf(Sections, g.Key), g.Key.Titre, g.Key.Table,
                    nommees.Length > 0 ? [] : Champs(g.First().Section, g.First().Champs),
                    [.. nommees.Select(vu => new LigneFicheVue(vu.Section.Ligne!.Id, vu.Section.Rang, vu.Section.Ligne.Nom, Champs(vu.Section, vu.Champs)))], nombre);
            }).ToArray();
        }

        return new VueFiche(
            session, Domaine, Sections.Sum(s => s.Champs.Length), NombreEtapes, Sections.Length, Titre,
            Numero, string.Join(", ", Sources), tache, verrou, Filtre, frise, remplissage, guide,
            Verrou && !EnEdition, sections, rappels, Lues is not null, Blocs.Count(b => b.Ligne is not null), Absents());
    }

    /// <summary>Ce que la base de ce greffe n'a pas : une table (ses champs ne sont pas « a saisir »), ou une colonne d'une table lue.</summary>
    private string[] Absents()
        => Lues is not { } lues ? []
            : [.. Sections.SelectMany(s => lues.Blocs.FirstOrDefault(b => b.Table == s.Table) is not { Absente: false } bloc ? [s.Titre]
                : s.Champs.Where(c => bloc.Lignes.Length > 0 && !bloc.Lignes[0].Valeurs.ContainsKey(c.Colonne)).Select(c => $"{s.Titre} : {c.Libelle}"))];

    /// <summary>Un champ du formulaire, nomme par son rang de section et son rang dans la section ; sur un dossier du greffe, par la cle de sa
    /// ligne aussi (<paramref name="L"/>), des qu'elle est nommee a l'ecran.</summary>
    private sealed record Champ(int S, int C, string Valeur, int? L = null);

    /// <summary>
    /// Un geste de l'ecran (un @onclick, @onchange ou @onkeydown du .razor).
    /// Rend les rappels qu'il leve. Un geste inconnu leve une exception : jamais ignore.
    /// </summary>
    internal string[] Agir(string geste, JsonElement valeur)
    {
        if (Transmission) throw new InvalidOperationException("Une transmission est en cours.");
        Rappels.Clear();
        switch (geste)
        {
            case "tousChamps": BasculerTousChamps(); break;
            case "demanderModification":
                if (!Verrou || EnEdition || (Lues is not null && !PeutDemander))
                    throw new InvalidOperationException(Circuit?.Message ?? "Demande non autorisée sur ce dossier.");
                EnEdition = true;
                Erreur = "";
                break;
            case "annulerEdition" or "repartirAVide": Oublier(); break;
            case "envoyerDemande": EnvoyerDemande(); break;
            case "filtre": Filtre = valeur.GetString() ?? ""; break;
            case "etape": Page = valeur.GetInt32(); Filtre = string.Empty; break;
            case "page": Page = valeur.GetInt32(); break;
            case "remplissage": Remplissage = valeur.GetInt32(); break;
            case "guide": BasculerGuide(); break;
            case "saisir":
            {
                var ch = valeur.Deserialize<Champ>(Json)!;
                var bloc = Blocs.Single(b => b.Modele == Sections[ch.S] &&
                    (ch.L is null ? b.Ligne is null or { Nom.Length: 0 } : b.Ligne?.Id == ch.L));
                var c = bloc.Champs[ch.C];
                Saisir(bloc, c, CleDuChamp(bloc, c), ch.Valeur ?? string.Empty);
                break;
            }
            case "clavierGuide":
            {
                var ev = valeur.Deserialize<Touche>(Json)!;
                SaisieGuide = ev.Saisie ?? string.Empty;
                if (ChampGuideCourant() is { } g) ClavierGuide(ev, g.Section, g.Champ, g.Cle, g.Total);
                break;
            }
            case "validerGuide":
            {
                SaisieGuide = valeur.GetString() ?? string.Empty;
                if (ChampGuideCourant() is { } g) ValiderGuide(g.Section, g.Champ, g.Cle, g.Total);
                break;
            }
            case "precedentGuide":
                if (ChampGuideCourant() is { } p) PasGuide = p.Index - 1;
                break;
            default:
                throw new InvalidOperationException($"Geste inconnu de la fiche : {geste}.");
        }
        Garder();
        return Rappels.ToArray();
    }

    /// <summary>Le champ guide AFFICHE (celui que le geste vise), ou null hors saisie guidee.</summary>
    private (BlocFiche Section, ChampInfoDossier Champ, string Cle, int Total, int Index)? ChampGuideCourant()
    {
        var r = Calculer();
        if (!GuideAffiche(r)) return null;
        var pas = PasDuGuide(r);
        if (pas.Length == 0) return null;
        var i = Math.Clamp(PasGuide, 0, pas.Length - 1);
        return (pas[i].Section, pas[i].Champ, CleDuChamp(pas[i].Section, pas[i].Champ), pas.Length, i);
    }
}
