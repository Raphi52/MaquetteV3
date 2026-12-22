using System.Text.Json;

namespace RigV3Desktop.Pont;

// ============================================================
// UNE SAISIE COMMENCEE NE SE PERD PAS (22/12/2026, conv-3074) : la part du C#.
//
// La page garde l'ecran dont la saisie n'est pas finie (web/src/brouillons.tsx,
// web/src/plan/ecransGardes.ts). Restent deux choses qu'elle ne peut pas faire :
//   - LA FICHE D'INFORMATIONS D'UNE AFFAIRE : son etat vit dans une session d'ici
//     (Pont/FicheInformationsDossier.cs), fermee des que l'affaire n'etait plus
//     montree. Une demande de modification commencee la garde de cote, et l'affaire
//     la retrouve. Chaque affaire a la sienne : la meme session passait de l'une a
//     l'autre, la modification de la premiere avec ;
//   - LES FENETRES : un onglet sorti a SA page, neuve. La saisie d'un ecran converti
//     l'y suit (Pont/SaisiesServeur.cs fait foi entre les pages). Celle d'un ecran qui
//     ne sait pas encore la rendre n'y passerait pas : on ne sort donc pas son onglet,
//     et la fenetre qui en porte une se cache au lieu de se fermer : son onglet
//     reste sorti dans la barre, un clic dessus la ramene telle quelle.
// ============================================================
public sealed partial class SessionPlanTravail
{
    /// <summary>Les onglets de cette fenetre dont la saisie n'est pas finie et ne sait pas passer dans une autre page, tels que la page les annonce (geste « saisiesEnCours »).</summary>
    private HashSet<string> SaisiesEnCours = new(StringComparer.Ordinal);

    /// <summary>Pourquoi un onglet n'a pas ete sorti ou ferme ; efface au geste suivant.</summary>
    private string? AvisOnglets;
    /// <summary>L'onglet que l'avis retient, jusqu'au clic que le navigateur emet en le relachant.</summary>
    private string? OngletRetenu;

    private void RetenirOnglet(string code, string avis) => (OngletRetenu, AvisOnglets) = (code, avis);

    /// <summary>L'avis tient jusqu'au geste suivant de l'agent. La fin du glisser qui l'a leve n'en est pas un, ni le clic qui la suit :
    /// le pointeur etait capture par l'onglet, le navigateur le compte comme un clic dessus (vu sur le bureau cache, 22/12/2026).</summary>
    private void OublierAvisOnglets(string geste, JsonElement valeur)
    {
        if (geste is "saisiesEnCours" or "ongletGlisse" or "ongletFin") return;
        var relache = geste == "ongletActiver" && Texte(valeur) == OngletRetenu;
        OngletRetenu = null;
        if (!relache) AvisOnglets = null;
    }

    /// <summary>Vrai quand quelque chose est commence dans cette fenetre : la fermer le perdrait (FenetreVue).</summary>
    public bool PorteUneSaisie
        => SaisiesEnCours.Count > 0 || FichesDeCote.Count > 0 || (SessionFiche is { } s && FicheInformationsDossier.EnSaisie(s));

    /// <summary>L'onglet <paramref name="code"/> porte-t-il une saisie en cours, dans cette fenetre ?</summary>
    private bool EnSaisie(string code)
    {
        if (SaisiesEnCours.Contains(code)) return true;
        if (NumeroDOngletAffaire(code) is not { } numero) return false;
        return FichesDeCote.Keys.Any(f => f.Numero == numero)
            || (FicheOuverte?.Numero == numero && SessionFiche is { } s && FicheInformationsDossier.EnSaisie(s));
    }

    // ---- La fiche d'informations : la session que Components/FicheInformationsDossier.razor ouvrait ----
    private string? SessionFiche;
    private (string Numero, string Branche)? FicheOuverte;
    private int VersionFiche;

    /// <summary>Les fiches quittees avec une modification en cours, par affaire et par branche.</summary>
    private readonly Dictionary<(string Numero, string Branche), (string Session, int Version)> FichesDeCote = [];

    private FicheColonneVue VueSessionFiche(string branche, ParametresFiche parametres)
    {
        // Trois branches du .razor = trois composants : changer de branche -- ou d'affaire -- quitte une fiche pour une autre.
        var fiche = (parametres.Numero, branche);
        if (SessionFiche is not null && FicheOuverte != fiche) QuitterSessionFiche();
        if (SessionFiche is null)
        {
            FicheOuverte = fiche;
            if (FichesDeCote.Remove(fiche, out var gardee) && FicheInformationsDossier.EnSaisie(gardee.Session))
            {
                (SessionFiche, VersionFiche) = gardee;
                if (FicheInformationsDossier.Parametrer(SessionFiche, parametres)) VersionFiche++;
            }
            else
            {
                SessionFiche = FicheInformationsDossier.Ouvrir(parametres);
                VersionFiche = 0;
            }
        }
        else if (FicheInformationsDossier.Parametrer(SessionFiche, parametres))
            VersionFiche++;
        return new FicheColonneVue(branche, SessionFiche, VersionFiche);
    }

    /// <summary>La fiche n'est plus montree : fermee, ou mise de cote si une modification y est commencee.</summary>
    private void QuitterSessionFiche()
    {
        if (SessionFiche is { } session && FicheOuverte is { } fiche)
        {
            if (FicheInformationsDossier.EnSaisie(session)) FichesDeCote[fiche] = (session, VersionFiche);
            else FicheInformationsDossier.Fermer(session);
        }
        SessionFiche = null;
        FicheOuverte = null;
        VersionFiche = 0;
    }

    /// <summary>La page se ferme : toutes ses fiches avec elle.</summary>
    private void FermerSessionsFiche()
    {
        if (SessionFiche is { } session) FicheInformationsDossier.Fermer(session);
        SessionFiche = null;
        foreach (var (gardee, _) in FichesDeCote.Values) FicheInformationsDossier.Fermer(gardee);
        FichesDeCote.Clear();
    }
}
