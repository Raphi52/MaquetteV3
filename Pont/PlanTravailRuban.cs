using System.Text.Json;

namespace RigV3Desktop.Pont;

// ============================================================
// LE RUBAN DU DOSSIER, cote session (/draft conv-3132, 23/12/2026, proposition 2 « Le ruban » : « elle devrait etre evolutive en
// fonction de l'element du dossier que j'ai selectionne »). L'entete de la page (web/src/plan/Ruban.tsx) a deux onglets :
//   - « Dossier », toujours la : les actions de l'affaire (PlanTravailActions.cs) ;
//   - l'ELEMENT que l'agent vient de toucher : une piece, une rubrique ou un sous-dossier du classeur, une etape de la saisie, une
//     ligne des editions. Le toucher ouvre son onglet ; revenir a « Dossier » ne le deselectionne pas.
//
// L'element est retenu ICI, pas dans la page : il survit a un detour par un ecran (l'affaire reste chargee, SuivreOngletActif) et
// suit l'arbre quand la base le relit (RemonterArbre). Ouvrir un dossier n'en choisit aucun (OuvrirDossier) : le ruban s'ouvre sur
// « Dossier ». Une fiche (« Informations du dossier ») non plus : c'est le dossier lui-meme.
//
// Une action du DOSSIER qui montre une piece (« Kbis a jour ») donne son onglet a cette piece sans l'ouvrir : les boutons qu'on
// vient de cliquer ne partent pas sous la souris.
//
// Les gestes sur un noeud du classeur sont ceux de son menu « trois points » (PlanTravail.cs), sur l'element choisi.
// ============================================================

/// <summary>Le ruban de l'entete : l'onglet montre, et l'element qui a le sien.</summary>
/// <param name="SurElement">L'onglet de l'element est montre ; faux : « Dossier ».</param>
/// <param name="Element">Nul : rien de choisi, « Dossier » est seul.</param>
public sealed record RubanVue(bool SurElement, ElementDossierVue? Element);

/// <summary>L'element choisi, et ce que ses boutons ont besoin de savoir.</summary>
/// <param name="Genre">« piece », « rubrique » (ou un sous-dossier), « etape », « edition ».</param>
/// <param name="Titre">Ce que son onglet affiche.</param>
public sealed record ElementDossierVue(string Genre, string Titre)
{
    /// <summary>L'identifiant de sa ligne dans le classeur ; vide pour une etape ou une edition.</summary>
    public string Id { get; init; } = "";
    /// <summary>La teinte de sa rubrique dans le classeur (1 a 8), que son onglet reprend ; 0 hors rubrique.</summary>
    public int Groupe { get; init; }
    /// <summary>Une rubrique : les pieces qu'elle range, sous-dossiers compris.</summary>
    public int Pieces { get; init; }
    /// <summary>Une rubrique : sa carte et tous ses sous-dossiers sont ouverts, il ne reste qu'a replier.</summary>
    public bool ToutOuvert { get; init; }
    /// <summary>Une piece : elle a un formulaire (« Éditer »).</summary>
    public bool Editable { get; init; }
    /// <summary>Les gestes grises sur un dossier du greffe, avec leur raison ; nul sur la demonstration.</summary>
    public RefusGestesVue? Refus { get; init; }
    /// <summary>Une etape : son rang dans la liste ; -1 sinon.</summary>
    public int Etape { get; init; } = -1;
    /// <summary>Une etape a plusieurs fiches (dirigeants, etablissements) : on peut lui en ajouter une.</summary>
    public bool Multiple { get; init; }
    /// <summary>Une edition : sa place dans le tableau du dossier, groupes compris ; -1 sinon.</summary>
    public int Ligne { get; init; } = -1;
}

public sealed partial class SessionPlanTravail
{
    /// <summary>Ce que l'agent a touche en dernier dans l'affaire ouverte : un noeud du classeur, une etape ou une edition.</summary>
    private sealed record ChoixDuDossier(NoeudGed? Noeud = null, string? Etape = null, int Ligne = -1, string Edition = "");

    private ChoixDuDossier? Choix;
    private bool RubanSurElement;

    /// <summary>Retient l'element touche. <paramref name="montrer"/> : le ruban passe sur lui ; faux, il garde l'onglet qu'il montrait.</summary>
    private void Retenir(ChoixDuDossier choix, bool montrer)
    {
        if (montrer) RubanSurElement = true;
        Choix = choix;
    }

    private void RetenirNoeud(NoeudGed n, bool montrer = true)
    {
        if (n.EstFiche) (Choix, RubanSurElement) = (null, false);
        else if (!ReferenceEquals(n, Arbre)) Retenir(new(Noeud: n), montrer);
    }

    private void RetenirEtape(int index)
    {
        if (index >= 0 && index < IndexControle) Retenir(new(Etape: Etapes[index].Code), true);
    }

    private void RetenirEdition(int ligne)
    {
        if (ligne >= 0 && ligne < Editions.Length && Editions[ligne] is { EstGroupe: false } e)
            Retenir(new(Ligne: ligne, Edition: NomDeLEdition(e)), true);
    }

    /// <summary>Le tableau relu (apres « Envoyer », ou par la base) peut avoir une autre edition a cette place.</summary>
    private static string NomDeLEdition(LigneEdition e) => e.NomDocument + "|" + e.Destinataire;

    /// <summary>Le noeud du classeur que l'agent a choisi, s'il y est encore.</summary>
    private NoeudGed? NoeudChoisi
        => Choix?.Noeud is { } n && ArbreVisible().Any(x => ReferenceEquals(x, n)) ? n : null;

    /// <summary>Le ruban de l'affaire ouverte. <paramref name="etapes"/> : la colonne des etapes est a l'ecran ; fermee, une etape n'a pas d'onglet.</summary>
    private RubanVue VueRuban(bool etapes)
    {
        var element = Choix is { } c ? VueElement(c, etapes) : null;
        return new(RubanSurElement && element is not null, element);
    }

    private ElementDossierVue? VueElement(ChoixDuDossier c, bool etapes)
    {
        if (c.Etape is { } code)
        {
            var i = Array.FindIndex(Etapes, e => e.Code == code);
            return !etapes || i < 0 ? null : new("etape", Etapes[i].Titre) { Etape = i, Multiple = Etapes[i].Multiple };
        }
        if (c.Ligne >= 0)
            return c.Ligne < Editions.Length && NomDeLEdition(Editions[c.Ligne]) == c.Edition
                ? new("edition", Editions[c.Ligne].Destinataire) { Ligne = c.Ligne } : null;
        if (NoeudChoisi is not { } n) return null;
        var dossier = !n.EstPiece;
        return new(dossier ? "rubrique" : "piece", Libelle(n))
        {
            Id = ArbreGedNoeud.Identifiant(n),
            Groupe = GroupesArbre().FirstOrDefault(g => ReferenceEquals(g.Key, n) || Range(g.Key, n)).Value,
            Pieces = dossier ? PiecesDe(n).Count : 0,
            ToutOuvert = dossier && NoeudsOuverts.Contains(n) && !SousDossiersReplies.Any(s => ReferenceEquals(s, n) || Range(n, s)),
            Editable = n.EstPiece && !HorsSaisie(n),
            Refus = RefusDuGreffe(n),
        };
    }

    /// <summary>Un bouton du ruban sur l'element choisi (geste « elementAgir »). Un element parti entre le clic et le geste : rien.</summary>
    private void AgirSurElement(string code)
    {
        if (Choix?.Etape is { } etape) { AgirSurEtape(code, EtapeDe(etape)); return; }
        if (NoeudChoisi is not { } n) return;
        switch (code)
        {
            case "imprimer": ImprimerNoeud(n); break;
            case "envoyer": EnvoyerNoeud(n); break;
            case "fenetre": OuvrirNoeudDansUneFenetre(n); break;
            case "sauvegarder": MontrerLaPiece(n); Sauvegarder(); break;
            case "editer": MontrerLaPiece(n); EditerPiece(); break;
            case "nouveau": MontrerDansLeClasseur(n); NouveauSous(n); break;
            case "deplier": MontrerDansLeClasseur(n); ToutDeplier(n); break;
            case "replier": ToutReplier(n); break;
            // Le nom se tape dans le classeur : replie, il s'ouvre d'abord.
            case "renommer": MontrerDansLeClasseur(n); DemarrerRenommage(n); break;
            case "dupliquer": MontrerDansLeClasseur(n); Dupliquer(n); break;
            default: throw new InvalidOperationException($"Geste inconnu sur un élément du dossier : {code}.");
        }
    }

    private void AgirSurEtape(string code, Etape etape)
    {
        var index = Array.IndexOf(Etapes, etape);
        switch (code)
        {
            case "champ": if (TousLesDefauts().FirstOrDefault(x => x.IndexEtape == index) is { } manque) AllerAuDefaut(manque); break;
            case "ajouter": AllerEtape(index); AjouterFiche(etape); break;
            default: throw new InvalidOperationException($"Geste inconnu sur une étape : {code}.");
        }
    }

    /// <summary>La piece choisie est celle de la colonne du document : « Sauvegarder » et « Éditer » agissent sur le document ouvert.</summary>
    private void MontrerLaPiece(NoeudGed piece)
    {
        if (!GuideVisible || !ReferenceEquals(ApercuNoeud, piece)) OuvrirDepuisHistorique(piece);
    }

    /// <summary>Le classeur est ouvert et les dossiers qui rangent ce noeud sont deplies.</summary>
    private void MontrerDansLeClasseur(NoeudGed n)
    {
        // Le filtre d'un classeur replie ne se voit pas : il cacherait l'element sans qu'on sache pourquoi.
        if (ArbreReplie) FiltreDeLArbre = string.Empty;
        ArbreReplie = false;
        foreach (var dossier in ArbreVisible().Where(x => !x.EstPiece && !x.EstFiche && Range(x, n)).ToList()) NoeudsOuverts.Add(dossier);
        RouvrirLesSousDossiersDe(n);
    }

    /// <summary>Les gestes du ruban (Agir, PlanTravailVue.cs).</summary>
    private void AgirRuban(string geste, JsonElement valeur)
    {
        // L'affaire a ete fermee entre le clic et son traitement : il n'y a plus rien ou agir.
        if (DossierOuvert is null) return;
        switch (geste)
        {
            case "rubanOnglet": RubanSurElement = Texte(valeur) == "element"; break;
            case "etapeChoisir": RetenirEtape(Entier(valeur)); break;
            case "editionChoisir": RetenirEdition(Entier(valeur)); break;
            case "elementAgir": AgirSurElement(Texte(valeur)); break;
        }
    }
}
