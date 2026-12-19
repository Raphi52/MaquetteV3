using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace RigV3.Serveur.Socle.AnalyseDepots;

/// <summary>
/// LES CONTROLES D'UN DCA DEMATERIALISE QUI SE TRANCHENT SANS IA (etage 1), et les regles de CODE sur les valeurs que la lecture IA a citees
/// (montants : <see cref="SurValeurs"/>). Chaque controle rend son verdict ET sa preuve (Modele.cs). Lot 1 du plan-d1e0a60a.
///
/// POINT DE DEPART : la liste des controles de l'IA de RIG v2 (D:\RigApplication\Source\Outils\DLL\RigServiceWeb\IADca.cs:36-134,
/// eTypeControle) et les controles transverses de sa reponse (IADca.cs CorrespondanceGlobale : coherenceNiveauxConfi, coherenceHolding,
/// verificationExerciceDejaDepose ; cadrage : capital_social_bilan_vs_kbis, verification_date_fin_societe,
/// verification_continuite_exercices_kbis). Les id de RIG v2 sont gardes quand le controle existait.
///
/// FAITS ICI, SANS IA, parce que la base, le flux, le JSON INPI ou le CLASSEMENT des pieces (lot 2) suffisent a trancher :
///   - verification_siren, verification_denomination, verification_date_cloture : concordance flux (v2.DEMAT_DCA) / JSON INPI / dossier RCS ;
///     cloture_statutaire : la cloture contre INSPM_CLOTURE_STATUTAIRE (Exercice.ErreurDateCloture de RIG v2 : lettre d'avertissement) ;
///   - verification_continuite_exercices (continuite_exercices_kbis), verification_exercice_deja_depose (depot_rectificatif, « Cohérence
///     JSON / KBIS ») -- la regle du geste de depot, ETP_EXERCICES.cs:161-180 ; verification_date_fin_societe ;
///   - coherence_niveau_confidentialite (coherenceNiveauxConfi : ce que le flux declare contre le JSON INPI) et coherence_holding
///     (coherenceHolding : « Société non holding OU holding sans confidentialité micro/petite/moyenne demandée », OPE_CONFIDENTIALITE.cs:84) ;
///   - presence_bilan_actif, presence_bilan_passif, presence_compte_de_resultat, presence_annexes / absence_annexes (dispense),
///     presence_declaration_confidentialite, presence_bilan_simplifie (presence_bilan_actif_simplifie / _passif_simplifie),
///     presence_rapport_cac, presence_affectation_resultat : la piece est reconnue par le classement (Reperage : piece, page, phrase) ;
///     fichiers_declares (les DMTDCA_NOM_FICHIER* sont dans le dossier) ; bilan_lisible (chaque page a son texte) ;
///   - lot 10 : verification_frais_dca (les relances et l'injonction de deposer de l'exercice, dues a l'arrivee du flux, que le panier paye
///     au guichet unique ne porte pas -- motif 9PAYINPI de RIG v2), verification_greffe (le dossier RCS est rattache au greffe qui recoit le
///     flux : son siege, sinon son etablissement principal, dans le ressort -- motif INITG) et verification_date_piece (la date de cloture
///     IMPRIMEE sur le bilan et le compte de resultat, lue par expressions regulieres dans le texte des pieces, reconnaissance de texte comprise) ;
///   - lot 11 (dca-1.4.0), definitions relues dans les reponses de l'IA de RIG v2 (DMTDCA_JSON_IA : libelle, explication, valeurAttendue,
///     valeurTrouvee ; le code de son service n'est pas dans RigApplication) : coherence_forme_juridique (la forme imprimee avec la
///     denomination et le capital, « X, SAS au capital de … », contre celle du registre -- « si présente », comme RIG v2),
///     coherence_type_entreprise (la categorie que nomme la declaration de confidentialite -- micro, petite, moyenne entreprise -- contre le
///     niveau demande), presence_articles_legaux (la declaration cite l'article L.232-25 ; presence_texte_legal de RIG v2 est le meme
///     controle sur la declaration du compte de resultat) et presence_donnees_chiffrees_compte_resultat (le compte de resultat confidentiel
///     n'est pas chiffre dans une piece publiee -- motif « retirer le compte de résultat de la pièce du bilan ») ;
///   - lot 16 (dca-1.6.0) : presence_affectation_resultat n'est Conforme que si le CODE lit, dans le proces-verbal reconnu, la phrase qui
///     affecte le resultat a une destination (LecturesParLeCode.PresenceAffectation) ; valeur_bilan_vs_pvag est d'abord tranche par le code
///     sur les deux montants qu'il lit (LecturesParLeCode.ResultatBilanPv), et <see cref="RegleResultat"/> passe au centime ;
///   - lot 17 (dca-1.7.0) : capital_social_bilan_vs_kbis et taille_entreprise sont d'abord tranches par le code sur les lignes du bilan et du
///     compte de resultat qu'il lit (LecturesParLeCode.CapitalDuBilan, TailleSurLesChiffres), et <see cref="RegleCapital"/> passe au centime ;
///   - REGLES DE CODE SUR VALEURS LUES (<see cref="SurValeurs"/>) : taille_entreprise (coherence_taille_entreprise : la confidentialite
///     ou la presentation simplifiee demandee contre les seuils de taille), capital_social_bilan_vs_kbis, valeur_bilan_vs_pvag. Les
///     montants sont CITES par la lecture IA (<see cref="LecturesValeurs"/>) ; la comparaison est faite ICI, jamais par l'IA (cadrage).
///
/// RELEVENT DE LA LECTURE IA (lot 3, QuestionsDca.cs), parce qu'il faut COMPRENDRE le contenu d'une page, ce que ni la base ni le
/// classement ne disent : presence_signature, verification_date_lieu_signature, verification_signataire_kbis, verification_qualite_signataire,
/// verification_identite_signataire, validite_juridique_signature (qui signe, ou, quand, en quelle qualite -- le code compare ensuite le nom
/// lu aux dirigeants de DossierDca) ; verification_identifiant_entreprise (le SIREN IMPRIME sur la piece) ; presence_resolution_approuvee / absence_resolution_approuvee (la resolution est-elle VOTEE), mention_associe_unique ;
/// coherence_type_document, coherence_titre_intitule, presence_forme_juridique ; presence_extrait_seul / absence_extrait_seul, presence_document_complet, presence_mot_inventaire,
/// presence_liste_inventaire, presence_tableau_5_exercices ; verification_case_rapport_cac, presence_signature_cac,
/// verification_rapport_complet, verification_type_rapport ; presence_compte_de_resultat_simplifie ; la confidentialite « encapsulee »
/// (une declaration cachee dans le bilan ou le PV : il faut lire le contenu de la page).
///
/// SANS PIECES LUES (aucun lecteur, ou dossier introuvable) : les controles de pieces rendent « Je ne sais pas » avec la raison ; une page
/// sans texte rend « Je ne sais pas : pièce illisible (fichier, page n) » pour ce qui pourrait s'y trouver (cadrage, cas limites).
/// UN CONTROLE QUI LEVE rend « Je ne sais pas : erreur du contrôle » : jamais de silence, jamais d'analyse entiere perdue.
/// </summary>
public static partial class ReglesDca
{
    // Les themes (les regroupements de RIG v2, IADca.eTypeRegroupement, plus les exercices : OPE_CONTROLE_EXERCICES.cs).
    public const string ThemeDossier = "Contrôle dossier", ThemeExercices = "Exercices", ThemeConfidentialite = "Confidentialité",
                        ThemePieces = "Cohérence des pièces";

    // Les id stables des controles de l'etage 1.
    public const string Siren = "verification_siren", Denomination = "verification_denomination", DateCloture = "verification_date_cloture",
                        ClotureStatutaire = "cloture_statutaire", ContinuiteExercices = "verification_continuite_exercices",
                        ExerciceDejaDepose = "verification_exercice_deja_depose", FinSociete = "verification_date_fin_societe",
                        NiveauConfidentialite = "coherence_niveau_confidentialite", Holding = "coherence_holding",
                        FichiersDeclares = "fichiers_declares", PagesLisibles = "bilan_lisible",
                        PresenceBilanActif = "presence_bilan_actif", PresenceBilanPassif = "presence_bilan_passif",
                        PresenceCompteResultat = "presence_compte_de_resultat", PresenceAnnexes = "presence_annexes",
                        PresenceDeclaration = "presence_declaration_confidentialite", PresenceBilanSimplifie = "presence_bilan_simplifie",
                        PresenceRapportCac = "presence_rapport_cac", PresenceAffectation = "presence_affectation_resultat",
                        Frais = "verification_frais_dca", GreffeCompetent = "verification_greffe", DatePiece = "verification_date_piece",
                        FormeJuridique = "coherence_forme_juridique", TypeEntreprise = "coherence_type_entreprise",
                        ArticlesLegaux = "presence_articles_legaux", ResultatPublie = "presence_donnees_chiffrees_compte_resultat";

    // Les id stables des regles de code sur valeurs lues (etage 2).
    public const string Taille = "taille_entreprise", CapitalSocial = "capital_social_bilan_vs_kbis", ResultatBilanPv = "valeur_bilan_vs_pvag";

    // Les valeurs que ces regles font lire (LectureValeur.Id) : le lot 3 n'a pas a les redefinir.
    public const string ValeurTotalBilan = "total_bilan", ValeurChiffreAffaires = "chiffre_affaires", ValeurCapital = "capital_social",
                        ValeurResultatBilan = "resultat_bilan", ValeurResultatAffectation = "resultat_affectation";

    /// <summary>Les controles de l'etage 1, dans l'ordre ou ils s'affichent : (id, libelle, theme).</summary>
    public static IReadOnlyList<(string Id, string Libelle, string Theme)> ControlesEtage1 { get; } =
    [
        (Siren, "SIREN", ThemeDossier), (Denomination, "Dénomination", ThemeDossier), (FormeJuridique, "Forme juridique imprimée et registre", ThemeDossier),
        (DateCloture, "Date de clôture", ThemeDossier),
        (ClotureStatutaire, "Clôture à la date statutaire", ThemeDossier), (FinSociete, "Date de fin de la société", ThemeDossier),
        (GreffeCompetent, "Greffe compétent", ThemeDossier), (Frais, "Frais de relance et d'injonction à régler", ThemeDossier),
        (ContinuiteExercices, "Continuité des exercices", ThemeExercices), (ExerciceDejaDepose, "Exercice déjà déposé", ThemeExercices),
        (NiveauConfidentialite, "Niveau de confidentialité (flux / INPI)", ThemeConfidentialite),
        (Holding, "Holding et confidentialité", ThemeConfidentialite),
        (TypeEntreprise, "Catégorie d'entreprise nommée par la déclaration", ThemeConfidentialite),
        (ArticlesLegaux, "Article L.232-25 cité par la déclaration", ThemeConfidentialite),
        (ResultatPublie, "Compte de résultat hors des pièces publiées", ThemeConfidentialite),
        (FichiersDeclares, "Fichiers déclarés par le flux", ThemePieces), (PagesLisibles, "Pièces lisibles", ThemePieces),
        (PresenceBilanActif, "Présence du bilan actif", ThemePieces), (PresenceBilanPassif, "Présence du bilan passif", ThemePieces),
        (PresenceCompteResultat, "Présence du compte de résultat", ThemePieces), (PresenceAnnexes, "Présence des annexes", ThemePieces),
        (PresenceDeclaration, "Présence de la déclaration de confidentialité", ThemePieces),
        (PresenceBilanSimplifie, "Présence du bilan simplifié", ThemePieces), (PresenceRapportCac, "Présence du rapport du commissaire aux comptes", ThemePieces),
        (PresenceAffectation, "Présence de l'affectation du résultat", ThemePieces),
        (DatePiece, "Date de clôture imprimée sur les comptes", ThemePieces),
    ];

    /// <summary>Les regles de code sur valeurs lues : (id, libelle, theme).</summary>
    public static IReadOnlyList<(string Id, string Libelle, string Theme)> ControlesSurValeurs { get; } =
    [
        (Taille, "Taille de l'entreprise et confidentialité demandée", ThemeConfidentialite),
        (CapitalSocial, "Capital social du bilan et du registre", ThemeDossier),
        (ResultatBilanPv, "Résultat du bilan et de l'affectation", ThemePieces),
    ];

    /// <summary>Les valeurs que <see cref="SurValeurs"/> fait lire dans les pieces : la question fermee posee a la lecture IA.</summary>
    public static IReadOnlyList<LectureValeur> LecturesValeurs { get; } =
    [
        new(ValeurTotalBilan, "Total du bilan", NaturePiece.BilanActif, new QuestionIa(ValeurTotalBilan,
            "Quel est le montant du TOTAL GÉNÉRAL de l'actif du bilan, colonne « Net » de l'exercice clos (pas de l'exercice précédent) ? Recopiez la ligne.", FormeReponse.Montant)),
        new(ValeurChiffreAffaires, "Chiffre d'affaires net", NaturePiece.CompteResultat, new QuestionIa(ValeurChiffreAffaires,
            "Quel est le montant du chiffre d'affaires net (total France et export) de l'exercice clos ? Recopiez la ligne.", FormeReponse.Montant)),
        new(ValeurCapital, "Capital social au bilan", NaturePiece.BilanPassif, new QuestionIa(ValeurCapital,
            "Quel est le montant du « Capital social ou individuel » inscrit au passif du bilan de l'exercice clos ? Recopiez la ligne.", FormeReponse.Montant)),
        new(ValeurResultatBilan, "Résultat de l'exercice au bilan", NaturePiece.BilanPassif, new QuestionIa(ValeurResultatBilan,
            "Quel est le montant du « Résultat de l'exercice (bénéfice ou perte) » inscrit au passif du bilan de l'exercice clos ? Une perte est négative. Recopiez la ligne.", FormeReponse.Montant)),
        new(ValeurResultatAffectation, "Résultat affecté par l'assemblée", NaturePiece.AffectationResultat, new QuestionIa(ValeurResultatAffectation,
            "Quel est le montant du résultat de l'exercice (bénéfice ou perte) que la résolution d'affectation approuvée affecte ? Une perte est négative. Recopiez la phrase.", FormeReponse.Montant)),
    ];

    // --------------------------------------------------------------------------------------------------------------------------------
    // ETAGE 1
    // --------------------------------------------------------------------------------------------------------------------------------

    /// <summary>
    /// Les controles de l'etage 1 du dossier <paramref name="d"/>. <paramref name="pieces"/> : les pieces lues, ou null si elles ne le sont
    /// pas -- <paramref name="piecesNonLues"/> dit alors pourquoi (lecteur non branche, pieces introuvables). Un controle qui leve rend
    /// « Je ne sais pas » avec l'erreur.
    /// </summary>
    public static IReadOnlyList<ResultatControle> Etage1(DossierDca d, PiecesDuFlux? pieces, string? piecesNonLues)
    {
        var p = new Pieces(pieces, piecesNonLues ?? "pièces non lues");
        var regles = new Dictionary<string, Func<Regle>>
        {
            [Siren] = () => RegleSiren(d), [Denomination] = () => RegleDenomination(d), [DateCloture] = () => RegleDateCloture(d),
            [ClotureStatutaire] = () => RegleClotureStatutaire(d), [FinSociete] = () => RegleFinSociete(d),
            [ContinuiteExercices] = () => RegleContinuite(d), [ExerciceDejaDepose] = () => RegleDejaDepose(d),
            [NiveauConfidentialite] = () => RegleNiveau(d, p), [Holding] = () => RegleHolding(d),
            [FichiersDeclares] = () => RegleFichiers(d, p), [PagesLisibles] = () => ReglePagesLisibles(p),
            [PresenceBilanActif] = () => Presence(d, p, NaturePiece.BilanActif, "le bilan actif", Toujours(d)),
            [PresenceBilanPassif] = () => Presence(d, p, NaturePiece.BilanPassif, "le bilan passif", Toujours(d)),
            [PresenceCompteResultat] = () => Presence(d, p, NaturePiece.CompteResultat, "le compte de résultat", Toujours(d)),
            [PresenceAnnexes] = () => Presence(d, p, NaturePiece.Annexe, "l'annexe", AttenduAnnexes(d)),
            [PresenceDeclaration] = () => RegleDeclaration(d, p),
            [PresenceBilanSimplifie] = () => Presence(d, p, NaturePiece.BilanSimplifie, "le bilan simplifié", AttenduBilanSimplifie(d)),
            [PresenceRapportCac] = () => Presence(d, p, NaturePiece.RapportCommissaireComptes, "le rapport du commissaire aux comptes", AttenduRapportCac(d)),
            [PresenceAffectation] = () => RegleAffectation(d, p),
            [GreffeCompetent] = () => RegleGreffe(d), [Frais] = () => RegleFrais(d), [DatePiece] = () => RegleDatePiece(d, p),
            [FormeJuridique] = () => RegleFormeJuridique(d, p), [TypeEntreprise] = () => RegleTypeEntreprise(d, p),
            [ArticlesLegaux] = () => RegleArticlesLegaux(d, p), [ResultatPublie] = () => RegleResultatPublie(d, p),
        };
        return [.. ControlesEtage1.Select(c => Jouer(c, regles[c.Id], 1))];
    }

    // --------------------------------------------------------------------------------------------------------------------------------
    // REGLES DE CODE SUR VALEURS LUES (etage 2)
    // --------------------------------------------------------------------------------------------------------------------------------

    /// <summary>
    /// Les regles de code sur les valeurs lues par l'IA (<paramref name="valeurs"/>, par LectureValeur.Id). <paramref name="manquantes"/> :
    /// pour une valeur absente, la raison (« lecture IA non branchée », « page sans texte »...). Les comparaisons sont faites ici.
    /// </summary>
    public static IReadOnlyList<ResultatControle> SurValeurs(DossierDca d, IReadOnlyDictionary<string, ValeurLue> valeurs,
                                                            IReadOnlyDictionary<string, string> manquantes)
    {
        var v = new Valeurs(valeurs, manquantes);
        var regles = new Dictionary<string, Func<Regle>>
        {
            [Taille] = () => RegleTaille(d, v), [CapitalSocial] = () => RegleCapital(d, v), [ResultatBilanPv] = () => RegleResultat(v),
        };
        return [.. ControlesSurValeurs.Select(c => Jouer(c, regles[c.Id], 2))];
    }

    // --------------------------------------------------------------------------------------------------------------------------------
    // LE RESULTAT D'UNE REGLE
    // --------------------------------------------------------------------------------------------------------------------------------

    /// <summary>Ce qu'une regle rend ; le motif n'est garde que pour un Non conforme.</summary>
    private sealed record Regle(Verdict Verdict, Preuve? Preuve, string Raison, string? Motif = null);

    private static Regle Ok(Preuve p, string raison) => new(Verdict.Conforme, p, raison);
    private static Regle Non(Preuve p, string raison, string? motif) => new(Verdict.NonConforme, p, raison, motif);
    private static Regle SansObjet(Preuve p, string raison) => new(Verdict.SansObjet, p, raison);
    private static Regle NeSaitPas(string raison, Preuve? p = null) => new(Verdict.JeNeSaisPas, p, raison);

    /// <summary>La raison d'un « Je ne sais pas » sur une page dont du texte est RECOUVERT par une annotation (PagePiece.Recouvert,
    /// LecturePdf.Recouvrements, flux 88973) : la meme pour toute regle (ici, LecturesParLeCode.Garder, MoteurAnalyse.GarderRecouvert).</summary>
    internal static string TexteRecouvert(PieceFlux piece, int page, string recouvert)
        => $"sur la page {page} de « {piece.Fichier} », du texte est recouvert par une annotation ({recouvert}) : ce qui est lu n'est peut-être pas ce que montre la page (pièce corrigée après coup ?), rien n'est conclu -- à vérifier sur la pièce";

    /// <summary>La premiere page RECOUVERTE (PagePiece.Recouvert) des <paramref name="pieces"/> que lit une regle, en raison ; null : aucune.</summary>
    private static string? Recouverte(IEnumerable<PieceFlux> pieces)
        => pieces.SelectMany(x => x.Pages.Where(pg => pg.Recouvert is not null).Select(pg => TexteRecouvert(x, pg.Numero, pg.Recouvert!))).FirstOrDefault();

    /// <summary>
    /// LE TEXTE RECOUVERT NE TRANCHE PAS (lot 20 ; relecture finale du plan, objection 2) : une regle qui conclut sur le TEXTE des pages
    /// qu'elle lit -- une date, une forme, une formule trouvee sur l'une, ou son absence de toutes -- ne tranche pas (ni Conforme, ni Non
    /// conforme, ni Sans objet) quand l'une de ces pages porte du texte recouvert par une annotation (<paramref name="recouverte"/>,
    /// <see cref="Recouverte"/>) : la couche texte lue garde l'ancien texte, l'annotation montre autre chose. « Je ne sais pas », la raison
    /// puis ce qui etait lu. La page CITEE par la preuve, elle, est gardee pour tout controle par MoteurAnalyse.GarderRecouvert.
    /// </summary>
    private static Regle SansRecouvert(Regle r, string? recouverte)
        => recouverte is null || r.Verdict == Verdict.JeNeSaisPas ? r : NeSaitPas($"{recouverte} ; lu : {r.Raison}", r.Preuve);

    private static ResultatControle Jouer((string Id, string Libelle, string Theme) c, Func<Regle> regle, int etage)
    {
        Regle r;
        try { r = regle(); }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            JournalAnalyse.Journal?.LogError(ex, "Analyse DCA : erreur du contrôle {Controle}", c.Id);
            r = NeSaitPas($"erreur du contrôle : {ex.GetType().Name} : {ex.Message}");
        }
        return new ResultatControle(c.Id, c.Libelle, c.Theme, r.Verdict, r.Preuve, r.Raison, r.Verdict == Verdict.NonConforme ? r.Motif : null, etage);
    }

    private static string Jour(DateTime? d) => d is { } x ? x.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture) : "(vide)";
    private static string Texte(string? s) => string.IsNullOrWhiteSpace(s) ? "(vide)" : s.Trim();
    internal static string Euros(decimal m) => m.ToString("#,0.##", CultureInfo.GetCultureInfo("fr-FR")).Replace('\u202f', ' ').Replace('\u00a0', ' ') + " €";

    // --------------------------------------------------------------------------------------------------------------------------------
    // CONTROLE DOSSIER
    // --------------------------------------------------------------------------------------------------------------------------------

    private static Regle RegleSiren(DossierDca d)
    {
        var flux = Chiffres(d.Flux.Siren);
        var srcFlux = Source.DeChamp(d.ChampFlux("DMTDCA_CODE_IDENTIFIANT"));
        if (d.Dossier is not { } dossier)
            return flux.Length == 0
                ? NeSaitPas("le flux ne déclare pas de SIREN et aucun dossier RCS n'est rattaché à sa demande")
                : Non(new Preuve(flux, srcFlux, "un dossier RCS de ce SIREN", Source.DeChamp("rec.DossierRcs.Siren (base du greffe)")),
                      $"aucun dossier RCS de la base ne porte le SIREN {flux} ni n'est rattaché à la demande du flux",
                      $"Le SIREN {flux} déclaré ne correspond à aucune société immatriculée au greffe.");
        var attendu = Chiffres(dossier.Siren);
        var preuve = new Preuve(Texte(flux), srcFlux, Texte(attendu), Source.DeChamp(d.ChampDossier("rec.DossierRcs.Siren")));
        if (flux.Length == 0) return Non(preuve, "le flux ne déclare pas de SIREN", "Le dépôt ne porte pas le SIREN de la société.");
        if (flux != attendu)
            return Non(preuve, $"le SIREN du flux ({flux}) n'est pas celui du dossier {dossier.NumeroGestion} ({attendu})",
                       $"Le SIREN déclaré ({flux}) n'est pas celui de la société {dossier.Denomination} ({attendu}).");
        if (d.Inpi.Lu && Chiffres(d.Inpi.Siren) is { Length: > 0 } inpi && inpi != flux)
            return Non(new Preuve(inpi, Source.DeChamp(d.ChampInpi("annualAccount.siren")), flux, srcFlux),
                       $"le JSON INPI déclare le SIREN {inpi}, la ligne du flux {flux}", $"Le SIREN déclaré à l'INPI ({inpi}) n'est pas celui du dépôt ({flux}).");
        return Ok(preuve, d.Inpi.Lu ? "le SIREN est le même dans le flux, le JSON INPI et le dossier RCS" : "le SIREN du flux est celui du dossier RCS (pas de JSON INPI)");
    }

    /// <summary>
    /// La denomination declaree (JSON INPI, sinon la ligne du flux) contre les noms du registre : denomination sociale et d'usage, ANCIENNE
    /// denomination (INSPM_DENOMINATION_USAGE_ANC), sigle et nom commercial. Meme nom au sens de <see cref="MemeNom"/> : Conforme. Sinon, avec
    /// le MEME SIREN que le dossier, la societe est identifiee et c'est son nom qui est a verifier (changement non inscrit, nom tenu par
    /// l'INPI) : « Je ne sais pas », sans reclamation -- RIG v2 ne controle pas la denomination, et aucun des 11 015 motifs de reclamation
    /// de RIG_DEV depuis 2025 ne la vise. SIREN different : Non conforme, avec motif. Lot 8 : en dca-1.1.0, 8 blocages a tort sur 167 depots
    /// de RIG_DEV valides par le greffier (ancienne denomination 4 fois, forme abregee, sigle, coop en toutes lettres, nom inconnu meme SIREN).
    /// </summary>
    private static Regle RegleDenomination(DossierDca d)
    {
        if (d.Dossier is not { } dossier) return NeSaitPas("aucun dossier RCS rattaché : rien à comparer");
        var (trouve, src, tronquee) = d.Inpi.Lu && d.Inpi.Denomination.Length > 0
            ? (d.Inpi.Denomination, Source.DeChamp(d.ChampInpi("annualAccount.companyName")), false)
            : (d.Flux.RaisonSociale, Source.DeChamp(d.ChampFlux("DMTDCA_RAISON_SOCIALE")), d.Flux.RaisonSociale.Length >= 50);
        if (string.IsNullOrWhiteSpace(trouve)) return NeSaitPas("ni le JSON INPI ni le flux ne déclarent de dénomination");
        var noms = new (string Nom, string Champ, string Quoi)[]
        {
            (dossier.Denomination, "v2.INSCRIT_PM.INSPM_DENOMINATION_STATUT", "dénomination"), (dossier.DenominationUsage, "v2.INSCRIT_PM.INSPM_DENOMINATION_USAGE", "dénomination d'usage"),
            (dossier.DenominationAncienne, "v2.INSCRIT_PM.INSPM_DENOMINATION_USAGE_ANC", "ancienne dénomination"),
            (dossier.Sigle, "v2.INSCRIT_PM.INSPM_SIGLE", "sigle"), (dossier.NomCommercial, "v2.INSCRIT_PM.INSPM_NOM_COMMERCIAL", "nom commercial"),
        }.Where(x => !string.IsNullOrWhiteSpace(x.Nom)).ToList();
        var actuels = new[] { dossier.Denomination, dossier.DenominationUsage }.Where(x => !string.IsNullOrWhiteSpace(x)).Distinct().ToList();
        var preuve = new Preuve(trouve.Trim(), src, actuels.Count > 0 ? string.Join(" / ", actuels) : "(vide)",
                                Source.DeChamp(d.ChampDossier("v2.INSCRIT_PM.INSPM_DENOMINATION_STATUT / INSPM_DENOMINATION_USAGE")));
        if (noms.Count == 0) return NeSaitPas("le dossier RCS n'a pas de dénomination", preuve);
        if (noms.FirstOrDefault(x => MemeNom(trouve, x.Nom, tronquee)) is { Nom.Length: > 0 } meme)
            return Ok(new Preuve(trouve.Trim(), src, meme.Nom.Trim(), Source.DeChamp(d.ChampDossier(meme.Champ))),
                      meme.Quoi == "dénomination" || meme.Quoi == "dénomination d'usage"
                          ? "même dénomination, aux accents, à la casse, à la ponctuation, à la forme juridique et aux abréviations près"
                          : $"c'est {(meme.Quoi == "ancienne dénomination" ? "l'ancienne dénomination" : $"le {meme.Quoi}")} inscrit au registre : même société");
        if (Chiffres(d.Flux.Siren) is { Length: > 0 } siren && siren == Chiffres(dossier.Siren))
            return NeSaitPas($"la dénomination déclarée n'est ni la dénomination, ni l'ancienne, ni le sigle, ni le nom commercial du registre, mais même SIREN que le dossier ({siren}) : la société est identifiée, son nom est à vérifier (changement non inscrit ?)", preuve);
        return Non(preuve, "la dénomination déclarée n'est pas celle du registre, et le SIREN du flux n'est pas celui du dossier",
                   $"La dénomination déclarée « {trouve.Trim()} » n'est pas celle inscrite au registre (« {(actuels.Count > 0 ? actuels[0] : noms[0].Nom)} »).");
    }

    /// <summary>
    /// La date de cloture declaree, confrontee aux autres sources. La ligne du flux (DMTDCA_DATE_CLOTURE) et le JSON INPI, s'ils la portent
    /// tous deux, doivent dire la meme date (motif de reclamation sinon). Une seule source (le cas de tout flux INPI : RIG v2 ne pose la
    /// colonne que pour les flux XBRL, DossierDca.Cloture) : elle est confrontee a l'exercice du dossier de cette date, sinon a la fin
    /// d'exercice du JSON INPI. La date IMPRIMEE sur le bilan et le compte de resultat est lue par le code dans le texte des pieces, et
    /// comparee a cette cloture : verification_date_piece (<see cref="RegleDatePiece"/>, lot 10).
    /// </summary>
    private static Regle RegleDateCloture(DossierDca d)
    {
        var flux = d.Flux.DateCloture;
        var srcFlux = Source.DeChamp(d.ChampFlux("DMTDCA_DATE_CLOTURE"));
        DateTime? inpi = d.Inpi.Lu ? d.Inpi.DateCloture ?? d.Inpi.DateFin : null;
        var srcInpi = Source.DeChamp(d.ChampInpi($"annualAccount.content.comptesAnnuels.{(d.Inpi.DateCloture is not null ? "dateCloture" : "dateFinExerciceComptable")}"));
        if (flux is { } f && inpi is { } i)
            return f.Date == i.Date
                ? Ok(new Preuve(Jour(f), srcFlux, Jour(i), srcInpi), $"même date de clôture dans le flux et le JSON INPI{ExerciceConnu(d, f)}")
                : Non(new Preuve(Jour(f), srcFlux, Jour(i), srcInpi), "le flux et le JSON INPI ne déclarent pas la même date de clôture",
                      $"La date de clôture déclarée ({Jour(f)}) n'est pas celle du dépôt INPI ({Jour(i)}).");
        var (date, src) = d.Cloture();
        if (date is not { } cloture) return NeSaitPas("ni le flux ni le JSON INPI ne déclarent de date de clôture");
        var seule = flux is null ? "seule déclarée : celle du JSON INPI (RIG v2 ne pose DMTDCA_DATE_CLOTURE que pour les flux XBRL)" : "seule déclarée : celle de la ligne du flux (pas de JSON INPI)";
        if (d.Exercices.FirstOrDefault(e => e.DateCloture == cloture) is { } exercice)
            return Ok(new Preuve(Jour(cloture), src, Jour(exercice.DateCloture), Source.DeChamp(d.ChampDossier($"v2.EXERCICE.EXRCC_DATE_CLOTURE (exercice {exercice.Id})"))),
                      $"date {seule} ; c'est celle d'un exercice du dossier");
        if (d.Inpi.Lu && d.Inpi.DateCloture is { } c && d.Inpi.DateFin is { } fin)
        {
            var preuve = new Preuve(Jour(c), src, Jour(fin), Source.DeChamp(d.ChampInpi("annualAccount.content.comptesAnnuels.dateFinExerciceComptable")));
            return c.Date == fin.Date
                ? Ok(preuve, $"date {seule} ; exercice neuf pour le dossier : la clôture INPI est la fin d'exercice INPI")
                : Non(preuve, "le JSON INPI déclare une clôture et une fin d'exercice différentes -- à revoir", null);
        }
        return NeSaitPas($"date {seule}, et aucun exercice du dossier n'est clos le {Jour(cloture)} : rien à lui comparer",
                         new Preuve(Jour(cloture), src, "(aucune autre source)", Source.DeChamp(d.ChampDossier("v2.EXERCICE"))));
    }

    private static string ExerciceConnu(DossierDca d, DateTime cloture)
        => d.Exercices.FirstOrDefault(e => e.DateCloture == cloture.Date) is { } e ? $" ; l'exercice {e.Id} du dossier a cette clôture" : "";

    /// <summary>La cloture statutaire (Exercice.ErreurDateCloture, RigMetier Depot\Exercice.cs:481-509) : hors date, RIG v2 envoie une lettre
    /// d'avertissement, il ne reclame pas -- Non conforme SANS motif de reclamation (synthese « A revoir »). La date statutaire inscrite est
    /// celle d'AUJOURD'HUI : si l'exercice precedent du registre est clos au meme jour et mois que celui-ci et qu'un exercice SUIVANT l'est a
    /// la date statutaire, elle a change apres cette cloture, qui suit la date en vigueur alors -- Conforme (lot 8 : flux 72849 de RIG_DEV,
    /// clos le 31/12/2024 et depose le 16/06/2025, date statutaire passee au 31/10 par une modification « EXER » du 30/10/2025).</summary>
    private static Regle RegleClotureStatutaire(DossierDca d)
    {
        if (d.Dossier is not { } dossier) return NeSaitPas("aucun dossier RCS rattaché : pas de clôture statutaire à comparer");
        if (d.Cloture() is not ({ } cloture, var srcCloture)) return NeSaitPas("ni le flux ni le JSON INPI ne déclarent de date de clôture");
        var statutaire = dossier.ClotureStatutaire;
        var srcStat = Source.DeChamp(d.ChampDossier("v2.INSCRIT_PM.INSPM_CLOTURE_STATUTAIRE"));
        var jjmm = cloture.ToString("ddMM", CultureInfo.InvariantCulture);
        var preuve = new Preuve(cloture.ToString("dd/MM", CultureInfo.InvariantCulture), srcCloture,
                                statutaire.Length == 4 ? $"{statutaire[..2]}/{statutaire[2..]}" : Texte(statutaire), srcStat);
        if (statutaire.Length != 4) return SansObjet(preuve, "le dossier n'a pas de clôture statutaire inscrite (personne physique ou champ vide)");
        if (!d.Exercices.Any(e => e.DateCloture < cloture.Date))
            return SansObjet(preuve, "premier exercice connu du dossier : sa clôture peut différer de la date statutaire");
        var finFevrier = (jjmm is "2802" or "2902") && (statutaire is "2802" or "2902");
        if (jjmm == statutaire || finFevrier) return Ok(preuve, "l'exercice est clos à la date statutaire");
        static string JjMm(DateTime? x) => x?.ToString("ddMM", CultureInfo.InvariantCulture) ?? "";
        var precedent = d.Exercices.Where(e => e.DateCloture < cloture.Date).OrderBy(e => e.DateCloture).Last();
        if (JjMm(precedent.DateCloture) == jjmm
            && d.Exercices.Where(e => e.DateCloture > cloture.Date).OrderBy(e => e.DateCloture).FirstOrDefault(e => JjMm(e.DateCloture) == statutaire) is { } suivant)
            return Ok(new Preuve(preuve.Trouve, srcCloture, cloture.ToString("dd/MM", CultureInfo.InvariantCulture),
                                 Source.DeChamp(d.ChampDossier($"v2.EXERCICE.EXRCC_DATE_CLOTURE (exercice {suivant.Id}, clos le {Jour(suivant.DateCloture)} à la date statutaire d'aujourd'hui ; exercice {precedent.Id}, clos le {Jour(precedent.DateCloture)} comme celui-ci)"))),
                      $"date statutaire changée après cette clôture : le registre clôt les exercices le {cloture.ToString("dd/MM", CultureInfo.InvariantCulture)} jusqu'à celui-ci, puis le {preuve.Attendu} à partir du {Jour(suivant.DateCloture)}");
        return Non(preuve, "exercice clos hors de la date statutaire : RIG v2 envoie une lettre d'avertissement (Exercice.ErreurDateCloture), il ne réclame pas", null);
    }

    /// <summary>La fin de la societe : son terme statutaire (INSPM_EXPIRATION_PM) ou sa radiation avant la cloture -- a revoir (prorogation,
    /// liquidation), pas un motif de reclamation : RIG v2 en fait un avertissement (« dossier radié », EcrivainComptesAnnuels.cs controle 7).</summary>
    private static Regle RegleFinSociete(DossierDca d)
    {
        if (d.Dossier is not { } dossier) return NeSaitPas("aucun dossier RCS rattaché : pas de date de fin à comparer");
        if (d.Cloture() is not ({ } cloture, var srcCloture)) return NeSaitPas("ni le flux ni le JSON INPI ne déclarent de date de clôture");
        if (dossier.DateRadiation is { } radiation && radiation < cloture)
            return Non(new Preuve(Jour(cloture), srcCloture, $"clôture au plus tard le {Jour(radiation)}", Source.DeChamp(d.ChampDossier("rec.DossierRcs.DateRadiation"))),
                       $"le dossier est radié depuis le {Jour(radiation)}, avant la clôture de l'exercice", null);
        if (!dossier.SansDuree && dossier.DateFinSociete is { } fin && fin < cloture)
            return Non(new Preuve(Jour(cloture), srcCloture, $"clôture au plus tard le {Jour(fin)}", Source.DeChamp(d.ChampDossier("v2.INSCRIT_PM.INSPM_EXPIRATION_PM"))),
                       $"la société a pris fin à son terme statutaire le {Jour(fin)}, avant la clôture : vérifier une prorogation ou une liquidation", null);
        var attendu = dossier.SansDuree || dossier.DateFinSociete is null ? "aucune date de fin inscrite" : $"fin de la société le {Jour(dossier.DateFinSociete)}";
        return Ok(new Preuve(Jour(cloture), srcCloture, attendu, Source.DeChamp(d.ChampDossier("v2.INSCRIT_PM.INSPM_EXPIRATION_PM / rec.DossierRcs.DateRadiation"))),
                  dossier.DateRadiation is { } r ? $"radiée le {Jour(r)}, après la clôture : les derniers comptes restent à déposer" : "la société existe à la date de clôture");
    }

    /// <summary>
    /// Le greffe qui recoit le flux est-il competent (motif INITG de RIG v2, « Incompétence territoriale du greffe ») ? La base seule, jamais
    /// la piece : le dossier RCS du depot et le ressort du greffe de la base (v2.INFO_GREFFE). Le dossier se rattache au greffe par son siege
    /// (SPM dans le ressort, HRM hors ressort : TablesExtrait.Siege), sinon, sans siege (personne physique, agent commercial), par son
    /// etablissement principal.
    ///   - Aucun dossier de la base ne porte ce SIREN ni n'est rattache a la demande : la societe n'est pas immatriculee a ce greffe -- Non
    ///     conforme, avec motif (RIG_DEV, demandes DCADEMAT tranchees depuis 2025 : aucune validee sans dossier ; 3 refusees pour incompetence).
    ///   - Siege dans le ressort, ou a l'etranger (« 9999 » : la societe depose au greffe de son etablissement en France) : Conforme.
    ///   - Siege inscrit dans le ressort d'un AUTRE greffe (inscription secondaire, HRM) : « Je ne sais pas ». Les comptes se deposent au
    ///     greffe du siege, mais les greffiers de RIG_DEV en ont refuse pour incompetence ET valide (lot 10, mesure du 18/12/2026 : 12 refus
    ///     INITG et 15 validations de depots d'inscriptions secondaires depuis 2025) : la base ne tranche pas, le greffier le fait.
    /// Le greffe que le guichet unique paie pour ce depot (destinataire « G&lt;code&gt; » du panier du JSON INPI) est confronte au ressort.
    /// </summary>
    private static Regle RegleGreffe(DossierDca d)
    {
        if (d.Greffe is not { Code.Length: > 0 } greffe) return NeSaitPas("le greffe de la base (v2.INFO_GREFFE.CODE_GREFFE_POURADRESSE) n'est pas lu : rien à comparer");
        var ici = $"greffe {greffe.Code}{(greffe.Ville.Length > 0 ? $" ({greffe.Ville})" : "")}";
        var srcIci = Source.DeChamp("v2.INFO_GREFFE.CODE_GREFFE_POURADRESSE (le greffe de la base qui reçoit le flux)");
        // Le guichet unique adresse-t-il ce depot a ce greffe ?
        var payes = d.Inpi.Paiements.SelectMany(x => x.Lignes).Select(l => l.Destinataire.Trim())
                     .Where(x => x.Length > 1 && x[0] == 'G').Select(x => x[1..]).Distinct(StringComparer.Ordinal).ToList();
        if (payes.Count > 0 && !payes.Contains(greffe.Code, StringComparer.Ordinal))
            return NeSaitPas($"le guichet unique adresse ce dépôt au greffe {string.Join(", ", payes)}, pas au {ici} qui le reçoit",
                             new Preuve($"payé au greffe {string.Join(", ", payes)}", Source.DeChamp(d.ChampInpi("annualAccount.carts[].cartRates[].recipientCode")), ici, srcIci));
        var siren = Chiffres(d.Flux.Siren) is { Length: > 0 } s ? s : Chiffres(d.Inpi.Siren);
        if (d.Dossier is not { } dossier)
            return Non(new Preuve($"aucun dossier RCS{(siren.Length > 0 ? $" du SIREN {siren}" : "")}", Source.DeChamp(d.ChampFlux("DMTDCA_CODE_IDENTIFIANT / DMTDCA_NUM_GESTION, v2.DEMANDE.DMND_ID_DSRCS")),
                                 $"une société immatriculée au {ici}", srcIci),
                       "aucun dossier RCS de la base ne porte ce SIREN ou ce numéro, ni n'est rattaché à la demande : la société n'est pas immatriculée à ce greffe",
                       $"Incompétence territoriale du greffe : la société{(siren.Length > 0 ? $" (SIREN {siren})" : "")} n'est pas immatriculée au registre du commerce et des sociétés du greffe de {(greffe.Ville.Length > 0 ? greffe.Ville : greffe.Code)} ; ses comptes annuels sont à déposer au greffe de son siège.");
        bool DansLeRessort(string code) => code.Length == 0 || code == greffe.Code;
        if (dossier.SiegeType.Length > 0)
        {
            var ou = dossier.SiegeGreffe.Length == 0 ? "sans greffe" : $"au greffe {dossier.SiegeGreffe}{(dossier.SiegeVille.Length > 0 ? $" ({dossier.SiegeVille})" : "")}";
            var preuve = new Preuve($"siège {dossier.SiegeType} {ou}, dossier {dossier.NumeroGestion} de type {Texte(dossier.TypeRcs)}",
                                    Source.DeChamp(d.ChampDossier($"v2.ETABLISSEMENT.ETBLS_CODE_GREFFE (siège {dossier.SiegeType}), rec.DossierRcs.TypeRcs")), $"siège dans le ressort du {ici}", srcIci);
            if (DansLeRessort(dossier.SiegeGreffe)) return Ok(preuve, "le siège de la société est dans le ressort du greffe qui reçoit le dépôt");
            if (dossier.SiegeGreffe == "9999") return Ok(preuve, "siège à l'étranger : la société dépose ses comptes au greffe de son établissement en France");
            if (dossier.SiegeDebut is { } debut && d.Flux.DateCreation is { } arrivee && debut > arrivee)
                return NeSaitPas($"siège inscrit {ou} le {Jour(debut)}, après l'arrivée du flux : le greffe compétent à l'arrivée ne se lit plus dans la base", preuve);
            return NeSaitPas($"siège inscrit {ou} (inscription secondaire dans ce greffe) : les comptes se déposent au greffe du siège (incompétence territoriale, motif INITG), mais les greffiers en valident aussi -- à trancher par le greffier", preuve);
        }
        if (dossier.PrincipalType.Length > 0)
        {
            var preuve = new Preuve($"établissement principal {dossier.PrincipalType} au greffe {Texte(dossier.PrincipalGreffe)}, dossier {dossier.NumeroGestion} de type {Texte(dossier.TypeRcs)} (aucun siège inscrit)",
                                    Source.DeChamp(d.ChampDossier($"v2.ETABLISSEMENT.ETBLS_CODE_GREFFE ({dossier.PrincipalType})")), $"établissement principal dans le ressort du {ici}", srcIci);
            return DansLeRessort(dossier.PrincipalGreffe)
                ? Ok(preuve, "sans siège inscrit, l'établissement principal est dans le ressort du greffe qui reçoit le dépôt")
                : NeSaitPas($"sans siège inscrit, l'établissement principal est au greffe {dossier.PrincipalGreffe} : à trancher par le greffier", preuve);
        }
        return NeSaitPas($"le dossier {dossier.NumeroGestion} n'a ni siège ni établissement principal inscrit : son rattachement au greffe ne se lit pas");
    }

    /// <summary>
    /// Les FRAIS A REGLER en plus du depot (motif 9PAYINPI de RIG v2, « Un règlement de : 2,80 € au titre des frais de relance »). Le deposant
    /// paie au guichet unique le depot, les frais postaux, le BODACC et l'INPI (panier du JSON INPI, annualAccount.carts) ; jamais les frais de
    /// la procedure de non-depot de l'exercice, que le greffe reclame : (1) les relances 1 et 2 non facturees, si le greffe facture les
    /// relances (articles RCSDCA1 / RCSDCA2 : Exercice.GetArticlesFacturationSDCA, RigMetier\Depot\Exercice.cs:334-347, reglage
    /// SDCA_FACTURER_RELANCE) ; (2) l'injonction de deposer (relance IDCA portant une instance) non facturee : son retrait du role est facture
    /// a la cloture de la diligence (DiligenceRcs.CloreDiligence, RigMetier\Surveillances\DiligenceRcs.cs:448-519).
    /// LA BASE EST LUE A L'ARRIVEE DU FLUX : une relance posterieure n'est pas due ; une relance facturee DEPUIS -- par la demande de ce flux
    /// (article RCSDCA de son numero), ou l'injonction facturee par la cloture de la diligence apres l'arrivee -- etait due a l'arrivee ; une
    /// relance facturee hors de cette demande alors que la diligence est cloturee apres l'arrivee : la base ne dit plus si elle l'etait deja
    /// (« Je ne sais pas »). LE MONTANT n'est pas dans la base : RIG v2 le calcule au tarif du jour par sa facturation (RIG_CliSerD_FactExterne ;
    /// l'article RCSDCA1 est facture 0 € et ses composants a part, ARTICLE_UTILISE de RIG_DEV) -- le motif nomme les frais, le greffier en
    /// porte le montant.
    /// </summary>
    private static Regle RegleFrais(DossierDca d)
    {
        var srcEmetteur = Source.DeChamp(d.ChampFlux("DMTDCA_DEPOT_EMETTEUR"));
        if (!d.Flux.Inpi)
            return SansObjet(new Preuve($"flux {Texte(d.Flux.Origine)}, émetteur {Texte(d.Flux.Emetteur)}", srcEmetteur, "un dépôt du guichet unique (INPI)", srcEmetteur),
                             "dépôt hors guichet unique : les frais de relance sont facturés par le greffe à la validation (ULT_7MNTREFUDC.cs), rien n'est à réclamer en plus d'un paiement INPI");
        var srcPaye = Source.DeChamp(d.ChampInpi("annualAccount.carts (paniers payés au guichet unique)"));
        var payes = d.Inpi.Paiements.Where(x => x.Lignes.Count > 0).ToList();
        var paye = payes.Count == 0
            ? $"aucun paiement lu dans le JSON INPI ({(d.Inpi.Lu ? "pas de panier" : d.Inpi.Raison)})"
            : string.Join(" ; ", payes.Select(x => $"{(x.Total is { } t ? Euros(t) : "montant inconnu")} "
                                                   + $"{(x.Statut.Equals("PAID", StringComparison.OrdinalIgnoreCase) ? "payés au guichet unique" : $"au statut « {Texte(x.Statut)} »")}"
                                                   + $"{(x.Le is { } le ? $" le {Jour(le)}" : "")} : {string.Join(", ", x.Lignes.Select(l => $"{l.Code} {Euros(l.Montant)}"))}"));
        if (d.Cloture() is not ({ } cloture, _)) return NeSaitPas("ni le flux ni le JSON INPI ne déclarent de date de clôture : l'exercice relancé est inconnu");
        if (d.Dossier is null) return NeSaitPas("aucun dossier RCS rattaché : les relances pour non-dépôt de l'exercice ne se lisent pas");
        const string Rien = "aucun frais de relance ni d'injonction en plus du dépôt";
        var exercice = d.Exercices.FirstOrDefault(e => e.DateCloture == cloture.Date);
        if (exercice?.Diligence is not { } dil)
            return Ok(new Preuve(paye, srcPaye, Rien, Source.DeChamp(d.ChampDossier("v2.EXERCICE.EXRCC_ID_DLGRC"))),
                      exercice is null ? $"aucun exercice clos le {Jour(cloture)} au registre : aucune relance pour non-dépôt ne le vise"
                                       : $"l'exercice {exercice.Id} n'a jamais été relancé pour non-dépôt (aucune diligence)");
        var srcDil = Source.DeChamp(d.ChampDossier($"v2.RELANCE_RCS de la diligence {dil.Id} (exercice {exercice.Id}, clos le {Jour(cloture)})"));
        var arrivee = d.Flux.DateCreation;
        var relances = dil.Relances.Select((r, rang) => (r, rang)).Where(x => arrivee is null || x.r.Date is null || x.r.Date <= arrivee).ToList();
        if (relances.Count == 0)
            return dil.Relances.Count == 0 && dil.EtatRelance is "2" or "4" or "6" or "8"
                ? NeSaitPas($"la diligence {dil.Id} dit une relance faite (état de relance {dil.EtatRelance}) mais la base n'en garde aucune (v2.RELANCE_RCS)")
                : Ok(new Preuve(paye, srcPaye, Rien, srcDil), $"aucune relance de la diligence {dil.Id} avant l'arrivée du flux");
        var cloturee = dil.DateRegularisation is { } reg && arrivee is { } a && reg >= a ? dil.DateRegularisation : null;
        var dues = new List<string>();
        var doutes = new List<string>();
        var ignorees = new List<string>();
        foreach (var (r, rang) in relances)
        {
            var quoi = r.Injonction
                ? $"frais de retrait du rôle de l'injonction de déposer les comptes{(r.NumeroRole.Length > 0 ? $" n° {r.NumeroRole}" : "")} du {Jour(r.Date)}"
                : $"frais de la relance n° {rang + 1} du {Jour(r.Date)} pour non-dépôt des comptes";
            if (!r.Injonction)
            {
                if (rang >= 2) { ignorees.Add($"relance n° {rang + 1} : seules les relances 1 et 2 se facturent (RCSDCA1, RCSDCA2)"); continue; }
                if (d.ReglageIllisible is { } illisible) { doutes.Add($"{quoi} : {illisible}"); continue; }
                if (d.FacturerRelances?.Trim() != "1") { ignorees.Add($"relance n° {rang + 1} : le greffe ne facture pas les relances ({DossierDca.ReglageFacturerRelances} = {d.FacturerRelances ?? "absent"})"); continue; }
            }
            if (!r.Facturee) dues.Add(quoi);
            else if (r.FactureeParLaDemande) dues.Add($"{quoi} (facturés depuis par la demande de ce flux)");
            else if (cloturee is { } c && r.Injonction) dues.Add($"{quoi} (facturés depuis, à la clôture de la diligence le {Jour(c)})");
            else if (cloturee is { } c2) doutes.Add($"{quoi} : facturés, mais pas par la demande de ce flux, et la diligence est close le {Jour(c2)}, après son arrivée -- l'étaient-ils déjà ?");
            else ignorees.Add($"{(r.Injonction ? "injonction" : $"relance n° {rang + 1}")} du {Jour(r.Date)} : déjà facturée avant l'arrivée du flux");
        }
        var payeEnLigne = payes.SelectMany(x => x.Lignes).Any(l => FraisRelance().IsMatch(SansAccents(l.Libelle).ToLowerInvariant()));
        if (dues.Count > 0 && !payeEnLigne)
            return Non(new Preuve(paye, srcPaye, $"en plus : {string.Join(" ; ", dues)}", srcDil),
                       $"{dues.Count} frais de la procédure de non-dépôt dus à l'arrivée du flux, absents du paiement du guichet unique ; leur montant est au tarif du greffe (RIG v2 le calcule par sa facturation, la base ne le porte pas)",
                       $"Un règlement reste à faire pour les frais suivants, qui ne sont pas compris dans le paiement fait sur le guichet unique : {string.Join(" ; ", dues)}.");
        if (dues.Count > 0)
            return NeSaitPas($"frais dus ({string.Join(" ; ", dues)}), mais le panier payé porte une ligne de relance ou d'injonction : à rapprocher", new Preuve(paye, srcPaye, string.Join(" ; ", dues), srcDil));
        if (doutes.Count > 0) return NeSaitPas(string.Join(" ; ", doutes), new Preuve(paye, srcPaye, Rien, srcDil));
        return Ok(new Preuve(paye, srcPaye, Rien, srcDil), ignorees.Count > 0 ? string.Join(" ; ", ignorees) : "aucun frais de la procédure de non-dépôt n'est dû");
    }

    [GeneratedRegex(@"relance|injonction|retrait du role")]
    private static partial Regex FraisRelance();

    // --------------------------------------------------------------------------------------------------------------------------------
    // EXERCICES
    // --------------------------------------------------------------------------------------------------------------------------------

    /// <summary>L'exercice commence le lendemain de la cloture de l'exercice precedent du dossier. Le debut n'est connu que par une DECLARATION
    /// (formulaire INPI, ou duree du flux) : s'il contredit la cloture precedente du registre, la base seule ne dit pas lequel se trompe, et
    /// la periode imprimee sur le bilan tranche -- « Je ne sais pas », comme l'IA de RIG v2 qui rend « PROCHE » (lot 8 : flux 88925 et 89050
    /// de RIG_DEV, valides par le greffier, ou dca-1.1.0 proposait une reclamation).</summary>
    private static Regle RegleContinuite(DossierDca d)
    {
        if (d.Cloture() is not ({ } cloture, var srcCloture)) return NeSaitPas("ni le flux ni le JSON INPI ne déclarent de date de clôture");
        if (d.Dossier is null) return NeSaitPas("aucun dossier RCS rattaché : pas d'exercice précédent connu");
        var precedent = d.Exercices.Where(e => e.DateCloture < cloture.Date).OrderBy(e => e.DateCloture).LastOrDefault();
        DateTime? debut = null;
        var src = Source.DeChamp(d.ChampInpi("annualAccount.content.comptesAnnuels.dateDebutExerciceComptable"));
        if (d.Inpi.Lu && d.Inpi.DateDebut is { } dd) debut = dd;
        else if (d.Flux.DureeMois is int mois and > 0)
        {
            debut = cloture.Date.AddDays(1).AddMonths(-mois);
            src = Source.DeChamp($"{srcCloture.Champ} moins {d.ChampFlux("DMTDCA_EXERCICE_DUREE")} (début calculé)");
        }
        if (precedent is null)
            return debut is null
                ? NeSaitPas("premier exercice connu du dossier et aucune date de début déclarée")
                : SansObjet(new Preuve(Jour(debut), src, "aucun exercice précédent", Source.DeChamp(d.ChampDossier("v2.EXERCICE"))),
                            "premier exercice connu du dossier : pas de clôture précédente à prolonger");
        var attendu = precedent.DateCloture!.Value.AddDays(1);
        var srcAttendu = Source.DeChamp(d.ChampDossier($"v2.EXERCICE.EXRCC_DATE_CLOTURE (exercice {precedent.Id}, clos le {Jour(precedent.DateCloture)}) + 1 jour"));
        if (debut is null)
            return NeSaitPas("ni le JSON INPI ni le flux ne donnent le début de l'exercice", new Preuve("(vide)", src, Jour(attendu), srcAttendu));
        var preuve = new Preuve(Jour(debut), src, Jour(attendu), srcAttendu);
        var sansDepot = precedent.Depose ? "" : $" (l'exercice précédent, clos le {Jour(precedent.DateCloture)}, n'est pas déposé)";
        return debut.Value.Date == attendu
            ? Ok(preuve, "l'exercice commence le lendemain de la clôture précédente" + sansDepot)
            : NeSaitPas($"l'exercice commence le {Jour(debut)} au lieu du {Jour(attendu)}{sansDepot} : le début déclaré contredit la clôture précédente du registre, la période imprimée sur le bilan tranche (lecture IA)", preuve);
    }

    /// <summary>
    /// Un exercice deja depose a la meme date de cloture, par un AUTRE depot (pas celui de ce flux, et fait avant son arrivee : DossierDca) :
    /// refuse, sauf si l'INPI declare un depot « annule et remplace » (comptesAnnuels.nouveauDepot, le « redepose » de RIG v2 :
    /// FluxGeneriqueDca.cs:989-990 ; RIG v2 selectionne alors l'exercice deja depose sans alerte, PROC_DCA.cs:1690-1707 -- ou
    /// modeExpert.depotRectificatif, la « rectification du dossier déposé » qu'attend son IA, OPE_CONTROLE_EXERCICES.cs:33), ou si le dernier
    /// depot etait confidentiel et que le nouveau ne l'est pas, ou avait le resultat confidentiel et que le nouveau n'a ni bilan ni resultat
    /// confidentiel (ETP_EXERCICES.cs:161-180, la regle du geste « Valider le dépôt », EcrivainComptesAnnuels.cs controle 4). Lot 8 : flux
    /// 88867 de RIG_DEV, « annule et remplace » valide par le greffier, bloque a tort en dca-1.1.0.
    /// </summary>
    private static Regle RegleDejaDepose(DossierDca d)
    {
        if (d.Cloture() is not ({ } cloture, var srcFlux)) return NeSaitPas("ni le flux ni le JSON INPI ne déclarent de date de clôture");
        if (d.Dossier is null) return NeSaitPas("aucun dossier RCS rattaché : pas d'exercice à consulter");
        var evenement = d.Flux.TypeCompte.Equals("DCACO", StringComparison.OrdinalIgnoreCase) ? "DCACO" : "DCA";
        var depots = d.Exercices.Where(e => e.DateCloture == cloture.Date && e.AutreDepot is { } x && (x.Evenement.Length == 0 || x.Evenement == evenement))
                                .Select(e => (Exercice: e, Depot: e.AutreDepot!)).OrderBy(x => x.Depot.Date).ToList();
        if (depots.Count == 0)
            return Ok(new Preuve($"aucun dépôt {evenement} de l'exercice clos le {Jour(cloture)}", Source.DeChamp(d.ChampDossier("v2.EXERCICE / v2.DEPOT_RCS")),
                                 "exercice non déposé, ou déposé par ce flux", srcFlux), "aucun dépôt antérieur de cet exercice");
        var (exercice, dernier) = depots[^1];
        var (bilan, resultat) = Confidentialites(d);
        var preuve = new Preuve($"dépôt {dernier.Numero} du {Jour(dernier.Date)}{(dernier.Confidentiel ? ", confidentiel" : dernier.ResultatConfidentiel ? ", résultat confidentiel" : "")}",
                                Source.DeChamp(d.ChampDossier($"v2.DEPOT_RCS de l'exercice {exercice.Id}")), "aucun dépôt antérieur, ou levée de confidentialité", srcFlux);
        if (d.Inpi.Lu && (d.Inpi.NouveauDepot == true || d.Inpi.DepotRectificatif == true))
            return Ok(new Preuve(preuve.Trouve, preuve.DeTrouve, "« annule et remplace » déclaré à l'INPI",
                                 Source.DeChamp(d.ChampInpi(d.Inpi.NouveauDepot == true ? "annualAccount.content.comptesAnnuels.nouveauDepot"
                                                                                         : "annualAccount.content.comptesAnnuels.modeExpert.depotRectificatif"))),
                      $"l'INPI déclare un dépôt « annule et remplace » : il remplace le dépôt {dernier.Numero} (PROC_DCA.cs:1690-1707)");
        if ((dernier.Confidentiel && !bilan) || (dernier.ResultatConfidentiel && !bilan && !resultat))
            return Ok(preuve, $"le dépôt {dernier.Numero} était confidentiel, celui-ci ne l'est pas : il le remplace (ETP_EXERCICES.cs:161-180)");
        return Non(preuve, $"les comptes de l'exercice clos le {Jour(cloture)} sont déjà déposés{(d.Inpi.DepotRectificatif == true ? " (l'INPI le déclare rectificatif)" : "")}",
                   $"Les comptes de l'exercice clos le {Jour(cloture)} ont déjà été déposés (dépôt n° {dernier.Numero} du {Jour(dernier.Date)}).");
    }

    // --------------------------------------------------------------------------------------------------------------------------------
    // CONFIDENTIALITE
    // --------------------------------------------------------------------------------------------------------------------------------

    /// <summary>Les confidentialites demandees : celles du JSON INPI s'il est lu, sinon celles de la ligne du flux (DematDCA, que RIG v2
    /// recopie du JSON, FluxGeneriqueDca.cs:707-718).</summary>
    private static (bool Bilan, bool Resultat) Confidentialites(DossierDca d)
        => d.Inpi.Lu && d.Inpi.NiveauConfidentialite is { } n
            ? (n == 1, n is 2 or 4)
            : (d.Flux.Confidentialite, d.Flux.ResultatConfidentiel);

    /// <summary>Le niveau demande (0 a 4, IADca.eNiveauConfidentialite) et d'ou il vient.</summary>
    internal static (int Niveau, Source Source) NiveauDemande(DossierDca d)
    {
        if (d.Inpi.Lu && d.Inpi.NiveauConfidentialite is { } n)
            return (n, Source.DeChamp(d.ChampInpi("annualAccount.content.comptesAnnuels.niveauConfidentialite")));
        var niveau = d.Flux.Confidentialite ? 1 : d.Flux.PresentationSimplifiee ? 3 : d.Flux.ResultatConfidentiel ? 2 : 0;
        return (niveau, Source.DeChamp(d.ChampFlux("DMTDCA_CONFIDENTIALITE / DMTDCA_RESULTAT_CONFI / DMTDCA_PRESENTATION_SIMPLIFIEE")));
    }

    internal static string LibelleNiveau(int n) => n switch
    {
        0 => "non confidentiel", 1 => "comptes confidentiels (micro-entreprise)", 2 => "compte de résultat confidentiel (petite entreprise)",
        3 => "présentation simplifiée (moyenne entreprise)", 4 => "résultat et rapport du commissaire confidentiels", _ => $"niveau {n} inconnu",
    };

    /// <summary>
    /// Le niveau de confidentialite du JSON INPI contre ses propres cases, et la ligne du flux contre ce que RIG v2 y recopie.
    ///   1. Les cases du JSON : compteBilan.confidentiel, compteResultat.confidentiel et depotSimplifie -- ou, en MODE EXPERT, ou l'INPI
    ///      n'envoie ni compteBilan ni compteResultat (22 588 des 22 724 depots DCADEMAT tranches de RIG_DEV depuis 2025),
    ///      modeExpert.confidentialityStatement, confidentialityIncomeStatement et depotSimplifie. Le niveau doit dire la meme chose
    ///      (FluxGeneriqueDca.cs:1368-1460).
    ///   2. La ligne du flux : RIG v2 n'y recopie QUE compteBilan.confidentiel, compteResultat.confidentiel et depotSimplifie, « non » s'ils
    ///      sont absents (FluxGeneriqueDca.cs:700-710) ; elle ne se compare qu'a eux. Jusqu'a dca-1.1.0 elle etait comparee au niveau : en
    ///      mode expert, ses « non » par construction bloquaient (lot 8 : 87 blocages a tort sur 167 depots mesures ; 17 217 des 22 724
    ///      depots tranches de RIG_DEV depuis 2025, aux niveaux 1, 2 et 4, l'auraient ete).
    ///   3. Les PIECES (lot 18, dca-1.8.0) : la base qui concorde ne suffit plus a « Conforme », voir <see cref="NiveauDesPieces"/>.
    /// </summary>
    private static Regle RegleNiveau(DossierDca d, Pieces p)
    {
        var f = d.Flux;
        string Flux(bool b, bool r, bool s) => $"bilan confidentiel {(b ? "oui" : "non")}, résultat confidentiel {(r ? "oui" : "non")}, présentation simplifiée {(s ? "oui" : "non")}";
        var srcFlux = Source.DeChamp(d.ChampFlux("DMTDCA_CONFIDENTIALITE / DMTDCA_RESULTAT_CONFI / DMTDCA_PRESENTATION_SIMPLIFIEE"));
        var trouve = Flux(f.Confidentialite, f.ResultatConfidentiel, f.PresentationSimplifiee);
        var i = d.Inpi;
        if (!i.Lu || i.NiveauConfidentialite is not { } n)
            return SansObjet(new Preuve(trouve, srcFlux, "pas de JSON INPI à comparer", Source.DeChamp(d.ChampFlux("DMTDCA_XMLT"))),
                             $"flux sans niveau INPI ({i.Raison ?? "niveauConfidentialite absent"}) : les confidentialités sont celles de la ligne du flux");
        // 1. Une case du JSON : la case classique, sinon celle du mode expert ; absente des deux, celle qu'implique le niveau (rien a opposer).
        static (bool Oui, string? Champ) Case(bool? classique, string champClassique, bool? expert, string champExpert, bool implique)
            => classique is { } x ? (x, champClassique) : expert is { } y ? (y, champExpert) : (implique, null);
        var b = Case(i.BilanConfidentiel, "compteBilan.confidentiel", i.ExpertBilanConfidentiel, "modeExpert.confidentialityStatement", n == 1);
        var r = Case(i.ResultatConfidentiel, "compteResultat.confidentiel", i.ExpertResultatConfidentiel, "modeExpert.confidentialityIncomeStatement", n is 2 or 4);
        var s = Case(i.DepotSimplifie, "depotSimplifie", i.ExpertDepotSimplifie, "modeExpert.depotSimplifie", n == 3);
        static string Dit(string nom, (bool Oui, string? Champ) c) => $"{nom} {(c.Oui ? "oui" : "non")}{(c.Champ is { } ch ? $" ({ch})" : "")}";
        var preuve = new Preuve(trouve, srcFlux, $"niveau {n} « {LibelleNiveau(n)} » : {Dit("bilan confidentiel", b)}, {Dit("résultat confidentiel", r)}, {Dit("présentation simplifiée", s)}",
                                Source.DeChamp(d.ChampInpi("annualAccount.content.comptesAnnuels.niveauConfidentialite, compteBilan, compteResultat, depotSimplifie, modeExpert")));
        if (n is < 0 or > 4) return NeSaitPas($"niveau de confidentialité INPI {n} inconnu (0 à 4)", preuve);
        var ecarts = new List<string>();
        if ((n == 1 && !b.Oui) || (n is 2 or 4 && !r.Oui) || (n == 3 && !s.Oui) || (n == 0 && (b.Oui || r.Oui || s.Oui)))
            ecarts.Add($"le niveau {n} ne correspond pas aux cases du JSON INPI");
        // 2. La ligne du flux contre ce que RIG v2 y recopie (FluxGeneriqueDca.cs:700-710).
        if (f.Confidentialite != (i.BilanConfidentiel ?? false)) ecarts.Add("bilan confidentiel de la ligne du flux");
        if (f.ResultatConfidentiel != (i.ResultatConfidentiel ?? false)) ecarts.Add("résultat confidentiel de la ligne du flux");
        if (f.PresentationSimplifiee != (i.DepotSimplifie ?? false)) ecarts.Add("présentation simplifiée de la ligne du flux");
        var expert = new[] { b.Champ, r.Champ, s.Champ }.Any(c => c?.StartsWith("modeExpert", StringComparison.Ordinal) == true);
        return ecarts.Count == 0
            ? NiveauDesPieces(d, p, n, preuve, expert ? "le niveau concorde avec les cases du mode expert ; la ligne du flux porte ce que RIG v2 recopie de compteBilan et compteResultat (absents en mode expert : « non »)"
                                                     : "le flux déclare les confidentialités du JSON INPI")
            : Non(preuve, $"écart : {string.Join(", ", ecarts)} -- à revoir, RIG v2 coche d'office celles du flux (PROC_DCA.cs:1722-1730)", null);
    }

    /// <summary>
    /// LE NIVEAU QUE PORTENT LES PIECES (lot 18, dca-1.8.0) : la definition de RIG v2 (coherenceNiveauxConfi, RigServiceWeb IADca.cs:363 :
    /// « cohérence entre le niveau de confidentialité déclaré dans le JSON INPI et celui détecté via les pièces »). La base qui concorde ne
    /// la prouve pas : flux 71466 de RIG_DEV, « compte de résultat » demande, declaration de confidentialite TOTALE jointe, reclame
    /// (« or vous avez joint une déclaration de confidentialité totale ») puis valide -- dca-1.7.0 le disait Conforme, la garde « zero defaut
    /// laisse passer » du banc de fiabilite l'a releve. Le type de la declaration se lit a son CORPS, pas a son titre (« declaration de
    /// confidentialite des comptes annuels » est aussi dans l'avertissement « … constitue un faux » des deux modeles) : « ne seront pas
    /// rendus publics » (les comptes annuels : confidentialite totale, niveau 1) contre « ne sera pas rendu public » ou « confidentialité du
    /// compte de résultat » (niveaux 2 et 4). Mesure le 19/12/2026 sur les 563 declarations du partage du greffe 9995 : 192 n'ont que la
    /// premiere, 77 que la seconde, aucune les deux, 245 sans texte, 49 ni l'une ni l'autre.
    ///   - Pieces non lues : « Je ne sais pas ».
    ///   - Aucune confidentialite demandee : une declaration jointe (<see cref="DeclarationJointe"/>) est « Je ne sais pas » ; sinon Conforme.
    ///   - Niveau 1, 2 ou 4 : Conforme seulement si la declaration ne porte que la formule de ce niveau ; l'autre formule, les deux, aucune,
    ///     aucune declaration sure : « Je ne sais pas » (jamais Non conforme : l'ecart n'est pas mesure sur des depots valides).
    ///   - Niveau 3 (presentation simplifiee) : aucun modele releve, « Je ne sais pas ».
    /// La preuve reste celle de la base (flux contre JSON INPI) ; la phrase de la declaration est citee dans la raison.
    /// </summary>
    private static Regle NiveauDesPieces(DossierDca d, Pieces p, int n, Preuve preuve, string concorde)
    {
        if (!p.Disponibles) return NeSaitPas($"{concorde} ; le niveau que portent les pièces n'est pas lu : {p.Raison}", preuve);
        if (n == 0)
            return DeclarationJointe(d, p) is { } jointe
                ? NeSaitPas($"aucune confidentialité demandée, mais {jointe} : dépôt entièrement public, déclaration à retirer ou confidentialité oubliée -- à revoir", preuve)
                : Ok(preuve, $"{concorde} ; aucune déclaration de confidentialité dans les pièces");
        if (n is not (1 or 2 or 4))
            return NeSaitPas($"{concorde} ; {LibelleNiveau(n)} demandée : le type de la déclaration jointe n'est pas lu par le code (aucun modèle relevé)", preuve);
        var declarations = Declarations(p);
        if (declarations.Count == 0) return NeSaitPas($"{concorde} ; le niveau que porte la déclaration n'est pas lu : {SansDeclaration(p)}", preuve);
        var lues = declarations.SelectMany(x => x.Pages.Where(pg => !pg.SansTexte)
                                                .SelectMany(pg => TypesDeDeclaration(pg.Texte).Select(t => new TexteLu(t.Type, t.Phrase, x, pg)))).ToList();
        var attendu = n == 1 ? DeclarationTotale : DeclarationDuResultat;
        var types = lues.Select(l => l.Valeur).Distinct().ToList();
        string Cite(TexteLu l) => $"la déclaration « {l.Piece.Fichier} » (page {l.Page.Numero}) est celle {l.Valeur} : « {l.Phrase} »";
        if (types.Count == 1 && types[0] == attendu) return SansRecouvert(Ok(preuve, $"{concorde} ; {Cite(lues[0])}"), Recouverte(declarations));
        if (types.Count > 1)
            return NeSaitPas($"{concorde} ; la déclaration porte les deux formules ({Cite(lues.First(l => l.Valeur == attendu))} ; {Cite(lues.First(l => l.Valeur != attendu))}) : son type se lit sur la pièce", preuve);
        if (types.Count == 1)
            return NeSaitPas($"{concorde}, mais {Cite(lues[0])}, alors que le niveau demandé est « {LibelleNiveau(n)} » : déclaration à remplacer -- à revoir", preuve);
        var illisibles = declarations.SelectMany(x => x.PagesIllisibles()).ToList();
        return NeSaitPas($"{concorde} ; le type de la déclaration n'est pas lu (ni « ne seront pas rendus publics », ni « ne sera pas rendu public », ni « confidentialité du compte de résultat »)"
                         + (illisibles.Count > 0 ? $" ; pièce illisible ({string.Join(" ; ", illisibles)})" : ""), preuve);
    }

    private const string DeclarationTotale = "des comptes annuels (confidentialité totale)", DeclarationDuResultat = "du compte de résultat";

    /// <summary>Les formules qui disent le type d'une declaration de confidentialite sur une page : (type, phrase citee).</summary>
    private static IEnumerable<(string Type, string Phrase)> TypesDeDeclaration(string texte)
        => Mentions(texte, ComptesNonPublics()).Select(ph => (DeclarationTotale, ph))
           .Concat(Mentions(texte, ResultatNonPublic()).Select(ph => (DeclarationDuResultat, ph)));

    [GeneratedRegex(@"ne seront pas rendus publics")]
    private static partial Regex ComptesNonPublics();

    [GeneratedRegex(@"ne sera pas rendu public\b|confidentialite du compte de resultat")]
    private static partial Regex ResultatNonPublic();

    /// <summary>Une declaration de confidentialite jointe au depot : une piece que le classement reconnait SUREMENT comme telle, ou celle que la
    /// ligne du flux declare (DMTDCA_NOM_FICHIER_DECLA_CONFI). Null : aucune.</summary>
    private static string? DeclarationJointe(DossierDca d, Pieces p)
    {
        foreach (var x in Declarations(p))
            if (x.Reperages.FirstOrDefault(r => r.Nature == NaturePiece.DeclarationConfidentialite && r.Sur) is { } r)
                return $"la pièce « {x.Fichier} » est une déclaration de confidentialité (page {r.Page} : « {r.Phrase} »)";
        return d.Flux.Fichiers.FirstOrDefault(f => f.Colonne == "DMTDCA_NOM_FICHIER_DECLA_CONFI" && !string.IsNullOrWhiteSpace(f.Nom)) is { } f
            ? $"le flux déclare une déclaration de confidentialité « {f.Nom} » (DMTDCA_NOM_FICHIER_DECLA_CONFI)" : null;
    }

    /// <summary>
    /// La declaration de confidentialite (presence_declaration_confidentialite). Exigee (confidentialite demandee) : sa presence
    /// (<see cref="Presence"/>). Non exigee : « Sans objet » SEULEMENT si les pieces sont lues et qu'aucune declaration n'y est jointe -- une
    /// declaration jointe a un depot entierement public est un defaut que les greffiers reclament (flux 67473 de RIG_DEV : « Merci de
    /// supprimer le document "déclaration de confidentialité", vous avez opté pour un dépôt entièrement public », reclame puis valide ;
    /// dca-1.7.0 rendait « sans objet » sans lire les pieces, la garde « zero defaut laisse passer » l'a releve). Jointe, ou pieces non
    /// lues : « Je ne sais pas » (lot 18, dca-1.8.0).
    /// </summary>
    private static Regle RegleDeclaration(DossierDca d, Pieces p)
    {
        // fix-ok: flux 67473 et 71466 de RIG_DEV, defauts laisses passer mesures par AnalyseDcaFiabiliteCheck --mesure (19/12/2026, dca-1.7.0) :
        // la confidentialite rendue « sans objet » ou Conforme sur la base seule, sans lire la declaration jointe.
        const string libelle = "la déclaration de confidentialité";
        var attente = AttenduDeclaration(d);
        if (attente.Attendue) return Presence(d, p, NaturePiece.DeclarationConfidentialite, libelle, attente);
        var preuve = new Preuve(attente.Pourquoi, attente.Source, $"{libelle} non exigé(e)", attente.Source);
        if (!p.Disponibles) return NeSaitPas($"{attente.Pourquoi} ; une déclaration jointe à tort ne peut pas être exclue : {p.Raison}", preuve);
        if (DeclarationJointe(d, p) is { } jointe)
            return NeSaitPas($"{attente.Pourquoi}, mais {jointe} : dépôt entièrement public, la déclaration est à retirer (ou la confidentialité à demander) -- à revoir", preuve);
        return SansObjet(preuve, $"{attente.Pourquoi} ; aucune déclaration de confidentialité dans les pièces");
    }

    /// <summary>
    /// La confidentialite n'est pas ouverte a une societe dont l'activite consiste a gerer des titres de participations et de valeurs
    /// mobilieres (C. com. L.232-25 ; question ecrite AN n° 14, XVe legislature ; regle de RIG v2 : « Société non holding OU holding sans
    /// confidentialité micro/petite/moyenne demandée », OPE_CONFIDENTIALITE.cs:84). Holding : le code NAF 64.20Z (« Activités des sociétés
    /// holding ») ou le mot « holding » dans l'activite. Une activite qui parle seulement de participations ou de valeurs mobilieres est
    /// un SIGNAL, pas une preuve (clause type « prise de participation » d'une societe commerciale) : « Je ne sais pas ».
    /// </summary>
    private static Regle RegleHolding(DossierDca d)
    {
        var (niveau, srcNiveau) = NiveauDemande(d);
        if (niveau == 0)
            return SansObjet(new Preuve($"niveau 0 « {LibelleNiveau(0)} »", srcNiveau, "une confidentialité demandée", srcNiveau),
                             "aucune confidentialité demandée : le contrôle holding ne s'applique pas");
        if (d.Dossier is not { } dossier) return NeSaitPas("aucun dossier RCS rattaché : activité inconnue");
        if (dossier.Activite.Length == 0 && dossier.CodeNaf.Length == 0)
            return NeSaitPas("le dossier n'a ni activité déclarée ni code NAF : impossible de qualifier une holding");
        var naf = Regex.Replace(dossier.CodeNaf, "[^0-9A-Za-z]", "").ToUpperInvariant();
        var activite = SansAccents(dossier.Activite).ToLowerInvariant();
        var trouve = $"activité « {Texte(dossier.Activite)} », NAF {Texte(dossier.CodeNaf)}";
        var src = Source.DeChamp(d.ChampDossier("v2.ACTIVITE.ACTVT_ACTIVITE_DECLAREE / ACTVT_CODE_NAF"));
        var preuve = new Preuve(trouve, src, $"société non holding ({LibelleNiveau(niveau)} demandé)", srcNiveau);
        if (naf == "6420Z" || HoldingMot().IsMatch(activite))
            return Non(preuve, "holding (NAF 64.20Z ou activité « holding ») et confidentialité demandée",
                       "La confidentialité des comptes n'est pas ouverte à une société dont l'activité consiste à gérer des titres de participations (article L.232-25 du code de commerce).");
        if (HoldingSignal().IsMatch(activite))
            return NeSaitPas("l'activité mentionne des participations ou des valeurs mobilières : holding à vérifier (activité principale ?)", preuve);
        return Ok(preuve, "l'activité n'est pas la gestion de titres de participations");
    }

    [GeneratedRegex(@"\bholdings?\b")]
    private static partial Regex HoldingMot();

    [GeneratedRegex(@"participations?\b.*\b(titres|societes|filiales)|(gestion|detention|acquisition|prises?) de (titres|participations?|valeurs mobilieres)|valeurs mobilieres")]
    private static partial Regex HoldingSignal();

    // --------------------------------------------------------------------------------------------------------------------------------
    // PIECES
    // --------------------------------------------------------------------------------------------------------------------------------

    /// <summary>Les pieces lues, ou la raison de leur absence.</summary>
    private sealed record Pieces(PiecesDuFlux? Lues, string RaisonNonLues)
    {
        public bool Disponibles => Lues is { Introuvables: null };
        public string Raison => Lues?.Introuvables is { } r ? $"pièces introuvables ({Lues.Emplacement}) : {r}" : RaisonNonLues;
        public IEnumerable<(PieceFlux Piece, Reperage Reperage)> Reperages(NaturePiece n)
            => Lues?.Pieces.SelectMany(p => p.Reperages.Where(r => r.Nature == n).Select(r => (p, r))) ?? [];
        public List<string> Illisibles() => Lues?.Pieces.SelectMany(p => p.PagesIllisibles()).ToList() ?? [];
        public Source Dossier => Source.DeChamp($"dossier des pièces du flux : {Lues?.Emplacement}");
    }

    /// <summary>Pourquoi une piece est attendue : (attendue, ce qui le dit, sa source).</summary>
    internal sealed record Attente(bool Attendue, string Pourquoi, Source Source);

    private static Attente Toujours(DossierDca d)
        => new(true, "pièce exigée de tout dépôt des comptes annuels",
               Source.DeChamp("code de commerce, articles L.232-21 à L.232-23 (pièces du dépôt des comptes)"));

    private static Attente AttenduAnnexes(DossierDca d)
    {
        if (d.Flux.DispenseAnnexes) return new(false, "dispense d'annexe déclarée (micro-entreprise, C. com. L.123-16-1)", Source.DeChamp(d.ChampFlux("DMTDCA_DISPENSE_ANNEXE")));
        if (d.Inpi.Lu && d.Inpi.DispenseAnnexes == true)
            return new(false, "dispense d'annexe déclarée (micro-entreprise, C. com. L.123-16-1)", Source.DeChamp(d.ChampInpi("annualAccount.content.comptesAnnuels.dispenseDepotAnnexes")));
        return new(true, "annexe exigée : aucune dispense déclarée", Source.DeChamp(d.ChampFlux("DMTDCA_DISPENSE_ANNEXE")));
    }

    internal static Attente AttenduDeclaration(DossierDca d)
    {
        var (n, src) = NiveauDemande(d);
        return new(n > 0, n > 0 ? $"confidentialité demandée : {LibelleNiveau(n)}" : "aucune confidentialité demandée", src);
    }

    private static Attente AttenduBilanSimplifie(DossierDca d)
    {
        var (n, src) = NiveauDemande(d);
        return new(n == 3, n == 3 ? "présentation simplifiée demandée : le bilan simplifié est la pièce publiée" : $"pas de présentation simplifiée ({LibelleNiveau(n)})", src);
    }

    internal static Attente AttenduRapportCac(DossierDca d)
    {
        if (d.Inpi.Lu && d.Inpi.InterventionCac is { } cac)
            return new(cac, cac ? "commissaire aux comptes déclaré" : "aucun commissaire aux comptes déclaré",
                       Source.DeChamp(d.ChampInpi("annualAccount.content.comptesAnnuels.interventionCAC")));
        if (d.Flux.Fichiers.FirstOrDefault(f => f.Colonne == "DMTDCA_NOM_FICHIER_RAPPORT_CAC") is { } fichier)
            return new(true, $"le flux déclare le rapport du commissaire « {fichier.Nom} »", Source.DeChamp(d.ChampFlux(fichier.Colonne)));
        var (n, src) = NiveauDemande(d);
        return n == 4 ? new(true, "rapport du commissaire confidentiel demandé (niveau 4)", src)
                      : new(false, "aucun commissaire aux comptes déclaré", Source.DeChamp(d.ChampFlux("DMTDCA_NOM_FICHIER_RAPPORT_CAC")));
    }

    /// <summary>La presence d'une piece attendue, d'apres le classement (Reperage). Seul un reperage SUR la prouve (sa phrase est sur la
    /// page) ; un reperage douteux (nom du fichier seul, ou texte contredit par le nom) rend « Je ne sais pas : classement incertain ».
    /// Absente : Non conforme, sauf si une page illisible pourrait la porter (« Je ne sais pas : pièce illisible »).</summary>
    private static Regle Presence(DossierDca d, Pieces p, NaturePiece nature, string libelle, Attente attente)
    {
        if (!attente.Attendue)
            return SansObjet(new Preuve(attente.Pourquoi, attente.Source, $"{libelle} non exigé(e)", attente.Source), attente.Pourquoi);
        if (!p.Disponibles) return NeSaitPas(p.Raison);
        var reperages = p.Reperages(nature).ToList();
        if (reperages.FirstOrDefault(x => x.Reperage.Sur) is ({ } piece, { } rep))
            return Ok(new Preuve("présente", Source.DePiece(piece, rep.Page, rep.Phrase), "présente", attente.Source),
                      $"{libelle} : pièce « {piece.Fichier} », page {rep.Page}");
        if (reperages.FirstOrDefault() is ({ } pieceDouteuse, { } douteux))
            return NeSaitPas($"{libelle} : classement incertain, pièce « {pieceDouteuse.Fichier} » ({douteux.Doute})");
        var illisibles = p.Illisibles();
        if (illisibles.Count > 0) return NeSaitPas($"pièce illisible ({string.Join(" ; ", illisibles)}) : {libelle} y est peut-être");
        var liste = p.Lues!.Pieces.Count == 0 ? "aucune pièce" : string.Join(", ", p.Lues.Pieces.Select(x => $"« {x.Fichier} »"));
        return Non(new Preuve($"absente ({liste})", p.Dossier, "présente", attente.Source), $"{libelle} n'est reconnu(e) dans aucune pièce du flux",
                   $"Pièce manquante : {libelle} ({attente.Pourquoi}).");
    }

    /// <summary>
    /// L'affectation du resultat (presence_affectation_resultat ; RIG v2 : « l'affectation du résultat est explicitement précisée »). Le
    /// proces-verbal est d'abord cherche par le classement (<see cref="Presence"/> : absent, Non conforme avec motif ; classement incertain ou
    /// page illisible, « Je ne sais pas »). Reconnu, il n'est Conforme (lot 16, dca-1.6.0) que si le CODE y lit la phrase qui affecte le
    /// resultat a une destination (LecturesParLeCode.PresenceAffectation : piece, page, citation) ; sinon « Je ne sais pas » -- avant, le seul
    /// titre « Procès-verbal » suffisait.
    /// </summary>
    private static Regle RegleAffectation(DossierDca d, Pieces p)
    {
        var attente = Toujours(d);
        var presence = Presence(d, p, NaturePiece.AffectationResultat, "la proposition et la résolution d'affectation du résultat", attente);
        if (presence.Verdict != Verdict.Conforme) return presence;
        var l = LecturesParLeCode.PresenceAffectation(d, p.Lues!, attente.Source);
        return new Regle(l.Verdict, l.Preuve, l.Raison);
    }

    /// <summary>Chaque fichier que la ligne du flux declare (DMTDCA_NOM_FICHIER*) est dans le dossier des pieces. Absent : un defaut de
    /// transmission a revoir, pas un motif de reclamation au deposant.</summary>
    private static Regle RegleFichiers(DossierDca d, Pieces p)
    {
        var src = Source.DeChamp(d.ChampFlux("DMTDCA_NOM_FICHIER*"));
        if (d.Flux.Fichiers.Count == 0) return SansObjet(new Preuve("aucun fichier déclaré", src, "les fichiers déclarés", src), "la ligne du flux ne déclare aucun fichier");
        if (!p.Disponibles) return NeSaitPas(p.Raison);
        var presents = p.Lues!.Pieces.Select(x => Path.GetFileName(x.Fichier)).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var manquants = d.Flux.Fichiers.Where(f => !presents.Contains(Path.GetFileName(f.Nom))).ToList();
        var preuve = new Preuve(presents.Count == 0 ? "aucune pièce" : string.Join(", ", presents.Order(StringComparer.OrdinalIgnoreCase)), p.Dossier,
                                string.Join(", ", d.Flux.Fichiers.Select(f => f.Nom)), src);
        return manquants.Count == 0
            ? Ok(preuve, $"les {d.Flux.Fichiers.Count} fichier(s) déclaré(s) sont dans le dossier des pièces")
            : Non(preuve, $"absent(s) du dossier des pièces : {string.Join(", ", manquants.Select(m => $"{m.Nom} ({m.Colonne})"))}", null);
    }

    /// <summary>Les natures qui font « le bilan » au sens du controle bilan_lisible : les comptes annuels eux-memes.</summary>
    private static readonly HashSet<NaturePiece> NaturesBilan = [NaturePiece.BilanActif, NaturePiece.BilanPassif, NaturePiece.CompteResultat,
                                                                 NaturePiece.Annexe, NaturePiece.BilanSimplifie, NaturePiece.CompteResultatSimplifie];

    /// <summary>
    /// Le BILAN est lisible (RIG v2 : « Bilan lisible », IADca.cs:84) : chaque page des pieces qui portent les comptes (un reperage, sur ou
    /// douteux, de bilan, compte de resultat ou annexe) a un texte -- sa couche texte ou la reconnaissance de texte de son image (OcrPages.cs).
    /// Une page illisible AILLEURS (la photo d'une piece d'identite, mesure du flux 89220) ne rend pas le bilan illisible. Aucune piece ne
    /// porte les comptes : toutes les pages comptent (le bilan peut etre dans une page illisible).
    /// </summary>
    private static Regle ReglePagesLisibles(Pieces p)
    {
        if (!p.Disponibles) return NeSaitPas(p.Raison);
        var comptes = p.Lues!.Pieces.Where(x => x.Reperages.Any(r => NaturesBilan.Contains(r.Nature))).ToList();
        var jugees = comptes.Count > 0 ? comptes : [.. p.Lues.Pieces];
        var illisibles = jugees.SelectMany(x => x.PagesIllisibles()).ToList();
        if (illisibles.Count > 0) return NeSaitPas($"pièce illisible ({string.Join(" ; ", illisibles)})");
        var pages = jugees.Sum(x => x.Pages.Count);
        var reconnues = jugees.Sum(x => x.Pages.Count(pg => pg.Reconnaissance is not null));
        var quoi = comptes.Count > 0 ? $"{comptes.Count} pièce(s) des comptes ({string.Join(", ", comptes.Select(x => $"« {x.Fichier} »"))})" : $"{jugees.Count} pièce(s)";
        return Ok(new Preuve($"{quoi}, {pages} page(s), toutes avec leur texte{(reconnues > 0 ? $", dont {reconnues} lue(s) par reconnaissance de texte" : "")}",
                             p.Dossier, "chaque page du bilan lisible", p.Dossier),
                  comptes.Count > 0 ? "toutes les pages des comptes ont un texte" : "toutes les pages ont un texte");
    }

    /// <summary>Les natures qui portent la date de cloture imprimee que lit verification_date_piece : le bilan et le compte de resultat.</summary>
    private static readonly HashSet<NaturePiece> NaturesDatees = [NaturePiece.BilanActif, NaturePiece.BilanPassif, NaturePiece.CompteResultat,
                                                                  NaturePiece.BilanSimplifie, NaturePiece.CompteResultatSimplifie];

    /// <summary>
    /// La date de cloture IMPRIMEE sur le bilan et le compte de resultat (motif 9LIB « Veuillez corriger la date indiquée... » de RIG v2) contre
    /// la cloture de l'exercice depose (DossierDca.Cloture). Lue PAR LE CODE (<see cref="DatesDeCloture"/>) dans le texte des pages des pieces
    /// classees bilan ou compte de resultat -- couche texte ou reconnaissance de texte (OcrPages.cs) --, la preuve est la piece, la page et la
    /// phrase.
    ///   - La cloture deposee est lue sur une page : Conforme.
    ///   - Aucune date lue : « Je ne sais pas », jamais Conforme.
    ///   - Seule la cloture d'un AUTRE exercice est lue (un exercice du registre, ou l'annee d'avant : la colonne « exercice precedent ») :
    ///     « Je ne sais pas ».
    ///   - Une autre date, que la reconnaissance de texte a lue (un chiffre mal lu sur un scan) : « Je ne sais pas ».
    ///   - Une autre date dans la couche texte, et la cloture deposee nulle part : Non conforme, avec motif.
    ///   - Une page du bilan ou du compte de resultat porte du texte recouvert par une annotation (PagePiece.Recouvert) : ni Conforme ni Non
    ///     conforme, « Je ne sais pas » (<see cref="SansRecouvert"/>, lot 20) -- la date lue n'est peut-etre pas celle que montre la page.
    /// </summary>
    private static Regle RegleDatePiece(DossierDca d, Pieces p)
    {
        if (d.Cloture() is not ({ } cloture, var srcCloture)) return NeSaitPas("ni le flux ni le JSON INPI ne déclarent de date de clôture");
        if (!p.Disponibles) return NeSaitPas(p.Raison);
        var comptes = p.Lues!.Pieces.Where(x => x.Reperages.Any(r => NaturesDatees.Contains(r.Nature))).ToList();
        if (comptes.Count == 0) return NeSaitPas("aucune pièce n'est reconnue comme le bilan ou le compte de résultat : pas de date imprimée à lire");
        var lues = comptes.SelectMany(x => x.Pages.Where(pg => !pg.SansTexte)
                                                 .SelectMany(pg => DatesDeCloture(pg.Texte).Select(t => new DateLue(t.Date, t.Phrase, x, pg)))).ToList();
        // fix-ok: texte recouvert par une annotation accepte comme preuve de la date (relecture finale, objection 2 ; flux 88973) -- garde
        // SansRecouvert sur chaque verdict tranche, rouge rejoue par tests/AnalyseDcaCheck (TexteRecouvertAsync).
        var recouverte = Recouverte(comptes);
        Preuve De(DateLue l) => new(Jour(l.Date), Source.DePiece(l.Piece, l.Page.Numero, l.Phrase), Jour(cloture), srcCloture);
        if (lues.FirstOrDefault(l => l.Date == cloture.Date) is { } bonne)
            return SansRecouvert(Ok(De(bonne), $"la date de clôture imprimée sur « {bonne.Piece.Fichier} » (page {bonne.Page.Numero}) est celle de l'exercice déposé"), recouverte);
        var illisibles = comptes.SelectMany(x => x.PagesIllisibles()).ToList();
        if (lues.Count == 0)
            return NeSaitPas("aucune date de clôture lue sur le bilan ni le compte de résultat (« exercice clos le … », « du … au … », « bilan au … »)"
                             + (illisibles.Count > 0 ? $" ; pièce illisible ({string.Join(" ; ", illisibles)})" : ""));
        var autresExercices = d.Exercices.Where(e => e.DateCloture is { } c && c != cloture.Date).Select(e => e.DateCloture!.Value).Append(cloture.Date.AddYears(-1)).ToHashSet();
        var etrangeres = lues.Where(l => !autresExercices.Contains(l.Date)).ToList();
        if (etrangeres.Count == 0)
            return NeSaitPas($"seule la clôture d'un autre exercice est lue ({string.Join(", ", lues.Select(l => Jour(l.Date)).Distinct())}, la colonne de l'exercice précédent ?), pas celle de l'exercice déposé", De(lues[0]));
        if (etrangeres.FirstOrDefault(l => l.Page.Reconnaissance is null) is not { } fausse)
            return NeSaitPas($"date lue {Jour(etrangeres[0].Date)} au lieu du {Jour(cloture)}, par reconnaissance de texte d'une page scannée : un chiffre mal lu se vérifie sur la pièce", De(etrangeres[0]));
        return SansRecouvert(Non(De(fausse), $"la date de clôture imprimée sur « {fausse.Piece.Fichier} » n'est pas celle de l'exercice déposé, et celle-ci n'est lue sur aucune page du bilan ni du compte de résultat",
                   $"La date de clôture imprimée sur les comptes ({Jour(fausse.Date)}) n'est pas celle de l'exercice déposé ({Jour(cloture)}) : veuillez corriger la date ou joindre les comptes de cet exercice."), recouverte);
    }

    /// <summary>Une date de cloture lue sur une page : la date, la phrase citee, la piece et la page.</summary>
    private sealed record DateLue(DateTime Date, string Phrase, PieceFlux Piece, PagePiece Page);

    // Une date : « 31/12/2024 », « 31.12.24 », « 31-12-2024 », « 31 décembre 2024 », « 1er janvier 2024 » (texte deja sans accents, en minuscules).
    private const string DateTexte = @"(?:[0-3]?\d\s?[/.\-]\s?[01]?\d\s?[/.\-]\s?(?:(?:19|20)\d{2}|\d{2})(?!\d)|(?:[0-3]?\d|1er)\s+(?:janvier|fevrier|mars|avril|mai|juin|juillet|aout|septembre|octobre|novembre|decembre)\s+(?:19|20)\d{2})";

    /// <summary>Une date de cloture annoncee : « clos le », « clôturé le », « arrêtés au », « date de clôture : » ; une periode « du ... au ... »
    /// (sa fin) ; « Exercice N » (sa colonne) ; « au ... » sur une ligne de titre (bilan, actif, passif, compte de résultat, exercice, période,
    /// situation, comptes annuels).</summary>
    [GeneratedRegex(@"\b(?:clos|close|closes|clotur\w*|arrete\w*)\s*(?:le|au|a)?\s*:?\s*(?<d>" + DateTexte + ")")]
    private static partial Regex DateClos();

    [GeneratedRegex(@"\bdu\s+" + DateTexte + @"\s*(?:au|-|a)\s+(?<d>" + DateTexte + ")")]
    private static partial Regex DatePeriode();

    [GeneratedRegex(@"\bexercice\s+n\b(?!\s*-)\s*:?\s*(?:clos le\s*)?(?<d>" + DateTexte + ")")]
    private static partial Regex DateColonne();

    [GeneratedRegex(@"\b(?:bilan|actif|passif|compte de resultat|comptes annuels|exercice|periode|situation)\b.*?\bau\s+(?<d>" + DateTexte + ")")]
    private static partial Regex DateTitre();

    [GeneratedRegex(@"^(?<j>[0-3]?\d)\s?[/.\-]\s?(?<m>[01]?\d)\s?[/.\-]\s?(?<a>\d{2,4})$|^(?<j>[0-3]?\d|1er)\s+(?<mois>[a-z]+)\s+(?<a>\d{4})$")]
    private static partial Regex DateParties();

    private static readonly string[] Mois = ["janvier", "fevrier", "mars", "avril", "mai", "juin", "juillet", "aout", "septembre", "octobre", "novembre", "decembre"];

    /// <summary>Le jour qu'ecrit <paramref name="s"/> (une date de <see cref="DateTexte"/>), ou null s'il n'existe pas (« 31/02/2024 », « 31/12/223 »).</summary>
    public static DateTime? LireDate(string s)
    {
        var m = DateParties().Match(s.Trim());
        if (!m.Success) return null;
        var j = m.Groups["j"].Value == "1er" ? 1 : int.Parse(m.Groups["j"].Value, CultureInfo.InvariantCulture);
        var mois = m.Groups["mois"].Success ? Array.IndexOf(Mois, m.Groups["mois"].Value) + 1 : int.Parse(m.Groups["m"].Value, CultureInfo.InvariantCulture);
        var a = int.Parse(m.Groups["a"].Value, CultureInfo.InvariantCulture);
        if (m.Groups["a"].Value.Length == 2) a += 2000;
        else if (m.Groups["a"].Value.Length != 4) return null;
        return mois is >= 1 and <= 12 && a is >= 1990 and <= 2100 && j >= 1 && j <= DateTime.DaysInMonth(a, mois) ? new DateTime(a, mois, j) : null;
    }

    /// <summary>
    /// Les dates de cloture imprimees sur une page (<paramref name="texte"/>), ligne par ligne : la date et la phrase citee -- un morceau de la
    /// ligne d'origine autour de la date, tel quel sur la page. Les tournures : <see cref="DateClos"/>, <see cref="DatePeriode"/>,
    /// <see cref="DateColonne"/>, <see cref="DateTitre"/>. Une date de creation, d'edition ou d'echeance (« édité le », « échéance au ») n'en est
    /// pas une : aucune de ces tournures ne la prend.
    /// </summary>
    public static IEnumerable<(DateTime Date, string Phrase)> DatesDeCloture(string texte)
    {
        foreach (var brute in texte.Split('\n'))
        {
            var ligne = brute.TrimEnd('\r');
            var norme = SansAccents(ligne).ToLowerInvariant();
            var vues = new HashSet<DateTime>();
            foreach (var regex in new[] { DateClos(), DatePeriode(), DateColonne(), DateTitre() })
                foreach (Match m in regex.Matches(norme))
                {
                    if (LireDate(m.Groups["d"].Value) is not { } date || !vues.Add(date)) continue;
                    yield return (date, Citer(ligne, norme, m.Index, m.Index + m.Length));
                }
        }
    }

    /// <summary>La phrase citee : la ligne d'origine, ou, si elle est longue, le morceau autour de la tournure trouvee (les positions de la ligne
    /// normalisee valent dans l'originale quand les deux ont la meme longueur ; sinon le debut de la ligne).</summary>
    private static string Citer(string ligne, string norme, int debut, int fin)
    {
        var t = ligne.Trim();
        if (t.Length <= 200) return t;
        if (norme.Length != ligne.Length) return t[..200].Trim();
        var a = Math.Max(0, debut - 60);
        return ligne[a..Math.Min(ligne.Length, Math.Max(fin, a) + 40)].Trim();
    }

    // --------------------------------------------------------------------------------------------------------------------------------
    // FORME JURIDIQUE ET DECLARATION DE CONFIDENTIALITE (lot 11, dca-1.4.0)
    // --------------------------------------------------------------------------------------------------------------------------------

    /// <summary>
    /// La forme juridique IMPRIMEE avec la denomination et le capital (« GOLDEN TRANSACTION, SAS au capital de 1 000 euros », « Société par
    /// actions simplifiée au capital de 10 000 euros » sous le nom) contre celle du registre (INSPM_FORME_JURIDIQUE_UTI). C'est « Coherence de
    /// la forme juridique de l'entreprise si présente » de RIG v2 (58 depots de RIG_DEV, tous CORRESPOND). Seule compte une mention « forme +
    /// au capital » LIEE A LA SOCIETE : sur la ligne qui porte son nom (denomination, nom d'usage, sigle), ou en tete de la ligne qui la suit
    /// -- le cabinet du commissaire ou de l'expert-comptable, un associe personne morale (« HOLDING X, SAS au capital… ») ne portent pas son nom.
    ///   - La forme du registre (ou sa voisine : SASU, EURL, societe d'exercice liberal) est lue : Conforme.
    ///   - Aucune mention liee a la societe : Sans objet, comme RIG v2 (« si présente ») -- sauf une page illisible d'une piece qui pourrait
    ///     la porter : « Je ne sais pas ».
    ///   - Une autre forme, lue par reconnaissance de texte (une lettre mal lue : « SA » pour « SAS ») : « Je ne sais pas ».
    ///   - Une autre forme dans la couche texte : Non conforme SANS motif de reclamation (transformation non inscrite ? piece d'une autre
    ///     societe ?) -- a revoir par le greffier, comme un capital different.
    /// </summary>
    private static Regle RegleFormeJuridique(DossierDca d, Pieces p)
    {
        if (d.Dossier is not { } dossier) return NeSaitPas("aucun dossier RCS rattaché : forme juridique inconnue");
        var srcRegistre = Source.DeChamp(d.ChampDossier("v2.INSCRIT_PM.INSPM_FORME_JURIDIQUE_UTI (v2.FORME_JURIDIQUE_UTI)"));
        if (!p.Disponibles) return NeSaitPas(p.Raison);
        // La forme du registre n'est cherchee qu'une fois une forme lue : sans mention imprimee, il n'y a rien a comparer (mesure dca-1.4.0 :
        // 13 « registre non reconnu » sur 167 depots, des dossiers de la copie de dev sans v2.INSCRIT_PM ni forme de l'entreprise).
        var registre = FamilleDuRegistre(dossier.Forme, dossier.CodeForme);
        var attendu = registre is null ? $"{Texte(dossier.Forme)} (code {Texte(dossier.CodeForme)})" : $"{Texte(dossier.Forme)} ({registre})";
        var lues = FormesImprimees(p.Lues!, dossier).ToList();
        var recouverte = Recouverte(p.Lues!.Pieces);
        Preuve De(TexteLu f) => new($"{f.Valeur} ({FamilleDe(f.Valeur)})", Source.DePiece(f.Piece, f.Page.Numero, f.Phrase), attendu, srcRegistre);
        if (registre is not null && lues.FirstOrDefault(f => Compatibles(FamilleDe(f.Valeur), registre)) is { } bonne)
            return SansRecouvert(Ok(De(bonne), $"la forme imprimée avec la dénomination sur « {bonne.Piece.Fichier} » (page {bonne.Page.Numero}) est celle du registre"), recouverte);
        if (lues.Count > 0 && registre is null)
            return NeSaitPas($"forme imprimée « {lues[0].Valeur} », mais la forme juridique du registre n'est pas reconnue (« {Texte(dossier.Forme)} », code {Texte(dossier.CodeForme)}) : rien à quoi la comparer", De(lues[0]));
        if (lues.Count == 0)
        {
            var illisibles = p.Lues!.Pieces.Where(x => x.Reperages.Any(r => NaturesAvecForme.Contains(r.Nature))).SelectMany(x => x.PagesIllisibles()).ToList();
            return illisibles.Count > 0
                ? NeSaitPas($"pièce illisible ({string.Join(" ; ", illisibles)}) : la forme juridique y est peut-être imprimée")
                : SansRecouvert(SansObjet(new Preuve("aucune forme imprimée avec la dénomination et le capital", p.Dossier, attendu, srcRegistre),
                            "aucune pièce n'imprime la forme juridique avec la dénomination et le capital (« X, SAS au capital de … ») : rien à comparer, comme RIG v2 (« si présente »)"), recouverte);
        }
        if (lues.FirstOrDefault(f => f.Page.Reconnaissance is null) is not { } fausse)
            return NeSaitPas($"forme lue « {lues[0].Valeur} » au lieu de {registre}, par reconnaissance de texte d'une page scannée : une lettre mal lue se vérifie sur la pièce", De(lues[0]));
        return SansRecouvert(Non(De(fausse), $"la forme imprimée avec la dénomination sur « {fausse.Piece.Fichier} » ({FamilleDe(fausse.Valeur)}) n'est pas celle du registre ({registre}) : transformation non inscrite, ou pièce d'une autre société -- à revoir", null), recouverte);
    }

    /// <summary>Les natures des pieces ou la forme juridique est d'usage imprimee (en-tete de la societe).</summary>
    private static readonly HashSet<NaturePiece> NaturesAvecForme = [NaturePiece.DeclarationConfidentialite, NaturePiece.AffectationResultat, NaturePiece.BilanActif,
                                                                     NaturePiece.BilanPassif, NaturePiece.CompteResultat, NaturePiece.Annexe, NaturePiece.BilanSimplifie];

    /// <summary>Un texte lu par le code sur une page : la valeur reconnue, la phrase citee (la ligne, telle quelle), la piece et la page.</summary>
    private sealed record TexteLu(string Valeur, string Phrase, PieceFlux Piece, PagePiece Page);

    /// <summary>Les mentions « forme + au capital » liees a la societe <paramref name="dossier"/>, page par page (<see cref="RegleFormeJuridique"/>).</summary>
    private static IEnumerable<TexteLu> FormesImprimees(PiecesDuFlux lues, DossierRcsDca dossier)
    {
        foreach (var piece in lues.Pieces)
            foreach (var page in piece.Pages.Where(pg => !pg.SansTexte))
            {
                var lignes = page.Texte.Split('\n').Select(l => l.Trim()).Where(l => l.Length > 0).ToList();
                for (var i = 0; i < lignes.Count; i++)
                {
                    var norme = SansAccents(lignes[i]).Replace('\u2019', '\'');
                    if (FormeAuCapital().Match(norme) is not { Success: true } m) continue;
                    if (PorteLeNom(lignes[i], dossier) || (m.Index == 0 && i > 0 && PorteLeNom(lignes[i - 1], dossier)))
                        yield return new TexteLu(m.Groups["forme"].Value.Trim(), Citer(lignes[i], norme, m.Index, m.Index + m.Length), piece, page);
                }
            }
    }

    /// <summary>La ligne porte-t-elle un nom de la societe (denomination, nom d'usage, sigle) ? Les mots du nom (sans articles ni formes),
    /// dans l'ordre (<see cref="Inclus"/>) ; un nom d'un seul mot : ce mot, de trois lettres au moins.</summary>
    private static bool PorteLeNom(string ligne, DossierRcsDca dossier)
    {
        var mots = MotsDuNom(ligne);
        foreach (var nom in new[] { dossier.Denomination, dossier.DenominationUsage, dossier.Sigle }.Where(n => !string.IsNullOrWhiteSpace(n)))
        {
            var n = MotsDuNom(nom);
            if (n.Count == 1 ? n[0].Length >= 3 && mots.Contains(n[0]) : n.Count > 1 && Inclus(n, mots)) return true;
        }
        return false;
    }

    /// <summary>Une forme juridique suivie de « au capital » (ou « à capital variable ») : en toutes lettres (casse libre) ou en sigle (en
    /// majuscules : « sa » minuscule est un possessif). Texte deja sans accents. Les sigles longs d'abord (SELARL avant SARL, SARL et SAS
    /// avant SA).</summary>
    [GeneratedRegex(@"(?<forme>(?i:societe\s+d'exercice\s+liberal\s+(?:a\s+responsabilite\s+limitee|par\s+actions\s+simplifiee)(?:\s+unipersonnelle)?|"
                    + @"(?:entreprise\s+unipersonnelle|societe)\s+a\s+responsabilite\s+limitee(?:\s+unipersonnelle)?|societe\s+par\s+actions\s+simplifiee(?:\s+unipersonnelle)?|"
                    + @"societe\s+en\s+commandite\s+(?:par\s+actions|simple)|societe\s+en\s+nom\s+collectif|societe\s+civile(?:\s+immobiliere)?|societe\s+anonyme)|"
                    + @"\bS\.?E\.?L\.?A\.?R\.?L\.?(?![A-Za-z])|\bSELURL\b|\bSELASU?\b|\bS\.?A\.?R\.?L\.?(?:U\b)?(?![A-Za-z])|\bE\.?U\.?R\.?L\.?(?![A-Za-z])|"
                    + @"\bS\.?A\.?S\.?(?:U\b\.?)?(?![A-Za-z])|\bS\.?N\.?C\.?(?![A-Za-z])|\bS\.?C\.?I\.?(?![A-Za-z])|\bS\.?C\.?[AS]\.?(?![A-Za-z])|\bS\.?A\.?(?![A-Za-z]))"
                    + @"\s*[,\-–]?\s*(?:(?i:unipersonnelle|a\s+associe\s+unique)\s*[,\-–]?\s*)?(?i:(?:au|a)\s+capital\b)")]
    private static partial Regex FormeAuCapital();

    /// <summary>La famille d'une forme ecrite (en toutes lettres ou en sigle) : SAS, SARL, SA, SNC, SCI, SC, SCA, SCS, SELARL, SELAS ; null si
    /// elle n'est pas reconnue.</summary>
    public static string? FamilleDe(string ecrite)
    {
        var t = Regex.Replace(SansAccents(ecrite).ToLowerInvariant().Replace('\u2019', '\''), @"\s+", " ").Trim();
        if (t.Contains("exercice liberal", StringComparison.Ordinal))
            return t.Contains("responsabilite limitee", StringComparison.Ordinal) ? "SELARL" : t.Contains("actions simplifiee", StringComparison.Ordinal) ? "SELAS" : null;
        if (t.Contains("responsabilite limitee", StringComparison.Ordinal)) return "SARL";
        if (t.Contains("actions simplifiee", StringComparison.Ordinal)) return "SAS";
        if (t.Contains("commandite par actions", StringComparison.Ordinal)) return "SCA";
        if (t.Contains("commandite simple", StringComparison.Ordinal)) return "SCS";
        if (t.Contains("nom collectif", StringComparison.Ordinal)) return "SNC";
        if (t.Contains("civile immobiliere", StringComparison.Ordinal)) return "SCI";
        if (t.Contains("societe anonyme", StringComparison.Ordinal)) return "SA";
        if (t.Contains("societe civile", StringComparison.Ordinal)) return "SC";
        return Regex.Replace(t, "[^a-z]", "") switch
        {
            "selarl" or "selurl" => "SELARL", "selas" or "selasu" => "SELAS", "sarl" or "sarlu" or "eurl" => "SARL", "sas" or "sasu" => "SAS",
            "snc" => "SNC", "sci" => "SCI", "sca" => "SCA", "scs" => "SCS", "sa" => "SA", _ => null,
        };
    }

    /// <summary>La famille de la forme du registre : son libelle (v2.FORME_JURIDIQUE_UTI.R_FORMEJURID_LIBELLE_ECRAN), sinon son code
    /// (INSPM_FORME_JURIDIQUE_UTI : « AS » = SAS, « RL » = SARL, les codes des dossiers de la copie de dev). Null : non reconnue.</summary>
    internal static string? FamilleDuRegistre(string forme, string code)
        => FamilleDe(forme) ?? code.Trim().ToUpperInvariant() switch { "AS" => "SAS", "RL" => "SARL", _ => null };

    /// <summary>Deux familles nomment-elles la meme forme ? La meme famille ; une societe d'exercice liberal et sa forme de base (SELARL et
    /// SARL, SELAS et SAS) ; une societe civile et une societe civile immobiliere.</summary>
    public static bool Compatibles(string? lue, string registre)
        => lue is not null && (lue == registre || (lue, registre) is ("SELARL", "SARL") or ("SARL", "SELARL") or ("SELAS", "SAS") or ("SAS", "SELAS")
                                                                   or ("SC", "SCI") or ("SCI", "SC"));

    /// <summary>Les declarations de confidentialite du flux : les pieces qu'un reperage SUR classe comme telles (titre lu, ou code PJ_146 a
    /// PJ_149 confirme par le texte).</summary>
    private static List<PieceFlux> Declarations(Pieces p)
        => [.. p.Lues!.Pieces.Where(x => x.Reperages.Any(r => r.Nature == NaturePiece.DeclarationConfidentialite && r.Sur))];

    /// <summary>Pas de declaration sure : pourquoi (classement incertain, ou aucune), pour un « Je ne sais pas ».</summary>
    private static string SansDeclaration(Pieces p)
        => p.Reperages(NaturePiece.DeclarationConfidentialite).FirstOrDefault() is ({ } piece, { } douteux)
            ? $"déclaration de confidentialité : classement incertain, pièce « {piece.Fichier} » ({douteux.Doute})"
            : "aucune pièce n'est reconnue comme la déclaration de confidentialité (sa présence : contrôle presence_declaration_confidentialite)";

    /// <summary>
    /// La categorie d'entreprise que NOMME la declaration de confidentialite (micro-entreprise, petite ou moyenne entreprise) contre le niveau
    /// demande (1 : micro ; 2 et 4 : petite ; 3 : moyenne). C'est « Cohérence taille / niveau de confidentialité » de RIG v2
    /// (coherence_type_entreprise, 73 depots de RIG_DEV, tous CORRESPOND : « Le corps du document mentionne explicitement « microentreprises »
    /// et le niveau de confidentialité de référence est NC 1 »). LA TAILLE CALCULEE sur les chiffres n'est pas ici : c'est taille_entreprise
    /// (<see cref="RegleTaille"/>, seuils <see cref="Seuils"/>) -- et le JSON INPI ne porte que le nombre de salaries (RigServiceWeb
    /// InpiDca.Json.cs:40, nbSalarie), ni total du bilan ni chiffre d'affaires.
    ///   - La seule categorie nommee est celle du niveau : Conforme. Plusieurs categories nommees : « Je ne sais pas ».
    ///   - Aucune categorie nommee, ou une autre lue par reconnaissance de texte : « Je ne sais pas ».
    ///   - Une autre categorie seule, dans la couche texte : Non conforme sans motif (la declaration ou le niveau est faux) -- a revoir.
    /// </summary>
    private static Regle RegleTypeEntreprise(DossierDca d, Pieces p)
    {
        var (niveau, srcNiveau) = NiveauDemande(d);
        if (niveau == 0)
            return SansObjet(new Preuve($"niveau 0 « {LibelleNiveau(0)} »", srcNiveau, "une confidentialité ou une présentation simplifiée demandée", srcNiveau),
                             "aucune confidentialité demandée : pas de déclaration dont lire la catégorie");
        if (niveau is < 0 or > 4) return NeSaitPas($"niveau de confidentialité {niveau} inconnu (0 à 4)");
        var attendue = niveau == 1 ? "micro-entreprise" : niveau == 3 ? "moyenne entreprise" : "petite entreprise";
        if (!p.Disponibles) return NeSaitPas(p.Raison);
        var declarations = Declarations(p);
        if (declarations.Count == 0) return NeSaitPas(SansDeclaration(p));
        var lues = declarations.SelectMany(x => x.Pages.Where(pg => !pg.SansTexte)
                                                .SelectMany(pg => Categories(pg.Texte).Select(c => new TexteLu(c.Categorie, c.Phrase, x, pg)))).ToList();
        var attendu = $"{attendue} (niveau {niveau} « {LibelleNiveau(niveau)} »)";
        Preuve De(TexteLu l) => new(l.Valeur, Source.DePiece(l.Piece, l.Page.Numero, l.Phrase), attendu, srcNiveau);
        if (lues.Count == 0)
        {
            var illisibles = declarations.SelectMany(x => x.PagesIllisibles()).ToList();
            return NeSaitPas("la déclaration de confidentialité ne nomme pas la catégorie d'entreprise (micro-entreprise, petite ou moyenne entreprise)"
                             + (illisibles.Count > 0 ? $" ; pièce illisible ({string.Join(" ; ", illisibles)})" : ""));
        }
        var nommees = lues.Select(l => l.Valeur).Distinct().ToList();
        if (nommees.Count > 1)
            return NeSaitPas($"la déclaration nomme plusieurs catégories ({string.Join(", ", nommees)}) : celle de la société se lit sur la pièce",
                             De(lues.FirstOrDefault(l => l.Valeur == attendue) ?? lues[0]));
        var recouverte = Recouverte(declarations);
        if (nommees[0] == attendue)
            return SansRecouvert(Ok(De(lues[0]), $"la déclaration « {lues[0].Piece.Fichier} » (page {lues[0].Page.Numero}) nomme la catégorie du niveau demandé ({attendue})"), recouverte);
        if (lues.FirstOrDefault(l => l.Page.Reconnaissance is null) is not { } fausse)
            return NeSaitPas($"catégorie lue « {lues[0].Valeur} » au lieu de « {attendue} », par reconnaissance de texte d'une page scannée : à vérifier sur la pièce", De(lues[0]));
        return SansRecouvert(Non(De(fausse), $"la déclaration nomme la catégorie « {fausse.Valeur} », le niveau demandé est celui d'une {attendue} : la déclaration ou le niveau de confidentialité est faux -- à revoir", null), recouverte);
    }

    /// <summary>Les categories d'entreprise nommees sur une page : (categorie, phrase citee -- la ligne, ou deux lignes jointes pour une
    /// mention coupee en fin de ligne, <see cref="Mentions"/>).</summary>
    private static IEnumerable<(string Categorie, string Phrase)> Categories(string texte)
        => from c in new[] { ("micro-entreprise", MicroEntreprise()), ("petite entreprise", PetiteEntreprise()), ("moyenne entreprise", MoyenneEntreprise()) }
           from phrase in Mentions(texte, c.Item2)
           select (c.Item1, phrase);

    /// <summary>
    /// Les phrases d'une page ou <paramref name="regex"/> trouve sa mention (texte sans accents, en minuscules) : chaque ligne, puis chaque
    /// ligne jointe a la suivante quand la mention est COUPEE par le retour a la ligne -- « en application de l'article L. 232- » puis « 25 du
    /// code de commerce » (declaration du flux 88977 de RIG_DEV, validee, lue ligne a ligne en dca-1.4.0 avant ce correctif : bloquee a
    /// tort). La phrase citee est la ligne, ou les deux lignes jointes par un espace : elle est sur la page aux espaces pres.
    /// </summary>
    private static IEnumerable<string> Mentions(string texte, Regex regex)
    {
        var lignes = texte.Split('\n').Select(l => l.Trim()).Where(l => l.Length > 0).ToList();
        for (var i = 0; i < lignes.Count; i++)
        {
            var norme = SansAccents(lignes[i]).ToLowerInvariant();
            if (regex.Match(norme) is { Success: true } m) { yield return Citer(lignes[i], norme, m.Index, m.Index + m.Length); continue; }
            if (i + 1 >= lignes.Count) continue;
            // fix-ok: mention coupee en fin de ligne (« L. 232- » / « 25 du code de commerce », flux 88977 de RIG_DEV, pdftotext) -- lue jointe.
            var jointe = lignes[i] + " " + lignes[i + 1];
            var normeJointe = SansAccents(jointe).ToLowerInvariant();
            if (regex.Match(normeJointe) is { Success: true } j && j.Index < lignes[i].Length && j.Index + j.Length > lignes[i].Length + 1)
                yield return Citer(jointe, normeJointe, j.Index, j.Index + j.Length);
        }
    }

    [GeneratedRegex(@"\bmicro[\s\-]?entreprises?\b")]
    private static partial Regex MicroEntreprise();

    [GeneratedRegex(@"\bpetites?\s+entreprises?\b")]
    private static partial Regex PetiteEntreprise();

    [GeneratedRegex(@"\bmoyennes?\s+entreprises?\b")]
    private static partial Regex MoyenneEntreprise();

    /// <summary>
    /// La declaration de confidentialite cite-t-elle l'article L.232-25 du code de commerce, qui ouvre la confidentialite ? C'est « Présence du
    /// texte légal » de RIG v2 : presence_articles_legaux sur la declaration des comptes (PJ_146, 67 depots de RIG_DEV) et presence_texte_legal
    /// sur celle du compte de resultat (PJ_149, 6 depots), tous CORRESPOND ; ses explications citent « en application de l'article L.232-25 »,
    /// « ne seront pas rendus publics », « déposés en annexe au Registre du commerce ».
    ///   - « 232-25 » lu dans la declaration (L.232-25, L 232-25, L232-25) : Conforme.
    ///   - Non lu, le corps de la declaration etant lisible dans la couche texte : Non conforme sans motif -- la declaration s'ecarte des modeles
    ///     du code de commerce, le greffier juge s'il la reclame.
    ///   - Non lu sur une page lue par reconnaissance de texte, corps non lu (texte partiel), ou page illisible : « Je ne sais pas ».
    /// </summary>
    private static Regle RegleArticlesLegaux(DossierDca d, Pieces p)
    {
        var attente = AttenduDeclaration(d);
        const string attendu = "l'article L.232-25 du code de commerce cité";
        if (!attente.Attendue)
            return SansObjet(new Preuve(attente.Pourquoi, attente.Source, "une déclaration de confidentialité exigée", attente.Source), attente.Pourquoi);
        if (!p.Disponibles) return NeSaitPas(p.Raison);
        var declarations = Declarations(p);
        if (declarations.Count == 0) return NeSaitPas(SansDeclaration(p));
        var srcLoi = Source.DeChamp("code de commerce, L.232-25 (déclaration de confidentialité) et ses modèles de déclaration");
        var pages = declarations.SelectMany(x => x.Pages.Where(pg => !pg.SansTexte).Select(pg => (Piece: x, Page: pg))).ToList();
        var recouverte = Recouverte(declarations);
        foreach (var (x, pg) in pages)
            if (Mentions(pg.Texte, Article23225()).FirstOrDefault() is { } phrase)
                return SansRecouvert(Ok(new Preuve("article L.232-25 cité", Source.DePiece(x, pg.Numero, phrase), attendu, srcLoi),
                                        $"la déclaration « {x.Fichier} » (page {pg.Numero}) cite l'article L.232-25"), recouverte);
        var illisibles = declarations.SelectMany(x => x.PagesIllisibles()).ToList();
        if (illisibles.Count > 0) return NeSaitPas($"l'article L.232-25 n'est pas lu ; pièce illisible ({string.Join(" ; ", illisibles)})");
        if (!pages.Any(t => t.Page.Texte.Split('\n').Select(l => SansAccents(l.Trim()).ToLowerInvariant())
                                .Any(l => !l.StartsWith("declaration de", StringComparison.Ordinal) && CorpsDeDeclaration().IsMatch(l))))
            return NeSaitPas("l'article L.232-25 n'est pas lu, ni le corps de la déclaration (« ne seront pas rendus publics »…) : texte partiel, le reste est peut-être en image");
        if (pages.Any(t => t.Page.Reconnaissance is not null))
            return NeSaitPas("l'article L.232-25 n'est pas lu sur la déclaration, lue par reconnaissance de texte : un chiffre mal lu se vérifie sur la pièce");
        var (premiere, page) = pages[0];
        var titre = page.Texte.Split('\n').Select(l => l.Trim()).First(l => l.Length > 0);
        return SansRecouvert(Non(new Preuve("aucune référence à l'article L.232-25", Source.DePiece(premiere, page.Numero, titre.Length <= 200 ? titre : titre[..200].Trim()), attendu, srcLoi),
                   $"la déclaration « {premiere.Fichier} » ne cite pas l'article L.232-25 du code de commerce (son texte est lu en entier) : elle s'écarte des modèles -- à revoir", null), recouverte);
    }

    /// <summary>« 232-25 », colle ou non a son « L » (« L232-25 » : pas de limite de mot entre « l » et « 2 »), pas dans un nombre plus long.</summary>
    [GeneratedRegex(@"(?<!\d)232\s*[-\u2010-\u2015.]\s*25(?!\d)")]
    private static partial Regex Article23225();

    /// <summary>Le corps d'une declaration est-il lu (« ne seront pas rendus publics », « confidentialité ») sur une ligne qui n'est pas son
    /// titre (« Déclaration de confidentialité… ») ? Sinon son texte est partiel (titre seul, corps en image) et l'absence d'une mention ne
    /// prouve rien.</summary>
    [GeneratedRegex(@"ne (?:seront|sera) pas rendus? publics?|\bconfidentialite\b|publicite simplifiee|presentation simplifiee")]
    private static partial Regex CorpsDeDeclaration();

    /// <summary>
    /// Le compte de resultat CONFIDENTIEL n'est pas chiffre dans une piece PUBLIEE. C'est « Présence de données chiffrées du compte de
    /// résultat » de RIG v2 (presence_donnees_chiffrees_compte_resultat, sur la declaration de confidentialite du compte de resultat PJ_149 :
    /// attendu « NON ») et le motif des greffiers « Merci de retirer le compte de résultat de la pièce du bilan, cela pourrait nuire à la
    /// confidentialité » (31 motifs de RIG_DEV depuis 2025, rattaches en motifs-2).
    ///   - Le compte de resultat est confidentiel aux niveaux 1 (comptes), 2 (compte de resultat) et 4 ; ailleurs : Sans objet.
    ///   - Les pieces publiees : la declaration de confidentialite (reperage sur, ou code PJ_146 a PJ_149) a tout niveau ; aux niveaux 2 et 4,
    ///     les pieces que leur CODE INPI annonce comme le bilan ou l'annexe sans compte de resultat (PJ_102, PJ_104, PJ_154, PJ_233, PJ_234).
    ///     Une piece « bilan, compte de résultat et annexes » (PJ_231, PJ_232) n'est pas jugee ici : rien ne dit qu'elle est la piece publiee.
    ///   - Une page chiffree d'un compte de resultat : un titre de compte de resultat (« COMPTE DE RÉSULTAT », formulaires 2052 / 2053 / 2033-B,
    ///     ClassementPieces.Detecter) et au moins quatre postes differents (chiffre d'affaires, produits et charges d'exploitation, resultats,
    ///     impots sur les benefices…) sur des lignes qui portent un montant.
    ///   - Une telle page dans une piece publiee, couche texte : Non conforme, avec motif ; lue par reconnaissance de texte : « Je ne sais pas ».
    ///     Aucune : Conforme. Aucune piece publiee reconnue : « Je ne sais pas ».
    /// </summary>
    private static Regle RegleResultatPublie(DossierDca d, Pieces p)
    {
        var (niveau, srcNiveau) = NiveauDemande(d);
        if (niveau is not (1 or 2 or 4))
            return SansObjet(new Preuve($"niveau {niveau} « {LibelleNiveau(niveau)} »", srcNiveau, "un compte de résultat confidentiel (niveaux 1, 2 ou 4)", srcNiveau),
                             "le compte de résultat n'est pas confidentiel : il peut figurer dans les pièces publiées");
        if (!p.Disponibles) return NeSaitPas(p.Raison);
        var publiees = p.Lues!.Pieces.Select(x => (Piece: x, Pourquoi: PiecePubliee(x, niveau, d.Flux.Fichiers))).Where(t => t.Pourquoi is not null).ToList();
        var attendu = $"aucun compte de résultat chiffré dans les pièces publiées (niveau {niveau} « {LibelleNiveau(niveau)} »)";
        if (publiees.Count == 0)
            return NeSaitPas("aucune pièce publiée reconnue (déclaration de confidentialité"
                             + (niveau is 2 or 4 ? ", bilan ou annexe que leur code INPI annonce sans compte de résultat" : "") + ") : rien à lire");
        var recouverte = Recouverte(publiees.Select(t => t.Piece));
        var chiffrees = (from t in publiees
                         from pg in t.Piece.Pages
                         where !pg.SansTexte
                         let titre = ResultatChiffre(pg.Texte)
                         where titre is not null
                         select new TexteLu(t.Pourquoi!, titre, t.Piece, pg)).ToList();
        if (chiffrees.Count == 0)
        {
            var illisibles = publiees.SelectMany(t => t.Piece.PagesIllisibles()).ToList();
            if (illisibles.Count > 0) return NeSaitPas($"pièce publiée illisible ({string.Join(" ; ", illisibles)}) : le compte de résultat y est peut-être");
            return SansRecouvert(Ok(new Preuve($"aucune page de compte de résultat chiffrée dans {string.Join(", ", publiees.Select(t => $"« {t.Piece.Fichier} » ({t.Pourquoi})"))}", p.Dossier, attendu, srcNiveau),
                                    $"le compte de résultat confidentiel n'est chiffré dans aucune pièce publiée ({publiees.Count} lue(s))"), recouverte);
        }
        Preuve De(TexteLu c) => new($"compte de résultat chiffré dans « {c.Piece.Fichier} » ({c.Valeur})", Source.DePiece(c.Piece, c.Page.Numero, c.Phrase), attendu, srcNiveau);
        if (chiffrees.FirstOrDefault(c => c.Page.Reconnaissance is null) is not { } sure)
            return NeSaitPas($"une page de compte de résultat chiffrée est lue, par reconnaissance de texte, dans une pièce publiée (« {chiffrees[0].Piece.Fichier} ») : à vérifier sur la pièce", De(chiffrees[0]));
        return SansRecouvert(Non(De(sure), $"le compte de résultat est chiffré dans « {sure.Piece.Fichier} » (page {sure.Page.Numero}), pièce publiée, alors que sa confidentialité est demandée",
                   $"Le compte de résultat figure dans la pièce « {Path.GetFileName(sure.Piece.Fichier)} », qui est publiée : sa confidentialité étant demandée, veuillez l'en retirer."), recouverte);
    }

    /// <summary>Les annonces (ClassementPieces.AnnonceDuNom) des pieces publiees aux niveaux 2 et 4 : le bilan et l'annexe sans le compte de resultat.</summary>
    private static readonly HashSet<string> CodesBilanSansResultat = ["code PJ_102", "code PJ_104", "code PJ_154", "code PJ_233", "code PJ_234"];

    /// <summary>Pourquoi la piece est publiee ; null : elle ne l'est pas, ou rien ne le dit.</summary>
    private static string? PiecePubliee(PieceFlux x, int niveau, IReadOnlyList<FichierDeclare> declares)
    {
        var annonce = ClassementPieces.AnnonceDuNom(x.Fichier, declares);
        if (annonce?.Retiree == true) return null;
        if (x.Reperages.Any(r => r.Nature == NaturePiece.DeclarationConfidentialite && r.Sur)
            || (annonce is { } a && a.Origine.StartsWith("code PJ_", StringComparison.Ordinal) && a.Natures.Contains(NaturePiece.DeclarationConfidentialite)))
            return "déclaration de confidentialité, publiée";
        if (niveau is 2 or 4 && annonce is { } b && CodesBilanSansResultat.Contains(b.Origine))
            return $"{b.Libelle}, publié sans le compte de résultat ({b.Origine})";
        return null;
    }

    /// <summary>Une page chiffree d'un compte de resultat : la ligne de son titre si la page a un titre de compte de resultat et au moins quatre
    /// postes differents sur des lignes qui portent un montant ; sinon null.</summary>
    private static string? ResultatChiffre(string texte)
    {
        if (ClassementPieces.Detecter(texte).FirstOrDefault(x => x.Nature == NaturePiece.CompteResultat && x.Titre) is not { } titre) return null;
        var postes = new HashSet<string>(StringComparer.Ordinal);
        foreach (var brute in texte.Split('\n'))
        {
            var norme = SansAccents(brute.Trim()).ToLowerInvariant();
            if (PosteDeResultat().Match(norme) is { Success: true } m && MontantDansLigne().IsMatch(norme[(m.Index + m.Length)..]))
                postes.Add(m.Groups["poste"].Value);
        }
        return postes.Count >= 4 ? titre.Phrase : null;
    }

    [GeneratedRegex(@"^(?:total\s+(?:des\s+)?)?(?<poste>produits d'exploitation|charges d'exploitation|chiffres? d'affaires nets?|ventes de marchandises|production vendue|"
                    + @"achats de marchandises|salaires et traitements|charges sociales|dotations aux amortissements|resultat d'exploitation|resultat financier|"
                    + @"resultat courant avant impots|resultat exceptionnel|impots sur les benefices|benefice ou perte|produits financiers|charges financieres|"
                    + @"produits exceptionnels|charges exceptionnelles)")]
    private static partial Regex PosteDeResultat();

    /// <summary>Un montant sur la ligne : un nombre d'au moins trois chiffres, groupes de milliers compris (« 1 234 567 », « 12 345,67 »).</summary>
    [GeneratedRegex(@"(?<![\d/])\d{1,3}(?:[ \u00a0\u202f.]\d{3})+(?:,\d{1,2})?(?![\d/])|(?<![\d/])\d{3,}(?:,\d{1,2})?(?![\d/])")]
    private static partial Regex MontantDansLigne();

    // --------------------------------------------------------------------------------------------------------------------------------
    // REGLES DE CODE SUR VALEURS LUES
    // --------------------------------------------------------------------------------------------------------------------------------

    private sealed record Valeurs(IReadOnlyDictionary<string, ValeurLue> Lues, IReadOnlyDictionary<string, string> Manquantes)
    {
        public (decimal Montant, ValeurLue Lue)? Montant(string id)
            => Lues.TryGetValue(id, out var v) && LireMontant(v.Valeur) is { } m ? (m, v) : null;
        public string Pourquoi(string id)
            => Lues.TryGetValue(id, out var v) ? $"« {v.Valeur} » n'est pas un montant" : Manquantes.GetValueOrDefault(id, "valeur non lue");
    }

    /// <summary>Les seuils de taille (C. com. L.123-16 et D.123-200) : total du bilan, chiffre d'affaires net, salaries. Releves par le
    /// decret n° 2024-152 du 28/02/2024 pour les exercices ouverts a compter du 01/01/2024 (micro 450 k€ / 900 k€ / 10 ; petite 7,5 M€ /
    /// 15 M€ / 50 ; moyenne 25 M€ / 50 M€ / 250), avant : 350 k€ / 700 k€, 6 M€ / 12 M€, 20 M€ / 40 M€.</summary>
    internal static (decimal Bilan, decimal Ca, int Salaries, string Categorie, string Texte) Seuils(int niveau, DateTime debutExercice)
    {
        var neufs = debutExercice >= new DateTime(2024, 1, 1);
        var categorie = niveau == 1 ? "micro-entreprise" : niveau == 3 ? "moyenne entreprise" : "petite entreprise";
        var (b, c, s) = (niveau, neufs) switch
        {
            (1, true) => (450_000m, 900_000m, 10), (1, false) => (350_000m, 700_000m, 10),
            (3, true) => (25_000_000m, 50_000_000m, 250), (3, false) => (20_000_000m, 40_000_000m, 250),
            (_, true) => (7_500_000m, 15_000_000m, 50), (_, false) => (6_000_000m, 12_000_000m, 50),
        };
        return (b, c, s, categorie, $"{categorie} : pas plus d'un seuil dépassé sur trois ({Euros(b)} de bilan, {Euros(c)} de chiffre d'affaires, {s} salariés ; "
                         + (neufs ? "décret 2024-152, exercices ouverts depuis le 01/01/2024" : "seuils d'avant le décret 2024-152") + ")");
    }

    /// <summary>La confidentialite ou la presentation simplifiee demandee contre la taille : la categorie (C. com. L.232-25) exige de ne
    /// pas depasser deux des trois seuils. Deux seuils connus depasses : Non conforme ; deux connus respectes : Conforme ; sinon on ne sait
    /// pas. Un depassement ne compte que sur deux exercices consecutifs (L.123-16) : la raison le rappelle au greffier.</summary>
    private static Regle RegleTaille(DossierDca d, Valeurs v)
    {
        var (niveau, srcNiveau) = NiveauDemande(d);
        if (niveau == 0)
            return SansObjet(new Preuve($"niveau 0 « {LibelleNiveau(0)} »", srcNiveau, "une confidentialité ou une présentation simplifiée demandée", srcNiveau),
                             "ni confidentialité ni présentation simplifiée demandée : la taille n'a pas à être vérifiée");
        var debut = d.Inpi.DateDebut ?? d.Cloture().Date?.AddDays(1).AddYears(-1) ?? DateTime.Today;
        var seuils = Seuils(niveau, debut);
        var criteres = new List<(string Nom, bool? Depasse, string Valeur, Source? Source)>();
        if (v.Montant(ValeurTotalBilan) is { } bilan) criteres.Add(("bilan", bilan.Montant > seuils.Bilan, $"total du bilan {Euros(bilan.Montant)}", bilan.Lue.Source));
        else criteres.Add(("bilan", null, $"total du bilan : {v.Pourquoi(ValeurTotalBilan)}", null));
        if (v.Montant(ValeurChiffreAffaires) is { } ca) criteres.Add(("ca", ca.Montant > seuils.Ca, $"chiffre d'affaires {Euros(ca.Montant)}", ca.Lue.Source));
        else criteres.Add(("ca", null, $"chiffre d'affaires : {v.Pourquoi(ValeurChiffreAffaires)}", null));
        if (d.Inpi.Lu && d.Inpi.NbSalaries is { } sal)
            criteres.Add(("salaries", sal > seuils.Salaries, $"{sal} salarié(s)", Source.DeChamp(d.ChampInpi("annualAccount.content.comptesAnnuels.nbSalarie"))));
        else criteres.Add(("salaries", null, "salariés : non déclarés dans le JSON INPI", null));
        var trouve = string.Join(" ; ", criteres.Select(c => c.Valeur));
        var src = criteres.FirstOrDefault(c => c.Source is not null).Source;
        var depasses = criteres.Count(c => c.Depasse == true);
        var respectes = criteres.Count(c => c.Depasse == false);
        if (src is null) return NeSaitPas($"aucun critère de taille connu : {trouve}");
        var preuve = new Preuve(trouve, src, seuils.Texte, srcNiveau);
        if (depasses >= 2)
            return Non(preuve, $"{depasses} seuils sur 3 dépassés pour « {LibelleNiveau(niveau)} » -- le changement de catégorie ne vaut qu'après deux exercices consécutifs (C. com. L.123-16) : vérifier l'exercice précédent",
                       $"La taille de l'entreprise ({trouve}) dépasse les seuils de la catégorie « {seuils.Categorie} » : la demande « {LibelleNiveau(niveau)} » ne lui est pas ouverte (article L.232-25 du code de commerce).");
        if (respectes >= 2) return Ok(preuve, $"{respectes} seuils sur 3 respectés pour « {LibelleNiveau(niveau)} »");
        return NeSaitPas($"trop peu de critères connus pour trancher ({trouve})", preuve);
    }

    /// <summary>Le capital social du passif du bilan contre celui du registre (v2.CAPITAL) ; un capital variable peut differer. Regle du cote
    /// sur (lot 17, dca-1.7.0) : Conforme seulement AU CENTIME ; un ecart d'un euro au plus (bilan arrondi a l'euro) rend « Je ne sais pas »
    /// -- avant, un euro d'ecart passait Conforme. Le moteur fait d'abord trancher ce controle par le code (LecturesParLeCode.CapitalDuBilan).</summary>
    private static Regle RegleCapital(DossierDca d, Valeurs v)
    {
        if (d.Dossier is not { } dossier) return NeSaitPas("aucun dossier RCS rattaché : pas de capital inscrit");
        var srcBase = Source.DeChamp(d.ChampDossier("v2.CAPITAL.CPTL_MONTANT"));
        if (dossier.Capital is not { } inscrit) return NeSaitPas("aucun capital inscrit au registre (personne physique ou capital absent)");
        if (v.Montant(ValeurCapital) is not { } lu) return NeSaitPas($"capital au bilan : {v.Pourquoi(ValeurCapital)}");
        var bilan = lu.Montant;
        var preuve = new Preuve(Euros(bilan), lu.Lue.Source, Euros(inscrit), srcBase);
        if (dossier.CapitalVariable) return SansObjet(preuve, "capital variable : le montant du bilan peut différer du capital inscrit");
        var ecart = Math.Abs(Math.Round(bilan, 2) - Math.Round(inscrit, 2));
        if (ecart == 0m) return Ok(preuve, "le capital du bilan est celui du registre, au centime");
        if (ecart <= 1m) return NeSaitPas($"écart de {Euros(ecart)} entre le capital du bilan et celui du registre (bilan arrondi à l'euro ?) : au centime, ils ne concordent pas", preuve);
        return Non(preuve, "le capital du bilan n'est pas celui du registre : une modification du capital n'a peut-être pas été inscrite -- à revoir", null);
    }

    /// <summary>
    /// Le resultat de l'exercice au bilan contre celui que la resolution d'affectation approuvee affecte (valeur_bilan_vs_pvag), sur les
    /// valeurs CITEES par la lecture IA. Regle du cote sur (lot 16, dca-1.6.0) : Conforme seulement AU CENTIME ; un ecart d'un euro au plus
    /// (arrondi a l'euro), ou un ecart lu sur une page scannee (Source.Lecture : un chiffre mal lu), rend « Je ne sais pas ». Avant : un euro
    /// d'ecart passait Conforme. Le moteur fait d'abord trancher ce controle par le code (LecturesParLeCode.ResultatBilanPv).
    /// </summary>
    private static Regle RegleResultat(Valeurs v)
    {
        if (v.Montant(ValeurResultatBilan) is not { } lb) return NeSaitPas($"résultat au bilan : {v.Pourquoi(ValeurResultatBilan)}");
        if (v.Montant(ValeurResultatAffectation) is not { } la) return NeSaitPas($"résultat affecté : {v.Pourquoi(ValeurResultatAffectation)}");
        var (bilan, affecte) = (lb.Montant, la.Montant);
        var preuve = new Preuve(Euros(affecte), la.Lue.Source, Euros(bilan), lb.Lue.Source);
        var ecart = Math.Abs(Math.Round(bilan, 2) - Math.Round(affecte, 2));
        if (ecart == 0m) return Ok(preuve, "l'assemblée affecte le résultat inscrit au bilan, au centime");
        if (ecart <= 1m) return NeSaitPas($"écart de {Euros(ecart)} entre le résultat affecté et celui du bilan (arrondi à l'euro ?) : au centime, ils ne concordent pas", preuve);
        if (la.Lue.Source.Lecture is not null || lb.Lue.Source.Lecture is not null)
            return NeSaitPas("le résultat affecté n'est pas celui du bilan, mais l'un des deux est lu par reconnaissance de texte d'une page scannée : un chiffre mal lu se vérifie sur la pièce", preuve);
        return Non(preuve, "le résultat affecté n'est pas celui du bilan",
                   $"Le résultat affecté par l'assemblée ({Euros(affecte)}) n'est pas le résultat de l'exercice inscrit au bilan ({Euros(bilan)}).");
    }

    // --------------------------------------------------------------------------------------------------------------------------------
    // OUTILS
    // --------------------------------------------------------------------------------------------------------------------------------

    private static string Chiffres(string? s) => new((s ?? "").Where(char.IsAsciiDigit).ToArray());

    internal static string SansAccents(string s)
    {
        var d = s.Normalize(NormalizationForm.FormD);
        return new string(d.Where(c => CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark).ToArray()).Normalize(NormalizationForm.FormC);
    }

    /// <summary>Les formes juridiques en sigle : <see cref="NomCompare"/> les retire ; un nom de personne qui en suit une est une denomination.</summary>
    internal static readonly HashSet<string> Formes =
        ["SA", "SAS", "SASU", "SARL", "EURL", "SNC", "SCS", "SCA", "SCI", "SCP", "SELARL", "SELAS", "SELAFA", "SELCA", "SCM", "SCEA", "GAEC", "EARL", "GIE", "SC"];

    /// <summary>Une denomination comparable : sans accents, en majuscules, sans ponctuation, sans les formes juridiques (SAS, SARL...).</summary>
    internal static string NomCompare(string s)
    {
        var mots = Regex.Replace(SansAccents(s).ToUpperInvariant().Replace("&", " ET "), "[^A-Z0-9]+", " ")
                        .Split(' ', StringSplitOptions.RemoveEmptyEntries).Where(m => !Formes.Contains(m));
        return string.Join(' ', mots);
    }

    /// <summary>Les mots qui ne nomment pas : articles, « SOCIETE », formes juridiques ecrites en toutes lettres.</summary>
    private static readonly HashSet<string> MotsGeneriques =
        ["SOCIETE", "STE", "LA", "LE", "LES", "L", "DE", "DU", "DES", "D", "ET", "EN", "A", "AU", "AUX", "ANONYME", "SIMPLIFIEE", "RESPONSABILITE",
         "LIMITEE", "UNIPERSONNELLE", "PAR", "ACTIONS", "CIVILE", "COOPERATIVE", "AGRICOLE"];

    private static List<string> MotsDuNom(string s) => [.. NomCompare(s).Split(' ', StringSplitOptions.RemoveEmptyEntries).Where(m => !MotsGeneriques.Contains(m))];

    /// <summary>
    /// Deux denominations nomment-elles la meme societe ? Mot a mot apres <see cref="NomCompare"/> (accents, casse, ponctuation, formes
    /// juridiques) et sans les mots qui ne nomment pas (« SOCIETE », articles, formes en toutes lettres) : les memes mots ; ou, quand l'une
    /// en a au moins deux, ses mots sont DANS L'ORDRE des mots de l'autre ou leurs debuts d'au moins trois lettres -- une denomination abregee
    /// (« SEMINAIRE REUSSITE RECEP RESTAUR » pour « 2S3R Service, Séminaire, Réussite, Réception, Restauration »), un nom sans son sigle
    /// (« GRENOBLE RODAGE INDUSTRIE » pour « GRENOBLE RODAGE INDUSTRIE - G.R.I. »). <paramref name="tronquee"/> : la declaree est coupee
    /// (DMTDCA_RAISON_SOCIALE, 50 caracteres) et peut s'arreter au milieu d'un mot. Lot 8 : flux 67473, 89171 et 89172 de RIG_DEV.
    /// </summary>
    public static bool MemeNom(string declaree, string registre, bool tronquee = false)
    {
        var (a, b) = (MotsDuNom(declaree), MotsDuNom(registre));
        if (a.Count == 0 || b.Count == 0) return false;
        if (a.SequenceEqual(b)) return true;
        if (tronquee && string.Join(' ', b).StartsWith(string.Join(' ', a), StringComparison.Ordinal)) return true;
        return Inclus(a, b) || Inclus(b, a);
    }

    /// <summary>Les mots de <paramref name="court"/> (deux au moins) sont, dans l'ordre, des mots de <paramref name="autre"/> ou leurs debuts
    /// d'au moins trois lettres.</summary>
    private static bool Inclus(List<string> court, List<string> autre)
    {
        if (court.Count < 2) return false;
        var j = 0;
        foreach (var m in court)
        {
            while (j < autre.Count && autre[j] != m && !(m.Length >= 3 && autre[j].StartsWith(m, StringComparison.Ordinal))) j++;
            if (j++ >= autre.Count) return false;
        }
        return true;
    }

    /// <summary>Un montant cite : « 1 234 567,89 », « 1.234.567,89 », « 1234567.89 », « -12 345 », « (12 345) », « 12 345 € ».</summary>
    public static decimal? LireMontant(string? s)
    {
        if (string.IsNullOrWhiteSpace(s)) return null;
        var t = s.Trim().Replace("€", "").Replace("EUR", "", StringComparison.OrdinalIgnoreCase).Replace('\u00a0', ' ').Replace('\u202f', ' ').Trim();
        // Le signe n'est lu qu'en tete (ou entre parentheses) : « 12-34 » n'est pas un montant.
        var negatif = false;
        if (t.StartsWith('-')) { negatif = true; t = t[1..]; }
        else if (t.StartsWith('(') && t.EndsWith(')')) { negatif = true; t = t[1..^1]; }
        else if (t.StartsWith('+')) t = t[1..];
        t = Regex.Replace(t, @"\s", "");
        if (t.Length == 0 || !Regex.IsMatch(t, @"^[0-9.,]+$")) return null;
        var virgule = t.LastIndexOf(',');
        var point = t.LastIndexOf('.');
        // Le separateur decimal est le dernier des deux s'il est suivi d'au plus deux chiffres ; l'autre groupe les milliers.
        var dec = Math.Max(virgule, point);
        string entier, fraction = "";
        if (dec >= 0 && t.Length - dec - 1 is 1 or 2) { entier = t[..dec]; fraction = t[(dec + 1)..]; }
        else entier = t;
        entier = entier.Replace(",", "").Replace(".", "");
        if (!decimal.TryParse(fraction.Length > 0 ? $"{entier}.{fraction}" : entier, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var m)) return null;
        return negatif ? -m : m;
    }
}
