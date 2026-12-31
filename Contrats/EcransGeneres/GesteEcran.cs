using System.Text.Json.Serialization;

namespace RigV3.Contrats.EcransGeneres;

// LES GESTES d'un ecran genere (plan « RIG v3 100 % fonctionnel », lot 2, 26/11/2026). Un geste part de l'ecran (une
// forme, web/src/ecrans/formes/), passe par le pont (Pont/EcranGenere.cs) et arrive a l'ecrivain de SA procedure, cote
// serveur (Serveur/Socle/EcransGeneres/Ecrivain<Sujet>.cs, mode d'emploi en tete d'EcrivainEcran.cs), qui l'ecrit dans
// la base V3 du greffe en une transaction, apres les controles de RIG v2. Refuse : rien n'est ecrit, le motif est le
// message de RIG v2. Sans ecrivain : rien n'est ecrit, et la reponse le dit (« Demonstration »).
// fix-ok: mesure (26/11/2026) -- la grille d'un Referentiel lit maintenant la fiche de sa ligne ; elle n'envoie a Modifier
// que les colonnes changees (FormeReferentiel.tsx, test « Modifier n'envoie que la colonne changee ») : documente ici.

/// <summary>Le type d'un geste : un par forme d'ecran qui ecrit.</summary>
[JsonConverter(typeof(JsonStringEnumConverter<TypeGeste>))]
public enum TypeGeste
{
    /// <summary>Fiche : enregistrer les champs modifies d'UN objet (Ids = [son id]).</summary>
    Enregistrer = 1,
    /// <summary>Saisie : creer un objet (Ids vide), les champs de ses etapes.</summary>
    Creer,
    /// <summary>Referentiel : ajouter une ligne a la table (Ids vide), ses cellules par colonne.</summary>
    Ajouter,
    /// <summary>Referentiel : modifier une ligne (Ids = [son id]), ses cellules CHANGEES par colonne (une colonne absente
    /// garde la valeur de la base, comme <see cref="Enregistrer"/>).</summary>
    Modifier,
    /// <summary>Referentiel : supprimer une ligne (Ids = [son id]).</summary>
    Supprimer,
    /// <summary>File : un geste nomme (<see cref="GesteEcran.Nom"/>) sur les lignes cochees (Ids).</summary>
    Agir,
    /// <summary>Operation : confirmer le geste sur les objets choisis (Ids), les champs de ses sections.</summary>
    Confirmer,
    /// <summary>Audience : une decision nommee (<see cref="GesteEcran.Nom"/>) sur les affaires cochees (Ids), les
    /// parametres de l'audience (date, chambre) dans Valeurs.</summary>
    Decider,
}

/// <summary>Un geste demande (corps de <see cref="RoutesEcransGeneres.Gestes"/>).</summary>
/// <param name="Type">Ce que la forme fait.</param>
/// <param name="Ids">Les objets vises (<see cref="LigneLue.Id"/>) ; vide pour une creation ou un ajout.</param>
/// <param name="Valeurs">Les valeurs SAISIES, au format de FicheEcran.cs : cle « Section › Libelle » pour un champ de
/// section (Fiche, Saisie, Operation), le libelle de la colonne (Referentiel) ou du parametre (Audience) ; une Operation
/// sur une liste y joint aussi les criteres remplis de sa recherche, sous leur libelle (lot 11 : un geste RIG v2 qui porte sur
/// toute la liste recherchee, les listes BODACC d'EcrivainPublicationsBodacc). Une Fiche
/// (Enregistrer) et un Referentiel (Modifier) n'envoient que les champs modifies : un champ absent garde la valeur de la
/// base.</param>
public sealed record GesteEcran(TypeGeste Type, string[] Ids, IReadOnlyDictionary<string, string> Valeurs)
{
    /// <summary>Le geste que la fiche RIG v2 nomme (« Relancer », « Renvoyer ») : Agir, Decider, Confirmer ; null sinon.</summary>
    public string? Nom { get; init; }

    /// <summary>Vrai : « Vérifier » -- l'ecrivain joue ses CONTROLES sur ce geste, et RIEN n'est ecrit : le socle l'arrete a sa premiere
    /// ecriture (les controles de RIG v2 passent avant toute ecriture, mode d'emploi d'EcrivainEcran.cs, point 4) et annule la transaction.
    /// Refuse : les memes erreurs que le geste (<see cref="ResultatGeste.Erreurs"/>) ; sinon <see cref="ResultatGeste.ControlesPasses"/>.
    /// Lot 1 du plan-0b5d53ce (03/12/2026).</summary>
    public bool Verifier { get; init; }

    /// <summary>L'identifiant du LOT dont ce geste est une ligne (<see cref="LotGestes.Identifiant"/>, le meme pour toutes ses lignes, tous
    /// paquets confondus) ; null pour un geste unitaire. Un ecrivain qui, comme RIG v2, rattache les lignes a UNE demande commune la retrouve
    /// par lui (PROC_DEPPCM : une demande de lot et une liste pour le lot, PROC_DEPPCM.cs:41-60). Decision du chef, plan-0b5d53ce, lot 8.</summary>
    public string? Lot { get; init; }

    /// <summary>Vrai sur la DERNIERE ligne d'un envoi qui ferme son lot (<see cref="LotGestes.Fin"/>) quand toutes les lignes jouees avant elle dans
    /// cet envoi ont ete ecrites (pour « Vérifier » : ont passe leurs controles) : apres elle, aucune ligne du lot n'attend. Un ecrivain qui, comme
    /// RIG v2, cloture le lot une fois (la facture unique de la demande mere d'un lot d'inscriptions, PROC_CINSM.cs:382-438) le fait a cette ligne ;
    /// une ligne rouge corrigee et revalidee (meme <see cref="Lot"/>) le rejoint donc avant sa cloture. Lot 52 du plan-0b5d53ce (12/12/2026).</summary>
    public bool FinDuLot { get; init; }

    /// <summary>La cle d'un champ de section dans <see cref="Valeurs"/> : « Section › Libelle » (celle de l'ecran,
    /// web/src/ecrans/formes/commun.tsx, cleChamp).</summary>
    public static string Cle(string section, string libelle) => $"{section} › {libelle}";
}

/// <summary>
/// Un geste PAR LOT (corps de <see cref="RoutesEcransGeneres.Lots"/>) : le MEME geste sur plusieurs objets, une ligne de la grille de l'ecran
/// par objet (web/src/ecrans/formes/SaisieParLot.tsx). Chaque ligne part a l'ecrivain de la procedure comme un geste unitaire
/// (<see cref="GesteDe"/>), dans SA transaction : une ligne refusee n'annule pas les autres, et aucune regle n'est recopiee pour le lot.
/// Lot 2 du plan-0b5d53ce (03/12/2026) : une Saisie ne traitait qu'un dossier a la fois.
/// </summary>
/// <param name="Type">Le type du geste de chaque ligne (Creer pour une Saisie).</param>
/// <param name="Communes">Les valeurs saisies UNE fois en tete du lot (la date d'arrivee, l'exercice...), cle « Section › Libelle ».</param>
/// <param name="Lignes">Les lignes, dans l'ordre de la grille : jouees dans cet ordre.</param>
public sealed record LotGestes(TypeGeste Type, IReadOnlyDictionary<string, string> Communes, LigneLot[] Lignes)
{
    /// <summary>Le nombre maximal de lignes d'UN envoi : l'ecran en a plus, le pont les envoie par paquets (Pont/EcranGenere.cs, LotAsync),
    /// chacun rendu avant le suivant -- un serveur qui tarde ne laisse jamais plus d'un paquet dans le doute.</summary>
    public const int Plafond = 25;

    /// <summary>Le geste nomme par la fiche RIG v2, comme <see cref="GesteEcran.Nom"/>.</summary>
    public string? Nom { get; init; }

    /// <summary>Vrai : « Vérifier » chaque ligne (<see cref="GesteEcran.Verifier"/>) : ses controles, rien d'ecrit.</summary>
    public bool Verifier { get; init; }

    /// <summary>L'identifiant commun a toutes les lignes du lot (<see cref="GesteEcran.Lot"/>) : celui que l'ecran tient tant que le lot n'est
    /// pas ferme (une ligne corrigee puis revalidee reste du lot, SaisieParLot.tsx), sinon pose par le pont avant le decoupage en paquets ;
    /// absent, le serveur en donne un a l'envoi.</summary>
    public string? Identifiant { get; init; }

    /// <summary>Vrai (par defaut) : apres cet envoi, aucune ligne du lot n'attend -- l'ecran n'en retient aucune en rouge, ou l'appelant envoie le
    /// lot entier d'un coup. Faux : des lignes restent a corriger, le lot reste ouvert. Le serveur le dit a la derniere ligne
    /// (<see cref="GesteEcran.FinDuLot"/>). Lot 52 du plan-0b5d53ce (12/12/2026).</summary>
    public bool Fin { get; init; } = true;

    /// <summary>Le geste unitaire de <paramref name="ligne"/> : ses objets, les valeurs communes puis les siennes (une valeur de la ligne
    /// prime sur la valeur commune de meme cle), le nom et « Vérifier » du lot.</summary>
    public GesteEcran GesteDe(LigneLot ligne)
    {
        var valeurs = new Dictionary<string, string>(Communes, StringComparer.Ordinal);
        foreach (var (cle, valeur) in ligne.Valeurs) valeurs[cle] = valeur;
        return new GesteEcran(Type, ligne.Ids, valeurs) { Nom = Nom, Verifier = Verifier, Lot = Identifiant };
    }
}

/// <summary>Une ligne d'un lot : un objet.</summary>
/// <param name="Cle">Le repere de la ligne dans la grille de l'ecran, rendu avec son resultat (<see cref="ResultatLigneLot.Cle"/>) ; unique
/// dans le lot.</param>
/// <param name="Ids">Les objets vises par la ligne (<see cref="GesteEcran.Ids"/>) ; vide pour une creation.</param>
/// <param name="Valeurs">Les valeurs PROPRES a la ligne (le numero de gestion du dossier...), cle « Section › Libelle ».</param>
public sealed record LigneLot(string Cle, string[] Ids, IReadOnlyDictionary<string, string> Valeurs);

/// <summary>Ce que le lot a donne : le resultat de CHAQUE ligne, dans l'ordre du lot.</summary>
public sealed record ResultatLot(ResultatLigneLot[] Lignes);

/// <summary>Le resultat d'une ligne du lot : celui de son geste unitaire (fait, refuse avec ses champs en rouge, verifie, sans ecrivain).</summary>
public sealed record ResultatLigneLot(string Cle, ResultatGeste Resultat);

/// <summary>Ce que le geste a donne.</summary>
/// <param name="Fait">Vrai : ecrit dans la base du greffe (et trace au journal des gestes).</param>
/// <param name="Message">Ce que l'ecran dit : ce qui est fait, ou pourquoi rien ne l'est (le message de RIG v2).</param>
public sealed record ResultatGeste(bool Fait, string Message)
{
    /// <summary>Vrai : la procedure n'a pas d'ecrivain pour ce geste ; rien n'est ecrit (l'ecran dit « Demonstration »).</summary>
    public bool SansEcrivain { get; init; }

    /// <summary>Un refus : CE QUE L'AGENT DOIT CORRIGER, champ par champ ou ligne par ligne -- l'ecran met chacun en rouge avec son
    /// message (web/src/ecrans/formes/commun.tsx) ; <see cref="Message"/> les resume. Vide : un refus sans champ (demande close...), ou
    /// un geste fait. Lot 1 du plan-0b5d53ce (03/12/2026) : un geste refuse ne rendait qu'une phrase.</summary>
    public ChampEnErreur[] Erreurs { get; init; } = [];

    /// <summary>Vrai : un geste « Vérifier » (<see cref="GesteEcran.Verifier"/>) dont tous les controles passent ; rien n'est ecrit.</summary>
    public bool ControlesPasses { get; init; }

    /// <summary>Vrai : un geste FAIT dont une suite n'a pas abouti (les documents d'une commande validee non edites, leur mail non
    /// demande) : l'ecran dit <see cref="Message"/> en avertissement, pas en succes -- l'agent doit le lire, pas le croire fait
    /// (CommandesWebViewModel.cs:2377-2383 et :2416-2427 de NéoRIG). Lot 2 du plan-d8defb72 (03/12/2026).</summary>
    public bool Avertissement { get; init; }

    /// <summary>Les objets ecrits (un objet cree porte ici son nouvel identifiant).</summary>
    public string[] Ids { get; init; } = [];

    /// <summary>Le fichier que le geste produit pour le POSTE, comme RIG v2 l'ecrit dans un dossier choisi (un export) ; l'ecran
    /// l'enregistre (web/src/ecrans/formes/commun.tsx, useGeste). Null : aucun fichier. Lot 16 du plan-f4fb097f (28/11/2026).</summary>
    public FichierGeste? Fichier { get; init; }

    /// <summary>Ce que RIG v2 PRE-REMPLIT a l'ecran pour cette saisie, par cle « Section › Libelle » (<see cref="GesteEcran.Cle"/>) : la date
    /// d'arrivee, l'exercice non depose qu'il coche d'office..., au format de saisie de l'ecran (« 2026-12-03 » pour une date). L'ecran en
    /// remplit les champs restes vides, sans toucher a ce que l'agent a saisi (web/src/ecrans/formes/FormeSaisie.tsx). Vide : rien a
    /// proposer. Lot 5 du plan-0b5d53ce (03/12/2026) : RIG v2 pre-remplit sa fiche, la V3 laissait l'agent tout ressaisir.
    /// Lot 3 du meme plan : un « Vérifier » dont les controles passent rend aussi ce que l'ecrivain a CALCULE avant d'ecrire
    /// (GesteEnCours.Proposer) -- les articles du tableau de facturation de RIG v2, que l'agent voit et modifie avant « Créer ».</summary>
    public IReadOnlyDictionary<string, string> Propositions { get; init; } = new Dictionary<string, string>();

    /// <summary>Ce que l'ecran REMPLACE dans un champ deja saisi, par cle « Section › Libelle » (<see cref="GesteEcran.Cle"/>) : le numero de
    /// compte que « Compléter » (frmClient.frm cmdCompleteCompte :2006) propose a partir du prefixe tape. Au refus comme au « Vérifier » ;
    /// l'ecran pose la valeur MEME si l'agent a deja tape quelque chose (Propositions ne remplit que les champs vides). Vide : rien a remplacer.
    /// Lot 21 du plan-0b5d53ce (07/12/2026) : le socle ne remplaçait pas le préfixe tapé.</summary>
    public IReadOnlyDictionary<string, string> Remplacements { get; init; } = new Dictionary<string, string>();

    /// <summary>Les editions qu'un geste FAIT a mises dans la file (v2.DEMANDE_EDITION de ses demandes), comme le tableau des editions que
    /// RIG v2 montre apres la validation : document, destinataire, file, etat. Vide : aucune edition, ou un ecrivain qui ne les rend pas.
    /// Lot 5 du plan-0b5d53ce (03/12/2026, decision du chef : « le lot 5 montre sur le DCA les editions de la demande »).</summary>
    public EditionGeste[] Editions { get; init; } = [];

    /// <summary>L'ecran que le geste OUVRE dans son onglet, sur la fiche d'un objet, comme RIG v2 ouvre un autre processus SUR l'objet de la
    /// ligne (« this.Processus.Executer(eCodeProcessus.VGED, depotRcs) », PROC_ACTREJ_CMD_WEB OPE_RESULTATS.cs:62-80) : l'onglet de
    /// <see cref="OuvertureEcran.Code"/> s'ouvre sur la fiche <see cref="OuvertureEcran.Id"/> (web/src/ecrans/formes/commun.tsx, useGeste et
    /// useFicheOuverte). Null : rien a ouvrir. Lot 19 du plan-0b5d53ce (04/12/2026).</summary>
    public OuvertureEcran? Ouvrir { get; init; }

    /// <summary>La saisie qu'un geste FAIT enchaine, comme la validation rapide d'un DCA dans RIG v2 ouvre la regularisation suivante : l'ecran
    /// l'ouvre a la place du recapitulatif. Null : rien a enchainer. Lot 23 du plan-30d57fd7 (31/12/2026).</summary>
    public SaisieSuivante? Suivante { get; init; }
}

/// <summary>La saisie qui suit : ce qu'elle est (« demande D2600001 »), et ce qu'elle apporte, comme <see cref="LigneLue.Saisies"/>.</summary>
public sealed record SaisieSuivante(string Nom, IReadOnlyDictionary<string, string> Saisies);

/// <summary>Un ecran a ouvrir apres un geste, sur une fiche : son code (un descripteur de Pont/EcransGeneres/, « PROC_VDOSSIER »), le groupe et
/// l'identifiant d'une ligne de SON lecteur (LigneLue.Groupe et LigneLue.Id : « Dossier RCS », « D-123 » chez LecteurDossierRcs), lue par la
/// route des fiches sans aucune recherche -- RIG v2 ouvre l'objet, il ne le cherche pas --, et le nom montre en tete de la fiche.</summary>
public sealed record OuvertureEcran(string Code, string Groupe, string Id, string Nom);

/// <summary>Une edition mise dans la file par un geste : le document (DMNED_LIBELLE_DOCUMENT), son destinataire, sa file d'impression
/// (DMNED_LOT ; vide : edition immediate) et son etat (la phase de traitement de RIG v2, en mots : « à générer »...).</summary>
public sealed record EditionGeste(string Document, string Destinataire, string File, string Etat)
{
    /// <summary>La demande d'edition (DMNED_ID_DMNED) : de quoi ouvrir son document (RoutesEcransGeneres.DocumentEdition). Lot 5 du
    /// plan-0b5d53ce (decision du chef : « ouvre le document produit »).</summary>
    public int IdEdition { get; init; }

    /// <summary>Vrai : le service d'edition de RIG v2 a produit le document (DMNED_NUM_DOCUMENT_EDITION, un document de GED_RIG) : il
    /// s'ouvre. Faux : pas encore produit.</summary>
    public bool Produite { get; init; }
}

/// <summary>Le document produit d'une edition (son document de GED_RIG, tel que RIG v2 l'affiche : Document.AffichageByIdDemandeEdition,
/// RigTools\DOCUMENT\Document.cs:559) : le nom de son fichier, son type (« application/pdf », une image ; null pour un format qu'aucune
/// visionneuse de la V3 n'ouvre -- un Word .doc, que RIG v2 ouvre avec Word), son contenu ; sans contenu, le motif.</summary>
public sealed record DocumentEdition(string Nom, string? Type, byte[]? Contenu, string? Motif = null);

/// <summary>Ce qu'un controle de RIG v2 demande de corriger : un champ saisi, ou une ligne cochee.</summary>
/// <param name="Champ">La cle du champ dans <see cref="GesteEcran.Valeurs"/> : « Section › Libelle » (<see cref="GesteEcran.Cle"/>) pour un
/// champ de section, le libelle d'un parametre ou d'une colonne ; vide quand l'erreur porte sur la ligne <see cref="Id"/> entiere.</param>
/// <param name="Message">Le message de RIG v2, au mot pres (celui que l'ecran ecrit sous le champ).</param>
public sealed record ChampEnErreur(string Champ, string Message)
{
    /// <summary>La ligne visee (<see cref="LigneLue.Id"/>) quand l'erreur porte sur un objet coche (File : « Pas de juge ») ; null pour une
    /// saisie.</summary>
    public string? Id { get; init; }
}

/// <summary>Un fichier rendu par un geste : son nom (celui de RIG v2) et son texte entier.</summary>
public sealed record FichierGeste(string Nom, string Contenu)
{
    /// <summary>Vrai : <see cref="Contenu"/> porte les OCTETS du fichier en base64 (un classeur .xlsx, que l'ecran enregistre tel quel) ;
    /// faux : son texte. Lot 21 du plan-f4fb097f (28/11/2026) : le classeur de l'« Export Excel » (EcrivainListesExcel.cs).</summary>
    public bool EnBase64 { get; init; }
}
