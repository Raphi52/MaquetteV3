using System.Text.Json;

namespace RigV3Desktop.Pont;

// ============================================================
// UNE SAISIE COMMENCEE NE SE PERD PAS (22/12/2026, conv-3074) : la part du C#.
//
// La page garde ce qu'elle tient (web/src/brouillons.tsx, web/src/saisies.ts). Ce que l'agent commence dans la vue
// d'une affaire et dont l'etat vit ICI est garde d'ici, au meme endroit (Pont/SaisiesServeur.cs, une ligne par agent,
// ecran et contexte), et revient de meme apres une fermeture (plan-faba250a, lot 8) :
//   - la FICHE D'INFORMATIONS (Pont/FicheInformationsDossier.cs), par affaire et par branche ;
//   - la fenetre « Écrire » d'un courrier (Pont/PlanTravailActions.cs), par affaire et par modele ;
//   - « Envoyer par mail », par affaire et par piece ou dossier vise ;
//   - une TACHE (web/src/plan/Tache.tsx), par affaire et par recette. Ses valeurs s'ecrivent aussitot dans accueil.json,
//     qui reste sur CE serveur RDS : la saisie gardee les porte sur un autre ;
//   - les EDITIONS EN ATTENTE changees et pas encore envoyees (Pont/PlanTravailEditions.cs), par affaire (lot 12).
// Le depot fait foi : une fiche quittee se ferme, et se rouvre depuis lui, dans cette fenetre comme dans une autre.
// « Nouveau » n'a rien a garder : un clic sur une nature cree l'element aussitot, il n'y a aucun champ.
//
// Reste LE REFUS DE SORTIR UN ONGLET. Une fenetre neuve ne retrouve a coup sur que ce qui est garde EN ENTIER. Un fichier
// joint, un mot de passe, l'ecran que personne n'a converti ne le sont pas : la page les annonce (« saisiesEnCours »,
// SaisieDeLEcran.entiere), leur onglet ne sort pas, et la fenetre qui en porte un se cache au lieu de se fermer. Une
// affaire n'en fait plus partie.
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

    /// <summary>Vrai quand quelque chose, dans cette fenetre, ne reviendrait pas si elle se fermait (FenetreVue).</summary>
    public bool PorteUneSaisie => SaisiesEnCours.Count > 0;

    // ---- La fiche d'informations : la session que Components/FicheInformationsDossier.razor ouvrait ----
    private string? SessionFiche;
    private (string Numero, string Branche)? FicheOuverte;
    private int VersionFiche;

    private FicheColonneVue VueSessionFiche(string branche, ParametresFiche parametres)
    {
        parametres = parametres with { ContexteSaisie = $"{parametres.Numero}|{branche}" };
        // Trois branches du .razor = trois composants : changer de branche -- ou d'affaire -- quitte une fiche pour une autre.
        var fiche = (parametres.Numero, branche);
        if (SessionFiche is not null && FicheOuverte != fiche) QuitterSessionFiche();
        if (SessionFiche is null)
        {
            FicheOuverte = fiche;
            SessionFiche = FicheInformationsDossier.Ouvrir(parametres);
            VersionFiche = 0;
        }
        else if (FicheInformationsDossier.Parametrer(SessionFiche, parametres))
            VersionFiche++;
        return new FicheColonneVue(branche, SessionFiche, VersionFiche);
    }

    /// <summary>La fiche n'est plus montree : fermee. Ce qui y est commence est deja depose, elle le reprendra.</summary>
    private void QuitterSessionFiche()
    {
        if (SessionFiche is { } session) FicheInformationsDossier.Fermer(session);
        SessionFiche = null;
        FicheOuverte = null;
        VersionFiche = 0;
    }

    // ---- « Envoyer par mail » : le destinataire et le message choisi ----
    /// <summary>Ce qui est garde d'un mail. Le message est nomme par son titre : son rang peut changer d'une version a l'autre.</summary>
    private sealed record MailGarde(string Destinataire, string Message);

    /// <summary>L'affaire et ce que le mail emporte, sans nombre de pieces : un de plus dans le dossier ne perd pas la saisie.</summary>
    private string ContexteMail = "";
    private string? RepriseMail;

    private void ReprendreMail(string contexte)
    {
        ContexteMail = contexte;
        (MailDestinataire, MailMessageIndex, RepriseMail) = ("", 0, null);
        if (SaisieTenue.Reprendre<MailGarde>(SaisieTenue.Mail, contexte) is not var (gardee, le)) return;
        if (gardee is null) { RepriseMail = SaisieTenue.Illisible(le); return; }
        MailDestinataire = gardee.Destinataire;
        MailMessageIndex = Math.Max(0, Array.FindIndex(MailMessagesDemo, m => m.Titre == gardee.Message));
        RepriseMail = $"Votre saisie {SaisieTenue.Du(le)} est revenue, rien n’est parti. Les pièces ne sont pas gardées avec elle : celles d’aujourd’hui partiront.";
    }

    private void GarderMail()
        => SaisieTenue.Garder(SaisieTenue.Mail, ContexteMail,
            MailDestinataire.Length > 0 || MailMessageIndex > 0 ? new MailGarde(MailDestinataire, MailMessagesDemo[MailMessageIndex].Titre) : null);

    private void OublierMail()
    {
        SaisieTenue.Garder<MailGarde>(SaisieTenue.Mail, ContexteMail, null);
        ReprendreMail(ContexteMail);
    }

    // ---- Une tache : les valeurs ecrites pour elle, ses lignes, les effets coches a la main ----
    private sealed record ValeurDeTache(string Avant, string Apres);
    private sealed record TacheGardee(Dictionary<string, ValeurDeTache> Valeurs, int Lignes, int Ligne, string[] Effets);

    private string? RepriseTache;

    private static string ContexteTache(string numero, RecetteTache recette) => $"{numero}|{recette.Code}";
    private static bool DuFlux(ModificationChamp m) => m.Auteur == SimulationEdi.Message.Fichier;

    /// <summary>La trace des champs de la tache, champ par champ et ligne par ligne, du plus ancien au plus recent.</summary>
    private IEnumerable<(ChampRecette Champ, string Cle, ModificationChamp[] Trace)> TraceDeLaTache(RecetteTache recette, string numero, int lignes)
    {
        var trace = Etat.Modifications.GetValueOrDefault(numero) ?? [];
        return from champ in recette.Champs
               from ligne in Enumerable.Range(1, champ.Repetable ? lignes : 1)
               let cle = RecetteTache.Cle(champ, ligne)
               select (champ, cle, trace.Where(m => m.Colonne == cle).ToArray());
    }

    /// <summary>Depose ce que l'AGENT a fait dans la tache ouverte ; ce que le flux EDI y a pose n'est pas sa saisie.</summary>
    private void GarderTache()
    {
        if (RecetteActive is not { } recette || DossierOuvert is not { Numero: var numero }) return;
        var lignes = Etat.NbLignesTache(recette.Code, numero);
        var valeurs = TraceDeLaTache(recette, numero, lignes)
            .Where(x => x.Trace.Length > 0 && !DuFlux(x.Trace[^1]))
            .Select(x => (x.Cle, Valeur: new ValeurDeTache(x.Trace.First(m => !DuFlux(m)).Avant, x.Trace[^1].Apres)))
            .Where(x => x.Valeur.Avant != x.Valeur.Apres).ToDictionary(x => x.Cle, x => x.Valeur);
        string[] effets = [.. recette.Effets.Select(e => e.Canal).Where(c => Etat.EffetTraite(recette.Code, numero, c))];
        SaisieTenue.Garder(SaisieTenue.Tache, ContexteTache(numero, recette),
            valeurs.Count > 0 || effets.Length > 0 || lignes > 1 ? new TacheGardee(valeurs, lignes, LigneCourante, effets) : null);
    }

    /// <summary>La tache s'ouvre : ce que l'agent y avait commence, ici ou sur un autre serveur, est la. Une valeur ecrite ici APRES l'emporte.</summary>
    private void ReprendreTache(RecetteTache recette, string numero)
    {
        RepriseTache = null;
        var contexte = ContexteTache(numero, recette);
        if (Etat.TacheFaite(recette.Code, numero)) { SaisieTenue.Garder<TacheGardee>(SaisieTenue.Tache, contexte, null); return; }
        if (SaisieTenue.Reprendre<TacheGardee>(SaisieTenue.Tache, contexte) is not var (gardee, le)) return;
        if (gardee is null) { RepriseTache = SaisieTenue.Illisible(le); return; }
        PoserLignesTache(recette, numero, gardee.Lignes);
        foreach (var (champ, cle, trace) in TraceDeLaTache(recette, numero, gardee.Lignes))
            if (gardee.Valeurs.TryGetValue(cle, out var valeur) && (trace.LastOrDefault() is not { } derniere || DuFlux(derniere) || derniere.Quand < le))
                EcrireValeurDeTache(numero, champ, cle, valeur.Apres);
        foreach (var canal in recette.Effets.Select(e => e.Canal))
            if (Etat.EffetTraite(recette.Code, numero, canal) != gardee.Effets.Contains(canal)) Etat.BasculerEffet(recette.Code, numero, canal);
        LigneCourante = Math.Clamp(gardee.Ligne, 1, Etat.NbLignesTache(recette.Code, numero));
        RepriseTache = $"Votre saisie {SaisieTenue.Du(le)} est revenue, la tâche n’est pas terminée.";
    }

    /// <summary>« Repartir à vide » : ce que l'agent avait commence se defait ; la trace garde les deux ecritures.</summary>
    private void OublierTache()
    {
        if (RecetteActive is not { } recette || DossierOuvert is not { Numero: var numero }) return;
        var contexte = ContexteTache(numero, recette);
        if (SaisieTenue.Reprendre<TacheGardee>(SaisieTenue.Tache, contexte)?.Etat is { } gardee)
        {
            foreach (var (champ, cle, _) in TraceDeLaTache(recette, numero, gardee.Lignes))
                if (gardee.Valeurs.TryGetValue(cle, out var valeur)) EcrireValeurDeTache(numero, champ, cle, valeur.Avant);
            foreach (var canal in gardee.Effets)
                if (Etat.EffetTraite(recette.Code, numero, canal)) Etat.BasculerEffet(recette.Code, numero, canal);
            PoserLignesTache(recette, numero, 1);
        }
        SaisieTenue.Garder<TacheGardee>(SaisieTenue.Tache, contexte, null);
        LigneCourante = 1;
        RepriseTache = null;
        QuitterSessionFiche();   // elle retient ce qui y a ete tape
    }

    private void PoserLignesTache(RecetteTache recette, string numero, int lignes)
    {
        if (!recette.ARepetition) return;
        while (Etat.NbLignesTache(recette.Code, numero) < lignes) Etat.AjouterLigneTache(recette.Code, numero);
        while (Etat.NbLignesTache(recette.Code, numero) > Math.Max(1, lignes)) Etat.RetirerLigneTache(recette.Code, numero);
    }

    private void EcrireValeurDeTache(string numero, ChampRecette champ, string cle, string valeur)
        => Etat.NoterModification(numero, new ModificationChamp(DateTime.Now, Environment.UserName, "Saisie reprise", champ.Libelle, cle,
                                                                Etat.DerniereValeur(numero, cle) ?? "", valeur));
}
