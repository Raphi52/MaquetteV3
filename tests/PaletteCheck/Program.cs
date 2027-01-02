using System.IO;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Text.Json;
using RigV3.Contrats.EcransGeneres;
using RigV3.Contrats.Socle;
using RigV3Desktop;
using RigV3Desktop.Pont;

// LA PALETTE Ctrl K JOUEE PAR SES GESTES (19/11/2026, /draft « Page Recherche »,
// conv-2018, propositions 3 « Mon travail » et 6 « Pieces » du tour 3).
//
// Le banc joue les gestes comme la page les remonte (SessionPlanTravail.Agir)
// et lit la VUE rendue (Vue().Palette) : le plus urgent d'abord, qui s'en
// occupe, le delai, l'activite, le filtre « A moi », « Me l'attribuer » (vu
// aussi par l'ecran Demandes), la recherche dans le texte des pieces (accents
// ignores, domaines du login respectes), les annonces, hors du greffe, le
// SIREN inconnu, Echap, et les ouvertures.

internal static class Programme
{
    private static readonly List<string> Echecs = new();

    private static void Exiger(bool ok, string quoi)
    {
        Console.WriteLine((ok ? "OK   " : "ECHEC") + " : " + quoi);
        if (!ok) Echecs.Add(quoi);
    }

    private static JsonElement Valeur(object? v) => JsonSerializer.SerializeToElement(v);

    private static int Main()
    {
        // Bac a sable : JAMAIS l'etat reel de l'utilisateur.
        var etatAvant = Environment.GetEnvironmentVariable("RIGV3_ETAT");
        var etatBanc = Path.Combine(Path.GetTempPath(), "rigv3-palette-" + Guid.NewGuid().ToString("N") + ".json");
        Environment.SetEnvironmentVariable("RIGV3_ETAT", etatBanc);
        try { Jouer(); JouerDossiersDeLaBase(); JouerDossierDUneLigne(); JouerTousLesGreffes(); JouerSansLaDemonstration(); JouerDemandesDeLaBase(); }
        finally
        {
            Environment.SetEnvironmentVariable("RIGV3_ETAT", etatAvant);
            try { File.Delete(etatBanc); } catch (IOException) { }
        }

        Console.WriteLine();
        if (Echecs.Count == 0) { Console.WriteLine("PaletteCheck : tout est vert."); return 0; }
        Console.WriteLine($"PaletteCheck : {Echecs.Count} echec(s).");
        return 1;
    }

    private static void Jouer()
    {
        // --- 0. Les briques de comparaison.
        Exiger(RecherchePalette.Plier("Dépôt 318.552-004") == "DEPOT318552004",
            "le pli retire accents, casse et separateurs");
        Exiger(RecherchePalette.Correspond("transnord bilan", "Dépôt de bilan - TRANSNORD SA")
               && !RecherchePalette.Correspond("transnord actes", "Dépôt de bilan - TRANSNORD SA"),
            "chaque mot tape doit se retrouver dans la ligne");
        Exiger(RecherchePalette.Correspond("318 552 004", "318 552 004")
               && !RecherchePalette.Correspond("552 318", "318 552 004"),
            "des groupes de chiffres tapes a la suite forment un seul numero");
        Exiger(RecherchePalette.Initiales("C. BENIER") == "CB" && RecherchePalette.Initiales("R. VILAIN") == "RV",
            "les initiales d'un agent se lisent sur sa signature");
        Exiger(JeuDemo.Compte("rvilain").Signature == "R. VILAIN",
            "la signature d'un compte est celle de la colonne « Utilisateur » des demandes");
        Exiger(RecherchePalette.SirenTape("552.100.554") == "552 100 554" && RecherchePalette.SirenTape("55210055") is null,
            "un SIREN tape en entier est reconnu, separateurs ignores");

        var plan = new SessionPlanTravail(null, null);
        plan.Initialiser();
        void Agir(string geste, object? valeur = null) => plan.Agir(geste, Valeur(valeur));
        PaletteVue P() => plan.Vue().Palette ?? throw new InvalidOperationException("palette fermee");

        // --- 1. Fermee par defaut ; Ctrl K l'ouvre sur le travail encore ouvert.
        Exiger(plan.Vue().Palette is null, "la palette est fermee a l'ouverture de l'application");
        Agir("paletteOuvrir");
        var p = P();
        Exiger(p.Texte == "" && p.Travail.Length > 0 && p.Travail.All(t => t.Nature is "dem" or "cou"),
            "avant de taper : le travail encore ouvert (demandes en cours, courrier a rattacher)");
        Exiger(p.Actions.Length == 0, "hors affaire : pas de section « Sur ce dossier »");
        Exiger(p.Travail[0] is { Numero: "004151", Etat: "J+11", Ton: "al", Filet: "alerte" }
               && p.Travail[0].Delai == "Délai légal de 7 jours dépassé de 4 jours",
            $"le plus urgent d'abord : 004151 hors delai J+11 en tete ({p.Travail[0].Numero} {p.Travail[0].Etat} · {p.Travail[0].Delai})");
        Exiger(p.Travail[0].EcranLibelle == "Demandes" && !p.Travail.Any(t => t.EcranLibelle.Contains("PROC_")),
            "l'ecran du traitement est nomme par le menu, jamais par son code");
        var urgences = p.Travail.Select(t => t.Ton == "al" ? 0 : 1).ToArray();
        Exiger(urgences.SequenceEqual(urgences.Order()), "les lignes hors delai passent avant les autres");
        Exiger(p.Travail[0].Qui is { Signature: "C. BENIER", Initiales: "CB" } && !p.Travail[0].AMoi && p.Travail[0].Attribuable,
            "chaque ligne dit qui s'en occupe ; une demande d'un autre peut m'etre attribuee");
        Exiger(p.Moi is { Signature: "R. VILAIN", Initiales: "RV", Nom: "Raphael" },
            "la palette sait qui est connecte (le login de l'accueil)");
        var miens = JeuDemo.Demandes.Count(d => d.EnCours && d.Utilisateur == "R. VILAIN");
        Exiger(p.Bilan.HorsDelai == JeuDemo.DemandesHorsDelai().Length && p.Bilan.MAttendent == miens && miens > 0
               && p.Bilan.ArriveesDuJour == JeuDemo.Arrivees.Count(a => a.Instant.Date == JeuDemo.Aujourdhui.Date),
            $"le bilan du jour reprend les memes sources que l'accueil ({p.Bilan.HorsDelai} hors delai, {p.Bilan.MAttendent} m'attendent)");

        // --- 2. « transnord » : tout ce qui touche la societe, l'urgent en tete.
        Agir("paletteTexte", "transnord");
        p = P();
        Exiger(p.Travail.Length >= 4 && p.Travail.All(t => (t.Titre + t.Detail).Contains("TRANSNORD", StringComparison.OrdinalIgnoreCase)),
            $"« transnord » ne rend que ce qui touche TRANSNORD ({p.Travail.Length} lignes)");
        Exiger(p.Travail[0].Numero == "004151" && p.Travail.Select(t => t.Nature).Distinct().Count() >= 3,
            "demandes, affaires, courrier et actes se melangent, le plus urgent d'abord");
        Exiger(p.Travail.Count(t => t.Numero == "J-00931") == 1 && p.Travail.Count(t => t.Numero == "004155") == 1,
            "une affaire qui est aussi une demande n'apparait qu'une fois");
        var activite = p.Travail[0].Activite;
        Exiger(activite.Length == 3 && activite[0] is { Agent: "Raphael", Verbe: "a validé" } && activite.All(a => a.Objet.Contains("004151")),
            "l'activite recente du dossier, la plus recente d'abord");
        Exiger(p.HorsGreffe.Length == 3 && p.HorsGreffe.All(h => h.Sujet == "TRANSNORD SA · 318 552 007"),
            "hors du greffe : FIBEN, interdits de gerer et beneficiaires sont proposes pour la societe");

        // --- 3. Les filtres de « Mon travail ».
        int Nombre(string code) => P().Filtres.Single(f => f.Code == code).Nombre;
        Exiger(Nombre("tout") == P().TravailTrouve && Nombre("moi") == 0 && Nombre("horsDelai") == 1,
            "les filtres comptent ce qu'ils garderaient (Tout, A moi = 0, Hors delai = 1)");
        Agir("paletteFiltre", "horsDelai");
        Exiger(P().Travail.Length == 1 && P().Travail[0].Numero == "004151", "« Hors délai » ne garde que 004151");
        Agir("paletteFiltre", "nimportequoi");
        Exiger(P().Filtre == "tout", "un filtre inconnu retombe sur « Tout »");

        // --- 4. Me l'attribuer : la palette ET l'ecran Demandes le voient.
        Agir("paletteAttribuer", new { numero = "004151", signature = (string?)null });
        p = P();
        var l = p.Travail.Single(t => t.Numero == "004151");
        Exiger(l is { AMoi: true, Attribuable: false, Qui.Initiales: "RV" } && Nombre("moi") == 1,
            "« Me l'attribuer » confie la demande au login courant ; « À moi » la compte");
        var ecran = EcranDemandes.Exemple(new CriteresDemandes("004151", "", "", null, null, [], false, false, 100), []);
        Exiger(ecran.Lignes.Single().Utilisateur == "R. VILAIN",
            "l'ecran Demandes montre le nouvel agent : une seule liste de demandes");
        Agir("paletteAttribuer", new { numero = "004151", signature = "X. INCONNU" });
        Exiger(JeuDemo.Demandes.Single(d => d.Numero == "004151").Utilisateur == "R. VILAIN",
            "une signature qui n'est pas un compte du greffe est refusee");
        Agir("paletteAttribuer", new { numero = "004151", signature = "C. MARTIN" });
        Exiger(P().Travail.Single(t => t.Numero == "004151").Qui is { Nom: "Claire" },
            "« Attribuer a… » confie la demande a un autre compte");

        // --- 5. Le texte des pieces.
        Agir("paletteTexte", "soussigné dupont");
        p = P();
        Exiger(p.Pieces.Length >= 1 && p.Pieces[0] is { Libelle: "Déclaration de non-condamnation", Trouve: "soussigne DUPONT" }
               && p.Pieces[0].Avant.EndsWith("NON-CONDAMNATION · Je ") && p.Pieces[0].Chemin[0] == "Dossier RCS"
               && p.Pieces.Skip(1).All(x => x.Libelle != "Déclaration de non-condamnation"),
            $"le texte des pieces se cherche, accents ignores, la phrase exacte en tete ({string.Join(", ", p.Pieces.Select(x => x.Libelle))})");
        // Recherche assouplie (09/12/2026) : les mots dans le desordre trouvent la piece, chaque mot y est un passage.
        Agir("paletteTexte", "dupont soussigné");
        p = P();
        var desordre = p.Pieces.FirstOrDefault(x => x.Libelle == "Déclaration de non-condamnation");
        Exiger(desordre is { Passages: >= 2 } && desordre.Positions.Length == desordre.Longueurs.Length
               && desordre.Positions.Zip(desordre.Positions.Skip(1)).All(z => z.First < z.Second),
            $"les mots tapes dans le desordre trouvent la piece, chaque mot surligne ({string.Join(", ", p.Pieces.Select(x => $"{x.Libelle}:{x.Passages}"))})");
        Agir("paletteTexte", "dupont zzzinconnu");
        Exiger(P().Pieces.Length == 0, "un mot absent de la piece l'ecarte : chaque mot doit s'y trouver");
        Agir("paletteTexte", "dupont");
        p = P();
        Exiger(p.Pieces.Any(x => x.Libelle == "Liste des souscripteurs") && p.Pieces.All(x => x.Trouve.Equals("DUPONT", StringComparison.OrdinalIgnoreCase)),
            "chaque piece montre le passage trouve, ecrit comme dans la piece");
        Exiger(p.DossierDesPieces == "2026B01067 AMIENS BILLARDS",
            $"la palette dit dans quel dossier elle a cherche ({p.DossierDesPieces})");
        Agir("paletteTexte", "bodacc");
        Exiger(P().Pieces.Any(x => x is { Libelle: "Avis BODACC - immatriculation", Annonce: true }),
            "un avis BODACC est reconnu comme une annonce");
        Agir("paletteTexte", "du");
        Exiger(P().Pieces.Length == 0, "moins de trois caracteres : le texte des pieces n'est pas cherche");

        // --- 6. Les domaines du login : une piece qu'on ne peut pas ouvrir ne se cherche pas.
        plan.SurGesteAccueil(new GesteIle("login", Valeur("pjudic")));
        Agir("paletteTexte", "dupont");
        Exiger(P().Pieces.Length == 0 && P().Moi.Signature == "P. JUDIC",
            "un login sans le domaine RCS ne trouve pas le texte des pieces du RCS");
        plan.SurGesteAccueil(new GesteIle("login", Valeur("cmartin")));
        Agir("paletteTexte", "004151");
        var aCmartin = P().Travail.First(t => t.Numero == "004151");
        Exiger(aCmartin.AMoi && aCmartin.Activite.All(a => a.Agent == "Claire"),
            "un redacteur ne voit que ses propres gestes dans l'activite (comme la tuile Activite)");
        plan.SurGesteAccueil(new GesteIle("login", Valeur("rvilain")));

        // --- 7. SIREN inconnu : ouvrir un dossier, chercher hors du greffe.
        Agir("paletteTexte", "552 100 554");
        p = P();
        Exiger(p.Travail.Length == 0 && p.SirenInconnu == "552 100 554" && p.HorsGreffe.All(h => h.Sujet == "552 100 554"),
            "un SIREN sans resultat propose d'ouvrir un dossier et de chercher hors du greffe");
        Agir("paletteAller", new { nature = "siren", cle = "552 100 554" });
        var vue = plan.Vue();
        // L'ecran s'ouvre dans son propre onglet (03/12/2026), meme range dans l'operation « Formalités ».
        Exiger(vue.Palette is null && vue.Proc is { Code: "OUVERTURE_DOSSIER" } && vue.Proc.Ecran.SirenDemande == "552 100 554",
            $"« Ouvrir un dossier pour ce SIREN » ferme la palette et ouvre l'ecran, SIREN rempli ({vue.Proc?.Code})");

        // --- 8. Ouvrir une piece : l'affaire s'ouvre, depliee sur la piece.
        Agir("paletteOuvrir");
        Exiger(P().Texte == "", "Ctrl K repart d'une saisie vide");
        Agir("paletteTexte", "souscripteurs");
        var piece = P().Pieces.First();
        Agir("palettePiece", piece.Chemin);
        vue = plan.Vue();
        Exiger(vue.Palette is null && vue.Dossier is { Numero: "2026B01067" } && vue.Dossier.Apercu?.Apercu?.Libelle == piece.Libelle,
            "ouvrir une piece ouvre son affaire avec la piece a l'apercu");

        // --- 8 bis. La pastille « Ctrl K » de la recherche de l'accueil ouvre la palette.
        plan.SurGesteAccueil(new GesteIle("palette", Valeur(null)));
        Exiger(plan.Vue().Palette is { Texte: "", Ancree: true },
            "la barre de l'accueil ouvre la palette ACCROCHEE : sa liste deroulante");
        Agir("paletteFermer");
        Exiger(plan.Vue().Palette is null, "la palette se ferme");
        Agir("paletteOuvrir");
        Exiger(plan.Vue() is { Palette.Ancree: false, Dossier: not null },
            "Ctrl K par-dessus une affaire ouverte : la palette flotte au milieu");
        Agir("paletteFermer");

        // --- 9. Echap ferme la palette d'abord, l'affaire ensuite.
        Agir("paletteOuvrir");
        Agir("echap");
        vue = plan.Vue();
        Exiger(vue.Palette is null && vue.Dossier is not null, "Echap ferme la palette sans fermer l'affaire dessous");
        Agir("echap");
        Exiger(plan.Vue().Dossier is null, "un second Echap ferme l'affaire");

        // --- 10. Ouvrir une demande depuis la palette.
        Agir("paletteOuvrir");
        Agir("paletteAller", new { nature = "dem", cle = "004176" });
        vue = plan.Vue();
        Exiger(vue.Palette is null && vue.Dossier is { Numero: "004176" }, "Entree sur une demande ouvre son dossier");

        // --- 10 bis. « SUR CE DOSSIER » (plan « Vue du dossier = coeur des actions », lot 5) :
        // sur l'affaire ouverte, ses actions viennent en tete, filtrees par ce qui est tape,
        // et Entree en joue une par le geste de la barre (« actionDossier »).
        var barre = vue.Dossier!.Actions.SelectMany(v => v.Actions).Select(a => a.Code).ToArray();
        Agir("paletteOuvrir");
        p = P();
        Exiger(barre.Length > 0 && p.Actions.Select(a => a.Code).SequenceEqual(barre),
            $"rien de tape : toutes les actions de la barre de 004176, dans son ordre ({string.Join(", ", p.Actions.Select(a => a.Code))})");
        Agir("paletteTexte", "fac");
        p = P();
        Exiger(p.Actions.Length > 0 && p.Actions[0] is { Code: "factures", Libelle: "Factures", Verbe: "Facturer", Touche: "F", Ecran: true, Copie: null },
            $"« fac » : Factures en tete, avec son verbe et sa lettre ({string.Join(", ", p.Actions.Select(a => a.Libelle))})");
        Exiger(p.Actions.Select(a => a.Code).SequenceEqual(["factures", "encaissements"]),
            "le libelle passe avant le verbe : Encaissements suit, trouve par « Facturer »");
        Agir("paletteTexte", "kbis");
        Exiger(P().Actions.Select(a => a.Code).SequenceEqual(["kbis", "imprimerKbis"]),
            "« kbis » : les deux actions du Kbis, dans l'ordre de la barre");
        Agir("paletteTexte", "copier siren");
        Exiger(P().Actions is [{ Code: "copierSiren", Copie: "812 445 906", Ecran: false }],
            "une action de copie porte le texte a copier (jouee par la page)");
        Agir("paletteTexte", "zzz");
        Exiger(P().Actions.Length == 0, "rien ne repond : pas de section « Sur ce dossier »");
        Agir("paletteTexte", "fac");
        Agir("actionDossier", P().Actions[0].Code);
        vue = plan.Vue();
        Exiger(vue.Palette is null && vue.Proc is { Code: "PROC_FACTURE" } && vue.Proc.Ecran.Dossier is { Numero: "004176" },
            "Entree sur « Factures » : la palette se ferme, l'ecran Factures s'ouvre pour 004176");
        Agir("paletteOuvrir");
        Exiger(P().Actions.Length == 0 && P().Travail.Length > 0,
            "sur un ecran, meme ouvert depuis l'affaire : la palette d'avant, sans « Sur ce dossier »");
        Agir("paletteFermer");
        Agir("retourDossier");
        Exiger(plan.Vue().Dossier is { Numero: "004176" }, "la puce « ← Dossier » ramene a l'affaire");
        Agir("paletteOuvrir");
        Agir("paletteTexte", "kbis");
        Agir("actionDossier", "kbis");
        vue = plan.Vue();
        Exiger(vue.Palette is null && vue.Dossier?.Apercu?.Apercu?.Libelle == ArbreDemo.LibelleKbisAJour,
            "une action locale jouee depuis la palette la ferme : le Kbis a jour s'affiche dans la page");

        Agir("paletteOuvrir");
        Agir("paletteAller", new { nature = "ecran", cle = "BODACC" });
        Exiger(plan.Vue().Proc is { Code: "BODACC" }, "une annonce ouvre l'ecran BODACC");

        // --- 11. La BARRE de l'accueil est la porte de la palette (19/11/2026) :
        // la lettre tapee y part, et la palette trouve ce que l'ancienne liste
        // trouvait -- les ecrans du menu, les elements de l'arbre.
        // fix-ok: « trans » trouvait les deux tant que peu d'ecrans le portaient ; « Transférer des inscriptions » a pris la place des Teletransmissions dans la courte liste.
        plan.SurGesteAccueil(new GesteIle("palette", Valeur("trans")));
        p = P();
        Exiger(p.Texte == "trans" && p.Ecrans.Any(e => e.Code == "PROC_TRA_INS") && p.Travail.Any(t => t.Numero == "004151"),
            "une frappe dans la barre de l'accueil ouvre la palette avec ce texte : ecrans du menu et travail");
        Agir("paletteTexte", "teletrans");
        Exiger(P().Ecrans.Any(e => e is { Code: "PROC_TELETRANS", Libelle: "Télétransmissions (EDI)" }), "« teletrans » trouve les Teletransmissions");
        Agir("paletteTexte", "2024 0141");
        p = P();
        var depot = p.Elements.FirstOrDefault(e => e.Libelle == "Dépôt n 2024/0141");
        Exiger(depot is { Piece: false, Lieu: "Dépôts d'actes" } && depot.Chemin[0] == "Dossier RCS",
            $"un n° de depot trouve son dossier dans l'arbre, separateurs ignores ({string.Join(", ", p.Elements.Select(e => e.Libelle))})");
        Agir("paletteTexte", "bail commercial");
        p = P();
        Exiger(p.Pieces.Any(x => x.Libelle == "Bail commercial") && p.Elements.All(e => e.Libelle != "Bail commercial"),
            "une piece trouvee par son libelle ET son texte ne s'affiche qu'une fois, avec son passage");
        plan.SurGesteAccueil(new GesteIle("login", Valeur("pjudic")));
        Agir("paletteTexte", "2024 0141");
        Exiger(P().Elements.Length == 0, "un login sans le domaine RCS ne trouve pas les elements de la branche RCS");
        plan.SurGesteAccueil(new GesteIle("login", Valeur("rvilain")));
        Agir("paletteTexte", "2024 0141");
        Agir("palettePiece", P().Elements.First(e => e.Libelle == "Dépôt n 2024/0141").Chemin);
        vue = plan.Vue();
        Exiger(vue.Palette is null && vue.Dossier is { Numero: "2026B01067" },
            "Entree sur un element de l'arbre ouvre son affaire");
        Agir("echap");
        Agir("paletteOuvrir");
        Agir("paletteTexte", "facture");
        Agir("paletteAller", new { nature = "ecran", cle = P().Ecrans.First().Code });
        Exiger(plan.Vue().Proc is { Libelle: var lib } && lib.Contains("Facture", StringComparison.OrdinalIgnoreCase),
            "Entree sur un ecran du menu l'ouvre");

        // --- 12 bis. Ctrl K trouve TOUT le menu par son libelle, pas seulement les ecrans du
        // plan de travail (Groupes). « Correction d'instance » et « Mentions en marge » ne sont qu'au
        // menu. Le filtre de profil vaut aussi pour le menu : PROC_XAFF est reserve au
        // judiciaire, donc un login RCS seul ne le trouve pas. Un ecran present dans les deux
        // sources ne sort qu'une fois (« Commandes web »). (Mandataires et Tables de reference, les
        // exemples d'avant, sont retires de la V3 le 03/12/2026.)
        Agir("paletteOuvrir");
        Agir("paletteTexte", "Correction d'instance");
        Exiger(P().Ecrans.Any(e => e is { Code: "PROC_XAFF", Libelle: "Correction d'instance" }),
            "Ctrl K « Correction d'instance » trouve l'ecran du menu par son libelle");
        Agir("paletteTexte", "Mentions en marge");
        Exiger(P().Ecrans.Any(e => e.Code == "PROC_MMA"),
            "Ctrl K « Mentions en marge » trouve l'ecran du menu par son libelle");
        // LES MOTS DU GREFFIER (MenuAccueil.MotsDuGreffier, lot 9 du plan-502d009e, 31/12/2026) : aucun nom d'ecran ne porte « gage » ni « crédit-bail ».
        foreach (var mot in new[] { "nantissement", "crédit-bail", "credit bail", "gage", "privilège", "nantis" })
        {
            Agir("paletteTexte", mot);
            Exiger(P().Ecrans.Take(2).Select(e => e.Code).SequenceEqual(["PROC_CINS", "PROC_RECHERCHE_INSCRIPTIONS"]),
                $"Ctrl K « {mot} » propose d'abord la saisie puis la recherche d'une inscription ({string.Join(", ", P().Ecrans.Select(e => e.Code))})");
        }
        Agir("paletteTexte", "mainlevée");
        Exiger(P().Ecrans.FirstOrDefault()?.Code == "PROC_RADINS", "Ctrl K « mainlevée » ouvre la radiation");
        Agir("paletteTexte", "ga");
        Exiger(!P().Ecrans.Any(e => e.Code == "PROC_CINS"), "jumeau : deux lettres ne suffisent pas a un mot du greffier");
        Agir("paletteTexte", "Commandes web");
        Exiger(P().Ecrans.Count(e => e.Code == "PROC_COMMANDES_WEB") == 1,
            "Ctrl K « Commandes web » reste trouve, et une seule fois");
        Agir("paletteFermer");
        plan.SurGesteAccueil(new GesteIle("login", Valeur("cmartin")));
        Agir("paletteOuvrir");
        Agir("paletteTexte", "Correction d'instance");
        Exiger(!P().Ecrans.Any(e => e.Code == "PROC_XAFF"),
            "un login RCS seul ne trouve pas un ecran reserve au judiciaire : le filtre du profil vaut pour le menu");
        Agir("paletteFermer");
        plan.SurGesteAccueil(new GesteIle("login", Valeur("rvilain")));
        Agir("paletteOuvrir");
        Agir("paletteTexte", "Correction d'instance");
        Agir("paletteAller", new { nature = "ecran", cle = "PROC_XAFF" });
        // La palette ouvre un ecran du menu dans son propre ecran, comme le menu.
        Exiger(plan.Vue().Proc is { Code: "PROC_XAFF", Libelle: "Correction d'instance" },
            $"Entree sur « Correction d'instance » l'ouvre dans son propre ecran ({plan.Vue().Proc?.Code})");

        // --- 12 ter. Ctrl K trouve le menu par son libelle, et Entree ouvre le premier ecran.
        // fix-ok: Pont/PlanTravail.cs TraitementsPour : les Groupes passaient avant le menu, sans
        // rang, puis Take(4). Mesure par ce banc avant correction : 5 libelles du menu n'etaient pas
        // en tete (Requisitions, Redaction, Archivage, Clients, Fiche client) et « EDI » (EDI RPVA, EDI RPJC, retires
        // depuis) ne faisait pas figurer les deux ecrans du menu qui commencent par ce mot.
        // Mesure sur TOUTES les entrees visibles du menu, pas sur un echantillon, et sur les ecrans hors operation
        // (02/12/2026) : hors du menu, la palette est leur seul chemin.
        Agir("accueil");
        Agir("paletteOuvrir");
        var sansLibelle = new List<string>();
        var pasEnTete = new List<string>();
        foreach (var entree in MenuAccueil.Moments.SelectMany(m => m.Sous).SelectMany(s => s.Entrees).Concat(MenuAccueil.HorsOperations))
        {
            if (!PerimetreProfil.Visible(entree.Code, JeuDemo.Compte("rvilain").Domaines)) continue;
            Agir("paletteTexte", entree.Libelle);
            var liste = P().Ecrans;
            if (!liste.Any(e => e.Code == entree.Code)) sansLibelle.Add($"{entree.Libelle} ({entree.Code})");
            // Deux entrees du menu peuvent porter le meme libelle (« Encaissements ») : la premiere
            // ligne doit porter le libelle tape, pas forcement ce code-la.
            else if (RecherchePalette.Plier(liste[0].Libelle) != RecherchePalette.Plier(entree.Libelle))
                pasEnTete.Add($"{entree.Libelle} (d'abord : {liste[0].Libelle})");
        }
        Exiger(sansLibelle.Count == 0,
            $"chaque entree du menu visible se trouve par son libelle ({sansLibelle.Count} absente(s) : {string.Join(", ", sansLibelle)})");
        Exiger(pasEnTete.Count == 0,
            $"tape en entier, un libelle du menu sort en tete : Entree l'ouvre ({pasEnTete.Count} hors tete : {string.Join(", ", pasEnTete)})");

        // Un mot tape qui COMMENCE deux libelles du menu les fait figurer tous les deux (la limite
        // de 4 ne coupe qu'au-dela) : « Relances » commence « Relances comptes annuels » et « Relances beneficiaires ».
        Agir("paletteTexte", "Relances");
        Exiger(P().Ecrans.Any(e => e.Code == "PROC_DCA_RELANCE") && P().Ecrans.Any(e => e.Code == "PROC_DBE_RELANCE"),
            "« Relances » fait figurer les deux libelles du menu qui commencent par ce mot, pas seulement les ecrans du plan qui le contiennent");
        Agir("paletteFermer");

        // --- 12. Ctrl K SUR L'ACCUEIL : la liste deroulante de sa barre ; sur un
        // ecran, la palette flotte au milieu.
        Agir("accueil");
        Exiger(plan.Vue() is { Proc: null, Dossier: null, Accueil: not null }, "la maison ramene a l'accueil");
        Agir("paletteOuvrir");
        Exiger(plan.Vue().Palette is { Ancree: true, Texte: "", Actions.Length: 0 },
            "Ctrl K sur l'accueil deroule la palette sous la barre, comme un clic dans la barre (sans « Sur ce dossier »)");
        Agir("paletteFermer");
        Agir("ouvrirCode", "BODACC");
        Agir("paletteOuvrir");
        Exiger(plan.Vue() is { Palette.Ancree: false, Proc.Code: "BODACC" },
            "Ctrl K sur un ecran ouvre la palette au milieu");
        Agir("paletteFermer");

        // --- 13. « Ouvrir en page » : la meme recherche dans un onglet, avec la liseuse
        // (/draft tour 4, proposition 4 « Lecteur »).
        Agir("accueil");
        Agir("paletteOuvrir");
        Agir("paletteTexte", "dupont");
        Agir("paletteEnPage");
        vue = plan.Vue();
        var page = vue.Proc?.Ecran.Recherche;
        Exiger(vue.Palette is null && vue.Proc is { Code: "RECHERCHE", Libelle: "Recherche" } && page is { Texte: "dupont" },
            "« Ouvrir en page » ferme la palette et ouvre l'onglet Recherche sur le meme texte");
        Exiger(page!.Pieces.Length >= 2 && page.Pieces.All(x => x.Positions.Length == x.Passages && x.Longueurs.All(l => l == 6)
               && x.Positions.Select((i, k) => x.Texte.Substring(i, x.Longueurs[k])).All(t => t.Equals("DUPONT", StringComparison.OrdinalIgnoreCase))),
            "chaque piece porte son texte entier et la place exacte de CHAQUE passage, pour la liseuse");
        var decl = page.Pieces.First(x => x.Libelle == "Déclaration de non-condamnation");
        Agir("rechercheTexte", "soussigné dupont");
        page = plan.Vue().Proc!.Ecran.Recherche!;
        var d2 = page.Pieces.Single(x => x.Libelle == decl.Libelle);
        Exiger(page.Texte == "soussigné dupont" && d2.Texte.Substring(d2.Positions[0], d2.Longueurs[0]) == "soussigne DUPONT",
            "la barre de la page cherche a son tour, accents ignores, passage exact");
        Agir("palettePiece", d2.Chemin);
        vue = plan.Vue();
        Exiger(vue.Dossier is { Numero: "2026B01067" } && vue.Dossier.Apercu?.Apercu?.Libelle == decl.Libelle,
            "« Ouvrir la pièce » ouvre son affaire avec la piece a l'apercu");
        Exiger(plan.Vue().Proc is null || plan.Vue().Proc!.Code != "RECHERCHE" || plan.Vue().Dossier is not null,
            "l'affaire passe devant la page");
        Agir("echap");
        Agir("ongletActiver", "RECHERCHE");
        Exiger(plan.Vue().Proc?.Ecran.Recherche is { Texte: "soussigné dupont" },
            "revenu sur l'onglet, la page a garde sa recherche");

        // --- 14. Les VRAIS documents (PDF) se cherchent par leur texte, page par page
        // (wwwroot/documents/*.pdf.txt, tires par extraire-texte-pdf.ps1).
        Agir("rechercheTexte", "commandite");
        page = plan.Vue().Proc!.Ecran.Recherche!;
        var synthese = page.Pieces.FirstOrDefault(x => x.Libelle == "Synthèse de dépôt au Guichet unique");
        Exiger(synthese is { Fichier: "documents/formalite-synthese-guichet-unique.pdf", NbPages: 13 }
               && synthese.PagesDesPassages.SequenceEqual([1, 2, 4]) && synthese.Texte.Split('\f').Length == 13,
            $"un vrai PDF se trouve par son texte, chaque passage avec sa page ({string.Join(", ", page.Pieces.Select(x => x.Libelle))})");
        Exiger(synthese!.Positions.Select((i, k) => synthese.Texte.Substring(i, synthese.Longueurs[k]))
               .All(t => RecherchePalette.Plier(t) == "COMMANDITE"),
            "les passages d'un PDF sont a la bonne place dans son texte");
        Agir("paletteOuvrir");
        Agir("paletteTexte", "commandite");
        Exiger(P().Pieces.Any(x => x.Libelle == synthese.Libelle && x.Texte == "" && x.PagesDesPassages.SequenceEqual([1, 2, 4])),
            "la palette trouve le PDF aussi, sans transporter son texte entier");
        Agir("paletteFermer");
        Agir("rechercheTexte", "guichet unique formalité J00092709138");
        page = plan.Vue().Proc!.Ecran.Recherche!;
        var aCheval = page.Pieces.FirstOrDefault(x => x.Libelle == synthese.Libelle);
        Exiger(aCheval is not null && aCheval.Texte.Substring(aCheval.Positions[0], aCheval.Longueurs[0]).Contains('\n'),
            "un passage a cheval sur deux lignes du PDF est trouve : les retours a la ligne comptent pour un blanc");
        // Un PDF qui n'est qu'une IMAGE numerisee : son texte, lu a l'image par la
        // reconnaissance de caracteres de Windows (extraire-texte-pdf.ps1), se cherche aussi.
        Agir("rechercheTexte", "Guillaume BRUN");
        var ordonnance = plan.Vue().Proc!.Ecran.Recherche!.Pieces.FirstOrDefault(x => x.Fichier == "documents/ordonnance-president.pdf");
        Exiger(ordonnance is { NbPages: 3 } && ordonnance.PagesDesPassages.SequenceEqual([3]),
            $"une ordonnance numerisee se trouve par son texte lu a l'image, a sa page ({ordonnance?.Libelle}, pages {string.Join(",", ordonnance?.PagesDesPassages ?? [])})");
        Agir("rechercheTexte", "avoir de la facture");
        var numerise = plan.Vue().Proc!.Ecran.Recherche!.Pieces.FirstOrDefault(x => x.Fichier == "documents/document-numerise.pdf");
        Exiger(numerise is { NbPages: 5 } && numerise.PagesDesPassages.Contains(2),
            $"un document numerise (bordereau, avoir, courriel) se trouve aussi, a la page de l'avoir ({numerise?.Libelle}, pages {string.Join(",", numerise?.PagesDesPassages ?? [])})");
        // Le nombre de pages AFFICHE (« 4 p. » dans la liste, l'apercu) est celui que l'arbre de
        // demonstration declare : il doit etre celui du PDF, sinon la liste dit « 4 p. » a cote
        // de « page 3 sur 3 » dans la liseuse.
        static IEnumerable<NoeudGed> Tous(NoeudGed n) => n.Enfants.SelectMany(Tous).Prepend(n);
        var ecarts = Tous(ArbreDemo.Racine("0000", "DEMO", ""))
            .Where(n => n.APdf)
            .Select(n => (n.Libelle, Declare: n.Pages, Reel: TextePieces.Pages(n, PageWeb.DossierWwwroot).Length))
            .Where(p => p.Reel > 0 && p.Reel != p.Declare)
            .Select(p => $"{p.Libelle} : {p.Declare} declarees, {p.Reel} dans le PDF")
            .ToArray();
        Exiger(ecarts.Length == 0,
            $"chaque PDF de la demonstration declare son vrai nombre de pages ({(ecarts.Length == 0 ? "aucun ecart" : string.Join(" ; ", ecarts))})");

        // --- 15. « Joindre a ce depot » : une copie de la piece dans un depot de l'affaire.
        Agir("rechercheTexte", "commandite");
        page = plan.Vue().Proc!.Ecran.Recherche!;
        var depotActes = page.Depots.FirstOrDefault(d => d.Libelle == "Dépôt n 2024/0141");
        Exiger(page.Depots.Length >= 3 && depotActes is { Lieu: "Dépôts d'actes" } && !depotActes.Pieces.Contains(synthese.Libelle),
            $"la liseuse connait les depots de l'affaire ({string.Join(", ", page.Depots.Select(d => d.Libelle))})");
        plan.SurGesteAccueil(new GesteIle("login", Valeur("astagiaire")));
        Agir("rechercheJoindre", new { piece = synthese.Chemin, depot = depotActes!.Chemin });
        page = plan.Vue().Proc!.Ecran.Recherche!;
        Exiger(page.Avis!.StartsWith("Envoyé en validation") && !page.Depots.Single(d => d.Libelle == depotActes.Libelle).Pieces.Contains(synthese.Libelle),
            "un login soumis a validation : la piece n'est jointe qu'une fois la demande validee");
        plan.SurGesteAccueil(new GesteIle("login", Valeur("rvilain")));
        Agir("rechercheJoindre", new { piece = synthese.Chemin, depot = depotActes.Chemin });
        page = plan.Vue().Proc!.Ecran.Recherche!;
        Exiger(page.Avis == $"« {synthese.Libelle} » jointe à {depotActes.Libelle}." && page.Depots.Single(d => d.Libelle == depotActes.Libelle).Pieces.Contains(synthese.Libelle),
            "« Joindre à ce dépôt » pose la piece dans le depot, et le dit");
        Agir("rechercheJoindre", new { piece = synthese.Chemin, depot = depotActes.Chemin });
        Exiger(plan.Vue().Proc!.Ecran.Recherche!.Avis!.Contains("est déjà dans"), "une piece deja dans le depot n'y est pas posee deux fois");
        var copie = plan.Vue().Proc!.Ecran.Recherche!.Pieces.FirstOrDefault(x => x.Chemin.Contains("Dépôt n 2024/0141"));
        Exiger(copie is { Fichier: "documents/formalite-synthese-guichet-unique.pdf", NbPages: 13 },
            "la piece jointe garde son PDF et son texte (enregistres avec l'arbre de l'affaire)");
        Agir("ouvrirNumero", "2026B01067");
        Agir("ongletActiver", "RECHERCHE");
        Exiger(plan.Vue().Proc?.Ecran.Recherche?.Depots.Single(d => d.Libelle == depotActes.Libelle).Pieces.Contains(synthese.Libelle) == true,
            "rouverte, l'affaire a garde la piece jointe dans son depot");

        // --- 16. « Ouvrir la piece » de la liseuse : le PDF a la page du passage lu.
        Agir("rechercheTexte", "commandite");
        Agir("rechercheOuvrir", new { chemin = synthese.Chemin, page = 4 });
        var ouvert = plan.Vue().Dossier?.Apercu?.Apercu;
        Exiger(ouvert is { Libelle: "Synthèse de dépôt au Guichet unique", Pdf: true, Page: 4 },
            $"« Ouvrir la pièce » ouvre le PDF a la page du passage lu ({ouvert?.Libelle}, page {ouvert?.Page})");
        Agir("ongletActiver", "RECHERCHE");
        Agir("rechercheOuvrir", new { chemin = synthese.Chemin, page = 99 });
        Exiger(plan.Vue().Dossier?.Apercu?.Apercu?.Page == 13, "une page au-dela du document s'arrete a sa derniere (13)");
        Agir("palettePiece", synthese.Chemin);
        Exiger(plan.Vue().Dossier?.Apercu?.Apercu?.Page == 1, "ouverte autrement (palette, arbre), la piece repart de sa page 1");
        // Une piece d'un autre classeur (Judiciaire), lue a l'image : meme chose.
        Agir("ongletActiver", "RECHERCHE");
        Agir("rechercheTexte", "Guillaume BRUN");
        Agir("rechercheOuvrir", new { chemin = ordonnance!.Chemin, page = 3 });
        var ordo = plan.Vue().Dossier?.Apercu?.Apercu;
        Exiger(ordo is { Pdf: true, Page: 3, Fichier: "documents/ordonnance-president.pdf" },
            $"l'ordonnance numerisee s'ouvre a la page du passage lu ({ordo?.Libelle}, page {ordo?.Page})");

        // --- 17. « Hors du greffe » (10/12/2026) : le clic d'une ligne ne faisait que copier le SIREN. Il ouvre la page de
        // consultation sur la societe de la ligne : son nom, son SIREN, son dossier ; chaque fichier, et l'ecran de RIG qui
        // s'y rapporte quand le profil le voit (les beneficiaires sont du RCS).
        Agir("paletteOuvrir");
        Agir("paletteTexte", "transnord");
        var hors = P().HorsGreffe;
        var dossierTransnord = P().Travail.First(t => t.Siren.Length > 0).Cle;
        Exiger(hors.Length == 3 && hors.All(h => h is { Nom: "TRANSNORD SA", Siren: "318 552 007" } && h.Numero == dossierTransnord)
               && dossierTransnord.Length > 0,
            $"une ligne hors du greffe porte la societe et son dossier ({hors.FirstOrDefault()?.Nom} · {hors.FirstOrDefault()?.Numero})");
        Agir("paletteHorsGreffe", new { code = "RBE", nom = "TRANSNORD SA", siren = "318 552 007", numero = dossierTransnord });
        var hg = plan.Vue().Proc?.Ecran.HorsGreffe;
        Exiger(plan.Vue().Palette is null && plan.Vue().Proc is { Code: "HORS_GREFFE", Libelle: "Hors du greffe" }
               && hg is { Choisie: "RBE", Nom: "TRANSNORD SA", Siren: "318 552 007" } && hg.Numero == dossierTransnord,
            $"le clic ferme la palette et ouvre la page « Hors du greffe » sur la societe ({plan.Vue().Proc?.Code} · {hg?.Choisie} · {hg?.Nom})");
        Exiger(hg?.Sources.Select(s => s.Code + "=" + s.Ecran + "/" + s.EcranLibelle).SequenceEqual(
                   ["FIBEN=/", "IDG=PROC_FNIG/Demandes FNIG", "RBE=PROC_BE/Bénéficiaires d'un dossier"]) == true,
            $"chaque fichier, et l'ecran de RIG qui s'y rapporte ({string.Join(" ; ", hg?.Sources.Select(s => s.Code + "=" + s.Ecran) ?? [])})");
        // Un fichier inconnu, ou une ligne sans SIREN, n'ouvre rien : la page garde la societe d'avant.
        Agir("paletteHorsGreffe", new { code = "XXX", nom = "AUTRE", siren = "111 111 111", numero = "" });
        Agir("paletteHorsGreffe", new { code = "FIBEN", nom = "AUTRE", siren = "", numero = "" });
        Exiger(plan.Vue().Proc?.Ecran.HorsGreffe is { Nom: "TRANSNORD SA", Choisie: "RBE" }, "un fichier inconnu ou sans SIREN n'ouvre rien");
        // Un login judiciaire seul (pjudic) ne voit pas l'ecran des beneficiaires, reserve au RCS : la page ne le propose pas ;
        // un login RCS seul (cmartin), si.
        string? EcranRbe(string login)
        {
            plan.SurGesteAccueil(new GesteIle("login", Valeur(login)));
            Agir("ongletActiver", "HORS_GREFFE");
            return plan.Vue().Proc?.Ecran.HorsGreffe?.Sources.Single(s => s.Code == "RBE").Ecran;
        }
        var (judSeul, rcsSeul) = (EcranRbe("pjudic"), EcranRbe("cmartin"));
        plan.SurGesteAccueil(new GesteIle("login", Valeur("rvilain")));
        Exiger(judSeul == "" && rcsSeul == "PROC_BE",
            $"l'ecran des beneficiaires n'est propose qu'au profil qui le voit (judiciaire seul : « {judSeul} », RCS seul : « {rcsSeul} »)");

        plan.DisposeAsync().AsTask().GetAwaiter().GetResult();
    }

    // ============================================================ UN DOSSIER RCS DE LA BASE (plan-8b84ee34, lot 4)
    // Avec le serveur, la palette cherche un numero de gestion ou un SIREN tape en entier dans la base du greffe, par la
    // recherche de l'ecran « Dossier RCS » (PROC_VDOSSIER : lignes par le critere « Numéro », puis la fiche), et l'ouvre dans
    // la vue avec son numero de gestion, son SIREN et sa denomination reels. Le faux serveur ci-dessous rend ce que rend le
    // vrai pour le dossier 2000B00131 de RIG_DEV (lu le 03/12/2026 sur le serveur de dev : « ALEX K », SIREN 429 460 983,
    // fiche D-4645), aux memes routes et au meme format (Contrats/EcransGeneres).

    private const string Greffe = "3801";

    private static void JouerDossiersDeLaBase()
    {
        AffairesOuvertes.Relire();
        AffairesOuvertes.Oublier();
        var serveur = new FauxServeurDossiers();
        var client = new ClientServeur(new Uri("http://faux-serveur/"), serveur);

        // --- A. Sans serveur, rien ne change : rien n'est cherche, aucun dossier reel n'apparait.
        var sans = new SessionPlanTravail(null, null) { BaseDuGreffe = () => (null, Greffe) };
        sans.Initialiser();
        PaletteVue PSans() => sans.Vue().Palette ?? throw new InvalidOperationException("palette fermee");
        sans.Agir("paletteOuvrir", Valeur(null));
        sans.Agir("paletteTexte", Valeur("2000B00131"));
        Exiger(sans.RechercheDossierRcs.IsCompleted && serveur.Requetes.Count == 0 && PSans().Travail.Length == 0,
            "sans serveur : un numero de gestion tape ne part nulle part et ne trouve rien, comme avant");
        sans.Agir("paletteTexte", Valeur("429 460 983"));
        Exiger(PSans().SirenInconnu == "429 460 983" && PSans().Travail.Length == 0,
            "sans serveur : un SIREN inconnu propose toujours d'ouvrir un dossier");

        // --- B. Avec le serveur : le numero de gestion trouve le dossier RCS de la base.
        var plan = new SessionPlanTravail(null, null) { BaseDuGreffe = () => (client, Greffe) };
        plan.Initialiser();
        void Agir(string geste, object? valeur = null) => plan.Agir(geste, Valeur(valeur));
        PaletteVue P() => plan.Vue().Palette ?? throw new InvalidOperationException("palette fermee");
        Agir("paletteOuvrir");
        Agir("paletteTexte", "2000B");
        Exiger(serveur.Requetes.Count == 0, "un numero tape a moitie ne part pas vers la base");
        Agir("paletteTexte", "2000 b 00131");
        plan.RechercheDossierRcs.GetAwaiter().GetResult();
        var reel = P().Travail.FirstOrDefault(t => t.Numero == "2000B00131");
        Exiger(reel is { Nature: "aff", Cle: "2000B00131", Titre: "ALEX K", Siren: "429460983" },
            $"le numero de gestion tape (espaces, minuscule) trouve le dossier RCS de la base ({reel?.Numero} {reel?.Titre} {reel?.Siren})");
        Exiger(serveur.Requetes.SequenceEqual([
                   "GET /ecrans-generes/3801/PROC_VDOSSIER/lignes?critere=Numéro=2000B00131",
                   "GET /ecrans-generes/3801/PROC_VDOSSIER/fiches/D-4645"]),
            $"la recherche de l'ecran « Dossier RCS » puis la fiche du seul dossier RCS trouve ({string.Join(" | ", serveur.Requetes)})");
        Agir("paletteTexte", "2000B00131");
        Exiger(serveur.Requetes.Count == 2, "un numero deja cherche ne repart pas vers la base");

        // --- C. L'ouvrir : l'affaire de la vue porte le numero de gestion, le SIREN et la denomination reels.
        Agir("paletteAller", new { nature = "aff", cle = "2000B00131" });
        var d = plan.Vue().Dossier;
        Exiger(d is { Numero: "2000B00131", Siren: "429460983", Objet: "ALEX K", Type: "RCS" },
            $"ouvert dans la vue du dossier : {d?.Numero} · {d?.Siren} · {d?.Objet}");
        var onglet = plan.Vue().Onglets?.FirstOrDefault(o => o.Actif);
        Exiger(onglet?.Libelle == "ALEX K", $"l'onglet de l'affaire porte sa denomination reelle ({onglet?.Libelle})");
        Exiger(AffairesOuvertes.DeLaBase(Greffe).SingleOrDefault() is { Numero: "2000B00131", Siren: "429460983", Objet: "ALEX K" }
               && AffairesOuvertes.Toutes.Count == 0 && AffairesOuvertes.Details.Count == 0,
            "le dossier est retenu comme dossier de la base du greffe 3801, jamais parmi ceux de la demonstration");
        Exiger(serveur.Requetes.All(r => r.StartsWith("GET ", StringComparison.Ordinal)), "lecture seule : aucune ecriture vers le serveur");

        // --- D. Rouvert demain (onglet, affaire recente) : avec le serveur, le meme dossier ; sans, rien de reel.
        AffairesOuvertes.Relire();
        var demain = new SessionPlanTravail(null, null) { BaseDuGreffe = () => (client, Greffe) };
        demain.Initialiser();
        demain.Agir("ouvrirNumero", Valeur("2000B00131"));
        Exiger(demain.Vue().Dossier is { Siren: "429460983", Objet: "ALEX K" },
            $"relu d'accueil.json, le dossier se rouvre par son numero avec son SIREN et sa denomination ({demain.Vue().Dossier?.Numero} · {demain.Vue().Dossier?.Siren} · {demain.Vue().Dossier?.Objet} ; retenus : {string.Join(", ", AffairesOuvertes.DeLaBase(Greffe).Select(x => x.Numero))})");
        demain.Agir("paletteOuvrir", Valeur(null));
        demain.Agir("paletteTexte", Valeur("429460983"));
        demain.RechercheDossierRcs.GetAwaiter().GetResult();
        Exiger(demain.Vue().Palette!.Travail.Count(t => t.Numero == "2000B00131") == 1 && demain.Vue().Palette!.SirenInconnu is null,
            "deja ouvert, il est trouve par son SIREN une seule fois (le fonds, pas en double)");
        sans.Agir("ouvrirNumero", Valeur("2000B00131"));
        Exiger(sans.Vue().Dossier is { Siren: "", Objet: "2000B00131" },
            $"sans serveur, le numero ne rouvre aucun dossier reel ({sans.Vue().Dossier?.Siren} {sans.Vue().Dossier?.Objet})");

        // --- E. Un SIREN : pas « inconnu » tant que la base n'a pas repondu, puis le dossier trouve.
        Agir("paletteOuvrir");
        Agir("paletteTexte", "347 841 520");
        Exiger(P().SirenInconnu is null && !P().Travail.Any(t => t.Numero == "1994B00167"),
            "la base n'a pas encore repondu : ni dossier, ni « Que faire de ce SIREN »");
        serveur.Liberer.SetResult();
        plan.RechercheDossierRcs.GetAwaiter().GetResult();
        Exiger(P().Travail.FirstOrDefault(t => t.Numero == "1994B00167") is { Titre: "CRYOPLANTES", Siren: "347841520" } && P().SirenInconnu is null,
            "par son SIREN, le dossier RCS de la base est trouve (le non-inscrit au meme SIREN n'est pas un dossier RCS)");

        // --- F. Un numero du greffe qui est aussi celui d'une affaire de demonstration. Avec le serveur, la palette ne montre plus
        // rien de la demonstration (lot 46 du plan-78e3a1ea, TRA-008 CA05) : le dossier que la base rend a ce numero est propose et
        // s'ouvre, comme l'ouverture par son numero le fait deja (DossierReelCheck, section 6) ; l'affaire du jeu, jamais.
        Agir("paletteTexte", "2026B01067");
        plan.RechercheDossierRcs.GetAwaiter().GetResult();
        Exiger(P().Travail.Count(t => t.Numero == "2026B01067") == 1 && P().Travail.Any(t => t.Titre == "HOMONYME REEL" && t.Siren == "999999999")
               && !P().Travail.Any(t => t.Titre.Contains("AMIENS BILLARDS", StringComparison.Ordinal)),
            $"TRA-008 CA05 : le numero d'une affaire de demonstration, avec le serveur : le dossier de la base a ce numero, pas la demonstration ({string.Join(" | ", P().Travail.Select(t => $"{t.Nature} {t.Numero} {t.Titre}"))})");
        Agir("paletteAller", new { nature = "aff", cle = "2026B01067" });
        Exiger(plan.Vue().Dossier is { Numero: "2026B01067", Siren: "999999999", Objet: "HOMONYME REEL" }
               && AffairesOuvertes.DeLaBase(Greffe).Any(a => a.Numero == "2026B01067"),
            $"TRA-008 CA05 : l'ouvrir ouvre le dossier de la base, retenu dans son greffe, jamais l'affaire du jeu de meme numero ({plan.Vue().Dossier?.Siren} {plan.Vue().Dossier?.Objet})");
        plan.LectureDuDossier.GetAwaiter().GetResult();
        AffairesOuvertes.Ouvrir("903 118 776", "SOCIETE DE DEMONSTRATION", new DateTime(2026, 9, 9), "2026B00777");
        Exiger(AffairesOuvertes.OuvrirDeLaBase(Greffe, "2026B00777", "123456789", "REELLE") is null
               && AffairesOuvertes.OuvrirDeLaBase(Greffe, "1994B00167", "347841520", "CRYOPLANTES") is { Numero: "1994B00167" },
            "le registre refuse le numero d'un dossier ne de la demonstration, et retient celui d'un autre dossier de la base");

        // --- G. La base ne repond pas : rien n'est propose, et retaper le numero relance la recherche.
        var avant = serveur.Requetes.Count;
        Agir("paletteOuvrir");
        Agir("paletteTexte", "2001B00251");
        plan.RechercheDossierRcs.GetAwaiter().GetResult();
        Exiger(!P().Travail.Any(t => t.Numero == "2001B00251"), "un serveur en panne : aucun dossier propose");
        Agir("paletteTexte", "2001B0025");
        Agir("paletteTexte", "2001B00251");
        plan.RechercheDossierRcs.GetAwaiter().GetResult();
        Exiger(serveur.Requetes.Count == avant + 2, "sans reponse, le numero n'est pas retenu : le retaper relance la recherche");

        foreach (var s in new[] { sans, plan, demain }) s.DisposeAsync().AsTask().GetAwaiter().GetResult();
        AffairesOuvertes.Oublier();
    }

    // ============================================================ UN N° DE DEMANDE (lot 48 du plan-78e3a1ea, TRA-005 CA06, 22/12/2026)
    // La saisie de la palette propose « un n° de demande » ; branchee au serveur, elle repondait « Aucun resultat » : la recherche ne connaissait
    // que les dossiers. Un n° de demande tape en entier se cherche par la route de la fiche d'une demande (TRA-001, RoutesSocleDemandes.Fiche),
    // et Entree l'ouvre la ou l'ouvre le clic sur une arrivee : l'ecran Demandes sur elle (OuvrirDemande), jamais un dossier. Le faux serveur
    // rend, a la route et au format du vrai (Contrats/Socle/Demandes.cs), la demande D2635600005 du parcours du lot 47 (phase-3-bilan.md).
    // Contre-epreuve : OuvrirDemande rendu a OuvrirParNumero (l'ancien ouvrir), la section C rougit.

    private static void JouerDemandesDeLaBase()
    {
        AffairesOuvertes.Relire();
        var serveur = new FauxServeurDossiers();
        serveur.Liberer.SetResult();
        var client = new ClientServeur(new Uri("http://faux-serveur/"), serveur);
        var sans = new SessionPlanTravail(null, null) { BaseDuGreffe = () => (null, Greffe) };
        var plan = new SessionPlanTravail(null, null) { BaseDuGreffe = () => (client, Greffe) };
        try
        {
            void Agir(string geste, object? valeur = null) => plan.Agir(geste, Valeur(valeur));
            PaletteVue P() => plan.Vue().Palette ?? throw new InvalidOperationException("palette fermee");

            // --- A. Sans serveur : rien ne part ; Entree sur une demande du jeu ouvre son dossier, comme avant.
            sans.Initialiser();
            sans.Agir("paletteOuvrir", Valeur(null));
            sans.Agir("paletteTexte", Valeur("D2635600005"));
            Exiger(serveur.Requetes.Count == 0 && sans.RechercheDemande.IsCompleted && sans.Vue().Palette!.Travail.Length == 0,
                "sans serveur : un n° de demande tape ne part nulle part et ne trouve rien");
            sans.Agir("paletteTexte", Valeur("004176"));
            var duJeu = sans.Vue().Palette!.Travail.FirstOrDefault(t => t.Nature == "dem" && t.Numero == "004176");
            sans.Agir("paletteAller", Valeur(new { nature = "dem", cle = duJeu?.Cle ?? "?" }));
            Exiger(duJeu is not null && sans.Vue() is { Proc: null, Dossier.Numero: "004176" },
                $"TRA-005 CA06 jumeau : sans serveur, Entree sur une demande du jeu ouvre son dossier, comme avant ({sans.Vue().Proc?.Code} {sans.Vue().Dossier?.Numero})");

            // --- B. Avec le serveur : un numero tape a moitie ne part pas ; en entier (espaces, minuscule), la fiche de la demande.
            plan.Initialiser();
            Agir("paletteOuvrir");
            Agir("paletteTexte", "D26356");
            Exiger(serveur.Requetes.Count == 0, "un n° de demande tape a moitie ne part pas vers la base");
            Agir("paletteTexte", "d 26356 00005");
            plan.RechercheDemande.GetAwaiter().GetResult();
            var trouvee = P().Travail.SingleOrDefault(t => t.Numero == "D2635600005");
            Exiger(trouvee is { Nature: "dem", Cle: "D2635600005", Ecran: "PROC_DEMANDE", Titre: "BANDE JAUNE comptes 2025 - parcours lot 47",
                                Etat: "Qualifiée", Attribuable: false, Qui: null, Delai: null }
                   && trouvee.Detail == "Demande du 22/12/2026 · DCA depot des comptes annuels · Dossier 2024B00408",
                $"TRA-005 CA06 : avec le serveur, le n° de demande tape trouve CETTE demande, sans « M'attribuer » ({trouvee?.Nature} {trouvee?.Numero} « {trouvee?.Titre} » · {trouvee?.Detail} · {trouvee?.Etat} · attribuable {trouvee?.Attribuable})");
            Exiger(serveur.Requetes.SequenceEqual(["POST /socle/greffes/3801/demandes/fiche D2635600005"]),
                $"TRA-005 CA06 : par la route de la fiche d'une demande (TRA-001), une fois ({string.Join(" | ", serveur.Requetes)})");
            Agir("paletteTexte", "D2635600005");
            Exiger(serveur.Requetes.Count == 1 && P().Travail.Count(t => t.Numero == "D2635600005") == 1, "un n° de demande deja cherche ne repart pas vers la base");

            // --- C. Entree : l'ecran Demandes sur elle, la ou l'ouvre le clic sur une arrivee -- jamais l'ouverture d'un dossier.
            Agir("paletteAller", new { nature = "dem", cle = "D2635600005" });
            var vue = plan.Vue();
            Exiger(vue.Palette is null && vue.Proc is { Code: "PROC_DEMANDE" } p && p.Ecran.Ouverture?.Id == "D2635600005" && vue.Dossier is null,
                $"TRA-005 CA06 : Entree ouvre l'ecran Demandes sur la demande, aucun dossier (ecran {vue.Proc?.Code} sur « {vue.Proc?.Ecran.Ouverture?.Id} », dossier « {vue.Dossier?.Numero} » {vue.Dossier?.Avis?.Titre})");
            var premiere = vue.Proc?.Ecran.Ouverture?.Numero;
            Agir("ouvrirDemande", "D2635600005");
            Exiger(plan.Vue().Proc?.Ecran.Ouverture is { Id: "D2635600005" } o && o.Numero != premiere,
                "TRA-005 CA06 : le clic sur une arrivee l'ouvre au meme endroit, monte a neuf (nouvelle ouverture)");

            // --- D. Une demande inconnue de la base (404) : rien de propose, « Aucun resultat » ; c'est une reponse, retenue.
            Agir("paletteOuvrir");
            Agir("paletteTexte", "D2635699999");
            plan.RechercheDemande.GetAwaiter().GetResult();
            Exiger(P() is { Travail.Length: 0, Pieces.Length: 0, Elements.Length: 0 } && serveur.Requetes.Count == 2,
                $"TRA-005 CA06 jumeau : une demande inconnue de la base ne propose rien, « Aucun résultat » ({P().Travail.Length} ligne(s), {serveur.Requetes.Count} appel(s))");
            Agir("paletteTexte", "D2635699999");
            Exiger(serveur.Requetes.Count == 2, "une demande inconnue ne repart pas vers la base");

            // --- E. La base ne repond pas : rien de propose, et retaper le numero relance la recherche.
            Agir("paletteTexte", "D2635600500");
            plan.RechercheDemande.GetAwaiter().GetResult();
            Agir("paletteTexte", "D263560050");
            Agir("paletteTexte", "D2635600500");
            plan.RechercheDemande.GetAwaiter().GetResult();
            Exiger(P().Travail.Length == 0 && serveur.Requetes.Count == 4, $"un serveur en panne : rien de propose, et le retaper relance la recherche ({serveur.Requetes.Count} appels)");
        }
        finally
        {
            foreach (var s in new[] { sans, plan }) s.DisposeAsync().AsTask().GetAwaiter().GetResult();
            AffairesOuvertes.Oublier();
        }
    }

    // ============================================================ TRA-008 CA05 : BRANCHEE A LA BASE, RIEN DE LA DEMONSTRATION
    // (lot 46 du plan-78e3a1ea, 22/12/2026). Le juge du plan a vu la palette, branchee au vrai serveur, proposer « 004151 Depot de
    // bilan - TRANSNORD SA » et « Raphael a valide… » : le fonds ajoutait toujours les affaires du jeu (Pont/PlanTravail.cs, Fonds),
    // et le travail, les agents, l'activite, le bilan et l'arbre cherche venaient de JeuDemo. Avec un serveur et un greffe, la
    // palette et la page « Recherche » ne montrent que ce que la base rend ; sans serveur, la demonstration reste.

    private static void JouerSansLaDemonstration()
    {
        // Un etat neuf : aucun onglet ni dossier laisse ouvert par les sections d'avant (« aucun dossier ouvert »).
        var etatAvant = Environment.GetEnvironmentVariable("RIGV3_ETAT");
        var etat = Path.Combine(Path.GetTempPath(), "rigv3-palette-demo-" + Guid.NewGuid().ToString("N") + ".json");
        Environment.SetEnvironmentVariable("RIGV3_ETAT", etat);
        AffairesOuvertes.Relire();
        var serveur = new FauxServeurDossiers();
        serveur.Liberer.SetResult();
        var client = new ClientServeur(new Uri("http://faux-serveur/"), serveur);
        var sans = new SessionPlanTravail(null, null) { BaseDuGreffe = () => (null, Greffe) };
        var plan = new SessionPlanTravail(null, null) { BaseDuGreffe = () => (client, Greffe) };
        try
        {
            // Ce qui trahit la demonstration : les numeros et les societes du fonds de demonstration (FondsDemo), les demandes, le
            // courrier et les actes du jeu, ses agents (signature et prenom) et le jour du jeu (« mercredi 9 septembre »).
            string[] marques =
            [
                "2026B01067", "004176", "004182", "004179", "004168", "J-00931", "2026J00087", "2026P00031", "2026IP00214", "2026M00045",
                "2026C00059", "AMIENS BILLARDS", "SCI DU PARC", "MARTIN EURL", "BATIPRO", "TRANSNORD", "DUPONT Jean", "MOREAU EI",
                "Dossier test type", RecherchePalette.JourLisible(JeuDemo.Aujourdhui),
                .. JeuDemo.Demandes.SelectMany(d => new[] { d.Numero, d.Dossier }),
                .. JeuDemo.Arrivees.Select(a => a.Numero), .. JeuDemo.Actes.Select(a => a.Depot),
                .. JeuDemo.Comptes.SelectMany(c => new[] { c.Signature, c.Nom }),
            ];
            string[] Trahi(object? vue, params string[] permis)
            {
                var json = JsonSerializer.Serialize(vue);
                return [.. marques.Where(m => m.Length > 4 && !permis.Contains(m)).Distinct().Where(m => json.Contains(m, StringComparison.Ordinal))];
            }
            // Un chiffre que la base ne sert pas n'est pas montre (null) : jamais celui du jeu.
            static bool Nul(object? chiffre) => chiffre is null;
            // La vue sans ce qui a ete tape : le texte de l'agent n'est pas une donnee de la palette.
            static PaletteVue SansTexte(PaletteVue p) => p with { Texte = "" };

            // --- A. Sans serveur, la demonstration reste, comme avant.
            sans.Initialiser();
            sans.Agir("paletteOuvrir", Valeur(null));
            var demo = sans.Vue().Palette!;
            Exiger(demo.Travail.Any(t => t.Numero == "004151") && demo.Agents.Length == JeuDemo.Comptes.Length
                   && demo.Bilan.HorsDelai == JeuDemo.DemandesHorsDelai().Length && !Nul(demo.Bilan.MAttendent)
                   && demo.DossierDesPieces.StartsWith("2026B01067", StringComparison.Ordinal),
                $"TRA-008 CA05 : sans serveur, la palette garde la demonstration (travail, agents, bilan, arbre de {demo.DossierDesPieces})");
            sans.Agir("paletteTexte", Valeur("transnord"));
            demo = sans.Vue().Palette!;
            Exiger(demo.Travail.Any(t => t.Numero == "J-00931") && demo.Travail.Any(t => t.Activite.Length > 0),
                "TRA-008 CA05 : sans serveur, « transnord » trouve encore l'affaire J-00931 du jeu et son activite");

            // --- B. Avec le serveur et aucun dossier ouvert : rien du jeu, avant comme apres la frappe.
            plan.Initialiser();
            void Agir(string geste, object? valeur = null) => plan.Agir(geste, Valeur(valeur));
            PaletteVue P() => plan.Vue().Palette ?? throw new InvalidOperationException("palette fermee");
            Agir("paletteOuvrir");
            var p = P();
            var trahi = Trahi(SansTexte(p));
            Exiger(trahi.Length == 0 && p.Travail.Length == 0 && p.Agents.Length == 0 && p.DossierDesPieces == "" && p.NumeroDesPieces == ""
                   && Nul(p.Bilan.HorsDelai) && Nul(p.Bilan.ArriveesDuJour) && Nul(p.Bilan.MAttendent) && Nul(p.Bilan.PlusAncienne),
                $"TRA-008 CA05 : avec le serveur, la palette ouverte ne montre rien de la demonstration : ni travail, ni agent, ni chiffre du jeu, ni arbre cherche (trahi : {string.Join(", ", trahi)} ; {p.Travail.Length} ligne(s), {p.Agents.Length} agent(s), pieces de « {p.DossierDesPieces} »)");
            foreach (var tape in new[] { "transnord", "dupont", "billards", "004151", "Raphael" })
            {
                Agir("paletteTexte", tape);
                p = P();
                trahi = Trahi(SansTexte(p));
                Exiger(trahi.Length == 0 && p.Travail.Length == 0 && p.Pieces.Length == 0 && p.Elements.Length == 0,
                    $"TRA-008 CA05 : avec le serveur, « {tape} » ne trouve rien du jeu (trahi : {string.Join(", ", trahi)} ; {string.Join(" | ", p.Travail.Select(t => $"{t.Numero} {t.Titre}"))} ; {p.Pieces.Length} piece(s))");
            }

            // --- C. Ce que la base rend : le dossier RCS trouve, seul.
            Agir("paletteTexte", "2000 b 00131");
            plan.RechercheDossierRcs.GetAwaiter().GetResult();
            p = P();
            trahi = Trahi(SansTexte(p));
            Exiger(trahi.Length == 0 && p.Travail.Length == 1 && p.Travail[0] is { Nature: "aff", Numero: "2000B00131", Titre: "ALEX K", Qui: null, Activite.Length: 0 },
                $"TRA-008 CA05 : avec le serveur, le numero de gestion tape ne trouve que le dossier de la base (trahi : {string.Join(", ", trahi)} ; {string.Join(" | ", p.Travail.Select(t => $"{t.Numero} {t.Titre}"))})");
            // Un numero du greffe qui est aussi celui d'une affaire du jeu : le dossier de la base, jamais AMIENS BILLARDS.
            Agir("paletteTexte", "2026B01067");
            plan.RechercheDossierRcs.GetAwaiter().GetResult();
            p = P();
            trahi = Trahi(SansTexte(p), "2026B01067");
            Exiger(trahi.Length == 0 && p.Travail.Length == 1 && p.Travail[0] is { Numero: "2026B01067", Titre: "HOMONYME REEL", Siren: "999999999" },
                $"TRA-008 CA05 : avec le serveur, « 2026B01067 » trouve le dossier de la base a ce numero, pas l'affaire du jeu (trahi : {string.Join(", ", trahi)} ; {string.Join(" | ", p.Travail.Select(t => $"{t.Numero} {t.Titre}"))})");

            // --- D. La page « Recherche » : le meme calcul, la meme regle.
            Agir("paletteTexte", "transnord");
            Agir("paletteEnPage");
            var page = plan.Vue().Proc?.Ecran.Recherche;
            trahi = Trahi(page is null ? null : SansTexte(page));
            Exiger(page is { Travail.Length: 0, Pieces.Length: 0, Depots.Length: 0, Agents.Length: 0, DossierDesPieces: "" } && trahi.Length == 0,
                $"TRA-008 CA05 : avec le serveur, la page « Recherche » ne montre rien de la demonstration (trahi : {string.Join(", ", trahi)})");

            // --- E. Aucun dossier ouvert, aucune affaire cherchee : ouvrir une piece de l'arbre ne plante pas, n'ouvre rien.
            var avant = plan.Vue().Dossier;
            var plante = "";
            try { Agir("rechercheOuvrir", new { chemin = new[] { "Kbis" }, page = 1 }); Agir("paletteOuvrir"); Agir("palettePiece", new[] { "Kbis" }); }
            catch (Exception e) { plante = e.GetType().Name + " : " + e.Message; }
            Exiger(plante == "" && avant is null && plan.Vue().Dossier is null,
                $"TRA-008 CA05 : avec le serveur et aucun dossier ouvert, une piece demandee n'ouvre rien et rien ne plante ({plante})");
        }
        finally
        {
            foreach (var s in new[] { sans, plan }) s.DisposeAsync().AsTask().GetAwaiter().GetResult();
            AffairesOuvertes.Oublier();
            Environment.SetEnvironmentVariable("RIGV3_ETAT", etatAvant);
            AffairesOuvertes.Relire();
            try { File.Delete(etat); } catch (IOException) { }
        }
    }

    // ============================================================ LE DOSSIER D'UNE LIGNE DE LISTE (conv-3050, 21/12/2026)
    // La ligne d'une file (Relances bénéficiaires...) ne montre que le SIREN de son entreprise : un clic l'ouvre par son numero de
    // gestion, trouve par la recherche de Ctrl K (EcranGenere.DossierAsync -> SessionPlanTravail.DossiersRcsAsync). Un SIREN qui porte un
    // dossier radie ET un vivant ouvre le vivant ; rien a ouvrir, sans serveur ou en panne : le motif, aucun numero.

    private static void JouerDossierDUneLigne()
    {
        var serveur = new FauxServeurDossiers();
        var client = new ClientServeur(new Uri("http://faux-serveur/"), serveur);
        DossierDeLigne Dossier(ClientServeur? c, string siren) => EcranGenere.DossierAsync(c, Greffe, siren).GetAwaiter().GetResult();

        var vivant = Dossier(client, "412 000 777");
        Exiger(vivant is { Numero: "2015B00042", Message: null },
            $"un SIREN a deux dossiers, le radie en premier : le vivant s'ouvre, par son numero colle (rendu : {vivant})");
        Exiger(serveur.Requetes.Contains("GET /ecrans-generes/3801/PROC_VDOSSIER/lignes?critere=Numéro=412000777"),
            "le SIREN affiche « 412 000 777 » part colle, comme Ctrl K l'envoie");
        Exiger(Dossier(client, "429 460 983") is { Numero: "2000B00131" }, "un SIREN a un seul dossier : le sien");
        var seulRadie = Dossier(client, "412 000 888");
        Exiger(seulRadie is { Numero: "2001B00001" }, $"un SIREN dont le seul dossier est radie l'ouvre quand meme (rendu : {seulRadie})");
        var aucun = Dossier(client, "412 000 999");
        Exiger(aucun is { Numero: null, Message: "Aucun dossier RCS au SIREN 412 000 999 dans la base du greffe 3801." },
            $"aucun dossier : le motif, rien a ouvrir (rendu : {aucun})");
        Exiger(Dossier(null, "412 000 777") is { Numero: null, Message: { Length: > 0 } }, "sans serveur : le motif, rien a ouvrir");
        Exiger(Dossier(client, "200 100 251") is { Numero: null, Message: { Length: > 0 } }, "serveur en panne : le motif, rien a ouvrir");
    }

    // ============================================================ DANS TOUS LES GREFFES (pilote plan-d1422f81, lot 3)
    // Avec le serveur, la frappe posee (« paletteNationale », envoye par la page 250 ms apres la derniere touche) part vers
    // la route /recherche/nationale/{greffe de la session} ; la section « Dans tous les greffes » de la palette et de la page
    // « Recherche » montre les fiches dans l'ordre du serveur, ou dit qu'elle attend, ou que l'index ou le serveur ne
    // repond pas. Le faux serveur rend ce que rend la route du lot 2 (Contrats/Socle/RechercheNationale.cs) pour
    // « rognart myriame » et « pourtoyen georges », depuis le greffe 3801 (nomme DEV dans l'index).

    private static void JouerTousLesGreffes()
    {
        var serveur = new FauxServeurNational();
        var client = new ClientServeur(new Uri("http://faux-serveur/"), serveur);

        // --- A. Sans serveur : pas de section, rien ne part.
        var sans = new SessionPlanTravail(null, null) { BaseDuGreffe = () => (null, Greffe) };
        sans.Initialiser();
        sans.Agir("paletteOuvrir", Valeur(null));
        sans.Agir("paletteTexte", Valeur("rognart myriame"));
        sans.Agir("paletteNationale", Valeur("rognart myriame"));
        Exiger(sans.Vue().Palette is { Nationale: null } && serveur.Requetes.Count == 0,
            "sans serveur : pas de section « Dans tous les greffes », aucun appel");

        var plan = new SessionPlanTravail(null, null) { BaseDuGreffe = () => (client, Greffe) };
        plan.Initialiser();
        // L'onglet laisse ouvert par la section d'avant relit son dossier dans la base (Pont/DossierDuGreffe.cs) : ce n'est pas la recherche.
        plan.LectureDuDossier.GetAwaiter().GetResult();
        serveur.Requetes.Clear();
        void Agir(string geste, object? valeur = null) => plan.Agir(geste, Valeur(valeur));
        NationalePaletteVue? N() => plan.Vue().Palette?.Nationale;
        void Attendre() => plan.RechercheNationaleEnCours.GetAwaiter().GetResult();

        // --- B. Pendant la frappe : la section attend, rien n'est parti ; sous deux caracteres, pas de section.
        Agir("paletteOuvrir");
        Agir("paletteTexte", "r");
        Agir("paletteNationale", "r");
        Exiger(N() is null && serveur.Requetes.Count == 0, "un caractere : pas de section, rien ne part vers les greffes");
        Agir("paletteTexte", "rognart myriame");
        Exiger(N() is { Etat: "attente", Titre: "Dans tous les greffes", Fiches.Length: 0 } && serveur.Requetes.Count == 0,
            $"la frappe pas encore posee : « recherche en cours », aucun appel par touche ({N()?.Etat}, {serveur.Requetes.Count} appel(s))");

        // --- C. La frappe posee : la route, et les fiches dans l'ordre du serveur.
        Agir("paletteNationale", "rognart myriame");
        Attendre();
        var n = N();
        Exiger(serveur.Requetes.SequenceEqual(["GET /recherche/nationale/3801/greffes", "GET /recherche/nationale/3801?q=rognart myriame"]),
            $"les greffes visibles, puis la recherche depuis le greffe de la session ({string.Join(" | ", serveur.Requetes)})");
        Exiger(n is { Etat: "pret", Titre: "Dans tous les greffes" }
               && n.Fiches.Select(f => f.Id).SequenceEqual(["RECETTE-DIRIGEANT-779", "DEV-PARTIE-12", "ST_ETIENNE_QUALIF-ENTREPRISE-5"])
               && n.Fiches[0] is { Greffe: "RECETTE", Type: "dirigeant", Libelle: "ROGNARD Myriame", Correspondance: "approchant" },
            $"les fiches de trois greffes, la plus exacte d'abord, telles que le serveur les rend ({string.Join(" | ", n?.Fiches.Select(f => f.Id) ?? [])})");
        Exiger(n is not null && n.Greffes.Select(g => (g.Code, g.Coche)).SequenceEqual([("DEV", true), ("RECETTE", true), ("ST_ETIENNE_QUALIF", true)]),
            "le choix offert : les trois greffes visibles, tous coches");
        Agir("paletteTexte", "rognart myriam");
        Agir("paletteTexte", "rognart myriame");
        Agir("paletteNationale", "rognart myriame");
        Attendre();
        Exiger(serveur.Requetes.Count == 2 && N() is { Etat: "pret", Fiches.Length: 3 }, "un texte deja cherche ne repart pas : la reponse est gardee");

        // --- D. Un seul greffe : la recherche repart aussitot sur lui, et le choix est retenu pour la suivante.
        Agir("paletteGreffes", new[] { "st_etienne_qualif" });
        Attendre();
        Exiger(serveur.Requetes.LastOrDefault() == "GET /recherche/nationale/3801?q=rognart myriame&greffes=ST_ETIENNE_QUALIF"
               && N() is { Etat: "pret", Titre: "Dans le greffe ST_ETIENNE_QUALIF" } un
               && un.Fiches.All(f => f.Greffe == "ST_ETIENNE_QUALIF")
               && un.Greffes.Single(g => g.Coche).Code == "ST_ETIENNE_QUALIF",
            $"un greffe coche : la route ne porte que lui, le titre le dit ({serveur.Requetes.LastOrDefault()} ; {N()?.Titre})");
        Agir("paletteTexte", "pourtoyen georges");
        Agir("paletteNationale", "pourtoyen georges");
        Attendre();
        Exiger(serveur.Requetes.LastOrDefault() == "GET /recherche/nationale/3801?q=pourtoyen georges&greffes=ST_ETIENNE_QUALIF"
               && N() is { Fiches: [{ Libelle: "POURTOYAN Georges" }, ..] },
            "le choix est retenu d'une recherche a l'autre");
        Agir("paletteGreffes", new[] { "DEV", "RECETTE", "ST_ETIENNE_QUALIF" });
        Attendre();
        Exiger(serveur.Requetes.LastOrDefault() == "GET /recherche/nationale/3801?q=pourtoyen georges" && N()?.Titre == "Dans tous les greffes",
            "les trois coches valent « tous » : la route sans filtre");

        // --- E. L'index ne repond pas (503) : la section le dit, et retaper relance.
        var avant = serveur.Requetes.Count;
        Agir("paletteTexte", "index en panne");
        Agir("paletteNationale", "index en panne");
        Attendre();
        Exiger(N() is { Etat: "indisponible", Fiches.Length: 0, Motif: "Recherche dans les greffes indisponible : l'index ne répond pas" } p
               && p.Cause!.Contains("127.0.0.1:9200 est injoignable", StringComparison.Ordinal),
            $"index muet : une ligne qui le dit, avec la cause du serveur ({N()?.Motif} / {N()?.Cause})");
        Agir("paletteNationale", "index en panne");
        Attendre();
        Exiger(serveur.Requetes.Count == avant + 2, "une recherche en panne n'est pas gardee : la redemander la relance");

        // --- F. Le serveur ne repond pas : la section le dit.
        Agir("paletteTexte", "serveur muet");
        Agir("paletteNationale", "serveur muet");
        Attendre();
        Exiger(N() is { Etat: "indisponible", Motif: "Recherche dans les greffes indisponible : le serveur ne répond pas", Fiches.Length: 0 },
            $"serveur injoignable : une ligne qui le dit ({N()?.Motif})");

        // --- F2. Toutes les lignes, page par page (10/12/2026) : le total des le debut, chaque suite s'ajoute a la fin.
        var page1 = SessionPlanTravail.PageNationale;
        Agir("paletteTexte", "pizza");
        Agir("paletteNationale", "pizza");
        Attendre();
        Exiger(N() is { Etat: "pret", Total: 120, Suite: true, SuiteEnCours: false, MotifSuite: null } p1 && p1.Fiches.Length == page1
               && serveur.Requetes.LastOrDefault() == "GET /recherche/nationale/3801?q=pizza",
            $"premiere page : {page1} lignes, le total 120, une suite ({N()?.Fiches.Length} lignes, total {N()?.Total}, suite {N()?.Suite} ; {serveur.Requetes.LastOrDefault()})");
        Agir("paletteNationaleSuite");
        Attendre();
        Exiger(N() is { Total: 120, Suite: true } p2 && p2.Fiches.Length == 2 * page1
               && p2.Fiches.Select(f => f.Id).SequenceEqual(Enumerable.Range(0, 2 * page1).Select(i => $"DEV-ENTREPRISE-{i}"))
               && serveur.Requetes.LastOrDefault() == $"GET /recherche/nationale/3801?q=pizza&depuis={page1}",
            $"la suite part depuis la derniere ligne chargee et s'ajoute a la fin, sans trou ni doublon ({N()?.Fiches.Length} lignes ; {serveur.Requetes.LastOrDefault()})");
        Agir("paletteNationaleSuite");
        Attendre();
        var apresTout = serveur.Requetes.Count;
        Exiger(N() is { Total: 120, Suite: false } p3 && p3.Fiches.Length == 120 && p3.Fiches.Select(f => f.Id).Distinct().Count() == 120,
            $"la derniere page : les 120 lignes, plus de suite ({N()?.Fiches.Length}, suite {N()?.Suite})");
        Agir("paletteNationaleSuite");
        Attendre();
        Exiger(serveur.Requetes.Count == apresTout, "plus de suite : la demander ne part pas vers le serveur");
        Agir("paletteTexte", "suite en panne");
        Agir("paletteNationale", "suite en panne");
        Attendre();
        Agir("paletteNationaleSuite");
        Attendre();
        Exiger(N() is { Etat: "pret", Suite: true, SuiteEnCours: false, MotifSuite: "Recherche dans les greffes indisponible : le serveur ne répond pas" } pp
               && pp.Fiches.Length == page1,
            $"une suite en panne garde les lignes deja la et dit pourquoi ({N()?.Fiches.Length} lignes ; {N()?.MotifSuite})");
        var avantReessai = serveur.Requetes.Count;
        Agir("paletteNationaleSuite");
        Attendre();
        Exiger(serveur.Requetes.Count == avantReessai + 1 && serveur.Requetes.Last().EndsWith($"&depuis={page1}", StringComparison.Ordinal),
            $"« Réessayer » redemande la meme suite ({serveur.Requetes.LastOrDefault()})");

        // --- G. La page « Recherche » porte la meme section.
        Agir("paletteTexte", "rognart myriame");
        Agir("paletteEnPage");
        var page = plan.Vue().Proc?.Ecran.Recherche?.Nationale;
        Exiger(page is { Etat: "pret", Fiches.Length: 3 }, $"la page « Recherche » montre les memes fiches ({page?.Etat}, {page?.Fiches.Length})");

        // --- H. Ouvrir le dossier d'une ligne (10/12/2026 : chercher « martin » puis cliquer la premiere ligne ne faisait que
        // copier son SIREN). Une ligne d'un AUTRE greffe : son dossier s'ouvre a son numero, son nom et son SIREN, sans etre
        // retenu dans le greffe de la session (ses editions sont dans l'autre greffe).
        Agir("paletteOuvrir");
        Agir("paletteTexte", "martin");
        Agir("paletteFiche", new { greffe = "RECETTE", numero = "1962B00538", siren = "962505384", libelle = "MARTIN" });
        var autre = plan.Vue().Dossier;
        Exiger(autre is { Numero: "1962B00538", Siren: "962505384", Objet: "MARTIN", Type: "RCS" } && plan.Vue().Palette is null
               && !AffairesOuvertes.DeLaBase(Greffe).Any(a => a.Numero == "1962B00538"),
            $"une ligne de RECETTE ouvre son dossier et ferme la palette, sans rien retenir dans le greffe 3801 ({autre?.Numero} · {autre?.Siren} · {autre?.Objet})");
        Exiger(plan.Vue().Onglets?.FirstOrDefault(o => o.Actif)?.Libelle == "MARTIN",
            $"l'onglet de l'affaire porte son nom ({plan.Vue().Onglets?.FirstOrDefault(o => o.Actif)?.Libelle})");
        Agir("ouvrirNumero", "1962B00538");
        Exiger(plan.Vue().Dossier is { Siren: "962505384", Objet: "MARTIN" },
            $"rouvert par son numero (son onglet), il garde son nom et son SIREN ({plan.Vue().Dossier?.Objet} · {plan.Vue().Dossier?.Siren})");
        // Une ligne du greffe de la session (DEV pour 3801) avec un numero de gestion : le dossier RCS de sa base, retenu.
        Agir("paletteFiche", new { greffe = "DEV", numero = "2007 B 06459", siren = "442 576 765", libelle = "MARTIN DEV" });
        Exiger(plan.Vue().Dossier is { Numero: "2007B06459", Siren: "442576765", Objet: "MARTIN DEV" }
               && AffairesOuvertes.DeLaBase(Greffe).Any(a => a is { Numero: "2007B06459", Siren: "442576765" }),
            $"une ligne du greffe de la session ouvre le dossier RCS de sa base et le retient ({plan.Vue().Dossier?.Numero} · {plan.Vue().Dossier?.Objet})");
        // Un numero d'affaire judiciaire, sans SIREN : l'affaire s'ouvre a son nom, en affaire JUDICIAIRE.
        Agir("paletteFiche", new { greffe = "RECETTE", numero = "2021IP00001", siren = (string?)null, libelle = "SERVISSIMMO", type = "dossier_judiciaire" });
        Exiger(plan.Vue().Dossier is { Numero: "2021IP00001", Siren: "", Objet: "SERVISSIMMO", Type: "JUD" }
               && !AffairesOuvertes.DeLaBase(Greffe).Any(a => a.Numero == "2021IP00001"),
            $"une affaire judiciaire d'un autre greffe s'ouvre a son nom, en judiciaire ({plan.Vue().Dossier?.Numero} · {plan.Vue().Dossier?.Objet} · {plan.Vue().Dossier?.Type})");
        // Une PARTIE du greffe de la session : son n° de role (« 2026J00087 ») a la forme d'un numero de gestion, mais c'est
        // une affaire judiciaire -- rien n'est retenu comme dossier RCS de la base.
        Agir("paletteFiche", new { greffe = "DEV", numero = "2026J00187", siren = "442576765", libelle = "MARTIN PARTIE", type = "partie" });
        Exiger(plan.Vue().Dossier is { Numero: "2026J00187", Objet: "MARTIN PARTIE", Type: "JUD" }
               && !AffairesOuvertes.DeLaBase(Greffe).Any(a => a.Numero == "2026J00187"),
            $"une partie du greffe de la session s'ouvre en affaire judiciaire, sans etre retenue en RCS ({plan.Vue().Dossier?.Numero} · {plan.Vue().Dossier?.Type})");
        Exiger(serveur.Requetes.All(r => r.StartsWith("GET ", StringComparison.Ordinal)), "lecture seule : aucune ecriture vers le serveur");

        foreach (var s in new[] { sans, plan }) s.DisposeAsync().AsTask().GetAwaiter().GetResult();
    }

    /// <summary>La route du lot 2 telle que la palette la lit : les greffes visibles depuis 3801 (DEV), trois fiches pour
    /// « rognart myriame » (une par greffe), une pour « pourtoyen georges », un 503 de l'index et un serveur muet ; et par
    /// pages (n, depuis) : 120 lignes pour « pizza », et « suite en panne » dont seule la premiere page repond.</summary>
    private sealed class FauxServeurNational : HttpMessageHandler
    {
        public List<string> Requetes { get; } = [];

        private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

        private static readonly FicheNationale[] Rognart =
        [
            new("RECETTE-DIRIGEANT-779", "RECETTE", "dirigeant", "ROGNARD Myriame", null, "2019B00456", null, "approchant"),
            new("DEV-PARTIE-12", "DEV", "partie", "ROGNARD Myriam", null, null, null, "approchant"),
            new("ST_ETIENNE_QUALIF-ENTREPRISE-5", "ST_ETIENNE_QUALIF", "entreprise", "ROGNARD SARL", "517528204", null, "SAINT-ETIENNE", "approchant"),
        ];

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage requete, CancellationToken ct)
        {
            var chemin = requete.RequestUri!.AbsolutePath;
            var question = System.Web.HttpUtility.ParseQueryString(requete.RequestUri.Query);
            var q = question["q"] ?? "";
            var greffes = question["greffes"];
            var depuis = question["depuis"];
            Requetes.Add($"{requete.Method} {chemin}{(q.Length > 0 ? "?q=" + q : "")}{(greffes is null ? "" : "&greffes=" + greffes)}"
                         + (depuis is null ? "" : "&depuis=" + depuis));
            if (requete.Method != HttpMethod.Get) return Task.FromResult(new HttpResponseMessage(HttpStatusCode.MethodNotAllowed));
            if (chemin == "/recherche/nationale/3801/greffes")
                return Task.FromResult(Reponse(new GreffesNationaux("DEV",
                [
                    new GreffeVisible("DEV", ["entreprise", "etablissement", "dirigeant", "partie", "dossier_judiciaire"]),
                    new GreffeVisible("RECETTE", ["entreprise", "etablissement", "dirigeant", "partie", "dossier_judiciaire"]),
                    new GreffeVisible("ST_ETIENNE_QUALIF", ["entreprise", "etablissement", "dirigeant", "partie", "dossier_judiciaire"]),
                ])));
            if (chemin != "/recherche/nationale/3801") return Task.FromResult(new HttpResponseMessage(HttpStatusCode.NotFound));
            string[] filtre = greffes is null ? ["DEV", "RECETTE", "ST_ETIENNE_QUALIF"] : greffes.Split(',');
            FicheNationale[] fiches;
            switch (q)
            {
                case "rognart myriame": fiches = Rognart; break;
                case "pourtoyen georges":
                    fiches = [new("ST_ETIENNE_QUALIF-ENTREPRISE-9", "ST_ETIENNE_QUALIF", "entreprise", "POURTOYAN Georges", "421760612", null, null, "approchant")];
                    break;
                case "index en panne":
                    return Task.FromResult(new HttpResponseMessage(HttpStatusCode.ServiceUnavailable)
                    {
                        Content = new StringContent(JsonSerializer.Serialize(new RefusGreffe(
                            "Recherche nationale indisponible : le moteur de recherche http://127.0.0.1:9200 est injoignable (refus)."), Json),
                            Encoding.UTF8, "application/json"),
                    });
                case "serveur muet": throw new HttpRequestException("Aucune connexion n'a pu etre etablie (faux serveur).");
                case "pizza" or "suite en panne":
                {
                    if (q == "suite en panne" && depuis is not null) throw new HttpRequestException("Aucune connexion n'a pu etre etablie (faux serveur).");
                    var total = q == "pizza" ? 120 : 80;
                    var n = int.Parse(question["n"] ?? "20", System.Globalization.CultureInfo.InvariantCulture);
                    var premiere = int.Parse(depuis ?? "0", System.Globalization.CultureInfo.InvariantCulture);
                    var page = Enumerable.Range(premiere, Math.Max(Math.Min(n, total - premiere), 0))
                        .Select(i => new FicheNationale($"DEV-ENTREPRISE-{i}", "DEV", "entreprise", $"PIZZA {i}", null, null, null, "debut"));
                    return Task.FromResult(Reponse(new ResultatRechercheNationale(q, filtre, [.. page], total, false, premiere + n < total)));
                }
                default: fiches = []; break;
            }
            return Task.FromResult(Reponse(new ResultatRechercheNationale(q, filtre, [.. fiches.Where(f => filtre.Contains(f.Greffe))])));
        }

        private static HttpResponseMessage Reponse<T>(T corps)
            => new(HttpStatusCode.OK) { Content = new StringContent(JsonSerializer.Serialize(corps, Json), Encoding.UTF8, "application/json") };
    }

    /// <summary>Le serveur de RIG tel que l'ecran « Dossier RCS » le lit (RoutesEcransGeneres.Lignes et .Fiche), pour deux
    /// dossiers RCS de RIG_DEV, un non-inscrit au meme SIREN, un homonyme reel d'une affaire de demonstration et une panne.</summary>
    private sealed class FauxServeurDossiers : HttpMessageHandler
    {
        public List<string> Requetes { get; } = [];

        /// <summary>Retient la reponse au SIREN 347 841 520 : la palette est lue avant que la base reponde.</summary>
        public TaskCompletionSource Liberer { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

        private static readonly Dictionary<string, (string Nom, string Gestion, string Siren)> Dossiers = new()
        {
            ["D-4645"] = ("ALEX K", "2000 B 00131", "429 460 983"),
            ["D-22101"] = ("CRYOPLANTES", "1994 B 00167", "347 841 520"),
            ["D-900"] = ("HOMONYME REEL", "2026 B 01067", "999 999 999"),
            // Le dossier d'une ligne de liste (JouerDossierDUneLigne) : un SIREN a deux dossiers, l'ancien radie, et un SIREN radie seul.
            ["D-70"] = ("ANCIENNE SARL", "2001 B 00070", "412 000 777"),
            ["D-71"] = ("NOUVELLE SARL", "2015 B 00042", "412 000 777"),
            ["D-88"] = ("RADIEE SEULE", "2001 B 00001", "412 000 888"),
        };

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage requete, CancellationToken ct)
        {
            var chemin = requete.RequestUri!.AbsolutePath;
            var question = Uri.UnescapeDataString(requete.RequestUri.Query);
            Requetes.Add($"{requete.Method} {chemin}{question}");
            // La fiche d'une demande (TRA-001, RoutesSocleDemandes.Fiche ; lot 48) : D2635600005 connue, D2635600500 en panne, toute autre absente.
            if (requete.Method == HttpMethod.Post && chemin == RoutesSocleDemandes.Pour(RoutesSocleDemandes.Fiche, "3801"))
            {
                var numero = JsonSerializer.Deserialize<DemandeVisee>(await requete.Content!.ReadAsStringAsync(ct), Json)?.Numero ?? "";
                Requetes[^1] += " " + numero;
                return numero switch
                {
                    "D2635600005" => Reponse(new FicheDemande("D2635600005", "BANDE JAUNE comptes 2025 - parcours lot 47", "", "", "2024B00408", "", "DCA",
                        "DCA depot des comptes annuels", "Q", "Qualifiée", false, "", "", new DateTime(2026, 12, 22, 10, 5, 0), null,
                        [new EtatPossible("Q", "Qualifiée")], true, false, "e", false)),
                    "D2635600500" => new HttpResponseMessage(HttpStatusCode.ServiceUnavailable) { Content = new StringContent("{\"motif\":\"base muette\"}") },
                    _ => new HttpResponseMessage(HttpStatusCode.NotFound)
                         { Content = new StringContent($"{{\"motif\":\"Demande introuvable dans la base du greffe ({numero}).\"}}") },
                };
            }
            if (requete.Method != HttpMethod.Get) return new HttpResponseMessage(HttpStatusCode.MethodNotAllowed);
            const string Fiches = "/ecrans-generes/3801/PROC_VDOSSIER/fiches/";
            if (chemin.StartsWith(Fiches, StringComparison.Ordinal) && Dossiers.TryGetValue(chemin[Fiches.Length..], out var f))
                return Reponse(new FicheEcran("PROC_VDOSSIER", chemin[Fiches.Length..], f.Nom,
                [
                    new SectionFiche("Identité", [new ChampFiche("Dénomination", f.Nom), new ChampFiche("Numéro de gestion", f.Gestion),
                                                  new ChampFiche("SIREN", f.Siren), new ChampFiche("Date d'immatriculation", "2000-02-11")]),
                    new SectionFiche("Documents", []),
                ]));
            if (chemin != "/ecrans-generes/3801/PROC_VDOSSIER/lignes") return new HttpResponseMessage(HttpStatusCode.NotFound);
            // L'etat d'une ligne « Dossier RCS » radiee est « Validee » (LecteurDossierRcs.cs, regle d'etat).
            static LigneLue Ligne(string id, string groupe, string etat = "AFaire")
                => new(Dossiers.TryGetValue(id, out var x) ? x.Nom : id, "", groupe, etat, []) { Id = id };
            LigneLue[] lignes;
            switch (question)
            {
                case "?critere=Numéro=2000B00131" or "?critere=Numéro=429460983": lignes = [Ligne("D-4645", "Dossier RCS")]; break;
                case "?critere=Numéro=347841520":
                    await Liberer.Task.WaitAsync(ct);
                    lignes = [Ligne("N-77", "Non-inscrit"), Ligne("D-22101", "Dossier RCS")];
                    break;
                case "?critere=Numéro=2026B01067": lignes = [Ligne("D-900", "Dossier RCS")]; break;
                case "?critere=Numéro=412000777": lignes = [Ligne("D-70", "Dossier RCS", "Validee"), Ligne("D-71", "Dossier RCS")]; break;
                case "?critere=Numéro=412000888": lignes = [Ligne("D-88", "Dossier RCS", "Validee")]; break;
                case "?critere=Numéro=200100251":
                    return new HttpResponseMessage(HttpStatusCode.ServiceUnavailable) { Content = new StringContent("{\"motif\":\"base muette\"}") };
                case "?critere=Numéro=2001B00251":
                    return new HttpResponseMessage(HttpStatusCode.ServiceUnavailable) { Content = new StringContent("{\"motif\":\"base muette\"}") };
                default: lignes = []; break;
            }
            return Reponse(new LignesEcran("PROC_VDOSSIER", true, lignes, lignes.Length, 200) { Cherchee = true, Chercheur = true });
        }

        private static HttpResponseMessage Reponse<T>(T corps)
            => new(HttpStatusCode.OK) { Content = new StringContent(JsonSerializer.Serialize(corps, Json), Encoding.UTF8, "application/json") };
    }
}
