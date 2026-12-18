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
    public static bool Lit(string idControle) => idControle is QuestionsDca.ResolutionApprouvee or QuestionsDca.DateLieuSignature;

    /// <summary>Les regles sur valeurs (ReglesDca.SurValeurs) que le code tranche lui-meme : il lit les DEUX montants.</summary>
    public static bool TrancheSurValeurs(string idControle) => idControle is ReglesDca.ResultatBilanPv;

    /// <summary>La lecture par le code du controle <paramref name="idControle"/> (<see cref="Lit"/> ou <see cref="TrancheSurValeurs"/>).
    /// Ne leve pas pour un texte imprevu : il rend « Je ne sais pas ».</summary>
    public static Lecture Trancher(string idControle, DossierDca d, PiecesDuFlux lues) => idControle switch
    {
        QuestionsDca.ResolutionApprouvee => ResolutionVotee(d, lues),
        QuestionsDca.DateLieuSignature => DateEtLieu(d, lues),
        ReglesDca.ResultatBilanPv => ResultatBilanPv(d, lues),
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

    /// <summary>Un verdict tranche ne sort que si chaque phrase citee est retrouvee sur sa page ; sinon « Je ne sais pas ».</summary>
    private static Lecture Garder(Lecture l, params (Source? Source, PieceFlux? Piece)[] citees)
    {
        if (!l.Tranche) return l;
        foreach (var (s, p) in citees)
            if (s is { Piece: not null } && (p is null || !Verifiee(s, p)))
                return new Lecture(Verdict.JeNeSaisPas, null, $"la phrase citée n'est pas retrouvée sur la page {s.Page} de « {s.Piece} » : rien n'est conclu");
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
}
