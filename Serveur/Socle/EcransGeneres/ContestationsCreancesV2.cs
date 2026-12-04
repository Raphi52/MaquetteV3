// fix-ok: reecritures mesurees a la lecture du code (3e passe) -- CreationV2.Date lit « aaaa-mm-jj » (CreationV2.cs:116-118, pas jj/mm/aaaa) ;
// CreationV2.InsererAsync prend un IReadOnlyDictionary et un CancellationToken (CreationV2.cs:97) ; le record Evenement porte Code (EditionsEvenementV2.cs:171) ;
// le 1er jet avait une expression sans effet (PC absente), une liste de champs fausse, et un RefMandataire inexistant (Transitoire n'a que Lignes.RefMand).
using System.Globalization;
using Microsoft.Data.SqlClient;
using RigV3.Contrats.EcransGeneres;

namespace RigV3.Serveur.Socle.EcransGeneres;

/// <summary>
/// LES CONTESTATIONS ET LES DEFAUTS DE REPONSE DE CREANCES comme RIG v2 (plan-0b5d53ce, lot 27, 04/12/2026) : ce que « Intégrer des
/// créances » pose pour une créance transitoire qui n'est ni une admission (CreancesPcV2 garde l'admission).
///
/// SOURCE (ancien RIG, D:\RigApplication\Source\RIG\DLL\Processus\PROC_INTEGCREANCE\INTCREA\1 Integration des Creances Transitoires\) :
///   - IntegrationCreances.cs:131-138 : la demande de la créance (« Contestation créance » / « Défaut de réponse ») et son affaire ;
///   - IntegrationCreances.cs:186-500 : l'instance (rôle et répertoire du code affaire, :194-230), ses deux parties (:238-310), l'appel
///     au cabinet (:312-323, contestation seule), la décision du défaut (:325-410), les évènements survenus (:412-455) ;
///   - Contestation\OPE_CREANCES_CONTESTATION.cs:429-471 : les champs obligatoires de la contestation ; :551-585 : les articles de la
///     facture (évènements du débiteur puis des créanciers) ; :587-610 : la sauvegarde et les mots directeurs ;
///   - Outils\...\Creances\ParametrageCreance.cs:129-155, :203-240, :257-362 : les réglages ETCREA_* et leurs défauts ;
///     CODE_AFFAIRE.cs:282 : les codes d'évènement du code affaire (séparés par « ; »).
///
/// CE QUE LA V3 POSE, PAR CREANCE :
///   1. la demande INTCREA (état Q), sous son affaire, rattachée au compte client de la PC ;
///   2. L'INSTANCE du code affaire du réglage (KCC7 pour une contestation, ETCREA_CODE_AFFAIRE_CONTEST ; le code du défaut,
///      ETCREA_CODE_AFFAIRE_DEFAUT_REPONSE) : rôle dans la série du code, répertoire JGAFF si le code le porte, nature, acte, qualifications,
///      reliée à la créance (INSTN_ID_CRTRA) ;
///   3. ses DEUX PARTIES : le créancier (qualité D ; mode « R » avec mandataire, « A » sinon ; ses références) et le débiteur, l'entreprise
///      de la PC (qualité F, PRCLL_ID_RPRTR) ; le nom courant « créancier # débiteur » ;
///   4. pour une contestation, L'APPEL AU CABINET (APPEL_AFFAIRE n° 1 : cabinet, classement, heure, état « A » comme
///      AppelAffaire.CreateAppelAffaire, AppelAffaire.cs:676-694 ; sa composition quand le cabinet n'en a qu'une) ;
///   5. les ÉVÈNEMENTS survenus de l'instance, à la date du jour : pour une contestation, le débiteur (ETCREA_CODE_EVE_PRO_CONTEST_DEBITEUR,
///      2CONCECDEB) puis les codes du code affaire (2CONCEC) ; pour un défaut, les codes de son code affaire ;
///   6. pour un DEFAUT DE REPONSE, LA DECISION (numéro 1) : rejet total si rien n'est admis et le rejet est renseigné, sinon rejet partiel
///      (ETCREA_TYPE_DECISION_REJET_TOTAL/PARTIEL_DEFAUT_REPONSE ; « REJTT » quand le type n'existe pas), avec sa date prévue, son juge et
///      son greffier saisis (IntegrationCreances.cs:325-410) ;
///   7. pour une CONTESTATION, LA FACTURE au compte PC : les articles de ses évènements (débiteur puis créanciers), tarifés à la date de
///      référence de la PC (FacturationV2.PreparerAsync, comme un dépôt sur une PC) ;
///   8. LES MOTS DIRECTEURS de l'instance (MotsDirecteursV2.GenererAsync) ;
///   9. la créance transitoire : mandataire et adresse en lignes posés (CreancesPcV2), intégrée ; pour un défaut, son état (3 = rejet total).
///
/// LA SAISIE « AUDIENCE » (écran « Intégrer des créances », geste par lot sur les créances cochées) : le cabinet de juge (n° d'une audience
/// du greffe, AUDIENCE_CABINET), l'heure de convocation, le type de classement, le lieu, la date de l'acte -- persistés sur la créance
/// (CRTRA_ID_CAB, CRTRA_HEURE_CONVOC, CRTRA_TYPE_CLASSEMENT, CRTRA_LIEU_CONTEST_CREANCE, CRTRA_DATE_ACTE), comme la sauvegarde de la grille
/// de RIG v2 (SauvegardeTransitoire, OPE_CREANCES_CONTESTATION.cs:258). Une valeur vide garde celle de la créance. Le juge, le greffier et la
/// date prévue d'un DEFAUT DE REPONSE ne sont pas stockés par RIG v2 (propriétés de la créance, CreanceTransitoire.cs:1225-1227) : ils se
/// saisissent avec l'intégration et s'y lisent.
///
/// REFUS (rien n'est écrit ; champ et ligne en rouge) : pour une contestation, cabinet, heure, type de classement, lieu, date de l'acte et
/// civilité du créancier manquants (OPE_CREANCES_CONTESTATION.cs:436-470) ; un cabinet, un juge ou un greffier qui n'existe pas ; une heure de
/// plus de cinq caractères (APPAF_HEURE_APPEL, varchar(5)). Un réglage absent (code affaire, évènements) refuse l'intégration de toute la
/// sélection : RIG v2 échoue alors sur le code manquant. Une facture qui ne se tarife pas refuse le geste entier : la transaction est annulée,
/// aucune instance n'est laissée à moitié.
///
/// LES CONVOCATIONS (étape 9 bis) : les éditions de ses évènements survenus (débiteur, puis créanciers) sont posées par le socle des éditions
/// d'évènement du lot 20 (EditionsEvenement.CreerAsync), sans recopie : la maquette du code d'évènement (CEP_EDITION) en décide.
/// LIMITE NOMMÉE, NON PROUVÉE : l'heure et le lieu de l'audience sur la convocation. RIG v2 les imprime depuis la créance
/// (EditionCreances.cs:775-776 et :835-836) ; la V3 les écrit sur la créance (CRTRA_HEURE_CONVOC, CRTRA_LIEU_CONTEST_CREANCE) ; aucun
/// paramètre HEURECAB ni LIEUCAB n'existe dans le socle V3 (recherche faite le 4 décembre). Le rendu réel de la convocation n'est pas joué
/// au banc (gabarits factices) : à vérifier sur la copie de dev. Une partie sans adresse est nommée par le socle, jamais inventée.
/// </summary>
internal static class ContestationsCreancesV2
{
    /// <summary>Les champs de la saisie « Audience » et de l'intégration : les libellés du panneau de l'écran (Pont/EcransGeneres/Facturer.cs).</summary>
    internal const string ChampCabinet = "Cabinet de juge", ChampHeure = "Heure de convocation", ChampClassement = "Type de classement",
        ChampLieu = "Lieu de l'audience", ChampDateActe = "Date de l'acte", ChampJuge = "Juge", ChampGreffier = "Greffier",
        ChampDatePrevue = "Date prévue de la décision";

    /// <summary>Le geste « Audience » de l'écran (son nom en lot, Pont/EcransGeneres/Facturer.cs).</summary>
    internal const string GesteAudience = "Audience";

    /// <summary>Le processus de la demande d'une créance transitoire (IntegrationCreances.cs:131-138 : « INTCREA », état « Q »).</summary>
    internal const string Processus = "INTCREA";

    /// <summary>Le format de date du panneau (CreationV2.Date lit « aaaa-mm-jj »).</summary>
    private const string FormatDate = "aaaa-mm-jj";

    /// <summary>Les valeurs du panneau, telles que saisies (vides si absentes).</summary>
    internal sealed record Saisie(string Cabinet, string Heure, string Classement, string Lieu, string DateActe, string Juge, string Greffier,
                                  string DatePrevue)
    {
        internal static Saisie Lire(GesteEnCours geste) => new(
            Valeur(geste, ChampCabinet), Valeur(geste, ChampHeure), Valeur(geste, ChampClassement), Valeur(geste, ChampLieu),
            Valeur(geste, ChampDateActe), Valeur(geste, ChampJuge), Valeur(geste, ChampGreffier), Valeur(geste, ChampDatePrevue));

        private static string Valeur(GesteEnCours geste, string champ) => geste.Demande.Valeurs.GetValueOrDefault(champ)?.Trim() ?? "";
    }

    /// <summary>Le code affaire tel que RIG v2 le lit (R_CODEAFFAIR_*) : série du rôle, type d'instance, répertoire, nature particulière,
    /// qualifications, et les codes d'évènement qu'il crée (R_CODEAFFAIR_CODE_EVE_PRO_CREA, séparés par « ; »).</summary>
    internal sealed record CodeAffaire(string Valeur, string TypeNumRole, string TypeInstance, bool NumRepertoire, string? NatAffPart,
                                       string QualifJuridiction, string QualifProcedure, IReadOnlyList<string> CodesEvePro);

    /// <summary>Les réglages ETCREA_* utiles, avec les défauts de RIG v2 (ParametrageCreance.cs:257-362). Le code de la contestation et celui
    /// du défaut sont nuls quand le greffe ne les a pas : un refus ne les réclame que si la sélection en a besoin.</summary>
    internal sealed record Reglages(CodeAffaire? Contestation, string NatureContestation, string ActeContestation, string? CodeEveDebiteur,
                                    CodeAffaire? Defaut, string NatureDefaut, string ActeDefaut, string? TypeRejetPartiel, string? TypeRejetTotal,
                                    string QualifJuridictionAdmission, string QualifProcedureAdmission);

    /// <summary>Le refus d'une créance : son motif, et les champs et lignes à passer en rouge.</summary>
    internal sealed record Rejet(string Motif, IReadOnlyList<ChampEnErreur> Champs);

    /// <summary>Ce qu'une créance rend : intégrée, refusée (rien pour elle), en erreur (sa nature est écrite sur elle), ou l'arrêt du geste
    /// entier (un refus posé après des écritures : la transaction est annulée).</summary>
    internal sealed record Issue(Creee? Creee, Rejet? Rejet, string? NatureErreur, IssueGeste? Arret);

    /// <summary>La créance intégrée : son instance, son rôle, sa demande, ce qui a été posé, et ses traces.</summary>
    internal sealed record Creee(int IdInstance, string Role, int IdDemande, string NumeroDemande, string Nom, string NumPc, string Detail,
                                 IReadOnlyList<string> Evenements, string? Facture, string? MotsDirecteurs, IReadOnlyList<string> Convocations,
                                 IReadOnlyList<string> NonReprises, IReadOnlyList<TraceGeste> Traces);

    // ------------------------------------------------------------ LES REGLAGES

    /// <summary>Les réglages du greffe pour les modes de la sélection. Un code affaire absent, ou sans évènement, arrête le geste (rien
    /// n'est écrit) ; un réglage non saisi prend la valeur de RIG v2.</summary>
    internal static async Task<(Reglages? Reglages, IssueGeste? Refus)> ReglagesAsync(GesteEnCours geste, bool contestations, bool defauts,
        CancellationToken ct)
    {
        var codeContest = await Reglage(geste, "ETCREA_CODE_AFFAIRE_CONTEST", "KCC7", ct) ?? "KCC7";
        var codeDefaut = await Reglage(geste, "ETCREA_CODE_AFFAIRE_DEFAUT_REPONSE", null, ct);
        var codeAdmission = await Reglage(geste, "ETCREA_CODE_AFFAIRE", "KAC8", ct) ?? "KAC8";
        var admission = await LireCodeAffaireAsync(geste, codeAdmission, ct);
        var reglages = new Reglages(
            await LireCodeAffaireAsync(geste, codeContest, ct),
            await Reglage(geste, "ETCREA_NATURE_AFFAIRE_CONTEST", "CEC", ct) ?? "CEC",
            await Reglage(geste, "ETCREA_CODE_ACTE_CONTEST", "QRE", ct) ?? "QRE",
            await Reglage(geste, "ETCREA_CODE_EVE_PRO_CONTEST_DEBITEUR", null, ct),
            codeDefaut is null ? null : await LireCodeAffaireAsync(geste, codeDefaut, ct),
            await Reglage(geste, "ETCREA_NATURE_AFFAIRE_DEFAUT_REPONSE", "", ct) ?? "",
            await Reglage(geste, "ETCREA_CODE_ACTE_DEFAUT_REPONSE", "", ct) ?? "",
            await Reglage(geste, "ETCREA_TYPE_DECISION_REJET_PARTIEL_DEFAUT_REPONSE", null, ct),
            await Reglage(geste, "ETCREA_TYPE_DECISION_REJET_TOTAL_DEFAUT_REPONSE", null, ct),
            admission?.QualifJuridiction ?? "K", admission?.QualifProcedure ?? "7");
        if (contestations)
        {
            if (reglages.Contestation is null)
                return (null, IssueGeste.Refuser($"Le code affaire des contestations ({codeContest}) n'existe pas dans le greffe : RIG v2 ne peut pas créer leur instance. Rien n'est intégré."));
            if (reglages.Contestation.CodesEvePro.Count == 0)
                return (null, IssueGeste.Refuser($"Le code affaire {codeContest} ne crée aucun évènement de procédure (CODE_EVEPROCE à la création) : RIG v2 refuse la contestation. Rien n'est intégré."));
        }
        if (defauts)
        {
            if (reglages.Defaut is null)
                return (null, IssueGeste.Refuser(codeDefaut is null
                    ? "Le code affaire du défaut de réponse n'est pas paramétré (ETCREA_CODE_AFFAIRE_DEFAUT_REPONSE) : rien n'est intégré."
                    : $"Le code affaire du défaut de réponse ({codeDefaut}) n'existe pas dans le greffe : rien n'est intégré."));
            if (reglages.Defaut.CodesEvePro.Count == 0)
                return (null, IssueGeste.Refuser($"Le code affaire {reglages.Defaut.Valeur} ne crée aucun évènement de procédure : RIG v2 refuse le défaut de réponse. Rien n'est intégré."));
        }
        return (reglages, null);
    }

    private static async Task<string?> Reglage(GesteEnCours geste, string code, string? defaut, CancellationToken ct)
        => (await CreationPcV2.ParametreAsync(geste, code, ct)) is { } valeur && valeur.Trim().Length > 0 ? valeur.Trim() : defaut;

    private static async Task<CodeAffaire?> LireCodeAffaireAsync(GesteEnCours geste, string code, CancellationToken ct)
    {
        await using var r = await geste.LireAsync("""
            SELECT ca.R_CODEAFFAIR_VALEUR, ca.R_CODEAFFAIR_TYPE_NUM_ROLE, ca.R_CODEAFFAIR_TYPE_INSTANCE,
                   CONVERT(bit, ISNULL(ca.R_CODEAFFAIR_NUM_REPERTOIRE, 0)) AS Repertoire, ca.R_CODEAFFAIR_NAT_AFF_PART,
                   ca.R_CODEAFFAIR_QUALIF_JURIDICTION, ca.R_CODEAFFAIR_QUALIF_PROCEDURE, ca.R_CODEAFFAIR_CODE_EVE_PRO_CREA
            FROM v2.CODE_AFFAIRE AS ca WHERE ca.R_CODEAFFAIR_VALEUR = @code
            """, ct, new SqlParameter("@code", code));
        if (!await r.ReadAsync(ct)) return null;
        var evenements = (r["R_CODEAFFAIR_CODE_EVE_PRO_CREA"] as string ?? "")
            .Split(';', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
        return new CodeAffaire(FormeLigne.Texte(r, "R_CODEAFFAIR_VALEUR"), FormeLigne.Texte(r, "R_CODEAFFAIR_TYPE_NUM_ROLE"),
            FormeLigne.Texte(r, "R_CODEAFFAIR_TYPE_INSTANCE"), r["Repertoire"] is true,
            r["R_CODEAFFAIR_NAT_AFF_PART"] is string n ? n.Trim() : null,
            r["R_CODEAFFAIR_QUALIF_JURIDICTION"] as string ?? "K", r["R_CODEAFFAIR_QUALIF_PROCEDURE"] as string ?? "7", evenements);
    }

    /// <summary>La saisie du défaut (juge, greffier, date prévue) : un juge ou un greffier qui n'existe pas, une date illisible, passent en
    /// rouge, avant toute écriture.</summary>
    internal static async Task<IssueGeste?> ValiderDefautAsync(GesteEnCours geste, Saisie s, CancellationToken ct)
    {
        var champs = new List<ChampEnErreur>();
        if (s.Juge.Length > 0 && !(int.TryParse(s.Juge, NumberStyles.None, CultureInfo.InvariantCulture, out var juge)
                                   && await ExisteAsync(geste, "v2.JUGE", "JUG_ID_JUG", juge, ct)))
            champs.Add(new ChampEnErreur(ChampJuge, $"« {s.Juge} » n'est pas le numéro d'un juge du greffe."));
        if (s.Greffier.Length > 0 && !(int.TryParse(s.Greffier, NumberStyles.None, CultureInfo.InvariantCulture, out var greffier)
                                       && await ExisteAsync(geste, "v2.GREFFIER_ASSERMENTE", "GRASS_ID_GRASS", greffier, ct)))
            champs.Add(new ChampEnErreur(ChampGreffier, $"« {s.Greffier} » n'est pas le numéro d'un greffier du greffe."));
        if (s.DatePrevue.Length > 0 && CreationV2.Date(s.DatePrevue) is null)
            champs.Add(new ChampEnErreur(ChampDatePrevue, $"La date prévue n'est pas valide ({FormatDate})."));
        return champs.Count == 0 ? null : IssueGeste.Refuser("La décision du défaut de réponse n'est pas valide : rien n'est intégré.", champs);
    }

    // ------------------------------------------------------------ LA SAISIE « AUDIENCE »

    /// <summary>La saisie « Audience » des créances cochées (geste par lot) : seules les contestations non intégrées en ont une. Une valeur
    /// vide garde celle de la créance. Un refus (cabinet inconnu, heure trop longue, créance qui n'est pas une contestation) n'écrit rien.</summary>
    internal static async Task<IssueGeste> EnregistrerAudienceAsync(GesteEnCours geste, IReadOnlyList<int> ids, CancellationToken ct)
    {
        var s = Saisie.Lire(geste);
        if (s.Cabinet.Length + s.Heure.Length + s.Classement.Length + s.Lieu.Length + s.DateActe.Length == 0)
            return IssueGeste.Refuser("Aucune valeur d'audience saisie : rien n'est enregistré.");
        var champs = new List<ChampEnErreur>();
        int? cabinet = null;
        if (s.Cabinet.Length > 0)
        {
            if (int.TryParse(s.Cabinet, NumberStyles.None, CultureInfo.InvariantCulture, out var numero)
                && await ExisteAsync(geste, "v2.AUDIENCE_CABINET", "AUDNC_ID_ADNC", numero, ct))
                cabinet = numero;
            else champs.Add(new ChampEnErreur(ChampCabinet, $"« {s.Cabinet} » n'est pas le numéro d'une audience du greffe (un cabinet de juge)."));
        }
        if (s.Heure.Length > 5) champs.Add(new ChampEnErreur(ChampHeure, "L'heure de convocation tient en cinq caractères au plus (ex. 12:00)."));
        DateTime? dateActe = null;
        if (s.DateActe.Length > 0)
        {
            if (CreationV2.Date(s.DateActe) is { } d) dateActe = d;
            else champs.Add(new ChampEnErreur(ChampDateActe, $"La date de l'acte n'est pas valide ({FormatDate})."));
        }
        var lignes = new List<LigneCreance>();
        foreach (var id in ids)
        {
            var ligne = await LireLigneAsync(geste, id, ct);
            var rang = id.ToString(CultureInfo.InvariantCulture);
            if (ligne is null) champs.Add(IssueGeste.Ligne(rang, "Cette créance n'existe plus."));
            else if (ligne.Integree) champs.Add(IssueGeste.Ligne(rang, $"« {ligne.Nom} » est déjà intégrée : son audience ne se change plus."));
            else if (!ligne.Contestation) champs.Add(IssueGeste.Ligne(rang, $"« {ligne.Nom} » n'est pas une contestation : seules les contestations ont une audience."));
            else lignes.Add(ligne);
        }
        if (champs.Count > 0) return IssueGeste.Refuser("L'audience n'est pas enregistrée : rien n'est écrit.", champs);
        foreach (var ligne in lignes)
            await geste.EcrireAsync("""
                UPDATE v2.CREANCE_TRANSITOIRE SET
                    CRTRA_ID_CAB = ISNULL(@cabinet, CRTRA_ID_CAB), CRTRA_HEURE_CONVOC = ISNULL(@heure, CRTRA_HEURE_CONVOC),
                    CRTRA_TYPE_CLASSEMENT = ISNULL(@classement, CRTRA_TYPE_CLASSEMENT),
                    CRTRA_LIEU_CONTEST_CREANCE = ISNULL(@lieu, CRTRA_LIEU_CONTEST_CREANCE), CRTRA_DATE_ACTE = ISNULL(@dateActe, CRTRA_DATE_ACTE)
                WHERE CRTRA_ID_CRTRA = @id
                """, ct,
                new SqlParameter("@cabinet", (object?)cabinet ?? DBNull.Value) { SqlDbType = System.Data.SqlDbType.Int },
                new SqlParameter("@heure", (object?)NonVide(s.Heure) ?? DBNull.Value),
                new SqlParameter("@classement", (object?)NonVide(s.Classement) ?? DBNull.Value),
                new SqlParameter("@lieu", (object?)NonVide(s.Lieu) ?? DBNull.Value),
                new SqlParameter("@dateActe", (object?)dateActe ?? DBNull.Value) { SqlDbType = System.Data.SqlDbType.DateTime },
                new SqlParameter("@id", ligne.Id));
        var traces = lignes.Select(l => new TraceGeste("affaire", $"l'audience de la contestation « {l.Nom} »", l.Id.ToString(CultureInfo.InvariantCulture),
            "a modifie", null, new { Cabinet = cabinet, Heure = NonVide(s.Heure), Classement = NonVide(s.Classement), Lieu = NonVide(s.Lieu), DateActe = dateActe })).ToArray();
        return new IssueGeste.Fait($"Audience enregistrée pour {lignes.Count} contestation{(lignes.Count > 1 ? "s" : "")}.", traces,
            lignes.Select(l => l.Id.ToString(CultureInfo.InvariantCulture)).ToArray());
    }

    private static string? NonVide(string valeur) => valeur.Length > 0 ? valeur : null;

    /// <summary>Une créance de la sélection, lue pour l'audience (contestation ou non, intégrée ou non).</summary>
    private sealed record LigneCreance(int Id, string Nom, bool Contestation, bool Integree);

    private static async Task<LigneCreance?> LireLigneAsync(GesteEnCours geste, int id, CancellationToken ct)
    {
        await using var r = await geste.LireAsync("""
            SELECT ISNULL(CRTRA_NOM_CR, '') AS Nom, CRTRA_CREANCE_IS_CONTESTE, CRTRA_DATE_INSERTION_RIG
            FROM v2.CREANCE_TRANSITOIRE WHERE CRTRA_ID_CRTRA = @id
            """, ct, new SqlParameter("@id", id));
        if (!await r.ReadAsync(ct)) return null;
        return new LigneCreance(id, FormeLigne.Texte(r, "Nom").Trim(), r["CRTRA_CREANCE_IS_CONTESTE"] is true, r["CRTRA_DATE_INSERTION_RIG"] is not DBNull);
    }

    // ------------------------------------------------------------ L'INTEGRATION D'UNE CONTESTATION OU D'UN DEFAUT

    /// <summary>
    /// Intègre une contestation ou un défaut de réponse (<paramref name="t"/>, lu par CreancesPcV2.TransitoireAsync ; le code affaire du mode
    /// est celui de <paramref name="r"/>). Les contrôles, la PC, son débiteur, la décision et la facture sont LUS avant toute écriture ; ce qui
    /// suit s'écrit dans la transaction du geste. Un refus posé après des écritures rend un arrêt (<see cref="Issue.Arret"/>).
    /// </summary>
    internal static async Task<Issue> IntegrerAsync(GesteEnCours geste, CreancesPcV2.Transitoire t, Reglages r, Saisie defaut, CancellationToken ct)
    {
        var contestation = t.Contestee;
        var code = (contestation ? r.Contestation : r.Defaut)!;
        var nom = t.Nom.Length > 0 ? t.Nom : $"la créance transitoire n° {t.Id}";
        var rang = t.Id.ToString(CultureInfo.InvariantCulture);

        // 1. Les champs de la contestation (OPE_CREANCES_CONTESTATION.cs:436-470), lus sur la créance et persistés par « Audience ».
        var audience = await LireAudienceAsync(geste, t.Id, ct);
        if (contestation)
        {
            var champs = new List<ChampEnErreur>();
            if (audience.Cabinet is not { } cabinet || !await ExisteAsync(geste, "v2.AUDIENCE_CABINET", "AUDNC_ID_ADNC", cabinet, ct))
                champs.Add(new ChampEnErreur(ChampCabinet, $"{nom} : pas de cabinet de juge affecté. Choisissez-le dans « Audience »."));
            if (audience.Heure.Length == 0) champs.Add(new ChampEnErreur(ChampHeure, $"{nom} : pas d'heure de convocation. Renseignez-la dans « Audience »."));
            else if (audience.Heure.Length > 5) champs.Add(new ChampEnErreur(ChampHeure, $"{nom} : l'heure de convocation tient en cinq caractères au plus."));
            if (audience.Classement.Length == 0) champs.Add(new ChampEnErreur(ChampClassement, $"{nom} : pas de type de classement. Renseignez-le dans « Audience »."));
            if (audience.Lieu.Length == 0) champs.Add(new ChampEnErreur(ChampLieu, $"{nom} : pas de lieu d'audience. Renseignez-le dans « Audience »."));
            if (audience.DateActe is null) champs.Add(new ChampEnErreur(ChampDateActe, $"{nom} : pas de date d'acte introductif. Renseignez-la dans « Audience »."));
            if (string.IsNullOrWhiteSpace(t.Civilite)) champs.Add(IssueGeste.Ligne(rang, $"{nom} : la civilité du créancier n'est pas renseignée."));
            if (champs.Count > 0)
            {
                champs.Add(IssueGeste.Ligne(rang, $"{nom} : contestation non intégrée."));
                return new Issue(null, new Rejet("la contestation n'a pas tout ce qu'il lui faut dans « Audience ».", champs), null, null);
            }
        }

        // 2. La PC et son débiteur (IntegrationCreances.cs:112-130, :267-310 ; ProcedureCollective.entreprise = PRCLL_ID_RPRTR).
        var pc = t.NumPc is { Length: > 0 } numeroPc ? await DepotsPcV2.TrouverAsync(geste, numeroPc, ct) : null;
        if (pc is null) return new Issue(null, null, "PC absente en base", null);
        var debiteur = await DebiteurAsync(geste, pc.Id, ct);
        if (debiteur is null) return new Issue(null, null, "Entreprise introuvable", null);

        // 3. Le défaut : l'état de la créance et le type de décision (IntegrationCreances.cs:325-345 ; CRTRA_ETAT_CREANCE « 3 » = rejet total).
        var rejetTotal = !contestation && t.Admis.GetValueOrDefault("REJETE") is not null
                         && t.Admis.Where(kv => kv.Key != "REJETE").All(kv => kv.Value is null);
        var etat = contestation ? null : rejetTotal ? "3" : "0";
        var typeDecision = contestation ? null : rejetTotal ? r.TypeRejetTotal : r.TypeRejetPartiel;
        var typeConnu = typeDecision is null ? null : await LireTypeDecisionAsync(geste, typeDecision, ct);

        // 4. La demande (IntegrationCreances.cs:131-138), sous une affaire neuve rattachée au compte client de la PC.
        var (demande, refusDemande) = await CreationV2.CreerDemandeAsync(geste, Processus, "Q", ct);
        if (demande is null) return new Issue(null, null, null, IssueGeste.Refuser(refusDemande!));
        await geste.EcrireAsync("UPDATE v2.AFFAIRE SET AFFRE_LIBELLE = @libelle WHERE AFFRE_ID_AFFRE = @id", ct,
            new SqlParameter("@libelle", "Intégration auto de créances"), new SqlParameter("@id", demande.IdAffaire));
        if (pc.IdClient is { } client)
            await geste.EcrireAsync("UPDATE v2.AFFAIRE SET AFFRE_ID_CLIEN = @client WHERE AFFRE_ID_AFFRE = @id", ct,
                new SqlParameter("@client", client), new SqlParameter("@id", demande.IdAffaire));
        await geste.EcrireAsync("""
            UPDATE v2.DEMANDE SET DMND_NOM = LEFT(@nom, 255), DMND_LES_NUMEROS = @num, DMND_NUM_INDICATIF = @num WHERE DMND_ID_DMND = @id
            """, ct, new SqlParameter("@nom", (contestation ? "Contestation créance " : "Défaut de réponse ") + t.Nom),
            new SqlParameter("@num", pc.Numero), new SqlParameter("@id", demande.Id));
        await CreancesPcV2.CategorieEtLigneAsync(geste, demande.Id, ct);

        // 5. Le mandataire et l'adresse du créancier (les mêmes qu'à l'admission : IntegrationCreances.cs:146-150).
        var (idMandataire, idAdresse, idAdresseMand) = await CreancesPcV2.ResoudreMandataireAsync(geste, t, ct);

        // 6. L'instance (IntegrationCreances.cs:194-230) : rôle de la série du code affaire, répertoire JGAFF si le code le porte.
        var annee = geste.Maintenant.Year;
        var (role, refusRole) = await CreationV2.NumeroAsync(geste, code.TypeNumRole, annee, ct);
        if (role is null) return new Issue(null, null, null, IssueGeste.Refuser(refusRole!));
        string? repertoire = null;
        if (code.NumRepertoire)
        {
            var (rep, refusRep) = await CreationV2.NumeroAsync(geste, "JGAFF", annee, ct);
            if (rep is null) return new Issue(null, null, null, IssueGeste.Refuser(refusRep!));
            repertoire = rep;
        }
        var nomCourant = CreationV2.NomCourant(t.Nom, debiteur.Designation);
        var (qualifJ, qualifP) = contestation ? (code.QualifJuridiction, code.QualifProcedure) : (r.QualifJuridictionAdmission, r.QualifProcedureAdmission);
        var idInstance = await CreationV2.InsererAsync(geste, "v2.INSTANCE", "INSTN_ID_INSTN", new Dictionary<string, object?>
        {
            ["INSTN_ID_AFFRE"] = demande.IdAffaire, ["INSTN_CODE_AFFAIRE"] = code.Valeur,
            ["INSTN_NATURE_AFFAIRE"] = contestation ? r.NatureContestation : r.NatureDefaut,
            ["INSTN_NAT_AFF_PART"] = code.NatAffPart, ["INSTN_CODE_ACTE_PROCE"] = contestation ? r.ActeContestation : r.ActeDefaut,
            ["INSTN_DATE_ACTE"] = audience.DateActe ?? geste.Maintenant.Date, ["INSTN_DATE_SAISINE_GREFFE"] = geste.Maintenant.Date,
            ["INSTN_DATE_ENROLEMENT"] = geste.Maintenant.Date, ["INSTN_TYPE_INSTANCE"] = code.TypeInstance, ["INSTN_ETAT_INSTANCE"] = "0",
            ["INSTN_ETAT_INFO"] = "1", ["INSTN_ETAT_VAX"] = "0202", ["INSTN_NUM_ROLE"] = role, ["INSTN_NUM_REP_GENERAL"] = repertoire,
            ["INSTN_NOM_COURANT"] = nomCourant, ["INSTN_NUMERO_SOURCE"] = Guid.NewGuid().ToString().ToUpperInvariant(),
            ["INSTN_ID_CRTRA"] = t.Id, ["INSTN_QUALIF_JURIDICTION"] = qualifJ, ["INSTN_QUALIF_PROCEDURE"] = qualifP,
        }, ct);
        var mode = idMandataire is null ? "A" : "R";
        await Partie(geste, idInstance, "D", t.Nom, t.Civilite ?? "", mode, t.References, t.Lignes.RefMand, idMandataire, idAdresse, t.Siren, null, ct);
        // Le débiteur : mode « A » (IntegrationCreances.cs:291-303 ne le pose pas : la valeur par défaut de la création de partie ; RIG_DEV, contestations
        // de 2025-2026 : F = « A » dans 479 cas sur 483). Le créancier garde « R » avec mandataire, « A » sinon (IntegrationCreances.cs:281).
        await Partie(geste, idInstance, "F", debiteur.Designation, debiteur.Civilite, "A", null, null, null, debiteur.IdAdresse, null, debiteur.IdRprtr, ct);

        // 7. L'appel au cabinet, contestation seule (IntegrationCreances.cs:312-323 ; AppelAffaire.CreateAppelAffaire, AppelAffaire.cs:676-694).
        var detail = "";
        if (contestation)
        {
            var composition = await CompositionUniqueAsync(geste, audience.Cabinet!.Value, ct);
            await CreationV2.InsererAsync(geste, "v2.APPEL_AFFAIRE", "APPAF_ID_APPAF", new Dictionary<string, object?>
            {
                ["APPAF_ID_INSTN"] = idInstance, ["APPAF_NUM_ORDRE"] = (short)1, ["APPAF_ID_ADNC"] = audience.Cabinet.Value,
                ["APPAF_TYPE_CLASSEMENT"] = audience.Classement, ["APPAF_HEURE_APPEL"] = audience.Heure, ["APPAF_ETAT_RETOUR"] = "A",
                ["APPAF_ID_CMAUD"] = composition,
            }, ct);
            detail = $"appel au cabinet n° {audience.Cabinet.Value} à {audience.Heure}";
        }

        // 8. La décision du défaut (IntegrationCreances.cs:348-410 ; DECISION_JUDICIAIRE numéro 1), avec le juge, le greffier et la date saisis.
        if (!contestation)
        {
            await CreationV2.InsererAsync(geste, "v2.DECISION_JUDICIAIRE", "DCJDC_ID_DCJDC", new Dictionary<string, object?>
            {
                ["DCJDC_ID_INSTN"] = idInstance, ["DCJDC_NUM_ORDRE"] = (short)1, ["DCJDC_TYPE_DECISION"] = typeConnu?.Code,
                ["DCJDC_SENS_GENERAL"] = typeConnu is null ? "REJTT" : null, ["DCJDC_DATE_PREVUE"] = CreationV2.Date(defaut.DatePrevue),
                ["DCJDC_ID_JUG"] = ParseEntier(defaut.Juge), ["DCJDC_ID_GRASS"] = ParseEntier(defaut.Greffier),
                ["DCJDC_AVEC_PIECE_NUMERISE"] = typeConnu?.AvecPieceNumerise, ["DCJDC_NATURE_DOC_GED"] = typeConnu?.NatureDocGed,
                ["DCJDC_TYPE_DEPOSANT_GED"] = typeConnu?.TypeDeposantGed, ["DCJDC_NUMERO_SOURCE"] = Guid.NewGuid().ToString().ToUpperInvariant(),
            }, ct);
            detail = $"décision {typeConnu?.Code ?? "REJTT"}";
        }

        // 9. Les évènements survenus (IntegrationCreances.cs:412-455) : le débiteur de la contestation, puis les codes du code affaire.
        var codesEvenement = new List<string>();
        if (contestation && r.CodeEveDebiteur is { Length: > 0 } eveDebiteur) codesEvenement.Add(eveDebiteur);
        codesEvenement.AddRange(code.CodesEvePro);
        var evenements = new List<string>();
        var survenus = new List<int>();
        foreach (var codeEve in codesEvenement)
        {
            var ecrits = await EvenementsProcedureV2.SurvenuAsync(geste, idInstance, codeEve, geste.Maintenant.Date, false, ct);
            survenus.Add(ecrits.IdSurvenu);
            evenements.AddRange(ecrits.Evenements.Select(e => e.Code));
        }

        // 9 bis. Les convocations (OPE_CREANCES_CONTESTATION.cs:508-548, EditionCreances : convocations du débiteur et des créanciers) : les
        // éditions de chaque évènement survenu, par le socle des éditions d'évènement du lot 20 (EditionsEvenement.CreerAsync : maquette
        // CEP_EDITION, destinataires, DEMANDE_EDITION). Une maquette que la V3 ne reprend pas est NOMMÉE dans le message, jamais inventée.
        var convocations = new List<string>();
        var nonReprises = new List<string>();
        if (contestation)
            foreach (var idSurvenu in survenus)
            {
                var bilan = await EditionsEvenement.CreerAsync(geste, demande.Id, demande.Numero, idSurvenu, ct);
                convocations.AddRange(bilan.Editions);
                nonReprises.AddRange(bilan.NonRepris);
            }

        // 10. La facture de la contestation (OPE_CREANCES_CONTESTATION.cs:551-585) : les articles des évènements, au compte PC.
        string? facture = null;
        var traces = new List<TraceGeste>();
        if (contestation)
        {
            var articles = new List<FacturationV2.ArticleDemande>();
            foreach (var codeEve in codesEvenement)
            {
                var (lus, refusArticles) = await FacturationV2.ArticlesEvenementAsync(geste, idInstance, codeEve, null, null, ct);
                if (lus is null) return new Issue(null, null, null, IssueGeste.Refuser(refusArticles!));
                articles.AddRange(lus);
            }
            if (articles.Count > 0)
            {
                if (pc.IdClient is null)
                    return new Issue(null, null, null, IssueGeste.Refuser($"La procédure {pc.Numero} n'a pas de client (compte PC) : la facture de la contestation « {nom} » ne peut pas être posée. Rien n'est intégré."));
                var dateReference = (await DepotsPcV2.ContexteAsync(geste, pc, ct)).DateReference;
                var (preparation, refusFacture) = await FacturationV2.PreparerAsync(geste, null, Processus, articles, dateReference, inpi: false, ct,
                    clientParDefaut: pc.IdClient);
                if (preparation is null) return new Issue(null, null, null, refusFacture);
                var (ecrite, idClientCree, refusEcrite) = await FacturationV2.EcrireAsync(geste, preparation,
                    new FacturationV2.DemandeAFacturer(demande.Id, demande.Numero, demande.IdAffaire), ct);
                if (ecrite is null) return new Issue(null, null, null, IssueGeste.Refuser(refusEcrite!));
                facture = ecrite.Message();
                traces.AddRange(ecrite.Traces(idClientCree));
            }
        }

        // 11. Les mots directeurs de l'instance (MotsDirecteursV2), puis la créance : intégrée, ses lignes posées, son état pour un défaut.
        var mots = await MotsDirecteursV2.GenererAsync(geste, idInstance, ct);
        await CreancesPcV2.MarquerIntegreeAsync(geste, t.Id, idMandataire, idAdresse, idAdresseMand, ct);
        if (etat is not null)
            await geste.EcrireAsync("UPDATE v2.CREANCE_TRANSITOIRE SET CRTRA_ETAT_CREANCE = @etat WHERE CRTRA_ID_CRTRA = @id", ct,
                new SqlParameter("@etat", etat), new SqlParameter("@id", t.Id));
        var numeroInstance = $"{role}" + (repertoire is null ? "" : $" (répertoire {repertoire})");
        traces.Insert(0, new TraceGeste("affaire", $"la {(contestation ? "contestation" : "décision de défaut de réponse")} {numeroInstance} de {nom}",
            idInstance.ToString(CultureInfo.InvariantCulture), "a cree", null,
            new { Role = role, Repertoire = repertoire, Demande = demande.Numero, Code = code.Valeur, Evenements = string.Join(", ", evenements),
                Facture = facture ?? "aucune", MotsDirecteurs = mots, Convocations = convocations.Count == 0 ? "aucune" : string.Join(" ; ", convocations),
                Detail = detail }));
        return new Issue(new Creee(idInstance, role, demande.Id, demande.Numero, nom, pc.Numero, detail, evenements, facture, mots, convocations,
            nonReprises, traces), null, null, null);
    }

    /// <summary>Une partie de l'instance : le créancier (« D ») ou le débiteur (« F »), comme Partie.CreatePartie (numéro d'ordre 1).</summary>
    // fix-ok: convocations vides au banc (le message réel ne les nommait pas, DEMANDE_EDITION vide) ; cause mesurée : la partie n'avait pas
    // PRT_NUMERO_SOURCE, que EditionsEvenementV2.PartiesAsync (:1441) exige pour en faire un destinataire. Pose reprise de InjonctionsIsurv.cs:505.
    private static async Task Partie(GesteEnCours geste, int idInstance, string qualite, string designation, string civilite, string? mode,
        string? references, string? referencesMandataire, int? idMandataire, int? idAdresse, string? siren, int? idRprtr, CancellationToken ct)
    {
        var valeurs = new Dictionary<string, object?>
        {
            ["PRT_ID_INSTN"] = idInstance, ["PRT_NUM_ORDRE"] = (short)1, ["PRT_CIVILITE"] = civilite, ["PRT_DESIGNATION"] = designation,
            ["PRT_NOM"] = designation, ["PRT_QUALIF_PARTIE"] = qualite, ["PRT_MODE_PRESENTATION"] = mode, ["PRT_REFERENCES"] = references,
            ["PRT_REFERENCES_MANDATAIRE"] = referencesMandataire, ["PRT_ID_MNDTR_POS"] = idMandataire, ["PRT_ID_ADRBS"] = idAdresse,
            ["PRT_SIREN"] = string.IsNullOrWhiteSpace(siren) ? null : siren.Replace(" ", "", StringComparison.Ordinal), ["PRT_ID_RPRTR"] = idRprtr,
            ["PRT_EDITION_JUGEMENT"] = "D", ["PRT_MANDATAIRE_EDITION_JUGEMENT"] = "D", ["PRT_MANDATAIRE_PLAI_EDITION_JUGEMENT"] = "D",
        };
        // Le numéro source de la partie (Partie.CreatePartie) : c'est lui qui en fait une destinataire des éditions (EditionsEvenementV2.PartiesAsync,
        // :1441 ; même pose que InjonctionsIsurv.cs:505). Sans lui, la convocation n'a aucun destinataire et ne s'écrit pas.
        if ((await RelancesRsurv.ColonnesAsync(geste, "v2.PARTIE", ct)).Contains("PRT_NUMERO_SOURCE"))
            valeurs["PRT_NUMERO_SOURCE"] = Guid.NewGuid().ToString().ToUpperInvariant();
        await CreationV2.InsererAsync(geste, "v2.PARTIE", "PRT_ID_PRT", valeurs, ct);
    }

    /// <summary>Le débiteur de la PC : son entreprise (PRCLL_ID_RPRTR = ENTRP_ID_RPRTR, ProcedureCollective.cs:1297-1312).</summary>
    private sealed record Debiteur(int IdRprtr, string Designation, string Civilite, int? IdAdresse);

    private static async Task<Debiteur?> DebiteurAsync(GesteEnCours geste, int idPc, CancellationToken ct)
    {
        await using var r = await geste.LireAsync("""
            SELECT e.ENTRP_ID_RPRTR, ISNULL(e.ENTRP_DESIGNATION, '') AS Designation, ISNULL(e.ENTRP_CIVILITE, '') AS Civilite, e.ENTRP_ID_ADRBS
            FROM v2.PROCEDURE_COLLECTIVE AS p JOIN v2.ENTREPRISE AS e ON e.ENTRP_ID_RPRTR = p.PRCLL_ID_RPRTR
            WHERE p.PRCLL_ID_PRCLL = @pc
            """, ct, new SqlParameter("@pc", idPc));
        if (!await r.ReadAsync(ct)) return null;
        return new Debiteur(r.GetInt32(0), FormeLigne.Texte(r, "Designation").Trim(), FormeLigne.Texte(r, "Civilite").Trim(),
            CriteresConsultation.EntierDe(r, "ENTRP_ID_ADRBS"));
    }

    /// <summary>L'audience portée par la créance (CRTRA_ID_CAB, CRTRA_HEURE_CONVOC, CRTRA_TYPE_CLASSEMENT, CRTRA_LIEU_CONTEST_CREANCE, CRTRA_DATE_ACTE).</summary>
    private sealed record AudienceLue(int? Cabinet, string Heure, string Classement, string Lieu, DateTime? DateActe);

    private static async Task<AudienceLue> LireAudienceAsync(GesteEnCours geste, int id, CancellationToken ct)
    {
        await using var r = await geste.LireAsync("""
            SELECT CRTRA_ID_CAB, CRTRA_HEURE_CONVOC, CRTRA_TYPE_CLASSEMENT, CRTRA_LIEU_CONTEST_CREANCE, CRTRA_DATE_ACTE
            FROM v2.CREANCE_TRANSITOIRE WHERE CRTRA_ID_CRTRA = @id
            """, ct, new SqlParameter("@id", id));
        if (!await r.ReadAsync(ct)) return new AudienceLue(null, "", "", "", null);
        return new AudienceLue(CriteresConsultation.EntierDe(r, "CRTRA_ID_CAB"), FormeLigne.Texte(r, "CRTRA_HEURE_CONVOC").Trim(),
            FormeLigne.Texte(r, "CRTRA_TYPE_CLASSEMENT").Trim(), FormeLigne.Texte(r, "CRTRA_LIEU_CONTEST_CREANCE").Trim(),
            FormeLigne.DateDe(r, "CRTRA_DATE_ACTE"));
    }

    /// <summary>La composition du cabinet, si le cabinet n'en a qu'une (AppelAffaire.CreateAppelAffaire, AppelAffaire.cs:683-685).</summary>
    private static async Task<int?> CompositionUniqueAsync(GesteEnCours geste, int idCabinet, CancellationToken ct)
    {
        await using var r = await geste.LireAsync("SELECT CMPST_ID_CMAUD FROM v2.COMPOSITION WHERE CMPST_ID_ADNC = @cabinet", ct,
            new SqlParameter("@cabinet", idCabinet));
        var ids = new List<int>();
        while (await r.ReadAsync(ct)) if (!r.IsDBNull(0)) ids.Add(r.GetInt32(0));
        return ids.Count == 1 ? ids[0] : null;
    }

    /// <summary>Le type de décision d'un défaut, avec les colonnes GED que RIG v2 en copie (IntegrationCreances.cs:355-360).</summary>
    private sealed record TypeDecision(string Code, bool? AvecPieceNumerise, string? NatureDocGed, string? TypeDeposantGed);

    private static async Task<TypeDecision?> LireTypeDecisionAsync(GesteEnCours geste, string code, CancellationToken ct)
    {
        await using var r = await geste.LireAsync("""
            SELECT R_TYPEDECISI_VALEUR, R_TYPEDECISI_AVEC_PIECE_NUMERISE, R_TYPEDECISI_NATURE_DOC_GED, R_TYPEDECISI_TYPE_DEPOSANT_GED
            FROM v2.TYPE_DECISION WHERE R_TYPEDECISI_VALEUR = @code
            """, ct, new SqlParameter("@code", code));
        if (!await r.ReadAsync(ct)) return null;
        return new TypeDecision(FormeLigne.Texte(r, "R_TYPEDECISI_VALEUR").Trim(), r["R_TYPEDECISI_AVEC_PIECE_NUMERISE"] is bool b ? b : null,
            r["R_TYPEDECISI_NATURE_DOC_GED"] as string, r["R_TYPEDECISI_TYPE_DEPOSANT_GED"] as string);
    }

    private static int? ParseEntier(string saisie)
        => int.TryParse(saisie, NumberStyles.None, CultureInfo.InvariantCulture, out var n) ? n : null;

    /// <summary>Vrai si la table <paramref name="table"/> porte, dans <paramref name="colonne"/>, la valeur <paramref name="id"/> (noms constants du code).</summary>
    private static async Task<bool> ExisteAsync(GesteEnCours geste, string table, string colonne, int id, CancellationToken ct)
    {
        await using var r = await geste.LireAsync($"SELECT COUNT(*) FROM {table} WHERE {colonne} = @id", ct, new SqlParameter("@id", id));
        return await r.ReadAsync(ct) && r.GetInt32(0) > 0;
    }
}
