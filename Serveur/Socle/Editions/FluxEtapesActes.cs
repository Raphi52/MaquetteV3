using System.Globalization;
using RigV3.Serveur.Socle.EcransGeneres;

namespace RigV3.Serveur.Socle.Editions;

/// <summary>
/// LES ETAPES DES ACTES JUDICIAIRES (conv-3072, 22/12/2026) : ce que lisent les courriers et ordonnances les plus demandes que la V3 ne fabriquait pas -- la
/// decision et ses signataires, les juges de l'instance, l'instance principale, les frais de l'affaire, la creance contestee, le calendrier, la publicite
/// au journal d'annonces, l'annonce au BODACC, les chiffres de la PC, le changement de juge. Suite de <see cref="ExtractionJudiciaire"/>, memes regles : chaque
/// ULT portee de sa definition M_ULT relue dans RIG_DEV le 22/12/2026 (processus 1566, 1580, 1581, 1592, 1594, 1597, 1599, 1778) et, pour celles que
/// RIG v2 calcule dans une classe (« Bin Ult Dot Net »), de cette classe, nommee sur place.
/// </summary>
internal sealed partial class ExtractionJudiciaire
{
    /// <summary>L'entite que designe la source de l'edition (son identifiant ou son NUMERO_SOURCE, selon le genre), sinon la tete de branche : deux editions d'une
    /// meme demande ont chacune leur source, DOSSIER_DEMANDE n'en garde qu'une. <paramref name="lecture"/> rend l'identifiant que designe @s.</summary>
    public async Task<int?> SourceAsync(string lecture, string tete, params string[] entites)
    {
        if (entites.Contains(Edition.EntiteSource, StringComparer.OrdinalIgnoreCase) && Edition.IdSource.Length > 0
            && await Scalaire(lecture, ("@s", Edition.IdSource)) is int id)
            return id;
        return Tete(tete);
    }

    /// <summary>Un entier lu : l'instance d'une decision, la PC d'une instance… quand la demande ne la nomme pas.</summary>
    public async Task<int?> EntierAsync(string sql, int? id) => id is int i ? await Scalaire(sql, ("@id", i)) as int? : null;

    // ------------------------------------------------------------------------------------------------------------- DECISIONS

    private const string ColonnesDecision = """
        SELECT d.Id AS DCJDC_ID_DCJDC, d.NumeroRepertoire AS DCJDC_NUM_REPERTOIRE, d.DateDecision AS DCJDC_DATE, d.DatePrevue AS DCJDC_DATE_PREVUE, d.Contradictoire AS DCJDC_CONTRADICTOIRE, d.Ressort AS DCJDC_RESSORT, d.TypeDecision AS DCJDC_TYPE_DECISION,
               d.APieceNumerisee AS DCJDC_AVEC_PIECE_NUMERISE, d.NaturePiece AS DCJDC_NATURE_DOC_GED, d.TypeDeposant AS DCJDC_TYPE_DEPOSANT_GED, d.IdDeposant AS DCJDC_ID_DEPOSANT_GED, d.NomDeposant AS DCJDC_NOM_DEPOSANT_GED,
               d.IdGreffierAssermente AS DCJDC_ID_GRASS, g.Civilite, g.Prenom, g.Nom, g.Statut, d.IdJuge AS DCJDC_ID_JUG, j.Civilite AS JUG_CIVILITE, j.Prenom AS JUG_PRENOM, j.Patronyme AS JUG_NOM, j.Statut AS JUG_STATUT,
               t.TexteLoi AS R_TYPEDECISI_TEXTE_LOI, i.DateSaisine AS INSTN_DATE_SAISINE_GREFFE
        FROM pcol.Decision AS d LEFT JOIN pcol.Instance AS i ON i.Id = d.IdInstance LEFT JOIN pcol.Juge AS j ON j.Id = d.IdJuge LEFT JOIN ref.GreffierAssermente AS g ON g.Id = d.IdGreffierAssermente
        LEFT JOIN pcol.TypeDecision AS t ON t.Code = d.TypeDecision
        """;

    /// <summary>Les ULT d'une decision, communes a « décision judiciaire » et a « Premiere Decision ». Sans juge : « * » et « juge » (valeurs initiales de M_ULT) ; sans
    /// greffier : « * » et « greffier ».</summary>
    private async Task DecisionAsync(FluxXml.Noeud op, Dictionary<string, object?>? d)
    {
        var date = T(d, "DCJDC_DATE");
        var type = T(d, "DCJDC_TYPE_DECISION");
        var statutGreffier = T(d, "Statut");
        var statutJuge = T(d, "JUG_STATUT");
        op.Ult("n° minute", T(d, "DCJDC_NUM_REPERTOIRE")).Ult("date décision", date).Ult("date prévue", T(d, "DCJDC_DATE_PREVUE"))
          .Ult("Contradictoire", await Reference("CONTRADICTOIRE", "CONTRADICT", T(d, "DCJDC_CONTRADICTOIRE")))
          .Ult("Ressort", await Reference("RESSORT", "RESSORT", T(d, "DCJDC_RESSORT")))
          .Ult("date ou date prévue", date.Length > 0 ? date : T(d, "DCJDC_DATE_PREVUE")).Ult("type décision", type)
          .Ult("type décision dev", await Reference("TYPE_DECISION", "TYPEDECISI", type))
          .Ult("type décision exhaustif edition", await Reference("TYPE_DECISION", "TYPEDECISI", type, "EXHAUSTIF_EDIT"))
          .Ult("type décision texte de loi", T(d, "R_TYPEDECISI_TEXTE_LOI")).Ult("nom juridiction", "")
          .Ult("Id greffier decision", T(d, "DCJDC_ID_GRASS")).Ult("CiviliteGreffier", T(d, "Civilite")).Ult("CiviliteDevGreffier", await Reference("CIVILITE", "CIVILITE", T(d, "Civilite")))
          .Ult("PrenomGreffier", T(d, "Prenom")).Ult("NomGreffier", T(d, "Nom") is { Length: > 0 } ng ? ng : "*").Ult("NomGreffierSignature", T(d, "Nom")).Ult("CodeStatutGreffier", statutGreffier)
          .Ult("LibStatutGreffier", statutGreffier.Length > 0 ? await Reference("STATUT", "STATUT", statutGreffier) : "greffier")
          .Ult("LibStatutGreffierSignature", statutGreffier.Length > 0 ? await Reference("STATUT", "STATUT", statutGreffier) : "greffier")
          .Ult("Id juge decision", T(d, "DCJDC_ID_JUG")).Ult("CiviliteJuge", T(d, "JUG_CIVILITE")).Ult("CiviliteDevJuge", await Reference("CIVILITE", "CIVILITE", T(d, "JUG_CIVILITE")))
          .Ult("PrenomJuge", T(d, "JUG_PRENOM")).Ult("NomJuge", T(d, "JUG_NOM") is { Length: > 0 } nj ? nj : "*").Ult("CodeStatutJuge", statutJuge)
          .Ult("LibStatutJuge", statutJuge.Length > 0 ? await Reference("STATUT", "STATUT", statutJuge) : "juge");
    }

    /// <summary>Etape « décision judiciaire » d'EDIT_DJ (2W) : la decision de l'edition, sa piece numerisee (code-barre et codes carres de debut et de fin), son
    /// deposant et la mention de delegation du president (classe ULT_DELEG_PTMC : un juge dont le statut n'est ni
    /// president ni vice-president, R_STATUT_PRESIDENT_OU_VICE : PDT, PTC, VPR dans RIG_DEV).</summary>
    public async Task DecisionDeLEditionAsync(int? idDecision)
    {
        var etape = Flux.Etape("décision judiciaire");
        if (idDecision is not int id || await Ligne(ColonnesDecision + " WHERE d.Id = @d", ("@d", id)) is not { } d) return;
        var op = etape.Operation("décision judiciaire").Ult("2W decision_judiciaire", T(d, "DCJDC_ID_DCJDC"));
        await DecisionAsync(op, d);
        var delegation = "";
        if (d["DCJDC_ID_JUG"] is int && T(d, "JUG_STATUT") is not ("PDT" or "PTC" or "VPR"))
            delegation = " par délégation du Président du " + FluxModelesHtml.Texte(await Scalaire("""
                SELECT t.NomTribunalMinuscule FROM ref.Greffe AS g JOIN ref.TypeGreffe AS t ON t.Code = g.TypeGreffe WHERE g.Code = @c
                """, ("@c", await CodeGreffeAsync()))).ToLower(FluxModelesHtml.Fr).Replace("economique", "économique", StringComparison.Ordinal);
        var piece = T(d, "DCJDC_AVEC_PIECE_NUMERISE");
        var numero = id.ToString(CultureInfo.InvariantCulture);
        op.Ult("Cout IP", await CoutIpAsync(d));
        await DemandeAuTresorAsync(op, id);
        op.Ult("par délégation du président", delegation).Ult("avec pièce numérisée", piece).Ult("nature doc", T(d, "DCJDC_NATURE_DOC_GED"))
          .Ult("type deposant", T(d, "DCJDC_TYPE_DEPOSANT_GED")).Ult("id deposant GED", T(d, "DCJDC_ID_DEPOSANT_GED"))
          .Ult("nom deposant", await NomDeposantAsync(T(d, "DCJDC_TYPE_DEPOSANT_GED"), T(d, "DCJDC_ID_DEPOSANT_GED"), T(d, "DCJDC_NOM_DEPOSANT_GED")))
          .Ult("code barre", piece == "1" ? "*JUDD" + numero.PadLeft(9, '0') + "*" : "")
          .Ult("code DataMatrixDebut", piece == "1" ? "JUDO" + numero : "").Ult("code DataMatrixFin", piece == "1" ? "END/" + numero : "");
    }

    /// <summary>« MontantDemandeTresor » : ce que l'ordonnance demande au Tresor (fac.LigneDemandeTresor), le symbole de la monnaie du greffe a la suite. « MontantLettreDemandeTresor » (classe
    /// ULT_MNTLETTRE) l'ecrit en lettres ; la production en serie des ordonnances (OTPG) ne joue pas cette classe et laisse le montant en chiffres (RIG_DEV, 4434626 et 4434749).</summary>
    private async Task DemandeAuTresorAsync(FluxXml.Noeud op, int idDecision)
    {
        if (await Ligne("SELECT TOP (1) TotalDemande FROM fac.LigneDemandeTresor WHERE IdDecision = @d", ("@d", idDecision)) is not { } o || o["TotalDemande"] is not { } total) return;
        var montant = Convert.ToDecimal(total, CultureInfo.InvariantCulture);
        var symbole = FluxModelesHtml.Texte(await Scalaire("SELECT m.Symbole FROM ref.Greffe AS g JOIN ref.Monnaie AS m ON m.Code = g.Monnaie WHERE g.Code = @c", ("@c", await CodeGreffeAsync())));
        var chiffres = montant.ToString("#,##0.00", CultureInfo.InvariantCulture).Replace(',', ' ').Replace('.', ',') + (symbole.Length > 0 ? " " + symbole : "");
        var enSerie = FluxModelesHtml.Texte(await Scalaire("SELECT CodeFonction FROM rcs.DemandeLiee WHERE Id = @d", ("@d", Edition.IdDemande ?? 0))) == "OTPG";
        op.Ult("MontantDemandeTresor", chiffres).Ult("MontantLettreDemandeTresor", enSerie ? chiffres : NombreEnLettres.Euros(montant).Trim('*', ' '));
    }

    /// <summary>« Cout IP » (DecisionJudiciaire.CoutIP) : le tarif d'une injonction sur requete, a la date de saisine de l'instance.</summary>
    private async Task<string> CoutIpAsync(Dictionary<string, object?> decision)
        => EnEuros(await ArticlesTarifaires.TtcAsync(_cn, Maintenant, decision["INSTN_DATE_SAISINE_GREFFE"] as DateTime? ?? Maintenant, [("16-IPREQ", 1)], _ct));

    /// <summary>Le script « nom deposant » : le juge, le mandataire ou le mandataire de la PC en « civilite nom prenom » ; le nom saisi pour « AUTRE ».</summary>
    private async Task<string> NomDeposantAsync(string type, string idDeposant, string nomSaisi)
    {
        if (type == "AUTRE") return nomSaisi;
        var requete = type switch
        {
            "JUGE" => "SELECT TOP (1) Civilite, Patronyme, Prenom FROM pcol.Juge WHERE Id = @id",
            "MANDATAIRE" => "SELECT TOP (1) Civilite, Denomination, '' AS Prenom FROM pcol.AvocatNomme WHERE Id = @id",
            "MANDATAIRE_PC" or "ADMINISTRATEUR" => "SELECT TOP (1) Civilite, Denomination, ComplementDenomination FROM pcol.MandataireNomme WHERE Id = @id",
            _ => null,
        };
        if (requete is null || !int.TryParse(idDeposant, out var id) || await Ligne(requete, ("@id", id)) is not { } d) return "";
        var v = d.Values.ToArray();
        return FluxModelesHtml.CiviliteNomPrenom(v[0] as string, v[1] as string, v[2] as string);
    }

    /// <summary>Etape « Changement Juge » (2W1, EDIT_DJ) : le juge commissaire que l'ordonnance remplace, et son remplacant.</summary>
    public async Task ChangementJugeAsync(int? idDecision)
    {
        var etape = Flux.Etape("Changement Juge");
        if (idDecision is not int id || await Ligne("""
                SELECT TOP (1) Id AS ETJCMA_ID_ETJCMA, Nature AS ETJCMA_TYPE_CHANGEMENT_JUGE, IdMagistratAncien AS ETJCMA_ID_JUG_A_REMPLACER, IdMagistratNouveau AS ETJCMA_ID_JUG_NOUVEAU FROM pcol.ChangementJuge
                WHERE IdDecision = @d ORDER BY Id
                """, ("@d", id)) is not { } c) return;
        var type = T(c, "ETJCMA_TYPE_CHANGEMENT_JUGE");
        etape.Operation("Changement Juge").Ult("chemin de consultation", T(c, "ETJCMA_ID_ETJCMA")).Ult("code type changement", type)
            .Ult("Type de changement", type == "JCT" ? "changement de juge commissaire" : "changement de juge commissaire suppléant");
        await JugeAsync(etape, "Ancien juge", "id ancien juge", c["ETJCMA_ID_JUG_A_REMPLACER"]);
        await JugeAsync(etape, "Nouveau juge", "id nouveau juge", c["ETJCMA_ID_JUG_NOUVEAU"]);
    }

    private async Task JugeAsync(FluxXml.Noeud etape, string operation, string cle, object? idJuge)
    {
        if (idJuge is not int id || await Ligne("SELECT Civilite AS JUG_CIVILITE, Patronyme AS JUG_NOM, Prenom AS JUG_PRENOM FROM pcol.Juge WHERE Id = @id", ("@id", id)) is not { } j) return;
        etape.Operation(operation).Ult(cle, id.ToString(CultureInfo.InvariantCulture)).Ult("civilité", await Reference("CIVILITE", "CIVILITE", T(j, "JUG_CIVILITE")))
            .Ult("abrégé civilité", await Reference("CIVILITE", "CIVILITE", T(j, "JUG_CIVILITE"), "ABREGE_EDIT")).Ult("nom", T(j, "JUG_NOM")).Ult("prenom", T(j, "JUG_PRENOM"));
    }

    // ------------------------------------------------------------------------------------------------------------- L'INSTANCE : JUGES, FRAIS, INSTANCE PRINCIPALE

    /// <summary>Les ULT de l'instance que RIG v2 calcule dans une classe : l'instance principale (ULT_INS_PRINC) et la date de sa premiere decision (ULT_DATEDJ_IP), les
    /// frais de l'affaire (ULT_FAC_TOTTTC, ULT_FAC_TOTTVA : la somme des articles utilises, au point decimal, « 0 » sans article).</summary>
    private async Task InstanceCalculeeAsync(FluxXml.Noeud op, Dictionary<string, object?> i)
    {
        var principale = i["INSTN_ID_INSTN_INSTANCE_PRINCIPA"] is int p ? await Ligne("""
            SELECT i.NumeroRole AS INSTN_NUM_ROLE, (SELECT TOP (1) COALESCE(d.DateDecision, d.DatePrevue) FROM pcol.Decision AS d WHERE d.IdInstance = i.Id
                    ORDER BY d.NumeroOrdre, d.Id) AS Decision
            FROM pcol.Instance AS i WHERE i.Id = @p
            """, ("@p", p)) : null;
        var (greffe, exterieur) = await CoutOppositionAsync((int)i["INSTN_ID_INSTN"]!, i["INSTN_DATE_SAISINE_GREFFE"] as DateTime?);
        op.Ult("cout de l'opposition IP Greffe", greffe).Ult("cout de l'opposition IP Greffe ext", exterieur);
        op.Ult("num instance principale", T(principale, "INSTN_NUM_ROLE")).Ult("date première DJ instance mère", T(principale, "Decision"));
        op.Ult("idAffaire", T(i, "INSTN_ID_AFFRE"));
        if (i["INSTN_ID_AFFRE"] is not int affaire) return;
        var frais = await Ligne("""
            SELECT ISNULL(SUM(ISNULL(ARTUT_PRIX_UHT, 0) * ISNULL(ARTUT_QUANTITE, 0)), 0) AS Ht,
                   ISNULL(SUM(ISNULL(ARTUT_MONTANT_AUTRE, 0) + ISNULL(ARTUT_MONTANT_BODACC, 0) + ISNULL(ARTUT_MONTANT_INPI, 0)), 0) AS Debours,
                   ROUND(SUM(ARTUT_PRIX_UHT * ARTUT_QUANTITE * ARTUT_TAUX_TVA / 100), 2) AS Tva
            FROM v2.ARTICLE_UTILISE WHERE ARTUT_ID_AFFRE = @a
            """, ("@a", affaire));
        var (ht, debours) = (Convert.ToDecimal(frais!["Ht"], CultureInfo.InvariantCulture), Convert.ToDecimal(frais["Debours"], CultureInfo.InvariantCulture));
        decimal? tva = frais["Tva"] is null ? null : Convert.ToDecimal(frais["Tva"], CultureInfo.InvariantCulture);
        static string M(decimal? m) => m is { } v && v != 0 ? v.ToString("0.####", CultureInfo.InvariantCulture) : "0";
        op.Ult("FactureTotalTTC", M(ht + debours + tva)).Ult("FactureTotalHT", M(ht)).Ult("FactureTotalTVA", M(tva)).Ult("FactureTotalDebours", M(debours));
    }

    /// <summary>Un montant de la base comme le moteur C++ l'ecrit : « 112 », et non « 112.0000 ».</summary>
    private static string Montant(Dictionary<string, object?>? l, string colonne) => l?.GetValueOrDefault(colonne) is decimal m ? m.ToString("0.####", CultureInfo.InvariantCulture) : T(l, colonne);

    private static string EnEuros(decimal montant) => montant.ToString("0.00", FluxModelesHtml.Fr);

    /// <summary>« cout de l'opposition IP Greffe » (Instance.ListeOppositionIPGreffe, RigMetier\JUDICIAIRE\Instance.cs:5562-5602) : l'opposition jugee ici coute son
    /// titre, un supplement par demandeur au-dela du premier et un autre par demandeur represente ; portee devant un autre greffe (une voie de recours
    /// « I1408 » de la decision, DecisionJudiciaire.VoieRecoursIPE), son seul titre « hors juridiction ». Rien sans decision. Exterieur : ce que l'autre greffe demandera
    /// (Instance.ListeOppositionIPGreffeExt, :5610-5642), zero si l'opposition se juge ici ; ses supplements sont au tarif du jour, non a celui de la saisine.</summary>
    private async Task<(string Greffe, string Exterieur)> CoutOppositionAsync(int idInstance, DateTime? saisine)
    {
        var l = await Ligne("""
            SELECT TOP (1) (SELECT COUNT(*) FROM pcol.VoieRecours AS v WHERE v.IdDecision = d.Id AND v.TypeRecours = 'I1408') AS Exterieur,
                   (SELECT COUNT(*) FROM pcol.Partie AS p WHERE p.IdInstance = @i AND p.QualitePartie LIKE 'D%') AS Demandeurs,
                   (SELECT COUNT(*) FROM pcol.PartieNommee AS p WHERE p.IdInstance = @i AND p.QualitePartie LIKE 'D%' AND p.IdPostulant IS NOT NULL) AS Representes
            FROM pcol.Decision AS d WHERE d.IdInstance = @i ORDER BY d.NumeroOrdre, d.Id
            """, ("@i", idInstance));
        if (l is null) return (EnEuros(0), EnEuros(0));
        async Task<decimal> Cout(DateTime reference, params (string, int)[] articles) => await ArticlesTarifaires.TtcAsync(_cn, Maintenant, reference, articles, _ct);
        var ici = saisine ?? Maintenant;
        (string, int)[] supplements = [("16-IPOPPSUP", (int)l["Demandeurs"]! - 1), ("16-IPOPPREP", (int)l["Representes"]!)];
        return (int)l["Exterieur"]! > 0 ? (EnEuros(await Cout(ici, ("16-IPOPPHR", 1))), EnEuros(await Cout(ici, ("16-IPOPPHREXT", 1)) + await Cout(Maintenant, supplements)))
            : (EnEuros(await Cout(ici, [("16-IPOPPDR", 1), .. supplements])), EnEuros(0));
    }

    /// <summary>Etape « EP survenu instance » (2J8, EDIT_INS) : les evenements survenus de l'instance, du plus ancien au plus recent.</summary>
    public async Task EvenementsSurvenusAsync(int? idInstance)
    {
        var etape = Flux.Etape("EP survenu instance");
        if (idInstance is not int id) return;
        var evenements = await Lignes("""
            SELECT Id AS EVNPR_ID_EVNPR, TypeEvenement AS EVNPR_CODE_EVE_PRO, DateEvenement AS EVNPR_DATE, Auteur AS EVNPR_AUTEUR, Texte AS EVNPR_TEXTE, TexteConvocation AS EVNPR_TEXTE_CONVOC, EstSurvenu AS EVNPR_SURVENU FROM pcol.Evenement
            WHERE IdInstance = @i ORDER BY COALESCE(DateEvenement, DateFixe, DateMinimale, DateMaximale), Id
            """, ("@i", id));
        // « EP IORDO » : la date de l'ordonnance d'injonction ou de sa notification, sinon celle de NIP ; « EP ISIGNI » : chaque signification.
        string[] ordonnances = ["IORDOACC", "IORDOPAR", "IORDOREJ", "INOTIFACC", "INOTIFPAR", "INOTIFREJ"];
        Dictionary<string, object?>? Premier(params string[] codes) => evenements.Where(e => codes.Contains(T(e, "EVNPR_CODE_EVE_PRO"), StringComparer.OrdinalIgnoreCase)).MinBy(e => e["EVNPR_DATE"] as DateTime? ?? DateTime.MaxValue);
        if (evenements.Count > 0) etape.Operation("EP IORDO").Ult("date ordo IP", T(Premier(ordonnances), "EVNPR_DATE") is { Length: > 0 } ordonnance ? ordonnance : T(Premier("NIP"), "EVNPR_DATE"));
        // « EP ISIGNI » est obligatoire (CARDINA_MINI = 1) : ecrite vide quand l'instance n'a aucune signification.
        var significations = evenements.Where(e => T(e, "EVNPR_CODE_EVE_PRO").Equals("ISIGNI", StringComparison.OrdinalIgnoreCase)).ToList();
        if (evenements.Count > 0 && significations.Count == 0) etape.Operation("EP ISIGNI").Ult("texte", "").Ult("date", "").Ult("auteur", "");
        foreach (var e in significations)
            etape.Operation("EP ISIGNI").Ult("texte", T(e, "EVNPR_TEXTE")).Ult("date", T(e, "EVNPR_DATE")).Ult("auteur", T(e, "EVNPR_AUTEUR"));
        foreach (var e in evenements.Where(e => T(e, "EVNPR_SURVENU") == "1"))
            etape.Operation("EP survenu instance").Ult("2J8 evenement_procedure (survenu = 1)", T(e, "EVNPR_ID_EVNPR")).Ult("code évènement", T(e, "EVNPR_CODE_EVE_PRO"))
                .Ult("code évènement dev", await Reference("CODE_EVE_PRO", "CODEEVEPRO", T(e, "EVNPR_CODE_EVE_PRO"))).Ult("date", T(e, "EVNPR_DATE")).Ult("auteur", T(e, "EVNPR_AUTEUR"))
                .Ult("texte", T(e, "EVNPR_TEXTE")).Ult("texte convoc", T(e, "EVNPR_TEXTE_CONVOC"));
    }

    /// <summary>« Juge en charge » (INSTANCE_JUGE de qualite PRINC) ou « Juge MARD de l'instance » (qualite MARD, le juge d'un reglement amiable), une operation par juge.</summary>
    private async Task JugesDeLInstanceAsync(FluxXml.Noeud etape, int idInstance, string operation, string qualite, string libelle)
    {
        foreach (var j in await Lignes("""
                SELECT i.Id AS JUGIN_ID_JUGIN, j.Id AS JUG_ID_JUG, j.Civilite AS JUG_CIVILITE, j.Patronyme AS JUG_NOM, j.Prenom AS JUG_PRENOM, j.Statut AS JUG_STATUT
                FROM pcol.InstanceMagistrat AS i JOIN pcol.Juge AS j ON j.Id = i.IdJuge WHERE i.IdInstance = @i AND i.Qualite = @q ORDER BY i.Ordre, i.Id
                """, ("@i", idInstance), ("@q", qualite)))
            etape.Operation(operation).Ult("ID_JUGIN : id juge instance", T(j, "JUGIN_ID_JUGIN")).Ult("qualif juge instance", libelle).Ult("id juge", T(j, "JUG_ID_JUG"))
                .Ult("civilité", await Reference("CIVILITE", "CIVILITE", T(j, "JUG_CIVILITE"))).Ult("abrégé civilité", await Reference("CIVILITE", "CIVILITE", T(j, "JUG_CIVILITE"), "ABREGE_EDIT"))
                .Ult("nom", T(j, "JUG_NOM")).Ult("prenom", T(j, "JUG_PRENOM")).Ult("libelle statut juge", await Reference("STATUT", "STATUT", T(j, "JUG_STATUT")));
    }

    /// <summary>Etapes « appel affaire » (EDIT_INS), une par appel de l'instance, dans l'ordre des audiences ; sans appel, l'etape et ses operations vides.</summary>
    public async Task AppelsAsync(int? idInstance)
    {
        var appels = idInstance is int id ? await Lignes("""
            SELECT p.Id AS IdAppel, a.Id AS IdAudience, a.DateAudience, a.Heure, a.EstAudience, c.LibelleDeveloppe AS Chambre, j.Civilite AS JUG_CIVILITE, j.Patronyme AS JUG_NOM, j.Prenom AS JUG_PRENOM
            FROM pcol.AppelAffaire AS p INNER JOIN pcol.Audience AS a ON p.IdAudience = a.Id LEFT JOIN pcol.Chambre AS c ON c.Code = a.Chambre LEFT JOIN pcol.Juge AS j ON j.Id = a.IdJuge
            WHERE p.IdInstance = @i ORDER BY a.DateAudience, a.Heure, p.Id
            """, ("@i", id)) : [];
        if (appels.Count == 0) appels = [new Dictionary<string, object?>(StringComparer.OrdinalIgnoreCase)];
        foreach (var a in appels)
        {
            var etape = Flux.Etape("appel affaire");
            etape.Operation("Infos AA").Ult("2J9 appel_affaire", T(a, "IdAppel"));
            etape.Operation("Infos AC").Ult("2J91 audience_cabinet", T(a, "IdAudience")).Ult("libellé", T(a, "IdAudience").Length == 0 ? "" : T(a, "EstAudience") == "1" ? "audience" : "cabinet")
                .Ult("date", T(a, "DateAudience")).Ult("heure", T(a, "Heure")).Ult("chambre", T(a, "Chambre"))
                .Ult("civilité", T(a, "JUG_CIVILITE")).Ult("nom", T(a, "JUG_NOM")).Ult("prénom", T(a, "JUG_PRENOM"));
        }
    }

    /// <summary>Etape « Créance Transitoire » (2JM) : la creance contestee que porte l'instance (INSTN_ID_CRTRA).</summary>
    public async Task CreanceTransitoireAsync(int? idInstance)
    {
        var etape = Flux.Etape("Créance Transitoire");
        if (idInstance is not int id || await Ligne("""
                SELECT c.Id AS CRTRA_ID_CRTRA, c.LieuConvocation AS CRTRA_LIEU_CONTEST_CREANCE, c.Observations AS CRTRA_OBSERVATIONS, c.ReferencesCreancier AS CRTRA_REFERENCES_CR, c.ReferencesMandataire AS CRTRA_REF_MAND, c.NatureChirographaire AS CRTRA_NATURE_CHIRO, c.NatureContestation AS CRTRA_NATURE_CONTESTATION,
                       c.IntegreeLe AS CRTRA_DATE_INSERTION_RIG, c.RecueLe AS CRTRA_DATE_CREATION, c.MontantRejete AS CRTRA_REJETE, c.TotalDeclare AS CRTRA_TOTAL_DECLARE, c.NatureAdmise AS CRTRA_NATURE_CREANCE_ADM, c.NatureNonEchue AS CRTRA_NATURE_NONECHU, c.NaturePrivilegiee AS CRTRA_NATURE_PRIVI, c.NatureProvisionnelle AS CRTRA_NATURE_PROVI
                FROM pcol.Instance AS i JOIN pcol.CreanceRecue AS c ON c.Id = i.IdCreanceTransitoire WHERE i.Id = @i
                """, ("@i", id)) is not { } c) return;
        // La convocation du creancier (LOT2_CCREAN_CONV_CRE, 4 296 recommandes depuis 2025) imprime les deux montants : la V3 les laissait vides (tirage du 24/12/2026).
        string Clair(string colonne) => c[colonne] is DateTime d ? DateClaire(d) : "";
        string Somme(string colonne) => c[colonne] is decimal m ? m.ToString("### ### ### ##0.00 €", FluxModelesHtml.Fr) : "";
        etape.Operation("Créance Transitoire").Ult("chemin de consultation", T(c, "CRTRA_ID_CRTRA")).Ult("ID_CRTRA : id créance transitoire", T(c, "CRTRA_ID_CRTRA"))
            .Ult("Date insertion RIG", Clair("CRTRA_DATE_INSERTION_RIG")).Ult("Date import", Clair("CRTRA_DATE_CREATION")).Ult("LIEU_CONTEST_CREANCE : lieu contestation", T(c, "CRTRA_LIEU_CONTEST_CREANCE"))
            .Ult("OBSERVATIONS : observations", T(c, "CRTRA_OBSERVATIONS")).Ult("REJETE : montant contesté", Somme("CRTRA_REJETE"))
            .Ult("TOTAL_DECLARE : montant déclaré", Somme("CRTRA_TOTAL_DECLARE")).Ult("Références créancier", T(c, "CRTRA_REFERENCES_CR")).Ult("Références mandataire", T(c, "CRTRA_REF_MAND"))
            .Ult("Nature créance chirographaire", T(c, "CRTRA_NATURE_CHIRO")).Ult("Nature contestation", T(c, "CRTRA_NATURE_CONTESTATION"))
            .Ult("Nature créance admise", T(c, "CRTRA_NATURE_CREANCE_ADM")).Ult("Nature créance non échu", T(c, "CRTRA_NATURE_NONECHU")).Ult("Nature créance privilégié", T(c, "CRTRA_NATURE_PRIVI"))
            .Ult("Nature créance provisionnelle", T(c, "CRTRA_NATURE_PROVI")).Ult("Mnt declaré total", Somme("CRTRA_TOTAL_DECLARE"));
    }

    /// <summary>Etape « Calendrier de procédure » (2JC, EDIT_CAL) : une operation par etape du calendrier de l'instance.</summary>
    public async Task CalendrierAsync(int? idInstance)
    {
        var etape = Flux.Etape("Calendrier de procédure");
        if (idInstance is not int id) return;
        foreach (var c in await Lignes("""
                SELECT Id AS ETPCA_ID_ETPCA, Ordre AS ETPCA_NUM_ORDRE, DateEtape AS ETPCA_DATE, TypeEtapeCalendrier AS ETPCA_CODE_ETAPE_CALENDRIER FROM pcol.EtapeCalendrier WHERE IdInstance = @i ORDER BY Ordre, Id
                """, ("@i", id)))
            etape.Operation("Calendrier de procédure").Ult("ID étape calendrier", T(c, "ETPCA_ID_ETPCA")).Ult("n° ordre", T(c, "ETPCA_NUM_ORDRE")).Ult("date étape", T(c, "ETPCA_DATE"))
                .Ult("libellé étape", await Reference("CODE_ETAPE_CALENDRIER", "CODEETAPEC", T(c, "ETPCA_CODE_ETAPE_CALENDRIER")));
    }

    // ------------------------------------------------------------------------------------------------------------- LA PROCEDURE COLLECTIVE : CHIFFRES, PUBLICITES

    /// <summary>Etapes « Chiffres PC » (2PA) et « Chiffres PR » (d'une prevention) : ses chiffres, ecrits vides quand le greffe n'en a saisi aucun.</summary>
    public async Task ChiffresPcAsync(int? idEntite, string etape = "Chiffres PC", string colonne = "IdProcedure")
    {
        var c = idEntite is int id ? await Ligne($"""
            SELECT TOP (1) Id AS CHFPC_ID_CHFFP, ChiffreAffaires AS CHFPC_CHIFFRE_AFFAIRE, SalariesOuverture AS CHFPC_SALARIES_OUVERTURE, SalariesPlan AS CHFPC_SALARIES_PLAN, AgeEntreprise AS CHFPC_AGE_ENTREPRISE, ActifDeclare AS CHFPC_ACTIF_DECLARE, DeclareTotal AS CHFPC_DECLARE_TOTAL, ActifVerifie AS CHFPC_ACTIF_VERIFIE, VerifieTotal AS CHFPC_VERIFIE_TOTAL
            FROM pcol.ChiffresProcedure WHERE {colonne} = @p ORDER BY Id
            """, ("@p", id)) : null;
        // Une prevention sans chiffres : l'etape seule, sans operation (fiche 4448347 de RIG_DEV).
        if (c is null && colonne == "IdPrevention") { Flux.Etape(etape); return; }
        Flux.Etape(etape).Operation(etape).Ult("ID_CHFFP : ID Chiffre PC", T(c, "CHFPC_ID_CHFFP")).Ult("Chiffre affaire", Montant(c, "CHFPC_CHIFFRE_AFFAIRE"))
            .Ult("Salaries ouverture", T(c, "CHFPC_SALARIES_OUVERTURE")).Ult("Salarie plan", T(c, "CHFPC_SALARIES_PLAN")).Ult("Age entreprise", T(c, "CHFPC_AGE_ENTREPRISE"))
            .Ult("Total Actif Declare", Montant(c, "CHFPC_ACTIF_DECLARE")).Ult("Total Passif Declare", Montant(c, "CHFPC_DECLARE_TOTAL"))
            .Ult("Total Actif Verifie", Montant(c, "CHFPC_ACTIF_VERIFIE")).Ult("Total Passif Verifie", Montant(c, "CHFPC_VERIFIE_TOTAL"));
    }

    /// <summary>Etape « Affichage Publicite » (2U, EDIT_PUB) : la publicite au journal d'annonces legales et son evenement (2U1).</summary>
    public async Task PubliciteAsync(int? idPublicite)
    {
        var etape = Flux.Etape("Affichage Publicite");
        if (idPublicite is not int id || await Ligne("""
                SELECT p.PBLCT_ID_PBLCT, p.PBLCT_DATE_ENVOI, p.PBLCT_DATE_REALISATION, p.PBLCT_JOURNAL_ANNONCES, p.PBLCT_DESTINATAIRE, p.PBLCT_TEXTE_JAL, e.TypeEvenement AS EVNPR_CODE_EVE_PRO, e.DateEvenement AS EVNPR_DATE,
                       e.DateFixe AS EVNPR_DATE_FIXE, e.DatePact AS EVNPR_DATE_PACT, e.Texte AS EVNPR_TEXTE, c.DateCessationPaiements AS PRCLL_DATE_CESS_PAIEMENT, (SELECT TOP (1) DTINS_LIBELLE FROM v2.DESTINATAIRE_INSTITUTIONNEL WHERE DTINS_TYPE = 'JAL' AND DTINS_CODE = p.PBLCT_DESTINATAIRE) AS Journal
                FROM v2.PUBLICITE AS p LEFT JOIN pcol.Evenement AS e ON e.Id = p.PBLCT_ID_EVNPR LEFT JOIN pcol.ProcedureCollective AS c ON c.Id = e.IdProcedure WHERE p.PBLCT_ID_PBLCT = @p
                """, ("@p", id)) is not { } p) return;
        var publie = await Reference("CODE_EVE_PRO", "CODEEVEPRO", T(p, "EVNPR_CODE_EVE_PRO"));
        var op = etape.Operation("Infos Publicité").Ult("ID_PBLCT : ID publicité", T(p, "PBLCT_ID_PBLCT")).Ult("Date envoi", T(p, "PBLCT_DATE_ENVOI")).Ult("Date Realisation", T(p, "PBLCT_DATE_REALISATION"))
            .Ult("Journal Annonces", T(p, "PBLCT_JOURNAL_ANNONCES")).Ult("JAL Destinataire code", T(p, "PBLCT_DESTINATAIRE")).Ult("JAL Destinataire libelle", T(p, "Journal"))
            .Ult("Texte JAL EDI", T(p, "PBLCT_TEXTE_JAL")).Ult("Code Eve Pro", T(p, "EVNPR_CODE_EVE_PRO")).Ult("Date", T(p, "EVNPR_DATE")).Ult("Date fixe", T(p, "EVNPR_DATE_FIXE"))
            .Ult("Date PA", T(p, "EVNPR_DATE_PACT")).Ult("Texte Evenement", T(p, "EVNPR_TEXTE")).Ult("Lib Dev Edition", publie).Ult("MAJ Lib Dev Edition", publie.ToUpper(FluxModelesHtml.Fr))
            // ULT_DCPDIFFOUV : la cessation des paiements, quand elle n'est pas le jour de l'evenement publie.
            .Ult("DCP differente de ouverture", p["PRCLL_DATE_CESS_PAIEMENT"] is DateTime cessation && !cessation.Equals(p["EVNPR_DATE"]) ? "Date de cessation des paiements le " + FluxModelesHtml.Texte(cessation) + ". " : "");
        if (T(p, "EVNPR_DATE_PACT").Length > 0) op.Ult("Poursuite Activite", " autorisée jusqu'au " + T(p, "EVNPR_DATE_PACT"));
    }

    /// <summary>Etape « Affichage Bodacc » (2C, EDIT_BODAC) : l'annonce au BODACC et son evenement (2C1).</summary>
    public async Task BodaccAsync(int? idBodacc)
    {
        var etape = Flux.Etape("Affichage Bodacc");
        if (idBodacc is not int id || await Ligne("""
                SELECT b.BDCCR_ID_BDCRC, b.BDCCR_DATE_ENVOI, b.BDCCR_COUT_BODACC, b.BDCCR_TEXTE_BODACC, b.BDCCR_DATE_PUBLICITE, b.BDCCR_NUM_PARUTION, b.BDCCR_NUMERO_ANNONCE,
                       e.TypeEvenement AS EVNPR_CODE_EVE_PRO, e.DateEvenement AS EVNPR_DATE, e.DateFixe AS EVNPR_DATE_FIXE, e.DatePact AS EVNPR_DATE_PACT, (SELECT TOP (1) PBLCT_DATE_REALISATION FROM v2.PUBLICITE WHERE PBLCT_ID_EVNPR = e.Id ORDER BY PBLCT_ID_PBLCT) AS Realisation
                FROM v2.BODACC AS b LEFT JOIN pcol.Evenement AS e ON e.Id = b.BDCCR_ID_EVNPR WHERE b.BDCCR_ID_BDCRC = @b
                """, ("@b", id)) is not { } b) return;
        var publie = await Reference("CODE_EVE_PRO", "CODEEVEPRO", T(b, "EVNPR_CODE_EVE_PRO"));
        var op = etape.Operation("Infos Bodacc").Ult("ID_BDCRC : ID BODACC RCS", T(b, "BDCCR_ID_BDCRC")).Ult("Date Envoi", T(b, "BDCCR_DATE_ENVOI")).Ult("Texte Bodacc", T(b, "BDCCR_TEXTE_BODACC"))
            .Ult("Date Publication", T(b, "BDCCR_DATE_PUBLICITE")).Ult("Numero Publication", T(b, "BDCCR_NUM_PARUTION")).Ult("Numero Annonce", T(b, "BDCCR_NUMERO_ANNONCE"))
            .Ult("Code Eve Pro", T(b, "EVNPR_CODE_EVE_PRO")).Ult("Lib Dev Edition", publie).Ult("MAJ Lib Dev Edition", publie.ToUpper(FluxModelesHtml.Fr)).Ult("Date realisation", T(b, "Realisation"))
            .Ult("Date", T(b, "EVNPR_DATE")).Ult("Date fixe", T(b, "EVNPR_DATE_FIXE")).Ult("Date PA", T(b, "EVNPR_DATE_PACT"));
        if (T(b, "EVNPR_DATE_PACT").Length > 0) op.Ult("Poursuite Activite", " autorisée jusqu'au " + T(b, "EVNPR_DATE_PACT"));
    }

    /// <summary>Etape « Encaissement » (5E, EDIT_RECU) : la somme recue, son payeur, son mode de reglement et son titre.</summary>
    public async Task EncaissementAsync(int? idEncaissement)
    {
        var etape = Flux.Etape("Encaissement");
        if (idEncaissement is not int id || await Ligne("""
                SELECT Id AS ENCMT_ID_ENCMT, DateEncaissement AS ENCMT_DATE_ENCAISSEMENT, NomPayeur AS ENCMT_DESIGNATION_PAYEUR, Montant AS ENCMT_MONTANT, ModePaiement AS ENCMT_MODE_PAIEMENT, NumeroTitre AS ENCMT_NUMERO_TITRE FROM fac.Encaissement WHERE Id = @e
                """, ("@e", id)) is not { } e) return;
        var titre = T(e, "ENCMT_NUMERO_TITRE");
        etape.Operation("Encaissement").Ult("5E - Encaissement", T(e, "ENCMT_ID_ENCMT")).Ult("date encaissement", T(e, "ENCMT_DATE_ENCAISSEMENT")).Ult("payeur", T(e, "ENCMT_DESIGNATION_PAYEUR"))
            .Ult("MONTANT", Montant(e, "ENCMT_MONTANT")).Ult("mode règlement dev", await Reference("MODE_PAIEMENT", "MODEPAIEME", T(e, "ENCMT_MODE_PAIEMENT")))
            .Ult("numtitre", titre).Ult("numtitretitre", titre.Length > 0 ? "N° titre : " : "");
        await PaiementEnLigneAsync(etape, id);
    }

    /// <summary>Etape « Affichage Depot PC » (2D, EDIT_DEPOT) : la piece deposee et son evenement.</summary>
    public async Task DepotAsync(int? idDepot)
    {
        var etape = Flux.Etape("Affichage Depot PC");
        if (idDepot is not int id || await Ligne("""
                SELECT d.NumeroDepot, d.DateDepot, e.Id AS EVNPR_ID_EVNPR, e.TypeEvenement AS EVNPR_CODE_EVE_PRO, e.DateEvenement AS EVNPR_DATE, e.APieceNumerisee AS EVNPR_AVEC_PIECE_NUMERISE,
                       e.Auteur, e.Texte, e.DateFixe, e.TypeDeposant, e.IdDeposant, e.NomDeposant
                FROM pcol.DepotProcedure AS d LEFT JOIN pcol.Evenement AS e ON e.Id = d.IdEvenement WHERE d.Id = @d
                """, ("@d", id)) is not { } d) return;
        var piece = T(d, "EVNPR_AVEC_PIECE_NUMERISE");
        var deposant = await NomDeposantAsync(T(d, "TypeDeposant"), T(d, "IdDeposant"), T(d, "NomDeposant"));
        etape.Operation("Infos Depot PC").Ult("N° du dépôt", T(d, "NumeroDepot")).Ult("Date Dépôt", T(d, "DateDepot")).Ult("Lib Code Eve Pro", await Reference("CODE_EVE_PRO", "CODEEVEPRO", T(d, "EVNPR_CODE_EVE_PRO")))
            .Ult("Exhaustif edition code eve pro", await Reference("CODE_EVE_PRO", "CODEEVEPRO", T(d, "EVNPR_CODE_EVE_PRO"), "EXHAUSTIF_EDIT"))
            .Ult("Date", T(d, "EVNPR_DATE")).Ult("Date fixe", T(d, "DateFixe")).Ult("Texte Evenement", T(d, "Texte")).Ult("Auteur", T(d, "Auteur")).Ult("avec pièce numérisée", piece)
            // Le script « nom deposant ou auteur » : le nom du deposant, sinon l'auteur de l'evenement.
            .Ult("nom deposant ou auteur", deposant.Length > 0 ? deposant : T(d, "Auteur")).Ult("code barre", piece == "1" ? "*JUDJ" + T(d, "EVNPR_ID_EVNPR").PadLeft(9, '0') + "*" : "");
        // Le script « test Avec pièce num » : le deposant n'est ecrit que pour une piece numerisee.
        if (piece == "1") etape.Dernier.Ult("type deposant", T(d, "TypeDeposant")).Ult("id deposant GED", T(d, "IdDeposant")).Ult("nom deposant", deposant);
    }
}
