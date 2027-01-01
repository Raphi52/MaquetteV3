using System.Globalization;
using System.Text;
using System.Text.Json.Serialization;

namespace RigV3Desktop.Pont.EcransGeneres;

// ============================================================
// LE DESCRIPTEUR D'UN ECRAN GENERIQUE (plan « les 125 ecrans manquants du menu, au
// style Commandes web », lot 1, 23/11/2026).
//
// Une procedure du menu qui n'a pas son ecran a part est decrite ICI, en donnees :
// web/src/ecrans/EcranGenere.tsx la met en page, et la branche par defaut de
// web/src/plan/Aiguillage.tsx la lui passe. Aucun ecran React par procedure. La vue de
// procedure (Pont/PlanTravailVue.cs) le porte.
//
// LA FORME (plan « RIG v3 100 % fonctionnel », lot 1, 25/11/2026). Jusque-la, toutes les
// procedures etaient mises en page en ESCALIER (tuiles, etapes « Terminer l'etape »,
// Valider n/m) : une recherche, une table de reglage ou un journal aussi -- Raphael, sur
// « Corriger une affaire » : absurde pour corriger une fiche. Chaque descripteur porte
// desormais sa FORME (FormeEcran), choisie d'apres le role de sa fiche RIG v2 ; l'ecran
// a un composant par forme (web/src/ecrans/formes/), EcranGenere.tsx n'est plus que
// l'aiguilleur. Seule la forme Saisie se fait en etapes (Marches) ; les autres posent leurs
// parties en SECTIONS (meme record, sans ordre a franchir). Operation enchaine ses trois
// temps fixes (choisir, voir les consequences, confirmer) sur ses sections.
//
// Une procedure = un descripteur, range dans le fichier de SON verbe du menu
// (Pont/EcransGeneres/Ouvrir.cs...). CatalogueGenere le trouve par reflexion : aucune
// liste partagee a editer.
//
// Le contenu est FONDE sur la fiche RIG v2 de la procedure (proc_<code>.md, « Detail
// OPE » faisant foi) : les etapes ou sections sont ses parties, les consignes ses regles,
// les champs ceux qu'elle nomme. Les lignes sont une demonstration ANONYME (noms fictifs),
// jamais de donnees reelles. Branche sur le serveur, l'ecran les remplace par celles de
// la base du greffe quand la procedure a un lecteur (Serveur/Socle/EcransGeneres/
// LecteurEcran.cs, pont : Pont/EcranGenere.cs) ; sinon il les garde, marquees « exemple ».
//
// Conventions que l'ecran et le banc tests/EcransGeneresCheck tiennent :
//   - trois etats portent les gestes : AFaire, EnCours, Validee (EtatsEcran.Trois) ;
//     les autres etats (EnAttente, Rejetee...) sont figes : aucun geste sur la ligne ;
//   - AFaire : aucune partie franchie ; EnCours : au moins une ; Validee : toutes les
//     parties OBLIGATOIRES franchies (les parties : Marches, ou Sections sans etapes) ;
//   - le titre est le libelle du menu, tel quel ;
//   - un descripteur est celui d'UNE procedure : les ecrans reunis par geste, fabriques a partir
//     de plusieurs (24/11/2026), sont retires avec le catalogue par gestes le 02/12/2026.
// ============================================================

/// <summary>La forme d'interface d'un ecran : ce que l'agent y FAIT. Une par descripteur, choisie
/// d'apres le role de la fiche RIG v2 de la procedure ; un composant React par forme
/// (web/src/ecrans/formes/Forme&lt;Nom&gt;.tsx).</summary>
[JsonConverter(typeof(JsonStringEnumConverter<FormeEcran>))]
public enum FormeEcran
{
    /// <summary>File de travail : liste a etats (tuiles qui filtrent), cases a cocher, actions en lot.
    /// Relances, injonctions, rejets, retours, files d'edition et d'impression, surveillances.</summary>
    File = 1,
    /// <summary>Criteres, resultats, fiche en lecture seule par sections. Les ecrans « Trouver ».</summary>
    Consultation,
    /// <summary>Retrouver un objet, le corriger dans un formulaire par sections, Enregistrer ou Annuler.</summary>
    Fiche,
    /// <summary>Formulaire de creation, en etapes aux vrais champs, puis Creer.</summary>
    Saisie,
    /// <summary>Grille editable : ajouter, modifier en ligne, supprimer, rechercher. Tables de reglage.</summary>
    Referentiel,
    /// <summary>Parametres (periode...), tableau de resultats et totaux, Imprimer ou Exporter.</summary>
    Etat,
    /// <summary>Choisir une audience, les affaires au role, un geste par affaire, imprimer le role.</summary>
    Audience,
    /// <summary>Geste ponctuel sur un ou deux objets : choisir, voir les consequences, confirmer.</summary>
    Operation,
}

/// <summary>Le type d'un champ : ce que l'ecran pose pour le saisir ou l'afficher.</summary>
[JsonConverter(typeof(JsonStringEnumConverter<TypeChamp>))]
public enum TypeChamp
{
    /// <summary>Une ligne de texte.</summary>
    Texte,
    /// <summary>Un texte long (note, motif, commentaire, mention).</summary>
    Zone,
    Date,
    /// <summary>Deux dates : du, au.</summary>
    Periode,
    Nombre,
    Montant,
    /// <summary>Une case a cocher (oui / non).</summary>
    Case,
    /// <summary>Un choix parmi <see cref="ChampEcran.Options"/> (les valeurs citees par la fiche).</summary>
    Liste,
    /// <summary>Une sous-liste (les parties, les evenements...) : lue avec l'objet, pas une saisie d'une ligne.</summary>
    Tableau,
    /// <summary>Un FICHIER du poste, choisi par l'agent comme dans la boite « Ouvrir » de RIG v2 : l'ecran envoie « nom|contenu en base64 »
    /// (web/src/ecrans/formes/commun.tsx, ChampSaisie). « Importer un nouveau fichier » de PROC_INTEGCREANCE (OPE_INTEGRER_INTEGCREANCE.cs:
    /// 254-260). Lot 8 du plan-0b5d53ce (03/12/2026).</summary>
    Fichier,
    /// <summary>Une liste de lignes SAISIE (les contacts d'un client, frmClient.frm « Informations Contacts ») : une ligne par personne, ses
    /// colonnes dans <see cref="ChampEcran.Colonnes"/>. L'ecran envoie un tableau JSON d'objets, une cle par colonne (son titre) et « id »
    /// pour une ligne deja enregistree ; la ligne retiree disparait. Lot 21 du plan-0b5d53ce (07/12/2026) : manque du socle, ajoute ici.</summary>
    ListeEditable,
    /// <summary>Un CLIENT EN COMPTE du greffe : l'agent le cherche et le lit par son nom, la saisie garde son abrege, que lit FacturationV2 (web/src/ecrans/endettement/Personnes.tsx,
    /// ChoixClient). Controle final du plan-502d009e (31/12/2026) : en Texte, le champ montrait l'abrege que « Verifier » y posait.</summary>
    Client,
}

/// <summary>Un champ nomme par la fiche RIG v2 : son libelle, son type, et les valeurs d'une liste.
/// Un libelle seul (« Nom courant ») se convertit en champ : son type se deduit du libelle par
/// <see cref="Deviner"/> ; les cases, listes et sous-listes se declarent par <see cref="Champ"/>.</summary>
public sealed record ChampEcran(string Libelle, TypeChamp Type = TypeChamp.Texte)
{
    /// <summary>Les valeurs d'une <see cref="TypeChamp.Liste"/>, dans l'ordre de la fiche ; vide sinon.</summary>
    public string[] Options { get; init; } = [];

    /// <summary>Les titres des colonnes d'une <see cref="TypeChamp.ListeEditable"/>, dans l'ordre ; vide sinon.</summary>
    public string[] Colonnes { get; init; } = [];

    /// <summary>Ce qu'une ligne DEJA INSCRITE au dossier peut remplir dans cette <see cref="TypeChamp.ListeEditable"/> (lot 16 du plan-30d57fd7) : l'ecran montre les inscrits de chaque
    /// source, l'agent dit ce qui arrive a chacun (web/src/ecrans/formes/InscritsDuDossier.tsx). Vide : une liste que l'agent remplit seul.</summary>
    public GesteInscrit[] Inscrits { get; init; } = [];

    /// <summary>La colonne dont la valeur dit quelle case de l'etape une ligne neuve coche (« Fonction » : un gerant coche « Modification des dirigeants », un associe la sienne ; ChoixEcran.Listes, « cases ») ; null : aucune.</summary>
    public string? CocheSelon { get; init; }

    /// <summary>Le bouton qui ajoute une ligne a cette liste (« Ajouter un dirigeant ») ; null : « Ajouter une ligne », absent quand toutes ses lignes viennent des <see cref="Inscrits"/>.</summary>
    public string? Ajouter { get; init; }

    /// <summary>Ce qu'une ligne ajoutee par ce bouton porte deja (« Évènements » = « OETSC »).</summary>
    public IReadOnlyDictionary<string, string> LigneNeuve { get; init; } = new Dictionary<string, string>();

    /// <summary>Les colonnes rarement remplies : repliees sous « Plus de champs », sauf celles qui ont une valeur.</summary>
    public string[] ColonnesEnPlus { get; init; } = [];

    /// <summary>Les colonnes qui sont une case a cocher ; sa cellule vaut « oui » ou rien, sans que le titre de la colonne le dise.</summary>
    public string[] ColonnesCases { get; init; } = [];

    /// <summary>Plusieurs codes de la liste, separes par des virgules : ce champ, ou ces colonnes d'une liste editable.</summary>
    public bool Plusieurs { get; init; }
    public string[] ColonnesPlusieurs { get; init; } = [];

    /// <summary>La liste de codes de chaque colonne d'une <see cref="TypeChamp.ListeEditable"/>, par titre de colonne (ChoixEcran.Listes) : l'agent choisit un libelle, le code reste accepte.</summary>
    public IReadOnlyDictionary<string, string> ListesColonnes { get; init; } = new Dictionary<string, string>();

    /// <summary>La liste de codes d'un champ de texte (ChoixEcran.Listes) ; null : un texte libre.</summary>
    public string? ListeDeCodes { get; init; }

    /// <summary>Un champ que la fiche RIG v2 ne MONTRE que quand une case de SA section est cochee : le libelle de cette case ;
    /// null sinon. La case decochee, le champ disparait et se vide, comme dans la V2. PROC_GTABREF, un etat de PC : « Résolution du
    /// plan » sous « Ouverture », « Code clôture » sous « Résolution du plan » (OPE_AFFICHE_SQLBASE_PC_ETAT.cs:135-156).</summary>
    public string? VisibleSi { get; init; }

    /// <summary>Un champ que la fiche RIG v2 BLOQUE (montre sans le laisser changer) quand une case de SA section est cochee : le
    /// libelle de cette case ; null sinon. PROC_GTABREF : « À sauver » sous « Mise à jour de la PC » (OPE_AFFICHE_SQLBASE_PC_ETAT.cs:116-119).</summary>
    // fix-ok: controle final du lot 14 (27/11/2026, 4e reprise) -- la grille montrait et laissait saisir ces trois champs en toutes
    // circonstances, faute de toute regle d'affichage dans le descripteur ; ReferentielParGroupe.test.tsx est rouge (3 tests) sans elles.
    public string? BloqueSi { get; init; }

    /// <summary>Vrai : la fiche RIG v2 exige ce champ (MetierObligatoire) -- l'ecran le met en rouge, « « Libelle » est obligatoire. », s'il
    /// est vide AVANT d'envoyer le geste (web/src/ecrans/formes/commun.tsx, controleChamp), comme l'ecrivain le refuserait. PROC_MMA : le type
    /// et le texte de la mention (OPE_MENTION_MARGINALE.Designer.cs:85, :97). A distinguer de <see cref="MarcheEcran.Obligatoire"/> (au
    /// moins un champ de la section). Lot 1 du plan-0b5d53ce (03/12/2026).</summary>
    public bool Obligatoire { get; init; }

    /// <summary>Le meme champ, exige par la fiche RIG v2 (<see cref="Obligatoire"/>).</summary>
    public ChampEcran Requis() => this with { Obligatoire = true };

    /// <summary>Vrai : une COLONNE Montant ou Nombre d'un Etat qui ne s'additionne pas (une moyenne, un maximum, un minimum) -- le bas de la
    /// grille ne la totalise pas (web/src/ecrans/formes/FormeEtat.tsx). Statistiques d'Expresso (PROC_STATS) affichait « Total moyenne » et
    /// « Total plus gros ». Repasse du lot 46 du plan-0b5d53ce (11/12/2026, demande du chef).</summary>
    public bool SansTotal { get; init; }

    /// <summary>La meme colonne, sans total au bas de la grille (<see cref="SansTotal"/>).</summary>
    public ChampEcran NonTotalise() => this with { SansTotal = true };

    /// <summary>Une CASE qui, cochee, decoche au clic ces cases de SA section ; null sinon. PROC_GTABREF, un etat de PC : ouverture,
    /// cloture, conversion LJ et extension s'excluent (OPE_AFFICHE_SQLBASE_PC_ETAT.cs:89-108).</summary>
    // fix-ok: controle final du lot 14 (27/11/2026, 5e reprise) -- cocher Cloture laissait Ouverture cochee a l'ecran, faute de
    // regle d'exclusion dans le descripteur ; ReferentielParGroupe.test.tsx rouge sans elle.
    public string[]? Exclut { get; init; }

    public static implicit operator ChampEcran(string libelle) => new(libelle, Deviner(libelle));

    /// <summary>Le type qu'annonce le libelle de la fiche, UNE regle pour tous les ecrans : « Date de fin » est une
    /// date, « Période » deux dates, « Montant TTC » un montant, « Nombre d'exemplaires » un nombre, « Note sur
    /// l'instance » un texte long. Tout autre libelle est un texte : une case, une liste ou une sous-liste ne se
    /// devinent pas, elles se declarent (<see cref="Champ"/>) d'apres ce que la fiche en dit.</summary>
    public static TypeChamp Deviner(string libelle)
    {
        var mot = SansAccents(libelle).ToLowerInvariant().Trim();
        if (mot.StartsWith("periode", StringComparison.Ordinal)) return TypeChamp.Periode;
        if (mot.StartsWith("date", StringComparison.Ordinal) || mot.StartsWith("echeance", StringComparison.Ordinal))
            return TypeChamp.Date;
        if (mot.StartsWith("montant", StringComparison.Ordinal) || mot.StartsWith("solde", StringComparison.Ordinal)
            || mot.StartsWith("total", StringComparison.Ordinal))
            return TypeChamp.Montant;
        if (mot.StartsWith("nombre", StringComparison.Ordinal)) return TypeChamp.Nombre;
        if (mot.StartsWith("note", StringComparison.Ordinal) || mot.StartsWith("commentaire", StringComparison.Ordinal)
            || mot.StartsWith("motif", StringComparison.Ordinal) || mot.StartsWith("observation", StringComparison.Ordinal))
            return TypeChamp.Zone;
        return TypeChamp.Texte;
    }

    private static string SansAccents(string texte)
    {
        var decompose = texte.Normalize(NormalizationForm.FormD);
        var sb = new StringBuilder(decompose.Length);
        foreach (var c in decompose)
            if (CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark) sb.Append(c);
        return sb.ToString();
    }
}

/// <summary>Ce qui peut arriver a une ligne inscrite au dossier : « Part », « Déménage »... Le choisir ajoute une ligne a la <see cref="TypeChamp.ListeEditable"/> qui le porte.</summary>
/// <param name="Source">Les lignes qui peuvent le prendre : une cle de ChoixEcran.Inscrits.</param>
/// <param name="Libelle">Ce que l'agent choisit.</param>
/// <param name="Remplit">Par colonne, ce que la ligne y pose : une donnee de l'inscrit (« @nom »), ou une valeur telle quelle (« FETS »).</param>
public sealed record GesteInscrit(string Source, string Libelle, IReadOnlyDictionary<string, string> Remplit)
{
    /// <summary>Rien a choisir : l'etape montre seulement ce qui est inscrit (le domicile et le nom d'un commercant, avant de les changer).</summary>
    public static GesteInscrit Montre(string source) => new(source, "", new Dictionary<string, string>());

    /// <summary>La case de l'etape que ce geste coche (« Adresse d'un dirigeant (DOMID) »), ou une donnee de l'inscrit qui la nomme (« @case ») ; null : aucune.</summary>
    public string? Coche { get; init; }

    /// <summary>La colonne ou plusieurs gestes de la meme ligne inscrite s'ajoutent (« ENSE+NOCOM ») ; null : une ligne par geste.</summary>
    public string? Cumule { get; init; }

    /// <summary>Les colonnes que ce geste demande a l'agent ; les autres se replient. Null : toutes celles que <see cref="ChampEcran.ColonnesEnPlus"/> ne replie pas.</summary>
    public string[]? Demande { get; init; }

    /// <summary>La donnee de l'inscrit (« principal »...) et la valeur qu'elle doit avoir pour que ce geste lui soit offert ; null : toujours.</summary>
    public string[]? Si { get; init; }
}

/// <summary>Les champs qu'un libelle ne dit pas : declares d'apres la fiche (une case qu'elle dit cochee, une liste
/// dont elle cite les valeurs, une sous-liste de l'objet). Et les types qu'on force quand le libelle ne les annonce pas.</summary>
public static class Champ
{
    public static ChampEcran Texte(string libelle) => new(libelle, TypeChamp.Texte);
    public static ChampEcran Zone(string libelle) => new(libelle, TypeChamp.Zone);
    public static ChampEcran Date(string libelle) => new(libelle, TypeChamp.Date);
    public static ChampEcran Periode(string libelle) => new(libelle, TypeChamp.Periode);
    public static ChampEcran Nombre(string libelle) => new(libelle, TypeChamp.Nombre);
    public static ChampEcran Montant(string libelle) => new(libelle, TypeChamp.Montant);
    public static ChampEcran Case(string libelle) => new(libelle, TypeChamp.Case);
    public static ChampEcran Liste(string libelle, params string[] options) => new(libelle, TypeChamp.Liste) { Options = options };
    public static ChampEcran Tableau(string libelle) => new(libelle, TypeChamp.Tableau);
    /// <summary>Une liste de lignes saisies (TypeChamp.ListeEditable) : ses colonnes, dans l'ordre (leurs titres).</summary>
    public static ChampEcran ListeEditable(string libelle, params string[] colonnes) => new(libelle, TypeChamp.ListeEditable) { Colonnes = colonnes };
    public static ChampEcran Client(string libelle) => new(libelle, TypeChamp.Client);
    public static ChampEcran Fichier(string libelle) => new(libelle, TypeChamp.Fichier);
    /// <summary>La liste de codes de chaque titre de champ ou de colonne des formalites du registre (InscritsDuDossier.ListesAsync) : l'agent choisit un libelle.</summary>
    private static readonly Dictionary<string, string> CodesDuRegistre = new(StringComparer.Ordinal)
    {
        ["Fonction"] = "fonctions", ["Nouvelle fonction"] = "fonctions", ["Fonction ajoutée"] = "fonctions", ["Dirigeant"] = "fonctions", ["Forme juridique"] = "formes", ["Nouvelle forme juridique"] = "formes",
        ["Civilité"] = "civilites", ["Conjoint — civilité"] = "civilites", ["Son conjoint est"] = "conjoints", ["Pays"] = "pays", ["Pays de naissance"] = "pays", ["Domicile — pays"] = "pays", ["Siège — pays"] = "pays", ["Nationalité"] = "nationalites", ["Département de naissance"] = "departements",
        ["Type de voie"] = "voies", ["Pièce d'identité"] = "pieces", ["Pièce"] = "actes", ["Greffe"] = "greffes", ["Greffe du domiciliataire"] = "greffes", ["Nature de l'activité"] = "natures",
        ["Origine du fonds"] = "origines", ["Journal d'annonces légales"] = "journaux", ["Évènement"] = "evenements", ["Évènements"] = "evenementsEtablissement", ["Mention"] = "mentions", ["Monnaie"] = "monnaies",
        ["Occupation du local"] = "locaux", ["Mode"] = "modes", ["Forme de la pièce"] = "formesPiece", ["Nature de l'acte"] = "naturesActe", ["Type d'exercice"] = "typesExercice",
    };

    /// <summary>L'etape, ses champs de texte et ses colonnes a code relies a leur liste (ChoixEcran.Listes) : une Saisie dont le lecteur est un IChoixEcran.</summary>
    public static MarcheEcran AvecCodes(MarcheEcran m) => m with
    {
        Champs = [.. m.Champs.Select(c => c.Type switch
        {
            TypeChamp.Texte when CodesDuRegistre.TryGetValue(c.Libelle, out var liste) => c with { ListeDeCodes = liste },
            TypeChamp.ListeEditable => c with { ListesColonnes = c.Colonnes.Where(t => CodesDuRegistre.ContainsKey(t) || (t == "Nature" && c.Colonnes.Contains("Mode")))
                .ToDictionary(t => t, t => t == "Nature" ? "detentions" : CodesDuRegistre[t]) },
            _ => c,
        })],
    };

    /// <summary>Un champ exige par la fiche RIG v2, du type que son libelle annonce (<see cref="ChampEcran.Deviner"/>).</summary>
    public static ChampEcran Requis(string libelle) => ((ChampEcran)libelle).Requis();
}

/// <summary>Un ecran generique : ce que la mise en page affiche pour une procedure.</summary>
public sealed record DescripteurEcran
{
    /// <summary>Le code de procedure (PROC_XAFF) : cle de l'aiguillage, jamais affichee.</summary>
    public required string Code { get; init; }

    /// <summary>Le nom de l'ecran : le libelle du menu, tel quel.</summary>
    public required string Titre { get; init; }

    /// <summary>La forme d'interface de l'ecran (voir <see cref="FormeEcran"/>).</summary>
    public required FormeEcran Forme { get; init; }

    /// <summary>Ce qu'il traite, au pluriel (« instances judiciaires »). Le compte s'en sert.</summary>
    public required string Sujet { get; init; }

    /// <summary>Le texte vide du champ de recherche.</summary>
    public required string Recherche { get; init; }

    /// <summary>Les criteres de la fiche RIG v2 : le panneau de recherche (Consultation, Fiche, Operation).</summary>
    public required string[] Criteres { get; init; }

    /// <summary>Le libelle du bouton RIG v2 qui conclut (le geste en lot d'une File quand elle n'en nomme pas
    /// d'autre, la confirmation d'une Operation). Une Fiche enregistre, une Saisie cree.</summary>
    public required string Valider { get; init; }

    /// <summary>La teinte du verbe du menu : la classe rig-tcw__rang-N de rig-accueil.css.
    /// 1 = Ouvrir (seules les teintes 1, 4 et 5 ont une classe aujourd'hui).</summary>
    public int Rang { get; init; } = 1;

    /// <summary>Les tuiles chiffrees, une par etat, dans l'ordre d'affichage.</summary>
    public required EtatEcran[] Etats { get; init; }

    /// <summary>Les groupes des lignes (le type de ligne), dans l'ordre d'affichage.</summary>
    public required string[] Groupes { get; init; }

    /// <summary>Les ETAPES de la fiche, a franchir dans l'ordre : la forme Saisie seule (un enchainement de sections
    /// est legitime pour creer). Vide pour toute autre forme.</summary>
    public MarcheEcran[] Marches { get; init; } = [];

    /// <summary>Une <see cref="FormeEcran.Saisie"/> qui se fait aussi PAR LOT (vrai par defaut) : l'ecran offre « Par lot », une grille ou chaque
    /// ligne est un objet (numeros colles en liste, ou lignes cochees de la liste), les champs communs saisis une fois en tete, et
    /// « Valider le lot » joue l'ecrivain de la saisie unitaire ligne par ligne (web/src/ecrans/formes/SaisieParLot.tsx, route
    /// RoutesEcransGeneres.Lots). Faux : un dossier a la fois. Une <see cref="FormeEcran.Fiche"/> aussi (lot 12 du plan, 04/12/2026) : ses
    /// lignes cochees, ce qui leur est commun saisi une fois, le geste unitaire joue sur chacune (web/src/ecrans/formes/FicheParLot.tsx) ;
    /// faux : un objet a la fois. Une <see cref="FormeEcran.Operation"/> sur UN objet (<see cref="ObjetUnique"/>, PROC_XEX) aussi : plusieurs
    /// numeros colles, l'operation jouee sur chacun (web/src/ecrans/formes/ObjetUniqueParLot.tsx). Une <see cref="FormeEcran.Audience"/>
    /// aussi (lot 16 du plan, 04/12/2026) : plusieurs affaires cochees partent une par ligne, chacune dans sa transaction, apres les controles
    /// de la selection entiere (web/src/ecrans/formes/FormeAudience.tsx) ; faux : la selection en un seul geste. Sans effet hors de ces
    /// formes. Lot 2 du
    /// plan-0b5d53ce (03/12/2026).</summary>
    public bool ParLot { get; init; } = true;

    // fix-ok: extension, pas un correctif (lot 5, plan-0b5d53ce, 03/12/2026) -- les criteres de recherche des relances de RIG v2 (dates de
    // cloture, cases entreprise : OPE_EXERCICES, OPE_ENTREPRISE) n'avaient pas de champ : une File n'a que son champ de recherche.
    /// <summary>Une <see cref="FormeEcran.File"/> dont les <see cref="Parametres"/> sont AUSSI les criteres de sa recherche dans la base (les
    /// criteres de l'etape de recherche de RIG v2, que le geste relit) : l'ecran les envoie a la recherche (EcranGenere.Chercher) et avec le
    /// geste. Faux par defaut : les Parametres ne partent qu'avec le geste. Lot 5 du plan-0b5d53ce (Relances comptes annuels).
    /// Un <see cref="FormeEcran.Etat"/> : son ecrivain relit TOUTES les lignes de ses Parametres (pas les lignes affichees) ; une liste coupee
    /// au plafond du serveur s'imprime donc entiere, comme RIG v2 (web/src/ecrans/formes/FormeEtat.tsx). Lot 22 : journaux de l'Expresso.</summary>
    public bool ParametresCherchent { get; init; }

    /// <summary>Une <see cref="FormeEcran.File"/> dont les <see cref="Parametres"/> sont des cases qui decident de ce que l'action produit : elles se montrent sous la
    /// liste, au-dessus de l'action, et non dans le panneau « Filtres » (web/src/ecrans/formes/ChoixDeLAction.tsx). Null : le panneau. Lot 10 du plan-502d009e (30/12/2026).</summary>
    public ChoixDeLAction? ChoixDeLAction { get; init; }

    /// <summary>Ce que l'ecran dit avant toute recherche : a la place des lignes d'une <see cref="FormeEcran.File"/> qui s'ouvre vide ; au pied d'une liste de resultats en
    /// colonnes, qui montre deja des lignes. Null : rien. Meme lot.</summary>
    public string? Invite { get; init; }

    /// <summary>Par lot : les champs PROPRES a chaque ligne de la grille, cle « Etape › Libelle » (GesteEcran.Cle) ; tous les autres se saisissent
    /// une fois en tete du lot. Vide : les champs de la PREMIERE etape (l'objet vise : « Dossier RCS › Numéro de gestion »). Le banc
    /// tests/EcransGeneresCheck exige que chaque cle soit un champ saisissable d'une etape.</summary>
    public string[] ChampsParLigne { get; init; } = [];

    /// <summary>Par lot : le champ par ligne (cle « Etape › Libelle ») qui designe un objet dont l'ecrivain REPREND la saisie -- la demande
    /// recue du guichet unique, que le flux INPI arrive deja saisie (rcs.SaisieDemande ; EcrivainImmatriculation.RepriseAsync).
    /// Une ligne qui le porte part sans les champs obligatoires, ni communs ni siens (les formats se controlent) : l'ecrivain prend ceux de
    /// l'objet et met en rouge, ligne par ligne, ce qu'il ne porte pas (web/src/ecrans/formes/SaisieParLot.tsx). Null : tout champ exige
    /// se saisit. Le banc tests/EcransGeneresCheck exige un champ par ligne. Lot 11 du plan-0b5d53ce (03/12/2026).</summary>
    public string? RepriseParLigne { get; init; }

    /// <summary>Une Saisie : le champ (cle « Etape › Libelle ») dont la valeur dit quelles etapes et quels champs se montrent ou s'exigent. Le lecteur (IChoixEcran) donne la regle de chaque
    /// valeur (ChoixEcran.Regles), la page l'applique (web/src/ecrans/formes/etapesSelon.ts) et l'ecrivain la controle (ReglesDeSaisie.cs). Null : les etapes ne changent pas.</summary>
    public string? RegleSelon { get; init; }

    /// <summary>Les SECTIONS : les parties de l'objet, sans ordre a franchir (une fiche en lecture, un formulaire, les
    /// regles d'une file, les consequences d'une operation). Vide pour une Saisie, qui les tient en etapes.</summary>
    public MarcheEcran[] Sections { get; init; } = [];

    /// <summary>Les colonnes : la grille d'un Referentiel, le tableau de resultats d'un Etat (un montant ou un nombre
    /// y est totalise).</summary>
    public ChampEcran[] Colonnes { get; init; } = [];

    /// <summary>Les parametres saisis avant de lancer : la periode d'un Etat, la date et la chambre d'une Audience.</summary>
    public ChampEcran[] Parametres { get; init; } = [];

    /// <summary>Une <see cref="FormeEcran.File"/> : ce que l'agent saisit sur CHAQUE ligne cochee, une colonne de la liste par champ (la « Date de
    /// décision » de PROC_ORDOSIGN, OPE_LISTE_ORDONNANCES.cs:1000-1005). La ligne donne sa valeur de depart sous le libelle du champ (<see
    /// cref="LigneEcran.Saisies"/>) ; sans ce libelle, elle n'a pas ce champ. Une date de depart vide prend la derniere date saisie, sinon le jour,
    /// quand la ligne se coche. Envoye avec le geste sous la cle « Libelle › id de la ligne » (GesteEcran.Cle). Lot 36 du plan-9ec7f16d.</summary>
    public ChampEcran[] SaisiesDeLigne { get; init; } = [];

    /// <summary>Une <see cref="FormeEcran.File"/> : cocher une ligne coche aussi les SUIVANTES dont ce champ de <see cref="SaisiesDeLigne"/> a la même valeur de départ, sauf Ctrl enfoncé
    /// (PROC_ORDOSIGN, OPE_LISTE_ORDONNANCES.cs:1532-1546 et :1699-1713 : la date de décision). Vide : une ligne à la fois. Lot 34 du plan-9ec7f16d.</summary>
    public string CocherSuivantesDeMeme { get; init; } = "";

    /// <summary>Les gestes nommes par la fiche : actions en lot d'une File, gestes par affaire d'une Audience, outils
    /// d'un Document, d'un Etat ou d'une Consultation, boutons de confirmation d'une Operation (« Générer » ou « Supprimer le
    /// bordereau »), gestes du menu de ligne d'un Referentiel en plus de Modifier et Supprimer (« Dupliquer »). Vide : le
    /// bouton <see cref="Valider"/> seul.</summary>
    public string[] Gestes { get; init; } = [];

    /// <summary>Une <see cref="FormeEcran.File"/> : par geste de <see cref="Gestes"/>, les codes d'etat des lignes qu'il vise quand
    /// la fiche RIG v2 l'offre hors « a faire » et « en cours » -- PROC_FNIG : « Désactiver » une demande ENVOYEE (Validee),
    /// « Renvoyer la demande à l'identique » une demande EN ERREUR (Rejetee), OPE_EDITION.cs:296-305. La ligne se coche et le geste
    /// part sur elle ; l'ecrivain garde ses controles. Geste absent : les lignes a faire et en cours, les autres restent figees
    /// (web/src/ecrans/formes/commun.tsx, gesteVaut). Plan « RIG v3 100 % fonctionnel », lot 16, decision du chef.</summary>
    public IReadOnlyDictionary<string, string[]> EtatsGestes { get; init; } = new Dictionary<string, string[]>();

    /// <summary>Une <see cref="FormeEcran.File"/> dont RIG v2 ne coche d'office qu'une partie des lignes : les codes d'etat que « Tout cocher »
    /// prend -- PROC_RSURV et PROC_ISURV : les dossiers a relancer ou a enjoindre, pas les « À vérifier » (cessation, procedure collective),
    /// que TreeViewDossiersRCS.LoadDossierRCS laisse decoches (plan-9ec7f16d, 23/12/2026). Ils se cochent un a un. Vide : toutes les lignes
    /// qui se cochent (web/src/ecrans/formes/FormeFile.tsx).</summary>
    public string[] EtatsToutCocher { get; init; } = [];

    /// <summary>Une <see cref="FormeEcran.File"/> dont chaque geste vise un SEUL genre de ligne : par geste de <see cref="Gestes"/>, les
    /// groupes des lignes qu'il vise -- PROC_DCA_INJ et PROC_DBE_INJ : « Générer les injonctions » les relances restees sans effet,
    /// « Facturer les ordonnances » les ordonnances a facturer, que l'ecrivain refuse sinon (lot 6 du plan-2e5c5f29, 22/12/2026). Il
    /// s'ajoute a <see cref="EtatsGestes"/> : une ligne d'un autre groupe grise le geste, et la barre de selection met en avant le premier
    /// geste qui vaut pour les lignes cochees (web/src/ecrans/formes/FormeFile.tsx). Vide : tout groupe, et la barre met en avant le premier
    /// geste, comme avant.</summary>
    public IReadOnlyDictionary<string, string[]> GroupesGestes { get; init; } = new Dictionary<string, string[]>();

    /// <summary>Une <see cref="FormeEcran.File"/> : par geste de <see cref="Gestes"/>, la question que la fiche RIG v2 pose avant de le
    /// jouer, au mot pres -- « Annuler » des travaux d'impression (OPE_RESULTAT_IMP.cs:479), « Vider » une file PaperCut
    /// (OPE_VUE_GLOBALE.cs:90-96). « {Libelle} » y cite une saisie de l'action (<see cref="Parametres"/>), « {lignes} » les noms des
    /// lignes visees. Le geste ne part qu'apres « Oui » (web/src/ecrans/formes/FormeFile.tsx) ; une saisie citee vide, la question ne
    /// se pose pas et l'ecrivain refuse. Geste absent : il part aussitot. Lot 6 du plan « Copie de dev de RIG v3 enrichie ».</summary>
    // Une Fiche aussi (lot 26 du plan-30d57fd7, FormeFiche.tsx) : la question porte sur la fiche ouverte.
    public IReadOnlyDictionary<string, string> Confirmations { get; init; } = new Dictionary<string, string>();

    /// <summary>Une <see cref="FormeEcran.File"/> : le geste de la fiche RIG v2 qui AJOUTE a la file sans ligne cochee, avec les saisies de
    /// l'action (<see cref="Parametres"/>) -- « Importer un nouveau fichier » de PROC_INTEGCREANCE (OPE_INTEGRER_INTEGCREANCE.cs:79-91).
    /// L'ecran le joue en type Ajouter, sans identifiant (web/src/ecrans/formes/FormeFile.tsx). Null : aucun. Lot 8 du plan-0b5d53ce.</summary>
    // fix-ok: ajout, pas un correctif (lot 8, 03/12/2026) -- cause mesuree : FormeFile.tsx grise tout geste sans ligne cochee
    // (disabled={visees.length === 0}) et TypeChamp n'avait aucun type fichier, donc l'import du fichier des creances etait impossible.
    public string? GesteAjout { get; init; }

    /// <summary>Les lignes de demonstration (6 a 15).</summary>
    public required LigneEcran[] Lignes { get; init; }

    /// <summary>Une <see cref="FormeEcran.Operation"/> qui vise UN seul objet, celui que la fiche RIG v2 RECOIT en
    /// parametre d'un autre ecran (PROC_IA : le numero de la liasse affichee par la visionneuse de ses pieces,
    /// OPE_DOC_DEMAT.cs:818). Aucune liste ou le choisir : il se designe par son numero, dans le seul critere de
    /// l'ecran. Faux : l'operation se choisit dans une liste et peut viser plusieurs objets (les filles d'une
    /// jonction).</summary>
    public bool ObjetUnique { get; init; }

    /// <summary>Une <see cref="FormeEcran.Operation"/> ou l'agent voit l'objet ENTIER avant de confirmer (supprimer, renouveler une inscription) : un seul objet coche, sa
    /// fiche lue s'affiche aux consequences, ses champs modifiables s'y corrigent ; plusieurs, les champs a remplir seuls. La fiche ne montre que les listes que
    /// l'objet a. Faux : les sections sans valeurs, comme avant.</summary>
    public bool FicheAuxConsequences { get; init; }

    /// <summary>Un <see cref="FormeEcran.Referentiel"/> dont la fiche RIG v2 AJOUTE une ligne (vrai par defaut). Faux : la
    /// grille n'offre pas « Ajouter » -- PROC_GESTDATE ne montre que des blocs de dates existantes (ETP_CATEGORIE.cs:10-12).
    /// Un geste sans equivalent V2 ne s'invente pas (plan « RIG v3 100 % fonctionnel », lot 14).</summary>
    public bool Ajout { get; init; } = true;

    /// <summary>Un <see cref="FormeEcran.Referentiel"/> dont la fiche RIG v2 SUPPRIME une ligne (vrai par defaut). Faux : le
    /// menu de ligne n'offre pas « Supprimer » -- PROC_GESTDATE et PROC_CABINET n'ont aucune suppression.</summary>
    public bool Suppression { get; init; } = true;

    /// <summary>Un <see cref="FormeEcran.Referentiel"/> dont la fiche RIG v2 DUPLIQUE un enregistrement : le menu de ligne offre
    /// « Dupliquer », qui ouvre une ligne NEUVE pre-remplie des cellules de la ligne copiee, sauf la premiere (la cle, que la
    /// V2 ne copie pas : ChampsNonDuplicables) ; « Enregistrer » l'envoie en <c>Ajouter</c>, Ids = [la ligne copiee], et
    /// l'ecrivain recopie le reste. PROC_GTABREF : OPE_TABLE_REF_BUTTONS_BAR._Dupliquer (l. 335, 355-370), puis SetNewMetierBase (l. 247-249) et
    /// SQLBase_Handler.Copie. Faux par defaut. A distinguer d'un geste de ligne nomme dans <see cref="Gestes"/> (« Dupliquer »
    /// un document ocerise, lot 11), qui part tel quel a l'ecrivain sans rien saisir.</summary>
    public bool Duplication { get; init; }

    /// <summary>Un <see cref="FormeEcran.Referentiel"/> : par groupe, les titres des <see cref="Sections"/> dont les champs se
    /// SAISISSENT sous une ligne neuve de ce groupe (« Ajouter » dans son onglet, ou « Dupliquer » une de ses lignes), envoyes
    /// sous la cle « Section › Libelle ». PROC_GTABREF : une zone se cree avec ses champs obligatoires, que la grille ne porte
    /// pas (OPE_AFFICHE_SQLBASE_PC_ETAT_ZONE.Designer.cs:78-96, SousOPE_ENREGISTREMENT.Designer.cs:81-111,
    /// SousOPE_EDITION.Designer.cs:83-92). Vide : une ligne neuve n'a que ses colonnes.</summary>
    public IReadOnlyDictionary<string, string[]> SectionsAjout { get; init; } = new Dictionary<string, string[]>();

    /// <summary>Un <see cref="FormeEcran.Referentiel"/> dont les lignes n'ont pas toutes le meme formulaire RIG v2 : par groupe,
    /// les titres des <see cref="Sections"/> d'une ligne de ce groupe. Sous une ligne ouverte en modification, la grille ne montre
    /// QUE celles-la, et y fait saisir les champs que la fiche lue dit modifiables (hors colonnes, que la ligne porte deja) ;
    /// Enregistrer envoie ceux qui changent sous la cle « Section › Libelle ». PROC_GTABREF : un etat de PC, une zone et un type
    /// de depot ont chacun leur formulaire (OPE_AFFICHE_SQLBASE_PC_ETAT.cs:64-82, _PC_ETAT_ZONE.cs:75-95,
    /// _DEMAT_CFEC_AJMJ_TYPE_DEPOT.cs:44-52) ; la fiche d'une zone montrait les deux autres « Non lu » (controle final du lot 14,
    /// 27/11/2026). Groupe absent : toutes les sections, en lecture, comme avant.</summary>
    public IReadOnlyDictionary<string, string[]> SectionsParGroupe { get; init; } = new Dictionary<string, string[]>();

    /// <summary>Un <see cref="FormeEcran.Referentiel"/> : les groupes dont la fiche RIG v2 ne fait que MODIFIER une ligne -- ni
    /// « Ajouter » dans leur onglet, ni « Supprimer » ni « Dupliquer » au menu de leurs lignes. PROC_GTABREF : le type de depot
    /// AJMJ, dont la V2 cache les boutons NOUVEAU, SUPPRIMER et DUPLIQUER (OPE_AFFICHE_REF_CFEC_AJMJ_TYPE_DEPOT.cs:31-33).</summary>
    public string[] GroupesModificationSeule { get; init; } = [];

    /// <summary>Le RESULTAT d'une operation sur un objet unique : les sections que le geste produit, montrees APRES lui
    /// (2e temps), et des l'ouverture d'un objet deja traite. PROC_IA : lancement puis restitution (proc_ia.md:151-156) ;
    /// une liasse deja analysee affiche son resultat sans relancer (PROC_IA.cs:60-64). Vide pour toute autre forme.</summary>
    public MarcheEcran[] Resultat { get; init; } = [];

    /// <summary>Le titre de la section que l'ecran dessine en EXTRAIT KBIS (web/src/composants/ApercuKbis.tsx) au lieu de ses
    /// champs : sa fiche lue devient l'apercu par Pont/ApercuKbisDossier.cs. PROC_XEX (edition interne d'un Kbis, lot 13 du plan
    /// « RIG v3 100 % fonctionnel ») ; null pour tout autre ecran.</summary>
    public string? ApercuKbis { get; init; }

    /// <summary>Une File dont une ligne s'ouvre chez elle (web/src/ecrans/EcranInscriptionsMasse.tsx) : le lot recu, controle ligne par ligne. Le mot de ce qu'il
    /// contient (« inscription », « surveillance ») ; null pour toute autre File.</summary>
    public string? ContenuDuLot { get; init; }

    /// <summary>L'ecran des objets RECUS PAR FLUX que le mode « Par lot » d'une Saisie montre, deja remplis (« Saisir une inscription » : les lots de
    /// PROC_INS_M ; demande du 31/12/2026, conv-3309). Ses lignes et ses gestes partent au nom de SA procedure, donc avec ses droits. Null : la grille a coller.</summary>
    public DescripteurEcran? ParFlux { get; init; }

    /// <summary>Une Saisie dont l'agent lit le document recu avant de decider (« N° de la demande » de la section « Document recu ») : le depot au coffre-fort.</summary>
    public bool DocumentAConsulter { get; init; }

    /// <summary>Les parties que comptent les <see cref="LigneEcran.Faites"/> d'une ligne : les etapes d'une Saisie,
    /// les sections des autres formes. Pas envoye a l'ecran (il les a deja).</summary>
    [JsonIgnore]
    public MarcheEcran[] Parties => Marches.Length > 0 ? Marches : Sections;
}

/// <summary>Une tuile : son code, son libelle et son icone de l'accueil (a-traiter,
/// saisie-manuelle, validee, en-attente, rejetee).</summary>
public sealed record EtatEcran(string Code, string Libelle, string Icone);

/// <summary>Une partie de la fiche -- etape d'une Saisie ou section des autres formes : son titre, la regle de la
/// fiche, et ses champs.</summary>
public sealed record MarcheEcran(string Titre, string Consigne, bool Obligatoire, ChampEcran[] Champs);

/// <summary>Une ligne de demonstration. <paramref name="Groupe"/> est un titre de
/// <see cref="DescripteurEcran.Groupes"/>, <paramref name="Faites"/> les rangs des parties
/// deja franchies (a partir de 0, <see cref="DescripteurEcran.Parties"/>).</summary>
public sealed record LigneEcran(string Nom, string Precisions, string Groupe, string Etat, int[] Faites)
{
    public string[]? PiecesLrar { get; init; }

    /// <summary>LigneLue.Rapide : le bouton « Validation rapide » d'une ligne ouverte.</summary>
    public string? Rapide { get; init; }

    /// <summary>Les cellules de la ligne, dans l'ordre des <see cref="DescripteurEcran.Colonnes"/> (Referentiel, Etat) ;
    /// vide (toute ligne lue dans la base, LigneLue) : le nom dans la premiere colonne, ses precisions sur les autres
    /// (web/src/ecrans/formes/FormeReferentiel.tsx, CasesSansValeurs). Un montant s'ecrit en
    /// nombre invariant (« 180.00 »).</summary>
    public string[] Valeurs { get; init; } = [];

    /// <summary>L'identifiant de l'objet dans la base du greffe (LigneLue.Id, plan « RIG v3 100 % fonctionnel », lot 2) :
    /// sa fiche et ses gestes le visent (Pont/EcranGenere.cs). Null pour une ligne d'exemple : rien ne s'y ecrit.</summary>
    public string? Id { get; init; }

    /// <summary>Ce que l'agent doit corriger sur la ligne (LigneLue.Erreur, lu dans la base) : l'ecran la met en rouge avec ce message, et
    /// elle ne se coche pas. Null pour une ligne d'exemple. Lot 1 du plan-0b5d53ce (03/12/2026).</summary>
    public string? Erreur { get; init; }

    /// <summary>Ce que la ligne apporte a une saisie quand l'agent la coche (LigneLue.Saisies, lot 19 du plan-0b5d53ce) ; vide pour une ligne
    /// d'exemple.</summary>
    public IReadOnlyDictionary<string, string> Saisies { get; init; } = new Dictionary<string, string>();

    /// <summary>Les valeurs qu'une saisie de la ligne offre sur cette ligne (LigneLue.Choix) ; vide : celles du descripteur.</summary>
    public IReadOnlyDictionary<string, string[]> Choix { get; init; } = new Dictionary<string, string[]>();

    /// <summary>Ce que la ligne donne aux filtres de l'ecran, par colonne (LigneLue.Filtres, lot 5 du plan-2e5c5f29) ; vide pour une ligne
    /// d'exemple.</summary>
    public IReadOnlyDictionary<string, string> Filtres { get; init; } = new Dictionary<string, string>();
}

/// <summary>Un domaine = un verbe du menu, dans son fichier de Pont/EcransGeneres/.
/// Decouvert par reflexion par <see cref="CatalogueGenere"/>.</summary>
public interface IDomaineEcrans
{
    IEnumerable<DescripteurEcran> Ecrans();
}

/// <summary>Les trois etats qui portent les gestes de l'ecran, dans l'ordre des tuiles.</summary>
public static class EtatsEcran
{
    public static EtatEcran[] Trois(string aFaire, string enCours, string valide) =>
    [
        new("AFaire", aFaire, "a-traiter"),
        new("EnCours", enCours, "saisie-manuelle"),
        new("Validee", valide, "validee"),
    ];
}

/// <summary>Le choix qui accompagne l'action d'une file.</summary>
/// <param name="Titre">Ce que l'agent choisit.</param>
/// <param name="Avis">Ce qu'il doit savoir avant d'agir ; null : rien.</param>
/// <param name="ParDefaut">La case cochee au depart : elle vaut pour toutes les autres, et cocher l'une d'elles la decoche.</param>
/// <param name="HorsDefaut">Les cases que <paramref name="ParDefaut"/> ne couvre pas : elles se cochent en plus.</param>
public sealed record ChoixDeLAction(string Titre, string? Avis, string ParDefaut, string[] HorsDefaut);
