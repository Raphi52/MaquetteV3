using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace RigV3Desktop;

// ============================================================
// LA PALETTE DE RECHERCHE (Ctrl K, depuis n'importe quel ecran).
//
// /draft « Page Recherche » du 19/11/2026 (conv-2018) : sur le socle de la
// palette blanche « Empilee », deux familles d'elements retenues par
// l'utilisateur (tour 3, propositions 3 et 6) :
//   3 · MON TRAVAIL : le plus urgent d'abord, qui s'en occupe, delai legal
//       depasse, activite recente, filtre « A moi », m'attribuer ;
//   6 · PIECES : la recherche dans le TEXTE des pieces de l'arbre, les
//       fichiers hors du greffe, les annonces.
//
// Ce module est la RECHERCHE seule, sans etat d'ecran : la session du plan
// de travail (Pont/PlanTravailPalette.cs) lui passe ce qu'elle seule sait
// (le login, l'arbre ouvert, les dossiers valides au controle final) et en
// fait la vue. Sans serveur, les donnees sont celles du jeu de demonstration : la
// meme file de demandes que l'ecran Demandes, le meme courrier que l'Arrivee, les
// memes actes que les Actes numerises, le meme journal que la tuile Activite.
// Avec un serveur, rien du jeu : seules les affaires que la base a rendues (lot 46).
// ============================================================

/// <summary>
/// Une ligne de « Mon travail » : une demande, une affaire, un courrier ou un
/// acte numerise, avec ce qui dit son urgence.
/// </summary>
/// <param name="Nature">« dem » demande, « aff » affaire, « cou » courrier, « doc » acte numerise.</param>
/// <param name="Numero">Le numero affiche en tete de ligne.</param>
/// <param name="Cle">Le dossier qu'ouvre la ligne -- une demande de la base s'ouvre elle-meme : sa cle est son numero (lot 48) ; vide =
/// l'ecran <paramref name="Ecran"/>.</param>
/// <param name="Ton">Couleur de la pastille d'etat : « al » (alerte), « ok », ou vide.</param>
/// <param name="Filet">Statut du filet de gauche (classes rig-filet-v--*).</param>
/// <param name="Qui">L'agent qui s'en occupe (« C. BENIER ») ; vide = personne.</param>
/// <param name="Urgence">0 hors delai, 1 a traiter, 2 en attente, 3 termine : l'ordre de la liste.</param>
/// <param name="Delai">Ou en est le delai legal, pour une demande en cours ; null sinon.</param>
public sealed record LigneTravail(string Nature, string Numero, string Cle, string Ecran,
                                  string Titre, string Detail, string Etat, string Ton, string Filet,
                                  string Qui, DateTime Date, int Urgence, int Jours, string? Delai,
                                  string Siren, bool EnCours);

/// <summary>Une affaire du fonds interrogeable (le plan de travail tient la liste).</summary>
public sealed record AffairePalette(string Numero, string Objet, string Siren, string Type, string Statut);

/// <summary>Une demande de la base du greffe, telle que sa fiche la rend (TRA-001) : la palette la trouve par son numero tape (lot 48).</summary>
/// <param name="Dossier">Le n° du dossier affecte ; vide sans dossier.</param>
/// <param name="Traitement">Le libelle de son traitement (« DCA depot des comptes annuels »).</param>
/// <param name="Etat">Le code de son etat (DemandesRcs.Etats : « V » validee) ; <paramref name="EtatLibelle"/>, son libelle.</param>
public sealed record DemandePalette(string Numero, string Nom, string Dossier, string Traitement, string Etat, string EtatLibelle,
                                    DateTime? Creation);

/// <summary>Un passage trouve dans le TEXTE d'une piece de l'arbre.</summary>
/// <param name="Chemin">Les libelles depuis la racine (exclue) : il deplie l'arbre jusqu'a la piece.</param>
/// <param name="Avant">Le texte qui precede le premier passage trouve.</param>
/// <param name="Trouve">Le passage lui-meme, tel qu'il est ecrit dans la piece.</param>
/// <param name="Passages">Combien de fois la piece porte ce qui est tape.</param>
/// <param name="Texte">Le texte de la piece, ses pages separees par un saut de page (\f).</param>
/// <param name="Positions">Ou commence chaque passage dans <paramref name="Texte"/>, dans l'ordre.</param>
/// <param name="Longueurs">La longueur de chaque passage dans le texte : un retour a la ligne entre
/// deux mots compte pour un blanc, un passage peut donc etre plus long que ce qui est tape.</param>
/// <param name="PagesDesPassages">La page (a partir de 1) de chaque passage.</param>
public sealed record PassagePiece(string[] Chemin, NoeudGed Piece, string Avant, string Trouve,
                                  string Apres, int Passages, int[] Positions, int[] Longueurs,
                                  string Texte, int[] PagesDesPassages, int NbPages);

/// <summary>Un fichier consulte HORS du greffe. Aucun n'est branche dans la maquette.</summary>
/// <param name="Ecran">L'ecran de RIG qui, cote greffe, tient ce que la source concerne (le registre des beneficiaires que le
/// greffe tient, les demandes qu'il adresse au fichier des interdits) ; vide s'il n'y en a pas (FIBEN).</param>
public sealed record SourceExterne(string Code, string Nom, string Objet, string Ecran = "");

public static partial class RecherchePalette
{
    /// <summary>Les filtres de « Mon travail », dans l'ordre de la barre (Tab passe au suivant).</summary>
    public static readonly (string Code, string Libelle)[] Filtres =
    [
        ("tout", "Tout"), ("moi", "À moi"), ("horsDelai", "Hors délai"), ("semaine", "Cette semaine")
    ];

    /// <summary>Les fichiers hors du greffe que la palette propose pour une societe.</summary>
    public static readonly SourceExterne[] HorsGreffe =
    [
        new("FIBEN", "FIBEN", "cotation et incidents de paiement, Banque de France"),
        new("IDG", "Interdits de gérer", "fichier national des interdits de gérer", "PROC_FNIG"),
        new("RBE", "Bénéficiaires effectifs", "registre des bénéficiaires effectifs", "PROC_BE")
    ];

    /// <summary>Nombre de lignes de travail montrees ; le compte total reste donne.</summary>
    public const int MaxTravail = 8;

    // ---------------------------------------------------------------- mon travail

    /// <summary>
    /// Le travail qui porte ce qui est tape, LE PLUS URGENT D'ABORD : hors delai
    /// (le plus ancien en tete), a traiter, en attente, termine. Texte vide : le
    /// travail encore ouvert (demandes en cours, courrier a rattacher).
    /// </summary>
    /// <param name="estValide">Le controle final du plan de travail : une demande
    /// validee y est terminee, quel que soit l'etat qu'elle porte.</param>
    /// <param name="demonstration">Sans serveur (vrai) : la file de demandes, le courrier et les actes du jeu de demonstration
    /// s'ajoutent aux affaires. Avec un serveur (faux) : seules les affaires passees, celles que la base a rendues -- aucune ligne
    /// du jeu (TRA-008 CA05, lot 46 du plan-78e3a1ea).</param>
    /// <param name="demandesDeLaBase">Les demandes que la base a rendues pour le numero tape (lot 48) ; chacune ouvre elle-meme.</param>
    public static LigneTravail[] Travail(string texte, IEnumerable<AffairePalette> affaires,
                                         Func<string, bool> estValide, bool demonstration = true,
                                         IEnumerable<DemandePalette>? demandesDeLaBase = null)
    {
        var demandes = (demonstration ? JeuDemo.Demandes.Select(d => DeDemande(d, estValide(d.Dossier))) : [])
            .Concat(demandesDeLaBase?.Select(DeLaBase) ?? []).ToList();
        // Une affaire qui est aussi une demande de la file n'apparait qu'une
        // fois : la demande dit deja qui s'en occupe et ou en est le delai.
        var numerosDemandes = demandes.Select(l => l.Numero).ToHashSet(StringComparer.Ordinal);
        var toutes = demandes
            .Concat(affaires.Where(a => !numerosDemandes.Contains(a.Numero)).Select(DeAffaire))
            .Concat(demonstration ? JeuDemo.Arrivees.Select(DuCourrier) : [])
            .Concat(demonstration ? JeuDemo.Actes.Select(DeLActe) : []);

        var gardees = string.IsNullOrWhiteSpace(texte)
            ? toutes.Where(l => l.EnCours)
            : toutes.Where(l => Correspond(texte, l.Numero, l.Titre, l.Siren, l.Detail, l.Qui));

        return PlusUrgentDabord(gardees);
    }

    /// <summary>Hors delai (le plus ancien en tete), a traiter, en attente, termine.</summary>
    private static LigneTravail[] PlusUrgentDabord(IEnumerable<LigneTravail> lignes)
        => [.. lignes.OrderBy(l => l.Urgence)
                     .ThenByDescending(l => l.Jours)
                     .ThenBy(l => l.Numero, StringComparer.Ordinal)];

    /// <summary>L'urgence d'une ligne terminee (validee, numerisee, rattachee).</summary>
    public const int Termine = 3;

    /// <summary>
    /// Ce qui est EN COURS sur UNE affaire (colonne de suivi de la vue du dossier, plan « Vue
    /// du dossier = coeur des actions », lot 3, 20/11/2026) : les demandes, le courrier, les
    /// actes numerises et les commandes web dont la ligne ouvre CE numero
    /// (<see cref="LigneTravail.Cle"/>), sauf ce qui est termine -- le plus urgent d'abord,
    /// comme <see cref="Travail"/>. Les memes lignes que la palette : meme etat, meme delai,
    /// meme agent. L'affaire elle-meme n'en est pas une ligne : on est dessus.
    /// </summary>
    public static LigneTravail[] TravailDuDossier(string dossier, Func<string, bool> estValide)
    {
        if (dossier.Length == 0) return [];
        var lignes = JeuDemo.Demandes.Select(d => DeDemande(d, estValide(d.Dossier)))
            .Concat(JeuDemo.Arrivees.Select(DuCourrier))
            .Concat(JeuDemo.Actes.Select(DeLActe))
            .Concat(JeuDemo.CommandesWeb().Select(DeLaCommande));
        return PlusUrgentDabord(lignes.Where(l => l.Cle == dossier && l.Urgence < Termine));
    }

    /// <summary>« M'attribuer » : une demande encore en cours qui n'est pas deja a ce login
    /// (sa signature). La palette et la colonne de suivi lisent cette regle-ci.</summary>
    public static bool Attribuable(LigneTravail l, string moi)
        => l.Nature == "dem" && l.EnCours && l.Qui != moi;

    /// <summary>
    /// « SUR CE DOSSIER » (plan « Vue du dossier = coeur des actions », lot 5, 20/11/2026) :
    /// les actions de la barre de l'affaire ouverte que la palette propose en tete, pour ce
    /// qui est tape. Rien de tape : toutes, dans l'ordre du catalogue. Sinon, chaque mot doit
    /// se retrouver dans le libelle ou dans le verbe (« fac » trouve « Factures » et, par son
    /// verbe Facturer, « Encaissements ») ; une seule lettre suffit, comme la touche. Le
    /// libelle passe avant le verbe : d'abord un mot du libelle qui COMMENCE par ce qui est
    /// tape, puis un libelle qui le contient, puis le verbe seul ; a egalite, l'ordre du
    /// catalogue.
    /// </summary>
    public static ActionDossier[] Actions(string texte, IEnumerable<ActionDossier> actions)
    {
        var mots = Mots(texte);
        if (mots.Count == 0) return [.. actions];
        int? Rang(ActionDossier a)
        {
            var libelle = Plier(a.Libelle);
            var verbe = Plier(a.Verbe);
            if (!mots.All(m => libelle.Contains(m, StringComparison.Ordinal) || verbe.Contains(m, StringComparison.Ordinal)))
                return null;
            if (Regex.Split(a.Libelle, @"[^\p{L}\p{N}]+").Select(Plier).Any(w => w.StartsWith(mots[0], StringComparison.Ordinal)))
                return 0;
            return mots.All(m => libelle.Contains(m, StringComparison.Ordinal)) ? 1 : 2;
        }
        // OrderBy est stable : a rang egal, l'ordre du catalogue (celui de la barre).
        return [.. actions.Select(a => (Action: a, Rang: Rang(a)))
                          .Where(x => x.Rang is not null)
                          .OrderBy(x => x.Rang)
                          .Select(x => x.Action)];
    }

    /// <summary>Les lignes que garde un filtre de « Mon travail ».</summary>
    public static IEnumerable<LigneTravail> Filtrer(IEnumerable<LigneTravail> lignes, string filtre, string moi)
        => filtre switch
        {
            "moi" => lignes.Where(l => l.Qui == moi),
            "horsDelai" => lignes.Where(l => l.Urgence == 0),
            "semaine" => lignes.Where(l => l.Jours is >= 0 and < 7),
            _ => lignes
        };

    private static LigneTravail DeDemande(DemandeRcs d, bool valide)
    {
        var jours = JeuDemo.JoursDepuis(d);
        var detail = $"Demande du {d.Creation} · {d.Client}".TrimEnd(' ', '·');
        if (valide)
            return new("dem", d.Numero, d.Dossier, "PROC_DEMANDE", d.Nom, detail, "Validée", "ok", "ok",
                       d.Utilisateur, d.Creation2, 3, jours, null, d.Siren, false);
        if (!d.EnCours)
            return new("dem", d.Numero, d.Dossier, "PROC_DEMANDE", d.Nom, detail, d.Etat,
                       d.Etat == "Validée" ? "ok" : "", d.Statut, d.Utilisateur, d.Creation2, 3, jours, null,
                       d.Siren, false);

        var reste = JeuDemo.DelaiLegalJours - jours;
        return reste < 0
            ? new("dem", d.Numero, d.Dossier, "PROC_DEMANDE", d.Nom, detail, $"J+{jours}", "al", "alerte",
                  d.Utilisateur, d.Creation2, 0, jours,
                  $"Délai légal de {JeuDemo.DelaiLegalJours} jours dépassé de {Jours(-reste)}", d.Siren, true)
            : new("dem", d.Numero, d.Dossier, "PROC_DEMANDE", d.Nom, detail, d.Etat, "", "action",
                  d.Utilisateur, d.Creation2, 1, jours,
                  reste == 0 ? "Dernier jour du délai légal" : $"Reste {Jours(reste)} sur le délai légal",
                  d.Siren, true);
    }

    /// <summary>Une demande de la base (lot 48) : elle s'ouvre elle-meme dans l'ecran Demandes (sa cle est son numero) ; terminee si elle est
    /// validee, a traiter sinon. Ni agent ni delai : sa fiche ne dit pas qui la traite au sens de « A moi », ni son delai legal.</summary>
    private static LigneTravail DeLaBase(DemandePalette d)
    {
        var validee = d.Etat == "V";
        var jours = d.Creation is { } creee ? (int)(DateTime.Today - creee.Date).TotalDays : -1;
        string[] morceaux =
        [
            d.Creation is { } le ? "Demande du " + le.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture) : "Demande",
            d.Traitement, d.Dossier.Length > 0 ? "Dossier " + d.Dossier : "",
        ];
        return new("dem", d.Numero, d.Numero, "PROC_DEMANDE", d.Nom, string.Join(" · ", morceaux.Where(m => m.Length > 0)), d.EtatLibelle,
                   validee ? "ok" : "", validee ? "ok" : "action", "", d.Creation ?? DateTime.Today, validee ? Termine : 1, jours, null, "",
                   !validee);
    }

    private static LigneTravail DeAffaire(AffairePalette a)
    {
        var urgence = a.Statut is "alerte" or "action" ? 1 : 2;
        return new("aff", a.Numero, a.Numero, "", a.Objet, a.Siren.Length > 0 ? $"Affaire {a.Type} · SIREN {a.Siren}" : $"Affaire {a.Type}",
                   // La pastille dit le TYPE de l'affaire ; le filet, lui, porte l'alerte.
                   a.Type, "", a.Statut, "", JeuDemo.Aujourdhui, urgence, -1, null,
                   a.Siren, false);
    }

    private static LigneTravail DuCourrier(Arrivee a)
    {
        var jours = (int)(JeuDemo.Aujourdhui.Date - a.Instant.Date).TotalDays;
        var titre = $"{a.TypeDemande} - {a.Nom}";
        var detail = $"Courrier · {a.ModeLisible} · {a.Horodatage}";
        if (a.NumDemande.Length == 0)
            return new("cou", a.Numero, "", "PROC_ARRIVEE", titre, detail, "À rattacher", "", "action",
                       a.Utilisateur, a.Instant, 1, jours, null, "", true);
        return !a.Numerise
            ? new("cou", a.Numero, a.NumDemande, "PROC_ARRIVEE", titre, detail, "À numériser", "", "attente",
                  a.Utilisateur, a.Instant, 2, jours, null, "", false)
            : new("cou", a.Numero, a.NumDemande, "PROC_ARRIVEE", titre, detail, $"Rattaché à {a.NumDemande}", "ok", "ok",
                  a.Utilisateur, a.Instant, 3, jours, null, "", false);
    }

    private static LigneTravail DeLActe(ActeNum a)
    {
        var jours = (int)(JeuDemo.Aujourdhui.Date - a.DateDepot.Date).TotalDays;
        var titre = $"{a.Description} - {a.Denomination}";
        var detail = $"{a.CategorieLisible} · déposé le {a.Depose}" + (a.Confidentiel ? " · confidentiel" : "");
        if (!a.Numerisable)
            return new("doc", a.Depot, a.Dossier, "PROC_ACTES_NUM", titre, detail, "Papier", "", "neutre",
                       "", a.DateDepot, 3, jours, null, "", false);
        if (a.Anomalie.Length > 0 && a.Demat)
            return new("doc", a.Depot, a.Dossier, "PROC_ACTES_NUM", titre, detail, a.Anomalie, "al", "alerte",
                       "", a.DateDepot, 1, jours, null, "", false);
        return a.Demat
            ? new("doc", a.Depot, a.Dossier, "PROC_ACTES_NUM", titre, detail, "Numérisé", "ok", "ok",
                  "", a.DateDepot, 3, jours, null, "", false)
            : new("doc", a.Depot, a.Dossier, "PROC_ACTES_NUM", titre, detail, "À numériser", "", "attente",
                  "", a.DateDepot, 2, jours, null, "", false);
    }

    /// <summary>
    /// Une commande web (« cmd ») : elle porte un SIREN, pas de numero d'affaire. Elle va a
    /// l'affaire que le fonds des requisitions range sous ce SIREN (le n° de gestion,
    /// JeuDemo.EntreprisesRequi) ; sans dossier connu, sa ligne n'ouvre rien.
    /// </summary>
    private static LigneTravail DeLaCommande(CommandeWeb c)
    {
        var siren = Plier(c.Siren);
        var dossier = siren.Length == 0 ? ""
            : JeuDemo.EntreprisesRequi.FirstOrDefault(e => !e.NonInscrit && e.Gestion.Length > 0 && Plier(e.Siren) == siren)
                  ?.Gestion ?? "";
        var jours = (int)(JeuDemo.Aujourdhui.Date - c.Recue.Date).TotalDays;
        var titre = $"{c.Famille} - {c.Societe}";
        var detail = $"Commande web · {c.Origine} · {c.Demandeur} · {c.Recue:dd/MM/yyyy HH:mm}";
        return c.Etat == "Traitée"
            ? new("cmd", c.Numero, dossier, "PROC_COMMANDES_WEB", titre, detail, "Traitée", "ok", "ok",
                  "", c.Recue, Termine, jours, null, c.Siren, false)
            : new("cmd", c.Numero, dossier, "PROC_COMMANDES_WEB", titre, detail, c.Etat, "", "action",
                  "", c.Recue, 1, jours, null, c.Siren, true);
    }

    private static string Jours(int n) => n == 1 ? "1 jour" : $"{n} jours";

    /// <summary>
    /// Ce qui s'est passe sur un dossier, du plus recent au plus ancien. Le
    /// journal des AUTRES n'est montre qu'au compte qui valide (meme regle que
    /// la tuile Activite, <see cref="JournalActions.VisiblePour"/>) : un
    /// redacteur ne voit que ses propres gestes.
    /// </summary>
    public static ActionAgent[] Activite(string dossier, CompteRig compte, int combien = 3)
    {
        if (dossier.Length == 0) return [];
        var mot = new Regex($@"(?<![\w-]){Regex.Escape(dossier)}(?![\w-])");
        var source = JournalActions.VisiblePour(compte) ? JournalActions.Toutes : JournalActions.De(compte.Login);
        return [.. source.Where(a => mot.IsMatch(a.Objet)).Take(combien)];
    }

    // ---------------------------------------------------------------- pieces

    /// <summary>
    /// Les pieces de l'arbre dont le TEXTE porte ce qui est tape (accents et
    /// casse ignores), avec le premier passage et le nombre de passages. Trois
    /// caracteres au moins : en dessous, presque toutes les pieces repondraient.
    /// La phrase tapee telle quelle passe d'abord ; puis, recherche assouplie
    /// (09/12/2026), les pieces qui portent chacun des mots tapes, dans n'importe
    /// quel ordre et a n'importe quel endroit (« dupont soussigne » trouve « Je
    /// soussigne DUPONT ») : chaque mot y est alors un passage.
    /// </summary>
    /// <param name="enfants">Les enfants VISIBLES d'un noeud pour ce login (domaines,
    /// pieces masquees) : une piece qu'on ne peut pas ouvrir ne se cherche pas.</param>
    /// <param name="pagesDe">Le texte d'une piece, page par page (Metier/TextePieces.cs) : celui
    /// de l'arbre pour une piece de demonstration, celui tire du PDF pour un vrai document.</param>
    public static PassagePiece[] Passages(NoeudGed racine, Func<NoeudGed, IEnumerable<NoeudGed>> enfants,
                                          Func<NoeudGed, string[]> pagesDe, string texte, int max = 6)
    {
        var cherche = Regex.Replace(texte.Trim(), @"\s+", " ");
        if (Plier(cherche).Length < 3) return [];
        var phrase = PlierAPlat(cherche);
        // Les mots seuls : deux caracteres au moins, comme le surlignage de la palette.
        string[] mots = [.. phrase.Split(' ', StringSplitOptions.RemoveEmptyEntries).Where(m => m.Length >= 2).Distinct()];

        var exactes = new List<PassagePiece>();
        var parMots = new List<PassagePiece>();
        void Descendre(NoeudGed noeud, string[] chemin)
        {
            foreach (var e in enfants(noeud))
            {
                if (exactes.Count >= max) return;
                string[] ici = [.. chemin, e.Libelle];
                if (e.EstPiece && pagesDe(e) is { Length: > 0 } pages
                    && string.Join('\f', pages) is var tout && Passage(tout, phrase, mots) is { } p)
                    (p.Exacte ? exactes : parMots).Add(new PassagePiece(ici, e, p.Avant, p.Trouve, p.Apres, p.Positions.Length,
                                                 p.Positions, p.Longueurs, tout,
                                                 [.. p.Positions.Select(i => 1 + tout.AsSpan(0, i).Count('\f'))],
                                                 pages.Length));
                Descendre(e, ici);
            }
        }
        Descendre(racine, []);
        return [.. exactes.Concat(parMots).Take(max)];
    }

    private static (string Avant, string Trouve, string Apres, int[] Positions, int[] Longueurs, bool Exacte)? Passage(
        string texte, string phrase, string[] mots)
    {
        // Le texte plie (sans accents ni casse) et ses blancs successifs reduits a UN : le texte
        // d'un PDF coupe ses lignes n'importe ou, « Guichet unique » doit trouver « Guichet\nUnique ».
        // origine[k] : ou se trouve, dans le texte, le k-ieme caractere du pli.
        var sb = new StringBuilder(texte.Length);
        var origine = new List<int>(texte.Length);
        for (var k = 0; k < texte.Length; k++)
        {
            if (char.IsWhiteSpace(texte[k]))
            {
                if (sb.Length > 0 && sb[^1] == ' ') continue;
                sb.Append(' ');
            }
            else sb.Append(char.ToUpperInvariant(texte[k].ToString().Normalize(NormalizationForm.FormD)[0]));
            origine.Add(k);
        }
        var plie = sb.ToString();

        // Chaque passage d'un texte cherche : (debut, longueur) dans le texte d'origine.
        List<(int Debut, int Longueur)> Occurrences(string cherchePlie)
        {
            var trouves = new List<(int, int)>();
            for (var j = plie.IndexOf(cherchePlie, StringComparison.Ordinal); j >= 0;
                 j = plie.IndexOf(cherchePlie, j + cherchePlie.Length, StringComparison.Ordinal))
                trouves.Add((origine[j], origine[j + cherchePlie.Length - 1] + 1 - origine[j]));
            return trouves;
        }

        var passages = Occurrences(phrase);
        var exacte = passages.Count > 0;
        if (!exacte && mots.Length > 1)
        {
            var parMot = mots.Select(Occurrences).ToList();
            if (parMot.All(o => o.Count > 0))
            {
                // Dans l'ordre du texte ; un passage inclus dans le precedent (« DUP » dans
                // « DUPONT ») n'en est pas un second.
                foreach (var o in parMot.SelectMany(o => o).OrderBy(o => o.Debut).ThenByDescending(o => o.Longueur))
                    if (passages.Count == 0 || o.Debut >= passages[^1].Debut + passages[^1].Longueur) passages.Add(o);
            }
        }
        if (passages.Count == 0) return null;
        var (i, longueur) = passages[0];

        var debut = Math.Max(0, i - 48);
        var fin = Math.Min(texte.Length, i + longueur + 72);
        // Couper sur un blanc, pas au milieu d'un mot.
        if (debut > 0 && texte.IndexOf(' ', debut, i - debut) is var b and >= 0) debut = b + 1;
        if (fin < texte.Length && texte.LastIndexOf(' ', fin - 1, fin - (i + longueur)) is var e and >= 0) fin = e;

        return ((debut > 0 ? "…" : "") + Lisible(texte[debut..i]),
                Lisible(texte.Substring(i, longueur)),
                Lisible(texte[(i + longueur)..fin]) + (fin < texte.Length ? "…" : ""),
                [.. passages.Select(o => o.Debut)], [.. passages.Select(o => o.Longueur)], exacte);
    }

    /// <summary>Sans accents, sans casse, MEME LONGUEUR que le texte : une position
    /// trouvee dans le pli est la position dans le texte d'origine.</summary>
    private static string PlierAPlat(string texte)
    {
        var sb = new StringBuilder(texte.Length);
        foreach (var c in texte)
        {
            var base_ = c.ToString().Normalize(NormalizationForm.FormD)[0];
            sb.Append(char.IsWhiteSpace(c) ? ' ' : char.ToUpperInvariant(base_));
        }
        return sb.ToString();
    }

    /// <summary>Une piece s'ecrit sur plusieurs lignes ; l'extrait, sur une seule.</summary>
    private static string Lisible(string morceau) => Regex.Replace(morceau, @"[ \t]*[\n\f][\s]*", " · ");

    /// <summary>Le libelle d'un dossier, en mots (« Depots d'actes > Depot n 2024/0141 »).</summary>
    public static string Lieu(string[] chemin)
        => string.Join(" > ", chemin[..^1].Skip(chemin.Length > 2 ? 1 : 0));

    /// <summary>Une annonce, dans les pieces : son libelle le dit.</summary>
    public static bool EstAnnonce(NoeudGed piece)
        => piece.Libelle.Contains("BODACC", StringComparison.OrdinalIgnoreCase);

    /// <summary>« mercredi 9 septembre », pour le bilan du jour.</summary>
    public static string JourLisible(DateTime d)
        => d.ToString("dddd d MMMM", CultureInfo.GetCultureInfo("fr-FR"));
}
