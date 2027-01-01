using System.IO;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Text.Json;
using RigV3.Contrats.EcransGeneres;
using RigV3.Contrats.EcransMain;
using RigV3.Contrats.Socle;
using RigV3Desktop;
using RigV3Desktop.Pont;

// CE QUI EST COMMENCE DANS UNE AFFAIRE REVIENT APRES LA FERMETURE DU PROGRAMME (plan-faba250a, lot 8, 22/12/2026) : la fiche en cours de
// modification, la fenetre « Écrire » d'un courrier, celle du mail, la tache. « Rouvert » = une session NEUVE sur des reglages locaux NEUFS :
// rien ne passe de l'une a l'autre que les textes deposes (Pont/SaisiesServeur.cs, dont l'aller-retour en base est a tests/SaisiesGardeesCheck).
internal static partial class Programme
{
    private const string Dossier8 = "2022B00004", DateImmat = "DATE_IMMAT";

    private static void JouerSaisiesGardees()
    {
        var reglages = new List<string>();
        var avant = Environment.GetEnvironmentVariable("RIGV3_ETAT");
        var greffe = new FauxGreffe();
        var client = new ClientServeur(new Uri("http://faux-serveur/"), greffe);
        SessionPlanTravail? plan = null;
        void Rouvrir(bool serveur = false, ClientServeur? editions = null)
        {
            plan?.DisposeAsync().AsTask().GetAwaiter().GetResult();
            reglages.Add(Path.Combine(Path.GetTempPath(), "rigv3-saisies-" + Guid.NewGuid().ToString("N") + ".json"));
            Environment.SetEnvironmentVariable("RIGV3_ETAT", reglages[^1]);
            plan = new SessionPlanTravail(null, null) { BaseDuGreffe = () => (editions ?? (serveur ? client : null), GreffeFile) };
            plan.Initialiser();
        }
        void Agir(string geste, object? valeur = null) => plan!.Agir(geste, Valeur(valeur));
        void Ouvrir(string numero)
        {
            Agir("ouvrirNumero", numero);
            plan!.LectureDuDossier.GetAwaiter().GetResult();
        }
        string Session() => plan!.Vue().Dossier?.Fiche?.Session ?? throw new InvalidOperationException("aucune fiche ouverte");
        VueFiche Fiche() => FicheInformationsDossier.Vue(Session());
        VueFiche AgirFiche(string geste, object? valeur = null) => FicheInformationsDossier.Agir(Session(), geste, Valeur(valeur));
        // Ce que l'agent lit : le texte rendu, quel que soit le champ de la vue qui le porte.
        static string Lu(object? vue) => JsonSerializer.Serialize(vue, new JsonSerializerOptions(JsonSerializerDefaults.Web) { Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping });
        static int Gardees() => SaisiesServeur.Lire().Length;
        const string Revenue = "est revenue";

        // Une partie qui casse est un echec nomme ; les autres se jouent quand meme.
        void Partie(string nom, Action jouer)
        {
            foreach (var s in SaisiesServeur.Lire()) SaisiesServeur.Deposer("banc", s.Ecran, s.Contexte, null, true);
            greffe.Remettre();
            try { jouer(); }
            catch (Exception e) when (e is InvalidOperationException or NullReferenceException or IndexOutOfRangeException) { Exiger(false, $"{nom} : interrompu ({e.Message})"); }
        }

        try
        {
            // ---- 1. LA FICHE, sur la demonstration : elle revient a son etape, et son affaire seule la retrouve.
            Partie("fiche", () =>
            {
                Rouvrir();
                Ouvrir("004176");
                AgirFiche("demanderModification");
                AgirFiche("remplissage", 2);
                AgirFiche("saisir", new { s = 0, c = 0, valeur = "commence sur 004176" });
                Exiger(Gardees() == 1, $"fiche : la modification commencee est deposee ({Gardees()})");
                Rouvrir();
                Ouvrir("004151");
                Exiger(Fiche().Verrou is not { EnEdition: true } && !Lu(Fiche()).Contains(Revenue), "fiche : une autre affaire n'herite de rien");
                Ouvrir("004176");
                Exiger(Fiche() is { Verrou: { EnEdition: true, Brouillon: 1 }, Remplissage.Choix: 2 } && Lu(Fiche()).Contains("commence sur 004176") && Lu(Fiche()).Contains(Revenue),
                    "fiche : programme rouvert, onglet pas rouvert, l'affaire rouverte par son numero retrouve sa modification, sa vue, et le dit");
                Exiger(!plan!.PorteUneSaisie, "fiche : gardee, elle ne retient plus son onglet dans la fenetre");
                AgirFiche("annulerEdition");
                Exiger(Gardees() == 0 && !Lu(Fiche()).Contains(Revenue), "fiche : « Annuler » efface ce qui etait garde");
                Rouvrir();
                Ouvrir("004176");
                Exiger(Fiche().Verrou is { EnEdition: false }, "fiche : annulee, elle ne revient plus");
            });

            // ---- 2. LA FICHE D'UN DOSSIER DU GREFFE : reposee sur la fiche RELUE.
            Partie("greffe", () =>
            {
                var sections = InformationsDossier.Sections;
                var s0 = Array.FindIndex(sections, x => x.Table == "DOSSIER_RCS");
                var sd = Array.FindIndex(sections, x => x.Table == "DIRIGEANT");
                int Colonne(int s, string colonne) => Array.FindIndex(sections[s].Champs, x => x.Colonne == colonne);
                var cleImmat = $"DOSSIER_RCS[{FauxGreffe.IdDossier}].{DateImmat}";
                Rouvrir(serveur: true);
                Ouvrir(Dossier8);
                Exiger(Fiche() is { DuGreffe: true, Verrou.PeutDemander: true }, "greffe : la fiche se lit et se modifie");
                AgirFiche("demanderModification");
                AgirFiche("saisir", new { s = s0, c = Colonne(s0, DateImmat), valeur = "04/01/2022" });
                AgirFiche("saisir", new { s = sd, l = 30, c = Colonne(sd, "DATE_ENTREE"), valeur = "05/01/2022" });
                Rouvrir(serveur: true);
                Ouvrir(Dossier8);
                Exiger(Fiche().Verrou is { EnEdition: true, Brouillon: 2 } && Lu(Fiche()).Contains(Revenue) && !Lu(Fiche()).Contains("a changé"),
                    "greffe : les champs modifies reviennent, ligne comprise");
                greffe.Immatriculation = "10/01/2022";
                Rouvrir(serveur: true);
                Ouvrir(Dossier8);
                var corrigee = Lu(Fiche());
                Exiger(Fiche().Verrou is { EnEdition: true, Brouillon: 2 } && corrigee.Contains("a changé") && corrigee.Contains("10/01/2022") && corrigee.Contains("04/01/2022"),
                    "greffe : une valeur corrigee entre-temps par un collegue est dite, celle de l'agent reste proposee");
                greffe.Attente = true;
                Rouvrir(serveur: true);
                Ouvrir(Dossier8);
                Exiger(Fiche().Verrou is { EnEdition: false, EnAttente: true } && Lu(Fiche()).Contains("attend") && Gardees() == 1,
                    "greffe : l'affaire verrouillee par une demande en attente, la modification n'est pas reposee, reste gardee, et l'agent le lit");
                AgirFiche("filtre", "date");
                Exiger(Gardees() == 1, "greffe : un filtre sur la fiche verrouillee n'efface pas ce qui attend");
                greffe.Attente = false;
                greffe.DirigeantParti = true;
                Rouvrir(serveur: true);
                Ouvrir(Dossier8);
                Exiger(Fiche().Verrou is { EnEdition: true, Brouillon: 1 } && Lu(Fiche()).Contains("n’existe plus"),
                    "greffe : deverrouillee, elle revient ; la ligne supprimee entre-temps est dite, pas inventee");
                Exiger(greffe.Gestes.Count == 0, "greffe : rien n'est parti tout seul");
                var envoyee = FicheInformationsDossier.AgirAsync(Session(), "envoyerDemande", Valeur(null)).GetAwaiter().GetResult();
                Exiger(greffe.Gestes is [{ Corrections: [{ Avant: "10/01/2022", Apres: "04/01/2022" } c] }] && c.Cle == cleImmat && envoyee.Verrou is { EnAttente: true } && Gardees() == 0,
                    "greffe : envoyee par l'agent, elle part de la valeur RELUE, et n'est plus gardee");
                greffe.Remettre();

                // La frappe d'un champ pas encore quitte : un plantage ne la perd pas.
                Rouvrir(serveur: true);
                Ouvrir(Dossier8);
                AgirFiche("demanderModification");
                typeof(FicheInformationsDossier).GetMethod("Frapper")?.Invoke(null, [Session(), cleImmat, "07/01/20"]);
                Rouvrir(serveur: true);
                Ouvrir(Dossier8);
                Exiger(Fiche().Verrou is { Brouillon: 1 } && Lu(Fiche()).Contains("07/01/20"), "greffe : un champ pas encore quitte est garde aussi");
                AgirFiche("annulerEdition");

                // La base change PENDANT la modification : elle est reposee sur la fiche relue, au lieu d'etre perdue.
                AgirFiche("demanderModification");
                AgirFiche("saisir", new { s = s0, c = Colonne(s0, DateImmat), valeur = "04/01/2022" });
                greffe.Immatriculation = "11/01/2022";
                greffe.Version = "v2";
                Ouvrir(Dossier8);
                Exiger(Fiche().Verrou is { EnEdition: true, Brouillon: 1 } && Lu(Fiche()).Contains("11/01/2022"), "greffe : le dossier corrige pendant la modification ne la perd plus, et le dit");
                AgirFiche("annulerEdition");
                greffe.Remettre();
            });

            // ---- 3. LA FENETRE « ÉCRIRE » D'UN COURRIER.
            Partie("courrier", () =>
            {
                void Courrier() => Agir("actionDossier", "courrier:COURRIER_DIV");
                EcritureCourrierVue? Ecriture() => plan!.Vue().EcritureCourrier;
                Rouvrir(serveur: true);
                Ouvrir(Dossier8);
                Courrier();
                Exiger(Ecriture() is { Destinataire: "ZEIT" } && Gardees() == 0, "courrier : ouvert sans rien y toucher, rien n'est garde");
                Agir("courrierTexte", "Nous avons bien recu");
                Agir("courrierCanal", "courriel");
                Agir("courrierCourriel", "zeit@exemple.fr");
                Rouvrir(serveur: true);
                Ouvrir(Dossier8);
                Exiger(Ecriture() is null, "courrier : la fenetre ne se rouvre pas toute seule");
                greffe.Designation = "ZEIT PATISSERIE";
                Rouvrir(serveur: true);
                Ouvrir(Dossier8);
                Courrier();
                Exiger(Ecriture() is { Destinataire: "ZEIT PATISSERIE", Texte: "Nous avons bien recu", Canal: "courriel", Courriel: "zeit@exemple.fr" } && Lu(Ecriture()).Contains(Revenue),
                    "courrier : rouverte par l'agent, elle revient remplie ; le destinataire qu'il n'avait pas touche vient du dossier relu");
                Agir("fermerCourrier");
                Courrier();
                Exiger(Ecriture() is { Texte: "Nous avons bien recu" }, "courrier : fermee puis rouverte, elle garde sa saisie");
                greffe.RefusCourrier = "L'adresse du courriel est obligatoire.";
                Agir("courrierEcrire");
                plan!.EcritureDuCourrier.GetAwaiter().GetResult();
                Exiger(Gardees() == 1 && greffe.Courriers.Count == 1, "courrier : refuse par le serveur, il reste a corriger");
                greffe.RefusCourrier = null;
                Rouvrir(serveur: true);
                Ouvrir(Dossier8);
                Courrier();
                Exiger(greffe.Courriers.Count == 1 && Ecriture() is { Texte: "Nous avons bien recu" } && !Lu(Ecriture()).Contains("sans réponse"), "courrier : rien ne part tout seul");
                Agir("courrierEcrire");
                plan!.EcritureDuCourrier.GetAwaiter().GetResult();
                Exiger(Gardees() == 0 && greffe.Courriers is [_, { Texte: "Nous avons bien recu" }], "courrier : ecrit, il n'est plus garde");
                Courrier();
                Exiger(Ecriture() is { Texte: "" }, "courrier : le suivant s'ouvre a vide");
                Agir("courrierTexte", "a oublier");
                var numero = Ecriture()!.Numero;
                Agir("courrierRepartir");
                Exiger(Ecriture() is { Texte: "" } vide && vide.Numero != numero && Gardees() == 0, "courrier : « Repartir à vide » le remet a neuf et n'en garde rien");
                // Parti, puis le programme meurt avant la reponse : l'agent est prevenu avant de l'ecrire une seconde fois.
                Agir("courrierTexte", "parti sans reponse");
                greffe.Retenue = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
                Agir("courrierEcrire");
                var enVol = plan!.EcritureDuCourrier;
                var lePremier = plan;
                plan = null;
                Rouvrir(serveur: true);
                Ouvrir(Dossier8);
                Courrier();
                Exiger(Ecriture() is { Texte: "parti sans reponse" } && Lu(Ecriture()).Contains("sans réponse"), "courrier : parti sans reponse, la fenetre dit de verifier avant de l'ecrire de nouveau");
                greffe.Retenue.SetResult();
                greffe.Retenue = null;
                enVol.GetAwaiter().GetResult();
                lePremier.DisposeAsync().AsTask().GetAwaiter().GetResult();
                Agir("courrierRepartir");
                // Le courrier vide (lot 39 du plan-9ec7f16d) : ses cases decochees reviennent, et partent au serveur telles quelles.
                Agir("fermerCourrier");
                Agir("actionDossier", "courrier:" + RoutesCourriers.CodeCourrierVide);
                Exiger(Ecriture()?.Elements is [{ Coche: true }, { Coche: true }, { Coche: true }, { Coche: true }] && Gardees() == 0, "courrier vide : ses quatre cases sont cochees au depart, rien n'est garde");
                Agir("courrierElement", "sceau");
                Agir("courrierElement", "greffier");
                Agir("courrierElement", "greffier");
                Rouvrir(serveur: true);
                Ouvrir(Dossier8);
                Agir("actionDossier", "courrier:" + RoutesCourriers.CodeCourrierVide);
                Exiger(Ecriture()?.Elements is { } cases && cases.Where(e => !e.Coche).Select(e => e.Code).SequenceEqual(["sceau"]) && Lu(Ecriture()).Contains(Revenue),
                    "courrier vide : la case decochee revient decochee apres une fermeture, et l'agent le lit");
                Agir("courrierEcrire");
                plan!.EcritureDuCourrier.GetAwaiter().GetResult();
                Exiger(greffe.Courriers[^1] is { Modele: RoutesCourriers.CodeCourrierVide, Sans: ["sceau"] } && Gardees() == 0, "courrier vide : ecrit sans le sceau, il n'est plus garde");
                // Lot 24 du plan-30d57fd7 (PROC_COURRIER du 2026.6.6) : un autre courrier se coche avec celui-ci, et le tout part en recommande.
                Courrier();
                Exiger(Ecriture() is { Elements: null, SansDestinataire: false, EnvoiAmitel: false, Aussi: [{ Code: RoutesCourriers.CodeCourrierVide, Coche: false }] }, "courrier : l'autre courrier du dossier se propose, decoche");
                Agir("courrierAussi", RoutesCourriers.CodeCourrierVide);
                Agir("courrierAussi", "INCONNU");
                Agir("courrierElement", "sceau");
                Agir("courrierCanal", "fax");
                Exiger(Ecriture() is { Canal: "courrier" }, "courrier : un canal inconnu reste le courrier imprime");
                Agir("courrierCanal", RoutesCourriers.CanalLrar);
                Exiger(Ecriture() is { Elements.Length: 4, Canal: RoutesCourriers.CanalLrar }, "courrier : le courrier vide coche montre ses cases");
                Agir("courrierEcrire");
                plan!.EcritureDuCourrier.GetAwaiter().GetResult();
                Exiger(greffe.Courriers[^1] is { Modele: "COURRIER_DIV", Avec: [RoutesCourriers.CodeCourrierVide], Sans: ["sceau"], Canal: RoutesCourriers.CanalLrar }, "courrier : les deux courriers partent ensemble en recommande");
                greffe.Remettre();
            });

            // ---- 4. « ENVOYER PAR MAIL », sur la demonstration (un dossier du greffe refuse encore ce geste).
            Partie("mail", () =>
            {
                EnvoiMailVue? Mail() => plan!.Vue().EnvoiMail;
                Rouvrir();
                Ouvrir("004176");
                Agir("actionDossier", ActionsDossier.EnvoyerDossier);
                Agir("destinataire", "avocat@exemple.fr");
                Agir("message", "1");
                Rouvrir();
                Ouvrir("004176");
                Exiger(Mail() is null, "mail : la fenetre ne se rouvre pas toute seule");
                Agir("actionDossier", ActionsDossier.EnvoyerDossier);
                Exiger(Mail() is { Destinataire: "avocat@exemple.fr", Message: 1 } && Lu(Mail()).Contains(Revenue) && Lu(Mail()).Contains("pièces ne sont pas gardées"),
                    "mail : rouverte pour la meme affaire, elle revient remplie, et dit que les pieces ne sont pas gardees");
                Agir("fermerMail");
                Ouvrir("004151");
                Agir("actionDossier", ActionsDossier.EnvoyerDossier);
                Exiger(Mail() is { Destinataire: "", Message: 0 }, "mail : une autre affaire n'en herite pas");
                Agir("fermerMail");
                Ouvrir("004176");
                Agir("actionDossier", ActionsDossier.EnvoyerDossier);
                Agir("envoyerMail");
                Exiger(Gardees() == 0, "mail : envoye par l'agent, il n'est plus garde");
            });

            // ---- 5. LA TACHE : ses valeurs, ses lignes et ses effets suivent l'agent sur un autre serveur.
            Partie("tache", () =>
            {
                void OuvrirTache()
                {
                    var accueil = new SessionAccueil(AccueilEtat.Charger());
                    accueil.Initialiser();
                    plan!.SurGesteAccueil(new GesteIle("tache", Valeur(accueil.TachesOuvertes().First(a => a.Tache is { Code: "DENO" }).Id)));
                }
                TacheVue Tache() => plan!.Vue().Dossier?.Tache ?? throw new InvalidOperationException("aucune tache ouverte");
                Rouvrir();
                OuvrirTache();
                var effet = Array.FindIndex(Tache().Effets, e => e.Code == "0F");
                Exiger(!Lu(Tache()).Contains(Revenue), "tache : neuve, elle n'annonce aucun retour");
                var champ = Fiche().Sections[0];
                AgirFiche("saisir", new { s = champ.S, c = champ.Champs[0].C, valeur = "NORD MARINE HOLDING" });
                Agir("champModifie");
                Agir("basculerEffet", effet);
                var faits = Tache().Faits;
                Rouvrir();
                OuvrirTache();
                Exiger(Tache().Effets[effet].Coche && Tache().Faits == faits && Lu(Fiche()).Contains("NORD MARINE HOLDING") && Lu(Tache()).Contains(Revenue),
                    "tache : rouverte sur des reglages neufs, sa valeur ecrite et son effet coche sont revenus, et elle le dit");
                Agir("tacheRepartir");
                Exiger(!Tache().Effets[effet].Coche && !Lu(Fiche()).Contains("NORD MARINE HOLDING") && Gardees() == 0, "tache : « Repartir à vide » defait ce qui etait commence");
            });

            // ---- 6. UN ONGLET SORTI retrouve sa saisie : sa fenetre a une session neuve.
            Partie("onglet sorti", () =>
            {
                Rouvrir();
                Ouvrir("004176");
                AgirFiche("demanderModification");
                AgirFiche("remplissage", 2);
                AgirFiche("saisir", new { s = 0, c = 0, valeur = "sorti avec son onglet" });
                var sortie = new SessionPlanTravail(null, null, modeFenetreVue: true, vueInitiale: "AFFAIRE:004176");
                sortie.Initialiser();
                var ficheSortie = sortie.Vue().Dossier!.Fiche!.Session;
                Exiger(FicheInformationsDossier.Vue(ficheSortie).Verrou is { EnEdition: true, Brouillon: 1 } && !plan!.PorteUneSaisie && !sortie.PorteUneSaisie,
                    "onglet sorti : sa fenetre retrouve la modification, et rien ne retient plus l'onglet");
                FicheInformationsDossier.Agir(ficheSortie, "saisir", Valeur(new { s = 0, c = 0, valeur = "corrige dans la fenetre" }));
                sortie.Agir("fermerDossier", Valeur(null));
                Exiger(sortie.AffaireFermee, "onglet sorti : son affaire se ferme, la saisie attend");
                sortie.DisposeAsync().AsTask().GetAwaiter().GetResult();
                Agir("accueil");
                _ = plan!.Vue();
                Ouvrir("004176");
                Exiger(Lu(Fiche()).Contains("corrige dans la fenetre"), "onglet ramene : la fenetre principale montre la derniere saisie, pas la sienne d'avant");
                AgirFiche("annulerEdition");
            });

            // ---- 7. LES EDITIONS EN ATTENTE (lot 12) : ce que l'agent y a change se repose sur la file RELUE ; rien ne part tout seul.
            Partie("editions", () =>
            {
                const string Affaire = "2000B00131", Urssaf = "DESTINATAIRE_INSTITUTIONNEL_URSSAF";
                var file = new FauxServeurEditions();
                var relais = new RelaisEditions(file);
                var laBase = new ClientServeur(new Uri("http://faux-serveur/"), relais);
                DossierVue D() => plan!.Vue().Dossier ?? throw new InvalidOperationException("aucune affaire ouverte");
                LigneEdition[] Lignes() => D().Editions;
                string Reprise() => D().EditionsReprise ?? "";
                void OuvrirFile()
                {
                    Agir("ouvrirNumero", Affaire);
                    plan!.EchangeEditions.GetAwaiter().GetResult();
                }
                void Relancer()
                {
                    Rouvrir(editions: laBase);
                    AffairesOuvertes.Relire();
                    AffairesOuvertes.OuvrirDeLaBase(GreffeFile, Affaire, "429460983", "ALEX K");
                    OuvrirFile();
                }
                void Modifier(object geste) => Agir("editionModifier", geste);
                string Contenu() => SaisiesServeur.Lire().SingleOrDefault()?.Contenu ?? "";

                Relancer();
                Exiger(Lignes().Length == 3 && Gardees() == 0 && Reprise() == "", "editions : ouvertes sans rien y toucher, rien n'est garde");
                Modifier(new { ligne = 0, canal = "mel", valeur = "nouveau@greffe.fr" });
                Modifier(new { ligne = 0, canal = "imp", exemplaires = 4 });
                Modifier(new { ligne = 0, canal = "mel", modele = "Jugement" });
                Modifier(new { ligne = 2, canal = "cof", valeur = "3801_PARQUET" });
                Modifier(new { ligne = 2, canal = "imp", valeur = "IMP-GREFFE-02" });
                Modifier(new { ligne = 2, canal = "imp", coche = false });
                Agir("editionAjouterDestinataire", new { destinataire = Urssaf, document = "Certificat d'inscription", code = "CERT_INSC_DEMAT" });
                Agir("editionAjouterDestinataire", new { destinataire = Urssaf, document = "Avis aux creanciers" });
                // Change APRES l'ajout : le serveur cree l'ajout sur l'edition telle qu'en base, avant les changements du meme envoi.
                Modifier(new { ligne = 0, canal = "imp", exemplaires = 6 });
                Exiger(Lignes()[3..].All(e => e.Exemplaires == 1), $"editions : une ligne ajoutee montre ce que le serveur creera, pas les changements de son modele ({string.Join(", ", Lignes()[3..].Select(e => e.Exemplaires))})");
                Modifier(new { ligne = 0, canal = "imp", exemplaires = 4 });
                Agir("editionSupprimer", new { ligne = 0 });
                var laissees = Lu(Lignes());
                Exiger(SaisiesServeur.Lire() is [{ Ecran: "AFFAIRE_EDITIONS", Contexte: Affaire }], "editions : une seule ligne gardee, au nom de l'affaire");
                Exiger(!Contenu().Contains("SIVERA") && !Contenu().Contains("SERRANO") && !Contenu().Contains("Avis aux") && !Contenu().Contains("URSSAF Rh") && !Contenu().Contains("19 Mars")
                       && !Contenu().Contains(":102") && Contenu().Contains(Urssaf) && Contenu().Contains("jc@greffe.fr"),
                    $"editions : ni copie de la file ni fiche de destinataire, les seuls champs changes et leur valeur d'avant ({Contenu()})");
                Relancer();
                Exiger(Lu(Lignes()) == laissees, $"editions : programme rouvert, la file relue porte tout ce que l'agent avait change, case par case ({string.Join(" / ", Lignes().Select(e => $"{e.Destinataire} x{e.Exemplaires} {e.Detail?.Courriel}{(e.Retiree ? " retiree" : "")}"))})");
                Exiger(Reprise().Contains(Revenue) && !Reprise().Contains("a changé") && file.Envois.Count == 0, $"editions : l'agent lit qu'elles sont revenues, rien n'est parti ({Reprise()})");
                Agir("editionRetablir", new { ligne = 0 });
                Exiger(Lignes()[0] is { Retiree: false, Exemplaires: 4, Detail.Courriel: "nouveau@greffe.fr" }, "editions : la ligne retiree revenue se retablit avec ses changements");
                Agir("editionSupprimer", new { ligne = 4 });
                Relancer();
                Exiger(Lignes() is [_, _, _, { Nouvelle: true, NomDocument: "Certificat d'inscription" }], "editions : un ajout retire avant l'envoi n'est plus un changement, il ne revient pas");

                // Un champ remis a sa valeur lue sort de la saisie ; plus aucun changement, plus rien de garde.
                Modifier(new { ligne = 0, canal = "imp", exemplaires = 1 });
                Exiger(Contenu().Length > 0 && !Contenu().Contains("exemplaires"), $"editions : un champ remis a sa valeur lue sort de la saisie ({Contenu()})");
                Modifier(new { ligne = 0, canal = "mel", valeur = " jc@greffe.fr ;" });
                Modifier(new { ligne = 0, canal = "mel", modele = "Info JC ouverture PC" });
                Modifier(new { ligne = 2, canal = "cof", valeur = "3801_MANDATAIRE" });
                Modifier(new { ligne = 2, canal = "imp", valeur = @"\\srv-print\IMP2" });
                Exiger(Gardees() == 1, "editions : il reste l'ajout");
                Agir("editionSupprimer", new { ligne = 3 });
                Exiger(Gardees() == 0 && Reprise() == "", $"editions : plus aucun changement, plus rien de garde ni d'annonce ({Reprise()})");

                // Un collegue a change le meme champ ; une edition partie, une case figee, un destinataire et un document qui ne sont plus proposes.
                Relancer();
                Modifier(new { ligne = 0, canal = "mel", valeur = "agent@greffe.fr" });
                Modifier(new { ligne = 0, canal = "imp", exemplaires = 4 });
                Modifier(new { ligne = 2, canal = "imp", exemplaires = 7 });
                relais.Relue = f => f with { Lignes = [f.Lignes[0] with { Courriel = f.Lignes[0].Courriel with { Cible = "collegue@greffe.fr" } }, .. f.Lignes[1..]] };
                Relancer();
                Exiger(Lignes()[0] is { Detail.Courriel: "agent@greffe.fr", Exemplaires: 4 } && Reprise().Contains("a changé entre-temps") && Reprise().Contains("jc@greffe.fr")
                       && Reprise().Contains("collegue@greffe.fr") && Reprise().Contains("SIVERA"),
                    $"editions : le meme champ change par un collegue est dit, la valeur de l'agent reste proposee ({Reprise()})");
                relais.Relue = f => f with { Lignes = [f.Lignes[0] with { Impression = f.Lignes[0].Impression with { Exemplaires = 4 } }, .. f.Lignes[1..]] };
                Relancer();
                Exiger(Reprise().Contains("y est déjà") && !Reprise().Contains("a changé"), $"editions : une valeur que la file porte deja est dite ({Reprise()})");
                relais.Relue = f => f with { Lignes = [f.Lignes[0] with { Courriel = f.Lignes[0].Courriel with { Modifiable = false } }, f.Lignes[1]] };
                Relancer();
                Exiger(Lignes() is [{ Detail.Courriel: "jc@greffe.fr", Exemplaires: 4 }, _] && Reprise().Contains("103") && Reprise().Contains("n’est plus en attente")
                       && Reprise().Contains("Non modifiable dans la phase"),
                    $"editions : une edition partie et une case figee sont dites, pas reposees ({Reprise()})");
                Exiger(Contenu().Contains("103"), "editions : ce qui n'est pas repose reste garde tant que l'agent n'a rien change");
                relais.Relue = null;
                Agir("editionsRepartir");
                Agir("editionAjouterDestinataire", new { destinataire = Urssaf, document = "Avis aux creanciers" });
                Agir("editionAjouterDestinataire", new { destinataire = "DOCUMENT_INTERNE", document = "Certificat d'inscription", code = "CERT_INSC" });
                Agir("editionSupprimer", new { ligne = 0 });
                relais.Relue = f => f with { DestinatairesProposables = [.. f.DestinatairesProposables!.Where(x => x.Id != Urssaf)], DocumentsProposables = [], Lignes = f.Lignes[1..] };
                Relancer();
                Exiger(Lignes().Length == 2 && Lignes().All(e => e is { Nouvelle: false, Retiree: false }) && Reprise().Contains("n’est plus proposé") && Reprise().Contains("CERT_INSC")
                       && Reprise().Contains("101") && Reprise().Contains("n’a pas pu être reposée"),
                    $"editions : destinataire et document qui ne sont plus proposes, retrait d'une edition partie : dits, rien d'invente ({Reprise()})");
                relais.Relue = f => f with { Lignes = [f.Lignes[0] with { Supprimable = false, MotifNonSupprimable = "Déposée au coffre." }, .. f.Lignes[1..]] };
                Relancer();
                Exiger(!Lignes()[0].Retiree && Reprise().Contains("Déposée au coffre") && Lignes().Length == 5, $"editions : une edition qui ne se retire plus le dit ({Reprise()})");

                // La file ne se lit pas : la saisie attend, l'agent le sait, elle revient a la lecture suivante.
                relais.Relue = null;
                relais.Panne = true;
                Relancer();
                Exiger(Lignes().Length == 0 && Reprise().Contains("attend") && Gardees() == 1, $"editions : file illisible, la saisie attend et le dit ({Reprise()})");
                relais.Panne = false;
                OuvrirFile();
                Exiger(Lignes() is [{ Retiree: true }, _, _, _, _] && Reprise().Contains(Revenue), "editions : la file relue, elle revient");

                // « Repartir à vide ».
                Agir("editionsRepartir");
                Exiger(Lignes() is [{ Retiree: false }, _, _] && Gardees() == 0 && Reprise() == "", "editions : « Repartir à vide » rend la file telle que lue et n'en garde rien");
                Relancer();
                Exiger(Reprise() == "" && file.Envois.Count == 0, "editions : rien ne revient ensuite, et rien n'est parti");

                // Une autre fenetre a la meme affaire : le depot fait foi.
                Modifier(new { ligne = 0, canal = "imp", exemplaires = 4 });
                Agir("ouvrirNumero", "004176");
                if (SaisiesServeur.Lire() is [var autre]) SaisiesServeur.Deposer("autre", autre.Ecran, autre.Contexte, autre.Contenu.Replace("\"4\"", "\"6\""), true);
                OuvrirFile();
                Exiger(Lignes()[0].Exemplaires == 6, "editions : l'affaire reprise montre la derniere saisie, meme faite dans une autre fenetre");

                // Envoyer : un refus garde, un envoi reussi efface.
                file.Refus = "Refus du serveur.";
                Agir("editionsValider");
                plan!.EchangeEditions.GetAwaiter().GetResult();
                Relancer();
                Exiger(file.Envois.Count == 1 && Lignes()[0].Exemplaires == 6 && Reprise().Contains(Revenue) && !Reprise().Contains("sans réponse"), $"editions : refusees par le serveur, elles restent a corriger ({Reprise()})");
                file.Refus = null;
                Agir("editionsValider");
                plan!.EchangeEditions.GetAwaiter().GetResult();
                Exiger(file.Envois.Count == 2 && Gardees() == 0 && Reprise() == "" && Lignes()[0].Exemplaires == 6, "editions : envoyees par l'agent, elles ne sont plus gardees");

                // Parties, puis le programme meurt avant la reponse : l'agent est prevenu, rien n'est rejoue.
                Modifier(new { ligne = 0, canal = "imp", exemplaires = 9 });
                Agir("editionAjouterDestinataire", new { destinataire = Urssaf, document = "Avis aux creanciers" });
                relais.Retenue = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
                Agir("editionsValider");
                var enVol = plan!.EchangeEditions;
                var lePremier = plan;
                plan = null;
                relais.Recu.Task.GetAwaiter().GetResult();
                Relancer();
                Exiger(file.Envois.Count == 3 && Reprise().Contains("sans réponse") && Reprise().Contains("y est déjà") && Reprise().Contains("a déjà ce document") && Lignes().Length == 4,
                    $"editions : parties sans reponse, l'agent est averti ; ce que la file porte deja n'est pas remis ({Reprise()})");
                Modifier(new { ligne = 0, canal = "imp", exemplaires = 8 });
                Relancer();
                Exiger(Reprise().Contains("sans réponse") && file.Envois.Count == 3, $"editions : un changement de plus n'efface pas l'avertissement ({Reprise()})");
                relais.Retenue.SetResult();
                enVol.GetAwaiter().GetResult();
                lePremier.DisposeAsync().AsTask().GetAwaiter().GetResult();
                relais.Retenue = null;
                Agir("editionsRepartir");

                // La demonstration : comme avant, en memoire, sans rien garder ni annoncer.
                Rouvrir();
                Ouvrir("004176");
                var rang = Array.FindIndex(Lignes(), e => !e.EstGroupe);
                Modifier(new { ligne = rang, canal = "imp", exemplaires = 5 });
                Ouvrir("004151");
                Ouvrir("004176");
                Exiger(Lignes()[rang].Exemplaires == 5 && Gardees() == 0 && Reprise() == "", "editions : la demonstration tient en memoire, comme avant");
                AffairesOuvertes.Oublier();
            });
        }
        finally
        {
            plan?.DisposeAsync().AsTask().GetAwaiter().GetResult();
            Environment.SetEnvironmentVariable("RIGV3_ETAT", avant);
            foreach (var f in reglages) File.Delete(f);
        }
    }

    /// <summary>Devant la fausse file (Program.cs) : change ce qu'une lecture rend, la coupe, ou retient la reponse d'un envoi deja recu.</summary>
    private sealed class RelaisEditions(HttpMessageHandler file) : DelegatingHandler(file)
    {
        private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);
        public Func<EditionsAttenteLues, EditionsAttenteLues>? Relue;
        public bool Panne;
        public TaskCompletionSource? Retenue;
        public TaskCompletionSource Recu { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage requete, CancellationToken ct)
        {
            if (Panne) throw new HttpRequestException("panne");
            var reponse = await base.SendAsync(requete, ct);
            if (!requete.RequestUri!.AbsolutePath.EndsWith("/editions-attente", StringComparison.Ordinal)) return reponse;
            if (requete.Method == HttpMethod.Post && Retenue is { } retenue)
            {
                Recu.TrySetResult();
                await retenue.Task;
            }
            else if (requete.Method == HttpMethod.Get && Relue is { } relue && reponse.IsSuccessStatusCode)
                reponse.Content = new StringContent(JsonSerializer.Serialize(relue(JsonSerializer.Deserialize<EditionsAttenteLues>(await reponse.Content.ReadAsStringAsync(ct), Json)!), Json),
                    Encoding.UTF8, "application/json");
            return reponse;
        }
    }

    /// <summary>Un greffe d'un seul dossier (ZEIT), dont les informations se corrigent et se verrouillent, et qui ecrit des courriers.</summary>
    private sealed class FauxGreffe : HttpMessageHandler
    {
        public const int IdDossier = 182769;
        private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);
        public string Immatriculation = "03/01/2022", Version = "v1", Designation = "ZEIT";
        public bool Attente, DirigeantParti;
        public string? RefusCourrier;
        public TaskCompletionSource? Retenue;
        public List<GesteDossier> Gestes { get; } = [];
        public List<DemandeCourrier> Courriers { get; } = [];

        public void Remettre()
        {
            (Immatriculation, Version, Designation, Attente, DirigeantParti, RefusCourrier) = ("03/01/2022", "v1", "ZEIT", false, false, null);
            Gestes.Clear();
            Courriers.Clear();
        }

        private InformationsDossierDemande Informations()
        {
            var blocs = InformationsDossier.Sections.Select(s => new BlocInformationsLu(s.Table, s.Table switch
            {
                "DOSSIER_RCS" => [new(IdDossier, "", new() { [DateImmat] = Immatriculation })],
                "DIRIGEANT" when !DirigeantParti => [new(30, "Président — GAY Clémentine", new() { ["DATE_ENTREE"] = "03/01/2022" })],
                _ => [],
            })).ToArray();
            var demande = Attente ? new DemandeDossier(77, "un.collegue", "un.chef", [new($"DOSSIER_RCS[{IdDossier}].{DateImmat}", Immatriculation, "12/01/2022")], false) : null;
            return new(new(IdDossier, Dossier8, blocs),
                new(Version, [$"DOSSIER_RCS[{IdDossier}].{DateImmat}", "DIRIGEANT[30].DATE_ENTREE"], demande, ""));
        }

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage requete, CancellationToken ct)
        {
            var chemin = Uri.UnescapeDataString(requete.RequestUri!.AbsolutePath);
            HttpResponseMessage Rendre<T>(T valeur, HttpStatusCode code = HttpStatusCode.OK)
                => new(code) { Content = new StringContent(JsonSerializer.Serialize(valeur, Json), Encoding.UTF8, "application/json") };
            async Task<T> Corps<T>() => JsonSerializer.Deserialize<T>(await requete.Content!.ReadAsStringAsync(ct), Json)!;
            var poste = requete.Method == HttpMethod.Post;
            if (chemin == RoutesDossier.Pour(GreffeFile, Dossier8))
                return Rendre(new DossierDemande(new(IdDossier, Dossier8, "908738420", Designation, false,
                    new("SAS", "", "", "Personne Morale", "3 Rue Blanc Fontaine 38000 GRENOBLE", "", null, null, null, null), new(new("Greffe", "Grenoble", ""), "RCS", false), [])));
            if (chemin == RoutesInformationsDossier.Pour(GreffeFile, Dossier8))
            {
                if (poste) { Gestes.Add(await Corps<GesteDossier>()); Attente = true; }
                return Rendre(Informations());
            }
            if (chemin == RoutesCourriers.EcrirePour(GreffeFile) && poste)
            {
                Courriers.Add(await Corps<DemandeCourrier>());
                if (Retenue is { } retenue) await retenue.Task;
                return RefusCourrier is { } motif ? Rendre(new ResultatGeste(false, motif), HttpStatusCode.UnprocessableEntity)
                    : Rendre(new ResultatGeste(true, "Courrier écrit.") { Editions = [new("Courrier", "ZEIT", "", "") { IdEdition = 12 }] });
            }
            if (chemin == RoutesCourriers.Modeles.Replace("{greffe}", GreffeFile))
                return Rendre(new CourriersProposes(RoutesCourriers.EntiteDossierRcs, IdDossier.ToString(), Dossier8 + " " + Designation,
                    [new("COURRIER_DIV", "Courrier Divers RCS", "COURRIER_DIV", true, true, null), new(RoutesCourriers.CodeCourrierVide, "Courrier vide", "COURRIER", false, false, null)], [new("COURRIER_RCS", "Courrier du registre")]));
            return new HttpResponseMessage(HttpStatusCode.NotFound);
        }
    }
}
