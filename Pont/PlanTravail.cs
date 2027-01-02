using System.Globalization;
using System.Text.Json;

namespace RigV3Desktop.Pont;

// ============================================================
// LE PLAN DE TRAVAIL (barre d'onglets, ecran de procedure, visionneuse
// d'affaire, saisie guidee, modales) : son ETAT et ses REGLES, deplaces TELS
// QUELS du @code de Components/Pages/Home.razor (lot 2 du plan « finir le
// passage a React », 19/11/2026). Memes membres, memes noms : seules les
// attaches a Blazor ont change (module JS, references d'element, evenements
// du pointeur, StateHasChanged).
//
// Le rendu est fait par React : web/src/composants/Application.tsx monte
// l'application entiere (accueil du lot 1 compris) et web/src/plan/ porte le
// balisage du plan de travail. Home.razor n'est plus qu'une COQUILLE qui tient
// UNE session, monte l'application avec la vue calculee ici (Vue) et lui
// renvoie chaque geste (Agir, Pont/PlanTravailVue.cs).
//
// Pourquoi une session tenue par Home et pas ouverte par React : elle porte
// des objets VIVANTS -- l'etat de l'accueil (AccueilEtat), les fenetres WPF
// sorties (FenetreVue, FenetreDocument), le document partage -- qui ne
// traversent pas vers JavaScript, et ses minuteurs doivent redessiner la page
// sans geste de l'utilisateur (Change).
// ============================================================

/// <summary>
/// Le @code de Home.razor, deplace. Une session par page : la fenetre
/// principale, et une par onglet sorti dans sa propre fenetre (ModeFenetreVue).
/// </summary>
public sealed partial class SessionPlanTravail : IAsyncDisposable
{
    /// <param name="fenetre">Les commandes de la fenetre principale (absentes dans un banc).</param>
    /// <param name="partage">Le document montre par les fenetres detachees (absent dans un banc).</param>
    /// <param name="modeFenetreVue">Vrai dans la fenetre d'un onglet sorti (FenetreVue).</param>
    /// <param name="vueInitiale">Le code de l'ecran a ouvrir d'emblee dans cette fenetre-la.</param>
    public SessionPlanTravail(FenetreInterop? fenetre, DocumentPartage? partage,
                              bool modeFenetreVue = false, string? vueInitiale = null)
    {
        Fenetre = fenetre;
        Partage = partage;
        ModeFenetreVue = modeFenetreVue;
        VueInitiale = vueInitiale;
    }

    private readonly FenetreInterop? Fenetre;
    private readonly DocumentPartage? Partage;

    /// <summary>Le code de l ecran a ouvrir d emblee. Rempli par FenetreVue
    /// quand la page est celle d un onglet SORTI dans sa propre fenetre.</summary>
    public string? VueInitiale { get; }

    /// <summary>Vrai dans une fenetre d onglet arrache : plus de barre de titre
    /// maison ni de menu, la fenetre ne montre QUE l ecran arrache -- et elle
    /// ne reecrit pas l agencement global, sinon la derniere fenetre fermee
    /// ecraserait la disposition de la fenetre principale.</summary>
    public bool ModeFenetreVue { get; }

    /// <summary>Quelque chose a change SANS geste de la page (minuteur de
    /// l'accueil, fenetre sortie refermee, etoile allumee dans une autre
    /// fenetre) : la coquille redessine.</summary>
    public event Action? Change;

    /// <summary>
    /// Rejoue un changement venu d'ailleurs (fermeture d'une fenetre WPF, autre
    /// fenetre) sur le fil de la page, puis redessine. La coquille le branche sur
    /// son InvokeAsync, comme le .razor le faisait lui-meme ; sans coquille (un
    /// banc), le changement s'applique tout de suite, un a la fois : les lectures
    /// d'un dossier du greffe (dossier, pieces, affaire judiciaire) rendent la main
    /// sur des fils differents, et la page n'est pas faite pour deux a la fois
    /// (DossierReelCheck rouge une fois sur trois, mesure le 18/12/2026, conv-2726).
    /// </summary>
    public Action<Action> Planifier { get; set; } = UnALaFois();

    private static Action<Action> UnALaFois()
    {
        var verrou = new object();
        return action => { lock (verrou) action(); };
    }

    /// <summary>Compte les glisser d'onglet que le C# a termines lui-meme (onglet
    /// arrache en cours de geste) : la page remet alors l'onglet a sa place
    /// (finirGlisseOnglet de rig-accueil.js).</summary>
    private int FinsDeGlisse;

    // ---------------------------------------------------------------
    // Donnees de demonstration : la charte se juge sur du contenu reel.
    // ---------------------------------------------------------------
    // Le login connecte : son niveau d'acces decide des dossiers visibles.
    // Il vit dans la session de l'accueil (Pont/Accueil.cs), qui le change par
    // le rond de profil ; le plan de travail le relit ici.
    private CompteRig CompteCourant => Accueil.CompteCourant;
    private string Utilisateur => Accueil.Utilisateur;
    private string[] Domaines => Accueil.Domaines;

    /// <summary>Texte de la barre de recherche au-dessus de l'arbre du dossier.</summary>
    private string FiltreDeLArbre { get; set; } = string.Empty;

    // Le compte affiche en haut de l'ecran ne porte que sur les branches
    // que le login courant a le droit de voir.
    private IReadOnlyList<NoeudGed> DossiersVisibles
        => AccesGed.EnfantsVisibles(Arbre, Domaines, AjoutsArbre, MasquesArbre);

    /// <summary>Un ecran plein recouvre l'accueil et le titre : un ecran de
    /// procedure (.rig-proc) ou une affaire ouverte (.rig-vged). Le rond de
    /// profil passe alors dans le bandeau, seul reste visible au-dessus.</summary>
    private bool AccueilRecouvert => ProcOuverte is not null || DossierOuvert is not null;

    /// <summary>Le login vient de changer (rond de profil de l'accueil) : un noeud
    /// devenu invisible ne doit pas rester selectionne ni ouvert.</summary>
    private void ApresChangementLogin()
    {
        if (NoeudSelectionne is not null
            && !ArbreVisible().Any(n => ReferenceEquals(n, NoeudSelectionne)))
        {
            NoeudSelectionne = null;
            ApercuNoeud = null;
            GuideVisible = false;
        }
        if (DocumentFerme is not null && !ArbreVisible().Any(n => ReferenceEquals(n, DocumentFerme)))
            DocumentFerme = null;
    }

    // ---------------------------------------------------------------
    // Validation hierarchique : un login sans ecriture directe SOUMET ses
    // modifications, un superieur les valide. Voir Metier/ValidationModifications.cs.
    // ---------------------------------------------------------------
    private sealed class DemandeModification
    {
        public required ModificationProposee Info { get; set; }
        public required Action Appliquer { get; init; }
    }

    private readonly List<DemandeModification> Validations = new();
    private int NumeroValidation;

    /// <summary>
    /// Passe le geste par la file de validation quand le login n'a pas le
    /// droit d'ecrire en direct. Rend true si le geste a ete SOUMIS (donc
    /// PAS applique) : l'appelant s'arrete alors la.
    /// </summary>
    private bool Soumettre(string geste, string cible, string detail, Action appliquer)
    {
        if (CompteCourant.PeutModifierDirect) return false;
        Validations.Add(new DemandeModification
        {
            Info = new ModificationProposee(++NumeroValidation, geste, cible, detail,
                                            CompteCourant.Nom, DateTime.Now),
            Appliquer = appliquer,
        });
        return true;
    }

    private void ValiderModification(DemandeModification d)
    {
        if (!CompteCourant.PeutValider || !d.Info.EstEnAttente) return;
        d.Appliquer();
        d.Info = d.Info with { Etat = EtatModification.Validee, Decideur = CompteCourant.Nom };
    }

    private void RejeterModification(DemandeModification d)
    {
        if (!CompteCourant.PeutValider || !d.Info.EstEnAttente) return;
        d.Info = d.Info with { Etat = EtatModification.Rejetee, Decideur = CompteCourant.Nom };
    }

    /// <summary>Les noeuds que le login courant peut voir, ajouts compris.</summary>
    private IEnumerable<NoeudGed> ArbreVisible()
    {
        var pile = new Stack<NoeudGed>();
        pile.Push(Arbre);
        while (pile.Count > 0)
        {
            var n = pile.Pop();
            yield return n;
            foreach (var e in AccesGed.EnfantsVisibles(n, Domaines, AjoutsArbre, MasquesArbre)) pile.Push(e);
        }
    }

    // ================= MODE TACHE (task driven) =================
    // Une alerte n'est pas une ligne a lire : c'est l'INSTANCE d'une recette
    // (Metier/RecetteTache.cs). Tant qu'une tache est ouverte, l'arbre et la
    // fiche se replient sur ce que la recette declare. Rien n'est supprime :
    // « Afficher tout le dossier » remet la vue entiere, et le nombre de
    // clics dit si la recette est incomplete.
    private RecetteTache? RecetteActive;

    /// <summary>L affaire sur laquelle la tache repliee est ouverte.</summary>
    private string? AffaireDeLaTache;
    private bool ToutLeDossier;

    /// <summary>Combien de fois l'utilisateur a du rouvrir la vue entiere.
    /// Mesure de qualite de la recette : beaucoup de clics = recette trop
    /// etroite. Journalise pour que le comptage sorte de l'ecran.</summary>
    private int ClicsToutAfficher;

    /// <summary>L'effet de la checklist sur lequel l'arbre est vise, s'il y en a un.</summary>
    private string EffetCible = "";

    /// <summary>
    /// La recette appliquee A L'ARBRE : nulle quand tout est affiche. Quand
    /// une ligne de la checklist est visee, la recette est restreinte aux
    /// pieces de CET effet -- la checklist pilote l'arbre.
    /// </summary>
    private RecetteTache? RecetteArbre
        => ToutLeDossier ? null
           : EffetCible.Length > 0 ? RecetteActive?.PourEffet(EffetCible)
           : RecetteActive;

    /// <summary>
    /// Clic sur une ligne d'effet : l'arbre se filtre sur la piece attendue.
    /// Un 2e clic sur la meme ligne revient a la tache entiere -- rien ne
    /// reste coince sur un filtre qu'on ne saurait pas defaire.
    /// </summary>
    private void ViserEffet(EffetRecette e)
    {
        if (e.Piece.Length == 0) return;
        EffetCible = EffetCible == e.Canal ? "" : e.Canal;
    }

    /// <summary>Recopie dans la trace les valeurs que le flux EDI porte pour
    /// les champs de cette recette. Sans effet si le flux n en propose aucune.</summary>
    private void ProposerLesValeursDuFlux(RecetteTache recette, string affaire)
    {
        foreach (var champ in recette.Champs)
        {
            if (SimulationEdi.ValeurProposee(champ.Table, champ.Colonne) is not { } propose) continue;
            var cle = RecetteTache.Cle(champ);
            Etat.NoterModification(affaire, new ModificationChamp(
                DateTime.Now, SimulationEdi.Message.Fichier,
                $"Flux EDI > {SimulationEdi.Message.Emetteur}", champ.Libelle, cle,
                Etat.DerniereValeur(affaire, cle) ?? string.Empty, propose));
        }
    }

    private void OuvrirTache(RecetteTache recette, string numeroDossier)
    {
        // CE QUE LE FLUX A DEJA DIT N EST PAS A RETAPER. Quand l affaire vient
        // d un flux EDI qui porte les valeurs, elles sont ecrites avant meme
        // que la fiche s ouvre -- par le MEME geste que la saisie a la main
        // (la trace des modifications), donc visibles dans l historique avec
        // le fichier pour auteur, et modifiables comme n importe quelle
        // valeur. Un champ dont le flux ne dit rien reste vide : on ne
        // remplit jamais a la place du greffier ce que personne n a declare.
        if (numeroDossier == SimulationEdi.Dossier)
            ProposerLesValeursDuFlux(recette, numeroDossier);

        RecetteActive = recette;
        AffaireDeLaTache = numeroDossier;
        ToutLeDossier = false;
        EffetCible = "";
        LigneCourante = 1;
        ReprendreTache(recette, numeroDossier);
        OuvrirParNumero(numeroDossier);
        // La tache mene DIRECTEMENT au seul endroit qui porte ses champs.
        var fiche = ArbreVisible().FirstOrDefault(n => n.EstFiche
                                                       && n.Libelle == InformationsDossier.LibelleNoeud);
        if (fiche is not null)
        {
            foreach (var n in ArbreVisible())
            {
                if (!n.EstPiece && !n.EstFiche && n.Descendants().Any(d => ReferenceEquals(d, fiche)))
                    NoeudsOuverts.Add(n);
            }
            OuvrirApercu(fiche);
            DonneesVisible = true;
        }
    }

    private void FermerTache()
    {
        RecetteActive = null;
        AffaireDeLaTache = null;
        ToutLeDossier = false;
        EffetCible = "";
    }

    /// <summary>
    /// Les champs de la tache encore vides. Ils sont lus dans la TRACE des
    /// modifications de l'affaire (qui a ecrit quoi, quand) : c'est cette
    /// trace qui prouve la fin de la tache, pas l'etat de l'ecran.
    /// </summary>
    private ChampRecette[] ChampsManquants()
        => RecetteActive is null || DossierOuvert is null
            ? []
            : RecetteActive.Manquants(
                cle => Etat.DerniereValeur(DossierOuvert.Numero, cle), NbLignesTache);

    /// <summary>Les cases exigees encore vides, avec leur rang de ligne.</summary>
    private (ChampRecette Champ, int Ligne)[] TrousDeLaTache()
        => RecetteActive is null || DossierOuvert is null
            ? []
            : RecetteActive.ManquantsParLigne(
                cle => Etat.DerniereValeur(DossierOuvert.Numero, cle), NbLignesTache);

    /// <summary>
    /// Le nombre de CASES a remplir : un champ repetable en vaut une par
    /// ligne ouverte. C'est ce total qui rend le compte honnete quand la
    /// tache porte trois dirigeants.
    /// </summary>
    private int CasesExigees()
        => RecetteActive is null
            ? 0
            : RecetteActive.ChampsObligatoires.Sum(c => c.Repetable ? NbLignesTache : 1);

    /// <summary>Nomme les cases manquantes, avec leur ligne quand il y en a plusieurs.</summary>
    private string NommerTrous((ChampRecette Champ, int Ligne)[] trous)
        => string.Join(", ", trous.Take(4).Select(t =>
               t.Champ.Repetable && NbLignesTache > 1
                   ? $"{t.Champ.Libelle} ({RecetteActive!.LibelleLigne} {t.Ligne})"
                   : t.Champ.Libelle))
           + (trous.Length > 4 ? $" et {trous.Length - 4} autre(s)" : "");

    /// <summary>La recette que l'alerte de lot demande d'ouvrir, s'il y en a une.</summary>
    private string LotDemande = "";

    /// <summary>La ligne en cours de saisie (dirigeant 1, 2, 3...).</summary>
    private int LigneCourante = 1;

    /// <summary>Combien de lignes cette tache a ouvertes sur cette affaire.</summary>
    private int NbLignesTache
        => RecetteActive is null || DossierOuvert is null
            ? 1
            : Etat.NbLignesTache(RecetteActive.Code, DossierOuvert.Numero);

    /// <summary>Combien de champs exiges manquent SUR CETTE LIGNE.</summary>
    private int TrousDeLaLigne(int rang)
        => RecetteActive is null || DossierOuvert is null
            ? 0
            : RecetteActive
                .ManquantsParLigne(cle => Etat.DerniereValeur(DossierOuvert.Numero, cle), NbLignesTache)
                .Count(x => x.Ligne == rang || !x.Champ.Repetable && rang == 1);

    private void AjouterLigneTache()
    {
        if (RecetteActive is null || DossierOuvert is null) return;
        LigneCourante = Etat.AjouterLigneTache(RecetteActive.Code, DossierOuvert.Numero);
        Etat.Journaliser(DossierOuvert.Numero,
            $"Tache {RecetteActive.Code} : {RecetteActive.LibelleLigne} {LigneCourante} ajoute par {Utilisateur}");
    }

    private void RetirerLigneTache()
    {
        if (RecetteActive is null || DossierOuvert is null) return;
        var n = Etat.RetirerLigneTache(RecetteActive.Code, DossierOuvert.Numero);
        LigneCourante = Math.Min(LigneCourante, n);
    }

    /// <summary>
    /// Vrai si la PIECE qui atteste cet effet est deposee dans l'arbre du
    /// dossier. C'est la preuve visible a l'ecran, et c'est elle qui coche la
    /// case : une coche posee a la main ne prouvait rien.
    /// </summary>
    private bool EffetAtteste(EffetRecette e)
        => RecetteActive is not null
           && RecetteActive.EffetAtteste(e.Canal, PieceDansLArbre);

    /// <summary>Une piece de ce libelle est-elle deposee quelque part dans l'arbre ?</summary>
    private bool PieceDansLArbre(string motif)
        => ArbreVisible().Any(n => n.EstPiece
                                   && n.Libelle.Contains(motif, StringComparison.OrdinalIgnoreCase));

    /// <summary>
    /// Vrai si cet effet est traite : soit sa piece est deposee (preuve), soit
    /// il a ete force a la main -- ce qui reste possible pour les canaux
    /// qu'aucun document n'atteste (une notification, par exemple).
    /// </summary>
    private bool EffetCoche(string canal)
        => RecetteActive is not null && DossierOuvert is not null
           && (RecetteActive.EffetAtteste(canal, PieceDansLArbre)
               || Etat.EffetTraite(RecetteActive.Code, DossierOuvert.Numero, canal));

    /// <summary>Les publications et notifications encore a traiter.</summary>
    private EffetRecette[] EffetsRestants()
        => RecetteActive is null || DossierOuvert is null
            ? []
            : RecetteActive.EffetsRestants(EffetCoche);

    /// <summary>Une ligne de la checklist de SAISIE : un champ exige (ou
    /// propose) de la recette, pour UNE ligne, avec ce qui la coche.</summary>
    private sealed record CaseSaisie(ChampRecette Champ, int Ligne, string Libelle,
                                     bool Exige, bool Rempli, string Valeur);

    /// <summary>
    /// La checklist de saisie : un champ repetable donne UNE ligne par rang
    /// ouvert (« Patronyme du dirigeant - Dirigeant 2 »). La coche vient de
    /// la TRACE du dossier, jamais d'un clic : une valeur effacee decoche.
    /// </summary>
    private CaseSaisie[] CasesDeSaisie()
    {
        if (RecetteActive is null || DossierOuvert is null) return [];
        var cases = new List<CaseSaisie>();
        foreach (var champ in RecetteActive.Champs)
        {
            var rangs = champ.Repetable
                ? Enumerable.Range(1, Math.Max(1, NbLignesTache))
                : Enumerable.Range(1, 1);
            foreach (var rang in rangs)
            {
                var cle = RecetteTache.Cle(champ, rang);
                var valeur = Etat.DerniereValeur(DossierOuvert.Numero, cle) ?? string.Empty;
                cases.Add(new CaseSaisie(champ, rang,
                    champ.Repetable ? $"{champ.Libelle} - {RecetteActive.LibelleLigne} {rang}" : champ.Libelle,
                    RecetteActive.EstExige(champ, null),
                    !string.IsNullOrWhiteSpace(valeur), valeur));
            }
        }
        return cases.ToArray();
    }

    /// <summary>Coche ou decoche un effet, et le note au journal du dossier.</summary>
    private void BasculerEffet(EffetRecette e)
    {
        if (RecetteActive is null || DossierOuvert is null) return;
        Etat.BasculerEffet(RecetteActive.Code, DossierOuvert.Numero, e.Canal);
        Etat.Journaliser(DossierOuvert.Numero,
            $"Tache {RecetteActive.Code} - {e.Libelle} : "
            + (EffetCoche(e.Canal) ? "traite" : "remis a faire") + $" par {Utilisateur}");
    }

    /// <summary>
    /// La tache ne se clot que si SES champs sont ecrits ET si tout ce
    /// qu'elle entraine ailleurs a ete traite.
    /// </summary>
    private bool TachePeutSeClore()
        => RecetteActive is not null
           && ChampsManquants().Length == 0
           && EffetsRestants().Length == 0;

    /// <summary>Ce qui empeche de terminer, dit en clair sur le bouton.</summary>
    private string RaisonBlocage()
    {
        if (RecetteActive is null) return "";
        var champs = TrousDeLaTache();
        if (champs.Length > 0) return "Renseigner d'abord : " + NommerTrous(champs);
        var effets = EffetsRestants();
        if (effets.Length > 0)
            return "Reste à traiter : " + string.Join(", ", effets.Select(e => e.Libelle));
        return "Terminer la tache et retirer son alerte";
    }

    /// <summary>
    /// Termine la tache : elle est inscrite comme faite (qui, quand), le
    /// journal du dossier en garde la ligne, et son ALERTE ne se releve plus.
    /// </summary>
    private void TerminerTache()
    {
        if (RecetteActive is null || DossierOuvert is null) return;
        if (!TachePeutSeClore()) return;

        var code = RecetteActive.Code;
        var valeurs = string.Join(", ", RecetteActive.Champs
            .Select(c => $"{c.Libelle} = {Etat.DerniereValeur(DossierOuvert.Numero, RecetteTache.Cle(c))}"));
        Etat.CloreTache(code, DossierOuvert.Numero, Utilisateur);
        SaisieTenue.Garder<TacheGardee>(SaisieTenue.Tache, ContexteTache(DossierOuvert.Numero, RecetteActive), null, toutDeSuite: true);
        var propage = string.Join(", ", RecetteActive.EffetsObligatoires.Select(e => e.Libelle));
        Etat.Journaliser(DossierOuvert.Numero,
            $"Tache {code} terminee par {Utilisateur} : {valeurs} - propage : {propage}");

        RecetteActive = null;
        ToutLeDossier = false;
        // L'alerte correspondante disparait de la file : une tache faite ne
        // doit pas revenir. Le releve est refait sur l'etat a jour.
        Accueil.RelevePerf();
        Accueil.ReleverAlertes();
    }

    private void BasculerToutLeDossier()
    {
        ToutLeDossier = !ToutLeDossier;
        if (ToutLeDossier) CompterToutAffiche();
    }

    /// <summary>Un clic sur « Afficher tout » : compte et trace.</summary>
    private void CompterToutAffiche()
    {
        ClicsToutAfficher++;
        if (DossierOuvert is not null && RecetteActive is not null)
            Etat.Journaliser(DossierOuvert.Numero,
                $"Tache {RecetteActive.Code} : vue entière rouverte ({ClicsToutAfficher} fois)");
    }

    /// <summary>Les dossiers que la tache replie, et les pieces qu'ils portent.</summary>
    private (int Branches, int Pieces) Replies()
    {
        if (RecetteActive is null) return (0, 0);
        var branches = 0;
        var pieces = 0;
        var pile = new Stack<NoeudGed>();
        pile.Push(Arbre);
        while (pile.Count > 0)
        {
            var n = pile.Pop();
            var tous = AccesGed.EnfantsVisibles(n, Domaines, AjoutsArbre, MasquesArbre);
            var gardes = AccesGed.EnfantsVisibles(n, Domaines, AjoutsArbre, MasquesArbre, RecetteActive);
            foreach (var e in tous)
            {
                if (gardes.Any(g => ReferenceEquals(g, e))) { pile.Push(e); continue; }
                branches++;
                pieces += e.NbPieces;
            }
        }
        return (branches, pieces);
    }

    private int BranchesMasquees => Replies().Branches;
    private int PiecesMasquees => Replies().Pieces;

    // ---- Bouton « Nouveau » de l'arbre : cree un dossier ou une piece ----
    private readonly Dictionary<NoeudGed, List<NoeudGed>> AjoutsArbre = AccesGed.NouveauxAjouts();
    private readonly HashSet<NoeudGed> MasquesArbre = AccesGed.NouveauxMasques();
    private readonly Dictionary<NoeudGed, string> LibellesArbre = AccesGed.NouveauxLibelles();
    private bool NouveauOuvert;

    // Renommage sur place et menu du clic droit.
    private NoeudGed? NoeudRenomme;
    private NoeudGed? MenuNoeud;
    private double MenuX, MenuY;

    /// <summary>Le libelle affiche d'un noeud : celui d'un renommage sinon le sien.</summary>
    private string Libelle(NoeudGed n)
        => LibellesArbre.TryGetValue(n, out var l) ? l : n.Libelle;

    /// <summary>Pose un libelle reecrit ET le retient dans accueil.json.</summary>
    private void PoserLibelle(NoeudGed n, string texte)
    {
        LibellesArbre[n] = texte;
        MemoriserArbre();
    }

    /// <summary>
    /// Retient l'arbre de l'affaire ouverte apres CHAQUE geste (creation,
    /// suppression, renommage, repli d'un sous-dossier, carte ouverte). Les
    /// collections ci-dessus sont indexees par reference d'objet : sans cette
    /// ecriture, tout ce que l'utilisateur ajoute dans l'arbre part a la fermeture.
    /// </summary>
    private void MemoriserArbre()
    {
        if (DossierOuvert is null) return;
        var cartes = CartesOuvertes();
        Etat.EnregistrerArbreGed(CleDeLArbre(CleAffaire),
            PersistanceGed.Capturer(Arbre, AjoutsArbre, MasquesArbre, LibellesArbre, SousDossiersReplies, cartes));
        CartesRetenues.Clear();
        CartesRetenues.UnionWith(cartes);
    }

    private void OuvrirNouveau()
    {
        NouveauOuvert = true;
    }

    private void NouveauSous(NoeudGed dossier)
    {
        NoeudSelectionne = dossier;
        MenuNoeud = null;
        NouveauOuvert = true;
    }

    private void OuvrirMenuNoeud((NoeudGed Noeud, double ClientX, double ClientY) e)
    {
        MenuNoeud = e.Noeud;
        MenuX = e.ClientX;
        MenuY = e.ClientY;
        NoeudRenomme = null;
    }

    private void FermerMenu() => MenuNoeud = null;

    private void DemarrerRenommage(NoeudGed n)
    {
        MenuNoeud = null;
        NoeudRenomme = n;
    }

    /// <summary>Renommage valide dans l'arbre. Texte vide = on abandonne.</summary>
    private void ValiderRenommage((NoeudGed Noeud, string Texte) e)
    {
        var texte = e.Texte.Trim();
        var noeud = e.Noeud;
        if (texte.Length > 0
            && !Soumettre("Renommer", Libelle(noeud), $"nouveau nom : {texte}",
                          () => PoserLibelle(noeud, texte)))
        {
            PoserLibelle(noeud, texte);
        }
        NoeudRenomme = null;
    }

    /// <summary>
    /// Suppression : le jeu de demonstration fige les enfants d'un dossier,
    /// on MASQUE donc le noeud. Un element ajoute a la main part vraiment.
    /// </summary>
    private void SupprimerNoeud(NoeudGed n)
    {
        MenuNoeud = null;
        if (ReferenceEquals(n, Arbre)) return;
        if (Soumettre("Supprimer", Libelle(n), "", () => AppliquerSuppression(n))) return;
        AppliquerSuppression(n);
    }

    private void AppliquerSuppression(NoeudGed n)
    {
        var retire = false;
        foreach (var liste in AjoutsArbre.Values)
            retire |= liste.RemoveAll(x => ReferenceEquals(x, n)) > 0;
        if (!retire) MasquesArbre.Add(n);
        foreach (var d in n.Descendants()) NoeudsOuverts.Remove(d);
        NoeudsOuverts.Remove(n);
        if (ReferenceEquals(NoeudSelectionne, n)) { NoeudSelectionne = null; ApercuNoeud = null; GuideVisible = false; }
        if (DocumentFerme is not null && (ReferenceEquals(DocumentFerme, n) || n.Descendants().Any(x => ReferenceEquals(x, DocumentFerme))))
            DocumentFerme = null;
        if (ReferenceEquals(NoeudRenomme, n)) NoeudRenomme = null;
        MemoriserArbre();
    }

    private void Dupliquer(NoeudGed n)
    {
        MenuNoeud = null;
        if (Soumettre("Dupliquer", Libelle(n), "", () => AppliquerDuplication(n))) return;
        AppliquerDuplication(n);
    }

    private void AppliquerDuplication(NoeudGed n)
    {
        var parent = ParentDe(n) ?? Arbre;
        var copie = n.EstPiece
            ? AccesGed.NouvellePiece($"{Libelle(n)} (copie)", n.Extension, DateDepot)
            : AccesGed.NouveauDossier($"{Libelle(n)} (copie)");
        Inserer(parent, copie);
        NoeudSelectionne = copie;
        NoeudRenomme = copie;
        RetenirNoeud(copie);
    }

    private void ToutDeplier(NoeudGed n)
    {
        MenuNoeud = null;
        NoeudsOuverts.Add(n);
        foreach (var d in n.Descendants()) if (!d.EstPiece) NoeudsOuverts.Add(d);
        // Les sous-dossiers d'une carte ont leur propre repli (« Par dossier », PlanTravailSuivi.cs) : sans lui, « Tout déplier » les
        // laissait fermes.
        if (SousDossiersReplies.RemoveWhere(s => ReferenceEquals(s, n) || Range(n, s)) > 0) MemoriserArbre();
    }

    private void ToutReplier(NoeudGed n)
    {
        MenuNoeud = null;
        foreach (var d in n.Descendants()) NoeudsOuverts.Remove(d);
        NoeudsOuverts.Remove(n);
        // Un sous-dossier n'est pas une carte : c'est son intertitre qui se replie.
        if (EstSousDossier(n) && SousDossiersReplies.Add(n)) MemoriserArbre();
    }

    /// <summary>Le dossier qui porte ce noeud, ajouts manuels compris.</summary>
    private NoeudGed? ParentDe(NoeudGed n)
    {
        foreach (var candidat in ArbreVisible())
        {
            if (candidat.Enfants.Any(e => ReferenceEquals(e, n))) return candidat;
            if (AjoutsArbre.TryGetValue(candidat, out var l) && l.Any(e => ReferenceEquals(e, n)))
                return candidat;
        }
        return null;
    }

    private void Inserer(NoeudGed cible, NoeudGed element)
    {
        if (!AjoutsArbre.TryGetValue(cible, out var liste))
        {
            liste = new List<NoeudGed>();
            AjoutsArbre[cible] = liste;
        }
        liste.Add(element);
        NoeudsOuverts.Add(cible);
        MemoriserArbre();
    }

    /// <summary>Ou l'element va : le dossier clique, sinon la racine de l'affaire.</summary>
    private NoeudGed DossierCible
        => NoeudSelectionne is not null && !NoeudSelectionne.EstPiece ? NoeudSelectionne : Arbre;

    /// <summary>
    /// Une nature cliquee dans la grille : l'element est cree tout de suite
    /// avec un libelle par defaut, puis se nomme SUR PLACE dans l'arbre.
    /// </summary>
    private void AjouterElement(string nature)
    {
        var cible = DossierCible;
        var element = AccesGed.NouveauSelonNature(nature, DateDepot);
        NouveauOuvert = false;
        if (Soumettre("Creer", Libelle(cible), $"nouvel element : {element.Libelle}",
                      () => Inserer(cible, element))) return;
        Inserer(cible, element);
        NoeudSelectionne = element;
        NoeudRenomme = element;
        RetenirNoeud(element);
    }

    // ---- Les PIECES du classeur (plan « Vue du dossier = coeur des actions », lot 4, 20/11/2026) ----

    /// <summary>Le geste « arbreJoindre » : le dossier qui recoit le fichier, son nom, son contenu en base64.</summary>
    private sealed record GesteJoindreFichier(string Id, string Nom, string Contenu);

    /// <summary>
    /// JOINDRE UN FICHIER (glisse sur une carte ou un dossier du classeur, ou choisi par « Joindre un
    /// fichier ») : il est range avec les pieces jointes de l'affaire (PiecesJointes.Ranger), pose
    /// dans le dossier vise comme un element cree -- retenu avec l'arbre, meme validation
    /// hierarchique -- et s'ouvre dans la colonne du document. La page n'envoie qu'un fichier
    /// accepte : un refus ici est une erreur franche, comme un geste inconnu.
    /// </summary>
    private void JoindreFichier(NoeudGed cible, string nom, byte[] contenu)
    {
        if (DossierOuvert is null) return;
        if (cible.EstPiece || cible.EstFiche)
            throw new InvalidOperationException($"« {Libelle(cible)} » n'est pas un dossier : on n'y joint pas de fichier.");
        if (PiecesJointes.Refus(nom, contenu) is { } refus) throw new InvalidOperationException(refus);
        var dossierPieces = AccueilEtat.DossierPiecesJointes;
        var affaire = CleAffaire;
        if (Soumettre("Joindre", Libelle(cible), $"piece jointe : {nom}",
                      () => Inserer(cible, PiecesJointes.Ranger(dossierPieces, affaire, nom, contenu, DateTime.Today))))
            return;
        var piece = PiecesJointes.Ranger(dossierPieces, affaire, nom, contenu, DateTime.Today);
        Inserer(cible, piece);
        // Comme « Kbis a jour » (AfficherKbis) : sa carte s'ouvre et la piece s'y montre choisie, mode
        // tache compris (un ajout n'est jamais replie, AccesGed.EnfantsVisibles).
        OuvrirDepuisHistorique(piece);
        if (!GuideVisible || !ReferenceEquals(ApercuNoeud, piece)) OuvrirApercu(piece);
        RetenirNoeud(piece);
    }

    /// <summary>Les pieces qu'un dossier range, sous-dossiers compris, telles que ce login les voit.</summary>
    private List<NoeudGed> PiecesDe(NoeudGed dossier)
        => AccesGed.PiecesSous(dossier, Domaines, AjoutsArbre, MasquesArbre).ToList();

    private static string NombreDePieces(int n) => n + (n == 1 ? " pièce" : " pièces");

    /// <summary>Ce que la modale annonce pour ce noeud : le libelle d'une piece, ou celui d'un
    /// dossier suivi du nombre de pieces qu'il range (« Pieces jointes (5 pieces) »).</summary>
    private string CibleDeLaModale(NoeudGed n)
        => n.EstPiece ? Libelle(n) : $"{Libelle(n)} ({NombreDePieces(PiecesDe(n).Count)})";

    /// <summary>« Imprimer » du menu : une piece, ou un dossier entier -- toutes ses pieces,
    /// sous-dossiers compris (_Print recursif de RIG v2). La modale d'impression dit combien.</summary>
    private void ImprimerNoeud(NoeudGed n)
    {
        if (SortirLesPieces(n, mail: false)) return;
        MenuNoeud = null;
        var cible = CibleDeLaModale(n);
        OuvrirImpression();
        ImpressionDe = cible;
    }

    /// <summary>« Envoyer par mail » du menu : une piece, ou un dossier entier (_EnvoiDossierParMail).</summary>
    private void EnvoyerNoeud(NoeudGed n)
    {
        if (SortirLesPieces(n, mail: true)) return;
        MenuNoeud = null;
        OuvrirEnvoiMail(CibleDeLaModale(n), Libelle(n));
    }

    /// <summary>« Ouvrir dans une fenetre » du menu : la piece s'ouvre, puis sort dans sa fenetre
    /// (le geste « detacher » de la colonne du document).</summary>
    private void OuvrirNoeudDansUneFenetre(NoeudGed n)
    {
        MenuNoeud = null;
        if (!n.EstPiece) return;
        OuvrirDepuisHistorique(n);
        if (!ReferenceEquals(ApercuNoeud, n)) OuvrirApercu(n);
        // Un document du greffe en cours de lecture sort quand il arrive.
        if (DetacherQuandLu(n)) return;
        DetacherDocument();
    }

    /// <summary>Le menu du clic droit, selon la nature du noeud (Modales.tsx, MenuNoeud).</summary>
    private MenuNoeudVue VueMenuNoeud(NoeudGed n)
    {
        var libelle = Libelle(n);
        // Un dossier numerote se copie par son numero (« Copier le n° »), le reste par son libelle.
        var numero = n.EstPiece || n.EstFiche ? null : AccesGed.NumeroDe(libelle);
        return new MenuNoeudVue(libelle, MenuX, MenuY, n.EstPiece,
                                n.EstPiece || n.EstFiche ? 0 : PiecesDe(n).Count,
                                numero ?? libelle, numero is not null) { Refus = RefusDuGreffe(n) };
    }

    /// <summary>La date d'un element cree dans l'arbre : celle du jeu sur la demonstration, le jour meme sur un dossier du greffe.</summary>
    private string DateDepot => Reel(DossierOuvert?.Numero) is null ? "10/09/2026" : Jour(DateTime.Today);
    private const string Greffe = "9999";

    /// <summary>Theme d'affichage courant (code de ThemesRig), tenu par la session
    /// de l'accueil. Le fond de la fenetre WPF le suit (FenetreInterop.AppliquerFond),
    /// <html> aussi (ile ThemeRig).</summary>
    private string Theme => Accueil.Theme;

    internal (string Theme, string FondUni, string Panneaux, string Icones, int TailleTextes, int TailleIcones) Apparence
    {
        get => (Theme, Etat.FondUni, Etat.Panneaux, Etat.Icones, Etat.TailleTextes, Etat.TailleIcones);
        // La copie de l'onglet doit aussi etre a jour pour son prochain Enregistrer().
        // Seul le geste de l'accueil enregistre le changement.
        set => (Etat.Theme, Etat.FondUni, Etat.Panneaux, Etat.Icones, Etat.TailleTextes, Etat.TailleIcones) = value;
    }

    internal event Action? ApparenceChange;

    /// <summary>Le panneau « Apparence » est ouvert et visible : l'accueil n'est couvert par aucun ecran.</summary>
    internal bool ApparenceEnReglage => Accueil.PanneauTuilesOuvert && !AccueilRecouvert;

    // ================= Apercu d'une piece et impression =================
    private NoeudGed? ApercuNoeud;
    /// <summary>La page ou le PDF de la piece s'ouvre : 1, sauf depuis la page « Recherche »,
    /// qui l'ouvre a la page du passage lu (geste « rechercheOuvrir », PlanTravailPalette.cs).</summary>
    private int ApercuPage = 1;
    private string ApercuMessage = "";
    private bool ImpressionOuverte;
    private string ImprImprimante = ArbreDemo.Imprimantes[0];
    private string ImprFileDifferee = ArbreDemo.FilesDifferees[0];
    private string ImprTypePapier = ArbreDemo.TypesPapier[0];
    private int ImprExemplaires = 1;
    private bool ImprRectoVerso;

    /// <summary>
    /// Clic dans l'arbre : un dossier se replie, une PIECE s'ouvre en apercu.
    /// La selection reste posee pour le panneau de saisie guidee.
    /// Demande du 15/09/2026 : sans formulaire (dossier) la colonne des
    /// donnees se ferme ; sans apercu (fiche, dossier) celle du document aussi.
    /// </summary>
    private void OuvrirApercu(NoeudGed n)
    {
        ChoisirNoeud(n);
        if (PlacerSurInformations(n)) { GuideVisible = false; return; }
        if (!n.EstPiece) { DonneesVisible = false; GuideVisible = false; return; }
        ApercuNoeud = n;
        ApercuMessage = "";
        ImpressionOuverte = false;
        GuideVisible = true;
        // Les donnees affichees a cote suivent la piece ouverte.
        CodeEtapeGuide = EtapeDuNoeud(n).Code;
        SuivreEtape(EtapeDuNoeud(n));
        // Son PDF s'ouvre en page 1 (la page « Recherche » la change ensuite).
        ApercuPage = 1;
        LireLeDocument(n);
        PublierDocument();
    }

    /// <summary>
    /// « Informations du dossier » dans le bloc du milieu : au clic sur la fiche,
    /// ou des que « Dossier RCS » est DEPLIE (demande du 15/09/2026).
    /// </summary>
    private bool PlacerSurInformations(NoeudGed n)
    {
        var fiche = n.EstFiche ? n
            : NoeudsOuverts.Contains(n) ? ArbreDemo.FicheADeplier(n) : null;
        if (fiche is null) return false;
        NoeudSelectionne = fiche;
        DonneesVisible = true;
        return true;
    }

    /// <summary>
    /// Recopie la piece courante vers les fenetres detachees QUI L'AFFICHENT
    /// deja : editer le formulaire met a jour la bonne fenetre, sans ecraser
    /// les autres documents sortis.
    /// </summary>
    private void PublierDocument()
    {
        if (FenetresDetachees.Count == 0 || ApercuNoeud is null) return;
        var valeurs = ValeursDocument(ApercuNoeud).Select(v => (v.Libelle, v.Valeur)).ToList();
        foreach (var f in FenetresDetachees)
        {
            if (ReferenceEquals(Partage!.Emplacement(f.Rang).Piece, ApercuNoeud))
                Partage!.Publier(f.Rang, ApercuNoeud, valeurs);
        }
    }

    private void FermerApercu()
    {
        // La croix ferme la colonne, mais la piece reste a portee de l'oeil des etapes et de « Document ».
        DocumentFerme = ApercuNoeud;
        ApercuNoeud = null;
        ImpressionOuverte = false;
        // Demande du 15/09/2026 : la croix ferme directement la colonne de
        // droite -- il n'existe plus de vue « Aucune piece ouverte ».
        GuideVisible = false;
    }

    /// <summary>
    /// La piece que la croix du document a fermee, dans l'affaire ouverte. Sans elle, l'oeil
    /// des etapes rouvrait la colonne de droite VIDE, sans croix pour la refermer (22/11/2026,
    /// PlanTravailCheck 19). Oubliee quand l'affaire change ou que la piece quitte l'arbre.
    /// </summary>
    private NoeudGed? DocumentFerme;

    /// <summary>Ce que l'oeil des etapes et « Document » remontrent : la piece restee ouverte
    /// (sortie dans une fenetre), sinon celle que la croix a fermee. Nul : ils ne s'affichent pas.</summary>
    private NoeudGed? DocumentAReafficher => ApercuNoeud ?? DocumentFerme;

    /// <summary>Geste « afficherDocument » (oeil des etapes, « Document » de l'entete).</summary>
    private void ReafficherDocument()
    {
        if (DocumentAReafficher is not { } piece) return;
        if (ApercuNoeud is null)
        {
            ApercuNoeud = piece;
            ApercuMessage = "";
        }
        DocumentFerme = null;
        GuideVisible = true;
    }

    private void OuvrirImpression()
    {
        if (GesteNonBranche("Imprimer")) return;
        // La piece ouverte, sauf si la barre d'actions vise autre chose ensuite (ImpressionDe).
        ImpressionDe = null;
        ImpressionOuverte = true;
    }

    /// <summary>
    /// « Editer » depuis la visionneuse : la piece reste affichee a droite,
    /// l'edition se fait sur place (la colonne de droite EST le document).
    /// </summary>
    private void EditerPiece()
    {
        // Le courrier produit n'a aucun formulaire : la colonne ne lui montre pas « Editer » (VueApercu).
        // fix-ok: mesure rouge (PlanTravailCheck, main 71f90e9) -- EtapeDuNoeud(courrier) = CONTROLE.
        if (ApercuNoeud is null || HorsSaisie(ApercuNoeud)) return;
        NoeudSelectionne = ApercuNoeud;
        // L'etape deduite de la piece : « Editer » ouvre le formulaire QUI
        // correspond au document, pas une page de saisie au hasard.
        CodeEtapeGuide = EtapeDuNoeud(ApercuNoeud).Code;
        SuivreEtape(EtapeDuNoeud(ApercuNoeud));
        DonneesVisible = true;
        ImpressionOuverte = false;
        ApercuMessage = "";
    }

    /// <summary>
    /// Sort la piece courante dans UNE NOUVELLE fenetre. On peut en sortir
    /// PLUSIEURS : chaque appel prend le plus petit rang libre. La fenetre
    /// revient a la position memorisee pour ce rang (demande du 14/09/2026 :
    /// place stable pour qui travaille sur plusieurs ecrans), sinon elle se
    /// pose sur l'autre ecran quand il y en a un.
    /// </summary>
    private void DetacherDocument()
    {
        if (ApercuNoeud is null || DetachementRefuse()) return;
        // Le rang libre se prend sur TOUTES les fenetres de document ouvertes (celles d'un autre onglet sorti,
        // un document recu du serveur, SOC-013) : sur les seules siennes, deux fenetres liraient le meme emplacement.
        var rang = Partage!.RangLibre(FenetreDocument.RangsOuverts());
        Partage!.Publier(rang, ApercuNoeud,
            ValeursDocument(ApercuNoeud).Select(v => (v.Libelle, v.Valeur)).ToList());
        // Demande du 03/12/2026 : la fenetre sortie porte sur le cote la liste des pieces du
        // dossier, pour passer d'un document a l'autre sans revenir a la fenetre principale.
        Partage!.PoserSommaire(rang, SommaireDocuments(), n => ValeursDocument(n));
        if (Reel(DossierOuvert?.Numero) is { } reel) Partage!.Emplacement(rang).PoserDocuments(n => DocumentDuGreffe(reel.Greffe, n), n => LireLeDocument(n));
        var fenetre = new FenetreDocument(rang);
        fenetre.Closed += (_, _) =>
        {
            FenetresDetachees.Remove(fenetre);
            // La piece que la fenetre montrait EN DERNIER : celle choisie dans sa liste, s'il y en a eu une.
            var piece = Partage!.Emplacement(fenetre.Rang).Piece;
            Partage!.Liberer(fenetre.Rang);
            if (VueFermee || piece is null) return;
            // Demande du 15/09/2026 : fermer la fenetre RENVOIE le document
            // dans la colonne de droite, comme avant « Detacher ».
            Planifier(() =>
            {
                ApercuNoeud = piece;
                ApercuMessage = "";
                ImpressionOuverte = false;
                GuideVisible = true;
            });
        };
        FenetresDetachees.Add(fenetre);
        fenetre.Show();
        // Demande du 15/09/2026 : le document sorti ne reste pas AUSSI a
        // droite -- la colonne se ferme pour ne pas faire doublon.
        GuideVisible = false;
        ImpressionOuverte = false;
    }

    /// <summary>Vrai des que la vue est liberee (fermeture de l'application) :
    /// les fenetres qui se ferment alors ne rattachent plus rien.</summary>
    private bool VueFermee;

    /// <summary>
    /// La liste laterale d'une fenetre detachee : les pieces du dossier que l'agent a le droit de
    /// voir, rangees comme l'arbre -- par domaine, celles posees sous le domaine d'abord (« hors
    /// rubrique »), puis une rubrique apres l'autre, sous-dossiers compris. Ajouts et renommages
    /// comptent, les supprimees non ; une fiche (« Informations du dossier ») n'a pas de document.
    /// Chaque rubrique garde la couleur de sa carte dans le classeur (GroupesArbre) : la liste
    /// detachee la montre en intercalaires de la meme teinte.
    /// </summary>
    private List<GroupeSommaire> SommaireDocuments()
    {
        var groupes = new List<GroupeSommaire>();
        var teintes = GroupesArbre();
        foreach (var domaine in AccesGed.EnfantsVisibles(Arbre, Domaines, AjoutsArbre, MasquesArbre))
        {
            if (domaine.EstPiece || domaine.EstFiche) continue;
            var enfants = AccesGed.EnfantsVisibles(domaine, Domaines, AjoutsArbre, MasquesArbre);
            var horsRubrique = enfants.Where(e => e.EstPiece).Select(p => new PieceSommaire(p, Libelle(p))).ToList();
            if (horsRubrique.Count > 0) groupes.Add(new GroupeSommaire(Libelle(domaine), "", horsRubrique));
            foreach (var rubrique in enfants.Where(e => !e.EstPiece && !e.EstFiche))
            {
                var pieces = PiecesDe(rubrique).Select(p => new PieceSommaire(p, Libelle(p))).ToList();
                if (pieces.Count > 0)
                    groupes.Add(new GroupeSommaire(Libelle(domaine), Libelle(rubrique), pieces, teintes.GetValueOrDefault(rubrique)));
            }
        }
        return groupes;
    }

    /// <summary>Ramene tous les documents dans la 3e colonne (ferme leurs fenetres).</summary>
    private void RattacherDocument()
    {
        foreach (var f in FenetresDetachees.ToList()) f.Close();
        FenetresDetachees.Clear();
    }

    /// <summary>
    /// Ce que la saisie a porte SUR ce document : les champs renseignes de
    /// l'etape liee a la piece. C'est le lien « le formulaire affecte le
    /// document » -- l'apercu les affiche sous son entete.
    /// </summary>
    private List<(string Libelle, string Valeur)> ValeursDocument(NoeudGed n)
    {
        // Aussi pour la fenetre detachee (DetacherDocument, PublierDocument), pas seulement l'apercu.
        if (HorsSaisie(n)) return [];
        var etape = EtapeDuNoeud(n);
        var fiche = FicheVue(etape);
        return etape.Champs
                    .Where(c => fiche.TryGetValue(c.Colonne, out var v) && v.Length > 0)
                    .Select(c => (c.Libelle, fiche[c.Colonne]))
                    .ToList();
    }

    private void LancerImpression()
    {
        ImpressionOuverte = false;
        // La confirmation s'affiche sous la piece OUVERTE : un dossier entier ou l'arborescence
        // s'y nomme, sinon on croyait n'avoir imprime qu'elle (parcours du lot 6, 20/11/2026).
        var ou = $"{ImprImprimante} — {ImprExemplaires} ex., papier {ImprTypePapier}"
               + (ImprRectoVerso ? ", recto-verso" : "")
               + $", file {ImprFileDifferee}.";
        ApercuMessage = ImpressionDe is { } quoi ? $"« {quoi} » envoyé à {ou}" : $"Envoyé à {ou}";
    }

    private void Sauvegarder()
    {
        if (EnregistrerLeDocument() || GesteNonBranche("Enregistrer")) return;
        ApercuMessage = $"Enregistre sous {ApercuNoeud?.Libelle}.{ApercuNoeud?.Extension.ToLowerInvariant()}.";
    }

    // ---- Envoi par mail (demande du 15/09/2026, remplace « Transferer »).
    // MAQUETTE : les messages types viennent d'une table en base dans RIG ;
    // ici trois messages fictifs en dur.
    private bool EnvoiMailOuvert;
    private string MailDestinataire = "";
    private int MailMessageIndex;
    private static readonly string[] MailDestinatairesDemo =
        { "avocat.dupont@barreau-exemple.fr", "greffe.civil@exemple.fr", "contact@huissier-exemple.fr" };
    private static readonly (string Titre, string Corps)[] MailMessagesDemo =
    {
        ("Transmission de piece", "Madame, Monsieur, Veuillez trouver ci-joint la piece relative au dossier cite en objet. Cordialement, Le greffe"),
        ("Convocation a l'audience", "Madame, Monsieur, Vous trouverez ci-joint votre convocation. Merci de vous presenter a la date indiquee. Le greffe"),
        ("Demande de pieces complementaires", "Madame, Monsieur, Afin de completer le dossier, merci de nous retourner les pieces mentionnees dans le document joint. Le greffe"),
    };

    /// <param name="quoi">Ce que le mail emporte (<see cref="EnvoiDe"/>) ; null : la piece ouverte.</param>
    /// <param name="cle">Le nom sous lequel sa saisie est gardee ; null : celui de la piece ouverte.</param>
    private void OuvrirEnvoiMail(string? quoi = null, string? cle = null)
    {
        if (GesteNonBranche("Envoyer par mail")) return;
        EnvoiDe = quoi;
        ReprendreMail($"{DossierOuvert?.Numero}|{cle ?? ApercuNoeud?.Libelle}");
        EnvoiMailOuvert = true;
    }

    private void EnvoyerMail()
    {
        EnvoiMailOuvert = false;
        SaisieTenue.Garder<MailGarde>(SaisieTenue.Mail, ContexteMail, null, toutDeSuite: true);
        // Comme l'impression : le dossier entier se nomme sous la piece ouverte.
        var mail = $"« {MailMessagesDemo[MailMessageIndex].Titre} » envoyé à {MailDestinataire.Trim()} (maquette : aucun envoi réel).";
        ApercuMessage = EnvoiDe is { } quoi ? $"« {quoi} » : mail {mail}" : $"Mail {mail}";
    }

    /// <summary>Une page de l'apercu. La decoupe vit dans DocumentPartage :
    /// la fenetre detachee affiche exactement les memes pages.</summary>
    private static string TextePage(NoeudGed n, int feuille)
        => DocumentPartage.TextePage(n, feuille);

    // ================= Menu de gauche =================
    private record Proc(string Code, string Libelle);
    private record Groupe(string Code, string Libelle, string Statut, Proc[] Procs);

    // ================= Navigation metier =================
    /// <summary>Le catalogue du menu de gauche, deplace dans Pont/MenuAccueil.cs
    /// (lot 1 du passage a React). Le plan de travail le relit pour ses
    /// aiguillages : motif et libelle d'un ecran a venir.</summary>
    private readonly Pont.MomentMenu[] Moments = Pont.MenuAccueil.Moments;

    /// <summary>Ouvre l'ecran d'un code sans que l'appelant ait a connaitre son
    /// libelle : le catalogue <see cref="Groupes"/> reste la seule source.</summary>
    private void OuvrirCode(string code)
    {
        // Ouvert d'ailleurs que par une entree a groupe (Pont/MenuAccueil.cs, EntreeMenu.Groupe) : l'ecran entier, sous son entree sans groupe
        // et la pastille de son operation (MenuAccueil.VerbeDe).
        GroupesDesEcrans.Remove(code);
        OperationsDesOnglets.Remove(code);
        // La page « Recherche » n'est pas au menu : son onglet se rouvre quand meme
        // au redemarrage (RejouerOnglets).
        if (code == CodePageRecherche) { OuvrirPageRecherche(); return; }
        // La page « Hors du greffe » non plus (PlanTravailHorsGreffe.cs) : rouverte sans societe, elle le dit.
        if (code == CodeHorsGreffe) { OuvrirProc(new Proc(CodeHorsGreffe, LibelleHorsGreffe)); return; }
        var p = Groupes.SelectMany(g => g.Procs).FirstOrDefault(x => x.Code == code);
        if (p is not null) { OuvrirProc(p); return; }

        // Le menu couvre desormais TOUT le catalogue de RIG v2, pas seulement
        // les ecrans deja portes. Pour une procedure sans ecran, le libelle du
        // menu sert de titre : on ouvre un ecran « a venir » qui se nomme,
        // plutot que de ne rien faire au clic.
        var e = EntreeDeCode(code);
        if (e is not null) OuvrirProc(new Proc(code, e.Libelle));
    }

    /// <summary>Toutes les entrees du menu de l'accueil : les ecrans des operations et les ecrans hors
    /// operation. Chacun s'ouvre dans SON onglet (03/12/2026), d'ou qu'on l'ouvre -- menu, recherche,
    /// favori, onglet retenu, affaire.</summary>
    private IEnumerable<Pont.EntreeMenu> EntreesDuMenu => Pont.MenuAccueil.Toutes;

    /// <summary>L'entree de menu qui porte un code, ou null.</summary>
    private Pont.EntreeMenu? EntreeDeCode(string code)
        => EntreesDuMenu.FirstOrDefault(x => x.Code == code);

    /// <summary>Le catalogue des ecrans portes depuis RIG v2 (Pont/CatalogueEcrans.cs, la seule
    /// source de leurs noms), sous la forme que la session aiguille : il sert d'aiguillage, de
    /// source de libelles pour la recherche et d'inventaire de ce qui existe.</summary>
    private static readonly Groupe[] Groupes =
        [.. CatalogueEcrans.Familles.Select(f => new Groupe(f.Code, f.Libelle, f.Statut,
                                                            [.. f.Ecrans.Select(e => new Proc(e.Code, e.Libelle))]))];

    /// <summary>L'etat retenu d'une session a l'autre (accueil.json), tenu par la
    /// session de l'accueil et partage avec le plan de travail.</summary>
    private AccueilEtat Etat => Accueil.Etat;

    /// <summary>L'accueil : son etat et ses regles (Pont/Accueil.cs). Remplace a
    /// l'ouverture (OnInitialized) par la session chargee depuis accueil.json.</summary>
    private Pont.SessionAccueil Accueil = new(new AccueilEtat());

    /// <summary>Echap : ferme ce qui est ouvert, du plus interieur au plus
    /// exterieur -- l'affaire d'abord, l'ecran de procedure ensuite. Un seul
    /// appui ne referme donc jamais deux choses a la fois. La touche est ecoutee
    /// par la page (web/src/plan/clavier.ts) et remontee par le geste « echap ».</summary>
    private void ToucheEchap()
    {
        if (FermerPalette()) return;
        if (DossierOuvert is not null) FermerAffaire();
        else if (ProcOuverte is not null) FermerProc();
    }

    private SessionAccueil? preparation;

    // Apres la reprise des preferences, preparer les indicateurs et les taches en meme temps que
    // les fichiers. Les onglets, les abonnements et la releve du serveur restent sur le fil de la fenetre.
    internal async Task PreparerOuvertureAsync()
        => preparation = await Task.Run(() =>
        {
            var accueil = new SessionAccueil(AccueilEtat.Charger());
            accueil.PreparerReleves();
            return accueil;
        });

    /// <summary>L'ouverture de la page (OnInitialized du .razor).</summary>
    public void Initialiser()
    {
        var lu = preparation;
        preparation = null;
        var avant = Apparence;
        Accueil = lu ?? new Pont.SessionAccueil(AccueilEtat.Charger());
        // Un document reçu peut déjà être ouvert quand les préférences de l'agent arrivent.
        if (Apparence != avant) ApparenceChange?.Invoke();
        // SOC-013 CA05 : la boite d'impression s'ouvre sur l'imprimante de l'agent, retrouvee d'un serveur RDS a l'autre.
        if (Etat.Imprimante is { Length: > 0 } imprimante) ImprImprimante = imprimante;
        // Avant toute vue : un onglet d'affaire restaure lirait sinon l'ancien defaut.
        ReprendreAnciensDefauts();
        Accueil.Change += SurChangeAccueil;
        AccueilEtat.FavorisChanges += SurFavorisChanges;
        // L AGENCEMENT d abord : les onglets ouverts la derniere fois, dans leur
        // ordre, et les vues qui etaient sorties en fenetre.
        RestaurerAgencement();
        if (lu is null) Accueil.Initialiser();
        else Accueil.TerminerOuverture();
    }

    /// <summary>
    /// Change quand l'observateur de defilement des etapes doit etre rebranche
    /// (une affaire vient de s'ouvrir) : la page le rebranche et remesure l'etape
    /// visible, comme le faisait PaginationSuivie = false dans le .razor.
    /// </summary>
    private int Pagination;

    /// <summary>Le dernier defilement demande a la page : la frise ou un lien vers
    /// un defaut amene la zone des etapes sur SON etape (allerEtape de
    /// rig-accueil.js). Le numero change a chaque demande ; la page joue chaque
    /// numero une fois, apres avoir rendu la zone.</summary>
    private DefilementVue? Defilement;
    private int NumeroDefilement;

    private void Defiler(int index, bool doux)
        => Defilement = new DefilementVue(++NumeroDefilement, index, doux);

    /// <summary>Le premier rendu de la page (OnAfterRenderAsync(premierRendu) du
    /// .razor) : le fond de la fenetre et les minuteurs de l'accueil.</summary>
    public void Demarrer()
    {
        // Le theme ne peut pas rester porte par la page : le fond de la fenetre
        // WPF, qui borde le WebView de 6 px, resterait sombre et cernerait le
        // mode clair d'un cadre noir. <html>, lui, est pose par l'ile ThemeRig.
        Fenetre?.AppliquerFond(Theme, Etat.FondUni);
        // Les minuteurs de l'accueil (performance chaque seconde, actualites
        // chaque minute) : la session releve, Home re-rend (SurChangeAccueil).
        Accueil.Demarrer();
    }

    /// <summary>Une autre fenetre a allume/eteint une etoile : on reprend sa
    /// liste, sinon notre copie perimee l'ecraserait au prochain enregistrement.</summary>
    private void SurFavorisChanges(AccueilEtat source, List<string> liste)
    {
        if (ReferenceEquals(source, Etat)) return;
        Planifier(() => { Etat.VuesFavorites = liste; });
    }

    /// <summary>La page se ferme (DisposeAsync du .razor) : les minuteurs
    /// s'arretent, et les ecrans a session montes par le plan de travail
    /// (taches en lot, fiche d'informations) sont fermes avec elle.</summary>
    public async ValueTask DisposeAsync()
    {
        AccueilEtat.FavorisChanges -= SurFavorisChanges;
        Accueil.Change -= SurChangeAccueil;
        VueFermee = true;
        await Accueil.DisposeAsync();
        FermerSessionLot();
        QuitterSessionFiche();
    }

    // ================= Recherche =================
    // La recherche est la PALETTE Ctrl K (PlanTravailPalette.cs), que la barre
    // de l'accueil ouvre (19/11/2026, conv-2018). Ce qui suit lui fournit le
    // fonds d'affaires et l'arbre dans lequel elle cherche, et ouvre ce qu'elle
    // a trouve.

    /// <summary>
    /// Une affaire ouverte dans la visionneuse. <c>SansDossierRcs</c> marque
    /// les affaires PUREMENT judiciaires : elles n ont aucun dossier au RCS,
    /// donc leur arbre n ouvre que la branche « Judiciaire » (v2 :
    /// PROC_VGED\ETP_VGED\OPE_VGED.cs, _InitTreeview).
    /// </summary>
    private record Dossier(string Numero, string Objet, string Siren, string Type, string Statut,
                           bool SansDossierRcs = false, string TypeDossier = "");

    /// <summary>
    /// Les champs d identite affiches dans le bandeau « Fiche sommaire », au
    /// dessus de l arbre — repris un a un de PROC_VDOSSIER (v2).
    /// </summary>
    private sealed record Sommaire(string FormeJuridique, string Sigle, string NomCommercial,
                                   string Civilite, string Designation, string Adresse,
                                   string GestionAnterieure, string Immatriculation,
                                   string Cessation, string DateMaj, string Mention);

    // Fiche sommaire du jeu de demonstration, par numero d affaire.
    private static readonly Dictionary<string, Sommaire> SommairesDemo = new()
    {
        ["2026B01067"] = new("Société à responsabilité limitée", "AMB", "AMIENS BILLARDS",
            "PM", "AMIENS BILLARDS", "14 Rue des Jacobins\n80000 AMIENS",
            "", "01/09/2026", "", "01/09/2026", ""),
        ["004176"] = new("Société civile immobilière", "", "SCI DU PARC",
            "PM", "SCI DU PARC", "8 Avenue du Parc\n80000 AMIENS",
            "2014B00412", "12/03/2014", "", "24/08/2026", ""),
        ["004182"] = new("Société à responsabilité limitée", "AMB", "AMIENS BILLARDS",
            "PM", "AMIENS BILLARDS", "14 Rue des Jacobins\n80000 AMIENS",
            "", "28/08/2026", "", "28/08/2026", ""),
        ["004179"] = new("Entreprise unipersonnelle à responsabilité limitée", "", "MARTIN EURL",
            "PM", "MARTIN EURL", "3 Rue Gambetta\n80100 ABBEVILLE",
            "2011B00187", "04/05/2011", "12/08/2026", "12/08/2026", "radiation du registre"),
        ["004168"] = new("Société par actions simplifiée", "BTP", "BATIPRO SARL",
            "PM", "BATIPRO SARL", "27 Rue Maurice Flandrin\n69003 LYON",
            "", "30/07/2026", "", "30/07/2026", ""),
        ["J-00931"] = new("Société anonyme", "TND", "TRANSNORD SA",
            "PM", "TRANSNORD SA", "41 Route de Paris\n80000 AMIENS",
            "2008B00951", "18/02/2008", "", "18/06/2026", "redressement judiciaire"),
        ["2026P00031"] = new("Entrepreneur individuel", "", "MOREAU EI",
            "PP", "MOREAU Julien", "6 Rue des Lilas\n80080 AMIENS",
            "", "", "", "05/09/2026", "liquidation judiciaire")
    };

    /// <summary>
    /// La fiche sommaire d une affaire : le jeu de demonstration, ECRASE par
    /// ce qui a reellement ete saisi dans les taches (la trace des
    /// modifications fait foi, comme pour la completude).
    /// </summary>
    private Sommaire SommaireDu(Dossier d)
    {
        // Un dossier du greffe : ce que la base en a rendu, sans un mot du jeu (Pont/DossierDuGreffe.cs).
        if (Reel(d.Numero) is { } reel) return SommaireDuGreffe(reel);
        var deduite = d.Objet.Contains(" - ")
            ? d.Objet[(d.Objet.IndexOf(" - ", StringComparison.Ordinal) + 3)..]
            : d.Objet;
        // Sans fiche a elle, l'affaire prend de celle de SA societe (meme SIREN) la forme juridique et
        // la date d'immatriculation, l'identite de la societe. Ni l'adresse (le jeu range le siege de
        // 004151 sous son numero, Metier/JeuDemo.cs) ni la mention ou les dates d'une autre procedure.
        // fix-ok: 004151 n'a pas d'entree dans SommairesDemo, sa societe en a une (J-00931, meme SIREN)
        // -- mesure : PlanTravailCheck rouge, Kbis de 004151 lu forme « » et date d'immatriculation « ».
        var societe = SommaireDeLaSociete(d);
        var s = SommairesDemo.TryGetValue(d.Numero, out var connue)
            ? connue
            : new Sommaire(societe?.FormeJuridique ?? "", "", "", d.SansDossierRcs ? "PP" : "PM", deduite, "", "",
                           societe?.Immatriculation ?? "", "", "", "");

        string Ecrit(string cle, string defaut)
            => Etat.DerniereValeur(d.Numero, cle) is { Length: > 0 } v ? v : defaut;

        return s with
        {
            FormeJuridique = Ecrit("INSCRIT_PM.FORME_JURIDIQUE_UTI", s.FormeJuridique),
            Sigle = Ecrit("INSCRIT_PM.SIGLE", s.Sigle),
            Designation = Ecrit("INSCRIT_PM.DENOMINATION_USAGE", s.Designation),
            Cessation = Ecrit("DOSSIER_RCS.DATE_CESSATION", s.Cessation)
        };
    }

    /// <summary>
    /// La fiche sommaire de la SOCIETE de l'affaire : la sienne, sinon celle d'une autre
    /// affaire du jeu au MEME SIREN (004151, depot de bilan de TRANSNORD SA, n'en a pas ;
    /// J-00931, la meme societe, en a une). Null sans SIREN (affaire purement judiciaire)
    /// ou si aucune affaire de cette societe n'en a : jamais celle d'une autre societe.
    /// </summary>
    private static Sommaire? SommaireDeLaSociete(Dossier d)
        => SommairesDemo.GetValueOrDefault(d.Numero)
           ?? (d.Siren.Length == 0 ? null
               : FondsDemo.Where(f => f.Siren == d.Siren && f.Numero != d.Numero)
                          .Select(f => SommairesDemo.GetValueOrDefault(f.Numero))
                          .FirstOrDefault(x => x is not null));

    private static readonly Dossier[] FondsDemo =
    [
        new("2026B01067",   "Affaire de démonstration - AMIENS BILLARDS", "109 678 235", "RCS", "action"),
        new("004176", "Modification - SCI DU PARC",     "812 445 906", "RCS", "alerte"),
        new("004182", "Immatriculation - AMIENS BILLARDS",   "109 678 235", "RCS", "action"),
        new("004179", "Radiation - MARTIN EURL",        "521 004 332", "RCS", "attente"),
        new("004168", "Immatriculation - BATIPRO SARL", "440 927 115", "RCS", "neutre"),
        new("J-00931", "Dépôt de bilan - TRANSNORD SA", "318 552 007", "JUD", "alerte"),
        // Affaires PUREMENT judiciaires (demande du 16/09/2026) : pas de
        // dossier RCS, donc pas de Siren et une seule branche dans l arbre.
        new("2026J00087",  "Assignation en paiement - DUPONT Jean",   "", "JUD", "action",  true),
        new("2026P00031",  "Liquidation judiciaire - MOREAU EI",      "", "JUD", "alerte",  true),
        new("2026IP00214", "Injonction de payer - LEROY Michel",      "", "JUD", "attente", true),
        new("2026M00045",  "Expertise avant procès - GARAGE CENTRAL", "", "JUD", "action",  true),
        new("2026C00059",  "Conciliation - ATELIER DU MEUBLE",        "", "JUD", "neutre",  true),
        // Dossiers de test, un par TYPE_DOSSIER (demande du 18/09/2026) :
        // 01 = A, 02 = B, 03 = C, 04 = D.
        new("01", "Dossier test type A - personne physique",   "", "RCS", "neutre", TypeDossier: "A"),
        new("02", "Dossier test type B - société commerciale", "", "RCS", "neutre", TypeDossier: "B"),
        new("03", "Dossier test type C - GIE",                 "", "RCS", "neutre", TypeDossier: "C"),
        new("04", "Dossier test type D - société civile",      "", "RCS", "neutre", TypeDossier: "D")
    ];

    /// <summary>Les affaires de la DEMONSTRATION : les dossiers ouverts pendant la session par l'ecran « Ouvrir un dossier »
    /// sans serveur (un dossier qu'on vient d'ouvrir doit se retrouver, sinon l'ouverture n'aurait aucune suite), puis le jeu.</summary>
    private static Dossier[] FondsDeDemonstration =>
    [
        .. AffairesOuvertes.Toutes.Select(a =>
               new Dossier(a.Numero, a.Objet, a.Siren, a.Type, a.Statut)),
        .. FondsDemo
    ];

    /// <summary>
    /// Le fonds d'affaires que la palette et la page « Recherche » interrogent (Pont/PlanTravailPalette.cs). Sans serveur, la
    /// demonstration. Avec un serveur et un greffe, les seuls dossiers RCS de la base deja ouverts (DossiersRcsRetenus) : rien
    /// du jeu, et une liste VIDE tant qu'aucun n'a ete ouvert (TRA-008 CA05, lot 46 du plan-78e3a1ea : branchee au vrai
    /// serveur, la palette proposait encore « 004151 Depot de bilan - TRANSNORD SA »).
    /// </summary>
    private Dossier[] Fonds => Base() is null ? FondsDeDemonstration : [.. DossiersRcsRetenus()];

    /// <summary>Toutes les affaires que la session connait, demonstration comprise, meme avec le serveur : une affaire du jeu
    /// ouverte par son numero depuis un ecran de la demonstration (AffaireDeDemonstration), une fiche enregistree a son
    /// numero (ReprendreAnciensDefauts), la pile des dossiers a valider (Pont/PlanTravailScellement.cs). Jamais la palette.</summary>
    private Dossier[] AffairesConnues => [.. FondsDeDemonstration, .. DossiersRcsRetenus()];

    /// <summary>Les entrees du menu, vues comme des traitements (meme code, meme libelle).</summary>
    private IEnumerable<Proc> ProcsDuMenu => EntreesDuMenu.Select(e => new Proc(e.Code, e.Libelle));

    // fix-ok: TraitementsPour mettait les Groupes avant le menu, sans tri par rang, puis coupait
    // a 4 (Take). Mesure par PaletteCheck avant ce correctif : 5 libelles du menu hors tete
    // (Requisitions, Redaction, Archivage, Clients, Fiche client), et « EDI » ne faisait pas
    // figurer les deux ecrans du menu qui commencent par ce mot.
    /// <summary>Les TRAITEMENTS dont le libelle porte ce qui est tape. Le menu de l'accueil
    /// passe d'abord : il porte aussi des ecrans absents du plan (« Mandataires », « Tables de
    /// reference »). Puis vient le plan de travail (Groupes). Le libelle tape en entier passe en
    /// tete, puis celui qui commence par lui (RangDuLibelle) : Entree ouvre le premier. Le plafond
    /// de 4 coupe ce qui vient apres : un ecran du menu ne sort que s'il y a quatre libelles de
    /// rang egal ou meilleur devant lui, jamais au profit d'un ecran du plan qui ne fait que le
    /// contenir. A rang egal, l'ordre menu puis plan reste. Un code present dans les deux sources
    /// ne sort qu'une fois, sous le libelle qui l'a trouve. Le menu de gauche suppose qu'on sait
    /// deja quel outil repond au besoin ; la recherche, elle, part des mots de l'utilisateur. Taper
    /// « facture » doit donc proposer l'ecran des factures, exactement comme taper un SIREN propose
    /// l'affaire.</summary>
    private Proc[] TraitementsPour(string terme)
        => [.. ProcsDuMenu.Concat(Groupes.SelectMany(g => g.Procs))
               .Where(p => PerimetreProfil.Visible(p.Code, Domaines))
               .Where(p => RecherchePalette.Correspond(terme, p.Libelle) || MotDuGreffier(terme, p))
               .OrderBy(p => RangDuTraitement(terme, p))
               .DistinctBy(p => p.Code)
               .Take(4)];

    /// <summary>Le rang d'un traitement : celui de son libelle ; trouve par un mot de greffier, comme s'il commencait par lui.</summary>
    private static int RangDuTraitement(string terme, Proc p) => Math.Min(RangDuLibelle(terme, p.Libelle), MotDuGreffier(terme, p) ? 1 : 2);

    /// <summary>Un mot de greffier de cet ecran (MenuAccueil.MotsDuGreffier) commence par ce qui est tape (« nantis »). Trois signes au moins :
    /// une lettre ouvrirait la moitie de l'endettement.</summary>
    private static bool MotDuGreffier(string terme, Proc p)
        => RecherchePalette.Plier(terme) is { Length: >= 3 } tape && Pont.MenuAccueil.MotsDuGreffier.TryGetValue(p.Code, out var mots)
           && mots.Any(m => RecherchePalette.Plier(m).StartsWith(tape, StringComparison.Ordinal));

    /// <summary>Le rang d'un libelle devant ce qui est tape : 0 s'il est exactement cela, 1 s'il
    /// commence par cela, 2 s'il ne fait que le contenir. Plie comme la recherche (accents, casse,
    /// espaces ignores) : « Clients » passe avant « Gestion clients ».</summary>
    private static int RangDuLibelle(string terme, string libelle)
    {
        var tape = RecherchePalette.Plier(terme);
        var lu = RecherchePalette.Plier(libelle);
        return lu == tape ? 0 : lu.StartsWith(tape, StringComparison.Ordinal) ? 1 : 2;
    }

    /// <summary>Un ELEMENT de l'arbre trouve par la recherche : l'affaire qui
    /// le porte et son chemin de libelles depuis la racine.</summary>
    private record ElementTrouve(Dossier Affaire, string[] Chemin);

    /// <summary>L'affaire dans l'arbre de laquelle on cherche un numero de depot / formalite / liasse. Sans serveur : celle
    /// deja ouverte, sinon la premiere affaire ayant un dossier RCS. Avec le serveur : la seule affaire ouverte, et si elle est un
    /// dossier du greffe (Reel, son arbre est celui que la base a rendu) ; null sinon, rien n'est cherche dans un arbre. L'arbre
    /// d'une affaire qui n'est pas ouverte est celui de la demonstration (ArbreDemo), jamais celui d'un dossier de la base.</summary>
    private Dossier? AffaireCherchee
        => Base() is null
            ? DossierOuvert ?? Fonds.FirstOrDefault(d => !d.SansDossierRcs) ?? Fonds.FirstOrDefault()
            : DossierOuvert is { } ouvert && Reel(ouvert.Numero) is not null ? ouvert : null;


    /// <summary>Ouvre l'affaire et deplie l'arbre JUSQU'A l'element tape.</summary>
    private void OuvrirElementTrouve(ElementTrouve e)
    {
        OuvrirDossier(e.Affaire);
        var suite = RechercheArbre.Suivre(Arbre, e.Chemin);
        if (suite is null) return;
        NoeudsOuverts.Add(Arbre);
        // La carte de l'element s'ouvre (elle est sur le chemin) ; celles rouvertes avec
        // l'affaire restent ouvertes a cote (comme l'ouverture depuis l'historique).
        foreach (var n in suite) NoeudsOuverts.Add(n);
        OuvrirApercu(suite[^1]);
    }

    // ================= Visionneuse =================
    private Dossier? DossierOuvert;

    // L'arbre de l'affaire ouverte, sa selection, et les dossiers deplies.
    private NoeudGed Arbre = ArbreDemo.Racine("2026B01067", "AMIENS BILLARDS", "109 678 235");
    private NoeudGed? noeudSelectionne;
    /// <summary>L'element choisi. Quel que soit le chemin (arbre, historique, palette,
    /// frise « Par date »), en choisir un AUTRE rouvre les sous-dossiers replies qui le
    /// rangent : l'element ouvert reste visible dans le classeur (PlanTravailSuivi.cs).</summary>
    private NoeudGed? NoeudSelectionne
    {
        get => noeudSelectionne;
        set
        {
            if (ReferenceEquals(noeudSelectionne, value)) return;
            noeudSelectionne = value;
            RouvrirLesSousDossiersDe(value);
        }
    }
    private readonly HashSet<NoeudGed> NoeudsOuverts = AccesGed.NouveauxMasques();

    // ================= Colonnes de la vue affaire =================
    // Le panneau de droite se ferme (croix) et la colonne du milieu
    // s'ajuste en glissant le separateur. Largeur en pixels, bornee.
    // Ferme au depart : la colonne n'existe que pour montrer une piece.
    private bool GuideVisible;
    // Second locataire de la colonne de droite : le formulaire de l'etape liee
    // a la piece ouverte. Exclusif avec l'apercu -- « Editer » bascule dessus,
    // « Voir le document » revient.
    private bool DonneesVisible = true;
    private bool Redimensionne;
    // Quelle poignee est saisie : 1 = derriere l'arbre,
    // 2 = entre le document et les donnees (a sa droite), 3 = devant la colonne de suivi.
    private int ColonneRedim = 1;
    private double LargeurArbre = 400;
    private double LargeurDonnees = 420;
    private const double LargeurArbreMin = 240;
    private const double LargeurArbreMax = 1100;
    private const double LargeurDonneesMin = 280;
    private const double LargeurDonneesMax = 1100;
    /// <summary>La colonne d'une poignee : le VIDE entre deux cartes de la vue du dossier, devant
    /// la colonne de suivi comme entre les autres (sa poignee y glisse depuis le 19/11/2026).
    /// Avec 6 px ici contre 10 px a cote du suivi, les ecarts etaient inegaux (passe de finition du 19/11/2026).</summary>
    private const string Gouttiere = "10px";
    /// <summary>Les fenetres de document actuellement sorties. PLUSIEURS
    /// documents peuvent l'etre en meme temps ; chacune porte son rang, qui
    /// est aussi la clef de sa position memorisee.</summary>
    private readonly List<FenetreDocument> FenetresDetachees = new();

    private string StyleCorps
    {
        get
        {
            // QUATRE zones cote a cote : l'arbre, le DOCUMENT AU CENTRE, les donnees
            // a sa droite et, toujours a droite, la colonne du fil et de l'historique
            // (proposition 3 « Colonne de numeros » du /draft du 03/12/2026, conv-2344).
            // L'arbre se replie en rail, les donnees et le document se ferment ; les
            // colonnes se recalculent alors.
            static string Px(double v) =>
                v.ToString("0", System.Globalization.CultureInfo.InvariantCulture) + "px";

            var morceaux = new List<string>();
            // Arbre replie : un rail etroit, suivi de sa gouttiere (le rail couvre les deux).
            if (ArbreReplie)
            {
                morceaux.Add(LargeurArbreReplie);
                morceaux.Add(Gouttiere);
            }
            if (!ColonneDonnees && !GuideVisible)
            {
                morceaux.Add("minmax(0, 1fr)");
            }
            else
            {
                if (!ArbreReplie) morceaux.Add(Px(LargeurArbre));
                if (GuideVisible)
                {
                    if (!ArbreReplie) morceaux.Add(Gouttiere);
                    morceaux.Add("minmax(0, 1fr)");
                }
                // Les donnees a DROITE du document, a leur largeur glissee ; sans
                // document, elles prennent toute la largeur restante : une largeur
                // fixe laissait un grand vide (demande du 2026-09-15).
                if (ColonneDonnees)
                {
                    if (!ArbreReplie || GuideVisible) morceaux.Add(Gouttiere);
                    morceaux.Add(GuideVisible ? Px(LargeurDonnees) : "minmax(0, 1fr)");
                }
            }
            // La colonne de suivi, derriere sa gouttiere (la troisieme poignee y
            // glisse) : repliee en rail, glissee en pixels, sinon souple.
            morceaux.Add(Gouttiere);
            morceaux.Add(SuiviReplie ? LargeurSuiviReplie
                         : LargeurSuiviReglee is { } suivi ? Px(suivi) : LargeurSuiviSouple);
            var colonnes = "grid-template-columns: " + string.Join(" ", morceaux)
                         + "; grid-template-rows: minmax(0, 1fr)";
            // Pendant le glissement, le navigateur selectionnerait le texte
            // survole : la vue se couvrait de surlignage bleu.
            return Redimensionne ? colonnes + "; user-select: none" : colonnes;
        }
    }

    // Le deplacement se calcule en RELATIF, a partir du point de saisie : la
    // position absolue du separateur dans la page n'est pas connue cote C# et
    // une constante (largeur du menu de gauche) donne un decalage -- la vue
    // affaire occupe tout l'ecran, sans menu.
    private double XDepart;
    private double LargeurDepart;

    private void DebutRedim(double clientX)
    {
        XDepart = clientX;
        LargeurDepart = LargeurArbre;
        ColonneRedim = 1;
        Redimensionne = true;
    }

    /// <summary>Seconde poignee : entre le document et la colonne des donnees, a sa droite.</summary>
    private void DebutRedim2(double clientX)
    {
        XDepart = clientX;
        LargeurDepart = LargeurDonnees;
        ColonneRedim = 2;
        Redimensionne = true;
    }

    private void PendantRedim(double clientX)
    {
        if (!Redimensionne) return;
        var largeur = LargeurDepart + (clientX - XDepart);
        if (ColonneRedim == 3)
            LargeurSuiviReglee = Math.Clamp(LargeurDepart - (clientX - XDepart), LargeurSuiviMin, LargeurSuiviMax);
        else if (ColonneRedim == 2)
            // Les donnees sont a DROITE de leur poignee : glisser a gauche les elargit.
            LargeurDonnees = Math.Clamp(LargeurDepart - (clientX - XDepart), LargeurDonneesMin, LargeurDonneesMax);
        else
            LargeurArbre = Math.Clamp(largeur, LargeurArbreMin, LargeurArbreMax);
    }

    /// <summary>
    /// Ce qui est clique dans l'arbre choisit l'etape saisie a droite.
    /// La correspondance suit les dossiers de PROC_VGED (v2) : chaque
    /// dossier documentaire alimente une table de la demande.
    /// </summary>
    private Etape EtapeDuNoeud(NoeudGed? noeud)
    {
        var code = "DEMANDE";
        var texte = FiltreArbre.Normaliser(noeud?.Libelle);   // les libellés portent leurs accents, les mots cherchés non

        if (noeud is null) code = "DEMANDE";
        else if (texte.Contains("statut") || texte.Contains("souscripteur")
              || texte.Contains("capital")) code = "CAPITAL";
        else if (texte.Contains("bail") || texte.Contains("etablissement")
              || texte.Contains("siege") || texte.Contains("depots d'actes")
              || texte.Contains("depot n")) code = "SIEGE";
        else if (texte.Contains("non-condamnation") || texte.Contains("dirigeant")
              || texte.Contains("president") || texte.Contains("identite du"))
            code = "DIRIGEANTS";
        else if (texte.Contains("kbis") || texte.Contains("dossier rcs")
              || texte.Contains("m0") || texte.Contains("immatriculation"))
            code = "IDENTITE";
        else if (texte.Contains("comptes annuels") || texte.Contains("bilan")
              || texte.Contains("activite")) code = "ACTIVITE";
        else if (texte.Contains("inscription") || texte.Contains("privilege")
              || texte.Contains("judiciaire") || texte.Contains("ordonnance")
              || texte.Contains("divergence") || texte.Contains("requisition")
              || texte.Contains("mandataire")) code = "CONTROLE";
        else if (texte.Contains("formalite") || texte.Contains("demande"))
            code = "DEMANDE";

        return Etapes.First(e => e.Code == code);
    }

    /// <summary>
    /// L'etape du panneau de droite : celle choisie dans la frise en pied
    /// si l'utilisateur y a clique, sinon celle deduite de l'arbre.
    /// </summary>
    private string? CodeEtapeGuide;

    private Etape EtapeGuide()
        => CodeEtapeGuide is not null
            ? Etapes.FirstOrDefault(e => e.Code == CodeEtapeGuide) ?? EtapeDuNoeud(NoeudSelectionne)
            : EtapeDuNoeud(NoeudSelectionne);

    private void ChoisirEtapeGuide(Etape etape) => CodeEtapeGuide = etape.Code;

    private void SuivreEtape(Etape etape)
    {
        var i = Array.IndexOf(Etapes, etape);
        // Une piece du controle (inscription, ordonnance...) : ses champs sont dans le pied.
        if (i < 0 || i == IndexControle || (i == EtapeCourante && EtapesOuvertes.Contains(i))) return;
        EtapeCourante = i;
        EtapesOuvertes.Add(i);
        EtapeADefiler = true;
    }

    private void ChoisirNoeud(NoeudGed n)
    {
        NoeudSelectionne = n;
        // Un clic dans l'arbre reprend la main sur la frise.
        CodeEtapeGuide = null;
    }

    private void OuvrirDossier(Dossier d)
    {
        DossierOuvert = d;
        AffaireChargee = d;
        // Aucun element n'y est encore choisi : le ruban s'ouvre sur « Dossier ».
        (Choix, RubanSurElement) = (null, false);
        // L'affaire prend SON onglet dans la barre du haut, au nom du dossier
        // (Pont/PlanTravailOngletAffaire.cs, demande du 19/11/2026).
        PoserOngletAffaire(d);

        // Historique de consultation : horodate a l'instant du clic, jamais
        // reconstitue a l'affichage. C'est ce que la tuile « Mes affaires
        // recentes » lit. Un dossier du greffe pas encore nomme y entre quand la base l'a lu (Remplir).
        var reel = Reel(d.Numero);
        if (reel is null || d.Objet.Length > 0) Etat.Consulter(d.Numero, d.Objet, d.Siren, d.Type, d.Statut);

        // Ouvrir une affaire tombe sur l'arbre, jamais sur la saisie : c'est
        // l'ecran d'entree de VGED dans RIG v2.
        EtapeCourante = 0;
        EtapesOuvertes.Clear();
        EtapesOuvertes.Add(0);
        Pagination++;
        // Un dossier du greffe lit les siennes ; avant l'arbre, dont rien ne depend d'elles.
        Editions = reel is not null ? EditionsDuGreffe(d) : EditionsDe(d);
        MonterArbre(d);
    }

    /// <summary>L'arbre de l'affaire et ce qui s'ouvre avec elle : ses informations au milieu, son Kbis dans la colonne du document. Rejoue
    /// quand la base a rendu un dossier du greffe (Pont/DossierDuGreffe.cs).</summary>
    private void MonterArbre(Dossier d)
    {
        // Une affaire purement judiciaire n ouvre QUE la branche Judiciaire :
        // v2 n ajoute « Dossier RCS » que si l affaire a un dossier RCS.
        Arbre = Reel(d.Numero) is { } reel ? AvecSesPieces(reel, ArbreDuGreffe(reel))
            : ArbreDemo.Racine(d.Numero, d.Objet, d.Siren, avecDossierRcs: !d.SansDossierRcs);

        // L'arbre est reconstruit a neuf : on y repose ce que l'utilisateur
        // avait ajoute, masque, renomme, replie ou laisse ouvert lors d'une session precedente.
        var cartes = AccesGed.NouveauxMasques();
        PersistanceGed.Appliquer(Arbre, Etat.ArbreGedDe(CleDeLArbre(d.Numero)),
                                 AjoutsArbre, MasquesArbre, LibellesArbre, SousDossiersReplies, cartes);

        // La racine et tous les dossiers servis sont deplies d'entree :
        // l'arbre s'ouvre sur du contenu, pas sur une ligne fermee.
        NoeudsOuverts.Clear();
        NoeudsOuverts.Add(Arbre);
        foreach (var n in Arbre.Descendants().Where(n => !n.EstPiece && n.NbPieces > 0))
            NoeudsOuverts.Add(n);

        NoeudSelectionne = Arbre.Descendants().FirstOrDefault(n => n.EstPiece);
        // Une piece fermee dans l'affaire d'avant ne se rouvre pas a cote de celle-ci.
        DocumentFerme = null;

        // KBIS A JOUR (demande du 18/09/2026) : le dossier s'ouvre sur
        // « Informations du dossier » au milieu et le KBIS en vigueur a droite.
        var kbis = Arbre.Descendants().FirstOrDefault(EstKbisAJour);
        var fiche = Arbre.Descendants().FirstOrDefault(n => n.EstFiche
                                                          && n.Libelle == InformationsDossier.LibelleNoeud);
        if (kbis is not null && fiche is not null)
        {
            NoeudSelectionne = fiche;
            DonneesVisible = true;
            ApercuNoeud = kbis;
            ApercuMessage = "";
            GuideVisible = true;
        }
        else
        {
            // Sans Kbis (affaire purement judiciaire), rien a montrer : le document de l'affaire
            // d'avant -- un courrier ecrit pour elle (lot 9) -- ne reste pas a cote de celle-ci.
            ApercuNoeud = null;
            ApercuMessage = "";
            GuideVisible = false;
        }
        // Le classeur s'ouvre sur la carte de l'element choisi et celles qu'on y avait
        // laissees ouvertes ; les autres branches depliees plus haut s'y referment.
        FermerLesCartesHorsSelection();
        RouvrirLesCartes(cartes);
    }

    /// <summary>QUITTE la vue de l'affaire (la maison) : son onglet, lui, reste -- c'est
    /// FermerAffaire qui le ferme. Revenir sur l'onglet rouvre l'affaire par son numero.</summary>
    private void FermerDossier()
    {
        DossierOuvert = null;
        AffaireChargee = null;
        NoeudSelectionne = null;
    }

    // ================= Ecran de procedure =================

    /// <summary>
    /// Dit POURQUOI une procedure du menu n'a pas d'ecran, quand la raison
    /// est etablie dans les sources de RIG v2. Vide sinon.
    /// </summary>
    private string? MotifNonMaquette(string code)
    {
        // Le motif se LIT dans le menu, il ne s'invente pas : le besoin servi
        // par l'entree (« Detail ») et sa place y sont deja ecrits. Dire cela vaut
        // mieux que le texte generique « Cet ecran n'est pas encore disponible »,
        // qui ne distingue pas les ecrans entre eux. Un ecran hors operation
        // (MenuAccueil.HorsOperations) dit son besoin, sans place au menu.
        string Motif(Pont.EntreeMenu entree, string place)
            => $"Ce que cette entrée doit servir : {entree.Detail}. {place} "
             + $"(code {entree.Code}). L'écran n'est pas encore porté depuis "
             + "RIG v2 ; aucun écran voisin n'est affiché a sa place, cela "
             + "donnerait une fausse idee de ce que fait la maquette.";
        foreach (var moment in Moments)
            foreach (var sous in moment.Sous)
                if (sous.Entrees.FirstOrDefault(e => e.Code == code) is { } entree)
                    return Motif(entree, $"Elle se range dans « {moment.Titre} »");
        return Pont.MenuAccueil.HorsOperations.FirstOrDefault(e => e.Code == code) is { } hors
            ? Motif(hors, "Elle n'est rangée dans aucune opération du menu")
            : null;
    }

    // Le cadre et l aiguillage vivent ici ; les criteres, les grilles et
    // les jeux de donnees sont dans Components/Ecrans/ et Metier/JeuDemo.cs.

    /// <summary>
    /// LA BARRE D ONGLETS (demande du 17/09/2026 : « un systeme d onglet comme
    /// un navigateur web »). Avant, une seule vue pouvait etre ouverte a la
    /// fois : en ouvrir une autre effacait la premiere. Desormais chaque vue
    /// ouverte prend un onglet ; la logique (ouvrir, activer, fermer,
    /// reordonner, arracher) vit dans EtatOnglets, verifiable hors interface.
    /// </summary>
    private readonly EtatOnglets Onglets = new();

    /// <summary>Le Proc derriere chaque code d onglet : l onglet ne retient que
    /// le code, c est lui la clef stable (le libelle, lui, peut changer).</summary>
    private readonly Dictionary<string, Proc> ProcsConnues = new();

    /// <summary>La vue MONTREE dans cette fenetre. Null quand on est sur
    /// l accueil ou quand l onglet actif a ete sorti dans sa propre fenetre --
    /// les onglets, eux, restent ouverts.</summary>
    private Proc? ProcOuverte
        => Onglets.Montre is { } o && ProcsConnues.TryGetValue(o.Code, out var p) ? p : null;

    private void OuvrirProc(Proc proc)
    {
        ProcsConnues[proc.Code] = proc;
        // Deja ouverte ? On revient dessus au lieu d en creer un doublon.
        Onglets.Ouvrir(proc.Code, proc.Libelle);
        // Ouvert d'ailleurs que de son affaire (le menu de l'accueil, la palette) : l'ecran
        // GENERAL. Le menu reprenait l'onglet ouvert pour 004151, sa facture et son bloc
        // « Pour le dossier » (parcours du lot 6) ; OuvrirProcDepuisAffaire le rend a l'affaire.
        AffaireDesEcrans.Remove(proc.Code);
        // De meme, l'ecran « Demandes » ouvert sur une demande (OuvrirDemande, PlanTravailVue.cs) redevient la liste entiere.
        if (proc.Code == ProcDemandes) DemandeOuverte = null;
        DossierOuvert = null;
        RetenirAgencement();
    }


    // ============ ONGLETS : GLISSER, REORDONNER, ARRACHER ============
    // VueInitiale et ModeFenetreVue (les [Parameter] du .razor) sont donnes au
    // constructeur : voir l'en-tete de la classe.

    /// <summary>Les fenetres d onglets actuellement sorties.</summary>
    private readonly List<FenetreVue> FenetresVues = new();

    private string? GlisseCode;
    private double GlisseDepartX, GlisseDepartY;
    private bool GlisseEnCours;
    private double LargeurBarre, HauteurPage;
    /// <summary>Bas de la barre d onglets dans la page (mesure au debut du geste).</summary>
    private double BasBarreOnglets = double.MaxValue;
    private List<(double Gauche, double Droite)> CasesOnglets = new();

    /// <summary>Ce que la page mesure pour nous : la taille de la zone visible
    /// et la place de chaque onglet.</summary>
    public sealed record MesureBarre(double[] Page, double[][] Cases);

    private void DebutGlisse(OngletVue onglet, double clientX, double clientY, MesureBarre? mesure)
    {
        GlisseCode = onglet.Code;
        GlisseDepartX = clientX;
        GlisseDepartY = clientY;
        GlisseEnCours = false;
        CasesOnglets = new();
        if (mesure is null) return;
        LargeurBarre = mesure.Page.Length > 0 ? mesure.Page[0] : 0;
        HauteurPage = mesure.Page.Length > 1 ? mesure.Page[1] : 0;
        BasBarreOnglets = mesure.Page.Length > 2 ? mesure.Page[2] : double.MaxValue;
        CasesOnglets = mesure.Cases.Where(c => c.Length >= 2)
                                   .Select(c => (c[0], c[1])).ToList();
    }

    private void GlisseOnglet(double clientX, double clientY)
    {
        if (GlisseCode is null) return;
        // Un simple clic ne doit pas reordonner : on n entre en glissement
        // qu au-dela de quelques pixels.
        if (!GlisseEnCours
            && Math.Abs(clientX - GlisseDepartX) + Math.Abs(clientY - GlisseDepartY) < 6) return;
        GlisseEnCours = true;

        // Tire HORS de la barre d onglets (vers le bas, ou hors de la fenetre) :
        // l onglet part TOUT DE SUITE dans sa fenetre, qui nait sous le pointeur
        // et le suit jusqu au lacher -- comme un navigateur. Attendre le lacher
        // laissait l utilisateur glisser dans le vide, sans rien voir bouger.
        if (clientY > BasBarreOnglets + ArrachageOnglet.MargeDefaut
            || ArrachageOnglet.EstSorti(clientX, clientY, 0, 0, LargeurBarre, HauteurPage))
        {
            var code = GlisseCode;
            GlisseCode = null;
            GlisseEnCours = false;
            FinsDeGlisse++;
            DetacherOnglet(code, suivreCurseur: true);
            RetenirAgencement();
            return;
        }

        var de = Onglets.IndexDe(GlisseCode);
        // Les places mesurees au debut du geste servent de reperes : elles ne
        // sont pas remesurees a chaque pixel, la barre bougerait sous le doigt.
        var vers = EtatOnglets.IndexCible(CasesOnglets, clientX);
        if (de >= 0 && vers != de) Onglets.Deplacer(de, vers);
    }

    private void FinGlisse(double clientX, double clientY)
    {
        var code = GlisseCode;
        GlisseCode = null;
        if (code is null) return;

        if (!GlisseEnCours)
        {
            Onglets.Activer(code);
            SuivreOngletActif();
        }
        else if (ArrachageOnglet.EstSorti(clientX, clientY, 0, 0, LargeurBarre, HauteurPage))
        {
            // LACHE HORS DE LA FENETRE : l onglet part dans sa propre fenetre,
            // qu on peut poser sur le second ecran.
            DetacherOnglet(code);
        }
        GlisseEnCours = false;
        RetenirAgencement();
    }

    private void FermerOnglet(string code)
    {
        var fenetre = FenetresVues.FirstOrDefault(f => f.Code == code);
        if (fenetre?.Racine.Plan.PorteUneSaisie == true)
        {
            RetenirOnglet(code, $"« {Onglets.Onglets.FirstOrDefault(o => o.Code == code)?.Libelle ?? code} » porte une saisie en cours : enregistrez-la ou videz-la avant de fermer son onglet.");
            fenetre.Montrer();
            return;
        }
        // Un ecran ouvert POUR une affaire, ferme sous les yeux, ramene a elle
        // (barre d'actions du dossier, PlanTravailActions.cs).
        var retour = Onglets.Montre?.Code == code && AffaireDesEcrans.TryGetValue(code, out var depuis) ? depuis : null;
        AffaireDesEcrans.Remove(code);
        Onglets.Fermer(code);
        // Sinon l'onglet voisin prend la place : une affaire s'y montre, un ecran la quitte.
        if (retour is null || !RevenirAuDossier(retour, rouvrir: false)) SuivreOngletActif();
        // Fermer l onglet ferme AUSSI sa fenetre : sinon la fenetre resterait
        // orpheline, sans onglet pour la retrouver.
        fenetre?.Close();
        RetenirAgencement();
    }

    /// <summary>Sort l onglet dans sa propre fenetre -- celui d un ecran, ou celui
    /// d une affaire (PlanTravailOngletAffaire.cs). L onglet reste dans la
    /// barre, grise : c est ce qui dit ou la vue est partie, et le clic dessus
    /// ramene la fenetre au premier plan.</summary>
    private void DetacherOnglet(string code, bool suivreCurseur = false)
    {
        var libelle = ProcsConnues.TryGetValue(code, out var proc) ? proc.Libelle : LibelleAffaireASortir(code);
        if (libelle is null) return;
        if (SaisiesEnCours.Contains(code))
        {
            RetenirOnglet(code, $"« {libelle} » porte une saisie en cours : enregistrez-la ou videz-la avant de sortir l'onglet dans sa fenêtre.");
            return;
        }
        if (!Onglets.Detacher(code)) return;
        QuitterAffaireSortie(code);
        OuvrirFenetreVue(code, libelle, suivreCurseur);
    }

    private void OuvrirFenetreVue(string code, string libelle, bool suivreCurseur = false)
    {
        var fenetre = new FenetreVue(code, libelle, FenetresVues.Count + 1, suivreCurseur);
        fenetre.Closed += (_, _) =>
        {
            FenetresVues.Remove(fenetre);
            if (VueFermee) return;
            // Fermer la fenetre RAMENE la vue dans son onglet, comme un
            // navigateur : rien n est perdu. Sauf si l'affaire y a ete FERMEE
            // (sa croix, Echap) : son onglet s'en va avec elle.
            var fermee = fenetre.Racine.Plan.AffaireFermee;
            Planifier(() =>
            {
                if (fermee) Onglets.Fermer(code);
                else Onglets.Rattacher(code);
                // Une affaire rattachee se remontre ; un ecran rattache la quitte.
                SuivreOngletActif();
                RetenirAgencement();
            });
        };
        FenetresVues.Add(fenetre);
        fenetre.Show();
    }

    /// <summary>Clic sur un onglet : on l active, ou on ramene sa fenetre
    /// devant s il a ete sorti.</summary>
    private void ActiverOnglet(OngletVue onglet)
    {
        if (onglet.Detache)
        {
            var fenetre = FenetresVues.FirstOrDefault(f => f.Code == onglet.Code);
            if (fenetre is not null) { fenetre.Montrer(); return; }
            Onglets.Rattacher(onglet.Code);
        }
        else Onglets.Activer(onglet.Code);
        SuivreOngletActif();
        RetenirAgencement();
    }

    /// <summary>Retient l AGENCEMENT : les onglets, leur ordre, celui qui est
    /// actif, et ceux qui sont sortis en fenetre. C est ce qui se rejoue au
    /// demarrage suivant.</summary>
    private bool EnRestauration;

    private void RetenirAgencement()
    {
        // Pendant la restauration on REJOUE l agencement : le reecrire a chaque
        // onglet repose ecraserait le fichier avant meme de l avoir fini de lire.
        if (ModeFenetreVue || EnRestauration) return;
        try
        {
            AccueilEtat.MemoriserOnglets(
                Onglets.Codes(),
                Onglets.Actuel?.Code ?? string.Empty,
                Onglets.Onglets.Where(o => o.Detache).Select(o => o.Code).ToList(),
                AffaireDesEcrans.ToDictionary(a => a.Key, a => a.Value.Numero));
        }
        catch (System.IO.IOException) { }
    }

    /// <summary>Rejoue l agencement retenu : memes onglets, meme ordre, meme
    /// onglet actif, et les vues sorties retrouvent leur fenetre.</summary>
    private void RestaurerAgencement()
    {
        if (ModeFenetreVue)
        {
            // Une fenetre d onglet arrache ne montre QUE son ecran -- ou son affaire.
            if (!string.IsNullOrWhiteSpace(VueInitiale)) OuvrirVueInitiale(VueInitiale!);
            return;
        }

        EnRestauration = true;
        try { RejouerOnglets(); } finally { EnRestauration = false; }
    }

    private void RejouerOnglets()
    {
        foreach (var code in Etat.OngletsVue.ToList())
        {
            if (NumeroDOngletAffaire(code) is { } numero) ReposerOngletAffaire(numero);
            else
            {
                OuvrirCode(code);
                // L'ecran ouvert POUR une affaire la retrouve : son contexte, sa puce, son retour.
                if (Etat.AffairesDesOnglets.TryGetValue(code, out var affaire))
                    AffaireDesEcrans[code] = DossierDeNumero(affaire);
            }
        }
        foreach (var code in Etat.VuesDetachees.ToList()) DetacherOnglet(code);

        if (!string.IsNullOrWhiteSpace(Etat.OngletActif)
            && Onglets.IndexDe(Etat.OngletActif) >= 0
            && !Etat.VuesDetachees.Contains(Etat.OngletActif))
            Onglets.Activer(Etat.OngletActif);
        else Onglets.Masquer();
        // L'onglet actif est celui d'une affaire : elle se rouvre.
        SuivreOngletActif();
    }

    /// <summary>L'affaire depuis laquelle chaque traitement a ete lance, PAR ONGLET. Sans
    /// elle, cliquer une action du contexte FERMAIT l'affaire : on repartait de zero,
    /// exactement ce que la navigation par objet cherche a supprimer. Une seule valeur
    /// pour toute la session ne suffit plus depuis que l'affaire a son onglet (19/11/2026) :
    /// elle n'etait consommee que si plus rien n'etait montre, et restait sinon en
    /// attente d'un autre ecran (barre d'actions du dossier, 20/11/2026).</summary>
    // fix-ok: l'ancien FermerProc ne rendait RetourAffaire que si Onglets.Montre etait nul,
    // or l'onglet de l'affaire reste dans la barre : la valeur n'etait jamais consommee.
    private readonly Dictionary<string, Dossier> AffaireDesEcrans = new(StringComparer.Ordinal);

    /// <summary>Ouvre un traitement SANS perdre l'affaire : l'onglet de l'ecran la retient
    /// (sa puce « ← Dossier » y ramene) et la remontre quand on le ferme.</summary>
    private void OuvrirProcDepuisAffaire(Proc proc)
    {
        var depuis = DossierOuvert;
        OuvrirProc(proc);
        if (depuis is null) return;
        AffaireDesEcrans[proc.Code] = depuis;
        // Retenu avec l'agencement : l'onglet retrouve son affaire au demarrage suivant.
        RetenirAgencement();
    }

    /// <summary>
    /// La MAISON, premier onglet de la barre du haut (19/11/2026) : ramene a
    /// l'accueil SANS fermer les onglets -- comme un navigateur, on y revient
    /// d'un clic. L'affaire ouverte garde le sien, comme un ecran (depuis le
    /// 19/11/2026 : elle n'en avait pas, et la maison la fermait).
    /// </summary>
    private void AllerALAccueil()
    {
        Onglets.Masquer();
        FermerDossier();
        RetenirAgencement();
    }

    /// <summary>Echap sur un ecran : comme la croix de son onglet -- l'onglet voisin prend
    /// la place, sauf pour un ecran ouvert depuis une affaire, qui ramene a elle.</summary>
    private void FermerProc()
    {
        if (Onglets.Actuel is { } courant) FermerOnglet(courant.Code);
    }

    /// <summary>Les traitements proposes DANS l'affaire ouverte. L'utilisateur n'a
    /// plus a savoir quel outil repond a son besoin : l'objet ouvert porte ses
    /// propres actions. Le tri suit le domaine de l'affaire (RCS ou judiciaire),
    /// car proposer « Depots judiciaires » sur une immatriculation RCS serait du
    /// bruit. Les libelles viennent du menu : une seule source, jamais deux noms
    /// pour la meme chose.</summary>
    private Proc[] ActionsDe(Dossier d)
    {
        var codes = d.Type == "JUD"
            ? new[] { "PROC_DEPOTJUD", "PROC_ACTEUR_JUD", "PROC_AUDIENCE", "PROC_GEDJUD", "PROC_FACTURE" }
            : new[] { "PROC_DEMANDE", "PROC_ACTES_NUM", "PROC_DOC_DEMAT", "PROC_CLOT", "PROC_FACTURE" };

        var connus = Groupes.SelectMany(g => g.Procs).ToDictionary(p => p.Code);
        return codes.Where(connus.ContainsKey)
                    .Where(c => PerimetreProfil.Visible(c, Domaines))
                    .Select(c => connus[c]).ToArray();
    }

    /// <summary>L'affaire d'un numero : celle du fonds, sinon celle d'un autre greffe ouverte depuis
    /// « Dans tous les greffes » (Pont/RechercheNationale.cs), sinon celle d'une demande du jeu de
    /// demonstration (son nom, son SIREN), sinon le numero seul.</summary>
    private Dossier DossierDeNumero(string numeroDossier)
        => VientDuGreffe(numeroDossier) ? AffaireDuGreffe(numeroDossier) : AffaireDeDemonstration(numeroDossier);

    private Dossier AffaireDeDemonstration(string numeroDossier)
    {
        if (AffairesConnues.FirstOrDefault(f => f.Numero == numeroDossier) is { } connu) return connu;
        if (DossierNational(numeroDossier) is { } national) return national;
        var demande = JeuDemo.Demandes.FirstOrDefault(d => d.Dossier == numeroDossier);
        return new Dossier(numeroDossier,
                           demande?.Nom ?? numeroDossier,
                           demande?.Siren ?? string.Empty,
                           "RCS",
                           demande?.Statut ?? "action");
    }

    /// <summary>
    /// Point d entree commun aux trois ecrans : ils remontent un NUMERO de
    /// dossier, la page se charge de retrouver l affaire et d ouvrir la
    /// visionneuse. Les ecrans n ont ainsi rien a savoir de la visionneuse.
    /// </summary>
    private void OuvrirParNumero(string numeroDossier)
    {
        if (string.IsNullOrWhiteSpace(numeroDossier)) return;

        // Avec le serveur, un numero du greffe s'ouvre depuis sa base (Pont/DossierDuGreffe.cs), jamais sur la demonstration.
        if (VientDuGreffe(numeroDossier)) { OuvrirDossierDuGreffe(numeroDossier); return; }

        var connu = AffaireDeDemonstration(numeroDossier);

        // On QUITTE la vue courante sans fermer les onglets : comme un
        // navigateur, ils restent la et on y revient d un clic.
        Onglets.Masquer();

        // UNE TACHE NE SUIT PAS SUR UNE AUTRE AFFAIRE. Quitter le dossier de
        // la tache pour un autre referme le mode replie : sans cela l arbre
        // du nouveau dossier restait filtre par la recette d un autre.
        if (RecetteActive is not null && AffaireDeLaTache != numeroDossier)
        {
            RecetteActive = null;
            AffaireDeLaTache = null;
            ToutLeDossier = false;
        }

        // OUVRIR UN DOSSIER QUI A UNE TACHE EN ATTENTE, C EST OUVRIR SA TACHE.
        // Le greffier qui entre par le courrier ou par la file tombait sur le
        // dossier ENTIER : 521 champs pour une demande qui n en porte que
        // deux. Le mode replie n existait que par l alerte de l accueil. Il
        // est desormais pose ICI, au point d entree commun a tous les ecrans,
        // donc le chemin est le meme d ou qu on vienne. Le dossier reste
        // entier : le bandeau de tache porte « Afficher tout le dossier ».
        if (RecetteActive is null && TacheEnAttente(numeroDossier) is { } attendue)
        {
            OuvrirTache(attendue.Recette, numeroDossier);
            return;
        }

        OuvrirDossier(connu);
    }

    /// <summary>La tache encore a faire sur cette affaire, s il y en a une.
    /// Lue dans le MEME releve que la tuile « Mes taches du jour » : une tache
    /// close n en ressort pas, et l ecran d ou l on vient n a rien a declarer.
    /// Pas dans AlertesOuvertes : depuis le 17/09/2026 elle ne rend plus que le
    /// catalogue des types d'alertes, sans aucune tache -- la regle ne jouait
    /// alors que pour une tache deja en memoire, jamais dans une fenetre neuve
    /// (onglet d'affaire sorti, constate le 19/11/2026).</summary>
    private (RecetteTache Recette, string Code)? TacheEnAttente(string numeroDossier)
    {
        foreach (var a in Accueil.TachesOuvertes())
        {
            if (a.Tache is not { } t || t.Dossier != numeroDossier) continue;
            if (RecettesTaches.ParCode(t.Code) is { } r) return (r, t.Code);
        }
        return null;
    }

    // ================= Saisie guidee (la frise) =================
    // Les etapes et leurs champs sont calques sur les tables reelles du
    // dossier RCS de RIG v2 (D:/RigApplication/Source/BaseDeDonnees/
    // RigDatabase/dbo/Tables) : DEMANDE, DOSSIER_RCS, CAPITAL, SIEGER +
    // ETABLISSEMENT, ACTIVITE, DIRIGEANT, OBSERVATION_RCS.
    // La colonne d'origine est rappelee sous chaque champ : c'est ce qui
    // permet de brancher la saisie sur la base sans deviner.

    // Ecran plein de la saisie guidee : il n'est plus un onglet, il s'ouvre
    // par le bouton « Controle du dossier » (la colonne de droite affiche
    // desormais le document, pas le formulaire).
    // Les etapes vivent dans la colonne du milieu : elles existent des qu'une
    // affaire est ouverte et que la colonne n'est pas fermee.
    private bool EtapesAffichees => DossierOuvert is not null && DonneesVisible;
    private bool EtapeADefiler;
    private int EtapeCourante;
    // Les etapes DEPLIEES de l'accordeon (plusieurs a la fois). Seules elles
    // portent leurs champs dans la vue : une etape repliee n'est qu'une ligne.
    private readonly HashSet<int> EtapesOuvertes = [0];

    /// <summary>
    /// L'etape CONTROLE (etat du dossier, mention) reste une etape du MODELE --
    /// ses champs, ses regles, le controle final, la regle de l'arbre -- mais
    /// n'est plus une ligne de l'accordeon : ses champs vivent dans le PIED, a
    /// cote de « Valider le dossier » (demande du 19/11/2026, conv-2022). Elle
    /// est la DERNIERE du modele : la liste montre les etapes qui la precedent,
    /// sous leurs index du modele. Aller vers elle ne deplie ni ne fait defiler
    /// rien : ses champs sont deja a l'ecran.
    /// </summary>
    private int IndexControle => Array.FindIndex(Etapes, e => e.Code == "CONTROLE");

    // Chaque etape garde SA fiche affichee : les 7 etapes sont a l'ecran en
    // meme temps, un index unique les ferait basculer ensemble.
    private readonly Dictionary<string, int> FicheParEtape = new();
    // Les controles de validite parcourent toutes les fiches d'une etape :
    // pendant ce parcours l'index affiche est mis de cote.
    private int? FicheForcee;

    // Ce qui est saisi est CONSERVE : il vit dans accueil.json, range par
    // affaire puis par etape. Une etape marquee Multiple porte plusieurs
    // fiches (plusieurs dirigeants, plusieurs etablissements), les autres
    // une seule.
    private string CleAffaire => DossierOuvert?.Numero ?? "sans-affaire";

    private List<Dictionary<string, string>> Fiches(string etape)
    {
        if (!Etat.Saisies.TryGetValue(CleAffaire, out var parEtape))
        {
            parEtape = new Dictionary<string, List<Dictionary<string, string>>>();
            Etat.Saisies[CleAffaire] = parEtape;
        }
        if (!parEtape.TryGetValue(etape, out var fiches) || fiches.Count == 0)
        {
            fiches = [NouvelleFiche(etape)];
            parEtape[etape] = fiches;
        }
        return fiches;
    }

    /// <summary>
    /// Une fiche neuve part PREREMPLIE : chaque champ qui a une valeur de
    /// depart l'a deja ecrite. Le redacteur corrige ce qui differe au lieu de
    /// tout taper — et la valeur existe vraiment dans la fiche, donc elle part
    /// au document et a l'enregistrement. Ce qui decrit la societe vient de
    /// L'AFFAIRE OUVERTE (<see cref="ValeursDeLAffaire"/>), meme vide : une colonne
    /// que l'affaire decrit sans en avoir la valeur ne retombe pas sur le defaut du
    /// champ (la date d'immatriculation de 004151 n'est pas la date du jour). Le defaut
    /// ne sert qu'aux colonnes neutres (type de dossier, monnaie, Non/Oui) et a une
    /// fiche sans affaire.
    /// </summary>
    // fix-ok: le Defaut des champs SIREN, denomination, gestion, adresse, activite et demande etait
    // SocieteDemo/DemandeDemo (AMIENS BILLARDS, 004188) pour toute affaire -- mesure : PlanTravailCheck
    // rouge, Kbis de 004151 lu « 2026B01067 | AMIENS BILLARDS | 12 rue des Trois Cailloux ».
    // fix-ok: une valeur VIDE de l'affaire retombait sur le Defaut DateDemo -- mesure : PlanTravailCheck
    // rouge, date d'immatriculation du Kbis de 004151 lue « 09/09/2026 » (date du jeu, pas celle de TRANSNORD).
    private Dictionary<string, string> NouvelleFiche(string etape)
        => NouvelleFiche(etape, ValeursDeLAffaire(DossierOuvert));

    private Dictionary<string, string> NouvelleFiche(string etape, Dictionary<string, string> deLAffaire)
    {
        var fiche = new Dictionary<string, string>();
        var e = Etapes.FirstOrDefault(x => x.Code == etape);
        if (e is null) return fiche;
        foreach (var c in e.Champs)
        {
            var depart = deLAffaire.TryGetValue(c.Colonne, out var v) ? v : c.Defaut;
            if (depart.Length > 0) fiche[c.Colonne] = depart;
        }
        return fiche;
    }

    /// <summary>
    /// Ce que le jeu de demonstration sait de l'affaire, par colonne de la fiche :
    /// le SIREN de son bandeau, le dossier cree par « Ouvrir un dossier »
    /// (AffairesOuvertes), sa fiche sommaire (<see cref="SommairesDemo"/> ; pour la date
    /// d'immatriculation, celle de sa societe, <see cref="SommaireDeLaSociete"/>), sa societe
    /// (JeuDemo.EntreprisesRequi, par numero d'affaire, le siege d'abord) et sa demande
    /// (JeuDemo.Demandes). Une donnee que l'affaire n'a pas reste VIDE : jusqu'au
    /// 20/11/2026 ces champs prenaient AMIENS BILLARDS pour toute affaire (Kbis de 004151
    /// TRANSNORD SA au nom d'AMIENS BILLARDS, SIREN refuse a la cle).
    /// </summary>
    private static Dictionary<string, string> ValeursDeLAffaire(Dossier? d)
    {
        if (d is null) return [];
        var ouvert = AffairesOuvertes.Details.FirstOrDefault(x => x.Numero == d.Numero);
        var sommaire = SommairesDemo.GetValueOrDefault(d.Numero);
        var societe = JeuDemo.EntreprisesRequi.Where(x => x.Gestion == d.Numero)
                                              .OrderBy(x => x.TypeAdresse == "Siège" ? 0 : 1).FirstOrDefault();
        var demande = JeuDemo.Demandes.FirstOrDefault(x => x.Dossier == d.Numero);
        var immatriculation = ouvert is { Immatriculation: var date } && date != default ? date.ToString("yyyy-MM-dd")
            : DateTime.TryParseExact(SommaireDeLaSociete(d)?.Immatriculation, "dd/MM/yyyy",
                                     CultureInfo.InvariantCulture, DateTimeStyles.None, out var immat)
            ? immat.ToString("yyyy-MM-dd") : "";
        var gestion = ouvert?.Numero ?? societe?.Gestion ?? "";
        var valeurs = new Dictionary<string, string>
        {
            ["DMND_NUM_DEMANDE"] = demande?.Numero ?? "",
            ["DMND_NUM_INDICATIF"] = gestion,
            ["DMND_LIBELLE_ECRAN"] = demande?.Nom ?? "",
            ["DMND_NOM"] = societe?.Dirigeant ?? "",
            ["DSSRC_SIREN"] = d.Siren,
            ["INSPM_DENOMINATION_STATUT"] = ouvert?.Denomination
                                          ?? (sommaire?.Designation is { Length: > 0 } nom ? nom : null)
                                          ?? societe?.Designation
                                          // Le titre ne nomme une societe que si l'affaire en a une (un
                                          // SIREN) : « Arrivee du courrier - lot 2026-36 » n'en est pas une.
                                          ?? (d.Siren.Length > 0 && d.Objet.Contains(" - ") ? Denomination(d.Objet) : ""),
            ["DSSRC_NUM_GESTION"] = gestion,
            ["DSSRC_DATE_IMMAT"] = immatriculation,
            ["DSSRC_DATE_PREMIERE_IMMATRICULATION"] = immatriculation,
            // L'adresse du bandeau d'abord : le Kbis et la fiche sommaire disent la meme.
            ["ETBLS_ID_ADRBS"] = sommaire?.Adresse is { Length: > 0 } adresse ? AdresseSurUneLigne(adresse)
                               : societe?.Adresse ?? "",
            ["ACTVT_ACTIVITE_DECLAREE"] = societe?.Activite ?? "",
        };
        // L'etat d'une demande inconnue n'est pas une donnee de la societe : le defaut
        // neutre du champ (« En saisie ») le tient.
        if (demande is not null) valeurs["DMND_ETAT_DEMANDE"] = demande.Etat;
        return valeurs;
    }

    /// <summary>« 8 Avenue du Parc\n80000 AMIENS » (fiche sommaire) ecrite comme les
    /// adresses enregistrees : « 8 Avenue du Parc, 80000 AMIENS ».</summary>
    private static string AdresseSurUneLigne(string adresse) => adresse.Replace("\n", ", ");

    /// <summary>
    /// Ce que l'ancien preremplissage ecrivait dans la fiche de TOUTE affaire
    /// (societe de demonstration AMIENS BILLARDS, demande 004188 NORD MARINE SAS), releve
    /// tel quel dans accueil.json le 20/11/2026 : onze affaires sur onze le portaient. Les
    /// deux dates d'immatriculation y etaient la date du jeu (JeuDemo.Aujourdhui, ecrite ici
    /// et non par DateDemo, initialise plus bas dans ce fichier), meme pour une affaire qui a
    /// la sienne (004176 : 12/03/2014 au bandeau).
    /// </summary>
    private static readonly Dictionary<string, string> AnciensDefautsDemo = new()
    {
        ["DMND_NUM_DEMANDE"] = "004188",
        ["DMND_NUM_INDICATIF"] = "2026B01067",
        ["DMND_LIBELLE_ECRAN"] = "Modification - NORD MARINE SAS",
        ["DMND_NOM"] = "DUPONT Jean",
        ["DSSRC_SIREN"] = "402 118 447",
        ["INSPM_DENOMINATION_STATUT"] = "AMIENS BILLARDS",
        ["DSSRC_NUM_GESTION"] = "2026B01067",
        ["ETBLS_ID_ADRBS"] = "12 rue des Trois Cailloux, 80000 AMIENS",
        ["ACTVT_ACTIVITE_DECLAREE"] = "Commerce de détail",
        ["CPTL_MONTANT"] = "10000",
        ["CPTL_TEXTE_CAPITAL"] = "Capital de 10 000 EUR divise en 1 000 actions de 10 EUR",
        ["DSSRC_DATE_IMMAT"] = JeuDemo.Aujourdhui.ToString("yyyy-MM-dd"),
        ["DSSRC_DATE_PREMIERE_IMMATRICULATION"] = JeuDemo.Aujourdhui.ToString("yyyy-MM-dd"),
    };

    /// <summary>
    /// Reprise UNIQUE des fiches deja enregistrees : une valeur egale a l'ancien
    /// defaut, et qui n'est pas celle d'une fiche neuve de l'affaire, n'a jamais ete
    /// saisie -- elle prend la valeur de la fiche neuve (ou se vide). Tout le reste est
    /// une saisie et ne bouge pas. Une seule fois par fichier (<see cref="AccueilEtat.DefautsDemoRepris"/>) :
    /// une valeur choisie ENSUITE, meme egale a l'ancien defaut, est une vraie saisie.
    /// </summary>
    private void ReprendreAnciensDefauts()
    {
        if (Etat.DefautsDemoRepris) return;
        foreach (var (numero, parEtape) in Etat.Saisies)
        {
            // Une cle sans affaire connue (« sans-affaire ») n'a aucune valeur a elle.
            var connue = AffairesConnues.Any(f => f.Numero == numero) || JeuDemo.Demandes.Any(x => x.Dossier == numero);
            var siennes = ValeursDeLAffaire(connue ? DossierDeNumero(numero) : null);
            foreach (var (etape, fiches) in parEtape)
            {
                var neuve = NouvelleFiche(etape, siennes);
                foreach (var fiche in fiches)
                {
                    foreach (var (colonne, ancien) in AnciensDefautsDemo)
                    {
                        if (!fiche.TryGetValue(colonne, out var v) || v != ancien) continue;
                        var depart = neuve.GetValueOrDefault(colonne, "");
                        if (depart == ancien) continue;
                        if (depart.Length > 0) fiche[colonne] = depart;
                        else fiche.Remove(colonne);
                    }
                }
            }
        }
        Etat.DefautsDemoRepris = true;
        Etat.Enregistrer();
    }

    private int IndexFiche(Etape etape)
    {
        var fiches = Fiches(etape.Code);
        if (FicheForcee is { } forcee) return Math.Clamp(forcee, 0, fiches.Count - 1);
        var i = FicheParEtape.TryGetValue(etape.Code, out var v) ? v : 0;
        return Math.Clamp(i, 0, fiches.Count - 1);
    }

    private void ChoisirFiche(Etape etape, int index)
        => FicheParEtape[etape.Code] = index;

    // Les champs d'une etape (ChampsSaisie du .razor) sont rendus par
    // web/src/plan/Etapes.tsx (fonction Champs), une seule fois pour toutes les
    // pages ; leur vue est calculee par ChampsVue (Pont/PlanTravailVue.cs) avec
    // les memes regles : Visible, RefusDe, RequisManquant, Valeur.

    private Dictionary<string, string> FicheVue(Etape etape)
        => Fiches(etape.Code)[IndexFiche(etape)];

    private string Valeur(Etape e, Champ c)
        => FicheVue(e).TryGetValue(c.Colonne, out var v) ? v : string.Empty;

    /// <summary>
    /// Chaque frappe porte la valeur sur la previsualisation (et les fenetres
    /// detachees) sans attendre la sortie du champ. L'enregistrement et le
    /// journal restent sur « change » : un evenement par frappe serait illisible.
    /// </summary>
    private void EcrireEnDirect(Etape e, Champ c, string? v)
    {
        FicheVue(e)[c.Colonne] = v ?? string.Empty;
        PublierDocument();
    }

    private static bool EstKbis(NoeudGed n)
        => n.Libelle.Contains("kbis", StringComparison.OrdinalIgnoreCase);

    private string LireSaisie(string codeEtape, string colonne)
    {
        var etape = Etapes.FirstOrDefault(x => x.Code == codeEtape);
        return etape is not null && FicheVue(etape).TryGetValue(colonne, out var v) ? v : string.Empty;
    }

    private string DenominationAffaire()
    {
        var objet = DossierOuvert?.Objet ?? "";
        var tiret = objet.LastIndexOf(" - ", StringComparison.Ordinal);
        return tiret >= 0 ? objet[(tiret + 3)..] : objet;
    }

    private void Ecrire(Etape e, Champ c, string? v)
    {
        FicheVue(e)[c.Colonne] = v ?? string.Empty;
        PublierDocument();
        Etat.Enregistrer();
        // Journal au grain de l ETAPE, pas du champ : un evenement par frappe
        // rendrait l historique illisible.
        Etat.Journaliser(CleAffaire, $"Saisie de l'étape {e.Titre}");
    }

    // Avancement d'une etape : toutes fiches confondues, sinon une deuxieme
    // fiche vide ferait reculer un pas deja complet sans qu'on comprenne.
    private (int Remplis, int Total) Avancement(Etape e)
    {
        var fiches = Fiches(e.Code);
        var remplis = fiches.Sum(f => e.Champs.Count(c =>
            f.TryGetValue(c.Colonne, out var v) && !string.IsNullOrWhiteSpace(v)));
        return (remplis, e.Champs.Length * fiches.Count);
    }

    private void AjouterFiche(Etape e)
    {
        var fiches = Fiches(e.Code);
        fiches.Add(NouvelleFiche(e.Code));
        FicheParEtape[e.Code] = fiches.Count - 1;
        Etat.Enregistrer();
    }

    private void SupprimerFiche(Etape e)
    {
        var fiches = Fiches(e.Code);
        if (fiches.Count <= 1) return;
        fiches.RemoveAt(IndexFiche(e));
        FicheParEtape[e.Code] = Math.Max(0, IndexFiche(e) - 1);
        Etat.Enregistrer();
    }

    /// <summary>
    /// Aller a une etape (lien vers un defaut, piece ouverte) : elle se DEPLIE
    /// dans l'accordeon, sans replier les autres, et la page la fait defiler
    /// jusqu'a elle. Le controle n'a pas de ligne (voir IndexControle) : rien a
    /// faire, ses champs sont dans le pied. Au-dela, on s'arrete a la derniere
    /// etape de la liste.
    /// </summary>
    private void AllerEtape(int index)
    {
        if (index == IndexControle) return;
        index = Math.Clamp(index, 0, IndexControle - 1);
        EtapeCourante = index;
        EtapesOuvertes.Add(index);
        Defiler(index, doux: true);
    }

    /// <summary>Un clic sur la ligne d'une etape : la deplie (elle devient la
    /// courante et la page l'amene en vue) ou la replie.</summary>
    private void BasculerEtape(int index)
    {
        if (index == IndexControle) return;
        index = Math.Clamp(index, 0, IndexControle - 1);
        if (EtapesOuvertes.Remove(index)) return;
        AllerEtape(index);
    }

    /// <summary>Remontee par la page (web/src/plan/pagination.ts) : l'etape la plus visible a change.</summary>
    private void EtapeVisible(int index)
    {
        if (index == EtapeCourante) return;
        EtapeCourante = Math.Clamp(index, 0, IndexControle - 1);
    }

    // ---- Controle de validite --------------------------------------
    // Deux natures de defaut, volontairement distinctes :
    //  - REQUIS MANQUANT : le champ est vide alors qu'il est obligatoire ;
    //  - VALEUR REFUSEE  : la valeur saisie ne tient pas (cle SIREN, date
    //    posterieure a aujourd'hui, code NAF mal forme...).
    // Melanger les deux ferait clignoter en rouge un formulaire vierge.

    private static readonly DateTime Ajd = DateTime.Today;

    private string? RefusDe(Etape e, Champ c)
    {
        if (!Visible(e, c)) return null;
        var motif = ValiditeSaisie.Refus(c.Controle, Valeur(e, c), Ajd);
        if (motif is not null) return motif;

        // Coherences entre deux dates d'une meme fiche.
        var fiche = FicheVue(e);
        if (c.Colonne == "DSSRC_DATE_EFFET")
        {
            fiche.TryGetValue("DSSRC_DATE_IMMAT", out var immat);
            fiche.TryGetValue("DSSRC_DATE_EFFET", out var effet);
            return ValiditeSaisie.RefusOrdre(immat, effet, "la date d'immatriculation");
        }
        if (c.Colonne == "ETBLS_DATE_DOMICILIATION")
        {
            fiche.TryGetValue("ETBLS_DATE_DEBUT", out var debut);
            fiche.TryGetValue("ETBLS_DATE_DOMICILIATION", out var domi);
            return ValiditeSaisie.RefusOrdre(debut, domi, "la date de début");
        }
        return null;
    }

    /// <summary>
    /// La condition « COLONNE=Valeur|Valeur2 » (ou « COLONNE=* » : renseigne)
    /// lue sur la fiche COURANTE. Pas de condition = toujours visible.
    /// </summary>
    private static bool ConditionRemplie(Dictionary<string, string> fiche, string visibleSi)
        => ConditionChamp.Remplie(fiche, visibleSi);

    private bool Visible(Etape e, Champ c) => ConditionRemplie(FicheVue(e), c.VisibleSi);

    // Un champ CACHE ne compte ni comme requis manquant ni comme refus :
    // sinon le controle final bloquerait sur un champ que personne ne voit.
    private bool RequisManquant(Etape e, Champ c)
        => c.Obligatoire && Visible(e, c) && string.IsNullOrWhiteSpace(Valeur(e, c));

    /// <summary>Ce qui bloque une etape, toutes ses fiches confondues.</summary>
    private (int Manquants, int Refuses) Defauts(Etape e)
    {
        var fiches = Fiches(e.Code);
        var manquants = 0;
        var refuses = 0;
        var memoire = FicheForcee;
        for (var i = 0; i < fiches.Count; i++)
        {
            FicheForcee = i;
            foreach (var c in e.Champs)
            {
                if (RequisManquant(e, c)) manquants++;
                else if (RefusDe(e, c) is not null) refuses++;
            }
        }
        FicheForcee = memoire;
        return (manquants, refuses);
    }

    /// <summary>Un defaut precis, tel qu'il sera montre au controle final.</summary>
    private record Defaut(int IndexEtape, string Etape, int Fiche, string Unite,
                         string Champ, string Colonne, string Motif, bool EstManquant);

    /// <summary>
    /// Tous les defauts des 7 etapes, a plat. C'est ce que le controle final
    /// presente : sans cette liste, il faudrait rouvrir chaque etape une par
    /// une pour savoir ce qui bloque.
    /// </summary>
    private List<Defaut> TousLesDefauts()
    {
        var liste = new List<Defaut>();
        var memoireFiche = FicheForcee;

        for (var e = 0; e < Etapes.Length; e++)
        {
            var etape = Etapes[e];
            var fiches = Fiches(etape.Code);
            for (var f = 0; f < fiches.Count; f++)
            {
                FicheForcee = f;
                foreach (var c in etape.Champs)
                {
                    if (RequisManquant(etape, c))
                    {
                        liste.Add(new Defaut(e, etape.Titre, f, etape.Unite,
                            c.Libelle, c.Colonne, "à renseigner", true));
                    }
                    else if (RefusDe(etape, c) is { } motif)
                    {
                        liste.Add(new Defaut(e, etape.Titre, f, etape.Unite,
                            c.Libelle, c.Colonne, motif, false));
                    }
                }
            }
        }

        FicheForcee = memoireFiche;
        return liste;
    }

    private void AllerAuDefaut(Defaut d)
    {
        FicheParEtape[Etapes[d.IndexEtape].Code] = d.Fiche;
        AllerEtape(d.IndexEtape);
    }

    /// <summary>
    /// Lien du bandeau : la colonne des etapes peut etre fermee, ou occupee
    /// par une fiche d'informations. On l'affiche d'abord ; le defilement
    /// jusqu'au defaut part avec la vue, et la page le joue APRES avoir rendu la
    /// zone des pages (le Task.Delay(1) du .razor attendait ce rendu).
    /// </summary>
    private void AllerAuDefautDepuisBandeau(Defaut d)
    {
        if (NoeudSelectionne is { EstFiche: true }) NoeudSelectionne = null;
        DonneesVisible = true;
        FicheParEtape[Etapes[d.IndexEtape].Code] = d.Fiche;
        // AllerEtape en fait la courante ; un defaut du controle reste dans le pied.
        AllerEtape(d.IndexEtape);
    }

    /// <summary>
    /// Un dossier valide au controle final l est PARTOUT : grille de
    /// resultats, tuile Ma file, visionneuse. Une seule source de verite,
    /// sinon les trois ecrans se contrediraient.
    /// </summary>
    private bool EstValide(string numeroDossier) => Etat.Valides.Contains(numeroDossier);

    private bool DossierValide => EstValide(CleAffaire);

    private void ValiderDossier()
    {
        // Ceinture ET bretelles : le bouton est deja desactive, mais un
        // dossier ne doit pas pouvoir etre valide par un autre chemin.
        // Un dossier du greffe n'a pas de saisie ici, donc rien a valider.
        if (Reel(CleAffaire) is not null || TousLesDefauts().Count > 0) return;
        Etat.Valides.Add(CleAffaire);
        Etat.Enregistrer();
        Etat.Journaliser(CleAffaire, "Dossier VALIDE au controle final");
    }

    private void RouvrirDossier()
    {
        Etat.Valides.Remove(CleAffaire);
        Etat.Enregistrer();
        Etat.Journaliser(CleAffaire, "Saisie ROUVERTE apres validation");
    }

    /// <summary>
    /// Un champ du formulaire guide.
    ///
    /// Defaut   : la valeur de DEPART, ECRITE dans la fiche a sa creation (pas
    ///            seulement affichee) — c'est elle qui part au document et dans
    ///            accueil.json. Elle vient des listes de Metier/ (JeuDemo,
    ///            Greffes), jamais d'une valeur inventee ici.
    /// VisibleSi: condition d'affichage, « COLONNE=Valeur » (plusieurs valeurs
    ///            separees par « | », « * » = champ renseigne, quel qu'il soit).
    ///            La colonne testee est celle de la MEME fiche : un dirigeant
    ///            personne morale ne cache pas un champ de l'etablissement.
    /// </summary>
    private record Champ(string Libelle, string Colonne, string Type = "text",
                         string Exemple = "", bool Obligatoire = false,
                         string Largeur = "moitie", string[]? ChoixPossibles = null,
                         string Controle = "", string Defaut = "", string VisibleSi = "")
    {
        public string[] Choix => ChoixPossibles ?? [];
    }

    private record Etape(string Code, string Titre, string Source, Champ[] Champs,
                         bool Multiple = false, string Unite = "Fiche");

    /// <summary>
    /// La date du jeu de demonstration (Metier/JeuDemo.cs), au format que
    /// rend un champ « date ». Les valeurs de depart s'y accrochent : aucune
    /// date n'est ecrite en dur dans le formulaire.
    /// </summary>
    private static readonly string DateDemo = JeuDemo.Aujourdhui.ToString("yyyy-MM-dd");
    private static readonly string GreffeDefaut = $"{Greffes.Defaut.Code} - {Greffes.Defaut.Ville}";

    // Les champs qui decrivent la SOCIETE (SIREN, denomination, gestion, adresse,
    // activite, capital, demande, deposant) n'ont pas de defaut ici : ils partent de
    // l'affaire ouverte (ValeursDeLAffaire). Ils prenaient AMIENS BILLARDS, la
    // societe de demonstration, pour toute affaire, jusqu'au 20/11/2026.

    /// <summary>
    /// Les adresses connues du jeu de demonstration. La colonne v2 s'appelle
    /// ETABLISSEMENT.ID_ADRBS : c'est un RENVOI vers une adresse deja
    /// enregistree, pas du texte saisi. Le champ est donc une liste : celles des
    /// societes ET celles des fiches sommaires, que la fiche d'une affaire reprend.
    /// </summary>
    private static readonly string[] AdressesDemo =
        JeuDemo.EntreprisesRequi.Select(e => e.Adresse)
               .Concat(SommairesDemo.Values.Where(s => s.Adresse.Length > 0).Select(s => AdresseSurUneLigne(s.Adresse)))
               .Distinct().ToArray();

    private readonly Etape[] Etapes =
    [
        new("DEMANDE", "Demande", "table DEMANDE",
        [
            new("Numéro de demande", "DMND_NUM_DEMANDE", Exemple: "2026B01067", Obligatoire: true),
            new("Numéro indicatif", "DMND_NUM_INDICATIF", Exemple: "2024/0141"),
            new("Libellé à l'écran", "DMND_LIBELLE_ECRAN", Exemple: "Immatriculation - AMIENS BILLARDS", Largeur: "pleine"),
            new("État de la demande", "DMND_ETAT_DEMANDE", Obligatoire: true,
                ChoixPossibles: JeuDemo.EtatsDemande, Defaut: "En saisie"),
            new("Nom du déposant", "DMND_NOM", Exemple: "DUPONT Jean")
        ]),

        new("IDENTITE", "Identité", "tables DOSSIER_RCS et INSCRIT_PM",
        [
            new("SIREN", "DSSRC_SIREN", Exemple: "109 678 235", Obligatoire: true, Controle: "siren"),
            // Kbis « Denomination ou raison sociale » : colonne v2
            // INSCRIT_PM.DENOMINATION_STATUT. L'apercu prenait jusqu'ici le
            // libelle de l'affaire, qui n'est pas la denomination statutaire.
            // INSCRIT_PM : une personne PHYSIQUE n'a pas de denomination statutaire,
            // elle a un patronyme. Le champ disparait comme le font deja, en
            // miroir, les champs INSCRIT_PP pour une personne morale.
            new("Dénomination statutaire", "INSPM_DENOMINATION_STATUT", Largeur: "pleine",
                Obligatoire: true, Exemple: "AMIENS BILLARDS",
                VisibleSi: "DSSRC_TYPE_RCS=Personne morale|Etablissement principal"),
            new("Numéro de gestion", "DSSRC_NUM_GESTION", Exemple: "2024 B 00141", Obligatoire: true),
            new("Type de dossier", "DSSRC_TYPE_RCS", Obligatoire: true,
                ChoixPossibles: ["Personne morale", "Personne physique", "Établissement principal"],
                Defaut: "Personne morale"),
            new("Date d'immatriculation", "DSSRC_DATE_IMMAT", Type: "date", Obligatoire: true,
                Controle: "date-passee", Defaut: DateDemo),
            // DOSSIER_RCS.DATE_PREMIERE_IMMATRICULATION (Metier/InformationsDossier.cs) :
            // le Kbis la distingue de la date d'immatriculation au greffe courant.
            new("Date de 1re immatriculation", "DSSRC_DATE_PREMIERE_IMMATRICULATION", Type: "date",
                Controle: "date-passee", Defaut: DateDemo),
            new("Motif d'immatriculation", "DSSRC_MOTIF_IMMAT",
                ChoixPossibles: ["Création", "Transfert de siège", "Reprise", "Réactivation"],
                Defaut: "Création"),
            // Un transfert vient d'un autre greffe : son numero de gestion
            // anterieur (DOSSIER_RCS.NUM_ANTERIEUR) n'a de sens que la.
            new("N° de gestion antérieur", "DSSRC_NUM_ANTERIEUR", Exemple: "2019 B 00712",
                VisibleSi: "DSSRC_MOTIF_IMMAT=Transfert de siege"),
            new("Date d'effet", "DSSRC_DATE_EFFET", Type: "date", Defaut: DateDemo),
            new("Provisoirement sans activité", "DSSRC_PROVISOIREMENT_SANS",
                ChoixPossibles: ["Non", "Oui"], Defaut: "Non"),
            // DOSSIER_RCS.AUTO_ENTREPRENEUR : n'existe que pour une personne physique.
            new("Micro-Entrepreneur", "DSSRC_AUTO_ENTREPRENEUR", ChoixPossibles: ["Non", "Oui"],
                Defaut: "Non", VisibleSi: "DSSRC_TYPE_RCS=Personne physique"),
            // Identite de la personne physique (table INSCRIT_PP) : masquee
            // pour une personne morale, ou ces champs n'ont aucun sens.
            new("Civilité", "INSPP_CIVILITE", ChoixPossibles: ["M.", "Mme"], Defaut: "M.",
                VisibleSi: "DSSRC_TYPE_RCS=Personne physique"),
            new("Patronyme", "INSPP_PATRONYME", Exemple: "DUPONT",
                VisibleSi: "DSSRC_TYPE_RCS=Personne physique"),
            new("Date de naissance", "INSPP_DATE_NAISSANCE", Type: "date", Controle: "date-passee",
                VisibleSi: "DSSRC_TYPE_RCS=Personne physique")
        ]),

        new("CAPITAL", "Capital", "table CAPITAL",
        [
            // Ni montant ni texte par defaut : « 10 000 EUR, 1 000 actions de 10 EUR » est le capital
            // d'AMIENS BILLARDS (Metier/ArbreGed.cs, son Kbis et son BODACC), et il partait sur le Kbis
            // de toute affaire jusqu'au 20/11/2026. Le jeu ne connait le capital d'aucune affaire.
            new("Montant du capital", "CPTL_MONTANT", Type: "number", Exemple: "10000", Obligatoire: true, Controle: "montant"),
            new("Monnaie", "CPTL_MONNAIE", ChoixPossibles: ["EUR", "USD", "CHF"], Obligatoire: true, Defaut: "EUR"),
            new("Capital variable", "CPTL_VARIABLE", ChoixPossibles: ["Non", "Oui"], Defaut: "Non"),
            // Le minimum statutaire ne se declare QUE pour un capital variable.
            new("Minimum statutaire", "CPTL_MINIMUM_STATUTAIRE", Type: "number", Controle: "montant",
                VisibleSi: "CPTL_VARIABLE=Oui"),
            new("Taux de libération", "CPTL_TAUX_LIBERATION", Type: "number", Exemple: "100",
                Controle: "taux", Defaut: "100"),
            new("Apports en nature", "CPTL_APPORTS_NATURE", ChoixPossibles: ["Non", "Oui"], Defaut: "Non"),
            new("Texte du capital", "CPTL_TEXTE_CAPITAL", Largeur: "pleine",
                Exemple: "Capital de 10 000 EUR divise en 1 000 actions de 10 EUR")
        ]),

        new("SIEGE", "Siège et établissements", "tables SIEGER et ETABLISSEMENT",
        [
            new("Type d'adresse", "ETBLS_TYPE_ADRESSE", Obligatoire: true,
                ChoixPossibles: ["Siège social", "Établissement principal", "Établissement secondaire"],
                Defaut: "Siège social"),
            // Kbis « Adresse du siege » : colonne v2 ETABLISSEMENT.ID_ADRBS.
            // L'apercu imprimait le TYPE d'adresse faute de ce champ.
            new("Adresse", "ETBLS_ID_ADRBS", Largeur: "pleine", Obligatoire: true,
                Exemple: "12 rue des Lilas 80000 AMIENS",
                ChoixPossibles: AdressesDemo),
            // Entete du Kbis : colonne v2 ETABLISSEMENT.CODE_GREFFE, jusqu'ici
            // ecrite en dur (« Amiens ») dans l'apercu.
            new("Code greffe", "ETBLS_CODE_GREFFE", Obligatoire: true,
                ChoixPossibles: Greffes.Choix, Defaut: GreffeDefaut),
            new("Date de début", "ETBLS_DATE_DEBUT", Type: "date", Obligatoire: true,
                Controle: "date-passee", Defaut: DateDemo),
            new("Statut du local", "ETBLS_STATUT_LOCAL",
                ChoixPossibles: ["Propriétaire", "Locataire", "Domiciliataire", "Mise à disposition"],
                Defaut: "Locataire"),
            new("Mode d'exploitation", "ETBLS_MODE_EXPLOITATION",
                ChoixPossibles: ["Exploitation directe", "Location-gérance", "Gérance mandat"],
                Defaut: "Exploitation directe"),
            new("Origine du fonds", "ETBLS_ORIGINE_FONDS",
                ChoixPossibles: ["Création", "Achat", "Apport", "Succession"], Defaut: "Création"),
            // Une date de domiciliation ne concerne qu'un local domicilie.
            new("Date de domiciliation", "ETBLS_DATE_DOMICILIATION", Type: "date", Defaut: DateDemo,
                VisibleSi: "ETBLS_STATUT_LOCAL=Domiciliataire"),
            // AJOUT - section LOI_1956 « Loi de 1956 (location-gerance) » de
            // Metier/InformationsDossier.cs : un fonds donne en location-gerance
            // porte un acte date, une expiration et une regle de reconduction.
            // Rien de tout cela n'existait dans la maquette.
            new("Date de l'acte de location-gérance", "LOI56_DATE_ACTE", Type: "date",
                Controle: "date-passee", Defaut: DateDemo,
                VisibleSi: "ETBLS_MODE_EXPLOITATION=Location-gerance"),
            new("Expiration de la location-gérance", "LOI56_DATE_EXPIRATION", Type: "date",
                VisibleSi: "ETBLS_MODE_EXPLOITATION=Location-gerance"),
            new("Avec tacite reconduction", "LOI56_TACITE_RECONDUC", ChoixPossibles: ["Oui", "Non"],
                Defaut: "Oui", VisibleSi: "ETBLS_MODE_EXPLOITATION=Location-gerance")
        ], Multiple: true, Unite: "Établissement"),

        new("ACTIVITE", "Activité", "table ACTIVITE",
        [
            new("Activité déclarée", "ACTVT_ACTIVITE_DECLAREE", Largeur: "pleine", Obligatoire: true,
                Exemple: "Prestation de services informatiques, conseil en systèmes"),
            new("Code NAF", "ACTVT_CODE_NAF", Exemple: "6202A", Controle: "naf"),
            new("Code APE", "ACTVT_CODE_APE", Exemple: "6202A", Controle: "naf"),
            new("Nature des activités", "ACTVT_NATURE_ACTIVITES",
                ChoixPossibles: ["Commerciale", "Artisanale", "Libérale", "Agricole"],
                Defaut: "Commerciale"),
            new("Date de début", "ACTVT_DATE_DEBUT", Type: "date", Obligatoire: true,
                Controle: "date-passee", Defaut: DateDemo),
            new("Activité réglementée", "ACTVT_ACTIVITE_REGLEMENTEE", ChoixPossibles: ["Non", "Oui"], Defaut: "Non"),
            new("Activité ambulante", "ACTVT_ACTIVITE_AMBULANTE", ChoixPossibles: ["Non", "Oui"], Defaut: "Non"),
            new("Activité permanente", "ACTVT_PERMANENTE", ChoixPossibles: ["Oui", "Non"], Defaut: "Oui"),
            // AJOUT - ACTIVITE.SAISONNIERE (Metier/InformationsDossier.cs, section
            // ACTIVITE) : v2 le demande, la maquette ne l'avait pas. Une activite
            // non permanente est saisonniere ou occasionnelle : la question ne se
            // pose que dans ce cas.
            new("Activité saisonnière", "ACTVT_SAISONNIERE", ChoixPossibles: ["Oui", "Non"],
                Defaut: "Oui", VisibleSi: "ACTVT_PERMANENTE=Non")
        ]),

        new("DIRIGEANTS", "Dirigeants", "table DIRIGEANT",
        [
            new("Fonction", "DRGNT_FONCTION_DIRIGEANT", Obligatoire: true,
                ChoixPossibles: ["Président", "Directeur général", "Gérant", "Commissaire aux comptes", "Administrateur"],
                Defaut: "Gérant"),
            new("Personne physique", "DRGNT_PERSONNE_PHYSIQUE", ChoixPossibles: ["Oui", "Non"],
                Obligatoire: true, Defaut: "Oui"),
            new("Numéro d'ordre", "DRGNT_NUM_ORDRE", Type: "number", Exemple: "1", Defaut: "1"),
            new("Date d'entrée", "DRGNT_DATE_ENTREE", Type: "date", Obligatoire: true,
                Controle: "date-passee", Defaut: DateDemo),
            // Un dirigeant personne PHYSIQUE n'a pas de SIREN : le champ dispraait
            // de l'ecran au lieu de rester vide et incomprehensible.
            new("SIREN du dirigeant", "DRGNT_NUM_SIREN", Exemple: "si personne morale", Controle: "siren",
                VisibleSi: "DRGNT_PERSONNE_PHYSIQUE=Non"),
            // AJOUT - section DIRIGEANT_PM de Metier/InformationsDossier.cs
            // (DENOMINATION_STATUT) : un dirigeant personne morale se nomme, la
            // maquette ne demandait que son SIREN.
            new("Dénomination du dirigeant", "DRGPM_DENOMINATION_STATUT", Largeur: "pleine",
                Exemple: "HOLDING DUPONT SAS",
                VisibleSi: "DRGNT_PERSONNE_PHYSIQUE=Non"),
            new("Organe collégial", "DRGNT_ORGANE_COLLEGIAL", ChoixPossibles: ["Non", "Oui"], Defaut: "Non"),
            new("Associé indéfiniment responsable", "DRGNT_ASSOCIE_ISR", ChoixPossibles: ["Non", "Oui"], Defaut: "Non")
        ], Multiple: true, Unite: "Dirigeant"),

        new("CONTROLE", "Contrôle", "table OBSERVATION_RCS",
        [
            new("Texte de la mention", "OBSRC_TEXTE_MENTION", Largeur: "pleine",
                Exemple: "Observation portée au registre"),
            // MENTION_OBSERVATION.DATE_MENTION et .DIFFUSABLE (Metier/InformationsDossier.cs) :
            // une mention sans date ni regle de diffusion n'est pas publiable.
            // Ils n'apparaissent que si une mention est effectivement redigee.
            new("Date de la mention", "MNTOB_DATE_MENTION", Type: "date", Controle: "date-passee",
                Defaut: DateDemo, VisibleSi: "OBSRC_TEXTE_MENTION=*"),
            new("Diffusable Kbis", "MNTOB_DIFFUSABLE", ChoixPossibles: ["Oui", "Non"], Defaut: "Oui",
                VisibleSi: "OBSRC_TEXTE_MENTION=*"),
            // Seul un dossier « Conforme » se valide (ValiditeSaisie, controle
            // « conforme ») : le motif s'affiche sous le champ, dans le pied.
            new("État du dossier", "DSSRC_ETAT_DOSSIER", Obligatoire: true,
                ChoixPossibles: ["À contrôler", "Conforme", "En anomalie"], Defaut: "À contrôler",
                Controle: "conforme")
        ])
    ];

    // ================= Les gestes de l'accueil =================

    /// <summary>Ce que seul le plan de travail sait, passe a la vue de l'accueil.</summary>
    private Pont.ContexteAccueil ContexteDeLAccueil()
    {
        return new(AccueilRecouvert, ProcOuverte?.Code) { OperationOuverte = ProcOuverte is { } p ? VerbeDeLOnglet(p.Code)?.Titre : null };
    }

    /// <summary>Un geste de la barre ou de l'accueil : la session l'applique ; ce
    /// qu'il demande hors de l'accueil (ouvrir, fenetre) est fait ici.</summary>
    public void SurGesteAccueil(Pont.GesteIle g)
    {
        var avant = Apparence;
        var demande = Accueil.Agir(g.Nom, g.Valeur);
        if (Apparence != avant) ApparenceChange?.Invoke();
        if (demande is null) return;
        switch (demande.Quoi)
        {
            case Pont.DemandeAccueil.OuvrirCode:
                if (demande.Operation is { } operation) OuvrirEntree(operation, demande.Valeur);
                else OuvrirCode(demande.Valeur);
                break;
            case Pont.DemandeAccueil.OuvrirAlerte: OuvrirAlerte(demande.Alerte!); break;
            case Pont.DemandeAccueil.OuvrirNumero: OuvrirParNumero(demande.Valeur); break;
            case Pont.DemandeAccueil.OuvrirPalette: OuvrirPalette(demande.Valeur, ancree: true); break;
            case Pont.DemandeAccueil.LoginChange: ApresChangementLogin(); break;
            case Pont.DemandeAccueil.ThemeChange: Fenetre?.AppliquerFond(Theme, Etat.FondUni); break;
            case Pont.DemandeAccueil.Deplacer: Fenetre?.Deplacer(); break;
            case Pont.DemandeAccueil.Reduire: Fenetre?.Reduire(); break;
            case Pont.DemandeAccueil.Agrandir: Fenetre?.BasculerAgrandissement(); break;
            case Pont.DemandeAccueil.Fermer: Fenetre?.Fermer(); break;
            default: throw new InvalidOperationException($"Demande inconnue de l'accueil : {demande.Quoi}.");
        }
        // Une affaire ouverte d'ici (palette, alerte) a pu ouvrir une carte : comme apres Agir.
        RetenirLesCartes();
    }

    /// <summary>Un minuteur de l'accueil a releve (performance, actualites) : la vue suit.</summary>
    private void SurChangeAccueil() => Change?.Invoke();

    /// <summary>
    /// Le clic sur une alerte EMMENE : soit sur l'affaire nommee par l'alerte,
    /// soit sur l'ecran du traitement concerne. Sans cela la tuile disait un
    /// probleme sans donner le moyen de le traiter.
    /// </summary>
    private void OuvrirAlerte(AlerteGreffe a)
    {
        // Une alerte de LOT ouvre le TABLEAU des dossiers de cette recette,
        // deja selectionnee : l'alerte dit « ces dossiers-la », l'ecran doit
        // s'ouvrir dessus, pas sur un choix a refaire.
        if (a.Lot is { Length: > 0 } codeLot)
        {
            LotDemande = codeLot;
            OuvrirCode("PROC_TACHES_LOT");
            return;
        }

        // Une alerte task driven ouvre la TACHE, pas seulement l'affaire.
        if (a.Tache is { } t && RecettesTaches.ParCode(t.Code) is { } recette)
        {
            OuvrirTache(recette, t.Dossier);
            return;
        }
        if (a.Affaire is { Length: > 0 } numero) { OuvrirParNumero(numero); return; }
        OuvrirCode(a.Cible);
    }

    /// <summary>SIREN pose dans l'ecran d'ouverture quand on y arrive depuis une
    /// recherche restee vide.</summary>
    private string? SirenAImmatriculer;

    /// <summary>Change avec le SIREN : l'ecran est RECONSTRUIT, sinon Blazor
    /// reutiliserait l'instance et le numero ne serait pas repose.</summary>
    private object CleOuverture => SirenAImmatriculer ?? "ouverture-vierge";

    /// <summary>La recherche n'a rien trouve : on bascule sur l'ouverture d'un
    /// dossier, en emportant le SIREN deja saisi.</summary>
    private void OuvrirUnDossierPour(string siren)
    {
        SirenAImmatriculer = string.IsNullOrWhiteSpace(siren) ? null : siren.Trim();
        OuvrirProc(new Proc("OUVERTURE_DOSSIER", "Ouverture d'un dossier RCS"));
    }
}
