using System.Globalization;
using Microsoft.Data.SqlClient;
using RigV3.Contrats.EcransGeneres;

namespace RigV3.Serveur.Socle.EcransGeneres;

/// <summary>
/// LES CONTESTATIONS ET LES DEFAUTS DE REPONSE DE CREANCES COMME RIG v2 (plan « RIG V3 : tout ce que les greffes faisaient », lot 27,
/// 04/12/2026). « Intégrer des créances » (PROC_INTEGCREANCE) : une créance transitoire contestée ou sans réponse crée une INSTANCE
/// numérotée, comme le fait RIG v2 pour une créance qu'elle sait lire (CreancesPcV2.cs, en-tête) ; la créance PC n'est PAS créée (elle
/// ne l'est que pour une admission, IntegrationCreances.cs:150-189).
///
/// SOURCE (ancien RIG, D:\RigApplication\Source\RIG\DLL\Processus\PROC_INTEGCREANCE\INTCREA\1 Integration des Creances Transitoires\) :
///   - l'affaire et la demande, par créance (IntegrationCreances.cs:100-140) : affaire « Intégration auto de créances » suffixée
///     « (contestation) » ou « (défaut de réponse) » ; demande INTCREA, nommée « Contestation créance … » ou « Défaut de réponse … » ;
///   - l'instance (:191-239) : code affaire du réglage ETCREA_CODE_AFFAIRE_CONTEST (KCC7) ou ETCREA_CODE_AFFAIRE_DEFAUT_REPONSE, nature,
///     acte ; date de saisine et d'enrôlement = aujourd'hui ; rôle et répertoire de la série du code affaire ;
///   - les parties (:268-311) : le créancier (demandeur, qualité « D », son mandataire et son adresse) et le débiteur (défendeur, « F ») ;
///   - l'appel au cabinet (:313-324, AddAppelAffaire) : l'audience du cabinet, le type de classement, l'heure de convocation (contestation) ;
///   - la décision du défaut de réponse (:326-377, :404-410) : type = ETCREA_TYPE_DECISION_REJET_TOTAL_DEFAUT_REPONSE si l'état de la
///     créance est « 3 », sinon ETCREA_TYPE_DECISION_REJET_PARTIEL_DEFAUT_REPONSE ; date prévue, juge, greffier ;
///   - les événements survenus (:416-465) : 2CONCECDEB (ETCREA_CODE_EVE_PRO_CONTEST_DEBITEUR) pour une contestation, puis les événements
///     de création du code affaire (R_CODEAFFAIR_CODE_EVE_PRO_CREA, 2CONCEC) ; un défaut de réponse : ceux de son code affaire ; leur texte
///     (« Le jj/mm/aaaa, » suivi du développé du code, EvenementProcedure.cs:1332-1347) et leur convocation (:2226-2233) : TextesEvenementAsync ;
///   - les contrôles (OPE_CREANCES_CONTESTATION.cs:429-476) : la date d'acte introductif, le cabinet, l'heure, le type de classement, le
///     lieu ; une contestation n'a pas de défaut de réponse ;
///   - la facture d'une contestation (OPE_CREANCES_CONTESTATION.cs:550-584) : les articles des événements de la créance, au client de la PC ;
///   - les mots directeurs de l'instance (OPE_CREANCES_CONTESTATION.cs:604-607) ;
///   - les éditions des événements (convocations), par le socle du lot 20 (EditionsEvenement.CreerAsync), sans les recopier.
///
/// ORDRE : tout ce qui peut refuser est lu AVANT la première écriture (code affaire, événements, type de décision, date d'acte, saisie).
/// Un refus APRÈS la première écriture (la demande) est rendu comme refus du geste entier : le socle annule alors toutes les créances
/// du geste, comme un refus n'écrit rien. Une créance sans événement de création (RIG v2 : CRTRA_NATURE_ERREUR) reste une erreur de la
/// créance, sans écriture pour elle.
///
/// NON REPRIS (nommé ici ; ce qui se rencontre à l'exécution, texte d'évènement ou convocation non posé, est dit dans le message du geste) :
///   - les qualifications de l'instance (INSTN_QUALIF_JURIDICTION, INSTN_QUALIF_PROCEDURE) : la V3 ne porte pas les colonnes
///     R_CODEAFFAIR_QUALIF_* du code affaire ; ce sont les valeurs de repli de RIG v2 (ParametrageCreance.cs:386-420 : K et 7 pour une
///     contestation, CJC et PS pour un défaut) ;
///   - le nom courant de l'instance : la V3 écrit « demandeur # défendeur », RIG_DEV (instance 497611) porte « LOCAM » : règle à trancher ;
///   - la civilité du défendeur (« PM » ou « PP ») n'est prise que si l'entreprise débitrice n'en porte pas : hypothèse à faire valider par le greffe ;
///   - le cabinet et l'heure saisis ne sont pas gardés sur la créance transitoire (CRTRA_ID_CAB, CRTRA_TYPE_CLASSEMENT ne sont pas
///     portées par la V3) : ils sont tracés sur l'appel d'affaire et sur l'instance ;
///   - le cabinet à créer (« Type du cabinet à créer », PROC_CABINET) : la créance refuse un cabinet absent de sa date ;
///   - l'édition « Ordo JC adm. créance défaut rep » que RIG_DEV porte sur une seconde demande de l'affaire (catégorie 2306, relevé du
///     chef) : non posée, à décider avec le greffe.
/// </summary>
internal static class ContestationsCreancesV2
{
    /// <summary>Le lieu de l'audience de la contestation (ETCREA_LIEU_CONTEST, lieu par défaut, à défaut de cette saisie).</summary>
    internal const string ParametreLieu = "Lieu de l'audience";

    /// <summary>Le débiteur de la PC : l'entreprise qu'elle porte (PRCLL_ID_RPRTR), avec son identifiant, sa civilité, sa désignation et son
    /// adresse. Le défendeur de la contestation en reprend l'identifiant (PRT_ID_RPRTR) et l'adresse (PRT_ID_ADRBS), comme l'entreprise de
    /// RIG v2 (ENTRP_ID_RPRTR, ENTRP_ID_ADRBS : IntegrationCreances.cs:293-299 ; FichesV3.cs:52, :103). Null sans entreprise lisible.</summary>
    internal sealed record DebiteurPc(int IdEntreprise, string? Civilite, string? Designation, int? IdAdresse);

    private static async Task<DebiteurPc?> DebiteurDeLaPcAsync(GesteEnCours geste, int idPc, CancellationToken ct)
    {
        await using var r = await geste.LireAsync("""
            SELECT e.Id, e.Civilite, e.Denomination, e.IdAdresse
            FROM v2.PROCEDURE_COLLECTIVE AS p JOIN rec.Entreprise AS e ON e.Id = p.PRCLL_ID_RPRTR
            WHERE p.PRCLL_ID_PRCLL = @pc
            """, ct, new SqlParameter("@pc", idPc));
        return await r.ReadAsync(ct)
            ? new DebiteurPc(Convert.ToInt32(r["Id"], CultureInfo.InvariantCulture), FormeLigne.Texte(r, "Civilite"), FormeLigne.Texte(r, "Denomination"),
                             r["IdAdresse"] is int adresse ? adresse : null)
            : null;
    }

    /// <summary>Le cabinet choisi pour une contestation : l'audience du cabinet (APPAF_ID_ADNC), son libellé, l'heure de convocation,
    /// le type de classement et le lieu.</summary>
    internal sealed record CabinetChoisi(int IdAudience, string Libelle, string Heure, string TypeClassement, string Lieu);

    /// <summary>La décision d'un défaut de réponse : juge, greffier et date prévue, chacun facultatif comme dans la grille de RIG v2.</summary>
    internal sealed record DecisionChoisie(int? IdJuge, int? IdGreffier, DateTime? DatePrevue);

    /// <summary>Une créance intégrée : sa demande, son numéro de rôle, le numéro de la PC, ses traces, et les éditions que le socle des
    /// éditions n'a pas reprises (à dire, jamais en silence).</summary>
    internal sealed record Integree(string Libelle, CreationV2.DemandeCreee Demande, string NumRole, string NumPc, IReadOnlyList<TraceGeste> Traces,
                                    IReadOnlyList<string> NonRepris);

    private static string S(GesteEnCours geste, string libelle) => geste.Demande.Valeurs.TryGetValue(libelle, out var v) ? v.Trim() : "";

    private static ChampEnErreur[] Champs(string message, params string[] libelles) => [.. libelles.Select(c => new ChampEnErreur(c, message))];

    private static async Task<string> ReglageAsync(GesteEnCours geste, string code, string repli, CancellationToken ct)
        => (await CreationPcV2.ParametreAsync(geste, code, ct))?.Trim() is { Length: > 0 } v ? v : repli;

    /// <summary>Les saisies de l'audience d'une contestation (les paramètres de la liste, « Date du cabinet », « Cabinet », « Heure d'appel »,
    /// « Type de classement », « Lieu de l'audience ») : le cabinet de ce jour-là, sa chambre, son heure, son classement, son lieu. Le cabinet
    /// manquant (aucun, ou pas choisi : sans chambre) se refuse en rouge sur ses champs. Aucune écriture.</summary>
    internal static async Task<(CabinetChoisi? Cabinet, ChampEnErreur[]? Refus)> CabinetAsync(GesteEnCours geste, CancellationToken ct)
    {
        var saisieDate = S(geste, InjonctionsIsurv.ParametreDateCabinet);
        if (saisieDate.Length == 0) return (null, Champs(CreationV2.Obligatoire(InjonctionsIsurv.ParametreDateCabinet), InjonctionsIsurv.ParametreDateCabinet));
        if (AudiencesV2.Date(saisieDate) is not { } dateCabinet)
            return (null, Champs($"« {InjonctionsIsurv.ParametreDateCabinet} » : date illisible ({saisieDate}).", InjonctionsIsurv.ParametreDateCabinet));

        var chambre = S(geste, InjonctionsIsurv.ParametreCabinet) is { Length: > 0 } c ? c : null;
        var cabinets = await EcrivainRetourAudience.AudiencesDuJourAsync(geste, dateCabinet, false, chambre, ct);
        if (cabinets.Count == 0)
            return (null, Champs($"Aucun cabinet le {FormeLigne.Date(dateCabinet)}{(chambre is null ? "" : $" pour la chambre « {chambre} »")} dans la base du greffe : " +
                                 "choisissez une autre date, ou la chambre du cabinet.", InjonctionsIsurv.ParametreDateCabinet, InjonctionsIsurv.ParametreCabinet));
        if (cabinets.Count > 1)
            return (null, Champs($"{cabinets.Count} cabinets le {FormeLigne.Date(dateCabinet)} : précisez « {InjonctionsIsurv.ParametreCabinet} » (le code de sa chambre).",
                                 InjonctionsIsurv.ParametreCabinet));
        // Le cabinet est CHOISI par l'agent, jamais pris seul parce qu'il est le seul du jour (ancien RIG : « Cabinet de juge non renseigné »,
        // OPE_CREANCES_CONTESTATION.cs:439-441, CRTRA_ID_CAB). fix-ok: cause mesuree -- sans ce refus, le seul cabinet du jour etait pris a la place de l'agent (cabinets[0]).
        if (chambre is null)
            return (null, Champs($"Un cabinet de juge est obligatoire pour une contestation : choisissez le cabinet du {FormeLigne.Date(dateCabinet)} dans la liste.",
                                 InjonctionsIsurv.ParametreCabinet));
        var (idAudience, libelle) = cabinets[0];

        var typesAdmis = "";
        await using (var r = await geste.LireAsync("SELECT AUDNC_TYPE_CLASSEMENT_ADMIS FROM v2.AUDIENCE_CABINET WHERE AUDNC_ID_ADNC = @id", ct,
                         new SqlParameter("@id", idAudience)))
            if (await r.ReadAsync(ct)) typesAdmis = FormeLigne.Texte(r, "AUDNC_TYPE_CLASSEMENT_ADMIS");

        var heure = S(geste, InjonctionsIsurv.ParametreHeure);
        if (heure.Length == 0)
            return (null, Champs($"« {InjonctionsIsurv.ParametreHeure} » est obligatoire : la contestation n'a pas d'heure de convocation.", InjonctionsIsurv.ParametreHeure));
        if (heure.Length > 5) return (null, Champs($"« {InjonctionsIsurv.ParametreHeure} » : cinq caractères au plus (« 09:30 »).", InjonctionsIsurv.ParametreHeure));

        // Le type de classement : saisi, sinon le seul que le cabinet admet (ETCREA_CODE... : ETP_CABINET_DECISION.cs:91-103).
        var classement = S(geste, InjonctionsIsurv.ParametreClassement);
        if (classement.Length == 0)
        {
            var types = typesAdmis.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
            if (types.Length == 1) classement = types[0];
        }
        if (classement.Length == 0)
            return (null, Champs($"« {InjonctionsIsurv.ParametreClassement} » est obligatoire : la contestation ne possède pas de type de classement.",
                                 InjonctionsIsurv.ParametreClassement));
        if (classement.Length > 5) return (null, Champs($"« {InjonctionsIsurv.ParametreClassement} » : cinq caractères au plus.", InjonctionsIsurv.ParametreClassement));

        // Le lieu : saisi, sinon le lieu par défaut du réglage (ETCREA_LIEU_CONTEST, ParametrageCreance.cs:290-292).
        var lieu = S(geste, ParametreLieu);
        if (lieu.Length == 0) lieu = await ReglageAsync(geste, "ETCREA_LIEU_CONTEST", "", ct);
        if (lieu.Length == 0)
            return (null, Champs($"« {ParametreLieu} » est obligatoire : la contestation ne possède pas de lieu d'audience.", ParametreLieu));

        return (new CabinetChoisi(idAudience, libelle, heure, classement, lieu), null);
    }

    /// <summary>La décision d'un défaut de réponse (« Juge », « Greffier », « Date prévue ») : chacun facultatif, comme la grille de RIG v2 ;
    /// un abrégé de juge ou de greffier qui n'est pas utilisable en saisie se refuse en rouge. Aucune écriture.</summary>
    internal static async Task<(DecisionChoisie? Decision, ChampEnErreur[]? Refus)> DecisionAsync(GesteEnCours geste, CancellationToken ct)
    {
        int? juge = null, greffier = null;
        DateTime? datePrevue = null;
        var abregeJuge = S(geste, InjonctionsIsurv.ParametreJuge);
        if (abregeJuge.Length > 0)
        {
            juge = await InjonctionsIsurv.PersonneAsync(geste, "v2.JUGE", "JUG_ID_JUG", "JUG_ABREGE", "JUG_ACTIF", abregeJuge, ct);
            if (juge is null)
                return (null, Champs($"Le juge « {abregeJuge} » n'est pas utilisable en saisie dans la base du greffe (abrégé inconnu, en double ou inactif).",
                                     InjonctionsIsurv.ParametreJuge));
        }
        var abregeGreffier = S(geste, InjonctionsIsurv.ParametreGreffier);
        if (abregeGreffier.Length > 0)
        {
            greffier = await InjonctionsIsurv.PersonneAsync(geste, "v2.GREFFIER_ASSERMENTE", "GRASS_ID_GRASS", "GRASS_ABREGE", "GRASS_ACTIF", abregeGreffier, ct);
            if (greffier is null)
                return (null, Champs($"Le greffier « {abregeGreffier} » n'est pas utilisable en saisie dans la base du greffe (abrégé inconnu, en double ou inactif).",
                                     InjonctionsIsurv.ParametreGreffier));
        }
        var saisieDate = S(geste, InjonctionsIsurv.ParametreDatePrevue);
        if (saisieDate.Length > 0)
        {
            if (AudiencesV2.Date(saisieDate) is not { } date)
                return (null, Champs($"« {InjonctionsIsurv.ParametreDatePrevue} » : date illisible ({saisieDate}).", InjonctionsIsurv.ParametreDatePrevue));
            datePrevue = date;
        }
        return (new DecisionChoisie(juge, greffier, datePrevue), null);
    }

    /// <summary>
    /// Intègre une créance contestée ou sans réponse (<paramref name="t"/>). Rend : l'intégrée ; ou une ERREUR de la créance (écrite sur la
    /// créance, le geste continue) ; ou un REFUS du geste entier (rien n'est alors enregistré).
    /// </summary>
    internal static async Task<(Integree? Integree, IssueGeste? Refus, string? NatureErreur)> IntegrerAsync(GesteEnCours geste, CreancesPcV2.Transitoire t,
        CabinetChoisi? cabinet, DecisionChoisie? decision, CancellationToken ct)
    {
        var contestation = t.Contestee;
        var mode = contestation ? "contestation" : "défaut de réponse";

        // 1. LECTURE SEULE, avant toute écriture.
        if (await CreancesPcV2.PcAsync(geste, t, ct) is not { } pc) return (null, null, "PC absente en base");
        if (await DepotsPcV2.TrouverAsync(geste, pc.Numero, ct) is not { } depot)
            return (null, IssueGeste.Refuser($"La procédure {pc.Numero} n'est plus lisible dans la base du greffe : rien n'est intégré."), null);
        if (contestation && cabinet is null)
            return (null, IssueGeste.Refuser("La contestation n'a pas de cabinet choisi : rien n'est intégré."), null);
        if (contestation && t.DateActe is null)
            return (null, IssueGeste.Refuser($"La date d'acte introductif de « {t.Nom} » n'est pas renseignée : une contestation ne s'intègre pas sans elle " +
                                             "(OPE_CREANCES_CONTESTATION.cs:431-437). Rien n'est intégré."), null);
        // Le défendeur est le DÉBITEUR de la PC, désigné comme son entreprise (IntegrationCreances.cs:286-291 : ENTRP_DESIGNATION, ENTRP_CIVILITE),
        // jamais le nom de l'affaire de la PC. fix-ok: cause mesurée -- la V3 posait depot.Nom (PRCLL_NOM_AFFAIRE) : sur la copie de dev, la PC
        // 2026EX0009 (entreprise LIONISA) portait « LOT27 PC DE TEST CONTESTATION » à la place de « LIONISA » ; le banc le voit aussi (contrôle F).
        // Lu ICI, avant la première écriture : une PC sans débiteur refuse le geste sans rien écrire.
        var debiteur = await DebiteurDeLaPcAsync(geste, pc.Id, ct);
        if (debiteur is null || string.IsNullOrEmpty(debiteur.Designation))
            return (null, IssueGeste.Refuser("Le débiteur de la PC est introuvable (son entreprise) : la partie défenderesse ne peut pas être posée. Rien n'est intégré."), null);

        var (cleCode, cleNature, cleActe) = contestation
            ? ("ETCREA_CODE_AFFAIRE_CONTEST", "ETCREA_NATURE_AFFAIRE_CONTEST", "ETCREA_CODE_ACTE_CONTEST")
            : ("ETCREA_CODE_AFFAIRE_DEFAUT_REPONSE", "ETCREA_NATURE_AFFAIRE_DEFAUT_REPONSE", "ETCREA_CODE_ACTE_DEFAUT_REPONSE");
        // Les valeurs de repli de RIG v2 (ParametrageCreance.cs:250-277) : KCC7, CEC, QRE pour une contestation ; rien pour un défaut.
        var codeAffaire = await ReglageAsync(geste, cleCode, contestation ? "KCC7" : "", ct);
        var nature = await ReglageAsync(geste, cleNature, contestation ? "CEC" : "", ct);
        var acte = await ReglageAsync(geste, cleActe, contestation ? "QRE" : "", ct);
        if (codeAffaire.Length == 0)
            return (null, IssueGeste.Refuser($"Le code affaire des {mode}s n'est pas réglé dans PARAMJUD ({cleCode}) : rien n'est intégré."), null);
        var code = await CreationV2.CodeAffaireAsync(geste, codeAffaire, acte, ct);
        if (code is null)
            return (null, IssueGeste.Refuser($"Le code affaire « {codeAffaire} » ({cleCode}) n'existe pas dans la base du greffe : rien n'est intégré."), null);

        // Les événements : le débiteur (contestation seulement), puis ceux de création du code affaire (RIG v2 : CodesEvePro_*).
        var codeDebiteur = contestation ? await ReglageAsync(geste, "ETCREA_CODE_EVE_PRO_CONTEST_DEBITEUR", "", ct) : "";
        var codesCreation = await CodesCreationAsync(geste, codeAffaire, ct);
        if (codesCreation.Count == 0)
            return (null, null, $"Aucun évènement de création sur le code affaire {codeAffaire} : RIG v2 n'a pas d'évènement à poser pour " +
                                $"« {mode} » (CODE_EVEPROCE à la création, tableref CODE_AFFAIRE).");

        string? typeDecision = null;
        if (!contestation)
        {
            var cleType = t.Etat?.Trim() == "3" ? "ETCREA_TYPE_DECISION_REJET_TOTAL_DEFAUT_REPONSE" : "ETCREA_TYPE_DECISION_REJET_PARTIEL_DEFAUT_REPONSE";
            typeDecision = await ReglageAsync(geste, cleType, "", ct);
            if (typeDecision.Length == 0)
                return (null, IssueGeste.Refuser($"Le type de décision du défaut de réponse n'est pas réglé dans PARAMJUD ({cleType}) : rien n'est intégré."), null);
        }

        // 2. ECRITURES. Tout refus à partir d'ici annule le geste entier.
        var jour = geste.Maintenant.Date;
        var (demande, refusDemande) = await CreancesPcV2.DemandeCreanceAsync(geste,
            contestation ? "Intégration auto de créances (contestation)" : "Intégration auto de créances (défaut de réponse)",
            (contestation ? "Contestation créance " : "Défaut de réponse ") + t.Nom, pc.Numero, ct);
        if (demande is null) return (null, IssueGeste.Refuser(refusDemande!), null);
        var (idMandataire, idAdresse, idAdresseMand) = await CreancesPcV2.FichesAsync(geste, t, ct);

        var dateActe = t.DateActe ?? jour;
        var saisie = new CreationV2.InstanceSaisie(codeAffaire, nature, "", acte, dateActe, jour, jour, null);
        var demandeur = new CreationV2.PartieSaisie(t.Civilite ?? "", t.Nom, t.Siren ?? "");
        var ctx = await DepotsPcV2.ContexteAsync(geste, depot, ct);
        var defendeur = new CreationV2.PartieSaisie(string.IsNullOrEmpty(debiteur.Civilite) ? (ctx.Pm ? "PM" : "PP") : debiteur.Civilite, debiteur.Designation ?? "", "");
        var (instance, refusInstance) = await CreationV2.CreerInstanceAsync(geste, code, saisie, demande.IdAffaire, demandeur, "D", defendeur, "F", ct);
        if (instance is null) return (null, IssueGeste.Refuser(refusInstance!), null);

        // Ce que CreerInstanceAsync ne pose pas (IntegrationCreances.cs:220-264, :236-240, :276-283) : le lien à la créance, l'état VAX,
        // les qualifications de repli, le mandataire et l'adresse des parties. Seules les colonnes que la base porte sont posées.
        // fix-ok: lien à la PC posé (lot 27, 04/12/2026) -- cause mesurée : l'instance de la contestation ne portait pas INSTN_ID_PRCLL ; RIG_DEV, instance 497611, le porte (27821, sa PC).
        await MajAsync(geste, "v2.INSTANCE", "INSTN_ID_INSTN = @i", [new SqlParameter("@i", instance.Id)], new Dictionary<string, object?>
        {
            ["INSTN_ID_CRTRA"] = t.Id, ["INSTN_ID_PRCLL"] = pc.Id, ["INSTN_ETAT_VAX"] = "0202",
            ["INSTN_QUALIF_JURIDICTION"] = contestation ? "K" : "CJC", ["INSTN_QUALIF_PROCEDURE"] = contestation ? "7" : "PS",
        }, ct);
        await MajAsync(geste, "v2.PARTIE", "PRT_ID_INSTN = @i AND PRT_QUALIF_PARTIE = @q", [new SqlParameter("@i", instance.Id), new SqlParameter("@q", "D")],
            new Dictionary<string, object?>
            {
                ["PRT_ID_MNDTR_POS"] = idMandataire, ["PRT_ID_ADRBS"] = idAdresse, ["PRT_MODE_PRESENTATION"] = idMandataire is null ? "A" : "R",
                ["PRT_REFERENCES"] = t.References, ["PRT_REFERENCES_MANDATAIRE"] = t.Lignes.RefMand,
            }, ct);
        // Le défendeur porte l'entreprise débitrice et son adresse (IntegrationCreances.cs:293-299 : PRT_ID_RPRTR = ENTRP_ID_RPRTR, PRT_ID_ADRBS =
        // ENTRP_ID_ADRBS). fix-ok: cause mesurée -- la partie F de la contestation ne portait ni PRT_ID_RPRTR ni PRT_ID_ADRBS ; RIG_DEV, instance
        // 497611, porte l'entreprise 185912 et l'adresse 691807 sur sa partie F (relevé du chef, 04/12/2026).
        await MajAsync(geste, "v2.PARTIE", "PRT_ID_INSTN = @i AND PRT_QUALIF_PARTIE = @q", [new SqlParameter("@i", instance.Id), new SqlParameter("@q", "F")],
            new Dictionary<string, object?> { ["PRT_ID_RPRTR"] = debiteur.IdEntreprise, ["PRT_ID_ADRBS"] = debiteur.IdAdresse }, ct);

        var traces = new List<TraceGeste>
        {
            new("affaire", $"l'instance {instance.NumRole} ({mode} de « {t.Nom} »)", instance.Id.ToString(CultureInfo.InvariantCulture), "a cree", null,
                new { Instance = instance.NumRole, Demande = demande.Numero, Pc = pc.Numero, Code = codeAffaire, Creance = t.Id }),
        };
        var nonRepris = new List<string>();

        // L'appel au cabinet (contestation seulement, IntegrationCreances.cs:313-324) : l'audience du cabinet, son classement, son heure.
        if (contestation)
        {
            var appel = await EcrivainRetourAudience.InsererAppelAsync(geste, instance.Id, instance.NumRole, 1, cabinet!.IdAudience, null,
                cabinet.TypeClassement, cabinet.Libelle, ct);
            traces.Add(appel);
            await MajAsync(geste, "v2.APPEL_AFFAIRE", "APPAF_ID_INSTN = @i AND APPAF_NUM_ORDRE = 1", [new SqlParameter("@i", instance.Id)],
                new Dictionary<string, object?> { ["APPAF_HEURE_APPEL"] = cabinet.Heure }, ct);
        }

        // Les événements survenus à la date du jour (IntegrationCreances.cs:416-465) : ceux du débiteur puis ceux de création.
        var codesEvenements = new List<string>();
        if (codeDebiteur.Length > 0) codesEvenements.Add(codeDebiteur);
        codesEvenements.AddRange(codesCreation);
        var survenus = new List<EvenementsProcedureV2.Ecrits>();
        foreach (var eve in codesEvenements)
        {
            var ecrits = await EvenementsProcedureV2.SurvenuAsync(geste, instance.Id, eve, jour, avecFutur: false, ct);
            survenus.Add(ecrits);
            traces.Add(new TraceGeste("affaire", $"l'évènement {eve} de l'instance {instance.NumRole}", ecrits.IdSurvenu.ToString(CultureInfo.InvariantCulture),
                "a cree", null, new { Evenement = eve, Date = jour }));
        }
        // Le texte de chaque évènement et sa convocation (EvenementProcedure.cs:1332-1347 et :2226-2233) : ce que la base ne permet pas de poser est nommé.
        for (var i = 0; i < survenus.Count; i++)
            nonRepris.AddRange(await TextesEvenementAsync(geste, survenus[i].IdSurvenu, codesEvenements[i], jour, ct));

        // Le défaut de réponse ajoute sa décision (IntegrationCreances.cs:326-377, :404-410) : type réglé, date prévue, juge, greffier.
        if (!contestation)
        {
            var decisionCreee = await EcrivainMiseAuPointChambres.CreerDecisionAsync(geste, instance.Id, instance.NumRole, typeDecision!,
                decision?.DatePrevue, null, ct);
            traces.AddRange(decisionCreee.Traces);
            await MajAsync(geste, "v2.DECISION_JUDICIAIRE", "DCJDC_ID_DCJDC = @d", [new SqlParameter("@d", decisionCreee.Id)],
                new Dictionary<string, object?> { ["DCJDC_ID_JUG"] = decision?.IdJuge, ["DCJDC_ID_GRASS"] = decision?.IdGreffier }, ct);
        }

        // Les mots directeurs de l'instance (OPE_CREANCES_CONTESTATION.cs:604-607).
        await MotsDirecteursV2.GenererAsync(geste, instance.Id, ct);

        // La facture d'une contestation (OPE_CREANCES_CONTESTATION.cs:550-584) : les articles de chaque événement, au client de la PC.
        if (contestation)
        {
            var articles = new List<FacturationV2.ArticleDemande>();
            foreach (var eve in codesEvenements)
            {
                var (lus, refusArticles) = await FacturationV2.ArticlesEvenementAsync(geste, instance.Id, eve, null, null, ct);
                if (lus is null) return (null, IssueGeste.Refuser(refusArticles!), null);
                articles.AddRange(lus);
            }
            if (articles.Count > 0)
            {
                var (preparation, refusFacture) = await FacturationV2.PreparerAsync(geste, null, "INTCREA", articles, ctx.DateReference, inpi: false, ct,
                                                                                    clientParDefaut: depot.IdClient);
                if (preparation is null) return (null, refusFacture ?? IssueGeste.Refuser("La facture de la contestation n'a pas pu être préparée."), null);
                var (facture, _, refusEcriture) = await FacturationV2.EcrireAsync(geste, preparation,
                    new FacturationV2.DemandeAFacturer(demande.Id, demande.Numero, demande.IdAffaire), ct);
                if (facture is null) return (null, IssueGeste.Refuser(refusEcriture ?? "La facture de la contestation n'a pas été écrite."), null);
                traces.Add(new TraceGeste("affaire", $"la facture de la contestation de « {t.Nom} »", demande.Id.ToString(CultureInfo.InvariantCulture),
                    "a cree", null, new { Demande = demande.Numero, Articles = articles.Count }));
            }
        }

        // Les éditions des événements (convocations), par le socle du lot 20 : EditionsEvenement.CreerAsync (une fois par événement survenu).
        if (contestation)
        {
            foreach (var ecrits in survenus)
            {
                var bilan = await EditionsEvenement.CreerAsync(geste, demande.Id, demande.Numero, ecrits.IdSurvenu, ct);
                nonRepris.AddRange(bilan.NonRepris);
                traces.Add(new TraceGeste("demande", $"les éditions de l'évènement {ecrits.NumeroSource} de la demande {demande.Numero}", demande.Id.ToString(CultureInfo.InvariantCulture),
                    "a cree", null, new { Editions = bilan.Editions }));
            }
        }

        // La créance est intégrée : sa date d'insertion et les fiches qu'elle a reçues (CreancesPcV2.MarquerIntegreeAsync).
        await CreancesPcV2.MarquerIntegreeAsync(geste, t, idMandataire, idAdresse, idAdresseMand, ct);
        return (new Integree(t.Nom, demande, instance.NumRole, pc.Numero, traces, nonRepris), null, null);
    }

    /// <summary>Le texte d'un évènement survenu et sa convocation, comme RIG v2 : « Le jj/mm/aaaa, » suivi du développé pour édition du code
    /// (EvenementProcedure.ConstructionTexte, :1332-1347 ; DepotsPcV2.TexteSurvenu) ; la convocation du code si le code porte « avec convocation »,
    /// sinon vide (EvenementProcedure.Sauve, :2226-2233). Ce qui ne peut pas se poser est RENDU, nommé : un développé vide dans la base est un
    /// paramétrage du code (CODE_EVE_PRO), jamais un texte inventé ; une colonne absente de la base se dit comme telle.</summary>
    private static async Task<List<string>> TextesEvenementAsync(GesteEnCours geste, int idEvenement, string codeEve, DateTime jour, CancellationToken ct)
    {
        var nonPoses = new List<string>();
        var valeurs = new Dictionary<string, object?>();
        var colonnesEve = await RelancesRsurv.ColonnesAsync(geste, "v2.EVENEMENT_PROCEDURE", ct);
        var colonnesCode = await RelancesRsurv.ColonnesAsync(geste, "v2.CODE_EVE_PRO", ct);

        var developpe = (await DepotsPcV2.CodeAsync(geste, codeEve, ct, avecDepot: false))?.Developpe ?? "";
        if (!colonnesEve.Contains("EVNPR_TEXTE"))
            nonPoses.Add($"texte de l'évènement {codeEve} non posé : la colonne EVNPR_TEXTE n'existe pas dans cette base");
        else if (developpe.Trim().Length == 0)
            nonPoses.Add($"texte de l'évènement {codeEve} non composé : son développé pour édition est vide dans la base (paramétrage du code)");
        else
            valeurs["EVNPR_TEXTE"] = DepotsPcV2.TexteSurvenu(jour, developpe);

        if (!colonnesCode.Contains("R_CODEEVEPRO_AVEC_CONVOC") || !colonnesCode.Contains("R_CODEEVEPRO_TEXTE_CONVOC"))
            nonPoses.Add($"convocation de l'évènement {codeEve} non posée : la base ne porte pas R_CODEEVEPRO_AVEC_CONVOC ni R_CODEEVEPRO_TEXTE_CONVOC");
        else
        {
            await using var r = await geste.LireAsync("SELECT R_CODEEVEPRO_AVEC_CONVOC, R_CODEEVEPRO_TEXTE_CONVOC FROM v2.CODE_EVE_PRO WHERE R_CODEEVEPRO_VALEUR = @c",
                ct, new SqlParameter("@c", codeEve));
            var avecConvoc = await r.ReadAsync(ct) && r["R_CODEEVEPRO_AVEC_CONVOC"] is true;
            if (avecConvoc && !colonnesEve.Contains("EVNPR_TEXTE_CONVOC"))
                nonPoses.Add($"convocation de l'évènement {codeEve} non posée : la colonne EVNPR_TEXTE_CONVOC n'existe pas dans cette base");
            else
                valeurs["EVNPR_TEXTE_CONVOC"] = avecConvoc ? (r["R_CODEEVEPRO_TEXTE_CONVOC"] as string ?? "") : "";
        }

        await MajAsync(geste, "v2.EVENEMENT_PROCEDURE", "EVNPR_ID_EVNPR = @e", [new SqlParameter("@e", idEvenement)], valeurs, ct);
        return nonPoses;
    }

    /// <summary>Les événements de création du code affaire (R_CODEAFFAIR_CODE_EVE_PRO_CREA, codes séparés par « ; ») ; aucun sans la colonne.</summary>
    private static async Task<List<string>> CodesCreationAsync(GesteEnCours geste, string codeAffaire, CancellationToken ct)
        => (await RelancesRsurv.ColonnesAsync(geste, "v2.CODE_AFFAIRE", ct)).Contains("R_CODEAFFAIR_CODE_EVE_PRO_CREA")
           && await RelancesRsurv.Scalaire(geste, "SELECT R_CODEAFFAIR_CODE_EVE_PRO_CREA FROM v2.CODE_AFFAIRE WHERE R_CODEAFFAIR_VALEUR = @c", ct,
                                           new SqlParameter("@c", codeAffaire)) is string codes
            ? [.. codes.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)]
            : [];

    /// <summary>Pose, sur la ligne <paramref name="where"/>, les colonnes que la base porte (RelancesRsurv.ColonnesAsync : une base de banc
    /// partielle ne les a pas) ; rien si aucune. Les valeurs nulles s'écrivent NULL.</summary>
    private static async Task MajAsync(GesteEnCours geste, string table, string where, SqlParameter[] parametresWhere,
                                       Dictionary<string, object?> valeurs, CancellationToken ct)
    {
        var presentes = await RelancesRsurv.ColonnesAsync(geste, table, ct);
        var retenues = valeurs.Where(v => presentes.Contains(v.Key)).ToList();
        if (retenues.Count == 0) return;
        var sets = string.Join(", ", retenues.Select((v, i) => $"{v.Key} = @v{i}"));
        var parametres = retenues.Select((v, i) => new SqlParameter($"@v{i}", v.Value ?? DBNull.Value)).Concat(parametresWhere).ToArray();
        await geste.EcrireAsync($"UPDATE {table} SET {sets} WHERE {where}", ct, parametres);
    }
}
