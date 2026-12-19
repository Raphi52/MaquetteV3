using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace RigV3.Serveur.Socle.AnalyseDepots;

/// <summary>
/// LES LECTURES DU PROCES-VERBAL PAR LE CODE (lot 16 du plan-d1e0a60a, dca-1.6.0) : expressions regulieres et comparaisons, AUCUNE IA, sur
/// le texte deja lu des pieces (couche texte, ou reconnaissance de texte locale : LecturePdf, OcrPages). Elles passent AVANT la question
/// fermee de la lecture IA (QuestionsDca), dont la porte reste fermee par defaut : rien n'est envoye.
///
/// LA REGLE DU COTE SUR, sans exception :
///   - « Conforme » seulement quand le code retrouve LA PHRASE (piece, page, citation recopiee de la page, verifiee par
///     <see cref="GardeCitation.SurLaPage"/>) ET, pour un montant, que les montants concordent AU CENTIME ;
///   - « Non conforme » seulement sur une contradiction claire, lue dans la couche texte (jamais sur une page lue par reconnaissance de
///     texte : un chiffre ou un mot mal lu), avec la citation : resolution rejetee, montant different, assemblee avant la cloture ;
///   - tout le reste -- formulation inconnue, page scannee douteuse, plusieurs montants candidats, ecart d'arrondi -- « Je ne sais pas » avec
///     la raison ; le moteur pose alors la question fermee si la lecture IA est branchee.
///
/// LES FORMULATIONS ont ete relevees sur les proces-verbaux des depots du banc de fiabilite (RIG_DEV, partage du greffe 9995, 2026-12-18) :
///   - affectation : « décide d'affecter le bénéfice / la perte / le résultat … au compte … », « … de la manière suivante », « en totalité
///     au compte autres réserves », « décident de l'affecter en totalité » ;
///   - vote : « Cette résolution est adoptée à l'unanimité », « Cette résolution, mise aux voix, est adoptée… », « Cette décision est adoptée
///     par l'associé unique » ; la decision de l'associe unique (« L'Associée Unique décide d'affecter… ») dans des « Décisions de l'associé
///     unique » ; un modele non rempli « adoptée - rejetée » ne tranche pas ;
///   - montant : souvent en lettres puis en chiffres entre parentheses (« VINGT-TROIS MILLE … (23.347,20 €) » -- les parentheses ne sont
///     PAS un signe moins ici), « s'élevant à -11 808 euros », « Perte de l'exercice : 11 808 euros », un « € » mal code en « ¬ » ;
///   - « Fait à Grenoble, le 30 juin 2026 » (9 proces-verbaux sur 126 seulement : la date est le plus souvent dans l'en-tete, « Assemblée
///     générale ordinaire du 26 juin 2026 », sans lieu de reunion -- « Je ne sais pas »).
///
/// LOT 17 (dca-1.7.0) -- les autres controles de lecture, memes regles du cote sur ; formulations relevees sur les 147 depots du banc dont
/// les pieces sont sur le partage (RIG_DEV, 2026-12-19) :
///   - le SIGNATAIRE du proces-verbal (verification_signataire_kbis) et de la declaration de confidentialite (verification_identite_signataire) :
///     un dirigeant inscrit dont le nom est ecrit MOT A MOT (sans accents ni casse : son nom de famille entier et au moins un de ses prenoms,
///     aucun autre mot, pas d'initiale ; une personne morale : sa denomination entiere) dans le bloc de signature du proces-verbal (« Certifié
///     conforme / Le Président / Monsieur Jérémy RENARD ») ou la ligne du signataire de la declaration (« Identité et qualité du représentant
///     légal signataire : M. AMIOT Nicolas, Gérant », « Représentée par Monsieur Hugo TRANCHAND, gérant ») ;
///   - la QUALITE du signataire (verification_qualite_signataire) : la fonction ecrite a cote de ce nom (« , gérant », « Le Président »,
///     « La Gérance ») est celle du registre ;
///   - la DECISION DE L'ASSOCIE UNIQUE (mention_associe_unique) : « l'associé unique » ou « l'actionnaire unique » ecrit dans le proces-verbal ;
///   - le CAPITAL du passif du bilan (capital_social_bilan_vs_kbis) : chaque montant de la ligne « Capital social ou individuel » est le
///     capital inscrit, au centime ;
///   - la TAILLE (taille_entreprise) : le total du bilan et le chiffre d'affaires, dont TOUS les montants des lignes lues (couche texte) sont
///     sous les seuils de la categorie demandee -- deux criteres sur trois, comme RIG v2.
/// Un nom absent du registre, une autre fonction ou un autre capital ne sont « Non conforme » que sur une contradiction nette de la couche
/// texte (voir chaque lecture) ; ce sont des alertes a revoir, sans motif de reclamation, comme les questions fermees (QuestionsDca).
/// </summary>
public static partial class LecturesParLeCode
{
    /// <summary>Le debut de la raison d'un « Je ne sais pas » de la lecture par le code, suivie de la raison de l'etape suivante.</summary>
    public const string Prefixe = "lecture par le code : ";

    /// <summary>Ce qu'une lecture par le code rend : un verdict (Conforme, Non conforme, ou Je ne sais pas), sa preuve et sa raison ;
    /// <see cref="Motif"/> : le motif de reclamation d'un Non conforme quand le controle n'en porte pas deja un (regle sur valeurs).</summary>
    public sealed record Lecture(Verdict Verdict, Preuve? Preuve, string Raison, string? Motif = null)
    {
        public bool Tranche => Verdict is Verdict.Conforme or Verdict.NonConforme;
    }

    /// <summary>Les controles de lecture du catalogue (QuestionsDca) que le code lit AVANT la question fermee.</summary>
    public static bool Lit(string idControle) => idControle is QuestionsDca.ResolutionApprouvee or QuestionsDca.DateLieuSignature
        or QuestionsDca.Signataire or QuestionsDca.QualiteSignataire or QuestionsDca.IdentiteSignataireDeclaration or QuestionsDca.AssocieUnique;

    /// <summary>Les regles sur valeurs (ReglesDca.SurValeurs) que le code tranche lui-meme : il lit les montants sur les pieces.</summary>
    public static bool TrancheSurValeurs(string idControle) => idControle is ReglesDca.ResultatBilanPv or ReglesDca.CapitalSocial or ReglesDca.Taille;

    /// <summary>La lecture par le code du controle <paramref name="idControle"/> (<see cref="Lit"/> ou <see cref="TrancheSurValeurs"/>).
    /// Ne leve pas pour un texte imprevu : il rend « Je ne sais pas ». Null : rien a lire, la base seule decide (aucun capital inscrit,
    /// capital variable, aucune confidentialite demandee) -- le resultat de la regle reste tel quel.</summary>
    public static Lecture? Trancher(string idControle, DossierDca d, PiecesDuFlux lues) => idControle switch
    {
        QuestionsDca.ResolutionApprouvee => ResolutionVotee(d, lues),
        QuestionsDca.DateLieuSignature => DateEtLieu(d, lues),
        QuestionsDca.Signataire => SignataireDuPv(d, lues),
        QuestionsDca.QualiteSignataire => QualiteDuSignataire(d, lues),
        QuestionsDca.IdentiteSignataireDeclaration => SignataireDeLaDeclaration(d, lues),
        QuestionsDca.AssocieUnique => MentionAssocieUnique(d, lues),
        ReglesDca.ResultatBilanPv => ResultatBilanPv(d, lues),
        ReglesDca.CapitalSocial => CapitalDuBilan(d, lues),
        ReglesDca.Taille => TailleSurLesChiffres(d, lues),
        _ => throw new ArgumentOutOfRangeException(nameof(idControle), idControle, "aucune lecture par le code pour ce contrôle"),
    };

    // --------------------------------------------------------------------------------------------------------------------------------
    // LE TEXTE D'UNE PAGE
    // --------------------------------------------------------------------------------------------------------------------------------

    /// <summary>
    /// Une page mise a plat : <see cref="Plat"/> = son texte, blancs ramenes a un espace (la phrase citee s'y retrouve aux blancs pres) ;
    /// <see cref="Norme"/> = sa forme comparable DE MEME LONGUEUR (sans accents, en minuscules, apostrophes ramenees a « ' », « ¬ » -- un
    /// « € » mal code -- ramene a « € ») : une position de l'une vaut dans l'autre.
    /// </summary>
    public sealed record TextePage(PieceFlux Piece, PagePiece Page, string Plat, string Norme)
    {
        /// <summary>Vrai si la page a ete lue par reconnaissance de texte (une image) : un chiffre ou un mot peut y etre mal lu.</summary>
        public bool Reconnue => Page.Reconnaissance is not null;

        public static TextePage De(PieceFlux piece, PagePiece page)
        {
            // Un mot coupe en fin de ligne (« décide d'affec- » / « ter le bénéfice ») est recolle, comme le fait GardeCitation.SurLaPage.
            var plat = Blancs().Replace(Cesure().Replace(page.Texte.Normalize(NormalizationForm.FormC), ""), " ").Trim();
            return new TextePage(piece, page, plat, Normer(plat));
        }

        /// <summary>La phrase autour de [<paramref name="debut"/>, <paramref name="fin"/>[ : jusqu'aux fins de phrase voisines, au plus
        /// <see cref="MargeAvant"/> caracteres avant (l'en-tete d'une page n'est pas la phrase) et <see cref="Marge"/> apres, coupee a un blanc.</summary>
        public string Citer(int debut, int fin)
        {
            var a = debut;
            while (a > 0 && debut - a < MargeAvant && !FinDePhrase(Plat, a - 1)) a--;
            if (a > 0 && !FinDePhrase(Plat, a - 1)) { var e = Plat.IndexOf(' ', a); a = e < 0 || e >= debut ? a : e + 1; }
            var b = fin;
            while (b < Plat.Length && b - fin < Marge && !FinDePhrase(Plat, b)) b++;
            if (b < Plat.Length && FinDePhrase(Plat, b)) b++;
            else if (b < Plat.Length) { var e = Plat.LastIndexOf(' ', b); b = e <= fin ? b : e; }
            return Plat[a..b].Trim();
        }

        /// <summary>La source de la phrase autour de [debut, fin[, avec la facon dont la page a ete lue.</summary>
        public Source Source(int debut, int fin) => AnalyseDepots.Source.DePiece(Piece, Page.Numero, Citer(debut, fin));

        private static bool FinDePhrase(string t, int i)
            => t[i] is '.' or ';' or '!' or '?' && (i + 1 >= t.Length || t[i + 1] == ' ') && (i == 0 || !char.IsAsciiDigit(t[i - 1]) || i + 2 >= t.Length || !char.IsAsciiDigit(t[i + 2]));
    }

    private const int Marge = 160, MargeAvant = 60;

    /// <summary>La forme comparable, caractere pour caractere (meme longueur) : sans accent, minuscule, apostrophes « ' », « ¬ » en « € ».</summary>
    internal static string Normer(string s)
    {
        var t = new StringBuilder(s.Length);
        foreach (var c in s)
        {
            if (c is '\u2019' or '\u2018' or '\u02bc' or '\u00b4' or '`' or '\u2032') { t.Append('\''); continue; }
            if (c == '\u00ac') { t.Append('€'); continue; }
            var d = c.ToString().Normalize(NormalizationForm.FormD);
            t.Append(char.ToLowerInvariant(d.Length > 0 && CharUnicodeInfo.GetUnicodeCategory(d[0]) != UnicodeCategory.NonSpacingMark ? d[0] : c));
        }
        return t.ToString();
    }

    [GeneratedRegex(@"\s+")]
    private static partial Regex Blancs();

    /// <summary>Un tiret de cesure entre deux lettres, en fin de ligne, et le retour a la ligne qui le suit.</summary>
    [GeneratedRegex(@"(?<=\p{L})[-\u00ad\u2010\u2011][ \t]*\r?\n\s*(?=\p{L})")]
    private static partial Regex Cesure();

    /// <summary>Les pages avec texte des pieces que le classement reconnait comme <paramref name="natures"/> (reperage sur ou douteux : le
    /// texte de la page, lui, ne ment pas), sans doublon de page identique (RIG v2 recopie les pieces dans « 1-Bilan Complet.pdf »).</summary>
    private static List<TextePage> Pages(PiecesDuFlux lues, params NaturePiece[] natures)
    {
        var vus = new HashSet<string>(StringComparer.Ordinal);
        var pages = new List<TextePage>();
        // Les pieces propres d'abord (le PV PJ_236), le recueil « Bilan Complet » ensuite : la citation designe la piece d'origine.
        foreach (var piece in lues.Pieces.Where(p => p.Illisible is null && p.Reperages.Any(r => natures.Contains(r.Nature)))
                                         .OrderBy(p => Path.GetFileName(p.Fichier).Contains("Bilan Complet", StringComparison.OrdinalIgnoreCase)))
        {
            // Une piece qui n'est que le proces-verbal se lit en entier (le vote suit souvent sur la page d'apres) ; dans un recueil
            // (« 1-Bilan Complet.pdf » : le PV est une page parmi les comptes), la page reconnue et les deux suivantes.
            var seule = piece.Reperages.All(r => natures.Contains(r.Nature));
            var reconnues = piece.Reperages.Where(r => natures.Contains(r.Nature)).Select(r => r.Page).ToList();
            foreach (var page in piece.Pages.Where(p => !p.SansTexte && (seule || reconnues.Any(r => p.Numero >= r && p.Numero <= r + 2))))
            {
                var t = TextePage.De(piece, page);
                if (vus.Add(t.Plat)) pages.Add(t);
            }
        }
        return pages;
    }

    /// <summary>La phrase verifiee : la citation est-elle sur la page (GardeCitation, aux blancs, accents et cesures pres) ?</summary>
    private static bool Verifiee(Source s, PieceFlux piece)
        => s.Phrase is { } phrase && piece.Pages.FirstOrDefault(p => p.Numero == s.Page) is { } page && GardeCitation.SurLaPage(phrase, page.Texte);

    /// <summary>Un verdict tranche ne sort que si chaque phrase citee est retrouvee sur sa page, et que cette page n'a pas de texte recouvert
    /// par une annotation (PagePiece.Recouvert, lot 19 : la couche texte lue n'est alors peut-etre pas ce que montre la page -- flux 88973,
    /// « Fait à …, le 30 septembre 2024 » sous un cache blanc et un texte libre « 30 septembre 2025 ») ; sinon « Je ne sais pas ».</summary>
    private static Lecture Garder(Lecture l, params (Source? Source, PieceFlux? Piece)[] citees)
    {
        if (!l.Tranche) return l;
        foreach (var (s, p) in citees)
            if (s is { Piece: not null } && (p is null || !Verifiee(s, p)))
                return new Lecture(Verdict.JeNeSaisPas, null, $"{Prefixe}la phrase citée n'est pas retrouvée sur la page {s.Page} de « {s.Piece} » : rien n'est conclu");
        foreach (var (s, p) in citees)
            if (s is { Piece: not null } && p?.Pages.FirstOrDefault(x => x.Numero == s.Page) is { Recouvert: { } recouvert })
                return new Lecture(Verdict.JeNeSaisPas, l.Preuve,
                    $"{Prefixe}sur la page {s.Page} de « {s.Piece} », du texte est recouvert par une annotation ({recouvert}) : ce qui est lu n'est peut-être pas ce que montre la page (pièce corrigée après coup ?), rien n'est conclu -- à vérifier sur la pièce ; lu : {l.Raison}");
        return l;
    }

    private static string Jour(DateTime d) => d.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture);

    // --------------------------------------------------------------------------------------------------------------------------------
    // L'AFFECTATION DU RESULTAT (presence_affectation_resultat)
    // --------------------------------------------------------------------------------------------------------------------------------

    /// <summary>
    /// Une phrase qui AFFECTE le resultat et dit OU il va : un verbe d'affectation (« décide d'affecter », « décident de l'affecter », « il est
    /// décidé d'affecter », « décide de porter la perte », « décide de procéder à l'affectation », « affecte le bénéfice » ; au passif : « le
    /// bénéfice … sera affecté », « ladite perte sera intégralement affectée », « le bénéfice … soit attribué », « une perte de …, reportée au
    /// compte ») et, dans les 300 caracteres qui suivent, sa destination (report a nouveau, reserve, dividende, « au compte », « en totalité »,
    /// « de la manière suivante », « comme suit »). C'est « l'affectation du résultat explicitement précisée » de RIG v2.
    /// </summary>
    [GeneratedRegex(@"\b(?:decide|decident|decidons|est\s+decide)\s+(?:d'|de\s+l'|de\s+)(?:affecter|imputer|reporter|repartir|porter|proceder\s+a\s+l'affectation)\b"
                    + @"|\b(?:affecte|affectent|impute|imputent)\s+(?:le|la|les|ce|cette)\s+(?:benefice|perte|resultat|deficit)s?\b"
                    + @"|\b(?:benefice|perte|resultat|deficit)s?\b(?!\s+de\s+(?:plus\s+de\s+)?la\s+moitie)(?:[^.;]|(?<=\d)\.(?=\d)){0,160}?\b(?:sera|seront|est|sont|soit|soient)\s+(?:integralement\s+|entierement\s+|en\s+totalite\s+)?(?:affecte|impute|reporte|porte|attribue)e?s?\b"
                    + @"|\b(?:benefice|perte|deficit)\b(?!\s+de\s+(?:plus\s+de\s+)?la\s+moitie)(?:[^.;]|(?<=\d)\.(?=\d)){0,80}?,\s*(?:affecte|impute|reporte)e?s?\s+(?:au|aux|en|a\s+la)\b")]
    private static partial Regex VerbeAffectation();

    [GeneratedRegex(@"report\s+a\s+nouveau|reserves?\b|dividendes?\b|au\s+compte\b|en\s+totalite|de\s+la\s+(?:maniere|facon)\s+suivante|comme\s+suit|apurement|au\s+debit\b|au\s+credit\b")]
    private static partial Regex Destination();

    /// <summary>Une phrase d'affectation trouvee : la page, la position du verbe et la fin de la destination.</summary>
    public sealed record PhraseAffectation(TextePage Texte, int Debut, int Fin);

    /// <summary>Les phrases d'affectation des pieces du proces-verbal (classement : AffectationResultat), page par page.</summary>
    public static List<PhraseAffectation> Affectations(PiecesDuFlux lues)
    {
        var trouvees = new List<PhraseAffectation>();
        foreach (var t in Pages(lues, NaturePiece.AffectationResultat))
            foreach (Match m in VerbeAffectation().Matches(t.Norme))
            {
                var fenetre = t.Norme.Substring(m.Index, Math.Min(300, t.Norme.Length - m.Index));
                if (Destination().Match(fenetre) is { Success: true } dest) trouvees.Add(new PhraseAffectation(t, m.Index, m.Index + dest.Index + dest.Length));
            }
        return trouvees;
    }

    /// <summary>
    /// La presence de l'affectation du resultat, lue par le code dans le proces-verbal que le classement a reconnu : la phrase d'affectation
    /// est trouvee -- Conforme, avec elle (piece, page, citation) ; aucune -- « Je ne sais pas » (formulation inconnue, page scannee mal lue),
    /// jamais Non conforme : l'absence d'une phrase n'est pas la preuve de l'absence de l'affectation. Un proces-verbal qui ne nomme que la
    /// cloture d'un AUTRE exercice (<see cref="AutreExercice"/>) rend « Je ne sais pas ».
    /// </summary>
    public static Lecture PresenceAffectation(DossierDca d, PiecesDuFlux lues, Source attendu)
    {
        var phrases = Affectations(lues);
        if (phrases.FirstOrDefault() is not { } p)
        {
            var pv = string.Join(", ", lues.Pieces.Where(x => x.Reperages.Any(r => r.Nature == NaturePiece.AffectationResultat)).Select(x => $"« {x.Fichier} »"));
            return new Lecture(Verdict.JeNeSaisPas, null,
                $"{Prefixe}le procès-verbal ({pv}) est reconnu, mais aucune phrase n'y affecte le résultat à une destination (« décide d'affecter … au compte … ») : formulation inconnue ou page mal lue");
        }
        var src = p.Texte.Source(p.Debut, p.Fin);
        return Garder(d, lues, p.Texte.Piece,
                      new Lecture(Verdict.Conforme, new Preuve("présente : l'affectation du résultat est décidée", src, "présente", attendu),
                                  $"l'affectation du résultat est lue dans « {p.Texte.Piece.Fichier} », page {p.Texte.Page.Numero}"),
                      (src, p.Texte.Piece));
    }

    /// <summary>
    /// Le proces-verbal ne nomme-t-il que la cloture d'un AUTRE exercice que celui du depot (« Procès-verbal des décisions de l'associé unique
    /// — Exercice clos le 30 septembre 2024 » depose avec les comptes clos le 30/09/2025 : flux 88973 de RIG_DEV) ? Les dates de cloture sont
    /// lues par ReglesDca.DatesDeCloture dans les pages de la piece ; null si l'une est celle du depot, ou s'il n'y en a aucune.
    /// </summary>
    public static string? AutreExercice(DossierDca d, PiecesDuFlux lues, PieceFlux piece)
    {
        if (d.Cloture().Date is not { } clo) return null;
        var dates = Pages(lues, NaturePiece.AffectationResultat).Where(t => t.Piece == piece).SelectMany(t => ReglesDca.DatesDeCloture(t.Page.Texte)).ToList();
        if (dates.Count == 0 || dates.Any(x => x.Date == clo.Date)) return null;
        return $"le procès-verbal ne nomme que l'exercice clos le {string.Join(", ", dates.Select(x => Jour(x.Date)).Distinct())} (« {dates[0].Phrase} »), pas celui du dépôt ({Jour(clo)}) : procès-verbal d'un autre exercice ?";
    }

    /// <summary><see cref="Garder"/>, puis : un Conforme sur un proces-verbal d'un autre exercice (<see cref="AutreExercice"/>) n'est pas sur.</summary>
    private static Lecture Garder(DossierDca d, PiecesDuFlux lues, PieceFlux pv, Lecture l, params (Source? Source, PieceFlux? Piece)[] citees)
    {
        var gardee = Garder(l, citees);
        return gardee.Verdict == Verdict.Conforme && AutreExercice(d, lues, pv) is { } autre
            ? new Lecture(Verdict.JeNeSaisPas, gardee.Preuve, $"{Prefixe}{gardee.Raison}, mais {autre}")
            : gardee;
    }

    // --------------------------------------------------------------------------------------------------------------------------------
    // LA RESOLUTION D'AFFECTATION VOTEE (presence_resolution_approuvee)
    // --------------------------------------------------------------------------------------------------------------------------------

    /// <summary>Le debut d'une resolution ou d'une decision : « DEUXIEME RESOLUTION », « 3ème décision », « Résolution n° 2 », « Résolution 2 - ».</summary>
    [GeneratedRegex(@"\b(?:premiere|deuxieme|seconde|troisieme|quatrieme|cinquieme|sixieme|septieme|huitieme|neuvieme|dixieme|\d+\s?(?:e|eme|er|ere))\s+(?:resolution|decision)\b|\b(?:resolution|decision)\s+(?:n\s?[°o]?\s?)?\d+\b")]
    private static partial Regex DebutResolution();

    /// <summary>Le vote acquis, dit en toutes lettres : « cette résolution est adoptée », « mise aux voix, … est adoptée », « adoptée à
    /// l'unanimité », « décident à l'unanimité », « cette décision est adoptée par l'associé unique ».</summary>
    [GeneratedRegex(@"\b(?:cette|la(?:dite)?)\s+(?:resolution|decision)\b[^.;]{0,80}?\b(?:est|a\s+ete|ont\s+ete|sont)\s+(?:adoptee|approuvee|votee)s?\b"
                    + @"|\bmise?\s+aux\s+voix\b[^.;]{0,60}?\b(?:adoptee|approuvee)\b|\badoptee?s?\s+a\s+l'unanimite\b|\b(?:decident|approuvent|adoptent)\s+a\s+l'unanimite\b")]
    private static partial Regex VoteAcquis();

    /// <summary>Le vote refuse : « cette résolution est rejetée », « … n'est pas adoptée », « rejette la proposition d'affectation ».</summary>
    [GeneratedRegex(@"\b(?:cette|la(?:dite)?)\s+(?:resolution|decision)\b[^.;]{0,80}?\b(?:est|a\s+ete)\s+(?:rejetee|repoussee|refusee)\b"
                    + @"|\bn'(?:est|a)\s+pas\s+(?:ete\s+)?(?:adoptee|approuvee)\b|\brejettent?\s+(?:la|cette)\s+(?:proposition|resolution)\b|-\s*rejetee\b")]
    private static partial Regex VoteRefuse();

    /// <summary>
    /// La decision prise par l'associe unique lui-meme, sans vote a constater : « L'Associée Unique décide d'affecter », « L'Associé Unique
    /// approuve la proposition de la Gérance et décide d'affecter », « L'Actionnaire unique constate que les comptes … font apparaître un
    /// bénéfice de …, qu'il décide d'affecter ».
    /// </summary>
    [GeneratedRegex(@"\bl'(?:associee?|actionnaire)\s+unique\b(?:\s*,(?:[^.;]|(?<=\d)\.(?=\d)){0,160}?,|\s+approuve\s+la\s+proposition\b[^.;]{0,80}?\s+et)?\s+decide\b"
                    + @"|\bl'(?:associee?|actionnaire)\s+unique\b(?:[^.;]|(?<=\d)\.(?=\d)){0,300}?\bqu'il\s+decide\b")]
    private static partial Regex DecisionAssocieUnique();

    /// <summary>Un texte qui n'est qu'une proposition ou un projet (« Proposition d'affectation … soumise à l'assemblée », « projet de résolutions »).</summary>
    [GeneratedRegex(@"\bprojets?\s+de\s+(?:resolutions?|decisions?)\b|\btexte\s+des\s+(?:projets?\s+de\s+)?resolutions?\s+(?:proposees|soumises)\b|\bproposition\s+d'affectation\b[^.;]{0,120}?\bsoumise\b|\bresolutions?\s+proposees?\b")]
    private static partial Regex SeulementProposee();

    /// <summary>Un document de decisions : « Décisions de l'associé unique », « Procès-verbal », « Deuxième décision ».</summary>
    [GeneratedRegex(@"\bdecisions?\b|\bproces[\s\-]*verba(?:l|ux)\b")]
    private static partial Regex DocumentDeDecisions();

    /// <summary>
    /// L'adoption dite par le TITRE du document : « Affectation du résultat proposée et votée », « Résolution d'affectation … et résolution
    /// adoptée par les associés le … », « Texte de la résolution d'affectation de résultat prise par l'assemblée générale … », « Décision
    /// d'affectation de résultat prise par l'associé unique … ».
    /// </summary>
    [GeneratedRegex(@"\b(?:affectation|resolution|decision)\b[^.;:]{0,120}?\b(?:votee|adoptee|prise\s+par\s+(?:l'assemblee|l'(?:associee?|actionnaire)\s+unique|les\s+associes))\b")]
    private static partial Regex TitreVote();

    /// <summary>
    /// La resolution d'affectation est-elle VOTEE (adoptee par l'assemblee, ou decidee par l'associe unique) ? Le bloc lu est celui de la
    /// resolution qui porte la phrase d'affectation (<see cref="Affectations"/>) : de son titre (« DEUXIEME RESOLUTION ») au titre suivant,
    /// sur la page suivante s'il le faut.
    ///   - Vote acquis ET refuse dans ce bloc (un modele « adoptée - rejetée » non rempli) : « Je ne sais pas ».
    ///   - Un vote acquis dans ce bloc (« Cette résolution est adoptée à l'unanimité ») : Conforme, la phrase du vote citee.
    ///   - Un vote refuse dans ce bloc, et aucun vote acquis, dans la couche texte : Non conforme, la phrase citee ; lu par reconnaissance de
    ///     texte : « Je ne sais pas ».
    ///   - Ni l'un ni l'autre, dans un texte qui n'est pas une proposition ni un projet : la decision de l'associe unique (« L'Associée Unique
    ///     décide d'affecter ») dans un document de decisions, ou le titre qui dit la resolution votee ou prise (<see cref="TitreVote"/>) :
    ///     Conforme, la phrase citee.
    ///   - Sinon (aucune mention du vote, simple proposition) : « Je ne sais pas ».
    /// Un proces-verbal d'un autre exercice (<see cref="AutreExercice"/>) n'est jamais Conforme.
    /// </summary>
    public static Lecture ResolutionVotee(DossierDca d, PiecesDuFlux lues)
    {
        var loi = Source.DeChamp("code de commerce, L.232-22 (SARL) et L.232-23 (SA) : sont déposés la résolution d'affectation votée et le rapport des commissaires aux comptes sur les comptes annuels");
        const string attendu = "résolution d'affectation votée";
        var phrases = Affectations(lues);
        if (phrases.Count == 0)
            return new Lecture(Verdict.JeNeSaisPas, null, $"{Prefixe}aucune phrase d'affectation du résultat lue dans le procès-verbal : le vote ne peut pas être rattaché à la résolution d'affectation");
        var pages = Pages(lues, NaturePiece.AffectationResultat);
        var doutes = new List<string>();
        foreach (var p in phrases)
        {
            var t = p.Texte;
            var zones = Bloc(pages, t, p.Debut);
            var acquis = zones.SelectMany(z => VoteAcquis().Matches(z.Texte.Norme[z.Debut..z.Fin]).Select(m => (z.Texte, Debut: z.Debut + m.Index, Fin: z.Debut + m.Index + m.Length))).ToList();
            var refus = zones.SelectMany(z => VoteRefuse().Matches(z.Texte.Norme[z.Debut..z.Fin]).Select(m => (z.Texte, Debut: z.Debut + m.Index, Fin: z.Debut + m.Index + m.Length))).ToList();
            if (acquis.Count > 0 && refus.Count > 0)
            {
                doutes.Add($"vote « adopté » ET « rejeté » pour la même résolution (« {refus[0].Texte.Citer(refus[0].Debut, refus[0].Fin)} », page {refus[0].Texte.Page.Numero} : modèle non rempli ?)");
                continue;
            }
            if (acquis.FirstOrDefault() is { Texte: not null } a)
            {
                var src = a.Texte.Source(a.Debut, a.Fin);
                return Garder(d, lues, t.Piece, new Lecture(Verdict.Conforme, new Preuve("résolution d'affectation adoptée", src, attendu, loi),
                                                            $"le vote de la résolution d'affectation est lu dans « {a.Texte.Piece.Fichier} », page {a.Texte.Page.Numero}"), (src, a.Texte.Piece));
            }
            if (refus.FirstOrDefault() is { Texte: not null } r)
            {
                if (r.Texte.Reconnue) { doutes.Add($"un rejet est lu par reconnaissance de texte (page {r.Texte.Page.Numero} de « {r.Texte.Piece.Fichier} ») : un mot mal lu se vérifie sur la pièce"); continue; }
                var src = r.Texte.Source(r.Debut, r.Fin);
                return Garder(new Lecture(Verdict.NonConforme, new Preuve("résolution d'affectation rejetée", src, attendu, loi),
                                          $"la résolution d'affectation du résultat est rejetée (« {r.Texte.Piece.Fichier} », page {r.Texte.Page.Numero})"), (src, r.Texte.Piece));
            }
            var document = string.Join(' ', pages.Where(x => x.Piece == t.Piece).Select(x => x.Norme));
            if (SeulementProposee().Match(document) is { Success: true } prop)
            {
                doutes.Add($"la phrase d'affectation est dans un texte de proposition ou de projet (« {prop.Value} ») et aucun vote ne la suit : son adoption n'est pas écrite");
                continue;
            }
            var avant = Math.Max(0, p.Debut - 400);
            if (DecisionAssocieUnique().Matches(t.Norme[avant..p.Fin]).LastOrDefault() is { } au && DocumentDeDecisions().IsMatch(document))
            {
                var src = t.Source(avant + au.Index, Math.Max(avant + au.Index + au.Length, Math.Min(p.Fin, avant + au.Index + 300)));
                return Garder(d, lues, t.Piece, new Lecture(Verdict.Conforme, new Preuve("affectation décidée par l'associé unique", src, attendu, loi),
                                                            $"l'associé unique décide l'affectation (« {t.Piece.Fichier} », page {t.Page.Numero})"), (src, t.Piece));
            }
            if (pages.Where(x => x.Piece == t.Piece).Select(x => (Texte: x, Titre: TitreVote().Match(x.Norme[..Math.Min(x.Norme.Length, 700)])))
                     .FirstOrDefault(x => x.Titre.Success) is { Texte: not null } titre)
            {
                var src = titre.Texte.Source(titre.Titre.Index, titre.Titre.Index + titre.Titre.Length);
                return Garder(d, lues, t.Piece, new Lecture(Verdict.Conforme, new Preuve("résolution d'affectation votée (titre du procès-verbal)", src, attendu, loi),
                                                            $"le titre du procès-verbal dit la résolution d'affectation votée (« {titre.Texte.Piece.Fichier} », page {titre.Texte.Page.Numero})"), (src, titre.Texte.Piece));
            }
        }
        return new Lecture(Verdict.JeNeSaisPas, null,
            $"{Prefixe}{(doutes.Count > 0 ? string.Join(" ; ", doutes.Distinct()) : "la phrase d'affectation est lue, mais ni un vote (« Cette résolution est adoptée… »), ni une décision de l'associé unique, ni un titre « résolution … votée » ne la suit : formulation inconnue")}");
    }

    /// <summary>Le bloc de la resolution qui porte la position <paramref name="position"/> de <paramref name="t"/> : de la phrase (40 caracteres
    /// avant) au titre de resolution suivant ; s'il n'y en a pas sur la page, la page suivante de la meme piece jusqu'a son premier titre.</summary>
    private static List<(TextePage Texte, int Debut, int Fin)> Bloc(List<TextePage> pages, TextePage t, int position)
    {
        var titres = DebutResolution().Matches(t.Norme).Select(m => m.Index).Where(i => i > position).ToList();
        var zones = new List<(TextePage, int, int)> { (t, Math.Max(0, position - 40), titres.Count > 0 ? titres[0] : t.Norme.Length) };
        if (titres.Count == 0 && pages.FirstOrDefault(x => x.Piece == t.Piece && x.Page.Numero == t.Page.Numero + 1) is { } suite)
            zones.Add((suite, 0, DebutResolution().Match(suite.Norme) is { Success: true } m ? m.Index : suite.Norme.Length));
        return zones;
    }

    // --------------------------------------------------------------------------------------------------------------------------------
    // LA DATE ET LE LIEU DU PROCES-VERBAL (verification_date_lieu_signature)
    // --------------------------------------------------------------------------------------------------------------------------------

    private const string DateEcrite = @"[0-3]?\d\s?[/.\-]\s?[01]?\d\s?[/.\-]\s?(?:19|20)\d{2}(?!\d)|(?:[0-3]?\d|1er)\s+(?:janvier|fevrier|mars|avril|mai|juin|juillet|aout|septembre|octobre|novembre|decembre)\s+(?:19|20)\d{2}(?!\d)";

    /// <summary>« Fait à Grenoble, le 30 juin 2026 », « Fait à Sinard le 31/01/2025 » : le lieu (des lettres) et la date.</summary>
    [GeneratedRegex(@"\bfait\s+a\s+(?<lieu>[a-z][a-z'\- ]{0,40}?[a-z])\s*,?\s+le\s+(?<date>" + DateEcrite + ")")]
    private static partial Regex FaitA();

    /// <summary>
    /// La date et le lieu du proces-verbal, lus par le code dans la formule « Fait à …, le … » des pieces du proces-verbal. Les memes bornes
    /// que la question fermee (QuestionsDca.DateEtLieu) : apres la cloture de l'exercice, au plus tard le jour ou le flux est recu.
    ///   - Chaque formule lue a un lieu et une date dans ces bornes : Conforme, la formule citee.
    ///   - Une seule formule (une seule date), lue dans la couche texte, AVANT la cloture ou APRES la reception du flux : Non conforme.
    ///   - Aucune formule « Fait à … le … » (la date est souvent dans l'en-tete, sans lieu), cloture inconnue, formules qui se contredisent,
    ///     date hors bornes lue par reconnaissance de texte : « Je ne sais pas ».
    /// </summary>
    public static Lecture DateEtLieu(DossierDca d, PiecesDuFlux lues)
    {
        var formules = (from t in Pages(lues, NaturePiece.AffectationResultat)
                        from Match m in FaitA().Matches(t.Norme)
                        let date = ReglesDca.LireDate(m.Groups["date"].Value)
                        where date is not null
                        select (Texte: t, Match: m, Date: date!.Value, Lieu: t.Plat.Substring(m.Groups["lieu"].Index, m.Groups["lieu"].Length))).ToList();
        if (formules.Count == 0)
            return new Lecture(Verdict.JeNeSaisPas, null, $"{Prefixe}aucune formule « Fait à …, le … » dans le procès-verbal : la date et le lieu ne sont pas lus (formulation inconnue)");
        var (cloture, srcCloture) = d.Cloture();
        if (cloture is not { } clo) return new Lecture(Verdict.JeNeSaisPas, null, $"{Prefixe}« Fait à {formules[0].Lieu}, le {Jour(formules[0].Date)} » : date de clôture inconnue, rien à comparer");
        var depot = d.Flux.DateCreation?.Date;
        var attendu = $"une date après la clôture du {Jour(clo)}{(depot is { } dp ? $" et au plus tard le {Jour(dp)} (flux reçu)" : "")}, lieu indiqué";
        string? HorsBornes(DateTime date) => date < clo.Date ? $"AVANT la clôture de l'exercice ({Jour(clo)})"
                                           : depot is { } dep && date > dep ? $"APRÈS la réception du flux ({Jour(dep)})" : null;
        var distinctes = formules.Select(f => f.Date).Distinct().ToList();
        var fausses = formules.Where(f => HorsBornes(f.Date) is not null).ToList();
        if (fausses.Count == 0)
        {
            var f = formules[0];
            var src = f.Texte.Source(f.Match.Index, f.Match.Index + f.Match.Length);
            var tard = f.Date > clo.AddMonths(6) ? " -- plus de six mois après la clôture (C. com. L.223-26, L.225-100 : prorogation par le tribunal ?)" : "";
            return Garder(d, lues, f.Texte.Piece, new Lecture(Verdict.Conforme, new Preuve($"fait à {f.Lieu}, le {Jour(f.Date)}", src, attendu, srcCloture),
                                      $"procès-verbal fait à {f.Lieu}, le {Jour(f.Date)}, après la clôture du {Jour(clo)}{tard}"), (src, f.Texte.Piece));
        }
        var faux = fausses[0];
        var raison = $"« Fait à {faux.Lieu}, le {Jour(faux.Date)} » : {HorsBornes(faux.Date)}";
        if (distinctes.Count > 1)
            return new Lecture(Verdict.JeNeSaisPas, null, $"{Prefixe}plusieurs dates de procès-verbal lues ({string.Join(", ", distinctes.Select(Jour))}) : {raison}");
        if (faux.Texte.Reconnue)
            return new Lecture(Verdict.JeNeSaisPas, null, $"{Prefixe}{raison}, lu par reconnaissance de texte d'une page scannée : un chiffre mal lu se vérifie sur la pièce");
        var srcFaux = faux.Texte.Source(faux.Match.Index, faux.Match.Index + faux.Match.Length);
        return Garder(new Lecture(Verdict.NonConforme, new Preuve($"fait à {faux.Lieu}, le {Jour(faux.Date)}", srcFaux, attendu, srcCloture), $"procès-verbal {raison}"),
                      (srcFaux, faux.Texte.Piece));
    }

    // --------------------------------------------------------------------------------------------------------------------------------
    // LE RESULTAT AFFECTE CONTRE LE RESULTAT DU BILAN (valeur_bilan_vs_pvag)
    // --------------------------------------------------------------------------------------------------------------------------------

    /// <summary>Un montant en euros : signe facultatif (« - », « moins »), chiffres groupes par milliers (espace ou point), deux decimales au
    /// plus, puis la devise (« € », « euros », « EUR »). Sans devise, ce n'est pas un montant lu par le code.</summary>
    private const string MontantEuros = @"(?<signe>-\s?|moins\s+)?(?<!\d[ .]?)(?<n>\d{1,3}(?:[ .]\d{3})+(?:,\d{1,2})?|\d+(?:,\d{1,2})?)\s?(?:€|euros?\b|eur\b)";

    /// <summary>
    /// Le resultat de l'exercice ecrit dans le proces-verbal : « le bénéfice de l'exercice clos le 30 septembre 2025 s'élevant à 290,40 euros »,
    /// « la perte de l'exercice : 11 808 euros », « les résultats de l'exercice, soit un bénéfice s'élevant à la somme de SOIXANTE … (74 028,90 €) ».
    /// Pas le SOLDE ou le RELIQUAT d'un resultat (« pour le solde de résultat net, soit 14 089,25 euros »), ni le resultat d'un exercice
    /// anterieur ou un benefice distribuable.
    /// </summary>
    [GeneratedRegex(@"(?<!(?:solde|reliquat|reste|surplus|partie|fraction|totalite|hauteur|prelevee?)\s+(?:d[eu]s?\s+)?(?:l')?)"
                    + @"\b(?<mot>benefices?|pertes?|resultats?|deficits?)"
                    + @"(?<qual>(?:\s+(?:net(?:te)?s?|comptables?|deficitaires?|beneficiaires?)){0,3})"
                    + @"(?:\s+(?:de\s+l'|du\s+|de\s+cet\s+)(?:(?:premier|deuxieme|second|troisieme|quatrieme|cinquieme|\d+e(?:me)?)\s+)?exercice(?:\s+social)?"
                    + @"(?:\s+(?:clos|clot\w*|arrete\w*|termine)\s*(?:le|au)?\s*(?:" + DateEcrite + @")|\s+(?:19|20)\d{2}(?:[/\-](?:19|20)?\d{2})?)?)?"
                    + @"(?<lien>(?:\s*,?\s*(?:s'elevant\s+a|qui\s+s'eleve\s+a|ressortant\s+a|qui\s+ressort\s+a|s'etablissant\s+a|se\s+montant\s+a|egale?\s+a|soit|de|d'un\s+montant(?:\s+total)?\s+de|d'une\s+somme\s+de|la\s+somme\s+de|un\s+montant\s+de|:|=|un\s+(?:benefice|deficit|resultat)(?:\s+net)?|une\s+perte(?:\s+nette)?|net(?:te)?|comptable|deficitaire|beneficiaire))*)"
                    + @"\s*(?:" + EnLettres + @"\(\s*)?" + MontantEuros)]
    private static partial Regex ResultatDuPv();

    /// <summary>Un montant ecrit en toutes lettres avant ses chiffres entre parentheses (« VINGT-TROIS MILLE … EUROS ET VINGT CENTIMES (») :
    /// des mots de nombre seulement -- une phrase quelconque (« en totalité au compte autres réserves (») n'en est pas un.</summary>
    private const string EnLettres = @"(?:(?:moins|zero|une?|deux|trois|quatre|cinq|six|sept|huit|neuf|dix|onze|douze|treize|quatorze|quinze|seize|vingts?|trente|quarante|cinquante|soixante|cents?|mille|millions?|milliards?|et|euros?|€uros?|centimes?|€)[\s\-,']*){1,40}";

    /// <summary>Un montant lu par le code : la valeur signee (perte, deficit ou « moins » : negative ; sinon positive -- « le résultat de
    /// 12 345 € » face a un bilan de -12 345 rend « signes contraires », jamais Conforme), sa page et la position de la phrase.</summary>
    public sealed record MontantLu(decimal Valeur, TextePage Texte, int Debut, int Fin);

    /// <summary>Les resultats de l'exercice ecrits dans le proces-verbal (<see cref="ResultatDuPv"/>), page par page.</summary>
    public static List<MontantLu> ResultatsDuPv(PiecesDuFlux lues)
    {
        var lus = new List<MontantLu>();
        foreach (var t in Pages(lues, NaturePiece.AffectationResultat))
            foreach (Match m in ResultatDuPv().Matches(t.Norme))
            {
                if (ReglesDca.LireMontant(m.Groups["n"].Value.Replace(" ", "")) is not { } brut) continue;
                var mot = m.Groups["mot"].Value;
                var mots = m.Groups["qual"].Value + " " + m.Groups["lien"].Value;
                var negatif = mot.StartsWith("pert", StringComparison.Ordinal) || mot.StartsWith("defic", StringComparison.Ordinal) || SigneNegatif().IsMatch(mots);
                var positif = mot.StartsWith("benef", StringComparison.Ordinal) || SignePositif().IsMatch(mots);
                var moins = m.Groups["signe"].Length > 0;
                // « perte … un bénéfice », « bénéfice de -500 € » : la phrase se contredit, elle ne compte pas.
                if (negatif && positif || positif && moins) continue;
                lus.Add(new MontantLu(negatif || moins ? -Math.Abs(brut) : Math.Abs(brut), t, m.Index, m.Index + m.Length));
            }
        return lus;
    }

    [GeneratedRegex(@"\b(?:perte|deficit\w*)\b")]
    private static partial Regex SigneNegatif();

    [GeneratedRegex(@"\b(?:benefice|beneficiaire)\b")]
    private static partial Regex SignePositif();

    /// <summary>
    /// La ligne du resultat de l'exercice sur le bilan (passif : « Résultat de l'exercice (bénéfice ou perte) », code DI ou 136) ou le compte
    /// de resultat (« BENEFICE OU PERTE », code HN ou 310) ; les nombres suivent l'intitule sur LA MEME LIGNE, colonne de l'exercice d'abord.
    /// Pas l'exercice precedent, ni un resultat « à affecter » ou en instance.
    /// </summary>
    [GeneratedRegex(@"(?:resultat\s*de\s*l'?\s*exercice(?:\s*[\(\{]\s*benefice\s+ou\s+perte\s*[\)\}])?|benefice\s+ou\s+perte(?:\s*\(\s*total\s+des\s+produits\s*-\s*total\s+des\s+charges\s*\))?)"
                    + @"(?!\s*(?:precedent|anterieur|a\s+affecter|en\s+instance|n\s*-\s*1))\s*(?:(?:di|hn)\s+)?:?\s*(?<reste>[-(]?\s?\d.*)$")]
    private static partial Regex LigneResultat();

    /// <summary>Le code de ligne du tableau 2033-A (136) ou 2033-B (310) imprime avant les montants : « Résultat de l'exercice 136 -270 017 ».</summary>
    [GeneratedRegex(@"^(?:136|310)\s+(?=[-(]?\s?\d)")]
    private static partial Regex CodeDeLigne();

    /// <summary>Un nombre d'une ligne de bilan : signe (« - », « ( », ou « - » final d'une liasse), groupes de milliers separes d'un espace ou
    /// d'un point, decimales ; ou une suite de chiffres sans groupes.</summary>
    [GeneratedRegex(@"(?<neg>\(\s?|-\s?)?(?<n>\d{1,3}(?:[ .]\d{3})+(?:,\d{1,2})?(?!\d)|\d+(?:,\d{1,2})?)(?<fin>\)|-(?!\s?\d))?")]
    private static partial Regex NombreDeLigne();

    /// <summary>Un nombre lu sur une ligne : sa valeur signee, son texte, et s'il est fait de groupes de milliers separes d'espaces.</summary>
    public sealed record NombreLu(decimal Valeur, string Brut, bool Groupes);

    /// <summary>Une ligne du resultat de l'exercice lue : la page, la ligne telle quelle (la phrase citee), ce qui suit l'intitule, et ses
    /// nombres, lus apres le code de ligne 136 / 310 s'il y en a un (<see cref="CodeDeLigne"/>).</summary>
    public sealed record LigneLue(TextePage Texte, string Ligne, string Reste, List<List<NombreLu>> Lectures)
    {
        public Source Source => AnalyseDepots.Source.DePiece(Texte.Piece, Texte.Page.Numero, Ligne);
        /// <summary>Les nombres de la lecture la plus simple (telle quelle).</summary>
        public List<NombreLu> Nombres => Lectures[0];
    }

    private static List<NombreLu> Nombres(string texte)
        => [.. NombreDeLigne().Matches(Normer(texte))
                .Select(x => (Match: x, Valeur: ReglesDca.LireMontant(x.Groups["n"].Value.Replace(" ", ""))))
                .Where(x => x.Valeur is not null)
                .Select(x => new NombreLu(x.Match.Groups["neg"].Success || x.Match.Groups["fin"].Value == "-" ? -x.Valeur!.Value : x.Valeur!.Value,
                                          x.Match.Groups["n"].Value, x.Match.Groups["n"].Value.Contains(' ')))];

    /// <summary>Les lignes du resultat de l'exercice des pages de bilan (passif, simplifie) et de compte de resultat, sans doublon.</summary>
    public static List<LigneLue> LignesDuBilan(PiecesDuFlux lues)
    {
        var lignes = new List<LigneLue>();
        var vues = new HashSet<string>(StringComparer.Ordinal);
        foreach (var piece in lues.Pieces.Where(p => p.Illisible is null)
                                         .OrderBy(p => Path.GetFileName(p.Fichier).Contains("Bilan Complet", StringComparison.OrdinalIgnoreCase)))
        {
            var pages = piece.Reperages.Where(r => r.Nature is NaturePiece.BilanPassif or NaturePiece.BilanSimplifie or NaturePiece.CompteResultat or NaturePiece.CompteResultatSimplifie)
                                       .Select(r => r.Page).ToHashSet();
            foreach (var page in piece.Pages.Where(p => !p.SansTexte && pages.Contains(p.Numero)))
            {
                var t = TextePage.De(piece, page);
                foreach (var brute in page.Texte.Normalize(NormalizationForm.FormC).Split('\n'))
                {
                    var ligne = Blancs().Replace(brute, " ").Trim();
                    if (ligne.Length == 0 || LigneResultat().Match(Normer(ligne)) is not { Success: true } m || !vues.Add(ligne)) continue;
                    var reste = ligne[m.Groups["reste"].Index..];
                    // Le code de ligne (136, 310) n'est pas un montant : les nombres se lisent apres lui.
                    var lectures = new List<List<NombreLu>> { CodeDeLigne().Match(reste) is { Success: true } code ? Nombres(reste[code.Length..]) : Nombres(reste) };
                    if (lectures[0].Count > 0) lignes.Add(new LigneLue(t, ligne, reste, lectures));
                }
            }
        }
        return lignes;
    }

    /// <summary>
    /// Les lectures possibles du PREMIER nombre d'une ligne (la colonne de l'exercice). Le texte d'un PDF colle les colonnes : « -11 808 332 »
    /// est « -11 808 » (exercice) puis « 332 » (exercice precedent), ou « -11 808 332 ». Chaque decoupe ou le reste forme UN nombre de taille
    /// voisine (au plus un groupe de milliers d'ecart) est une lecture : « 531 » n'est pas une lecture de « 531 423 491 785 », « 531 423 » oui.
    /// Un premier nombre suivi d'un autre (« 10 312 3 536 ») ou ecrit avec ses decimales n'est pas decoupe : la colonne precedente est deja la.
    /// </summary>
    public static List<decimal> PremiersNombres(LigneLue l)
    {
        var lectures = new List<decimal>();
        foreach (var nombres in l.Lectures.Where(x => x.Count > 0))
        {
            var (valeur, brut, groupes) = nombres[0];
            lectures.Add(valeur);
            if (nombres.Count > 1 || !groupes || brut.Contains(',')) continue;
            var morceaux = Regex.Matches(brut, @"\d+").Select(m => m.Value).ToList();
            for (var k = 1; k < morceaux.Count; k++)
                // Le reste (exercice precedent) a la taille de la tete, a un groupe pres ; une tete d'un seul groupe ne vaut que devant un seul groupe.
                if ((k >= 2 ? Math.Abs(k - (morceaux.Count - k)) <= 1 : morceaux.Count == 2) && !morceaux[k].StartsWith('0'))
                {
                    var tete = decimal.Parse(string.Concat(morceaux.Take(k)), CultureInfo.InvariantCulture);
                    lectures.Add(valeur < 0 ? -tete : tete);
                }
        }
        return [.. lectures.Distinct()];
    }

    /// <summary>Les nombres de la ligne qui suivent le premier, dans chaque lecture : la colonne de l'exercice precedent (et ses variantes).</summary>
    private static HashSet<decimal> Suivants(LigneLue l)
    {
        var suivants = l.Lectures.SelectMany(x => x.Skip(1)).Select(n => n.Valeur).ToHashSet();
        // La queue d'un premier nombre colle (« -11 808 332 » : 332) est aussi une colonne precedente possible.
        foreach (var nombres in l.Lectures.Where(x => x.Count == 1 && x[0].Groupes && !x[0].Brut.Contains(',')))
        {
            var morceaux = Regex.Matches(nombres[0].Brut, @"\d+").Select(m => m.Value).ToList();
            for (var k = 1; k < morceaux.Count; k++)
                if (decimal.TryParse(string.Concat(morceaux.Skip(k)), NumberStyles.None, CultureInfo.InvariantCulture, out var queue))
                    suivants.UnionWith([queue, -queue]);
        }
        return suivants;
    }

    /// <summary>
    /// Le resultat que le proces-verbal affecte contre celui du bilan, LUS PAR LE CODE tous les deux.
    ///   - Le proces-verbal : un seul montant de resultat (<see cref="ResultatsDuPv"/>) ; plusieurs montants differents -- « Je ne sais pas ».
    ///   - Le bilan : une ligne du resultat de l'exercice dont le premier nombre (une de ses lectures, <see cref="PremiersNombres"/>) vaut ce
    ///     montant AU CENTIME, signe compris -- Conforme, les deux phrases citees ; une autre ligne qui donne un autre resultat (hors colonne de
    ///     l'exercice precedent de la ligne trouvee) -- « Je ne sais pas ».
    ///   - Un ecart d'un euro au plus (un bilan arrondi a l'euro, un PV au centime), ou le meme montant de signe contraire : « Je ne sais pas ».
    ///   - Non conforme seulement si les deux montants sont lus dans la couche texte, que le montant du proces-verbal n'est sur AUCUNE ligne
    ///     du resultat (a un euro pres, colonne precedente comprise), et qu'une ligne lue dans la couche texte porte bien deux colonnes.
    /// </summary>
    public static Lecture ResultatBilanPv(DossierDca d, PiecesDuFlux lues)
    {
        var pv = ResultatsDuPv(lues);
        if (pv.Count == 0)
            return new Lecture(Verdict.JeNeSaisPas, null, $"{Prefixe}aucun montant du résultat lu dans le procès-verbal (« bénéfice de l'exercice … s'élevant à … € ») : formulation inconnue ou page mal lue");
        var montants = pv.Select(m => Math.Round(m.Valeur, 2)).Distinct().ToList();
        if (montants.Count > 1)
            return new Lecture(Verdict.JeNeSaisPas, null,
                $"{Prefixe}plusieurs montants candidats dans le procès-verbal ({string.Join(" ; ", pv.GroupBy(m => Math.Round(m.Valeur, 2)).Select(g => $"{ReglesDca.Euros(g.Key)} page {g.First().Texte.Page.Numero}"))}) : lequel est affecté n'est pas sûr");
        var a = pv[0];
        var montant = montants[0];
        var srcPv = a.Texte.Source(a.Debut, a.Fin);
        var lignes = LignesDuBilan(lues);
        if (lignes.Count == 0)
            return new Lecture(Verdict.JeNeSaisPas, null, $"{Prefixe}procès-verbal : {ReglesDca.Euros(montant)} ; aucune ligne « Résultat de l'exercice » ni « Bénéfice ou perte » chiffrée lue sur le bilan ni le compte de résultat");
        Preuve De(LigneLue l, string attendu) => new(ReglesDca.Euros(montant), srcPv, attendu, l.Source);

        var egales = lignes.Where(l => PremiersNombres(l).Contains(montant)).ToList();
        if (egales.FirstOrDefault() is { } bonne)
        {
            // Une autre ligne qui dit autre chose, sauf la colonne de l'exercice precedent de la bonne ligne.
            var precedent = Suivants(bonne);
            if (lignes.Where(l => !egales.Contains(l)).FirstOrDefault(l => !PremiersNombres(l).Any(precedent.Contains)) is { } autre)
                return new Lecture(Verdict.JeNeSaisPas, De(bonne, ReglesDca.Euros(montant)),
                    $"{Prefixe}le bilan porte {ReglesDca.Euros(montant)} (page {bonne.Texte.Page.Numero}), mais une autre ligne du résultat dit « {autre.Reste} » (« {autre.Texte.Piece.Fichier} », page {autre.Texte.Page.Numero}) : plusieurs montants candidats");
            return Garder(d, lues, a.Texte.Piece, new Lecture(Verdict.Conforme, De(bonne, ReglesDca.Euros(montant)),
                                      $"le résultat affecté ({ReglesDca.Euros(montant)}) est celui du bilan, au centime (« {bonne.Texte.Piece.Fichier} », page {bonne.Texte.Page.Numero})"),
                          (srcPv, a.Texte.Piece), (bonne.Source, bonne.Texte.Piece));
        }
        // Le meme montant au signe pres, ou a un euro pres (arrondi) : on ne sait pas.
        var proche = lignes.SelectMany(l => PremiersNombres(l).Select(v => (Ligne: l, Valeur: v, Ecart: Math.Abs(Math.Abs(v) - Math.Abs(montant))))).MinBy(x => x.Ecart);
        if (proche.Ecart <= 1m)
            return new Lecture(Verdict.JeNeSaisPas, De(proche.Ligne, ReglesDca.Euros(proche.Valeur)),
                $"{Prefixe}procès-verbal {ReglesDca.Euros(montant)}, bilan {ReglesDca.Euros(proche.Valeur)} : "
                + (proche.Ecart == 0m ? "même montant, signes contraires -- à vérifier sur les pièces" : "écart d'un euro au plus (bilan arrondi à l'euro ?) : au centime, ils ne concordent pas"));
        // Non conforme : couche texte des deux cotes, et le montant du PV n'est sur aucune ligne du resultat, colonne precedente comprise.
        if (a.Texte.Reconnue)
            return new Lecture(Verdict.JeNeSaisPas, De(lignes[0], lignes[0].Reste),
                $"{Prefixe}le montant du procès-verbal ({ReglesDca.Euros(montant)}), lu par reconnaissance de texte, n'est pas celui du bilan : un chiffre mal lu se vérifie sur la pièce");
        if (lignes.FirstOrDefault(l => !l.Texte.Reconnue && l.Nombres.Count >= 2) is not { } deuxColonnes)
            return new Lecture(Verdict.JeNeSaisPas, De(lignes[0], lignes[0].Reste),
                $"{Prefixe}le montant du procès-verbal ({ReglesDca.Euros(montant)}) n'est pas sur la ligne du résultat lue (« {lignes[0].Reste} »), mais aucune ligne lue dans la couche texte ne montre les deux colonnes (exercice, précédent) : la colonne de l'exercice n'est pas sûre");
        if (lignes.Any(l => GardeCitation.MontantDans(l.Reste, montant) || l.Lectures.SelectMany(x => x).Any(n => Math.Abs(Math.Abs(n.Valeur) - Math.Abs(montant)) <= 1m)))
            return new Lecture(Verdict.JeNeSaisPas, De(deuxColonnes, deuxColonnes.Reste),
                $"{Prefixe}le montant du procès-verbal ({ReglesDca.Euros(montant)}) est sur une ligne du résultat, mais pas dans la colonne de l'exercice (exercice précédent ?) : à vérifier sur les pièces");
        var premiers = PremiersNombres(deuxColonnes);
        var lu = premiers.Count == 1 ? ReglesDca.Euros(premiers[0]) : $"« {deuxColonnes.Reste} »";
        return Garder(new Lecture(Verdict.NonConforme, De(deuxColonnes, lu),
                                  $"le résultat affecté ({ReglesDca.Euros(montant)}) n'est pas celui du bilan ({lu}, « {deuxColonnes.Texte.Piece.Fichier} », page {deuxColonnes.Texte.Page.Numero})",
                                  $"Le résultat affecté par l'assemblée ({ReglesDca.Euros(montant)}) n'est pas le résultat de l'exercice inscrit au bilan ({lu})."),
                      (srcPv, a.Texte.Piece), (deuxColonnes.Source, deuxColonnes.Texte.Piece));
    }

    // --------------------------------------------------------------------------------------------------------------------------------
    // LOT 17 : LES PAGES ET LES LIGNES LUES
    // --------------------------------------------------------------------------------------------------------------------------------

    private static Lecture NeSaitPas(string raison, Preuve? preuve = null) => new(Verdict.JeNeSaisPas, preuve, Prefixe + raison);

    /// <summary>Les pages du proces-verbal, piece par piece, dans l'ordre : toutes celles d'une piece qui n'est que lui (PJ_236), la seule page
    /// reconnue d'un recueil (« 1-Bilan Complet.pdf » : les pages qui la suivent sont des comptes, souvent tamponnes « certifié conforme »).</summary>
    private static List<List<TextePage>> PagesDuPv(PiecesDuFlux lues)
        => [.. Pages(lues, NaturePiece.AffectationResultat).GroupBy(t => t.Piece)
                .Select(g => g.Where(t => g.Key.Reperages.All(r => r.Nature == NaturePiece.AffectationResultat)
                                          || g.Key.Reperages.Any(r => r.Nature == NaturePiece.AffectationResultat && r.Page == t.Page.Numero))
                              .OrderBy(t => t.Page.Numero).ToList())
                .Where(l => l.Count > 0)];

    /// <summary>Les pages que le classement reconnait comme <paramref name="nature"/>, elles seules (pas les pages suivantes : celles d'une
    /// declaration de confidentialite sont le pouvoir du mandataire, une piece d'identite), sans doublon.</summary>
    private static List<TextePage> PagesReconnues(PiecesDuFlux lues, NaturePiece nature)
    {
        var vues = new HashSet<string>(StringComparer.Ordinal);
        var pages = new List<TextePage>();
        foreach (var piece in lues.Pieces.Where(p => p.Illisible is null && p.Reperages.Any(r => r.Nature == nature))
                                         .OrderBy(p => Path.GetFileName(p.Fichier).Contains("Bilan Complet", StringComparison.OrdinalIgnoreCase)))
            foreach (var page in piece.Pages.Where(p => !p.SansTexte && piece.Reperages.Any(r => r.Nature == nature && r.Page == p.Numero)))
            {
                var t = TextePage.De(piece, page);
                if (vues.Add(t.Plat)) pages.Add(t);
            }
        return pages;
    }

    /// <summary>Une ligne d'une page des comptes reconnue par son intitule : la page, la ligne telle quelle (blancs ramenes a un espace : la
    /// phrase citee), sa forme comparable et l'intitule trouve (groupe « reste » : ce qui le suit).</summary>
    private sealed record LigneDesComptes(TextePage Texte, string Ligne, string Norme, Match Intitule)
    {
        public Source Source => AnalyseDepots.Source.DePiece(Texte.Piece, Texte.Page.Numero, Ligne);
        public string Reste => Intitule.Groups["reste"].Value;
    }

    /// <summary>Les lignes des pages de nature <paramref name="natures"/> dont l'intitule est <paramref name="intitule"/>, sans doublon.</summary>
    private static List<LigneDesComptes> LignesDesComptes(PiecesDuFlux lues, Regex intitule, params NaturePiece[] natures)
    {
        var lignes = new List<LigneDesComptes>();
        var vues = new HashSet<string>(StringComparer.Ordinal);
        foreach (var piece in lues.Pieces.Where(p => p.Illisible is null)
                                         .OrderBy(p => Path.GetFileName(p.Fichier).Contains("Bilan Complet", StringComparison.OrdinalIgnoreCase)))
        {
            var pages = piece.Reperages.Where(r => natures.Contains(r.Nature)).Select(r => r.Page).ToHashSet();
            foreach (var page in piece.Pages.Where(p => !p.SansTexte && pages.Contains(p.Numero)))
            {
                var t = TextePage.De(piece, page);
                foreach (var brute in page.Texte.Normalize(NormalizationForm.FormC).Split('\n'))
                {
                    var ligne = Blancs().Replace(brute, " ").Trim();
                    var norme = Normer(ligne);
                    if (ligne.Length > 0 && intitule.Match(norme) is { Success: true } m && vues.Add(ligne)) lignes.Add(new LigneDesComptes(t, ligne, norme, m));
                }
            }
        }
        return lignes;
    }

    // --------------------------------------------------------------------------------------------------------------------------------
    // LE CAPITAL DU PASSIF CONTRE LE CAPITAL INSCRIT (capital_social_bilan_vs_kbis)
    // --------------------------------------------------------------------------------------------------------------------------------

    /// <summary>
    /// La ligne du capital au passif du bilan, formes relevees sur le banc : « Capital social ou individuel (1) * (Dont versé : …) DA 173 100
    /// 173 100 », « Capital (dont versé) 80 000 80 000 80 000 », 2033-A « Capital social ou individuel * 120 10 000 10 000 », bilan detaille
    /// « (dont versé : 5 000 ) 4,46Capital 5 000 3,43 5 000 ». Pas « Capital souscrit non appelé », « Écart de réévaluation incorporé au
    /// capital », « Capital social = … » (une phrase d'annexe), « Capital social et effectifs », « Composition du capital ».
    /// </summary>
    [GeneratedRegex(@"^(?:[^a-z0-9(]*|.*?\(\s*dont\s+verse[^)]*\)\s*(?:\d{1,3},\d{1,2})?\s*)(?>capital(?:\s*social(?:\s*ou\s*individuel)?\b|\b))(?!\s*(?:souscrit|=|et\b|appele|non\b|variable|propre))(?<reste>.*)$")]
    private static partial Regex LigneCapital();

    /// <summary>Ce qui n'est pas un montant des colonnes : le « dont versé » (entre parentheses ou non, et son montant), l'appel de note
    /// « (1) », l'asterisque.</summary>
    [GeneratedRegex(@"\(\s*dont\s+verse[^)]*\)?|dont\s+verse\s*:?\s*(?:\d{1,3}(?:[ .]\d{3})*(?:,\d{1,2})?)?|[({]\s*[1il]\s*[)}]|\*")]
    private static partial Regex HorsDesColonnes();

    /// <summary>Le code de ligne imprime avant les montants, en tete de ce qui suit l'intitule : DA (2050), 120 (2033-A).</summary>
    [GeneratedRegex(@"^[^\d]*?[1il|]?(?<code>da|120)\b")]
    private static partial Regex CodeDuCapital();

    /// <summary>Un pourcentage d'une colonne de bilan detaille (« 4,46 », « 0,37 ») : pas un montant du capital.</summary>
    [GeneratedRegex(@"^\d{1,2},\d{1,2}$")]
    private static partial Regex Pourcentage();

    /// <summary>Un bilan presente en milliers d'euros : ses montants ne se comparent pas au capital inscrit.</summary>
    [GeneratedRegex(@"\ben\s+milliers\b|\bk\s?€|\bkeur\b|\ben\s+k\s?euros\b")]
    private static partial Regex EnMilliers();

    /// <summary>Les lectures des montants d'une ligne du capital : apres le code de ligne s'il y en a un ; « 120 » suivi d'un montant pouvant
    /// aussi le commencer (« 120 000 »), la ligne lue telle quelle est une seconde lecture. « 120 » seul est le code d'une ligne non chiffree.</summary>
    private static List<List<decimal>> LecturesDuCapital(string reste, decimal inscrit)
    {
        var t = HorsDesColonnes().Replace(reste, " ");
        List<decimal> Montants(string s) => [.. Nombres(s).Where(n => !(inscrit >= 100m && Pourcentage().IsMatch(n.Brut))).Select(n => n.Valeur)];
        if (CodeDuCapital().Match(t) is not { Success: true } code) return [Montants(t)];
        var apres = Montants(t[(code.Index + code.Length)..]);
        return code.Groups["code"].Value == "120" && apres.Count > 0 ? [apres, Montants(t)] : [apres];
    }

    /// <summary>
    /// Le capital du passif du bilan contre le capital inscrit (v2.CAPITAL), LU PAR LE CODE sur les pages du passif (et du bilan simplifie).
    ///   - Une ligne du capital dont CHAQUE montant (exercice, exercice precedent, « dont versé » ecrit hors parentheses) est le capital
    ///     inscrit, au centime -- Conforme, la ligne citee ; quelle que soit la colonne de l'exercice, elle porte ce montant. Une autre ligne
    ///     du capital, lue dans la couche texte, qui dit un autre montant : « Je ne sais pas ».
    ///   - Des montants a un euro pres (un bilan arrondi a l'euro : 7 622 pour 7 622,45 €) : « Je ne sais pas ».
    ///   - Non conforme (sans motif : a revoir, comme ReglesDca.RegleCapital) seulement sur une contradiction nette de la couche texte : une
    ///     ligne sans code ambigu, aux deux colonnes au moins egales entre elles (le capital n'a pas change dans l'annee), toutes differentes
    ///     du capital inscrit de plus d'un euro, sur un bilan qui n'est pas en milliers, et aucune autre ligne qui dise autre chose.
    ///   - Le reste (intitule et montants sur des lignes separees, montants differents d'une colonne a l'autre, page scannee) : « Je ne sais pas ».
    /// Null (la regle sur la base decide seule) : aucun dossier, aucun capital inscrit, capital variable.
    /// </summary>
    public static Lecture? CapitalDuBilan(DossierDca d, PiecesDuFlux lues)
    {
        if (d.Dossier is not { Capital: { } inscrit } dossier || dossier.CapitalVariable) return null;
        inscrit = Math.Round(inscrit, 2);
        var srcBase = Source.DeChamp(d.ChampDossier("v2.CAPITAL.CPTL_MONTANT"));
        var lignes = LignesDesComptes(lues, LigneCapital(), NaturePiece.BilanPassif, NaturePiece.BilanSimplifie)
            .Select(l => (Ligne: l, Lectures: LecturesDuCapital(l.Reste, inscrit))).Where(x => x.Lectures.Any(r => r.Count > 0)).ToList();
        if (lignes.Count == 0)
            return NeSaitPas($"aucune ligne « Capital social ou individuel » chiffrée lue au passif du bilan (intitulé et montants sur des lignes séparées, ou page mal lue) : le capital inscrit ({ReglesDca.Euros(inscrit)}) n'est pas comparé");
        Preuve P(decimal lu, LigneDesComptes l) => new(ReglesDca.Euros(lu), l.Source, ReglesDca.Euros(inscrit), srcBase);
        static bool Tous(List<decimal> r, Func<decimal, bool> f) => r.Count > 0 && r.All(f);

        var egales = lignes.Where(x => x.Lectures.Any(r => Tous(r, v => v == inscrit))).ToList();
        if (egales.Count > 0)
        {
            var e = egales.OrderBy(x => x.Ligne.Texte.Reconnue).First().Ligne;
            if (lignes.FirstOrDefault(x => !x.Ligne.Texte.Reconnue && !egales.Contains(x) && x.Lectures.All(r => r.Any(v => Math.Abs(v - inscrit) > 1m))) is { Ligne: not null } autre)
                return NeSaitPas($"le passif porte le capital inscrit ({ReglesDca.Euros(inscrit)}, « {e.Ligne} »), mais une autre ligne du capital dit « {autre.Ligne.Ligne} » (« {autre.Ligne.Texte.Piece.Fichier} », page {autre.Ligne.Texte.Page.Numero}) : à vérifier sur les pièces", P(inscrit, e));
            return Garder(new Lecture(Verdict.Conforme, P(inscrit, e),
                                      $"le capital du passif est celui du registre, au centime : chaque montant de la ligne « {e.Ligne} » vaut {ReglesDca.Euros(inscrit)} (« {e.Texte.Piece.Fichier} », page {e.Texte.Page.Numero})"),
                          (e.Source, e.Texte.Piece));
        }
        if (lignes.FirstOrDefault(x => x.Lectures.Any(r => Tous(r, v => Math.Abs(v - inscrit) <= 1m))) is { Ligne: not null } arrondi)
            return NeSaitPas($"le passif porte « {arrondi.Ligne.Ligne} », le registre {ReglesDca.Euros(inscrit)} : écart d'un euro au plus (bilan arrondi à l'euro ?) -- au centime, ils ne concordent pas", P(arrondi.Lectures.First(r => r.Count > 0)[0], arrondi.Ligne));
        var nette = lignes.FirstOrDefault(x => !x.Ligne.Texte.Reconnue && x.Lectures is [{ Count: >= 2 } r] && r.Distinct().Count() == 1);
        if (nette.Ligne is { } n && !EnMilliers().IsMatch(n.Texte.Norme)
            && lignes.All(x => x.Ligne.Texte.Reconnue || x.Lectures.Any(r => Tous(r, v => v == nette.Lectures[0][0]))))
        {
            var lu = nette.Lectures[0][0];
            return Garder(new Lecture(Verdict.NonConforme, P(lu, n),
                                      $"le capital du passif ({ReglesDca.Euros(lu)}, à l'exercice et à l'exercice précédent : « {n.Ligne} ») n'est pas celui du registre ({ReglesDca.Euros(inscrit)}) : une modification du capital n'a peut-être pas été inscrite -- à revoir"),
                          (n.Source, n.Texte.Piece));
        }
        return NeSaitPas($"ligne du capital « {lignes[0].Ligne.Ligne} » (« {lignes[0].Ligne.Texte.Piece.Fichier} », page {lignes[0].Ligne.Texte.Page.Numero}) : ses montants ne sont pas tous le capital inscrit ({ReglesDca.Euros(inscrit)}), et la colonne de l'exercice n'est pas sûre (capital versé, pourcentage, autre exercice, page scannée)");
    }

    // --------------------------------------------------------------------------------------------------------------------------------
    // LA TAILLE SUR LES CHIFFRES DES COMPTES (taille_entreprise)
    // --------------------------------------------------------------------------------------------------------------------------------

    /// <summary>Le total du bilan : « TOTAL GÉNÉRAL (I à V) », « TOTAL GÉNÉRAL DU PASSIF (I + II + III + IV) », « TOTAL PASSIF », 2033-A
    /// « Total général (I + II + III) 180 … » ; au passif comme a l'actif (dont le premier montant, le brut, n'est pas plus petit que le net).</summary>
    [GeneratedRegex(@"^[^a-z0-9]*total\s*(?:general\b(?:\s*(?:de\s+l'|du\s+)?(?:passif|actif|bilan))?|(?:du\s+)?(?:passif|actif|bilan)\b)(?<reste>.*)$")]
    private static partial Regex LigneTotalBilan();

    /// <summary>Le chiffre d'affaires : « Montant net du chiffre d'affaires », « Chiffre(s) d'affaires net(s) » (2052 : « FJ … FK … FL … »).</summary>
    [GeneratedRegex(@"(?:montant\s+net\s+du\s+chiffres?\s+d\s*'?\s*affaires|chiffres?\s+d\s*'?\s*affaires\s+nets?)\b(?<reste>.*)$")]
    private static partial Regex LigneChiffreAffaires();

    /// <summary>Une ligne de la liasse 2052 dont le total (code FL) n'est pas chiffre : son premier montant est celui de la France seule.</summary>
    [GeneratedRegex(@"\bfj\b(?!.*\bfl\s*\d)")]
    private static partial Regex SansTotal2052();

    /// <summary>Un critere de taille : respecte ou non (non = « on ne sait pas », jamais « depasse »), ce qui le dit et d'ou.</summary>
    private sealed record CritereLu(string Nom, bool Respecte, string Valeur, Source? Source, PieceFlux? Piece);

    /// <summary>
    /// Un critere lu sur les comptes : respecte seulement si des lignes de son intitule sont lues dans la COUCHE TEXTE (une page scannee
    /// peut perdre un chiffre), qu'une d'elles porte deux colonnes au moins, et que CHAQUE montant de ces lignes -- lu tel quel, sans
    /// decouper « 218 519 100 » en colonnes : la lecture la plus grande -- est sous le seuil. Quelle que soit la colonne de l'exercice, elle
    /// est alors sous le seuil. Un montant au-dessus ne dit pas que le seuil est depasse (colonnes collees, brut de l'actif) : « on ne sait pas ».
    /// </summary>
    private static CritereLu Critere(string nom, List<LigneDesComptes> lignes, decimal seuil)
    {
        CritereLu Inconnu(string raison) => new(nom, false, $"{nom} : {raison}", null, null);
        var chiffrees = lignes.Select(l => (Ligne: l, Montants: Nombres(l.Reste).Select(n => n.Valeur).ToList())).Where(x => x.Montants.Count > 0).ToList();
        if (chiffrees.Count == 0) return Inconnu("aucune ligne chiffrée lue (intitulé et montants sur des lignes séparées)");
        var texte = chiffrees.Where(x => !x.Ligne.Texte.Reconnue).ToList();
        if (texte.Count == 0) return Inconnu("lu seulement par reconnaissance de texte d'une page scannée (un chiffre perdu changerait la taille)");
        if (texte.FirstOrDefault(x => SansTotal2052().IsMatch(x.Ligne.Norme)) is { Ligne: not null } france)
            return Inconnu($"« {france.Ligne.Ligne} » : le total (FL) n'est pas chiffré sur la ligne");
        var max = texte.SelectMany(x => x.Montants).Max();
        if (max > seuil)
            return Inconnu($"un montant lu dépasse le seuil ({ReglesDca.Euros(max)} > {ReglesDca.Euros(seuil)} : « {texte.First(x => x.Montants.Contains(max)).Ligne.Ligne} ») -- colonnes collées ou brut de l'actif, à vérifier");
        if (texte.FirstOrDefault(x => x.Montants.Count >= 2) is not { Ligne: not null } deux)
            return Inconnu($"« {texte[0].Ligne.Ligne} » : une seule colonne lue, celle de l'exercice n'est pas sûre");
        return new(nom, true, $"{nom} : {ReglesDca.Euros(max)} au plus (« {deux.Ligne.Ligne} »)", deux.Ligne.Source, deux.Ligne.Texte.Piece);
    }

    /// <summary>
    /// La taille de l'entreprise contre la confidentialite ou la presentation simplifiee demandee (taille_entreprise), sur les chiffres que le
    /// CODE lit : le total du bilan et le chiffre d'affaires (<see cref="Critere"/>), et les salaries declares au JSON INPI (comme
    /// ReglesDca.RegleTaille, seuils ReglesDca.Seuils). Deux criteres respectes sur trois : Conforme, les lignes citees. Jamais Non conforme :
    /// un depassement lu ne dit pas la colonne de l'exercice, et il ne compte qu'apres deux exercices consecutifs (C. com. L.123-16) -- « Je ne
    /// sais pas », la question des valeurs reste a la lecture IA. Null : aucune confidentialite demandee (la regle rend « sans objet »).
    /// </summary>
    public static Lecture? TailleSurLesChiffres(DossierDca d, PiecesDuFlux lues)
    {
        var (niveau, srcNiveau) = ReglesDca.NiveauDemande(d);
        if (niveau == 0) return null;
        if ((d.Inpi.DateDebut ?? d.Cloture().Date?.AddDays(1).AddYears(-1)) is not { } debut)
            return NeSaitPas("début de l'exercice inconnu : les seuils de taille applicables ne se choisissent pas");
        var seuils = ReglesDca.Seuils(niveau, debut);
        var criteres = new List<CritereLu>
        {
            Critere("total du bilan", LignesDesComptes(lues, LigneTotalBilan(), NaturePiece.BilanActif, NaturePiece.BilanPassif, NaturePiece.BilanSimplifie), seuils.Bilan),
            Critere("chiffre d'affaires", LignesDesComptes(lues, LigneChiffreAffaires(), NaturePiece.CompteResultat, NaturePiece.CompteResultatSimplifie), seuils.Ca),
            d.Inpi.Lu && d.Inpi.NbSalaries is { } sal
                ? new CritereLu("salariés", sal <= seuils.Salaries, $"{sal} salarié(s){(sal <= seuils.Salaries ? "" : $" : plus de {seuils.Salaries}")}",
                                Source.DeChamp(d.ChampInpi("annualAccount.content.comptesAnnuels.nbSalarie")), null)
                : new CritereLu("salariés", false, "salariés : non déclarés dans le JSON INPI", null, null),
        };
        var respectes = criteres.Where(c => c.Respecte).ToList();
        if (respectes.Count < 2)
            return NeSaitPas($"taille pour « {ReglesDca.LibelleNiveau(niveau)} » ({seuils.Texte}) : {string.Join(" ; ", criteres.Select(c => c.Respecte ? $"{c.Nom} sous le seuil" : c.Valeur))} -- deux critères sûrs sur trois sont nécessaires");
        var trouve = string.Join(" ; ", respectes.Select(c => c.Valeur));
        return Garder(new Lecture(Verdict.Conforme, new Preuve(trouve, respectes[0].Source!, seuils.Texte, srcNiveau),
                                  $"{respectes.Count} seuils sur 3 respectés pour « {ReglesDca.LibelleNiveau(niveau)} », chaque montant des lignes lues compris"),
                      [.. respectes.Where(c => c.Piece is not null).Select(c => (c.Source, c.Piece))]);
    }

    // --------------------------------------------------------------------------------------------------------------------------------
    // LE SIGNATAIRE ET SA QUALITE (verification_signataire_kbis, verification_qualite_signataire, verification_identite_signataire)
    // --------------------------------------------------------------------------------------------------------------------------------

    /// <summary>Un mot d'une page : sa forme comparable (sans accents, en majuscules), sa place dans <see cref="TextePage.Plat"/>, s'il
    /// commence par une majuscule, et si un retour a la ligne le separe du mot d'avant (Plat les a ramenes a un espace).</summary>
    private readonly record struct Mot(string Forme, int Debut, int Fin, bool Majuscule, bool ALaLigne = false);

    /// <summary>Un passage d'une page ou se lit un signataire : [Debut, Fin[ de <see cref="TextePage.Plat"/>.</summary>
    private sealed record Zone(TextePage Texte, int Debut, int Fin);

    /// <summary>Une qualite lue a cote d'un nom : sa famille (« président », « gérant », « directeur général »…) et sa place.</summary>
    private sealed record QualiteLue(string Famille, int Debut, int Fin);

    /// <summary>Un dirigeant inscrit nomme mot a mot dans une zone : la place du nom (civilite comprise) et la qualite ecrite a cote.</summary>
    private sealed record NomLu(Zone Zone, DirigeantDca Dirigeant, int Debut, int Fin, QualiteLue? Qualite)
    {
        public string Ecrit => Zone.Texte.Plat[Debut..Fin];
    }

    /// <summary>Un nom qui n'est pas celui d'un dirigeant inscrit, avec la qualite de dirigeant ecrite a cote (<see cref="Etranger"/>).</summary>
    private sealed record NomEtranger(Zone Zone, int Debut, int Fin, QualiteLue Qualite)
    {
        public string Ecrit => Zone.Texte.Plat[Debut..Fin];
    }

    [GeneratedRegex(@"\p{L}+")]
    private static partial Regex SuiteDeLettres();

    private static readonly HashSet<string> Civilites = ["M", "MR", "MME", "MLLE", "MONSIEUR", "MADAME", "MADEMOISELLE", "ME", "MAITRE"];

    private static readonly HashSet<string> MotsDeQualite =
        ["PRESIDENT", "PRESIDENTE", "PRESIDENCE", "GERANT", "GERANTE", "GERANCE", "COGERANT", "COGERANTE", "CO", "DIRECTEUR", "DIRECTRICE",
         "GENERAL", "GENERALE", "DELEGUE", "DELEGUEE", "ASSOCIE", "ASSOCIEE", "UNIQUE", "ACTIONNAIRE", "ADMINISTRATEUR", "REPRESENTANT", "LEGAL"];

    /// <summary>Les mots qui encadrent un nom sans en etre : articles, « société », « certifié conforme », « en sa qualité de »…</summary>
    private static readonly HashSet<string> MotsOutils =
        ["LE", "LA", "LES", "L", "POUR", "PAR", "DE", "DU", "DES", "D", "ET", "EN", "SA", "SON", "SES", "A", "AU", "SOCIETE", "STE", "QUALITE",
         "AGISSANT", "CERTIFIE", "CERTIFIEE", "CONFORME", "COPIE", "EXTRAIT", "ORIGINAL", "SIGNE", "SIGNEE", "SIGNATURE", "REPRESENTEE", "REPRESENTE",
         "ELLE", "MEME", "LU", "APPROUVE", "BON", "SIGNATAIRE"];

    private static List<Mot> MotsDe(TextePage t, int debut, int fin)
    {
        var sauts = SautsDeLigne(t);
        var mots = new List<Mot>();
        foreach (Match m in SuiteDeLettres().Matches(t.Plat[debut..fin]))
        {
            var (d, f) = (debut + m.Index, debut + m.Index + m.Length);
            var avant = mots.Count > 0 ? mots[^1].Fin : debut;
            mots.Add(new Mot(ReglesDca.SansAccents(m.Value).ToUpperInvariant(), d, f, char.IsUpper(m.Value[0]), sauts.Any(s => s >= avant && s < d)));
        }
        return mots;
    }

    /// <summary>Les places de <see cref="TextePage.Plat"/> ou les blancs ramenes a un espace contenaient un retour a la ligne : « Monsieur
    /// Vincent POHER⏎Docusign Envelope ID » n'est pas un nom de quatre mots. Meme mise a plat que TextePage.De.</summary>
    private static HashSet<int> SautsDeLigne(TextePage t)
    {
        var source = Cesure().Replace(t.Page.Texte.Normalize(NormalizationForm.FormC), "");
        var tete = Blancs().Match(source) is { Success: true, Index: 0 } ? 1 : 0;
        var sauts = new HashSet<int>();
        var retire = 0;
        foreach (Match m in Blancs().Matches(source))
        {
            if (m.Value.Contains('\n')) sauts.Add(m.Index - retire - tete);
            retire += m.Length - 1;
        }
        return sauts;
    }

    /// <summary>Deux mots colles : separes seulement par un blanc (retour a la ligne compris), un trait d'union, une apostrophe ou le point
    /// d'une abreviation -- les mots attendus d'un nom inscrit se suivent ainsi, meme coupes en fin de ligne (« Roger DE⏎GARDEBOSC »).</summary>
    private static bool Colles(TextePage t, Mot a, Mot b)
        => b.Debut - a.Fin <= 3 && t.Plat[a.Fin..b.Debut].All(c => c is ' ' or '-' or '\'' or '\u2019' or '.' or '\u2010' or '\u2011');

    /// <summary>Deux mots d'un meme nom ecrit : colles ET sur la meme ligne. Aux bords d'un nom, un mot a la ligne suivante n'en est pas.</summary>
    private static bool Lies(TextePage t, Mot a, Mot b) => !b.ALaLigne && Colles(t, a, b);

    /// <summary>Un mot qui peut border un nom sans en faire partie.</summary>
    private static bool Borne(Mot m)
        => !m.Majuscule || Civilites.Contains(m.Forme) || MotsDeQualite.Contains(m.Forme) || MotsOutils.Contains(m.Forme) || ReglesDca.Formes.Contains(m.Forme);

    /// <summary>Le nom d'un dirigeant personne physique en mots comparables : son nom de famille, ses prenoms. Un dossier sans ces deux champs
    /// (dossier d'essai) : « NOM Prénoms », le premier mot est le nom de famille (QuestionsDca.MemeNom). Null pour une personne morale.</summary>
    private static (HashSet<string> Famille, HashSet<string> Prenoms)? PartiesDuNom(DirigeantDca x)
    {
        if (x.PersonneMorale) return null;
        List<string> Mots(string s) => [.. SuiteDeLettres().Matches(ReglesDca.SansAccents(s).ToUpperInvariant()).Select(m => m.Value)];
        var (famille, prenoms) = (Mots(x.NomDeFamille), Mots(x.Prenoms));
        if (famille.Count == 0)
        {
            var tous = Mots(x.Nom);
            if (tous.Count < 2) return null;
            famille = [tous[0]];
            prenoms = [.. tous.Skip(1)];
        }
        return (new HashSet<string>(famille), new HashSet<string>(prenoms.Except(famille)));
    }

    /// <summary>
    /// Les places ou la personne <paramref name="x"/> est nommee MOT A MOT : une civilite facultative, puis des mots qui sont tous de son nom
    /// -- son nom de famille entier, au moins un de ses prenoms, aucune initiale --, et rien d'autre de colle avant ou apres qu'une borne
    /// (« Paul Jean DUPONT » n'est pas DUPONT Jean ; « la société DUPONT JEAN » est une societe).
    /// </summary>
    private static IEnumerable<(int I, int K)> Personne(List<Mot> mots, TextePage t, DirigeantDca x)
    {
        if (PartiesDuNom(x) is not { } parties) yield break;
        var (famille, prenoms) = parties;
        for (var i = 0; i < mots.Count; i++)
        {
            var civilite = Civilites.Contains(mots[i].Forme);
            var j = civilite ? i + 1 : i;
            if (j >= mots.Count || civilite && !Colles(t, mots[i], mots[j])) continue;
            var k = j;
            while (k < mots.Count && mots[k].Majuscule && (famille.Contains(mots[k].Forme) || prenoms.Contains(mots[k].Forme)) && (k == j || Colles(t, mots[k - 1], mots[k]))) k++;
            if (k == j) continue;
            var nom = mots.Skip(j).Take(k - j).Select(m => m.Forme).ToList();
            if (!famille.All(nom.Contains) || !nom.Any(prenoms.Contains)) continue;
            if (k < mots.Count && Lies(t, mots[k - 1], mots[k]) && !Borne(mots[k])) continue;
            if (!civilite && i > 0 && Lies(t, mots[i - 1], mots[i]) && (!Borne(mots[i - 1]) || mots[i - 1].Forme is "SOCIETE" or "STE" || ReglesDca.Formes.Contains(mots[i - 1].Forme))) continue;
            yield return (i, k);
            i = k - 1;
        }
    }

    /// <summary>Les places ou la personne morale <paramref name="x"/> est nommee : tous les mots de sa denomination (ReglesDca.NomCompare : sans
    /// la forme juridique), dans l'ordre, et rien d'autre de colle avant ou apres qu'une borne.</summary>
    private static IEnumerable<(int I, int K)> Denomination(List<Mot> mots, TextePage t, DirigeantDca x)
    {
        var nom = ReglesDca.NomCompare(x.Nom).Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (nom.Length == 0 || string.Concat(nom).Length < 3) yield break;
        for (var i = 0; i + nom.Length <= mots.Count; i++)
        {
            if (!Enumerable.Range(0, nom.Length).All(n => mots[i + n].Forme == nom[n] && mots[i + n].Majuscule && (n == 0 || Colles(t, mots[i + n - 1], mots[i + n])))) continue;
            var k = i + nom.Length;
            if (k < mots.Count && Lies(t, mots[k - 1], mots[k]) && !Borne(mots[k])) continue;
            if (i > 0 && Lies(t, mots[i - 1], mots[i]) && !Borne(mots[i - 1])) continue;
            yield return (i, k);
        }
    }

    /// <summary>La famille d'une qualite ecrite a partir du mot <paramref name="n"/> : « Président(e) », « Présidence » (pas « président de
    /// séance ») ; « Gérant(e) », « Gérance », « co-gérant » ; « directeur général (délégué) » ; « associé unique », « actionnaire unique » ;
    /// « administrateur ». Null sinon.</summary>
    private static QualiteLue? FamilleDeQualite(List<Mot> mots, int n)
    {
        string A(int m) => m < mots.Count ? mots[m].Forme : "";
        QualiteLue Q(string famille, int fin) => new(famille, mots[n].Debut, mots[Math.Min(fin, mots.Count - 1)].Fin);
        return A(n) switch
        {
            "PRESIDENT" or "PRESIDENTE" or "PRESIDENCE" => A(n + 1) == "DE" && A(n + 2) == "SEANCE" ? null : Q("président", n),
            "GERANT" or "GERANTE" or "GERANCE" or "COGERANT" or "COGERANTE" => Q("gérant", n),
            "CO" when A(n + 1) is "GERANT" or "GERANTE" or "GERANTS" or "GERANTES" => Q("gérant", n + 1),
            "DIRECTEUR" or "DIRECTRICE" when A(n + 1) is "GENERAL" or "GENERALE"
                => A(n + 2) is "DELEGUE" or "DELEGUEE" ? Q("directeur général délégué", n + 2) : Q("directeur général", n + 1),
            "ASSOCIE" or "ASSOCIEE" or "ACTIONNAIRE" when A(n + 1) == "UNIQUE" => Q("associé unique", n + 1),
            "ADMINISTRATEUR" => Q("administrateur", n),
            _ => null,
        };
    }

    /// <summary>La famille d'une fonction inscrite (FONCTION_DIRIGEANT) : « président du conseil d'administration » est un président.</summary>
    private static string? FamilleDeFonction(string fonction)
    {
        var mots = SuiteDeLettres().Matches(ReglesDca.SansAccents(fonction).ToUpperInvariant()).Select(m => new Mot(m.Value, 0, 0, true)).ToList();
        return Enumerable.Range(0, mots.Count).Select(n => FamilleDeQualite(mots, n)).FirstOrDefault(q => q is not null)?.Famille;
    }

    /// <summary>Un dirigeant qui represente ou signe : pas un commissaire aux comptes, que le registre range aussi parmi les dirigeants.</summary>
    private static bool Signe(DirigeantDca x) => !Normer(x.Fonction).Contains("commissaire", StringComparison.Ordinal);

    /// <summary>Les mots entre deux mots voisins ne sont ni des chiffres ni une longue suite : la qualite peut etre separee du nom par une
    /// virgule, un retour a la ligne ou un trait de signature (« ____ »).</summary>
    private static bool Voisins(TextePage t, Mot a, Mot b) => b.Debut - a.Fin <= 40 && !t.Plat[a.Fin..b.Debut].Any(char.IsDigit);

    /// <summary>
    /// La qualite ecrite a cote du nom [<paramref name="i"/>, <paramref name="k"/>[ : APRES lui (« , gérant », « Président », « , en sa
    /// qualité de Présidente », « agissant en qualité de gérant »), ou EN TITRE avant lui (« Le Président », « La Gérance », « par le
    /// Président », « son Gérant, »), seuls des mots outils entre les deux. Les deux et differentes : null (on ne sait pas laquelle).
    /// </summary>
    private static QualiteLue? QualiteAutour(List<Mot> mots, TextePage t, int i, int k)
    {
        QualiteLue? apres = null, avant = null;
        for (var n = k; n < mots.Count && n < k + 6 && Voisins(t, mots[n - 1], mots[n]); n++)
        {
            if (FamilleDeQualite(mots, n) is { } q) { apres = q; break; }
            if (!MotsOutils.Contains(mots[n].Forme)) break;
        }
        for (var n = i - 1; n >= 0 && n >= i - 6 && Voisins(t, mots[n], mots[n + 1]); n--)
        {
            if (MotsDeQualite.Contains(mots[n].Forme))
            {
                var debut = n;
                while (debut > 0 && MotsDeQualite.Contains(mots[debut - 1].Forme)) debut--;
                if (debut > 0 && mots[debut - 1].Forme is "LE" or "LA" or "L" or "SON" or "SA") avant = FamilleDeQualite(mots, debut);
                break;
            }
            if (!MotsOutils.Contains(mots[n].Forme)) break;
        }
        return apres is null ? avant : avant is null || avant.Famille == apres.Famille ? apres : null;
    }

    /// <summary>Les dirigeants inscrits (ceux qui signent) nommes mot a mot dans la zone, avec la qualite ecrite a cote de chacun.</summary>
    private static List<NomLu> DirigeantsNommes(DossierDca d, Zone z)
    {
        var mots = MotsDe(z.Texte, z.Debut, z.Fin);
        return [.. from x in d.Dirigeants.Where(Signe)
                   from p in x.PersonneMorale ? Denomination(mots, z.Texte, x) : Personne(mots, z.Texte, x)
                   select new NomLu(z, x, mots[p.I].Debut, mots[p.K - 1].Fin, QualiteAutour(mots, z.Texte, p.I, p.K))];
    }

    private static (string Attendu, Source Source) Inscrits(DossierDca d)
        => (string.Join(" ; ", d.Dirigeants.Where(Signe).Select(x => $"{x.Nom} ({x.Fonction})")),
            Source.DeChamp(d.ChampDossier("v2.DIRIGEANT / DIRIGEANT_PP / DIRIGEANT_PM (dirigeants non supprimés)")));

    /// <summary>Une phrase de fond du proces-verbal : un vote, une phrase d'affectation, un titre de resolution, la decision de l'associe unique.</summary>
    private static IEnumerable<int> FinsDeFond(TextePage t)
        => new[] { VoteAcquis(), VoteRefuse(), DebutResolution(), VerbeAffectation(), DecisionAssocieUnique() }
               .SelectMany(r => r.Matches(t.Norme)).Select(m => m.Index + m.Length);

    /// <summary>Une fin de phrase : un point apres une minuscule, un chiffre ou une parenthese (pas celui d'une initiale « M. »).</summary>
    [GeneratedRegex(@"(?<=[\p{Ll}\d)»""])\.(?=\s|$)")]
    private static partial Regex FinDePhraseEcrite();

    /// <summary>
    /// Le bloc de signature de chaque proces-verbal : ce qui suit sa derniere phrase de fond (<see cref="FinsDeFond"/>) jusqu'a la fin de la
    /// piece, apres la derniere fin de phrase -- « Certifié conforme », « Fait à …, le … », les noms et qualites des signataires, un pied de
    /// page. 600 caracteres au plus : plus long, ce n'est pas un bloc de signature (une resolution sans vote), il n'est pas lu.
    /// </summary>
    private static List<Zone> BlocsDeSignature(PiecesDuFlux lues)
    {
        var blocs = new List<Zone>();
        foreach (var pages in PagesDuPv(lues))
        {
            int? page = null;
            var fin = 0;
            for (var i = 0; i < pages.Count; i++)
                foreach (var f in FinsDeFond(pages[i]))
                    if (page is null || i > page || f > fin) (page, fin) = (i, f);
            if (page is not { } p) continue;
            var zones = new List<Zone> { new(pages[p], fin, pages[p].Plat.Length) };
            zones.AddRange(pages.Skip(p + 1).Select(t => new Zone(t, 0, t.Plat.Length)));
            for (var i = zones.Count - 1; i >= 0; i--)
                if (FinDePhraseEcrite().Matches(zones[i].Texte.Plat[zones[i].Debut..zones[i].Fin]).LastOrDefault() is { } point)
                {
                    zones = [zones[i] with { Debut = zones[i].Debut + point.Index + 1 }, .. zones.Skip(i + 1)];
                    break;
                }
            if (zones.Sum(z => z.Fin - z.Debut) is > 0 and <= 600) blocs.AddRange(zones.Where(z => z.Fin > z.Debut));
        }
        return blocs;
    }

    /// <summary>Ce qui annonce le signataire d'une declaration : « Identité et qualité du représentant légal signataire : », « Représentée
    /// (légalement) par », « Je soussigné(e) », « Le soussigné ».</summary>
    [GeneratedRegex(@"representants?\s+legal(?:aux)?\s+signataires?\s*:?|\brepresentee?s?\s+(?:legalement\s+)?(?:a\s+la\s+presente\s+)?par\b\s*:?|\b(?:je|le|la|les|nous)\s+soussigne\w*\s*:?")]
    private static partial Regex AvantLeSignataire();

    /// <summary>Ce qui suit le signataire d'une declaration : « …, agissant en qualité de gérant ».</summary>
    [GeneratedRegex(@"\bagissant\s+(?:au\s+nom\s+et\s+)?en\s+(?:sa\s+|ma\s+|leur\s+)?qualite\b")]
    private static partial Regex ApresLeSignataire();

    /// <summary>La fin du passage du signataire : la suite de la declaration (objet, attestation, demande, immatriculation).</summary>
    [GeneratedRegex(@"\b(?:objet|atteste\w*|declare\w*|demande\w*|immatricul\w*)\b")]
    private static partial Regex ApresLePassage();

    /// <summary>Les passages des pages reconnues comme declaration de confidentialite ou se lit son signataire : 160 caracteres apres ce qui
    /// l'annonce (<see cref="AvantLeSignataire"/>, coupes a la suite de la declaration), ou la fin de la phrase qui precede « agissant en
    /// qualité de ». Pas toute la page : une denomination « EURL DUPONT JEAN » n'est pas son signataire.</summary>
    private static List<Zone> LignesDuSignataire(PiecesDuFlux lues)
    {
        var zones = new List<Zone>();
        foreach (var t in PagesReconnues(lues, NaturePiece.DeclarationConfidentialite))
        {
            foreach (Match m in AvantLeSignataire().Matches(t.Norme))
            {
                var debut = m.Index + m.Length;
                var fin = Math.Min(t.Norme.Length, debut + 160);
                if (ApresLePassage().Match(t.Norme, debut, fin - debut) is { Success: true } suite) fin = suite.Index;
                if (fin > debut) zones.Add(new Zone(t, debut, fin));
            }
            foreach (Match m in ApresLeSignataire().Matches(t.Norme))
            {
                var debut = Math.Max(0, m.Index - 100);
                var coupure = t.Norme.LastIndexOfAny(['.', ':', ';'], Math.Max(0, m.Index - 1), m.Index - debut);
                if (coupure >= 0) debut = coupure + 1;
                zones.Add(new Zone(t, debut, Math.Min(t.Norme.Length, m.Index + m.Length + 50)));
            }
        }
        return zones;
    }

    /// <summary>
    /// Un signataire nomme qui n'est PAS au registre, sur une contradiction nette : dans la couche texte, une civilite suivie de deux a
    /// quatre mots (« Monsieur Paul MARTIN ») avec une qualite de dirigeant ecrite a cote (« , gérant », « Le Président »), dont AUCUN mot n'est
    /// un mot du nom d'un dirigeant inscrit (un nom d'usage, « Romy TURI » pour EPAUD Romy, reste « je ne sais pas »), et aucun dirigeant
    /// inscrit qui soit une personne morale (son representant n'est pas au registre du dossier). Sous un proces-verbal
    /// (<paramref name="seance"/>), « Le Président » peut etre le president de seance, un associe : il ne contredit pas le registre.
    /// </summary>
    private static NomEtranger? Etranger(DossierDca d, List<Zone> zones, bool seance)
    {
        if (d.Dirigeants.Any(x => x.PersonneMorale)) return null;
        var connus = d.Dirigeants.SelectMany(x => PartiesDuNom(x) is { } p ? p.Famille.Concat(p.Prenoms) : []).ToHashSet();
        if (connus.Count == 0) return null;
        foreach (var z in zones.Where(z => !z.Texte.Reconnue))
        {
            var mots = MotsDe(z.Texte, z.Debut, z.Fin);
            for (var i = 0; i < mots.Count; i++)
            {
                if (!Civilites.Contains(mots[i].Forme)) continue;
                var k = i + 1;
                while (k < mots.Count && k - i <= 4 && mots[k].Majuscule && !Borne(mots[k]) && Lies(z.Texte, mots[k - 1], mots[k])) k++;
                if (k - i < 3) continue;
                if (mots.Skip(i + 1).Take(k - i - 1).Any(m => connus.Contains(m.Forme))) return null;
                if (QualiteAutour(mots, z.Texte, i, k) is { Famille: not "associé unique" } q && !(seance && q.Famille == "président"))
                    return new NomEtranger(z, mots[i].Debut, mots[k - 1].Fin, q);
            }
        }
        return null;
    }

    /// <summary>
    /// Le signataire de <paramref name="quoi"/> est-il un dirigeant inscrit ? Conforme : un dirigeant (pas un commissaire aux comptes) nomme
    /// MOT A MOT dans une zone du signataire (<see cref="DirigeantsNommes"/>), la phrase citee retrouvee sur la page ; pour un proces-verbal,
    /// pas celui d'un autre exercice. Non conforme (a revoir, sans motif) : un autre nom, sur une contradiction nette (<see cref="Etranger"/>).
    /// Sinon « Je ne sais pas » : nom d'usage, initiale, representant d'une personne morale, bloc de signature sans nom.
    /// </summary>
    private static Lecture Signataire(DossierDca d, PiecesDuFlux lues, List<Zone> zones, string quoi, bool pv, string sansZone)
    {
        if (!d.Dirigeants.Any(Signe)) return NeSaitPas("aucun dirigeant inscrit au dossier : le signataire ne peut pas être comparé");
        if (zones.Count == 0) return NeSaitPas(sansZone);
        var (attendu, srcAttendu) = Inscrits(d);
        Lecture Garde(Lecture l, Source s, PieceFlux piece) => pv ? Garder(d, lues, piece, l, (s, piece)) : Garder(l, (s, piece));
        if (zones.SelectMany(z => DirigeantsNommes(d, z)).FirstOrDefault() is { } n)
        {
            var src = n.Zone.Texte.Source(n.Debut, n.Fin);
            return Garde(new Lecture(Verdict.Conforme, new Preuve($"« {n.Ecrit} » : {n.Dirigeant.Nom} ({n.Dirigeant.Fonction})", src, attendu, srcAttendu),
                                     $"{quoi} est signé(e) par un dirigeant inscrit, nommé mot à mot : « {n.Ecrit} » est {n.Dirigeant.Nom} ({n.Dirigeant.Fonction}) (« {n.Zone.Texte.Piece.Fichier} », page {n.Zone.Texte.Page.Numero})"),
                         src, n.Zone.Texte.Piece);
        }
        if (Etranger(d, zones, seance: pv) is { } e)
        {
            var src = e.Zone.Texte.Source(Math.Min(e.Debut, e.Qualite.Debut), Math.Max(e.Fin, e.Qualite.Fin));
            return Garder(new Lecture(Verdict.NonConforme, new Preuve($"« {e.Ecrit} » ({e.Qualite.Famille})", src, attendu, srcAttendu),
                                      $"{quoi} est signé(e) par « {e.Ecrit} » ({e.Qualite.Famille}), qui n'est pas un dirigeant inscrit au registre : dirigeant non inscrit, ou registre à mettre à jour -- à revoir"),
                          (src, e.Zone.Texte.Piece));
        }
        var z0 = zones[0];
        var extrait = z0.Texte.Plat[z0.Debut..Math.Min(z0.Fin, z0.Debut + 120)].Trim();
        return NeSaitPas($"aucun dirigeant inscrit ({attendu}) n'est nommé mot à mot là où signe {quoi} (« {extrait} », « {z0.Texte.Piece.Fichier} », page {z0.Texte.Page.Numero}) : nom d'usage, initiale, signature sans nom ou représentant d'une personne morale -- à vérifier");
    }

    /// <summary>verification_signataire_kbis : le signataire du proces-verbal, dans son bloc de signature (<see cref="BlocsDeSignature"/>).</summary>
    public static Lecture SignataireDuPv(DossierDca d, PiecesDuFlux lues)
        => Signataire(d, lues, BlocsDeSignature(lues), "le procès-verbal", pv: true,
                      "aucun bloc de signature lu après la dernière résolution du procès-verbal (« Certifié conforme », nom du signataire)");

    /// <summary>verification_identite_signataire : le signataire de la declaration de confidentialite (<see cref="LignesDuSignataire"/>).</summary>
    public static Lecture SignataireDeLaDeclaration(DossierDca d, PiecesDuFlux lues)
        => Signataire(d, lues, LignesDuSignataire(lues), "la déclaration de confidentialité", pv: false,
                      "aucune ligne du signataire lue dans la déclaration de confidentialité (« Identité et qualité du représentant légal signataire : … », « Représentée par … », « Je soussigné … »)");

    /// <summary>
    /// verification_qualite_signataire : la qualite ecrite a cote du nom d'un dirigeant inscrit, dans le bloc de signature du proces-verbal
    /// (<see cref="QualiteAutour"/>), est l'une de ses fonctions inscrites (meme famille : « Présidente » et « président du conseil
    /// d'administration » ; « La Gérance » et « gérant ») -- Conforme ; « associé unique » pour une societe inscrite a associe unique --
    /// Conforme (QuestionsDca). Une autre fonction, lue dans la couche texte, quand toutes les fonctions inscrites de la personne sont
    /// connues -- Non conforme (a revoir, sans motif) ; sauf « président » : il peut etre le president de seance. Aucune qualite ecrite a
    /// cote du nom, ou aucun dirigeant nomme : « Je ne sais pas ».
    /// </summary>
    public static Lecture QualiteDuSignataire(DossierDca d, PiecesDuFlux lues)
    {
        if (!d.Dirigeants.Any(Signe)) return NeSaitPas("aucun dirigeant inscrit au dossier : la qualité du signataire ne peut pas être comparée");
        var zones = BlocsDeSignature(lues);
        if (zones.Count == 0) return NeSaitPas("aucun bloc de signature lu après la dernière résolution du procès-verbal : la qualité du signataire n'est pas lue");
        var noms = zones.SelectMany(z => DirigeantsNommes(d, z)).ToList();
        if (noms.Count == 0) return NeSaitPas("aucun dirigeant inscrit n'est nommé mot à mot dans le bloc de signature du procès-verbal : la qualité n'est rattachée à personne");
        var srcInscrits = Inscrits(d).Source;
        List<string?> Fonctions(NomLu n) => [.. d.Dirigeants.Where(x => x.Nom == n.Dirigeant.Nom).Select(x => FamilleDeFonction(x.Fonction))];
        Source Citation(NomLu n) => n.Zone.Texte.Source(Math.Min(n.Debut, n.Qualite!.Debut), Math.Max(n.Fin, n.Qualite.Fin));
        foreach (var n in noms.Where(n => n.Qualite is not null))
        {
            var src = Citation(n);
            if (n.Qualite!.Famille == "associé unique")
            {
                if (d.Dossier?.AssocieUnique != true) continue;
                var srcAu = Source.DeChamp(d.ChampDossier("v2.INSCRIT_PM.INSPM_ASSOCIE_UNIQUE"));
                return Garder(d, lues, n.Zone.Texte.Piece, new Lecture(Verdict.Conforme, new Preuve($"associé unique : « {n.Ecrit} »", src, "associé unique", srcAu),
                                  $"« {n.Ecrit} » signe en associé unique ; la société est inscrite à associé unique"), (src, n.Zone.Texte.Piece));
            }
            if (Fonctions(n).Contains(n.Qualite.Famille))
                return Garder(d, lues, n.Zone.Texte.Piece, new Lecture(Verdict.Conforme, new Preuve($"{n.Qualite.Famille} : « {n.Ecrit} »", src, $"{n.Dirigeant.Nom} ({n.Dirigeant.Fonction})", srcInscrits),
                                  $"« {n.Ecrit} » signe en qualité de {n.Qualite.Famille}, sa fonction inscrite ({n.Dirigeant.Fonction})"), (src, n.Zone.Texte.Piece));
        }
        // « Le Président » sous un proces-verbal de SARL est le president de SEANCE (le gerant qui preside l'assemblee, flux 89012 de RIG_DEV,
        // valide) : un « président » lu ne contredit jamais une autre fonction inscrite.
        if (noms.FirstOrDefault(n => n.Qualite is { Famille: not ("associé unique" or "président") } && !n.Zone.Texte.Reconnue && Fonctions(n) is var f && f.All(x => x is not null)) is { } autre)
        {
            var src = Citation(autre);
            return Garder(new Lecture(Verdict.NonConforme, new Preuve($"{autre.Qualite!.Famille} : « {autre.Ecrit} »", src, $"{autre.Dirigeant.Nom} ({autre.Dirigeant.Fonction})", srcInscrits),
                                      $"« {autre.Ecrit} » signe en qualité de {autre.Qualite.Famille}, mais le registre l'inscrit {autre.Dirigeant.Fonction} -- à revoir"),
                          (src, autre.Zone.Texte.Piece));
        }
        var n0 = noms[0];
        return NeSaitPas($"« {n0.Ecrit} » ({n0.Dirigeant.Fonction} au registre) est nommé dans le bloc de signature, mais aucune qualité n'est écrite à côté de son nom (« Le Président », « , gérant »), ou elle n'est pas sûre -- à vérifier");
    }

    // --------------------------------------------------------------------------------------------------------------------------------
    // LA DECISION DE L'ASSOCIE UNIQUE (mention_associe_unique)
    // --------------------------------------------------------------------------------------------------------------------------------

    /// <summary>L'associe unique qui DECIDE : « Décisions (à caractère ordinaire) de l'associé unique », « Réunion de l'associé unique »,
    /// « votée / prise par l'associé unique », « L'actionnaire unique, après avoir…, approuve / décide / constate » (l'associe unique SUJET
    /// du verbe). Pas la seule forme de la societe (« Société à actionnaire unique », « SARL à associé unique » : flux 89082 et 89160 de
    /// RIG_DEV), ni une convocation (« Convocation de l'associée unique. La Présidente décide de convoquer… » : flux 89125).</summary>
    [GeneratedRegex(@"\b(?:decisions?|deliberations?|reunion)\b(?:\s+[a-z]+){0,3}?\s+(?:de\s+l'|du\s+)(?:associee?|actionnaire)\s+unique\b"
                    + @"|\bpar\s+l'(?:associee?|actionnaire)\s+unique\b"
                    + @"|\bl'(?:associee?|actionnaire)\s+unique\b(?:\s*,(?:[^.;]|(?<=\d)\.(?=\d)){0,200}?,)?\s+(?:decide|approuve|constate|prend\s+acte|statuant|arrete)\b")]
    private static partial Regex AssocieUniqueEcrit();

    /// <summary>
    /// La societe est inscrite a associe unique (la question ne se pose qu'alors : ControleIa.AvantLecture) ; le proces-verbal dit-il que
    /// l'associe unique decide (<see cref="AssocieUniqueEcrit"/>) ? Oui : Conforme, la phrase citee (pas sur un proces-verbal d'un autre
    /// exercice). Non : « Je ne sais pas », jamais Non conforme -- l'absence d'un mot n'est pas la preuve d'une assemblee d'associes.
    /// </summary>
    public static Lecture MentionAssocieUnique(DossierDca d, PiecesDuFlux lues)
    {
        var srcAu = Source.DeChamp(d.ChampDossier("v2.INSCRIT_PM.INSPM_ASSOCIE_UNIQUE"));
        foreach (var t in PagesDuPv(lues).SelectMany(p => p))
            if (AssocieUniqueEcrit().Match(t.Norme) is { Success: true } m)
            {
                var src = t.Source(m.Index, m.Index + m.Length);
                return Garder(d, lues, t.Piece, new Lecture(Verdict.Conforme, new Preuve("décision de l'associé unique", src, "une société à associé unique, approuvée par décision de l'associé unique", srcAu),
                                  $"le procès-verbal nomme l'associé unique (« {t.Piece.Fichier} », page {t.Page.Numero}) ; la société est inscrite à associé unique"), (src, t.Piece));
            }
        return NeSaitPas("le procès-verbal ne nomme pas l'associé unique (« décisions de l'associé unique », « l'associé unique décide ») : assemblée d'associés, ou formulation inconnue -- à vérifier");
    }
}
