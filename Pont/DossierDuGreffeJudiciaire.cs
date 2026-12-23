using System.Globalization;
using RigV3.Contrats.EcransMain;

namespace RigV3Desktop.Pont;

// ============================================================
// UN NUMÉRO QUI N'EST PAS CELUI D'UN DOSSIER RCS (plan-000b8029, lot 6, 17/12/2026).
//
// Une tâche peut porter le numéro d'une procédure collective (« Admission créance » sur 2023RJ0021), d'une instance ou d'une
// inscription (une mention en marge sur 2024G000001). Jusqu'ici leur page disait « RIG V3 ne lit pas encore ce type de dossier »,
// ou, avant le lot 3, montrait la démonstration d'un dossier RCS. Désormais la base dit ce qu'est le numéro : quand la lecture d'un
// dossier RCS ne trouve rien (LireDossierAsync, Pont/DossierDuGreffe.cs), celle-ci cherche la procédure collective, l'instance ou
// l'inscription qui le porte (Serveur/Socle/EcransMain/LectureDossierJudiciaire.cs, où sont les sources RIG v2).
//
// SA PAGE : au bandeau, ce que la fiche de RIG v2 montre (débiteur ou parties, dates, juges-commissaires et mandataires, créance), et le
// dossier RCS du débiteur quand la base en a un : un clic l'ouvre. Dans l'arbre, une seule branche, « Judiciaire » (une inscription :
// « Inscriptions privilèges »), avec ses décisions, ses événements, ses documents et ses éditions (ses courriers) ; ni Kbis, ni « Dossier RCS ». Une décision ou un
// événement se lit dans la colonne du document ; une pièce de VidiGED dit qu'elle s'ouvre dans RIG v2 (DossierDuGreffePieces.cs).
// Un numéro que la base n'a nulle part le dit.
// ============================================================

public sealed partial class SessionPlanTravail
{
    /// <summary>Ce que la page dit pendant que la base cherche ce que porte un numéro qui n'est pas celui d'un dossier RCS.</summary>
    private const string RechercheJudiciaire = "Ce numéro n'est pas celui d'un dossier RCS : recherche de l'affaire qui le porte…";

    private async Task LireAffaireJudiciaireAsync(ClientServeur serveur, string greffe, string numero)
    {
        var lu = await RelireAffaireAsync(serveur, greffe, numero);
        // Ses courriers (PlanTravailActions.cs), une fois l'affaire trouvée : une instance ou une procédure collective ; une inscription n'en a pas.
        if (lu is { DuServeur: true, Valeur.Affaire: { } affaire } && EntiteDesCourriers(affaire) is { } entite)
            await LireCourriersAsync(serveur, greffe, numero, entite, affaire.Id);
    }

    /// <summary>L'affaire seule, sans les courriers qu'elle propose : après un courrier écrit, qui rejoint ses éditions (PlanTravailActions.cs).</summary>
    private async Task<LectureEcranMain<AffaireDemandee>> RelireAffaireAsync(ClientServeur serveur, string greffe, string numero)
    {
        var lu = await LectureEcransMain.LireAsync(serveur, greffe, "cette affaire", (s, g) => s.LireAsync<AffaireDemandee>(RoutesDossierJudiciaire.Pour(g, numero)));
        Planifier(() => PoserAffaireJudiciaire(greffe, numero, lu));
        return lu;
    }

    private void PoserAffaireJudiciaire(string greffe, string numero, LectureEcranMain<AffaireDemandee> lu)
    {
        // Fermé, ou le greffe de la session a changé entre-temps : il n'y a plus rien à remplir.
        if (Reel(numero) is not { } avant || avant.Greffe != greffe) return;
        if (!lu.DuServeur)
        {
            var motif = lu.Message ?? "La base du greffe n'a pas répondu.";
            Retenir(avant.Etat == EtatDuGreffe.Judiciaire ? avant with { Message = $"Relecture impossible : {motif} Ce qui est affiché a été lu plus tôt." }
                                                          : avant with { Etat = EtatDuGreffe.Panne, Message = motif });
        }
        else if (lu.Valeur!.Affaire is { } a)
        {
            var affaire = avant.Affaire with
            {
                Objet = a.Nom, Siren = a.Siren, Type = TypeDeLAffaire(a), Statut = a.Mention.Length > 0 ? "neutre" : "action", SansDossierRcs = true, TypeDossier = a.Titre,
            };
            Retenir(new(greffe, affaire, EtatDuGreffe.Judiciaire, Judiciaire: a));
            // Ses documents et ses éditions : où ils sont (la base du greffe, VidiGED, pas encore numérisés), comme ceux d'un dossier RCS.
            foreach (var document in a.Documents.Concat(a.Editions)) DocumentsDesPieces[greffe + "|" + document.Cle] = document.Document!;
        }
        else
            Retenir(avant with
            {
                Etat = EtatDuGreffe.Inconnu, Lu = null, Judiciaire = null,
                Message = $"Aucun dossier RCS, aucune procédure collective, instance ou inscription ne porte le numéro {numero} dans la base de ce greffe.",
            });
        var apres = Reel(numero)!;
        Remplir(avant, apres);
        // Relu : la page ouverte prend ce que la base a rendu de neuf (un événement, une décision), sans perdre ce que l'agent y a choisi.
        if (avant.Etat == EtatDuGreffe.Judiciaire && apres.Etat == EtatDuGreffe.Judiciaire && AffaireChargee is { } d && d.Numero == numero
            && System.Text.Json.JsonSerializer.Serialize(avant.Judiciaire) != System.Text.Json.JsonSerializer.Serialize(apres.Judiciaire)) RemonterArbre(d);
    }

    /// <summary>« PC », « Instance », « Inscription » : le type de l'onglet et des affaires récentes.</summary>
    private static string TypeDeLAffaire(AffaireJudiciaireLue a) => a.Nature switch
    {
        NaturesAffaire.ProcedureCollective => "PC",
        NaturesAffaire.Instance => "Instance",
        _ => "Inscription",
    };

    /// <summary>« Procédure collective » : ce qu'est l'affaire, en tête de puce.</summary>
    private static string NomDeLaNature(AffaireJudiciaireLue a) => a.Nature switch
    {
        NaturesAffaire.ProcedureCollective => "Procédure collective",
        NaturesAffaire.Instance => "Instance",
        _ => "Inscription",
    };

    /// <summary>« une procédure collective » : ce qu'est l'affaire, dans une phrase.</summary>
    private static string NatureEnClair(AffaireJudiciaireLue a) => "une " + NomDeLaNature(a).ToLower(CultureInfo.GetCultureInfo("fr-FR"));

    /// <summary>La colonne des informations a quelque chose à montrer. Une affaire judiciaire n'a pas de fiche d'informations : tant qu'aucune pièce
    /// n'est ouverte, sa colonne dit où les trouver (PiecesDansLArbre) ; une pièce ouverte prend ensuite toute la largeur jusqu'au fil. Vu le 18/12/2026 :
    /// la page s'ouvrait vide (arbre replié, ni Kbis ni fiche), puis un grand vide restait à droite de la pièce.</summary>
    private bool ColonneDonnees => DonneesVisible && !(GuideVisible && DossierOuvert is { } d && Reel(d.Numero) is { Etat: EtatDuGreffe.Judiciaire, Message.Length: 0 });

    private const string PiecesDansLArbre = "Ses pièces sont dans l'arbre, à gauche : choisissez-en une pour l'ouvrir ici.";

    private static string TitreJudiciaire(DossierDuGreffe reel) => reel.Judiciaire is { } a ? $"{NomDeLaNature(a)} {a.Numero}" : TitreInformations;

    // ================= Le bandeau =================

    /// <summary>Le libellé de la puce qui ouvre le dossier RCS du débiteur.</summary>
    private const string ChampDossierDuDebiteur = "Dossier RCS";

    /// <summary>Les puces du bandeau : ce qu'elle est, le dossier RCS de son débiteur, puis sa fiche.</summary>
    private static (string Libelle, string Valeur, bool Mono)[] ChampsJudiciaires(AffaireJudiciaireLue a)
        =>
        [
            ("Type", NomDeLaNature(a), false),
            ("SIREN", SirenEspace(a.Siren), true),
            (ChampDossierDuDebiteur, a.Dossier is { } d ? $"{d.Numero} {d.Designation}".TrimEnd() : "", true),
            .. a.Champs.Select(c => (c.Libelle, c.Valeur, c.Date)),
        ];

    /// <summary>La puce du dossier RCS du débiteur devient un lien : elle ouvre sa page, comme une tâche le ferait.</summary>
    private SommaireVue AvecSesLiens(DossierDuGreffe? reel, SommaireVue sommaire)
        => reel?.Judiciaire?.Dossier is not { } dossier ? sommaire
         : sommaire with { Champs = [.. sommaire.Champs.Select(c => c.Libelle == ChampDossierDuDebiteur ? c with { Ouvre = dossier.Numero } : c)] };

    // ================= L'arbre =================

    /// <summary>Sa seule branche : « Judiciaire » pour une procédure collective ou une instance, « Inscriptions privilèges » pour une inscription.
    /// Une rubrique vide n'y est pas, comme dans RIG v2 (les événements y sont masqués quand il n'y en a pas, ETP_VJUD_PC).</summary>
    private static NoeudGed ArbreJudiciaire(string titre, AffaireJudiciaireLue a)
    {
        static NoeudGed Branche(string libelle, NoeudGed[] enfants, string domaine = "") => new(libelle, "dossier", "", 0, "", "", "", enfants, domaine);
        static NoeudGed Rubrique(string libelle, NoeudGed[] enfants) => new(libelle, "sous-dossier", "", 0, "", "", "", enfants);
        var inscription = a.Nature == NaturesAffaire.Inscription;
        NoeudGed[] rubriques =
        [
            Rubrique("Décisions", [.. a.Decisions.Select(Decision)]),
            Rubrique(inscription ? "Mentions en marge" : "Événements survenus", [.. a.Evenements.Where(e => e.Survenu).Select(Evenement)]),
            Rubrique("Événements à venir", [.. a.Evenements.Where(e => !e.Survenu).Select(Evenement)]),
            Rubrique(inscription ? "Formalités d'endettement" : "Documents de la GED judiciaire", [.. a.Documents.Select(Document)]),
            Rubrique("Éditions", [.. a.Editions.Select(Document)]),
        ];
        return Branche(titre, [Branche(inscription ? "Inscriptions privilèges" : "Judiciaire", [.. rubriques.Where(r => r.Enfants.Length > 0)],
                                       inscription ? DomaineGed.Endettement : ArbreDemo.DomaineJudiciaire)]);
    }

    /// <summary>Une décision : sa date (prévue, faute d'être rendue), son type, son instance. Elle se lit en texte dans la colonne du document.</summary>
    private static NoeudGed Decision(DecisionLue d)
    {
        var date = d.Date ?? d.Prevue;
        var texte = Lignes(
            $"{(d.Type.Length > 0 ? d.Type : "Décision")}",
            d.Date is { } rendue ? $"Rendue le {Jour(rendue)}" : d.Prevue is { } prevue ? $"Prévue le {Jour(prevue)}, pas encore rendue" : "",
            d.Instance.Length > 0 ? $"Instance n°{d.Instance}{(d.Nature.Length > 0 ? " : " + d.Nature : "")}" : "",
            d.Juge.Length > 0 ? $"Juge : {d.Juge}" : "",
            d.Minute.Length > 0 ? $"Minute n°{d.Minute}" : "");
        return new NoeudGed(d.Type.Length > 0 ? d.Type : "Décision", "piece", Jour(date), DocumentPartage.PagesDuTexte(texte), "DÉCISION",
                            d.Instance.Length > 0 ? $"Instance n°{d.Instance}" : "", texte, []);
    }

    /// <summary>Un événement de procédure, ou une mention en marge. Survenu : à sa date, dans l'arbre et l'historique. À venir : son échéance dans
    /// son libellé (« au plus tard le 13/06/2026 »), sans date de pièce, pour que l'historique ne range que ce qui s'est passé.</summary>
    private static NoeudGed Evenement(EvenementLu e)
    {
        var echeance = e.Fixe is { } fixe ? $"le {Jour(fixe)}" : e.Maxi is { } maxi ? $"au plus tard le {Jour(maxi)}" : e.Mini is { } mini ? $"au plus tôt le {Jour(mini)}" : "";
        var texte = Lignes(e.Libelle,
            e.Survenu ? (e.Date is { } survenu ? $"Survenu le {Jour(survenu)}" : "") : Lignes(
                e.Fixe is { } f ? $"Date fixe : {Jour(f)}" : "", e.Mini is { } tot ? $"Au plus tôt : {Jour(tot)}" : "", e.Maxi is { } tard ? $"Au plus tard : {Jour(tard)}" : ""),
            e.Texte);
        return e.Survenu
            ? new NoeudGed(e.Libelle, "piece", Jour(e.Date), DocumentPartage.PagesDuTexte(texte), "ÉVÉNEMENT", "Événement survenu", texte, [])
            : new NoeudGed(echeance.Length > 0 ? $"{e.Libelle}, {echeance}" : e.Libelle, "piece", "", DocumentPartage.PagesDuTexte(texte), "À VENIR", "Événement à venir", texte, []);
    }

    /// <summary>Une pièce de la GED judiciaire ou de l'endettement, un courrier ou une autre édition : son identité dans la base, comme une pièce d'un dossier RCS ; son document se
    /// dit par DocumentDuGreffe (VidiGED, pas encore numérisé).</summary>
    private static NoeudGed Document(ElementLu e)
        => new(e.Libelle, "piece", Jour(e.Date), e.Document?.Pages ?? 0, e.Document is { } d ? NatureDuFichier(d) : "", e.Origine, "", []) { Cle = e.Cle };

    private static string Lignes(params string[] lignes) => string.Join("\n", lignes.Where(l => l.Length > 0));
}
