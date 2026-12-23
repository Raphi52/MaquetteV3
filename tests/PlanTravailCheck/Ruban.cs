using RigV3Desktop;
using RigV3Desktop.Pont;

// LE RUBAN DE L'ENTETE DU DOSSIER suit ce que l'agent touche (conv-3132, 23/12/2026, « elle devrait etre evolutive en fonction de l'element
// du dossier que j'ai selectionne » ; Pont/PlanTravailRuban.cs). Joue ici sur la demonstration : quel onglet s'ouvre, ce qu'il porte, et
// que chaque bouton agit sur l'element choisi. Le rendu est a web/src/plan/Ruban.test.tsx.
internal static partial class Programme
{
    private static void JouerRuban()
    {
        var s = new SessionPlanTravail(null, null);
        s.Initialiser();
        void Faire(string geste, object? valeur = null) => s.Agir(geste, Valeur(valeur));
        DossierVue D() => s.Vue().Dossier!;
        ElementDossierVue? Element() => D().Ruban.Element;
        string Id(string texte) => Ligne(D().Arbre, texte)!.Id;
        foreach (var o in s.Vue().Onglets ?? []) Faire("ongletFermer", o.Code);

        Faire("elementAgir", "imprimer");
        Exiger(s.Vue() is { Dossier: null, Impression: null }, "ruban : sans affaire ouverte, un bouton ne fait rien");
        Faire("ouvrirNumero", "004176");
        Exiger(D().Ruban is { SurElement: false, Element: null }, "ruban : un dossier s'ouvre sur « Dossier », rien n'y est encore choisi");

        // --- Une rubrique, puis une piece : la couleur de l'onglet est celle du classeur.
        Faire("arbreDeplier");
        const string rubrique = "Depots d'actes";
        Faire("arbreRubrique", Id(rubrique));
        var teinte = Ligne(D().Arbre, rubrique)!.Groupe;
        Exiger(D().Ruban.SurElement && Element() is { Genre: "rubrique", Titre: rubrique } r && r.Groupe == teinte && teinte > 0
               && r.Pieces == Ligne(D().Arbre, rubrique)!.Compte && r.Pieces > 0 && r.Id == Id(rubrique),
            $"ruban : toucher une rubrique ouvre son onglet, a sa teinte ({teinte}), avec ses pieces ({Element()?.Pieces})");
        Faire("elementAgir", "imprimer");
        Exiger(s.Vue().Impression?.Libelle == $"{rubrique} ({Element()!.Pieces} pieces)", $"ruban : « Imprimer » porte la rubrique entiere (lu : {s.Vue().Impression?.Libelle})");
        Faire("fermerImpression");

        // --- « Tout deplier » ouvre aussi les sous-dossiers replies ; faux avant : ils gardaient leur propre repli.
        if (Ligne(D().Arbre, rubrique) is { Ouvert: false }) Faire("arbreRubrique", Id(rubrique));
        var sous = Ligne(D().Arbre, rubrique)!.Enfants.First(e => e.Icone == "dossier");
        Faire("arbreReplierDossier", sous.Id);
        Exiger(Element() is { Genre: "rubrique", ToutOuvert: false } se && se.Id == sous.Id && se.Groupe == teinte,
            "ruban : un sous-dossier a aussi son onglet, a la teinte de sa rubrique ; replie, il reste a deplier");
        Faire("arbreRubrique", Id(rubrique));
        Faire("arbreRubrique", Id(rubrique));
        Exiger(Element() is { ToutOuvert: false } && Ligne(D().Arbre, sous.Texte)!.Replie, "precondition : la rubrique ouverte, un sous-dossier replie");
        Faire("elementAgir", "deplier");
        Exiger(Element() is { ToutOuvert: true } && !Ligne(D().Arbre, sous.Texte)!.Replie, "ruban : « Tout déplier » ouvre la rubrique et ses sous-dossiers");
        Faire("elementAgir", "replier");
        Exiger(Element() is { ToutOuvert: false } && !Ligne(D().Arbre, rubrique)!.Ouvert, "ruban : « Tout replier » referme la rubrique");

        // --- Une piece, choisie dans l'historique, classeur replie : ses boutons agissent sur elle.
        Faire("arbreReplier");
        var piece = D().Historique.First(p => p.Groupe == teinte && p.Libelle != ArbreDemo.LibelleKbisAJour);
        Faire("historiqueOuvrir", piece.Id);
        Exiger(D().Ruban.SurElement && Element() is { Genre: "piece", Editable: true, Refus: null } p1 && p1.Titre == piece.Libelle && p1.Groupe == teinte,
            $"ruban : une piece ouverte depuis l'historique a son onglet ({Element()?.Titre})");
        Faire("elementAgir", "envoyer");
        Exiger(s.Vue().EnvoiMail?.Libelle == piece.Libelle, "ruban : « Envoyer par mail » porte la piece choisie");
        Faire("fermerMail");
        Faire("fermerApercu");
        Faire("elementAgir", "sauvegarder");
        Exiger(D().Apercu?.Apercu is { } a && a.Libelle == piece.Libelle && a.Message.StartsWith("Enregistre sous " + piece.Libelle),
            $"ruban : « Sauvegarder », document ferme, rouvre la piece et l'enregistre elle (lu : {D().Apercu?.Apercu?.Message})");
        Faire("elementAgir", "renommer");
        Exiger(!D().ArbreReplie && Lignes(D().Arbre).Single(l => l.Renomme).Id == piece.Id, "ruban : « Renommer » ouvre le classeur replie sur le nom a taper");
        Faire("arbreRenommer", new { Id = piece.Id, Texte = "Statuts relus" });
        Exiger(Element()?.Titre == "Statuts relus", "ruban : l'onglet suit le nouveau nom");

        // --- « Dossier » ne deselectionne pas ; une action du dossier qui montre une piece ne quitte pas « Dossier ».
        Faire("rubanOnglet", "dossier");
        Exiger(D().Ruban is { SurElement: false, Element.Titre: "Statuts relus" }, "ruban : revenir a « Dossier » garde l'onglet de l'element");
        Faire("actionDossier", "kbis");
        Exiger(D().Ruban is { SurElement: false, Element: { Genre: "piece" } } && Element()!.Titre == ArbreDemo.LibelleKbisAJour,
            "ruban : « Kbis a jour » donne son onglet au Kbis sans quitter « Dossier » (les boutons restent sous la souris)");
        Faire("rubanOnglet", "element");
        Exiger(D().Ruban.SurElement, "ruban : un clic sur l'onglet de l'element le montre");

        // --- Il survit a un detour par un ecran ; une piece supprimee n'a plus d'onglet.
        Faire("actionDossier", "factures");
        Faire("retourDossier");
        Exiger(D().Ruban is { SurElement: true, Element: not null }, "ruban : revenir d'un ecran retrouve l'element choisi");
        Faire("elementAgir", "dupliquer");
        Exiger(Element() is { Genre: "piece" } copie && copie.Titre.EndsWith("(copie)"), $"ruban : la copie devient l'element choisi ({Element()?.Titre})");
        Faire("arbreMenu", new { Element()!.Id, ClientX = 0, ClientY = 0 });
        Faire("menuSupprimer");
        Exiger(D().Ruban is { SurElement: false, Element: null }, "ruban : l'element supprime rend l'onglet « Dossier »");

        // --- Une fiche n'est pas un element : c'est le dossier.
        Faire("historiqueOuvrir", piece.Id);
        Faire("arbreActiver", Lignes(D().Arbre).First(l => l.Texte == InformationsDossier.LibelleNoeud).Id);
        Exiger(D().Ruban is { SurElement: false, Element: null }, "ruban : « Informations du dossier » est le dossier lui-meme");

        // --- Une etape : seulement quand les etapes sont a l'ecran.
        Faire("historiqueOuvrir", piece.Id);
        Faire("elementAgir", "editer");
        Exiger(D().Etapes is not null, "precondition : « Éditer » a ouvert les etapes");
        // Un requis vide : l'etape qui le porte a un champ a corriger.
        var fautive = Enumerable.Range(0, D().Etapes!.Pas.Length).First(i => { Faire("allerEtape", i); return D().Etapes!.Pages[i].Champs.Any(c => c.Obligatoire && c.Type == "text"); });
        var requis = D().Etapes!.Pages[fautive];
        Faire("ecrire", new { Etape = requis.Code, requis.Champs.First(c => c.Obligatoire && c.Type == "text").Colonne, Valeur = "" });
        Exiger(D().Etapes!.Pas[fautive].Manquants > 0, "precondition : un requis manque a cette etape");
        Faire("rubanOnglet", "dossier");
        Faire("etapeChoisir", fautive);
        Exiger(D().Ruban.SurElement && Element() is { Genre: "etape" } e1 && e1.Etape == fautive && e1.Titre == D().Etapes!.Pas[fautive].Titre,
            $"ruban : l'etape touchee a son onglet ({Element()?.Titre})");
        Faire("allerEtape", 0);
        Exiger(Element() is { Genre: "etape", Etape: 0 }, "ruban : son numero la choisit aussi");
        Faire("etapeChoisir", fautive);
        Faire("elementAgir", "champ");
        Exiger(D().Etapes!.Pages[fautive].Ouverte && D().Etapes!.Courante == fautive, "ruban : « Champ manquant » deplie l'etape fautive et y va");
        var multiple = Enumerable.Range(0, D().Etapes!.Pas.Length).First(i => { Faire("etapeChoisir", i); return Element()!.Multiple; });
        Faire("allerEtape", multiple);
        var fiches = D().Etapes!.Pages[multiple].Fiches!.Nombre;
        Faire("elementAgir", "ajouter");
        Exiger(D().Etapes!.Pages[multiple].Fiches!.Nombre == fiches + 1, $"ruban : « + Ajouter » ajoute une fiche a l'etape choisie ({fiches} puis {fiches + 1})");
        Faire("fermerEtapes");
        Exiger(D().Ruban is { SurElement: false, Element: null }, "ruban : les etapes fermees, l'etape n'a plus d'onglet");

        // --- Une ligne des editions ; un groupe n'en est pas une.
        var editions = D().Editions;
        var ligne = Array.FindIndex(editions, x => !x.EstGroupe);
        Faire("editionChoisir", ligne);
        Exiger(D().Ruban.SurElement && Element() is { Genre: "edition" } ed && ed.Ligne == ligne && ed.Titre == editions[ligne].Destinataire,
            $"ruban : le destinataire touche a son onglet ({Element()?.Titre})");
        if (Array.FindIndex(editions, x => x.EstGroupe) is >= 0 and var groupe)
        {
            Faire("editionChoisir", groupe);
            Exiger(Element()?.Ligne == ligne, "jumeau : une ligne de groupe ne se choisit pas");
        }

        // --- Un autre dossier repart de « Dossier ».
        Faire("ouvrirNumero", "004151");
        Exiger(D() is { Numero: "004151", Ruban: { SurElement: false, Element: null } }, "ruban : un autre dossier s'ouvre sur « Dossier »");
    }
}
