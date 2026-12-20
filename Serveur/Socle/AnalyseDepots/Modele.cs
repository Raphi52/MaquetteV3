using System.Text.Json.Serialization;

namespace RigV3.Serveur.Socle.AnalyseDepots;

// LE MODELE DE L'ANALYSE DES DEPOTS DE COMPTES ANNUELS DEMATERIALISES (DCA). Lot 1 du plan-d1e0a60a, cadrage : docs/analyse-dca/cadrage.md.
//
// Une analyse est une suite de CONTROLES ; chacun rend un VERDICT (Conforme, Non conforme, Je ne sais pas, Sans objet) et sa PREUVE :
// la valeur trouvee, la valeur attendue, et d'ou chacune vient -- un champ de la base (« v2.DEMAT_DCA.DMTDCA_CODE_IDENTIFIANT ») ou une
// piece, sa page et la phrase recopiee. Jamais de silence : un controle qui ne peut pas trancher rend « Je ne sais pas » et sa raison ;
// une analyse qui ne peut pas tourner rend l'etat « Impossible » et sa raison.
//
// Deux etages (MoteurAnalyse.cs) : 1. les regles sans IA (ReglesDca.cs) sur la base, le flux, le JSON INPI et le classement des pieces
// (ILecteurPieces) ; 2. la lecture IA (ILecteurIa) par QUESTIONS FERMEES sur une piece, qui doit citer page et phrase -- les comparaisons
// de montants sont faites par le code (ReglesDca.SurValeurs), jamais par l'IA.
//
// Qui implemente quoi : ILecteurPieces -> lot 2 (LecturePdf.cs, ClassementPieces.cs) ; ILecteurIa et le catalogue des ControleIa -> lot 3
// (LecteurIa.cs, QuestionsDca.cs, GardeCitation.cs) ; le stockage de l'Analyse (tables soc.*) -> lot 4.

/// <summary>Le verdict d'un controle.</summary>
[JsonConverter(typeof(JsonStringEnumConverter<Verdict>))]
public enum Verdict
{
    /// <summary>Ce qui est attendu est trouve, preuve a l'appui.</summary>
    Conforme,
    /// <summary>Ce qui est trouve contredit ce qui est attendu, preuve a l'appui.</summary>
    NonConforme,
    /// <summary>Le controle ne peut pas trancher : sa raison dit pourquoi (piece illisible, lecture IA non branchee...).</summary>
    JeNeSaisPas,
    /// <summary>Le controle ne s'applique pas a ce depot (aucune confidentialite demandee, pas de commissaire aux comptes...).</summary>
    SansObjet,
}

/// <summary>L'etat d'une analyse.</summary>
[JsonConverter(typeof(JsonStringEnumConverter<EtatAnalyse>))]
public enum EtatAnalyse { EnCours, Finie, Impossible }

/// <summary>La synthese d'une analyse finie (cadrage, « Ce que le greffier doit obtenir », point 4).</summary>
[JsonConverter(typeof(JsonStringEnumConverter<Synthese>))]
public enum Synthese
{
    /// <summary>Tous les controles sont Conformes ou Sans objet.</summary>
    PretAValider,
    /// <summary>Aucun Non conforme, au moins un Je ne sais pas : le greffier regarde les controles douteux.</summary>
    AReviser,
    /// <summary>Au moins un Non conforme : un texte de reclamation est propose.</summary>
    AReclamer,
}

/// <summary>
/// D'ou vient une valeur : un CHAMP de la base ou du flux (son nom complet, ex. « v2.DEMAT_DCA.DMTDCA_CODE_IDENTIFIANT (flux 89220) »),
/// ou une PIECE, sa PAGE (1 = la premiere) et la PHRASE recopiee de cette page. L'un ou l'autre, jamais vide. <see cref="Lecture"/> : comment
/// la page a ete lue quand ce n'est pas sa couche texte -- « lue par reconnaissance de texte (confiance 91 %) » pour une page scannee
/// (PagePiece.Reconnaissance, OcrPages.cs) : le greffier sait que la phrase vient d'une lecture d'image.
/// </summary>
public sealed record Source(string? Champ = null, string? Piece = null, int? Page = null, string? Phrase = null, string? Lecture = null)
{
    public static Source DeChamp(string champ) => new(Champ: champ);
    public static Source DePiece(string piece, int page, string phrase) => new(Piece: piece, Page: page, Phrase: phrase);
    /// <summary>La page <paramref name="page"/> de <paramref name="piece"/>, avec la facon dont elle a ete lue (reconnaissance de texte).</summary>
    public static Source DePiece(PieceFlux piece, int page, string phrase)
        => new(Piece: piece.Fichier, Page: page, Phrase: phrase, Lecture: piece.Pages.FirstOrDefault(p => p.Numero == page)?.Reconnaissance);

    /// <summary>Vrai si la source designe vraiment quelque chose (un champ, ou une piece avec sa page et sa phrase).</summary>
    [JsonIgnore]
    public bool Complete => !string.IsNullOrWhiteSpace(Champ)
                            || (!string.IsNullOrWhiteSpace(Piece) && Page is > 0 && !string.IsNullOrWhiteSpace(Phrase));

    public override string ToString() => !string.IsNullOrWhiteSpace(Champ) ? Champ! : $"{Piece}, page {Page}{(Lecture is null ? "" : ", " + Lecture)} : « {Phrase} »";
}

/// <summary>La preuve d'un verdict : ce qui est trouve et d'ou, ce qui est attendu et d'ou.</summary>
public sealed record Preuve(string Trouve, Source DeTrouve, string Attendu, Source DAttendu);

/// <summary>
/// Le resultat d'UN controle. <see cref="Id"/> est STABLE d'une version du moteur a l'autre (le banc de fiabilite et les avis des greffiers
/// s'y rattachent) ; il reprend l'id de RIG v2 quand le controle existait (IADca.cs:36-134), en minuscules avec des « _ ».
/// <see cref="Preuve"/> est toujours la pour Conforme, Non conforme et Sans objet ; elle peut manquer pour Je ne sais pas (rien a citer),
/// la <see cref="Raison"/> dit alors pourquoi. <see cref="MotifReclamation"/> : le motif propose au greffier si le controle est Non conforme.
/// <see cref="Etage"/> : 1 (regle sans IA) ou 2 (lecture IA, ou regle de code sur des valeurs lues par l'IA).
/// </summary>
public sealed record ResultatControle(string Id, string Libelle, string Theme, Verdict Verdict, Preuve? Preuve, string Raison,
                                      string? MotifReclamation, int Etage);

/// <summary>
/// L'analyse d'UN flux DEMAT_DCA (v2.DEMAT_DCA.DMTDCA_ID_DMTDCA). <see cref="VersionMoteur"/> : la version des regles qui l'a produite
/// (MoteurAnalyse.Version), pour que le banc compare des analyses comparables. <see cref="Raison"/> : celle d'un etat Impossible.
/// <see cref="Synthese"/> est nulle tant que l'analyse n'est pas finie ; <see cref="TexteReclamation"/> n'existe que pour « A reclamer ».
/// </summary>
public sealed record Analyse(int IdFlux, string VersionMoteur, EtatAnalyse Etat, string? Raison, IReadOnlyList<ResultatControle> Resultats,
                             Synthese? Synthese, string? TexteReclamation, DateTime Le);

// ---------------------------------------------------------------------------------------------------------------------------------
// LES PIECES D'UN FLUX (lot 2 implemente ILecteurPieces).
// ---------------------------------------------------------------------------------------------------------------------------------

/// <summary>
/// Ce qu'une page ou un passage de piece contient, tel que le CLASSEMENT des pieces le reconnait (lot 2, ClassementPieces.cs). Les noms
/// suivent les controles de presence de RIG v2 (IADca.cs : presence_bilan_actif, presence_compte_de_resultat, presence_annexes...).
/// </summary>
[JsonConverter(typeof(JsonStringEnumConverter<NaturePiece>))]
public enum NaturePiece
{
    BilanActif,
    BilanPassif,
    CompteResultat,
    Annexe,
    DeclarationConfidentialite,
    /// <summary>Le bilan simplifie publie d'une moyenne entreprise (presentation simplifiee, C. com. L.232-25).</summary>
    BilanSimplifie,
    RapportCommissaireComptes,
    /// <summary>La proposition d'affectation du resultat et la resolution d'affectation votee (proces-verbal, decision de l'associe unique).</summary>
    AffectationResultat,
    RapportGestion,
    Autre,
    /// <summary>Le compte de resultat publie sous forme simplifiee (moyenne entreprise, C. com. L.232-25 ; piece INPI PJ_151) -- RIG v2 :
    /// presence_compte_de_resultat_simplifie. Le compte de resultat simplifie du regime fiscal simplifie (2033-B) est un CompteResultat.</summary>
    CompteResultatSimplifie,
    /// <summary>Le tableau des resultats des cinq derniers exercices (piece INPI PJ_128) -- RIG v2 : presence_tableau_5_exercices.</summary>
    TableauCinqExercices,
    /// <summary>La liste d'inventaire (piece INPI PJ_105) -- RIG v2 : presence_liste_inventaire.</summary>
    Inventaire,
}

/// <summary>
/// Une page d'une piece : son numero (1 = la premiere) et son texte. <see cref="Illisible"/> non nul = la page n'a pas pu etre lue, avec
/// la raison (« page sans texte (scan ?) », « au-dela de la limite de 200 pages ») : son <see cref="Texte"/> est alors vide.
/// <see cref="Reconnaissance"/> non nul = le texte vient de la RECONNAISSANCE DE TEXTE de l'image de la page (scan sans couche texte,
/// OcrPages.cs), pas de sa couche texte : « lue par reconnaissance de texte (confiance 91 %) », recopie dans la preuve (Source.Lecture).
/// <see cref="Recouvert"/> non nul = des lettres de la couche texte sont RECOUVERTES par une annotation qui les cache ou ecrit par-dessus
/// (une piece corrigee apres coup dans un lecteur PDF : cache blanc sur « 2024 », « 2025 » ecrit dessus, flux 88973) : <see cref="Texte"/>
/// garde l'ancien texte, la page montre la correction ; ce qui est lu sur cette page n'est peut-etre pas ce qu'elle montre
/// (LecturePdf.Recouvrements ; LecturesParLeCode.Garder ne tranche pas dessus).
/// </summary>
public sealed record PagePiece(int Numero, string Texte, string? Illisible = null, string? Reconnaissance = null, string? Recouvert = null)
{
    /// <summary>Vrai si la page n'apporte aucun texte : illisible, ou texte vide (un scan sans couche texte).</summary>
    [JsonIgnore]
    public bool SansTexte => Illisible is not null || string.IsNullOrWhiteSpace(Texte);
}

/// <summary>
/// Ce que le classement a reconnu sur une page : la nature, la page, et la phrase qui l'a fait reconnaitre (la preuve). <see cref="Doute"/>
/// non nul = classement INCERTAIN, avec la raison : la nature n'est annoncee que par le nom du fichier (aucune page ne porte son titre,
/// <see cref="Phrase"/> est alors le nom du fichier et non une phrase de la page), ou le texte la montre dans une piece dont le nom annonce
/// autre chose. Un controle ne conclut pas sur un reperage douteux (ReglesDca.Presence : « Je ne sais pas »).
/// </summary>
public sealed record Reperage(NaturePiece Nature, int Page, string Phrase, string? Doute = null)
{
    /// <summary>Vrai si le reperage est sur : la phrase est sur la page et rien ne le contredit.</summary>
    [JsonIgnore]
    public bool Sur => Doute is null;
}

/// <summary>
/// UNE piece du flux : son nom de fichier (tel que dans le dossier du flux), ses pages, ce que le classement y a reconnu. <see cref="Illisible"/>
/// non nul = la piece entiere n'a pas pu etre ouverte (PDF corrompu, protege...), avec la raison ; ses pages sont alors vides.
/// </summary>
public sealed record PieceFlux(string Fichier, IReadOnlyList<PagePiece> Pages, IReadOnlyList<Reperage> Reperages, string? Illisible = null)
{
    /// <summary>Les pages sans texte de la piece (toutes si la piece est illisible).</summary>
    public IEnumerable<string> PagesIllisibles()
        => Illisible is not null ? [$"{Fichier} : {Illisible}"]
         : Pages.Where(p => p.SansTexte).Select(p => $"{Fichier}, page {p.Numero}{(p.Illisible is { } r ? $" : {r}" : " : page sans texte")}");
}

/// <summary>
/// TOUTES les pieces d'un flux. <see cref="Emplacement"/> : le dossier lu (\\serveur\INTEGRATION_BILANS_DEMAT$\0000089220), pour la preuve.
/// <see cref="Introuvables"/> non nul = le dossier des pieces est absent ou vide, ou n'a pas pu etre lu : l'analyse est alors « Impossible »
/// avec cette raison (cadrage, « Cas limites d'entree » : « pieces introuvables (chemin) »).
/// </summary>
public sealed record PiecesDuFlux(string Emplacement, IReadOnlyList<PieceFlux> Pieces, string? Introuvables = null)
{
    public static PiecesDuFlux Introuvable(string emplacement, string raison) => new(emplacement, [], raison);
}

/// <summary>
/// La lecture des pieces d'un flux DEMAT_DCA (lot 2). Contrat :
///   - rend TOUTES les pieces du dossier du flux (tous les PDF, pas seulement les PJ*.pdf qu'envoyait RIG v2, CommunicationIA.cs:234) ;
///   - chaque page porte son texte ; une page sans texte (scan) ou non lue (limite de taille) le dit par <see cref="PagePiece.Illisible"/> ;
///   - chaque piece porte ses <see cref="Reperage"/> (nature, page, phrase) : c'est de la que viennent les controles de presence ;
///   - dossier absent, vide ou illisible : <see cref="PiecesDuFlux.Introuvables"/> avec la raison et le chemin, JAMAIS une exception ;
///   - aucune piece n'est envoyee hors du serveur.
/// </summary>
public interface ILecteurPieces
{
    Task<PiecesDuFlux> LireAsync(int idFlux, CancellationToken ct);
}

// ---------------------------------------------------------------------------------------------------------------------------------
// LA LECTURE IA (lot 3 implemente ILecteurIa et le catalogue des ControleIa).
// ---------------------------------------------------------------------------------------------------------------------------------

/// <summary>La forme de la reponse attendue a une question fermee.</summary>
[JsonConverter(typeof(JsonStringEnumConverter<FormeReponse>))]
public enum FormeReponse
{
    /// <summary>« oui » ou « non ».</summary>
    OuiNon,
    /// <summary>Un texte court recopie de la page (un nom, une qualite, un lieu).</summary>
    Texte,
    /// <summary>Un montant en euros, chiffres seuls (« 1234567,89 ») ; le code le compare, jamais l'IA.</summary>
    Montant,
    /// <summary>Une date jj/mm/aaaa.</summary>
    Date,
}

/// <summary>Une question FERMEE posee sur une piece : son id (stable), son texte, la forme de reponse attendue.</summary>
public sealed record QuestionIa(string Id, string Texte, FormeReponse Forme);

/// <summary>
/// La reponse de la lecture IA a UNE question sur UNE piece. Elle SAIT (<see cref="Sait"/>) quand elle porte une reponse, la page ou elle
/// l'a lue et la phrase citee de cette page ; <see cref="Valeur"/> est la valeur normalisee (montant, date) quand la question en demande
/// une. Sinon c'est « je ne sais pas » et <see cref="Raison"/> dit pourquoi (piece illisible, delai depasse, citation introuvable sur la
/// page -- garde du lot 3, GardeCitation.cs). Une implementation ne leve jamais : un echec est un « je ne sais pas » avec sa raison.
/// </summary>
public sealed record ReponseIa(string? Reponse, int? Page, string? Citation, string? Valeur, string? Raison)
{
    [JsonIgnore]
    public bool Sait => Raison is null && !string.IsNullOrWhiteSpace(Reponse) && Page is > 0 && !string.IsNullOrWhiteSpace(Citation);

    public static ReponseIa Trouvee(string reponse, int page, string citation, string? valeur = null) => new(reponse, page, citation, valeur, null);
    public static ReponseIa JeNeSaisPas(string raison) => new(null, null, null, null, raison);
}

/// <summary>
/// La lecture IA (lot 3), derriere une porte unique DESACTIVEE par defaut : aucune piece d'un greffe ne part vers un service exterieur sans
/// decision de l'utilisateur (cadrage, contraintes HARD). Elle repond a UNE question fermee sur UNE piece ; elle ne juge pas.
/// </summary>
public interface ILecteurIa
{
    Task<ReponseIa> RepondreAsync(QuestionIa question, PieceFlux piece, CancellationToken ct);
}

/// <summary>
/// Le jugement d'une reponse IA par le CODE : le verdict, la valeur attendue et sa source (un champ de la base, ex. les dirigeants pour le
/// signataire), la raison lisible.
/// </summary>
public sealed record Jugement(Verdict Verdict, string Attendu, Source DAttendu, string Raison);

/// <summary>
/// Ce qu'un controle de l'etage 2 rend SANS poser sa question, d'apres la seule base : Sans objet (pas de commissaire aux comptes, aucune
/// confidentialite demandee, societe a plusieurs associes), preuve a l'appui ; ou Je ne sais pas quand la base ne dit pas s'il s'applique.
/// </summary>
public sealed record SansLecture(Verdict Verdict, Preuve? Preuve, string Raison);

/// <summary>
/// Un controle de l'etage 2 : une question fermee posee a la lecture IA sur la piece de nature <see cref="Piece"/>, et la regle de CODE qui
/// juge la reponse (<see cref="Juger"/>, appelee seulement si la reponse « sait »). <see cref="AvantLecture"/> (facultatif) dit, d'apres la
/// base, si le controle s'applique : un resultat non nul est rendu tel quel, sans question ni piece (un depot sans commissaire aux comptes
/// n'a pas a attendre la lecture d'un rapport qui n'existe pas). Le catalogue est celui du lot 3 (QuestionsDca.cs) ; MoteurAnalyse le recoit
/// en parametre.
/// </summary>
public sealed record ControleIa(string Id, string Libelle, string Theme, NaturePiece Piece, QuestionIa Question, string? MotifReclamation,
                               Func<ReponseIa, DossierDca, Jugement> Juger, Func<DossierDca, SansLecture?>? AvantLecture = null);

/// <summary>
/// Une VALEUR que des regles de code ont besoin de lire dans une piece (total du bilan, chiffre d'affaires, capital, resultat...) : la
/// question posee a la lecture IA, sans verdict propre. Les regles qui s'en servent sont dans ReglesDca.SurValeurs ; la liste est
/// ReglesDca.LecturesValeurs.
/// </summary>
public sealed record LectureValeur(string Id, string Libelle, NaturePiece Piece, QuestionIa Question);

/// <summary>Une valeur lue par l'IA, avec sa source (piece, page, phrase citee).</summary>
public sealed record ValeurLue(string Id, string Valeur, Source Source);
