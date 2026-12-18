using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace RigV3.Serveur.Socle.AnalyseDepots;

/// <summary>
/// LE CLASSEMENT D'UNE PIECE d'un DCA dematerialise (lot 2 du plan-d1e0a60a) : ce qu'elle porte (bilan actif, bilan passif, compte de
/// resultat, annexe, proces-verbal d'affectation, declaration de confidentialite, rapport du commissaire aux comptes, tableau des cinq
/// exercices, inventaire, autre) et SUR QUELLES PAGES, chaque fois avec la phrase de la page qui l'a fait reconnaitre (<see cref="Reperage"/>).
///
/// Dans l'ordre :
///   1. CE QUE LE NOM ANNONCE (<see cref="AnnonceDuNom"/>) : le code PJ_xxx que l'INPI met en tete du fichier
///      (« PJ_232-422669146-bilan_compte_de_resultat_et_annexes.pdf », prefixes NEW- et REMOVED- des regularisations), sinon la colonne
///      v2.DEMAT_DCA.DMTDCA_NOM_FICHIER* qui declare ce fichier (« 1-Bilan Complet.pdf » assemble par RIG v2), sinon les mots du nom.
///      Les codes sont ceux releves sur le partage INTEGRATION_BILANS_DEMAT$ le 2026-12-18 (7 254 fichiers du greffe 3801, 35 codes).
///   2. CE QUE LE TEXTE MONTRE (<see cref="Detecter"/>) : les TITRES de chaque page (« BILAN - ACTIF », « N° 2052 ... COMPTE DE RESULTAT »,
///      « DECISIONS DE L'ASSOCIE UNIQUE », « DECLARATION DE CONFIDENTIALITE »...), releves sur les pieces de la copie de dev (greffe 9995).
///      Un titre est une ligne courte qui COMMENCE par les mots attendus : « Annexe au bilan et au compte de resultat » est une annexe, pas un
///      compte de resultat ; « Annexe 1-5 a l'article A.123-61-1 » (le formulaire de la declaration de confidentialite) n'est pas une annexe.
///      Les INDICES (une ligne « ACTIF » sur une page qui parle d'immobilisations...) ne font que CONFIRMER ce que le nom annonce.
///   3. LE CROISEMENT : une nature annoncee ET lue sur une page est SURE (reperage sans doute, sur chaque page ou elle est lue) ; annoncee mais
///      lue nulle part (scan, titre absent), elle est gardee avec un DOUTE, sur la page 1, la phrase etant le nom du fichier ; lue dans une piece
///      dont le nom annonce autre chose (un « compte de resultat » dans la liste d'un document de synthese), elle est gardee avec un DOUTE.
///      Une piece retiree (REMOVED-) ne prouve rien : tous ses reperages portent un doute. Rien n'annonce ni ne montre de nature connue :
///      « Autre », avec un doute (piece non classee).
/// Le classement ne lit que le texte deja extrait (LecturePdf) : aucune piece ne quitte le serveur.
/// </summary>
public static partial class ClassementPieces
{
    /// <summary>
    /// Ce que le NOM d'une piece annonce : ses natures, leur libelle, d'ou vient l'annonce (« code PJ_232 », « v2.DEMAT_DCA.DMTDCA_NOM_FICHIER »,
    /// « nom du fichier »). <see cref="Assemblage"/> : un fichier que RIG v2 assemble a partir des pieces du depot (« 1-Bilan Complet.pdf ») et
    /// qui peut tout porter. <see cref="Retiree"/> : piece retiree par une regularisation (prefixe REMOVED-).
    /// </summary>
    public sealed record Annonce(IReadOnlyList<NaturePiece> Natures, string Libelle, string Origine, bool Assemblage = false, bool Retiree = false)
    {
        public bool SeulementAutre => Natures.All(n => n == NaturePiece.Autre);
        public override string ToString() => $"{Origine} : {Libelle}";
    }

    /// <summary>Ce que le texte d'une page montre : la nature, la ligne de la page (telle quelle) et la force du signe (titre ou indice).</summary>
    public sealed record Detection(NaturePiece Nature, string Phrase, bool Titre);

    private const NaturePiece BA = NaturePiece.BilanActif, BP = NaturePiece.BilanPassif, CR = NaturePiece.CompteResultat, AN = NaturePiece.Annexe,
                              DC = NaturePiece.DeclarationConfidentialite, BS = NaturePiece.BilanSimplifie, CS = NaturePiece.CompteResultatSimplifie,
                              CAC = NaturePiece.RapportCommissaireComptes, AF = NaturePiece.AffectationResultat, RG = NaturePiece.RapportGestion,
                              T5 = NaturePiece.TableauCinqExercices, INV = NaturePiece.Inventaire, AU = NaturePiece.Autre;

    /// <summary>Les natures des comptes annuels eux-memes : un titre de l'une dans une piece qui en annonce une autre n'est pas un doute
    /// (un « bilan et compte de resultat » peut porter le tableau des cinq exercices).</summary>
    private static readonly HashSet<NaturePiece> Comptes = [BA, BP, CR, AN, BS, CS, T5, INV];

    /// <summary>
    /// Les codes PJ_xxx des pieces jointes INPI, releves sur le partage (libelle INPI en minuscules, tel que dans le nom de fichier). Un code
    /// absent de cette table n'annonce rien par lui-meme : les mots de son libelle sont lus comme un nom de fichier.
    /// </summary>
    public static IReadOnlyDictionary<int, (NaturePiece[] Natures, string Libelle)> CodesPj { get; } = new Dictionary<int, (NaturePiece[], string)>
    {
        [11] = ([AU], "pièce d'identité (carte nationale d'identité)"),
        [12] = ([AU], "pièce d'identité (passeport)"),
        [14] = ([AU], "pièce d'identité (carte de séjour)"),
        [15] = ([AU], "pièce d'identité (carte de résident)"),
        [213] = ([AU], "pièce d'identité de substitution"),
        [51] = ([AU], "pouvoir du mandataire"),
        [95] = ([AU], "reçu de paiement"),
        [99] = ([AU], "document de synthèse du dépôt (guichet unique)"),
        [115] = ([AU], "document de synthèse signé (guichet unique)"),
        [102] = ([BA, BP], "bilan actif et passif"),
        [103] = ([CR], "compte de résultat"),
        [104] = ([AN], "annexe aux comptes annuels"),
        [105] = ([INV], "dépôt de l'inventaire"),
        [106] = ([AF], "proposition d'affectation du résultat"),
        [107] = ([AF], "résolution d'affectation"),
        [108] = ([AF], "délibération de l'assemblée ou décision de l'associé unique"),
        [109] = ([RG], "rapport de gestion"),
        [110] = ([RG], "rapport de gouvernance"),
        [125] = ([RG], "rapport de gestion du groupe"),
        [128] = ([T5], "tableau des résultats des cinq derniers exercices"),
        [129] = ([CAC], "rapport du commissaire aux comptes sur les comptes annuels"),
        [131] = ([CAC], "rapport du commissaire aux comptes sur le rapport de gouvernance"),
        [144] = ([AU], "comptes combinés"),
        [146] = ([DC], "déclaration de confidentialité"),
        [147] = ([DC], "déclaration de publicité simplifiée"),
        [148] = ([DC], "déclaration de confidentialité du rapport du commissaire aux comptes"),
        [149] = ([DC], "déclaration de confidentialité du compte de résultat"),
        [151] = ([CS], "compte de résultat de publication simplifiée"),
        [154] = ([BS], "bilan de publication simplifiée"),
        [231] = ([BA, BP, CR], "bilan et compte de résultat"),
        [232] = ([BA, BP, CR, AN], "bilan, compte de résultat et annexes"),
        [233] = ([BA, BP, AN], "bilan et annexes"),
        [234] = ([BS, AN], "bilan simplifié et annexes"),
        [235] = ([CAC], "rapport du commissaire aux comptes"),
        [236] = ([AF], "procès-verbal d'assemblée : proposition et résolution d'affectation du résultat votée"),
    };

    /// <summary>Le code PJ_xxx d'un nom de fichier INPI, ses prefixes de regularisation (NEW-, REMOVED-) et son libelle.</summary>
    [GeneratedRegex(@"^(?:(?<etat>NEW|REMOVED)-)?PJ_(?<code>\d{1,4})-(?:\d+-)?(?<libelle>.*?)(?:\.[A-Za-z0-9]{1,5})?$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex NomInpi();

    /// <summary>
    /// Ce que le nom de <paramref name="fichier"/> annonce : son code PJ_xxx, sinon la colonne de v2.DEMAT_DCA qui le declare
    /// (<paramref name="declares"/>), sinon les mots de son nom. Null : le nom n'annonce rien.
    /// </summary>
    public static Annonce? AnnonceDuNom(string fichier, IReadOnlyList<FichierDeclare> declares)
    {
        var nom = Path.GetFileName(fichier);
        if (NomInpi().Match(nom) is { Success: true } m)
        {
            var retiree = m.Groups["etat"].Value.Equals("REMOVED", StringComparison.OrdinalIgnoreCase);
            var code = int.Parse(m.Groups["code"].Value, CultureInfo.InvariantCulture);
            if (CodesPj.TryGetValue(code, out var connu))
                return new Annonce(connu.Natures, connu.Libelle, $"code PJ_{code}", Retiree: retiree);
            if (ParMots(m.Groups["libelle"].Value) is { } parLibelle)
                return parLibelle with { Origine = $"libellé du code PJ_{code} (code inconnu)", Retiree = retiree };
            return retiree ? new Annonce([AU], "pièce retirée", $"code PJ_{code} (code inconnu)", Retiree: true) : null;
        }
        if (declares.FirstOrDefault(d => Path.GetFileName(d.Nom).Equals(nom, StringComparison.OrdinalIgnoreCase)) is { } declare
            && ParColonne(declare, nom) is { } parColonne)
            return parColonne;
        return ParMots(Path.GetFileNameWithoutExtension(nom));
    }

    /// <summary>La colonne de v2.DEMAT_DCA qui declare un fichier dit ce qu'il est (FluxDca.ColonnesFichiers).</summary>
    private static Annonce? ParColonne(FichierDeclare declare, string nom)
    {
        var origine = $"v2.DEMAT_DCA.{declare.Colonne}";
        return declare.Colonne switch
        {
            // Les comptes que RIG v2 assemble (« 1-Bilan Complet.pdf », « 1-Bilan Annuel.pdf ») : les mots du nom precisent ce qu'ils portent.
            "DMTDCA_NOM_FICHIER" => (ParMots(Path.GetFileNameWithoutExtension(nom)) is { SeulementAutre: false } mots ? mots : new Annonce([BA, BP], "comptes annuels", origine))
                                    with { Origine = origine, Assemblage = true },
            "DMTDCA_NOM_FICHIER_DECLA_CONFI" => new Annonce([DC], "déclaration de confidentialité", origine),
            "DMTDCA_NOM_FICHIER_RESULTAT_CONFI" => new Annonce([CR], "compte de résultat confidentiel", origine),
            "DMTDCA_NOM_FICHIER_PRESENTATION_SIMPLIFIEE" => new Annonce([BS], "présentation simplifiée", origine, Assemblage: true),
            "DMTDCA_NOM_FICHIER_RAPPORT_CAC" => new Annonce([CAC], "rapport du commissaire aux comptes", origine),
            "DMTDCA_NOM_FICHIER_BORDEREAU_MANDATAIRE" => new Annonce([AU], "bordereau du mandataire / document de synthèse", origine),
            _ => null,
        };
    }

    /// <summary>Ce que les MOTS d'un nom de fichier (ou d'un libelle de code inconnu) annoncent. Null : rien de reconnu.</summary>
    internal static Annonce? ParMots(string nom)
    {
        var n = Normaliser(nom.Replace('_', ' ').Replace('-', ' '));
        Annonce A(string libelle, params NaturePiece[] natures) => new(natures, libelle, "nom du fichier");
        if (n.Contains("declaration de confidentialite", StringComparison.Ordinal) || n.Contains("declaration de publicite", StringComparison.Ordinal))
            return A("déclaration de confidentialité", DC);
        if (Regex.IsMatch(n, @"\brapport\b.*\b(cac|commissaires? aux comptes)\b")) return A("rapport du commissaire aux comptes", CAC);
        if (Regex.IsMatch(n, @"\brapport (annuel )?de gestion\b|\bgouvernance\b")) return A("rapport de gestion", RG);
        if (Regex.IsMatch(n, @"\b(proces verbal|pv|affectation|deliberation|decisions? de l ?associe)\b")) return A("procès-verbal / affectation du résultat", AF);
        if (Regex.IsMatch(n, @"\b(5|cinq) derniers exercices\b")) return A("tableau des cinq derniers exercices", T5);
        if (Regex.IsMatch(n, @"\binventaire\b")) return A("inventaire", INV);
        if (Regex.IsMatch(n, @"\b(synthese|recu de paiement|identite|passeport|carte de sejour|carte de resident|pouvoir)\b")) return A("pièce administrative", AU);

        var natures = new List<NaturePiece>();
        if (Regex.IsMatch(n, @"\bbilan (de publication )?simplifie")) natures.Add(BS);
        else if (Regex.IsMatch(n, @"\bbilan\b")) natures.AddRange([BA, BP]);
        if (Regex.IsMatch(n, @"\bcompte de resultat (de publication )?simplifie")) natures.Add(CS);
        else if (Regex.IsMatch(n, @"\bcomptes? de resultat\b") || Regex.IsMatch(n, @"\bbilan complet\b")) natures.Add(CR);
        if (Regex.IsMatch(n, @"\bannexes?\b") || Regex.IsMatch(n, @"\bbilan complet\b")) natures.Add(AN);
        return natures.Count == 0 ? null : A(Regex.Replace(nom.Trim(), @"^\d+\s*-\s*", ""), [.. natures.Distinct()]);
    }

    // --------------------------------------------------------------------------------------------------------------------------------
    // LE TEXTE
    // --------------------------------------------------------------------------------------------------------------------------------

    /// <summary>Une ligne de titre au-dela de cette longueur (normalisee) est une phrase, pas un titre.</summary>
    private const int LongueurTitre = 150;

    /// <summary>Un signe : sur une ligne (normalisee, numerotation retiree), et parfois avec une condition sur la page entiere.</summary>
    private sealed record Motif(NaturePiece[] Natures, Regex Ligne, bool Titre, Func<string, bool>? Page = null);

    private static Regex R(string motif) => new(motif, RegexOptions.CultureInvariant | RegexOptions.Compiled);

    /// <summary>« N° 2050 », « DGFiP N° 2052 - SD », « cerfa 2033-A » : les formulaires de la liasse fiscale.</summary>
    private const string Formulaire = @"(?:\bn\s*°|\bno\b|\bdgfip\b|\bcerfa\b)\D{0,20}";

    private static readonly Motif[] Motifs =
    [
        // Les etats de synthese (liasse fiscale 2050-2057 ou presentation libre).
        new([BS], R(@"^bilan de publication simplifiee|^bilan\b.{0,40}\bpresentation simplifiee"), true),
        new([CS], R(@"^compte de resultat de publication simplifiee|^compte de resultat\b.{0,40}\bpresentation simplifiee"), true),
        new([BA, BP], R(@"^bilan simplifie\b(?!.{0,40}publication)|" + Formulaire + @"\b2033\s*-?\s*a\b"), true),
        // « Bilan (actif, passif), compte de resultat et annexes » (document de synthese du guichet unique) est une enumeration, pas un titre.
        new([BA], R(@"\bbilan\s*[-–—:(]?\s*actif\b(?!\s*[,/])|" + Formulaire + @"\b2050\b"), true),
        new([BP], R(@"\bbilan\s*[-–—:(]?\s*passif\b|" + Formulaire + @"\b2051\b"), true),
        new([CR], R(@"^(?:detail\s+(?:du\s+)?)?compte de resultat\b(?!\s+de publication)(?!.{0,40}presentation simplifiee)|" + Formulaire + @"\b(?:205[23]|2033\s*-?\s*b)\b"), true),
        // Mesure sur la copie de dev : « Dispense d'annexes (L123-16-1) : : Oui » (formulaire du guichet unique) et « methodes comptables
        // retenues pour la reconnaissance... » (phrase coupee d'un rapport du commissaire) ne sont pas des titres d'annexe.
        new([AN], R(@"^annexes?(?:\s*$|\s*[-–]\s|\s*\(suite\)|\s+(?:aux?|des|du)\s+(?:comptes|bilan|etats))|^regles et methodes comptables|"
                    + @"^principes et methodes comptables\b|^(?:principes|methodes) comptables(?:\s+generaux)?\s*$|"
                    + @"^etat des (?:immobilisations|amortissements|provisions|echeances)|^faits (?:caracteristiques|significatifs|marquants) de l'exercice|"
                    + @"^informations relatives (?:aux postes )?(?:au|du) bilan|" + Formulaire + @"\b205[4-7]\b"), true),
        new([T5], R(@"(?:resultats?|tableau)\b.{0,50}\b(?:5|cinq) derniers exercices"), true),
        new([INV], R(@"^(?:liste d'|etat de l'|etat d'|depot de l')?inventaire\b"), true),
        // Les autres pieces du depot.
        new([DC], R(@"^declaration de (?:confidentialite|publicite simplifiee|presentation simplifiee)\b"), true),
        new([CAC], R(@"^rapports?\s+(?:general\s+|special\s+)?(?:du|des|de)\s+(?:co-?)?commissaires?\s+aux\s+comptes\b"), true),
        new([RG], R(@"^rapport (?:annuel )?de gestion\b|^rapport (?:sur le )?gouvernement d'entreprise|^rapport de gouvernance\b"), true),
        new([AF], R(@"^(?:extrait\s+(?:du|des)\s+)?proces[\s-]*verba(?:l|ux)\b|^(?:extrait\s+des?\s+)?decisions?\s+(?:\S+\s+){0,4}de l'associe unique|"
                    + @"^(?:proposition (?:de la resolution )?d'|resolution d'|projet d')?affectation (?:du|des) resultats?\b|"
                    + @"^assemblee generale (?:ordinaire|mixte|annuelle|extraordinaire)|^deliberations? de l'assemblee|"
                    + @"^(?:premiere|deuxieme|troisieme|quatrieme|cinquieme|sixieme|septieme|huitieme|neuvieme|dixieme|unique) resolution\b"), true),
        // Les indices : ils ne font que confirmer une nature que le nom annonce. Les lignes des formulaires 2050 (actif) et 2051 (passif)
        // quand leur titre est dessine et non ecrit (PJ_233 de la copie de dev : « Frais d'etablissement * », « avant repartition »), avec
        // des mots que l'annexe n'a pas sur la meme page : « Frais d'etablissement » est aussi dans son tableau des amortissements
        // (PJ_232-401908961, page 4, piece sans bilan), pas « Disponibilites » ; « Capital social ou individuel » est aussi dans la variation
        // des capitaux propres, pas « Emprunts ». fix-ok: faux bilan actif mesure sur la copie de dev (annexe seule, ligne d'amortissements).
        new([BA], R(@"^actif(?:\s+immobilise)?$|^frais d'etablissement\b|^capital souscrit non appele\b"), false,
            p => p.Contains("immobilisations", StringComparison.Ordinal) && p.Contains("disponibilites", StringComparison.Ordinal)),
        new([BP], R(@"^passif\b|^capital social ou individuel\b|^avant repartition$"), false,
            p => p.Contains("emprunts", StringComparison.Ordinal) && (p.Contains("capitaux propres", StringComparison.Ordinal) || p.Contains("reserve legale", StringComparison.Ordinal))),
        new([CR], R(@"^(?:total des )?produits d'exploitation\b|^chiffres? d'affaires nets?\b|^ventes de marchandises\b"), false,
            p => p.Contains("charges d'exploitation", StringComparison.Ordinal) && p.Contains("produits d'exploitation", StringComparison.Ordinal)),
        new([AN], R(@"^tableau des (?:immobilisations|amortissements|depreciations|provisions)\b|^etat des creances\b|^creances et dettes$|"
                    + @"^engagements financiers\b|^(?:charges a payer|produits a recevoir|charges constatees d'avance)$"), false),
        new([AF], R(@"\baffectation (?:du|des) resultats?\b"), false),
        new([DC], R(@"ne seront pas rendus? publics?|\bconfidentialite\b"), false),
        new([CAC], R(@"\bcommissaires? aux comptes\b"), false),
        new([RG], R(@"\brapport de gestion\b"), false),
        new([INV], R(@"\binventaire\b"), false),
    ];

    /// <summary>
    /// Ce que le texte d'une page montre : pour chaque nature, la PREMIERE ligne qui la fait reconnaitre, telle quelle (une phrase de la page,
    /// recopiable comme preuve). Un titre l'emporte sur un indice.
    /// </summary>
    public static IReadOnlyList<Detection> Detecter(string texte)
    {
        var lignes = texte.Split('\n').Select(l => l.Trim()).Where(l => l.Length > 0).ToList();
        var page = Normaliser(texte);
        var trouvees = new Dictionary<NaturePiece, Detection>();
        foreach (var brute in lignes)
        {
            var ligne = SansNumero(Normaliser(brute));
            if (ligne.Length == 0 || ligne.Length > LongueurTitre) continue;
            foreach (var m in Motifs)
            {
                if (!m.Ligne.IsMatch(ligne) || (m.Page is { } condition && !condition(page))) continue;
                foreach (var n in m.Natures)
                    if (!trouvees.TryGetValue(n, out var deja) || (!deja.Titre && m.Titre))
                        trouvees[n] = new Detection(n, Phrase(brute), m.Titre);
            }
        }
        return [.. trouvees.Values];
    }

    /// <summary>
    /// Le classement d'une piece lue : ses reperages (nature, page, phrase, doute), dans l'ordre des pages, un par nature et par page. Une
    /// piece sans page (illisible) n'a pas de reperage : sa raison d'illisibilite suffit.
    /// </summary>
    public static IReadOnlyList<Reperage> Classer(string fichier, IReadOnlyList<PagePiece> pages, IReadOnlyList<FichierDeclare> declares)
    {
        var lues = pages.Where(p => !p.SansTexte).ToList();
        if (pages.Count == 0) return [];
        var annonce = AnnonceDuNom(fichier, declares);
        var retiree = annonce?.Retiree == true ? "pièce retirée du dépôt (préfixe REMOVED-)" : null;
        var reperages = new List<Reperage>();
        void Ajouter(NaturePiece n, int page, string phrase, string? doute)
        {
            doute = retiree is null ? doute : doute is null ? retiree : $"{retiree} ; {doute}";
            var i = reperages.FindIndex(r => r.Nature == n && r.Page == page);
            if (i < 0) reperages.Add(new Reperage(n, page, phrase, doute));
            else if (!reperages[i].Sur && doute is null) reperages[i] = new Reperage(n, page, phrase, null);
        }

        foreach (var p in lues)
            foreach (var d in Detecter(p.Texte))
            {
                if (annonce is null || annonce.SeulementAutre)
                {
                    // Rien d'annonce : un titre suffit. Une piece annoncee « autre » (synthese, identite...) qui montre un titre : un doute.
                    if (d.Titre) Ajouter(d.Nature, p.Numero, d.Phrase, annonce is null ? null : $"le texte le montre, mais le nom annonce : {annonce}");
                    continue;
                }
                // Annoncee par le nom : un titre ou un simple indice la confirme sur cette page.
                if (annonce.Natures.Contains(d.Nature)) Ajouter(d.Nature, p.Numero, d.Phrase, null);
                else if (d.Titre && (annonce.Assemblage || (Comptes.Contains(d.Nature) && annonce.Natures.Any(Comptes.Contains))))
                    Ajouter(d.Nature, p.Numero, d.Phrase, null);
                else if (d.Titre) Ajouter(d.Nature, p.Numero, d.Phrase, $"le texte le montre, mais le nom annonce : {annonce}");
                // Une nature annoncee confirmee par une nature voisine lue sur la page (un bilan simplifie se lit « bilan actif »).
                foreach (var a in annonce.Natures.Where(a => a != d.Nature && Confirme(a, d.Nature)))
                    Ajouter(a, p.Numero, d.Phrase, null);
            }

        if (annonce is not null)
        {
            var sansTexte = lues.Count == 0 ? " ; aucune page n'a de texte (scan ?)" : "";
            foreach (var a in annonce.Natures.Where(a => !reperages.Any(r => r.Nature == a && r.Sur)))
                Ajouter(a, pages[0].Numero, $"nom du fichier : {Path.GetFileName(fichier)}",
                        a == AU ? $"classé par le nom du fichier seul ({annonce})"
                                : $"annoncé par le nom du fichier seul ({annonce}) : aucune page n'en porte le titre{sansTexte}");
        }
        else if (reperages.Count == 0)
        {
            Ajouter(AU, pages[0].Numero, $"nom du fichier : {Path.GetFileName(fichier)}",
                    lues.Count == 0 ? "pièce non classée : ni code PJ, ni nom déclaré, et aucune page n'a de texte (scan ?)"
                                    : "pièce non classée : ni code PJ, ni nom déclaré, ni titre reconnu dans le texte");
        }
        return [.. reperages.OrderBy(r => r.Page).ThenBy(r => r.Sur ? 0 : 1)];
    }

    /// <summary>Une nature ANNONCEE est confirmee par une nature voisine lue sur la page.</summary>
    private static bool Confirme(NaturePiece annoncee, NaturePiece lue) => (annoncee, lue) switch
    {
        (BS, BA or BP) => true,   // le bilan de publication simplifiee porte ses tableaux actif et passif
        (CS, CR) => true,         // le compte de resultat simplifie se titre « compte de resultat »
        _ => false,
    };

    // --------------------------------------------------------------------------------------------------------------------------------
    // NORMALISATION
    // --------------------------------------------------------------------------------------------------------------------------------

    /// <summary>Minuscules, sans accents, apostrophes droites, espaces insecables et suites d'espaces ramenes a une espace.</summary>
    public static string Normaliser(string s)
    {
        var d = s.Replace('’', '\'').Replace('‘', '\'').Replace('`', '\'').Replace('´', '\'').Replace("œ", "oe").Replace("Œ", "OE")
                 .ToLowerInvariant().Normalize(NormalizationForm.FormD);
        var sb = new StringBuilder(d.Length);
        var espace = false;
        foreach (var c in d)
        {
            if (CharUnicodeInfo.GetUnicodeCategory(c) == UnicodeCategory.NonSpacingMark) continue;
            if (char.IsWhiteSpace(c)) { espace = sb.Length > 0; continue; }
            if (espace) { sb.Append(' '); espace = false; }
            sb.Append(c);
        }
        return sb.ToString();
    }

    /// <summary>La numerotation et les puces en tete de ligne (« 1 BILAN - ACTIF », « 2.1 Informations », « • PROPOSITION »).</summary>
    [GeneratedRegex(@"^(?:[•·▪●◦\-–—*>]\s*)*(?:(?:\d{1,3}(?:[.)]\d{1,3})*[.)°]?|[ivx]{1,4}[.)]|[a-h][.)])\s+)?(?:[•·▪●◦\-–—*>]\s*)*")]
    private static partial Regex Numero();

    private static string SansNumero(string ligne) => Numero().Replace(ligne, "", 1).Trim();

    /// <summary>La phrase de preuve : la ligne de la page telle quelle, coupee a 200 caracteres (elle reste un extrait exact de la page).</summary>
    private static string Phrase(string ligne) => ligne.Length <= 200 ? ligne : ligne[..200];
}
