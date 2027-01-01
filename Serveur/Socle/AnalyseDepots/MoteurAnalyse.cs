using System.Globalization;
using System.Text;
using Microsoft.Data.SqlClient;

namespace RigV3.Serveur.Socle.AnalyseDepots;

/// <summary>
/// LE MOTEUR D'ANALYSE D'UN DCA DEMATERIALISE (lot 1 du plan-d1e0a60a ; cadrage : docs/analyse-dca/cadrage.md). Il ne fait que LIRE :
/// la base par DossierDca (LectureV2), les pieces par <see cref="ILecteurPieces"/>, la lecture IA par <see cref="ILecteurIa"/> ; il rend
/// une <see cref="Analyse"/> que le lot 4 enregistre dans ses tables soc.*.
///
///   1. LES PIECES : lues une fois. Sans lecteur : les controles de pieces rendent « Je ne sais pas : lecture des pièces non branchée ».
///      Dossier des pieces absent ou vide (PiecesDuFlux.Introuvables) : l'analyse est IMPOSSIBLE (« pièces introuvables (chemin) »,
///      cadrage) ; les controles de la base tournent quand meme et sont gardes, pour le greffier, mais aucune synthese n'est donnee.
///   2. ETAGE 1 : ReglesDca.Etage1, sans IA.
///   3. ETAGE 2 : chaque ControleIa (catalogue du lot 3, QuestionsDca.cs) pose SA question fermee sur la premiere piece ou le classement a
///      reconnu sa nature ; puis les valeurs de ReglesDca.LecturesValeurs sont lues et ReglesDca.SurValeurs compare les montants. Sans
///      lecteur IA (porte desactivee, le cas par defaut), tous rendent « Je ne sais pas : lecture IA non branchée ». AVANT la question, le
///      CODE lit les pieces (LecturesParLeCode.Lit : le vote, la date et le lieu, le signataire et sa qualite, l'associe unique, le signataire
///      de la declaration) et tranche les regles sur valeurs qu'il sait lire (TrancheSurValeurs : valeur_bilan_vs_pvag, le capital, la taille ;
///      lots 16 et 17, LecturesParLeCode.cs) : un verdict tranche (phrase citee retrouvee sur la page) est rendu a l'etage 1,
///      sans question ; un « je ne sais pas » laisse la question se poser, sa raison en tete de la reponse. Une reponse qui ne
///      porte pas page ET citation, ou dont la page n'existe pas dans la piece, est un « je ne sais pas » ; la verification que la phrase
///      citee est bien sur la page est la garde du lot 3 (GardeCitation.cs), dans son lecteur.
///   4. SYNTHESE : « A reclamer » des qu'un controle est Non conforme AVEC un motif de reclamation ; « Pret a valider » SEULEMENT si chaque
///      controle est Conforme AVEC SA PREUVE (lot 19) ou Sans objet avec sa raison (LaissePasser, lot 18) ; sinon « A revoir » -- un Non
///      conforme sans motif (une alerte que RIG v2 ne reclame pas : cloture hors date statutaire, societe radiee, ecart flux / INPI...), un
///      seul « Je ne sais pas », un Conforme sans preuve complete, un Sans objet sans raison, aucun controle. Le cadrage dit « A reclamer = au moins un Non conforme » : la nuance « sans motif »
///      evite de proposer une reclamation que RIG v2 ne fait pas, et elle est visible dans le resultat (MotifReclamation nul).
///   5. LE TEXTE DE RECLAMATION : un motif par controle Non conforme, avec la piece et la page quand la preuve vient d'une piece.
/// Jamais de silence : flux introuvable, erreur SQL, lecteur qui leve -> etat Impossible et sa raison ; une regle qui leve -> son controle
/// rend « Je ne sais pas : erreur du contrôle ».
/// </summary>
/// <remarks>LA SIGNATURE (lot 15) : avec un <see cref="DetecteurSignature"/> (reglage AnalyseDepots:Signature, eteint par defaut),
/// presence_signature et signature_declaration_confidentialite sont tranchees SUR LE SERVEUR par lui seul (SignatureDca.Trancher) : Conforme
/// SEULEMENT pour une signature detectee au-dessus du seuil sur la page de cloture ; tout le reste rend « Je ne sais pas » avec la raison du
/// detecteur, jamais Non conforme, et la lecture IA n'est pas interrogee pour eux. Detecteur eteint : rien ne change (lecture IA).</remarks>
public sealed class MoteurAnalyse(ILecteurPieces? pieces, ILecteurIa? ia, IReadOnlyList<ControleIa>? controlesIa = null, Func<DateTime>? horloge = null,
                                  DetecteurSignature? signature = null)
{
    /// <summary>La version des regles. A CHANGER a chaque changement d'une regle, d'un id ou d'un catalogue : chaque analyse la garde, et le
    /// banc de fiabilite (lot 6) ne compare que des analyses d'une meme version. dca-1.1.0 (lot 7) : les pages scannees sont lues par
    /// reconnaissance de texte (OcrPages.cs) et « bilan_lisible » ne juge que les pieces des comptes. dca-1.2.0 (lot 8) : les blocages a
    /// tort mesures sur 167 depots de RIG_DEV sont corriges dans ReglesDca.cs -- niveau de confidentialite en mode expert de l'INPI,
    /// « annule et remplace » d'un exercice deja depose, date statutaire changee apres la cloture, ancienne denomination, abreviations et
    /// sigle, nom inconnu a SIREN identique (« Je ne sais pas »), debut d'exercice declare qui contredit le registre (« Je ne sais pas ») --,
    /// et un depot fait apres l'arrivee du flux ne compte plus comme depot anterieur (DossierDca). dca-1.3.0 (lot 10) : trois controles de
    /// RIG v2 decides sans IA -- verification_frais_dca (relances et injonction de l'exercice dues a l'arrivee du flux, hors du paiement du
    /// guichet unique), verification_greffe (le dossier rattache au greffe qui recoit le flux) et verification_date_piece (la date de
    /// cloture imprimee sur le bilan et le compte de resultat, lue par le code). dca-1.4.0 (lot 11) : quatre controles de RIG v2 decides
    /// sans IA -- coherence_forme_juridique, coherence_type_entreprise, presence_articles_legaux (presence_texte_legal de RIG v2 compris),
    /// presence_donnees_chiffrees_compte_resultat (ReglesDca.cs) -- et une question fermee de lecture, verification_identite_signataire
    /// (QuestionsDca.cs : le signataire de la declaration de confidentialite). dca-1.5.0 (lot 15) : presence_signature et
    /// signature_declaration_confidentialite tranchees par le detecteur local de signatures quand il est regle (DetecteurSignature.cs).
    /// dca-1.6.0 (lot 16) : le proces-verbal lu PAR LE CODE (LecturesParLeCode.cs), avant toute question fermee -- presence_resolution_approuvee
    /// (le vote de la resolution d'affectation), verification_date_lieu_signature (« Fait à …, le … »), presence_affectation_resultat (la phrase
    /// d'affectation, plus le seul titre du PV) et valeur_bilan_vs_pvag (les deux montants, au centime) ; RegleResultat passe au centime.
    /// dca-1.7.0 (lot 17) : les autres controles de lecture lus PAR LE CODE (LecturesParLeCode.cs) -- verification_signataire_kbis,
    /// verification_qualite_signataire, verification_identite_signataire (le nom ecrit mot a mot, compare aux dirigeants inscrits),
    /// mention_associe_unique, capital_social_bilan_vs_kbis (chaque montant de la ligne du capital, au centime) et taille_entreprise (les
    /// montants du total du bilan et du chiffre d'affaires sous les seuils) ; RegleCapital passe au centime. dca-1.8.0 (lot 18) : la synthese
    /// ne rend « Pret a valider » que si chaque controle est Conforme ou Sans objet avec sa raison (Synthetiser, LaissePasser) -- une analyse
    /// sans controle, un Sans objet sans raison ou un verdict inconnu sont « A revoir » ; et les deux defauts que la garde « zero defaut
    /// laisse passer » a releves sur RIG_DEV (flux 67473 et 71466) sont fermes dans ReglesDca.cs : coherence_niveau_confidentialite lit le
    /// type de la declaration jointe (NiveauDesPieces), presence_declaration_confidentialite n'est plus « sans objet » quand une declaration
    /// est jointe a un depot public ou que les pieces ne sont pas lues (RegleDeclaration). dca-1.9.0 (lot 19) : un Conforme ne laisse passer
    /// que s'il porte sa preuve complete (LaissePasser, Prouve) ; et une lecture par le code ne tranche plus sur une page dont du texte est
    /// recouvert par une annotation (LecturePdf.Recouvrements, PagePiece.Recouvert ; LecturesParLeCode.Garder) -- flux 88973 : proces-verbal
    /// corrige dans un lecteur PDF, « 2024 » sous un cache blanc et « 2025 » ecrit dessus ; le moteur lisait « 2024 ». dca-2.0.0 (lot 20,
    /// relecture finale, objection 2) : la meme garde vaut pour TOUT verdict tranche qui cite une page (<see cref="GarderRecouvert"/>, sur
    /// chaque resultat : regles de l'etage 1, lectures par le code, lecture IA, signature) et pour les regles de ReglesDca qui concluent sur
    /// le texte d'une page sans la citer (date de cloture imprimee, forme juridique, categorie, article L.232-25, compte de resultat publie,
    /// type de la declaration : ReglesDca.Recouverte) -- un texte recouvert = « Je ne sais pas », avec la raison.</summary>
    // fix-ok: synthese « Pret a valider » sur une liste vide, un Sans objet sans raison ou un verdict inconnu -- rouge mesure par
    // AnalyseDcaFiabiliteCheck (TestsSynthese, 3 ECHEC avant correctif) ; laisses passer 67473 / 71466 mesures par --mesure le 19/12/2026.
    // Conforme sans preuve laisse passer : 8 ECHEC de TestsSynthese/TestsZeroLaissePasser avant correctif (lot 19, 19/12/2026).
    // Texte recouvert accepte comme preuve par la regle de date du bilan (ReglesDca.RegleDatePiece) : relecture finale, objection 2 (lot 20).
    public const string Version = "dca-2.0.0";

    public const string PiecesNonBranchees = "lecture des pièces non branchée";
    public const string IaNonBranchee = "lecture IA non branchée";

    private readonly IReadOnlyList<ControleIa> _controlesIa = controlesIa ?? [];
    private DateTime Maintenant() => horloge?.Invoke() ?? DateTime.Now;

    /// <summary>L'analyse du flux <paramref name="idFlux"/>, lu dans la base du greffe. Flux absent de edi.ComptesRecus ou base en erreur :
    /// une analyse Impossible avec la raison, jamais une exception.</summary>
    public async Task<Analyse> AnalyserAsync(SqlConnection baseGreffe, int idFlux, CancellationToken ct)
    {
        DossierDca? dossier;
        try { dossier = await DossierDca.LireAsync(baseGreffe, idFlux, ct); }
        catch (SqlException ex)
        {
            JournalAnalyse.Journal?.LogError(ex, "Analyse DCA, flux {Flux} : lecture de la base en erreur", idFlux);
            return Impossible(idFlux, $"lecture de la base en erreur : {ex.Message}");
        }
        return dossier is null ? Impossible(idFlux, $"flux introuvable : aucune ligne edi.ComptesRecus ne porte l'identifiant {idFlux}")
                               : await AnalyserAsync(dossier, ct);
    }

    /// <summary>L'analyse d'un dossier deja assemble (base, ou dossier d'essai du banc).</summary>
    public async Task<Analyse> AnalyserAsync(DossierDca dossier, CancellationToken ct)
    {
        var idFlux = dossier.Flux.IdFlux;

        // 1. Les pieces.
        PiecesDuFlux? lues = null;
        var raisonPieces = PiecesNonBranchees;
        if (pieces is not null)
        {
            try { lues = await pieces.LireAsync(idFlux, ct); }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                JournalAnalyse.Journal?.LogError(ex, "Analyse DCA, flux {Flux} : lecture des pièces en échec", idFlux);
                return Impossible(idFlux, $"lecture des pièces en échec : {ex.Message}");
            }
            if (lues.Introuvables is not null) raisonPieces = $"pièces introuvables ({lues.Emplacement}) : {lues.Introuvables}";
            else if (lues.Pieces.Count == 0) { raisonPieces = $"pièces introuvables ({lues.Emplacement}) : dossier vide"; lues = lues with { Introuvables = "dossier vide" }; }
        }
        var piecesLues = lues is { Introuvables: null } ? lues : null;

        // 2. Etage 1.
        var resultats = new List<ResultatControle>(ReglesDca.Etage1(dossier, lues, raisonPieces));

        // 3. Etage 2.
        foreach (var c in _controlesIa) resultats.Add(await ControlerAsync(c, dossier, piecesLues, raisonPieces, ct));
        var valeurs = new Dictionary<string, ValeurLue>(StringComparer.Ordinal);
        var manquantes = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var l in ReglesDca.LecturesValeurs)
        {
            var (reponse, piece, raison) = await DemanderAsync(l.Question, l.Piece, piecesLues, raisonPieces, ct);
            if (reponse is { Sait: true } && piece is not null && (reponse.Valeur ?? reponse.Reponse) is { } v)
                valeurs[l.Id] = new ValeurLue(l.Id, v, Source.DePiece(piece, reponse.Page!.Value, reponse.Citation!));
            else manquantes[l.Id] = raison ?? "valeur non lue";
        }
        resultats.AddRange(ReglesDca.SurValeurs(dossier, valeurs, manquantes).Select(r => ParLeCode(r, dossier, piecesLues)));
        // Aucun verdict tranche sur une page dont le texte est recouvert par une annotation (lot 20) : la garde passe sur CHAQUE resultat.
        for (var i = 0; i < resultats.Count; i++) resultats[i] = GarderRecouvert(resultats[i], piecesLues);

        // Pieces introuvables : impossible, mais les controles de la base restent visibles.
        if (lues?.Introuvables is not null)
            return new Analyse(idFlux, Version, EtatAnalyse.Impossible, raisonPieces, resultats, null, null, Maintenant());

        var synthese = Synthetiser(resultats);
        return new Analyse(idFlux, Version, EtatAnalyse.Finie, null, resultats, synthese,
                           synthese == Synthese.AReclamer ? TexteReclamation(dossier, resultats) : null, Maintenant());
    }

    private Analyse Impossible(int idFlux, string raison) => new(idFlux, Version, EtatAnalyse.Impossible, raison, [], null, null, Maintenant());

    /// <summary>
    /// LE TEXTE RECOUVERT N'EST JAMAIS UNE PREUVE (lot 20 ; relecture finale du plan, objection 2) : un verdict TRANCHE -- Conforme, Non
    /// conforme ou Sans objet -- dont la preuve cite une page (valeur trouvee ou attendue : piece + page) dont du texte est recouvert par une
    /// annotation (PagePiece.Recouvert, LecturePdf.Recouvrements : la couche texte lue garde l'ancien texte, la page montre la correction --
    /// flux 88973 de RIG_DEV) devient « Je ne sais pas », avec la raison et la preuve lue, sans motif de reclamation. Le lot 19 ne gardait que
    /// les lectures du proces-verbal (LecturesParLeCode.Garder) : la date imprimee du bilan (ReglesDca.RegleDatePiece) et les presences
    /// tranchaient encore sur une telle page. Jamais l'inverse : la garde ne rend rien Conforme. Pieces non lues : rien a garder.
    /// </summary>
    // fix-ok: texte recouvert par une annotation accepte comme preuve hors des lectures du proces-verbal (relecture finale, objection 2) --
    // 21 ECHEC de tests/AnalyseDcaCheck (TexteRecouvertAsync) avec cette garde retiree, 0 avec elle (19/12/2026).
    internal static ResultatControle GarderRecouvert(ResultatControle r, PiecesDuFlux? lues)
    {
        if (lues is null || r.Verdict is not (Verdict.Conforme or Verdict.NonConforme or Verdict.SansObjet) || r.Preuve is not { } preuve) return r;
        foreach (var s in new[] { preuve.DeTrouve, preuve.DAttendu })
            if (s is { Piece: { Length: > 0 } fichier, Page: { } numero }
                && lues.Pieces.FirstOrDefault(x => x.Fichier == fichier || Path.GetFileName(x.Fichier) == Path.GetFileName(fichier)) is { } piece
                && piece.Pages.FirstOrDefault(p => p.Numero == numero) is { Recouvert: { } recouvert })
                return r with
                {
                    Verdict = Verdict.JeNeSaisPas, MotifReclamation = null,
                    Raison = $"{ReglesDca.TexteRecouvert(piece, numero, recouvert)} ; lu : {r.Raison}",
                };
        return r;
    }

    /// <summary>La synthese : voir l'en-tete (point 4). « Pret a valider » est la seule issue qui laisse passer le depot : elle n'est rendue que
    /// si l'analyse a des controles et que CHACUN laisse passer (<see cref="LaissePasser"/>) ; tout le reste -- un « Je ne sais pas », un Non
    /// conforme sans motif, un Conforme sans preuve complete (lot 19), un « Sans objet » sans raison, un verdict inconnu, aucun controle -- est
    /// « A revoir » (lot 18 : zero defaut laisse passer ; avant, seuls Non conforme et « Je ne sais pas » l'empechaient).</summary>
    public static Synthese Synthetiser(IReadOnlyList<ResultatControle> resultats)
    {
        if (resultats.Any(r => r.Verdict == Verdict.NonConforme && !string.IsNullOrWhiteSpace(r.MotifReclamation))) return Synthese.AReclamer;
        return resultats.Count > 0 && resultats.All(LaissePasser) ? Synthese.PretAValider : Synthese.AReviser;
    }

    /// <summary>Un controle qui laisse passer le depot : Conforme AVEC SA PREUVE (<see cref="Prouve"/>), ou Sans objet JUSTIFIE (sa raison dit
    /// pourquoi il ne s'applique pas). Un Conforme sans preuve, ou a la preuve incomplete, ne laisse pas passer : « A revoir » (lot 19).</summary>
    public static bool LaissePasser(ResultatControle r)
        => (r.Verdict == Verdict.Conforme && Prouve(r.Preuve)) || (r.Verdict == Verdict.SansObjet && !string.IsNullOrWhiteSpace(r.Raison));

    /// <summary>Une preuve qui prouve : la valeur trouvee et sa source, la valeur attendue et sa source -- chaque source complete, un champ de
    /// la base, ou une piece avec sa page et la phrase citee (<see cref="Source.Complete"/>). C'est le contrat de tout verdict tranche
    /// (Modele.cs, ResultatControle ; tests/AnalyseDcaCheck l'exige de chaque Conforme et Non conforme des dossiers d'essai).</summary>
    public static bool Prouve(Preuve? p)
        => p is not null && !string.IsNullOrWhiteSpace(p.Trouve) && !string.IsNullOrWhiteSpace(p.Attendu)
           && p.DeTrouve is { Complete: true } && p.DAttendu is { Complete: true };

    /// <summary>Le texte de reclamation propose : un motif par controle Non conforme qui en porte un, avec sa piece et sa page.</summary>
    public static string TexteReclamation(DossierDca dossier, IReadOnlyList<ResultatControle> resultats)
    {
        var nom = dossier.Dossier?.Denomination is { Length: > 0 } n ? n : dossier.Inpi.Denomination is { Length: > 0 } i ? i : dossier.Flux.RaisonSociale;
        var siren = dossier.Dossier?.Siren is { Length: > 0 } s ? s : dossier.Flux.Siren;
        var cloture = dossier.Cloture().Date?.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture) ?? "(date de clôture inconnue)";
        var t = new StringBuilder();
        t.AppendLine($"Objet : dépôt des comptes annuels de {nom} (SIREN {siren}), exercice clos le {cloture}");
        t.AppendLine();
        t.AppendLine("Madame, Monsieur,");
        t.AppendLine();
        t.AppendLine("Votre dépôt ne peut pas être validé en l'état, pour le(s) motif(s) suivant(s) :");
        foreach (var r in resultats.Where(r => r.Verdict == Verdict.NonConforme && !string.IsNullOrWhiteSpace(r.MotifReclamation)))
        {
            var ou = r.Preuve?.DeTrouve is { Piece: { Length: > 0 } piece, Page: { } page } ? $" (pièce « {piece} », page {page})" : "";
            t.AppendLine($"- {r.MotifReclamation}{ou}");
        }
        t.AppendLine();
        t.AppendLine("Nous vous remercions de bien vouloir nous adresser les éléments corrigés afin de régulariser ce dépôt.");
        return t.ToString();
    }

    /// <summary>Un controle de l'etage 2 : la question, puis le jugement du code sur la reponse.</summary>
    private async Task<ResultatControle> ControlerAsync(ControleIa c, DossierDca dossier, PiecesDuFlux? lues, string raisonPieces, CancellationToken ct)
    {
        ResultatControle R(Verdict v, Preuve? p, string raison) => new(c.Id, c.Libelle, c.Theme, v, p, raison, v == Verdict.NonConforme ? c.MotifReclamation : null, 2);
        // Le controle s'applique-t-il a ce depot ? La base le dit avant toute lecture (ControleIa.AvantLecture).
        try { if (c.AvantLecture?.Invoke(dossier) is { } s) return R(s.Verdict, s.Preuve, s.Raison); }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            JournalAnalyse.Journal?.LogError(ex, "Analyse DCA : erreur du contrôle {Controle}", c.Id);
            return R(Verdict.JeNeSaisPas, null, $"erreur du contrôle : {ex.GetType().Name} : {ex.Message}");
        }
        // La signature vue sur l'image de la page, sur le serveur (lot 15) : detecteur regle, c'est LUI seul qui tranche -- Conforme, ou
        // « Je ne sais pas » avec sa raison ; la lecture IA n'est pas interrogee (une mention de signature dans le texte ne prouve pas la signature).
        if (signature is not null && SignatureDca.Tranche(c.Id))
        {
            try
            {
                var d = await Task.Run(() => SignatureDca.Trancher(signature, c, dossier, lues, raisonPieces, ct), ct);
                return R(d.Conforme ? Verdict.Conforme : Verdict.JeNeSaisPas, d.Preuve, d.Raison);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                JournalAnalyse.Journal?.LogError(ex, "Analyse DCA : erreur de la détection de signature, contrôle {Controle}", c.Id);
                return R(Verdict.JeNeSaisPas, null, $"détection de signature en erreur : {ex.GetType().Name} : {ex.Message}");
            }
        }

        // La lecture PAR LE CODE (lot 16), avant la question : elle tranche (phrase citee retrouvee sur la page), ou dit pourquoi elle ne sait
        // pas -- la question fermee n'est posee qu'alors, et sa raison s'ajoute a celle du code.
        LecturesParLeCode.Lecture? parLeCode = null;
        if (lues is not null && LecturesParLeCode.Lit(c.Id))
        {
            parLeCode = LireParLeCode(c.Id, dossier, lues);
            if (parLeCode is { Tranche: true })
                return new ResultatControle(c.Id, c.Libelle, c.Theme, parLeCode.Verdict, parLeCode.Preuve, parLeCode.Raison,
                                            parLeCode.Verdict == Verdict.NonConforme ? c.MotifReclamation : null, 1);
        }

        var (reponse, piece, pourquoi) = await DemanderAsync(c.Question, c.Piece, lues, raisonPieces, ct);
        if (reponse is not { Sait: true } || piece is null)
            return R(Verdict.JeNeSaisPas, parLeCode?.Preuve, parLeCode is null ? pourquoi ?? "réponse incomplète" : $"{parLeCode.Raison} ; {pourquoi ?? "réponse incomplète"}");
        try
        {
            var j = c.Juger(reponse, dossier);
            var trouve = reponse.Valeur ?? reponse.Reponse!;
            return R(j.Verdict, new Preuve(trouve, Source.DePiece(piece, reponse.Page!.Value, reponse.Citation!), j.Attendu, j.DAttendu), j.Raison);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            JournalAnalyse.Journal?.LogError(ex, "Analyse DCA : erreur du contrôle {Controle}", c.Id);
            return R(Verdict.JeNeSaisPas, null, $"erreur du contrôle : {ex.GetType().Name} : {ex.Message}");
        }
    }

    /// <summary>La lecture par le code d'un controle (null : rien a lire, la base decide) ; une erreur imprevue rend « Je ne sais pas »,
    /// jamais une analyse perdue.</summary>
    private static LecturesParLeCode.Lecture? LireParLeCode(string id, DossierDca dossier, PiecesDuFlux lues)
    {
        try { return LecturesParLeCode.Trancher(id, dossier, lues); }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            JournalAnalyse.Journal?.LogError(ex, "Analyse DCA : erreur de la lecture par le code, contrôle {Controle}", id);
            return new LecturesParLeCode.Lecture(Verdict.JeNeSaisPas, null, $"{LecturesParLeCode.Prefixe}erreur : {ex.GetType().Name} : {ex.Message}");
        }
    }

    /// <summary>Une regle sur valeurs (ReglesDca.SurValeurs) que le code tranche lui-meme (lot 16 : valeur_bilan_vs_pvag, les DEUX montants lus
    /// par le code ; lot 17 : le capital et la taille) : son verdict remplace celui des valeurs de la lecture IA (etage 1, « règle ») ; s'il ne
    /// sait pas, le resultat des valeurs reste, et sa raison est precedee de celle du code ; rien a lire (null) : le resultat reste tel quel.</summary>
    private static ResultatControle ParLeCode(ResultatControle r, DossierDca dossier, PiecesDuFlux? lues)
    {
        if (lues is null || !LecturesParLeCode.TrancheSurValeurs(r.Id) || LireParLeCode(r.Id, dossier, lues) is not { } l) return r;
        if (l.Tranche) return r with { Verdict = l.Verdict, Preuve = l.Preuve, Raison = l.Raison, MotifReclamation = l.Verdict == Verdict.NonConforme ? l.Motif : null, Etage = 1 };
        return r.Verdict == Verdict.JeNeSaisPas ? r with { Raison = $"{l.Raison} ; {r.Raison}", Preuve = r.Preuve ?? l.Preuve } : r;
    }

    /// <summary>Pose <paramref name="question"/> sur la premiere piece ou le classement a reconnu <paramref name="nature"/>. Rend la reponse
    /// qui « sait », ou la raison du « je ne sais pas » : IA non branchee, pieces non lues, piece absente ou illisible, reponse incomplete,
    /// page hors de la piece, lecteur en echec.</summary>
    private async Task<(ReponseIa? Reponse, PieceFlux? Piece, string? Raison)> DemanderAsync(QuestionIa question, NaturePiece nature, PiecesDuFlux? lues,
                                                                                         string raisonPieces, CancellationToken ct)
    {
        if (ia is null) return (null, null, IaNonBranchee);
        if (lues is null) return (null, null, raisonPieces);
        // Une piece ou la nature est reconnue SUREMENT (titre lu sur une page) d'abord ; sinon celle que seul son nom annonce.
        var piece = lues.Pieces.FirstOrDefault(p => p.Reperages.Any(r => r.Nature == nature && r.Sur))
                    ?? lues.Pieces.FirstOrDefault(p => p.Reperages.Any(r => r.Nature == nature));
        if (piece is null)
        {
            var illisibles = lues.Pieces.SelectMany(p => p.PagesIllisibles()).ToList();
            return (null, null, illisibles.Count > 0 ? $"pièce illisible ({string.Join(" ; ", illisibles)})" : $"aucune pièce du flux n'est reconnue comme {nature}");
        }
        ReponseIa reponse;
        try { reponse = await ia.RepondreAsync(question, piece, ct); }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            JournalAnalyse.Journal?.LogError(ex, "Analyse DCA : lecture IA en échec");
            return (null, piece, $"lecture IA en échec : {ex.Message}");
        }
        if (!reponse.Sait) return (null, piece, reponse.Raison ?? "réponse sans page ou sans phrase citée");
        if (piece.Pages.FirstOrDefault(p => p.Numero == reponse.Page) is not { } page)
            return (null, piece, $"la réponse cite la page {reponse.Page}, absente de la pièce « {piece.Fichier} » ({piece.Pages.Count} page(s))");
        if (page.SansTexte) return (null, piece, $"la réponse cite la page {reponse.Page} de « {piece.Fichier} », qui n'a pas de texte");
        return (reponse, piece, null);
    }
}
