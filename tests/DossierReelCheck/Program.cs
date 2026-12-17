using System.IO;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using RigV3.Contrats.EcransMain;
using RigV3.Contrats.Socle;
using RigV3Desktop;
using RigV3Desktop.Pont;

// LA PAGE D'UN DOSSIER DU GREFFE NE MONTRE RIEN DE LA DÉMONSTRATION (plan-000b8029, lot 3, 17/12/2026).
//
// Le banc ouvre un dossier comme l'accueil le fait (« ouvrirNumero ») contre un faux serveur qui rend ce que la route
// /ecrans-main/{greffe}/dossiers/{numero} rend pour les dossiers témoins de la copie de RIG_DEV, puis relit TOUTE la page rendue :
// aucun de ses textes ne peut être un texte de la démonstration (arbre, pièces, éditions, sociétés, agents, fiches du jeu), hors la
// liste nommée des mots du cadre (MotsDuCadre). Et les cas qui ramenaient la démonstration : numéro inconnu, affaire judiciaire, panne,
// numéro qui est aussi celui d'une affaire de démonstration, onglet rouvert au démarrage, réponse tardive.
// La lecture elle-même (SQL) : tests/EcransMainBaseCheck/Dossier.cs. Ses pièces : Pieces.cs.

internal static partial class Programme
{
    private static readonly List<string> Echecs = [];
    private const string Greffe = "3801";

    private static void Exiger(bool ok, string quoi)
    {
        Console.WriteLine((ok ? "OK   " : "ECHEC") + " : " + quoi);
        if (!ok) Echecs.Add(quoi);
    }

    private static JsonElement Valeur(object? v) => JsonSerializer.SerializeToElement(v);

    private static int Main()
    {
        // Bac à sable : JAMAIS l'état réel de l'utilisateur.
        var avant = Environment.GetEnvironmentVariable("RIGV3_ETAT");
        var etat = Path.Combine(Path.GetTempPath(), "rigv3-dossierreel-" + Guid.NewGuid().ToString("N") + ".json");
        Environment.SetEnvironmentVariable("RIGV3_ETAT", etat);
        try { Jouer(); }
        finally
        {
            Environment.SetEnvironmentVariable("RIGV3_ETAT", avant);
            try { File.Delete(etat); } catch (IOException) { }
        }
        Console.WriteLine();
        Console.WriteLine(Echecs.Count == 0 ? "DossierReelCheck : tout est vert." : $"DossierReelCheck : {Echecs.Count} echec(s).");
        return Echecs.Count == 0 ? 0 : 1;
    }

    private static void Jouer()
    {
        AffairesOuvertes.Relire();
        AffairesOuvertes.Oublier();
        var serveur = new FauxServeur();
        var client = new ClientServeur(new Uri("http://faux-serveur/"), serveur);
        SessionPlanTravail Session(ClientServeur? c, string? greffe = Greffe)
        {
            var s = new SessionPlanTravail(null, null) { BaseDuGreffe = () => (c, greffe) };
            s.Initialiser();
            return s;
        }
        static void Agir(SessionPlanTravail s, string geste, object? valeur = null) => s.Agir(geste, Valeur(valeur));
        static DossierVue D(SessionPlanTravail s) => s.Vue().Dossier ?? throw new InvalidOperationException("aucun dossier ouvert");
        static string Champ(DossierVue d, string libelle) => d.Sommaire.Champs.FirstOrDefault(c => c.Libelle == libelle)?.Valeur ?? "(absent)";
        static string Ligne(DossierVue d, string titre)
            => d.Apercu?.Apercu?.Kbis?.Sections.SelectMany(s => s.Lignes).FirstOrDefault(l => l.Titre == titre)?.Libelle ?? "(absente)";
        void Ouvrir(SessionPlanTravail s, string numero)
        {
            Agir(s, "ouvrirNumero", numero);
            s.LectureDuDossier.GetAwaiter().GetResult();
            s.EchangeEditions.GetAwaiter().GetResult();
        }

        // ---- 1. SANS SERVEUR : la démonstration est celle d'avant, au même numéro.
        var sans = Session(null);
        Agir(sans, "ouvrirNumero", "2022B00004");
        var exemple = D(sans);
        Exiger(exemple is { Avis: null, Scellement: not null, Bandeau.Nombre: > 0, Pieces: > 20, Editions.Length: > 0 } && exemple.Apercu?.Apercu?.Kbis is { National: null, GreffeLibelle: "Greffe du Tribunal de Commerce d'Amiens" }
               && exemple.Etapes is null && exemple.Fiche is not null && serveur.Requetes.Count == 0,
            $"sans serveur : la page de démonstration, inchangée ({exemple.Pieces} pièces, {exemple.Editions.Length} éditions), rien n'est lu");
        Agir(sans, "ouvrirNumero", "2026B01067");
        var interdits = TextesDeLaDemonstration(exemple, D(sans));
        Exiger(interdits.Count > 300 && interdits.Contains("Statuts signes") && interdits.Contains("AMIENS BILLARDS"),
            $"les textes de la démonstration sont relevés sur elle-même ({interdits.Count})");
        void RienDeLaDemonstration(DossierVue d, string quoi)
        {
            var fautifs = Textes(d).Where(t => t != d.Numero && interdits.Contains(t) || Societes.Any(s => t.Contains(s, StringComparison.OrdinalIgnoreCase))).Distinct().ToArray();
            Exiger(fautifs.Length == 0, $"{quoi} : aucun texte de la démonstration{(fautifs.Length > 0 ? " ; trouvés : " + string.Join(" | ", fautifs.Take(8)) : "")}");
        }
        // Témoin : le relevé voit la démonstration quand elle est là.
        Exiger(Textes(exemple).Any(interdits.Contains), "témoin : la page de démonstration, elle, en est pleine");

        // ---- 2. LA PAGE S'AFFICHE, PUIS SE REMPLIT (2022B00004 ZEIT, personne morale).
        var plan = Session(client);
        var retenue = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        serveur.Retenue = retenue;
        Agir(plan, "ouvrirNumero", "2022B00004");
        var enLecture = D(plan);
        Exiger(enLecture is { Numero: "2022B00004", Objet: "", Avis: { Etat: "lecture", Relire: false }, Bandeau: null, Scellement: null, Editions.Length: 0, Pieces: 1 }
               && enLecture.Apercu?.Apercu is { Kbis: null, Message: "Lecture de l'extrait Kbis…" } && !plan.LectureDuDossier.IsCompleted,
            $"avant la réponse, la page est déjà là et dit qu'elle lit (« {enLecture.Avis?.Texte} »)");
        RienDeLaDemonstration(enLecture, "page en lecture");
        // L'agent passe à l'accueil pendant la lecture : la réponse ne l'en sort pas.
        Agir(plan, "accueil");
        retenue.SetResult();
        serveur.Retenue = null;
        plan.LectureDuDossier.GetAwaiter().GetResult();
        Exiger(plan.Vue().Dossier is null && plan.Vue().Onglets?.Single(o => o.Code == "AFFAIRE:2022B00004") is { Libelle: "ZEIT", Actif: false }, "la réponse nomme l'onglet sans reprendre l'écran à l'agent");
        Ouvrir(plan, "2022B00004");
        var zeit = D(plan);
        Exiger(zeit is { Numero: "2022B00004", Objet: "ZEIT", Siren: "908738420", Bandeau: null, Scellement: null, Etapes: null, Fiche: not null, Tache: null, Avis: null }
               && zeit.EnCours is { Travail.Length: 0, HorsDelai: 0, Activite.Length: 0 },
            $"lue : le nom à la place du numéro répété ({zeit.Numero} {zeit.Objet}), ni points à corriger, ni « validé », ni saisie");
        Exiger((Champ(zeit, "SIREN"), Champ(zeit, "Forme juridique"), Champ(zeit, "Désignation"), Champ(zeit, "Adresse"), Champ(zeit, "Immatriculation"), Champ(zeit, "Type"))
               == ("908 738 420", "Sté par actions simplifiée", "ZEIT", "3 Rue Blanc Fontaine 38000 GRENOBLE", "03/01/2022", "Personne morale") && zeit.Sommaire.Mention == "",
            $"le bandeau est celui de la base ({string.Join(" · ", zeit.Sommaire.Champs.Select(c => c.Libelle + " " + c.Valeur))})");
        var kbis = zeit.Apercu?.Apercu?.Kbis;
        Exiger(kbis is { GreffeLibelle: "Greffe du Tribunal de Commerce de Grenoble", GreffeAdresse: "Place Firmin Gautier - CS 90150 38019 GRENOBLE Cedex 1", Gestion: "2022B00004", VilleRcs: "Grenoble",
                         National: { Sigle: "R.C.S.", Kbis: true, Titre: "EXTRAIT D'IMMATRICULATION PRINCIPALE AU REGISTRE DU COMMERCE ET DES SOCIETES" } },
            $"l'extrait porte le greffe du dossier, jamais Amiens ({kbis?.GreffeLibelle}, {kbis?.GreffeAdresse})");
        Exiger(Ligne(zeit, "Immatriculation au RCS, numéro") == "908 738 420 R.C.S. Grenoble" && Ligne(zeit, "Date d'immatriculation") == "03/01/2022" && Ligne(zeit, "Dénomination ou raison sociale") == "ZEIT"
               && Ligne(zeit, "Adresse du siège") == "3 Rue Blanc Fontaine 38000 Grenoble" && Ligne(zeit, "Nom, prénoms") == "DELAUNAY Andréa" && Ligne(zeit, "Nom commercial") == "Zeit pâtisserie de saison" && Ligne(zeit, "Date de commencement d'activité") == "03/01/2022"
               && Ligne(zeit, "Origine du fonds ou de l'activité") == "Création" && Ligne(zeit, "Immatriculation radiée le") == "(absente)",
            "l'extrait : les rubriques du serveur, telles quelles");
        Exiger(kbis!.Sections[1].Lignes is [{ Genre: "seul", Gras: true, Retrait: false, Libelle: "Président" }, { Genre: "", Retrait: true }, ..], "l'extrait : la mise en page de chaque ligne arrive jusqu'à l'écran");
        Exiger(zeit.Historique is [{ Libelle: "Kbis à jour", Origine: "Base du greffe" }] && zeit.Pieces == 1 && zeit.Apercu?.Apercu is { Editable: false, Pages: 0 },
            $"l'arbre et l'historique ne montrent que l'extrait ({string.Join(", ", zeit.Historique.Select(h => h.Libelle))})");
        Exiger(zeit.Editions.Length == 0 && zeit.EditionsVide == "Aucune édition en attente" && serveur.Requetes.Count(r => r.Contains("editions-attente?numero=2022B00004&siren=908738420")) == 1,
            $"ses éditions sont celles de la file, lues une fois par son numéro et son SIREN (« {zeit.EditionsVide} »)");
        RienDeLaDemonstration(zeit, "2022B00004 ZEIT");
        Agir(plan, "arbreDeplier");
        RienDeLaDemonstration(D(plan), "2022B00004, arbre ouvert");
        foreach (var geste in new[] { "imprimer", "envoiMail", "sauvegarder" })
        {
            Agir(plan, geste);
            Exiger(plan.Vue() is { Impression: null, EnvoiMail: null } && D(plan).Apercu!.Apercu!.Message.Contains("rien n'a été fait", StringComparison.Ordinal),
                $"« {geste} » : ni imprimante ni destinataire de démonstration, et la page dit que rien n'a été fait");
        }
        Agir(plan, "valider");
        Exiger(D(plan).Scellement is null && !AccueilEtat.Charger().Valides.Contains("2022B00004"), "un dossier du greffe ne se valide pas depuis la démonstration");

        // L'extrait sorti dans sa fenêtre montre tout son texte ; aucune pièce de la démonstration n'y change de nombre de pages.
        static int Feuilles(NoeudGed n) { var p = new DocumentPartage(); p.Publier(1, n, []); return DocumentDetacheVue.Vue(p.Emplacement(1))!.Feuilles.Length; }
        Exiger(Feuilles(new NoeudGed("Kbis à jour", "piece", "", 1, "EXTRAIT", "", string.Join("\n", Enumerable.Range(1, 40)), [])) == 3
               && ArbreDemo.Racine("2026B01067", "AMIENS BILLARDS", "109 678 235").Descendants().Where(n => n.EstPiece).All(n => Feuilles(n) == Math.Max(1, n.Pages)),
            "fenêtre détachée : un texte de 40 lignes sur 3 feuilles, les pièces de la démonstration inchangées");

        // ---- 3. PERSONNE PHYSIQUE (2026A00932).
        Ouvrir(plan, "2026A00932");
        var lais = D(plan);
        Exiger(lais.Objet == "ZEGHOUBI Lais" && (Champ(lais, "Type"), Champ(lais, "Civilité"), Champ(lais, "Adresse"), Champ(lais, "Forme juridique"), Champ(lais, "Immatriculation"))
               == ("Personne physique", "Monsieur", "9 Rue Aimé Requet 38000 GRENOBLE", "Personne Physique", "28/10/2026"),
            $"personne physique : son nom, sa civilité, son établissement ({string.Join(" · ", lais.Sommaire.Champs.Select(c => c.Libelle + " " + c.Valeur))})");
        Exiger(lais.Apercu?.Apercu?.Kbis?.Sections[0].Titre == "IDENTIFICATION DE LA PERSONNE PHYSIQUE" && Ligne(lais, "Nom, prénoms") == "ZEGHOUBI Lais"
               && Ligne(lais, "Date et lieu de naissance") == "Le 29/06/2008 à Grenoble (38)" && Ligne(lais, "Domicile personnel") == "9 Rue Aimé Requet 38000 Grenoble"
               && Ligne(lais, "Dénomination ou raison sociale") == "(absente)" && Ligne(lais, "Capital social") == "(absente)" && Ligne(lais, "Activité(s) exercée(s)").StartsWith("Activité de livraison", StringComparison.Ordinal),
            "son extrait : une personne physique, ni dénomination ni capital, l'activité de son établissement");
        RienDeLaDemonstration(lais, "2026A00932 ZEGHOUBI");

        // ---- 3 bis. TREIZE DIRIGEANTS (2014B01417, comme GRENOBLE FOOT 38) : tous nommés, dans l'ordre, à l'écran comme dans le texte de la fenêtre détachée.
        Ouvrir(plan, "2014B01417");
        var foot = D(plan);
        var nommes = foot.Apercu!.Apercu!.Kbis!.Sections.Single(s => s.Titre.StartsWith("GESTION", StringComparison.Ordinal)).Lignes.Where(l => l.Titre is "Nom, prénoms" or "Dénomination").Select(l => l.Libelle).ToArray();
        Exiger(nommes.SequenceEqual(Treize), $"treize dirigeants nommés, dans l'ordre du serveur ({string.Join(", ", nommes)})");
        RienDeLaDemonstration(foot, "2014B01417, treize dirigeants");

        // ---- 4. RADIÉ, et un siège immatriculé ailleurs dans un greffe que la base ne décrit pas.
        Ouvrir(plan, "2001B01015");
        Exiger(D(plan) is { Statut: "neutre", Sommaire.Mention: "Radié le 06/10/2025" } && Ligne(D(plan), "Immatriculation radiée le") == "06/10/2025", "dossier radié : dit au bandeau et sur l'extrait");
        RienDeLaDemonstration(D(plan), "2001B01015 radié");
        Ouvrir(plan, "1997B00271");
        Exiger(D(plan).Apercu?.Apercu?.Kbis is { GreffeLibelle: "Greffe du Tribunal de Commerce de Grenoble", National.Titre: var titre } && titre.Contains("SECONDAIRE", StringComparison.Ordinal)
               && Ligne(D(plan), "Immatriculation au RCS, numéro") == "392 000 111 R.C.S. Lyon" && Champ(D(plan), "Adresse") == "non renseigné",
            $"immatriculation secondaire : la ville du greffe du siège, en tête le greffe du dossier ; ce que la base n'a pas le dit ({Ligne(D(plan), "Immatriculation au RCS, numéro")})");
        RienDeLaDemonstration(D(plan), "1997B00271 secondaire");

        // ---- 5. INCONNU, TYPE PAS ENCORE LU, PANNE : il se dit, sans page de démonstration.
        foreach (var (numero, etat, mot) in new[] { ("2026B09999", "inconnu", "Aucun dossier RCS ne porte le numéro 2026B09999"), ("2023RJ0021", "autre", "affaire judiciaire ou d'une inscription"),
                                                    ("2024G000001", "autre", "RIG V3 ne lit pas encore ce type de dossier"), ("2001B00251", "panne", "La base du greffe 3801 ne répond pas.") })
        {
            Ouvrir(plan, numero);
            var d = D(plan);
            Exiger(d.Avis?.Etat == etat && d.Avis.Texte.Contains(mot, StringComparison.Ordinal) && d is { Pieces: 0, Historique.Length: 0, Apercu: null, Etapes: null, Fiche: null, Bandeau: null, Editions.Length: 0, Actions.Length: 0 },
                $"{numero} : « {d.Avis?.Texte} », aucune pièce, aucune action");
            RienDeLaDemonstration(d, numero);
        }
        serveur.EnPanne = false;
        Agir(plan, "ouvrirNumero", "2001B00251");
        plan.LectureDuDossier.GetAwaiter().GetResult();
        Exiger(D(plan) is { Objet: "SOCIETE REVENUE", Avis: null, Fiche: not null }, "« Réessayer » relit la base et remplit la page");
        serveur.EnPanne = true;
        Ouvrir(plan, "2001B00251");
        Exiger(D(plan) is { Objet: "SOCIETE REVENUE", Avis: { Relire: true } relu } && relu.Texte.StartsWith("Relecture impossible", StringComparison.Ordinal), "une relecture en panne garde ce qui a été lu, et le dit");

        // ---- 6. UN NUMÉRO DU GREFFE QUI EST AUSSI CELUI D'UNE AFFAIRE DE DÉMONSTRATION.
        Ouvrir(plan, "2026B01067");
        Exiger(D(plan) is { Objet: "HOMONYME DU GREFFE", Siren: "999999999" }, $"ouvert depuis une liste du greffe : le dossier du greffe, pas la démonstration ({D(plan).Objet})");
        RienDeLaDemonstration(D(plan), "2026B01067 du greffe");
        Ouvrir(plan, "2026IP00214");
        Exiger(D(plan).Avis?.Etat == "autre", "une injonction du greffe au numéro d'une affaire de démonstration : le type n'est pas encore lu, la démonstration ne s'ouvre pas");
        RienDeLaDemonstration(D(plan), "2026IP00214 du greffe");
        Agir(plan, "ouvrirNumero", "004176");
        Exiger(D(plan) is { Avis: null, Objet: "Modification - SCI DU PARC", Pieces: > 20 }, "une affaire de démonstration, dont le numéro n'est pas celui d'un greffe, reste la démonstration");

        // ---- 6 bis. SES INFORMATIONS (lot 4) : la fiche de la démonstration, remplie par la base, et elle seule.
        static VueFiche F(DossierVue d) => FicheInformationsDossier.Vue(d.Fiche!.Session);
        static IEnumerable<string> TextesDeLaFiche(VueFiche f) => f.Sections.SelectMany(s => s.Champs.Concat(s.Lignes.SelectMany(l => l.Champs)).Select(c => c.Valeur).Concat(s.Lignes.Select(l => l.Nom)));
        Ouvrir(plan, "2022B00004");
        var fiche = F(D(plan));
        Exiger(fiche is { DuGreffe: true, LectureSeule: true, Numero: "2022B00004", Lignes: 4, Remplissage: { Remplis: 6, Total: > 523 } } && fiche.Sections[0].Champs.Select(c => c.Valeur).SequenceEqual(["908 738 420", "03/01/2022"]),
            $"la fiche montre ce que la base a rendu (Renseignés {fiche.Remplissage?.Remplis}, {fiche.Lignes} lignes)");
        Exiger(TextesDeLaFiche(fiche).All(t => !interdits.Contains(t)), "la fiche : aucun texte de la démonstration");
        Exiger(D(plan).Bandeau is null, "aucun « point à corriger » : un dossier du greffe n'est pas jugé sur la saisie de la démonstration");
        // Une valeur que ce poste a retenue du même numéro, du temps où sa page montrait la démonstration.
        var retenu = AccueilEtat.Charger();
        retenu.NoterModification("2022B00004", new ModificationChamp(DateTime.Now, "banc", "Informations du dossier > Dossier RCS", "N° SIREN", "DOSSIER_RCS.SIREN", "", "111 111 111"));
        var revenue = Session(client);
        Ouvrir(revenue, "2022B00004");
        Exiger(TextesDeLaFiche(F(D(revenue))).Contains("908 738 420") && !TextesDeLaFiche(F(D(revenue))).Contains("111 111 111"), "ce que le poste a retenu du même numéro en démonstration ne revient pas dans la fiche");
        revenue.DisposeAsync().AsTask().GetAwaiter().GetResult();
        // Une demande commencée sur un dossier ne passe pas sur un autre, et n'est pas perdue par un geste de la page.
        FicheInformationsDossier.Agir(D(plan).Fiche!.Session, "demanderModification", Valeur(null));
        Exiger(F(D(plan)) is { LectureSeule: false, Verrou.EnEdition: true }, "« Demander une modification » ouvre les champs d'un dossier du greffe");
        Ouvrir(plan, "2026A00932");
        Exiger(F(D(plan)) is { LectureSeule: true, Numero: "2026A00932", Verrou.EnEdition: false } && TextesDeLaFiche(F(D(plan))).Contains("ZEGHOUBI"), "le dossier suivant s'ouvre en lecture seule, avec ses valeurs");

        // Les deux autres fiches de l'arbre : pas encore lues, elles le disent, sans un champ.
        static LigneArbreVue? Noeud(LigneArbreVue? n, string libelle) => n is null ? null : n.Texte == libelle ? n : n.Enfants.Select(e => Noeud(e, libelle)).FirstOrDefault(e => e is not null);
        Agir(plan, "arbreDeplier");
        foreach (var (rubrique, libelle) in new[] { ("Dépôts d'actes", "Informations des dépôts"), ("Formalités", "Informations des formalités") })
        {
            // Ouvrir sa carte ouvre sa fiche, comme dans la démonstration.
            Agir(plan, "arbreRubrique", Noeud(D(plan).Arbre, rubrique)!.Id);
            Exiger(D(plan) is { Fiche: null, Etapes: null, Avis: { Etat: "autre", Relire: false } a } && a.Titre == libelle && a.Texte.Contains("ne les lit pas encore", StringComparison.Ordinal), $"« {libelle} » : « {D(plan).Avis?.Texte} »");
            RienDeLaDemonstration(D(plan), libelle);
        }
        Agir(plan, "arbreActiver", Noeud(D(plan).Arbre, "Informations du dossier")!.Id);
        Exiger(D(plan) is { Fiche: not null, Avis: null }, "« Informations du dossier » revient d'un clic dans l'arbre");

        // La lecture des informations en cours, en panne, puis relue : la page du dossier, elle, est là.
        var autre = Session(client);
        serveur.InformationsRetenues = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        Agir(autre, "ouvrirNumero", "2001B01015");
        Exiger(SpinWait.SpinUntil(() => D(autre).Objet.Length > 0, 5000) && D(autre) is { Fiche: null, Avis: { Etat: "lecture", Relire: false } en } && en.Texte.Contains("informations", StringComparison.Ordinal), $"le dossier est lu, ses informations pas encore : « {D(autre).Avis?.Texte} »");
        serveur.InformationsEnPanne = true;
        serveur.InformationsRetenues.SetResult();
        serveur.InformationsRetenues = null;
        autre.LectureDuDossier.GetAwaiter().GetResult();
        Exiger(D(autre) is { Fiche: null, Avis: { Etat: "panne", Relire: true } panne } && panne.Texte.Contains("ne répond pas", StringComparison.Ordinal), $"informations en panne : dites, avec « Réessayer » (« {D(autre).Avis?.Texte} »)");
        autre.DisposeAsync().AsTask().GetAwaiter().GetResult();
        Ouvrir(plan, "2022B00004");
        Exiger(D(plan) is { Fiche: not null, Avis: { Etat: "lu", Relire: true } garde } && garde.Texte.StartsWith("Relecture impossible", StringComparison.Ordinal) && F(D(plan)).Remplissage!.Remplis == 6, "une relecture en panne garde les informations déjà lues, et le dit");
        serveur.InformationsEnPanne = false;

        // ---- 7. ROUVERT AU DÉMARRAGE : l'onglet actif relit la base, avec le nom retenu en attendant.
        Ouvrir(plan, "2022B00004");
        AffairesOuvertes.Relire();
        var lectures = serveur.Requetes.Count(r => r.EndsWith("/dossiers/2022B00004", StringComparison.Ordinal));
        var demain = Session(client);
        demain.LectureDuDossier.GetAwaiter().GetResult();
        Exiger(D(demain) is { Numero: "2022B00004", Objet: "ZEIT", Avis: null, Fiche: not null } && serveur.Requetes.Count(r => r.EndsWith("/dossiers/2022B00004", StringComparison.Ordinal)) == lectures + 1,
            "au démarrage suivant, l'onglet actif relit son dossier dans la base");
        demain.EchangeEditions.GetAwaiter().GetResult();
        RienDeLaDemonstration(D(demain), "2022B00004 rouvert au démarrage");
        Exiger(serveur.Requetes.All(r => r.StartsWith("GET ", StringComparison.Ordinal)), "lecture seule : aucune écriture vers le serveur");

        foreach (var s in new[] { sans, plan, demain }) s.DisposeAsync().AsTask().GetAwaiter().GetResult();
        AffairesOuvertes.Oublier();
        JouerLesPieces(interdits);
    }

    // ================= Le relevé des textes =================

    /// <summary>Les sociétés du jeu de démonstration : leur nom ne peut figurer nulle part, même au milieu d'une phrase.</summary>
    private static readonly string[] Societes = ["AMIENS", "TRANSNORD", "SCI DU PARC", "MARTIN EURL", "BATIPRO", "MOREAU", "NORD MARINE", "barreau-exemple", "GREFFE-01"];

    /// <summary>Les mots du CADRE de la page, les mêmes sur toute affaire : aucun n'est une donnée du jeu.</summary>
    private static readonly HashSet<string> MotsDuCadre = new(StringComparer.Ordinal)
    {
        "", "RCS", "SIREN", "Type", "Adresse", "Sigle", "Cessation", "Forme juridique", "Nom commercial", "Dossier RCS", "Informations du dossier", "action", "dossier", "piece", "fiche-dossier",
        "date", "Cabinet", "Date d'immatriculation", "Capital social", "Code NAF", "Mode d'exploitation",
        "GESTION, DIRECTION, ADMINISTRATION, CONTROLE, ASSOCIES OU MEMBRES", "RENSEIGNEMENTS RELATIFS A L'ACTIVITE ET A L'ETABLISSEMENT PRINCIPAL", "IDENTIFICATION DE LA PERSONNE MORALE",
        // Un libelle de la table des modes d'exploitation de RIG v2 (code D), que le jeu a repris : la base le rend aussi.
        "Exploitation directe",
    };

    /// <summary>Les textes de la page qu'un agent lit : tout, sauf les identifiants, les largeurs, la barre d'actions et les réglages de saisie.</summary>
    private static IEnumerable<string> Textes(DossierVue d)
    {
        var json = JsonSerializer.SerializeToNode(d, new JsonSerializerOptions(JsonSerializerDefaults.Web))!.AsObject();
        foreach (var cadre in new[] { "styleCorps", "actions", "triClasseur", "editionsSuggestions" }) json.Remove(cadre);
        return Feuilles(json, "").Where(x => x.Cle is not ("id" or "icone" or "horodatage" or "fraicheur" or "date" or "numero" or "derniere")).Select(x => x.Texte);
    }

    private static IEnumerable<(string Cle, string Texte)> Feuilles(JsonNode? n, string cle) => n switch
    {
        JsonObject o => o.SelectMany(p => Feuilles(p.Value, p.Key)),
        JsonArray a => a.SelectMany(x => Feuilles(x, cle)),
        JsonValue v when v.TryGetValue<string>(out var s) => [(cle, s.Trim())],
        _ => [],
    };

    /// <summary>Ce que la démonstration écrit : ses deux pages, tout son arbre (et le texte de ses pièces), ses éditions, ses fiches.</summary>
    private static HashSet<string> TextesDeLaDemonstration(params DossierVue[] pages)
    {
        var arbre = ArbreDemo.Racine("2026B01067", "AMIENS BILLARDS", "109 678 235").Descendants().ToArray();
        var textes = pages.SelectMany(Textes)
            .Concat(arbre.SelectMany(n => new[] { n.Libelle, n.Origine, n.Apercu }))
            .Concat(ArbreDemo.Editions("2026B01067", "AMIENS BILLARDS").SelectMany(e => new[] { e.Destinataire, e.NomDocument, e.Imprimante }))
            .Concat(ArbreDemo.Imprimantes).Concat(JeuDemo.Comptes.Select(c => c.Nom)).Concat(JeuDemo.Demandes.SelectMany(x => new[] { x.Nom, x.Client, x.Siren, x.Utilisateur }))
            .Concat(JeuDemo.EntreprisesRequi.SelectMany(e => new[] { e.Designation, e.Adresse, e.Dirigeant, e.Activite }));
        return textes.Select(t => t.Trim()).Where(t => t.Length > 2 && !MotsDuCadre.Contains(t)).ToHashSet(StringComparer.Ordinal);
    }

    // ================= Le faux serveur =================

    /// <summary>Cinq personnes et huit sociétés, dont deux qui reviennent à deux titres, comme au dossier 2014B01417 ; noms inventés.</summary>
    private static readonly string[] Treize = ["ROUSSET Paul", "FABRE Luc", "ROUSSET Paul", "ASSOCIATION", "SODEBANC", "YBANC", "STEBANC", "GOBANC", "PROXIBANC", "INVESTBANC", "FABRE Luc", "TISSOT Jean", "AUDITBANC"];

    /// <summary>La route du dossier et celle de ses éditions en attente, aux contrats du vrai serveur. 2022B00004, 2026A00932 et 2001B01015 sont
    /// ceux de la copie de RIG_DEV (lus le 17/12/2026) ; les autres sont nommés ci-dessous.</summary>
    private sealed class FauxServeur : HttpMessageHandler
    {
        public List<string> Requetes { get; } = [];
        /// <summary>Retient la réponse d'un dossier : la page est lue avant qu'elle arrive.</summary>
        public TaskCompletionSource? Retenue { get; set; }
        public bool EnPanne { get; set; } = true;
        /// <summary>La même chose pour les seules informations du dossier (RoutesInformationsDossier).</summary>
        public TaskCompletionSource? InformationsRetenues { get; set; }
        public bool InformationsEnPanne { get; set; }

        private static LigneInformationsLue Ligne(int id, string nom, params (string Colonne, string Valeur)[] v) => new(id, nom, v.ToDictionary(x => x.Colonne, x => x.Valeur));

        /// <summary>Les informations de quelques dossiers : une poignée de champs, et un bloc à deux lignes. Les autres n'ont que leur dossier.</summary>
        private static InformationsDossierLues Informations(DossierLu d)
        {
            var dossier = Ligne(d.Id, "", ("DATE_IMMAT", d.Identite.Immatriculation?.ToString("dd/MM/yyyy", System.Globalization.CultureInfo.InvariantCulture) ?? ""), ("SIREN", $"{d.Siren[..3]} {d.Siren[3..6]} {d.Siren[6..]}"), ("DATE_RADIATION", ""));
            var blocs = InformationsDossier.Sections.ToDictionary(s => s.Table, s => new BlocInformationsLu(s.Table, s.Table == "DOSSIER_RCS" ? [dossier] : []));
            if (d.Numero == "2022B00004")
            {
                blocs["INSCRIT_PM"] = new("INSCRIT_PM", [Ligne(20, "", ("DENOMINATION_USAGE", "ZEIT"))]);
                blocs["DIRIGEANT"] = new("DIRIGEANT", [Ligne(30, "Président — GAY Clémentine", ("FONCTION_DIRIGEANT", "Président"), ("DATE_ENTREE", "03/01/2022")), Ligne(31, "Directeur général — ROCHE Paul (supprimé)", ("FONCTION_DIRIGEANT", "Directeur général"), ("DATE_ENTREE", ""))]);
            }
            if (d.Physique) blocs["INSCRIT_PP"] = new("INSCRIT_PP", [Ligne(40, "", ("PATRONYME", "ZEGHOUBI"), ("DATE_NAISSANCE", "29/06/2008"))]);
            return new(d.Id, d.Numero, [.. blocs.Values]);
        }

        private static readonly GreffeLu Grenoble = new("Greffe du Tribunal de Commerce de Grenoble", "Grenoble", "Place Firmin Gautier - CS 90150 38019 GRENOBLE Cedex 1");

        // Les lignes de la feuille nationale, comme le serveur les rend : « * » la valeur en gras, « > » en retrait, « = » entre le titre et la valeur ; sans « = », une ligne seule.
        private static RubriqueKbisLue Rubrique(string titre, params string[] lignes) => new(titre, [.. lignes.Select(l =>
        {
            var (gras, retrait, texte) = (l.Contains('*'), l.Contains('>'), l.TrimStart('*', '>'));
            return texte.Length == 0 ? new LigneKbisLue("", "", "filet") : texte.Split('=', 2) is [var t, var v] ? new LigneKbisLue(t, v, "", gras, retrait) : new LigneKbisLue("", texte, "seul", gras, retrait);
        })]);

        private const string Gestion = "GESTION, DIRECTION, ADMINISTRATION, CONTROLE, ASSOCIES OU MEMBRES", Principal = "RENSEIGNEMENTS RELATIFS A L'ACTIVITE ET A L'ETABLISSEMENT PRINCIPAL";
        private static readonly RegistreLu Rcs = new(Grenoble, "RCS", false);

        private static readonly Dictionary<string, DossierLu> Dossiers = new()
        {
            ["2022B00004"] = new(182769, "2022B00004", "908738420", "ZEIT", false,
                new("Sté par actions simplifiée", "", "", "Personne Morale", "3 Rue Blanc Fontaine 38000 GRENOBLE", "", new DateTime(2022, 1, 3), null, null, new DateTime(2026, 5, 7)), Rcs,
                [
                    Rubrique("IDENTIFICATION DE LA PERSONNE MORALE", "Immatriculation au RCS, numéro=908 738 420 R.C.S. Grenoble", "Date d'immatriculation=03/01/2022", "*Dénomination ou raison sociale=ZEIT",
                             "Forme juridique=Société par actions simplifiée (Société à associé unique)", "Capital social=1 000,00 Euros", "Adresse du siège=3 Rue Blanc Fontaine 38000 Grenoble"),
                    Rubrique(Gestion, "*Président", ">Nom, prénoms=DELAUNAY Andréa", ">Nationalité=Française"),
                    Rubrique(Principal, "Adresse de l'établissement=3 Rue Blanc Fontaine 38000 Grenoble", "Nom commercial=Zeit pâtisserie de saison", "Activité(s) exercée(s)=Fabrication et distribution de pâtisseries",
                             "Date de commencement d'activité=03/01/2022", "Origine du fonds ou de l'activité=Création", "Mode d'exploitation=Exploitation directe"),
                ]),
            ["2026A00932"] = new(214710, "2026A00932", "107492001", "ZEGHOUBI Lais", true,
                new("Personne Physique", "", "", "Monsieur", "9 Rue Aimé Requet 38000 GRENOBLE", "", new DateTime(2026, 10, 28), null, null, new DateTime(2026, 10, 28)), Rcs,
                [
                    Rubrique("IDENTIFICATION DE LA PERSONNE PHYSIQUE", "Immatriculation au RCS, numéro=107 492 001 R.C.S. Grenoble", "Date d'immatriculation=28/10/2026", "*Nom, prénoms=ZEGHOUBI Lais",
                             "Date et lieu de naissance=Le 29/06/2008 à Grenoble (38)", "Nationalité=Française", "Domicile personnel=9 Rue Aimé Requet 38000 Grenoble"),
                    Rubrique(Principal, "Adresse de l'établissement=9 Rue Aimé Requet 38000 Grenoble", "Nom commercial=Livreur flash", "Activité(s) exercée(s)=Activité de livraison de repas et de courses à domicile"),
                ]),
            ["2014B01417"] = Simple("2014B01417", "518990999", "CLUB AUX TREIZE DIRIGEANTS",
                autres: Rubrique(Gestion, [.. Treize.SelectMany((nom, i) => new[] { i == 0 ? "*Président du conseil d'administration" : "*Administrateur", (nom.Contains(' ') ? ">Nom, prénoms=" : ">Dénomination=") + nom, "" })])),
            ["2001B01015"] = Simple("2001B01015", "439000222", "A.B. COPIES - SCRIPT - SHIRT", radie: new DateTime(2025, 10, 6)),
            // Un siège hors ressort, sans aucune adresse dans la base.
            ["1997B00271"] = Simple("1997B00271", "392000111", "C & L COMMUNICATION", secondaire: true),
            ["2001B00251"] = Simple("2001B00251", "222222222", "SOCIETE REVENUE"),
            ["2026B01067"] = Simple("2026B01067", "999999999", "HOMONYME DU GREFFE"),
        };

        public static DossierLu? Dossier(string numero) => Dossiers.GetValueOrDefault(numero);

        private static DossierLu Simple(string numero, string siren, string nom, DateTime? radie = null, bool secondaire = false, params RubriqueKbisLue[] autres)
            => new(1, numero, siren, nom, false, new("Sarl", "", "", "Personne Morale", secondaire ? "" : "1 Rue du Banc 38000 GRENOBLE", "", new DateTime(2001, 5, 2), null, radie, null), Rcs with { Secondaire = secondaire },
                   [Rubrique("IDENTIFICATION DE LA PERSONNE MORALE", [$"Immatriculation au RCS, numéro={siren[..3]} {siren[3..6]} {siren[6..]} R.C.S. {(secondaire ? "Lyon" : "Grenoble")}", "Date d'immatriculation=02/05/2001",
                             .. radie is { } jour ? new[] { $"Immatriculation radiée le={jour:dd/MM/yyyy}" } : [], "*Dénomination ou raison sociale=" + nom, "Forme juridique=Société à responsabilité limitée"]), .. autres]);

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage requete, CancellationToken ct)
        {
            var chemin = requete.RequestUri!.AbsolutePath;
            Requetes.Add($"{requete.Method} {chemin}{Uri.UnescapeDataString(requete.RequestUri.Query)}");
            const string Route = "/ecrans-main/3801/dossiers/";
            // Aucune pièce dans ces dossiers : elles ont leur banc (Pieces.cs).
            if (chemin.StartsWith(Route, StringComparison.Ordinal) && chemin.EndsWith("/pieces", StringComparison.Ordinal)) return Reponse(new PiecesDemandees([]));
            if (chemin.StartsWith(Route, StringComparison.Ordinal))
            {
                if (Retenue is { } r) await r.Task.WaitAsync(ct);
                var numero = chemin[Route.Length..];
                if (numero.EndsWith("/informations", StringComparison.Ordinal))
                {
                    if (InformationsRetenues is { } i) await i.Task.WaitAsync(ct);
                    return InformationsEnPanne
                        ? new HttpResponseMessage(HttpStatusCode.ServiceUnavailable) { Content = new StringContent("{\"motif\":\"La base du greffe 3801 ne répond pas.\"}") }
                        : Reponse(new InformationsDossierDemande(Dossiers.GetValueOrDefault(numero[..numero.IndexOf('/')]) is { } lu ? Informations(lu) : null));
                }
                return numero == "2001B00251" && EnPanne
                    ? new HttpResponseMessage(HttpStatusCode.ServiceUnavailable) { Content = new StringContent("{\"motif\":\"La base du greffe 3801 ne répond pas.\"}") }
                    : Reponse(new DossierDemande(Dossiers.GetValueOrDefault(numero)));
            }
            return chemin == "/socle/greffes/3801/editions-attente" ? Reponse(new EditionsAttenteLues("", true, [], 0, null)) : new HttpResponseMessage(HttpStatusCode.NotFound);
        }

        private static HttpResponseMessage Reponse<T>(T valeur)
            => new(HttpStatusCode.OK) { Content = new StringContent(JsonSerializer.Serialize(valeur, new JsonSerializerOptions(JsonSerializerDefaults.Web)), Encoding.UTF8, "application/json") };
    }
}
