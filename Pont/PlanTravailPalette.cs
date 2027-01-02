using System.Net.Http;
using System.Text.Json;
using System.Text.RegularExpressions;
using RigV3.Contrats.EcransGeneres;
using RigV3.Contrats.Socle;

namespace RigV3Desktop.Pont;

// ============================================================
// LA PALETTE Ctrl K dans le plan de travail (web/src/composants/Palette.tsx).
//
// La recherche vit dans Metier/RecherchePalette.cs ; ce fichier tient ce que
// seule la session sait : la palette ouverte, le texte tape, le filtre, le
// login de l'accueil, l'affaire ouverte et son arbre, les dossiers valides
// au controle final, et les ouvertures (OuvrirParNumero, OuvrirElementTrouve).
// Les gestes arrivent par Agir (PlanTravailVue.cs), nommes « palette… ».
// ============================================================

/// <summary>La palette ouverte, telle que la page la dessine.</summary>
/// <param name="Filtre">Code du filtre de « Mon travail » choisi (RecherchePalette.Filtres).</param>
/// <param name="Travail">Le travail trouve, le plus urgent d'abord (au plus RecherchePalette.MaxTravail).</param>
/// <param name="TravailTrouve">Combien de lignes repondent au filtre, montrees ou non.</param>
/// <param name="DossierDesPieces">L'affaire dont l'arbre est cherche (« 2026B01067 AMIENS BILLARDS »).</param>
/// <param name="SirenInconnu">Le SIREN tape quand rien ne lui repond : la palette propose d'ouvrir un dossier.</param>
/// <param name="Ecrans">Les ecrans du menu dont le nom porte ce qui est tape (« facture », « trans »).</param>
/// <param name="Elements">Les elements de l'arbre dont le LIBELLE porte ce qui est tape (n° de depot, de formalite).</param>
/// <param name="Depots">Les depots de l'affaire cherchee, ou la liseuse peut JOINDRE une piece (page seule).</param>
/// <param name="Avis">Ce que le dernier « Joindre » a fait (page seule) ; null sinon.</param>
/// <param name="Ancree">Ouverte SUR L'ACCUEIL (sa barre de recherche, ou Ctrl K quand rien ne le
/// recouvre) : elle pend SOUS la barre, en liste deroulante. Sur un ecran ou une affaire, elle
/// flotte au milieu.</param>
/// <param name="Actions">« Sur ce dossier » : les actions de la barre de l'affaire OUVERTE pour ce
/// qui est tape (RecherchePalette.Actions), en tete de la palette ; vide hors affaire et dans la
/// page « Recherche ». Entree en joue une par le geste de la barre, « actionDossier ».</param>
/// <param name="Nationale">« Dans tous les greffes » : la recherche nationale du serveur (RechercheNationale.cs) ; null
/// sans serveur ou sous deux caracteres.</param>
public sealed record PaletteVue(string Texte, string Filtre, FiltrePaletteVue[] Filtres, AgentPaletteVue Moi,
                                AgentPaletteVue[] Agents, TravailPaletteVue[] Travail, int TravailTrouve,
                                PiecePaletteVue[] Pieces, string DossierDesPieces, string NumeroDesPieces,
                                HorsGreffePaletteVue[] HorsGreffe,
                                BilanPaletteVue Bilan, string? SirenInconnu,
                                EcranPaletteVue[] Ecrans, ElementPaletteVue[] Elements, bool Ancree,
                                DepotPaletteVue[] Depots, string? Avis,
                                ActionPaletteVue[] Actions, NationalePaletteVue? Nationale);
/// <summary>Une action de la barre du dossier, proposee par la palette (Metier/ActionsDossier.cs).</summary>
/// <param name="Verbe">Son groupe dans la barre (« Facturer »).</param>
/// <param name="Touche">Sa lettre : hors de la palette, elle la joue aussi ; nulle si elle n'en a pas.</param>
/// <param name="Ecran">Elle ouvre un ecran dans un onglet « pour ce dossier ».</param>
/// <param name="Copie">Le texte qu'elle copie, joue par la page ; nul sinon.</param>
public sealed record ActionPaletteVue(string Code, string Verbe, string Libelle, string? Touche, string Detail,
                                      bool Ecran, string? Copie);
/// <summary>Un depot de l'arbre (« Depot n 2024/0141 ») et les pieces qu'il contient deja.</summary>
public sealed record DepotPaletteVue(string Libelle, string[] Chemin, string Lieu, string[] Pieces, bool Choisi);
/// <summary>Un ecran du menu ; le geste « paletteAller » (nature « ecran ») l'ouvre par son code.</summary>
public sealed record EcranPaletteVue(string Code, string Libelle);
/// <param name="Chemin">Libelles depuis la racine : « palettePiece » deplie l'arbre jusqu'a l'element.</param>
/// <param name="Piece">Une piece (sinon un dossier de l'arbre : un depot, une formalite).</param>
public sealed record ElementPaletteVue(string Libelle, string[] Chemin, string Lieu, bool Piece);
public sealed record FiltrePaletteVue(string Code, string Libelle, int Nombre);
/// <param name="Signature">Ce qu'inscrit la colonne « Utilisateur » (« C. BENIER »).</param>
/// <param name="Nom">Le prenom du compte quand il existe, sinon la signature.</param>
public sealed record AgentPaletteVue(string Signature, string Initiales, string Nom);
/// <param name="EnCours">Encore a faire : une demande en cours se confie a un agent.</param>
/// <param name="Attribuable">Une demande en cours qui n'est pas encore au login courant.</param>
/// <param name="EcranLibelle">Le nom de l'ecran du traitement, lu dans le catalogue du menu (jamais son code).</param>
/// <param name="Jours">Les jours passes depuis la date de la ligne (creation, arrivee, depot).</param>
/// <param name="DelaiLegal">Le delai legal en jours quand <paramref name="Delai"/> est dit, 0 sinon : l'apercu en dessine
/// la jauge, une case par jour, les <paramref name="Jours"/> passes remplies.</param>
public sealed record TravailPaletteVue(string Nature, string Numero, string Cle, string Ecran, string EcranLibelle, string Titre,
                                       string Detail, string Etat, string Ton, string Filet, AgentPaletteVue? Qui,
                                       bool AMoi, bool EnCours, bool Attribuable, string? Delai, int Jours, int DelaiLegal, string Siren,
                                       ActivitePaletteVue[] Activite);
public sealed record ActivitePaletteVue(string Agent, string Verbe, string Objet, string Depuis);
/// <param name="Chemin">Libelles depuis la racine : le geste « palettePiece » deplie l'arbre jusqu'a la piece.</param>
/// <param name="Annonce">Une annonce (BODACC) : rangee a part dans la palette.</param>
/// <param name="Texte">Le texte entier de la piece, pages separees par \f (page « Recherche » seule ;
/// vide dans la palette, qui n'en montre que l'extrait).</param>
/// <param name="Positions">Le debut de chaque passage trouve dans <paramref name="Texte"/>.</param>
/// <param name="Longueurs">La longueur de chaque passage dans le texte.</param>
/// <param name="Fichier">Le PDF de la piece (relatif a wwwroot), vide pour une piece de demonstration.</param>
/// <param name="PagesDesPassages">La page de chaque passage, a partir de 1.</param>
/// <param name="NbPages">Le nombre de pages du texte (celui du PDF pour un vrai document).</param>
public sealed record PiecePaletteVue(string Libelle, string[] Chemin, string Lieu, string Avant, string Trouve,
                                     string Apres, int Passages, int Pages, string Date, string Origine, bool Annonce,
                                     string Texte, int[] Positions, int[] Longueurs, string Fichier,
                                     int[] PagesDesPassages, int NbPages);
/// <param name="Sujet">Ce qui serait consulte (« TRANSNORD SA · 318 552 007 »).</param>
/// <param name="Nom">La societe consultee ; vide pour un SIREN tape seul.</param>
/// <param name="Siren">Son SIREN (« 318 552 007 »).</param>
/// <param name="Numero">Le dossier qui la porte dans ce qui est trouve ; vide sinon. Le clic ouvre la page « Hors du greffe »
/// (« paletteHorsGreffe », Pont/PlanTravailHorsGreffe.cs).</param>
public sealed record HorsGreffePaletteVue(string Code, string Source, string Objet, string Sujet, string Nom, string Siren, string Numero);
/// <param name="PlusAncienne">Jours depuis la plus ancienne demande en cours confiee au login.</param>
/// <remarks>Sans serveur, les chiffres du jeu de demonstration. Avec un serveur, ceux qu'une route sert deja, null sinon (la page ne
/// montre pas un chiffre null) : « hors delai » vient des chiffres de l'accueil (TRA-003, RoutesAccueil.Chiffres) ; aucune route ne
/// sert les arrivees du jour, les demandes confiees a l'agent ni la plus ancienne (lot 46, TRA-008 CA05).</remarks>
public sealed record BilanPaletteVue(string Jour, int? HorsDelai, int? ArriveesDuJour, int? MAttendent, int? PlusAncienne);

public sealed partial class SessionPlanTravail
{
    private bool PaletteOuverte;

    /// <summary>Le code de la page « Recherche » (proposition 4 « Lecteur » du /draft,
    /// conv-2018) : la palette etalee dans un onglet. Seul l'aiguillage le lit
    /// (web/src/plan/Aiguillage.tsx).</summary>
    private const string CodePageRecherche = "RECHERCHE";

    /// <summary>Ce qui est cherche dans la page « Recherche » (sa propre barre).</summary>
    private string PageRechercheTexte = string.Empty;

    /// <summary>Ce que le dernier « Joindre a ce depot » a fait, dit dans la liseuse.</summary>
    private string? AvisPageRecherche;

    private sealed record GesteJoindre(string[] Piece, string[] Depot);
    private sealed record GesteOuvrirALaPage(string[] Chemin, int Page);
    private bool PaletteAncree;
    private string PaletteTexte = string.Empty;
    private string PaletteFiltre = "tout";

    private sealed record GestePaletteAller(string Nature, string Cle);
    private sealed record GestePaletteAttribuer(string Numero, string? Signature);

    /// <summary>Ctrl K, ou la barre de recherche de l'accueil : elle passe ce qui y
    /// a deja ete tape (la premiere lettre), la palette continue la saisie.</summary>
    /// <param name="ancree">Depuis la barre de l'accueil : la palette pend sous elle.</param>
    private void OuvrirPalette(string texte = "", bool ancree = false)
    {
        PaletteOuverte = !ModeFenetreVue;
        PaletteTexte = texte;
        PaletteAncree = ancree;
        ChercherDansLaBase(texte);
    }

    /// <summary>Echap ferme d'abord la palette, la couche la plus haute.</summary>
    private bool FermerPalette()
    {
        if (!PaletteOuverte) return false;
        PaletteOuverte = false;
        return true;
    }

    /// <summary>Un geste « palette… » de la page.</summary>
    private void AgirPalette(string geste, JsonElement valeur)
    {
        switch (geste)
        {
            // Chaque ouverture repart d'une saisie vide : Ctrl K est un nouveau
            // « je cherche », pas la reprise de la recherche d'avant.
            // Sur l'accueil, Ctrl K deroule la palette sous SA barre de recherche,
            // comme un clic dans la barre ; par-dessus un ecran, elle flotte.
            case "paletteOuvrir": OuvrirPalette(ancree: !AccueilRecouvert); break;
            case "paletteFermer": PaletteOuverte = false; break;
            case "paletteTexte": PaletteTexte = Texte(valeur); ChercherDansLaBase(PaletteTexte); break;
            // « Ouvrir en page » : la meme recherche, dans un onglet, avec la liseuse.
            case "paletteEnPage":
                PageRechercheTexte = PaletteTexte;
                PaletteOuverte = false;
                OuvrirPageRecherche();
                break;
            case "rechercheTexte":
                PageRechercheTexte = Texte(valeur);
                AvisPageRecherche = null;
                ChercherDansLaBase(PageRechercheTexte);
                break;
            // La frappe s'est posee (la page attend 250 ms) : la recherche nationale part (RechercheNationale.cs).
            case "paletteNationale": ChercherNationale(Texte(valeur)); break;
            case "paletteGreffes": ChoisirGreffesNationaux(Lire<string[]>(valeur), PaletteOuverte ? PaletteTexte : PageRechercheTexte); break;
            // Le bas de la liste « Dans tous les greffes » est a l'ecran : les lignes suivantes.
            case "paletteNationaleSuite": ChargerSuiteNationale(PaletteOuverte ? PaletteTexte : PageRechercheTexte); break;
            // Clic (ou Entree) sur une ligne « Dans tous les greffes » : son dossier.
            case "paletteFiche":
                PaletteOuverte = false;
                OuvrirFicheNationale(Lire<GesteFicheNationale>(valeur));
                break;
            // Clic sur une ligne « Hors du greffe » : la page de consultation, sur cette societe (PlanTravailHorsGreffe.cs).
            case "paletteHorsGreffe":
                PaletteOuverte = false;
                OuvrirHorsGreffe(Lire<GesteHorsGreffe>(valeur));
                break;
            case "rechercheJoindre":
            {
                var g = Lire<GesteJoindre>(valeur);
                JoindreAuDepot(g.Piece, g.Depot);
                break;
            }
            // « Ouvrir la piece » de la liseuse : la piece dans son affaire, et son PDF
            // a la page du passage lu (pas au-dela de ses pages).
            case "rechercheOuvrir":
            {
                var g = Lire<GesteOuvrirALaPage>(valeur);
                // Aucune affaire cherchee (le serveur, aucun dossier du greffe ouvert) : aucune piece n'a ete proposee.
                if (AffaireCherchee is not { } cherchee) break;
                OuvrirElementTrouve(new ElementTrouve(cherchee, g.Chemin));
                if (ApercuNoeud is { APdf: true } pdf && pdf.Libelle == g.Chemin.LastOrDefault())
                    ApercuPage = Math.Clamp(g.Page, 1, Math.Max(1, TextePieces.Pages(pdf, PageWeb.DossierWwwroot).Length));
                break;
            }
            case "paletteFiltre":
            {
                var code = Texte(valeur);
                PaletteFiltre = RecherchePalette.Filtres.Any(f => f.Code == code) ? code : "tout";
                break;
            }
            case "paletteAller":
            {
                var g = Lire<GestePaletteAller>(valeur);
                PaletteOuverte = false;
                switch (g.Nature)
                {
                    case "ecran": OuvrirCode(g.Cle); break;
                    case "siren": OuvrirUnDossierPour(g.Cle); break;
                    // Une demande : la ou l'ouvre le clic sur une arrivee (OuvrirDemande). Avec le serveur, sa cle est son numero (une demande
                    // de la base, DemandesTrouvees) ; sans, la cle d'une demande du jeu est son dossier, que OuvrirDemande ouvre comme avant
                    // (OuvrirParNumero).
                    case "dem": OuvrirDemande(g.Cle); break;
                    default:
                        // Un dossier RCS rendu par la base est d'abord retenu : il rejoint alors le fonds, ou
                        // OuvrirParNumero le trouve avec son SIREN et sa denomination. Avec le serveur, la palette ne propose que
                        // des dossiers de la base : meme au numero d'une affaire du jeu, c'est le dossier du greffe qui s'ouvre.
                        if (g.Nature == "aff") RetenirDossierRcs(g.Cle);
                        OuvrirParNumero(g.Cle);
                        break;
                }
                break;
            }
            case "palettePiece":
            {
                var chemin = Lire<string[]>(valeur);
                PaletteOuverte = false;
                if (AffaireCherchee is { } cherchee) OuvrirElementTrouve(new ElementTrouve(cherchee, chemin));
                break;
            }
            case "paletteAttribuer":
            {
                var g = Lire<GestePaletteAttribuer>(valeur);
                var moi = Accueil.CompteCourant.Signature;
                // Seuls les comptes connus recoivent une demande : une signature
                // tapee a la main ne devient pas un agent du greffe.
                var a = g.Signature is { Length: > 0 } s ? s : moi;
                if (JeuDemo.Comptes.Any(c => c.Signature == a)
                    && JeuDemo.Demandes.Any(d => d.Numero == g.Numero))
                    JeuDemo.Attribuer(g.Numero, a);
                break;
            }
            default: throw new InvalidOperationException($"Geste inconnu de la palette : {geste}.");
        }
    }

    /// <summary>La palette, si elle est ouverte (jamais dans la fenetre d'un onglet sorti).</summary>
    private PaletteVue? VuePalette()
        => !PaletteOuverte || ModeFenetreVue ? null : Recherche(PaletteTexte, PaletteFiltre, PaletteAncree, page: false);

    /// <summary>La page « Recherche » : le MEME calcul que la palette, sur le texte de sa barre,
    /// avec en plus le texte entier des pieces trouvees et les depots ou les joindre.</summary>
    private PaletteVue VuePageRecherche() => Recherche(PageRechercheTexte, "tout", ancree: false, page: true);

    /// <summary>Ouvre (ou ramene) l'onglet de la page « Recherche ».</summary>
    private void OuvrirPageRecherche() => OuvrirProc(new Proc(CodePageRecherche, "Recherche"));

    /// <summary>La recherche de la palette et de la page : le travail, les ecrans, l'arbre,
    /// le texte des pieces, hors du greffe, et dans tous les greffes. Avec un serveur et un greffe (Base), RIEN de la
    /// demonstration (TRA-008 CA05, lot 46) : le travail ne porte que les dossiers de la base (deja ouverts, ou trouves par le
    /// numero tape), aucun agent ni activite du jeu, le bilan ne garde que ce que sert l'accueil, l'arbre n'est cherche que dans
    /// le dossier du greffe ouvert.</summary>
    private PaletteVue Recherche(string texteTape, string filtre, bool ancree, bool page)
    {
        var compte = Accueil.CompteCourant;
        var demonstration = Base() is null;
        // L'agent connecte : le login de l'accueil sans serveur ; avec, celui que le serveur a admis (son compte Windows,
        // comme RIG v2 l'inscrit sur ses dossiers), jamais un compte du jeu.
        var moi = demonstration ? compte.Signature
                  : SessionAgent.Identite is { Admis: true } admis ? admis.Compte : "";
        var texte = texteTape.Trim();

        var trouve = RecherchePalette.Travail(texte,
            Fonds.Select(d => new AffairePalette(d.Numero, d.Objet, d.Siren, d.Type, d.Statut)).Concat(DossiersRcsTrouves(texte)),
            EstValide, demonstration, DemandesTrouvees(texte));
        var filtres = RecherchePalette.Filtres
            .Select(f => new FiltrePaletteVue(f.Code, f.Libelle, RecherchePalette.Filtrer(trouve, f.Code, moi).Count()))
            .ToArray();
        var gardees = RecherchePalette.Filtrer(trouve, filtre, moi).ToArray();

        // L'arbre se cherche tel qu'on l'OUVRIRAIT (ArbreDeLaRecherche), avec ce que
        // l'agent y a ajoute ou masque. Ce que le login ne voit pas ne se cherche pas.
        // Aucune affaire cherchee (le serveur, aucun dossier du greffe ouvert) : aucun arbre, rien n'y est cherche.
        var arbre = ArbreDeLaRecherche();
        var affaire = arbre?.Affaire;
        var racine = arbre?.Racine;
        IEnumerable<NoeudGed> Visibles(NoeudGed n) => arbre!.Visibles(n, Domaines);
        // Par le LIBELLE (un n° de depot, de formalite, une liasse) : « 2024/0141 »,
        // « 2024 0141 » et « 20240141 » sont le meme depot (RechercheArbre).
        // Par le TEXTE de la piece, avec le passage trouve.
        var pieces = racine is null ? []
            : RecherchePalette.Passages(racine, Visibles, n => TextePieces.Pages(n, PageWeb.DossierWwwroot), texte);
        // Une piece trouvee des deux facons ne s'affiche qu'une fois, avec son
        // passage, qui en dit plus que son libelle (et range un avis BODACC
        // parmi les annonces).
        var elements = racine is null ? []
            : RechercheArbre.Chemins(racine, texte)
                .Where(c => !pieces.Any(p => p.Chemin.SequenceEqual(c)))
                .Select(c => (Chemin: c, Suite: SuiteVisible(racine, c, Visibles)))
                .Where(e => e.Suite is not null)
                .ToArray();
        var ecrans = texte.Length == 0 ? [] : TraitementsPour(texte);

        var siren = RecherchePalette.SirenTape(texte);
        // Hors du greffe : pour un SIREN tape, ou pour la societe que designe
        // la premiere ligne trouvee (son SIREN est connu).
        // Son dossier : celui de la premiere ligne trouvee qui porte ce SIREN (une demande, une affaire).
        var societe = siren is not null
            ? (Nom: "", Siren: siren, Numero: trouve.FirstOrDefault(l => MemeSiren(l.Siren, siren))?.Cle ?? "")
            : trouve.FirstOrDefault(l => l.Siren.Length > 0) is { } l
                ? (Nom: Denomination(l.Titre), Siren: l.Siren, Numero: l.Cle)
                : (Nom: "", Siren: "", Numero: "");
        var horsGreffe = texte.Length == 0 || societe.Siren.Length == 0
            ? []
            : RecherchePalette.HorsGreffe
                .Select(s => new HorsGreffePaletteVue(s.Code, s.Nom, s.Objet,
                    societe.Nom.Length > 0 ? $"{societe.Nom} · {societe.Siren}" : societe.Siren,
                    societe.Nom, societe.Siren, societe.Numero))
                .ToArray();

        return new PaletteVue(
            texteTape, filtre, filtres,
            demonstration ? Agent(moi) : new AgentPaletteVue(moi, RecherchePalette.Initiales(moi), SessionAgent.NomAgent ?? moi),
            // Les agents a qui confier une demande du jeu (« Attribuer a ») : avec le serveur, aucune demande du jeu n'est
            // proposee et aucune route n'attribue une demande, la liste est vide (la page ne propose rien).
            demonstration ? [.. JeuDemo.Comptes.Select(c => Agent(c.Signature))] : [],
            [.. gardees.Take(RecherchePalette.MaxTravail).Select(t => new TravailPaletteVue(
                t.Nature, t.Numero, t.Cle, t.Ecran, LibelleEcran(t.Ecran), t.Titre, t.Detail, t.Etat, t.Ton, t.Filet,
                t.Qui.Length > 0 ? Agent(t.Qui) : null,
                t.Qui == moi,
                t.EnCours,
                // Avec le serveur, aucune route n'attribue une demande (lot 46) : une demande de la base n'offre pas « M'attribuer ».
                demonstration && RecherchePalette.Attribuable(t, moi),
                t.Delai, t.Jours, t.Delai is null ? 0 : JeuDemo.DelaiLegalJours, t.Siren,
                // Le journal de la tuile Activite est celui du jeu (JournalActions) : avec le serveur, aucune activite.
                demonstration ? [.. RecherchePalette.Activite(t.Cle, compte)
                                    .Select(a => new ActivitePaletteVue(a.Agent, a.Verbe, a.Objet, a.Depuis))] : []))],
            gardees.Length,
            [.. pieces.Select(p => new PiecePaletteVue(p.Piece.Libelle, p.Chemin, RecherchePalette.Lieu(p.Chemin),
                p.Avant, p.Trouve, p.Apres, p.Passages, p.Piece.Pages, p.Piece.Date, p.Piece.Origine,
                RecherchePalette.EstAnnonce(p.Piece), page ? p.Texte : "", p.Positions, p.Longueurs, p.Piece.Fichier,
                p.PagesDesPassages, p.NbPages))],
            affaire is null ? "" : $"{affaire.Numero} {Denomination(affaire.Objet)}",
            affaire?.Numero ?? "",
            horsGreffe,
            demonstration ? BilanDeDemonstration(moi) : BilanDuGreffe(),
            // Tant que la base n'a pas repondu, ce SIREN n'est pas encore inconnu.
            siren is not null && trouve.Length == 0 && !DossierRcsEnAttente(texte) ? siren : null,
            [.. ecrans.Select(p => new EcranPaletteVue(p.Code, p.Libelle))],
            [.. elements.Select(e => new ElementPaletteVue(e.Chemin[^1], e.Chemin, RecherchePalette.Lieu(e.Chemin),
                                                           e.Suite![^1].EstPiece))],
            ancree,
            page && racine is not null ? Depots(racine, Visibles) : [],
            page ? AvisPageRecherche : null,
            page || DossierOuvert is not { } ouvert ? []
                : [.. RecherchePalette.Actions(texte, ActionsDisponibles(ouvert))
                      .Select(a => new ActionPaletteVue(a.Code, a.Verbe, a.Libelle, a.Touche?.ToString(), a.Detail,
                                                        !a.EstLocale, TexteACopier(a, ouvert)))],
            VueNationale(texte));
    }

    /// <summary>Le bilan du jour sans serveur : les memes sources que l'accueil de la demonstration (JeuDemo).</summary>
    private BilanPaletteVue BilanDeDemonstration(string moi)
    {
        var enCoursAMoi = JeuDemo.Demandes.Where(d => d.EnCours && !EstValide(d.Dossier) && d.Utilisateur == moi).ToArray();
        return new BilanPaletteVue(
            RecherchePalette.JourLisible(JeuDemo.Aujourdhui),
            JeuDemo.DemandesHorsDelai().Count(d => !EstValide(d.Dossier)),
            JeuDemo.Arrivees.Count(a => a.Instant.Date == JeuDemo.Aujourdhui.Date),
            enCoursAMoi.Length,
            enCoursAMoi.Length == 0 ? 0 : enCoursAMoi.Max(JeuDemo.JoursDepuis));
    }

    /// <summary>Le bilan du jour avec le serveur : « hors delai » tel que les chiffres de l'accueil l'ont lu dans la base du
    /// greffe (TRA-003, Pont/ChiffresAccueil.cs), null tant qu'ils ne sont pas lus -- et jamais le compte du jeu, meme si
    /// l'accueil est reste en demonstration. Les autres chiffres, qu'aucune route ne sert, sont null : la page les masque.</summary>
    private BilanPaletteVue BilanDuGreffe()
    {
        var chiffres = Accueil.Donnees;
        var lus = chiffres.Demo ? null : chiffres.Chiffres.Valeur;
        return new BilanPaletteVue(RecherchePalette.JourLisible(lus?.Jour ?? DateTime.Today), lus?.HorsDelai, null, null, null);
    }

    // ================= Joindre une piece a un depot (liseuse de la page « Recherche ») =================

    /// <summary>L'arbre ou cherche la recherche, avec ce que l'agent y a ajoute,
    /// masque, renomme ou replie. Celui de l'affaire ouverte (les collections de la
    /// session), sinon celui de l'affaire cherchee, reconstruit avec son etat
    /// enregistre : une piece jointe a une affaire fermee s'y retrouve.</summary>
    private sealed record ArbreDeRecherche(Dossier Affaire, NoeudGed Racine,
                                           Dictionary<NoeudGed, List<NoeudGed>> Ajouts, HashSet<NoeudGed> Masques,
                                           Dictionary<NoeudGed, string> Libelles, HashSet<NoeudGed> Replies, bool Ouvert)
    {
        public IReadOnlyList<NoeudGed> Visibles(NoeudGed n, string[] domaines)
            => AccesGed.EnfantsVisibles(n, domaines, Ajouts, Masques);
    }

    /// <summary>Null quand aucune affaire n'est cherchee (AffaireCherchee).</summary>
    private ArbreDeRecherche? ArbreDeLaRecherche()
    {
        if (AffaireCherchee is not { } affaire) return null;
        if (ReferenceEquals(affaire, DossierOuvert))
            return new(affaire, Arbre, AjoutsArbre, MasquesArbre, LibellesArbre, SousDossiersReplies, Ouvert: true);
        var racine = ArbreDemo.Racine(affaire.Numero, affaire.Objet, affaire.Siren, avecDossierRcs: !affaire.SansDossierRcs);
        var a = new ArbreDeRecherche(affaire, racine, AccesGed.NouveauxAjouts(), AccesGed.NouveauxMasques(),
                                     AccesGed.NouveauxLibelles(), AccesGed.NouveauxMasques(), Ouvert: false);
        PersistanceGed.Appliquer(racine, Etat.ArbreGedDe(affaire.Numero), a.Ajouts, a.Masques, a.Libelles, a.Replies);
        return a;
    }

    /// <summary>Les depots de l'arbre (« Depot n ... ») visibles pour ce login, avec leurs pieces.
    /// Celui selectionne dans l'affaire ouverte est « ce depot ».</summary>
    private DepotPaletteVue[] Depots(NoeudGed racine, Func<NoeudGed, IEnumerable<NoeudGed>> visibles)
    {
        var depots = new List<DepotPaletteVue>();
        void Descendre(NoeudGed noeud, string[] chemin)
        {
            foreach (var e in visibles(noeud))
            {
                string[] ici = [.. chemin, e.Libelle];
                if (!e.EstPiece && FiltreArbre.Normaliser(e.Libelle).StartsWith("depot n", StringComparison.Ordinal))
                    depots.Add(new DepotPaletteVue(e.Libelle, ici, RecherchePalette.Lieu(ici),
                        [.. visibles(e).Where(p => p.EstPiece).Select(p => p.Libelle)],
                        ReferenceEquals(e, NoeudSelectionne)));
                Descendre(e, ici);
            }
        }
        Descendre(racine, []);
        return [.. depots];
    }

    /// <summary>
    /// JOINDRE une piece a un depot : une copie de la piece (son texte, son PDF) est
    /// posee dans le dossier du depot, comme « Nouveau » y pose un element -- meme
    /// validation hierarchique pour un login qui ne modifie pas en direct. L'arbre
    /// de l'affaire est enregistre : la piece jointe s'y retrouve a la reouverture.
    /// </summary>
    private void JoindreAuDepot(string[] cheminPiece, string[] cheminDepot)
    {
        if (ArbreDeLaRecherche() is not { } a)
        {
            AvisPageRecherche = "Aucun dossier ouvert : aucun dépôt ou joindre cette pièce.";
            return;
        }
        IEnumerable<NoeudGed> Visibles(NoeudGed n) => a.Visibles(n, Domaines);
        var piece = SuiteVisible(a.Racine, cheminPiece, Visibles)?[^1];
        var depot = SuiteVisible(a.Racine, cheminDepot, Visibles)?[^1];
        if (piece is not { EstPiece: true } || depot is null || depot.EstPiece)
        {
            AvisPageRecherche = "Cette pièce ou ce dépôt n'est plus dans l'arbre.";
            return;
        }
        if (Visibles(depot).Any(e => e.EstPiece && e.Libelle == piece.Libelle))
        {
            AvisPageRecherche = $"« {piece.Libelle} » est déjà dans {depot.Libelle}.";
            return;
        }

        var copie = piece with { };
        void Joindre()
        {
            if (a.Ouvert) { Inserer(depot, copie); return; }
            if (!a.Ajouts.TryGetValue(depot, out var liste)) a.Ajouts[depot] = liste = [];
            liste.Add(copie);
            Etat.EnregistrerArbreGed(a.Affaire.Numero, PersistanceGed.Capturer(a.Racine, a.Ajouts, a.Masques, a.Libelles, a.Replies));
        }
        if (Soumettre("Joindre", depot.Libelle, $"piece jointe : {piece.Libelle}", Joindre))
        {
            AvisPageRecherche = $"Envoyé en validation : « {piece.Libelle} » dans {depot.Libelle}.";
            return;
        }
        Joindre();
        AvisPageRecherche = $"« {piece.Libelle} » jointe à {depot.Libelle}.";
    }

    /// <summary>Les noeuds d'un chemin, s'il passe tout entier par des noeuds
    /// VISIBLES pour ce login ; null sinon (branche d'un autre domaine, masquee).</summary>
    private static NoeudGed[]? SuiteVisible(NoeudGed racine, string[] chemin, Func<NoeudGed, IEnumerable<NoeudGed>> visibles)
    {
        var suite = new List<NoeudGed>();
        var courant = racine;
        foreach (var libelle in chemin)
        {
            var enfant = visibles(courant).FirstOrDefault(e => e.Libelle == libelle);
            if (enfant is null) return null;
            suite.Add(enfant);
            courant = enfant;
        }
        return suite.Count > 0 ? [.. suite] : null;
    }

    /// <summary>Le libelle d'un ecran dans le catalogue du menu ; vide s'il n'y est pas.</summary>
    private static string LibelleEcran(string code) => CatalogueEcrans.Nom(code);

    /// <summary>« Depot de bilan - TRANSNORD SA » nomme la societe apres le tiret.</summary>
    private static string Denomination(string objet)
        => objet.Contains(" - ") ? objet[(objet.IndexOf(" - ", StringComparison.Ordinal) + 3)..] : objet;

    /// <summary>Un agent : son prenom quand un compte porte cette signature.</summary>
    private static AgentPaletteVue Agent(string signature)
        => new(signature, RecherchePalette.Initiales(signature),
               JeuDemo.Comptes.FirstOrDefault(c => c.Signature == signature)?.Nom ?? signature);

    // ================= Un dossier RCS de la base du greffe (plan-8b84ee34, lot 4, 03/12/2026) =================
    //
    // Avec le serveur, taper dans la palette (ou la page « Recherche ») un NUMERO DE GESTION complet (« 2000B00131 »,
    // « 2000 B 00131 ») ou un SIREN (neuf chiffres) cherche le dossier RCS dans la base du greffe de la session, par la
    // recherche que le serveur sert deja pour l'ecran « Dossier RCS » (PROC_VDOSSIER, Serveur/Socle/EcransGeneres/
    // LecteurDossierRcs.cs) : son critere « Numéro » (numero de gestion, SIREN ou depot), puis la fiche de chaque dossier
    // trouve (section « Identité ») pour sa denomination, son numero de gestion et son SIREN. Lecture seule.
    // Le dossier trouve s'ajoute aux affaires de la palette ; l'ouvrir le retient (Metier/AffairesOuvertes.cs,
    // OuvrirDeLaBase) et l'ouvre dans la vue, onglet a sa denomination, avec son numero de gestion et son SIREN reels --
    // les deux cles de ses editions en attente (Contrats/Socle/EditionsAttente.cs).
    // Sa page est celle d'un dossier du greffe (Pont/DossierDuGreffe.cs) : ce que la base en a rendu, et rien d'autre.
    // Sans serveur ou sans greffe ouvert, rien n'est cherche ni retenu : la palette et le fonds sont la demonstration.
    // Avec le serveur, la palette ne montre plus RIEN de la demonstration (lot 46 du plan-78e3a1ea, TRA-008 CA05 : branchee
    // au vrai serveur, elle proposait encore « 004151 Depot de bilan - TRANSNORD SA ») : un dossier de la base qui porte le
    // numero d'une affaire du jeu (« 2026B01067 ») est propose et ouvert comme les autres -- c'est le dossier du greffe, comme
    // l'ouverture par son numero le fait deja (VientDuGreffe, Pont/DossierDuGreffe.cs).
    // fix-ok: fonction ajoutee en plusieurs pas (saisie, ouverture, calcul de la palette, cette section), pas un correctif.

    /// <summary>Le serveur et le greffe ou chercher un dossier RCS : ceux de la session (ClientServeur.Actif,
    /// SessionAgent.CodeGreffe), relus a chaque usage. Un banc y pose son faux serveur.</summary>
    public Func<(ClientServeur? Serveur, string? Greffe)> BaseDuGreffe { get; set; }
        = () => (ClientServeur.Actif, SessionAgent.CodeGreffe);

    /// <summary>La derniere recherche partie vers la base : un banc l'attend avant de relire la vue.</summary>
    public Task RechercheDossierRcs { get; private set; } = Task.CompletedTask;

    /// <summary>Un dossier RCS lu dans la base : son numero de gestion tel que la base l'ecrit, son SIREN en chiffres, sa
    /// denomination, et s'il est radie (l'etat « Validee » de sa ligne, regle d'etat de LecteurDossierRcs.cs) : un SIREN peut porter
    /// un dossier radie et un dossier vivant, l'ouverture depuis une ligne de liste prend le vivant (EcranGenere.Dossier, conv-3050).</summary>
    internal sealed record DossierRcsLu(string Numero, string Siren, string Denomination, bool Radie = false);

    /// <summary>Ce que la base a rendu pour chaque numero cherche (cle : greffe et numero plie) ; null tant que sa reponse
    /// n'est pas arrivee.</summary>
    private readonly Dictionary<string, DossierRcsLu[]?> DossiersRcsCherches = new(StringComparer.Ordinal);

    /// <summary>L'ecran « Dossier RCS », son critere de recherche par numero, son groupe de dossiers et ses champs
    /// d'identite : les libelles de son descripteur (Pont/EcransGeneres/Trouver.cs), que son lecteur reprend au mot pres.</summary>
    private const string ProcDossierRcs = "PROC_VDOSSIER", CritereNumeroDossier = "Numéro", GroupeDossierRcs = "Dossier RCS",
                         SectionIdentite = "Identité", ChampDenomination = "Dénomination", ChampGestion = "Numéro de gestion",
                         ChampSiren = "SIREN";

    /// <summary>Au plus ce nombre de dossiers lus pour un numero (un SIREN peut en porter plusieurs).</summary>
    private const int MaxDossiersRcs = 5;

    /// <summary>Le numero tape EN ENTIER, plie : un SIREN (neuf chiffres) ou un numero de gestion (annee, lettre du registre,
    /// cinq chiffres : « 2000B00131 ») ; null pour tout autre texte, qui ne part pas vers la base.</summary>
    private static string? NumeroDeDossier(string texte)
    {
        var plie = RecherchePalette.Plier(texte);
        return Regex.IsMatch(plie, @"^(\d{9}|\d{4}[A-Z]\d{5})$") ? plie : null;
    }

    /// <summary>Le greffe de la base, si un serveur est branche et un greffe ouvert ; null sinon (la demonstration).</summary>
    private (ClientServeur Serveur, string Greffe)? Base()
        => BaseDuGreffe() is ({ } serveur, { Length: > 0 } greffe) ? (serveur, greffe) : null;

    /// <summary>Un numero de la demonstration : une affaire du fonds de demonstration, d'une demande du jeu ou de la recherche
    /// d'affaires. Avec le serveur, un tel numero qui n'a pas la forme d'un numero du greffe (« 004176 ») s'ouvre sur la
    /// demonstration (VientDuGreffe) ; la palette, elle, ne le propose plus.</summary>
    private static bool NumeroDeDemonstration(string numero)
        => FondsDemo.Any(f => f.Numero == numero) || JeuDemo.Demandes.Any(d => d.Dossier == numero)
           || EcranRechAffaires.NatureDe(numero) is not null;

    /// <summary>Lance la recherche en base de ce qui est tape, s'il s'agit d'un numero de dossier pas encore cherche.</summary>
    private void ChercherDossierRcs(string texte)
    {
        if (Base() is not (var serveur, var greffe) || NumeroDeDossier(texte) is not { } numero) return;
        var cle = greffe + "|" + numero;
        if (DossiersRcsCherches.ContainsKey(cle)) return;
        DossiersRcsCherches[cle] = null;
        RechercheDossierRcs = LireDossiersRcsAsync(serveur, greffe, numero, cle);
    }

    /// <summary>Lit la base, puis rejoue la reponse sur le fil de la page, qui redessine la palette. Sans reponse (serveur
    /// muet, refus), le numero est oublie : le retaper relance la recherche, et la palette reste celle de la demonstration.</summary>
    private async Task LireDossiersRcsAsync(ClientServeur serveur, string greffe, string numero, string cle)
    {
        DossierRcsLu[]? lus;
        try { lus = await DossiersRcsAsync(serveur, greffe, numero); }
        catch (Exception e) when (e is ErreurServeur or HttpRequestException or TaskCanceledException) { lus = null; }
        Planifier(() =>
        {
            if (lus is null) DossiersRcsCherches.Remove(cle);
            else DossiersRcsCherches[cle] = lus;
        });
    }

    /// <summary>Les dossiers RCS que porte <paramref name="numero"/> dans la base du greffe <paramref name="greffe"/> : la
    /// recherche de l'ecran « Dossier RCS » par son critere « Numéro », puis la fiche de chaque dossier trouve. Partagee avec
    /// l'ouverture du dossier d'une ligne de liste (EcranGenere.Dossier, conv-3050).</summary>
    internal static async Task<DossierRcsLu[]> DossiersRcsAsync(ClientServeur serveur, string greffe, string numero)
    {
        var recherche = new RechercheEcran(null, new Dictionary<string, string> { [CritereNumeroDossier] = numero });
        var lignes = await serveur.LireAsync<LignesEcran>(RoutesEcransGeneres.Pour(greffe, ProcDossierRcs, recherche));
        var lus = new List<DossierRcsLu>();
        foreach (var ligne in lignes.Lignes.Where(l => l.Groupe == GroupeDossierRcs && l.Id is not null).Take(MaxDossiersRcs))
        {
            var fiche = await serveur.LireAsync<FicheEcran>(RoutesEcransGeneres.FichePour(greffe, ProcDossierRcs, ligne.Id!));
            var identite = fiche.Sections.FirstOrDefault(s => s.Titre == SectionIdentite)?.Champs ?? [];
            string Champ(string libelle) => identite.FirstOrDefault(c => c.Libelle == libelle)?.Valeur.Trim() ?? "";
            var gestion = GestionDeLaBase(Champ(ChampGestion));
            if (gestion.Length == 0) continue;
            lus.Add(new DossierRcsLu(gestion, AffairesOuvertes.SirenNormalise(Champ(ChampSiren)),
                                     Champ(ChampDenomination) is { Length: > 0 } nom ? nom : fiche.Nom, Radie: ligne.Etat == EtatRadie));
        }
        return [.. lus];
    }

    /// <summary>L'etat d'une ligne « Dossier RCS » radiee (LecteurDossierRcs.cs, regle d'etat : radie -> Validee « Radié »).</summary>
    private const string EtatRadie = "Validee";

    /// <summary>Le numero de gestion tel que la base l'ecrit : la fiche l'espace comme le registre (« 2000 B 00131 », regle
    /// FormeLigne.NumeroGestion du serveur), la base et la route des editions en attente le comparent colle (« 2000B00131 »).</summary>
    private static string GestionDeLaBase(string affiche)
        => Regex.IsMatch(affiche, @"^\d{4} [A-Z] \d{5}$") ? affiche.Replace(" ", "", StringComparison.Ordinal) : affiche;

    /// <summary>Vrai tant que la base n'a pas repondu pour ce qui est tape.</summary>
    private bool DossierRcsEnAttente(string texte)
        => Base() is (_, var greffe) && NumeroDeDossier(texte) is { } numero
           && DossiersRcsCherches.TryGetValue(greffe + "|" + numero, out var lus) && lus is null;

    /// <summary>Les dossiers RCS que la base a rendus pour ce qui est tape, vus comme des affaires de la palette ; pas ceux
    /// deja dans le fonds (deja ouverts).</summary>
    private IEnumerable<AffairePalette> DossiersRcsTrouves(string texte)
    {
        if (Base() is not (_, var greffe) || NumeroDeDossier(texte) is not { } numero
            || DossiersRcsCherches.GetValueOrDefault(greffe + "|" + numero) is not { } lus) return [];
        var fonds = Fonds.Select(f => f.Numero).ToHashSet(StringComparer.Ordinal);
        return lus.Where(d => !fonds.Contains(d.Numero))
                  .Select(d => new AffairePalette(d.Numero, d.Denomination, d.Siren, "RCS", "action"));
    }

    /// <summary>Ouvrir une affaire de la palette que la base a rendue : elle est retenue (AffairesOuvertes.OuvrirDeLaBase,
    /// qui refuse le numero d'un dossier ne de la demonstration), donc dans le fonds, ou OuvrirParNumero la trouve.</summary>
    private void RetenirDossierRcs(string numero)
    {
        if (Base() is not (_, var greffe)) return;
        var lu = DossiersRcsCherches.Where(c => c.Key.StartsWith(greffe + "|", StringComparison.Ordinal))
                                    .SelectMany(c => c.Value ?? []).FirstOrDefault(d => d.Numero == numero);
        if (lu is not null) AffairesOuvertes.OuvrirDeLaBase(greffe, lu.Numero, lu.Siren, lu.Denomination);
    }

    /// <summary>Les dossiers RCS de la base deja ouverts, pour le greffe de la session (le fonds, Pont/PlanTravail.cs) ;
    /// aucun sans serveur. Un dossier lu que le registre a refuse de retenir en sort aussi : ses editions se lisent.</summary>
    private IEnumerable<Dossier> DossiersRcsRetenus()
    {
        if (Base() is not (_, var greffe)) return [];
        var lus = DossiersDuGreffe.Values.Where(d => d.Greffe == greffe && d.Etat == EtatDuGreffe.Lu).Select(d => d.Affaire).ToList();
        var retenus = AffairesOuvertes.DeLaBase(greffe).Select(a => new Dossier(a.Numero, a.Objet, a.Siren, a.Type, a.Statut)).ToList();
        return retenus.Concat(lus.Where(d => retenus.All(r => r.Numero != d.Numero)));
    }

    // ================= Une demande de la base du greffe (lot 48 du plan-78e3a1ea, TRA-005 CA06, 22/12/2026) =================
    //
    // La saisie propose « un n° de demande » : avec le serveur, la palette repondait « Aucun resultat », la recherche ne connaissait que les
    // dossiers. Un numero de demande tape EN ENTIER (« D2635600005 », « d 26356 00005 » : D, l'annee sur deux chiffres, le jour de l'annee sur
    // trois, le rang sur cinq -- serie DMD de la numerotation, docs/reconstruction/numerotation-series.md, NUM-016) est cherche par la route qui
    // lit la fiche d'une demande (TRA-001, RoutesSocleDemandes.Fiche, celle du panneau « Modifier la demande » de l'ecran Demandes). Trouvee,
    // elle est une ligne « dem » de « Mon travail » ; Entree l'ouvre la ou l'ouvre le clic sur une arrivee (OuvrirDemande, PlanTravailVue.cs).
    // Inconnue de la base (404), rien n'est propose : « Aucun resultat ». Sans reponse (panne, refus), le numero est oublie et le retaper relance
    // la recherche. Sans serveur ou sans greffe, rien n'est cherche : la palette est la demonstration, rien n'en est remis avec le serveur (lot 46).

    /// <summary>La derniere recherche de demande partie vers la base : un banc l'attend avant de relire la vue.</summary>
    public Task RechercheDemande { get; private set; } = Task.CompletedTask;

    /// <summary>Ce que la base a rendu pour chaque numero de demande cherche (cle : greffe et numero plie) : sa fiche, ou aucune (inconnue) ;
    /// null tant que sa reponse n'est pas arrivee.</summary>
    private readonly Dictionary<string, FicheDemande[]?> DemandesCherchees = new(StringComparer.Ordinal);

    /// <summary>Le numero de demande tape EN ENTIER, plie (« D2635600005 ») ; null pour tout autre texte, qui ne part pas vers la base.</summary>
    private static string? NumeroDeDemande(string texte)
    {
        var plie = RecherchePalette.Plier(texte);
        return Regex.IsMatch(plie, @"^D\d{10}$") ? plie : null;
    }

    /// <summary>Ce qui est tape part vers la base s'il est un numero de dossier RCS, ou de demande, pas encore cherche.</summary>
    private void ChercherDansLaBase(string texte)
    {
        ChercherDossierRcs(texte);
        ChercherDemande(texte);
    }

    /// <summary>Lance la lecture de la fiche de la demande tapee, si ce n'est pas deja fait.</summary>
    private void ChercherDemande(string texte)
    {
        if (Base() is not (var serveur, var greffe) || NumeroDeDemande(texte) is not { } numero) return;
        var cle = greffe + "|" + numero;
        if (DemandesCherchees.ContainsKey(cle)) return;
        DemandesCherchees[cle] = null;
        RechercheDemande = LireDemandeAsync(serveur, greffe, numero, cle);
    }

    /// <summary>Lit la fiche de la demande, puis rejoue la reponse sur le fil de la page, qui redessine la palette.</summary>
    private async Task LireDemandeAsync(ClientServeur serveur, string greffe, string numero, string cle)
    {
        FicheDemande[]? lues;
        try { lues = [await serveur.EnvoyerAsync<DemandeVisee, FicheDemande>(RoutesSocleDemandes.Pour(RoutesSocleDemandes.Fiche, greffe), new DemandeVisee(numero))]; }
        // 404 : « Demande introuvable dans la base du greffe » (ModuleDemandes.Absente) -- une reponse, retenue : « Aucun resultat ».
        catch (ErreurServeur e) when (e.CodeHttp == 404) { lues = []; }
        catch (Exception e) when (e is ErreurServeur or HttpRequestException or TaskCanceledException) { lues = null; }
        Planifier(() =>
        {
            if (lues is null) DemandesCherchees.Remove(cle);
            else DemandesCherchees[cle] = lues;
        });
    }

    /// <summary>La demande que la base a rendue pour ce qui est tape, vue comme une demande de la palette ; aucune sinon.</summary>
    private IEnumerable<DemandePalette> DemandesTrouvees(string texte)
    {
        if (Base() is not (_, var greffe) || NumeroDeDemande(texte) is not { } numero
            || DemandesCherchees.GetValueOrDefault(greffe + "|" + numero) is not { } lues) return [];
        return lues.Select(f => new DemandePalette(f.Numero, f.Nom, f.Dossier, f.ProcessusLibelle, f.Etat, f.EtatLibelle, f.Creation));
    }

}
