using RigV3.Contrats.EcransMain;

namespace RigV3Desktop.Pont;

// ============================================================
// « INFORMATIONS DU DOSSIER » D'UN DOSSIER DU GREFFE (plan-000b8029, lot 4, 17/12/2026).
//
// La fiche de la démonstration (Pont/FicheInformationsDossier.cs), remplie par la base : ses valeurs, toutes les lignes d'une table, et
// ses compteurs. Elle est lue dès que le dossier l'est (LireDossierAsync, Pont/DossierDuGreffe.cs) ; tant qu'elle ne l'est pas, la colonne
// dit où en est la lecture (AvisDossierVue).
//
// « Informations des formalités » et « Informations des dépôts » sont dans l'arbre mais pas encore lues : leur colonne le dit, sans champ.
// ============================================================

public sealed partial class SessionPlanTravail
{
    /// <summary>Les informations d'un dossier du greffe.</summary>
    /// <param name="Lues">Ce que la base a rendu ; null tant qu'elle n'a pas répondu.</param>
    /// <param name="Panne">Pourquoi la dernière lecture n'a rien rendu ; ce qui avait été lu avant reste affiché.</param>
    private sealed record InformationsDuGreffe(InformationsDossierLues? Lues, string Panne = "", CircuitDossier? Circuit = null);

    /// <summary>Les informations lues pendant la session (clé : greffe et numéro, comme DossiersDuGreffe).</summary>
    private readonly Dictionary<string, InformationsDuGreffe> InformationsLues = new(StringComparer.Ordinal);

    private const string LibelleInfosFormalites = "Informations des formalités", LibelleInfosDepots = "Informations des dépôts";

    private static NoeudGed NoeudFiche(string libelle) => new(libelle, ArbreDemo.IconeFicheDossier, "", 0, "", "", "", []);

    private async Task LireInformationsAsync(ClientServeur serveur, string greffe, string numero)
    {
        var lu = await LectureEcransMain.LireAsync(serveur, greffe, "les informations de ce dossier",
            (s, g) => s.LireAsync<InformationsDossierDemande>(RoutesInformationsDossier.Pour(g, numero)));
        Planifier(() =>
        {
            // Fermé, ou le greffe de la session a changé entre-temps : il n'y a plus rien à remplir.
            if (Reel(numero) is not { } reel || reel.Greffe != greffe) return;
            var avant = InformationsLues.GetValueOrDefault(greffe + "|" + numero)?.Lues;
            InformationsLues[greffe + "|" + numero] = lu is { DuServeur: true, Valeur.Informations: { } infos } ? new(infos, Circuit: lu.Valeur.Circuit)
                : new(avant, lu.DuServeur ? "La base n'a plus ce dossier." : lu.Message ?? "La base du greffe n'a pas répondu.");
        });
    }

    private InformationsDuGreffe? InformationsDe(DossierDuGreffe reel) => InformationsLues.GetValueOrDefault(reel.Greffe + "|" + reel.Affaire.Numero);

    /// <summary>La fiche choisie dans l'arbre n'est pas encore lue dans la base : « Informations des formalités » ou « des dépôts ».</summary>
    private bool FichePasEncoreLue => NoeudSelectionne is { EstFiche: true, Libelle: LibelleInfosFormalites or LibelleInfosDepots };

    /// <summary>La fiche d'un dossier du greffe ; null tant que ses informations ne sont pas lues (la colonne montre alors l'avis).</summary>
    private FicheColonneVue? FicheDuGreffe(DossierDuGreffe reel)
    {
        if (reel.Etat != EtatDuGreffe.Lu || FichePasEncoreLue || InformationsDe(reel) is not { Lues: { } lues } infos
            || Base() is not (var serveur, var greffe) || greffe != reel.Greffe) return null;
        var numero = reel.Affaire.Numero;
        var cle = greffe + "|" + numero;

        async Task<InformationsDossierDemande> Transmettre(GesteDossier geste)
        {
            if (Base() != (serveur, greffe) || Reel(numero)?.Greffe != greffe)
                throw new InvalidOperationException("La session du greffe a changé.");
            var resultat = await serveur.EnvoyerAsync<GesteDossier, InformationsDossierDemande>(RoutesInformationsDossier.Pour(greffe, numero), geste);
            if (resultat.Informations is { } fiche && fiche.Id == geste.Dossier && resultat.Circuit is not null && Reel(numero)?.Greffe == greffe)
            {
                InformationsLues[cle] = new(fiche, Circuit: resultat.Circuit);
                // Le bandeau et l'extrait viennent d'une lecture distincte. Ils restent intacts jusqu'à l'accord.
                if (geste.Accord == true) LectureDuDossier = LireDossierAsync(serveur, greffe, numero);
            }
            return resultat;
        }

        return VueSessionFiche("greffe:" + cle, new ParametresFiche(numero, "Dossier RCS", InformationsDossier.LibelleNoeud,
            InformationsDossier.Sections, InformationsDossier.ProcessusSources, null, 1, Etat, Verrou: true)
            { Lues = lues, Circuit = infos.Circuit, Transmettre = Transmettre });
    }

    /// <summary>Ce que la colonne dit d'un dossier lu dont la fiche ne l'est pas, ou dont une relecture a échoué ; null quand il n'y a rien à dire.</summary>
    private AvisDossierVue? AvisDesInformations(DossierDuGreffe reel)
    {
        if (FichePasEncoreLue)
            return new("autre", NoeudSelectionne!.Libelle, "RIG V3 ne les lit pas encore dans la base du greffe : aucune valeur n'est affichée.", false);
        if (InformationsDe(reel) is not { } infos) return new("lecture", TitreInformations, "Lecture des informations du dossier…", false);
        if (infos.Lues is null) return new("panne", "Informations non lues", infos.Panne, true);
        // Relecture : celle du dossier et celle de ses informations partent ensemble, une panne se dit une fois.
        return reel.Message.Length > 0 ? new("lu", TitreInformations, reel.Message, true)
             : infos.Panne.Length > 0 ? new("lu", TitreInformations, $"Relecture impossible : {infos.Panne} Ce qui est affiché a été lu plus tôt.", true) : null;
    }
}
