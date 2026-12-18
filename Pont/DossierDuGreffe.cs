using System.Globalization;
using System.Text.RegularExpressions;
using RigV3.Contrats.EcransMain;

namespace RigV3Desktop.Pont;

// ============================================================
// UN DOSSIER DU GREFFE DANS SA PAGE (plan-000b8029, lot 3, 17/12/2026).
//
// Jusqu'ici, ouvrir un dossier depuis « Mes tâches du jour », « Délais à tenir » ou l'écran Demandes montrait la page de
// DÉMONSTRATION à son numéro : le Kbis d'une société d'Amiens, 44 pièces et 8 éditions inventées. Avec le serveur, un dossier
// ouvert par son numéro est désormais RÉEL : sa page ne montre que ce que la base du greffe a rendu. Ce qui n'est pas encore lu,
// absent de la base ou en panne se DIT ; rien n'est rempli par la démonstration.
//
// « CETTE AFFAIRE EST RÉELLE » se demande à Reel(numero) : non null = réelle, avec ce qui a été lu. Les lots suivants (informations du
// dossier, pièces, dossiers judiciaires) ajoutent leur lecture ici, chacun dans son fichier (classe partielle).
//
// LE TYPE D'UN NUMÉRO SE LIT EN BASE (lot 6) : la base cherche d'abord un dossier RCS ; elle n'en a pas, elle cherche la procédure
// collective, l'instance ou l'inscription qui le porte (Pont/DossierDuGreffeJudiciaire.cs). Rien ne se décide sur la forme du numéro.
//
// La démonstration reste ce qu'elle était : sans serveur, partout ; avec le serveur, pour ses seules affaires quand la recherche les
// propose (OuvrirParNumero, exemple: true) ou quand leur numéro ne peut pas être celui d'un greffe (« 004151 »).
// ============================================================

/// <summary>Ce que la page d'un dossier du greffe dit à la place de ses informations : la lecture en cours, un numéro inconnu, un type de
/// dossier ou une fiche pas encore lus, une panne ; au-dessus d'elles, une relecture qui a échoué (« lu »).</summary>
/// <param name="Etat">« lecture », « lu », « inconnu », « autre » ou « panne ».</param>
/// <param name="Relire">La page propose « Réessayer » (le geste « ouvrirNumero », qui relit la base).</param>
public sealed record AvisDossierVue(string Etat, string Titre, string Texte, bool Relire);

public sealed partial class SessionPlanTravail
{
    /// <summary>Lu : un dossier RCS ; Judiciaire : une procédure collective, une instance ou une inscription (DossierDuGreffeJudiciaire.cs).</summary>
    private enum EtatDuGreffe { Lecture, Lu, Judiciaire, Inconnu, NonLu, Panne }

    /// <summary>Un dossier du greffe ouvert pendant la session, et ce que la base en a rendu.</summary>
    /// <param name="Affaire">Son numéro, son nom et son SIREN tels qu'on les connaît : lus, sinon retenus d'une ouverture passée, sinon vides.</param>
    /// <param name="Greffe">Le code du greffe dont la base a été lue.</param>
    /// <param name="Lu">Ce que la base a rendu ; null tant qu'elle n'a pas répondu, et pour un numéro qu'elle n'a pas.</param>
    /// <param name="Message">Ce que la page dit hors de l'état « lu » ; dans cet état, une relecture qui a échoué.</param>
    /// <param name="Judiciaire">Ce que la base a rendu d'une affaire qui n'est pas un dossier RCS (état Judiciaire).</param>
    private sealed record DossierDuGreffe(string Greffe, Dossier Affaire, EtatDuGreffe Etat, DossierLu? Lu = null, string Message = "",
                                          AffaireJudiciaireLue? Judiciaire = null);

    /// <summary>Les dossiers du greffe ouverts pendant la session (clé : greffe et numéro).</summary>
    private readonly Dictionary<string, DossierDuGreffe> DossiersDuGreffe = new(StringComparer.Ordinal);

    /// <summary>La dernière lecture d'un dossier partie vers la base : un banc l'attend avant de relire la vue.</summary>
    public Task LectureDuDossier { get; private set; } = Task.CompletedTask;

    private const string TitreInformations = "Informations du dossier", NonRenseigne = "non renseigné";

    /// <summary>L'extrait dans l'arbre d'un dossier du greffe : la base vient de le rendre, il est à jour.</summary>
    private const string LibelleKbisDuGreffe = "Kbis à jour";

    /// <summary>CETTE AFFAIRE EST RÉELLE : ce que la base du greffe de la session en a rendu ; null pour une affaire de la démonstration.</summary>
    private DossierDuGreffe? Reel(string? numero)
        => numero is not null && Base() is (_, var greffe) ? DossiersDuGreffe.GetValueOrDefault(greffe + "|" + numero) : null;

    private void Retenir(DossierDuGreffe d) => DossiersDuGreffe[d.Greffe + "|" + d.Affaire.Numero] = d;

    /// <summary>L'affaire de démonstration à ce numéro vient d'être choisie : la page n'est plus celle du dossier du greffe.</summary>
    private void OublierDuGreffe(string numero)
    {
        if (Reel(numero) is { } reel) DossiersDuGreffe.Remove(reel.Greffe + "|" + numero);
    }

    /// <summary>Ce numéro s'ouvre depuis la base : un serveur et un greffe sont là, et il a la forme d'un numéro du greffe (année, une ou
    /// deux lettres, chiffres), même s'il est aussi celui d'une affaire de démonstration -- une tâche du greffe au numéro
    /// « 2026B01067 » n'est pas AMIENS BILLARDS -- ou il n'est pas de la démonstration.</summary>
    private bool VientDuGreffe(string numero) => Base() is not null && (FormeDuGreffe().IsMatch(Colle(numero)) || !NumeroDeDemonstration(numero));

    [GeneratedRegex(@"^\d{4}[A-Z]{1,2}\d{4,6}$")]
    private static partial Regex FormeDuGreffe();

    /// <summary>« 2022 b 00004 » : « 2022B00004 », comme la base l'écrit et le compare. Un texte qui n'est pas un numéro reste tel quel.</summary>
    private static string Colle(string numero)
        => numero.Replace(" ", "", StringComparison.Ordinal).ToUpperInvariant() is var n && FormeDuGreffe().IsMatch(n) ? n : numero.Trim();

    /// <summary>Un dossier du greffe avant sa lecture : ce qui en est déjà lu, ou retenu d'une ouverture passée ; celui d'un autre greffe,
    /// au nom de la ligne qui l'a ouvert ; sinon son numéro seul.</summary>
    private Dossier AffaireDuGreffe(string numeroDossier)
    {
        var numero = Colle(numeroDossier);
        return Reel(numero)?.Affaire ?? DossiersRcsRetenus().FirstOrDefault(d => d.Numero == numero) ?? DossierNational(numero)
               ?? new Dossier(numero, "", "", "RCS", "action");
    }

    // ================= Ouvrir =================

    /// <summary>Ouvre la page d'un dossier du greffe : tout de suite, avec ce qu'on en sait, puis elle se remplit quand la base répond.</summary>
    private void OuvrirDossierDuGreffe(string numeroDossier)
    {
        if (Base() is not (var serveur, var greffe)) return;
        // Une tâche de la démonstration ne suit pas sur un dossier du greffe.
        FermerTache();
        Onglets.Masquer();
        DonneesVisible = true;
        var affaire = AffaireDuGreffe(numeroDossier);
        // Ouvert depuis « Dans tous les greffes » : la base d'un autre greffe ne se lit pas d'ici. Une affaire judiciaire de l'index national n'y
        // passe pas encore par la base, même de ce greffe : celle d'une tâche ou d'un délai, oui (DossierDuGreffeJudiciaire.cs).
        if (DossierNational(affaire.Numero) is { } ailleurs && DossiersRcsRetenus().All(d => d.Numero != affaire.Numero))
        {
            Retenir(new(greffe, ailleurs, EtatDuGreffe.NonLu, Message: ailleurs.SansDossierRcs
                ? "Affaire ouverte depuis « Dans tous les greffes » : RIG V3 n'en lit pas encore la page d'ici ; ouverte depuis une tâche ou un délai, elle se lit."
                : "Ce dossier est tenu par un autre greffe : sa page ne se lit que depuis ce greffe."));
            OuvrirDossier(ailleurs);
            return;
        }
        // Déjà lu pendant la session : sa page tout de suite, la base la rafraîchit.
        if (Reel(affaire.Numero) is not { Etat: EtatDuGreffe.Lu or EtatDuGreffe.Judiciaire })
            Retenir(new(greffe, affaire, EtatDuGreffe.Lecture, Message: "Lecture du dossier dans la base du greffe…"));
        OuvrirDossier(affaire);
        LectureDuDossier = Task.WhenAll(LireDossierAsync(serveur, greffe, affaire.Numero), LirePiecesAsync(serveur, greffe, affaire.Numero));
    }

    /// <summary>Lit le dossier, puis pose la réponse sur le fil de la page.</summary>
    private async Task LireDossierAsync(ClientServeur serveur, string greffe, string numero)
    {
        var lu = await LectureEcransMain.LireAsync(serveur, greffe, "ce dossier", (s, g) => s.LireAsync<DossierDemande>(RoutesDossier.Pour(g, numero)));
        Planifier(() => PoserDossierLu(greffe, numero, lu));
        // Ses informations, une fois le dossier trouvé : la page est déjà là quand elles arrivent.
        if (lu is { DuServeur: true, Valeur.Dossier: not null }) await LireInformationsAsync(serveur, greffe, numero);
        // Aucun dossier RCS à ce numéro : c'est peut-être celui d'une procédure collective, d'une instance ou d'une inscription.
        else if (lu.DuServeur) await LireAffaireJudiciaireAsync(serveur, greffe, numero);
    }

    private void PoserDossierLu(string greffe, string numero, LectureEcranMain<DossierDemande> lu)
    {
        // Fermé, ou le greffe de la session a changé entre-temps : il n'y a plus rien à remplir.
        if (Reel(numero) is not { } avant || avant.Greffe != greffe) return;
        if (!lu.DuServeur)
        {
            var motif = lu.Message ?? "La base du greffe n'a pas répondu.";
            Retenir(avant.Etat is EtatDuGreffe.Lu or EtatDuGreffe.Judiciaire
                ? avant with { Message = $"Relecture impossible : {motif} Ce qui est affiché a été lu plus tôt." }
                : avant with { Etat = EtatDuGreffe.Panne, Message = motif });
        }
        else if (lu.Valeur!.Dossier is { } d)
        {
            var affaire = avant.Affaire with { Objet = d.Designation, Siren = d.Siren, Statut = d.Identite.Radiation is null ? "action" : "neutre" };
            Retenir(new(greffe, affaire, EtatDuGreffe.Lu, d));
            // Retenu : l'onglet, les affaires récentes et la recherche le retrouvent avec son nom au démarrage suivant.
            AffairesOuvertes.OuvrirDeLaBase(greffe, numero, d.Siren, d.Designation);
        }
        // Pas un dossier RCS : la page attend la lecture de l'affaire judiciaire (LireAffaireJudiciaireAsync), qui dira ce qu'il est. Déjà
        // ouverte, elle reste affichée jusqu'à sa relecture.
        else if (avant.Etat != EtatDuGreffe.Judiciaire)
            Retenir(avant with { Etat = EtatDuGreffe.Lecture, Lu = null, Message = RechercheJudiciaire });
        Remplir(avant, Reel(numero)!);
    }

    /// <summary>La page déjà ouverte prend ce qui vient d'être lu : le nom de son onglet, son arbre, ses éditions si elles attendaient son
    /// SIREN. L'agent peut être passé sur un autre onglet : il y reste.</summary>
    private void Remplir(DossierDuGreffe avant, DossierDuGreffe apres)
    {
        var d = apres.Affaire;
        if (Onglets.Onglets.FirstOrDefault(o => o.Code == CodeOngletAffaire(d.Numero)) is { } onglet) onglet.Libelle = LibelleOngletAffaire(d);
        if (apres.Etat is EtatDuGreffe.Lu or EtatDuGreffe.Judiciaire && avant.Etat != apres.Etat) Etat.Consulter(d.Numero, d.Objet, d.Siren, d.Type, d.Statut);
        if (AffaireChargee?.Numero != d.Numero) return;
        var ouverte = DossierOuvert is not null;
        AffaireChargee = d;
        if (ouverte) DossierOuvert = d;
        // Relu sans changement d'état : l'arbre, la pièce et les cartes restent comme l'agent les a laissés.
        if (avant.Etat == apres.Etat) return;
        MonterArbre(d);
        if (!EditionsDuGreffeLues) Editions = EditionsDuGreffe(d);
    }

    // ================= Ce que la page montre =================

    /// <summary>L'arbre d'un dossier du greffe : ses informations et son extrait Kbis. Rien tant que la base ne connaît pas le dossier.</summary>
    private static NoeudGed ArbreDuGreffe(DossierDuGreffe reel)
    {
        static NoeudGed Branche(string libelle, NoeudGed[] enfants, string domaine = "") => new(libelle, "dossier", "", 0, "", "", "", enfants, domaine);
        var d = reel.Affaire;
        var titre = $"{d.Numero} {d.Objet}".TrimEnd() + (d.Siren.Length > 0 ? $"   (Siren : {d.Siren})" : "");
        if (reel is { Etat: EtatDuGreffe.Judiciaire, Judiciaire: { } affaire }) return ArbreJudiciaire(titre, affaire);
        // En lecture, la base n'a pas encore dit ce qu'est ce numéro : une tâche peut porter celui d'une procédure ou d'une inscription. Rien n'est
        // annoncé, pas même un Kbis (juge du plan-000b8029, 18/12/2026 : « Kbis à jour » s'affichait sur une procédure le temps de la reconnaître).
        if (reel.Etat is not EtatDuGreffe.Lu) return Branche(titre, []);
        var texte = reel.Lu is { } lu ? TexteDuKbis(ApercuKbisDossier.Vue(lu, reel.Greffe)) : "";
        return Branche(titre,
        [
            Branche("Dossier RCS",
            [
                new NoeudGed(LibelleKbisDuGreffe, "piece", Jour(DateTime.Today), 0, "EXTRAIT",   // ses pages se comptent une fois dessiné (ExtraitNational.tsx)
                             "Base du greffe", texte, []),
                NoeudFiche(InformationsDossier.LibelleNoeud),
                // Les deux autres fiches de RIG v2, à leur place ; pas encore lues, elles le disent (DossierDuGreffeInformations.cs).
                Branche("Dépôts d'actes", [NoeudFiche(LibelleInfosDepots)]),
                Branche("Formalités", [NoeudFiche(LibelleInfosFormalites)]),
            ], ArbreDemo.DomaineRcs),
        ]);
    }

    /// <summary>L'extrait en texte : ce que montrent sa fenêtre détachée et la recherche dans les pièces.</summary>
    private static string TexteDuKbis(VueKbis k)
        => string.Join("\n", new[] { k.GreffeLibelle, $"Extrait Kbis, numéro de gestion {k.Gestion}, à jour au {k.Fraicheur}" }
            .Concat(k.Sections.SelectMany(s => s.Lignes.Where(l => l.Libelle.Length > 0).Select(l => l.Titre.Length > 0 ? $"{l.Titre} : {l.Libelle}" : l.Libelle).Prepend("\n" + s.Titre))));

    /// <summary>Le Kbis à jour, sur la démonstration comme sur un dossier du greffe.</summary>
    private static bool EstKbisAJour(NoeudGed n) => n.Libelle is ArbreDemo.LibelleKbisAJour or LibelleKbisDuGreffe;

    /// <summary>L'extrait d'un dossier du greffe dans la colonne du document : celui de la base (l'arbre n'a de Kbis qu'une fois le dossier lu).</summary>
    private ApercuVue ApercuDuGreffe(DossierDuGreffe reel, NoeudGed n)
    {
        var kbis = EstKbisAJour(n) && reel.Lu is { } lu ? ApercuKbisDossier.Vue(lu, reel.Greffe) : null;
        var document = DocumentDuGreffe(reel.Greffe, n);
        var adresse = document?.Adresse ?? n.Fichier;
        // Un texte : celui d'un courrier écrit depuis la page (PlanTravailActions.cs), le seul élément sans fichier qui en porte un.
        FeuilleApercuVue[] feuilles = document is not null || EstKbisAJour(n) || n.APdf ? []
            : [.. Enumerable.Range(1, Math.Max(1, n.Pages)).Select(f => new FeuilleApercuVue(f, Math.Max(1, n.Pages), TextePage(n, f), null))];
        return new ApercuVue(n.Extension, n.Pages, n.Date, n.Libelle, ApercuMessage,
                             adresse.Length > 0, adresse, ApercuPage, kbis, feuilles, Editable: false)
        {
            Origine = n.Cle.Length > 0 ? n.Origine : "", Document = adresse.Length > 0 ? null : document, Refus = RefusDuGreffe(n),
        };
    }

    /// <summary>La fiche sommaire d'un dossier du greffe : ce que la base a rendu, et elle seule.</summary>
    private static Sommaire SommaireDuGreffe(DossierDuGreffe reel)
        => reel.Judiciaire is { } affaire ? new Sommaire("", "", "", "", affaire.Nom, "", "", "", "", "", affaire.Mention)
         : reel.Lu is not { Identite: var i } lu ? new Sommaire("", "", "", "", reel.Affaire.Objet, "", "", "", "", "", "")
            : new Sommaire(i.FormeJuridique, i.Sigle, i.NomCommercial, i.Civilite, lu.Designation, i.Adresse, i.GestionAnterieure, Jour(i.Immatriculation), Jour(i.Cessation),
                           Jour(i.MiseAJour), i.Radiation is { } r ? $"Radié le {Jour(r)}" : "");

    private static string Jour(DateTime? d) => d?.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture) ?? "";

    /// <summary>Les champs du bandeau. Ceux que tout dossier RCS porte disent « non renseigné » quand la base ne les a pas ; les autres ne
    /// s'affichent que remplis, comme sur la démonstration.</summary>
    private static (string Libelle, string Valeur, bool Mono)[] ChampsDuGreffe(DossierDuGreffe reel, Sommaire s)
    {
        if (reel.Judiciaire is { } affaire) return ChampsJudiciaires(affaire);
        if (reel.Lu is not { } lu) return [("SIREN", SirenEspace(reel.Affaire.Siren), true)];
        static string OuNon(string v) => v.Length > 0 ? v : NonRenseigne;
        return
        [
            ("SIREN", OuNon(SirenEspace(lu.Siren)), true),
            ("Type", lu.Physique ? "Personne physique" : "Personne morale", false),
            ("Forme juridique", OuNon(s.FormeJuridique), false),
            ("Sigle", s.Sigle, false),
            ("Nom commercial", s.NomCommercial, false),
            ("Civilité", lu.Physique ? s.Civilite : "", false),
            ("Désignation", OuNon(s.Designation), false),
            ("Adresse", OuNon(s.Adresse), false),
            ("Immatriculation", OuNon(s.Immatriculation), true),
            ("Cessation", s.Cessation, true),
            ("Gestion antérieure", s.GestionAnterieure, true),
            ("Mise à jour", s.DateMaj, true),
        ];
    }

    /// <summary>« 908738420 » : « 908 738 420 ».</summary>
    private static string SirenEspace(string siren) => siren.Length == 9 ? $"{siren[..3]} {siren[3..6]} {siren[6..]}" : siren;

    /// <summary>Ce que la colonne des données dit tant que les informations du dossier ne sont pas lues ; null sur la démonstration.</summary>
    private AvisDossierVue? AvisDuGreffe(DossierDuGreffe? reel) => reel?.Etat switch
    {
        null => null,
        EtatDuGreffe.Lecture => new("lecture", TitreInformations, reel.Message, false),
        EtatDuGreffe.Lu => AvisDesInformations(reel),
        EtatDuGreffe.Judiciaire => reel.Message.Length > 0 ? new("lu", TitreJudiciaire(reel), reel.Message, true)
                                 : GuideVisible ? null : new("lu", TitreJudiciaire(reel), PiecesDansLArbre, false),
        EtatDuGreffe.Inconnu => new("inconnu", "Dossier introuvable", reel.Message, true),
        EtatDuGreffe.NonLu => new("autre", "Dossier pas encore lu", reel.Message, false),
        _ => new("panne", "Dossier non lu", reel.Message, true),
    };

    /// <summary>Le greffe en tête des courriers d'un dossier du greffe : celui de sa base ; null sur la démonstration.</summary>
    private Greffe? GreffeDuDossier(Dossier d)
        => Reel(d.Numero) is not { } reel ? null
         : reel.Lu?.Registre.Greffe is { Nom.Length: > 0 } g ? new Greffe(reel.Greffe, g.Ville, g.Nom, g.Adresse)
         : Greffes.Tous.FirstOrDefault(g => g.Code == reel.Greffe) ?? new Greffe(reel.Greffe, "", $"Greffe {reel.Greffe}", "");

    /// <summary>Imprimer, envoyer par mail et enregistrer ne sont que simulés dans cette page, avec les imprimantes et les destinataires de
    /// la démonstration. Sur un dossier du greffe, rien ne se fait et la page le dit : vrai si ce geste est arrêté ici.</summary>
    private bool GesteNonBranche(string geste)
    {
        if (Reel(DossierOuvert?.Numero) is null) return false;
        if (ApercuNoeud is null && KbisVisible() is { } kbis) ApercuNoeud = kbis;
        GuideVisible = ApercuNoeud is not null;
        ApercuMessage = $"{geste} n'est pas encore branché sur les dossiers du greffe : rien n'a été fait.";
        return true;
    }

    // ================= Ses éditions =================

    /// <summary>La file des éditions de ce dossier est lue, ou en lecture : il lui faut son SIREN, connu une fois le dossier lu ou retenu.</summary>
    private bool EditionsDuGreffeLues;

    /// <summary>Les éditions en attente d'un dossier du greffe ; aucune, et pourquoi, tant que la file ne peut pas être lue.</summary>
    private LigneEdition[] EditionsDuGreffe(Dossier d)
    {
        EditionsDuGreffeLues = FileDe(d) is not null;
        if (EditionsDuGreffeLues) return EditionsDe(d);
        AvisEditions = null;
        EditionsDeLaBase = true;
        VideEditions = Reel(d.Numero) switch
        {
            { Etat: EtatDuGreffe.Lecture } => VideLecture,
            { Judiciaire: { } affaire } => $"Les éditions d'{NatureEnClair(affaire)} ne sont pas encore lues par RIG V3.",
            _ => "Les éditions de ce dossier ne sont pas lues.",
        };
        return [];
    }

    /// <summary>La clé de l'arbre retenu (pièces ajoutées, renommages, cartes) : un dossier du greffe a la sienne, pour que ce qui a été
    /// rangé du temps où sa page montrait la démonstration n'y revienne pas -- et ne soit pas effacé non plus.</summary>
    private string CleDeLArbre(string numero) => Reel(numero) is { } reel ? reel.Greffe + ":" + numero : numero;
}
