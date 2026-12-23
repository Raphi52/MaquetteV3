using RigV3.Contrats.EcransMain;
using RigV3Desktop;
using RigV3Desktop.Pont;

// UNE PROCÉDURE COLLECTIVE, UNE INSTANCE, UNE INSCRIPTION DANS LA PAGE (plan-000b8029, lot 6, 17/12/2026).
//
// Une tâche « Admission créance » porte le numéro de la procédure collective 2023RJ0021, une mention en marge celui de l'inscription
// 2024G000001 : la base n'a aucun dossier RCS à ces numéros, la page demande alors l'affaire qui les porte (RoutesDossierJudiciaire) et
// montre la sienne. Ce banc, comme le reste de DossierReelCheck, la joue contre un faux serveur qui rend ce que le vrai rend pour ces
// numéros (lus dans la base V3 de développement le 17/12/2026, réduits à quelques lignes) ; la lecture elle-même et sa comparaison avec
// RIG v2 : tests/EcransMainBaseCheck/DossierJudiciaire.cs (« judiciaire-copie »).

internal static partial class Programme
{
    private static DateTime Le(int a, int m, int j) => new(a, m, j);

    /// <summary>Ce que la route d'une affaire judiciaire rend : 2023RJ0021, une de ses instances et 2024G000001 ; rien pour les autres.</summary>
    internal static AffaireJudiciaireLue? Affaire(string numero) => numero switch
    {
        "2023RJ0021" => new(NaturesAffaire.ProcedureCollective, 25511, "2023RJ0021", "Liquidation judiciaire après RJ", "La SAS GROUPE GO SPORT", "958808776",
            new DossierLie("1995B00907", "GROUPE GO SPORT"), "",
            [
                new("Type de procédure", "Liquidation judiciaire après RJ"), new("Ouverture", "19/01/2023", true), new("Cessation des paiements", "05/01/2023", true),
                new("Solution", "Conversion en liquidation judiciair du 13/06/2023"), new("Régime", "LJ normale"), new("Catégorie juridique", "Société par actions simplifiée"),
                new("Juge commissaire titulaire", "M. GONON Bernard ; M. JEANNEL Philippe"),
            ],
            [
                new("decision-448286", Le(2026, 2, 18), Le(2026, 2, 18), "Ordo. JC approbation compte rendu fin de mission - acceptée", "2604900023", "2026JC00727",
                    "JC : demande d'approbation du compte rendu de fin de mission", "M. GONON Bernard"),
                new("decision-439359", Le(2025, 10, 1), Le(2025, 10, 1), "Ordonnance président acceptée", "", "2025OP06815", "OP : divers", "M. PASTEUR"),
            ],
            [
                new("evenement-1709276", "4APPFM", "Approbation CRFM par juge-commissai", true, Le(2026, 2, 18), null, null, null,
                    "Le 18/02/2026, Approbation du compte-rendu de fin de mission par le juge-commissaire"),
                new("evenement-1484736", "4CLO", "Examen clôture de la procédure", false, null, null, null, Le(2026, 6, 13), "Au plus tard le 13/06/2026, examen de la clôture de la procédure"),
            ],
            [new ElementLu("ged-266304", "Divers — juge GONON", Le(2026, 1, 22), "2023RJ0021-PIECEDIV-JUGE GONON-22/01/2026 10:14:16", new DocumentLu(EtatDocument.VidiGed, "pdf", 7), [])])
        {
            Editions = [new ElementLu("edition-4446001", "Délivrance jugement", Le(2026, 2, 20), "Édition pour La SAS GROUPE GO SPORT, demande D2602000001", new DocumentLu(EtatDocument.Base, "doc", 1, 4446001), [])],
        },
        "2024G000001" => new(NaturesAffaire.Inscription, 245789, "2024G000001", "Gage sans dépossession", "ALPES CONSIGNE", "888986056", null, "",
            [
                new("Type d'inscription", "Gage sans dépossession"), new("Débiteur", "ALPES CONSIGNE"), new("Inscription", "08/01/2024", true), new("Péremption", "08/01/2029", true),
                new("Créance", "200 000,00 EUR"), new("Créancier", "CAISSE CREDIT MUTUEL MEYLAN ILE VERTE"),
            ],
            [], [], [new ElementLu("endettement-1", "Formalité endettement", Le(2024, 1, 8), "Inscription n°2024G000001", new DocumentLu(EtatDocument.NonNumerise), [])]),
        _ => null,
    };

    /// <summary>La page d'une procédure collective et d'une inscription ouvertes par leur numéro, comme depuis « Mes tâches du jour ».</summary>
    private static void JouerLeJudiciaire(SessionPlanTravail plan, Action<SessionPlanTravail, string> ouvrir, Action<DossierVue, string> rienDeLaDemonstration)
    {
        static DossierVue D(SessionPlanTravail s) => s.Vue().Dossier ?? throw new InvalidOperationException("aucun dossier ouvert");
        static string Champ(DossierVue d, string libelle) => d.Sommaire.Champs.FirstOrDefault(c => c.Libelle == libelle)?.Valeur ?? "(absent)";
        static IEnumerable<LigneArbreVue> Tout(LigneArbreVue n) => n.Enfants.SelectMany(Tout).Prepend(n);
        static LigneArbreVue? Noeud(DossierVue d, string texte) => Tout(d.Arbre).FirstOrDefault(n => n.Texte == texte);

        // ---- La procédure collective : son débiteur, ses dates, son juge-commissaire ; la branche « Judiciaire » ; ni Kbis, ni dossier RCS.
        ouvrir(plan, "2023RJ0021");
        var pc = D(plan);
        Exiger(pc is { Numero: "2023RJ0021", Objet: "La SAS GROUPE GO SPORT", Type: "PC", Avis: { Etat: "lu", Relire: false }, Fiche: null, Etapes: null, Bandeau: null }
               && (Champ(pc, "Type"), Champ(pc, "Ouverture"), Champ(pc, "Juge commissaire titulaire"), Champ(pc, "SIREN"))
                  == ("Procédure collective", "19/01/2023", "M. GONON Bernard ; M. JEANNEL Philippe", "958 808 776"),
            $"2023RJ0021 : la procédure collective, son débiteur, ses dates, ses juges-commissaires ({string.Join(" · ", pc.Sommaire.Champs.Select(c => c.Libelle + " " + c.Valeur))})");
        // Les actions du tribunal (conv-3132, 23/12/2026 : sa page n'en avait aucune) : ni Kbis, ni registre ; un écran s'ouvre pour elle et y ramène.
        static string[] Codes(DossierVue d) => [.. d.Actions.SelectMany(v => v.Actions).Select(a => a.Code)];
        Exiger(Codes(pc).SequenceEqual(["imprimerArborescence", "depotsJudiciaires", "bodacc", "factures", "encaissements", "redaction", "envoyerDossier",
                                        "copierNumero", "copierSiren", "consultationJudiciaire", "audiences", "gedJudiciaire", "verrous"]),
            $"2023RJ0021 : sa barre a les actions du tribunal ({string.Join(", ", Codes(pc))})");
        plan.Agir("actionDossier", Valeur("consultationJudiciaire"));
        Exiger(plan.Vue().Proc is { Code: "PROC_CJUD", Ecran.Dossier: { Numero: "2023RJ0021", Vise: true } }, "2023RJ0021 : « Consultation judiciaire » s'ouvre sur elle");
        plan.Agir("ongletFermer", Valeur("PROC_CJUD"));
        plan.Agir("toutesActionsOuvrir", Valeur(null));
        var panneau = D(plan).ToutesActions!.Groupes.SelectMany(g => g.Ecrans).ToArray();
        bool Sur(string code) => panneau.Single(e => e.Code == code).SurLeDossier;
        Exiger(Sur("PROC_MPC") && Sur("PROC_CREANCESREEDIT") && !Sur("PROC_DCA") && !Sur("PROC_XAFF"),
            "2023RJ0021 : « Toutes les actions » met ses créances et sa fiche sur elle, pas les comptes annuels ni la correction d'une instance");
        plan.Agir("ecranDuDossier", Valeur(new { Operation = "Procédures collectives", Code = "PROC_DEP" }));
        Exiger(plan.Vue().Proc?.Ecran.Dossier is { Numero: "2023RJ0021", Champ: "Procédure › Numéro de procédure" }, "2023RJ0021 : un dépôt d'événement s'ouvre avec son numéro");
        plan.Agir("ongletFermer", Valeur("PROC_DEP"));
        Exiger(D(plan) is { Numero: "2023RJ0021", ToutesActions: null }, "2023RJ0021 : fermer l'écran ramène à elle");
        // Ni Kbis ni fiche : tant qu'aucune pièce n'est ouverte, la page dit où elles sont, au lieu d'un écran vide.
        Exiger(pc.Avis is { Titre: "Procédure collective 2023RJ0021" } avis && avis.Texte.Contains("dans l'arbre", StringComparison.Ordinal),
            $"2023RJ0021 : sans pièce ouverte, la colonne dit où sont les pièces ({pc.Avis?.Titre} : {pc.Avis?.Texte})");
        var lien = pc.Sommaire.Champs.SingleOrDefault(c => c.Ouvre is not null);
        Exiger(lien is { Libelle: "Dossier RCS", Valeur: "1995B00907 GROUPE GO SPORT", Ouvre: "1995B00907" }, $"le dossier RCS du débiteur est un lien ({lien?.Valeur})");
        var textes = Tout(pc.Arbre).Select(n => n.Texte).ToArray();
        Exiger(Noeud(pc, "Judiciaire") is not null && Noeud(pc, "Dossier RCS") is null && !textes.Any(t => t.Contains("Kbis", StringComparison.OrdinalIgnoreCase))
               && pc.Apercu?.Apercu?.Kbis is null && pc.Pieces == 6,
            $"une seule branche, « Judiciaire » : ni Kbis ni « Dossier RCS » ({string.Join(", ", pc.Arbre.Enfants.Select(e => e.Texte))}, {pc.Pieces} pièces)");
        Exiger(new[] { "Décisions", "Événements survenus", "Événements à venir", "Documents de la GED judiciaire", "Éditions" }.All(r => Noeud(pc, r) is not null)
               && Noeud(pc, "Décisions")!.Enfants.Select(e => e.Texte).SequenceEqual(["Ordo. JC approbation compte rendu fin de mission - acceptée", "Ordonnance président acceptée"]),
            "ses décisions (la plus récente d'abord), ses événements survenus et à venir, ses documents, ses éditions");
        // Un événement à venir n'est pas une pièce passée : son échéance est dans son libellé, l'historique ne le range pas.
        Exiger(pc.Historique.Select(h => h.Libelle).SequenceEqual(["Délivrance jugement", "Ordo. JC approbation compte rendu fin de mission - acceptée",
                   "Approbation CRFM par juge-commissai", "Divers — juge GONON", "Ordonnance président acceptée"]),
            $"l'historique : ses décisions, ses événements, ses documents et ses courriers, par date ({string.Join(", ", pc.Historique.Select(h => h.Date + " " + h.Libelle))})");
        rienDeLaDemonstration(pc, "2023RJ0021, la procédure collective");
        plan.Agir("arbreRubrique", Valeur(Noeud(pc, "Événements à venir")!.Id));
        Exiger(Noeud(D(plan), "Événements à venir")!.Enfants.Select(e => e.Texte).SequenceEqual(["Examen clôture de la procédure, au plus tard le 13/06/2026"]),
            $"un événement à venir dit son échéance ({string.Join(", ", Noeud(D(plan), "Événements à venir")!.Enfants.Select(e => e.Texte))})");

        // Une décision se lit dans la colonne du document ; une pièce de VidiGED dit qu'elle n'y est pas.
        plan.Agir("arbreActiver", Valeur(Noeud(pc, "Ordo. JC approbation compte rendu fin de mission - acceptée")!.Id));
        var apercu = D(plan).Apercu?.Apercu;
        Exiger(apercu is { Kbis: null, Document: null } && apercu.Feuilles.Length > 0 && apercu.Feuilles[0].Texte.Contains("Rendue le 18/02/2026", StringComparison.Ordinal)
               && apercu.Feuilles[0].Texte.Contains("Instance n°2026JC00727", StringComparison.Ordinal) && apercu.Feuilles[0].Texte.Contains("Juge : M. GONON Bernard", StringComparison.Ordinal),
            $"une décision s'ouvre en texte : sa date, son instance, son juge (« {apercu?.Feuilles.FirstOrDefault()?.Texte.Replace("\n", " / ")} »)");
        Exiger(D(plan) is { Poignee2: false } ouverte && ouverte.StyleCorps.StartsWith("grid-template-columns: 400px 10px minmax(0, 1fr) 10px minmax(240px, 20%);", StringComparison.Ordinal),
            $"une pièce ouverte va jusqu'au fil, sans colonne vide à sa droite ({D(plan).StyleCorps})");
        plan.Agir("arbreRubrique", Valeur(Noeud(D(plan), "Documents de la GED judiciaire")!.Id));
        plan.Agir("arbreActiver", Valeur(Noeud(D(plan), "Divers — juge GONON")!.Id));
        Exiger(D(plan).Apercu?.Apercu?.Document is { Etat: "absent", Titre: "Pièce numérisée non reprise" }, $"un document de la GED judiciaire : numérisé par RIG v2, non repris dans la GED V3, et dit ({D(plan).Apercu?.Apercu?.Document?.Titre})");
        rienDeLaDemonstration(D(plan), "2023RJ0021, une pièce ouverte");

        // Le lien ouvre le dossier RCS du débiteur.
        plan.Agir("ouvrirNumero", Valeur(lien!.Ouvre));
        plan.LectureDuDossier.GetAwaiter().GetResult();
        Exiger(D(plan) is { Numero: "1995B00907", Objet: "GROUPE GO SPORT", Avis: null } && Noeud(D(plan), "Dossier RCS") is not null, $"le lien ouvre le dossier RCS du débiteur ({D(plan).Numero} {D(plan).Objet})");

        // ---- L'inscription : son débiteur, son type, ses dates, sa créance ; sa branche « Inscriptions privilèges ».
        ouvrir(plan, "2024G000001");
        var ins = D(plan);
        Exiger(ins is { Objet: "ALPES CONSIGNE", Type: "Inscription", Avis: { Etat: "lu", Relire: false }, Pieces: 1 } && (Champ(ins, "Type"), Champ(ins, "Type d'inscription"), Champ(ins, "Débiteur"), Champ(ins, "Péremption"), Champ(ins, "Créance"))
                  == ("Inscription", "Gage sans dépossession", "ALPES CONSIGNE", "08/01/2029", "200 000,00 EUR") && Noeud(ins, "Inscriptions privilèges") is not null && Noeud(ins, "Dossier RCS") is null
               && ins.Sommaire.Champs.All(c => c.Ouvre is null),
            $"2024G000001 : l'inscription, son débiteur, sa créance ; sans dossier RCS dans cette base, aucun lien ({string.Join(" · ", ins.Sommaire.Champs.Select(c => c.Libelle + " " + c.Valeur))})");
        Exiger(Codes(ins).SequenceEqual(["imprimerArborescence", "bodacc", "factures", "encaissements", "envoyerDossier", "copierNumero", "copierSiren", "verrous"]),
            $"2024G000001 : une inscription n'est pas au rôle, sa barre n'a que ce qui vaut pour toute affaire ({string.Join(", ", Codes(ins))})");
        rienDeLaDemonstration(ins, "2024G000001, l'inscription");
    }
}
