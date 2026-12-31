using System.Globalization;
using RigV3.Repetition;

// =====================================================// LA REPETITION DU TRANSFERT SUR DES COPIES DES BASES (REC-008 ; lot 8 du plan, 2026-11-21).
// Mode d'emploi complet : docs/reconstruction/recopie.md, « Repeter le transfert ».
//
//   RigV3.Repetition repeter (--source <chaine V2> | --sources <fichier> | --copie <chaine copie>)
//                    --rapport <dossier> [--accord <BASE>] [--max-lignes N] [--lot 50000]
//                    [--migrations <dossier>] [--garder] [--greffe <code>] [--echanges] [--gabarits-reda [<dossier>]]
//       pour chaque base : copie telle quelle sur ce poste (la source est LUE ; vrais noms, vrais documents),
//       transfert dans une base V3 neuve (regles provisoires pour les tables sans regle), controle des deux bases,
//       mesures ; rapport repetition-<date>.json et .md dans le dossier. --sources : une chaine par ligne.
//       Une source hors de ce poste exige --accord <son nom de base> ; la copie, elle, ne s'ecrit
//       QUE sur ce poste. --copie : une copie deja faite sur ce poste.
//   RigV3.Repetition feu --rapports <dossier> [--jour-j AAAA-MM-JJ] [--attendues 40] [--fenetre 10] [--parallele 1]
//       juge le feu vert de la beta ou du jour J sur la derniere repetition du dossier (CA03, CA04).
//   RigV3.Repetition retour (--source <chaine V2> --accord <BASE> | --copie <chaine copie> --mois N)
//                    --rapport <dossier> [--max-lignes N] [--mois N] [--fenetre 10] [--greffe <code>] [--garder]
//       la repetition du retour a l'ancien RIG (REC-007 CA07, RepetitionRetour.cs) : la repetition du transfert, le greffe
//       mis en beta, un mois d'affaires de la V3 (N demandes ; par defaut le mois le plus charge de la source), le retour
//       chronometre, le controle de nuit ensuite et sa contre-epreuve ; rapport retour-<date>.json et .md.
//   RigV3.Repetition supprimer --base rigv3_rep_<...>
//       supprime une base gardee par --garder, sur le serveur des bancs de ce poste seulement.
//   RigV3.Repetition donnees-dev [--source <chaine V2> --accord <BASE>] [--max-lignes 200] [--greffe 3801] [--refaire | --completer | --essai] [--echanges]
//       --echanges : exiger REC-016 depuis RepriseCommune__CommunV2 (copie locale), sans activer les echanges.
//       --gabarits-reda [<dossier>] (repeter, donnees-dev) : le TRANSFERT reprend les gabarits REDA du greffe dans soc.GabaritReda (SOC-064) ;
//                    sans dossier, C:\RIG\Reda\<greffe>\Editions ; un dossier sans gabarit arrete le transfert avant toute ecriture.
//                    [--fichier <json>] [--fichier-copie <json>] [--rapport <dossier>]
//       --fichier-copie : l'appel vient d'une copie de travail ; si une de ses migrations retire ou renomme, elle recoit un jeu a part, decrit
//                    dans ce fichier (JeuDeCopie.cs), et le jeu partage n'est pas migre.
//       les donnees de developpement de l'app (DonneesDev.cs) : copie de RIG_DEV (par defaut), transferee dans une
//       base V3, base commune avec le greffe au catalogue, agent choisi ; ecrit %LOCALAPPDATA%\RigV3\donnees-dev.json, que
//       donnees-dev.ps1 relit pour lancer le serveur. Deja pretes : rien n'est refait (--refaire pour les refaire) ; les migrations ecrites
//       depuis y sont jouees ; si l'elargissement
//       a change, les lignes qu'il demande en plus y sont AJOUTEES (CompleterCopie.cs) ; --completer : les chercher dans tous les cas ;
//       --essai : de meme, puis tout annuler.
//   RigV3.Repetition demandes-a-soi --demandes <id>[,<id>...] --fichier <donnees-dev.json a soi> [--affaires : et leur affaire entiere] [--source <chaine V2> --accord <BASE>] [--depuis <donnees-dev.json> : le jeu duplique, seulement lu, au lieu du jeu partage]
//       --judiciaires : des demandes d'une affaire ou d'une audience (2J, 2P...), leurs editions, l'instance entiere, ses decisions et leurs documents (DonneesDevAffaires.cs).
//   RigV3.Repetition demandes-a-soi --editions <id>[,<id>...] --fichier <donnees-dev.json a soi> [--registre : et leurs demandes du registre entieres]   (des editions judiciaires et leur affaire : « EditionsCheck --tirage --liste » les donne)
//       un jeu de dev a soi (les bases du jeu partage dupliquees) ou ces demandes de RIG_DEV entrent avec tout leur dossier, facture, editions et
//       annonce (JeuDeDemandes.cs) ; rappele, il y ajoute les suivantes. A supprimer ensuite (RigV3.Repetition supprimer).
//   RigV3.Repetition surveillances --fichier <donnees-dev.json a soi>
//       toutes les relances (RSURV) et injonctions (ISURV) des surveillances depuis 2025 et leurs reglages entrent dans le jeu a soi ; compte par nature, tirage au sort.
//   RigV3.Repetition surveillances-reculer --fichier <json> ; surveillances-listes --fichier <json>
//       le jeu ramene avant les relances de 2025-2026 ; la liste de chaque surveillance comparee a celle de RIG v2 (RejouerSurveillance.cs). Puis rejouer-surveillances et rejouer-injonctions (Rejeux.cs).
//   RigV3.Repetition <un rejeu> --demandes <id>[,<id>...] --serveur <http://127.0.0.1:51xx> --fichier <donnees-dev.json a soi> [--source <copie de la base V2>]
//       de vraies demandes de RIG v2 rejouees par l'ecran de la V3 dans un jeu a soi, et comparees ligne a ligne : la liste, une ligne par rejeu, est
//       Rejeux.cs. 0 aucun ecart, 4 des ecarts, 1 refusee par la V3, 2 non rejouee.
//   RigV3.Repetition tirer-demandes --codes <code>[,<code>...] [--nombre 20] [--depuis 2025-01-01] [--poste RIGAPP] [--source <chaine V2>] [--avant 2026-03-25] [--graine lot23] [--exclure <fichier>[,<fichier>]] [--sans-mere] [--geste-connu] [--hors-affaire IPCADSO] [--nom <debut du nom>]
//       des demandes validees de RIG_DEV tirees au sort, toujours les memes (Tirage.cs) : ce que « couvert » doit rejouer. La base est lue seulement.
//       --exclure docs/reconstruction/couverture-v2/ecrans.md : jamais une demande que l'inventaire cite deja ; --avant : jamais un essai ne apres la restauration de RIG_DEV.
//   RigV3.Repetition lignes-demande --demandes <id>[,<id>...] [--source <chaine V2>]
//       tout ce que RIG v2 a ecrit pour ces demandes, table par table (lettre recommandee, paraphes, coffre-fort, facture, editions).
//   RigV3.Repetition modele-processus --codes <code>[,<code>...] [--source <chaine V2>]
//       les etapes, operations, zones et editions d'un processus du moteur VB6, qui ne sont que dans la base (M_ETAPE, M_OPERATION, M_ULT).
//   RigV3.Repetition lots-a-soi --fichier <json> [--factures 20] [--graine lot11] ; puis rejouer-lots --serveur <http://127.0.0.1:51xx> --fichier <json> [--factures N]
//       de vrais lots d'INS_M (Inscriptions en masse) tires au sort par facturation, copies dans un jeu a soi, decides, valides et factures par la V3, compares ligne a ligne
//       a RIG v2 (RejouerInscriptionsMasse.cs) ; 0 aucun ecart, 4 des ecarts, 1 un refus. --demandes <facturations> : celles-la ; --reception <dossier> : les lots sont RECUS par le serveur (RecevoirLots.cs).
//   RigV3.Repetition lots-ins-s-a-soi --fichier <json> [--factures 25] [--graine lot6] ; puis rejouer-ins-s --serveur <url> --fichier <json> : de vrais lots d'INS_S (RejouerSurveillancesRecues.cs).
//   RigV3.Repetition gabarits-reda --greffe <code> [--dossier <C:\RIG\Reda\<greffe>\Editions>] [--base <chaine V3> | --fichier <json>]
//       les gabarits d'en-tete et de fin des documents REDA repris dans la base V3 (soc.GabaritReda) ; 0 au moins un lu, 1 aucun.
//       Pour une base deja transferee ; un transfert les reprend lui-meme avec --gabarits-reda.
//   (donnees-dev reprend aussi les modeles « lot 1 » du greffe de la copie, edi.ModeleLotUn, EDI-106 ; un transfert : RigV3.Transfert --modeles-lot-un)
// Code de sortie : repeter 0 toutes les bases au bout, 1 sinon ; feu 0 vert, 4 rouge ; retour 0 vert, 1 rouge ; donnees-dev 0 pretes, 3 import refuse, 1 sinon ;
// 2 commande mal formee.
// =====================================================
var o = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
for (var i = 1; i < args.Length; i++)
{
    if (!args[i].StartsWith("--", StringComparison.Ordinal)) { Console.Error.WriteLine($"option inattendue : {args[i]}"); return 2; }
    o[args[i][2..]] = i + 1 < args.Length && !args[i + 1].StartsWith("--", StringComparison.Ordinal) ? args[++i] : "";
}
string? Opt(string n) => o.GetValueOrDefault(n);
// --gabarits-reda [<dossier>] : les gabarits REDA repris PAR LE TRANSFERT (SOC-064, lot 4 du plan-e7d4ca9f) ; sans dossier, celui de RIG v2 du
// greffe (--greffe : C:\RIG\Reda\<greffe>\Editions). Absente : non repris.
string? GabaritsReda(string? greffe) => !o.TryGetValue("gabarits-reda", out var d) ? null
    : d.Length > 0 ? d : greffe is { Length: > 0 } ? RigV3.Serveur.Socle.Editions.GabaritsReda.DossierParDefaut(greffe)
    : throw new ArgumentException("--gabarits-reda sans dossier exige --greffe");
if (o.TryGetValue("gabarits-reda", out var sansDossier) && sansDossier.Length == 0 && Opt("greffe") is null && args.FirstOrDefault() != "donnees-dev")
{
    Console.Error.WriteLine("--gabarits-reda sans dossier exige --greffe (le dossier de RIG v2 du greffe).");
    return 2;
}

switch (args.FirstOrDefault())
{
    case "repeter" when Opt("rapport") is { } dossier && (Opt("source") ?? Opt("sources") ?? Opt("copie")) is not null:
    {
        var sources = Opt("sources") is { } f ? File.ReadAllLines(f).Select(l => l.Trim()).Where(l => l.Length > 0 && !l.StartsWith('#')).ToList()
                    : Opt("source") is { } s ? [s] : [];
        if (o.ContainsKey("echanges") && (string.IsNullOrWhiteSpace(Opt("greffe")) || sources.Count + (Opt("copie") is null ? 0 : 1) != 1))
        {
            Console.Error.WriteLine("REC-016 : --echanges exige --greffe et une seule base a repeter.");
            return 2;
        }
        var rapport = await Repetition.RepeterAsync(new OptionsRepetition
        {
            Sources = sources,
            GreffeEchanges = o.ContainsKey("echanges") ? Opt("greffe") : null,
            DossierGabaritsReda = GabaritsReda(Opt("greffe")),
            Copies = Opt("copie") is { } c ? [c] : [],
            Accord = Opt("accord"),
            DossierRapport = dossier,
            DossierMigrations = Opt("migrations") ?? Dossier("Base", "migrations"),
            MaxLignes = Opt("max-lignes") is { } m ? long.Parse(m, CultureInfo.InvariantCulture) : null,
            TailleLot = Opt("lot") is { } l ? int.Parse(l, CultureInfo.InvariantCulture) : 50_000,
            Garder = o.ContainsKey("garder"),
            Sortie = Console.Out,
        });
        Console.WriteLine();
        Console.WriteLine(Repetition.EnMarkdown(rapport));
        return rapport.Bases.All(b => b.Etat == "fini") ? 0 : 1;
    }
    case "feu" when Opt("rapports") is { } dossier:
    {
        var rapports = Feu.Lire(dossier);
        if (rapports.Count == 0) { Console.Error.WriteLine($"Aucun rapport repetition-*.json dans {dossier}."); return 2; }
        var feu = Feu.Juger(rapports[^1], rapports.Take(rapports.Count - 1), new OptionsFeu(
            BasesAttendues: Opt("attendues") is { } a ? int.Parse(a, CultureInfo.InvariantCulture) : 40,
            FenetreHeures: Opt("fenetre") is { } w ? double.Parse(w, CultureInfo.InvariantCulture) : 10,
            Parallele: Opt("parallele") is { } p ? int.Parse(p, CultureInfo.InvariantCulture) : 1,
            JourJ: Opt("jour-j") is { } j ? DateOnly.ParseExact(j, "yyyy-MM-dd", CultureInfo.InvariantCulture) : null));
        Console.WriteLine(Feu.Texte(feu));
        return feu.Vert ? 0 : 4;
    }
    case "retour" when Opt("rapport") is { } dossier && (Opt("source") is not null ^ Opt("copie") is not null)
                       && (Opt("copie") is null || Opt("mois") is not null):
    {
        var rapport = await RepetitionRetour.RepeterAsync(new OptionsRetour
        {
            Source = Opt("source"),
            Copie = Opt("copie"),
            Accord = Opt("accord"),
            DossierRapport = dossier,
            DossierMigrations = Opt("migrations") ?? Dossier("Base", "migrations"),
            DossierScriptsV2 = Opt("scripts") ?? Dossier("Base", "v2"),
            MaxLignes = Opt("max-lignes") is { } m ? long.Parse(m, CultureInfo.InvariantCulture) : null,
            DemandesDuMois = Opt("mois") is { } n ? int.Parse(n, CultureInfo.InvariantCulture) : null,
            FenetreHeures = Opt("fenetre") is { } w ? double.Parse(w, CultureInfo.InvariantCulture) : 10,
            Greffe = Opt("greffe"),
            Garder = o.ContainsKey("garder"),
            Sortie = Console.Out,
        });
        Console.WriteLine();
        Console.WriteLine(RepetitionRetour.EnMarkdown(rapport));
        return rapport.Vert ? 0 : 1;
    }
    case "donnees-dev":
    {
        // Les donnees de developpement de l'app (DonneesDev.cs) : la source par defaut est RIG_DEV, lue sur SQL-DEV\DEV.
        var source = Opt("source") ?? "Server=SQL-DEV\\DEV;Database=RIG_DEV;Integrated Security=True;TrustServerCertificate=True;Application Name=RigV3.DonneesDev";
        try
        {
            var d = await PreparationDonneesDev.PreparerAsync(new OptionsDonneesDev
            {
                Source = source,
                Accord = Opt("accord") ?? (Opt("source") is null ? "RIG_DEV" : null),
                MaxLignes = Opt("max-lignes") is { } m ? long.Parse(m, CultureInfo.InvariantCulture) : 200,
                Greffe = Opt("greffe") ?? "3801",
                Echanges = o.ContainsKey("echanges"),
                DossierGabaritsReda = GabaritsReda(Opt("greffe") ?? "3801"),
                DossierRapport = Opt("rapport") ?? Path.Combine(Path.GetDirectoryName(PreparationDonneesDev.FichierParDefaut)!, "donnees-dev-rapports"),
                DossierMigrations = Opt("migrations") ?? Dossier("Base", "migrations"),
                Fichier = Opt("fichier") ?? PreparationDonneesDev.FichierParDefaut,
                FichierCopie = Opt("fichier-copie"),
                Refaire = o.ContainsKey("refaire"),
                Completer = o.ContainsKey("completer") || o.ContainsKey("essai"),
                Essai = o.ContainsKey("essai"),
                Sortie = Console.Out,
            });
            Console.WriteLine($"Pretes : greffe {d.Greffe} ({d.NomGreffe}), base V3 {d.BaseV3}, base commune {d.Commune}, agent {d.Compte} ({d.NomAgent}).");
            return 0;
        }
        catch (ImportRefuse e)
        {
            // En rouge, et en dernier : la raison ne se cherche pas au milieu du suivi.
            Console.ForegroundColor = ConsoleColor.Red;
            Console.Error.WriteLine($"IMPORT REFUSE, des tables neuves sont vides ou incompletes : {e.Message}");
            Console.ResetColor();
            return 3;
        }
        catch (Exception e) when (e is InvalidOperationException or Microsoft.Data.SqlClient.SqlException or IOException or RigV3.Outils.Copie.RefusCopie)
        {
            Console.Error.WriteLine($"Donnees de developpement NON pretes : {e.Message}");
            return 1;
        }
    }
    case "gabarits-reda" when Opt("greffe") is { } greffeReda:
    {
        // Les gabarits d'en-tete et de fin des documents REDA (soc.GabaritReda, migration SOC-064 ; lot 4 du plan-e9308773) repris dans la base
        // V3 depuis le dossier de RIG v2 du greffe (C:\RIG\Reda\<greffe>\Editions), ou --dossier ; --base : la chaine de la base V3, sinon celle
        // de la copie de dev (donnees-dev.json). Un dossier absent n'ecrit rien et le dit ; les memes octets ne s'ajoutent pas deux fois.
        var dossierReda = Opt("dossier") ?? RigV3.Serveur.Socle.Editions.GabaritsReda.DossierParDefaut(greffeReda);
        var chaineReda = Opt("base");
        if (chaineReda is null && PreparationDonneesDev.Lire(Opt("fichier") ?? PreparationDonneesDev.FichierParDefaut) is { } dev)
            chaineReda = new Microsoft.Data.SqlClient.SqlConnectionStringBuilder(RigV3.Base.BaseJetable.ServeurDesBancs()) { InitialCatalog = dev.BaseV3 }.ConnectionString;
        if (chaineReda is null) { Console.Error.WriteLine("Refuse : ni --base, ni copie de dev (donnees-dev.json) : aucune base V3 ou reprendre les gabarits."); return 2; }
        await using var baseReda = new Microsoft.Data.SqlClient.SqlConnection(chaineReda);
        await baseReda.OpenAsync();
        var bilanReda = await RigV3.Serveur.Socle.Editions.GabaritsReda.ReprendreAsync(baseReda, dossierReda, CancellationToken.None);
        Console.WriteLine($"Gabarits REDA du greffe {greffeReda} depuis {dossierReda} vers {baseReda.Database} : {bilanReda.Lus} lu(s), {bilanReda.Ajoutes} ajoute(s), {bilanReda.Inchanges} deja repris tel(s) quel(s).");
        if (bilanReda.Motif is not null) Console.WriteLine(bilanReda.Motif);
        return bilanReda.Lus > 0 ? 0 : 1;
    }
    case "tirer-demandes" when Opt("codes") is { Length: > 0 } codesTires:
    {
        // Des demandes validees tirees au sort, toujours les memes, et combien il y en a par etat (Tirage.cs, lot 7 du plan-9ec7f16d).
        await Tirage.DemandesAsync(Opt("source") ?? RejouerFormalite.Source, codesTires.Split(','), int.Parse(Opt("nombre") ?? "20", CultureInfo.InvariantCulture),
            DateTime.ParseExact(Opt("depuis") ?? "2025-01-01", "yyyy-MM-dd", CultureInfo.InvariantCulture), Opt("poste") ?? "RIGAPP", Console.Out,
            Opt("avant") is { } fin ? DateTime.ParseExact(fin, "yyyy-MM-dd", CultureInfo.InvariantCulture) : null, Opt("graine") ?? "",
            Opt("exclure") is { Length: > 0 } inventaire ? [.. System.Text.RegularExpressions.Regex.Matches(string.Concat(inventaire.Split(',').Select(File.ReadAllText)), @"\b[67]\d{6}\b").Select(m => int.Parse(m.Value, CultureInfo.InvariantCulture)).Distinct()] : null, o.ContainsKey("sans-mere"), Opt("hors-affaire"), Opt("nom") ?? "", o.ContainsKey("geste-connu"));
        return 0;
    }
    case "lignes-demande" when Opt("demandes") is { Length: > 0 } demandesLues:
    {
        await Tirage.LignesAsync(Opt("source") ?? RejouerFormalite.Source, [.. demandesLues.Split(',').Select(x => int.Parse(x, CultureInfo.InvariantCulture))], Console.Out);
        return 0;
    }
    case "modele-processus" when Opt("codes") is { Length: > 0 } codesDefinis:
    {
        await Tirage.ModeleAsync(Opt("source") ?? RejouerFormalite.Source, codesDefinis.Split(','), Console.Out);
        return 0;
    }
    case "demandes-a-soi" when (Opt("demandes") is { Length: > 0 } || Opt("editions") is { Length: > 0 }) && Opt("fichier") is { Length: > 0 } fichierASoi:
    {
        // Un jeu de dev a soi avec ces demandes entieres (JeuDeDemandes.cs, lot 1 du plan-30d57fd7), pour rejouer-formalite. Le jeu partage n'est que lu.
        if (Path.GetFullPath(fichierASoi).Equals(Path.GetFullPath(PreparationDonneesDev.FichierParDefaut), StringComparison.OrdinalIgnoreCase)
            || PreparationDonneesDev.Lire(Opt("depuis") ?? PreparationDonneesDev.FichierParDefaut) is not { } partage)
        {
            Console.Error.WriteLine($"Refuse : --fichier nomme un jeu A SOI, et le jeu de depart ({Opt("depuis") ?? PreparationDonneesDev.FichierParDefaut}) doit exister (donnees-dev.ps1).");
            return 2;
        }
        var baseV2 = Opt("source") ?? "Server=SQL-DEV\\DEV;Database=RIG_DEV;Integrated Security=True;TrustServerCertificate=True;Application Name=RigV3.DonneesDev";
        var nommees = Entiers("demandes");
        if (o.ContainsKey("registre"))
        {
            nommees = [.. nommees.Union(await JeuDeCopie.DemandesDuRegistreAsync(baseV2, Entiers("editions"), CancellationToken.None))];
            Console.WriteLine($"{nommees.Length} demandes du registre, entieres.");
        }
        var aSoi = await JeuDeCopie.DemandesAsync(partage, nommees,
            baseV2,
            Opt("accord") ?? (Opt("source") is null ? "RIG_DEV" : null), fichierASoi, Opt("migrations") ?? Dossier("Base", "migrations"), Console.Out, CancellationToken.None, o.ContainsKey("affaires"), Entiers("editions"), o.ContainsKey("judiciaires"));
        int[] Entiers(string option) => [.. (Opt(option) ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Select(x => int.Parse(x, CultureInfo.InvariantCulture))];
        Console.WriteLine($"Pret : base V3 {aSoi.BaseV3}, copie V2 {aSoi.Copie}, base commune {aSoi.Commune}.");
        return 0;
    }
    case "surveillances" when Opt("fichier") is { Length: > 0 } jeuSurveillances && !Path.GetFullPath(jeuSurveillances).Equals(Path.GetFullPath(PreparationDonneesDev.FichierParDefaut), StringComparison.OrdinalIgnoreCase):
    {
        // Les relances et injonctions des surveillances depuis 2025, comptees par nature et tirees au sort, dans un jeu a soi (JeuDeSurveillances.cs, lot 10 du plan-9ec7f16d).
        await JeuDeCopie.SurveillancesAsync(jeuSurveillances, Opt("source") ?? "Server=SQL-DEV\\DEV;Database=RIG_DEV;Integrated Security=True;TrustServerCertificate=True;Application Name=RigV3.DonneesDev",
            Opt("accord") ?? (Opt("source") is null ? "RIG_DEV" : null), Console.Out, CancellationToken.None);
        return 0;
    }
    case "surveillances-reculer" when Opt("fichier") is { Length: > 0 } jeuARculer:
        await RejouerFormalite.ReculerSurveillancesAsync(jeuARculer, Console.Out);
        return 0;
    case "surveillances-listes" when Opt("fichier") is { Length: > 0 } jeuDesListes:
        return await RejouerFormalite.ComparerListesAsync(jeuDesListes, Console.Out);
    case "lots-a-soi" or "lots-ins-s-a-soi" when Opt("fichier") is { Length: > 0 } fichierLots:
    {
        // De vrais lots d'INS_M dans un jeu de dev a soi : --factures N facturations tirees au sort (--graine), leurs lots entiers (RejouerInscriptionsMasse.cs).
        if (Path.GetFullPath(fichierLots).Equals(Path.GetFullPath(PreparationDonneesDev.FichierParDefaut), StringComparison.OrdinalIgnoreCase)
            || (PreparationDonneesDev.Lire(fichierLots) ?? PreparationDonneesDev.Lire(PreparationDonneesDev.FichierParDefaut)) is not { } depart)
        {
            Console.Error.WriteLine($"Refuse : --fichier nomme un jeu A SOI, pas celui de tous ({PreparationDonneesDev.FichierParDefaut}).");
            return 2;
        }
        var jeuLots = await JeuDeCopie.CasAsync(depart, args[0] == "lots-ins-s-a-soi" ? RejouerFormalite.LotsInsSAcopier(Opt("factures") is { } ns ? int.Parse(ns, CultureInfo.InvariantCulture) : 25, Opt("graine") ?? "lot6") : RejouerFormalite.LotsAcopier(Opt("factures") is { } nf ? int.Parse(nf, CultureInfo.InvariantCulture) : 20, Opt("graine") ?? "lot11", Opt("demandes")),
            Opt("source") ?? "Server=SQL-DEV\\DEV;Database=RIG_DEV;Integrated Security=True;TrustServerCertificate=True;Application Name=RigV3.DonneesDev",
            Opt("accord") ?? (Opt("source") is null ? "RIG_DEV" : null), fichierLots, Opt("migrations") ?? Dossier("Base", "migrations"), Console.Out, CancellationToken.None);
        // Les adresses et les entreprises des lots vivent au modele neuf (rcs.*) : celles que la copie vient de recevoir y entrent, sans toucher aux autres.
        await PreparationDonneesDev.ImporterAsync(ChaineLocale(jeuLots.Copie), ChaineLocale(jeuLots.BaseV3), Console.WriteLine, CancellationToken.None);
        Console.WriteLine($"Pret : base V3 {jeuLots.BaseV3}, copie V2 {jeuLots.Copie}.");
        return 0;
    }
    case "rejouer-lots" when Opt("serveur") is { Length: > 0 } serveurLots && Opt("fichier") is { Length: > 0 } jeuDesLots:
        return await RejouerFormalite.LotsAsync(serveurLots, jeuDesLots, Opt("factures") is { } nl ? int.Parse(nl, CultureInfo.InvariantCulture) : 100, Opt("graine") ?? "lot11", Console.Out, Opt("reception"));
    case "rejouer-ins-s" when Opt("serveur") is { Length: > 0 } serveurInsS && Opt("fichier") is { Length: > 0 } jeuInsS:
        return await RejouerFormalite.LotsInsSAsync(serveurInsS, jeuInsS, Console.Out);
    case "supprimer-demandes" when Opt("fichier") is { Length: > 0 } fichierFini:
    {
        // Les trois bases et le fichier d'un jeu fait par demandes-a-soi, une fois lu : jamais le jeu de tous, seulement les bases de ce poste a son prefixe.
        if (!File.Exists(fichierFini) || Path.GetFullPath(fichierFini).Equals(Path.GetFullPath(PreparationDonneesDev.FichierParDefaut), StringComparison.OrdinalIgnoreCase))
        {
            Console.Error.WriteLine("Refuse : --fichier doit nommer un jeu de dev A SOI (demandes-a-soi), pas celui de tous.");
            return 2;
        }
        var fini = System.Text.Json.JsonSerializer.Deserialize<DonneesDev>(await File.ReadAllTextAsync(fichierFini), DonneesDev.Json)!;
        if (new[] { fini.Copie, fini.BaseV3, fini.Commune }.FirstOrDefault(b => !b.StartsWith(RigV3.Base.BaseJetable.Prefixe + "DonneesDev", StringComparison.OrdinalIgnoreCase)) is { } etrangere)
        {
            Console.Error.WriteLine($"Refuse : « {etrangere} » n'est pas une base d'un jeu a soi.");
            return 2;
        }
        await JeuDeCopie.SupprimerAsync(fini, fichierFini);
        Console.WriteLine($"Jeu {fichierFini} supprime : {fini.Copie}, {fini.BaseV3}, {fini.Commune}.");
        return 0;
    }
    case { } nom when Rejeux.Trouver(nom) is { } rejeu && (Opt("demandes") ?? Opt("passages")) is { Length: > 0 } ids && Opt("serveur") is { Length: > 0 } serveurV3
                      && Opt("fichier") is { Length: > 0 } jeuASoi:
        return await rejeu.JouerAsync([.. ids.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Select(x => int.Parse(x, CultureInfo.InvariantCulture))],
                                      new(serveurV3, jeuASoi, Console.Out, Opt("source"), o.ContainsKey("formalites")));
    case "supprimer" when Opt("base") is { } nomBase:
    {
        // Les bases qu'une repetition a gardees (--garder), une fois lues : sur ce poste seulement, et seulement elles.
        if (!nomBase.StartsWith("rigv3_rep_", StringComparison.OrdinalIgnoreCase) || nomBase.Any(c => !char.IsAsciiLetterOrDigit(c) && c != '_'))
        {
            Console.Error.WriteLine($"Refuse : « {nomBase} » n'est pas une base de repetition (rigv3_rep_...).");
            return 2;
        }
        await Repetition.SupprimerAsync(new Microsoft.Data.SqlClient.SqlConnectionStringBuilder(RigV3.Base.BaseJetable.ServeurDesBancs()) { InitialCatalog = nomBase }.ConnectionString);
        Console.WriteLine($"{nomBase} supprimee (ou deja absente).");
        return 0;
    }
    default:
        Console.Error.WriteLine("Usage : RigV3.Repetition repeter (--source <chaine> | --sources <fichier> | --copie <chaine>) --rapport <dossier> [...]");
        Console.Error.WriteLine("        RigV3.Repetition feu --rapports <dossier> [--jour-j AAAA-MM-JJ] [--attendues 40] [--fenetre 10] [--parallele 1]");
        Console.Error.WriteLine("        RigV3.Repetition retour (--source <chaine> --accord <BASE> | --copie <chaine> --mois N) --rapport <dossier> [--max-lignes N] [--mois N] [--garder]");
        foreach (var r in Rejeux.Tous) Console.Error.WriteLine($"        RigV3.Repetition {r.Nom} --demandes <id>[,<id>...] --serveur <adresse> --fichier <json>   ({r.Quoi})");
        Console.Error.WriteLine("        RigV3.Repetition supprimer --base rigv3_rep_<...>");
        Console.Error.WriteLine("        RigV3.Repetition donnees-dev [--source <chaine> --accord <BASE>] [--max-lignes 200] [--greffe 3801] [--refaire | --completer | --essai] [--echanges]");
        return 2;
}

// Un dossier du depot (Base\migrations, Base\v2) : en remontant depuis l'outil.
static string ChaineLocale(string nom) => new Microsoft.Data.SqlClient.SqlConnectionStringBuilder(RigV3.Base.BaseJetable.ServeurDesBancs()) { InitialCatalog = nom }.ConnectionString;

static string Dossier(params string[] chemin)
{
    for (var d = new DirectoryInfo(AppContext.BaseDirectory); d is not null; d = d.Parent)
        if (Directory.Exists(Path.Combine([d.FullName, .. chemin]))) return Path.Combine([d.FullName, .. chemin]);
    throw new DirectoryNotFoundException($"{Path.Combine(chemin)} introuvable au-dessus de l'outil : passer --migrations / --scripts <dossier>.");
}
