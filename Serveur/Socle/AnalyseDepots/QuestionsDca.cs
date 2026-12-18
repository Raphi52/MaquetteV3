using System.Globalization;
using System.Text.Json;

namespace RigV3.Serveur.Socle.AnalyseDepots;

/// <summary>
/// LE CATALOGUE DES CONTROLES DE LECTURE (etage 2) D'UN DCA DEMATERIALISE (lot 3 du plan-d1e0a60a ; cadrage : docs/analyse-dca/cadrage.md).
/// Ce que ni la base ni le classement des pieces ne disent, et qu'il faut LIRE sur une page : chaque controle pose UNE question FERMEE a la
/// lecture IA sur UNE piece (ControleIa, Modele.cs), et c'est le CODE qui juge la reponse (signataire compare aux dirigeants de la base, date
/// comparee a la cloture et au depot, titre du rapport). L'IA ne juge jamais ; elle cite la page et la phrase, que GardeCitation verifie.
///
/// LES CONTROLES (ids de RIG v2 quand ils existaient, D:\RigApplication\Source\Outils\DLL\RigServiceWeb\IADca.cs:36-134) :
///   - presence_signature, verification_date_lieu_signature, verification_signataire_kbis, verification_qualite_signataire : le proces-verbal
///     d'approbation (ou la decision de l'associe unique) est signe, date et situe (C. com. R.223-24 pour la SARL, R.225-106 pour la SA),
///     par un dirigeant inscrit, dans sa qualite inscrite ;
///   - presence_resolution_approuvee : la resolution d'affectation du resultat est VOTEE, pas seulement proposee (C. com. L.232-22, L.232-23) ;
///   - mention_associe_unique : une societe a associe unique (v2.INSCRIT_PM.INSPM_ASSOCIE_UNIQUE) approuve par decision de l'associe unique ;
///   - signature_declaration_confidentialite (id nouveau : RIG v2 n'en avait pas) : la declaration de confidentialite est signee ;
///     verification_identite_signataire (lot 11 ; RIG v2 : « Identité trouvée : … L'identité nominative du signataire est présente », sur
///     PJ_149) : son signataire est nomme, et le code le compare aux dirigeants inscrits (comme verification_signataire_kbis) ;
///   - verification_type_rapport, presence_signature_cac : le rapport du commissaire aux comptes est celui sur les comptes annuels, et signe.
/// LE MONTANT DU RESULTAT dans le proces-verbal n'est pas ici : c'est la lecture resultat_affectation de ReglesDca.LecturesValeurs, que le
/// code compare au resultat du bilan (ReglesDca.RegleResultat, valeur_bilan_vs_pvag) -- decision du lot 1, une seule comparaison.
///
/// UNE SIGNATURE MANUSCRITE NE SE LIT PAS DANS LE TEXTE d'un PDF (c'est une image) : une page sans mention de signature rend « Je ne sais
/// pas », jamais « Non conforme ». Un signataire absent des dirigeants est une alerte a revoir (president de seance, associe), pas un motif
/// de reclamation.
///
/// LE CONTRAT DE REPONSE (<see cref="Consigne"/>, <see cref="LireReponse"/>) : UN objet JSON strict, {"reponse", "page", "citation",
/// "valeur"} ou {"je_ne_sais_pas": true, "raison"} ; tout autre chose est « réponse IA illisible ». Il vaut aussi pour les questions de
/// valeurs du lot 1 (ReglesDca.LecturesValeurs) : le lecteur (LecteurIa.cs) le pose a chaque question.
/// </summary>
public static class QuestionsDca
{
    /// <summary>Le regroupement « Signature » de RIG v2 (IADca.eTypeRegroupement).</summary>
    public const string ThemeSignature = "Signature";

    public const string PresenceSignature = "presence_signature", DateLieuSignature = "verification_date_lieu_signature",
                        Signataire = "verification_signataire_kbis", QualiteSignataire = "verification_qualite_signataire",
                        ResolutionApprouvee = "presence_resolution_approuvee", AssocieUnique = "mention_associe_unique",
                        SignatureDeclaration = "signature_declaration_confidentialite", TypeRapportCac = "verification_type_rapport",
                        SignatureCac = "presence_signature_cac", IdentiteSignataireDeclaration = "verification_identite_signataire";

    internal static readonly Source LoiProcesVerbal =
        Source.DeChamp("code de commerce, R.223-24 (SARL) et R.225-106 (SA) : le procès-verbal indique la date et le lieu de la réunion et il est signé");
    private static readonly Source LoiDepot =
        Source.DeChamp("code de commerce, L.232-22 (SARL) et L.232-23 (SA) : sont déposés la résolution d'affectation votée et le rapport des commissaires aux comptes sur les comptes annuels");

    /// <summary>Les controles de lecture, dans l'ordre ou ils s'affichent. MoteurAnalyse les recoit en parametre.</summary>
    public static IReadOnlyList<ControleIa> Controles { get; } =
    [
        new(PresenceSignature, "Signature du procès-verbal d'approbation", ThemeSignature, NaturePiece.AffectationResultat,
            new QuestionIa(PresenceSignature,
                "Le procès-verbal d'approbation des comptes (ou la décision de l'associé unique) porte-t-il une signature écrite dans le texte : " +
                "une mention de signature (« signé », « lu et approuvé », signature électronique) ou le nom et la qualité du signataire sous la " +
                "formule finale ? « reponse » : oui ou non. Citez la mention de signature (pour « non » : la dernière phrase du document). " +
                "Une signature visible seulement en image ne se lit pas dans le texte : ce n'est pas un « non ».", FormeReponse.OuiNon),
            null, (r, d) => Signature(r, "le procès-verbal", LoiProcesVerbal)),

        new(DateLieuSignature, "Date et lieu du procès-verbal", ThemeSignature, NaturePiece.AffectationResultat,
            new QuestionIa(DateLieuSignature,
                "À quelle date et en quel lieu s'est tenue l'assemblée (ou a été prise la décision de l'associé unique) qui approuve les comptes ? " +
                "« valeur » : la date, au format jj/mm/aaaa ; « reponse » : le lieu (la ville) tel qu'il est écrit, ou « aucun » si aucun lieu n'est " +
                "écrit. Citez la phrase qui porte la date et le lieu.", FormeReponse.Date),
            "Le procès-verbal d'approbation des comptes doit indiquer la date et le lieu de l'assemblée, tenue après la clôture de l'exercice.",
            DateEtLieu),

        new(Signataire, "Signataire inscrit au registre", ThemeSignature, NaturePiece.AffectationResultat,
            new QuestionIa(Signataire,
                "Qui signe le procès-verbal (ou la décision) d'approbation des comptes ? S'il y a plusieurs signataires, celui qui préside ou qui " +
                "représente la société. « valeur » et « reponse » : son nom et son prénom (ou la dénomination d'une société signataire) recopiés " +
                "tels qu'ils sont écrits, sans la qualité. Citez la phrase qui le nomme.", FormeReponse.Texte),
            null, SignataireInscrit),

        new(QualiteSignataire, "Qualité du signataire", ThemeSignature, NaturePiece.AffectationResultat,
            new QuestionIa(QualiteSignataire,
                "En quelle qualité le signataire du procès-verbal (ou de la décision) d'approbation des comptes signe-t-il (président, gérant, " +
                "directeur général, associé unique...) ? « valeur » : la qualité recopiée telle qu'elle est écrite ; « reponse » : le nom du " +
                "signataire tel qu'il est écrit. Citez la phrase qui porte la qualité et le nom.", FormeReponse.Texte),
            null, Qualite),

        new(ResolutionApprouvee, "Résolution d'affectation du résultat votée", ReglesDca.ThemePieces, NaturePiece.AffectationResultat,
            new QuestionIa(ResolutionApprouvee,
                "La résolution qui AFFECTE le résultat de l'exercice a-t-elle été ADOPTÉE (votée, approuvée, décidée par l'associé unique), et non " +
                "seulement proposée dans un rapport ou un projet de résolution ? « reponse » : oui ou non. Citez la phrase du vote ou de la décision " +
                "(pour « non » : la phrase de la proposition).", FormeReponse.OuiNon),
            "Le procès-verbal ne comporte pas la résolution d'affectation du résultat votée par l'assemblée (ou la décision de l'associé unique) (articles L.232-22 et L.232-23 du code de commerce).",
            (r, d) => r.Reponse == "oui"
                ? new Jugement(Verdict.Conforme, "résolution d'affectation votée", LoiDepot, "la résolution d'affectation du résultat est votée")
                : new Jugement(Verdict.NonConforme, "résolution d'affectation votée", LoiDepot, "l'affectation du résultat n'est que proposée : aucune résolution votée n'est lue")),

        new(AssocieUnique, "Décision de l'associé unique", ReglesDca.ThemePieces, NaturePiece.AffectationResultat,
            new QuestionIa(AssocieUnique,
                "Le document indique-t-il que les comptes sont approuvés par l'ASSOCIÉ UNIQUE (« décision de l'associé unique », « l'associé unique, " +
                "après avoir pris connaissance... ») ? « reponse » : oui ou non. Citez la phrase (pour « non » : celle qui dit qui approuve).", FormeReponse.OuiNon),
            null,
            (r, d) =>
            {
                var src = Source.DeChamp(d.ChampDossier("v2.INSCRIT_PM.INSPM_ASSOCIE_UNIQUE"));
                return r.Reponse == "oui"
                    ? new Jugement(Verdict.Conforme, "décision de l'associé unique", src, "les comptes sont approuvés par l'associé unique")
                    : new Jugement(Verdict.NonConforme, "décision de l'associé unique", src,
                                   "société à associé unique au registre, mais le document ne mentionne pas l'associé unique (assemblée ? associés entrés depuis ?) -- à revoir");
            },
            d => d.Dossier is not { } dossier
                ? new SansLecture(Verdict.JeNeSaisPas, null, "aucun dossier RCS rattaché : le nombre d'associés est inconnu")
                : dossier.AssocieUnique ? null
                : new SansLecture(Verdict.SansObjet, new Preuve("plusieurs associés", Source.DeChamp(d.ChampDossier("v2.INSCRIT_PM.INSPM_ASSOCIE_UNIQUE")),
                                  "une société à associé unique", Source.DeChamp(d.ChampDossier("v2.INSCRIT_PM.INSPM_ASSOCIE_UNIQUE"))),
                                  "la société n'est pas inscrite à associé unique")),

        new(SignatureDeclaration, "Signature de la déclaration de confidentialité", ReglesDca.ThemeConfidentialite, NaturePiece.DeclarationConfidentialite,
            new QuestionIa(SignatureDeclaration,
                "La déclaration de confidentialité porte-t-elle une signature écrite dans le texte : une mention de signature (« signé », signature " +
                "électronique) ou le nom et la qualité du représentant légal qui la signe ? « reponse » : oui ou non. Citez la mention (pour « non » : " +
                "la dernière phrase de la déclaration). Une signature visible seulement en image ne se lit pas dans le texte : ce n'est pas un « non ».",
                FormeReponse.OuiNon),
            null, (r, d) => Signature(r, "la déclaration de confidentialité", ReglesDca.AttenduDeclaration(d).Source),
            d => SiAttendue(ReglesDca.AttenduDeclaration(d), "la déclaration de confidentialité")),

        new(IdentiteSignataireDeclaration, "Signataire de la déclaration de confidentialité", ReglesDca.ThemeConfidentialite, NaturePiece.DeclarationConfidentialite,
            new QuestionIa(IdentiteSignataireDeclaration,
                "Qui signe la déclaration de confidentialité au nom de la société (son représentant légal) ? « valeur » et « reponse » : son nom et " +
                "son prénom recopiés tels qu'ils sont écrits, sans la qualité. Citez la phrase qui le nomme (« Représentée par… », « Signé par… », " +
                "le nom sous la formule finale).", FormeReponse.Texte),
            null, SignataireInscrit, d => SiAttendue(ReglesDca.AttenduDeclaration(d), "la déclaration de confidentialité")),

        new(TypeRapportCac, "Rapport du commissaire aux comptes sur les comptes annuels", ReglesDca.ThemePieces, NaturePiece.RapportCommissaireComptes,
            new QuestionIa(TypeRapportCac,
                "Quel est le TITRE du rapport du commissaire aux comptes contenu dans cette pièce (par exemple « Rapport du commissaire aux comptes " +
                "sur les comptes annuels », « Rapport spécial sur les conventions réglementées ») ? « valeur » et « reponse » : le titre recopié tel " +
                "qu'il est écrit. Citez la phrase du titre.", FormeReponse.Texte),
            "Le rapport du commissaire aux comptes déposé n'est pas son rapport sur les comptes annuels (article L.232-22 ou L.232-23 du code de commerce).",
            TypeRapport, d => SiAttendue(ReglesDca.AttenduRapportCac(d), "le rapport du commissaire aux comptes")),

        new(SignatureCac, "Signature du commissaire aux comptes", ThemeSignature, NaturePiece.RapportCommissaireComptes,
            new QuestionIa(SignatureCac,
                "Le rapport du commissaire aux comptes porte-t-il une signature écrite dans le texte : le nom du commissaire ou du cabinet sous la " +
                "formule finale (« Fait à ..., le ... », « Le commissaire aux comptes »), ou une mention de signature ? « reponse » : oui ou non. " +
                "Citez la mention (pour « non » : la dernière phrase du rapport). Une signature visible seulement en image ne se lit pas dans le " +
                "texte : ce n'est pas un « non ».", FormeReponse.OuiNon),
            null, (r, d) => Signature(r, "le rapport du commissaire aux comptes", ReglesDca.AttenduRapportCac(d).Source),
            d => SiAttendue(ReglesDca.AttenduRapportCac(d), "le rapport du commissaire aux comptes")),
    ];

    // --------------------------------------------------------------------------------------------------------------------------------
    // LES JUGEMENTS (le code, jamais l'IA)
    // --------------------------------------------------------------------------------------------------------------------------------

    /// <summary>Une signature lue : oui = Conforme. Non = « Je ne sais pas » : une signature manuscrite est une image, absente du texte.
    /// <paramref name="pourquoi"/> : ce qui exige la piece signee (la loi pour le proces-verbal, la base pour la declaration et le rapport).</summary>
    private static Jugement Signature(ReponseIa r, string quoi, Source pourquoi)
        => r.Reponse == "oui"
            ? new Jugement(Verdict.Conforme, "signé(e)", pourquoi, $"{quoi} porte une mention de signature")
            : new Jugement(Verdict.JeNeSaisPas, "signé(e)", pourquoi,
                           $"aucune mention de signature dans le texte de {quoi} : une signature manuscrite (image) ne se lit pas -- à vérifier sur la pièce");

    /// <summary>Un controle de piece qui ne s'applique que si la piece est attendue (memes regles que sa presence, ReglesDca).</summary>
    private static SansLecture? SiAttendue(ReglesDca.Attente attente, string libelle)
        => attente.Attendue ? null
         : new SansLecture(Verdict.SansObjet, new Preuve(attente.Pourquoi, attente.Source, $"{libelle} non exigé(e)", attente.Source), attente.Pourquoi);

    /// <summary>La date de l'assemblee : apres la cloture, au plus tard le jour du flux ; et un lieu ecrit dans la phrase citee.</summary>
    private static Jugement DateEtLieu(ReponseIa r, DossierDca d)
    {
        var (cloture, srcCloture) = d.Cloture();
        var depot = d.Flux.DateCreation?.Date;
        var attendu = cloture is { } c
            ? $"une assemblée tenue après la clôture du {Jour(c)}{(depot is { } dp ? $" et au plus tard le {Jour(dp)} (flux reçu)" : "")}, lieu indiqué"
            : "une assemblée tenue après la clôture de l'exercice, lieu indiqué";
        Jugement J(Verdict v, string raison) => new(v, attendu, srcCloture, raison);

        if (!DateTime.TryParseExact(r.Valeur, "dd/MM/yyyy", CultureInfo.InvariantCulture, DateTimeStyles.None, out var date))
            return J(Verdict.JeNeSaisPas, "date de l'assemblée non lue");
        var lieu = (r.Reponse ?? "").Trim();
        if (lieu.Length == 0 || GardeCitation.Mots(lieu) is ["aucun" or "aucune" or "non"])
            return J(Verdict.NonConforme, $"assemblée du {Jour(date)} : aucun lieu n'est indiqué");
        if (!GardeCitation.MotsDans(lieu, r.Citation ?? ""))
            return J(Verdict.JeNeSaisPas, $"le lieu « {lieu} » ne se lit pas dans la phrase citée");
        if (cloture is not { } clo) return J(Verdict.JeNeSaisPas, $"assemblée du {Jour(date)} à {lieu} : date de clôture inconnue, rien à comparer");
        if (date < clo) return J(Verdict.NonConforme, $"assemblée du {Jour(date)}, AVANT la clôture de l'exercice ({Jour(clo)})");
        if (depot is { } dep && date > dep) return J(Verdict.NonConforme, $"assemblée du {Jour(date)}, APRÈS la réception du flux ({Jour(dep)})");
        var tard = date > clo.AddMonths(6) ? " -- plus de six mois après la clôture (C. com. L.223-26, L.225-100 : prorogation par le tribunal ?)" : "";
        return J(Verdict.Conforme, $"assemblée du {Jour(date)} à {lieu}, après la clôture du {Jour(clo)}{tard}");
    }

    /// <summary>Le signataire lu est-il un dirigeant inscrit ? Comparaison des noms par le code (sans accents, casse, civilite ni forme).</summary>
    private static Jugement SignataireInscrit(ReponseIa r, DossierDca d)
    {
        var (attendu, src) = Dirigeants(d);
        var lu = r.Valeur ?? r.Reponse ?? "";
        if (d.Dirigeants.Count == 0) return new Jugement(Verdict.JeNeSaisPas, attendu, src, "aucun dirigeant inscrit au dossier : le signataire ne peut pas être comparé");
        return d.Dirigeants.FirstOrDefault(x => MemeNom(lu, x.Nom)) is { } dirigeant
            ? new Jugement(Verdict.Conforme, attendu, src, $"« {lu} » est un dirigeant inscrit : {dirigeant.Nom} ({dirigeant.Fonction})")
            : new Jugement(Verdict.NonConforme, attendu, src,
                           $"« {lu} » n'est pas un dirigeant inscrit au registre (président de séance, associé, dirigeant non inscrit ?) -- à revoir");
    }

    /// <summary>La qualite lue est-elle la fonction inscrite du signataire ? L'associe unique signe sa decision sans etre dirigeant.</summary>
    private static Jugement Qualite(ReponseIa r, DossierDca d)
    {
        var (attendu, src) = Dirigeants(d);
        var qualite = r.Valeur ?? "";
        var mots = MotsFonction(qualite);
        var brut = GardeCitation.Mots(qualite);
        if (brut.Any(m => m.StartsWith("associ", StringComparison.Ordinal)) && brut.Any(m => m.StartsWith("uniq", StringComparison.Ordinal)))
        {
            var srcAu = Source.DeChamp(d.ChampDossier("v2.INSCRIT_PM.INSPM_ASSOCIE_UNIQUE"));
            return d.Dossier?.AssocieUnique == true
                ? new Jugement(Verdict.Conforme, "associé unique", srcAu, "l'associé unique signe sa décision ; la société est inscrite à associé unique")
                : new Jugement(Verdict.NonConforme, "associé unique", srcAu, "le signataire se dit associé unique, la société n'est pas inscrite à associé unique -- à revoir");
        }
        if (d.Dirigeants.Count == 0) return new Jugement(Verdict.JeNeSaisPas, attendu, src, "aucun dirigeant inscrit au dossier : la qualité ne peut pas être comparée");
        if (mots.Count == 0) return new Jugement(Verdict.JeNeSaisPas, attendu, src, "qualité du signataire non lue");
        // Le nom n'est pris que s'il est dans la phrase citee ; sinon la qualite est comparee a celle de tous les dirigeants.
        var nom = r.Reponse ?? "";
        var designes = GardeCitation.MotsDans(nom, r.Citation ?? "") ? d.Dirigeants.Where(x => MemeNom(nom, x.Nom)).ToList() : [];
        var candidats = designes.Count > 0 ? designes : d.Dirigeants;
        if (candidats.FirstOrDefault(x => MemeFonction(mots, x.Fonction)) is { } dirigeant)
            return new Jugement(Verdict.Conforme, attendu, src, $"« {qualite} » est la fonction inscrite de {dirigeant.Nom} ({dirigeant.Fonction})");
        return new Jugement(Verdict.NonConforme, attendu, src,
                            designes.Count > 0
                                ? $"« {qualite} » n'est pas la fonction inscrite de {string.Join(", ", designes.Select(x => $"{x.Nom} ({x.Fonction})"))} -- à revoir"
                                : $"« {qualite} » n'est la fonction inscrite d'aucun dirigeant -- à revoir");
    }

    /// <summary>Le titre lu est-il celui du rapport sur les comptes annuels ? Le code classe le titre recopie, pas l'IA.</summary>
    private static Jugement TypeRapport(ReponseIa r, DossierDca d)
    {
        var titre = r.Valeur ?? r.Reponse ?? "";
        var mots = GardeCitation.Mots(titre);
        bool A(params string[] suite) => Enumerable.Range(0, Math.Max(0, mots.Count - suite.Length + 1)).Any(i => suite.Select((m, k) => mots[i + k] == m).All(x => x));
        const string attendu = "le rapport du commissaire aux comptes sur les comptes annuels";
        if (A("special") || A("conventions", "reglementees") || A("comptes", "consolides"))
            return new Jugement(Verdict.NonConforme, attendu, LoiDepot, $"« {titre} » n'est pas le rapport sur les comptes annuels");
        if (A("comptes", "annuels"))
            return new Jugement(Verdict.Conforme, attendu, LoiDepot, $"« {titre} » est le rapport sur les comptes annuels");
        return new Jugement(Verdict.JeNeSaisPas, attendu, LoiDepot, $"titre « {titre} » : le rapport sur les comptes annuels n'est pas reconnu -- à vérifier sur la pièce");
    }

    // --------------------------------------------------------------------------------------------------------------------------------
    // NOMS ET FONCTIONS
    // --------------------------------------------------------------------------------------------------------------------------------

    private static readonly HashSet<string> Civilites = ["M", "MR", "MME", "MLLE", "MONSIEUR", "MADAME", "MADEMOISELLE", "ME", "MAITRE", "DR", "DOCTEUR"];

    private static (string Attendu, Source Source) Dirigeants(DossierDca d)
        => (d.Dirigeants.Count == 0 ? "aucun dirigeant inscrit" : string.Join(" ; ", d.Dirigeants.Select(x => $"{x.Nom} ({x.Fonction})")),
            Source.DeChamp(d.ChampDossier("v2.DIRIGEANT / DIRIGEANT_PP / DIRIGEANT_PM (dirigeants non supprimés)")));

    /// <summary>
    /// Le nom lu designe-t-il ce dirigeant ? Chaque mot du nom lu (sans civilite) est un mot du dirigeant, une initiale valant le mot qui
    /// commence par elle, et son premier mot (le nom de famille, ou le premier mot de la denomination) est lu. « Jean DUPONT », « M. J.
    /// Dupont » designent « DUPONT Jean » ; « Paul DUPONT » non.
    /// </summary>
    public static bool MemeNom(string lu, string dirigeant)
    {
        var l = ReglesDca.NomCompare(lu).Split(' ', StringSplitOptions.RemoveEmptyEntries).Where(m => !Civilites.Contains(m)).ToList();
        var dm = ReglesDca.NomCompare(dirigeant).Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (l.Count == 0 || dm.Length == 0) return false;
        var tous = l.All(m => dm.Contains(m) || (m.Length == 1 && dm.Any(x => x.StartsWith(m, StringComparison.Ordinal))));
        return tous && l.Contains(dm[0]);
    }

    private static readonly HashSet<string> MotsVides = ["de", "du", "des", "la", "le", "les", "l", "d", "et", "en", "sa", "son", "qualite", "societe", "sas", "sarl"];

    /// <summary>Les mots significatifs d'une fonction, ramenes a une racine (« Présidente » et « président » : « presid »).</summary>
    private static List<string> MotsFonction(string fonction)
        => [.. GardeCitation.Mots(fonction).Where(m => !MotsVides.Contains(m)).Select(Racine)];

    private static string Racine(string mot)
    {
        foreach (var fin in new[] { "ente", "ent", "ante", "ant", "es", "e", "s" })
            if (mot.Length > fin.Length + 3 && mot.EndsWith(fin, StringComparison.Ordinal)) return mot[..^fin.Length];
        return mot;
    }

    /// <summary>La qualite lue et la fonction inscrite se recouvrent : les mots de l'une sont tous dans l'autre (« Président » et
    /// « Président de la société » ; « Gérante » et « Gérant »).</summary>
    private static bool MemeFonction(List<string> lue, string inscrite)
    {
        var f = MotsFonction(inscrite);
        return f.Count > 0 && lue.Count > 0 && (f.All(lue.Contains) || lue.All(f.Contains));
    }

    private static string Jour(DateTime d) => d.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture);

    // --------------------------------------------------------------------------------------------------------------------------------
    // LE CONTRAT DE REPONSE
    // --------------------------------------------------------------------------------------------------------------------------------

    /// <summary>La consigne commune a toute question, pour une reponse de la forme <paramref name="forme"/> : UN objet JSON strict.</summary>
    public static string Consigne(FormeReponse forme)
    {
        var selonForme = forme switch
        {
            FormeReponse.OuiNon => "- « reponse » vaut \"oui\" ou \"non\" ; « valeur » vaut null.",
            FormeReponse.Montant => "- « valeur » est le montant en euros, chiffres seuls avec la virgule décimale, signe moins pour une perte (ex. \"-12345,67\") ; " +
                                    "il doit se lire dans la citation. « reponse » le reprend.",
            FormeReponse.Date => "- « valeur » est la date au format jj/mm/aaaa ; elle doit se lire dans la citation.",
            _ => "- « valeur » est le texte demandé, recopié de la citation ; chacun de ses mots doit s'y lire. « reponse » le reprend, sauf consigne contraire de la question.",
        };
        return string.Join('\n',
            "Vous lisez UNE pièce d'un dépôt de comptes annuels, page par page. Vous répondez à UNE question fermée, d'après le texte de ces pages SEULEMENT.",
            "Répondez par UN SEUL objet JSON, sans texte autour :",
            "{\"reponse\": \"...\", \"page\": <numéro de la page où se lit la réponse>, \"citation\": \"<phrase recopiée MOT POUR MOT de cette page>\", \"valeur\": ...}",
            "ou, si la réponse n'est pas écrite dans ces pages ou n'y est pas certaine :",
            "{\"je_ne_sais_pas\": true, \"raison\": \"<pourquoi, en une phrase>\"}",
            "Règles :",
            $"- la citation est recopiée exactement d'UNE seule page, celle de « page », sans la reformuler ni la couper par « ... » ; de {GardeCitation.LettresMin} à {GardeCitation.CaracteresMax} caractères ;",
            "- n'inventez rien : une citation qui ne se retrouve pas sur la page désignée est rejetée, et la réponse avec elle ;",
            selonForme);
    }

    private static readonly JsonDocumentOptions Strict = new() { AllowTrailingCommas = false, CommentHandling = JsonCommentHandling.Disallow, MaxDepth = 8 };

    /// <summary>
    /// La reponse de la lecture IA lue selon le contrat : UN objet JSON (un bloc ```json``` autour est tolere, rien d'autre), soit
    /// {"je_ne_sais_pas": true, "raison"}, soit {"reponse", "page", "citation", "valeur"} dont la forme est verifiee (oui/non, montant,
    /// date jj/mm/aaaa, texte) et la valeur normalisee (montant « 12345.67 », date « 15/03/2025 »). Tout ecart rend « réponse IA
    /// illisible » avec ce qui manque -- jamais le contenu lu, qui peut porter des noms. Ne verifie pas la citation : c'est GardeCitation.
    /// </summary>
    public static ReponseIa LireReponse(string? contenu, FormeReponse forme)
    {
        static ReponseIa Illisible(string pourquoi) => ReponseIa.JeNeSaisPas($"réponse IA illisible : {pourquoi}");
        var t = (contenu ?? "").Trim();
        if (t.StartsWith("```", StringComparison.Ordinal))
        {
            var debut = t.IndexOf('\n');
            t = debut < 0 || !t.EndsWith("```", StringComparison.Ordinal) || t.Length < debut + 4 ? "" : t[(debut + 1)..^3].Trim();
        }
        if (t.Length == 0) return Illisible("réponse vide");
        JsonDocument doc;
        try { doc = JsonDocument.Parse(t, Strict); }
        catch (JsonException ex) { return Illisible($"JSON attendu (ligne {ex.LineNumber + 1}, position {ex.BytePositionInLine + 1})"); }
        using (doc)
        {
            var o = doc.RootElement;
            if (o.ValueKind != JsonValueKind.Object) return Illisible("un objet JSON est attendu");
            if (o.TryGetProperty("je_ne_sais_pas", out var jnsp) && (jnsp.ValueKind == JsonValueKind.True || (jnsp.ValueKind == JsonValueKind.String && jnsp.GetString() is "true" or "oui")))
            {
                var raison = Texte(o, "raison") is { Length: > 0 } r ? (r.Length > 200 ? r[..200] + "…" : r) : "raison non donnée";
                return ReponseIa.JeNeSaisPas($"la lecture IA ne sait pas : {raison}");
            }
            var reponse = Texte(o, "reponse");
            var citation = Texte(o, "citation");
            var valeur = Texte(o, "valeur");
            var page = Entier(o, "page");
            if (page is not > 0) return Illisible("champ « page » absent ou non entier positif");
            if (string.IsNullOrWhiteSpace(citation)) return Illisible("champ « citation » absent ou vide");
            switch (forme)
            {
                case FormeReponse.OuiNon:
                    var oui = GardeCitation.Mots(reponse ?? "") switch { ["oui"] => "oui", ["non"] => "non", _ => null };
                    if (oui is null) return Illisible("« reponse » doit valoir oui ou non");
                    return ReponseIa.Trouvee(oui, page.Value, citation!);
                case FormeReponse.Montant:
                    if (ReglesDca.LireMontant(valeur ?? reponse) is not { } montant) return Illisible("« valeur » n'est pas un montant");
                    var m = Math.Round(montant, 2).ToString("0.##", CultureInfo.InvariantCulture);
                    return ReponseIa.Trouvee(string.IsNullOrWhiteSpace(reponse) ? m : reponse!, page.Value, citation!, m);
                case FormeReponse.Date:
                    if (!DateTime.TryParseExact((valeur ?? "").Trim(), ["dd/MM/yyyy", "d/M/yyyy", "yyyy-MM-dd"], CultureInfo.InvariantCulture, DateTimeStyles.None, out var date))
                        return Illisible("« valeur » n'est pas une date jj/mm/aaaa");
                    var jour = date.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture);
                    return ReponseIa.Trouvee(string.IsNullOrWhiteSpace(reponse) ? jour : reponse!, page.Value, citation!, jour);
                default:
                    var texte = string.IsNullOrWhiteSpace(valeur) ? reponse : valeur;
                    if (string.IsNullOrWhiteSpace(texte)) return Illisible("« valeur » et « reponse » vides");
                    return ReponseIa.Trouvee(string.IsNullOrWhiteSpace(reponse) ? texte! : reponse!, page.Value, citation!, texte!.Trim());
            }
        }
    }

    /// <summary>Un champ entier (un nombre entier, ou une chaine de chiffres) ; null sinon.</summary>
    private static int? Entier(JsonElement o, string nom)
    {
        if (!o.TryGetProperty(nom, out var v)) return null;
        if (v.ValueKind == JsonValueKind.Number && v.TryGetInt32(out var n)) return n;
        if (v.ValueKind == JsonValueKind.String && int.TryParse(v.GetString(), NumberStyles.None, CultureInfo.InvariantCulture, out var s)) return s;
        return null;
    }

    /// <summary>Un champ texte (une chaine, ou un nombre recopie tel quel) ; null s'il manque ou vaut null.</summary>
    private static string? Texte(JsonElement o, string nom)
        => !o.TryGetProperty(nom, out var v) ? null
         : v.ValueKind switch
         {
             JsonValueKind.String => v.GetString()?.Trim(),
             JsonValueKind.Number => v.GetRawText(),
             _ => null,
         };
}
