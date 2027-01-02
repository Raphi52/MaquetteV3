using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.Text.Json;
using RigV3.Contrats.EcransGeneres;
using RigV3.Contrats.Socle;
using RigV3Desktop.Pont.EcransGeneres;

namespace RigV3Desktop.Pont;

// ============================================================
// LES OUTILS DE JARVITEL POUR L'ANALYSE DES DEPOTS DE COMPTES ANNUELS DEMATERIALISES (lot 21 du plan-d1e0a60a, 19/12/2026 ; cadrage :
// docs/analyse-dca/cadrage.md). Le greffier dit a Jarvitel « traite les dépôts des comptes en attente » ou « traite le dépôt de X » :
// Jarvitel liste, analyse, examine, puis PREPARE la reclamation ou la validation, que le greffier confirme. Au nom de l'agent, par les
// routes deja publiees et rien d'autre -- celles du panneau « Analyse du dépôt » (Pont/AnalyseDca.cs : Flux, Lire, Lancer ; routes
// /socle/{greffe}/analyses-depots/…) et celles de l'ecran « Comptes annuels » (PROC_DCA : sa liste et son geste, Pont/EcranGenere.cs).
// Aucun acces direct a la base, aucun appel generique au pont.
//
//   dca-a-traiter  lecture : les depots dematerialises qui attendent le greffier -- la liste de l'ecran PROC_DCA, groupe « Dématérialisé
//                  (INPI, CREFO) », a enregistrer, en cours ou reclames --, ou tous les flux d'un dossier ; chacun avec son flux (AnalyseDca.Flux),
//                  l'etat de sa demande et la synthese de sa derniere analyse (AnalyseDca.Lire) et la version du moteur.
//   dca-analyser   LECTURE, et pourquoi : l'analyse lance le moteur du serveur, qui n'ecrit QUE dans ses tables (soc.AnalyseDepot : la trace
//                  d'une lecture, avec sa version), jamais dans le dossier ni dans v2.* ; elle ne change rien de ce que voit RIG v2 et ne
//                  decide rien -- le bouton « Lancer l'analyse » du panneau ne demande d'ailleurs aucune confirmation. Une seule analyse en
//                  cours par flux, et une analyse finie et a jour est rendue telle quelle sans doublon (StockageAnalyses.OuvrirAsync) : la
//                  rejouer ne coute rien. La classer en ecriture ferait confirmer chaque lecture au greffier, sans rien proteger. La lecture
//                  IA du moteur suit le reglage du SERVEUR (AnalyseDepots:LectureIa, fermee par defaut : aucun envoi), comme pour le panneau.
//   dca-examiner   lecture : la synthese, chaque controle avec son verdict et SA PREUVE (valeur trouvee et attendue, et d'ou : un champ de la
//                  base, ou une piece, sa page et la phrase citee), ce qui reste au greffier et pourquoi, le texte de reclamation propose.
//   dca-reclamer   ECRITURE, deux temps : Preparer = le geste de l'ecran DCA « Réclamation ou refus » (decision « Réclamer », motif = le texte
//                  propose par l'analyse, code du motif choisi par le greffier) envoye en « Vérifier » ; Executer = le meme geste, apres le
//                  « Confirmer » de l'agent (PorteJarvitel.Decider).
//   dca-valider    ECRITURE, deux temps : seulement si la derniere analyse, a jour, est « Prêt à valider » -- sinon refus avec la raison.
//                  Preparer = le geste « Valider le dépôt » en « Vérifier » ; Executer apres le « Confirmer ». C'est le greffier qui valide :
//                  Jarvitel prepare, rien n'est ecrit sans sa confirmation.
//
// SUR LE DEPOT ANALYSE (regle du lot 20, web/src/ecrans/analyseDca/PanneauAnalyseDca.tsx, pourquoiPasCeFlux) : le geste de l'ecran retrouve
// son flux par la date de cloture saisie -- EcrivainComptesAnnuels.DematAsync prend la demande DCADEMAT du dossier qui attend (Q, I, N) dont
// le flux a cette cloture, la plus recente. Jarvitel saisit la cloture du flux analyse et refuse quand ce geste porterait sur un AUTRE depot
// (flux plus recent du meme exercice, demande qui n'attend plus, flux sans cloture) : jamais l'analyse d'un depot pour en valider ou en
// reclamer un autre (<see cref="PourquoiPasCeFlux"/>). Executer relit le flux et l'analyse : s'ils ont change depuis la carte, rien n'est ecrit.
// La reclamation porte aussi le flux analyse jusqu'au serveur (« Réclamation ou refus › Flux analysé », lot 22, comme le panneau) : le geste
// refuse lui-meme, en « Vérifier » comme a l'execution, s'il retrouve un autre flux que celui dont viennent les motifs.
// Chaque appel au serveur part dans ClientServeur.AuNomDeJarvitel (la porte) : l'ecriture se lit « par Jarvitel » au journal des gestes.
// ============================================================

/// <summary>Un depot de comptes dematerialise, tel que Jarvitel le decrit.</summary>
/// <param name="Flux">Le numero du flux (edi.ComptesRecus) : ce que les autres outils attendent ; null si la demande n'a pas de flux lisible.</param>
/// <param name="Demande">La demande DCADEMAT (rcs.Demande) que les gestes de l'ecran valident ou reclament.</param>
/// <param name="Dossier">Le numero de gestion du dossier : le « dossier » de dca-valider et dca-reclamer.</param>
/// <param name="Nom">Le dossier tel que la liste de l'ecran le nomme (denomination, SIREN) ; le numero de gestion hors de cette liste.</param>
/// <param name="EtatDemande">L'etat de la demande dans RIG v2 (qualifiée, interrompue, réclamée, validée...).</param>
/// <param name="Analyse">La synthese de la derniere analyse : « prêt à valider », « à revoir », « à réclamer », « analyse impossible : … »,
/// « analyse en cours » ou « pas encore analysé ».</param>
/// <param name="Version">La version du moteur qui a fait cette analyse (« dca-2.0.0 »).</param>
/// <param name="Peremption">« à jour », « périmée : … » ou « à jour non vérifié : … » ; null sans analyse.</param>
/// <param name="Suite">Ce que Jarvitel peut faire ensuite, et pourquoi.</param>
public sealed record DepotDcaJarvitel(int? Flux, int Demande, string Dossier, string Nom, string Origine, string? Cloture, string? RecuLe,
                                      string EtatDemande, string Analyse, int? IdAnalyse, string? Version, string? AnalyseeLe, string? Peremption,
                                      string Suite);

/// <summary>Ce que rend « dca-a-traiter ».</summary>
/// <param name="Total">Le nombre de depots trouves (qui attendent le greffier, ou flux du dossier), dont <paramref name="Depots"/> est la tranche.</param>
/// <param name="Suite">Le « debut » de l'appel suivant ; null : plus rien apres.</param>
public sealed record DcaATraiterJarvitel(string Greffe, string? Dossier, int Total, int Debut, DepotDcaJarvitel[] Depots, int? Suite, string Resume);

/// <summary>Ce que rend « dca-analyser ».</summary>
/// <param name="Etat">« finie », « en cours », « impossible ».</param>
/// <param name="Nouvelle">Vrai : une analyse a ete lancee par cet appel ; faux : la derniere, a jour (ou en cours), est rendue sans doublon.</param>
public sealed record AnalyseDcaLanceeJarvitel(int Flux, int IdAnalyse, string Etat, string? Synthese, string Version, string LanceePar, string Debut,
                                              string? Peremption, bool Nouvelle, string Resume);

/// <summary>Un controle de l'analyse, avec sa preuve.</summary>
/// <param name="Verdict">« Conforme », « Non conforme », « Je ne sais pas » ou « Sans objet ».</param>
/// <param name="Trouve">La valeur trouvee ; <paramref name="DeTrouve"/> dit d'ou (un champ de la base, ou une piece, sa page et la phrase citee).</param>
/// <param name="Attendu">La valeur attendue ; <paramref name="DAttendu"/> dit d'ou.</param>
/// <param name="Etage">« règle sans IA » ou « lecture d'une pièce ».</param>
/// <param name="Avis">L'avis du greffier qui fait foi sur ce controle ; null sans avis.</param>
public sealed record ControleDcaJarvitel(string Id, string Libelle, string Theme, string Verdict, string? Trouve, string? DeTrouve, string? Attendu,
                                         string? DAttendu, string Raison, string? MotifReclamation, string Etage, string? Avis);

/// <summary>Un controle qui reste au greffier (non conforme, ou que l'analyse ne sait pas trancher), et pourquoi.</summary>
public sealed record ResteDcaJarvitel(string Controle, string Libelle, string Verdict, string Pourquoi);

/// <summary>Ce que rend « dca-examiner ».</summary>
/// <param name="Etat">« finie », « en cours », « impossible » ou « pas encore analysé ».</param>
/// <param name="Raison">Pourquoi l'analyse est impossible ; null sinon.</param>
/// <param name="TexteReclamation">Le texte de reclamation propose (synthese « à réclamer ») ; null sinon.</param>
public sealed record DcaExamineJarvitel(int Flux, int? IdAnalyse, string Etat, string? Synthese, string? Version, string? LanceePar, string? Debut,
                                        string? Fin, string? Peremption, string? Raison, ControleDcaJarvitel[] Controles,
                                        ResteDcaJarvitel[] ResteAuGreffier, string? TexteReclamation, string Resume);

/// <summary>Un geste de l'ecran DCA ecrit apres le « Confirmer » de l'agent.</summary>
/// <param name="Geste">« Valider le dépôt » ou « Réclamer ».</param>
/// <param name="Message">Ce que le serveur a dit (le message de l'ecran).</param>
/// <param name="Editions">Les editions mises dans la file (document, destinataire, file, etat).</param>
public sealed record DepotDcaEcrit(int Flux, int Demande, string Dossier, string Geste, string Message, bool Avertissement, string[] Editions,
                                   string Resume);

public sealed record ParametresDcaATraiter(
    [Description("facultatif : le numéro de gestion ou le SIREN d'un dossier (« traite le dépôt de X ») : tous ses flux dématérialisés, quel que "
                 + "soit l'état de leur demande ; absent = les dépôts dématérialisés qui attendent le greffier dans tout le greffe")]
    string? Dossier = null,
    [Description("la suite : le rang du premier dépôt rendu, « suite » de l'appel précédent ; 0 par défaut")] int Debut = 0,
    [Description("le nombre de dépôts rendus, 20 par défaut, 50 au plus")] int Max = OutilsJarvitelAnalyseDca.ParDefaut);

public sealed record ParametresDcaAnalyser(
    [Description("le numéro du flux (« flux » de dca-a-traiter)")] int Flux,
    [Description("vrai = refaire l'analyse même si la dernière est à jour (« relance l'analyse ») ; faux (défaut) = rendre la dernière si elle "
                 + "est finie et à jour, sinon la lancer")]
    bool Relancer = false);

public sealed record ParametresDcaExaminer(
    [Description("le numéro du flux (« flux » de dca-a-traiter)")] int Flux);

public sealed record ParametresDcaValider(
    [Description("le numéro de gestion ou le SIREN du dossier (« dossier » de dca-a-traiter)")] string Dossier,
    [Description("le numéro du flux analysé (« flux » de dca-a-traiter)")] int Flux,
    [Description("facultatif : la date d'arrivée, AAAA-MM-JJ ; absent = la date de réception du flux, celle que RIG v2 pré-remplit")]
    DateOnly? DateArrivee = null,
    [Description("vrai seulement quand le greffier accepte les avertissements de RIG v2 qu'une préparation précédente a cités (la case "
                 + "« Malgré les avertissements » de l'écran) ; faux par défaut")]
    bool MalgreAvertissements = false);

public sealed record ParametresDcaReclamer(
    [Description("le numéro de gestion ou le SIREN du dossier (« dossier » de dca-a-traiter)")] string Dossier,
    [Description("le numéro du flux analysé (« flux » de dca-a-traiter)")] int Flux,
    [Description("le code du motif de RIG v2 que le greffier choisit (CODE_MOTIF ouvert à la réclamation d'un dépôt de comptes ; dans RIG_DEV, "
                 + "« 9LIB » est le motif à saisie libre) : le texte de réclamation proposé par l'analyse part comme motif")]
    string CodeMotif,
    [Description("le montant manquant, pour un motif « 9PAY… » seulement")] decimal? MontantManquant = null,
    [Description("facultatif : la date d'arrivée, AAAA-MM-JJ ; absent = la date de réception du flux, celle que RIG v2 pré-remplit")]
    DateOnly? DateArrivee = null,
    [Description("vrai seulement quand le greffier accepte les avertissements de RIG v2 qu'une préparation précédente a cités (la case "
                 + "« Malgré les avertissements » de l'écran) ; faux par défaut")]
    bool MalgreAvertissements = false);

public static class OutilsJarvitelAnalyseDca
{
    /// <summary>Le serveur de l'agent : <see cref="ClientServeur.Actif"/>. Le banc AnalyseDcaJarvitelCheck y pose son serveur en memoire
    /// (<see cref="ClientServeur.Actif"/> se lit une fois par processus) ; public parce que le banc n'a pas l'acces aux membres internes.</summary>
    public static Func<ClientServeur?> Serveur { get; set; } = () => ClientServeur.Actif;

    /// <summary>L'ecran « Comptes annuels » (Pont/EcransGeneres/FonctionsRetrouvees.cs) et son groupe des depots dematerialises.</summary>
    public const string Ecran = "PROC_DCA", Demat = "Dématérialisé (INPI, CREFO)";

    /// <summary>Les cles des saisies du geste, au mot pres du descripteur PROC_DCA (EcrivainComptesAnnuels.cs les lit).</summary>
    public static readonly string Numero = GesteEcran.Cle("Dossier RCS", "Numéro de gestion"), Siren = GesteEcran.Cle("Dossier RCS", "SIREN"),
                                  Origine = GesteEcran.Cle("Dossier RCS", "Origine"), Cloture = GesteEcran.Cle("Exercices", "Date de clôture"),
                                  Arrivee = GesteEcran.Cle("Exercices", "Date d'arrivée"), Malgre = GesteEcran.Cle("Exercices", "Malgré les avertissements"),
                                  Decision = GesteEcran.Cle("Réclamation ou refus", "Décision"),
                                  CodeMotif = GesteEcran.Cle("Réclamation ou refus", "Code du motif"),
                                  Motif = GesteEcran.Cle("Réclamation ou refus", "Motif"),
                                  MontantManquant = GesteEcran.Cle("Réclamation ou refus", "Montant manquant"),
                                  FluxAnalyse = GesteEcran.Cle("Réclamation ou refus", "Flux analysé");

    /// <summary>Toutes les cles que ces outils saisissent : le banc les retrouve dans le descripteur PROC_DCA (une cle renommee la-bas rougit).</summary>
    public static IReadOnlyList<string> Cles => [Numero, Origine, Cloture, Arrivee, Malgre, Decision, CodeMotif, Motif, MontantManquant, FluxAnalyse];

    /// <summary>La decision « Réclamer » de l'etape « Réclamation ou refus » (ReclamationRefusV2.Reclamer).</summary>
    public const string Reclamer = "Réclamer";

    public const string GesteValider = "Valider le dépôt";

    public const int ParDefaut = 20, ParAppel = 50;

    /// <summary>Ce que dca-analyser attend la fin d'une analyse lancee avant de rendre « en cours » : sous le delai d'une requete au serveur
    /// (ClientServeur, 30 s), dca-examiner relit ensuite.</summary>
    public static readonly TimeSpan AttenteAnalyse = TimeSpan.FromSeconds(20);

    /// <summary>La derniere ligne de chaque carte d'ecriture : le serveur a joue le geste en « Vérifier ».</summary>
    public const string VerifiePar = "C'est le greffier qui décide : rien n'est écrit avant votre « Confirmer ».";

    /// <summary>Les etats de la liste PROC_DCA d'un depot qui attend le greffier (LecteurComptesAnnuels.Etat) : a enregistrer (A, Q, R), en
    /// cours (I, W...), reclame (N : il attend la reponse du client, puis le greffier).</summary>
    private static readonly HashSet<string> EtatsEcranQuiAttendent = ["AFaire", "EnCours", "EnAttente"];

    /// <summary>Les etats d'une demande que le geste valide ou reclame (EcrivainComptesAnnuels.DematAsync : qualifiee, interrompue, reclamee).</summary>
    private static readonly HashSet<string> EtatsQuiAttendent = ["Q", "I", "N"];

    private static readonly CultureInfo Francais = CultureInfo.GetCultureInfo("fr-FR");
    private static readonly JsonSerializerOptions Web = new(JsonSerializerDefaults.Web);

    // ------------------------------------------------------------------------------------------------------------- les outils

    [OutilJarvitel("dca-a-traiter", Description = "Les dépôts de comptes annuels dématérialisés (INPI, CREFO) qui attendent le greffier, ou tous les "
        + "flux d'un dossier : chacun avec son flux, son dossier, l'état de sa demande, la synthèse de sa dernière analyse (prêt à valider, à revoir, "
        + "à réclamer, impossible, pas encore analysé) et la version du moteur. Rien n'est écrit.")]
    public static Task<DcaATraiterJarvitel> ATraiter(ParametresDcaATraiter parametres)
    {
        var (serveur, greffe) = Branche();
        return ATraiterAsync(serveur, greffe, parametres);
    }

    [OutilJarvitel("dca-analyser", Description = "Lance l'analyse prouvée du dépôt d'un flux (ou la relance) et rend sa synthèse quand elle a fini, "
        + "sinon « en cours » (dca-examiner la relit). Elle n'écrit que dans ses propres tables, jamais dans le dossier ; une analyse à jour est "
        + "rendue sans être refaite.")]
    public static Task<AnalyseDcaLanceeJarvitel> Analyser(ParametresDcaAnalyser parametres)
    {
        var (serveur, greffe) = Branche();
        return AnalyserAsync(serveur, greffe, parametres);
    }

    [OutilJarvitel("dca-examiner", Description = "L'analyse d'un dépôt de comptes : sa synthèse, chaque contrôle avec son verdict et sa preuve (pièce, "
        + "page et phrase citée, ou champ de la base), ce qui reste au greffier et pourquoi, et le texte de réclamation proposé. Rien n'est écrit.")]
    public static Task<DcaExamineJarvitel> Examiner(ParametresDcaExaminer parametres)
    {
        var (serveur, greffe) = Branche();
        return ExaminerAsync(serveur, greffe, parametres);
    }

    [OutilJarvitel("dca-reclamer", Description = "Réclame un dépôt de comptes dématérialisé avec les motifs proposés par son analyse (« Réclamer » de "
        + "l'étape « Réclamation ou refus » de l'écran Comptes annuels, code du motif choisi par le greffier), sur le dépôt analysé seulement. "
        + "Contrôles de RIG v2 d'abord, rien d'écrit ; le greffier confirme, puis la réclamation est écrite à son nom.",
        Ecriture = true, Executer = nameof(ExecuterAsync))]
    public static Task<PlanEcriture> ReclamerDepot(ParametresDcaReclamer parametres)
    {
        var (serveur, greffe) = Branche();
        return PreparerReclamationAsync(serveur, greffe, parametres);
    }

    [OutilJarvitel("dca-valider", Description = "Prépare « Valider le dépôt » d'un dépôt de comptes dématérialisé, seulement si sa dernière analyse, "
        + "à jour, est « Prêt à valider » (sinon refus avec la raison). Contrôles de RIG v2 d'abord, rien d'écrit : c'est le greffier qui valide "
        + "par son « Confirmer ».", Ecriture = true, Executer = nameof(ExecuterAsync))]
    public static Task<PlanEcriture> Valider(ParametresDcaValider parametres)
    {
        var (serveur, greffe) = Branche();
        return PreparerValidationAsync(serveur, greffe, parametres);
    }

    // ------------------------------------------------------------------------------------------------------------- dca-a-traiter

    public static async Task<DcaATraiterJarvitel> ATraiterAsync(ClientServeur serveur, string greffe, ParametresDcaATraiter p)
    {
        if (p.Debut < 0) throw new ArgumentException("« debut » est un rang, 0 ou plus.");
        var max = Math.Clamp(p.Max, 1, ParAppel);
        if (p.Dossier is { } d && d.Trim().Length > 0) return await DuDossierAsync(serveur, greffe, d.Trim(), p.Debut, max);

        var vue = await EcranGenere.LignesAsync(serveur, greffe, Ecran);
        if (vue.Mode != "base")
            throw new InvalidOperationException($"Les dépôts de comptes annuels ne sont pas lus dans la base du greffe {greffe} : "
                                                + (vue.Message ?? "l'écran Comptes annuels n'a rendu que ses exemples."));
        var attente = vue.Lignes.Where(l => l.Groupe == Demat && l.Id is { Length: > 0 } && EtatsEcranQuiAttendent.Contains(l.Etat)).ToArray();
        var tranche = attente.Skip(p.Debut).Take(max).ToArray();
        var parDossier = new Dictionary<string, VueAnalyseDca<FluxDuDossier>>(StringComparer.Ordinal);
        var depots = new List<DepotDcaJarvitel>(tranche.Length);
        foreach (var l in tranche)
        {
            var numero = l.Saisies.GetValueOrDefault(Numero) is { Length: > 0 } n ? n : l.Saisies.GetValueOrDefault(Siren) ?? "";
            if (numero.Length == 0)
            {
                depots.Add(new DepotDcaJarvitel(null, Entier(l.Id!), "", l.Nom, "", null, null, "?", "flux non lu : la demande n'a pas de dossier RCS",
                                                null, null, null, null, "aucun geste : le greffier ouvre la demande à l'écran Comptes annuels"));
                continue;
            }
            if (!parDossier.TryGetValue(numero, out var lu)) parDossier[numero] = lu = await AnalyseDca.FluxAsync(serveur, greffe, numero);
            var f = lu.Valeur?.Flux.FirstOrDefault(x => x.IdDemande.ToString(CultureInfo.InvariantCulture) == l.Id);
            depots.Add(f is not null
                ? await DecrireAsync(serveur, greffe, f, lu.Valeur!.NumeroGestion, l.Nom)
                : new DepotDcaJarvitel(null, Entier(l.Id!), numero, l.Nom, "", null, null, "?",
                                       lu.Mode == "serveur" ? "flux non lu : aucun flux edi.ComptesRecus ne porte cette demande" : $"flux non lu : {lu.Message}",
                                       null, null, null, null, "aucun geste : le greffier ouvre la demande à l'écran Comptes annuels"));
        }
        int? suite = p.Debut + tranche.Length < attente.Length ? p.Debut + tranche.Length : null;
        // La liste de l'ecran range ce qui attend AVANT ce qui est clos (LecteurComptesAnnuels : A, Q, R, puis en cours, puis N, puis V, T, O) :
        // coupee a son plafond, elle ne cache un depot qui attend que si sa derniere ligne attend encore.
        // fix-ok: mesure au premier passage du banc (19/12/2026) -- copie de dev, 1 005 lignes coupees a 200, 2 depots qui attendent : le resume
        // disait « d'autres dépôts peuvent attendre » alors que la coupe ne retirait que des depots clos (AnalyseDcaJarvitelCheck, section C).
        var plafond = vue.Plafonnees.Length > 0 && vue.Lignes.Length > 0 && EtatsEcranQuiAttendent.Contains(vue.Lignes[^1].Etat)
            ? $" La liste de l'écran est coupée à son plafond sur un dépôt qui attend : d'autres peuvent attendre au-delà ({vue.Message})."
            : "";
        var resume = attente.Length == 0
            ? $"Aucun dépôt de comptes dématérialisé n'attend le greffier dans le greffe {greffe} (écran Comptes annuels, groupe « {Demat} »).{plafond}"
            : $"{attente.Length} dépôt(s) de comptes dématérialisé(s) attendent le greffier dans le greffe {greffe}"
              + (tranche.Length < attente.Length ? $" ; listés : {p.Debut + 1} à {p.Debut + tranche.Length}" : "")
              + " : " + Compter(depots) + "." + plafond + " Rien n'est écrit : dca-examiner détaille une analyse.";
        return new DcaATraiterJarvitel(greffe, null, attente.Length, p.Debut, [.. depots], suite, resume);
    }

    /// <summary>Tous les flux dematerialises d'un dossier (« traite le dépôt de X »), le plus recent en tete, quel que soit leur etat.</summary>
    private static async Task<DcaATraiterJarvitel> DuDossierAsync(ClientServeur serveur, string greffe, string dossier, int debut, int max)
    {
        var lu = Valeur(await AnalyseDca.FluxAsync(serveur, greffe, dossier));
        var tranche = lu.Flux.Skip(debut).Take(max).ToArray();
        var depots = new List<DepotDcaJarvitel>(tranche.Length);
        foreach (var f in tranche) depots.Add(await DecrireAsync(serveur, greffe, f, lu.NumeroGestion, lu.NumeroGestion));
        int? suite = debut + tranche.Length < lu.Flux.Count ? debut + tranche.Length : null;
        var attendent = lu.Flux.Count(f => EtatsQuiAttendent.Contains(f.EtatDemande));
        var resume = lu.Flux.Count == 0
            ? $"Le dossier {lu.NumeroGestion} n'a aucun dépôt de comptes dématérialisé (aucun flux INPI ou CREFO)."
            : $"Dossier {lu.NumeroGestion} : {lu.Flux.Count} flux dématérialisé(s), dont {attendent} dont la demande attend le greffier ; "
              + Compter(depots) + ". Rien n'est écrit : dca-examiner détaille une analyse.";
        return new DcaATraiterJarvitel(greffe, lu.NumeroGestion, lu.Flux.Count, debut, [.. depots], suite, resume);
    }

    /// <summary>Un flux et sa derniere analyse, en clair, avec ce que Jarvitel peut faire ensuite.</summary>
    private static async Task<DepotDcaJarvitel> DecrireAsync(ClientServeur serveur, string greffe, FluxDcaDuDossier f, string dossier, string nom)
    {
        var vue = await AnalyseDca.LireAsync(serveur, greffe, f.IdFlux);
        var a = vue.Valeur?.Analyse;
        var analyse = vue.Mode != "serveur" ? $"analyse non lue : {vue.Message}" : a is null ? PasAnalyse : EtatEnClair(a);
        var suite = vue.Mode != "serveur" ? "aucun geste : l'analyse ne se lit pas (voir son état)"
            : a is null ? "dca-analyser : le dépôt n'est pas encore analysé"
            : a.Etat == "EnCours" ? "dca-examiner dans un instant : l'analyse est en cours"
            : a.Etat != "Finie" ? "dca-analyser avec « relancer », sinon le greffier traite le dépôt à l'écran : l'analyse est impossible"
            : a.Perimee == true ? "dca-analyser : l'analyse est périmée, à relancer"
            : !EtatsQuiAttendent.Contains(f.EtatDemande) ? $"aucun geste : la demande est {EtatDemande(f.EtatDemande)}"
            : a.Synthese == "PretAValider" && a.Perimee == false ? "dca-valider : le greffier confirme la validation"
            : a.Synthese == "AReclamer" ? "dca-reclamer : le greffier choisit le code du motif et confirme la réclamation"
            : "dca-examiner : des contrôles restent au greffier";
        return new DepotDcaJarvitel(f.IdFlux, f.IdDemande, dossier, nom, OrigineEnClair(f.Origine), Jour(f.Cloture), Jour(f.RecuLe),
                                    EtatDemande(f.EtatDemande), analyse, a?.Id, a?.VersionMoteur, a is null ? null : Moment(a.DebutLe),
                                    a is null ? null : Peremption(a), suite);
    }

    private static string Compter(IEnumerable<DepotDcaJarvitel> depots)
        => string.Join(", ", depots.GroupBy(d => d.Analyse.StartsWith("analyse impossible", StringComparison.Ordinal) ? "analyse impossible" : d.Analyse)
                                   .Select(g => $"{g.Count()} {g.Key}"));

    // ------------------------------------------------------------------------------------------------------------- dca-analyser

    public static async Task<AnalyseDcaLanceeJarvitel> AnalyserAsync(ClientServeur serveur, string greffe, ParametresDcaAnalyser p)
    {
        if (p.Flux <= 0) throw new ArgumentException("« flux » : le numéro du flux, un entier positif (dca-a-traiter le donne).");
        var avant = Valeur(await AnalyseDca.LireAsync(serveur, greffe, p.Flux)).Analyse;
        var a = Valeur(await AnalyseDca.LancerAsync(serveur, greffe, p.Flux, p.Relancer)).Analyse
                ?? throw new InvalidOperationException($"Le serveur n'a rendu aucune analyse pour le flux {p.Flux}.");
        var chrono = Stopwatch.StartNew();
        while (a.Etat == "EnCours" && chrono.Elapsed < AttenteAnalyse)
        {
            await Task.Delay(TimeSpan.FromSeconds(1));
            a = Valeur(await AnalyseDca.LireAsync(serveur, greffe, p.Flux)).Analyse ?? a;
        }
        var nouvelle = a.Id != avant?.Id;
        var etat = Etat(a);
        var quoi = nouvelle ? "lancée" : p.Relancer ? "en cours, rendue sans en lancer une autre" : "déjà à jour, rendue sans être refaite (« relancer » la refait)";
        var resume = a.Etat switch
        {
            "EnCours" => $"Analyse n° {a.Id} du flux {p.Flux} ({a.VersionMoteur}) {quoi} : toujours en cours après {AttenteAnalyse.TotalSeconds:0} s ; "
                         + "dca-examiner la relit dans un instant.",
            "Finie" => $"Analyse n° {a.Id} du flux {p.Flux} ({a.VersionMoteur}) {quoi} : {LibelleSynthese(a.Synthese)}"
                       + $"{(a.Perimee == true ? $" — périmée : {a.RaisonPerimee}" : "")}. dca-examiner donne chaque contrôle et sa preuve.",
            _ => $"Analyse n° {a.Id} du flux {p.Flux} ({a.VersionMoteur}) {quoi} : impossible — {a.Raison}",
        };
        return new AnalyseDcaLanceeJarvitel(p.Flux, a.Id, etat, a.Etat == "Finie" ? LibelleSynthese(a.Synthese) : null, a.VersionMoteur, a.LanceePar,
                                            Moment(a.DebutLe), a.Etat == "Finie" ? Peremption(a) : null, nouvelle, resume);
    }

    // ------------------------------------------------------------------------------------------------------------- dca-examiner

    public static async Task<DcaExamineJarvitel> ExaminerAsync(ClientServeur serveur, string greffe, ParametresDcaExaminer p)
    {
        if (p.Flux <= 0) throw new ArgumentException("« flux » : le numéro du flux, un entier positif (dca-a-traiter le donne).");
        var a = Valeur(await AnalyseDca.LireAsync(serveur, greffe, p.Flux)).Analyse;
        if (a is null)
            return new DcaExamineJarvitel(p.Flux, null, PasAnalyse, null, null, null, null, null, null, null, [], [], null,
                                          $"Le flux {p.Flux} n'a jamais été analysé : dca-analyser le lance.");
        var avis = a.Avis.ToDictionary(v => v.Controle, StringComparer.Ordinal);
        var lus = Controles(a);
        ControleDcaJarvitel[] controles =
        [
            .. lus.Select(c => new ControleDcaJarvitel(c.Id, c.Libelle, c.Theme, Verdict(c.Verdict), c.Preuve?.Trouve, Source(c.Preuve?.DeTrouve),
                                                       c.Preuve?.Attendu, Source(c.Preuve?.DAttendu), c.Raison, c.MotifReclamation,
                                                       c.Etage == 1 ? "règle sans IA" : "lecture d'une pièce",
                                                       avis.TryGetValue(c.Id, out var v) ? Avis(v) : null)),
        ];
        ResteDcaJarvitel[] reste =
        [
            .. lus.Where(c => c.Verdict is "NonConforme" or "JeNeSaisPas").Select(c => new ResteDcaJarvitel(c.Id, c.Libelle, Verdict(c.Verdict), c.Verdict switch
            {
                "JeNeSaisPas" => $"l'analyse ne sait pas trancher : {c.Raison}",
                _ when !string.IsNullOrWhiteSpace(c.MotifReclamation) => $"non conforme, motif de réclamation proposé : {c.MotifReclamation}",
                _ => $"non conforme sans motif de réclamation : le greffier tranche — {c.Raison}",
            })),
        ];
        var compte = string.Join(", ", lus.GroupBy(c => Verdict(c.Verdict)).OrderBy(g => g.Key, StringComparer.Ordinal).Select(g => $"{g.Count()} {g.Key.ToLowerInvariant()}"));
        var resume = a.Etat switch
        {
            "EnCours" => $"Flux {p.Flux} : analyse n° {a.Id} ({a.VersionMoteur}) en cours depuis {Moment(a.DebutLe)} ; à relire dans un instant.",
            "Impossible" => $"Flux {p.Flux} : analyse n° {a.Id} ({a.VersionMoteur}) impossible — {a.Raison}. Le greffier traite ce dépôt à l'écran, "
                            + "ou dca-analyser la relance.",
            _ => $"Flux {p.Flux} : analyse n° {a.Id} ({a.VersionMoteur}, lancée par {a.LanceePar} le {Moment(a.DebutLe)}) : "
                 + $"{LibelleSynthese(a.Synthese)}, {Peremption(a)} ; {lus.Count} contrôle(s) — {compte} ; {reste.Length} reste(nt) au greffier"
                 + (a.TexteReclamation is { Length: > 0 } ? " ; un texte de réclamation est proposé (dca-reclamer)." : "."),
        };
        return new DcaExamineJarvitel(p.Flux, a.Id, Etat(a), a.Etat == "Finie" ? LibelleSynthese(a.Synthese) : null, a.VersionMoteur, a.LanceePar,
                                      Moment(a.DebutLe), a.FinLe is { } fin ? Moment(fin) : null, a.Etat == "Finie" ? Peremption(a) : null,
                                      a.Etat == "Impossible" ? a.Raison : null, controles, reste, a.TexteReclamation, resume);
    }

    // ------------------------------------------------------------------------------------------------------------- les ecritures

    /// <summary>Ce que l'execution relit : le geste tel que verifie, et ce que la carte a montre (flux, demande, analyse et sa synthese).</summary>
    private sealed record GestePrepare(ClientServeur Serveur, string Greffe, string Dossier, int Flux, int Demande, int IdAnalyse, string Synthese,
                                       bool Validation, GesteEcran Geste);

    /// <summary>Le geste qu'une carte de dca-reclamer ou de dca-valider enverra apres le « Confirmer », tel que verifie ; null pour une autre
    /// carte. Lecture seule ; public parce que le banc AnalyseDcaJarvitelCheck n'a pas l'acces aux membres internes.</summary>
    public static GesteEcran? GesteDuPlan(PlanEcriture plan) => (plan.Donnees as GestePrepare)?.Geste;

    /// <summary>Le flux du dossier et sa derniere analyse, finie : le depot qu'un geste viserait. Refus (erreur de l'outil, aucune carte) sinon.</summary>
    private static async Task<(FluxDuDossier Dossier, FluxDcaDuDossier Flux, AnalyseEnregistree Analyse)> DepotAsync(ClientServeur serveur, string greffe,
        string dossier, int flux, string outil)
    {
        if (string.IsNullOrWhiteSpace(dossier))
            throw new ArgumentException("« dossier » : le numéro de gestion ou le SIREN du dossier (dca-a-traiter le donne).");
        if (flux <= 0) throw new ArgumentException("« flux » : le numéro du flux analysé, un entier positif (dca-a-traiter le donne).");
        var lu = Valeur(await AnalyseDca.FluxAsync(serveur, greffe, dossier.Trim()));
        var f = lu.Flux.FirstOrDefault(x => x.IdFlux == flux)
                ?? throw new ArgumentException($"{outil} refusé : le flux {flux} n'est pas un flux du dossier {lu.NumeroGestion} (ses flux : "
                                               + (lu.Flux.Count == 0 ? "aucun" : string.Join(", ", lu.Flux.Select(x => x.IdFlux))) + "). Rien n'est préparé.");
        var a = Valeur(await AnalyseDca.LireAsync(serveur, greffe, flux)).Analyse
                ?? throw new InvalidOperationException($"{outil} refusé : le flux {flux} n'a jamais été analysé (dca-analyser le lance). Rien n'est préparé.");
        if (a.Etat == "EnCours")
            throw new InvalidOperationException($"{outil} refusé : l'analyse n° {a.Id} du flux {flux} est en cours ; attendez sa fin (dca-examiner). Rien n'est préparé.");
        if (a.Etat != "Finie")
            throw new InvalidOperationException($"{outil} refusé : l'analyse n° {a.Id} du flux {flux} est impossible ({a.Raison}). Le greffier traite ce "
                                                + "dépôt à l'écran Comptes annuels, ou dca-analyser la relance. Rien n'est préparé.");
        return (lu, f, a);
    }

    public static async Task<PlanEcriture> PreparerValidationAsync(ClientServeur serveur, string greffe, ParametresDcaValider p)
    {
        const string Outil = "dca-valider";
        var (lu, f, a) = await DepotAsync(serveur, greffe, p.Dossier, p.Flux, Outil);
        if (a.Synthese != "PretAValider")
            throw new InvalidOperationException($"{Outil} refusé : la dernière analyse du flux {f.IdFlux} (n° {a.Id}, {a.VersionMoteur}) est "
                                                + $"« {LibelleSynthese(a.Synthese)} », pas « Prêt à valider » — {PourquoiPasPret(a)} C'est le greffier qui "
                                                + "décide de ce dépôt à l'écran Comptes annuels (dca-examiner montre chaque contrôle). Rien n'est préparé.");
        if (a.Perimee != false)
            throw new InvalidOperationException($"{Outil} refusé : l'analyse n° {a.Id} du flux {f.IdFlux} est "
                                                + (a.Perimee == true ? $"périmée ({a.RaisonPerimee})" : $"peut-être périmée ({a.RaisonPerimee})")
                                                + " : une validation s'appuie sur une analyse dont on sait qu'elle est à jour. Relancez-la (dca-analyser, "
                                                + "« relancer »). Rien n'est préparé.");
        if (PourquoiPasCeFlux(f, lu.Flux) is { } pourquoi) throw new InvalidOperationException($"{Outil} refusé sur le flux {f.IdFlux} : {pourquoi} Rien n'est préparé.");
        var (valeurs, arrivee) = Saisies(lu, f, p.DateArrivee, p.MalgreAvertissements);
        var r = await VerifierAsync(serveur, greffe, valeurs, p.MalgreAvertissements, Outil);

        var lus = Controles(a);
        List<string> lignes =
        [
            DepotVise(lu, f, $"« {GesteValider} »"),
            $"Analyse n° {a.Id} ({a.VersionMoteur}, lancée par {a.LanceePar} le {Moment(a.DebutLe)}) : Prêt à valider, à jour — "
            + $"{lus.Count(c => c.Verdict is "Conforme" or "SansObjet")} contrôle(s) sur {lus.Count} conformes ou sans objet (dca-examiner donne leurs preuves).",
            arrivee,
        ];
        if (p.MalgreAvertissements) lignes.Add("« Malgré les avertissements » coché, à la demande du greffier.");
        lignes.AddRange(LignesVerifiees(r));
        lignes.Add(VerifiePar);
        return new PlanEcriture($"Valider le dépôt des comptes du dossier {lu.NumeroGestion} (exercice clos le {Jour(f.Cloture)}, flux n° {f.IdFlux}) "
                                + $"au nom de {Agent()}", [.. lignes],
                                new GestePrepare(serveur, greffe, lu.NumeroGestion, f.IdFlux, f.IdDemande, a.Id, a.Synthese!, true,
                                                 new GesteEcran(TypeGeste.Creer, [], valeurs)));
    }

    public static async Task<PlanEcriture> PreparerReclamationAsync(ClientServeur serveur, string greffe, ParametresDcaReclamer p)
    {
        const string Outil = "dca-reclamer";
        var (lu, f, a) = await DepotAsync(serveur, greffe, p.Dossier, p.Flux, Outil);
        if (a.Synthese != "AReclamer" || a.TexteReclamation is not { Length: > 0 } texte)
            throw new InvalidOperationException($"{Outil} refusé : la dernière analyse du flux {f.IdFlux} (n° {a.Id}, {a.VersionMoteur}) est "
                                                + $"« {LibelleSynthese(a.Synthese)} » : elle ne propose aucun motif de réclamation. Le greffier décide de ce "
                                                + "dépôt à l'écran Comptes annuels (dca-examiner montre ce qui reste). Rien n'est préparé.");
        if (a.Perimee == true)
            throw new InvalidOperationException($"{Outil} refusé : l'analyse n° {a.Id} du flux {f.IdFlux} est périmée ({a.RaisonPerimee}) : ses motifs "
                                                + "ne disent peut-être plus le dépôt. Relancez-la (dca-analyser, « relancer »). Rien n'est préparé.");
        if (PourquoiPasCeFlux(f, lu.Flux) is { } pourquoi) throw new InvalidOperationException($"{Outil} refusé sur le flux {f.IdFlux} : {pourquoi} Rien n'est préparé.");
        var code = (p.CodeMotif ?? "").Trim().ToUpperInvariant();
        if (code.Length == 0)
            throw new ArgumentException("« codeMotif » : le code du motif de RIG v2 que le greffier choisit est obligatoire, comme à l'écran.");
        var (valeurs, arrivee) = Saisies(lu, f, p.DateArrivee, p.MalgreAvertissements);
        valeurs[Decision] = Reclamer;
        valeurs[CodeMotif] = code;
        valeurs[Motif] = texte;
        // Le flux dont viennent les motifs, jusqu'au serveur (EcrivainComptesAnnuels.FluxAnalyseAsync) : il refuse un autre depot.
        valeurs[FluxAnalyse] = f.IdFlux.ToString(CultureInfo.InvariantCulture);
        if (p.MontantManquant is { } m) valeurs[MontantManquant] = m.ToString("0.00", CultureInfo.InvariantCulture);
        var r = await VerifierAsync(serveur, greffe, valeurs, p.MalgreAvertissements, Outil);

        var motifs = Controles(a).Where(c => c.Verdict == "NonConforme" && !string.IsNullOrWhiteSpace(c.MotifReclamation)).Select(c => c.MotifReclamation!).ToArray();
        List<string> lignes =
        [
            DepotVise(lu, f, $"« {Reclamer} » (étape « Réclamation ou refus »)"),
            $"Analyse n° {a.Id} ({a.VersionMoteur}, lancée par {a.LanceePar} le {Moment(a.DebutLe)}) : À réclamer, {Peremption(a)} — "
            + $"{motifs.Length} motif(s) : {string.Join(" ; ", motifs)}.",
            $"Code du motif : {code}" + (p.MontantManquant is { } montant ? $", montant manquant {montant.ToString("0.00", Francais)} €" : "")
            + " (choisi par le greffier).",
            "Texte de la réclamation, proposé par l'analyse :",
            .. texte.Split('\n').Select(l => l.TrimEnd('\r')).Where(l => l.Trim().Length > 0).Select(l => "  " + l),
            arrivee,
        ];
        if (p.MalgreAvertissements) lignes.Add("« Malgré les avertissements » coché, à la demande du greffier.");
        lignes.AddRange(LignesVerifiees(r));
        lignes.Add(VerifiePar);
        return new PlanEcriture($"Réclamer le dépôt des comptes du dossier {lu.NumeroGestion} (exercice clos le {Jour(f.Cloture)}, flux n° {f.IdFlux}) "
                                + $"au nom de {Agent()}", [.. lignes],
                                new GestePrepare(serveur, greffe, lu.NumeroGestion, f.IdFlux, f.IdDemande, a.Id, a.Synthese!, false,
                                                 new GesteEcran(TypeGeste.Creer, [], valeurs)));
    }

    /// <summary>
    /// Executer, apres le « Confirmer » de l'agent : le flux et l'analyse sont RELUS -- meme analyse, meme synthese, pas perimee (a jour pour une
    /// validation), et le geste vise toujours le flux analyse (<see cref="PourquoiPasCeFlux"/>) -- puis le geste verifie, tel quel, sans
    /// « Vérifier ». Ce qui a change depuis la carte, ou un refus du serveur, leve avec son motif : rien n'est ecrit, Autowin le lit.
    /// </summary>
    private static async Task<DepotDcaEcrit> ExecuterAsync(PlanEcriture plan)
    {
        var g = (GestePrepare)plan.Donnees!;
        var lu = Valeur(await AnalyseDca.FluxAsync(g.Serveur, g.Greffe, g.Dossier));
        var f = lu.Flux.FirstOrDefault(x => x.IdFlux == g.Flux)
                ?? throw new InvalidOperationException($"Rien n'est écrit : le flux {g.Flux} n'est plus un flux du dossier {g.Dossier}.");
        var a = Valeur(await AnalyseDca.LireAsync(g.Serveur, g.Greffe, g.Flux)).Analyse;
        if (a is null || a.Id != g.IdAnalyse || a.Synthese != g.Synthese || a.Perimee == true || (g.Validation && a.Perimee != false))
            throw new InvalidOperationException($"Rien n'est écrit : l'analyse du flux {g.Flux} a changé depuis la carte ("
                                                + (a is null ? "plus d'analyse" : a.Id != g.IdAnalyse ? $"analyse n° {a.Id} à la place du n° {g.IdAnalyse}"
                                                   : a.Synthese != g.Synthese ? $"« {LibelleSynthese(a.Synthese)} » à la place de « {LibelleSynthese(g.Synthese)} »"
                                                   : Peremption(a)) + "). Préparez de nouveau.");
        if (PourquoiPasCeFlux(f, lu.Flux) is { } pourquoi) throw new InvalidOperationException($"Rien n'est écrit : {pourquoi}");
        if (f.IdDemande != g.Demande)
            throw new InvalidOperationException($"Rien n'est écrit : le flux {g.Flux} porte la demande n° {f.IdDemande}, plus la n° {g.Demande} de la carte.");
        var r = await EcranGenere.GesteAsync(g.Serveur, g.Greffe, Ecran, Demat, g.Geste);
        if (!r.Fait) throw new InvalidOperationException($"Rien n'est écrit : {MotifDuRefus(r)}");
        var geste = g.Validation ? GesteValider : Reclamer;
        return new DepotDcaEcrit(g.Flux, g.Demande, g.Dossier, geste, r.Message, r.Avertissement,
                                 [.. r.Editions.Select(e => $"{e.Document} — {e.Destinataire} ({(e.File.Length == 0 ? "édition immédiate" : e.File)}, {e.Etat})")],
                                 $"{geste} : flux n° {g.Flux} du dossier {g.Dossier} (demande n° {g.Demande}) — {r.Message}");
    }

    /// <summary>
    /// Les saisies du geste de l'ecran PROC_DCA pour le flux analyse : son dossier (numero de gestion), l'origine dematerialisee, la date de
    /// cloture DU FLUX (c'est par elle que le geste le retrouve), la date d'arrivee (saisie, sinon la date de reception du flux, celle que RIG v2
    /// pre-remplit) ; les cases de l'exercice restent vides : celles du flux (EcrivainComptesAnnuels, controle 3). Et la ligne de la carte.
    /// </summary>
    private static (Dictionary<string, string> Valeurs, string Ligne) Saisies(FluxDuDossier lu, FluxDcaDuDossier f, DateOnly? arrivee, bool malgre)
    {
        var date = arrivee ?? (f.RecuLe is { } recu ? DateOnly.FromDateTime(recu)
                       : throw new InvalidOperationException($"Le flux {f.IdFlux} ne dit pas sa date de réception : donnez « dateArrivee », comme à l'écran."));
        var valeurs = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            [Numero] = lu.NumeroGestion.Replace(" ", "", StringComparison.Ordinal),
            [Origine] = Demat,
            [Cloture] = f.Cloture!,
            [Arrivee] = date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
        };
        if (malgre) valeurs[Malgre] = "oui";
        return (valeurs, $"Date d'arrivée : {date.ToString("dd/MM/yyyy", Francais)}" + (arrivee is null ? " (réception du flux, comme RIG v2 la pré-remplit)." : " (donnée par le greffier)."));
    }

    /// <summary>Le geste en « Vérifier » (GesteEcran.Verifier) : l'ecrivain joue les controles de RIG v2 et s'arrete avant sa premiere ecriture.
    /// Refuse, l'erreur de l'outil porte le motif et les champs, aucune carte ; des AVERTISSEMENTS (la case « Malgré » en rouge) disent comment
    /// les accepter.</summary>
    private static async Task<ResultatGeste> VerifierAsync(ClientServeur serveur, string greffe, Dictionary<string, string> valeurs, bool malgre, string outil)
    {
        var r = await EcranGenere.GesteAsync(serveur, greffe, Ecran, Demat, new GesteEcran(TypeGeste.Creer, [], valeurs) { Verifier = true });
        if (r.SansEcrivain) throw new InvalidOperationException($"{outil} : démonstration — {r.Message} Rien n'est écrit, et rien ne le serait.");
        if (r.ControlesPasses) return r;
        var avertissements = !malgre && r.Erreurs.Any(e => e.Champ == Malgre)
            ? " Ce sont des avertissements de RIG v2 : si le greffier les accepte, redemandez avec « malgreAvertissements »: true (la case « Malgré les "
              + "avertissements » de l'écran)."
            : "";
        throw new InvalidOperationException($"{outil} refusé par les contrôles de RIG v2, rien n'est écrit : {MotifDuRefus(r)}{avertissements}");
    }

    /// <summary>La ligne de la carte qui dit QUEL depot le geste vise : le flux analyse, sa demande, son dossier, son exercice.</summary>
    private static string DepotVise(FluxDuDossier lu, FluxDcaDuDossier f, string geste)
        => $"Dépôt visé : flux n° {f.IdFlux} ({OrigineEnClair(f.Origine)}, reçu le {Jour(f.RecuLe)}), demande n° {f.IdDemande} {EtatDemande(f.EtatDemande)}, "
           + $"dossier {lu.NumeroGestion}, exercice clos le {Jour(f.Cloture)} — le flux analysé, celui que {geste} retrouve par sa date de clôture "
           + "(aucun flux plus récent de cet exercice n'attend).";

    private static IEnumerable<string> LignesVerifiees(ResultatGeste r)
        => [$"Contrôles de RIG v2 vérifiés par le serveur (« Vérifier »), sans rien écrire : {r.Message}",
            .. r.Propositions.Select(p => $"Calculé par RIG v2 : {p.Key} = {p.Value.Replace("\n", " ; ", StringComparison.Ordinal)}")];

    // ------------------------------------------------------------------------------------------------------------- la regle du lot 20

    /// <summary>
    /// Le flux que le geste de l'ecran PROC_DCA retrouve pour la cloture <paramref name="cloture"/> (« aaaa-mm-jj ») : la demande DCADEMAT du
    /// dossier qui attend (Q, I ou N) dont le flux a cette cloture, la plus recente (EcrivainComptesAnnuels.DematAsync ; fluxVise du panneau).
    /// Null : aucune, le geste refuserait.
    /// </summary>
    public static FluxDcaDuDossier? FluxVise(IEnumerable<FluxDcaDuDossier> liste, string? cloture)
        => string.IsNullOrEmpty(cloture) ? null
         : liste.Where(f => f.Cloture == cloture && EtatsQuiAttendent.Contains(f.EtatDemande)).MaxBy(f => f.IdDemande);

    /// <summary>
    /// Pourquoi un geste ne doit pas partir sur le flux ANALYSE <paramref name="analyse"/> (regle du lot 20 ; pourquoiPasCeFlux du panneau) :
    /// sans cloture le geste ne le retrouve pas ; une demande qui n'attend plus ne se valide ni ne se reclame ; un flux plus recent du meme
    /// exercice qui attend serait vise a sa place. Null : le geste visera bien le flux analyse.
    /// </summary>
    public static string? PourquoiPasCeFlux(FluxDcaDuDossier analyse, IEnumerable<FluxDcaDuDossier> liste)
    {
        if (analyse.Cloture is null)
            return $"le flux analysé (n° {analyse.IdFlux}) ne déclare pas de date de clôture : le geste de l'écran ne peut pas le retrouver.";
        if (!EtatsQuiAttendent.Contains(analyse.EtatDemande))
            return $"la demande du flux analysé (n° {analyse.IdDemande}) est {EtatDemande(analyse.EtatDemande)} : seule une demande qui attend "
                   + "(qualifiée, interrompue ou réclamée) se valide ou se réclame.";
        var vise = FluxVise(liste, analyse.Cloture);
        if (vise?.IdFlux == analyse.IdFlux) return null;
        return vise is not null
            ? $"un flux plus récent du même exercice (n° {vise.IdFlux}, demande n° {vise.IdDemande}) attend : le geste de l'écran porterait sur lui, "
              + "pas sur le flux analysé. Analysez-le d'abord."
            : "aucune demande de cet exercice n'attend : le geste ne viserait aucun dépôt.";
    }

    // ------------------------------------------------------------------------------------------------------------- le serveur, en clair

    private static (ClientServeur Serveur, string Greffe) Branche()
        => (Serveur() ?? throw new InvalidOperationException(
                "Aucun serveur de RIG n'est branché : l'application montre la démonstration, elle n'a ni dépôts de comptes ni analyses du greffe."),
            SessionAgent.CodeGreffe ?? throw new InvalidOperationException("Aucun greffe n'est ouvert dans l'application de l'agent."));

    /// <summary>La valeur d'un appel du panneau (Pont/AnalyseDca.cs), ou son motif en erreur de l'outil : un refus du serveur (flux ou dossier
    /// introuvable...) est une erreur de parametre, le reste (refuse, sans greffe, panne) une erreur de l'outil. Jamais une valeur inventee.</summary>
    private static T Valeur<T>(VueAnalyseDca<T> vue) where T : class
    {
        if (vue.Mode == "serveur" && vue.Valeur is { } v) return v;
        if (vue.Mode == "refus") throw new ArgumentException(vue.Message);
        throw new InvalidOperationException(vue.Message ?? $"Le serveur de RIG n'a rien rendu ({vue.Mode}).");
    }

    private sealed record SourceLue(string? Champ, string? Piece, int? Page, string? Phrase, string? Lecture);
    private sealed record PreuveLue(string? Trouve, SourceLue? DeTrouve, string? Attendu, SourceLue? DAttendu);
    private sealed record ControleLu(string Id, string Libelle, string Theme, string Verdict, PreuveLue? Preuve, string Raison, string? MotifReclamation, int Etage);

    /// <summary>Les controles de l'analyse (Resultats : ResultatControle[] du moteur, en JSON camelCase) ; vide en cours ou impossible.</summary>
    private static List<ControleLu> Controles(AnalyseEnregistree a)
        => a.Resultats is { ValueKind: JsonValueKind.Array } r ? r.Deserialize<List<ControleLu>>(Web) ?? [] : [];

    /// <summary>Pourquoi une analyse finie n'est pas « Prêt à valider » : ce qui reste au greffier (cinq au plus), nomme.</summary>
    private static string PourquoiPasPret(AnalyseEnregistree a)
    {
        var restent = Controles(a).Where(c => c.Verdict is "NonConforme" or "JeNeSaisPas").ToList();
        if (restent.Count == 0) return "aucun contrôle ne laisse passer le dépôt sans regard du greffier.";
        return $"{restent.Count} contrôle(s) restent au greffier : "
               + string.Join(" ; ", restent.Take(5).Select(c => $"{c.Libelle} ({Verdict(c.Verdict).ToLowerInvariant()})"))
               + (restent.Count > 5 ? $" ; et {restent.Count - 5} autre(s)." : ".");
    }

    private const string PasAnalyse = "pas encore analysé";

    private static string EtatEnClair(AnalyseEnregistree a) => a.Etat switch
    {
        "EnCours" => "analyse en cours",
        "Impossible" => $"analyse impossible : {a.Raison}",
        _ => LibelleSynthese(a.Synthese),
    };

    private static string Etat(AnalyseEnregistree a) => a.Etat switch { "EnCours" => "en cours", "Impossible" => "impossible", _ => "finie" };

    public static string LibelleSynthese(string? synthese) => synthese switch
    {
        "PretAValider" => "prêt à valider",
        "AReviser" => "à revoir",
        "AReclamer" => "à réclamer",
        _ => synthese ?? "sans synthèse",
    };

    private static string Peremption(AnalyseEnregistree a) => a.Perimee switch
    {
        true => $"périmée : {a.RaisonPerimee}",
        null => $"à jour non vérifié : {a.RaisonPerimee}",
        _ => "à jour",
    };

    private static string Verdict(string verdict) => verdict switch
    {
        "Conforme" => "Conforme",
        "NonConforme" => "Non conforme",
        "JeNeSaisPas" => "Je ne sais pas",
        "SansObjet" => "Sans objet",
        _ => verdict,
    };

    /// <summary>D'ou vient une valeur : un champ de la base, ou une piece, sa page et la phrase citee (et sa lecture par reconnaissance).</summary>
    private static string? Source(SourceLue? s)
    {
        if (s is null) return null;
        if (s.Champ is { Length: > 0 } champ) return $"champ de base {champ}";
        if (s.Piece is not { Length: > 0 } piece) return null;
        return $"pièce {piece}" + (s.Page is { } page ? $", page {page}" : "") + (s.Phrase is { Length: > 0 } phrase ? $" : « {phrase} »" : "")
               + (s.Lecture is { Length: > 0 } lecture ? $" ({lecture})" : "");
    }

    private static string Avis(AvisControle v)
        => $"{(v.DAccord ? "d'accord" : "pas d'accord")}, {v.NomAgent} le {Moment(v.DonneLe)}" + (v.Commentaire is { Length: > 0 } c ? $" : « {c} »" : "");

    private static string EtatDemande(string etat) => etat switch
    {
        "A" => "arrivée",
        "Q" => "qualifiée",
        "R" => "réservée",
        "I" => "interrompue",
        "W" => "en attente",
        "N" => "réclamée",
        "V" => "validée",
        "T" => "terminée",
        "O" => "refusée",
        "X" => "supprimée",
        _ => $"à l'état « {etat} »",
    };

    private static string OrigineEnClair(string origine)
        => origine.StartsWith("INPI", StringComparison.OrdinalIgnoreCase) ? "flux INPI"
         : origine.StartsWith("CREFO", StringComparison.OrdinalIgnoreCase) ? "flux CREFO"
         : origine.Length > 0 ? $"dépôt dématérialisé {origine}" : "dépôt dématérialisé";

    /// <summary>Le motif d'un refus, avec les champs que l'ecran mettrait en rouge.</summary>
    private static string MotifDuRefus(ResultatGeste r)
        => r.Erreurs.Length == 0 ? r.Message : r.Message + " — " + string.Join(" ; ", r.Erreurs.Select(e => $"{e.Champ} : {e.Message}"));

    private static string Agent() => SessionAgent.NomAgent ?? "l'agent";

    private static string? Jour(string? iso)
        => iso is { Length: >= 10 } && DateTime.TryParseExact(iso[..10], "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var d)
            ? d.ToString("dd/MM/yyyy", Francais) : iso;

    private static string? Jour(DateTime? d) => d?.ToString("dd/MM/yyyy", Francais);

    private static string Moment(DateTime d) => d.ToString("dd/MM/yyyy 'à' HH:mm", Francais);

    private static int Entier(string id) => int.TryParse(id, NumberStyles.None, CultureInfo.InvariantCulture, out var n) ? n : 0;
}
