using System.ComponentModel;
using System.Globalization;
using System.Text;
using RigV3.Contrats.EcransGeneres;
using RigV3Desktop.Pont.EcransGeneres;

namespace RigV3Desktop.Pont;

// ============================================================
// LES OUTILS DES ÉCRANS GÉNÉRÉS (lot 5 du plan « Jarvitel agit dans RIG », plan-a1f4ec4b, 18/12/2026) : ce que Jarvitel sait lire
// et écrire sur les écrans décrits en données (Pont/EcransGeneres/, un descripteur par procédure), au nom de l'agent, par le pont
// de ces écrans (Pont/EcranGenere.cs : LignesAsync, FicheAsync, GesteAsync, LotAsync), rien d'autre. Écrans faits main :
// Pont/OutilsJarvitelEcransMain.cs (lot 6) ; commandes web : Pont/OutilsJarvitelCommandesWeb.cs (lot 2).
//
//   ecran-decrire   le descripteur d'un écran : forme, groupes, états, critères, colonnes, paramètres, parties et leurs champs (clé,
//                   type, format), et les GESTES que l'écran offre, avec leur type (ce que la forme envoie, web/src/ecrans/formes/)
//   ecran-chercher  ses lignes : texte et critères, 50 par appel avec « suite » ; « base » ou « demonstration » (exemples), dit tel
//   ecran-fiche     la fiche d'une ligne, champ par champ (clé « Section › Libellé »)
//   ecran-geste     ÉCRIT : un geste de l'écran sur des lignes (ou une création)
//   ecran-lot       ÉCRIT : le même geste sur plusieurs objets, une ligne par objet (les écrans qui se traitent par lot)
//
// ÉCRITURE, en deux temps (Pont/OutilJarvitel.cs ; décision du lot 6, valable pour tout geste généré) :
//   Préparer = les règles de l'écran (le geste qu'il offre, les lignes qu'il laisse cocher, les clés de ses champs), puis le MÊME geste
//              envoyé avec « Vérifier » (GesteEcran.Verifier) : l'écrivain du serveur joue les contrôles de RIG v2 et s'arrête avant
//              sa première écriture (transaction annulée, aucun numéro consommé). Un refus sort en erreur de l'outil avec ses champs,
//              sans carte ; sinon la carte dit « <geste> sur <n> lignes » puis une ligne par objet.
//   Exécuter = ce geste, tel que vérifié, sans « Vérifier » : ce qui a été contrôlé est ce qui est écrit.
// Un écran sans lecteur rend ses EXEMPLES, dits « demonstration » ; sans écrivain (ou sans serveur), un geste le dit et ne prépare
// rien : jamais présenté comme écrit.
// ============================================================

/// <summary>Un champ d'un écran généré, tel que Jarvitel le saisit.</summary>
/// <param name="Cle">La clé de sa valeur dans « valeurs » d'ecran-geste : « Section › Libellé » pour un champ de partie, le libellé pour une
/// colonne, un paramètre ou un critère.</param>
/// <param name="Type">Texte, Zone, Date, Periode, Nombre, Montant, Case, Liste, Tableau, Fichier ou ListeEditable (Pont/EcransGeneres/Descripteur.cs).</param>
/// <param name="Format">Comment l'écrire (le format de Contrats/EcransGeneres/FicheEcran.cs, le même pour lire et pour écrire).</param>
/// <param name="Options">Les valeurs d'une liste ; vide sinon.</param>
/// <param name="Obligatoire">Exigé par la fiche RIG v2.</param>
/// <param name="Colonnes">Les colonnes d'une liste saisie (ListeEditable) ; vide sinon.</param>
public sealed record ChampEcranGenereJarvitel(string Libelle, string Cle, string Type, string Format, string[] Options, bool Obligatoire, string[] Colonnes);

/// <summary>Une partie de l'écran : étape d'une saisie, ou section.</summary>
public sealed record PartieEcranGenereJarvitel(string Titre, string Consigne, bool Obligatoire, ChampEcranGenereJarvitel[] Champs);

/// <summary>Un état des lignes (une tuile de l'écran).</summary>
public sealed record EtatEcranGenereJarvitel(string Code, string Libelle);

/// <summary>Un geste que l'écran offre, tel qu'ecran-geste (ou ecran-lot) le joue.</summary>
/// <param name="Geste">Ce qu'on passe à ecran-geste (« geste ») : le bouton de l'écran.</param>
/// <param name="Type">Le type envoyé à l'écrivain (Contrats/EcransGeneres/GesteEcran.cs, TypeGeste).</param>
/// <param name="Nom">Le nom de geste envoyé avec lui (le geste RIG v2 nommé) ; null sinon.</param>
/// <param name="Vise">Les lignes qu'il vise : aucune (création), une, plusieurs, ou la ligne à copier.</param>
/// <param name="Etats">Les états des lignes qu'il vise ; vide : sans règle d'état.</param>
/// <param name="Question">La question que RIG v2 pose avant de le jouer ; null sinon.</param>
/// <param name="ParLot">Vrai : ecran-lot le joue aussi, une ligne par objet.</param>
public sealed record GesteEcranGenereJarvitel(string Geste, string Type, string? Nom, string Vise, string[] Etats, string? Question, bool ParLot);

/// <summary>Ce que rend « ecran-decrire ».</summary>
/// <param name="Forme">File, Consultation, Fiche, Saisie, Referentiel, Etat, Audience ou Operation.</param>
/// <param name="Criteres">Les critères de recherche (« criteres » d'ecran-chercher, par libellé).</param>
/// <param name="Parties">Les étapes d'une saisie ou les sections, avec leurs champs.</param>
/// <param name="Resultat">Ce qu'une opération montre après son geste ; vide sinon.</param>
public sealed record EcranGenereJarvitel(string Code, string Titre, string Forme, string Sujet, string[] Groupes, EtatEcranGenereJarvitel[] Etats,
                                         string[] Criteres, ChampEcranGenereJarvitel[] Colonnes, ChampEcranGenereJarvitel[] Parametres,
                                         PartieEcranGenereJarvitel[] Parties, PartieEcranGenereJarvitel[] Resultat, GesteEcranGenereJarvitel[] Gestes,
                                         string Resume);

/// <summary>Une ligne d'un écran généré.</summary>
/// <param name="Id">L'identifiant de l'objet (« ids » d'ecran-geste, « id » d'ecran-fiche) ; null pour une ligne d'exemple : rien ne s'y écrit.</param>
/// <param name="Valeurs">Ses cellules, par colonne (référentiels, états) ; vide sinon.</param>
/// <param name="Erreur">Ce que l'agent doit y corriger (la ligne rouge de l'écran) ; null sinon.</param>
public sealed record LigneEcranGenereJarvitel(string? Id, string Nom, string Precisions, string Groupe, string Etat, string EtatLibelle,
                                              IReadOnlyDictionary<string, string> Valeurs, string? Erreur);

/// <summary>Ce que rend « ecran-chercher ».</summary>
/// <param name="Mode">« base » (la base du greffe), « demonstration » (les exemples du descripteur, noms fictifs : aucun serveur, aucun
/// greffe ou aucun lecteur pour cet écran) ou « erreur » (le serveur n'a pas rendu les lignes : <paramref name="Message"/>).</param>
/// <param name="Lues">Le nombre de lignes trouvées (après la recherche), dont <paramref name="Lignes"/> est la tranche.</param>
/// <param name="Suite">Le « debut » de l'appel suivant ; null : plus rien après.</param>
/// <param name="Plafonnees">Les groupes que le serveur a coupés à son plafond : la base en a plus (Message dit combien).</param>
public sealed record LignesEcranGenereJarvitel(string Code, string Titre, string Mode, string? Message, int Lues, int Debut,
                                               LigneEcranGenereJarvitel[] Lignes, int? Suite, string[] Plafonnees, string Resume);

/// <summary>Un champ lu dans une fiche.</summary>
/// <param name="Cle">« Section › Libellé » : la clé de « valeurs » d'ecran-geste.</param>
/// <param name="Modifiable">Vrai : l'écrivain de l'écran sait l'enregistrer.</param>
/// <param name="Colonnes">Une sous-liste : ses colonnes ; vide sinon.</param>
/// <param name="Lignes">Une sous-liste : ses lignes ; vide sinon.</param>
public sealed record ChampFicheGenereJarvitel(string Cle, string Valeur, bool Modifiable, string[] Colonnes, string[][] Lignes);

/// <summary>Ce que rend « ecran-fiche ».</summary>
/// <param name="Mode">« base », « demonstration » (rien à lire : sans serveur, ligne d'exemple, écran sans lecteur de fiche) ou « erreur ».</param>
public sealed record FicheEcranGenereJarvitel(string Code, string Titre, string Id, string Mode, string? Message, string? Nom, bool LectureSeule,
                                              string? Motif, ChampFicheGenereJarvitel[] Champs, string Resume);

/// <summary>Un geste écrit, tel que le serveur l'a rendu.</summary>
/// <param name="Ids">Ce que le geste a écrit (un objet créé porte son nouvel identifiant).</param>
/// <param name="Avertissement">Écrit, mais une suite n'a pas abouti : <paramref name="Message"/> dit quoi faire.</param>
/// <param name="Editions">Les éditions mises dans la file (document, destinataire, file, état).</param>
/// <param name="Ouvre">L'écran que l'écran ouvrirait après lui, sur une fiche ; null sinon.</param>
/// <param name="Fichier">Le fichier que l'écran enregistrerait sur le poste ; null sinon (Jarvitel ne l'enregistre pas).</param>
public sealed record GesteEcranGenereEcrit(string Ecran, string Message, string[] Ids, bool Avertissement, string[] Editions, string? Ouvre, string? Fichier);

/// <summary>Une ligne d'un lot, après l'écriture.</summary>
public sealed record LigneLotGenereEcrite(string Cle, bool Fait, string Message, string[] Ids);

/// <summary>Ce que rend l'exécution d'« ecran-lot » : chaque ligne, écrite ou refusée (chacune dans sa transaction).</summary>
public sealed record LotEcranGenereEcrit(string Ecran, int Ecrites, int Refusees, LigneLotGenereEcrite[] Lignes, string Resume);

public sealed record ParametresDecrireEcranGenere(
    [Description("le code de l'écran généré (ex. PROC_GESTMODEPAIEMENT), donné par l'outil « ecrans »")] string Code);

public sealed record ParametresChercherEcranGenere(
    [Description("le code de l'écran généré")] string Code,
    [Description("le texte du champ de recherche de l'écran")] string? Texte = null,
    [Description("les critères remplis, par libellé (« criteres » d'ecran-decrire) : {\"Type\":\"VI\"}")] Dictionary<string, string>? Criteres = null,
    [Description("seulement les lignes de ce groupe (« groupes » d'ecran-decrire)")] string? Groupe = null,
    [Description("la suite : le rang de la première ligne rendue, « suite » de l'appel précédent ; 0 par défaut")] int Debut = 0,
    [Description("le nombre de lignes rendues, 50 par défaut et au plus")] int Max = OutilsJarvitelEcrans.ParAppel);

public sealed record ParametresFicheEcranGenere(
    [Description("le code de l'écran généré")] string Code,
    [Description("l'id de la ligne (ecran-chercher)")] string Id);

public sealed record ParametresGesteEcranGenere(
    [Description("le code de l'écran généré")] string Code,
    [Description("le geste, tel qu'ecran-decrire le nomme (« Modifier », « Relancer »…)")] string Geste,
    [Description("les id des lignes visées (ecran-chercher) ; aucun pour une création")] string[]? Ids = null,
    [Description("les valeurs saisies, par clé (« cle » des champs d'ecran-decrire) : {\"Libellé\":\"…\", \"Section › Champ\":\"…\"}")]
    Dictionary<string, string>? Valeurs = null);

/// <summary>Une ligne d'ecran-lot : un objet.</summary>
public sealed record LigneLotGenereJarvitel(
    [Description("les id visés par la ligne (une affaire d'audience) ; aucun pour une création")] string[]? Ids = null,
    [Description("les valeurs propres à la ligne, par clé (« Dossier RCS › Numéro de gestion »…)")] Dictionary<string, string>? Valeurs = null);

public sealed record ParametresLotEcranGenere(
    [Description("le code de l'écran généré (une saisie ou une audience qui se traite par lot : « parLot » d'ecran-decrire)")] string Code,
    [Description("le geste (« Créer » pour une saisie, la décision pour une audience), tel qu'ecran-decrire le nomme")] string Geste,
    [Description("les lignes, une par objet : [{\"ids\":[…], \"valeurs\":{…}}], 100 au plus")] LigneLotGenereJarvitel[] Lignes,
    [Description("les valeurs communes, saisies une fois pour tout le lot, par clé")] Dictionary<string, string>? Communes = null);

public static class OutilsJarvitelEcrans
{
    /// <summary>Le serveur de l'agent : <see cref="ClientServeur.Actif"/>. Un banc y pose son serveur en mémoire (décision du lot 2 :
    /// <see cref="ClientServeur.Actif"/> se lit une fois par processus) ; public parce que le banc EcransGeneresBaseCheck n'a pas l'accès
    /// aux membres internes de l'application.</summary>
    public static Func<ClientServeur?> Serveur { get; set; } = () => ClientServeur.Actif;

    /// <summary>Le mode d'une lecture qui ne vient pas de la base (les exemples du descripteur), dit à Autowin comme l'outil « contexte ».</summary>
    public const string Demonstration = "demonstration";

    /// <summary>Le nombre de lignes d'un appel d'ecran-chercher, au plus.</summary>
    public const int ParAppel = 50;

    /// <summary>Le nombre de lignes d'un lot, au plus : la carte en montre une par objet.</summary>
    public const int LignesParLot = 100;

    /// <summary>Le nombre d'objets d'un geste que Préparer nomme par sa fiche quand la liste de l'écran ne les montre pas.</summary>
    private const int FichesNommees = LotGestes.Plafond;

    private const string Fleche = " › ";

    // ============================================================================================================ les outils

    [OutilJarvitel("ecran-decrire", Description = "Écran généré (descripteur de Pont/EcransGeneres/) : sa forme, ses groupes, états, critères, "
        + "colonnes, paramètres, parties et champs (clé, type, format), et les gestes qu'il offre avec leur type. À lire avant ecran-geste.")]
    public static EcranGenereJarvitel Decrire(ParametresDecrireEcranGenere parametres)
    {
        var d = Descripteur(parametres.Code);
        var gestes = GestesDe(d);
        var champs = d.Parties.Sum(p => p.Champs.Length);
        var resume = $"{d.Titre} ({d.Code}), forme {d.Forme} : {d.Groupes.Length} groupe(s), {d.Criteres.Length} critère(s), {d.Colonnes.Length} colonne(s), "
                     + $"{d.Parties.Length} partie(s) et {champs} champ(s). Gestes : "
                     + (gestes.Length == 0 ? "aucun (l'écran n'écrit rien)" : string.Join(", ", gestes.Select(g => $"{g.Libelle} ({g.Type})")))
                     + ". Les lignes : ecran-chercher (« base » si l'écran a un lecteur, sinon ses exemples, « demonstration »).";
        return new EcranGenereJarvitel(
            d.Code, d.Titre, d.Forme.ToString(), d.Sujet, d.Groupes, [.. d.Etats.Select(e => new EtatEcranGenereJarvitel(e.Code, e.Libelle))],
            d.Criteres, [.. d.Colonnes.Select(c => Champ(c, c.Libelle))], [.. d.Parametres.Select(c => Champ(c, c.Libelle)), .. d.SaisiesDeLigne.Select(c => Champ(c, GesteEcran.Cle(c.Libelle, "<id de la ligne>")))],
            [.. d.Parties.Select(Partie)], [.. d.Resultat.Select(Partie)],
            [.. gestes.Select(g => new GesteEcranGenereJarvitel(g.Libelle, g.Type.ToString(), g.Nom, Vise(g.Cible), g.Etats, g.Question, g.ParLot))],
            resume);
    }

    [OutilJarvitel("ecran-chercher", Description = "Écran généré : ses lignes, cherchées par texte et critères (au libellé d'ecran-decrire), 50 par "
        + "appel, « suite » pour les suivantes. Mode « base » (la base du greffe) ou « demonstration » (exemples du descripteur, pas la base).")]
    public static async Task<LignesEcranGenereJarvitel> Chercher(ParametresChercherEcranGenere parametres)
    {
        var d = Descripteur(parametres.Code);
        var criteres = parametres.Criteres ?? [];
        var permis = d.Criteres.Concat(d.Parametres.Select(p => p.Libelle)).ToHashSet(StringComparer.Ordinal);
        var inconnus = criteres.Keys.Where(k => !permis.Contains(k)).ToArray();
        if (inconnus.Length > 0)
            throw new ArgumentException($"{d.Titre} : critère(s) inconnu(s) {Liste(inconnus)}. Ses critères : {(permis.Count == 0 ? "aucun" : Liste([.. permis]))}.");
        if (parametres.Groupe is { Length: > 0 } groupe && !d.Groupes.Contains(groupe))
            throw new ArgumentException($"{d.Titre} : groupe inconnu « {groupe} ». Ses groupes : {Liste(d.Groupes)}.");
        if (parametres.Debut < 0) throw new ArgumentException("« debut » est un rang, 0 ou plus.");
        var max = Math.Clamp(parametres.Max, 1, ParAppel);

        var recherche = new RechercheEcran(parametres.Texte, criteres);
        var (serveur, greffe) = Lecture();
        var vue = await EcranGenere.LignesAsync(serveur, greffe, d.Code, recherche.Vide ? null : recherche);
        // Comme l'écran (web/src/ecrans/formes/commun.tsx, useRecherche) : les groupes que la base a cherchés ne se refiltrent pas ; les autres,
        // et tout l'écran sans lecteur qui cherche, se filtrent ici sur le texte de la ligne, chaque critère rempli devant s'y lire.
        var filtrees = vue.Lignes.Where(l => (parametres.Groupe is not { Length: > 0 } g || l.Groupe == g)
                                             && (vue.Cherchees.Contains(l.Groupe) || Passe(l, recherche))).ToArray();
        var tranche = filtrees.Skip(parametres.Debut).Take(max).ToArray();
        int? suite = parametres.Debut + tranche.Length < filtrees.Length ? parametres.Debut + tranche.Length : null;
        var mode = vue.Mode switch { "base" => "base", "erreur" => "erreur", _ => Demonstration };
        var filtreEcran = !recherche.Vide && vue.Cherchees.Length < d.Groupes.Length
            ? " Recherche appliquée aux lignes lues" + (vue.Recherche ? " pour les groupes que la base ne cherche pas" : " (cet écran ne cherche pas dans la base)") + "."
            : "";
        var resume = mode switch
        {
            "base" => $"{d.Titre}, base du greffe {vue.Greffe} : {filtrees.Length} ligne(s)"
                      + (tranche.Length < filtrees.Length ? $", les lignes {parametres.Debut + 1} à {parametres.Debut + tranche.Length} montrées" : "")
                      + (vue.Vides.Length > 0 ? " — aucune ligne dans la base du greffe" : "") + "."
                      + (vue.Message is { Length: > 0 } plafond ? $" {plafond}" : "") + filtreEcran,
            "erreur" => $"{d.Titre} : rien n'est lu dans la base — {vue.Message} Les {filtrees.Length} ligne(s) rendues sont des exemples du descripteur.",
            _ => $"{d.Titre} : démonstration — {filtrees.Length} ligne(s) d'EXEMPLE du descripteur (noms fictifs), pas la base du greffe : "
                 + (vue.Message ?? (serveur is null ? "aucun serveur." : "cet écran n'a pas de lecteur branché sur la base.")) + filtreEcran,
        };
        return new LignesEcranGenereJarvitel(d.Code, d.Titre, mode, vue.Message, filtrees.Length, parametres.Debut,
                                             [.. tranche.Select(l => Ligne(d, l))], suite, vue.Plafonnees, resume);
    }

    [OutilJarvitel("ecran-fiche", Description = "Écran généré : la fiche d'une ligne (son « id » d'ecran-chercher), champ par champ, clé "
        + "« Section › Libellé » et s'il se modifie. Mode « demonstration » quand rien n'est lu dans la base.")]
    public static async Task<FicheEcranGenereJarvitel> Fiche(ParametresFicheEcranGenere parametres)
    {
        var d = Descripteur(parametres.Code);
        var (serveur, greffe) = Lecture();
        var vue = await EcranGenere.FicheAsync(serveur, greffe, d.Code, d.Groupes.FirstOrDefault() ?? d.Titre, parametres.Id);
        var mode = vue.Mode switch { "base" => "base", "erreur" => "erreur", _ => Demonstration };
        if (vue.Fiche is not { } f)
        {
            var pourquoi = mode == Demonstration ? $"{d.Titre} : démonstration — rien n'est lu dans la base. {vue.Message}" : $"{d.Titre} : la fiche n'est pas lue — {vue.Message}";
            return new FicheEcranGenereJarvitel(d.Code, d.Titre, parametres.Id, mode, vue.Message, null, false, null, [], pourquoi);
        }
        ChampFicheGenereJarvitel[] champs =
        [
            .. f.Sections.SelectMany(s => s.Champs.Select(c => new ChampFicheGenereJarvitel(GesteEcran.Cle(s.Titre, c.Libelle), c.Valeur, c.Modifiable && !f.LectureSeule,
                                                                                          c.Colonnes, c.Lignes))),
        ];
        var resume = $"{d.Titre}, base du greffe {greffe} : fiche de « {f.Nom} » ({f.Id}), {champs.Length} champ(s) dont "
                     + $"{champs.Count(c => c.Modifiable)} modifiable(s)." + (f.LectureSeule ? $" En lecture seule : {f.Motif}" : "");
        return new FicheEcranGenereJarvitel(d.Code, d.Titre, f.Id, "base", null, f.Nom, f.LectureSeule, f.Motif, champs, resume);
    }

    [OutilJarvitel("ecran-geste", Description = "Écran généré : joue un geste de l'écran (« gestes » d'ecran-decrire) sur des lignes, ou une création, "
        + "comme son bouton. Les contrôles de RIG v2 passent d'abord sans rien écrire ; l'agent confirme, puis le geste est écrit à son nom.",
        Ecriture = true, Executer = nameof(ExecuterGesteAsync))]
    public static async Task<PlanEcriture> Geste(ParametresGesteEcranGenere parametres)
    {
        var d = Descripteur(parametres.Code);
        var g = GesteConnu(d, parametres.Geste);
        var ids = (parametres.Ids ?? []).Select(i => i.Trim()).ToArray();
        var valeurs = Valeurs(d, parametres.Valeurs);
        Cibler(d, g, ids);
        var (serveur, greffe) = Ecriture(d);

        var objets = await ObjetsAsync(d, g, serveur, greffe, ids);
        var geste = new GesteEcran(g.Type, ids, valeurs) { Nom = g.Nom };
        var groupe = objets.Select(o => o.Groupe).FirstOrDefault(x => x is not null) ?? d.Groupes.FirstOrDefault() ?? d.Titre;
        var r = await EcranGenere.GesteAsync(serveur, greffe, d.Code, groupe, geste with { Verifier = true });
        Refuser(d, g, r);

        var n = Math.Max(ids.Length, 1);
        List<string> lignes = [.. objets.Select(o => o.Texte)];
        if (valeurs.Count > 0) lignes.Add("Valeurs saisies : " + Saisies(valeurs));
        if (g.Question is { } question) lignes.Add($"La question de RIG v2 avant ce geste : « {Remplir(question, valeurs, objets)} »");
        lignes.AddRange(Controles(r));
        return new PlanEcriture($"{g.Libelle} sur {n} ligne{(n > 1 ? "s" : "")} — {d.Titre}, au nom de {Agent()}", [.. lignes],
                                new GestePrepare(d, serveur, greffe, groupe, geste));
    }

    [OutilJarvitel("ecran-lot", Description = "Écran généré qui se traite par lot (« parLot » d'ecran-decrire : une saisie, une audience) : le même "
        + "geste sur plusieurs objets, une ligne par objet, valeurs communes saisies une fois. Contrôles de RIG v2 d'abord, rien d'écrit ; "
        + "l'agent confirme, puis chaque ligne est écrite dans sa transaction.", Ecriture = true, Executer = nameof(ExecuterLotAsync))]
    public static async Task<PlanEcriture> Lot(ParametresLotEcranGenere parametres)
    {
        var d = Descripteur(parametres.Code);
        var g = GesteConnu(d, parametres.Geste);
        if (!g.ParLot)
            throw new ArgumentException($"{d.Titre} : « {g.Libelle} » ne se joue pas par lot — ecran-geste, un objet à la fois "
                                        + "(seules une saisie ou une audience marquées « parLot » se traitent par lot).");
        if (parametres.Lignes is not { Length: > 0 }) throw new ArgumentException($"{d.Titre} : aucune ligne dans le lot.");
        if (parametres.Lignes.Length > LignesParLot)
            throw new ArgumentException($"{d.Titre} : {parametres.Lignes.Length} lignes, {LignesParLot} au plus par lot — découpe-le.");
        var communes = Valeurs(d, parametres.Communes);
        var lignes = parametres.Lignes.Select((l, k) => (Cle: (k + 1).ToString(CultureInfo.InvariantCulture),
                                                         Ids: (l.Ids ?? []).Select(i => i.Trim()).ToArray(), Valeurs: Valeurs(d, l.Valeurs))).ToArray();
        foreach (var l in lignes) Cibler(d, g, l.Ids, $"ligne {l.Cle} : ");
        var (serveur, greffe) = Ecriture(d);

        var objets = await ObjetsAsync(d, g, serveur, greffe, [.. lignes.SelectMany(l => l.Ids).Distinct(StringComparer.Ordinal)]);
        var groupe = objets.Select(o => o.Groupe).FirstOrDefault(x => x is not null) ?? d.Groupes.FirstOrDefault() ?? d.Titre;
        var lot = new LotGestes(g.Type, communes, [.. lignes.Select(l => new LigneLot(l.Cle, l.Ids, l.Valeurs))])
                  { Nom = g.Nom, Identifiant = EcranGenere.IdentifiantLot(null), Fin = true };
        var verifie = await EcranGenere.LotAsync(serveur, greffe, d.Code, groupe, lot with { Verifier = true });
        var refusees = verifie.Lignes.Where(l => !l.Resultat.ControlesPasses).ToArray();
        if (verifie.Lignes.Any(l => l.Resultat.SansEcrivain)) Refuser(d, g, verifie.Lignes.First(l => l.Resultat.SansEcrivain).Resultat);
        if (refusees.Length > 0)
            throw new InvalidOperationException($"{d.Titre} : les contrôles de RIG v2 refusent {refusees.Length} ligne(s) sur {lignes.Length}, rien n'est écrit — "
                                                + string.Join(" ; ", refusees.Select(l => $"ligne {l.Cle} : {Motif(l.Resultat)}")));

        var parId = objets.ToDictionary(o => o.Id, StringComparer.Ordinal);
        List<string> carte =
        [
            .. lignes.Select(l => $"Ligne {l.Cle} : "
                                  + (l.Ids.Length == 0 ? "un nouvel objet" : string.Join(", ", l.Ids.Select(i => parId.TryGetValue(i, out var o) ? o.Nom : i)))
                                  + (l.Valeurs.Count > 0 ? " — " + Saisies(l.Valeurs) : "") + "."),
        ];
        if (communes.Count > 0) carte.Add("Valeurs communes à tout le lot : " + Saisies(communes));
        carte.Add($"Contrôles de RIG v2 vérifiés par le serveur pour chacune des {lignes.Length} lignes, sans rien écrire.");
        return new PlanEcriture($"{g.Libelle} par lot sur {lignes.Length} ligne{(lignes.Length > 1 ? "s" : "")} — {d.Titre}, au nom de {Agent()}",
                                [.. carte], new LotPrepare(d, serveur, greffe, groupe, lot));
    }

    // ============================================================================================================ exécuter

    /// <summary>Exécuter ecran-geste, après le « Confirmer » de l'agent : le geste vérifié, tel quel, sans « Vérifier ». Un refus du serveur
    /// sort en erreur avec son motif (rien n'est écrit).</summary>
    private static async Task<GesteEcranGenereEcrit> ExecuterGesteAsync(PlanEcriture plan)
    {
        var p = (GestePrepare)plan.Donnees!;
        var r = await EcranGenere.GesteAsync(p.Serveur, p.Greffe, p.Ecran.Code, p.Groupe, p.Geste);
        if (!r.Fait) throw new InvalidOperationException($"{p.Ecran.Titre} : {Motif(r)}");
        return new GesteEcranGenereEcrit(p.Ecran.Titre, r.Message, r.Ids, r.Avertissement,
                                         [.. r.Editions.Select(e => $"{e.Document} — {e.Destinataire} ({(e.File.Length == 0 ? "édition immédiate" : e.File)}, {e.Etat})")],
                                         r.Ouvrir is { } o ? $"{o.Code} sur « {o.Nom} » ({o.Id})" : null,
                                         r.Fichier is { } f ? $"{f.Nom} : l'écran l'enregistre sur le poste de l'agent ; Jarvitel ne l'enregistre pas" : null);
    }

    /// <summary>Exécuter ecran-lot, après le « Confirmer » de l'agent : le lot vérifié, sans « Vérifier », chaque ligne dans sa transaction.
    /// Aucune ligne écrite : erreur, avec les motifs. Sinon chaque ligne dit ce qu'elle a donné (une ligne refusée n'annule pas les autres).</summary>
    private static async Task<LotEcranGenereEcrit> ExecuterLotAsync(PlanEcriture plan)
    {
        var p = (LotPrepare)plan.Donnees!;
        var r = await EcranGenere.LotAsync(p.Serveur, p.Greffe, p.Ecran.Code, p.Groupe, p.Lot);
        var ecrites = r.Lignes.Count(l => l.Resultat.Fait);
        if (ecrites == 0)
            throw new InvalidOperationException($"{p.Ecran.Titre} : aucune ligne écrite — "
                                                + string.Join(" ; ", r.Lignes.Select(l => $"ligne {l.Cle} : {Motif(l.Resultat)}")));
        var refusees = r.Lignes.Length - ecrites;
        return new LotEcranGenereEcrit(p.Ecran.Titre, ecrites, refusees,
                                       [.. r.Lignes.Select(l => new LigneLotGenereEcrite(l.Cle, l.Resultat.Fait, l.Resultat.Fait ? l.Resultat.Message : Motif(l.Resultat), l.Resultat.Ids))],
                                       $"{p.Ecran.Titre} : {ecrites} ligne(s) écrite(s)" + (refusees > 0 ? $", {refusees} refusée(s) (rien d'écrit pour elles)" : "") + ".");
    }

    // ============================================================================================================ les gestes de l'écran

    /// <summary>Ce qu'un geste vise : aucune ligne (une création), une ligne, plusieurs lignes cochées, ou la ligne à copier.</summary>
    private enum Cible { Creation, Une, Plusieurs, Copie }

    private sealed record Connu(string Libelle, TypeGeste Type, string? Nom, Cible Cible, string[] Etats, string? Question, bool ParLot);

    /// <summary>
    /// Les gestes qu'offre l'écran de la forme du descripteur, tels que sa forme les envoie (web/src/ecrans/formes/) : le geste par défaut
    /// d'une liste est son bouton Valider (commun.tsx, gestesDe) ; une File coche les lignes à faire et en cours, ou les états que son geste
    /// déclare (gesteVaut) ; une Saisie et une Audience « parLot » se traitent aussi par lot (EcranGenere.LotAsync).
    /// </summary>
    private static Connu[] GestesDe(DescripteurEcran d)
    {
        string[] nommes = d.Gestes.Length > 0 ? d.Gestes : [d.Valider];
        string[] AFaireEnCours = ["AFaire", "EnCours"];
        IEnumerable<Connu> gestes = d.Forme switch
        {
            FormeEcran.File =>
                nommes.Select(g => new Connu(g, TypeGeste.Agir, g, Cible.Plusieurs, d.EtatsGestes.TryGetValue(g, out var e) ? e : AFaireEnCours,
                                             d.Confirmations.GetValueOrDefault(g), false))
                      .Concat(d.GesteAjout is { } ajout ? [new Connu(ajout, TypeGeste.Ajouter, ajout, Cible.Creation, [], null, false)] : []),
            FormeEcran.Consultation => d.Gestes.Select(g => new Connu(g, TypeGeste.Agir, g, Cible.Une, [], null, false)),
            FormeEcran.Fiche =>
                [new Connu("Enregistrer", TypeGeste.Enregistrer, null, Cible.Une, AFaireEnCours, null, false),
                 .. d.Gestes.Select(g => new Connu(g, TypeGeste.Enregistrer, g, Cible.Une, AFaireEnCours, null, false))],
            FormeEcran.Saisie => [new Connu("Créer", TypeGeste.Creer, null, Cible.Creation, [], null, d.ParLot)],
            FormeEcran.Referentiel =>
                (d.Ajout ? [new Connu("Ajouter", TypeGeste.Ajouter, null, Cible.Creation, [], null, false)] : Array.Empty<Connu>())
                .Append(new Connu("Modifier", TypeGeste.Modifier, null, Cible.Une, [], null, false))
                .Concat(d.Suppression ? [new Connu("Supprimer", TypeGeste.Supprimer, null, Cible.Une, [], null, false)] : [])
                .Concat(d.Duplication ? [new Connu("Dupliquer", TypeGeste.Ajouter, null, Cible.Copie, [], null, false)] : [])
                .Concat(d.Gestes.Select(g => new Connu(g, TypeGeste.Agir, g, Cible.Une, [], null, false))),
            FormeEcran.Etat => nommes.Select(g => new Connu(g, TypeGeste.Agir, g, Cible.Plusieurs, [], null, false)),
            FormeEcran.Audience => nommes.Select(g => new Connu(g, TypeGeste.Decider, g, Cible.Plusieurs, AFaireEnCours, null, d.ParLot)),
            FormeEcran.Operation when d.ObjetUnique => [new Connu(d.Valider, TypeGeste.Confirmer, d.Valider, Cible.Une, [], null, false)],
            FormeEcran.Operation => nommes.Select(g => new Connu(g, TypeGeste.Confirmer, g, Cible.Plusieurs, [], null, false)),
            _ => [],
        };
        // Deux gestes de même bouton (un geste nommé « Dupliquer » et la copie de ligne d'un référentiel) : le second porte son type.
        var vus = new HashSet<string>(StringComparer.Ordinal);
        return [.. gestes.Select(g => vus.Add(g.Libelle) ? g : g with { Libelle = $"{g.Libelle} ({g.Type})" })];
    }

    private static Connu GesteConnu(DescripteurEcran d, string geste)
    {
        var gestes = GestesDe(d);
        return gestes.FirstOrDefault(g => g.Libelle.Equals(geste.Trim(), StringComparison.OrdinalIgnoreCase))
               ?? throw new ArgumentException(gestes.Length == 0
                   ? $"{d.Titre} n'offre aucun geste : l'écran n'écrit rien."
                   : $"{d.Titre} n'offre pas le geste « {geste} ». Ses gestes : {Liste([.. gestes.Select(g => g.Libelle)])}.");
    }

    private static string Vise(Cible c) => c switch
    {
        Cible.Creation => "aucune ligne : crée un objet (ids vide)",
        Cible.Une => "une ligne (ids : [son id])",
        Cible.Plusieurs => "les lignes cochées (ids : leurs id, au moins un)",
        _ => "la ligne à copier (ids : [son id]) : crée sa copie avec les valeurs saisies",
    };

    /// <summary>Les ids qu'un geste vise, au nombre que l'écran permet (un geste sur une ligne en a un, une création aucun).</summary>
    private static void Cibler(DescripteurEcran d, Connu g, string[] ids, string ou = "")
    {
        if (ids.Any(string.IsNullOrWhiteSpace)) throw new ArgumentException($"{d.Titre} : {ou}un id vide.");
        if (ids.Distinct(StringComparer.Ordinal).Count() != ids.Length) throw new ArgumentException($"{d.Titre} : {ou}une ligne est visée deux fois.");
        var faute = g.Cible switch
        {
            Cible.Creation when ids.Length > 0 => "crée un objet : aucun id",
            Cible.Une or Cible.Copie when ids.Length != 1 => "vise UNE ligne : un seul id",
            Cible.Plusieurs when ids.Length == 0 => "vise des lignes : au moins un id (ecran-chercher les donne)",
            _ => null,
        };
        if (faute is not null) throw new ArgumentException($"{d.Titre} : {ou}« {g.Libelle} » {faute}.");
    }

    /// <summary>Les valeurs saisies, aux clés que l'écran connaît (champs de ses parties « Section › Libellé », colonnes, paramètres,
    /// critères) : une clé inconnue (faute de frappe) serait ignorée par l'écrivain alors que la carte la montrerait écrite.</summary>
    private static Dictionary<string, string> Valeurs(DescripteurEcran d, Dictionary<string, string>? valeurs)
    {
        if (valeurs is not { Count: > 0 }) return new(StringComparer.Ordinal);
        var cles = Cles(d);
        var inconnues = valeurs.Keys.Where(k => !cles.Contains(k) && !d.SaisiesDeLigne.Any(c => k.StartsWith(GesteEcran.Cle(c.Libelle, ""), StringComparison.Ordinal))).ToArray();
        if (inconnues.Length > 0)
            throw new ArgumentException($"{d.Titre} : clé(s) inconnue(s) {Liste(inconnues)} — les clés sont les « cle » des champs d'ecran-decrire "
                                        + $"(« Section › Libellé » pour un champ de partie, le libellé pour une colonne ou un paramètre).");
        return new(valeurs, StringComparer.Ordinal);
    }

    private static HashSet<string> Cles(DescripteurEcran d)
    {
        var cles = new HashSet<string>(StringComparer.Ordinal);
        foreach (var p in d.Parties.Concat(d.Resultat))
        foreach (var c in p.Champs) cles.Add(GesteEcran.Cle(p.Titre, c.Libelle));
        foreach (var c in d.Colonnes.Concat(d.Parametres)) cles.Add(c.Libelle);
        foreach (var c in d.Criteres) cles.Add(c);
        return cles;
    }

    // ============================================================================================================ préparer

    /// <summary>Un objet visé, nommé pour la carte : sa ligne de l'écran, sinon sa fiche, sinon son id seul.</summary>
    private sealed record Objet(string Id, string Nom, string Texte, string? Groupe);

    /// <summary>
    /// Les objets visés, nommés comme l'écran les montre (une ligne de la carte par objet). Une ligne que l'écran ne laisse pas cocher est
    /// refusée avant tout envoi : rouge (ce qu'il faut y corriger), ou dans un état que le geste ne vise pas. Une ligne que la liste ne
    /// montre pas (au-delà du plafond, ou trouvée par une recherche) est nommée par sa fiche ; le « Vérifier » du serveur juge.
    /// </summary>
    private static async Task<Objet[]> ObjetsAsync(DescripteurEcran d, Connu g, ClientServeur serveur, string greffe, string[] ids)
    {
        if (ids.Length == 0)
            return g.Cible == Cible.Creation ? [new Objet("", "un nouvel objet", $"Un nouvel objet dans « {d.Titre} ».", null)] : [];
        var vue = await EcranGenere.LignesAsync(serveur, greffe, d.Code);
        var parId = vue.Mode == "base"
            ? vue.Lignes.Where(l => l.Id is not null).GroupBy(l => l.Id!, StringComparer.Ordinal).ToDictionary(x => x.Key, x => x.First(), StringComparer.Ordinal)
            : [];
        var objets = new List<Objet>(ids.Length);
        var parFiche = 0;
        foreach (var id in ids)
        {
            if (parId.TryGetValue(id, out var l))
            {
                if (g.Cible == Cible.Plusieurs && l.Erreur is { Length: > 0 } erreur)
                    throw new ArgumentException($"{d.Titre} : « {l.Nom} » ({id}) est en rouge, l'écran ne la coche pas — {erreur}");
                if (g.Etats.Length > 0 && !g.Etats.Contains(l.Etat))
                    throw new ArgumentException($"{d.Titre} : « {g.Libelle} » ne vise pas « {l.Nom} » ({id}), à l'état « {EtatLibelle(d, l.Etat)} » "
                                                + $"(il vise : {Liste([.. g.Etats.Select(e => EtatLibelle(d, e))])}).");
                var copie = g.Cible == Cible.Copie ? "Copie de " : "";
                objets.Add(new Objet(id, l.Nom, $"{copie}{l.Nom} ({id})" + (l.Precisions.Length > 0 ? $" — {l.Precisions}" : "") + ".", l.Groupe));
                continue;
            }
            var fiche = parFiche++ < FichesNommees ? await EcranGenere.FicheAsync(serveur, greffe, d.Code, d.Groupes.FirstOrDefault() ?? d.Titre, id) : null;
            objets.Add(fiche?.Fiche is { } f
                ? new Objet(id, f.Nom, $"{f.Nom} ({id}) — hors des lignes que l'écran montre, nommée par sa fiche.", null)
                : new Objet(id, id, $"{id} — ni dans les lignes que l'écran montre, ni relue par sa fiche : le serveur la contrôle.", null));
        }
        return [.. objets];
    }

    /// <summary>Le « Vérifier » refusé : sans écrivain (démonstration) ou un contrôle de RIG v2 ; l'erreur de l'outil porte le motif, aucune carte.</summary>
    private static void Refuser(DescripteurEcran d, Connu g, ResultatGeste r)
    {
        if (r.SansEcrivain)
            throw new InvalidOperationException($"{d.Titre} : démonstration — aucun écrivain ne joue « {g.Libelle} » sur cet écran ({r.Message}). "
                                                + "Rien n'est écrit, et rien ne le serait.");
        if (!r.ControlesPasses) throw new InvalidOperationException($"{d.Titre} : {Motif(r)}");
    }

    /// <summary>Les lignes de fin de carte : les contrôles passés, et ce que RIG v2 a calculé au « Vérifier » (articles d'une facture...).</summary>
    private static IEnumerable<string> Controles(ResultatGeste r)
        => [$"Contrôles de RIG v2 vérifiés par le serveur, sans rien écrire : {r.Message}",
            .. r.Propositions.Select(p => $"Calculé par RIG v2 : {p.Key} = {p.Value.Replace("\n", " ; ", StringComparison.Ordinal)}")];

    /// <summary>La question de RIG v2, remplie comme l'écran la remplit (FormeFile.tsx, questionDe) : {lignes} les objets, {Libellé} une saisie.</summary>
    private static string Remplir(string question, IReadOnlyDictionary<string, string> valeurs, Objet[] objets)
    {
        var texte = new StringBuilder(question);
        texte.Replace("{lignes}", string.Join(", ", objets.Select(o => o.Nom)));
        foreach (var (cle, valeur) in valeurs) texte.Replace("{" + cle + "}", valeur);
        return texte.ToString().Trim();
    }

    // ============================================================================================================ le serveur, les vues

    private static DescripteurEcran Descripteur(string code)
        => CatalogueGenere.Descripteur(code.Trim())
           ?? throw new ArgumentException($"« {code} » n'est pas un écran généré : l'outil « ecrans » donne les codes ; les écrans faits main ont "
                                          + "leurs propres outils (« ecrans-main »), les commandes web aussi.");

    /// <summary>Une lecture : le serveur de l'agent, ou aucun (les exemples du descripteur, dits « demonstration »).</summary>
    private static (ClientServeur? Serveur, string? Greffe) Lecture() => (Serveur(), SessionAgent.CodeGreffe);

    /// <summary>Une écriture : il lui faut la base d'un greffe ; sans serveur, l'écran est en démonstration et rien ne s'écrit.</summary>
    private static (ClientServeur Serveur, string Greffe) Ecriture(DescripteurEcran d)
        => (Serveur() ?? throw new InvalidOperationException(
                $"{d.Titre} : démonstration — RIG n'est branché sur la base d'aucun greffe (aucun serveur) : rien ne peut y être écrit."),
            SessionAgent.CodeGreffe is { Length: > 0 } g ? g
                : throw new InvalidOperationException($"{d.Titre} : aucun greffe n'est ouvert dans l'application de l'agent : rien ne peut être écrit."));

    private static string Agent() => SessionAgent.NomAgent ?? "l'agent";

    private static LigneEcranGenereJarvitel Ligne(DescripteurEcran d, LigneEcran l)
    {
        var cellules = new Dictionary<string, string>(StringComparer.Ordinal);
        for (var i = 0; i < Math.Min(d.Colonnes.Length, l.Valeurs.Length); i++) cellules[d.Colonnes[i].Libelle] = l.Valeurs[i];
        return new LigneEcranGenereJarvitel(l.Id, l.Nom, l.Precisions, l.Groupe, l.Etat, EtatLibelle(d, l.Etat), cellules, l.Erreur);
    }

    private static string EtatLibelle(DescripteurEcran d, string etat) => d.Etats.FirstOrDefault(e => e.Code == etat)?.Libelle ?? etat;

    /// <summary>La recherche de l'écran sur une ligne qu'il a déjà (commun.tsx : useRecherche, passeCriteres, texteLigne) : le texte, et
    /// chaque critère rempli, se lisent dans le nom, les précisions, le groupe et les cellules, sans casse ni accents.</summary>
    private static bool Passe(LigneEcran l, RechercheEcran r)
    {
        var texte = Normaliser(string.Join(' ', [l.Nom, l.Precisions, l.Groupe, .. l.Valeurs]));
        return (string.IsNullOrWhiteSpace(r.Texte) || texte.Contains(Normaliser(r.Texte.Trim()), StringComparison.Ordinal))
               && r.Criteres.Values.All(v => string.IsNullOrWhiteSpace(v) || texte.Contains(Normaliser(v.Trim()), StringComparison.Ordinal));
    }

    private static string Normaliser(string texte)
    {
        var decompose = texte.ToLowerInvariant().Normalize(NormalizationForm.FormD);
        var sb = new StringBuilder(decompose.Length);
        foreach (var c in decompose)
            if (CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark) sb.Append(c);
        return sb.ToString();
    }

    private static ChampEcranGenereJarvitel Champ(ChampEcran c, string cle)
        => new(c.Libelle, cle, c.Type.ToString(), Format(c.Type), c.Options, c.Obligatoire, c.Colonnes);

    private static PartieEcranGenereJarvitel Partie(MarcheEcran p)
        => new(p.Titre, p.Consigne, p.Obligatoire, [.. p.Champs.Select(c => Champ(c, GesteEcran.Cle(p.Titre, c.Libelle)))]);

    /// <summary>Le format d'une valeur, le même pour lire et pour écrire (en-tête de Contrats/EcransGeneres/FicheEcran.cs ; une période
    /// « du|au », web/src/ecrans/formes/commun.tsx).</summary>
    private static string Format(TypeChamp type) => type switch
    {
        TypeChamp.Date => "AAAA-MM-JJ",
        TypeChamp.Periode => "AAAA-MM-JJ|AAAA-MM-JJ (du|au)",
        TypeChamp.Nombre or TypeChamp.Montant => "nombre en écriture invariante (180.00)",
        TypeChamp.Case => "« oui » (cochée) ou vide",
        TypeChamp.Liste => "une des options, telle quelle",
        TypeChamp.Tableau => "sous-liste lue avec l'objet : ne se saisit pas",
        TypeChamp.Client => "abrégé d'un client du greffe, en compte ou divers",
        TypeChamp.Fichier => "nom|contenu en base64 (un fichier du poste)",
        TypeChamp.ListeEditable => "tableau JSON d'objets, une clé par colonne (et « id » pour une ligne déjà enregistrée)",
        _ => "texte",
    };

    private static string Saisies(IReadOnlyDictionary<string, string> valeurs)
        => string.Join(" ; ", valeurs.Select(v => $"{v.Key} = {(v.Value.Length == 0 ? "(vide)" : v.Value.Replace("\n", " / ", StringComparison.Ordinal))}"));

    /// <summary>Le motif d'un refus, avec les champs et les lignes que l'écran mettrait en rouge.</summary>
    private static string Motif(ResultatGeste r)
        => r.SansEcrivain ? $"{r.Message} (démonstration : rien n'est écrit)"
         : r.Erreurs.Length == 0 ? r.Message
         : r.Message + " — " + string.Join(" ; ", r.Erreurs.Select(e => e.Id is { } id ? $"ligne {id} : {e.Message}" : $"{e.Champ} : {e.Message}"));

    private static string Liste(string[] noms) => string.Join(", ", noms.Select(n => $"« {n} »"));

    /// <summary>Un geste préparé : l'écran, le serveur et le greffe de l'agent, le geste tel que vérifié. Reste dans l'application.</summary>
    private sealed record GestePrepare(DescripteurEcran Ecran, ClientServeur Serveur, string Greffe, string Groupe, GesteEcran Geste);

    /// <summary>Un lot préparé, tel que vérifié (même identifiant de lot à l'exécution).</summary>
    private sealed record LotPrepare(DescripteurEcran Ecran, ClientServeur Serveur, string Greffe, string Groupe, LotGestes Lot);
}
