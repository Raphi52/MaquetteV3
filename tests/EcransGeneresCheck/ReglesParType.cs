using System.IO;
using RigV3.Contrats.EcransGeneres;
using RigV3.Serveur.Socle.EcransGeneres;
using RigV3Desktop.Pont.EcransGeneres;

/// <summary>
/// LES SECTIONS ET CHAMPS DE L'ENDETTEMENT SELON LE TYPE (plan-502d009e, lot 1, 30/12/2026) : pour CHAQUE type de INSCRIPTION_PARAMETRE (RIG_DEV, ParametresInscription.rigdev.txt),
/// ce que la V3 montre et exige (ReglesInscription, ReglesDeSaisie) face a la regle de RIG v2 relue ici directement des parametres (OPEG_INSCRIPTION._InitVisibility : 0 masque,
/// 1 et 3 obligatoire, 2 et 4 facultatif). Un parametre qui n'est ni compare ni explique dans <see cref="Ecarts"/> est rouge.
/// </summary>
static class ReglesParType
{
    /// <summary>Ce que la V3 ne montre pas encore, ou autrement, et pourquoi. Le lot qui ajoute un champ ote sa ligne d'ici et la compare.</summary>
    static readonly Dictionary<string, string> Ecarts = new()
    {
        ["GererCreancierResolution"] = "0 pour tous les types de RIG v2 : aucun greffe ne montre ce champ",
        ["NbAnneeDeValiditeProv"] = "peremption provisoire d'un nantissement judiciaire : calculee par l'ecrivain, rien a montrer", ["NbMoisDeValiditeProv"] = "idem NbAnneeDeValiditeProv",
        ["NbJourMaxApresActeEndDate"] = "delai entre l'acte et l'inscription, controle de l'ecrivain, rien a montrer", ["NbJoursAvantDiffusion"] = "date de diffusion, calculee par l'ecrivain",
        ["NbMoisAvantDiffusion"] = "date de diffusion, calculee par l'ecrivain", ["IsObliDatePeremption"] = "la peremption est calculee, jamais saisie dans la V3",
        ["IsObliDebAddressInRessort"] = "adresse du debiteur hors du ressort : controle de l'ecrivain, sur l'adresse du dossier ou saisie", ["GererCertifRadiation"] = "edition de la radiation, pas de l'inscription",
    };

    static readonly string[] Compares =
    [
        "EtatCreancier", "IsObliCreancierAdresse", "EtatDomicileElu", "EtatCreEnd", "IsObliCreEndMontant", "EtatCreEndDateExpiration", "EtatCreEndDateExigibilite", "EtatBienCon",
        "EtatBienConDescription", "EtatBateau", "EtatActeEnd", "EtatActeEndReponseImpaye", "EtatActeEndDureeValidite", "EtatWarrant", "EtatActIns", "EtatActInsSiren", "EtatActInsVilleRcs", "EtatActInsAdresse",
        "EtatActInsNumDepot", "EtatActInsDateDepot", "GererCertifInpi", "GererDemandeProvision", "GererCertifMentionMarge", "NbAnneeDeValidite", "NbMoisDeValidite",
        // Les champs du lot 2.
        "EtatDateEffet", "EtatDebEndMatriculeEmplo", "EtatBienConAdresse", "EtatBienConDesignContrat", "EtatBienConImmatBien", "EtatBienConPrix", "EtatBienConAutresElements", "GererBienConDeplacement",
        "GererBienConFactuAnnexBor", "EtatCreEndTauxInteret", "EtatCreEndCreancesFutures", "EtatCreEndDateEcheance", "EtatCreEndActionResol", "EtatCreEndAlienerFongible", "EtatCreEndAlienerParSoc",
        "EtatCreEndConvPartArt244", "EtatCreEndDeplaceFongible", "EtatCreEndDisposPart", "EtatCreEndElementsPropInt", "EtatCreEndExistePacteCom", "GererCreEndSaufMemoire",
        // Le lot 7 : un navire (EtatBateau) ou un bateau fluvial (EtatBateauHF).
        "EtatBateau", "EtatBateauHF",
    ];

    const string Masque = "Masque", Facultatif = "Facultatif", Obligatoire = "Obligatoire";

    /// <summary>La lecture de RIG v2 : etat attendu par cle de l'ecran, quand l'agent a choisi ce type et, pour un warrant, le locataire avec avis.</summary>
    static Dictionary<string, string> AttenduV2(string type, Func<string, string> p)
    {
        string A(string nom) => p(nom) switch { "0" => Masque, "1" or "3" => Obligatoire, "2" or "4" => Facultatif, var v => $"valeur inconnue {v}" };
        bool Plusieurs(string nom) => p(nom) is "3" or "4";
        string Sous(string etape, string champ) => etape == Masque ? Masque : champ;
        string Si(bool oui) => oui ? Facultatif : Masque;
        var creancier = A("EtatCreancier");
        var montant = p("IsObliCreEndMontant") == "1" ? Obligatoire : Facultatif;
        var creance = Sous(A("EtatCreEnd"), montant);
        var bien = type == "NP" ? Masque : A("EtatBienCon");
        var acte = A("EtatActeEnd");
        var warrant = A("EtatWarrant");
        // Avec un warrant, le locataire avec avis avise un acteur : il est alors exige (OPE_WARRANT.cs:83-94).
        var acteur = A("EtatActIns") != Masque && warrant != Masque ? Obligatoire : A("EtatActIns");
        var prix = A("EtatBienConPrix") == Masque ? Masque : Obligatoire;
        return new()
        {
            ["Bateau"] = A("EtatBateau") != Masque ? A("EtatBateau") : A("EtatBateauHF"), ["Bateau › Numéro du bateau"] = A("EtatBateau") != Masque ? A("EtatBateau") : A("EtatBateauHF"),
            ["Bateau › Commander l'état des inscriptions du navire"] = Si(p("EtatBateau") != "0"),
            ["Débiteur"] = Obligatoire, ["Inscription"] = Obligatoire, ["Inscription › N° de l'inscription renouvelée"] = Si(type == "T"),
            ["Créancier"] = creancier, ["Créancier › Nom du créancier"] = Sous(creancier, Obligatoire),
            ["Créancier › Adresse du créancier"] = Sous(creancier, p("IsObliCreancierAdresse") == "1" ? Obligatoire : Facultatif),
            ["Créancier › Domicile élu"] = Sous(creancier, A("EtatDomicileElu")), ["Autres créanciers"] = Si(Plusieurs("EtatCreancier")),
            ["Créance"] = creance, ["Créance › Montant total"] = creance,
            ["Créance › Date d'expiration"] = Sous(creance, A("EtatCreEndDateExpiration")), ["Créance › Date d'exigibilité"] = Sous(creance, A("EtatCreEndDateExigibilite")),
            ["Débiteur › Matricule employeur"] = A("EtatDebEndMatriculeEmplo"), ["Inscription › Date d'effet"] = A("EtatDateEffet"),
            ["Créance › Taux d'intérêt"] = Sous(creance, A("EtatCreEndTauxInteret")), ["Créance › Date d'échéance"] = Sous(creance, A("EtatCreEndDateEcheance")),
            ["Créance › Créances futures"] = Sous(creance, A("EtatCreEndCreancesFutures")), ["Créance › Sauf mémoire"] = Sous(creance, Si(p("GererCreEndSaufMemoire") == "1")),
            ["Créance › Dispositions particulières"] = Sous(creance, A("EtatCreEndDisposPart")),
            ["Créance › Convention particulière (article 244 du code des douanes)"] = Sous(creance, A("EtatCreEndConvPartArt244")),
            ["Créance › Faculté d'aliéner les choses fongibles"] = Sous(creance, A("EtatCreEndAlienerFongible")), ["Créance › Faculté de déplacer les choses fongibles"] = Sous(creance, A("EtatCreEndDeplaceFongible")),
            ["Créance › Faculté d'aliéner les parts sociales"] = Sous(creance, A("EtatCreEndAlienerParSoc")), ["Créance › Action résolutoire"] = Sous(creance, A("EtatCreEndActionResol")),
            ["Créance › Pacte commissoire"] = Sous(creance, A("EtatCreEndExistePacteCom")), ["Créance › Marque, brevet, dessin ou modèle"] = Sous(creance, A("EtatCreEndElementsPropInt")),
            ["Bien concerné › Désignation du contrat"] = Sous(bien, A("EtatBienConDesignContrat")), ["Bien concerné › Immatriculation"] = Sous(bien, A("EtatBienConImmatBien")),
            // Avec un prix visible, RIG v2 en exige au moins un des trois : aucun saisi, chacun est demande.
            ["Bien concerné › Prix du matériel"] = Sous(bien, prix), ["Bien concerné › Prix des marchandises"] = Sous(bien, prix), ["Bien concerné › Prix des éléments incorporels"] = Sous(bien, prix),
            ["Bien concerné › Autres éléments"] = Sous(bien, A("EtatBienConAutresElements")), ["Bien concerné › Matériel susceptible d'être déplacé"] = Sous(bien, Si(p("GererBienConDeplacement") == "1")),
            ["Bien concerné › Facture annexée au bordereau"] = Sous(bien, Si(p("GererBienConFactuAnnexBor") == "1")), ["Bien concerné › Adresse du bien"] = Sous(bien, A("EtatBienConAdresse")),
            ["Bien concerné › Biens suivants"] = Sous(bien, Si(Plusieurs("EtatBienCon"))), ["Bien concerné › Type de bien"] = Sous(bien, Si(type is not ("G" or "NP"))),
            ["Bien concerné › Catégorie du bien"] = Sous(bien, Si(type == "G")),
            ["Bien concerné"] = bien, ["Bien concerné › Désignation du bien"] = Sous(bien, A("EtatBienConDescription")),
            ["Parts nanties"] = type == "NP" ? A("EtatBienCon") : Si(type == "G"),
            ["Acte d'endettement"] = acte, ["Acte d'endettement › Code de l'acte"] = Sous(acte, Obligatoire), ["Acte d'endettement › Actes suivants"] = Si(Plusieurs("EtatActeEnd")),
            ["Acte d'endettement › Réponse à l'impayé"] = Sous(acte, A("EtatActeEndReponseImpaye")), ["Acte d'endettement › Durée de validité de l'acte"] = Sous(acte, A("EtatActeEndDureeValidite")),
            ["Acte d'endettement › Localisation de l'auteur"] = Masque, ["Acte d'endettement › Date d'enregistrement"] = Masque, ["Acte d'endettement › Lieu d'enregistrement"] = Masque,
            ["Warrant"] = warrant, ["Acteur avisé"] = acteur, ["Acteur avisé › Raison sociale ou nom"] = Sous(acteur, Obligatoire),
            ["Acteur avisé › SIREN"] = Sous(acteur, A("EtatActInsSiren")), ["Acteur avisé › Ville du RCS"] = Sous(acteur, A("EtatActInsVilleRcs")), ["Acteur avisé › Adresse"] = Sous(acteur, A("EtatActInsAdresse")),
            ["Acteur avisé › Numéro de dépôt"] = Sous(acteur, A("EtatActInsNumDepot")), ["Acteur avisé › Date de dépôt"] = Sous(acteur, A("EtatActInsDateDepot")),
            ["Mention et commentaire › Nantissement judiciaire"] = Si(type == "N"),
            ["Éditions › Certificat INPI"] = Si(p("GererCertifInpi") == "1"), ["Éditions › Demande de provision"] = Si(p("GererDemandeProvision") == "1"),
            ["Éditions › Sans certificat de mention en marge"] = Si(p("GererCertifMentionMarge") == "1"),
        };
    }

    public static void Controler(string racine, DescripteurEcran ecran, Action<bool, string> exiger)
    {
        var lignes = File.ReadAllLines(Path.Combine(racine, "tests/EcransGeneresCheck/ParametresInscription.rigdev.txt")).Where(l => l.Length > 0 && l[0] != '#').Select(l => l.Split('|', 3))
            .Select(l => (Type: l[0], Libelle: l[1], Parametres: l[2].Split(';').Select(p => p.Split('=', 2)).ToDictionary(p => p[0], p => p[1]))).ToArray();
        var defaut = lignes.Single(l => l.Type == "*").Parametres;
        var types = lignes.Where(l => l.Type != "*").ToArray();
        // Comme rcs.ReglageSurete les porte : le defaut sans type, la surcharge avec, des l'origine.
        var table = lignes.SelectMany(l => l.Parametres.Select(p => (Type: l.Type == "*" ? null : l.Type, Nom: p.Key, Valeur: p.Value, Activation: new DateTime(1800, 1, 1)))).ToArray();
        RegleDeSaisie Regle(string type) => ReglesInscription.Regle(new TypeRegle(type, types.Single(t => t.Type == type).Libelle, ReglesInscription.Reglages(table, type, DateTime.Today),
            [new ActeAdmis("NOT", "Acte notarié", true, true), new ActeAdmis("SSP", "Acte sous seing privé", false, false)]));

        var clesEcran = ecran.Marches.SelectMany(e => e.Champs.Select(c => $"{e.Titre} › {c.Libelle}").Prepend(e.Titre)).ToHashSet();
        var ecarts = new List<string>();
        var compares = 0;
        foreach (var t in types)
        {
            var regle = Regle(t.Type);
            string P(string nom) => t.Parametres.GetValueOrDefault(nom, defaut[nom]);
            var attendu = AttenduV2(t.Type, P);
            foreach (var (cle, etat) in attendu)
            {
                compares++;
                // L'etape est supposee commencee par ce champ : son exigence propre se voit aussi dans une etape facultative.
                string? Lu(string c) => c == "Warrant › Qualité du débiteur" && P("EtatWarrant") != "0" ? "Locataire avec avis au propriétaire" : c == cle ? "x" : null;
                var v3 = ReglesDeSaisie.Etat(regle, cle, Lu);
                if (v3 != etat) ecarts.Add($"{t.Type} « {cle} » : V3 {v3}, RIG v2 {etat}");
            }
            foreach (var cle in regle.Champs.Keys.Where(c => !clesEcran.Contains(c))) ecarts.Add($"{t.Type} : la regle nomme « {cle} », absent de l'ecran");
            var (a, m) = (int.TryParse(P("NbAnneeDeValidite"), out var an) ? an : 0, int.TryParse(P("NbMoisDeValidite"), out var mo) ? mo : 0);
            var duree = (a, m) switch { (0, 0) => null, (1, 0) => "1 an", (_, 0) => $"{a} ans", (0, _) => $"{m} mois", (1, _) => $"1 an et {m} mois", _ => $"{a} ans et {m} mois" };
            if (regle.Validite != duree) ecarts.Add($"{t.Type} : duree V3 « {regle.Validite} », RIG v2 « {duree} »");
            var plusieurs = new[] { ("Créancier", "EtatCreancier"), ("Bien concerné", "EtatBienCon"), ("Acte d'endettement", "EtatActeEnd") }.Where(x => P(x.Item2) is "3" or "4").Select(x => x.Item1).Prepend("Débiteur");
            if (!plusieurs.ToHashSet().SetEquals(regle.Multiples)) ecarts.Add($"{t.Type} : etapes multiples V3 {string.Join(", ", regle.Multiples)}");
        }
        exiger(types.Length == 32 && ecarts.Count == 0, $"endettement selon le type : {types.Length} types, {compares} etapes et champs compares a RIG v2, {ecarts.Count} ecart non explique"
            + (ecarts.Count == 0 ? "" : " : " + string.Join(" ; ", ecarts.Take(12))));
        var noms = lignes.SelectMany(l => l.Parametres.Keys).Distinct().ToArray();
        var muets = noms.Where(n => !Compares.Contains(n) && !Ecarts.ContainsKey(n)).ToArray();
        exiger(muets.Length == 0, $"chacun des {noms.Length} parametres de RIG v2 est compare ({Compares.Length}) ou explique ({Ecarts.Count})" + (muets.Length == 0 ? "" : " ; muets : " + string.Join(", ", muets)));

        // LES REFUS ET LEURS JUMEAUX ACCEPTES : la meme saisie, au champ pres.
        string[] Refus(string type, Dictionary<string, string> saisie)
        {
            var erreurs = new List<ChampEnErreur>();
            ReglesDeSaisie.Controler(Regle(type), saisie.GetValueOrDefault, erreurs);
            return [.. erreurs.Select(e => $"{e.Champ} = {e.Message}")];
        }
        Dictionary<string, string> Complete(params (string Cle, string Valeur)[] plus)
        {
            var s = new Dictionary<string, string>
            {
                ["Débiteur › Numéro de gestion"] = "2013B13301", ["Inscription › Type d'inscription"] = "x", ["Créancier › Nom du créancier"] = "PEAC", ["Créancier › Adresse du créancier"] = "29 rue du Louvre",
                ["Créancier › Code postal"] = "75002", ["Créancier › Ville"] = "Paris",
            };
            foreach (var (c, v) in plus) if (v.Length > 0) s[c] = v; else s.Remove(c);
            return s;
        }
        const string LeBien = "Bien concerné › Désignation du bien", LActe = "Acte d'endettement › Code de l'acte";
        void Cas(string quoi, string type, Dictionary<string, string> saisie, params string[] attendus)
        {
            var lus = Refus(type, saisie);
            exiger(lus.SequenceEqual(attendus), $"endettement, type {type}, {quoi}" + (lus.SequenceEqual(attendus) ? "" : $" : lu [{string.Join(" | ", lus)}]"));
        }
        Cas("sans bien : refuse", "C", Complete(), $"{LeBien} = « Désignation du bien » est obligatoire pour « Crédit-bail ».");
        Cas("avec son bien : accepte", "C", Complete((LeBien, "Pelleteuse")));
        Cas("sans bien (le type n'en a pas) : accepte", "S", Complete(("Débiteur › Matricule employeur", "2110000001")));
        Cas("sans matricule employeur : refuse", "S", Complete(), "Débiteur › Matricule employeur = « Matricule employeur » est obligatoire pour « Privilège de la Sécurité sociale ».");
        Cas("avec un bien (le type n'en a pas) : refuse", "S", Complete(("Débiteur › Matricule employeur", "2110000001"), (LeBien, "Pelleteuse")), $"{LeBien} = L'étape « Bien concerné » ne sert pas pour « Privilège de la Sécurité sociale » avec les choix faits : videz ses champs.");
        Cas("sans acte : refuse", "E", Complete(("Créance › Montant total", "10")), $"{LActe} = « Code de l'acte » est obligatoire pour « Certificat de non-paiement ».");
        Cas("avec son acte sous seing prive : accepte", "E", Complete(("Créance › Montant total", "10"), (LActe, "SSP")));
        Cas("acte notarie sans date ni auteur : refuse", "E", Complete(("Créance › Montant total", "10"), (LActe, "NOT")), "Acte d'endettement › Date de l'acte = « Date de l'acte » est obligatoire pour « Certificat de non-paiement ».",
            "Acte d'endettement › Auteur de l'acte = « Auteur de l'acte » est obligatoire pour « Certificat de non-paiement ».");
        Cas("ni bien ni parts : refuse", "G", Complete((LActe, "SSP")), $"{LeBien} = « Désignation du bien » est obligatoire pour « Gage sans dépossession ».");
        Cas("parts saisies, sans bien : accepte", "G", Complete((LActe, "SSP"), ("Parts nanties › Sociétés dont les parts sont nanties", "[{\"Société\":\"SCI\"}]")));
        Cas("sans creancier ni creance (il n'en a pas) : accepte", "X", Complete(("Créancier › Nom du créancier", ""), ("Créancier › Adresse du créancier", ""), ("Créancier › Code postal", ""), ("Créancier › Ville", "")));

        // L'article d'une mention, d'un renouvellement ou d'une radiation, sans barème repris : dérivé de celui de l'inscription.
        foreach (var (inscription, formalite, attendu) in new[]
                 {
                     ("16-PNCB", "MM", "16-PNCBMM"), ("16-PNFC3", "MM", "16-PNFCMM"), ("16-PNCB", "R", "16-PNCB"), ("16-PNFC3", "R", "16-PNFCRT3|16-PNFCR3|16-PNFC3"), ("16-PNSS2", "R", "16-PNSSRT2|16-PNSSR2|16-PNSS2"),
                     ("16-PNCB", "REN", "16-PNCBRE|16-PNCBMM"), ("16-PNFC1", "REN", "16-PNFCRS1"), ("16-PNFC3", "REN", "16-PNFCRS3|16-PNFCRS2"),
                 })
        {
            var lu = string.Join("|", RigV3.Serveur.Socle.EcransGeneres.ArticlesInscriptionV2.DerivesDOrigine(inscription, formalite));
            exiger(lu == attendu, $"endettement, {inscription}, {formalite} : {attendu}" + (lu == attendu ? "" : $", lu {lu}"));
        }

        // Le palier de l'article, sans barème repris : les bornes de l'hypothèque maritime sont les siennes (Inscription.cs:2194-2196, :2221-2224).
        foreach (var (type, montant, attendu) in new[] { ("Q", 85_000m, 1), ("Q", 100_000m, 1), ("Q", 100_000.01m, 2), ("Q", 10_000_000m, 2), ("Q", 10_000_000.01m, 3), ("H", 7_799m, 1), ("H", 7_800m, 2), ("H", 41_600m, 4) })
        {
            var b = RigV3.Serveur.Socle.EcransGeneres.ArticlesInscriptionV2.BornesDOrigine(type);
            var lu = RigV3.Serveur.Socle.EcransGeneres.ArticlesInscriptionV2.Palier(type, montant, b[0], b[1], b[2]);
            exiger(lu == attendu, $"endettement, type {type}, créance de {montant} : palier {attendu}" + (lu == attendu ? "" : $", lu {lu}"));
        }
    }
}
