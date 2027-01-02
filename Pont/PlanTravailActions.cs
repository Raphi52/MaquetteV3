using System.Globalization;
using RigV3.Contrats.EcransGeneres;
using RigV3.Contrats.EcransMain;
using RigV3.Contrats.Socle;

namespace RigV3Desktop.Pont;

// ============================================================
// LA BARRE D'ACTIONS DU DOSSIER, cote session (plan « Vue du dossier = coeur des
// actions », lot 1, 20/11/2026). Le catalogue est Metier/ActionsDossier.cs ; la
// barre, le ruban de l'entete (web/src/plan/Ruban.tsx). Un seul geste, « actionDossier » :
//   - une action LOCALE se joue dans la page de l'affaire : le Kbis a jour dans la
//     colonne du document, son impression, l'impression de l'arborescence, l'envoi
//     du dossier entier par mail (les modales existantes) ;
//   - une action d'ECRAN ouvre l'ecran dans son onglet « pour ce dossier »
//     (OuvrirProcDepuisAffaire, PlanTravail.cs) : l'onglet retient l'affaire, l'ecran
//     en recoit le contexte (EcranProcVue.Dossier) et montre la puce « ← Dossier »,
//     qui y ramene (geste « retourDossier ») ; fermer l'onglet y ramene aussi ;
//   - un COURRIER (lot 9) : les modeles de courrier qui valent pour l'affaire remplacent la
//     famille « courriers » de la barre ; en choisir un produit le courrier et le montre dans
//     la colonne du document.
// Le pre-remplissage de chaque ecran par ce contexte est le lot 2 du plan.
//
// LES COURRIERS D'UN DOSSIER DU GREFFE (TRA-013, lot 23 du plan-78e3a1ea, 20/12/2026). Ils ne
// sont plus rediges ici : la barre propose les modeles que le serveur lit pour ce dossier
// (GET RoutesCourriers.Modeles, lus avec le dossier ; Serveur/Socle/Courriers/CourriersDuDossier.cs,
// la seule lecture des modeles de edi.CourrierJudiciaire), et un clic le fait ECRIRE par le
// serveur (POST RoutesCourriers.Ecrire) : l'edition du modele, son PDF produit par le moteur
// commun des documents (MoteurEditions), range dans la GED et trace au journal des gestes. La
// colonne du document montre ce PDF (le document produit de l'edition, comme une piece du
// greffe : Pont/DossierDuGreffePieces.cs) ; un refus du serveur (droit de RIG v2, modele que la
// V3 ne produit pas, destinataire manquant) s'y dit, comme les autres gestes refuses d'un
// dossier du greffe (GesteNonBranche). Un dossier RCS : le courrier divers COURRIER_DIV, a la
// societe a l'adresse de son siege ; une instance ou une procedure collective : les modeles
// actifs de son type, en tete des actions du tribunal.
// LA FENETRE « ÉCRIRE » (lot 24, 21/12/2026) : un courrier qui a un destinataire s'ecrit apres
// une saisie, comme PROC_COURRIER et son tableau d'edition lot 2 dans RIG v2 -- le destinataire
// (choisi pour une instance), le texte d'un courrier libre, le canal (courrier ou courriel, son
// adresse et son modele de courriel) ; le serveur cree la demande COURRIER du dossier avec lui.
// Une affaire de la DEMONSTRATION garde ses modeles (Metier/CourriersDivers.cs) et sa redaction
// en texte (ProduireCourrier) : aucun serveur ne la produit.
// LES ETIQUETTES DES PARTIES D'UNE INSTANCE (TRA-014, lot 37 du plan-78e3a1ea, 22/12/2026) : apres
// ses courriers, la barre « Écrire » d'une instance du greffe propose « Étiquettes des parties » ;
// un clic fait produire la planche par le serveur (POST RoutesCourriers.Etiquettes, une etiquette
// par partie) et la colonne du document montre son PDF. Sans la fonction JREG de RIG v2 (lue avec
// les courriers, RoutesDroits.Verifier ; ou refusee au clic, 403), le bouton est grise avec le
// motif du serveur. Les etiquettes des declarations d'un jour ont leur ecran (Pont/EcranEtiquettes.cs).
// ============================================================
public sealed partial class SessionPlanTravail
{
    /// <summary>Ce que porte la modale d'impression quand ce n'est pas la piece ouverte :
    /// l'arborescence du dossier. Nul = la piece ouverte (OuvrirImpression le remet a nul).</summary>
    private string? ImpressionDe;

    /// <summary>Ce que porte la modale d'envoi par mail quand ce n'est pas la piece ouverte :
    /// le dossier entier. Nul = la piece ouverte (OuvrirEnvoiMail le remet a nul).</summary>
    private string? EnvoiDe;

    /// <summary>Le dernier courrier produit depuis la barre : un document de la page, hors du
    /// classeur. Tant qu'il est ouvert, la colonne du document ne lui accole aucune valeur de
    /// formulaire (VueApercu) : un courrier n'est pas une piece d'une etape de saisie.</summary>
    private NoeudGed? CourrierRedige;

    /// <summary>Vrai pour le courrier produit : il n'est la piece d'aucune etape de saisie. Son
    /// libelle le rattacherait a une etape au hasard (EtapeDuNoeud : « mandataire » = CONTROLE) :
    /// ni valeur de formulaire (apercu, fenetre detachee : ValeursDocument), ni « Editer ».</summary>
    // fix-ok: PlanTravailCheck rouge sur main 71f90e9 -- « Editer » sur le courrier ouvrait CONTROLE.
    // Une piece d'un dossier du greffe non plus (Pont/DossierDuGreffe.cs) : le formulaire est celui de la demonstration.
    private bool HorsSaisie(NoeudGed n) => ReferenceEquals(n, CourrierRedige) || Reel(AffaireChargee?.Numero) is not null;

    /// <summary>Les actions que la barre montre sur cette affaire : celles de son type,
    /// moins celles qui n'y auraient pas d'effet ou pas de droit ; la famille des courriers
    /// cede sa place aux modeles qui valent pour l'affaire -- aucun, rien. Une affaire
    /// judiciaire du greffe a ses courriers en tete, puis les actions du tribunal (conv-3132,
    /// 23/12/2026 : sa page n'avait que ses courriers, il fallait repasser par l'accueil) ; une
    /// instance y ajoute ses etiquettes (lot 37) ; une inscription n'est pas au role, elle n'a que
    /// ce qui vaut pour toute affaire.</summary>
    private IEnumerable<ActionDossier> ActionsDisponibles(Dossier d)
    {
        if (Reel(d.Numero) is { Etat: EtatDuGreffe.Judiciaire, Judiciaire.Nature: var nature })
        {
            var siennes = ActionsDossier.Pour(DomaineGed.Judiciaire)
                .Where(a => a.Code != ActionsDossier.Courriers && EcranSurDossier.VautPour(a, NatureDuDossier(d)) && Disponible(a, d)).ToList();
            var lettres = ActionsDossier.DesCourriers(ModelesDeLaBarre(d), siennes.Select(a => a.Touche));
            return nature == NaturesAffaire.Instance
                ? [.. lettres, ActionsDossier.EtiquettesDesParties(siennes.Concat(lettres).Select(a => a.Touche)), .. siennes] : [.. lettres, .. siennes];
        }
        var actions = ActionsDossier.Pour(d.Type).Where(a => Disponible(a, d)).ToList();
        if (!actions.Any(a => a.Code == ActionsDossier.Courriers)) return actions;
        var courriers = ActionsDossier.DesCourriers(ModelesDeLaBarre(d), actions.Where(a => a.Code != ActionsDossier.Courriers).Select(a => a.Touche));
        return actions.SelectMany(a => a.Code == ActionsDossier.Courriers ? courriers : [a]);
    }

    /// <summary>Les modeles de la barre, UN SEUL CALCUL par affaire : pour un dossier du greffe, ceux que le serveur propose (lus avec le
    /// dossier, LireCourriersAsync) -- aucun tant qu'ils ne sont pas lus ; pour une affaire JUDICIAIRE de la demonstration, ceux de sa nature
    /// (Metier/CourriersDivers.cs, une liste judiciaire : un dossier RCS de la demonstration n'en a aucun, meme si la recherche lui donne
    /// une nature d'affaire, comme 004176 « instance », Pont/EcranRechAffaires.cs).</summary>
    // fix-ok: PlanTravailCheck rouge (2 echecs, 004176) une fois la famille ouverte au RCS -- la demonstration donnait a ce dossier RCS
    // les courriers d'instance de sa nature de recherche ; la liste de demonstration est reservee au judiciaire (d.Type).
    private IEnumerable<ModeleDeLaBarre> ModelesDeLaBarre(Dossier d)
        => Reel(d.Numero) is { } reel
            ? CourriersLus.GetValueOrDefault(reel.Greffe + "|" + d.Numero)?.Modeles.Select(m => new ModeleDeLaBarre(m.Code, m.Libelle, m.NonProduit)) ?? []
            : d.Type != DomaineGed.Judiciaire ? []
            : CourriersDivers.Pour(EcranRechAffaires.NatureDe(d.Numero)).Select(m => new ModeleDeLaBarre(m.Code, m.Libelle));

    /// <summary>La barre se montre une fois l'affaire lue : tant que la base n'a rien rendu d'un dossier du greffe, on ne sait pas ce qu'il est.</summary>
    private static bool BarreMontree(DossierDuGreffe? reel) => reel is null or { Etat: EtatDuGreffe.Lu or EtatDuGreffe.Judiciaire };

    private bool Disponible(ActionDossier a, Dossier d)
    {
        // Un ecran : seulement dans la fenetre principale -- celle d'un onglet SORTI n'a
        // ni barre d'onglets ni accueil ou l'ouvrir --, et dans le perimetre du login.
        if (a.Ecran is { } ecran) return EcranPourLeDossier(ecran);
        return a.Code switch
        {
            // Une affaire purement judiciaire n'a pas de Kbis ; un login sans le RCS ne le voit pas.
            ActionsDossier.Kbis or ActionsDossier.ImprimerKbis => KbisVisible() is not null,
            ActionsDossier.CopierSiren => d.Siren.Length > 0,
            _ => true
        };
    }

    /// <summary>Un ecran peut s'ouvrir « pour ce dossier » : dans la fenetre principale et dans
    /// le perimetre du login. La barre et la colonne de suivi (PlanTravailSuivi.cs) lisent cette regle.</summary>
    private bool EcranPourLeDossier(string ecran) => !ModeFenetreVue && PerimetreProfil.Visible(ecran, Domaines);

    /// <summary>Le Kbis a jour, s'il est dans l'arbre que ce login a le droit de voir.</summary>
    private NoeudGed? KbisVisible()
        => ArbreVisible().FirstOrDefault(n => n.EstPiece && EstKbisAJour(n));

    /// <summary>La barre : un groupe par verbe, dans l'ordre du catalogue ; un verbe sans
    /// action disponible n'apparait pas. Chaque verbe nomme l'action qu'il garde en bouton
    /// quand la barre le replie (ActionsDossier.Principale).</summary>
    private VerbeActionsVue[] VueActions(Dossier d)
    {
        var disponibles = ActionsDisponibles(d).ToList();
        return ActionsDossier.Verbes
            .Select(verbe => disponibles.Where(a => a.Verbe == verbe).ToList())
            .Where(actions => actions.Count > 0)
            .Select(actions => new VerbeActionsVue(actions[0].Verbe, actions
                .Select(a => new ActionDossierVue(a.Code, a.Libelle, a.Touche?.ToString(), a.Detail,
                                                  !a.EstLocale, TexteACopier(a, d), RefusDe(a, d)))
                .ToArray(), ActionsDossier.Principale(actions)?.Code))
            .ToArray();
    }

    /// <summary>Le texte qu'une action de copie met dans le presse-papiers ; nul pour les autres.</summary>
    private static string? TexteACopier(ActionDossier a, Dossier d) => a.Code switch
    {
        ActionsDossier.CopierNumero => d.Numero,
        ActionsDossier.CopierSiren => d.Siren,
        _ => null
    };

    /// <summary>Le geste « actionDossier » : joue l'action de ce code sur l'affaire ouverte.</summary>
    private void AgirSurDossier(string code)
    {
        // Jouee depuis la palette Ctrl K (« Sur ce dossier », lot 5) : elle se ferme, comme
        // apres « paletteAller », pour laisser voir ce que l'action ouvre.
        PaletteOuverte = false;
        ToutesActionsDe = null;
        // L'affaire a ete fermee entre le clic et son traitement : il n'y a plus rien ou agir.
        if (DossierOuvert is not { } d) return;
        var action = ActionsDisponibles(d).FirstOrDefault(a => a.Code == code)
            ?? throw new InvalidOperationException($"Action « {code} » indisponible sur l'affaire {d.Numero}.");
        switch (action.Code)
        {
            case ActionsDossier.Kbis:
                AfficherKbis();
                break;
            case ActionsDossier.ImprimerKbis:
                AfficherKbis();
                OuvrirImpression();
                break;
            case ActionsDossier.ImprimerArborescence:
                OuvrirImpression();
                ImpressionDe = $"Arborescence du dossier {d.Numero}";
                break;
            case ActionsDossier.EnvoyerDossier:
                // Le dossier ENTIER, comme « Envoyer par mail » d'un dossier du classeur (PiecesDe) :
                // toutes les pieces que ce login peut voir, pas celles que le mode tache montre
                // (004151 annoncait « 2 pieces », parcours du lot 6).
                OuvrirEnvoiMail($"Dossier entier {d.Numero} ({NombreDePieces(PiecesDe(Arbre).Count)})", "Dossier entier");
                break;
            case ActionsDossier.CopierNumero or ActionsDossier.CopierSiren:
                // Le presse-papiers est celui de la page : elle copie sans remonter le geste.
                throw new InvalidOperationException($"L'action « {code} » se joue dans la page, pas dans la session.");
            case ActionsDossier.EtiquettesInstance:
                // Disponible, donc une instance du greffe (ActionsDisponibles) : sa planche, produite par le serveur.
                if (Reel(d.Numero) is { Judiciaire: { } instance } reelInstance) EditerEtiquettesDesParties(reelInstance, instance.Id);
                break;
            case var courrier when courrier.StartsWith(ActionsDossier.PrefixeCourrier, StringComparison.Ordinal):
                // Disponible, donc un modele propose pour l'affaire (ActionsDisponibles) : ecrit par le serveur pour un dossier du greffe,
                // redige ici pour une affaire de la demonstration.
                var modele = courrier[ActionsDossier.PrefixeCourrier.Length..];
                if (Reel(d.Numero) is { } reel) EcrireCourrierDuGreffe(reel, modele);
                else ProduireCourrier(d, CourriersDivers.DeCode(modele)!);
                break;
            default:
                if (RefuserEcran(action.Ecran!)) break;
                var proc = Groupes.SelectMany(g => g.Procs).FirstOrDefault(p => p.Code == action.Ecran)
                    ?? throw new InvalidOperationException($"L'écran {action.Ecran} de l'action « {code} » n'est pas au catalogue.");
                OuvrirProcDepuisAffaire(proc);
                break;
        }
    }

    /// <summary>« Kbis a jour » : la piece choisie dans l'arbre (sa branche depliee, comme
    /// depuis l'historique) et montree dans la colonne du document.</summary>
    private void AfficherKbis()
    {
        if (KbisVisible() is not { } kbis) return;
        OuvrirDepuisHistorique(kbis);
        // En mode tache, l'arbre replie sur la recette ne la liste pas : le document
        // s'ouvre quand meme -- le droit de le voir est deja verifie (KbisVisible).
        if (!GuideVisible || !ReferenceEquals(ApercuNoeud, kbis)) OuvrirApercu(kbis);
        // Il a son onglet dans le ruban, sans l'ouvrir : les boutons du dossier restent sous la souris.
        RetenirNoeud(kbis, montrer: false);
    }

    /// <summary>
    /// Une affaire de la DEMONSTRATION : redige son courrier divers, rempli avec elle (n°,
    /// denomination, adresse de sa fiche sommaire), adresse au destinataire que le modele
    /// demande, sous l'en-tete du greffe de sa saisie (la regle du Kbis, Pont/ApercuKbis.cs),
    /// et le montre dans la colonne du document. L'etape de saisie et la piece choisie dans le
    /// classeur ne bougent pas. Un dossier du greffe n'y passe jamais : EcrireCourrierDuGreffe.
    /// </summary>
    private void ProduireCourrier(Dossier d, ModeleCourrier modele)
    {
        var sommaire = SommaireDu(d);
        var texte = CourriersDivers.Rediger(modele,
            new AffaireCourrier(d.Numero, sommaire.Designation, sommaire.Adresse),
            DestinataireDu(modele, sommaire),
            Greffes.Trouver(LireSaisie("SIEGE", "ETBLS_CODE_GREFFE")), DateTime.Today);
        // La nature « Courrier » du bouton Nouveau : son dessin et son extension.
        CourrierRedige = AccesGed.NouveauSelonNature("courrier", DateTime.Today.ToString("dd/MM/yyyy")) with
        {
            Libelle = CourriersDivers.Titre(modele, d.Numero),
            Origine = CourriersDivers.Origine,
            Apercu = texte,
            Pages = DocumentPartage.PagesDuTexte(texte)
        };
        ApercuNoeud = CourrierRedige;
        ApercuMessage = "";
        ApercuPage = 1;
        ImpressionOuverte = false;
        GuideVisible = true;
    }

    // ================= Les courriers d'un dossier du greffe (TRA-013, lot 23 du plan-78e3a1ea) =================

    /// <summary>Les courriers proposes pour un dossier du greffe, lus sur le serveur avec le dossier, par greffe et numero : l'entite et
    /// l'identifiant que l'ecriture attend, et les modeles. Absent : pas lus (une inscription n'en a pas ; un serveur muet n'en propose aucun).</summary>
    private readonly Dictionary<string, CourriersProposes> CourriersLus = new(StringComparer.Ordinal);

    /// <summary>Le dernier courrier parti vers le serveur depuis la barre : un banc l'attend avant de relire la vue.</summary>
    public Task EcritureDuCourrier { get; private set; } = Task.CompletedTask;

    /// <summary>Les courriers ecrits pendant la session : chacun a sa cle de document (« courrier-3 »), comme une piece du greffe.</summary>
    private int CourriersEcrits;

    /// <summary>L'entite des courriers d'une affaire judiciaire (CourriersDuDossier) ; null pour une inscription, dont la V3 n'ecrit aucun.</summary>
    private static string? EntiteDesCourriers(AffaireJudiciaireLue a) => a.Nature switch
    {
        NaturesAffaire.ProcedureCollective => RoutesCourriers.EntiteProcedureCollective,
        NaturesAffaire.Instance => RoutesCourriers.EntiteInstance,
        _ => null,
    };

    /// <summary>Lit les courriers que le serveur propose pour ce dossier, puis les pose sur le fil de la page : la barre les montre. Une instance :
    /// le droit de ses etiquettes avec eux (lot 37).</summary>
    private async Task LireCourriersAsync(ClientServeur serveur, string greffe, string numero, string entite, int id)
    {
        var droit = entite == RoutesCourriers.EntiteInstance ? LireDroitEtiquettesAsync(serveur, greffe, numero) : Task.CompletedTask;
        var lu = await LectureEcransMain.LireAsync(serveur, greffe, "les courriers de ce dossier",
            (s, g) => s.LireAsync<CourriersProposes>(RoutesCourriers.ModelesPour(g, entite, id.ToString(CultureInfo.InvariantCulture))));
        Planifier(() =>
        {
            if (lu is { DuServeur: true, Valeur: { } proposes }) CourriersLus[greffe + "|" + numero] = proposes;
            else CourriersLus.Remove(greffe + "|" + numero);
        });
        await droit;
    }

    private static readonly DocumentPiece CourrierEnEcriture = new("lecture", "Écriture du courrier…", "Le serveur du greffe le produit en PDF.");

    /// <summary>
    /// ECRIT le courrier <paramref name="code"/> d'un dossier du greffe par le serveur : la colonne du document l'ouvre tout de suite (« Écriture
    /// du courrier… »), puis montre son PDF, ou le refus du serveur. Un courrier que la V3 produit et qui a un destinataire passe d'abord par la
    /// fenetre « Écrire » (lot 24, OuvrirSaisieCourrier) : son destinataire, son canal et, par courriel, son adresse et son modele. Un document
    /// interne s'ecrit au clic ; le courrier vide y choisit ce qu'il porte (lot 39 du plan-9ec7f16d) ; un modele que la V3 ne produit pas aussi, et le serveur dit pourquoi.
    /// </summary>
    private void EcrireCourrierDuGreffe(DossierDuGreffe reel, string code)
    {
        // Un second clic pendant l'ecriture (double clic) n'ecrit pas une seconde edition.
        if (!EcritureDuCourrier.IsCompleted) return;
        if (Base() is not (var serveur, var greffe) || greffe != reel.Greffe
            || CourriersLus.GetValueOrDefault(reel.Greffe + "|" + reel.Affaire.Numero) is not { } proposes
            || proposes.Modeles.FirstOrDefault(m => m.Code == code) is not { } modele) return;
        if ((modele.AvecDestinataire || EstVide(modele)) && modele.NonProduit is null)
        {
            OuvrirSaisieCourrier(reel, proposes, modele);
            return;
        }
        LancerEcritureCourrier(serveur, greffe, reel, modele, new DemandeCourrier(proposes.Entite, proposes.IdSource, modele.Code,
            modele.AvecDestinataire ? reel.Lu?.Designation : null, modele.AvecDestinataire ? reel.Lu?.Identite.Adresse : null));
    }

    // ================= La fenetre « Écrire » d'un courrier (lot 24 du plan-78e3a1ea, 21/12/2026) =================

    /// <summary>
    /// Le courrier en saisie avant d'etre ecrit, comme les etapes Destinataire et Envoi de PROC_COURRIER puis le tableau d'edition lot 2 de RIG v2 :
    /// le destinataire (un dossier RCS : la societe a l'adresse de sa page, modifiable ; une instance : a choisir, RIG v2 le fait choisir), le texte
    /// d'un courrier libre, le canal (courrier ou courriel) et, par courriel, l'adresse et le modele de courriel du greffe. Ce que l'agent y change est
    /// garde (Pont/PlanTravailSaisies.cs) : fermee, refusee par le serveur, ou le programme rouvert, un clic sur le meme courrier du meme dossier la
    /// rouvre remplie. Ce qu'il n'a pas touche se relit dans le dossier.
    /// </summary>
    private sealed class SaisieCourrier(DossierDuGreffe reel, CourriersProposes proposes, ModeleCourrierLu modele, int numero)
    {
        public DossierDuGreffe Reel { get; } = reel;
        public CourriersProposes Proposes { get; } = proposes;
        public ModeleCourrierLu Modele { get; } = modele;
        public int Numero { get; } = numero;
        public string Contexte => $"{Reel.Affaire.Numero}|{Modele.Code}";
        /// <summary>Les champs que l'agent a changes, par nom.</summary>
        public Dictionary<string, string> Champs { get; set; } = [];
        public string? Reprise { get; set; }

        public string this[string champ]
        {
            get => Champs.GetValueOrDefault(champ) ?? Depart(champ);
            set { if (value == Depart(champ)) Champs.Remove(champ); else Champs[champ] = value; }
        }

        // Un dossier RCS : la societe a l'adresse de sa page (l'etablissement referent, lot 18) ; une affaire judiciaire n'en porte pas.
        private string Depart(string champ) => champ switch
        {
            "destinataire" => Reel.Lu?.Designation ?? "",
            "adresse" => Reel.Lu?.Identite.Adresse ?? "",
            "canal" => RoutesCourriers.CanalCourrier,
            _ => "",
        };
    }

    /// <param name="Parti">Envoye au serveur, dont la reponse n'est pas (encore) la : l'agent verifie avant de l'ecrire une seconde fois.</param>
    private sealed record CourrierGarde(Dictionary<string, string> Champs, bool Parti);

    /// <summary>La fenetre « Écrire » ouverte ; null, fermee.</summary>
    private SaisieCourrier? CourrierEnSaisie;
    private int SaisiesDeCourrier;

    private void OuvrirSaisieCourrier(DossierDuGreffe reel, CourriersProposes proposes, ModeleCourrierLu modele)
    {
        var s = CourrierEnSaisie = new SaisieCourrier(reel, proposes, modele, ++SaisiesDeCourrier);
        if (SaisieTenue.Reprendre<CourrierGarde>(SaisieTenue.Courrier, s.Contexte) is not var (garde, le)) return;
        if (garde is null) { s.Reprise = SaisieTenue.Illisible(le); return; }
        s.Champs = garde.Champs;
        // Un modele de courriel retire depuis par le greffe est a choisir de nouveau.
        if (proposes.ModelesCourriel?.Any(m => m.Type == s["modeleCourriel"]) != true) s.Champs.Remove("modeleCourriel");
        s.Reprise = garde.Parti
            ? $"Ce courrier est parti à l’écriture {SaisieTenue.Du(le)}, sans réponse reçue : vérifiez les pièces du dossier avant de l’écrire de nouveau."
            : $"Votre saisie {SaisieTenue.Du(le)} est revenue, le courrier n’est pas écrit.";
    }

    private static void GarderCourrier(SaisieCourrier s, bool parti = false)
        => SaisieTenue.Garder(SaisieTenue.Courrier, s.Contexte, parti || s.Champs.Count > 0 ? new CourrierGarde(s.Champs, parti) : null, toutDeSuite: parti);

    /// <summary>« Repartir à vide » : la meme fenetre, telle qu'au premier clic.</summary>
    private void RepartirCourrier()
    {
        if (CourrierEnSaisie is not { } s) return;
        SaisieTenue.Garder<CourrierGarde>(SaisieTenue.Courrier, s.Contexte, null);
        OuvrirSaisieCourrier(s.Reel, s.Proposes, s.Modele);
    }

    private static bool EstVide(ModeleCourrierLu modele) => modele.Code == RoutesCourriers.CodeCourrierVide;

    /// <summary>Les elements du courrier vide que l'agent a decoches (champ « sans », separes par « , »).</summary>
    private static string[] Retires(SaisieCourrier s) => s["sans"].Split(',', StringSplitOptions.RemoveEmptyEntries);

    /// <summary>Une case du courrier vide change.</summary>
    private void CocherElementCourrier(string code)
    {
        if (CourrierEnSaisie is not { } s || !RoutesCourriers.ElementsCourrierVide.Any(e => e.Code == code)) return;
        var retires = Retires(s);
        ChangerSaisieCourrier("sans", string.Join(',', RoutesCourriers.ElementsCourrierVide.Select(e => e.Code).Where(c => retires.Contains(c) != (c == code))));
    }

    /// <summary>Les autres courriers du dossier que l'agent peut cocher avec celui-ci (les cases de PROC_COURRIER) : ceux que la V3 produit, sans texte a saisir ni document interne.</summary>
    private static IEnumerable<ModeleCourrierLu> CourriersAussi(SaisieCourrier s)
        => s.Proposes.Modeles.Where(m => m.Code != s.Modele.Code && m.NonProduit is null && !m.Libre && (m.AvecDestinataire || EstVide(m)));

    private static string[] Coches(SaisieCourrier s)
    {
        var coches = s["avec"].Split('|', StringSplitOptions.RemoveEmptyEntries);
        return [.. CourriersAussi(s).Select(m => m.Code).Where(coches.Contains)];
    }

    /// <summary>La case d'un autre courrier change.</summary>
    private void CocherCourrierAussi(string code)
    {
        if (CourrierEnSaisie is not { } s || !CourriersAussi(s).Any(m => m.Code == code)) return;
        var coches = Coches(s);
        ChangerSaisieCourrier("avec", string.Join('|', CourriersAussi(s).Select(m => m.Code).Where(c => coches.Contains(c) != (c == code))));
    }

    private static readonly string[] Canaux = [RoutesCourriers.CanalCourriel, RoutesCourriers.CanalLrar, RoutesCourriers.CanalLr, RoutesCourriers.CanalLrarAmitel];

    /// <summary>Le courrier vide seul et sans recommande : ni destinataire ni courriel a saisir.</summary>
    private static bool VideSeul(SaisieCourrier s) => EstVide(s.Modele) && Coches(s).Length == 0 && s["canal"] == RoutesCourriers.CanalCourrier;

    /// <summary>Un champ de la fenetre « Écrire » change (gestes « courrier… » de la page).</summary>
    private void ChangerSaisieCourrier(string champ, string valeur)
    {
        if (CourrierEnSaisie is not { } s) return;
        s[champ] = champ == "canal" && !Canaux.Contains(valeur) ? RoutesCourriers.CanalCourrier : valeur;
        GarderCourrier(s);
    }

    /// <summary>« Écrire » : la saisie part au serveur, qui la controle (destinataire, adresse, regles du courriel de RIG v2) ; la fenetre se ferme,
    /// la colonne du document montre le PDF ou le refus.</summary>
    private void ValiderSaisieCourrier()
    {
        if (!EcritureDuCourrier.IsCompleted || CourrierEnSaisie is not { } s
            || Base() is not (var serveur, var greffe) || greffe != s.Reel.Greffe) return;
        CourrierEnSaisie = null;
        GarderCourrier(s, parti: true);
        if (VideSeul(s))
        {
            LancerEcritureCourrier(serveur, greffe, s.Reel, s.Modele, new DemandeCourrier(s.Proposes.Entite, s.Proposes.IdSource, s.Modele.Code) { Sans = Retires(s) }, s);
            return;
        }
        var courriel = s["canal"] == RoutesCourriers.CanalCourriel;
        LancerEcritureCourrier(serveur, greffe, s.Reel, s.Modele, new DemandeCourrier(s.Proposes.Entite, s.Proposes.IdSource, s.Modele.Code,
            s["destinataire"], s["adresse"], s.Modele.Libre ? s["texte"] : null, s["canal"], courriel ? s["courriel"] : null, courriel ? s["modeleCourriel"] : null)
        {
            Avec = Coches(s) is { Length: > 0 } autres ? autres : null,
            Sans = PorteLeVide(s) ? Retires(s) : null,
        }, s);
    }

    /// <summary>Le courrier vide est ecrit : lui-meme, ou coche avec un autre.</summary>
    private static bool PorteLeVide(SaisieCourrier s) => EstVide(s.Modele) || Coches(s).Contains(RoutesCourriers.CodeCourrierVide);

    /// <summary>La fenetre « Écrire » ouverte, pour la page ; null sinon.</summary>
    private EcritureCourrierVue? VueEcritureCourrier()
        => CourrierEnSaisie is { } s
            ? new EcritureCourrierVue(s.Numero, s.Modele.Libelle, s.Proposes.Dossier, s.Modele.Libre, s["destinataire"], s["adresse"], s["texte"], s["canal"],
                                      s["courriel"], s["modeleCourriel"], s.Proposes.ModelesCourriel ?? [])
            {
                Reprise = s.Reprise,
                Elements = !PorteLeVide(s) ? null : [.. RoutesCourriers.ElementsCourrierVide.Select(e => new ElementCourrierVue(e.Code, e.Libelle, !Retires(s).Contains(e.Code)))],
                Aussi = [.. CourriersAussi(s).Select(m => new ElementCourrierVue(m.Code, m.Libelle, Coches(s).Contains(m.Code)))],
                SansDestinataire = VideSeul(s),
                EnvoiAmitel = s.Proposes.EnvoiAmitel,
            }
            : null;

    /// <summary>Le courrier part au serveur : la colonne du document l'ouvre (« Écriture du courrier… »), puis montre son PDF ou le refus. Un courrier créé dans
    /// l'application (« Modèles de courriers ») est un document Word, qui s'ouvre dans son logiciel.</summary>
    /// <param name="saisie">La fenetre « Écrire » dont il vient ; null pour un document interne, ecrit au clic.</param>
    private void LancerEcritureCourrier(ClientServeur serveur, string greffe, DossierDuGreffe reel, ModeleCourrierLu modele, DemandeCourrier demande,
                                        SaisieCourrier? saisie = null)
    {
        var cle = $"courrier-{++CourriersEcrits}";
        // Le courrier vide, coche avec un autre, est le premier document de la demande.
        var extension = modele.Neuf || EstVide(modele) || demande.Avec?.Contains(RoutesCourriers.CodeCourrierVide) == true ? "doc" : "pdf";
        CourrierRedige = AccesGed.NouveauSelonNature("courrier", Jour(DateTime.Today)) with
        {
            Libelle = $"{modele.Libelle} - {reel.Affaire.Numero}", Origine = CourriersDivers.Origine, Extension = extension.ToUpperInvariant(), Pages = 0, Cle = cle,
        };
        FichiersDemandes[greffe + "|" + cle] = new(CourrierEnEcriture);
        ApercuNoeud = CourrierRedige;
        ApercuMessage = "";
        ApercuPage = 1;
        ImpressionOuverte = false;
        GuideVisible = true;
        // Les pieces du dossier sont relues apres le courrier ecrit, qui rejoint son « Historique des pièces » : sa demande COURRIER le rattache a un dossier RCS
        // (lot 24, LecturePiecesDossier.RequeteEditions), a une instance ou a une procedure collective (conv-3072, LectureDossierJudiciaire.RequeteEditions).
        var numero = reel.Affaire.Numero;
        Func<Task>? relire = reel.Etat switch
        {
            EtatDuGreffe.Lu => () => LirePiecesAsync(serveur, greffe, numero),
            EtatDuGreffe.Judiciaire => () => RelireAffaireAsync(serveur, greffe, numero),
            _ => null,
        };
        EcritureDuCourrier = EcrireCourrierAsync(serveur, greffe, cle, extension, demande, relire, saisie);
    }

    private async Task EcrireCourrierAsync(ClientServeur serveur, string greffe, string cle, string extension, DemandeCourrier demande, Func<Task>? relire, SaisieCourrier? saisie)
    {
        var envoi = await EnvoyerAuGreffeAsync(serveur, greffe, "l'écriture du courrier", RoutesCourriers.EcrirePour(greffe), demande);
        var resultat = envoi.Valeur ?? new ResultatGeste(false, envoi.Message ?? "Le serveur du greffe n'a pas répondu.");
        // Ecrit, sa saisie est finie ; refuse, elle reste a corriger. Une panne ne dit pas si le serveur l'a ecrit : elle reste « partie ».
        if (saisie is not null && envoi.Mode != "erreur")
        {
            if (resultat.Fait) SaisieTenue.Garder<CourrierGarde>(SaisieTenue.Courrier, saisie.Contexte, null, toutDeSuite: true);
            else GarderCourrier(saisie);
        }
        Planifier(() => PoserCourrierEcrit(greffe, cle, extension, resultat));
        if (resultat.Fait && relire is not null) await relire();
    }

    /// <summary>Un geste du dossier envoye au serveur : son resultat, ou son refus.</summary>
    private static Task<LectureEcranMain<ResultatGeste>> EnvoyerAuGreffeAsync<T>(ClientServeur serveur, string greffe, string quoi, string route, T demande)
        => LectureEcransMain.LireAsync(serveur, greffe, quoi, async (s, _) =>
        {
            try
            {
                return await s.EnvoyerAsync<T, ResultatGeste>(route, demande);
            }
            // Les refus de RIG v2 (422 : modele non produit, destinataire manquant...) et ceux d'un dossier ou d'une entite (404, 400) ; un droit
            // manquant (403) est dit par LireAsync, avec le motif du serveur.
            catch (ErreurServeur e) when (e.CodeHttp == 422 && RefusDuServeur(e.Corps) is { } refus) { return refus; }
            catch (ErreurServeur e) when (e.CodeHttp is 400 or 404 && LectureEcransMain.MotifDuRefus(e) is { } motif) { return new ResultatGeste(false, motif); }
        });

    /// <summary>La reponse du serveur arrive : le courrier ecrit devient le document produit de son edition (lu comme une piece du greffe), ou dit
    /// qu'il n'est pas ecrit. L'agent a pu ouvrir une autre piece entre-temps : elle reste affichee.</summary>
    private void PoserCourrierEcrit(string greffe, string cle, string extension, ResultatGeste resultat)
    {
        var ouvert = ApercuNoeud is { } n && n.Cle == cle && ReferenceEquals(n, CourrierRedige) ? n : null;
        if (resultat is { Fait: true, Editions: [{ IdEdition: > 0 } edition, ..] })
        {
            FichiersDemandes.Remove(greffe + "|" + cle);
            DocumentsDesPieces[greffe + "|" + cle] = new DocumentLu(EtatDocument.Base, extension, Edition: edition.IdEdition);
            if (ouvert is null) return;
            ApercuMessage = resultat.Message;
            LireLeDocument(ouvert);
            return;
        }
        FichiersDemandes[greffe + "|" + cle] = new(new DocumentPiece("absent", "Courrier non écrit", "Rien n'a été écrit dans la base du greffe."));
        if (ouvert is not null) ApercuMessage = resultat.Message;
    }

    // ================= Les etiquettes des parties d'une instance (TRA-014, lot 37 du plan-78e3a1ea, 22/12/2026) =================

    /// <summary>Les instances du greffe dont l'agent n'a pas les etiquettes (fonction JREG de RIG v2), par greffe et numero : le motif du refus,
    /// celui que la route des etiquettes rend (403). Lu avec les courriers de l'instance (RoutesDroits.Verifier), puis remplace par le motif d'un
    /// clic refuse. Absent : permis, ou pas encore verifie (le clic le dira).</summary>
    private readonly Dictionary<string, string> EtiquettesRefusees = new(StringComparer.Ordinal);

    /// <summary>La derniere planche partie vers le serveur depuis la barre : un banc l'attend avant de relire la vue.</summary>
    public Task EditionDesEtiquettes { get; private set; } = Task.CompletedTask;

    /// <summary>Les planches editees pendant la session : chacune a sa cle de document (« etiquettes-2 »), comme un courrier ecrit.</summary>
    private int PlanchesEditees;

    private static readonly DocumentPiece PlancheEnEdition = new("lecture", "Édition des étiquettes…", "Le serveur du greffe produit la planche en PDF.");

    /// <summary>Le refus d'une action de la barre pour l'agent (ActionDossierVue.Refus) : un ecran qu'il n'a pas le droit d'ouvrir (TRA-019), ou les
    /// etiquettes d'une instance ; null sinon.</summary>
    private string? RefusDe(ActionDossier a, Dossier d)
        => a.Ecran is { } ecran ? EcransInterdits().Contains(ecran) ? DroitsDuMenu.Refus(ecran) : null
            : a.Code == ActionsDossier.EtiquettesInstance && Reel(d.Numero) is { } reel
                ? EtiquettesRefusees.GetValueOrDefault(reel.Greffe + "|" + d.Numero) : null;

    /// <summary>Le droit de l'agent aux etiquettes de l'instance : le serveur dit s'il a la fonction JREG ; sans elle, le bouton se grise avec le
    /// refus de RIG v2 que la route rendrait (« Vous n'êtes pas autorisé à exécuter le processus 'JREG'. », DroitsDuMenu.Refus). Un serveur muet
    /// ne grise rien.</summary>
    private async Task LireDroitEtiquettesAsync(ClientServeur serveur, string greffe, string numero)
    {
        const string fonction = RoutesCourriers.FonctionEtiquettesInstances;
        var lu = await LectureEcransMain.LireAsync(serveur, greffe, "votre droit aux étiquettes",
            (s, g) => s.LireAsync<VerificationDroit>(RoutesDroits.Pour(RoutesDroits.Verifier, g) + "?fonction=" + Uri.EscapeDataString(fonction)));
        Planifier(() =>
        {
            if (lu is { DuServeur: true, Valeur.Autorise: false }) EtiquettesRefusees[greffe + "|" + numero] = DroitsDuMenu.Refus(fonction);
            else if (lu.DuServeur) EtiquettesRefusees.Remove(greffe + "|" + numero);
        });
    }

    /// <summary>
    /// EDITE la planche d'etiquettes des parties de l'instance <paramref name="idInstance"/> par le serveur : la colonne du document l'ouvre tout
    /// de suite (« Édition des étiquettes… »), puis montre son PDF, ou le refus du serveur (droit, « Aucun élément trouvé »). Rien n'est ecrit : la
    /// planche est une lecture, comme l'etat Crystal que RIG v2 montre a l'ecran. Le bouton grise (refus deja connu : sa lettre, la palette, ou
    /// le clic qui remonte, comme le dock de l'accueil) ne demande rien au serveur : la colonne du document dit le refus.
    /// </summary>
    private void EditerEtiquettesDesParties(DossierDuGreffe reel, int idInstance)
    {
        // Un second clic pendant l'edition (double clic) ne demande pas une seconde planche.
        if (!EditionDesEtiquettes.IsCompleted || Base() is not (var serveur, var greffe) || greffe != reel.Greffe) return;
        var refus = EtiquettesRefusees.GetValueOrDefault(greffe + "|" + reel.Affaire.Numero);
        var cle = $"etiquettes-{++PlanchesEditees}";
        CourrierRedige = AccesGed.NouveauSelonNature("courrier", Jour(DateTime.Today)) with
        {
            Libelle = $"Étiquettes des parties - {reel.Affaire.Numero}", Origine = "Étiquettes du greffe", Extension = "PDF", Pages = 0, Cle = cle,
        };
        FichiersDemandes[greffe + "|" + cle] = new(refus is null ? PlancheEnEdition : new DocumentPiece("absent", "Étiquettes non éditées", refus));
        ApercuNoeud = CourrierRedige;
        ApercuMessage = refus ?? "";
        ApercuPage = 1;
        ImpressionOuverte = false;
        GuideVisible = true;
        if (refus is null) EditionDesEtiquettes = EditerEtiquettesAsync(serveur, greffe, cle, reel.Affaire.Numero, idInstance);
    }

    private async Task EditerEtiquettesAsync(ClientServeur serveur, string greffe, string cle, string numero, int idInstance)
    {
        var lue = await EcranEtiquettes.PlancheAsync(serveur, greffe, new DemandeEtiquettes(RoutesCourriers.NatureInstances, [idInstance]));
        var fichier = lue.Planche is { } p ? await PoserLeFichierAsync(p.Pdf, "application/pdf")
            : new FichierDemande(new DocumentPiece("absent", "Étiquettes non éditées", lue.Message ?? "Le serveur du greffe n'a pas rendu la planche."));
        Planifier(() => PoserPlanche(greffe, cle, numero, lue, fichier));
    }

    /// <summary>La planche arrive : la colonne du document la montre (ou le refus) ; un refus de droit grise le bouton avec le motif du serveur.
    /// L'agent a pu ouvrir une autre piece entre-temps : elle reste affichee.</summary>
    private void PoserPlanche(string greffe, string cle, string numero, PlancheLue lue, FichierDemande fichier)
    {
        FichiersDemandes[greffe + "|" + cle] = fichier;
        if (lue.Mode == EcranEtiquettes.Refuse && lue.Message is { } motif) EtiquettesRefusees[greffe + "|" + numero] = motif;
        if (ApercuNoeud is not { } n || n.Cle != cle || !ReferenceEquals(n, CourrierRedige)) return;
        ApercuMessage = lue.Planche is { } planche
            ? $"{EcranEtiquettes.Nombre(planche.Etiquettes)} sur {planche.Pages} page(s) pour l'instance {numero} ; rien n'est écrit dans la base du greffe."
            : lue.Message ?? "";
    }

    /// <summary>Le destinataire qu'un modele demande : la partie (la fiche sommaire de
    /// l'affaire), ou le mandataire judiciaire du tableau des editions de l'affaire
    /// (ArbreDemo.Editions) ; null si le modele n'en demande pas ou si le dossier ne le connait pas.</summary>
    private AdresseCourrier? DestinataireDu(ModeleCourrier modele, Sommaire sommaire) => modele.Destinataire switch
    {
        DestinataireCourrier.Partie => new AdresseCourrier(sommaire.Designation, sommaire.Adresse),
        DestinataireCourrier.Mandataire => Editions
            .Select(l => l.Detail)
            .FirstOrDefault(x => x is not null && x.AdressePostale.StartsWith("Mandataire judiciaire", StringComparison.Ordinal))
            is { } m ? new AdresseCourrier(m.Designation, m.AdressePostale) : null,
        _ => null
    };

    /// <summary>Le contexte de l'affaire d'ou un ecran a ete ouvert, pour cet ecran.</summary>
    private ContexteDossierVue? ContexteDeLEcran(string code)
    {
        if (!AffaireDesEcrans.TryGetValue(code, out var d)) return null;
        var nom = SommaireDu(d).Designation;
        var nature = NatureDuDossier(d);
        return new ContexteDossierVue(d.Numero, d.Siren, d.Objet, d.Type, nom.Length > 0 ? nom : d.Objet)
        {
            // Ouvert par une entree a groupe, il l'est sur ce groupe (PlanTravailToutesActions.cs).
            Vise = !GroupesDesEcrans.ContainsKey(code) && EcranSurDossier.Vise(code, nature), Champ = EcranSurDossier.Champ(code, nature),
            Sortie = ModeFenetreVue,
        };
    }

    /// <summary>La puce « ← Dossier » de l'ecran montre : retour a son affaire.</summary>
    private void RetournerAuDossierDeLEcran()
    {
        if (ProcOuverte is { } p && AffaireDesEcrans.TryGetValue(p.Code, out var d))
            RevenirAuDossier(d, rouvrir: true);
    }

    /// <summary>
    /// Ramene a l'affaire d'un ecran : son onglet, retrouve tel qu'on l'a laisse. S'il a ete
    /// ferme entre-temps, la puce la rouvre (<paramref name="rouvrir"/>) ; la fermeture de
    /// l'ecran, elle, ne rouvre pas une affaire qu'on a fermee. Rend faux si rien n'est fait.
    /// </summary>
    private bool RevenirAuDossier(Dossier d, bool rouvrir)
    {
        var onglet = Onglets.Onglets.FirstOrDefault(o => o.Code == CodeOngletAffaire(d.Numero));
        if (onglet is null)
        {
            if (!rouvrir) return false;
            OuvrirParNumero(d.Numero);
            return true;
        }
        // Sortie dans sa fenetre : celle-ci passe devant, la principale montre l'onglet voisin.
        if (onglet.Detache) SuivreOngletActif();
        ActiverOnglet(onglet);
        return true;
    }
}
